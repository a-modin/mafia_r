"""Stage 02. Run in a new Blender process with -b --factory-startup --python-exit-code 1 -P.
Blender metres. Front -Y, driver's side +X. Blocks and surface guides only.
"""
import bpy, bmesh, json, math, sys
from pathlib import Path
from math import pi, cos, sin
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OUT = Path(__file__).resolve().parents[2] / 'Artifacts/UAZ31512/02'
OUT.mkdir(exist_ok=True, parents=True)
FILE = OUT / 'UAZ-31512-UM_02.blend'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.name = '01 • Белый'
sc.unit_settings.system = 'METRIC'
sc.unit_settings.length_unit = 'METERS'
bpy.context.preferences.filepaths.save_version = 0

def collection(name):
    col = bpy.data.collections.new(name)
    sc.collection.children.link(col)
    return col

form = collection('01 · Габаритные объёмы')
gear = collection('02 · Колёса и оси')
guides = collection('03 · Условная разметка')
stage = collection('04 · Студия и виды')

def material(name, color, rough=.42, metal=0):
    m = bpy.data.materials.new(name)
    c = [int(color[i:i+2],16)/255 for i in (0,2,4)]
    m.diffuse_color = (*[v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4 for v in c],1)
    m.use_nodes = True
    shader = m.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value=m.diffuse_color
    shader.inputs['Roughness'].default_value=rough
    shader.inputs['Metallic'].default_value=metal
    return m

white=material('01 · Молочно-белый','e4e6df',.31)
brown=material('02 · Каштановый','794e37',.32)
blue=material('Полоса','174d95',.31)
trim=material('Резина рамок','182129')
tyre=material('Шины','22252a',.67)
iron=material('Сталь','373f46',.39,.38)
rim=material('Штамповка','57606a',.36,.55)
black=material('Тень','0b1017',.63)
glass=material('Условное остекление','354955',.215,.38)
lamp=material('Фары · метки','e0e6df',.23,.25)
orange=material('Янтарь','ea8c1e')
red=material('Красный','a82419')
azure=material('Маяк','0948d0',.18,.24)
letters=material('Надписи','ffffff')
floor=material('Студия','aab3bc',.82)

def solid(name, verts, faces, mat, col=form, bevel=0, origin=None):
    if origin is None:
        origin=tuple((min(v[i] for v in verts)+max(v[i] for v in verts))/2 for i in range(3))
    m=bpy.data.meshes.new(name)
    m.from_pydata([Vector(v)-Vector(origin) for v in verts],[],faces)
    bm=bmesh.new()
    bm.from_mesh(m)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    if bm.calc_volume(signed=True)<0:
        bmesh.ops.reverse_faces(bm,faces=list(bm.faces))
    bm.to_mesh(m)
    bm.free()
    m.update()
    o=bpy.data.objects.new(name,m)
    col.objects.link(o)
    o.location=origin
    m.materials.append(mat)
    if bevel:
        mod=o.modifiers.new('Радиусы','BEVEL')
        mod.width=bevel
        mod.segments=4
        mod.harden_normals=True
        mod.angle_limit=.38
        mod=o.modifiers.new('Нормали','WEIGHTED_NORMAL')
        mod.keep_sharp=True
    return o

def loft(name,rings,mat,col=form,bevel=0,origin=None,loop=False):
    n=len(rings[0]); k=len(rings)
    assert all(len(r)==n for r in rings)
    f=[] if loop else [list(reversed(range(n))),list(range(n*(k-1),n*k))]
    for j in range(k if loop else k-1):
        for i in range(n):
            a,b=j*n,(j+1)%k*n
            f.append([a+i,a+(i+1)%n,b+(i+1)%n,b+i])
    return solid(name,sum(rings,[]),f,mat,col,bevel,origin)

def box(name,loc,size,mat,col=form,r=.012):
    x,y,z=loc; a,b,c=[v/2 for v in size]
    return loft(name,[[(x+dx,y+dy,z+h) for dx,dy in [(-a,-b),(a,-b),(a,b),(-a,b)]] for h in [-c,c]],mat,col,r)

def tube(name,start,end,r,mat,col=guides,r2=None,n=32,bevel=0):
    a,b=Vector(start),Vector(end)
    v=(b-a).normalized()
    u=v.orthogonal().normalized()
    w=v.cross(u)
    rings=[[p+rad*(cos(2*pi*i/n)*u+sin(2*pi*i/n)*w) for i in range(n)] for p,rad in [(a,r),(b,r2 or r)]]
    return loft(name,rings,mat,col,bevel)

def rounded(points,r,steps=4):
    result=[]
    for i,pt in enumerate(points):
        b=Vector(pt); a=b+(Vector(points[i-1])-b).normalized()*r
        c=b+(Vector(points[(i+1)%len(points)])-b).normalized()*r
        for j in range(steps+1):
            t=j/steps
            result.append(tuple((1-t)**2*a+2*t*(1-t)*b+t*t*c))
    return result

def panel(name,points,xyz,mat,depth=.005,offset=0):
    return loft(name,[[xyz(a,b,d) for a,b in points] for d in [offset,offset+depth]],mat,guides)

def inset(points,cx,cy,fx,fy):
    return [(cx+(x-cx)*fx,cy+(y-cy)*fy) for x,y in points]

def window(name,points,fn,cx,cy,fx=.946,fy=.916,r=.052):
    panel(name+' • контур',rounded(points,r),fn,trim,.009)
    panel(name,rounded(inset(points,cx,cy,fx,fy),r*.84),fn,glass,.005,.008)

# Single side outline for both lower shoulders, with the characteristic flat-topped arches.
profile=[(-1.755,1.035),(1.835,1.035),(1.835,.595),(1.66,.595),
         (1.515,.855),(.915,.855),(.684,.48),(-.676,.48),(-.892,.855),
         (-1.48,.855),(-1.643,.66),(-1.755,.66)]
loft('Крылья и пороги',[[(x,y,z) for y,z in profile] for x in [-.8925,.8925]],white,bevel=.049)
frame=[(-1.748,.716),(1.812,.716),(1.812,.491),(.837,.491),(.534,.392),
       (-.535,.392),(-.778,.49),(-1.607,.49),(-1.686,.564),(-1.748,.564)]
loft('Рама • объём',[[(x,y,z) for y,z in frame] for x in [-.536,.536]],black,gear,.018)
box('Объём под полом',(0,0,.797),(1.07,1.48,.29),black,gear,.025)
box('Подножка',(0,0,.474),(1.781,1.36,.038),iron,form,.01)
box('Передний габарит',(0,-1.803,.614),(1.781,.134,.112),iron,form,.014)
for s in (-1,1):
    box('Задний габарит',(s*.64,1.833,.555),(.467,.144,.114),iron,form,.012)
    box('Объём бака',(s*.525,-.003,.412),(.269,1.073,.164),iron,gear,.019)
    box('Опора моста',(s*.485,0,.422),(.115,3.08,.136),iron,gear,.015)
    flap=box('Брызговик • габарит',(s*.736,1.661,.394),(.235,.064,.438),tyre,form,.009)
    flap.rotation_euler.x=.125
box('Ступень',(0,1.842,.532),(.552,.12,.04),iron,form,.008)

def footprint(z,f,b,w,r):
    return [(x,y,z) for x,y in rounded([(-w,f),(w,f),(w,b),(-w,b)],r,6)]

def deck(name,sections,mat):
    obj=loft(name,[footprint(*row) for row in sections],mat)
    for face in list(obj.data.polygons)[2:]: face.use_smooth=True
    return obj

deck('Пояс',[(.995,-.63,1.829,.847,.105),(1.245,-.63,1.829,.847,.105)],blue)
deck('Кабина и отсек',[(1.241,-.630,1.829,.847,.105),(1.82,-.390,1.80,.775,.105)],white)
deck('Кант крыши',[(1.805,-.405,1.813,.786,.118),(1.829,-.401,1.811,.785,.118)],white)
deck('Металлическая крыша',[(1.826,-.394,1.805,.78,.115),(1.877,-.36,1.802,.775,.125),
     (1.926,-.265,1.787,.755,.14),(1.966,-.10,1.746,.712,.158),
     (1.989,.085,1.676,.625,.18),(2,.27,1.58,.46,.17)],white)

# A longitudinal loft keeps the rounded shoulders of the hood independent of the wings.
def bonnet(y,w,z):
    half=[(0,z),(.68*w,z-.007),(.835*w,z-.018),(.92*w,z-.038),(.97*w,z-.075),(w,z-.128),(w,1.011)]
    return [(x,y,h) for x,h in half]+[(-x,y,h) for x,h in half[:0:-1]]
hood=loft('Капот • масса',[bonnet(*v) for v in [(-1.754,.645,1.144),(-1.719,.676,1.161),(-1.634,.697,1.177),(-.84,.741,1.286),(-.59,.764,1.302)]],blue)
for face in list(hood.data.polygons)[2:]: face.use_smooth=True
box('Передняя маска',(0,-1.733,.876),(1.345,.068,.51),white,form,.03)
tube('Маяк • основание',(0,.155,1.974),(0,.155,2.025),.108,iron,form,bevel=.007)
tube('Маяк • объём',(0,.155,2.023),(0,.155,2.18),.087,azure,form,.072,bevel=.012)

# Tyre radius 384 mm unloaded, bottom 4 mm flattened at the contact patch.
for axle,y in [('F',-1.19),('R',1.19)]:
    tube('Мост '+axle,(-.726,y,.38),(.726,y,.38),.052,iron,gear)
    tube('Картер '+axle,(-.105,y,.38),(.105,y,.38),.160,iron,gear,bevel=.04)
    for s,side in [(1,'L'),(-1,'R')]:
        code=axle+side
        x=s*.7225
        rings=[]
        for u,r in [(-.1075,.23),(-.1075,.315),(-.099,.356),(-.082,.378),(-.061,.384),
                    (.061,.384),(.082,.378),(.099,.356),(.1075,.315),(.1075,.23),(.091,.204),(-.091,.204)]:
            rings.append([(x+s*u,y+r*cos(2*pi*i/48),max(0,.38+r*sin(2*pi*i/48))) for i in range(48)])
        o=loft('Wheel_'+code,rings,tyre,gear,origin=(x,y,.38),loop=True)
        for face in o.data.polygons: face.use_smooth=True
        for label,a,b,r,m in [('Диск',-.093,.088,.21,rim),('Тень',.087,.092,.173,black),('Центр',.09,.105,.139,iron),('Ступица',.103,.14,.071,rim)]:
            tube(label+' '+code,(x+s*a,y,.38),(x+s*b,y,.38),r,m,gear,bevel=.006 if b-a>.014 else 0)

# Surface indicators. Nothing is cut out of the closed cabin, no mechanical panels yet.
def fw(x,z,d): return (x,-.630+.240*(z-1.241)/.579-.002-d,z)
def rw(x,z,d): return (x,1.829-.029*(z-1.241)/.579+.002+d,z)
window('Лобовое',[(-.764,1.302),(.764,1.302),(.703,1.784),(-.703,1.784)],fw,0,1.543,.97,.908)
tube('Рамка',fw(0,1.307,.016),fw(0,1.78,.016),.009,trim)
window('Кормовое',[(-.27,1.34),(.27,1.34),(.27,1.67),(-.27,1.67)],rw,0,1.505,.92,.89,.06)
for i in range(3):
    z=1.437+.068*i
    tube('Метка решётки',rw(-.26,z,.016),rw(.26,z,.016),.007,iron,n=8)
for s in [-1,1]:
    def side(y,z,d): return (s*(.849-.072*(z-1.241)/.579+d),y,z)
    window('Переднее боковое',[(-.556,1.29),(.157,1.29),(.157,1.785),(-.343,1.785)],side,-.17,1.537,.932,.918)
    window('Заднее боковое',[(.256,1.29),(.936,1.29),(.723,1.785),(.256,1.785)],side,.53,1.537,.926,.918)
    tube('Форточка',side(-.245,1.3,.014),side(-.245,1.78,.014),.012,trim,n=12)
    for i in range(10):
        y=.294+i*.061
        tube('Метка решётки',side(y,1.305,.016),side(y,min(1.77,1.77-max(0,y-.703)*2.29),.016),.006,iron,n=8)
    tube('Вынос',side(-.518,1.31,0),(s*.984,-.656,1.39),.015,iron)
    box('Зеркало • габарит',(s*.989,-.663,1.424),(.091,.071,.19),iron,guides,.022)
    for i,(z,r,m) in enumerate([(.936,.132,trim),(.936,.104,lamp),(.752,.058,orange)]):
        tube('Метка света',(s*.579,-1.758,z),(s*.579,-1.795-i*.009,z),r,m,bevel=.006)
    box('Задняя метка',(s*.77,1.832,.837),(.112,.044,.232),red,guides,.019)
    box('Указатель',(s*.77,1.836,.922),(.108,.047,.068),orange,guides,.012)
    # Construction marks, not separate doors. Follow the shoulder in three dimensions.
    for y,foot in [(-.57,-.57),(.202,-.197),(.965,.63)]:
        trace=[(.894,foot,.511),(.894,y,1.00),(.89,y,1.023),(.87,y,1.036),
               (.848,y,1.036),(.848,y,1.241)]
        for a,b in zip(trace,trace[1:]):
            tube('Шов • эскиз',(s*a[0],*a[1:]),(s*b[0],*b[1:]),.004,trim,n=6)
    for y,top in [(.202,.202),(.965,.747)]:
        tube('Шов • эскиз',side(y,1.241,0),side(top,1.804,0),.004,trim,n=6)
    tube('Корма • контур',(s*.425,1.837,.667),(s*.425,1.837,1.243),.006,trim,n=8)
    tube('Корма • контур',rw(s*.425,1.243,.005),rw(s*.425,1.806,.005),.006,trim,n=8)
tube('Корма • контур',(-.425,1.837,.667),(.425,1.837,.667),.006,trim,n=8)
for x,z,w,h in [(0,.992,.83,.119),(0,.829,.86,.106)]+[(x,.718,.227,.043) for x in (-.268,0,.268)]:
    contour=rounded([(x-w/2,z-h/2),(x+w/2,z-h/2),(x+w/2,z+h/2),(x-w/2,z+h/2)],.49*h,6)
    panel('Решётка • тон',contour,lambda x,z,d:(x,-1.766-d,z),black,.009)

font=bpy.data.fonts.load('/System/Library/Fonts/Supplemental/Arial Narrow Bold.ttf')
def label(txt,angle,xyz,width):
    data=bpy.data.curves.new(txt,'FONT')
    data.body=txt
    data.font=font
    data.align_x='CENTER'
    data.align_y='CENTER'
    data.space_character=1.11
    obj=bpy.data.objects.new(txt,data)
    guides.objects.link(obj)
    data.materials.append(letters)
    bpy.context.view_layer.update()
    obj.scale=(width/obj.dimensions.x,)*3
    obj.rotation_euler=(pi/2,0,angle)
    obj.location=xyz
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    bpy.ops.object.convert(target='MESH')
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    bpy.context.view_layer.update()
    local=[(v,v.co.copy()) for v in bm.verts]
    bm.transform(obj.matrix_world)
    bad=[f for f in bm.faces if f.calc_area()<1.e-9]
    for v,co in local: v.co=co
    bmesh.ops.delete(bm,geom=bad,context='FACES')
    bm.to_mesh(obj.data)
    bm.free()
    obj.select_set(False)
    obj['decal']=True
for s in (-1,1):
    label('МИЛИЦИЯ',s*pi/2,(s*.849,-.19,1.125),.585)
    label('074',s*pi/2,(s*.849,1.364,1.125),.265)
label('МИЛИЦИЯ',pi,(0,1.832,1.125),.632)

def aim(o,pos,target):
    o.location=pos
    o.rotation_euler=(Vector(target)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
    return o

def camera(name,pos,target=(0,0,1.02),ortho=False):
    data=bpy.data.cameras.new(name)
    data.lens=60
    if ortho:
        data.type='ORTHO'
        data.ortho_scale=4.2
    o=bpy.data.objects.new(name,data)
    stage.objects.link(o)
    return aim(o,pos,target)

persp=camera('A • Спереди',(5.66,-6.99,2.96))
back=camera('B • Сзади',(-5.76,6.92,2.96))
ortho={}
for key,vec in [('Left',(8,0,0)),('Right',(-8,0,0)),('Front',(0,-8,0)),('Rear',(0,8,0))]:
    center=Vector((0,.0175 if vec[0] else 0,1.075))
    ortho[key]=camera(key,center+Vector(vec),center,True)
refdir=Path.home()/'Desktop/УАЗ-31512-УМ — Милиция 1996/02 Проекции'
for i,cam in enumerate(ortho.values(),1):
    ref=next(refdir.glob(f'{i:02} *.png'),None)
    if ref:
        img=bpy.data.images.load(str(ref))
        img.pack()
        bg=cam.data.background_images.new()
        bg.image=img
        bg.frame_method='FIT'
        bg.display_depth='FRONT'
        bg.alpha=.38
        cam.data.show_background_images=True
for pos,energy,size in [((4,-3.5,6),640,5),((-4,-1,4.7),400,4),((1,4.6,5),760,3.5)]:
    light=bpy.data.lights.new('Softbox','AREA')
    light.energy=energy
    light.shape='DISK'
    light.size=size
    o=bpy.data.objects.new('Softbox',light)
    stage.objects.link(o)
    aim(o,pos,(0,0,.7))
ground=box('Подиум',(0,0,-.061),(200,200,.12),floor,stage,0)
sc.world=bpy.data.worlds.new('Studio')
sc.world.use_nodes=True
sc.world.node_tree.nodes.get('Background').inputs['Color'].default_value=(.62,.69,.8,1)
sc.world.node_tree.nodes.get('Background').inputs['Strength'].default_value=.57
sc.render.engine='CYCLES'
sc.cycles.device='CPU'
sc.cycles.samples=10
sc.cycles.max_bounces=3
sc.cycles.use_denoising=True
sc.render.image_settings.file_format='PNG'
sc.render.image_settings.color_mode='RGBA'
sc.render.resolution_x=1512
sc.render.resolution_y=900
sc.render.resolution_percentage=100
sc.camera=persp
sc.view_settings.view_transform='AgX'
sc.view_settings.look='AgX - Medium High Contrast'
sc['stage']='02 • Замкнутые объёмы, разметка условная. Перед −Y, верх Z, левый борт +X.'
sc['dimensions_mm']='3775 × 1785 × 2000, база 2380, колея 1445. Высота с маяком 2180.'
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            v=area.spaces.active
            v.shading.color_type='MATERIAL'
            v.shading.light='STUDIO'
            v.shading.show_cavity=True
            v.shading.cavity_type='WORLD'
            v.overlay.show_overlays=False
            v.region_3d.view_rotation=persp.rotation_euler.to_quaternion()
            v.region_3d.view_distance=6.75
            v.region_3d.view_location=(0,0,1)
            v.region_3d.view_perspective='PERSP'
stage.hide_viewport=True
bpy.context.view_layer.objects.active=None
bpy.context.view_layer.update()
# The two scenes share geometry. Only paint-bearing objects need object-level overrides.
alt=sc.copy()
alt.use_fake_user=True
alt.name='02 • Коричневый'
for original in (form,gear,guides):
    alt.collection.children.unlink(original)
    if original!=form:
        alt.collection.children.link(original)
        continue
    copy=bpy.data.collections.new('01 · Габаритные объёмы • каштан')
    alt.collection.children.link(copy)
    for o in original.objects:
        if o.data.materials[0]!=white:
            copy.objects.link(o)
            continue
        dup=o.copy()
        dup.name=o.name+' • каштан'
        copy.objects.link(dup)
        dup.material_slots[0].link='OBJECT'
        dup.material_slots[0].material=brown

def audit():
    dg=bpy.context.evaluated_depsgraph_get()
    report={}
    bounds={}
    trees={}
    for o in sc.objects:
        if o.type!='MESH' or o==ground: continue
        ev=o.evaluated_get(dg)
        m=ev.to_mesh()
        m.calc_loop_triangles()
        bm=bmesh.new()
        bm.from_mesh(m)
        bm.transform(ev.matrix_world)
        bm.normal_update()
        vs=[v.co.copy() for v in bm.verts]
        bounds[o.name]=[[min(p[k] for p in vs),max(p[k] for p in vs)] for k in range(3)]
        tree=BVHTree.FromBMesh(bm)
        if not o.get('decal'): trees[o.name]=tree
        overlaps=tree.overlap(tree)
        bm.faces.ensure_lookup_table()
        errors=dict(loose=sum(not v.link_edges for v in bm.verts),
            degenerate=sum(f.calc_area()<1e-10 for f in bm.faces),
            bad_edges=sum(not e.is_manifold or not e.is_contiguous for e in bm.edges),
            duplicate=len(bmesh.ops.find_doubles(bm,verts=list(bm.verts),dist=.000001)['targetmap']),
            self_intersections=sum(i<j and not set(bm.faces[i].verts).intersection(bm.faces[j].verts) for i,j in overlaps),
            inverted=int(bm.calc_volume(signed=True)<=0))
        if o.get('decal'):
            errors={'loose':errors['loose'],'degenerate':errors['degenerate']}
        report[o.name]=dict(triangles=len(m.loop_triangles),decal=bool(o.get('decal')),**errors)
        if any(errors.values()):print('CHECK',o.name,errors,flush=True)
        bm.free()
        ev.to_mesh_clear()
    def lo(k,keys):return min(bounds[x][k][0] for x in keys)
    def hi(k,keys):return max(bounds[x][k][1] for x in keys)
    body=[o.name for o in form.objects]
    wheels={k:bpy.data.objects['Wheel_'+k].location for k in ['FL','FR','RL','RR']}
    dims={'length':hi(1,bounds)-lo(1,bounds),'width':hi(0,body)-lo(0,body),
          'mirror_span':hi(0,bounds)-lo(0,bounds),'roof':bounds['Металлическая крыша'][2][1],
          'height':hi(2,bounds),'wheelbase':wheels['RL'].y-wheels['FL'].y,
          'track_F':wheels['FL'].x-wheels['FR'].x,'track_R':wheels['RL'].x-wheels['RR'].x,
          'overhang_F':wheels['FL'].y-lo(1,bounds),'overhang_R':hi(1,bounds)-wheels['RL'].y,
          'axle_clearance':bounds['Картер F'][2][0],'ground':lo(2,bounds)}
    for k,v in wheels.items():
        name='Wheel_'+k
        dims['width_'+k]=hi(0,[name])-lo(0,[name])
        dims['radius_'+k]=hi(2,[name])-v.z
        dims['ground_'+k]=lo(2,[name])
        assert all(not trees[name].overlap(trees[p]) for p in body+["Рама • объём","Объём бака","Объём бака.001","Опора моста","Опора моста.001"]),k
    result=dict(mm={k:round(x*1000,3) for k,x in dims.items()},axes_mm={k:[round(1000*t,3) for t in v] for k,v in wheels.items()},
        objects=report,triangles=sum(o['triangles'] for o in report.values()))
    print('AUDIT',result['mm'],len(report),result['triangles'],flush=True)
    (OUT/'audit.json').write_text(json.dumps(result,ensure_ascii=False,indent=2))
    expected={'length':3775,'width':1785,'roof':2000,'height':2180,'wheelbase':2380,
              'track_F':1445,'track_R':1445,'overhang_F':680,'overhang_R':715,'axle_clearance':220}
    for k in wheels:
        expected.update({'radius_'+k:384,'width_'+k:215,'ground_'+k:0})
    for k,target in expected.items():
        assert abs(result['mm'][k]-target)<.1,(k,result['mm'][k],target)
    assert not any(v for item in report.values() for key,v in item.items() if key not in ('triangles','decal'))
    return result

result=audit()
bpy.ops.wm.save_as_mainfile(filepath=str(FILE))

def render(scene,cam,name,width,height,samples):
    scene.camera=cam
    scene.render.resolution_x=width
    scene.render.resolution_y=height
    scene.cycles.samples=samples
    scene.render.filepath=str(OUT/(name+'.png'))
    bpy.ops.render.render(write_still=True,scene=scene.name)

if '--preview' in sys.argv:
    render(sc,persp,'preview',880,580,3)
    render(alt,back,'preview_alt',880,580,3)

if '--render' in sys.argv:
    for scene,paint in [(sc,'White'),(alt,'Brown')]:
        for cam,label in [(persp,'Front'),(back,'Rear')]:
            render(scene,cam,paint+'_'+label,1512,900,12)
    ground.hide_render=True
    sc.render.film_transparent=True
    for name,cam in ortho.items():
        render(sc,cam,name,1680,1000,4)
    ground.hide_render=False
    sc.render.film_transparent=False
    clay=material('Clay','b9c9d8',.69)
    wire=material('Edges','162936',.72)
    edges=bpy.data.curves.new('Evaluated edges','CURVE')
    edges.dimensions='3D'
    edges.bevel_depth=.00125
    edges.bevel_resolution=0
    edges.materials.append(wire)
    dg=bpy.context.evaluated_depsgraph_get()
    for o in list(sc.objects):
        if o.type!='MESH' or o==ground:continue
        if o.get('decal') or o.name.startswith('Шов'):
            o.hide_render=True
            continue
        ev=o.evaluated_get(dg)
        m=ev.to_mesh()
        verts=[(* (ev.matrix_world@v.co),1) for v in m.vertices]
        for edge in m.edges:
            line=edges.splines.new('POLY')
            line.points.add(1)
            for pt,idx in zip(line.points,edge.vertices):pt.co=verts[idx]
        ev.to_mesh_clear()
        o.data.materials[0]=clay
    lines=bpy.data.objects.new('Edges',edges)
    sc.collection.objects.link(lines)
    render(sc,persp,'Wire',2016,1200,5)
