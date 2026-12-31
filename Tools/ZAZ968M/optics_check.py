"""Measure the working clearance between body.blend and optics.blend."""
import sys,json,bpy
from pathlib import Path
from math import radians
from mathutils import Matrix,Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).parent.resolve()))
from layout import out
bpy.ops.wm.read_factory_settings(use_empty=True)
def load(name):
    with bpy.data.libraries.load(str(out/(name+'.blend'))) as (src,dst):
        dst.objects=src.objects
    for o in dst.objects:bpy.context.collection.objects.link(o)
    bpy.context.view_layer.update()
    return dst.objects

def tree(o,m=None):
    if m is None:m=o.matrix_world
    return BVHTree.FromPolygons([m @ p.co for p in o.data.vertices],[p.vertices[:] for p in o.data.polygons])
bodyparts=load("body")
body=next(o for o in bodyparts if o.name=="Body")
shell=tree(body)
report={}
panels=[]
for o in bodyparts:
    if o.name in ("Hood","Trunk"):
        for angle in range(66):
            step=radians(-angle if o.name=="Hood" else angle)
            panels.append(tree(o,o.matrix_world @ Matrix.Rotation(step,4,'X')))
for o in load("optics"):
    if not o.name.startswith(("Tire","Wheel")):
        mesh=tree(o)
        report[o.name]=dict(body_contacts=len(shell.overlap(mesh)),
                            lifted_panel_contacts=sum(len(p.overlap(mesh)) for p in panels))
        continue
    rec=report[o.name]={}
    for steer in ([-32,-24,0,24,32] if o.location.y<0 else [0]):
        collisions=[]
        for lift in [-60,-30,0,10,20,30,40,50,60]:
            m=Matrix.Translation(Vector((0,0,.001*lift))) @ o.matrix_world @ Matrix.Rotation(radians(steer),4,'Z')
            if shell.overlap(tree(o,m)):collisions.append(lift)
        rec[steer]=collisions
print(json.dumps(report,indent=2))
(out/'OpticsFit.json').write_text(json.dumps(report,indent=2))
