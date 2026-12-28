"""Pack the editable Blender assembly into rigid Unity meshes.
blender -b --factory-startup -P Tools/Ikarus/export_unity.py
"""
from pathlib import Path
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix
folder=Path(__file__).resolve().parents[2]/'Artifacts/Ikarus/Refit/Complete'
bpy.ops.wm.open_mainfile(filepath=str(folder/'Ikarus-280.blend'))
scene=bpy.context.scene
bpy.ops.object.select_all(action='DESELECT')
graph=bpy.context.evaluated_depsgraph_get()
groups={}
origins={}
optics={'Оптика • рифлёное стекло':'Headlamp','Указатель поворота • янтарь':'Amber',
        'Стоп и габарит • рубин':'Ruby','Фонарь заднего хода • бесцветный':'Clear'}
for section in scene.collection.children:
    assert section.name.startswith(('01','03'))
    prefix='Front' if section.name.startswith('01') else 'Rear'
    for obj in section.all_objects:
        n=obj.name
        key=prefix+' Body'
        if n.endswith(' • стекло'):
            # Independent panes let the game craze or drop just the struck window.
            if n.startswith('D') and n[1].isdigit():
                key=prefix+' Pane '+n[1:3]
                origins[key]=obj.matrix_world.translation.copy()
            elif n.startswith('Лобовое '):key=prefix+' Windshield '+n.split()[1]
            elif n[0] in 'LR' and n[1].isdigit():key=prefix+' Window '+n.split()[0].replace('.','_')
            else:key=prefix+' Glass' # destination box or backlight
        elif n.startswith('Axle'):
            key=n
            origins[key]=obj.location.copy()
        elif n.startswith('D') and n[1].isdigit() and n[2] in 'ABCD':
            key=prefix+' Door '+n[1:3]
            origins[key]=obj.matrix_world.translation.copy()
        elif n.startswith('Фара ') and n.endswith('рассеиватель'):
            key=prefix+' Headlight '+n[5]
            origins[key]=Vector((.868 if n[5]=='L' else -.868,-9.58,-.008))
        elif n.startswith('Указатель поворота '):key=prefix+' Indicator '+n[-1]
        elif n.startswith('Задний фонарь ') and not n.endswith('корпус'):
            base,kind=n.split(' • ')
            key=prefix+' '+{'стоп':'Brake','поворот':'Indicator','задний ход':'Reverse'}[kind]+' '+base[-1]
        elif n.startswith('Габариты на крыше'):key=prefix+' Roof lamps'
        elif n.startswith('Боковые огни'):key=prefix+' Side lamps'
        elif n.startswith('Вход '):key=prefix+' Entry '+n.split(' ')[1]
        elif n.startswith('Шасси'):key=prefix+' Chassis'
        elif n.startswith(('Салон','Сиденья','Кабина')):key=prefix+' Interior'
        elif n.startswith('Корма • сервисный'):key=prefix+' Hatch'
        # A lamp's gasket and screws stay on the body when the lens lights up.
        if any(m.name in optics for m in obj.data.materials) and any(m.name not in optics for m in obj.data.materials):
            groups.setdefault(prefix+' Body',[]).append(obj)
        groups.setdefault(key,[]).append(obj)

# Material consolidation is done only on export copies. The painted surfaces use
# the same material as the existing hoop. Wheels retain a distinct tyre submesh.
slots={k:bpy.data.materials.new(k) for k in ('Ochre','Trim','Metal','Tyre','Glass','Mirror',*optics.values())}
def slot(mat):
    n=mat.name
    if n in optics:return optics[n]
    if n=='Икарус • охра':return 'Ochre'
    if n.startswith('Стекло •'):return 'Glass'
    if n=='Шина • резина':return 'Tyre'
    if n=='Зеркальное полотно':return 'Mirror'
    return 'Metal' if mat.metallic>.4 else 'Trim'

def deck_loops(me):
    # Long deck and wheel-well quads otherwise bridge an entire side dent.
    # Cut the export copy only. In Blender, Y runs along the bus and Z is up.
    bm=bmesh.new()
    bm.from_mesh(me)
    for axis in (1,2):
        batches={}
        for edge in bm.edges:
            a,b=(v.co for v in edge.verts)
            if abs(a.x)<.4 or abs(a.x-b.x)>.00001 or max(a.z,b.z)>.30:continue
            if abs(a[3-axis]-b[3-axis])>.00001:continue
            cuts=int(abs(a[axis]-b[axis])/.22)
            if cuts:batches.setdefault(cuts,[]).append(edge)
        for cuts,edges in batches.items():
            bmesh.ops.subdivide_edges(bm,edges=edges,cuts=cuts,use_grid_fill=True)
    bm.to_mesh(me)
    bm.free()

export=[]
for name,objects in sorted(groups.items()):
    origin=origins.get(name,Vector((0,0,0)))
    parts=[]
    for src in objects:
        me=bpy.data.meshes.new_from_object(src.evaluated_get(graph),depsgraph=graph)
        if any(m.name in optics for m in me.materials):
            bm=bmesh.new()
            bm.from_mesh(me)
            discard=[f for f in bm.faces if (me.materials[f.material_index].name in optics)==name.endswith(' Body')]
            bmesh.ops.delete(bm,geom=discard,context='FACES')
            bm.to_mesh(me)
            bm.free()
        me.transform(Matrix.Translation(-origin) @ src.matrix_world)
        if name.endswith(' Chassis') or ' Entry ' in name:deck_loops(me)
        colours=me.color_attributes.new(name='Surface',type='BYTE_COLOR',domain='CORNER')
        ids=np.array([p.material_index for p in me.polygons])
        rgba=np.array([(*m.diffuse_color[:3],1-m.roughness) for m in me.materials],np.float32)
        values=np.repeat(rgba[ids],[len(p.vertices) for p in me.polygons],axis=0)
        colours.data.foreach_set('color',values.ravel())
        me.uv_layers.active.name='UVMap'
        indices=[slot(m) for m in me.materials]
        # A second, upright UV rectangle per opening keeps snow near the seals
        # on the fixed windows and on the moving folding leaves.
        if 'Glass' in indices:
            assert all(indices[i]=='Glass' for i in ids)
            points=np.array([v.co[:] for v in me.vertices])
            axis=int(np.argmax(np.ptp(points[:,:2],axis=0)))
            pane=points[:,[axis,2]]
            pane=(pane-pane.min(axis=0))/np.ptp(pane,axis=0)
            uv=me.uv_layers.new(name='Pane')
            for loop in me.loops:uv.data[loop.index].uv=pane[loop.vertex_index]
            me.uv_layers.active_index=0
        used=list(dict.fromkeys(indices[i] for i in sorted(set(ids))))
        me.materials.clear()
        for k in used:me.materials.append(slots[k])
        for p,index in zip(me.polygons,ids):p.material_index=used.index(indices[index])
        ob=bpy.data.objects.new('ExportPart',me)
        scene.collection.objects.link(ob)
        ob.location=origin
        parts.append(ob)
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts:o.select_set(True)
    bpy.context.view_layer.objects.active=parts[0]
    if len(parts)>1:bpy.ops.object.join()
    target=parts[0]
    if name in bpy.data.objects:bpy.data.objects[name].name='Source '+name
    if name in bpy.data.meshes:bpy.data.meshes[name].name='Source '+name
    target.name=target.data.name=name
    assert len(target.data.color_attributes)==1
    print(name,len(target.data.vertices),[m.name for m in target.data.materials],flush=True)
    export.append(target)

bpy.ops.object.select_all(action='DESELECT')
for ob in export:ob.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(folder/'Ikarus 280.fbx'),use_selection=True,
    object_types={'MESH'},axis_forward='-Z',axis_up='Y',use_mesh_modifiers=True,
    bake_space_transform=True,add_leaf_bones=False,bake_anim=False,colors_type='SRGB')
