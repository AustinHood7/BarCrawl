"""Frat21 hand correction, run on the unmodified Rig.glb by build.py (metres)."""
import bpy
import bmesh
from collections import defaultdict
from mathutils import Vector, geometry
from math import exp


def smooth(x):
    x = min(1., max(0., x))
    return x*x*(3-2*x)


def islands(mesh, sign, start):
    # Walk the surface across UV seam splits, never across the gap between fingers.
    adjacency = {}
    for face in mesh.polygons:
        points = [tuple(mesh.vertices[i].co) for i in face.vertices
                  if sign * mesh.vertices[i].co.x > start]
        for pt in points:
            adjacency.setdefault(pt, set()).update(points)
    while adjacency:
        stack = [next(iter(adjacency))]
        component = set()
        while stack:
            pt = stack.pop()
            if pt in component:
                continue
            component.add(pt)
            stack.extend(adjacency.pop(pt))
        yield component


def repair_seams(bm):
    # glTF splits vertices at UV seams. Blender stores UVs per corner, so we
    # can join coincident positions while retaining the painted islands.
    bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts if abs(v.co.x) > .70], dist=.00001)

    def broken():
        return [e for e in bm.edges if not e.is_manifold and
                all(abs(v.co.x) > .715 for v in e.verts)]

    # Five small patches of overlapping or open triangles on this GLB.
    defects = {v for e in broken() for v in e.verts}
    uv = bm.loops.layers.uv.active
    old = [(f.calc_center_median(), [v.co.copy() for v in f.verts],
            [loop[uv].uv.to_3d() for loop in f.loops])
           for f in {face for v in defects for face in v.link_faces}]
    bmesh.ops.delete(bm, geom=list(defects), context='VERTS')
    patches = bmesh.ops.holes_fill(bm, edges=broken(), sides=0)['faces']
    assert len(patches) == 5 and not broken()
    triangles = set(bmesh.ops.triangulate(bm, faces=patches)['faces'])
    triangles.update(f for f in patches if f.is_valid)
    for face in triangles:
        center = face.calc_center_median()
        _, source, coords = min(old, key=lambda item: (item[0]-center).length_squared)
        # Keep each patch triangle inside one source UV island.
        for loop in face.loops:
            point = geometry.closest_point_on_tri(loop.vert.co, *source)
            loop[uv].uv = geometry.barycentric_transform(point, *source, *coords).xy


def add_support(mesh):
    # Split long edges locally; keep the source UVs and the painted body's normals.
    original = [v.normal.copy() for v in mesh.vertices]
    bm = bmesh.new()
    bm.from_mesh(mesh)
    source_id = bm.verts.layers.int.new('source_id')
    for v in bm.verts:
        v[source_id] = v.index
    repair_seams(bm)
    edges = [e for e in bm.edges if min(abs(v.co.x) for v in e.verts) > .704
             and e.calc_length() > .009]
    bmesh.ops.subdivide_edges(bm, edges=edges, cuts=1, use_grid_fill=True)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    assert all(e.is_manifold and e.is_contiguous for e in bm.edges
               if min(abs(v.co.x) for v in e.verts) > .715), 'Open or inverted hand surface'
    # Average across coincident UV borders without welding the texture islands.
    def key(v):
        return tuple(round(c, 6) for c in v.co)
    ring = defaultdict(set)
    for e in bm.edges:
        a, b = e.verts
        if max(abs(a.co.x), abs(b.co.x)) > .70:
            ring[key(a)].add(key(b))
            ring[key(b)].add(key(a))
    for v in bm.verts:
        if abs(v.co.x) > .715:
            neighbours = ring[key(v)]
            center = sum(map(Vector, neighbours), Vector()) / len(neighbours)
            v.co = v.co.lerp(center, .32)
    bm.normal_update()
    normals = defaultdict(Vector)
    for v in bm.verts:
        if abs(v.co.x) > .704:
            normals[key(v)] += v.normal
    final = [normals[key(v)].normalized() if abs(v.co.x) > .704 else original[v[source_id]]
             for v in bm.verts]
    bm.verts.layers.int.remove(source_id)
    bm.to_mesh(mesh)
    bm.free()
    mesh.normals_split_custom_set_from_vertices(final)
    mesh.update()


def fit_hands(arm, body):
    mesh = body.data
    add_support(mesh)
    fingers = ('Index', 'Middle', 'Ring', 'Little')
    joints = ('Proximal', 'Intermediate', 'Distal', 'DistalEnd')
    for side, sign in (('Left', 1), ('Right', -1)):
        tips = sorted(islands(mesh, sign, .791), key=lambda g: min(p[1] for p in g))
        _, thumb = sorted(islands(mesh, sign, .740), key=len, reverse=True)
        assert len(tips) == 4 and min(map(len, tips)) > 50
        regions = dict(zip(fingers, tips), Thumb=thumb)
        digit = {pt: name for name, group in regions.items() for pt in group}
        # The stock rig stops 30-40 mm before the painted tips. Keep the knuckle
        # sockets, bone roll and axes, but move the two hinges into the phalanges.
        bpy.context.view_layer.objects.active = arm
        bpy.ops.object.mode_set(mode='EDIT')
        chains = {}
        for name, group in regions.items():
            bones = [arm.data.edit_bones[side + name + j] for j in joints]
            root = bones[0].head.copy()
            direction = (bones[2].head-root).normalized()
            length = max((Vector(pt)-root).dot(direction) for pt in group) - .003
            fractions = (0, .36, .66, 1) if name != 'Thumb' else (0, .35, .67, 1)
            positions = [root + direction*(length*t) for t in fractions]
            for bone, pos in zip(bones, positions):
                bone.translate(pos-bone.head)
            for bone, end in zip(bones, positions[1:]):
                bone.tail = end
            chains[name] = (root, direction, length, fractions)
        bpy.ops.object.mode_set(mode='OBJECT')

        for v in mesh.vertices:
            x = sign*v.co.x
            if x < .677:
                continue
            weights = {}
            def add(name, w):
                weights[side+name] = weights.get(side+name, 0.) + w
            def bind(name, share):
                root, axis, length, fractions = chains[name]
                distance = (v.co-root).dot(axis)
                # Gradual transfer at each pivot, rigid centres on each phalanx.
                width = min(.014, length*.115)
                a, b, c = [smooth(.5+(distance-length*at)/(2*radius))
                           for at, radius in zip(fractions, (.022, width, width*.83))]
                add('Hand', share*(1-a))
                for joint, value in zip(joints, (a-b, b-c, c)):
                    add(name+joint, share*value)

            point = tuple(v.co)
            if point in digit:
                bind(digit[point], 1.)
            elif x > .740:
                # Feather only at the knuckle web. Avoid transferring thumb motion
                # to the palm where the thumb passes near the index finger.
                def score(name):
                    diff = v.co-chains[name][0]
                    return exp(-(diff.y**2 + diff.z**2)/.00024)
                best = sorted(fingers, key=score, reverse=True)[:2]
                total = sum(map(score,best))
                for name in best:
                    bind(name, score(name)/total)
            else:
                root, axis, length, _ = chains['Thumb']
                radius = (v.co-root).cross(axis).length
                thumb_share = smooth((.036-radius)/.019)
                keep = 1-smooth((x-.677)/.022)
                for g in v.groups:
                    key = body.vertex_groups[g.group].name
                    weights[key] = g.weight*keep
                add('Hand', (1-keep)*(1-thumb_share))
                bind('Thumb', (1-keep)*thumb_share)
            entries = sorted(((w,k) for k,w in weights.items() if w>.0001),reverse=True)[:4]
            total = sum(w for w,k in entries)
            assert total > .98
            for group in [g.group for g in v.groups]:
                body.vertex_groups[group].remove([v.index])
            for w, key in entries:
                body.vertex_groups[key].add([v.index], w/total, 'REPLACE')
    for v in mesh.vertices:
        if abs(v.co.x) > .677:
            assert len(v.groups) <= 4 and abs(sum(g.weight for g in v.groups)-1) < .0001
    bpy.context.view_layer.update()
