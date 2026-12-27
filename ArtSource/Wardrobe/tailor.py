"""Build every wardrobe part for each painted body. Source models are never modified.

blender-launcher -b --factory-startup --python-exit-code 1 --python ArtSource/Wardrobe/tailor.py -- [body name ...]
Bodies are independent, so the four can run side by side. Progress and errors go to Logs/tailor_<body>.txt.
Then run BarCrawl/Art/Bake painted wardrobe in Unity.
"""
import sys, pathlib, traceback, tempfile, shutil, time
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
sys.dont_write_bytecode=True
from fit import *
from extras import *
from natural import natural_for
from math import exp

out = root/'Assets/Resources/Fitted'
STYLES=('Crop','Quiff','Knot','Hawk','Curls','Ponytail')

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

FACE=('Square','Hollow','Crooked')
BUILD=('Heavy','Lean','Bouncer')

def sleeve(o,rise,shrink,uv,weights,levels=3):
    """Short tube continuing an opening out of sight, so unlike edges never show daylight."""
    rows=[]
    for q in range(levels+1):
        t=q/levels
        rows.append([Vector((o.c.x+o.at(k*2*pi/24)*mix(.985,shrink,t)*cos(k*2*pi/24),o.c.y+o.at(k*2*pi/24)*mix(.985,shrink,t)*sin(k*2*pi/24),rise(t))) for k in range(24)])
    for a,b in zip(rows,rows[1:]):
        for k in range(24):
            u=(k+1)%24
            ring=[a[k],a[u],b[u],b[k]]
            if (ring[1]-ring[0]).cross(ring[3]-ring[0]).dot(ring[0]-Vector((o.c.x,o.c.y,ring[0].z)))<0: ring.reverse()
            yield [(p,uv,weights(p),(p-Vector((o.c.x,o.c.y,p.z))).normalized()) for p in ring]

def nearest(polys,target):
    return min((v for p in polys for v in p),key=lambda v:(v[0]-target).length_squared)[1]

def plain(polys,b,colour):
    """UV of a well painted spot whose colour is closest to the given one."""
    return min((v[1] for p in polys[::7] for v in p),key=lambda uv:float(np.abs(b.px[int(uv.y*2048)%2048,int(uv.x*2048)%2048,:3]-np.array(colour)).sum()))

def bare(p,a,part):
    """Is this polygon skin rather than cloth? Skin is flagged two UV tiles over and tinted to the wearer."""
    c=sum((v[0] for v in p),Vector())/len(p); w=abs(c.x); i=a.i
    r,g,b=a.colour(p)
    if part=='Top':
        warm=r>g*1.22 and g>b
        if i==2 and w>.572: return warm and math.hypot(c.y-arm_y[2],c.z-arm_z[2])<.040
        return (w>(.330,.290,9,.395)[i] and warm) or (w<(.075,.060,.062,.090)[i] and c.z>(1.24,1.32,1.376,1.235)[i] and c.y<.052 and warm and r>.33)
    return part=='Bottom' and ((i==0 and c.z<.665 and warm_skin(r,g,b)) or (i==1 and c.z<.262 and g>r*.42 and warm_skin(r,g,b)) or (i==2 and c.z<.245 and r>g*1.15 and r<.62))
def warm_skin(r,g,b): return r>g*1.25 and g>b*1.08

def build(b,label,polys,armature_owner,donor=None,shapes=(),natural=None):
    j=b.i
    points=[];lookup={};faces=[];weights=[];uvs=[];normals=[]
    for poly in polys:
        face=[];st=[];ns=[]
        for p,uv,w,n in poly:
            key=(round(p.x,6),round(p.y,6),round(p.z,6))
            if key not in lookup:
                lookup[key]=len(points); points.append(p); weights.append(w)
            index=lookup[key]
            if index not in face: face.append(index);st.append(uv);ns.append(n)
        if len(face)>=3: faces.append(face);uvs.extend(st);normals.extend(ns)
    mesh=bpy.data.meshes.new(label)
    mesh.from_pydata([natural(p,w)/scale[j] for p,w in zip(points,weights)],[],faces)
    mesh.update()
    assert len(mesh.loops)==len(uvs),(label,len(mesh.loops),len(uvs))
    layer=mesh.uv_layers.new()
    layer.data.foreach_set('uv',[c for uv in uvs for c in uv])
    mesh.polygons.foreach_set('use_smooth',[True]*len(mesh.polygons))
    mesh.normals_split_custom_set([tuple(n) for n in normals])
    ob=armature_owner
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
    if shapes:
        result.shape_key_add(name='Basis')
        for kind in shapes:
            label,move=(kind,lambda p:shape(p,j,kind)) if isinstance(kind,str) else kind
            target=result.shape_key_add(name=label,from_mix=False)
            target.value=0
            target.data.foreach_set('co',[c for p,w in zip(points,weights) for c in natural(move(p),w)/scale[j]])
    if donor is None:
        paint=bpy.data.materials.get('Extras') or bpy.data.materials.new('Extras')
    else:
        paint=bpy.data.materials.get(names[donor]+'_Painted')
        if not paint:
            paint=bpy.data.materials.new(names[donor]+'_Painted')
            paint.use_nodes=True
            tree_=paint.node_tree
            tex=tree_.nodes.new('ShaderNodeTexImage')
            tex.image=bpy.data.images.load(str(root/'Assets/Characters'/('Frat21' if not donor else 'NightPeople')/(names[donor]+'_BaseColor.png')),check_existing=True)
            tree_.links.new(tex.outputs['Color'],next(n for n in tree_.nodes if n.type=='BSDF_PRINCIPLED').inputs['Base Color'])
    mesh.materials.append(paint)
    return result

def wardrobe(bodies,j):
    """Yields (label, polygons, paint donor or None, shape keys)."""
    b=bodies[j]
    head=Head(b)
    skin=list(b.parts['Skin'])
    jaw=nearest([p for p in skin if abs(p[0][0].x)<.2],Vector((.044,-.084,eye[j]-.082)))
    # Inner neck, hidden by a collar until a lower one is worn.
    def collarbone(p):
        t=smooth((p.z-neck[j])/.09); return {'Neck':1-t,'Head':t} if t<1 else {'Head':1}
    class Nape: pass
    nape=Nape(); nape.c=b.neck.c.copy()
    nape.at=lambda a:min(b.neck.at(a)*.965,throat[j]*1.05)
    rise=(.13,.105,.085,.205)[j]
    tubing=list(sleeve(nape,lambda t:neck[j]-.035+rise*t,.92,jaw,collarbone,6))
    # The throat itself is painted skin all the way down: only the back needs help.
    skin+=[p for p in tubing if sum(v[0].y for v in p)/4>nape.c.y-.012]
    yield 'Skin',skin,j,FACE
    # His curls are a separate piece: close the gaps between them and the scalp.
    base=shell(head,lambda az:mix(41,24,smooth((min(az,360-az)-30)/60)),.003,.45) if j==2 else []
    yield 'Original',b.parts['Original']+base,j,FACE
    tops={}
    for i,a in enumerate(bodies):
        polys=fitted('Top',a,b)
        flags=[bare(p,a,'Top') for p in a.parts['Top']]
        tops[i]=polys
        if i==0 and j!=0:
            # Only the rugby lad has his shirt tail out.
            navy=plain([p for p in a.parts['Top'] if .90<p[0][0].z<.97],a,(.12,.19,.22))
            def tail(p):
                c=a.colour(p)
                return max(v[0].z for v in p)<.93 and c.min()>c.max()*.6 and c.max()>.33
            kept=[k for k,src in enumerate(a.parts['Top']) if not (tail(src) and max(v[0].z for v in src)<.862)]
            polys=[[(p,navy,w,n) for p,uv,w,n in polys[k]] if tail(a.parts['Top'][k]) else polys[k] for k in kept]
            flags=[flags[k] for k in kept]
        yield f'Top{i}',[[(p,Vector((uv.x+(2 if f else 0),uv.y)),w,n) for p,uv,w,n in ring] for ring,f in zip(polys,flags)],i,BUILD
    for i,a in enumerate(bodies):
        polys=fitted('Bottom',a,b)
        flags=[bare(p,a,'Bottom') for p in a.parts['Bottom']]
        khaki=plain([p for p in a.parts['Bottom'] if .72<p[0][0].z<.78],a,(.52,.40,.25)) if i==0 else None
        result=[]
        for ring,f,src in zip(polys,flags,a.parts['Bottom']):
            result.append([(p,Vector((uv.x+(2 if f else 0),uv.y)),w,n) for p,uv,w,n in ring])
        if i==0:
            # The loose shirt tail goes with the jersey. Close the shorts behind it.
            for src in a.parts['Top']:
                if max(v[0].z for v in src)>.90 or a.colour(src).min()<a.colour(src).max()*.6: continue
                ring=[(v-n*.008,khaki,w,n) for v,uv,w,n in src]
                if i!=j: ring=[(drape(v,n,'Bottom',a,b)[0],uv,w,n) for v,uv,w,n in ring]
                result.append(ring)
        edge=nearest([p for p in result if p[0][0].z>belt[j]-.05],Vector((b.hips.c.x+width[j],b.hips.c.y,belt[j])))
        if i!=j:
            result+=list(sleeve(b.hips,lambda t:belt[j]-.006+(waist[j]-belt[j]+(.030 if j!=1 else .012))*t,.90 if j!=1 else .78,edge,
                                lambda p:blend_weights({'Hips':1},b,p,.6)))
        if i==3:
            # The mechanic's jeans end inside his boots, so give other shoes an ankle to hold.
            sock=plain(bodies[0].parts['Bottom'],bodies[0],(.8,.76,.7)) if False else None
            for s in (-1,1):
                class Leg: pass
                leg=Leg(); leg.c=Vector((s*foot[j],.060)); leg.at=lambda a:.040
                dark=nearest([p for p in result if p[0][0].z<.33],Vector((s*foot[j],.1,.30)))
                result+=list(sleeve(leg,lambda t:.31-.17*t,.95,dark,lambda p,s=s:{('Left' if s>0 else 'Right')+'Foot':1}))
        yield f'Bottom{i}',result,i,BUILD
    for i,a in enumerate(bodies):
        yield f'Shoes{i}',fitted('Shoes',a,b),i,()
    for name in STYLES: yield name,style(head,name),j,()
    for i in (1,2):
        if i!=j: yield f'Borrowed{i}',borrowed(head,bodies[i]),i,()
    ring,opened=lids(b)
    yield 'Lids',ring,j,FACE+(('Open',opened),)
    band=Band(head)
    yield 'HatHair',band.hair or [[(head.c+Vector((k*.001,0,k%2*.001)),Vector((-.08,.6)),HEAD,Vector((0,0,1))) for k in range(3)]],j,()
    for name,make in HATS: yield 'Hat'+name,make(band),None,()
    for name in FRAMES: yield 'Frame'+name,glasses(head,name),None,()
    for name in NECKWEAR:
        for i in range(4): yield f'{name}{i}',neckwear(b,tops[i],name),None,BUILD

def run(j):
    if not bpy.app.background:raise RuntimeError('Run in a separate background process')
    out.mkdir(exist_ok=True)
    bodies=[Body(i) for i in range(len(names))]
    parts=[]
    pieces=list(wardrobe(bodies,j))
    ob=source(j)
    calm,_=natural_for(j,ob)
    calm.pose(ob.find_armature())
    bpy.context.preferences.filepaths.save_version=0
    for label,polys,donor,shapes in pieces: parts.append(build(bodies[j],label,polys,ob,donor,shapes,calm))
    bpy.data.objects.remove(ob,do_unlink=True)
    bpy.context.view_layer.update()
    name=names[j]
    # Unity may be importing the old file: finish the new one elsewhere, then swap it in.
    draft=pathlib.Path(tempfile.gettempdir())/(name+'_fit.fbx')
    bpy.ops.export_scene.fbx(filepath=str(draft),object_types={'ARMATURE','MESH','EMPTY'},
       add_leaf_bones=False,bake_anim=False,use_mesh_modifiers=False,apply_scale_options='FBX_SCALE_UNITS',path_mode='STRIP')
    for attempt in range(40):
        try: shutil.copyfile(draft,out/(name+'.fbx')); break
        except OSError:
            if attempt==39: raise
            time.sleep(.5)
    draft.unlink()
    for obj in parts:
        hide=obj.name not in ('Skin','Original','Top'+str(j),'Bottom'+str(j),'Shoes'+str(j))
        obj.hide_set(hide)
        obj.hide_render=hide
    # Keep shared atlases portable when the repository is moved.
    for image in bpy.data.images:
        if image.source=='FILE' and image.filepath and not image.packed_file:
            image.filepath=bpy.path.relpath(bpy.path.abspath(image.filepath),start=str(here))
    bpy.ops.wm.save_as_mainfile(filepath=str(here/(name+'Fits.blend')),compress=True,relative_remap=False)
    print(name,{p.name:len(p.data.polygons) for p in parts},file=log,flush=True)

wanted=[n for n in sys.argv[sys.argv.index('--')+1:] if n in names] if '--' in sys.argv else []
for name in wanted or names:
    with (root/f'Logs/tailor_{name}.txt').open('w') as log:
        try:run(names.index(name))
        except Exception:
            traceback.print_exc(file=log)
            raise
