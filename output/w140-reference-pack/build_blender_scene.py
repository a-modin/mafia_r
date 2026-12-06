"""Run with Blender --background --factory-startup --python this_file.py."""
import bpy
import math
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parent
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1.0
refs = bpy.data.collections.new('01 REFERENCES | W140 standard | numpad 1 3 7')
scene.collection.children.link(refs)
work = bpy.data.collections.new('02 MODEL HERE')
scene.collection.children.link(work)
cameras = bpy.data.collections.new('03 ORTHOGRAPHIC CAMERAS')
scene.collection.children.link(cameras)

def reference(name, filename, size, rotation, location):
    img = bpy.data.images.load(str(ROOT / filename), check_existing=True)
    img.pack()
    obj = bpy.data.objects.new(name, None)
    refs.objects.link(obj)
    obj.empty_display_type = 'IMAGE'
    obj.data = img
    obj.empty_display_size = size
    obj.empty_image_depth = 'BACK'
    obj.empty_image_side = 'DOUBLE_SIDED'
    obj.show_empty_image_only_axis_aligned = True
    obj.show_empty_image_perspective = False
    obj.color = (1, 1, 1, 0.48)
    obj.rotation_euler = tuple(math.radians(a) for a in rotation)
    obj.location = location
    obj.hide_select = True
    obj['source'] = 'Outlines: 1994 Mercedes-Benz W140 Sedan, CC BY 4.0 as labelled by provider'
    obj['calibration'] = '5.113 x 1.886 x 1.486 m target; scan approximate; -Y forward'
    return obj

reference('SIDE | numpad 3 | 5.113m', 'side.png', 6, (90, 0, 90), (0, 0, .743))
reference('FRONT | numpad 1 | body 1.886m', 'front.png', 3, (90, 0, 0), (0, 0, .743))
reference('TOP | numpad 7 | CUTAWAY, NOT ROOF', 'top-cutaway.png', 6, (0, 0, 90), (0, 0, 0))

def camera(name, location, target, scale):
    data = bpy.data.cameras.new(name)
    data.type = 'ORTHO'
    data.ortho_scale = scale
    obj = bpy.data.objects.new(name, data)
    cameras.objects.link(obj)
    obj.location = location
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat('-Z', 'Y').to_euler()
    obj.hide_set(True)
    return obj

scene.camera = camera('Front', (0, -10, .743), (0, 0, .743), 3)
camera('Right', (10, 0, .743), (0, 0, .743), 6)
camera('Top', (0, 0, 10), (0, 0, 0), 6)
readme = bpy.data.texts.new('START HERE — README')
readme.write((ROOT / 'README.txt').read_text())
for area in bpy.context.screen.areas:
    if area.type == 'VIEW_3D':
        region = area.spaces.active.region_3d
        region.view_rotation = scene.camera.rotation_euler.to_quaternion()
        region.view_perspective = 'ORTHO'
        region.view_location = (0, 0, .743)
        region.view_distance = 4
        area.spaces.active.clip_end = 100
        area.spaces.active.overlay.show_floor = False
# Start modeling in the empty model collection.
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[work.name]
scene['FORWARD'] = '-Y; X width, Z up; road at Z=0'
scene['TARGET DIMENSIONS'] = 'Standard sedan: length 5.113m; body width 1.886m; height target 1.486m; wheelbase 3.040m'
scene['TOPOLOGY'] = 'See topology-guide.png: generated concept only, no validated 3D mesh included.'
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / 'W140-reference-setup.blend'))
assert len([o for o in refs.objects if o.type == 'EMPTY']) == 3
assert all(o.data.packed_file for o in refs.objects)
print('VERIFIED: 3 packed reference images; metric scene; no external image dependency')
