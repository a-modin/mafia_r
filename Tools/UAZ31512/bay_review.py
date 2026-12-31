"""Non-destructive close-ups of the assembled engine room, including a quad overlay."""
import bpy, sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
import studio as st
sc=st.sc
st.shot('AllOpen',(6.28,-6.8,4.22),lens=54,frame=81)
st.out=st.out.parent/'Bay'
hood=next(o for o in sc.objects if o.get('Panel')=='Hood')
sc.frame_set(81)
pose=hood.matrix_basis.copy()
hood.animation_data_clear()
sc.frame_set(1)
hood.matrix_basis=pose
st.light((-.35,-2.62,2.95),113,2.2,(.98,.97,1))
sc.cycles.samples=6 if '--quick' in sys.argv else 24
view=((.29,-2.56,2.25),(0,-1.19,.93),34)
st.shot('UnderHood',*view)
bpy.data.materials['ППС • Белый'].user_remap(bpy.data.materials['ППС • Коричневый'])
st.shot('OpenBrown',(3.92,-4.95,2.78),(0,-.18,.92),44)
sc.render.engine='BLENDER_WORKBENCH'
sh=sc.display.shading
sh.color_type='MATERIAL'
sh.light='STUDIO'
sh.studio_light='paint.sl'
sh.show_cavity=True
sh.show_object_outline=False
clay=bpy.data.materials.new('Clay')
clay.diffuse_color=(.54,.65,.69,1)
ink=bpy.data.materials.new('Topology')
ink.diffuse_color=(.004,.008,.01,1)
for obj in list(bpy.data.collections['Bay'].objects):
    obj.data.materials.clear()
    obj.data.materials.append(clay)
    cu=bpy.data.curves.new('Edges','CURVE')
    cu.dimensions='3D'
    cu.bevel_depth=.00082
    cu.bevel_resolution=0
    for edge in obj.data.edges:
        line=cu.splines.new('POLY')
        line.points.add(1)
        for pt,idx in zip(line.points,edge.vertices):
            pt.co=(*obj.data.vertices[idx].co,1)
    w=bpy.data.objects.new('Edges',cu)
    sc.collection.objects.link(w)
    w.parent=obj
    cu.materials.append(ink)
st.shot('Wire',*view)
