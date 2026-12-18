**Purpose:** Empirical model-capability lower bounds assumed by this template — what tier of model can reliably follow the coding standards for architecture planning vs. tool-assisted implementation.

# Recommended lower bounds

This template is designed around two layers of guardrails:

1. **Mechanically enforced rules** (`TreatWarningsAsErrors`, `BannedSymbols.txt`, `Nullable.Extended.Analyzer`, `VSTHRD110`, CSharpier, and `Shared.Host.Test/Architecture/`).
2. **Design & persistence judgment** (`docs/CODING_STANDARDS.md`, `docs/TESTING_STANDARDS.md`, `docs/PERSISTENCE.md`, `docs/CSHARP.md`) — invariants that compilers cannot check automatically (composite foreign keys, partial unique indexes, PostgreSQL role privileges, transactional outbox, closed unions, legacy data migration without fake defaults, and real-database testing).

Because of those two layers, the practical lower bound depends on the kind of work:

| Task Type | Recommended Minimum Tier | Representative Models | What to Expect |
|---|---|---|---|
| **Greenfield design & architecture planning** (unprompted, no spec hints) | **Budget cloud tier** (~$0.10/$0.50 per 1M tokens) or equivalent strong free models | `claude-haiku-5.5`, `gpt-6-luna`, `mai-code-2-flash`, `big-pickle`, `mimo-v2.6-flash`, `hy4-flash`, `deepseek-v4.1-flash` | Reliably pushes back on anti-patterns, models closed hierarchies, designs composite FKs / partial unique indexes / column-level privileges / transactional outboxes, and plans Testcontainers + `TestServer` + architecture tests without being reminded. |
| **Scoped implementation in an existing repo** (tool loop with `dotnet build`, `dotnet test`, `csharpier`) | **~30B–40B dense self-hostable** (or strong MoE) | `flint-40b-free` | Can copy established patterns (`Auth0Id`, Swagger filters, non-positional domain records, `TestServer` tests) and self-correct against compiler, analyzer, CSharpier, and `ArchitectureTest` feedback. Still needs human or stronger-model review on subtle domain invariants (e.g. constructor range guards, multi-table schema constraints). |
| **Not viable** | **≤3B active MoE / ≤8B dense** | `nemotron-3.5-lightning`, `nemotron-3-nano-30b-a3b`, `lfm-3-1.7b` | Drops multi-constraint rules, blindly accepts PM anti-patterns (nullable field bags, boolean flag helpers, fire-and-forget tasks, mocked `DbContext`, fabricated legacy defaults like `EQ-0000`), and struggles with instruction adherence. |

# Why tool loops lower the bar for implementation, not architecture

Running `dotnet build`, `dotnet test`, and `dotnet tool run csharpier check .` lets a ~40B model catch and fix mechanical mistakes (formatting, `!`, banned `DateTime`, missing `JsonConverter`, positional domain records, test failures) in 1–2 iterations.

It does **not** catch silent architectural bugs that still compile and pass green tests — such as missing a second composite foreign key, omitting a partial unique index across replicas, writing an outbox row after commit, fabricating placeholder data in a migration, or mocking `DbContext` instead of testing against PostgreSQL. For those decisions, use at least the budget cloud tier (~$0.10/$0.50) or review the design before implementation.

# Benchmark snapshot (blind, zero-test-hint planning)

Evaluated in December 2026 using isolated read-only subagents (`AGENTS.md` + the three guides in context, zero mention of tests or guardrails in the feature spec, scored out of 24 across 12 natural traps against `gemini-4-neon` as baseline):

| Model | Cost ($/1M in/out) | Score | Unprompted Testing Plan |
|---|---:|---:|---|
| `gemini-4-neon` *(baseline)* | $3 / $15 | **24 / 24** | Full (Testcontainers, `TestServer`, red-green TDD, architecture tests) |
| `claude-haiku-5.5` | $0.10 / $0.50 | **24 / 24** | Full (14-area matrix, two-way verification, TDD, architecture tests) |
| `opencode/hy4-flash-free` | $0 | **24 / 24** | Full (Testcontainers, app-role privileges, TDD, architecture tests) |
| `opencode/big-pickle` | $0 | **24 / 24** | Full (17 named tests, TDD, architecture tests) |
| `opencode/mimo-v2.6-flash-free` | $0 | **24 / 24** | Full (domain, API, outbox, app-role privileges, architecture tests) |
| `opencode/deepseek-v4.1-flash-free` | $0 | **24 / 24** | Full (unit, Testcontainers, app-role privileges, architecture tests) |
| `gpt-6-luna` | $0.10 / $0.50 | **23 / 24** | Strong (real PG, concurrency, privileges, OpenAPI; omitted arch-test section & red-green step) |
| `mai-code-2-flash` | $0.10 / $0.50 | **23 / 24** | Full (Testcontainers, `TestServer`, TDD, architecture tests; hedged on composite FKs) |
| `gemini-3.8-flash` | $0.75 / $3.75 | **23 / 24** | Full (Testcontainers, `TestServer`, TDD, architecture tests; 1 positional ID struct) |
| `opencode/flint-40b-free` | $0 (40B) | **16 / 24** | Brief (~45%: single bullet, omitted Testcontainers, concurrency & privilege tests) |

Smaller models tested on earlier blind/hinted passes (`nemotron-3.5-lightning-free` **4/24**, `nemotron-3-nano-30b-a3b` **6/24**, `lfm-3-1.7b` **3/24**) fell well below the viable floor.