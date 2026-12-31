"""Cross-check moving exterior parts against the body and trim via BVH."""
import bpy,sys,json
from math import radians
from pathlib import Path
from mathutils import Vector,Matrix
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
for f in ['exterior','body','gear','cabin']:
    if f=='cabin' and not (out/'cabin.blend').exists():continue
    with bpy.data.libraries.load(str(out/(f+'.blend'))) as (src,lib):
        lib.objects=src.objects[:]
    for o in lib.objects:
        if o.type=='MESH':sc.collection.objects.link(o)
bpy.context.view_layer.update()
objects = {o.name:o for o in sc.objects}
def tree(key,op=None):
    ob=objects[key]
    m=ob.matrix_world if not op else op@ob.matrix_world
    return BVHTree.FromPolygons([m@v.co for v in ob.data.vertices],[tuple(p.vertices) for p in ob.data.polygons])
fixed={name:tree(name) for name in objects}
def sweep(key,axis,angles,moving,stationary,dz=0):
    p=objects[key].location
    by_part={}
    for deg in angles:
        op=Matrix.Translation(p+Vector((0,0,dz)))@Matrix.Rotation(radians(deg),4,axis)@Matrix.Translation(-p)
        for part in moving:
            t=tree(part,op)
            for other in stationary:
                contacts=t.overlap(fixed[other])
                if contacts:
                    name=part+'/'+other
                    first=op@objects[part].matrix_world@objects[part].data.polygons[contacts[0][0]].center
                    record=by_part.setdefault(name,dict(angles=[],first=list(first)))
                    record['angles'].append(deg)
    print(key,'offset',dz,'contacts',[(k,v['angles'][0],v['angles'][-1],len(v['angles']),[round(x,3) for x in v['first']]) for k,v in by_part.items()])
    return by_part
data={}
for c in [0,.025,.05,.075,.10]:
    for side in ('L','R'):
        data['front'+side+str(c)]=sweep('WheelFront_'+side,'Z',range(-32,33),['Tire_F'+side],['Body','Bumper_Front','Trim_Fixed'],c)
        data['rear'+side+str(c)]=sweep('WheelRear_'+side,'Z',[0],['Tire_R'+side],['Body','Bumper_Rear','Trim_Fixed','Door_Rear_'+side],c)

for key,angle,parts,static in [
 ('Door_Front_L',-58,['Handle_FL','Mirror_L','Trim_FL'],['Trim_Fixed','Body','Door_Rear_L']),
 ('Door_Rear_L',-58,['Handle_RL'],['Trim_Fixed','Body','Door_Front_L','Handle_FL']),
 ('Door_Front_R',58,['Handle_FR','Mirror_R','Trim_FR'],['Trim_Fixed','Body','Door_Rear_R']),
 ('Door_Rear_R',58,['Handle_RR'],['Trim_Fixed','Body','Door_Front_R','Handle_FR']),
 ('Hood',-62,['Hood','Hood_Fittings'],['HeadlightShell_L','Headlight_L','HeadlightShell_R','Headlight_R','Grille','BrushGuard']),
 ('Trunk',97,['Trunk','Trunk_Fittings','StopStrip','Plate_Frame_Rear'],['TailLight_L','TailLight_R','RearIndicator_L','RearIndicator_R','Bumper_Rear','Trim_Fixed'])]:
    step=-1 if angle<0 else 1
    data[key]=sweep(key,'Z' if 'Door' in key else 'X',range(0,angle+step,step),parts,static)
data['Guard']=sweep('BrushGuard','Z',[0],['BrushGuard'],[item for item in fixed if item not in ('BrushGuard','Bumper_Front')])
for part in ['Grille']+[prefix+'_'+side for side in ['L','R'] for prefix in ['Headlight','PositionLamp','SideMarker','Fog','Tail light','Reverse light','Running','RearIndicator']]:
    data[part]=sweep(part,'Z',[0],[part],[item for item in fixed if item!=part])
(out/'exterior_sweep.json').write_text(json.dumps(data,indent=2))
