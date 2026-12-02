# FH_Bingo — Living Plan

> Active work plan. Update status, blockers, and next steps as work changes. Confirm substantial scope changes with the project owner (tigersmith12).

## Current status

- **Updated:** 2026-12-02
- **Current milestone:** M1 — Foundation & card generator skeleton (code complete; M2 UI next)
- **Overall status:** ACTIVE
- **Next checkpoint:** owner tries the Game folder panel on their install (Chrome/Edge); decision on card sizes for map scope (see blocker below); then M2 grid UI
- **Blockers / decisions needed:**
  - **Card size vs. map pool:** map species pools hold 9–42 fish, so a 5×5 card (24 species) is only possible on 17/32 maps, 6×6 on 3/32 and 7×7 on none (global/custom pools fill every size). Proposed default for M2: offer only the sizes the selected pool can fill, with a one-line explanation, and keep "top up from global pool" as a later option — **needs owner confirmation**
  - Create the version-line branch `v0.01` on GitHub (owner task or explicit approval) and decide PR flow (see GITHUB.md)
  - Permission from FisherHUB for API reads, or confirmation we stay manual/import-only

## Goals

- [ ] Bingo cards for Fisher Online fish: generate, display, mark, persist — fully offline/manual
- [ ] Card scopes: **map**, **global**, **custom** pool (all three)
- [ ] Card sizes: 3×3 / 5×5 (standard, FREE centre) / 7×7 + custom-size option
- [ ] Win modes as toggles: **line bingo** (rows, columns, diagonals) and **blackout** (all cells)
- [ ] Difficulty tiers as toggle: common / large / trophy weight classes (point flavor, no balance claims)
- [ ] Catch sync in order: manual entry → mod file import → FisherHUB API (experimental, permission-gated)
- [ ] Static deploy on GitHub Pages + local preview with zero backend required

## Work queue

### Now — M1: Foundation (this milestone)

- [x] **Adopt `ai-workspace-template` foundation** — Done when: `AGENTS.md`, `project.md`, `GITHUB.md`, `.github/` workflows, `scripts/check-naming.mjs`, `tests/`, `.gitattributes` copied & adapted; `npm test` and `npm run check:naming` pass (2026-12-01)
- [x] **Scaffold the app** — Vite 8 + React 19 + TypeScript 7, plain CSS, `base: './'` (relative asset URLs so the build works from any Pages subpath; hash routing lands with the first real routes). Done when: `npm run dev` serves a placeholder page and `npm run build` outputs `dist/` (2026-12-02)
- [x] **Domain types + seed logic** — `src/domain/types.ts` (`Species`, `MapInfo`, `Catalog`, `Card`, `CardCell`, `CardScope`, `WinMode`), `rng.ts` (mulberry32 + seeded Fisher–Yates), `card.ts` (`generateCard`, size bounds 3–9, FREE centre on odd sizes, `validatePool`: empty / duplicates / too-small / bad ids rejected before any state exists), `catalog.ts` (`parseCatalog` boundary validator, `buildPool` for map/global/custom). Done when: unit tests cover seed determinism and pool validation — `tests/card.test.mjs`, `tests/catalog.test.mjs` (2026-12-02)
- [x] **Catalog bootstrap v0** — superseded by the derived factual catalog (`public/data/catalog.json`: 284 fish / 32 maps + en/ru/de names) committed 2026-12-01. Done when: catalog loads, cards generate from `map`/`global`/`custom` pools, schema documented in `public/data/README.md` — proven by `tests/catalog.test.mjs` against the committed file (2026-12-02)

### Next — M2: Card UI + manual tracking

- [x] **Local game files: parsers** — `src/local/localization.ts` parses `fishLang.txt` (`[FISHES]`: `<gameId>_Name`/`_Latn`), `maps.txt` (`[MAP_NAMES]`: `<mapGameId>_Name`) and `_LANGINFO.xml` (display name + short code) with the tolerance rules verified on the owner's files (trim, skip empty, last non-empty wins, ignore other suffixes/ids ≤ 0/comments/separators, 2 MB bound); `resolveFishName` falls back to the Latin name **within the same language only**; 9 tests on synthetic fixtures covering every quirk; `npm run names:verify` (`scripts/verify-localization.mjs`) is the proof gate over the real files: **PASS — 284/284 fish, 30/30 maps in English, German and Russian** (2026-12-02). Format documented in `docs/LOCAL-FILES.md`
- [x] **Local game files: settings panel** — `src/ui/GameFolderPanel.tsx`: pick (File System Access API; three folder inputs as fallback) → layout check → language `<select>` labelled from `_LANGINFO.xml` ("Deutsch (DE)") → textures and names coverage for the catalog; language remembered in localStorage. *Remaining: the owner's real-browser check on their install (the Arena preview iframe cannot open the native picker) and wiring `onNamesLoaded` into the grid (M2).*
- [ ] **Bingo grid UI** — responsive grid, fish image (or placeholder), name, marked state, notes; keyboard accessible; Done when: renders 3×3/5×5/7×7, center FREE on odd sizes. *Size picker must only offer sizes the chosen pool can fill (see blocker above).* Routes via the hash router (`#/` home, `#/gallery` assets test; the card gets its own route).
- [ ] **Settings & persistence** — size, scope, win-mode toggles, card refresh/regenerate; state in localStorage; Done when: reload preserves progress; corrupt-state reset works
- [ ] **Win detection + celebration** — line modes + blackout, subtle reduced-motion-safe celebration; Done when: unit tests cover rows/cols/diags/blackout/6×6-no-diagonals cases
- [ ] **Manual marking workflow** — click to toggle, double-click/long-press or button adds note + optional photo (data URL, downscaled, size-capped); Done when: marked square survives reload and photo is stored

### Next — M3: Mod import (no API required)

> Findings (2026-12-01): the mod keeps a local `drafts/` folder (~34 JSON files, one per catch, kept after publish) — a local catch history M3 can parse directly. Game fish art lives in `<Game>\theFisher_Data\StreamingAssets\Textures\Fish\<id>.png`, keyed by the same id space as the catalog. See `docs/MOD-DATA.md`.

- [ ] **Draft parser spike** — owner attaches one sample `drafts/<uuid>.json` (kept out of git); map draft → catalog fish id + mapId + date; Done when: format documented and a fixture-based parser round-trips the sample
- [x] **Map art sync** — `scripts/sync-map-assets.py` copies `Textures\Bases\<gameId>.png` verbatim into `public/local-assets/maps/` for the 30 mapped bingo maps (siteIds 22 & 24 unmappable; Back*.jpg excluded); `npm run assets:verify:maps` proves it. Commit of map art: **pending owner decision** (same process as fish)
- [x] **Asset sync script** — `scripts/sync-fish-assets.py` copies `<game>/theFisher_Data/StreamingAssets/Textures/Fish/<gameId>.png` verbatim (no renaming) into `public/local-assets/fish/` (join verified 284/284); `scripts/verify-fish-assets.py` (`npm run assets:verify`) proves the sync (coverage, naming, PNG decode, manifest check). **DONE (owner's PC, 2026-12-01): 284/284 matched, `assets:verify` PASS**
- [ ] **Folder import wizard** — pick the `drafts/` folder (or a single draft); validate + preview ("31 matched, 3 unknown"), one-click apply; Done when: malformed input is rejected with a clear message and zero state mutation
- [ ] **Screenshot assist (optional)** — attach a catch screenshot to the marked square from the mod's capture folder; manual pick only, no automation

### Later — M4: FisherHUB API (experimental)

- [ ] **Owner asks FisherHUB** whether read access for one's own catches is allowed from third-party tools/accounts (risk of API use: rate limits, unclear ToS, possible account action). If not allowed or unclear → stay on M3 permanently; if allowed → proceed:
- [ ] **API audit** — confirm endpoints, auth semantics of `fhub_…` code, rate limits, CORS; prefer a local/self-hosted proxy if browsers are blocked; Done when: a short `docs/API-NOTES.md` records findings
- [ ] **Read-only sync** — "Refresh catches" button; maps API catches → catalog species; never publishes/posts; Done when: disabled-by-default flag, no credentials in git, graceful failure

### Later — M5: Polish & release

- [ ] **Full catalog** — expand curated catalog to all species/maps (or generate from public pages with attribution; licensing noted in PR)
- [ ] **Pages deploy** — `deploy.yml` publishing `dist/` to GitHub Pages; Done when: site loads at a public URL and locally via `npm run preview`
- [ ] **Printable card / share image** — print CSS or canvas export of a card
- [ ] **Attribution & README polish** — unofficial fan tool notice, FisherHUB credit, license decision by owner

## Completed

- 2026-12-02 — **Asset test page** (`#/gallery`): every catalog fish and map as a tile — texture from the picked install (object URLs, batched, revoked on leave), name in the chosen language, Latin name, site/game ids, text filter; placeholders for missing textures/unmapped maps. Hash routing added (`src/ui/hashRoute.ts`, no dependency); game-folder state lifted into `useGameFolder` so every page shares the pick; directory-handle cache for ~300 texture reads. 53 tests green
- 2026-12-02 — Local game files contract defined with the owner and implemented as tested code (`src/local/`); `docs/LOCAL-FILES.md` records the layout, flow and rules
- 2026-12-02 — Previous session's work recovered: `arena/dd4951ab-fh-bingo` merged into the current workspace branch (its history had been rewritten by the art purge, so merged as unrelated histories; README taken from the old branch)
- 2026-12-02 — App scaffolded (Vite 8 + React 19 + TS 7; placeholder page loads `catalog.json` through `parseCatalog`); domain layer + 23 Node tests green; `npm run build` → `dist/` with relative asset paths
- 2026-12-01 — Repository scaffolded; `.gitignore` (mod DLL excluded); README seeded; `docs/FISHERHUB-NOTES.md` recon (site surface, mod strings analysis, security note)
- 2026-12-01 — Adopted `ai-workspace-template` (v0.1.1) foundation: agent agreement, project/plan docs, version-line workflow (`GITHUB.md`), PR template, CI + branch-naming workflows, `check-naming.mjs` + versioning tests
- 2026-12-01 — Derived factual catalog (284 fish / 32 maps, en/ru/de names) + fish/map asset sync & verify scripts (owner's PC: 284/284 PASS); game art kept out of the repo after IP research

## Risks and open questions

| Risk / question | Impact | Mitigation / owner / due point |
|---|---|---|
| FisherHUB API not allowed for third-party reads | Integration stuck at manual/import | Owner to ask; design keeps sources pluggable so no code is thrown away |
| API CORS blocks browser calls | Needs proxy; no longer purely static/Pages-hosted | Try direct first, then optional self-hosted proxy (M4) |
| Catalog licensing / attribution for images | Takedown or ToS issue | Prefer user-supplied/own images; FisherHUB links + credit only with owner sign-off |
| Mod file formats change between versions | Import breaks silently | Versioned parsers, strict validation, user-facing error messages, sample fixtures in tests |
| In-game data mismatch (dup names, localization) | Wrong squares marked | Fuzzy match with confirmation screen before applying; keep ambiguous matches unmarked |
| `fhub_…` code pasted in chat earlier | Credential exposure | Regenerate in Profile > In-game mod if concerned; never committed (verified `.gitignore`) |

## Decisions made during the work

| Date | Decision | Reason / consequence |
|---|---|---|
| 2026-12-01 | Stack: Vite + React + TypeScript, plain CSS | User had no preference; modern minimal tooling, great DX, static output for Pages + local |
| 2026-12-01 | localStorage persistence, static-first | Works on GitHub Pages with no backend; private by default |
| 2026-12-01 | Catch sync order: manual → mod import → API | API permission uncertain; manual/import ships value immediately and never risks account state |
| 2026-12-01 | Seeded RNG for cards | Reproducible/shareable cards; deterministic tests |
| 2026-12-01 | Version-line PR flow from template (`v0.01`, `[v0.01.nnn]`) | Owner consistency with existing workflow in `ai-workspace-template` |
| 2026-12-01 | Fish art from the game's own textures (local, git-ignored) — not FisherHUB CDN | Owner decision: game has the pics; no third-party CDN redistribution |
| 2026-12-01 | Fish art files committed under the game's own raw names (`<gameId>.png`), NOT renamed | Owner decision: renaming unnecessary — catalog/i18n data is id-keyed; the app joins siteId→gameId from public/data/catalog.json. Fewer moving parts, nothing to drift |
| 2026-12-01 | Map art EXISTS and is indexed by map gameId (`Textures\Bases`, 36 PNGs incl. event maps); menu `Back*.jpg` are NOT map art | Found via owner's folder listing; sync built + verified locally; commit held for owner decision |
| 2026-12-01 | Public app ships NO game art; local art only via browser folder picker (File System Access API, `webkitdirectory` fallback) | Owner: "use names for now … add support for local paths for art … not everyone will have the same drives". Absolute paths are unreadable from browsers anyway — a user-picked directory handle works for any drive/OS, keeps art out of the repo, and works on GitHub Pages |
| 2026-12-01 | Game art REMOVED from the public repo — history purged, repo is art-free | Owner decision after IP research: R-Age LLC publishes no EULA/ToS/license granting redistribution (Steam Subscriber Agreement only); official Workshop tolerates in-game texture mods, not standalone republishing; committing textures relied on tolerance, not rights. Art now local-only / bring-your-own-files in the app |
| 2026-12-01 | Synced fish art committed to the PUBLIC repo — after `assets:verify` PASS (284/284) REVERSED (see above) | Owner decision: "we can commit the pictures to the repo once we can prove they are properly synced"; owner restated after IP/public-repo warning, project is non-commercial fan work. Executed: commit 85daf36 (284 PNGs, ~32 MB, raw `<gameId>.png` names). manifest.json (local paths) excluded. Game localization files remain out of git (facts-only `i18n/*.json` committed instead) |
| 2026-12-01 | Catch history source = mod `drafts/` folder (local), not the API | Drafts are kept locally per catch; API now fully optional/experimental |
| 2026-12-02 | Stack finalized: Vite 8 + React 19 + TypeScript 7, plain CSS; `base: './'` + hash routing for Pages subpath; `engines.node >=22.12` (Vite 8 requirement) | Follows the 2026-12-01 stack decision; no UI framework, no router dependency until a second view exists |
| 2026-12-02 | Pure domain logic lives in `src/domain/*.ts` and is tested directly by `node --test` (type stripping) — no test framework added; `.mjs` tests import `.ts` sources with explicit extensions; tsconfig enforces `verbatimModuleSyntax` + `erasableSyntaxOnly` so the browser build and Node tests run the same code | Smallest dependency footprint; one implementation of card rules for app and tests |
| 2026-12-02 | `Species.latinName` is `string \| null` — catalog fish 354 (Krokodus) has no Latin name in the source | Data is legitimate; display names come from `i18n/*.json` anyway; validator accepts explicit null but rejects a missing key |
| 2026-12-02 | Card sizes bounded 3–9 (MIN/MAX constants); odd sizes get a FREE centre; FREE counts as daubed for wins (`isDaubed`) | Bounds the work (AGENTS.md); matches standard bingo; even sizes allowed for custom play |
| 2026-12-02 | **Local game files contract** (owner): user picks their own game folder; app uses `theFisher_Data/StreamingAssets/Localization/<Language>/{fishLang.txt,maps.txt,_LANGINFO.xml}` (languages on owner's install: English, Russian, German — discovered, not hard-coded) and `theFisher_Data/StreamingAssets/Textures/{Fish,Bases}/<gameId>.png`. **No own name tables and no language fallback chain** — the chosen language's files are the single source; missing required file = error. Recorded in `docs/LOCAL-FILES.md`; path module + fs adapters implemented (`src/local/`, 9 tests). | Owner: "no need to create our own since it's local and no fallbacks". Consequence: `public/data/i18n/*.json` are no longer needed by the app — see next row |
| 2026-12-02 | Localization formats verified on the owner's files; parser rule = trim, skip empty, **last non-empty value wins**, only `<positive id>_Name`/`_Latn` (fish) and `<id>_Name` (maps) are read | Duplicates/spaces/empty values/other suffixes occur in the real files; this rule reproduces every name of the committed en/ru tables |
| 2026-12-02 | Language picker labels come from `_LANGINFO.xml` (`full` + `short`), not folder names; missing file → folder name | "Deutsch (DE)" / "Русский (RU)" are what players recognise |
| 2026-12-02 | Committed `de.json` confirmed **stale for 5 fish** (English fallbacks where the game now has German names) — the i18n tables are dev reference only and will be dropped in the first PR | Evidence that shipped tables go stale; reading the local game files is the single source, as decided |
| 2026-12-02 | Hash routing (`#/`, `#/gallery`) via a 30-line parser + `hashchange` hook — no router dependency; picked game folder lives in one `useGameFolder` hook at app level | Pages-subpath-safe without config; one source of truth for names/textures across pages |

## Handoff notes

- **What changed since the last checkpoint:** asset test page at `#/gallery` (all 284 fish + 32 maps with texture + name in the chosen language), hash routing, shared `useGameFolder` state; 53 tests green.
- **What should happen next:** owner checks Home → "Assets & names" on their install (expect 314 textures loaded, 2 maps "no game mapping"); owner decides the map-scope card-size rule; then the bingo grid (`generateCard` + `buildPool` + names/textures from the hook).
- **Useful files / commands:** `npm run dev` (Home / Assets & names pages), `npm run build`, `npm run typecheck`, `npm test`, `npm run names:verify`, `npm run check:naming`; `src/domain/*`, `src/local/*`, `src/state/useGameFolder.ts`, `src/ui/*`; `docs/LOCAL-FILES.md`.
- **Session note:** the owner's sessions were timing out; commit to the workspace branch at each milestone so nothing is lost (done for this checkpoint).
