"""UMZ-4178 installation, 1996 patrol UAZ. Coordinates are millimetres. Run in Blender 4.4."""
import bpy,bmesh,sys,math,json
from math import sin,cos,pi,radians,degrees
from mathutils import Vector as V,Matrix as M
from pathlib import Path
from mathutils.bvhtree import BVHTree
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Bay'
bpy.ops.wm.read_factory_settings(use_empty=True)
out.mkdir(exist_ok=True)
sc=bpy.context.scene
sc.frame_set(1)
coll=bpy.data.collections.new('Bay')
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
paint=mat('Моторный отсек',(.28,.335,.325),.25,.4)
steel=mat('Гальваника',(.38,.425,.436),.76,.29)
iron=mat('Чернёный металл',(.073,.086,.084),.62,.35)
rubber=mat('Резина',(.026,.029,.03),.02,.76)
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
    o=bpy.data.objects.new('BAY • '+name,d)
    coll.objects.link(o)
    d.materials.append(m)
    o.color=m.diffuse_color
    o['assembly']=section
    o.show_wire=False;o.show_all_edges=True
    o.location=.001*origin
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
            # Parallel chords across circular ends avoid the heavy square
            # grid on the many small pipes, pulleys and reservoirs.
            if n>=8 and section!='Каркас капота':
                centre=sum(verts[start:start+n],V())/n
                radii=[(v-centre).length for v in verts[start:start+n]]
                if max(radii)-min(radii)<.001:
                    faces.extend([[start+i,start+i+1,start+n-2-i,start+n-1-i] for i in range(n//2-1)])
                    continue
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
    o=mesh(name,verts,faces,m,parent,pivot,smooth)
    if n==4 and smooth in (51,65):
        # Radial shading on slender cables. Keep the end rings sharp.
        for e in o.data.edges:
            if e.vertices[0]//4!=e.vertices[1]//4:e.use_edge_sharp=False
        o.data.update()
    return o

def rect(a,b,r):
    a/=2;b/=2
    if r<=0:return [(-a,-b),(a,-b),(a,b),(-a,b)]
    r=min(r,a*.88,b*.88)
    q=[]
    for i,(u,v) in enumerate([(-1,-1),(1,-1),(1,1),(-1,1)]):
        for j in [0,1,2]:
            t=pi+i*pi/2+j*pi/4
            q.append((u*(a-r)+r*cos(t),v*(b-r)+r*sin(t)))
    # Chamfered corners on small housings avoid three edges per corner.
    if section!='Каркас капота' and (b<82 or a<70):
        return [v for i,v in enumerate(q) if i%3!=1]
    return q[1:]+q[:1]

def box(name,p,sz,m,r=0,axis=2,tilt=0,parent=None):
    if r and section!='Каркас капота' and (max(sz)<105 or min(sz)<15):r=0
    if name in ('Поддон','Блок','Полка АКБ','Прокладка'):r=0
    a,b,c=(axis+1)%3,(axis+2)%3,axis
    def point(u,v,w):
        t=V();t[a]=u;t[b]=v;t[c]=w
        return V(p)+M.Rotation(radians(tilt),3,'X')@t
    return solid(name,[[point(u,v,w) for u,v in rect(sz[a],sz[b],r)] for w in (-sz[c]/2,sz[c]/2)],m,parent,smooth=49)
def rod(name,p,q,r,m,n=8,parent=None,r2=None):
    # Preserve round silhouettes on the larger fittings. Four sides suffice
    # for the tiny cable ends and studs below a centimetre in radius.
    if section!='Каркас капота':
        n=min(n,4 if r<=8 else 6 if r<=24 else 8 if r<=105 else 12)
        if n==4:r*=1.13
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
graphite=mat('Фильтр',(.051,.064,.061),.48,.3)
al=mat('Алюминий',(.385,.396,.367),.66,.35)
cast=mat('Литьё',(.188,.217,.22),.64,.49)
oxide=mat('Коллектор',(.219,.123,.082),.52,.62)
cap=mat('Клемма',(.54,.048,.024),.04,.45)
ceramic=mat('Керамика',(.662,.634,.50),.15,.42)
lead=mat('Провод',(.21,.10,.045),.13,.51)
# Extra finishes sort after the packed maps. Keep the existing texture indices.
def finish(label,colour,metal,rough):
    m=mat(label,colour,metal,rough)
    m.name='ЭМ • '+label
    return m
blue=finish('Синяя эмаль',(.014,.069,.235),.32,.32)
amber=finish('Изоляция',(.68,.35,.052),.07,.42)
fluid=finish('Тосол',(.087,.356,.309),.07,.44)
def hose(name,path,r,m=rubber,n=6):
    # Transport a polygonal profile around successive bends without twisting.
    if r<=9:
        n=4
        r*=1.12
    else:n=min(n,8)
    pts=list(map(V,path))
    ds=[(b-a).normalized() for a,b in zip(pts,pts[1:])]
    axis=[ds[0]]+[(a+b).normalized() for a,b in zip(ds,ds[1:])]+[ds[-1]]
    u=axis[0].orthogonal().normalized()
    rings=[]
    for i,(p,z) in enumerate(zip(pts,axis)):
        if i:u=axis[i-1].rotation_difference(z)@u
        v=z.cross(u)
        rings.append([p+r*(u*cos(j*2*pi/n)+v*sin(j*2*pi/n)) for j in range(n)])
    return solid(name,rings,m,smooth=65 if n<=6 else 48)
def spin(name,p,axis,profile,m,n=12):
    n=min(n,8 if max(r for _,r in profile)<110 else 12)
    a=V(axis).normalized();u=a.orthogonal().normalized();v=a.cross(u)
    return solid(name,[[V(p)+a*d+r*(u*cos(i*2*pi/n)+v*sin(i*2*pi/n)) for i in range(n)] for d,r in profile],m,smooth=44)
def clamp(p,q,r,m=steel):
    return rod('Хомут',p,q,r,m,8)
def plug(p,r=8,m=steel):
    x,y,z=p
    rod('Головка болта',(x,y,z-2),(x,y,z+6),r,m,6)
Z=(0,0,1);Y=(0,1,0);X=(1,0,0)
section='Отсек'
box('Щит моторный',(0,-632,863),(1334,19,713),paint)
# Boxed wheel housings and pressed shoulders. The stepped lower tray leaves a
# deep central well around the block but closes the view down to the road.
for s in [-1,1]:
    # Build thin shells separately so the tops can be crowned longitudinally.
    sections=[(-1701,805),(-1530,855),(-1355,899),(-1050,900),(-860,874),(-640,817)]
    for j in range(3):
        rings=[]
        for y,z in sections:
            line=[(365,542),(410,z-111),(529,z),(682,z)]
            (a,b),(c,d)=line[j:j+2]
            rings.append([(s*x,y,h) for x,h in [(a,b),(c,d),(c+9,d-12),(a+9,b-12)]])
        solid('Щиток арки',rings,paint,smooth=32)
    box('Верхний борт',(s*677,-1176,892),(22,1070,224),paint)
    box('Отбортовка',(s*659,-1176,999),(52,1066,13),paint)
    box('Уплотнитель',(s*650,-1176,1007),(13,1040,8),rubber)
    for y in [-1600,-1470,-1010,-760]:
        plug((s*667,y,1006),7)
    for x in (556,612):
        hose('Ребро крыла',[(s*x,y,z+1) for y,z in sections[1:-1]],7,paint)
    box('Кожух оптики',(s*482,-1693,788),(357,46,375),iron)
    for y,z in [(-1478,868),(-963,888)]:
        link('Косынка',(s*664,y,986),(s*596,y,z),23,13,paint)
    for x in [133,303,532]:
        box('Выдавка щита',(s*x,-645,1066),(23,11,245),paint,9,1)
    box('Угол щита',(s*572,-652,975),(177,26,54),paint)
box('Нижняя защита',(0,-1176,538),(745,1080,13),iron)
box('Верхняя кромка щита',(0,-645,1204),(1278,15,20),rubber)
box('Рамка радиатора',(0,-1691,980),(1316,76,29),paint)
for s in [-1,1]:
    box('Подушка капота',(s*514,-1697,1000),(69,32,14),rubber,8)
    for i in range(3):
        box('Окно рамки',(s*(359+92*i),-1675,995),(67,26,3),iron,9)
section='Радиатор'
box('Радиатор',(0,-1634,793),(651,79,411),rubber)
for s in [-1,1]:
    box('Боковина',(s*331,-1634,796),(21,108,458),iron)
    box('Кронштейн',(s*418,-1648,878),(163,37,42),paint)
for i in range(-6,7):
    box('Пластины',(46*i,-1593,800),(7,6,350),iron)
box('Верхний бачок',(0,-1635,1014),(652,99,77),graphite,24,0)
box('Рант радиатора',(0,-1635,992),(674,110,12),steel)
for x in [-286,-202,-116,116,202,286]:
    plug((x,-1585,998),7)
spin('Горловина',(72,-1633,1049),Z,[(0,28),(22,28),(24,38),(33,38),(36,34)],al)
box('Барашек',(72,-1633,1085),(94,20,7),steel)
box('Предупреждение',(-139,-1632,1053),(131,48,3),ceramic)
box('Марка радиатора',(-139,-1647,1055),(117,7,2),oxide)
for i in range(3):box('Шкала',(-146,-1635+i*8,1055),(94-12*i,3,2),iron)
# Cast thermostat neck, main water hoses, radiator shroud and bypass.
spin('Термостат',(-29,-1350,922),Z,[(0,46),(62,46),(66,53),(79,53),(99,32),(117,31)],cast)
hose('Верхний патрубок',[(-29,-1354,1027),(-53,-1389,1047),(-109,-1430,1057),(-141,-1481,1058),(-147,-1538,1043),(-147,-1609,1020)],29,rubber,12)
clamp((-147,-1575,1031),(-147,-1560,1036),32)
clamp((-60,-1394,1048),(-72,-1403,1051),32)
hose('Нижний патрубок',[(257,-1608,642),(260,-1499,643),(206,-1427,653),(120,-1404,719),(44,-1397,836)],25,rubber,8)
solid('Диффузор', [[(r*cos(i*pi/6),y,854+r*sin(i*pi/6)) for i in range(12)]
      for y,r in [(-1595,225),(-1518,221),(-1518,215),(-1595,219)]],iron,loop=True,smooth=35)
section='Двигатель'
# UMZ-4178 inline four. The cast head, narrow rocker box and components on
# each side follow chapter 4 of the UAZ 31512 service manual (fig. 4.1).
box('Блок',(0,-1077,749),(288,552,232),cast,28)
box('Поддон',(0,-1070,598),(251,492,94),iron,21)
rod('Картер сцепления',(0,-804,731),(0,-644,731),188,cast,12,r2=141)
for s in (-1,1):
    for y in [-880,-1250]:link('Опора',(s*128,y,712),(s*379,y,583),64,57,iron)
box('Головка',(0,-1079,912),(292,571,95),al,22)
box('Прокладка',(0,-1079,963),(206,556,10),rubber,14)
solid('Крышка коромысел',[[ (x,y-1079,z) for x,y in rect(w,l,r)] for w,l,r,z in [(203,554,26,968),(176,548,39,1035),(145,512,41,1055)]],graphite,smooth=52)
for x in (-40,40):box('Штамповка',(x,-1021,1056),(13,315,6),iron)
rod('Маслозаливная горловина',(0,-1269,1054),(0,-1269,1089),34,cast)
rod('Крышка',(0,-1269,1089),(0,-1269,1106),42,graphite,12)
for y in [-1165,-906]:rod('Гайка',(0,y,1055),(0,y,1068),14,al,6)
rod('Шкив',(0,-1354,699),(0,-1418,699),84,iron,12)
rod('Насос',(0,-1356,855),(0,-1476,855),48,al,12)
rod('Вентилятор',(0,-1476,855),(0,-1530,855),61,iron,12)
for j in range(4):
    a=j*pi/2+.24
    link('Лопасть',(46*cos(a),-1500,855+46*sin(a)),(208*cos(a),-1500,855+208*sin(a)),19,60,graphite)
section='Впуск'
rod('Генератор',(212,-1186,758),(212,-1362,758),78,al,12)
rod('Шкив генератора',(212,-1362,758),(212,-1410,758),48,iron,12)
link('Ремень',(211,-1397,711),(0,-1397,619),14,10,rubber)
link('Ремень',(217,-1397,802),(0,-1397,914),14,10,rubber)
for y in [-1268,-1143,-1018,-893]:
    rod('Выпуск',(-144,y,882),(-244,y,831),23,oxide)
rod('Коллектор',(-244,-1276,831),(-244,-864,831),33,oxide)
rod('Приёмная труба',(-244,-868,830),(-248,-751,566),31,oxide)
for y in (-1180,-980):
    rod('Впуск',(-124,y,916),(-236,-1077,908),32,cast)
box('Карбюратор',(-236,-1077,956),(137,132,90),al,18)
# Cast features, plug seats and fasteners on the head.
for x in [-122,122]:
    for y in (-1317,-1206,-1080,-955,-840):plug((x,y,960),10,steel)
for y in (-1317,-1206,-1080,-955,-840):box('Прилив',(141,y,828),(14,24,76),cast)
box('Опора генератора',(169,-1276,792),(106,62,56),cast)
link('Натяжная планка',(100,-1326,858),(207,-1326,804),27,21,steel)
rod('Шкив насоса',(0,-1381,855),(0,-1415,855),60,iron,12)
link('Ремень',(-83,-1397,699),(-58,-1397,855),14,10,rubber)
for y in [-1337,-1226]:
    rod('Стяжка статора',(212,y,758),(212,y+12,758),81,cast,12)
for i in range(-1,2):
    a=i*pi/5
    rod('Статор',(212+76*sin(a),-1325,758+76*cos(a)),(212+76*sin(a),-1212,758+76*cos(a)),6,iron,6)
box('Ушко крышки',(0,-1269,1110),(59,12,10),steel)
section='Воздушный фильтр'
# Longitudinal filter case on the passenger side, with a removable front lid.
for y in [-1298,-1114]:
    box('Ложемент',(-452,y,874),(171,33,44),iron)
    link('Укосина фильтра',(-452,y,875),(-532,y,907),25,17,steel)
spin('Воздухоочиститель',(-424,-1372,997),Y,[(0,91),(11,123),(31,128),(292,128),(313,119),(321,91)],graphite,16)
for y,r,m in [(-1351,132,iron),(-1298,131,steel),(-1114,131,steel),(-1080,131,iron)]:
    rod('Лента фильтра',(-424,y-7,997),(-424,y+7,997),r,m,16)
for y in [-1298,-1114]:
    box('Замок ленты',(-484,y,1111),(34,22,18),cast)
    plug((-489,y,1118))
spin('Заборник',(-424,-1440,997),Y,[(0,54),(11,54),(14,44),(72,44)],iron)
rod('Раструб',(-424,-1441,997),(-424,-1444,997),42,rubber,12)
spin('Переходник',(-236,-1077,999),Z,[(0,61),(27,62),(42,71),(85,71),(101,51)],iron)
plug((-223,-1064,1100),12)
hose('Воздуховод',[(-424,-1200,1106),(-413,-1199,1142),(-379,-1193,1151),(-337,-1178,1146),(-300,-1154,1128),(-267,-1115,1092),(-247,-1084,1067)],37,rubber,12)
for a,b in [((-395,-1197,1147),(-385,-1195,1150)),((-278,-1128,1104),(-271,-1120,1097))]:
    rod('Обойма',a,b,41,steel,12)
for i in range(5):
    a,b,c=V((-379,-1193,1151)),V((-337,-1178,1146)),V((-300,-1154,1128))
    p,q=(a,b) if i<3 else (b,c)
    v=p.lerp(q,.19+(i%3)*.35)
    rod('Гофра',v,v+(q-p).normalized()*6,41,iron,12)
hose('Вентиляция картера',[(-398,-1116,1110),(-379,-1030,1117),(-347,-969,1102),(-292,-929,1097),(-142,-919,1084),(-84,-941,1063),(-62,-961,1041)],13,rubber,8)
rod('Штуцер',(-73,-950,1052),(-57,-968,1035),17,cast)
section='Аккумулятор'
box('Полка АКБ',(-484,-804,889),(302,214,24),iron,14)
for x in (-576,-396):link('Укосина',(x,-645,743),(x,-823,882),22,20,steel)
box('Моноблок',(-484,-804,984),(267,177,170),ceramic,12)
box('Крышка АКБ',(-484,-804,1078),(276,184,23),blue,10)
for x in range(-589,-371,42):rod('Пробка АКБ',(x,-808,1089),(x,-808,1096),14,iron,8)
for x,m in [(-588,steel),(-379,cap)]:
    rod('Вывод',(x,-863,1089),(x,-863,1116),13,steel)
    box('Клемма',(x,-868,1106),(39,46,16),m,9)
    plug((x,-863,1115))
box('Прижим АКБ',(-484,-759,1095),(306,19,12),steel)
for x in (-629,-339):
    rod('Шпилька',(x,-759,897),(x,-759,1110),5,steel)
    plug((x,-759,1100),10,iron)
hose('Масса',[(-588,-872,1107),(-620,-919,1102),(-638,-928,1076),(-647,-920,1000)],7)
hose('Плюсовой провод',[(-379,-879,1107),(-360,-917,1114),(-323,-927,1108),(-319,-913,1071),(-320,-897,977),(-282,-814,914),(-202,-791,749),(-157,-820,709)],8,cap)
section='Бачки'
for x,y,z,colour in [(-530,-1521,1021,fluid),(516,-1324,1052,ceramic)]:
    box('Полка бачка',(x,y,898),(184,151,15),iron)
    box('Бачок',(x,y,937),(154,127,76),colour,26)
    solid('Горловина', [[(x+a,y+b,h) for a,b in rect(w,d,r)] for h,w,d,r in
        [(974,154,127,26),(z-20,154,127,26),(z,101,93,26)]],ceramic)
    box('Лента',(x,y,962),(159,132,16),steel,27)
    rod('Крышка бачка',(x,y,z-1),(x,y,z+22),37,graphite,12)
    rod('Штуцер',(x+34,y-29,z-8),(x+34,y-29,z+14),8,al)
hose('Перелив',[(-496,-1550,1032),(-490,-1576,1054),(-465,-1602,1063),(-302,-1662,1066),(-153,-1673,1062),(-6,-1666,1064),(72,-1634,1061)],6)
hose('Омыватель',[(550,-1353,1062),(593,-1344,1082),(618,-1288,1077),(625,-1168,1032),(625,-927,1032),(637,-745,1087),(630,-638,1093)],5)
section='Гидравлика'
spin('Усилитель тормозов',(406,-800,981),Y,[(0,66),(19,109),(47,133),(116,133),(144,119),(164,78)],graphite,16)
rod('Обод',(406,-722,981),(406,-708,981),136,iron,16)
spin('ГТЦ',(406,-1015,981),Y,[(0,23),(14,32),(173,32),(192,50),(222,51)],cast)
rod('Привод сцепления',(565,-907,997),(565,-636,997),25,cast)
for x,y in [(406,-948),(406,-857),(565,-836)]:
    rod('Штуцер бачка',(x,y,992),(x,y,1046),18,steel)
    spin('Бачок гидропривода',(x,y,1032),Z,[(0,24),(12,37),(60,37),(68,27)],ceramic,8)
    rod('Пробка',(x,y,1099),(x,y,1118),31,rubber,12)
    hose('Трубка',[(x,y,985),(x-47,y,964),(x-57,y-18,917),(x-43,y-61,891),(x-54,y-96,848),(310,y-114,711)],4,steel)
hose('Вакуумный шланг',[(333,-773,1046),(309,-818,1072),(249,-839,1080),(145,-803,1074),(84,-769,1056),(-119,-765,1010),(-173,-831,979),(-187,-1027,918)],11)
section='Зажигание'
box('Привод распределителя',(173,-951,771),(90,68,71),cast)
spin('Трамблёр',(220,-981,750),Z,[(0,24),(138,24),(159,52),(184,53)],iron)
spin('Распределитель',(220,-981,932),Z,[(0,55),(45,55),(59,40)],oxide)
rod('Вакуумный регулятор',(245,-979,911),(322,-979,911),32,al)
for i,y in enumerate([-1268,-1143,-1018,-893]):
    rod('Свеча',(141,y,924),(176,y,944),10,ceramic)
    rod('Колпачок',(168,y,940),(191,y,965),13,rubber)
    x0=220+(26 if i in (0,3) else -26)
    y0=-981+(-25 if i<2 else 25)
    rod('Гнездо',(x0,y0,982),(x0,y0,1016),13,oxide)
    rod('Наконечник',(x0,y0,1007),(x0,y0,1028),11,rubber)
    h=1075-10*i
    hose('Свечной провод',[(x0,y0,1024),(x0+5,y0,1041),(x0+16,.7*y0+.3*y,h),(x0+11,.28*y0+.72*y,h-6),(218,y,1014),(188,y,962)],5,lead)
rod('Катушка',(188,-705,925),(188,-705,1095),43,steel,12)
box('Скоба катушки',(188,-660,1001),(90,54,24),iron)
rod('Контакт',(188,-705,1095),(188,-705,1131),19,oxide)
rod('Гнездо катушки',(220,-981,991),(220,-981,1033),13,rubber)
hose('Провод катушки',[(188,-705,1128),(201,-732,1157),(229,-795,1154),(250,-914,1125),(233,-963,1092),(220,-981,1027)],6,lead)
section='Электрооборудование'
box('Коммутатор',(-121,-674,1088),(153,63,107),al,12,1)
for x in range(-183,-51,18):box('Ребро теплоотвода',(x,-712,1091),(7,19,85),cast)
hose('Жгут',[(-558,-638,1159),(-531,-673,1163),(-278,-675,1165),(-34,-670,1161),(256,-667,1158),(545,-668,1164),(602,-716,1134),(609,-1045,954),(596,-1567,922),(537,-1681,856)],9)
for x in [-482,-327,-92,115,367,501]:
    box('Скоба жгута',(x,-661,1161),(14,44,28),steel)
hose('Питание',[(-115,-701,1049),(-52,-729,1028),(28,-715,1020),(121,-693,1031),(161,-701,1078)],5,amber)
hose('Провод генератора',[(241,-1209,805),(262,-1184,850),(311,-1161,879),(414,-1140,902),(530,-1124,939),(582,-1100,952),(609,-1045,957)],6,cap)
hose('Бензопровод',[(-243,-1064,985),(-279,-984,1000),(-292,-869,956),(-309,-781,914),(-312,-743,718),(-305,-740,540)],7)
spin('Фильтр топлива',(-291,-916,974),(0,1,-.38),[(0,9),(13,22),(65,22),(77,9)],amber,8)
# Clips, unions and supports where the harness and hydraulic lines meet
# the body. The brake lines disappear through a manifold on the chassis.
box('Распределитель трубок',(310,-1015,710),(49,161,53),cast,10)
link('Опора блока',(310,-1015,711),(387,-1015,656),53,17,iron)
for y in [-1062,-971,-950]:
    rod('Накидная гайка',(310,y,727),(317,y,749),9,oxide,6)
for x,y,z in [(625,-927,1032),(625,-1168,1032)]:
    box('Держатель трубки',(x+15,y,z-15),(40,12,43),iron)
box('Колодка генератора',(607,-1048,953),(42,51,37),rubber,8)
box('Опора колодки',(636,-1048,950),(76,24,17),steel)
rod('Вывод генератора',(241,-1223,807),(241,-1198,807),13,iron)
for x in [-556,-414]:
    box('Этикетка АКБ',(x,-733,1090),(73,21,2),ceramic)
    box('Плашка',(x,-733,1092),(56,7,3),cap if x>-500 else iron)
for x in [-119,119]:
    for y in [-1258,-1015]:
        box('Ухо головки',(x,y,969),(19,44,21),al,7)
        rod('Крепёж',(x-12,y,970),(x+12,y,970),8,iron)
for x in [-627,627]:
    link('Укосина маски',(x,-1668,989),(x,-1538,896),24,11,paint)
    box('Скоба маски',(x,-1667,997),(34,58,8),steel)
    plug((x,-1667,1001))
box('Опора замка',(0,-1686,1028),(100,87,83),paint,11)
box('Замок капота',(0,-1668,1072),(91,92,12),steel,12)
rod('Гнездо замка',(0,-1641,1078),(0,-1641,1082),21,rubber,8)
hose('Трос замка',[(34,-1691,1063),(199,-1690,1012),(342,-1684,1005),(585,-1679,1006),(638,-1573,969),(644,-639,935)],5)
hose('Тяга дросселя',[(-242,-1064,983),(-225,-1006,1007),(-208,-942,1024),(-192,-833,1026),(-143,-751,1017),(-78,-637,1000)],4,steel)
section='Каркас капота'
# The frame has its own hierarchy in the bay file, bound to the moving steel
# skin during assembly. Match the pressed crown at each station.
stations=[(-714,1258),(-987,1241),(-1323,1213),(-1640,1176)]
def rib(x,drop,width):
    solid('Продольный усилитель', [[(x+u,y,z-drop-h) for u,h in [(-width,14),(-width+6,32),(width-6,32),(width,14)]] for y,z in stations],blue)
for s in (-1,1):
    rib(s*510,16,24)
    rib(s*195,2,17)
for y,z in [stations[0],stations[-1]]:
    solid('Поперечина', [[(x,y+v,z-drop-h) for v,h in [(-24,14),(-16,36),(16,36),(24,14)]] for x,drop in [(-589,26),(-450,11),(0,0),(450,11),(589,26)]],blue)
box('Основание защёлки',(0,-1638,1135),(130,70,17),iron,13)
rod('Фиксатор',(0,-1638,1128),(0,-1638,1097),12,steel)
rod('Упор',(0,-1638,1104),(0,-1638,1093),18,steel)
bpy.context.view_layer.update()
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
            target.name='BAY • '+section+(' '+str(j+1) if j else '')
            target.data.name=target.name
            if target.parent:
                target.matrix_parent_inverse=target.parent.matrix_world.inverted()
batch_groups()
for o in coll.objects:o.select_set(False)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Bay.blend'),compress=True)
print('Bay',len(coll.objects),sum(len(o.data.polygons) for o in coll.objects))
# Test and render inside an unsaved review copy of the complete vehicle.
bpy.ops.wm.open_mainfile(filepath=str(out.parent/'Assembly/UAZ-31512-UM_1996.blend'))
sc=bpy.context.scene
if 'Bay' in sc.collection.children:
    sc.collection.children.unlink(sc.collection.children['Bay'])
with bpy.data.libraries.load(str(out/'Bay.blend'),link=False) as (src,dst):
    dst.collections=['Bay']
col=dst.collections[0]
sc.collection.children.link(col)
sc.frame_set(1)
bpy.context.view_layer.update()
hood=next(o for o in sc.objects if o.get('Panel')=='Hood')
for o in col.objects:
    if o.get('assembly')=='Каркас капота':
        o.parent=hood
        o.matrix_parent_inverse=hood.matrix_world.inverted()
def tree(o):
    return BVHTree.FromPolygons([o.matrix_world@v.co for v in o.data.vertices],[tuple(p.vertices) for p in o.data.polygons])
def dynamic(o):return o.get('Panel') or (o.parent and o.parent.get('Panel'))
bad=[]
quads=0
for o in col.objects:
    b=bmesh.new();b.from_mesh(o.data);b.normal_update()
    b.faces.ensure_lookup_table()
    t=BVHTree.FromBMesh(b)
    hits=[(i,j) for i,j in t.overlap(t) if i<j and not set(b.faces[i].verts).intersection(b.faces[j].verts)]
    quads+=len(b.faces)
    angles=[degrees(l.calc_angle()) for f in b.faces for l in f.loops]
    problems=dict(non_quads=sum(len(f.verts)!=4 for f in b.faces),loose=sum(not v.link_faces for v in b.verts),
        bad_vertices=sum(not v.is_manifold for v in b.verts),bad_edges=sum(not(e.is_manifold and e.is_contiguous) for e in b.edges),
        duplicates=len(bmesh.ops.find_doubles(b,verts=list(b.verts),dist=.0001)['targetmap']),
        intersections=len(hits),concave=sum(not all(l.is_convex for l in f.loops) for f in b.faces),zero_area=sum(f.calc_area()<1.e-9 for f in b.faces),low_angle=min(angles)<14,high_angle=max(angles)>166)
    if any(problems.values()):print('ERROR',o.name,problems);bad.append(o.name)
    b.free()
fixed={o:tree(o) for o in col.objects if not o.parent}
contacts=set()
for k in range(1,82):
    sc.frame_set(k)
    for o in sc.objects:
        if dynamic(o):
            t=tree(o)
            for p,u in fixed.items():
                if u.overlap(t):contacts.add(p.name+' * '+o.name)
print('AUDIT',bad,contacts)
(out/'audit.json').write_text(json.dumps(dict(quads=quads,contacts=list(contacts),errors=bad),indent=2,ensure_ascii=False))
assert not bad and not contacts
fixed_quads=sum(len(o.data.polygons) for o in fixed)
assert 7000<=fixed_quads*2<=8000 and quads*2<=8000, (fixed_quads,quads)
print('STATIC TRIANGLES',fixed_quads*2,'WITH FRAME',quads*2)
sc.frame_set(81)
for o in sc.objects:
    if o.get('Glazing'):o.hide_render=True
sc.render.engine='BLENDER_WORKBENCH'
sc.world=bpy.data.worlds.new('Studio')
sc.world.color=(.20,.25,.32)
sc.view_settings.view_transform='Standard'
sh=sc.display.shading
sh.light='STUDIO'
sh.studio_light='paint.sl'
sh.color_type='TEXTURE'
sh.show_cavity=True
sh.cavity_type='BOTH'
sh.show_object_outline=False
sh.show_specular_highlight=True
sh.background_type='WORLD'
sc.render.resolution_percentage=100
cam=bpy.data.cameras.new('Review')
camera=bpy.data.objects.new('Review',cam)
sc.collection.objects.link(camera)
sc.camera=camera
cam.clip_start=.01
def render(name,pos,target,lens=30):
    sc.render.resolution_x,sc.render.resolution_y=(1550,1050)
    cam.lens=lens
    camera.location=V(pos)
    camera.rotation_euler=(V(target)-V(pos)).to_track_quat('-Z','Y').to_euler()
    sc.render.filepath=str(out/(name+'.png'))
    bpy.ops.render.render(write_still=True)
render('Bay',(.41,-2.62,2.18),(0,-1.23,.87),30)
render('Side',(-1.39,-1.735,1.947),(0,-1.11,.854),28)
