**Purpose:** Database-engine-agnostic standards for persisting data, enforcing invariants at rest, handling concurrency, migrating existing data, and testing persistence. Builds on [CODING_STANDARDS.md](./CODING_STANDARDS.md).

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
