# FH_Bingo

A browser-based bingo card generator and tracker for *Fisher Online*.

## Features

- **Seeded Bingo Cards**: Generate `3×3` to `7×7` cards with an optional seed so players can share the exact same board.
- **Map & Size Options**: Play across all maps, a single map, or multiple selected maps, with an option to include fish size variants (`Tiny` – `Trophy`).
- **Bring Your Own Game Files**: Load localization (`fishLang.txt`, `maps.txt`, `_LANGINFO.xml`) and fish textures directly from your local *Fisher Online* install in the browser — no game files are bundled or uploaded.
- **Win Detection & Persistence**: Click squares to mark/unmark catches, track `BINGO!` lines and `BLACKOUT!`, and keep your current card saved in `localStorage`.

## Local Development

```bash
npm ci
npm run dev
```

Run tests and build:

```bash
npm test
npm run typecheck
npm run build
```

## Disclaimer

Unofficial fan project — not affiliated with *Fisher Online*, R-Age LLC, or FisherHUB.
