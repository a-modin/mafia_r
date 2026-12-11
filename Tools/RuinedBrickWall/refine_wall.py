"""Rebuild faulty Tripo courses as flush masonry; preserve the ruin profile and rubble atlas."""
import bpy, bmesh, json, random
import numpy as np
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
ROOT=Path(__file__).resolve().parents[2]
FOLDER=ROOT/'Assets/Driving/Models/RuinedBrickWall'
OUT=ROOT/'Artifacts/RuinedBrickWall'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(FOLDER/'ruined_brick_wall_3d_model.fbx'))
obj=next(o for o in bpy.context.scene.objects if o.type=='MESH')
bpy.context.view_layer.objects.active=obj
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
source=obj.data
adj=[[] for _ in source.vertices]
for e in source.edges:
 a,b=e.vertices;adj[a].append(b);adj[b].append(a)
seen=set();components=[]
for i in range(len(adj)):
 if i in seen:continue
 todo=[i];ids=[];seen.add(i)
 while todo:
  a=todo.pop();ids.append(a)
  for b in adj[a]:
   if b not in seen:seen.add(b);todo.append(b)
 components.append(ids)
body=max(components,key=len);body_set=set(body)
base=min(source.vertices[i].co.z for i in body)
FACTOR=1.8
BODY_BOTTOM=.005
BACK,FRONT=-.1126,.0315
body_edges=[(source.vertices[e.vertices[0]].co.copy(),source.vertices[e.vertices[1]].co.copy()) for e in source.edges if e.vertices[0] in body_set and e.vertices[1] in body_set]
def profile(y):
 values=[]
 for a,b in body_edges:
  if abs(a.y-b.y)>1e-8 and min(a.y,b.y)-1e-7<=y<=max(a.y,b.y)+1e-7:
   t=(y-a.y)/(b.y-a.y);values.append(a.z+t*(b.z-a.z))
  elif abs(y-a.y)<1e-7:values.extend([a.z,b.z])
 return BODY_BOTTOM+(max(values,default=base)-base)*FACTOR
# Find source cuboid bricks with intact face UVs. Reuse their weathered clay texture.
face_by_component={}
vertex_component={i:n for n,ids in enumerate(components) for i in ids}
for face in source.polygons:face_by_component.setdefault(vertex_component[face.vertices[0]],[]).append(face)
def data_for(ids):
 points=[source.vertices[i].co.copy() for i in ids]
 lo=Vector([min(p[j] for p in points) for j in range(3)])
 hi=Vector([max(p[j] for p in points) for j in range(3)])
 return points,lo,hi
candidates=[]
for n,ids in enumerate(components):
 points,lo,hi=data_for(ids)
 if len(ids)==8 and .02<max(hi-lo)<.065 and min(hi-lo)>.007:
  corners={tuple(int(p[j]>(lo[j]+hi[j])*.5) for j in range(3)) for p in points}
  if len(corners)==8: candidates.append((n,ids,points,lo,hi))
assert candidates
verts=[];faces=[];uvs=[]
def append_component(ids,points,component_faces):
 mapping={i:len(verts)+j for j,i in enumerate(ids)}
 verts.extend([tuple(p) for p in points])
 for face in component_faces:
  faces.append([mapping[i] for i in face.vertices])
  uvs.append([tuple(source.uv_layers.active.data[j].uv) for j in face.loop_indices])
regularized=0;rubble_count=0
for n,ids in enumerate(components):
 points,lo,hi=data_for(ids);centre=(lo+hi)*.5
 attached=ids is body or (lo.z>.115 and lo.x>=-.005 and hi.x<.05)
 if attached:continue
 rubble_count+=1
 arr=np.array([tuple(p-centre) for p in points])
 if 8<=len(ids)<=16 and .02<max(hi-lo)<.07 and min(hi-lo)>.006:
  values,axes=np.linalg.eigh(arr.T@arr);axes=axes[:,np.argsort(values)[::-1]]
  local=arr@axes;spans=np.ptp(local,axis=0)
  if min(spans)>.005 and spans[0]/spans[1]<2.7:
   length=max(float(spans[0]),.04)
   local*=np.array([length,length*.48,length*.26])/spans
   arr=local@axes.T;regularized+=1
 newcentre=centre.copy();newcentre.y*=FACTOR
 if centre.x<BACK:newcentre.x+=-.025-BACK
 elif centre.x>FRONT:newcentre.x+=.025-FRONT
 else:newcentre.x=(centre.x-(BACK+FRONT)*.5)*.35
 points=[Vector(a)+newcentre for a in arr]
 # Low bricks lie on the ground; keep the higher collapse pile intact.
 bottom=min(p.z for p in points)
 for p in points:p.z+=.003-bottom
 append_component(ids,points,face_by_component.get(n,[]))
# Standard brick size in world metres: .25 x .12 x .065, with a 6mm joint.
length,width,height=.25/6,.12/6,.065/6
pitch_y=length+.006/6;pitch_z=height+.006/6
left=min(source.vertices[i].co.y for i in body)*FACTOR
right=max(source.vertices[i].co.y for i in body)*FACTOR
rng=random.Random(741);brick_count=0
rows=int((max(source.vertices[i].co.z for i in body)-base)*FACTOR/pitch_z)+1
for row in range(rows):
 z0=BODY_BOTTOM+row*pitch_z
 y=left-(pitch_y*.5 if row%2 else 0)
 while y<right:
  y0=max(y,left);y1=min(y+length,right);yc=(y0+y1)*.5
  cap=profile(yc/FACTOR)
  h=min(height,cap-z0)
  if y1-y0>.006 and h>height*.55:
   n,ids,points,lo,hi=rng.choice(candidates)
   # Keep original texture islands, using an axis aligned cuboid for sound proportions.
   dims=hi-lo
   quad_faces=[p for p in face_by_component[n] if len(p.vertices)==4]
   face=max(quad_faces,key=lambda p:p.area) if quad_faces else face_by_component[n][0]
   face_uv=[tuple(source.uv_layers.active.data[j].uv) for j in face.loop_indices]
   if len(face_uv)!=4:
    ulo=min(v[0] for v in face_uv);uhi=max(v[0] for v in face_uv)
    vlo=min(v[1] for v in face_uv);vhi=max(v[1] for v in face_uv)
    face_uv=[(ulo,vlo),(uhi,vlo),(uhi,vhi),(ulo,vhi)]
   for layer in (-1,1):
    xcentre=layer*(width*.5+.0005);x0=xcentre-width*.5;x1=xcentre+width*.5
    start=len(verts)
    verts.extend([(x0,y0,z0),(x1,y0,z0),(x1,y1,z0),(x0,y1,z0),
                  (x0,y0,z0+h),(x1,y0,z0+h),(x1,y1,z0+h),(x0,y1,z0+h)])
    for corners in [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]:
     faces.append(tuple(start+i for i in corners));uvs.append(face_uv)
    brick_count+=1
  y+=pitch_y
mesh=bpy.data.meshes.new('Flush masonry and rubble');mesh.from_pydata(verts,[],faces);mesh.update()
uv=mesh.uv_layers.new(name='UVMap')
for face,face_uv in zip(mesh.polygons,uvs):
 for loop,co in zip(face.loop_indices,face_uv):uv.data[loop].uv=co
for mat in source.materials:mesh.materials.append(mat)
obj.data=mesh;obj.name='RuinedWallRefined'
# Bevel only the new masonry would require material tags; a tiny bevel also softens rubble.
bevel=obj.modifiers.new('Worn brick edges','BEVEL');bevel.width=.00035;bevel.segments=1
bpy.context.view_layer.objects.active=obj
bpy.ops.object.modifier_apply(modifier=bevel.name)
mesh=obj.data
for face in mesh.polygons:face.use_smooth=False
# Dedicated exposed-surface mesh: hidden brick tops must not collect snow in mortar joints.
bvh=BVHTree.FromPolygons([v.co.copy() for v in mesh.vertices],[tuple(p.vertices) for p in mesh.polygons],all_triangles=False)
snowverts=[];snowfaces=[]
for p in mesh.polygons:
 if p.normal.z<.54:continue
 c=p.center.copy()
 hit=bvh.ray_cast(c+Vector((0,0,.0001)),Vector((0,0,1)))
 if hit[0] is not None:continue
 start=len(snowverts);snowverts.extend([tuple(mesh.vertices[i].co) for i in p.vertices]);snowfaces.append(tuple(range(start,len(snowverts))))
snowmesh=bpy.data.meshes.new('Exposed brick tops');snowmesh.from_pydata(snowverts,[],snowfaces);snowmesh.update()
snowobj=bpy.data.objects.new('SnowSurface',snowmesh);bpy.context.collection.objects.link(snowobj)
# Preserve both brick components and the invisible accumulation surface in one FBX.
bpy.ops.object.select_all(action='DESELECT');obj.select_set(True);snowobj.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(FOLDER/'RuinedWallRefined.fbx'),use_selection=True,axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,path_mode='AUTO')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'refined.blend'))
assert brick_count>700 and len(snowfaces)>50
report=dict(masonry_scale=FACTOR,masonry_bricks=brick_count,loose_components=rubble_count,regularized_loose_bricks=regularized,
            brick_dimensions_metres=[.25,.12,.065],wall_thickness_metres=.246,exposed_snow_faces=len(snowfaces),vertices=len(mesh.vertices))
(OUT/'refinement.json').write_text(json.dumps(report,indent=2));print('REFINEMENT',json.dumps(report))
