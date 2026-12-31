"""Review cameras and wire overlay are temporary and stay out of the model."""
from pathlib import Path
import bpy,sys
from mathutils import Vector as V
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Panels'
bpy.ops.wm.open_mainfile(filepath=str(out/'UAZ-31512-UM_Panels_v1.blend'))
sc=bpy.context.scene
parts=list(sc.objects)
sc.render.engine='BLENDER_WORKBENCH'
sc.world=bpy.data.worlds.new('Studio')
sc.world.color=(.064,.082,.108)
sc.view_settings.view_transform='Standard'
sh=sc.display.shading
sh.light='STUDIO'
sh.studio_light='paint.sl'
sh.color_type='OBJECT'
sh.show_cavity=True
sh.cavity_type='BOTH'
sh.show_object_outline=True
sh.show_specular_highlight=True
sh.background_type='WORLD'
sc.render.resolution_percentage=100
cam=bpy.data.cameras.new('Review')
cam.type='ORTHO'
camera=bpy.data.objects.new('Review',cam)
sc.collection.objects.link(camera)
sc.camera=camera
wires=[]
for o in parts:
    cu=bpy.data.curves.new('Edges','CURVE')
    cu.dimensions='3D'
    cu.bevel_depth=.00185
    cu.bevel_resolution=0
    computed=o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    for edge in computed.edges:
        line=cu.splines.new('POLY')
        line.points.add(1)
        for pt,idx in zip(line.points,edge.vertices):pt.co=(*computed.vertices[idx].co,1)
    wire=bpy.data.objects.new('Edges',cu)
    sc.collection.objects.link(wire)
    wire.parent=o
    wire.color=(.003,.009,.013,1)
    wires.append(wire)
def render(name,d,scale,focus=(0,.03,1.25),size=(1600,1000),frame=1):
    for w in wires:w.hide_render='Wire' not in name
    sc.frame_set(frame)
    sc.render.resolution_x,sc.render.resolution_y=size
    cam.ortho_scale=scale
    camera.location=V(focus)+V(d).normalized()*10
    camera.rotation_euler=V(d).to_track_quat('Z','Y').to_euler()
    sc.render.filepath=str(out/(name+'.png'))
    bpy.ops.render.render(write_still=True)
render('Wire',(7,-5,3.65),4.82)
render('SideWire',(1,0,0),4.14,(0,.03,1.235),(1664,850))
render('Solid',(7,-5,3.65),4.82)
render('RearWire',(-6,5,3.25),4.96)
render('Open',(7,-5,4.7),5.48,(0,0,1.28),(1600,1150),81)
render('OpenRear',(-6,5,4.9),5.62,(0,.25,1.26),(1600,1150),81)
if '--all' in sys.argv:
    render('Rear',(-6,5,3.25),4.96)
    render('Profile',(1,0,0),4.14,(0,.03,1.235),(1664,850))
    render('Back',(0,1,0),2.18,(0,1.8,1.24),(1250,1000))
    render('SideGap',(8,-.4,1),2.06,(.78,.205,1.14),(1260,1000))
    render('HoodGap',(5,-8,5.7),2.67,(0,-1.16,1.155),(1440,920))
    render('TailGap',(-2,8,1),1.69,(0,1.78,1.17),(1220,1060))
    render('OpenWire',(7,-5,4.7),5.48,(0,0,1.28),(1600,1150),81)
    for frame in [1,21,41,61,81]:
        render('Front'+str(frame),(6,-6,5.5),5.69,(0,.12,1.21),(1080,800),frame)
        render('Rear'+str(frame),(-5,7,5.9),5.69,(0,.12,1.21),(1080,800),frame)
    sh.light='MATCAP'
    sh.studio_light='reflection_check_horizontal.exr'
    sh.show_cavity=False
    sh.color_type='SINGLE'
    sh.single_color=(.42,.51,.58)
    render('Bands',(7,-5,4),4.95)
    render('BandsRear',(-8,4,2.4),4.65)
