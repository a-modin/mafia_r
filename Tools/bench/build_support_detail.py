"""Export selectable casting meshes from the completed bench.

Blender --background --python build_support_detail.py -- BENCH_FBX DETAIL_FBX
"""

import sys

import bpy


source, output = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=source)
casting = bpy.data.objects["Iron_Left"]
right = bpy.data.objects["Iron_Right"]
assert tuple(v.co[:] for v in casting.data.vertices) == tuple(v.co[:] for v in right.data.vertices)
bpy.ops.object.select_all(action="DESELECT")
for percent in (75, 50, 25, 12):
    detail = casting.copy()
    detail.data = casting.data.copy()
    detail.name = detail.data.name = f"BenchIron_{percent:02d}"
    bpy.context.collection.objects.link(detail)
    bpy.context.view_layer.objects.active = detail
    reduction = detail.modifiers.new("Casting detail", "DECIMATE")
    reduction.ratio = percent / 100
    reduction.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=reduction.name)
    detail.select_set(True)
    print(detail.name, len(detail.data.polygons), "triangles")

bpy.ops.export_scene.fbx(filepath=output, use_selection=True, add_leaf_bones=False,
                         path_mode="STRIP", axis_forward="-Z", axis_up="Y")
