**Purpose:** C# and .NET conventions, footguns, build-time enforcement, and testing practices. Builds on [CODING_STANDARDS.md](./CODING_STANDARDS.md).

# What the build enforces

With `TreatWarningsAsErrors` enabled and analyzer packages referenced in `Directory.Build.props`, these are compiler errors rather than preferences:

- **No `!` (null-forgiving operator).** Enforced by `Nullable.Extended.Analyzer`. If you believe a value can't be null at that point, the type is modelled wrong — fix the type. When a null really is impossible-but-unprovable, the house pattern is `?? throw new UnreachableException(...)`, carrying enough context that the next person can debug it rather than guess (such as the `.SingleOrDefault()` pattern). Include the context that identifies *which* invariant broke, and only state you believe is safe to log; don't serialize secrets into an exception message.
- **Forward `CancellationToken` (CA2016) and observe async results** (`Microsoft.VisualStudio.Threading.Analyzers`; `VSTHRD110` bans unobserved tasks — pragmas are reserved for teardown/disposal, never business side effects that must survive restarts).
- **Time comes from an injected `TimeProvider`.** `BannedSymbols.txt` bans `DateTime`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, and `TimeProvider.System`. Register `TimeProvider.System` once at host startup; take `TimeProvider` as a dependency and call `GetUtcNow()`. Pass the resulting timestamp into pure decisions such as `IsExpired(expiresAt, now)`. Tests control time by registering their own `TimeProvider` through DI.

# Conventions

`.editorconfig` is the source of truth and CSharpier owns formatting — don't hand-format. Naming rules in `.editorconfig` are `suggestion`-severity, so they don't fail the build, but follow them anyway.

- File-scoped namespaces; `using` outside the namespace.
- Primary constructors where a class just wraps a single dependency (e.g. `public class AppHost(WebApplication webApplication)`).
- Private fields and constants are `_camelCase`, including `static readonly` fields.
- **Records over classes for anything that is just data, with no public `set` accessors anywhere, and no `init` accessors or positional records on domain types.** In domain types (`Shared.Domain`), declare `get`-only properties and assign them in an explicit constructor: a positional record generates `init` properties, so `with { ... }` could make a changed copy that skips constructor invariants and keeps the original's identity — don't turn a domain record into a positional one, even as a cleanup (including nested union cases and `record struct`s). To change a domain record, add a method that returns a new instance through the constructor, such as `order.Ship()`. For host/API DTOs that carry no constructor invariants, positional records / `init` accessors are fine.

  ```csharp
  // Bad (in domain types): positional syntax generates init properties (even on nested cases and record structs).
  public sealed record EmailOnly(Email Email) : ContactInfo;

  // Good (in domain types): get-only properties assigned in an explicit constructor.
  public sealed record EmailOnly : ContactInfo
  {
      public Email Email { get; }

      public EmailOnly(Email email) => Email = email;
  }
  ```
- **Watch out for mutable state inside records.** Mutable state behind a shared reference makes a `record`'s generated `Equals` lie (see [RECORDS.md](./RECORDS.md)).
- **Swagger publishes XML comments on public API**, so a `<summary>` becomes user-facing docs. `CS1591` is suppressed, so a missing summary doesn't fail the build; write one where it tells an API consumer something the name doesn't.
- **Return expected failures as values, not exceptions:** `TypedResults`/`Results<...>` in controllers and endpoints, and a result type — a closed hierarchy, or `union` once targeting `net11.0` — for a domain operation with several expected outcomes. Exceptions are for bugs and unrecoverable states.

# C# patterns & footguns

## Valid combinations as closed record hierarchies

When fields are only valid together in certain combinations, model each valid combination as a nested case of an abstract record with a `private` constructor so no external type can add a case:

```csharp
// "A contact needs an email, a postal address, or both" — but nothing stops both being null.
public sealed record Contact
{
    public string Name { get; }
    public Email? Email { get; }
    public PostalAddress? Address { get; }
    ...
}

// Each valid combination is a case; the invalid one has no constructor.
public abstract record ContactInfo
{
    private ContactInfo() { } // only nested types can call this, so new cases are declared here

    public sealed record EmailOnly : ContactInfo
    {
        public Email Email { get; }

        public EmailOnly(Email email) => Email = email;
    }

    public sealed record PostOnly : ContactInfo
    {
        public PostalAddress Address { get; }

        public PostOnly(PostalAddress address) => Address = address;
    }

    public sealed record EmailAndPost : ContactInfo
    {
        public Email Email { get; }
        public PostalAddress Address { get; }

        public EmailAndPost(Email email, PostalAddress address)
        {
            Email = email;
            Address = address;
        }
    }
}

public sealed record Contact
{
    public string Name { get; }
    public ContactInfo ContactInfo { get; }
    ...
}
```

## Sentinels and silent defaults to avoid

- Avoid sentinels the declared type can't distinguish from real values, such as `-1`, `0`, `""`, or `DateTimeOffset.MinValue`.
- Avoid filling gaps with believable defaults: `?? 0`, `GetValueOrDefault()`, using the result of `FirstOrDefault()` unchecked, `Convert.ToInt32(null)`, or ignoring a failed `TryParse`.
- Make absence visible in the signature with `T?`, a `TryX` method, a result type, or a case of a closed hierarchy — or throw if absence is a bug.
- When using a `bool` return value or member, keep it for names that already say what it means (such as `IsActive` or the result of `TryParse`). For enums that cross an API boundary, account for C#'s `Enum.TryParse` accepting undefined numeric values (check `Enum.IsDefined` and disable integer values in `JsonStringEnumConverter`).

## Parsing at the boundary & OpenAPI schema honesty

- For HTTP boundaries, use `IParsable<T>` model binding for route and query values and a `JsonConverter` for parsed types in `[FromBody]` payloads.
- Give every parsed domain type a `JsonConverter`, even if it is only a route value today: once the type ends up in a response, a missing converter writes it as `{}` with no error. A parsed type that never leaves the host (such as a configuration value) doesn't need one.
- Configure `System.Text.Json` with `RespectRequiredConstructorParameters`, `RespectNullableAnnotations`, and a string-only enum converter so missing properties, `null`s into non-nullable properties, and numeric enum values fail deserialization instead of silently populating defaults.
- Verify the published OpenAPI schema whenever you introduce a parsed type or strongly typed ID. Swashbuckle treats a class/record with no public properties as an empty object and treats `IParsable<T>` route/query parameters as plain strings unless mapped explicitly (e.g. `MapType<T>` plus an `IParameterFilter` for route/query parameters bound through `TryParse`).

## Enforcing rules in .NET

- **Database access:** Never inject `DbContext` or `DbSet` into endpoints or controllers — enforce this with an architecture test. Instead, expose a repository with an `IQueryable<T>` (`AsNoTracking`) for reads plus only the minimal add/upsert methods needed, steering updates and deletes toward `ExecuteUpdate`/`ExecuteDelete` rather than tracked entities (see the Repositories section in [README.md](../README.md)). Still pair that with database constraints for writers outside the codebase and concurrent cross-row rules.
- **Architecture tests:** Use reflection-based tests (collecting all violations and asserting `Assert.Empty(violations)`) for rules the compiler can't express across types — such as "every strongly typed ID has a private `Guid` constructor", "production types have no public setters or `init` accessors", "every parsed domain type declares a `JsonConverter`", or "every endpoint declares its authorization". Guard every reflection query with a test asserting that it discovers at least one known type.

# Testing in .NET

Applying the testing rules from [CODING_STANDARDS.md](./CODING_STANDARDS.md) in .NET:

- **Drive HTTP endpoints through `TestServer`** and SignalR hubs through the test host. Drop down to unit tests only for standalone contracts like pure domain logic or shared converters.
- **Control time via `TimeProvider`** registered through DI instead of mocking around static clocks.
- **Don't mock repositories, `DbContext`, or `IQueryable`, and never use EF Core's `UseInMemoryDatabase`** — even Microsoft recommends against the in-memory provider; in-memory queries run as LINQ to objects and miss EF translation failures, constraints, transactions, and SQL semantics. Use a real database (Testcontainers).
- **No `InternalsVisibleTo`** or visibility changes added solely so tests can reach into production types.
- **Name tests after the rule they protect** (e.g. `EnumsShouldBeReturnedAsStrings`, `UnauthorizedAccessIsNotAllowedIfUseBearerTokenBeenCalled`).
