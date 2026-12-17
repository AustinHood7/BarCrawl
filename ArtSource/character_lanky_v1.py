"""
BarCrawl player character "Lanky" (run headless):
    blender --background --factory-startup --python ArtSource/character.py

Builds ArtSource/Character.blend and exports Assets/Characters/Lanky/Lanky.fbx:
  • a lanky, soft, rounded body (noodle limbs, bean head with just two bean eyes, chunky shoes), smooth-skinned to a
    humanoid skeleton with Mixamo-style bone names, in a T-pose, so Unity's Humanoid avatar maps it
    and every existing Mixamo clip retargets onto it;
  • outfit pieces as separate skinned meshes (hair, hats, jacket, scarf, tie, glasses, backpack)
    that CharacterOutfit toggles per player;
  • a keyframed in-place walk cycle ("Walk", 1 s loop): leg IK keeps the planted foot fixed
    (stride 0.6 m per half-cycle = 1.2 m/s), bouncy hips, big arm swing, shoulder counter-twist.

Conventions: metres, front faces Blender -Y (Unity +Z), character's left is +X, feet on z = 0.
Material names are slot names (Skin, Shirt, Pants, Shoes, Sole, Pupil (eyes), Hair, Hat, Pack, ...);
Unity colours them at runtime. Re-run to rebuild from scratch.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix, Quaternion

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BLEND = os.path.join(ROOT, "ArtSource", "Character.blend")
OUT_DIR = os.path.join(ROOT, "Assets", "Characters", "Lanky")
FBX = os.path.join(OUT_DIR, "Lanky.fbx")
FPS = 30

COLORS = {  # muted defaults; CharacterOutfit recolours at runtime
    "Pack": (0.35, 0.33, 0.25), "Strap": (0.12, 0.12, 0.12),
    "Skin": (0.8, 0.62, 0.5), "Shirt": (0.55, 0.3, 0.3), "Pants": (0.15, 0.22, 0.4), "Shoes": (0.75, 0.73, 0.68),
    "Sole": (0.1, 0.1, 0.1), "EyeWhite": (0.95, 0.95, 0.95), "Pupil": (0.02, 0.02, 0.02), "Hair": (0.2, 0.12, 0.06),
    "Hat": (0.3, 0.42, 0.33), "Jacket": (0.25, 0.25, 0.28), "Scarf": (0.7, 0.6, 0.1), "Tie": (0.5, 0.05, 0.08),
    "Glass": (0.1, 0.15, 0.2), "Frame": (0.05, 0.05, 0.05), "Mouth": (0.3, 0.05, 0.05), "Party": (0.7, 0.35, 0.55),
}

# ─────────────────────────── skeleton (T-pose) ───────────────────────────
# name: (head, tail, parent)
def side_bones(s, sign):
    x = lambda v: v * sign
    return {
        f"{s}UpLeg":     ((x(0.10), 0, 0.95), (x(0.10), 0, 0.50), "Hips"),
        f"{s}Leg":       ((x(0.10), 0, 0.50), (x(0.10), 0, 0.10), f"{s}UpLeg"),
        f"{s}Foot":      ((x(0.10), 0, 0.10), (x(0.10), -0.11, 0.03), f"{s}Leg"),
        f"{s}ToeBase":   ((x(0.10), -0.11, 0.03), (x(0.10), -0.21, 0.03), f"{s}Foot"),
        f"{s}Shoulder":  ((x(0.03), 0, 1.44), (x(0.15), 0, 1.45), "Spine2"),
        f"{s}Arm":       ((x(0.15), 0, 1.45), (x(0.45), 0, 1.45), f"{s}Shoulder"),
        f"{s}ForeArm":   ((x(0.45), 0, 1.45), (x(0.72), 0, 1.45), f"{s}Arm"),
        f"{s}Hand":      ((x(0.72), 0, 1.45), (x(0.82), 0, 1.45), f"{s}ForeArm"),
    }

BONES = {
    "Hips":   ((0, 0, 0.95), (0, 0, 1.05), None),
    "Spine":  ((0, 0, 1.05), (0, 0, 1.19), "Hips"),
    "Spine1": ((0, 0, 1.19), (0, 0, 1.32), "Spine"),
    "Spine2": ((0, 0, 1.32), (0, 0, 1.47), "Spine1"),
    "Neck":   ((0, 0, 1.47), (0, 0, 1.57), "Spine2"),
    "Head":   ((0, 0, 1.57), (0, 0, 1.80), "Neck"),
}
BONES.update(side_bones("Left", 1))
BONES.update(side_bones("Right", -1))


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        c = COLORS.get(name, (0.5, 0.5, 0.5))
        m.diffuse_color = (c[0], c[1], c[2], 1)
        # FBX takes the colour from the shader, not the viewport colour.
        try:
            m.use_nodes = True
        except Exception:
            pass
        bsdf = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (c[0], c[1], c[2], 1)
            bsdf.inputs["Roughness"].default_value = 0.15 if name in ("Pupil", "Glass") else 0.85
    return m


def build_armature():
    data = bpy.data.armatures.new("Armature")
    arm = bpy.data.objects.new("Armature", data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = data.edit_bones
    for name, (h, t, _) in BONES.items():
        b = eb.new(name)
        b.head, b.tail = Vector(h), Vector(t)
        # Consistent rolls: bones' local Z points forward (-Y) where possible.
        b.align_roll(Vector((0, -1, 0)) if abs(Vector(t)[1] - Vector(h)[1]) < 0.05 else Vector((0, 0, 1)))
    for name, (_, _, parent) in BONES.items():
        if parent:
            eb[name].parent = eb[parent]
            eb[name].use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')
    return arm


# ─────────────────────────── mesh helpers ───────────────────────────

class Part:
    """A mesh piece with per-vertex bone weights and per-face material names, joined later."""
    def __init__(self):
        self.verts, self.weights, self.faces, self.mats, self.smooth = [], [], [], [], []

    def add_vert(self, p, w):
        self.verts.append(Vector(p))
        self.weights.append(w)
        return len(self.verts) - 1

    def add_face(self, idx, mat, smooth=True):
        self.faces.append(idx)
        self.mats.append(mat)
        self.smooth.append(smooth)


def smoothstep(x):
    x = max(0.0, min(1.0, x))
    return x * x * (3 - 2 * x)


def tube(part, points, bones, radius_fn, mat_fn, seg=12, step=0.02, blend=0.06, cap_start=True, cap_end=True):
    """
    A smooth skinned tube along a polyline. points[i]..points[i+1] belongs to bones[i]; weights blend
    across each joint over ±blend metres. radius_fn(s, total) -> (rx, ry) (rx lateral, ry forward);
    mat_fn(s, pos) -> material name for the band starting at s.
    """
    pts = [Vector(p) for p in points]
    seglen = [(pts[i + 1] - pts[i]).length for i in range(len(pts) - 1)]
    total = sum(seglen)
    joints, acc = [], 0.0
    for L in seglen[:-1]:
        acc += L
        joints.append(acc)

    def at(s):
        acc = 0.0
        for i, L in enumerate(seglen):
            if s <= acc + L or i == len(seglen) - 1:
                t = (s - acc) / L if L > 0 else 0
                return pts[i].lerp(pts[i + 1], t), i
            acc += L

    def direction(s):
        a, _ = at(max(0.0, s - blend))
        b, _ = at(min(total, s + blend))
        d = b - a
        return d.normalized() if d.length > 1e-6 else Vector((0, 0, 1))

    def weights(s):
        _, i = at(s)
        w = {bones[i]: 1.0}
        for j, sj in enumerate(joints):      # joint j sits between bones[j] and bones[j+1]
            if abs(s - sj) < blend:
                k = smoothstep(0.5 + (s - sj) / (2 * blend))
                w = {bones[j]: 1 - k, bones[j + 1]: k}
        return w

    n = max(2, int(math.ceil(total / step)))
    rings = []
    for r in range(n + 1):
        s = total * r / n
        p, _ = at(s)
        d = direction(s)
        fwd = Vector((0, -1, 0))
        ref = fwd if abs(d.dot(fwd)) < 0.9 else Vector((0, 0, 1))
        u = ref.cross(d).normalized()          # lateral
        v = d.cross(u).normalized()            # forward-ish
        rx, ry = radius_fn(s, total)
        w = weights(s)
        ring = []
        for k in range(seg):
            a = 2 * math.pi * k / seg
            ring.append(part.add_vert(p + u * (rx * math.cos(a)) + v * (ry * math.sin(a)), w))
        rings.append((ring, s, p, w))
    for r in range(n):
        ra, s, p, _ = rings[r]
        rb = rings[r + 1][0]
        m = mat_fn(s, p)
        for k in range(seg):
            k2 = (k + 1) % seg
            part.add_face([ra[k], ra[k2], rb[k2], rb[k]], m)
    for idx, flip in ((0, True), (n, False)):
        if (idx == 0 and not cap_start) or (idx == n and not cap_end):
            continue
        ring, s, p, w = rings[idx]
        c = part.add_vert(p, w)
        m = mat_fn(s, p)
        for k in range(seg):
            k2 = (k + 1) % seg
            part.add_face([ring[k2], ring[k], c] if flip else [ring[k], ring[k2], c], m)


def blob(part, center, scale, bone, mat, seg=14, rings=9, smooth=True, rot=None):
    """Ellipsoid rigidly weighted to one bone."""
    c = Vector(center)
    R = rot or Matrix.Identity(3)
    grid = []
    for i in range(rings + 1):
        th = math.pi * i / rings
        row = []
        for k in range(seg if 0 < i < rings else 1):
            ph = 2 * math.pi * k / seg
            local = Vector((math.sin(th) * math.cos(ph) * scale[0], math.sin(th) * math.sin(ph) * scale[1], math.cos(th) * scale[2]))
            row.append(part.add_vert(c + R @ local, {bone: 1.0}))
        grid.append(row)
    for i in range(rings):
        a, b = grid[i], grid[i + 1]
        for k in range(seg):
            k2 = (k + 1) % seg
            if len(a) == 1:
                part.add_face([a[0], b[k2], b[k]][::-1], mat, smooth)
            elif len(b) == 1:
                part.add_face([a[k], a[k2], b[0]][::-1], mat, smooth)
            else:
                part.add_face([a[k], a[k2], b[k2], b[k]][::-1], mat, smooth)


def cuboid(part, center, size, bone, mat, smooth=False):
    c, s = Vector(center), Vector(size) / 2
    idx = [part.add_vert(c + Vector((x * s.x, y * s.y, z * s.z)), {bone: 1.0}) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
    for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        part.add_face([idx[i] for i in f], mat, smooth)


def cone(part, base, tip, r, bone, mat, seg=12):
    b, t = Vector(base), Vector(tip)
    d = (t - b).normalized()
    ref = Vector((1, 0, 0)) if abs(d.x) < 0.9 else Vector((0, 1, 0))
    u = d.cross(ref).normalized(); v = d.cross(u)
    ring = [part.add_vert(b + (u * math.cos(2 * math.pi * k / seg) + v * math.sin(2 * math.pi * k / seg)) * r, {bone: 1.0}) for k in range(seg)]
    tip_i = part.add_vert(t, {bone: 1.0}); base_i = part.add_vert(b, {bone: 1.0})
    for k in range(seg):
        k2 = (k + 1) % seg
        part.add_face([ring[k], ring[k2], tip_i], mat)
        part.add_face([ring[k2], ring[k], base_i], mat)


def to_object(part, name, arm):
    mesh = bpy.data.meshes.new(name)
    mats = sorted(set(part.mats), key=part.mats.index)
    mesh.from_pydata([tuple(v) for v in part.verts], [], part.faces)
    for m in mats:
        mesh.materials.append(material(m))
    for poly, m, sm in zip(mesh.polygons, part.mats, part.smooth):
        poly.material_index = mats.index(m)
        poly.use_smooth = sm
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    groups = {}
    for i, w in enumerate(part.weights):
        for bone, val in w.items():
            if val <= 0.001:
                continue
            g = groups.get(bone) or obj.vertex_groups.new(name=bone)
            groups[bone] = g
            g.add([i], val, 'REPLACE')
    obj.parent = arm
    mod = obj.modifiers.new("Armature", 'ARMATURE')
    mod.object = arm
    return obj


# ─────────────────────────── body ───────────────────────────

def lerp_profile(profile, z):
    """profile: [(z, rx, ry)] sorted by z -> (rx, ry) at z."""
    if z <= profile[0][0]: return profile[0][1:]
    for (z0, a0, b0), (z1, a1, b1) in zip(profile, profile[1:]):
        if z <= z1:
            t = (z - z0) / (z1 - z0)
            t = t * t * (3 - 2 * t)
            return (a0 + (a1 - a0) * t, b0 + (b1 - b0) * t)
    return profile[-1][1:]


TORSO = [(0.86, 0.115, 0.085), (0.95, 0.15, 0.105), (1.05, 0.142, 0.1), (1.18, 0.135, 0.097), (1.32, 0.15, 0.1),
         (1.42, 0.152, 0.098), (1.48, 0.11, 0.08), (1.52, 0.055, 0.055), (1.62, 0.05, 0.05)]

# Head: one smooth bean, no nose/mouth/ears; the face is just two glossy bean eyes.
HEAD_C, HEAD_R = (0, -0.005, 1.705), (0.115, 0.12, 0.15)
EYE_Z, EYE_X, EYE_Y = 1.725, 0.043, -0.118


def body(arm):
    p = Part()
    z0, zs = 0.86, [0.86, 1.05, 1.19, 1.32, 1.47, 1.62]
    tube(p, [(0, 0, z) for z in zs], ["Hips", "Spine", "Spine1", "Spine2", "Neck"],
         lambda s, T: lerp_profile(TORSO, z0 + s), lambda s, pos: "Pants" if pos.z < 1.0 else ("Shirt" if pos.z < 1.5 else "Skin"),
         seg=22, step=0.015, blend=0.05)
    for side, sg in (("Left", 1), ("Right", -1)):
        x = lambda v: v * sg
        tube(p, [(x(0.09), 0, 1.0), (x(0.10), 0, 0.95), (x(0.10), 0, 0.50), (x(0.10), 0, 0.12)],
             ["Hips", f"{side}UpLeg", f"{side}Leg"],
             lambda s, T: (lambda r: (r, r))(0.085 - 0.028 * min(1, s / T) ** 0.8),
             lambda s, pos: "Pants", seg=16, step=0.02, blend=0.06, cap_start=False)
        tube(p, [(x(0.08), 0, 1.44), (x(0.15), 0, 1.45), (x(0.45), 0, 1.45), (x(0.72), 0, 1.45)],
             [f"{side}Shoulder", f"{side}Arm", f"{side}ForeArm"],
             lambda s, T: (lambda r: (r, r))(0.058 - 0.018 * s / T),
             lambda s, pos: "Shirt" if abs(pos.x) < 0.30 else "Skin", seg=16, step=0.02, blend=0.05, cap_start=False)
        # Round mitten + thumb.
        blob(p, (x(0.79), -0.005, 1.445), (0.068, 0.045, 0.052), f"{side}Hand", "Skin", seg=20, rings=12)
        blob(p, (x(0.75), -0.045, 1.455), (0.028, 0.024, 0.024), f"{side}Hand", "Skin", seg=14, rings=8)
        # Chunky rounded shoes with a soft sole.
        blob(p, (x(0.10), -0.03, 0.07), (0.07, 0.105, 0.065), f"{side}Foot", "Shoes", seg=20, rings=12)
        blob(p, (x(0.10), -0.15, 0.058), (0.074, 0.09, 0.055), f"{side}ToeBase", "Shoes", seg=20, rings=12)
        blob(p, (x(0.10), -0.08, 0.016), (0.072, 0.15, 0.018), f"{side}Foot", "Sole", seg=20, rings=8)
        # Bean eyes.
        blob(p, (x(EYE_X), EYE_Y, EYE_Z), (0.019, 0.012, 0.034), "Head", "Pupil", seg=16, rings=10)
    blob(p, HEAD_C, HEAD_R, "Head", "Skin", seg=28, rings=18)
    return to_object(p, "Body", arm)


# ─────────────────────────── outfits ───────────────────────────

def outfits(arm):
    objs = []
    hx, hy, hz = HEAD_R

    p = Part()   # messy hair: a cluster of soft blobs
    for (x, y, z, r) in ((0, 0.01, 1.85, 0.09), (0.065, 0.02, 1.83, 0.065), (-0.065, 0.03, 1.83, 0.065), (0, 0.075, 1.80, 0.075),
                         (0.045, -0.065, 1.84, 0.055), (-0.05, -0.055, 1.84, 0.055), (0.085, 0.05, 1.77, 0.05), (-0.085, 0.05, 1.77, 0.05)):
        blob(p, (x, y, z), (r, r, r * 0.8), "Head", "Hair", seg=16, rings=10)
    objs.append(to_object(p, "Hair_Messy", arm))

    p = Part()   # short hair cap with a soft fringe
    blob(p, (0, 0.008, 1.755), (hx + 0.007, hy + 0.008, 0.115), "Head", "Hair", seg=28, rings=16)
    blob(p, (0, -0.085, 1.825), (0.075, 0.03, 0.025), "Head", "Hair", seg=16, rings=8)
    objs.append(to_object(p, "Hair_Short", arm))

    p = Part()   # beanie with a rolled band and a pom
    blob(p, (0, 0.003, 1.785), (hx + 0.01, hy + 0.01, 0.105), "Head", "Hat", seg=28, rings=16)
    tube(p, [(0, 0, 1.74), (0, 0, 1.785)], ["Head"], lambda s, T: (hx + 0.016, hy + 0.016), lambda s, q: "Hat", seg=28, step=0.015)
    blob(p, (0, 0.0, 1.895), (0.035, 0.035, 0.033), "Head", "Hat", seg=16, rings=10)
    objs.append(to_object(p, "Hat_Beanie", arm))

    p = Part()   # cap: dome + rounded peak
    blob(p, (0, 0.008, 1.775), (hx + 0.008, hy + 0.008, 0.1), "Head", "Hat", seg=28, rings=16)
    blob(p, (0, -0.145, 1.78), (0.1, 0.08, 0.01), "Head", "Hat", seg=24, rings=8)
    objs.append(to_object(p, "Hat_Cap", arm))

    p = Part()   # party hat
    cone(p, (0, 0.0, 1.83), (0.02, 0.0, 2.06), 0.075, "Head", "Party", seg=24)
    blob(p, (0.02, 0, 2.07), (0.028, 0.028, 0.028), "Head", "Hat", seg=14, rings=8)
    objs.append(to_object(p, "Hat_Party", arm))

    p = Part()   # open jacket: torso shell + full sleeves
    jacket = [(z, rx + 0.016, ry + 0.016) for (z, rx, ry) in TORSO if 0.95 <= z <= 1.48]
    tube(p, [(0, 0, z) for z in (0.97, 1.05, 1.19, 1.32, 1.47)], ["Hips", "Spine", "Spine1", "Spine2"],
         lambda s, T: lerp_profile(jacket, 0.97 + s), lambda s, q: "Jacket", seg=22, step=0.015, blend=0.05)
    for side, sg in (("Left", 1), ("Right", -1)):
        x = lambda v: v * sg
        tube(p, [(x(0.08), 0, 1.44), (x(0.15), 0, 1.45), (x(0.45), 0, 1.45), (x(0.69), 0, 1.45)],
             [f"{side}Shoulder", f"{side}Arm", f"{side}ForeArm"],
             lambda s, T: (lambda r: (r, r))(0.07 - 0.018 * s / T), lambda s, q: "Jacket", seg=16, step=0.02, blend=0.05)
    objs.append(to_object(p, "Jacket", arm))

    p = Part()   # chunky scarf + soft tail
    tube(p, [(0, 0, 1.47), (0, 0, 1.54)], ["Neck"], lambda s, T: (0.078, 0.072), lambda s, q: "Scarf", seg=22, step=0.015)
    blob(p, (0.045, -0.1, 1.39), (0.035, 0.014, 0.1), "Spine2", "Scarf", seg=16, rings=10)
    objs.append(to_object(p, "Scarf", arm))

    p = Part()   # tie: rounded knot + long soft blade
    blob(p, (0, -0.105, 1.45), (0.022, 0.012, 0.02), "Spine2", "Tie", seg=14, rings=8)
    blob(p, (0, -0.104, 1.32), (0.026, 0.008, 0.11), "Spine1", "Tie", seg=14, rings=10)
    objs.append(to_object(p, "Tie", arm))

    p = Part()   # round glasses in front of the bean eyes
    for sg in (1, -1):
        tube(p, [(sg * EYE_X, EYE_Y - 0.016, EYE_Z), (sg * EYE_X, EYE_Y - 0.022, EYE_Z)], ["Head"], lambda s, T: (0.033, 0.033),
             lambda s, q: "Frame", seg=20, step=0.006)
        blob(p, (sg * EYE_X, EYE_Y - 0.021, EYE_Z), (0.031, 0.004, 0.031), "Head", "Glass", seg=20, rings=6)
        tube(p, [(sg * 0.076, EYE_Y - 0.018, EYE_Z), (sg * (hx + 0.003), 0.0, EYE_Z + 0.005)], ["Head"],
             lambda s, T: (0.004, 0.004), lambda s, q: "Frame", seg=8, step=0.02)
    tube(p, [(-0.012, EYE_Y - 0.02, EYE_Z + 0.004), (0.012, EYE_Y - 0.02, EYE_Z + 0.004)], ["Head"],
         lambda s, T: (0.004, 0.004), lambda s, q: "Frame", seg=8, step=0.006)
    objs.append(to_object(p, "Glasses", arm))

    p = Part()   # chunky backpack with straps
    blob(p, (0, 0.165, 1.27), (0.125, 0.065, 0.16), "Spine2", "Pack", seg=24, rings=14)
    blob(p, (0, 0.225, 1.22), (0.085, 0.025, 0.08), "Spine1", "Pack", seg=18, rings=10)
    for sg in (1, -1):
        tube(p, [(sg * 0.075, 0.12, 1.42), (sg * 0.085, -0.02, 1.47), (sg * 0.09, -0.11, 1.38), (sg * 0.09, -0.1, 1.2)],
             ["Spine2", "Spine2", "Spine2"], lambda s, T: (0.016, 0.006), lambda s, q: "Strap", seg=10, step=0.02)
    objs.append(to_object(p, "Backpack", arm))
    return objs


# ─────────────────────────── walk cycle ───────────────────────────

def rot(axis, deg):
    return Quaternion(Vector(axis), math.radians(deg))


def basis_rotation(dir_rest, fwd_rest, dir_new, fwd_new):
    """Rotation taking an orthonormal frame (dir, fwd) at rest to (dir_new, fwd_new)."""
    def frame(d, f):
        d = d.normalized()
        f = (f - d * f.dot(d)).normalized()
        h = d.cross(f)
        return Matrix((h, d, f)).transposed()
    return (frame(dir_new, fwd_new) @ frame(dir_rest, fwd_rest).transposed()).to_quaternion()


def two_bone(hip, ankle, a, b, pole):
    d = ankle - hip
    dist = min(d.length, (a + b) * 0.999)
    dn = d.normalized()
    cos1 = max(-1.0, min(1.0, (a * a + dist * dist - b * b) / (2 * a * dist)))
    s1 = math.sqrt(max(0.0, 1 - cos1 * cos1))
    pn = (pole - dn * pole.dot(dn)).normalized()
    knee = hip + (dn * cos1 + pn * s1) * a
    foot = hip + dn * dist
    return knee, foot


def walk_pose(phase, arm):
    """World-delta rotations (W) per bone and the hips offset for one phase of the walk."""
    L, lift, cyc = 0.6, 0.13, 2 * math.pi * phase
    W = {}
    hips_off = Vector((0.028 * math.sin(cyc), 0.0, -0.045 - 0.028 * math.cos(2 * cyc)))
    hips_twist = -7 * math.cos(cyc)
    hips_roll = 4 * math.sin(cyc)              # dips toward the swing leg
    W["Hips"] = rot((0, 0, 1), hips_twist) @ rot((0, 1, 0), hips_roll)

    hips_head = Vector(BONES["Hips"][0])
    fwd = Vector((0, -1, 0))
    for side, sg, ph in (("Left", 1, phase), ("Right", -1, (phase + 0.5) % 1.0)):
        if ph < 0.5:                       # stance: planted foot slides back at constant speed
            y, z, pitch = -L / 2 + L * (ph / 0.5), 0.10, 0.0
        else:                              # swing: ease forward, lifted
            sw = (ph - 0.5) / 0.5
            e = 0.5 - 0.5 * math.cos(math.pi * sw)
            y, z = L / 2 - L * e, 0.10 + lift * math.sin(math.pi * sw)
            pitch = 25 * math.sin(math.pi * min(1, sw * 1.6)) * (1 - sw) - 10 * max(0, sw - 0.8) / 0.2
        hip_rest = Vector(BONES[f"{side}UpLeg"][0])
        hip = hips_off + hips_head + W["Hips"] @ (hip_rest - hips_head)
        ankle = Vector((sg * 0.095, y, z))
        a = (Vector(BONES[f"{side}UpLeg"][1]) - hip_rest).length
        b = (Vector(BONES[f"{side}Leg"][1]) - Vector(BONES[f"{side}Leg"][0])).length
        knee, foot = two_bone(hip, ankle, a, b, fwd)
        down = Vector((0, 0, -1))
        W[f"{side}UpLeg"] = basis_rotation(down, fwd, knee - hip, fwd)
        W[f"{side}Leg"] = basis_rotation(down, fwd, foot - knee, fwd)
        W[f"{side}Foot"] = rot((1, 0, 0), pitch)   # flat while planted, toe-off / heel strike in swing
        W[f"{side}ToeBase"] = W[f"{side}Foot"]

    # Upper body: lean, shoulder counter-twist, bob-in-head.
    R = {}
    R["Spine"] = rot((1, 0, 0), 4) @ rot((0, 0, 1), -hips_twist * 0.8)
    R["Spine1"] = rot((0, 0, 1), -hips_twist * 0.6) @ rot((0, 1, 0), -hips_roll * 0.6)
    R["Spine2"] = rot((0, 0, 1), -hips_twist * 0.6) @ rot((1, 0, 0), 2)
    R["Neck"] = rot((0, 0, 1), hips_twist * 0.4) @ rot((1, 0, 0), -3)
    R["Head"] = rot((0, 0, 1), hips_twist * 0.3) @ rot((1, 0, 0), -2 + 2 * math.cos(2 * cyc)) @ rot((0, 1, 0), -hips_roll * 0.4)

    swing = 32 * math.cos(cyc)                 # left arm back when the left leg is forward
    for side, sg in (("Left", 1), ("Right", -1)):
        s = swing * sg
        R[f"{side}Shoulder"] = rot((0, 1, 0), sg * -6)
        R[f"{side}Arm"] = rot((1, 0, 0), s) @ rot((0, 1, 0), sg * 72)
        forward = max(0.0, -s) / 32.0           # 0..1 how far forward the arm is
        R[f"{side}ForeArm"] = rot((0, 0, 1), -sg * (18 + 30 * forward))
        R[f"{side}Hand"] = rot((0, 1, 0), sg * 10)
    return W, R, hips_off


def apply_pose(arm, W_world, R_local, hips_off):
    """Convert world-delta (W) or local rest-frame (R) rotations to pose quaternions, root first."""
    acc = {}
    order = list(BONES.keys())
    order.sort(key=lambda n: depth(n))
    for name in order:
        parent = BONES[name][2]
        Wp = acc.get(parent, Quaternion()) if parent else Quaternion()
        if name in W_world:
            Wb = W_world[name]
        else:
            Wb = Wp @ R_local.get(name, Quaternion())
        acc[name] = Wb
        R = Wp.inverted() @ Wb
        rest = arm.data.bones[name].matrix_local.to_quaternion()
        pb = arm.pose.bones[name]
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = rest.inverted() @ R @ rest
        if name == "Hips":
            pb.location = rest.inverted() @ hips_off
        else:
            pb.location = (0, 0, 0)


def depth(name):
    d, p = 0, BONES[name][2]
    while p:
        d += 1
        p = BONES[p][2]
    return d


def make_walk(arm):
    act = bpy.data.actions.new("Walk")
    arm.animation_data_create()
    arm.animation_data.action = act
    frames = FPS  # 1 s loop
    for f in range(frames + 1):
        W, R, off = walk_pose((f % frames) / frames, arm)
        apply_pose(arm, W, R, off)
        for pb in arm.pose.bones:
            pb.keyframe_insert("rotation_quaternion", frame=f)
            if pb.name == "Hips":
                pb.keyframe_insert("location", frame=f)
    act.use_fake_user = True
    act.frame_range = (0, frames)
    return act


def make_tpose(arm):
    act = bpy.data.actions.new("TPose")
    if arm.animation_data is None:
        arm.animation_data_create()
    arm.animation_data.action = act
    for pb in arm.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = Quaternion()
        pb.location = (0, 0, 0)
        pb.keyframe_insert("rotation_quaternion", frame=0)
        pb.keyframe_insert("location", frame=0)
        pb.keyframe_insert("rotation_quaternion", frame=1)
    act.use_fake_user = True
    return act


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS
    os.makedirs(OUT_DIR, exist_ok=True)
    arm = build_armature()
    meshes = [body(arm)] + outfits(arm)

    tpose = make_tpose(arm)
    walk = make_walk(arm)
    bpy.context.scene.frame_start, bpy.context.scene.frame_end = 0, FPS
    # Leave the rig in its T-pose so the FBX's scene pose (what Unity builds the avatar from) is the T-pose.
    arm.animation_data.action = tpose
    bpy.context.scene.frame_set(0)

    bpy.ops.object.select_all(action='DESELECT')
    arm.select_set(True)
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(
        filepath=FBX, use_selection=True, object_types={'ARMATURE', 'MESH'},
        axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False,
        mesh_smooth_type='FACE', add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
        use_armature_deform_only=True, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True, bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0, path_mode='STRIP')

    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    with open(os.path.join(ROOT, "Logs", "character.txt"), "w") as f:
        f.write(f"Lanky: {len(BONES)} bones, actions {[a.name for a in bpy.data.actions]}\n")
        for m in meshes:
            f.write(f"  {m.name:12s} {len(m.data.vertices):5d} verts {len(m.data.polygons):5d} faces  mats={[s.material.name for s in m.material_slots]}\n")
        dims = meshes[0].dimensions
        f.write(f"Body size {dims.x:.2f} x {dims.y:.2f} x {dims.z:.2f} m\n")


main()
