import bpy,json
from pathlib import Path
from mathutils import Matrix
s=bpy.context.scene
arm=next(o for o in s.objects if o.type=='ARMATURE')
door=bpy.data.objects['Door_FL']
s.frame_set(s.frame_start)
base=door.matrix_world.copy()
C=Matrix(((1,0,0),(0,0,1),(0,1,0)))
def xyz(v):return dict(zip('xyz', map(float,C@v)))
def rot(m):
 q=(C@m.to_quaternion().to_matrix()@C).to_quaternion()
 return dict(x=q.x,y=q.y,z=q.z,w=q.w)
bones=sorted(arm.pose.bones,key=lambda b:len(b.parent_recursive))
doc=dict(names=[b.name for b in bones],rest=[dict(p=xyz(b.bone.head_local),q=rot(b.bone.matrix_local)) for b in bones],fps=s.render.fps/s.render.fps_base,frames=[])
for f in range(s.frame_start,s.frame_end+1):
 s.frame_set(f)
 poses=[arm.matrix_world@b.matrix for b in bones]
 doc['frames'].append(dict(bones=[dict(p=xyz(m.translation-base.translation),q=rot(m)) for m in poses],door=dict(p=xyz(door.matrix_world.translation-base.translation),q=rot(door.matrix_world.to_3x3()@base.to_3x3().inverted()))))
open(Path(bpy.data.filepath).parents[1]/'CarEntry/clean-entry-source.json','w').write(json.dumps(doc,separators=(',',':')))
print(len(bones),len(doc['frames']),doc['names'][:10])
