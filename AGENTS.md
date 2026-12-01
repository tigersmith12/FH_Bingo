# Agent Working Agreement — FH_Bingo

> Adapted from the `ai-workspace-template` agent agreement. The user and the current repository's explicit constraints take priority. This file holds the rules for AI coding assistants working in this repo.

## Start each session

1. Read `README.md`, `project.md`, and the current `plan.md` before making changes.
2. Check the current branch, working-tree status, recent changes, and relevant tests before editing.
3. Inspect the existing implementation and follow the repository's established language, tools, and style. Do not assume that dependencies, generated files, or background processes from a previous session still exist.
4. Identify the requested outcome, testable acceptance criteria, constraints, and non-goals. If an ambiguity could materially change the result, ask before making an irreversible or broad change.

## Project-specific rules

- **FisherHUB account access:** never call the FisherHUB API, scrape the site at scale, or store the user's `fhub_…` mod code, credentials, or session data in this repository. API integration is **experimental and requires explicit owner confirmation** (risk of rate limits or account action). The integration order is: manual entry → mod file import → API (only if permitted). See `docs/FISHERHUB-NOTES.md`.
- **Mod binary:** `FisherHUB.Mod.dll` and any `*.dll`/`*.dll.txt` are proprietary and must never be committed.
- **Images and content:** species images/data property of FisherHUB. Hotlinking or bundling their assets requires attribution and owner sign-off; prefer the user's own images or a curated, credited catalog.
- **Runtime story:** the site must work as a static build on GitHub Pages and locally (`npm run dev` / `npm run preview`) with no backend required for the manual/import modes. Any future API proxy stays optional and self-hosted.
- **Branch workflow:** work on the assigned `arena/…` branch (see `GITHUB.md`). PR titles use the `[v0.01.xxx] <type>: <summary>` format; merges need the project owner's approval. Do not push directly to version-line branches or rename the assigned branch.
- **Plan tracking:** `plan.md` is the living plan — update it as work progresses. `project.md` is the stable definition.

## Make focused changes

- Solve the requested problem with the smallest coherent change. Do not turn a local task into an unrelated rewrite, cleanup, dependency migration, or product redesign.
- Preserve existing behavior and public interfaces unless the task requires changing them. If a compatibility change is needed, explain its impact and update the relevant tests and documentation.
- Prefer clear names, small functions, explicit inputs/outputs, and ordinary project conventions over clever abstractions.
- Validate untrusted or external input at the boundary. Validate state before mutating it; failed validation should leave existing state unchanged.
- Bound work that can grow or wait: input sizes, collection sizes, retries, polling, loops, timeouts, and resource use. State limits honestly and test important bounds.
- Keep dependencies minimal. Do not add a package or service unless it is needed for the request; explain material dependency or licensing changes.

## Correctness, security, and tests

- Add or update tests for changed behavior, especially edge cases and regressions. Prefer deterministic tests with fixed inputs and no network, credentials, paid services, or external models.
- Inject clocks, randomness, providers, and I/O in tests when useful. Do not let a test depend on unseeded randomness or unstable external state. Seeded RNG (e.g. mulberry32) is required for card generation so cards are reproducible.
- Treat model/agent output as untrusted data. Validate its shape and permissions before use; do not grant it direct access to tools, secrets, or side effects unless the project explicitly authorizes that design.
- Keep secrets out of source, logs, fixtures, screenshots, and commits. Use configuration or a secret manager appropriate to the project, and never echo secret values in reports.
- Do not claim that a rule-based check guarantees safety, security, privacy, correctness, or a hard resource cap. Explain limitations and request expert review where appropriate.
- Run the narrowest relevant test first, then the project test/check commands that are available. Report tests that could not be run and why; do not imply they passed.

## Repository and user control

- Do not discard, overwrite, or reformat unrelated user work. Inspect before replacing files or running commands that modify many files.
- Do not commit, push, merge, release, publish, delete remote resources, or change branch protection unless the user explicitly asks and the session permits it.
- Respect the current session branch and platform restrictions. Do not switch or create branches when the environment assigns a fixed branch.
- Never bypass a required human review or approval. CI passing is not user approval.

## Finish with a useful handoff

Summarize what changed, why, and where. List the commands/tests run and their results. Call out remaining risks, assumptions, follow-up work, or user decisions. Keep the report factual and concise.
