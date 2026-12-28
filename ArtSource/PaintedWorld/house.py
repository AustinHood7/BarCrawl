"""The crew's house (CrewHouse.cs), the first trophy and the first garage item. Metres, front = +z.
Wall pieces have their back on z=0 around their centre. Floor pieces stand on y=0. The gun's grip is at the origin, barrel along +z.
sh ArtSource/PaintedWorld/run.sh house.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Interior'; G='PaintedGloss'; L='PaintedGlow'

# ───────── the moose head: plaque, neck, long droopy face, big shovel antlers. About 1.25 wide, .95 high, .75 deep
p=Prop('Int_HMoose')
p.slab('walnut',[(-.21,.24),(0,.30),(.21,.24),(.25,.02),(.17,-.22),(0,-.34),(-.17,-.22),(-.25,.02)],.05,(0,0,.025))
p.slab('oak',[(-.15,.18),(0,.23),(.15,.18),(.18,.01),(.12,-.17),(0,-.26),(-.12,-.17),(-.18,.01)],.03,(0,0,.06))
p.box('brass',(0,-.285,.062),(.15,.045,.02),.006,slot=G)
fur='5a3a22'; dark='3d2718'; nose='7a5433'
p.lathe([fur,fur,dark],(0,-.05,.05),[(.17,0),(.175,.10),(.15,.24),(.12,.30)],11,(68,0,0),wear=.1)           # neck, out and a little up
p.ball(fur,(0,.10,.34),(.145,.135,.17),11,7,.03)                                                           # skull
p.lathe([fur,fur,nose,nose],(0,.10,.36),[(.115,0),(.10,.12),(.105,.24),(.125,.33),(.09,.40)],11,(112,0,0),wear=.1,sq=.92)   # muzzle
p.ball(nose,(0,-.045,.73),(.125,.10,.075),10,6,.02)                                                        # big soft nose
for s in (-1,1):
    p.ball('black',(.055*s,-.03,.795),(.024,.03,.012),7,5,slot=G,wear=0)
    p.ball('white',(.112*s,.165,.445),(.036,.042,.036),9,6,slot=G,wear=0)                                   # eyes: one looks at you, one doesn't
    p.ball('black',(.128*s+(.012 if s>0 else .0),.165+(.012 if s>0 else -.014),.472),(.018,.022,.016),8,5,slot=G,wear=0)
    p.box(dark,(.112*s,.218,.445),(.075,.022,.07),.008,(0,0,-14*s))                                        # heavy lids
    with p.at((.15*s,.20,.28),(10,20*s,-58*s)): p.ball(fur,(0,.10,0),(.045,.115,.025),8,5); p.ball('skin',(0,.10,.012),(.028,.085,.02),8,5)
    # antler: a beam out of the skull, then a palm with fingers
    p.tube('tan' if 'tan' in C else 'bone',[(.07*s,.22,.27),(.17*s,.27,.25),(.28*s,.30,.25)],.034,8,wear=.5)
    palm=[(.24,.24),(.36,.20),(.50,.27),(.60,.40),(.565,.43),(.52,.385),(.535,.52),(.495,.535),(.455,.44),(.445,.58),(.405,.585),(.375,.46),(.345,.57),(.31,.56),(.295,.42),(.25,.34)]
    p.slab('bone',[(x*s,y) for x,y in (palm if s>0 else palm[::-1])],.045,(0,0,.25),(0,-10*s,0),wear=1)
p.ball(dark,(0,-.16,.50),(.05,.13,.05),8,5,.05); p.ball(dark,(0,-.26,.505),(.03,.07,.03),7,4,.05)            # beard
p.done(F)

# ───────── plunger gun: a soda-siphon shotgun made of plumbing
p=Prop('Int_HPlungerGun')
p.box('walnut',(0,-.045,-.005),(.045,.13,.06),.014,(18,0,0))                                              # grip
p.box('walnut',(0,-.02,-.20),(.05,.10,.24),.02,(-8,0,0),taper=(.8,1)); p.box('rubber',(0,-.035,-.325),(.052,.13,.03),.01)   # stock
p.rod('steel',(0,.05,-.14),(0,.05,.12),.036,10,G); p.rod('copper',(0,.05,.10),(0,.05,.44),.030,10,G)          # receiver, barrel
for z in (.13,.27,.41): p.ring('brass',(0,.05,z),.033,.010,12,6,(90,0,0),slot=G)
p.cyl('red',(0,-.028,.13),.034,.17,10,rot=(90,0,0),slot=G); p.ball('red',(0,-.028,.13),.034,9,5,slot=G); p.ball('red',(0,-.028,.30),.034,9,5,slot=G)   # gas bottle under the barrel
p.tube('rubber',[(0,-.028,.115),(.05,-.02,.07),(.055,.03,.03),(.02,.055,.0)],.009,6)
p.ring('brass',(.055,.055,-.06),.032,.007,12,5,(0,0,90),slot=G); p.rod('brass',(.03,.055,-.06),(.06,.055,-.06),.008,6,G)       # tap wheel
for a in (0,60,120): p.rod('brass',(.055,.055+.03*sin(math.radians(a)),-.06+.03*cos(math.radians(a))),(.055,.055-.03*sin(math.radians(a)),-.06-.03*cos(math.radians(a))),.004,5,G)
p.cyl('cream',(0,.088,-.03),.028,.018,12,rot=(-35,0,0),slot=G); p.box('red',(0,.108,-.038),(.005,.004,.026),.001,(-35,30,0))    # gauge
p.ring('steel',(0,-.018,.045),.026,.005,10,5,(0,0,90),slot=G); p.rod('brass',(0,.0,.04),(0,-.03,.05),.006,6,G)                 # trigger
p.done(F)

p=Prop('Int_HPlungerHead')                                 # cup opens along +z, stick trails to -z; origin at the back of the cup
p.rod('pine',(0,0,-.34),(0,0,.0),.014,8); p.ring('brass',(0,0,-.33),.012,.007,10,5,(90,0,0),slot=G)
p.lathe(['deep','red','red','coral','deep'],(0,0,-.005),[(.026,0),(.036,.03),(.062,.055),(.092,.10),(.10,.135),(.082,.135)],14,(90,0,0),slot=G,wear=.2)
p.done(F)

# ───────── garage: a workbench with a tool wall. 2.4 wide, .7 deep, tool wall to 2.1
p=Prop('Int_HWorkbench')
p.box('oak',(0,.90,.36),(2.4,.08,.72),.012)
for x in (-1.1,1.1):
    for z in (.08,.64): p.box('wood',(x,.43,z),(.09,.86,.09),.01)
p.box('wood',(0,.20,.36),(2.2,.05,.60),.01); p.box('teal',(.72,.66,.36),(.70,.38,.62),.012)
for i in range(3): p.box('mint',(.72,.55+.115*i,.68),(.64,.095,.02),.006); p.box('brass',(.72,.55+.115*i,.70),(.16,.02,.02),.005,slot=G)
p.box('pine',(0,1.55,.03),(2.4,1.12,.05),.01); p.box('wood',(0,2.13,.05),(2.46,.07,.10),.01)
for x,c in ((-1.0,'red'),(-.8,'ochre'),(-.62,'blue')): p.rod('steel',(x,1.42,.08),(x,1.72,.08),.012,6,G); p.rod(c,(x,1.28,.08),(x,1.44,.08),.026,7)      # screwdrivers
p.rod('walnut',(-.34,1.25,.08),(-.34,1.75,.08),.02,7); p.box('iron',(-.34,1.78,.09),(.22,.08,.08),.012)                                              # hammer
p.ring('steel',(.0,1.80,.08),.07,.022,12,6,(90,0,0),slot=G,arc=(-60,240)); p.rod('steel',(.0,1.28,.08),(.0,1.74,.08),.022,6,G)                        # wrench
p.slab('steel',[(.25,1.68),(.95,1.60),(.95,1.52),(.25,1.46)],.012,(0,0,.075),slot=G); p.box('red',(.22,1.57,.08),(.14,.22,.04),.02)                    # saw
p.box('iron',(-.85,1.0,.46),(.20,.12,.16),.015); p.box('steel',(-.85,1.09,.40),(.18,.10,.04),.008,slot=G); p.box('steel',(-.85,1.09,.53),(.18,.10,.04),.008,slot=G); p.rod('steel',(-.98,1.0,.66),(-.72,1.0,.66),.012,6,G)   # vise
p.cyl('char',(-.2,.94,.30),.05,.12,10); p.box('cream',(.25,.945,.42),(.34,.01,.26),.002,(0,12,0)); p.box('blue',(.25,.952,.42),(.22,.004,.14),.001,(0,12,0))    # pot, blueprint
p.box('red',(.95,1.03,.30),(.30,.18,.20),.015); p.box('steel',(.95,1.14,.30),(.14,.02,.02),.004,slot=G)                                                 # toolbox
p.done(F)

# the same corner before anybody cared: a collapsed bench under junk
p=Prop('Int_HWreck')
p.box('wood',(-.35,.34,.36),(1.5,.07,.66),.012,(0,3,-19)); p.box('oak',(.62,.10,.55),(1.1,.06,.30),.01,(0,24,4)); p.box('wood',(.30,.42,.10),(.09,.84,.09),.01,(0,0,9))
p.box('pine',(.55,.62,.06),(1.3,1.0,.04),.01,(0,0,13)); p.box('teal',(.85,.22,.42),(.62,.36,.52),.012,(0,-22,0)); p.box('mint',(.62,.05,.86),(.6,.09,.34),.01,(0,-41,0))
p.ring('rubber',(-.95,.09,.72),.24,.09,14,7); p.ring('rubber',(-.90,.27,.66),.24,.09,14,7,(9,0,6))
p.cyl('rust',(-.55,0,.95),.13,.32,10,r2=.15); p.box('cream',(.05,.20,.80),(.42,.36,.36),.012,(0,17,0)); p.box('ochre',(.05,.39,.80),(.44,.02,.10),.004,(0,17,0))
p.rod('steel',(.2,.06,1.12),(.75,.03,1.2),.022,6,G); p.ball('moss',(-.15,.03,1.05),(.30,.03,.20),10,4,.1)
p.done(F)

# ───────── the map: a cork board with a painted world and pins, 3.4 x 1.9. The left half stays plain for text
p=Prop('Int_HMapBoard')
p.box('walnut',(0,0,.02),(3.5,2.0,.04),.01); p.box('0f2430',(0,0,.045),(3.3,1.8,.02),.004)
for x,y,w,h in ((0,.97,3.5,.09),(0,-.97,3.5,.09),(-1.71,0,.09,2.0),(1.71,0,.09,2.0)): p.box('oak',(x,y,.055),(w,h,.07),.012)
p.done(F)
finish('House.blend')
