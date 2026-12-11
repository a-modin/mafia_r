import bpy,json
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'output/kiosk-refinement'
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source-inspected.blend'))
o=next(o for o in bpy.context.scene.objects if o.type=='MESH')
bpy.context.view_layer.objects.active=o;o.select_set(True)
bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
for z in [.21,.24,.3,.4,.5,.56,.58]:
    row=[]
    for x in [-.45,-.43,-.3,-.15,-.13,0,.15,.17,.3,.43,.45]:
        hit,p,n,_=o.ray_cast(Vector((x,-2,z)),Vector((0,1,0)))
        row.append([x,round(p.y,5) if hit else None])
    print('RAYS',z,json.dumps(row),flush=True)
cam=bpy.context.scene.camera
cam.location=(0,-3,.36761);cam.rotation_euler=(Vector((0,0,.36761))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.ortho_scale=1.1
bpy.context.scene.render.resolution_y=900
bpy.context.scene.render.filepath=str(OUT/'source_front_exact.png')
bpy.ops.render.render(write_still=True)
