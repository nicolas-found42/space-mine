"""Inventory private reference art or compare review captures side by side."""
import argparse
import csv
import math
from pathlib import Path

from PIL import Image, ImageDraw, UnidentifiedImageError


def compare(before, after, output):
    def scenes(folder):
        return {p.name for p in folder.glob("*.png") if not p.name.endswith("-sheet.png")}

    names = scenes(before)
    if not names or names != scenes(after):
        raise ValueError("Use two matching, nonempty capture groups in separate clean directories")
    for index, name in enumerate(sorted(names)):
        with Image.open(before / name) as old, Image.open(after / name) as new:
            if old.size != new.size:
                raise ValueError(f"{name}: mismatched viewports")
            if index == 0:
                viewport = old.size
                height = round(720 * old.height / old.width)
                sheet = Image.new("RGB", (1440, (height + 30) * len(names)), "#09101b")
            if old.size != viewport:
                raise ValueError("Mixed viewport sizes")
            y = index * (height + 30)
            for x, label, image in [(0, "BEFORE", old), (720, "AFTER", new)]:
                ImageDraw.Draw(sheet).text((x + 12, y + 7), f"{label}    {name}", fill="white", font_size=15)
                sheet.paste(image.resize((720, height), Image.Resampling.LANCZOS), (x, y + 30))
    with output.open("xb") as target:
        sheet.save(target, "PNG")


def inventory(source, output):
    source, output = source.resolve(), output.resolve()
    if not source.is_dir() or output.is_relative_to(source):
        raise ValueError("Use a separate output directory outside the source")
    if any((folder / ".git").exists() for folder in (output, *output.parents)):
        raise ValueError("Keep private reference sheets outside Git checkouts")
    output.mkdir(mode=0o700, parents=True, exist_ok=False)
    count = skipped = 0
    with (output / "inventory.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["id", "file", "width", "height", "alpha_bounds", "coverage", "palette"])
        for path in sorted(source.rglob("*")):
            if path.is_symlink() or not path.is_file() or path.suffix.lower() not in {
                    ".png", ".spz", ".jpg", ".jpeg", ".webp", ".bmp", ".tga"}:
                continue
            try:
                with Image.open(path) as item:
                    image = item.convert("RGBA")
            except (UnidentifiedImageError, OSError, Image.DecompressionBombError):
                skipped += 1
                continue
            alpha = image.getchannel("A").point(lambda n: 255 if n >= 128 else 0)
            box = alpha.getbbox()
            if not box:
                skipped += 1
                continue
            area = image.width * image.height
            visible = alpha.histogram()[255]
            swatch = image.crop(box)
            swatch.thumbnail((144, 128), Image.Resampling.LANCZOS)
            sample = Image.new("RGB", swatch.size)
            sample.paste(swatch, mask=swatch.getchannel("A"))
            palette = sample.quantize(colors=6).convert("RGB").getcolors()
            colors = ["#%02x%02x%02x" % rgb for _, rgb in sorted(palette, reverse=True) if rgb != (0, 0, 0)]
            relative = path.relative_to(source).as_posix()
            # Some spreadsheet readers evaluate filenames beginning with a formula marker.
            if relative.startswith(("=", "+", "-", "@", "\t", "\r")):
                relative = "'" + relative
            writer.writerow([count + 1, relative, *image.size, box, round(visible / area, 5), " ".join(colors[:5])])
            slot = count % 24
            if slot == 0:
                sheet = Image.new("RGB", (960, 640), "#101621")
            x, y = slot % 6 * 160, slot // 6 * 160
            sheet.paste(swatch, (x + (160 - swatch.width) // 2, y + (132 - swatch.height) // 2), swatch)
            ImageDraw.Draw(sheet).text((x + 8, y + 135), f"{count + 1}   {image.width}x{image.height}", fill="white")
            count += 1
            if count % 24 == 0:
                sheet.save(output / f"sheet-{count // 24:03}.png")
    if not count:
        raise ValueError("No visible images found")
    if count % 24:
        sheet.save(output / f"sheet-{math.ceil(count / 24):03}.png")
    print(f"{count} visible images, {skipped} unreadable or empty. Keep all outputs private.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    private = commands.add_parser("inventory")
    private.add_argument("source", type=Path)
    diff = commands.add_parser("compare")
    diff.add_argument("before", type=Path)
    diff.add_argument("after", type=Path)
    for command in (private, diff):
        command.add_argument("output", type=Path)
    args = parser.parse_args()
    if args.action == "inventory":
        inventory(args.source, args.output)
    else:
        compare(args.before, args.after, args.output)
