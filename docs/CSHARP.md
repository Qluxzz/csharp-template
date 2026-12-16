**Purpose:** C# and .NET conventions, footguns, build-time enforcement, and testing practices. Builds on [CODING_STANDARDS.md](./CODING_STANDARDS.md).

# What the build enforces

With `TreatWarningsAsErrors` enabled and analyzer packages referenced in `Directory.Build.props`, these are compiler errors rather than preferences:

- **No `!` (null-forgiving operator).** Enforced by `Nullable.Extended.Analyzer`. If you believe a value can't be null at that point, the type is modelled wrong — fix the type. When a null really is impossible-but-unprovable, the house pattern is `?? throw new UnreachableException(...)`, carrying enough context that the next person can debug it rather than guess (such as the [`.SingleOrDefault()` pattern](#single-and-first-considered-harmful)). Include the context that identifies *which* invariant broke, and only state you believe is safe to log; don't serialize secrets into an exception message.
- **Forward `CancellationToken` (CA2016) and observe async results** (`Microsoft.VisualStudio.Threading.Analyzers`; `VSTHRD110` bans unobserved tasks — pragmas are reserved for teardown/disposal, never business side effects that must survive restarts).
- **Time comes from an injected `TimeProvider`.** `BannedSymbols.txt` bans `DateTime`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, and `TimeProvider.System`. Register `TimeProvider.System` once at host startup; take `TimeProvider` as a dependency and call `GetUtcNow()`. Pass the resulting timestamp into pure decisions such as `IsExpired(expiresAt, now)`. Tests control time by registering their own `TimeProvider` through DI.

# Conventions

`.editorconfig` is the source of truth and CSharpier owns formatting — don't hand-format. Naming rules in `.editorconfig` are `suggestion`-severity, so they don't fail the build, but follow them anyway.

- File-scoped namespaces; `using` outside the namespace.
- Primary constructors where a class just wraps a single dependency (e.g. `public class AppHost(WebApplication webApplication)`).
- Private fields and constants are `_camelCase`, including `static readonly` fields.
- **Records over classes for anything that is just data, with no public `set` accessors anywhere, and no `init` accessors or positional records on domain types.** In domain types (`Shared.Domain`), declare `get`-only properties and assign them in an explicit constructor: a positional record generates `init` properties, so `with { ... }` could make a changed copy that skips constructor invariants and keeps the original's identity — don't turn a domain record into a positional one, even as a cleanup (including nested union cases and `record struct`s). To change a domain record, add a method that returns a new instance through the constructor, such as `order.Ship()`. For host/API DTOs that carry no constructor invariants, positional records / `init` accessors are fine.

  ```csharp
  // Get-only properties assigned in an explicit constructor: `with` cannot assign them, so
  // a changed copy has to go through the constructor and its checks like any other instance.
  public sealed record EmailOnly : ContactInfo
  {
      public Email Email { get; }

      public EmailOnly(Email email) => Email = email;
  }
  ```
- **Watch out for mutable state inside records.** Mutable state behind a shared reference makes a `record`'s generated `Equals` lie (see [RECORDS.md](./RECORDS.md)).
- **Swagger publishes XML comments on public API**, so a `<summary>` becomes user-facing docs. `CS1591` is suppressed, so a missing summary doesn't fail the build; write one where it tells an API consumer something the name doesn't.
- **Take only the data a method uses** (see [CODING_STANDARDS.md](./CODING_STANDARDS.md)). C# has no inline structural types like TypeScript's `{ id, email }`, so pass the fields as separate parameters, keeping their parsed types (`UserId`, `Email`, not `string`). Use named arguments when two share a type. If the list grows, a small record made for that one method is fine (in `Shared.Domain`, follow the record rule above: no positional records); don't extract an interface just to narrow the input.
- **Return expected failures as values, not exceptions:** `TypedResults`/`Results<...>` in controllers, and a result type — a closed hierarchy, or `union` once targeting `net11.0` — for a domain operation with several expected outcomes. Exceptions are for bugs and unrecoverable states.

# ASP.NET Core

## Controllers and typed results

Put endpoints in controller files. A controller is found by the name a new developer searches for, keeps routing, model binding, filters, and `[ApiController]` conventions together, and its declared return type is visible in metadata — which is what lets `ControllerActionsShouldOnlyReturnTypedResults` in `Shared.Host.Test/Architecture/` enforce the rule.

A controller action should return a typed result rather than `IActionResult`, `IResult`, `object`, or `string`. For a single outcome that is the typed result itself (`Ok<T>`, `NotFound`, ...); when an action has several outcomes, use a [`Results<...>` type](https://learn.microsoft.com/en-us/aspnet/core/web-api/action-return-types?view=aspnetcore-11.0#resultstresult1-tresultn-type) to declare them all. The compiler then rejects any response the signature doesn't declare, and Swagger derives the documented responses from that same declaration.

`IActionResult` carries no typing information, so the contract lives in `[ProducesResponseType]` attributes you have to remember to update whenever the endpoint changes. Forget once and the published contract is a lie to every consumer. Typed results remove that failure mode.

Two costs to keep in mind when using `Results<...>`:

- `Results` don't compose well: a helper can't return a subset of the caller's declared results, so each endpoint maps its results 1:1.
- `Results` only prevent *underfilling* — returning something you didn't declare. Nothing stops you declaring twenty result types and using one in the method.

## Error handling in controllers

Don't wrap an action in a `try`/`catch` that logs and returns a bare `500`. Obfuscating the error avoids leaking implementation details, but it does so unconditionally: the same `500` applies locally and in shared dev environments, so whoever hits it has to ask a backend developer to read the logs.

Obfuscate only where it belongs — in production. A [custom exception handler](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling?view=aspnetcore-11.0#exception-handler-lambda) registered for non-development environments does that once, and the action only describes its real outcomes:

```csharp
public async Task<Ok<MyResult>> MyEndpoint()
{
    var result = await DoSomething();
    return TypedResults.Ok(result);
}
```

## Background services

A background service does not run inside the unhandled-exception middleware, so an exception that escapes it kills the host by default. Configuring it to stop only the background service instead is usually not what you want either, because the work then silently stops happening.

Wrap the loop body in a `try`/`catch` so an unexpected exception is logged and the service either keeps running or stops deliberately, instead of taking the process down.

# C# patterns & footguns

## Valid combinations as closed record hierarchies

When fields are only valid together in certain combinations, model each valid combination as a nested case of an abstract record with a `private` constructor. The invalid combination then has no constructor to call, and no external type can add a case:

```csharp
// A contact has an email, a postal address, or both. There is no case for "neither",
// so that state cannot be represented (or constructed).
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

## Public setters considered harmful

Public setters let anything an instance is passed to mutate it, and a method signature can't express that it does so. Declare the values `get`-only and assign them in the constructor, so an instance is fixed once it exists:

```csharp
public class Foo
{
    public int Bar { get; }
    public int Baz { get; }

    public Foo(int bar, int baz)
    {
        Bar = bar;
        Baz = baz;
    }
}
```

A positional record is not the same guarantee: it generates `init` accessors, so `with { Bar = 2 }` produces a changed copy without running the constructor. See the record rule under [Conventions](#conventions) for the domain-type/DTO split.

## Sentinels and silent defaults to avoid

- Avoid sentinels the declared type can't distinguish from real values, such as `-1`, `0`, `""`, or `DateTimeOffset.MinValue`.
- Avoid filling gaps with believable defaults: `?? 0`, `GetValueOrDefault()`, using the result of `FirstOrDefault()` unchecked, `Convert.ToInt32(null)`, or ignoring a failed `TryParse`.
- Make absence visible in the signature with `T?`, a `TryX` method, a result type, or a case of a closed hierarchy — or throw if absence is a bug.
- When using a `bool` return value or member, keep it for names that already say what it means (such as `IsActive` or the result of `TryParse`). For enums that cross an API boundary, see [Enum parsing](#enum-parsing).

## Parsing at the boundary & OpenAPI schema honesty

- For HTTP boundaries, use `IParsable<T>` model binding for route and query values and a `JsonConverter` for parsed types in `[FromBody]` payloads (see [Parse, don't validate: custom parsed types](#parse-dont-validate-custom-parsed-types)).
- Give every parsed domain type a `JsonConverter`, even if it is only a route value today: once the type ends up in a response, a missing converter writes it as `{}` with no error. A parsed type that never leaves the host (such as a configuration value) doesn't need one.
- Configure `System.Text.Json` with `RespectRequiredConstructorParameters`, `RespectNullableAnnotations`, and a string-only enum converter so missing properties, `null`s into non-nullable properties, and numeric enum values fail deserialization instead of silently populating defaults (see [JsonSerializer nullability](#jsonserializerdeserialize-nullability-and-missing-properties)).
- Verify the published OpenAPI schema whenever you introduce a parsed type or strongly typed ID. Swashbuckle treats a class/record with no public properties as an empty object and treats `IParsable<T>` route/query parameters as plain strings unless mapped explicitly (e.g. `MapType<T>` plus an `IParameterFilter` for route/query parameters bound through `TryParse`).

## Enum parsing

There are some footguns when parsing enums that are worth spelling out.

```csharp
enum Test
{
    Foo = 0, // the default value when none is defined
    Bar = 1,
}

// From a string
Enum.TryParse<Test>("Foo", out var maybeEnum); // true

// From a number
Enum.TryParse<Test>("1337", out var maybeEnum); // true
```

`1337` was never defined, yet parsing succeeds: an enum's backing type is `int` by default, so every value from `int.MinValue` to `int.MaxValue` is a valid `Test` whether you wrote it or not. Narrowing the backing type (`enum Test : ushort`) shrinks the range but does not make undefined values invalid.

So when parsing from a number, check that the value is actually defined:

```csharp
Enum.TryParse<Test>("1337", out var maybeEnum) && Enum.IsDefined(maybeEnum); // false
```

For an enum that crosses an API boundary, also disable integer values in `JsonStringEnumConverter`, so the wire contract can't carry an undefined number in the first place.

## Parse, don't validate: custom parsed types

Sometimes an identifier should be validated before anything further in the application sees it ([Parse, don't validate](https://lexi-lambda.github.io/blog/2019/11/05/parse-don-t-validate/)), while API consumers still send a plain string. Since .NET 7 this is possible with [`IParsable<T>`](https://learn.microsoft.com/en-us/dotnet/api/system.iparsable-1) and [static abstract interface members](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/proposals/csharp-11.0/static-abstracts-in-interfaces). (Before .NET 7 the same could be done with a [type converter](https://learn.microsoft.com/en-us/dotnet/api/system.componentmodel.typeconverter).)

Take an Auth0 user id: `auth0|` followed by 24 lowercase hex characters. Parsed at the boundary, the endpoint below never sees an invalid one — route and query binding call `TryParse`, and a failure becomes `400 Bad Request` before the action runs:

```csharp
[HttpGet("{id}")]
public Ok<User> GetUserById(Auth0Id id)
{
    // id is guaranteed to be a valid Auth0 id here
}
```

Two pieces are needed, and the second is the one people forget:

1. **`IParsable<T>` with a private constructor**, so `Parse`/`TryParse` are the only way to obtain an instance.
2. **A `JsonConverter`** for request and response bodies, including dictionary keys. `System.Text.Json` ignores `IParsable<T>`, so without a converter a `[FromBody]` property is neither parsed nor rejected. Throw `JsonException` on invalid input, since that is what the model binder turns into a `400`; [any other exception becomes a `500`](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/converters-how-to#when-to-throw-which-exception-type). Describe the expected format in the message and never echo the rejected value, which may be a token or another secret.

`TryParse` may normalize input only where the domain defines the spellings as equivalent (for example, case-insensitive country codes). It composes with `[Required]` and nullable annotations like any other bound parameter.

## Type-safe IDs

When every id is a `Guid`, the compiler can't stop a user's id being passed where an order's id belongs, or the arguments of `Transfer(Guid from, Guid to)` being swapped. All the meaning lives in variable names and in your head.

Give each id its own type, for example with [StronglyTypedIds](https://github.com/andrewlock/StronglyTypedIds):

```csharp
using StronglyTypedIds;

[StronglyTypedId]
public partial struct UserId { }

[StronglyTypedId]
public partial struct OrderId { }
```

```csharp
void Ship(OrderId order) { ... }

Ship(userId);  // compile error: a UserId is not an OrderId
Ship(orderId); // fine

// PlaceOrder(UserId user, OrderId order) can no longer have its arguments swapped by accident
```

The same package's schema filter can document the wire format, so generated TypeScript (for example via openapi-typescript) types ids as `order_${string}` and the frontend gets the same guarantee. Verify the emitted schema rather than assuming it (see [the OpenAPI rule](#parsing-at-the-boundary--openapi-schema-honesty)).

## `.Single` and `.First` considered harmful

`.Single()` and `.First()` are convenient ways to assert that a sequence has exactly one or at least one element. The problem is debuggability: when they fail you get an `InvalidOperationException` with nothing about *which* sequence or object broke.

Prefer `SingleOrDefault()` (or `FirstOrDefault()`) plus an `UnreachableException` that names the invariant and the identifying fields:

```csharp
var singleItem = order.Lines.SingleOrDefault()
    ?? throw new UnreachableException(
        $"Expected order {order.Id} to have exactly one line, but it had {order.Lines.Count}."
    );
```

Say which invariant broke and include the fields that identify the object, but not the whole object: it may contain tokens, personal data, or other secrets that would end up in logs.

## `JsonSerializer.Deserialize` nullability and missing properties

`Deserialize<T>` is declared as returning `T?`. It returns `null` in exactly one case: the JSON value was literally `null`. Invalid content doesn't return `null` either — it produces the type's default values, silently.

```csharp
record Test(int Value);

JsonSerializer.Deserialize<Test>("null");          // null
JsonSerializer.Deserialize<Test>("""{"x":10}"""); // Test { Value = 0 }
```

For the `null` case, nothing distinguishes `T` from `T?`, so check and throw:

```csharp
JsonSerializer.Deserialize<Test>("null")
    ?? throw new UnreachableException("The JSON data was literally \"null\"");
```

Wrap that in a proxy for the `Deserialize` methods and ban the raw ones with the [Banned API analyzer](https://github.com/dotnet/roslyn/blob/main/src/RoslynAnalyzers/Microsoft.CodeAnalysis.BannedApiAnalyzers/BannedApiAnalyzers.Help.md).

For well-formed JSON that is missing properties, `RespectRequiredConstructorParameters` turns a silent default into a `JsonException`, which requires constructor-based types rather than public setters:

```csharp
public sealed class TestClass
{
    public int Value { get; }

    public TestClass(int value) => Value = value;
}

JsonSerializer.Deserialize<TestClass>(
    """{"x":10}""",
    new JsonSerializerOptions { RespectRequiredConstructorParameters = true }
); // JsonException: ... was missing required properties including: 'Value'.
```

Positional records work the same way, because their parameters become constructor parameters.

## Enforcing rules in .NET

- **Database access:** Never inject `DbContext` or `DbSet` into endpoints or controllers — enforce this with an architecture test. Instead, expose a repository with an `IQueryable<T>` (`AsNoTracking`) for reads plus only the minimal add/upsert methods needed, steering updates and deletes toward `ExecuteUpdate`/`ExecuteDelete` rather than tracked entities (see [Repositories expose IQueryable](./PERSISTENCE.md#repositories-expose-iqueryable)). Still pair that with database constraints for writers outside the codebase and concurrent cross-row rules.
- **Architecture tests:** Use reflection-based tests (collecting all violations and asserting `Assert.Empty(violations)`) for rules the compiler can't express across types — such as "every strongly typed ID has a private `Guid` constructor", "production types have no public setters or `init` accessors", "every parsed domain type declares a `JsonConverter`", or "every endpoint declares its authorization". Make every reflection query fail when it matches nothing (the architecture tests wrap selectors in `ArchitectureQuery.Required`), so an empty query can't let its rule pass without checking anything.

# Testing in .NET

Applying the testing rules from [CODING_STANDARDS.md](./CODING_STANDARDS.md) in .NET:

- **Drive HTTP endpoints through `TestServer`** and SignalR hubs through the test host. Drop down to unit tests only for standalone contracts like pure domain logic or shared converters.
- **Control time via `TimeProvider`** registered through DI instead of mocking around static clocks.
- **Don't mock repositories, `DbContext`, or `IQueryable`, and never use EF Core's `UseInMemoryDatabase`** — even Microsoft recommends against the in-memory provider; in-memory queries run as LINQ to objects and miss EF translation failures, constraints, transactions, and SQL semantics. Use a real database (Testcontainers).
- **No `InternalsVisibleTo`** or visibility changes added solely so tests can reach into production types.
- **Name tests after the rule they protect** (e.g. `EnumsShouldBeReturnedAsStrings`, `UnauthorizedAccessIsNotAllowedIfUseBearerTokenBeenCalled`).
