"""Shared Blender studio for the UI art: loads the game's own painted models and people, gives them the painted look
(vertex colour, brush patches, worn edges) and renders with Cycles. Used by title.py, icons.py and logo.py.
Works with Blender 5.3 or the `bpy` wheel:  python3 ArtSource/UI/title.py"""
import bpy, math, pathlib
from mathutils import Vector, Matrix, Quaternion
ROOT = pathlib.Path(__file__).resolve().parents[2]
CITY = ROOT / 'Assets/Resources/CityProps'
OUT = ROOT / 'Assets/Resources/UI'

def lin(h):
    h = h.lstrip('#'); c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c)

def reset(w, h, samples=64, transparent=False, world='#0d0a18', strength=1.0):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene; s.render.engine = 'CYCLES'; s.cycles.device = 'CPU'
    s.cycles.samples = samples; s.cycles.use_denoising = True; s.cycles.use_adaptive_sampling = True
    s.cycles.adaptive_threshold = .03; s.cycles.max_bounces = 5; s.cycles.sample_clamp_indirect = 4
    s.render.resolution_x, s.render.resolution_y = w, h; s.render.film_transparent = transparent
    s.render.image_settings.file_format = 'PNG'; s.render.image_settings.color_mode = 'RGBA' if transparent else 'RGB'
    s.view_settings.view_transform = 'Standard'; s.view_settings.look = 'None'
    wd = bpy.data.worlds.new('w'); s.world = wd; wd.use_nodes = True
    bg = next(n for n in wd.node_tree.nodes if n.type == 'BACKGROUND')
    bg.inputs[0].default_value = (*lin(world), 1); bg.inputs[1].default_value = strength
    return s

def _nodes(name):
    m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree
    return m, t, next(n for n in t.nodes if n.type == 'BSDF_PRINCIPLED')

def image(path, colour=True):
    i = bpy.data.images.load(str(path), check_existing=True)
    if not colour: i.colorspace_settings.name = 'Non-Color'
    return i

def painted(name, tint='#ffffff', vertex=True, rough=.7, patch=.55, scale=.9, glow=0, metal=0, wear=.8):
    """The city's PaintedWorld look: colour x brush patches, ochre strokes where the edges are worn."""
    m, t, b = _nodes(name); N, L = t.nodes.new, t.links.new
    pos = N('ShaderNodeTexCoord'); px = N('ShaderNodeTexImage'); px.image = image(CITY / 'Textures/Tex_Patches.png', False)
    px.projection = 'BOX'; px.projection_blend = 0; mp = N('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (scale,) * 3
    L(pos.outputs['Object'], mp.inputs[0]); L(mp.outputs[0], px.inputs[0])
    sep = N('ShaderNodeSeparateColor'); L(px.outputs[0], sep.inputs[0])
    tone = N('ShaderNodeMapRange'); tone.inputs[3].default_value = 1 - patch * .8; tone.inputs[4].default_value = 1 + patch * .8
    L(sep.outputs[0], tone.inputs[0])
    base = N('ShaderNodeMix'); base.data_type = 'RGBA'; base.blend_type = 'MULTIPLY'; base.inputs[0].default_value = 1
    base.inputs[7].default_value = (*lin(tint), 1); base.inputs[6].default_value = (1, 1, 1, 1)
    if vertex:
        a = N('ShaderNodeVertexColor'); a.layer_name = 'c'; g = N('ShaderNodeGamma'); g.inputs[1].default_value = vertex if isinstance(vertex, float) else 1.0
        L(a.outputs[0], g.inputs[0]); L(g.outputs[0], base.inputs[6])
    mul = N('ShaderNodeVectorMath'); mul.operation = 'SCALE'; L(base.outputs[2], mul.inputs[0]); L(tone.outputs[0], mul.inputs['Scale'])
    col = mul.outputs[0]
    if vertex and wear:
        w = N('ShaderNodeMath'); w.operation = 'MULTIPLY'; L(a.outputs[1], w.inputs[0]); L(sep.outputs[1], w.inputs[1])
        r = N('ShaderNodeMapRange'); r.inputs[1].default_value = .25; r.inputs[2].default_value = .5; r.inputs[4].default_value = wear; L(w.outputs[0], r.inputs[0])
        mx = N('ShaderNodeMix'); mx.data_type = 'RGBA'; L(r.outputs[0], mx.inputs[0]); L(col, mx.inputs[6]); mx.inputs[7].default_value = (*lin('#b9763a'), 1); col = mx.outputs[2]
    L(col, b.inputs['Base Color']); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    if glow: L(col, b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = glow
    return m

def textured(name, path, tint='#ffffff', scale=1.0, rough=.75, normal=None, gain=1.0, bump=.6, box=True):
    m, t, b = _nodes(name); N, L = t.nodes.new, t.links.new
    tc = N('ShaderNodeTexCoord'); mp = N('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (scale,) * 3; L(tc.outputs['Object' if box else 'UV'], mp.inputs[0])
    def tex(p, c):
        n = N('ShaderNodeTexImage'); n.image = image(p, c)
        if box: n.projection = 'BOX'
        L(mp.outputs[0], n.inputs[0]); return n
    a = tex(path, True); mu = N('ShaderNodeMix'); mu.data_type = 'RGBA'; mu.blend_type = 'MULTIPLY'; mu.inputs[0].default_value = 1
    mu.inputs[7].default_value = (*[x * gain for x in lin(tint)], 1); L(a.outputs[0], mu.inputs[6]); L(mu.outputs[2], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = rough
    if normal:
        h = N('ShaderNodeBump'); h.inputs['Strength'].default_value = bump; h.inputs['Distance'].default_value = .02; L(a.outputs[0], h.inputs['Height']); L(h.outputs[0], b.inputs['Normal'])
    return m

def plain(name, c, rough=.6, glow=0, metal=0, alpha=1):
    m, t, b = _nodes(name); b.inputs['Base Color'].default_value = (*lin(c), 1); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    if glow: b.inputs['Emission Color'].default_value = (*lin(c), 1); b.inputs['Emission Strength'].default_value = glow
    b.inputs['Alpha'].default_value = alpha
    return m

_slots = {}
def slot(name, tints):
    n = name.split('.')[0]; key = (n, tints.get(n))
    if key in _slots:
        try: _slots[key].name; return _slots[key]
        except ReferenceError: pass
    t = tints.get(n)
    m = (painted(n) if n == 'Painted' else painted(n, rough=.25) if n == 'PaintedGloss' else painted(n, glow=tints.get('_glow', 4), patch=.1, wear=0) if n == 'PaintedGlow'
         else painted(n, tint=t or '#8a8078'))
    _slots[key] = m; return m

def prop(path, pos=(0, 0, 0), yaw=0, scale=1, tints={}, tilt=(0, 0)):
    """A game model by path under CityProps, base at the origin, front towards -y (the camera)."""
    before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=str(CITY / (path + '.fbx')))
    new = [o for o in bpy.data.objects if o not in before]; e = bpy.data.objects.new(path, None); bpy.context.collection.objects.link(e)
    for o in new:
        if o.parent is None: mw = o.matrix_world.copy(); o.parent = e; o.matrix_world = mw
        if o.type == 'MESH':
            if o.data.color_attributes: o.data.color_attributes[0].name = 'c'
            for s in o.material_slots: s.material = slot(s.material.name if s.material else 'Painted', tints)
    e.location = pos; e.rotation_euler = (math.radians(tilt[0]), math.radians(tilt[1]), math.radians(yaw)); e.scale = (scale,) * 3
    return e

class Person:
    """One of the cast on its rig. turn() rotates a bone about an axis in the person's own frame (x their left, -y front, z up)."""
    def __init__(s, name):
        with bpy.data.libraries.load(str(ROOT / 'ArtSource/NewCast/NewCast.blend')) as (a, b): b.objects = [name + '_Mesh', name + '_Rig']
        s.mesh, s.rig = b.objects
        for o in b.objects: bpy.context.collection.objects.link(o)
        m, t, p = _nodes(name); n = t.nodes.new('ShaderNodeTexImage'); n.image = image(ROOT / f'Assets/Characters/NewCast/{name}_BaseColor.png')
        t.links.new(n.outputs[0], p.inputs['Base Color']); p.inputs['Roughness'].default_value = .62
        s.mesh.data.materials.clear(); s.mesh.data.materials.append(m)
        for pg in s.mesh.data.polygons: pg.material_index = 0; pg.use_smooth = True
        for b in s.rig.pose.bones: b.rotation_mode = 'QUATERNION'
        s.rig.data.pose_position = 'POSE'
    def bone(s, n): return s.rig.pose.bones['mixamorig:' + n]
    def turn(s, n, axis, deg):
        b = s.bone(n); bpy.context.view_layer.update(); head = b.matrix.translation.copy()
        R = Matrix.Translation(head) @ Matrix.Rotation(math.radians(deg), 4, Vector(axis)) @ Matrix.Translation(-head)
        b.matrix = R @ b.matrix; bpy.context.view_layer.update()
    def place(s, pos, yaw=0, pitch=0, roll=0):
        s.rig.location = pos; s.rig.rotation_mode = 'ZYX'; s.rig.rotation_euler = [math.radians(a) for a in (pitch, roll, yaw)]; bpy.context.view_layer.update()
    def tip(s, n): return s.rig.matrix_world @ s.bone(n).tail
    def aim(s, n, target):
        """Point a bone at a place in the world."""
        b = s.bone(n); bpy.context.view_layer.update(); t = s.rig.matrix_world.inverted() @ Vector(target)
        q = (b.tail - b.head).rotation_difference(t - b.head); h = b.head.copy()
        b.matrix = Matrix.Translation(h) @ q.to_matrix().to_4x4() @ Matrix.Translation(-h) @ b.matrix; bpy.context.view_layer.update()
    def reach(s, side, part, target, pole):
        """Two-bone IK: arm or leg to a world position, elbow or knee towards the pole."""
        up, lo = (side + 'Arm', side + 'ForeArm') if part == 'arm' else (side + 'UpLeg', side + 'Leg')
        bpy.context.view_layer.update(); W = s.rig.matrix_world; a = W @ s.bone(up).head; m = W @ s.bone(lo).head; e = W @ s.bone(lo).tail
        l1, l2 = (m - a).length, (e - m).length; T = Vector(target); d = T - a; L = min(max(d.length, abs(l1 - l2) + .01), (l1 + l2) * .995); d.normalize()
        x = (l1 * l1 - l2 * l2 + L * L) / (2 * L); y = math.sqrt(max(0, l1 * l1 - x * x)); p = Vector(pole) - a; p -= d * p.dot(d); p.normalize()
        s.aim(up, a + d * x + p * y); s.aim(lo, a + d * L)

def light(kind, pos, colour, power, size=.3, target=None, spot=60, blend=.6):
    d = bpy.data.lights.new('l', kind); d.color = lin(colour); d.energy = power
    if kind == 'AREA': d.size = size
    elif kind != 'SUN': d.shadow_soft_size = size
    if kind == 'SPOT': d.spot_size = math.radians(spot); d.spot_blend = blend
    o = bpy.data.objects.new('l', d); bpy.context.collection.objects.link(o); o.location = pos
    if target is not None: o.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
    return o

def camera(pos, target, lens=35, roll=0, ortho=None):
    c = bpy.data.cameras.new('c'); o = bpy.data.objects.new('c', c); bpy.context.collection.objects.link(o); o.location = pos; c.lens = lens
    if ortho: c.type = 'ORTHO'; c.ortho_scale = ortho
    o.rotation_euler = ((Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y') @ Quaternion((0, 0, 1), math.radians(roll))).to_euler(); bpy.context.scene.camera = o; return o

def box(name, size, pos, mat, bevel=0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=pos); o = bpy.context.object; o.name = name; o.scale = size; bpy.ops.object.transform_apply(location=False, scale=True)
    o.data.materials.append(mat)
    if bevel: b = o.modifiers.new('b', 'BEVEL'); b.width = bevel; b.segments = 2
    return o

def render(path):
    bpy.context.scene.render.filepath = str(path); bpy.ops.render.render(write_still=True)
