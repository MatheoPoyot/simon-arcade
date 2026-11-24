"""Génère la table MMI et la roue 3D de Simon Arcade.

blender -b -P Blender/build_simon3d.py -- [--render DOSSIER] [--only A_menu,zoom_Canard] [--export DOSSIER]

1 unité Blender = 1 unité Unity. Dessus de table en Z = 0, roue centrée à l'origine,
X vers la droite, Y vers le fond de la table.
"""
import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
MAX_TRIANGLES = 150000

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
WOOD3 = mat("BoisVeine", (.05, .02, .01), .6)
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


def lathe(m, profile, loc=(0, 0, 0), n=48):
    """Solide de révolution autour de Z ; profile = [(rayon, hauteur)], rayon 0 = pointe fermée"""
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        if r == 0:
            rings.append([bm.verts.new((0, 0, z))] * n)
        else:
            rings.append([bm.verts.new((math.cos(math.tau * i / n) * r, math.sin(math.tau * i / n) * r, z)) for i in range(n)])
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            face = list(dict.fromkeys((a[i], a[j], b[j], b[i])))
            if len(face) > 2:
                bm.faces.new(face)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return from_bmesh(m, bm, loc)


def from_bmesh(m, bm, loc=(0, 0, 0), smooth=True, bevel=0.0):
    me = bpy.data.meshes.new("Maillage")
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new("Maillage", me)
    bpy.context.collection.objects.link(o)
    o.location = loc
    return finish(o, m, bevel, smooth)


def curve(m, points, depth=.05, extrude=0.0, closed=False, flat=False, res=5, seg=6):
    """Courbe lissée : tube (flat=False) ou plaque pleine aux bords arrondis (flat=True)"""
    c = bpy.data.curves.new("Courbe", "CURVE")
    c.dimensions = "2D" if flat else "3D"
    c.fill_mode = "BOTH" if flat else "FULL"
    c.bevel_depth, c.bevel_resolution, c.extrude, c.resolution_u = depth, res if flat else 3, extrude, seg
    c.use_fill_caps = not flat
    s = c.splines.new("BEZIER")
    s.bezier_points.add(len(points) - 1)
    for p, co in zip(s.bezier_points, points):
        p.co = (*co, 0)[:3]
        p.handle_left_type = p.handle_right_type = "AUTO"
    s.use_cyclic_u = closed
    o = bpy.data.objects.new("Courbe", c)
    bpy.context.collection.objects.link(o)
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.convert(target="MESH")
    return finish(bpy.context.object, m)


def plate(m, points, z0, z1, bevel=.02):
    """Polygone extrudé"""
    bm = bmesh.new()
    face = bm.faces.new([bm.verts.new((x, y, z0)) for x, y in points])
    top = bmesh.ops.extrude_face_region(bm, geom=[face])
    bmesh.ops.translate(bm, vec=(0, 0, z1 - z0), verts=[v for v in top["geom"] if isinstance(v, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return from_bmesh(m, bm, bevel=bevel)


MOVING = []


def moving_part(name, parent, pivot, parts, tilt=0.0):
    """Pièce animée dans Unity : objet à part, dont l'origine est son pivot dans l'objet parent"""
    for p in parts:
        p.location = Vector(p.location) - Vector(pivot)
    o = group(name, pivot, parts)
    o["parent"] = parent
    o.rotation_euler.x = math.radians(tilt)
    MOVING.append(o)


def move(o, loc, angle=0.0):
    o.location = Vector(o.location) + Vector(loc)
    o.rotation_euler.z += math.radians(angle)
    return o


def blob(m, parts, voxel, iterations):
    """Fond plusieurs volumes en une seule surface lisse"""
    o = group("Corps", (0, 0, 0), parts)
    o.modifiers.new("r", "REMESH").mode = "VOXEL"
    o.modifiers["r"].voxel_size = voxel
    s = o.modifiers.new("s", "SMOOTH")
    s.factor, s.iterations = .6, iterations
    d = o.modifiers.new("d", "DECIMATE")
    d.ratio = .45
    return finish(o, m)


RED = mat("Rouge", (.8, .02, .03), .35)
LED = mat("Led", (0, .8, 1), .4, 0, 4)
RUBBER = mat("Caoutchouc", (.03, .03, .035), .8)
CREAM = mat("Creme", (.75, .62, .42), .5)
BRASS = mat("Laiton", (.7, .45, .12), .3, .9)
FLAT_X = (0, math.pi / 2, 0)
FLAT_Y = (math.pi / 2, 0, 0)


# ---------- Table et roue ----------

def build_table():
    rng = random.Random(4)
    parts = [box(WOOD, (0, .7, -.35), (24, 16.6, .6), bevel=.12)]
    for i in range(5):
        y = -5.94 + i * 3.32
        parts.append(box(WOOD2 if i % 2 else WOOD, (0, y, -.03), (23.8, 3.26, .06), bevel=.02))
        # Veines du bois : lignes sombres légèrement ondulées, à fleur du plateau
        for _ in range(9):
            x0, length, yy = rng.uniform(-11.5, 6), rng.uniform(3, 8), y + rng.uniform(-1.3, 1.3)
            x1 = min(11.6, x0 + length)
            pts = [(x0 + (x1 - x0) * k / 4, yy + rng.uniform(-.07, .07), -.004) for k in range(5)]
            parts.append(curve(WOOD3, pts, rng.uniform(.008, .02), seg=3))
    for x in (-10.8, 10.8):
        for y in (-6.6, 8.0):
            parts.append(box(WOOD, (x, y, -4.6), (.8, .8, 8), bevel=.08))
    return group("Table", (0, 0, 0), parts)


def build_wheel_base():
    parts = [
        lathe(DARK, [(0, .06), (3.05, .06), (3.15, .1), (3.2, .18), (3.2, .3), (3.14, .39), (3.04, .43), (2.9, .43), (2.86, .36),
                     (2.5, .36), (2.46, .42), (0, .42)], n=96),
        lathe(GREY, [(2.5, .36), (2.5, .5), (2.54, .56), (2.6, .57), (2.64, .5), (2.64, .36)], n=96),
        lathe(LED, [(2.66, .36), (2.66, .45), (2.7, .48), (2.74, .45), (2.74, .36)], n=96),
        lathe(SILVER, [(2.76, .36), (2.76, .5), (2.79, .53), (2.84, .53), (2.87, .5), (2.87, .36)], n=96),
        lathe(GREY, [(.99, .42), (.99, .58), (.95, .64), (.88, .66), (.84, .62), (.84, .42)], n=64),
        lathe(LED, [(.83, .5), (.83, .6), (.8, .63), (.77, .6), (.77, .5)], n=64),
        lathe(DARK, [(0, .6), (.5, .59), (.72, .56), (.76, .5), (.76, .42)], n=64),
    ]
    for k in range(60):  # tranche moletée
        a = math.tau * k / 60
        parts.append(box(GREY, (math.cos(a) * 3.2, math.sin(a) * 3.2, .23), (.06, .12, .17), (0, 0, a), bevel=.015))
    for k in range(4):  # vis cruciformes et patins
        a = math.radians(45 + 90 * k)
        x, y = math.cos(a) * 2.99, math.sin(a) * 2.99
        parts += [lathe(SILVER, [(.1, .42), (.1, .46), (.07, .48), (0, .48)], (x, y, 0), 20),
                  box(DARK, (x, y, .482), (.12, .025, .008), (0, 0, a), bevel=0), box(DARK, (x, y, .482), (.025, .12, .008), (0, 0, a), bevel=0),
                  cyl(RUBBER, (math.cos(a) * 2.6, math.sin(a) * 2.6, .035), .28, .07, bevel=.02)]
        # Séparateurs entre les quadrants
        parts.append(box(GREY, (math.cos(a) * 1.75, math.sin(a) * 1.75, .46), (1.3, .05, .1), (0, 0, a), bevel=.015))
    return group("SocleRoue", (0, 0, 0), parts)


def build_pads():
    half = 45 - ARC_GAP / 2
    pads = []
    for i, color in enumerate(PAD_COLORS):
        m = mat(f"Bouton{i}", color, .22, 0, .25)
        # Origine au centre du slot, comme NeonArc : le centre de la roue est en (0, -SLOT_RADIUS)
        offset = (0, -SLOT_RADIUS)
        o = group(f"Bouton{i}", (0, 0, 0), [
            sector(m, ARC_IN, ARC_OUT, 90 - half, half * 2, .42, .68, 32, .06, offset),
            sector(m, ARC_IN + .13, ARC_OUT - .13, 90 - half + 5, half * 2 - 10, .6, .8, 32, .09, offset)])
        a = math.radians(90 - 90 * i)
        o.location = (math.cos(a) * SLOT_RADIUS, math.sin(a) * SLOT_RADIUS, 0)
        o.rotation_euler.z = math.radians(-90 * i)
        pads.append(o)
    return pads


# ---------- Objets MMI ----------

def build_duck():
    body = blob(YELLOW, [
        ball(YELLOW, (-.05, 0, .72), (1.25, .95, .72)), ball(YELLOW, (.45, 0, .85), (.75, .8, .7)),
        ball(YELLOW, (.62, 0, 1.3), (.46, .46, .5)),
        ball(YELLOW, (-1.0, 0, 1.0), (.5, .5, .4), (0, math.radians(35), 0)),
        cyl(YELLOW, (-1.38, 0, 1.28), .3, .75, (0, math.radians(-42), 0), r2=.1, bevel=0, n=20)], .05, 9)
    for v in body.data.vertices:  # fond plat pour que le canard repose sur la table
        v.co.z = max(v.co.z, .02)
    parts = [body]
    head = [blob(YELLOW, [ball(YELLOW, (.75, 0, 1.95), (.68, .66, .66)), ball(YELLOW, (.66, 0, 1.5), (.43, .43, .4)),
                          ball(YELLOW, (1.0, .25, 1.76), (.36, .32, .3)), ball(YELLOW, (1.0, -.25, 1.76), (.36, .32, .3))], .05, 9)]
    for s in (1, -1):
        # Aile en trois plumes
        for k, (x, z, w) in enumerate(((-.05, .98, .68), (-.22, .84, .6), (-.36, .7, .5))):
            parts.append(ball(YELLOW, (x, (.84 - .02 * k) * s, z), (w, .17, .2), (0, math.radians(16), math.radians(6 * s))))
        head += [ball(WHITE, (1.2, .34 * s, 2.14), (.15, .15, .19), (0, 0, math.radians(20 * s))),
                  ball(DARK, (1.3, .37 * s, 2.14), (.075, .085, .115)),
                  ball(WHITE, (1.365, .35 * s, 2.2), (.025, .03, .035)),
                  ball(ORANGE, (1.62, .09 * s, 1.915), (.03, .02, .012))]
    # Bec : deux demi-spatules relevées au bout
    head.append(blob(ORANGE, [ball(ORANGE, (1.42, 0, 1.84), (.36, .33, .1), (0, math.radians(4), 0)),
                               ball(ORANGE, (1.72, 0, 1.87), (.17, .26, .065), (0, math.radians(-14), 0))], .03, 5))
    head.append(ball(ORANGE, (1.42, 0, 1.71), (.3, .25, .07), (0, math.radians(6), 0)))
    head.append(ball(RED, (1.4, 0, 1.775), (.26, .22, .035)))
    for k, (x, tilt) in enumerate(((.7, -25), (.82, 5), (.95, 35))):  # houppette
        head.append(cyl(YELLOW, (x - .1, 0, 2.66), .07, .3, (0, math.radians(tilt - 30), 0), r2=.015, bevel=0, n=12))
    moving_part("CanardTete", "Canard", (.66, 0, 1.4), head)
    return group("Canard", (-6.5, 2.1, 0), parts, -28)


def build_laptop():
    parts = [box(SILVER, (0, 0, .12), (6.4, 3.3, .15), bevel=.06), box(DARK, (0, .42, .193), (5.7, 1.9, .015), bevel=0),
             box(GREY, (0, -1.08, .197), (1.8, .88, .012), bevel=.005)]
    for x in (-2.8, 2.8):
        for y in (-1.3, 1.3):
            parts.append(cyl(RUBBER, (x, y, .025), .14, .05, n=16, bevel=.01))
    # Clavier décalé d'une rangée à l'autre, avec barre d'espace
    rows = [(14, .36, 0), (13, .36, .12), (12, .36, .2), (11, .36, .3)]
    for r, (count, w, shift) in enumerate(rows):
        for k in range(count):
            parts.append(box(GREY, (-2.6 + shift + k * .4, 1.15 - r * .36, .215), (w, .3, .05), bevel=.015))
    for x, w in ((-2.45, .65), (-1.75, .6), (0, 2.6), (1.75, .6), (2.45, .65)):
        parts.append(box(GREY, (x, -.31, .215), (w, .3, .05), bevel=.015))
    for k in range(3):  # ports latéraux
        parts.append(box(DARK, (-3.2, .9 - k * .5, .12), (.03, .28, .06), bevel=0))
    parts.append(cyl(LED, (2.95, -1.45, .2), .03, .02, n=12, bevel=0))
    for x in (-2, 2):
        parts.append(cyl(GREY, (x, 1.6, .2), .09, 1.0, FLAT_X, n=20))

    lid = [box(SILVER, (0, 0, 2.05), (6.4, .13, 4.0), bevel=.06), box(DARK, (0, -.062, 2.06), (6.16, .02, 3.76), bevel=.005),
           box(SCREEN, (0, -.075, 2.08), (5.9, .01, 3.45), bevel=0), cyl(GLASS, (0, -.08, 3.87), .04, .02, FLAT_Y, n=14, bevel=0)]
    flat = lambda m, x, z, w, h: lid.append(box(m, (x, -.085, z), (w, .008, h), bevel=0))
    flat(mat("EditeurBarre", (.05, .06, .14), .4, 0, .4), -2.75, 2.08, .4, 3.45)
    flat(mat("EditeurOnglets", (.08, .09, .2), .4, 0, .4), .2, 3.68, 5.5, .25)
    flat(VIOLET, 0, .41, 5.9, .12)
    for k, m in enumerate((WHITE, GREY, GREY, GREY)):
        flat(m, -2.75, 3.4 - k * .42, .18, .18)
    code = [mat("CodeCyan", (0, .75, 1), .4, 0, 1.6), mat("CodeRose", (1, .1, .5), .4, 0, 1.6),
            mat("CodeVert", (.1, 1, .45), .4, 0, 1.6), mat("CodeJaune", (1, .75, .1), .4, 0, 1.6)]
    rng = random.Random(11)
    for k in range(15):
        z = 3.4 - k * .19
        flat(GREY, -2.4, z, .1, .06)
        x = -2.15 + [0, .3, .6, .6, .9, .9, .6, .3, 0, 0, .3, .6, .6, .3, 0][k]
        for _ in range(rng.randint(1, 3)):
            w = rng.uniform(.25, .95)
            flat(rng.choice(code), x + w / 2, z, w, .075)
            x += w + .12
    flat(mat("ApercuFond", (.03, .04, .09), .4, 0, .4), 2.05, 1.95, 1.5, 2.7)
    for k, c in enumerate(PAD_COLORS):  # aperçu : la roue du jeu
        a = math.radians(90 - 90 * k)
        lid.append(box(mat(f"Apercu{k}", c, .4, 0, 1.1), (2.05 + math.cos(a) * .36, -.09, 2.1 + math.sin(a) * .36), (.34, .008, .34),
                       (0, math.radians(45), 0), bevel=0))
    # Autocollants au dos de l'écran
    lid += [cyl(YELLOW, (-1.6, .07, 2.6), .45, .02, FLAT_Y, bevel=0), cyl(PINK, (1.3, .07, 1.7), .4, .02, FLAT_Y, bevel=0, n=6)]
    screen = group("EcranPC", (0, 1.6, .2), lid)
    screen.rotation_euler.x = math.radians(-18)
    apply(screen)
    cover = box(SCREEN, (0, 0, 1.45), (3.7, .004, 2.9), bevel=0)
    tilt = math.radians(-18)
    base = Vector((-.45, 1.6 - .094 * math.cos(tilt) - .56 * math.sin(tilt), .2 + .56 * math.cos(tilt) - .094 * math.sin(tilt)))
    moving_part("CacheCode", "Ordinateur", (0, 0, 0), [cover], -18)
    MOVING[-1].location = base
    return group("Ordinateur", (0, 7.1, 0), parts + [screen])


def build_headphones():
    arc = lambda r, z: [(math.cos(math.radians(a)) * r, math.sin(math.radians(a)) * r * 1.08 + .25, z) for a in range(0, 181, 20)]
    band = curve(DARK, arc(1.28, .68), .13, seg=8)
    pad = curve(VIOLET, arc(1.16, .68)[2:-2], .13, seg=8)
    parts = [band, pad]
    for s in (1, -1):
        parts += [rod(SILVER, (1.28 * s, .45, .68), (1.28 * s, -.15, .68), .07),
                  box(GREY, (1.28 * s, .15, .68), (.2, .3, .34), bevel=.06),
                  curve(SILVER, [(1.3 * s, .02, .68), (1.36 * s, -.2, 1.28), (1.3 * s, -.5, 1.32)], .05),
                  curve(SILVER, [(1.3 * s, .02, .68), (1.36 * s, -.2, .1), (1.3 * s, -.5, .08)], .05)]
        cup = [lathe(DARK, [(0, .34), (.42, .33), (.56, .27), (.64, .14), (.66, 0), (.64, -.08), (0, -.08)]),
               lathe(mat("CasqueLed", (.45, .2, 1), .4, 0, 1.2), [(.4, .335), (.4, .37), (.36, .39), (.32, .37), (.32, .335)]),
               cyl(SILVER, (0, 0, .35), .22, .04, bevel=.015),
               torus(RUBBER, (0, 0, -.18), .46, .18, n=40), cyl(GREY, (0, 0, -.1), .4, .06, bevel=0)]
        for k in range(8):
            a = math.tau * k / 8
            cup.append(cyl(DARK, (math.cos(a) * .2, math.sin(a) * .2, -.135), .035, .02, n=10, bevel=0))
        c = group("Oreillette", (1.14 * s, -.5, .68), cup)
        c.rotation_euler = (0, math.radians(90 * s), 0)
        apply(c)
        parts.append(c)
    parts.append(curve(RUBBER, [(-1.14, -1.08, .5), (-1.1, -1.35, .1), (-.9, -1.6, .05), (-.3, -1.35, .05), (.2, -1.9, .05), (1.1, -1.6, .05)], .045))
    parts.append(cyl(BRASS, (1.28, -1.55, .06), .05, .35, (FLAT_X[0], FLAT_X[1], math.radians(18)), n=14))
    return group("Casque", (-9.6, 5.4, 0), parts, 12)


def build_camera():
    parts = [box(RUBBER, (0, 0, .85), (3.0, .95, 1.2), bevel=.1), box(DARK, (0, 0, .2), (3.0, .98, .35), bevel=.1),
             box(SILVER, (0, 0, 1.6), (3.0, .98, .38), bevel=.1),
             plate(SILVER, [(-.75, 0), (.75, 0), (.5, .55), (-.5, .55)], -.45, .45, .07)]
    prism = parts[-1]
    prism.rotation_euler.x = math.pi / 2
    apply(prism)
    move(prism, (0, 0, 1.74))
    parts += [box(DARK, (0, .05, 2.3), (.5, .5, .06), bevel=.015), box(SILVER, (-.2, .05, 2.36), (.06, .5, .08), bevel=0),
              box(SILVER, (.2, .05, 2.36), (.06, .5, .08), bevel=0), box(GLASS, (0, .48, 2.0), (.5, .06, .28), bevel=.02),
              box(DARK, (0, .49, .9), (1.7, .05, 1.05), bevel=.02), box(SCREEN, (0, .52, .9), (1.5, .02, .9), bevel=0),
              box(GREY, (-1.2, -.5, .85), (.45, .3, 1.15), bevel=.13),
              cyl(GLASS, (.85, -.49, 1.6), .1, .06, FLAT_Y, n=18, bevel=0), cyl(RED, (-.85, -.49, 1.6), .06, .06, FLAT_Y, n=14, bevel=0)]
    # Objectif : profil tourné, bagues crantées, lentilles emboîtées
    lens = [lathe(DARK, [(0, 0), (.84, 0), (.84, .14), (.76, .18), (.76, .4), (.8, .44), (.8, .78), (.74, .82), (.74, 1.0),
                         (.8, 1.04), (.8, 1.2), (.7, 1.22), (.62, 1.08), (0, 1.04)]),
            lathe(SILVER, [(.85, .02), (.87, .06), (.85, .1), (.83, .06)]), lathe(RED, [(.805, 1.08), (.83, 1.11), (.805, 1.14), (.79, 1.11)]),
            lathe(GLASS, [(.6, 1.08), (.45, 1.15), (.25, 1.19), (0, 1.2)])]
    for k in range(36):
        a = math.tau * k / 36
        lens.append(box(RUBBER, (math.cos(a) * .81, math.sin(a) * .81, .61), (.05, .08, .3), (0, 0, a), bevel=0))
    lens.append(box(WHITE, (0, .77, .3), (.04, .03, .12), bevel=0))
    lens = group("Objectif", (.1, -.45, .9), lens)
    lens.rotation_euler.x = math.pi / 2
    apply(lens)
    parts.append(lens)
    for x, r in ((1.05, .3), (-.95, .22)):  # molettes
        parts.append(cyl(DARK, (x, 0, 1.87), r, .2, n=32))
        for k in range(20):
            a = math.tau * k / 20
            parts.append(box(GREY, (x + math.cos(a) * r, math.sin(a) * r, 1.87), (.03, .04, .15), (0, 0, a), bevel=0))
    parts += [cyl(SILVER, (-1.3, -.2, 1.84), .13, .14, n=24), cyl(RED, (-1.3, -.2, 1.92), .07, .06, n=20)]
    # Dragonne
    for s in (1, -1):
        parts.append(torus(SILVER, (1.55 * s, 0, 1.55), .1, .03, FLAT_Y, n=20))
    parts.append(curve(RUBBER, [(1.6, 0, 1.5), (2.0, .3, .6), (1.7, 1.0, .07), (.3, 1.35, .07), (-1.3, 1.1, .07), (-2.0, .4, .5), (-1.6, 0, 1.5)], .08))
    return group("AppareilPhoto", (9.2, 5.5, 0), parts, -22)


def build_mug():
    parts = [
        # Soucoupe
        lathe(WHITE, [(0, .05), (.7, .05), (.75, .0), (.85, .0), (.9, .07), (1.35, .2), (1.5, .28), (1.48, .33), (1.3, .27), (.9, .15), (0, .14)]),
        lathe(PINK, [(1.42, .285), (1.45, .33), (1.4, .33), (1.36, .285)]),
        # Tasse : paroi épaisse, lèvre arrondie, pied
        lathe(PINK, [(0, .16), (.5, .16), (.54, .12), (.6, .12), (.64, .2), (.78, .45), (.84, .8), (.86, 1.55), (.87, 1.72), (.84, 1.77),
                     (.79, 1.76), (.77, 1.7), (.76, .8), (.66, .4), (0, .32)]),
        lathe(WHITE, [(.852, .95), (.866, 1.0), (.872, 1.15), (.866, 1.2), (.85, 1.15)]),
        lathe(COFFEE, [(0, 1.5), (.6, 1.5), (.77, 1.52)]),
        lathe(CREAM, [(.77, 1.525), (.72, 1.545), (.66, 1.525), (.64, 1.505)]),
        curve(PINK, [(-.82, 0, 1.45), (-1.15, 0, 1.5), (-1.38, 0, 1.2), (-1.28, 0, .8), (-.8, 0, .6)], .1),
    ]
    spiral = [(math.cos(k * .7) * (.04 + k * .035), math.sin(k * .7) * (.04 + k * .035), 1.502) for k in range(15)]
    parts.append(curve(CREAM, spiral, .018))
    # Cuillère posée sur la soucoupe
    parts += [ball(SILVER, (.55, -1.12, .3), (.24, .15, .05), (0, 0, math.radians(15))),
              curve(SILVER, [(.75, -1.07, .31), (1.2, -.95, .36), (1.75, -.8, .42)], .04)]
    return group("Tasse", (-6.3, -2.1, 0), parts, 30)


def build_tablet():
    parts = [box(DARK, (0, 0, .11), (5.0, 3.0, .18), bevel=.08), box(GREY, (.35, 0, .197), (3.9, 2.6, .012), bevel=.004)]
    for sx in (-1, 1):
        for sy in (-1, 1):  # repères de la zone active
            x, y = .35 + 1.75 * sx, 1.1 * sy
            parts += [box(WHITE, (x - .1 * sx, y, .206), (.24, .025, .006), bevel=0), box(WHITE, (x, y - .1 * sy, .206), (.025, .24, .006), bevel=0)]
    for k in range(3):
        parts += [box(GREY, (-2.05, 1.05 - k * .3, .21), (.4, .22, .05), bevel=.02), box(GREY, (-2.05, -.45 - k * .3, .21), (.4, .22, .05), bevel=.02)]
    parts += [torus(SILVER, (-2.05, 0, .21), .19, .035, n=32), cyl(LED, (-2.05, 0, .205), .06, .03, n=16, bevel=0)]
    for x in (-2.2, 2.2):
        for y in (-1.2, 1.2):
            parts.append(cyl(RUBBER, (x, y, .015), .13, .03, n=14, bevel=0))
    # Croquis du canard sur la surface
    ink = mat("Encre", (.1, .9, 1), .4, 0, 1.2)
    z = .208
    sketch = [[(-.9, -.1), (-.75, -.5), (-.2, -.7), (.4, -.6), (.65, -.2), (.45, .05), (.5, .3), (.35, .62), (.0, .6), (-.12, .3), (.0, .02), (-.5, .0), (-.9, -.1)],
              [(.48, .35), (.75, .3), (.5, .2)], [(-.45, -.25), (-.1, -.42), (.2, -.25)]]
    for line in sketch:
        parts.append(curve(ink, [(x, y, z) for x, y in line], .015, seg=5))
    parts.append(cyl(ink, (.25, .4, z), .04, .012, n=14, bevel=0))
    parts.append(curve(RUBBER, [(-1.6, 1.5, .1), (-1.7, 1.75, .06), (-2.4, 1.85, .05)], .05))
    # Stylet : corps galbé, bouton double, pointe
    pen = [lathe(WHITE, [(0, 0), (.03, 0), (.04, .12), (.1, .35), (.125, .7), (.12, 1.4), (.1, 2.2), (.08, 2.5), (0, 2.55)], n=24),
           lathe(DARK, [(.0, -.06), (.025, -.04), (.035, .02), (.04, .1)], n=16), lathe(VIOLET, [(.126, .62), (.132, .66), (.132, .76), (.126, .8)], n=24),
           box(GREY, (0, .115, 1.05), (.08, .06, .45), bevel=.02), lathe(GREY, [(.095, 2.28), (.1, 2.3), (.092, 2.45), (.085, 2.46)], n=24)]
    pen = group("Stylet", (.6, -.95, .33), pen)
    pen.rotation_euler = (math.radians(-90), 0, math.radians(-38))
    apply(pen)
    parts.append(pen)
    return group("TabletteGraphique", (-9.1, -5.75, 0), parts, 8)


def build_gamepad():
    half = [(0, .78), (.6, .8), (1.15, .92), (1.65, .78), (1.95, .25), (2.12, -.45), (2.05, -1.05), (1.72, -1.28), (1.42, -1.0), (1.1, -.52), (.55, -.4), (0, -.4)]
    outline = half + [(-x, y) for x, y in half[-2:0:-1]]
    body = curve(WHITE, outline, .26, .1, closed=True, flat=True, res=6)
    move(body, (0, 0, .38))
    # Coque inférieure sombre, visible sur la tranche
    under = curve(DARK, [(x * .99, y * .99) for x, y in outline], .2, .06, closed=True, flat=True, res=4)
    move(under, (0, 0, .27))
    parts = [body, under]
    top = .74
    for s in (1, -1):
        # Gâchettes et boutons de tranche
        parts += [curve(DARK, [(.75 * s, .98, .5), (1.15 * s, 1.14, .52), (1.6 * s, 1.0, .5)], .13),
                  curve(GREY, [(.85 * s, 1.1, .28), (1.18 * s, 1.24, .28), (1.5 * s, 1.12, .28)], .13)]
        # Poignées grainées
        for r in range(5):
            for c in range(4):
                parts.append(cyl(GREY, ((1.62 + c * .12 + (r % 2) * .05) * s, -.5 - r * .12, top), .03, .02, n=8, bevel=0))
        # Stick dans sa cuvette, posé sur la coque
        x, y = .62 * s, -.08
        parts += [lathe(GREY, [(.36, top - .02), (.36, top + .02), (.32, top + .04), (.28, top + .01), (.27, top - .02)], (x, y, 0), 32),
                  lathe(DARK, [(.28, top - .005), (.2, top + .04), (.1, top + .07), (.09, top + .22), (.2, top + .24), (.25, top + .28),
                               (.25, top + .33), (.21, top + .36), (.15, top + .33), (0, top + .31)], (x, y, 0), 32)]
        # Socle rond des boutons et de la croix
        parts.append(lathe(GREY, [(.56, top - .02), (.55, top + .012), (.5, top + .02), (0, top + .01)], (1.42 * s, .27, 0), 40))
    for (dx, dy), m in zip([(0, .3), (.3, 0), (0, -.3), (-.3, 0)], [TEAL, RED, BLUE, YELLOW]):
        parts.append(lathe(m, [(.14, top), (.14, top + .1), (.12, top + .13), (.06, top + .15), (0, top + .155)], (1.42 + dx, .27 + dy, 0), 24))
    # Croix directionnelle en une pièce, avec flèches
    c, a, b = (-1.42, .27), .12, .38
    cross = [(-a, b), (a, b), (a, a), (b, a), (b, -a), (a, -a), (a, -b), (-a, -b), (-a, -a), (-b, -a), (-b, a), (-a, a)]
    parts.append(plate(DARK, [(c[0] + x, c[1] + y) for x, y in cross], top, top + .13, .03))
    for k in range(4):
        t = math.radians(90 * k)
        tri = [(math.cos(t + q) * r + c[0] + math.cos(t) * .27, math.sin(t + q) * r + c[1] + math.sin(t) * .27) for q, r in ((0, .06), (2.2, .06), (-2.2, .06))]
        parts.append(plate(GREY, tri, top + .125, top + .14, 0))
    # Centre : pavé tactile, menu, bouton lumineux
    parts += [box(GREY, (0, .5, top), (.85, .38, .05), bevel=.02), lathe(LED, [(.13, top - .01), (.13, top + .02), (.1, top + .03), (.09, top)], (0, .08, 0), 28),
              lathe(DARK, [(.09, top - .01), (.09, top + .015), (0, top + .02)], (0, .08, 0), 24)]
    for s in (1, -1):
        parts.append(box(DARK, (.6 * s, .52, top + .01), (.09, .22, .05), (0, 0, math.radians(8 * s)), bevel=.02))
    for k in range(5):
        parts.append(cyl(DARK, (-.16 + k * .08, -.28, top), .02, .015, n=8, bevel=0))
    return group("Manette", (0, -5.5, 0), parts, -6)


def build_clap():
    parts = [box(DARK, (0, -.35, .1), (2.9, 2.2, .16), bevel=.04)]
    line = lambda x, y, w, h: parts.append(box(WHITE, (x, y, .184), (w, h, .012), bevel=0))
    for y in (.62, .1, -.42, -.94, -1.32):
        line(0, y, 2.66, .03)
    for x in (-1.33, 1.33):
        line(x, -.35, .03, 1.97)
    for x, y, h in ((-.45, .36, .5), (.45, .36, .5), (.1, -1.13, .36)):
        line(x, y, .03, h)
    chalk = mat("Craie", (.8, .85, .9), .8)
    # Écriture à la craie
    for x, y, w in ((-1.2, .34, .5), (-.28, .34, .45), (.62, .34, .5), (-1.2, -.16, 1.5), (-1.2, -.68, 1.1), (-1.2, -1.13, .9), (.3, -1.13, .8)):
        pts = [(x + w * k / 8, y + (.09 if k % 2 else -.09) * (.5 + .5 * ((k * 7) % 3) / 2), .19) for k in range(9)]
        parts.append(curve(chalk, pts, .016, seg=3))

    def arm(y, angle):
        a = [box(DARK, (1.4, 0, 0), (2.9, .4, .18), bevel=.03)]
        for k in range(5):
            x = .08 + k * .58
            a.append(plate(WHITE, [(x, -.19), (x + .27, -.19), (x + .42, .19), (x + .15, .19)], .086, .1, 0))
        o = group("Bras", (-1.4, y, .13), a, angle)
        apply(o)
        return o

    parts.append(arm(.95, 0))
    moving_part("ClapBras", "Clap", (-1.4, 1.0, .13), [arm(1.0, 0)])
    # Charnière
    parts += [box(SILVER, (-1.3, .95, .235), (.4, .42, .03), bevel=.01), cyl(SILVER, (-1.36, .98, .27), .13, .1, n=24),
              cyl(DARK, (-1.36, .98, .325), .05, .02, n=6, bevel=0)]
    for x in (-1.22, 1.22):
        parts.append(cyl(SILVER, (x, -1.35, .185), .05, .03, n=14))
    return group("Clap", (10.0, .2, 0), parts, -10)


def build_swatches():
    colors = [(.9, .08, .2), (1, .35, .03), (1, .75, .05), (.2, .7, .15), (.02, .6, .55), (.05, .35, .9), (.3, .15, .8), (.85, .1, .5)]
    parts = []
    for k, c in enumerate(colors):
        blade = [box(WHITE, (0, 1.4, 0), (.82, 3.2, .035), bevel=.008)]
        for row in range(4):  # dégradé de quatre teintes par lame
            tint = tuple(v + (1 - v) * row * .2 for v in c)
            blade += [box(mat(f"Nuance{k}_{row}", tint, .5), (0, 2.62 - row * .62, .02), (.74, .42, .012), bevel=0),
                      box(GREY, (-.12, 2.35 - row * .62, .02), (.4, .035, .008), bevel=0),
                      box(GREY, (-.2, 2.29 - row * .62, .02), (.24, .025, .008), bevel=0)]
        o = group("Lame", (0, 0, .05 + k * .05), blade, 66 - k * 13)
        apply(o)
        parts.append(o)
    parts += [lathe(BRASS, [(.15, .4), (.16, .44), (.14, .48), (.08, .49), (.07, .45), (0, .45)], n=24), cyl(BRASS, (0, 0, .25), .07, .45, n=16)]
    # Chaînette à billes
    for k in range(9):
        a = math.radians(-160 + k * 22)
        parts.append(ball(BRASS, (math.cos(a) * .42, -.42 + math.sin(a) * .34, .1), (.045, .045, .045)))
    return group("Nuancier", (7.2, -4.2, 0), parts)


def build_lamp():
    parts = [lathe(GREY, [(0, .02), (.98, .02), (1.02, .08), (1.0, .2), (.9, .27), (.3, .3), (.24, .36), (.22, .55), (0, .56)]),
             lathe(RUBBER, [(1.0, 0), (1.04, .03), (1.0, .06)]), cyl(ORANGE, (.55, -.4, .31), .13, .1, n=24), cyl(LED, (.55, -.4, .37), .04, .02, n=12, bevel=0)]
    elbow, head = Vector((-.55, .5, 2.5)), Vector((.85, .2, 4.1))
    for off in (.1, -.1):  # bras doubles
        d = Vector((0, off, 0))
        parts += [rod(SILVER, Vector((0, 0, .5)) + d, elbow + d, .05), rod(SILVER, elbow + d, head + d, .05)]
    for p in (Vector((0, 0, .52)), elbow, head):
        parts += [cyl(DARK, p, .17, .42, FLAT_Y, n=24), cyl(BRASS, p + Vector((0, -.23, 0)), .09, .06, FLAT_Y, n=6)]

    def spring(a, b, turns=11, r=.085):
        d = b - a
        q = d.to_track_quat("Z", "Y")
        n = turns * 6
        return curve(SILVER, [tuple(a + q @ Vector((math.cos(k * math.tau / 6) * r, math.sin(k * math.tau / 6) * r, d.length * k / n))) for k in range(n + 1)], .018, seg=1)

    parts += [spring(Vector((-.05, 0, .8)), Vector((-.3, .3, 1.6))), spring(elbow + Vector((.25, -.05, .28)), elbow + Vector((.85, -.18, .97)))]
    # Abat-jour à paroi épaisse, intérieur clair
    shade = [lathe(ORANGE, [(0, .62), (.16, .62), (.2, .55), (.22, .4), (.3, .3), (.5, .1), (.82, -.4), (.95, -.5), (.97, -.53), (.94, -.55)]),
             lathe(WHITE, [(.94, -.55), (.92, -.5), (.78, -.4), (.46, .08), (.2, .25), (0, .28)]),
             lathe(SILVER, [(.23, .4), (.26, .42), (.26, .48), (.22, .5)]),
             ball(mat("Ampoule", (1, .75, .4), .3, 0, 6), (0, 0, -.12), (.27, .27, .3)), cyl(BRASS, (0, 0, .16), .14, .22, n=20)]
    for k in range(10):
        a = math.tau * k / 10
        shade.append(box(DARK, (math.cos(a) * .235, math.sin(a) * .235, .47), (.02, .05, .12), (0, 0, a), bevel=0))
    s = group("AbatJour", head + Vector((.2, -.02, -.25)), shade)
    s.rotation_euler = (math.radians(6), math.radians(-28), 0)
    apply(s)
    parts.append(s)
    parts.append(curve(RUBBER, [(-.9, .1, .08), (-1.15, .5, .05), (-.9, 1.1, .05), (-1.2, 1.6, .05)], .05))
    return group("Lampe", (-10.2, .3, 0), parts)


def build_notes():
    parts = []

    def note(m, x, y, z, angle, curl, thick=.0):
        """Feuille dont le bas se soulève, avec une écriture qui épouse la courbure"""
        n, size = 10, 1.5
        bend = lambda v: curl * max(0, .5 - v) ** 2 * 4
        bm = bmesh.new()
        for h, top in ((.03, True), (.015, False)):  # recto et verso
            grid = [[bm.verts.new(((i / n - .5) * size, (j / n - .5) * size, h + bend(j / n))) for i in range(n + 1)] for j in range(n + 1)]
            for j in range(n):
                for i in range(n):
                    quad = (grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i])
                    bm.faces.new(quad if top else quad[::-1])
        items = [from_bmesh(m, bm)]
        if thick:
            items.append(box(m, (0, 0, -thick / 2 + .01), (size, size, thick), bevel=0))
        for k in range(3):
            v = .72 - k * .2
            pts = [(-.52 + q * .12, (v - .5) * size + (.04 if q % 2 else -.04), .065 + bend(v)) for q in range(9 - k * 2)]
            items.append(curve(DARK, pts, .014, seg=3))
        items.append(box(m, (0, .6, .036), (size, .25, .006), bevel=0))
        o = group("Note", (x, y, z + thick), items, angle)
        apply(o)
        parts.append(o)

    note(YELLOW, -.9, .0, 0, 6, .28, .22)
    note(PINK, .9, -.15, 0, -9, .35)
    note(TEAL, .05, 1.75, 0, 14, .4)
    # Crayon
    pencil = [cyl(ORANGE, (0, 0, 1.0), .085, 1.7, n=6, bevel=0), cyl(CREAM, (0, 0, .03), .02, .26, n=6, r2=.085, bevel=0),
              cyl(DARK, (0, 0, -.1), .004, .06, n=6, r2=.022, bevel=0), cyl(SILVER, (0, 0, 1.93), .09, .18, n=20, bevel=.015), cyl(PINK, (0, 0, 2.08), .08, .18, n=20)]
    p = group("Crayon", (1.5, .75, .09), pencil)
    p.rotation_euler = (math.radians(90), 0, math.radians(15))
    apply(p)
    parts.append(p)
    return group("PostIt", (9.4, -5.7, 0), parts)


# ---------- Aperçus ----------

def look(cam, pos, target):
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def render(folder, objects):
    os.makedirs(folder, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 64
    sc.view_settings.view_transform = "Standard"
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
    # Gros plans de contrôle
    for o in objects:
        if o.name.startswith("Bouton") or o.name == "Table" or o in MOVING:
            continue
        box_ = [o.matrix_world @ Vector(c) for c in o.bound_box]
        center = sum(box_, Vector()) / 8
        size = max((c - center).length for c in box_)
        shots["zoom_" + o.name] = (tuple(center + Vector((.25, -.85, .8)).normalized() * size * 2.9), tuple(center))
    if option("--only"):
        wanted = ARGS[ARGS.index("--only") + 1].split(",")
        shots = {k: v for k, v in shots.items() if k in wanted}
    for name, (pos, target) in shots.items():
        look(cam, pos, target)
        sc.render.filepath = os.path.join(folder, name + ".png")
        bpy.ops.render.render(write_still=True)


def export(folder, objects):
    os.makedirs(folder, exist_ok=True)
    for o in objects:
        parent, o.parent = o.parent, None
        loc, rot = o.location.copy(), o.rotation_euler.copy()
        o.location, o.rotation_euler = (0, 0, 0), (0, 0, 0)
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.ops.export_scene.fbx(filepath=os.path.join(folder, o.name + ".fbx"), use_selection=True,
                                 apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, mesh_smooth_type="FACE")
        o.location, o.rotation_euler, o.parent = loc, rot, parent


def export_layout(folder, objects):
    """Place des objets et matériaux, lus par Simon3DSceneBuilder dans Unity"""
    materials = []
    for m in {slot.material.name: slot.material for o in objects for slot in o.material_slots}.values():
        p = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        materials.append({"name": m.name, "color": list(p.inputs["Base Color"].default_value)[:3],
                          "roughness": p.inputs["Roughness"].default_value, "metallic": p.inputs["Metallic"].default_value,
                          "emission": p.inputs["Emission Strength"].default_value})
    places = [{"name": o.name, "position": list(o.location), "angle": math.degrees(o.rotation_euler.z),
               "tilt": math.degrees(o.rotation_euler.x), "parent": o.get("parent", "")} for o in objects]
    with open(os.path.join(folder, "layout.json"), "w", encoding="utf-8") as f:
        json.dump({"objects": places, "materials": materials}, f, indent=1)


def main():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    objects = [f() for f in (build_table, build_wheel_base, build_duck, build_laptop, build_headphones, build_camera, build_mug,
                             build_tablet, build_gamepad, build_clap, build_swatches, build_lamp, build_notes)]
    objects += build_pads()
    for o in MOVING:
        o.parent = bpy.data.objects[o["parent"]]
    if "ClapBras" in bpy.data.objects:
        bpy.data.objects["ClapBras"].rotation_euler.z = math.radians(17)
    objects += MOVING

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
        export_layout(option("--export"), objects)
    if option("--render"):
        bpy.context.view_layer.update()
        render(option("--render"), objects)


main()
