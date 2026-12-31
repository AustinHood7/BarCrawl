"""Run in Blender background: sh ArtSource/Alien/run.sh preview.py <file.blend> <tag> [x0 x1 z0 z1 [view ...]]
Renders the mesh of that file from front, three-quarter, side and back (or the views named) into Logs/alien_<tag>.png.
With a box in metres (x0 x1 z0 z1 as seen from the front) it frames that part only."""
import bpy, math, pathlib, sys, traceback
from mathutils import Vector

folder = pathlib.Path(__file__).resolve().parent
root = folder.parents[1]
VIEWS = {'front': 0, 'quarter': 40, 'side': 90, 'back': 180, 'left': -90, 'top': None}


def shoot(path, views, box=None, size=700, pose=None):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 12
    scene.cycles.use_denoising = False
    scene.render.film_transparent = False
    world = scene.world or bpy.data.worlds.new('W'); scene.world = world
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (.16, .16, .17, 1)
    world.node_tree.nodes['Background'].inputs[1].default_value = 1.2
    meshes = [o for o in scene.objects if o.type == 'MESH']
    lo = Vector((min((o.matrix_world @ Vector(c)).x for o in meshes for c in o.bound_box), min((o.matrix_world @ Vector(c)).y for o in meshes for c in o.bound_box), min((o.matrix_world @ Vector(c)).z for o in meshes for c in o.bound_box)))
    hi = Vector((max((o.matrix_world @ Vector(c)).x for o in meshes for c in o.bound_box), max((o.matrix_world @ Vector(c)).y for o in meshes for c in o.bound_box), max((o.matrix_world @ Vector(c)).z for o in meshes for c in o.bound_box)))
    centre = (lo + hi) / 2; span = max(hi.z - lo.z, hi.x - lo.x) * 1.08
    if box: centre = Vector(((box[0] + box[1]) / 2, centre.y, (box[2] + box[3]) / 2)); span = max(box[1] - box[0], box[3] - box[2])
    cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); scene.collection.objects.link(cam)
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = span; cam.data.clip_end = 100
    scene.camera = cam
    sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); scene.collection.objects.link(sun)
    sun.data.energy = 3.2; sun.data.angle = .3
    tiles = []
    scene.render.resolution_x = scene.render.resolution_y = size
    for i, v in enumerate(views):
        a = VIEWS[v]
        if a is None:
            cam.location = centre + Vector((0, 0, 20)); cam.rotation_euler = (0, 0, 0)
            if box: cam.location = Vector(((box[0] + box[1]) / 2, (box[2] + box[3]) / 2, 20))
        else:
            r = math.radians(a)
            if box and a in (90, -90): c = Vector((centre.x if False else 0, (box[0] + box[1]) / 2 * (-1 if a == 90 else 1) * 0 , centre.z))
            c = centre.copy()
            if box and abs(a) == 90: c = Vector((0, (box[0] + box[1]) / 2, centre.z))
            cam.location = c + Vector((math.sin(r) * 20, -math.cos(r) * 20, 0))
            cam.rotation_euler = (math.radians(90), 0, r)
        sun.rotation_euler = (math.radians(55), 0, (math.radians(a) if a is not None else 0) + math.radians(25))
        scene.render.filepath = str(root / f'Logs/_alien_tile{i}.png')
        bpy.ops.render.render(write_still=True)
        tiles.append(bpy.data.images.load(scene.render.filepath))
    import numpy as np
    cols = 2 if len(tiles) == 4 else len(tiles)
    rows = (len(tiles) + cols - 1) // cols
    sheet = np.zeros((rows * size, cols * size, 4), dtype=np.float32)
    for i, t in enumerate(tiles):
        px = np.empty(size * size * 4, dtype=np.float32); t.pixels.foreach_get(px)
        r, c = divmod(i, cols)
        sheet[(rows - 1 - r) * size:(rows - r) * size, c * size:(c + 1) * size] = px.reshape(size, size, 4)
    out = bpy.data.images.new('sheet', cols * size, rows * size)
    out.pixels.foreach_set(sheet.ravel()); out.filepath_raw = str(path); out.file_format = 'PNG'; out.save()
    for i in range(len(tiles)): (root / f'Logs/_alien_tile{i}.png').unlink(missing_ok=True)
    bpy.data.objects.remove(cam); bpy.data.objects.remove(sun)


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--') + 1:]
    with open(args[0], 'w') as log:
        try:
            bpy.ops.wm.open_mainfile(filepath=str(folder / args[1]))
            box = [float(x) for x in args[3:7]] if len(args) >= 7 else None
            views = args[7:] or ['front', 'quarter', 'side', 'back']
            shoot(root / f'Logs/alien_{args[2]}.png', views, box)
            print('BLENDER OK', file=log)
        except Exception:
            traceback.print_exc(file=log)
            print('BLENDER FAILED', file=log)
