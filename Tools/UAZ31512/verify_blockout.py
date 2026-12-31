"""Read-only checks on the saved stage 02 file, independent of the builder."""
import bpy, json
from pathlib import Path

directory=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/02'
bpy.ops.wm.open_mainfile(filepath=str(directory/'UAZ-31512-UM_02.blend'))
metrics=json.loads((directory/'audit.json').read_text())
scene_a,scene_b=sorted(bpy.data.scenes,key=lambda s:s.name)
shared=set()
report={}
for idx,sc in enumerate([scene_a,scene_b]):
    bpy.context.window.scene=sc
    deps=bpy.context.evaluated_depsgraph_get()
    assert sc.unit_settings.system=='METRIC' and sc.unit_settings.scale_length==1
    assert sc.camera and sc.camera.name.startswith('A')
    objects=[o for o in sc.objects if o.type=='MESH' and o.name!='Подиум']
    assert len(objects)==len(metrics['objects'])
    refs=[sc.objects[k].data.background_images for k in ('Left','Right','Front','Rear')]
    assert all(len(img)==1 and img[0].image.packed_file for img in refs)
    meshes={o.data.name for o in objects}
    if not idx: shared=meshes
    assert shared==meshes
    assert sc.objects['Wheel_FL'].location.x>0
    assert sc.objects['Wheel_FL'].location.y<0
    assert sc.objects['Wheel_RR'].location.y>0
    painted=[o for o in objects if o.data.materials[0].name.startswith('01')]
    assert len(painted)>3
    assert all(o.material_slots[0].material.name.startswith('02' if idx else '01') for o in painted)
    points=[]
    tris=0
    for o in objects:
        obj=o.evaluated_get(deps)
        m=obj.to_mesh()
        m.calc_loop_triangles()
        tris+=len(m.loop_triangles)
        points.extend(obj.matrix_world@v.co for v in m.vertices)
        obj.to_mesh_clear()
    assert tris==metrics['triangles']
    extents=[[round(1000*fn(p[i] for p in points),2) for fn in (min,max)] for i in range(3)]
    assert extents==[[-1034.5,1034.5],[-1870,1905],[0,2180]],extents
    report[sc.name]=dict(mesh_objects=len(objects),painted=len(painted),triangles=tris,packed_views=len(refs),bounds=extents)
print('SAVED_BLEND_OK',report)
(directory/'reopen.json').write_text(json.dumps(report,indent=2,ensure_ascii=False))
