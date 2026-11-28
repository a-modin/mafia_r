"""Run with Blender: validate the actual saved source asset, not build metadata."""
from pathlib import Path
import bpy, math, json

ROOT = Path(__file__).resolve().parents[2]
source = ROOT / 'Artifacts/WinterBirch/WinterBirches.blend'
assert source.exists(), 'Winter birch source asset has not been generated'
bpy.ops.wm.open_mainfile(filepath=str(source))
report = []
for variant in range(3):
    lod_triangles = []
    for lod in range(3):
        objects = [o for o in bpy.data.objects if o.type == 'MESH' and o.name.startswith(f'Birch_{variant}_LOD{lod}_')]
        assert len(objects) == 2, f'Expected bark and snow meshes for variant {variant}, LOD {lod}'
        triangles = 0
        for obj in objects:
            mesh = obj.data
            assert len(mesh.vertices) > 50
            assert all(math.isfinite(c) for v in mesh.vertices for c in v.co)
            mesh.calc_loop_triangles()
            triangles += len(mesh.loop_triangles)
            assert mesh.materials and all(m for m in mesh.materials)
            if obj.name.endswith('_Bark'):
                assert mesh.uv_layers.active, 'Bark texture UVs missing'
                bounds = [v.co.z for v in mesh.vertices]
                assert 7 < max(bounds) - min(bounds) < 11, 'Birch height is not in meters'
        lod_triangles.append(triangles)
    assert lod_triangles[0] < 65000, 'Near LOD too expensive for a residential district'
    assert lod_triangles[0] > lod_triangles[1] > lod_triangles[2], 'LOD meshes must reduce geometry'
    assert lod_triangles[2] < 12000
    assert (ROOT / f'Assets/Driving/Models/WinterBirch/WinterBirch_{variant}.fbx').exists()
    report.append({'variant': variant, 'triangles': lod_triangles})
assert len([o for o in bpy.data.objects if o.type == 'CURVE' and o.name.startswith('SaplingSource')]) == 3
assert (ROOT / 'Assets/Driving/Models/WinterBirch/BirchBark.png').exists()
(ROOT / 'Artifacts/WinterBirch/asset-validation.json').write_text(json.dumps(report, indent=2))
print('PASS: saved Blender asset, 3 Sapling sources, 3 FBXs, bark UVs, snow meshes, dimensions and decreasing LOD budgets.', report)
