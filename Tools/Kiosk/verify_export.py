import bpy,json,math
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'output/kiosk-refinement'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(ROOT/'Assets/KioskModel/Refined/KioskRefined.fbx'))
objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
shelves=[o for o in objects if o.name.startswith('Shelf_') and not o.name.endswith('FrontLip')]
assert len(shelves)==8,[o.name for o in shelves]
depths={}
for o in shelves:
    points=[o.matrix_world@Vector(v) for v in o.bound_box]
    depth=max(v.y for v in points)-min(v.y for v in points)
    assert abs(depth-.2312)<.00001,(o.name,depth)
    assert abs(min(v.y for v in points)-(-.311*3.2))<.00001,(o.name,'front moved')
    depths[o.name]=round(depth,6)
recesses={}
for back in (o for o in objects if o.name.startswith('Display_') and o.name.endswith('_Back')):
    prefix=back.name[:-4]
    parts=[o for o in objects if o.name.startswith(prefix)]
    coords=[(o.matrix_world@Vector(v)).y for o in parts for v in o.bound_box]
    recesses[prefix]=round(max(coords)-min(coords),6)
assert 'Display_ServingHatch_Back' not in bpy.context.scene.objects
assert len(recesses)==5 and all(abs(v-.30)<.00001 for v in recesses.values()),recesses
assert not any(o.name.startswith('Light_') for o in objects)
shell=next(o for o in objects if o.name=='Kiosk_OriginalShell')
assert shell.data.uv_layers
checks=[]
for x,z in [(-.29,.414),(.31,.414),(0,.48),(0,.29),(-.10,.29),(.125,.29)]:
    origin=shell.matrix_world.inverted()@Vector((x*3.2,-6,z*3.2))
    direction=shell.matrix_world.inverted().to_3x3()@Vector((0,1,0))
    hit,p,n,_=shell.ray_cast(origin,direction)
    world=shell.matrix_world@p
    assert hit and world.y>-.16,(x,z,tuple(world))
    checks.append([x,z,round(world.y,4)])
for o in objects:
    assert o.data.materials,o.name
    assert all(math.isfinite(v) for vert in o.data.vertices for v in vert.co)
for im in bpy.data.images:
    assert im.size[0]>0,(im.name,im.filepath)
report={'fbx_roundtrip':'PASS','shelves':len(shelves),'mesh_objects':len(objects),
    'display_depths_m':recesses,'shelf_depths_m':depths,
    'textures_loaded':[(im.name,list(im.size)) for im in bpy.data.images],
    'aperture_checks':checks}
(OUT/'export-verification.json').write_text(json.dumps(report,indent=2))
print('EXPORT_VERIFIED',json.dumps(report),flush=True)
