"""Audi 80 B3 cloth interior and analog cluster. Geometry helpers from Tools/ZJ.
All dimensions in mm, x left y aft z up. Run cabin_dials.py with Pillow first.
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
    m = bpy.data.materials.new(name if name=='Paint' else 'Audi80_'+name)
    m.diffuse_color = (*rgb,1)
    m.roughness,m.metallic = rough,metal
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Roughness'].default_value=rough
    p.inputs['Metallic'].default_value=metal
    return m

paint=mat('Paint',(.205,.021,.043),.28,.25)
trim=mat('Platinum',(.272,.265,.241),.56)
cloth=mat('Fabric',(.184,.193,.18),.69)
vinyl=mat('Slate',(.048,.051,.056),.52)
leather=mat('Charcoal',(.022,.025,.028),.368)
black=mat('Black',(.008,.010,.011),.51)
iron=mat('Iron',(.125,.146,.167),.39,.53)
silver=mat('Alloy',(.47,.508,.54),.31,.61)
cream=mat('Ivory',(.62,.582,.48),.54)
red=mat('Signal',(.63,.027,.014),.31)
carpet=mat('Carpet',(.047,.043,.054),.83)
dials=mat('Dials',(1,1,1),.47)
image=dials.node_tree.nodes.new('ShaderNodeTexImage')
atlas=out/'Audi80Dials.png'
if not atlas.is_file():atlas=out.parents[1]/'Assets/Driving/Models/Audi80/Audi80Dials.png'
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

def seats():
    for s,tag in [(1,'L'),(-1,'R'),(0,'Bench')]:
        x=s*355
        p=Part('Seat_'+tag,(x,-30 if s else 805,440))
        if s:
            for i in (-1,1):
                p.box(black,(x+i*163,-13,310),(48,431,72),8,0)
                p.pin(iron,(x+i*192,160,441),(x+i*236,160,441),32,10)
            p.box(vinyl,(x,-16,341),(435,415,73),17,0)
            p.box(black,(x-s*239,78,435),(39,53,112),9,0,tilt(27))
            p.box(red,(x-s*239,52,488),(34,42,12),0,0,tilt(27))
        else:
            p.box(carpet,(0,749,334),(1232,401,133),34,0)
            p.box(cloth,(0,782,420),(278,432,124),31,0)
            p.box(trim,(0,1020,682),(275,131,471),39,0,tilt(-17))
        for cx in ([x] if s else [-355,355]):
            for back in (False,True):
                if back:
                    rings=[(0,191,0,48),(26,217,5,60),(127,223,13,71),(251,220,1,65),(368,213,3,61),(450,204,7,67),(499,184,6,56),(514,156,3,41)] if s else [(0,235,0,54),(76,245,6,61),(222,240,8,72),(343,241,4,64),(432,230,8,55),(456,208,5,38)]
                    base=V((cx,146 if s else 950,455 if s else 477))
                    slope=.268 if s else .309
                    def xyz(i,j,k):return base+V((i,slope*k-j,k+slope*j))
                else:
                    rings=[(-240,177,6,40),(-201,220,9,60),(-107,231,4,65),(6,227,-3,64),(112,222,-5,62),(182,208,2,53),(222,182,0,36)] if s else [(-218,212,3,40),(-186,244,4,63),(-87,243,0,70),(42,241,-3,70),(143,232,-2,67),(204,198,-1,42)]
                    base=V((cx,-28 if s else 779,405 if s else 419))
                    def xyz(i,j,k):return base+V((i,k,j))
                def outline(k,w,j,r):
                    scale=(1 if s else .42)*min(1,r/57)
                    return [xyz(u*w,j+v*r,k) for u,v in [(1,0),(.978,.72),(.85,1+scale*.36),(.72,1+scale*.38),(.59,.95),(.28,1.055),(0,.99),(-.28,1.055),(-.59,.95),(-.72,1+scale*.38),(-.85,1+scale*.36),(-.978,.72),(-1,0),(-.851,-.89),(-.63,-1),(.847,-.90)]]
                p.loft(cloth,[outline(*row) for row in rings],concave=True)
                # Contrast fabric on the inset, piping between folds.
                for k,r in enumerate(rings[:-1]):
                    t=rings[k+1]
                    p.loft(trim,[[xyz(w*u,radius*b+j+d,a) for u,b,d in [
                        (-.575,.96,2),(-.28,1.055,2),(0,.99,2),(.28,1.055,2),(.575,.96,2),(.575,.96,-5),(.28,1.055,-5),(0,.99,-5),(-.28,1.055,-5),(-.575,.96,-5)]]
                        for a,w,j,radius in [(r[0]+1,*r[1:]),(t[0]-1,*t[1:])]],concave=True)
            if s:
                for dx in [-74,74]:p.pin(silver,(cx+dx,266,929),(cx+dx,287,1032),6,6)
                p.loft(cloth,[[(cx+i,293+u*52*r+v*11,1084+v*76*r) for u,v in [(1,.6),(.6,.95),(-.61,.98),(-1,.58),(-1,-.60),(-.57,-1),(.66,-1),(.97,-.64)]] for i,r in [(-135,.61),(-114,.98),(114,.98),(135,.61)]])
            else:
                p.box(trim,(cx,1079,915),(289,114,153),44,1,tilt(-17))
                p.box(vinyl,(cx*.45,913,495),(40,53,80),6,0,tilt(29))
                p.box(red,(cx*.45,894,531),(32,34,11),0,0,tilt(29))
                p.box(leather,(cx*1.35,915,700),(44,7,480),0,0,tilt(-17))
        p.mesh(55)
def doorcards():
    for s,side in ((1,'L'),(-1,'R')):
        for front in (True,False):
            a,b=(-762,193) if front else (321,1052)
            p=Part('DoorCard_'+('F' if front else 'R')+side,(747*s,(a+b)*.5,592))
            levels=[(306,867,751),(399,877,762),(541,920,767),(638,978,767),(739,1051,756),(820,1044,748),(886 if front else 924,1011,723)]
            p.loft(leather,[[(x*s,y,z) for x,y in [(w-18,a),(w-18,b if front else y1),(w+36,b if front else y1),(w+36,a)]] for z,y1,w in levels])
            h=a+(314 if front else 101)
            p.loft(cloth,[[(x*s,y,z) for x,y in [(w,a+34),(w,y1),(w+39,y1),(w+39,a+34)]] for z,y1,w in [(609,b-84,738),(731,b-51,729),(867,b-44,712)]])
            p.box(black,(718*s,h+85,751),(39,108,66))
            p.box(silver,(695*s,h+91,741),(14,79,15))
            p.box(silver,(695*s,h+61,753),(14,19,30))
            p.box(vinyl,(701*s,h+49,637),(53,181,43),9,0,tilt(-32))
            p.box(vinyl,(700*s,h+291,589),(80,374,52),12,0)
            p.box(black,(742*s,h+276,478),(34,368,122))
            p.pin(black,(742*s,h+8,508),(703*s,h+8,508),27,8)
            p.box(leather,(699*s,h+31,475),(18,97,21),0,0,tilt(-46))
            p.pin(vinyl,(698*s,h+64,444),(665*s,h+64,444),16,6)
            p.mesh(40)
def lining():
    p=Part('Cabin')
    p.box(carpet,(0,52,263),(1461,1674,24))
    p.box(carpet,(0,932,260),(1041,327,25))
    p.box(carpet,(0,20,309),(199,1360,89),27,1)
    p.box(carpet,(0,-751,528),(1390,60,601))
    p.box(carpet,(0,1325,919),(1380,407,27),0,1,tilt(5))
    p.box(carpet,(0,1094,650),(1059,87,553),0,1,tilt(-16))
    for s in (-1,1):
        p.box(carpet,(712*s,-18,277),(39,1742,49))
        p.box(black,(368*s,-468,277),(464,403,7),22)
        p.box(black,(363*s,425,277),(417,287,7),22)
        p.box(black,(479*s,1325,930),(180,207,16),21,2,tilt(5))
        # Matte pillar covers overlap the sightlines into the moving door gaps.
        p.loft(leather,[[(x*s,y,z) for x,y in [(u-9,a),(u+6,a),(u+6,b),(u-9,b)]]
            for z,u,a,b in [(282,704,196,328),(724,723,196,342),(865,698,197,344),(943,680,208,334),(1248,589,231,300),(1301,562,224,285)]])
        p.loft(leather,[[(x*s,y,z) for x,y in [(u-15,a),(u+4,a),(u+4,b),(u-15,b)]]
            for z,u,a,b in [(725,709,1035,1110),(899,693,962,1100),(979,669,952,1074)]])
        p.loft(leather,[[(x*s,y,z) for x,y in [(u-16,a),(u+8,a),(u+8,b),(u-16,b)]]
            for z,u,a,b in [(705,709,-816,-682),(853,696,-808,-674),(905,692,-775,-661),(933,688,-749,-684)]])
        p.box(black,(658*s,262,1109),(35,61,46),7,0)
        p.box(trim,(331*s,-96,1286),(353,127,23),11,2,tilt(7))
    p.box(trim,(0,-54,1304),(201,110,30),23)
    p.box(cream,(0,-58,1286),(131,57,14),9)
    p.pin(black,(0,-236,1300),(0,-248,1208),12)
    p.box(black,(0,-245,1203),(224,28,69),12,1)
    p.box(silver,(0,-230,1203),(207,7,55),10,1)
    p.mesh()
def controls():
    p=Part('Steering_Wheel',(355,-330,790))
    center=p.center;wheel=tilt(24);axis=wheel@V(Y)
    def local(x,y,z):return center+wheel@V((x,y,z))
    p.loft(leather,[[local((171+15*cos(pi*j/4))*cos(i*pi/18),16*sin(pi*j/4),(171+15*cos(pi*j/4))*sin(i*pi/18)) for j in range(8)] for i in range(36)],True)
    p.turn(black,center,axis,[(-97,40),(-42,51)],10)
    p.loft(leather,[[local(x*sx,y,z*sz) for x,z in [(1,.81),(.86,.99),(-.86,.99),(-1,.81),(-.87,.46),(-.84,-.43),(-.90,-.88),(-.81,-.99),(.81,-.99),(.90,-.88),(.84,-.43),(.87,.46)]] for sx,y,sz in [(68,-59,45),(117,-25,66),(111,0,66),(91,8,58)]],concave=True)
    for s in (-1,1):
        for k in (-1,1):
            p.loft(leather,[[local(s*x,y+v*a,k*(z+h*b)) for v,h in [(-1,-.60),(-.6,-1),(.62,-1),(1,-.69),(1,.65),(.58,1),(-.63,1),(-1,.58)]] for x,y,z,a,b in [(88,-21,44,21,19),(112,-12,49,17,18),(144,-4,57,15,20),(162,0,62,11,26)]])
    p.label(local(0,9,0),(-112,0,0),wheel@V((0,0,56)),(1544,10,2040,250))
    p.mesh(55)
    p=Part('Dashboard',(0,-611,721))
    def section(x,h):
        return [(x,y,z) for y,z in [(-898+135*(x/710)**2,749),(-869+128*(x/710)**2,857),(-750+77*(x/710)**2,879+h*.24),(-670,895+h*.55),(-599,893+h),(-512,883+h*.92),(-505,857+h*.84),(-549,817),(-540,716),(-512,683),(-525,650),(-684,611)]]
    p.loft(leather,[section(*row) for row in [(-707,-36),(-675,-13),(-547,-5),(-309,0),(-164,2),(113,6),(154,29),(211,56),(270,71),(354,77),(430,74),(532,54),(572,22),(629,-12),(703,-46)]],concave=True)
    p.box(vinyl,(-427,-601,583),(548,161,185),14,1)
    p.box(leather,(-397,-504,588),(481,41,151),12,1,tilt(7))
    p.box(black,(-314,-475,614),(111,16,31),7,1)
    p.pin(silver,(-314,-471,614),(-314,-462,614),7,8)
    p.turn(black,center,axis,[(-268,51),(-135,57),(-95,41)],12)
    for s in [-1,1]:
        p.pin(black,local(s*31,-119,-9),local(s*140,-69,7),7,6)
        p.box(black,local(s*161,-62,9),(54,22,18),4,0,wheel)
    for x in [-622,623,0]:
        w,h=(203,78) if not x else (115,70)
        p.box(black,(x,-516,773),(w+21,67,h+17),5,1)
        p.label((x,-480,773),(-w,0,0),(0,0,h),(780,694,1532 if not x else 1283,1021))
    p.mesh()
    p=Part('Instruments',(355,-536,810))
    p.box(black,(355,-530,810),(362,48,128),28,1)
    p.label((355,-503,810),(-336,0,0),(0,0,111),(3,3,1530,503))
    p.mesh()
    p=Part('Console',(0,-400,539))
    p.box(leather,(0,-527,612),(263,130,247),13,1)
    p.label((0,-460,704),(-217,0,0),(0,0,47),(780,513,1535,679))
    p.label((0,-459,642),(-210,0,0),(0,0,70),(2,514,764,764))
    p.pin(black,(83,-460,629),(83,-442,629),14,12)
    p.label((0,-459,564),(-216,0,0),(0,0,72),(2,770,764,1020))
    for x in [-69,0,69]:
        p.pin(black,(x,-460,564),(x,-442,564),22,12)
        p.box(vinyl,(x,-434,564),(14,17,35),4,1)
        p.box(cream,(x,-425,574),(4,2,6))
    p.box(black,(0,-450,504),(212,21,28),5,1)
    p.box(leather,(0,-20,343),(213,938,107),12,1)
    p.box(black,(0,-28,393),(166,578,17),18,2)
    for s in (-1,1):
        p.loft(vinyl,[[(x*s,y,z) for x,z in [(90,352),(104,349),(104,h),(90,h)]] for y,h in [(-479,517),(-436,479),(-379,445),(-301,421),(-199,418),(216,399)]])
    p.box(black,(-19,148,438),(34,246,39),7,1,tilt(-12))
    p.mesh()
    p=Part('GearLever',(0,-204,506))
    p.turn(leather,(0,-204,399),Z,[(0,72),(13,72),(20,47),(26,54),(32,34),(46,36),(60,20)],10)
    p.pin(black,(0,-204,451),(0,-204,538),12,8)
    p.turn(leather,(0,-204,527),Z,[(-23,12),(-6,26),(21,30),(33,23)],10)
    p.label((0,-204,561),(-31,0,0),(0,-31,0),(1543,515,2044,1021))
    p.mesh()
    p=Part('Pedals',(355,-563,355))
    for x,w in [(211,42),(333,65),(462,65)]:
        p.pin(iron,(x,-650,623),(x,-566,354),9,6)
        p.box(black,(x,-554,356),(w,18,108 if x==211 else 64),6,1,tilt(26))
    p.mesh()
def save():
    stats={o.name:len(o.data.loop_triangles) for o in sc.objects}
    print(stats,sum(stats.values()))
    (out/'cabin.json').write_text(json.dumps(stats,indent=2))
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'cabin.blend'))
seats()
doorcards()
lining()
controls()
save()
