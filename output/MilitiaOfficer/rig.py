"""Blender 4.4: blender -b --factory-startup -P rig.py -- input.fbx output_directory"""
from pathlib import Path
import bpy, sys
from mathutils import Vector
src,out=map(Path,sys.argv[-2:])
out.mkdir(exist_ok=True,parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.import_scene.fbx(filepath=str(src))
mesh,=[o for o in bpy.context.scene.objects if o.type=='MESH']
vs=mesh.data.vertices
assert len(vs)==8301 and mesh.data.uv_layers.active
mesh.name=mesh.data.name='Uniform'
mat=mesh.active_material
mat.name='MilitiaOfficer'
img=next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE')
assert img.size[0]
img.pack()
img.filepath='//MilitiaOfficer.jpg'
mat.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value=.82
# Coordinates in thousandths of the original height. Ground under the ankles.
def pt(x,y,z):
    return Vector((x,y-28,z))*.0018
xyz=[tuple(v.co*1000) for v in vs]
for v in vs:v.co=pt(*xyz[v.index])
# Connected islands distinguish gear from the cloth underneath.
adj=[[] for v in vs]
for e in mesh.data.edges:
    a,b=e.vertices
    adj[a].append(b)
    adj[b].append(a)
def islands(ids):
    todo=set(ids)
    while todo:
        first=todo.pop()
        part=[first]
        for i in part:
            for j in adj[i]:
                if j in todo:
                    todo.remove(j)
                    part.append(j)
        yield part
island={i:min(part) for part in islands(range(len(vs))) for i in part}
digit={}
for part in islands(i for i,(x,y,z) in enumerate(xyz) if abs(x)>448):
    y=sum(xyz[i][1] for i in part)/len(part)
    for i in part:digit[i]=min(range(4),key=lambda j:abs(y-(13+12.5*j)))
arm=bpy.data.armatures.new('MilitiaSkeleton')
rig=bpy.data.objects.new('Rig',arm)
bpy.context.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig
rig.show_in_front=True
arm.display_type='STICK'
bpy.ops.object.mode_set(mode='EDIT')
def bone(name,parent,h,t):
    b=arm.edit_bones.new(name)
    b.head=pt(*h)
    b.tail=pt(*t)
    if parent:
        b.parent=arm.edit_bones[parent]
        b.use_connect=(b.parent.tail-b.head).length<1e-6
    b.align_roll(Vector((0,0,1)) if abs(t[2]-h[2])<5 else Vector((0,-1,0)))
    return name
spine=['Hips','Spine','Chest','UpperChest','Neck','Head']
joints=[(0,20,538),(0,20,598),(0,20,676),(0,20,743),(0,21,837),(0,15,876),(0,10,993)]
for i,n in enumerate(spine):bone(n,spine[i-1] if i else None,joints[i],joints[i+1])
fingers=[('Index',13,789,[441,460,471,482]),('Middle',26,790,[442,462,475,486]),('Ring',39,788,[441,461,473,484]),('Little',50,786,[437,452,462,472])]
for s,side in [(1,'Left'),(-1,'Right')]:
    def chain(parent,names,points):
        for n,h,t in zip(names,points,points[1:]):
            parent=bone(side+n,parent,(s*h[0],*h[1:]),(s*t[0],*t[1:]))
    chain('Hips',['UpperLeg','LowerLeg','Foot','Toes'],[(52,20,526),(54,14,282),(56,30,57),(58,-44,23),(59,-88,23)])
    chain('UpperChest',['Shoulder','UpperArm','LowerArm','Hand'],[(29,25,803),(111,35,789),(263,43,789),(391,32,789),(441,28,789)])
    for name,y,z,xs in fingers:
        chain(side+'Hand',[name+n for n in ['Proximal','Intermediate','Distal']],[(x,y,z) for x in xs])
    chain(side+'Hand',['ThumbProximal','ThumbIntermediate','ThumbDistal'],[(397,17,786),(412,2,784),(423,-9,783),(435,-21,782)])
bpy.ops.object.mode_set(mode='OBJECT')
groups={b.name:mesh.vertex_groups.new(name=b.name) for b in arm.bones}
def ramp(a,b,x):
    t=max(0,min(1,(x-a)/(b-a)))
    return t*t*(3-2*t)
def weights(i):
    x,y,z=xyz[i]
    side='Left' if x>0 else 'Right'
    x=abs(x)
    w={}
    def add(n,f=1):
        if f>.0001:w[n]=w.get(n,0)+f
    def blend(names,factors,amount=1):
        last=1
        for n,t in zip(names,[*factors,0]):
            add(n,amount*(last-t))
            last=t
    def limb(names,factors,amount=1):
        blend([side+n for n in names],factors,amount)
    if island[i] in (609,668,731,898,908,946,4521,4714,4830,5074,6539,6694):
        add('Hips')
    elif island[i]==4255:
        # Keep the baton straight, pivoting with the left thigh.
        add('LeftUpperLeg',.8)
        add('Hips',.2)
    elif z<590:
        leg=ramp(582,462,z)*ramp(542,418,z-.65*x)
        add('Hips',1-leg)
        left=ramp(-39,39,xyz[i][0])*ramp(419,481,z)+(1-ramp(419,481,z))*(side=='Left')
        for side,f in [('Left',left),('Right',1-left)]:
            limb(['UpperLeg','LowerLeg','Foot','Toes'],[ramp(341,224,z),ramp(103,38,z),ramp(-24,-62,y)*ramp(103,38,z)],leg*f)
    elif z>=890:
        # Keep the scalp, ears and face rigid relative to attached headwear.
        add('Head')
    elif x>396:
        if y<6 and x<439:
            thumb=ramp(9,-9,y)*ramp(397,418,x)
            add(side+'Hand',1-thumb)
            limb(['ThumbProximal','ThumbIntermediate','ThumbDistal'],[ramp(5,-3,y),ramp(-5,-14,y)],thumb)
        else:
            d=digit.get(i,min(range(4),key=lambda j:abs(fingers[j][1]-y)))
            n,_,_,(start,mid,end,tip)=fingers[d]
            limb(['Hand',n+'Proximal',n+'Intermediate',n+'Distal'],[ramp(start-7,start+9,x),ramp(mid-6,mid+6,x),ramp(end-5,end+5,x)])
    else:
        lateral=x-.5*max(0,-y-5)
        # Stagger the two gradients to avoid jumps when Unity truncates weights.
        across=lateral-.54*max(0,777-z)
        shoulder=ramp(35,81,across)*ramp(700,745,z)
        armwt=ramp(81,150,across)*ramp(732,750,z)
        shoulder=max(shoulder,armwt)*ramp(867,845,z)
        neck=ramp(817,862,z)*max(ramp(85,36,x),ramp(844,868,z))
        add(side+'Shoulder',shoulder-armwt)
        limb(['UpperArm','LowerArm','Hand'],[ramp(215,310,x),ramp(368,396,x)],armwt)
        blend(spine,[ramp(601,668,z),ramp(652,719,z),ramp(700,753,z),neck,neck*ramp(852,884,z)],1-shoulder)
    return w
paint=[weights(i) for i in range(len(vs))]
# Smooth along the fabric, without mixing the two legs across air.
for _ in range(6):
    new=paint.copy()
    for i,(_,_,z) in enumerate(xyz):
        if island[i]!=0 or not 386<z<582:continue
        f=.62*ramp(386,437,z)*ramp(582,535,z)
        near=adj[i]
        w={k:v*(1-f) for k,v in paint[i].items()}
        for j in near:
            for k,v in paint[j].items():w[k]=w.get(k,0)+f*v/len(near)
        new[i]=w
    paint=new
for v in vs:
    w=paint[v.index]
    top=sorted(w,key=w.get,reverse=True)[:4]
    total=sum(w[k] for k in top)
    assert .98<total<1.001,(v.index,w)
    for k in top:groups[k].add([v.index],w[k]/total,'REPLACE')
assert set(groups)=={mesh.vertex_groups[g.group].name for v in vs for g in v.groups}
mesh.parent=rig
mesh.modifiers.new('Skin','ARMATURE').object=rig
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True)
mesh.select_set(True)
bpy.context.view_layer.update()
print(len(vs),'vertices, bones',len(groups),'texture',img.size[:])
bpy.ops.wm.save_as_mainfile(filepath=str(out/'MilitiaOfficer.blend'),relative_remap=False)
bpy.ops.export_scene.fbx(filepath=str(out/'MilitiaOfficer.fbx'),use_selection=True,object_types={'ARMATURE','MESH'},add_leaf_bones=False,apply_scale_options='FBX_SCALE_UNITS',bake_anim=False,path_mode='STRIP',use_tspace=False)
