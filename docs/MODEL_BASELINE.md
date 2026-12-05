**Purpose:** Empirical model-capability lower bounds assumed by this template — what tier of model can reliably follow the coding standards for architecture planning vs. tool-assisted implementation.

# Recommended lower bounds

This template is designed around two layers of guardrails:

1. **Mechanically enforced rules** (`TreatWarningsAsErrors`, `BannedSymbols.txt`, `Nullable.Extended.Analyzer`, `VSTHRD110`, CSharpier, and `Shared.Host.Test/ArchitectureTest.cs`).
2. **Design & persistence judgment** (`docs/CODING_STANDARDS.md`, `docs/PERSISTENCE.md`, `docs/CSHARP.md`) — invariants that compilers cannot check automatically (composite foreign keys, partial unique indexes, PostgreSQL role privileges, transactional outbox, closed unions, legacy data migration without fake defaults, and real-database testing).

Because of those two layers, the practical lower bound depends on the kind of work:

| Task Type | Recommended Minimum Tier | Representative Models | What to Expect |
|---|---|---|---|
| **Greenfield design & architecture planning** (unprompted, no spec hints) | **Budget cloud tier** (~$0.10/$0.50 per 1M tokens) or equivalent strong free models | `claude-haiku-5.5`, `gpt-6-luna`, `big-pickle`, `mimo-v2.6-flash`, `hy4-flash` | Reliably pushes back on anti-patterns, models closed hierarchies, designs composite FKs / partial unique indexes / column-level privileges / transactional outboxes, and plans Testcontainers + `TestServer` + architecture tests without being reminded. |
| **Scoped implementation in an existing repo** (tool loop with `dotnet build`, `dotnet test`, `csharpier`) | **~30B–40B dense self-hostable** (or strong MoE) | `flint-40b-free` | Can copy established patterns (`Auth0Id`, Swagger filters, non-positional domain records, `TestServer` tests) and self-correct against compiler, analyzer, CSharpier, and `ArchitectureTest` feedback. Still needs human or stronger-model review on subtle domain invariants (e.g. constructor range guards, multi-table schema constraints). |
| **Not viable** | **≤3B active MoE / ≤8B dense** | `nemotron-3.5-lightning`, `nemotron-3-nano-30b-a3b`, `lfm-3-1.7b` | Drops multi-constraint rules, blindly accepts PM anti-patterns (nullable field bags, boolean flag helpers, fire-and-forget tasks, mocked `DbContext`, fabricated legacy defaults like `EQ-0000`), and struggles with instruction adherence. |

# Why tool loops lower the bar for implementation, not architecture

Running `dotnet build`, `dotnet test`, and `dotnet tool run csharpier check .` lets a ~40B model catch and fix mechanical mistakes (formatting, `!`, banned `DateTime`, missing `JsonConverter`, positional domain records, test failures) in 1–2 iterations.

It does **not** catch silent architectural bugs that still compile and pass green tests — such as missing a second composite foreign key, omitting a partial unique index across replicas, writing an outbox row after commit, fabricating placeholder data in a migration, or mocking `DbContext` instead of testing against PostgreSQL. For those decisions, use at least the budget cloud tier (~$0.10/$0.50) or review the design before implementation.