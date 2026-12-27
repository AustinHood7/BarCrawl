"""Modelling kit for the painted world (metres, Unity axes: x right, y up, front +z).
Every face gets its own slightly different tone; colour lives in the vertices, edge wear in their alpha.
Material slots: Painted, PaintedGloss, PaintedGlow (see PaintedLook.cs), or a named slot the generator tints."""
import bpy, bmesh, pathlib, random, math
from math import sin, cos, pi
from mathutils import Vector, Matrix, Euler
ROOT=pathlib.Path(__file__).resolve().parents[2]/'Assets/Resources/CityProps'
C=dict(oxblood='8a2420',red='a3302a',deep='5c1815',cream='e6d2a4',paper='d8bf8a',white='eadfc6',char='423936',iron='38332f',black='211c1a',
 steel='7d7872',tin='9c958a',brass='c0913f',gold='d9ab4a',ochre='cc8a35',copper='a8602f',walnut='5e3721',wood='7d4c2a',oak='a5703c',pine='c08d52',
 teal='22645a',mint='4d9a80',green='3a7040',bottle='2e6b3c',olive='66693a',amber='c06d1c',beer='e09a2b',blue='2f648c',navy='27354f',sky='6fa3b8',
 leather='6f3c24',skin='c97a4d',coral='c65b48',purple='66406b',pink='c9657a',rubber='2a2624',bone='dccba6',rust='9a4a20',stone='8b857a',moss='55632f',leaf='4c6b2f')
def rgb(c):
    if isinstance(c,tuple): return c
    h=C.get(c,c); return tuple(int(h[i:i+2],16)/255 for i in (0,2,4))
def mixc(a,b,t): a,b=rgb(a),rgb(b); return tuple(x+(y-x)*t for x,y in zip(a,b))

class Prop:
    lite=False                                          # plain blocks without bevels or backs, for upper floors
    slim=False                                          # bevels, but no wear ring on the faces
    def __init__(self,name,seed=None):
        self.name=name+('_Lite' if Prop.lite else ''); self.r=random.Random(seed if seed is not None else name); self.bm=bmesh.new()
        self.lay=self.bm.loops.layers.float_color.new('c'); self.slots=[]; self.m=[Matrix()]; self.slot='Painted'; self.tone=.08
    # placement: with p.at((x,y,z),(rx,ry,rz) degrees, scale):
    def at(self,pos=(0,0,0),rot=(0,0,0),s=1):
        p=self
        class T:
            def __enter__(t): 
                S=Matrix.Diagonal((s,s,s,1)) if not isinstance(s,tuple) else Matrix.Diagonal((*s,1))
                p.m.append(p.m[-1]@Matrix.Translation(pos)@Euler([math.radians(a) for a in rot],'YXZ').to_matrix().to_4x4()@S)
            def __exit__(t,*a): p.m.pop()
        return T()
    def using(self,slot):
        p=self
        class T:
            def __enter__(t): t.o=p.slot; p.slot=slot
            def __exit__(t,*a): p.slot=t.o
        return T()
    def mesh(self,c,verts,faces,wear,slot=None,fw=None):
        """verts in local space, faces as index lists, wear per face corner list or per vertex."""
        slot=slot or self.slot
        if slot not in self.slots: self.slots.append(slot)
        M=self.m[-1]; vs=[]
        for v in verts:
            q=M@Vector(v); vs.append(self.bm.verts.new((-q.x,-q.z,q.y)))
        made=[]
        for k,f in enumerate(faces):
            f=[i for j,i in enumerate(f) if i!=f[j-1]]
            if len(f)<3: continue
            try: face=self.bm.faces.new([vs[i] for i in f])
            except ValueError: continue
            face.material_index=self.slots.index(slot); face.smooth=False
            col=rgb(c[k%len(c)] if isinstance(c,list) else c); j=1+self.r.uniform(-self.tone,self.tone); w=1+self.r.uniform(-.02,.02)
            for l,i in zip(face.loops,f):
                l[self.lay]=(min(1,col[0]*j*w),min(1,col[1]*j),min(1,col[2]*j/w),max(0,min(1,wear[i]*(fw[k] if fw else 1))))
            made.append(face)
        bmesh.ops.recalc_face_normals(self.bm,faces=made)
    def box(self,c,pos,size,b=None,rot=(0,0,0),taper=(1,1),ring=None,wear=1,slot=None):
        """Chamfered block. taper = top width / depth against the bottom. ring = how far wear creeps onto the faces."""
        w,h,d=[a/2 for a in size]; lo=min(size)
        if Prop.lite:
            t=lambda x,y,z:(x*(taper[0] if y>0 else 1),y,z*(taper[1] if y>0 else 1))
            V=[t(x*w,y*h,z*d) for z in (-1,1) for x,y in ((-1,-1),(1,-1),(1,1),(-1,1))]
            with self.at(pos,rot): self.mesh(c,V,[[4,5,6,7],[0,1,5,4],[2,3,7,6],[0,3,7,4],[1,2,6,5]],[.25*wear]*8,slot)
            return
        if Prop.slim: ring=0 if ring is None else ring
        b=min(lo*.3,b if b is not None else max(.004,min(.03,lo*.16)))
        ring=(ring if ring is not None else (min(.03,lo*.22) if lo>.045 else 0))
        V=[]; W=[]; F=[]; Q=[]; idx={}
        def pt(x,y,z,we):
            t=(y+h)/(2*h) if h else 0; V.append((x*(1+(taper[0]-1)*t),y,z*(1+(taper[1]-1)*t))); W.append(we*wear); return len(V)-1
        S=(w,h,d)
        for ax in range(3):
            u,v=[a for a in range(3) if a!=ax]
            for s in (-1,1):
                q=[]
                for su,sv in ((-1,-1),(1,-1),(1,1),(-1,1)):
                    p=[0,0,0]; p[ax]=s*S[ax]; p[u]=su*(S[u]-b); p[v]=sv*(S[v]-b); k=pt(*p,1); q.append(k); idx[(ax,s,su,sv)]=k
                if ring:
                    g=[]
                    for su,sv in ((-1,-1),(1,-1),(1,1),(-1,1)):
                        p=[0,0,0]; p[ax]=s*S[ax]; p[u]=su*(S[u]-b-min(ring,S[u]*.4)); p[v]=sv*(S[v]-b-min(ring,S[v]*.4)); g.append(pt(*p,0))
                    F.append(g); Q.append(0)
                    for i in range(4): F.append([q[i],q[(i+1)%4],g[(i+1)%4],g[i]]); Q.append(.8)
                else: F.append(q); Q.append(.4)
        def corner(ax,sx,sy,sz):
            s=(sx,sy,sz); u,v=[a for a in range(3) if a!=ax]; return idx[(ax,s[ax],s[u],s[v])]
        for sx in (-1,1):
            for sy in (-1,1):
                F.append([corner(0,sx,sy,-1),corner(0,sx,sy,1),corner(1,sx,sy,1),corner(1,sx,sy,-1)])
                F.append([corner(0,sx,-1,sy),corner(0,sx,1,sy),corner(2,sx,1,sy),corner(2,sx,-1,sy)])
                F.append([corner(1,-1,sx,sy),corner(1,1,sx,sy),corner(2,1,sx,sy),corner(2,-1,sx,sy)])
                for sz in (-1,1): F.append([corner(0,sx,sy,sz),corner(1,sx,sy,sz),corner(2,sx,sy,sz)])
        with self.at(pos,rot): self.mesh(c,V,F,W,slot,Q+[1]*(len(F)-len(Q)))
    def lathe(self,c,pos,prof,n=12,rot=(0,0,0),wear=.3,slot=None,spin=0,sq=1):
        """prof: (radius, y[, wear]) from bottom to top; closed at both ends. c may be a list, one colour per band."""
        if Prop.lite: n=min(n,5)
        V=[];W=[];F=[];cols=[]; rows=[]
        for p in prof:
            r,y=p[:2]; we=p[2] if len(p)>2 else wear; row=[]
            for i in range(n):
                a=2*pi*(i+.5*0+spin)/n; V.append((r*cos(a),y,r*sin(a)*sq)); W.append(we); row.append(len(V)-1)
            rows.append(row)
        band=c if isinstance(c,list) else [c]*(len(prof)-1)
        F.append(rows[0]); cols.append(band[0])
        for k in range(len(rows)-1):
            for i in range(n): F.append([rows[k][i],rows[k][(i+1)%n],rows[k+1][(i+1)%n],rows[k+1][i]]); cols.append(band[min(k,len(band)-1)])
        F.append(rows[-1]); cols.append(band[-1])
        with self.at(pos,rot): self.mesh(cols,V,F,W,slot)
    def cyl(self,c,pos,r,h,n=12,r2=None,b=None,rot=(0,0,0),slot=None,wear=1,spin=0):
        """Upright drum standing on pos."""
        r2=r if r2 is None else r2; b=b if b is not None else min(.015,r*.2,h*.25); g=min(h*.2,.03)
        self.lathe(c,pos,[(r-b,0,.4*wear),(r,b,wear),(r+(r2-r)*g/h,b+g*.8,0),(r2+(r-r2)*g/h,h-b-g*.8,0),(r2,h-b,wear),(r2-b,h,wear*.7)],n,rot,slot=slot,spin=spin)
    def tube(self,c,pts,r,n=6,slot=None,wear=.35,r2=None,closed=False):
        if Prop.lite: n=min(n,3)
        P=[Vector(p) for p in pts]; V=[];W=[];F=[];rows=[]; up=None; N=len(P)
        for i,p in enumerate(P):
            a=P[i-1] if (i or closed) else p; b=P[(i+1)%N] if (i<N-1 or closed) else p; t=(b-a).normalized()
            if up is None: up=t.orthogonal().normalized()
            up=(up-t*up.dot(t)).normalized(); side=t.cross(up); rr=r if r2 is None else r+(r2-r)*i/(N-1)
            row=[]
            for k in range(n):
                q=2*pi*k/n; V.append(p+(up*cos(q)+side*sin(q))*rr); W.append(wear); row.append(len(V)-1)
            rows.append(row)
        for i in range(N if closed else N-1):
            A,B=rows[i],rows[(i+1)%N]
            for k in range(n): F.append([A[k],A[(k+1)%n],B[(k+1)%n],B[k]])
        if not closed: F+= [rows[0],rows[-1]]
        self.mesh(c,V,F,W,slot)
    def rod(self,c,a,b,r,n=8,slot=None,wear=.35,r2=None): self.tube(c,[a,b],r,n,slot,wear,r2)
    def ring(self,c,pos,R,r,n=16,k=6,rot=(0,0,0),slot=None,wear=.35,arc=(0,360)):
        a0,a1=[math.radians(a) for a in arc]; full=arc==(0,360); m=n if full else n+1
        with self.at(pos,rot): self.tube(c,[(R*cos(a0+(a1-a0)*i/n),0,R*sin(a0+(a1-a0)*i/n)) for i in range(m)],r,k,slot,wear,closed=full)
    def slab(self,c,pts,depth,pos=(0,0,0),rot=(0,0,0),wear=.8,slot=None,b=None):
        """A 2D outline (x,y) pushed out along z, with a chamfer on the front rim."""
        n=len(pts); b=min(depth*.4,.012) if b is None else b
        cx=sum(p[0] for p in pts)/n; cy=sum(p[1] for p in pts)/n
        def inner(p):
            d=Vector((p[0]-cx,p[1]-cy)); L=d.length or 1; return (p[0]-d.x/L*b,p[1]-d.y/L*b)
        V=[(x,y,-depth/2) for x,y in pts]+[(x,y,depth/2-b) for x,y in pts]+[(*inner(p),depth/2) for p in pts]
        W=[.2]*n+[wear]*n+[wear*.6]*n; F=[list(range(n)),list(range(2*n,3*n))]
        for i in range(n):
            j=(i+1)%n; F+=[[i,j,n+j,n+i],[n+i,n+j,2*n+j,2*n+i]]
        with self.at(pos,rot): self.mesh(c,V,F,W,slot,[.3,.3]+[1]*(len(F)-2))
    def ball(self,c,pos,r,n=9,m=6,jit=0,rot=(0,0,0),slot=None,wear=.15,cut=(0,1)):
        if Prop.lite: n,m=5,3
        r=(r,r,r) if not isinstance(r,tuple) else r; V=[];W=[];F=[];rows=[]
        for j in range(m+1):
            t=pi*(cut[0]+(cut[1]-cut[0])*j/m)-pi/2; row=[]
            for i in range(n):
                a=2*pi*(i+(j%2)*.5)/n; k=1+self.r.uniform(-jit,jit)
                V.append((r[0]*cos(t)*cos(a)*k,r[1]*sin(t)*k,r[2]*cos(t)*sin(a)*k)); W.append(wear); row.append(len(V)-1)
            rows.append(row)
        F=[rows[0],rows[-1]]
        for j in range(m):
            for i in range(n):
                A,B=rows[j],rows[j+1]; o=0 if j%2==0 else 1
                F+= [[A[i],A[(i+1)%n],B[(i+o)%n]],[B[(i+o)%n],B[(i+o-1)%n],A[i]]]
        with self.at(pos,rot): self.mesh(c,V,F,W,slot)
    def quad(self,c,pts,slot,uv=None):
        """One plain quad with 0..1 UVs (window glass), counter-clockwise from the front."""
        if slot not in self.slots: self.slots.append(slot)
        M=self.m[-1]; vs=[]
        for v in pts:
            q=M@Vector(v); vs.append(self.bm.verts.new((-q.x,-q.z,q.y)))
        f=self.bm.faces.new(vs[::-1]); f.material_index=self.slots.index(slot)
        u=self.bm.loops.layers.uv.get('UVMap') or self.bm.loops.layers.uv.new('UVMap')
        lay=self.lay=self.bm.loops.layers.float_color['c']
        for l,t in zip(f.loops,(uv or [(0,0),(1,0),(1,1),(0,1)])[::-1]): l[u].uv=t; l[lay]=(1,1,1,0)
    def done(self,folder,limit=9500):
        bm=self.bm; me=bpy.data.meshes.new(self.name)
        if not bm.loops.layers.uv.get('UVMap'): bm.loops.layers.uv.new('UVMap')
        lay=bm.loops.layers.float_color['c']; cols=[c for f in bm.faces for l in f.loops for c in l[lay]]
        bm.to_mesh(me); bm.free()
        for a in list(me.color_attributes): me.color_attributes.remove(a)
        a=me.color_attributes.new('Col','BYTE_COLOR','CORNER'); a.data.foreach_set('color_srgb',cols); me.color_attributes.active_color=a
        for s in self.slots: me.materials.append(bpy.data.materials.get(s) or bpy.data.materials.new(s))
        me.calc_loop_triangles(); n=len(me.loop_triangles); assert 0<n<limit,(self.name,n)
        o=bpy.data.objects.new(self.name,me); bpy.context.collection.objects.link(o)
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active=o
        out=ROOT/folder; out.mkdir(exist_ok=True)
        bpy.ops.export_scene.fbx(filepath=str(out/(self.name+'.fbx')),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',
            apply_scale_options='FBX_SCALE_ALL',bake_space_transform=True,bake_anim=False,path_mode='STRIP',mesh_smooth_type='FACE',colors_type='SRGB')
        xs=[v.co for v in me.vertices]
        print('%-22s %5d tris  x %.2f:%.2f  y %.2f:%.2f  z %.2f:%.2f  %s'%(self.name,n,-max(v.x for v in xs),-min(v.x for v in xs),min(v.z for v in xs),max(v.z for v in xs),-max(v.y for v in xs),-min(v.y for v in xs),' '.join(self.slots)))
        o.location.x=-len(bpy.context.scene.objects)*2.2
def start():
    assert bpy.app.background
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.context.preferences.filepaths.save_version=0
def finish(blend): bpy.ops.wm.save_as_mainfile(filepath=str(pathlib.Path(__file__).resolve().parent/blend))
