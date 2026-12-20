**Purpose:** Repo entry point for agents — which guides to follow, how to build, format, and test this repository, and where its enforced rules and reference implementations live.

# Read first

Follow these guides alongside the repo-specific notes below:

- [docs/CODING_STANDARDS.md](./docs/CODING_STANDARDS.md) — language-agnostic design principles, comments, and rule enforcement.
- [docs/TESTING_STANDARDS.md](./docs/TESTING_STANDARDS.md) — testing standards, choosing test cases, test code, and bugfix TDD.
- [docs/CSHARP.md](./docs/CSHARP.md) — C# and .NET conventions, footguns, analyzer enforcement, and testing practices.
- [docs/PERSISTENCE.md](./docs/PERSISTENCE.md) — database-engine-agnostic schema invariants, privileges, concurrency ownership, migrations, and persistence testing (read whenever modelling persisted data, schemas, migrations, or repositories).

When sources disagree, enforced configuration ([Directory.Build.props](./Directory.Build.props), [BannedSymbols.txt](./BannedSymbols.txt)) wins for anything that fails the build.

Apply the guides to the code you write or change. Code you move, extract, or expose to new callers counts as code you write. That includes making an internal type part of a package, a client library, or another project's API. Apply the guides to that code in full, even if you didn't change a line of it.

## Splitting work across agents

- Before handing work to several agents, settle what they will share (helpers, test utilities, data builders, naming) in one place, with one real use each agent can copy. See [Locality of change](./docs/CODING_STANDARDS.md#locality-of-change) for what belongs in the shared code.
- Shared code has one owner while the agents work. An agent that needs a shared helper changed or added reports it instead of writing its own copy in its files. Giving agents disjoint files to avoid conflicts must not turn into one copy of the same concept per agent.
- When an agent's report shows the same kind of mistake twice, turn it into a lint rule or architecture test before handing out more work (`docs/CODING_STANDARDS.md`, "Enforcing the rules").

## Commits

- PRs are always squashed on merge, but reviewers read a PR commit by commit. Make one commit per change a reviewer wants to see as a whole (e.g. turning on a compiler setting together with the fixes and docs it requires), and add a later change as a new commit on top instead of folding it into an earlier one. Don't spend effort beyond that: no rewording or reordering, and intermediate commits don't have to build. Only the branch head needs to build and pass.

# Commands

CSharpier is a local tool (`.config/dotnet-tools.json`), not a command on `PATH`. Run `dotnet tool restore` once per clone. To fix formatting in place, run `dotnet tool run csharpier format .`.

While iterating, run the narrowest useful tests: a single project or class (for example, `dotnet test --filter-class Shared.Host.Test.ParsedTypeTest`). Before finishing, run both checks from the repo root:

```bash
dotnet tool run csharpier check .        # CI formatting gate
dotnet build                             # compiles every project, including Example
dotnet test                              # builds and runs all tests
```

`dotnet test` builds the test projects and fails on any analyzer warning. `Shared.Host.Test` references `Example` (the architecture test inspects its controller), so `Example` is in the test graph; `dotnet build` still compiles the whole solution.

**Lock files.** `Directory.Build.props` sets both `RestorePackagesWithLockFile` and `RestoreLockedMode`. Adding a package or bumping a version makes restore fail until the lock file is regenerated:

```bash
dotnet restore --force-evaluate          # run this after ANY package change, and commit the lock file
```

That is the only place to pass an override. Every other restore stays in locked mode, so an unintended dependency change fails loudly instead of silently rewriting the graph.

`dotnet add package` restores implicitly, so in locked mode it fails with `NU1004` on the version it was just told to write. Pass `--no-restore` to any command that changes a version and then regenerate the lock files in the separate step above. That includes `dotnet outdated -u`, which shells out to `dotnet add package`:

```bash
dotnet outdated -u --no-restore          # bump versions without the implicit restore
dotnet restore --force-evaluate          # then regenerate the committed lock files
```

`--no-restore` also skips dotnet-outdated's restore preview, so it applies a major version that conflicts with another package without complaint. Review the report and run the full `dotnet test` afterwards. A failed upgrade can leave half-written lock files, which surface as `NU1101` rather than the underlying version conflict; fixing the versions and re-running `dotnet restore --force-evaluate` clears that (delete the lock files if it does not).

Packages are centrally versioned in `Directory.Packages.props`. Never put a `Version=` on a `PackageReference`.

# Repo map & reference implementations

- **Tests:** Extend `Shared.Host.Test` alongside any change, including the failure cases your change introduces.
- **Endpoints:** Put them in controller files in the entry project; `Example/Controllers/HelloController.cs` is the reference shape. `SharedHostBuilder.Build` already calls `AddControllers()`/`MapControllers()`, so a controller in the entry project is routed without extra registration.
- **Architecture tests:** `Shared.Host.Test/Architecture/` holds one file per rule, named after the rule it enforces. Each rule keeps its reflection selector next to the test, `ArchitectureAssemblies.cs` only locates the assemblies they inspect, and `ArchitectureQuery.Required` throws when a selector matches nothing so a rule can't pass without checking anything. See [`Shared.Host.Test/Architecture/README.md`](./Shared.Host.Test/Architecture/README.md) for how to add a rule. It enforces:
  - `ProductionTypesHaveNoPublicSetters` across `Shared.Domain` and `Shared.Host`
  - `DomainTypesHaveNoPublicInitAccessors` across `Shared.Domain` (host/API DTOs may use positional records / `init`)
  - `ParsedDomainTypesDeclareAJsonConverter` across `Shared.Domain`
  - `StronglyTypedIdsCanBeMappedByTheEntityFrameworkValueConverter` across `Shared.Domain`
  - `ControllerActionsShouldOnlyReturnTypedResults` across `Example` (each action's declared return type must be a typed `Microsoft.AspNetCore.Http.HttpResults` type, using `Results<...>` for several outcomes)
- **Parsed types & Swagger schema:** Read the "Parse, don't validate: custom parsed types" section of [docs/CSHARP.md](./docs/CSHARP.md#parse-dont-validate-custom-parsed-types) and declare string-backed domain types with the `RefinedString` package, copying `Shared.Domain/Auth0Id.cs` (rather than hand-writing parsing and converters). `JwtAudience` in `Shared.Host` shows a host-side refined string with a custom `Rule` (`StringOrUri`). For Swagger and JSON verification, see `AddRefinedStringsToSwaggerGen` in `Shared.Host/Swagger/Extensions.cs`, `DefaultOptions` in `Shared.Host/HostBuilder.cs`, `Shared.Host.Test/ResponseModelTest.cs`, `IsDocumentedAsAStringInSwagger` in `Shared.Host.Test/ParsedTypeTest.cs`, and `SerializesAndDeserializesAsPrefixedString` in `Shared.Host.Test/TypedIdTest.cs`.
- **Time:** The host registers `TimeProvider.System` once in `Shared.Host/HostBuilder.cs`. Tests override it via `customServices` — see `Shared.Host.Test/TimeProviderTest.cs`.
- **Analyzers:** `VSTHRD110` has one legitimate fire-and-forget pragma in `SharedHost.Dispose` (`Shared.Host/HostBuilder.cs`). Primary-constructor wrapping example: `SharedHost(WebApplication webApplication)`.
- **Nullability and LINQ:** See [null guards](./docs/CSHARP.md#what-the-build-enforces) and [LINQ cardinality](./docs/CSHARP.md#linq-cardinality).

# Where the rest of the house style lives

[README.md](./README.md) covers what the template ships; the portable C# rules live in [docs/CSHARP.md](./docs/CSHARP.md). Prefer extending one of those over duplicating guidance here.

- [docs/CSHARP.md](./docs/CSHARP.md) — C#/.NET conventions, ASP.NET Core patterns, language footguns, and testing practices.
- [docs/PERSISTENCE.md](./docs/PERSISTENCE.md) — schema invariants, write-path privileges, EF Core mapping and query patterns, and persistence testing.
- [README.md](./README.md) — the `Example` host and configuration content root, `Directory.Build.props`/`Directory.Packages.props`, CSharpier, the pipeline, the analyzer set, Entity Framework, and storing strongly typed IDs.
- [docs/RECORDS.md](./docs/RECORDS.md) — record equality and the reference-equality trap.
- [Directory.Build.props](./Directory.Build.props) / [BannedSymbols.txt](./BannedSymbols.txt) / [.editorconfig](./.editorconfig) — the enforced configuration. Read these rather than guessing at the rules.
