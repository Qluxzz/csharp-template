**Purpose:** Language-agnostic coding standards, design principles, rule enforcement, and testing practices meant to be reused across projects in any language.

# Working in a codebase

- **Read before writing.** Inspect the existing code and tests before changing behaviour; these standards do not authorize rewriting unrelated code.
- **Follow established patterns** unless the task is specifically to change them.
- **Keep changes minimal and coherent.** Don't fold unrelated cleanup into a task — mention it instead. Do delete helpers your change orphans, and check whether anything still referencing them is needed.
- **Test changed behaviour**, including every failure case you introduce.
- **Enforced tooling wins.** When docs disagree with build, linter, or static-analysis rules that fail the build, follow the enforced config.
- **Report what you didn't run.** Never imply work is verified if a check was skipped.

# Coding style

Judge a design by tracing one real operation and one plausible change to its rules:

1. **Top-to-bottom readability** — can I follow the decisions in order without opening every helper or tracing flags?
2. **Hard-to-misuse abstractions** — what must a caller remember that the type or operation could guarantee instead?
3. **Explicit effects** — where does the operation read the clock, do I/O, or mutate state? What has already happened if a step fails?
4. **Locality of change** — if a business rule changes, can I change it in one place without tracking down every caller or changing unrelated behaviour?

**Protect the guarantees first.** Domain invariants, published contracts, and enforced rules must hold. Where this guide says *prefer*, follow that default unless it makes a specific workflow harder to follow, a call easier to misuse, or a rule harder to change. A single caller, a repeated check, or a flag is a signal to inspect the code, not sufficient reason to refactor it.

**Start with the clearest design that meets the requirement.** Add structure only when it prevents a plausible mistake, removes a repeated decision, or lets a reader safely ignore a detail — and only when the benefit outweighs what callers must construct, convert, or keep in sync.

**Design a shared abstraction before its callers multiply.** When several pieces of work will use the same helper, builder, or data shape, sketch it once, write one real use of it, and check both against the questions above before building the rest. A helper grown from its first caller carries that caller's assumptions, and every later caller either copies it or adds an option to it.

Background reading (not rules): [Carmack on inlined code](https://cbarrete.com/carmack.html) · [The wrong abstraction](https://sandimetz.com/blog/2016/1/20/the-wrong-abstraction) · [Hard to misuse](https://ozlabs.org/~rusty/index.cgi/tech/2008-03-30.html) · [Illegal states unrepresentable](https://fsharpforfunandprofit.com/posts/designing-with-types-making-illegal-states-unrepresentable/) · [Impossible states impossible](https://www.youtube.com/watch?v=IcgmSRJHu_8) · [Primitive obsession](https://refactoring.guru/smells/primitive-obsession) · [Parse, don't validate](https://lexi-lambda.github.io/blog/2019/11/05/parse-don-t-validate/) · [Confident code](https://practicingruby.com/articles/confident-ruby).

## Straight-through code

**A helper's name must earn the jump.** Prefer inline steps when the reader would have to open the helper to follow the workflow. Keep a helper, even with one caller, when it names a decision, isolates an invariant, or prevents deep nesting.

```text
order = loadOrder(id)
price = calculatePrice(order)
invoice = createInvoice(order, price)
saveInvoice(invoice)
```

To see when the invoice is saved, the reader needn't know how prices are rounded. Keep the rounding rule behind `calculatePrice`. If the reader has to open `calculatePrice` to discover that it also writes to the database, move that write into the workflow and name it explicitly.

## Locality of change

- **Share rules that must change together.** If quotes and invoices must round identically, give them one rounding rule. If a trial and a refund window both happen to last 14 days, keep the two policies independent. Duplication beats coupling unrelated decisions.
- **Trace parameters back to callers.** If every caller passes the same value, ask who owns that choice. Remove a parameter fixed by the helper's own rule. Keep a genuine input even if today's invoices all happen to use the same currency. If a flag selects unrelated workflows, move the distinct steps back to the callers or give each workflow its own function. Keep any genuinely shared rule in one place.
- **One owner per fact; derive everything else.** Compute a cart's `total` from its `lines` rather than letting callers set both. Likewise, derive `status` when the other fields fully determine it. For an API contract, choose one authoritative definition (e.g. backend types or a schema) and generate the other representations from it. When duplication is unavoidable, test that the copies agree.

## Hard-to-misuse abstractions

For any type, function, or endpoint, prefer stronger guarantees (Rusty Russell's scale):

1. **Misuse cannot compile** (or fails static checks).
2. **The obvious usage is the right usage.**
3. **Misuse fails immediately and loudly at the boundary.**

Redesign abstractions that require reading docs/implementation to avoid silent mistakes — especially primitive obsession, piecemeal validation ("shotgun parsing"), and flag arguments.

- **Accept only domain-valid values.** Ask whether every primitive value is valid: strings allow `""`, whitespace, 1 MB blobs, control chars, and *Moby Dick*; integers allow `0`, negatives, and max int; raw UUIDs allow another entity's ID. Wrap formats, ranges, and identities in parsed domain types when misuse is costly. Use a local guard when a value is checked and consumed in one place.
- **Prevent invalid combinations at construction.** Prefer a closed sum type / discriminated union when each case determines which fields exist or which operations are allowed. If contact combinations have distinct behaviour, these cases also make "neither an email nor an address" impossible:

  ```text
  ContactInfo = EmailOnly(Email) | PostOnly(PostalAddress) | EmailAndPost(Email, PostalAddress)
  Contact { name: string, contactInfo: ContactInfo }
  ```

  If channels are independent and the only rule is "at least one way to reach the contact", prefer a collection that guarantees at least one valid entry (`NonEmptyList<ContactMethod>`). With five channels, enumerating all 31 non-empty combinations would obscure that one rule.

- **Make call-site values self-describing.** Avoid opaque boolean flags like `export(report, true)`. First ask if it should be two functions; otherwise use a named argument or a two-value enum (`Compression.Enabled`). Prefer union cases when a choice determines which fields exist. Booleans are fine when the name states the meaning (`isActive`, `tryParse`).
- **Eliminate "remember to" steps.** Require mandatory inputs at construction, combine inseparable steps into one operation, and ensure zero/default values are either valid or unrepresentable. Distinct ID types prevent mixing `OrderId` and `AccountId`, not swapping two `AccountId`s — use named arguments (`transfer(from: payerId, to: payeeId)`), or role types (`SourceAccountId`) when preserving an earlier role, not ad-hoc wrappers right before a call.
- **Take only the data a function uses.** If it needs just the user's ID, pass `UserId`, not the whole user or `user.id.toString()`. The signature shows the dependency and callers needn't construct unrelated data. Pass an object when the function works with it as a unit, e.g. it relies on an invariant across fields or uses most of them. If the parameter list grows, check whether the fields form a domain value or the function has several responsibilities.
- **Model the domain, not today's caller.** Don't add flags or optional fields to a domain type just to make one call convenient.
- **Make expected outcomes explicit in the contract.** In domain code, prefer returning expected failures such as `OutOfStock` as values (typed result or union) and reserving exceptions for bugs and unrecoverable states. Translate outcomes at the boundary using the framework's contract, e.g. return a typed HTTP response or throw the specific decoding exception that the framework maps to `400` for malformed input.
- **Make cost visible in the contract.** An operation that looks cheap must be cheap: properties and indexers should be O(1) and must not lock or copy. Expose expensive work as an explicitly named method (`SnapshotValues()`, `FindAll…`). Key collections and stores by the identity callers actually look up (`TryGet(target, eventType)`), so the efficient path is the easiest one to write. If callers keep building their own dictionaries or scanning with a first-match search, the abstraction is missing that key.
- **Distinguish absence from a value.** Never return indistinguishable sentinels (`-1`, `0`, `""`, min timestamp, placeholder year `2000`) or hide gaps with believable defaults (coalescing missing values to `0`, unchecked first-or-default, null-to-zero conversions, ignoring failed parses). Make absence explicit (nullable/optional, try-parse, result/union) or fail loudly if it's a bug. Defaults are valid only when domain-defined (e.g. empty cart = `0`).

### When checks repeat

Inspect what the callers are deciding before moving the check:

- **The same invariant:** if callers keep checking email syntax, parse once into `Email` and pass that guarantee inward.
- **The same business rule:** if callers decide whether cancellation is allowed, give the decision one owner (`canCancel(order, now)`). Re-evaluate it against current state when cancelling; the answer can change over time.
- **Different responses to a valid state:** a profile page can show "no email" while a notification handler skips email delivery. Keep those branches with their callers. An optional `Email` already expresses the valid states.

### Parsing at the boundary

- **Parse once, where data crosses a trust boundary.** The boundary is wherever data arrives from something you don't control — HTTP requests and responses, URL params, user inputs, RPC/real-time hubs, queues, other services, storage/DB rows, config, files, CLI args — not every call between your own types. Convert it into domain types or reject it explicitly before acting. Rely on the guarantees those types carry: a valid product ID says nothing about current stock.
- **Migrate before rejecting previously valid inputs.** Check stored data, in-flight messages, and active clients. If they can move together, migrate them in the same change. For independent deployments, support both documented formats in readers first, then switch writers and migrate existing data. Retire the old format only after verifying that clients have switched and old messages have drained. Keep each parser strict; repair malformed data rather than silently normalizing it on every read.
- **Keep published schemas honest.** Parsed domain types must document their actual wire primitive (string/integer) in OpenAPI/schemas so generated clients don't change. Verify emitted schemas; never guess.

## Visible state and effects

- **Pure decisions take inputs and return values.** The same inputs give the same result. Pass needed state explicitly instead of reading/mutating ambient state. Read the clock from an injected clock at the operation boundary and pass `now` into pure logic (`isExpired(expiresAt, now)`). Mostly pure captures almost all the value; don't contort code chasing 100% purity.
- **Consolidate side effects.** Decide with pure logic, then perform the effect in one place rather than scattering conditional effects.
- **Make partial failure explicit.** For each step that can fail, identify what must commit together, what the caller sees, and who can safely retry which step. If an order requires a confirmation, [save the order and the intent to notify in one transaction](./PERSISTENCE.md#database-coordination-vs-single-process-ownership). Once it commits, report the order as placed. If delivery fails, the sender retries the notification without placing a second order.
- **Keep value-like data safe to share.** Return immutable values or defensive copies. Shared mutable references break value equality and surprise callers. Private internal mutation for genuinely mutable domain state is fine.

# Comments

- **Explain only the *why* code cannot express** — protocol/library constraints, domain rules, deliberate trade-offs, or invariants the types can't carry. Never restate the code. Doc comments (`///`, `/** ... */`) follow the same rule: don't summarize fields, parameters, return values, types, defaults, or behavior already apparent from their declarations and signatures.
- **Put conditions and qualifications first.** When documenting conditional behavior, state the condition before its consequence. Prefer short, direct sentences over descriptions that defer important context until the end.
- **Never narrate changes in source code.** "Before/after" rationale belongs in commits and PRs. Always explain *why* an "impossible" branch cannot happen instead of leaving a bare throw/panic. If the same explanation repeats across types, document the rule at its owner and consider [enforcing it](#enforcing-the-rules).

# Enforcing the rules

**Making misuse impossible is better than detecting it later.** For each way a rule can be broken, work down this list in order. Use the first mechanism that reliably covers that path. When a mistake recurs, start at the top again.

1. **Type system:** Shape the API so misuse can't compile (strongly typed IDs, parsed domain types, immutable values, closed unions, typed results). Ask *what can callers still get wrong with valid inputs?* Two valid dates can be out of order. If `start <= end` must hold, require an immutable `DateRange` that enforces it at construction.
2. **Static analyzers, linters, or banned-API rules:** When a call type-checks but violates a project rule (e.g. reading the system clock directly), make it a build error.
3. **Architecture tests:** Check structural rules across types or modules when no suitable compiler or analyzer check exists (e.g. every mapped type must have the constructor a loader looks up by reflection).
   - State *why* the rule exists (link docs/code that depend on it).
   - Collect and report *all* violations in one assertion; temporarily introduce a violation to verify the error names it.
   - Include *how to fix the violation* (or the reference type/doc to follow) in the failure message so humans and coding agents can self-correct on the first failing test run.
   - Don't let a rule pass on an empty query: make every discovery query fail when it finds nothing.
4. **Runtime guards:** Best for runtime-state or single-site rules. Check close to where facts are known; explain the invariant in a comment and error message. Include identifying context for *which* invariant broke, but never log secrets.

**Before adding an analyzer or architecture test,** name a concrete failure the higher rungs can't prevent. Add the check only if it reliably distinguishes violations from valid alternatives and the rule is stable enough to justify maintaining it. Use code review for judgement calls such as whether to inline a helper.

**One mechanism rarely closes a rule.** Enumerate every mutation or write path (e.g. setter, copy-with-override, API payload, persistence write) and verify each path is covered. For persisted data, the schema and the type system are peers: the schema also covers writers outside the application. Treat "there's a guard somewhere" as open, not closed.

**Record unenforced truths.** When a rule relies on human process or external agreements, document it in the repo (a local comment, or a short doc under `docs/` for system-wide rules): what is true, why, what breaks if violated, and what checks it (or that nothing does — marking work to move up this list).

# Bugfixes

Follow red-green TDD: write a failing test reproducing the bug, confirm it fails on the **wrong observable outcome** (not a missing method, changed signature, or internal call), implement the fix, and confirm it passes.

# Tests

Behaviour tests pin down observable outcomes so internals can refactor freely. If a correct refactor breaks a behaviour test, move it up to a stable boundary instead of rewriting it against new internals. Change expected outcomes only when behaviour or boundary contracts change. [Architecture tests](#enforcing-the-rules) protect a named structural contract; change those when the contract itself changes.

- **Test at the highest fast level** (rendered UI/component, in-process HTTP test server, hub, or message handler). Drop to unit tests only for standalone contracts (complex pure domain logic, shared serializers) via their public API. Never test private helpers or internal state.
- **Assert outcomes** — return values, rendered or persisted state, responses, schemas, and boundary outputs. For partial failure, check what persisted after the failure and what a retry produces. Never assert which in-process collaborators were called, how often, or in what order.
- **Mock only what you don't own** — external systems, network/API clients, and the clock. Run in-process collaborators for real (or use fakes); asserting a call on a boundary mock is fine when that outbound call *is* the behaviour.
- **Don't shape production code for tests** — no test-only visibility escapes, flags, or parameters.
- **Name tests after the rule they protect**, not the method under test.
- **Test helpers and test data follow these standards in full.** "Only test code" is no reason for a helper that needs remembering, a flag argument, or a fact stated twice.
- **One builder per entity the boundary serves.** Build each entity's test data (and the mocks of its endpoints) in one shared place; take ids, URLs, and API paths from the built object, and scope an entity's mocks to it so a test can't pair one entity's data with another's id. Tests compose these builders instead of mocking the same endpoints locally.
- **Verify both directions before finishing:** would the test pass under a different correct implementation, and fail if the behaviour broke? If unsure, briefly break the code to confirm failure, then revert and rerun.
