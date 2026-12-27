"""Everything that fills The Dive. blender-launcher -b --factory-startup --python-exit-code 1 --python ArtSource/PaintedWorld/dive.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
start(); F='Interior'
G='PaintedGloss'; L='PaintedGlow'
def bottle(p,x,z,kind,s=1,y=0):
    body,label,cap={0:('bottle','cream','brass'),1:('amber','paper','oxblood'),2:('oxblood','gold','black'),3:('blue','white','tin'),4:('beer','oxblood','walnut'),
        5:('teal','cream','copper'),6:('char','gold','oxblood'),7:('sky','navy','cream'),8:('olive','paper','gold'),9:('purple','cream','gold')}[kind]
    w=(.036,.045,.040,.034,.048,.038,.046,.036,.033,.044)[kind]*s; h=(.19,.15,.17,.21,.13,.18,.16,.2,.22,.14)[kind]*s; k=h*1.55; n=8 if kind%3 else 6
    with p.at((x,y,z),(0,p.r.uniform(0,60),0)):
        p.lathe([body,body,label,body,body,body,cap,cap],(0,0,0),[(w*.92,0),(w,.012,.2),(w*1.0,h*.28,0),(w*1.03,h*.30,.5),(w*1.03,h*.78,.5),(w,h*.8,0),(w,h*.96,0),(w*.42,h*1.18,.1),(w*.38,k-.03,.1),(w*.5,k-.028,.5),(w*.48,k,.4)],n,slot=G)
def glass(p,x,z,y=0,full=None,s=1):
    p.lathe(['tin','tin','tin'],(x,y,z),[(.03*s,0,.2),(.032*s,.015*s,0),(.04*s,.12*s,.1),(.036*s,.121*s,.1)],8,slot=G)
    if full: p.lathe([full,full,'cream'],(x,y,z),[(.028*s,.016*s,0),(.0405*s,.1*s,0),(.041*s,.1*s,0),(.042*s,.127*s,0)],8,slot=G)
def pint(p,x,z,y=0,c='beer',level=.12):
    p.lathe([mixc(c,'white',.2),c,'cream','cream'],(x,y,z),[(.032,0,.2),(.034,.02,0),(.034+.012*level/.15,level,0),(.047,level+.002,0),(.049,level+.022,0)],9,slot=G)

# ── behind the counter ──
for v,name in enumerate('ABC'):
    p=Prop('Int_PBottles'+name); r=p.r; x=-.62
    while x<.62:
        k=r.randrange(10); s=r.uniform(.92,1.18)
        bottle(p,x,r.uniform(-.055,-.02),k,s)
        if r.random()<.5: bottle(p,x+.05,r.uniform(.05,.075),r.randrange(10),s*.86)
        x+=r.uniform(.092,.125)
    p.done(F,9000)
p=Prop('Int_PMugShelf')                                  # tankards upside down, glasses, a folded towel
for i in range(5):
    x=-.55+i*.13; p.lathe(['tin','sky','sky','tin'],(x,0,.02),[(.05,0,.4),(.052,.015,0),(.047,.12,0),(.046,.135,.4),(.03,.14)],8,slot=G); p.ring('tin',(x+.06,.07,.02),.032,.009,8,5,(90,0,0),slot=G)
for i in range(7): glass(p,.13+i%4*.085,-.03+.085*(i//4),0)
for i in range(3): p.box(['cream','red','cream'][i],(.5,.015+.028*i,.01),(.17-.01*i,.028,.13),.008)
p.done(F)
p=Prop('Int_PRegister')                                  # a big brass cash register
p.box('walnut',(0,.05,0),(.50,.10,.42)); p.box('walnut',(0,.055,.215),(.42,.065,.012)); p.cyl('brass',(0,.055,.22),.014,.02,8,rot=(90,0,0))
p.box('brass',(0,.19,-.05),(.46,.19,.30),.02,taper=(.94,.8)); p.box('oxblood',(0,.33,-.09),(.44,.14,.20),.02); p.box('brass',(0,.44,-.09),(.47,.09,.16),.025)
p.box('cream',(0,.445,-.005),(.30,.055,.012),slot=L); 
for j,t in enumerate(('.00','5')): p.box('black',(-.05+.11*j,.445,.003),(.05,.034,.006),.002)
for r_ in range(3):
    for i in range(6): p.cyl('cream' if (i+r_)%5 else 'oxblood',(-.165+.066*i,.145+.055*r_,.115-.032*r_),.019,.028,8,rot=(62,0,0))
p.rod('tin',(.25,.2,-.05),(.33,.34,.02),.013); p.ball('oxblood',(.335,.36,.025),.032,8,5)
for s in (-1,1): p.box('gold',(s*.19,.335,.012),(.045,.10,.012))
p.done(F)
p=Prop('Int_PGlassRack')                                 # stemware hanging under a timber frame, for over the counter
for z in (-.13,0,.13): p.box('walnut',(0,0,z),(1.5,.035,.04))
for x in (-.73,.73): p.box('walnut',(x,.02,0),(.05,.05,.36)); p.rod('iron',(x,.03,0),(x,.46,0),.009)
for i in range(11):
    for z in (-.065,.065):
        if (i*7+int(z>0)*3)%9==0: continue
        x=-.62+.124*i; p.lathe(['sky','sky','sky','sky','tin'],(x,-.205,z),[(.03,0,.1),(.041,.05,0),(.034,.095,0),(.006,.115,0),(.006,.185,0),(.032,.196,.2)],8,slot=G)
p.done(F)
p=Prop('Int_PTapTower')                                  # ship's-wheel tap tower for the counter end
p.cyl('brass',(0,0,0),.10,.04,14); p.cyl('copper',(0,.04,0),.062,.30,12); p.cyl('brass',(0,.33,0),.08,.035,14); p.ball('gold',(0,.42,0),.055,10,6)
for i,c in enumerate(('oxblood','teal','ochre')):
    a=-40+40*i
    with p.at((0,.24,0),(0,a,0)): p.rod('brass',(0,0,.04),(0,0,.13),.016); p.rod('brass',(0,0,.12),(0,-.06,.135),.013); p.lathe(c,(0,.015,.105),[(.012,0),(.026,.05,.4),(.03,.14,.6),(.018,.17,.5)],8)
p.done(F)
p=Prop('Int_PCounterClutter')                            # jars, napkins, peanuts, tips: 1.1 m of counter
p.lathe(['tin','mint','mint','oxblood','oxblood'],(-.46,0,0),[(.075,0,.3),(.082,.02,0),(.082,.17,0),(.07,.2,.3),(.072,.24,.5),(.02,.25)],10,slot=G)
for i in range(7): p.ball('bone',(-.46+.045*cos(i*2.4),.05+.022*i,.05*sin(i*2.4)+.012),.029,6,4,slot=G)
p.lathe('walnut',(-.21,0,.06),[(.05,0,.3),(.085,.05,.9),(.075,.052,.3),(.055,.03)],10)
for i in range(14): a=i*2.4; q=.055*(i/14)**.5; p.ball('pine',(-.21+q*cos(a),.045+.012*(1-i/14),.06+q*sin(a)),(.015,.011,.011),5,3)
p.box('char',(.02,.055,-.02),(.13,.11,.09)); p.box('white',(.02,.07,-.02),(.10,.115,.055),.004)
for i,(c,h) in enumerate((('oxblood',.15),('ochre',.14))): p.lathe([c,c,'white'],(.16+.06*i,0,-.01),[(.024,0,.2),(.026,h*.7,.1),(.012,h*.82),(.007,h)],8)
p.lathe(['sky','sky','tin'],(.36,0,.02),[(.055,0,.2),(.06,.02,0),(.062,.15,.1),(.057,.152)],9,slot=G)
for i in range(4): p.box(['green','olive'][i%2],(.36+.018*(i-1.5),.09+.02*i,.02),(.055,.09,.006),.001,(12*i-10,30*i,14*i-20))
p.box('paper',(.36,.07,.083),(.075,.05,.006),.002)
for i in range(4): p.cyl('gold' if i%2 else 'tin',(.47+.02*(i%3),.0+.006*i,.09-.02*i),.014,.005,8)
p.done(F)
p=Prop('Int_PPints')                                     # half-finished round, coasters, crumpled napkin
for i,(x,z,l) in enumerate(((-.12,.05,.12),(.07,-.06,.06),(.14,.1,.1))):
    p.cyl('oxblood' if i else 'paper',(x,0,z),.058,.006,10,b=.001); pint(p,x,z,.006,('beer','amber','beer')[i],l)
p.ball('white',(-.03,.02,.14),(.035,.02,.03),6,4,.25); p.done(F)

# ── walls ──
p=Prop('Int_PDartboard')
p.box('walnut',(0,0,0),(.74,.74,.05),.012); p.box('char',(0,0,.022),(.68,.68,.02))
def seg(r0,r1,a0,a1,c,z,st=2):
    P_=[(r0*cos(a0+(a1-a0)*i/st),r0*sin(a0+(a1-a0)*i/st)) for i in range(st+1)]+[(r1*cos(a1+(a0-a1)*i/st),r1*sin(a1+(a0-a1)*i/st)) for i in range(st+1)]
    n=len(P_); p.mesh(c,[(x,y,z) for x,y in P_]+[(x,y,z-.02) for x,y in P_],[list(range(n)),list(range(n,2*n))[::-1]]+[[i,(i+1)%n,n+(i+1)%n,n+i] for i in range(n)],[.12]*(2*n))
for i in range(20):
    a=(i-.5)*pi/10; b=a+pi/10; k=i%2
    for r0,r1,c in ((.03,.13,('black','cream')),(.13,.15,('red','green')),(.15,.225,('black','cream')),(.225,.245,('red','green')),(.245,.30,('black','black'))): seg(r0,r1,a,b,c[k],.045,1)
p.cyl('green',(0,0,.03),.028,.018,10,rot=(90,0,0)); p.cyl('red',(0,0,.045),.012,.006,8,rot=(90,0,0)); p.ring('tin',(0,0,.045),.302,.008,24,5,(90,0,0))
for x,y,c in ((.06,.05,'oxblood'),(-.03,.11,'teal'),(.10,-.12,'oxblood')):
    with p.at((x,y,.045),(-12,8,0)): p.rod('tin',(0,0,0),(0,0,.07),.005,5); p.rod('brass',(0,0,.03),(0,0,.08),.008,6); p.box(c,(0,0,.12),(.045,.003,.05),.001); p.box(c,(0,0,.12),(.003,.045,.05),.001)
for s in (-1,1):                                         # open cabinet doors with chalk scores
    with p.at((s*.37,0,.02),(0,s*28,0)): p.box('walnut',(s*.17,0,0),(.33,.74,.03)); p.box('black',(s*.17,0,.017),(.26,.64,.012))
    for i in range(6):
        with p.at((s*.37,0,.02),(0,s*28,0)): p.box('cream',(s*.17+.02*(i%3-1),.24-.085*i,.026),(.10-.02*(i%3),.012,.004),.001,(0,0,4-3*(i%3)))
p.done(F)
p=Prop('Int_POctopus')                                   # the house trophy: an octopus on a shield, cap askew
sh=[(0,-.44),(.24,-.28),(.33,0),(.33,.28),(.2,.36),(0,.40),(-.2,.36),(-.33,.28),(-.33,0),(-.24,-.28)]
p.slab('walnut',sh,.05,wear=1); p.slab('wood',[(x*.85,y*.85) for x,y in sh],.03,(0,0,.03)); p.box('brass',(0,-.33,.055),(.20,.05,.012))
p.ball('coral',(0,.13,.16),(.155,.20,.15),12,8,.03); p.ball(mixc('coral','oxblood',.3),(0,.02,.15),(.13,.09,.12),10,6,.03)
for s in (-1,1):
    p.ball('cream',(s*.075,.055,.27),(.04,.045,.03),8,5,slot=G); p.box('black',(s*.075,.055,.30),(.045,.013,.012),.003,slot=G); p.box(mixc('coral','oxblood',.35),(s*.075,.10,.28),(.10,.026,.045),.008,(0,0,s*14))
r=p.r
for i in range(8):
    a=pi+pi*(i+.5)/8; q=[]; bend=r.choice((-1,1)); LN=r.uniform(.30,.42)
    for k in range(10):
        t=k/9; w=a+bend*(t**2)*1.9; q.append((.06*cos(a)+LN*t*cos(a+bend*.5*t)+.05*t*cos(w*2),-.02+LN*t*sin(a+bend*.5*t)*.9+.05*t*sin(w*2)-.02*t,.13+.10*sin(t*pi)-.03*t))
    p.tube('coral',q,.042,7,r2=.008,wear=.1)
    for k in range(2,8): x,y,z=q[k]; p.ball('bone',(x,y,z+.036*(1-k/10)),(.012,.012,.008),5,3)
with p.at((.03,.31,.15),(0,0,-14)): p.cyl('navy',(0,0,0),.11,.05,12); p.lathe('white',(0,.04,0),[(.10,0),(.145,.045,.5),(.13,.075,.5),(.05,.085)],12); p.slab('black',[(-.10,0),(.10,0),(.07,-.06),(-.07,-.06)],.012,(0,.012,.125),(-65,0,0)); p.ball('gold',(0,.035,.112),.018,6,4)
p.done(F)
p=Prop('Int_PMarlin')
p.box('walnut',(0,-.02,0),(.75,.26,.045),.02)
B=[(-.66,.05,.03,.02),(-.5,.02,.055,.03),(-.3,0,.10,.05),(-.05,0,.135,.065),(.2,.01,.12,.06),(.38,.02,.08,.045),(.47,.03,.045,.03),(.56,.04,.016,.014),(.95,.075,.005,.005)]
V=[];FF=[];cl=[]
for x,y,h,d in B:
    for i in range(8): a=2*pi*i/8+pi/8; V.append((x,y+h*sin(a),.09+d*cos(a)))
for k in range(len(B)-1):
    for i in range(8): FF.append([8*k+i,8*k+(i+1)%8,8*k+8+(i+1)%8,8*k+8+i]); cl.append('navy' if i in(0,1,2,3)and 0 else ('blue' if sin(2*pi*(i+1)/8+0)>0.1 else 'bone'))
FF+=[list(range(8)),list(range(len(V)-8,len(V)))]; cl+=['blue','bone']; p.mesh(cl,V,FF,[.12]*len(V),G)
fin=[(.30,.10),(.24,.33),(.14,.30),(.05,.22),(-.12,.18),(-.32,.13),(-.45,.05),(0,.05)]; p.slab('navy',fin,.02,(0,0,.09),wear=.4)
p.slab('navy',[(-.62,.05),(-.86,.33),(-.80,.12),(-.76,.04),(-.80,-.05),(-.84,-.24)],.02,(0,0,.09),wear=.4); p.slab('blue',[(.22,-.06),(.05,-.24),(.13,-.06)],.012,(0,0,.14),(0,18,0))
p.ball('white',(.41,.045,.135),.02,7,4,slot=G); p.ball('black',(.415,.045,.152),.010,6,3,slot=G); p.done(F)
p=Prop('Int_PWheel')                                     # ship's wheel
p.ring('walnut',(0,0,0),.34,.032,20,8,(90,0,0),wear=.6); p.ring('brass',(0,0,.028),.34,.009,20,5,(90,0,0)); p.cyl('brass',(0,0,-.04),.075,.09,12,rot=(90,0,0)); p.cyl('walnut',(0,0,.04),.045,.025,10,rot=(90,0,0))
for i in range(8):
    a=i*pi/4+.13; d=(cos(a),sin(a)); p.rod('wood',(d[0]*.06,d[1]*.06,0),(d[0]*.36,d[1]*.36,0),.017,7); p.tube('walnut',[(d[0]*.35,d[1]*.35,0),(d[0]*.41,d[1]*.41,0),(d[0]*.47,d[1]*.47,0),(d[0]*.50,d[1]*.50,0)],.022,7,r2=.014,wear=.7)
p.done(F)
p=Prop('Int_PLifebuoy')
for i in range(8): p.ring('white' if i%2 else 'red',(0,0,0),.27,.075,3,8,(90,0,0),arc=(45*i+22,45*i+67),wear=.25)
p.ring('pine',(0,0,.02),.355,.012,24,5,(90,0,0)); p.done(F)
p=Prop('Int_PAnchor')
p.rod('iron',(0,-.42,0),(0,.36,0),.035,8,wear=.8); p.ring('iron',(0,.43,0),.07,.018,12,6,(90,0,0),wear=.8); p.box('walnut',(0,.24,0),(.46,.06,.06))
p.tube('iron',[(-.34,-.12,0),(-.30,-.28,0),(-.17,-.41,0),(0,-.46,0),(.17,-.41,0),(.30,-.28,0),(.34,-.12,0)],.036,8,wear=.8)
for s in (-1,1): p.slab('iron',[(s*.34,.0),(s*.42,-.17),(s*.24,-.17)],.05,wear=1)
p.tube('pine',[(-.05,.40,.03),(.12,.3,.06),(-.03,.12,.07),(.10,-.05,.06),(-.06,-.2,.06),(.05,-.36,.05)],.016,6); p.done(F)
def frame(p,x,y,w,h,kind,rot=0):
    r=p.r
    with p.at((x,y,0),(0,0,rot)):
        c=r.choice(('walnut','brass','char','oxblood','oak')); p.box(c,(0,0,0),(w,h,.03),.008); p.box('paper',(0,0,.014),(w-.05,h-.05,.012),.002); iw,ih=w-.085,h-.085; z=.024
        if kind==0:                                       # the old boat
            p.box('sky',(0,ih*.12,z),(iw,ih*.76,.004),.001); p.box('navy',(0,-ih*.36,z),(iw,ih*.28,.006),.001); p.slab('oxblood',[(-iw*.32,-.0),(iw*.32,0),(iw*.22,-ih*.16),(-iw*.24,-ih*.16)],.006,(0,-ih*.1,z+.003)); p.slab('cream',[(0,0),(iw*.25,0),(0,ih*.42)],.005,(.005,-ih*.05,z+.002)); p.slab('white',[(0,0),(-iw*.18,0),(0,ih*.34)],.005,(-.006,-ih*.05,z+.002))
        elif kind==1:                                     # the founder, moustache and all
            p.box('olive',(0,0,z),(iw,ih,.004),.001); p.slab('char',[(-iw*.36,-ih*.5),(iw*.36,-ih*.5),(iw*.22,-ih*.17),(-iw*.22,-ih*.17)],.006,(0,0,z+.003)); p.ball('skin',(0,ih*.05,z),(iw*.17,ih*.2,.012),8,6); p.box('walnut',(0,-ih*.02,z+.012),(iw*.34,ih*.06,.01),.003); p.slab('walnut',[(-iw*.18,0),(iw*.18,0),(iw*.12,ih*.1),(-iw*.12,ih*.12)],.01,(0,ih*.16,z+.004))
        elif kind==2:                                     # a pint
            p.box('oxblood',(0,0,z),(iw,ih,.004),.001); p.box('beer',(0,-ih*.05,z+.004),(iw*.36,ih*.55,.008),.003,taper=(1.2,1)); p.box('cream',(0,ih*.26,z+.006),(iw*.48,ih*.12,.01),.004)
        elif kind==3:                                     # a boxer's team photo
            p.box('pine',(0,0,z),(iw,ih,.004),.001)
            for i in range(4): xx=(i-1.5)*iw*.22; p.box(('char','oxblood','teal','navy')[i],(xx,-ih*.22,z+.004),(iw*.17,ih*.4,.006),.002); p.ball('skin',(xx,ih*.1,z+.003),(iw*.07,ih*.1,.008),6,4)
        else:                                             # a pinned banknote
            p.box('green',(0,0,z),(iw,ih,.004),.001); p.box('mint',(0,0,z+.004),(iw*.8,ih*.7,.003),.001); p.ball('green',(0,0,z+.003),(ih*.24,ih*.27,.006),8,4)
for n_,L_ in (('A',[(-.45,.18,.34,.42,1,2),(-.06,.24,.36,.28,0,-1),(.36,.16,.30,.40,2,1),(-.10,-.13,.40,.30,3,-2),(.30,-.22,.26,.20,4,3),(-.47,-.20,.24,.20,4,-1)]),
 ('B',[(-.38,.10,.42,.34,0,1),(.06,.20,.30,.38,1,-2),(.44,.08,.28,.36,2,2),(-.30,-.24,.30,.24,4,-3),(.10,-.20,.36,.28,3,1)]),
 ('C',[(-.17,.20,.30,.36,2,-2),(.20,.17,.32,.42,1,1),(-.14,-.17,.38,.28,3,2),(.24,-.20,.24,.20,4,-3)])):
    p=Prop('Int_PFrames'+n_); [frame(p,x,y,w,h,k,a) for x,y,w,h,k,a in L_]; p.done(F)
p=Prop('Int_PTrophies')                                  # shelf with cups, a ship in a bottle and a boot
p.box('walnut',(0,-.02,.12),(1.2,.04,.26)); 
for x in (-.5,.5): p.slab('iron',[(0,0),(.2,0),(0,-.2)],.03,(x,-.04,.0),(0,-90,0))
for x,s,c in ((-.48,1,'gold'),(-.30,.75,'tin')):
    p.lathe(['walnut','walnut',c,c,c,c],(x,0,.12),[(.05*s,0),(.05*s,.04*s,.6),(.022*s,.05*s),(.016*s,.10*s),(.055*s,.16*s,.3),(.07*s,.25*s,.6),(.06*s,.252*s)],10,slot=G)
    for q in (-1,1): p.ring(c,(x+q*.075*s,.19*s,.12),.032*s,.008*s,8,5,(90,0,0),slot=G)
p.lathe(['sky','sky','sky','sky','pine'],(-.13,.085,.12),[(.05,0,.1),(.07,.03),(.07,.22),(.022,.28),(.022,.34),(.018,.37)],10,(0,0,-90),slot=G); p.box('walnut',(.03,.012,.12),(.24,.025,.09)); p.slab('oxblood',[(-.07,0),(.07,0),(.05,-.03),(-.05,-.03)],.02,(.0,.085,.185)); p.slab('cream',[(-.04,0),(.04,0),(0,.05)],.008,(0,.09,.19))
p.box('leather',(.36,.03,.13),(.12,.05,.23),.015); p.box('leather',(.36,.13,.06),(.10,.19,.10),.02); p.box('char',(.36,.008,.13),(.125,.018,.24),.004); p.ball('leaf',(.36,.27,.06),(.075,.07,.075),7,5,.25)
p.cyl('oxblood',(.52,0,.13),.04,.13,8); p.done(F)
p=Prop('Int_PCueRack')
p.box('walnut',(0,.30,0),(.72,.10,.05)); p.box('walnut',(0,-.62,.03),(.72,.07,.13)); 
for i in range(6):
    if i==4: continue
    x=-.29+.116*i; p.tube(['oxblood','char','teal'][i%3],[(x,-.58,.05),(x,-.12,.045)],.017,7,wear=.5); p.tube('pine',[(x,-.12,.045),(x,.70,.035)],.013,7,r2=.007); p.rod('white',(x,.70,.035),(x,.72,.035),.007,6)
for i in range(3): p.box('blue',(-.2+.09*i,-.565,.075),(.035,.03,.035),.004)
p.slab('char',[(-.12,-.1),(.12,-.1),(0,.11)],.02,(.1,.50,.02)); p.done(F)
p=Prop('Int_PCoats')                                     # hooks with a pea coat, a scarf, a cap and a brolly
p.box('walnut',(0,.0,0),(1.05,.12,.035))
for i in range(5): x=-.42+.21*i; p.rod('brass',(x,-.01,.015),(x,.0,.075),.009); p.ball('brass',(x,.004,.082),.016,6,4)
def coat(x,c,c2,ln):
    p.box(c,(x,-.12-ln/2,.06),(.33,ln,.11),.03,taper=(.62,.7)); p.box(c2,(x,-.09,.075),(.19,.07,.10),.02)
    for s in (-1,1): p.tube(c,[(x+s*.10,-.13,.07),(x+s*.17,-.35,.08),(x+s*.175,-.60,.09)],.05,7,wear=.4); p.box(c2,(x+s*.045,-.22,.115),(.055,.20,.015),.004,(0,0,s*14))
    for i in range(3): p.cyl('brass',(x+.015,-.34-.11*i,.12),.012,.008,7,rot=(90,0,0))
coat(-.21,'navy','char',.72); coat(.21,'olive','leather',.62)
p.box('red',(0,-.22,.09),(.07,.46,.03),.01); p.box('cream',(0,-.40,.09),(.074,.05,.034),.006); p.lathe('oxblood',(.42,-.05,.09),[(.10,0,.5),(.105,.02,.5),(.09,.08),(.04,.11)],10,(58,0,0)); p.rod('char',(-.43,-.03,.08),(-.43,-.62,.08),.008); p.lathe('teal',(-.43,-.66,.08),[(.008,0),(.045,.30,.3),(.02,.52)],8); p.done(F)
p=Prop('Int_PTV')                                        # set in the corner, the late match on
p.box('walnut',(0,0,0),(.74,.56,.44),.035); p.box('char',(-.06,.0,.215),(.56,.46,.03),.02); p.box('mint',(-.06,0,.232),(.47,.37,.012),.004,slot=L)
p.box('cream',(-.06,-.15,.24),(.47,.02,.004),.001,slot=L); p.box('oxblood',(-.13,-.05,.241),(.045,.13,.004),.001,slot=L); p.box('navy',(.03,-.05,.241),(.045,.13,.004),.001,slot=L)
for i in range(2): p.cyl('brass',(.29,.13-.13*i,.215),.035,.03,10,rot=(90,0,0))
for i in range(5): p.box('char',(.29,-.10-.026*i,.222),(.09,.01,.01),.002)
for s in (-1,1): p.rod('tin',(0,.27,-.05),(s*.24,.62,-.08),.006,5)
p.box('iron',(0,-.31,-.02),(.62,.035,.36)); p.box('iron',(0,-.33,-.24),(.12,.30,.04)); p.done(F)
def tubes(p,c,q,r=.014,closed=False): p.tube(c,q,r,6,L,0,closed=closed)
p=Prop('Int_PNeonMug')
[p.rod('iron',(q*0.31,-0.33,-.02),(q*0.31,0.33,-.02),.012,5) for q in (-1,1)]; [p.rod('iron',(-0.31,q*0.33,-.02),(0.31,q*0.33,-.02),.012,5) for q in (-1,-.1,1)]; tubes(p,'beer',[(-.17,-.24,.02),(.12,-.24,.02),(.13,.12,.02),(-.18,.12,.02)],.014,True); tubes(p,'beer',[(.13,.06,.02),(.24,.05,.02),(.25,-.12,.02),(.13,-.15,.02)])
tubes(p,'white',[(-.21,.12,.03),(-.22,.2,.03),(-.12,.25,.03),(-.03,.2,.03),(.05,.27,.03),(.15,.22,.03),(.17,.13,.03)]); 
for i in range(3): tubes(p,'beer',[(-.1+.075*i,-.17,.02),(-.1+.075*i,.05,.02)],.008)
p.done(F)
p=Prop('Int_PNeonAnchor')
[p.rod('iron',(q*0.26,-0.33,-.02),(q*0.26,0.33,-.02),.012,5) for q in (-1,1)]; [p.rod('iron',(-0.26,q*0.33,-.02),(0.26,q*0.33,-.02),.012,5) for q in (-1,-.1,1)]; tubes(p,'pink',[(0,-.24,.02),(0,.14,.02)]); tubes(p,'pink',[(.055*cos(a*pi/5),.20+.055*sin(a*pi/5),.02) for a in range(10)],.012,True); tubes(p,'pink',[(-.12,.07,.02),(.12,.07,.02)]); tubes(p,'mint',[(-.2,-.05,.02),(-.17,-.17,.02),(0,-.25,.02),(.17,-.17,.02),(.2,-.05,.02)]); p.done(F)
p=Prop('Int_PChalkMenu')
p.box('oak',(0,0,0),(.9,1.1,.05),.012); p.box('black',(0,0,.022),(.8,1.0,.02)); r=p.r
p.box('ochre',(0,.38,.036),(.46,.05,.004),.001); p.box('ochre',(0,.32,.036),(.6,.01,.004),.001)
for i in range(7): y=.22-.095*i; p.box(['cream','cream','pink','mint'][i%4],(-.12-.02*(i%3),y,.036),(.36+.05*(i%3-1),.026,.004),.001,(0,0,r.uniform(-1.5,1.5))); p.box('cream',(.28,y,.036),(.08,.026,.004),.001)
p.done(F)
p=Prop('Int_PPennants')                                  # 3 m string of flags, hung corner to corner
q=[(-1.5+.3*i,-.18*(1-((i-5)/5)**2),0) for i in range(11)]; p.tube('pine',q,.006,4)
for i in range(10):
    x=(q[i][0]+q[i+1][0])/2; y=(q[i][1]+q[i+1][1])/2; p.slab(('oxblood','cream','teal','ochre','navy')[i%5],[(-.10,0),(.10,0),(0,-.24)],.008,(x,y,0),(0,0,p.r.uniform(-5,5)),wear=.5)
p.done(F)

# ── floor ──
def keg(p,x,z,y=0,rot=(0,0,0)):
    with p.at((x,y,z),rot):
        p.lathe(['tin','steel','steel','steel','steel','steel','tin'],(0,0,0),[(.17,0,.5),(.175,.05,.8),(.20,.10,.2),(.205,.17,.7),(.19,.29,.1),(.205,.41,.7),(.20,.48,.2),(.175,.53,.8),(.165,.58,.8)],12); p.cyl('oxblood',(0,.55,0),.10,.035,10); p.cyl('brass',(0,.58,0),.03,.04,8)
p=Prop('Int_PKegs'); keg(p,-.24,0); keg(p,.22,.05); keg(p,0,.02,.61); p.rod('rubber',(0,1.2,.02),(.1,1.24,.12),.012); p.tube('rubber',[(.1,1.24,.12),(.22,1.1,.22),(.3,.7,.27),(.36,.1,.24),(.5,.02,.2)],.012,6); p.done(F)
def crate(p,x,y,z,c,rot=0,full=True):
    with p.at((x,y,z),(0,rot,0)):
        for s in (-1,1):
            for h in (.05,.15,.25): p.box(c,(0,h,s*.155),(.46,.075,.018),.004); p.box(c,(s*.22,h,0),(.018,.075,.30),.004)
        p.box(c,(0,.012,0),(.44,.02,.31),.004); p.box('cream',(0,.15,.167),(.2,.06,.006),.002)
        if full:
            for i in range(4):
                for j in range(3): bottle(p,-.155+.105*i,-.095+.095*j,(1,0,1,4)[(i+j)%4],.92,.02)
p=Prop('Int_PCrates'); crate(p,0,0,0,'pine',6); crate(p,.02,.30,0,'oxblood',-9); crate(p,.52,0,.05,'teal',-14); p.done(F,9000)
p=Prop('Int_PBarrelTable')                               # standing table: a wine barrel with a top, two pints on it
p.lathe(['wood','iron','wood','wood','iron','wood','wood','iron','wood'],(0,0,0),[(.25,0,.3),(.265,.08,.3),(.275,.13,.4),(.305,.3,.1),(.315,.40,.1),(.316,.46,.4),(.31,.60,.1),(.28,.77,.1),(.27,.82,.4),(.26,.9,.4)],16)
p.cyl('walnut',(0,.90,0),.40,.05,18); p.done(F)
p=Prop('Int_PBooth')                                     # 1.5 m padded bench along a wall, back at z 0
p.box('walnut',(0,.18,.27),(1.5,.36,.48),.015); p.box('walnut',(0,.56,.05),(1.5,1.12,.09),.015); p.box('brass',(0,.05,.515),(1.5,.03,.012),.003); p.box('walnut',(0,1.14,.06),(1.56,.05,.15),.012)
for i in range(5):
    x=-.58+.29*i; p.box('oxblood',(x,.42,.285),(.283,.13,.45),.035); p.box('oxblood',(x,.76,.125),(.283,.58,.09),.035); p.ball('brass',(x,.90,.172),.014,6,3); p.ball('brass',(x,.68,.172),.014,6,3)
p.box('tin',(.34,.475,.36),(.16,.05,.07),.004,(0,24,0)); p.done(F)
p=Prop('Int_PPinball')                                   # KRAKEN pinball: playfield lit, backglass lit
for x in (-.27,.27):
    for z,h in ((-.55,.74),(.55,.62)): p.box('tin',(x,h/2,z),(.05,h,.05),.006)
p.box('navy',(0,.80,0),(.66,.30,1.32),.02,(6,0,0)); p.box('mint',(0,.958,.02),(.54,.012,1.08),.002,(6,0,0),slot=L); p.box('brass',(0,.945,.66),(.68,.06,.05),.01); 
for s in (-1,1): p.box('brass',(s*.31,.965,0),(.045,.03,1.32),.006,(6,0,0))
for i,(x,z) in enumerate(((-.12,-.25),(.12,-.28),(0,-.08),(-.15,.12),(.16,.10))): y=.97-.105*z; p.cyl(('red','gold','coral','gold','red')[i],(x,y,z),.045,.035,10,slot=L); p.cyl('white',(x,y+.03,z),.03,.012,10)
for s in (-1,1): p.box('cream',(s*.09,.945,.42),(.14,.02,.03),.004,(6,s*24,0)); p.cyl('oxblood',(s*.335,.80,.52),.02,.02,8,rot=(0,0,-90*s))
p.box('navy',(0,1.42,-.60),(.70,.82,.24),.02); p.box('oxblood',(0,1.42,-.475),(.60,.68,.02),.005,slot=L); p.ball('coral',(0,1.52,-.47),(.14,.16,.05),9,6,slot=L)
for i in range(6): a=pi+pi*(i+.5)/6; p.tube('coral',[(.08*cos(a),1.46+.05*sin(a),-.45),(.18*cos(a),1.36+.09*sin(a),-.45),(.25*cos(a+.3),1.27+.06*sin(a),-.45)],.026,5,L,0,r2=.008)
for s in (-1,1): p.ball('white',(s*.055,1.5,-.42),.026,7,4,slot=L); p.ball('black',(s*.055,1.5,-.40),.013,6,3)
p.box('gold',(0,1.71,-.462),(.44,.06,.012),.003,slot=L); p.done(F)
p=Prop('Int_PJukebox')                                   # arched jukebox, back at x 0 side: faces +z
arc=[(-.44,0),(.44,0),(.44,1.05)]+[(.44*cos(a*pi/8),1.05+.44*sin(a*pi/8)) for a in range(1,8)]+[(-.44,1.05)]
p.slab('walnut',arc,.50,(0,.04,0),wear=1,b=.03); p.box('char',(0,.03,0),(.92,.06,.54)); 
for c,k,rr in (('coral',.92,.024),('beer',.80,.018)): p.tube(c,[(-.44*k,.12,.27),(-.44*k,1.07,.27)]+[(-.44*k*cos(a*pi/8),1.07+.44*k*sin(a*pi/8),.27) for a in range(1,8)]+[(.44*k,1.07,.27),(.44*k,.12,.27)],rr,6,L,0)
p.slab('beer',[(x*.66,y) for x,y in [(-.44,.78),(.44,.78),(.44,1.05)]+[(.44*cos(a*pi/6),1.05+.36*sin(a*pi/6)) for a in range(1,6)]+[(-.44,1.05)]],.02,(0,.04,.26),slot=L,wear=0)
for i in range(6): p.cyl('black',(-.2+.08*i,1.10,.275),.055,.01,10,rot=(90,0,0)); p.cyl('oxblood',(-.2+.08*i,1.10,.282),.02,.008,8,rot=(90,0,0))
p.box('brass',(0,.76,.28),(.62,.09,.05),.012)
for i in range(8): p.box('cream',(-.25+.071*i,.765,.308),(.05,.05,.012),.003,slot=L)
p.box('char',(0,.40,.26),(.60,.56,.02))
for i in range(7): p.box('brass',(-.24+.08*i,.40,.275),(.018,.54,.02),.004)
p.slab('gold',[(-.12,-.10),(.12,-.10),(.17,.06),(0,.16),(-.17,.06)],.03,(0,.42,.29)); p.done(F)
p=Prop('Int_PPoolTable')                                 # carved legs, leather pockets, long side along z
p.box('walnut',(0,.70,0),(1.36,.22,2.52),.03); p.box('walnut',(0,.56,0),(1.16,.10,2.3),.02); p.box('green',(0,.822,0),(1.16,.03,2.3),.004,wear=.1)
for s in (-1,1):
    p.box('oak',(s*.62,.865,0),(.13,.07,2.52),.018); p.box('oak',(0,.865,s*1.20),(1.36,.07,.13),.018); p.box('green',(s*.545,.858,0),(.04,.045,2.2),.01,wear=.1); p.box('green',(0,.858,s*1.125),(1.04,.045,.04),.01,wear=.1)
    for k in range(-3,4):
        if k: p.box('cream',(s*.63,.902,k*.31),(.02,.004,.02),.001,(0,45,0))
    for z in (-.95,.95): p.lathe(['walnut']*7,(s*.48,0,z),[(.07,0,.8),(.085,.05,.8),(.05,.10,.3),(.085,.24,.5),(.10,.36,.6),(.06,.46,.3),(.11,.52,.7),(.11,.58)],8)
    for z in (-1.17,0,1.17): p.lathe('leather',(s*.595,.74,z),[(.05,0,.4),(.075,.05,.5),(.075,.15,.8),(.06,.166,.8)],9); p.cyl('black',(s*.585,.895,z),.055,.014,10)
for i,(x,z) in enumerate(((0,.72),(-.2,.1),(.13,-.12),(.1,.42),(-.3,-.5),(.05,-.62),(-.1,-.9),(.33,-.75),(-.36,.62))):
    p.ball(('white','ochre','oxblood','navy','purple','coral','green','black','gold')[i],(x,.866,z),.031,9,6,slot=G)
p.tube('pine',[(.40,.853,.05),(.30,.853,-.85)],.013,7,r2=.007); p.tube('oxblood',[(.45,.853,.50),(.40,.853,.05)],.016,7); p.done(F,9000)
p=Prop('Int_PFan')                                       # ceiling fan, hangs from y 0
p.cyl('brass',(0,-.05,0),.07,.05,10); p.rod('brass',(0,-.05,0),(0,-.24,0),.016); p.lathe(['brass','walnut','brass'],(0,-.40,0),[(.06,0),(.12,.03,.6),(.12,.13,.6),(.05,.17)],12)
for i in range(4):
    with p.at((0,-.33,0),(0,90*i+20,0)): p.box('brass',(0,0,.16),(.04,.012,.14),.003); p.box('walnut',(0,-.003,.44),(.15,.014,.46),.005,(0,0,9),taper=(1,1))
p.ball('cream',(0,-.44,0),(.075,.06,.075),10,5,slot=L); p.done(F)
p=Prop('Int_PMopBucket'); p.lathe(['ochre','ochre','ochre'],(0,.05,0),[(.13,0,.4),(.15,.03),(.18,.27,.8),(.16,.275)],10); p.box('ochre',(0,.33,-.07),(.24,.10,.14)); p.rod('pine',(.03,.12,.02),(.2,1.25,-.2),.014); 
for i in range(9): a=i*.7; p.tube('bone',[(.03,.24,.02),(.03+.05*cos(a),.16,.02+.05*sin(a)),(.03+.07*cos(a),.09,.02+.07*sin(a))],.018,5)
for i in range(4): p.cyl('char',(.11*cos(i*pi/2+.8),0,.11*sin(i*pi/2+.8)),.025,.05,8)
p.done(F)
p=Prop('Int_PPlant'); p.lathe('copper',(0,0,0),[(.13,0,.6),(.18,.28,.3),(.20,.30,.8),(.17,.31)],10); r=p.r
for i in range(13):
    a=i*2.4; l=r.uniform(.35,.75); h=r.uniform(.45,.85); q=[(0,.28,0),(l*.35*cos(a),.28+h*.7,l*.35*sin(a)),(l*.75*cos(a),.28+h,l*.75*sin(a)),(l*cos(a),.28+h*.72,l*sin(a))]
    for k in range(3): m=[(x+y)/2 for x,y in zip(q[k],q[k+1])]; d=Vector(q[k+1])-Vector(q[k]); p.box(('leaf','green','moss')[i%3],m,(.075-.015*k,.008,d.length*1.05),.002,(-math.degrees(math.asin(d.y/d.length)),math.degrees(math.atan2(d.x,d.z)),0),wear=.2)
p.done(F)
p=Prop('Int_PRug')                                       # round rug, compass rose, threadbare
R_=[0,.34,.42,1.02,1.10,1.42,1.60]; cs=['cream','oxblood','navy','gold','oxblood','navy']
for k in range(6):
    n=28; V=[]; 
    for r_ in R_[k:k+2]: V+=[(r_*cos(2*pi*i/n),.006,r_*sin(2*pi*i/n)) for i in range(n)]
    p.mesh(cs[k],V,[[i,(i+1)%n,n+(i+1)%n,n+i] for i in range(n)],[.55 if k==5 else .3]*(2*n))
for i in range(8): a=i*pi/4; q=.98 if i%2==0 else .62; w=.12 if i%2==0 else .08; p.mesh(['gold','cream'],[(0,.011,0),(w*cos(a+pi/2)+.22*cos(a),.010,w*sin(a+pi/2)+.22*sin(a)),(q*cos(a),.010,q*sin(a)),(w*cos(a-pi/2)+.22*cos(a),.010,w*sin(a-pi/2)+.22*sin(a))],[[0,1,2],[0,2,3]],[.3]*4)
p.done(F)
p=Prop('Int_PDrum')                                      # oil drum outside the door, for things left lying about
p.lathe(['navy','navy','rust','navy','navy','cream','navy','navy'],(0,0,0),[(.36,0,.8),(.37,.03,.9),(.355,.06,.2),(.355,.27,.2),(.375,.30,.9),(.355,.33,.2),(.355,.58,.2),(.375,.61,.9),(.355,.64,.2)],14)
p.cyl('navy',(0,.64,0),.365,.22,14); p.cyl('iron',(.2,.855,.05),.045,.02,8); p.done(F)
finish('Dive.blend')
