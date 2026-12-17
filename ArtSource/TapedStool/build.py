"""Rebuild from the original GLB in a fresh background Blender process only."""
import bpy, pathlib, math
if not bpy.app.background:
    raise RuntimeError("Use Blender --background --factory-startup --python build.py")
from mathutils import Vector, Matrix
p=pathlib.Path(__file__).resolve().parent
report=p/'report.txt'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(p/'Meshy.glb'))
objs=[o for o in bpy.context.scene.objects if o.type=='MESH']
assert len(objs)==1
obj=objs[0]
mesh=obj.data
mesh.transform(obj.matrix_world)
obj.parent=None
obj.matrix_world=Matrix.Identity(4)
def bounds():
    a=list(zip(*(v.co for v in mesh.vertices)))
    return Vector(map(min,a)),Vector(map(max,a))
lo,hi=bounds()
size=hi-lo
mesh.transform(Matrix.Diagonal(Vector((.4/size.x,.4/size.y,.79/size.z,1))) @ Matrix.Translation(Vector((-(hi.x+lo.x)/2,-(hi.y+lo.y)/2,-lo.z))))

mesh.update()
obj.name=mesh.name='TapedStool'
mat=obj.active_material
mat.name='TapedVinyl'
img=next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE')
scene=bpy.context.scene
bpy.context.view_layer.update()
mesh.calc_loop_triangles()
assert mesh.uv_layers.active and img.size[0]>=1024
out=p.parents[1]/'Assets/Art/CityProps/TapedStool'
out.mkdir(parents=True,exist_ok=True)
img.save(filepath=str(out/'TapedStool_BaseColor.png'))
bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
bpy.context.view_layer.objects.active=obj
bpy.ops.wm.save_as_mainfile(filepath=str(p/'TapedStool.blend'))
bpy.ops.export_scene.fbx(filepath=str(out/'TapedStool.fbx'), use_selection=True, object_types={'MESH'}, bake_anim=False, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',bake_space_transform=True,path_mode='STRIP')
scene.render.engine='CYCLES'
scene.cycles.samples=3
scene.render.resolution_x=1024
scene.render.resolution_y=410
scene.render.resolution_percentage=100
scene.world=bpy.data.worlds.new("Studio")
scene.world.use_nodes=True
bg=next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND')
bg.inputs[0].default_value=(.8,.8,.8,1)
bg.inputs[1].default_value=1.15
bpy.ops.object.light_add(type='AREA',location=(-1,-2,3))
light=bpy.context.object
light.data.energy=160
light.data.size=4
light.rotation_euler=(-light.location).to_track_quat('-Z','Y').to_euler()
cam=bpy.data.cameras.new("Camera")
cam.type='ORTHO'
cam.ortho_scale=2.32
scene.camera=bpy.data.objects.new("Camera",cam)
scene.collection.objects.link(scene.camera)
scene.camera.location=(0,-4,1.85)
scene.camera.rotation_euler=(Vector((0,0,.42))-scene.camera.location).to_track_quat('-Z','Y').to_euler()
for i in range(4):
    o=obj if i==0 else obj.copy()
    if i: scene.collection.objects.link(o)
    o.location.x=(i-1.5)*.55
    o.rotation_mode="XYZ"
    o.rotation_euler.z=math.radians(90*i)
scene.render.filepath=str(p/'Angles.png')
bpy.ops.render.render(write_still=True)
report.write_text(str((len(mesh.vertices),len(mesh.loop_triangles),bounds(),list(img.size))))
