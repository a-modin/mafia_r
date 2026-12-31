"""HDJ80L interior, split luggage bay and 1HD-FT installation. Dimensions here are mm, X left and Y aft.
Run in Blender from the repository root. Add -- --review for the stills.
"""
import bpy, bmesh, sys, json
from pathlib import Path
from math import sin, cos, pi, radians
from mathutils import Vector as V, Matrix
sys.path.insert(0,str(Path(__file__).parent))
from layout import out

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.context.preferences.filepaths.save_version = 0

def mat(name, rgb, rough=.52, metal=0):
    m = bpy.data.materials.new(name if name=='Paint' else 'LC_'+name)
    m.diffuse_color = (*rgb,1)
    m.roughness,m.metallic = rough,metal
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Roughness'].default_value=rough
    p.inputs['Metallic'].default_value=metal
    return m

paint=mat('Paint',(.023,.112,.115),.28,.25)
trim=mat('Platinum',(.247,.281,.321),.56)
cloth=mat('Fabric',(.121,.149,.182),.69)
vinyl=mat('Slate',(.065,.079,.102),.52)
leather=mat('Charcoal',(.023,.033,.049),.43)
black=mat('Black',(.009,.013,.018),.51)
iron=mat('Iron',(.125,.146,.167),.39,.53)
silver=mat('Alloy',(.47,.508,.54),.31,.61)
cream=mat('Ivory',(.62,.582,.48),.54)
red=mat('Signal',(.63,.027,.014),.31)
carpet=mat('Carpet',(.047,.06,.076),.83)
dials=mat('Dials',(1,1,1),.47)
image=dials.node_tree.nodes.new('ShaderNodeTexImage')
atlas=out/'LC80Dials.png'
if not atlas.is_file():atlas=out.parents[1]/'Assets/Driving/Models/LC80/LC80Dials.png'
image.image=bpy.data.images.load(str(atlas));image.image.pack()
dials.node_tree.links.new(image.outputs['Color'],dials.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
class Part:
    def __init__(self,name,center=(0,0,0)):
        self.name,self.center=name,V(center)
        self.v=[];self.f=[];self.materials=[];self.mi=[]
        self.labels=[]

    def loft(self, mat, rings, wrap=False, concave=False):
        if mat not in self.materials:self.materials.append(mat)
        base=len(self.v)
        n=len(rings[0]);h=len(rings)
        assert not n%2 and h>=2
        for ring in rings:
            assert len(ring)==n
            self.v.extend([(V(p)-self.center)*.001 for p in ring])
        for j in range(h if wrap else h-1):
            a=base+j*n; b=base+((j+1)%h)*n
            for i in range(n):
                t=(i+1)%n
                self.f.append((a+i,a+t,b+t,b+i))
        if not wrap:
            for a in (base,base+(h-1)*n):
                if n==4 or concave:
                    self.f.append(tuple(range(a,a+n)))
                elif n==6:
                    self.f.extend([(a,a+1,a+2,a+3),(a,a+3,a+4,a+5)])
                else:
                    idx=len(self.v);self.v.append(sum(self.v[a:a+n],V())/n)
                    for i in range(0,n,2):
                        self.f.append((a+i,a+i+1,a+(i+2)%n,idx))
        self.mi.extend([self.materials.index(mat)]*(len(self.f)-len(self.mi)))

    def box(self,m,c,d,r=0,axis=2,rot=None):
        # bevel longitudinal corners with a clipped octagonal profile
        x,y,z=d[(axis+1)%3]/2,d[(axis+2)%3]/2,d[axis]/2
        assert r<min(x,y)
        ring=[(x-r,y),(-x+r,y),(-x,y-r),(-x,r-y),(r-x,-y),(x-r,-y),(x,r-y),(x,y-r)] if r else [(x,y),(-x,y),(-x,-y),(x,-y)]
        def xyz(i,j,k):
            p=V(((k,i,j),(j,k,i),(i,j,k))[axis])
            return V(c)+(rot@p if rot is not None else p)
        self.loft(m,[[xyz(i,j,k) for i,j in ring] for k in (-z,z)])

    def turn(self,m,c,axis,rings,n=12,wrap=False):
        w=V(axis).normalized()
        u=w.orthogonal().normalized();v=w.cross(u)
        self.loft(m,[[V(c)+w*t+r*(u*cos(2*pi*i/n)+v*sin(2*pi*i/n)) for i in range(n)] for t,r in rings],wrap)

    def pin(self,m,a,b,r,n=8,r2=None):
        w=V(b)-V(a)
        self.turn(m,a,w,[(0,r),(w.length,r if r2 is None else r2)],n)

    def pipe(self,m,points,r,n=6,loop=False):
        p=list(map(V,points)); rings=[]
        w=(p[1]-p[0]).normalized();u=w.orthogonal().normalized()
        for i,c in enumerate(p):
            prev=p[i-1] if i or loop else c
            nxt=p[(i+1)%len(p)] if loop or i+1<len(p) else c
            w=((nxt-c).normalized()+(c-prev).normalized()).normalized()
            u=(u-w*w.dot(u)).normalized();v=w.cross(u)
            rings.append([c+r*(u*cos(2*pi*j/n)+v*sin(2*pi*j/n)) for j in range(n)])
        self.loft(m,rings,loop)

    def label(self,c,u,v,rect):
        u,v=V(u),V(v);n=u.cross(v).normalized()
        k=len(self.v)
        self.loft(black,[[V(c)+u*x+v*y+n*t for x,y in [(-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5)]] for t in (-2,0)])
        self.labels.append((k+4,V(c),u,v,rect))

    def mesh(self,angle=46):
        d=bpy.data.meshes.new(self.name)
        d.from_pydata(self.v,[],self.f)
        for m in self.materials:d.materials.append(m)
        for f,idx in zip(d.polygons,self.mi):f.material_index=idx
        assert not d.validate(),self.name
        b=bmesh.new();b.from_mesh(d)
        bmesh.ops.triangulate(b,faces=[f for f in b.faces if len(f.verts)>4],ngon_method="BEAUTY")
        bmesh.ops.recalc_face_normals(b,faces=list(b.faces));b.normal_update()
        for e in b.edges:
            assert e.is_manifold,(self.name,e)
            e.smooth=e.calc_face_angle()<radians(angle)
        for f in b.faces:
            assert f.calc_area()>1e-10,(self.name,f)
            f.smooth=True
        b.to_mesh(d);b.free()
        d.update()
        uv=d.uv_layers.new()
        for p in d.polygons:
            a=max(range(3),key=lambda i:abs(p.normal[i]))
            for i in p.loop_indices:
                v=d.vertices[d.loops[i].vertex_index].co
                uv.data[i].uv=(v[(a+1)%3],v[(a+2)%3])
        if self.labels:
            d.materials.append(dials)
            byindex={min(f.vertices):f for f in d.polygons if all(i>=min(f.vertices) and i<min(f.vertices)+4 for i in f.vertices)}
            for key,origin,u,v,(x1,y1,x2,y2) in self.labels:
                face=byindex[key]
                face.material_index=len(d.materials)-1
                for i in face.loop_indices:
                    a=d.vertices[d.loops[i].vertex_index].co*1000+self.center-origin
                    uv.data[i].uv=((x1+(.5+a.dot(u)/u.length_squared)*(x2-x1))/2048,1-(y1+(.5-a.dot(v)/v.length_squared)*(y2-y1))/1024)
        o=bpy.data.objects.new(self.name,d)
        o.location=self.center*.001
        sc.collection.objects.link(o)
        return o

X=(1,0,0);Y=(0,1,0);Z=(0,0,1)
def tilt(a):return Matrix.Rotation(radians(a),3,'X')

def furniture():
    # Dark protective upholstery on the sample car. Setbacks stay clear of arch tubs.
    for s,side in [(1,'L'),(-1,'R'),(0,'Bench')]:
        x=s*435
        p=Part('Seat_'+side,(x,125 if s else 1090,742))
        if s:
            for i in (-1,1):
                p.box(black,(x+i*165,15,643),(57,418,154),22,0)
                p.pin(iron,(x+i*219,197,815),(x+i*255,197,815),40,10)
            p.box(vinyl,(x-s*250,82,789),(51,56,120),9,0,tilt(27))
            p.box(red,(x-s*250,54,844),(38,45,11),0,0,tilt(27))
        else:
            p.box(carpet,(0,967,664),(1124,410,171),31,0)
        for cx in ([x] if s else [-290,290]):
            for back in (False,True):
                if back:
                    rings=[(0,200,0,40),(48,240,6,59),(147,236,14,66),(291,221,2,61),(464,215,-4,52),(501,196,-3,44),(516,154,-2,30)] if s else [(0,271,0,54),(84,287,8,66),(206,286,9,65),(435,284,1,53),(498,270,0,48),(509,249,0,31)]
                    base=V((cx,208 if s else 1133,808 if s else 821))
                    def xyz(i,j,k):return base+V((i,.231*k-j,k+.231*j))
                else:
                    rings=[(-240,177,6,35),(-221,219,7,56),(-145,247,6,71),(-13,247,-2,68),(131,244,-8,64),(226,225,0,50),(240,195,0,34)] if s else [(-198,255,1,38),(-171,283,3,68),(-64,286,0,80),(61,284,-3,79),(172,282,-2,68),(196,255,-1,47)]
                    base=V((cx,-5 if s else 938,748 if s else 759))
                    def xyz(i,j,k):return base+V((i,k,j))
                def outline(k,w,j,r):
                    scale=(1 if s else .45)*min(1,r/57)
                    return [xyz(u*w,j+v*r,k) for u,v in [(1,0),(.975,.65),(.88,1+scale*.25),(.78,1+scale*.31),(.68,.95),(.58,.94),(0,1),(-.58,.94),(-.68,.95),(-.78,1+scale*.31),(-.88,1+scale*.25),(-.975,.65),(-1,0),(-.934,-.74),(-.68,-1),(.68,-1),(.934,-.74),(.977,-.40)]]
                p.loft(leather,[outline(*row) for row in rings],concave=True)
                for a in (-1,1):
                    if s:p.pipe(vinyl,[xyz(a*w*.68,j+r*.951,k) for k,w,j,r in rings],1.6,4)
                for k,w,j,r in (rings[2],rings[3]):
                    p.pipe(black,[xyz(a*w,j+r*(1-.103*abs(a)),k) for a in (-.585,0,.585)],2,4)
            # Padded oval head restraint, offset forward from the seatback
            yy=302 if s else 1216
            for a in [-1,1]:p.pin(silver,(cx+81*a,yy+19,1290),(cx+81*a,yy+8,1372),6.5,6)
            p.loft(leather,[[(cx+i,yy+u*58*r,1427+v*87*r) for u,v in [(1,.49),(.71,.91),(-.05,1),(-.71,.89),(-1,.35),(-.98,-.53),(-.55,-.92),(.21,-1),(.8,-.81),(1,-.38)]] for i,r in [(-152,.59),(-136,.91),(-91,1),(91,1),(136,.91),(152,.59)]])
        p.mesh(58)

def doorcards():
    for s,side in ((1,'L'),(-1,'R')):
        for front in (True,False):
            a,b=(-598,256) if front else (388,1168)
            p=Part('DoorCard_'+('F' if front else 'R')+side,(795*s,(a+b)*.5,870))
            # The outer edge avoids the return on the rear quarter flare.
            levels=[(575,b-45 if front else 785),(621,b-5 if front else 806),(748,b if front else 841),(883,b if front else 931),(995,b if front else 1050),(1053,b),(1194,b-10)]
            p.loft(trim,[[(x*s,y,z) for x,y in [(795,a),(795,y1),(841,y1),(841,a)]] for z,y1 in levels])
            p.loft(cloth,[[(x*s,y,z) for x,y in [(790,a+6),(790,y1-9),(801,y1-9),(801,a+6)]] for z,y1 in [(919,b if front else 965),(1033,b if front else 1135),(1154,b-6)]])
            p.box(vinyl,(810*s,(a+b)/2,1180),(65,b-a,67),12,0)
            h=a+(192 if front else 0)
            p.box(black,(789*s,h+174,1102),(16,114,58),11,0)
            p.box(silver,(775*s,h+180,1095),(18,82,14),4,0)
            p.box(red,(772*s,h+217,1118),(8,11,14))
            p.box(vinyl,(751*s,h+318,982),(87,604,85),23,0)
            p.pin(trim,(736*s,h+315,1000),(782*s,h+220,1144),17,6,14)
            p.box(black,(748*s,h+140,1026),(49,101,8))
            for j in (119,165):
                p.box(vinyl,(749*s,h+j,1032),(33,23,10))
            end=222 if front else 786
            p.box(carpet,(787*s,(a+end)/2,650),(22,end-a-25,125),18,0)
            p.box(trim,(789*s,end-118,795),(18,92,55),8,0)
            p.box(cream,(777*s,end-118,795),(9,70,37))
            if front:
                p.box(cloth,(779*s,a+321,748),(53,517,97),11,0)
                p.box(black,(777*s,a+321,798),(31,480,5))
            p.mesh(40)

def lining():
    p=Part('Cabin')
    p.box(carpet,(0,83,533),(1580,1600,64))
    p.box(carpet,(0,1055,533),(1178,397,64))
    p.box(carpet,(0,123,599),(281,1250,119),38,1)
    p.box(carpet,(0,-676,837),(1508,101,658))
    p.box(black,(0,1244,635),(1182,95,172))
    for s in (-1,1):
        p.box(carpet,(703*s,-636,828),(78,70,554))
        p.box(carpet,(760*s,86,521),(63,1609,38))
        p.box(black,(434*s,-387,570),(473,409,12),20)
        p.box(black,(434*s,553,570),(473,345,12),20)
        p.box(cloth,(789*s,323,886),(58,81,663),16,2)
        p.box(vinyl,(727*s,315,1440),(23,52,134),7,0)
        p.pipe(black,[(752*s,322,601),(714*s,317,1007),(720*s,320,1465)],11,4)
        p.box(cream,(396*s,-102,1770),(390,134,30),12,2,tilt(7))
    p.box(cream,(0,-85,1785),(258,164,54),31)
    p.box(cloth,(0,-88,1754),(144,65,20),9)
    p.pin(black,(0,-184,1776),(0,-246,1661),12)
    p.box(black,(0,-243,1647),(226,31,76),11,1)
    p.box(silver,(0,-226,1647),(205,6,60),10,1)
    p.mesh()

def cargo():
    p=Part('Luggage',(0,1761,788))
    p.box(carpet,(0,1810,683),(1180,1152,66))
    p.box(carpet,(0,2146,686),(1500,464,55))
    p.box(vinyl,(0,2358,712),(1432,52,19),7,2)
    p.box(silver,(0,2358,723),(1356,31,4))
    for s in (-1,1):
        # Quarter linings and inside of wheelhouse. Folded jump seats above.
        p.loft(carpet,[[(s*x,t,z) for t,z in [(1220,603),(1923,603),(1960,718),(1866,860),(1738,935),(1617,956),(1210,956),(1180,936)]] for x in (559,601)])
        p.box(carpet,(s*709,1791,1036),(223,1100,175),39,0)
        p.box(cloth,(s*769,1783,1157),(146,1107,157),28,0)
        p.box(cloth,(s*761,2144,851),(134,454,283),33,0)
        p.box(trim,(s*713,1796,1201),(46,1020,28),12,2)
        p.box(black,(s*705,2193,1101),(39,159,61),10,0)
        p.box(black,(s*296,1860,716),(34,73,3))
        p.box(black,(s*296,2200,716),(34,73,3))
        p.loft(leather,[[(s*(612+u*r),t,1321+v*r) for u,v in [(-88,139),(-70,182),(-2,212),(57,195),(94,155),(94,-156),(63,-211),(0,-216),(-71,-196),(-88,-161)]] for t,r in [(1381,.7),(1401,.94),(1457,1),(1932,1),(1988,.94),(2008,.70)]])
        p.box(black,(s*513,1775,1348),(18,49,506),5,0)
        p.box(iron,(s*503,1775,1368),(14,63,38))
        p.loft(black,[[(s*x,y,z) for x,y in [(u-4,2121),(u+4,2121),(u+4,2170),(u-4,2170)]] for u,z in [(653,850),(638,1280),(672,1598)]])
        p.box(iron,(s*634,2142,1158),(25,57,38))
        p.pipe(black,[(s*672,2144,1591),(s*707,2165,1591),(s*734,2208,1580)],16,4)
        p.box(carpet,(s*719,1646,942),(246,700,25))
        p.box(carpet,(s*636,1920,819),(157,39,239))
    p.mesh(55)
def controls():
    p=Part('Steering_Wheel',(435,-309,1203))
    center=p.center;wheel=tilt(26);axis=wheel@V(Y)
    def local(x,y,z):return center+wheel@V((x,y,z))
    p.loft(leather,[[local((175+16*cos(pi*j/4))*cos(i*pi/20),15*sin(pi*j/4),(175+16*cos(pi*j/4))*sin(i*pi/20)) for j in range(8)] for i in range(40)],True)
    p.turn(black,center,axis,[(-113,42),(-60,51),(-51,50)],10)
    p.loft(vinyl,[[local(x*sx,y,z*sz) for x,z in [(1,.49),(.82,.93),(.43,1),(-.43,1),(-.82,.93),(-1,.49),(-.66,-.83),(-.38,-1),(.38,-1),(.66,-.83)]] for sx,y,sz in [(68,-79,45),(95,-52,65),(89,-23,60),(76,-15,49)]])
    for s in (-1,1):
        for x,z in [(173,32),(111,-135)]:
            p.pin(leather,local(55*s,-48,z*.25),local(s*x,0,z),26,8,19)
    p.label(local(0,-14,0),(-78,0,0),wheel@V((0,0,71)),(1544,10,2040,500))
    p.mesh(61)

    p=Part('Dashboard',(0,-572,1076))
    def section(x,h):
        return [(x,y,z) for y,z in [(-739,1002),(-737,1199),(-694,1231+h*.22),(-616,1244+h*.67),(-541,1243+h),(-511,1227+h*.96),(-484,1151),(-475,1103),(-482,1002),(-579,992)]]
    p.loft(vinyl,[section(*row) for row in [(-763,-23),(-726,-4),(-485,7),(-220,3),(105,2),(189,21),(247,64),(316,85),(412,92),(507,90),(611,74),(668,29),(699,6),(754,-18)]])
    p.box(cloth,(0,-596,938),(1498,224,205),39,0)
    p.box(trim,(-373,-537,1061),(768,166,169),25,0)
    p.box(cloth,(-397,-477,946),(442,25,151),12,1,tilt(11))
    p.box(vinyl,(-400,-454,979),(96,18,29),6,1)
    p.pin(iron,(-406,-448,984),(-406,-438,984),10)
    p.pipe(trim,[(-621,-469,1069),(-603,-421,1069),(-572,-410,1069),(-258,-410,1069),(-227,-417,1069),(-212,-469,1069)],25,10)
    p.box(vinyl,(-414,-385,1072),(296,3,7))
    p.box(trim,(0,-499,981),(378,160,343),43,1)
    p.box(black,(0,-410,980),(305,40,287),20,1)
    p.label((0,-389,1000),(-256,0,0),(0,0,177),(5,517,755,1017))
    p.box(vinyl,(0,-399,876),(253,36,37),6,1)
    for x in (-102,102):
        p.pin(black,(x,-391,991),(x,-375,991),16,10)
        p.pin(iron,(x,-381,991),(x,-374,991),12,10)
    for x,w in [(-672,127),(-109,108),(109,108),(677,116)]:
        p.box(black,(x,-494,1185),(w,41,83),11,1)
        for i in range(-2,3):p.box(vinyl,(x,-472,1185+12*i),(w-17,7,5))
        p.box(trim,(x,-464,1185),(29,9,7))
    p.label((0,-475,1190),(-90,0,0),(0,0,49),(1546,534,2034,783))
    p.box(red,(0,-472,1150),(44,28,21),4,1)
    p.turn(black,center,axis,[(-231,47),(-158,56),(-112,47)],10)
    for s in [-1,1]:
        p.pin(black,local(s*34,-131,-9),local(s*140,-69,7),6,6)
        p.pin(black,local(s*131,-74,6),local(s*162,-62,9),9,8,10)
    p.mesh(46)
    p=Part('Instruments',(435,-472,1238))
    def dial_profile(x,z):
        return [(435+x,y,h) for y,h in [(-552,1104),(-553,z-13),(-505,z),(-437,z),(-437,z-11),(-500,z-22),(-488,1123),(-461,1104)]]
    # The window is a recessed rectangular inset under a tapered binnacle.
    p.loft(leather,[dial_profile(x,z) for x,z in [(-214,1265),(-195,1297),(-141,1321),(-62,1337),(53,1337),(142,1322),(183,1298),(205,1266)]],concave=True)
    p.box(black,(435,-487,1232),(399,35,147),18,1)
    p.label((435,-468,1232),(-366,0,0),(0,0,123),(4,7,1527,501))
    p.mesh(47)

    p=Part('Console',(0,-71,732))
    p.box(cloth,(0,-78,742),(328,957,138),42,0)
    p.box(vinyl,(0,-227,812),(287,336,19),16,2)
    p.box(cloth,(0,213,813),(304,350,189),42,0)
    p.box(trim,(0,209,924),(300,348,63),28,0)
    p.box(cloth,(0,219,954),(234,238,8),25,2)
    for s in (-1,1):p.box(vinyl,(97*s,32,866),(47,53,18),4,2,tilt(31))
    p.mesh()
    p=Part('Gearshift',(0,-247,809))
    for x,y,z in [(0,-292,1072),(-56,-128,925)]:
        p.turn(black,(x,y,818),Z,[(0,71),(14,63),(18,48),(36,41),(53,18)],10)
        p.pin(silver,(x,y,859),(x,y+34,z),8)
        p.turn(leather,(x,y+34,z-6),(0,.2,1),[(0,18),(45,32),(65,26),(70,15)],10)
    p.mesh(60)
    p=Part('Handbrake',(122,-36,814))
    p.pin(black,(122,-30,769),(122,-160,846),13)
    p.pin(leather,(122,-156,845),(122,-263,908),18)
    p.pin(silver,(122,-261,907),(122,-273,912),9)
    p.mesh()
    p=Part('Pedals',(436,-551,736))
    for i in [-1,0,1]:
        x=435+108*i
        p.pin(iron,(x,-644,886),(x,-512,699),9,6)
        p.box(black,(x,-503,685),(48 if i==-1 else 68,19,119 if i==-1 else 73),8,1,tilt(27))
    p.mesh()
def engine():
    # 1HD-FT viewed from the grille. X+ is the brake booster / injection-pump side.
    p=Part('EngineBay',(0,-1431,836))
    blue=mat('Cobalt',(.009,.151,.441),.35)
    yellow=mat('Coolant',(.526,.586,.182),.34)
    # Continuous sheet below the engine. Full-height well returns, stepped inner wings.
    p.box(black,(0,-1403,538),(927,1324,82))
    p.box(iron,(0,-2041,809),(1447,45,564))
    p.box(iron,(0,-762,856),(1476,33,639))
    p.box(black,(0,-786,996),(984,26,360),53,1)
    p.box(iron,(0,-790,1153),(1385,18,16))
    for side in (-1,1):
        p.loft(paint,[[(side*x,t,z) for x,z in [(448,506),(468,506),(468,744),(548,919),(548,944),(519,944),(447,754),(441,728)]] for t in (-2047,-743)],concave=True)
        p.loft(paint,[[(x*side,y,z) for x,z in [(519,932),(719,932),(733,h),(705,h),(691,h-37),(521,957)]] for y,h in [(-2056,1085),(-1799,1118),(-1355,1147),(-972,1178),(-749,1169)]],concave=True)
        p.box(black,(side*645,-1860,934),(236,350,93))
        p.box(paint,(side*634,-872,927),(230,269,223))
    # Reservoir of the radiator, fan shroud, upper coolant return and wiring harness.
    p.box(black,(0,-1944,801),(855,137,436),24,1)
    p.box(iron,(0,-1973,1028),(895,112,96),17,0)
    p.box(black,(0,-2016,1044),(921,19,40))
    for i in range(-10,11):
        p.box(iron,(i*39,-1976,1076),(6,93,13))
    p.pin(silver,(268,-1964,1064),(268,-1964,1092),36,10)
    p.pin(yellow,(268,-1964,1092),(268,-1964,1096),26,10)
    p.pipe(black,[(291,-1919,1031),(291,-1821,1024),(263,-1760,998),(178,-1715,932),(133,-1635,918),(111,-1604,910)],34,10)
    p.pin(silver,(291,-1892,1031),(291,-1869,1028),37,10)
    p.pipe(black,[(-557,-1788,1042),(-347,-1874,1020),(-224,-1882,1037),(-81,-1880,1042),(76,-1886,1038),(236,-1884,1034),(409,-1812,1028),(551,-1753,1032)],11,8)
    # Cast iron block, alloy cylinder head, long ribbed rocker cover.
    p.box(iron,(0,-1310,750),(368,804,394),53,1)
    p.box(silver,(0,-1321,960),(313,787,127),24,2)
    p.box(iron,(0,-1310,1013),(245,763,34),16,2)
    p.loft(silver,[[(x,y,z) for x,z in [(-108,1010),(-108,h-24),(-79,h),(-57,h+3),(56,h+3),(80,h),(108,h-23),(108,1010)]] for y,h in [(-1673,1039),(-1658,1068),(-1627,1084),(-1481,1084),(-1109,1084),(-1034,1094),(-968,1092),(-943,1065)]])
    for s in (-1,1):
        p.box(silver,(s*77,-1323,1084),(6,586,8))
        for y in [-1600,-1490,-1280,-1080]:
            p.pin(iron,(s*119,y,1001),(s*119,y,1038),10,6)
    p.label((-9,-1459,1088),(0,193,0),(-51,0,0),(786,712,1494,874))
    p.label((38,-1459,1089),(0,151,0),(-24,0,0),(786,913,1494,1005))
    p.pin(black,(51,-1589,1078),(51,-1589,1114),42,12)
    p.box(black,(51,-1589,1116),(76,17,8))
    # Forward belt housing with the 1HD-FT plate and pulleys.
    p.loft(black,[[(x,y,z) for x,z in [(-126,852),(-126,978),(-107,1033),(-68,1069),(18,1069),(85,1040),(188,944),(236,846),(221,754),(108,691),(-35,692),(-119,748)]] for y in (-1746,-1656)])
    p.pin(black,(-33,-1742,950),(-33,-1761,950),84,18)
    p.label((-18,-1747,1050),(121,0,0),(0,0,29),(789,533,1490,682))
    for x,z,r in [(-35,949,36),(125,807,57),(-6,729,89),(-227,802,68)]:
        p.turn(iron,(x,-1740,z),(0,-1,0),[(0,r),(44,r),(52,r-7),(60,r*.37)],10)
        p.pin(silver,(x,-1802,z),(x,-1816,z),12,6)
    p.pipe(black,[(-265,-1771,839),(-56,-1771,971),(-16,-1771,963),(176,-1771,836),(161,-1771,768),(42,-1771,667),(-74,-1771,678),(-265,-1771,763)],12,4,True)
    # AC compressor and refrigerant lines.
    p.turn(silver,(-226,-1725,798),Y,[(0,64),(31,86),(154,83),(193,52)],12)
    p.pipe(silver,[(-233,-1650,875),(-248,-1661,945),(-302,-1662,966),(-347,-1608,966),(-371,-1297,810),(-406,-890,879)],14,8)
    for x in (-350,-286):
        p.pipe(black,[(x,-1645,752),(x-22,-1689,774),(x-12,-1777,850),(x-49,-1908,851)],12)
    # Hot side, turbocharger, air box and rubber intake snorkel.
    p.box(iron,(-201,-1305,861),(124,656,156),45,1)
    p.turn(silver,(-254,-1338,948),Y,[(-110,51),(-49,89),(-11,106),(47,108),(86,66),(111,64)],14)
    p.turn(black,(-504,-1360,910),Z,[(0,108),(19,141),(52,151),(78,161),(97,157),(106,139),(115,67)],18)
    p.pin(iron,(-504,-1360,989),(-504,-1360,1004),166,18)
    p.pipe(black,[(-303,-1478,971),(-264,-1493,1030),(-267,-1464,1062),(-318,-1415,1074),(-372,-1380,1074),(-499,-1360,1063),(-530,-1360,1015)],47,10)
    p.pin(iron,(-391,-1375,1073),(-378,-1378,1073),52,10)
    p.pin(iron,(-453,-1363,1068),(-439,-1367,1069),52,10)
    p.pin(silver,(-515,-1360,1081),(-515,-1360,1117),12,6)
    p.pipe(black,[(-318,-1556,1066),(-189,-1494,1046),(-135,-1397,1049),(-97,-1380,1049)],13)
    # Crossover plenum and charge-air pipe. Arc clears the cylinder head.
    p.pipe(iron,[(-267,-1248,944),(-265,-1201,987),(-236,-1195,1050),(-214,-1194,1072)],58,10)
    p.pipe(silver,[(-227,-1195,1063),(-189,-1198,1101),(-125,-1200,1124),(-65,-1200,1129),(105,-1201,1129),(159,-1204,1120),(198,-1216,1085),(212,-1234,1022)],57,12)
    p.box(silver,(6,-1200,1184),(156,42,6),4,2)
    for j in range(-2,3):p.box(iron,(j*28,-1199,1188),(5,30,3))
    p.turn(iron,(187,-1247,1061),Y,[(-85,60),(-70,68),(28,66),(58,45)],10)
    p.pin(blue,(181,-1301,1103),(181,-1299,1132),18,8)
    for j in (0,1):
        p.turn(iron,(-188,-1023+j*127,986),Z,[(0,24),(68,27),(85,61),(107,54),(121,32)],10)
        p.pin(silver,(-188,-1023+j*127,1102),(-188,-1023+j*127,1112),27,8)
    # Intake manifold on the LH side, with six injector lines.
    p.turn(silver,(223,-1634,959),Y,[(0,47),(21,75),(557,79),(603,58)],12)
    p.pin(iron,(223,-1566,960),(223,-1548,960),83,12)
    p.turn(iron,(326,-1450,867),Y,[(-71,51),(-21,64),(239,68),(292,39)],10)
    for j in range(6):
        y=-1568+105*j
        p.pipe(silver,[(353,-1378+28*j,876),(350,-1392+28*j,947),(302,y,1043),(234,y,1057),(167,y,1033),(138,y,1008)],5,6)
        p.pin(black,(140,y,970),(140,y,1034),12,6)
    p.turn(black,(323,-1653,893),Z,[(0,68),(120,72),(138,54),(160,35)],12)
    p.pin(iron,(323,-1653,1028),(323,-1653,1047),55,10)
    p.turn(black,(406,-1184,852),Z,[(0,67),(149,68),(167,73),(182,56),(210,36)],12)
    p.pin(silver,(406,-1184,1035),(406,-1184,1072),32,10)
    # Firewall equipment and master cylinder.
    p.turn(black,(461,-791,969),(0,-1,0),[(0,117),(56,141),(94,127),(103,76)],16)
    p.pin(iron,(462,-886,974),(462,-1043,974),38,10)
    p.box(yellow,(462,-977,1034),(79,132,85),21,2)
    p.pin(black,(462,-977,1074),(462,-977,1091),31,10)
    p.pin(black,(579,-864,1008),(579,-864,1089),46,10)
    p.pin(iron,(579,-864,1085),(579,-864,1107),49,10)
    p.pin(black,(-508,-856,1112),(-376,-856,1112),48,12)
    p.pin(iron,(-518,-856,1112),(-502,-856,1112),54,12)
    p.pipe(black,[(-601,-1030,1007),(-468,-885,1019),(-248,-832,1128),(-144,-842,1144),(18,-879,1135),(241,-847,1141),(323,-916,1121),(365,-1049,1057)],16,8)
    p.pipe(black,[(388,-1184,1060),(337,-1307,1082),(275,-1480,1076),(164,-1572,1107),(58,-1590,1101),(-63,-1514,1129),(-92,-1424,1127),(-201,-1247,1147)],7)
    p.pipe(black,[(460,-911,1029),(391,-937,1052),(319,-1067,1107),(229,-1064,1112),(104,-951,1155),(12,-964,1165),(33,-1022,1162),(143,-1076,1150),(153,-1148,1132)],14,8)
    p.pipe(black,[(-196,-992,1114),(-268,-1004,1104),(-289,-1109,1103),(-246,-1231,1111),(-114,-1315,1126),(20,-1336,1121),(125,-1328,1105),(198,-1310,1063)],6)
    # Twin batteries, hold-downs, terminal cables, coolant bottle.
    for s in (-1,1):
        x=s*566
        p.box(black,(x,-1768,970),(225,284,178),14,2)
        p.box(blue,(x,-1768,1057),(226,285,32),14,2)
        p.label((x,-1826,1074),(182,0,0),(0,79,0),(1546,825,2038,1016))
        p.box(iron,(x,-1751,1079),(235,24,16))
        for side in (-1,1):
            u=x+side*79
            p.pin(silver,(u,-1664,1068),(u,-1664,1099),17,8)
            p.pipe(black if side>0 else red,[(u,-1664,1090),(u-13,-1609,1091),(x,-1589,1043),(s*485,-1540,953)],8)
    p.box(cream,(-491,-1980,980),(130,124,187),23,2)
    p.pin(yellow,(-490,-1976,1071),(-490,-1976,1092),43,10)
    p.mesh(49)

def save():
    stats={o.name:len(o.data.loop_triangles) for o in sc.objects}
    print(stats,sum(stats.values()))
    (out/'cabin.json').write_text(json.dumps(stats,indent=2))
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'cabin.blend'))

def review():
    sc.render.engine='CYCLES'
    sc.cycles.samples=6
    sc.render.resolution_percentage=100
    sc.render.resolution_x=1152;sc.render.resolution_y=720
    sc.render.image_settings.file_format='PNG'
    sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.56,.60,.69)
    sc.view_settings.view_transform='AgX'
    sc.view_settings.look='AgX - Medium High Contrast'
    def photo(name,where,target,lens):
        bpy.ops.object.camera_add(location=where)
        cam=sc.camera=bpy.context.object
        cam.rotation_euler=(V(target)-V(where)).to_track_quat('-Z','Y').to_euler()
        cam.data.clip_start=.01;cam.data.lens=lens
        sc.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)
    for pos,w in [((1.5,.4,1.8),80),((-1.5,-.4,1.9),70),((0,-2,3.8),110),((0,2,3.8),110)]:
        bpy.ops.object.light_add(type='AREA',location=pos)
        light=bpy.context.object
        light.rotation_euler=(V((0,0,.7))-V(pos)).to_track_quat('-Z','Y').to_euler()
        light.data.energy=w;light.data.shape='DISK';light.data.size=2
    sc.objects['DoorCard_FR'].hide_render=True
    photo('CabinDash',(-.819,.149,1.385),(.148,-.39,1.086),28)
    photo('CabinControls',(.435,.093,1.488),(.29,-.43,1.119),22)
    photo('CabinSeats',(-1.99,-.828,1.472),(.12,.245,1.077),39)
    photo('CabinCargo',(-.21,3.588,1.44),(0,1.63,1.096),30)
    if 'EngineBay' in sc.objects:photo('CabinMotor',(.14,-2.681,2.214),(0,-1.355,.928),32)
furniture()
doorcards()
lining()
cargo()
controls()
engine()
save()
if '--review' in sys.argv:review()
