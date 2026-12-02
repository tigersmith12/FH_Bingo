# FH_Bingo

A fun **bingo card** generator/tracker for [Fisher Online](https://fisher-hub.eu/),
built around the public [FisherHUB](https://fisher-hub.eu/) community site.

Generate bingo cards of fish for **one map**, **globally**, or a **custom pool**, track
your catches on them, and (optionally) auto-fill squares from data gathered by the
FisherHUB in-game mod. Unofficial fan project — not affiliated with FisherHUB.

## Status

🚧 Foundation. App scaffolded (Vite + React + TypeScript) with the card-generation
domain layer and its tests in place; the bingo grid UI is next — see
[plan.md](plan.md) for the current milestone and
[docs/FISHERHUB-NOTES.md](docs/FISHERHUB-NOTES.md) for FisherHUB site/mod recon.

This project ships **no game art and no game text**. Both belong to the game's
developers (R-Age LLC), and the repo deliberately redistributes none of it.
Instead, the app lets each user pick their own game install in the browser and
reads names (`Localization/<Language>/`) and textures (`Textures/`) from it
locally — see [docs/LOCAL-FILES.md](docs/LOCAL-FILES.md). Unofficial fan project
— not affiliated with R-Age LLC or FisherHUB.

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
npm install            # once
npm run dev            # Vite dev server with the placeholder page
npm run build          # type-check + static build into dist/
npm run preview        # serve the built dist/ locally
npm run typecheck      # tsc only (no build)
npm test               # unit tests (node --test, imports src/domain/*.ts directly)
npm run test:all       # Node + Python tests
npm run check:naming   # validate version/branch/PR/tag names
npm run branch:suggest -- feat my-change
npm run version:next   # advance PR slot (once per PR)
npm run assets:sync    # copy game fish art to public/local-assets/fish/ (local, git-ignored)
npm run assets:verify  # prove the art is properly synced (offline, exit 0 = pass)
npm run names:verify   # run the localization parser over samples/<Language>/ or a given
                       # Localization folder; PASS = every language names the whole catalog
```

Requires Node.js ≥ 22.12 (Vite 8). The static build uses relative asset URLs and
hash routing, so it works from a GitHub Pages project subpath or any local folder.

### Trying it

`npm run dev` → open the printed URL in Chrome/Edge. **Home** shows the catalog and the
Game folder picker; **Assets & names** (`#/gallery`) is the end-to-end test page: after
picking your install it lists every fish and map with its texture and its name in the
chosen language.

## Security notes

- `FisherHUB.Mod.dll` (Proprietary) is never committed — see `.gitignore`.
- No FisherHUB credentials or `fhub_…` codes in the repo. Regenerate yours in
  Profile > In-game mod if it is ever exposed.
- The game localization files (`fishLang.txt`, `maps.txt`, `_LANGINFO.xml`) are not in the repo;
  the app reads them from the user's own install (see [docs/LOCAL-FILES.md](docs/LOCAL-FILES.md)).
  The committed tables in `public/data/i18n/` are a developer reference only (already stale
  for a few German entries) and are not loaded by the app.
- Game art (fish textures, map backgrounds) is never committed; see `.gitignore`
  and [docs/MOD-DATA.md](docs/MOD-DATA.md).
