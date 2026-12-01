# FisherHUB recon notes

Findings gathered 2026-12-01 by browsing https://fisher-hub.eu/ with the `fisher-hub.eu`
site publicly reachable through the research proxy. **Network from the dev sandbox itself
cannot reach fisher-hub.eu** (only npm/GitHub/PyPI are allowed), so live API validation
has to happen on a machine/browser that can reach the site.

## What FisherHUB is

Public community site for the game *Fisher Online* (Windows): fish species encyclopedia,
interactive maps of fishing spots, community catches, leaderboards, and an in-game mod
that posts catches without leaving the game.

- ~285 fish species indexed (sitemap of `/fish/<id>` pages)
- 1,529 fishing spots, 32 lakes & rivers (`/maps`)
- Public pages render a lot of content server-side/pre-rendered; the JS bundle is not
  documented publicly.

## Public URL surface (verified with fetch_page)

| Path | Content |
| --- | --- |
| `/` | Landing page |
| `/fish` | Species list (SPA; only first item appears in static HTML) |
| `/fish/<id>` | Species profile: image, large/trophy weight, best baits & lures, locations |
| `/maps` | Map list "Page 1 / 2" (e.g. Karpinsky's Farm id 30 … Kulgu Lake id 15) |
| `/maps/<id>` | Map page (flag, level/cost requirements, species – layout not yet verified) |
| `/community/catches` | Public catch feed |
| `/community/groundbaits` | 47 community groundbaits |
| `/mod` | Mod download page |
| `/profile` | Requires sign-in (redirects to `/login`) |
| `/sitemap.xml` | All fish URLs and fish IDs (282+ entries) |
| `/robots.txt` | Cloudflare-managed; `Content-Signal: search=yes, ai-train=no, use=reference` |

Images live on `https://img.fisher-hub.eu/{fish,bait,lure,map-icon}/<hash>.webp` – they are
publicly hotlinkable on the site itself; attribution to FisherHUB is appropriate.

## The in-game mod (analyzed from the DLL the user supplied)

File `FisherHUB.Mod.dll` (MelonLoader mod, v0.3.0-beta.156, launcher 1.2.1-beta.156),
strings extracted locally, never committed to this repo.

Notable strings/behaviour:

- Display name: `FisherHUB` / assembly `FisherHUB.Mod.dll`. Installs via `FisherHUB-Setup.exe`
  from `https://api.fisher-hub.eu/mod/v1/releases/setup`.
- Connects to site API via config `ApiBaseUrl` (value compiled/configured elsewhere – not
  visible in the DLL strings; the API host referenced by the site is **`https://api.fisher-hub.eu`**).
- **Pairing flow** (shown in mod UI): `Profile > In-game mod > Generate a code` on the
  website, paste `fhub_...` code into mod → `Mod code` screen. Codes are invalid/expired
  handled (`mod.code_expired`); a code stays encrypted on the PC.
- Catches are drafted locally first (`fishGameId`, `mapGameId`, `weightGrams`, `lengthCm`,
  `baitId`, `lureId`, rod, depth, azimuth, in-game time, weather, technique, screenshot,
  `FH:fish` sprite capture). Drafts sync to the site via explicit **Publish** or auto-sync
  when connected ("Will be sent automatically when connected"). Outbox is frozen on disk on
  shutdown. `profile.json` and `game-catalog.json` (fish/bait/lure catalog with game ids)
  exist in the mod's data/config directory.
- `img.fisher-hub.eu` serves images; fish IDs used by the API (`fishId`) bear no obvious
  relation to the site's `/fish/<id>` encyclopedia ids (site uses 2–3 digit ids such as 341).
- The mod is Windows-only, .NET/MelonLoader for the game *Fisher Online*.
- Debugging strings mention screenshots of a "Home" panel, keybinds, appearance settings,
  an outbox store, and `FisherHUB.Probe.dll` (must not be deployed together).

## Unknowns / things to verify

1. **API surface for reads.** Only the mod **upload** path is evidenced
   (`api.fisher-hub.eu`, `/mod/v1/releases/setup`, code pairing). No public
   documentation or Swagger/OpenAPI was found (`/api/*` returns 404/unfetchable).
   Candidate designs: (a) call the API the same way the site SPA does (unknown routes);
   (b) ask the mod's `game-catalog.json` / `profile.json` from the local PC;
   (c) manual import/export; (d) HTML-scrape public pages (fragile, rate-limit unfriendly).
2. **CORS.** Unknown whether `api.fisher-hub.eu` allows cross-origin calls from a
   third-party origin; a small server proxy avoids the issue entirely.
3. **Auth semantics** of the `fhub_...` code: probably a long-lived account-link code for
   the mod. Whether it grants read access ("my catches") is unverified.
4. **Licensing.** The DLL is proprietary; do not redistribute. Content-Signal allows
   reference use; no bulk AI training; treat species images/data as FisherHUB's property.

## Security note

A mod code was pasted in the planning chat. It should be treated as a credential:
keep it out of git (`.env`, git-ignored), and regenerate it in
`Profile > In-game mod` if it is ever exposed.
