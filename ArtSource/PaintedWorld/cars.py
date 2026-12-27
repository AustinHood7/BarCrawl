"""Cars: fronts face +z, 1.9 x 4.4 m footprint like the old one. Slot Paint is tinted per car.
blender-launcher -b --factory-startup --python-exit-code 1 --python ArtSource/PaintedWorld/cars.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Cars'; L='PaintedGlow'; G='PaintedGloss'; W='white'
def side(p,prof,arches,r,hw):
    """Lower body: side outline (z,y) front to back over the top, wheel arches cut out of the sill, lofted across the width with tumblehome."""
    sill=.30; bot=[]
    zs=sorted(arches)                                   # rear (negative) first; walk the sill from the tail to the nose
    pts=list(prof); z1=pts[-1][0]; z0=pts[0][0]
    low=[(z1+.04,sill)]
    for a in zs: low+= [(a-r,sill)]+[(a-r*cos(t*pi/6),sill+r*sin(t*pi/6)*1.0) for t in range(1,6)]+[(a+r,sill)]
    low+=[(z0-.04,sill)]
    loop=pts+low; n=len(loop); xs=[(-hw,.0),(-hw+.05,.05),(hw-.05,.05),(hw,.0)]
    cz=sum(q[0] for q in loop)/n; V=[];Wr=[];FF=[]
    def shrink(q,k): z,y=q; top=y>.62; return (z*(1-k*.25),y+(k*.9 if top else 0)) 
    for x,k in ((-hw,0),(-hw+.06,.05),(hw-.06,.05),(hw,0)):
        for q in loop: z,y=shrink(q,k); V.append((x,y,z)); Wr.append(.75 if k==0 else .15)
    for s in range(3):
        for i in range(n): j=(i+1)%n; FF.append([s*n+i,s*n+j,(s+1)*n+j,(s+1)*n+i])
    # sides as strips between the top outline and the sill, so no huge n-gon folds over the arches
    import mathutils.geometry as g
    for s in (0,3):
        for t in g.tessellate_polygon([[Vector((q[0],q[1],0)) for q in loop]]): FF.append([s*n+k for k in t])
    p.mesh(W,V,FF,[w for w in Wr],'Paint',[.9 if len(f)==4 else .2 for f in FF])
def wheel(p,x,z,r=.33,cap='tin'):
    s=1 if x>0 else -1
    with p.at((x-s*.10,r,z),(0,0,-90*s)): p.lathe(['rubber','rubber','rubber','rubber','char','char',cap,cap],(0,-.0,0),[(r-.05,-.08),(r,-.05,.0),(r,.10),(r-.045,.135),(r-.10,.135),(r-.115,.105),(r-.15,.125,.7),(r-.22,.15,.5),(.02,.155,.2)],14)
    with p.at((x-s*.10,r,z),(0,0,-90*s)):
        for i in range(5): a=i*2*pi/5; p.cyl('iron',(.075*cos(a),.145,.075*sin(a)),.014,.02,6)
def cabin(p,z0,z1,y0,y1,hw0,hw1,front,back,panes,roof=.05,post=.07):
    """Greenhouse: glass frustum with painted pillars and roof. front / back = how far the screens lean in."""
    def ring(y,k): t=(y-y0)/(y1-y0); hw=hw0+(hw1-hw0)*t-k; return [(-hw,y,z1-front*t-k),(hw,y,z1-front*t-k),(hw,y,z0+back*t+k),(-hw,y,z0+back*t+k)]
    A,B=ring(y0-.02,.02),ring(y1,.02); p.mesh('navy',A+B,[[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7],[4,5,6,7],[0,1,2,3]],[0]*8,'Glass')
    a,b=ring(y0-.02,0),ring(y1,0)
    for i in range(4): p.rod(W,a[i],b[i],post*.62,6,'Paint',.7)
    for f in panes:                                     # pillars between the side windows
        for s in (0,1): p0=Vector(a[1 if s else 0]).lerp(Vector(a[2 if s else 3]),f); p1=Vector(b[1 if s else 0]).lerp(Vector(b[2 if s else 3]),f); p.rod(W,p0,p1,post*.45,6,'Paint',.6)
    zc=(b[0][2]+b[2][2])/2; ln=b[0][2]-b[2][2]; p.box(W,(0,y1+.015,zc),(2*hw1+.05,roof+.03,ln+.09),.03,slot='Paint'); p.box(W,(0,y1+.045,zc),(2*hw1-.16,.035,ln-.14),.015,slot='Paint')
    for s in (-1,1): p.box('char',(s*(hw0+.0),y0-.015,(z0+z1)/2),(.025,.028,z1-z0-.04),.006); p.box('tin',(s*(hw1+.012),y1-.02,zc),(.02,.02,ln-.05),.004)
def dress(p,hw,nose,tail,ybelt,doors,lamps,grille,round_=True,bump=.42):
    for s in (-1,1):
        for z in doors: p.box('black',(s*(hw+.001),.62,z),(.012,.46,.014),.002,wear=0)
        for z in doors[:-1]: p.box('tin',(s*(hw+.018),ybelt-.10,z-.16),(.03,.028,.14),.008)
        p.box('tin',(s*(hw+.004),.52,(nose+tail)/2),(.02,.035,(nose-tail)*.62),.006,wear=.8)
        # mirror
        p.rod('char',(s*hw,ybelt,.62),(s*(hw+.08),ybelt+.05,.62),.014); p.box(W,(s*(hw+.055),ybelt+.075,.60),(.09,.11,.07),.02,slot='Paint') 
        lx=s*lamps
        if round_: p.cyl('tin',(lx,.70,nose-.04),.118,.07,12,rot=(90,0,0)); p.cyl('cream',(lx,.70,nose+.02),.09,.02,12,rot=(90,0,0),slot='HeadLight',wear=0)
        else: p.box('tin',(lx,.70,nose),(.30,.19,.05),.015); p.box('cream',(lx,.70,nose+.02),(.25,.14,.03),.01,slot='HeadLight',wear=0)
        p.box('beer',(s*(hw-.10),.52,nose+.0),(.13,.06,.03),.008); p.box('red',(s*(hw-.17),.70,tail+.0),(.24,.17,.05),.012,slot='TailLight',wear=0); p.box('white',(s*(hw-.36),.70,tail),(.09,.10,.045),.01)
    p.box('black',(0,.68,nose-.005),(grille,.20,.05),.012)
    for i in range(5): p.box('tin',(0,.61+.036*i,nose+.022),(grille-.05,.013,.02),.004)
    for z,s in ((nose,1),(tail,-1)):
        p.box('tin',(0,bump,z+s*.055),(2*hw+.02,.13,.13),.035,wear=1); p.box('char',(0,bump,z+s*.125),(2*hw-.35,.05,.02),.008)
        for q in (-1,1): p.box('char',(q*.42,bump+.0,z+s*.11),(.07,.19,.09),.02)
        p.box('cream',(0,bump+.0,z+s*.14) if s<0 else (0,bump-.0,z+s*.138),(.34,.10,.012),.004); p.box('navy',(0,bump,z+s*.146),(.24,.045,.006),.001)
    p.box('black',(0,.29,(nose+tail)/2),(2*hw-.14,.12,nose-tail-.2),.02,wear=.2)
    for a in (nose-.0,): pass
def arches(p,zs,r,hw):
    for z in zs:
        for s in (-1,1): p.tube(W,[(s*(hw+.012),.30+ (r+.02)*sin(t*pi/8),z-(r+.02)*cos(t*pi/8)) for t in range(9)],.032,6,'Paint',.7); p.box('black',(s*(hw-.22),.42,z),(.40,.5,2*r-.05),.03,wear=0)
def seats(p,z0,z1,y):
    for z in (z0,z1): p.box('leather',(0,y,z),(1.2,.36,.12),.04)
def interior(p): pass

p=Prop('Car_Sedan')                                      # the city's old boat: long bonnet, long boot
side(p,[(2.13,.46),(2.13,.80),(2.02,.875),(.95,.93),(-1.15,.95),(-2.02,.90),(-2.12,.82),(-2.12,.46)],(1.36,-1.32),.40,.90)
cabin(p,-1.22,.86,.94,1.42,.80,.66,.42,.36,(.46,)); arches(p,(1.36,-1.32),.40,.90); dress(p,.90,2.13,-2.12,.93,(.60,-.36,-1.02),.70,.92)
[wheel(p,s*.88,z) for s in (-1,1) for z in (1.36,-1.32)]
p.box(W,(0,.915,1.45),(.5,.03,1.0),.012,slot='Paint'); p.rod('tin',(-.72,.93,-1.6),(-.76,1.55,-1.9),.006,5); p.done(F)
p=Prop('Car_Taxi')                                       # the same boat, on shift: checkers and a roof light
side(p,[(2.13,.46),(2.13,.80),(2.02,.875),(.95,.93),(-1.15,.95),(-2.02,.90),(-2.12,.82),(-2.12,.46)],(1.36,-1.32),.40,.90)
cabin(p,-1.22,.86,.94,1.42,.80,.66,.42,.36,(.46,)); arches(p,(1.36,-1.32),.40,.90); dress(p,.90,2.13,-2.12,.93,(.60,-.36,-1.02),.70,.92)
[wheel(p,s*.88,z,cap='gold') for s in (-1,1) for z in (1.36,-1.32)]
for s in (-1,1):
    p.box('white',(s*.903,.77,-.19),(.012,.10,1.75),.001,wear=.3)
    for i in range(14): p.box('black',(s*.909,.745+.05*(i%2),.62-.125*i),(.008,.049,.124),.001,wear=.3)
p.box('char',(0,1.50,-.16),(.62,.04,.24),.01); p.box('gold',(0,1.60,-.16),(.54,.16,.18),.025,slot=L,taper=(.85,.8))
for s in (-1,1): p.box('black',(0,1.60,-.16+s*.092),(.34,.07,.01),.003,(s*-6,0,0))
p.done(F)
p=Prop('Car_Hatch')                                      # small, upright, one odd door
side(p,[(1.80,.46),(1.80,.78),(1.70,.86),(.98,.93),(-1.55,.96),(-1.72,.90),(-1.74,.46)],(1.16,-1.12),.37,.84)
cabin(p,-1.66,.92,.94,1.50,.76,.64,.40,.22,(.40,.78)); arches(p,(1.16,-1.12),.37,.84); dress(p,.84,1.80,-1.74,.93,(.62,-.42),.62,.72)
[wheel(p,s*.82,z,.32,'steel') for s in (-1,1) for z in (1.16,-1.12)]
p.box('oxblood',(-.846,.70,.10),(.012,.40,.96),.004); 
for x in (-.42,.42): p.rod('iron',(x,1.56,.32),(x,1.56,-1.25),.015)
for z in (.25,-1.1): p.rod('iron',(-.56,1.60,z),(.56,1.60,z),.015)
p.box('leather',(.1,1.71,-.45),(.72,.19,.46),.035); p.box('brass',(.1,1.71,-.215),(.05,.06,.02),.004)
for x in (-.12,.32): p.box('char',(x,1.71,-.45),(.05,.20,.47),.004)
p.done(F)
p=Prop('Car_Van')                                        # delivery van with a side panel
side(p,[(2.06,.46),(2.06,.92),(1.96,1.02),(1.55,1.10),(-2.06,1.10),(-2.10,1.05),(-2.10,.46)],(1.40,-1.36),.40,.92)
cabin(p,.10,1.60,1.08,1.72,.86,.76,.38,.0,(.55,)); p.box(W,(0,1.50,-1.02),(1.74,.86,2.18),.07,slot='Paint',taper=(.93,1)); arches(p,(1.40,-1.36),.40,.92)
dress(p,.92,2.06,-2.10,1.05,(.95,.05),.68,.80,False)
[wheel(p,s*.90,z) for s in (-1,1) for z in (1.40,-1.36)]
for s in (-1,1):
    p.box('cream',(s*.888,1.42,-1.05),(.02,.44,1.5),.006,(0,0,s*4)); p.slab('coral',[(-.16,-.10),(.16,-.10),(.20,.02),(.09,.15),(-.09,.15),(-.20,.02)],.02,(s*.90,1.44,-.62),(0,90,0))
    for k in range(3): p.box(('oxblood','char','char')[k],(s*.902,1.54-.10*k,-1.24),(.014,.05 if k==0 else .03,.74-.14*k),.003,(0,0,s*4))
p.box('black',(0,1.40,-2.115),(.012,.80,.012),.002); [p.box('navy',(s*.40,1.60,-2.112),(.52,.30,.02),.01,slot='Glass') for s in (-1,1)]
p.rod('pine',(-.45,1.98,.0),(-.45,1.98,-1.9),.035,6); p.rod('pine',(-.32,1.98,-.1),(-.32,1.98,-1.8),.03,6); [p.box('iron',(0,1.95,z),(1.5,.03,.05)) for z in (-.3,-1.6)]
p.done(F)
p=Prop('Car_Pickup')                                     # pickup with junk in the bed
side(p,[(2.13,.46),(2.13,.86),(2.02,.95),(.92,1.00),(-2.06,1.00),(-2.08,.46)],(1.38,-1.30),.42,.92)
cabin(p,-.34,.86,.99,1.52,.82,.70,.36,.10,()); arches(p,(1.38,-1.30),.42,.92); dress(p,.92,2.13,-2.08,.99,(.60,-.30),.68,.86,False)
[wheel(p,s*.90,z,.36,'steel') for s in (-1,1) for z in (1.38,-1.30)]
p.box('black',(0,1.0,-1.22),(1.52,.03,1.52),.004,wear=0)
for s in (-1,1): p.box(W,(s*.83,1.05,-1.22),(.15,.12,1.70),.03,slot='Paint')
p.box(W,(0,1.05,-2.0),(1.72,.12,.12),.03,slot='Paint')
p.box('pine',(-.35,1.20,-.95),(.52,.38,.52),.01,(0,14,0)); p.box('oak',(-.35,1.20,-.95),(.54,.06,.54),.006,(0,14,0)); p.lathe(['blue','iron','blue','iron','blue'],(.35,1.02,-1.35),[(.23,0,.4),(.24,.18,.4),(.245,.2,.6),(.24,.38,.4),(.23,.55,.6),(.2,.56)],12); p.ball('char',(-.2,1.15,-1.6),(.30,.22,.26),8,5,.12)
p.done(F)
finish('Cars.blend')
