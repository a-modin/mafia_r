"""Interior and compartments. Dimensions here are mm, X left and Y aft.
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
    m = bpy.data.materials.new(name if name=='Paint' else 'ZC_'+name)
    m.diffuse_color = (*rgb,1)
    m.roughness,m.metallic = rough,metal
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Roughness'].default_value=rough
    p.inputs['Metallic'].default_value=metal
    return m

paint=mat('Paint',(.68,.32,.052),.28,.25)
tan=mat('Fawn',(.446,.231,.103),.49)
welt=mat('Piping',(.60,.358,.173),.43)
stitch=mat('Seams',(.266,.121,.046))
vinyl=mat('Graphite',(.052,.058,.067))
black=mat('Bakelite',(.012,.014,.019),.27)
iron=mat('Stamped',(.091,.103,.123),.41,.4)
silver=mat('Satin',(.49,.53,.56),.26,.69)
cream=mat('Ivory',(.805,.717,.53),.45)
red=mat('Scarlet',(.55,.008,.003),.31)
carpet=mat('Matting',(.019,.023,.032),.79)

class Part:
    def __init__(self,name,center=(0,0,0)):
        self.name,self.center=name,V(center)
        self.v=[];self.f=[];self.materials=[];self.mi=[]

    def loft(self, mat, rings, wrap=False):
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
                if n==4:
                    self.f.append(tuple(range(a,a+4)))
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

    def mesh(self,angle=46):
        d=bpy.data.meshes.new(self.name)
        d.from_pydata(self.v,[],self.f)
        for m in self.materials:d.materials.append(m)
        for f,idx in zip(d.polygons,self.mi):f.material_index=idx
        assert not d.validate(),self.name
        b=bmesh.new();b.from_mesh(d)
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
        o=bpy.data.objects.new(self.name,d)
        o.location=self.center*.001
        sc.collection.objects.link(o)
        return o

X=(1,0,0);Y=(0,1,0);Z=(0,0,1)
def tilt(a):return Matrix.Rotation(radians(a),3,'X')

def furniture():
    # The low folding front chairs have a rolled welt and heat-pressed flutes.
    for s,side in [(1,'L'),(-1,'R'),(0,'Bench')]:
        x=s*315
        p=Part('Seat_'+side,(x,210 if s else 785,422))
        if s:
            for i in (-1,1):
                p.box(iron,(x+i*177,15,308),(43,423,91),16,0)
                p.pin(silver,(x+i*201,203,366),(x+i*226,203,366),28,10)
        else:
            p.box(paint,(0,637,316),(948,376,121),24)
        for back in (False,True):
            # Stations (distance, half width, depth, half thickness)
            if back:
                h=[(0,186,7,31),(10,218,3,44),(40,231,1,49),(177,224,5,49),(293,211,4,50),(348,193,2,47),(378,160,-1,36),(393,126,-2,19)] if s else [(0,460,0,39),(19,479,0,53),(193,506,0,62),(267,556,0,53),(409,583,0,56),(442,554,0,28)]
                origin=V((x,240 if s else 810,399 if s else 445))
                def xyz(i,j,k):return origin+V((i,.29*k-j,k+.29*j))
            else:
                h=[(-221,155,-1,35),(-204,204,1,51),(-164,231,1,61),(-72,239,-1,59),(63,239,-7,54),(178,230,-9,48),(215,209,-10,36)] if s else [(-182,438,0,31),(-155,470,0,54),(-116,482,1,62),(7,474,-6,57),(114,454,-6,48),(180,434,-7,43)]
                origin=V((x,-3 if s else 605,397 if s else 405))
                def xyz(i,j,k):return origin+V((i,k,j))
            def outline(k,w,j,r):
                return [xyz(u*w,j+v*r,k) for u,v in [(1,0),(.96,.62),(.81,.928),(.52,1),(0,1.025),(-.52,1),(-.81,.928),(-.96,.62),(-1,0),(-.96,-.65),(-.75,-1),(.75,-1),(.96,-.65),(.99,-.42)]]
            p.loft(tan,[outline(*row) for row in h])
            for i in [-1,1]:
                path=[xyz(i*w*.972,j+r*.53,k) for k,w,j,r in h]
                p.pipe(welt,path,2.4,4)
            for cx in ([0] if s else [-236,236]):
                for i in range(-4,5):
                    ab=cx+i*31
                    def stripe(row):
                        k,w,j,r=row
                        t=abs(ab/w)
                        return xyz(ab,j+r*(1.025-.025*min(1,t/.52)-.072*max(0,t-.52)/.29)+.42,k)
                    # tiny embossed grooves cut into the vinyl
                    path=[stripe(row) for row in h[(2 if s else 1):(-2 if s and back else -1)]]
                    p.pipe(stitch,path,1.22,4)
        p.mesh(59)
    for s,side in [(1,'L'),(-1,'R')]:
        p=Part('DoorCard_'+side)
        p.box(tan,(661*s,-180,616),(26,798,535),47,0)
        for z in [410,494,519,544,569,594,771,792,850]:
            p.box(welt,(647*s,-181,z),(3,743,4))
        p.box(stitch,(647*s,-181,767),(3,744,3))
        p.pipe(black,[(650*s,-238,623),(611*s,-216,617),(605*s,-164,617),(604*s,2,619),(617*s,37,628),(650*s,49,641)],17,8)
        p.pin(silver,(651*s,-371,781),(624*s,-371,781),20,10)
        p.box(black,(623*s,-340,781),(11,82,13),4,0)
        p.pin(black,(653*s,-432,588),(624*s,-432,588),24,10)
        p.pin(black,(623*s,-432,588),(620*s,-385,522),11)
        p.pin(black,(626*s,-385,522),(592*s,-385,522),19)
        p.mesh()

def lining():
    p=Part('Cabin')
    p.box(carpet,(0,0,255),(1342,1444,20))
    p.box(carpet,(0,913,255),(1028,431,20))
    p.box(carpet,(0,79,273),(137,1240,87),33,1)
    p.box(paint,(0,-724,580),(1310,26,661))
    p.box(carpet,(0,-686,464),(1286,60,424),20,0)
    p.box(carpet,(0,1055,561),(1012,157,622),25,0)
    p.box(carpet,(0,1079,890),(1230,177,43))
    p.box(cream,(0,266,1342),(1078,1012,17),37)
    # Continuous inboard arch panels stay with the chassis at all LODs.
    for side in (-1,1):
        for y,r,x in [(-1080,363,348),(1080,377,513)]:
            p.box(carpet,(side*x,y,460),(18,2*r,424),67,0)
        p.box(carpet,(side*616,304,516),(108,59,524),12,2)
        p.box(black,(side*657,317,876),(12,127,81))
    for s in (-1,1):
        p.box(carpet,(613*s,-667,536),(98,87,530))
        p.box(black,(624*s,-612,320),(19,116,115),9,0)
        p.box(carpet,(618*s,-165,279),(31,949,46),5,0)
        p.box(carpet,(630*s,509,441),(58,430,396))
        # Upholstered quarters taper over the rear arches into the backrest.
        profiles=[]
        for y,w in [(302,578),(405,579),(544,560),(634,513),(706,479),(827,468),(926,474),(1074,472)]:
            profiles.append([(s*x,y,z) for x,z in [(w,321),(w,600),(w+10,648),((w+590)*.5,683),(590,710),(608,759),(610,864),(619,884),(652,884),(651,731),(504 if y>=706 else 602,659),(504 if y>=706 else 602,321)]])
        # End return above the wheel arch follows the pressed metal crown.
        end=profiles[-1]
        profiles[-1]=[(x,y,z) if i not in (0,1,2,3,11) else (x,y,{0:669,1:672,2:677,3:685,11:669}[i]) for i,(x,y,z) in enumerate(end)]
        p.loft(tan,profiles)
        for z in [775,795,850]:
            p.box(welt,(608*s,601,z),(4,572,4))
        p.box(black,(607*s,336,802),(12,53,162))
        p.pin(iron,(611*s,334,889),(585*s,334,889),17,8)
        p.box(black,(561*s,335,572),(6,47,619))
        p.pin(black,(561*s,336,877),(588*s,335,886),10,6)
        p.box(black,(330*s,-432,269),(419,382,10),20)
        p.box(cream,(257*s,-239,1310),(372,144,36),18)
    p.box(black,(0,1023,921),(177,65,24),12)
    p.pin(black,(0,-241,1345),(0,-307,1247),9)
    p.box(black,(0,-305,1247),(216,19,66),13,1)
    p.box(silver,(0,-294,1247),(203,6,56),11,1)
    p.mesh()

def controls():
    p=Part('Steering_Wheel',(315,-250,875))
    center=p.center
    wheel=tilt(26)
    axis=wheel@V(Y)
    def local(x,y,z):return center+wheel@V((x,y,z))
    p.turn(black,center,axis,[(-73,30),(-47,39),(-11,39),(-5,37)],20)
    p.turn(iron,center,axis,[(-5,37),(0,34)],18)
    p.turn(cream,center,axis,[(0,28),(4,24)],16)
    p.turn(silver,center,axis,[(3,18),(6,16)],14)
    for s in (-1,1):
        p.pin(black,local(35*s,-34,-6),local(180*s,0,-59),15,8,10)
    p.loft(black,[[local((190+11*cos(pi*j/4))*cos(i*pi/24),11*sin(pi*j/4),(190+11*cos(pi*j/4))*sin(i*pi/24)) for j in range(8)] for i in range(48)],True)
    p.mesh(53)
    p=Part('Dashboard')
    p.box(vinyl,(0,-578,824),(1240,264,172),33,0)
    p.box(black,(0,-444,809),(1192,21,121),13,1)
    p.box(vinyl,(-349,-432,811),(418,11,101),7,1)
    p.box(silver,(-348,-422,824),(117,13,22))
    p.box(black,(-348,-413,825),(72,9,13))
    p.box(silver,(-30,-429,819),(148,11,65))
    p.box(vinyl,(-30,-422,819),(137,5,54))
    p.box(vinyl,(0,-505,699),(245,144,101),14,1)
    p.box(black,(0,-429,699),(209,16,85),7,1)
    for i,c in enumerate([714,707,699,691]):
        p.box(cream,(0,-420,c),(126,2,2))
    for j in range(-2,3):p.box(iron,(j*24,-414,673),(20,13,12))
    for i in [-1,1]:
        p.pin(silver,(i*84,-429,703),(i*84,-417,703),15,10)
        p.pin(black,(i*84,-417,703),(i*84,-397,703),12,10)
    p.turn(black,center,axis,[(-285,34),(-165,35),(-107,33),(-100,31),(-68,30)],12)
    for s in [-1,1]:
        p.pin(black,local(s*34,-131,-9),local(s*140,-69,7),6,6)
        p.pin(black,local(s*131,-74,6),local(s*162,-62,9),8,8,10)
    p.pin(red,(542,-436,811),(542,-423,811),12)
    p.mesh()
    p=Part('Instruments')
    p.box(vinyl,(315,-437,839),(389,80,169),25,1)
    p.box(black,(315,-392,837),(344,13,124),20,1)
    p.box(vinyl,(315,-399,914),(351,68,21),9,0)
    p.box(iron,(315,-383,837),(133,10,89),8,1)
    p.box(black,(315,-377,837),(127,4,84),7,1)
    for x,z,r in [(428,837,40),(202,837,40),(94,820,38)]:
        y=-375 if x>100 else -420
        p.pin(silver,(x,y-26,z),(x,y-5,z),r,16)
        p.pin(black,(x,y-6,z),(x,y,z),r-3,16)
    dials=mat('Dials',(1,1,1),.31)
    tex=dials.node_tree.nodes.new('ShaderNodeTexImage')
    atlas=out/'Dials.png'
    if not atlas.is_file():atlas=out.parents[1]/'Assets/Driving/Models/ZAZ968M/Dials.png'
    tex.image=bpy.data.images.load(str(atlas))
    tex.image.pack()
    dials.node_tree.links.new(tex.outputs['Color'],dials.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
    o=p.mesh()
    d=o.data; d.materials.append(dials)
    for face in d.polygons:
        if face.normal.y<.995:continue
        pos=face.center*1000
        if abs(pos.y-(-375 if pos.x>150 else -420))>.1:continue
        cx,u,sz,cz=min([(428,488,2.77,837),(315,192,2.96,837),(202,696,2.77,837),(94,912,3.01,820)],key=lambda row:abs(pos.x-row[0]))
        if abs(pos.x-315)<64:cx,u,sz,cz=315,192,2.96,837
        face.material_index=len(d.materials)-1
        for i in face.loop_indices:
            v=d.vertices[d.loops[i].vertex_index].co*1000
            d.uv_layers.active.data[i].uv=((u-(v.x-cx)*sz)/1024,.5+(v.z-cz)*sz/256)
    o.location.z+=.029
    p=Part('Gearshift')
    p.turn(black,(0,-128,308),Z,[(0,43),(16,40),(26,25),(35,15)],10)
    p.pin(silver,(0,-128,338),(0,-99,574),6)
    p.turn(black,(0,-99,574),Z,[(0,11),(39,18),(49,13)],10)
    p.mesh()
    p=Part('Handbrake')
    p.pin(iron,(-31,177,305),(-31,24,455),10)
    p.pin(black,(-31,25,451),(-31,-41,519),14)
    p.mesh()
    p=Part('Pedals')
    for i in [-1,0,1]:
        x=315+98*i
        p.pin(iron,(x,-654,606),(x,-554,388),8,6)
        p.box(black,(x,-550,386),(44 if i==-1 else 68,19,112 if i==-1 else 80),8,1,tilt(24))
    p.mesh()

def compartments():
    # Rectangular tubs mate with the curved front and rear deck flanges.
    # Slot 4 is the front luggage compartment. Slot 5 houses the V4.
    for front in (True,False):
        p=Part('Luggage' if front else 'EngineBay')
        a,b=(-1568,-733) if front else (1118,1867)
        w=560 if front else 570
        y=(a+b)/2
        floor=326 if front else 294
        def deck(t):return 826+.059*(t-a) if front else 887-.078*(t-a)
        p.box(carpet,(0,y if front else 1394,floor),(714 if front else 858,b-a if front else 552,24))
        if not front:
            # Upswept bottom behind the engine, above the rounded rear valance.
            p.loft(carpet,[[(x,y,z) for x,z in [(-540,h-18),(540,h-18),(540,h),(-540,h)]]
                           for y,h in [(1665,305),(1765,357),(1867,417)]])
        for end in (a,b):
            z=deck(end)
            if not front and end==a:
                p.box(paint,(0,end,(z+floor)/2),(930,18,z-floor))
                p.box(paint,(0,end,(z+676)/2),(1148,18,z-676))
            else:
                h=floor if front else 413
                p.box(paint,(0,end,(z+h)/2),(w*2+8,18,z-h))
        for s in (-1,1):
            # Inner wing apron. The raised pockets clear the outside arch pans.
            p.loft(paint,[[(s*(w+d),t,z) for d,z in ((-6,668),(12,668),(12,deck(t)),(-6,deck(t)))] for t in (a,b)])
            if front:
                p.box(paint,(464*s,y,687),(214,b-a,27),10,1)
                p.box(paint,(356*s,y,499),(24,b-a,362))
                p.box(paint,(383*s,-1153,658),(108,535,100),40,0)
                p.turn(paint,(458*s,-989,670),Z,[(0,75),(32,64),(69,47),(79,37)],12)
                p.turn(black,(458*s,-989,747),Z,[(0,25),(11,24),(12,13),(37,10)],10)
                p.pin(silver,(458*s,-989,778),(458*s,-989,790),9,6)
            else:
                p.loft(carpet,[[(s*x,t,z) for x,z in [(535,h),(563,h),(563,692),(535,692)]]
                               for t,h in [(1408,310),(1665,313),(1765,350),(1867,398)]])
                p.box(paint,(523*s,1266,681),(110,295,27))
                p.box(paint,(478*s,1269,479),(63,301,399))
                p.box(paint,(524*s,1410,490),(73,19,356))
                p.box(carpet,(490*s,1537,308),(128,268,22))
                p.box(paint,(447*s,1266,303),(44,304,23))
        if front:
            # Removable mats, stiffened bulkhead, small heater and battery.
            p.box(carpet,(0,-1185,355),(690,754,32),12,0)
            for i in range(-10,11):
                p.box(vinyl,(i*24,-1177,371),(3,615,2))
            p.box(black,(0,-808,738),(1062,70,240),29,1)
            for z in [628,695,828]:
                p.box(vinyl,(-97,-844,z),(784,12,11))
            for x in [-315,-72,177]:
                p.box(vinyl,(x,-844,734),(9,14,219))
            p.box(cream,(361,-845,783),(124,15,67),11,1)
            p.box(black,(277,-1077,465),(147,463,198),42,0)
            p.box(vinyl,(276,-1213,529),(146,125,94),21)
            p.pin(black,(274,-1217,565),(274,-1217,613),34,10)
            p.box(black,(194,-1439,425),(247,183,195),20)
            p.box(stitch,(194,-1439,519),(250,189,42),13)
            p.box(iron,(194,-1439,548),(265,14,15))
            for x in [63,325]:
                p.pin(silver,(x,-1439,372),(x,-1439,563),5,6)
            p.pipe(black,[(293,-1474,515),(373,-1449,539),(529,-1344,761),(539,-1151,803),(497,-854,816)],7)
            p.pipe(red,[(119,-1479,526),(299,-1515,586),(510,-1477,711),(541,-1290,835),(518,-837,852)],4)
            p.mesh()
            continue
        # The spare is stored upright and canted across the right rear wing.
        axle=V((.842,-.505,-.15)).normalized()
        c=V((-324,1553,567))
        p.turn(carpet,c,axle,[(-68,171),(-78,203),(-78,253),(-64,284),(-45,296),(43,296),(65,282),(76,248),(76,199),(67,171)],30,True)
        for side in [-1,1]:
            p.turn(black,c,axle,[(side*13,293),(side*13,299),(side*21,299),(side*21,293)],30,True)
        p.turn(cream,c,axle,[(-69,175),(-56,169),(-31,148),(-29,121),(23,106),(26,88),(32,85),(39,146),(68,177),(60,186),(-63,185)],24,True)
        p.turn(iron,c,axle,[(-69,135),(-65,125),(-42,123),(-43,129)],20,True)
        # Rear-mounted air-cooled V4, alloy fan shroud and heads.
        p.box(iron,(0,1490,452),(434,473,295),46,1)
        p.turn(iron,(0,1397,568),Y,[(0,118),(41,147),(223,142),(276,130)],18)
        p.turn(silver,(0,1576,568),Y,[(0,148),(38,148),(49,140),(59,140)],16)
        p.turn(black,(0,1657,568),Y,[(0,120),(42,122),(60,90)],12)
        for s in [-1,1]:
            for y in (1394,1535):
                d=V((.74*s,0,.671))
                p.turn(iron,(0,y,423),d,[(132,65),(233,65),(245,74),(282,67)],10)
                for k in (168,190,212):
                    p.pin(silver,V((0,y,423))+k*d,V((0,y,423))+(k+5)*d,71,8)
            p.box(black,(203*s,1476,565),(84,298,66),23,1)
        # Left fuel filler with cup and cap.
        p.turn(paint,(461,1250,678),Z,[(0,62),(50,59),(86,77),(91,76),(92,67),(51,53),(10,46)],12,True)
        p.turn(silver,(458,1244,704),(0,.48,.88),[(0,34),(30,28),(39,41),(55,40)],12)
        # Carburettor, inlet elbow and oil-bath filter.
        p.turn(stitch,(18,1366,665),Z,[(0,56),(27,54),(35,46),(69,46),(79,37)],10)
        p.turn(black,(-235,1277,609),Z,[(0,85),(78,92),(96,106),(136,104),(169,90),(187,58),(196,27)],16)
        p.pin(silver,(-235,1277,704),(-235,1277,717),106,16)
        p.pipe(silver,[(18,1366,733),(18,1366,771),(9,1364,787),(-10,1361,795),(-79,1346,795)],27,10)
        p.pipe(black,[(-65,1350,795),(-138,1336,793),(-165,1322,777),(-201,1289,761)],31,10)
        p.pin(silver,(-144,1331,790),(-152,1329,786),35,10)
        p.pin(silver,(-60,1351,795),(-69,1349,795),34,10)
        p.pin(black,(-144,1487,595),(-144,1487,687),34,12)
        p.turn(red,(-144,1487,684),Z,[(0,35),(16,37),(37,31),(49,16)],10)
        # Ignition leads follow the fan housing to the two banks.
        for s in [-1,1]:
            for i in range(2):
                y=1405+i*130
                p.pipe(black,[(-141+s*14,1487+12*i,724),(-135,1449+i*68,741),(80*s,1400+i*94,729),(189*s,y,686),(218*s,y,620)],6)
        p.pin(black,(159,1142,719),(159,1241,719),32,10)
        p.pipe(red,[(159,1243,719),(156,1292,778),(69,1256,792),(-95,1241,757),(-149,1363,747),(-144,1484,731)],6)
        p.pipe(black,[(91,1328,748),(161,1336,725),(249,1356,697),(313,1313,671),(333,1171,705)],10)
        # Boxed air intake, open at the left bank of vents, with fan duct.
        p.box(black,(298,1664,583),(401,346,45),12)
        for x in (102,499):
            p.box(vinyl,(x,1664,687),(13,340,217),5,0)
        for y in (1501,1827):
            p.box(vinyl,(303,y,679),(402,18,202),8,1)
        p.pipe(black,[(499,1819,788),(499,1537,798),(467,1500,798),(135,1500,798),(101,1537,798),(101,1819,790)],13,8)
        p.box(vinyl,(102,1691,705),(33,232,146),14,0)
        p.loft(vinyl,[[(x,1693+y*.88,z+h*r) for y,h in ((-145,-.6),(-145,.63),(-123,.91),(-88,1),(82,1),(126,.92),(145,.68),(145,-.57),(102,-1),(-98,-1))]
                      for x,z,r in [(102,691,84),(66,687,89),(0,678,91),(-54,650,102),(-89,598,104),(-107,489,116)]])
        p.mesh()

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
    sc.objects['DoorCard_R'].hide_render=True
    photo('Dashboard',(-.837,.19,1.129),(.135,-.291,.765),31)
    photo('Controls',(.315,.134,1.201),(.268,-.435,.812),25)
    photo('Chairs',(-1.535,-.46,1.18),(0,.22,.624),38)
    if 'EngineBay' in sc.objects:
        photo('Engine',(0,2.61,1.68),(0,1.511,.665),38)
        photo('LuggageDetail',(-.344,-2.047,1.681),(0,-1.184,.602),35)

furniture()
lining()
controls()
compartments()
save()
if '--review' in sys.argv:review()
