"""Interior of 1996 UAZ patrol. Coordinates are millimetres. Run in Blender 4.4."""
import bpy,bmesh,sys,math,json
from math import sin,cos,pi,radians,degrees
from mathutils import Vector as V,Matrix as M
from pathlib import Path
from mathutils.bvhtree import BVHTree
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Interior'
bpy.ops.wm.open_mainfile(filepath=str(out.parent/'Panels/UAZ-31512-UM_Panels_v1.blend'))
sc=bpy.context.scene
sc.frame_set(1)
panels={o.get('Panel','Body'):o for o in sc.objects}
coll=bpy.data.collections.new('Interior')
sc.collection.children.link(coll)
def mat(name,rgb,metal=.08,rough=.57):
    m=bpy.data.materials.new('UM • '+name)
    m.diffuse_color=(*rgb,1)
    m.metallic=metal
    m.roughness=rough
    m.use_nodes=True
    shader=m.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value=m.diffuse_color
    shader.inputs['Roughness'].default_value=rough
    shader.inputs['Metallic'].default_value=metal
    return m
paint=mat('Эмаль салона',(.28,.335,.325),.25,.4)
edge=mat('Светлая эмаль',(.44,.49,.455),.19,.43)
steel=mat('Гальваника',(.38,.425,.436),.76,.29)
iron=mat('Чернёный металл',(.073,.086,.084),.62,.35)
rubber=mat('Резина',(.026,.029,.03),.02,.76)
matting=mat('Коврик',(.058,.063,.06),.03,.82)
vinyl=mat('Дерматин',(.096,.081,.064),.02,.52)
piping=mat('Кант обивки',(.164,.138,.102),.06,.53)
pad=mat('Набивка',(.124,.107,.081),.02,.48)
card=mat('Карты',(.117,.128,.116),.04,.63)
bak=mat('Эбонит',(.03,.025,.02),.04,.28)
red=mat('Рубин',(.56,.024,.016),.1,.28)
amber=mat('Янтарь',(.82,.34,.036),.14,.28)
green=mat('Изумруд',(.021,.23,.085),.15,.28)
blue=mat('Синий',(.048,.179,.46),.15,.28)
def mesh(name,verts,faces,m,parent=None,pivot=None,smooth=38):
    origin=V(pivot) if pivot is not None else sum(verts,V())/len(verts)
    d=bpy.data.meshes.new('UM '+name)
    d.from_pydata([(p-origin)*.001 for p in verts],[],faces)
    d.update()
    assert not d.validate(),name
    bm=bmesh.new()
    bm.from_mesh(d)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    if bm.calc_volume(signed=True)<0:bmesh.ops.reverse_faces(bm,faces=list(bm.faces))
    bm.normal_update()
    for f in bm.faces:f.smooth=True
    for e in bm.edges:
        assert e.is_manifold,(name,e)
        e.smooth=e.calc_face_angle()<radians(smooth)
    bm.to_mesh(d);bm.free()
    o=bpy.data.objects.new('IN • '+name,d)
    coll.objects.link(o)
    d.materials.append(m)
    o.color=m.diffuse_color
    o["assembly"]=section
    o.show_wire=o.show_all_edges=True
    o.location=.001*origin
    if parent:
        o.parent=panels[parent]
        o.matrix_parent_inverse=o.parent.matrix_world.inverted()
    return o

def solid(name,rings,m,parent=None,pivot=None,loop=False,smooth=38):
    n=len(rings[0]);h=len(rings)
    assert n%4==0 or n==6,name
    verts=[V(p) for r in rings for p in r]
    faces=[]
    for j in range(h if loop else h-1):
        a,b=j*n,(j+1)%h*n
        for i in range(n):
            t=(i+1)%n
            faces.append((a+i,a+t,b+t,b+i))
    if not loop:
        for start in [0,n*(h-1)]:
            if n==6:
                faces += [[start+t for t in f] for f in [(0,1,2,3),(3,4,5,0)]]
                continue
            # Regular square grid cap with the same boundary as the profile.
            k=n//4
            edge=lambda i:start+i%n
            g={}
            for t in range(k+1):
                g[t,0]=edge(t);g[k,t]=edge(k+t);g[k-t,k]=edge(2*k+t);g[0,k-t]=edge(3*k+t)
            pt=lambda i,j:verts[g[i,j]]
            for i in range(1,k):
                for j in range(1,k):
                    u=i/k;v=j/k
                    p=pt(i,0).lerp(pt(i,k),v)+pt(0,j).lerp(pt(k,j),u)-pt(0,0).lerp(pt(k,0),u).lerp(pt(0,k).lerp(pt(k,k),u),v)
                    g[i,j]=len(verts);verts.append(p)
            for i in range(k):
                for j in range(k):
                    faces.append((g[i,j],g[i+1,j],g[i+1,j+1],g[i,j+1]))
    return mesh(name,verts,faces,m,parent,pivot,smooth)

def rect(a,b,r):
    a/=2;b/=2
    if r<=0:return [(-a,-b),(a,-b),(a,b),(-a,b)]
    r=min(r,a*.88,b*.88)
    q=[]
    for i,(u,v) in enumerate([(-1,-1),(1,-1),(1,1),(-1,1)]):
        for j in [0,1,2]:
            t=pi+i*pi/2+j*pi/4
            q.append((u*(a-r)+r*cos(t),v*(b-r)+r*sin(t)))
    return q[1:]+q[:1]

def box(name,p,sz,m,r=0,axis=2,tilt=0,parent=None):
    a,b,c=(axis+1)%3,(axis+2)%3,axis
    def point(u,v,w):
        t=V();t[a]=u;t[b]=v;t[c]=w
        return V(p)+M.Rotation(radians(tilt),3,'X')@t
    return solid(name,[[point(u,v,w) for u,v in rect(sz[a],sz[b],r)] for w in (-sz[c]/2,sz[c]/2)],m,parent,smooth=49)
def rod(name,p,q,r,m,n=8,parent=None,r2=None):
    if n==8 and r<=8:n=6
    p,q=V(p),V(q)
    axis=(q-p).normalized()
    u=axis.orthogonal().normalized();v=axis.cross(u)
    rings=[[a+rad*(u*cos(2*pi*i/n)+v*sin(2*pi*i/n)) for i in range(n)] for a,rad in [(p,r),(q,r2 or r)]]
    return solid(name,rings,m,parent,smooth=51)
def link(name,p,q,w,d,m,parent=None):
    p,q=V(p),V(q)
    z=(q-p).normalized()
    x=V((1,0,0)) if abs(z.x)<.8 else V((0,1,0))
    y=z.cross(x).normalized();x=y.cross(z)
    return solid(name,[[o+x*u+y*v for u,v in rect(w,d,0)] for o in (p,q)],m,parent)
def padseat(name,center,w,l,h,r,m,rot=0):
    R=M.Rotation(radians(rot),3,'X')
    rings=[]
    for z,b in [(-.5,30),(-.32,6),(.2,0),(.43,18),(.5,43)]:
        rings.append([V(center)+R@V((u,v,z*h)) for u,v in rect(w-b,l-b,r)])
    return solid(name,rings,m,smooth=57)
def torus(name,c,axis,r,depth,m,n=24,k=6):
    axis=V(axis).normalized()
    u=V((1,0,0));v=axis.cross(u)
    return solid(name,[[V(c)+(u*cos(i*2*pi/n)+v*sin(i*2*pi/n))*(r+depth*cos(j*2*pi/k))+axis*depth*sin(j*2*pi/k) for i in range(n)] for j in range(k)],m,loop=True,smooth=68)
section='Настил'
# Floor, toe board, marine rubber lattice, and rear raised deck.
box('Пол кабины',(0,39,507),(1656,1354,38),iron)
box('Настил кабины',(0,41,530),(1630,1266,9),matting)
# Keep the raised rear deck behind the spare and extend the flat cab floor.
box('Задний порог',(0,700,568),(1626,68,122),paint)
box('Пол фургона',(0,1250,606),(1108,1064,54),iron)
box('Резиновый настил',(0,1244,635),(1090,1064,8),matting)
for s in (1,-1):
    section='Настил'
    for y,width,length in [(650,263,96),(1708,175,135)]:
        box('Угол настила',(s*(554+width/2),y,608),(width,length,50),iron)
    box('Накладка порога',(s*796,44,536),(58,1271,8),steel)
    box('Ковёр',(s*461,-314,538),(482,434,8),rubber,29)
    for i in range(7):
        box('Рифление',(s*(289+i*57),-362,544),(13,275,4),matting)
    section='Лавка '+('L' if s>0 else 'R')
    # Tool lockers and narrow longitudinal seats along the raised tubs.
    box('Рундук',(s*518,1242,749),(72,993,211),paint)
    box('Крышка рундука',(s*625,1222,868),(360,1031,22),iron,24)
    padseat('Лавка',(s*623,1215,929),379,1024,106,38,vinyl)
    for y in [890,1060,1230,1400,1570]:
        box('Шов лавки',(s*625,y,982),(301,5,3),piping)
    box('Спинка лавки',(s*738,1353,1176),(93,737,255),vinyl,33,0)
    for z in [1110,1177,1244]:box('Сварной шов',(s*691,1342,z),(4,686,6),piping)
    for y in [1017,1658]:box('Опора спинки',(s*781,y,1123),(36,37,473),iron)
    box('Поручень над лавкой',(s*706,1345,1506),(21,607,23),steel)
    for y in (1050,1640):box('Отвод поручня',(s*744,y,1506),(71,22,23),steel)
section='Перегородка'
# Ventilated partition follows the belt line and the high metal roof.
solid('Перегородка • цоколь',[[(-w,184,z),(w,184,z),(w,217,z),(-w,217,z)] for z,w in [(535,698),(924,698),(1020,698),(1342,698)]],paint)
for s in [1,-1]:
    solid('Перегородка • простенок',[[(s*x,y,z) for x,y in [(244,184),(w,184),(w,217),(244,217)]] for z,w in [(1342,698),(1716,698)]],paint)
    box('Упор',(s*488,229,1527),(351,49,185),vinyl,31,1)
    box('Стойка решётки',(s*249,202,1530),(28,56,396),edge)
    box('Усилитель перегородки',(s*453,222,1271),(590,19,28),edge)
# Vertical tracks along the headliner avoid tiny acute faces near the crown.
crown=[(0,0,1989),(237,234,1984),(451,447,1973),(583,577,1960),(665,646,1930),(698,671,1916)]
solid('Перегородка • свод',[[(x,184,1716),(x,217,1716),(u,217,z),(u,184,z)] for x,u,z in [(-a,-b,h) for a,b,h in crown[:0:-1]]+crown],paint)
for z in [1346,1713]:box('Рамка решётки',(0,202,z),(523,56,24),edge)
for x in range(-200,201,50):rod('Прут перегородки',(x,201,1357),(x,201,1702),7,iron,8)
section='Держатель запаски'
box('Кронштейн запаски',(0,225,936),(189,20,236),iron)
rod('Вал запаски',(0,228,945),(0,477,945),24,steel,12)
rod('Шайба запаски',(0,468,945),(0,481,945),74,iron,12)
rod('Зажим запаски',(0,481,945),(0,502,945),22,steel)
# Recess the middle behind the backs. Return both ends to the B pillars
# so the partition stays clear of the moving rear window guards.
for o in coll.objects:
    if o['assembly'] in ('Перегородка','Держатель запаски'):
        o.location.y+=.176
section='Возвраты перегородки'
for s in (-1,1):
    box('Боковина перегородки',(s*697,276,1126),(18,192,1184),paint)
    solid('Крыло перегородки',[[(s*x,y,z) for x,y in [(680,184),(w,184),(w,217),(680,217)]]
        for z,w in [(535,845),(924,845),(1020,803),(1342,785),(1716,739),(1794,710)]],paint)
    solid('Стык с крышей',[[(s*x,y,z) for x,z in [(688,1715),(706,1715),(684,1898),(673,1904)]]
        for y in (184,389)],paint)
section='Передние сиденья'
# Separate front seats, painted tubular supports and welded pleats.
for s in (1,-1):
    section='Кресло '+('L' if s>0 else 'R')
    x=s*439
    for u in (-169,169):
        box('Салазки',(x+u,-116,557),(39,476,34),iron)
        for y in (-290,54):rod('Нога кресла',(x+u,y,569),(x+u,y,728),14,iron)
        rod('Рама сиденья',(x+u,-317,722),(x+u,90,722),17,iron)
    padseat('Подушка',(x,-119,778),473,452,121,54,vinyl,4)
    padseat('Спинка',(x,132,1043),472,541,70,47,vinyl,82)
    box('Вставка сиденья',(x,-110,838),(346,336,12),pad,27,2,4)
    box('Вставка спинки',(x,94,1051),(354,13,396),pad,27,1,-8)
    for u in [-135,-81,-27,27,81,135]:
        box('Шов сиденья',(x+u,-112,845),(4,298,3),vinyl,tilt=4)
        box('Шов спинки',(x+u,86,1051),(4,3,354),vinyl,tilt=-8)
    box('Розетка ремня',(s*182,15,794),(42,49,96),rubber,8)
    box('Фиксатор ремня',(s*182,15,844),(31,25,8),red)
for o in coll.objects:
    if o['assembly'].startswith('Кресло '):
        o.location.y+=.157
section='Торпедо'
# The dashboard is based on the 3151 / 31512 layout in the UAZ manual,
# ch. 3, fig. 3.3. Indicator art, dimensions, and odometer are reconstructions.
solid('Моторный щит',[[(-728,-621,z),(728,-621,z),(790,-587,z),(-790,-587,z)] for z in (520,1230)],paint)
for s in (1,-1):
    box('Щека щита',(s*794,-597,764),(62,52,470),paint)
    link('Уклон пола',(s*436,-590,687),(s*436,-507,537),616,16,matting)
# The shallower dash leaves space for flexed knees without moving the firewall.
solid('Торпедо',[[(x,y,z) for y,z in [(-592,993),(-503,993),(-471,1003),(-451,1026),(-451,1220),(-463,1242),(-505,1256),(-592,1256)]] for x in (-761,761)],paint,smooth=38)
box('Накладка торпедо',(0,-522,1258),(1518,132,15),card,24)
for s in (-1,1):
    box('Щель обдува',(s*399,-555,1267),(298,19,4),rubber,8)
    box('Кожух сопла',(s*399,-538,1270),(306,14,9),iron)
box('Планка рукояток',(0,-447,1008),(366,31,53),paint,11,1)
section='Приборы'
box('Блок приборов',(-48,-399,1143),(312,17,100),iron,17,1)
box('Лицевая панель',(-48,-389,1143),(299,5,85),paint,13,1)
for x in [-182,86]:
    for z in [1113,1173]:rod('Винт щитка',(x,-388,z),(x,-382,z),4,steel)

def dial(x,z,r,i):
    y=-405 if i==0 else -386
    n=20 if not i else 12
    rod('Стакан прибора',(x,y-1,z),(x,y+11,z),r+7,iron,n)
    rod('Рант прибора',(x,y+11,z),(x,y+17,z),r+5,steel,n,r2=r+3)
    m=mat(('Спидометр','Топливо','Температура','Давление','Амперметр')[i],(.039,.042,.037),.05,.31)
    m.use_nodes=True
    nd=m.node_tree.nodes
    image=bpy.data.images.load(str(out/f'Dial{i}.png'))
    image.pack()
    tex=nd.new('ShaderNodeTexImage');tex.image=image
    tex.location=(-530,370)
    m.node_tree.links.new(tex.outputs['Color'],nd.get('Principled BSDF').inputs['Base Color'])
    nd.active=tex
    d=rod(m.name,(x,y+17,z),(x,y+19,z),r,m,n)
    uv=d.data.uv_layers.new(name='Print')
    for loop in d.data.loops:
        p=d.data.vertices[loop.vertex_index].co
        uv.data[loop.index].uv=(.5-500*p.x/r,.5+500*p.z/r)

dial(171,1149,56,0)
for i,x in enumerate((54,-14,-82,-150)):dial(x,1143,24,i+1)
for i,x in enumerate([47,0,-47,-94,-141]):
    rod('Оправа индикатора',(x,-405,1214),(x,-392,1214),11,iron)
    rod('Сигнал',(x,-392,1214),(x,-388,1214),8,[red,amber,green,blue,red][i],8,r2=7)
section='Управление'
for i,x in enumerate((140,90,40,-10,-60,-110,-155,-200,-235,-270)):
    z=1044 if i<3 else 1014
    y=-405 if i<3 or x < -170 else -385
    rod('Шайба',(x,y,z),(x,y+5,z),13,steel)
    rod('Тяга',(x,y+5,z),(x,y+26,z),5,iron)
    rod('Переключатель',(x,y+24,z),(x,y+41,z),13,red if i==0 else bak,8,r2=16)
section='Ящик и поручень'
# Passenger grab rail and glove compartment.
box('Зазор вещевого ящика',(-492,-403,1136),(403,7,161),rubber,18,1)
box('Ящик',(-492,-397,1136),(392,8,152),paint,14,1)
box('Язык замка',(-492,-388,1180),(78,11,25),iron,8,1)
rod('Замок ящика',(-492,-381,1180),(-492,-371,1180),9,steel)
for x in (-685,-304):
    rod('Упор поручня',(x,-402,1032),(x,-323,1032),13,iron)
    rod('Розетка поручня',(x,-405,1032),(x,-397,1032),19,steel)
rod('Поручень',(-697,-323,1032),(-292,-323,1032),14,iron,12)
rod('Обмотка поручня',(-648,-323,1032),(-340,-323,1032),18,bak,12)
for i in range(6):box('Вентиляция',(581,-402,1192-i*18),(206,6,9),iron)
# Recess the metal dash and controls ahead of the knees. Keep the
# firewall, heater and toe boards in their original positions.
for o in coll.objects:
    if o['assembly'] in ('Приборы','Управление','Ящик и поручень'):
        o.location.y-=.046
section='Отопитель'
# Centre heater and raised transmission housing.
box('Отопитель',(0,-490,859),(349,217,225),iron,28,1)
box('Решётка печки',(0,-376,869),(309,15,154),rubber,18,1)
for z in [814,836,858,880,902,924]:box('Ламель',(0,-365,z),(287,14,7),card,tilt=14)
for s in (-1,1):box('Дефлектор',(s*178,-472,818),(97,111,104),iron,12,0)
section='Тоннель'
solid('Тоннель трансмиссии',[[(x,y,z) for x,z in [(-188,526),(-185,577),(-157,h-11),(-129,h),(129,h),(157,h-11),(185,577),(188,526)]] for y,h in [(-573,717),(-362,711),(-114,677),(182,631)]],card,smooth=46)
section='Рычаги'
for j,(x,y,z,X,Y,Z) in enumerate([(82,-322,706,56,-175,989),(-71,-357,711,-85,-260,918),(-56,-183,689,-96,-85,864)]):
    rod('Манжета',(x,y,z-15),(x,y,z+22),44,rubber,12,r2=27)
    rod('Пыльник',(x,y,z+20),(x,y+12,z+49),30,rubber,r2=14)
    rod('Рычаг КПП' if j==0 else 'Рычаг раздатки',(x,y+9,z+38),(X,Y,Z),8,steel)
    solid('Рукоятка',[[V((X+r*cos(i*pi/4),Y+r*sin(i*pi/4),Z+k)) for i in range(8)] for k,r in [(-31,11),(-19,22),(2,25),(13,19),(16,12)]],bak,smooth=56)
section='Ручник'
# Handbrake mounted on the right of the driver's seat.
box('Основание ручника',(101,33,656),(61,92,62),iron,12)
link('Ручник',(101,40,678),(112,-120,825),21,17,iron)
rod('Ручка тормоза',(112,-117,823),(117,-186,881),16,bak)
rod('Кнопка тормоза',(117,-186,881),(117,-193,887),8,steel)
section='Педали'
# Driver station. The separate steering rim origin coincides with the shaft.
for x,w,h in [(596,71,63),(465,71,63),(302,47,105)]:
    link('Педаль',(x,-595,847),(x,-501,687),21,13,iron)
    box('Накладка педали',(x,-494,688),(w,18,h),rubber,11,1,36)
    for k in (-13,0,13):
        box('Рифление педали',(x+k,-485,695),(5,5,h-12),matting,tilt=36)
section='Колонка'
hub=V((439,-264,1300))
shaft=V((0,.663,.749)).normalized()
rod('Вал руля',hub-shaft*503,hub-shaft*89,23,iron,12)
rod('Кожух колонки',hub-shaft*182,hub-shaft*37,42,bak,12)
rod('Подрулевой',(439,-331,1227),(662,-331,1252),7,iron)
rod('Ручка подрулевого',(612,-331,1247),(671,-331,1253),15,bak)
section='Руль'
wheel=torus('Руль',hub,shaft,194,13,bak,32,8)
wheel['axis']=list(shaft)
rod('Ступица руля',hub-shaft*70,hub+shaft*5,45,bak,16)
for s in (-1,1):
    # two swept spokes
    solid('Спица',[[hub+V((s*dx,0,0))+shaft*off+V((0,.749,-.663))*u+shaft*v for u,v in rect(w,15,0)] for dx,off,w in [(45.1,-19,52),(75,-13,36),(181,-1,25)]],bak)
rod('Кольцо клаксона',hub+shaft*5,hub+shaft*11,44,steel,16)
rod('Сигнал',hub+shaft*11,hub+shaft*23,40,bak,16,r2=36)
rod('Кнопка сигнала',hub+shaft*23,hub+shaft*24,26,iron,12)
section='Карта'
# Upholstery follows the inner rails of each accepted moving panel, including
# the angled bottom edge. Keep out of the side glass and hinge sweeps.
for key in ['FL','FR','RL','RR','Tail']:
    section="Карта "+key
    o=panels[key]
    sign=1 if key[-1]=='L' else -1
    front=key[0]=='F'
    tail=key=='Tail'
    d=o.data
    offset=len(d.vertices)//2
    path=[]
    for j in range(5 if tail else 8):
        pts=[(o.matrix_world@v.co)*1000 for v in d.vertices[offset+j*7:offset+j*7+7]]
        l,r=pts[0].copy(),pts[-1].copy()
        if j==0:
            l.z+=28;r.z+=28
            if not tail:r.y+=10
        if j==(4 if tail else 7):
            l.z-=20;r.z-=20
        if tail:
            l.x+=27;r.x-=27
            l.y-=3;r.y-=3
            depth=V((0,-15,0))
        else:
            l.y+=32;r.y-=32
            l.x-=sign*4;r.x-=sign*4
            depth=V((-sign*15,0,0))
        path.append([l,r,r+depth,l+depth])
    solid('Карта '+key,path,card,key)
    if tail:
        for z in [765,973,1170]:box('Штамповка двери',(0,1773,z),(695,17,26),paint,parent=key)
        continue
    y=-269 if front else 552
    x=sign*782
    box('Накладка '+key,(x,y,1110),(19,555,153),vinyl,23,0,parent=key)
    for k in (-95,95):
        rod('Опора ручки',(x,y+k,1083),(sign*711,y+k,1083),13,iron,8,key)
    rod('Внутренняя ручка '+key,(sign*711,y-105,1083),(sign*711,y+105,1083),16,bak,8,key)
    rod('Ось замка',(x,y+187,1144),(sign*751,y+187,1144),23,steel,12,key)
    link('Ручка замка',(sign*746,y+187,1144),(sign*737,y+110,1155),13,18,iron,key)
    for z in (705,794,881):
        a,b=(-504,-101+(z-705)*.59) if front else (314,671+(z-705)*.57)
        box('Выдавка карты',(sign*823,(a+b)/2,z),(12,b-a,19),vinyl,parent=key)
section='Обшивка'
# Static interior returns cover the gap between the stamped outer skin and
# the inner surfaces of the pillars. The ceiling remains the original shell.
for s in (1,-1):
    solid('Облицовка центральной стойки',[[V((s*(x+d),y,z)) for d,y in [(-18,a),(6,a),(6,b),(-18,b)]] for x,a,b,z in [
        (831,-131,226,536),(833,-39,226,674),(833,53,226,819),(833,113,226,927),(787,151,226,1012),
        (782,166,229,1242),(731,166,229,1660),(715,166,229,1794)]],paint)
    solid('Облицовка заднего крыла',[[V((s*(x+d),y,z)) for d,y in [(-13,a),(6,a),(6,1675),(-13,1675)]] for x,a,z in [(833,888,933),(798,955,1040),(786,994,1234),(745,825,1611),(721,749,1794)]],paint)
    box('Задняя стенка',(s*559,1770,1192),(263,24,1109),paint)
    box('Порог фургона',(s*478,1715,627),(127,117,23),steel)
    box('Боковина проёма',(s*800,-579,771),(45,39,458),paint)
box('Накладка порога фургона',(0,1729,636),(823,108,8),steel)
# The exterior roof is a single-sided shell. Form a thin continuous liner
# under the crown, returning to the upper window and door flanges.
section='Потолок'
def headliner():
    stations=[(-410,1778),(-395,1814),(-381,1852),(-298,1883),(-132,1915),(54,1948),
              (336,1975),(710,1975),(1080,1975),(1395,1970),(1610,1952),
              (1713,1914),(1750,1860),(1760,1820),(1769,1780)]
    profile=[(-718,0),(-712,.21),(-701,.44),(-680,.66),(-649,.79),(-482,.93),(-244,.98),
             (0,1),(244,.98),(482,.93),(649,.79),(680,.66),(701,.44),(712,.21),(718,0)]
    lower=[]
    for y,z in stations:
        for x,t in profile:
            # Pull the four corners into the rounded windscreen and rear header.
            k=max(0,(abs(x)-625)/93)
            front=max(0,(-275-y)/135)
            rear=max(0,(y-1650)/119)
            edge=1798-27*front-31*rear
            lower.append(V((x*(1-.027*k*front),y+k*(56*front-53*rear),edge+(z-edge)*t)))
    count=len(lower)
    width=len(profile)
    faces=[]
    for i in range(count-width):
        if (i+1)%width:
            quad=(i,i+1,i+width+1,i+width)
            faces.extend([quad,tuple(j+count for j in reversed(quad))])
    rim=[*range(width),*range(2*width-1,count,width),*range(count-2,count-width-1,-1),*range(count-2*width,0,-width)]
    faces.extend((a,b,b+count,a+count) for a,b in zip(rim,rim[1:]+rim[:1]))
    mesh('Обивка потолка',lower+[v+V((0,0,13)) for v in lower],faces,card,smooth=56)
headliner()
section='Зеркало'
mirror=mat('Салонное зеркало',(.23,.306,.32),.93,.085)
box('Пятка зеркала',(0,-420,1779),(92,19,40),iron,10,1,-23)
rod('Вынос зеркала',(0,-413,1778),(0,-315,1694),10,iron)
box('Оправа зеркала',(0,-312,1690),(222,29,76),bak,18,1,7)
box('Полотно зеркала',(0,-296,1692),(208,5,62),mirror,15,1,7)
section='Козырьки'
for s in (-1,1):
    box('Козырёк',(s*403,-319,1803),(399,24,111),card,24,1,19)
    rod('Петля козырька',(s*627,-304,1768),(s*191,-304,1768),9,iron)
    for x in (203,612):link('Шарнир козырька',(s*x,-410+12*(x/672)**2,1780),(s*x,-304,1769),16,16,iron)
sc.frame_set(1)
bpy.context.view_layer.update()
# Pack disconnected repetitions into coherent mesh groups, preserving
# individual UV gauges and keeping touching subassemblies as separate objects.
def batch_groups():
    groups={}
    geometry={}
    for o in list(coll.objects):
        if o.data.uv_layers:continue
        vs=[o.matrix_world@v.co for v in o.data.vertices]
        coordinates=set(tuple(round(x,5) for x in v) for v in vs)
        tree=BVHTree.FromPolygons(vs,[tuple(f.vertices) for f in o.data.polygons])
        geometry[o]=(coordinates,tree)
        sets=groups.setdefault(o['assembly'],[])
        def conflicts(b):
            c,t=geometry[b]
            return not coordinates.isdisjoint(c) or bool(tree.overlap(t))
        for group in sets:
            if not any(conflicts(x) for x in group):
                group.append(o)
                break
        else:sets.append([o])
    bpy.ops.object.select_all(action='DESELECT')
    for section,sets in groups.items():
        for j,group in enumerate(sets):
            target=group[0]
            if len(group)>1:
                for o in group:o.select_set(True)
                bpy.context.view_layer.objects.active=target
                bpy.ops.object.join()
                target.select_set(False)
            target.name='IN • '+section+(' '+str(j+1) if j else '')
            target.data.name=target.name
            if target.parent:
                target.matrix_parent_inverse=target.parent.matrix_world.inverted()
batch_groups()
bpy.context.view_layer.objects.active=panels['Body']
bpy.context.view_layer.update()
for obj in coll.objects:obj.select_set(False)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Interior.blend'),compress=True)
print('Interior',len(coll.objects),sum(len(o.data.polygons) for o in coll.objects))
