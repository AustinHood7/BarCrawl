"""The painted cast, posed and dressed, for rooms seen through windows. load() gives the full mesh (flats.py renders it);
run directly it writes low-poly statues with the texture baked into the vertices: Painted/R_P*.fbx.
sh ArtSource/PaintedWorld/run.sh people.py"""
import sys, pathlib; sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from paintkit import *
import numpy as np
WARD=pathlib.Path(__file__).resolve().parents[1]/'Wardrobe'
# bone: list of (axis, degrees) in the character's own axes: x = its left, y = back, z = up (it faces -y). Applied parent first.
def arm(s,down,fwd=0,elbow=0,ein=0):
    n='Left' if s>0 else 'Right'
    return {n+'UpperArm':[('Y',s*down),('X',-fwd)],n+'LowerArm':[('X',-elbow),('Z',-s*ein)]}
def leg(s,thigh,knee,out=0):
    n='Left' if s>0 else 'Right'
    return {n+'UpperLeg':[('X',-thigh),('Z',s*out)],n+'LowerLeg':[('X',knee)]}
POSES=dict(
 clerk={**arm(1,64,22,42,18),**arm(-1,64,22,42,18),'Chest':[('X',7)],'Head':[('X',4),('Z',8)]},
 stand={**arm(1,76,4,14),**arm(-1,76,-4,10),'Head':[('Z',-14)],'Spine':[('Z',5)]},
 phone={**arm(1,76,2,12),**arm(-1,68,34,96,22),'Head':[('X',20),('Z',10)]},
 browse={**arm(1,76,0,12),**arm(-1,58,64,34,6),'Head':[('Z',12)],'Spine':[('Z',-8)]},
 sit={**arm(1,66,40,58,24),**arm(-1,66,34,74,24),'Spine':[('X',12)],'Head':[('X',-4),('Z',16)],**leg(1,92,88,9),**leg(-1,86,80,10)},
 sofa={**arm(1,60,26,46,14),**arm(-1,72,28,58,22),'Spine':[('X',-10)],'Head':[('X',8)],**leg(1,96,84,8),**leg(-1,92,76,12)},
)
def load(body,pose,top,bottom,shoes,hair='Original',extra=()):
    with bpy.data.libraries.load(str(WARD/(body+'Fits.blend'))) as (a,b): b.objects=list(a.objects)
    obs=[o for o in b.objects if o]; byname={o.name.split('.')[0]:o for o in obs}
    for o in obs: bpy.context.scene.collection.objects.link(o)
    rig=next(o for o in obs if o.type=='ARMATURE'); rig.animation_data_clear(); rig.data.pose_position='POSE'
    pb=rig.pose.bones
    for q in pb: q.matrix_basis=Matrix()
    bpy.context.view_layer.update()
    order=[q.name for q in pb]
    for n in sorted(POSES[pose],key=order.index):
        q=pb.get(n)
        if q is None: print('no bone',n); continue
        for ax,d in POSES[pose][n]:
            W=rig.matrix_world@q.matrix; at=W.translation.copy(); R=Matrix.Translation(at)@Matrix.Rotation(math.radians(d),4,ax)@Matrix.Translation(-at)
            q.matrix=rig.matrix_world.inverted()@R@W; bpy.context.view_layer.update()
    for q in pb:                                          # hands half closed
        if any(k in q.name for k in ('Index','Middle','Ring','Little')) and not q.name.endswith('End'):
            s=1 if q.name.startswith('Left') else -1; hand=pb['LeftHand' if s>0 else 'RightHand']; across=(rig.matrix_world@pb[('Left' if s>0 else 'Right')+'IndexProximal'].matrix).translation-(rig.matrix_world@pb[('Left' if s>0 else 'Right')+'LittleProximal'].matrix).translation
            W=rig.matrix_world@q.matrix; at=W.translation.copy(); q.matrix=rig.matrix_world.inverted()@Matrix.Translation(at)@Matrix.Rotation(math.radians(-24)*s,4,across.normalized())@Matrix.Translation(-at)@W; bpy.context.view_layer.update()
    dg=bpy.context.evaluated_depsgraph_get(); made=[]
    for n in ('Skin',hair,'Top%d'%top,'Bottom%d'%bottom,'Shoes%d'%shoes,*extra):
        o=byname.get(n)
        if o is None: print(body,'has no',n); continue
        o.hide_viewport=o.hide_render=False
        try: o.hide_set(False)
        except RuntimeError: pass
        bpy.context.view_layer.update(); dg=bpy.context.evaluated_depsgraph_get()
        me=bpy.data.meshes.new_from_object(o.evaluated_get(dg),depsgraph=dg); me.transform(o.matrix_world); q=bpy.data.objects.new(n+'_posed',me); bpy.context.scene.collection.objects.link(q); made.append(q)
    for o in obs: bpy.data.objects.remove(o,do_unlink=True)
    k={'Denim':1.83,'Bomber':1.90}.get(body,1)              # two of the sources are stored at half size
    for q in made: q.data.transform(Matrix.Scale(k,4))
    lo=min(v.co.z for q in made for v in q.data.vertices)
    for q in made:
        if pose not in ('sit','sofa'): q.data.transform(Matrix.Translation((0,0,-lo)))
    return made
def bake(name,made,budget):
    pos=[];tri=[];col=[];total=sum(len(q.data.polygons) for q in made)
    for q in made:
        me=q.data; img=next((n.image for m in me.materials if m and m.node_tree for n in m.node_tree.nodes if n.type=='TEX_IMAGE' and n.image and n.image.colorspace_settings.name!='Non-Color'),None)
        bpy.context.view_layer.objects.active=q; d=q.modifiers.new('d','DECIMATE'); d.ratio=min(1,budget*(1.5 if q.name[:4] in ('Skin','Orig') else .8)/max(1,total*2)); dg=bpy.context.evaluated_depsgraph_get()
        q.update_tag(); bpy.context.view_layer.update(); lo=bpy.data.meshes.new_from_object(q.evaluated_get(bpy.context.evaluated_depsgraph_get())); lo.calc_loop_triangles()
        if img: w,h=img.size; a=np.empty(w*h*4,np.float32); img.pixels.foreach_get(a); k=8; a=a.reshape(h,w,4)[:h//k*k,:w//k*k,:3].reshape(h//k,k,w//k,k,3).mean((1,3))
        uv=lo.uv_layers.active.data if lo.uv_layers else None; base=len(pos); pos+=[v.co.copy() for v in lo.vertices]
        for t in lo.loop_triangles:
            c=(.5,.4,.3)
            if img and uv:
                s=[uv[l].uv for l in t.loops]; s.append((s[0]+s[1]+s[2])/3); c=np.mean([a[int((p.y%1)*a.shape[0])%a.shape[0],int((p.x%1)*a.shape[1])%a.shape[1]] for p in s],0)
            tri.append([base+i for i in t.vertices]); col.append(tuple(float(min(1,x*1.12)) for x in c))
    p=Prop(name); p.tone=.03; p.slots.append('Painted'); vs=[p.bm.verts.new(v) for v in pos]
    for t,c in zip(tri,col):
        try: f=p.bm.faces.new([vs[i] for i in t])
        except ValueError: continue
        f.smooth=False
        for l in f.loops: l[p.lay]=(*c,0)
    for q in made: bpy.data.objects.remove(q,do_unlink=True)
    p.done('Painted')
CAST=[('ClerkA','Regular','clerk',3,3,3,'Original'),('ClerkB','Denim','clerk',2,1,1,'Original'),('ClerkC','Bomber','clerk',0,2,2,'Original'),
 ('StandA','Denim','stand',1,2,1,'Original'),('StandB','Regular','phone',1,0,0,'Ponytail'),('BrowseA','Bomber','browse',2,1,2,'Original'),('BrowseB','Regular','browse',0,1,1,'Knot'),
 ('SitA','Denim','sit',1,1,1,'Original'),('SitB','Bomber','sit',2,2,2,'Original'),('SitC','Regular','sit',2,1,2,'Curls')]
if __name__=='__main__':
    start()
    for n,b,p_,t,bo,s,h in CAST: bake('R_P'+n,load(b,p_,t,bo,s,h),3000)
