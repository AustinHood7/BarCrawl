"""Contact sheet of ArtSource/Character.blend -> Logs/character.png (Workbench, material colours)."""
import bpy, os, math
import numpy as np
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "ArtSource", "Character.blend"))
sc = bpy.context.scene
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'
sc.display.shading.color_type = 'TEXTURE'
sc.display.shading.show_cavity = True
sc.display.shading.show_backface_culling = True
sc.render.resolution_x, sc.render.resolution_y = 360, 480
sc.render.film_transparent = False
sc.world = sc.world or bpy.data.worlds.new("W")
arm = bpy.data.objects["Armature"]
OUTFITS = [o.name for o in bpy.data.objects if o.type == 'MESH' and o.name != "Face"]

cam_data = bpy.data.cameras.new("Cam")
cam_data.type = 'ORTHO'
cam_data.ortho_scale = 2.3
cam = bpy.data.objects.new("Cam", cam_data)
sc.collection.objects.link(cam)
sc.camera = cam
# Ground plane for reference.
bpy.ops.mesh.primitive_plane_add(size=3, location=(0, 0, 0))

def shot(path, action, frame, view, wear):
    for n in OUTFITS:
        o = bpy.data.objects[n]
        o.hide_render = n not in wear
    arm.animation_data.action = bpy.data.actions[action]
    sc.frame_set(frame)
    yaw = math.radians(view)
    d = Vector((math.sin(yaw), -math.cos(yaw), 0.15)).normalized()
    cam.location = Vector((0, 0, 0.95)) + d * 6
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)

tmp = os.path.join(ROOT, "Logs", "char_tmp")
os.makedirs(tmp, exist_ok=True)
shots = [
    ("TPose", 0, 0, ["Body_Man", "Hair_Short", "Top_Tee_M", "Bottom_Jeans_M", "Shoes_Sneakers"]),
    ("TPose", 0, 0, ["Body_Woman", "Hair_Long", "Top_Tank_W", "Bottom_Skirt_W", "Shoes_Loafers"]),
    ("TPose", 0, 30, ["Body_Man", "Hair_Messy", "Top_Hoodie_M", "Bottom_Joggers_M", "Shoes_Boots", "Glasses_Square", "Acc_Headphones"]),
    ("TPose", 0, 30, ["Body_Woman", "Hair_Ponytail", "Top_Jacket_W", "Bottom_Jeans_W", "Shoes_Sneakers", "Glasses_Round", "Acc_Chain"]),
    ("Walk", 0, 150, ["Body_Man", "Hair_Buzz", "Hat_Beanie", "Top_LongSleeve_M", "Bottom_Shorts_M", "Shoes_Sneakers", "Acc_Backpack_M"]),
    ("Walk", 8, 0, ["Body_Woman", "Hair_Bob", "Hat_Bucket", "Top_Shirt_W", "Bottom_Skirt_W", "Shoes_Boots", "Acc_Scarf"]),
    ("Walk", 8, 90, ["Body_Man", "Hair_Short", "Hat_Cap", "Top_Shirt_M", "Bottom_Jeans_M", "Shoes_Loafers", "Acc_Tie_M", "Glasses_Shades"]),
    ("Walk", 15, 90, ["Body_Woman", "Hair_Bun", "Hat_Party", "Top_Hoodie_W", "Bottom_Shorts_W", "Shoes_Sneakers"]),
]
tiles = []
for i, (a, f, v, w) in enumerate(shots):
    p = os.path.join(tmp, f"s{i}.png")
    shot(p, a, f, v, w)
    img = bpy.data.images.load(p)
    px = np.array(img.pixels[:]).reshape(img.size[1], img.size[0], 4)
    tiles.append(px)
rows = [np.concatenate(tiles[r * 4:(r + 1) * 4], axis=1) for r in range(2)]
sheet = np.concatenate(rows[::-1], axis=0)   # pixel rows are bottom-up
h, w = sheet.shape[:2]
out = bpy.data.images.new("sheet", w, h)
out.pixels = sheet.ravel()
out.filepath_raw = os.path.join(ROOT, "Logs", "character.png")
out.file_format = 'PNG'
out.save()
