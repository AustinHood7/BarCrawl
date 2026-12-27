"""What makes each crawl bar its own place (CityGenerator.Bars.cs): centrepieces, wall pieces, neons, house specials and goods.
Metres, front = +z. Floor pieces stand on y=0, wall pieces have their back on z=0 around their centre, hung pieces hang from y=0.
sh ArtSource/PaintedWorld/run.sh bars.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Interior'; G='PaintedGloss'; L='PaintedGlow'
def tubes(p,c,q,r=.018,closed=False): p.tube(c,q,r,6,L,0,closed=closed)
def arc(cx,cy,R,a0,a1,n=9,z=0): return [(cx+R*cos(math.radians(a0+(a1-a0)*i/n)),cy+R*sin(math.radians(a0+(a1-a0)*i/n)),z) for i in range(n+1)]

# ───────── tiki
p=Prop('Int_PTikiRoof')                                   # over a 4 m counter, front edge at z=.75
for x in (-1.95,1.95):
    for y in range(5): p.cyl('ochre',(x,.52*y+.02,.45),.052,.52,8); p.ring('walnut',(x,.52*y+.03,.45),.056,.014,8,5)
for z,y in ((.45,2.55),(-.35,2.85)): p.rod('ochre',(-2.1,y,z),(2.1,y,z),.045,8)
for row in range(3):
    for i in range(24):
        x=-2.12+i*.184; p.box(('gold','ochre','pine')[(i+row*2)%3],(x,2.80-.12*row,-.22+.36*row),(.20,.035,.52),.006,(24+p.r.uniform(-3,5),p.r.uniform(-7,7),p.r.uniform(-5,5)),taper=(1,.8))
p.done(F)
for nm,c1,c2,mouth in (('A','walnut','red',1),('B','teal','gold',0)):
    p=Prop('Int_PTikiMask'+nm)
    p.slab(c1,[(-.24,-.5),(.24,-.5),(.33,-.1),(.31,.42),(.18,.56),(-.18,.56),(-.31,.42),(-.33,-.1)],.14,(0,0,.07))
    p.box(c2,(0,.30,.17),(.54,.09,.07),.015,(0,0,0)); p.box(mixc(c1,'black',.3),(0,.05,.19),(.13,.36,.12),.02,taper=(.6,1))
    for x in (-.15,.15): p.lathe('gold',(x,.16,.13),[(.095,0),(.08,.035)],8,(90,0,0),slot=L); p.box('black',(x,.16,.172),(.05,.10,.02),.005); p.box('cream',(x*1.65,-.08,.145),(.05,.16,.03),.008,(0,0,-14 if x>0 else 14))
    p.box('black',(0,-.29,.145),(.36,.17,.02),.02)
    for i in range(5): p.box('bone',(-.13+.065*i,(-.24 if (i+mouth)%2 else -.33),.165),(.05,.07,.03),.008)
    for i in range(7): a=math.radians(25+i*21.6); p.box(('green','leaf','gold')[i%3],(.34*cos(a),.36+.36*sin(a),.05),(.09,.36,.025),.008,(0,0,math.degrees(a)-90),taper=(.35,1))
    p.done(F)
p=Prop('Int_PTikiTorch'); p.cyl('char',(0,0,0),.17,.05,10); p.rod('ochre',(0,.04,0),(0,1.45,0),.035,7)
for y in (.4,.8,1.2): p.ring('walnut',(0,y,0),.038,.012,8,5)
p.lathe(['walnut','ochre','walnut'],(0,1.42,0),[(.05,0),(.09,.04),(.12,.2),(.10,.24)],8); p.lathe(['red','coral','gold'],(0,1.66,0),[(.05,0),(.085,.07),(.05,.17),(.006,.30)],7,slot=L); p.done(F)

# ───────── club
p=Prop('Int_PDiscoBall'); p.rod('iron',(0,0,0),(0,-.42,0),.012,5); p.cyl('steel',(0,-.44,0),.05,.05,8)
r_=random.Random(4)
for j in range(9):
    t=pi*(j+.5)/9-pi/2; n=max(5,int(18*cos(t)))
    for i in range(n):
        a=2*pi*(i+.5*(j%2))/n; d=Vector((cos(t)*cos(a),sin(t),cos(t)*sin(a)))
        p.box(r_.choice(('white','sky','cream','pink','tin','sky')),(d.x*.27,-.72+d.y*.27,d.z*.27),(.085,.085,.02),.004,(-math.degrees(t),90-math.degrees(a),0),slot=L if r_.random()<.28 else G)
p.ball('steel',(0,-.72,0),.255,10,7,slot=G); p.done(F)
p=Prop('Int_PDanceFloor',9); p.box('black',(0,.012,0),(2.46,.024,2.46),.006,wear=.3)
for i in range(6):
    for k in range(6): p.box(('pink','mint','gold','sky','purple','coral')[(i*2+k*3+(i*k)%4)%6],(-1+.4*i,.026,-1+.4*k),(.375,.012,.375),.004,slot=L if (i+k)%2==0 else G,ring=0,wear=.1)
p.done(F)
p=Prop('Int_PDJBooth'); p.box('black',(0,.52,0),(1.8,1.04,.62),.03); p.box('char',(0,1.07,0),(1.92,.06,.74),.012)
for i in range(9): h=(.25,.5,.35,.65,.8,.55,.7,.4,.3)[i]; p.box(('pink','purple','sky','mint','gold','mint','sky','purple','pink')[i],(-.68+.17*i,.12+h/2,.315),(.11,h,.015),.004,slot=L,wear=0)
for x in (-.52,.52): p.cyl('char',(x,1.10,-.02),.22,.03,14); p.cyl('black',(x,1.13,-.02),.17,.012,14,slot=G); p.cyl('coral',(x,1.142,-.02),.055,.006,10); p.rod('steel',(x+.2,1.15,-.2),(x+.09,1.16,.03),.01,5)
p.box('steel',(0,1.125,-.02),(.36,.05,.42),.01); [p.cyl(('red','gold','mint')[i%3],(-.11+.075*(i%4),1.15,-.13+.1*(i//4)),.018,.025,6,slot=L) for i in range(12)]
for x in (-.78,.78): p.box('black',(x,1.36,-.14),(.26,.50,.26),.02); p.lathe('tin',(x,1.27,0),[(.095,0),(.05,-.02+.03)],10,(90,0,0)); p.lathe('tin',(x,1.49,0),[(.05,0),(.03,.012)],8,(90,0,0))
p.done(F)

# ───────── arcade
for nm,c1,c2,scr in (('A','red','gold','sky'),('B','purple','mint','coral')):
    p=Prop('Int_PArcade'+nm); side=[(-.36,0),(.36,0),(.36,.80),(.42,.92),(.30,1.02),(.16,1.42),(.30,1.50),(.30,1.78),(-.36,1.78)]
    for x in (-.33,.33): p.slab(c1,side,.05,(x,0,0),(0,-90,0))
    p.box('char',(0,.42,.0),(.62,.80,.62),.01); p.box('black',(0,1.35,-.08),(.62,.84,.44),.01); p.box('char',(0,.93,.24),(.62,.05,.30),.008,(16,0,0))
    p.box(scr,(0,1.23,.17),(.50,.38,.02),.004,(-19,0,0),slot=L,wear=0)
    for i in range(3):
        for k in range(5): p.box(('white','gold','mint')[i],(-.17+.085*k,1.33-.055*i,.225-.02*(3-i)+.035),(.05,.03,.012),.002,(-19,0,0),slot=L,wear=0)
    p.box('white',(.02,1.09,.262),(.07,.03,.012),.002,(-19,0,0),slot=L,wear=0)
    p.box(c2,(0,1.64,.25),(.60,.22,.07),.01,slot=L,wear=0); p.box(c1,(0,1.64,.292),(.42,.09,.012),.003)
    p.rod('steel',(-.16,.95,.25),(-.16,1.05,.27),.012,5); p.ball('red',(-.16,1.07,.275),.032,7,5,slot=G)
    for i in range(3): p.cyl(('gold','mint','sky')[i],(.02+.09*i,.955,.26),.024,.02,8,slot=L)
    p.box('steel',(0,.55,.32),(.18,.24,.02),.006); p.box('red',(0,.58,.334),(.05,.07,.01),.002,slot=L); p.done(F)

# ───────── the laboratory
p=Prop('Int_PStill'); p.box('walnut',(0,.10,0),(1.5,.20,.86),.02); p.lathe(['copper','copper','brass','copper','copper'],(-.38,.20,0),[(.30,0,.5),(.36,.12,.3),(.36,.70),(.38,.74,.7),(.30,.98),(.10,1.22)],12,slot=G)
p.tube('copper',[(-.38,1.38,0),(-.36,1.62,0),(-.18,1.76,0),(.12,1.70,0),(.34,1.42,0)],.055,8,G); p.lathe(['sky','sky','sky'],(.42,.34,0),[(.20,0),(.22,.05),(.22,.95),(.20,1.0)],10,slot=G)
for k in range(5): p.ring('copper',(.42,.48+.16*k,0),.235,.02,12,5,slot=G)
p.lathe(['mint','mint','mint'],(.42,1.34,0),[(.12,0),(.15,.06),(.08,.16),(.03,.22)],9,slot=L); p.cyl('brass',(-.38,.72,.34),.09,.05,9,rot=(90,0,0)); p.lathe('cream',(-.38,.72,.37),[(.075,0),(.07,.02)],9,(90,0,0),slot=L)
p.lathe(['red','coral','gold'],(-.38,.08,.36),[(.10,0),(.14,.06),(.04,.18)],8,slot=L); p.done(F)
p=Prop('Int_PSpecimens'); p.box('walnut',(0,1.05,.02),(1.7,2.1,.04),.008)
for x in (-.84,.84): p.box('walnut',(x,1.05,.2),(.06,2.1,.40),.012)
for y in (.05,.62,1.30,2.07): p.box('wood',(0,y,.2),(1.66,.05,.40),.01)
def jar(x,y,r,h,c): p.lathe([c,c,'char'],(x,y,.21),[(r*.92,0),(r,.03),(r,h),(r*.8,h+.04)],10,slot=L); p.cyl('brass',(x,y+h+.03,.21),r*.85,.05,10)
jar(-.52,.65,.13,.36,'mint'); jar(-.18,.65,.10,.28,'gold'); jar(.56,.65,.14,.40,'pink'); jar(-.60,1.33,.11,.34,'coral'); jar(.62,1.33,.10,.30,'sky')
p.cyl('char',(0.02,1.33,.21),.24,.05,12); p.cyl('char',(.02,1.97,.21),.24,.06,12)          # the one nobody explains
for i in range(4): a=i*pi/2+.8; p.rod('brass',(.02+.23*cos(a),1.36,.21+.17*sin(a)),(.02+.23*cos(a),1.99,.21+.17*sin(a)),.012,5)
p.ball('mint',(.02,1.78,.22),(.13,.12,.11),9,7,slot=L); p.ball('stone',(.02,1.52,.21),(.065,.13,.06),8,6,slot=G)
for s in (-1,1): p.ball('black',(.02+s*.052,1.77,.322),(.034,.05,.018),7,5,rot=(0,0,-24*s),slot=G); p.rod('stone',(.02+s*.05,1.60,.23),(.02+s*.11,1.45,.28),.014,5); p.rod('stone',(.02+s*.03,1.43,.22),(.02+s*.05,1.36,.26),.016,5)
for i in range(5): p.box(('oxblood','navy','olive','walnut','teal')[i],(.12+.075*i,.80,.22),(.06,.30,.22),.006)
p.box('cream',(.0,.25,.33),(.5,.30,.1),.02); p.box('red',(0,.25,.385),(.2,.06,.01),.002); p.box('red',(0,.25,.386),(.06,.2,.01),.002); p.done(F)

# ───────── bikers
p=Prop('Int_PMotorbike')                                  # along x, nose to +x
for x,r in ((-.66,.31),(.72,.31)): p.ring('rubber',(x,.33,0),r-.05,.065,16,7,(90,0,0)); p.ring('steel',(x,.33,0),.19,.02,12,5,(90,0,0),slot=G); p.cyl('steel',(x,.33,-.06),.06,.12,8,rot=(90,0,0)); [p.rod('steel',(x+.05*cos(a),.33+.05*sin(a),0),(x+.2*cos(a),.33+.2*sin(a),0),.009,4) for a in [k*pi/4 for k in range(8)]]
p.box('char',(-.02,.40,0),(.40,.30,.24),.03); [p.box('steel',(-.02,.55+.045*i,0),(.30-.02*i,.022,.26-.02*i),.004,slot=G) for i in range(5)]
p.ball('red',(.12,.84,0),(.30,.13,.15),10,6,slot=G); p.box('gold',(.14,.86,0),(.30,.03,.302),.008); p.box('leather',(-.36,.77,0),(.52,.10,.24),.035,(0,0,6)); p.box('red',(-.72,.70,0),(.34,.05,.20),.02,(0,0,-16))
for s in (-1,1): p.rod('steel',(.72,.33,.09*s),(.46,.98,.09*s),.022,6,slot=G); p.tube('steel',[(.44,1.0,.05*s),(.34,1.20,.16*s),(.16,1.18,.34*s)],.018,6,G); p.rod('rubber',(.20,1.185,.30*s),(.10,1.17,.38*s),.026,6)
for s in (1,): p.tube('steel',[(.08,.44,.13*s),(-.1,.24,.18*s),(-.55,.22,.19*s),(-.98,.30,.19*s)],.042,8,G)
p.lathe(['steel','gold'],(.52,.90,0),[(.05,-.08),(.10,.04),(.085,.05)],10,(0,0,-90),slot=L); p.rod('iron',(0,.3,.1),(-.05,.0,.30),.014,5); p.done(F)
p=Prop('Int_PSkullWall'); p.slab('walnut',[(-.30,-.36),(0,-.52),(.30,-.36),(.36,.18),(.2,.42),(-.2,.42),(-.36,.18)],.06,(0,0,.03)); p.ball('bone',(0,.12,.16),(.17,.17,.13),9,7); p.box('bone',(0,-.14,.17),(.15,.32,.14),.03,taper=(1.4,1.1)); p.box('black',(0,-.27,.243),(.08,.035,.02),.005)
for s in (-1,1): p.ball('red',(.085*s,.10,.265),(.04,.045,.025),7,5,slot=L); p.tube('ochre',[(.14*s,.20,.13),(.40*s,.25,.14),(.58*s,.42,.17),(.56*s,.62,.2)],.05,8,r2=.008)
p.done(F)

# ───────── lounge
p=Prop('Int_PPiano'); p.box('black',(0,.62,-.05),(1.5,1.24,.44),.02,slot=G); p.box('black',(0,.72,.26),(1.5,.10,.34),.015,slot=G); p.box('oxblood',(0,.60,.18),(1.4,.02,.2),.004)
for i in range(22): p.box('white',(-.66+.063*i,.785,.30),(.058,.03,.22),.003,wear=0)
for i in range(21):
    if i%7 not in (2,6): p.box('black',(-.63+.063*i,.81,.25),(.03,.03,.13),.003,wear=0)
for x in (-.68,.68): p.box('black',(x,.36,.36),(.08,.72,.08),.015,slot=G)
p.box('cream',(0,1.0,.19),(.46,.30,.012),.003,(-12,0,0)); p.cyl('brass',(.5,1.24,-.05),.05,.02,8); p.rod('cream',(.5,1.25,-.05),(.5,1.42,-.05),.018,6); p.lathe('gold',(.5,1.42,-.05),[(.012,0),(.02,.03),(.002,.07)],6,slot=L); p.lathe('sky',(-.5,1.24,-.05),[(.03,0),(.008,.01),(.008,.1),(.07,.18)],8,slot=G); p.done(F)
p=Prop('Int_PSofa')
for i in range(5):
    a=math.radians(-40+20*i); x=1.15*sin(a); z=.60-1.15*cos(a)+.72
    with p.at((x,0,z-.25),(0,-math.degrees(a),0)): p.box('purple',(0,.32,.16),(.42,.24,.56),.05); p.box('purple',(0,.68,-.12),(.42,.62,.16),.05); p.ball('gold',(0,.72,-.035),.02,6,4); p.box('walnut',(0,.12,.12),(.42,.16,.5),.015); p.box('brass',(0,.98,-.12),(.42,.035,.18),.008)
p.done(F)
p=Prop('Int_PChandelier'); p.cyl('brass',(0,-.06,0),.08,.06,10); p.rod('brass',(0,-.05,0),(0,-.34,0),.014,6); p.lathe(['brass','gold','brass'],(0,-.56,0),[(.02,0),(.08,.08),(.05,.17),(.02,.24)],10,slot=G)
for i in range(8):
    a=i*pi/4; c,s=cos(a),sin(a); p.tube('brass',[(.05*c,-.42,.05*s),(.22*c,-.54,.22*s),(.36*c,-.50,.36*s),(.38*c,-.42,.38*s)],.012,5,G); p.cyl('cream',(.38*c,-.42,.38*s),.018,.08,6); p.lathe('gold',(.38*c,-.34,.38*s),[(.012,0),(.026,.035),(.002,.085)],6,slot=L); p.lathe('sky',(.24*c,-.66,.24*s),[(.004,0),(.024,.04),(.004,.10)],6,slot=L)
p.done(F)

# ───────── pub
p=Prop('Int_PFireplace'); p.box('black',(0,.55,.03),(1.1,1.1,.05),.005)
for i in range(6):
    for x in (-.62,.62): p.box(('rust','oxblood','copper')[i%3],(x,.10+.2*i,.2),(.34,.185,.40),.02)
for i in range(7): p.box(('rust','copper','oxblood')[i%3],(-.51+.17*i,1.20+.05*(1-abs(i-3)/3),.2),(.16,.22,.40),.015,(0,0,(3-i)*5))
p.box('walnut',(0,1.42,.24),(1.75,.10,.52),.02); p.box('stone',(0,.03,.36),(1.7,.06,.72),.015)
for x,a in ((-.16,18),(.14,-14),(0,4)): p.cyl('wood',(x-.24,.12+.05*(a==4),.22),.055,.5,7,rot=(0,a,-90))
for i in range(7): h=(.24,.36,.50,.42,.54,.34,.22)[i]; p.lathe(['red','coral','gold'],(-.30+.10*i,.14,.18+.04*(i%2)),[(.05,0),(.075,h*.25),(.04,h*.65),(.004,h)],6,slot=L)
p.lathe(['gold','cream','gold'],(-.5,1.47,.22),[(.06,0),(.09,.03),(.09,.2),(.03,.25)],9); p.lathe(['green','bottle'],(.35,1.47,.22),[(.05,0),(.05,.18),(.02,.24),(.02,.3)],8,slot=G); p.box('gold',(.05,1.60,.10),(.36,.28,.03),.01); p.box('green',(.05,1.60,.118),(.28,.20,.01),.003); p.done(F)

# ───────── cantina
p=Prop('Int_PCactus'); p.lathe(['coral','gold','coral'],(0,0,0),[(.17,0),(.22,.12),(.23,.30),(.20,.32)],10)
def limb(x,y,r,h):
    p.lathe(['green','leaf','green'],(x,y,0),[(r*.9,0),(r,.08),(r,h-.08),(r*.5,h)],8); [p.box('cream',(x+r*cos(i*2.4),y+.08+(h-.16)*i/11,r*sin(i*2.4)),(.012,.012,.012),.002,wear=0) for i in range(12)]
limb(0,.30,.12,1.15); p.rod('green',(.08,.80,0),(.34,.80,0),.07,7); limb(.34,.76,.075,.44); p.rod('green',(-.08,.98,0),(-.30,.98,0),.065,7); limb(-.30,.94,.07,.36); p.ball('pink',(0,1.47,0),.06,7,5,.15); p.ball('pink',(.34,1.22,0),.04,6,4,.15); p.done(F)
p=Prop('Int_PLuchaMasks')
for x,c1,c2 in ((-.42,'red','gold'),(.42,'blue','white')):
    p.box('walnut',(x,0,.02),(.74,.92,.04),.015); p.ball(c1,(x,.02,.10),(.25,.33,.14),10,8,slot=G)
    for s in (-1,1): p.slab(c2,[(-.10,-.03),(.02,-.08),(.11,.05),(0,.08)] if s>0 else [(-.11,.05),(-.02,-.08),(.10,-.03),(0,.08)],.03,(x+.10*s,.08,.232)); p.ball('black',(x+.095*s,.075,.25),(.045,.028,.012),7,4)
    p.slab(c2,[(-.12,-.05),(.12,-.05),(.09,.05),(-.09,.05)],.03,(x,-.15,.21)); p.box('black',(x,-.15,.232),(.13,.035,.012),.003); p.slab(c2,[(-.05,-.1),(.05,-.1),(0,.13)],.025,(x,.25,.20))
p.done(F)
p=Prop('Int_PPapel'); p.rod('cream',(-1.5,0,0),(1.5,0,0),.008,4)
for i in range(9):
    x=-1.33+.333*i; c=('pink','mint','gold','sky','coral','purple')[i%6]; w=.29
    p.box(c,(x,-.10,0),(w,.17,.006),.001,wear=0); [p.box(c,(x-w/2+w/12+w/6*k,-.22-.02*(k%2),0),(w/9,.09,.006),.001,wear=0) for k in range(6)]; p.box('cream',(x,-.10,.004),(.09,.07,.006),.001,(0,0,45),wear=0)
p.done(F)

# ───────── neons (about 1 m, back on z=0)
def neon(name,draw): p=Prop('Int_PNeon'+name); p.box('black',(0,0,.012),(.96,1.02,.024),.006,wear=.3); p.m.append(p.m[-1]@Matrix.Translation((0,0,.055))); draw(p); p.m.pop(); p.done(F)
def palm(p):
    tubes(p,'gold',[(-.05,-.42,0),(0,-.15,0),(.05,.10,0)]); 
    for a in (15,60,120,165,205,-25): q=math.radians(a); tubes(p,'mint',[(.05,.10,0),(.05+.2*cos(q),.10+.2*sin(q)+.06,0),(.05+.36*cos(q),.10+.30*sin(q)-.02,0)])
    tubes(p,'coral',arc(-.05,-.42,.3,0,180,8))
def skull(p):
    tubes(p,'white',arc(0,.10,.29,-35,215,14)+[(-.15,-.10,0),(-.15,-.30,0),(.15,-.30,0),(.15,-.10,0)],closed=True); [tubes(p,'red',arc(x,.08,.07,0,330,8)) for x in (-.12,.12)]; [tubes(p,'white',[(x,-.30,0),(x,-.18,0)]) for x in (-.05,.05)]
def martini(p): tubes(p,'sky',[(-.32,.34,0),(.32,.34,0),(0,-.02,0)],closed=True); tubes(p,'sky',[(0,-.02,0),(0,-.36,0)]); tubes(p,'sky',[(-.17,-.36,0),(.17,-.36,0)]); tubes(p,'mint',arc(.08,.20,.055,0,330,8)); tubes(p,'pink',[(.0,.10,0),(.24,.46,0)])
def bolt(p): tubes(p,'gold',[(.10,.44,0),(-.20,-.02,0),(.0,-.02,0),(-.10,-.44,0),(.22,.10,0),(.02,.10,0)],closed=True); tubes(p,'pink',arc(0,0,.44,30,150,8)); tubes(p,'pink',arc(0,0,.44,210,330,8))
def ghost(p): tubes(p,'pink',arc(0,.08,.27,0,180,10)+[(-.27,-.30,0),(-.18,-.20,0),(-.09,-.30,0),(0,-.20,0),(.09,-.30,0),(.18,-.20,0),(.27,-.30,0)],closed=True); [tubes(p,'white',arc(x,.10,.055,0,330,7)) for x in (-.10,.10)]
def clover(p): [tubes(p,'mint',arc(.15*cos(math.radians(a)),.08+.15*sin(math.radians(a)),.13,0,340,9)) for a in (45,135,225,315)]; tubes(p,'mint',[(0,.0,0),(.05,-.22,0),(.16,-.40,0)])
def flask(p): tubes(p,'mint',[(-.08,.40,0),(-.08,.12,0),(-.30,-.34,0),(.30,-.34,0),(.08,.12,0),(.08,.40,0)]); tubes(p,'pink',[(-.13,.40,0),(.13,.40,0)]); tubes(p,'gold',[(-.19,-.10,0),(-.06,-.06,0),(.06,-.13,0),(.19,-.10,0)]); [tubes(p,'gold',arc(x,y,.035,0,330,6)) for x,y in ((-.08,-.22),(.09,-.25),(.02,.02))]
def pepper(p): tubes(p,'red',[(-.10,.24,0),(.12,.24,0),(.20,.05,0),(.10,-.18,0),(-.18,-.38,0),(-.04,-.12,0),(-.10,.05,0)],closed=True); tubes(p,'mint',[(.0,.26,0),(.03,.36,0),(.12,.42,0)])
for n_,f_ in dict(Palm=palm,Skull=skull,Martini=martini,Bolt=bolt,Ghost=ghost,Clover=clover,Flask=flask,Pepper=pepper).items(): neon(n_,f_)

# ───────── house specials: about .32 tall, readable across the bar
p=Prop('Int_PDrinkVolcano'); p.lathe(['walnut','wood','copper'],(0,0,0),[(.13,0),(.15,.03),(.10,.16),(.07,.20)],9); p.lathe(['red','gold'],(0,.19,0),[(.065,0),(.055,.02),(.02,.12)],7,slot=L); [p.tube('coral',[(.07*cos(a),.20,.07*sin(a)),(.10*cos(a),.13,.10*sin(a)),(.135*cos(a),.06,.135*sin(a))],.014,5,L) for a in (.3,1.6,2.9,4.4)]; p.rod('pink',(.03,.18,.02),(.09,.36,.05),.009,5); p.done(F)
p=Prop('Int_PDrinkIronside'); p.lathe(['char','steel','char','steel','cream'],(0,0,0),[(.09,0),(.095,.05),(.095,.11),(.10,.17),(.095,.24),(.085,.27)],10,slot=G); p.ring('steel',(.12,.13,0),.06,.016,9,5,(90,0,0),slot=G); p.ball('cream',(0,.27,0),(.095,.045,.095),9,5); p.done(F)
p=Prop('Int_PDrinkVelvet'); p.cyl('gold',(0,0,0),.07,.015,10,slot=G); p.rod('gold',(0,.01,0),(0,.15,0),.012,6,slot=G); p.lathe(['purple','purple','pink'],(0,.14,0),[(.02,0),(.09,.07),(.10,.12),(.095,.13)],10,slot=L); p.box('walnut',(.07,.33,0),(.022,.18,.022),.004,(0,0,-24)); p.box('steel',(.115,.41,0),(.13,.06,.06),.01,(0,0,-24)); p.done(F)
p=Prop('Int_PDrinkDisco'); p.cyl('steel',(0,0,0),.07,.015,10,slot=G); [p.box(('pink','sky','gold','mint')[(i+j)%4],(.062*cos(i*pi/4+.2*j)*(1+.25*j),.05+.05*j,.062*sin(i*pi/4+.2*j)*(1+.25*j)),(.045,.045,.02),.004,(0,90-math.degrees(i*pi/4+.2*j),0),slot=L) for j in range(4) for i in range(8)]; p.lathe('sky',(0,.02,0),[(.05,0),(.095,.22)],8,slot=G); p.ball('white',(.05,.27,.02),.045,8,5,slot=L); p.done(F)
p=Prop('Int_PDrinkRoad'); p.cyl('char',(0,0,0),.10,.20,10); [p.box('steel',(0,.04+.04*i,0),(.215,.014,.215),.004,slot=G) for i in range(4)]; p.cyl('red',(0,.20,0),.075,.05,9,slot=G); p.lathe(['gold','coral'],(0,.24,0),[(.05,0),(.05,.03),(.006,.12)],7,slot=L); p.done(F)
p=Prop('Int_PDrinkLife'); p.lathe(['mint','mint','mint','gold'],(0,0,0),[(.075,0),(.085,.03),(.085,.20),(.05,.24),(.05,.29)],9,slot=L); p.slab('red',[(0,-.07),(.075,.005),(.07,.045),(.035,.055),(0,.025),(-.035,.055),(-.07,.045),(-.075,.005)],.03,(0,.12,.095),slot=G); p.done(F)
p=Prop('Int_PDrinkLucha'); p.lathe(['red','red','red'],(0,0,0),[(.075,0),(.10,.05),(.10,.17),(.06,.24)],10,slot=G); [p.slab('gold',[(-.04,0),(.01,-.03),(.045,.02),(0,.03)],.014,(.042*s,.14,.095)) for s in (-1,1)]; p.box('white',(0,.07,.10),(.07,.02,.012),.003); p.cyl('gold',(0,.24,0),.035,.07,8); p.lathe('leaf',(.0,.30,0),[(.05,0),(.05,.015)],8,(70,0,0)); p.done(F)
p=Prop('Int_PDrinkMoon'); p.cyl('char',(0,0,0),.07,.02,9); p.ball('mint',(0,.14,0),.115,10,8,slot=L); [p.ball('green',(.10*cos(a)*cos(b),.14+.10*sin(b),.10*sin(a)*cos(b)),.026,6,4,slot=G) for a,b in ((.8,.3),(1.6,-.4),(2.3,.6),(4,.1),(5.4,-.2))]; p.ring('pink',(0,.14,0),.17,.012,14,5,(18,0,14),slot=L); p.cyl('sky',(0,.25,0),.03,.07,7,slot=G); p.done(F)

# ───────── goods: stand on y=0, at most .6 wide
p=Prop('Int_PItemKnuckles'); p.box('navy',(0,.05,0),(.42,.10,.22),.02)
for i in range(4): p.ring('gold',(-.12+.08*i,.21,.02),.042,.018,10,6,(90,0,0),slot=G); p.ball('gold',(-.12+.08*i,.27,.02),(.032,.026,.026),7,5,slot=G)
p.box('gold',(0,.135,.02),(.30,.04,.04),.012,slot=G); p.done(F)
p=Prop('Int_PItemJacket'); p.rod('steel',(-.2,.36,0),(.2,.36,0),.012,5); p.slab('leather',[(-.17,0),(.17,0),(.21,.34),(.09,.38),(-.09,.38),(-.21,.34)],.12); [p.box('leather',(.25*s,.18,0),(.09,.34,.10),.02,(0,0,10*s)) for s in (-1,1)]; p.box('steel',(0,.18,.066),(.014,.34,.012),.002,slot=G); [p.slab('char',[(-.05,-.08),(.04,.05),(.0,.09),(-.06,.05)] if s<0 else [(.05,-.08),(-.04,.05),(0,.09),(.06,.05)],.02,(.06*s,.30,.07)) for s in (-1,1)]; p.done(F)
p=Prop('Int_PItemShoes')
for x,z,a in ((-.11,0,12),(.12,.03,-8)):
    with p.at((x,0,z),(0,a,0)): p.box('white',(0,.025,.02),(.115,.05,.32),.015); p.box('red',(0,.09,.03),(.105,.09,.28),.03,taper=(.85,.7)); p.box('red',(0,.15,-.07),(.10,.12,.12),.025); p.box('gold',(.054,.10,.0),(.01,.035,.14),.003,(28,0,0)); [p.box('white',(0,.135+.012*i,.05-.035*i),(.08,.012,.018),.003) for i in range(3)]
p.done(F)
p=Prop('Int_PItemSalts'); p.lathe(['sky','sky','brass','brass'],(0,0,0),[(.085,0),(.10,.04),(.10,.18),(.055,.23),(.055,.29)],9,slot=L); p.box('cream',(0,.11,.10),(.12,.10,.015),.004); p.box('red',(0,.11,.11),(.07,.02,.01),.002); p.box('red',(0,.11,.11),(.02,.07,.01),.002); p.done(F)
p=Prop('Int_PItemBelt'); p.ring('walnut',(0,.14,0),.19,.03,16,6,(74,0,0)); p.box('oak',(0,.11,.17),(.24,.16,.08),.025); p.box('brass',(0,.13,.215),(.05,.05,.015),.005,slot=G); [p.box('mint',(-.05+.05*i,.215,.16),(.035,.07,.05),.003,(0,0,8*(i-1))) for i in range(3)]; p.done(F)
p=Prop('Int_PItemDice')
for x,y,z,a,c in ((-.10,.085,0,20,'red'),(.11,.085,.03,-24,'red'),(.0,.245,.01,8,'white')):
    with p.at((x,y,z),(0,a,0)):
        p.box(c,(0,0,0),(.16,.16,.16),.022,slot=G); d='white' if c=='red' else 'black'; [p.ball(d,(u,v,.081),(.017,.017,.006),6,4,wear=0) for u,v in ((-.045,-.045),(.045,.045),(-.045,.045),(.045,-.045),(0,0))]; p.ball(d,(0,.081,0),(.02,.006,.02),6,4,wear=0)
p.done(F)
p=Prop('Int_PItemSandwich'); p.cyl('cream',(0,0,0),.21,.02,14); p.box('ochre',(0,.055,0),(.32,.06,.19),.025); p.box('leaf',(0,.09,0),(.35,.02,.22),.006,(0,4,0)); p.box('rust',(0,.115,0),(.31,.04,.19),.012); p.box('gold',(0,.142,0),(.33,.018,.21),.004,(0,-5,0)); p.box('ochre',(0,.19,0),(.32,.08,.19),.035); [p.rod('pine',(x,.2,0),(x,.32,0),.006,4) or p.ball('green',(x,.32,0),.022,6,4) for x in (-.08,.08)]; p.done(F)
p=Prop('Int_PItemAmmo'); p.box('green',(0,.10,0),(.34,.20,.20),.015); p.box('cream',(0,.10,.102),(.22,.09,.01),.003); p.box('red',(0,.10,.108),(.14,.03,.01),.002); [p.lathe(['brass','brass','copper'],(-.12+.06*i,.20,.02*(i%2)),[(.02,0),(.02,.07),(.018,.08),(.004,.12)],7,slot=G) for i in range(5)]; p.done(F)
p=Prop('Int_PItemBat')
with p.at((0,.06,0),(0,0,-62)): p.lathe(['walnut','walnut','oak','oak','oak'],(0,-.32,0),[(.035,0),(.022,.02),(.02,.18),(.045,.42),(.052,.62),(.03,.66)],9)
p.box('walnut',(-.18,.03,0),(.05,.06,.12),.01); p.box('walnut',(.2,.07,0),(.05,.14,.12),.01); p.done(F)
p=Prop('Int_PItemPistol'); p.box('walnut',(0,.03,0),(.40,.06,.16),.012); p.box('steel',(.02,.24,0),(.34,.075,.055),.012,slot=G); p.box('char',(.02,.195,0),(.30,.035,.05),.008); p.box('walnut',(-.10,.13,0),(.075,.16,.05),.014,(0,0,-14)); p.ring('char',(-.02,.155,0),.034,.009,9,5,(90,0,0)); p.box('gold',(.17,.29,0),(.02,.02,.012),.003); p.done(F)
finish('Bars.blend')
