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
for file in ('body','cabin','exterior'):
    with bpy.data.libraries.load(str(out/(file+'.blend'))) as (src,lib):
        lib.objects=src.objects[:]
    for o in lib.objects:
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

fixed={key:tree(o) for key,o in cabin.items() if not key.startswith('DoorCard')}
for name,axis,angle in [('Door_Front_L','Z',-58),('Door_Front_R','Z',58),('Hood','X',-62),('Trunk','X',65)]:
    o=parts[name]
    extra=parts['DoorCard_'+name[-1]] if axis=='Z' else parts[name+'_Fittings']
    objects=[o,extra]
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
                        print('  ',key, 'at',d,'deg',len(intersections))
                        for a,i in intersections[:5]:
                            print('   ',tuple(round(c*1000,1) for c in m@obj.data.polygons[a].center),tuple(round(c*1000,1) for c in cabin[key].matrix_world@cabin[key].data.polygons[i].center))
        print(obj.name,{k:(min(v),max(v)) for k,v in hits.items()})
        result['sweep_'+obj.name]=hits
with bpy.data.libraries.load(str(out/'optics.blend')) as (src,lib):
    lib.objects=[name for name in src.objects if name.startswith('Tire_')]
for o in lib.objects:
    sc.collection.objects.link(o)
bpy.context.view_layer.update()
for tire in lib.objects:
    hits=[]
    for steering in (range(-32,33,4) if tire.name.startswith('Tire_F') else [0]):
        for travel in range(-50,61,10):
            m=Matrix.Translation((0,0,.001*travel))@tire.matrix_world@Matrix.Rotation(radians(steering),4,'Z')
            t=tree(tire,m)
            for key,other in fixed.items():
                overlap=t.overlap(other)
                if overlap:
                    hits.append((steering,travel,key))
                    if steering in (0,-32,32) and travel==0 and tire.name.endswith('L'):
                        print(tire.name,steering,key,len(overlap))
                        for a,i in overlap[:5]:
                            print('   ',tuple(round(c*1000,1) for c in m@tire.data.polygons[a].center),tuple(round(c*1000,1) for c in cabin[key].matrix_world@cabin[key].data.polygons[i].center))
    result['well_'+tire.name]=hits
    print(tire.name,'well contacts',len(hits),hits[:5])
(out/'CabinCheck.json').write_text(json.dumps(result,indent=2))
if '--review' in sys.argv:
    for o in sc.objects:
        if o.name.startswith('Glass_'):o.hide_render=True
    sc.render.engine='CYCLES'
    sc.cycles.samples=6
    sc.render.resolution_percentage=100
    sc.render.resolution_x=968;sc.render.resolution_y=592
    sc.render.image_settings.file_format='PNG'
    sc.world=bpy.data.worlds.new('Studio');sc.world.color=(1.58,2.1,2.9)
    sc.view_settings.view_transform='AgX'
    sc.view_settings.look='AgX - Medium High Contrast'
    bpy.ops.object.camera_add()
    cam=sc.camera=bpy.context.object
    cam.data.clip_start=.01
    def photo(name,where,target,lens):
        cam.location=where
        cam.rotation_euler=(V(target)-V(where)).to_track_quat('-Z','Y').to_euler()
        cam.data.lens=lens
        sc.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)
    photo('DriverEye',(.315,.134,1.205),(.234,-.483,.902),19)
    photo('PassengerEye',(-.315,.134,1.205),(.349,.036,.884),18)
    photo('BenchEye',(-.235,.717,1.2),(.215,-.39,.908),19)
    photo('RearShelf',(.315,.142,1.199),(-.082,.854,.800),18)
    parts['Hood'].rotation_euler.x=radians(-62)
    parts['Trunk'].rotation_euler.x=radians(65)
    parts['Hood_Fittings'].hide_render=True;parts['Trunk_Fittings'].hide_render=True
    photo('MotorBay',(0,2.609,1.73),(0,1.51,.624),38)
    photo('BootBay',(-.284,-2.163,1.714),(0,-1.183,.568),34)
