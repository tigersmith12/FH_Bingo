# FH_Bingo — Project Definition

> Stable project reference. Changing work, progress, and next steps go in `plan.md`. Keep this concise; update when purpose, constraints, or architecture materially change.

## 1. Purpose

- **What this project does:** a browser-based bingo card generator/tracker for the game *Fisher Online*. Cards are built from the FisherHUB species/maps data (or a user's own custom pool). Users mark squares as they catch fish, optionally seeded by data captured by the FisherHUB in-game mod.
- **Who it is for:** the project owner and other Fisher Online players; primarily the owner (personal fun project).
- **Primary outcomes:** generate replayable bingo cards (per-map and global), track progress locally, and optionally auto-fill squares from the user's real catches.

## 2. Scope and boundaries

- **In scope:** fish bingo card generation (grid sizes, win modes), local progress persistence, manual marking with notes/photos, import of catch data exported/captured by the FisherHUB mod (`game-catalog.json` / `profile.json` style files), a curated species catalog for card pools, static deployment to GitHub Pages and local preview.
- **Out of scope:** re-implementing the FisherHUB site, hosting a public API, posting/publishing catches to FisherHUB on the user's behalf, any server-side user accounts, game automation in the mod, redistribution of the mod binary.
- **Non-negotiable constraints:**
  - No FisherHUB credentials, session tokens, or personal catch data in the repo or in shared artifacts.
  - API reads from FisherHUB only after the owner confirms permission; no scraping at scale; the static site must remain fully usable offline/manual mode.
  - Mod DLL is proprietary; never committed.
  - Works as a static site (GitHub Pages) with localStorage persistence; no backend required.

## 3. Technology and runtime

- **Languages / frameworks:** Vite + React + TypeScript (finalized 2026-12-02; Vite 8 / React 19 / TS 7). Plain CSS; no UI framework unless justified. Pure card rules live in `src/domain/*.ts` with no React or DOM imports so `node --test` runs them directly.
- **Supported platforms:** modern desktop browsers (Chrome/Edge/Firefox); Windows focus (game is Windows-only).
- **External services / models:** none required for core functionality. FisherHUB (public pages + possibly its API/mod files) is the data source; treat all external data as untrusted input.
- **Configuration and secrets:** no secrets in the repo. Any future API proxy URL/token goes in environment config not committed to git (`.env`, git-ignored).

## 4. Architecture overview

Static single-page app with a pluggable **catch source** abstraction:

```
Species catalog (curated JSON: ids, latin names, map associations)
        │
        ▼
Card generator ── seeded RNG ──> Card state ──> persisted to localStorage
        │                                 ▲
        │                                 │
Catch sources:  (1) Manual (click/mark, note, own photo upload)
                (2) Mod import (parse JSON/CSV export from the PC, fuzzy-match species, mark squares)
                (3) FisherHUB API  (experimental; only after owner permission + CORS check; optional self-hosted proxy)

Names & art: read from the user's own game install, picked in the browser
(Localization/<Language>/{fishLang,maps}.txt + _LANGINFO.xml; Textures/{Fish,Bases}/<gameId>.png),
joined by gameId — never bundled, no own tables, no language fallback (docs/LOCAL-FILES.md)
```

UI reads card state only; sources write marks through one reducer-style update path so sync logic lives in one place.

## 5. Important paths

| Path | Responsibility |
|---|---|
| `src/` | Application source (React UI) |
| `src/domain/` | Pure logic: types, seeded RNG, card generation/validation, catalog parsing/pool building — no DOM, tested with `node --test` |
| `src/local/` | User-picked game folder: relative layout constants, `LocalFs` adapters (directory handle / folder input), language discovery & loading — see `docs/LOCAL-FILES.md` |
| `public/data/` | Curated species/maps catalog JSON (created during catalog step) |
| `docs/FISHERHUB-NOTES.md` | Recon of FisherHUB site/mod/API; integration constraints |
| `docs/LOCAL-FILES.md` | Contract for reading names/art from the user's own game install |
| `scripts/check-naming.mjs` | Version-line/branch/PR/tag validator (from template) |
| `plan.md` | Living plan and progress log |

## 6. Data and compatibility

- **Persistent data / formats:** `localStorage` (card state, settings); curated catalog JSON loaded at build/dev time; names and textures are read at runtime from the user's own game folder (`theFisher_Data/StreamingAssets/…`, see `docs/LOCAL-FILES.md`) and never persisted; user-supplied images stored as data URLs in localStorage (size-bounded).
- **Compatibility requirements:** catalog JSON is versioned (`catalogVersion` field); import parsers accept the mod's observed shapes (`fishId`, `mapId`, `weightGrams`, `lengthCm`) and fail loudly on unknown shapes.
- **Safe failure / recovery behavior:** invalid imports are rejected before state changes; localStorage writes are atomic best-effort with a "corrupt state" reset path; catalog load failure falls back to an empty but functional card builder with manual entry.

## 7. Development commands

```text
Install: npm install
Run:     npm run dev
Test:    npm test            (Node unit tests; npm run test:all adds the Python tooling tests)
Check:   npm run check:naming
Build:   npm run build       (type-check + static build to dist/; npm run preview serves it)
```

## 8. Quality and safety requirements

- **Tests required for changes:** card generation (seed determinism, pool validation), bingo/win detection (rows/columns/diagonals/blackout, edge sizes), import parsing (valid/malformed/oversized input), localStorage (de)serialization. Deterministic, offline, no network in tests.
- **Security / privacy considerations:** untrusted JSON from imports and API responses validated at the boundary; no secrets; no credential logging; CSP-friendly static output; attribution for FisherHUB assets.
- **Performance / resource bounds:** catalog bounded (~300 fish entries); import files bounded (e.g. ≤ 5 MB); images downscaled before storage; no unbounded polling.
- **Accessibility / usability:** keyboard-markable squares, focus-visible styles, sufficient contrast, semantic HTML; reduced-motion support for celebrations.

## 9. Decisions and terminology

- **Catch source** — pluggable module that reports caught species; order: manual → mod import → API.
- **Card scope** — `map` (species of one map), `global` (all species), or `custom` (user list).
- **Win mode** — toggles: line (rows/cols/diagonals), blackout (full card). Standard card is 5×5 with a FREE centre; 3×3/5×5/7×7 selectable.
- **Season/league** — optional named resets of progress (future).
- **FisherHUB** — third-party community site for Fisher Online; this project is unofficial fan tooling, not affiliated.

## 10. Ownership and review

- **Project owner / approver:** tigersmith12 (repo owner).
- **Changes requiring explicit approval:** any live API calls to FisherHUB, redistribution of FisherHUB-derived catalogs/images, releases/tags, merging to a version-line branch, adding a backend component.

---

**Maintenance rule:** keep this as the stable project reference. Put changing work, progress, and next steps in `plan.md`.
