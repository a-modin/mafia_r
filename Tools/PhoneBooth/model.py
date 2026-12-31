"""Generate the telephone cabin in metres. Blender front is -Y, up Z."""
import bpy, bmesh, sys, math, random
from mathutils import Matrix, Vector
from pathlib import Path
from math import pi

bpy.ops.wm.read_factory_settings(use_empty=True)
dest = Path("Assets/Driving/Models/PhoneBooth").resolve()
rng = random.Random(1996)
groups = {}
open_version = "--open" in sys.argv
alloy, seal, steel = "Aluminium", "Rubber", "Stainless"
identity = Matrix.Identity(4)
frame = identity
section = "Cabin"

def batch(mat):
    return groups.setdefault((section+str(level),mat),None) or create_batch(mat)

def create_batch(mat):
    mesh = bmesh.new()
    groups[(section+str(level),mat)] = mesh
    return mesh

def part(x,y,z,material,bevel,rotation,build):
    bm = bmesh.new()
    build(bm)
    if level == 0 and bevel:
        bmesh.ops.bevel(bm,geom=list(bm.edges),offset=bevel,segments=2 if bevel>=.004 else 1,affect='EDGES')
    bm.transform(frame @ Matrix.Translation((x,y,z)) @ rotation)
    bm.normal_update()
    target = batch(material)
    verts = {v: target.verts.new(v.co) for v in bm.verts}
    for face in bm.faces:
        f=target.faces.new([verts[v] for v in face.verts])
        f.smooth=level==0 and len(face.verts)!=4
    bm.free()

def box(x,y,z,w,d,h,material=alloy,b=.002,angle=0):
    def make(bm):
        bmesh.ops.create_cube(bm,size=1,matrix=Matrix.Diagonal(Vector((w,d,h,1))))
    part(x,y,z,material,min(b,.36*min(w,d,h)),Matrix.Rotation(angle,4,'Y'),make)

def roundpart(x,y,z,r,length,mat=steel,axis='Z',n=16,b=.0007):
    def make(bm):
        bmesh.ops.create_cone(bm,cap_ends=True,segments=n,radius1=r,radius2=r,depth=length)
    rotate = identity if axis=='Z' else Matrix.Rotation(pi/2,4,'X' if axis=='Y' else 'Y')
    part(x,y,z,mat,b,rotate,make)

def screw(x,y,z):
    roundpart(x,y,z,.0046,.0028,steel,'Y',8,0)
    box(x,y-.00155,z,.006,.00045,.001,seal,0,rng.uniform(0,pi))

def profile(door):
    y=-.455
    if level==2:
        for z,h in ((.274,.322),(1.091,.15),(2.113,.081)):
            box(0,y,z,.726,.042,h)
        for s in (-1,1): box(s*.376,y,1.133,.070,.045,2.035)
        return
    # kick plate, lower transom, waist rail and lintel
    for z,h in ((.266,.300),(1.091,.108),(2.122,.058)):
        box(0,y,z,.740,.042,h)
    for s in (-1,1):
        box(s*.384,y,1.133,.048,.045,2.035)
    if level==1:
        for sign in (-1,1):
            box(sign*.354,y,1.25,.022,.03,1.69)
        for z in (.424,1.029,1.153,2.085):
            box(0,y,z,.696,.03,.019)
    if level>0: return
    box(0,y,.265,.697,.045,.243,b=.003)
    for lo,hi in ((.416,1.037),(1.145,2.093)):
        mid=(lo+hi)*.5
        for sign in (-1,1):
            box(sign*.354,y,mid,.012,.030,hi-lo)
            box(sign*.346,y,mid,.006,.016,hi-lo,seal,.001)
        for z,s in ((lo,1),(hi,-1)):
            box(0,y,z+s*.006,.696,.03,.012)
            box(0,y,z+s*.015,.69,.016,.006,seal,.001)
    for s in (-1,1):
        for z in (.14,.39,1.061,1.121,2.123):
            screw(.383*s,-.478,z)
        box(s*.400,-.478,1.133,.004,.002,2.016,steel,0)
        if not door:
            box(s*.410,y,1.133,.006,.035,2.032,seal,0)

def half_cabin():
    # Stand and service cover, concealed conduits through the base.
    box(0,.302,.546,.218,.173,1.092,b=.005)
    box(0,.302,.022,.346,.305,.044,steel,.004)
    box(0,.30,1.033,.344,.215,.062,steel)
    box(0,.382,1.616,.902,.045,1.178)
    box(0,.365,1.064,.934,.085,.077)
    box(0,-.015,2.265,.954,.878,.194,b=.004)
    box(0,-.015,2.369,.984,.914,.023,b=.004)
    box(0,-.457,2.277,.792,.010,.109,"BlueSign",.001)
    for s in (-1,1):
        # Solid wind cheeks end where the two independent panes start.
        box(.451*s,-.350,1.601,.051,.209,1.158)
        box(.451*s,.369,1.604,.057,.092,1.156)
        box(.451*s,-.016,1.063,.055,.871,.078)
        box(.451*s,.036,2.152,.058,.620,.044)
    if level==2: return
    box(0,.354,1.571,.222,.008,.38,steel)
    box(0,-.456,2.277,.817,.009,.127,seal)
    box(0,-.018,2.157,.405,.194,.024,seal)
    box(0,-.018,2.143,.38,.17,.009,"Lamp")
    # Notebook shelf with folded retaining edge.
    box(.238,.266,1.108,.332,.213,.019,steel)
    box(.238,.164,1.126,.332,.01,.024)
    box(.28,.350,1.922,.159,.009,.159,"Instructions",.001)
    for s in (-1,1):
        box(.449*s,-.445,1.61,.064,.043,1.184)
        box(.448*s,-.242,1.617,.056,.031,1.036)
        box(.451*s,.32,1.617,.04,.019,1.036)
        box(.448*s,-.453,2.269,.067,.028,.195)
        box(.095*s,.212,.56,.012,.014,.99,steel)
        box(.36*s,.347,1.622,.032,.016,1.06,steel)
        box(0,-.462,2.277+.068*s,.827,.014,.012,steel)
    if level: return
    box(0,.212,.557,.173,.012,.831)
    box(0,.203,.558,.148,.008,.799,steel)
    roundpart(0,.196,.884,.014,.007,seal,'Y',12)
    roundpart(0,.191,.884,.01,.007,steel,'Y',12)
    box(0,.186,.884,.012,.003,.003,seal,0)
    # Ribbed folded aluminium sheet. Raised ribs on both faces.
    for i in range(-23,24):
        box(i*.0175,.357,1.619,.006,.007,1.033,alloy,.0015)
        box(i*.0175,.406,1.615,.006,.006,1.081,alloy,0)
    for i in range(12):
        box(0,-.09+.013*i,2.136,.376,.002,.005,alloy,0)
    for s in (-1,1):
        for t in (-1,1):
            roundpart(.141*s,.302+.118*t,.05,.014,.014,steel,'Z',6)
            screw(.28+.07*s,.343,1.922+.068*t)
            screw(.445*s,-.469,2.275+.059*t)
        for z in (1.048,1.23,2.085):
            screw(.447*s,-.468,z)
        box(.449*s,-.35,1.023,.059,.239,.018,steel)
        box(.451*s,-.35,2.141,.061,.215,.021,steel)
        for i in range(8):
            box(.479*s,-.416+.020*i,1.581,.007,.008,1.10,alloy,.0014)
            box(.423*s,-.416+.020*i,1.581,.007,.008,1.10,alloy,0)
        for z in (1.105,2.128):
            box(.451*s,.038,z,.025,.558,.011,seal,.001)
        for y in (-.224,.308):
            box(.451*s,y,1.615,.019,.009,1.028,seal,.001)
        box(.41*s,-.463,2.277,.012,.013,.126,steel)
        box(.238+.126*s,.303,1.083,.026,.148,.034,steel)
        box(.238+.161*s,.269,1.123,.01,.206,.03,alloy)
        for i in range(8):
            box(s*(.19+i*.019),.351,2.063,.009,.006,.05,seal,.001)
    box(0,.006,2.386,.903,.773,.013,b=.004)
    box(0,-.451,2.167,.948,.029,.022,steel)
    box(0,-.437,2.147,.867,.008,.012,seal)

for level in range(3):
    if open_version:
        half_cabin()
        continue
    section="Cabin"
    frame=identity
    # Plinth, folded roof, structural posts. Camera-height LOD retains a real doorway.
    box(0,0,.053,.916,.916,.106,seal,.005)
    box(0,0,2.278,.925,.925,.234,b=.005)
    for s in (-1,1):
        for t in (-1,1):
            box(.439*s,.439*t,1.134,.061,.061,2.06)
    if level==2:
        box(0,-.469,2.277,.782,.006,.103,"Opal",0)
    if level<2:
        box(0,0,.109,.938,.938,.012,steel)
        box(0,0,2.396,.953,.953,.022,b=.005)
        box(0,0,2.162,.944,.944,.016)
        box(0,-.469,2.277,.816,.023,.130,seal)
        box(0,-.482,2.277,.782,.006,.103,"Opal",.001)
        box(0,.395,1.615,.18,.035,.94)
        box(.23,.306,1.176,.286,.20,.021,steel)
        box(0,0,2.146,.422,.198,.018,"Lamp")
    if level==0:
        box(0,0,2.412,.89,.89,.018,b=.006)
        box(0,0,.118,.818,.818,.008,seal)
        for i in range(-19,20):
            box(i*.02,0,.122,.009,.803,.003,seal,0)
        for s in (-1,1):
            box(0,-.474,2.277+s*.067,.824,.026,.014,steel)
            box(.411*s,-.474,2.277,.012,.026,.126,steel)
            box(.411*s,-.445,1.132,.005,.046,2.036,seal,0)
            for z in (2.189,2.363):
                screw(.437*s,-.465,z)
            box(.438*s,-.470,1.134,.018,.004,2.04)
            box(.438*s,.470,1.134,.018,.004,2.04)
            box(.23+s*.14,.307,1.198,.009,.201,.035,steel)
            box(.23+s*.106,.396,1.13,.023,.048,.086,steel)
            for i in range(8):
                box(s*(.087+.016*i),.367,2.104,.009,.004,.061,seal,.001)
        box(0,.387,2.103,.53,.035,.096)
        box(0,.366,1.575,.236,.026,.414,alloy)
        for s in (-1,1):
            for t in (-1,1): screw(.101*s,.352,1.575+.192*t)
        box(0,0,2.154,.46,.244,.012,seal)
        for i in range(-6,7):
            box(0,i*.014,2.135,.418,.003,.004,alloy,0)
        for z in (.29,1.996):
            # Fixed leaf and upper/lower knuckles.
            box(.431,-.486,z,.052,.022,.104,steel,.003)
            for dz in (-.042,.042):
                roundpart(.408,-.496,z+dz,.015,.04)
                screw(.44,-.499,z+dz*.74)
                roundpart(.408,-.496,z+dz*1.55,.012,.006)
    for side in range(1,4):
        frame=Matrix.Rotation(side*pi/2,4,'Z')
        if level<2: profile(False)
        else:
            box(0,-.455,.274,.822,.04,.322)
            box(0,-.455,1.091,.822,.04,.15)
            box(0,-.455,2.113,.822,.04,.081)
            for s in (-1,1): box(s*.376,-.455,1.133,.07,.045,2.035)
    frame=identity
    section="Leaf"
    profile(True)
    if level<2:
        # Red enamel escutcheon and matching push/pull knobs on both sides.
        box(-.318,-.455,1.09,.106,.064,.094,steel,.008)
        for s in (-1,1):
            roundpart(-.318,-.455+s*.034,1.09,.039,.006,"Red",'Y',20)
            roundpart(-.318,-.455+s*.045,1.09,.015,.026,steel,'Y')
            roundpart(-.318,-.455+s*.061,1.09,.026,.017,seal,'Y',20,.003)
            if level==0: roundpart(-.318,-.455+s*.071,1.09,.011,.004,steel,'Y')
        for z in (.29,1.996):
            roundpart(.408,-.496,z,.015,.043)
            box(.374,-.487,z,.069,.021,.081,steel,.003)
            if level==0:
                for dz in (-.023,.023): screw(.362,-.499,z+dz)

# Raised dial annulus and replaceable label. Keep these out of the distant proxy.
section="Cabin"
level=0
frame=identity
box(-.0183,.232,1.506,.114,.005,.058,alloy,.002)
for s in (-1,1):
    for t in (-1,1):
        roundpart(-.0183+s*.050,.2288,1.506+t*.022,.0026,.0018,steel,'Y',10,.0004)
roundpart(-.0183,.230,1.6404,.046,.006,seal,'Y',48,.0007)
roundpart(-.0183,.227,1.6404,.023,.003,seal,'Y',36,.0006)
box(.018,.2239,1.622,.018,.005,.005,steel,.001,pi/6)
# Printed face of the insert. Raised lip around each opening catches highlights.
art = batch("Markings")
def face(points):
    art.faces.new([art.verts.new(p) for p in points])
face([(x,.22925,z) for x,z in [(-.074,1.478),(.0374,1.478),(.0374,1.534),(-.074,1.534)]])
def rim(a,r,y=.2268):
    return (-.0183+r*math.cos(a),y,1.6404+r*math.sin(a))
for i in range(60):
    a=2*pi*i/60
    b=2*pi*(i+1)/60
    face([rim(a,.023),rim(a,.0453),rim(b,.0453),rim(b,.023)])
for i in range(10):
    x,y,z=rim(math.radians(30*(i+1)),.03355)
    for k in range(12):
        def lip(angle,r,d):
            return (x+r*math.cos(angle),y-d,z+r*math.sin(angle))
        a=k*pi/6
        b=a+pi/6
        face([lip(a,.0066,.00058),lip(a,.0075,0),lip(b,.0075,0),lip(b,.0066,.00058)])

# Bake planar UVs in metres before combining parts. One renderer per moving group per LOD.
mats={}
for (name,mat),bm in groups.items():
    bm.normal_update()
    uv=bm.loops.layers.uv.new()
    for f in bm.faces:
        axis=max(range(3),key=lambda a:abs(f.normal[a]))
        for loop in f.loops:
            x,y,z=loop.vert.co
            st=(y,z) if axis==0 else (x,z) if axis==1 else (x,y)
            if mat=="Opal": st=(x/.782+.5,(z-2.277)/.103+.5)
            if mat=="BlueSign": st=(x/.792+.5,(z-2.277)/.109+.5)
            if mat=="Instructions": st=((x-.28)/.159+.5,(z-1.922)/.159+.5)
            if mat=="Markings":
                if z<1.56: st=((x+.074)/.1114,.5+(z-1.478)/.112)
                else: st=(.25+(x+.0183)/.1812,.25+(z-1.6404)/.1812)
            loop[uv].uv=st
    mesh=bpy.data.meshes.new(name+mat)
    bm.to_mesh(mesh)
    bm.free()
    obj=bpy.data.objects.new(name+mat,mesh)
    bpy.context.collection.objects.link(obj)
    if mat not in mats: mats[mat]=bpy.data.materials.new(mat)
    mesh.materials.append(mats[mat])
    if name.endswith('0'):
        mod=obj.modifiers.new("Face weights",'WEIGHTED_NORMAL')
        mod.weight=65
        bpy.context.view_layer.objects.active=obj
        bpy.ops.object.modifier_apply(modifier=mod.name)
for base in (('Cabin',) if open_version else ('Cabin','Leaf')):
    for i in range(3):
        name=base+str(i)
        bpy.ops.object.select_all(action='DESELECT')
        for obj in list(bpy.context.scene.objects):
            if obj.name.startswith(name):
                obj.select_set(True)
                bpy.context.view_layer.objects.active=obj
        if len(bpy.context.selected_objects)>1: bpy.ops.object.join()
        bpy.context.object.name=name

# The open prefab references the closed model’s original Phone0/1 meshes.
if not open_version:
    bpy.ops.import_scene.gltf(filepath=sys.argv[-1])
    phone=next(o for o in bpy.context.selected_objects if o.type=='MESH')
    phone.name='Phone0'
    phone.parent=None
    phone.data.materials.clear()
    phone.data.materials.append(bpy.data.materials.new('Telephone'))
    phone.data.transform(Matrix.Translation((-.048,.289,1.393)) @ Matrix.Scale(.355,4))
    mid=phone.copy()
    mid.data=phone.data.copy()
    mid.name='Phone1'
    bpy.context.collection.objects.link(mid)
    mod=mid.modifiers.new("Distance",'DECIMATE')
    mod.ratio=.052
bpy.ops.object.select_all(action='DESELECT')
for o in bpy.context.scene.objects:
    if o.type=='MESH':
        o.select_set(True)
        print(o.name,o.dimensions[:],len(o.data.polygons))
bpy.ops.export_scene.fbx(filepath=str(dest/("OpenBooth.fbx" if open_version else "Booth.fbx")),use_selection=True,object_types={'MESH'},
    bake_space_transform=True,add_leaf_bones=False,bake_anim=False,axis_forward='-Z',axis_up='Y',
    use_mesh_modifiers=True,use_triangles=True,path_mode='STRIP')
