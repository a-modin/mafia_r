import bpy,sys
from pathlib import Path
from mathutils import Vector as V
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Assembly'
bpy.ops.wm.open_mainfile(filepath=str(out/'UAZ-31512-UM_1996.blend'))
sc=bpy.context.scene
sc.render.engine='CYCLES'
sc.cycles.samples=6 if '--quick' in sys.argv else 16
sc.cycles.use_denoising=True
sc.cycles.max_bounces=4
sc.world=bpy.data.worlds.new('Studio');sc.world.use_nodes=True
sc.world.node_tree.nodes.get('Background').inputs[0].default_value=(.51,.59,.72,1)
sc.world.node_tree.nodes.get('Background').inputs[1].default_value=.57
bpy.ops.mesh.primitive_plane_add(size=2000,location=(0,0,-.004))
floor=bpy.context.object
mat=bpy.data.materials.new('Floor')
mat.diffuse_color=(.144,.176,.212,1)
floor.data.materials.append(mat)
def light(loc,power,size,col):
    l=bpy.data.lights.new('Softbox','AREA')
    o=bpy.data.objects.new('Softbox',l)
    sc.collection.objects.link(o)
    o.location=loc
    o.rotation_euler=(V((0,0,1.1))-V(loc)).to_track_quat('-Z','Y').to_euler()
    l.energy=power;l.shape='RECTANGLE';l.size=size;l.size_y=size*.47;l.color=col
light((3,-3.6,6.1),610,5.1,(1,.933,.867))
light((-4.2,-1,4.7),580,4.3,(.72,.83,1))
light((.5,4.8,5.6),820,4.9,(1,.92,.79))
cam=bpy.data.cameras.new('Review')
camera=bpy.data.objects.new('Review',cam);sc.collection.objects.link(camera)
sc.camera=camera
sc.render.resolution_percentage=60 if '--quick' in sys.argv else 100
def shot(name,d,target=(0,0,1.01),lens=57,frame=1):
    sc.frame_set(frame)
    camera.location=V(d)
    camera.rotation_euler=(V(target)-V(d)).to_track_quat('-Z','Y').to_euler()
    cam.lens=lens;cam.clip_start=.018
    sc.render.resolution_x=1440;sc.render.resolution_y=920
    sc.render.filepath=str(out/(name+'.png'))
    bpy.ops.render.render(write_still=True)
if __name__ == '__main__':
    shot('Patrol',(5.8,-5.7,3.04))
    shot('RearStudio',(-6.1,5.8,2.88))
    shot('Cabin',(.416,.045,1.58),(.175,-.565,1.252),18)
    shot('AllOpen',(6.28,-6.8,4.22),lens=54,frame=81)
    bpy.data.materials['ППС • Белый'].user_remap(bpy.data.materials['ППС • Коричневый'])
    shot('Brown',(6.7,-4.75,2.71))
