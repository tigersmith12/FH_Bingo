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
| `<Game>\theFisher_Data\StreamingAssets\Textures\Fish\<id>.png` (+ `_0.._3` variants) | Game's own fish art, keyed by game fish id (id space matches the catalog) | Art source for a local display — copy to a git-ignored local folder, never committed |

## Derived-data policy

- Raw catalog cache, drafts, captures, auth, caches: **never committed**.
- Images: local-only via `scripts/sync-fish-assets.mjs` into a git-ignored folder (e.g. `local-assets/fish/`). Plan pages deployment without game art (placeholders/initials or user-provided images).
- A **trimmed factual catalog** (fish id, name, latinName, map memberships) may be committed **only after the owner approves**, with attribution. Until then it is generated locally.

## Open items

- [ ] One `drafts/<uuid>.json` sample inspected by the owner to design the M3 parser (stays out of git)
- [ ] Confirm whether drafts exist for catches from before mod installation (expected: no)
- [ ] Read `game-path.txt` handling in the asset sync script
