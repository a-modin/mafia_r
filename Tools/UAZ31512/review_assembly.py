"""Review cameras and wire overlay are temporary and stay out of the model."""
from pathlib import Path
import bpy,sys
from mathutils import Vector as V
full='--full' in sys.argv
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512'/('Assembly' if full else 'Exterior')
bpy.ops.wm.open_mainfile(filepath=str(out/('UAZ-31512-UM_1996.blend' if full else 'Exterior.blend')))
sc=bpy.context.scene
parts=list(sc.objects)
sc.render.engine='BLENDER_WORKBENCH'
sc.world=bpy.data.worlds.new('Studio')
sc.world.color=(.064,.082,.108)
sc.view_settings.view_transform='Standard'
sh=sc.display.shading
sh.light='STUDIO'
sh.studio_light='paint.sl'
sh.color_type='TEXTURE'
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
    if o.type!='MESH' or '--quick' in sys.argv:continue
    cu=bpy.data.curves.new('Edges','CURVE')
    cu.dimensions='3D'
    cu.bevel_depth=.00125
    cu.bevel_resolution=0
    computed=o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    for edge in computed.edges:
        line=cu.splines.new('POLY')
        line.points.add(1)
        for pt,idx in zip(line.points,edge.vertices):pt.co=(*computed.vertices[idx].co,1)
    wire=bpy.data.objects.new('Edges',cu)
    sc.collection.objects.link(wire)
    wire.parent=o
    wire.data.materials.append(bpy.data.materials.get('УМ | Тень'))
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
if full:
    for o in parts:
        if o.get('Glazing'):o.hide_render=True
render('Front',(4,-7,2.4),5.08,(0,.02,1.08))
render('Rear',(-5,7,2.65),5.1,(0,.04,1.08))
render('Grille',(0,-8,.1),2.13,(0,-1.7,.904),(1600,790))
render('Headlamp',(2,-8,2),.78,(.525,-1.78,.876),(1200,910))
render('Tail',(-2,8,.35),2.24,(0,1.76,1.056),(1600,1130))
if '--quick' not in sys.argv:
    render('Wire',(5,-7,3.2),5.2,(0,0,1.1),(1870,1200))
    render('RearWire',(-6,5,3.1),5.25,(0,0,1.1),(1870,1200))
    render('Profile',(1,0,0),4.3,(0,0,1.1),(1892,1034))
    render('Open',(6,-7,4.7),5.63,(0,.12,1.015),(1690,1240),81)
    render('OpenRear',(-6,7,4.7),5.68,(0,.18,1.015),(1690,1240),81)
    render('Mirror',(8,4,1),1.52,(.865,-.36,1.28),(1230,990))
    for o in parts:
        if o.get('Function')=='Lens':o.hide_render=True
    render('BareHeadlamp',(2,-8,2),.78,(.525,-1.78,.876),(1200,910))
    render('BareTail',(-2,8,.35),.773,(-.63,1.84,.805),(1024,944))
