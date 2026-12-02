# Local game files — bring-your-own names and art

> Contract defined by the project owner on 2026-12-02. The app ships no game
> text and no game art, and never will (see the decisions table in `plan.md`).
> Instead, each user picks their own *Fisher Online* install once; the app reads
> fish/map names and textures from it **locally in the browser**. Nothing is
> uploaded, cached remotely, or committed to this repository.

## Layout (relative to the user-picked game folder)

Owner's install: `E:\SteamLibrary\steamapps\steamapps\common\theFisher Online`
(the doubled `steamapps` is real on the owner's machine). Every user picks their
own folder — Steam library drives differ — so nothing below is hard-coded as an
absolute path; the app only knows the **relative** layout.

| Game-relative path | Used for |
|---|---|
| `theFisher_Data/StreamingAssets/Localization/<Language>/fishLang.txt` | fish names in `<Language>` |
| `theFisher_Data/StreamingAssets/Localization/<Language>/maps.txt` | map names in `<Language>` |
| `theFisher_Data/StreamingAssets/Localization/<Language>/_LANGINFO.xml` | language metadata (exact role: pending a sample) |
| `theFisher_Data/StreamingAssets/Textures/Fish/<gameId>.png` | fish art (`<gameId>_<0..3>.png` are alternates; ignored for now) |
| `theFisher_Data/StreamingAssets/Textures/Bases/<gameId>.png` | map art |

Languages on the owner's install: `English`, `Russian`, `German`. The app
**discovers** them (every subfolder of `Localization` holding `fishLang.txt` +
`maps.txt`) instead of hard-coding names, so other installs/versions keep working.
`_LANGINFO.xml` is read when present.

The folder check is: the picked folder contains `theFisher_Data` (case-insensitive).
Anything else → "This doesn't look like a Fisher Online install", nothing loaded.

## Flow in the app

1. **Settings → Game folder → Pick…**
   - Chrome / Edge (File System Access API): one pick of the game root; the app
     navigates to `theFisher_Data/StreamingAssets/…` itself.
   - Firefox (no directory handles): three folder picks via a folder `<input>` —
     `StreamingAssets/Localization`, `StreamingAssets/Textures/Fish`,
     `StreamingAssets/Textures/Bases` — each mounted at its subpath.
2. **Language picker** — the discovered folders; the owner's choice is remembered
   in localStorage (the handle/list itself is not — users re-pick per session
   unless handle persistence in IndexedDB is added later).
3. **Load** — `fishLang.txt`, `maps.txt`, `_LANGINFO.xml` of the chosen language;
   names are joined to the catalog by **gameId** (`catalog.fish[].gameId`,
   `catalog.maps[].gameId`), textures by `<gameId>.png`.

## Rules (owner decisions)

- **No own tables, no fallback chain.** The chosen language's files are the
  single source of names. A missing entry shows the catalog's Latin name
  (or the id for maps); a missing required file is an error, never a silent
  switch to English. The previously committed `public/data/i18n/*.json` are
  not used by the app (their fate is an open owner decision in `plan.md`).
- **Textures** are only ever read from the user's disk and shown via object URLs;
  no bundling, no caching to the repo, no FisherHUB CDN.
- **Proprietary files stay out of git**: `**/fishLang.txt`, `**/maps.txt`,
  `**/_LANGINFO.xml` and `**/*.png` game art are git-ignored (`.gitignore`).
  Test fixtures for the parsers must be synthetic.

## File formats (verified on the owner's three language folders, 2026-12-02)

All three files are **UTF-8 without BOM, CRLF line endings**. `fishLang.txt` is 25–35 KB,
`maps.txt` ~1–1.6 KB, `_LANGINFO.xml` ~160 bytes.

### `fishLang.txt` — INI-style sections

```
[MISC]  (empty)   [MESSAGES]  (empty)   [TYPES]  type_<n>=<label> …
[SMALLFISHES]  //--<id>_NameSmall=…  (commented out in English; live in Russian)
[FISHES]
0_Name=Any fish                      ← id 0 is a placeholder, not a species
<gameId>_Name=<common name>
<gameId>_Latn=<Latin name>
```

Observed quirks the parser tolerates: duplicate keys (68 in English, 125 in Russian —
identical values, or an empty `_Latn` followed by a filled one), spaces around `=`
(`19_Latn = …`, 31 lines in German), trailing spaces in values, empty values, negative ids
(`-1_Name`, `-2_Name`), other suffixes (`<id>_Sex`, `<id>_NameSmall`) and `----` separator
lines. **Rule: key and value are trimmed, empty values are skipped, the last non-empty
value wins** — verified to reproduce every name of the committed en/ru tables. Only
`<positive id>_Name` / `_Latn` are read; everything else in `[FISHES]` is ignored.

### `maps.txt`

```
[MAP_NAMES]
<mapGameId>_Name=<name>      e.g. 13_Name=USA: "Thousand Islands"
```

36 entries on the owner's install (incl. event maps 100/180/185 and ids with no FisherHUB
mapping); the catalog's 30 game-mapped maps all have a name in all three languages.

### `_LANGINFO.xml`

```xml
<langinfo><lang full="English" stname="english" short="EN" chatchannel="english" codepage="65001"/></langinfo>
```

Gives the language's display name (`full`: English / Deutsch / Русский) and short code
(`short`: EN / DE / RU) — used for the language picker labels. Indentation and quote style
vary per file; missing/unreadable → the folder name is shown instead.

### Coverage on the owner's install (2026-12-02)

| Language | fish names | map names | vs. committed table |
|---|---|---|---|
| English (EN) | 284/284 | 30/30 | `en.json` agrees |
| Deutsch (DE) | 284/284 | 30/30 | `de.json` is **stale for 5 fish** (table still has the English fallbacks; the game file now has German names — file wins) |
| Русский (RU) | 284/284 | 30/30 | `ru.json` agrees |

Re-check any time with `npm run names:verify` (reads `samples/<Language>/…`, git-ignored,
or pass a path to the game's `Localization` folder). The same parser the app uses.

## Code map

| File | Responsibility |
|---|---|
| `src/local/gamePaths.ts` | The relative layout above as constants + path builders (`fishTexturePath`, `mapTexturePath`, `languageFiles`, `parseFishTextureName`) |
| `src/local/localFs.ts` | `LocalFs` interface; `MemoryLocalFs` (tests), `fileListsToLocalFs` (folder-input fallback), `handleToLocalFs` (directory handle); `verifyGameLayout`, `discoverLanguages`, `loadLanguageFiles`, `textureCoverage` |
| `src/local/localization.ts` | `parseFishLang`, `parseMapNames`, `parseLangInfo`, `parseLocalization`, `describeLanguages` (labels), `resolveFishName`/`resolveMapName`, `nameCoverage` |
| `src/local/picker.ts` | Browser-only picking: `pickGameFolder()` (File System Access API), `mountFromInput()` (folder `<input>` → mount), `supportsDirectoryPicker()` |
| `src/local/inspect.ts` | `inspectGameFolder` (verify → languages → textures) and `loadNamesFor` (read + parse one language) as plain async functions |
| `src/local/gallery.ts` | `buildGalleryItems`: one tile per catalog fish/map with name, Latin name, ids and texture path |
| `src/state/useGameFolder.ts` | App-level hook owning the picked folder, language choice and loaded names (shared by every page) |
| `src/ui/GameFolderPanel.tsx` | The settings card (presentational): pick → status → language `<select>` → textures + names coverage |
| `src/ui/AssetGalleryPage.tsx` | `#/gallery` test page: all tiles, object URLs created in batches and revoked on leave, text filter |
| `src/ui/hashRoute.ts`, `src/ui/useHashRoute.ts` | `#/` home, `#/gallery` assets — no router dependency |
| `scripts/verify-localization.mjs` | Proof gate over real files (`npm run names:verify`) |
| `tests/localFs.test.mjs`, `tests/localization.test.mjs`, `tests/inspect.test.mjs`, `tests/gallery.test.mjs`, `tests/hashRoute.test.mjs`, `tests/settings.test.mjs` | Layout, verification messages, discovery, no-fallback loading, coverage, folder-input mounting, every parser quirk (synthetic fixtures only), inspect/gallery/router logic, storage guards |

## Open items

- [ ] Owner check of the panel and the `#/gallery` page in a real browser (Chrome/Edge) against their install — the Arena preview iframe cannot open the native folder picker
- [ ] Grid UI consumes the hook's names/tables — M2
- [ ] Persist the directory handle across sessions (IndexedDB) — optional, later
- [ ] `samples/` (owner's three language folders, git-ignored) is the local fixture for `names:verify`; keep it out of git
