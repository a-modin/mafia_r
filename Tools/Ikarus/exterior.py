"""Fit exterior hardware to the glazed Ikarus 280, in millimetres.
blender -b --factory-startup -P Tools/Ikarus/exterior.py
Add -- --draft for fast inspection renders without saving assets.
"""
import bpy, bmesh, sys
from pathlib import Path
from math import sin,cos,pi,radians,sqrt,atan2
from mathutils import Vector
from mathutils.bvhtree import BVHTree
BASE=Path(__file__).resolve().parents[2]/'Artifacts/Ikarus/Refit'
draft='--draft' in sys.argv
OUT=BASE/'Exterior'
OUT.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(BASE/'Glazed/Ikarus-280-Glazed.blend'))
scene=bpy.context.scene
scene.name='Икарус-280 • внешнее оснащение'
bpy.context.preferences.filepaths.save_version=0
bpy.ops.object.select_all(action='DESELECT')
paint=bpy.data.materials['Икарус • охра']
alloy=bpy.data.materials['Алюминий • сатин']
seal=bpy.data.materials['EPDM • уплотнитель']
sys.path.insert(0,str(Path(__file__).resolve().parent))
from coach_mesh import material, collection, shrink, Part, added, unwrap, slab, circle
front,rear=[next(c for c in scene.collection.children if c.name.startswith(num)) for num in ('01','03')]
nose=collection(front,'Передок • свет и решётка')
tail=collection(rear,'Корма • свет и бампер')
mirrors=collection(front,'Наружные зеркала')
rubber=material('Брызговики • кордовая резина',(.015,.017,.021),.68)
poly=material('Накладки • чёрный пластик',(.016,.018,.021),.35)
black=material('Балка • чёрная эмаль',(.022,.024,.028),.31,.28)
deep=material('Решётка • полость',(.003,.004,.006),.84)
gun=material('Решётка • графит',(.059,.069,.076),.34,.66)
bright=material('Фары • хром',(.83,.82,.79),.185,.94)
silver=material('Зеркальное полотно',(.87,.914,.945),.039,1)
screw=material('Крепёж • цинк',(.225,.247,.26),.34,.74)
cup=material('Фары • рефлектор',(.77,.78,.765),.18,.83)
def optic(label,color,freq,trans=0):
    m=material(label,color,.215,.16)
    m.use_nodes=True
    nd=m.node_tree.nodes
    wire=m.node_tree.links.new
    p=nd.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*color,1)
    p.inputs['Roughness'].default_value=.096 if trans else .235
    p.inputs['Metallic'].default_value=.21
    p.inputs['Coat Weight'].default_value=.54
    p.inputs['Coat Roughness'].default_value=.135
    def add(t,x,y):
        a=nd.new('ShaderNode'+t)
        a.location=(x,y)
        return a
    coord=add('TexCoord',-1090,120)
    last=None
    for idx,axis in enumerate(('X','Z')):
        wave=add('TexWave',-800,290-400*idx)
        wave.bands_direction=axis
        wave.inputs['Scale'].default_value=freq/(1+idx*.32)
        wire(coord.outputs['Object'],wave.inputs['Vector'])
        bump=add('Bump',-530+idx*212,220-300*idx)
        bump.inputs['Strength'].default_value=.65 if not idx else .18
        bump.inputs['Distance'].default_value=.0022 if trans else .0012
        wire(wave.outputs['Fac'],bump.inputs['Height'])
        if last:wire(last,bump.inputs['Normal'])
        last=bump.outputs['Normal']
    wire(last,p.inputs['Normal'])
    wire(last,p.inputs['Coat Normal'])
    if trans:
        # Alternating flutes split the specular stripe across the moulded lens.
        shape=add('TexWave',-744,-535)
        shape.bands_direction='X'
        shape.inputs['Scale'].default_value=freq
        wire(coord.outputs['Object'],shape.inputs['Vector'])
        filt=add('ValToRGB',-143,-535)
        filt.color_ramp.elements[0].color=(.809,.823,.835,1)
        filt.color_ramp.elements[1].color=(1,1,1,1)
        wire(shape.outputs['Fac'],filt.inputs[0])
    if trans:
        p.location=(0,0)
        clear=add('BsdfTransparent',75,270)
        wire(filt.outputs[0],clear.inputs[0])
        mix=add('MixShader',424,160)
        mix.inputs[0].default_value=trans
        wire(p.outputs[0],mix.inputs[1])
        wire(clear.outputs[0],mix.inputs[2])
        out=nd.get('Material Output')
        out.location=(685,160)
        wire(mix.outputs[0],out.inputs[0])
        m.diffuse_color=(*color,1-trans)
    return m

lens=optic('Оптика • рифлёное стекло',(.145,.16,.17),41,.84)
amber=optic('Указатель поворота • янтарь',(.89,.104,.003),59)
ruby=optic('Стоп и габарит • рубин',(.45,.002,.003),60)
white=optic('Фонарь заднего хода • бесцветный',(.525,.54,.51),86)

def bolt(p,x,h,d,r=6):
    circle(p,x,h,[(r*.74,d-4),(r,d-2.5),(r,d-.15)],screw,2)

def grille_map(x,z,d):
    # Match the slight transverse crown of the v3 lower nose.
    return (x,-9560+25*(x/980)**2+d,z)
def flat(x,z,d):
    return (x,-9560+d,z)
def aft(x,z,d):
    return (x,6940-d-14*(x/980)**2,z)

def grille():
    # The cassette returns around the radiused nose. Its dark rear wall
    # sits behind the vertical core fins and six separate bright louvres.
    def wrap(x,z,d):
        a=max(0,abs(x)-1000)
        return (x,-9560+25*(x/980)**2+d+.002*a*a,z)
    p=Part(wrap)
    box=(-1176,1176,-250,238,68)
    xs=(-1090,-1042,-960,-715,-425,0,425,715,960,1042,1090)
    p.ring([(shrink(box,i),d,m) for i,d,m in
            [(0,28,seal),(0,5,poly),(5,-1,black),(14,-6,black),
             (23,-6,poly),(29,0,poly),(36,14,deep),(36,41,deep),(10,41,seal)]],
           xs=xs,n=2)
    slab(p,shrink(box,35),42,67,deep,xs=xs)
    p.finish(nose,'Передок • кассета фар')
    p=Part(grille_map)
    inlet=(-619,619,-175,166,28)
    p.ring([(shrink(inlet,i),d,m) for i,d,m in
            [(0,41,poly),(0,6,gun),(5,0,black),(12,0,poly),(16,7,deep),(16,41,deep)]],
           xs=(-320,0,320))
    for j in range(-19,20):
        x=j*30
        p.bar(x-3,x+3,-155,146,23,41,gun)
    p.finish(nose,'Решётка • рамка и соты')
    p=Part(grille_map)
    for i in range(7):
        z=-136+44*i
        # The folded aluminium edge faces the viewer, with dark air gaps behind it.
        path=[]
        for x in (-600,-390,-200,0,200,390,600):
            path.append([p.vert(x,z+h,d) for d,h in
                         [(0,-6),(-3,-3),(-3,4),(1,7),(21,11),(21,6),(5,1),(5,-6)]])
        for a,b in zip(path,path[1:]):
            for k in range(8):
                p.face((a[k-1],a[k],b[k],b[k-1]),alloy if k in (1,2,3) else gun)
        for row in (path[0],path[-1]):
            for k in range(3):p.face([row[i] for i in (k,k+1,6-k,7-k)],gun)
    p.finish(nose,'Решётка • горизонтальные планки')

def headlights(sign,side):
    for k,c in enumerate((754,981)):
        x=sign*c
        # Each pair has a black bezel, rolled chrome ring, reflector, bulb and a convex lens.
        z=-8
        offset=13 if k==0 else 21
        def plane(u,h,d):return (u,-9560+offset+d,h)
        p=Part(plane)
        circle(p,x,z,[(106,35),(109,-12),(106,-21),(98,-29),(88,-29),(86,35)],poly,6,True)
        circle(p,x,z,[(97,-29.4),(96,-34),(91,-38),(85,-38),(82,-33),(83,-29.4)],bright,6,True)
        circle(p,x,z,[(22,24),(46,16),(70,-1),(81,-19),(81,33),(21,33)],cup,6)
        circle(p,x,z,[(8,-11),(14,-3),(15,5),(11,18),(9,23)],bright,3)
        circle(p,x,z,[(80,-19.5),(80,-24),(74,-24),(74,-20)],gun,6,True)
        circle(p,x,z,[(29,11),(29,14),(22,18),(22,11)],gun,4,True)
        # Mounting barrel seated against the curved backing sheet.
        circle(p,x,z,[(78,33.1),(78,59 if k else 46),(59,59 if k else 46),(59,33.1)],deep,4,True)
        p.finish(nose,'Фара '+side+str(k+1)+' • отражатель и ободок')
        g=Part(plane)
        circle(g,x,z,[(29,-45),(56,-42),(79,-36),(82,-32),(81,-26),(55,-34),(29,-37)],lens,6)
        g.finish(nose,'Фара '+side+str(k+1)+' • рассеиватель')
    # The indicator plinth follows the corner of the service panel.
    p=Part(lambda u,h,d:(u,-9560+29*(u/980)**2+.0022*max(abs(u)-980,0)**2+d,h))
    x=sign*1058
    slab(p,(x-75,x+75,308,393,14),-10,12,seal,5,xs=(x-33,x,x+33))
    slab(p,(x-68,x+68,315,386,11),-34,-10.2,amber,7,2,xs=(x-30,x,x+30))
    p.finish(nose,'Указатель поворота '+side)

grille()
for sign,code in [(1,'L'),(-1,'R')]:
    headlights(sign,code)

def rear_lamps(sign,code):
    def back(x,z,d):
        a=max(0,x-981)
        return (sign*x,6940-d-14*(x/980)**2-.00135*a*a,z)
    p=Part(back)
    frame=(560,1140,-158,101,32)
    slab(p,frame,-14,31,seal,8,2,xs=(760,945,990,1050))
    p.ring([(shrink(frame,i),d,m) for i,d,m in
            [(4,-14.5,black),(4,-22,black),(10,-27,poly),(15,-27,poly),(15,-14.5,seal)]],
           xs=(760,945,990,1050))
    for j in range(2):
        p.bar(753+j*187,760+j*187,-141,84,-29,-14.5,black)
    p.finish(tail,'Задний фонарь '+code+' • корпус')
    for j,(m,name) in enumerate([(white,'задний ход'),(ruby,'стоп'),(amber,'поворот')]):
        p=Part(back)
        x=663+j*187
        panel=(x-87,x+87,-139,82,19)
        slab(p,panel,-48,-14.3,m,12,2,xs=(x,))
        for s in (-1,1):
            bolt(p,x+s*72,-28,-48.3,4)
        p.finish(tail,'Задний фонарь '+code+' • '+name)

def bumper(back):
    # Constant-gauge beam with a shallow bow and bent wraparound ends.
    y0=6940 if back else -9560
    orient=-1 if back else 1
    high=-186 if back else -225
    low=-375 if back else -457
    def surf(x,z,d):return (x,y0+orient*d,z)
    p=Part(surf)
    mat=paint if back else black
    # (outer X, outer setback, inner X, inner setback) in plan view.
    path=[(0,-95,0,12),(440,-92,440,14),(866,-82,866,24),
          (1070,-69,1058,44),(1140,-54,1106,59),(1194,-19,1146,87),
          (1232,32,1175,130),(1246,87,1195,163)]
    if not back:
        path.extend([(1248,172,1204,207),(1248,258,1214,258)])
    else:
        path.append((1247,182,1206,191))
    rows=[]
    for x,d,a,b in [(-x,d,-a,b) for x,d,a,b in path[:0:-1]]+path:
        rows.append([p.vert(x+(a-x)*t,h,d+(b-d)*t) for t,h in [
            (.18,low),(.045,low+4),(0,low+15),(0,high-15),(.045,high-4),(.18,high),
            (.85,high),(1,high-10),(1,low+10),(.85,low)]])
    for a,b in zip(rows,rows[1:]):p.join(a,b,mat)
    for r in (rows[0],rows[-1]):
        for ids in ((0,1,2,9),(2,3,8,9),(3,4,7,8),(4,5,6,7)):p.face([r[i] for i in ids],mat)
    p.finish(tail if back else nose,'Бампер • '+('задний' if back else 'передний'))
    for sign in (-1,1):
        p=Part(surf)
        x=sign*(603 if back else 661)
        if back:
            slab(p,(x-87,x+87,low+35,high-35,17),-114,-86,poly,7)
            for s in (-1,1):bolt(p,x+s*54,(low+high)/2,-114.3)
        else:
            slab(p,(x-68,x+68,low-7,high+7,23),-127,-85,poly,11,2)
            slab(p,(x-55,x+55,low+5,high-5,15),-134,-127.3,seal,3)
            for j in (460,1030):bolt(p,sign*j,(low+high)/2,-93 if j==460 else -74,9)
        p.finish(tail if back else nose,('Задний' if back else 'Передний')+' бампер • накладка '+('L' if sign>0 else 'R'))
        # Brackets reach the lower valance, behind the beam.
        p=Part(surf)
        p.bar(x-51,x+51,low+46,high-46,16,48 if back else 84,black)
        p.finish(tail if back else nose,('Корма' if back else 'Нос')+' • кронштейн '+('L' if sign>0 else 'R'))

for sign,code in [(1,'L'),(-1,'R')]:
    rear_lamps(sign,code)
bumper(False)
bumper(True)

def tube(points,r,col,label):
    # Rotation-minimising sections along the two bends in the mirror stalk.
    p=Part(lambda x,z,y:(x,y,z))
    vs=list(map(Vector,points))
    path=[]
    up=Vector((0,0,1))
    for i,c in enumerate(vs):
        v=(vs[min(i+1,len(vs)-1)]-vs[max(i-1,0)]).normalized()
        up=(up-up.dot(v)*v).normalized()
        across=up.cross(v).normalized()
        loop=[]
        for j in range(8):
            pt=c+r*(up*cos(pi*j/4)+across*sin(pi*j/4))
            loop.append(p.vert(pt.x,pt.z,pt.y))
        path.append(loop)
    for a,b in zip(path,path[1:]):p.join(a,b,black)
    for row in (path[0],path[-1]):
        for k in (0,2,4):p.face([row[i] for i in (0,k+1,k+2,k+3)],black)
    return p.finish(col,label)

def mirror(sign,code):
    # A-pillar mounting pad, bent steel arm, adjustment barrel and convex mirror.
    p=Part(lambda u,h,d:(sign*(1231-(h-825)*70/1105-d),u,h))
    slab(p,(-9255,-9194,1430,1580,12),-18,7,poly,6,2)
    for z in (1448,1562):bolt(p,-9225,z,-18.3,5)
    circle(p,-9225,1506,[(17,-43),(22,-38),(22,-18.5)],black,3)
    p.finish(mirrors,'Зеркало '+code+' • опора')
    # The reflecting face points inward towards the driving position.
    ang=radians(18 if sign==1 else 28)
    cx,cy=1395,-9508
    def plane(u,z,d):
        return (sign*(cx+u*cos(ang)+d*sin(ang)),cy+u*sin(ang)-d*cos(ang),z)
    p=Part(plane)
    box=(-97,97,1030,1380,51)
    p.ring([(shrink(box,i),d,m) for i,d,m in [
        (0,3,poly),(0,-31,poly),(5,-42,poly),(12,-45,seal),(19,-43,seal),
        (21,-39,seal),(21,4,poly)]],n=2,zs=(1205,))
    slab(p,(-96,96,1031,1379,50),4.3,42,poly,15,2,zs=(1205,))
    p.finish(mirrors,'Зеркало '+code+' • кожух')
    p=Part(lambda u,z,d:plane(u,z,d+.00027*u*u+.00017*(z-1205)**2))
    slab(p,shrink(box,21.4),-38,-32,silver,1.5,2,xs=(-28,0,28),zs=(1135,1205,1275))
    p.finish(mirrors,'Зеркало '+code+' • полотно')
    p=Part(plane)
    slab(p,(-32,32,1167,1258,16),42.3,69,black,7,2)
    slab(p,(-21,21,1184,1262,12),69.2,96,seal,6)
    p.finish(mirrors,'Зеркало '+code+' • шарнир')
    # Radiused 90-degree elbows, straight drop to the backplate.
    tip=Vector(plane(0,1220,82))
    base=Vector((sign*1231,-9225,1506))
    # First elbow in plan, second in elevation.
    points=[base,Vector((tip.x-sign*51,-9225,1506))]
    for j in range(1,5):
        a=j*pi/8
        points.append((tip.x-sign*51*(1-sin(a)),-9225-51*(1-cos(a)),1506))
    points.append((tip.x,tip.y+49,1506))
    for j in range(1,5):
        a=j*pi/8
        points.append((tip.x,tip.y+49*(1-sin(a)),1506-49*(1-cos(a))))
    points.append((tip.x,tip.y,1250))
    tube(points,12,mirrors,'Зеркало '+code+' • штанга')

for sign,code in [(1,'L'),(-1,'R')]:
    mirror(sign,code)

def flap(col,axle,y,sign):
    out=1166
    inner=out-(339 if axle==1 else 438)
    centre=.5*(inner+out)
    bottom=-823 if axle==1 else -833
    def hanging(x,z,d):
        t=max(0,(-z-539)/(-bottom-539))
        s=(x-centre)/((out-inner)*.5)
        return (sign*(x-10*t*t),y+615+42*t*t+(6*s*s-3*s)*t-d,z+5*t**3*s**2)
    p=Part(hanging)
    box=(inner,out,bottom,-478,18)
    slab(p,box,-6,5,rubber,0,1,xs=(centre,),zs=(bottom+56,-690,-608,-536))
    code=str(axle)+('L' if sign>0 else 'R')
    p.finish(col,'Брызговик '+code+' • резина',Vector(hanging(centre,-510,0))*.001)
    p=Part(hanging)
    slab(p,(inner+7,out-7,-529,-491,6),-19,-6.2,gun,3)
    for x in [inner+32,centre,out-32]:bolt(p,x,-509,-19.2,7)
    p.bar(inner+8,out-9,-535,-488,5.2,15,black)
    p.finish(col,'Брызговик '+code+' • прижим')
    # Folded support behind the arch return, covering the attachment line.
    holder=Part(hanging)
    holder.bar(inner+18,out+9,-534,-481,-42,-19.5,black)
    holder.finish(col,'Брызговик '+code+' • опора')

for section,axles in [(front,[(1,-7100),(2,-1700)]),(rear,[(3,4500)])]:
    col=collection(section,'Брызговики • '+('прицеп' if section==rear else 'тягач'))
    for axle,y in axles:
        for sign in (-1,1):flap(col,axle,y,sign)

bpy.context.view_layer.update()
for o in added:
    bm=bmesh.new()
    bm.from_mesh(o.data)
    bm.normal_update()
    bm.faces.ensure_lookup_table()
    tree=BVHTree.FromBMesh(bm)
    hit=[(i,j) for i,j in tree.overlap(tree)
         if not set(bm.faces[i].verts).intersection(bm.faces[j].verts)]
    if hit:print('HIT',o.name,len(hit),hit[:5],flush=True)
    if not draft:
        assert not hit,o.name
        unwrap(o)
    bm.free()
print('PARTS',len(added),'QUADS',sum(len(o.data.polygons) for o in added),flush=True)
if not draft:
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=added[0]
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            sp=area.spaces.active
            sp.region_3d.view_rotation=Vector((-8,-6.8,1.64)).to_track_quat('Z','Y')
            sp.region_3d.view_location=(0,-1.30,.72)
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Ikarus-280-Exterior.blend'),compress=True)
    bpy.ops.export_scene.fbx(filepath=str(OUT/'Ikarus-280-Exterior.fbx'),object_types={'MESH'},
         axis_forward='-Z',axis_up='Y',use_mesh_modifiers=True,
         bake_space_transform=True,add_leaf_bones=False,bake_anim=False)

# Studio lights and camera exist only for the inspection views.
cam=bpy.data.objects.new('Preview',bpy.data.cameras.new('Preview'))
scene.collection.objects.link(cam)
scene.camera=cam
cam.data.type='ORTHO'
def softbox(pos,size,height,power,color,at=(0,-1.3,1)):
    lamp=bpy.data.lights.new('Softbox','AREA')
    lamp.shape='RECTANGLE'
    lamp.size=size
    lamp.size_y=height
    lamp.energy=power
    lamp.color=color
    obj=bpy.data.objects.new('Softbox',lamp)
    scene.collection.objects.link(obj)
    obj.location=pos
    obj.rotation_euler=(Vector(pos)-Vector(at)).to_track_quat('Z','Y').to_euler()
# Broad cards below the horizon give the glass a soft reflection of the ground.
softbox((-8,4,-1.7),12,2.4,410,(.78,.87,1))
softbox((5,-12,-1),4,2,170,(.92,.94,1))
softbox((-5,-8,8),12,5,1700,(1,.91,.8))
softbox((5,3,7),12,4,1500,(.88,.94,1))
softbox((-6,6,4),9,2,550,(1,.96,.91))
softbox((2,-14,5),4,4,600,(1,.96,.86))
def shot(title,at,direction,width,w,h):
    scene.render.resolution_x=w
    scene.render.resolution_y=h
    cam.data.ortho_scale=width
    cam.location=Vector(at)+Vector(direction).normalized()*24
    cam.rotation_euler=Vector(direction).to_track_quat('Z','Y').to_euler()
    scene.render.filepath=str((Path("/private/tmp/ikarus-trim") if '--draft' in sys.argv else OUT)/(title+'.png'))
    bpy.ops.render.render(write_still=True)

scene.cycles.samples=4 if draft else 13
if draft:
    shot('nose',(0,-9.27,.68),(-.38,-1,.115),4.47,1080,860)
    shot('tail',(0,6.73,.63),(.43,1,.12),4.55,1080,840)
    shot('face',(0,-9.41,.03),(0,-1,.056),2.89,1320,670)
    shot('check',(0,-1.31,.67),(-1,0,0),17.55,1890,410)
    shot('wing',(-1,-6.46,-.48),(-.75,1,.04),1.2,740,490)
else:
    shot('Ikarus-280',(0,-1.31,.67),(-8,-6.9,1.8),16.7,2420,1020)
    shot('Front',(-.08,-8.6,.72),(-.59,-1,.145),5.78,1760,1140)
    shot('Rear',(0,5.87,.67),(.64,1,.14),5.68,1760,1140)
    shot('Detail',(0,-9.41,.03),(0,-1,.056),2.89,1480,750)
    shot('Profile',(0,-1.31,.67),(-1,0,0),17.55,2440,535)
