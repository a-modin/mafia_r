"""Measure dimensions from the assembled meshes, independent of the blockout."""
import bpy,sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.open_mainfile(filepath=str(out/'ZJ.blend'))
scene=bpy.context.scene
def bounds(obj):
    pts=[obj.matrix_world@v.co for v in obj.data.vertices]
    return [[round(f(p[i] for p in pts)*1000,2) for i in range(3)] for f in (min,max)]
b={o.name:bounds(o) for o in scene.objects if o.type=='MESH'}
def size(k,i):return b[k][1][i]-b[k][0][i]
def span(a,c,i):return round(abs(scene.objects[a].matrix_world.translation[i]-scene.objects[c].matrix_world.translation[i])*1000,2)
result=dict(length=b['Bumper_Rear'][1][1]-b['Bumper_Front'][0][1],width=size('Body',0),roof=b['Body'][1][2],wheelbase=span('WheelRear_L','WheelFront_L',1),
            frontTrack=span('WheelFront_L','WheelFront_R',0),rearTrack=span('WheelRear_L','WheelRear_R',0),radius=size('Tire_FL',2)/2,
            guardOffset=b['Bumper_Front'][0][1]-b['BrushGuard'][0][1])
front=scene.objects['WheelFront_L'].matrix_world.translation.y*1000
rear=scene.objects['WheelRear_L'].matrix_world.translation.y*1000
result.update(frontOverhang=round(front-b['Bumper_Front'][0][1],2),rearOverhang=round(b['Bumper_Rear'][1][1]-rear,2),
              withRack=b['Trim_Fixed'][1][2],withGuard=result['length']+result['guardOffset'])
for key,target in dict(frontOverhang=810,rearOverhang=1000,wheelbase=2690,length=4500,width=1800,roof=1648,withRack=1690).items():
    assert abs(result[key]-target)<1,(key,result[key],target)
print(result)
(out/'dimensions.json').write_text(json.dumps(dict(mm=result,objects=b),indent=2))
