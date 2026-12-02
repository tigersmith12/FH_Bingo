#!/usr/bin/env python3
"""
Sync Fisher Online fish art into the repo's git-ignored public/local-assets/fish folder.

Reads the FisherHUB mod's catalog cache (the file the mod downloads from
https://api.fisher-hub.eu) to get the canonical fish list (game fish id ->
name/latinName), then looks for the game's own texture for each fish at
<fish-dir>/<id>.png and copies it to <out>/<gameId>.png — the game's own filename, unchanged
(e.g. public/local-assets/fish/5.png). The app resolves siteId -> gameId via
public/data/catalog.json, so no renames are needed.

What it does NOT do:
  * download anything (no network, no FisherHUB CDN),
  * touch or modify anything outside the output folder,
  * commit anything (public/local-assets/ is git-ignored; game art is proprietary).

Usage:
  python scripts/sync-fish-assets.py                     # auto-detect paths
  python scripts/sync-fish-assets.py --fish-dir "E:\\...\\Textures\\Fish" \
      --catalog "C:\\...\\catalog-cache\\<hash>.json" --out public/local-assets/fish
  python scripts/sync-fish-assets.py --dry-run           # show plan, write nothing
  python scripts/sync-fish-assets.py --include-variants  # also copy <id>_0..3.png as-is
  python scripts/sync-fish-assets.py --force             # overwrite existing files
  python scripts/verify-fish-assets.py                   # prove the result is complete/intact
"""
from __future__ import annotations

import argparse
import json
import re
import shutil
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_OUT = REPO_ROOT / "public" / "local-assets" / "fish"
FALLBACK_FISH_DIR = Path(r"E:\SteamLibrary\steamapps\steamapps\common\theFisher Online\theFisher_Data\StreamingAssets\Textures\Fish")
TEXTURE_TEXTURE_RE = re.compile(r"^(-?\d+)(?:_(\d+))?\.png$", re.IGNORECASE)
MAX_FISH = 5000          # catalog has ~284; refuse absurd inputs
MAX_FILE_BYTES = 64 * 1024 * 1024


def fail(msg: str) -> "SystemExit":
    return SystemExit(f"error: {msg}")


def mod_data_root() -> Path | None:
    """%LOCALAPPDATA%\\FisherHUB — where the launcher keeps its files (Windows)."""
    import os
    local = os.environ.get("LOCALAPPDATA")
    if not local:
        return None
    return Path(local) / "FisherHUB"


def detect_fish_dir() -> Path | None:
    root = mod_data_root()
    if root:
        gp = root / "game-path.txt"
        try:
            if gp.is_file():
                raw = gp.read_text(encoding="utf-8", errors="replace").strip().strip('"').strip("'")
                if raw:
                    candidate = Path(raw) / "theFisher_Data" / "StreamingAssets" / "Textures" / "Fish"
                    if candidate.is_dir():
                        return candidate
                    if Path(raw).is_dir() and Path(raw).name.lower() == "fish":
                        return Path(raw)
        except OSError:
            pass
    if FALLBACK_FISH_DIR.is_dir():
        return FALLBACK_FISH_DIR
    return None


def detect_catalog() -> Path | None:
    root = mod_data_root()
    if not root:
        return None
    cache = root / "Mod" / "catalog-cache"
    try:
        candidates = sorted(cache.glob("*.json"), key=lambda p: p.stat().st_mtime, reverse=True)
    except OSError:
        return None
    return candidates[0] if candidates else None


def load_catalog(path: Path) -> tuple[list[dict], dict, list[dict]]:
    """Return (fish_list, meta, mappings). Tolerates the {'document': {...}} wrapper the
    mod writes, as well as a bare {'fish': [...]} document.

    mappings: raw [{namespace, gameId, gameName, siteId, status}] entries for
    namespace 'fish'. KEY FACT (verified 2026-12-01): the game's textures and
    mappings use the game's internal fish id ("gameId"), while catalog fish[].id
    equals the FisherHUB encyclopedia id ("siteId"). The join is always
    texture <gameId>.png -> mapping -> catalog fish[siteId].
    """
    try:
        raw = path.read_bytes()
    except OSError as exc:
        raise fail(f"cannot read catalog {path}: {exc}")
    if len(raw) > MAX_FILE_BYTES:
        raise fail(f"catalog {path} is {len(raw)} bytes (limit {MAX_FILE_BYTES})")
    try:
        data = json.loads(raw)
    except json.JSONDecodeError as exc:
        raise fail(f"catalog {path} is not valid JSON: {exc}")
    if not isinstance(data, dict):
        raise fail(f"catalog {path}: top-level must be an object")
    doc = data.get("document") if isinstance(data.get("document"), dict) else data
    fish = doc.get("fish")
    if not isinstance(fish, list):
        raise fail(f"catalog {path}: missing 'fish' list")
    if not fish:
        raise fail(f"catalog {path}: 'fish' list is empty")
    if len(fish) > MAX_FISH:
        raise fail(f"catalog {path}: {len(fish)} fish (limit {MAX_FISH})")
    out: list[dict] = []
    seen: set[int] = set()
    for i, entry in enumerate(fish):
        if not isinstance(entry, dict):
            raise fail(f"catalog {path}: fish[{i}] is not an object")
        fid = entry.get("id")
        name = entry.get("name")
        if not isinstance(fid, int) or isinstance(fid, bool):
            raise fail(f"catalog {path}: fish[{i}] has missing/invalid 'id'")
        if fid in seen:
            raise fail(f"catalog {path}: duplicate fish id {fid}")
        seen.add(fid)
        if not isinstance(name, str) or not name.strip():
            raise fail(f"catalog {path}: fish[{i}] (id {fid}) has missing/invalid 'name'")
        latin = entry.get("latinName")
        out.append({
            "id": fid,
            "name": name.strip(),
            "latinName": latin.strip() if isinstance(latin, str) and latin.strip() else None,
        })
    out.sort(key=lambda f: f["id"])

    raw_mappings = doc.get("mappings")
    mappings: list[dict] = []
    if isinstance(raw_mappings, list):
        for i, m in enumerate(raw_mappings):
            if not isinstance(m, dict):
                continue
            if m.get("namespace") != "fish":
                continue
            gid = m.get("gameId")
            sid = m.get("siteId")
            try:
                gid = int(str(gid).strip())
            except (TypeError, ValueError):
                continue
            if sid is not None:
                try:
                    sid = int(sid)
                except (TypeError, ValueError):
                    sid = None
            mappings.append({"gameId": gid, "siteId": sid, "gameName": m.get("gameName")})
    meta = {
        "schemaVersion": doc.get("schemaVersion"),
        "locale": doc.get("locale"),
        "maps": len(doc.get("maps", [])) if isinstance(doc.get("maps"), list) else None,
        "catalogFishCount": len(out),
        "catalogSavedAt": data.get("savedAtUtc") if isinstance(data, dict) else None,
        "catalogOrigin": data.get("origin") if isinstance(data, dict) else None,
    }
    return out, meta, mappings


def scan_fish_dir(fish_dir: Path) -> dict[int, dict]:
    """Map fish id -> {'base': Path, 'variants': {variant_int: Path}}."""
    found: dict[int, dict] = {}
    try:
        entries = list(fish_dir.iterdir())
    except OSError as exc:
        raise fail(f"cannot read fish dir {fish_dir}: {exc}")
    for path in entries:
        if not path.is_file():
            continue
        m = TEXTURE_TEXTURE_RE.match(path.name)
        if not m:
            continue
        fid = int(m.group(1))
        variant = int(m.group(2)) if m.group(2) is not None else None
        slot = found.setdefault(fid, {"base": None, "variants": {}})
        try:
            if path.stat().st_size > MAX_FILE_BYTES:
                continue
        except OSError:
            continue
        if variant is None:
            slot["base"] = path
        else:
            slot["variants"][variant] = path
    return found


def build_plan(fish: list[dict], mappings: list[dict], textures: dict[int, dict], include_variants: bool) -> dict:
    """texture(gameId) --mapping--> catalog fish(siteId). Images keep the game's
    own <gameId>.png names; the siteId is only used to decide which textures
    to copy. The app joins siteId -> gameId via public/data/catalog.json."""
    by_site = {f["id"]: f for f in fish}
    plan_fish, missing = [], []
    no_catalog_entry, seen_site_ids, used_game_ids = [], set(), set()

    for m in sorted(mappings, key=lambda m: (m["siteId"] is None, m["siteId"] or 0, m["gameId"])):
        game_id, site_id = m["gameId"], m["siteId"]
        used_game_ids.add(game_id)  # mapped either way; not "unreferenced"
        if site_id is None:
            continue  # game fish without a FisherHUB entry; nothing to target
        f = by_site.get(site_id)
        if f is None:
            no_catalog_entry.append({"gameId": game_id, "siteId": site_id})
            continue
        if site_id in seen_site_ids:
            continue  # duplicate mapping for the same siteId; first (lowest gameId) wins
        seen_site_ids.add(site_id)
        dest_base = f"{game_id}.png"
        tex = textures.get(game_id, {})
        base = tex.get("base")
        variants = sorted(tex.get("variants", {}).items())
        if base:
            plan_fish.append({**f, "siteId": site_id, "gameId": game_id, "dest": dest_base, "src": str(base),
                              "variantCopies": (
                                  [{"variant": v, "dest": f"{game_id}_{v}.png", "src": str(p)} for v, p in variants]
                                  if include_variants else [])})
        else:
            missing.append({"id": site_id, "gameId": game_id, "name": f["name"]})

    plan_fish.sort(key=lambda f: f["siteId"])
    missing.sort(key=lambda f: f["id"])
    unmapped_catalog = sorted(fid for fid in by_site if fid not in seen_site_ids)
    extra = sorted(i for i in textures if i not in used_game_ids)
    return {"fish": plan_fish, "missing": missing, "noFisherHubEntry": [m["gameId"] for m in mappings if m["siteId"] is None],
            "siteIdsNotInCatalog": no_catalog_entry, "unmappedCatalogFish": unmapped_catalog, "extraPngs": extra}


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="Copy fish textures verbatim for local use (git-ignored). No network, no commits.")
    ap.add_argument("--fish-dir", type=Path, default=None, help="Folder with <id>.png textures (default: auto-detect via game-path.txt / known paths)")
    ap.add_argument("--catalog", type=Path, default=None, help="Path to the FisherHUB catalog-cache JSON (default: newest in the mod's catalog-cache)")
    ap.add_argument("--out", type=Path, default=DEFAULT_OUT, help="Output folder (default: <repo>/public/local-assets/fish — git-ignored, local test only)")
    ap.add_argument("--include-variants", action="store_true", help="Also copy <id>_0..3.png verbatim (e.g. 5_0.png)")
    ap.add_argument("--force", action="store_true", help="Overwrite existing output files")
    ap.add_argument("--dry-run", action="store_true", help="Print the plan without copying anything")
    args = ap.parse_args(argv)

    fish_dir = args.fish_dir or detect_fish_dir()
    if fish_dir is None or not fish_dir.is_dir():
        raise fail("fish texture folder not found; pass --fish-dir \"E:\\...\\theFisher_Data\\StreamingAssets\\Textures\\Fish\"")

    catalog_path = args.catalog or detect_catalog()
    if catalog_path is None or not catalog_path.is_file():
        raise fail("catalog cache JSON not found; pass --catalog \"C:\\...\\catalog-cache\\<hash>.json\"")

    fish, meta, mappings = load_catalog(catalog_path)
    textures = scan_fish_dir(fish_dir)
    plan = build_plan(fish, mappings, textures, args.include_variants)

    print(f"catalog : {catalog_path}")
    print(f"fish dir: {fish_dir}")
    print(f"meta    : schemaVersion={meta['schemaVersion']} locale={meta['locale']} maps={meta['maps']} fish={meta['catalogFishCount']}")
    print(f"match   : {len(plan['fish'])}/{meta['catalogFishCount']} catalog fish mapped to local art")
    print(f"missing : {len(plan['missing'])} catalog fish without texture: {[m['id'] for m in plan['missing']]}")
    print(f"skipped : {len(plan['noFisherHubEntry'])} game fish with no FisherHUB entry; {len(plan['extraPngs'])} textures unreferenced")
    if plan["siteIdsNotInCatalog"]:
        print(f"warning : {len(plan['siteIdsNotInCatalog'])} siteIds in mappings not found in catalog: {plan['siteIdsNotInCatalog']}")
    if plan["unmappedCatalogFish"]:
        print(f"warning : {len(plan['unmappedCatalogFish'])} catalog fish have no game mapping: {plan['unmappedCatalogFish']}")
    if plan["extraPngs"]:
        print(f"unreferenced texture ids (first 15): {plan['extraPngs'][:15]}{' ...' if len(plan['extraPngs']) > 15 else ''}")

    if args.dry_run:
        print("\n--dry-run: nothing written. Example copies:")
        for item in plan["fish"][:10]:
            print(f"  siteId {item['siteId']:>3} (gameId {item['gameId']:>3})  {Path(item['src']).name} -> {item['dest']}")
        return 0

    out = args.out
    out.mkdir(parents=True, exist_ok=True)
    copied = skipped = 0
    for item in plan["fish"]:
        dst = out / item["dest"]
        jobs = [(Path(item["src"]), dst)] + [(Path(v["src"]), out / v["dest"]) for v in item["variantCopies"]]
        for src, dest in jobs:
            if dest.exists() and not args.force:
                if dest.stat().st_size == src.stat().st_size:
                    skipped += 1
                    continue
            shutil.copy2(src, dest)
            copied += 1

    manifest = {
        "source": {"catalogSavedAt": meta["catalogSavedAt"], "catalogOrigin": meta["catalogOrigin"],
                   "catalogSchemaVersion": meta["schemaVersion"], "fishDir": str(fish_dir)},
        "fish": [
            {"id": f["siteId"], "gameId": f["gameId"], "name": f["name"], "latinName": f["latinName"], "file": f["dest"]}
            for f in plan["fish"]
        ],
        "missing": plan["missing"],
        "skippedNoFisherHubEntry": plan["noFisherHubEntry"],
        "siteIdsNotInCatalog": plan["siteIdsNotInCatalog"],
        "unmappedCatalogFish": plan["unmappedCatalogFish"],
        "unmatchedPngIds": plan["extraPngs"],
    }
    (out / "manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"\ncopied : {copied} file(s) | skipped (unchanged): {skipped} | manifest: {out / 'manifest.json'}")
    print("public/local-assets/ is git-ignored — game art stays local until `npm run assets:verify` passes; see docs/MOD-DATA.md.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
