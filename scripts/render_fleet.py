"""Bake the Far Claim fleet. Run with blender -b -t 8 -P scripts/render_fleet.py
Append -- Freehold to bake one fleet, -- Keels for every fleet's keel layer, -- Hardware for guns and
cutters, or -- Ports for station frames and facilities. Geometry uses 100 units per cell.
"""

import json
import sys
from functools import partial
from math import atan2, cos, hypot, pi, sin
from pathlib import Path
from random import Random

import bpy

OUT = Path(__file__).resolve().parents[1] / "src/FarClaim.Desktop/Assets"
FLEETS = ["Freehold", "Meridian", "Cinder", "Vesper", "Ports"]
IRON, STEEL, PEARL, PAINT, INK, BRASS, ICE, GOLD, RED, GLASS = range(10)
SIDES = (-1, 1)
rng = Random()
vertices, faces, colors = [], [], []


def material(name, rgb, metal=0.52, glow=0.0):
    mat = bpy.data.materials.new(name)
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*rgb, 1)
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = 0.34
    if glow:
        shader.inputs["Emission Color"].default_value = (*rgb, 1)
        shader.inputs["Emission Strength"].default_value = glow
    else:
        # Mill the seams in local coordinates so the pattern follows each workpiece.
        tree = mat.node_tree
        node, link = tree.nodes.new, tree.links.new
        coords = node("ShaderNodeTexCoord").outputs["Object"]
        mapping = node("ShaderNodeVectorMath")
        mapping.operation = "MULTIPLY"
        mapping.inputs[1].default_value = (0.071, 0.26, 0.12)
        link(coords, mapping.inputs[0])
        seams = node("ShaderNodeTexVoronoi")
        seams.feature = "DISTANCE_TO_EDGE"
        seams.voronoi_dimensions = "2D"
        seams.inputs["Scale"].default_value = 1
        seams.inputs["Randomness"].default_value = 0.24
        link(mapping.outputs[0], seams.inputs["Vector"])
        wear = node("ShaderNodeTexNoise")
        wear.inputs["Scale"].default_value = 0.8
        wear.inputs["Detail"].default_value = 3
        link(coords, wear.inputs[0])
        panel = node("ShaderNodeValToRGB")
        ramp = panel.color_ramp
        ramp.elements[0].color = (0.011, 0.015, 0.024, 1)
        ramp.elements[1].position = 0.031
        ramp.elements[1].color = (*rgb, 1)
        ramp.elements.new(0.055).color = (*(min(1, c * 1.34) for c in rgb), 1)
        ramp.elements.new(0.091).color = (*rgb, 1)
        link(seams.outputs["Distance"], panel.inputs[0])
        stain = node("ShaderNodeMixRGB")
        stain.blend_type = "MULTIPLY"
        stain.inputs[0].default_value = 0.85
        link(panel.outputs[0], stain.inputs[1])
        link(wear.outputs["Fac"], stain.inputs[2])
        link(stain.outputs[0], shader.inputs["Base Color"])
        bump = node("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.39
        bump.inputs["Distance"].default_value = 0.22
        link(stain.outputs[0], bump.inputs["Height"])
        link(bump.outputs[0], shader.inputs["Normal"])
    return mat


def setup():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.cycles.max_bounces = 3
    scene.cycles.use_denoising = True
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.file_format = "PNG"
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.world = bpy.data.worlds.new("Orbital bounce")
    scene.world.color = (0.21, 0.285, 0.43)
    bpy.ops.object.camera_add(location=(0, 0, 320))
    scene.camera = bpy.context.object
    scene.camera.data.type = "ORTHO"
    scene.camera.data.ortho_scale = 300
    scene.camera.data.clip_end = 500
    for direction, energy, tint in [
        ((-0.54, 0.89, 0.54), 5.3, (1, 0.91, 0.78)),
        ((0.31, -0.91, 0.14), 4.5, (0.41, 0.7, 1)),
        ((0.94, 0.32, 0.24), 2.8, (1, 0.59, 0.29)),
    ]:
        bpy.ops.object.light_add(type="SUN", location=direction)
        light = bpy.context.object
        light.rotation_euler = light.location.to_track_quat("Z", "Y").to_euler()
        light.data.energy, light.data.angle, light.data.color = energy, 0.12, tint
    return scene


def face(indices, color):
    faces.append(indices)
    colors.append(color)


def casting(profile, z, depth, color, chamfer=0.6):
    """Closed casting with a sloped shoulder and flat roof. Auto-wind mirrored parts."""
    n = len(profile)
    if (
        sum(x * b - y * a for (x, y), (a, b) in zip(profile, profile[1:] + profile[:1]))
        < 0
    ):
        profile = profile[::-1]
    cx = sum(p[0] for p in profile) / n
    cy = sum(p[1] for p in profile) / n
    base = len(vertices)
    lip = min(depth * 0.72, chamfer)
    for h, shrink in [(z, 0), (z + depth - lip, 0), (z + depth, lip)]:
        for x, y in profile:
            k = min(0.34, shrink / max(0.01, hypot(x - cx, y - cy)))
            vertices.append((x + (cx - x) * k, y + (cy - y) * k, h))
    face(tuple(reversed(range(base, base + n))), color)
    for i in range(n):
        for j in (base, base + n):
            a, b = j + i, j + (i + 1) % n
            face((a, b, b + n, a + n), color)
    face(tuple(range(base + n * 2, base + n * 3)), color)


def block(x, y, z, w, h, d, color, angle=0, cut=0.18):
    a, b = w / 2, h / 2
    c = min(w, h) * cut
    contour = [
        (-a + c, -b),
        (a - c, -b),
        (a, c - b),
        (a, b - c),
        (a - c, b),
        (c - a, b),
        (-a, b - c),
        (-a, c - b),
    ]
    u, v = cos(angle), sin(angle)
    casting(
        [(x + i * u - j * v, y + i * v + j * u) for i, j in contour],
        z,
        d,
        color,
        min(w, h) * 0.16,
    )


def beam(x, y, a, b, z, w, d, color):
    block(
        (x + a) / 2,
        (y + b) / 2,
        z,
        hypot(x - a, y - b),
        w,
        d,
        color,
        atan2(b - y, a - x),
        0.06,
    )


def grille(x, y, z, w, h, n=6):
    block(x, y, z, w, h, 0.5, INK)
    for i in range(n):
        block(
            x + w * ((i + 0.5) / n - 0.5) * 0.86,
            y,
            z + 0.48,
            w * 0.43 / n,
            h * 0.83,
            0.55,
            STEEL,
            0.12,
        )


# Each section describes x, signed distance from centre, beam radius, ridge height.
# Hulls are closed shells. Longitudinal strakes follow the local tangent of the skin.
def shell(path, base, color, side=1, stripe=BRASS, style=0):
    # Corner cutting preserves the authored extents and softens the shoulder transitions.
    if len(path) > 3:
        path = (
            [path[0]]
            + [
                tuple(0.74 * p + 0.26 * q for p, q in zip(path[k], path[k + step]))
                for k in range(1, len(path) - 1)
                for step in SIDES
            ]
            + [path[-1]]
        )
        style *= 2
    facets = [
        (-1, 0.10),
        (-0.93, 0.43),
        (-0.76, 0.75),
        (-0.65, 0.78),
        (-0.57, 0.84),
        (-0.19, 1),
        (0.19, 1),
        (0.57, 0.84),
        (0.65, 0.78),
        (0.76, 0.75),
        (0.93, 0.43),
        (1, 0.10),
        (0.74, -0.4),
        (-0.74, -0.4),
    ]
    finish = [
        IRON,
        color,
        stripe,
        color,
        color,
        color,
        color,
        color,
        stripe,
        color,
        IRON,
        IRON,
        INK,
        IRON,
    ]
    start = len(vertices)
    n = len(facets)
    for k, (x, y, r, height) in enumerate(path):
        for i, (u, v) in enumerate(facets):
            vertices.append((x, side * (y + r * u), base + v * height))
            if k:
                a = start + (k - 1) * n + i
                b = start + (k - 1) * n + (i + 1) % n
                tint = finish[i]
                if i in (1, 9) and k == 1:
                    tint = IRON
                if i in (4, 6) and style and k == style:
                    tint = PAINT
                face((a, a + n, b + n, b)[::side], tint)
    face(tuple(range(start, start + n))[::side], IRON)
    face(tuple(range(len(vertices) - n, len(vertices)))[::-side], IRON)


def strip(x, y, z, count, angle=0, color=GOLD, pitch=1.2):
    block(x, y, z, count * pitch + 0.8, 1.18, 0.58, INK, angle)
    for i in range(count):
        at = (i - (count - 1) * 0.5) * pitch
        block(
            x + at * cos(angle),
            y + at * sin(angle),
            z + 0.56,
            pitch * 0.58,
            0.55,
            0.25,
            color if rng.random() > 0.17 else STEEL,
            angle,
        )


def trunk(x, y, z, length, width, angle=0):
    u, v = cos(angle), sin(angle)
    block(x, y, z, length, width, 0.68, INK, angle)
    for s in SIDES:
        block(
            x - s * v * width * 0.41,
            y + s * u * width * 0.41,
            z + 0.62,
            length,
            0.42,
            0.52,
            BRASS,
            angle,
        )
    for j in range(int(length / 1.6)):
        t = -length / 2 + 1 + j * 1.6
        block(
            x + t * u,
            y + t * v,
            z + 0.7,
            rng.uniform(0.68, 1.5),
            width * 0.60,
            rng.uniform(0.4, 1.35),
            rng.choice([STEEL, IRON, BRASS]),
            angle,
        )


def nacelle(x, y, s, span, coat):
    shell(
        [
            (x, y, 3, 2),
            (x + 5, y, 4, 3),
            (x + 12, y, 4.5, 4),
            (x + 21, y * 0.84, 3, 3),
            (x + span, y * 0.64, 0.15, 0.28),
        ],
        3,
        coat,
        s,
        PAINT,
    )
    block(x + 0.24, s * y, 5.1, 1.3, 5.7, 0.77, ICE)
    for i in range(4):
        block(x + 2 + i * 1.1, s * y, 5.4 + i * 0.14, 0.57, 5.6, 0.6, STEEL)
    trunk(x + 12, s * y, 6.45, 9, 3.5)
    strip(x + 19, s * y * 0.88, 6, 4, -0.12 * s, ICE)


# Separate major sections for every role. A common flight datum keeps weapons on axis.
KEELS = [
    [
        (-33, 0, 5, 2),
        (-23, 0, 11, 6),
        (-4, 0, 13, 8),
        (19, 0, 10, 6),
        (36, 0, 4, 3),
        (39, 0, 1, 1),
    ],
    [(-28, 0, 6, 2), (-18, 0, 13, 6), (3, 0, 10, 8), (17, 0, 7, 6), (34, 0, 3, 3)],
    [
        (-37, 0, 5, 4),
        (-22, 0, 8, 6),
        (9, 0, 6, 3),
        (25, 0, 12, 8),
        (36, 0, 10, 6),
        (44, 0, 3, 2),
    ],
    [(-32, 0, 3, 1), (-21, 0, 8, 5), (-8, 0, 9, 7), (18, 0, 5, 3), (47, 0, 0.25, 0.25)],
    [(-36, 0, 8, 2), (-18, 0, 13, 7), (1, 0, 9, 8), (11, 0, 6, 6), (45, 0, 2, 2)],
    [
        (-40, 0, 9, 3),
        (-24, 0, 16, 8),
        (4, 0, 16, 10),
        (27, 0, 11, 8),
        (42, 0, 9, 6),
        (46, 0, 4, 2),
    ],
    [(-39, 0, 1, 1), (-18, 0, 6, 5), (9, 0, 7, 6), (32, 0, 2, 2), (46, 0, 0.22, 0.22)],
    [
        (-37, 0, 3, 2),
        (-24, 0, 10, 6),
        (2, 0, 14, 6),
        (18, 0, 12, 7),
        (29, 0, 9, 4),
        (36, 0, 4, 2),
    ],
    [
        (-39, 0, 5, 2),
        (-28, 0, 11, 7),
        (-14, 0, 7, 5),
        (18, 0, 6, 4),
        (33, 0, 9, 7),
        (46, 0, 5, 4),
    ],
]
PARTS = sorted(
    json.loads((OUT / "ShipParts.json").read_text()).values(), key=lambda p: p["Cell"]
)
assert [p["Cell"] for p in PARTS] == list(range(9))


def engines(h, faction):
    aft, span = PARTS[h]["Aft"], PARTS[h]["Span"]
    for s in SIDES:
        beam(aft + 9, s * span, -17, 0, 1, 5, 2, IRON)
        nacelle(aft, span, s, 30, [STEEL, STEEL, IRON, PEARL][faction])
        beam(aft + 1, s * (span + 2.7), aft + 7, s * (span + 2.7), 5.94, 0.68, 0.5, ICE)


def roof(h, x):
    """Beam radius and ridge height of keel h at x, from its authored profile."""
    path = KEELS[h]
    for (x0, _, r0, h0), (x1, _, r1, h1) in zip(path, path[1:]):
        if x0 <= x <= x1:
            t = (x - x0) / (x1 - x0)
            return r0 + (r1 - r0) * t, 3 + h0 + (h1 - h0) * t
    return path[-1][2], 3 + path[-1][3]


def disc(x, y, z, radius, depth, color, n=16):
    casting(
        [(x + radius * cos(2 * pi * k / n), y + radius * sin(2 * pi * k / n)) for k in range(n)],
        z,
        depth,
        color,
        min(0.6, depth * 0.4),
    )


def barbettes(h, coat):
    """Gun wells cast into the keel at the slots in ShipParts.json. The receiver turns inside the collar."""
    x, slots = PARTS[h]["Gun"], PARTS[h]["Guns"]
    spacing = min((abs(a - b) for a, b in zip(slots, slots[1:])), default=12)
    radius = min(5.4, spacing * 0.46)
    r, top = roof(h, x)
    if len(slots) > 1:
        # A transverse gun deck carries the outer wells past the keel's own beam.
        reach = max(abs(y) for y in slots) + radius + 0.8
        block(x, 0, top - 2.6, radius * 2 + 1.6, reach * 2, 2.9, coat, cut=0.1)
        for s in SIDES:
            beam(x - radius - 0.6, s * reach * 0.94, x + radius + 0.6, s * reach * 0.94, top - 0.1, 0.9, 0.5, IRON)
    for y in slots:
        disc(x, y, top - 2.2, radius, 3.0, coat)
        disc(x, y, top + 0.55, radius * 0.86, 0.35, IRON)
        disc(x, y, top + 0.75, radius * 0.7, 0.25, INK)
        for k in range(6):
            a = pi / 6 + k * pi / 3
            block(x + cos(a) * radius * 0.93, y + sin(a) * radius * 0.93, top + 0.6, 0.9, 0.9, 0.45, BRASS)


def cowlings(h, coat):
    """Faired cutter housings at the prow slots. The emitter projects from the dark mouth at x = Tool."""
    x, slots = PARTS[h]["Tool"], PARTS[h]["Tools"]
    spacing = min((abs(a - b) for a, b in zip(slots, slots[1:])), default=12)
    width = min(4.4, spacing * 0.42)
    r, top = roof(h, x - 7)
    base = top - 2.0
    if len(slots) > 1:
        span = max(slots) - min(slots)
        block(x - 11, (max(slots) + min(slots)) / 2, base, 5, span + width * 2.2, 2.6, coat, cut=0.12)
    for y in slots:
        shell(
            [(x - 17, y, width * 0.35, 0.5), (x - 11, y, width, 2.4), (x - 3, y, width * 0.94, 2.2), (x + 0.4, y, width * 0.72, 1.6)],
            base,
            coat,
            stripe=IRON,
        )
        block(x - 0.1, y, base + 0.9, 1.8, width * 1.3, 1.6, INK)
        grille(x - 8.5, y, base + 2.45, 5, width * 0.9, 4)


def keel(h, faction):
    coat = [PEARL, STEEL, IRON, PEARL][faction]
    shell(KEELS[h], 3, coat, stripe=PAINT, style=2 if faction != 3 else 3)
    barbettes(h, coat)
    cowlings(h, coat)
    if h in (2, 5, 8):
        shell(
            [(13, 0, 0.2, 0.3), (26, 0, 4, 3), (36, 0, 3, 2), (42, 0, 0.3, 0.35)],
            10,
            PAINT,
            stripe=PEARL,
        )
        strip(31, 0, 13, 8, 0, ICE)


def hardware(i):
    """Six guns followed by three production cutters. x=0 is the recoil bearing."""
    color = [GOLD, ICE, RED, GOLD, ICE, RED, GOLD, ICE, RED][i]
    if i < 6:
        # Guns share a round trunnion that seats in the keel's barbette, then carry their own
        # receiver, bore and brake. There is no deck plate: the hull provides the mount.
        disc(-1, 0, 0, 13, 4, IRON, 20)
        disc(-1, 0, 4, 11.5, 3, STEEL, 20)
        for s in SIDES:
            shell(
                [(-14, 9, 1, 1), (-10, 9, 3.6, 4), (6, 9, 3, 4), (15, 8, 1, 1)],
                6,
                PEARL,
                s,
                BRASS,
            )
            block(-6, 10 * s, 10, 7, 2.2, 1, PAINT)
        block(0, 0, 7, 20, 12, 3, IRON)
        grille(-6, 0, 10, 7, 9, 4)
    else:
        # Cutters slide out of the keel cowling's mouth; only the emitter itself is hardware.
        block(1, 0, 3, 5, 12, 4, INK)
    if i == 0:  # single magnetic accelerator with a square muzzle brake
        block(22, 0, 7, 37, 10, 4, STEEL)
        block(22, 0, 11, 30, 4, 1, INK)
        for x in [11, 15, 19, 23]:
            block(x, 0, 12, 2, 10, 1, BRASS)
        block(37, 0, 11, 10, 13, 3, IRON)
        block(37, 0, 14, 2, 9, 1, GOLD)
    elif i == 1:
        for s in SIDES:
            beam(3, 6 * s, 44, 6 * s, 8, 6, 4, IRON)
            beam(7, 7 * s, 43, 7 * s, 12, 3, 2, PEARL)
            beam(9, 4 * s, 40, 4 * s, 12, 1.5, 1, ICE)
        block(14, 0, 13, 4, 18, 2, STEEL)
    elif i == 2:
        block(16, 0, 6, 28, 30, 5, IRON)
        for y in [-9, 0, 9]:
            block(22, y, 11, 29, 7, 4, PEARL)
            block(33, y, 15, 7, 6, 2, INK)
            block(33, y, 17, 2, 4, 1, RED)
        block(12, 0, 15, 6, 29, 1, PAINT)
    elif i == 4:  # capacitive gate across a recessed field chamber
        block(19, 0, 6, 35, 24, 5, IRON)
        block(21, 0, 11, 26, 16, 2, GLASS)
        for x in [12, 19, 26, 33]:
            block(x, 0, 13, 3, 15, 2, ICE)
        for s in SIDES:
            beam(3, 10 * s, 38, 8 * s, 12, 5, 4, PEARL)
        block(37, 0, 10, 6, 21, 3, BRASS)
        block(39, 0, 13, 3, 13, 1, ICE)
    elif i in (3, 5):
        for s in SIDES:
            y = (9 + i) * s
            beam(0, 6 * s, 24, y, 8, 6, 5, STEEL)
            beam(24, y, 37, (4 if i == 5 else 11) * s, 10, 5, 3, PEARL)
            beam(8, 8 * s, 26, y, 13, 2.3, 1, color)
        if i != 5:
            shell(
                [(7, 0, 1, 1), (18, 0, 7, 5), (28, 0, 6, 4), (39, 0, 1, 1)],
                10,
                GLASS,
                stripe=color,
            )
            beam(16, 0, 34, 0, 15, 2, 1, color)
    else:
        for side in SIDES if i == 7 else [0]:
            y = side * 6
            w = 9 if i == 7 else 16 if i == 8 else 11
            block(21, y, 7, 43, w, 5, STEEL)
            block(20, y, 12, 31, w * 0.71, 2, IRON)
            for x in range(11, 30, 4):
                block(x, y, 14, 2, w, 1, BRASS if i == 8 else PEARL)
            block(37, y, 12, 12, w + 2, 3, INK)
            block(38, y, 15, 7, w * 0.76, 1, BRASS)
            block(40, y, 16, 4, w * 0.65, 1, color)
    block(2, 0, 15, 3, 9, 1, color)


def shoulder(h, s, coat):
    # Ship-scale machinery above the wing root. Pressure vessels sit in cradles;
    # the armored ships carry raised sponsons with paired, swept recognition bars.
    if h in (2, 8):
        y = 15 if h == 2 else 18 if s > 0 else 11
        length = 26 if h == 2 else 19
        x = -9 if h == 2 else 3
        beam(x - length * 0.45, s * y, x + length * 0.44, s * y, 9, 9, 3, IRON)
        shell(
            [
                (x - length * 0.56, y, 0.4, 0.3),
                (x - length * 0.39, y, 5, 4),
                (x + length * 0.34, y, 5, 4),
                (x + length * 0.56, y, 0.5, 0.4),
            ],
            11,
            coat,
            s,
            PAINT,
        )
        for d in SIDES:
            block(x + d * length * 0.29, y * s, 14.5, 1.8, 9, 1, IRON)
            block(x + d * length * 0.29, y * s, 15.5, 0.71, 8, 0.55, BRASS)
        strip(x, y * s, 15.1, 6, 0, ICE, 0.78)
    elif h in (3, 4, 5):
        y = {3: 10, 4: 13, 5: 16}[h]
        x = {3: -16, 4: -7, 5: -2}[h]
        reach = 7 if h == 3 else 13
        beam(x - reach, y * s, x + reach, (y - 2) * s, 8, 7, 2, INK)
        shell(
            [
                (x - reach - 2, y, 0.5, 0.5),
                (x - 4, y, 4, 4),
                (x + reach * 0.53, y - 1, 3.5, 4),
                (x + reach + 4, y - 2, 0.4, 0.6),
            ],
            9,
            coat,
            s,
            PAINT,
        )
        for n in [-3, 0]:
            beam(x + n, y * s - 3 * s, x + n + 3, s * (y + 3), 13, 1.9, 1, PAINT)
        strip(x + reach * 0.56, (y - 0.87) * s, 13.3, 5, -0.1 * s, ICE, 0.77)
    elif h in (1, 7):
        # Diagonal safety ink on the moving ends of the extraction machinery.
        y = 18 if h == 7 else 12
        x = 17 if h == 7 else -9
        beam(x - 6, 0, x, y * s, 2, 3, 1, IRON)
        block(x, y * s, 8, 14, 6, 2, IRON)
        for n in range(-4, 6, 3):
            beam(x + n - 1, (y - 2) * s, x + n + 1, (y + 2) * s, 10, 1.42, 1, PAINT)
        block(x + 6, y * s, 10, 0.9, 4, 1, GOLD)
    elif h == 0:
        # Red and blue maneuvering lamps on a tapered outrigger fairing.
        beam(-17, 13 * s, -2, 17 * s, 7, 3, 1.4, IRON)
        beam(-15, 13.6 * s, -9, 15.2 * s, 8.5, 1.2, 0.8, ICE if s > 0 else RED)
    else:
        beam(-2, 8 * s, 7, 23 * s, 6, 2, 1, IRON)
        strip(4, 18 * s, 7, 7, s * 1.05, ICE, 0.72)


def flanks(h, faction):
    aft, span = PARTS[h]["Aft"], PARTS[h]["Span"]
    coat = [PEARL, STEEL, IRON, PEARL][faction]
    stripe = [PAINT, PEARL, PAINT, BRASS][faction]
    sweep = [0, 4, -7, 7][faction]
    for s in SIDES:
        shoulder(h, s, coat)
        # A common inboard tongue reaches the keel even on the narrow survey hull.
        beam(-13, 0, -9, s * [15, 13, 12, 7, 11, 14, 5, 10, 10][h], 0.6, 4, 2, IRON)
        if h == 0:
            # Salvage needle with a single bent manipulator and a short counterweight.
            shell(
                [
                    (-29, 9, 2, 2),
                    (-15, 15, 5, 4),
                    (1, 17, 5, 5),
                    (16, 20, 3, 3),
                    (21 + sweep, 22, 0.7, 1),
                ],
                2,
                PAINT,
                s,
                PEARL,
            )
            beam(-12, s * 8, 13, s * 21, 3, 5, 3, IRON)
            block(16, s * 21.5, 5, 3, 1.45, 1, GOLD)
            if s == 1:
                shell(
                    [(-5, 18, 1, 1), (12, 23, 4, 4), (24, 21, 3, 3), (38, 13, 0.5, 1)],
                    4,
                    PEARL,
                    s,
                )
                trunk(18, 22, 7.6, 11, 2.6, -0.16)
                beam(23, 18, 35, 12, 4, 1.1, 2, BRASS)
            else:
                grille(-4, -16, 6.5, 7, 4, 5)
        elif h == 1:
            # A broad single-sided scoop, balanced by a much smaller assay pod.
            if s == -1:
                shell(
                    [
                        (-27, 9, 1, 1),
                        (-13, 17, 5, 4),
                        (1, 21, 8, 6),
                        (20, 22, 7, 6),
                        (33, 17, 4, 3),
                        (43, 8, 0.5, 1),
                    ],
                    2,
                    coat,
                    s,
                    PAINT,
                    3,
                )
                for i in range(5):
                    beam(7 + i * 4, -26 + i, 10 + i * 4, -15 + i, 7, 1.45, 1.1, IRON)
                strip(11, -20, 8.3, 10, 0.08)
                beam(-9, -9, 18, -20, 1, 6, 4, STEEL)
            else:
                shell(
                    [
                        (-22, 11, 2, 2),
                        (-3, 13, 6, 6),
                        (5, 14, 5, 5),
                        (17 + sweep, 12, 0.5, 1),
                    ],
                    4,
                    PAINT,
                    s,
                )
                trunk(-3, 13, 9.7, 10, 3)
        elif h == 2:
            # Underslung cryogenic casks ride within a shallow fairing.
            for i in range(3):
                x = -19 + i * 13
                block(x, 10 * s, 2, 12, 13, 6, IRON)
                for j in range(3):
                    block(
                        x - 4 + j * 4,
                        11 * s,
                        7.8,
                        3.5,
                        11,
                        1.9,
                        BRASS if j == 1 else STEEL,
                    )
            shell(
                [
                    (-33, 6, 1, 1),
                    (-23, 14, 4, 4),
                    (-5, 17, 4, 4),
                    (15, 15, 3, 2),
                    (33, 7, 1, 1),
                ],
                7,
                coat,
                s,
                PAINT,
            )
            strip(0, s * 10, 10, 11)
        elif h == 3:
            # Scimitar interceptor. The outer foil trails well behind the nozzles.
            shell(
                [
                    (-46, 27, 0.18, 0.15),
                    (-29, 16, 3, 2),
                    (-11, 9, 5, 4),
                    (0, 7, 5, 4),
                    (19 + sweep, 3, 0.24, 1),
                ],
                3,
                coat,
                s,
                PAINT,
            )
            shell(
                [
                    (-35, 17, 0.23, 0.2),
                    (-18, 10, 2, 3),
                    (-5, 6, 2, 2),
                    (12, 2, 0.1, 0.3),
                ],
                5,
                PAINT,
                s,
            )
            beam(-19, 9 * s, 9, 4 * s, 6, 1.8, 1.4, INK)
        elif h == 4:
            # Far-forward railguns over a narrow central combat information deck.
            shell(
                [
                    (-28, 7, 1, 2),
                    (-5, 12, 5, 6),
                    (9, 14, 4, 4),
                    (37 + sweep, 10, 0.62, 1),
                ],
                2,
                coat,
                s,
                stripe,
                2,
            )
            beam(-17, 7 * s, 12, 14 * s, 2, 5, 3, STEEL)
            beam(4, 13 * s, 42, 8 * s, 5, 1.6, 2, IRON)
            beam(19, 11 * s, 45, 8 * s, 6, 0.63, 1.4, BRASS)
            trunk(-3, 12 * s, 7.5, 13, 3, 0.14 * s)
        elif h == 5:
            # City-sized flank terraces, armored flight deck, open launch trench.
            for i in range(3):
                x = -33 + i * 5
                y = 13 + i * 4
                shell(
                    [
                        (x - 7, y, 2, 2),
                        (x + 6, y + 1, 5, 5),
                        (x + 28, y, 5, 6),
                        (32 - i * 11, y - 4, 1, 1),
                    ],
                    2,
                    coat if i != 1 else PAINT,
                    s,
                    BRASS,
                )
                strip(x + 15, y * s, 7.9, 13, 0, ICE if i == 2 else GOLD)
            for j in range(4):
                x = -17 + j * 11
                block(x, 12 * s, 8, 10.4, 7, 3.4, STEEL, -0.11 * s)
                grille(x, 12 * s, 11.4, 7, 4)
            beam(-38, s * 4, 33, s * 4, 11.7, 1.4, 1, BRASS)
            beam(18, s * 4, 18, s * 13, 3, 3, 1, IRON)
            strip(18, s * 7, 11.4, 12)
        elif h == 6:
            # Forward-swept sail with a sensor strip on its inner edge.
            shell(
                [
                    (-12, 4, 0.15, 0.2),
                    (-2, 10, 4, 4),
                    (7, 23, 5, 3),
                    (15, 33, 3, 2),
                    (25 + sweep, 42, 0.16, 0.24),
                ],
                2,
                coat,
                s,
                PAINT,
            )
            beam(-3, 10 * s, 12, 32 * s, 4, 0.93, 1, ICE)
            beam(5, 22 * s, 22, 25 * s, 4, 1.37, 1, STEEL)
            beam(20, 24.7 * s, 23, 25.3 * s, 5.2, 0.62, 0.4, ICE)
        elif h == 7:
            # Hammerhead excavation shoe with a serrated leading edge.
            shell(
                [
                    (-24, 7, 2, 2),
                    (-4, 12, 5, 4),
                    (13, 18, 8, 6),
                    (20, 23, 10, 5),
                    (27, 24, 9, 3),
                    (30, 16, 2, 1),
                ],
                2,
                PAINT,
                s,
                PEARL,
            )
            for i in range(6):
                y = s * (10 + 4 * i)
                beam(20, y, 40 - i * 1.33, y, 3, 2.7, 3, STEEL)
                block(37 - i * 1.33, y, 6, 4, 1.7, 0.55, BRASS)
            trunk(21, s * 21, 7.4, 19, 4, s * 1.46)
        else:
            # Staggered cargo spine with a one-sided elevated loading track.
            y = 14 if s == 1 else -9
            for i in range(6):
                x = -24 + i * 9
                block(x, y, 1, 8.5, abs(y) * 1.5, 6, IRON, -0.12)
                block(
                    x,
                    y,
                    7,
                    7.6,
                    abs(y) * 1.39,
                    2.5,
                    PAINT if i in (0, 4) else coat,
                    -0.12,
                )
                strip(x, y, 9.46, 4, -0.12)
            if s == 1:
                shell(
                    [(-33, 6, 1, 2), (-17, 24, 3, 4), (14, 24, 3, 3), (37, 6, 0.5, 1)],
                    4,
                    STEEL,
                    s,
                    PEARL,
                )
                beam(-25, 21, 24, 21, 9.7, 1, 1, BRASS)
        # House language changes the stern silhouette and deck structure.
        y = span + 3
        if faction == 1:
            beam(aft + 12, (y + 2) * s, -13, 0, 1, 3.6, 2, STEEL)
            for j in range(3):
                block(
                    aft + 12 + j * 6,
                    (y + 2) * s,
                    2,
                    5.43,
                    12 + j * 2,
                    5,
                    PAINT if j == 0 else STEEL,
                )
                strip(aft + 12 + j * 6, (y + 6) * s, 7, 3)
        elif faction == 2:
            shell(
                [
                    (-46, y + 10, 0.2, 0.35),
                    (-26, y + 3, 5, 5),
                    (-14, y, 4, 4),
                    (6, 5, 0.2, 0.3),
                ],
                6,
                PAINT,
                s,
                IRON,
            )
            trunk(-24, s * (y + 2), 10.6, 10, 2, -0.25 * s)
        elif faction == 3:
            beam(-18, (y + 5) * s, -13, 0, 1, 3.5, 2, STEEL)
            shell(
                [
                    (-27, y - 4, 1, 1),
                    (-17, y + 5, 3, 3),
                    (-4, y + 10, 3, 4),
                    (12, y + 12, 2, 2),
                    (27, y + 9, 0.2, 0.3),
                ],
                4,
                PEARL,
                s,
                PAINT,
            )
            strip(-9, s * (y + 8), 7.7, 6, 0.32 * s, ICE)


def bridge(h):
    width = [3.5, 4, 4.5, 3, 4, 6.5, 2.8, 4.8, 5][h]
    length = [19, 16, 21, 26, 29, 30, 19, 15, 23][h]
    trunk(-11, 0, 10, length, width)
    shell(
        [
            (-13 - length * 0.5, 0, 0.1, 0.1),
            (-14, 0, width * 0.58, 2),
            (-6, 0, width * 0.48, 1.7),
            (-6 + length * 0.5, 0, 0.24, 0.2),
        ],
        11,
        GLASS,
    )
    for s in SIDES:
        beam(-18, s * width * 0.73, -4, s * width * 0.52, 10.2, 0.92, 0.63, IRON)
        strip(-12, s * width * 0.58, 11.7, 8, -0.06 * s, ICE if s == 1 else GOLD)
        if h in (1, 5, 7, 8):
            block(-17, s * width * 0.8, 11, 7, 1.6, 1.5, PAINT)
        if h in (3, 4, 6):
            beam(
                -14, s * width * 0.86, -2 + length * 0.53, s * 0.4, 11, 0.92, 0.7, PEARL
            )


def arc(radius, start, end, count, width, z, depth, color, lit=False):
    step = (end - start) / count
    for i in range(count):
        a = start + (i + 0.5) * step
        x, y = radius * cos(a), radius * sin(a)
        length = abs(step) * radius
        plate = color if i % 5 else STEEL
        block(x, y, z, length * 0.976, width, depth, plate, a + pi / 2, 0.13)
        if lit:
            strip(
                x,
                y,
                z + depth,
                max(3, int(length * 0.68)),
                a + pi / 2,
                ICE if i % 4 == 1 else GOLD,
                0.87,
            )
            beam(
                (radius + width * 0.30) * cos(a - step * 0.38),
                (radius + width * 0.30) * sin(a - step * 0.38),
                (radius + width * 0.30) * cos(a + step * 0.38),
                (radius + width * 0.30) * sin(a + step * 0.38),
                z + depth,
                0.68,
                0.58,
                PAINT if i % 4 == 0 else STEEL,
            )


def gantry(a, start, end, width=3):
    u, v = cos(a), sin(a)
    for s in SIDES:
        t = width * s * 0.5
        beam(
            start * u - v * t,
            start * v + u * t,
            end * u - v * t,
            end * v + u * t,
            0,
            0.92,
            1.6,
            STEEL,
        )
    count = max(2, int((end - start) / width))
    for i in range(count):
        r, q = (
            start + i * (end - start) / count,
            start + (i + 1) * (end - start) / count,
        )
        t = width * 0.5 * (-1) ** i
        beam(
            r * u - v * t,
            r * v + u * t,
            q * u + v * t,
            q * v - u * t,
            0.35,
            0.68,
            0.89,
            BRASS,
        )


def spire(a, r, z, length, width, color):
    u, v = cos(a), sin(a)
    block(r * u, r * v, z, length, width, 3, IRON, a)
    block((r - 1) * u, (r - 1) * v, z + 2.6, length * 0.81, width * 0.92, 3.6, color, a)
    trunk(r * u, r * v, z + 6.1, length * 0.6, width * 0.41, a)
    for side in SIDES:
        t = width * 0.34 * side
        strip(
            r * u - t * v,
            r * v + t * u,
            z + 6,
            max(3, int(length * 0.55)),
            a,
            GOLD,
            0.85,
        )
    block(
        (r + length * 0.44) * u,
        (r + length * 0.44) * v,
        z + 3,
        1.35,
        width * 0.72,
        0.7,
        ICE,
        a,
    )


# Station parts are authored in a local tangent frame, with exterior along +Y.
# All five hulls have a continuous pressure deck and a sunken central lock.
def rotate_section(first, angle):
    c, s = cos(angle), sin(angle)
    for i in range(first, len(vertices)):
        x, y, z = vertices[i]
        vertices[i] = (x * c - y * s, x * s + y * c, z)


def terrace(points, z, height, coat=STEEL, rim=0.92):
    """Deep expansion joint, bright edge, then a broad sloped armour facet."""
    x = sum(i for i, j in points) / len(points)
    y = sum(j for i, j in points) / len(points)

    def inset(scale):
        return [(x + (i - x) * scale, y + (j - y) * scale) for i, j in points]

    casting(points, z, height * 0.38, INK, 0.43)
    casting(inset(0.97), z + height * 0.35, height * 0.23, STEEL, 0.34)
    casting(inset(rim), z + height * 0.55, height * 0.45, coat, 1.4)


def cassette(x, y, z, w, h, material=PEARL):
    block(x, y, z, w, h, 0.65, INK, cut=0.09)
    block(x, y, z + 0.53, w - 0.65, h - 0.65, 0.95, material, cut=0.08)


def channels(x, y, z, w, h, n):
    """Recessed heat exchangers, aligned with the surface they cool."""
    block(x, y, z, w + 0.65, h + 0.65, 0.42, STEEL, cut=0.08)
    block(x, y, z + 0.39, w, h, 0.34, INK, cut=0.055)
    for j in range(n):
        block(
            x,
            y + h * ((j + 0.5) / n - 0.5) * 0.84,
            z + 0.67,
            w - 0.85,
            h * 0.46 / n,
            0.42,
            STEEL,
            cut=0.025,
        )


def transfer_lock():
    # A shaded trench with guidance rails, nested bulkheads and a transverse gate.
    block(0, 0, 7, 37, 21, 3, IRON, cut=0.2)
    block(0, 0, 9.8, 33, 18, 1, PEARL, cut=0.17)
    block(0, 0, 10.7, 31.4, 16.5, 1, INK, cut=0.16)
    block(0, 0, 11.6, 25, 10, 0.46, GLASS, cut=0.1)
    for i in range(-4, 5):
        block(i * 2.45, 0, 12, 1.84, 8.4, 0.45, IRON, cut=0.05)
    for side in SIDES:
        block(0, side * 6.32, 11.68, 23, 0.63, 0.56, STEEL)
        block(side * 13.35, 0, 11.7, 2.4, 10.8, 1.5, STEEL)
        for i in SIDES:
            block(side * 13.35, i * 3, 13.15, 0.72, 2.5, 0.3, ICE)
            block(side * 9.2, i * 5, 11.93, 3.9, 0.45, 0.42, GOLD)
            beam(side * 3.5, i * 2.4, side * 1.7, 0, 12.5, 0.46, 0.34, PEARL)
    block(0, 0, 12.5, 1.1, 9, 0.4, ICE)


def freight_terminal(outpost):
    # Continuous octagonal freight concourse. Each facade has its own shutters
    # and crew galleries. A diagonal seam separates adjacent pressure zones.
    block(0, 0, 0, 79, 79, 3, IRON, cut=0.284)
    block(0, 0, 2.8, 77, 77, 1.5, STEEL, cut=0.284)
    for i in range(4):
        first = len(vertices)
        terrace([(-16, 38), (-30, 24), (-25, 19), (-11, 33)], 4, 3, STEEL)
        beam(-26, 23, -18, 31, 7, 1.1, 0.7, PAINT)
        terrace(
            [(-12, 9), (12, 9), (26, 23), (17, 33), (-17, 33), (-26, 23)], 4, 4, STEEL
        )
        block(0, 17, 8, 21, 1.3, 0.7, IRON)
        strip(0, 17, 8.7, 14, 0, ICE, 0.92)
        if outpost and i % 2:
            terrace(
                [(-15, 22), (15, 22), (15, 33), (10, 37), (-10, 37), (-15, 33)],
                7,
                3,
                PEARL,
            )
            channels(0, 29, 10, 15, 7, 4)
        else:
            terrace(
                [
                    (-15, 20),
                    (15, 20),
                    (19, 24),
                    (19, 39),
                    (14, 43),
                    (-14, 43),
                    (-19, 39),
                    (-19, 24),
                ],
                7,
                5,
                PEARL,
            )
            channels(-5, 31, 12, 14, 12, 6)
            cassette(9, 31, 12, 10, 13, STEEL)
            block(9, 31, 13.42, 5, 8, 0.52, IRON)
            block(9, 31, 13.89, 3.2, 6.8, 0.5, PAINT)
            strip(0, 39, 12, 19, 0, GOLD, 1.1)
            block(-14.8, 31, 12, 1.1, 11, 0.55, PAINT)
        rotate_section(first, i * pi / 2)


def ore_wharf(outpost):
    # Two deep rock pockets are cut into a thick U-shaped ore handling deck.
    block(0, -6, 0, 64, 56, 4, IRON, cut=0.17)
    block(0, -17, 3, 70, 34, 4, STEEL)
    for side in SIDES:

        def cheek(points, z, d, coat, side=side):
            terrace([(x * side, y) for x, y in points], z, d, coat)

        cheek(
            [
                (9, -12),
                (18, -33),
                (28, -33),
                (40, -19),
                (40, 25),
                (33, 39),
                (20, 39),
                (15, 29),
                (15, 5),
            ],
            2,
            5,
            IRON,
        )
        cheek(
            [(16, -5), (32, -9), (39, -1), (39, 25), (32, 39), (21, 39), (16, 27)],
            7,
            5,
            STEEL,
        )
        cheek([(18, 2), (26, 8), (26, 30), (21, 36), (18, 28)], 12, 2, PAINT)
        channels(side * 31, 16, 12, 7, 19, 9)
        cassette(side * 26, -16, 7, 18, 14)
        channels(side * 26, -16, 8.5, 11, 6, 4)
        # Guide rail and illuminated jaw on the inner side of the ore hopper.
        beam(14 * side, 14, 14 * side, 32, 5, 3, 2, STEEL)
        block(14 * side, 31, 7, 4, 4, 2, BRASS)
        block(14 * side, 31, 9, 2, 0.6, 0.4, GOLD)
        if not outpost:
            block(40 * side, -8, 1, 9, 31, 4, IRON)
            trunk(40 * side, -8, 5, 26, 5, pi / 2)
            block(39 * side, -23, 5, 10, 4, 2, PAINT)
        strip(22 * side, -26, 7, 9)
    terrace(
        [(-19, -13), (19, -13), (15, -34), (9, -41), (-9, -41), (-15, -34)], 5, 6, PEARL
    )
    channels(0, -27, 11, 18, 13, 6)
    block(0, -17, 11, 21, 1.8, 0.7, PAINT)
    strip(0, -36, 11, 9)


def citadel(outpost):
    block(0, 0, 0, 64, 64, 4, IRON, cut=0.29)
    for i in range(4):
        first = len(vertices)
        # Re-entrant corner between four large swept, faceted bastions.
        terrace(
            [(-14, 8), (14, 8), (27, 21), (18, 33), (0, 45), (-18, 33), (-27, 21)],
            2,
            6,
            STEEL,
        )
        terrace(
            [(-17, 20), (0, 13), (17, 20), (15, 30), (0, 42), (-15, 30)], 8, 5, IRON
        )
        for s in SIDES:
            beam(s * 14, 29, 0, 39, 13, 2.3, 1, PAINT)
            beam(s * 14, 26, 0, 36, 13, 1, 0.6, PEARL)
            block(s * 3.5, 28, 12.9, 2.4, 14, 2, STEEL)
            block(s * 3.5, 34, 14.8, 1.7, 3, 0.6, INK)
        cassette(0, 21, 13, 13, 9, STEEL)
        channels(0, 21, 14.5, 9, 5, 3)
        if not outpost or i % 2:
            gantry(pi / 4, 20, 46, 4)
            block(29, 29, 2, 18, 13, 5, IRON, pi / 4)
            block(29, 29, 7, 15, 11, 3, STEEL, pi / 4)
            for s in SIDES:
                beam(
                    29 + s * 1.8,
                    29 - s * 1.8,
                    36 + s * 1.8,
                    36 - s * 1.8,
                    10,
                    2,
                    2,
                    PEARL,
                )
            strip(27, 27, 10, 6, -pi / 4, RED, 0.85)
        rotate_section(first, i * pi / 2)


def embassy(outpost):
    # Broad glazed galleries wrap an inset garden court. Narrow bridges carry
    # pedestrians across the open gaps between the four terraces.
    block(0, 0, 0, 48, 48, 4, STEEL, cut=0.28)
    for i in range(4):
        first = len(vertices)
        gantry(pi / 4, 17, 39, 4)
        block(26, 26, 2, 10, 8, 4, STEEL, pi / 4)
        strip(26, 26, 6, 6, -pi / 4, ICE)
        terrace([(-7, 7), (7, 7), (14, 28), (-14, 28)], 3, 4, PEARL)
        arc(30, 0.85, 2.29, 16, 13, 3, 4, IRON)
        arc(32, 0.87, 2.27, 18, 8, 7, 2, GLASS, True)
        arc(30, 0.97, 2.17, 16, 7, 9, 3, PEARL)
        arc(27, 1.06, 2.08, 13, 1.5, 12, 1, PAINT)
        if not outpost or i % 2 == 0:
            arc(39, 1.03, 2.11, 14, 6, 5, 4, STEEL, True)
        terrace([(-6, 14), (6, 14), (8, 24), (4, 30), (-4, 30), (-8, 24)], 7, 5, PEARL)
        strip(0, 22, 12, 8, 0, ICE)
        rotate_section(first, i * pi / 2)


def foundry(outpost):
    block(0, 0, 0, 72, 48, 5, IRON, cut=0.16)
    for i in range(2):
        first = len(vertices)
        terrace(
            [(-34, 0), (-16, 0), (-13, 19), (-20, 32), (-32, 32), (-40, 21)],
            3,
            5,
            STEEL,
        )
        terrace(
            [(-13, 9), (13, 9), (19, 22), (12, 39), (-12, 39), (-19, 22)], 3, 5, IRON
        )
        cassette(0, 24, 8, 24, 19, STEEL)
        channels(0, 24, 9.5, 19, 15, 7)
        for s in SIDES:
            block(s * 13, 20, 9, 1.6, 17, 1, PAINT)
            block(s * 7, 35, 8, 6, 1.25, 0.8, GOLD)
        # Insulated furnace shells, a single molten slot, and coolant headers.
        block(-29, 0, 7, 18, 53, 5, IRON, cut=0.23)
        block(-29, 0, 12, 14, 49, 2, STEEL)
        for s in SIDES:
            cassette(-29, s * 15, 14, 12, 15)
            trunk(-29, s * 15, 15.5, 11, 6, pi / 2)
        block(-29, 0, 14, 13, 13, 1, INK)
        for x in [-33, -29, -25]:
            block(x, 0, 15, 1.5, 10, 0.7, RED if x != -29 else GOLD)
        if not outpost:
            block(-40, 0, 2, 10, 35, 4, STEEL)
            block(-41, 0, 6, 7, 31, 2, IRON)
            channels(-41, 0, 8, 5, 28, 12)
            block(-41, 17, 6, 6, 3, 1, PAINT)
        rotate_section(first, i * pi)


def port(focus, outpost=False):
    # Couplings line up with the six real station services in DrawStationModel.
    # Keep them below the main plates so an empty socket never floats in space.
    for j in range(6):
        a = j * pi / 3
        gantry(a, 12, 37, 3.8)
        block(36 * cos(a), 36 * sin(a), 1, 4, 5, 2, STEEL, a)
    [ore_wharf, citadel, embassy, freight_terminal, foundry][focus](outpost)
    transfer_lock()


def facility(i):
    # Local -X seats beneath the frame. The two refinery mouths align with
    # DrawStationModel's active output cue at (33.5, +/-23.25).
    for side in SIDES:
        beam(-46, side * 5, -8, side * 7, 0, 4, 3, STEEL)
    block(-12, 0, 3, 23, 33, 6, IRON)
    if i == 0:  # Transfer jaws and conveyor
        spire(pi / 2, 0, 7, 52, 15, STEEL)
        for side in SIDES:
            y = 21 * side
            block(12, y, 4, 48, 11, 7, PEARL)
            trunk(12, y, 11, 35, 5)
            block(30, y, 10, 12, 17, 5, PAINT)
            block(31, y - 4 * side, 15, 6, 2, 1, ICE)
    elif i == 1:  # Twin furnace banks
        spire(0, 4, 7, 55, 22, IRON)
        for side in SIDES:
            y = 23.25 * side
            block(10, y, 4, 57, 16, 6, PAINT, -0.05 * side)
            grille(8, y, 10, 29, 11, 9)
            block(33.5, y, 10, 9, 15, 4, STEEL)
            block(33.5, y, 14, 4, 10, 1, INK)
            beam(-14, 0, -16, y, 4, 8, 5, STEEL)
    elif i == 2:  # Cargo racks
        block(3, 0, 4, 37, 51, 5, IRON)
        spire(0, 8, 9, 62, 14, PAINT)
        for side in SIDES:
            block(5, side * 19, 9, 48, 16, 6, PEARL)
            grille(6, side * 19, 15, 29, 11, 7)
    elif i == 3:  # Open slip
        block(-17, 0, 5, 12, 64, 6, IRON)
        trunk(-17, 0, 11, 56, 8, pi / 2)
        for side in SIDES:
            beam(-20, 26 * side, 37, 26 * side, 4, 11, 6, STEEL)
            for j in range(5):
                block(
                    -14 + j * 12,
                    26 * side,
                    10,
                    4,
                    17,
                    3,
                    PAINT if j % 2 == 0 else PEARL,
                )
                block(-14 + j * 12, 19 * side, 13, 3, 2, 1, ICE)
    elif i == 4:  # Defensive battery
        block(-6, 0, 6, 32, 38, 7, PAINT)
        for side in SIDES:
            beam(-3, 8 * side, 41, 8 * side, 9, 6, 5, PEARL)
            block(34, 8 * side, 14, 9, 9, 4, IRON)
        grille(-6, 0, 14, 16, 12)
    else:  # Signal array
        spire(0, 1, 6, 56, 16, PEARL)
        for side in SIDES:
            beam(-12, 0, 21, 29 * side, 5, 8, 5, PAINT)
            for j in range(3):
                beam(
                    3 + j * 6,
                    (11 + j * 6) * side,
                    34 - j * 3,
                    (15 + j * 6) * side,
                    9,
                    3.5,
                    3,
                    STEEL,
                )
                block(34 - j * 3, (15 + j * 6) * side, 12, 3, 2, 1, ICE)


def bake(scene, name, pixels, build, count=9):
    scene.render.resolution_x = scene.render.resolution_y = pixels * 3
    objects = []
    for i in range(count):
        vertices.clear()
        faces.clear()
        colors.clear()
        rng.seed(41702 + i)
        build(i)
        assert all(abs(x) < 49 and abs(y) < 49 for x, y, z in vertices), (name, i)
        mesh = bpy.data.meshes.new(str(i))
        mesh.from_pydata(vertices, [], faces)
        for mat in palette:
            mesh.materials.append(mat)
        mesh.polygons.foreach_set("material_index", colors)
        mesh.update()
        obj = bpy.data.objects.new(str(i), mesh)
        scene.collection.objects.link(obj)
        obj.location = ((i % 3 - 1) * 100, (1 - i // 3) * 100, 0)
        objects.append(obj)
    scene.render.filepath = str(OUT / (name + ".png"))
    bpy.ops.render.render(write_still=True)
    for obj in objects:
        mesh = obj.data
        bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.meshes.remove(mesh)


scene = setup()
palette = [
    material("Oxide", (0.048, 0.065, 0.092)),
    material("Titanium", (0.26, 0.31, 0.36)),
    material("Ceramic", (0.64, 0.64, 0.61), 0.48),
    material("Registry enamel", (0.96, 0.24, 0.016), 0.27),
    material("Carbon", (0.008, 0.013, 0.022)),
    material("Copper", (0.49, 0.245, 0.097), 0.72),
    material("Ice", (0.04, 0.70, 1), 0, 5),
    material("Sodium", (1, 0.45, 0.064), 0, 6),
    material("Signal", (1, 0.06, 0.02), 0, 5),
    material("Canopy", (0.013, 0.085, 0.16), 0.75),
]
requested = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else FLEETS
for name in requested:
    if name == "Hardware":
        bake(scene, "Hardware", 192, hardware)
    elif name == "Keels":
        for fleet in FLEETS[:4]:
            bake(scene, fleet + "Keel", 384, partial(keel, faction=FLEETS.index(fleet)))
    elif name == "Ports":
        bake(scene, "Ports", 640, port, 5)
        bake(scene, "Facilities", 192, facility, 6)
        bake(scene, "Outposts", 512, partial(port, outpost=True), 5)
    else:
        for layer, part in [("Engines", engines), ("Flanks", flanks), ("Keel", keel)]:
            bake(scene, name + layer, 384, partial(part, faction=FLEETS.index(name)))
if any(name in FLEETS for name in requested):
    bake(scene, "Bridge", 384, bridge)
    bake(scene, "Hardware", 192, hardware)
