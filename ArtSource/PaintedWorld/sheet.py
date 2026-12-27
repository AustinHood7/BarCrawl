"""Contact sheet of painted models by name prefix: run.sh sheet.py R_ cols -> Logs/sheet_<prefix>.png"""
import bpy,sys,pathlib,math
R=pathlib.Path(__file__).resolve().parents[2]; a=sys.argv[sys.argv.index('--')+1:]; pre=a[0]; cols=int(a[1]); yaw=float(a[2]) if len(a)>2 else 25
bpy.ops.wm.read_factory_settings(use_empty=True); fs=sorted((R/'Assets/Resources/CityProps/Painted').glob(pre+'*.fbx')); S=2.7
for i,f in enumerate(fs):
    bpy.ops.import_scene.fbx(filepath=str(f))
    for o in bpy.context.selected_objects: o.rotation_euler=(o.rotation_euler[0],o.rotation_euler[1],o.rotation_euler[2]+math.radians(yaw)); o.location=((i%cols)*S,0,-(i//cols)*S)
rows=(len(fs)+cols-1)//cols; c=bpy.data.cameras.new('c'); co=bpy.data.objects.new('c',c); bpy.context.collection.objects.link(co); c.type='ORTHO'; c.ortho_scale=max(cols*S,rows*S); c.clip_end=500
sc=bpy.context.scene; sc.camera=co; tilt=math.radians(8); co.location=((cols-1)*S/2,-60,-(rows-1)*S/2+1.1+60*math.tan(tilt)); co.rotation_euler=(math.pi/2-tilt,0,0)
sc.render.engine='BLENDER_WORKBENCH'; sh=sc.display.shading; sh.light='STUDIO'; sh.color_type='VERTEX'; sh.show_cavity=True; sh.show_shadows=True
sc.render.resolution_x=1800; sc.render.resolution_y=int(1800*rows/cols); sc.view_settings.view_transform='Standard'; sc.render.filepath=str(R/('Logs/sheet_%s.png'%pre)); bpy.ops.render.render(write_still=True); print([f.stem for f in fs])
