"""Rebind the Tripo standing dog and bake the walk, running trot and sniff.
Blender 4.4 -b --factory-startup -P rig.py -- source.fbx StrayDog.fbx
"""
import sys
from itertools import combinations
import bpy
import bmesh
import numpy as np
from math import sin, cos, pi, atan2, sqrt
from mathutils import Vector, Matrix

source, output = sys.argv[-2:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=source)
scene = bpy.context.scene
mesh = next(o for o in scene.objects if o.type == 'MESH')
# The supplied JPEG has no opacity for the disconnected fur cards.
# Keep the body, both eyes, and the two inner mouth meshes.
bm = bmesh.new()
bm.from_mesh(mesh.data)
seen = set()
cards = []
for face in bm.faces:
    if face in seen:
        continue
    island = [face]
    seen.add(face)
    for f in island:
        for edge in f.edges:
            if edge.is_manifold:
                for other in edge.link_faces:
                    if other not in seen:
                        island.append(other)
                        seen.add(other)
    if len(island) < 70:
        cards.extend(island)
bmesh.ops.delete(bm,geom=cards,context='FACES')
bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
assert len(bm.faces) == 7523, 'Unexpected source topology'
# Mirror the folded ear with its side of the head, keeping the coat UVs.
# Join at the neck, below the jaw, so neither the eye nor the ear has a seam.
for v in bm.verts:
    v.co = mesh.matrix_world @ v.co * 1000
    v.co.x += 34
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
original = bm.copy()
bmesh.ops.triangulate(original,faces=list(original.faces))
original.faces.ensure_lookup_table()
surface = BVHTree.FromBMesh(original)
def cut(origin, normal):
    bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
        dist=.001,plane_co=origin,plane_no=normal)
def height(v):
    return v.co.z-.75*(v.co.y+240)
cut((0,-240,528),(0,-.75,1))
cut((0,-240,567),(0,-.75,1))
head_faces = [f for f in bm.faces if min(map(height,f.verts))>566.99]
bmesh.ops.bisect_plane(bm,geom=head_faces+list({e for f in head_faces for e in f.edges})
    +list({v for f in head_faces for v in f.verts}),dist=.001,plane_co=(0,0,0),plane_no=(1,0,0))
strip = [f for f in bm.faces if min(map(height,f.verts))>527.99 and max(map(height,f.verts))<567.01]
bmesh.ops.delete(bm,geom=strip,context='FACES')
bmesh.ops.delete(bm,geom=[v for v in bm.verts if height(v)>566.99 and v.co.x<-.001],context='VERTS')
half = [f for f in bm.faces if min(map(height,f.verts))>566.99]
copy = bmesh.ops.duplicate(bm,geom=half)['geom']
for v in copy:
    if isinstance(v,bmesh.types.BMVert):
        v.co.x *= -1
bmesh.ops.reverse_faces(bm,faces=[f for f in copy if isinstance(f,bmesh.types.BMFace)])
bmesh.ops.remove_doubles(bm,verts=[v for v in bm.verts if height(v)>566 and abs(v.co.x)<.01],dist=.01)
loops = [e for e in bm.edges if e.is_boundary and 527.99<height(e.verts[0])<567.01]
patch = bmesh.ops.bridge_loops(bm,edges=loops)['faces']
# Keep the patch small enough to follow the original texture seams.
edges = list({edge for face in patch for edge in face.edges})
bmesh.ops.subdivide_edges(bm,edges=edges,cuts=2,use_grid_fill=True)
patch = [f for f in bm.faces if 528 < sum(map(height,f.verts))/len(f.verts) < 567]
# Project the join onto the original coat. At UV seams keep each triangle
# within the same texture island as its centre.
uv = bm.loops.layers.uv.active
source_uv = original.loops.layers.uv.active
def project(point,index):
    face = original.faces[index]
    return barycentric_transform(point, *(v.co for v in face.verts),
        *(loop[source_uv].uv.to_3d() for loop in face.loops)).to_2d()
for face in patch:
    centre = surface.find_nearest(face.calc_center_median())[2]
    for loop in face.loops:
        point = loop.vert.co
        local = project(point,centre)
        nearest = project(point,surface.find_nearest(point)[2])
        if (nearest-local).length > .012:
            nearest = project(face.calc_center_median(),centre).lerp(local,.22)
        loop[uv].uv = nearest
original.free()
bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>3])
for v in bm.verts:
    v.co.x -= 34
    v.co = mesh.matrix_world.inverted() @ (v.co/1000)
bm.to_mesh(mesh.data)
bm.free()
for poly in mesh.data.polygons:
    poly.use_smooth = True
coords = np.array([mesh.matrix_world @ v.co for v in mesh.data.vertices]) * 1000
mesh.parent = None
mesh.matrix_world = Matrix.Identity(4)
mesh.modifiers.clear()
mesh.vertex_groups.clear()
mesh.name = mesh.data.name = 'Coat'
mesh.data.materials.clear()
mesh.data.materials.append(bpy.data.materials.new('StrayDog'))
for obj in list(scene.objects):
    if obj != mesh:
        bpy.data.objects.remove(obj, do_unlink=True)

def ramp(a, b, value):
    t = np.clip((value-a)/(b-a), 0, 1)
    return t*t*(3-2*t)

# Measurements in the source mesh's millimetres. Square up the staggered stance.
x, y, z = coords.copy().T
side = np.sign(x)
tail = ramp(335, 374, y) * ramp(-45, 5, x) * ramp(500, 399, z)
tail[z < 340] = ((y > 340) & (x > -20))[z < 340]
front = ramp(-30, -135, y)
rear = ramp(65, 165, y) * (1-tail)
coords[:,0] += 18*front + 17*ramp(-215,-390,y) - 9*rear
coords[:,0] -= 34*side*rear*ramp(427,120,z)*ramp(15,76,abs(x))
coords[:,1] += side * (37*rear-13*front)*ramp(460,160,z)*ramp(6,43,abs(x))
coords[:,2] -= ramp(75,20,z)*np.where((x<0)&(y>0),0.003, np.where((x>0)&(y<0),.49,.98))
unit = .00084
for v, co in zip(mesh.data.vertices, coords):
    v.co = co*unit
mesh.data.update()

bpy.ops.object.armature_add(enter_editmode=True)
rig = bpy.context.object
rig.name = 'Armature'
bones = rig.data.edit_bones
bones.remove(bones[0])
weights = {}
def bone(name, a, b, parent, w):
    obj = bones.new(name)
    obj.head = Vector(a)*unit
    obj.tail = Vector(b)*unit
    if parent:
        obj.parent = bones[parent]
    weights[name] = w

# Use separate skin regions for each limb. Keep the hanging tail off both thighs.
X,Y,Z = coords.T
leg_f = front * ramp(452,192,z) * np.maximum(ramp(5,66,abs(X)), ramp(365,255,z))
leg_h = rear * ramp(527,310,z) * np.maximum(ramp(24,70,abs(X)), ramp(385,319,z))
body = 1-leg_f-leg_h-tail
neck = ramp(510,640,z-.54*(y+220))
head = ramp(599,712,z-.72*(y+310))
chest = ramp(115,-127,y)
bone('Pelvis',(0,230,488),(0,106,492),None,body*(1-chest))
bone('Spine',(0,106,492),(0,-113,508),'Pelvis',body*chest*(1-neck))
bone('Neck',(0,-113,508),(0,-289,650),'Spine',body*chest*neck*(1-head))
bone('Head',(0,-289,650),(0,-480,627),'Neck',body*chest*neck*head)
tip = ramp(413,475,y)
lower = ramp(361,258,z)
bone('TailBase',(10,313,509),(44,387,338),'Pelvis',tail*(1-lower))
bone('TailMid',(44,387,338),(78,431,209),'TailBase',tail*lower*(1-tip))
bone('TailTip',(78,431,209),(120,484,297),'TailMid',tail*lower*tip)
chains = []
for s, suffix in [(-1,'R'),(1,'L')]:
    for fore in [True,False]:
        if fore:
            points = [(-145,547),(-249,440),(-171,333),(-174,110),(-204,38),(-269,17)]
            names = ['Scapula','UpperArm','Forearm','Pastern','FrontPaw']
            transitions = [(316,455),(215,350),(79,142),(26,60)]
        else:
            points = [(230,488),(166,297),(316,151),(298,38),(247,17)]
            names = ['Thigh','Shin','Metatarsus','HindPaw']
            transitions = [(230,359),(110,192),(22,60)]
        names = [name+'_'+suffix for name in names]
        w = (leg_f if fore else leg_h)*(side==s)
        parent = 'Spine' if fore else 'Pelvis'
        lateral = s*(63 if fore else 81)
        for name,a,b,(lo,hi) in zip(names,points,points[1:],transitions+[(0,1)]):
            part = w*ramp(lo,hi,z) if name != names[-1] else w
            bone(name,(lateral,*a),(lateral,*b),parent,part)
            parent = name
            w = w-part
        chains.append((s,fore,names,np.array(points,dtype=float)))
bpy.ops.object.mode_set(mode='OBJECT')
# Relax weights along mesh edges before fitting the two-bone approximation.
W = np.array(list(weights.values())).T
assert np.max(abs(W.sum(1)-1)) < .001 and W.min() > -.001
edges = np.array([e.vertices[:] for e in mesh.data.edges])
i,j = np.vstack((edges,edges[:,::-1])).T
factor = 1/np.maximum(np.linalg.norm(coords[i]-coords[j],axis=1),3)
factor /= np.bincount(i,factor)[i]
for _ in range(7):
    smooth = np.zeros_like(W)
    np.add.at(smooth,i,W[j]*factor[:,None])
    W = .57*W+.43*smooth
mesh.parent = rig
mesh.modifiers.new('Skin','ARMATURE').object = rig

# Absolute sagittal angles, converted to parent-local keys for export.
def rot(angle,axis='X'):
    return Matrix.Rotation(angle,4,axis)

def pose(name,delta,offset=None):
    p = rig.pose.bones[name]
    rest = p.bone.matrix_local
    target = delta @ rest
    if p.parent:
        target.translation = poses[p.parent.name] @ p.parent.bone.matrix_local.inverted() @ rest.translation
    else:
        target.translation = rest.translation
    if offset is not None:
        target.translation += Vector(offset)*unit
    poses[name] = target
    basis = rest.inverted() @ target
    if p.parent:
        basis = rest.inverted() @ p.parent.bone.matrix_local @ poses[p.parent.name].inverted() @ target
    p.rotation_quaternion = basis.to_quaternion()
    p.keyframe_insert('rotation_quaternion', frame=frame)
    if not p.parent or p.name == 'Neck' or p.name.startswith('Scapula'):
        p.location = basis.translation
        p.keyframe_insert('location', frame=frame)
    return target.translation/unit

def turn(a,b):
    return atan2(a[0]*b[1]-a[1]*b[0],a@b)

def rotate(v,angle):
    return np.array([v[0]*cos(angle)-v[1]*sin(angle),v[1]*cos(angle)+v[0]*sin(angle)])

def knee(a,b,l1,l2,fore):
    d = b-a
    f = (l1*l1-l2*l2+d@d)/(2*(d@d))
    h = l1*l1/(d@d)-f*f
    assert h >= 0, (frame,fore,'unreachable paw target')
    return a+f*d+sqrt(max(0,h))*np.array([-d[1],d[0]])*(1 if fore else -1)

scene.render.fps = 60
scene.frame_start,scene.frame_end = 1,197
deformations = []
for frame in [*range(1,50), *range(51,76), *range(77,198)]:
    poses = {}
    running = 51 <= frame <= 75
    sniff = frame >= 77
    t = ((frame-51)%24)/24 if running else ((frame-1)%48)/48
    if sniff:
        t = ((frame-77)%120)/120
    phase = 2*pi*t
    hip = -18+8*cos(2*phase-3.85)
    shoulder = -30+8*cos(2*phase-6.75)
    if running:
        # Diagonal pairs compress together, then push off into a short flight.
        bounce = -cos(2*phase-2.45)
        hip = -26+24*bounce
        shoulder = -35+22*bounce+5*sin(2*phase)
    if sniff:
        # Brace on four fixed feet. Lean into a lateral sweep with short nose dips.
        nod = .024*sin(5*phase)+.014*sin(7*phase)
        pose('Pelvis',rot(0),(0,-32,-26))
        pose('Spine',rot(.30))
        pose('Neck',rot(.14*sin(phase),'Z') @ rot(1.45+nod),(0,-53,-41))
        pose('Head',rot(.24*sin(phase-.22),'Z') @ rot(1.02+nod) @ rot(.07*sin(phase),'Y'))
    else:
        slope = (hip-shoulder)/251
        pose('Pelvis',rot((.022 if running else .046)*sin(phase-.5),'Y'),((3 if running else 8)*sin(phase-.35),0,hip))
        pose('Spine',rot(slope))
        pose('Neck',rot(.035*sin(2*phase+.3)) @ rot(.029*sin(phase),'Z'))
        pose('Head',rot(.025*sin(2*phase-.6)) @ rot(.039*sin(phase-.4),'Z') @ rot(.019*sin(phase),'Y'))
    for k,name in enumerate(['TailBase','TailMid','TailTip']):
        pose(name,rot(.12*sin(phase-.8*k+.9),'Y') @ rot((.35 if running else 0)+(.07 if running else .055)*sin(2*phase-.65*k)))
    for s,fore,names,rest in chains:
        u = (t-(.5 if s>0 else 0)-(.23 if fore else 0))%1
        if running:
            u = (t-(.5 if (s>0) != fore else 0))%1
        stance = .39 if running else .61
        swing = max(0,(u-stance)/(1-stance))
        lift = sin(pi*swing)**2
        # Linear tracking during support and matched endpoint velocities on swing.
        travel = (930 if running else 545)*(u-stance/2-swing*swing*(3-2*swing))
        if sniff:
            travel = lift = 0
        height = (104 if fore else 98) if running else (66 if fore else 64)
        foot = rest[-2]+[travel, height*lift*(1+.18*cos(pi*swing))]
        if running:
            foot[1] += 23*sin(pi*swing)**2 * (1+cos(2*pi*swing))
        if fore:
            # The shoulder blade slides along the thorax as it rotates.
            angle = travel*.0016
            slide = [travel*.34,10*lift] - (rotate(rest[1]-rest[0],angle)-(rest[1]-rest[0]))
            pose(names[0],rot(angle),(0,*slide))
        chain = names[-4:]
        p = rig.pose.bones[chain[0]]
        start = poses[p.parent.name] @ p.parent.bone.matrix_local.inverted() @ p.bone.head_local
        a = np.array(start[1:])/unit
        # Rotate the solve plane to cancel lateral body sway at each planted paw.
        dx = s*(63 if fore else 81) - start.x/unit
        tilt = atan2(-dx,a[1]-foot[1])
        foot[1] = a[1] - np.hypot(dx,a[1]-foot[1])
        upper,lower,ankle = np.diff(rest[-5:-1],axis=0)
        bend = (travel*.0028+.80*lift if fore else travel*.0022+.25*lift)
        if running:
            bend = (travel*.0026+1.02*lift if fore else travel*.0026+.4*lift)
        end = foot-rotate(ankle,bend)
        mid = knee(a,end,np.linalg.norm(upper),np.linalg.norm(lower),fore)
        angles = [turn(upper,mid-a),turn(lower,end-mid),bend,lift*(.42+.45*cos(pi*swing))]
        for name,angle in zip(chain,angles):
            plane = rot(tilt,'Y') if name != chain[-1] else Matrix.Identity(4)
            pose(name,plane @ rot(angle))
    if (frame < 50 and frame % 2) or (sniff and frame % 30 == 17):
        deformations.append([np.array(poses[n] @ rig.data.bones[n].matrix_local.inverted())[:3] for n in weights])

# The project's medium quality level only evaluates two weights. Fit the best
# pair to each vertex's full trajectory instead of dropping a third influence
# abruptly along the shoulders, knees and neck.
matrices = np.array(deformations).transpose(1,0,2,3).reshape(len(weights),-1,4)
groups = [mesh.vertex_groups.new(name=n) for n in weights]
for vertex,row in enumerate(W):
    candidates = row.argsort()[-4:]
    candidates[row[candidates] < 1e-6] = candidates[-1]
    point = np.append(coords[vertex]*unit,1)
    tracks = matrices[candidates] @ point
    target = np.einsum('i,ijk,k->j',row,matrices,point)
    best = float('inf')
    for a,b in combinations(range(4),2):
        direction = tracks[b]-tracks[a]
        t = min(1,max(0,((target-tracks[a])@direction)/(direction@direction+1e-14)))
        diff = tracks[a]+t*direction-target
        error = diff@diff
        if error < best:
            best = error
            pair = [(candidates[a],1-t),(candidates[b],t)]
    if pair[0][0] == pair[1][0]:
        pair = [(pair[0][0],1)]
    for index,value in pair:
        if value > .001:
            groups[index].add([vertex],float(value),'REPLACE')

rig.animation_data.action.name = 'Locomotion'
# Keep the bind pose on frame zero outside the exported walk.
for p in rig.pose.bones:
    p.matrix_basis = Matrix.Identity(4)
    p.keyframe_insert('rotation_quaternion', frame=0)
    if not p.parent or p.name == 'Neck' or p.name.startswith('Scapula'):
        p.keyframe_insert('location', frame=0)
scene.frame_set(0)
bpy.ops.export_scene.fbx(filepath=output,object_types={'ARMATURE','MESH'},
    apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,bake_anim_use_nla_strips=False,
    bake_anim_use_all_actions=False,bake_anim_simplify_factor=0,path_mode='STRIP')
