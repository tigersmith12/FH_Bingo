# FisherHUB mod — local data map (observed on the owner's PC, 2026-12-01)

> Verified structure from the owner's machine. Contents are **personal** and/or proprietary to FisherOnline/FisherHUB. **None of it is committed to this repository** (see `.gitignore`).

## Locations

| Path | What it is | Usable for bingo? |
|---|---|---|
| `%LOCALAPPDATA%\FisherHUB\Mod\accounts\<hash>\profile.json` | Account basics: `id` (FisherHUB user id), `name`, `locale`, `weightUnit` | Metadata only |
| `%LOCALAPPDATA%\FisherHUB\Mod\catalog-cache\<hash>.json` | Mod's cached game catalog (server copy, `document.schemaVersion: 1`, fetched 2026-11-07, `eTag`). Contains **284 fish** (id/name/latinName/image URL), **32 maps** with `fishIds`, rods/baits/lures, weather/techniques, `mappings` (gameId→siteId, 299 fish entries), theme, UI strings | **Yes** — basis of the bingo catalog (map → fish membership). Raw file stays out of git |
| `%LOCALAPPDATA%\FisherHUB\Mod\drafts\<uuid>.json` (~34 files, ~16 KB each) + empty `drafts/archive/` | **The mod's local catch records** ("drafts", kept after publish). Believed to hold fishId, mapId, weightGrams, lengthCm, screenshots, in-game time/weather | **Yes** — likely the complete catch history; feeds M3 import (once one sample is inspected) |
| `%LOCALAPPDATA%\FisherHUB\Mod\captures\<uuid>.{jpg,json}` | In-game fish screenshots + 288-byte metadata JSON | Optional: attach catch photos to marked squares |
| `%LOCALAPPDATA%\FisherHUB\Mod\catalog-thumbnails\*.png` | Small icons (baits/lures/rods?) from the catalog | Not needed for bingo |
| `%LOCALAPPDATA%\FisherHUB\Mod\outbox\` | Publish queue (empty → all published) | n/a |
| `%LOCALAPPDATA%\FisherHUB\Mod\auth\` | Account token (`token-*.bin`) — credentials | **Never** commit/share |
| `%LOCALAPPDATA%\FisherHUB\game-path.txt` | Path to the game install | Input for the asset sync script |
| `<Game>\theFisher_Data\StreamingAssets\Textures\Fish\<gameId>.png` (+ `_0.._3` variants) | Game's own fish art, keyed by **gameId** (NOT catalog/siteId — see note) | Art source for a local display — copied verbatim to a local folder (commit only after `assets:verify` passes — see below) |
| `<Game>\theFisher_Data\StreamingAssets\Localization\<Language>\{fishLang.txt,maps.txt,_LANGINFO.xml}` (owner's install: `English`, `Russian`, `German`) | Game's own localized fish/map names | Read in the browser from the user's picked install — see `LOCAL-FILES.md`; never committed |

> **Id spaces (verified against the real catalog + owner's photos, 2026-12-01):** the game, its textures and `mappings` use the internal **gameId** (e.g. 569), while catalog `fish[].id` equals the FisherHUB **encyclopedia siteId** (e.g. 286 = Blackspot Seabream). Join: `texture <gameId>.png` → `mappings(namespace=fish)[gameId]` → `fish[siteId]`. Verified 284/284 mapped and 284/284 `gameName` matches catalog names. Examples: `1.png` = Whitebait (no FisherHUB page — skip), `5.png` = White-Eye Bream → siteId 1, `569.png` = Blackspot Seabream → siteId 286, `16.png` = Loach → siteId 11.15 game fish have no FisherHUB entry and are skipped; siteIds 337–345 live at gameIds 626–635 (outside 1–625 — the earlier "625" listing was truncated).

## Derived-data policy

- Raw catalog cache, drafts, captures, auth, caches: **never committed**.
- Images: `scripts/sync-fish-assets.py` copies the game's own textures into a git-ignored folder (`public/local-assets/fish/`). `scripts/verify-fish-assets.py` (`npm run assets:verify`) is the proof gate — PASS (284/284) on the owner's PC, 2026-12-01. The 284 synced textures are committed verbatim as `<gameId>.png` in commit 85daf36; — coverage of every mapped <gameId>.png, PNG signature/CRC/pixel-data decode of exactly the mapped <gameId>.png set, manifest cross-check; exit non-zero on any problem. Images keep the game's own raw <gameId>.png names — no renaming (owner decision 2026-12-01).
- A **trimmed factual catalog** (`public/data/catalog.json` + `i18n/*.json`) is committed — facts only, see `public/data/README.md`.
- **Owner decision (2026-12-01, reversed same day):** the synced fish textures were briefly committed after `npm run assets:verify` passed, with a provenance note. The owner knows the repo is public and states the project is a non-commercial fan effort ("im not selling this"). Reversed after research showed no license/ToS permitting redistribution (R-Age LLC; only the Steam Subscriber Agreement applies; official Workshop tolerates in-game texture mods only). Art is out of the repo; see plan.md. `public/local-assets/fish/manifest.json` (contains local absolute paths) is never committed. Until the verify gate passes, game art stays git-ignored and local.

## Open items

- [ ] One `drafts/<uuid>.json` sample inspected by the owner to design the M3 parser (stays out of git)
- [ ] Confirm whether drafts exist for catches from before mod installation (expected: no)
- [x] Read `game-path.txt` handling in the asset sync script
- [x] Id-space join for fish art (texture gameId → mapping → catalog siteId) — verified with owner's photos
