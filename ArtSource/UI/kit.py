"""The things menus are made of, modelled and painted like the rest of the bar, then cut out for 9-slicing.
python3 ArtSource/UI/kit.py [name ...]   ->  Assets/Resources/UI/Kit/<Name>.png
Pixels are twice the size they have on a 1920x1080 screen. Borders for slicing: UIArtImporter.Borders."""
import sys, os, random; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from studio import *
KIT = OUT / 'Kit'; KIT.mkdir(parents=True, exist_ok=True)
PX = 100.0   # pixels per Blender unit

def slab(w, h, d, mat, r=.12, bev=.05, z=0, x=0, y=0, jag=0, seed=1):
    """A board seen from the front: w x h pixels, corner radius r, a hand-cut edge if jag."""
    R = random.Random(seed); w, h = w / PX, h / PX; pts = []
    for cx, cz, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        for i in range(5): a = math.radians(a0 + i * 22.5); pts.append((cx + r * math.cos(a), cz + r * math.sin(a)))
    if jag:
        q = []
        for i, a in enumerate(pts):
            b = pts[(i + 1) % len(pts)]; q.append(a); L = math.dist(a, b); n = int(L / .16)
            for j in range(1, n): t = j / n; q.append((a[0] + (b[0] - a[0]) * t + R.uniform(-jag, jag), a[1] + (b[1] - a[1]) * t + R.uniform(-jag, jag)))
        pts = q
    cu = bpy.data.curves.new('s', 'CURVE'); cu.dimensions = '2D'; cu.fill_mode = 'BOTH'; cu.extrude = d / 2; cu.bevel_depth = bev; cu.bevel_resolution = 1; cu.offset = -bev
    sp = cu.splines.new('POLY'); sp.points.add(len(pts) - 1); sp.use_cyclic_u = True
    for p, (a, b) in zip(sp.points, pts): p.co = (a, b, 0, 1)
    o = bpy.data.objects.new('s', cu); bpy.context.collection.objects.link(o); o.rotation_euler = (math.pi / 2, 0, 0); o.location = (x / PX, -z, y / PX); cu.materials.append(mat); return o

def nail(x, y, z, c='#8a7a62'):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=.05, location=(x / PX, -z, y / PX)); o = bpy.context.object; o.scale.y = .5; bpy.ops.object.shade_smooth(); o.data.materials.append(plain('Nail', c, .4, metal=.3))

def stage(w, h, n=48):
    s = reset(w, h, n, True, world='#8a84a0', strength=.75)
    light('AREA', (-4, -7, 7), '#ffe9c8', 900, 3, target=(0, 0, 0)); light('AREA', (6, -6, -3), '#7c6cff', 90, 3, target=(0, 0, 0))
    camera((0, -20, 0), (0, 0, 0), ortho=max(w, h) / PX); return s

def paint(name, c, patch=.35, scale=.5, rough=.75): return painted(name, c, False, rough, patch, scale)

def board():       # HUD panels: stained dark wood with a walnut lip
    stage(320, 320); slab(312, 312, .2, paint('lip', '#4b2f22', .5), .16, .06, 0, jag=.006); slab(292, 292, .2, paint('wood', '#1d1420', .28), .12, .02, .06)
def chalk():       # the drinks menu, the shop: a chalkboard in a pine frame
    s = stage(512, 512); f = paint('frame', '#a4622c', .55)
    slab(504, 504, .22, paint('edge', '#5a3219', .5), .1, .05, 0, jag=.008)
    for x, y, w, h, sd in ((0, 232, 500, 40, 1), (0, -232, 500, 40, 2), (-232, 0, 40, 424, 3), (232, 0, 40, 424, 4)): slab(w, h, .2, f, .05, .04, .16, x, y, .008, sd)
    slab(436, 436, .1, paint('slate', '#20262a', .22, .35, .9), .02, .01, .12)
    for x in (-232, 232):
        for y in (-232, 232): nail(x, y, .33)
def poster():      # a gig poster on kraft paper with torn edges, taped up
    s = stage(512, 512); slab(488, 488, .012, paint('paper', '#e7cf9b', .13, .4, .95), .03, .006, .05, jag=.03, seed=5)
    slab(458, 458, .002, paint('ink', '#5b1d1a', .3), .02, .001, .064, jag=.004); slab(450, 450, .002, paint('paper2', '#ecd6a4', .13, .4, .95), .02, .001, .068, jag=.004)
    t = plain('tape', '#d9c27c', .5, alpha=.82)
    for x, y, a in ((-206, 222, 38), (206, 222, -38)): o = slab(112, 34, .006, t, .01, .002, .09, x, y, .012, 7); o.rotation_euler = (math.pi / 2, math.radians(-a), 0)
def plank(c, lip, seed):
    stage(320, 128); slab(312, 118, .22, paint('lip', lip, .5), .14, .05, 0, jag=.008, seed=seed); slab(298, 104, .2, paint('face', c, .38, .7), .11, .035, .08, jag=.006, seed=seed + 1)
def button(): plank('#c2352a', '#e0a13c', 3)
def button2(): plank('#23685e', '#123832', 5)
def button3(): plank('#3a2a36', '#20161f', 7)
def key():
    stage(128, 128); slab(120, 120, .3, paint('side', '#6b3a1e', .3), .26, .05, 0, 0, -3); slab(112, 108, .3, paint('cap', '#f3dfb0', .2), .22, .06, .12, 0, 4)
def coaster():     # round things: compass, portraits
    stage(256, 256); m = paint('card', '#e9d3a2', .18)
    bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=1.22, depth=.1, rotation=(math.pi / 2, 0, 0)); bpy.context.object.data.materials.append(paint('rim', '#8a2420', .35))
    bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=1.04, depth=.1, location=(0, -.02, 0), rotation=(math.pi / 2, 0, 0)); bpy.context.object.data.materials.append(m)
    bpy.ops.mesh.primitive_torus_add(major_radius=.93, minor_radius=.014, location=(0, -.07, 0), rotation=(math.pi / 2, 0, 0)); bpy.context.object.data.materials.append(paint('line', '#8a2420', .2))
def ticket():      # small labels, toasts
    stage(256, 96); slab(248, 84, .02, paint('paper', '#e9b04a', .25, .6, .9), .05, .008, .05, jag=.012, seed=9)
def strip():       # a neutral board to tint
    stage(320, 128); slab(312, 118, .2, paint('n', '#e8e4de', .35, .7), .12, .05, 0, jag=.008, seed=11)
ALL = dict(Board=board, Chalk=chalk, Poster=poster, Button=button, Button2=button2, Button3=button3, Key=key, Coaster=coaster, Ticket=ticket, Strip=strip)
for n in sys.argv[1:] or ALL:
    ALL[n](); render(KIT / (n + '.png'))
    if n == 'Poster':       # paper is the brightest thing on screen; flat light leaves it grey
        from PIL import Image; import numpy as np; f = KIT / 'Poster.png'; a = np.asarray(Image.open(f)).astype(float); a[..., :3] = np.clip(a[..., :3] * (1.16, 1.14, 1.08), 0, 255); Image.fromarray(a.astype('uint8')).save(f)
