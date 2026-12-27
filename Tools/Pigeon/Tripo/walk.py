"""Run from the project root using Blender 4.4 in background mode."""
import bpy as b
from math import sin, cos, pi
from mathutils import Vector
from pathlib import Path

root = Path.cwd()
b.ops.wm.read_factory_settings(use_empty=True)
sc = b.context.scene
b.ops.import_scene.fbx(filepath=str(Path(__file__).with_name('Source.fbx').resolve()))
rig = next(o for o in sc.objects if o.type == 'ARMATURE')
bird = next(o for o in sc.objects if o.type == 'MESH')
bird.parent = None
bird.modifiers.clear()
bird.vertex_groups.clear()
b.data.objects.remove(rig, do_unlink=True)
tex = b.data.images.load(str(root/'Assets/Driving/Models/Pigeon/CityPigeon.jpg'))
mat = b.data.materials.new('CityPigeon')
mat.use_nodes = True
nodes = mat.node_tree.nodes
image = nodes.new('ShaderNodeTexImage')
image.image = tex
shader = nodes.get('Principled BSDF')
mat.node_tree.links.new(image.outputs['Color'],shader.inputs['Base Color'])
shader.inputs['Roughness'].default_value = .82
bird.data.materials.clear()
bird.data.materials.append(mat)
bird.name = 'Plumage'
S = .48
def pos(x,y,z):
    return Vector((x,y+.17,z))*S
def ramp(a,b,x):
    t = min(1,max(0,(x-a)/(b-a)))
    return t*t*(3-2*t)
def lerp(a,b,t):
    return a+(b-a)*t

b.ops.object.armature_add()
rig = b.context.object
rig.name = 'Pigeon'
b.ops.object.mode_set(mode='EDIT')
bones = rig.data.edit_bones
bones.remove(bones[0])
def joint(name, parent, p, end):
    bone = bones.new(name)
    bone.head, bone.tail = pos(*p),pos(*end)
    if parent: bone.parent = bones[parent]
    bird.vertex_groups.new(name=name)
joint('Root',None,(0,-.17,0),(0,-.17,.08))
joint('Body','Root',(0,-.17,.18),(0,-.17,.32))
joint('Neck','Body',(0,-.21,.32),(0,-.21,.4))
joint('Head','Neck',(0,-.245,.4),(0,-.245,.5))
joint('Tail','Body',(0,.04,.2),(0,.22,.15))
for side,s in [('L',1),('R',-1)]:
    x = s*.044
    joint('Wing'+side,'Body',(2*x,-.19,.32),(2*x,.03,.27))
    joint('Wrist'+side,'Wing'+side,(2*x,.03,.27),(2*x,.19,.2))
    joint('Thigh'+side,'Body',(x,-.17,.18),(x,-.17,.10))
    joint('Shank'+side,'Thigh'+side,(x,-.17,.10),(x,-.17,.032))
    joint('Foot'+side,'Shank'+side,(x,-.17,.032),(x,-.25,.032))
b.ops.object.mode_set(mode='OBJECT')
for v in bird.data.vertices:
    x,y,z = v.co
    a = abs(x)
    s,side = (1,'L') if x>0 else (-1,'R')
    # Separate the tail fan from the outstretched primaries before folding.
    wing = ramp(.079,.157,a)*ramp(.21,.26,z)*ramp(.01,-.065,y)
    tail = ramp(-.02,.15,y)
    leg = ramp(.172,.084,z)*ramp(-.04,-.125,y)
    head = ramp(.36,.421,z)
    neck = ramp(.29,.391,z)
    weights = {}
    if wing:
        d = a-.1
        x = lerp(x,s*(.113+.55*(.36-z)-.14*d),wing)
        y = lerp(y,-.195+1.04*d+.31*(y+.22),wing)
        z = lerp(z,.33-.36*d-.51*(v.co.y+.26)+.26*(z-.35),wing)
        wrist = ramp(.23,.32,a)
        weights = {'Wing'+side:wing*(1-wrist),'Wrist'+side:wing*wrist}
    if leg:
        ankle = ramp(.077,.044,z)
        knee = ramp(.156,.079,z)
        weights = {'Foot'+side:leg*ankle,'Shank'+side:leg*(knee-ankle),
                   'Thigh'+side:leg*(1-knee)}
    if tail:
        x *= 1-.56*tail
        weights = {'Tail':tail}
    if neck:
        weights = {'Head':head,'Neck':neck-head}
    weights['Body'] = 1-sum(weights.values())
    assert min(weights.values()) >= -1e-6
    for name,w in weights.items():
        if w>0: bird.vertex_groups[name].add([v.index],w,'REPLACE')
    v.co = pos(x,y,z)
bird.parent = rig
bird.modifiers.new('Skin','ARMATURE').object = rig
bird.data.update()
sc.render.fps = 60
sc.frame_start,sc.frame_end = 1,37
# Parent-relative corrections keep each planted foot independent of torso sway.
def shift(name,delta):
    p = rig.pose.bones[name]
    p.location = p.bone.matrix_local.to_3x3().inverted() @ (Vector(delta)*S)
    p.keyframe_insert('location')
for i in range(37):
    sc.frame_set(i+1)
    t = 2*pi*i/36
    sway = .009*sin(t)
    lift = .005*(1-cos(2*t))
    shift('Body',(sway,0,lift))
    nod = .024*sin(2*t-.65)
    shift('Neck',(0,nod*.48,-.4*lift))
    shift('Head',(-sway*.5,nod*.52,-.65*lift))
    for side,offset in [('L',0),('R',.5)]:
        phase = (i/36+offset)%1
        # 0.144 m stride. Ease out of contact with continuous horizontal velocity.
        u = max(0,(phase-.55)/.45)
        travel = .30*(phase-.275-ramp(0,1,u))
        up = .036*sin(pi*u)**2
        shift('Thigh'+side,(-sway*.45,travel*.24,up*.25-lift*.45))
        shift('Shank'+side,(-sway*.55,travel*.46,up*.47-lift*.55))
        shift('Foot'+side,(0,travel*.30,up*.28))
rig.animation_data.action.name = 'Walk'
sc.frame_set(1)
b.ops.export_scene.fbx(filepath=str(root/'Assets/Driving/Resources/CityPigeon.fbx'),
    add_leaf_bones=False,apply_scale_options='FBX_SCALE_UNITS',bake_anim_simplify_factor=0,
    bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,path_mode='RELATIVE')
sc.world = b.data.worlds.new('Studio')
sc.world.color = (.72,.72,.72)
sc.render.engine='CYCLES'
sc.cycles.samples=6
sc.render.film_transparent=True
sc.render.resolution_x,sc.render.resolution_y=576,384
def aim(o):
    o.rotation_euler=(Vector((0,.027,.125))-o.location).to_track_quat('-Z','Y').to_euler()
b.ops.object.light_add(type='AREA',location=(.6,-.65,.85))
lamp=b.context.object
lamp.data.energy=17
lamp.data.size=.7
aim(lamp)
b.ops.object.camera_add(location=(1,-.68,.37))
sc.camera=b.context.object
aim(sc.camera)
sc.camera.data.type='ORTHO'
sc.camera.data.ortho_scale=.427
sc.render.filepath=str(root/'Assets/Driving/Resources/CityPigeonPreview.png')
b.ops.render.render(write_still=True)
