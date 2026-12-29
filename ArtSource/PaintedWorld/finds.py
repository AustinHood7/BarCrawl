"""Midtown's and Brooklyn's finds and trophies (Core/Loot.cs, World/GrabbableProp.cs). Metres, front = +z.
In the hand: grip at the origin. Hats: top of a head at the origin (head about .235 wide). The dog has the middle of the head there.
Trophies stand on y=0. sh ArtSource/PaintedWorld/run.sh finds.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Interior'; G='PaintedGloss'; L='PaintedGlow'
YEL='f2b51d'; HAZ='e8641c'

# ───────── Midtown: a doorman's whistle on a cord
p=Prop('Int_KWhistle')
p.cyl('brass',(-.02,.0,.02),.034,.04,14,rot=(0,0,90),slot=G); p.box('brass',(0,.022,.062),(.036,.024,.085),.006,slot=G); p.box('black',(0,.036,.040),(.024,.006,.014),.002)
p.box('steel',(0,.022,.106),(.030,.018,.010),.003,slot=G); p.ring('brass',(0,-.012,-.022),.012,.004,9,5,(0,90,0),slot=G)
p.tube('red',[(0,-.02,-.03),(.02,-.07,-.05),(-.015,-.12,-.04),(.02,-.17,-.02),(.0,-.21,-.04)],.006,5); p.ball('red',(0,-.225,-.04),(.018,.028,.018),7,5)
p.done(F)

# ───────── the giant foam finger. Hand goes up the bottom, the finger points along +z
p=Prop('Int_KFinger')
foam='2f6fd0'
p.slab(foam,[(-.13,-.10),(.13,-.10),(.16,.02),(.155,.22),(.10,.27),(.085,.30),(.075,.66),(.045,.73),(-.01,.73),(-.04,.66),(-.045,.30),(-.10,.275),(-.155,.22),(-.16,.02)],.11,(0,0,0),(90,0,0),wear=.25,b=.03)
for i,x in enumerate((-.10,-.035,.03,.095)):
    if i in (1,2) or True: p.box('1f4f9c',(x,.058,.20-.012*abs(i-1.5)),(.010,.006,.13),.002,wear=0)
with p.at((.155,0,.06),(0,38,0)): p.slab(foam,[(-.05,-.05),(.05,-.05),(.055,.12),(.03,.17),(-.02,.17),(-.05,.12)],.10,(0,0,0),(90,0,0),wear=.25,b=.03)
p.box('white',(0,.060,.02),(.20,.008,.10),.002,wear=.2)
for x,h in ((-.062,.07),(-.02,.07),(.02,.07)): p.box('red',(x,.066,.02),(.014,.004,h),.001,wear=0)
p.box('red',(-.041,.066,.02),(.03,.004,.014),.001,wear=0); p.box('red',(.062,.066,.02),(.014,.004,.07),.001,wear=0)
p.ball(HAZ,(0,.052,.42),(.03,.014,.05),7,4,.1)
p.done(F)

# ───────── rare: the light off the roof of a cab, worn like a crown
p=Prop('Int_KTaxi')
p.box('black',(0,.0,0),(.34,.03,.17),.008); p.box(YEL,(0,.085,0),(.40,.14,.15),.028,slot=L,wear=0); 
for s in (-1,1):
    with p.at((0,.085,.0765*s),(0,0 if s>0 else 180,0)):
        k=dict(wear=0)
        p.box('black',(.115,.028,0),(.062,.018,.006),.001,**k); p.box('black',(.115,-.008,0),(.018,.066,.006),.001,**k)          # T
        for t in (-1,1): p.box('black',(.040+.017*t,0,0),(.016,.080,.006),.001,(0,0,22*t),**k)                                       # A
        p.box('black',(.040,-.012,0),(.036,.013,.007),.001,**k)
        for t in (-1,1): p.box('black',(-.045,0,0),(.016,.086,.006+.001*t),.001,(0,0,36*t),**k)                                        # X
        p.box('black',(-.115,0,0),(.018,.078,.006),.001,**k)                                                                         # I
    p.box('black',(.19*s,.085,0),(.018,.125,.13),.004)
    p.tube('black',[(.13*s,-.005,0),(.125*s,-.12,.01),(.07*s,-.20,.04),(0,-.225,.06)],.007,5)
for i in range(6):
    for j in range(2): p.box('black' if (i+j)%2 else 'white',(-.15+.06*i,-.010+.0*j,.087),(.028,.018,.006),.001,wear=0)
p.done(F)

# ───────── hats of Midtown: the green lady's crown, in foam, and a hot dog
p=Prop('Int_KCrown')
gr='5fae93'; 
p.ring(gr,(0,-.045,0),.128,.024,18,6,wear=.4); p.ring('4a8d78',(0,-.012,0),.122,.014,18,5)
for i in range(7):
    a=math.radians(-90+30*i); 
    with p.at((.125*sin(a),.0,.125*cos(a)),(0,math.degrees(a),0)): p.box(gr,(0,.085,.022),(.036,.20,.022),.004,(16,0,0),taper=(.25,1))
p.done(F)
p=Prop('Int_KHotdog')
with p.at((0,.035,0),(0,0,0)):
    p.ball('d79a52',(0,.0,0),(.115,.075,.235),13,8,.02,wear=.3)
    p.ball('b5442c',(0,.055,0),(.052,.050,.275),11,7,slot=G,wear=.05)
    p.tube('f0c02c',[(.028*(-1)**i,.108-.0012*abs(i-7)**2*.4,-.20+.40*i/14) for i in range(15)],.0095,5,slot=G)
    p.tube('green',[(.045,.085,-.18),(.058,.080,-.05),(.046,.086,.08),(.056,.080,.18)],.010,5)
for s in (-1,1): p.tube('black',[(.105*s,-.0,0),(.12*s,-.12,.01),(.07*s,-.21,.05),(0,-.235,.07)],.006,5)
p.done(F)

# ───────── Brooklyn: air horn
p=Prop('Int_KHorn')
p.cyl('white',(0,-.10,0),.032,.13,12,slot=G); p.cyl('red',(0,-.075,0),.0335,.055,12,slot=G); p.cyl('steel',(0,.03,0),.026,.018,12,slot=G,r2=.018)
p.box('red',(0,.062,-.004),(.036,.034,.05),.008,slot=G); p.box('red',(0,.084,-.022),(.026,.012,.05),.004,(-14,0,0),slot=G)
p.lathe(['red','red','red','coral','deep'],(0,.062,.02),[(.014,0),(.016,.05),(.026,.10),(.058,.155),(.050,.150)],14,(90,0,0),slot=G,wear=.15)
p.done(F)

# ───────── extinguisher: hose to the right hand, the bottle hangs under it
p=Prop('Int_KExtinguisher')
p.cyl('red',(0,-.46,-.02),.075,.36,16,b=.012,slot=G); p.ball('red',(0,-.10,-.02),(.075,.045,.075),14,6,slot=G); p.cyl('iron',(0,-.475,-.02),.078,.03,16)
p.box('cream',(0,-.28,.056),(.085,.13,.006),.002); p.box('black',(0,-.25,.0595),(.06,.02,.003),.001,wear=0); p.box('black',(0,-.29,.0595),(.06,.008,.003),.001,wear=0); p.box('black',(0,-.31,.0595),(.06,.008,.003),.001,wear=0)
p.cyl('brass',(0,-.065,-.02),.024,.05,10,slot=G); p.box('black',(0,.0,-.01),(.028,.022,.15),.006,slot=G); p.box('black',(0,.036,-.02),(.024,.014,.15),.005,(-9,0,0),slot=G)
p.cyl('white',(.030,-.045,-.02),.018,.012,10,rot=(0,0,-90),slot=G)
p.tube('rubber',[(0,-.045,.01),(.05,-.05,.07),(.09,-.16,.08),(.075,-.20,.12),(.03,-.09,.17),(.01,.0,.19)],.012,7); p.lathe(['black','black','iron'],(.008,.012,.185),[(.014,0),(.022,.05),(.034,.12)],10,(80,0,0))
p.done(F)

# ───────── rare: the dog. The front half of a mascot, open where the face looks out
p=Prop('Int_KDog')
fur='c98a45'; ear='7a4a24'
n=16; prof=[(.128,-.25),(.150,-.19),(.168,-.09),(.178,.02),(.170,.12),(.130,.20),(.06,.235)]
V=[(r*cos(2*pi*i/n),y,r*sin(2*pi*i/n)*1.04) for r,y in prof for i in range(n)]; Fs=[]
for j in range(len(prof)-1):
    for i in range(n):
        a=360*(i+.5)/n
        if 42<a<138 and 1<=j<=3: continue                                                   # the hole you look through
        q=[j*n+i,(j+1)*n+i,(j+1)*n+(i+1)%n,j*n+(i+1)%n]; Fs+=[q]
p.mesh([fur,mixc(fur,ear,.25)],V,Fs,[.1]*len(V)); p.mesh(ear,[(x*.97,y,z*.97) for x,y,z in V],[f[::-1] for f in Fs],[0]*len(V)); p.ball(fur,(0,.225,0),(.075,.022,.075),12,4)
p.ball('e6c79a',(0,.135,.215),(.085,.055,.10),11,7,.02); p.ball('black',(0,.165,.310),(.034,.026,.024),9,6,slot=G,wear=0); p.tube('black',[(0,.12,.312),(.0,.10,.308),(.05,.095,.275)],.005,5); p.tube('black',[(.0,.10,.308),(-.05,.095,.275)],.005,5)
p.ball('d8586a',(.02,.075,.285),(.026,.042,.012),8,5,slot=G,wear=0)                          # tongue, always out
for s in (-1,1):
    p.ball('white',(.062*s,.205,.135),(.036,.040,.026),9,6,slot=G,wear=0); p.ball('black',(.060*s+.008,.205+.006*s,.160),(.017,.020,.010),8,5,slot=G,wear=0)
    with p.at((.155*s,.17,.0),(0,8*s,24*s)): p.ball(ear,(.02*s,-.12,0),(.032,.15,.075),10,7,.04); p.ball(ear,(.0,.0,0),(.04,.04,.06),8,5)
p.ring('red',(0,-.235,0),.135,.020,16,6); p.cyl('gold',(0,-.285,.14),.03,.008,12,rot=(80,0,0),slot=G)
p.done(F)

# ───────── hats of Brooklyn: a cooking pot, and a traffic cone
p=Prop('Int_KPot')
p.lathe(['tin','steel','steel','tin','steel'],(0,.045,0),[(.0,0),(.118,.0),(.132,-.02),(.134,-.12),(.142,-.125)],16,slot=G,wear=.3)
p.lathe(['iron','iron'],(0,.0,0),[(.128,-.06),(.128,.035)],16); 
p.rod('black',(0,-.055,-.13),(0,-.02,-.33),.013,8,G); p.box('black',(.145,-.05,0),(.03,.018,.07),.006,slot=G); p.cyl('beer',(.05,.045,.03),.03,.004,9)
p.done(F)
p=Prop('Int_KCone')
p.box(HAZ,(0,-.035,0),(.30,.022,.30),.012,(0,14,0),wear=.6); p.lathe([HAZ,'white',HAZ,'white',HAZ,HAZ],(0,-.025,0),[(.112,0),(.092,.09),(.080,.14),(.058,.24),(.046,.29),(.022,.40),(.018,.405)],14,wear=.4)
p.done(F)

# ───────── trophy: a tabletop jukebox. .62 wide, .82 high, .42 deep, with a carrying rope because somebody has done this before
p=Prop('Int_HJukebox')
p.box('walnut',(0,.20,0),(.60,.38,.38),.03,wear=.8); p.box('oxblood',(0,.20,.192),(.46,.26,.012),.006)
for i in range(7): p.box('brass',(-.18+.06*i,.20,.202),(.012,.24,.012),.003,slot=G)
arch=[(.29*cos(math.radians(a)),.42+.36*sin(math.radians(a))) for a in range(0,181,15)]
p.slab('walnut',[(.29,.38)]+arch+[(-.29,.38)],.36,(0,0,0),wear=.8); p.slab('cream',[(x*.72,.40+(y-.42)*.72) for x,y in arch],.02,(0,.0,.185),wear=0)
p.slab('ffb43c',[(x*.66,.415+(y-.42)*.64) for x,y in arch],.012,(0,0,.196),slot=L,wear=0)
for r,c in ((.255,'ff5a3c'),(.225,'ffd24a')): p.tube(c,[(r*cos(math.radians(a)),.42+r*1.24*sin(math.radians(a)),.192) for a in range(0,181,12)],.016,6,slot=L)
for s in (-1,1): p.rod('5fe0c0',(.265*s,.05,.178),(.265*s,.40,.178),.020,8,L); p.box('brass',(.265*s,.41,.178),(.05,.03,.05),.006,slot=G); p.box('brass',(.265*s,.035,.178),(.05,.03,.05),.006,slot=G)
p.cyl('black',(0,.50,.200),.085,.006,16,rot=(90,0,0),slot=G); p.cyl('red',(0,.50,.206),.028,.004,12,rot=(90,0,0))
p.box('cream',(0,.365,.200),(.34,.045,.02),.004); 
for i in range(6): p.box('red' if i%2 else 'white',(-.135+.054*i,.365,.213),(.036,.026,.01),.003,slot=G)
p.box('brass',(0,.80,0),(.14,.02,.10),.006,slot=G); p.tube('bone',[(-.30,.52,0),(-.36,.70,.02),(-.20,.90,0),(.20,.90,0),(.36,.70,-.02),(.30,.52,0)],.013,6)
p.done(F)

# ───────── trophy: the goose. Stands on y=0, .8 tall. Wings are separate: root at the origin, tip along +x
p=Prop('Int_HGoose')
w='e9e4d4'; o='e07a22'
p.ball(w,(0,.30,-.02),(.135,.125,.225),14,9,.03,wear=.05); p.ball(w,(0,.29,.13),(.105,.115,.10),11,7,.02,wear=0); p.ball('d8d2c0',(0,.355,-.24),(.07,.035,.10),9,5,.05,(20,0,0),wear=0)
p.tube(w,[(0,.36,.16),(0,.50,.235),(0,.62,.215),(0,.72,.20)],.050,10,r2=.036); p.ball(w,(0,.745,.225),(.050,.046,.066),11,7,wear=0)
p.box(o,(0,.735,.315),(.046,.030,.095),.010,(5,0,0),taper=(.8,1),slot=G); p.box('b85c14',(0,.721,.312),(.040,.006,.090),.002,(7,0,0)); p.ball(o,(0,.760,.275),(.026,.022,.026),8,5,slot=G)
for s in (-1,1):
    p.ball('black',(.042*s,.757,.246),(.009,.012,.012),8,5,slot=G,wear=0); p.box('b9b19c',(.040*s,.774,.248),(.014,.007,.040),.002,(0,0,-26*s))         # the eyebrows of someone who bites
    p.rod(o,(.062*s,.20,.0),(.062*s,.02,.02),.014,7); p.slab(o,[(-.022,-.03),(.022,-.03),(.055,.09),(.0,.105),(-.055,.09)],.010,(.062*s,.008,.03),(90,0,0))
p.box('red',(0,.565,.222),(.105,.030,.105),.012,(12,0,0)); p.box('red',(.03,.50,.275),(.05,.12,.012),.004,(14,0,18))                                     # a scarf. Somebody loves it
p.done(F)
p=Prop('Int_HGooseWing')
p.ball(w,(.11,.0,-.02),(.135,.020,.085),10,5,.03,wear=0)
for i in range(5): p.ball('cfc8b4',(.15+.035*i,-.004,-.06-.02*(4-i)),(.045,.010,.085),7,4,.03,(0,-18+9*i,0),wear=0)
p.done(F)
finish('Finds.blend')
