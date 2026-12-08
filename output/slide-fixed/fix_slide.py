import bpy,bmesh,json,os,math
from mathutils import Vector
ROOT=os.path.dirname(os.path.abspath(__file__))
bpy.ops.wm.open_mainfile(filepath=ROOT+'/source.blend')
o=next(o for o in bpy.context.scene.objects if o.type=='MESH')
bpy.context.view_layer.objects.active=o;o.select_set(True)
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
groups=json.load(open(ROOT+'/components.json'))
# Remove original ladder rails, plate steps, and disconnected foot remnants.
remove=[5,6,13,14,16,17,18,19,21,25]
bm=bmesh.new();bm.from_mesh(o.data);bm.verts.ensure_lookup_table()
bmesh.ops.delete(bm,geom=[bm.verts[i] for gi in remove for i in groups[gi]['ids']],context='VERTS')
bm.to_mesh(o.data);bm.free();o.name='Slide_body'
# Rebuild unambiguously simple ladder from eight low-poly cylinders.
parts=[o]
def tube(name,a,b,r):
 d=Vector(b)-Vector(a);bpy.ops.mesh.primitive_cylinder_add(vertices=8,radius=r,depth=d.length, end_fill_type='NGON',location=(Vector(a)+Vector(b))/2)
 ob=bpy.context.object;ob.name=name;ob.rotation_euler=d.to_track_quat('Z','Y').to_euler();parts.append(ob);return ob
for x in [-.107,.107]:tube('Ladder_rail', (x,.48,.008),(x,.254,.48),.010)
for i in range(6):
 t=.13+i*.145;y=.48+(.254-.48)*t;z=.008+(.48-.008)*t
 tube('Ladder_rung_%02d'%(i+1),(-.107,y,z),(.107,y,z),.008)
bpy.ops.object.select_all(action='DESELECT')
for ob in parts:ob.select_set(True)
bpy.context.view_layer.objects.active=o;bpy.ops.object.join();bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
# Preserve the imported scale and silhouette.
o.data.materials.clear()
def mat(name,paint):
 m=bpy.data.materials.new(name);m.use_nodes=True;n=m.node_tree.nodes;n.clear();l=m.node_tree.links
 out=n.new('ShaderNodeOutputMaterial');bs=n.new('ShaderNodeBsdfPrincipled');l.new(bs.outputs['BSDF'],out.inputs['Surface'])
 geo=n.new('ShaderNodeNewGeometry');noise=n.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=19;noise.inputs['Detail'].default_value=2.1;noise.inputs['Roughness'].default_value=.72;l.new(geo.outputs['Position'],noise.inputs['Vector'])
 ramp=n.new('ShaderNodeValToRGB');r=ramp.color_ramp;r.elements.remove(r.elements[1]);
 for idx,(p,c) in enumerate([(0,(.065,.033,.017,1)),(.36,(.15,.065,.027,1)),(.46,(.27,.13,.062,1)),(.50,(*paint,1)),(1,(*[v*1.2 for v in paint],1))]):
  e=r.elements[0] if idx==0 else r.elements.new(p);e.position=p;e.color=c
 l.new(noise.outputs['Fac'],ramp.inputs[0]);l.new(ramp.outputs['Color'],bs.inputs['Base Color'])
 metal=n.new('ShaderNodeMapRange');metal.inputs['From Min'].default_value=.43;metal.inputs['From Max'].default_value=.53;metal.inputs['To Min'].default_value=.08;metal.inputs['To Max'].default_value=.72;l.new(noise.outputs['Fac'],metal.inputs['Value']);l.new(metal.outputs[0],bs.inputs['Metallic'])
 rough=n.new('ShaderNodeMapRange');rough.inputs['From Min'].default_value=.35;rough.inputs['From Max'].default_value=.62;rough.inputs['To Min'].default_value=.87;rough.inputs['To Max'].default_value=.48;l.new(noise.outputs['Fac'],rough.inputs[0]);l.new(rough.outputs[0],bs.inputs['Roughness'])
 return m,bs,out,{'BaseColor':ramp.outputs['Color'],'Metallic':metal.outputs[0],'Roughness':rough.outputs[0]}
materials=[mat('Weathered_blue_grey_metal',(.24,.32,.34)),mat('Oxidized_steel_frame',(.105,.12,.115))]
for m,_,_,_ in materials:o.data.materials.append(m)
for p in o.data.polygons:
 c=p.center
 # Main chute and top landing comprise the first connected source component.
 p.material_index=0 if p.index < sum(1 for q in o.data.polygons if False) else 1
# Identify the main shell through mesh connectivity, leaving tubes dark.
adj=[set() for v in o.data.vertices]
for e in o.data.edges:
 a,b=e.vertices;adj[a].add(b);adj[b].add(a)
seen={0};stack=[0]
while stack:
 for j in adj[stack.pop()]:
  if j not in seen:seen.add(j);stack.append(j)
for p in o.data.polygons:p.material_index=0 if p.vertices[0] in seen else 1;p.use_smooth=False
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.normals_make_consistent(inside=False);bpy.ops.uv.smart_project(angle_limit=math.radians(65),island_margin=.012);bpy.ops.object.mode_set(mode='OBJECT')
s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.samples=1;s.render.bake.margin=12
os.makedirs(ROOT+'/textures',exist_ok=True)
images={}
for channel in ['BaseColor','Metallic','Roughness']:
 im=bpy.data.images.new('Slide_'+channel,width=2048,height=2048,alpha=False);im.colorspace_settings.name='sRGB' if channel=='BaseColor' else 'Non-Color'
 for m,bs,out,signals in materials:
  n=m.node_tree.nodes;l=m.node_tree.links
  target=n.new('ShaderNodeTexImage');target.image=im;n.active=target
  em=n.new('ShaderNodeEmission');l.new(signals[channel],em.inputs['Color']);l.new(em.outputs[0],out.inputs['Surface'])
 bpy.ops.object.bake(type='EMIT')
 im.filepath_raw=ROOT+'/textures/Slide_'+channel+'.png';im.file_format='PNG';im.save();images[channel]=im
# Use only portable baked texture maps in the final material.
m=bpy.data.materials.new('Slide_PBR_Baked');m.use_nodes=True;n=m.node_tree.nodes;bs=n.get('Principled BSDF')
for channel,socket in [('BaseColor','Base Color'),('Metallic','Metallic'),('Roughness','Roughness')]:
 t=n.new('ShaderNodeTexImage');t.image=images[channel];m.node_tree.links.new(t.outputs['Color'],bs.inputs[socket]);t.label=channel
for p in o.data.polygons:p.material_index=0
o.data.materials.clear();o.data.materials.append(m);o.name='Playground_Slide_Fixed'
for im in images.values():im.pack()
bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
bpy.ops.export_scene.fbx(filepath=ROOT+'/Playground_Slide_Fixed.fbx',use_selection=True,object_types={'MESH'},path_mode='COPY',embed_textures=True,add_leaf_bones=False,axis_forward='-Z',axis_up='Y')
bpy.ops.export_scene.gltf(filepath=ROOT+'/Playground_Slide_Fixed.glb',export_format='GLB',use_selection=True)
def aim(ob,p):ob.rotation_euler=(Vector(p)-ob.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(1.45,-1.65,1));cam=bpy.context.object;aim(cam,(0,0,.32));cam.data.type='ORTHO';cam.data.ortho_scale=1.26;s.camera=cam
s.world=bpy.data.worlds.new('Studio');s.world.use_nodes=True;s.world.node_tree.nodes.get('Background').inputs[0].default_value=(.8,.8,.8,1);s.world.node_tree.nodes.get('Background').inputs[1].default_value=.7
for loc,power,size in [((1,-1,3),100,2),((-2,1,2),80,2)]:
 bpy.ops.object.light_add(type='AREA',location=loc);l=bpy.context.object;l.data.energy=power;l.data.size=size;aim(l,(0,0,.2))
s.cycles.samples=40;s.render.resolution_x=1200;s.render.resolution_y=1200;s.render.resolution_percentage=100;s.render.image_settings.file_format='PNG';s.render.filepath=ROOT+'/preview.png'
s.view_settings.view_transform='AgX'
bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
for area in bpy.context.screen.areas:
 if area.type=='VIEW_3D':
  area.spaces.active.region_3d.view_distance=1.5;area.spaces.active.region_3d.view_location=(0,0,.32);area.spaces.active.shading.type='MATERIAL'
bpy.ops.wm.save_as_mainfile(filepath=ROOT+'/Playground_Slide_Fixed.blend');bpy.ops.render.render(write_still=True)
print('FINAL',len(o.data.vertices),'vertices',sum(len(p.vertices)-2 for p in o.data.polygons),'triangles','8 ladder tubes','3 baked 2048 maps')
