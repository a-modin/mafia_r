"""Workbench review in context. No camera, world or stage changes to authoring files."""
import bpy,sys
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
for f in ['exterior','body','cabin','gear']:
    if (out/(f+'.blend')).is_file():
        with bpy.data.libraries.load(str(out/(f+'.blend'))) as (src,lib):
            lib.objects=src.objects[:]
        for o in lib.objects:
            if o.type=='MESH':sc.collection.objects.link(o)
bpy.ops.object.camera_add()
cam=sc.camera=bpy.context.object
sc.render.engine='BLENDER_WORKBENCH'
sc.render.resolution_percentage=100
sc.render.resolution_x=1024;sc.render.resolution_y=640
sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.19,.215,.24)
sh=sc.display.shading
sh.light='STUDIO';sh.color_type='MATERIAL';sh.show_cavity=True;sh.cavity_type='BOTH'
sh.curvature_ridge_factor=1.5;sh.curvature_valley_factor=1.7
sc.display.render_aa='8'
sc.view_settings.view_transform='AgX'
def shot(name,p,t=(0,0,.92),lens=57):
    cam.location=p
    cam.rotation_euler=(Vector(t)-Vector(p)).to_track_quat('-Z','Y').to_euler()
    cam.data.lens=lens
    sc.render.filepath=str(out/('exterior_'+name+'.png'))
    bpy.ops.render.render(write_still=True)
shot('front',(3.8,-6.715,1.86),(0,0,.68))
shot('rear',(-3.8,7.144,1.99),(0,.2,.77))
shot('frontals',(.55,-5.22,1.06),(0,-2.14,.55))
shot('rearclose',(-.48,5.25,1.09),(0,2.1,.66))
shot('mirror',(2.2,-.18,1.28),(.86,-.57,.96))
shot('emblem',(.73,3.22,.93),(.43,2.14,.79))
# Check trim from all four seating positions against a bright exterior.
sc.world.color=(1,.65,.16)
for obj in sc.objects:
    if obj.name.startswith('Glass_'):obj.hide_render=True
cam.data.clip_start=.012
for s,k in [(1,'L'),(-1,'R')]:
    shot('eye_front_'+k,(.355*s,.06,1.142),(.155*s,-.79,.813),17)
    shot('eye_rear_'+k,(.355*s,.839,1.102),(-.21*s,-.61,.827),15)
    shot('eye_back_'+k,(.355*s,.06,1.142),(-.03*s,1.03,.878),17)
