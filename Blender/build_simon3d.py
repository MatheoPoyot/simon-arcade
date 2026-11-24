"""Génère la table MMI et la roue 3D de Simon Arcade.

blender -b -P Blender/build_simon3d.py -- [--render DOSSIER] [--export DOSSIER]

1 unité Blender = 1 unité Unity. Dessus de table en Z = 0, roue centrée à l'origine,
X vers la droite, Y vers le fond de la table.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
MAX_TRIANGLES = 60000

# Mêmes proportions que WheelController / WheelChassis
SLOT_RADIUS, ARC_IN, ARC_OUT, ARC_GAP = 1.72, 1.08, 2.38, 7.0
PAD_COLORS = [(1, .15, .35), (0, .85, 1), (1, .9, .15), (.15, 1, .5)]  # haut, droite, bas, gauche


def option(name):
    return os.path.abspath(ARGS[ARGS.index(name) + 1]) if name in ARGS else None


# ---------- Outils ----------

def mat(name, color, rough=.5, metal=0.0, emit=0.0):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if emit:
        p.inputs["Emission Color"].default_value = (*color, 1)
        p.inputs["Emission Strength"].default_value = emit
    return m


DARK = mat("Noir", (.018, .018, .025), .45)
GREY = mat("Gris", (.13, .13, .15), .4)
SILVER = mat("Argent", (.55, .56, .6), .28, .8)
WHITE = mat("Blanc", (.85, .83, .78), .45)
YELLOW = mat("Jaune", (1, .62, .03), .3)
ORANGE = mat("Orange", (1, .22, .03), .35)
PINK = mat("Rose", (.9, .1, .35), .4)
VIOLET = mat("Violet", (.25, .16, .75), .4)
TEAL = mat("Turquoise", (.02, .55, .4), .4)
BLUE = mat("Bleu", (.05, .25, .8), .3)
WOOD = mat("Bois", (.11, .05, .026), .55)
WOOD2 = mat("BoisClair", (.15, .07, .036), .55)
COFFEE = mat("Cafe", (.05, .018, .006), .15)
GLASS = mat("Verre", (.01, .03, .09), .05, .3)
SCREEN = mat("Ecran", (.02, .025, .07), .3, 0, .4)


def finish(o, m, bevel=0.0, smooth=True):
    if bevel:
        mod = o.modifiers.new("b", "BEVEL")
        mod.width, mod.segments, mod.limit_method = bevel, 2, "ANGLE"
    bpy.context.view_layer.objects.active = o
    for mod in list(o.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)
    if smooth:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(40))
    o.data.materials.clear()
    o.data.materials.append(m)
    return o


def apply(o):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)


def box(m, loc, size, rot=(0, 0, 0), bevel=.05):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.scale = size
    apply(o)
    return finish(o, m, bevel)


def cyl(m, loc, r, h, rot=(0, 0, 0), bevel=.03, n=32, r2=None):
    bpy.ops.mesh.primitive_cone_add(vertices=n, radius1=r, radius2=r if r2 is None else r2, depth=h, location=loc, rotation=rot)
    apply(bpy.context.object)
    return finish(bpy.context.object, m, bevel)


def ball(m, loc, size, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=14, radius=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.scale = size
    apply(o)
    return finish(o, m)


def torus(m, loc, r, t, rot=(0, 0, 0), scale=(1, 1, 1), n=40):
    bpy.ops.mesh.primitive_torus_add(major_radius=r, minor_radius=t, major_segments=n, minor_segments=10, location=loc, rotation=rot)
    o = bpy.context.object
    o.scale = scale
    apply(o)
    return finish(o, m)


def rod(m, a, b, r, n=14):
    a, b = Vector(a), Vector(b)
    d = b - a
    return cyl(m, (a + b) / 2, r, d.length, d.to_track_quat("Z", "Y").to_euler(), .01, n)


def ring(m, r_in, r_out, z0, z1, n=72, bevel=.04):
    """Couronne pleine (ou disque si r_in = 0)"""
    if r_in == 0:
        return cyl(m, (0, 0, (z0 + z1) / 2), r_out, z1 - z0, bevel=bevel, n=n)
    return sector(m, r_in, r_out, 0, 360, z0, z1, n, bevel)


def sector(m, r_in, r_out, start, sweep, z0, z1, n=24, bevel=.07, offset=(0, 0)):
    closed = sweep == 360
    count = n if closed else n + 1
    verts, faces = [], []
    for i in range(count):
        a = math.radians(start + sweep * i / n)
        for r, z in ((r_in, z0), (r_out, z0), (r_out, z1), (r_in, z1)):
            verts.append((math.cos(a) * r + offset[0], math.sin(a) * r + offset[1], z))
    for i in range(n):
        p, q = i * 4, ((i + 1) % count) * 4
        for k in range(4):
            j = (k + 1) % 4
            faces.append((p + k, q + k, q + j, p + j))
    if not closed:
        faces += [(0, 1, 2, 3), (n * 4 + 3, n * 4 + 2, n * 4 + 1, n * 4)]
    me = bpy.data.meshes.new("Secteur")
    me.from_pydata(verts, [], faces)
    o = bpy.data.objects.new("Secteur", me)
    bpy.context.collection.objects.link(o)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    return finish(o, m, bevel)


def group(name, loc, parts, angle=0.0):
    """Fusionne les pièces (modélisées autour de l'origine) puis pose l'objet sur la table"""
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    o = bpy.context.object
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    o.name = o.data.name = name
    o.location = loc
    o.rotation_euler.z = math.radians(angle)
    return o


# ---------- Table et roue ----------

def build_table():
    parts = [box(WOOD, (0, 0, -.35), (24, 15.2, .6), bevel=.12)]
    for i in range(5):
        parts.append(box(WOOD2 if i % 2 else WOOD, (0, -6.08 + i * 3.04, -.03), (23.8, 2.98, .06), bevel=.02))
    for x in (-10.8, 10.8):
        for y in (-6.6, 6.6):
            parts.append(box(WOOD, (x, y, -4.6), (.8, .8, 8), bevel=.08))
    return group("Table", (0, 0, 0), parts)


def build_wheel_base():
    parts = [
        ring(DARK, 0, 3.2, 0, .42, bevel=.12),
        ring(GREY, 2.55, 2.85, .4, .56, bevel=.05),
        ring(SILVER, 2.66, 2.74, .54, .6, bevel=.02),
        ring(GREY, 0, .98, .4, .62, bevel=.06),
        ring(DARK, 0, .84, .6, .66, bevel=.03),
    ]
    for i in range(4):
        a = math.radians(45 + 90 * i)
        parts.append(cyl(SILVER, (math.cos(a) * 3.02, math.sin(a) * 3.02, .43), .07, .06, n=12, bevel=.01))
    return group("SocleRoue", (0, 0, 0), parts)


def build_pads():
    half = 45 - ARC_GAP / 2
    pads = []
    for i, color in enumerate(PAD_COLORS):
        m = mat(f"Bouton{i}", color, .25, 0, .35)
        # Origine au centre du slot, comme NeonArc : le centre de la roue est en (0, -SLOT_RADIUS)
        o = sector(m, ARC_IN, ARC_OUT, 90 - half, half * 2, .42, .78, offset=(0, -SLOT_RADIUS))
        o.name = o.data.name = f"Bouton{i}"
        a = math.radians(90 - 90 * i)
        o.location = (math.cos(a) * SLOT_RADIUS, math.sin(a) * SLOT_RADIUS, 0)
        o.rotation_euler.z = math.radians(-90 * i)
        pads.append(o)
    return pads


# ---------- Objets MMI ----------

def build_duck():
    bodies = [
        ball(YELLOW, (0, 0, .78), (1.25, .92, .8)),
        ball(YELLOW, (.62, 0, 1.2), (.5, .48, .6)),
        ball(YELLOW, (.75, 0, 1.95), (.66, .62, .64)),
        cyl(YELLOW, (-1.15, 0, 1.2), .42, 1.0, (0, math.radians(-50), 0), r2=.06, bevel=0),
        ball(YELLOW, (-.1, .78, .95), (.7, .25, .42), (0, math.radians(12), 0)),
        ball(YELLOW, (-.1, -.78, .95), (.7, .25, .42), (0, math.radians(12), 0)),
    ]
    body = group("Corps", (0, 0, 0), bodies)
    rem = body.modifiers.new("r", "REMESH")
    rem.mode, rem.voxel_size = "VOXEL", .085
    smo = body.modifiers.new("s", "SMOOTH")
    smo.factor, smo.iterations = .6, 6
    # Fond plat pour que le canard repose sur la table
    finish(body, YELLOW)
    for v in body.data.vertices:
        v.co.z = max(v.co.z, .03)
    parts = [body,
             ball(ORANGE, (1.42, 0, 1.86), (.4, .36, .1), (0, math.radians(8), 0)),
             ball(ORANGE, (1.38, 0, 1.74), (.32, .28, .08), (0, math.radians(-4), 0))]
    for s in (1, -1):
        parts.append(ball(WHITE, (1.16, .36 * s, 2.13), (.15, .15, .17)))
        parts.append(ball(DARK, (1.27, .39 * s, 2.14), (.08, .08, .1)))
    return group("Canard", (-6.5, 2.1, 0), parts, -28)


def build_laptop():
    parts = [box(SILVER, (0, 0, .1), (6.4, 3.2, .16), bevel=.06),
             box(GREY, (0, -1.05, .185), (1.7, .85, .02), bevel=.01)]
    for row in range(4):
        for k in range(12):
            parts.append(box(DARK, (-2.64 + k * .48, 1.15 - row * .42, .2), (.4, .34, .06), bevel=0))
    # Écran construit à plat puis incliné vers l'arrière autour de la charnière
    lid = [box(SILVER, (0, 0, 2.05), (6.4, .14, 4.0), bevel=.06), box(SCREEN, (0, -.08, 2.08), (6.0, .02, 3.6), bevel=0)]
    widths = [1.5, 2.6, 2.1, 1.2, 3.0, 2.4, .8, 1.9, 2.7, 1.1]
    indents = [0, .4, .8, .8, .8, .4, .4, .4, .8, 0]
    for k, (w, ind) in enumerate(zip(widths, indents)):
        m = [mat("CodeCyan", (0, .75, 1), .4, 0, 2), mat("CodeRose", (1, .1, .5), .4, 0, 2), mat("CodeVert", (.1, 1, .45), .4, 0, 2)][k % 3]
        lid.append(box(m, (-2.6 + ind + w / 2, -.1, 3.5 - k * .31), (w, .02, .12), bevel=0))
    screen = group("EcranPC", (0, 1.55, .18), lid)
    screen.rotation_euler.x = math.radians(-18)
    apply(screen)
    return group("Ordinateur", (0, 5.85, 0), parts + [screen])


def build_headphones():
    parts = [torus(GREY, (0, .1, .55), 1.2, .13, scale=(1, 1.05, 1.3))]
    for s in (1, -1):
        parts.append(ball(VIOLET, (1.12 * s, -.35, .62), (.28, .62, .6)))
        parts.append(torus(DARK, (.86 * s, -.35, .62), .4, .16, (0, math.pi / 2, 0)))
    # Arceau ouvert vers l'avant : les extrémités sont cachées dans les oreillettes
    bm = bmesh.new()
    bm.from_mesh(parts[0].data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.y < -.5], context="VERTS")
    bm.to_mesh(parts[0].data)
    bm.free()
    return group("Casque", (-9.8, 5.6, 0), parts, 25)


def build_camera():
    rx = (math.pi / 2, 0, 0)
    parts = [box(DARK, (0, 0, .95), (2.9, 1.0, 1.8), bevel=.14),
             box(GREY, (0, 0, 1.98), (1.1, .9, .45), bevel=.12),
             box(GREY, (-1.2, -.35, .9), (.5, .5, 1.6), bevel=.15),
             cyl(GREY, (.15, -.75, .95), .82, .6, rx), cyl(DARK, (.15, -1.25, .95), .74, .6, rx),
             cyl(SILVER, (.15, -1.53, .95), .78, .1, rx), cyl(GLASS, (.15, -1.57, .95), .58, .08, rx),
             cyl(SILVER, (1.05, 0, 1.92), .24, .2), cyl(ORANGE, (-1.15, -.1, 1.9), .16, .16)]
    return group("AppareilPhoto", (9.2, 5.6, 0), parts, -22)


def build_mug():
    parts = [ring(PINK, .72, .86, .02, 1.7, 40, .04), ring(PINK, 0, .8, .02, .14, 40, .02),
             ring(COFFEE, 0, .73, 1.36, 1.4, 40, 0),
             torus(PINK, (-.98, 0, .86), .44, .11, rx_z())]
    return group("Tasse", (-6.4, -2.5, 0), parts, 30)


def rx_z():
    return (math.pi / 2, 0, 0)


def build_tablet():
    parts = [box(DARK, (0, 0, .1), (5.0, 3.0, .18), bevel=.08), box(GREY, (.3, 0, .195), (3.8, 2.5, .02), bevel=0)]
    for k in range(4):
        parts.append(box(SILVER, (-2.05, .75 - k * .5, .2), (.28, .34, .05), bevel=.02))
    parts += [rod(WHITE, (.1, -.9, .33), (1.9, .95, .33), .11), rod(DARK, (-.02, -1.02, .28), (.1, -.9, .33), .06),
              rod(VIOLET, (.75, -.22, .335), (.95, 0, .335), .125)]
    return group("TabletteGraphique", (-8.9, -5.7, 0), parts, 8)


def build_gamepad():
    body = group("CorpsManette", (0, 0, 0), [
        ball(WHITE, (0, .1, .42), (1.5, .68, .36)),
        ball(WHITE, (-1.2, -.25, .4), (.62, .85, .38), (0, 0, math.radians(-22))),
        ball(WHITE, (1.2, -.25, .4), (.62, .85, .38), (0, 0, math.radians(22)))])
    rem = body.modifiers.new("r", "REMESH")
    rem.mode, rem.voxel_size = "VOXEL", .08
    smo = body.modifiers.new("s", "SMOOTH")
    smo.factor, smo.iterations = .6, 5
    finish(body, WHITE)
    parts = [body, box(DARK, (-1.15, .2, .78), (.62, .2, .14), bevel=.03), box(DARK, (-1.15, .2, .78), (.2, .62, .14), bevel=.03)]
    for (x, y), m in zip([(1.15, .48), (1.42, .2), (1.15, -.08), (.88, .2)], [PINK, BLUE, YELLOW, TEAL]):
        parts.append(cyl(m, (x, y, .78), .13, .16, n=16))
    for x in (-.48, .48):
        parts += [cyl(DARK, (x, -.2, .78), .15, .3, n=16), cyl(GREY, (x, -.2, .95), .25, .1, n=20)]
    return group("Manette", (0, -5.9, 0), parts, -6)


def build_clap():
    parts = [box(DARK, (0, -.3, .1), (2.6, 2.1, .16), bevel=.04)]
    for y in (-.1, -.6):
        parts.append(box(WHITE, (0, y, .19), (2.3, .04, .02), bevel=0))
    for x in (-.4, .45):
        parts.append(box(WHITE, (x, -.85, .19), (.04, .5, .02), bevel=0))
    for y, z, tilt in ((.9, .1, 0), (1.45, .1, 14)):
        arm = [box(DARK, (0, 0, 0), (2.6, .36, .18), bevel=.03)]
        for k in range(4):
            arm.append(box(WHITE, (-1.0 + k * .66, 0, .095), (.24, .25, .02), (0, 0, math.radians(-25)), bevel=0))
        a = group("Bras", (0, y, z), arm, tilt)
        apply(a)
        parts.append(a)
    parts.append(cyl(SILVER, (-1.15, 1.05, .2), .12, .1, n=14))
    return group("Clap", (10.1, .3, 0), parts, -12)


def build_swatches():
    colors = [(.9, .08, .2), (1, .35, .03), (1, .75, .05), (.2, .7, .15), (.02, .6, .55), (.05, .35, .9), (.3, .15, .8), (.85, .1, .5)]
    parts = []
    for k, c in enumerate(colors):
        blade = group("Lame", (0, 0, .06 + k * .05), [
            box(WHITE, (0, 1.35, 0), (.78, 3.0, .04), bevel=0),
            box(mat(f"Nuance{k}", c, .5), (0, 1.75, .025), (.7, 2.05, .02), bevel=0)], 62 - k * 12)
        apply(blade)
        parts.append(blade)
    parts.append(cyl(SILVER, (0, 0, .28), .13, .56, n=16))
    return group("Nuancier", (7.3, -4.2, 0), parts)


def build_lamp():
    parts = [cyl(GREY, (0, 0, .12), .95, .24, bevel=.07), rod(SILVER, (0, 0, .2), (-.5, .5, 2.5), .09),
             ball(GREY, (-.5, .5, 2.5), (.18, .18, .18)), rod(SILVER, (-.5, .5, 2.5), (.9, .2, 4.1), .09)]
    tilt = (math.radians(6), math.radians(-28), 0)
    parts.append(cyl(ORANGE, (1.1, .18, 3.85), .95, 1.0, tilt, r2=.3, bevel=.04))
    parts.append(ball(mat("Ampoule", (1, .75, .4), .3, 0, 6), (1.28, .18, 3.5), (.4, .4, .3)))
    return group("Lampe", (-10.6, .4, 0), parts)


def build_notes():
    parts = []
    for x, y, z, a, m in ((-.85, 0, .05, 6, YELLOW), (.85, -.15, .05, -9, PINK), (.1, 1.0, .14, 14, TEAL)):
        n = group("Note", (x, y, z), [box(m, (0, 0, 0), (1.45, 1.45, .08), bevel=0)]
                  + [box(DARK, (-.12, .35 - k * .28, .042), (.85 - k * .15, .05, .01), bevel=0) for k in range(3)], a)
        apply(n)
        parts.append(n)
    return group("PostIt", (9.9, -5.9, 0), parts)


# ---------- Aperçus ----------

def look(cam, pos, target):
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def render(folder):
    os.makedirs(folder, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 64
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.world = bpy.data.worlds.new("Monde")
    sc.world.use_nodes = True
    bg = next(n for n in sc.world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (.05, .06, .13, 1)
    bg.inputs[1].default_value = 1.0
    for loc, energy, size, color in (((-9, -6, 13), 1500, 6, (1, .85, .7)), ((10, 8, 11), 900, 6, (.5, .65, 1))):
        bpy.ops.object.light_add(type="AREA", location=loc)
        li = bpy.context.object
        li.data.energy, li.data.size, li.data.color = energy, size, color
        li.rotation_euler = (-Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    bpy.ops.object.light_add(type="POINT", location=(-9.3, .5, 3.1))
    bpy.context.object.data.energy, bpy.context.object.data.color = 160, (1, .6, .3)
    bpy.ops.object.camera_add()
    cam = bpy.context.object
    cam.data.sensor_fit = "VERTICAL"
    cam.data.angle = math.radians(40)
    sc.camera = cam
    d = 5 / math.tan(math.radians(20))
    t = math.radians(80)
    mid = ((-1.8, -10, 14), (-1.8, .4, 0))
    shots = {"A_menu": ((-6.2, -15.5, 11.6), (-6.2, .9, 0)), "milieu": mid,
             "B_partie": ((0, -d * math.cos(t), d * math.sin(t)), (0, 0, 0)), "dessus": ((0, -.01, 24), (0, 0, 0))}
    for name, (pos, target) in shots.items():
        look(cam, pos, target)
        sc.render.filepath = os.path.join(folder, name + ".png")
        bpy.ops.render.render(write_still=True)


def export(folder, objects):
    os.makedirs(folder, exist_ok=True)
    for o in objects:
        loc, rot = o.location.copy(), o.rotation_euler.copy()
        o.location, o.rotation_euler = (0, 0, 0), (0, 0, 0)
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.ops.export_scene.fbx(filepath=os.path.join(folder, o.name + ".fbx"), use_selection=True,
                                 apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, mesh_smooth_type="FACE")
        o.location, o.rotation_euler = loc, rot


def main():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    objects = [f() for f in (build_table, build_wheel_base, build_duck, build_laptop, build_headphones, build_camera, build_mug,
                             build_tablet, build_gamepad, build_clap, build_swatches, build_lamp, build_notes)]
    objects += build_pads()

    total = 0
    for o in objects:
        o.data.calc_loop_triangles()
        n = len(o.data.loop_triangles)
        total += n
        print(f"TRI {o.name}: {n}")
    print(f"TRI total: {total}")
    assert total < MAX_TRIANGLES, f"{total} triangles : budget dépassé"

    if option("--export"):
        export(option("--export"), objects)
    if option("--render"):
        render(option("--render"))


main()
