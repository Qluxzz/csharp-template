**Purpose:** Apply [CODING_STANDARDS.md](./CODING_STANDARDS.md) in C# and .NET. Start there for design decisions. See [PERSISTENCE.md](./PERSISTENCE.md#mapping-entities-and-queries-with-ef-core) for EF Core.

# Conventions

CSharpier owns formatting. Follow [.editorconfig](../.editorconfig) even where naming rules are suggestions. Use file-scoped namespaces with `using` directives outside, `_camelCase` for private fields and constants (including `static readonly`), and primary constructors for simple dependency wrappers.

## What the build enforces

[Directory.Build.props](../Directory.Build.props) treats warnings as errors:

- **No null-forgiving `!`** (`Nullable.Extended.Analyzer`). Express nullability in the signature, e.g. `[NotNullWhen(true)]` on a `TryParse` output. Reserve `?? throw new UnreachableException(...)` for an invariant the compiler can't prove. Name it and include a safe identifier, never secrets.
- **Forward `CancellationToken`** (`CA2016`) and **observe tasks** (`VSTHRD110`). Use `await` instead of blocking on `.Result` or `.Wait()`. Reserve fire-and-forget suppressions for teardown or disposal.
- **Inject `TimeProvider`.** [BannedSymbols.txt](../BannedSymbols.txt) bans `DateTime`, `DateTimeOffset.Now`/`UtcNow` and `TimeProvider.System`. Register the system clock once at startup, read `GetUtcNow()` at the operation boundary and pass `now` into pure decisions.

# Domain types

## Public setters considered harmful

Prefer records for data. No public `set` in production code. In `Shared.Domain`, use get-only properties assigned by explicit constructors, including nested cases and record structs. No `init` or positional records: `with { ... }` could change a value without rerunning its constructor checks. Return a new instance through the constructor, e.g. `order.Ship()`.

Host/API DTOs without constructor invariants may use positional records or `init`. Both `with` and get-only properties can still share mutable references. See [record equality and copying](./RECORDS.md).

## Struct defaults and closed cases

- `default(T)` bypasses every struct constructor, even a private one. If the zero value is invalid, prefer a reference type with controlled construction and reject unexpected `null` at the boundary.
- For [distinct cases](./CODING_STANDARDS.md#hard-to-misuse-abstractions), .NET 11 supports `union OrderResult(Placed, OutOfStock);`. Account for `default(OrderResult)`: its `Value` is `null`.
- To close a reference hierarchy, use an abstract **class** with only private constructors and sealed nested classes. An abstract **record** still gives external subclasses a protected copy constructor.

## Immutable collections

- Use `ImmutableArray<T>` for immutable data. It wraps a plain array, so reads and iteration are as fast as an array. Every `Add` or `SetItem` copies the whole array, so build it with `ImmutableArray.CreateBuilder<T>()` or `ToImmutableArray()`, not by adding items one at a time.
- `default(ImmutableArray<T>)` has no array inside it: `Length`, indexing and `foreach` throw. Check `IsDefault` where a default value can arrive, for example from deserialization or an uninitialized field.
- `ImmutableList<T>` is an AVL tree. It is slower to index and iterate and uses far more memory, so it is banned in [BannedSymbols.txt](../BannedSymbols.txt). Only use it for a large collection that changes one item at a time while old versions stay alive, such as history or snapshots. Suppress `RS0030` with a comment explaining why.
- Neither type has value equality. See [record equality and copying](./RECORDS.md).

## Type-safe IDs

Follow [`ExampleId`](../Shared.Domain/ExampleId.cs): `[StronglyTypedId]` on a partial struct. The [ID template](../Shared.Domain/guid-json.typedid) supplies the private `Guid Value` property and `Guid` constructor required by [EF mapping](../README.md#storing-type-safe-ids). For two parameters of the same ID type, use named arguments.

`default(ExampleId)` serializes with `Guid.Empty`, which the parser rejects. Use `ExampleId?` for absence and reject empty IDs where they can enter. Verify the [prefixed JSON and OpenAPI format](../Shared.Host.Test/TypedIdTest.cs); check generated client types separately.

## LINQ cardinality

`First()` requires at least one item; `Single()` requires exactly one. Their `OrDefault` variants return `default(T)` on empty input, which can look like a real value. `SingleOrDefault()` still throws on duplicates.

For an exactly-one invariant, report both failure cases with context. On a materialized list:

```csharp
if (order.Lines is not [var line])
    throw new UnreachableException($"Order {order.Id}: expected one line, got {order.Lines.Count}.");
```

For a query, materialize `Take(2)` once to distinguish zero, one and multiple rows without a separate count query.

## Hidden costs

Apply the [cost and batch API guidelines](./CODING_STANDARDS.md#hard-to-misuse-abstractions). When callers already have a batch, an operation that accepts it can build one lookup for all items or fetch the needed rows in one round trip. A loop over single-item calls can hide that opportunity.

- **Scans in loops.** A single scan is fine, and for small, fixed collections (enum values, a few config items) it beats hashing. Building a lookup costs a full pass plus allocations, so it pays off only when it serves many lookups. The problem is a scan inside a loop where both sizes grow with the data (active events, equipment, batch size), which turns into O(n·m) on a hot path. Judge by the largest expected size and how often the code runs (per message or request versus startup or admin), and remember that comparisons are not always cheap (record equality, `ToString()`, `.Values` copies). Prefer a store that keeps its index up to date over rebuilding one per call; use a local lookup when you don't own the collection: `ToDictionary` for unique keys (it throws on duplicates, which is the right behaviour when keys must be unique), `ToLookup` or `GroupBy` when keys repeat, `ToHashSet` for membership, and `FrozenDictionary`/`FrozenSet` for long-lived read-only tables. When the answer is unclear, measure with BenchmarkDotNet at realistic sizes.
- **`ConcurrentDictionary` snapshots.** `Values` and `Keys` take every lock and copy the whole dictionary, so they are banned in [BannedSymbols.txt](../BannedSymbols.txt). Iterate the dictionary itself (lock-free, not a snapshot), or suppress `RS0030` with a comment where you need a consistent snapshot. `Count` also takes every lock; use `IsEmpty` to check for emptiness.
- **Queries in loops (N+1).** One EF query per item becomes one database round trip per item. Fetch the set in one query, e.g. `Where(x => ids.Contains(x.Id))`, then build the lookup in memory.

# ASP.NET Core

## Controllers and typed results

Put [controllers](../Example/Controllers/HelloController.cs) in the entry project. Map domain outcomes to `TypedResults`. Declare the concrete `HttpResults` type (`Ok<T>`) or `Results<Ok<T>, NotFound>` for multiple outcomes, wrapped in `Task<...>` when asynchronous. Let the host's exception middleware handle unexpected failures.

The signature constrains the **action's return values**. Unused cases still compile. Binding, filters and middleware can add responses, e.g. `[ApiController]` can return `400` before the action runs. Verify HTTP behaviour against the emitted OpenAPI responses. Swagger only includes XML comments from assemblies whose XML files it loads.

## Parse, don't validate: custom parsed types

Apply the [boundary rules](./CODING_STANDARDS.md#parsing-at-the-boundary). For a string-backed domain type, declare it with the [RefinedString](https://www.nuget.org/packages/RefinedString) package, as in [`Auth0Id`](../Shared.Domain/Auth0Id.cs): `[RefinedString(Pattern = ..., Example = ...)] public sealed partial record T;`. The generator supplies the private constructor, `IParsable<T>`, and a `[JsonConverter]` that handles dictionary keys and throws `JsonException` (so the binder returns `400`) without echoing the input. Don't hand-write those members.

1. **Rules:** keep the pattern, lengths and example in the attribute, their one place. Use `Normalize` only for spellings the domain considers equivalent, and `Rule = typeof(...)` (an `IStringRule`) for checks a pattern can't express. Patterns are ECMAScript, and `$` doesn't match before a trailing newline.
2. **JSON:** every parsed domain type needs a `[JsonConverter]`, even if currently route-only; refined strings get one generated. A hand-written parsed type that isn't a string must declare its own. Host-only settings use refined strings too; [`JwtAudience`](../Shared.Host/JwtAudience.cs) shows a `Rule` for a check a pattern can't express.
3. **OpenAPI:** `AddRefinedStringsToSwaggerGen()` in [`AddSwagger`](../Shared.Host/Swagger/Extensions.cs) publishes every refined string as a string with its pattern and example, in bodies and route/query parameters, with no per-type registration. [Test the published schema and wire format](../Shared.Host.Test/ParsedTypeTest.cs), writing the expected pattern out rather than reading it from the type.

## JSON and enums

MVC, typed results and SignalR have separate serializer options. Apply the same [host defaults](../Shared.Host/HostBuilder.cs) to each and [verify all three](../Shared.Host.Test/JsonOptionsTest.cs).

- Malformed JSON throws `JsonException`. Missing members can silently default. `RespectRequiredConstructorParameters` rejects missing non-optional constructor arguments.
- `RespectNullableAnnotations` checks annotated members and constructor parameters. A root reference can still deserialize to `null` and `Deserialize<string[]>("[null]")` can succeed. Check both where the contract forbids nulls.
- `Enum.TryParse` accepts undefined numbers. For ordinary enums also check `Enum.IsDefined`; for flags check the allowed bits. Use `JsonStringEnumConverter` with `allowIntegerValues: false` for string-only JSON.

## Background services

`BackgroundService.ExecuteAsync` runs outside request middleware. An unhandled exception stops the host by default. Treat cancellation requested by the stopping token as shutdown. For other failures, log context and stop deliberately or retry with backoff. Check [what already committed](./CODING_STANDARDS.md#visible-state-and-effects) before repeating work.

# Enforcement and testing

- Follow the [enforcement ladder](./CODING_STANDARDS.md#enforcing-the-rules). First consider project boundaries and `internal` to restrict access. For structural contracts the compiler and analyzers can't check, such as the ID members the EF converter locates by reflection, follow the [architecture test recipe](../Shared.Host.Test/Architecture/README.md).
- Apply the [testing rules](./TESTING_STANDARDS.md) through `TestServer` for controllers and the test host for SignalR. [Replace `TimeProvider` through DI](../Shared.Host.Test/TimeProviderTest.cs). Use the [production database engine](./PERSISTENCE.md#testing-persistence), never EF Core's in-memory provider. Don't add `InternalsVisibleTo` for tests.
- When a test awaits code that waits on a `FakeTimeProvider`, advance the clock while awaiting, or the task never completes. Start the fake clock at the real current time.
- Pass `TestContext.Current.CancellationToken` to every call in a test that takes a token (xUnit1051).
- `WebApplicationFactory.Dispose` can return before the app has stopped watching files; dispose hosts and factories deterministically so leaked watchers don't fail later tests.
- After running tests through a filter, check that the summary reports the expected test count: a filter that matches nothing passes.
