"""Set pieces for the encounter areas (CityGenerator.Areas.cs): petrol station, ball court, scrapyard, churchyard, container yard,
food court, night market, block party, roadworks and the waterfront. Front = +z, base at y 0, metres.
blender-launcher -b --factory-startup --python-exit-code 1 --python ArtSource/PaintedWorld/areas.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Painted'; G='PaintedGloss'; L='PaintedGlow'
rad=math.radians
def text(p,c,x,y,z,w,h=.05,n=3,slot=None):
    for i in range(n): p.box(c,(x+p.r.uniform(-.04,.04)*w,y-i*h*1.7,z),(w*p.r.uniform(.6,1),h,.012),.002,slot=slot)
def crown(p,parts,cols):
    for i,(x,y,z,r) in enumerate(parts): p.ball(cols[i%len(cols)],(x,y,z),(r,r*.82,r),8,5,.13,(0,37*i,0),wear=0)
# ───────────── petrol station
p=Prop('A_Canopy')
for x in (-3.4,3.4): p.box('cream',(x,2.1,0),(.36,4.2,.36),.03); p.box('oxblood',(x,.55,0),(.44,1.1,.44),.03); p.box('char',(x,.06,0),(.7,.12,.7),.02)
p.box('cream',(0,4.45,0),(9.4,.5,5.6),.05); p.box('oxblood',(0,4.45,2.83),(9.44,.34,.06),.01); p.box('oxblood',(0,4.45,-2.83),(9.44,.34,.06),.01); [p.box('oxblood',(s*4.73,4.45,0),(.06,.34,5.6),.01) for s in (-1,1)]
for x in (-3,-1,1,3): p.box('white',(x,4.185,.9),(1.1,.04,.5),.01,slot=L); p.box('white',(x,4.185,-1.1),(1.1,.04,.5),.01,slot=L)
p.slab('gold',[(-.9,-.13),(-.5,.13),(.7,.13),(1.1,-.13)],.05,(-2.6,4.45,2.88),slot=L); text(p,'cream',.6,4.45,2.875,2.6,.16,1,slot=L); p.done(F)
p=Prop('A_Pump'); p.box('char',(0,.08,0),(.86,.16,.6),.02); p.box('oxblood',(0,.75,0),(.7,1.2,.42),.04); p.box('cream',(0,1.05,.215),(.56,.5,.02),.006); p.box('black',(0,1.13,.23),(.42,.14,.012),.003); [p.box('gold',(-.13+.09*i,1.13,.238),(.05,.08,.006),.001,slot=L) for i in range(4)]
text(p,'char',0,.98,.23,.4,.02,3); p.box('cream',(0,1.45,0),(.74,.14,.46),.03); p.lathe('cream',(0,1.55,0),[(.10,0),(.21,.12),(.21,.26),(.10,.38)],12,slot=L,sq=.5); p.rod('gold',(0,1.5,0),(0,1.58,0),.06)
for s in (-1,1): p.box('black',(s*.38,1.0,.05),(.07,.24,.12),.015); p.tube('black',[(s*.40,.95,.05),(s*.55,.5,.1),(s*.52,.22,.12),(s*.42,.4,.16),(s*.38,.9,.16)],.022,6)
p.done(F)
p=Prop('A_PriceSign'); [p.box('steel',(x,1.9,0),(.14,3.8,.14)) for x in (-.7,.7)]; p.box('oxblood',(0,4.3,0),(2.0,1.0,.3),.05); p.box('gold',(0,4.3,.16),(1.7,.5,.02),.01,slot=L); p.box('cream',(0,3.0,0),(1.8,1.3,.24),.04)
for i,c in enumerate(('red','green','navy')): p.box(c,(-.55,3.42-.4*i,.13),(.45,.26,.02),.005); [p.box('char',(.05+.22*k,3.42-.4*i,.13),(.15,.26,.02),.004) for k in range(4)]
p.done(F)
p=Prop('A_Kiosk'); p.box('cream',(0,1.5,0),(5.0,3.0,3.0),.05); p.box('oxblood',(0,3.1,.1),(5.4,.34,3.5),.05); p.box('teal',(0,.35,1.52),(5.04,.7,.05),.01); p.box('amber',(-.75,1.6,1.51),(2.8,1.5,.03),.01,slot=L)
for i in range(5): p.box('wood',(-2.15+.7*i,1.6,1.55),(.07,1.56,.06),.01)
p.box('wood',(-.75,2.4,1.55),(2.9,.09,.07),.01); p.box('wood',(-.75,.83,1.58),(2.9,.08,.12),.01)
for i in range(14): p.box(('red','teal','gold','blue','coral')[i%5],(-1.95+.18*i,1.12+(.0 if i%2 else .04),1.535),(.12,.32,.02),.004)
p.box('green',(1.55,1.05,1.53),(.95,2.1,.06),.015); p.box('amber',(1.55,1.45,1.57),(.6,.8,.02),.006,slot=L); p.rod('brass',(1.2,1.0,1.58),(1.2,1.25,1.58),.02); p.box('sky',(-1.75,.55,1.8),(.8,.95,.5),.03); p.box('white',(-1.75,.72,2.06),(.6,.4,.02),.005,slot=L)
p.box('tin',(1.5,3.45,-.6),(.9,.5,.8),.04); text(p,'cream',0,3.1,1.86,2.4,.17,1,slot=L); p.done(F)
p=Prop('A_TyreStack')
for i,(x,z,y) in enumerate(((0,0,0),(.03,-.02,.21),(-.02,.03,.42),(.66,.12,0),(.63,.1,.21),(.28,-.6,0))): p.ring('rubber',(x,y+.11,z),.225,.105,12,6,wear=.1); p.ring('char',(x,y+.11,z),.13,.02,10,4)
p.done(F)
# ───────────── ball court
p=Prop('A_Hoop'); p.box('iron',(0,.12,-.6),(.9,.24,1.0),.03); p.tube('navy',[(0,.2,-.6),(0,2.6,-.6),(0,3.25,-.15),(0,3.3,.2)],.075,8); p.box('white',(0,3.45,.26),(1.7,1.05,.05),.015); p.box('coral',(0,3.25,.292),(.62,.46,.01),.002); p.box('white',(0,3.25,.298),(.52,.36,.01),.002)
p.ring('coral',(0,3.05,.56),.24,.02,14,5)
for i in range(9):
    a=2*pi*i/9; p.rod('cream',(.23*cos(a),3.04,.56+.23*sin(a)),(.13*cos(a+.35),2.62,.56+.13*sin(a+.35)),.008,3)
p.done(F)
p=Prop('A_ChainFence'); [p.rod('steel',(x,0,0),(x,3.0,0),.035,6) for x in (-1.0,1.0)]; [p.rod('steel',(-1,y,0),(1,y,0),.022,5) for y in (.08,1.5,2.96)]
for i in range(-6,14):
    a=max(-1,-1+.3*i-1.0+.0); 
    x0=-1+.3*i-1.44; x1=x0+2.88
    def seg(xa,ya,xb,yb):
        t0=max(0,(-1-xa)/(xb-xa)) if xb>xa else 0; t1=min(1,(1-xa)/(xb-xa))
        if t1>t0: p.rod('tin',(xa+(xb-xa)*t0,ya+(yb-ya)*t0,0),(xa+(xb-xa)*t1,ya+(yb-ya)*t1,0),.006,3,wear=0)
    seg(x0,.08,x1,2.96); 
    X0,X1=x1,x0
    t0=max(0,(X0-1)/(X0-X1)); t1=min(1,(X0+1)/(X0-X1))
    if t1>t0: p.rod('tin',(X0+(X1-X0)*t0,.08+2.88*t0,0),(X0+(X1-X0)*t1,.08+2.88*t1,0),.006,3,wear=0)
p.done(F)
p=Prop('A_Bleacher')
for i in range(3): p.box(('oak','pine','oak')[i],(0,.42+.38*i,-.55*i+.55),(4.0,.06,.34),.01); p.box('wood',(0,.2+.38*i,-.55*i+.28),(4.0,.05,.26),.01)
for x in (-1.8,0,1.8): p.rod('steel',(x,0,.62),(x,1.15,-.62),.035,6); p.rod('steel',(x,0,-.62),(x,1.15,-.62),.035,6); p.rod('steel',(x,.05,-.6),(x,.05,.7),.03,5)
p.cyl('red',(.7,.45,.55),.04,.13,8,slot=G); p.box('paper',(-1.1,.82,0),(.3,.02,.22),.003,(0,20,0)); p.done(F)
p=Prop('A_FloodLight'); p.lathe('iron',(0,0,0),[(.2,0,.8),(.2,.1,.8),(.09,.25)],8); p.rod('steel',(0,.2,0),(0,6.2,0),.07,7,r2=.05); p.box('steel',(0,6.2,.1),(1.5,.08,.08))
for x in (-.5,.5): 
    with p.at((x,6.25,.2),(28,0,0)): p.box('char',(0,0,0),(.6,.44,.2),.03); p.box('white',(0,0,.105),(.52,.36,.02),.005,slot=L)
p.done(F)
# ───────────── scrapyard, container yard
def wreck(name,col,crush):
    p=Prop(name); p.box(col,(0,.55,0),(1.75,.5,4.1),.07,(1.5,0,1)); p.box(col,(0,.95*crush+.1,-.25),(1.5,.5*crush,1.9),.08,(-3,0,3),taper=(.8,.7)); p.box('black',(0,.95*crush+.1,-.25),(1.54,.28*crush,1.6),.02,(-3,0,3),taper=(.85,.75))
    p.box('rust',(.2,.83,1.45),(1.2,.05,1.0),.01,(12,6,2)); p.box('char',(0,.5,2.05),(1.3,.26,.08),.02); [p.ring('rubber',(s*.8,.3,z),.2,.1,10,5,rot=(0,0,90),wear=.1) for s,z in ((-1,1.3),(1,-1.3))]; [p.cyl('rust',(s*.72,.3,z),.17,.12,8,rot=(0,0,90)) for s,z in ((1,1.3),(-1,-1.3))]
    p.lathe('tin',(-.6,.55,2.08),[(.1,0),(.13,.03),(.05,.04)],8,(90,0,0)); p.done(F)
wreck('A_WreckA','teal',.9); wreck('A_WreckB','ochre',.55)
for name,col,col2 in (('A_ContainerA','oxblood','red'),('A_ContainerB','navy','blue')):
    p=Prop(name); w,h,d=6.0,2.6,2.44
    p.box(col,(0,h/2,0),(w-.1,h-.1,d-.1),.02,wear=.3); [p.box('char',(x,h/2,z),(.14,h,.14),.015) for x in (-w/2+.07,w/2-.07) for z in (-d/2+.07,d/2-.07)]; [p.box('char',(0,y,z),(w-.2,.13,.12),.012) for y in (.065,h-.065) for z in (-d/2+.06,d/2-.06)]
    for i in range(16):
        x=-w/2+.36+i*.352; [p.box(col2 if i%5 else col,(x,h/2,z*(d/2-.045)),(.17,h-.28,.05),.008,wear=.6) for z in (-1,1)]
    for z in (-.3,.3,-.9,.9): p.rod('tin',(w/2+.0,.15,z),(w/2+.0,h-.15,z),.022,5)
    p.box('cream',(1.7,1.75,d/2-.005),(1.5,.5,.02),.004); text(p,'char',1.7,1.86,d/2+.008,1.1,.07,2); p.done(F)
p=Prop('A_Forklift'); p.box('gold',(0,.62,-.25),(1.05,.6,1.5),.06); p.box('char',(0,.95,-.75),(.95,.45,.45),.05); p.box('black',(0,1.0,-.2),(.5,.12,.5),.03); p.box('black',(0,1.3,-.42),(.5,.5,.1),.03,(-8,0,0)); [p.rod('char',(x,.9,z),(x*.9,2.1,z*.6-.1),.035,6) for x in (-.45,.45) for z in (.45,-.85)]; p.box('gold',(0,2.12,-.22),(1.0,.06,1.0),.02)
[p.box('char',(x,1.25,.68),(.09,2.4,.12),.012) for x in (-.3,.3)]; [p.box('steel',(x,.14,1.25),(.12,.05,1.1),.01) for x in (-.24,.24)]; p.box('char',(0,.45,.76),(.9,.55,.06),.01)
for s in (-1,1): p.cyl('rubber',(s*.42 if s<0 else .60,.27,.4),.27,.18,12,rot=(0,0,90)) if s>0 else p.cyl('rubber',(-.42,.27,.4),.27,.18,12,rot=(0,0,90)); p.cyl('rubber',(.58 if s>0 else -.42,.22,-.75),.22,.16,12,rot=(0,0,90))
p.lathe('gold',(0,2.15,-.5),[(.07,0),(.07,.1),(.03,.14)],8,slot=L); p.done(F)
p=Prop('A_ScrapHeap')
cols=('rust','tin','steel','teal','oxblood','char','ochre','copper'); r=p.r
for i in range(46):
    a=r.uniform(0,2*pi); q=r.random()**.6; y=(1-q)*1.5*r.uniform(.5,1); p.box(cols[i%8],(q*1.7*cos(a),y+.12,q*1.3*sin(a)),(r.uniform(.25,.95),r.uniform(.05,.35),r.uniform(.2,.7)),.01,(r.uniform(-35,35),r.uniform(0,180),r.uniform(-35,35)))
p.ball('rust',(0,.2,0),(1.55,.95,1.15),9,5,.1,wear=.5); p.ring('rubber',(.7,1.0,.55),.24,.1,10,5,rot=(50,20,0)); p.tube('copper',[(-.6,1.1,.4),(-.5,1.7,.3),(-.1,1.9,.5),(.2,1.5,.8)],.04,6); p.box('white',(-.9,.6,.9),(.6,.8,.55),.05,(14,24,8)); p.done(F)
p=Prop('A_FireBarrel'); p.lathe(['rust','rust','char','rust','rust'],(0,0,0),[(.28,0,.8),(.29,.28,.3),(.30,.31,.8),(.30,.58,.8),(.29,.61,.3),(.29,.86,.9)],12); p.lathe('black',(0,.80,0),[(.26,0),(.27,.02)],12)
for i in range(9): a=i*2.4; k=.05+.018*i; p.lathe(('ochre','gold','coral')[i%3],(k*cos(a),.80,k*sin(a)),[(.05,0),(.07,.08),(.04,.22),(.0,.34+.03*(i%4))],5,(8*cos(a),0,8*sin(a)),slot=L)
for i in range(5): p.box('wood',(.1*cos(i*1.3),.95,.1*sin(i*1.3)),(.05,.42,.05),.008,(20*cos(i),40*i,20*sin(i)))
p.done(F)
p=Prop('A_PalletStack')
for k in range(5): [p.box(('pine','oak')[(i+k)%2],(0+.03*(k%2),.115+.14*k,-.43+.172*i),(1.2,.025,.13),.005,(0,2*(k%3)-2,0)) for i in range(6)]; [p.box('wood',(x,.055+.14*k,0),(.09,.08,1.0),.008,(0,2*(k%3)-2,0)) for x in (-.5,0,.5)]
p.done(F)
p=Prop('A_NetPile'); p.ball('olive',(0,.18,0),(.8,.34,.6),10,5,.16,wear=.05); p.ball('moss',(.5,.14,.25),(.5,.26,.42),9,5,.16,wear=.05)
for i in range(7): p.ball(('coral','gold','coral')[i%3],(-.55+.2*i,.42-.05*abs(i-3),.25*sin(i*2)),.085,7,5)
p.tube('oak',[(-.7,.1,.6),(-.3,.45,.3),(.2,.5,-.1),(.7,.2,-.4)],.035,6); p.ring('oak',(-.75,.06,-.5),.24,.04,14,5); p.ring('oak',(-.75,.13,-.5),.20,.04,14,5); p.done(F)
# ───────────── churchyard
p=Prop('A_ChapelFront'); p.box('stone',(0,2.6,0),(7.0,5.2,1.0),.04,wear=.4); p.slab('stone',[(-3.6,0),(3.6,0),(0,3.6)],1.0,(0,5.2,0),wear=.6)
for s in (-1,1):
    p.box('tin',(s*1.88,7.08,0),(5.5,.2,1.3),.03,(0,0,-45*s)); p.box('stone',(s*3.45,2.4,.45),(.7,4.8,1.0),.05,taper=(.8,.7)); p.box('tin',(s*3.45,4.9,.45),(.8,.16,.9),.02)
    p.slab('amber',[(-.32,-.8),(.32,-.8),(.32,.5),(0,1.0),(-.32,.5)],.05,(s*2.1,2.5,.51),slot=L); p.rod('char',(s*2.1,1.7,.55),(s*2.1,3.45,.55),.03,4); p.rod('char',(s*2.1-.32,2.5,.55),(s*2.1+.32,2.5,.55),.03,4)
p.slab('stone',[(-1.1,0),(1.1,0),(1.1,2.3),(.65,3.0),(0,3.35),(-.65,3.0),(-1.1,2.3)],.3,(0,0,.6),wear=.8); p.slab('oxblood',[(-.8,0),(.8,0),(.8,2.2),(.45,2.75),(0,3.0),(-.45,2.75),(-.8,2.2)],.1,(0,.05,.75)); p.rod('char',(0,.1,.82),(0,2.95,.82),.03,4)
for y in (.6,1.9): [p.box('iron',(s*.42,y,.82),(.7,.07,.03),.006) for s in (-1,1)]
p.lathe('stone',(0,5.9,.45),[(.95,0,.8),(.95,.16,.8),(.8,.18)],14,(90,0,0)); p.lathe(['coral','coral','gold','teal'],(0,5.9,.6),[(.78,0),(.76,.03),(.5,.05),(.25,.06),(.05,.07)],12,(90,0,0),slot=L); [p.rod('char',(0,5.9,.66),(.78*cos(a*pi/4),5.9+.78*sin(a*pi/4),.64),.025,4) for a in range(8)]
p.box('tin',(0,9.4,0),(.14,1.3,.14),.02); p.box('tin',(0,9.6,0),(.7,.14,.14),.02); [p.box('stone',(0,.09*(2-i)+.0,1.0+.35*i),(3.0+.5*i,.18*(3-i)-.0,.4),.02) for i in range(3)]; p.done(F)
p=Prop('A_GraveA'); p.slab('stone',[(-.3,0),(.3,0),(.3,.7),(.18,.9),(-.18,.9),(-.3,.7)],.14,(0,0,0),(-4,0,3),wear=1); text(p,'char',0,.62,.085,.36,.035,3); p.ball('moss',(-.22,.03,.12),(.24,.09,.14),7,4,.2,wear=0); p.done(F)
p=Prop('A_GraveB'); p.box('stone',(0,.12,0),(.7,.24,.5),.03); p.box('stone',(0,.85,0),(.16,1.3,.14),.02,(0,0,-3)); p.box('stone',(0,1.1,0),(.62,.16,.14),.02,(0,0,-3)); p.ring('leaf',(0,1.05,.1),.16,.05,10,5,rot=(80,0,0),wear=0); p.done(F)
p=Prop('A_GraveC'); p.box('stone',(0,.3,0),(1.0,.6,2.0),.05); p.box('tin',(0,.66,0),(1.15,.13,2.15),.03); [p.cyl('cream',(-.3+.2*i,.72,.6+.1*(i%2)),.035,.1+.04*(i%3),7) for i in range(4)]; [p.ball('gold',(-.3+.2*i,.87+.04*(i%3),.6+.1*(i%2)),(.018,.035,.018),5,4,slot=L) for i in range(4)]; p.done(F)
p=Prop('A_IronFence'); [p.rod('char',(-1,y,0),(1,y,0),.022,5) for y in (.25,1.25)]
for i in range(11): x=-1+.2*i; p.rod('char',(x,0,0),(x,1.45,0),.028 if i in (0,10) else .014,4); p.lathe('char',(x,1.45,0),[(.028,0),(.035,.04),(.0,.14)],4)
p.done(F)
# ───────────── food court
p=Prop('A_FoodTruck'); p.box('coral',(0,1.55,0),(4.6,2.1,2.0),.09); p.box('cream',(0,1.0,0),(4.64,.34,2.04),.03); p.box('coral',(2.65,1.05,0),(.95,1.2,1.9),.09); p.box('sky',(2.62,1.95,0),(.72,.75,1.7),.06,taper=(.6,.9)); p.box('char',(.2,.48,0),(5.4,.2,1.8),.03)
for x in (-1.5,2.2): [p.cyl('rubber',(x,.36,z),.36,.24,12,rot=(90,0,0)) for z in (-.98,.74)]; [p.cyl('tin',(x,.36,z),.18,.02,8,rot=(90,0,0)) for z in (.985,)]
p.box('amber',(-.3,1.85,1.005),(2.9,1.0,.03),.01,slot=L); p.box('steel',(-.3,1.3,1.16),(3.1,.06,.4),.012); p.box('wood',(-.3,2.38,1.04),(3.0,.07,.08),.01)
for i in range(7): p.box(('cream','oxblood')[i%2],(-1.62+.44*i,2.52,1.5),(.44,.04,1.1),.006,(17,0,0))
for i in range(6): p.cyl(('red','gold','bottle','cream','red','gold')[i],(-1.4+.42*i,1.33,1.22),.04,.2,7,slot=G)
p.box('char',(-.3,1.68,.98),(.8,.5,.06),.02); p.box('black',(-2.0,1.75,1.02),(.42,.85,.03),.006); text(p,'cream',-2.0,2.05,1.04,.3,.03,5); p.box('tin',(-1.2,2.75,-.3),(.7,.3,.6),.03); p.lathe('tin',(.6,2.6,-.3),[(.12,0),(.12,.4),(.18,.42),(.1,.55)],8); [p.ball('cream',(3.12,1.0,z),(.05,.12,.12),8,5,slot=L) for z in (-.7,.7)]
p.lathe(['ochre','oak'],(.9,2.6,.3),[(.32,0),(.36,.35),(.05,.95)],10); p.ball('coral',(.9,3.3,.3),(.42,.36,.42),9,5,.1); p.done(F)
p=Prop('A_FestoonPost'); p.lathe('iron',(0,0,0),[(.3,0,.8),(.3,.18,.8),(.05,.2)],8); p.rod('wood',(0,.1,0),(0,4.0,0),.055,7); p.ball('brass',(0,4.05,0),.08,7,5); p.done(F)
def festoon(name,span,n,cols,sag):
    p=Prop(name); P=[(-span/2+span*i/(2*n),4.0-sag*4*(i/(2*n))*(1-i/(2*n)),0) for i in range(2*n+1)]; p.tube('black',P,.012,4)
    for i in range(1,2*n,2):
        x,y,z=P[i]; p.cyl('char',(x,y-.1,z),.025,.08,6)
        if n<9: p.lathe(cols[(i//2)%len(cols)],(x,y-.62,z),[(.10,0),(.21,.12),(.23,.26),(.21,.40),(.10,.52)],10,slot=L); p.ring('char',(x,y-.61,z),.1,.012,10,4); p.ring('char',(x,y-.11,z),.1,.012,10,4)
        else: p.ball(cols[(i//2)%len(cols)],(x,y-.15,z),(.055,.075,.055),7,5,slot=L)
    p.done(F)
festoon('A_Lanterns',8.4,6,('red','amber','coral','gold'),.16); festoon('A_Festoon',7.0,11,('gold','cream','amber'),.2)
# ───────────── night market
def stall(name,cloth,goods):
    p=Prop(name); [p.rod('wood',(x,0,z),(x,2.35 if z>0 else 2.6,z),.04,6) for x in (-1.15,1.15) for z in (-.7,.7)]
    for i in range(6):
        p.box(cloth[i%2],(-1.05+.42*i,2.5,0),(.42,.035,1.9),.005,(8,0,0),wear=.3); p.slab(cloth[i%2],[(-.21,.14),(-.21,-.06),(0,-.16),(.21,-.06),(.21,.14)],.02,(-1.05+.42*i,2.28,.96),wear=.3)
    p.box('oak',(0,.82,.25),(2.4,.07,1.0),.012); p.box(cloth[0],(0,.5,.72),(2.36,.62,.04),.01,wear=.4); p.box('wood',(0,.4,-.3),(2.2,.05,.6),.01); p.lathe('gold',(-.55,1.95,.1),[(.05,0),(.1,.05),(.1,.15),(.04,.22)],8,slot=L); p.rod('black',(-.55,2.17,.1),(-.55,2.45,.1),.008,4); p.box('black',(.75,1.75,.66),(.55,.42,.03),.008); text(p,'cream',.75,1.86,.68,.38,.03,3)
    goods(p); p.done(F)
def fruit(p):
    for k,(c,x) in enumerate((('red',-.85),('gold',-.28),('leaf',.3),('coral',.86))):
        p.box('pine',(x,.93,.3),(.5,.16,.62),.012,(9,0,0)); [p.ball(c,(x-.17+.115*(i%4),1.04+.03*(i//4%2),.08+.13*(i//4)),.062,6,4,wear=0) for i in range(16)]
    p.box('pine',(-.5,.55,-.3),(.6,.28,.45),.012); p.lathe('gold',(.5,.42,-.3),[(.2,0),(.26,.18),(.22,.34)],8)
def lamps(p):
    for i in range(7): p.lathe(('teal','amber','oxblood','blue','gold')[i%5],(-1.0+.33*i,.86,.12+.3*(i%2)),[(.05,0),(.10,.05),(.12,.16),(.06,.27),(.03,.33)],9,slot=L if i%2==0 else G)
    [p.box(('purple','coral','teal','ochre')[i],(-.8+.52*i,1.55,-.6),(.44,1.3,.04),.01,(0,0,p.r.uniform(-2,2))) for i in range(4)]; p.box('leather',(.4,.6,-.3),(.8,.35,.4),.04)
def soup(p):
    for x in (-.7,.05): p.lathe('tin',(x,.86,.15),[(.2,0),(.25,.04,.6),(.25,.3,.6),(.27,.32,.8)],12); p.lathe('ochre',(x,1.13,.15),[(.23,0),(.23,.02)],12); p.rod('wood',(x+.05,1.15,.15),(x+.28,1.5,.3),.015,5)
    [p.lathe('cream',(.55+.18*(i%3),.86+.05*(i//3),.45),[(.04,0),(.085,.05,.5)],8) for i in range(9)]; [p.lathe('red',(-.9+.35*i,1.6,.55),[(.05,0),(.1,.1),(.05,.2)],8,slot=L) for i in range(3)]; p.cyl('oxblood',(.9,.0,-.4),.16,.55,9,slot=G)
stall('A_StallA',('oxblood','cream'),fruit); stall('A_StallB',('teal','cream'),lamps); stall('A_StallC',('ochre','oxblood'),soup)
p=Prop('A_Baskets'); 
for i,(x,z,c) in enumerate(((0,0,'red'),(.55,.12,'leaf'),(.2,-.5,'gold'))): p.lathe('oak',(x,0,z),[(.18,0,.4),(.25,.22,.4),(.27,.26,.8)],9); [p.ball(c,(x+.12*cos(k*1.26),.28,z+.12*sin(k*1.26)),.075,6,4,wear=0) for k in range(5)]; p.ball(c,(x,.34,z),.08,6,4,wear=0)
p.done(F)
# ───────────── block party
p=Prop('A_Stage'); p.box('walnut',(0,.45,0),(6.0,.12,3.6),.02); [p.box(('wood','oak')[i%2],(-2.75+.5*i,.52,0),(.48,.03,3.56),.005) for i in range(12)]; p.box('oxblood',(0,.2,1.78),(5.9,.4,.04),.01)
for x in (-2.9,2.9):
    for z in (-1.65,1.65): [p.rod('steel',(x+a,.0,z+b),(x+a,3.6,z+b),.025,4) for a in (-.1,.1) for b in (-.1,.1)]; [p.box('steel',(x,.6+.6*k,z),(.22,.03,.22),.004,(0,45,0)) for k in range(6)]
for z in (-1.65,1.65): p.box('steel',(0,3.65,z),(6.1,.2,.2),.02)
p.box('purple',(0,2.1,-1.72),(5.6,2.9,.05),.01,wear=.2); p.slab('gold',[(.9*cos(a*pi/5+pi/2)*(1 if a%2==0 else .42),.9*sin(a*pi/5+pi/2)*(1 if a%2==0 else .42)) for a in range(10)],.05,(0,2.3,-1.66),slot=L)
for i in range(5): 
    with p.at((-2.2+1.1*i,3.45,1.65),(35,0,0)): p.lathe('char',(0,0,0),[(.12,0),(.14,.25)],8,(90,0,0)); p.lathe(('red','gold','teal','pink','blue')[i],(0,0,.25),[(.12,0),(.12,.02)],8,(90,0,0),slot=L)
p.box('black',(-1.2,.75,-.7),(1.2,.45,.6),.03); [p.cyl('char',(-1.5+.6*i,.98,-.7),.19,.03,12) for i in range(2)]; p.rod('steel',(.9,.53,.6),(.9,1.95,.6),.015,5); p.lathe('char',(.9,1.95,.6),[(.03,0),(.05,.05),(.03,.1)],7); p.done(F)
p=Prop('A_Speaker'); p.box('black',(0,1.0,0),(.95,2.0,.8),.04); 
for y,R in ((.52,.34),(1.32,.26),(1.78,.10)): p.lathe('char',(0,y,.40),[(R,0,.7),(R,.03,.7),(R*.8,.02)],14,(90,0,0)); p.lathe('steel',(0,y,.41),[(R*.75,0),(R*.3,-.0),(R*.25,.03)],12,(90,0,0))
p.box('gold',(0,.05,.41),(.4,.05,.02),.004); p.done(F)
p=Prop('A_KegTable'); p.box('oak',(0,.86,0),(2.2,.06,.8),.012); [p.box('wood',(x,.42,z),(.07,.84,.07),.008) for x in (-1,1) for z in (-.3,.3)]; p.box('oxblood',(0,.6,.4),(2.16,.5,.03),.008)
for x in (-.65,-.05): p.lathe(['tin','steel','tin'],(x,.9,-.05),[(.2,0,.8),(.23,.05,.6),(.23,.45,.6),(.2,.5,.8)],12); p.rod('brass',(x,1.4,-.05),(x,1.55,-.05),.02); p.box('red',(x,1.62,-.05),(.05,.14,.05),.01)
for i in range(14): p.cyl(('red','red','cream')[i%3],(.35+.11*(i%6),.89+(.11 if i>=12 else 0),-.2+.16*(i//6)),.036,.11,7,r2=.043)
p.done(F)
p=Prop('A_PortaLoo'); p.box('blue',(0,1.1,0),(1.1,2.1,1.1),.05); p.box('white',(0,2.24,0),(1.16,.2,1.16),.06,taper=(.8,.8)); p.box('navy',(0,1.05,.56),(.82,1.85,.03),.012); p.box('red',(.28,1.1,.585),(.12,.06,.02),.005,slot=L); [p.box('navy',(0,1.75+.06*i,.58),(.5,.025,.02),.004) for i in range(3)]; p.done(F)
# ───────────── roadworks
p=Prop('A_Digger'); [p.box('rubber',(s*.62,.3,0),(.36,.6,2.1),.12) for s in (-1,1)]; [p.cyl('char',(s*.82-.04,.3,z),.17,.08,9,rot=(0,0,90)) for s in (-1,1) for z in (-.7,0,.7)]; p.box('gold',(0,.95,-.3),(1.5,.6,1.7),.07); p.box('char',(0,.68,0),(1.0,.2,1.2),.03); p.box('gold',(-.35,1.75,.05),(.75,1.2,.95),.05); p.box('sky',(-.35,1.9,.54),(.6,.75,.03),.01,slot=G); p.box('sky',(-.74,1.9,.05),(.03,.7,.7),.01,slot=G); p.box('char',(.35,1.3,-.8),(.7,.25,.6),.04)
p.tube('gold',[(.35,1.0,.45),(.35,2.5,1.25),(.35,2.75,2.0)],.13,6); p.tube('gold',[(.35,2.75,2.0),(.35,1.5,2.7),(.35,.95,2.75)],.10,6); p.rod('steel',(.35,1.4,.7),(.35,2.35,1.35),.05,6)
p.slab('char',[(-.3,.0),(.25,.05),(.35,.45),(.1,.6),(-.25,.5)],.7,(.35,.35,2.7),(0,90,0)); [p.box('steel',(.1+.17*i,.35,2.42),(.07,.06,.2),.01) for i in range(4)]; p.lathe('ochre',(-.35,2.36,0),[(.07,0),(.07,.12),(.03,.16)],8,slot=L); p.done(F)
p=Prop('A_Pit')                                          # a dug-up patch: broken rim, dark earth and pipes painted as depth
r=p.r; pts=[(2.3*cos(a*pi/7)*r.uniform(.86,1.06),1.5*sin(a*pi/7)*r.uniform(.86,1.06)) for a in range(14)]
with p.at((0,.02,0),(-90,0,0)): p.slab('leather',[(x*1.12,y*1.14) for x,y in pts],.03,wear=0); p.slab('walnut',pts,.03,(0,0,.012),wear=0); p.slab('black',[(x*.78,y*.72) for x,y in pts],.03,(0,0,.024),wear=0)
for i,(x,z) in enumerate(pts): p.box(('stone','char','steel')[i%3],(x*1.1,.09,z*1.1),(r.uniform(.4,.8),r.uniform(.1,.2),r.uniform(.25,.45)),.02,(r.uniform(-14,14),r.uniform(0,180),r.uniform(-14,14)))
[p.rod(('copper','tin')[i],(-1.9,.07,-.35+.6*i),(1.9,.07,-.25+.6*i),.075,8) for i in (0,1)]; p.done(F)
p=Prop('A_PipeStack'); 
for i,(z,y) in enumerate(((-.5,.22),(0,.22),(.5,.22),(-.25,.62),(.25,.62),(0,1.02))): p.cyl(('stone','tin','stone')[i%3],(-1.4,y,z),.21,2.8,10,rot=(0,0,-90)); p.lathe('black',(1.402,y,z),[(.15,0),(.15,.004)],10,(0,0,-90))
[p.box('wood',(x,.35,s*.80),(.09,.7,.09),.012) for x in (-1,1) for s in (-1,1)]; p.done(F)
p=Prop('A_SandHeap'); p.ball('pine',(0,-.05,0),(1.25,.85,1.0),11,6,.06,wear=0,cut=(.45,1)); p.ball('oak',(.75,-.05,.3),(.7,.45,.6),9,6,.06,wear=0,cut=(.45,1)); p.rod('wood',(-.3,.6,.2),(-.75,1.6,.55),.02,6); p.box('steel',(-.22,.5,.13),(.24,.34,.03),.01,(-20,30,20)); p.done(F)
p=Prop('A_WorkLight'); [p.rod('gold',(0,1.5,0),(.5*cos(a),0,.5*sin(a)),.025,5) for a in (0.3,2.4,4.5)]; p.rod('steel',(0,1.4,0),(0,2.2,0),.025,6); p.box('gold',(0,2.25,.04),(.7,.36,.14),.03,(12,0,0)); p.box('white',(0,2.24,.13),(.62,.28,.02),.005,(12,0,0),slot=L); p.done(F)
# ───────────── waterfront
p=Prop('A_Rail'); [p.lathe('navy',(x,0,0),[(.09,0,.8),(.09,.1,.8),(.05,.16),(.05,1.0),(.08,1.04,.8),(.0,1.16)],7) for x in (-1.0,)]; [p.rod('navy',(-1,y,0),(1,y,0),.03,6,wear=.6) for y in (.3,.62,.98)]; p.done(F)
p=Prop('A_Mooring'); p.lathe('char',(0,0,0),[(.26,0,.8),(.26,.06,.8),(.15,.1),(.14,.4,.4),(.24,.46,.9),(.22,.56,.9),(.05,.62)],10); p.ring('oak',(0,.22,0),.18,.04,12,5); p.ring('oak',(.02,.3,0),.18,.04,12,5); p.done(F)
p=Prop('A_LifeRing'); p.rod('wood',(0,0,0),(0,1.7,0),.045,6); p.box('oxblood',(0,1.35,.04),(.75,.8,.04),.012); p.ring('coral',(0,1.35,.12),.25,.07,14,6,rot=(90,0,0)); [p.box('cream',(.25*cos(a),1.35+.25*sin(a),.12),(.12,.12,.16),.01,(0,0,rad(1)*0+math.degrees(a))) for a in (.78,2.36,3.93,5.5)]; p.done(F)
def ship(name,hull,L_,house):
    p=Prop(name); w=L_*.16; n=9; V=[];W=[];Fa=[]
    for lvl,(y,k) in enumerate(((-1.6,.72),(.2,1.0),(1.1,1.08))):
        for i in range(n+1):
            t=i/n; bw=w*k*(1-max(0,(t-.62)/.38)**2.2)*(1 if t>.04 else .86); z=-L_/2+L_*t*(1.0+.03*lvl); yy=y+(.9*max(0,t-.55)*lvl)
            V+=[(-bw,yy,z),(bw,yy,z)]; W+=[.25,.25]
    N=2*(n+1); cols=[]
    for lvl in range(2):
        for i in range(n):
            a=lvl*N+2*i; Fa+=[[a,a+2,a+2+N,a+N],[a+1,a+3,a+3+N,a+1+N]]; cols+=[('oxblood' if lvl==0 else hull)]*2
    Fa+=[[2*N+2*i,2*N+2*i+2,2*N+2*i+3,2*N+2*i+1] for i in range(n)]; cols+=['oak']*n; Fa+=[[0,1,N+1,N],[N,N+1,2*N+1,2*N]]; cols+=['oxblood',hull]
    p.mesh(cols,V,Fa,W); [p.tube('cream',[(s*w*1.09*(1-max(0,(t-.62)/.38)**2.2),1.15+1.8*max(0,t-.55),-L_/2+L_*t*1.06) for t in [i/8 for i in range(9)]],.06,5) for s in (-1,1)]
    hz=-L_*.12; p.box('cream',(0,2.1,hz),(w*1.3,1.9,L_*.32),.06); p.box('oxblood',(0,3.1,hz),(w*1.45,.16,L_*.36),.04); p.box('cream',(0,3.95,hz+L_*.04),(w*1.0,1.6,L_*.16),.06); p.box('oxblood',(0,4.82,hz+L_*.04),(w*1.2,.14,L_*.2),.04)
    for s in (-1,1): [p.box('amber',(s*w*.655,2.3,hz-L_*.11+L_*.075*i),(.04,.5,.55),.01,slot=L) for i in range(4)]; p.box('amber',(s*w*.505,4.15,hz+L_*.04),(.04,.6,L_*.11),.01,slot=L)
    p.box('amber',(0,4.15,hz+L_*.122),(w*.85,.6,.04),.01,slot=L); p.lathe(['black','oxblood','cream','oxblood'],(0,4.6 if not house else 3.1,hz-L_*.1),[(.42,0),(.42,1.3),(.42,1.6),(.42,1.9),(.45,2.0,.6)],10); p.rod('wood',(0,4.8,hz+L_*.05),(0,8.2,hz+L_*.05),.06,6); p.ball('red',(0,8.25,hz+L_*.05),.13,7,5,slot=L); p.ball('cream',(0,6.8,hz+L_*.05),.12,7,5,slot=L); p.rod('wood',(0,6.6,hz+L_*.05),(0,2.9,L_*.44),.03,4)
    for s in (-1,1): [p.ring('rubber',(s*w*1.12*(1-max(0,(t-.62)/.38)**2.2),.55,-L_/2+L_*t),.3,.12,10,5,rot=(0,0,90),wear=0) for t in (.15,.35,.55)]
    p.box('pine',(w*.35,1.55,L_*.2),(1.0,.7,1.0),.03); p.box('oak',(-w*.3,1.45,L_*.17),(.8,.6,.8),.03); p.done(F)
ship('A_Tug','teal',13,False); ship('A_Trawler','navy',17,False)
p=Prop('A_BaitShack'); [p.box(('teal','mint','teal','teal')[i%4],(-1.55+.31*i,1.25,0),(.3,2.5,2.4),.012,wear=.7) for i in range(11)]; p.box('amber',(-.45,1.55,1.215),(1.5,.8,.03),.01,slot=L); p.box('oak',(-.45,1.08,1.36),(1.8,.07,.4),.012); [p.box('wood',(-1.2+.75*i,1.55,1.24),(.06,.86,.05),.008) for i in range(3)]; p.box('walnut',(1.05,1.0,1.22),(.8,1.95,.05),.012)
for s in (-1,1): p.box('oxblood',(0,2.95,s*.72),(3.8,.07,1.7),.012,(s*30,0,0))
p.slab('cream',[(-1.0,-.2),(1.0,-.2),(1.0,.2),(-1.0,.2)],.05,(-.4,2.3,1.27)); p.slab('coral',[(-.45,0),(-.15,.13),(.3,.05),(.5,.14),(.5,-.14),(.3,-.05),(-.15,-.13)],.03,(-.4,2.3,1.31)); p.lathe('gold',(1.05,2.25,1.35),[(.04,0),(.13,.05),(.05,.18)],8,slot=L); p.done(F)
p=Prop('A_CrabPots')
for i,(x,y,z) in enumerate(((0,0,0),(.75,0,.1),(.3,.42,.05))):
    p.box('oak',(x,y+.03,z),(.66,.05,.5),.01); [p.tube('leather',[(x+k,y+.05+.23*sin(q*pi/6),z+.23*cos(q*pi/6)) for q in range(7)],.018,4) for k in (-.3,0,.3)]; [p.rod('oak',(x-.32,y+.05+.22*sin(a),z+.22*cos(a)),(x+.32,y+.05+.22*sin(a),z+.22*cos(a)),.014,4) for a in (.1,.6,1.1,1.6,2.1,2.6,3.0)]
p.ball('coral',(-.45,.1,.3),.11,7,5); p.done(F)
finish('Areas.blend')
