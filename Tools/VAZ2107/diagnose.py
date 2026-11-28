import bpy,bmesh
bpy.ops.wm.open_mainfile(filepath='/Users/andrey/projects/unity test/Artifacts/VAZ2107_New/VAZ2107.blend')
o=bpy.data.objects['Door_Front_L'];bm=bmesh.new();bm.from_mesh(o.data)
for e in bm.edges:
 if len(e.link_faces)>2:print('BAD_EDGE',[(tuple(v.co)) for v in e.verts],len(e.link_faces),[(f.index,len(f.verts),f.calc_area()) for f in e.link_faces])
