"""Read-only check of the saved UAZ body, including mirrored seam and each opening."""
import bpy, bmesh, json
from pathlib import Path
from mathutils.bvhtree import BVHTree
from mathutils import Vector

directory=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Body_v2'
bpy.ops.wm.open_mainfile(filepath=str(directory/'UAZ-31512-UM_Body_v2.blend'))
assert len(bpy.data.scenes)==len(bpy.data.objects)==1
body=bpy.data.objects[0]
assert body.type=='MESH' and [m.type for m in body.modifiers]==['MIRROR']
assert body.modifiers[0].use_clip and body.modifiers[0].use_mirror_merge
assert body.show_wire and body.show_all_edges
def verify(mesh):
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    assert all(v.link_faces and v.is_manifold for v in bm.verts)
    assert all(e.is_boundary or (e.is_contiguous and e.is_manifold) for e in bm.edges)
    assert all(len(f.verts)==4 and f.calc_area()>1e-8 and all(l.is_convex for l in f.loops) for f in bm.faces)
    assert not bmesh.ops.find_doubles(bm,verts=bm.verts[:],dist=.0001)['targetmap']
    open_edges={e for e in bm.edges if e.is_boundary}
    loops=[]
    while open_edges:
        first=open_edges.pop()
        start,v=first.verts
        ring=[start]
        while v!=start:
            ring.append(v)
            e,=[e for e in v.link_edges if e in open_edges]
            open_edges.remove(e)
            v=e.other_vert(v)
        loops.append(len(ring))
    remaining=set(bm.verts)
    stack=[remaining.pop()]
    while stack:
        for e in stack.pop().link_edges:
            for v in e.verts:
                if v in remaining:
                    remaining.remove(v)
                    stack.append(v)
    assert not remaining
    count=len(bm.faces)
    bmesh.ops.triangulate(bm,faces=list(bm.faces))
    bm.faces.ensure_lookup_table()
    tree=BVHTree.FromBMesh(bm)
    for i,j in tree.overlap(tree):
        if i<j:assert set(bm.faces[i].verts).intersection(bm.faces[j].verts),(i,j)
    bm.free()
    return count,sorted(loops),tree

half,_,_=verify(body.data)
shell=body.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
count,loops,tree=verify(shell)
assert count==2*half
assert loops==[26,27,27,28,28,32,172],loops
for origin,direction,hit in [
        ((0,0,3),(0,0,-1),True), ((2,1.36,1.5),(-1,0,0),True),
        ((-2,1.36,1.5),(1,0,0),True), ((2,.19,1.42),(-1,0,0),True),
        ((0,3,1.45),(0,-1,0),False), ((0,-3,1.44),(0,1,0),False),
        ((2,-.18,1.41),(-1,0,0),False), ((2,.58,1.41),(-1,0,0),False),
        ((2,-1.19,.73),(-1,0,0),False), ((2,1.19,.73),(-1,0,0),False),
        ((0,-1.2,3),(0,0,-1),False)]:
    point,normal,idx,dist=tree.ray_cast(origin,direction)
    assert (point is not None)==hit,(origin,point)
    if hit:assert normal.dot(Vector(direction))<-.9
report=dict(objects=1,half_quads=half,mirrored_quads=count,loops=loops,packed_studio=False,
            raw_and_evaluated_checks='PASS',aperture_and_normal_tests='PASS')
print(report)
(directory/'reopen.json').write_text(json.dumps(report,indent=2))

# Compare evaluated surfaces in their shared metre-based coordinates. Use vertex
# and triangle-centre samples in both directions. No fitting or scale adjustment.
def samples(m):
    m.calc_loop_triangles()
    pts=[v.co.copy() for v in m.vertices]
    pts.extend(sum((pts[i] for i in tri.vertices),Vector())/3 for tri in m.loop_triangles)
    return pts

current=samples(shell)
path=directory.parent/'Body/UAZ-31512-UM_Body_v1.blend'
with bpy.data.libraries.load(str(path), link=False) as (source, dest):
    dest.objects=source.objects[:]
original,=dest.objects
bpy.context.scene.collection.objects.link(original)
bpy.context.view_layer.update()
old=original.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
old_count,old_loops,old_tree=verify(old)
assert old_loops==[38,40,40,43,43,46,224]
assert len(loops)==len(old_loops) and count<old_count
def compare(points,target):
    distances=sorted(target.find_nearest(p)[-1]*1000 for p in points)
    return dict(count=len(points),median_mm=round(distances[len(points)//2],2),
                p95_mm=round(distances[int(len(points)*.95)],2),max_mm=round(distances[-1],2))
metric=dict(original_quads=old_count,quads=count,percent_saved=round(100*(1-count/old_count),2),
            v1_to_v2=compare(samples(old),tree),v2_to_v1=compare(current,old_tree))
print('SURFACE',metric)
(directory/'comparison.json').write_text(json.dumps(metric,indent=2))

# Use the same camera as Profile.png, after checking the actual saved file.
body.hide_render=True
sc=bpy.context.scene
sc.render.engine='BLENDER_WORKBENCH'
sc.world=bpy.data.worlds.new('Review')
sc.world.color=(.064,.082,.108)
sc.view_settings.view_transform='Standard'
sh=sc.display.shading
sh.light='STUDIO'
sh.studio_light='paint.sl'
sh.color_type='OBJECT'
sh.show_cavity=True
sh.cavity_type='BOTH'
sh.show_object_outline=True
sh.show_specular_highlight=True
sh.background_type='WORLD'
sc.render.resolution_percentage=100
sc.render.resolution_x,sc.render.resolution_y=1664,900
cam=bpy.data.cameras.new('Review')
cam.type='ORTHO'
cam.ortho_scale=4.09
camera=bpy.data.objects.new('Review',cam)
sc.collection.objects.link(camera)
sc.camera=camera
d=Vector((1,-.002,.143))
camera.location=Vector((0,.03,1.235))+d.normalized()*10
camera.rotation_euler=d.to_track_quat('Z','Y').to_euler()
cu=bpy.data.curves.new('Edges','CURVE')
cu.dimensions='3D'
cu.bevel_depth=.00185
cu.bevel_resolution=0
old=original.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
for edge in old.edges:
    line=cu.splines.new('POLY')
    line.points.add(1)
    for pt,idx in zip(line.points,edge.vertices):pt.co=(*old.vertices[idx].co,1)
wire=bpy.data.objects.new('Edges',cu)
sc.collection.objects.link(wire)
wire.color=(.003,.009,.013,1)
sc.render.filepath=str(directory/'Profile_v1.png')
bpy.ops.render.render(write_still=True)
