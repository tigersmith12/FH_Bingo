"""Offline tests for scripts/sync-fish-assets.py (stdlib only, no network)."""
import json
import struct
import sys
import tempfile
import unittest
import zlib
from pathlib import Path

import importlib.util
spec = importlib.util.spec_from_file_location(
    "sync_fish", Path(__file__).resolve().parent.parent / "scripts" / "sync-fish-assets.py")
sync = importlib.util.module_from_spec(spec)
spec.loader.exec_module(sync)


def tiny_png(path: Path):
    # Minimal valid 1x1 PNG
    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    sig = b"\x89PNG\r\n\x1a\n"
    ihdr = chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0))
    idat = chunk(b"IDAT", zlib.compress(b"\x00\x00\x00\x00"))
    iend = chunk(b"IEND", b"")
    path.write_bytes(sig + ihdr + idat + iend)


def make_catalog(tmp: Path, fish, wrapper=True):
    doc = {"schemaVersion": 1, "locale": "en", "maps": [{"id": 1, "fishIds": [f["id"] for f in fish]}], "fish": fish}
    data = {"accountId": 1, "origin": "https://api.fisher-hub.eu", "savedAtUtc": "2026-11-07T00:00:00+00:00", "document": doc} if wrapper else doc
    p = tmp / "catalog.json"
    p.write_text(json.dumps(data), encoding="utf-8")
    return p


class SyncTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp())

    def make_fish_dir(self, names):
        d = self.tmp / "textures"
        d.mkdir()
        for n in names:
            tiny_png(d / n)
        return d

    def test_load_catalog_wrapped_and_bare(self):
        fish = [{"id": 2, "name": "Zulu", "latinName": None}, {"id": 1, "name": "Alpha", "latinName": "Alpha testae"}]
        for wrapper in (True, False):
            p = make_catalog(self.tmp, fish, wrapper=wrapper)
            got, meta = sync.load_catalog(p)
            self.assertEqual([f["id"] for f in got], [1, 2])  # sorted
            self.assertEqual(meta["catalogFishCount"], 2)

    def test_load_catalog_rejects_bad_shapes(self):
        p = self.tmp / "bad.json"
        p.write_text("{ not json", encoding="utf-8")
        with self.assertRaises(SystemExit):
            sync.load_catalog(p)
        p.write_text('{"document": {"fish": []}}', encoding="utf-8")
        with self.assertRaises(SystemExit):
            sync.load_catalog(p)
        p.write_text('{"fish": [{"id": 1, "name": "A"}, {"id": 1, "name": "B"}]}', encoding="utf-8")
        with self.assertRaises(SystemExit):
            sync.load_catalog(p)

    def test_slugify(self):
        self.assertEqual(sync.slugify("Ballerus sapa"), "ballerus-sapa")
        self.assertEqual(sync.slugify("  Some   Weird--Fish!! "), "some-weird-fish")
        self.assertEqual(sync.slugify(""), "")

    def test_scan_and_plan_match_missing_extra(self):
        fish = [{"id": 1, "name": "Alpha", "latinName": "Alpha testae"},
                {"id": 2, "name": "Beta", "latinName": None},
                {"id": 3, "name": "Gamma", "latinName": "Gamma ignota"}]
        cat = make_catalog(self.tmp, fish)
        fish_dir = self.make_fish_dir(["1.png", "2.png", "2_0.png", "3.png.bak", "999.png"])
        parsed, _ = sync.load_catalog(cat)
        textures = sync.scan_fish_dir(fish_dir)
        plan = sync.build_plan(parsed, textures, include_variants=False)
        self.assertEqual([f["id"] for f in plan["fish"]], [1, 2])
        self.assertEqual(plan["missing"], [3])
        self.assertEqual(plan["extraPngs"], [999])
        dest = {f["id"]: f["dest"] for f in plan["fish"]}
        self.assertEqual(dest[1], "001-alpha-testae.png")
        self.assertEqual(dest[2], "002-beta.png")  # name fallback slug
        plan_v = sync.build_plan(parsed, textures, include_variants=True)
        self.assertEqual(plan_v["fish"][1]["variantCopies"][0]["dest"], "002-beta-0.png")

    def test_dry_run_writes_nothing(self):
        fish = [{"id": 1, "name": "Alpha", "latinName": "Alpha testae"}]
        cat = make_catalog(self.tmp, fish)
        fish_dir = self.make_fish_dir(["1.png"])
        out = self.tmp / "out"
        rc = sync.main(["--fish-dir", str(fish_dir), "--catalog", str(cat), "--out", str(out), "--dry-run"])
        self.assertEqual(rc, 0)
        self.assertFalse(out.exists() or any(out.iterdir() if out.exists() else []))

    def test_copy_end_to_end_and_manifest(self):
        fish = [{"id": 1, "name": "Alpha", "latinName": "Alpha testae"},
                {"id": 2, "name": "Beta", "latinName": "Beta ignota"}]
        cat = make_catalog(self.tmp, fish)
        fish_dir = self.make_fish_dir(["1.png", "2.png"])
        out = self.tmp / "out"
        rc = sync.main(["--fish-dir", str(fish_dir), "--catalog", str(cat), "--out", str(out)])
        self.assertEqual(rc, 0)
        self.assertTrue((out / "001-alpha-testae.png").is_file())
        self.assertTrue((out / "002-beta-ignota.png").is_file())
        manifest = json.loads((out / "manifest.json").read_text(encoding="utf-8"))
        self.assertEqual([f["id"] for f in manifest["fish"]], [1, 2])
        self.assertEqual(manifest["missing"], [])
        # second run: everything skipped, exit 0
        rc = sync.main(["--fish-dir", str(fish_dir), "--catalog", str(cat), "--out", str(out)])
        self.assertEqual(rc, 0)


if __name__ == "__main__":
    unittest.main()
