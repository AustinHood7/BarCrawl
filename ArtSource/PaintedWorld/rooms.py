"""Shop and bar interiors seen through the street windows (CityGenerator.Rooms.cs). Metres, front = +z towards the street.
R_B*: 2 m wide wall units, back on z=0. R_M*: things standing on the floor. R_D*: 1.1 m window displays, base at 0. R_C*: hung from y=0.
blender-launcher -b --factory-startup --python-exit-code 1 --python ArtSource/PaintedWorld/rooms.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Painted'; G='PaintedGloss'; L='PaintedGlow'; Prop.slim=True
BRIGHT=('red','teal','gold','blue','coral','cream','green','purple','ochre','mint','pink')
def frame(p,c,w=1.96,h=2.3,d=.38,ys=(.12,.55,.98,1.41,1.84),back=None):
    p.box(back or mixc(c,'black',.45),(0,h/2,.03),(w,h,.05),.008); p.box(c,(0,h-.03,d/2),(w,.06,d),.012)
    for x in (-w/2+.025,0,w/2-.025): p.box(c,(x,h/2,d/2),(.05,h,d),.01)
    for y in ys: p.box(c,(0,y,d/2),(w,.045,d),.008)
def lines(p,c,x,y,z,w,n=3,h=.03,slot=None):
    for i in range(n): p.box(c,(x+p.r.uniform(-.04,.04)*w,y-i*h*1.9,z),(w*p.r.uniform(.55,1),h,.008),.001,slot=slot)
class plain:                                              # small stock in quantity: blocks without bevels
    def __enter__(s): Prop.lite=True
    def __exit__(s,*a): Prop.lite=False
def tin(p,x,y,z,r=.05,h=.13):
    c=p.r.choice(BRIGHT); p.lathe([c,'cream' if p.r.random()<.6 else c,c],(x,y,z),[(r,0,.3),(r,h*.3,0),(r,h*.72,0),(r*.98,h,.3)],7)
def packet(p,x,y,z,w,h,d):
    with plain(): p.box(p.r.choice(BRIGHT),(x,y+h/2,z),(w,h,d)); p.box('cream',(x,y+h*.6,z+d/2),(w*.7,h*.28,.006))
def jar(p,x,y,z,c): p.lathe([c,c,'brass'],(x,y,z),[(.05,0,.2),(.055,.02),(.05,.15),(.045,.18,.3)],8,slot=G)
def fruit(p,c,x,y,z,w,d,r=.05):
    nx=max(2,int(w/(r*1.9))); nz=max(2,int(d/(r*1.9)))
    for i in range(nx):
        for k in range(nz): p.ball(c,(x-w/2+(i+.5)*w/nx+p.r.uniform(-.01,.01),y+p.r.uniform(0,.03),z-d/2+(k+.5)*d/nz),r,6,4,.08,wear=0)

# ───────── wall units
p=Prop('R_BGoods'); frame(p,'oak')
for y in (.145,.575,1.005,1.435,1.865):
    x=-.90
    while x<.90:
        if p.r.random()<.5:
            n=p.r.randint(2,4)
            for i in range(n):
                if x+.055<.93 and abs(x)>.05: tin(p,x+.05,y,.27,.048,.14)
                x+=.105
        else:
            w=p.r.uniform(.13,.2)
            if x+w<.94: packet(p,x+w/2,y,.24,w*.94,p.r.uniform(.22,.34),.16)
            x+=w+.015
p.done(F)
p=Prop('R_BBooks'); frame(p,'walnut',ys=(.12,.48,.84,1.20,1.56,1.92))
for y in (.145,.505,.865,1.225,1.585,1.945):
    x=-.92
    while x<.92:
        w=p.r.uniform(.03,.07); h=p.r.uniform(.2,.29)
        if x+w<.93 and not -.05<x+w/2<.05:
            with plain(): p.box(p.r.choice(BRIGHT+('oxblood','navy','walnut','olive')),(x+w/2,y+h/2,.24),(w*.94,h,.2),.004,(0,0,p.r.choice((0,0,0,0,-6))))
        x+=w
        if p.r.random()<.05: x+=.12
p.box('gold',(0,2.4,.2),(1.2,.18,.05),.01); lines(p,'oxblood',0,2.41,.232,.9,1,.06); p.done(F)
p=Prop('R_BWashers')
for x in (-.66,0,.66):
    p.box('white',(x,.47,.32),(.63,.94,.62),.025); p.box('sky',(x,.86,.636),(.56,.12,.015),.004); p.ring('steel',(x,.44,.64),.2,.035,14,5,(90,0,0),slot=G); p.lathe(['navy','navy'],(x,.44,.62),[(.19,0),(.17,.03),(.05,.05)],12,(90,0,0),slot=G)
    p.cyl('red',(x+.2,.86,.645),.025,.02,7,rot=(90,0,0)); p.box('cream',(x-.12,.86,.648),(.2,.05,.01),.002)
    p.box('white',(x,1.52,.3),(.63,.98,.58),.025); p.ring('steel',(x,1.52,.6),.22,.03,14,5,(90,0,0),slot=G); p.lathe([p.r.choice(('coral','mint','gold')),'navy'],(x,1.52,.58),[(.21,0),(.19,.02),(.04,.03)],12,(90,0,0),slot=G)
p.box('teal',(0,2.18,.1),(2.0,.22,.14),.02); lines(p,'cream',0,2.19,.176,1.5,1,.08); p.done(F)
p=Prop('R_BMirrors'); p.box('mint',(0,.45,.2),(2.0,.12,.4),.02); p.box('walnut',(0,.25,.16),(1.9,.4,.3),.015)
for x in (-.5,.5):
    p.box('gold',(x,1.35,.03),(.78,1.2,.06),.02); p.box('sky',(x,1.35,.062),(.66,1.08,.012),.003,slot=G); p.box('white',(x-.12,1.45,.07),(.05,.7,.004),.001,(0,0,-22),slot=G)
    for i in range(5): p.ball('cream',(x-.28+.14*i,2.02,.09),.035,6,4,slot=L)
    for i in range(4): jar(p,x-.24+.15*i,.51,.2,('teal','red','amber','blue')[i])
p.box('cream',(0,.53,.3),(.2,.04,.14),.01); p.done(F)
p=Prop('R_BTools'); p.box('pine',(0,1.45,.03),(1.96,1.5,.05),.01); p.box('oak',(0,.82,.28),(1.96,.08,.56),.015); [p.box('wood',(x,.4,.28),(.09,.8,.5),.012) for x in (-.9,0,.9)]; p.box('wood',(0,.25,.28),(1.9,.05,.5),.008)
for i,x in enumerate((-.82,-.62,-.42)): p.rod('oxblood' if i%2 else 'gold',(x,1.15,.08),(x,1.35,.08),.022,6); p.rod('steel',(x,1.35,.08),(x,1.62,.08),.011,5)
for i,x in enumerate((-.12,.12)): p.rod('oak',(x,1.1,.08),(x,1.55,.08),.018,6); p.box('steel',(x,1.58,.09),(.18,.07,.06),.012)
p.ring('steel',(.52,1.72,.08),.17,.018,14,5,(90,0,0)); p.slab('tin',[(-.25,-.02),(.22,-.07),(.22,.07),(-.25,.03)],.012,(.6,1.25,.08)); p.box('red',(.86,1.25,.09),(.12,.09,.05),.02)
for i in range(4): p.ring(('coral','gold','teal','cream')[i],(-.75+.45*i,1.98,.1),.13,.03,12,5,(90,0,0))
for i in range(6): p.box(p.r.choice(BRIGHT),(-.8+.32*i,.95,.2),(.26,.18,.24),.012)
for i in range(4): p.box(('red','teal','char','ochre')[i],(-.68+.45*i,.42,.3),(.34,.28,.34),.02)
p.done(F)
p=Prop('R_BOven'); p.box('cream',(0,1.1,.1),(2.0,2.2,.18),.01); 
for r_ in range(6):
    for i in range(8): 
        if p.r.random()<.35: p.box('teal',(-.875+.25*i,.2+.3*r_,.192),(.23,.27,.008),.002)
p.box('oxblood',(-.45,.55,.45),(1.0,1.1,.7),.03); p.box('steel',(-.45,1.05,.55),(1.02,.08,.72),.012); p.box('steel',(-.45,1.4,.42),(1.0,.55,.62),.03,slot=G); p.box('beer',(-.45,1.38,.74),(.72,.24,.02),.005,slot=L); p.rod('brass',(-.8,1.2,.78),(-.1,1.2,.78),.015,5); p.tube('steel',[(-.45,1.65,.35),(-.45,2.6,.35),(-.45,2.8,.1)],.11,8)
p.box('walnut',(.55,1.0,.35),(.9,.07,.5),.012); p.box('teal',(.55,.5,.35),(.86,.95,.46),.02)
for i in range(4): p.box('paper',(.45,1.06+.055*i,.35),(.4,.05,.4),.006,(0,p.r.uniform(-8,8),0))
for i in range(3): p.lathe('white',(.85,1.04+.045*i,.35),[(.05,0),(.09,.05),(.08,.05)],8,slot=G)
for i in range(3): p.box('black',(.05+.45*i,2.0,.21),(.42,.55,.03),.006); lines(p,'cream',.05+.45*i,2.15,.23,.3,5,.022); p.box('gold',(.05+.45*i,2.2,.23),(.2,.04,.008),.001)
p.done(F)
p=Prop('R_BCloth'); frame(p,'oak',ys=(.12,.7,1.28,1.86))
for y in (.15,.73,1.31):
    for i in range(6):
        for k in range(3 if p.r.random()<.8 else 2):
            c=p.r.choice(BRIGHT+('navy','oxblood','olive')); x=-.81+.325*i; p.lathe([c,'paper'],(x,y+.08+.15*k,.05),[(.07,0),(.074,.33),(.02,.332)],8,rot=(90,0,0))
for i in range(5): p.box(BRIGHT[i],(-.7+.35*i,1.95,.2),(.28,.12+.03*(i%3),.26),.015)
p.done(F)
def bouquet(p,x,y,z,c,s=1):
    p.lathe('tin' if p.r.random()<.5 else 'teal',(x,y,z),[(.10*s,0,.3),(.13*s,.26*s,.5)],9)
    Prop.lite=True
    for i in range(7):
        a=i*2.4; q=.045*math.sqrt(i)*s; h=y+(.44+p.r.uniform(-.05,.08))*s; X=x+q*cos(a)*1.5; Z=z+q*sin(a)*1.5
        p.rod('leaf',(x+q*cos(a)*.6,y+.24*s,z+q*sin(a)*.6),(X,h,Z),.008*s,3); p.ball(c,(X,h,Z),(.05*s,.04*s,.05*s),6,4,.15,wear=0); p.box('gold',(X,h+.03*s,Z+.02),(.03*s,.03*s,.03*s))
    p.ball('leaf',(x,y+.30*s,z),(.14*s,.08*s,.14*s),7,4,.3,wear=0); Prop.lite=False
FL=('red','pink','gold','white','purple','coral')
p=Prop('R_BFlowers')
for k,(y,z) in enumerate(((.12,.62),(.48,.4),(.84,.18))):
    p.box('pine',(0,y,z),(1.96,.05,.26),.01); p.box('wood',(0,y-.1,z-.05),(1.9,.16,.05),.008)
    for i in range(5): bouquet(p,-.78+.39*i,y+.025,z,FL[(i*2+k)%6],.86)
p.box('green',(0,1.8,.03),(1.96,1.1,.05),.01)
for i in range(4): p.tube('leaf',[(-.75+.5*i,2.3,.1),(-.7+.5*i,2.0,.16),(-.78+.5*i,1.65,.12)],.03,5); [p.ball('leaf',(-.75+.5*i+p.r.uniform(-.1,.1),2.28-.13*j,.14),(.13,.07,.08),5,3,.3,wear=0) for j in range(4)]
p.done(F)
p=Prop('R_BScreens'); frame(p,'steel',ys=(.12,.72,1.32,1.9),d=.5)
for y in (.145,.745,1.345):
    for i in range(3):
        x=-.63+.63*i; w=p.r.uniform(.44,.54); h=p.r.uniform(.38,.48); on=p.r.random()<.55; c=p.r.choice(('walnut','char','oxblood','cream','teal')); p.box(c,(x,y+h/2,.26),(w,h,.38),.03); p.box(p.r.choice(('sky','mint','pink')) if on else 'navy',(x-.05,y+h/2,.455),(w*.68,h*.74,.02),.02,slot=L if on else G); [p.cyl('gold',(x+w*.38,y+h*.7-.1*k,.45),.022,.03,6,rot=(90,0,0)) for k in range(2)]
        if y>1.3: p.rod('tin',(x,y+h,.25),(x-.13,y+h+.25,.22),.006,3); p.rod('tin',(x,y+h,.25),(x+.13,y+h+.25,.22),.006,3)
p.done(F)
p=Prop('R_BFridge')
p.box('steel',(0,1.1,.3),(1.96,2.2,.58),.03); p.box('white',(0,1.98,.6),(1.8,.2,.02),.005,slot=L); lines(p,'blue',0,1.98,.615,1.2,1,.09)
for x in (-.62,0,.62):
    p.box('navy',(x,1.0,.592),(.57,1.62,.012),.003); p.box('white',(x-.265,1.0,.62),(.02,1.55,.012),.002,slot=L)
    for y in (.24,.62,1.0,1.38):
        p.box('tin',(x,y,.62),(.55,.02,.08),.003)
        for i in range(5): c=p.r.choice(BRIGHT); p.lathe([c,'cream',c,'white'],(x-.2+.1*i,y+.01,.63),[(.035,0),(.036,.08),(.036,.16),(.014,.22),(.014,.26)],6)
    p.rod('tin',(x+.25,.7,.70),(x+.25,1.3,.70),.013,5)
p.done(F)
p=Prop('R_BBread'); frame(p,'pine',ys=(.12,.6,1.02,1.44,1.86))
for y in (.63,1.05,1.47):
    x=-.85
    while x<.85:
        k=p.r.randrange(3)
        if k==0 and x<.6: p.ball('copper',(x+.12,y+.06,.22),(.13,.08,.12),8,5,.06); [p.box('cream',(x+.06+.06*i,y+.135,.22),(.012,.012,.13),.002,(0,30,0)) for i in range(3)]; x+=.29
        elif k==1: [p.ball(('ochre','copper')[i%2],(x+.05+.055*i,y+.2,.2),(.035,.24,.035),6,6,.05,(0,0,-10)) for i in range(4)]; x+=.3
        else: p.box('paper',(x+.13,y+.03,.24),(.25,.05,.26),.01); [p.ball('ochre',(x+.07+.12*(i%2),y+.08,.18+.12*(i//2)),(.055,.035,.05),6,4,.05) for i in range(4)]; x+=.3
for i in range(4): p.box('paper',(-.7+.47*i,.3,.24),(.36,.34,.3),.05); lines(p,'oxblood',-.7+.47*i,.33,.394,.2,2,.04)
p.box('oxblood',(0,2.08,.2),(1.3,.24,.05),.015); lines(p,'cream',0,2.09,.23,1.0,1,.08); p.done(F)
p=Prop('R_BPosters'); p.box('walnut',(0,.5,.02),(2,1.0,.03),.006)
for i,(x,y,w,h,c,d) in enumerate(((-.68,1.75,.5,.72,'coral','navy'),(-.08,1.85,.5,.5,'teal','gold'),(.55,1.7,.56,.8,'cream','red'),(-.05,1.32,.44,.42,'gold','purple'))):
    p.box('black',(x,y,.03),(w+.05,h+.05,.03),.006); p.box(c,(x,y,.05),(w,h,.01),.002); p.ball(d,(x,y+h*.1,.055),(w*.28,w*.28,.012),10,5,wear=0); lines(p,d,x,y-h*.32,.058,w*.7,2,.03)
p.done(F)
p=Prop('R_BMeat'); p.box('white',(0,1.2,.04),(2,2.4,.06),.006); [p.box('sky',(-.9+.2*i,1.12,.075),(.19,.1,.008),.002) for i in range(10)]; p.rod('steel',(-.95,2.05,.25),(.95,2.05,.25),.02,6)
for i in range(6):
    x=-.8+.32*i; p.rod('steel',(x,2.04,.25),(x,1.92,.25),.008,3)
    if i%3==0: p.lathe(['oxblood','coral','cream'],(x,1.35,.25),[(.05,0),(.13,.14),(.10,.36),(.03,.57)],8)
    elif i%3==1: [p.tube('red',[(x-.06+.06*k,1.92,.25),(x-.08+.06*k,1.6,.27),(x-.05+.06*k,1.4,.25)],.024,5) for k in range(3)]
    else: p.box('coral',(x,1.65,.25),(.2,.5,.09),.03); p.box('cream',(x+.07,1.65,.29),(.03,.44,.02),.006)
p.box('steel',(0,.5,.3),(1.9,1.0,.5),.02); p.box('oak',(0,1.03,.3),(1.96,.08,.56),.015); p.box('tin',(-.5,1.12,.3),(.35,.12,.3),.03); p.slab('steel',[(-.12,-.05),(.12,-.05),(.12,.06),(-.12,.05)],.01,(.4,1.09,.35),(90,20,0)); p.done(F)
# the back of a neighbourhood bar: lit bottles, a mirror, a till
p=Prop('R_BBar'); p.box('walnut',(0,1.2,.05),(2,2.4,.1),.01); p.box('gold',(0,1.72,.105),(1.76,1.02,.01),.002); p.box('teal',(0,1.72,.112),(1.68,.94,.012),.003,slot=G); p.box('wood',(0,.5,.25),(1.96,1.0,.4),.015); p.box('oak',(0,1.02,.27),(2,.05,.46),.01)
for y in (1.36,1.74): p.box('oak',(0,y,.22),(1.76,.035,.2),.006); p.box('beer',(0,y-.028,.24),(1.7,.014,.1),.002,slot=L)
for y in (1.045,1.378,1.758):
    x=-.8
    while x<.82:
        c=p.r.choice(('bottle','amber','oxblood','blue','beer','teal','olive','purple','cream')); h=p.r.uniform(.13,.18); w=.032; p.lathe([c,'cream',c,c,'brass'],(x,y,.24),[(w,0),(w,h*.3),(w,h*.75),(w*.4,h*1.15),(w*.4,h*1.5),(w*.45,h*1.6)],6,slot=G); x+=p.r.uniform(.085,.12)
p.box('walnut',(0,2.32,.14),(2,.14,.24),.02); p.done(F)

# ───────── on the floor
p=Prop('R_MCounter'); p.box('teal',(0,.47,0),(1.8,.9,.55),.015); [p.box('mint',(-.6+.6*i,.48,.28),(.48,.66,.02),.008) for i in range(3)]; p.box('oak',(0,.95,0),(1.92,.07,.68),.015); p.box('char',(0,.05,.0),(1.76,.1,.5),.01)
p.box('steel',(.5,1.08,-.02),(.42,.2,.36),.025); p.box('char',(.5,1.24,-.1),(.4,.18,.12),.02,(-20,0,0)); p.box('mint',(.5,1.26,-.03),(.26,.09,.01),.002,(-20,0,0),slot=L); [p.box('cream',(.36+.09*i,1.19,.08+.0*i),(.06,.02,.05),.004) for i in range(4)]
p.box('cream',(-.2,1.0,.1),(.24,.02,.3),.003,(0,12,0)); jar(p,-.6,.985,.1,'red'); jar(p,-.74,.985,.05,'gold'); p.lathe('brass',(-.42,.985,.18),[(.05,0,.4),(.045,.03),(.01,.05)],8,slot=G); p.done(F)
p=Prop('R_MBarCounter'); p.box('walnut',(0,.52,0),(2.0,1.0,.5),.012); [p.box('wood',(-.75+.5*i,.55,.255),(.4,.72,.02),.008) for i in range(4)]; p.box('oak',(0,1.06,.03),(2.0,.07,.66),.015); p.rod('brass',(-1,.2,.36),(1,.2,.36),.022,6)
p.box('brass',(-.55,1.2,-.05),(.09,.22,.09),.015); p.box('brass',(-.55,1.33,-.05),(.42,.07,.09),.02); [p.rod(('oxblood','cream','teal')[i],(-.69+.14*i,1.36,-.05),(-.69+.14*i,1.52,-.01),.02,6) for i in range(3)]
for x,z in ((.15,.12),(.32,.2),(.7,.08)): p.lathe(['beer','beer','cream'],(x,1.095,z),[(.034,0),(.036,.02),(.045,.12),(.045,.145)],8,slot=G)
for x in (-.55,.05,.65):
    p.cyl('oxblood',(x,.70,.68),.17,.08,12); p.rod('steel',(x,.03,.68),(x,.70,.68),.028,6); p.cyl('char',(x,0,.68),.19,.03,12); p.ring('brass',(x,.28,.68),.14,.012,12,4)
p.done(F)
p=Prop('R_MBarberChair'); p.cyl('steel',(0,0,0),.28,.05,14); p.cyl('steel',(0,.05,0),.07,.35,8); p.box('oxblood',(0,.5,.02),(.56,.16,.54),.05); p.box('oxblood',(0,.88,-.27),(.52,.66,.14),.05,(-10,0,0)); p.box('oxblood',(0,1.28,-.36),(.28,.16,.11),.04,(-10,0,0))
for s in (-1,1): p.box('steel',(s*.32,.72,0),(.07,.05,.5),.015); p.rod('steel',(s*.32,.5,.18),(s*.32,.72,.18),.02,5); p.box('leather',(s*.32,.76,.02),(.09,.05,.4),.02)
p.box('steel',(0,.2,.45),(.4,.04,.2),.01,(25,0,0)); p.rod('steel',(0,.42,.25),(0,.2,.42),.025,5); p.done(F)
p=Prop('R_MRecordBin')
for x in (-.45,.45):
    p.box('pine',(x,.62,0),(.86,.34,.62),.012); [p.box('wood',(x+a,.24,b),(.06,.48,.06),.01) for a in (-.36,.36) for b in (-.24,.24)]
    for i in range(16): p.box(p.r.choice(BRIGHT+('navy','oxblood')),(x+(-.2 if i%2 else .2),.84+p.r.uniform(-.015,.02),-.25+.032*i),(.36,.32,.014),.002,(-12,0,0))
p.box('cream',(-.45,.62,.316),(.4,.1,.008),.002); p.box('gold',(.45,.62,.316),(.4,.1,.008),.002); p.done(F)
def mannequin(p,c,d,skirt):
    p.cyl('walnut',(0,0,0),.17,.03,10); p.rod('brass',(0,.03,0),(0,.8,0),.016,6)
    if skirt: p.lathe([c,c,d,c],(0,.45,0),[(.30,0),(.26,.25),(.15,.55),(.145,.6),(.17,.62)],10,sq=.75)
    else: p.lathe([c,d],(0,.75,0),[(.18,0),(.17,.2),(.145,.32)],10,sq=.7)
    p.lathe([c,c,c,'cream','cream'],(0,1.05,0),[(.145,0),(.19,.22),(.205,.36),(.12,.45),(.05,.48),(.045,.56)],10,sq=.62)
    for s in (-1,1): p.tube(c,[(s*.17,1.42,0),(s*.27,1.25,.01),(s*.29,1.0,.04)],.05,6,r2=.038)
    p.slab(d,[(-.03,-.3),(.03,-.3),(.04,.1),(-.04,.1)],.012,(0,1.35,.135)); p.ball('brass',(0,1.64,0),.035,6,4)
p=Prop('R_MMannequinA'); mannequin(p,'navy','oxblood',False); p.done(F)
p=Prop('R_MMannequinB'); mannequin(p,'coral','gold',True); p.done(F)
p=Prop('R_MTable'); p.cyl('oak',(0,.72,0),.38,.045,14); p.rod('iron',(0,.03,0),(0,.72,0),.035,7); p.cyl('iron',(0,0,0),.24,.03,10)
for s in (-1,1):
    p.box('oxblood',(s*.68,.46,0),(.38,.05,.38),.015); [p.rod('wood',(s*.68+a,.0,b),(s*.68+a*.9,.45,b*.9),.02,5) for a in (-.16,.16) for b in (-.16,.16)]; p.box('oxblood',(s*.87,.82,0),(.04,.28,.36),.012); [p.rod('wood',(s*.86,.45,b),(s*.88,.95,b),.018,5) for b in (-.16,.16)]
p.lathe(['white','white'],(.12,.765,.08),[(.05,0),(.09,.05),(.085,.05)],8,slot=G); p.cyl('red',(-.1,.765,-.05),.028,.15,7); p.cyl('gold',(-.02,.765,-.12),.028,.14,7); p.done(F)
p=Prop('R_MBuckets'); [bouquet(p,x,0,z,c,1.15) for x,z,c in ((-.42,.05,'red'),(0,.16,'gold'),(.42,.02,'pink'),(-.2,-.25,'white'),(.22,-.27,'purple'))]; p.done(F)
p=Prop('R_MFruit')
for k in range(2):
    for i,c in enumerate((('red','gold','green'),('coral','leaf','purple'))[k]):
        with p.at((-.52+.52*i,.42+.26*k,.22-.4*k),(16,0,0)): p.box('pine',(0,0,0),(.5,.14,.4),.012); fruit(p,c,0,.09,0,.42,.32)
p.box('wood',(0,.2,.18),(1.54,.4,.36),.012); p.box('wood',(0,.32,-.22),(1.54,.64,.34),.012)
for i in range(3): p.box('paper',(-.52+.52*i,.42,.44),(.2,.12,.01),.002); lines(p,'red',-.52+.52*i,.43,.447,.12,1,.05)
p.done(F)
p=Prop('R_MBench'); [p.box('oak',(0,.44,z),(1.5,.04,.12),.01) for z in (-.14,0,.14)]; [p.box('iron',(x,.21,0),(.06,.42,.36),.01) for x in (-.6,.6)]; p.lathe('sky',(.4,.46,0),[(.16,0),(.22,.24),(.2,.24)],10,sq=.75); p.ball('white',(.4,.7,0),(.18,.08,.13),7,4,.25); p.ball('coral',(.33,.74,.03),(.09,.05,.08),6,4,.2); p.box('gold',(-.35,.485,0),(.22,.03,.28),.005,(0,14,0)); p.done(F)
p=Prop('R_MGondola'); p.box('steel',(0,.08,0),(1.3,.16,.7),.015); p.box('cream',(0,.75,0),(1.26,1.3,.05),.008)
for y in (.18,.58,.98): 
    p.box('steel',(0,y,.18),(1.28,.035,.32),.006); p.box('gold',(0,y,.345),(1.28,.05,.01),.002)
    x=-.6
    while x<.55: w=p.r.uniform(.13,.19); packet(p,x+w/2,y+.02,.2,w*.93,p.r.uniform(.2,.31),.2); x+=w
p.done(F)
p=Prop('R_MIce')                                         # fishmonger's or butcher's counter
p.box('sky',(0,.4,0),(1.7,.8,.7),.02); p.box('white',(0,.4,.355),(1.5,.55,.012),.004)
with p.at((0,.88,0),(14,0,0)):
    p.box('steel',(0,-.03,0),(1.7,.1,.72),.012); p.box('white',(0,.03,0),(1.6,.05,.62),.02)
    for i in range(6): c=('tin','sky','coral')[i%3]; x=-.64+.26*i; p.ball(c,(x,.09,.02),(.07,.045,.2),7,5); p.slab(c,[(-.06,-.05),(.06,-.05),(0,.04)],.02,(x,.09,-.22),(90,0,0)); p.ball('black',(x+.04,.11,.16),.012,4,3)
    for i in range(3): p.ball('gold',(-.5+.5*i,.08,.27),(.05,.035,.04),6,4)
p.done(F)
p=Prop('R_MMeat')
p.box('white',(0,.4,0),(1.7,.8,.7),.02); p.box('oxblood',(0,.4,.355),(1.5,.55,.012),.004); p.box('steel',(0,.86,0),(1.74,.08,.74),.012); p.rod('tin',(-.84,1.22,.3),(.84,1.22,.3),.014,5); [p.rod('tin',(x,.9,.3),(x,1.22,.3),.012,5) for x in (-.84,.84)]
for i in range(5):
    x=-.66+.33*i; p.box('tin',(x,.91,0),(.29,.02,.5),.006)
    if i%2==0: [p.ball(('coral','red')[k%2],(x,.95,-.16+.16*k),(.10,.04,.06),7,4,.12) for k in range(3)]; [p.box('cream',(x+.07,.965,-.16+.16*k),(.03,.03,.07),.008) for k in range(3)]
    else: [p.tube('oxblood',[(x-.1,.95,-.18+.09*k),(x,.965,-.17+.09*k),(x+.1,.95,-.18+.09*k)],.032,6) for k in range(5)]
p.done(F)
# glazed shop door, 1.26 wide: you see the shop through it (openings y 1.0-2.12 and 2.33-2.73, x +-.37)
p=Prop('R_Door')
for s_ in (-1,1): p.box('walnut',(s_*.43,1.11,.045),(.12,2.2,.06),.012); p.box('walnut',(s_*.56,1.30,.05),(.14,2.6,.10),.015); p.box('wood',(s_*.2,.55,.085),(.32,.62,.02),.008)
p.box('walnut',(0,.52,.04),(.78,.98,.06),.01); p.box('walnut',(0,2.17,.045),(.78,.10,.06),.01); p.box('walnut',(0,1.56,.045),(.74,.035,.04),.006); p.box('walnut',(0,1.56,.045),(.035,1.12,.04),.006); p.box('brass',(0,.17,.075),(.82,.16,.012),.004)
p.box('walnut',(0,2.28,.06),(1.0,.09,.10),.012); p.box('walnut',(0,2.78,.06),(1.26,.10,.12),.012); p.rod('brass',(.40,.95,.12),(.40,1.35,.12),.016,6); [p.rod('brass',(.40,y,.07),(.40,y,.12),.012,5) for y in (.99,1.31)]
p.box('cream',(-.14,1.78,.075),(.26,.13,.012),.003,(0,0,-4)); p.box('oxblood',(-.14,1.78,.083),(.19,.035,.006),.001,(0,0,-4)); p.done(F)
# ───────── in the window
p=Prop('R_DCakes'); 
for i,(x,c,d) in enumerate(((-.34,'cream','red'),(.03,'coral','cream'),(.38,'walnut','gold'))): h=(.10,.2,.05)[i]; p.cyl('white',(x,0,0),.13,.02,10); p.cyl('tin',(x,.02,0),.03,h,6); p.cyl('white',(x,.02+h,0),.17,.018,12); p.lathe([c,d,c],(x,.04+h,0),[(.13,0),(.13,.05),(.13,.075),(.125,.13)],12); [p.ball(d,(x+.09*cos(k*1.257),.18+h,.09*sin(k*1.257)),.02,5,3) for k in range(5)]
p.done(F)
def shoe(p,x,z,c,a=0,y=0):
    with p.at((x,y,z),(0,a,0)): p.box('walnut',(0,.012,0),(.085,.024,.27),.008); p.box(c,(0,.055,.04),(.08,.065,.18),.025,taper=(.8,.85)); p.box(c,(0,.08,-.08),(.08,.12,.10),.02); p.box('cream',(0,.095,.0),(.03,.012,.08),.003,(18,0,0))
p=Prop('R_DShoes'); p.box('oak',(0,.05,-.08),(1.0,.1,.16),.01); [shoe(p,-.4+.2*i,.08,('oxblood','black','ochre','navy','coral')[i],20) for i in range(5)]; [shoe(p,-.3+.2*i,-.08,('char','teal','leather','cream')[i],20,.1) for i in range(4)]; p.done(F)
p=Prop('R_DBooks')
for i in range(5): x=-.42+.21*i; p.box(BRIGHT[(i*3)%11],(x,.14,-.03),(.17,.25,.025),.004,(-14,p.r.uniform(-8,8),0)); p.box('cream',(x,.17,-.01),(.11,.05,.008),.001,(-14,0,0))
for i in range(4): p.box(BRIGHT[(i*2+1)%11],(-.3,.02+.036*i,.13),(.24,.034,.17),.004,(0,p.r.uniform(-15,15),0))
for i in range(3): p.box(BRIGHT[(i*2+4)%11],(.25,.02+.036*i,.13),(.24,.034,.17),.004,(0,p.r.uniform(-15,15),0))
p.ball('ochre',(.02,.08,.14),(.13,.075,.085),8,5,.05); p.ball('ochre',(.13,.12,.16),.055,7,5); [p.slab('ochre',[(-.018,0),(.018,0),(0,.035)],.012,(.11+.045*k,.165,.16)) for k in range(2)]; p.tube('ochre',[(-.1,.05,.18),(-.02,.04,.24),(.08,.04,.23)],.018,5); p.done(F)   # the shop cat
p=Prop('R_DGuitar')
with p.at((-.2,.02,0),(-12,0,8)): p.lathe('copper',(0,.17,-.03),[(.17,0,.5),(.17,.06,.5)],12,(90,0,0)); p.lathe('copper',(0,.38,-.03),[(.125,0,.5),(.125,.06,.5)],12,(90,0,0)); p.cyl('black',(0,.29,.03),.045,.008,10,rot=(90,0,0)); p.box('walnut',(0,.68,.02),(.045,.5,.03),.006); p.box('walnut',(0,.96,.02),(.08,.12,.03),.008)
p.box('navy',(.28,.05,.02),(.4,.1,.24),.015); [p.ring('gold',(.15+.12*i,.115,.06),.035,.008,10,4) for i in range(3)]; p.box('walnut',(.25,.2,-.08),(.2,.2,.1),.02); p.cyl('cream',(.25,.2,-.028),.07,.01,10,rot=(90,0,0)); p.done(F)
p=Prop('R_DPlants')
for i,x in enumerate((-.38,-.02,.34)):
    p.lathe(('copper','teal','cream')[i],(x,0,0),[(.07,0),(.11,.13),(.12,.16),(.09,.16)],9)
    if i==1: [p.slab('leaf',[(-.02,0),(.02,0),(.025,.2),(0,.34)],.012,(x+.02*k,.13,.0),(0,40*k,-14*k)) for k in (-2,-1,0,1,2)]
    else: [p.ball(('leaf','moss')[k%2],(x+.08*cos(k*1.3),.22+.05*(k%3),.08*sin(k*1.3)),(.09,.06,.08),6,4,.25,wear=0) for k in range(6)]
p.done(F)
p=Prop('R_DBowls')
for i,x in enumerate((-.36,0,.36)): p.box('walnut',(x,.015,0),(.3,.03,.28),.006); p.lathe([('oxblood','navy','teal')[i],'cream','ochre'],(x,.03,0),[(.05,0),(.12,.08),(.125,.09),(.11,.085)],10,slot=G); p.ball('red',(x+.03,.115,.02),(.05,.02,.03),6,3); p.ball('leaf',(x-.04,.115,.0),(.04,.02,.03),6,3); [p.rod('black',(x+.08+.02*k,.13,.1),(x-.02+.02*k,.17,-.16),.005,3) for k in range(2)]
p.done(F)
p=Prop('R_DTools'); p.box('red',(-.3,.1,0),(.42,.2,.2),.02); p.rod('steel',(-.46,.24,0),(-.14,.24,0),.015,5); p.cyl('ochre',(.05,0,.02),.09,.2,10); p.cyl('teal',(.27,0,-.03),.09,.2,10); p.cyl('cream',(.27,.2,-.03),.09,.2,10); p.box('oak',(.46,.13,.04),(.05,.26,.05),.01); p.box('gold',(.46,.27,.04),(.14,.03,.08),.008); p.done(F)
# ───────── hung from the ceiling
p=Prop('R_CTube'); p.box('steel',(0,-.05,0),(1.3,.07,.16),.012); p.box('white',(0,-.105,0),(1.2,.045,.09),.015,slot=L); p.done(F)
p=Prop('R_CPendant'); p.rod('black',(0,0,0),(0,-.55,0),.008,4); p.lathe(['teal','teal'],(0,-.78,0),[(.2,0,.8),(.08,.16),(.03,.24)],12); p.ball('cream',(0,-.77,0),(.07,.06,.07),7,5,slot=L); p.done(F)
# roller shutter for a shop that has gone home: 1 m wide, scaled along x, plus tags
p=Prop('R_Shutter')
for i in range(22): p.box(('eadfc6','c9c0ae','d8cfbb')[i%3],(0,.10+.11*i,.02),(1.0,.112,.035),.012,ring=0,wear=.15,slot='Fabric')
p.box('iron',(0,.03,.03),(1.0,.07,.07),.012); p.box('iron',(0,2.6,.06),(1.0,.22,.16),.02); p.done(F)
def tag(name,c,d,pts,seed):
    p=Prop(name,seed); 
    for k,(col,r,z) in enumerate(((d,.075,.046),(c,.045,.112))):
        for s in pts: p.tube(col,[(-x,y,z) for x,y in s],r,4,wear=0)
    # paint is flat: squash onto the slats
    for v in p.bm.verts: v.co.y=-(.044+.008*(1 if abs(v.co.y+.052)<.046 and False else 0))+(v.co.y+.05)*.06
    p.done(F)
tag('R_TagA','coral','navy',[[(-.75,1.55),(-.95,1.2),(-.7,.85),(-.45,1.1),(-.75,1.2)],[(-.25,.8),(-.2,1.6),(.05,1.0),(.25,1.6),(.3,.8)],[(.8,1.5),(.5,1.55),(.55,1.15),(.85,1.1),(.8,.8),(.5,.82)]],1)
tag('R_TagB','mint','oxblood',[[(-.8,.9),(-.75,1.5),(-.4,1.45),(-.45,1.15),(-.75,1.15),(-.4,.85)],[(-.1,1.5),(-.15,.95),(.15,.85),(.25,1.5)],[(.5,.85),(.6,1.5),(.75,.85)],[(.5,1.1),(.75,1.1)]],2)
finish('Rooms.blend')
