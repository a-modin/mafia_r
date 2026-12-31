"""Luxury 16-inch wheels, front brush guard and rear hardware. Local wheel axis +X."""
import sys,bpy,bmesh,math
from pathlib import Path
from mathutils import Vector
from math import cos,sin,pi
sys.path.insert(0,str(Path(__file__).parent))
from layout import out,hubs
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
def mat(name,c,m=.0,r=.43):
    a=bpy.data.materials.new(name);a.diffuse_color=(*c,1);a.metallic=m;a.roughness=r;return a
rubber=mat('TireRubber',(.022,.024,.027),0,.74)
silver=mat('Diamond cut',(.633,.655,.661),.69,.23)
gold=mat('Champagne alloy',(.61,.364,.13),.56,.33)
dark=mat('Black powder coat',(.018,.021,.024),.34,.265)
black=mat('Guard pads',(.008,.009,.011),.0,.62)
iron=mat('Hub steel',(.089,.078,.067),.55)
red=mat('RedLens',(.52,.009,.005))
V=Vector
def start():
    global bm,slots
    bm=bmesh.new();slots=[]
def face(vs,m,smooth=False):
    if m not in slots:slots.append(m)
    f=bm.faces.new(vs);f.material_index=slots.index(m);f.smooth=smooth
def ring(points):return [bm.verts.new(p) for p in points]
def bridge(a,b,m,smooth=True):
    for i in range(len(a)):face([a[i-1],a[i],b[i],b[i-1]],m,smooth)
def finish(name,center):
    for v in bm.verts:v.co-=V(center)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    mesh=bpy.data.meshes.new(name)
    for m in slots:mesh.materials.append(m)
    bm.to_mesh(mesh);bm.free();mesh.update()
    obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj);obj.location=center
    print(name,sum(len(p.vertices)-2 for p in mesh.polygons))
def tube(path,r,m,n=10,smooth=True):
    pts=list(map(V,path))
    for j,p in enumerate(pts):
        d=(pts[min(j+1,len(pts)-1)]-pts[max(0,j-1)]).normalized()
        if not j: u=d.orthogonal().normalized()
        else:u=(d0.rotation_difference(d)@u).normalized()
        d0=d;v=d.cross(u)
        a=ring(p+r*(u*cos(i*2*pi/n)+v*sin(i*2*pi/n)) for i in range(n))
        if j:bridge(prev,a,m,smooth)
        else:face(a,m)
        prev=a
    face(a,m)
def box(c,size,m):
    a,b=[ring(V(c)+V((x*size[0],y*size[1],z*size[2]))*.5 for x,y in [(-1,-1),(-1,1),(1,1),(1,-1)]) for z in (-1,1)]
    face(a,m);face(b,m);bridge(a,b,m,False)
for key,hub in hubs.items():
    s=1 if key[-1]=='L' else -1
    def point(x,r,t):return V(hub)+V((x*s,r*sin(t),r*cos(t)))
    def turn(profile,m,n=40):
        rings=[ring(point(x,r,i*2*pi/n) for i in range(n)) for x,r in profile]
        for j,a in enumerate(rings):bridge(rings[j-1],a,m)
    start()
    turn([(.093,.205),(.109,.246),(.1125,.296),(.107,.329),(.097,.35),(.078,.359),(0,.3607),(-.078,.359),(-.097,.35),(-.1125,.296),(-.109,.246),(-.093,.205)],rubber,40)
    turn([(.112,.301),(.113,.303),(.112,.305)],rubber)
    finish('Tire_'+key[5]+key[-1],hub)
    start()
    turn([(-.099,.19),(-.098,.213),(.097,.213),(.101,.21),(.098,.198),(.084,.19)],silver)
    turn([(.088,.201),(.086,.184),(.039,.178),(.039,.189)],gold)
    tube([point(-.027,0,0),point(.002,0,0)],.151,iron,24)
    tube([point(-.014,0,0),point(.085,0,0)],.089,silver,30)
    tube([point(.085,0,0),point(.089,0,0)],.027,silver,16)
    for j in range(5):
        t=j*2*pi/5
        for sign in (-1,1):
            # Paired spokes, machined face and recessed gold returns.
            profile=[(.079,.023),(.10,.203),(.157,.244),(.196,.206),(.197,.325),(.159,.345),(.125,.413),(.093,.545),(.077,.605)]
            a,b=[ring(point(x,r,t+sign*q) for r,q in profile) for x in (.041,.088)]
            bridge(a,b,gold,False);face(a,gold);face(b,silver)
            tube([point(.049,.103,t),point(.059,.182,t+.19*sign)],.006,gold,6)
        for x,y,r,m in [(.084,.09,.019,iron),(.09,.099,.011,silver)]:
            tube([point(x,.056,t),point(y,.056,t)],r,m,6,False)
    finish(key,hub)
start()
# Bolt-on black tubular brush bar. Uprights flank the registration.
for s in (-1,1):
    def curve(*points):return [(x*s,y,z) for x,y,z in points]
    tube(curve((.368,-2.044,.443),(.368,-2.222,.443),(.368,-2.266,.456),(.368,-2.285,.483),(.368,-2.285,.655),(.368,-2.213,.995),(.368,-2.196,1.023),(.346,-2.186,1.042),(.304,-2.186,1.046),(0,-2.186,1.046)),.028,dark,12)
    tube(curve((.368,-2.285,.482),(.368,-2.285,.649)),.035,black)
    box((s*.368,-2.18,.474),(.073,.122,.098),dark)
    tube(curve((.37,-2.22,.966),(.694,-2.198,.966),(.815,-2.148,.965),(.879,-2.088,.96),(.897,-2.058,.936),(.9,-2.053,.894),(.9,-2.053,.792),(.886,-2.074,.744),(.835,-2.134,.721),(.682,-2.223,.713),(.38,-2.272,.713)),.018,dark)
    tube(curve((.366,-2.252,.81),(.672,-2.217,.81),(.832,-2.143,.81),(.899,-2.052,.81)),.008,dark,8)
    for h in (.475,.621):tube(curve((.368,-2.315,h),(.368,-2.323,h)),.009,iron,6,False)
for h,y in [(.453,-2.263),(.686,-2.275)]:tube([(-.367,y,h),(.367,y,h)],.022,dark)
finish('BrushGuard',(0,-2.18,.493))
for tag,y,h,width,height in [('Front',-2.188,.54,.544,.132),('Rear',2.202,.91,.263,.159)]:
    start();box((0,y,h),(width,.016,height),black)
    for s in (-1,1):
        box((s*(width/2-.003),y,h),(.006,.021,height),dark)
        box((0,y,h+s*(height/2-.003)),(width-.012,.021,.006),dark)
    finish('Plate_Frame_'+tag,(0,y,h))
start()
box((0,2.23,.777),(.172,.027,.039),black)
box((0,2.245,.782),(.136,.008,.016),silver)
box((0,2.221,1.058),(.141,.058,.035),dark)
tube([(0,2.253,1.06),(-.15,2.244,1.113),(-.35,2.227,1.13)],.012,dark,8)
tube([(-.125,2.22,1.122),(-.35,2.219,1.124),(-.566,2.215,1.115)],.009,black,8)
for s in (-1,1):box((s*.397,2.073,1.536),(.056,.05,.07),dark)
box((0,2.054,1.572),(.336,.052,.04),dark)
finish('Trunk_Fittings',(0,2.21,1.05))
start();box((0,2.082,1.572),(.312,.011,.027),red);finish('StopStrip',(0,2.082,1.572))
# Raised gold lettering, single outward face on each stroke. Wrap around liftgate.
def badge(name,text,center,width,height,axis,vertical,wrap=False):
    c=bpy.data.curves.new(name,'FONT')
    c.body=text;c.resolution_u=2;c.align_x='CENTER';c.align_y='CENTER'
    obj=bpy.data.objects.new(name,c);bpy.context.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT");obj.select_set(True)
    bpy.context.view_layer.objects.active=obj
    bpy.ops.object.convert(target='MESH')
    mesh=obj.data;mesh.materials.append(gold)
    xs=[v.co.x for v in mesh.vertices];ys=[v.co.y for v in mesh.vertices]
    obj.location=center
    for v in mesh.vertices:
        x=width*((v.co.x-min(xs))/(max(xs)-min(xs))-.5)
        y=height*((v.co.y-min(ys))/(max(ys)-min(ys))-.5)
        v.co=V(axis)*x+V(vertical)*y
        if wrap:v.co.y-=.015*((v.co.x+center[0])/.653)**2
    bm=bmesh.new();bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.00002)
    bmesh.ops.dissolve_degenerate(bm,edges=bm.edges[:],dist=.00001)
    bm.to_mesh(mesh);bm.free();mesh.update()
    return obj
for s,k in [(1,'L'),(-1,'R')]:
    badge('Trim_F'+k,'GRAND CHEROKEE',(.8568*s,-.409,.746),.452,.025,(0,s,0),(0,0,1))
rear=badge('RearBadge','Jeep',(.482,2.230,.832),.151,.048,(-1,0,0),(0,0,1),True)
bpy.ops.object.select_all(action='DESELECT')
parent=bpy.data.objects['Trunk_Fittings']
bpy.context.view_layer.objects.active=parent
parent.select_set(True);rear.select_set(True);bpy.ops.object.join()
badge('Hood_Fittings','Jeep',(0,-2.059,1.004),.139,.043,(1,0,0),(0,1,.222))
from sections import fit
fit(bpy.context.scene.objects)
bpy.ops.wm.save_as_mainfile(filepath=str(out/'gear.blend'))
