"""Run in Blender background (sh ArtSource/Alien/run.sh build.py [--pose]). Rigs AlienMesh.blend (from mesh.py) and writes
Alien.blend here and Assets/Characters/Alien/Alien.fbx with its three maps.

The skeleton is the alien's own: a long neck, three clawed fingers a hand and a leg that stands on its toes
(UpperLeg, LowerLeg, Foot = the long bone from the raised heel to the ball, Toes). Joints are measured on the mesh in
metres (front = -Y, the alien's left = +X) and kept in JOINTS; the two sides differ a little, as sculpted.

Weights come from where a vertex is, not from heat: each limb is a chain whose bones blend across the plane that halves
the joint, so shirt and skin at the same place move together and nothing depends on the mesh being closed.
Vertex colour: R = cloth (shirt, shorts and the scraps of skin suit), G = claws.

--pose also renders the rig in a few test poses into Logs/alien_pose_*.png."""
import bpy, math, pathlib, sys, traceback
import numpy as np
from mathutils import Vector, Quaternion

folder = pathlib.Path(__file__).resolve().parent
root = folder.parents[1]
out = root / 'Assets/Characters/Alien'

SPINE = ['Hips', 'Spine', 'Chest', 'UpperChest', 'Neck', 'Neck1', 'Head']
JOINTS = {
    'Hips': (.02, .03, 1.44), 'Spine': (.0, .04, 1.68), 'Chest': (-.03, .06, 1.98), 'UpperChest': (-.045, .09, 2.28),
    'Neck': (-.058, .135, 2.70), 'Neck1': (-.062, .10, 2.88), 'Head': (-.064, .07, 3.04), 'HeadEnd': (-.065, .03, 3.50),
    # the alien's right (x < 0)
    'RightShoulder': (-.16, .12, 2.52), 'RightUpperArm': (-.385, .13, 2.56), 'RightLowerArm': (-.64, .145, 1.93),
    'RightHand': (-.905, -.07, 1.28), 'RightHandEnd': (-.92, -.12, 1.12),
    'RightUpperLeg': (-.19, -.02, 1.40), 'RightLowerLeg': (-.42, -.136, .945), 'RightFoot': (-.246, .255, .55),
    'RightToes': (-.45, .03, .10), 'RightToesEnd': (-.52, -.33, .03),
    'RightFingerIn': [(-.86, -.15, 1.15), (-.775, -.21, 1.06), (-.745, -.24, .955), (-.73, -.24, .75)],
    'RightFingerMid': [(-.955, -.15, 1.10), (-.958, -.212, .965), (-.907, -.24, .79), (-.75, -.238, .51)],
    'RightFingerOut': [(-1.02, -.07, 1.09), (-1.05, -.095, 1.0), (-1.063, -.12, .835), (-.98, -.105, .57)],
    # the alien's left (x > 0)
    'LeftShoulder': (.07, .12, 2.52), 'LeftUpperArm': (.265, .13, 2.56), 'LeftLowerArm': (.55, .145, 1.93),
    'LeftHand': (.875, -.07, 1.26), 'LeftHandEnd': (.90, -.125, 1.09),
    'LeftUpperLeg': (.24, -.02, 1.46), 'LeftLowerLeg': (.44, -.135, 1.02), 'LeftFoot': (.248, .241, .60),
    'LeftToes': (.43, .01, .10), 'LeftToesEnd': (.50, -.35, .03),
    'LeftFingerIn': [(.85, -.16, 1.13), (.775, -.215, 1.045), (.752, -.24, .93), (.735, -.243, .72)],
    'LeftFingerMid': [(.94, -.14, 1.07), (.955, -.212, .92), (.918, -.247, .72), (.80, -.233, .455)],
    'LeftFingerOut': [(1.0, -.07, 1.05), (1.06, -.107, .93), (1.07, -.125, .755), (1.02, -.118, .57)],
}
FINGERS = ['In', 'Mid', 'Out']
CENTRE = -.04          # the upper body stands a little to its right


def ramp(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def unit(v):
    v = np.asarray(v, float)
    return v / np.linalg.norm(v)


def chain(p, joints, soft):
    """Weights (n, bones) of the bones that run from joint to joint. A bone hands over to the next across the plane that
    halves the joint between them, over 'soft' metres either side. Further down the chain never counts for more than
    the joint before it, so they always add up to one."""
    J = [np.asarray(j, float) for j in joints]
    dirs = [unit(b - a) for a, b in zip(J, J[1:])]
    past = [np.ones(len(p))]
    for i in range(1, len(dirs)):
        normal = unit(dirs[i - 1] + dirs[i])
        past.append(np.minimum(past[-1], ramp((p - J[i]) @ normal, -soft[i - 1], soft[i - 1])))
    past.append(np.zeros(len(p)))
    return np.stack([a - b for a, b in zip(past, past[1:])], 1)


def to_line(p, a, b):
    """Distance from each point to the segment a-b."""
    a, b = np.asarray(a, float), np.asarray(b, float)
    d = b - a
    t = np.clip((p - a) @ d / (d @ d), 0, 1)
    return np.linalg.norm(p - a - np.outer(t, d), axis=1)


def settle(co, j, reach=.05, band=.02):
    """A measured joint, moved to the middle of the limb's cross-section at its own height."""
    j = np.array(j, float)
    for _ in range(3):
        near = (np.abs(co[:, 2] - j[2]) < band) & (np.hypot(co[:, 0] - j[0], co[:, 1] - j[1]) < reach)
        if near.sum() < 6: break
        q = co[near]
        j[0] = (q[:, 0].min() + q[:, 0].max()) / 2; j[1] = (q[:, 1].min() + q[:, 1].max()) / 2
    return tuple(j)


def colours(me, n):
    """Colour of each vertex, averaged over its face corners so a UV seam can't spoil it."""
    img = bpy.data.images.load(str(folder / 'Alien_Color.png'))
    w, h = img.size
    px = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(h, w, 4)
    loops = len(me.loops)
    uv = np.empty(loops * 2); me.uv_layers[0].data.foreach_get('uv', uv); uv = uv.reshape(loops, 2)
    vi = np.empty(loops, np.int32); me.loops.foreach_get('vertex_index', vi)
    # pull each corner a little toward its face centre, away from the island's edge
    centre = np.zeros((loops, 2))
    for poly in me.polygons:
        idx = list(poly.loop_indices); centre[idx] = uv[idx].mean(0)
    at = uv * .7 + centre * .3
    c = px[np.clip((at[:, 1] * h).astype(int), 0, h - 1), np.clip((at[:, 0] * w).astype(int), 0, w - 1), :3]
    col = np.zeros((n, 3)); count = np.zeros(n)
    np.add.at(col, vi, c); np.add.at(count, vi, 1)
    return col / np.maximum(count, 1)[:, None]


def weights(co, col, J, log):
    n = len(co)
    r, g, b = col[:, 0], col[:, 1], col[:, 2]
    bright = col.max(1)
    skin = (g > r * 1.12) & (np.abs(g - b) < .3 * bright) & (bright > .1)
    claw = bright < .11
    cloth = ~skin & ~claw
    print('skin', int(skin.sum()), 'cloth', int(cloth.sum()), 'dark', int(claw.sum()), file=log)
    W = {}
    x, y, z = co[:, 0], co[:, 1], co[:, 2]

    # ── limbs: how much of each vertex belongs to an arm or a leg ──
    arm, leg = {}, {}
    for side, sx in (('Right', -1), ('Left', 1)):
        sh, el, wr = (np.array(J[side + k]) for k in ('UpperArm', 'LowerArm', 'Hand'))
        along = (co - sh) @ unit(el - sh)
        away = np.minimum(to_line(co, sh, el), to_line(co, el, wr))
        upper = ramp(along, -.05, .15) * (1 - ramp(away, .12, .19))
        # below the sleeve there is clear air between the arm and the body
        divide = np.interp(z, [.4, 1.4, 2.1, 2.16], [.62, .62, .46, .46])
        lower = ((x - CENTRE) * sx > divide) & (z > .4) & (z < 2.16)
        arm[side] = np.maximum(upper * (z > 2.05) * ((x - CENTRE) * sx > .2), lower.astype(float))
    for side, sx in (('Right', -1), ('Left', 1)):
        hip, knee = np.array(J[side + 'UpperLeg']), np.array(J[side + 'LowerLeg'])
        along = (co - hip) @ unit(knee - hip)
        mine = ramp((x - J['Hips'][0]) * sx, -.02, .06)
        leg[side] = mine * ramp(along, -.02, .22) * (1 - arm['Right']) * (1 - arm['Left'])
    body = np.clip(1 - arm['Right'] - arm['Left'] - leg['Right'] - leg['Left'], 0, 1)

    # ── spine, neck and head ──
    T = chain(co, [J[k] for k in SPINE] + [J['HeadEnd']], [.12, .12, .12, .06, .05, .035])
    T = dict(zip(SPINE, T.T))
    # the muzzle hangs lower than the back of the skull
    face = ramp(-y, .0, .08) * ramp(z, 2.93, 2.99)
    for k in ('Neck', 'Neck1'):
        T['Head'] = T['Head'] + T[k] * face; T[k] = T[k] * (1 - face)
    # teeth, gums and the inside of the mouth reach back into the neck, and belong to the head
    mouth = (~skin) & ((z > 3.0) | ((z > 2.93) & (np.abs(x - J['Head'][0]) < .1) & (y < .1)))
    for k in ('Neck', 'Neck1'):
        T['Head'] = T['Head'] + T[k] * mouth; T[k] = T[k] * ~mouth
    # the collar sits on the shoulders, whatever the neck does
    for k in ('Neck', 'Neck1', 'Head'):
        stay = T[k] * cloth * (z < 3.0) * ~mouth
        T['UpperChest'] = T['UpperChest'] + stay; T[k] = T[k] - stay
    for k in SPINE: W[k] = T[k] * body
    for side, sx in (('Right', -1), ('Left', 1)):
        cap = ramp((x - CENTRE) * sx, .14, .26) * ramp(z, 2.3, 2.5) * .7
        share = (W['UpperChest'] + W['Chest']) * cap
        W[side + 'Shoulder'] = share
        for k in ('UpperChest', 'Chest'): W[k] = W[k] * (1 - cap)

    # ── arms, hands and fingers ──
    for side in ('Right', 'Left'):
        A = chain(co, [J[side + k] for k in ('UpperArm', 'LowerArm', 'Hand', 'HandEnd')], [.09, .06])
        W[side + 'UpperArm'] = A[:, 0] * arm[side]; W[side + 'LowerArm'] = A[:, 1] * arm[side]
        hand = A[:, 2] * arm[side]
        lines = [J[side + 'Finger' + f] for f in FINGERS]
        far = np.stack([np.minimum.reduce([to_line(co, a, b) for a, b in zip(L, L[1:])]) for L in lines], 1)
        nearest = far.argmin(1)
        palm = hand.copy()
        for k, f in enumerate(FINGERS):
            L = [np.array(q) for q in lines[k]]
            mine = (nearest == k)
            out_ = ramp((co - L[0]) @ unit(L[1] - L[0]), -.02, .025) * mine
            F = chain(co, L, [.022, .012])
            for i in range(3): W[f'{side}Finger{f}{i + 1}'] = hand * out_ * F[:, i]
            palm = palm - hand * out_
        W[side + 'Hand'] = palm

    # ── legs ──
    for side in ('Right', 'Left'):
        L = chain(co, [J[side + k] for k in ('UpperLeg', 'LowerLeg', 'Foot', 'Toes', 'ToesEnd')], [.09, .07, .05])
        for i, k in enumerate(('UpperLeg', 'LowerLeg', 'Foot', 'Toes')): W[side + k] = L[:, i] * leg[side]
    # what is left of the hips' share below the legs' own start
    W['Hips'] = W['Hips'] + np.clip(1 - sum(W.values()), 0, 1)
    total = sum(W.values())
    assert total.min() > .5, float(total.min())
    return {k: v / total for k, v in W.items()}, cloth, claw


def build(log, pose):
    bpy.ops.wm.open_mainfile(filepath=str(folder / 'AlienMesh.blend'))
    obj = bpy.data.objects['AlienMesh']
    me = obj.data
    n = len(me.vertices)
    co = np.empty(n * 3); me.vertices.foreach_get('co', co); co = co.reshape(n, 3)
    J = {}
    for k, v in JOINTS.items():
        if isinstance(v, list): J[k] = [settle(co, q, .045) if 0 < i < 3 else q for i, q in enumerate(v)]
        elif any(s in k for s in ('LowerArm', 'Hand', 'LowerLeg', 'Foot')) and 'End' not in k: J[k] = settle(co, v, .11, .03)
        else: J[k] = v
    for k in sorted(J): print(k, np.round(J[k], 3).tolist(), file=log)

    arm = bpy.data.armatures.new('Alien')
    rig = bpy.data.objects.new('Alien', arm)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm.edit_bones

    def bone(name, head, tail, parent=None, deform=True):
        b = eb.new(name); b.head = head; b.tail = tail; b.use_deform = deform
        if parent: b.parent = eb[parent]
        return b

    names = SPINE + ['HeadEnd']
    for i, k in enumerate(SPINE): bone(k, J[k], J[names[i + 1]], SPINE[i - 1] if i else None)
    stub = lambda a, b, length=.06: Vector(b) + (Vector(b) - Vector(a)).normalized() * length
    bone('HeadEnd', J['HeadEnd'], stub(J['Head'], J['HeadEnd']), 'Head', False)
    for side in ('Right', 'Left'):
        s = lambda k: side + k
        bone(s('Shoulder'), J[s('Shoulder')], J[s('UpperArm')], 'UpperChest')
        bone(s('UpperArm'), J[s('UpperArm')], J[s('LowerArm')], s('Shoulder'))
        bone(s('LowerArm'), J[s('LowerArm')], J[s('Hand')], s('UpperArm'))
        bone(s('Hand'), J[s('Hand')], J[s('HandEnd')], s('LowerArm'))
        for f in FINGERS:
            L = J[s('Finger' + f)]
            for i in range(3): bone(f'{side}Finger{f}{i + 1}', L[i], L[i + 1], f'{side}Finger{f}{i}' if i else s('Hand'))
            bone(f'{side}Finger{f}Tip', L[3], stub(L[2], L[3], .03), f'{side}Finger{f}3', False)
        bone(s('UpperLeg'), J[s('UpperLeg')], J[s('LowerLeg')], 'Hips')
        bone(s('LowerLeg'), J[s('LowerLeg')], J[s('Foot')], s('UpperLeg'))
        bone(s('Foot'), J[s('Foot')], J[s('Toes')], s('LowerLeg'))
        bone(s('Toes'), J[s('Toes')], J[s('ToesEnd')], s('Foot'))
        bone(s('ToesEnd'), J[s('ToesEnd')], stub(J[s('Toes')], J[s('ToesEnd')], .03), s('Toes'), False)
    bpy.ops.armature.select_all(action='SELECT')
    bpy.ops.armature.calculate_roll(type='GLOBAL_NEG_Y')
    bpy.ops.object.mode_set(mode='OBJECT')

    W, cloth, claw = weights(co, colours(me, n), J, log)
    order = [b.name for b in arm.bones if b.use_deform]
    assert set(W) <= set(order), set(W) - set(order)
    allw = np.stack([W.get(k, np.zeros(n)) for k in order], 1)
    top = np.argsort(-allw, 1)[:, :4]
    obj.vertex_groups.clear()
    groups = [obj.vertex_groups.new(name=k) for k in order]
    for i in range(n):
        ws = allw[i, top[i]]; total = ws.sum()
        for bi, w in zip(top[i], ws):
            if w > 1e-3: groups[bi].add([i], float(w / total), 'REPLACE')
    for k, v in zip(order, allw.T): print('weight', k, round(float(v.sum()), 1), file=log)

    while me.color_attributes: me.color_attributes.remove(me.color_attributes[0])
    mask = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    vi = np.empty(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', vi)
    rgba = np.zeros((len(me.loops), 4)); rgba[:, 0] = cloth[vi]; rgba[:, 1] = claw[vi]; rgba[:, 3] = 1
    mask.data.foreach_set('color', rgba.ravel())

    obj.name = 'AlienBody'; me.name = 'AlienBody'
    obj.parent = rig
    obj.modifiers.new('Skeleton', 'ARMATURE').object = rig
    bpy.context.view_layer.update()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(folder / 'Alien.blend'), compress=True, relative_remap=True)

    out.mkdir(parents=True, exist_ok=True)
    for k in ('Color', 'Normal', 'Rough'):
        (out / f'Alien_{k}.png').write_bytes((folder / f'Alien_{k}.png').read_bytes())
    bpy.ops.object.select_all(action='DESELECT'); rig.select_set(True); obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(out / 'Alien.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
        add_leaf_bones=False, bake_anim=False, apply_scale_options='FBX_SCALE_UNITS', path_mode='STRIP',
        mesh_smooth_type='OFF', colors_type='SRGB', use_tspace=False)
    print('bones', len(arm.bones), 'deforming', len(order), 'triangles', len(me.polygons), 'vertices', n, file=log)
    if pose: poses(rig, log)


def poses(rig, log):
    import preview
    pb = rig.pose.bones

    def turn(name, x=0, y=0, z=0):
        """Degrees about the world axes (x: nod forward is +, z: turn to its left is +)."""
        b = pb[name]
        q = Quaternion((0, 0, 1), math.radians(z)) @ Quaternion((0, 1, 0), math.radians(y)) @ Quaternion((1, 0, 0), math.radians(-x))
        rest = b.bone.matrix_local.to_quaternion()
        b.rotation_mode = 'QUATERNION'
        b.rotation_quaternion = rest.inverted() @ q @ rest

    def clear():
        for b in pb: b.rotation_mode = 'QUATERNION'; b.rotation_quaternion = (1, 0, 0, 0)

    sets = {
        'hunch': lambda: [turn('Spine', 14), turn('Chest', 14), turn('UpperChest', 12), turn('Neck', -14), turn('Neck1', -12), turn('Head', -8, z=35),
                          turn('RightUpperArm', 55), turn('RightLowerArm', 45), turn('LeftUpperArm', 30, y=-25), turn('LeftLowerArm', 70)],
        'legs': lambda: [turn('RightUpperLeg', 45), turn('RightLowerLeg', -70), turn('RightFoot', 35), turn('RightToes', -30),
                         turn('LeftUpperLeg', -30), turn('LeftLowerLeg', -25), turn('LeftFoot', 40), turn('LeftToes', 40), turn('Head', z=-50), turn('Neck', y=15)],
        'hands': lambda: [turn(f'{s}Finger{f}{i}', 38 if i < 3 else 20) for s in ('Right', 'Left') for f in FINGERS for i in (1, 2, 3)]
                         + [turn('RightHand', 40), turn('LeftHand', -30), turn('RightLowerArm', 30), turn('LeftShoulder', y=-18), turn('RightShoulder', y=18)],
    }
    for name, apply in sets.items():
        clear(); apply()
        bpy.context.view_layer.update()
        if name == 'hands': preview.shoot(root / f'Logs/alien_pose_{name}.png', ['front', 'left', 'side', 'back'], size=600)
        else: preview.shoot(root / f'Logs/alien_pose_{name}.png', ['front', 'quarter', 'side', 'back'], size=600)
        print('posed', name, file=log); log.flush()
    clear()


if __name__ == '__main__':
    sys.path.insert(0, str(folder))
    args = sys.argv[sys.argv.index('--') + 1:]
    with open(args[0], 'w') as log:
        try:
            assert bpy.app.background
            build(log, '--pose' in args)
            print('BLENDER OK', file=log)
        except Exception:
            traceback.print_exc(file=log)
            print('BLENDER FAILED', file=log)
