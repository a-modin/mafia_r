"""Combine, export in metres, audit the round trip, and make inspection shots."""
import sys,math,json,re,bpy,bmesh
from mathutils import Vector, Matrix
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
from layout import out, pivots
from weather import sample
from math import radians
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
project=Path(sys.argv[sys.argv.index('--project')+1]) if '--project' in sys.argv else out.parents[1]; dest=project/'Assets/Driving/Models/Audi80'
scene=bpy.context.scene
dest.mkdir(exist_ok=True)
from wipers import wipers
wipers()
sample()
parts={o.name:o for o in scene.objects}
for file in ('body','cabin','exterior','gear','bays'):
    if '--draft' in sys.argv and not (out/(file+'.blend')).exists():continue
    with bpy.data.libraries.load(str(out/(file+'.blend'))) as (src,lib):
        lib.objects=src.objects[:]
    for o in lib.objects:
        if o.type!='MESH':continue
        scene.collection.objects.link(o)
        parts[o.name]=o
bpy.context.view_layer.update()
for o in parts.values():
    for slot in o.material_slots:
        m=slot.material
        if not m: continue
        base=re.sub(r'\.\d{3}$','',m.name)
        if base!=m.name and base in bpy.data.materials:slot.material=bpy.data.materials[base]
    if not o.data.uv_layers: o.data.uv_layers.new(name='UVMap')
    if o.name in pivots: assert (o.matrix_world.translation-Vector(pivots[o.name])).length<.0002, (o.name,o.matrix_world.translation)
    o.data.name=o.name
    if len(o.material_slots):
        bpy.context.view_layer.objects.active=o;o.select_set(True)
        bpy.ops.object.material_slot_remove_unused()
        o.select_set(False)
def bind(child,parent):
    if child not in parts:return
    o=parts[child];m=o.matrix_world.copy();o.parent=parts[parent];o.matrix_world=m
bpy.context.view_layer.update()
for s in ('L','R'):
    bind('Mirror_'+s,'Door_Front_'+s)
    for axle in ('Front','Rear'):
        for name in ('Handle_','DoorCard_','Trim_','Glass_Door_'):
            bind(name+axle[0]+s,'Door_'+axle+'_'+s)
    for axle in ('Front','Rear'): bind('Tire_'+axle[0]+s,'Wheel'+axle+'_'+s)
    bind('HeadlightShell_'+s,'Headlight_'+s)
    for lamp in ('TrunkLamp_', 'Running_', 'Reverse light_'):bind(lamp+s,'Trunk')
bind('Plate_Frame_Rear','Trunk')
for p in ('Hood','Trunk'):bind(p+'_Fittings',p)
bpy.context.view_layer.update()
def stats(items):
    result={};lo=Vector((9,9,9));hi=-lo
    for o in items:
        m=o.data
        bm=bmesh.new();bm.from_mesh(m)
        result[o.name]=dict(pivot=list(o.matrix_world.translation),tri=sum(len(p.vertices)-2 for p in m.polygons),
            degenerate=sum(p.area<1e-10 for p in m.polygons),loose=sum(not v.link_faces for v in bm.verts),
            boundary=sum(e.is_boundary for e in bm.edges),materials={s.name:sum(len(q.vertices)-2 for q in m.polygons if q.material_index==i) for i,s in enumerate(m.materials)})
        bm.free()
        for v in m.vertices:
            p=o.matrix_world@v.co
            for i in range(3):lo[i]=min(lo[i],p[i]);hi[i]=max(hi[i],p[i])
    return dict(count=len(result),tri=sum(v['tri'] for v in result.values()),bounds=[list(lo),list(hi)],parts=result)
def points(stage,items):
    data={o.name:[[round(v,6) for v in o.matrix_world@p.co] for p in o.data.vertices] for o in items if o.type=='MESH'}
    (out/(stage+'Points.json')).write_text(json.dumps(data))
points('source',parts.values())
a=stats(parts.values())
print('SOURCE',a['tri'],a['bounds'],[(k,v['degenerate']) for k,v in a['parts'].items() if v['degenerate']])
# Keep the hierarchy in the authoring file, bake the game parts separately.
for space in (s for area in bpy.context.screen.areas for s in area.spaces if s.type=='VIEW_3D'):
    space.region_3d.view_distance=6.6;space.region_3d.view_location=(0,0,.95)
    space.shading.color_type='MATERIAL';space.overlay.show_overlays=False
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Audi80.blend'))
if '--export' in sys.argv:
    data=[]
    for o in parts.values():
        for m in o.data.materials:
            if not any(r['name']==m.name for r in data):
                data.append(dict(name=m.name,color=list(m.diffuse_color),metal=m.metallic,rough=m.roughness))
    (out/'materials.json').write_text(json.dumps(dict(items=data),ensure_ascii=False,indent=2))
    for o in parts.values():
        if o.parent:
            m=o.matrix_world.copy();o.parent=None;o.matrix_world=m
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
    file=str(dest/'Audi80.fbx')
    bpy.ops.export_scene.fbx(filepath=file,object_types={'MESH'},apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',bake_space_transform=True,bake_anim=False,path_mode='STRIP')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=file,use_image_search=False)
    points('fbx',bpy.context.scene.objects)
    b=stats([o for o in bpy.context.scene.objects if o.type=='MESH'])
    (out/'audit.json').write_text(json.dumps(dict(source=a,fbx=b),indent=2))
    assert a['count']==b['count']
    for i in range(2):assert (Vector(a['bounds'][i])-Vector(b['bounds'][i])).length<.0002
    for k,v in a['parts'].items():
        other=b['parts'][k]
        assert v['tri']==other['tri'] and (Vector(v['pivot'])-Vector(other['pivot'])).length<.0002,k
        assert v['materials']==other['materials'],(k,v,other)
    print('FBX',b['tri'],b['bounds'])
    bpy.ops.wm.open_mainfile(filepath=str(out/'Audi80.blend'))
    scene=bpy.context.scene;parts={o.name:o for o in scene.objects}
exec((Path(__file__).parent/'frames.py').read_text())
