"""Blender background build. Dimensions in metres, front -Y, slot colours resolved by CityGenerator."""
from pathlib import Path
from math import sin,cos,pi
import random,sys
wear_only='--wear-only' in sys.argv
import bpy,bmesh
from mathutils import Vector

assert bpy.app.background
D=Path(__file__).resolve().parent
out=D.parents[1]/"Assets/Resources/CityProps/Interior"
assert out.is_dir() and not bpy.data.filepath
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
rng=random.Random(713)
# Preserve the shelf and harbor sequence after retiring 33 random counter
# scratches, each with four uniform samples. New wear is placed by hand.
for _ in range(33*4):
    rng.random()
colors=dict(Walnut=(.28,.095,.032), Edge=(.65,.29,.09), Teal=(.03,.14,.12),
    Black=(.03,.022,.018), Brass=(.62,.34,.11), Copper=(.28,.13,.045),
    Amber=(1,.54,.14), Enamel=(.06,.34,.19), Paper=(.85,.71,.46),
    Claret=(.33,.04,.023),Glass=(.04,.18,.08))
colors.update(BottleClear=(.35,.44,.42),BottleAmber=(.6,.24,.02))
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
    if not wear_only or name in {"Int_DiveCounter","Int_DiveDoor","Int_DiveRound","Int_DiveFlyers","Int_DiveLeague"}:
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
rod('Brass',(-2.64,.237,.527),(2.64,.237,.527),.022,14)
for x in (-2.48,-1.25,0,1.25,2.48):
    rod('Copper',(x,.16,.382),(x,.237,.527),.025)
    rod('Brass',(x-.026,.237,.527),(x+.026,.237,.527),.033)
# The varnish has rubbed through in islands where patrons rest their elbows.
def flake(key,x,y,z,w,h,angle=0):
    # Paper-thin irregular patch on a vertical face, in local metres.
    outline=[(-.5,0),(-.17,.43),(.18,.22),(.49,.5),(.37,-.22),(-.26,-.48)]
    pts=[(x+a*w*cos(angle)-b*h*sin(angle),y+a*w*sin(angle)+b*h*cos(angle)) for a,b in outline]
    loops=[[bm.verts.new(v(a,b,z+d)) for a,b in pts] for d in (-.003,.001)]
    faces=[bm.faces.new(row) for row in loops]
    for i in range(len(pts)):
        faces.append(bm.faces.new((loops[0][i-1],loops[0][i],loops[1][i],loops[1][i-1])))
    paint(faces,key)

def stain(x,y,z,r):
    # Incomplete half-dry drink ring with a second crescent at the wet edge.
    for start,end in ((0,1.6),(1.8,3.6),(4.35,5.9)):
        for i in range(6):
            a=start+(end-start)*i/6
            b=start+(end-start)*(i+1)/6
            rod('Copper',(x+r*cos(a),y,z+r*sin(a)),(x+r*cos(b),y,z+r*sin(b)),.0025 if start else .004,4)
    post('Copper',x+r+.016,y,z-.008,.006,.0015,7)

for x,w in [(-2.34,.17),(-1.07,.29),(-.33,.11),(.36,.42),(1.73,.21),(2.23,.1)]:
    flake('Copper',x,1.049,.473,w,.028,.016)
    flake('Edge',x-.041,1.035,.471,w*.61,.012,-.033)
    box('Copper',x,1.08,.437,w*.74,.002,.011)
for x,y in [(-1.69,.31),(-.145,.755),(.535,.54),(1.66,.28)]:
    for j in range(3):
        flake('Edge',x+.006*j,y-j*.017,.424,.098-.028*j,.016,.24)
# A heart scratched into the fascia.
heart=[(0,0),(.043,.031),(.046,.05),(.028,.063),(0,.049),(-.025,.062),(-.044,.05),(-.041,.031),(0,0)]
for (x,y),(u,t) in zip(heart,heart[1:]):
    rod('Brass',(x+.04,y+1.001,.476),(u+.04,t+1.001,.476),.003,5)
for x,z in [(-1.86,.21),(-.54,.29),(.65,.245),(1.92,.13)]:
    post('Paper',x,1.081,z,.064,.005,18)
    post('Claret',x,1.086,z,.053,.001,18)
    post('Paper',x,1.087,z,.035,.001,8)
stain(.467,1.082,.329,.053)
stain(-.32,1.082,.16,.048)

def pint(x,y,z):
    post('BottleClear',x,y,z,.036,.014,12,.038)
    post('BottleAmber',x,y+.014,z,.038,.106,12,.052)
    post('Paper',x,y+.12,z,.052,.014,12,.054)
    for a in (.52,2.34,3.6,4.36):
        rod('BottleClear',(x+.037*cos(a),y+.01,z+.037*sin(a)),
            (x+.056*cos(a),y+.172,z+.056*sin(a)),.0026,5)
    band('BottleClear',x,y+.171,z,.056,.0035,12)

pint(.65,1.089,.245)
# Folded betting slip and a couple of coins beside an abandoned beer.
box('Paper',.789,1.084,.265,.093,.005,.17)
for i in range(3):
    box('Black',.79,1.087,.322-i*.019,.064-i*.009,.002,.005)
for i in range(3):
    post('Brass',.85+.036*i,1.081,.32-.05*(i%2),.017,.006,9)
# Used black enamel ashtray, with a cigarette resting across a notch.
post('Black',-.835,1.081,.23,.074,.044,14,.098)
post('Edge',-.835,1.125,.23,.081,.002,14)
band('Copper',-.835,1.126,.23,.091,.006,14)
for i in range(3):
    x=-.84+.026*i
    rod('Paper',(x,1.133,.195),(x-.024,1.135,.233),.006,6)
    rod('Black',(x,1.133,.195),(x+.005,1.132,.187),.006,6)
rod('Paper',(-.876,1.135,.247),(-.927,1.147,.319),.006,7)
rod('Copper',(-.927,1.147,.319),(-.944,1.151,.343),.006,7)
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
    for j in range(3):
        flake('Edge',.17-.009*j,.36+.019*j,side*.059,.132-.03*j,.015,.28)
    for x,y,w in [(-.18,.126,.18),(.13,.084,.114),(.08,.155,.055)]:
        flake('Black',x,y,side*.069,w,.013,.106)
    # Old admission sticker and an angle of leftover masking tape.
    box('Claret',.34,1.53,side*.045,.108,.119,.008,angle=.13)
    box('Paper',.34,1.53,side*.05,.084,.024,.005,angle=.13)
    box('Copper',.342,1.86,side*.045,.087,.031,.007,angle=-.48)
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

# Old advertisements peeking through at the corners, two different screen prints.
for pool in (True,False):
    ink='Teal' if pool else 'Claret'
    box('Walnut',0,0,0,1.02,1.25,.036,.012)
    box('Copper',-.035,-.015,.022,.93,1.09,.006,angle=-.085)
    box('Paper',.044,.016,.03,.886,1.104,.006,angle=.062)
    box(ink,0,.043,.04,.842,.959,.006)
    for j in range(9):
        if j in ((2,3,7) if pool else (1,5,6,7)): continue
        box(ink,(j-4)*.092,-.476,.04,.086,.089,.006)
        box('Brass',(j-4)*.092,-.476,.045,.011,.063,.003)
    for i in (-1,1):
        box('Brass',i*.35,.51,.051,.201,.06,.006,angle=-i*.49)
        box('Paper',0,.032+i*.276,.046,.69,.014,.004)
    # An old record, or an eight ball with a snapped cue across it.
    def disc(key,x,y,z,r):
        rod(key,(x,y,z),(x,y,z+.006),r,24)
    disc('Paper',0,.03,.047,.239)
    disc('Black',0,.03,.054,.228)
    if pool:
        disc('Paper',0,.03,.061,.134)
        for h in (-.025,.085):
            disc('Black',0,h,.068,.064)
            disc('Paper',0,h,.075,.032)
        for sign in (-1,1):
            box('Brass',.235*sign,-.101,.081,.307,.03,.006,angle=.67*sign)
            box('Paper',.106*sign,-.164,.081,.061,.018,.006,angle=.21*sign)
    else:
        disc('Claret',0,.03,.061,.096)
        disc('Paper',0,.03,.068,.022)
        for i in range(3):
            box('Brass',.141+i*.039,.151-i*.047,.063,.027,.109-i*.018,.005,angle=.62)
    finish('League' if pool else 'Flyers')

# A card game interrupted mid-hand. Centre the pivot on the actual table top.
for x,z,k in [(-.197,.06,'Glass'),(-.103,.18,'BottleAmber')]:
    post(k,x,0,z,.039,.166,10)
    post(k,x,.166,z,.039,.042,10,.016)
    post(k,x,.208,z,.016,.068,10)
    post(k,x,.273,z,.02,.013,10)
    post('Black',x,.286,z,.012,.001,10)
    post('Paper',x,.047,z,.04,.082,10)
    post('Claret',x,.066,z,.041,.032,10)
pint(.17,0,-.12)
stain(.237,.002,.022,.049)
for j in range(3):
    x=-.06+.045*j
    z=-.136+.024*j
    h=.003+j*.004
    box('Paper',x,h,z,.075,.003,.104)
    for i in range(j+1):
        box('Black' if j==1 else 'Claret',x,h+.002,z+.024*(i-j*.5),.014,.002,.014)
for j in range(4):
    post('Claret' if j%2 else 'Paper',.063,.005*j,.08,.023,.005,10)
finish('Round')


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
if not wear_only: img.save()
(D/'report.txt').write_text('\n'.join(audit))
bpy.ops.wm.save_as_mainfile(filepath=str(D/'Dive.blend'))
