"""Shared fitting code for tailor.py. Metres, Z up, the face looks along -Y.

A corner is (position, uv, weights, normal). A polygon is a list of corners.
Every model keeps its own clothes exactly as painted: only borrowed pieces are reshaped,
and their neck, wrist and waist openings are matched to the wearer's measured outline.
"""
import bpy, math, pathlib
import numpy as np
from mathutils import Vector, kdtree
from math import pi, sin, cos, sqrt, atan2
import natural

here = pathlib.Path(__file__).resolve().parent
root = here.parents[1]
names = ('Frat21','Denim','Bomber','Regular')
scale = (1,1.7758445,1.9868671,1)
height = (1.75,1.69,1.82,1.815)
ankle = (.237,.224,.223,.256)
foot = (.128,.169,.184,.158)
# Where each top ends, and the height at which each pair of trousers is measured.
waist = (.850,1.105,.930,.745)
belt = (.800,1.090,.945,.700)
neck = (1.335,1.420,1.489,1.345)
width = (.179,.107,.181,.221)
chest = (.205,.156,.223,.26)
depth = (.137,.085,.141,.216)
shoulder = (.226,.149,.263,.247)
wrist = (.648,.55,.646,.68)
arm_y = (.032,.027,-.011,.057)
arm_z = (1.245,1.33,1.35,1.255)
eye = (1.528,1.536,1.643,1.565)
throat = (.069,.049,.061,.092)

def sat(x): return max(0,min(1,x))
def mix(x,y,t): return x+(y-x)*t
def smooth(x):
    t=sat(x)
    return t*t*(3-2*t)

def source(i):
    path=here.parent/('Regular' if i==3 else 'NightPeople' if i else 'Frat21')/(names[i]+'.blend')
    bpy.ops.wm.open_mainfile(filepath=str(path))
    ob,=[o for o in bpy.context.scene.objects if o.type=='MESH']
    assert ob.find_armature() and ob.matrix_world.is_identity
    assert abs(ob.dimensions.z*scale[i]-height[i])<.001
    natural.mend(i,ob)
    return ob

class Face:
    __slots__=('ring','rgb','island','cloth')

class Body:
    """One source model: its triangles with paint colour and mesh island, and its openings."""
    def __init__(self,i):
        self.i=i
        ob=source(i)
        me=ob.data
        uv=me.uv_layers.active.data
        weights=[{ob.vertex_groups[g.group].name:g.weight for g in v.groups if g.weight>.001} for v in me.vertices]
        points=[natural.face(i,v.co*scale[i]) for v in me.vertices]
        normals=[Vector(n.vector) for n in me.corner_normals]
        image=next(t.image for m in me.materials for t in m.node_tree.nodes
                   if t.type=='TEX_IMAGE' and t.image.colorspace_settings.name=='sRGB')
        w,h=image.size
        px=np.empty(w*h*4,dtype=np.float32); image.pixels.foreach_get(px); px=px.reshape(h,w,4)
        weld={}; ids=[weld.setdefault(tuple(round(c,5) for c in p),len(weld)) for p in points]
        up=list(range(len(weld)))
        def find(a):
            while up[a]!=a: up[a]=up[up[a]]; a=up[a]
            return a
        for p in me.polygons:
            r=[find(ids[v]) for v in p.vertices]
            for q in r[1:]: up[find(q)]=find(r[0])
        self.px=px
        self.faces=[]; touching={}
        lo={};hi={};count={}
        for tri in me.loop_triangles:
            f=Face()
            f.ring=[(points[me.loops[k].vertex_index],uv[k].uv.copy(),weights[me.loops[k].vertex_index],normals[k]) for k in tri.loops]
            a,b,c=[q[1] for q in f.ring]; m=(a+b+c)/3
            f.rgb=np.mean([px[int(q.y*h)%h,int(q.x*w)%w,:3] for q in (m,(m+a)/2,(m+b)/2,(m+c)/2)],axis=0)
            f.island=find(ids[tri.vertices[0]])
            z=[q[0].z for q in f.ring]
            lo[f.island]=min(lo.get(f.island,9),*z); hi[f.island]=max(hi.get(f.island,-9),*z)
            count[f.island]=count.get(f.island,0)+1
            for v in tri.vertices: touching.setdefault(ids[v],[]).append(len(self.faces))
            self.faces.append(f)
        self.low,self.high,self.count=lo,hi,count
        for f in self.faces: f.cloth=self.dressed(f)
        # Vote with the neighbours so the edge of a collar is not speckled.
        for _ in range(3):
            vote=[]
            for f,tri in zip(self.faces,me.loop_triangles):
                near={n for v in tri.vertices for n in touching[ids[v]]}
                vote.append(sum(self.faces[n].cloth for n in near)>len(near)*.5)
            for f,v in zip(self.faces,vote): f.cloth=v
        self.tree=kdtree.KDTree(len(points))
        for k,p in enumerate(points): self.tree.insert(p,k)
        self.tree.balance()
        self.weights=weights
        self.parts=self.split()
        self.measure()

    def dressed(self,f):
        """Collar or shirt cloth above the neck cut and below the waist cut, told apart by paint."""
        i=self.i
        c=sum((q[0] for q in f.ring),Vector())/3
        r,g,b=f.rgb
        grey=1-min(r,g,b)/max(r,g,b,.01)
        if c.z>neck[i]-.05:
            if i==0: return c.z<1.44 and abs(c.x)<.3 and (b>r or grey<.33)
            if i==1: return c.z<1.445 and (b>r or (grey<.38 and r>.42))
            if i==2: return c.z<1.535 and self.count[f.island]>3000 and grey<.38 and (c.y>0 or abs(c.x)>.085)
            return c.z<1.545 and (b>r or (c.y>.02 and b>r*.90))
        if i==0: return c.z>.87 or (c.z>.77 and (b>r*.95 or (grey<.36 and max(r,g,b)>.5)))
        if i==1: return c.z>1.13 or (c.z>1.04 and r<b*1.7)
        if i==2: return self.high[f.island]>1.1
        return c.z>waist[i]

    def colour(self,p):
        h,w=self.px.shape[:2]
        m=sum((q[1] for q in p),Vector((0,0)))/len(p)
        return self.px[int(m.y*h)%h,int(m.x*w)%w,:3]
    def red(self,p):
        """The painted-on cap of Frat21, strap included."""
        r,g,b=self.colour(p)
        return g<r*.6 or min(r,g,b)>max(r,g,b)*.8

    def hairy(self,f):
        c=sum((q[0] for q in f.ring),Vector())/3
        r,g,b=f.rgb
        return r>g*1.95 and r>.16 and (c.z>1.395 and abs(c.x)>.072 and c.z<1.47 or c.z>1.572)

    def split(self):
        i=self.i
        parts={k:[] for k in ('Skin','Original','Top','Bottom','Shoes')}
        for f in self.faces:
            p=f.ring
            top,bottom=max(v[0].z for v in p),min(v[0].z for v in p)
            reach=max(abs(v[0].x) for v in p)
            if i!=3 and self.high[f.island]<.35:
                parts['Shoes'].append(p); continue
            if i==2 and self.count[f.island]==1670:      # his curls are a separate piece over a real scalp
                parts['Original'].append(p); continue
            if i==1 and self.hairy(f):               # locks that hang below or in front of the hairline
                parts['Original'].append(p); continue
            if top>neck[i] and reach<.35 and self.high[f.island]>neck[i]:
                if f.cloth: parts['Top'].append(clip(p,lambda v:v.z-neck[i]))
                else:
                    head=clip(p,lambda v:v.z-neck[i])
                    if i==2: parts['Skin'].append(head)
                    else:
                        parts['Skin'].append(clip(head,lambda v:-hairline(v,i)))
                        parts['Original'].append(clip(head,lambda v:hairline(v,i)))
                p=clip(p,lambda v:neck[i]-v.z)
                if not p: continue
            if reach>wrist[i]:
                parts['Skin'].append(clip(p,lambda v:abs(v.x)-wrist[i]))
                p=clip(p,lambda v:wrist[i]-abs(v.x))
                if not p: continue
            if i==3:
                parts['Top'].append(clip(p,lambda v:v.z-waist[i]))
                p=clip(p,lambda v:waist[i]-v.z)
                if bottom<.27 and f.rgb[2]*1.35<f.rgb[0] and top<.275:
                    parts['Shoes'].append(p)
                else: parts['Bottom'].append(p)
            else: parts['Top' if f.cloth or top>1.15 else 'Bottom'].append(p)
        return {k:[p for p in v if len(p)>2] for k,v in parts.items()}

    def measure(self):
        i=self.i
        self.neck=outline([p for p in self.parts['Skin'] if max(abs(v[0].x) for v in p)<.3],2,neck[i]+.0004,
                          Vector((0,.012)),Vector((throat[i],throat[i])),inner=True)
        self.cuff={}
        for side in (-1,1):
            self.cuff[side]=outline([p for p in self.parts['Skin'] if p[0][0].x*side>.4],0,side*(wrist[i]+.0004),
                          Vector((arm_y[i],arm_z[i])),Vector((.04,.04)))
        self.hips=outline(self.parts['Bottom'],2,belt[i],Vector((0,.01)),Vector((width[i],depth[i])))
        self.hem=outline(self.parts['Top'],2,waist[i]+.012,Vector((0,.01)),Vector((width[i],depth[i])))

def clip(poly,field):
    """Split polygons exactly at the garment interface, including texture seams."""
    if not poly:return []
    result=[]
    prev=poly[-1]
    d=field(prev[0])
    for v in poly:
        e=field(v[0])
        if (d<0)!=(e<0):
            t=d/(d-e)
            w={k:mix(prev[2].get(k,0),v[2].get(k,0),t) for k in prev[2].keys()|v[2].keys()}
            result.append((prev[0].lerp(v[0],t),prev[1].lerp(v[1],t),w,prev[3].lerp(v[3],t)))
        if e>=0:result.append(v)
        prev,d=v,e
    return result

BINS=72
class Outline:
    """Radius by angle around a centre, in the plane of an opening."""
    def __init__(self,centre,r): self.c,self.r=centre,r
    def at(self,a):
        t=(a/(2*pi)%1)*BINS
        k=int(t)
        return mix(self.r[k%BINS],self.r[(k+1)%BINS],t-k)
def outline(polys,axis,level,centre,default,inner=False):
    other=[k for k in range(3) if k!=axis]
    found=[[] for _ in range(BINS)]
    for p in polys:
        for a,b in zip(p,p[1:]+p[:1]):
            u,v=a[0][axis]-level,b[0][axis]-level
            if (u<0)==(v<0):continue
            for s in (0,.33,.67,1):          # walk the crossed triangle so no angle is skipped
                q=a[0].lerp(b[0],u/(u-v))
                d=Vector((q[other[0]],q[other[1]]))-centre
                if d.length>.0001:
                    found[int(round((atan2(d.y,d.x)/(2*pi)%1)*BINS))%BINS].append(d.length)
                break
    fallback=[1/sqrt((cos(k*2*pi/BINS)/default.x)**2+(sin(k*2*pi/BINS)/default.y)**2) for k in range(BINS)]
    r=[max(f) if f else None for f in found]
    known=[k for k in range(BINS) if r[k]]
    full=[]
    for k in range(BINS):
        if r[k]: full.append(r[k]); continue
        if not known: full.append(fallback[k]); continue
        lo=min(((k-q)%BINS,q) for q in known); hi=min(((q-k)%BINS,q) for q in known)
        line=mix(r[lo[1]],r[hi[1]],lo[0]/(lo[0]+hi[0]))
        gap=min(lo[0],hi[0])
        full.append(mix(line,fallback[k],smooth(gap/6)) if lo[0]+hi[0]>8 else line)
    for _ in range(2):
        full=[(full[k-1]+2*full[k]+full[(k+1)%BINS])/4 for k in range(BINS)]
    return Outline(centre,full)

# Scalp centre and radii
skull = ((-.005,.046,1.550,.105,.136,.135),
         (0,-.012,1.548,.092,.117,.113),
         (0,.026,1.649,.099,.120,.126),
         (0,-.064,1.591,.119,.151,.146))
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

def drape(v,n,part,a,b):
    """Reshape one corner of a borrowed garment from body a to body b. Returns position and how much
    of the skinning should come from the wearer (1 at an opening)."""
    i,j=a.i,b.i
    x,y,z=v
    side=1 if x>=0 else -1
    w=abs(x)
    own=0
    if part=='Shoes':
        return Vector((x+side*(foot[j]-foot[i]),y,z)),0
    if part=='Bottom':
        # Feet stay planted. Trousers widen from the crotch to the wearer's own waist.
        t=(z-ankle[i])/(belt[i]-ankle[i])
        hip=smooth((t-.45)/.55)
        leg=(1,.88,1.04,1.04)
        out=foot[j]*(1-t*.33) if t>0 else foot[j]
        was=foot[i]*(1-t*.33) if t>0 else foot[i]
        nx=side*(w*out/was if w<was else out+(w-was)*leg[j]/leg[i])
        q=Vector((x,y))-a.hips.c
        ang=atan2(q.y,q.x)
        # Whatever is above the measuring line tucks under the shirt.
        over=max(0,z-belt[i])
        # Hips wider than the waistband keep their own extra width; scaling it would balloon.
        ra,rb=a.hips.at(ang),b.hips.at(ang)
        r=q.length*rb/ra if q.length<ra else rb+(q.length-ra)*min(1,sqrt(rb/ra))
        fit=b.hips.c+q.normalized()*r*max(.75,1-3.2*over)
        nz=z if t<=0 else mix(ankle[i],belt[j],min(t,1))+over*.28
        k=hip
        return Vector((mix(nx,fit.x,k),mix(y*mix(1,depth[j]/depth[i],hip*.5),fit.y,k),nz)),smooth((t-.9)/.12)
    t=(z-waist[i])/(neck[i]-waist[i])
    sleeve=smooth((w-.60*shoulder[i])/(wrist[i]*.38))*smooth((z-waist[i])/.15)
    stretch=mix(width[j]/width[i],chest[j]/chest[i],smooth(t*1.65))
    u=(w-shoulder[i])/(wrist[i]-shoulder[i])
    girth=sqrt(width[j]/width[i])
    nx=mix(x*stretch,side*(shoulder[j]+u*(wrist[j]-shoulder[j])),sleeve)
    ny=mix(y*mix(depth[j]/depth[i],sqrt(depth[j]/depth[i]),sat(t)),arm_y[j]+(y-arm_y[i])*girth,sleeve)
    nz=mix(waist[j]+t*(neck[j]-waist[j]),arm_z[j]+(z-arm_z[i])*girth,sleeve)
    p=Vector((nx,ny,nz))
    # Hem: hang just outside the wearer's trousers.
    k=1-smooth((z-waist[i]-.01)/.12)
    if k>0 and w<.4:
        q=Vector((x,y))-a.hem.c
        ang=atan2(q.y,q.x)
        # Cloth on the body follows the wearer; a jacket hanging outside it keeps its own distance.
        ra,rb=a.hem.at(ang),1.045*b.hips.at(ang)
        r=q.length*rb/ra if q.length<ra else rb+(q.length-ra)*min(1,sqrt(rb/ra))
        q=b.hips.c+q.normalized()*r
        p=p.lerp(Vector((q.x,q.y,waist[j]-.022+(z-waist[i]))),k)
        own=max(own,k)
    # Neck: the same opening as the wearer's own throat, collar standing off it in proportion.
    d=z-neck[i]
    if d>-.07 and w<.24:
        q=Vector((x,y))-a.neck.c
        ang=atan2(q.y,q.x)
        ra,rb=a.neck.at(ang),b.neck.at(ang)
        k=(1-smooth(-d/.07))*(1-smooth((q.length/ra-1.5)/1.1))
        q=b.neck.c+q.normalized()*(rb+(q.length-ra)*mix(1,sqrt(rb/ra),.5)+(.0012 if q.length<ra*1.15 else 0))
        p=p.lerp(Vector((q.x,q.y,neck[j]+d)),k)
        own=max(own,k)
    d=w-wrist[i]
    if d>-.06:
        q=Vector((y,z))-a.cuff[side].c
        ang=atan2(q.y,q.x)
        k=1-smooth(-d/.06)
        q=b.cuff[side].c+q*(b.cuff[side].at(ang)*1.008/a.cuff[side].at(ang))
        p=p.lerp(Vector((side*(wrist[j]+d),q.x,q.y)),k)
        own=max(own,k)
    return p,own

def blend_weights(donor,wearer,p,k):
    if k<=.001:return donor
    total={}
    near=wearer.tree.find_n(p,4)
    s=sum(1/(d+.002) for _,_,d in near)
    for _,index,d in near:
        for bone,value in wearer.weights[index].items():
            total[bone]=total.get(bone,0)+value*k/(d+.002)/s
    for bone,value in donor.items(): total[bone]=total.get(bone,0)+value*(1-k)
    return total

def fan_normals(polys):
    """Smooth normals of welded positions."""
    acc={}
    for p in polys:
        n=Vector()
        for k in range(1,len(p)-1): n+=(p[k][0]-p[0][0]).cross(p[k+1][0]-p[0][0])
        for v in p:
            key=tuple(round(c,5) for c in v[0])
            acc[key]=acc.get(key,Vector())+n
    return lambda v:acc[tuple(round(c,5) for c in v)].normalized() if acc[tuple(round(c,5) for c in v)].length>1e-12 else Vector((0,0,1))

def fitted(part,a,b):
    """Garment from body a, worn by b."""
    polys=a.parts[part]
    if a is b:return polys
    result=[]
    for p in polys:
        ring=[]
        for v,uv,w,n in p:
            q,k=drape(v,n,part,a,b)
            if part=='Shoes':ring.append((q,uv,w,n));continue
            ring.append((q,uv,blend_weights(w,b,q,k),n))
        result.append(ring)
    if part=='Shoes':return result
    before,after=fan_normals(polys),fan_normals(result)
    # Carry the painted model's own shading across the reshape.
    out=[]
    for p,r in zip(polys,result):
        out.append([(q,uv,w,(before(v[0]).rotation_difference(after(q))@v[3]).normalized()) for v,(q,uv,w,_) in zip(p,r)])
    return out
