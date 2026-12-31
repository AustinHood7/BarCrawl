"""Homes and offices behind the upper windows, rendered for BarCrawl/InteriorWindow (which projects them back onto a real box room).
Every room is 4.4 x 2.95 x 4.4 m, seen from 4.4 m in front of the window plane. Two layers per room: what stands against the walls,
and what stands free in the middle (z = -2.1) with alpha, so it shifts against the back wall. Plus things on the sill.
run.sh flats.py [all | room numbers | sill | atlas] -> ArtSource/PaintedWorld/flats/*.png -> Resources/CityProps/Rooms/*.png"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
import paintkit, people, numpy as np
W,H,D=4.4,2.95,4.4; RX,RY=1024,688; HERE=pathlib.Path(__file__).resolve().parent; OUT=HERE/'flats'; OUT.mkdir(exist_ok=True)
CP=paintkit.ROOT; BR=('red','teal','gold','blue','coral','cream','green','purple','ochre','mint','pink')
mid=False; MID=[]; STAY=[]
def look(slot):
    m=bpy.data.materials.get('ren_'+slot)
    if m: return m
    m=bpy.data.materials.new('ren_'+slot); m.use_nodes=True; nt=m.node_tree; b=next(n for n in nt.nodes if n.type=='BSDF_PRINCIPLED'); v=nt.nodes.new('ShaderNodeVertexColor'); v.layer_name='Col'
    # broad angular patches, like the game's brushwork
    vo=nt.nodes.new('ShaderNodeTexVoronoi'); vo.inputs['Scale'].default_value=5; g=nt.nodes.new('ShaderNodeNewGeometry'); nt.links.new(g.outputs['Position'],vo.inputs['Vector'])
    sep=nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(vo.outputs['Color'],sep.inputs[0]); mr=nt.nodes.new('ShaderNodeMapRange'); mr.inputs['To Min'].default_value=.90; mr.inputs['To Max'].default_value=1.08; nt.links.new(sep.outputs[0],mr.inputs['Value'])
    mu=nt.nodes.new('ShaderNodeVectorMath'); mu.operation='SCALE'; nt.links.new(v.outputs['Color'],mu.inputs[0]); nt.links.new(mr.outputs[0],mu.inputs['Scale']); nt.links.new(mu.outputs[0],b.inputs['Base Color'])
    b.inputs['Roughness'].default_value=.25 if slot=='PaintedGloss' else .75
    if slot=='PaintedGlow': nt.links.new(v.outputs['Color'],b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value=2.2
    return m
def keep(o):
    (MID if mid else STAY).append(o); return o
def put(p,x=0,y=0,z=0,yaw=0,s=1):
    bm=p.bm; me=bpy.data.meshes.new(p.name); lay=bm.loops.layers.float_color['c']; cols=[c for f in bm.faces for l in f.loops for c in l[lay]]; norms=p.shading(); bm.to_mesh(me); bm.free()
    me.normals_split_custom_set(norms)
    for a in list(me.color_attributes): me.color_attributes.remove(a)
    a=me.color_attributes.new('Col','BYTE_COLOR','CORNER'); a.data.foreach_set('color_srgb',cols)
    for q in p.slots: me.materials.append(look(q if q.startswith('Painted') else 'Painted'))
    o=bpy.data.objects.new(p.name,me); bpy.context.collection.objects.link(o); o.location=(-x,-z,y); o.rotation_euler=(0,0,math.radians(-yaw)); o.scale=(s,s,s); return keep(o)
def model(path,x=0,y=0,z=0,yaw=0,s=1):
    bpy.ops.object.select_all(action='DESELECT'); bpy.ops.import_scene.fbx(filepath=str(CP/(path+'.fbx')),colors_type='SRGB')
    for o in list(bpy.context.selected_objects):
        if o.type!='MESH': continue
        for i,m in enumerate(o.data.materials): o.data.materials[i]=look((m.name if m else 'Painted').split('.')[0] if m and m.name.startswith('Painted') else 'Painted')
        if o.data.color_attributes: o.data.color_attributes[0].name='Col'
        o.matrix_world=Matrix.Translation((-x,-z,y))@Matrix.Rotation(math.radians(-yaw),4,'Z')@Matrix.Scale(s,4)@o.matrix_world; keep(o)
def person(body,pose,top,bottom,shoes,x,z,yaw=0,y=0,hair='Original'):
    for o in people.load(body,pose,top,bottom,shoes,hair): o.matrix_world=Matrix.Translation((-x,-z,y))@Matrix.Rotation(math.radians(-yaw),4,'Z'); keep(o)
def lamp(x,y,z,col=(1,.72,.42),power=60,r=.12):
    for e,sh in ((power*.8,True),(power*.2,False)):        # a little passes through the shade, so no hard blot on the ceiling
        l=bpy.data.lights.new('l','POINT'); l.energy=e; l.color=col; l.shadow_soft_size=r; l.use_shadow=sh; o=bpy.data.objects.new('l',l); o.location=(-x,-z,y); bpy.context.collection.objects.link(o)
def P(n): return Prop(n)
def shell(wall,floor='oak',low=None,ceil='cream',stripe=None,tiles=False):
    global mid; mid=False; p=P('shell'); p.tone=.035
    p.box(ceil,(0,H+.05,-D/2),(W+.2,.1,D+.2),.002); p.box(wall,(0,H/2,-D-.05),(W+.2,H,.1),.002)
    for s in (-1,1): p.box(wall,(s*(W/2+.05),H/2,-D/2),(.1,H,D),.002)
    p.tone=.12
    if tiles:
        for i in range(11):
            for k in range(11): p.box((floor,mixc(floor,'white',.55))[(i+k)%2],(-W/2+.4*i+.2,-.02,-.4*k-.2),(.396,.04,.396),.003)
    else:
        for i in range(22):
            z=0; x=-W/2+.2*i+.1; z=-p.r.uniform(0,1)
            p.box(floor,(x,-.02,z/2),(.196,.04,abs(z)),.003)
            while z>-D: L_=p.r.uniform(1,1.8); p.box(floor,(x,-.02,z-L_/2),(.196,.04,L_-.005),.003); z-=L_
    p.tone=.05; w='white' if ceil!='white' else 'cream'
    if stripe:
        for i in range(12): p.box(stripe,(-W/2+.18+.37*i,H/2,-D+.004),(.11,H,.012),.001)
        for s in (-1,1):
            for i in range(12): p.box(stripe,(s*(W/2-.004),H/2,-.18-.37*i),(.012,H,.11),.001)
    for h,y,d,c in ((.14,.07,.03,w),(.10,H-.05,.06,w)): 
        p.box(c,(0,y,-D+d/2),(W,h,d),.006); [p.box(c,(s*(W/2-d/2),y,-D/2),(d,h,D),.006) for s in (-1,1)]
    if low: 
        p.box(low,(0,.5,-D+.012),(W,.9,.024),.002); p.box(w,(0,.97,-D+.025),(W,.06,.05),.006)
        for s in (-1,1): p.box(low,(s*(W/2-.012),.5,-D/2),(.024,.9,D),.002); p.box(w,(s*(W/2-.025),.97,-D/2),(.05,.06,D),.006)
    put(p)
    q=P('front'); q.box(wall,(0,H/2,.06),(W+.2,H,.1),.002); o=put(q); STAY.remove(o); o.visible_camera=False; o.name='front'
# furniture; origin on the floor, back at z=0, front +z
def sofa(c,w=1.9): 
    p=P('sofa'); p.box(c,(0,.26,.45),(w,.3,.85),.06); p.box(c,(0,.62,.12),(w,.62,.24),.08); [p.box(mixc(c,'black',.12),(s*(w/2-.1),.45,.45),(.22,.42,.88),.07) for s in (-1,1)]; n=2
    for i in range(n): p.box(mixc(c,'white',.1),(-w/4+.02+i*(w/2-.04),.46,.5),(w/2-.24,.14,.66),.05)
    p.box(p.r.choice(BR),(-w/2+.36,.70,.36),(.36,.34,.13),.06,(-18,10,8)); p.box(p.r.choice(BR),(w/2-.38,.70,.36),(.34,.34,.13),.06,(-18,-8,-6)); return p
def armchair(c): p=P('armchair'); p.box(c,(0,.28,.4),(.8,.28,.75),.06); p.box(c,(0,.72,.1),(.76,.8,.22),.09,(-6,0,0)); [p.box(c,(s*.36,.5,.4),(.18,.36,.76),.07) for s in (-1,1)]; p.box('cream',(0,1.04,.2),(.5,.16,.03),.01); return p
def picture(w,h,a,b,seed): 
    p=Prop('pic%d'%seed); p.box('walnut',(0,0,.02),(w+.07,h+.07,.04),.008); p.box(a,(0,0,.042),(w,h,.006),.001); 
    for i in range(3): p.ball((b,'cream',mixc(a,'black',.4))[i],(p.r.uniform(-.25,.25)*w,p.r.uniform(-.25,.25)*h,.046),(w*p.r.uniform(.14,.28),h*p.r.uniform(.12,.26),.006),7,4,.15,wear=0)
    return p
def floorlamp(c='cream'): p=P('floorlamp'); p.cyl('iron',(0,0,0),.15,.03,12); p.rod('brass',(0,.03,0),(0,1.45,0),.014,6); p.lathe([c,c],(0,1.42,0),[(.20,0),(.13,.27),(.12,.27)],12,slot='PaintedGlow'); return p
def pendant(c='teal',l=.7): p=P('pend'); p.rod('black',(0,0,0),(0,-l,0),.008,4); p.lathe([c,c],(0,-l-.22,0),[(.26,0,.6),(.10,.2),(.03,.25)],14); p.ball('white',(0,-l-.2,0),(.09,.08,.09),8,5,slot='PaintedGlow'); return p
def table(c='oak',w=1.2,d=.75,h=.74): p=P('table%s'%w); p.box(c,(0,h-.03,0),(w,.05,d),.012); [p.box(c,(a*(w/2-.07),(h-.05)/2,b*(d/2-.07)),(.06,h-.05,.06),.01) for a in (-1,1) for b in (-1,1)]; return p
def chair(c='oxblood'): p=P('chair'+str(c)); p.box(c,(0,.45,0),(.4,.05,.4),.015); [p.rod('wood',(a,0,b),(a*.95,.44,b*.95),.02,5) for a in (-.17,.17) for b in (-.17,.17)]; p.box(c,(0,.86,-.19),(.38,.24,.035),.012); [p.rod('wood',(a,.44,-.18),(a,.97,-.2),.018,5) for a in (-.16,.16)]; return p
def plant(s=1,c='leaf',pot='copper'):
    p=P('plant%s%s'%(s,pot)); p.lathe(pot,(0,0,0),[(.13,0),(.19,.28),(.2,.32),(.16,.32)],10)
    for i in range(11): a=i*2.4; h=.5+.075*i; r=.34-.018*i; p.rod('moss',(0,.3,0),(r*cos(a)*.7,h,r*sin(a)*.7),.01,3); p.ball((c,'moss')[i%2],(r*cos(a),h+.04,r*sin(a)),(.17,.05,.13),6,4,.2,(p.r.uniform(-25,25),i*40,p.r.uniform(-25,25)),wear=0)
    return p
def cabinet(c,w=1.0,h=.85,d=.42,top='oak',n=2): p=P('cab%s%s'%(c,w)); p.box(c,(0,h/2,d/2),(w,h,d),.012); p.box(top,(0,h+.02,d/2),(w+.05,.045,d+.04),.01); [(p.box(mixc(c,'white',.14),(-w/2+w/n*(i+.5),h/2,d+.005),(w/n-.06,h-.12,.02),.008),p.ball('brass',(-w/2+w/n*(i+.5)+w/n*.32,h*.6,d+.03),.02,6,4)) for i in range(n)]; return p
def bed(c,d): p=P('bed'); p.box('walnut',(0,.6,.04),(1.6,1.1,.08),.03); p.box('walnut',(0,.2,1.05),(1.55,.24,2.0),.02); p.box('white',(0,.4,1.05),(1.5,.22,1.95),.06); p.box(c,(0,.46,1.35),(1.58,.22,1.4),.07); p.box(d,(0,.57,.78),(1.56,.06,.3),.02); [p.box('white',(s*.37,.58,.32),(.6,.16,.36),.07,(-14,s*5,0)) for s in (-1,1)]; return p
def tv(): p=P('tv'); p.box('walnut',(0,.25,.24),(1.3,.5,.44),.02); p.box('char',(0,.85,.24),(.95,.62,.12),.03); p.box('sky',(0,.86,.305),(.84,.5,.01),.003,slot='PaintedGlow'); return p
def kitchen(c):
    p=P('kitchen'); p.box(c,(0,.44,.3),(4.3,.88,.58),.01); p.box('stone',(0,.90,.31),(4.36,.05,.64),.01); 
    for i in range(7): p.box(mixc(c,'white',.15),(-1.85+.615*i,.46,.6),(.56,.72,.02),.008); p.box('brass',(-1.85+.615*i,.72,.62),(.16,.02,.02),.004)
    for r_ in range(3):
        for i in range(18): p.box(('white','sky','white','cream')[(i*3+r_*5)%4],(-2.1+.247*i,1.02+.17*r_,.01),(.235,.158,.02),.003)
    for x in (-1.6,-.98,1.05,1.67): p.box(c,(x,1.95,.18),(.6,.8,.34),.012); p.box(mixc(c,'white',.15),(x,1.95,.355),(.52,.7,.015),.006)
    p.box('steel',(.05,.46,.33),(.62,.86,.62),.012); p.box('black',(.05,.45,.645),(.46,.36,.01),.003); [p.cyl('black',(.05+a,.925,.32+b),.09,.012,10) for a in (-.15,.15) for b in (-.13,.13)]; p.box('steel',(.05,1.75,.24),(.62,.12,.46),.015,taper=(.8,.8)); p.box('steel',(.05,2.3,.14),(.26,1.1,.24),.01)
    p.lathe('red',(-.1,.94,.2),[(.10,0),(.12,.13),(.02,.17)],10); p.box('oak',(-1.2,1.0,.25),(.3,.2,.03),.01,(-12,0,0)); [p.lathe(BR[i*2],(1.0+.13*i,.93,.2),[(.05,0),(.05,.15),(.02,.18)],8) for i in range(4)]; p.tube('steel',[(-.95,.92,.15),(-.95,1.2,.15),(-.95,1.24,.25),(-.95,1.14,.34)],.016,6); return p
def fridge(c='mint'): p=P('fridge'); p.box(c,(0,.92,.33),(.72,1.84,.66),.07); p.box('steel',(.26,1.05,.68),(.03,.4,.04),.008); p.box('steel',(.26,1.5,.68),(.03,.2,.04),.008); p.box(mixc(c,'black',.3),(0,1.32,.665),(.7,.012,.01),.002); [p.box(BR[i],(-.15+.12*i,1.0+.13*(i%2),.665),(.09,.11,.006),.001,(0,0,i*7-9)) for i in range(4)]; return p
def desk(c='oak'): p=P('desk'); p.box(c,(0,.73,.35),(1.4,.05,.68),.012); [p.box(c,(s*.62,.36,.35),(.08,.72,.6),.012) for s in (-1,1)]; p.box('black',(0,1.1,.2),(.6,.38,.03),.01); p.box('sky',(0,1.1,.217),(.55,.33,.004),.001,slot='PaintedGlow'); p.box('black',(0,.83,.2),(.05,.2,.05),.01); p.box('char',(0,.77,.48),(.42,.02,.15),.004); p.lathe('red',(.42,.755,.4),[(.035,0),(.04,.1),(.03,.1)],8); p.box('paper',(-.42,.765,.4),(.24,.02,.3),.003,(0,12,0)); return p
def window_door(c='walnut'): p=P('door'); p.box('white',(0,1.06,.02),(1.02,2.18,.05),.012); p.box(c,(0,1.03,.05),(.86,2.05,.05),.01); [p.box(mixc(c,'white',.1),(0,y,.08),(.62,h,.02),.01) for y,h in ((.5,.7),(1.42,.9))]; p.ball('brass',(.34,1.0,.11),.035,7,5); return p
def lights_string(cs,y=2.55):
    p=P('string')
    for w in range(2):
        pts=[(-W/2+.05+W*.98*i/16,y+.16*abs(sin(i*pi/4+w)),-D+.12+w*1.9) for i in range(17)]; p.tube('black',pts,.007,3); [p.ball(cs[i%len(cs)],(a,b-.05,c),(.04,.055,.04),6,4,slot='PaintedGlow') for i,(a,b,c) in enumerate(pts)]
    return p
B=-D; XL=-W/2; XR=W/2
def wallpics(items):
    for i,(x,y,w,h,a,b,s) in enumerate(items): 
        if s==0: put(picture(w,h,a,b,i+int(x*10)),x,y,B)
        else: put(picture(w,h,a,b,i+int(x*10)),(XL if s<0 else XR),y,x,90 if s<0 else -90)
def center(on=True): 
    global mid; mid=on
WARM=(1,.70,.40); SOFT=(1,.80,.58); COOL=(.72,.86,1)
def r0():   # living room, somebody on the sofa
    shell('teal','oak',ceil='cream'); put(sofa('coral',2.1),-.3,0,B); person('Regular','sofa',1,0,0,.12,B+.62,0,-.44); model('Painted/R_BBooks',XL,0,-2.6,90,.95); put(floorlamp(),1.35,0,B+.4); lamp(1.35,1.6,B+.45,WARM,55); put(tv(),XR,0,-2.2,-90); wallpics([(-.75,1.75,.6,.45,'cream','red',0),(.1,1.85,.45,.6,'gold','navy',0),(-1.0,1.7,.5,.4,'coral','cream',1)]); put(pendant('gold',.35),0,H,-2.0); lamp(0,2.2,-2.0,WARM,38)
    center(); put(table('walnut',.9,.5,.40),-.2,0,-2.1); p=P('mug'); p.cyl('cream',(0,0,0),.04,.09,8); p.box('red',(.22,.015,0),(.2,.03,.26),.004); put(p,-.35,.40,-2.1); put(plant(1.05),1.45,0,-2.0)
def r1():   # kitchen
    shell('cream','teal',tiles=True,ceil='white'); put(kitchen('green'),0,0,B); put(fridge(),XR,0,-3.0,-90); wallpics([(-1.6,1.75,.4,.5,'red','cream',-1),(-2.4,1.8,.45,.35,'navy','gold',-1)]); put(cabinet('oak',1.2,.85),XL,0,-1.7,90); put(pendant('red',.55),0,H,-2.1); lamp(0,2.05,-2.1,SOFT,75); lamp(.05,1.62,B+.45,SOFT,8,.05)
    center(); put(table('oak',1.15,.7),-.35,0,-2.1); put(chair('gold'),-1.15,0,-2.1,90); put(chair('gold'),.42,0,-2.2,-80); person('Denim','stand',1,2,1,1.05,-2.25,-28)
def r2():   # bedroom
    shell('purple','pine',ceil='cream',low='deep'); put(bed('blue','gold'),.35,0,B,0); put(cabinet('walnut',.5,.55),-.85,0,B); put(floorlamp('coral'),-.85,.0,B+.62,0,.9); lamp(-.85,1.5,B+.7,(1,.55,.36),60); put(cabinet('walnut',1.3,.95,.45,n=3),XL,0,-2.2,90); wallpics([(.35,1.85,.9,.55,'navy','pink',0),(-1.2,1.75,.4,.55,'gold','red',0),(-2.2,1.7,.7,.9,'sky','cream',-1),(-2.0,1.65,.5,.7,'coral','navy',1)]); lamp(.6,2.6,-1.4,(1,.6,.45),16,.3)
    center(); put(plant(1,'leaf','cream'),1.45,0,-2.0); p=P('rail'); [p.rod('iron',(x,0,0),(x,1.6,0),.018,5) for x in (-.5,.5)]; p.rod('iron',(-.5,1.6,0),(.5,1.6,0),.018,5); [p.box(BR[i*2],(-.4+.16*i,1.2-.04*(i%2),0),(.12,.68+.08*(i%2),.3),.03) for i in range(6)]; put(p,-1.25,0,-2.1,12)
def r3():   # study
    shell('olive','walnut',ceil='paper'); model('Painted/R_BBooks',-1.1,0,B); model('Painted/R_BBooks',.95,0,B); put(armchair('oxblood'),XR-.05,0,-2.9,-90); model('Painted/R_BBooks',XL,0,-2.4,90); put(floorlamp(),1.75,0,-3.75); lamp(1.7,1.6,-3.6,WARM,50); lamp(0,2.5,-1.8,WARM,30,.3); wallpics([(-1.7,1.75,.6,.5,'cream','teal',1)])
    center(); put(desk('oak'),-.3,0,-2.35,180); person('Bomber','clerk',2,1,1,-.95,-2.2,60); put(plant(.8,'moss','teal'),1.5,0,-2.1)
def r4():   # painter's loft
    shell('cream','pine',ceil='white'); 
    for i,(x,y,w,h) in enumerate(((-1.5,1.5,.9,1.2),(-.4,1.75,.8,.6),(.65,1.45,.9,1.3),(1.65,1.8,.6,.7))): put(picture(w,h,BR[(i*3)%11],BR[(i*5+2)%11],i+40),x,y,B)
    for i in range(3): put(picture(.8,1.0,BR[(i*4+1)%11],BR[i],i+50),-.9+.35*i,.55,B+.08+.07*i)
    put(cabinet('teal',1.4,.85),XL,0,-2.5,90); wallpics([(-2.4,1.7,1.1,.8,'coral','gold',-1),(-2.2,1.6,.8,1.1,'navy','ochre',1)]); lamp(-.8,2.7,-2.0,SOFT,55); lamp(1.2,2.7,-2.4,SOFT,45); put(pendant('steel',.12),-.8,H,-2.0); put(pendant('steel',.12),1.2,H,-2.4)
    center(); p=P('easel'); [p.rod('oak',(s*.35,0,.15),(0,1.95,0),.022,5) for s in (-1,1)]; p.rod('oak',(0,0,-.5),(0,1.9,0),.02,5); p.box('white',(0,1.2,.12),(.75,.95,.04),.006,(-6,0,0)); [p.ball(BR[i*2],(-.2+.13*i,1.05+.12*(i%3),.16),(.13,.1,.01),7,4,.2,wear=0) for i in range(4)]; put(p,-.45,0,-2.2,150); person('Regular','browse',2,1,2,.55,-2.1,60,0,'Knot'); put(plant(1,'leaf','copper'),1.55,0,-2.0)
def r5():   # someone who only owns plants
    shell('mint','oak',ceil='cream'); 
    for x,s,c in ((-1.7,1.3,'copper'),(-1.0,.8,'cream'),(1.0,.9,'teal'),(1.7,1.45,'copper')): put(plant(s,'leaf',c),x,0,B+.4,0,s)
    put(armchair('gold'),0,0,B+.1); p=P('shelf'); [p.box('oak',(0,1.55+.5*i,.12),(2.6,.04,.24),.008) for i in range(2)]; put(p,0,0,B)
    for i in range(6): put(plant(1,('leaf','moss')[i%2],('cream','coral','navy')[i%3]),-1.1+.44*i,1.57+.5*(i%2),B+.13,i*50,.36)
    for i in range(3): put(plant(1,'leaf','cream'),XL+.25,1.0+.02*i,-1.4-.9*i,0,.5)
    put(cabinet('walnut',2.4,.98,.4,n=4),XL,0,-2.3,90); wallpics([(-2.4,1.8,.7,.5,'cream','green',1)]); put(pendant('cream',.4),0,H,-2.1); lamp(0,2.15,-2.1,WARM,72)
    center(); put(plant(1.2,'moss','navy'),-1.35,0,-2.1,30,1.15); put(plant(1.2,'leaf','coral'),1.4,0,-2.1,0,.95)
def r6():   # dinner
    shell('deep','walnut',low='walnut',ceil='paper'); put(cabinet('oak',1.7,.95,.45,n=4),0,0,B); model('Painted/R_BBar',XL+.02,0,-3.2,90,.8); wallpics([(-1.5,1.75,.6,.8,'gold','navy',0),(0,1.8,1.0,.7,'teal','cream',0),(1.5,1.75,.6,.8,'cream','red',0),(-2.4,1.7,.9,.6,'ochre','deep',1)]); put(pendant('gold',.75),-.1,H,-2.1); lamp(-.1,1.86,-2.1,WARM,58); lamp(0,2.6,-3.4,WARM,20,.3)
    center(); put(table('walnut',1.7,.8),-.1,0,-2.1); put(chair('gold'),-1.2,0,-2.15,85); put(chair('gold'),1.02,0,-2.1,-85); person('Denim','sit',2,1,1,-1.2,-2.15,78,-.36); person('Bomber','sit',1,2,2,1.02,-2.1,-78,-.36); p=P('dinner'); [p.lathe('white',(x,0,.05),[(.06,0),(.12,.02),(.11,.02)],10) for x in (-.5,.5)]; p.lathe('bottle',(0,0,0),[(.045,0),(.045,.2),(.015,.27),(.015,.33)],8,slot='PaintedGloss'); [p.lathe('oxblood',(x,0,-.12),[(.03,0),(.006,.01),(.006,.08),(.04,.12),(.035,.18)],8,slot='PaintedGloss') for x in (-.3,.3)]; put(p,-.1,.74,-2.1)
def r7():   # grandmother
    shell('paper','walnut',stripe='coral',ceil='cream'); put(armchair('green'),-.9,0,B+.2,14); put(cabinet('walnut',1.4,.9,.45,n=3),.85,0,B); put(tv(),XR,0,-2.2,-90); wallpics([(-1.6,1.7,.3,.4,'cream','walnut',0),(-1.15,1.85,.35,.45,'gold','deep',0),(-.7,1.65,.3,.3,'sky','cream',0),(.4,1.8,.5,.4,'green','gold',0),(1.2,1.75,.4,.5,'cream','navy',0),(-2.2,1.75,.8,.6,'mint','red',-1)]); p=P('clock'); p.box('walnut',(0,1.0,.16),(.42,2.0,.3),.03); p.cyl('cream',(0,1.65,.31),.14,.02,14,rot=(90,0,0)); p.box('brass',(0,.9,.315),(.05,.5,.01),.002); p.ball('brass',(0,.65,.32),.06,8,5); put(p,1.85,0,B)
    put(floorlamp('gold'),-1.65,0,B+.45); lamp(-1.6,1.6,B+.5,(1,.66,.34),60); lamp(0,2.6,-1.8,WARM,28,.3)
    center(); person('Regular','stand',3,3,3,.55,-2.1,-20); put(table('oak',.6,.6,.62),-1.2,0,-2.0); p=P('lace'); p.cyl('white',(0,0,0),.26,.012,14); p.lathe('sky',(0,.012,0),[(.05,0),(.09,.1),(.05,.2),(.06,.22)],10); [p.ball(('red','pink','gold')[i%3],(.09*cos(i*1.3),.32+.03*(i%2),.09*sin(i*1.3)),.05,6,4,wear=0) for i in range(5)]; put(p,-1.2,.62,-2.0)
def r8():   # musician
    shell('navy','oak',ceil='char'); model('Painted/R_BPosters',-.6,0,B); model('Painted/R_DGuitar',.75,.35,B+.25,0,1.15); model('Painted/R_DGuitar',1.55,.35,B+.25,0,1.15); model('Painted/R_MRecordBin',XL+.35,0,-2.6,90,.9); p=P('amp'); p.box('black',(0,.35,.2),(.8,.7,.38),.02); p.box('char',(0,.3,.395),(.7,.46,.01),.002); [p.cyl('gold',(-.25+.12*i,.62,.395),.02,.02,6,rot=(90,0,0)) for i in range(5)]; put(p,1.1,0,B); wallpics([(-2.0,1.75,.8,1.0,'red','gold',1),(-1.4,1.8,.6,.8,'gold','purple',-1)]); put(lights_string(('gold','coral','beer')),0,0,0); lamp(0,2.35,-3.4,(1,.5,.32),38,.3); lamp(-1.0,2.3,-1.6,(1,.45,.5),26,.3)
    center(); person('Denim','browse',0,1,1,-.35,-2.1,-22); p=P('stand'); p.rod('iron',(0,0,0),(0,1.5,0),.015,5); p.rod('iron',(0,1.5,0),(.25,1.6,.1),.012,5); p.ball('black',(.28,1.61,.11),(.05,.04,.04),6,4); p.cyl('iron',(0,0,0),.16,.03,10); put(p,.5,0,-2.0)
def r9():   # hallway
    shell('gold','brown' if 'brown' in C else 'walnut',low='teal',ceil='cream'); put(window_door('oxblood'),-.9,0,B); model('Interior/Int_PCoats',.75,1.75,B+.03); put(cabinet('walnut',.9,.8,.35),1.55,0,B); wallpics([(-2.0,1.7,.5,.7,'cream','navy',-1),(-2.9,1.75,.5,.5,'coral','cream',-1),(-2.3,1.7,.9,.7,'teal','cream',1)]); put(pendant('cream',.25),0,H,-2.2); lamp(0,2.3,-2.2,WARM,70)
    center(); p=P('bike'); [p.ring('black',(x,.34,0),.32,.022,18,5,(90,0,0)) for x in (-.52,.52)]; [p.ring('steel',(x,.34,0),.29,.008,14,3,(90,0,0)) for x in (-.52,.52)]
    for a,b in (((-.52,.34),(-.18,.78)),((-.18,.78),(.38,.80)),((-.05,.32),(.38,.80)),((-.05,.32),(-.2,.88)),((-.52,.34),(-.05,.32)),((.52,.34),(.36,.95))): p.rod('red',(*a,0),(*b,0),.02,6)
    p.box('black',(-.22,.91,0),(.24,.05,.13),.02); p.tube('steel',[(.36,.95,-.24),(.36,.99,-.08),(.36,.99,.08),(.36,.95,.24)],.014,5); put(p,-1.1,0,-2.0,-8,1.05); person('Bomber','phone',2,1,2,.85,-2.1,18)
def r10():  # washing day
    shell('sky','pine',ceil='white'); put(cabinet('white' if 0 else 'cream',2.0,.9,.55,n=4),-.8,0,B); p=P('wash'); p.box('white',(0,.44,.3),(.62,.88,.6),.03); p.ring('steel',(0,.45,.61),.19,.03,14,5,(90,0,0)); p.lathe('navy',(0,.45,.59),[(.18,0),(.05,.03)],12,(90,0,0)); put(p,1.0,0,B); p2=P('line'); p2.rod('cream',(-2.15,2.25,0),(2.15,2.25,0),.008,4)
    for i in range(8): h=p2.r.uniform(.4,.75); p2.box(BR[(i*3)%11],(-1.8+.5*i,2.24-h/2,0),(.36+.08*(i%2),h,.03),.01,(0,0,p2.r.uniform(-2,2)))
    put(p2,0,0,-3.55); wallpics([(-2.3,1.7,.7,.5,'coral','cream',1),(-1.8,1.7,.5,.7,'gold','teal',-1)]); put(pendant('coral',.3),.2,H,-2.0); lamp(.2,2.2,-2.0,SOFT,75)
    center(); p=P('ironing'); p.box('cream',(0,.9,0),(1.2,.05,.34),.02); p.rod('steel',(-.4,.88,0),(.4,0,0),.018,5); p.rod('steel',(.4,.88,0),(-.4,0,0),.018,5); p.box('teal',(.25,1.0,0),(.24,.12,.11),.03); p.box('coral',(-.2,.94,0),(.4,.03,.36),.01); put(p,-.55,0,-2.0); person('Denim','clerk',0,2,1,.55,-2.15,-40)
def r11():  # house party
    shell('purple','walnut',ceil='char'); put(sofa('teal',1.8),-1.0,0,B); model('Interior/Int_PJukebox',1.4,0,B+.35); wallpics([(-1.3,1.8,1.0,.7,'gold','coral',0),(0,1.8,.6,.8,'coral','navy',0),(-2.2,1.7,1.0,.7,'teal','pink',1),(-2.0,1.7,.8,.8,'navy','gold',-1)]); put(lights_string(('pink','sky','gold','mint')),0,0,0); lamp(-1.2,2.3,-3.0,(1,.32,.55),50,.2); lamp(1.3,2.3,-2.6,(.35,.65,1),42,.2); lamp(0,2.4,-1.4,(1,.62,.35),24,.3)
    center(); person('Regular','browse',1,0,0,-1.1,-2.2,40,0,'Ponytail'); person('Denim','phone',2,1,1,-.15,-2.1,-60); person('Bomber','browse',0,1,2,1.05,-2.15,-35)
def office(wall,carpet,seed,board):
    shell(wall,carpet,ceil='white',tiles=True); p=Prop('ceil',seed); [p.box('steel',(-W/2+.733*i,H-.012,-D/2),(.03,.024,D),.002) for i in range(1,6)]; [p.box('steel',(0,H-.012,-.733*i),(W,.024,.03),.002) for i in range(1,6)]
    for x,z in ((-1.1,-1.1),(1.1,-1.1),(-1.1,-3.3),(1.1,-3.3)): p.box('white',(x,H-.02,z),(.70,.03,1.3),.004,slot='PaintedGlow'); lamp(x,H-.25,z,COOL if seed%2 else SOFT,26,.35)
    put(p)
    for i,x in enumerate((-1.45,0,1.45)):
        c=cabinet('steel',1.3,(1.1,.8,1.4)[(i+seed)%3],.45,'tin',2); put(c,x,0,B)
    q=Prop('board',seed); q.box('steel',(0,1.9,.02),(1.7,.95,.04),.01); q.box('white',(0,1.9,.045),(1.6,.86,.01),.002); r=q.r
    for i in range(9): q.box(r.choice(BR),(r.uniform(-.65,.65),1.9+r.uniform(-.3,.3),.053),(.14,.13,.008),.002,(0,0,r.uniform(-9,9)))
    q.tube('red',[(-.6,1.7,.055),(-.2,1.85,.055),(.1,1.8,.055),(.6,2.15,.055)],.012,4); 
    if board: put(q,0,0,B)
    else: q.bm.free(); wallpics([(-.8,1.9,.9,.6,'navy','gold',0),(.9,1.9,.7,.7,'coral','cream',0)])
def r12(): office('white','navy',1,True); center(); put(desk('oak'),-.9,0,-2.3,180); put(desk('oak'),.95,0,-2.3,180); put(chair('char'),-.9,0,-1.9,180)
def r13(): office('cream','olive',2,False); put(plant(1.1,'leaf','white' if 0 else 'cream'),1.8,0,-3.7); center(); put(desk('walnut'),-.5,0,-2.3,0); person('Bomber','sit',2,2,2,-.5,-1.62,180,-.42); put(chair('char'),-.5,0,-1.62,180); put(plant(1,'leaf','teal'),1.5,0,-2.1)
def r14(): office('sky','char',3,True); center(); put(table('walnut',2.6,1.0),0,0,-2.2); [put(chair('navy'),x,0,-2.95,0) for x in (-.8,0,.8)]; person('Regular','browse',3,3,3,1.6,-2.3,-50)
def r15(): office('paper','teal',4,False); center(); p=P('cooler'); p.box('white',(0,.5,0),(.34,1.0,.34),.03); p.lathe('sky',(0,1.0,0),[(.05,0),(.14,.08),(.14,.38),(.12,.42)],12,slot='PaintedGloss'); put(p,1.4,0,-2.1); person('Denim','stand',2,2,1,.75,-2.1,30); person('Regular','clerk',2,2,2,-.1,-2.1,-40,0,'Quiff'); put(plant(1.1,'leaf','cream'),-1.5,0,-2.1)
ROOMS=[r0,r1,r2,r3,r4,r5,r6,r7,r8,r9,r10,r11,r12,r13,r14,r15]
SILL=[]
def setup(rx,ry,samples=48):
    sc=bpy.context.scene; sc.render.engine='CYCLES'; pr=bpy.context.preferences.addons['cycles'].preferences
    for t in ('OPTIX','CUDA'):
        try: pr.compute_device_type=t; pr.get_devices(); [setattr(d,'use',d.type==t) for d in pr.devices]; sc.cycles.device='GPU'; break
        except TypeError: pass
    sc.cycles.samples=samples; sc.cycles.use_denoising=True; sc.cycles.max_bounces=6; sc.render.resolution_x=rx; sc.render.resolution_y=ry; sc.render.film_transparent=True; sc.view_settings.view_transform='Standard'; sc.view_settings.exposure=EXPO; sc.render.image_settings.file_format='PNG'; sc.render.image_settings.color_mode='RGBA'
    w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; next(n for n in w.node_tree.nodes if n.type=='BACKGROUND').inputs[0].default_value=(.02,.025,.04,1)
    return sc
EXPO=.85
def room(i):
    global mid; bpy.ops.wm.read_factory_settings(use_empty=True); MID.clear(); STAY.clear(); mid=False; sc=setup(RX,RY); ROOMS[i]()
    c=bpy.data.cameras.new('c'); co=bpy.data.objects.new('c',c); sc.collection.objects.link(co); sc.camera=co; co.location=(0,-D,H/2); co.rotation_euler=(pi/2,0,0); c.sensor_fit='HORIZONTAL'; c.angle_x=2*math.atan(W/2/D)
    for o in MID: o.visible_camera=False
    sc.render.filepath=str(OUT/('room%02d.png'%i)); bpy.ops.render.render(write_still=True)
    for o in STAY: o.visible_camera=False
    for o in MID: o.visible_camera=True
    sc.render.filepath=str(OUT/('mid%02d.png'%i)); bpy.ops.render.render(write_still=True); print('room',i,len(STAY),len(MID))
def sill():
    """Eight 1.2 x 0.6 m strips of things on a window sill, seen square on: four across, two down."""
    global mid; bpy.ops.wm.read_factory_settings(use_empty=True); mid=False; sc=setup(2048,512,48); X=lambda i:(-1.8+1.2*(i%4),.6*(1-i//4)); cells=[X(i) for i in range(8)]
    def at(i,p,x=0,y=0,yaw=0,s=1): put(p,-(cells[i][0]+x),cells[i][1]+y,0,yaw,s)
    for x,c,s in ((-.32,'copper',.34),(.05,'cream',.26),(.36,'teal',.38)): at(0,plant(1,'leaf',c),x,0,20,s)
    model('Painted/R_DBooks',-cells[1][0],cells[1][1],0)
    p=P('candles'); [(p.cyl('cream',(-.2+.13*i,0,0),.035,(.12,.2,.08)[i],8),p.ball('beer',(-.2+.13*i,(.12,.2,.08)[i]+.03,0),(.012,.028,.012),6,4,slot='PaintedGlow')) for i in range(3)]; at(2,p); at(2,plant(1,'moss','navy'),.35,0,0,.34)
    p=P('bott'); [p.lathe([c,c,'cream',c,c],(-.4+.13*i,0,0),[(.04,0),(.042,.06),(.042,.14),(.04,.18),(.014,.24),(.014,.32)],8,slot='PaintedGloss') for i,c in enumerate(('bottle','amber','blue','bottle','oxblood'))]; at(3,p); at(3,plant(1,'leaf','coral'),.38,0,0,.3)
    p=P('cat'); p.ball('char',(0,.13,0),(.13,.14,.1),9,6,.03); p.ball('char',(-.02,.31,.03),(.08,.075,.075),8,6); [p.slab('char',[(-.025,0),(.025,0),(0,.05)],.02,(-.06+.08*k,.365,.03)) for k in range(2)]; [p.ball('gold',(-.05+.055*k,.32,.10),.012,5,4,slot='PaintedGlow') for k in range(2)]; p.tube('char',[(.1,.04,.04),(.24,.03,.08),(.32,.08,.06),(.34,.17,.05)],.02,5); [p.box('char',(-.05+.09*k,.05,.08),(.05,.1,.05),.02) for k in range(2)]; at(4,p,.1); at(4,plant(1,'leaf','cream'),-.36,0,0,.36)
    p=P('radio'); p.box('oxblood',(-.15,.12,0),(.36,.22,.12),.03); p.cyl('cream',(-.23,.12,.06),.07,.015,12,rot=(90,0,0)); p.box('gold',(-.06,.15,.065),(.13,.05,.01),.002,slot='PaintedGlow'); p.rod('steel',(0,.23,0),(.14,.5,0),.006,4); at(5,p); at(5,plant(1,'moss','gold'),.36,0,40,.3)
    p=P('cactus'); [(p.lathe(('copper','cream','teal','copper')[i],(-.42+.27*i,0,0),[(.05,0),(.07,.09),(.06,.09)],9),p.ball('green',(-.42+.27*i,.15+.04*(i%2),0),(.05,.09+.05*(i%2),.05),8,6)) for i in range(4)]; p.ball('pink',(-.15,.33,0),.025,6,4); at(6,p)
    p=P('lampsill'); p.lathe(['teal','teal','brass'],(0,0,0),[(.06,0),(.09,.08),(.03,.17),(.015,.2)],10); p.lathe('cream',(0,.2,0),[(.14,0),(.09,.17),(.08,.17)],12,slot='PaintedGlow'); at(7,p,-.2); at(7,plant(1,'leaf','coral'),.3,0,0,.32)
    for i in range(8): lamp(-cells[i][0],cells[i][1]+.45,.5,WARM,3.2,.1)
    c=bpy.data.cameras.new('c'); co=bpy.data.objects.new('c',c); sc.collection.objects.link(co); sc.camera=co; c.type='ORTHO'; c.ortho_scale=4.8; co.location=(0,-6,.6); co.rotation_euler=(pi/2,0,0); sc.render.filepath=str(OUT/'sill.png'); bpy.ops.render.render(write_still=True)
def atlas():
    dst=CP/'Rooms'; dst.mkdir(exist_ok=True)
    def read(f): im=bpy.data.images.load(str(f),check_existing=False); w,h=im.size; a=np.empty(w*h*4,np.float32); im.colorspace_settings.name='Non-Color'; im.pixels.foreach_get(a); bpy.data.images.remove(im); return a.reshape(h,w,4)
    def write(f,a):
        im=bpy.data.images.new('o',a.shape[1],a.shape[0],alpha=True); im.colorspace_settings.name='Non-Color'; im.alpha_mode='CHANNEL_PACKED'; im.pixels.foreach_set(a.astype(np.float32).ravel()); im.filepath_raw=str(f); im.file_format='PNG'; im.save(); bpy.data.images.remove(im)
    def bleed(a):                                         # push colour under the transparent rim, so filtering never pulls in black
        c=a[...,:3]*(a[...,3:]>.5); w=(a[...,3]>.5).astype(np.float32); solid=w>0; k=c.copy()
        for _ in range(12):
            s=sum(np.roll(np.roll(k,dx,1),dy,0) for dx in (-1,0,1) for dy in (-1,0,1)); n=sum(np.roll(np.roll(w,dx,1),dy,0) for dx in (-1,0,1) for dy in (-1,0,1)); new=(w==0)&(n>0); k[new]=s[new]/n[new][:,None]; w[new]=1
        a[...,:3]=np.where(solid[...,None],a[...,:3],k); return a
    for kind in ('room','mid'):
        big=np.zeros((RX*4,RX*4,4),np.float32)          # stretched to square slices: Unity only compresses power-of-two arrays
        for i in range(16):
            a=read(OUT/('%s%02d.png'%(kind,i))); a=bleed(a) if kind=='mid' else np.dstack([a[...,:3],np.ones(a.shape[:2])]); y=np.clip((np.arange(RX)+.5)*RY/RX-.5,0,RY-1); y0=y.astype(int); y1=np.minimum(y0+1,RY-1); k=(y-y0)[:,None,None]; a=a[y0]*(1-k)+a[y1]*k; r=3-i//4; big[r*RX:(r+1)*RX,(i%4)*RX:(i%4+1)*RX]=a   # slice 0 at the top left
        write(dst/('Flats_%s.png'%('Room' if kind=='room' else 'Mid')),big)
    write(dst/'Flats_Sill.png',bleed(read(OUT/'sill.png')))
if __name__=='__main__':
    a=sys.argv[sys.argv.index('--')+1:] or ['all']
    if a[0]=='all': [room(i) for i in range(16)]; sill(); atlas()
    else:
        for q in a:
            if q=='sill': sill()
            elif q=='atlas': atlas()
            else: room(int(q))
