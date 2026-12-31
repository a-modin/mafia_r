"""Audit closed solids and moving panel clearance against the current shell."""
from pathlib import Path
from math import radians
import bpy,bmesh,json,sys
from mathutils import Vector as V,Matrix
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
parts={}
for file in ('body','cabin','gear','exterior'):
    with bpy.data.libraries.load(str(out/(file+'.blend'))) as (src,lib):
        lib.objects=src.objects[:]
    for o in lib.objects:
        if file=='gear' and not o.name.startswith('Tire_'):continue
        sc.collection.objects.link(o)
        parts[o.name]=o
    if file=='cabin':cabin={o.name:o for o in lib.objects}
bpy.context.view_layer.update()

def tree(o,m=None):
    if m is None:m=o.matrix_world
    return BVHTree.FromPolygons([m@v.co for v in o.data.vertices],[tuple(f.vertices) for f in o.data.polygons])

result={}
for key,o in cabin.items():
    b=bmesh.new();b.from_mesh(o.data);b.normal_update()
    assert all(e.is_contiguous for e in b.edges)
    assert all(v.link_edges for v in b.verts)
    assert all(f.calc_area()>1e-10 for f in b.faces)
    assert b.calc_volume(signed=True)>0
    result[key]=dict(volume=b.calc_volume(signed=True),triangles=len(o.data.loop_triangles))
    b.free()

cabin["Trim_Fixed"]=parts["Trim_Fixed"]
cabin["Grille"]=parts["Grille"]
fixed={key:tree(o) for key,o in cabin.items() if not key.startswith('DoorCard')}
panels=[('Door_'+a+'_'+s,'Z',-64 if s=='L' else 64) for a in ('Front','Rear') for s in ('L','R')]+[('Hood','X',-65),('Trunk','X',82)]
for name,axis,angle in panels:
    o=parts[name]
    objects=[o]
    if axis=='Z':
        for f in ('DoorCard_','Trim_','Handle_'):objects.append(parts[f+name[5]+name[-1]])
        if name[5]=='F':objects.append(parts['Mirror_'+name[-1]])
    if name=='Trunk':
        objects.extend(parts[k] for k in ['Plate_Frame_Rear','Trunk_Fittings'])
    for obj in objects:
        hits={}
        for d in range(abs(angle)+1):
            rot=Matrix.Rotation(radians(d if angle>0 else -d),4,axis)
            m=o.matrix_world@rot@o.matrix_world.inverted()@obj.matrix_world
            t=tree(obj,m)
            for key,test in fixed.items():
                intersections=t.overlap(test)
                if intersections:
                    hits.setdefault(key,[]).append(d)
                    if len(hits[key])==1:
                        print('  ',key,'at',d,'deg',len(intersections))
                        for a,i in intersections[:5]:
                            print('   ',tuple(round(c*1000,1) for c in m@obj.data.polygons[a].center),tuple(round(c*1000,1) for c in cabin[key].matrix_world@cabin[key].data.polygons[i].center))
        print(obj.name,{k:(min(v),max(v)) for k,v in hits.items()})
        result['sweep_'+obj.name]=hits
for tire in [o for o in sc.objects if o.name.startswith('Tire_')]:
    hits=[]
    for steering in (range(-34,35,2) if tire.name.startswith('Tire_F') else [0]):
        for travel in range(-50,101,10):
            m=Matrix.Translation((0,0,.001*travel))@tire.matrix_world@Matrix.Rotation(radians(steering),4,'Z')
            t=tree(tire,m)
            for key,other in fixed.items():
                overlap=t.overlap(other)
                if overlap:
                    if not hits:
                        for a,i in overlap[:3]:
                            print('   ',tuple(round(c*1000,1) for c in m@tire.data.polygons[a].center),tuple(round(c*1000,1) for c in cabin[key].matrix_world@cabin[key].data.polygons[i].center))
                    hits.append((steering,travel,key))
    result['well_'+tire.name]=hits
    print(tire.name,'well contacts',len(hits),hits[:5])
for obj in [o for o in sc.objects if o.name.startswith("Glass_")]:
    t=tree(obj)
    result['glass_'+obj.name]={}
    for k,item in fixed.items():
        hits=t.overlap(item)
        if hits:
            print(obj.name,'intersects',k,len(hits))
            result['glass_'+obj.name][k]=len(hits)
(out/'cabinCheck.json').write_text(json.dumps(result,indent=2))
assert not any(v for k,v in result.items() if k.startswith(('well_','sweep_','glass_'))), 'Inspect cabinCheck.json for clearance errors'
# Driver sightline sample, gauge faces vs steering wheel.
for eye in [V((.355,.06,1.142)),V((.355,.04,1.113))]:
    for x in [.286,.424]:
        clear=0
        for i in range(-4,5):
            for j in range(-4,5):
                if i*i+j*j>16:continue
                q=V((x+i*.012,-.503,.81+j*.012))
                delta=q-eye
                if fixed['Steering_Wheel'].ray_cast(eye,delta.normalized(),delta.length)[0] is None:clear+=1
        print('Eye',eye,'gauge',x,'clear',clear,'/49')
