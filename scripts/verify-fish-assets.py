#!/usr/bin/env python3
"""
Verify fish art synced by scripts/sync-fish-assets.py against public/data/catalog.json.

Images keep the game's own <gameId>.png names; public/data/catalog.json
maps every siteId -> gameId, which is what the app uses at runtime. This
verifier is the "proof it's properly synced" gate the owner asked for before
the fish pictures are committed. It runs fully offline (stdlib only) and checks:

  1. COVERAGE  — every fish in catalog.json has exactly one image at
                 <dir>/<gameId>.png.
  2. NO EXTRAS — every .png in <dir> is one of the expected files (no orphans,
                 no duplicates after case-insensitive comparison); optional
                 <gameId>_<n>.png variants of a mapped fish are tolerated.
  3. VALID PNG — signature, sequential chunk walk, CRC-32 of every chunk,
                 one IHDR first, IEND last, no trailing garbage, sane IHDR
                 fields, and IDAT zlib data that decompresses to exactly the
                 byte count implied by width/height/bit-depth/color-type
                 (Adam7 interlacing supported).
  4. MANIFEST  — if manifest.json is present (written by sync-fish-assets.py),
                 every listed file must exist, be named exactly <gameId>.png,
                 and reference a siteId/gameId present in the catalog.
  5. WARNINGS  — suspiciously small files/dimensions, "Unknown" latin names,
                 missing manifest. With --strict, warnings fail the run.

Usage:
  python scripts/verify-fish-assets.py                # defaults
  python scripts/verify-fish-assets.py --dir "..."    # custom image folder
  python scripts/verify-fish-assets.py --json         # machine-readable report
  python scripts/verify-fish-assets.py --strict       # warnings become errors

Exit codes: 0 = verified, 1 = verification failed, 2 = usage/catalog error.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import struct
import sys
import zlib
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_DIR = REPO_ROOT / "public" / "local-assets" / "fish"
DEFAULT_CATALOG = REPO_ROOT / "public" / "data" / "catalog.json"
MAX_FILE_BYTES = 64 * 1024 * 1024
MAX_DECOMPRESSED_BYTES = 512 * 1024 * 1024
MIN_FILE_BYTES = 512          # real textures are larger; smaller is suspicious
MIN_DIMENSION = 16            # pixels; smaller is suspicious

PNG_SIG = b"\x89PNG\r\n\x1a\n"
COLOR_CHANNELS = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}   # grayscale, truecolor, palette, gray+alpha, rgba
VALID_BIT_DEPTHS = {0: {1, 2, 4, 8, 16}, 2: {8, 16}, 3: {1, 2, 4, 8}, 4: {8, 16}, 6: {8, 16}}
VARIANT_RE = re.compile(r"^(-?\d+)_(\d+)\.png$", re.IGNORECASE)


def fail(msg: str) -> "SystemExit":
    return SystemExit(f"error: {msg}")


def load_catalog_fish(path: Path) -> list[dict]:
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
    if not isinstance(data, dict) or not isinstance(data.get("fish"), list):
        raise fail(f"catalog {path}: top-level object with a 'fish' list is required")
    fish = data["fish"]
    out: list[dict] = []
    seen_ids: set[int] = set()
    seen_game_ids: set[int] = set()
    for i, entry in enumerate(fish):
        if not isinstance(entry, dict) or not isinstance(entry.get("id"), int) or isinstance(entry.get("id"), bool):
            raise fail(f"catalog {path}: fish[{i}] has a missing/invalid 'id'")
        fid = entry["id"]
        if fid in seen_ids:
            raise fail(f"catalog {path}: duplicate fish id {fid}")
        seen_ids.add(fid)
        gid = entry.get("gameId")
        if not isinstance(gid, int) or isinstance(gid, bool):
            raise fail(f"catalog {path}: fish[{i}] (id {fid}) has a missing/invalid 'gameId'")
        if gid in seen_game_ids:
            raise fail(f"catalog {path}: duplicate gameId {gid} (would collide on disk)")
        seen_game_ids.add(gid)
        latin = entry.get("latinName")
        latin = latin.strip() if isinstance(latin, str) and latin.strip() else None
        out.append({"id": fid, "gameId": gid, "latinName": latin})
    if not out:
        raise fail(f"catalog {path}: 'fish' list is empty")
    return sorted(out, key=lambda f: f["id"])


def scanline_bytes(width: int, channels: int, bit_depth: int) -> int:
    return math.ceil(width * channels * bit_depth / 8)


def expected_pixel_bytes(width: int, height: int, bit_depth: int, color_type: int, interlace: int) -> int:
    channels = COLOR_CHANNELS[color_type]
    if interlace == 0:
        return height * (1 + scanline_bytes(width, channels, bit_depth))
    total = 0
    for x0, y0, dx, dy in ((0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)):
        if x0 >= width or y0 >= height:
            continue
        w = math.ceil((width - x0) / dx)
        h = math.ceil((height - y0) / dy)
        total += h * (1 + scanline_bytes(w, channels, bit_depth))
    return total


def verify_png(path: Path) -> dict:
    """Return {'ok': bool, 'error': str|None, 'width': int, 'height': int,
    'bitDepth': int|None, 'colorType': int|None, 'interlaced': bool}. Never raises."""
    try:
        raw = path.read_bytes()
    except OSError as exc:
        return {"ok": False, "error": f"unreadable: {exc}", "width": 0, "height": 0,
                "bitDepth": None, "colorType": None, "interlaced": False}
    result = {"ok": False, "error": None, "width": 0, "height": 0,
              "bitDepth": None, "colorType": None, "interlaced": False}
    if len(raw) > MAX_FILE_BYTES:
        result["error"] = f"file is {len(raw)} bytes (limit {MAX_FILE_BYTES})"
        return result
    if len(raw) < len(PNG_SIG) + 12 or not raw.startswith(PNG_SIG):
        result["error"] = "not a PNG (bad signature)"
        return result
    pos = len(PNG_SIG)
    idat = bytearray()
    seen_ihdr = seen_iend = False
    width = height = 0
    bit_depth = color_type = interlace = None
    try:
        while pos < len(raw):
            if pos + 8 > len(raw):
                result["error"] = "truncated chunk header"
                return result
            (length,) = struct.unpack_from(">I", raw, pos)
            ctype = raw[pos + 4:pos + 8]
            data_start = pos + 8
            data_end = data_start + length
            crc_end = data_end + 4
            if length > MAX_FILE_BYTES or data_end > len(raw) or crc_end > len(raw):
                result["error"] = f"chunk {ctype!r} overruns file at byte {pos}"
                return result
            data = raw[data_start:data_end]
            (crc_expected,) = struct.unpack_from(">I", raw, data_end)
            crc_actual = zlib.crc32(ctype + data) & 0xFFFFFFFF
            if crc_actual != crc_expected:
                result["error"] = f"CRC mismatch in chunk {ctype.decode('ascii', 'replace')} (file corrupt or truncated)"
                return result
            if not seen_ihdr:
                if ctype != b"IHDR" or length != 13:
                    result["error"] = "first chunk must be a 13-byte IHDR"
                    return result
                width, height, bit_depth, color_type, comp, filt, interlace = struct.unpack(">IIBBBBB", data)
                if width < 1 or height < 1:
                    result["error"] = f"invalid IHDR dimensions {width}x{height}"
                    return result
                if color_type not in COLOR_CHANNELS:
                    result["error"] = f"unsupported color type {color_type}"
                    return result
                if bit_depth not in VALID_BIT_DEPTHS[color_type]:
                    result["error"] = f"bit depth {bit_depth} invalid for color type {color_type}"
                    return result
                if comp != 0 or filt != 0 or interlace not in (0, 1):
                    result["error"] = "unsupported compression/filter/interlace method"
                    return result
                seen_ihdr = True
            elif ctype == b"IHDR":
                result["error"] = "duplicate IHDR"
                return result
            elif ctype == b"IDAT":
                idat += data
                if len(idat) > MAX_DECOMPRESSED_BYTES:
                    result["error"] = "IDAT data exceeds safety limit"
                    return result
            elif ctype == b"IEND":
                if length != 0:
                    result["error"] = "IEND chunk must be empty"
                    return result
                seen_iend = True
                pos = crc_end
                break
            pos = crc_end
    except Exception as exc:  # defensive: report, never crash
        result["error"] = f"parse failure: {exc}"
        return result
    if not seen_ihdr or not seen_iend:
        result["error"] = "missing IHDR or IEND"
        return result
    if pos != len(raw):
        result["error"] = f"{len(raw) - pos} trailing byte(s) after IEND"
        return result
    try:
        decompressed = zlib.decompress(bytes(idat))
    except zlib.error as exc:
        result["error"] = f"IDAT does not decompress: {exc}"
        return result
    expected_bytes = expected_pixel_bytes(width, height, bit_depth, color_type, interlace)
    if len(decompressed) != expected_bytes:
        result["error"] = (f"pixel data is {len(decompressed)} bytes, expected {expected_bytes} "
                           f"for {width}x{height} bit-depth {bit_depth} color-type {color_type} interlace {interlace}")
        return result
    result.update({"ok": True, "width": width, "height": height,
                   "bitDepth": bit_depth, "colorType": color_type, "interlaced": bool(interlace)})
    return result


def verify_manifest(out_dir: Path, catalog_by_game_id: dict[int, int]) -> tuple[list[str], list[str]]:
    """Returns (errors, warnings). Absent manifest = warning, not error.

    catalog_by_game_id: gameId -> siteId."""
    manifest = out_dir / "manifest.json"
    errors: list[str] = []
    warnings: list[str] = []
    if not manifest.is_file():
        return errors, ["manifest.json not found (run sync without deleting it)"]
    try:
        data = json.loads(manifest.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        return [f"manifest.json unreadable: {exc}"], warnings
    fish_list = data.get("fish") if isinstance(data, dict) else None
    if not isinstance(fish_list, list):
        return ["manifest.json: missing 'fish' list"], warnings
    seen: set[int] = set()
    for i, entry in enumerate(fish_list):
        if not isinstance(entry, dict):
            errors.append(f"manifest.json: fish[{i}] is not an object")
            continue
        gid = entry.get("gameId")
        fname = entry.get("file")
        if not isinstance(gid, int) or gid not in catalog_by_game_id:
            errors.append(f"manifest.json: fish[{i}] has unknown/missing gameId {gid!r}")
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
    fish = load_catalog_fish(catalog)
    expected = {f["gameId"]: f"{f['gameId']}.png" for f in fish}
    expected_names = set(expected.values())
    catalog_by_game_id = {f["gameId"]: f["id"] for f in fish}
    latin_by_game_id = {f["gameId"]: f["latinName"] for f in fish}

    report: dict = {"dir": str(directory), "catalog": str(catalog),
                    "catalogFish": len(fish), "expected": len(expected),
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
        if p.suffix.lower() != ".png":
            continue
        m = VARIANT_RE.match(p.name)
        if p.name not in expected_names and not (m and int(m.group(1)) in catalog_by_game_id):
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
        if (latin_by_game_id.get(gid) or "").lower() in ("", "unknown"):
            report["warnings"].append(f"{want}: latinName is missing/'Unknown'")

    manifest_errors, manifest_warnings = verify_manifest(directory, catalog_by_game_id)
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
    print(f"expected: {report['expected']} fish  |  matched: {len(report['matched'])}")
    if report["missing"]:
        print(f"MISSING ({len(report['missing'])}): {report['missing'][:20]}{' ...' if len(report['missing']) > 20 else ''}")
    if report["extra"]:
        print(f"EXTRA   ({len(report['extra'])}): {report['extra'][:20]}{' ...' if len(report['extra']) > 20 else ''}")
    if report["invalid"]:
        print(f"INVALID ({len(report['invalid'])}):")
        for item in report["invalid"][:20]:
            print(f"  {item['file']}: {item['error']}")
        if len(report["invalid"]) > 20:
            print(f"  ... and {len(report['invalid']) - 20} more")
    if report["manifestErrors"]:
        print(f"MANIFEST ERRORS ({len(report['manifestErrors'])}):")
        for err in report["manifestErrors"][:20]:
            print(f"  {err}")
    if report["warnings"]:
        print(f"warnings ({len(report['warnings'])}):")
        for warn in report["warnings"][:20]:
            print(f"  {warn}")
        if len(report["warnings"]) > 20:
            print(f"  ... and {len(report['warnings']) - 20} more")
    print("RESULT  : " + ("PASS — images are properly synced" if report["ok"] else "FAIL — do NOT commit the pictures yet"))


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="Verify synced fish art against catalog.json (offline, stdlib only).")
    ap.add_argument("--dir", type=Path, default=DEFAULT_DIR, help="Image folder (default: <repo>/public/local-assets/fish)")
    ap.add_argument("--catalog", type=Path, default=DEFAULT_CATALOG, help="catalog.json (default: public/data/catalog.json)")
    ap.add_argument("--json", action="store_true", help="Print the full report as JSON instead of human text")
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
