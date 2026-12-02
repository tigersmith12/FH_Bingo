# Derived data

> **Status 2026-12-02:** the app no longer loads `i18n/*.json`. Names are read at
> runtime from the user's own game install (`docs/LOCAL-FILES.md`). These tables are
> kept as a developer reference / parser oracle for now and are slated to be removed
> in the first PR. Known staleness: `de.json` still holds English fallbacks for the
> 5 newest fish (gameIds 606, 632–635) that the current German game file translates.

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

Fish & map art: **never committed.** `npm run assets:sync` / `assets:sync:maps`
copy the game's own files (`<gameId>.png`, unchanged) into the git-ignored
`public/local-assets/` for on-PC testing; `npm run assets:verify` /
`assets:verify:maps` prove those local copies (coverage, naming, full PNG
decode, manifest cross-check). The app is planned to let each user load their
own game files in the browser. Note: art was briefly committed on 2026-12-01
(commit 85daf36) and was purged from the branch history the same day after
IP research (R-Age LLC publishes no license permitting redistribution).

Regenerate (owner's machine only): extract the game localization files to a
local folder, then adapt/run the snippet documented in `docs/MOD-DATA.md`.
