"""Validate the embedded fleet art. Optional isolated Cycles rebuild for pixel comparison."""
import argparse
import hashlib
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "src/FarClaim.Desktop/Assets"
HULLS = "Rig Miner Hauler Escort Frigate Capital Surveyor Dredger Lighter".split()
SHEETS = {faction + part: (384, 9) for faction in ("Freehold", "Meridian", "Cinder", "Vesper")
          for part in ("Engines", "Flanks", "Keel")}
SHEETS.update(Bridge=(384, 9), Hardware=(192, 9), Ports=(640, 5), Outposts=(512, 5), Facilities=(192, 6))
HARDWARE = ROOT / "scripts/fleet-hardware.json"
BLENDER = "Blender 5.2.2 LTS"


def unique(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Duplicate ship or part field")
    return result


def inspect(root):
    parts = json.loads((root / "ShipParts.json").read_text(), object_pairs_hook=unique)
    if set(parts) != set(HULLS):
        raise ValueError(f"Missing or unreferenced hulls: {set(parts) ^ set(HULLS)}")
    for index, name in enumerate(HULLS):
        part = parts[name]
        if type(part["Cell"]) is not int or part["Cell"] != index:
            raise ValueError(f"{name}: expected cell {index}")
        for field, low in (("Tool", 0), ("Gun", -50), ("Aft", -50), ("Span", 0)):
            high = 0 if field == "Aft" else 50
            if type(part[field]) not in (float, int) or not low < part[field] < high:
                raise ValueError(f"{name}: invalid {field} socket")

    names = {p.stem for p in root.glob("*.png")} - {"Display", "Text"}
    if names != SHEETS.keys():
        raise ValueError(f"Missing or unreferenced sheets: {names ^ SHEETS.keys()}")
    hardware = json.loads(HARDWARE.read_text())
    if len(hardware) != SHEETS["Hardware"][1] or len({row["module"] for row in hardware}) != len(hardware):
        raise ValueError("Expected one unique registration per hardware cell")
    hashes = {}
    for name, (size, count) in SHEETS.items():
        with Image.open(root / (name + ".png")) as sheet:
            if sheet.mode != "RGBA" or sheet.size != (3 * size, 3 * size):
                raise ValueError(f"{name}: expected a 3×3 RGBA atlas with {size}px cells")
            hashes[name] = hashlib.sha256(sheet.tobytes()).hexdigest()
            seen = set()
            for i in range(9):
                x, y = i % 3 * size, i // 3 * size
                cell = sheet.crop((x, y, x + size, y + size))
                box = cell.getchannel("A").getbbox()
                if bool(box) != (i < count):
                    raise ValueError(f"{name} cell {i}: unexpected occupancy")
                if not box:
                    continue
                if 0 in box[:2] or size in box[2:]:
                    raise ValueError(f"{name} cell {i}: missing transparent padding")
                if name == "Hardware":
                    digest = hashlib.sha256(cell.tobytes()).hexdigest()
                    if digest in seen or digest != hardware[i]["sha256"]:
                        raise ValueError(f"Hardware cell {i}: check {hardware[i]['module']} identity")
                    seen.add(digest)
    return hashes


def rebake(blender, expected):
    version = subprocess.check_output([blender, "--version"], text=True).splitlines()[0]
    if version != BLENDER:
        raise ValueError(f"Expected {BLENDER}, found {version}")
    with tempfile.TemporaryDirectory() as temp:
        script = Path(temp) / "scripts/render_fleet.py"
        target = Path(temp) / ASSETS.relative_to(ROOT)
        script.parent.mkdir()
        target.mkdir(parents=True)
        shutil.copy(ROOT / "scripts/render_fleet.py", script)
        shutil.copy(ASSETS / "ShipParts.json", target)
        subprocess.run([blender, "-b", "--factory-startup", "-t", "8", "--python-exit-code", "1",
                        "-P", str(script)], check=True)
        actual = inspect(target)
        changed = [name for name in expected if actual[name] != expected[name]]
        if changed:
            raise ValueError(f"Rebuild differs in decoded pixels: {changed}")
        print(f"{version} / Cycles CPU / 8 threads: all decoded pixels match.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rebake", action="store_true")
    parser.add_argument("--blender", default="blender")
    args = parser.parse_args()
    result = inspect(ASSETS)
    print(f"Verified {len(result)} sheets, {sum(n for _, n in SHEETS.values())} occupied cells.")
    if args.rebake:
        rebake(args.blender, result)
