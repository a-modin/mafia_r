"""1996 ZJ Limited cabin, luggage and 5.2 Magnum. Part utilities adapted from Tools/LC80. Dimensions here are mm, X left and Y aft.
Run cabin_dials.py with Python + Pillow before initial assembly.
From the repository root run Blender with:
    -b -P Tools/ZJ/cabin.py -P Tools/ZJ/cabin_solids.py -P Tools/ZJ/cabin_check.py -- --review
The last script requires body.blend and gear.blend. Remove -- --review to skip stills.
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
    m = bpy.data.materials.new(name if name=='Paint' else 'ZJ_'+name)
    m.diffuse_color = (*rgb,1)
    m.roughness,m.metallic = rough,metal
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Roughness'].default_value=rough
    p.inputs['Metallic'].default_value=metal
    return m

paint=mat('Paint',(.09,.136,.075),.28,.25)
trim=mat('Platinum',(.247,.281,.321),.56)
cloth=mat('Fabric',(.064,.07,.085),.69)
vinyl=mat('Slate',(.041,.05,.067),.52)
leather=mat('Charcoal',(.028,.033,.045),.368)
black=mat('Black',(.009,.013,.018),.51)
iron=mat('Iron',(.125,.146,.167),.39,.53)
silver=mat('Alloy',(.47,.508,.54),.31,.61)
cream=mat('Ivory',(.62,.582,.48),.54)
red=mat('Signal',(.63,.027,.014),.31)
carpet=mat('Carpet',(.047,.043,.054),.83)
dials=mat('Dials',(1,1,1),.47)
image=dials.node_tree.nodes.new('ShaderNodeTexImage')
atlas=out/'cabinDials.png'
if not atlas.is_file():atlas=out.parents[1]/'Assets/Driving/Models/ZJ/cabinDials.png'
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

walnut=mat('Burl',(.16,.047,.019),.27)
def furniture():
    # Dark leather with raised side bolsters, gathered inset panels and piped edges.
    for s,side in [(1,'L'),(-1,'R'),(0,'Bench')]:
        x=s*403
        p=Part('Seat_'+side,(x,22 if s else 911,624))
        if s:
            for i in (-1,1):
                p.box(black,(x+i*165,-12,521),(57,418,105),16,0)
                p.pin(iron,(x+i*211,172,654),(x+i*245,172,654),34,10)
            p.box(vinyl,(x,-12,564),(474,437,78),24,0)
            p.box(black,(x+s*239,-51,571),(19,73,25),7,0)
            p.box(black,(x+s*239,25,571),(19,23,29))
            p.box(vinyl,(x-s*246,101,651),(45,56,120),9,0,tilt(27))
            p.box(red,(x-s*246,74,706),(38,45,11),0,0,tilt(27))
        else:
            p.box(carpet,(0,899,528),(1122,424,136),32,0)
            p.box(leather,(0,889,637),(226,446,133),34,0)
            p.box(leather,(0,1104,909),(222,150,501),39,0,tilt(-12))
        for cx in ([x] if s else [-332,332]):
            for back in (False,True):
                if back:
                    rings=[(0,193,-2,49),(39,221,6,63),(127,233,12,74),(244,228,0,66),(363,225,0,65),(450,215,7,67),(499,191,6,57),(514,156,3,41)] if s else [(0,208,0,57),(76,227,6,65),(218,231,8,68),(369,236,4,64),(442,239,8,66),(466,203,5,48)]
                    base=V((cx,183 if s else 1047,674 if s else 704))
                    def xyz(i,j,k):return base+V((i,.231*k-j,k+.231*j))
                else:
                    rings=[(-240,184,6,37),(-219,226,9,58),(-104,241,7,73),(14,237,-1,69),(136,232,-2,66),(216,214,1,55),(233,189,0,36)] if s else [(-218,185,3,39),(-192,226,4,65),(-87,232,0,76),(42,232,-3,75),(159,229,-2,67),(203,198,-1,42)]
                    base=V((cx,-23 if s else 892,624 if s else 629))
                    def xyz(i,j,k):return base+V((i,k,j))
                def outline(k,w,j,r):
                    scale=(1 if s else .45)*min(1,r/57)
                    return [xyz(u*w,j+v*r,k) for u,v in [(1,0),(.978,.72),(.85,1+scale*.32),(.72,1+scale*.35),(.55,.95),(.28,1.055),(0,.965),(-.28,1.055),(-.55,.95),(-.72,1+scale*.35),(-.85,1+scale*.32),(-.978,.72),(-1,0),(-.851,-.89),(-.63,-1),(.847,-.90)]]
                p.loft(leather,[outline(*row) for row in rings],concave=True)
                if s:
                    for side_ in [-1,1]:
                        p.pipe(vinyl,[xyz(side_*w*.978,j+r*.719,k) for k,w,j,r in rings[1:-1]],1.3,4)
                for k,w,j,r in (rings[2],rings[3]):
                    p.pipe(black,[xyz(a*w,j+r*b,k) for a,b in [(-.55,.95),(-.28,1.055),(0,.965),(.28,1.055),(.55,.95)]],1.4,4)
            if s:
                p.box(leather,(cx,292,842),(342,24,235),21,1,tilt(-13))
            else:
                p.box(vinyl,(cx*.45,978,682),(40,53,80),6,0,tilt(29))
                p.box(red,(cx*.45,959,718),(32,34,11),0,0,tilt(29))
            hy=274 if s else 1133
            hz=1287 if s else 1266
            for dx in [-74,74]:p.pin(silver,(cx+dx,hy+18,hz-136),(cx+dx,hy+6,hz-55),6,6)
            p.loft(leather,[[(cx+i,hy+u*61*r,hz+v*87*r) for u,v in [(1,.6),(.6,.95),(-.61,.98),(-1,.58),(-1,-.60),(-.57,-1),(.66,-1),(.97,-.64)]] for i,r in [(-145,.61),(-125,.98),(125,.98),(145,.61)]])
        p.mesh(55)

def doorcards():
    for s,side in ((1,'L'),(-1,'R')):
        for front in (True,False):
            a,b=(-703,220) if front else (353,1108)
            p=Part('DoorCard_'+('F' if front else 'R')+side,(779*s,(a+b)*.5,768))
            levels=[(485,b-37 if front else 796),(528,b-2 if front else 824),(671,b if front else 866),(745,b if front else 908),(818,b if front else 979),(875,b),(1045,b-13)]
            p.loft(vinyl,[[(x*s,y,z) for x,y in [(772,a),(772,y1),(803,y1),(803,a)]] for z,y1 in levels])
            p.box(leather,(783*s,(a+b)/2,1033),(51,b-a-19,50),0,0)
            p.box(carpet,(769*s,(a+levels[0][1])/2,572),(18,levels[0][1]-a-40,142))
            h=a+(272 if front else 53)
            p.box(leather,(764*s,h+366,912),(46,538,166),28,0)
            p.box(walnut,(757*s,h+379,992),(51,521,41),11,0)
            p.box(black,(759*s,h+(41 if front else 70),937),(39,117,90))
            p.box(iron,(731*s,h+(43 if front else 72),918),(22,85,16))
            p.box(red,(727*s,h+(26 if front else 55),937),(8,11,14))
            p.box(black,(736*s,h+184,904),(23,63,128),0,0,tilt(25))
            for z in [879,926]:
                p.box(vinyl,(717*s,h+184+(904-z)*.46,z),(19,38,26),0,0,tilt(25))
            p.box(vinyl,(727*s,h+331,827),(74,412,62))
            p.box(leather,(722*s,h+473,820),(97,312,77),18,0)
            p.box(red,(757*s,h+452,760),(35,132,27))
            p.box(black,(765*s,a+(108 if front else 138),631),(28,147,132),41,0)
            if front:p.box(iron,(748*s,a+106,631),(7,69,11))
            p.mesh(40)

def lining():
    p=Part('Cabin')
    p.box(carpet,(0,68,448),(1506,1598,24))
    p.box(carpet,(0,1038,454),(1160,379,24))
    p.box(carpet,(0,20,488),(217,1247,97),28,1)
    p.box(carpet,(0,-710,751),(1482,60,601))
    p.box(carpet,(0,1177,521),(1160,176,168))
    for s in (-1,1):
        p.box(carpet,(757*s,-18,461),(47,1479,42))
        p.box(black,(409*s,-448,466),(464,403,13),22)
        p.box(black,(404*s,498,465),(449,322,11),27)
        p.box(cloth,(744*s,310,767),(21,171,628),6)
        p.box(trim,(679*s,287,1356),(24,53,134),7,0)
        p.loft(cloth,[[(x*s,y,z) for x,y in [(u-4,267),(u+4,267),(u+4,308),(u-4,308)]] for u,z in [(727,531),(695,979),(668,1386)]])
        p.box(black,(693*s,286,1092),(24,51,48),7,0)
        p.box(cream,(384*s,13,1570),(392,117,29),11,2,tilt(7))
    p.box(cream,(0,2,1572),(242,134,43),31)
    p.box(cloth,(0,-8,1548),(133,56,14),9)
    p.pin(black,(0,-67,1571),(0,-198,1457),12)
    p.box(black,(0,-192,1450),(219,31,72),12,1)
    p.box(silver,(0,-176,1450),(203,7,55),10,1)
    p.mesh()

def cargo():
    p=Part('Luggage',(0,1661,711))
    p.box(carpet,(0,1656,596),(1166,1007,48))
    p.box(carpet,(0,1974,586),(1492,366,60))
    p.box(vinyl,(0,2113,638),(1294,77,41),11,2)
    p.box(black,(0,2104,658),(228,59,15),11,2)
    p.box(iron,(0,2104,666),(58,45,17))
    for s in (-1,1):
        profile=[(1144,577),(1789,577),(1782,692),(1753,746),(1697,810),(1606,853),(1461,865),(1144,865)]
        for a,b,m in [(556,583,carpet),(576,766,vinyl)]:
            if m==carpet:
                p.loft(m,[[(s*x,t,z) for t,z in profile] for x in (a,b)])
            else:
                p.loft(m,[[(s*x,t,z) for t,z in [(1144,828),(1628,828),(1628,837),(1598,860),(1571,865),(1144,865)]] for x in (a,b)])
                p.box(vinyl,(662*s,1742,827),(173,183,68),23,0)
        p.box(vinyl,(s*729,1667,961),(107,927,205),21,0)
        p.box(cloth,(s*745,1962,772),(125,346,312),32,0)
        p.box(black,(s*677,1785,923),(28,473,91),18,0)
        p.box(iron,(s*488,1940,620),(49,54,9),9)
        p.box(carpet,(s*291,1163,874),(557,31,505),16,1,tilt(-12))
        p.box(iron,(s*256,1215,1118),(59,34,23))
    p.pin(vinyl,(-633,1213,1114),(633,1213,1114),24,10)
    p.pin(iron,(-48,1213,1114),(48,1213,1114),26,10)
    # Vinyl cover over the left-hand vertical spare.
    axis=(1,0,.171)
    c=(395,1656,1004)
    p.turn(leather,c,axis,[(-121,173),(-125,294),(-113,333),(-88,358),(-56,363),(65,363),(97,348),(111,312)],28)
    p.turn(vinyl,c,axis,[(-114,331),(-111,339),(-105,343),(-103,338)],28,True)
    p.box(black,(268,1656,1036),(9,245,8),0,0,Matrix.Rotation(radians(-10),3,'Y'))
    p.mesh(52)
def controls():
    p=Part('Steering_Wheel',(403,-351,998))
    center=p.center;wheel=tilt(26);axis=wheel@V(Y)
    def local(x,y,z):return center+wheel@V((x,y,z))
    p.loft(leather,[[local((171+16*cos(pi*j/4))*cos(i*pi/18),15*sin(pi*j/4),(171+16*cos(pi*j/4))*sin(i*pi/18)) for j in range(8)] for i in range(36)],True)
    p.turn(black,center,axis,[(-106,42),(-60,51),(-51,50)],10)
    p.loft(leather,[[local(x*sx,y,z*sz) for x,z in [(1,.38),(.92,.74),(.63,.98),(-.63,.98),(-.92,.74),(-1,.38),(-.63,-.69),(-.38,-1.23),(.38,-1.23),(.63,-.69)]] for sx,y,sz in [(68,-79,45),(99,-49,72),(91,-20,64),(74,-10,55)]])
    for s in (-1,1):
        p.pin(leather,local(69*s,-39,-9),local(s*168,0,4),33,8,27)
        p.box(black,local(126*s,6,0),(44,21,66),9,1,wheel)
        for z in (-13,13):
            p.box(vinyl,local(126*s,22,z),(29,8,19),0,1,wheel)
    p.pin(leather,local(0,-35,-67),local(0,0,-169),37,8,27)
    p.label(local(0,-9,0),(-77,0,0),wheel@V((0,0,69)),(1544,10,2040,500))
    p.mesh(55)

    p=Part('Dashboard',(0,-614,938))
    def section(x,h):
        return [(x,y,z) for y,z in [(-736,862),(-735,1039),(-695,1070+h*.22),(-628,1088+h*.67),(-579,1088+h),(-548,1074+h*.96),(-529,1000),(-506,919),(-506,837),(-619,812)]]
    p.loft(vinyl,[section(*row) for row in [(-733,-34),(-710,-13),(-618,-3),(-376,0),(-213,3),(-161,20),(-112,37),(34,39),(358,38),(591,31),(649,14),(732,-23)]])
    p.box(vinyl,(0,-627,791),(1445,209,211),27,0)
    p.box(leather,(-411,-531,976),(577,64,182),17,0)
    p.box(vinyl,(-401,-514,775),(471,38,151),12,1,tilt(7))
    p.box(walnut,(-446,-491,887),(572,22,44),7,1)
    p.label((-559,-479,887),(-73,0,0),(0,0,28),(789,711,1490,879))
    p.box(walnut,(641,-502,869),(174,35,81),9,1)
    p.box(black,(641,-482,870),(149,11,68),6,1)
    p.pin(vinyl,(693,-479,871),(693,-452,871),21,10)
    for x in [601,632]:p.box(vinyl,(x,-475,873),(22,18,37))
    for x in (-694,-188,695):
        p.box(black,(x,-515,986),(62,50,123),10,1)
        for i in range(-1,2):p.box(vinyl,(x+13*i,-489,986),(5,7,103))
        p.box(trim,(x,-483,987),(6,9,24))
    # Central stack. Climate panel and four accessory switches set in walnut.
    p.box(vinyl,(0,-542,904),(308,151,358),27,1)
    p.box(black,(0,-471,1018),(236,28,111),12,1)
    p.label((0,-456,1018),(-222,0,0),(0,0,98),(6,516,758,866))
    p.pin(iron,(87,-457,1041),(87,-442,1041),12,10)
    p.pin(vinyl,(-91,-456,995),(-91,-442,995),13,10)
    for x in (-61,61):
        p.box(black,(x,-471,933),(112,36,49),9,1)
        for z in [923,936,948]:
            p.box(vinyl,(x,-453,z),(96,9,4))
    p.box(walnut,(51,-478,854),(386,46,89),13,1)
    p.label((0,-454,854),(-219,0,0),(0,0,62),(4,878,754,1017))
    p.label((174,-454,854),(-102,0,0),(0,0,54),(783,895,1494,989))
    for x in [60,11,-52]:
        p.pin(black,(x,-454,854),(x,-435,854),20 if x>0 else 13,12)
        p.box(iron,(x,-435,854),(6,7,28 if x>0 else 18),0,1,Matrix.Rotation(radians(36 if x>30 else -46),3,'Y'))
    p.box(vinyl,(0,-517,738),(231,103,158),15,1)
    p.box(black,(0,-466,761),(199,17,65),7,1)
    p.turn(black,center,axis,[(-265,51),(-142,59),(-103,47)],10)
    for s in [-1,1]:
        p.pin(black,local(s*34,-131,-9),local(s*140,-69,7),6,6)
        p.pin(black,local(s*131,-74,6),local(s*162,-62,9),9,8,11)
    p.mesh(46)
    p=Part('Instruments',(403,-496,1001))
    # Deeply hooded cluster, shared overhang for instruments and radio.
    def dial_profile(x,z):
        return [(x,y,h) for y,h in [(-626,1033),(-625,z-15),(-561,z),(-481,z),(-455,z-13),(-459,z-26),(-551,z-32),(-571,1033)]]
    p.loft(leather,[dial_profile(x,z) for x,z in [(-154,1110),(-128,1132),(-41,1140),(139,1142),(396,1143),(591,1137),(638,1118),(666,1085)]],concave=True)
    p.box(black,(402,-516,1021),(467,61,163),18,1)
    p.label((402,-484,1021),(-437,0,0),(0,0,145),(4,7,1527,501))
    p.mesh(45)
    p=Part('Console',(0,-71,623))
    p.box(vinyl,(0,-76,558),(238,831,166),29,0)
    p.box(vinyl,(0,-216,632),(229,437,43),19,2)
    p.box(black,(0,-336,654),(186,183,12),11,2)
    p.box(vinyl,(0,185,656),(234,313,184),42,0)
    p.loft(leather,[[(i*w,j*l+173,z) for i,j in [(1,.78),(.76,1),(-.76,1),(-1,.78),(-1,-.78),(-.76,-1),(.76,-1),(1,-.78)]] for z,w,l in [(740,109,149),(758,117,166),(799,114,165),(812,95,144)]])
    for y in [-71,-167]:
        p.turn(black,(-48,y,655),Z,[(0,46),(3,46),(3,39),(0,39)],12,True)
        p.pin(black,(-48,y,651),(-48,y,655),40,12)
    p.mesh()
    p=Part('Gearshift',(0,-342,649))
    p.label((48,-332,661),(0,157,0),(-29,0,0),(788,533,1493,682))
    p.box(vinyl,(-14,-337,661),(24,144,6))
    p.pin(black,(-14,-383,660),(-14,-352,816),10)
    p.box(leather,(-14,-351,830),(108,56,47),15,0)
    p.pin(iron,(37,-351,830),(52,-351,830),13)
    p.box(vinyl,(128,-323,571),(84,228,104),23,0)
    p.box(black,(132,-324,623),(61,177,6))
    p.pipe(black,[(129,-323,622),(129,-309,674),(129,-316,687),(129,-375,687)],13,8)
    p.mesh(51)
    p=Part('Handbrake',(73,19,640))
    p.pin(black,(73,30,633),(73,-42,658),15)
    p.pin(leather,(73,-42,658),(73,-193,683),17)
    p.pin(silver,(73,-193,683),(73,-206,686),8)
    p.mesh()
    p=Part('Pedals',(403,-597,566))
    for x,brake in [(297,False),(435,True)]:
        p.pin(iron,(x,-681,733),(x,-564,576),9,6)
        p.box(black,(x,-563,558),(123 if brake else 44,19,69 if brake else 118),8,1,tilt(28))
    p.mesh()


def engine():
    # 5.2 Magnum V8, service items as seen from the front in photos 5 and 55.
    p=Part('EngineBay',(0,-1410,764))
    yellow=mat('Caps',(.87,.64,.027),.34)
    white=mat('Reservoir',(.486,.56,.47),.42)
    p.box(black,(0,-1393,462),(860,1257,56))
    p.box(iron,(0,-2015,685),(1457,44,457))
    p.box(paint,(0,-769,737),(1465,47,621))
    p.box(black,(0,-798,879),(1111,24,342),16,1)
    p.box(black,(0,-799,1047),(1411,26,17))
    for s in (-1,1):
        p.loft(paint,[[(s*x,t,z) for x,z in [(421,463),(437,463),(448,654),(503,805),(504,828),(461,828),(424,684),(421,641)]] for t in (-2028,-763)],concave=True)
        p.loft(paint,[[(s*x,y,z) for x,z in [(462,829),(736,829),(736,h),(699,h),(682,861),(462,845)]] for y,h in [(-2036,931),(-1743,959),(-1341,989),(-792,1014)]],concave=True)
        p.box(black,(s*698,-1413,967),(28,1123,20),0,0,tilt(3.8))
        for y in [-1962,-1604,-1172,-934]:
            z=967+(y+1413)*.066
            p.pin(iron,(s*698,y,z+1),(s*698,y,z+17),13,6)
    p.box(paint,(0,-2011,911),(1437,53,63),12,2)
    p.box(black,(0,-1998,944),(1088,33,23),9,0)
    p.box(black,(0,-2020,945),(121,32,18))
    p.pin(iron,(0,-2018,943),(0,-2018,957),18,10)
    # Radiator and prominent shroud in front of the accessory drive.
    p.box(black,(0,-1938,677),(825,101,476),19,1)
    p.box(black,(0,-1941,917),(735,102,45),12,0)
    p.pin(silver,(-321,-1933,933),(-321,-1933,962),33,12)
    p.pin(black,(-321,-1933,961),(-321,-1933,964),22,10)
    p.label((11,-1941,941),(502,0,0),(0,71,0),(1552,826,2037,1014))
    p.turn(black,(0,-1903,650),Y,[(0,260),(45,267),(91,272),(154,269),(161,261)],28)
    p.turn(vinyl,(0,-1903,650),Y,[(105,269),(108,275),(119,275),(120,268)],28,True)
    for i in range(-5,6):
        a=i*pi/18
        p.box(black,(274*sin(a),-1762,650+274*cos(a)),(29,12,4),0,0,Matrix.Rotation(a,3,'Y'))
    # V cylinder banks, cast aluminum intake and distributor.
    p.box(iron,(0,-1330,619),(294,643,309),48,1)
    for s in (-1,1):
        bank=Matrix.Rotation(radians(s*39),3,'Y')
        p.box(iron,(s*176,-1321+s*20,690),(219,594,190),21,1,bank)
        p.box(silver,(s*239,-1321+s*20,757),(199,594,45),15,2,bank)
        p.box(black,(s*278,-1321+s*20,800),(167,565,63),20,1,bank)
        for t in (-39,0,39):
            p.box(vinyl,V((s*278,-1321+s*20,800))+bank@V((t,0,33)),(9,486,9),0,0,bank)
        for j in range(4):
            y=-1519+129*j+s*20
            p.pipe(iron,[(s*281,y,701),(s*354,y,665),(s*362,y+25,586),(s*341,y+79,536)],21,6)
            p.pipe(black,[(s*121,-937+j*15,819),(s*(223+20*j),-989,904),(s*(342+11*j),y+90,824),(s*368,y,727)],7)
    p.turn(iron,(0,-1269,778),Y,[(-251,95),(-188,126),(188,129),(249,86)],12)
    p.turn(silver,(0,-1090,875),Z,[(0,98),(23,113),(63,100),(77,78)],14)
    p.turn(black,(26,-920,774),Z,[(0,62),(68,57),(83,50)],10)
    p.pin(black,(275,-1411,820),(275,-1411,884),35,10)
    p.pin(yellow,(275,-1411,881),(275,-1411,891),31,10)
    # Serpentine drive and alternator with exposed vents.
    p.turn(silver,(-145,-1625,811),Y,[(-37,51),(-8,72),(25,78),(125,73),(142,60)],16)
    for i in range(14):
        a=i*pi/7
        p.box(black,(-145+71*sin(a),-1624,811+71*cos(a)),(14,32,14),0,0,Matrix.Rotation(a,3,'Y'))
    p.turn(silver,(100,-1577,832),Y,[(-71,51),(-42,65),(89,67),(106,62)],14)
    for x,z,r in [(-145,811,33),(104,828,59),(13,535,75),(232,699,57),(-205,610,52),(-54,714,42)]:
        p.turn(iron,(x,-1648,z),(0,-1,0),[(0,r),(36,r),(41,r-3),(48,r*.44)],12)
        p.pin(silver,(x,-1694,z),(x,-1705,z),13,6)
    p.pipe(black,[(-177,-1673,827),(-154,-1673,848),(99,-1673,893),(149,-1673,869),(281,-1673,733),(283,-1673,665),(64,-1673,475),(-11,-1673,457),(-224,-1673,554),(-258,-1673,617)],14,4,True)
    # Snorkel and convoluted inlet duct running to the driver's side airbox
    p.turn(vinyl,(0,-1084,919),Z,[(0,117),(14,132),(46,129),(61,85),(65,25)],22)
    p.pin(black,(0,-1084,982),(0,-1084,996),14,8)
    p.pipe(vinyl,[(49,-1081,948),(142,-1099,947),(224,-1147,936),(286,-1219,927)],58,12)
    a=V((237,-1163,932));b=V((421,-1521,885));axis=b-a
    p.pin(black,a,b,61,12)
    for i in range(14):
        pt=a+axis*(i+.33)/14
        p.pin(iron if i in (0,13) else vinyl,pt,pt+axis.normalized()*12,67,12)
    p.pipe(black,[(412,-1507,885),(460,-1578,877),(507,-1657,835)],56,12)
    p.box(black,(547,-1742,847),(219,326,110),18,2)
    p.loft(vinyl,[[(547+x*w,-1742+y*h,z) for x,y in [(1,.92),(.91,1),(-.91,1),(-1,.92),(-1,-.92),(-.91,-1),(.91,-1),(1,-.92)]] for w,h,z in [(119,165,844),(119,165,856),(89,135,943),(78,131,949)]])
    for s in (-1,1):
        for i in range(-2,3):p.box(black,(547+s*44+i*14,-1742,949),(6,224,6))
    # Upper radiator hose, refrigerant hard lines and heater circuit.
    p.pipe(black,[(323,-1937,902),(321,-1856,890),(249,-1743,896),(114,-1616,922),(-8,-1542,916),(-73,-1491,864)],29,12)
    p.pin(iron,(323,-1923,903),(322,-1901,899),33,10)
    p.pipe(silver,[(-512,-965,915),(-576,-939,1010),(-312,-901,1029),(-208,-947,1002),(-174,-1131,929),(-181,-1322,883),(-127,-1434,914),(142,-1445,923),(190,-1484,925),(126,-1526,902)],12,8)
    p.pipe(iron,[(-422,-1672,874),(-309,-1558,891),(-180,-1440,930),(-79,-1404,954),(42,-1427,940),(178,-1465,938),(172,-1511,929),(125,-1518,897)],13,8)
    p.pipe(black,[(-429,-1534,916),(-288,-1534,916),(-184,-1430,959),(-97,-1412,972),(74,-1428,965),(214,-1429,905),(389,-1311,837)],11,8)
    p.pipe(black,[(-290,-851,946),(-270,-982,921),(-238,-1086,944),(-217,-1229,871),(-153,-1311,853)],14,8)
    # Firewall equipment and service bottles
    p.turn(black,(416,-811,864),(0,-1,0),[(0,129),(43,136),(78,124),(94,77)],16)
    p.pin(iron,(416,-898,862),(416,-1062,862),39,12)
    p.box(white,(417,-999,926),(83,134,83),26)
    p.pin(yellow,(417,-999,958),(417,-999,980),32,12)
    p.box(white,(-561,-1087,882),(199,316,132),29)
    p.box(white,(-506,-1109,910),(163,259,84),26)
    p.pin(yellow,(-565,-1130,945),(-565,-1130,969),41,10)
    p.pin(cream,(-473,-1130,949),(-473,-1130,965),24)
    p.box(white,(597,-1097,896),(189,428,143),45)
    p.box(white,(569,-1173,908),(147,232,133),34)
    p.pin(yellow,(562,-1201,967),(562,-1201,990),44,14)
    p.box(yellow,(562,-1201,990),(58,11,7))
    p.turn(black,(-542,-1317,897),Y,[(-14,62),(68,64),(84,57)],14)
    p.pipe(black,[(-546,-1346,907),(-581,-1389,956),(-495,-1439,962),(-398,-1476,936),(-330,-1468,847)],17,8)
    # Fuse box, passenger side battery and its retaining strap.
    p.box(black,(-548,-1447,887),(244,157,92),16)
    p.box(vinyl,(-548,-1447,932),(247,159,27),15)
    p.box(black,(-541,-1737,862),(247,313,95),13)
    p.box(vinyl,(-541,-1737,911),(252,312,29),11)
    p.box(iron,(-541,-1737,931),(31,338,11))
    for s in (-1,1):
        x=-541+s*87
        p.pin(iron,(x,-1621,920),(x,-1621,948),19,8)
        p.pipe(black if s<0 else red,[(x,-1621,937),(x+s*24,-1545,943),(-387,-1437,878),(-329,-1331,741)],9,6)
        p.label((-541+s*65,-1789,927),(85,0,0),(0,131,0),(1549,536,2031,785))
    p.mesh(49)
exec((Path(__file__).parent/"cabin_review.py").read_text())
