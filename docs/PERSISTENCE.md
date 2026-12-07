**Purpose:** Database-engine-agnostic standards for persisting data, enforcing invariants at rest, handling concurrency, migrating existing data, and testing persistence, plus EF Core mapping and query patterns. Builds on [CODING_STANDARDS.md](./CODING_STANDARDS.md).

# The schema is the type system for persisted data

The **type system** and the **database schema** are peers, not a ranking. The type system constrains values in code at compile time; the schema constrains data at rest across every writer. Neither covers the other's ground, so a persisted fact usually wants both.

- **Code-level guards aren't enough on their own.** Keeping raw table access private, returning validated types from a repository, and adding an architecture test to keep raw access unreachable gives you validation on read as well as write — which a constraint cannot. What code cannot cover:
  - **Writers outside the codebase:** migrations, scripts, other services, DBAs.
  - **Concurrent cross-row races:** two requests passing the same application-level check at once and both writing.
  - **Unbounded collections:** validating a cross-row rule in memory requires loading the set, which works for a bounded aggregate but not a large table.

# Designing constraints up front

Model the schema so invariants can be expressed as constraints, and decide them while modelling rather than after the code is written — adding a constraint later requires cleaning up rows that already violate it.

Reach for standard constraints when code-level validation isn't worth the cost:
- `NOT NULL`, `PRIMARY KEY`, `UNIQUE`, and `CHECK` for required values, identities, uniqueness, and field/row combinations.
- **Composite foreign keys** on every participating relationship for shared-parent invariants (e.g. an assignment references both `(item_id, group_id)` and `(owner_id, group_id)` so both sides share the same parent/group).
- **Partial unique indexes** (`UNIQUE ... WHERE ...`) for conditional uniqueness (e.g. an equipment never has two open assignments).

# Mapping entities and queries with EF Core

## PostgreSQL identifier casing

EF Core creates tables, columns, and indexes in Pascal Case by default. PostgreSQL folds unquoted identifiers to lower case, so every Pascal Case name has to be double-quoted; tooling that doesn't quote it stops offering intellisense, and hand-written queries start failing with "column does not exist".

Use [EFCore.NamingConventions](https://github.com/efcore/EFCore.NamingConventions) to generate snake_case identifiers instead. Libraries such as ASP.NET Identity can override the convention inside `OnModelCreating` ([issue](https://github.com/efcore/EFCore.NamingConventions/issues/2)), so verify the generated migration rather than assuming the setting applied everywhere.

## Repositories expose IQueryable

A repository with a method per question — `GetById`, `GetByUser`, `GetActiveByUserPaged` — adds a method to the interface, the implementation, and every fake whenever a new need appears. Pushed far enough, callers avoid that by composing existing methods, so what should be one query becomes several and pagination is unwound and rebuilt in memory.

Expose one `IQueryable<T>` for reads plus a single bulk add and a single bulk update:

```csharp
public interface IRepository<T>
    where T : class
{
    IQueryable<T> Query { get; }

    Task Add(IReadOnlyCollection<T> entities, CancellationToken cancellationToken);

    Task Update(IReadOnlyCollection<T> entities, CancellationToken cancellationToken);
}

public class Repository<T>(AppDbContext db) : IRepository<T>
    where T : class
{
    public IQueryable<T> Query => db.Set<T>().AsNoTracking();

    public async Task Add(IReadOnlyCollection<T> entities, CancellationToken cancellationToken)
    {
        db.Set<T>().AddRange(entities);
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task Update(IReadOnlyCollection<T> entities, CancellationToken cancellationToken)
    {
        db.Set<T>().UpdateRange(entities);
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }
}
```

A single entity is `Add([order], ct)` or `Update([order.Ship()], ct)`. `Ship` builds the changed copy through the constructor, so the constructor's checks run for it too:

```csharp
public Order Ship() => new(Id, UserId, OrderStatus.Shipped, CreatedAt, Total);
```

Reads are `AsNoTracking` and the change tracker is cleared after every save, so nothing stays tracked between calls. That is what lets `Update` work with [immutable records](./CSHARP.md#public-setters-considered-harmful): read an entity, build the changed copy, and hand it to `Update`, without EF complaining that an instance with the same key is already tracked.

EF Core doesn't map `get`-only properties by convention, so map each one in `OnModelCreating`; EF then reads rows through the constructor, matching its parameters to properties by name. A property you forget to map fails when the model is built, with "No suitable constructor was found":

```csharp
modelBuilder.Entity<Order>(builder =>
{
    builder.Property(o => o.Id);
    builder.Property(o => o.UserId);
    builder.Property(o => o.Status);
    builder.Property(o => o.CreatedAt);
    builder.Property(o => o.Total);
});
```

Write each query where it's needed — in the controller, or in a service when there's business logic — and it becomes exactly one SQL statement with filtering, ordering, paging, and projection done in the database:

```csharp
public async Task<Ok<Page<OrderSummary>>> GetOrders(
    UserId userId,
    int page,
    CancellationToken cancellationToken
)
{
    var query = orders.Query.Where(o => o.UserId == userId);

    var items = await query
        .OrderByDescending(o => o.CreatedAt)
        .Skip(page * PageSize)
        .Take(PageSize)
        .Select(o => new OrderSummary(o.Id, o.Total))
        .ToListAsync(cancellationToken);

    return TypedResults.Ok(new Page<OrderSummary>(items, await query.CountAsync(cancellationToken)));
}
```

The trade-offs, so you go in with your eyes open:

- Faking the repository is easy — [MockQueryable](https://github.com/ramantsitou/MockQueryable) turns a list into an async-capable `IQueryable` — but a fake runs the query as LINQ to objects, so it won't catch a query EF can't translate to SQL or where SQL semantics differ from C# (collation, null comparisons). Test through the endpoint against a real database instead (see [Testing persistence](#testing-persistence)).
- Every `Add`/`Update` is its own `SaveChanges` and its own transaction. That's why both take a collection, but writing different entity types atomically needs an explicit transaction around the calls.
- `Update` writes every column, even unchanged ones. If the database only grants `UPDATE` on some columns, so that a column like `system_id` can't change after insert, every update of that entity fails with "permission denied". Leave the fixed column out with `builder.Property(e => e.SystemId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw)`. Despite the name, this doesn't throw on this path: a copy with a different `SystemId` is saved without it, silently. It also doesn't apply to `ExecuteUpdate`. So it only keeps EF from tripping the privilege; the privilege is what enforces the rule (see [Privileges for write-path immutability](#privileges-for-write-path-immutability)).

# Privileges for write-path immutability

Where constraints alone can't express immutability, database privileges can cover writes the application should never make — in engines that support roles and privileges (such as PostgreSQL or SQL Server):

- **Append-only tables:** grant the app role only `SELECT` and `INSERT` (never `UPDATE` or `DELETE`). For non-updatable tables where rows may be removed, grant `SELECT`, `INSERT`, and `DELETE`.
- **Fixed columns:** grant `UPDATE` only on the columns that may change (e.g. `GRANT UPDATE (name, status) ON equipment TO app`). In PostgreSQL, revoking one column leaves a table-level `UPDATE` grant in place — never grant table-level `UPDATE` at all; grant `UPDATE` only on the mutable columns.
- **Separate migration and app roles:** never run the application as the table owner, because owners retain every privilege; run migrations under a separate role.
- **Mind the `DELETE` + `INSERT` bypass:** restricting `UPDATE` does not stop a delete followed by an insert reusing the same ID.

In embedded engines without roles or user privileges (such as SQLite), rely on schema constraints, triggers where appropriate, and repository/architecture boundaries, and record any remaining unprotected paths explicitly.

# Database coordination vs. single-process ownership

A cross-row rule needs atomicity:

- **Multi-process deployments (the default):** when multiple processes or replicas must write concurrently, database constraints and transactions are the primary enforcement mechanism, not a backstop — single-process ownership is not available.
- **Atomic side effects (transactional outbox):** when a state change must trigger an outbound effect (webhook, event, notification), write the outbox or audit row **in the same database transaction** as the state change — never after commit and never via an in-memory fire-and-forget queue that drops work on restart.
- **Single-process ownership (narrow exception):** only when **exactly one process** can authoritatively write an aggregate may an in-memory owner apply changes and hand readers immutable snapshots without locks — turning the database into a persistence detail:
  - **Durability ordering matters:** persist the change durably *before* publishing the new in-memory snapshot, or a crash leaves memory ahead of storage.
  - **Record the operational assumption:** "only one process writes this aggregate" is not enforced by a type, so document it explicitly (see recorded truths in [CODING_STANDARDS.md](./CODING_STANDARDS.md)) and keep the database constraint as a backstop that fires if that assumption ever breaks.

# Closing every persistence write path

One mechanism rarely closes a persisted rule. Moving an entity out of its parent can happen through a property setter, a copy-with-override expression, an insert reusing the ID, a delete followed by an insert, or raw SQL — five paths, and no single check stops all five. Enumerate every write path, verify what closes each one, and document any path that remains enforced only operationally.

# Migrating existing data before tightening rules

Stored rows do not change when you add a parser or constraint. Before introducing or tightening a schema constraint or read-side parser, inspect what is already stored and migrate it in the same change — otherwise historical rows fail to load or migrations fail to apply. Never silently replace corrupt data with believable fake defaults; repair it from authoritative sources, quarantine it, or model an explicit legacy state.

# Testing persistence

Use the **same real database engine as production** in tests rather than mocking repositories, ORMs, or query builders, and **never use in-memory database providers** (such as EF Core's `UseInMemoryDatabase`) — e.g. Testcontainers for client-server databases, or an isolated real database instance when production itself uses an embedded engine like SQLite. In-memory fakes run queries in the host language and miss SQL translation failures, constraint behaviour, transaction semantics, and collation/null differences.
