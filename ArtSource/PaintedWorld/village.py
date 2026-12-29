"""The Village's hunter and everything Core Mode loot needs: the statue in three poses, its plinth, the items you find there
and the things you find them in (NightManager.Hunter.cs, NightManager.Loot.cs). Metres, front = +z.
Statues and the plinth stand on y=0. Items in the hand have the grip at the origin. Hats have the top of a head at the origin,
the statue's spare head has the middle of the head there. sh ArtSource/PaintedWorld/run.sh village.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from people import *
G='PaintedGloss'; L='PaintedGlow'; F='Interior'
STONE=rgb('b9b7ab'); DARK=rgb('6f7169'); MOSS=rgb('5f6b45')

# ───────── the founder. On his plinth he drinks to the town. Off it he walks, and then he reaches.
POSES.update(
 toast={**arm(1,62,26,70,60),'RightUpperArm':[('Y',58),('Z',22)],'RightLowerArm':[('Y',18)],'Chest':[('X',-5)],'Head':[('X',-8),('Z',-14)],**leg(1,3,4,6),**leg(-1,14,12,8)},
 stalk={**arm(-1,74,-22,22,8),'LeftUpperArm':[('Y',44),('Z',-62)],'LeftLowerArm':[('Z',-12),('X',-16)],'Spine':[('X',8)],'Chest':[('X',6),('Z',-9)],'Head':[('X',6),('Z',7),('Y',9)],**leg(1,30,16,2),**leg(-1,-18,20,2)},
 reach={'LeftUpperArm':[('Y',4),('Z',-74)],'LeftLowerArm':[('Z',-8),('X',-12)],'RightUpperArm':[('Y',-14),('Z',66)],'RightLowerArm':[('Z',10),('X',-20)],'Spine':[('X',13)],'Chest':[('X',8)],'Head':[('X',-14),('Y',-17)],**leg(1,34,26,4),**leg(-1,-22,18,4)},
)
def hat(p,top,tilt=(0,0,0),s=1,moss=True):
    with p.at(top,tilt,s):
        p.lathe([DARK,STONE],(0,-.055,0),[(.17,0),(.195,.012),(.19,.03)],14,wear=.5)
        p.lathe([STONE,DARK,STONE,STONE],(0,-.03,0),[(.118,0),(.117,.035),(.119,.07),(.128,.24),(.12,.262)],14,wear=.5)
        if moss: p.ball(MOSS,(.05,.235,.02),(.07,.018,.06),7,4,.1)
def statue(name,pose,budget=7000):
    made=load('Bomber',pose,1,1,3); pos=[];tri=[]
    for q in made:
        bpy.context.view_layer.objects.active=q; d=q.modifiers.new('d','DECIMATE'); d.ratio=min(1,budget/max(1,2*sum(len(m.data.polygons) for m in made)))
        bpy.context.view_layer.update(); lo=bpy.data.meshes.new_from_object(q.evaluated_get(bpy.context.evaluated_depsgraph_get())); lo.calc_loop_triangles()
        base=len(pos); pos+=[v.co.copy()*1.13 for v in lo.vertices]; tri+=[[base+i for i in t.vertices] for t in lo.loop_triangles]
    skin=[v.co*1.13 for v in made[0].data.vertices]; hi=max(v.z for v in skin if abs(v.x)<.6)
    if pose=='toast': skin=[v for v in skin if abs(v.x)<.17]; hi=max(v.z for v in skin)      # the raised hand is higher than the head
    if pose=='reach': skin=[v for v in skin if v.z<hi+1]
    cap=[v for v in skin if v.z>hi-.07]; c=sum(cap,Vector())/len(cap)
    for q in made: bpy.data.objects.remove(q,do_unlink=True)
    p=Prop(name); p.tone=.05; p.slots.append('Painted'); vs=[p.bm.verts.new(v) for v in pos]
    for t in tri:
        try: f=p.bm.faces.new([vs[i] for i in t])
        except ValueError: continue
        f.smooth=False; f.normal_update(); n=f.normal; z=f.calc_center_median()
        k=mixc(DARK,STONE,max(0,min(1,.62+.45*n.z+.12*-n.y)))                                 # rain keeps the tops clean, the undersides are black
        if n.z>.55 and p.r.random()<.16 or z.z<.35 and p.r.random()<.35: k=mixc(k,MOSS,.75)
        if p.r.random()<.05: k=mixc(k,DARK,.6)
        for l in f.loops: l[p.lay]=(*k,.0)
    # frock coat below the waist, open at the front
    n=15; rows=[]; V=[]; Fs=[]
    for j,(r,y) in enumerate(((.205,1.13),(.235,.98),(.275,.80),(.33,.60))):
        for i in range(n):
            a=math.radians(-90+24+(360-48)*i/(n-1)); k=1+.05*((i%2)*2-1)*j/3; V.append((r*k*cos(a)*1.05,y+.02*(i%3),-r*k*sin(a)*.95+(.03 if pose!='toast' else 0)))
    for j in range(3):
        for i in range(n-1): q=[j*n+i,j*n+i+1,(j+1)*n+i+1,(j+1)*n+i]; Fs+=[q,q[::-1]] if False else [q]
    p.mesh([STONE,mixc(STONE,DARK,.4),mixc(STONE,DARK,.2)],V,Fs,[.3]*len(V)); p.mesh(DARK,[(x*.96,y,z*.96) for x,y,z in V],[f[::-1] for f in Fs],[0]*len(V))
    if pose=='toast':
        h=max((v for v in pos),key=lambda v:v.z if abs(v.x)>.35 else 0); hx,hy,hz=-h.x,h.z,-h.y
        p.cyl(STONE,(hx,hy-.10,hz+.03),.062,.17,10,b=.01); p.ring(DARK,(hx-.075,hy-.01,hz+.03),.045,.012,9,5,(90,0,0)); p.ball(STONE,(hx,hy+.075,hz+.03),(.066,.035,.066),9,5,.08)
    top=(-c.x,hi-.03,-c.y); hat(p,top,{'toast':(-4,0,3),'stalk':(6,0,-6),'reach':(4,0,12)}[pose],1.12)
    p.done(F)
if __name__=='__main__':
    start(); only=set(sys.argv[sys.argv.index('--')+1:]) if '--' in sys.argv else set()
    if not only or 'statue' in only:
        for i,q in enumerate(('toast','stalk','reach')): statue('Int_VStatue%d'%i,q)
    # ───────── the plinth: three steps, a block with a brass plate, two clean footprints on top. Top at 1.05
    p=Prop('Int_VPlinth')
    p.box(STONE,(0,.09,0),(1.9,.18,1.9),.02); p.box(STONE,(0,.25,0),(1.5,.14,1.5),.02); p.box(STONE,(0,.62,0),(1.12,.62,1.12),.025); p.box(STONE,(0,.98,0),(1.3,.14,1.3),.03)
    p.box(DARK,(0,1.052,0),(1.1,.006,1.1),.001)
    for s in (-1,1): p.slab(STONE,[(-.055,-.14),(.055,-.14),(.06,.02),(.05,.15),(-.05,.15),(-.06,.02)],.006,(.14*s,1.058,.02),(-90,0,0),wear=0)
    p.box('brass',(0,.66,.565),(.72,.34,.02),.006,slot=G)
    for i,w in enumerate((.5,.56,.4)): p.box('black',(0,.74-.08*i,.577),(w,.028,.004),.001,wear=0)
    p.ball(MOSS,(-.6,.19,.6),(.28,.03,.22),9,4,.1); p.ball(MOSS,(.5,.33,-.5),(.24,.03,.2),9,4,.1); p.ball(MOSS,(.45,1.05,.42),(.16,.02,.14),8,4,.1)
    p.tube('green',[(.95,.0,.3),(.78,.2,.5),(.6,.45,.565),(.5,.7,.565),(.56,.92,.6)],.014,5)
    for q in ((.78,.2,.52),(.6,.45,.59),(.5,.7,.59),(.56,.88,.6)): p.ball('leaf',q,(.07,.05,.03),6,4,.15)
    p.done(F)
    # ───────── press camera with a dish flash. Grip on the right, lens forward
    p=Prop('Int_VCamera')
    p.box('black',(-.03,.06,.02),(.20,.15,.11),.012,slot=G); p.box('tin',(-.03,.142,.02),(.20,.02,.11),.006,slot=G); p.box('leather',(-.03,.05,.078),(.19,.10,.01),.004)
    p.lathe(['steel','black','steel','black'],(-.03,.06,.075),[(.055,0),(.057,.03),(.048,.035),(.05,.075),(.036,.08)],14,(90,0,0),slot=G)
    p.ball('blue',(-.03,.06,.148),(.034,.034,.012),10,5,slot=G,wear=0); p.box('steel',(-.03,.165,.02),(.05,.03,.05),.006,slot=G)
    p.rod('steel',(.095,-.09,.02),(.095,.17,.02),.017,9,G); p.lathe(['steel','white','white'],(.095,.215,.035),[(.02,0),(.05,.02),(.088,.055),(.092,.062)],16,(90,0,0),slot=G,wear=.2)
    p.ball('white',(.095,.215,.075),(.024,.024,.03),9,6,slot=L,wear=0); p.rod('red',(.095,.176,.02),(.095,.186,.02),.010,8,G)
    p.done(F)
    # ───────── dog leash: a coil in the fist, a clip hanging down. And the collar that ends up on a friend
    p=Prop('Int_VLeash')
    for i in range(4): p.ring('red',(0,-.055,.012*i-.018),.062+.006*(i%2),.007,16,5,(90,0,6*i-9))
    p.box('leather',(0,.0,0),(.03,.035,.075),.008); p.tube('red',[(.0,-.115,.02),(.02,-.17,.03),(.01,-.22,.03)],.007,5); p.ring('brass',(.01,-.245,.03),.02,.006,10,5,(90,0,0),slot=G)
    p.done(F)
    p=Prop('Int_VCollar')
    p.ring('red',(0,0,0),.082,.014,18,6); p.ring('brass',(0,-.01,.10),.018,.005,10,5,(90,0,0),slot=G); p.cyl('gold',(0,-.055,.105),.022,.006,10,rot=(90,0,0),slot=G)
    for i in range(7): a=2*pi*(i+.5)/7; p.ball('steel',(.095*cos(a),0,.095*sin(a)),.010,6,4,slot=G)
    p.done(F)
    # ───────── the founder's spare head: hollow, two holes to look through, hat included
    p=Prop('Int_VHead')
    p.lathe([DARK,STONE,STONE,STONE,STONE],(0,-.24,0),[(.125,0),(.13,.05),(.165,.12),(.178,.24),(.155,.36),(.10,.42)],14,wear=.4,sq=1.08)
    p.ball(STONE,(0,-.05,.20),(.032,.055,.045),7,5); p.box(DARK,(0,-.125,.182),(.10,.016,.02),.004,(8,0,0)); p.ball(STONE,(0,-.175,.165),(.06,.04,.04),8,5)
    for s in (-1,1):
        p.ball('black',(.066*s,.012,.170),(.034,.026,.022),9,5,wear=0); p.box(STONE,(.066*s,.052,.178),(.085,.022,.05),.006,(0,0,-10*s)); p.ball(STONE,(.18*s,-.02,.0),(.025,.05,.035),7,5)
        p.tube(DARK,[(.01*s,-.098,.205),(.05*s,-.10,.198),(.09*s,-.085,.175)],.013,5,r2=.005)
    hat(p,(0,.175,0),(0,0,4),1.18); p.done(F)
    # ───────── hats of the Village
    p=Prop('Int_VBeret')
    p.lathe(['oxblood','oxblood','red','red'],(.012,-.052,-.005),[(.108,0),(.114,.018),(.158,.040),(.138,.072),(.03,.088)],14,(-6,0,-9),wear=.25); p.rod('oxblood',(.0,.03,-.01),(-.006,.056,-.012),.007,5)
    p.done(F)
    p=Prop('Int_VPigeon')                                   # it lives there now
    p.ring('pine',(0,-.018,0),.088,.020,14,5,wear=.6); p.ring('wood',(0,-.004,0),.080,.014,12,5,(0,20,4),wear=.6)
    for i in range(9): a=i*2.4; p.rod('oak',(.07*cos(a),-.02,.07*sin(a)),(.125*cos(a+.5),.0+.012*(i%3),.125*sin(a+.5)),.004,4)
    p.ball('7f8794',(0,.045,-.01),(.062,.058,.095),10,7,.03); p.ball('5f6a7c',(0,.10,.062),(.036,.050,.036),9,6); p.ball('6a5a86',(0,.082,.066),(.040,.022,.038),9,4,slot=G)
    p.ball('5f6a7c',(0,.145,.075),(.031,.030,.034),9,6); p.box('black',(0,.142,.114),(.012,.010,.026),.003,(10,0,0),taper=(.5,1)); p.ball('white',(0,.150,.104),(.010,.007,.008),6,4)
    for s in (-1,1): p.ball('ochre',(.029*s,.150,.082),(.007,.010,.010),7,5,slot=G,wear=0); p.ball('black',(.034*s,.150,.083),(.004,.005,.005),6,4,slot=G,wear=0); p.ball('9aa2ae',(.056*s,.052,-.03),(.016,.042,.085),8,5,.03); p.box('423e4a',(.058*s,.045,-.075),(.02,.012,.05),.003)
    p.box('4c5260',(0,.045,-.125),(.05,.014,.08),.004,(-10,0,0)); p.done(F)
    # ───────── places worth going through
    p=Prop('Int_LCase')                                     # a suitcase that burst on the sidewalk. .8 wide, .55 deep
    p.box('leather',(0,.10,0),(.78,.20,.50),.02); p.box('walnut',(0,.206,0),(.70,.01,.42),.002); p.box('leather',(0,.34,-.33),(.78,.10,.50),.02,(-68,0,0))
    for s in (-1,1): p.box('brass',(.30*s,.14,.255),(.07,.05,.015),.004,slot=G); p.box('rust',(.25*s,.10,.253),(.03,.20,.01),.003)
    for i,(c,x,z,r) in enumerate((('teal',-.2,.02,12),('cream',.10,-.05,-20),('coral',.22,.10,35),('navy',-.05,.12,-8))): p.box(c,(x,.235+.018*i,z),(.30,.045,.20),.015,(4,r,3*i))
    p.box('white',(.36,.16,.27),(.10,.24,.03),.008,(12,0,-14)); p.tube('leather',[(-.09,.10,.255),(-.07,.10,.30),(.07,.10,.30),(.09,.10,.255)],.012,6); p.done(F)
    p=Prop('Int_LBox')                                      # LOST PROPERTY. .6 wide
    p.box('pine',(0,.20,0),(.60,.40,.44),.012); p.box('black',(0,.402,0),(.54,.006,.38),.001,wear=0); p.box('cream',(0,.24,.224),(.40,.15,.008),.003)
    for i,w in enumerate((.28,.33)): p.box('red',(0,.268-.05*i,.230),(w,.026,.003),.001,wear=0)
    for s in (-1,1): p.box('pine',(.36*s,.43,0),(.16,.012,.42),.003,(0,0,-38*s))
    p.box('blue',(-.12,.44,.04),(.22,.10,.16),.02,(10,25,8)); p.ball('coral',(.12,.45,-.04),(.10,.08,.09),9,6,.05); p.rod('black',(.05,.36,.1),(.21,.74,.12),.014,6); p.ring('oak',(.235,.76,.12),.045,.012,10,5,(90,0,0),arc=(-60,180)); p.done(F)
    p=Prop('Int_LBin')                                      # a wire bin somebody already kicked. .6 wide
    for y in (.06,.34,.62): p.ring('iron',(0,y,0),.235+.05*y,.013,16,5)
    for i in range(14): a=2*pi*i/14; p.rod('iron',(.238*cos(a),.04,.238*sin(a)),(.266*cos(a),.64,.266*sin(a)),.007,4)
    p.cyl('rubber',(0,.02,0),.22,.42,10,r2=.23); p.ball('char',(.0,.52,.0),(.25,.17,.24),10,6,.10); p.ball('rubber',(.42,.14,.10),(.22,.16,.20),9,6,.10); p.box('paper',(-.10,.66,.08),(.18,.05,.24),.01,(12,30,-16)); p.cyl('bottle',(.10,.62,-.06),.032,.20,8,r2=.014,rot=(-24,0,16),slot=G); p.done(F)
    p=Prop('Int_LSack')                                     # what somebody dropped: a tied-up bundle
    p.lathe(['ochre','ochre','oak','ochre'],(0,0,0),[(.12,0),(.19,.05),(.20,.14),(.10,.24),(.045,.27)],10,wear=.4); p.ring('red',(0,.265,0),.045,.012,10,5); p.lathe('ochre',(0,.27,0),[(.04,0),(.075,.05),(.05,.075)],8,wear=.6); p.done(F)
    # ───────── at home: a shelf with a place for each thing, and a hat stand
    p=Prop('Int_HShelf')                                    # 2.2 wide, back on z=0, boards at 0 and .52
    for y in (0,.52): p.box('oak',(0,y,.15),(2.2,.05,.30),.01); 
    for x in (-1.0,0,1.0): p.box('walnut',(x,.24,.03),(.07,.86,.05),.01); p.box('walnut',(x,-.09,.12),(.05,.14,.20),.01,(0,0,0),taper=(1,1.5))
    p.box('pine',(0,.24,.012),(2.1,.56,.02),.004); p.done(F)
    p=Prop('Int_HHats')                                     # 1.75 tall, four arms at 1.55
    p.lathe(['walnut','oak','walnut'],(0,0,0),[(.20,0),(.19,.04),(.05,.08),(.03,.14)],10,wear=.5); p.rod('oak',(0,.1,0),(0,1.72,0),.026,8); p.ball('brass',(0,1.75,0),.04,9,6,slot=G)
    for i in range(4): a=pi/4+i*pi/2; p.tube('oak',[(0,1.40,0),(.16*cos(a),1.44,.16*sin(a)),(.25*cos(a),1.56,.25*sin(a))],.016,6); p.ball('walnut',(.25*cos(a),1.575,.25*sin(a)),.026,7,5)
    p.done(F)
    finish('Village.blend')
