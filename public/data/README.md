# Derived data

Generated once from the owner's local copies of the FisherHUB mod catalog cache
(`%LOCALAPPDATA%\FisherHUB\Mod\catalog-cache\*.json`) and the game's
`StreamingAssets\Localization\{en,ru,germ}\fishLang.txt` / `maps.txt` (2026-12-01).

| File | Contents |
|---|---|
| `catalog.json` | 284 fish (siteId, gameId, latin name) and 32 maps (siteId, gameId, coords, fish pool `fishIds` are FisherHUB encyclopedia ids) |
| `i18n/en.json` | Fish & map names, English (game localization) |
| `i18n/ru.json` | Fish & map names, Russian (game localization) |
| `i18n/de.json` | Fish & map names, German (game localization; 5 newest fish have no German entry and fall back to English; 12 maps have no game entry and fall back to the catalog name) |

These are names/ids — facts, not creative assets. No FisherHUB or game images,
texts, or UI assets are included or hotlinked. Fish art is local-only via
`npm run assets:sync` and never committed. The game localization files
themselves are NOT in this repository on purpose.

Regenerate (owner's machine only): extract the game localization files to a
local folder, then adapt/run the snippet documented in `docs/MOD-DATA.md`.
