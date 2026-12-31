"""UAZ-31512-UM / fixed outer skin. Run in Blender 4.4, factory background.
Stations are mm. +X driver's side, -Y front, axle centres Y +/-1190.
The editable half shell has common vertices at every patch interface.
"""
import bpy, bmesh, sys, json, statistics, math
from pathlib import Path
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
from math import sin, cos, pi, radians, degrees
from collections import Counter

OUT=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Body_v2'
OUT.mkdir(exist_ok=True,parents=True)
FILE=OUT/'UAZ-31512-UM_Body_v2.blend'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
sc.name='УАЗ-31512-УМ  •  Кузов v2'
sc.unit_settings.system='METRIC'
sc.unit_settings.length_unit='METERS'
verts=[]; faces=[]; indices={}

def point(p):
    xyz=tuple(round(k,3) for k in p)
    if xyz not in indices:
        indices[xyz]=len(verts)
        verts.append(V(xyz))
    return indices[xyz]

def quad(*pts):
    f=[point(p) for p in pts]
    assert len(set(f))==4,(pts,f)
    faces.append(f)

def strip(a,b):
    assert len(a)==len(b),(len(a),len(b))
    for j in range(len(a)-1):
        quad(a[j],a[j+1],b[j+1],b[j])

def grid(lines):
    for a,b in zip(lines,lines[1:]): strip(a,b)

def fold(line,d):
    strip(line,[V(p)+V(d) for p in line])

def mix(a,b,t):return a+(b-a)*t

def ease(a,b,t):
    t=min(1,max(0,(t-a)/(b-a)))
    return t*t*(3-2*t)

# Each pair of control lines gives the rolled lip and the outer side patch.
# The opening is intentionally flatter than a circular wheel cutout.
def arch(front):
    if front:
        lip=[(-1622,625),(-1570,720),(-1520,797),(-1489,834),(-1453,851),
             (-1280,857),(-1106,857),(-957,853),(-923,843),(-897,822),
             (-858,764),(-783,642),(-708,522),(-681,475)]
        outer=[(-1675,625),(-1675,771),(-1675,927),(-1542,927),(-1453,927),
               (-1280,927),(-1106,927),(-932,927),(-860,927),(-782,927),
               (-675,927),(-675,708),(-646,548),(-619,475)]
        first,last=2,10
    else:
        lip=[(687,475),(715,522),(795,655),(875,785),(901,824),(928,845),(985,854),
             (1189,857),(1391,856),(1478,837),(1512,798),(1572,680),(1594,633),(1616,585)]
        outer=[(596,475),(623,522),(701,655),(780,785),(822,861),(865,927),(1005,927),
               (1189,927),(1391,927),(1540,927),(1660,927),(1660,758),(1660,638),(1660,585)]
        first,last=5,10
    rings=[[] for _ in range(4)]
    for (y,z),(Y,Z) in zip(lip,outer):
        span=math.hypot(Y-y,Z-z)
        dy,dz=(Y-y)/span,(Z-z)/span
        roll=min(1,(z-470)/105)
        x=875-6*(1-roll)
        for row,(w,d) in zip(rings,[(x-24,0),(x+14,0),(x+17.5,min(28,span*(.34+.055*ease(675,825,z)))),(x,span)]):
            row.append(V((w,y+dy*d,z+dz*d)))
    grid(rings)
    edge=rings[-1]
    return edge[:first+1],edge[first:last+1],edge[last:][::-1]

nose,front_top,front_edge=arch(True)
rear_edge,rear_top,tail=arch(False)

# Front shut face and corner. Three regular patches meet at the rounded turn.
def wing(y):
    return [V((x,y,z)) for x,z in [(875,927),(868,965),(850,991),(818,1009),(777,1018),(702,1021)]]

front_corner=[(875,-1675),(866,-1713),(839,-1742),(800,-1754),(755,-1758),(702,-1760)]
apron=[[V((x,y,z)) for x,y in front_corner] for z in [p.z for p in nose]]
grid(apron)
assert apron[-1][0]==nose[-1]
frows=[wing(p.y) for p in front_top]
grid(frows)
f=frows[0]; n=apron[-1]
corner=[[f[0],f[1],f[2]],
        [n[1],V((860.1,-1707.6,959.4)),V((841,-1705.6,982.7))],
        [n[2],V((832.2,-1736.6,955)),V((825.7,-1726.1,975.9))]]
grid(corner)
bridge=[corner[-1]+[corner[1][-1],corner[0][-1]]]
bridge.append([n[3],V((800,-1747.7,965.5)),V((802.3,-1734.4,987.7)),V((812.5,-1706.7,1002.2)),f[3]])
for i,y,x in [(4,-1758,755),(5,-1760,702)]:
    dx=f[i].x-x
    bridge.append([n[i],V((x,y+5,966)),V((x+.16*dx,y+19,f[i].z-21)),
                   V((x+.72*dx,-1707,f[i].z-6)),f[i]])
grid(bridge)
# From the inner fender edge to the front shut face, a bent return into the bay.
rim=[row[-1] for row in apron]+bridge[-1][1:]+[row[-1] for row in frows[1:]]
offsets=[(0,23,0)]*len(apron)+[(0,21,-4),(0,15,-14),(0,6,-21),(0,0,-25)]+[(0,0,-25)]*(len(frows)-1)
strip(rim,[p+V(d) for p,d in zip(rim,offsets)])

# Door hinge land. The rear edge of the fender finishes at the cowl.
front_post=[V((x,-563,z)) for x,z in [(869,475),(872,522),(875,708),(875,927)]]
strip(front_edge,front_post)
last=wing(-563)
last[4].y=-606
last[5].y=-642
strip(frows[-1],last)
strip([frows[-1][-1],last[-1]],[frows[-1][-1]+V((0,0,-25)),last[-1]+V((0,22,-25))])

# Lower flanks fold into the pressed rocker panel. Keep its three tracks continuous.
sill=[front_post[:2]]
fit=globals().get('PANEL_FIT',False)
stations=[-428,-287,-150,22,237,366,495] if fit else [-428,-287,-150,-68,110,282,455]
for y in stations:
    sill.append([V((869,y,475)),V((872,y,522))])
sill.append(rear_edge[:2])
grid(sill)
fold([r[0] for r in sill],(-49,0,0))
mid=[ [sill[3][1],sill[4][1]] ]
for x,y,z,w in [(865,-57,673,82),(853,35,819,83),(842,104,942,85),(825,151,1040,86),
                (824,154,1242,86),(802,154,1428,86),(780,154,1612,86),(758,154,1802,86)]:
    mid.append([V((x,y,z)),V((x,y+w,z))])
if fit:
    # The triangular land between the diagonal front cut and rear hinges
    # belongs to the stationary pillar. Terminate one lower loop here.
    mid[1][0].x=874
    mid[2][0].x=875
    mid[3]=[V((875,96,927)),V((875,237,927))]
    mid[4]=[V((831,139,1011)),V((831,237,1011))]
    a,d,f=[r[0] for r in mid[1:4]]
    b,c,p,e=V((874,85,673)),V((874,237,673)),V((875,101,799)),mid[3][1]
    strip([sill[i][1] for i in (3,4,5)],[a,b,c])
    quad(a,b,p,d)
    quad(b,c,e,p)
    quad(p,e,f,d)
    mid.insert(4,[V((865,120,973)),V((865,237,973))])
    grid(mid[3:])
    hinge_line=[sill[5][1],c,e]+[r[1] for r in mid[4:]]
else:
    grid(mid)
    hinge_line=[r[1] for r in mid]

# Windscreen surround and scuttle, with a folded header facing the empty engine bay.
a_post=[last[3:][::-1]]
for z,inner,between,outer in [
    (1090,(706,-645),(778,-606),(825,-563)),
    (1185,(711,-646),(782,-608),(826,-562)),
    (1253,(717,-639),(784,-609),(825,-556)),
    (1301,(721,-624),(785,-600),(819,-540)),
    (1451,(707,-560),(770,-535),(801,-477)),
    (1602,(689,-497),(752,-472),(783,-413)),
    (1752,(672,-432),(735,-407),(765,-348)),
    (1802,(666,-410),(730,-385),(758,-325))]:
    a_post.append([V((x,y,z)) for x,y in (inner,between,outer)])
if fit:
    # Roll the lower scuttle around the radius of the bonnet shoulder.
    a_post[1][0]=V((700,-645,1097))
    a_post[2][0]=V((680,-641,1174))
    a_post[2][1].y=-613
    a_post[3][0]=V((645,-645,1219))
grid(a_post)
cowl=[]
for i in [3,4]:
    p=a_post[i][0]
    cowl.append([V((p.x*j/5,p.y-12*(1-(j/5)**2),p.z+6*(1-(j/5)**2))) for j in range(6)])
if fit:
    cowl[0][:5]=[V((x,-651+8*(x/626)**2,z)) for x,z in [(0,1259),(154,1258),(308,1254),(455,1248),(555,1239)]]
strip(*cowl)
bay=cowl[0]+[r[0] for r in a_post[2::-1]]
rim_offsets=[(0,25,-20)]*5+[(5,25,-17),(3,25,-6),(1,25,0),(0,22,-25)]
if fit:rim_offsets[5:7]=[(5,25,-12),(4,25,-9)]
strip(bay,[p+V(d) for p,d in zip(bay,rim_offsets)])
header=[]
for i in [-2,-1]:
    p=a_post[i][0]
    header.append([V((p.x*j/5,p.y-12*(1-(j/5)**2),p.z+6*(1-(j/5)**2))) for j in range(6)])
strip(*header)
wind=cowl[1]+[r[0] for r in a_post[5:-1]]+header[0][-2::-1]
strip(wind,[p+V((-9*p.x/720,26,-9)) for p in wind])

# Rear quarter and folded rear wall. The two sides share a continuous opening
# for a narrow side-hinged rear door. There is no tailgate or glazing here.
quarter=[]
def rear_section(w,y0,end,z):
    row=[V((w,mix(y0,1660,t),z)) for t in rear_steps]
    for deg in (30,60,90):
        t=radians(deg)
        row.append(V((660+(w-660)*cos(t),1660+(end-1660)*sin(t),z)))
    for x in [540,420]:
        row.append(V((x,end,z)))
    return row

rear_steps=[(p.y-865)/(1660-865) for p in rear_top]
for p in tail:
    row=rear_section(p.x,865,1826,p.z)[len(rear_top)-1:]
    quarter.append(row)
grid(quarter)
base=[]
for row in quarter[:2]:
    p=row[-1]
    base.append([V((x,p.y,p.z)) for x in [0,140,280,420]])
grid(base)
rear=[rear_top+quarter[-1][1:]]
for w,y,end,z in [(865,886,1826,973),(830,911,1826,1011),
                  (825,956,1826,1110),(824,965,1826,1242),
                  (811,926,1822,1342),(794,863,1816,1487),
                  (777,803,1809,1625),(763,747,1803,1756),(758,727,1801,1802)]:
    rear.append(rear_section(w,y,end,z))
grid(rear)
# Tie the quarter-panel side into the roof perimeter and close the header above the door.
p=rear[-1][-1]
tail_top=[V((x,p.y,p.z)) for x in [0,140,280,420]]
top_ledge=[V((q.x,1803,1756)) for q in tail_top]
strip(top_ledge,tail_top)
back_open=base[1]+[row[-1] for row in quarter[2:]]+[row[-1] for row in rear[1:-1]]+top_ledge[-2::-1]
fold(back_open,(0,-43,0))

# Perimeter to crown. The rectangular centre patch is bounded by the two
# rounded corners. All roof rows meet the A/B posts and rear shell exactly.
doorrail=[V((758,y,1802)) for y in [-325,-165,0,154,240,406,566,727]]
perimeter=header[1]+[a_post[-1][1]]+doorrail+rear[-1][1:]+tail_top[-2::-1]
xs=[0,124,248,372,486,564,620]
ys=[-239,-162,-24,112,239,319,451,589,723,868,1062,1260,1420,1530,1588,1626]
def dome(x,y):
    # At the two 3-valence points distribute the turn between the three
    # incident quads, keeping intermediate stations tangent to the crown.
    u=max(0,(x-520)/100)
    front=max(0,(-103-y)/136)
    back=max(0,(y-1515)/111)
    x-=u*u*(front*12+back*10)
    y+=u*u*(front*17-back*13)
    return V((x,y,2000-31*(x/620)**2-78*max(0,(298-y)/537)**2-26*max(0,(y-1200)/426)**2))
crown=[[dome(x,y) for x in xs] for y in ys]
grid(crown)
upper=crown[0]+[r[-1] for r in crown[1:]]+crown[-1][-2::-1]
assert len(perimeter)==len(upper),(len(perimeter),len(upper))
rails=[perimeter]
for t,h in [(.025,.33),(.225,.685),(.55,.925)]:
    rails.append([V((mix(a.x,b.x,t),mix(a.y,b.y,t),mix(a.z,b.z,h))) for a,b in zip(perimeter,upper)])
grid(rails+[upper])

# Continuous pressed returns around the four side openings.
left_outline=front_post[1:]+last[1:4]+[r[-1] for r in a_post[1:]]
right_outline=rear_edge[1:]+[r[0] for r in rear[1:]]
front_door=[r[-1] for r in sill[:4]]+[r[0] for r in mid[1:]]+doorrail[2::-1]+left_outline[-2:0:-1]
back_door=[r[-1] for r in sill[5 if fit else 4:]]+right_outline[1:]+doorrail[-2:3:-1]+hinge_line[-2:0:-1]
for loop in (front_door,back_door):
    loop=loop+[loop[0]]
    flange=[]
    for p in loop:
        h=ease(510,930,p.z)*ease(1490,1050,p.z)
        k=-1 if p.y<-490 else (1 if p.y>570 else 0)
        flange.append(p+V((-43+8*abs(k)*h,10*k*h,-10*ease(1500,1802,p.z)+7*ease(742,522,p.z)-19*abs(k)*h)))
    strip(loop,flange)

mesh=bpy.data.meshes.new('УАЗ-31512-УМ • непрерывная оболочка')
mesh.from_pydata([v*.001 for v in verts],[],faces)
mesh.update()
bm=bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
bm.normal_update()
if max(bm.faces,key=lambda f:f.calc_center_median().z).normal.z<0:
    bmesh.ops.reverse_faces(bm,faces=list(bm.faces))
    bm.normal_update()
for e in bm.edges:
    e.smooth=e.is_manifold and e.calc_face_angle()<radians(41)
for f in bm.faces:
    f.smooth=True
bm.to_mesh(mesh)
bm.free()
obj=bpy.data.objects.new('УАЗ-31512-УМ • Кузов',mesh)
sc.collection.objects.link(obj)
bpy.context.view_layer.objects.active=obj
mod=obj.modifiers.new('Симметрия X','MIRROR')
mod.use_clip=True
mod.merge_threshold=.0001
bpy.context.view_layer.update()

def xyz(v):return tuple(round(x*1000,2) for x in v.co)
def coords(f):return [xyz(v) for v in f.verts]

def audit(m):
    b=bmesh.new();b.from_mesh(m);b.normal_update()
    b.faces.ensure_lookup_table()
    b.verts.ensure_lookup_table()
    tree=BVHTree.FromBMesh(b)
    hits=[(i,j) for i,j in tree.overlap(tree) if i<j and not set(b.faces[i].verts).intersection(b.faces[j].verts)]
    bad=[v for v in b.verts if not v.is_manifold]
    concave=[f for f in b.faces if not all(l.is_convex for l in f.loops)]
    def twist(f):
        ns=[l.calc_normal() for l in f.loops]
        return max(degrees(a.angle(c,pi)) for a in ns for c in ns)
    def ratio(f):return max(e.calc_length() for e in f.edges)/min(e.calc_length() for e in f.edges)
    angles=[(degrees(l.calc_angle()),f.index) for f in b.faces for l in f.loops]
    loops=[]
    pending=set(e for e in b.edges if e.is_boundary)
    while pending:
        e=pending.pop()
        seen=set(e.verts); todo=list(e.verts)
        while todo:
            v=todo.pop()
            for e in v.link_edges:
                if e in pending:
                    pending.remove(e)
                    w=e.other_vert(v)
                    if w not in seen:seen.add(w);todo.append(w)
        loops.append((len(seen),[(round(min(xyz(v)[i] for v in seen)),round(max(xyz(v)[i] for v in seen))) for i in range(3)]))
    components=0
    pending=set(b.verts)
    while pending:
        components+=1
        stack=[pending.pop()]
        while stack:
            v=stack.pop()
            for e in v.link_edges:
                w=e.other_vert(v)
                if w in pending:
                    pending.remove(w);stack.append(w)
    data=dict(vertices=len(b.verts),edges=len(b.edges),quads=len(b.faces),triangles=sum(len(f.verts)-2 for f in b.faces),
        non_quads=sum(len(f.verts)!=4 for f in b.faces),components=components,loose=sum(not v.link_faces for v in b.verts),
        bad_vertices=len(bad),bad_edges=sum(not(e.is_boundary or (e.is_manifold and e.is_contiguous)) for e in b.edges),
        duplicates=len(bmesh.ops.find_doubles(b,verts=list(b.verts),dist=.0001)['targetmap']),
        intersections=len(hits),concave=len(concave),zero_area=sum(f.calc_area()<1.e-9 for f in b.faces),
        angle_range=[round(min(angles)[0],2),round(max(angles)[0],2)],edge_median_mm=round(1000*statistics.median(e.calc_length() for e in b.edges),2),
        max_twist=round(max(map(twist,b.faces)),2),max_aspect=round(max(map(ratio,b.faces)),2),
        boundary_loops=sorted(loops),extent_mm=[round((max(v.co[i] for v in b.verts)-min(v.co[i] for v in b.verts))*1000,1) for i in range(3)])
    print('AUDIT',data)
    for v in bad[:16]:print('vertex',xyz(v))
    for i,j in hits[:6]:print('hit',coords(b.faces[i]),coords(b.faces[j]))
    for f in concave[:6]:print('concave',coords(f))
    for f in sorted((f for f in b.faces if f.calc_center_median().x>0),key=twist,reverse=True)[:10]:
        print('twist',round(twist(f),1),coords(f))
    for f in sorted((f for f in b.faces if f.calc_center_median().x>0),key=ratio,reverse=True)[:3]:print('aspect',round(ratio(f),1),coords(f))
    for a,i in sorted(angles)[:4]+sorted(angles)[-4:]:print('angle',round(a,1),coords(b.faces[i]))
    b.free()
    return data

evaluated=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
stats=audit(evaluated.data)

def orientation(d):return V(d).to_track_quat('Z','Y')
obj.color=(.43,.56,.63,1)
obj.show_wire=True
obj.show_all_edges=True
obj['Base (mm)']=2380
obj['Axles Y (mm)']=[-1190,1190]
obj['Stage']='Кузов • только наружная панель с отбортовками'
mat=bpy.data.materials.new('Грунт')
mat.diffuse_color=obj.color
mat.roughness=.29
mat.metallic=.26
mesh.materials.append(mat)
def setup(sh):
    sh.light='STUDIO'
    sh.studio_light='paint.sl'
    sh.color_type='OBJECT'
    sh.show_cavity=True
    sh.cavity_type='BOTH'
    sh.show_object_outline=True
    sh.show_specular_highlight=True
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        v=area.spaces.active
        v.region_3d.view_distance=5.8
        v.region_3d.view_rotation=orientation((7,-5,3.8))
        v.region_3d.view_location=(0,0,1.235)
        v.region_3d.view_perspective='ORTHO'
        v.overlay.show_floor=False
        v.overlay.show_axis_x=False
        v.overlay.show_axis_y=False
        v.overlay.show_cursor=False
        v.clip_start=.01
        setup(v.shading)
if not fit and '--save' in sys.argv:
    assert stats['components']==1
    assert len(stats['boundary_loops'])==7
    assert all(stats[k]==0 for k in ('duplicates','bad_edges','bad_vertices','zero_area','non_quads','intersections','loose','concave'))
    assert stats['angle_range'][0]>30 and stats['angle_range'][1]<150
    assert stats['max_aspect']<8 and stats['max_twist']<20
    assert not mesh.validate()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(FILE),compress=True)
    (OUT/'audit.json').write_text(json.dumps(stats,indent=2))

if not fit and '--render' in sys.argv:
    sc.render.engine='BLENDER_WORKBENCH'
    sc.world=bpy.data.worlds.new('Review')
    sc.world.color=(.064,.082,.108)
    sc.view_settings.view_transform='Standard'
    setup(sc.display.shading)
    sc.display.shading.background_type='WORLD'
    sc.render.resolution_percentage=100
    cam=bpy.data.cameras.new('Review')
    cam.type='ORTHO'
    camera=bpy.data.objects.new('Review',cam)
    sc.collection.objects.link(camera)
    sc.camera=camera
    def render(name,d,scale,focus=(0,.03,1.25),size=(1600,1000)):
        sc.render.resolution_x,sc.render.resolution_y=size
        cam.ortho_scale=scale
        camera.location=V(focus)+V(d).normalized()*10
        camera.rotation_euler=orientation(d).to_euler()
        sc.render.filepath=str(OUT/(name+'.png'))
        bpy.ops.render.render(write_still=True)
    render('Solid',(7,-5,3.65),4.82)
    render('Rear',(-6,5,3.25),4.96)
    render('Side',(1,0,0),4.14,(0,.03,1.235),(1664,850))
    cu=bpy.data.curves.new('Edges','CURVE')
    cu.dimensions='3D'
    cu.bevel_depth=.00185
    cu.bevel_resolution=0
    computed=obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    for edge in computed.edges:
        line=cu.splines.new('POLY')
        line.points.add(1)
        for pt,idx in zip(line.points,edge.vertices):pt.co=(*computed.vertices[idx].co,1)
    wire=bpy.data.objects.new('Edges',cu)
    sc.collection.objects.link(wire)
    wire.color=(.003,.009,.013,1)
    render('Wire',(7,-5,3.65),4.82)
    render('RearWire',(-6,5,3.25),4.96)
    render('Profile',(1,-.002,.143),4.09,(0,.03,1.235),(1664,900))
    render('SideWire',(1,0,0),4.14,(0,.03,1.235),(1664,850))
    render('Roof',(.0001,0,1),4.12,(0,.03,1.235),(1040,1580))
    render('Arch',(6,-2,2),1.69,(.675,-1.03,.895),(1300,875))
    render('Pillar',(8,3,2),1.96,(.65,.892,1.255),(1220,1120))
    wire.hide_render=True
    sh=sc.display.shading
    sh.light='MATCAP'
    sh.studio_light='metal_carpaint.exr'
    sh.show_cavity=False
    sh.color_type='SINGLE'
    sh.single_color=(.42,.51,.58)
    render('Paint',(7,-5,3.65),4.82)
    render('PaintRear',(-6,5,3.25),4.96)
    sh.studio_light='reflection_check_horizontal.exr'
    render('Reflection',(8,-3,2),4.58)
    render('ReflectionRear',(-8,4,2.4),4.65)
