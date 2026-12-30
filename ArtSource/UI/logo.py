"""The BAR CRAWL sign: a crooked marquee arrow with chunky painted letters and bulbs; the last letter has had enough.
Logo.png, cut out.  python3 ArtSource/UI/logo.py [scale] [samples] [outdir]"""
import sys, os, random; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from studio import *
k = float(sys.argv[1]) if len(sys.argv) > 1 else 1; n = int(sys.argv[2]) if len(sys.argv) > 2 else 128
out = pathlib.Path(sys.argv[3]) if len(sys.argv) > 3 else OUT
s = reset(int(1280 * k), int(800 * k), n, True, world='#6a5a90', strength=.55); R = random.Random(4)
font = bpy.data.fonts.load(str(OUT / 'Fonts/LondrinaSolid-Black.ttf'))

def slab(name, pts, depth, mat, y=0, bevel=.03, hole=None):
    """A flat shape cut from board, standing upright. pts in x, z; front at y."""
    cu = bpy.data.curves.new(name, 'CURVE'); cu.dimensions = '2D'; cu.fill_mode = 'BOTH'; cu.extrude = depth / 2; cu.bevel_depth = bevel; cu.bevel_resolution = 1
    for loop in [pts] + ([hole] if hole else []):
        sp = cu.splines.new('POLY'); sp.points.add(len(loop) - 1); sp.use_cyclic_u = True
        for p, (x, z) in zip(sp.points, loop): p.co = (x, z, 0, 1)
    o = bpy.data.objects.new(name, cu); bpy.context.collection.objects.link(o); o.rotation_euler = (math.pi / 2, 0, 0); o.location = (0, y + depth / 2 + bevel, 0); cu.materials.append(mat); return o

def inset(pts, d):
    q = []
    for i, p in enumerate(pts):
        a, b, c = (Vector(pts[i - 1]), Vector(p), Vector(pts[(i + 1) % len(pts)])); u = (b - a).normalized(); v = (c - b).normalized()
        nu, nv = Vector((-u.y, u.x)), Vector((-v.y, v.x)); m = (nu + nv).normalized(); q.append(tuple(b + m * (d / max(.35, m.dot(nu)))))
    return q

# The arrow, counter-clockwise: a crooked board whose tail swings down to the door on the right.
P = [(-3.05, -1.62), (2.05, -1.86), (2.30, -2.38), (3.52, -1.30), (2.42, -.18), (2.36, -.62), (2.72, 1.42), (-2.86, 1.78)]
P = [(-3.05, -1.55), (2.62, -1.78), (2.86, 1.42), (-2.88, 1.80)]
rim = painted('Rim', '#c8892f', False, .45, .5); board = painted('Board', '#1d4f49', False, .7, .9, .5); back = painted('Back', '#4a1a16', False)
slab('Back', inset(P, -.10), .30, back, .06, .05); slab('Rim', P, .16, rim, -.10, .035, inset(P, .30)); slab('Board', inset(P, .1), .1, board, .0, .01)
# Bulbs along the rim. A few have given up.
warm = plain('Bulb', '#ffd9a0', .3, glow=5.5); dead = plain('Dead', '#6e5a44', .3); L = inset(P, .15)
for i, a in enumerate(L):
    b = L[(i + 1) % 4]; m = int((Vector(b) - Vector(a)).length / .36)
    for j in range(m):
        p = Vector(a).lerp(Vector(b), j / m); bpy.ops.mesh.primitive_uv_sphere_add(segments=20, ring_count=12, radius=.082, location=(p.x, -.20, p.y)); o = bpy.context.object; bpy.ops.object.shade_smooth()
        o.data.materials.append(dead if R.random() < .1 else warm)

def letter(c, x, z, size, deg, face, side, y=-.10):
    cu = bpy.data.curves.new(c, 'FONT'); cu.body = c; cu.font = font; cu.size = size; cu.extrude = .17; cu.resolution_u = 6; cu.align_x = 'CENTER'; cu.align_y = 'CENTER'
    o = bpy.data.objects.new(c, cu); bpy.context.collection.objects.link(o); o.rotation_euler = (math.pi / 2, math.radians(deg), 0); o.location = (x, y - .24, z)
    bpy.context.view_layer.update(); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); q = bpy.data.objects.new(c + 'm', me); bpy.context.collection.objects.link(q); q.matrix_world = o.matrix_world; bpy.data.objects.remove(o)
    me.materials.clear(); me.materials.append(face); me.materials.append(side)
    import bmesh; bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.004); bmesh.ops.dissolve_limit(bm, angle_limit=.03, verts=bm.verts, edges=bm.edges)
    for f in bm.faces: f.material_index = 0 if f.normal.z > .5 else 1
    bm.to_mesh(me); bv = q.modifiers.new('b', 'BEVEL'); bv.width = .035; bv.segments = 2; bv.limit_method = 'ANGLE'; bv.angle_limit = 1.0; bv.use_clamp_overlap = True
    sh = me.copy(); sh.materials.clear(); sh.materials.append(dark); u = bpy.data.objects.new(c + 'back', sh); bpy.context.collection.objects.link(u); u.matrix_world = q.matrix_world
    for f in sh.polygons: f.material_index = 0
    u.location.y += .14; u.scale = (1.085, 1.06, .5); return q
dark = painted('Shade', '#2a0f12', False, .6, .2)
cream = painted('Cream', '#fff0c8', False, .55, .2, .55); red = painted('Side', '#9c2a22', False, .5, .5); gold = painted('Gold', '#ffb23c', False, .5, .22, .55)
x = -2.02
for c, dx, dz, dg in (('B', 0, 0, -5), ('A', 1.02, .05, 4), ('R', 1.06, -.04, -3)): x += dx; letter(c, x, .80 + dz, 1.98, dg, gold, red)
x = -2.10
for c, dx, dz, dg in (('C', 0, 0, 4), ('R', 1.02, -.02, -4), ('A', 1.06, .05, 5), ('W', 1.16, -.02, -4)): x += dx; letter(c, x, -.74 + dz, 2.08, dg, cream, red)
letter('L', 2.30, -1.10, 2.08, 24, cream, red, -.22)
# A pint next to BAR, lit like a neon sign.
def tube(pts, c, r=.042, y=-.30, glow=2.2):
    cu = bpy.data.curves.new('t', 'CURVE'); cu.dimensions = '3D'; cu.bevel_depth = r; cu.bevel_resolution = 4; sp = cu.splines.new('POLY'); sp.points.add(len(pts) - 1)
    for p, (x, z) in zip(sp.points, pts): p.co = (x, y, z, 1)
    o = bpy.data.objects.new('t', cu); bpy.context.collection.objects.link(o); cu.materials.append(plain('Neon' + c, c, .4, glow=glow)); return o
mx, mz = 1.62, .72
def at(l): c, q = math.cos(.16), math.sin(.16); return [(mx + a * c - b * q, mz + a * q + b * c) for a, b in l]
tube(at([(-.42, .34), (-.36, -.56), (.36, -.56), (.42, .34)]), '#ff9e14'); [tube(at([(i, .16), (i * .9, -.40)]), '#ff9e14') for i in (-.17, .02, .2)]
tube(at([(.42, .22), (.70, .20), (.72, -.24), (.39, -.30)]), '#ff9e14')
tube(at([(-.5 + .12 * i + 0, .40 + (.17 if 0 < i < 8 else 0) * abs(math.sin(i * 1.25)) + (.05 if 0 < i < 8 else 0)) for i in range(9)] + [(.44, .34), (-.5, .40)]), '#fff1d8')
light('AREA', (-3, -7, 5), '#ffeacb', 1000, 3, target=(0, 0, 0)); light('AREA', (4, -8, 3), '#ffdcb0', 420, 3, target=(1.6, 0, -.5)); light('AREA', (5, -4, -3), '#ff4f9a', 45, 2, target=(0, 0, 0)); light('AREA', (-6, -3, -2), '#3fe39a', 60, 2, target=(-1, 0, 0))
camera((2.2, -13.6, -2.4), (.0, 0, 0), 62)
render(out / 'Logo.png')
