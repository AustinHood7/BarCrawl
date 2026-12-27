"""Building kit: windows (origin = floor base on the wall plane, 3.2 m floors, glass UV 0..1), doors, shopfronts, cornices, roofs.
Slots the generator tints: Trim, Shutter, Fabric, Glass, Wall. Same openings as the old kit."""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Facade'; T='Trim'; W='white'; g8='d8d4cc'; g6='b4aea4'; g4='8a847a'
def glass(p,x0,x1,y0,y1,z=.012,uv=None): p.quad(W,[(x0,y0,z),(x1,y0,z),(x1,y1,z),(x0,y1,z)],'Glass',uv)
def bars(p,x0,x1,y0,y1,nx,ys,w=.05,z=.03):
    for a in (x0,x1): p.box(W,(a,(y0+y1)/2,z),(.075,y1-y0+.07,.07),.012,slot=T)
    for b in (y0,y1): p.box(W,(( x0+x1)/2,b,z),(x1-x0,.075,.07),.012,slot=T)
    for i in range(1,nx): p.box(g8,(x0+(x1-x0)*i/nx,(y0+y1)/2,z-.004),(w,y1-y0,.05),.008,slot=T)
    for y in ys: p.box(g8,((x0+x1)/2,y,z+.004),(x1-x0,w,.055),.008,slot=T)
def sill(p,w,y,d=.20): p.box(W,(0,y-.05,d/2-.02),(w,.10,d),.018,slot=T); p.box(g6,(0,y-.13,d/2-.055),(w-.16,.07,d-.07),.012,slot=T)
def lintel(p,w,y,h=.22,key=True):                        # chunky voussoirs, no two alike
    n=1 if Prop.lite else 5
    for i in range(n):
        x=(i-(n-1)/2)*w/n; e=p.r.uniform(-.01,.012); p.box([g8,W,g8][i%3],(x,y+h/2+(.03 if key and i==2 else 0),.035),(w/n-.008,h+(.07 if key and i==2 else e),.09+(.03 if i==2 and key else 0)),.014,(0,0,-(i-(n-1)/2)*3),slot=T)
def surround(p,x,y0,y1):
    k=1 if Prop.lite else 5
    for s in (-1,1):
        for i in range(k): h=(y1-y0)/k; p.box([W,g8][i%2],(s*(x+.05+(.02 if i%2 else 0)),y0+h*(i+.5),.03),(.13+(.05 if i%2 else 0),h-.006,.07),.012,slot=T)
def windows():
    p=Prop('Win_Classic'); glass(p,-.55,.55,.85,2.45); bars(p,-.55,.55,.85,2.45,2,(1.70,)); surround(p,.60,.85,2.45); sill(p,1.56,.83); lintel(p,1.44,2.46); p.done(F)
    p=Prop('Win_Twin'); glass(p,-.70,.70,.80,2.50); bars(p,-.70,.70,.80,2.50,2,(1.95,),.09); surround(p,.75,.80,2.50); sill(p,1.86,.78); p.box(W,(0,2.61,.06),(1.80,.17,.14),.025,slot=T); p.box(g8,(0,2.72,.085),(1.90,.06,.19),.015,slot=T); p.done(F)
    p=Prop('Win_Sash'); glass(p,-.45,.45,.70,2.55); bars(p,-.45,.45,.70,2.55,2,(1.62,1.15)); p.box(W,(0,1.63,.055),(.9,.08,.06),.012,slot=T); sill(p,1.16,.68); lintel(p,1.16,2.57,.20,False)
    for i in range(4): p.box(('leaf','moss','coral','leaf')[i],(-.28+.18*i,.76,.13),(.16,.15,.13),.04,(0,20*i,8),wear=.1)
    p.box('rust',(0,.70,.12),(.80,.10,.17),.012); p.done(F)
    p=Prop('Win_Shutter'); glass(p,-.50,.50,.85,2.45); bars(p,-.50,.50,.85,2.45,2,(1.4,1.95)); sill(p,1.22,.83); lintel(p,1.24,2.47,.14,False)
    for s in (-1,1):
        with p.at((s*.56,1.65,.03),(0,s*-7,s*(1.5 if s>0 else 0))):
            for a in (.03,.47): p.box(W,(s*a,0,.02),(.07,1.62,.05),.012,slot='Shutter')
            for y in (-.77,0,.77): p.box(W,(s*.25,y,.02),(.42,.09,.05),.012,slot='Shutter')
            for i in range(4 if Prop.lite else 12):
                y=-.66+(.36 if Prop.lite else .118)*i
                if abs(y)<.07: continue
                p.box(g8,(s*.25,y,.015),(.40,.085,.02),.004,(28,0,0),slot='Shutter')
    p.done(F)
    p=Prop('Win_Arch'); n=7; R=.5; yc=2.20
    pts=[(-.5,.85),(.5,.85)]+[(R*cos(a*pi/n),yc+R*sin(a*pi/n)) for a in range(n+1)]
    p.quad(W,[(x,y,.012) for x,y in pts],'Glass',[(x+.5,(y-.85)/1.85) for x,y in pts])
    for s in (-1,1): p.box(W,(s*.5,1.52,.03),(.075,1.42,.07),.012,slot=T)
    p.box(W,(0,.86,.03),(1.0,.075,.07),.012,slot=T); p.box(g8,(0,1.76,.03),(.05,1.86,.05),.008,slot=T); p.box(g8,(0,2.18,.034),(1.0,.055,.055),.008,slot=T); p.tube(W,[(R*cos(a*pi/n),yc+R*sin(a*pi/n),.03) for a in range(n+1)],.042,6,T,.7)
    for i in range(7):
        a=(i+.5)*pi/7; k=i==3; p.box([W,g8][i%2],(.63*cos(a),yc+.63*sin(a),.045),(.27 if k else .22,.27,.12 if k else .08),.014,(0,0,math.degrees(a)),slot=T)
    surround(p,.55,.85,2.15); sill(p,1.40,.83); p.done(F)
    p=Prop('Win_Balcony'); glass(p,-.55,.55,.15,2.50); bars(p,-.55,.55,.15,2.50,2,(.75,1.9)); surround(p,.62,.05,2.5); lintel(p,1.44,2.52)
    p.box(W,(0,.04,.32),(1.84,.13,.64),.025,slot=T)
    for s in (-1,1): p.box(g8,(s*.62,-.10,.16),(.14,.20,.32),.03,slot=T,taper=(1,1.6))
    p.box('iron',(0,1.02,.60),(1.80,.05,.05),.012); p.box('iron',(0,.20,.60),(1.80,.04,.04),.008)
    for s in (-1,1): p.box('iron',(s*.88,1.02,.31),(.05,.05,.60),.012); p.box('iron',(s*.88,.58,.60),(.055,.98,.055),.012)
    for i in range(11): p.rod('iron',(-.76+.152*i,.20,.60),(-.76+.152*i,1.0,.60),.011,5)
    p.lathe('rust',(-.55,.11,.40),[(.09,0,.6),(.12,.18,.7),(.1,.185)],8); p.ball('leaf',(-.55,.42,.40),(.17,.18,.16),7,5,.25); p.done(F)
    p=Prop('Win_Bay'); z=.47
    for a,b,u0,u1 in (((-.75,.03),(-.48,z),0,.3),((-.48,z),(.48,z),.3,.7),((.48,z),(.75,.03),.7,1)):
        p.quad(W,[(a[0],.85,a[1]),(b[0],.85,b[1]),(b[0],2.40,b[1]),(a[0],2.40,a[1])],'Glass',[(u0,0),(u1,0),(u1,1),(u0,1)])
    for x,zz in ((-.75,.03),(-.48,z),(.48,z),(.75,.03)): p.rod(W,(x,.80,zz),(x,2.45,zz),.05,8,T,.6)
    for y,h,c in ((.68,.32,W),(2.50,.18,W)):
        o=[(-.80,0),(.80,0),(.53,.53),(-.53,.53)]; n=4; p.mesh(c,[(x,y-h/2,zz) for x,zz in o]+[(x,y+h/2,zz) for x,zz in o],[[0,1,2,3],[4,5,6,7]]+[[i,(i+1)%4,4+(i+1)%4,4+i] for i in range(4)],[.6]*8,T)
    o=[(-.82,0),(.82,0),(.55,.56),(-.55,.56)]; p.mesh('teal',[(x,2.59,zz) for x,zz in o]+[(x*.7,2.86,zz*.25) for x,zz in o],[[0,1,2,3],[4,5,6,7]]+[[i,(i+1)%4,4+(i+1)%4,4+i] for i in range(4)],[.8]*8)
    p.box(g8,(0,1.95,z),(.96,.05,.06),.01,slot=T); p.box(g8,(0,1.62,z),(.05,1.6,.06),.01,slot=T); p.done(F)
    p=Prop('Win_Modern'); glass(p,-1.0,1.0,.60,2.60); p.box('char',(0,.30,.02),(2.2,.58,.05),.01); p.box('char',(0,2.90,.02),(2.2,.58,.05),.01)
    for x in (-1.05,1.05): p.box('iron',(x,1.6,.045),(.11,3.2,.09),.015)
    for x in (-.33,.33): p.box('iron',(x,1.6,.03),(.05,2.0,.05),.01)
    for y in (.60,2.60): p.box('steel',(0,y,.04),(2.1,.07,.08),.012)
    p.box('steel',(.66,2.05,.03),(.62,.05,.05),.01); p.done(F)
    p=Prop('Win_Ribbon'); glass(p,-1.25,1.25,1.0,2.35); p.box(W,(0,.93,.05),(2.56,.10,.11),.018,slot=T); p.box(W,(0,2.40,.05),(2.56,.09,.10),.018,slot=T); p.box('char',(0,.52,.015),(2.5,.72,.03),.008)
    for i in range(5): p.box('iron',(-1.25+.625*i,1.68,.03),(.055,1.35,.05),.01)
    for i in range(4): p.box('teal',(-.94+.625*i,.52,.032),(.52,.56,.02),.006)
    p.done(F)
Prop.slim=True; windows(); Prop.lite=True; windows(); Prop.lite=False
# ── along the lot: 1 m pieces, scaled in x ──
p=Prop('Cornice'); p.box(W,(0,-.52,.05),(1,.12,.12),.015,ring=0,slot=T); p.box(g8,(0,-.25,.05),(1,.42,.08),.01,ring=0,slot=T); p.box(W,(0,.02,.20),(1,.14,.42),.02,ring=0,slot=T); p.box(g8,(0,.13,.24),(1,.10,.50),.02,ring=0,slot=T)
for s in (-.375,-.125,.125,.375): p.box(W,(s,-.20,.16),(.085,.30,.24),.015,slot=T,taper=(1,1.4))
p.done(F)
p=Prop('Ledge'); p.box(W,(0,.03,.07),(1,.13,.18),.02,ring=0,slot=T); p.box(g6,(0,-.07,.04),(1,.09,.10),.012,ring=0,slot=T); p.done(F)
p=Prop('Awning')                                         # striped canvas with a scalloped edge, hangs from y 0
for i in range(8):
    x=-.4375+.125*i; c=W if i%2 else 'cream'; sl='Fabric' if i%2 else 'Painted'; h=.0625
    p.mesh(c,[(x-h,0,.02),(x+h,0,.02),(x+h,-.52,1.12),(x-h,-.52,1.12),(x-h,-.03,.0),(x+h,-.03,.0),(x+h,-.55,1.10),(x-h,-.55,1.10)],[[0,1,2,3],[4,5,6,7],[2,3,7,6]],[.1,.1,.5,.5]*2,sl)
    p.mesh(c,[(x-h,-.52,1.12),(x+h,-.52,1.12),(x+h,-.66,1.13),(x,-.73,1.13),(x-h,-.66,1.13),(x-h,-.52,1.10),(x+h,-.52,1.10),(x+h,-.66,1.11),(x,-.73,1.11),(x-h,-.66,1.11)],[[0,1,2,3,4],[5,6,7,8,9][::-1],[2,3,8,7],[3,4,9,8]],[.1,.1,.7,.7,.7]*2,sl)
for s in (-.49,.49): p.box('iron',(s,-.27,.56),(.012,.02,1.2),.002,(25.5,0,0))
p.done(F)
# ── ground floor ──
def door(p,c,x=0,w=.92,h=2.12,win=True,z=.05,knob=1):
    p.box(c,(x,h/2+.06,z),(w,h,.06),.012); m=mixc(c,'black',.35)
    for y,hh in ((.42,.52),(1.02,.44)):
        for s in (-1,1): p.box(m,(x+s*w*.23,y+.06,z+.026),(w*.36,hh,.02),.008); p.box(c,(x+s*w*.23,y+.06,z+.036),(w*.27,hh-.11,.02),.008)
    if win: p.box(m,(x,1.70,z+.026),(w*.78,.66,.02),.01); p.box('beer',(x,1.70,z+.036),(w*.66,.55,.02),.005,slot='PaintedGlow'); p.box(m,(x,1.70,z+.047),(.035,.55,.02),.004); p.box(m,(x,1.70,z+.047),(w*.66,.035,.02),.004)
    else:
        for s in (-1,1): p.box(m,(x+s*w*.23,1.70,z+.026),(w*.36,.62,.02),.008); p.box(c,(x+s*w*.23,1.70,z+.036),(w*.27,.51,.02),.008)
    p.ball('brass',(x+knob*w*.39,1.06,z+.07),.034,7,5); p.box('brass',(x,1.27,z+.045),(.22,.045,.015),.004); p.box('brass',(x,.17,z+.036),(w*.86,.16,.012),.004)
p=Prop('Door_Stoop')                                     # townhouse door with hood, lamp and two steps; 1.6 wide
door(p,'oxblood',win=False); p.box('beer',(0,2.40,.05),(.92,.30,.04),.01,slot='PaintedGlow'); [p.box(W,(x,2.40,.075),(.03,.30,.02),.004,slot=T) for x in (-.23,0,.23)]
for s in (-1,1): p.box(W,(s*.60,1.32,.07),(.22,2.50,.14),.02,slot=T); p.box(g8,(s*.60,.20,.09),(.27,.30,.19),.02,slot=T); p.box(g8,(s*.60,2.50,.10),(.28,.14,.20),.02,slot=T); p.box(W,(s*.60,2.68,.14),(.16,.24,.24),.03,slot=T,taper=(1,1.5))
p.box(W,(0,2.86,.20),(1.62,.13,.42),.025,slot=T); p.box(g8,(0,2.95,.16),(1.40,.08,.30),.02,slot=T); p.box(W,(0,.05,.30),(1.6,.10,.44),.02,slot=T)
p.box('iron',(.86,2.02,.10),(.10,.14,.08)); p.box('beer',(.86,1.86,.17),(.11,.20,.11),.01,slot='PaintedGlow'); p.box('iron',(.86,1.98,.17),(.15,.05,.15),.012); p.box('iron',(.86,1.75,.17),(.13,.03,.13),.008)
p.box('brass',(-.86,1.40,.02),(.13,.22,.03),.006); [p.cyl('char',(-.86,1.34+.05*i,.035),.012,.01,6,rot=(90,0,0)) for i in range(3)]; p.done(F)
p=Prop('Door_Plain'); door(p,'teal'); 
for s in (-1,1): p.box(W,(s*.53,1.16,.05),(.14,2.34,.12),.018,slot=T)
p.box(W,(0,2.36,.06),(1.24,.17,.15),.02,slot=T); p.box('steel',(0,.03,.16),(1.1,.06,.26),.012); p.box('iron',(0,2.62,.09),(.18,.10,.16)); p.box('cream',(0,2.555,.10),(.13,.04,.11),.008,slot='PaintedGlow'); p.done(F)
p=Prop('Door_Steel')                                     # service door: rust, stickers, a caged lamp
p.box('steel',(0,1.12,.05),(.98,2.20,.05),.01); p.box('iron',(0,1.12,.02),(1.16,2.36,.05),.015); p.box('tin',(0,.24,.08),(.90,.34,.01),.004); p.box('iron',(.36,1.08,.10),(.05,.30,.06),.01); p.box('rust',(0,1.75,.08),(.46,.36,.012),.003)
for i,(x,y,c,a) in enumerate(((-.25,1.35,'ochre',12),(-.12,1.22,'coral',-9),(.12,1.38,'mint',5),(-.3,1.1,'cream',-16))): p.box(c,(x,y,.08),(.16,.11,.006),.001,(0,0,a))
for i in range(3): p.box('iron',(-.47,.45+.68*i,.085),(.09,.13,.03),.008)
p.box('iron',(0,2.52,.07),(.16,.16,.12)); p.box('red',(0,2.50,.15),(.10,.13,.07),.015,slot='PaintedGlow'); p.done(F)
# shopfront, modular in x: a 1 m bay (stall riser, window frame, transom), pilasters at the ends, a door bay, a sign fascia
p=Prop('Shop_Bay')
p.box(W,(0,.24,.06),(1,.48,.12),ring=0,slot='Fabric',b=.004); 
for s in (-.25,.25): p.box(g8,(s,.25,.13),(.40,.30,.02),.008,slot='Fabric')
p.box('walnut',(0,.52,.09),(1,.09,.20),.015,ring=0); p.box('walnut',(0,2.78,.06),(1,.10,.12),.012,ring=0); p.box('walnut',(0,2.24,.06),(1,.06,.08),.01,ring=0); p.box('walnut',(.5,1.65,.05),(.05,2.2,.08),.01); p.box('walnut',(-.5,1.65,.05),(.05,2.2,.08),.01); p.box('walnut',(0,2.51,.05),(.035,.5,.06),.006); p.done(F)
p=Prop('Shop_Fascia'); p.box(W,(0,3.10,.10),(1,.52,.14),ring=0,slot='Fabric',b=.004); p.box('gold',(0,3.31,.175),(1,.02,.012),.002,ring=0); p.box('gold',(0,2.89,.175),(1,.02,.012),.002,ring=0); p.box('walnut',(0,3.41,.16),(1,.11,.30),.02,ring=0); p.done(F)
p=Prop('Shop_Pilaster'); p.box(W,(0,1.55,.09),(.26,3.1,.18),.02,slot='Fabric'); p.box(g8,(0,.24,.12),(.32,.48,.24),.02,slot='Fabric'); p.box('gold',(0,2.72,.12),(.31,.06,.23),.01); p.box(g8,(0,3.12,.18),(.24,.56,.30),.03,slot='Fabric',taper=(1,1.35)); p.box(g6,(0,1.60,.185),(.14,1.9,.012),.004,slot='Fabric'); p.done(F)
p=Prop('Shop_Door'); door(p,'walnut',w=.96); 
for s in (-1,1): p.box('walnut',(s*.56,1.30,.05),(.14,2.6,.10),.015)
p.box('walnut',(0,2.28,.06),(1.0,.09,.10),.012); p.box('beer',(0,2.53,.04),(.96,.40,.03),.006,slot='PaintedGlow'); p.box('walnut',(0,2.78,.06),(1.26,.10,.12),.012); p.box('cream',(.02,1.72,.112),(.26,.12,.012),.003,(0,0,-4)); p.box('oxblood',(.02,1.72,.119),(.20,.035,.006),.001,(0,0,-4)); p.done(F)
p=Prop('Lamp_Goose'); p.tube('iron',[(0,0,0),(0,.02,.16),(0,.14,.34),(0,.12,.52),(0,-.02,.60)],.018,6); p.cyl('iron',(0,0,0),.06,.03,8,rot=(90,0,0)); p.lathe(['teal','teal'],(0,-.20,.60),[(.19,0,.9),(.06,.14,.3),(.03,.19,.3)],12); p.ball('cream',(0,-.19,.60),(.06,.05,.06),8,5,slot='PaintedGlow'); p.done(F)
# ── roof and iron ──
def escape():
    p=Prop('FireEscape')
    p.box('iron',(0,.0,.60),(2.8,.05,1.06),.01,wear=.8)
    for i in range(11): p.box('char',(0,.03,.14+.095*i),(2.74,.02,.03),.004,ring=0)
    for x in (-1.38,1.38): p.box('iron',(x,.98,.60),(.05,.05,1.06),.01); [p.rod('iron',(x,0,z),(x,1.0,z),.018,5) for z in (.10,.60,1.10)]
    for y in (.52,1.0): p.box('iron',(0,y,1.10),(2.80,.05,.05),.01)
    for i in range(1,12): p.rod('iron',(-1.38+.23*i,0,1.10),(-1.38+.23*i,1.0,1.10),.012,4)
    for x in (-1.1,1.1): p.rod('iron',(x,-.02,1.0),(x,-.85,.02),.022,5)
    for z in (.42,.92): p.rod('iron',(-1.0,.05,z),(.95,3.2,z),.026,5)
    for i in range(11): t=(i+.7)/11.4; p.box('char',(-1.0+1.95*t,.05+3.15*t,.67),(.20,.025,.48),.004)
    p.box('rust',(1.05,.16,.30),(.40,.24,.26),.012); p.ball('leaf',(1.05,.40,.30),(.22,.17,.15),7,5,.3); p.done(F)
escape(); Prop.lite=True; escape(); Prop.lite=Prop.slim=False
p=Prop('Roof_WaterTower')
for x in (-1,1):
    for z in (-1,1): p.rod('iron',(x*1.15,0,z*1.15),(x*.95,2.5,z*.95),.07,6,wear=.8)
    p.rod('iron',(x*1.1,.5,-1.05),(x*1.0,2.2,1.0),.03,5); p.rod('iron',(-1.05,.5,x*1.1),(1.0,2.2,x*1.0),.03,5)
p.box('walnut',(0,2.55,0),(2.7,.14,2.7),.03); p.lathe(['wood','iron','wood','wood','iron','wood','wood','iron','wood'],(0,2.6,0),[(1.34,0,.3),(1.35,.25,.3),(1.38,.33,.5),(1.34,.42,.1),(1.32,1.3,.1),(1.35,1.38,.5),(1.31,1.46,.1),(1.28,2.35,.1),(1.31,2.43,.5),(1.27,2.6,.3)],16)
p.lathe('teal',(0,5.18,0),[(1.52,0,.9),(1.45,.10,.3),(.12,1.25,.4),(.05,1.42)],12); p.rod('iron',(1.36,2.6,.2),(1.36,5.3,.2),.02,4); p.rod('iron',(1.36,2.6,-.2),(1.36,5.3,-.2),.02,4); [p.rod('iron',(1.36,2.8+.3*i,-.2),(1.36,2.8+.3*i,.2),.015,4) for i in range(8)]; p.done(F)
p=Prop('Roof_AC'); p.box('tin',(0,.62,0),(1.6,.95,1.1),.03); p.box('char',(0,.07,0),(1.4,.14,.9)); 
for i in range(7): p.box('iron',(0,.30+.10*i,.555),(1.36,.045,.03),.006,(20,0,0))
p.cyl('steel',(-.3,1.09,0),.40,.14,14); p.cyl('black',(-.3,1.225,0),.33,.01,14); [p.box('iron',(-.3,1.24,0),(.72,.02,.05),.004,(0,45*i,0)) for i in range(4)]; p.tube('tin',[(.45,1.0,0),(.45,1.45,0),(.45,1.65,.12),(.45,1.62,.40)],.13,8); p.done(F)
p=Prop('Roof_Bulkhead'); p.box(W,(0,1.4,0),(2.4,2.8,2.7),.03,slot='Wall'); p.box('char',(0,2.92,0),(2.62,.14,2.95),.03); p.box('rust',(0,1.05,1.38),(.95,2.1,.06),.012); p.box('iron',(.32,1.05,1.43),(.05,.2,.06),.01); p.box('iron',(0,2.32,1.45),(.16,.12,.14)); p.box('beer',(0,2.24,1.47),(.10,.05,.10),.01,slot='PaintedGlow'); p.done(F)
p=Prop('Roof_Antenna'); p.rod('iron',(0,0,0),(0,4.9,0),.035,6); [p.rod('iron',(s[0]*.6,0,s[1]*.45),(0,2.6,0),.012,4) for s in ((1,1),(-1,1),(0,-1.1))]
for i in range(6): L_=.7-.07*i; p.rod('tin',(-L_,3.0+.28*i,0),(L_,3.0+.28*i,0),.012,4)
p.box('steel',(0,.28,.0),(.5,.5,.4)); p.ball('red',(0,5.02,0),.08,7,5,slot='TailLight'); p.lathe('cream',(.35,1.7,.2),[(.05,0),(.30,.10,.6),(.32,.12,.6),(.03,.04)],12,(70,30,0)); p.done(F)
p=Prop('Roof_Coop')                                      # pigeon coop, laundry line, deck chair: somebody lives up here
p.box('pine',(-1,.75,0),(1.3,1.0,1.0),.02); p.box('oxblood',(-1,1.33,0),(1.5,.10,1.25),.02,(8,0,0)); p.box('black',(-1,.80,.505),(1.0,.6,.02),.004); [p.rod('pine',(-1.45+.18*i,.5,.52),(-1.45+.18*i,1.1,.52),.012,4) for i in range(6)]; [p.box('oak',(-1+s*.55,.13,z),(.08,.26,.08)) for s in (-1,1) for z in (-.4,.4)]
for i in range(3): p.ball(('tin','steel','white')[i],(-1.3+.3*i,1.50,.1*i),(.07,.07,.11),6,4); p.ball('steel',(-1.3+.3*i,1.58,.09+.1*i),.035,6,4)
p.rod('pine',(.1,0,-.5),(.1,1.9,-.5),.035,6); p.rod('pine',(2.0,0,-.5),(2.0,1.9,-.5),.035,6); p.rod('cream',(.1,1.8,-.5),(2.0,1.8,-.5),.008,4)
for i,c in enumerate(('oxblood','cream','teal','navy')): p.box(c,(.45+.40*i,1.48-.03*(i%2),-.5),(.30,.60+.06*(i%2),.02),.004,(0,0,p.r.uniform(-3,3)))
p.box('coral',(1.0,.42,.45),(.55,.04,.9),.01,(-22,30,0)); p.box('coral',(1.28,.75,.02),(.55,.04,.6),.01,(-64,30,0)); [p.box('oak',(1.0+x,.2,.45+z),(.05,.42,.05)) for x in (-.25,.25) for z in (-.3,.3)]; p.done(F)
finish('Facade.blend')
