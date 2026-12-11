"""Repair first-UV export ordering without rebaking validated textures."""
import bpy
from pathlib import Path
root=Path(__file__).resolve().parents[2]
out=root/'Artifacts/Substation';asset=root/'Assets/Driving/Models/Substation'
bpy.ops.wm.open_mainfile(filepath=str(out/'Substation.blend'))
body=bpy.data.objects['Substation'];snow=bpy.data.objects['SnowSurface']
names=[u.name for u in body.data.uv_layers]
keep='UVMap.001' if 'UVMap.001' in names else 'UVMap'
for name in names:
 if name!=keep:body.data.uv_layers.remove(body.data.uv_layers[name])
body.data.uv_layers[0].name='UVMap';body.data.uv_layers.active_index=0;body.data.uv_layers[0].active_render=True
assert len(body.data.uv_layers)==1
for mat in body.data.materials:
 for n in mat.node_tree.nodes:
  if n.type=='TEX_IMAGE' and n.image:
   name=Path(n.image.filepath).name
   if name.startswith('TP_'):
    n.image=bpy.data.images.load(str(asset/'Textures'/name),check_existing=False)
    if 'BaseColor' not in name:n.image.colorspace_settings.name='Non-Color'
bpy.ops.object.select_all(action='DESELECT');body.select_set(True);snow.select_set(True);bpy.context.view_layer.objects.active=body
bpy.ops.export_scene.fbx(filepath=str(asset/'Substation.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,add_leaf_bones=False,path_mode='RELATIVE')
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Substation.blend'))
scene=bpy.context.scene;scene.world=bpy.data.worlds.new('Preview world');scene.world.use_nodes=True
scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.6,.65,.72,1);scene.world.node_tree.nodes['Background'].inputs[1].default_value=.7
scene.render.engine='CYCLES';scene.cycles.samples=24
scene.render.resolution_x=1400;scene.render.resolution_y=1000;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX'
bpy.ops.object.light_add(type='AREA',location=(2,-6,9));bpy.context.object.data.energy=1800;bpy.context.object.data.size=7
bpy.ops.object.camera_add();cam=bpy.context.object;scene.camera=cam;cam.data.type='ORTHO';cam.data.ortho_scale=8.8
from mathutils import Vector
for name,p in [('front',(8,-11,6.5)),('rear',(-8,11,5.5))]:
 cam.location=p;cam.rotation_euler=(Vector((0,0,1.3))-cam.location).to_track_quat('-Z','Y').to_euler()
 scene.render.filepath=str(out/(name+'.png'));bpy.ops.render.render(write_still=True)
print('PASS: only baked UVMap retained; FBX re-exported')
