"""Offline tests for scripts/sync-map-assets.py + scripts/verify-map-assets.py (stdlib only)."""
import json
import math
import struct
import zlib
import sys
from pathlib import Path
import tempfile
import unittest
import importlib.util

def load(name, relpath):
    spec = importlib.util.spec_from_file_location(name, Path(__file__).resolve().parent.parent / relpath)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod

sync_map = load("sync_map_assets", "scripts/sync-map-assets.py")
verify_map = load("verify_map_assets", "scripts/verify-map-assets.py")


def chunk(tag: bytes, data: bytes) -> bytes:
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)


def tiny_png(path: Path, width=24, height=24):
    # width*3 bytes of truecolor row + 1 filter byte, per row
    ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    raw = b"".join(b"\x00" + b"\x7f" * (width * 3) for _ in range(height))
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr)
                     + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))


MAPS = [
    {"id": 4, "gameId": 6, "x1": 0, "y1": 0, "x2": 200, "y2": 200, "fishIds": [1, 2, 3]},
    {"id": 8, "gameId": 12, "x1": 0, "y1": 0, "x2": 100, "y2": 100, "fishIds": [4, 5]},
    {"id": 13, "gameId": 22, "x1": 0, "y1": 0, "x2": 100, "y2": 100, "fishIds": [6]},
    {"id": 22, "gameId": None, "x1": 0, "y1": 0, "x2": 100, "y2": 100, "fishIds": [7, 8]},   # no game mapping
    {"id": 24, "gameId": None, "x1": 0, "y1": 0, "x2": 100, "y2": 100, "fishIds": [9]},
]


def write_catalog(tmp: Path) -> Path:
    p = tmp / "catalog.json"
    p.write_text(json.dumps({"catalogVersion": 1, "source": {"savedAtUtc": "2026-11-07T00:00:00Z"},
                             "maps": MAPS, "fish": []}), encoding="utf-8")
    return p


class MapAssetTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp())
        self.catalog = write_catalog(self.tmp)
        self.src = self.tmp / "bases"
        self.src.mkdir()
        for gid in (6, 12, 22, 100):
            tiny_png(self.src / f"{gid}.png")
        (self.src / "Back0.jpg").write_bytes(b"\xff\xd8\xff\xd9")  # menu art, must be ignored

    def test_load_maps_skips_unmapped(self):
        maps, _ = sync_map.load_maps(self.catalog)
        self.assertEqual([m["id"] for m in maps], [4, 8, 13, 22, 24])
        self.assertEqual([m["gameId"] for m in maps], [6, 12, 22, None, None])

    def test_dry_run_writes_nothing(self):
        out = self.tmp / "out"
        rc = sync_map.main(["--source", str(self.src), "--catalog", str(self.catalog), "--out", str(out), "--dry-run"])
        self.assertEqual(rc, 0)
        self.assertFalse(out.exists() and any(out.iterdir()))

    def test_sync_then_verify_happy_path(self):
        out = self.tmp / "out"
        rc = sync_map.main(["--source", str(self.src), "--catalog", str(self.catalog), "--out", str(out)])
        self.assertEqual(rc, 0)
        self.assertTrue((out / "6.png").is_file())
        self.assertTrue((out / "12.png").is_file())
        self.assertTrue((out / "22.png").is_file())
        self.assertFalse((out / "Back0.jpg").exists())      # menu art excluded
        self.assertFalse((out / "100.png").exists())        # not used by our test catalog
        report = verify_map.run(out, self.catalog)
        self.assertTrue(report["ok"], report)
        self.assertEqual(sorted(report["matched"]), [6, 12, 22])
        self.assertEqual(verify_map.main(["--dir", str(out), "--catalog", str(self.catalog)]), 0)

    def test_verify_fails_on_missing_and_extra(self):
        out = self.tmp / "out"
        sync_map.main(["--source", str(self.src), "--catalog", str(self.catalog), "--out", str(out)])
        (out / "12.png").unlink()
        extra = out / "999.png"
        tiny_png(extra)
        report = verify_map.run(out, self.catalog)
        self.assertFalse(report["ok"])
        self.assertIn("12.png", report["missing"])
        self.assertIn("999.png", report["extra"])

    def test_verify_fails_on_corrupt_png(self):
        out = self.tmp / "out"
        sync_map.main(["--source", str(self.src), "--catalog", str(self.catalog), "--out", str(out)])
        target = out / "6.png"
        data = bytearray(target.read_bytes())
        data[30] ^= 0x01
        target.write_bytes(bytes(data))
        report = verify_map.run(out, self.catalog)
        self.assertFalse(report["ok"])
        self.assertTrue(report["invalid"])

    def test_manifest_cross_check(self):
        out = self.tmp / "out"
        sync_map.main(["--source", str(self.src), "--catalog", str(self.catalog), "--out", str(out)])
        good = out / "manifest.json"
        data = json.loads(good.read_text())
        self.assertEqual({m["gameId"] for m in data["maps"]}, {6, 12, 22})
        data["maps"].append({"id": 999, "gameId": 999, "file": "999.png"})
        good.write_text(json.dumps(data))
        report = verify_map.run(out, self.catalog)
        self.assertFalse(report["ok"])
        self.assertTrue(report["manifestErrors"])


if __name__ == "__main__":
    unittest.main()
