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

## Code map

| File | Responsibility |
|---|---|
| `src/local/gamePaths.ts` | The relative layout above as constants + path builders (`fishTexturePath`, `mapTexturePath`, `languageFiles`, `parseFishTextureName`) |
| `src/local/localFs.ts` | `LocalFs` interface; `MemoryLocalFs` (tests), `fileListsToLocalFs` (folder-input fallback), `handleToLocalFs` (directory handle); `verifyGameLayout`, `discoverLanguages`, `loadLanguageFiles`, `textureCoverage` |
| `src/local/picker.ts` | Browser-only picking: `pickGameFolder()` (File System Access API), `mountFromInput()` (folder `<input>` → mount), `supportsDirectoryPicker()` |
| `src/ui/GameFolderPanel.tsx` | The settings card: pick → verify → language `<select>` → texture coverage; remembers the language via `src/state/settings.ts` |
| `tests/localFs.test.mjs`, `tests/settings.test.mjs` | Prove the layout, verification messages, discovery, no-fallback loading, coverage, folder-input mounting and storage guards |

## Open items

- [ ] Exact format of `fishLang.txt`, `maps.txt`, `_LANGINFO.xml` (sample from the owner's install; parser + synthetic fixtures follow) — owner will attach them; drop into the git-ignored `samples/` folder
- [ ] `_LANGINFO.xml`: what it carries (language display names? codes?) and whether the picker should use it instead of folder names
- [ ] Owner check of the panel in a real browser (Chrome/Edge) against their install — the Arena preview iframe cannot open the native folder picker
- [ ] Persist the directory handle across sessions (IndexedDB) — optional, later
