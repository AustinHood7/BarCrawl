"""Run in Blender background (sh ArtSource/Alien/run.sh mesh.py). Turns the raw Meshy sculpt (Logs/meshy_raw/Alien.glb,
1.1 M triangles, 2 m) into the game mesh: 3.5 m tall, about 45,000 triangles, new UVs, and colour, normal and roughness
maps baked from the sculpt. Writes AlienMesh.blend and Alien_Color / _Normal / _Rough.png next to this file.
build.py takes it from there."""
import bpy, bmesh, math, pathlib, sys, traceback

folder = pathlib.Path(__file__).resolve().parent
root = folder.parents[1]
HEIGHT = 3.5
TRIANGLES = 45000
SIZE = 2048


def image(name, colour):
    img = bpy.data.images.new(name, SIZE, SIZE, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
    return img


def main(log):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(root / 'Logs/meshy_raw/Alien.glb'))
    raw, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    raw.name = 'AlienRaw'
    scale = HEIGHT / raw.dimensions.z
    raw.data.transform(raw.matrix_world); raw.matrix_world.identity()
    for v in raw.data.vertices: v.co *= scale
    low = min(v.co.z for v in raw.data.vertices)
    for v in raw.data.vertices: v.co.z -= low

    # The game mesh: weld the UV seams the GLB was split along, then collapse.
    bpy.ops.object.select_all(action='DESELECT'); raw.select_set(True); bpy.context.view_layer.objects.active = raw
    bpy.ops.object.duplicate()
    game = bpy.context.view_layer.objects.active
    game.name = 'AlienMesh'; game.data.name = 'AlienMesh'
    bm = bmesh.new(); bm.from_mesh(game.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bm.to_mesh(game.data); bm.free()
    if 'custom_normal' in game.data.attributes: game.data.attributes.remove(game.data.attributes['custom_normal'])
    mod = game.modifiers.new('Collapse', 'DECIMATE')
    mod.ratio = TRIANGLES / len(game.data.polygons)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bm = bmesh.new(); bm.from_mesh(game.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context='VERTS')
    bm.to_mesh(game.data); bm.free()
    for p in game.data.polygons: p.use_smooth = True
    while game.data.uv_layers: game.data.uv_layers.remove(game.data.uv_layers[0])
    game.data.uv_layers.new(name='UVMap')
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.002, area_weight=0, correct_aspect=True)
    try: bpy.ops.uv.pack_islands(shape_method='CONCAVE', margin=.0025, rotate=True)
    except TypeError: bpy.ops.uv.pack_islands(margin=.0025)
    bpy.ops.object.mode_set(mode='OBJECT')
    print('game mesh', len(game.data.polygons), 'triangles', len(game.data.vertices), 'vertices', 'height', round(game.dimensions.z, 3), file=log); log.flush()

    mat = bpy.data.materials.new('Alien'); mat.use_nodes = True
    nodes = mat.node_tree.nodes
    shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    game.data.materials.clear(); game.data.materials.append(mat)
    maps = {'Color': image('Alien_Color', True), 'Normal': image('Alien_Normal', False), 'Rough': image('Alien_Rough', False)}
    tex = {}
    for k, img in maps.items():
        tex[k] = nodes.new('ShaderNodeTexImage'); tex[k].image = img

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 2
    bake = scene.render.bake
    bake.use_selected_to_active = True
    bake.cage_extrusion = .012 * scale
    bake.max_ray_distance = .04 * scale
    bake.margin = 10
    bpy.ops.object.select_all(action='DESELECT'); raw.select_set(True); game.select_set(True); bpy.context.view_layer.objects.active = game
    for k, kind in (('Color', 'DIFFUSE'), ('Normal', 'NORMAL'), ('Rough', 'ROUGHNESS')):
        nodes.active = tex[k]
        if kind == 'DIFFUSE': bpy.ops.object.bake(type=kind, pass_filter={'COLOR'})
        else: bpy.ops.object.bake(type=kind)
        maps[k].filepath_raw = str(folder / f'Alien_{k}.png'); maps[k].file_format = 'PNG'; maps[k].save()
        print('baked', k, file=log); log.flush()

    links = mat.node_tree.links
    links.new(tex['Color'].outputs['Color'], shader.inputs['Base Color'])
    links.new(tex['Rough'].outputs['Color'], shader.inputs['Roughness'])
    bump = nodes.new('ShaderNodeNormalMap')
    links.new(tex['Normal'].outputs['Color'], bump.inputs['Color'])
    links.new(bump.outputs['Normal'], shader.inputs['Normal'])
    bpy.data.objects.remove(raw, do_unlink=True)
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(folder / 'AlienMesh.blend'), compress=True, relative_remap=True)


if __name__ == '__main__':
    with open(sys.argv[sys.argv.index('--') + 1], 'w') as log:
        try:
            assert bpy.app.background
            main(log)
            print('BLENDER OK', file=log)
        except Exception:
            traceback.print_exc(file=log)
            print('BLENDER FAILED', file=log)
