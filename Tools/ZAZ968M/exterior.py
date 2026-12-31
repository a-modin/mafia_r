"""Brightwork, vents and fittings. Profile coordinates from the 968M body stations."""
import bpy, bmesh, sys, math
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).parent))
from layout import out, stations
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
def material(name,rgb,m,r):
    a=bpy.data.materials.new(name); a.diffuse_color=(*rgb,1);a.metallic=m;a.roughness=r
    return a
chrome=material('Bright trim',(.55,.565,.57),.88,.235)
rubber=material('End caps',(.015,.017,.021),.1,.46)
steel=material('Exhaust steel',(.154,.143,.124),.62,.49)
black=material('Vent shadow',(.006,.005,.004),0,.57)
paint=material('Paint',(.68,.32,.052),.1,.27)
mirror=material('Silvered mirror',(.38,.47,.54),.86,.09)
groups={}
def register(g,m,b=0):
    ob=bpy.context.object
    ob.data.materials.append(m)
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    if b:
        mod=ob.modifiers.new('Radius','BEVEL');mod.width=b;mod.segments=1
        bpy.ops.object.modifier_apply(modifier=mod.name)
    groups.setdefault(g,[]).append(ob)
    return ob
def box(g,m,p,d,b=0,r=(0,0,0)):
    bpy.ops.mesh.primitive_cube_add(size=1,location=p,rotation=r);bpy.context.object.dimensions=d
    return register(g,m,b)
def pipe(g,m,p,q,w,n=10):
    t=Vector(q)-Vector(p)
    bpy.ops.mesh.primitive_cylinder_add(vertices=n,radius=w,depth=t.length,location=Vector(p)+t*.5,rotation=t.to_track_quat('Z','Y').to_euler())
    return register(g,m)
def skin(g,m,rings):
    v=[p for ring in rings for p in ring];n=len(rings[0])
    f=[tuple(range(n)),tuple(range(len(v)-n,len(v)))]
    for k in range(0,len(v)-n,n):
        for i in range(n):
            a=k+i;b=k+(i+1)%n;f.append((a,b,b+n,a+n))
    mesh=bpy.data.meshes.new(g);mesh.from_pydata(v,[],f)
    o=bpy.data.objects.new(g,mesh);bpy.context.collection.objects.link(o)
    mesh.materials.append(m);groups.setdefault(g,[]).append(o);return o
def lerp(y,rows,i=1):
    for a,b in zip(rows,rows[1:]):
        if y<=b[0]:return a[i]+(b[i]-a[i])*(y-a[0])/(b[0]-a[0])
    return rows[-1][i]
def side(y):return lerp(y,stations)
for d,y,h,name in [(-1,-1.80,.494,'Front'),(1,1.965,.511,'Rear')]:
    g='Bumper_'+name
    # Folded steel with an inset impact strip, quarter-turn rubber ends and two brackets.
    for m,profile in [(chrome,[(.06,-.041),(.019,-.041),(.006,-.032),(.006,.032),(.019,.041),(.06,.041)]),
                      (rubber,[(.008,-.023),(.002,-.021),(0,.018),(.006,.023),(.011,.022),(.011,-.023)])]:
        skin(g,m,[[(x,y-d*(u+.018*(x/.68)**2),h+z) for u,z in profile] for x in [(.65*i/12) for i in range(-12,13)]])
    for s in [-1,1]:
        path=[(.625,.016,0),(.665,.018,0),(.71,.024,.18),(.74,.044,.78),(.751,.075,1.46),(.751,.112,1.57),(.751,.212,1.57),(.751,.305,1.57)]
        for m,profile in [(rubber,[(.052,-.042),(.019,-.047),(.005,-.037),(.005,.033),(.017,.046),(.052,.042),(.058,.031),(.058,-.031)]),
                          (rubber,[(.008,-.021),(0,-.017),(0,.017),(.008,.021)])]:
            skin(g,m,[[(s*(x-u*math.sin(a)),y-d*(v+u*math.cos(a)),h+z) for u,z in profile] for x,v,a in path])
        box(g,steel,(s*.444,y-d*(.112 if d<0 else .055),h),(.061,.16 if d<0 else .058,.042),.005)
        pipe(g,steel,(s*.748,y-d*.268,h),(s*.754,y-d*.268,h),.006,8)
    plate='Plate_Frame_'+name
    yy,hh=(-1.758,.407) if d<0 else (1.916,.688)
    box(plate,rubber,(0,yy,hh),(.537,.019,.127),.005)
    if d<0:
        for x in [-.193,.193]: box(plate,steel,(x,yy+.022,hh+.032),(.028,.044,.065))
    else:
        for i in range(-4,5):box(plate,black,(i*.028,1.905,hh),(.012,.004,.175))
fixed='Trim_Fixed'
for s,suffix in [(1,'L'),(-1,'R')]:
    g='Handle_'+suffix
    for u,v,part in [(-1.627,-.663,fixed),(-.651,.27,g),(.281,1.918,fixed)]:
        ys=[u]+[r[0] for r in stations if u<r[0]<v]+[v]
        skin(part,chrome,[[(s*(side(y)+x),y,lerp(y,stations,2)+z) for x,z in [(-.004,-.007),(.006,-.007),(.009,.001),(.006,.006),(-.004,.006)]] for y in ys])
    for y in [.066,.209]:
        box(g,chrome,(s*.739,y,.874),(.044,.018,.02),.004)
    box(g,chrome,(s*.755,.1375,.877),(.018,.155,.018),.005)
    pipe(g,chrome,(s*.73,.209,.853),(s*.75,.209,.853),.013)
    pipe(g,black,(s*.75,.209,.853),(s*.751,.209,.853),.008)
    # Opposite intake and outlet louvres.
    for z in [.613,.733]:
        skin(fixed,paint,[[(s*(side(y)+x),y,z+dz) for x,dz in [(-.018,-.005),(.005,-.005),(.005,.005),(-.018,.005)]] for y in (1.182,1.70)])
    for i in range(15):
        y=1.182+i*.0345
        a=side(y)
        skin(fixed,paint,[[(s*(a+x),y+dy,z) for x,dy in [(-.01,-.015),(.002,-.015*s),(.009,.015*s),(-.01,.016)]] for z in (.613,.733)]) if s>0 else box(fixed,paint,(s*a,y,.673),(.012,.032,.118),r=(0,0,-.19))
        if i<14: box(fixed,black,(s*(a+.009),y+.016,.673),(.002,.003,.098))
    box(fixed,rubber,(s*.604,1.507,.267),(.177,.018,.209),.006,(.16,0,0))
    for x in (.55,.66):pipe(fixed,steel,(s*x,1.502,.332),(s*x,1.52,.332),.008,8)
g='Mirror_L'
pipe(g,rubber,(.692,-.539,.906),(.762,-.505,.952),.024)
box(g,rubber,(.819,-.488,.971),(.155,.045,.086),.016,(0,0,.24))
box(g,mirror,(.814,-.466,.971),(.137,.005,.068),.002,(0,0,.24))
# Lower return follows the curve of the wing. Remains visible when the V4 is culled.
skin(fixed,paint,[[(x,y,z) for y,z in [(1.916,.422),(1.916,.411),(1.866,.366),(1.77,.346),(1.68,.342),(1.68,.369)]] for x in (-.624,-.59,-.41,-.22,0,.22,.41,.59,.624)])
for x,z in [(0,.383),(-.052,.399),(.052,.399)]:
    pipe(fixed,black,(x,1.876,z),(x,1.906,z),.012,8)
box(fixed,steel,(.327,1.577,.302),(.225,.278,.139),.027)
pipe(fixed,steel,(.404,1.65,.263),(.484,1.956,.234),.022,14)
pipe(fixed,black,(.484,1.956,.234),(.4845,1.958,.234),.018,14)
for front in (True,False):
    g='Hood_Fittings' if front else 'Trunk_Fittings'
    rows=[(-1.63,.843),(-1.60,.865),(-1.54,.885),(-1.30,.904),(-1.08,.915),(-.766,.923)] if front else [(1.215,.935),(1.54,.927),(1.78,.908),(1.84,.895),(1.89,.873),(1.92,.84)]
    def lid(x,y):return lerp(y,rows)-.018*(x/.57)**2
    if front:
        box(g,chrome,(0,-1.559,.885),(.042,.073,.01),.004,(.32,0,0))
        box(g,rubber,(0,-1.561,.89),(.032,.06,.008),.003,(.32,0,0))
    for y in ([-.836] if front else [1.73,1.805]):
        for i in (range(-14,15) if front else range(22)):
            x=i*.016 if front else .145+i*.017+(.017 if i>=9 else 0)
            box(g,black,(x,y,lid(x,y)+.002),(.009,.053 if front else .063,.002),r=(.02 if front else (-.113 if y<1.78 else -.214),.11*x,0))
    y=-1.631 if front else 1.921
    box(g,chrome,(0,y,.815), (1.26,.012,.013),.003)
for g,items in groups.items():
    bpy.ops.object.select_all(action='DESELECT')
    for o in items:o.select_set(True)
    bpy.context.view_layer.objects.active=items[0]
    bpy.ops.object.join();o=bpy.context.object;o.name=g
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free()
    print(o.name,sum(len(p.vertices)-2 for p in o.data.polygons))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'exterior.blend'))
