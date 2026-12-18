**Purpose:** How to write tests and test code. Apply alongside [CODING_STANDARDS.md](./CODING_STANDARDS.md), which test code follows in full.

Test code is code. The coding standards apply to it without exception, including the [enforcement ladder](./CODING_STANDARDS.md#enforcing-the-rules): when a testing rule can be made impossible to break (a shared helper that is the only way to do something, a lint rule, an architecture test, a setup that fails the test), do that instead of relying on review. Every rule the tooling enforces is one less thing a test author or reviewer has to think about, so attention goes to what the tests check.

# Tests

Behaviour tests pin down observable outcomes so internals can refactor freely. If a correct refactor breaks a behaviour test, move it up to a stable boundary instead of rewriting it against new internals. Change expected outcomes only when behaviour or boundary contracts change. [Architecture tests](./CODING_STANDARDS.md#enforcing-the-rules) protect a named structural contract; change those when the contract itself changes.

- **Test at the highest fast level** (rendered UI/component, in-process HTTP test server, hub, or message handler). Drop to unit tests only for standalone contracts (complex pure domain logic, shared serializers) via their public API. Never test private helpers or internal state.
- **Assert outcomes** — return values, rendered or persisted state, responses, schemas, and boundary outputs. For partial failure, check what persisted after the failure and what a retry produces. Never assert which in-process collaborators were called, how often, or in what order.
- **Mock only what you don't own** — external systems, network/API clients, and the clock. Run in-process collaborators for real (or use fakes); asserting a call on a boundary mock is fine when that outbound call _is_ the behaviour. "Own" refers to the responsibility being replaced, not where the code lives: your own thin wrapper around an external transport is part of that boundary and may be replaced through its real seam.
- **Don't shape production code for tests** — no test-only visibility escapes, flags, or parameters, and no changing how production code holds its dependencies so a test can swap them.
- **Name tests after the rule they protect**, not the method under test.
- **Verify both directions before finishing:** would the test pass under a different correct implementation, and fail if the behaviour broke? If unsure, briefly break the code to confirm failure, then revert and rerun.

## Where to test a UI

- **Component tests** render the component with its real children and data layer, mocking only at the network boundary. Stub a child only when it's unrelated to the behaviour and impractical to run in the test environment, and keep the stub's props and events.
- **Isolated unit tests** only for pure components whose output depends on their input alone; use parameterised cases.
- **End-to-end tests** for pages and flows. Don't rebuild a whole flow in the component test runner.
- **Find elements as a user would:** follow the [Testing Library query priority](https://testing-library.com/docs/queries/about/#priority), highest first: `getByRole` with an accessible name, `getByLabel`, `getByPlaceholder`, `getByText`, `getByDisplayValue`, then `getByAltText` and `getByTitle`. Assert with semantic matchers (checked, disabled, visible). Test ids, CSS classes, ids, and DOM structure are invisible to users; use a class only when it is itself the contract, and say so in a comment. In end-to-end tests, use the literal text a user sees in one fixed test locale; don't load translation files into the tests.
- **Fix the markup when a test can't find an element as a user would.** If an element has no accessible handle, give it a real label, role, or accessible name in the production HTML; don't add a test id. The same markup serves screen-reader users and keeps the test honest.

# Choosing the cases

Coverage and mutation scores can miss scenarios that run the same code with different data or in a different order. Choose cases from the shape of the input and from how people use the system. Use the prompts below to identify distinct ways the behaviour could break, not as a quota.

- **Lists:** consider what changes between none, one, and several. If the list is paginated, check exactly a page and one more than a page.
- **State kept per entity** (caches, stores, selections, "don't load again" logic): test switching to another entity, coming back, and coming back after the state expired. Check that nothing from the first entity shows on the second.
- **Access:** test a user who sees nothing, one entity, some of several, and all.
- **Stories:** besides focused tests that open a page directly, write a few scenario tests that follow a real flow from where users start (the start page, a list) and check many things along the way. Every such test is expensive, so extend an existing scenario when it fits instead of adding one per check.

# Test code

- **Keep expected results independent.** Derive incidental setup values, such as a generated entity id, from the fixture. State the expected contract independently: if the published path or schema is what the test protects, write out the expected value rather than reading it from production code.
- **Keep related setup consistent.** When a mocked endpoint and its response must agree on an entity's identity, construct them together so they can't disagree. Keep one-off data inline when there's nothing to coordinate.
- **Give shared setup one owner.** When two helpers set up the same endpoint, have them reuse that setup. A check against duplicated setup must still allow a contract test to name the path it protects.
- **One shape for the same kind of helper.** Helpers that open a page, or that mock one, take and return the same kinds of things, under names built the same way, so knowing one is knowing all.
- **Mock at the outermost seam you own,** never at an internal store or service, and make the suite fail any test that reaches the real network or leaves a mocked request unanswered.
- **Mocks answer like the system they replace.** If the server filters, return the filtered response for that request. If the client must filter, include an item it must exclude; filtering it out in the mock would hide a broken client. Model failures with the error types and responses the real system produces.
- **Match test data to the boundary.** Give a parser raw input, including malformed input when testing rejection. Give its consumers parsed values: if the parser turns a wire value into null, use null in a downstream fixture.
- **Each test owns the data it creates.** Give created records unique values, and assert only on them, not on totals or on other rows being absent. Never switch a shared base state inside a test; create the state the test needs.
- **Seed data through the system's own endpoints.** Setup helpers create data the way a client would, so they go through the same validation and keep those endpoints covered by every test that uses them. Insert directly into the database only for data no endpoint can create, such as data that normally arrives from an external system. Never add a direct insert as a shortcut past validation.
- **Investigation scripts use the test setup.** Interactive debugging and exploratory scripts start from the same fixtures and helpers as the tests, so a script that shows a problem becomes a test without copying setup.

# Waiting and flakiness

- **Never wait a fixed time.** Wait for the condition the next step needs.
- **Wait for the real readiness signal, not a proxy that usually coincides with it:** the protocol handshake rather than the socket opening, the rendered initial state rather than "zero rows", which is also true while loading. Register the waiter before triggering the action it waits for.
- **Await the UI action.** If the next step requires a visible result, wait for that result; a completed request doesn't prove the UI updated. If the test checks what happens when a user switches away while a request is pending, keep the request pending through the switch.
- **Don't raise timeouts to hide slowness from contention.** Limit parallelism to what shared resources can serve, and run serially while debugging.
- **Share the database between tests and runs; don't tear it down.** Tests keep working with data left by other tests and earlier runs ([The argument against clearing the database between tests](https://calpaterson.com/against-database-teardown.html)). This is more realistic, faster, and lets tests run in parallel against one database. Write each test to use only the data it creates: unique names or ids, and checks against that data rather than row counts or an empty table. Let test data grow, including odd and failure cases, so tests run against a realistic shape. If a test truly needs a clean or empty state, give it its own clean database. To debug a failure, running it against a clean database is fine. Never assume the shared database started empty.
- **Release resources deterministically** (hosts, file watchers, connections). Leaks exhaust limits on the CI runner and fail later, unrelated tests.
- **Expose flaky end-to-end tests in CI:** run changed end-to-end tests several times (e.g. Playwright's `--repeat-each`). Exclude screenshot tests, since every copy writes the same file.
- **Keep the evidence:** store traces and screenshots of failed end-to-end tests as CI artifacts so failures can be replayed.

# Fidelity

- **End-to-end tests in CI run against the production build** of what you ship; use the dev server only for local iteration.
- **Reproduce CI's environment locally when it differs** (OS, file-watching mode), and say in the change what was only tested in a stand-in environment.
- **When a fact must exist in two places, a test compares the copies.** Generated artifacts are regenerated in CI and fail the build on any difference.
- **Completeness checks fail on a missing entry** (every page has a permission, every endpoint is covered), so a new item can't be added without being listed.

# Bugfixes

Follow red-green TDD: write a failing test reproducing the bug, confirm it fails on the **wrong observable outcome** (not a missing method, changed signature, or internal call), implement the fix, and confirm it passes.
