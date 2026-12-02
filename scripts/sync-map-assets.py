#!/usr/bin/env python3
"""
Sync Fisher Online map art into a local folder (git-ignored).

Reads the committed catalog at public/data/catalog.json (facts only). For every
catalog map that has a game mapping, copies <Bases>/<gameId>.png verbatim —
the game's own filename, unchanged. The app resolves the bingo map's siteId ->
gameId from catalog.json at runtime.

What it does NOT do:
  * touch anything outside the output folder,
  * copy Back*.jpg (main-menu art — not map images),
  * commit anything. Map art may be committed only after
    `npm run assets:verify:maps` passes AND the owner explicitly approves
    (same process used for fish art).

Two catalog maps (siteIds 22 'Norwegian Sea' and 24 'Madeira') have no game
mapping and therefore no map art — they are reported as skipped.

Usage:
  python scripts/sync-map-assets.py                    # auto-detect source
  python scripts/sync-map-assets.py --source "E:\\...\\Textures\\Bases"
  python scripts/sync-map-assets.py --dry-run          # show plan, write nothing
  python scripts/sync-map-assets.py --force            # overwrite existing files
  python scripts/verify-map-assets.py                  # prove the result
"""
from __future__ import annotations

import argparse
import json
import shutil
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_CATALOG = REPO_ROOT / "public" / "data" / "catalog.json"
DEFAULT_OUT = REPO_ROOT / "public" / "local-assets" / "maps"
FALLBACK_BASES_DIR = Path(r"E:\SteamLibrary\steamapps\steamapps\common\theFisher Online\theFisher_Data\StreamingAssets\Textures\Bases")
MAX_MAPS = 500
MAX_FILE_BYTES = 64 * 1024 * 1024


def fail(msg: str) -> "SystemExit":
    return SystemExit(f"error: {msg}")


def load_maps(path: Path) -> tuple[list[dict], dict]:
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
    if not isinstance(data, dict) or not isinstance(data.get("maps"), list):
        raise fail(f"catalog {path}: top-level object with a 'maps' list is required")
    maps = data["maps"]
    if len(maps) > MAX_MAPS:
        raise fail(f"catalog {path}: {len(maps)} maps (limit {MAX_MAPS})")
    out, seen = [], set()
    for i, entry in enumerate(maps):
        if not isinstance(entry, dict):
            continue
        mid = entry.get("id")
        if not isinstance(mid, int) or isinstance(mid, bool):
            continue
        if mid in seen:
            continue
        seen.add(mid)
        gid = entry.get("gameId")
        gid = int(gid) if isinstance(gid, (int,)) and not isinstance(gid, bool) else None
        out.append({"id": mid, "gameId": gid,
                    "x1": entry.get("x1"), "y1": entry.get("y1"),
                    "x2": entry.get("x2"), "y2": entry.get("y2"),
                    "fishCount": len(entry.get("fishIds", [])) if isinstance(entry.get("fishIds"), list) else None})
    if not out:
        raise fail(f"catalog {path}: no usable maps")
    return sorted(out, key=lambda m: m["id"]), data.get("source", {})


def find_png(source: Path, game_id: int) -> Path | None:
    direct = source / f"{game_id}.png"
    if direct.is_file():
        return direct
    try:
        for p in source.iterdir():
            if p.is_file() and p.suffix.lower() == ".png" and p.stem == str(game_id):
                return p
    except OSError as exc:
        raise fail(f"cannot read source dir {source}: {exc}")
    return None


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="Copy map textures verbatim for local use. No network, no commits.")
    ap.add_argument("--source", type=Path, default=None, help="Folder with the map textures (default: known path from the owner's PC)")
    ap.add_argument("--catalog", type=Path, default=DEFAULT_CATALOG, help="public/data/catalog.json (default)")
    ap.add_argument("--out", type=Path, default=DEFAULT_OUT, help="Output folder (default: <repo>/public/local-assets/maps — git-ignored)")
    ap.add_argument("--dry-run", action="store_true", help="Print the plan without copying anything")
    ap.add_argument("--force", action="store_true", help="Overwrite existing output files")
    args = ap.parse_args(argv)

    source = args.source or (FALLBACK_BASES_DIR if FALLBACK_BASES_DIR.is_dir() else None)
    if source is None or not source.is_dir():
        raise fail('map texture folder not found; pass --source "E:\\...\\StreamingAssets\\Textures\\Bases"')

    maps, source_meta = load_maps(args.catalog)
    usable = [m for m in maps if m["gameId"] is not None]
    skipped = [m["id"] for m in maps if m["gameId"] is None]

    plan, missing = [], []
    for m in usable:
        png = find_png(source, m["gameId"])
        if png is None:
            missing.append({"id": m["id"], "gameId": m["gameId"]})
        else:
            plan.append({**m, "file": f"{m['gameId']}.png", "src": str(png)})

    print(f"catalog : {args.catalog}")
    print(f"source  : {source}")
    print(f"maps    : {len(maps)} in catalog — {len(usable)} with a game mapping, {len(skipped)} without (siteIds {skipped})")
    print(f"match   : {len(plan)}/{len(usable)} mapped maps have a source PNG")
    if missing:
        print(f"missing : {len(missing)}: {missing}")

    if args.dry_run:
        print("\n--dry-run: nothing written. Plan:")
        for item in plan:
            print(f"  siteId {item['id']:>3} (gameId {item['gameId']:>3})  {Path(item['src']).name} -> {item['file']}  ({item['fishCount']} fish)")
        return 0

    out = args.out
    out.mkdir(parents=True, exist_ok=True)
    copied = skipped_files = 0
    for item in plan:
        src = Path(item["src"])
        dst = out / item["file"]
        if dst.exists() and not args.force:
            try:
                if dst.stat().st_size == src.stat().st_size:
                    skipped_files += 1
                    continue
            except OSError:
                pass
        shutil.copy2(src, dst)
        copied += 1

    manifest = {
        "source": {"dir": str(source), "catalogSavedAt": source_meta.get("savedAtUtc"), "catalogOrigin": source_meta.get("origin")},
        "maps": [{"id": m["id"], "gameId": m["gameId"], "file": m["file"], "fishCount": m["fishCount"]} for m in plan],
        "missing": missing,
        "skippedNoGameMapping": skipped,
    }
    (out / "manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"\ncopied : {copied} file(s) | skipped (unchanged): {skipped_files} | manifest: {out / 'manifest.json'}")
    print("Map art is NOT committed: keep it local until `npm run assets:verify:maps` passes and the owner approves committing it.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
