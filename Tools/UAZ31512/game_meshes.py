"""Lossless mesh stream for Unity. Bake rest transforms once, share verts per UV and normal."""
import bpy,sys,struct,math
from mathutils import Vector as V
from pathlib import Path
from collections import defaultdict
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Assembly'
bpy.ops.wm.open_mainfile(filepath=str(out/'UAZ-31512-UM_1996.blend'))
sc=bpy.context.scene
sc.frame_set(1)
texture=out/'Textures'
panels={'FL':'Door_Front_L','FR':'Door_Front_R','RL':'Door_Rear_L','RR':'Door_Rear_R','Hood':'Hood','Tail':'Trunk'}
groups=defaultdict(list)
pivots={}
glass={'FL':'Glass_SideFront_L','FR':'Glass_SideFront_R','RL':'Glass_SideRear_L','RR':'Glass_SideRear_R','Tail':'Glass_Rear','лобовое':'Glass_Windshield'}
def tag(o):
    n=o.name
    if 'Panel' in o:return panels[o['Panel']]
    if n.startswith('УАЗ-31512'):return 'Body'
    if n.startswith('Wheel_'):return {'FL':'WheelFront_L','FR':'WheelFront_R','RL':'WheelRear_L','RR':'WheelRear_R','Spare':'Wheel_Spare'}[n.split('_')[-1]]
    if n.startswith('Wiper_'):return n
    if n.startswith('Стекло '):return glass[n.split()[-1]]
    if n.startswith('IN • Руль'):return 'Steering_Wheel'
    if n.startswith('IN • '):return 'Door_Card' if o.parent else 'Cabin'
    if n.startswith('Маяк'):return None # Project beacon carries its own rotating beam
    side='L' if o.matrix_world.translation.x>0 else 'R'
    for label,game in [('Фара • рассеиватель','Headlight'),('Фонарь • Стоп','Tail light'),('Фонарь • Габарит','Running'),('Фонарь • Поворот','RearIndicator'),('Повторитель • L','SideMarker'),('Повторитель • R','SideMarker'),('Поворот •','PositionLamp'),('Габарит •','FrontSideLight')]:
        if n.startswith(label):return game+'_'+side
    for label,game in [('Бампер • передний','Bumper_Front'),('Бампер •','Bumper_Rear'),('Облицовка •','Grille'),('Площадка номера','Plate_Frame_Front'),('Номерная площадка','Plate_Frame_Rear'),('Зеркало • полотно','MirrorGlass_'+side)]:
        if n.startswith(label):return game
    if n.startswith('Фара •'):return 'Optics_'+side
    if n.startswith('Фонарь •'):return 'LampBack_'+side
    if o.users_collection[0].name=='Wheels':return 'Undercarriage' if not o.parent else 'Frames'
    if o.users_collection[0].name=='Bay':return 'Fittings' if o.parent else 'EngineBay'
    return 'Fittings'
def unity(p):return (-p.x,p.z,-p.y)
for o in sorted(sc.objects,key=lambda o:o.name):
    name=tag(o)
    if not name:continue
    parent=tag(o.parent) if o.parent else ''
    groups[parent,name].append(o)
    if name not in pivots or o.name=='IN • Руль':pivots[name]=o.matrix_world.translation.copy()
mats=sorted(set([m for group in groups.values() for o in group for m in o.data.materials]+[bpy.data.materials['ППС • Коричневый']]),key=lambda m:m.name)
stream=(out/'Uaz.meshbin').open('wb')
def write(fmt,*args):stream.write(struct.pack('<'+fmt,*args))
def string(s):
    buf=s.encode('utf8');write('i',len(buf));stream.write(buf)
write('i',len(mats))
for i,m in enumerate(mats):
    string(m.name)
    write('6f',*m.diffuse_color,m.metallic,m.roughness)
    im=next((n.image for n in m.node_tree.nodes if n.type=='TEX_IMAGE' and n.image),None) if m.use_nodes else None
    filename=''
    if im:
        filename=im.name if im.name.startswith('Patrol') else f'Map{i:02}.png'
        if not filename.startswith('Patrol'):im.save(filepath=str(texture/filename))
    string(filename)
    print('MAT',i,m.name,filename)
write('i',len(groups))
ntri=0
for (parent,name),objects in sorted(groups.items()):
    origin=pivots[name] if len(objects)==1 or name=='Steering_Wheel' else sum([o.matrix_world.translation for o in objects],V())/len(objects)
    if name=='Steering_Wheel':origin=V((.439,-.264,1.30))
    string(name);string(parent)
    write('3f',*unity(origin))
    vertices=[];submeshes=defaultdict(list)
    for o in objects:
        mesh=o.data
        uv=mesh.uv_layers.active
        normals=mesh.corner_normals
        mat=o.matrix_world
        nm=mat.to_3x3().inverted().transposed()
        table={}
        for tri in mesh.loop_triangles:
            sub=submeshes[mats.index(mesh.materials[tri.material_index])]
            # Coordinate change has determinant -1. Reverse the winding once.
            for l in reversed(tri.loops):
                j=mesh.loops[l].vertex_index
                point=unity(mat@mesh.vertices[j].co-origin)
                normal=unity((nm@normals[l].vector).normalized())
                tex=tuple(uv.data[l].uv) if uv else (point[0]+point[2],point[1])
                key=(j,)+tuple(round(x,6) for x in (*normal,*tex))
                if key not in table:
                    table[key]=len(vertices)
                    vertices.append((*point,*normal,*tex))
                sub.append(table[key])
            ntri+=1
    write('ii',len(vertices),len(submeshes))
    for v in vertices:write('8f',*v)
    for index,data in submeshes.items():
        write('ii',index,len(data));write(str(len(data))+'i',*data)
    print('PART',parent,name,len(vertices),len(submeshes))
stream.close()
print('TOTAL',len(groups),ntri)
