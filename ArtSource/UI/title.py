"""The title picture: the crew falling out of the Dive at night. Two layers, so the game can sway them against each other:
  TitleStreet.png  the street and the bar (with the crew's shadows)    TitleCrew.png  the crew, cut out
python3 ArtSource/UI/title.py [scale 0..1] [samples]"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from crew import *
k = float(sys.argv[1]) if len(sys.argv) > 1 else 1; n = int(sys.argv[2]) if len(sys.argv) > 2 else 128
out = pathlib.Path(sys.argv[3]) if len(sys.argv) > 3 else OUT
s = reset(int(2048 * k), int(1152 * k), n, world='#141030', strength=.55)
T = CITY / 'Textures'
brick = textured('Brick', T / 'Tex_PaintBrick.png', '#9a4a3c', .42, .8, normal=True, gain=1.5); walk = textured('Walk', T / 'Tex_PaintConcrete.png', '#6d6478', .5, .42, normal=True, gain=1.35, bump=.35)
road = textured('Road', T / 'Tex_PaintConcrete.png', '#3a3650', .35, .25, normal=True, gain=1.2, bump=.3)
W = 2.35   # the wall
box('Walk', (30, 8, .3), (0, W - 4 + .6, -.15), walk); box('Road', (30, 8, .3), (0, -7.4, -.30), road); box('Curb', (30, .22, .30), (0, -3.45, -.13), painted('Curb', '#8d8494', False), .03)
for x in range(-7, 8): box('Joint', (.025, 6, .01), (x * 1.5 + .3, -.4, .002), plain('Joint', '#2a2433'))
# The front: brick, a big window with neon left, the door right behind the crew.
DX = 2.35
box('WallA', (9, .4, 9), (DX - .60 - 2.62 - 4.5, W + .2, 4.5), brick); box('WallB', (9, .4, 9), (DX + .60 + 4.5, W + .2, 4.5), brick)
box('WallC', (3.9, .39, 6), (DX - 1.3, W + .205, 5.85), brick); box('Pier', (.5, .38, 3), (DX - .84, W + .23, 1.5), brick)
tr = {'Trim': '#22645a', 'Glass': '#2a2030'}
prop('Facade/Shop_Door', (DX, W + .02, 0), 0, tints={**tr, '_glow': 1.3})
for i in range(2): prop('Facade/Shop_Bay', (DX - 1.55 - i * 1.05 - .02, W, 0), tints=tr)
for i in range(4): prop('Facade/Shop_Fascia', (DX + .12 - i * 1.0, W - .02, .0), tints=tr)
bpy.ops.object.text_add(location=(DX - 1.38, W - .36, 2.96), rotation=(math.pi / 2, 0, 0)); tx = bpy.context.object; tx.data.body = 'THE DIVE'; tx.data.align_x = 'CENTER'; tx.data.size = .46
tx.data.font = bpy.data.fonts.load(str(OUT / 'Fonts/LondrinaSolid-Black.ttf')); tx.data.extrude = .015; tx.data.space_character = 1.25; tx.data.materials.append(plain('Sign', '#ffe2a8', .5, glow=.9))
# Inside: warm, with bottles and pendant lamps.
room = textured('Room', T / 'Tex_PaintBrick.png', '#8c3a2a', .4, .8, gain=1.4)
box('Back', (6, .1, 4), (DX - 1.2, W + 3.2, 2), room); box('Floor', (6, 3.2, .1), (DX - 1.2, W + 1.8, -.04), painted('Boards', '#6a3b22', False))
box('Shelf', (3, .25, .05), (DX - 2.1, W + 3.0, 1.35), painted('Shelf', '#5e3721', False)); box('Shelf2', (3, .25, .05), (DX - 2.1, W + 3.0, 1.95), painted('Shelf2', '#5e3721', False))
for i, z in ((0, 1.38), (1, 1.38), (0, 1.98), (1, 1.98)): prop('Interior/Int_PBottles' + 'ABCA'[i + int(z)], (DX - 2.75 + i * 1.4, W + 2.98, z))
box('Counter', (3.2, .5, 1.05), (DX - 2.1, W + 2.1, .52), painted('Counter', '#22645a', False)); box('Top', (3.4, .62, .07), (DX - 2.1, W + 2.1, 1.08), painted('Top', '#7d4c2a', False, .3))
light('AREA', (DX - 1.6, W + 1.4, 2.7), '#ffae5a', 330, 1.6, target=(DX - 1.6, W + 1.9, 0))
prop('Interior/Int_PNeonMug', (DX - 2.05, W + .12, 1.65), scale=1.35, tints={'_glow': 9})
light('POINT', (DX - 2.05, W - .25, 1.75), '#ffb347', 9, .2)
# Street things.
prop('Facade/Lamp_Goose', (-1.9, W, 3.05), scale=1.3); light('SPOT', (-1.9, W - .66, 3.2), '#ffbf78', 330, .1, target=(-1.9, W - .1, 0), spot=125, blend=.9)
prop('Painted/ChalkboardSign', (DX + 1.15, W - .95, 0), -24, 1.1); prop('Painted/TrashBags', (-2.05, W - .75, 0), 30, 1.1); prop('Painted/Bin', (-1.1, W - .62, 0), 10)
prop('Painted/Hydrant', (-2.1, -.7, 0), 25, 1.05); prop('Interior/Int_PKegs', (DX + 1.9, W - .55, 0), 10)
# Light: the doorway throws gold from behind, neon green from the left, a street lamp from the front right.
light('AREA', (DX, W - .1, 1.7), '#ffb060', 230, 1.2, target=(DX - .3, -2, .4))
light('AREA', (-4.6, -1.8, 2.7), '#3fe39a', 120, 1.2, target=(0, 0, .8)); light('AREA', (5.6, -.6, 2.8), '#c04cff', 170, 1.4, target=(1.4, 0, 1))
light('SPOT', (2.4, -5.8, 5.6), '#ffe0b8', 1700, .5, target=(1.1, -.3, .7), spot=50, blend=.9)
light('AREA', (-.4, -7.5, 1.6), '#9a8cff', 95, 3, target=(.3, 0, 1))
people = set(bpy.data.objects); crew(1.45, -.35); people = [o for o in bpy.data.objects if o not in people and o.type == 'MESH']
camera((-.15, -6.0, .72), (.12, 0, 1.38), 33, roll=2.5)
for o in people: o.visible_camera = False
if 'crew' not in sys.argv: render(out / 'TitleStreet.png')
for o in people: o.visible_camera = True
for o in bpy.data.objects:
    if o.type == 'MESH' and o not in people: o.is_holdout = True
s.render.film_transparent = True; s.render.image_settings.color_mode = 'RGBA'
render(out / 'TitleCrew.png')
