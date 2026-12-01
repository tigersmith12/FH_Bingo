"""Offline tests for scripts/verify-fish-assets.py (stdlib only, no network)."""
import json
import math
import struct
import zlib
import sys
from pathlib import Path
import tempfile
import unittest
import importlib.util

spec = importlib.util.spec_from_file_location(
    "verify_fish", Path(__file__).resolve().parent.parent / "scripts" / "verify-fish-assets.py")
verify = importlib.util.module_from_spec(spec)
spec.loader.exec_module(verify)

sync_spec = importlib.util.spec_from_file_location(
    "sync_fish", Path(__file__).resolve().parent.parent / "scripts" / "sync-fish-assets.py")
sync = importlib.util.module_from_spec(sync_spec)
sync_spec.loader.exec_module(sync)


def chunk(tag: bytes, data: bytes) -> bytes:
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)


def make_png(width: int, height: int, bit_depth: int = 8, color_type: int = 2, interlace: int = 0) -> bytes:
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[color_type]

    def row_len(w):
        return math.ceil(w * channels * bit_depth / 8)

    def pass_rows():
        if interlace == 0:
            for _ in range(height):
                yield width
            return
        for x0, y0, dx, dy in ((0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)):
            if x0 >= width or y0 >= height:
                continue
            w = math.ceil((width - x0) / dx)
            h = math.ceil((height - y0) / dy)
            for _ in range(h):
                yield w

    raw = bytearray()
    for w in pass_rows():
        raw.append(0)  # filter type 0
        raw += b"\x7f" * row_len(w)

    ihdr = struct.pack(">IIBBBBB", width, height, bit_depth, color_type, 0, 0, interlace)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw))) + chunk(b"IEND", b"")


def write_catalog(tmp: Path, fish) -> Path:
    p = tmp / "catalog.json"
    p.write_text(json.dumps({"catalogVersion": 1, "fish": fish, "maps": []}), encoding="utf-8")
    return p


FISH = [
    {"id": 1, "gameId": 5, "latinName": "Ballerus sapa"},
    {"id": 2, "gameId": 6, "latinName": "Huso huso"},
    {"id": 5, "gameId": 9, "latinName": "Micropterus salmoides"},
    {"id": 9, "gameId": 14, "latinName": "Rutilus caspicus"},
]


def expected_file(fish_id: int, latin: str) -> str:
    return f"{fish_id:03d}-{latin.lower().replace(' ', '-')}.png"


class VerifyTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp())
        self.catalog = write_catalog(self.tmp, FISH)
        self.imgdir = self.tmp / "imgs"
        self.imgdir.mkdir()
        for f in FISH:
            (self.imgdir / expected_file(f["id"], f["latinName"])).write_bytes(make_png(32, 32))

    def run_verify(self, imgdir=None, strict=False):
        return verify.run(Path(imgdir) if imgdir else self.imgdir, self.catalog, strict)

    def test_happy_path_passes(self):
        report = self.run_verify()
        self.assertTrue(report["ok"], report)
        self.assertEqual(len(report["matched"]), len(FISH))
        self.assertEqual(report["missing"], [])
        self.assertEqual(report["extra"], [])
        self.assertEqual(report["invalid"], [])
        self.assertEqual(verify.main(["--dir", str(self.imgdir), "--catalog", str(self.catalog)]), 0)

    def test_missing_file_fails(self):
        (self.imgdir / expected_file(2, "Huso huso")).unlink()
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertEqual(report["missing"], ["002-huso-huso.png"])
        self.assertEqual(verify.main(["--dir", str(self.imgdir), "--catalog", str(self.catalog)]), 1)

    def test_extra_and_misnamed_file_fails(self):
        (self.imgdir / "999-whatever.png").write_bytes(make_png(8, 8))
        (self.imgdir / "005-wrong-slug.png").write_bytes(make_png(8, 8))
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertIn("999-whatever.png", report["extra"])
        self.assertIn("005-wrong-slug.png", report["extra"])
        self.assertEqual(report["missing"], [])  # the correctly named file still exists

    def test_missing_folder_fails(self):
        report = self.run_verify(imgdir=self.tmp / "nope")
        self.assertFalse(report["ok"])
        self.assertEqual(len(report["missing"]), len(FISH))

    def test_corrupt_crc_fails(self):
        target = self.imgdir / expected_file(1, "Ballerus sapa")
        data = bytearray(target.read_bytes())
        data[40] ^= 0x01  # flip a bit inside the IHDR/IDAT area
        target.write_bytes(bytes(data))
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertTrue(report["invalid"], "expected an invalid entry")
        self.assertNotIn(1, report["matched"])

    def test_bad_signature_fails(self):
        target = self.imgdir / expected_file(1, "Ballerus sapa")
        target.write_bytes(b"not a png at all" + target.read_bytes()[16:])
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertTrue(report["invalid"])

    def test_truncated_png_fails(self):
        target = self.imgdir / expected_file(5, "Micropterus salmoides")
        target.write_bytes(target.read_bytes()[:-20])
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertTrue(report["invalid"])

    def test_pixel_length_mismatch_fails(self):
        target = self.imgdir / expected_file(9, "Rutilus caspicus")
        raw = bytearray()
        ihdr = struct.pack(">IIBBBBB", 16, 16, 8, 2, 0, 0, 0)
        target.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr)
                           + chunk(b"IDAT", zlib.compress(b"\x00short")) + chunk(b"IEND", b""))
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertIn("pixel data", report["invalid"][0]["error"])

    def test_interlaced_png_accepted(self):
        for f in FISH:
            (self.imgdir / expected_file(f["id"], f["latinName"])).write_bytes(
                make_png(24, 18, bit_depth=8, color_type=6, interlace=1))
        report = self.run_verify()
        self.assertTrue(report["ok"], report)

    def test_bit1_grayscale_accepted(self):
        for f in FISH:
            (self.imgdir / expected_file(f["id"], f["latinName"])).write_bytes(
                make_png(40, 40, bit_depth=1, color_type=0, interlace=0))
        report = self.run_verify()
        self.assertTrue(report["ok"], report)

    def test_case_insensitive_duplicate_flagged(self):
        (self.imgdir / expected_file(1, "Ballerus sapa").upper()).write_bytes(make_png(8, 8))
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertTrue(any("duplicate" in i["error"].lower() for i in report["invalid"]))

    def test_manifest_cross_check(self):
        # good manifest passes
        good = {"fish": [{"id": f["id"], "gameId": f["gameId"], "name": "x", "latinName": f["latinName"],
                          "file": expected_file(f["id"], f["latinName"])} for f in FISH]}
        (self.imgdir / "manifest.json").write_text(json.dumps(good), encoding="utf-8")
        self.assertTrue(self.run_verify()["ok"])
        # id not in catalog fails
        bad = {"fish": [{"id": 4242, "file": "4242-nope.png"}]}
        (self.imgdir / "manifest.json").write_text(json.dumps(bad), encoding="utf-8")
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertTrue(report["manifestErrors"])
        # manifest lists a file whose name is not the expected one
        misnamed = {"fish": [{"id": 1, "file": "001-not-the-slug.png"}]}
        (self.imgdir / "manifest.json").write_text(json.dumps(misnamed), encoding="utf-8")
        report = self.run_verify()
        self.assertFalse(report["ok"])
        self.assertTrue(any("expected" in e for e in report["manifestErrors"]))

    def test_missing_manifest_is_warning_only(self):
        self.assertFalse((self.imgdir / "manifest.json").exists())
        report = self.run_verify()
        self.assertTrue(report["ok"])
        self.assertTrue(any("manifest.json" in w for w in report["warnings"]))

    def test_strict_turns_warnings_into_failure(self):
        self.assertTrue(self.run_verify(strict=True)["ok"] is False)  # missing manifest warning

    def test_slugify_parity_with_sync(self):
        cases = [f["latinName"] for f in FISH] + [
            "  Some   Weird--Fish!! ", "", "a" * 200, "Cyprinus carpio (Linnaeus, 1758)",
            "Esox_lucius", "Tinca / Gobio", "Unknown", "Łosoś atlantycki", "Загадка",
        ]
        for case in cases:
            self.assertEqual(verify.slugify(case), sync.slugify(case))

    def test_json_cli_output(self):
        import io, contextlib
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            code = verify.main(["--dir", str(self.imgdir), "--catalog", str(self.catalog), "--json"])
        report = json.loads(buf.getvalue())
        self.assertEqual(code, 0)
        self.assertTrue(report["ok"])
        self.assertEqual(report["catalogFish"], len(FISH))


if __name__ == "__main__":
    unittest.main()
