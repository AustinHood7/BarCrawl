"""
BarCrawl UI art (run headless; it rebuilds everything from scratch, never touches other .blend files):
    blender --background --factory-startup --python ArtSource/ui_icons.py

Renders, with Cycles and a transparent background:
  â€¢ Assets/Resources/UI/Icons/<Name>.png  â€” 256 px 3D icons: Beer, Shot, Cocktail, Water, Cash, Home,
    Moon, Pin (the HUD loads them by name).
  â€¢ Assets/Resources/UI/Logo.png          â€” the "Bar Crawl" neon-tube logo with glow. Rendered on black
    with bloom, then keyed to straight alpha (alpha = brightness) so the glow survives on any background.
Saves the scene to ArtSource/UIIcons.blend for tweaking.
"""
import bpy, bmesh, math, os
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ICONS = os.path.join(ROOT, "Assets", "Resources", "UI", "Icons")
LOGO = os.path.join(ROOT, "Assets", "Resources", "UI", "Logo.png")
FONT = os.path.join(ROOT, "Assets", "Resources", "UI", "Fonts", "Pacifico-Regular.ttf")
BLEND = os.path.join(ROOT, "ArtSource", "UIIcons.blend")
os.makedirs(ICONS, exist_ok=True)


# â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€ scene â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    try:
        sc.render.engine = "CYCLES"
    except TypeError as e:
        print("engine:", e)
    sc.cycles.samples = 96
    sc.cycles.use_denoising = True
    sc.cycles.device = "CPU"
    sc.render.film_transparent = True
    sc.cycles.film_transparent_glass = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    world = bpy.data.worlds.new("World")
    sc.world = world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.03, 0.025, 0.06, 1)
    bg.inputs[1].default_value = 1.0
    return sc


def clear_objects():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)


def mat(name, color, rough=0.35, metal=0.0, transmission=0.0, emission=None, strength=0.0, ior=1.45, alpha=1.0, coat=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["IOR"].default_value = ior
    b.inputs["Alpha"].default_value = alpha
    for key in ("Transmission Weight", "Transmission"):
        if key in b.inputs:
            b.inputs[key].default_value = transmission
            break
    for key in ("Coat Weight", "Clearcoat"):
        if key in b.inputs:
            b.inputs[key].default_value = coat
            break
    if emission is not None:
        for key in ("Emission Color", "Emission"):
            if key in b.inputs:
                b.inputs[key].default_value = (*emission, 1)
                break
        b.inputs["Emission Strength"].default_value = strength
    return m


def assign(obj, m):
    obj.data.materials.clear()
    obj.data.materials.append(m)
    return obj


def smooth(obj, angle=40):
    for p in obj.data.polygons:
        p.use_smooth = True
    try:
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.shade_auto_smooth(angle=math.radians(angle))
    except Exception:
        pass
    return obj


def bevel(obj, width=0.02, segs=3):
    m = obj.modifiers.new("Bevel", "BEVEL")
    m.width = width
    m.segments = segs
    m.limit_method = "ANGLE"
    return obj


def lathe(name, profile, segments=64):
    """Revolve a (radius, z) profile around Z (a glass, a mug, a coin)."""
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        ring = []
        for i in range(segments):
            a = 2 * math.pi * i / segments
            ring.append(bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
        rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(obj)
    return smooth(obj)


def cyl(name, r, h, z=0.0, verts=48):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=h, location=(0, 0, z + h / 2))
    o = bpy.context.object
    o.name = name
    return o


def cube(name, size, loc, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.scale = size
    o.name = name
    return o


def sphere(name, r, loc):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=loc, segments=32, ring_count=16)
    o = bpy.context.object
    o.name = name
    return smooth(o)


def light(kind, loc, energy, color, size=1.0, target=(0, 0, 0.5)):
    data = bpy.data.lights.new(kind + "L", kind)
    data.energy = energy
    data.color = color
    if kind == "AREA":
        data.size = size
    o = bpy.data.objects.new(kind, data)
    bpy.context.collection.objects.link(o)
    o.location = loc
    d = Vector(target) - Vector(loc)
    o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    return o


def rig(focus=(0, 0, 0.55), dist=6.0, ortho=1.45, elev=14, yaw=-28):
    """Camera + three-point light tuned for small icons on a dark UI: warm key, pink and cyan rims."""
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ortho
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    e, y = math.radians(elev), math.radians(yaw)
    f = Vector(focus)
    cam.location = f + Vector((math.sin(y) * math.cos(e), -math.cos(y) * math.cos(e), math.sin(e))) * dist
    cam.rotation_euler = (f - cam.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    light("AREA", (-2.5, -3.0, 3.5), 220, (1.0, 0.92, 0.82), 2.5, focus)
    light("AREA", (3.0, 1.5, 2.0), 200, (1.0, 0.35, 0.75), 1.5, focus)
    light("AREA", (-3.0, 2.5, 1.0), 160, (0.35, 0.85, 1.0), 1.5, focus)
    light("AREA", (0.5, -3.0, -0.5), 30, (1.0, 0.85, 0.7), 3.0, focus)


def render(path, size=256):
    sc = bpy.context.scene
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("wrote", path)


# â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€ materials â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

def M():
    return {
        "glass": mat("Glass", (0.85, 0.92, 1.0), rough=0.04, alpha=0.22, coat=1.0),
        "beer": mat("Beer", (1.0, 0.48, 0.02), rough=0.15, emission=(1.0, 0.45, 0.02), strength=0.45),
        "foam": mat("Foam", (1.0, 0.97, 0.9), rough=0.8),
        "whisky": mat("Whisky", (0.85, 0.3, 0.03), rough=0.12, emission=(0.85, 0.28, 0.02), strength=0.4),
        "pink": mat("Cosmo", (1.0, 0.18, 0.5), rough=0.12, emission=(1.0, 0.1, 0.4), strength=0.35),
        "water": mat("Water", (0.4, 0.75, 1.0), rough=0.1, emission=(0.15, 0.5, 1.0), strength=0.35),
        "ice": mat("Ice", (0.85, 0.95, 1.0), rough=0.25, emission=(0.6, 0.85, 1.0), strength=0.25),
        "lime": mat("Lime", (0.45, 0.9, 0.1), rough=0.4, emission=(0.4, 0.9, 0.05), strength=0.3),
        "cherry": mat("Cherry", (0.75, 0.02, 0.06), rough=0.15, coat=1.0),
        "gold": mat("Gold", (1.0, 0.72, 0.25), rough=0.22, metal=1.0),
        "goldDark": mat("GoldDark", (0.8, 0.5, 0.12), rough=0.3, metal=1.0),
        "wall": mat("Wall", (0.75, 0.68, 0.62), rough=0.6),
        "roof": mat("Roof", (0.85, 0.2, 0.3), rough=0.45),
        "window": mat("Window", (1.0, 0.75, 0.3), rough=0.3, emission=(1.0, 0.65, 0.2), strength=6.0),
        "door": mat("Door", (0.25, 0.14, 0.3), rough=0.5),
        "moon": mat("Moon", (1.0, 0.88, 0.6), rough=0.7, emission=(1.0, 0.8, 0.45), strength=0.25),
        "pin": mat("Pin", (1.0, 0.12, 0.45), rough=0.25, coat=1.0, emission=(1.0, 0.05, 0.35), strength=0.15),
        "pinDot": mat("PinDot", (1.0, 1.0, 1.0), rough=0.3, emission=(1.0, 0.95, 0.9), strength=0.8),
    }


# â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€ icons â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

def icon_beer(m):
    shell = lathe("Mug", [(0.0, 0.0), (0.36, 0.0), (0.38, 0.03), (0.38, 0.92), (0.34, 0.92), (0.34, 0.1), (0.0, 0.1)])
    assign(shell, m["glass"])
    assign(cyl("Beer", 0.335, 0.72, 0.1), m["beer"])
    smooth(assign(cyl("FoamBase", 0.345, 0.12, 0.8), m["foam"]))
    for i, (x, y, r) in enumerate([(0.15, -0.12, 0.14), (-0.12, -0.15, 0.13), (0.0, 0.12, 0.15), (-0.2, 0.08, 0.12), (0.22, 0.1, 0.12)]):
        assign(sphere(f"Foam{i}", r, (x, y, 0.94)), m["foam"])
    assign(sphere("Drip", 0.07, (-0.3, -0.18, 0.86)), m["foam"])
    bpy.ops.mesh.primitive_torus_add(major_radius=0.22, minor_radius=0.055, location=(0.42, 0, 0.5), rotation=(math.pi / 2, 0, 0))
    h = smooth(bpy.context.object)
    assign(h, m["glass"])
    rig(focus=(0.05, 0, 0.52), ortho=1.42)


def icon_shot(m):
    shell = lathe("Shot", [(0.0, 0.0), (0.24, 0.0), (0.3, 0.62), (0.27, 0.62), (0.215, 0.14), (0.0, 0.14)])
    assign(shell, m["glass"])
    assign(lathe("Whisky", [(0.0, 0.15), (0.212, 0.15), (0.255, 0.48), (0.0, 0.48)]), m["whisky"])
    rig(focus=(0, 0, 0.34), ortho=0.95)


def icon_cocktail(m):
    glass = lathe("Martini", [(0.0, 0.0), (0.26, 0.0), (0.26, 0.025), (0.04, 0.04), (0.025, 0.08), (0.025, 0.5),
                              (0.04, 0.54), (0.5, 0.98), (0.47, 0.98), (0.03, 0.56), (0.0, 0.56)], 72)
    assign(glass, m["glass"])
    assign(lathe("Cosmo", [(0.0, 0.58), (0.04, 0.58), (0.4, 0.88), (0.0, 0.88)], 72), m["pink"])
    # Pick with a cherry, and a lime wheel on the rim.
    bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=0.01, depth=0.7, location=(0.08, 0, 0.98), rotation=(0, math.radians(-28), 0))
    assign(bpy.context.object, m["gold"])
    assign(sphere("Cherry", 0.08, (0.02, 0, 0.88)), m["cherry"])
    bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=0.17, depth=0.04, location=(-0.42, 0, 1.0), rotation=(math.radians(90), math.radians(20), 0))
    assign(smooth(bpy.context.object), m["lime"])
    rig(focus=(-0.02, 0, 0.55), ortho=1.45)


def icon_water(m):
    shell = lathe("Tumbler", [(0.0, 0.0), (0.3, 0.0), (0.33, 0.95), (0.305, 0.95), (0.275, 0.08), (0.0, 0.08)])
    assign(shell, m["glass"])
    assign(lathe("Water", [(0.0, 0.085), (0.272, 0.085), (0.296, 0.7), (0.0, 0.7)]), m["water"])
    for i, (x, y, z, r) in enumerate([(0.08, -0.06, 0.66, 20), (-0.1, 0.05, 0.62, -15), (0.02, 0.1, 0.48, 35)]):
        c = cube(f"Ice{i}", (0.17, 0.17, 0.17), (x, y, z), (math.radians(r), math.radians(r * 0.7), math.radians(r * 1.3)))
        assign(bevel(c, 0.025), m["ice"])
    bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=0.16, depth=0.035, location=(0.28, -0.08, 0.95), rotation=(math.radians(80), 0, math.radians(30)))
    assign(smooth(bpy.context.object), mat("Lemon", (1.0, 0.85, 0.1), rough=0.4, emission=(1.0, 0.8, 0.1), strength=0.3))
    rig(focus=(0.02, 0, 0.5), ortho=1.32)


def icon_cash(m):
    prof = [(0.0, 0.0), (0.36, 0.0), (0.38, 0.015), (0.38, 0.075), (0.36, 0.09), (0.0, 0.09)]
    for i, (x, y) in enumerate([(0, 0), (0.02, -0.01), (-0.015, 0.01), (0.01, 0.0)]):
        c = lathe(f"Coin{i}", [(r, z + i * 0.095) for r, z in prof])
        c.location = (x - 0.15, y, 0)
        assign(c, m["gold"])
    # Face detail on the top coin: a raised rim and a "$".
    top = 4 * 0.095
    rim = lathe("Rim", [(0.27, top - 0.01), (0.3, top - 0.01), (0.3, top + 0.012), (0.27, top + 0.012)])
    rim.location = (-0.14, 0, 0)
    assign(rim, m["goldDark"])
    bpy.ops.object.text_add(location=(-0.14, 0, top - 0.005))
    t = bpy.context.object
    t.data.body = "$"
    t.data.align_x = "CENTER"
    t.data.align_y = "CENTER"
    t.data.size = 0.42
    t.data.extrude = 0.02
    t.data.bevel_depth = 0.004
    assign(t, m["goldDark"])
    leaning = lathe("Lean", prof)
    leaning.location = (0.32, 0.05, 0.36)
    leaning.rotation_euler = (math.radians(75), 0, math.radians(-20))
    assign(leaning, m["gold"])
    rig(focus=(0.02, 0, 0.25), ortho=1.25, elev=26)


def icon_home(m):
    assign(bevel(cube("House", (0.72, 0.6, 0.55), (0, 0, 0.275)), 0.02), m["wall"])
    bm = bmesh.new()
    v = [bm.verts.new(p) for p in [(-0.44, -0.36, 0.53), (0.44, -0.36, 0.53), (0.0, -0.36, 0.95),
                                   (-0.44, 0.36, 0.53), (0.44, 0.36, 0.53), (0.0, 0.36, 0.95)]]
    for f in [(0, 1, 2), (5, 4, 3), (0, 3, 4, 1), (1, 4, 5, 2), (2, 5, 3, 0)]:
        bm.faces.new([v[i] for i in f])
    me = bpy.data.meshes.new("Roof")
    bm.to_mesh(me)
    bm.free()
    roof = bpy.data.objects.new("Roof", me)
    bpy.context.collection.objects.link(roof)
    sol = roof.modifiers.new("Thick", "SOLIDIFY")
    sol.thickness = 0.06
    assign(bevel(roof, 0.01), m["roof"])
    assign(cube("Chimney", (0.12, 0.12, 0.28), (0.22, 0.12, 0.88)), m["roof"])
    assign(cube("Door", (0.18, 0.04, 0.3), (-0.14, -0.305, 0.15)), m["door"])
    assign(cube("Window", (0.2, 0.04, 0.17), (0.16, -0.305, 0.32)), m["window"])
    assign(cube("Window2", (0.04, 0.2, 0.17), (0.365, 0.05, 0.32)), m["window"])
    rig(focus=(0, 0, 0.47), ortho=1.35, elev=18)


def icon_moon(m):
    # A chunky crescent: the outline of a disc minus an offset disc, extruded toward the camera and bevelled.
    R, c0, r, c1 = 0.46, (0.0, 0.5), 0.4, (0.24, 0.66)
    inside = lambda p, c, rad: (p[0] - c[0]) ** 2 + (p[1] - c[1]) ** 2 < rad * rad
    n = 240
    outer = [(c0[0] + R * math.cos(2 * math.pi * i / n), c0[1] + R * math.sin(2 * math.pi * i / n)) for i in range(n)]
    cut = [(c1[0] + r * math.cos(2 * math.pi * i / n), c1[1] + r * math.sin(2 * math.pi * i / n)) for i in range(n)]
    # Walk the outer circle from the first point outside the cut, then back along the cut's inner arc.
    start = next(i for i in range(n) if not inside(outer[i], c1, r) and inside(outer[i - 1], c1, r))
    arc = []
    for k in range(n):
        p = outer[(start + k) % n]
        if inside(p, c1, r):
            break
        arc.append(p)
    inner = [p for p in cut if inside(p, c0, R)]
    # Order the inner arc from the end of the outer arc back to its start.
    e = arc[-1]
    j = min(range(len(cut)), key=lambda i: (cut[i][0] - e[0]) ** 2 + (cut[i][1] - e[1]) ** 2)
    back = []
    for k in range(n):
        p = cut[(j - k) % n]
        if not inside(p, c0, R) and k > 2:
            break
        back.append(p)
    pts = arc + back[1:-1]
    bm = bmesh.new()
    verts = [bm.verts.new((x, 0.0, z)) for x, z in pts]
    bm.faces.new(verts)
    me = bpy.data.meshes.new("Moon")
    bm.to_mesh(me)
    bm.free()
    moon = bpy.data.objects.new("Moon", me)
    bpy.context.collection.objects.link(moon)
    sol = moon.modifiers.new("Thick", "SOLIDIFY")
    sol.thickness = 0.16
    sol.offset = 0
    bv = moon.modifiers.new("Bevel", "BEVEL")
    bv.width = 0.05
    bv.segments = 6
    bv.limit_method = "ANGLE"
    bv.angle_limit = math.radians(60)
    assign(smooth(moon, 50), m["moon"])
    for i, (x, z, rr) in enumerate([(-0.28, 0.32, 0.035), (-0.3, 0.58, 0.025), (-0.08, 0.15, 0.03)]):
        assign(sphere(f"Crater{i}", rr, (x, -0.075, z)), mat("Crater", (0.85, 0.68, 0.42), rough=0.8))
    rig(focus=(0, 0, 0.5), ortho=1.15, elev=6, yaw=-12)

def icon_pin(m):
    # A map pin: a sphere melting into a cone, with a glowing dot.
    pin = lathe("Pin", [(0.0, 0.0)] + [(0.34 * math.sin(t * math.pi / 2) ** 1.6, 0.0 + t * 0.62) for t in [i / 12 for i in range(1, 13)]]
                + [(0.34 * math.cos(a), 0.62 + 0.34 * math.sin(a)) for a in [i * math.pi / 24 for i in range(1, 12)]] + [(0.0, 0.96)], 64)
    assign(pin, m["pin"])
    bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=0.13, depth=0.6, location=(0, 0, 0.66), rotation=(math.pi / 2, 0, 0))
    assign(smooth(bpy.context.object), m["pinDot"])
    rig(focus=(0, 0, 0.5), ortho=1.15, elev=10, yaw=-15)


# â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€ logo â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

def logo():
    """'Bar Crawl' as neon tubes: a hot pink script with a warm cream core, glow via the compositor."""
    clear_objects()
    sc = bpy.context.scene
    sc.render.film_transparent = False
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1)
    sc.cycles.samples = 64
    font = bpy.data.fonts.load(FONT)

    def neon_text(body, loc, size, color, core):
        bpy.ops.object.text_add(location=loc)
        t = bpy.context.object
        t.data.body = body
        t.data.font = font
        t.data.size = size
        t.data.align_x = "CENTER"
        t.data.align_y = "CENTER"
        t.data.fill_mode = "NONE"
        t.data.offset = -0.0
        t.data.bevel_depth = 0.022 * size
        t.data.bevel_resolution = 4
        t.data.resolution_u = 24
        assign(t, mat("Neon_" + body, color, emission=color, strength=5.0))
        t.rotation_euler = (math.pi / 2, 0, 0)

    neon_text("Bar Crawl", (0, 0, 0.15), 1.6, (1.0, 0.1, 0.5), None)
    # A short cyan underline under "Crawl".
    bpy.ops.curve.primitive_bezier_curve_add(location=(0, 0, -0.78))
    sw = bpy.context.object
    sw.rotation_euler = (math.pi / 2, 0, 0)
    pts = sw.data.splines[0].bezier_points
    pts[0].co = (-1.7, 0.05, 0)
    pts[0].handle_left = (-1.9, 0.0, 0)
    pts[0].handle_right = (-0.6, -0.12, 0)
    pts[1].co = (1.9, 0.1, 0)
    pts[1].handle_left = (0.8, -0.18, 0)
    pts[1].handle_right = (2.1, 0.15, 0)
    sw.data.bevel_depth = 0.028
    sw.data.bevel_resolution = 4
    sw.data.materials.append(mat("NeonCyan", (0.1, 0.8, 1.0), emission=(0.1, 0.8, 1.0), strength=5.0))
    # AgX desaturates the hottest part of each tube toward white, like a real lit tube.
    try:
        sc.view_settings.view_transform = "AgX"
    except TypeError:
        pass

    cam_data = bpy.data.cameras.new("LogoCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 6.4
    cam = bpy.data.objects.new("LogoCam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = (0, -10, 0)
    cam.rotation_euler = (math.pi / 2, 0, 0)
    sc.camera = cam
    sc.render.resolution_x = 1024
    sc.render.resolution_y = 512

    # Bloom in the compositor (Glare node, Fog Glow).
    sc.use_nodes = True
    tree = sc.compositing_node_group if hasattr(sc, "compositing_node_group") else sc.node_tree
    if tree is None:
        tree = bpy.data.node_groups.new("Compositor", "CompositorNodeTree")
        sc.compositing_node_group = tree
    for n in list(tree.nodes):
        tree.nodes.remove(n)
    rl = tree.nodes.new("CompositorNodeRLayers")
    glare = tree.nodes.new("CompositorNodeGlare")
    for attr, val in (("glare_type", "FOG_GLOW"), ("quality", "HIGH"), ("size", 9), ("threshold", 0.6)):
        try:
            setattr(glare, attr, val)
        except Exception:
            pass
    for key, val in (("Type", "Fog Glow"), ("Quality", "High"), ("Size", 0.5), ("Threshold", 0.5), ("Strength", 0.8)):
        if key in glare.inputs:
            try:
                glare.inputs[key].default_value = val
            except Exception:
                pass
    try:
        out = tree.nodes.new("CompositorNodeComposite")
    except RuntimeError:
        out = tree.nodes.new("NodeGroupOutput")
        if not tree.interface.items_tree:
            tree.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    tree.links.new(rl.outputs["Image"], glare.inputs[0])
    tree.links.new(glare.outputs[0], out.inputs[0])

    sc.render.image_settings.color_mode = "RGB"
    tmp = os.path.join(ROOT, "ArtSource", "_logo_black.png")
    sc.render.filepath = tmp
    bpy.ops.render.render(write_still=True)

    # Key to straight alpha: alpha = brightest channel, colour = rgb / alpha (keeps the glow on any background).
    import numpy as np
    img = bpy.data.images.load(tmp)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    rgb = px[..., :3]
    a = np.clip(rgb.max(axis=2), 0, 1)
    out_rgb = np.where(a[..., None] > 1e-4, rgb / np.maximum(a[..., None], 1e-4), 0)
    res = np.dstack([np.clip(out_rgb, 0, 1), a]).astype(np.float32)
    o = bpy.data.images.new("Logo", w, h, alpha=True)
    o.pixels = res.ravel().tolist()
    o.filepath_raw = LOGO
    o.file_format = "PNG"
    o.save()
    os.remove(tmp)
    print("wrote", LOGO)


# â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€ main â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

ICON_BUILDERS = {
    "Beer": icon_beer, "Shot": icon_shot, "Cocktail": icon_cocktail, "Water": icon_water,
    "Cash": icon_cash, "Home": icon_home, "Moon": icon_moon, "Pin": icon_pin,
}

import sys
only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

reset()
for name, build in ICON_BUILDERS.items():
    if only and name not in only:
        continue
    clear_objects()
    m = M()
    build(m)
    render(os.path.join(ICONS, name + ".png"))
if not only or "Logo" in only:
    logo()
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("done")
