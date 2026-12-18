"""Run in Blender --background --factory-startup --python build.py after downloading Rig.glb."""
import bpy, pathlib, runpy
if not bpy.app.background:
    raise RuntimeError('Run in a fresh background process')
p=pathlib.Path(__file__).resolve().parent
out=p.parents[1]/'Assets/Characters/Frat21'
out.mkdir(exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(p/'Rig.glb'))
arm=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
for obj in list(bpy.context.scene.objects):
    if obj.name.startswith("Icosphere") and not obj.vertex_groups:
        bpy.data.objects.remove(obj,do_unlink=True)
bpy.context.preferences.filepaths.save_version=0
meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
for o in bpy.context.scene.objects:
    o.animation_data_clear()
arm.data.pose_position='REST'
bpy.context.view_layer.update()
runpy.run_path(str(p/'hands.py'))['fit_hands'](arm, meshes[0])
mat=meshes[0].active_material
img=next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE' and n.image.colorspace_settings.name=='sRGB')
img.save(filepath=str(out/'Frat21_BaseColor.png'))
mat.name='Frat21_Painted'
stats=[(o.name,len(o.data.polygons),list(o.dimensions),len(o.vertex_groups)) for o in meshes]
arm.data.pose_position='POSE'
bpy.ops.wm.save_as_mainfile(filepath=str(p/'Frat21.blend'))
bpy.ops.export_scene.fbx(filepath=str(out/'Frat21.fbx'),object_types={'ARMATURE','MESH','EMPTY'},add_leaf_bones=False,bake_anim=False,apply_scale_options='FBX_SCALE_UNITS',path_mode='STRIP')
(p/'report.txt').write_text(str(stats)+'\n'+str(list(arm.data.bones.keys())))

