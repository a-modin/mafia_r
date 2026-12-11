import bpy, math, random, os, json, shutil
from mathutils import Vector
random.seed(47)
ROOT='/Users/andrey/projects/unity test/output/dumpster'
os.makedirs(ROOT+'/Textures',exist_ok=True)
bpy.ops.wm.open_mainfile(filepath='/private/tmp/dumpster-inspect/source.blend')
# Three disconnected containers were combined in the source FBX. Preserve every
# component to the left of the gap between the large container and the two copies.
keep=[]
for o in list(bpy.data.objects):
 if o.type!='MESH': bpy.data.objects.remove(o,do_unlink=True);continue
 x=sum((o.matrix_world@v.co).x for v in o.data.vertices)/len(o.data.vertices)
 if x>0.17: bpy.data.objects.remove(o,do_unlink=True)
 else: keep.append(o)
u=Vector((0.931,-0.365,0));v=Vector((0.365,0.931,0));center=Vector((-0.174,-0.044,0.0293112));scale=1.2/(0.56766-center.z)
for o in keep:
 for p in o.data.vertices:
  q=o.matrix_world@p.co-center;p.co=(q.dot(u)*scale,q.dot(v)*scale,q.z*scale)
 o.matrix_world.identity()
bpy.ops.object.select_all(action='DESELECT')
for o in keep:o.select_set(True)
bpy.context.view_layer.objects.active=keep[0];bpy.ops.object.join();container=bpy.context.object;container.name='Dumpster_Main'
for im in bpy.data.images:
 if im.source=='FILE':
  dest=ROOT+'/Textures/Dumpster_BaseColor.jpg'
  shutil.copy2('/private/tmp/dumpster-inspect/1e9aaece-e371-42b3-ba33-db02609a116f.fbm/1e9aaece-e371-42b3-ba33-db02609a116f_basecolor.jpg',dest)
  im.filepath=dest
  im.reload()
for m in container.data.materials:
 if m and m.use_nodes:
  bs=m.node_tree.nodes.get('Principled BSDF')
  if bs:bs.inputs['Roughness'].default_value=.86
trash=[]
def material(name,color,rough=.8,variation=.15):
 m=bpy.data.materials.new(name);m.use_nodes=True;n=m.node_tree.nodes;l=m.node_tree.links;bs=n.get('Principled BSDF');bs.inputs['Roughness'].default_value=rough
 tex=n.new('ShaderNodeTexNoise');tex.inputs['Scale'].default_value=65;tex.inputs['Detail'].default_value=3
 ramp=n.new('ShaderNodeValToRGB');ramp.color_ramp.elements[0].color=tuple(c*(1-variation) for c in color)+(1,);ramp.color_ramp.elements[1].color=tuple(min(1,c*(1+variation)) for c in color)+(1,)
 l.new(tex.outputs['Fac'],ramp.inputs[0]);l.new(ramp.outputs['Color'],bs.inputs['Base Color'])
 bump=n.new('ShaderNodeBump');bump.inputs['Strength'].default_value=.16;bump.inputs['Distance'].default_value=.007;l.new(tex.outputs['Fac'],bump.inputs['Height']);l.new(bump.outputs['Normal'],bs.inputs['Normal'])
 return m
card=material('Weathered corrugated cardboard',(.34,.23,.12),.92,.33)
cardlight=material('Torn pale cardboard',(.49,.37,.21),.95,.2)
paper=material('Dirty off-white paper',(.70,.67,.56),.93,.2)
white=material('White packaging',(.82,.81,.74),.82,.10)
black=material('Black plastic sacks',(.024,.028,.021),.39,.45)
green=material('Faded green plastic',(.25,.32,.20),.5,.25)
cream=material('Beige carrier bags',(.55,.49,.36),.5,.25)
red=material('Faded packaging scraps',(.26,.09,.06),.78,.2)
news=material('Old newspaper',(.52,.50,.42),.93,.2)
# Newsprint lines are baked into the color atlas with the other materials.
n=news.node_tree.nodes;l=news.node_tree.links;bs=n.get('Principled BSDF');wave=n.new('ShaderNodeTexWave');wave.bands_direction='Y';wave.inputs['Scale'].default_value=85;wave.inputs['Distortion'].default_value=1.4
r=n.new('ShaderNodeValToRGB');r.color_ramp.elements[0].position=.42;r.color_ramp.elements[0].color=(.14,.13,.10,1);r.color_ramp.elements[1].position=.58;r.color_ramp.elements[1].color=(.65,.62,.51,1);l.new(wave.outputs['Color'],r.inputs[0]);l.new(r.outputs[0],bs.inputs['Base Color'])
def mesh(name,verts,faces,mat):
 me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.update();o=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(o);o.data.materials.append(mat);trash.append(o);return o
def sheet(name,loc,w,h,mat,rot=(0,0,0),crumple=.022,n=5):
 verts=[]
 for j in range(n+1):
  for i in range(n+1):
   verts.append(((i/n-.5)*w,(j/n-.5)*h,random.uniform(-crumple,crumple)))
 faces=[(j*(n+1)+i,j*(n+1)+i+1,(j+1)*(n+1)+i+1,(j+1)*(n+1)+i) for j in range(n) for i in range(n)]
 o=mesh(name,verts,faces,mat);o.location=loc;o.rotation_euler=rot
 sol=o.modifiers.new('Paper thickness','SOLIDIFY');sol.thickness=.0015
 bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=sol.name)
 return o
def sack(loc,size,mat):
 # Uneven radial rings produce folded plastic with a tied, pinched top.
 rings=[(-.52,.16),(-.43,.75),(-.22,1.0),(.05,.96),(.27,.74),(.43,.17),(.48,.10),(.55,.24)]
 verts=[];N=20
 for j,(z,r) in enumerate(rings):
  for k in range(N):
   a=2*math.pi*k/N;rr=r*random.uniform(.86,1.13)*(1+.09*math.sin(k*7+j));verts.append((math.cos(a)*rr*size[0]/2,math.sin(a)*rr*size[1]/2,z*size[2]+random.uniform(-.012,.012)))
 faces=[]
 for j in range(len(rings)-1):
  for k in range(N):faces.append((j*N+k,j*N+(k+1)%N,(j+1)*N+(k+1)%N,(j+1)*N+k))
 faces.extend([tuple(range(N-1,-1,-1)),tuple((len(rings)-1)*N+k for k in range(N))])
 o=mesh('Tied crumpled rubbish sack',verts,faces,mat);o.location=loc;o.rotation_euler=(random.uniform(-.4,.4),random.uniform(-.3,.3),random.uniform(0,6.28))
 for p in o.data.polygons:p.use_smooth=True
 return o
def box(loc,w,d,h,angle):
 # Open cardboard box with bent upper flaps, rather than a solid cube.
 verts=[(-w/2,-d/2,0),(w/2,-d/2,0),(w/2,d/2,0),(-w/2,d/2,0),(-w/2,-d/2,h),(w/2,-d/2,h),(w/2,d/2,h),(-w/2,d/2,h)]
 o=mesh('Discarded open cardboard box',verts,[(0,3,2,1),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],card);o.location=loc;o.rotation_euler=(.14,-.12,angle)
 for side in [-1,1]:
  flap=mesh('Bent torn box flap',[(-w/2,side*d/2,h),(w/2,side*d/2,h),(w*.48,side*(d/2+.13),h+random.uniform(-.07,.1)),(-w*.48,side*(d/2+.14),h+.03)],[(0,1,2,3)],cardlight);flap.location=loc;flap.rotation_euler=o.rotation_euler
 return o
# Recessed sacks fill the opening, leaving the metal lip exposed.
for x,y,z,s in [(-.27,-.24,.94,.39),(.14,-.24,.96,.40),(-.26,.14,1.01,.40),(.19,.17,1.02,.40),(0,0,1.13,.36)]:sack((x,y,z),(s,s*.85,s*.8),random.choice([black,cream,green]))
for i in range(24):
 x=random.uniform(-.36,.36);y=random.uniform(-.35,.35);z=1.12+.09*(1-max(abs(x),abs(y))/.4)+random.uniform(-.03,.05)
 sheet('Crumpled loose paper',(x,y,z),random.uniform(.12,.29),random.uniform(.10,.24),random.choice([paper,paper,news,white,cardlight]),(random.uniform(-.7,.7),random.uniform(-.7,.7),random.uniform(0,6.28)),.026,4)
box((-.18,.17,1.19),.34,.24,.18,-.4)
box((.22,-.04,1.15),.25,.20,.15,.9)
# Large flattened cardboard pieces and light plastic reproduce the silhouette in the photo.
sheet('Large bent cardboard',(-.22,-.20,1.29),.43,.28,cardlight,(.2,-.3,-.3),.025,3)
sheet('Raised torn carton',(.09,.22,1.38),.30,.20,card,(-.6,.8,.25),.025,3)
for loc,size,mat in [((.25,.23,1.30),(.24,.22,.29),cream),((-.30,.01,1.30),(.19,.25,.23),green),((.02,-.20,1.29),(.23,.20,.24),white)]:sack(loc,size,mat)
for i in range(12):
 sheet('Small packaging scrap',(random.uniform(-.35,.35),random.uniform(-.33,.33),random.uniform(1.23,1.38)),random.uniform(.07,.14),random.uniform(.07,.14),random.choice([paper,white,green,red,news]),(random.uniform(-1,1),random.uniform(-1,1),random.uniform(0,6)),.023,3)
# Join garbage separately, keeping the original dumpster UVs and texture intact.
bpy.ops.object.select_all(action='DESELECT')
for o in trash:o.select_set(True)
bpy.context.view_layer.objects.active=trash[0];bpy.ops.object.convert(target='MESH');bpy.ops.object.join();garbage=bpy.context.object;garbage.name='Garbage_Cardboard_Paper_Bags'
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(island_margin=.012);bpy.ops.object.mode_set(mode='OBJECT')
sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.device='CPU';sc.cycles.samples=1
atlas=bpy.data.images.new('Garbage_BaseColor',width=2048,height=2048)
for mat in garbage.data.materials:
 tex=mat.node_tree.nodes.new('ShaderNodeTexImage');tex.image=atlas;mat.node_tree.nodes.active=tex
sc.render.bake.use_pass_direct=False;sc.render.bake.use_pass_indirect=False;sc.render.bake.use_pass_color=True;sc.render.bake.margin=12
bpy.ops.object.bake(type='DIFFUSE');atlas.filepath_raw=ROOT+'/Textures/Garbage_BaseColor.png';atlas.file_format='PNG';atlas.save()
baked=bpy.data.materials.new('Garbage_Atlas');baked.use_nodes=True;n=baked.node_tree.nodes;bs=n.get('Principled BSDF');bs.inputs['Roughness'].default_value=.78;tex=n.new('ShaderNodeTexImage');tex.image=atlas;baked.node_tree.links.new(tex.outputs['Color'],bs.inputs['Base Color'])
garbage.data.materials.clear();garbage.data.materials.append(baked)
for p in garbage.data.polygons:p.material_index=0
# Root on the ground, meters, Y-up export for Unity.
bpy.ops.object.empty_add(type='PLAIN_AXES',location=(0,0,0));root=bpy.context.object;root.name='Dumpster_With_Garbage';container.parent=root;garbage.parent=root
bpy.ops.object.select_all(action='DESELECT')
for o in [root,container,garbage]:o.select_set(True)
bpy.context.view_layer.objects.active=container
bpy.ops.export_scene.fbx(filepath=ROOT+'/Dumpster_With_Garbage.fbx',use_selection=True,object_types={'EMPTY','MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,mesh_smooth_type='FACE',path_mode='COPY',embed_textures=True,add_leaf_bones=False)
# Studio preview, excluded from the FBX.
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.008));floor=bpy.context.object;floor.name='Preview_Ground';floor.data.materials.append(material('Studio ground',(.24,.25,.24),.9,.02))
sc.world.use_nodes=True;sc.world.node_tree.nodes.get('Background').inputs[0].default_value=(.45,.45,.45,1);sc.world.node_tree.nodes.get('Background').inputs[1].default_value=.5
bpy.ops.object.camera_add(location=(2.7,-3.6,2.65));cam=bpy.context.object;cam.rotation_euler=(Vector((0,0,.77))-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.type='ORTHO';cam.data.ortho_scale=2.18;sc.camera=cam
for loc,power,size in [((-2,-3,5),500,4),((3,1,4),350,3)]:
 bpy.ops.object.light_add(type='AREA',location=loc);l=bpy.context.object;l.data.energy=power;l.data.shape='DISK';l.data.size=size;l.rotation_euler=(Vector((0,0,.8))-l.location).to_track_quat('-Z','Y').to_euler()
sc.cycles.samples=48;sc.cycles.use_denoising=True;sc.render.resolution_x=1200;sc.render.resolution_y=1200;sc.render.resolution_percentage=100
sc.render.filepath=ROOT+'/Preview.png'
for im in [atlas]:im.pack()
for im in bpy.data.images:
 if im.source=='FILE' and im.has_data:im.pack()
bpy.ops.wm.save_as_mainfile(filepath=ROOT+'/Dumpster_With_Garbage.blend')
bpy.ops.render.render(write_still=True)
print('FINAL_STATS',json.dumps({'container_vertices':len(container.data.vertices),'garbage_vertices':len(garbage.data.vertices),'triangles':sum(len(p.vertices)-2 for o in [container,garbage] for p in o.data.polygons),'container_dimensions':list(container.dimensions),'garbage_dimensions':list(garbage.dimensions)}))
