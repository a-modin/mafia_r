"""Build a closed, metre-scale TP asset and bake its PBR atlas for Unity.

Run: Blender -b -t 6 --python Tools/Substation/build.py
The downloaded FBX is never overwritten. Front is -Y in Blender / -Z in Unity.
"""
import bpy, bmesh, math, json, random
import numpy as np
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'Artifacts/Substation'
ASSET = ROOT / 'Assets/Driving/Models/Substation'
TEX = ASSET / 'Textures'
for p in (OUT, ASSET, TEX): p.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'
rng = random.Random(1995)
parts = []

def node(mat, kind, **values):
    n = mat.node_tree.nodes.new(kind)
    for k, v in values.items(): n.inputs[k].default_value = v
    return n

def link(mat, a, output, b, input): mat.node_tree.links.new(a.outputs[output], b.inputs[input])

def material(name, color, roughness=.8, metallic=0):
    m=bpy.data.materials.new(name);m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*color,1)
    bs.inputs['Roughness'].default_value=roughness
    bs.inputs['Metallic'].default_value=metallic
    return m,bs

brick, bs=material('Weathered silicate brick',(.53,.50,.44))
uv=node(brick,'ShaderNodeUVMap');uv.uv_map='SurfaceUV'
im=node(brick,'ShaderNodeTexImage');im.image=bpy.data.images.load(str(OUT/'source/AgedSilicateBrick.png'))
link(brick,uv,'UV',im,'Vector')
geo=node(brick,'ShaderNodeNewGeometry')
noise=node(brick,'ShaderNodeTexNoise',Scale=2.4,Detail=4.,Roughness=.72)
link(brick,geo,'Position',noise,'Vector')
sep=node(brick,'ShaderNodeSeparateXYZ');link(brick,geo,'Position',sep,'Vector')
height=node(brick,'ShaderNodeMapRange');height.inputs['From Min'].default_value=.35; height.inputs['From Max'].default_value=1.25
height.inputs['To Min'].default_value=.7;height.inputs['To Max'].default_value=0
link(brick,sep,'Z',height,'Value')
mul=node(brick,'ShaderNodeMath');mul.operation='MULTIPLY';mul.inputs[1].default_value=.32
link(brick,noise,'Fac',mul,0)
add=node(brick,'ShaderNodeMath');add.operation='ADD';link(brick,mul,0,add,0);link(brick,height,'Result',add,1)
mix=node(brick,'ShaderNodeMixRGB');mix.blend_type='MULTIPLY';mix.inputs[2].default_value=(.29,.29,.235,1)
link(brick,add,0,mix,0);link(brick,im,'Color',mix,1);link(brick,mix,'Color',bs,'Base Color')
bump=node(brick,'ShaderNodeBump',Strength=.42,Distance=.025);link(brick,im,'Color',bump,'Height');link(brick,bump,'Normal',bs,'Normal')
bs.inputs['Roughness'].default_value=.9

steel,bs=material('Old grey painted steel',(.23,.25,.25),.69,.12)
geo=node(steel,'ShaderNodeNewGeometry');noise=node(steel,'ShaderNodeTexNoise',Scale=4.,Detail=3.5,Roughness=.8);link(steel,geo,'Position',noise,'Vector')
z=node(steel,'ShaderNodeSeparateXYZ');link(steel,geo,'Position',z,'Vector')
bottom=node(steel,'ShaderNodeMapRange');bottom.inputs['From Min'].default_value=.2;bottom.inputs['From Max'].default_value=1.4
bottom.inputs['To Min'].default_value=.15;bottom.inputs['To Max'].default_value=0
link(steel,z,'Z',bottom,'Value')
rust=node(steel,'ShaderNodeMath');rust.operation='SUBTRACT';link(steel,noise,'Fac',rust,0);link(steel,bottom,'Result',rust,1)
ramp=node(steel,'ShaderNodeValToRGB')
ramp.color_ramp.elements[0].position=.18;ramp.color_ramp.elements[0].color=(.045,.021,.009,1)
ramp.color_ramp.elements[1].position=.38;ramp.color_ramp.elements[1].color=(.12,.14,.145,1)
ramp.color_ramp.elements.new(.28).color=(.13,.047,.014,1)
link(steel,rust,0,ramp,'Fac');link(steel,ramp,'Color',bs,'Base Color')
bump=node(steel,'ShaderNodeBump',Strength=.13,Distance=.003);link(steel,noise,'Fac',bump,'Height');link(steel,bump,'Normal',bs,'Normal')
concrete,bs=material('Spalled damp concrete',(.25,.255,.23),.94)
geo=node(concrete,'ShaderNodeNewGeometry');n=node(concrete,'ShaderNodeTexNoise',Scale=19.,Detail=5.)
link(concrete,geo,'Position',n,'Vector');r=node(concrete,'ShaderNodeValToRGB')
r.color_ramp.elements[0].color=(.095,.105,.09,1);r.color_ramp.elements[1].color=(.34,.34,.3,1)
link(concrete,n,'Fac',r,'Fac');link(concrete,r,'Color',bs,'Base Color')
b=node(concrete,'ShaderNodeBump',Strength=.5,Distance=.018);link(concrete,n,'Fac',b,'Height');link(concrete,b,'Normal',bs,'Normal')
roof,bs=material('Old bituminous felt',(.055,.055,.05),.95)
geo=node(roof,'ShaderNodeNewGeometry');n=node(roof,'ShaderNodeTexNoise',Scale=95.,Detail=2.)
link(roof,geo,'Position',n,'Vector');r=node(roof,'ShaderNodeValToRGB')
r.color_ramp.elements[0].color=(.024,.026,.027,1);r.color_ramp.elements[1].color=(.115,.11,.10,1)
link(roof,n,'Fac',r,'Fac');link(roof,r,'Color',bs,'Base Color')
b=node(roof,'ShaderNodeBump',Strength=.3,Distance=.004);link(roof,n,'Fac',b,'Height');link(roof,b,'Normal',bs,'Normal')
dark,_=material('Dark grille recess',(.018,.023,.023),.84,.1)
yellow,_=material('Faded hazard yellow',(.6,.40,.055),.73)
ink,_=material('Worn black paint',(.015,.019,.016),.93)
tag,_=material('Old faded charcoal scrawl',(.10,.115,.105),.98)
redtag,_=material('Old faded wine scrawl',(.19,.083,.06),.99)

def box(name, center, dims, mat, bevel=0):
    bpy.ops.mesh.primitive_cube_add(size=1,location=center)
    o=bpy.context.object;o.name=name;o.dimensions=dims
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    o.data.materials.append(mat)
    if bevel:
        m=o.modifiers.new('Small worn edge','BEVEL');m.width=bevel;m.segments=1
        bpy.ops.object.modifier_apply(modifier=m.name)
    # Physical planar UVs. Keep them separate from the baked atlas UV.
    uv=o.data.uv_layers.active;uv.name='SurfaceUV'
    for p in o.data.polygons:
        axis=max(range(3),key=lambda a:abs(p.normal[a]))
        for li in p.loop_indices:
            co=o.data.vertices[o.data.loops[li].vertex_index].co+o.location
            if axis==0: u,v=co.y/2.08,co.z/1.8
            elif axis==1:u,v=co.x/2.08,co.z/1.8
            else:u,v=co.x/2.08,co.y/1.8
            uv.data[li].uv=(u,v)
    parts.append(o);return o

# The main shell is a closed box. Door panels are separate closed shallow boxes;
# no boolean operations on the original nonmanifold generated mesh are used.
box('Masonry shell',(0,0,1.6),(6,4,2.44),brick,.009)
box('Concrete plinth',(0,0,.2),(6.025,4.025,.4),concrete,.018)
box('Roof slab',(0,0,2.85),(6.20,4.20,.13),concrete,.012)
box('Bitumen roof',(0,0,2.935),(6.16,4.16,.055),roof,.008)
for y in (-2.105,2.105):box('Zinc roof edge',(0,y,2.89),(6.24,.035,.14),steel,.004)
for x in (-3.105,3.105):box('Zinc roof edge',(x,0,2.89),(.035,4.20,.14),steel,.004)
# Low felt seams remain geometry rather than a sculpted, ragged roof outline.
for x in (-2.,-1.,0.,1.,2.):box('Felt overlap',(x,0,2.969),(.018,4.11,.006),roof,.002)

def grille(name, x, y, z, w, h, side=False, slots=5):
    # Work in front-wall coordinates and rotate to right/left wall afterwards.
    made=[]
    start=len(parts)
    box(name+' recess',(x,y,z),(w,.028,h),dark,.004)
    for sx in (-1,1):box(name+' frame',(x+sx*(w/2+.018),y-.018,z),(.034,.045,h+.07),steel,.004)
    for sz in (-1,1):box(name+' frame',(x,y-.018,z+sz*(h/2+.018)),(w+.07,.045,.034),steel,.004)
    for i in range(slots):
        a=box(name+' slat',(x,y-.025,z-h*.43+i*h*.86/(slots-1)),(w-.01,.045,h*.11),steel,.003)
        a.rotation_euler.x=math.radians(-22)
    return parts[start:]

def symbol(x,y,z, scale=.15, side=False):
    # Closed extruded triangular plaque and a simple black lightning silhouette.
    coords=[(-scale,0,-scale*.65),(scale,0,-scale*.65),(0,0,scale)]
    verts=[(x+a,y+b+dy,z+c) for dy in (0,.006) for a,b,c in coords]
    faces=[(0,2,1),(3,4,5),(0,1,4,3),(1,2,5,4),(2,0,3,5)]
    mesh=bpy.data.meshes.new('Hazard plaque');mesh.from_pydata(verts,[],faces);mesh.materials.append(yellow)
    o=bpy.data.objects.new('Electrical hazard',mesh);bpy.context.collection.objects.link(o);parts.append(o)
    bolt=[(.01,.10),(-.055,-.005),(-.009,-.005),(-.025,-.09),(.06,.027),(.012,.018)]
    v=[(x+a*scale/.15,y-.002+dy,z+c*scale/.15) for dy in (0,.002) for a,c in bolt]
    count=len(bolt);f=[tuple(range(count-1,-1,-1)),tuple(range(count,count*2))]
    f += [(i,(i+1)%count,(i+1)%count+count,i+count) for i in range(count)]
    m=bpy.data.meshes.new('Lightning');m.from_pydata(v,[],f);m.materials.append(ink)
    o=bpy.data.objects.new('Lightning',m);bpy.context.collection.objects.link(o);parts.append(o)

for cx in (-1.48,1.48):
    box('Door steel surround',(cx,-2.027,1.37),(2.53,.07,2.45),steel,.007)
    for s in (-1,1):
        x=cx+s*.599
        box('Closed door leaf',(x,-2.075,1.35),(1.183,.055,2.32),steel,.006)
        grille('Door ventilation',x,-2.111,.64,.35,.25,slots=4)
        for z in (.48,1.37,2.22):box('Door hinge',(cx+s*1.18,-2.127,z),(.04,.055,.105),steel,.006)
    box('Door latch',(cx,-2.135,1.25),(.27,.045,.033),steel,.005)
    box('Padlock',(cx+.04,-2.16,1.18),(.055,.03,.065),steel,.005)
    symbol(cx+.38,-2.115,1.79)
    box('Concrete door lintel',(cx,-2.025,2.64),(2.65,.14,.13),concrete,.01)

# The right service door is built in front coordinates then rotated about origin.
start=len(parts)
box('Service door surround',(-1.00,-3.025,1.28),(1.02,.06,2.29),steel,.007)
box('Service door',(-1.0,-3.07,1.27),(.93,.055,2.16),steel,.006)
box('Service handle',(-1.28,-3.115,1.20),(.14,.04,.025),steel,.004)
symbol(-1.,-3.11,1.76,.13)
for z in (.45,1.28,2.08):box('Service hinge',(-.56,-3.12,z),(.035,.045,.09),steel,.005)
grille('High right ventilation',1.0,-3.025,2.17,1.25,.55,slots=6)
for o in parts[start:]:
    # (x,y) -> (-y,x): front plane becomes +X wall, front end remains -Y.
    o.location=Vector((-o.location.y,o.location.x,o.location.z))
    o.rotation_euler.z += math.pi/2
start=len(parts)
grille('High left ventilation',0,-3.025,2.17,1.3,.55,slots=6)
for o in parts[start:]:
    o.location=Vector((o.location.y,-o.location.x,o.location.z));o.rotation_euler.z-=math.pi/2

# A small number plate remains attached to the front central pier.
box('Number plate',(0,-2.045,2.35),(.33,.024,.145),dark,.006)

# Unreadable old hand-scrawled marks: thin faded strokes, limited to side/rear.
# Curves are geometric paint films, converted and baked into the main atlas.
def scrawl(name, side, center, width, height, mat):
    for stroke in range(7):
        cu=bpy.data.curves.new(name,'CURVE');cu.dimensions='3D';cu.resolution_u=1
        cu.bevel_depth=.007;cu.bevel_resolution=0;cu.resolution_u=1;cu.use_fill_caps=True
        sp=cu.splines.new('POLY');sp.points.add(6)
        phase=rng.uniform(0,6.28)
        for k,p in enumerate(sp.points):
            a=(stroke/7-.5)*width+math.sin(k*1.9+phase)*width*.12
            h=center[1]+height*(k/6-.5)+math.sin(k*2.3+phase)*.04
            if side=='back':co=(center[0]+a,2.012,h,1)
            else:co=(-3.012,center[0]+a,h,1)
            p.co=co
        ob=bpy.data.objects.new(name,cu);bpy.context.collection.objects.link(ob);ob.data.materials.append(mat)
        bpy.context.view_layer.objects.active=ob;ob.select_set(True)
        bpy.ops.object.convert(target='MESH');ob=bpy.context.object
        # Blender's curve end caps use coincident but separate ring vertices.
        bm=bmesh.new();bm.from_mesh(ob.data)
        bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.00001)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(ob.data);bm.free();parts.append(ob)
        ob.select_set(False)
scrawl('Faded rear scrawl','back',(-.8,1.32),1.9,.50,tag)
scrawl('Faded side scrawl','left',(.3,1.15),1.05,.33,redtag)

# Assign the original physical UVs for primitives without them, then join. Every
# visible component is closed, including the little painted strokes.
for o in parts:
    if not o.data.uv_layers: o.data.uv_layers.new(name='SurfaceUV')
bpy.ops.object.select_all(action='DESELECT')
for o in parts:o.select_set(True)
bpy.context.view_layer.objects.active=parts[0]
bpy.ops.object.join();body=bpy.context.object;body.name='Substation'
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
bm=bmesh.new();bm.from_mesh(body.data)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
bm.to_mesh(body.data);bm.free()
for p in body.data.polygons:p.use_smooth=False
bm=bmesh.new();bm.from_mesh(body.data)
early=dict(boundary_edges=sum(e.is_boundary for e in bm.edges),nonmanifold_edges=sum(len(e.link_faces)>2 for e in bm.edges))
bm.free();print('PRE_BAKE_TOPOLOGY',early,flush=True)
assert early['boundary_edges']==0 and early['nonmanifold_edges']==0,early

# Baking atlas; source materials explicitly address SurfaceUV.
atlas=body.data.uv_layers.new(name='UVMap');body.data.uv_layers.active=atlas
body.data.uv_layers.active_index=len(body.data.uv_layers)-1
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66),island_margin=.007)
bpy.ops.object.mode_set(mode='OBJECT')
atlas.active_render=True
scene.render.engine='CYCLES';scene.cycles.samples=4
scene.render.bake.margin=8;scene.render.bake.use_clear=True
materials=list(body.data.materials)
targets={}
for channel in ('BaseColor','Normal','MetallicSmoothness'):
    image=bpy.data.images.new('TP_'+channel,width=2048,height=2048,alpha=True)
    if channel!='BaseColor':image.colorspace_settings.name='Non-Color'
    targets[channel]=image

def bake_channel(channel, socket=None):
    image=targets[channel]
    changes=[]
    for mat in materials:
        tree=mat.node_tree;bs=tree.nodes.get('Principled BSDF');out=next(n for n in tree.nodes if n.type=='OUTPUT_MATERIAL')
        tex=tree.nodes.new('ShaderNodeTexImage');tex.image=image;tree.nodes.active=tex
        if socket:
            emission=tree.nodes.new('ShaderNodeEmission')
            inp=bs.inputs[socket]
            if inp.is_linked:tree.links.new(inp.links[0].from_socket,emission.inputs['Color'])
            else:
                v=inp.default_value
                emission.inputs['Color'].default_value=tuple(v) if hasattr(v,'__len__') else (v,v,v,1)
            tree.links.new(emission.outputs[0],out.inputs['Surface']);changes.append((tree,bs,out,emission,tex))
        else:changes.append((tree,bs,out,None,tex))
    bpy.ops.object.bake(type='EMIT' if socket else 'NORMAL')
    for tree,bs,out,e,t in changes:
        if e:tree.links.new(bs.outputs[0],out.inputs['Surface']);tree.nodes.remove(e)
        tree.nodes.remove(t)
    return image

bake_channel('BaseColor','Base Color')
bake_channel('Normal')
# Unity Standard packs metallic into R and smoothness into A.
bake_channel('MetallicSmoothness','Metallic')
metal=np.array(targets['MetallicSmoothness'].pixels[:],dtype=np.float32).reshape(-1,4)
tmp=bpy.data.images.new('roughness',width=2048,height=2048,alpha=True);tmp.colorspace_settings.name='Non-Color'
targets['Roughness']=tmp;bake_channel('Roughness','Roughness')
rough=np.array(tmp.pixels[:],dtype=np.float32).reshape(-1,4)
metal[:,1:3]=0;metal[:,3]=1-rough[:,0]
targets['MetallicSmoothness'].pixels.foreach_set(metal.ravel())
for channel in ('BaseColor','Normal','MetallicSmoothness'):
    image=targets[channel];image.filepath_raw=str(TEX/('TP_'+channel+'.png'));image.file_format='PNG';image.save()

# Consolidate to one runtime material, keeping the unused source UV only in blend.
final,bs=material('Substation PBR atlas',(1,1,1),.8)
for channel,socket in [('BaseColor','Base Color'),('MetallicSmoothness','Metallic')]:
    n=node(final,'ShaderNodeTexImage');n.image=targets[channel]
    link(final,n,'Color',bs,socket)
normal=node(final,'ShaderNodeTexImage');normal.image=targets['Normal']
nm=node(final,'ShaderNodeNormalMap');link(final,normal,'Color',nm,'Color');link(final,nm,'Normal',bs,'Normal')
ms=node(final,'ShaderNodeTexImage');ms.image=targets['MetallicSmoothness']
inv=node(final,'ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1
link(final,ms,'Alpha',inv,1);link(final,inv,0,bs,'Roughness')
for p in body.data.polygons:p.material_index=0
body.data.materials.clear();body.data.materials.append(final)
# Converted curves can contribute an empty UVMap. Unity uses the first UV set,
# not Blender's active-render set, so retain ONLY the actual baked atlas.
atlas_name=atlas.name
for name in [layer.name for layer in body.data.uv_layers]:
    if name!=atlas_name:body.data.uv_layers.remove(body.data.uv_layers[name])
body.data.uv_layers[0].name='UVMap'
body.data.uv_layers.active_index=0;body.data.uv_layers[0].active_render=True

# Dedicated subdivided roof for existing CourtyardPropSnow. Hidden in Unity.
verts=[];faces=[];nx,ny=30,20
for j in range(ny+1):
    for i in range(nx+1):verts.append((-3.065+6.13*i/nx,-2.065+4.13*j/ny,2.979))
for j in range(ny):
    for i in range(nx):
        a=j*(nx+1)+i;faces.append((a,a+1,a+nx+2,a+nx+1))
m=bpy.data.meshes.new('SnowSurface');m.from_pydata(verts,[],faces);m.update()
snow=bpy.data.objects.new('SnowSurface',m);bpy.context.collection.objects.link(snow)
snow.hide_render=True

# Closed shell audit is independent of UV seams. Do not weld touching components.
bm=bmesh.new();bm.from_mesh(body.data)
body.data.calc_loop_triangles()
audit=dict(vertices=len(body.data.vertices),triangles=len(body.data.loop_triangles),boundary_edges=sum(e.is_boundary for e in bm.edges),nonmanifold_edges=sum(len(e.link_faces)>2 for e in bm.edges),degenerate_faces=sum(f.calc_area()<1e-10 for f in bm.faces),inconsistent_edges=sum(e.is_manifold and not e.is_contiguous for e in bm.edges),dimensions=list(body.dimensions),materials=len(body.data.materials),roof_snow_vertices=len(verts),roof_snow_height=2.979)
bm.free()
assert audit['boundary_edges']==0,audit
assert audit['nonmanifold_edges']==0,audit
assert audit['degenerate_faces']==0,audit
assert audit['inconsistent_edges']==0,audit
assert audit['triangles']<10000,audit
(OUT/'geometry-checks.json').write_text(json.dumps(audit,indent=2));print('GEOMETRY_CHECKS',json.dumps(audit),flush=True)

bpy.ops.object.select_all(action='DESELECT');body.select_set(True);snow.select_set(True)
bpy.context.view_layer.objects.active=body
bpy.ops.export_scene.fbx(filepath=str(ASSET/'Substation.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,add_leaf_bones=False,path_mode='RELATIVE')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Substation.blend'))

# Preview the actual baked runtime textures, not the richer source materials.
scene.world=bpy.data.worlds.new('World');scene.world.use_nodes=True
scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.6,.65,.72,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value=.7
scene.cycles.samples=32
scene.render.resolution_x=1400;scene.render.resolution_y=1000;scene.render.resolution_percentage=100
scene.view_settings.view_transform='AgX'
bpy.ops.object.light_add(type='AREA',location=(2,-6,9));bpy.context.object.data.energy=1800;bpy.context.object.data.size=7
bpy.ops.object.camera_add();cam=bpy.context.object;scene.camera=cam;cam.data.type='ORTHO';cam.data.ortho_scale=8.8
for name,p in [('front',(8,-11,6.5)),('rear',(-8,11,5.5))]:
    cam.location=p;cam.rotation_euler=(Vector((0,0,1.3))-cam.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(OUT/(name+'.png'));bpy.ops.render.render(write_still=True)
