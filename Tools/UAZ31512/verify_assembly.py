"""Measure evaluated geometry in the saved file. Test rigid assemblies in world space."""
import bpy,bmesh,json,sys,itertools,math
from pathlib import Path
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree
from math import degrees,radians
from collections import Counter,defaultdict
full='--full' in sys.argv
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512'/('Assembly' if full else 'Exterior')
bpy.ops.wm.open_mainfile(filepath=str(out/('UAZ-31512-UM_1996.blend' if full else 'Exterior.blend')))
sc=bpy.context.scene
sc.frame_set(1)
dg=bpy.context.evaluated_depsgraph_get()
data={}
geom={}
bad=[]
parts={}
group={}
def xyz(v):return tuple(round(a*1000,1) for a in v)
for o in sc.objects:
    key=o.name
    assert o.type=='MESH' and min(o.scale)>0
    a=o
    while a.parent:a=a.parent
    group[key]=a.get('Panel','Body')
    if a.get('Panel'):parts[group[key]]=a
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
    geom[key]=([o.matrix_world@v for v in geom[key][0]],geom[key][1])
    d['group']=group[key]
    if d['errors'] or (not edges and d['litres']<0) or (edges and o.get('Function')=='Lens'):
        print('ERROR',key,d)
        bad.append(key)
    if d['angles'][0]<10 or d['angles'][1]>172 or d['twist']>45:print('SHAPE',key,d['angles'],d['twist'])
    b.free()
print('GEOM',len(data),'objects',sum(d['quads'] for d in data.values()),'faces',sum(d['triangles'] for d in data.values()),'triangles')
print('TOTALS',[(col.name,len(col.all_objects),sum(data[o.name]['quads'] for o in col.all_objects)) for col in sc.collection.children])
def combined(keys):
    pts=[];fs=[];names=[]
    for k in keys:
        v,f=geom[k]
        base=len(pts)
        pts+=v
        fs.extend([tuple(i+base for i in row) for row in f])
        names+=[k]*len(f)
    return pts,fs,names
meshes={p:combined([k for k in geom if group[k]==p]) for p in set(group.values())}
allpts=[p for v,f in geom.values() for p in v]
bounds=[[round(min(p[i] for p in allpts)*1000,1),round(max(p[i] for p in allpts)*1000,1)] for i in range(3)]
print('EXTENT',bounds)
def pose(k,angle):
    if k=='Body':return Matrix.Identity(4)
    o=parts[k]
    return Matrix.Translation(o.location)@Matrix.Rotation(radians(angle),4,o['Axis'])@Matrix.Translation(-o.location)
def tree(k,d):
    tr=pose(k,d)
    pts,fs,keys=meshes[k]
    return BVHTree.FromPolygons([tr@v for v in pts],fs)
fixed=tree('Body',0)
conflicts={}
count=0
def check(k,t,j,u,a,c):
    global count
    count+=1
    for i,b in t.overlap(u):
        key=meshes[k][2][i]+' × '+meshes[j][2][b]
        if key not in conflicts:
            conflicts[key]=[(a,c),(a,c)]
            if 'Капот ×' in key:print('DIAG',key,[xyz(meshes[k][0][p]) for p in meshes[k][1][i]],[xyz(meshes[j][0][p]) for p in meshes[j][1][b]])
        conflicts[key][-1]=(a,c)
trees={}
step=1 if '--quick' not in sys.argv else 5
for k,o in parts.items():
    trees[k]={}
    deg=o['Open degrees']
    for i in list(range(0,abs(deg),step))+[abs(deg)]:
        a=i if deg>0 else -i
        t=tree(k,a)
        check(k,t,'Body',fixed,a,0)
        if i%5==0 or i==abs(deg):trees[k][a]=t
for k,j in itertools.combinations(parts,2):
    for (a,t),(b,u) in itertools.product(trees[k].items(),trees[j].items()):check(k,t,j,u,a,b)
if '--quick' not in sys.argv:
    for frame in range(1,82):
        sc.frame_set(frame)
        ts={}
        for k,o in parts.items():
            val=degrees(o.rotation_euler['XYZ'.index(o['Axis'])])
            if frame in [1,41,81]:assert abs(val-o['Open degrees']*(frame-1)/80)<.01
            t=tree(k,val)
            ts[k]=t
            check(k,t,'Body',fixed,val,0)
        for k,j in itertools.combinations(parts,2):check(k,ts[k],j,ts[j],frame,frame)
for k,c in sorted(conflicts.items()):print('HIT',k,c)
print('RESULT',count,'tests',len(bad),'geometry alerts',len(conflicts),'contacts')
(out/'audit.json').write_text(json.dumps(dict(bounds=bounds,geometry=data,errors=bad,tests=count,step=step,contacts=conflicts),ensure_ascii=False,indent=2))
