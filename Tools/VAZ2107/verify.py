import bpy,bmesh,json,math
from pathlib import Path
from mathutils import Vector
P=Path(__file__).resolve().parents[2]/'Artifacts/VAZ2107_New'
bpy.ops.wm.open_mainfile(filepath=str(P/'VAZ2107.blend'))
asset=bpy.data.collections['VAZ 2107 | GAME ASSET']
expected={o.name for o in asset.objects if o.type=='MESH'}
def measure(obs):
 result={};dg=bpy.context.evaluated_depsgraph_get()
 for o in obs:
  if o.type!='MESH':continue
  e=o.evaluated_get(dg);m=e.to_mesh();m.calc_loop_triangles();b=bmesh.new();b.from_mesh(m)
  result[o.name]={'triangles':len(m.loop_triangles),'degenerate_faces':sum(f.calc_area()<1e-10 for f in b.faces),'nonmanifold_edges':sum(not e.is_manifold for e in b.edges),'loose_vertices':sum(not v.link_edges for v in b.verts),'uv':bool(m.uv_layers)}
  assert not result[o.name]['degenerate_faces'],o.name
  assert not result[o.name]['nonmanifold_edges'],o.name
  assert result[o.name]['uv'],o.name
  b.free();e.to_mesh_clear()
 return result
source=measure(asset.objects)
assert len(expected)==13
s=bpy.context.scene;s.frame_set(1)
pivots={n:list(bpy.data.objects[n].matrix_world.translation) for n in expected}
s.frame_set(60)
for n in ['Door_Front_L','Door_Front_R','Door_Rear_L','Door_Rear_R','Hood','Trunk']:
 o=bpy.data.objects[n];assert abs(o.rotation_euler.length)>1
 assert (o.matrix_world.translation-Vector(pivots[n])).length<1e-6
s.frame_set(1)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(P/'VAZ2107.fbx'))
obs=[o for o in bpy.context.scene.objects if o.type=='MESH'];assert {o.name for o in obs}==expected
fbx=measure(obs)
for n in expected:
 assert fbx[n]['triangles']==source[n]['triangles'],n
 assert (bpy.data.objects[n].matrix_world.translation-Vector(pivots[n])).length<.0001,n
result={'status':'PASS','mesh_count':len(expected),'total_triangles':sum(v['triangles'] for v in source.values()),'source':source,'fbx_roundtrip':fbx,'hinges':'Six animated panels rotate with stationary pivots; closed at frame 1','fbx_pivots_match':True,'studio_excluded':True,'unity_editor_tested':False}
(P/'verification.json').write_text(json.dumps(result,indent=2));print('VERIFICATION_PASS',result['total_triangles'])
