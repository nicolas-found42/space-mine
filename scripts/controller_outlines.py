#!/usr/bin/env python3
"""Generate src/FarClaim.Desktop/ControllerOutlines.cs from Xelu's CC0 controller diagrams.

Source: https://github.com/ES-Alexander/Controller-Prompts (SVG copies of Xelu's free controller prompts,
public domain under CC0). Clone it, then run:

  python3 scripts/controller_outlines.py path/to/Controller-Prompts > src/FarClaim.Desktop/ControllerOutlines.cs

Only the body outline strokes are kept. Face-button symbols, logos and small icon marks are dropped, so the
game draws its own button glyphs at the real button positions. Coordinates run from -1 to 1 on both axes
of the body's bounding box; the aspect ratio restores its true shape.
"""
import math
import re
import sys
import xml.etree.ElementTree as ET

LINK = "{http://www.w3.org/1999/xlink}href"
LABEL = "{http://www.inkscape.org/namespaces/inkscape}label"


def multiply(a, b):
    return [a[0] * b[0] + a[2] * b[1], a[1] * b[0] + a[3] * b[1], a[0] * b[2] + a[2] * b[3],
            a[1] * b[2] + a[3] * b[3], a[0] * b[4] + a[2] * b[5] + a[4], a[1] * b[4] + a[3] * b[5] + a[5]]


def transform(text):
    result = [1, 0, 0, 1, 0, 0]
    for name, args in re.findall(r"(\w+)\s*\(([^)]*)\)", text or ""):
        a = [float(x) for x in re.split(r"[\s,]+", args.strip()) if x]
        if name == "translate":
            step = [1, 0, 0, 1, a[0], a[1] if len(a) > 1 else 0]
        elif name == "scale":
            step = [a[0], 0, 0, a[1] if len(a) > 1 else a[0], 0, 0]
        elif name == "matrix":
            step = a
        elif name == "rotate":
            r = math.radians(a[0])
            c, s = math.cos(r), math.sin(r)
            cx, cy = (a[1], a[2]) if len(a) > 2 else (0, 0)
            step = [c, s, -s, c, cx - c * cx + s * cy, cy - s * cx - c * cy]
        else:
            raise ValueError(f"Unsupported transform {name}")
        result = multiply(result, step)
    return result


def apply(m, p):
    return m[0] * p[0] + m[2] * p[1] + m[4], m[1] * p[0] + m[3] * p[1] + m[5]


def flatten(d, steps=12):
    tokens = re.findall(r"[MmLlHhVvQqCcZz]|-?(?:\d+\.?\d*|\.\d+)(?:e-?\d+)?", d)
    i, command, current, start, polylines, line = 0, None, (0.0, 0.0), (0.0, 0.0), [], None

    def number():
        nonlocal i
        i += 1
        return float(tokens[i - 1])

    while i < len(tokens):
        if re.match(r"[A-Za-z]", tokens[i]):
            command = tokens[i]
            i += 1
        elif command in ("M", "m"):
            command = "L" if command == "M" else "l"
        relative, kind = command.islower(), command.upper()
        if kind == "Z":
            if line:
                line.append(start)
            current, line = start, None
            continue
        if kind == "M":
            x, y = number(), number()
            current = (current[0] + x, current[1] + y) if relative else (x, y)
            start, line = current, [current]
            polylines.append(line)
            continue
        if line is None:
            line = [current]
            polylines.append(line)
        if kind == "L":
            x, y = number(), number()
            current = (current[0] + x, current[1] + y) if relative else (x, y)
            line.append(current)
        elif kind == "H":
            x = number()
            current = (current[0] + x if relative else x, current[1])
            line.append(current)
        elif kind == "V":
            y = number()
            current = (current[0], current[1] + y if relative else y)
            line.append(current)
        elif kind in ("Q", "C"):
            count = 4 if kind == "Q" else 6
            values = [number() for _ in range(count)]
            if relative:
                values = [v + current[j % 2] for j, v in enumerate(values)]
            points = [current] + [(values[j], values[j + 1]) for j in range(0, count, 2)]
            for k in range(1, steps + 1):
                t = k / steps
                if kind == "Q":
                    weights = [(1 - t) ** 2, 2 * (1 - t) * t, t * t]
                else:
                    weights = [(1 - t) ** 3, 3 * (1 - t) ** 2 * t, 3 * (1 - t) * t * t, t ** 3]
                line.append((sum(w * p[0] for w, p in zip(weights, points)),
                             sum(w * p[1] for w, p in zip(weights, points))))
            current = points[-1]
        else:
            raise ValueError(f"Unsupported path command {command}")
    return [p for p in polylines if len(p) > 1]


def body_strokes(path, keep):
    root = ET.parse(path).getroot()
    ids = {e.get("id"): e for e in root.iter() if e.get("id")}

    def resolve(element, m):
        tag = element.tag.split("}")[1]
        m = multiply(m, transform(element.get("transform")))
        if tag == "use":
            return resolve(ids[(element.get(LINK) or element.get("href"))[1:]], m)
        if tag == "path":
            name = element.get("id") or ""
            if not any(name.startswith(k) for k in keep):
                return []
            return [[apply(m, p) for p in line] for line in flatten(element.get("d"))]
        if tag == "g":
            return [line for child in element for line in resolve(child, m)]
        return []

    for group in root:
        if group.tag.endswith("}g") and any((u.get(LINK) or "").startswith("#Layer24_0_1") for u in group):
            return resolve(group, [1, 0, 0, 1, 0, 0])
    raise ValueError(f"No diagram body in {path}")


def simplify(points, tolerance):
    if len(points) < 3:
        return points
    a, b = points[0], points[-1]
    dx, dy = b[0] - a[0], b[1] - a[1]
    length = math.hypot(dx, dy)
    worst, index = 0.0, 0
    for i in range(1, len(points) - 1):
        p = points[i]
        distance = (abs(dy * p[0] - dx * p[1] + b[0] * a[1] - b[1] * a[0]) / length if length
                    else math.hypot(p[0] - a[0], p[1] - a[1]))
        if distance > worst:
            worst, index = distance, i
    if worst <= tolerance:
        return [a, b]
    return simplify(points[:index + 1], tolerance)[:-1] + simplify(points[index:], tolerance)


# Button centres in the same -1..1 body coordinates, read from each diagram's contours.
CONTROLLERS = [
    ("DualSense", "Playstation 5.svg", ("Layer24_0_1",), {
        "L2": (-0.542, -0.815), "L1": (-0.699, -0.706), "R2": (0.542, -0.815), "R1": (0.699, -0.706),
        "Back": (-0.476, -0.349), "Start": (0.476, -0.349), "Y": (0.639, -0.234), "X": (0.483, 0.0),
        "B": (0.788, -0.009), "A": (0.635, 0.212), "DPad": (-0.630, -0.006), "LS": (-0.311, 0.467),
        "RS": (0.311, 0.467)}),
    ("DualShock4", "Playstation 4.svg", ("Layer24_0_1",), {
        "L2": (-0.62, -1.08), "L1": (-0.617, -0.853), "R2": (0.62, -1.08), "R1": (0.617, -0.853),
        "Back": (-0.418, -0.483), "Start": (0.418, -0.483), "Y": (0.641, -0.377), "X": (0.495, -0.148),
        "B": (0.788, -0.148), "A": (0.641, 0.079), "DPad": (-0.639, -0.149), "LS": (-0.324, 0.323),
        "RS": (0.324, 0.323)}),
    ("XboxSeries", "Xbox Series.svg", ("Layer24_0_1", "Layer24_0_3", "Layer24_0_4", "Layer24_0_5", "Layer24_0_7"), {
        "L2": (-0.56, -0.93), "L1": (-0.571, -0.781), "R2": (0.56, -0.93), "R1": (0.572, -0.781),
        "Back": (-0.150, -0.132), "Start": (0.151, -0.132), "Y": (0.541, -0.344), "X": (0.395, -0.136),
        "B": (0.680, -0.152), "A": (0.534, 0.056), "DPad": (-0.268, 0.337), "LS": (-0.529, -0.105),
        "RS": (0.274, 0.352)}),
]


def normalised(path, keep, anchors):
    lines = body_strokes(path, keep)
    xs = [p[0] for line in lines for p in line]
    ys = [p[1] for line in lines for p in line]
    cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    hx, hy = (max(xs) - min(xs)) / 2, (max(ys) - min(ys)) / 2
    face = [anchors[k] for k in ("A", "B", "X", "Y")]
    kept = []
    for line in lines:
        points = [((x - cx) / hx, (y - cy) / hy) for x, y in line]
        lx, ly = [p[0] for p in points], [p[1] for p in points]
        width, height = max(lx) - min(lx), max(ly) - min(ly)
        middle = ((min(lx) + max(lx)) / 2, (min(ly) + max(ly)) / 2)
        if width < 0.05 and height < 0.05:
            continue  # Small marks: logos, arrows and light-bar ticks.
        if width < 0.1 and height < 0.16 and any(math.hypot(middle[0] - f[0], middle[1] - f[1]) < 0.06 for f in face):
            continue  # Face-button symbols. The game draws its own glyphs there.
        kept.append(simplify(points, 0.0015))
    return hy / hx, kept


def main():
    folder = sys.argv[1]
    out = ["// Generated by scripts/controller_outlines.py from Xelu's free controller prompts (CC0),",
           "// via https://github.com/ES-Alexander/Controller-Prompts. Do not edit by hand.",
           "using Microsoft.Xna.Framework;", "", "namespace FarClaim.Desktop;", "",
           "internal sealed record PadOutline(float Aspect, float[][] Strokes, IReadOnlyDictionary<string, Vector2> Anchors);", "",
           "internal static class PadOutlines", "{"]
    for name, file, keep, anchors in CONTROLLERS:
        aspect, lines = normalised(f"{folder}/{file}", keep, anchors)
        out.append(f"    public static readonly PadOutline {name} = new({aspect:.4f}f,")
        out.append("    [")
        for line in lines:
            values = ", ".join(f"{v:.3f}f" for p in line for v in p)
            out.append(f"        [{values}],")
        out.append("    ],")
        out.append("    new Dictionary<string, Vector2>")
        out.append("    {")
        for key, (x, y) in anchors.items():
            out.append(f'        ["{key}"] = new({x:.3f}f, {y:.3f}f),')
        out.append("    });")
        out.append("")
    out[-1] = "}"
    print("\n".join(out))


if __name__ == "__main__":
    main()
