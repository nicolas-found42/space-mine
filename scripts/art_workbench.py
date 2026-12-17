#!/usr/bin/env python3
"""Render original legacy plates to a separate folder or verify their provenance."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import zlib

ROOT = Path(__file__).resolve().parents[1]
SHIPYARD = ROOT / "scripts/render_shipyard.py"
WAKE = ROOT / "scripts/render_wake.py"
PLATES = {
    "Exchange": (1024, 1024, 6),
    "Hangar": (1920, 990, 6),
    "Mining": (1920, 960, 6),
    "Wake": (2304, 1152, 2),
}


def inspect_png(path, expected):
    """Check PNG structure, chunk checksums, scanlines and the expected dimensions."""
    payload = path.read_bytes()
    if payload[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"{path.name}: missing PNG signature")
    offset = 8
    expected_width, expected_height, expected_model = expected
    data = bytearray()
    seen_header = False
    while offset + 12 <= len(payload):
        length, kind = struct.unpack_from(">I4s", payload, offset)
        end = offset + 12 + length
        if end > len(payload):
            raise ValueError(f"{path.name}: truncated {kind.decode('ascii', errors='replace')} chunk")
        contents = payload[offset + 8:end - 4]
        checksum, = struct.unpack_from(">I", payload, end - 4)
        if zlib.crc32(kind + contents) != checksum:
            raise ValueError(f"{path.name}: invalid PNG chunk checksum at byte {offset}")
        if kind == b"IHDR":
            width, height, depth, model, comp, filt, interlace = struct.unpack(">2I5B", contents)
            if (seen_header or offset != 8 or (width, height, model) != expected
                    or (depth, comp, filt, interlace) != (8, 0, 0, 0)):
                raise ValueError(f"{path.name}: expected {expected_width}×{expected_height} "
                                 f"{'RGBA' if expected_model == 6 else 'RGB'} PNG, got {width}×{height} model {model}")
            seen_header = True
        elif kind == b"IDAT":
            data.extend(contents)
        elif kind == b"IEND" and seen_header and end == len(payload):
            pixels = zlib.decompress(data)
            stride = 1 + width * (4 if model == 6 else 3)
            if len(pixels) != stride * height or any(pixels[row] > 4 for row in range(0, len(pixels), stride)):
                raise ValueError(f"{path.name}: incomplete or invalid decoded scanlines")
            return {
                "width": width, "height": height, "bytes": len(payload),
                "sha256": hashlib.sha256(payload).hexdigest(),
            }
        offset = end
    raise ValueError(f"{path.name}: missing valid PNG end marker")


def verify_reference_library(manifest):
    from PIL import Image

    root = manifest.resolve().parent
    filenames, hashes = set(), set()
    with manifest.open(encoding="utf-8-sig", newline="") as source:
        rows = csv.DictReader(source)
        if not {"file", "sha256", "width", "height"} <= set(rows.fieldnames or ()):
            raise ValueError("reference manifest is missing image paths, hashes or dimensions")
        for row in rows:
            path = (root / row["file"]).resolve()
            relative = path.relative_to(root)
            if relative in filenames:
                raise ValueError(f"{relative}: duplicate library path")
            with path.open("rb") as image_file:
                digest = hashlib.file_digest(image_file, "sha256").hexdigest()
            if digest != row["sha256"]:
                raise ValueError(f"{relative}: reference checksum differs from the manifest")
            if digest in hashes:
                raise ValueError(f"{relative}: duplicate reference image")
            with Image.open(path) as image:
                if image.size != (int(row["width"]), int(row["height"])):
                    raise ValueError(f"{relative}: reference dimensions differ from the manifest")
                image.load()
            filenames.add(relative)
            hashes.add(digest)
    if not filenames:
        raise ValueError("reference manifest contains no image rows")
    print(f"Verified {len(filenames):,} reference images with distinct checksums and matching dimensions.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    target = parser.add_mutually_exclusive_group(required=True)
    target.add_argument("--output", type=Path, help="Folder for plates and render manifest.")
    target.add_argument("--reference-manifest", type=Path, help="Check a local comparison-library CSV and its images.")
    parser.add_argument("--preview", action="store_true", help="Render or verify the quick preview scale.")
    parser.add_argument("--verify", action="store_true", help="Check existing plates without launching Blender.")
    parser.add_argument("--blender", default="blender", help="Blender executable to use when rendering.")
    parser.add_argument("--threads", type=int, default=12, help="Cycles CPU threads when rendering.")
    args = parser.parse_args()
    if args.reference_manifest is not None:
        try:
            verify_reference_library(args.reference_manifest)
        except (ImportError, OSError, ValueError, csv.Error) as error:
            parser.exit(1, f"Asset workbench: {error}\n")
        return
    root = args.output.resolve()
    manifest_path = root / "far-claim-art.json"
    assets = {}
    mode = "preview" if args.preview else "full"
    try:
        if not args.verify:
            root.mkdir(parents=True, exist_ok=True)
            blender_version = subprocess.check_output([args.blender, "--version"], text=True).splitlines()[0]
            flags = ["--output", str(root)] + (["--preview"] if args.preview else [])
            blender = [args.blender, "-b", "--factory-startup", "-t", str(args.threads), "--python-exit-code", "1", "-P"]
            for name in PLATES:
                script, parameters = (WAKE, []) if name == "Wake" else (SHIPYARD, [name])
                subprocess.run([*blender, str(script), "--", *parameters, *flags], cwd=ROOT, check=True)

        for name, (width, height, model) in PLATES.items():
            if args.preview:
                width, height = (960, 480) if name == "Wake" else (width // 2, height // 2)
            path = root / f"{name}.png"
            assets[path.name] = inspect_png(path, (width, height, model))

        sources = {str(path.relative_to(ROOT)): hashlib.sha256(path.read_bytes()).hexdigest()
                   for path in (SHIPYARD, WAKE)}
        if args.verify and manifest_path.is_file():
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            if manifest.get("assets") != assets or manifest.get("mode") != mode:
                raise ValueError("the PNGs do not match the saved render manifest")
            if manifest.get("sources") != sources:
                raise ValueError("the scene scripts have changed since this manifest was recorded")
        elif not args.verify:
            manifest = {"mode": mode, "renderer": blender_version, "threads": args.threads,
                        "sources": sources, "assets": assets}
            manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
        for name, asset in assets.items():
            print(f"{name}: {asset['width']}×{asset['height']}  {asset['sha256']}")
    except (OSError, ValueError, subprocess.SubprocessError, struct.error, zlib.error) as error:
        parser.exit(1, f"Asset workbench: {error}\n")


if __name__ == "__main__":
    main()
