"""
BarCrawl player characters (run headless):
    blender --background --factory-startup --python ArtSource/character.py

Builds ArtSource/Character.blend, Assets/Characters/Lanky/Lanky.fbx and the face atlas
Assets/Characters/Lanky/Textures/FaceAtlas.png:
  • two simple, chunky, matte bodies, Body_Man and Body_Woman, on ONE humanoid skeleton (Mixamo-style bone
    names, T-pose) so Unity's Humanoid avatar maps it and every Mixamo clip retargets onto both;
  • a "Face" patch on the head, textured from a 4×4 atlas (columns sober / tipsy / wasted / KO, rows man / woman repeated with closed eyes)
    that CharacterOutfit scrolls at runtime (eyes, brows and mouth are all in the texture);
  • modular clothing as separate skinned meshes, every piece in the FBX and toggled with SetActive:
    Hair_*, Top_*_M/_W, Bottom_*_M/_W, Shoes_*, Hat_*, Glasses_*, Acc_*[_M/_W]
    (a _M/_W suffix = fitted to that body; no suffix = fits both);
  • a keyframed in-place walk cycle ("Walk", 1 s loop).

Conventions: metres, front faces Blender -Y (Unity +Z), character's left is +X, feet on z = 0.
Material names are slot names (Skin, Face, Hair, Top, Under, Trim, Bottom, Shoe, Sole, Hat, Frame, Glass,
Shade, Pack, Strap, Scarf, Tie, Chain, Phones); Unity colours them at runtime. Re-run to rebuild from scratch.
Room for later bodies (e.g. Body_Alien): same rig, its own Body_ mesh and, if needed, _A clothing variants.
"""
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector, Matrix, Quaternion

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BLEND = os.path.join(ROOT, "ArtSource", "Character.blend")
OUT_DIR = os.path.join(ROOT, "Assets", "Characters", "Lanky")
FBX = os.path.join(OUT_DIR, "Lanky.fbx")
FACE_PNG = os.path.join(OUT_DIR, "Textures", "FaceAtlas.png")
FPS = 30

COLORS = {  # defaults for the .blend / FBX; CharacterOutfit recolours at runtime
    "Skin": (0.85, 0.66, 0.52), "Face": (1, 1, 1), "Hair": (0.22, 0.14, 0.08), "Top": (0.55, 0.32, 0.3),
    "Under": (0.9, 0.9, 0.87), "Trim": (0.88, 0.88, 0.85), "Bottom": (0.2, 0.27, 0.42), "Shoe": (0.9, 0.9, 0.88),
    "Sole": (0.85, 0.85, 0.82), "Hat": (0.3, 0.42, 0.33), "Frame": (0.06, 0.06, 0.06), "Glass": (0.55, 0.65, 0.7),
    "Shade": (0.04, 0.04, 0.05), "Pack": (0.35, 0.33, 0.25), "Strap": (0.12, 0.12, 0.12), "Scarf": (0.7, 0.6, 0.15),
    "Tie": (0.5, 0.08, 0.1), "Chain": (0.85, 0.7, 0.3), "Phones": (0.12, 0.12, 0.13),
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
            bsdf.inputs["Roughness"].default_value = 0.3 if name in ("Glass", "Shade", "Chain") else 0.9
            if name == "Face" and os.path.exists(FACE_PNG):
                tex = m.node_tree.nodes.new("ShaderNodeTexImage")
                tex.image = bpy.data.images.load(FACE_PNG, check_existing=True)
                m.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
                m.node_tree.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
                try:
                    m.blend_method = 'CLIP'
                except Exception:
                    pass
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
        self.verts, self.weights, self.faces, self.mats, self.smooth, self.uvs = [], [], [], [], [], []

    def add_vert(self, p, w, uv=None):
        self.verts.append(Vector(p))
        self.weights.append(w)
        self.uvs.append(uv)
        return len(self.verts) - 1

    def add_face(self, idx, mat, smooth=True):
        self.faces.append(idx)
        self.mats.append(mat)
        self.smooth.append(smooth)


def smoothstep(x):
    x = max(0.0, min(1.0, x))
    return x * x * (3 - 2 * x)


def tube(part, points, bones, radius_fn, mat_fn, seg=12, step=0.02, blend=0.06, cap_start=True, cap_end=True, mat_ang=None):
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
            mk = mat_ang(s, p, 2 * math.pi * (k + 0.5) / seg) if mat_ang else m
            part.add_face([ra[k], ra[k2], rb[k2], rb[k]], mk)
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
    if any(uv is not None for uv in part.uvs):
        layer = mesh.uv_layers.new(name="UVMap")
        for loop in mesh.loops:
            uv = part.uvs[loop.vertex_index]
            layer.data[loop.index].uv = uv if uv is not None else (0.0, 0.0)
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


# ─────────────────────────── shared geometry ───────────────────────────

def lerp_profile(profile, z):
    """profile: [(z, rx, ry)] sorted by z -> (rx, ry) at z."""
    if z <= profile[0][0]: return profile[0][1:]
    for (z0, a0, b0), (z1, a1, b1) in zip(profile, profile[1:]):
        if z <= z1:
            t = (z - z0) / (z1 - z0)
            t = t * t * (3 - 2 * t)
            return (a0 + (a1 - a0) * t, b0 + (b1 - b0) * t)
    return profile[-1][1:]


def sub_polyline(pts, bones, s0, s1):
    """The part of a polyline between arc lengths s0..s1 (and the bone of each remaining segment)."""
    pts = [Vector(p) for p in pts]
    out, ob, acc = [], [], 0.0
    for i in range(len(pts) - 1):
        L = (pts[i + 1] - pts[i]).length
        a, b = acc, acc + L
        lo, hi = max(a, s0), min(b, s1)
        if hi > lo + 1e-6:
            pa, pb = pts[i].lerp(pts[i + 1], (lo - a) / L), pts[i].lerp(pts[i + 1], (hi - a) / L)
            if not out:
                out.append(pa)
            out.append(pb)
            ob.append(bones[i])
        acc = b
    return out, ob


# Torso: a vertical tube, s = z - TORSO_Z0.
TORSO_Z0 = 0.86
TORSO_ZS = [0.86, 1.05, 1.19, 1.32, 1.47, 1.62]
TORSO_BONES = ["Hips", "Spine", "Spine1", "Spine2", "Neck"]

def leg_pts(sg):
    return [(sg * 0.09, 0, 1.0), (sg * 0.10, 0, 0.95), (sg * 0.10, 0, 0.50), (sg * 0.10, 0, 0.12)]

def leg_bones(side):
    return ["Hips", f"{side}UpLeg", f"{side}Leg"]

LEG_T = math.hypot(0.01, 0.05) + 0.45 + 0.38

def leg_s(z):  # arc length along the leg at height z (below the hip)
    return math.hypot(0.01, 0.05) + (0.95 - z)

def arm_pts(sg):
    return [(sg * 0.08, 0, 1.44), (sg * 0.15, 0, 1.45), (sg * 0.45, 0, 1.45), (sg * 0.72, 0, 1.45)]

def arm_bones(side):
    return [f"{side}Shoulder", f"{side}Arm", f"{side}ForeArm"]

ARM_T = math.hypot(0.07, 0.01) + 0.30 + 0.27

SIDES = (("Left", 1), ("Right", -1))

# Two bodies, one skeleton. Chunky but believable: thick limbs, solid torso, big-ish round head.
BODIES = {
    "M": dict(name="Man",
              torso=[(0.86, 0.125, 0.094), (0.95, 0.172, 0.11), (1.05, 0.152, 0.104), (1.18, 0.152, 0.104),
                     (1.32, 0.178, 0.114), (1.42, 0.184, 0.108), (1.48, 0.13, 0.09), (1.52, 0.062, 0.062), (1.62, 0.056, 0.056)],
              leg=(0.09, 0.075, 0.062), arm=(0.073, 0.054), bust=False),
    "W": dict(name="Woman",
              torso=[(0.86, 0.13, 0.094), (0.95, 0.186, 0.116), (1.05, 0.156, 0.102), (1.18, 0.126, 0.088),
                     (1.3, 0.142, 0.11), (1.36, 0.148, 0.112), (1.42, 0.15, 0.096), (1.48, 0.116, 0.082), (1.52, 0.053, 0.053), (1.62, 0.049, 0.049)],
              leg=(0.094, 0.071, 0.056), arm=(0.063, 0.047), bust=False),
}
BUST = [((0, -0.05, 1.335), (0.12, 0.062, 0.078))]   # one soft chest shape, not two balls

def leg_r(cfg, s):
    """Thigh -> knee -> ankle, narrowed at the very top so the thigh never pokes out of the hips."""
    r0, rk, r1 = cfg["leg"]
    s = max(0.0, s)
    sk = leg_s(0.5)
    r = r0 + (rk - r0) * (s / sk) if s < sk else rk + (r1 - rk) * min(1.0, (s - sk) / (LEG_T - sk))
    return 0.062 + (r - 0.062) * smoothstep(s / 0.11)

def arm_r(cfg, s):
    r0, r1 = cfg["arm"]
    return r0 - (r0 - r1) * min(1.0, max(0.0, s) / ARM_T)

def torso_front(cfg, z):
    return lerp_profile(cfg["torso"], z)[1]

# Head: a rounded egg. The face (eyes, brows, mouth) is a textured patch on its front.
HEAD_C, HEAD_R = Vector((0, -0.005, 1.69)), (0.112, 0.118, 0.135)
HEAD_TOP = HEAD_C.z + HEAD_R[2]
EYE_X, EYE_Z = 0.042, 1.705
FACE_X, FACE_Z0, FACE_SIZE = -0.08, 1.612, 0.16    # the face patch covers x -0.08..0.08, z 1.612..1.772

def head_point(x, z, off=0.0):
    """Point on the front of the head at (x, z), pushed `off` along the surface normal."""
    rx, ry, rz = HEAD_R
    q = max(0.04, 1 - (x / rx) ** 2 - ((z - HEAD_C.z) / rz) ** 2)
    p = Vector((x, HEAD_C.y - ry * math.sqrt(q), z))
    n = Vector(((p.x - HEAD_C.x) / rx ** 2, (p.y - HEAD_C.y) / ry ** 2, (p.z - HEAD_C.z) / rz ** 2)).normalized()
    return p + n * off

EYE_Y = head_point(EYE_X, EYE_Z).y


def torso_tube(p, cfg, z0, z1, off, mat, seg=20, cap_start=False, cap_end=False, mat_ang=None, step=0.025):
    pts, bn = sub_polyline([(0, 0, z) for z in TORSO_ZS], TORSO_BONES, z0 - TORSO_Z0, z1 - TORSO_Z0)
    tube(p, pts, bn, lambda s, T: tuple(v + off for v in lerp_profile(cfg["torso"], z0 + s)),
         lambda s, pos: mat, seg=seg, step=step, blend=0.05, cap_start=cap_start, cap_end=cap_end, mat_ang=mat_ang)


def leg_tube(p, cfg, side, sg, s0, s1, off, mat, seg=14, cap_end=False, extra=None):
    pts, bn = sub_polyline(leg_pts(sg), leg_bones(side), s0, s1)
    tube(p, pts, bn, lambda s, T: (lambda r: (r, r))(leg_r(cfg, s0 + s) + off + (extra(s0 + s) if extra else 0)),
         lambda s, pos: mat, seg=seg, step=0.03, blend=0.06, cap_start=False, cap_end=cap_end)


def arm_tube(p, cfg, side, sg, s0, s1, off, mat, seg=14, cap_end=False, extra=None):
    pts, bn = sub_polyline(arm_pts(sg), arm_bones(side), s0, s1)
    tube(p, pts, bn, lambda s, T: (lambda r: (r, r))(arm_r(cfg, s0 + s) + off + (extra(s0 + s) if extra else 0)),
         lambda s, pos: mat, seg=seg, step=0.03, blend=0.05, cap_start=False, cap_end=cap_end)


def cap(part, radii, h_front, h_side, h_back, mat, center=None, bone="Head", seg=28, rings=9):
    """A hair/hat shell over the head: an ellipsoid cut at a hairline that runs from h_front (forehead)
    through h_side to h_back (nape), heights relative to the centre in units of the z radius."""
    c = Vector(center) if center is not None else HEAD_C
    rx, ry, rz = radii
    top = part.add_vert(c + Vector((0, 0, rz)), {bone: 1.0})
    cols = []
    for k in range(seg):
        phi = 2 * math.pi * k / seg
        cph = math.cos(phi)
        h = h_side + (h_front - h_side) * cph if cph >= 0 else h_side + (h_back - h_side) * (-cph)
        thmax = math.acos(max(-0.97, min(0.97, h)))
        col = []
        for i in range(1, rings + 1):
            th = thmax * i / rings
            d = (math.sin(th) * math.sin(phi), -math.sin(th) * cph, math.cos(th))
            col.append(part.add_vert(c + Vector((rx * d[0], ry * d[1], rz * d[2])), {bone: 1.0}))
        cols.append(col)
    for k in range(seg):
        a, b = cols[k], cols[(k + 1) % seg]
        part.add_face([top, a[0], b[0]], mat)
        for i in range(rings - 1):
            part.add_face([a[i], a[i + 1], b[i + 1], b[i]], mat)


def head_r(off):
    return (HEAD_R[0] + off, HEAD_R[1] + off, HEAD_R[2] + off)


def ring_r(z, off):
    """Horizontal radii of the head at height z, plus off."""
    k = math.sqrt(max(0.0, 1 - ((z - HEAD_C.z) / HEAD_R[2]) ** 2))
    return (HEAD_R[0] * k + off, HEAD_R[1] * k + off)


# ─────────────────────────── bodies + face ───────────────────────────

def body(arm, key):
    cfg = BODIES[key]
    p = Part()
    # Torso starts a little above the crotch so trousers' crotch cap never z-fights with it.
    torso_tube(p, cfg, 0.875, 1.62, 0.0, "Skin", seg=22, cap_start=True, step=0.02)
    if cfg["bust"]:
        for c, s in BUST:
            blob(p, c, s, "Spine2", "Skin", seg=16, rings=10)
    for side, sg in SIDES:
        x = lambda v: v * sg
        # All bottoms cover the hip. Taper the hidden upper thigh inside the waistband.
        leg_tube(p, cfg, side, sg, 0.0, LEG_T, 0.0, "Skin", seg=16, cap_end=True,
                 extra=lambda s: -0.028 * (1.0 - smoothstep((s - 0.095) / 0.1)))
        arm_tube(p, cfg, side, sg, 0.0, ARM_T, 0.0, "Skin", seg=14, cap_end=True)
        # Mitten hand + thumb.
        blob(p, (x(0.785), -0.005, 1.445), (0.072, 0.047, 0.056), f"{side}Hand", "Skin", seg=16, rings=10)
        blob(p, (x(0.75), -0.042, 1.455), (0.027, 0.023, 0.023), f"{side}Hand", "Skin", seg=10, rings=7)
        # Bare feet (always under shoes, but keeps the body whole).
        blob(p, (x(0.10), -0.045, 0.055), (0.052, 0.1, 0.05), f"{side}Foot", "Skin", seg=14, rings=8)
        # Ears.
        blob(p, (x(0.11), 0.005, 1.68), (0.018, 0.03, 0.038), "Head", "Skin", seg=10, rings=7)
    blob(p, HEAD_C, HEAD_R, "Head", "Skin", seg=26, rings=18)
    # A soft nose (geometry, so it catches light); everything else on the face is texture.
    nz = 1.676
    blob(p, head_point(0, nz, 0.004), (0.016, 0.017, 0.02), "Head", "Skin", seg=12, rings=8)
    return to_object(p, "Body_" + cfg["name"], arm)


def face(arm):
    """The face patch: follows the head surface 2 mm out, UVs in the atlas cell (column 0, row 0 = man sober)."""
    p = Part()
    n = 16
    grid = []
    for j in range(n + 1):
        row = []
        for i in range(n + 1):
            u, v = i / n, j / n
            x, z = FACE_X + u * FACE_SIZE, FACE_Z0 + v * FACE_SIZE
            row.append(p.add_vert(head_point(x, z, 0.002), {"Head": 1.0}, uv=(u * 0.25, 0.75 + v * 0.25)))
        grid.append(row)
    for j in range(n):
        for i in range(n):
            p.add_face([grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]], "Face")
    return to_object(p, "Face", arm)


# ─────────────────────────── face atlas ───────────────────────────

def face_atlas():
    """4 columns (sober, tipsy, wasted, KO) × 4 rows (man, woman, blinking man, blinking woman), 256 px cells, RGBA with
    transparent background (the material alpha-clips it over the skin)."""
    W, H, C = 1024, 1024, 256
    img = np.zeros((H, W, 4), np.float32)
    ys, xs = np.mgrid[0:C, 0:C]
    U, V = (xs + 0.5) / C, (ys + 0.5) / C          # cell coords, v up (Blender pixel rows are bottom-up)
    px = 1.0 / C

    INK = (0.13, 0.09, 0.08)
    BROW = (0.2, 0.13, 0.09)
    WHITE = (0.97, 0.96, 0.93)
    MOUTH = (0.32, 0.1, 0.1)
    LIPS = (0.62, 0.27, 0.28)
    TONGUE = (0.88, 0.45, 0.48)
    BLUSH = (0.93, 0.56, 0.54)

    def ell(cx, cy, rx, ry):
        return (np.sqrt(((U - cx) / rx) ** 2 + ((V - cy) / ry) ** 2) - 1) * min(rx, ry)

    def seg_d(p0, p1, r):
        ax, ay = p0; bx, by = p1
        dx, dy = bx - ax, by - ay
        t = np.clip(((U - ax) * dx + (V - ay) * dy) / max(1e-9, dx * dx + dy * dy), 0, 1)
        return np.sqrt((U - ax - t * dx) ** 2 + (V - ay - t * dy) ** 2) - r

    def line(pts, r):
        d = seg_d(pts[0], pts[1], r)
        for a, b in zip(pts[1:], pts[2:]):
            d = np.minimum(d, seg_d(a, b, r))
        return d

    def curve(f, x0, x1, r, n=14):
        return line([(x0 + (x1 - x0) * i / n, f(x0 + (x1 - x0) * i / n)) for i in range(n + 1)], r)

    def below(y0, y1, x0=0.0, x1=1.0):   # half-plane under the line (x0,y0)-(x1,y1), as a distance
        return (V - (y0 + (y1 - y0) * (U - x0) / (x1 - x0)))

    def draw(cell, d, col, soft=1.2):
        a = np.clip(0.5 - d / (px * soft), 0, 1)[..., None]
        cell[..., :3] = cell[..., :3] * (1 - a) + np.array(col, np.float32) * a
        cell[..., 3:] = cell[..., 3:] * (1 - a) + a

    def eye(cell, cx, lid=None, pupil=(0.0, -0.008), pr=0.066, woman=False, outer=1, lid_tilt=0.0):
        cy, rx, ry = 0.59, 0.11, 0.122
        if blinking:
            draw(cell, curve(lambda x: cy - 0.028 + 0.035 * ((x - cx) / rx)**2,
                             cx - rx, cx + rx, 0.018), INK)
            return
        d = ell(cx, cy, rx, ry)
        if lid is not None:            # upper lid: keep the part of the eye under the lid line
            d = np.maximum(d, below(lid + lid_tilt * outer, lid - lid_tilt * outer, cx - rx, cx + rx))
        draw(cell, d - 0.012, INK)
        draw(cell, d, WHITE)
        pd = np.maximum(ell(cx + pupil[0], cy + pupil[1], pr, pr * 1.08), d + 0.004)
        draw(cell, pd, (0.31, 0.16, 0.08))
        draw(cell, pd + 0.012, INK)
        hd = np.maximum(ell(cx + pupil[0] + 0.019, cy + pupil[1] + 0.028, 0.021, 0.021), d)
        draw(cell, hd, WHITE)
        top = cy + ry if lid is None else min(cy + ry, lid)
        if lid is not None:
            draw(cell, np.maximum(np.abs(below(lid + lid_tilt * outer, lid - lid_tilt * outer, cx - rx, cx + rx)) - 0.011,
                                  ell(cx, cy, rx + 0.016, ry + 0.03)), INK)
        if woman and lid_tilt >= 0:     # three lashes at the outer top corner
            ox = cx + outer * rx * 0.55
            for k, ang in enumerate((25, 45, 65)):
                a = math.radians(ang)
                bx, by = ox + outer * 0.018 * k, top - 0.012 - 0.012 * k
                draw(cell, seg_d((bx, by), (bx + outer * 0.04 * math.cos(a), by + 0.04 * math.sin(a)), 0.007), INK)

    def x_eye(cell, cx):
        cy, s = 0.585, 0.077
        draw(cell, seg_d((cx - s, cy - s), (cx + s, cy + s), 0.016), INK)
        draw(cell, seg_d((cx - s, cy + s), (cx + s, cy - s), 0.016), INK)

    def brows(cell, woman, l, r):
        """l, r = (inner height, outer height) of each brow."""
        w = 0.016 if woman else 0.023
        for cx, outer, (hi, ho) in ((0.3, -1, l), (0.7, 1, r)):
            draw(cell, curve(lambda x: hi + (ho - hi) * ((x - (cx - outer * 0.065)) / (outer * 0.13)) +
                             0.012 * math.sin(math.pi * (x - (cx - 0.065)) / 0.13), cx - 0.065, cx + 0.065, w), BROW)

    def blush(cell, big=False):
        for cx in (0.19, 0.81):
            draw(cell, ell(cx, 0.4, 0.075 if big else 0.06, 0.04 if big else 0.032), BLUSH)

    for row in range(4):
        woman, blinking = row % 2 == 1, row >= 2
        y0 = H - C * (row + 1)
        cells = [img[y0:y0 + C, c * C:(c + 1) * C] for c in range(4)]
        mouth_col = LIPS if woman else MOUTH
        mr = 0.016 if woman else 0.012

        # 0 sober: open eyes, calm brows, small smile.
        c = cells[0]
        brows(c, woman, (0.775, 0.76), (0.81, 0.79))
        eye(c, 0.3, woman=woman, outer=-1); eye(c, 0.7, woman=woman, outer=1)
        draw(c, curve(lambda x: 0.18 + 0.12 * (x - 0.5) - 0.045 * (1 - ((x - 0.5) / 0.135) ** 2), 0.365, 0.635, mr + 0.004), mouth_col)

        # 1 tipsy: heavy lids, raised brows, big open grin, rosy cheeks.
        c = cells[1]
        blush(c)
        brows(c, woman, (0.77, 0.785), (0.77, 0.785))
        eye(c, 0.3, lid=0.62, pupil=(0.0, -0.026), woman=woman, outer=-1, lid_tilt=0.01)
        eye(c, 0.7, lid=0.62, pupil=(0.0, -0.026), woman=woman, outer=1, lid_tilt=0.01)
        grin = np.maximum(ell(0.5, 0.203, 0.15, 0.115), V - 0.203)
        draw(c, grin - 0.008, mouth_col if woman else INK)
        draw(c, grin, MOUTH)
        draw(c, np.maximum(grin + 0.008, 0.163 - V), WHITE)
        draw(c, np.maximum(ell(0.5, 0.105, 0.06, 0.035), grin), TONGUE)

        # 2 wasted: one eye half shut, pupils wandering, crooked brows, wobbly open mouth, flushed.
        c = cells[2]
        blush(c, big=True)
        brows(c, woman, (0.79, 0.81), (0.72, 0.745))
        eye(c, 0.3, lid=0.585, pupil=(0.028, -0.034), pr=0.045, woman=woman, outer=-1, lid_tilt=-0.02)
        eye(c, 0.7, pupil=(-0.034, 0.014), pr=0.043, woman=woman, outer=1)
        wob = curve(lambda x: 0.155 + 0.022 * math.sin((x - 0.38) * 26), 0.38, 0.64, mr + 0.004)
        draw(c, wob, mouth_col)
        draw(c, np.maximum(ell(0.585, 0.12, 0.035, 0.04), V - 0.15), TONGUE)

        # 3 KO: X eyes, flat brows, tongue out.
        c = cells[3]
        brows(c, woman, (0.74, 0.74), (0.74, 0.74))
        x_eye(c, 0.3); x_eye(c, 0.7)
        draw(c, curve(lambda x: 0.155 + 0.012 * math.sin((x - 0.42) * 30), 0.42, 0.6, mr), mouth_col)
        draw(c, np.maximum(ell(0.535, 0.11, 0.032, 0.05), V - 0.15), TONGUE)

    # Bleed colour into transparent texels so mips / bilinear edges don't darken.
    a = img[..., 3:]
    img[..., :3] = np.where(a > 0.01, img[..., :3] / np.maximum(a, 1e-4) * np.minimum(1, a * 0 + 1), np.array(INK, np.float32))
    os.makedirs(os.path.dirname(FACE_PNG), exist_ok=True)
    im = bpy.data.images.new("FaceAtlas", W, H, alpha=True)
    im.pixels.foreach_set(np.clip(img, 0, 1).ravel())
    im.filepath_raw = FACE_PNG
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)


# ─────────────────────────── clothing ───────────────────────────

def tops(arm, key):
    cfg = BODIES[key]
    objs = []
    sfx = "_" + key

    def bust(p, off, mat, width=None):
        if cfg["bust"]:
            for c, s in BUST:
                sc = tuple(v + off for v in s)
                if width: sc = (width, sc[1], sc[2])
                blob(p, c, sc, "Spine2", mat, seg=16, rings=10)

    def sleeves(p, s1, off, mat, cuff=False):
        for side, sg in SIDES:
            arm_tube(p, cfg, side, sg, 0.0, s1, off, mat, cap_end=not cuff)
            if cuff:
                arm_tube(p, cfg, side, sg, s1 - 0.035, s1, off + 0.01, mat, cap_end=True)

    # Tee
    p = Part()
    torso_tube(p, cfg, 0.97, 1.535, 0.016, "Top")
    bust(p, 0.016, "Top")
    sleeves(p, 0.22, 0.017, "Top")
    # Ringer neck and twin bands follow the sleeve weights.
    torso_tube(p, cfg, 1.515, 1.535, 0.021, "Trim")
    for side, sg in SIDES:
        for start in (0.155, 0.196):
            arm_tube(p, cfg, side, sg, start, start + 0.022, 0.021, "Trim")
    objs.append(to_object(p, "Top_Tee" + sfx, arm))

    # Long sleeve
    p = Part()
    torso_tube(p, cfg, 0.97, 1.535, 0.016, "Top")
    bust(p, 0.016, "Top")
    sleeves(p, 0.6, 0.015, "Top", cuff=True)
    torso_tube(p, cfg, 0.97, 1.01, 0.023, "Top")
    for side, sg in SIDES:
        arm_tube(p, cfg, side, sg, 0.532, 0.553, 0.021, "Trim")
    objs.append(to_object(p, "Top_LongSleeve" + sfx, arm))

    # Hoodie: baggy, hood bunched behind the neck, front pocket, drawstrings.
    p = Part()
    torso_tube(p, cfg, 0.93, 1.54, 0.027, "Top")
    torso_tube(p, cfg, 0.93, 0.98, 0.034, "Top")                      # ribbed hem
    bust(p, 0.026, "Top")
    sleeves(p, 0.6, 0.024, "Top", cuff=True)
    zb = 1.5
    blob(p, (0, lerp_profile(cfg["torso"], zb)[1] * 0.5 + 0.05, 1.535), (0.12, 0.075, 0.07), "Spine2", "Top", seg=18, rings=10)
    blob(p, (0, -torso_front(cfg, 1.08) - 0.03, 1.08), (0.1, 0.014, 0.048), "Spine", "Top", seg=16, rings=8)
    for sg in (1, -1):
        y = -torso_front(cfg, 1.42) - 0.03
        tube(p, [(sg * 0.035, y, 1.49), (sg * 0.038, y - 0.006, 1.36)], ["Spine2", "Spine2"],
             lambda s, T: (0.006, 0.006), lambda s, q: "Trim", seg=6, step=0.04)
    objs.append(to_object(p, "Top_Hoodie" + sfx, arm))

    # Tank
    p = Part()
    torso_tube(p, cfg, 0.97, 1.5, 0.014, "Top")
    bust(p, 0.014, "Top")
    objs.append(to_object(p, "Top_Tank" + sfx, arm))

    # Button shirt: rolled sleeves, collar, buttons.
    p = Part()
    torso_tube(p, cfg, 0.95, 1.54, 0.018, "Top")
    bust(p, 0.018, "Top")
    sleeves(p, 0.42, 0.019, "Top", cuff=True)
    for sg in (1, -1):
        blob(p, (sg * 0.04, -0.052, 1.535), (0.042, 0.018, 0.026), "Neck", "Top", seg=12, rings=7,
             rot=Matrix.Rotation(math.radians(sg * 25), 3, 'Y'))
    for z in (1.06, 1.16, 1.26, 1.44) if cfg["bust"] else (1.06, 1.16, 1.26, 1.36, 1.46):
        blob(p, (0, -torso_front(cfg, z) - 0.02, z), (0.008, 0.004, 0.008), "Spine1" if z < 1.32 else "Spine2", "Trim", seg=8, rings=5)
    objs.append(to_object(p, "Top_Shirt" + sfx, arm))

    # Open jacket over a light undershirt (the front band shows the undershirt).
    p = Part()
    torso_tube(p, cfg, 0.94, 1.545, 0.03, "Top", mat_ang=lambda s, pos, a: "Under" if abs(a - math.pi / 2) < 0.34 else "Top")
    bust(p, 0.026, "Under", width=0.05)
    sleeves(p, 0.6, 0.028, "Top", cuff=True)
    for sg in (1, -1):   # lapels
        blob(p, (sg * 0.065, -torso_front(cfg, 1.43) - 0.035, 1.43), (0.03, 0.01, 0.07), "Spine2", "Top", seg=10, rings=7,
             rot=Matrix.Rotation(math.radians(-sg * 20), 3, 'Y'))
    objs.append(to_object(p, "Top_Jacket" + sfx, arm))
    return objs


def bottoms(arm, key):
    cfg = BODIES[key]
    objs = []
    sfx = "_" + key
    ankle = leg_s(0.14)

    # Jeans
    p = Part()
    torso_tube(p, cfg, 0.86, 1.03, 0.012, "Bottom", cap_start=True)
    for side, sg in SIDES:
        leg_tube(p, cfg, side, sg, 0.0, ankle, 0.013, "Bottom")
    objs.append(to_object(p, "Bottom_Jeans" + sfx, arm))

    # Joggers: baggy, gathered cuffs.
    p = Part()
    torso_tube(p, cfg, 0.86, 1.03, 0.012, "Bottom", cap_start=True)
    for side, sg in SIDES:
        leg_tube(p, cfg, side, sg, 0.0, leg_s(0.17), 0.022, "Bottom")
        leg_tube(p, cfg, side, sg, leg_s(0.17), leg_s(0.12), 0.01, "Bottom")
    objs.append(to_object(p, "Bottom_Joggers" + sfx, arm))

    # Shorts
    p = Part()
    torso_tube(p, cfg, 0.86, 1.03, 0.012, "Bottom", cap_start=True)
    for side, sg in SIDES:
        leg_tube(p, cfg, side, sg, 0.0, leg_s(0.6), 0.024, "Bottom")
    objs.append(to_object(p, "Bottom_Shorts" + sfx, arm))

    # Skirt: keep the waistband anchored, then follow each thigh below the hip crease.
    p = Part()
    torso_tube(p, cfg, 0.97, 1.04, 0.012, "Bottom")
    seg, n, ztop, zbot = 40, 12, 1.0, 0.66
    rings = []
    for j in range(n + 1):
        t = j / n
        z = ztop + (zbot - ztop) * t
        brx, bry = lerp_profile(cfg["torso"], max(z, 0.9))
        flare = smoothstep(t / 0.78)
        rx = max(brx + 0.024, 0.206 + 0.047 * flare)
        ry = max(bry + 0.025, 0.146 + 0.082 * flare)
        k_leg = smoothstep((t - 0.14) / 0.43)
        ring = []
        for k in range(seg):
            a = 2 * math.pi * k / seg
            x, y = -rx * math.cos(a), -ry * math.sin(a)
            side = max(-1.0, min(1.0, x / (0.36 * rx)))
            wl, wr = k_leg * (0.5 + 0.5 * side), k_leg * (0.5 - 0.5 * side)
            w = {"Hips": 1 - wl - wr}
            if wl > 0.001: w["LeftUpLeg"] = wl
            if wr > 0.001: w["RightUpLeg"] = wr
            ring.append(p.add_vert((x, y, z), w))
        rings.append(ring)
    for j in range(n):
        a, b = rings[j], rings[j + 1]
        for k in range(seg):
            k2 = (k + 1) % seg
            p.add_face([a[k], a[k2], b[k2], b[k]][::-1], "Bottom")
    objs.append(to_object(p, "Bottom_Skirt" + sfx, arm))
    return objs


def shoes(arm):
    objs = []

    def shoe_pair(p, h, sole_h, wide=1.0):
        for side, sg in SIDES:
            x = sg * 0.10
            blob(p, (x, -0.045, 0.06 * h + 0.008), (0.068 * wide, 0.122, 0.062 * h), f"{side}Foot", "Shoe", seg=16, rings=10)
            blob(p, (x, -0.135, 0.05 * h + 0.008), (0.066 * wide, 0.08, 0.048 * h), f"{side}ToeBase", "Shoe", seg=16, rings=10)
            blob(p, (x, -0.07, sole_h), (0.071 * wide, 0.158, sole_h + 0.003), f"{side}Foot", "Sole", seg=16, rings=6)

    p = Part(); shoe_pair(p, 1.0, 0.016)
    for side, sg in SIDES:
        for y, z in ((-0.075, 0.128), (-0.096, 0.123), (-0.117, 0.117)):
            blob(p, (sg * 0.10, y, z), (0.036, 0.006, 0.006), f"{side}Foot", "Trim", seg=10, rings=6)
    objs.append(to_object(p, "Shoes_Sneakers", arm))
    p = Part(); shoe_pair(p, 1.05, 0.018, 1.04)
    for side, sg in SIDES:
        tube(p, [(sg * 0.10, -0.005, 0.07), (sg * 0.10, 0, 0.12), (sg * 0.10, 0, 0.25)], [f"{side}Foot", f"{side}Leg"],
             lambda s, T: (0.078, 0.078), lambda s, q: "Shoe", seg=14, step=0.03, cap_start=False, cap_end=False)
    objs.append(to_object(p, "Shoes_Boots", arm))
    p = Part(); shoe_pair(p, 0.8, 0.011, 0.95); objs.append(to_object(p, "Shoes_Loafers", arm))
    return objs


def hair(arm):
    objs = []
    p = Part()
    cap(p, head_r(0.005), 0.6, 0.22, -0.45, "Hair")
    objs.append(to_object(p, "Hair_Buzz", arm))

    def short(p, off=0.012):
        cap(p, head_r(off), 0.55, 0.15, -0.55, "Hair")

    p = Part(); short(p); objs.append(to_object(p, "Hair_Short", arm))

    p = Part()   # messy: short base + tufts
    short(p)
    for (x, y, z, r) in ((0, 0.01, 0.0, 0.07), (0.06, 0.02, -0.02, 0.055), (-0.06, 0.03, -0.02, 0.055), (0, 0.07, -0.04, 0.06),
                         (0.04, -0.06, -0.015, 0.045), (-0.045, -0.05, -0.015, 0.045), (0.08, 0.05, -0.06, 0.04), (-0.08, 0.05, -0.06, 0.04)):
        blob(p, (x, y, HEAD_TOP + z), (r, r, r * 0.75), "Head", "Hair", seg=12, rings=8)
    objs.append(to_object(p, "Hair_Messy", arm))

    p = Part()   # long: framing the face, falling down the back
    cap(p, head_r(0.016), 0.55, -0.62, -0.95, "Hair")
    tube(p, [(0, 0.075, 1.68), (0, 0.1, 1.55), (0, 0.105, 1.42)], ["Head", "Neck"],
         lambda s, T: (0.11 - 0.025 * s / T, 0.05 - 0.02 * s / T), lambda s, q: "Hair", seg=16, step=0.03, blend=0.06)
    objs.append(to_object(p, "Hair_Long", arm))

    p = Part()   # ponytail
    short(p, 0.012)
    blob(p, (0, HEAD_C.y + HEAD_R[1] + 0.008, 1.72), (0.028, 0.02, 0.028), "Head", "Hair", seg=10, rings=7)
    tube(p, [(0, 0.125, 1.72), (0, 0.165, 1.64), (0, 0.15, 1.5)], ["Head", "Head"],
         lambda s, T: (lambda r: (r, r * 0.9))(0.038 - 0.02 * s / T), lambda s, q: "Hair", seg=12, step=0.03)
    objs.append(to_object(p, "Hair_Ponytail", arm))

    p = Part()   # bun
    short(p, 0.012)
    blob(p, (0, 0.05, HEAD_TOP + 0.02), (0.058, 0.055, 0.05), "Head", "Hair", seg=16, rings=10)
    objs.append(to_object(p, "Hair_Bun", arm))

    p = Part()   # bob
    cap(p, head_r(0.022), 0.55, -0.5, -0.55, "Hair")
    objs.append(to_object(p, "Hair_Bob", arm))
    return objs


def hats(arm):
    objs = []
    off = 0.03                                  # always outside the bulkiest hair (bob = 0.022)
    p = Part()   # beanie: dome, rolled band, pom
    zc = HEAD_C.z + 0.54 * HEAD_R[2]
    cap(p, head_r(off), 0.43, 0.43, 0.43, "Hat")
    rx, ry = ring_r(zc, off + 0.012)
    tube(p, [(0, 0, zc - 0.012), (0, 0, zc + 0.03)], ["Head", "Head"], lambda s, T: (rx, ry), lambda s, q: "Hat", seg=26, step=0.02,
         cap_start=False, cap_end=False)
    blob(p, (0, 0.0, HEAD_TOP + off + 0.025), (0.034, 0.034, 0.031), "Head", "Hat", seg=12, rings=8)
    objs.append(to_object(p, "Hat_Beanie", arm))

    p = Part()   # cap: dome + peak
    cap(p, head_r(off - 0.006), 0.42, 0.3, 0.22, "Hat")
    zb = HEAD_C.z + 0.42 * HEAD_R[2]
    blob(p, (0, HEAD_C.y - ring_r(zb, 0)[1] - 0.06, zb - 0.004), (0.095, 0.075, 0.009), "Head", "Hat", seg=18, rings=6,
         rot=Matrix.Rotation(math.radians(-8), 3, 'X'))
    objs.append(to_object(p, "Hat_Cap", arm))

    p = Part()   # bucket hat: dome + soft wide brim
    cap(p, head_r(off), 0.43, 0.43, 0.43, "Hat")
    zb = HEAD_C.z + 0.55 * HEAD_R[2]
    blob(p, (0, HEAD_C.y, zb - 0.01), (0.19, 0.195, 0.014), "Head", "Hat", seg=26, rings=6)
    objs.append(to_object(p, "Hat_Bucket", arm))

    p = Part()   # party hat
    zb = HEAD_TOP - 0.035
    cone(p, (0, 0.0, zb), (0.02, 0.0, zb + 0.23), ring_r(zb, 0.01)[0], "Head", "Hat", seg=20)
    blob(p, (0.02, 0, zb + 0.24), (0.026, 0.026, 0.026), "Head", "Trim", seg=10, rings=7)
    objs.append(to_object(p, "Hat_Party", arm))
    return objs


def glasses(arm):
    objs = []
    y = EYE_Y - 0.018

    def glint(p, sg):
        # Open lenses with a small reflected streak keep the eyes readable on opaque materials.
        blob(p, (sg * EYE_X + 0.016, y, EYE_Z + 0.011), (0.003, 0.002, 0.008),
             "Head", "Glass", seg=8, rings=5, rot=Matrix.Rotation(0.55, 3, 'Y'))

    def temples(p):
        for sg in (1, -1):
            tube(p, [(sg * 0.078, y + 0.004, EYE_Z + 0.004), (sg * (HEAD_R[0] + 0.006), HEAD_C.y + 0.02, EYE_Z + 0.008)], ["Head", "Head"],
                 lambda s, T: (0.004, 0.004), lambda s, q: "Frame", seg=6, step=0.03)
        tube(p, [(-0.012, y, EYE_Z + 0.008), (0.012, y, EYE_Z + 0.008)], ["Head"], lambda s, T: (0.0045, 0.0045),
             lambda s, q: "Frame", seg=6, step=0.01)

    def rect_frame(p, w, h, r):
        for sg in (1, -1):
            cx = sg * EYE_X
            pts = [(cx - w, y, EYE_Z - h), (cx + w, y, EYE_Z - h), (cx + w, y, EYE_Z + h), (cx - w, y, EYE_Z + h), (cx - w, y, EYE_Z - h)]
            tube(p, pts, ["Head"] * 4, lambda s, T: (r, r), lambda s, q: "Frame", seg=6, step=0.008, blend=0.004,
                 cap_start=False, cap_end=False)

    p = Part()   # round
    for sg in (1, -1):
        pts = [(sg * EYE_X + 0.031 * math.cos(2 * math.pi * i / 16), y, EYE_Z + 0.031 * math.sin(2 * math.pi * i / 16)) for i in range(17)]
        tube(p, pts, ["Head"] * 16, lambda s, T: (0.004, 0.004), lambda s, q: "Frame", seg=6, step=0.006, blend=0.003,
             cap_start=False, cap_end=False)
        glint(p, sg)
    temples(p)
    objs.append(to_object(p, "Glasses_Round", arm))

    p = Part()   # square
    rect_frame(p, 0.034, 0.024, 0.005)
    for sg in (1, -1):
        glint(p, sg)
    temples(p)
    objs.append(to_object(p, "Glasses_Square", arm))

    p = Part()   # shades
    rect_frame(p, 0.036, 0.022, 0.006)
    for sg in (1, -1):
        blob(p, (sg * EYE_X, y + 0.001, EYE_Z - 0.002), (0.036, 0.004, 0.024), "Head", "Shade", seg=16, rings=5)
    temples(p)
    objs.append(to_object(p, "Glasses_Shades", arm))
    return objs


def accessories(arm):
    objs = []
    for key, cfg in BODIES.items():
        sfx = "_" + key
        back = lerp_profile(cfg["torso"], 1.3)[1]
        p = Part()   # backpack (sits behind the bulkiest top)
        blob(p, (0, back + 0.03 + 0.065, 1.27), (0.125, 0.065, 0.16), "Spine2", "Pack", seg=20, rings=12)
        blob(p, (0, back + 0.03 + 0.125, 1.22), (0.085, 0.025, 0.08), "Spine1", "Pack", seg=14, rings=8)
        front = (0.155 if cfg["bust"] else torso_front(cfg, 1.38) + 0.038)
        for sg in (1, -1):
            tube(p, [(sg * 0.075, back + 0.03, 1.42), (sg * 0.085, -0.02, 1.51), (sg * 0.092, -front, 1.4), (sg * 0.095, -front + 0.01, 1.2)],
                 ["Spine2", "Spine2", "Spine2"], lambda s, T: (0.017, 0.007), lambda s, q: "Strap", seg=8, step=0.03)
        objs.append(to_object(p, "Acc_Backpack" + sfx, arm))

        p = Part()   # tie
        yk = -torso_front(cfg, 1.47) - 0.03
        blob(p, (0, yk, 1.48), (0.022, 0.012, 0.02), "Spine2", "Tie", seg=10, rings=6)
        yb = -(0.125 if cfg["bust"] else torso_front(cfg, 1.33)) - 0.03
        blob(p, (0, yb, 1.34), (0.026, 0.008, 0.115), "Spine1", "Tie", seg=10, rings=8)
        objs.append(to_object(p, "Acc_Tie" + sfx, arm))

    p = Part()   # chunky scarf
    tube(p, [(0, 0, 1.49), (0, 0, 1.56)], ["Neck", "Neck"], lambda s, T: (0.085, 0.08), lambda s, q: "Scarf", seg=20, step=0.02)
    blob(p, (0.05, -0.135, 1.42), (0.035, 0.016, 0.1), "Spine2", "Scarf", seg=12, rings=8)
    objs.append(to_object(p, "Acc_Scarf", arm))

    p = Part()   # chain necklace + pendant
    pts = []
    for i in range(25):
        t = -math.pi + 2 * math.pi * i / 24
        front = (math.cos(t) + 1) / 2
        pts.append((0.105 * math.sin(t), -(0.085 + 0.055 * front) * math.cos(t) if math.cos(t) > 0 else -0.095 * math.cos(t), 1.5 - 0.085 * front))
    tube(p, pts, ["Spine2"] * 24, lambda s, T: (0.006, 0.006), lambda s, q: "Chain", seg=6, step=0.015, blend=0.005,
         cap_start=False, cap_end=False)
    blob(p, (0, -0.148, 1.405), (0.016, 0.006, 0.02), "Spine2", "Chain", seg=10, rings=6)
    objs.append(to_object(p, "Acc_Chain", arm))

    p = Part()   # headphones resting round the neck
    band = [(0.085 * math.sin(t), 0.075 * math.cos(t) - 0.005, 1.5 + 0.015 * math.cos(t)) for t in
            [(-math.pi * 0.5) + math.pi * i / 12 for i in range(13)]]
    tube(p, band, ["Neck"] * 12, lambda s, T: (0.01, 0.012), lambda s, q: "Phones", seg=8, step=0.015, blend=0.005)
    for sg in (1, -1):
        blob(p, (sg * 0.088, -0.04, 1.49), (0.016, 0.04, 0.042), "Neck", "Phones", seg=14, rings=8,
             rot=Matrix.Rotation(math.radians(sg * 20), 3, 'Z'))
    objs.append(to_object(p, "Acc_Headphones", arm))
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
    face_atlas()
    arm = build_armature()
    meshes = [body(arm, "M"), body(arm, "W"), face(arm)]
    for key in BODIES:
        meshes += tops(arm, key) + bottoms(arm, key)
    meshes += shoes(arm) + hair(arm) + hats(arm) + glasses(arm) + accessories(arm)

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
        f.write(f"Characters: {len(BONES)} bones, actions {[a.name for a in bpy.data.actions]}, {len(meshes)} meshes\n")
        total = 0
        for m in meshes:
            total += len(m.data.vertices)
            f.write(f"  {m.name:20s} {len(m.data.vertices):5d} verts {len(m.data.polygons):5d} faces  mats={[s.material.name for s in m.material_slots]}\n")
        for m in meshes[:2]:
            d = m.dimensions
            f.write(f"{m.name} size {d.x:.2f} x {d.y:.2f} x {d.z:.2f} m\n")
        f.write(f"total verts {total}\n")


main()
