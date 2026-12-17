"""Run in Blender background mode. Builds both seats from the taped stool's pedestal."""
import bpy, bmesh, pathlib, math
from mathutils import Vector
if not bpy.app.background:
    raise RuntimeError("Run in a fresh background Blender")
p=pathlib.Path(__file__).resolve().parent
report=p/'report.txt'
bpy.ops.wm.open_mainfile(filepath=str(p.parent/'TapedStool/TapedStool.blend'))
src=bpy.data.objects['TapedStool']
import numpy as np
from math import sin, cos, pi, exp
out=p.parents[1]/'Assets/Art/CityProps/StoolVariants'
out.mkdir(exist_ok=True)
scene=bpy.context.scene
bpy.context.preferences.filepaths.save_version=0

# Keep the original rusty pedestal, including the Meshy UVs.
bm=bmesh.new()
bm.from_mesh(src.data)
cut=bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
    plane_co=(0,0,.51),plane_no=(0,0,1),clear_outer=True,dist=.00001)
rim=[e for e in cut['geom_cut'] if isinstance(e,bmesh.types.BMEdge) and e.is_valid]
bmesh.ops.holes_fill(bm,edges=rim,sides=0)
for v in bm.verts:
    if v.co.z>.50: v.co.z=.632
base=bpy.data.meshes.new('Pedestal')
bm.to_mesh(base)
bm.free()
base.materials.append(src.active_material)

# Cylindrical vinyl atlas. Each half covers the underside, piping, lip and crown.
W=1024
y,x=np.mgrid[0:W,0:W]/W
u=x*2*pi
v=(y*2%1-.025)/.95
worn=y>=.5
noise=lambda a,b: np.sin(a*u+b*v+1.1*np.sin(7*u+20*v))
brush=noise(11,14)*.45+noise(23,-47)*.3+noise(43,79)*.18+noise(93,139)*.12
tone=np.round(brush*5)/5
h=np.interp(v,[0,.16,.19,.205,.22,.24,.36,.46,.50,.59,.68,.84,1],
                [.38,.55,.44,.96,.48,.67,.87,.94,1.16,1.02,1,.98,.96])
rgb=np.array([.64,.132,.085])*(h+.13*tone)[:,:,None]
rgb[worn]=rgb[worn]*[.94,1.09,1.09]+[.025,.015,.008]
def layer(mask,col,weight):
    rgb[mask]=rgb[mask]*(1-weight)+np.array(col)*weight
# Broken dry-brushed highlights on the rolled edge.
edge=np.abs(v-.505+.008*noise(7,17)+.004*noise(62,18))
layer((edge<.013)&(brush>.12),[.99,.47,.22],.35)
patina=brush+.4*noise(4,-34)+.16*noise(175,280)
layer(worn & (edge<.051) & (patina>edge*14-.07),[.9,.42,.22],.63)
layer(worn & (edge<.038) & (patina>edge*16+.34),[1,.68,.36],.85)
layer(worn & (v>.24)&(v<.655)&(patina>1.03),[.92,.45,.22],.63)
for cx,cy,dx,dy in [(.46,.51,.018,-.137),(.468,.445,-.01,-.03),(.523,.57,.014,-.109),(.55,.41,.024,.043),(.21,.56,-.016,-.11),(.78,.55,.012,-.096)]:
    t=(v-cy)/dy
    d=x-cx-dx*t-.0018*np.sin(12*t)-.0009*np.sin(31*t)
    region=worn&(t>=0)&(t<=1)
    layer(region & (abs(d+.002)<.002),[.95,.48,.24],.85)
    layer(region & (abs(d)<.0022*(1-.6*t)),[.16,.037,.024],.96)
img=bpy.data.images.new('Oxblood_BaseColor',width=W,height=W,alpha=False)
rgba=np.ones((W,W,4),np.float32)
rgba[:,:,:3]=np.clip(rgb,0,1)
img.pixels.foreach_set(rgba.ravel())
img.update()
img.save(filepath=str(out/'Oxblood_BaseColor.png'))
img=bpy.data.images.load(str(out/'Oxblood_BaseColor.png'),check_existing=False)
img.pack()
mat=bpy.data.materials.new('Oxblood')
mat.use_nodes=True
nodes=mat.node_tree.nodes
bs=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
tex=nodes.new('ShaderNodeTexImage')
tex.image=img
mat.node_tree.links.new(tex.outputs['Color'],bs.inputs['Base Color'])
bs.inputs['Roughness'].default_value=.64
profile=[(.001,.609,0),(.13,.61,.10),(.178,.614,.155),(.189,.62,.19),(.195,.625,.205),
 (.191,.63,.22),(.195,.641,.26),(.20,.697,.36),(.199,.733,.429),(.192,.753,.48),
 (.178,.769,.515),(.151,.781,.58),(.104,.787,.7),(.055,.789,.86),(.001,.79,1)]
stats=[]
variants=[]
for worn,name in enumerate(['IntactStool','WornStool']):
    verts,faces,uvs=[],[],[]
    N=40
    for j,(r,z,t) in enumerate(profile):
        for i in range(N):
            a=2*pi*(i/N-.5)
            dent=exp(-((a+.31)/.21)**2)
            f=sin(5*a)*.002+cos(9*a)*.001
            rad=r*(1+f*3+worn*(.014*sin(a*4)-.041*dent))
            height=z+(r/.20)*(f+worn*(.003*sin(a*3)-.01*dent)*sin(t*pi))
            if worn and t>.58: height-=.013*((t-.58)/.42)**1.4
            verts.append((rad*sin(a),-rad*cos(a),height))
            if j:
                k=(j-1)*N
                b=k+(i+1)%N
                faces.append((k+i,b,b+N,k+i+N))
                v0=(worn+.025+.95*profile[j-1][2])/2
                v1=(worn+.025+.95*t)/2
                uvs.extend([(i/N,v0),((i+1)/N,v0),((i+1)/N,v1),(i/N,v1)])
    for ring,v0 in [(reversed(range(N)),.025),(range(len(verts)-N,len(verts)),.975)]:
        faces.append(tuple(ring))
        uvs.extend([(.1,(worn+v0)/2)]*N)
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    uv=mesh.uv_layers.new(name='UVMap')
    for loop,coord in zip(uv.data,uvs): loop.uv=coord
    mesh.materials.append(mat)
    for poly in mesh.polygons: poly.use_smooth=True
    seat=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(seat)
    stem=bpy.data.objects.new('Pedestal',base.copy())
    scene.collection.objects.link(stem)
    stem.data.uv_layers.active.name='UVMap'
    bpy.ops.object.select_all(action='DESELECT')
    seat.select_set(True)
    stem.select_set(True)
    bpy.context.view_layer.objects.active=seat
    bpy.ops.object.join()
    bpy.context.view_layer.update()
    mesh.calc_loop_triangles()
    stats.append((name,len(mesh.loop_triangles),list(seat.dimensions),[m.name for m in mesh.materials]))
    bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')),use_selection=True,object_types={'MESH'},
        bake_anim=False,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',
        axis_up='Y',bake_space_transform=True,path_mode='STRIP')
    variants.append(seat)
src.location.x=.56
variants[0].location.x=-.56
bpy.ops.wm.save_as_mainfile(filepath=str(p/'StoolVariants.blend'))
scene.render.engine='CYCLES'
scene.cycles.samples=6
scene.render.resolution_x=1024
scene.render.resolution_y=560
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
cam.ortho_scale=1.78
scene.camera=bpy.data.objects.new("Camera",cam)
scene.collection.objects.link(scene.camera)
scene.camera.location=(0,-4,1.85)
scene.camera.rotation_euler=(Vector((0,0,.42))-scene.camera.location).to_track_quat('-Z','Y').to_euler()
scene.render.filepath=str(p/'Lineup.png')
bpy.ops.render.render(write_still=True)
report.write_text(str(stats))
