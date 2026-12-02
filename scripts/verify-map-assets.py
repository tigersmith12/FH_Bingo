#!/usr/bin/env python3
"""
Verify map art synced by scripts/sync-map-assets.py against public/data/catalog.json.

Same checks as scripts/verify-fish-assets.py, applied to maps: coverage of
every mapped catalog map by <dir>/<gameId>.png, no extras/duplicates, full PNG
signature/CRC/pixel-data decode, manifest cross-check. Offline, stdlib only.

Exit codes: 0 = verified, 1 = verification failed, 2 = usage/catalog error.
"""
from __future__ import annotations

import argparse
import json
import sys
import importlib.util
from pathlib import Path

_here = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("verify_fish_assets", _here / "verify-fish-assets.py")
_fish = importlib.util.module_from_spec(spec)
spec.loader.exec_module(_fish)

verify_png = _fish.verify_png
fail = _fish.fail

REPO_ROOT = _here.parent
DEFAULT_DIR = REPO_ROOT / "public" / "local-assets" / "maps"
DEFAULT_CATALOG = REPO_ROOT / "public" / "data" / "catalog.json"
MIN_FILE_BYTES = 512
MIN_DIMENSION = 16


def load_mapped_maps(path: Path) -> list[dict]:
    try:
        data = json.loads(path.read_bytes())
    except OSError as exc:
        raise fail(f"cannot read catalog {path}: {exc}")
    except json.JSONDecodeError as exc:
        raise fail(f"catalog {path} is not valid JSON: {exc}")
    if not isinstance(data, dict) or not isinstance(data.get("maps"), list):
        raise fail(f"catalog {path}: top-level object with a 'maps' list is required")
    out, seen_ids, seen_game_ids = [], set(), set()
    for i, entry in enumerate(data["maps"]):
        if not isinstance(entry, dict) or not isinstance(entry.get("id"), int):
            continue
        mid = entry["id"]
        gid = entry.get("gameId")
        gid = gid if isinstance(gid, int) and not isinstance(gid, bool) else None
        if mid in seen_ids:
            continue
        seen_ids.add(mid)
        if gid is None:
            continue
        if gid in seen_game_ids:
            raise fail(f"catalog {path}: duplicate gameId {gid} (would collide on disk)")
        seen_game_ids.add(gid)
        out.append({"id": mid, "gameId": gid})
    if not out:
        raise fail(f"catalog {path}: no mapped maps")
    return sorted(out, key=lambda m: m["id"])


def verify_manifest(out_dir: Path, expected_game_ids: set[int]) -> tuple[list[str], list[str]]:
    manifest = out_dir / "manifest.json"
    errors: list[str] = []
    warnings: list[str] = []
    if not manifest.is_file():
        return errors, ["manifest.json not found (run sync without deleting it)"]
    try:
        data = json.loads(manifest.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        return [f"manifest.json unreadable: {exc}"], warnings
    entries = data.get("maps") if isinstance(data, dict) else None
    if not isinstance(entries, list):
        return ["manifest.json: missing 'maps' list"], warnings
    seen: set[int] = set()
    for i, entry in enumerate(entries):
        if not isinstance(entry, dict):
            errors.append(f"manifest.json: maps[{i}] is not an object")
            continue
        gid = entry.get("gameId")
        fname = entry.get("file")
        if not isinstance(gid, int) or gid not in expected_game_ids:
            errors.append(f"manifest.json: maps[{i}] has unknown/missing gameId {gid!r}")
            continue
        if gid in seen:
            errors.append(f"manifest.json: duplicate entry for gameId {gid}")
            continue
        seen.add(gid)
        if fname != f"{gid}.png":
            errors.append(f"manifest.json: gameId {gid} file {fname!r} != expected {f'{gid}.png'!r}")
        elif not (out_dir / fname).is_file():
            errors.append(f"manifest.json: gameId {gid} lists {fname} but the file is not on disk")
    return errors, warnings


def run(directory: Path, catalog: Path, strict: bool = False) -> dict:
    maps = load_mapped_maps(catalog)
    expected = {m["gameId"]: f"{m['gameId']}.png" for m in maps}
    expected_names = set(expected.values())

    report: dict = {"dir": str(directory), "catalog": str(catalog),
                    "mappedMaps": len(maps), "expected": len(expected),
                    "matched": [], "missing": [], "extra": [], "invalid": [],
                    "manifestErrors": [], "warnings": [], "ok": False}

    if not directory.is_dir():
        report["warnings"].append(f"image folder {directory} does not exist")
        report["missing"] = [expected[gid] for gid in sorted(expected)]
        return report

    try:
        files = [p for p in directory.iterdir() if p.is_file()]
    except OSError as exc:
        raise fail(f"cannot read image folder {directory}: {exc}")

    on_disk_lower: dict[str, str] = {}
    for p in files:
        key = p.name.lower()
        if key in on_disk_lower:
            report["invalid"].append({"file": p.name, "error": f"case-insensitive duplicate of {on_disk_lower[key]!r}"})
        else:
            on_disk_lower[key] = p.name
    non_png = [p.name for p in files if p.suffix.lower() != ".png" and p.name != "manifest.json"]
    if non_png:
        report["warnings"].append(f"unexpected non-PNG files: {sorted(non_png)}")

    for p in files:
        if p.suffix.lower() == ".png" and p.name not in expected_names:
            report["extra"].append(p.name)
    for gid in sorted(expected):
        want = expected[gid]
        path = directory / want
        if not path.is_file():
            report["missing"].append(want)
            continue
        info = verify_png(path)
        if not info["ok"]:
            report["invalid"].append({"file": want, "error": info["error"]})
            continue
        report["matched"].append(gid)
        try:
            size = path.stat().st_size
        except OSError:
            size = 0
        if size < MIN_FILE_BYTES:
            report["warnings"].append(f"{want}: only {size} bytes")
        if info["width"] < MIN_DIMENSION or info["height"] < MIN_DIMENSION:
            report["warnings"].append(f"{want}: suspiciously small {info['width']}x{info['height']}")

    manifest_errors, manifest_warnings = verify_manifest(directory, set(expected))
    report["manifestErrors"] = manifest_errors
    report["warnings"].extend(manifest_warnings)
    ok = not (report["missing"] or report["extra"] or report["invalid"] or report["manifestErrors"])
    if strict and report["warnings"]:
        ok = False
    report["ok"] = ok
    return report


def print_human(report: dict) -> None:
    print(f"dir     : {report['dir']}")
    print(f"catalog : {report['catalog']}")
    print(f"expected: {report['expected']} maps  |  matched: {len(report['matched'])}")
    if report["missing"]:
        print(f"MISSING ({len(report['missing'])}): {report['missing']}")
    if report["extra"]:
        print(f"EXTRA   ({len(report['extra'])}): {report['extra']}")
    if report["invalid"]:
        print(f"INVALID ({len(report['invalid'])}):")
        for item in report["invalid"]:
            print(f"  {item['file']}: {item['error']}")
    if report["manifestErrors"]:
        print(f"MANIFEST ERRORS ({len(report['manifestErrors'])}):")
        for err in report["manifestErrors"]:
            print(f"  {err}")
    if report["warnings"]:
        print(f"warnings ({len(report['warnings'])}):")
        for warn in report["warnings"]:
            print(f"  {warn}")
    print("RESULT  : " + ("PASS — map images are properly synced" if report["ok"] else "FAIL — do NOT commit the map pictures"))


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="Verify synced map art against catalog.json (offline, stdlib only).")
    ap.add_argument("--dir", type=Path, default=DEFAULT_DIR, help="Image folder (default: <repo>/public/local-assets/maps)")
    ap.add_argument("--catalog", type=Path, default=DEFAULT_CATALOG, help="catalog.json (default: public/data/catalog.json)")
    ap.add_argument("--json", action="store_true", help="Print the full report as JSON")
    ap.add_argument("--strict", action="store_true", help="Treat warnings as failures")
    args = ap.parse_args(argv)
    report = run(args.dir, args.catalog, args.strict)
    if args.json:
        print(json.dumps(report, indent=2, ensure_ascii=False))
    else:
        print_human(report)
    return 0 if report["ok"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
