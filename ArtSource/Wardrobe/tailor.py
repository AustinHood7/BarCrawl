"""Blender 5.3 background build. Source files stay untouched. Work in metres, Z up."""
import bpy, pathlib, math, traceback
from mathutils import Vector
from math import pi, sin, cos, sqrt, exp

here = pathlib.Path(__file__).resolve().parent
root = here.parents[1]
out = root / 'Assets/Resources/Fitted'
names = ('Frat21','Denim','Bomber','Regular')
scale = (1,1.7758445,1.9868671,1)
# Waist and neck cuts, half-width, depth, shoulder, hand joint, arm depth and height
ankle = (.237,.224,.223,.256)
foot = (.128,.169,.184,.158)
waist = (.879,1.077,1.009,.762)
neck = (1.363,1.420,1.489,1.376)
width = (.179,.107,.181,.221)
depth = (.137,.085,.141,.216)
shoulder = (.226,.149,.263,.247)
wrist = (.648,.55,.646,.68)
arm_y = (.032,.027,-.011,.057)
arm_z = (1.245,1.33,1.35,1.255)
eye = (1.528,1.536,1.643,1.565)
# Scalp centre and radii
skull = ((-.005,.046,1.550,.105,.136,.135),
         (0,-.012,1.548,.092,.117,.113),
         (0,.026,1.649,.099,.120,.126),
         (0,-.064,1.591,.119,.151,.146))
def sat(x): return max(0,min(1,x))
def mix(x,y,t): return x+(y-x)*t
def smooth(x):
    t=sat(x)
    return t*t*(3-2*t)

def source(i):
    path=here.parent/('Regular' if i==3 else 'NightPeople' if i else 'Frat21')/(names[i]+'.blend')
    bpy.ops.wm.open_mainfile(filepath=str(path))
    assert pathlib.Path(bpy.data.filepath).resolve()==path.resolve()
    ob,=[o for o in bpy.context.scene.objects if o.type=='MESH']
    assert ob.find_armature() and ob.matrix_world.is_identity
    assert abs(ob.dimensions.z*scale[i]-(1.75,1.69,1.82,1.815)[i])<.001
    return ob

def read(i):
    ob=source(i)
    mesh=ob.data
    uv=mesh.uv_layers.active.data
    weights=[{ob.vertex_groups[g.group].name:g.weight for g in v.groups} for v in mesh.vertices]
    return [[(mesh.vertices[mesh.loops[k].vertex_index].co*scale[i],uv[k].uv.copy(),
              weights[mesh.loops[k].vertex_index]) for k in tri.loops] for tri in mesh.loop_triangles]

def clip(poly,field):
    """Split triangles exactly at the garment interface, including texture seams."""
    if not poly:return []
    result=[]
    prev=poly[-1]
    d=field(prev[0])
    for v in poly:
        e=field(v[0])
        if (d<0)!=(e<0):
            t=d/(d-e)
            w={k:mix(prev[2].get(k,0),v[2].get(k,0),t) for k in prev[2].keys()|v[2].keys()}
            result.append((prev[0].lerp(v[0],t),prev[1].lerp(v[1],t),w))
        if e>=0:result.append(v)
        prev,d=v,e
    return result

def hairline(v,i):
    x,y,z,rx,ry,rz=skull[i]
    # Preserve the temples and jaw. The rear cut curves down to the nape.
    h=v.z-eye[i]
    if i==3:
        return min(h+.071,max(h-.096+.026*(v.x/rx)**2,
                   v.y+.012+min(0,h+.042),abs(v.x)-.145))
    side=abs(v.x-x)/rx
    # Isolate stray locks in front of Denim's brow and below the ears.
    edge=-1
    if i==1:
        edge=max(-v.y-.108-max(0,-h)*.65, abs(v.x)-.069+max(0,h)*.48)
        if h<-.064:edge=max(edge,v.y-.035)
    if i==0:
        # Pull the boundary inside the high collar, behind the ears and above the brow.
        edge=max(v.y-.044-.05*smooth((-h-.122)/.025),
                 abs(v.x)-.096-.017*smooth((-h-.009)/.027)+.026*smooth((h-.016)/.028))
        if h<-.098:edge=max(edge,abs(v.x)-.083)
    return max(edge,h-(.080,.072,.087,.106)[i]+.033*side**2,
               v.y-y+.005+min(0,h+.017)*1.45,
               abs(v.x-x)-rx*(1.08 if i!=1 else .87)-max(0,-h-.046)*.08,
               (abs(v.x-x)-rx*.80)*.62+(v.y-y)*.45+min(0,h+.025))

def collar(v,i):
    if i==3:
        return v.z-neck[i]-.112*max(smooth((abs(v.x)-.075)/.086),smooth((v.y+.073)/.132))
    if i!=0:return v.z-neck[i]
    return v.z-neck[i]-.055*smooth((abs(v.x)-.071)/.034)*smooth((v.y+.057)/.044)

def split(i,triangles):
    parts={k:[] for k in ('Skin','Original','Top','Bottom','Shoes')}
    for p in triangles:
        if min(v[0].z for v in p)<waist[i]:
            parts['Bottom'].append(clip(clip(p,lambda v:waist[i]-v.z),lambda v:v.z-ankle[i]))
            if min(v[0].z for v in p)<ankle[i]:
                parts['Shoes'].append(clip(p,lambda v:ankle[i]-v.z))
        if max(v[0].z for v in p)>neck[i]:
            head=clip(p,lambda v:collar(v,i))
            if i==0:
                # Isolate the pop-up collar tip from the native side locks.
                head=clip(head,lambda v:max(v.z-1.423,.083-abs(v.x),v.y-.075))
            parts['Skin'].append(clip(head,lambda v:-hairline(v,i)))
            parts['Original'].append(clip(head,lambda v:hairline(v,i)))
        if max(abs(v[0].x) for v in p)>wrist[i]:
            parts['Skin'].append(clip(p,lambda v:abs(v.x)-wrist[i]))
        torso=clip(clip(p,lambda v:v.z-waist[i]),lambda v:-collar(v,i) if i==3 else neck[i]-v.z)
        if torso:parts['Top'].append(clip(torso,lambda v:wrist[i]-abs(v.x)))
    return parts

def tailor(v,w,i,j,part):
    x,y,z=v
    a=abs(x)
    # Retain the asymmetric work-shirt collar and sideburns at native scale.
    if i==3 and j==3 and v.z>1.30 and a<.32:return v,w
    sign=1 if x>=0 else -1
    if part=='Shoes':
        x+=sign*(foot[j]-foot[i])
        z*=ankle[j]/ankle[i]
    elif part=='Bottom':
        # Keep footwear planted and broaden from hip to ankle along the destination leg.
        hip=smooth((z/waist[i]-.51)/.49)
        x=mix(x+sign*(foot[j]-foot[i])*smooth(a/.115)*(1-hip),x*width[j]/width[i],hip**(5 if j==3 and i==1 else 2))
        y*=mix(1,depth[j]/depth[i],hip)
        z=mix(ankle[j],waist[j],(z-ankle[i])/(waist[i]-ankle[i]))
    elif part=='Top':
        t=(z-waist[i])/(neck[i]-waist[i])
        sleeve=smooth((a-.60*shoulder[i])/(wrist[i]*.38))*smooth((z-waist[i])/.15)
        stretch=mix(width[j]/width[i],(.205,.156,.223,.26)[j]/(.205,.156,.223,.26)[i],smooth(t*1.65))
        u=(a-shoulder[i])/(wrist[i]-shoulder[i])
        x=mix(x*stretch,sign*(shoulder[j]+u*(wrist[j]-shoulder[j])),sleeve)
        y=mix(y*mix(depth[j]/depth[i],1,t),arm_y[j]+(y-arm_y[i])*sqrt(width[j]/width[i]),sleeve)
        z=mix(waist[j]+t*(neck[j]-waist[j]),arm_z[j]+(z-arm_z[i])*sqrt(width[j]/width[i]),sleeve)
    # Matching elliptical openings and identical bone influences on both sides.
    if abs(v.z-ankle[i])<.042:
        k=1-smooth(abs(v.z-ankle[i])/.042)
        dx=x-sign*foot[j]
        radius=(.044,.046,.059,.064)[j]
        r=max(.1,math.hypot(dx,(y-.064)*.85)/radius)
        x=mix(x,sign*foot[j]+dx/r,k)
        y=mix(y,.064+(y-.064)/r,k)
        z+=k*(.008 if part=='Shoes' else -.006)
        if k>.999:w={('Left' if sign>0 else 'Right')+'Foot':1}
    if part in ('Bottom','Top') and abs(v.z-waist[i])<.056:
        k=1-smooth(abs(v.z-waist[i])/.056)
        r=max(.1,math.hypot(x/width[j],y/depth[j]))
        x=mix(x,x/r,k);y=mix(y,y/r,k)
        # Overlap the hem and waistband so unlike edge tessellations cannot show daylight.
        if part=='Top':
            x*=1+.029*k
            y*=1+.029*k
            z-=.012*k
        else:z+=.009*k
        if k>.999: w={'Hips':1}
    # Roll the raised rugby collar into the opening instead of leaving a split flap.
    if part=='Top' and i==0 and a<.23:
        k=smooth((v.z-neck[i]+.047)/.056)*smooth((a-.046)/.035)
        x*=1-.30*k
        y=mix(y,.019,k*.31)
        z-=.009*k
    seam=collar(v,i) if i==3 else v.z-neck[i]
    if abs(seam)<.040 and (a<.16 or (part=="Top" and i==0 and a<.225)):
        if i==3 and j!=3:
            z=mix(z,neck[j]+seam,1-smooth(abs(seam)/.04))
        if j==3 and i!=3:
            z+=.071*smooth((y+.078)/.12)*(1-smooth(abs(seam)/.04))
        k=1-smooth(abs(seam)/.040)
        radius=(.069,.049,.061,.092)[j]
        r=max(.1,math.hypot(x,(y-.012)*.89)/radius)
        x=mix(x,x/r,k);y=mix(y,.012+(y-.012)/r,k)
        if part=='Top':
            z-=.004*k
            x*=1+.035*k
        elif part=='Skin':
            z-=.011*k
            x*=1-.023*k
            y=mix(y,.012,.028*k)
        if k>.999:w={'Neck':1}
    if abs(a-wrist[i])<.04:
        k=1-smooth(abs(a-wrist[i])/.04)
        radius=(.042,.029,.044,.047)[j]
        r=max(.1,math.hypot(y-arm_y[j],z-arm_z[j])/radius)
        y=mix(y,arm_y[j]+(y-arm_y[j])/r,k)
        z=mix(z,arm_z[j]+(z-arm_z[j])/r,k)
        if k>.999:w={('Left' if sign>0 else 'Right')+'Hand':1}
    return Vector((x,y,z)),w

def shape(p,j,style):
    x,y,z=p
    if style=='Bouncer':
        spine=smooth((z-waist[j]+.15)/.37)*(1-smooth((z-arm_z[j])/.115))
        chest=spine*(1-smooth((abs(x)-.19)/.17))
        arm=spine*smooth((abs(x)-.18)/.14)*(1-smooth((abs(x)-.34)/.19))
        return Vector((x*(1+.26*chest),y*(1+.32*chest)+.21*(y-arm_y[j])*arm,
                       z+.21*(z-arm_z[j])*arm))
    if style in ('Heavy','Lean'):
        t=smooth((z-.26)/.42)*(1-smooth((z-arm_z[j])/.11))
        u=t*(1-smooth((abs(x)-.19)/.18))
        belly=exp(-((z-waist[j]-.045)/.19)**2)
        d=1 if style=='Heavy' else -.59
        return Vector((x*(1+d*u*(.16+.125*belly)),y*(1+d*u*(.15+.19*belly))-d*u*.048*belly,z))
    h=z-eye[j]
    jaw=exp(-((h+.101)/.058)**2)*smooth((.05-y)/.05)*smooth((z-neck[j])/.035)
    nose=exp(-(x/.032)**2-((h+.036)/.029)**2)*smooth(-y/.075)
    if style=='Crooked':
        lip=exp(-((x-.031)/.027)**2-((h+.074)/.018)**2)*smooth(-y/.06)
        return Vector((x+.017*nose,y-.011*nose,z+.009*lip+.004*nose))
    d=1 if style=='Square' else -.87
    return Vector((x*(1+.24*d*jaw),y-d*(.009*jaw+.020*nose),z-.009*d*jaw))

def haircut(j,style):
    """Local crown, curls and nape. UV sentinel selects hair paint on the trim shader."""
    x,y,z,rx,ry,rz=skull[j]
    result=[]
    def point(a,b,c):
        return Vector((x+rx*a,y+ry*b,z+rz*c))
    def poly(vertices,shade):
        result.append([(p,Vector((-.08,shade)),{'Head':1}) for p in vertices])
    def strip(r,s,value):
        for k in range(len(r)):
            u=(k+1)%len(r)
            poly([r[k],r[u],s[u],s[k]],value*(.9+.105*sin(k*13.4)))
    # Close the back of the head, extend below the rear hairline.
    for l in range(11):
        row=[]
        for k in range(24):
            a=k*pi/12
            start=-1.43+.42*abs(cos(a))+.24*max(0,-sin(a))
            t=mix(start,pi*.5,l/10)
            b=sin(a)*cos(t)
            forehead=smooth((sin(t)-.14)/.48)
            front=mix((.74,.51,.57,.6)[j],(.99,.82,.96,.92)[j],forehead)
            row.append(point(cos(a)*cos(t),b*(1 if b>0 else front),sin(t)))
        if l:strip(last,row,.31+.068*l)
        last=row
    def lock(p,q,r,size,shade):
        a,b,c=[point(*v) for v in (p,q,r)]
        axis=Vector((1,0,0))
        for k in range(7):
            t=k/6
            u=a.lerp(b,t);v=b.lerp(c,t)
            d=(v-u).normalized()
            axis=(axis-axis.dot(d)*d).normalized()
            other=d.cross(axis)
            radius=size*(.69+.55*sin(pi*t)-.68*t)
            row=[u.lerp(v,t)+radius*(axis*cos(g*pi/4)+.78*other*sin(g*pi/4)) for g in range(8)]
            if k:strip(lastrow,row,shade*(.69+.052*k))
            lastrow=row
    if style=='Crop':return result
    for i in range(0 if style=='Cap' else 18):
        a=i*pi/9
        u,v=cos(a),sin(a)
        end=.47 if v<-.48 else -.31-.20*v
        if style=='Hawk':continue
        # Break up the straight fringe and vary the direction of the side locks.
        end+=.095*sin(4*a+.3)
        if style=='Knot' and v<-.42:continue
        lock((u*.4,v*.4,.69),(u*(1.12+.12*sin(i*4)),v*1.09,.87+.17*cos(i*5)),(u*.97-.14*cos(i*2),v*.84,end+.14*sin(i*8)),.029+.005*sin(i*2),.84+.12*sin(i))
    if style=='Cap':
        for sign in (-1,1):
            for k in range(7):
                a=-.84+.29*k
                lock((sign*.73,a,.72),(sign*(1.32+.16*sin(k*4)),a-.15,.48-.39*sin(k*1.51)),
                     (sign*(1.05+.24*sin(k*2)),a-.15,-.23+.29*cos(k*2)),.031,.86+.15*cos(k*4))
        return result
    if style=='Curls':
        for k in range(10):
            a=k*pi/5
            lock((.3*cos(a),.3*sin(a),.66),(.83*cos(a),.8*sin(a),1.77+.3*cos(2.6*k)),
                 (1.18*cos(a+.45),sin(a+.45),.89+.27*sin(k)),.042,.97+.19*sin(k))
        for k in range(21):
            a=k*pi*2/21
            u,v=cos(a),sin(a)
            drop=.51 if v<-.33 else -.46+.23*sin(k*4)
            lock((u*.52,v*.52,.79),(u*(1.83+.23*sin(k*3)),v*1.5,1.41+.45*cos(k*4)),
                 (u*1.29+.34*v,v*1.15-.29*u,drop),.045,.87+.23*cos(k*1.4))
            if v>-.35:
                lock((u*.78,v*.78,.56),(u*1.68,v*1.54,-1.07+.29*sin(2*k)),
                     (u*(1.65+.26*cos(k))+.25*v,v*1.44,-.22+.43*cos(k*2)),.042,.85)
    if style=='Quiff':
        for k in range(10):
            u=(k-4.5)/5
            lift=1.54-.50*u*u+.19*cos(k*2.2)
            lock((u*.79,-.63,.48),(u+.44,-1.43,lift),
                 (u*.86-.58,.37+.22*sin(k),.94-.24*u*u+.19*cos(k*4)),.038+.007*cos(k*3),.94+.19*sin(k*2))
        lock((.19,-.71,.63),(-.54,-1.25,.91),(-.53,-.95,.22),.019,1.09)
        lock((.62,-.54,.56),(.93,-.9,1.36),(.16,-.4,1.54),.021,1.11)
    if style=='Knot':
        for k in range(12):
            a=k*pi/6
            lock((0,.36,.76),((.89+.14*cos(k*3))*cos(a),.46+.84*sin(a),1.61+.22*sin(k*4)),(-.24,.36,1.58+.18*cos(a*3)),.036,.93)
        for k in range(7):
            u=(k-3)/4
            lock((u*.91,-.59,.36+.2*u+.13*cos(k)),(u-.39,-.84,1.02+.12*sin(k)),(-.1,.33,1.22),.026,.83+.12*sin(k*4))
        for side in (-1,1):
            lock((side*.7,-.4,.66),(side*1.1,-.73,.42),(side*.84,-.55,-.42),.016,.98)
    if style=='Hawk':
        for k in range(14):
            u=(k-6.5)/7
            lock((.12*sin(k*3),u,.65-.51*u*u),(.2*cos(k),u*1.5,1.43-u*u),
                 (.25*sin(k*6),u*1.42+.19,1.68-u*u*.94+.19*sin(k*3)),.036,1.05)
    return result

def transplant(original,i,j):
    """Cut away the donor's ears and nape. Set the painted locks over the receiver's crop."""
    result=haircut(j,'Cap' if i==0 else 'Crop')
    x,y,z,rx,ry,rz=skull[i]
    tx,ty,tz,tw,td,th=skull[j]
    def border(p):
        a=abs(p.x-x)
        if i==3:return max(p.z-1.722,p.y-.029,abs(p.x)-.151)
        if i==2:return p.z-1.739+max(0,p.y-.035)*.20
        if i==0:return max(p.z-1.614+.050*smooth((a-.043)/.065),a-.126,p.y-.116)
        return max(p.z-1.586,a-.085,p.y-.031)
    for poly in original:
        ring=clip(poly,border)
        ring=clip(ring,lambda p:p.z-eye[i]+(.119,.103,.028,.05)[i])
        if len(ring)<3:continue
        face=[]
        for p,uv,_ in ring:
            dx=(p.x-x)/rx
            dy=(p.y-y)/ry
            h=(p.z-eye[i])/rz
            v=Vector((tx+tw*dx,ty+td*dy,eye[j]+.01+th*h))
            if i==1:
                v.y+=.018
                v.x*=.91
            if i==0:v.z-=.017
            if i==2:v.z-=.014
            face.append((v,uv,{'Head':1}))
        result.append(face)
    return result

def nape(j,skin):
    # Inner neck beneath the cropped scalp. Sample each wearer's painted jaw.
    target=Vector((.044,-.084,eye[j]-.082))
    _,uv,_=min((vertex for poly in skin for vertex in poly),
               key=lambda v:(v[0]-target).length_squared)
    last=None
    r=(.069,.049,.061,.092)[j]
    for h,center,width,head in ((-.024,.014,.78,0),(.009,.018,.88,.06),
                                (.044,.024,.80,.49),(.082,.023,.82,.95),(.108,.019,.68,1)):
        row=[]
        for k in range(17):
            t=pi*k/16
            pos=Vector((r*width*cos(t),center+r*width*sin(t),neck[j]+h))
            row.append((pos,uv,{'Head':head,'Neck':1-head}))
        if last:
            for k in range(16):
                yield [last[k],last[k+1],row[k+1],row[k]]
        last=row

def build(ob,j,i,part,polys,label):
    points=[];lookup={};uvs=[];faces=[];weights=[]
    count=len(polys)
    if part=='Skin':
        polys=polys+list(nape(j,polys))
    for number,poly in enumerate(polys):
        if len(poly)<3:continue
        face=[];st=[]
        center=sum((v for v,_,_ in poly),Vector())/len(poly)
        a=abs(center.x)
        skin=(part=="Top" and ((a>(.345,.299,1,.404)[i]) or
                (a<(.057,.052,.059,.07)[i] and center.z>(1.26,1.32,1.376,1.255)[i] and center.y<.052))) or (
                part=="Bottom" and i==0 and .373<center.z<.651)
        for v,uv,w in poly:
            p,groups=tailor(v,w,i,j,part) if number<count and part not in ('Hair','Borrowed') else (v,w)
            key=tuple(round(n,6) for n in p)
            if key not in lookup:
                lookup[key]=len(points)
                points.append(p)
                weights.append(groups)
            index=lookup[key]
            if index not in face:
                face.append(index)
                st.append((uv.x+(2 if skin and i!=j else 0),uv.y))
        if len(face)>=3:
            faces.append(face);uvs.extend(st)
    mesh=bpy.data.meshes.new(label)
    mesh.from_pydata([p/scale[j] for p in points],[],faces)
    mesh.update()
    layer=mesh.uv_layers.new()
    for loop,uv in zip(layer.data,uvs):loop.uv=uv
    result=bpy.data.objects.new(label,mesh)
    bpy.context.collection.objects.link(result)
    result.parent=ob.parent
    result.matrix_world=ob.matrix_world
    result.modifiers.new('Rig','ARMATURE').object=ob.find_armature()
    groups={g.name:result.vertex_groups.new(name=g.name) for g in ob.vertex_groups}
    for index,w in enumerate(weights):
        best=sorted(w.items(),key=lambda item:-item[1])[:4]
        total=sum(n for _,n in best)
        for bone,value in best:
            if value>0:groups[bone].add([index],value/total,'REPLACE')
    if part!='Hair':
        for f in mesh.polygons:f.use_smooth=True
    if part not in ('Hair','Shoes','Borrowed'):
        result.shape_key_add(name='Basis')
        for kind in (('Square','Hollow','Crooked') if part in ('Skin','Original') else ('Heavy','Lean','Bouncer')):
            target=result.shape_key_add(name=kind,from_mix=False)
            target.value=0
            for p,v in zip(points,target.data):v.co=shape(p,j,kind)/scale[j]
    if part=='Hair':
        paint=bpy.data.materials.get('Hair') or bpy.data.materials.new('Hair')
        paint.diffuse_color=(.106,.046,.023,1)
    else:
        paint=bpy.data.materials.get(names[i]+'_Painted')
        if not paint:
            paint=bpy.data.materials.new(names[i]+'_Painted')
            paint.use_nodes=True
            tree=paint.node_tree
            tex=tree.nodes.new('ShaderNodeTexImage')
            tex.image=bpy.data.images.load(str(root/'Assets/Characters'/('Frat21' if not i else 'NightPeople')/(names[i]+'_BaseColor.png')),check_existing=True)
            tree.links.new(tex.outputs['Color'],tree.nodes.get('Principled BSDF').inputs['Base Color'])
    mesh.materials.append(paint)
    return result

def run():
    if not bpy.app.background:raise RuntimeError('Run in a separate background process')
    out.mkdir(exist_ok=True)
    library=[split(i,read(i)) for i in range(len(names))]
    for j,name in enumerate(names):
        ob=source(j)
        bpy.context.preferences.filepaths.save_version=0
        parts=[]
        for slot in ('Skin','Original','Top','Bottom','Shoes'):
            for i in (range(len(names)) if slot in ('Top','Bottom','Shoes') else [j]):
                label=slot+str(i) if slot in ('Top','Bottom','Shoes') else slot
                parts.append(build(ob,j,i,slot,library[i][slot],label))
        for style in ('Crop','Quiff','Knot','Hawk','Curls'):
            parts.append(build(ob,j,j,'Hair',haircut(j,style),style))
        for i in range(len(names)):
            if i==j:continue
            polys=transplant(library[i]['Original'],i,j)
            parts.append(build(ob,j,i,'Borrowed',polys,'Borrowed'+str(i)))
        bpy.data.objects.remove(ob,do_unlink=True)
        bpy.context.view_layer.update()
        bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')),object_types={'ARMATURE','MESH','EMPTY'},
           add_leaf_bones=False,bake_anim=False,use_mesh_modifiers=False,apply_scale_options='FBX_SCALE_UNITS',path_mode='STRIP')
        for obj in parts:
            hide=obj.name not in ('Skin','Original','Top'+str(j),'Bottom'+str(j))
            obj.hide_set(hide)
            obj.hide_render=hide
        # Keep shared atlases portable when the repository is moved.
        for image in bpy.data.images:
            if image.source=='FILE' and image.filepath and not image.packed_file:
                image.filepath=bpy.path.relpath(bpy.path.abspath(image.filepath),start=str(here))
        bpy.ops.wm.save_as_mainfile(filepath=str(here/(name+'Fits.blend')),compress=True,relative_remap=False)
        print(name,[p.name for p in parts],file=log,flush=True)

with (root/'Logs/tailor.txt').open('w') as log:
    try:run()
    except Exception:
        traceback.print_exc(file=log)
        raise
