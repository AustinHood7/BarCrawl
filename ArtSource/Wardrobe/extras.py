"""Hair, hats, glasses and neckwear, modelled around the measured head or shirt they sit on.

UV sentinels read by PaintedCloth.shader: u = -0.08 is hair paint, u = -1.5 is hat paint, both shaded by v.
Other pieces sample the pigment strip: u = (pigment + .5) / PIGMENTS, v = shade.
"""
from fit import *
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

INK,GOLD,CREAM,WINE,WOOL,LENS,STITCH=range(7)
PIGMENTS=7
HAIR,HAT=-1,-2
def paint(p): return -.08 if p==HAIR else -1.5 if p==HAT else (p+.5)/PIGMENTS
HEAD={'Head':1}

def tree(polys):
    pts=[];tri=[]
    for p in polys:
        k=len(pts); pts+=[v[0] for v in p]
        tri+=[(k,k+a,k+a+1) for a in range(1,len(p)-1)]
    return BVHTree.FromPolygons(pts,tri)

def noise(a,b,seed=0):
    """Soft value noise for brush marks."""
    def h(x,y): return (sin(x*127.1+y*311.7+seed*74.7)*43758.5453)%1
    i,j=math.floor(a),math.floor(b); u,v=smooth(a-i),smooth(b-j)
    return mix(mix(h(i,j),h(i+1,j),u),mix(h(i,j+1),h(i+1,j+1),u),v)

def grid(rows,colour,weights=HEAD,loop=True,flip=False,out=None):
    """rows[r][c] = (point, shade). colour(r,c) = pigment of a quad. Smooth normals, one shading group."""
    nr,nc=len(rows),len(rows[0])
    wrap=lambda c:c%nc if loop else c
    normal=[[Vector() for _ in range(nc)] for _ in rows]
    quads=[]
    for r in range(nr-1):
        for c in range(nc if loop else nc-1):
            ids=[(r,c),(r,wrap(c+1)),(r+1,wrap(c+1)),(r+1,c)]
            if flip: ids.reverse()
            a,b,d,e=[rows[y][x][0] for y,x in ids]
            n=(d-a).cross(e-b)
            for y,x in ids: normal[y][x]+=n
            quads.append((ids,colour(r,c)))
    # Weld coincident points such as the tip of a crown.
    merged={}
    for r in range(nr):
        for c in range(nc):
            key=tuple(round(v,5) for v in rows[r][c][0]); merged[key]=merged.get(key,Vector())+normal[r][c]
    result=[]
    for ids,pigment in quads:
        ring=[]
        for y,x in ids:
            p,shade=rows[y][x]
            n=merged[tuple(round(v,5) for v in p)]
            w=weights(p) if callable(weights) else weights
            ring.append((p,Vector((paint(pigment),shade)),w,n.normalized() if n.length>1e-12 else Vector((0,0,1))))
        result.append(ring)
    return result if out is None else out.extend(result)

def tube(path,radius,pigment,shade,sides=8,flat=1.0,normal=None,weights=HEAD,caps=True):
    """Swept tube. radius, shade: function of t. flat squashes it along the outward normal."""
    n=len(path)
    rows=[]
    side=None
    for k,p in enumerate(path):
        t=k/(n-1)
        d=(path[min(k+1,n-1)]-path[max(k-1,0)]).normalized()
        up=normal(k) if normal else (side.cross(d) if side else (Vector((0,0,1)) if abs(d.z)<.9 else Vector((0,1,0))))
        a=d.cross(up)
        a=a.normalized() if a.length>1e-6 else d.orthogonal().normalized()
        up=a.cross(d).normalized(); side=a
        r=radius(t)
        rows.append([(p+a*(r*cos(q*2*pi/sides))+up*(r*flat*sin(q*2*pi/sides)),shade(t)*(1+.10*sin(q*2*pi/sides))) for q in range(sides)])
    if caps:
        rows.insert(0,[(path[0],shade(0))]*sides); rows.append([(path[-1],shade(1))]*sides)
    return grid(rows,lambda r,c:pigment,weights,flip=True)

def spline(points,n):
    q=[points[0]*2-points[1]]+points+[points[-1]*2-points[-2]]
    out=[]
    for k in range(n):
        s=k/(n-1)*(len(points)-1); i=min(int(s),len(points)-2); t=s-i
        a,b,c,d=q[i:i+4]
        out.append(.5*((2*b)+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t*t*t))
    return out

# ───────────── scalp ─────────────

def radius(j,d):
    x,y,z,rx,ry,rz=skull[j]
    return 1/sqrt((d.x/rx)**2+(d.y/ry)**2+(d.z/rz)**2)
def flatten(polys,j,limit=None,recolour=None):
    """Press the painted hair onto the scalp. Its border stays put, so it still closes the head."""
    c=Vector(skull[j][:3])
    out=[]
    for p in polys:
        ring=[]
        for v,uv,w,n in p:
            d=v-c; r=d.length; u=d/r
            most=radius(j,u)*1.02+(limit(v) if limit else 0)
            edge=1 if limit and limit(v)==0 else smooth(hairline(v,j)/.012)      # nothing sticks out inside a hat
            q=c+u*mix(r,min(r,most),edge)
            press=smooth((r-most)/.012)*edge
            sx=Vector((u.x/skull[j][3]**2,u.y/skull[j][4]**2,u.z/skull[j][5]**2)).normalized()
            ring.append((q,uv,w,n.lerp(sx,press).normalized()))
        # A lock whose root was cut away would hang in the air.
        painted=recolour and recolour(p)
        if (not limit or painted) and len(ring)>2:
            m=sum((q[0] for q in ring),Vector())/len(ring)-c
            if m.length>radius(j,m.normalized())*1.13 and (painted or j==1 and m.z<-.05): continue
        if painted: ring=[(q,Vector((-.08,.50+.46*noise(atan2(q.x-c.x,c.y-q.y)*11,q.z*9,3))),w,n) for q,uv,w,n in ring]
        out.append(ring)
    return out

class Head:
    """Scalp of the wearer with short hair, and rays onto it."""
    def __init__(self,b):
        self.b,self.j=b,b.i
        self.c=Vector(skull[self.j][:3])
        self.skin=[p for p in b.parts['Skin'] if abs(p[0][0].x)<.3]
        original=b.parts['Original']
        self.crop=[] if self.j==2 else flatten(original,self.j,recolour=(lambda p:True) if self.j==0 else None)
        self.tree=tree(self.skin+self.crop)
    def at(self,az,el,lift=0):
        """az 0 = front, 90 = the wearer's left. el 0 = level with the middle of the skull."""
        a,e=math.radians(az),math.radians(el)
        d=Vector((sin(a)*cos(e),-cos(a)*cos(e),sin(e)))
        hit,_,_,_=self.tree.ray_cast(self.c+d*.4,-d,.4)
        r=(hit-self.c).length if hit else radius(self.j,d)
        r=min(r,radius(self.j,d)*1.12)
        return self.c+d*(r+lift)
    def out(self,p): return (p-self.c).normalized()

def shell(h,line,lift=.005,shade=.62):
    """Thin combed layer down to a hairline(az) elevation."""
    rows=[]
    for r in range(15):
        row=[]
        for k in range(48):
            az=k*7.5
            el=mix(90,line(az),r/14)
            row.append((h.at(az,el,lift*(1 if r<14 else -.6)),shade*(1.12-.35*r/14)*(.88+.22*noise(az*.16,el*.03,5))))
        rows.append(row)
    return grid(rows,lambda r,c:HAIR,flip=True)

def lock(h,keys,size,shade=1,flat=.55,n=12,seed=0,tip=.12):
    """A painted lock along (az, el, lift) keys."""
    path=spline([h.at(*k) for k in keys],n)
    return tube(path,lambda t:size*(mix(.62,1,smooth(t*3)) if t<.33 else mix(1,tip,((t-.33)/.67)**1.7)),HAIR,
                lambda t:shade*(.60+.50*t)*(.9+.2*noise(t*5,seed,2)),flat=flat,normal=lambda k:h.out(path[k]))

def under(h):
    """What short hair needs beneath a style: the wearer's own crop, plus a top layer over bald scalp."""
    if h.j==3: return h.crop+shell(h,lambda az:mix(46,8,smooth((min(az,360-az)-40)/70)))
    if h.j==2: return shell(h,lambda az:mix(41,21,smooth((min(az,360-az)-30)/60)))
    return list(h.crop)

def style(h,name):
    out=under(h) if name!='Crop' else list(h.crop)
    R=lambda k,s=0:noise(k*3.7+.5,s*5.3+.5,s)*2-1
    top=33 if h.j==2 else 10            # keep a faded side faded
    if name=='Crop' and h.j==2: return shell(h,lambda az:mix(41,21,smooth((min(az,360-az)-30)/60)),.003,.5)
    if name in ('Quiff','Knot','Ponytail'):
        # Combed back sides.
        for s in (-1,1):
            for k in range(7):
                el=mix(top+4,64,k/6)
                out+=lock(h,[(s*mix(62,34,k/6),el,.002),(s*98,el+3+3*R(k,1),.007),(s*mix(146,165,k/6),el-(4 if h.j!=2 else 0),.004)],.018,.88+.12*R(k,2),.24,seed=k)
    if name=='Quiff':
        for row,(el,lift,back) in enumerate(((50,.020,80),(57,.027,94),(65,.030,108),(74,.026,124))):
            for k in range(8-row):
                u=(k-(7-row)/2)/((7-row)/2)
                az=u*42
                out+=lock(h,[(az,el,.001),(az*.8+7,el+13,lift+.010*R(k,row)),(az*.5+14,back-8,lift*1.05),(180-az*.6,min(86,172-back),.004)],
                          .025-.002*abs(u),1.0+.10*R(k,row+4)-.08*row,.55,seed=k+row*9,n=14)
    if name=='Knot' or name=='Ponytail':
        for k in range(8):
            u=(k-3.5)/3.5
            out+=lock(h,[(u*46,50+3*R(k),.002),(u*42,68,.012),(180,88 if name=='Knot' else 74,.010)],.019,.95+.1*R(k,3),.45,seed=k)
        for s in (-1,1):
            out+=lock(h,[(s*40,50,.003),(s*58,30,.016),(s*(66 if h.j!=2 else 60),4 if h.j!=2 else 24,.010)],.008,1.05,.6,seed=s+3)
        tie=h.at(180,86 if name=='Knot' else 58,.012 if name=='Knot' else .010)
        axis=(tie-h.c).normalized()
        if name=='Knot':
            c=tie+axis*.026
            for k in range(9):
                a0=k*40; path=[]
                for q in range(11):
                    a=math.radians(a0+q*17); e=mix(-1.1,1.35,q/10)
                    u=axis.orthogonal().normalized(); v=axis.cross(u)
                    path.append(c+(u*cos(a)+v*sin(a))*(.030*cos(e))+axis*(.029*sin(e)))
                out+=tube(path,lambda t:.0135*(1-.55*abs(2*t-1)**3),HAIR,lambda t,k=k:(.72+.36*t)*(.92+.16*noise(k,t*3)),flat=.7,normal=lambda q,path=path,c=c:(path[q]-c).normalized())
        else:
            for k in range(7):
                a=k*2*pi/7
                off=Vector((cos(a)*.017,sin(a)*.010,0))
                end=tie+Vector((.012*cos(a*2)+off.x*1.5,.055+off.y,-.20-.03*R(k,4)))
                path=spline([tie-axis*.006,tie+Vector((off.x,.045+off.y,.008)),tie+Vector((off.x*1.9,.076+off.y*1.4,-.085)),end],14)
                out+=tube(path,lambda t:.0165*(mix(.5,1,smooth(t*4)) if t<.25 else mix(1,.10,((t-.25)/.75)**2.2)),HAIR,lambda t,k=k:(.66+.42*t)*(.92+.16*noise(k,t*3)),flat=.8)
        ring=[tie+axis*(.002 if name=='Knot' else .014)+(axis.orthogonal().normalized()*cos(q*pi/8)+axis.cross(axis.orthogonal().normalized())*sin(q*pi/8))*.019 for q in range(17)]
        out+=tube(ring,lambda t:.006,WINE,lambda t:.9,caps=False)
    if name=='Hawk':
        for k in range(17):
            u=k/16
            az,el=(0,mix(50,90,u/.42)) if u<.42 else (180,mix(90,2 if h.j!=2 else 34,(u-.42)/.58))
            high=.092*(1-.55*abs(u-.36)**1.2)
            for s in (-1,1):
                base=h.at(az,el,-.002)+Vector((s*.004,0,0))
                d=h.out(base); lean=Vector((s*.04+.07*R(k,s+2),.30,.10))
                path=spline([base,base+d*high*.5+Vector((s*.004,0,0)),base+(d+lean*.55).normalized()*high*(1+.13*R(k,s+5))],10)
                out+=tube(path,lambda t:.0165*mix(1,.10,t**1.5),HAIR,lambda t,k=k:.58+.56*t+.06*R(k,7),flat=.62,normal=lambda q:Vector((1,0,0)))
    if name=='Curls':
        k=0
        low=top+6 if h.j==2 else -22
        for ring,el in enumerate((88,66,46,27,8,-10,-26)):
            if el<low: continue
            count=max(1,int(15*cos(math.radians(el))*1.35))
            for q in range(count):
                az=(q+.5*(ring%2))*360/count
                front=min(az%360,360-az%360)
                if el<44 and front<(62 if el>20 else 80): continue
                k+=1
                p=h.at(az,el,.004); d=h.out(p)
                a=d.orthogonal().normalized(); b=d.cross(a)
                turn=R(k,1)*3; path=[]
                for s in range(13):
                    t=s/12; ang=turn+t*6.6
                    path.append(p+d*(.004+.030*t+.006*R(k,2))+(a*cos(ang)+b*sin(ang))*(.021*(1-.45*t)))
                out+=tube(path,lambda t:.0125*(mix(.6,1,smooth(t*3)) if t<.3 else mix(1,.35,(t-.3)/.7)),HAIR,lambda t,k=k:(.60+.46*t)*(1+.09*R(k,6)),sides=7)
    return out

def borrowed(h,donor):
    """Real hair from another model, carried over by its height above the scalp."""
    i,j=donor.i,h.j
    ci,cj=Vector(skull[i][:3]),h.c
    # The donor's paint covers the whole hairstyle, so the short hair below it uses plain hair colour.
    out=[[(p,Vector((-.08,.55+.25*noise(p.x*50,p.z*22,3))) if uv.x>=-.05 else uv,w,n) for p,uv,w,n in ring] for ring in under(h)]
    def keep(p):
        if i==2: return 1
        return max(p.z-1.586,abs(p.x)-.085,p.y+.02)
    source_tree=tree([p for p in donor.parts['Skin'] if abs(p[0][0].x)<.3]) if i==2 else None
    for p in donor.parts['Original']:
        ring=clip(p,keep)
        if len(ring)<3: continue
        face=[]
        for v,uv,w,n in ring:
            d=v-ci
            u=Vector((d.x/skull[i][3]*skull[j][3],d.y/skull[i][4]*skull[j][4],d.z/skull[i][5]*skull[j][5])).normalized()
            base=radius(i,d.normalized())
            lift=d.length-base
            if i==2: lift-=.004
            a=math.degrees(atan2(u.x,-u.y)); e=math.degrees(math.asin(max(-1,min(1,u.z))))
            q=h.at(a,e,max(-.004,lift*1.0+.004))
            face.append((q,uv,HEAD,n))
        out.append(face)
    return out

# ───────────── hats ─────────────

RISE=18
class Band:
    """Tilted plane above the brows and ears, with everything on the head measured around it."""
    # Low on the brow, dipping toward the nape and just clearing the ears.
    front=(1.603,1.584,1.694,1.643); tilt=(.20,.20,.17,.16)
    def __init__(self,h):
        j=h.j; self.h=h
        c=h.c; tilt=self.tilt[j]
        self.up=Vector((0,sin(tilt),cos(tilt)))
        self.back=Vector((0,cos(tilt),-sin(tilt)))
        f=Vector((c.x,c.y-skull[j][4],self.front[j]))
        self.o=f+self.back*(skull[j][4]*1.0)
        self.o.x=c.x
        # Wearer's own hair, pressed flat under the hat and falling loose below it.
        def loose(v):
            # A fringe lies flat on the forehead so a peak can pass over it.
            return min(.055,max(0,-self.level(v)-.013)*mix(.30,1.15,smooth((v.y-c.y+.085)/.05)))
        own=h.b.parts['Original']
        if j==2: self.hair=[]
        else:
            # Press Frat21's own cap away entirely and paint it as hair.
            wild=[p for p in own if j or not h.b.red(p)]
            self.hair=flatten(wild,j,loose)
            if j==0:
                self.hair+=flatten([p for p in own if h.b.red(p)],j,recolour=lambda p:True)
                # The tip of the cap's bill is an island of its own and would hang beside the ear.
                self.hair=[p for p in self.hair if (sum((v[0] for v in p),Vector())/len(p)-c).length<.20]
        # Whatever the hat hides is not drawn at all, so nothing can poke through it.
        self.hair=[p for p in self.hair if min(self.level(v[0]) for v in p)<.010]
        x,y,z,rx,ry,rz=skull[j]
        ball_=[[Vector((x+1.012*rx*cos(a*pi/16)*cos(e*pi/24),y+1.012*ry*sin(a*pi/16)*cos(e*pi/24),z+1.012*rz*sin(e*pi/24))) for a in range(33)] for e in range(-3,13)]
        scalp_=[[(q,None,None,None) for q in (g[a],g[a+1],k[a+1],k[a])] for g,k in zip(ball_,ball_[1:]) for a in range(32)]
        self.samples=[]
        for p in h.skin+scalp_:
            pts=[v[0] for v in p]; m=sum(pts,Vector())/len(pts)
            for q in pts+[m]+[(m+v)/2 for v in pts]:
                l=self.level(q); d=q-c
                # An ear tucks under the hat instead of widening it.
                if l>-.03 and d.length<radius(j,d.normalized())*(1.14 if l<.012 else 1.4): self.samples.append((l,*self.polar(q)))
        self.top=max(s[0] for s in self.samples)
        # The head itself, as a radius for every direction above the band, slightly smoothed like stretched cloth.
        solid=tree(h.skin+scalp_)
        self.dome=[]
        for e in range(RISE+1):
            row=[]
            for k in range(BINS):
                a_=k*2*pi/BINS; e_=e/RISE*pi/2
                d=(Vector((1,0,0))*cos(a_)+self.back*sin(a_))*cos(e_)+self.up*sin(e_)
                hit,_,_,_=solid.ray_cast(self.o+d*.4,-d,.4)
                r=(hit-self.o).length if hit else skull[j][3]
                w=self.o+d*r-c; most=radius(j,w.normalized())*(1.10 if e==0 else 1.35)
                row.append(min(r,r*most/w.length))
            self.dome.append(row)
        # Cloth spans from bump to bump.
        near=lambda e,k:max(self.dome[y][(k+q)%BINS] for y in range(max(0,e-1),min(RISE,e+1)+1) for q in (-1,0,1))
        raw=[[near(e,k) for k in range(BINS)] for e in range(RISE+1)]
        self.dome=[list(r) for r in raw]
        for q in range(7):
            old=self.dome
            peak=sum(old[RISE])/BINS
            self.dome=[[max(raw[e][k]*(1 if q<6 else .997),(2*old[e][k]+old[e][k-1]+old[e][(k+1)%BINS]+old[max(0,e-1)][k]+(old[e+1][k] if e<RISE else peak))/6) for k in range(BINS)] for e in range(RISE+1)]
        # An egg-shaped skull still wants a round crown.
        height=sum(self.dome[RISE])/BINS
        for e in range(RISE+1):
            for k in range(BINS):
                t=e/RISE*pi/2
                self.dome[e][k]=max(self.dome[e][k],.985/sqrt((cos(t)/self.dome[0][k])**2+(sin(t)/height)**2))
        r=[0]*BINS
        for l,a,d in self.samples:
            if -.004<l<.030:
                k=int(round((a/(2*pi)%1)*BINS))%BINS
                r[k]=max(r[k],d)
        for k in range(BINS):
            if not r[k]: r[k]=max(r[k-1],r[(k+1)%BINS])
        full=list(r)
        for _ in range(8): full=[max(r[k]*.995,(full[k-1]+2*full[k]+full[(k+1)%BINS])/4) for k in range(BINS)]
        self.r=Outline(None,[v+.002 for v in full])
    def scalp(self,a,e,off=0):
        """Point over the head: a around, e from 0 at the band to 1 at the crown, off = cloth thickness."""
        x=(a/(2*pi)%1)*BINS; k=int(x)%BINS; f=x-int(x); y=sat(e)*RISE; q=min(int(y),RISE-1); g=y-q
        r=mix(mix(self.dome[q][k],self.dome[q][(k+1)%BINS],f),mix(self.dome[q+1][k],self.dome[q+1][(k+1)%BINS],f),g)
        t=sat(e)*pi/2
        return self.o+((Vector((1,0,0))*cos(a)+self.back*sin(a))*cos(t)+self.up*sin(t))*(r+off)
    def level(self,p): return (p-self.o).dot(self.up)
    def polar(self,p):
        q=p-self.o; x,y=q.x,q.dot(self.back)
        return atan2(y,x),math.hypot(x,y)
    def point(self,a,r,l): return self.o+Vector((1,0,0))*(r*cos(a))+self.back*(r*sin(a))+self.up*l
    def crown(self,profile,extra=0):
        """Height of a stiff crown and the girth at which the head fits inside crown(profile)."""
        tall,wide=self.top+.007+extra,1.0
        for l,a,d in self.samples:
            if 0<l<tall*.93: wide=max(wide,(d+.002)/(self.r.at(a)*profile(l/tall)))
        return tall,min(wide,1.16)

STEPS=96
def ringrow(b,l,r,shade,wave=lambda a:0):
    return [(b.point(a,r(a),l(a) if callable(l) else l),shade(a) if callable(shade) else shade) for a in (k*2*pi/STEPS for k in range(STEPS))]

def dome(t,n=2.6): return max(0,1-t**n)**(1/n)

def beanie(b):
    """Knitted, pulled down over the head with a little slack at the back of the crown."""
    rows=[]; rib=lambda a:cos(a*32)
    ring=lambda e,off,shade:[(b.scalp(a,e,off(a) if callable(off) else off),shade(a) if callable(shade) else shade) for a in (k*2*pi/STEPS for k in range(STEPS))]
    edge=lambda a,l,off:b.scalp(a,0,off)+b.up*l
    # Rolled cuff: a soft fold hugging the forehead.
    for q in range(9):
        t=q/8; l=mix(-.013,.030,(1-cos(pi*t))/2); g=.0025+.0085*sin(pi*t)**.6
        rows.append([(edge(a,l,g+(.0014*rib(a) if 0<q<8 else 0)) if l<0 else b.scalp(a,l/.155,g+(.0014*rib(a) if 0<q<8 else 0)),(.80+.20*rib(a))*mix(.72,1.02,t)) for a in (k*2*pi/STEPS for k in range(STEPS))])
    for q in range(1,17):
        e=mix(.20,1,q/16)
        slack=lambda a,e=e:.0045+.009*smooth((e-.3)/.4)*(1-.75*smooth((e-.7)/.3))*(.6+.4*max(0,sin(a)))+.0010*rib(a)*(1-e)
        rows.append(ring(e,slack,lambda a,e=e,q=q:(.62 if q==1 else (.80+.13*rib(a)*(1-e)+.12*e))*(.93+.14*noise(a*4,e*6,1))))
    top=sum((p for p,_ in rows[-1]),Vector())/STEPS
    rows[-1]=[(top,s) for _,s in rows[-1]]
    out=grid(rows,lambda r,c:HAT)
    a0=-pi/2+.42
    tag=[[(b.scalp(a0+x*.13,z,.0125),.95) for x in (0,.5,1)] for z in (.03,.14)]
    return out+grid(tag,lambda r,c:GOLD,loop=False)+grid(tag,lambda r,c:GOLD,loop=False,flip=True)

def lip(b,rows_top,cols):
    return grid(rows_top,lambda r,c:cols[r+1])

def bucket(b):
    fit=lambda t:mix(1.0,.90,t) if t<.84 else .916*dome((t-.84)/.16,2.3)
    tall,wide=b.crown(fit)
    R=lambda a:b.r.at(a)*wide
    rows=[];cols=[]
    def add(l,r,s,c): rows.append(ringrow(b,l,r,s)); cols.append(c)
    flop=lambda a:.006*sin(3*a+1)+.004*sin(5*a)
    inner,outer=0,.050
    add(.004,lambda a:R(a)-.001,.5,INK)
    for q in range(1,6):            # underside
        t=q/5; add(lambda a,t=t:-.004-.034*t**1.2+flop(a)*t-.0022,lambda a,t=t:R(a)+outer*t,.62+.1*t,HAT)
    for q in range(5,-1,-1):        # upper side with rows of stitching
        t=q/5; add(lambda a,t=t:-.002-.034*t**1.2+flop(a)*t+.0015,lambda a,t=t:R(a)+.002+outer*t,lambda a,q=q:(.98 if q%2 else .84)*(.92+.15*noise(a*5,q,4)),HAT)
    for l,g,s,c in ((.006,.0045,.80,INK),(.028,.0045,.95,INK),(.0285,.002,.7,HAT)): add(l,lambda a,g=g,l=l:R(a)*fit(l/tall)+g,s,c)
    for q in range(1,15):
        t=mix(.030/tall,1,q/14)
        add(tall*t,lambda a,t=t:R(a)*fit(t)+.002*(1-t),lambda a,t=t:(.84+.15*t+(.12 if .77<t<.84 else 0))*(.92+.16*noise(a*4,t*5,2)),HAT)
    return lip(b,rows,cols)

def cap(b,backwards=False):
    """Six panels lying on the head. Only the two front ones stand up a little."""
    face=pi/2 if backwards else -pi/2
    panel=lambda a:abs(((a-face)/(pi/3)+.5)%1-.5)*2      # 0 on a panel centre, 1 on a seam
    away=lambda a:abs((a-face+pi)%(2*pi)-pi)
    def shell(a,e):
        stand=.010*math.exp(-(away(a)/.75)**2)*smooth(e/.18)*(1-smooth((e-.42)/.5))
        return .0035+stand-.0012*smooth((panel(a)-.86)/.14)*(1-e)
    turn=[k*2*pi/STEPS for k in range(STEPS)]
    rows=[[(b.scalp(a,0,.0005)-b.up*.004,.5) for a in turn]]
    rows.append([(b.scalp(a,0,.0035)-b.up*.006,.80) for a in turn])
    for q in range(19):
        e=q/18
        rows.append([(b.scalp(a,e,shell(a,e)),(.86+.16*e)*(1-.28*smooth((panel(a)-.88)/.12))*(.92+.16*noise(a*3.5,e*4,7))*(.86 if e<.09 else 1)) for a in turn])
    top=sum((p for p,_ in rows[-1]),Vector())/STEPS
    rows[-1]=[(top,s) for _,s in rows[-1]]
    out=grid(rows,lambda r,c:HAT)
    out+=ball(top+b.up*.001,.0085,.0045,HAT,1.05,b.up)
    # Bill: a curved plate, thick enough to read from below.
    arc=.98; fwd=(b.back if backwards else -b.back)
    def bill(u,v,under):
        a=face+u*arc
        base=b.scalp(a,0,.001)-b.up*.004
        reach=.074*(1-abs(u)**2.6)**.55 if abs(u)<1 else 0
        droop=.024*u*u*v+.013*v*v
        return base+fwd*(reach*v)-b.up*(droop+(.0036 if under else 0))
    for under in (False,True):
        rows=[[(bill(u/8,v/6,under),(.62+.05*v if under else .90+.13*(v%2)*.6)*(.94+.1*noise(u,v,3))) for u in range(-8,9)] for v in range(7)]
        out+=grid(rows,lambda r,c:HAT,loop=False,flip=not under)
    edge=[bill(u/12,1,False)-b.up*.0018 for u in range(-12,13)]
    out+=tube(edge,lambda t:.0024,HAT,lambda t:.78,sides=6)
    if not backwards:
        patch=[[(b.scalp(face+u*.27,e,shell(face+u*.27,e)+.0016),.96-.05*abs(u)) for u in (-1,-.5,0,.5,1)] for e in (.14,.21,.28,.35,.41)]
        out+=grid(patch,lambda r,c:CREAM,loop=False)
        mark=[[(b.scalp(face+u*.15,e,shell(face+u*.15,e)+.0026),.9) for u in (-1,-.3,.3,1)] for e in (.21,.275,.34)]
        out+=grid(mark,lambda r,c:WINE,loop=False)
    return out

def ball(c,r,hgt,pigment,shade,up=Vector((0,0,1)),weights=HEAD):
    x=up.orthogonal().normalized(); y=up.cross(x)
    rows=[]
    for q in range(7):
        e=-pi/2+pi*q/6
        rows.append([(c+(x*cos(a*pi/6)+y*sin(a*pi/6))*(r*cos(e))+up*(hgt*sin(e)),shade*(.85+.15*sin(e))) for a in range(12)])
    return grid(rows,lambda r,c:pigment,weights)

def cowboy(b):
    fit=lambda t:mix(1.0,.91,t) if t<.80 else .928*dome((t-.80)/.20,2.4)
    tall,wide=b.crown(fit,.022)
    R=lambda a:b.r.at(a)*wide
    def curl(a): return .048*abs(cos(a))**2.4-.012*abs(sin(a))**3
    rows=[];cols=[]
    def add(l,r,s,c): rows.append(ringrow(b,l,r,s)); cols.append(c)
    wide_brim=lambda a:.074+.016*abs(sin(a))**2
    add(.004,lambda a:R(a)-.001,.5,INK)
    for q in range(1,8):
        t=q/7; add(lambda a,t=t:-.004+curl(a)*t**1.7-.002,lambda a,t=t:R(a)+wide_brim(a)*t,.60+.1*t,HAT)
    for q in range(7,-1,-1):
        t=q/7; add(lambda a,t=t:-.002+curl(a)*t**1.7+.002,lambda a,t=t:R(a)+.002+wide_brim(a)*t,lambda a,t=t:(.98 if t>.93 else .80+.12*t)*(.92+.16*noise(a*5,t*4,4)),HAT)
    for l,g,s,c in ((.004,.005,.85,INK),(.024,.005,1,INK),(.0245,.002,.7,HAT)): add(l,lambda a,g=g,l=l:R(a)*fit(l/tall)+g,s,c)
    clear=[]
    for q in range(1,17):
        t=mix(.026/tall,1,q/16)
        def pinch(a,t=t):
            f=max(0,-sin(a)); return 1-.16*smooth((t-.45)/.5)*smooth((abs(cos(a))-.25)/.4)*smooth((f-.15)/.5)
        add(lambda a,t=t:tall*t,lambda a,t=t,p=pinch:R(a)*fit(t)*p(a)+.002*(1-t),lambda a,t=t:(.82+.18*t)*(.92+.16*noise(a*4,t*5,2)),HAT)
    # Crease along the top, kept above the head.
    for row in rows[-7:]:
        for k,(p,s) in enumerate(row):
            a,d=b.polar(p); x=d*cos(a)
            dip=min(.026,max(0,b.level(p)-b.top-.006))*math.exp(-(x/.030)**2)
            row[k]=(p-b.up*dip,s*(1-.30*math.exp(-(x/.022)**2)*smooth((b.level(p)/tall-.8)/.15)))
    out=lip(b,rows,cols)
    a0=0.35
    return out+ball(b.point(a0,R(a0)+.006,.014),.009,.009,GOLD,1)

def cone(b):
    """A borrowed traffic cone."""
    top,span=.31,1.0
    r0=max(b.r.r)
    # Lower the cone until the head just touches the inside.
    lift=0
    for l,a,d in b.samples:
        if l>0: lift=max(lift,l-(1-(d+.004)/(r0+.018))*top)
    base=max(.012,lift*.75)
    r0+=.018+max(0,(lift-base))/top*r0
    rr=lambda l:r0*(1-(l-base)/top*.93)
    rows=[];cols=[]
    levels=[(0,HAT),(.085,HAT),(.09,CREAM),(.165,CREAM),(.17,HAT),(.24,HAT),(.285,HAT),(.303,HAT)]
    for l,c in levels:
        rows.append(ringrow(b,base+l,lambda a,l=l:rr(base+l),lambda a,l=l:(.86+.3*l)*(.90+.18*noise(a*3,l*20,6)))); cols.append(c)
    rows.append(ringrow(b,base+.308,lambda a:.004,1)); cols.append(HAT)
    out=lip(b,rows,cols)
    w=r0+.022
    def plate(a):
        c,s=abs(cos(a+pi/4)),abs(sin(a+pi/4)); return w/max(c,s)**.86
    edge=[(base-.001,lambda a:r0-.004,.45),(base-.014,lambda a:r0-.004,.45),(base-.014,plate,.6),(base+.000,lambda a:plate(a)+.002,.85),(base+.006,lambda a:plate(a)-.005,1.0),(base+.007,lambda a:r0-.001,.75)]
    return out+grid([ringrow(b,l,r,s) for l,r,s in edge],lambda r,c:HAT)

HATS=(('Beanie',beanie),('Bucket',bucket),('Cap',cap),('Backwards',lambda b:cap(b,True)),('Cowboy',cowboy),('Cone',cone))

# ───────────── glasses ─────────────

GAP=(.041,.033,.042,.047); MID=(.006,0,0,0); SLOPE=(-.070,0,0,0)
def glasses(h,kind):
    j=h.j; gap,cx,slope=GAP[j],MID[j],SLOPE[j]
    solid=tree(h.skin+h.crop+[p for p in h.b.parts['Skin'] if abs(p[0][0].x)<.2])
    def front(x,z):
        hit,_,_,_=solid.ray_cast(Vector((x,-.5,z)),Vector((0,1,0)),.8)
        return hit.y if hit else 0
    # No wider than the face at the temples.
    temple=min(max((x for x in (k*.002 for k in range(20,75)) if front(cx+side*x,eye[j])<front(cx+side*gap,eye[j])+.045),default=.09) for side in (-1,1))
    size=min(gap*(.80 if kind!='Thick' else .84),temple-gap-.002)
    def rim(t,side):
        c,s=cos(t),sin(t)
        if kind=='Wire': x,y=c,s*.96
        elif kind=='Shades':
            x=math.copysign(abs(c)**.55,c); y=math.copysign(abs(s)**.6,s)*.70*(1+.10*c)
        elif kind=='Aviator':
            x=c*(1.03+.06*s); y=s*.92-.10+.12*c*(1 if s<0 else .3)
        else: x=math.copysign(abs(c)**.70,c); y=math.copysign(abs(s)**.72,s)*.84
        return cx+side*(gap+size*x),eye[j]+(.004 if kind=='Wire' else .001)+size*y+slope*(side*(gap+size*x))
    thick={'Wire':.0021,'Shades':.0042,'Aviator':.0022,'Thick':.0043}[kind]
    metal=GOLD if kind in ('Wire','Aviator') else INK if kind=='Shades' else STITCH
    N=32
    # One gently wrapped front that clears lids, cheeks and brow.
    # Pick the wrap and forward tilt that bring it closest to this particular face.
    probe=[]
    for side in (-1,1):
        for f in (1,.6,.2):
            for k in range(N):
                x,z=rim(k*2*pi/N,side); x=mix(cx+side*gap,x,f); z=mix(eye[j]+slope*side*gap,z,f)
                h_=z-eye[j]-slope*x
                # Heavy brows may touch the top of the rim.
                probe.append((x-cx,h_,front(x,z)+.0035*smooth(h_/size-.35)))
    best=None
    for wrap_ in (1.6,2.4,3.2,4.0,4.8):
        for lean_ in (-.28,-.21,-.14,-.07,0,.07):
            y_=min(y-wrap_*x*x-lean_*z for x,z,y in probe)
            gapsum=sum(y-(y_+wrap_*x*x+lean_*z) for x,z,y in probe)/len(probe)+.0012*abs(wrap_-2.4)+.006*abs(lean_+.07)
            if best is None or gapsum<best[0]: best=(gapsum,wrap_,lean_,y_)
    _,wrap,lean,y0=best
    y0-=thick+.0012
    at=lambda x,z,d=0:Vector((x,y0+wrap*(x-cx)**2+lean*(z-eye[j]-slope*x)-d,z))
    out=[]
    for side in (-1,1):
        loop=[at(*rim(k*2*pi/N,side)) for k in range(N+1)]
        out+=tube(loop,lambda t:thick,metal,lambda t:.80+.25*sin(t*2*pi)**2,sides=7,caps=False)
        if kind in ('Shades','Aviator'):
            c=at(cx+side*gap,eye[j]+slope*side*gap,.0015)
            rows=[[(c.lerp(p,f),mix(1.35,.75,(p.z-eye[j]+size)/(2*size)) if f else 1.0) for p in loop[:-1]] for f in (0,.5,1)]
            out+=grid(rows,lambda r,c:LENS,flip=True)
            out+=grid(rows,lambda r,c:LENS)
        # Arm: from the hinge, along the temple, over the ear.
        hx,hz=rim(.30 if kind!='Aviator' else .5,side)
        hinge=at(hx,hz); path=[hinge]
        ear=(.055,.030,.020,.012)[j]
        z1=eye[j]+(.012 if j!=1 else .008)
        for q in range(1,9):
            t=q/8; y=mix(hinge.y,ear,t); z=mix(hz,z1,t)-.012*smooth((t-.86)/.14)
            hit,_,_,_=solid.ray_cast(Vector((side*.30,y,z)),Vector((-side,0,0)),.5)
            w=abs(hit.x) if hit else abs(hinge.x)
            w=min(w,skull[j][3]*1.03 if t>.6 else 9)
            path.append(Vector((side*(w+.0035),y,z)))
        reach=[abs(p.x) for p in path]
        for q in range(1,8): path[q].x=side*max(reach[q],(reach[q-1]+reach[q+1])/2)
        out+=tube(spline(path,18),lambda t:thick*mix(1.0,.75,t),metal,lambda t:.85,sides=6)
        out+=ball(hinge,thick*1.6,thick*1.6,metal,1)
    a,b=[rim(pi-.42,s) for s in (-1,1)]
    pts=[at(*a)]
    for u in (-.5,0,.5):
        x=cx+u*abs(b[0]-a[0])*.6; z=mix(a[1],b[1],.5+u*.6)+.004*(1-4*u*u)
        pts.append(Vector((x,min(at(x,z).y,front(x,z)-thick-.001),z)))
    pts.append(at(*b))
    out+=tube(spline(pts,12),lambda t:thick*.95,metal,lambda t:.95,sides=6)
    return out

# ───────────── eyelids ─────────────

# Painted eye outlines, traced on a 4 px/mm front view: (upper edge, lower edge, lid paint offset, lash paint spot).
LIDS=((((66,262),(110,232),(160,216),(215,208),(248,226)),((66,262),(90,300),(135,324),(190,310),(248,226)),((383,210),(420,185),(480,172),(545,171),(594,198)),((383,210),(410,257),(470,285),(540,278),(594,230)),-30,(150,85)),
      (((98,200),(140,183),(180,178),(235,205),(285,258)),((98,200),(125,258),(165,293),(215,303),(285,268)),((392,262),(425,213),(470,183),(520,183),(555,213)),((392,272),(425,300),(480,303),(530,278),(555,213)),-34,(403,125)),
      (((98,245),(130,219),(170,204),(220,203),(252,224)),((98,245),(135,280),(180,291),(225,278),(252,234)),((406,234),(430,203),(480,193),(530,203),(594,240)),((406,240),(430,270),(480,281),(540,281),(594,240)),-22,(200,90)),
      (((70,232),(120,221),(165,215),(220,213),(268,215)),((70,232),(95,287),(145,318),(205,308),(268,216)),((398,215),(440,216),(500,216),(560,218),(607,227)),((398,216),(430,277),(490,311),(550,303),(607,228)),-30,(150,100)))
def lids(b):
    """Skin over each painted eye. The mesh is the closed eye; the Open shape folds it away behind the upper edge."""
    j=b.i
    tris=[(p[0],p[k],p[k+1]) for p in b.parts['Skin'] if abs(p[0][0].x)<.2 and p[0][0].z>eye[j]-.12 for k in range(1,len(p)-1)]
    solid=BVHTree.FromPolygons([v[0] for q in tris for v in q],[(3*k,3*k+1,3*k+2) for k in range(len(tris))])
    def ray(px,py):
        o=Vector((px/4000-.085,-.6,eye[j]+.06-py/4000))
        hit,_,k,_=solid.ray_cast(o,Vector((0,1,0)),1)
        if hit is None: return None,None
        q=tris[k]; uv=barycentric_transform(hit,q[0][0],q[1][0],q[2][0],*[Vector((v[1].x,v[1].y,0)) for v in q])
        return hit,Vector((uv.x,uv.y))
    *edges,above,ink=LIDS[j]
    lash=ray(*ink)[1]; out=[]; opened={}
    COLS,ROWS=15,8
    for upper,lower in (edges[:2],edges[2:]):
        a=spline([Vector((x,y,0)) for x,y in upper],COLS); c=spline([Vector((x,y,0)) for x,y in lower],COLS)
        rows=[]
        for r in range(ROWS+2):
            t=min(1,r/(ROWS-1)); row=[]
            for k in range(COLS):
                x=mix(a[k].x,c[k].x,t); y=mix(a[k].y-3,c[k].y+3,t)+(5 if r==ROWS+1 else 0)
                hit,_=ray(x,y); top,_=ray(a[k].x,a[k].y-3); paint_=next((u for u in (ray(mix(a[k].x,a[COLS//2].x,f),a[k].y+above)[1] for f in (0,.2,.4,.6,.8,1)) if u),None)
                if hit is None or top is None or paint_ is None or lash is None: raise RuntimeError('eyelid off the face')
                bulge=.0016+.0016*sin(pi*t)*sin(pi*k/(COLS-1))
                p=hit+Vector((0,-bulge,0))
                opened[tuple(round(v,6) for v in p)]=top+Vector((0,.004+.0004*r,.0003*(ROWS-r)))
                row.append((p,lash if r>=ROWS else paint_))
            rows.append(row)
        for r in range(ROWS+1):
            for k in range(COLS-1):
                ring=[rows[r][k],rows[r+1][k],rows[r+1][k+1],rows[r][k+1]]
                n=Vector((0,-.93,.36)) if r<ROWS//2 else Vector((0,-.98,-.2))
                spot=rows[ROWS][k][1] if r>=ROWS-1 else None
                uvs=[spot or uv for _,uv in ring]
                # Neighbours painted on different parts of the atlas must not blend across it.
                if max((u-uvs[0]).length for u in uvs)>.02: uvs=[uvs[0]]*4
                out.append([(p,uv,HEAD,n.normalized()) for (p,_),uv in zip(ring,uvs)])
    return out,lambda p:opened[tuple(round(v,6) for v in p)]
FRAMES=('Wire','Shades','Thick','Aviator')

# ───────────── neckwear ─────────────

def neckwear(b,top,kind):
    """Laid on the shirt actually being worn, with that shirt's skinning."""
    j=b.i
    chest_polys=top+[p for p in b.parts['Skin'] if abs(p[0][0].x)<.2 and p[0][0].z<neck[j]+.08]
    solid=tree(chest_polys)
    kd=kdtree.KDTree(sum(len(p) for p in chest_polys)); ws=[]
    for p in chest_polys:
        for v in p: kd.insert(v[0],len(ws)); ws.append(v[2])
    kd.balance()
    cache={}
    def weight(p):
        key=tuple(round(c,4) for c in p)
        if key not in cache:
            total={}
            near=kd.find_n(p,5); s=sum(1/(d+.004) for _,_,d in near)
            for _,k,d in near:
                for bone,v in ws[k].items(): total[bone]=total.get(bone,0)+v/(d+.004)/s
            cache[key]=total
        return cache[key]
    def front(x,z):
        hit,_,_,_=solid.ray_cast(Vector((x,-.6,z)),Vector((0,1,0)),.6)
        return hit.y if hit else None
    base=neck[j]
    def collar(a,off,z):
        r=b.neck.at(a)+off
        return Vector((b.neck.c.x+r*cos(a),b.neck.c.y+r*sin(a),z))
    def taut(points):
        """Cloth and chains bridge hollows instead of following them."""
        for _ in range(14):
            for k in range(1,len(points)-1):
                points[k].y=min(points[k].y,(points[k-1].y+points[k+1].y)/2)
        return points
    out=[]
    size=throat[j]/.069
    if kind=='Chain':
        w=b.neck.at(-.35)*.98
        drop=.115*sqrt(size)
        n=44; pts=[]
        for k in range(n+1):
            u=k/n*2-1
            x=w*math.copysign(abs(u)**.8,u); z=base+.004-drop*(1-abs(u)**1.9)
            y=front(x,z)
            ring=collar(-pi/2+u*(pi/2-.30),.004,base).y
            pts.append(Vector((x,(y if y is not None else ring)-.0045,z)))
        pts[0]=collar(pi+.10,.003,base+.004); pts[-1]=collar(-.10,.003,base+.004)
        taut(pts)
        back=[collar(-.10+(pi+.2)*k/12,.0035,base+.004+.012*sin(pi*k/12)) for k in range(1,12)]
        out+=tube(pts,lambda t:.0036,GOLD,lambda t:.72+.34*(sin(t*n*pi*1.5)**2),sides=6,weights=weight,caps=False)
        out+=tube([pts[-1]]+back+[pts[0]],lambda t:.0034,GOLD,lambda t:.8,sides=6,weights=weight,caps=False)
        low=pts[n//2]
        c=low+Vector((0,-.003,-.017))
        y=min(v for v in (front(c.x+dx,c.z+dz) for dx in (-.012,0,.012) for dz in (-.013,0,.013)) if v is not None)
        c.y=min(c.y,y-.0045)
        out+=ball(c,.0155,.0042,GOLD,1.0,Vector((0,-1,0)),weight)
        out+=ball(c+Vector((0,-.0022,0)),.0095,.0032,INK,.9,Vector((0,-1,0)),weight)
        return out
    # Bandana: a rolled band around the throat and a draped triangle.
    roll=[collar(k*2*pi/40,.007,base+.006+.005*sin(k*2*pi/40)) for k in range(41)]
    out+=tube(roll,lambda t:.0115,WINE,lambda t:.70+.26*noise(t*22,0,3),sides=8,weights=weight,caps=False)
    half=b.neck.at(-.2)*1.12; long=.135*sqrt(size)
    cols,rowsn=17,13
    pts=[]
    for r in range(rowsn):
        v=r/(rowsn-1)
        row=[]
        for c in range(cols):
            u=c/(cols-1)*2-1
            x=half*u*(1-v**1.15*.97)
            z=base+.004-long*v*(1-.0*abs(u))-.010*(1-u*u)*(1-v)
            y=front(x,z)
            row.append(Vector((x,(y if y is not None else b.neck.c.y-throat[j]*sqrt(max(0,1-u*u)))-.0065,z)))
        for q,c in ((0,0),(-1,cols-1)): row[q].y=min(row[q].y,row[q].y)
        taut(row); pts.append(row)
    for _ in range(10):
        for c in range(cols):
            for r in range(1,rowsn-1): pts[r][c].y=min(pts[r][c].y,(pts[r-1][c].y+pts[r+1][c].y)/2)
    pts[0]=[collar(-pi/2+(c/(cols-1)*2-1)*1.25,.010,base) for c in range(cols)]
    fold=lambda c,r:.0028*sin(c*1.25+.6)*(1-r/rowsn)*(r>0)
    def cell(r,c):
        return CREAM if (r==rowsn-3 and False) or ((r+c)%4==0 and 1<r<rowsn-3 and 2<c<cols-3 and c%2==0) else WINE
    front_rows=[[(p+Vector((0,-abs(fold(c,r)),0)),(.95-.28*(1-r/rowsn)*(.5+.5*sin(c*1.25)))*(.94+.12*noise(c,r,8))) for c,p in enumerate(row)] for r,row in enumerate(pts)]
    out+=grid(front_rows,lambda r,c:WINE,weight,loop=False,flip=True)
    out+=grid(front_rows,lambda r,c:WINE,weight,loop=False)
    for side in (0,-1):
        edge=[row[side][0] for row in front_rows]
        out+=tube([p+Vector((0,-.001,0)) for p in edge],lambda t:.0022,CREAM,lambda t:.95,sides=5,weights=weight)
    return out
NECKWEAR=('Scarf','Chain')
