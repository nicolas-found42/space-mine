"""Bake the interface typefaces into the bitmap atlases embedded in the desktop client.

    python3 scripts/bake_fonts.py --text Barlow-Medium.ttf --display BarlowCondensed-SemiBold.ttf

Needs Pillow and fontTools. Each face is baked at several pixel sizes ("strikes") so text is drawn close
to one atlas pixel per screen pixel, plus tabular figures and pair kerning from the font's own tables.
The source fonts come from https://github.com/google/fonts (OFL); their licences ship beside the atlases.

Metrics format, one record per line:
    face <ascent>                     baseline distance from the top of the em box, in ems
    advance <code> <width>            width in ems, shared by every strike
    kern <left code> <right code> <adjustment>
    strike <size>                     following glyph rows belong to this size
    <code> <x> <y> <width> <height> <left> <top>
"""
import argparse
from pathlib import Path

from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFont

ASSETS = Path(__file__).resolve().parents[1] / "src/FarClaim.Desktop/Assets"
CHARACTERS = [chr(c) for c in range(32, 127)] + list("·…→×²—–°±≤≥−←↑↓•’“”é")
SHEET_WIDTH = 1000
OVERSAMPLE = 8
TEXT_STRIKES = [11, 12, 13, 14, 15, 16, 17, 18, 20, 22, 24, 26, 28, 30, 32, 36, 44]
DISPLAY_STRIKES = [14, 16, 18, 20, 22, 26, 31, 38, 46, 56, 68]
ARROWS = {"→": 0, "↓": 90, "←": 180, "↑": 270}


def tabular(font):
    """Map each digit to its fixed-width alternate so readouts do not shift as they count."""
    swaps = {}
    for record in font["GSUB"].table.FeatureList.FeatureRecord:
        if record.FeatureTag != "tnum":
            continue
        for index in record.Feature.LookupListIndex:
            for table in font["GSUB"].table.LookupList.Lookup[index].SubTable:
                swaps.update(getattr(table, "ExtSubTable", table).mapping)
    return swaps


def kerning(font, names, scale):
    """Horizontal pair adjustments between baked characters, first matching lookup wins."""
    pairs = {}
    gpos = font["GPOS"].table
    lookups = {i for r in gpos.FeatureList.FeatureRecord if r.FeatureTag == "kern" for i in r.Feature.LookupListIndex}
    for index in sorted(lookups):
        for table in gpos.LookupList.Lookup[index].SubTable:
            table = getattr(table, "ExtSubTable", table)
            if table.LookupType != 2:
                continue
            covered = {glyph: i for i, glyph in enumerate(table.Coverage.glyphs)}
            for left, left_name in names.items():
                if left_name not in covered:
                    continue
                if table.Format == 1:
                    values = {r.SecondGlyph: r.Value1 for r in table.PairSet[covered[left_name]].PairValueRecord}
                    found = {right: values.get(name) for right, name in names.items() if name in values}
                else:
                    row = table.Class1Record[table.ClassDef1.classDefs.get(left_name, 0)].Class2Record
                    found = {right: row[table.ClassDef2.classDefs.get(name, 0)].Value1 for right, name in names.items()}
                for right, value in found.items():
                    amount = getattr(value, "XAdvance", 0) if value else 0
                    if (left, right) not in pairs and (amount or table.Format == 1):
                        pairs[left, right] = amount * scale
    return {pair: amount for pair, amount in pairs.items() if abs(amount) >= .004}


def arrow(size, angle):
    """Barlow has no arrows. Draw one on the x-height with the face's own stroke weight."""
    big = size * OVERSAMPLE
    image = Image.new("L", (big, big), 0)
    pen = ImageDraw.Draw(image)
    middle, stroke = big // 2, max(1, round(big * .085))
    left, right, wing = round(big * .12), round(big * .88), round(big * .24)
    pen.line([(left, middle), (right, middle)], fill=255, width=stroke)
    pen.line([(right - wing, middle - wing), (right, middle), (right - wing, middle + wing)], fill=255, width=stroke, joint="curve")
    return image.rotate(-angle)


def bake(source, name, strikes):
    font = TTFont(source)
    units = font["head"].unitsPerEm
    cmap, widths = font.getBestCmap(), font["hmtx"]
    swaps = tabular(font)
    names = {c: swaps.get(cmap[ord(c)], cmap[ord(c)]) if c.isdigit() else cmap[ord(c)]
             for c in CHARACTERS if ord(c) in cmap}
    # Remap digits in a scratch copy, since Pillow selects glyphs through the character map.
    for table in font["cmap"].tables:
        for c in "0123456789":
            if ord(c) in table.cmap:
                table.cmap[ord(c)] = names[c]
    scratch = Path(source).with_suffix(".baked.ttf")
    font.save(scratch)

    ascent = font["OS/2"].sCapHeight / units + .12
    lines = [f"face {ascent:.4f}"]
    for c in CHARACTERS:
        lines.append(f"advance {ord(c)} {widths[names[c]][0] / units if c in names else 1:.4f}")
    for (left, right), amount in sorted(kerning(font, names, 1 / units).items()):
        lines.append(f"kern {ord(left)} {ord(right)} {amount:.4f}")

    sheet = Image.new("L", (SHEET_WIDTH, 4096), 0)
    x = y = row = 0
    for size in strikes:
        lines.append(f"strike {size}")
        face = ImageFont.truetype(str(scratch), size * OVERSAMPLE, layout_engine=ImageFont.Layout.BASIC)
        for c in CHARACTERS:
            if c in ARROWS:
                ink = arrow(size, ARROWS[c])
                # Centre the arrow on the middle of the lowercase letters.
                origin = (0, -round(size * OVERSAMPLE * .76))
            elif c in names:
                box = face.getbbox(c, anchor="ls")
                if box[2] <= box[0] or box[3] <= box[1]:
                    continue
                ink = Image.new("L", (box[2] - box[0], box[3] - box[1]), 0)
                ImageDraw.Draw(ink).text((-box[0], -box[1]), c, font=face, fill=255, anchor="ls")
                origin = box[:2]
            else:
                raise SystemExit(f"{source} has no glyph for {c!r}")
            bounds = ink.getbbox()
            ink, origin = ink.crop(bounds), (origin[0] + bounds[0], origin[1] + bounds[1])
            # Whole-pixel cell around the outline; box-filter it down for unhinted coverage.
            left, top = origin[0] // OVERSAMPLE, origin[1] // OVERSAMPLE
            width = -(-(origin[0] + ink.width) // OVERSAMPLE) - left
            height = -(-(origin[1] + ink.height) // OVERSAMPLE) - top
            cell = Image.new("L", (width * OVERSAMPLE, height * OVERSAMPLE), 0)
            cell.paste(ink, (origin[0] - left * OVERSAMPLE, origin[1] - top * OVERSAMPLE))
            cell = cell.resize((width, height), Image.BOX)
            if x + width + 2 > SHEET_WIDTH:
                x, y, row = 0, y + row, 0
            sheet.paste(cell, (x + 1, y + 1))
            lines.append(f"{ord(c)} {x + 1} {y + 1} {width} {height} {left} {top}")
            x, row = x + width + 2, max(row, height + 2)
    scratch.unlink()
    alpha = sheet.crop((0, 0, SHEET_WIDTH, y + row))
    image = Image.new("RGBA", alpha.size, (255, 255, 255, 0))
    image.putalpha(alpha)
    image.save(ASSETS / f"{name}.png", optimize=True)
    (ASSETS / f"{name}.txt").write_text("\n".join(lines) + "\n")
    print(f"{name}: {len(strikes)} strikes, {image.width} x {image.height}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--text", required=True, help="face for body text and readouts")
    parser.add_argument("--display", required=True, help="face for headings")
    options = parser.parse_args()
    bake(options.text, "Text", TEXT_STRIKES)
    bake(options.display, "Display", DISPLAY_STRIKES)
