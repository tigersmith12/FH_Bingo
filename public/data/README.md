# Derived data

Generated once from the owner's local copies of the FisherHUB mod catalog cache
(`%LOCALAPPDATA%\FisherHUB\Mod\catalog-cache\*.json`) and the game's
`StreamingAssets\Localization\{en,ru,germ}\fishLang.txt` / `maps.txt` (2026-12-01).

| File | Contents |
|---|---|
| `catalog.json` | 284 fish (siteId, gameId, latin name) and 32 maps (siteId, gameId, coords, fish pool `fishIds` are FisherHUB encyclopedia ids) |
| `i18n/en.json` | Fish & map names, English (game localization) |
| `i18n/ru.json` | Fish & map names, Russian (game localization) |
| `i18n/de.json` | Fish & map names, German (game localization; 5 newest fish have no German entry and fall back to English; maps without a German entry fall back to English, and the two maps with no game mapping at all (siteIds 22 and 24) fall back to the catalog's English name) |

These are names/ids — facts, not creative assets. No FisherHUB or game images,
texts, or UI assets are included or hotlinked. The game localization files
themselves are NOT in this repository on purpose.

Fish art: `npm run assets:sync` copies the game's own textures to
`public/local-assets/fish/<gameId>.png` (the game's own names — no renaming;
owner decision 2026-12-01). `npm run assets:verify` is the gate that proves
the copy is complete and intact (all 284 expected files present, full PNG
signature/CRC/pixel-data decode, manifest cross-check). Status:
**`assets:verify` exits 0 (PASS, 284/284) on the owner's PC (2026-12-01)**, and
the synced textures are now committed verbatim as `<gameId>.png` (commit
85daf36), per the owner's decision taken with full knowledge that the repo is
public. Provenance of the art is recorded in `docs/MOD-DATA.md`.

Regenerate (owner's machine only): extract the game localization files to a
local folder, then adapt/run the snippet documented in `docs/MOD-DATA.md`.
