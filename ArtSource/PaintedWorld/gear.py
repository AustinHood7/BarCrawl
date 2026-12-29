"""What bottle caps buy (Core/Wares.cs) and the machine that sells it. Metres, front = +z. Every piece is scaled to the body it goes on.
Feet: sole on y=0, middle of a shoe .30 long at the origin, toe +z. Waist: middle of a waist .19 / .15 (half width / depth) at the origin.
Back: z=0 against the back, middle of the chest at y=0. Hats: top of a head .235 wide at the origin.
Faces: between the eyes at the origin, the eyes .12 apart from corner to corner. Clown nose: tip of the nose at the origin.
sh ArtSource/PaintedWorld/run.sh gear.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Interior'; G='PaintedGloss'; L='PaintedGlow'
YEL='f2b51d'

def circle(rx,rz,n=20,y=0,a0=0,a1=360): return [(rx*cos(math.radians(a0+(a1-a0)*i/n)),y,rz*sin(math.radians(a0+(a1-a0)*i/n))) for i in range(n)]

# ───────── feet: roller skates from a rink that closed in 1983
p=Prop('Int_GSkate')
p.ball('white',(0,.105,.050),(.066,.062,.118),12,7,.0,slot=G,wear=.2); p.ball('white',(0,.110,-.060),(.062,.072,.080),12,7,slot=G,wear=.2)
p.lathe(['white','white','coral','white'],(0,.12,-.045),[(.062,0),(.060,.07),(.064,.085),(.066,.115),(.060,.118)],14,slot=G,sq=1.12)
p.box('coral',(0,.052,0),(.118,.022,.275),.008,slot=G); p.box('steel',(0,.034,0),(.066,.016,.235),.004,slot=G)
for z in (-.085,.090):
    p.rod('steel',(-.062,.024,z),(.062,.024,z),.007,6,G)
    for s in (-1,1): p.cyl(YEL,(.040*s,.024,z),.032,.030,12,rot=(0,0,-90*s),slot=G); p.cyl('steel',(.071*s,.024,z),.010,.004,8,rot=(0,0,-90*s),slot=G)
p.cyl('coral',(0,.026,.150),.022,.030,10,rot=(24,0,0),r2=.018)
for i in range(4): p.tube('coral',[(-.034,.158-.006*i,.010+.024*i),(0,.170-.012*i,.014+.026*i),(.034,.158-.006*i,.010+.024*i)],.006,5)
p.done(F)

# ───────── feet: bunny slippers
p=Prop('Int_GSlipper')
pk='e59ab0'; fl='f3c6d0'
p.ball(pk,(0,.062,.045),(.078,.066,.125),13,7,.03,wear=.1,cut=(.12,1)); p.ball(pk,(0,.055,-.075),(.070,.052,.078),12,6,.03,wear=.1,cut=(.12,1)); p.box('bone',(0,.010,0),(.135,.020,.285),.008)
p.ring(fl,(0,.100,-.055),.060,.020,14,6,wear=0)
for s in (-1,1):
    with p.at((.034*s,.115,.055),(-28,0,-14*s)): p.ball(pk,(0,.075,0),(.023,.085,.014),9,6,.02,wear=.1); p.ball(fl,(0,.075,.009),(.013,.062,.010),8,5,wear=0)
    p.ball('black',(.034*s,.096,.135),(.011,.013,.009),8,5,slot=G,wear=0)
p.ball('coral',(0,.074,.170),(.013,.010,.009),8,5,slot=G,wear=0); p.box('white',(0,.050,.166),(.020,.018,.006),.002)
p.ball('white',(0,.075,-.155),.030,9,6,.08,wear=0)
p.done(F)

# ───────── feet: moon boots with springs under them
p=Prop('Int_GMoonBoot')
mb='dfe4e8'; ac='3f7fd0'
p.box(ac,(0,.012,0),(.150,.022,.300),.008,slot=G); p.box(ac,(0,.072,0),(.145,.020,.290),.008,slot=G)
for z in (-.085,.085):
    for s in (-1,1): p.tube('steel',[(.040*s+.022*cos(t*.9),.022+.0036*t,z+.022*sin(t*.9)) for t in range(12)],.0055,5,slot=G)
p.ball(mb,(0,.125,.045),(.082,.070,.125),13,7,.01,slot=G,wear=.2,cut=(.18,1)); p.ball(mb,(0,.125,-.050),(.078,.076,.092),13,7,.01,slot=G,wear=.2,cut=(.18,1))
for i,(r,c) in enumerate(((.082,mb),(.086,ac),(.084,mb))): p.lathe([c],(0,.165+.052*i,-.035),[(r-.012,0),(r,.012),(r,.040),(r-.012,.052)],14,slot=G,sq=1.08,wear=.2)
p.ring('white',(0,.322,-.035),.072,.016,14,6,wear=0)
p.box(YEL,(0,.170,.118),(.090,.016,.014),.004,(38,0,0),slot=G); p.box(YEL,(0,.205,.062),(.110,.016,.014),.004,slot=G)
p.done(F)

# ───────── waist: a fanny pack nobody would touch
p=Prop('Int_GFanny')
p.tube('black',circle(.198,.158,22),.013,5,closed=True); p.box('ff4fa0',(0,-.025,.190),(.230,.125,.075),.026,slot=G,taper=(.88,.85)); p.box('2fc6c0',(0,-.050,.222),(.180,.066,.034),.012,slot=G)
p.rod('gold',(-.085,.028,.213),(.085,.028,.213),.005,5,G); p.box('gold',(.080,.012,.222),(.010,.036,.006),.002,slot=G); p.rod('gold',(-.068,-.018,.243),(.068,-.018,.243),.004,5,G)
for i,(x,y) in enumerate(((-.05,-.05),(.0,-.062),(.052,-.048))): p.box(YEL,(x,y,.242),(.030,.008,.006),.002,(0,0,45*(i%2*2-1)),slot=G)
p.box('steel',(0,0,-.160),(.060,.036,.018),.006,slot=G)
p.done(F)

# ───────── waist: the rubber duck. Bigger than the wearer would like
p=Prop('Int_GDuck')
dy='ffc91f'; ob='ef6c1a'
p.tube(dy,circle(.295,.262,24),.098,11,slot=G,wear=0,closed=True)
p.tube('ffdf66',circle(.300,.266,24,.066),.040,7,slot=G,wear=0,closed=True)
p.ball(dy,(0,.10,.310),(.075,.120,.075),12,7,slot=G,wear=0); p.ball(dy,(0,.245,.330),(.098,.092,.096),13,8,slot=G,wear=0)
p.ball(ob,(0,.225,.435),(.056,.018,.062),11,5,slot=G,wear=0); p.ball('c9520e',(0,.208,.428),(.046,.012,.050),10,5,slot=G,wear=0)
for s in (-1,1): p.ball('white',(.050*s,.272,.398),(.024,.030,.018),9,6,slot=G,wear=0); p.ball('black',(.050*s,.270,.412),(.013,.018,.010),8,5,slot=G,wear=0)
with p.at((0,.06,-.330),(-40,0,0)): p.ball(dy,(0,.02,0),(.060,.085,.032),10,6,slot=G,wear=0)
p.cyl('white',(.300,.060,-.120),.014,.026,8,rot=(20,0,-30),slot=G)
p.done(F)

# ───────── back: a keg with somebody else's fire hose nozzles
p=Prop('Int_GKeg')
p.lathe(['steel','tin','steel','steel','tin','steel','steel'],(0,-.26,-.155),[(.105,0),(.128,.012),(.120,.05),(.132,.10),(.132,.38),(.120,.43),(.128,.468),(.105,.48)],18,slot=G,wear=.4)
for y in (-.13,.09): p.ring('iron',(0,y,-.155),.134,.009,18,5,slot=G)
p.box('oxblood',(0,-.02,-.288),(.150,.120,.010),.006); p.box('cream',(0,-.002,-.294),(.110,.026,.006),.002,wear=0); p.box('cream',(0,-.042,-.294),(.080,.016,.006),.002,wear=0)
p.cyl('brass',(0,.215,-.155),.034,.05,12,slot=G); p.rod('brass',(0,.262,-.155),(0,.300,-.155),.010,8,G); p.ball('red',(0,.312,-.155),(.022,.022,.022),9,6,slot=G)
for s in (-1,1):
    p.tube('rubber',[(.030*s,.245,-.155),(.110*s,.270,-.150),(.175*s,.14,-.150),(.170*s,-.08,-.160),(.165*s,-.20,-.165)],.016,7)
    p.lathe(['brass','brass','iron'],(.165*s,-.20,-.165),[(.022,0),(.026,-.05),(.046,-.13),(.038,-.132)],12,slot=G,wear=.4)
    p.tube('leather',[(.075*s,.19,-.030),(.085*s,.215,.045),(.092*s,.12,.215),(.100*s,-.06,.205),(.105*s,-.16,.06),(.085*s,-.18,-.03)],.017,5)
p.rod('leather',(-.092,.06,.222),(.092,.06,.222),.012,5); p.box('brass',(0,.06,.230),(.034,.030,.010),.004,slot=G)
p.cyl('white',(.075,.02,-.262),.030,.012,12,rot=(-90,30,0),slot=G); p.box('red',(.078,.026,-.276),(.004,.024,.003),.001,(0,0,-30),slot=G)
p.done(F)

# ───────── hats
p=Prop('Int_GParty')
p.lathe(['ff5a8a','ffd23e','3fb7e8','ff5a8a','ffd23e','3fb7e8'],(0,-.030,0),[(.098,0),(.080,.045),(.063,.09),(.046,.135),(.029,.18),(.014,.22),(.004,.245)],14,rot=(0,0,-9),slot=G,wear=.05)
p.ball('white',(.036,.215,0),.026,9,6,.18,wear=0)
for s in (-1,1): p.tube('white',[(.095*s,-.03,0),(.118*s,-.12,.01),(.07*s,-.22,.05),(0,-.24,.07)],.0035,4)
p.done(F)

p=Prop('Int_GPropeller')
cs=['d9433a','f2c02a','2f7fc4','4aa35a','d9433a','f2c02a','2f7fc4','4aa35a']
R=[(.128,-.075),(.130,-.040),(.112,.008),(.075,.040),(.022,.052)]
for k in range(8):
    n=3; V=[]; Fc=[]
    for r,y in R:
        for i in range(n+1): a=2*pi*(k+i/n)/8; V.append((r*cos(a),y,r*sin(a)*1.04))
    for j in range(len(R)-1):
        for i in range(n): q=j*(n+1)+i; Fc.append([q,q+n+1,q+n+2,q+1])
    p.mesh(cs[k],V,Fc,[.05]*len(V)); p.mesh(cs[k],[(x*.97,y-.002,z*.97) for x,y,z in V],[f[::-1] for f in Fc],[0]*len(V))
p.ball('d9433a',(0,-.070,.135),(.080,.012,.070),12,4,rot=(8,0,0)); p.ball('f2c02a',(0,.052,0),(.022,.012,.022),9,4,slot=G); p.rod('steel',(0,.05,0),(0,.105,0),.005,6,G)
p.done(F)
p=Prop('Int_GBlades')                                                                              # spins about its origin
for s in (-1,1):
    with p.at((0,0,0),(0,90-90*s,0)): p.slab('d9433a' if s>0 else 'f2c02a',[(.0,-.016),(.10,-.030),(.135,.0),(.10,.030),(.0,.016)],.006,(0,.0,0),(68,0,0),slot=G)
p.ball('2f7fc4',(0,.004,0),(.014,.014,.014),8,5,slot=G)
p.done(F)

p=Prop('Int_GChef')
p.lathe(['white','white'],(0,-.065,0),[(.126,0),(.126,.075),(.122,.080)],18,sq=1.04,wear=.05)
for i in range(9):
    a=2*pi*i/9; p.ball('white',(.082*cos(a),.085+.012*(i%2),.085*sin(a)),(.066,.078,.066),10,7,.03,wear=0)
p.ball('white',(0,.125,0),(.098,.055,.098),12,6,.04,wear=0)
p.done(F)

p=Prop('Int_GTopHat')
p.lathe(['black','black','oxblood','oxblood','black','black'],(0,-.045,0),[(.188,-.004),(.190,.008),(.122,.014),(.120,.060),(.121,.062),(.128,.215),(.120,.222)],20,slot=G,sq=1.05,wear=.35)
p.tube('black',circle(.190,.200,20,-.040),.008,5,slot=G,closed=True); p.box('gold',(.122,.0,.01),(.012,.036,.044),.004,slot=G); p.slab('white',[(-.028,-.040),(.028,-.040),(.028,.040),(-.028,.040)],.004,(.112,.045,.075),(0,58,14)); p.box('red',(.1155,.052,.0775),(.018,.018,.002),.0005,(0,58,14+45),wear=0)
p.done(F)

p=Prop('Int_GViking')
p.ball('steel',(0,-.070,0),(.134,.120,.138),16,9,.01,slot=G,wear=.5,cut=(.5,1)); p.ring('brass',(0,-.062,0),.134,.014,18,6,slot=G,wear=.6); p.tube('brass',[(0,-.05,.142),(0,.02,.110),(0,.052,.03),(0,.052,-.03),(0,.02,-.110),(0,-.05,-.142)],.011,6,slot=G)
for i in range(8): a=2*pi*(i+.5)/8; p.ball('brass',(.138*cos(a),-.062,.142*sin(a)),.010,7,5,slot=G)
for s in (-1,1):
    p.cyl('brass',(.118*s,-.030,0),.038,.022,12,rot=(0,0,-62*s),slot=G)
    p.tube(['e9dcc0'],[(.125*s,-.022,0),(.185*s,.000,.005),(.225*s,.055,.012),(.232*s,.120,.020),(.212*s,.170,.030)],.034,9,r2=.006,wear=.35)
for s in (-1,1): p.tube('d9983a',[(.128*s,-.09,.02),(.138*s,-.17,.03),(.130*s,-.26,.045),(.136*s,-.33,.05)],.017,7,wear=0); p.ball('oxblood',(.134*s,-.30,.048),(.021,.012,.021),8,4)
p.done(F)

p=Prop('Int_GHalo')
p.ring('ffe37a',(0,.125,0),.105,.013,24,8,rot=(-8,0,6),slot=L,wear=0); p.rod('steel',(0,-.01,-.118),(0,.110,-.108),.003,4)
p.done(F)

p=Prop('Int_GDisco')                                                                               # a whole head: middle at the origin
n,m=20,12; R=.195
for j in range(m):
    a,b=[pi*(k/m)-pi/2 for k in (j,j+1)]
    if j<1: continue
    for i in range(n):
        q0,q1=[2*pi*(i+k)/n for k in (0.06,.94)]; a1=a+(b-a)*.06; b1=a+(b-a)*.94; r=R
        V=[(r*cos(t)*cos(q),r*1.04*sin(t),r*cos(t)*sin(q)) for t,q in ((a1,q0),(a1,q1),(b1,q1),(b1,q0))]
        c=mixc('cfd6e2','6f7c92',p.r.random()); k=p.r.random(); c=mixc(c,('ff7ac0','6fd0ff','ffe08a')[int(k*30)%3],.55) if k<.3 else c
        p.mesh(c,V,[[0,1,2,3][::-1]],[0]*4,G)
p.ball('2a2c33',(0,0,0),(R*.985,R*1.022,R*.985),20,12,slot=G,wear=0,cut=(.09,1)); p.cyl('gold',(0,.195,0),.034,.030,12,slot=G); p.ring('gold',(0,.240,0),.018,.005,10,5,(90,0,0),slot=G)
p.ring('gold',(0,-.180,0),.090,.014,16,6,slot=G)
p.done(F)

# ───────── faces
p=Prop('Int_GNose'); p.ball('e8261c',(0,-.004,-.010),(.036,.034,.036),14,9,slot=G,wear=0); p.done(F)

p=Prop('Int_GPatch')
p.ball('black',(.038,-.002,.006),(.036,.032,.012),12,6,slot=G,wear=.3); p.tube('black',[(.064,.014,.0),(.098,.040,-.050),(.108,.056,-.130)],.0055,5); p.tube('black',[(.018,.018,.008),(-.030,.050,.004),(-.082,.076,-.050),(-.100,.088,-.130)],.0055,5)
p.done(F)

p=Prop('Int_GDisguise')
for s in (-1,1):
    p.ring('black',(.037*s,.0,.014),.033,.0065,16,6,rot=(90,0,0),slot=G,wear=.2); p.tube('black',[(.070*s,.008,.012),(.096*s,.012,-.030),(.104*s,.008,-.110)],.005,5,slot=G)
    p.ball('2b1d16',(.038*s,.052,.016),(.038,.013,.013),10,5,.12,rot=(0,0,-14*s),wear=0); p.ball('2b1d16',(.030*s,-.078,.030),(.040,.017,.018),10,6,.12,rot=(0,0,-16*s),wear=0)
p.rod('black',(-.010,.006,.018),(.010,.006,.018),.005,5,G)
p.ball('e8926a',(0,-.030,.040),(.022,.038,.034),12,7,slot=G,wear=0); p.ball('e8926a',(0,-.048,.052),(.031,.024,.028),12,7,slot=G,wear=0)
p.done(F)

p=Prop('Int_GSnorkel')
for s in (-1,1): p.ball('9fd8e8',(.040*s,-.004,.022),(.035,.030,.010),12,6,slot=G,wear=0)
out=[(-.085,.030),(-.050,.042),(.050,.042),(.085,.030),(.088,-.020),(.058,-.040),(.018,-.034),(0,-.018),(-.018,-.034),(-.058,-.040),(-.088,-.020)]
p.tube('ff7a1c',[(x,y,.018) for x,y in out],.011,7,slot=G,wear=.1,closed=True); p.tube('ff7a1c',[(x,y,.002) for x,y in out],.010,6,slot=G,wear=.1,closed=True); p.rod('ff7a1c',(0,.036,.018),(0,-.016,.022),.006,5,G)
for s in (-1,1): p.tube('black',[(.088*s,.006,.004),(.108*s,.010,-.050),(.112*s,.012,-.130)],.009,5)
p.tube('ffd21f',[(.0,-.098,.045),(.040,-.110,.045),(.085,-.098,.015),(.116,-.050,-.020),(.124,.040,-.040),(.130,.190,-.055),(.128,.250,-.060)],.012,8,slot=G,wear=.1); p.cyl('ff7a1c',(.128,.235,-.060),.016,.040,10,slot=G)
p.done(F)

# ───────── the machine: back at z=0, .92 wide, 1.95 high, .62 deep. Takes bottle caps only
p=Prop('Int_HVending')
body='8c2f5a'
p.box(body,(0,1.0,.28),(.92,1.86,.56),.035,wear=.7); p.box('black',(0,.045,.28),(.84,.09,.50),.01)
for s in (-1,1): p.box('gold',(.452*s,1.0,.555),(.022,1.80,.022),.006,slot=G)
p.box('black',(-.12,1.02,.553),(.60,1.08,.02),.008); 
with p.using(L):
    p.box('ffe9b8',(-.12,1.02,.558),(.56,1.04,.006),.002,wear=0)
for j in range(4):
    p.box('steel',(-.12,.60+.27*j,.590),(.56,.018,.070),.004,slot=G)
goods=[('ff4fa0',.10),('ffc91f',.11),('white',.12),('steel',.13),('5fae93',.12),('d9433a',.10),('2f7fc4',.13),('f2b51d',.09),('e59ab0',.10),('8a6bd0',.12),('ef6c1a',.11),('dfe4e8',.10)]
for k,(c,h) in enumerate(goods):
    x=-.33+.21*(k%3); y=.612+.27*(k//3)
    if k%3==0: p.box(c,(x,y+h/2,.592),(.095,h,.055),.012,slot=G)
    elif k%3==1: p.ball(c,(x,y+h/2,.592),(.050,h/2,.034),11,7,slot=G,wear=0)
    else: p.cyl(c,(x,y,.592),.036,h,12,r2=.026,slot=G)
p.box('9fc4d0',(-.12,1.56,.606),(.60,.012,.10),.003,slot=G)
p.box('black',(.315,1.18,.553),(.20,.62,.02),.008); p.box('steel',(.315,1.32,.566),(.150,.20,.012),.004,slot=G)
for i in range(6): p.box('cream',(.275+.080*(i%2),1.375-.055*(i//2),.576),(.050,.034,.012),.004)
p.box('black',(.315,1.14,.568),(.080,.018,.014),.002,wear=0); p.box('gold',(.315,1.14,.564),(.120,.062,.008),.004,slot=G); p.ball(YEL,(.315,1.03,.572),(.030,.030,.010),12,5,slot=L)
p.box('black',(-.12,.315,.556),(.56,.20,.02),.006); p.box('iron',(-.12,.315,.572),(.52,.16,.012),.004,(8,0,0),slot=G)
# a crown cap as big as a dinner plate on top
p.box('oxblood',(0,1.80,.565),(.84,.22,.05),.02,wear=.6)
n=21; V=[]; 
for r,y in ((.115,0),(.150,.0),(.150,-.022),(.168,-.050)):
    for i in range(n*2): a=2*pi*i/(n*2); k=r*(1+(.05 if i%2 else -.02)*(1 if y<-.01 else 0)); V.append((k*cos(a),y,k*sin(a)))
Fc=[list(range(n*2))]
for j in range(3):
    for i in range(n*2): Fc.append([j*n*2+i,j*n*2+(i+1)%(n*2),(j+1)*n*2+(i+1)%(n*2),(j+1)*n*2+i])
with p.at((0,2.02,.36),(74,0,0)): p.mesh('d8a22c',V,Fc,[.5]*len(V),G); p.cyl('c0302a',(0,.001,0),.108,.004,24,slot=G); p.slab('white',[(.070*cos(math.radians(90+36*i))*(1 if i%2==0 else .42),.070*sin(math.radians(90+36*i))*(1 if i%2==0 else .42)) for i in range(10)],.004,(0,.007,0),(-90,0,0),wear=0)
for s in (-1,1): p.box('black',(.36*s,.02,.28),(.06,.04,.40),.006)
p.done(F)
finish('Gear.blend')
