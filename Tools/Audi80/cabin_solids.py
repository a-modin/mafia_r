"""Check each connected shell independently for inverted volume and
non-adjacent self intersections. Each JSON row lists the shell count and
the two error lists. Overlaps between separate fitted components are allowed.
"""
import bpy,bmesh,json
from mathutils.bvhtree import BVHTree
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/Audi80'
bpy.ops.wm.open_mainfile(filepath=str(out/'cabin.blend'))
with bpy.data.libraries.load(str(out/'exterior.blend')) as (src,lib):
    lib.objects=src.objects[:]
for o in lib.objects:
    if o.type=='MESH':bpy.context.scene.collection.objects.link(o)
allresults={}
for o in bpy.context.scene.objects:
    bm=bmesh.new();bm.from_mesh(o.data);bm.normal_update()
    bm.faces.ensure_lookup_table()
    bad,ints,shells = [],[],0
    visited=set()
    for f in bm.faces:
        if f.index in visited:continue
        queue=[f];shells+=1;verts=set();fs=[]
        while queue:
            face=queue.pop()
            if face.index in visited:continue
            visited.add(face.index);verts.update(face.verts);fs.append(face)
            queue.extend(g for e in face.edges for g in e.link_faces if g.index not in visited)
        vi={v:i for i,v in enumerate(verts)};v=[i.co for i in verts]
        polys=[[vi[x] for x in f.verts] for f in fs]
        vol=0
        for row in polys:
            for a,b in zip(row[1:],row[2:]):
                vol+=(v[a]-v[0]).cross(v[b]-v[0]).dot(v[row[0]]-v[0])/6
        if vol<=0:bad.append([fs[0].index,vol])
        tree=BVHTree.FromPolygons(v,polys)
        for i,j in tree.overlap(tree):
            if i>=j or set(polys[i])&set(polys[j]):continue
            ints.append((fs[i].index,fs[j].index,list(fs[i].calc_center_median()+o.location)))
    bm.free()
    allresults[o.name]=[shells,bad,ints]
    if bad or ints:print(o.name,shells,len(bad),len(ints),bad[:3],ints[:5])
(out/'cabinSolids.json').write_text(json.dumps(allresults,indent=2))
assert all(not bad and not ints for _,bad,ints in allresults.values()), 'Invalid cabin solids'
