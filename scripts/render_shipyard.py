"""Build original Far Claim scenery with Blender 5.2. Run in a factory-startup background session."""
import argparse
import math
from pathlib import Path
from random import Random
import sys

import bpy
from mathutils import Euler, Vector
from mathutils.noise import fractal

parser = argparse.ArgumentParser()
parser.add_argument("scene", choices=("Exchange", "Hangar", "Mining"))
parser.add_argument("--preview", action="store_true")
parser.add_argument("--output", type=Path, help="Directory for the resulting PNG.")
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
scene_name = args.scene
preview = args.preview
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 4 if preview else 128
scene.cycles.use_denoising = False
scene.cycles.max_bounces = 3
scene.render.film_transparent = True
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.render.resolution_percentage = 50 if preview else 100
scene.view_settings.view_transform = "AgX"
scene.view_settings.look = "AgX - Medium High Contrast"
scene.world = bpy.data.worlds.new("Starlight")
scene.world.color = (.22, .30, .46)
rng = Random(4201)
tau = math.tau
vertices, faces, paint, materials = [], [], [], []


def material(name, color, metal=.35, rough=.37, light=0):
    mat = bpy.data.materials.new(name)
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = rough
    if light:
        shader.inputs["Emission Color"].default_value = (*color, 1)
        shader.inputs["Emission Strength"].default_value = light
    materials.append(mat)
    return len(materials) - 1


steel = material("Raw titanium", (.27, .33, .42), .75)
gunmetal = material("Blue steel", (.065, .097, .14), .8)
black = material("Ceramic", (.011, .021, .028))
white = material("Ivory enamel", (.77, .77, .70))
gold = material("Saffron", (.99, .395, .024))
red = material("Oxide primer", (.51, .078, .017))
glass = material("Canopy", (.014, .097, .13), .7, .12)
blue = material("Dock lights", (.18, .8, 1), light=7)
warm = material("Cabins", (1, .48, .11), light=6)
ice = material("Thruster cores", (.55, .92, 1), light=18)


def part(coords, surfaces, color):
    start = len(vertices)
    vertices.extend(coords)
    for face in surfaces:
        faces.append(tuple(start + i for i in face))
        paint.append(color)


def bake(name, bevel=.022):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    for mat in materials:
        mesh.materials.append(mat)
    mesh.polygons.foreach_set("material_index", paint)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    if bevel:
        edge = obj.modifiers.new("Chamfer", "BEVEL")
        edge.width = bevel
        edge.segments = 2
        edge.use_clamp_overlap = False
    vertices.clear()
    faces.clear()
    paint.clear()
    return obj


def box(center, dims, color, angle=0):
    mat = Euler(angle if isinstance(angle, tuple) else (0, 0, angle)).to_matrix()
    x, y, z = (item * .5 for item in dims)
    points = [Vector(center) + mat @ Vector((i, j, k))
              for k in (-z, z) for i, j in ((-x, -y), (x, -y), (x, y), (-x, y))]
    part(points, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4),
                  (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], color)


def sector(inner, outer, bottom, top, start, sweep, color, steps=6):
    points, polygons = [], []
    for i in range(steps + 1):
        a = start + sweep * i / steps
        for r, z in [(inner, bottom), (outer, bottom), (outer, top), (inner, top)]:
            points.append((math.cos(a) * r, math.sin(a) * r, z))
        if i < steps:
            for j in range(4):
                a, b = 4*i + j, 4*i + (j+1) % 4
                polygons.append((a, a+4, b+4, b))
    end = steps * 4
    polygons.extend([(0, 1, 2, 3), (end+3, end+2, end+1, end)])
    part(points, polygons, color)


def exchange():
    for r, width, height, color in [(1, 1.15, 1.1, steel), (2.2, .35, .6, black),
                                    (3.4, .2, .3, gold), (4.7, .3, .2, steel),
                                    (6.1, 1.68, .45, gunmetal), (8, .17, .6, steel),
                                    (8.7, .15, .4, gold), (9.1, .08, .25, steel)]:
        sector(r, r+width, -.5, height, 0, tau, color, 128)
    for index in range(12):
        a = tau * index / 12
        def radial(r, y, z, length, width, height, color, turn=0):
            pos = (r*math.cos(a)-y*math.sin(a), r*math.sin(a)+y*math.cos(a), z)
            box(pos, (length, width, height), color, a+turn)
        radial(4.75, 0, 0, 5.8, 1.08, .75, gunmetal)
        radial(8.41, 0, 0, 1.52, .4, .55, steel)
        radial(9.14, 0, .2, .63, .67, .61, white)
        radial(9.42, 0, .55, .08, .41, .05, blue)
        for sign in [-1, 1]:
            radial(4.46, sign*.5, .52, 4.58, .096, .12, gold)
            radial(5.4, sign*.85, -.11, 2.3, .13, .27, white, sign*.37)
        for i in range(9):
            radial(2.35+i*.42, 0, .49, .32, .69, .22, rng.choice([steel, steel, white, black]))
        color = gold if index % 3 == 0 else white
        radial(4.23, 0, .78, 1.77, .71, .56, color)
        radial(4.33, 0, 1.052, .55, .47, .09, black)
        for i in range(4):
            radial(4.16 + .11*i, 0, 1.12, .05, .39, .06, steel)
        radial(7, 0, 1.02, 1.97, .79, 1.24, color)
        radial(7.46, 0, 1.65, .61, .52, .1, gunmetal)
        radial(7.55, 0, 1.76, .1, .42, .12, warm)
        radial(6.25, 0, 1.66, .19, .81, .11, red)
        sector(1.12, 1.99, 1, 1.51, a+.018, .48, gold if index % 2 else white)
        sector(1, 1.12, 1, 1.27, a+.04, .43, blue)
        sector(1.37, 1.63, 1.51, 1.69, a+.04, .29, steel)
        sector(6.33, 7.57, .42, 1.03, a+.075, .37, steel)
        sector(7.68, 7.88, .42, .83, a+.075, .37, color)
        for i in range(6):
            theta = a+.078+i*.062
            sector(6.43, 7.38, 1, 1.21, theta, .052, rng.choice([steel, white, gunmetal]))
            sector(7.48, 7.57, 1, 1.14, theta, .041, warm if i % 3 else blue)
            sector(8.23, 8.59, .11, .36, theta, .054, black if i % 2 else steel)
        if index % 3 != 1:
            sector(3.87, 4.45, -.32, .31, a+.147, .225, gunmetal)
            for i in range(4):
                sector(3.91, 4.41, .29, .44, a+.154+i*.053, .03, warm)
    return bake("Wake Exchange", .019)


def camera(location, target, width, height, ortho=0):
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    bpy.ops.object.camera_add(location=location)
    cam = bpy.context.object
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    if ortho:
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = ortho
    scene.camera = cam


def sun(position, color, power):
    bpy.ops.object.light_add(type="SUN")
    source = bpy.context.object
    source.rotation_euler = Vector(position).to_track_quat("Z", "Y").to_euler()
    source.data.color = color
    source.data.energy = power
    source.data.angle = .11


def wren():
    # The two exposed tool rails project beyond the cockpit on the in-game Wren.
    box((-.55, 0, 0), (2.74, 2.84, .86), gunmetal)
    box((-.49, 0, .41), (1.85, 1.21, .82), white)
    for engine in (-1, 1):
        for latch in (-1, 1):
            box((-.48, engine*.67, latch*.22), (2.72, .15, .093), steel)
        for i in range(9):
            box((-1.82+.16*i, engine*.61, .48), (.09, .26, .36), gunmetal)
            box((-2.74, engine*1.21, -.36+.09*i), (.07, .77, .044), steel)
        box((-2.27, engine*.52, 0), (.45, .27, .72), gold)
        box((-1.97, engine*.47, .29), (.63, .26, .22), steel)
        box((-.26, engine*.58, .27), (.18, .29, .36), red)
    box((.31, 0, .65), (1.06, 1.09, .38), glass, (0, .34, 0))
    box((.67, 0, .27), (.75, 1.19, .43), gold)
    box((.89, 0, .1), (.41, .91, .43), steel)
    box((1.1, 0, .13), (.09, .68, .12), blue)
    for side in (-1, 1):
        box((.28, .51*side, .66), (1.16, .071, .45), white, (0, .34, 0))
        box((-.6, side*.41, .85), (.92, .15, .08), gold)
        box((-1.25, side*.61, .68), (.24, .23, .38), black)
        box((-1.25, side*.61, .98), (.048, .048, .68), steel)
        box((-1.25, side*.61, 1.33), (.054, .054, .08), warm)
        rail = side*1.22
        box((0, rail, 0), (4.9, .79, .84), steel)
        box((-.56, rail, .36), (3.38, .67, .4), black)
        box((.1, rail, .56), (3.83, .48, .14), gold)
        box((-.5, rail, -.39), (3.83, .82, .4), black)
        for i, tone in enumerate([white, gold, gold, steel, white, gold]):
            x = -2.12 + i*.71
            box((x, rail, .052), (.64, .965, .91), tone)
            box((x, rail+side*.47, -.13), (.58, .18, .36), gunmetal)
            box((x, rail+side*.55, -.13), (.35, .07, .2), steel)
            box((x, rail+side*.5, .27), (.47, .07, .076), warm if i in (0, 3) else black)
            for k in range(4):
                box((x-.15+.1*k, rail, .67), (.052, .35, .057), black if i % 3 else white)
        box((-2.28, rail, 0), (.62, 1.04, 1.055), gunmetal)
        box((-2.6, rail, 0), (.14, .86, .92), black)
        box((-2.67, rail, 0), (.069, .74, .67), blue)
        box((-2.71, rail, 0), (.054, .42, .4), ice)
        box((2.05, rail, .15), (1.02, .75, .69), gold)
        box((2.43, rail, .03), (.75, .65, .39), white)
        box((2.74, rail, 0), (.35, .54, .47), gunmetal)
        box((2.94, rail, 0), (.16, .26, .2), warm)
        box((1.6, rail, .48), (1.69, .26, .23), steel)
        box((2.1, rail, .62), (.91, .12, .08), ice)
        for i in range(7):
            box((-2.4+i*.095, rail, .57), (.047, .81, .09), steel)
        for i in range(17):
            x = -2.02+i*.26
            box((x, rail+side*.56, -.38), (.14, .08, .12), steel if i%4 else black)
            box((x, rail+side*.54, .38), (.055, .07, .06), white)
        for i in range(4):
            box((1.91 + i*.1, rail+side*.39, .31), (.042, .06, .24), black, (0, .45, 0))
        box((1.1, rail-side*.48, .28), (2.37, .068, .08), steel)
        box((-.91, rail+side*.51, -.39), (2.83, .09, .075), red)
        box((2.57, rail, .24), (.25, .47, .05), black)
        box((-1.88, rail, .33), (.33, 1.05, .39), red)
    return bake("Wren", .015)


def yard():
    box((0, 0, -3.51), (62, 32, 1), black)
    box((0, 0, 6.5), (62, 32, 1), black)
    for x in range(-15, 16, 2):
        box((x, 1.6, -2.27), (.22, 4, .34), steel)
        box((x+.24, 1.6, -2.27), (.08, 4, .12), blue)
        for y in [6.9, 4.6]:
            box((x, y, 2.84), (3.55, .09, .09), gunmetal, (0, .87 if x%4==1 else -.87, 0))
    for y in [-2.4, 6.5]:
        for x in range(-16, 19, 2):
            box((x, y, -1.63), (1.955, 4.71, .3), steel)
            box((x, y+1, -1.469), (1.72, .12, .021), gold)
            box((x, y+1.62, -1.46), (1.42, .048, .04), blue)
    for x in range(-16, 22, 4):
        for y in [7.1, -3]:
            box((x, y, 5), (1.1, .98, 1.35), steel)
            box((x, y, 3.91), (.63, .78, 1.88), gunmetal)
            box((x, y, 3.25), (.75, .79, .61), gold)
            box((x, y, 2.91), (.54, .48, .14), warm)
            box((x, y, -2), (3.91, .7, .46), black)
        box((x, 7, 1.7), (.78, .69, 7.62), steel)
        box((x, 6.59, 2), (.42, .17, 6.59), gold)
        box((x, 6.49, 2), (.19, .12, 2.34), ice)
        box((x, 2, 5.3), (.71, 13, .37), gunmetal)
        box((x, 3, 5.02), (.33, 8, .24), ice)
        for i in range(6):
            z = i*1.01-2
            box((x+1.98, 8, z), (3.49, .57, .92), gunmetal)
            for j in range(13):
                box((x+.39+.26*j, 7.67, z+.12), (.17, .1, .25),
                    rng.choice([warm, black, black, steel, glass, blue]))
        for z in [-.56, 2.7]:
            box((x+1.9, 6.9, z), (4, 1.77, .24), steel)
            box((x+1.9, 5.97, z), (3.9, .09, .08), warm)
        box((x, 5.86, 3.24), (4.19, .22, .4), steel, (0, -.95, 0))
    for i in range(12):
        box((-9, -4+i*.83, 1), (.91, .75, 10), steel if i % 4 else gold)
    bake("Rail docks", .018)


def asteroid(position, radius):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=6 if radius > .3 else 2,
                                        radius=1, location=position)
    obj = bpy.context.object
    for v in obj.data.vertices:
        u = v.co
        offset = fractal(u*3.1, .75, 2.12, 6)
        v.co *= radius * (1 + .28*offset + .055*fractal(u*24, .78, 2.1, 4))
    for tone in [black, steel, gunmetal, gold]:
        obj.data.materials.append(materials[tone])
    for p in obj.data.polygons:
        p.material_index = rng.choices([0, 1, 2, 3], [12, 3, 8, .15])[0]


def work_light(position, tint, strength, radius):
    bpy.ops.object.light_add(type="POINT", location=position)
    light = bpy.context.object.data
    light.energy = strength
    light.color = tint
    light.shadow_soft_size = radius


if scene_name == "Hangar":
    scene.world.color = (.08, .13, .24)
    ship = wren()
    ship.rotation_euler = (.13, -.06, -.19)
    yard()
    camera((10, -15, 5.8), (-3.32, 0, -.42), 1920, 990)
    sun((-1, 2, 3), (1, .66, .43), 2.1)
    sun((3, -2, .1), (.51, .78, 1), 1.18)
    work_light((1, -2, 2), (1, .69, .43), 120, 1.2)
    work_light((-3.4, -1.1, .11), (.19, .67, 1), 246, .48)
    work_light((3, 3.1, 2), (.4, .69, 1), 824, .67)

if scene_name == "Mining":
    ship = wren()
    ship.rotation_euler = (.16, -.15, .28)
    camera((-11, -24, 8), (-3.8, 0, .87), 1920, 960)
    sun((2, 2, 1), (1, .72, .49), 9)
    sun((1, -2, .4), (.38, .64, 1), 2.5)
    asteroid((8.4, 2.4, 1), 4.25)
    for i in range(52):
        asteroid((rng.uniform(-13, 20), rng.uniform(6, 29), rng.uniform(-7, 8)),
                 .074 + .83*rng.random()**3)
    work_light((-3, -1, .1), (.23, .59, 1), 157, .42)
    work_light((3.78, .49, .62), (1, .29, .03), 681, .31)
    for y in [-1.22, 1.22]:
        point = ship.matrix_world @ Vector((2.94, y, 0))
        box(point + ship.rotation_euler.to_matrix() @ Vector((2, 0, 0)),
            (4, .036, .036), warm, tuple(ship.rotation_euler))
    for i in range(130):
        pos = (rng.gauss(4.4, .55), rng.gauss(.31, .39), rng.gauss(.66, .68))
        box(pos, (rng.uniform(.02, .15), .016, .016), warm, (0, rng.uniform(-1.4, 1.4), 0))
    bake("Cut", 0)


if scene_name == "Exchange":
    exchange()
    camera((0, 0, 26), (0, 0, 0), 1024, 1024, 19.65)
    sun((-5, 6, 7), (1, .86, .64), 6)
    sun((8, -3, 1), (.35, .61, 1), 4)

folder = args.output or Path(__file__).resolve().parents[1] / (".afk/ui" if preview else "src/FarClaim.Desktop/Assets")
folder.mkdir(parents=True, exist_ok=True)
scene.render.filepath = str(folder / (scene_name + ".png"))
bpy.ops.render.render(write_still=True)
