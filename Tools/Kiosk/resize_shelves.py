"""Adjust the existing refined model without rebuilding its other geometry."""
import bpy,json,shutil
from pathlib import Path
from mathutils import Vector

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'output/kiosk-refinement'
ASSET=ROOT/'Assets/KioskModel/Refined'
source=OUT/'KioskRefined.blend'
backup=OUT/'KioskRefined-before-shelves30cm.blend'
if not backup.exists():shutil.copy2(source,backup)
bpy.ops.wm.open_mainfile(filepath=str(source))
shelves=[o for o in bpy.data.objects if o.type=='MESH' and o.name.startswith('Shelf_') and not o.name.endswith('FrontLip')]
assert len(shelves)==8
depths={}
for o in shelves:
    points=[o.matrix_world@v.co for v in o.data.vertices]
    front=min(v.y for v in points);rear=max(v.y for v in points)
    old_depth=rear-front
    inv=o.matrix_world.inverted()
    for v,p in zip(o.data.vertices,points):
        p.y=front+(p.y-front)*(.30/old_depth)
        v.co=inv@p
    o.data.update();o['usable_depth_m']=.30
    points=[o.matrix_world@v.co for v in o.data.vertices]
    assert abs(max(v.y for v in points)-min(v.y for v in points)-.30)<1e-6
    depths[o.name]={'old_depth_m':old_depth,'new_depth_m':.30,'front_y':front}

# Keep the rear support uprights immediately behind the new shelf backs.
new_rear=-.311*3.2+.30
for o in bpy.data.objects:
    if '_Upright_' in o.name and o.type=='MESH':
        points=[o.matrix_world@v.co for v in o.data.vertices]
        front=min(v.y for v in points)
        o.location.y+=(new_rear+.002*3.2)-front

bpy.context.view_layer.update()
objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
bpy.ops.object.select_all(action='DESELECT')
for o in objects:o.select_set(True)
bpy.context.view_layer.objects.active=shelves[0]
bpy.ops.export_scene.fbx(filepath=str(ASSET/'KioskRefined.fbx'),use_selection=True,
    object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,
    bake_anim=False,path_mode='COPY',embed_textures=True,add_leaf_bones=False)
bpy.ops.export_scene.gltf(filepath=str(OUT/'KioskRefined.glb'),export_format='GLB',use_selection=True)

scene=bpy.context.scene
cam=scene.camera
old_location=cam.location.copy();old_rotation=cam.rotation_euler.copy();old_scale=cam.data.ortho_scale
cam.location=(3.8,-7,3.0);target=Vector((0,0,1.18))
cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.ortho_scale=4.3
scene.render.filepath=str(OUT/'KioskRefined_Preview.png')
bpy.ops.render.render(write_still=True)
cam.location=old_location;cam.rotation_euler=old_rotation;cam.data.ortho_scale=old_scale
bpy.ops.wm.save_as_mainfile(filepath=str(source))
(OUT/'shelves30cm-verification.json').write_text(json.dumps(depths,indent=2))
report_path=OUT/'verification.json'
report=json.loads(report_path.read_text());report['shelf_depth_m']=.30
report_path.write_text(json.dumps(report,indent=2))
print('SHELVES_UPDATED',json.dumps(depths),flush=True)
