# GitHub Branch, Version, and Approval Workflow

This template uses a long-lived **version-line branch** as the target for reviewed changes. Adapt the examples to the repository, but keep the owner's approval as the merge gate.

## The flow

1. **Version-line branch:** create or choose a branch such as `v0.01`. This is the integration target for that version line.
2. **Workspace branch:** make commits on the assigned workspace branch (for example, an Arena branch named `arena/<session>-<slug>`). Keep all unapproved commits there; do not push directly to the version-line branch or rename a platform-assigned branch.
3. **Pull request:** open a PR from the workspace branch into the matching version-line branch. Use the next PR slot in the title.
4. **Owner review:** the project owner reviews and approves the PR. CI passing does not count as approval. Merge only after the owner approves.
5. **Next PR:** after a PR is merged, advance the PR slot once for the next PR. Several commits can belong to one PR; commits do not each consume a slot.

```text
Version line / PR base : v0.01
Workspace branch       : arena/<session>-<slug>       (keep its assigned name)
PR 1 title             : [v0.01.001] feat: add a capability
PR 2 title             : [v0.01.002] fix: handle an edge case
...
After .999             : next line v0.02, starting at v0.02.001
```

For non-Arena work, an optional typed working branch is `<type>/v<M>.<MM>.xxx-<short-name>`, for example `feat/v0.01.xxx-add-a-capability`. The `.xxx` placeholder belongs only in a working branch; the PR title has the resolved three-digit slot.

## Version format

The display version is `v<M>.<MM>.<PPP>`:

- `v0.01.001` is the first PR slot on version line `v0.01`.
- `v0.01.999` is the last slot on that line.
- The next line is `v0.02`, beginning at `v0.02.001`.
- `package.json` uses valid SemVer without padding: `0.1.1` ↔ `v0.01.001`, `0.2.1` ↔ `v0.02.001`.
- `package-lock.json`, when present, must match `package.json`.

For a non-Node project, either keep a minimal root `package.json` as version metadata for this Node-based helper (no application dependency is added), or adapt `validateVersionSync()` and `writeRepoVersion()` in `scripts/check-naming.mjs` to use the project's manifest. Keep one authoritative version value and test any synchronization; do not let two manifests drift.

The PR title format is:

```text
[v0.01.001] <type>: <short, clear summary>
```

Allowed types: `feat`, `fix`, `perf`, `refactor`, `docs`, `test`, `build`, `chore`, `exp`, `release`.

## Helper commands

```bash
# Suggest a title and optional typed working-branch name
npm run branch:suggest -- feat add-a-capability

# Move to the next PR slot; .999 rolls to the next minor line at .001
npm run version:next

# Set an explicit slot or start a new line
npm run version:set -- v0.02.001

# Check local version and branch; on PR CI this also checks title and base
npm run check:naming

# Run the test suite
npm run test:all
```

`version:next` changes the version in `package.json` and `package-lock.json` if present. Check the diff before committing it with the rest of the PR. Do not increment the version once per commit; increment it once per PR.

## Protect the version-line branch

The workflow validates names, but GitHub repository settings must enforce approval. By default, the validator rejects PRs whose base is `main` or another non-version branch. This template repository has a repository-identity exception for its own PRs to `main`; when these files are copied to another repository, the names differ and version-line base validation remains strict. If a project deliberately needs a bootstrap PR to `main`, pass `--allow-main-base` temporarily, then remove it after creating the first version-line branch (for example, `v0.01`). Configure branch protection or a ruleset on the chosen merge target to:

- require a pull request before merging;
- require approval from the project owner (and dismiss stale approvals if appropriate);
- block direct pushes and force pushes for contributors who should not bypass review;
- require the relevant status checks if CI is part of the project's merge policy.

Only the owner can decide whether the approval and checks are sufficient. Never merge or release just because a PR is green.

## Tags and releases

A release tag is optional. If used, tag the approved version with the same display form, for example `v0.01.001`; the validator checks it against `package.json`. Create release tags only after the owner approves the release. This template does not decide what `main` means for another project: explicitly choose the version-line PR base and release policy for that repository.
