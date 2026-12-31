"""Softbox renders for the editable 968M. Does not export the studio."""
from pathlib import Path
import bpy,sys
from mathutils import Vector
from math import radians
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.open_mainfile(filepath=str(out/'ZAZ968M.blend'))
scene=bpy.context.scene
scene.render.engine='CYCLES'
scene.cycles.samples=24
scene.cycles.use_denoising=True
scene.cycles.max_bounces=6
scene.render.resolution_x=1440
scene.render.resolution_y=900
scene.render.resolution_percentage=100
scene.world=bpy.data.worlds.new("Soft silver")
scene.world.color=(.38,.42,.49)
scene.view_settings.view_transform="AgX"
scene.view_settings.look="AgX - Medium High Contrast"
def pbr(m):
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    if not p:return
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Metallic'].default_value=m.metallic
    p.inputs['Roughness'].default_value=m.roughness
    if m.name=='Paint':
        p.inputs['Coat Weight'].default_value=.48
        p.inputs['Coat Roughness'].default_value=.155
    if m.name=='Glass':
        p.inputs['Alpha'].default_value=.24
        p.inputs['Roughness'].default_value=.13
        p.inputs['Metallic'].default_value=.64
        p.inputs['Base Color'].default_value=(.24,.32,.38,1)
for m in bpy.data.materials:
    if m.name in ['Paint','Glass'] or not m.use_nodes:pbr(m)
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.0005))
m=bpy.data.materials.new('Slate')
m.diffuse_color=(.083,.113,.144,1);m.roughness=.74;pbr(m)
bpy.context.object.data.materials.append(m)
def light(pos,w,h,energy,tint):
    bpy.ops.object.light_add(type='AREA',location=pos)
    lamp=bpy.context.object
    lamp.data.energy=energy;lamp.data.shape='RECTANGLE';lamp.data.size=w;lamp.data.size_y=h
    lamp.data.color=tint
    lamp.rotation_euler=(Vector((0,0,.7))-lamp.location).to_track_quat('-Z','Y').to_euler()
light((3,-3.3,5.5),4.6,2.4,400,(1,.91,.80))
light((-3.9,.55,3.8),5.4,1.3,570,(.76,.86,1))
light((.9,5,4),3.7,1.3,625,(1,.935,.82))
light((5,.8,1.67),3.2,.7,135,(.76,.86,1))
light((-1,-4,.78),2,.5,90,(.85,.89,1))
bpy.ops.object.camera_add()
cam=scene.camera=bpy.context.object
cam.data.clip_start=.01
def shot(tag,where,target,lens):
    cam.location=where;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.lens=lens
    scene.render.filepath=str(out/(tag+'.png'));bpy.ops.render.render(write_still=True)
shot('Studio',(4.42,-5.58,2.16),(0,0,.65),54)
shot('StudioRear',(-4.37,5.92,2.27),(0,.14,.65),55)
for key,t in [('Door_Front_L',-58),('Hood',-62),('Trunk',65)]:scene.objects[key].rotation_euler[2 if key.startswith('Door') else 0]=radians(t)
shot('StudioOpen',(5.92,-3.68,3.42),(0,0,.765),51)
