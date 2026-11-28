"""Build snowy birches from official Sapling white_birch, preserve curves and export game LODs."""
import bpy, sys, ast, math, random, json
import numpy as np
from pathlib import Path
from mathutils import Vector
from mathutils.geometry import interpolate_bezier
ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Artifacts/WinterBirch'; ASSET=ROOT/'Assets/Driving/Models/WinterBirch'
OUT.mkdir(parents=True,exist_ok=True); ASSET.mkdir(parents=True,exist_ok=True)
sys.path.insert(0,str(Path(__file__).parent/'vendor'))
import sapling_tree_gen
sapling_tree_gen.register()
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
for block in list(bpy.data.materials):bpy.data.materials.remove(block)

def material(name,color,roughness=.9):
 m=bpy.data.materials.new(name);m.diffuse_color=(*color,1);m.use_nodes=True
 bs=m.node_tree.nodes['Principled BSDF'];bs.inputs['Base Color'].default_value=(*color,1);bs.inputs['Roughness'].default_value=roughness
 return m
# Authored tileable bark: horizontal charcoal scars and fine papery lenticels.
rng=np.random.default_rng(8106);N=1024
y,x=np.mgrid[0:N,0:N];grain=rng.random((N,N))
value=.79+.035*np.sin(y*.15)+.04*(grain-.5)
tex=np.stack((value*.98,value*.97,value*.9,np.ones_like(value)),axis=-1)
for i in range(115):
 cx,cy=rng.uniform(0,N,2);rx=rng.uniform(8,80) if i<30 else rng.uniform(3,28);ry=rng.uniform(3,23) if i<30 else rng.uniform(.6,2.3)
 dx=(x-cx+N/2)%N-N/2;dy=(y-cy+N/2)%N-N/2
 mask=(dx/rx)**2+(dy/ry)**2 < 1+.17*np.sin(dx*.35)+.15*np.sin(dy*.6)
 c=rng.uniform(.05,.16);tex[mask,:3]=(c*.85,c*.87,c*.8)
img=bpy.data.images.new('BirchBark',width=N,height=N,alpha=False);img.pixels.foreach_set(tex.astype(np.float32).ravel());img.filepath_raw=str(ASSET/'BirchBark.png');img.file_format='PNG';img.save()
bark=material('Birch Bark',(.8,.79,.71));nodes=bark.node_tree.nodes
im=nodes.new('ShaderNodeTexImage');im.image=img;bark.node_tree.links.new(im.outputs['Color'],nodes['Principled BSDF'].inputs['Base Color'])
noise=nodes.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=85;noise.inputs['Detail'].default_value=2
bump=nodes.new('ShaderNodeBump');bump.inputs['Strength'].default_value=.12;bump.inputs['Distance'].default_value=.025
bark.node_tree.links.new(noise.outputs['Fac'],bump.inputs['Height']);bark.node_tree.links.new(bump.outputs['Normal'],nodes['Principled BSDF'].inputs['Normal'])
twig=material('Birch Twigs',(.13,.105,.085));snow=material('Branch Snow',(.88,.93,.98))
source_collection=bpy.data.collections.new('Editable Sapling sources - hidden');bpy.context.scene.collection.children.link(source_collection)
source_collection.hide_render=True
preset=ast.literal_eval(''.join(line for line in (Path(__file__).parent/'vendor/sapling_tree_gen/presets/white_birch.py').read_text().splitlines() if line and not line.startswith('#')))
settings=dict(preset)
settings.update(showLeaves=False,levels=4,scale=8.7,scaleV=.25,ratio=.025,baseSize=.27,baseSplits=1,splitHeight=.38,
 branches=(0,27,11,5),segSplits=(.035,.045,0,0),curveRes=(9,7,4,3),length=(1,.43,.41,.46),
 lengthV=(.04,.16,.22,.16),downAngle=(90,57,53,48),downAngleV=(0,18,20,20),
 curve=(0,-38,-38,-30),curveV=(55,65,65,45),attractUp=(0,-.9,-1.1,-1.3),minRadius=.0015,
 bevelRes=1,resU=2,useArm=False,armAnim=False,leafAnim=False,makeMesh=False,prune=False,do_update=True)

def sampled(spline,steps):
 points=spline.bezier_points; out=[]
 for a,b in zip(points,points[1:]):
  positions=interpolate_bezier(a.co,a.handle_right,b.handle_left,b.co,steps+1)
  for j,p in enumerate(positions[:-1]):out.append((p,a.radius+(b.radius-a.radius)*j/steps))
 out.append((points[-1].co.copy(),points[-1].radius));return out

class Surface:
 def __init__(self):self.v=[];self.f=[];self.uv=[];self.mat=[]
 def ring(self,coords,uvs):
  idx=len(self.v);self.v.extend(tuple(p) for p in coords);self.uv.extend(uvs);return list(range(idx,len(self.v)))
 def face(self,indices,mat=0):self.f.append(indices);self.mat.append(mat)
 def join(self,a,b,mat=0,closed=True):
  for j in range(len(a) if closed else len(a)-1):k=(j+1)%len(a);self.face((a[j],a[k],b[k],b[j]),mat)
 def object(self,name,mats):
  mesh=bpy.data.meshes.new(name);mesh.from_pydata(self.v,[],self.f);mesh.update()
  ob=bpy.data.objects.new(name,mesh);bpy.context.scene.collection.objects.link(ob)
  for m in mats:mesh.materials.append(m)
  layer=mesh.uv_layers.new(name='BarkUV')
  for poly,mat in zip(mesh.polygons,self.mat):
   poly.material_index=mat;poly.use_smooth=True
   for li in poly.loop_indices:layer.data[li].uv=self.uv[mesh.loops[li].vertex_index]
  return ob

def meshes(source,variant,lod):
 wood=Surface(); powder=Surface();rand=random.Random(variant*719+31)
 for si,spline in enumerate(source.data.splines):
  if spline.type!='BEZIER' or len(spline.bezier_points)<2:continue
  maxr=max(p.radius for p in spline.bezier_points)
  if maxr<(0,.0032,.008)[lod]:continue
  steps=(2,1,1)[lod] if maxr>.012 else 1
  path=sampled(spline,steps)
  if lod==2 and len(path)>4:path=path[::2]+[path[-1]] if (len(path)-1)%2 else path[::2]
  sides=(10 if maxr>.08 else 6 if maxr>.012 else 4) if lod==0 else (7 if maxr>.08 else 5 if maxr>.012 else 3) if lod==1 else (6 if maxr>.08 else 4)
  previous=None; previous_snow=None;dist=0;phase=rand.random()*8
  snow_allowed=maxr>.0009 and (maxr>.018 or si%4!=0)
  for j,(p,r) in enumerate(path):
   if j:dist+=(p-path[j-1][0]).length
   tangent=(path[min(j+1,len(path)-1)][0]-path[max(0,j-1)][0]).normalized()
   if tangent.length<.5:continue
   up=Vector((0,0,1))-tangent*tangent.z
   if up.length<.01:up=Vector((1,0,0))-tangent*tangent.x
   up.normalize();side=tangent.cross(up).normalized();r=max(r,.0012 if lod<2 else .003)
   # Slightly wider outer twigs retain a readable winter silhouette at game camera distances.
   if maxr<.012:r*=1.12
   coords=[p+r*(up*math.cos(k*2*math.pi/sides)+side*math.sin(k*2*math.pi/sides)) for k in range(sides)]
   ring=wood.ring(coords,[(k/sides,dist/1.7+phase) for k in range(sides)])
   mat=0 if r>.024 else 1
   if previous:wood.join(previous,ring,mat)
   else:wood.face(tuple(reversed(ring)),mat)
   previous=ring
   suitable=snow_allowed and abs(tangent.z)<.86 and r>=.0012 and p.z>.7
   if suitable:
    width=r*1.06+(.006 if maxr<.006 else .012)
    depth=min(.125,(.010 if maxr<.006 else .022)+r*.48)*(1+.13*math.sin(dist*8+phase)+.09*math.sin(dist*21))
    # Top crescent grows above the branch, leaving bark visible underneath.
    count=(6,5,4)[lod]
    cross=[]
    for k in range(count):
     a=-math.pi/2+math.pi*k/(count-1)
     cross.append(p+side*(math.sin(a)*width)+up*(r*.35+math.cos(a)*(r*.68+depth)))
    sr=powder.ring(cross,[(k/(count-1),dist) for k in range(count)])
    if previous_snow:
     powder.join(previous_snow,sr,closed=False)
     powder.face((previous_snow[-1],previous_snow[0],sr[0],sr[-1]))
    else:powder.face(tuple(reversed(sr)))
    previous_snow=sr
   elif previous_snow:
    powder.face(tuple(previous_snow));previous_snow=None
  if previous:wood.face(tuple(previous),mat)
  if previous_snow:powder.face(tuple(previous_snow))
 # Flattened irregular root mound, mostly submerged into terrain snow.
 count=(20,14,10)[lod]; rings=[]
 for radius,z in [(.82,-.07),(.55,.035),(.26,.10),(.07,.12)]:
  rings.append(powder.ring([Vector((radius*math.cos(k*math.tau/count)*(1+.12*math.sin(k*3.1)),radius*math.sin(k*math.tau/count),z+.015*math.sin(k*2.7))) for k in range(count)],[(0,0)]*count))
 for a,b in zip(rings,rings[1:]):powder.join(a,b)
 powder.face(tuple(rings[-1]))
 return [wood.object(f'Birch_{variant}_LOD{lod}_Bark',[bark,twig]),powder.object(f'Birch_{variant}_LOD{lod}_Snow',[snow])]

stats=[]
for variant,seed in enumerate([23,67,108]):
 settings['seed']=seed;settings['scale']=8.65+variant*.18
 before=set(bpy.data.objects);bpy.ops.curve.tree_add(**settings)
 source=next(o for o in set(bpy.data.objects)-before if o.type=='CURVE')
 # Sapling's scale is trunk length, not the full crown height. Normalize actual
 # control-point bounds to the intended mature courtyard-tree height in meters.
 height=max(p.co.z for s in source.data.splines for p in s.bezier_points)
 factor=(9.1+variant*.16)/height
 for spline in source.data.splines:
  for point in spline.bezier_points:
   point.co*=factor;point.handle_left*=factor;point.handle_right*=factor;point.radius*=factor
 source.name=f'SaplingSource_{variant}_WhiteBirch';source['Sapling settings']=json.dumps(settings);source['Official source commit']='df5f512fde5ab75d87288177f6cc23ec9b2b7f27'
 for col in list(source.users_collection):col.objects.unlink(source)
 source_collection.objects.link(source);source.hide_render=True;source.hide_set(True)
 print('SAPLING',variant,'splines',len(source.data.splines),flush=True)
 exported=[];triangles=[]
 for lod in range(3):
  obs=meshes(source,variant,lod);exported.extend(obs)
  for ob in obs:ob.data.calc_loop_triangles()
  triangles.append(sum(len(ob.data.loop_triangles) for ob in obs))
 bpy.ops.object.select_all(action='DESELECT')
 for ob in exported:ob.hide_set(False);ob.hide_render=False;ob.select_set(True)
 bpy.context.view_layer.objects.active=exported[0]
 bpy.ops.export_scene.fbx(filepath=str(ASSET/f'WinterBirch_{variant}.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,add_leaf_bones=False,bake_anim=False,use_mesh_modifiers=True,mesh_smooth_type='FACE',path_mode='AUTO')
 for ob in exported:ob.location.x=variant*12;ob.hide_render=('_LOD0_' not in ob.name or variant!=0);ob.hide_set('_LOD0_' not in ob.name)
 stats.append({'variant':variant,'seed':seed,'splines':len(source.data.splines),'triangles':triangles})
 print('EXPORT',stats[-1],flush=True)
# Preview stage stays out of the FBXs.
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=24
scene.cycles.use_denoising=True;scene.render.resolution_x=1400;scene.render.resolution_y=1200;scene.render.resolution_percentage=100
scene.world.color=(.32,.36,.42)
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.02));floor=bpy.context.object;floor.name='Preview snow ground';floor.data.materials.append(snow)
def area(name,loc,power,size):
 data=bpy.data.lights.new(name,'AREA');ob=bpy.data.objects.new(name,data);scene.collection.objects.link(ob);ob.location=loc;ob.rotation_euler=(Vector((0,0,4))-ob.location).to_track_quat('-Z','Y').to_euler();data.energy=power;data.shape='DISK';data.size=size
area('Winter softbox',(-5,-7,14),2100,9);area('Sky rim',(4,5,12),1700,8)
bpy.ops.object.camera_add(location=(13,-21,11));camera=bpy.context.object;camera.name='Concept preview camera';scene.camera=camera
camera.rotation_euler=(Vector((0,0,4.4))-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.type='ORTHO';camera.data.ortho_scale=11.5
scene.view_settings.view_transform='AgX'
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active=bpy.data.objects['Birch_0_LOD0_Bark'];bpy.data.objects['Birch_0_LOD0_Bark'].select_set(True)
# Pack authored texture in the source as well as exporting it separately.
img.pack();bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'WinterBirches.blend'))
(OUT/'build-stats.json').write_text(json.dumps(stats,indent=2))
scene.render.filepath=str(OUT/'blender-tree.png');bpy.ops.render.render(write_still=True)
print('WINTER_BIRCH_BUILD_COMPLETE',flush=True)
