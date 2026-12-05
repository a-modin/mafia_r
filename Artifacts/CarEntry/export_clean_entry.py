import bpy,json,sys
from pathlib import Path
from mathutils import Matrix
s=bpy.context.scene
arm=next(o for o in s.objects if o.type=='ARMATURE')
door=bpy.data.objects['Door_FL']
exit_take = "--exit" in sys.argv
start = s.frame_start
end = s.frame_end
steps = 2 if "--half-frames" in sys.argv else 1
if exit_take:
 start = min([start] + [int(strip.frame_start) for track in arm.animation_data.nla_tracks for strip in track.strips])
 if steps == 2 and arm.animation_data.action:
  end = min(end,arm.animation_data.action.frame_range[1])
s.frame_set(start)
base=door.matrix_world.copy()
C=Matrix(((1,0,0),(0,0,1),(0,1,0)))
def xyz(v):return dict(zip('xyz', map(float,C@v)))
def rot(m):
 q=(C@m.to_quaternion().to_matrix()@C).to_quaternion()
 return dict(x=q.x,y=q.y,z=q.z,w=q.w)
bones=sorted(arm.pose.bones,key=lambda b:len(b.parent_recursive))
doc=dict(names=[b.name for b in bones],rest=[dict(p=xyz(b.bone.head_local),q=rot(b.bone.matrix_local)) for b in bones],fps=steps*s.render.fps/s.render.fps_base,frames=[])
for i in range(round((end-start)*steps)+1):
 s.frame_set(start+i//steps,subframe=(i%steps)/steps)
 poses=[arm.matrix_world@b.matrix for b in bones]
 doc['frames'].append(dict(bones=[dict(p=xyz(m.translation-base.translation),q=rot(m)) for m in poses],door=dict(p=xyz(door.matrix_world.translation-base.translation),q=rot(door.matrix_world.to_3x3()@base.to_3x3().inverted()))))
filename = 'clean-exit-source.json' if exit_take else 'clean-entry-source.json'
(Path(bpy.data.filepath).parents[1]/'CarEntry'/filename).write_text(json.dumps(doc,separators=(',',':'),allow_nan=False))
print(len(bones),len(doc['frames']),doc['names'][:10])
