"""Run with Blender in background factory mode after saving Meshy rig GLBs beside this file."""
import pathlib
import json
import bpy

base = pathlib.Path(__file__).resolve().parent
out = base.parents[1] / "Assets/Characters/NightPeople"
if not bpy.app.background:
    raise RuntimeError("Use a fresh background process")
out.mkdir(exist_ok=True)

measurements = {}
for name in ("Denim", "Bomber", "Barkeep"):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.import_scene.gltf(filepath=str(base / (name + ".glb")))
    for obj in list(bpy.context.scene.objects):
        obj.animation_data_clear()
        if obj.name.startswith("Icosphere") and not obj.vertex_groups:
            bpy.data.objects.remove(obj, do_unlink=True)
    arm, = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    mesh, = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    arm.data.pose_position = "REST"
    bpy.context.view_layer.update()
    z = [(mesh.matrix_world @ v.co).z for v in mesh.data.vertices]
    measurements[name] = dict(sole_m=min(z), height_m=max(z)-min(z),
                              triangles=len(mesh.data.polygons), bones=len(arm.data.bones))
    arm.data.pose_position = "POSE"
    bpy.context.view_layer.update()
    mat = mesh.active_material
    mat.name = name + "_Painted"
    img = next(n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image.colorspace_settings.name == "sRGB")
    img.save(filepath=str(out / (name + "_BaseColor.png")))
    bpy.ops.wm.save_as_mainfile(filepath=str(base / (name + ".blend")))
    bpy.ops.export_scene.fbx(filepath=str(out / (name + ".fbx")),
        object_types={"ARMATURE","MESH","EMPTY"}, add_leaf_bones=False, bake_anim=False,
        apply_scale_options="FBX_SCALE_UNITS", path_mode="STRIP")

(base / "measure.json").write_text(json.dumps(measurements, indent=2) + "\n")
