"""Append the two work packages, rebind to one set of keyed panels, and pack."""
import bpy,sys
from pathlib import Path
from mathutils import Vector as V
root=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512'
out=root/'Assembly'
out.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(root/'Exterior/Exterior.blend'))
sc=bpy.context.scene
sc.name='УАЗ-31512-УМ  •  Патруль 1996'
sc.frame_set(1)
panels={o['Panel']:o for o in sc.objects if 'Panel' in o}
for bundle in ("Wheels","Interior")+(("Bay",) if (root/"Bay"/"Bay.blend").exists() else ()):
    with bpy.data.libraries.load(str(root/bundle/(bundle+'.blend')),link=False) as (src,dst):
        assert bundle in src.collections
        dst.collections=[bundle]
    c=dst.collections[0]
    sc.collection.children.link(c)
    sc.frame_set(1)
    members=list(c.all_objects)
    poses={o:(panels[o.parent['Panel']].matrix_world @ o.matrix_parent_inverse @ o.matrix_basis if o.parent and o.parent not in members else o.matrix_world.copy()) for o in members}
    for o in members:
        if bundle=='Bay' and o.get('assembly')=='Каркас капота':
            o.parent=panels['Hood']
            o.matrix_parent_inverse=o.parent.matrix_world.inverted()
            continue
        if o.parent and o.parent not in members:
            assert o.parent.get('Panel') in panels,(o.name,o.parent.name)
            inverse=o.matrix_parent_inverse.copy()
            o.parent=panels[o.parent['Panel']]
            o.matrix_parent_inverse=inverse
    sc.frame_set(1)
    bpy.context.view_layer.update()
    for o in members:
        assert max(abs((o.matrix_world-poses[o])[i][j]) for i in range(4) for j in range(4))<1e-5,(o.name,o.parent, o.matrix_world,poses[o],o.matrix_parent_inverse)
    print('IMPORTED',bundle,len(members))
bpy.data.orphans_purge(do_recursive=True)
sc.frame_set(1)
for o in sc.objects:
    o.show_wire=False
    o.show_all_edges=True
    o.select_set(False)
assert len(panels)==6 and len([o for o in sc.objects if 'Panel' in o])==6
assert len([o for o in sc.objects if o.get('Glazing')])>=6
assert all(o.type=='MESH' and o.data.materials for o in sc.objects)
assert all(not o.parent or o.parent.name in sc.objects for o in sc.objects)
for group in ("Interior","Wheels","Exterior"):
    c=bpy.data.collections[group]
    c.color_tag={'Exterior':'COLOR_04','Wheels':'COLOR_05','Interior':'COLOR_03'}[group]
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        v=area.spaces.active
        v.shading.color_type='TEXTURE'
        v.region_3d.view_distance=6.9
        v.region_3d.view_rotation=V((5.5,-7,2.7)).to_track_quat('Z','Y')
        v.region_3d.view_location=(0,0,1.08)
        v.overlay.show_relationship_lines=False
        v.overlay.show_object_origins=False
exec(Path(__file__).with_name('paint.py').read_text())
sc.render.engine='CYCLES'
sc.cycles.samples=20
sc.cycles.use_denoising=True
bpy.ops.file.pack_all()
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(out/'UAZ-31512-UM_1996.blend'),compress=True)
