"""Blender background build. Dimensions in metres, front -Y, slot colours resolved by CityGenerator."""
from pathlib import Path
from math import sin,cos,pi
import random
import bpy,bmesh
from mathutils import Vector

assert bpy.app.background
D=Path(__file__).resolve().parent
out=D.parents[1]/"Assets/Resources/CityProps/Interior"
assert out.is_dir() and not bpy.data.filepath
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
rng=random.Random(713)
colors=dict(Walnut=(.28,.095,.032), Edge=(.65,.29,.09), Teal=(.03,.14,.12),
    Black=(.03,.022,.018), Brass=(.62,.34,.11), Copper=(.28,.13,.045),
    Amber=(1,.54,.14), Enamel=(.06,.34,.19), Paper=(.85,.71,.46),
    Claret=(.33,.04,.023),Glass=(.04,.18,.08))
materials={}
for k,c in colors.items():
    m=bpy.data.materials.new(k)
    m.diffuse_color=(*c,1)
    materials[k]=m
audit=[]
slots=[]
bm=bmesh.new()
def v(x,y,z): return Vector((-x,-z,y))
def paint(faces,key):
    if key not in slots: slots.append(key)
    for f in faces: f.material_index=slots.index(key)
def box(k,x,y,z,w,h,d,bevel=0,angle=0):
    verts=bmesh.ops.create_cube(bm,size=1)['verts']
    for a in verts:
        u,t,b=a.co.x*w,a.co.z*h,a.co.y*d
        a.co=v(x+u*cos(angle)-t*sin(angle),y+u*sin(angle)+t*cos(angle),z+b)
    edges=set(e for a in verts for e in a.link_edges)
    paint(set(f for e in edges for f in e.link_faces),k)
    if bevel:
        bmesh.ops.bevel(bm,geom=list(edges)+verts,offset=bevel,segments=1,affect='EDGES',clamp_overlap=True)
def rod(k,a,b,r,n=10,r2=None):
    a,b=v(*a),v(*b)
    axis=b-a
    rot=axis.to_track_quat('Z','Y')
    verts=bmesh.ops.create_cone(bm,cap_ends=True,segments=n,radius1=r,radius2=r if r2 is None else r2,depth=axis.length)['verts']
    for p in verts: p.co=rot@p.co+(a+b)*.5
    paint(set(f for a in verts for f in a.link_faces),k)
def post(k,x,y,z,r,h,n=12,r2=None):
    rod(k,(x,y,z),(x,y+h,z),r,n,r2)
def band(k,x,y,z,r,t,n=20):
    prev=None
    for i in range(n+1):
        a=2*pi*i/n
        pt=(x+r*cos(a),y,z+r*sin(a))
        if prev: rod(k,prev,pt,t,6)
        prev=pt
def finish(name):
    global bm
    name='Int_Dive'+name
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    mesh=bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    bm=bmesh.new()
    for key in slots: mesh.materials.append(materials[key])
    slots.clear()
    uv=mesh.uv_layers.new(name='UVMap')
    for poly in mesh.polygons:
        axis=max(range(3),key=lambda i:abs(poly.normal[i]))
        for loop in poly.loop_indices:
            x,y,z=mesh.vertices[mesh.loops[loop].vertex_index].co
            uv.data[loop].uv=((y if axis==2 else z)*.73,(y if axis==0 else x)*.21)
    obj=bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active=obj
    mesh.calc_loop_triangles()
    assert not mesh.validate() and len(mesh.loop_triangles)>0
    audit.append(f"{name}: {len(mesh.loop_triangles)} triangles, {[m.name for m in mesh.materials]}")
    bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')),use_selection=True,object_types={'MESH'},
        axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',bake_space_transform=True,
        bake_anim=False,path_mode='STRIP',mesh_smooth_type='FACE')
    obj.location.y=len(bpy.context.scene.objects)*1.9

# The bar. Routed panels with a recessed centre, stepped nosing and a raised brass foot rail.
box('Black',0,.51,0,5.46,1.02,.73,.025)
for i in range(-3,4):
    x=i*.765
    box('Teal',x,.52,.372,.737,.84,.035,.012)
    box('Black',x,.52,.393,.60,.69,.014)
    box('Teal',x,.52,.403,.554,.64,.026,.012)
    for j in range(6):
        box('Teal',x+(j-2.5)*.089,.52,.416,.083,.6,.015,.005)
    for a in (-1,1):
        box('Walnut',x+.363*a,.52,.413,.045,.87,.081,.009)
        box('Copper',x,.52+.35*a,.41,.62,.024,.019)
        for h in (.155,.88): rod('Brass',(x+.323*a,h,.39),(x+.323*a,h,.406),.011,8)
box('Walnut',0,.085,.018,5.51,.145,.85,.017)
box('Copper',0,.151,.446,5.47,.013,.012)
box('Walnut',0,.968,0,5.54,.079,.875,.015)
box('Walnut',0,1.036,0,5.64,.088,.94,.026)
box('Edge',0,1.052,.469,5.56,.008,.006)
for i in range(33):
    x=rng.uniform(-2.7,2.7)
    box('Copper' if i%3 else 'Edge',x,1.079,rng.uniform(.29,.446),rng.uniform(.024,.17),.003,rng.uniform(.002,.006))
rod('Brass',(-2.64,.237,.527),(2.64,.237,.527),.022,14)
for x in (-2.48,-1.25,0,1.25,2.48):
    rod('Copper',(x,.16,.382),(x,.237,.527),.025)
    rod('Brass',(x-.026,.237,.527),(x+.026,.237,.527),.033)
for x in (-1.86,-.54,.65,1.92):
    post('Paper',x,1.081,.27,.064,.005,18)
    post('Claret',x,1.086,.27,.053,.001,18)
    post('Paper',x,1.087,.27,.035,.001,8)
# Folded striped towel over the lip.
for i in range(12):
    x=.97+i*.022
    k='Claret' if i in (1,9) else 'Paper'
    box(k,x,1.088+.003*sin(i),.31,.023,.011,.337)
    h=.185+.03*sin(i*.55)
    box(k,x,1.088-h/2,.481+.004*sin(i),.023,h,.014)
finish('Counter')

# Knurled beer engine with glazed lever handles and slotted drip tray.
box('Black',0,.008,.105,.53,.016,.26,.006)
for i in range(-10,11): box('Copper',i*.024,.02,.13,.012,.01,.174)
post('Brass',0,.008,0,.103,.028,20)
post('Copper',0,.036,0,.079,.24,16,.052)
for h in (.046,.226,.263): post('Brass',0,h,0,.08,.024,18)
rod('Brass',(-.255,.31,0),(.255,.31,0),.058,16)
for i,k in enumerate(('Claret','Paper','Enamel')):
    x=(i-1)*.172
    rod('Copper',(x,.31,.013),(x,.31,.13),.034)
    post('Brass',x,.237,.13,.017,.126)
    post('Black',x,.239,.13,.012,.009)
    rod('Brass',(x,.343,.13),(x,.415,.142),.012)
    post(k,x,.402,.142,.018,.121,12,.032)
    post('Brass',x,.517,.142,.033,.012)
finish('Taps')

# Pendant. Open enamel shade with scalloped rim and a warm underside.
post('Black',0,-.46,0,.012,.45)
post('Brass',0,-.044,0,.103,.04,18,.129)
post('Copper',0,-.5,0,.083,.125,16,.039)
for h in (-.45,-.41,-.386): post('Brass',0,h,0,.061,.009,16)
post('Enamel',0,-.655,0,.295,.176,32,.095)
post('Brass',0,-.669,0,.30,.024,32,.292)
post('Amber',0,-.674,0,.274,.008,32)
for i in range(16):
    a=i*pi/8
    rod('Teal',(.293*cos(a),-.651,.293*sin(a)),(.092*cos(a),-.476,.092*sin(a)),.006,6)
    post('Enamel',.289*cos(a),-.683,.289*sin(a),.013,.024,8)
post('Amber',0,-.735,0,.043,.07,14,.075)
finish('Pendant')

# Steel wall cage, also used for the small bar lanterns.
post('Black',0,0,0,.119,.043,16,.104)
post('Amber',0,.043,0,.092,.221,16)
post('Copper',0,.264,0,.121,.067,16,.051)
for i in range(8):
    a=i*pi/4
    post('Black',.098*cos(a),.039,.098*sin(a),.008,.232,6)
for y in (.094,.211): band('Copper',0,y,0,.101,.009,12)
finish('Lantern')

# Extra hardware over the existing Meshy stool pedestal.
post('Black',0,.008,0,.178,.017,24,.173)
post('Copper',0,.024,0,.173,.008,24,.164)
post('Copper',0,.073,0,.063,.044,14,.047)
post('Brass',0,.108,0,.051,.013)
post('Black',0,.559,0,.056,.024,16,.094)
band('Brass',0,.282,0,.151,.009,20)
for i in range(4):
    a=i*pi/2+.35
    rod('Copper',(.02*cos(a),.233,.02*sin(a)),(.15*cos(a),.281,.15*sin(a)),.009,7)
    post('Brass',.145*cos(a),.031,.145*sin(a),.01,.009,6)
finish('StoolKit')

# Door leaf with an inset window. Both sides are finished. Hinge on the left.
for x in (-.368,.368):
    box('Walnut',x,1.192,0,.115,2.374,.085,.009)
for y,h in ((.655,1.31),(2.073,.60)):
    box('Teal',0,y,0,.631,h,.063,.007)
for x in (-.267,.267): box('Teal',x,1.542,0,.096,.47,.062)
for side in (-1,1):
    z=side*.045
    for y in (.12,1.16,1.272,1.823,2.30):
        box('Walnut',0,y,z,.647,.079,.026,.008)
    box('Copper',0,.13,side*.061,.797,.176,.014,.006)
    for i in range(-3,4):
        box('Teal',i*.083,.69,z,.076,.816,.025,.008)
        for y in (.075,.186):
            rod('Brass',(i*.114,y,z),(i*.114,y,.075*side),.009,7)
    # Square brass viewing window with grating.
    for a in (-1,1):
        box('Brass',.234*a,1.54,z,.034,.50,.034,.006)
        box('Brass',0,1.54+a*.237,z,.451,.037,.035,.006)
    for i in (-1,0,1): post('Black',i*.119,1.312,z,.009,.463,8)
    box('Brass',.345,1.127,z,.098,.437,.026,.009)
    for y in (1.01,1.24): rod('Copper',(.345,y,z),(.345,y,.129*side),.015)
    post('Brass',.345,1.007,.129*side,.019,.242,12)
    for h in (.29,1.18,2.12):
        box('Black',-.311,h,z,.228,.061,.028,.008)
        post('Copper',-.417,h-.068,z,.022,.136)
finish('Door')

# Rail-and-stile wall bay, lower edge at zero.
box('Teal',0,.51,0,.99,.982,.04,.012)
for x in (-.45,.45): box('Walnut',x,.51,.031,.092,1.01,.074,.012)
for y in (.09,.953): box('Walnut',0,y,.034,.847,.074,.062,.01)
for i in range(8): box('Teal',(i-3.5)*.099,.515,.028,.092,.732,.014,.005)
box('Copper',0,.898,.06,.82,.012,.012)
finish('Panel')

# Backbar with staggered bottle groups, labels, and empty shelf space.
box('Black',0,.91,0,3.72,1.82,.29,.018)
for x in (-1.808,1.808): box('Walnut',x,.946,.085,.11,1.89,.37,.014)
for y in (.91,1.377,1.833):
    box('Walnut',0,y,.09,3.76,.075,.42,.014)
    box('Edge',0,y+.009,.301,3.71,.009,.006)
for row in range(2):
    for i in range(23):
        if i in ((3,7,8,15) if row else (4,5,12,19,20)): continue
        x=(i-11)*.151+rng.uniform(-.013,.013)
        y=.947+row*.467
        z=rng.uniform(.194,.236)
        k=rng.choice(('Glass','Glass','Copper','Claret'))
        h=rng.uniform(.14,.217)
        post(k,x,y,z,.052,h,8)
        post(k,x,y+h,z,.052,.048,8,.02)
        post(k,x,y+h+.048,z,.02,.071,8)
        post('Brass',x,y+h+.119,z,.023,.015,8)
        if i%4: post('Paper' if i%3 else 'Teal',x,y+.042,z,.053,.075,8)
finish('Shelf')
# A small hand-built silhouette of the waterfront, with a brass picture light.
box('Walnut',0,0,0,1.3,.811,.066,.012)
box('Brass',0,0,.036,1.214,.74,.014)
box('Copper',0,0,.047,1.174,.694,.014)
for i in range(19):
    x=(i-9)*.06
    h=rng.uniform(.08,.29)
    box('Black',x,-.32+h/2,.059,.061,h,.014)
    if i%3: box('Paper',x,-.34+h,.068,.012,.012,.005)
for x in (-.25,.25):
    box('Teal',x,.024,.078,.077,.51,.033)
    box('Black',x,.272,.078,.093,.035,.033)
for i in range(24):
    x=(i-12)*.047
    def c(t): return .243-.19*(abs(t)-.25)**2/.095
    rod('Black',(x,c(x),.091),(x+.047,c(x+.047),.091),.009,6)
    if not i%2: post('Black',x,-.095,.081,.005,c(x)+.095,5)
box('Black',0,-.113,.089,1.168,.041,.036)
box('Brass',0,.452,.105,.47,.065,.12,.015)
box('Amber',0,.419,.118,.41,.006,.068)
finish('Harbor')

# Tileable cross-cut grain. Wrap each sine at the UV boundary, with narrow dark pores.
import numpy as np
size=512
u,t=np.mgrid[0:size,0:size].astype(np.float32)*(2*pi/size)
a=t+.048*np.sin(2*u+3*t)+.032*np.cos(3*u-t)+.016*np.cos(u+13*t)
knot=np.exp(-((np.cos(t-1.7)-1)**2*100+3*(1-np.cos(u-3))))
a+=.124*knot*np.sin(4*t+1)
grain=.56+.105*np.cos(12*a)+.054*np.cos(37*a+np.sin(5*u))
grain-=.13*(.5+.5*np.cos(53*a+1.7*np.sin(2*u)))**9
grain+=.025*np.sin(102*a)+.021*np.sin(138*t+np.sin(u))
grain=np.round(grain*32)/32
img=bpy.data.images.new('Tavern walnut',size,size)
img.pixels.foreach_set(np.stack([grain,grain**1.17,grain**1.36,np.ones_like(t)],axis=2).ravel())
img.filepath_raw=str(out.parent/'Textures/Tex_DiveWalnut.png')
img.file_format='PNG'
img.save()
(D/'report.txt').write_text('\n'.join(audit))
bpy.ops.wm.save_as_mainfile(filepath=str(D/'Dive.blend'))
