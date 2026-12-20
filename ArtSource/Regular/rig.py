"""Run in Blender background. Fit the existing humanoid skeleton to The Regular."""
import bpy,pathlib,traceback
from mathutils import Vector
from mathutils.kdtree import KDTree
folder=pathlib.Path(__file__).resolve().parent
root=folder.parents[1]
out=root/'Assets/Characters/NightPeople'
def ramp(x,a,b):
    t=max(0,min(1,(x-a)/(b-a)))
    return t*t*(3-2*t)

def run():
    assert bpy.app.background
    src=folder.parent/'Frat21/Frat21.blend'
    bpy.ops.wm.open_mainfile(filepath=str(src))
    assert pathlib.Path(bpy.data.filepath).resolve()==src
    base,=[o for o in bpy.context.scene.objects if o.type=='MESH']
    rig=base.find_armature()
    assert rig.matrix_world.is_identity and len(rig.data.bones)==66
    bpy.ops.import_scene.gltf(filepath=str(folder/'Regular.glb'))
    obj,=[o for o in bpy.context.scene.objects if o.type=='MESH' and o!=base]
    assert obj.matrix_world.is_identity and len(obj.data.polygons)==18000
    # Preserve the slight stoop while making room for the chin above a separate shirt.
    low=min(v.co.z for v in obj.data.vertices)
    scale=1.74/obj.dimensions.z
    for v in obj.data.vertices:
        v.co.z-=low
        v.co*=scale
        x,y,z=v.co
        h=ramp(z,1.23,1.43)*(1-ramp(abs(x),.173,.275))*(1-ramp(y,.04,.17))
        chin=ramp(-y,.125,.22)*ramp(z,1.26,1.34)*(1-ramp(z,1.34,1.445))
        v.co.y+=.09*h-.044*ramp(z,.87,1.25)+.051*chin
        v.co.z+=.075*h+.039*chin
    obj.parent=rig
    obj.name='RegularBody'
    obj.modifiers.new('Skeleton','ARMATURE').object=rig
    groups={b.name:obj.vertex_groups.new(name=b.name) for b in rig.data.bones}
    bpy.context.view_layer.objects.active=rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bones=rig.data.edit_bones
    def chain(names,points):
        for name,start,end in zip(names,points,points[1:]):
            bones[name].head=start
            bones[name].tail=end
    chain(['Hips','Spine','Chest','UpperChest','Neck','Head','HeadEnd'],
          [(0,0,.852),(0,.018,.99),(0,.043,1.139),(0,.05,1.25),(0,.025,1.334),
           (0,-.035,1.437),(0,-.065,1.646),(0,-.084,1.781)])
    bones['headfront'].head=(0,-.19,1.437)
    bones['headfront'].tail=(0,-.22,1.64)
    for side,s in [('Left',1),('Right',-1)]:
        # Match the splayed hands to the source finger chains.
        old=bones[side+'Hand'].head.copy()
        palm=Vector((s*.684,.058,1.255))
        for b in bones:
            if b.name.startswith(side) and any(k in b.name for k in ('Thumb','Index','Middle','Ring','Little')):
                for p in (b.head,b.tail):
                    d=p-old
                    p.xyz=palm+Vector((d.x*1.06,d.y*1.45,d.z-.065*abs(d.x)))
        chain([side+n for n in ('Shoulder','UpperArm','LowerArm','Hand')],
              [(s*.045,.049,1.276),(s*.247,.052,1.255),(s*.465,.06,1.255),palm,(s*.762,.057,1.25)])
        chain([side+n for n in ('UpperLeg','LowerLeg','Foot','Toes','ToesEnd')],
              [(s*.105,.015,.79),(s*.139,.017,.47),(s*.157,.046,.173),
               (s*.173,-.091,.067),(s*.181,-.16,.05),(s*.183,-.198,.046)])
    bpy.ops.object.mode_set(mode='OBJECT')
    handTree=KDTree(len(base.data.vertices))
    for v in base.data.vertices:
        x,y,z=v.co
        if abs(x)>.61:
            handTree.insert((x*1.06-.017*(1 if x>0 else -1),.058+(y-.032)*1.45,z+.008-.065*(abs(x)-.66)),v.index)
    handTree.balance()
    for v in obj.data.vertices:
        x,y,z=v.co
        a=abs(x)
        side='Left' if x>0 else 'Right'
        w={}
        def add(name,value):
            if value>0:w[name]=w.get(name,0)+value
        arm=ramp(a,.192,.317)*ramp(z,1.085,1.18)
        elbow=ramp(a,.39,.54)
        hand=ramp(a,.632,.731)
        shoulder=ramp(a,.205,.30)
        add(side+'Shoulder',arm*(1-shoulder))
        add(side+'UpperArm',arm*shoulder*(1-elbow))
        add(side+'LowerArm',arm*elbow*(1-hand))
        if hand:
            for _,index,d in handTree.find_n(v.co,5):
                for g in base.data.vertices[index].groups:
                    add(base.vertex_groups[g.group].name,hand*g.weight/((d+.004)**2))
            total=sum(w.values())
            w={k:n/total for k,n in w.items()}
            w={k:n*hand for k,n in w.items()}
            add(side+'LowerArm',1-hand)
        leg=1-ramp(z,.658,.851)
        knee=ramp(z,.386,.552)
        foot=1-ramp(z,.139,.24)
        toe=1-ramp(y,-.155,-.045)
        add(side+'Toes',leg*foot*toe)
        add(side+'Foot',leg*foot*(1-toe))
        add(side+'LowerLeg',leg*(1-knee)*(1-foot))
        add(side+'UpperLeg',leg*knee)
        body=1-leg-arm
        above=0
        for name,lo,hi in [('Hips',.834,1.019),('Spine',1.01,1.175),('Chest',1.13,1.26),
                           ('UpperChest',1.292,1.387),('Neck',1.37,1.465)]:
            t=ramp(z,lo,hi)
            if name in ('UpperChest','Neck'):t*=1-ramp(a,.168,.25)
            add(name,body*(1-above)*(1-t))
            above=1-(1-above)*t
        add('Head',body*(1-above))
        top=sorted(w.items(),key=lambda q:-q[1])[:4]
        total=sum(n for k,n in top)
        assert total>0
        for k,n in top:groups[k].add([v.index],n/total,'REPLACE')
    bpy.data.objects.remove(base,do_unlink=True)
    mat=obj.active_material
    mat.name='Regular_Painted'
    img=next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE' and n.image.colorspace_settings.name=='sRGB')
    img.save(filepath=str(out/'Regular_BaseColor.png'))
    bpy.context.view_layer.update()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(folder/'Regular.blend'),compress=True)
    bpy.ops.export_scene.fbx(filepath=str(out/'Regular.fbx'),object_types={'ARMATURE','MESH','EMPTY'},
        add_leaf_bones=False,bake_anim=False,apply_scale_options='FBX_SCALE_UNITS',path_mode='STRIP')
    print(obj.dimensions,len(obj.vertex_groups),file=log)
with (root/'Logs/RegularRig.txt').open('w') as log:
    try:run()
    except Exception:
        traceback.print_exc(file=log)
        raise
