import bpy,sys
from pathlib import Path
from mathutils import Vector as V
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
for f in ['cabin']:
    with bpy.data.libraries.load(str(out/(f+'.blend'))) as (src,lib):
        lib.objects=src.objects[:]
    for o in lib.objects:
        if o.type=='MESH':sc.collection.objects.link(o)
def review():
    sc.render.engine='CYCLES'
    sc.cycles.samples=6
    sc.render.resolution_percentage=100
    sc.render.resolution_x=1152;sc.render.resolution_y=720
    sc.render.image_settings.file_format='PNG'
    sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.56,.60,.69)
    sc.view_settings.view_transform='AgX'
    sc.view_settings.look='AgX - Medium High Contrast'
    def photo(name,where,target,lens):
        bpy.ops.object.camera_add(location=where)
        cam=sc.camera=bpy.context.object
        cam.rotation_euler=(V(target)-V(where)).to_track_quat('-Z','Y').to_euler()
        cam.data.clip_start=.01;cam.data.lens=lens
        sc.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)
    for pos,w in [((1.5,.4,1.8),80),((-1.5,-.4,1.9),70),((0,-2,3.8),110),((0,2,3.8),110)]:
        bpy.ops.object.light_add(type='AREA',location=pos)
        light=bpy.context.object
        light.rotation_euler=(V((0,0,.7))-V(pos)).to_track_quat('-Z','Y').to_euler()
        light.data.energy=w;light.data.shape='DISK';light.data.size=2

    sc.objects['DoorCard_FR'].hide_render=True
    photo('cabinDash',(-.699,.044,1.119),(.138,-.440,.728),26)
    photo('cabinControls',(.355,.06,1.142),(.264,-.48,.802),21)
    photo('cabinSeats',(-1.91,-.76,1.382),(.11,.165,.738),37)
review()
