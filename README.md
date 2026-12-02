# FH_Bingo

A fun **bingo card** generator/tracker for [Fisher Online](https://fisher-hub.eu/),
built around the public [FisherHUB](https://fisher-hub.eu/) community site.

Generate bingo cards of fish for **one map**, **globally**, or a **custom pool**, track
your catches on them, and (optionally) auto-fill squares from data gathered by the
FisherHUB in-game mod. Unofficial fan project — not affiliated with FisherHUB.

## Status

🚧 Planning / foundation. No app code yet — see
[plan.md](plan.md) for the current milestone and
[docs/FISHERHUB-NOTES.md](docs/FISHERHUB-NOTES.md) for FisherHUB site/mod recon.

The 284 game fish textures used by the cards live in `public/local-assets/fish/`
(unmodified, the game's own filenames). Unofficial fan project — the art belongs
to the game's developers; it is included here by the repo owner's explicit
decision (non-commercial), not by any affiliation or license grant.

## How it will work

- **Offline-first static page** (GitHub Pages + local preview), no accounts, progress kept
  in your browser's localStorage.
- **Card scopes:** per-map · global · custom species pool.
- **Sizes:** 3×3, 5×5 (standard, free centre), 7×7, custom; win modes toggleable
  (lines, blackout); difficulty tiers optional.
- **Catch sources, in order of priority:** manual marking → FisherHUB mod file import →
  FisherHUB API (experimental, only if the owner confirms permission).

## Working on this repo

This project follows the `ai-workspace-template` workflow:

- [project.md](project.md) — stable project definition
- [plan.md](plan.md) — living work plan (status, queue, risks, decisions)
- [AGENTS.md](AGENTS.md) — working agreement for AI coding assistants
- [GITHUB.md](GITHUB.md) — version-line branches, PR slot titles, owner-approval gate
- **PR flow:** open PRs from the `arena/…` workspace branch into `v0.01` with
  title `[v0.01.001] <type>: <summary>` (see [GITHUB.md](GITHUB.md)); merge only after owner approval.

### Commands

```bash
npm test               # unit tests (node --test)
npm run check:naming   # validate version/branch/PR/tag names
npm run branch:suggest -- feat my-change
npm run version:next   # advance PR slot (once per PR)
npm run assets:sync    # copy game fish art to public/local-assets/fish/ (local, git-ignored)
npm run assets:verify  # prove the art is properly synced (offline, exit 0 = pass)
```

## Security notes

- `FisherHUB.Mod.dll` (Proprietary) is never committed — see `.gitignore`.
- No FisherHUB credentials or `fhub_…` codes in the repo. Regenerate yours in
  Profile > In-game mod if it is ever exposed.
- The game localization files (`fishLang.txt`, `maps.txt`) are not in the repo;
  the displayed names come from the committed, facts-only derived tables in
  `public/data/` (see [public/data/README.md](public/data/README.md)).
