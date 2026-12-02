# Test guidance

Keep tests close to the code they protect and use the project's existing test runner. The template's root tests cover its version/branch helper; examples include focused tests where practical.

## Useful test patterns

- **Pure functions:** fixed inputs, expected outputs, boundaries, and invalid input.
- **Determinism:** same seed and same inputs produce the same result; a restored snapshot continues identically.
- **Validate before mutation:** invalid data is rejected and existing state remains unchanged.
- **State transitions:** test both sides of a transition, noisy/boundary inputs, and recovery.
- **Resource bounds:** test the limit and one item beyond it; avoid arbitrary time-based assertions.
- **Agent/provider orchestration:** fake providers, fixed call order, bounded calls, malformed output, and policy rejection before forwarding.
- **Async adapters:** injected submit/poll functions and a finite timeout or poll limit; no live service in ordinary tests.
- **UI / browser code:** test pure logic separately; reserve browser tests for interactions that actually need a browser.

## General rules

- Tests should run offline and without credentials by default.
- Use fixed clocks, seeds, and fakes where practical; do not rely on real time or uncontrolled randomness.
- A test should fail for a clear behavior regression, not for an implementation detail that is free to change.
- Keep live model, network, database, or destructive integration tests opt-in and isolated.
- Tests demonstrate specific behavior; they do not prove general safety, security, or correctness.

## Run the examples

```bash
npm run test:all
```

## How the Node tests reach the domain code

`tests/*.test.mjs` files are plain JavaScript run by `node --test` with type
stripping enabled. They import the TypeScript sources directly, e.g.
`import { generateCard } from '../src/domain/card.ts'` — the `.ts` extension is
required, and the test files themselves must stay annotation-free (`.mjs` is not
type-stripped). Keep domain modules DOM-free and limited to erasable TypeScript
(no enums, namespaces or parameter properties); `tsconfig.json` enforces both.

Each example README states its language, what is intentionally omitted, and how to run the focused test. Copy only examples that fit the project, then adapt their tests to the project's real requirements.
