"""Offline regression checks for artwork review and research handoff."""
import json
import shutil
import tempfile
import unittest
from pathlib import Path

from PIL import Image

import art_review
import check_fleet_assets as fleet
import research_wave as wave


class ReviewTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)

    def test_atlas_rejects_clipping_and_swapped_hardware(self):
        assets = self.folder / "Assets"
        shutil.copytree(fleet.ASSETS, assets)
        path = assets / "Hardware.png"
        with Image.open(path) as image:
            image.putpixel((0, 50), (255,) * 4)
            image.save(path)
        with self.assertRaisesRegex(ValueError, "padding"):
            fleet.inspect(assets)
        with Image.open(fleet.ASSETS / path.name) as image:
            image.paste(image.crop((192, 0, 384, 192)), (0, 0))
            image.save(path)
        with self.assertRaisesRegex(ValueError, "Coilgun"):
            fleet.inspect(assets)

    def test_missing_and_duplicate_registrations(self):
        manifest = self.folder / "ShipParts.json"
        parts = json.loads((fleet.ASSETS / manifest.name).read_text())
        parts["Miner"]["Cell"] = parts["Rig"]["Cell"]
        manifest.write_text(json.dumps(parts))
        with self.assertRaisesRegex(ValueError, "Miner"):
            fleet.inspect(self.folder)
        del parts["Miner"]
        manifest.write_text(json.dumps(parts))
        with self.assertRaisesRegex(ValueError, "Missing"):
            fleet.inspect(self.folder)

    def test_inventory_is_private_and_read_only(self):
        source = self.folder / "input"
        source.mkdir()
        path = source / "demo.spz"
        Image.new("RGBA", (8, 10), "red").save(path, "PNG")
        original = path.read_bytes()
        art_review.inventory(source, self.folder / "out")
        self.assertEqual(original, path.read_bytes())
        self.assertIn("demo.spz,8,10", (self.folder / "out/inventory.csv").read_text())
        (self.folder / ".git").mkdir()
        with self.assertRaises(ValueError):
            art_review.inventory(source, self.folder / "tracked")

    def test_comparison_requires_matching_captures(self):
        a, b = self.folder / "a", self.folder / "b"
        a.mkdir()
        b.mkdir()
        target = self.folder / "diff.png"
        Image.new("RGB", (64, 40), "red").save(a / "fleet.png")
        with self.assertRaises(ValueError):
            art_review.compare(a, b, target)
        Image.new("RGB", (64, 40), "blue").save(b / "fleet.png")
        art_review.compare(a, b, target)
        with Image.open(target) as image:
            self.assertEqual(image.getpixel((10, 100)), (255, 0, 0))
            self.assertEqual(image.getpixel((730, 100)), (0, 0, 255))

    def test_preflight_blocks_unavailable_service_or_wrong_target(self):
        target = dict(provider="provider", model="model", reasoning="high")
        excerpt = "example.org for documentation purposes"
        receipt = dict(target=target, keenable=excerpt, tinyfish=excerpt,
                       jev=dict(claim=wave.PROBE, verdict="verified", action="auto"))
        wave.preflight(receipt, target)
        for change in (dict(keenable="HTTP 403"), dict(tinyfish=""), dict(jev={"error": 402}),
                       dict(target=dict(target, reasoning="low"))):
            with self.assertRaises(ValueError):
                wave.preflight({**receipt, **change}, target)

    def test_retry_only_pending_and_catch_stale_source(self):
        claim = "The checks guide covers recording."
        item = dict(source="docs/checks.md:1-1", excerpt="Record and replay", claim=claim, inference="")
        report = self.folder / "scout-game.json"
        report.write_text(json.dumps([item, item]))
        self.assertEqual(wave.reconcile(self.folder), 2)
        pending = self.folder / "pending.json"
        key, = json.loads(pending.read_text())
        answer = dict(tool="jev_verify", results=[dict(claim=claim, verdict="verified", action="auto")])
        (self.folder / f"result-{key}.json").write_text(json.dumps(answer))
        self.assertEqual(wave.reconcile(self.folder), 0)
        report.write_text(json.dumps([item, dict(item, source="docs/checks.md:2-2")]))
        self.assertEqual(wave.reconcile(self.folder), 1)
        self.assertEqual(json.loads(pending.read_text()), {})
        self.assertIn('"status": "stale"', (self.folder / "ledger.json").read_text())
