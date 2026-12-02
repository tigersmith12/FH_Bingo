# FH_Bingo — Living Plan

> Active work plan. Update status, blockers, and next steps as work changes. Confirm substantial scope changes with the project owner (tigersmith12).

## Current status

- **Updated:** 2026-12-01
- **Current milestone:** M1 — Foundation & card generator skeleton
- **Overall status:** ACTIVE
- **Next checkpoint:** owner go-ahead to scaffold the Vite + React + TypeScript app; one sample `drafts/<uuid>.json` for M3 parser design
- **Blockers / decisions needed:**
  - Create the version-line branch `v0.01` on GitHub (owner task or explicit approval) and decide PR flow (see GITHUB.md)
  - Permission from FisherHUB for API reads, or confirmation we stay manual/import-only
  - Whether to credit/hotlink FisherHUB fish images or use user-supplied images only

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
- [ ] **Scaffold the app** — Vite + React + TypeScript, plain CSS, hash routing so it works on GitHub Pages subpath; Done when: `npm run dev` serves a placeholder page and `npm run build` outputs `dist/`
- [ ] **Domain types + seed logic** — `Species`, `MapInfo`, `Card`, `WinMode`; seeded RNG (mulberry32); pool validation (custom pool ≥ card size, duplicates rejected); Done when: unit tests cover seed determinism and pool validation
- [ ] **Catalog bootstrap v0** — hand-curated JSON (start ~15–25 fish with weights/map links from `/fish/<id>` public pages + a few maps from `/maps`); Done when: catalog loads, cards generate from `map`/`global`/`custom` pools, schema documented in `public/data/README.md`

### Next — M2: Card UI + manual tracking

- [ ] **Bingo grid UI** — responsive grid, fish image (or placeholder), name, marked state, notes; keyboard accessible; Done when: renders 3×3/5×5/7×7, center FREE on odd sizes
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

- 2026-12-01 — Repository scaffolded; `.gitignore` (mod DLL excluded); README seeded; `docs/FISHERHUB-NOTES.md` recon (site surface, mod strings analysis, security note)
- 2026-12-01 — Adopted `ai-workspace-template` (v0.1.1) foundation: agent agreement, project/plan docs, version-line workflow (`GITHUB.md`), PR template, CI + branch-naming workflows, `check-naming.mjs` + versioning tests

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

## Handoff notes

- **What changed since the last checkpoint:** template foundation adopted; bingo plan drafted; no app code yet.
- **What should happen next:** owner reviews this plan; approve scaffold (Vite + React + TS) and create `v0.01` on GitHub; then M1 implementation begins on `arena/dd4951ab-fh-bingo`.
- **Useful files / commands:** `npm test`, `npm run check:naming`, `docs/FISHERHUB-NOTES.md`, `project.md`, `GITHUB.md`.
