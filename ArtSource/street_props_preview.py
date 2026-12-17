"""Renders Logs/street_props.png: every prop in ArtSource/StreetProps.blend on a grid (Workbench)."""
import bpy, os, math, mathutils
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "ArtSource", "StreetProps.blend"))
objs = [o for o in bpy.data.objects if o.type == 'MESH']
cols = 7
for i, o in enumerate(objs):
    o.location = ((i % cols) * 4.0, (i // cols) * 5.0, 0)
    o.rotation_euler = (0, 0, math.radians(-25))
rows = (len(objs) + cols - 1) // cols
cx, cy = (cols - 1) * 2.0, (rows - 1) * 2.5
cam_data = bpy.data.cameras.new("Cam"); cam_data.type = 'ORTHO'; cam_data.ortho_scale = 31
cam = bpy.data.objects.new("Cam", cam_data); bpy.context.scene.collection.objects.link(cam)
cam.location = (cx, cy - 26, 20); cam.rotation_euler = (math.radians(58), 0, 0)
bpy.context.scene.camera = cam
s = bpy.context.scene
s.render.engine = 'BLENDER_WORKBENCH'
s.display.shading.color_type = 'MATERIAL'
s.display.shading.light = 'STUDIO'
s.display.shading.show_cavity = True
s.display.shading.show_shadows = True
s.render.resolution_x, s.render.resolution_y = 1600, 1000
s.render.filepath = os.path.join(ROOT, "Logs", "street_props.png")
bpy.ops.render.render(write_still=True)
