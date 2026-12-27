"""Calmer proportions for the painted cast: smaller hands and shoes, slimmer sleeves, larger heads, believable legs.

The sources stay untouched. Clothes are fitted on the original bodies (every measurement in fit.py refers to those), then
the skeleton, the skin and each garment go through the same bone-by-bone reshape, so they keep fitting each other.

blender-launcher -b --factory-startup --python-exit-code 1 --python ArtSource/Wardrobe/natural.py
rewrites the five character FBXs. Run tailor.py afterwards when a number here changes, then BarCrawl/Art/Refresh painted cast.
"""
import bpy, math, pathlib, sys
from mathutils import Vector, Matrix

NAMES=('Frat21','Denim','Bomber','Regular','Barkeep')
UNITS=(1,1.7758445,1.9868671,1,1.79/.898437)
TALL=(1.76,1.70,1.81,1.79,1.79)
# limbs: (girth, length). torso: (width, depth, length). head, hand, foot: overall size.
SPEC=(
 dict(head=1.05,neck=(.96,1),shoulder=.98,upper=(.90,1),lower=(.87,1),hand=.90,torso=((1,1,1),(1,1,1),(.98,.98,1)),thigh=(.95,1.02),calf=(.88,1.02),foot=.86),
 dict(head=1.04,neck=(1.06,.94),shoulder=.97,upper=(.86,.98),lower=(.82,.97),hand=.92,torso=((.99,1.0,1.04),(1.08,1.12,1.10),(1.03,1.06,1.06)),thigh=(.92,.93),calf=(.83,.91),foot=.82),
 dict(head=1.09,neck=(1.02,.95),shoulder=.90,upper=(.77,1.03),lower=(.77,.96),hand=.80,torso=((1,1,1),(.97,1,1),(.93,.97,1)),thigh=(.93,.97),calf=(.87,.97),foot=.80),
 dict(head=.98,neck=(.95,1),shoulder=.93,upper=(.86,.97),lower=(.80,.97),hand=.80,torso=((.97,.96,.99),(.95,.92,.97),(.94,.93,.97)),thigh=(.95,1.10),calf=(.91,1.10),foot=.82),
 dict(head=1.05,neck=(1,1),shoulder=.95,upper=(.88,1),lower=(.86,.95),hand=.82,torso=((.98,1,1),(.98,1,1),(.96,1,1)),thigh=(.93,1),calf=(.88,1),foot=.80),
)
# Ears: from where outward they flatten, and the height band. Nose: how far the tip is drawn back.
EAR=((.100,1.528),None,(.095,1.643),(.115,1.565),(.100,1.60)); EAR_KEEP=.62
NOSE=((.013,1.488),None,(.006,1.605),(.014,1.520),None)

def ease(t):
    t=max(0,min(1,t)); return t*t*(3-2*t)
def face(i,v):
    """Smaller ears and nose, applied to the original before anything is measured on it."""
    v=v.copy()
    if EAR[i] and abs(v.x)<.3:
        edge,z=EAR[i]
        if abs(v.x)>edge:
            k=ease((v.z-z+.105)/.03)*ease((z+.075-v.z)/.03)
            w=edge+(abs(v.x)-edge)*EAR_KEEP
            v.x=math.copysign(abs(v.x)+(w-abs(v.x))*k,v.x)
    if NOSE[i]:
        back,z=NOSE[i]
        if v.y<0: v.y+=back*math.exp(-(v.x/.026)**2-((v.z-z)/.032)**2)
    return v

class Natural:
    def __init__(self,i,arm,mesh):
        self.i,self.u=i,UNITS[i]
        s=SPEC[i]; bones=arm.data.bones
        joint={b.name:b.head_local*self.u for b in bones}
        end={'UpperArm':'LowerArm','LowerArm':'Hand','UpperLeg':'LowerLeg','LowerLeg':'Foot','Shoulder':'UpperArm','Neck':'Head'}
        self.move={}
        for b in bones:                         # parents come first
            n=b.name; side=n[:4] if n.startswith('Left') else n[:5] if n.startswith('Right') else ''
            kind=n[len(side):]
            at=self.apply(b.parent.name,joint[n]) if b.parent else joint[n].copy()
            if kind in ('Head','Hand','Foot'): m=Matrix.Diagonal([s[kind.lower()]]*3)
            elif kind in ('Hips','Spine','Chest','UpperChest'):
                w,d,l=s['torso'][{'Hips':0,'Spine':1}.get(kind,2)]; m=Matrix.Diagonal((w,d,l))
            elif kind in end:
                along=(joint[side+end[kind]]-joint[n]).normalized()
                g,l={'UpperArm':s['upper'],'LowerArm':s['lower'],'UpperLeg':s['thigh'],'LowerLeg':s['calf'],'Shoulder':(1,s['shoulder']),'Neck':s['neck']}[kind]
                m=Matrix.Diagonal([g]*3)+(l-g)*Matrix([[a*b_ for b_ in along] for a in along])
            else: m=self.move[b.parent.name][1]  # fingers, toes and end markers follow their hand, foot or head
            self.move[n]=(joint[n],m,at)
        self.k,self.lift=1,0
        zs=[]; was=[]
        for v,w in mesh:
            p=face(i,v); was.append(v.z); zs.append(self(p,w).z)
        self.k=TALL[i]/(max(zs)-min(zs)); self.lift=min(was)-min(zs)*self.k
    def apply(self,name,p):
        j,m,to=self.move[name]; return to+m@(p-j)
    def __call__(self,p,weights):
        total=sum(weights.values()); q=Vector()
        for n,w in weights.items(): q+=self.apply(n,p)*(w/total)
        return q*self.k+Vector((0,0,self.lift)) if hasattr(self,'k') else q
    def pose(self,arm):
        """Move the rest skeleton the same way, keeping every bone's orientation."""
        bpy.context.view_layer.objects.active=arm
        for o in bpy.context.scene.objects: o.select_set(o is arm)
        rest={b.name:(b.head_local*self.u,b.tail_local*self.u,b.matrix_local.col[2].to_3d()) for b in arm.data.bones}
        up=Vector((0,0,self.lift))
        bpy.ops.object.mode_set(mode='EDIT')
        for b in arm.data.edit_bones:
            head,tail,axis=rest[b.name]
            b.use_connect=False
            b.head=(self.apply(b.name,head)*self.k+up)/self.u; b.tail=(self.apply(b.name,tail)*self.k+up)/self.u
            b.align_roll(axis)
        bpy.ops.object.mode_set(mode='OBJECT')

def weights_of(ob): return [{ob.vertex_groups[g.group].name:g.weight for g in v.groups if g.weight>.001} for v in ob.data.vertices]
def mend(i,ob):
    """The mechanic's sculpt fuses each thumb to the palm; bent on its own it tears a spike of skin out, so it follows the hand."""
    if i!=3: return
    for side in ('Left','Right'):
        hand=ob.vertex_groups[side+'Hand']; thumbs=[g for g in ob.vertex_groups if g.name.startswith(side+'Thumb')]
        ids={g.index for g in thumbs}
        for v in ob.data.vertices:
            w=sum(g.weight for g in v.groups if g.group in ids)
            if w<=0: continue
            hand.add([v.index],w,'ADD')
            for g in thumbs: g.remove([v.index])

def natural_for(i,ob):
    w=weights_of(ob)
    return Natural(i,ob.find_armature(),[(v.co*UNITS[i],w[v.index]) for v in ob.data.vertices]),w

def export(i):
    folder=pathlib.Path(__file__).resolve().parent.parent; name=NAMES[i]
    bpy.ops.wm.open_mainfile(filepath=str(folder/{0:'Frat21',3:'Regular'}.get(i,'NightPeople')/(name+'.blend')))
    ob,=[o for o in bpy.context.scene.objects if o.type=='MESH']
    mend(i,ob)
    me=ob.data; n,w=natural_for(i,ob); u=UNITS[i]
    normals=[tuple(c.vector) for c in me.corner_normals]
    rest=[v.co*u for v in me.vertices]
    first=me.uv_layers.active.name
    # The dye baker works in the original's coordinates: hand them over in two spare UV sets.
    for label,pick in (('RestXZ',lambda p:(p.x,p.z)),('RestY',lambda p:(p.y,1))):
        layer=me.uv_layers.new(name=label)
        layer.data.foreach_set('uv',[c for l in me.loops for c in pick(rest[l.vertex_index])])
    me.uv_layers.active=me.uv_layers[first]
    me.vertices.foreach_set('co',[c for v,p in zip(me.vertices,rest) for c in n(face(i,p),w[v.index])/u])
    me.update(); me.normals_split_custom_set(normals)
    n.pose(ob.find_armature())
    out=folder.parent/'Assets/Characters'/('NightPeople' if i else 'Frat21')
    bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')),object_types={'ARMATURE','MESH','EMPTY'},add_leaf_bones=False,
        bake_anim=False,use_mesh_modifiers=False,apply_scale_options='FBX_SCALE_UNITS',path_mode='STRIP')
    print(name,'scale %.3f lift %.3f'%(n.k,n.lift),{k:[round(c,3) for c in n.apply(k,n.move[k][0])*n.k+Vector((0,0,n.lift))] for k in ('LeftUpperLeg','Neck','LeftUpperArm','LeftHand')})

if __name__=='__main__':
    if not bpy.app.background: raise RuntimeError('Run in a separate background process')
    only=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    for i in range(5):
        if not only or NAMES[i] in only: export(i)
