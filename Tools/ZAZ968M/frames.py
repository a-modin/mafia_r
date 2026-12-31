"""Workbench captures. May also run independently on the assembled file."""
import bpy,sys
from math import radians
from mathutils import Vector
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
if 'parts' not in globals():
    bpy.ops.wm.open_mainfile(filepath=str(out/'ZAZ968M.blend'))
    scene=bpy.context.scene
    parts={o.name:o for o in scene.objects if o.type=='MESH'}

def camera(pos,at=(0,0,.695),lens=56):
    cam.location=pos;cam.rotation_euler=(Vector(at)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
    cam.data.lens=lens
bpy.ops.object.camera_add();cam=scene.camera=bpy.context.object
cam.data.clip_start=.01
scene.render.engine='BLENDER_WORKBENCH'
scene.render.resolution_percentage=100
scene.render.resolution_x=1120;scene.render.resolution_y=680
scene.render.film_transparent=False
scene.world=bpy.data.worlds.new('Studio');scene.world.color=(.12,.14,.17)
sh=scene.display.shading
sh.light='STUDIO';sh.color_type='MATERIAL';sh.show_cavity=True;sh.cavity_type='BOTH'
sh.curvature_ridge_factor=1.35;sh.curvature_valley_factor=1.4
scene.display.render_aa='8'
scene.view_settings.view_transform='AgX'
def shot(name,pos,at=(0,0,.695),lens=56):
    camera(pos,at,lens)
    scene.render.filepath=str(out/(name+'.png'));bpy.ops.render.render(write_still=True)
shot('Front',(4,-5.7,2.38))
shot('Rear',(-4.2,5.75,2.48))
cam.data.type='ORTHO';cam.data.ortho_scale=4.25
shot('Profile',(6,0,.695))
sh.light='MATCAP';sh.studio_light='metal_shiny.exr'
shot('Matcap',(4,-5.8,2.32))
sh.light='STUDIO'
# Viewport overlays are absent from background renders. Use temporary wire
# copies only after export and remove them before rendering the open panels.
sh.color_type='OBJECT'
wires=[]
for o in parts.values():
    wire=o.copy()
    scene.collection.objects.link(wire)
    wire.color=(.003,.006,.008,1)
    o.color=(.63,.69,.74,1)
    mod=wire.modifiers.new('Topology','WIREFRAME')
    mod.thickness=.0032
    mod.use_boundary=True
    mod.use_even_offset=False
    mod.offset=.7
    wires.append(wire)
scene.render.resolution_percentage=180
shot('Wire',(4,-5.8,2.32))
for wire in wires:bpy.data.objects.remove(wire,do_unlink=True)
scene.render.resolution_percentage=100
sh.color_type='MATERIAL'
cam.data.type='PERSP'
for name,angle in [('Door_Front_L',-58),('Door_Front_R',58),('Hood',-62),('Trunk',65)]:
    o=parts[name];o.rotation_euler[2 if 'Door' in name else 0]=radians(angle)
shot('Open',(5.8,-5.8,3.8),(0,0,.77),51)
shot('Motor',(.55,3.2,1.94),(0,1.56,.68),47)
shot('Luggage',(-.41,-3.1,2.13),(0,-1.22,.65),47)
shot('Cabin',(1.72,.71,1.24),(-.03,-.21,.775),37)
