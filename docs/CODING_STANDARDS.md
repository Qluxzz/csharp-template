**Purpose:** Language-agnostic coding standards, design principles, rule enforcement, and testing practices meant to be reused across projects in any language.

# Working in a codebase

- **Read before writing.** Inspect the existing code and tests before changing behaviour; these standards do not authorize rewriting unrelated code.
- **Follow established patterns** unless the task is specifically to change them.
- **Keep changes minimal and coherent.** Don't fold unrelated cleanup into a task — mention it instead. Do delete helpers your change orphans, and check whether anything still referencing them is needed.
- **Test changed behaviour**, including every failure case you introduce.
- **Enforced tooling wins.** When docs disagree with build, linter, or static-analysis rules that fail the build, follow the enforced config.
- **Report what you didn't run.** Never imply work is verified if a check was skipped.

# Coding style

Judge design choices against three goals (enforced build/linter rules still apply):

1. **Top-to-bottom readability** — follow code without jumping across helpers or tracing flags.
2. **Hard-to-misuse abstractions** — callers do the right thing without memorizing rules the abstraction could carry.
3. **Explicit effects** — pure decisions return the same result for the same inputs; clock reads, I/O, and mutation are visible.

**Start with the clearest design that meets the requirement.** Add structure only when it prevents a plausible mistake or removes a repeated caller decision — and only when the benefit outweighs what callers must construct, convert, or keep in sync.

Background reading (not rules): [Carmack on inlined code](https://cbarrete.com/carmack.html) · [The wrong abstraction](https://sandimetz.com/blog/2016/1/20/the-wrong-abstraction) · [Hard to misuse](https://ozlabs.org/~rusty/index.cgi/tech/2008-03-30.html) · [Illegal states unrepresentable](https://fsharpforfunandprofit.com/posts/designing-with-types-making-illegal-states-unrepresentable/) · [Impossible states impossible](https://www.youtube.com/watch?v=IcgmSRJHu_8) · [Primitive obsession](https://refactoring.guru/smells/primitive-obsession) · [Parse, don't validate](https://lexi-lambda.github.io/blog/2019/11/05/parse-don-t-validate/) · [Confident code](https://practicingruby.com/articles/confident-ruby).

## Straight-through code

- **A helper's name must earn the jump.** Inline single-use helpers so sequential steps read top to bottom. Keep a helper when its name explains intent the code doesn't, isolates an invariant, or prevents deep nesting.
- **Shared code must stay simple for every caller.** Share code while callers follow the same path. Once a shared helper grows per-caller parameters and branches (test: a parameter every caller passes the same value for, or that only picks one branch), inline it back into callers, delete unused parts, and extract only what is genuinely shared. Duplication beats a bad abstraction; sunk cost is no reason to keep it.

## Hard-to-misuse abstractions

For any type, function, or endpoint, ask *what must a caller remember, and what breaks if they don't?* Prefer stronger guarantees (Rusty Russell's scale):

1. **Misuse cannot compile** (or fails static checks).
2. **The obvious usage is the right usage.**
3. **Misuse fails immediately and loudly at the boundary.**

Redesign abstractions that require reading docs/implementation to avoid silent mistakes — especially primitive obsession, piecemeal validation ("shotgun parsing"), and flag arguments.

- **Accept only domain-valid values.** Ask whether every primitive value is valid: strings allow `""`, whitespace, 1 MB blobs, control chars, and *Moby Dick*; integers allow `0`, negatives, and max int; raw UUIDs allow another entity's ID. Wrap formats, ranges, and identities in parsed domain types when misuse is costly. Use a local guard when a value is checked and consumed in one place.
- **Model valid combinations as closed union cases.** Replace mutually dependent nullable fields, status-dependent fields, or discriminator flags with a closed sum type / discriminated union where invalid states cannot be constructed. The example below makes "neither an email nor an address" impossible, because no case represents it:

  ```text
  ContactInfo = EmailOnly(Email) | PostOnly(PostalAddress) | EmailAndPost(Email, PostalAddress)
  Contact { name: string, contactInfo: ContactInfo }
  ```

- **One owner per fact; derive everything else.** Never store redundant data that can disagree (e.g. `lines` + `total`, or `status` alongside the fields that determine it). Compute derived values. Across artifacts, let backend types own the API contract and generate OpenAPI/client types from them; when duplication is unavoidable, test that the copies match. (DRY means one source of truth per piece of knowledge, not deduplicating similar code.)
- **Make call-site values self-describing.** Avoid opaque boolean flags like `export(report, true)`. First ask if it should be two functions; otherwise use a named argument or a two-value enum (`Compression.Enabled`, which also extends cleanly). Use union cases (not enums) when a flag controls which fields exist. Booleans are fine when the name states the meaning (`isActive`, `tryParse`).
- **Eliminate "remember to" steps.** Require mandatory inputs at construction, combine inseparable steps into one operation, and ensure zero/default values are either valid or unrepresentable. Distinct ID types prevent mixing `OrderId` and `AccountId`, not swapping two `AccountId`s — use named arguments (`transfer(from: payerId, to: payeeId)`), or role types (`SourceAccountId`) when preserving an earlier role, not ad-hoc wrappers right before a call.
- **Take only the data a function uses.** Fewer parameters are better: zero is best, then one. Don't pass a whole object when the function reads one or two of its fields. Pass those fields. The signature then shows what the function depends on, tests don't have to build unrelated data, and changing the object's shape doesn't ripple into code that never cared about it. Keep the field's real type when you pull it out (pass `UserId`, not `user.id.toString()`), so you don't trade a wide parameter for a primitive. Pass the whole object when the function works with it as a unit: it upholds an invariant across its fields, or it really does use most of them. A long list of extracted fields is a sign the function does too much, not a reason to pass the object back in.
- **Model the domain, not today's caller.** Don't add flags or optional fields to a domain type just to convenience one function.
- **Show every outcome in the signature.** Return expected failures as values (typed result, union, or typed HTTP response); reserve exceptions for bugs and unrecoverable states. Never return indistinguishable sentinels (`-1`, `0`, `""`, min timestamp, placeholder year `2000`) or hide gaps with believable defaults (coalescing missing values to `0`, unchecked first-or-default, null-to-zero conversions, ignoring failed parses). Make absence explicit (nullable/optional, try-parse, result/union) or fail loudly if it's a bug. Defaults are valid only when domain-defined (e.g. empty cart = `0`).
- **Repeated checks mean the type is wrong.** If multiple call sites repeat the same null check, guard, or branch, parse once into a stronger type or move the behaviour onto the type.

### Parsing at the boundary

- **Parse once, where data crosses a trust boundary.** The boundary is wherever data arrives from something you don't control — HTTP requests and responses, URL params, user inputs, RPC/real-time hubs, queues, other services, storage/DB rows, config, files, CLI args — not every call between your own types. Convert it into domain types or reject it explicitly before acting, then pass typed values inward: inside the boundary the type is the guarantee, so a repeated check means the parse happened in the wrong place. (Well-formed input can still fail domain rules, e.g. out of stock.)
- **Migrate existing data and clients before tightening parsers.** Check stored data, in-flight messages, and active clients first, and migrate them in the same change — otherwise old data fails to load and clients break with `400`s. Keep the boundary parser strict to the canonical format rather than silently normalizing malformed inputs on every read; repair legacy data in the migration instead.
- **Keep published schemas honest.** Parsed domain types must document their actual wire primitive (string/integer) in OpenAPI/schemas so generated clients don't change. Verify emitted schemas; never guess.

## Visible state and effects

- **Pure decisions take inputs and return values.** Pass needed state explicitly instead of reading/mutating ambient state. Read the clock from an injected clock at the operation boundary and pass `now` into pure logic (`isExpired(expiresAt, now)`). Mostly pure captures almost all the value; don't contort code chasing 100% purity.
- **Consolidate side effects.** Decide with pure logic, then perform the effect in one place rather than scattering conditional effects.
- **Return copies of value-like data.** Shared mutable references break value equality and surprise callers. Private internal mutation for genuinely mutable domain state is fine.

# Comments

- **Explain only the *why* code cannot express** — protocol/library constraints, domain rules, deliberate trade-offs, or invariants the types can't carry. Never restate the code. Doc comments (`///`, `/** ... */`) follow the same rule: don't summarize fields, parameters, return values, types, defaults, or behavior already apparent from their declarations and signatures.
- **Put conditions and qualifications first.** When documenting conditional behavior, state the condition before its consequence. Prefer short, direct sentences over descriptions that defer important context until the end.
- **Never narrate changes in source code.** "Before/after" rationale belongs in commits and PRs. Always explain *why* an "impossible" branch cannot happen instead of leaving a bare throw/panic. If the same comment repeats across types, turn it into a rule or test.

# Enforcing the rules

Testing is good; making violations impossible is better. Prefer the earliest clear check (and when data outlives the process, pair the type system with persistence-layer constraints as peers):

1. **Type system:** Catch misuse at compile time (strongly typed IDs, immutable types, typed response variants, parsed types).
2. **Static analyzers, linters, or banned-API rules:** Turn "never call X" into a build error.
3. **Architecture tests:** Structural tests for cross-type/module rules compilers can't express (e.g. immutable domain types, endpoint auth declarations, forbidden layer imports).
   - State *why* the rule exists (link docs/code that depend on it).
   - Collect and report *all* violations in one assertion; temporarily introduce a violation to verify the error names it.
   - Include *how to fix the violation* (or the reference type/doc to follow) in the failure message so humans and coding agents can self-correct on the first failing test run.
   - Don't let a rule pass on an empty query: make every discovery query fail when it finds nothing.
   - Graduate repeated mistakes: whenever a structural convention is missed more than once (in review or by an agent), turn it into an analyzer rule or architecture test instead of adding more prose.
4. **Runtime guards:** Best for runtime-state or single-site rules. Check close to where facts are known; explain the invariant in a comment and error message. Include identifying context for *which* invariant broke, but never log secrets.

**One mechanism rarely closes a rule.** Enumerate every mutation or write path (e.g. setter, copy-with-override, API payload, persistence write) and verify each path is covered. Treat "there's a guard somewhere" as open, not closed.

**Record unenforced truths.** When a rule relies on human process or external agreements, document it in the repo (a local comment, or a short doc under `docs/` for system-wide rules): what is true, why, what breaks if violated, and what checks it (or that nothing does — marking work to move up this list).

# Bugfixes

Follow red-green TDD: write a failing test reproducing the bug, confirm it fails on the **wrong observable outcome** (not a missing method, changed signature, or internal call), implement the fix, and confirm it passes.

# Tests

Tests pin down observable behaviour so internals can refactor freely. A test broken by a correct refactor sits at too low a level — move it up instead of rewriting it against new internals. Change tests only when behaviour or boundary contracts change (UI behaviour, API payloads, messages, events, responses, OpenAPI schemas).

- **Test at the highest fast level** (rendered UI/component, in-process HTTP test server, hub, or message handler). Drop to unit tests only for standalone contracts (complex pure domain logic, shared serializers) via their public API. Never test private helpers or internal state.
- **Assert outcomes** — return values, rendered or persisted state, responses, schemas, and boundary outputs. Never assert which in-process collaborators were called, how often, or in what order.
- **Mock only what you don't own** — external systems, network/API clients, and the clock. Run in-process collaborators for real (or use fakes); asserting a call on a boundary mock is fine when that outbound call *is* the behaviour.
- **Don't shape production code for tests** — no test-only visibility escapes, flags, or parameters.
- **Name tests after the rule they protect**, not the method under test.
- **Verify both directions before finishing:** would the test pass under a different correct implementation, and fail if the behaviour broke? If unsure, briefly break the code to confirm failure, then revert and rerun.
