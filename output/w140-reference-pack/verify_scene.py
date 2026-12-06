import bpy
import json
from pathlib import Path
from mathutils import Vector

root = Path(__file__).resolve().parent
bpy.ops.wm.open_mainfile(filepath=str(root / 'W140-reference-setup.blend'))
refs = [o for o in bpy.data.objects if o.type == 'EMPTY' and o.empty_display_type == 'IMAGE']
assert len(refs) == 3, len(refs)
assert bpy.context.scene.unit_settings.system == 'METRIC'
report = []
for obj in refs:
    assert obj.data.packed_file is not None
    assert obj.hide_select
    assert obj.show_empty_image_only_axis_aligned
    width, height = obj.data.size
    assert (width, height) in [(3072, 1024), (1536, 1024), (3072, 1536)]
    u = obj.matrix_world.to_3x3() @ Vector((1, 0, 0))
    v = obj.matrix_world.to_3x3() @ Vector((0, 1, 0))
    if obj.name.startswith('SIDE'):
        assert u.dot(Vector((0, 1, 0))) > .999 and v.z > .999
    if obj.name.startswith('FRONT'):
        assert u.x > .999 and v.z > .999
    if obj.name.startswith('TOP'):
        assert u.y > .999 and v.x < -.999
    report.append({'name': obj.name, 'image_size': list(obj.data.size), 'packed': True, 'display_size_m': obj.empty_display_size})
out = {'result': 'PASS', 'blender': bpy.app.version_string, 'references': report, 'scene_units': 'metres', 'mesh_count': len([o for o in bpy.data.objects if o.type == 'MESH'])}
(root / 'verification.json').write_text(json.dumps(out, ensure_ascii=False, indent=2) + '\n')
print(json.dumps(out, ensure_ascii=False))
