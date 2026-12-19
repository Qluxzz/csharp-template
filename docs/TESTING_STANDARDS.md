**Purpose:** How to write tests and test code. Apply alongside [CODING_STANDARDS.md](./CODING_STANDARDS.md), which test code follows in full.

Test code is code. The coding standards apply to it without exception, including the [enforcement ladder](./CODING_STANDARDS.md#enforcing-the-rules): when a testing rule can be made impossible to break (a shared helper that is the only way to do something, a lint rule, an architecture test, a setup that fails the test), do that instead of relying on review. Every rule the tooling enforces is one less thing a test author or reviewer has to think about, so attention goes to what the tests check.

# Tests

Behaviour tests pin down observable outcomes so internals can refactor freely. If a correct refactor breaks a behaviour test, move it up to a stable boundary instead of rewriting it against new internals. Change expected outcomes only when behaviour or boundary contracts change. [Architecture tests](./CODING_STANDARDS.md#enforcing-the-rules) protect a named structural contract; change those when the contract itself changes.

- **Test at the highest fast level** (in-process HTTP test server, SignalR hub, or message handler). Drop to unit tests only for standalone contracts (complex pure domain logic, shared serializers) via their public API. Never test private helpers or internal state.
- **Assert outcomes** — return values, persisted state, responses, schemas, and boundary outputs. For partial failure, check what persisted after the failure and what a retry produces. Never assert which in-process collaborators were called, how often, or in what order.
- **Mock only what you don't own** — external systems, network/API clients, and the clock. Run in-process collaborators for real (or use fakes); asserting a call on a boundary mock is fine when that outbound call *is* the behaviour. "Own" refers to the responsibility being replaced, not where the code lives: your own thin wrapper around an external transport is part of that boundary and may be replaced through its real seam.
- **Don't shape production code for tests** — no test-only visibility escapes, flags, or parameters, and no changing how production code holds its dependencies so a test can swap them.
- **Name tests after the rule they protect**, not the method under test.
- **Verify both directions before finishing:** would the test pass under a different correct implementation, and fail if the behaviour broke? If unsure, briefly break the code to confirm failure, then revert and rerun.

# Choosing the cases

Coverage and mutation scores can miss scenarios that run the same code with different data or in a different order. Choose cases from the shape of the input and from how people use the system. Use the prompts below to identify distinct ways the behaviour could break, not as a quota.

- **Lists:** consider what changes between none, one, and several. If the list is paginated, check exactly a page and one more than a page.
- **Access:** test a caller who is unauthenticated, one who is authenticated but not allowed, and one who is allowed. Where access is per entity, test a caller who sees nothing, one entity, some of several, and all.

# Test code

- **Keep expected results independent.** Derive incidental setup values, such as a generated entity id, from the fixture. State the expected contract independently: if the published path or schema is what the test protects, write out the expected value rather than reading it from production code.
- **Match test data to the boundary.** Give a parser raw input, including malformed input when testing rejection. Give its consumers parsed values: if the parser turns a wire value into null, use null in a downstream fixture.
- **Mock at the outermost seam you own,** never at an internal store or service.
- **Mocks answer like the system they replace.** If the external system filters, return the filtered response for that request. If your code must filter, include an item it must exclude; filtering it out in the mock would hide the bug. Model failures with the error types and responses the real system produces, and when a mocked request and its response must agree on an entity's identity, construct them together so they can't disagree.
- **A fixed mocked response is data;** use a function only when the response depends on the request. A response the test releases later uses the same call and shape, waits for the request itself, and fails the test if it is never released.
- **Name helpers after what the test is about,** the state or action, not the mock's mechanics: `keepLoading()` rather than `mockLater()`, `authenticatedAs` for the caller's account rather than a `user` that could mean several things.
- **Find duplicated helpers with a check, not by reading.** An architecture test fails when a helper name is defined in more than one test file, twice in one file, or again next to a shared helper of that name. Where two helpers genuinely do different things, name each after what it does.
- **Type-check test code like production code.** If errors outside the tests must be filtered out for now, the filter says why and when it goes, and fails when it checks no files.

## Test data in a database

- **Each test owns the data it creates.** Give created records unique values, and assert only on them, not on totals or on other rows being absent. Never switch a shared base state inside a test; create the state the test needs.
- **Seed data through the system's own endpoints.** Setup helpers create data the way a client would, so they go through the same validation and keep those endpoints covered by every test that uses them. Insert directly into the database only for data no endpoint can create, such as data that normally arrives from an external system. Never add a direct insert as a shortcut past validation.
- **Share the database between tests and runs; don't tear it down.** Tests keep working with data left by other tests and earlier runs ([The argument against clearing the database between tests](https://calpaterson.com/against-database-teardown.html)). This is more realistic, faster, and lets tests run in parallel against one database. Let test data grow, including odd and failure cases, so tests run against a realistic shape. If a test truly needs a clean or empty state, give it its own clean database. To debug a failure, running it against a clean database is fine. Never assume the shared database started empty.

# Waiting and resources

- **Never wait a fixed time.** Wait for the condition the next step needs.
- **Wait for the real readiness signal, not a proxy that usually coincides with it:** the protocol handshake rather than the socket opening, the message arriving rather than the send returning. Register the waiter before triggering the action it waits for.
- **Don't assert an order the system doesn't guarantee.** For requests sent concurrently or events from independent sources, check the set, plus only the orderings the system promises (e.g. a restart sent after all changes).
- **Step a fake clock explicitly when the next step needs time to have passed.** A fake clock that also follows real time makes the test depend on machine speed.
- **Don't raise timeouts to hide slowness from contention.** Limit parallelism to what shared resources can serve, and run serially while debugging.
- **Release resources deterministically** (hosts, connections, file watchers), including what a real process exit or page unload would release: global listeners, registries, static caches. Leaks exhaust limits on the CI runner and fail later, unrelated tests; check that memory stays flat across a long test class or file.

# Fidelity

- **Run the suite locally the way CI runs it** (parallelism, memory and CPU limits) before trusting a green local run; a faster machine with more memory hides races and leaks.
- **When a fact must exist in two places, a test compares the copies.** Generated artifacts are regenerated in CI and fail the build on any difference.
- **Completeness checks fail on a missing entry** (every parsed type declares a JSON converter, every controller action returns typed results), so a new item can't be added without being covered.

# Bugfixes

Follow red-green TDD: write a failing test reproducing the bug, confirm it fails on the **wrong observable outcome** (not a missing method, changed signature, or internal call), implement the fix, and confirm it passes.
