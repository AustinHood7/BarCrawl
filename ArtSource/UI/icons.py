"""HUD icons, painted like the bar's props. 256 px, cut out.  python3 ArtSource/UI/icons.py [names]"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from crew import *
DIR = OUT / 'Icons'

def lathe(prof, mat, n=28, at=(0, 0, 0)):
    """Turned shape: (radius, height) pairs from the bottom up."""
    import bmesh; bm = bmesh.new(); rings = []
    for r, z in prof: rings.append([bm.verts.new((r * math.cos(6.2832 * i / n), r * math.sin(6.2832 * i / n), z)) for i in range(n)])
    for a, b in zip(rings, rings[1:]):
        for i in range(n): bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bm.faces.new(rings[-1]); bm.faces.new(rings[0][::-1]); me = bpy.data.meshes.new('l'); bm.to_mesh(me); me.materials.append(mat); o = bpy.data.objects.new('l', me); bpy.context.collection.objects.link(o)
    o.location = at; bpy.context.view_layer.objects.active = o; o.select_set(True); bpy.ops.object.shade_smooth_by_angle(angle=.6); o.select_set(False); return o
def flat(pts, d, mat, y=0, bev=.03): 
    cu = bpy.data.curves.new('f', 'CURVE'); cu.dimensions = '2D'; cu.fill_mode = 'BOTH'; cu.extrude = d / 2; cu.bevel_depth = bev; cu.bevel_resolution = 2; sp = cu.splines.new('POLY'); sp.points.add(len(pts) - 1); sp.use_cyclic_u = True
    for p, (a, b) in zip(sp.points, pts): p.co = (a, b, 0, 1)
    o = bpy.data.objects.new('f', cu); bpy.context.collection.objects.link(o); o.rotation_euler = (math.pi / 2, 0, 0); o.location.y = y; cu.materials.append(mat); return o
def P(name, c, patch=.35, rough=.55, scale=1.3): return painted(name, c, False, rough, patch, scale)
def ball(r, at, m, sz=1): bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=14, radius=r, location=at); o = bpy.context.object; o.scale.z = sz; o.data.materials.append(m); bpy.ops.object.shade_smooth(); return o
def tilt(deg, x=0): 
    e = bpy.data.objects.new('t', None); bpy.context.collection.objects.link(e)
    for o in list(bpy.data.objects):
        if o.parent is None and o.type in ('MESH', 'CURVE'): o.parent = e
    e.rotation_euler = (math.radians(x), math.radians(deg), 0)
def arc(cx, cz, r, a0, a1, n=20): return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cz + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]

def beer():
    m = P('b', '#f0a022', .3); m2 = P('g', '#ffd98a', .15, .3); lathe([(.50, -.72), (.56, -.70), (.60, .45), (.60, .5)], m); 
    for i in range(7): a = math.radians(-90 + (i - 3) * 27); o = flat([(-.045, -.5), (.045, -.5), (.045, .28), (-.045, .28)], .03, m2); o.rotation_euler = (math.pi / 2, 0, a + math.pi / 2); o.location = (.585 * math.cos(a), .585 * math.sin(a), 0)
    bpy.ops.mesh.primitive_torus_add(major_radius=.34, minor_radius=.085, location=(.68, 0, -.06), rotation=(math.pi / 2, 0, 0)); bpy.context.object.data.materials.append(m2); bpy.ops.object.shade_smooth()
    f = P('f', '#fff3d6', .12, .8); [ball(r, (x, y, z), f, .8) for x, y, z, r in ((-.36, -.2, .52, .28), (0, -.3, .58, .33), (.36, -.18, .52, .27), (.05, .2, .62, .4), (-.52, -.25, .32, .15))]; tilt(8)
def shot():
    lathe([(.36, -.62), (.42, -.60), (.44, -.42)], P('g', '#e9dcc6', .2, .2)); lathe([(.44, -.42), (.56, .36), (.56, .40)], P('w', '#c7601a', .4, .25)); lathe([(.555, .38), (.60, .62), (.55, .62), (.52, .42)], P('g2', '#efe3cd', .15, .2)); tilt(-8)
def cocktail():
    g = P('g', '#e9dcc6', .15, .25); lathe([(.42, -.82), (.42, -.77), (.06, -.70), (.05, -.12), (.10, -.06)], g); lathe([(.08, -.08), (.70, .50), (.70, .53)], P('d', '#e8455a', .3, .3)); lathe([(.70, .52), (.78, .60), (.73, .60)], g)
    ball(.13, (.18, -.45, .60), P('o', '#6f9a3a', .2)); o = lathe([(.02, 0), (.02, 1.0)], P('s', '#a5703c')); o.location = (.1, -.45, .45); o.rotation_euler = (0, .6, 0); bpy.ops.mesh.primitive_cone_add(vertices=8, radius1=.42, radius2=.0, depth=.2, location=(-.45, -.1, .86), rotation=(.35, -.3, 0)); bpy.context.object.data.materials.append(P('u', '#f0b23c', .5)); tilt(5)
def water():
    lathe([(.44, -.72), (.50, -.70), (.56, .30), (.56, .34)], P('w', '#7cc4d8', .35, .25)); lathe([(.555, .33), (.59, .62), (.55, .62), (.53, .36)], P('g', '#e6f0ee', .15, .2)); i = P('i', '#eaf8fb', .15, .2)
    for x, z, a in ((-.16, .42, .4), (.2, .46, -.3)): o = box('i', (.34, .34, .34), (x, -.1, z), i, .05); o.rotation_euler = (.3, a, .5)
    tilt(-6)
def cash():
    g = P('n', '#5f9a55', .4); d = P('d', '#2f5c3a', .3); c = P('c', '#dff0c0', .2)
    for i in range(3):
        o = box('n', (1.5, .07, .74), (0, i * .13, -.12 + i * .16), g, .03); o.rotation_euler = (0, -.22 + i * .13, 0)
    o = box('b', (1.26, .02, .52), (0, -.05, -.12), d); o.rotation_euler = (0, -.22, 0); bpy.ops.object.text_add(location=(0, -.08, -.13), rotation=(math.pi / 2, -.22, 0)); t = bpy.context.object; t.data.body = '$'; t.data.align_x = t.data.align_y = 'CENTER'; t.data.size = .72; t.data.extrude = .02; t.data.font = bpy.data.fonts.load(str(OUT / 'Fonts/LondrinaSolid-Black.ttf')); t.data.materials.append(c)
def home():
    w = P('w', '#e4c58c', .3); r = P('r', '#b5322a', .4); flat([(-.55, -.65), (.55, -.65), (.55, .05), (0, .5), (-.55, .05)], .5, w); flat([(-.82, -.02), (0, .68), (.82, -.02), (.72, -.16), (0, .44), (-.72, -.16)], .74, r); box('c', (.2, .2, .4), (.42, .1, .55), r, .03)
    box('d', (.32, .08, .56), (-.18, -.30, -.38), P('d', '#22645a'), .03); box('g', (.28, .08, .28), (.27, -.30, -.18), plain('g', '#ffc861', .5, glow=1.2), .02); tilt(-4)
def moon():
    # The outer circle where it lies outside the bite, then the bite where it lies inside the outer circle.
    cx, cz, r, R = .34, .2, .58, .74; d = math.hypot(cx, cz); t = math.atan2(cz, cx); A = math.acos((R * R + d * d - r * r) / (2 * R * d)); B = math.acos((r * r + d * d - R * R) / (2 * r * d)); g = math.degrees
    flat(arc(0, 0, R, g(t + A), g(t - A) + 360, 40) + arc(cx, cz, r, g(t + math.pi + B), g(t + math.pi - B), 30)[1:-1], .16, P('m', '#ffdc8c', .3), bev=.03)
def pin():
    r = P('r', '#c2352a', .35); ball(.52, (0, 0, .28), r); bpy.ops.mesh.primitive_cone_add(vertices=28, radius1=.0, radius2=.47, depth=.95, location=(0, 0, -.38)); o = bpy.context.object; o.data.materials.append(r); bpy.ops.object.shade_smooth_by_angle(angle=.7); ball(.24, (0, -.40, .32), P('c', '#fff0cc', .15)); tilt(7)
def cap():
    n = 21; pts = []
    for i in range(n * 4): a = 6.2832 * i / (n * 4); r = .72 + .07 * math.cos(a * n); pts.append((r * math.cos(a), r * math.sin(a)))
    flat(pts, .1, P('c', '#c2352a', .35, .35), bev=.05); flat(arc(0, 0, .54, 0, 360, 40)[:-1], .1, P('i', '#ffe0a0', .2, .4), -.08, .02); s = [((.4 if i % 2 == 0 else .17) * math.sin(math.pi * i / 5), (.4 if i % 2 == 0 else .17) * math.cos(math.pi * i / 5)) for i in range(10)]; flat(s, .06, P('s', '#c2352a', .3), -.16, .015); tilt(10)
def shelf(name, turn=25, tip=0):
    """One of the bar's own models, turned to its best side and filling the frame."""
    def make():
        o = prop(f'Interior/Int_P{name}'); bpy.context.view_layer.update()
        for m in bpy.data.materials:      # lit from inside, not burnt out
            for n in (m.node_tree.nodes if m.node_tree else ()):
                if n.type == 'BSDF_PRINCIPLED': n.inputs['Emission Strength'].default_value *= .3
        e = bpy.data.objects.new('t', None); bpy.context.collection.objects.link(e); objs = [x for x in bpy.data.objects if x.type == 'MESH']
        for x in objs:
            if x.parent is None: x.parent = e
        for x in bpy.data.objects:
            if x.type == 'EMPTY' and x is not e and x.parent is None: x.parent = e
        e.rotation_euler = (math.radians(tip), 0, math.radians(turn)); bpy.context.view_layer.update()
        P3 = [x.matrix_world @ v.co for x in objs for v in x.data.vertices]; lo = [min(p[i] for p in P3) for i in range(3)]; hi = [max(p[i] for p in P3) for i in range(3)]
        k = 1.75 / max(hi[0] - lo[0], hi[2] - lo[2]); e.scale = (k, k, k); e.location = [-(a + b) / 2 * k for a, b in zip(lo, hi)]
    return make
ALL = dict(Beer=beer, Shot=shot, Cocktail=cocktail, Water=water, Cash=cash, Home=home, Moon=moon, Pin=pin, Cap=cap)
for good, model, turn, tip in (('Knuckles', 'ItemKnuckles', 20, 25), ('Jacket', 'ItemJacket', 15, 0), ('Shoes', 'ItemShoes', 35, 10), ('Salts', 'ItemSalts', 15, 0), ('MoneyBelt', 'ItemBelt', 15, 15),
        ('Dice', 'ItemDice', 25, 10), ('Sandwich', 'ItemSandwich', 25, 15), ('Ammo', 'ItemAmmo', 30, 10), ('Bat', 'ItemBat', 0, 0), ('Pistol', 'ItemPistol', 0, 0),
        ('Ironside', 'DrinkIronside', 15, 0), ('Volcano', 'DrinkVolcano', 15, 0), ('VelvetHammer', 'DrinkVelvet', 15, 0), ('DiscoFever', 'DrinkDisco', 15, 0), ('RoadRash', 'DrinkRoad', 15, 0),
        ('ExtraLife', 'DrinkLife', 15, 0), ('ElLuchador', 'DrinkLucha', 15, 0), ('MoonJuice', 'DrinkMoon', 15, 0)): ALL[good] = shelf(model, turn, tip)
for n in sys.argv[1:] or ALL:
    reset(256, 256, 48, True, world='#7a6f90', strength=.8); ALL[n]()
    light('AREA', (-3, -5, 5), '#ffeccc', 380, 2, target=(0, 0, 0)); light('AREA', (4, 1, 2), '#ff9a4a', 160, 1.5, target=(0, 0, 0)); light('AREA', (-4, 1, -1), '#58d8b0', 60, 1.5, target=(0, 0, 0))
    camera((0, -10, 2.2), (0, 0, 0), ortho=2.3); render(DIR / (n + '.png'))
