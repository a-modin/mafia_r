# Blender -b -t 4 --python Tools/Hockey/section.py from project root
import bpy as b, math, os
from mathutils import Vector
path=os.path.abspath('Assets/Driving/Models/Hockey/')
b.ops.wm.read_factory_settings(use_empty=True)
wood=b.data.materials.new('Paint')
wood.use_nodes=True
nodes=wood.node_tree.nodes
tex=nodes.new('ShaderNodeTexImage')
tex.image=b.data.images.load(path+'/Paint.png')
wood.node_tree.links.new(tex.outputs[0],nodes['Principled BSDF'].inputs['Base Color'])
metal=b.data.materials.new('Iron')
metal.diffuse_color=(.105,.065,.044,1)

def timber(name,pos,size,angle=0):
    b.ops.mesh.primitive_cube_add(size=1,location=pos)
    obj=b.context.object
    obj.name=name
    obj.dimensions=size
    b.ops.object.transform_apply(location=False,rotation=False,scale=True)
    obj.rotation_euler.x=angle
    mesh=obj.data
    mesh.materials.append(wood)
    for face in mesh.polygons:
        for i in face.loop_indices:
            x,y,z=mesh.vertices[mesh.loops[i].vertex_index].co
            if abs(face.normal.x)>.9: x=y
            if abs(face.normal.z)>.9: z=y
            u=.5+.485*(pos[0]+x)
            v=.38+.37*z
            if name=='Panel' and face.normal.y<0: v=.79+.405*z
            if name=='Cap': v=.09+.6*z
            if name=='Rail': u,v=pos[2]+.5*z,.38+.17*x
            if name in ('Post','Brace'): u=.32+.5*x
            mesh.uv_layers.active.data[i].uv=(u,v)
    bevel=obj.modifiers.new('Edges','BEVEL')
    bevel.width=.002
    bevel.segments=1
    b.ops.object.modifier_apply(modifier=bevel.name)

def nail(x,y,z):
    b.ops.mesh.primitive_cylinder_add(vertices=8,radius=.006,depth=.004,location=(x,y,z),rotation=(math.pi/2,0,0))
    b.context.object.data.materials.append(metal)

for i in range(16):
    x=(i-7.5)*.125
    timber('Panel',(x,0,.4825),(.125,.036,.965))
    for z in (.115,.825):
        for dx in (-.032,.032): nail(x+dx,-.018,z)
        nail(x,.058,z)
for z in (.115,.825):
    timber('Rail',(0,.038,z),(2,.04,.08))
    for dx in (-.03,.03): nail(.55+dx,.118,z)
timber('Cap',(0,.02,.9825),(2,.095,.035))
timber('Post',(.55,.088,.4825),(.115,.06,.965))
timber('Brace',(.55,.355,.298),(.092,.056,math.hypot(.535,.56)),math.atan2(.535,.56))
b.context.preferences.filepaths.save_version=0
b.ops.wm.save_as_mainfile(filepath=os.path.abspath('Tools/Hockey/Section.blend'))
b.ops.object.select_all(action='SELECT')
b.ops.object.join()
obj=b.context.object
obj.name='Section'
b.ops.object.origin_set(type='ORIGIN_CURSOR')
b.ops.object.transform_apply(location=True,rotation=True,scale=True)
b.ops.export_scene.fbx(filepath=path+'/Section.fbx',bake_space_transform=True,apply_scale_options='FBX_SCALE_ALL',bake_anim=False,path_mode='STRIP')
