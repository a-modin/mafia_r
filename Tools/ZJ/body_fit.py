"""Look for leaks between pillars, roof and panels with a high-contrast background."""
import bpy,sys
from mathutils import Vector
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
for f in ['exterior','body','gear','cabin']:
    with bpy.data.libraries.load(str(out/(f+'.blend'))) as (src,lib):
        lib.objects=src.objects[:]
    for o in lib.objects:
        if o.type=='MESH' and not o.name.startswith('Glass_'):sc.collection.objects.link(o)
bpy.context.view_layer.update()
bpy.ops.object.camera_add()
cam=sc.camera=bpy.context.object
cam.data.clip_start=.01
sc.render.engine='BLENDER_WORKBENCH'
sc.render.resolution_percentage=100
sc.render.resolution_x=1160;sc.render.resolution_y=664
sc.display.shading.color_type='MATERIAL'
sc.display.shading.show_backface_culling=True
sc.display.shading.color_type='MATERIAL'
sc.display.shading.show_cavity=True
sc.display.shading.background_type='WORLD'
sc.display.render_aa='8'
sc.world=bpy.data.worlds.new('Studio');sc.world.color=(2,.04,.65)
def shot(name,pos,at=(0,0,.91),lens=56):
    cam.location=pos;cam.rotation_euler=(Vector(at)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
    cam.data.lens=lens
    sc.render.filepath=str(out/('body_fit_'+name+'.png'));bpy.ops.render.render(write_still=True)
shot('front',(4.76,-6.14,2.4))
shot('rear',(-4.76,6.14,2.4))
shot('windshield',(.406,.128,1.309),(.177,-1,.993),19)
shot('insideRear',(.056,.076,1.28),(.06,1.84,1.26),18)
shot('insideSide',(-.34,.04,1.257),(.958,.05,1.037),15)
shot('top',(1.86,-2.61,2.06),(.17,-.55,1.223),54)
