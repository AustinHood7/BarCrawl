"""The three friends on the title: two holding each other up, one who takes the name of the game literally."""
from studio import *

def pint(pos, tilt=(0, 0), scale=1.0):
    """A pint of beer: chunky glass, amber, foam."""
    e = bpy.data.objects.new('Pint', None); bpy.context.collection.objects.link(e)
    beer = plain('Beer', '#e8961e', .35, glow=.55); foam = plain('Foam', '#fff0d0', .8, glow=.12)
    g, t, b = _g(); 
    def cyl(r1, r2, h, z, m):
        bpy.ops.mesh.primitive_cone_add(vertices=20, radius1=r1, radius2=r2, depth=h, location=(0, 0, z + h / 2)); o = bpy.context.object
        o.data.materials.append(m); o.parent = e; bpy.ops.object.shade_smooth_by_angle(angle=.7); return o
    cyl(.040, .054, .155, .012, beer); cyl(.045, .059, .19, 0, g)
    for x, y, z, r in ((0, 0, .175, .05), (.03, .01, .19, .028), (-.028, -.012, .187, .03), (.0, -.035, .183, .026), (.02, .035, .185, .025)):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=10, radius=r, location=(x, y, z)); o = bpy.context.object; o.scale.z = .75; o.data.materials.append(foam); o.parent = e; bpy.ops.object.shade_smooth()
    e.location = pos; e.rotation_euler = (math.radians(tilt[0]), math.radians(tilt[1]), 0); e.scale = (scale,) * 3; return e

def _g():
    m = bpy.data.materials.new('PintGlass'); m.use_nodes = True; t = m.node_tree; o = next(n for n in t.nodes if n.type == 'OUTPUT_MATERIAL')
    tr = t.nodes.new('ShaderNodeBsdfTransparent'); gl = t.nodes.new('ShaderNodeBsdfGlossy'); gl.inputs['Roughness'].default_value = .12; mx = t.nodes.new('ShaderNodeMixShader'); mx.inputs[0].default_value = .16
    t.links.new(tr.outputs[0], mx.inputs[1]); t.links.new(gl.outputs[0], mx.inputs[2]); t.links.new(mx.outputs[0], o.inputs[0]); return m, t, gl

def crew(x=0, y=0):
    """Jock and Varsity stumble towards us, Curls leads on all fours."""
    j = Person('Jock'); j.place((x, y, 0), yaw=8, roll=-7)
    v = Person('Varsity'); v.place((x + 1.0, y + .1, -.07), yaw=-14, roll=-13)
    # Jock: chest out, chin up, one leg kicked out, pint in the air.
    j.turn('Spine', (1, 0, 0), -6); j.turn('Head', (1, 0, 0), 2); j.turn('Head', (0, 1, 0), 12)
    j.reach('Left', 'leg', (x + .12, y + .05, .17), (x + .5, y - 3, .6)); j.reach('Right', 'leg', (x - .46, y - .50, .33), (x - .5, y - 3, 1.4))
    j.turn('LeftFoot', (0, 1, 0), 7); j.turn('RightFoot', (1, 0, 0), -30)
    j.reach('Right', 'arm', (x - .78, y - .34, 1.72), (x - 1.6, y - .3, .6)); j.turn('RightHand', (0, 1, 0), -12)
    j.reach('Left', 'arm', (x + 1.0, y - .02, 1.42), (x + .6, y + .5, 2.2))
    # Varsity: sagging into him, head lolling, free arm out for balance.
    v.turn('Spine', (1, 0, 0), 8); v.turn('Spine1', (0, 1, 0), -8); v.turn('Head', (0, 1, 0), -10); v.turn('Head', (1, 0, 0), 4)
    v.reach('Right', 'leg', (x + .84, y - .30, .15), (x + .6, y - 3, .7)); v.reach('Left', 'leg', (x + 1.36, y + .20, .15), (x + 2.0, y - 3, .7))
    v.turn('RightFoot', (0, 1, 0), 10); v.turn('LeftFoot', (0, 1, 0), 24); v.turn('RightFoot', (1, 0, 0), 14)
    v.reach('Right', 'arm', (x + .34, y - .52, 1.02), (x + .2, y - .2, .2)); v.aim('RightHand', (x + .1, y - .40, 1.10))
    v.reach('Left', 'arm', (x + 1.98, y - .40, 1.02), (x + 1.9, y + .4, .9)); v.turn('LeftHand', (0, 1, 0), -30)
    c = Person('Curls'); cx, cy = x - 1.42, y - 1.0
    c.place((0, 0, 0), yaw=-20, pitch=76); h = c.rig.matrix_world @ c.bone('Hips').head; c.place(Vector((cx, cy, .43)) - h, yaw=-20, pitch=76)
    # On all fours: knees and one palm down, the other hand reaching for the next bar.
    c.reach('Left', 'leg', (cx + .30, cy + .62, .10), (cx + .16, cy - .30, -.6)); c.reach('Right', 'leg', (cx + .02, cy + .52, .10), (cx - .16, cy - .34, -.6))
    c.reach('Right', 'arm', (cx - .34, cy - .56, .07), (cx - 1.2, cy, .6)); c.aim('RightHand', (cx - .42, cy - .95, .03))
    c.reach('Left', 'arm', (cx + .36, cy - .80, .10), (cx + 1.2, cy - .3, .9)); c.aim('LeftHand', (cx + .42, cy - 1.3, .06))
    c.turn('Neck', (1, 0, 0), -30); c.turn('Head', (1, 0, 0), -44); c.turn('Head', (0, 1, 0), 10)
    h = j.rig.matrix_world @ ((j.bone('RightHand').head + j.bone('RightHand').tail) / 2)
    pint(h + Vector((-.03, -.085, -.07)), (6, -8), 1.25)
    return j, v, c
