import bpy
import json
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'output/kiosk-refinement'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(OUT / 'source/soviet_grocery_kiosk_3d_model.fbx'))
objects = [o for o in bpy.context.scene.objects if o.type == 'MESH']
report = []
for o in objects:
    corners = [o.matrix_world @ Vector(v) for v in o.bound_box]
    report.append(dict(name=o.name, vertices=len(o.data.vertices), faces=len(o.data.polygons),
        bounds=[[min(v[i] for v in corners), max(v[i] for v in corners)] for i in range(3)],
        materials=[m.name for m in o.data.materials]))
print('MODEL_REPORT', json.dumps(report))
for im in bpy.data.images:
    print('IMAGE', im.name, im.filepath, tuple(im.size))
    if im.source == 'FILE':
        im.filepath = str(OUT / 'source/soviet_grocery_kiosk_3d_model.fbm/soviet_grocery_kiosk_3d_model_basecolor.jpg')
        im.reload()
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 12
scene.render.resolution_x = 1000
scene.render.resolution_y = 850
scene.render.resolution_percentage = 100
scene.world = bpy.data.worlds.new('Studio')
scene.world.use_nodes = True
scene.world.node_tree.nodes['Background'].inputs[0].default_value = (.65,.65,.65,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value = .8
scene.view_settings.view_transform = 'Standard'
corners = [o.matrix_world @ Vector(v) for o in objects for v in o.bound_box]
center = Vector([(min(v[i] for v in corners)+max(v[i] for v in corners))/2 for i in range(3)])
extent=max(max(v[i] for v in corners)-min(v[i] for v in corners) for i in range(3))
camdata=bpy.data.cameras.new('Camera');cam=bpy.data.objects.new('Camera',camdata);scene.collection.objects.link(cam)
scene.camera=cam;camdata.type='ORTHO';camdata.ortho_scale=extent*1.22
for name,direction in [('minus_y',(0,-3,.4)),('plus_y',(0,3,.4)),('minus_x',(-3,0,.4)),('plus_x',(3,0,.4))]:
    cam.location=center+Vector(direction)*extent
    cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(OUT / ('source_'+name+'.png'))
    bpy.ops.render.render(write_still=True)
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source-inspected.blend'))
