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
    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    sig = b"\x89PNG\r\n\x1a\n"
    ihdr = chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0))
    idat = chunk(b"IDAT", zlib.compress(b"\x00\x00\x00\x00"))
    iend = chunk(b"IEND", b"")
    path.write_bytes(sig + ihdr + idat + iend)


FISH = [
    {"id": 1, "name": "White-Eye Bream", "latinName": "Ballerus sapa"},
    {"id": 2, "name": "Huso", "latinName": "Huso huso"},
    {"id": 5, "name": "Black Bass", "latinName": "Micropterus salmoides"},
    {"id": 9, "name": "Vobla", "latinName": "Rutilus caspicus"},
]
# texture/gameId space is offset from catalog/siteId space (verified against the real catalog):
MAPPINGS = [
    {"namespace": "fish", "gameId": "1", "gameName": "Whitebait", "siteId": None, "status": "auto"},
    {"namespace": "fish", "gameId": "5", "gameName": "White-Eye Bream", "siteId": 1, "status": "auto"},
    {"namespace": "fish", "gameId": "6", "gameName": "Huso", "siteId": 2, "status": "auto"},
    {"namespace": "fish", "gameId": "9", "gameName": "Black Bass", "siteId": 5, "status": "auto"},
    {"namespace": "fish", "gameId": "14", "gameName": "Vobla", "siteId": 9, "status": "auto"},
]


def make_catalog(tmp: Path, fish=None, mappings=None, wrapper=True):
    fish = FISH if fish is None else fish
    mappings = MAPPINGS if mappings is None else mappings
    doc = {"schemaVersion": 1, "locale": "en",
           "maps": [{"id": 4, "fishIds": [f["id"] for f in fish]}],
           "fish": fish, "mappings": mappings}
    data = ({"accountId": 1, "origin": "https://api.fisher-hub.eu",
             "savedAtUtc": "2026-11-07T00:00:00+00:00", "document": doc} if wrapper
            else doc)
    p = tmp / "catalog.json"
    p.write_text(json.dumps(data), encoding="utf-8")
    return p


class SyncTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp())

    def make_fish_dir(self, names):
        d = self.tmp / "textures"
        d.mkdir(exist_ok=True)
        for n in names:
            tiny_png(d / n)
        return d

    def test_load_catalog_wrapped_and_bare(self):
        for wrapper in (True, False):
            p = make_catalog(self.tmp, wrapper=wrapper)
            got, meta, mappings = sync.load_catalog(p)
            self.assertEqual([f["id"] for f in got], [1, 2, 5, 9])  # sorted
            self.assertEqual(len(mappings), 5)
            self.assertEqual(mappings[0]["gameId"], 1)
            self.assertEqual(meta["catalogFishCount"], 4)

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

    def test_plan_joins_texture_gameId_to_siteId(self):
        cat = make_catalog(self.tmp)
        fish_dir = self.make_fish_dir(["5.png", "6.png", "9.png", "14.png", "1.png", "12.png"])
        parsed, _, mappings = sync.load_catalog(cat)
        textures = sync.scan_fish_dir(fish_dir)
        plan = sync.build_plan(parsed, mappings, textures, include_variants=False)
        # 1.png (Whitebait, siteId None) and 12.png (unmapped) are not copied
        self.assertEqual([(f["siteId"], f["gameId"]) for f in plan["fish"]],
                         [(1, 5), (2, 6), (5, 9), (9, 14)])
        dest = {f["siteId"]: f["dest"] for f in plan["fish"]}
        self.assertEqual(dest[1], "001-ballerus-sapa.png")   # texture 5.png, NOT 1.png
        self.assertEqual(dest[9], "009-rutilus-caspicus.png")  # texture 14.png
        self.assertEqual(plan["missing"], [])
        self.assertEqual(plan["noFisherHubEntry"], [1])
        self.assertEqual(sorted(plan["extraPngs"]), [12])

    def test_plan_reports_missing_texture(self):
        cat = make_catalog(self.tmp)
        fish_dir = self.make_fish_dir(["5.png"])  # only white-eye bream texture present
        parsed, _, mappings = sync.load_catalog(cat)
        textures = sync.scan_fish_dir(fish_dir)
        plan = sync.build_plan(parsed, mappings, textures, include_variants=False)
        self.assertEqual([f["id"] for f in plan["fish"]], [1])
        self.assertEqual([m["id"] for m in plan["missing"]], [2, 5, 9])
        self.assertEqual(plan["missing"][0]["gameId"], 6)

    def test_variants_use_siteId_destination(self):
        cat = make_catalog(self.tmp)
        fish_dir = self.make_fish_dir(["5.png", "5_0.png", "5_1.png"])
        parsed, _, mappings = sync.load_catalog(cat)
        textures = sync.scan_fish_dir(fish_dir)
        plan = sync.build_plan(parsed, mappings, textures, include_variants=True)
        we = next(f for f in plan["fish"] if f["siteId"] == 1)
        self.assertEqual([v["dest"] for v in we["variantCopies"]], ["001-ballerus-sapa-0.png", "001-ballerus-sapa-1.png"])

    def test_dry_run_writes_nothing(self):
        cat = make_catalog(self.tmp)
        fish_dir = self.make_fish_dir(["5.png"])
        out = self.tmp / "out"
        rc = sync.main(["--fish-dir", str(fish_dir), "--catalog", str(cat), "--out", str(out), "--dry-run"])
        self.assertEqual(rc, 0)
        self.assertFalse(out.exists() and any(out.iterdir()))

    def test_copy_end_to_end_and_manifest(self):
        cat = make_catalog(self.tmp)
        fish_dir = self.make_fish_dir(["5.png", "6.png", "9.png", "14.png"])
        out = self.tmp / "out"
        rc = sync.main(["--fish-dir", str(fish_dir), "--catalog", str(cat), "--out", str(out)])
        self.assertEqual(rc, 0)
        self.assertTrue((out / "001-ballerus-sapa.png").is_file())
        self.assertTrue((out / "002-huso-huso.png").is_file())
        manifest = json.loads((out / "manifest.json").read_text(encoding="utf-8"))
        we = next(f for f in manifest["fish"] if f["id"] == 1)
        self.assertEqual(we["gameId"], 5)   # provenance kept
        self.assertEqual(manifest["missing"], [])
        rc = sync.main(["--fish-dir", str(fish_dir), "--catalog", str(cat), "--out", str(out)])
        self.assertEqual(rc, 0)


if __name__ == "__main__":
    unittest.main()
