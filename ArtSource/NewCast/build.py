"""Run in Blender background (sh ArtSource/NewCast/run.sh). Puts the game's 66-bone skeleton into the three
Meshy bodies of NewCast.blend and writes Assets/Characters/NewCast/<Name>.fbx, <Name>_BaseColor.png and
<Name>_Regions.png, plus <Name>.blend here to look at.

The body joints and weights are Meshy's own rig. It has no fingers, so those are measured on each hand:
the four fingers share the width of the hand past the thumb, the thumb is whatever sticks out in front.
The skeleton is Frat21's with its joints moved, so bone names and rolls match the other characters."""
import bpy, bmesh, math, pathlib, sys, traceback
import numpy as np
from mathutils import Vector

folder = pathlib.Path(__file__).resolve().parent
root = folder.parents[1]
out = root / 'Assets/Characters/NewCast'
NAMES = ['Jock', 'Curls', 'Varsity']
BODY = {'Hips': 'Hips', 'Spine': 'Spine', 'Spine1': 'Chest', 'Spine2': 'UpperChest', 'Neck': 'Neck', 'Head': 'Head',
        'HeadTop_End': 'HeadEnd'}
ARM = {'Shoulder': 'Shoulder', 'Arm': 'UpperArm', 'ForeArm': 'LowerArm', 'Hand': 'Hand'}
LEG = {'UpLeg': 'UpperLeg', 'Leg': 'LowerLeg', 'Foot': 'Foot', 'ToeBase': 'Toes', 'Toe_End': 'ToesEnd'}
FINGERS = ['Index', 'Middle', 'Ring', 'Little']
PARTS = ['Proximal', 'Intermediate', 'Distal']
FINGER_LENGTH = .44          # of the hand, wrist to fingertip
SPLIT = (.42, .72)           # where a finger bends, along its length
THUMB_SPLIT = (.40, .72)


def ramp(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def chain_weights(s, joints, soft):
    """Weights of palm, first, second and third segment for points at s along a finger with those three joints."""
    a, b, c = (ramp(s, j - soft, j + soft) for j in joints)
    return 1 - a, a * (1 - b), b * (1 - c), c


class Hand:
    """One hand, measured in its own frame: u along the fingers, v from thumb side to little finger, w up."""

    def __init__(self, side, joint, co, weight):
        self.side = side
        self.wrist = np.array(joint(side + 'Hand'))
        ahead = np.array(joint(side + 'HandMiddle4')) - self.wrist
        self.d = ahead / np.linalg.norm(ahead)
        v = np.cross((0, 0, 1), self.d)
        v /= np.linalg.norm(v)
        self.v = v if v[1] > 0 else -v          # palms face down, so the thumb is in front (-Y)
        self.w = np.cross(self.d, self.v)
        if self.w[2] < 0: self.w = -self.w
        self.idx = np.nonzero(weight > .02)[0]
        r = co[self.idx] - self.wrist
        self.pu, self.pv, self.pw = r @ self.d, r @ self.v, r @ self.w
        self.length = float(self.pu.max())
        self.measure()

    def point(self, u, v, w):
        return self.wrist + self.d * u + self.v * v + self.w * w

    def measure(self):
        u, v, w, L = self.pu, self.pv, self.pw, self.length
        # How far the hand reaches at each width: the fingers form a plateau, the thumb a lower step in front of it.
        edges = np.linspace(v.min(), v.max(), 41)
        reach = np.array([u[(v >= a) & (v < b)].max(initial=0) for a, b in zip(edges[:-1], edges[1:])])
        tall = np.nonzero(reach > .8 * L)[0]
        self.lo, self.hi = float(edges[tall[0]]), float(v.max())
        self.bands = np.linspace(self.lo, self.hi, 5)
        self.fingers = []
        for k in range(4):
            a, b = self.bands[k], self.bands[k + 1]
            inside = (v >= a) & (v < b)
            tip = float(u[inside].max())
            base = tip - FINGER_LENGTH * L
            js = [base, base + SPLIT[0] * (tip - base), base + SPLIT[1] * (tip - base), tip]
            mid = (a + b) / 2
            pts = []
            for j in js:
                near = inside & (np.abs(u - min(j, tip - .012)) < .012)
                pts.append(self.point(j, mid, float(np.median(w[near])) if near.any() else 0))
            self.fingers.append((js, pts))
        # The thumb starts as whatever sticks out in front of the fingers; then it is everything round that axis,
        # because it lies tucked under the index finger and shares its width.
        p = np.stack([u, v, w], 1)
        thumb = (v < self.lo) & (u > .02)
        assert thumb.sum() > 20, (self.side, 'no thumb found')
        floor = None
        for _ in range(3):
            centre = p[thumb].mean(0)
            axis = np.linalg.svd(p[thumb] - centre)[2][0]
            if axis[0] - axis[1] < 0: axis = -axis      # outward and forward, away from the palm
            t = (p - centre) @ axis
            r = np.linalg.norm(p - centre - np.outer(t, axis), axis=1)
            radius = float(np.percentile(r[thumb], 90))
            if floor is None: floor = float(np.percentile(t[thumb], 1))
            thumb = (r < 1.25 * radius) & (t > floor) & (u > .02)
        t0, t1 = floor, float(t[thumb].max())
        t0 -= .12 * (t1 - t0)                          # the knuckle sits a little inside the palm
        self.thumb = (centre, axis, t0, t1, radius)
        self.thumb_pts = [self.point(*(centre + axis * (t0 + f * (t1 - t0)))) for f in (0, *THUMB_SPLIT, 1)]

    def weights(self):
        """{bone suffix: weight per hand vertex}; they sum to one."""
        u, v, w = self.pu, self.pv, self.pw
        res = {}
        centre, axis, t0, t1, radius = self.thumb
        p = np.stack([u, v, w], 1) - centre
        s = (p @ axis - t0) / (t1 - t0)
        r = np.linalg.norm(p - np.outer(p @ axis, axis), axis=1)
        is_thumb = (1 - ramp(r, 1.1 * radius, 1.4 * radius)) * ramp(u, .015, .03) * ramp(s, -.05, .05)
        palm_t, *seg = chain_weights(s, (0.02, *THUMB_SPLIT), .07)
        palm = is_thumb * palm_t
        for part, x in zip(PARTS, seg): res['Thumb' + part] = is_thumb * x
        rest = 1 - is_thumb
        across = np.clip(v, self.lo, self.hi)
        for k, name in enumerate(FINGERS):
            a, b = self.bands[k], self.bands[k + 1]
            share = (ramp(across, a - .003, a + .003) if k else 1) * ((1 - ramp(across, b - .003, b + .003)) if k < 3 else 1)
            js = self.fingers[k][0]
            palm_f, *seg = chain_weights(u, js[:3], .009)
            palm = palm + rest * share * palm_f
            for part, x in zip(PARTS, seg): res[name + part] = rest * share * x
        res[''] = palm
        total = sum(res.values())
        return {k: x / total for k, x in res.items()}


def build(name, log):
    bpy.ops.wm.open_mainfile(filepath=str(folder.parent / 'Frat21/Frat21.blend'))
    base, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    rig = base.find_armature()
    assert rig.matrix_world.is_identity and len(rig.data.bones) == 66
    with bpy.data.libraries.load(str(folder / 'NewCast.blend')) as (src, dst):
        dst.objects = [name + '_Rig', name + '_Mesh']
    meshy, obj = dst.objects
    for o in dst.objects: bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.update()
    for m in list(obj.modifiers): obj.modifiers.remove(m)
    # The import leaves both a hair off the origin: bake that in.
    world = obj.matrix_world.copy(); at = meshy.matrix_world.copy()
    assert (world.to_translation().length < .01 and at.to_translation().length < .01), (world, at)
    obj.parent = None
    obj.data.transform(world); obj.matrix_world.identity()

    # The GLB came back split along every UV seam.
    bm = bmesh.new(); bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bm.to_mesh(obj.data); bm.free()
    for p in obj.data.polygons: p.use_smooth = True
    me = obj.data
    n = len(me.vertices)
    co = np.empty(n * 3); me.vertices.foreach_get('co', co); co = co.reshape(n, 3)
    names = [g.name for g in obj.vertex_groups]
    W = np.zeros((n, len(names)))
    for v in me.vertices:
        for g in v.groups: W[v.index, g.group] = g.weight
    W /= np.maximum(W.sum(1, keepdims=True), 1e-9)
    bone = lambda b: meshy.data.bones[b if b == 'headfront' else 'mixamorig:' + b]
    joint = lambda b: at @ bone(b).head_local
    tail = lambda b: at @ bone(b).tail_local

    new = {}                                              # game bone -> weights
    def take(src, dst):
        if 'mixamorig:' + src in names: new[dst] = new.get(dst, 0) + W[:, names.index('mixamorig:' + src)]
    for a, b in BODY.items(): take(a, b)
    hands = {}
    for side in ('Left', 'Right'):
        for a, b in ARM.items():
            if a != 'Hand': take(side + a, side + b)
        for a, b in LEG.items(): take(side + a, side + b)
        hw = sum(W[:, names.index('mixamorig:' + side + b)] for b in ('Hand', 'HandMiddle4') if 'mixamorig:' + side + b in names)
        h = hands[side] = Hand(side, joint, co, hw)
        for part, share in h.weights().items():
            full = np.zeros(n); full[h.idx] = share * hw[h.idx]
            new[side + (part or 'Hand')] = full
        rest = hw.copy(); rest[h.idx] = 0                 # crumbs under the threshold stay with the palm
        new[side + 'Hand'] += rest
        print(name, side, 'hand', round(h.length, 3), 'fingers from', round(h.lo, 3), 'to', round(h.hi, 3),
              'bases', [round(f[0][0], 3) for f in h.fingers], 'thumb', round(h.thumb[3] - h.thumb[2], 3), 'radius', round(h.thumb[4], 3), file=log)
    if 'headfront' in names: new['Head'] = new['Head'] + W[:, names.index('headfront')]

    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.select_all(action='DESELECT'); rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    eb = rig.data.edit_bones
    def chain(bones, points):
        for b, a, c in zip(bones, points, points[1:]):
            eb[b].head = a; eb[b].tail = c
    spine = list(BODY)
    chain([BODY[b] for b in spine], [joint(b) for b in spine] + [tail('HeadTop_End')])
    eb['headfront'].head = joint('headfront')
    eb['headfront'].tail = Vector(joint('headfront')) + (Vector(tail('Head')) - Vector(joint('Head')))
    for side, h in hands.items():
        arm = list(ARM)
        chain([side + ARM[b] for b in arm], [joint(side + b) for b in arm] + [Vector(h.point(.06, 0, 0))])
        leg = list(LEG)
        chain([side + LEG[b] for b in leg], [joint(side + b) for b in leg] + [tail(side + 'Toe_End')])
        for k, finger in enumerate(FINGERS):
            pts = [Vector(p) for p in h.fingers[k][1]]
            pts.append(pts[-1] + Vector(h.d) * .02)
            chain([side + finger + p for p in PARTS + ['DistalEnd']], pts)
        pts = [Vector(p) for p in h.thumb_pts]
        pts.append(pts[-1] + (pts[-1] - pts[-2]).normalized() * .02)
        chain([side + 'Thumb' + p for p in PARTS + ['DistalEnd']], pts)
    bpy.ops.object.mode_set(mode='OBJECT')

    obj.vertex_groups.clear()
    keep = np.argsort(-np.stack([new.get(b.name, np.zeros(n)) for b in rig.data.bones], 1), 1)[:, :4]
    allw = np.stack([new.get(b.name, np.zeros(n)) for b in rig.data.bones], 1)
    groups = [obj.vertex_groups.new(name=b.name) for b in rig.data.bones]
    for i in range(n):
        top = keep[i]; ws = allw[i, top]; total = ws.sum()
        assert total > 0, (name, i)
        for b, x in zip(top, ws):
            if x > 1e-4: groups[b].add([i], float(x / total), 'REPLACE')
    obj.name = name + 'Body'; me.name = name + 'Body'
    obj.parent = rig
    obj.modifiers.new('Skeleton', 'ARMATURE').object = rig
    bpy.data.objects.remove(base, do_unlink=True)
    bpy.data.objects.remove(meshy, do_unlink=True)

    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    shader = next(x for x in mat.node_tree.nodes if x.type == 'BSDF_PRINCIPLED')
    tex = mat.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(folder / (name + '_Color.png')))
    mat.node_tree.links.new(tex.outputs['Color'], shader.inputs['Base Color'])
    shader.inputs['Roughness'].default_value = .85
    me.materials.clear(); me.materials.append(mat)

    out.mkdir(parents=True, exist_ok=True)
    tex.image.save(filepath=str(out / (name + '_BaseColor.png')))
    if '--regions' in sys.argv or not (out / (name + '_Regions.png')).exists():
        import regions
        regions.bake(obj, tex.image, name, str(out / (name + '_Regions.png')), log)
    tex.image.filepath = str(folder / (name + '_Color.png'))
    bpy.context.view_layer.update()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(folder / (name + '.blend')), compress=True, relative_remap=True)
    bpy.ops.object.select_all(action='DESELECT'); rig.select_set(True); obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(out / (name + '.fbx')), use_selection=True, object_types={'ARMATURE', 'MESH'},
        add_leaf_bones=False, bake_anim=False, apply_scale_options='FBX_SCALE_UNITS', path_mode='STRIP',
        mesh_smooth_type='OFF')
    print(name, 'height', round(obj.dimensions.z, 3), 'triangles', len(me.polygons), 'vertices', n, file=log)


if __name__ == '__main__':
    sys.path.insert(0, str(folder))
    with (root / 'Logs/NewCast.txt').open('w') as log:
        try:
            assert bpy.app.background
            which = [a for a in sys.argv if a in NAMES] or NAMES
            for name in which: build(name, log)
            print('BLENDER OK', file=log)
        except Exception:
            traceback.print_exc(file=log)
            print('BLENDER FAILED', file=log)
