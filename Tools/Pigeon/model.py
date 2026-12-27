# Blender 4.4, run from project root. Dimensions in cm before conversion.
import bpy as b, mathutils, os
from math import *
V=mathutils.Vector
b.ops.wm.read_factory_settings(use_empty=True)
sc=b.context.scene
palette=dict(slate='505468',ash='979eaf',silver='b7bdc9',dove='868c9d',flight='545869',ink='292937',jade='35706e',plum='695171',rose='ac5969',scale='ce8085',ivory='e2ded7',amber='e98229',black='100f17',rim='78605e')
mats={}
for k,h in palette.items():
    m=mats[k]=b.data.materials.new(k)
    m.diffuse_color=tuple((int(h[i:i+2],16)/255)**2.2 for i in (0,2,4))+(1,)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Roughness'].default_value=.18 if k=='black' else .43 if k in ('jade','plum') else .72
bones={}
def bone(k,a,c,parent=None):
    bones[k]=(a,c,parent)
    return k
body=bone('Body',(0,3,9),(0,-4,12))
neck=bone('Neck',(0,-4,12),(0,-6,16),body)
head=bone('Head',(0,-6,16),(0,-9,18),neck)
tail=bone('Tail',(0,6,11),(0,18,10),body)
def mix(a,c,t):
    t=min(1,max(0,t))
    return {a:1-t,c:t}
def loft(name,rows,n=12):
    # centre, elliptical axes, material to next ring, skin weights
    vs=[];fs=[];colors=[];groups={}
    for i,(p,u,v,col,w) in enumerate(rows):
        for j in range(n):
            t=2*pi*j/n
            vs.append((V(p)+V(u)*cos(t)+V(v)*sin(t))*.01)
            for k,val in ({w:1} if isinstance(w,str) else w).items():
                if val: groups.setdefault(k,{}).setdefault(val,[]).append(len(vs)-1)
            a=i*n+j;d=i*n+(j+1)%n
            if i:
                fs.append((a-n,d-n,d,a));colors.append(rows[i-1][3])
    fs.extend([tuple(reversed(range(n))),tuple(range(len(vs)-n,len(vs)))])
    colors.extend([rows[0][3],rows[-1][3]])
    mesh=b.data.meshes.new(name)
    mesh.from_pydata(vs,[],fs)
    if (V(rows[0][1]).cross(V(rows[0][2]))).dot(V(rows[-1][0])-V(rows[0][0]))<0: mesh.flip_normals()
    unwrap(mesh,name,n,len(rows),colors[0])
    ob=b.data.objects.new(name,mesh);sc.collection.objects.link(ob)
    for k,vals in groups.items():
        g=ob.vertex_groups.new(name=k)
        for val,ids in vals.items():g.add(ids,val,'REPLACE')
    return ob
def oval(name,p,r,col,w):
    x,y,z=p;a,c,d=r
    loft(name,[((x,y,z+d*sin(t)),(a*cos(t),0,0),(0,c*cos(t),0),col,w) for t in [i*1.55/5 for i in range(-5,6)]],16)
def tube(name,pts,col,w):
    axis=(V(pts[-1][:3])-V(pts[0][:3])).normalized()
    u=axis.orthogonal().normalized();v=axis.cross(u)
    loft(name,[(q[:3],u*q[3],v*q[3],col,w) for q in pts],10)
rows=[]
for z,y,a,c,k in [
 (4.9,-1,.3,.5,'dove'),(5.2,-1,1.9,3.3,'dove'),(6,-.6,3,5.6,'ash'),(7,0,3.85,7.2,'ash'),(8,.35,4.35,8.35,'ash'),(9,.65,4.53,9.1,'ash'),(10,.65,4.48,9.45,'dove'),(11,.25,4.23,9,'dove'),(12,-.7,3.95,8,'dove'),(12.8,-2,3.65,6.65,'plum'),(13.5,-3.6,3.23,5,'plum'),(14.25,-5,2.88,3.48,'jade'),(15,-5.65,2.48,2.8,'jade'),(15.8,-6,2.16,2.41,'slate'),(16.55,-6.32,2.06,2.33,'slate'),(17.3,-6.65,2.19,2.48,'slate'),(18,-6.78,2.21,2.48,'slate'),(18.8,-6.7,2.02,2.26,'slate'),(19.45,-6.6,1.57,1.8,'slate'),(19.87,-6.55,.97,1.16,'slate'),(20.07,-6.55,.24,.28,'slate')]:
    rows.append(((0,y,z),(a,0,0),(0,c,0),k,mix(body,neck,(z-11)/3) if z<14 else mix(neck,head,(z-14)/3)))
exec(open('Tools/Pigeon/plumage.py').read())
breast=loft('Breast',rows,48)
b.context.view_layer.objects.active=breast
sub=breast.modifiers.new('Contour','SUBSURF')
sub.levels=1
b.ops.object.modifier_apply(modifier=sub.name)
for lower in [0,1]:
    loft('Bill', [((0,y,z-lower*.36),(r,0,0),(0,0,r*(.31 if lower else .64)),'ink' if lower else 'flight',head) for y,z,r in [(-8.6,17.41,.7),(-9.45,17.34,.59),(-10.2,17.18,.4),(-10.7,16.98,.24),(-11+lower*.27,16.7,.045)]])
def feather(name,p,q,r,k,w,band=False):
    a=V(p);d=V(q)-a;u=V((-d.y,d.x,0)).normalized()
    rows=[]
    for t,f in [(0,.18),(.22,.74),(.49,1),(.71,.96),(.87,.8),(.95,.56),(.985,.31),(1,.04)]:
        c='ink' if band and .7<t<.95 else k
        rows.append((a+d*t+V((0,0,.14*sin(pi*t))),u*r*f,(0,0,.125*f),c,w))
    loft(name,rows,10)
for i in range(12):
    t=(i-5.5)/5.5
    feather('Rectrix',(t*1.7,6,10.8),(t*4.35,20-1.6*t*t,9.6-.42*t*t),.78,'flight',tail,True)
for s,side in [(1,'.L'),(-1,'.R')]:
    for x,r,k in [(1.98,.54,'rim'),(2.07,.445,'ink'),(2.12,.395,'amber'),(2.19,.217,'black')]:
        oval('Eye',(s*(x+.045),-7.48,18.16),(.126,r,r),k,head)
    oval('Glint',(s*2.35,-7.56,18.25),(.024,.055,.055),'ivory',head)
    oval('Cere',(s*.24,-9.41,17.65),(.3,.48,.198),'ivory',head)
    oval('Nostril',(s*.51,-9.53,17.62),(.055,.185,.07),'rim',head)
    arm=bone('Humerus'+side,(s*3,-3,11.7),(s*8,0,12),body)
    fore=bone('Forearm'+side,(s*8,0,12),(s*15,-3,12),arm)
    hand=bone('Hand'+side,(s*15,-3,12),(s*22,-2,11.9),fore)
    def wing(x):
        return mix(arm,fore,(x-6)/4) if x<12 else mix(fore,hand,(x-13)/4)
    loft('Wing'+side,[((s*x,y,12),(0,r,0),(0,0,h),'ash',wing(x)) for x,y,r,h in [(2,-.8,4,1.6),(4,-.8,4,1.36),(6,-.65,3.75,1.1),(8,-.6,3.45,.95),(10,-1,3.25,.84),(12,-1.35,3.17,.73),(14,-1.68,3.1,.64),(16,-1.92,2.98,.56),(18,-2.1,2.58,.47),(20,-2.32,1.95,.36),(22,-2.6,1.25,.24),(24,-3,.12,.04)]],20)
    for i in range(10):
        t=i/9
        feather('Primary'+side,(s*(21-6*t),-3.45+3.7*t,12),(s*(32.5-12*t+2*sin(pi*t)),-5+14*t,11.3-.47*sin(pi*t)),.98,'flight' if i%3 else 'slate',hand)
    for i in range(13):
        t=i/12;x=15-11.6*t
        feather('Secondary'+side,(s*x,0,11.95),(s*(19.3-15*t),9.35+1.3*sin(pi*t)-1.4*t,11.12),1.03,'dove',wing(x))
    for j in range(4):
        for i in range(19):
            t=i/18;x=3.45+17*t
            y=2.3-4*t-j*1.16
            z=12.99-.042*x+j*.046
            feather('Covert'+side,(s*x,y,z),(s*(x+1+4*t-j*.38),y+5.25-2*t-j*.27,11.54+j*.40-.21*t),.84 if j<2 else .74,'ink' if j in (0,2) and .26<t<.94 else ['ash','silver','ash','ash'][j],wing(x))
    x=s*1.93
    thigh=bone('Thigh'+side,(x,0,8),(x,1.05,3.42),body)
    leg=bone('Shank'+side,(x,1.05,3.42),(x,-.15,.42),thigh)
    oval('Haunch',(x,.58,5.56),(1.05,1.29,1.99),'dove',thigh)
    tube('Tarsus',[(x,1.14,3.97,.34),(x,1.02,3.4,.32),(x,.82,2.93,.239),(x,-.15,.36,.25)],'rose',leg)
    for i in range(8):
        oval('Scute',(x,.65-.101*i,2.81-.25*i),(.234,.24,.139),'scale',leg)
    oval('Foot',(x,-.15,.39),(.41,.44,.28),'rose',leg)
    for i,(dx,dy) in enumerate([(-1.28,-2.09),(0,-3.17),(1.68,-2.17),(.21,1.85)]):
        a=V((x,-.15,.39));d=V((s*dx,dy,-.17))
        toe=bone('Toe%d'%i+side,a,a+d,leg)
        tube('Digit',[(*(a+d*t),r) for t,r in [(0,.199),(.4,.16),(.75,.127),(.88,.16),(1,.11)]],'rose',toe)
        tube('Claw',[(*(a+d*t+V((0,0,h))),r) for t,h,r in [(.96,0,.114),(1.08,.007,.084),(1.17,-.07,.054),(1.21,-.18,.014)]],'ink',toe)
b.ops.object.select_all(action='SELECT')
b.context.view_layer.objects.active=sc.objects[0]
b.ops.object.join()
bird=b.context.object
bird.name='Rock pigeon'
b.ops.object.armature_add()
rig=b.context.object
rig.name='Pigeon'
rig.data.display_type='STICK'
b.ops.object.mode_set(mode='EDIT')
eb=rig.data.edit_bones
eb.remove(eb[0])
for k,(a,c,parent) in bones.items():
    e=eb.new(k);e.head=V(a)*.01;e.tail=V(c)*.01
    if parent:e.parent=eb[parent]
b.ops.object.mode_set(mode='OBJECT')
bird.parent=rig
bird.modifiers.new('Skin','ARMATURE').object=rig
assert all(abs(sum(g.weight for g in v.groups)-1)<1e-5 for v in bird.data.vertices)
sc.render.engine='CYCLES'
sc.cycles.samples=12
sc.render.resolution_x=1920;sc.render.resolution_y=1080
sc.world=b.data.worlds.new('Studio');sc.world.color=(.67,.67,.67)
def look(o):
    o.rotation_euler=(V((0,.02,.1))-o.location).to_track_quat('-Z','Y').to_euler()
b.ops.object.camera_add(location=(.72,-1,.84))
sc.camera=b.context.object;look(sc.camera)
sc.camera.data.type='ORTHO';sc.camera.data.ortho_scale=.66
sc.camera.data.clip_start=.01
b.ops.object.light_add(type='AREA',location=(-.3,-.48,.8))
light=b.context.object;look(light);light.data.energy=12;light.data.shape='DISK';light.data.size=.6
for area in b.context.screen.areas:
    if area.type=='VIEW_3D':
        sp=area.spaces.active;sp.clip_start=.001;sp.region_3d.view_distance=.84
        sp.region_3d.view_location=(0,0,.1);sp.region_3d.view_rotation=sc.camera.rotation_euler.to_quaternion()
        sp.shading.color_type='TEXTURE'
        sp.overlay.show_extras=False
b.ops.object.select_all(action='DESELECT')
b.context.view_layer.objects.active=bird
path=os.path.abspath
b.context.preferences.filepaths.save_version=0
img.pack()
b.ops.wm.save_as_mainfile(filepath=path('Tools/Pigeon/Pigeon.blend'))
img.unpack(method='USE_ORIGINAL')
fbx=path('Assets/Driving/Models/Pigeon/Pigeon.fbx')
b.ops.export_scene.fbx(filepath=fbx,object_types={'ARMATURE','MESH'},add_leaf_bones=False,bake_anim=False,apply_scale_options='FBX_SCALE_UNITS')
sc.render.filepath=path('docs/concepts/pigeon-3d.png')
b.ops.render.render(write_still=True)
sc.camera.location=(.97,-.68,.37)
sc.camera.rotation_euler=(V((0,-.055,.141))-sc.camera.location).to_track_quat('-Z','Y').to_euler()
sc.camera.data.ortho_scale=.23
sc.render.filepath=path('docs/concepts/pigeon-detail.png')
b.ops.render.render(write_still=True)
b.ops.wm.read_factory_settings(use_empty=True)
b.ops.import_scene.fbx(filepath=fbx)
o=next(o for o in b.context.scene.objects if o.type=='MESH')
print(o.dimensions,len(o.data.vertices),len(o.find_armature().data.bones))
assert abs(o.dimensions.x-.65)<.01 and len(o.find_armature().data.bones)==len(bones)
