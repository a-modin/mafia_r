"""Reopen the working scene, check the actual evaluated mesh and sweep each hinge."""
import bpy,bmesh,json,sys,itertools,math
from pathlib import Path
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree
from math import degrees,radians

out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Panels'
bpy.ops.wm.open_mainfile(filepath=str(out/'UAZ-31512-UM_Panels_v1.blend'))
sc=bpy.context.scene
objects={o.get('Panel','Body'):o for o in sc.objects}
assert len(objects)==len(sc.objects)==7
sc.frame_set(1)
dg=bpy.context.evaluated_depsgraph_get()
data={}
geom={}
bad=[]
def xyz(v):return tuple(round(a*1000,1) for a in v)
for key,o in objects.items():
    m=o.evaluated_get(dg).data
    geom[key]=([v.co.copy() for v in m.vertices],[tuple(p.vertices) for p in m.polygons])
    b=bmesh.new()
    b.from_mesh(m)
    b.normal_update()
    b.faces.ensure_lookup_table()
    tree=BVHTree.FromBMesh(b)
    hits=[(i,j) for i,j in tree.overlap(tree) if i<j and not set(b.faces[i].verts).intersection(b.faces[j].verts)]
    edges=[e for e in b.edges if e.is_boundary]
    pending=set(edges)
    loops=[]
    while pending:
        e=pending.pop()
        stack=list(e.verts)
        seen=set(stack)
        while stack:
            for edge in stack.pop().link_edges:
                if edge in pending:
                    pending.remove(edge)
                    for v in edge.verts:
                        if v not in seen:seen.add(v);stack.append(v)
        loops.append(len(seen))
    pending=set(b.verts)
    components=0
    while pending:
        components+=1
        stack=[pending.pop()]
        while stack:
            v=stack.pop()
            for e in v.link_edges:
                w=e.other_vert(v)
                if w in pending:pending.remove(w);stack.append(w)
    def twist(f):
        ns=[l.calc_normal() for l in f.loops]
        return max(degrees(a.angle(c,math.pi)) for a in ns for c in ns)
    angles=[(degrees(l.calc_angle()),f.index) for f in b.faces for l in f.loops]
    problems=dict(non_quads=sum(len(f.verts)!=4 for f in b.faces),loose=sum(not v.link_faces for v in b.verts),
        bad_vertices=sum(not v.is_manifold for v in b.verts),bad_edges=sum(not(e.is_boundary or (e.is_manifold and e.is_contiguous)) for e in b.edges),
        duplicates=len(bmesh.ops.find_doubles(b,verts=list(b.verts),dist=.0001)['targetmap']),
        intersections=len(hits),concave=sum(not all(l.is_convex for l in f.loops) for f in b.faces),zero_area=sum(f.calc_area()<1.e-9 for f in b.faces))
    d=data[key]=dict(quads=len(b.faces),triangles=len(m.loop_triangles),vertices=len(b.verts),components=components,
         loops=sorted(loops),litres=round(b.calc_volume(signed=True)*1000,4) if not edges else None,
         angles=[round(min(angles)[0],2),round(max(angles)[0],2)],twist=round(max(map(twist,b.faces)),1),
         errors={k:n for k,n in problems.items() if n})
    print(key,d)
    if d["angles"][0]<30 or d["angles"][1]>150 or d["twist"]>20:bad.append((key,"shape"))
    if d['errors'] or components!=1 or (key=='Body' and (len(loops)!=7 or max(b.faces,key=lambda f:f.calc_center_median().z).normal.z<0)) or (key!='Body' and (loops or d['litres']<=0)):bad.append(key)
    if key!='Body':
        d.update(pivot_mm=xyz(o.location),axis=o['Axis'],opening=o['Open degrees'])
        for f in b.faces:
            if not all(l.is_convex for l in f.loops) or twist(f)>20 or min(degrees(l.calc_angle()) for l in f.loops)<30:
                print('CHECK',key,f.index,round(twist(f),1),[xyz(v.co+o.location) for v in f.verts])
    b.free()

def coords(key,matrix):
    return [matrix@p for p in geom[key][0]]
def tree(key,pts):
    return BVHTree.FromPolygons(pts,geom[key][1])
def pose(key,angle):
    o=objects[key]
    return Matrix.Translation(o.location)@Matrix.Rotation(radians(angle),4,o.get('Axis','Z'))
def face(key,i,angle):return [xyz(pose(key,angle)@geom[key][0][j]) for j in geom[key][1][i]]
fixed=tree('Body',coords('Body',objects['Body'].matrix_world))
moving=[k for k in objects if k!='Body']
trees={}
counts=0
for k in moving:
    o=objects[k]
    sign=1 if o['Open degrees']>0 else -1
    trees[k]={}
    failures=[]
    gap=1
    for i in range(2*abs(o['Open degrees'])+1):
        angle=i*sign/2
        pts=coords(k,pose(k,angle))
        t=tree(k,pts)
        if i%2==0:trees[k][angle]=t
        hits=t.overlap(fixed)
        counts+=1
        if hits:
            if not failures:
                a,b=hits[0]
                print('CONTACT',k,angle,face(k,a,angle),face('Body',b,0))
            failures.append(angle)
        if i<5 or i%10==0:
            samples=pts+[(pts[e.vertices[0]]+pts[e.vertices[1]])*.5 for e in o.data.edges]
            dist=min(fixed.find_nearest(p)[3] for p in samples)
            gap=min(gap,dist)
            if not i:data[k]['closed_min_sample_mm']=round(dist*1000,2)
    if failures:bad.append([k,failures[0],failures[-1]])
    data[k]['motion_min_sample_mm']=round(gap*1000,2)
    print('GAP',k,data[k]['closed_min_sample_mm'],round(gap*1000,2))
for a,b in itertools.combinations(moving,2):
    for (i,t),(j,u) in itertools.product(trees[a].items(),trees[b].items()):
        counts+=1
        if t.overlap(u):
            bad.append([a,i,b,j])
            break
for frame in range(1,82):
    sc.frame_set(frame)
    checks={'Body':fixed}
    for k in moving:
        o=objects[k]
        val=degrees(o.rotation_euler['XYZ'.index(o['Axis'])])
        assert -.001<=val/o['Open degrees']<=1.001
        if frame in (1,41,81):assert abs(val-(frame-1)/80*o['Open degrees'])<.001
        checks[k]=tree(k,coords(k,o.matrix_world))
    for a,b in itertools.combinations(checks,2):
        counts+=1
        if checks[a].overlap(checks[b]):bad.append((a,b,frame))
print('TESTS',counts,'FAIL',bad[:20])
assert not bad
(out/'audit.json').write_text(json.dumps(dict(meshes=data,overlap_tests=counts,frames=81,step_body_deg=.5,step_pairs_deg=1),indent=2))
