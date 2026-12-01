# FH_Bingo

A fun **bingo card** generator/tracker for [Fisher Online](https://fisher-hub.eu/),
built around the public [FisherHUB](https://fisher-hub.eu/) community site.

Idea: generate a bingo card of fish for **one specific map** (or **all maps**), track which
species you have caught — fed by the FisherHUB in-game mod / API — and mark the squares
as you land them.

## Status

🚧 Planning / early scaffold. The FisherHUB integration design is being decided — see
[docs/FISHERHUB-NOTES.md](docs/FISHERHUB-NOTES.md) for recon of the site, the in-game
mod, and the open questions before we build.

## Planned shape

- Static-first web page (bingo grid, card generator, local progress tracking)
- Optional small backend/proxy if calling the FisherHUB API needs auth/CORS handling
- Data source options under discussion: FisherHUB API (read your catches),
  local mod export files, or manual entry with CSV import

## Contributing

Work happens on the `arena/…` branch; see commits for the implementation log.
