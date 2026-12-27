"""Export hand-edited wardrobe sources without running the procedural build again.

blender -b --factory-startup --python-exit-code 1 --python ArtSource/Wardrobe/export_fits.py
"""
import bpy, sys
from pathlib import Path

folder = Path(__file__).resolve().parent
root = folder.parents[1]
targets = ("Frat21", "Denim", "Bomber", "Regular")
required = {"Skin", "Original", "HatHair", "Lids"}
required.update(("Crop","Quiff","Knot","Hawk","Curls","Ponytail"))
required.update("Hat"+s for s in ("Beanie","Bucket","Cap","Backwards","Cowboy","Cone"))
required.update("Frame"+s for s in ("Wire","Shades","Thick","Aviator"))
required.update(s+str(i) for s in ("Top","Bottom","Shoes","Scarf","Chain") for i in range(len(targets)))

def verify(base):
    path = folder / (base+"Fits.blend")
    bpy.ops.wm.open_mainfile(filepath=str(path))
    assert Path(bpy.data.filepath).resolve() == path.resolve()
    rig, = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    assert len(rig.data.bones) == 66
    parts = {o.name:o for o in bpy.context.scene.objects if o.type == "MESH"}
    expected=required | {'Borrowed'+str(i) for i in (1,2) if targets[i]!=base}
    assert expected == set(parts), expected.symmetric_difference(parts)
    for image in bpy.data.images:
        if image.source=='FILE' and image.filepath and not image.packed_file:
            assert image.filepath.startswith("//") and Path(bpy.path.abspath(image.filepath)).is_file(),image.filepath
    for name, obj in parts.items():
        assert obj.find_armature() == rig and obj.data.uv_layers.active, name
        assert all(v.groups for v in obj.data.vertices), name
        keys = obj.data.shape_keys
        labels = list(keys.key_blocks.keys()) if keys else []
        if name in ("Skin","Original"):
            assert labels == ["Basis","Square","Hollow","Crooked"], (name,labels)
        elif name == "Lids":
            assert labels == ["Basis","Square","Hollow","Crooked","Open"], (name,labels)
        elif name.startswith(("Top","Bottom","Scarf","Chain")):
            assert labels == ["Basis","Heavy","Lean","Bouncer"], (name,labels)
        assert not keys or all(k.value==0 for k in keys.key_blocks[1:]), (name,[(k.name,k.value) for k in keys.key_blocks])
        obj.hide_set(False)
        obj.hide_render = False
    bpy.context.view_layer.update()

if not bpy.app.background:
    raise RuntimeError("Use a separate background process")
with (root/"Logs/verify-fits.txt").open("w") as report:
    import traceback
    try:
        for name in targets:
            verify(name)
            print(name, "validated", file=report)
        if "--verify-only" not in sys.argv:
            for name in targets:
                verify(name)
                path = root/"Assets/Resources/Fitted"/(name+".fbx")
                bpy.ops.export_scene.fbx(filepath=str(path),object_types={"ARMATURE","MESH","EMPTY"},
                    add_leaf_bones=False,bake_anim=False,use_mesh_modifiers=False,
                    apply_scale_options="FBX_SCALE_UNITS",path_mode="STRIP")
                print(name,"exported",file=report)
    except Exception:
        traceback.print_exc(file=report)
        raise
