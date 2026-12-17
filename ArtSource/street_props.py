"""
BarCrawl street props (run headless):
    blender --background --factory-startup --python ArtSource/street_props.py

Builds low-poly street dressing props into ArtSource/StreetProps.blend (one collection per prop)
and exports each to Assets/Resources/CityProps/Street/<Name>.fbx.

Conventions (same as CityProps.blend): 1 unit = 1 m, origin at the centre of the base on the
ground, a prop's FRONT faces Blender -Y (becomes Unity +Z), material names are the slot names
CityDressing remaps at runtime (Metal, Paint, Glass, Plastic, Stripe, Wood, ...).
Edit and re-run; it rebuilds the file from scratch. Never touches CityProps.blend.
"""
import bpy, math, bmesh, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BLEND = os.path.join(ROOT, "ArtSource", "StreetProps.blend")
OUT = os.path.join(ROOT, "Assets", "Resources", "CityProps", "Street")

# Preview colours only: Unity replaces every material by slot name.
COLORS = {
    "Metal": (0.15, 0.16, 0.17), "Paint": (0.1, 0.3, 0.55), "Glass": (0.05, 0.07, 0.1), "Plastic": (0.05, 0.05, 0.05),
    "Stripe": (0.9, 0.9, 0.9), "Wood": (0.35, 0.22, 0.12), "WoodDark": (0.2, 0.12, 0.07), "Stone": (0.4, 0.39, 0.37),
    "Foliage": (0.06, 0.16, 0.05), "Sign": (0.05, 0.35, 0.15), "Housing": (0.12, 0.12, 0.05), "LightRed": (1, 0.1, 0.05),
    "LightAmber": (1, 0.6, 0.05), "LightGreen": (0.1, 1, 0.4), "Board": (0.05, 0.07, 0.06), "Seat": (0.4, 0.1, 0.08),
    "Top": (0.3, 0.3, 0.3), "Chrome": (0.6, 0.6, 0.62), "Unit": (0.55, 0.55, 0.53), "Grille": (0.1, 0.1, 0.1),
    "Bronze": (0.25, 0.17, 0.08), "Orange": (1, 0.35, 0.02), "Bag": (0.03, 0.03, 0.035),
}


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        c = COLORS.get(name, (0.5, 0.5, 0.5))
        m.diffuse_color = (c[0], c[1], c[2], 1)
    return m


def _finish(obj, mat):
    obj.data.materials.append(material(mat))
    return obj


# Soft look: every box edge and cylinder rim gets a small rounded bevel; joined props are shaded
# smooth with sharp edges only past SHARP_ANGLE, so nothing reads as a raw faceted block.
BEVEL_SEGMENTS = 3
SHARP_ANGLE = math.radians(35)


def _bevel(o, width, edge_filter=None):
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(o.data)
    edges = [e for e in bm.edges if edge_filter is None or edge_filter(e)]
    if edges and width > 0.0005:
        bmesh.ops.bevel(bm, geom=edges, offset=width, offset_type='OFFSET', segments=BEVEL_SEGMENTS,
                        profile=0.5, affect='EDGES', clamp_overlap=True)
    bm.to_mesh(o.data)
    bm.free()


def box(size, loc, mat, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    _bevel(o, min(0.02, 0.18 * min(size)))
    return _finish(o, mat)


def cyl(radius, depth, loc, mat, rot=(0, 0, 0), verts=20, radius2=None):
    verts = max(verts, 16)
    if radius2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc, rotation=rot)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=radius, radius2=radius2, depth=depth, location=loc, rotation=rot)
    o = bpy.context.active_object
    h = depth / 2 - 1e-5
    r = min(radius, radius2) if radius2 else radius
    # Round the cap rims (edges with both ends on a cap; cones with a point have none on top).
    _bevel(o, min(0.015, 0.25 * max(r, 0.002), 0.25 * depth),
           lambda e: all(abs(v.co.z) >= h for v in e.verts) and abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-5)
    return _finish(o, mat)


def sphere(radius, loc, mat, scale=(1, 1, 1), seg=10, rings=6):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=max(seg, 18), ring_count=max(rings, 10), radius=radius, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    return _finish(o, mat)


def ico(radius, loc, mat, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=radius, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    return _finish(o, mat)


def bar(p0, p1, radius, mat, verts=12):
    """Cylinder from p0 to p1."""
    import mathutils
    a, b = mathutils.Vector(p0), mathutils.Vector(p1)
    d = b - a
    o = cyl(radius, d.length, (a + b) / 2, mat, verts=verts)
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = d.to_track_quat('Z', 'Y')
    return o


def make(name, parts):
    """Join parts into one object called `name` in its own collection, origin at world origin (base centre)."""
    coll = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(coll)
    bpy.ops.object.select_all(action='DESELECT')
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = o.data.name = name
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    # Merge duplicate material slots created by joining.
    seen = {}
    for i, s in enumerate(o.material_slots):
        seen.setdefault(s.material.name, i)
    for poly in o.data.polygons:
        poly.material_index = seen[o.material_slots[poly.material_index].material.name]
    for i in reversed(range(len(o.material_slots))):
        if seen[o.material_slots[i].material.name] != i:
            o.active_material_index = i
            bpy.ops.object.material_slot_remove()
    for poly in o.data.polygons:
        poly.use_smooth = True
    o.data.set_sharp_from_angle(angle=SHARP_ANGLE)
    for c in o.users_collection:
        c.objects.unlink(o)
    coll.objects.link(o)
    return o


# ─────────────────────────── props ───────────────────────────

def traffic_light():
    p = [cyl(0.1, 5.4, (0, 0, 2.7), "Metal"), cyl(0.16, 0.3, (0, 0, 0.15), "Metal"),
         bar((0, 0, 5.1), (0, -3.4, 5.1), 0.06, "Metal"), bar((0, -0.8, 5.1), (0, 0, 4.4), 0.04, "Metal")]
    # Signal head hanging at the end of the arm, lenses on both sides (traffic both ways along X).
    p.append(box((0.32, 0.36, 1.05), (0, -3.1, 4.45), "Housing"))
    for side in (-1, 1):
        for z, m in ((4.78, "LightRed"), (4.45, "LightAmber"), (4.12, "LightGreen")):
            p.append(cyl(0.11, 0.04, (side * 0.17, -3.1, z), m, rot=(0, math.pi / 2, 0)))
            p.append(box((0.04, 0.26, 0.05), (side * 0.2, -3.1, z + 0.14), "Housing"))
    # Pedestrian signal on the pole.
    p.append(box((0.3, 0.22, 0.32), (0, -0.2, 2.8), "Housing"))
    return make("TrafficLight", p)


def street_sign():
    p = [cyl(0.04, 3.1, (0, 0, 1.55), "Metal"),
         box((0.95, 0.025, 0.2), (0, 0, 2.95), "Sign"),
         box((0.025, 0.95, 0.2), (0, 0, 2.7), "Sign"),
         box((0.5, 0.03, 0.5), (0, -0.04, 2.2), "Stripe", rot=(0, math.radians(45), 0))]
    return make("StreetSign", p)


def parking_meter():
    p = [cyl(0.04, 1.05, (0, 0, 0.52), "Metal"), box((0.2, 0.14, 0.28), (0, 0, 1.18), "Paint"),
         sphere(0.11, (0, 0, 1.33), "Paint", scale=(1, 0.65, 0.6)), box((0.12, 0.02, 0.1), (0, -0.075, 1.22), "Glass")]
    return make("ParkingMeter", p)


def newspaper_box():
    p = [box((0.48, 0.42, 0.72), (0, 0, 0.62), "Paint"), box((0.38, 0.02, 0.28), (0, -0.215, 0.78), "Glass"),
         box((0.3, 0.03, 0.04), (0, -0.22, 0.58), "Metal"), box((0.5, 0.44, 0.04), (0, 0, 1.0), "Paint")]
    for x in (-0.18, 0.18):
        for y in (-0.15, 0.15):
            p.append(cyl(0.02, 0.26, (x, y, 0.13), "Metal"))
    return make("NewspaperBox", p)


def trash_bags():
    p = [sphere(0.32, (0, 0, 0.28), "Bag", scale=(1, 0.9, 0.85)), sphere(0.28, (0.42, 0.12, 0.24), "Bag", scale=(1, 1, 0.85)),
         sphere(0.24, (0.15, 0.36, 0.2), "Bag", scale=(1.1, 0.9, 0.8)), sphere(0.22, (0.22, 0.12, 0.62), "Bag", scale=(1, 1, 0.8))]
    for x, y, z in ((0, 0, 0.55), (0.42, 0.12, 0.47), (0.22, 0.12, 0.8)):
        p.append(cyl(0.06, 0.12, (x, y, z), "Bag", radius2=0.01, verts=6))
    return make("TrashBags", p)


def bike_rack():
    p = []
    for x in (-0.75, -0.25, 0.25, 0.75):
        p += [bar((x, -0.3, 0), (x, -0.3, 0.75), 0.025, "Metal"), bar((x, 0.3, 0), (x, 0.3, 0.75), 0.025, "Metal"),
              bar((x, -0.3, 0.75), (x, 0.3, 0.75), 0.025, "Metal")]
    p.append(bar((-0.75, 0, 0.02), (0.75, 0, 0.02), 0.02, "Metal"))
    return make("BikeRack", p)


def planter():
    p = [box((1.2, 0.6, 0.5), (0, 0, 0.25), "Stone"), box((1.26, 0.66, 0.06), (0, 0, 0.5), "Stone")]
    for x in (-0.35, 0.05, 0.4):
        p.append(ico(0.3, (x, 0, 0.62), "Foliage", scale=(1, 0.9, 0.8)))
    return make("Planter", p)


def bollard():
    p = [cyl(0.1, 0.85, (0, 0, 0.425), "Metal"), sphere(0.1, (0, 0, 0.85), "Metal", scale=(1, 1, 0.5)),
         cyl(0.104, 0.08, (0, 0, 0.7), "Stripe")]
    return make("Bollard", p)


def traffic_cone():
    p = [box((0.38, 0.38, 0.04), (0, 0, 0.02), "Orange"), cyl(0.15, 0.66, (0, 0, 0.37), "Orange", radius2=0.025),
         cyl(0.106, 0.1, (0, 0, 0.42), "Stripe", radius2=0.085)]
    return make("TrafficCone", p)


def barrier():
    p = []
    for x in (-0.7, 0.7):
        p += [bar((x, -0.3, 0), (x, 0, 1.0), 0.03, "Plastic"), bar((x, 0.3, 0), (x, 0, 1.0), 0.03, "Plastic")]
    p += [box((1.6, 0.04, 0.2), (0, -0.06, 0.85), "Stripe"), box((1.6, 0.04, 0.2), (0, -0.12, 0.45), "Orange")]
    return make("Barrier", p)


def manhole():
    p = [cyl(0.42, 0.03, (0, 0, 0.015), "Metal", verts=20)]
    for i in range(5):
        p.append(box((0.6, 0.03, 0.01), (0, -0.24 + i * 0.12, 0.033), "Grille"))
    return make("Manhole", p)


def drain():
    p = [box((0.8, 0.4, 0.02), (0, 0, 0.01), "Metal")]
    for i in range(7):
        p.append(box((0.04, 0.34, 0.012), (-0.3 + i * 0.1, 0, 0.022), "Grille"))
    return make("Drain", p)


def pallet():
    p = [box((1.2, 0.1, 0.1), (0, y, 0.05), "Wood") for y in (-0.45, 0, 0.45)]
    p += [box((0.12, 1.0, 0.025), (x, 0, 0.115), "Wood") for x in (-0.54, -0.33, -0.11, 0.11, 0.33, 0.54)]
    return make("Pallet", p)


def crate():
    p = [box((0.6, 0.6, 0.6), (0, 0, 0.3), "Wood")]
    for z in (0.03, 0.57):
        p += [box((0.62, 0.62, 0.06), (0, 0, z), "WoodDark")]
    p.append(box((0.62, 0.03, 0.06), (0, -0.3, 0.3), "WoodDark", rot=(0, math.radians(45), 0)))
    return make("Crate", p)


def steam_vent():
    p = [cyl(0.36, 0.1, (0, 0, 0.05), "Metal", verts=16)]
    for i in range(5):
        p.append(box((0.6, 0.04, 0.02), (0, -0.2 + i * 0.1, 0.105), "Grille"))
    return make("SteamVent", p)


def cafe_table():
    p = [cyl(0.36, 0.035, (0, 0, 0.74), "Top", verts=16), cyl(0.035, 0.72, (0, 0, 0.37), "Metal"),
         cyl(0.22, 0.03, (0, 0, 0.015), "Metal", verts=12)]
    return make("CafeTable", p)


def cafe_chair():
    # Front (where you sit from) faces -Y; backrest on +Y.
    p = [box((0.42, 0.42, 0.04), (0, 0, 0.46), "Seat"), box((0.42, 0.03, 0.4), (0, 0.2, 0.7), "Seat")]
    for x in (-0.18, 0.18):
        for y in (-0.18, 0.18):
            p.append(cyl(0.017, 0.46, (x, y, 0.23), "Metal", verts=6))
        p.append(cyl(0.017, 0.5, (x, 0.2, 0.7), "Metal", verts=6))
    return make("CafeChair", p)


def stanchion():
    p = [cyl(0.17, 0.04, (0, 0, 0.02), "Chrome", verts=14), cyl(0.03, 0.92, (0, 0, 0.48), "Chrome"),
         sphere(0.05, (0, 0, 0.96), "Chrome")]
    return make("Stanchion", p)


def chalkboard():
    a = math.radians(12)
    p = [box((0.62, 0.03, 0.95), (0, -0.1, 0.47), "Wood", rot=(a, 0, 0)), box((0.62, 0.03, 0.95), (0, 0.1, 0.47), "Wood", rot=(-a, 0, 0)),
         box((0.52, 0.01, 0.8), (0, -0.12, 0.5), "Board", rot=(a, 0, 0)), box((0.52, 0.01, 0.8), (0, 0.12, 0.5), "Board", rot=(-a, 0, 0))]
    return make("ChalkboardSign", p)


def wall_ac():
    # Mounted on a wall: back face at y = 0 (+Y side is the wall), unit sticks out toward -Y.
    p = [box((0.75, 0.48, 0.5), (0, -0.26, 0.25), "Unit"), box((0.6, 0.01, 0.36), (0, -0.505, 0.25), "Grille"),
         box((0.05, 0.5, 0.04), (-0.3, -0.25, -0.02), "Metal"), box((0.05, 0.5, 0.04), (0.3, -0.25, -0.02), "Metal")]
    return make("WallAC", p)


def picnic_table():
    p = [box((1.8, 0.75, 0.05), (0, 0, 0.75), "Wood"), box((1.8, 0.28, 0.04), (0, -0.62, 0.45), "Wood"),
         box((1.8, 0.28, 0.04), (0, 0.62, 0.45), "Wood")]
    for x in (-0.7, 0.7):
        p += [bar((x, -0.75, 0), (x, 0.0, 0.74), 0.04, "WoodDark"), bar((x, 0.75, 0), (x, 0.0, 0.74), 0.04, "WoodDark"),
              box((0.06, 1.5, 0.06), (x, 0, 0.42), "WoodDark")]
    return make("PicnicTable", p)


def bush():
    p = [ico(0.6, (0, 0, 0.5), "Foliage", scale=(1, 0.9, 0.8)), ico(0.45, (0.45, 0.15, 0.4), "Foliage"),
         ico(0.42, (-0.4, -0.1, 0.38), "Foliage"), ico(0.35, (0.05, -0.35, 0.65), "Foliage")]
    return make("Bush", p)


def statue():
    p = [box((1.4, 1.4, 0.3), (0, 0, 0.15), "Stone"), box((1.0, 1.0, 1.3), (0, 0, 0.95), "Stone"),
         box((1.15, 1.15, 0.12), (0, 0, 1.66), "Stone"),
         cyl(0.18, 0.9, (-0.12, 0, 2.17), "Bronze", verts=8), cyl(0.18, 0.9, (0.12, 0, 2.17), "Bronze", verts=8),
         cyl(0.32, 0.9, (0, 0, 2.95), "Bronze", verts=10, radius2=0.26), sphere(0.2, (0, -0.02, 3.6), "Bronze"),
         bar((0.3, 0, 3.3), (0.55, -0.25, 3.95), 0.08, "Bronze"),     # raised arm, pointing the way home
         bar((-0.3, 0, 3.3), (-0.38, 0, 2.65), 0.08, "Bronze"),
         cyl(0.07, 0.25, (0.6, -0.3, 4.1), "Bronze", verts=8)]       # holding a bottle, naturally
    return make("Statue", p)


def phone_booth():
    p = [box((1.0, 1.0, 0.08), (0, 0, 0.04), "Paint"), box((1.04, 1.04, 0.18), (0, 0, 2.3), "Paint"),
         box((0.8, 0.04, 0.22), (0, -0.52, 2.3), "Sign")]
    for x in (-0.47, 0.47):
        for y in (-0.47, 0.47):
            p.append(box((0.08, 0.08, 2.2), (x, y, 1.15), "Paint"))
    p += [box((0.86, 0.02, 1.7), (0, 0.48, 1.2), "Glass"), box((0.02, 0.86, 1.7), (-0.48, 0, 1.2), "Glass"),
          box((0.02, 0.86, 1.7), (0.48, 0, 1.2), "Glass"), box((0.86, 0.02, 1.5), (0, -0.48, 1.25), "Glass"),
          box((0.3, 0.12, 0.4), (0, 0.38, 1.4), "Metal")]
    return make("PhoneBooth", p)


def scaffolding():
    # 3 m wide along X, 1.2 m deep (wall side +Y), two levels. Open underneath so you can walk through.
    p = []
    for x in (-1.5, 1.5):
        for y in (-0.6, 0.6):
            p.append(bar((x, y, 0), (x, y, 4.6), 0.035, "Metal"))
    for z in (2.2, 4.2):
        p.append(box((3.0, 1.2, 0.05), (0, 0, z), "Wood"))
        p.append(bar((-1.5, -0.6, z + 0.9), (1.5, -0.6, z + 0.9), 0.025, "Metal"))
        for y in (-0.6, 0.6):
            p.append(bar((-1.5, y, z), (1.5, y, z), 0.03, "Metal"))
    p.append(bar((-1.5, -0.6, 2.2), (1.5, -0.6, 4.2), 0.025, "Metal"))
    p.append(box((3.0, 0.02, 1.2), (0, -0.62, 3.0), "Orange"))   # safety mesh
    return make("Scaffolding", p)


PROPS = [traffic_light, street_sign, parking_meter, newspaper_box, trash_bags, bike_rack, planter, bollard,
         traffic_cone, barrier, manhole, drain, pallet, crate, steam_vent, cafe_table, cafe_chair, stanchion,
         chalkboard, wall_ac, picnic_table, bush, statue, phone_booth, scaffolding]


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(OUT, exist_ok=True)
    objs = [f() for f in PROPS]

    for o in objs:
        bpy.ops.object.select_all(action='DESELECT')
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(OUT, o.name + ".fbx"), use_selection=True, object_types={'MESH'},
            axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
            mesh_smooth_type='FACE', use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')

    # Lay them out in a row for browsing the .blend (export happened at the origin).
    x = 0.0
    for o in objs:
        w = o.dimensions.x
        o.location.x = x + w / 2
        x += w + 1.0
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)

    with open(os.path.join(ROOT, "Logs", "street_props.txt"), "w") as f:
        for o in objs:
            d = o.dimensions
            f.write(f"{o.name:16s} {len(o.data.polygons):5d} faces  {d.x:.2f} x {d.y:.2f} x {d.z:.2f} m  slots={[s.material.name for s in o.material_slots]}\n")


main()
