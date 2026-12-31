"""Visual checks and measurements for ZAZ968M shell."""
from pathlib import Path
import bpy,bmesh,sys,json
from mathutils import Vector,Quaternion
from mathutils.bvhtree import BVHTree
from math import radians
sys.path.insert(0,str(Path(__file__).parent.resolve()))
from layout import out
bpy.ops.wm.open_mainfile(filepath=str(out/'body.blend'))
scene=bpy.context.scene
report=dict(meshes={},sweep={},blades={})
for ob in scene.objects:
    me=ob.data
    bm=bmesh.new();bm.from_mesh(me)
    bm.verts.ensure_lookup_table();bm.faces.ensure_lookup_table()
    bm.transform(ob.matrix_world)
    tree=BVHTree.FromBMesh(bm)
    intersections=[(a,b) for a,b in tree.overlap(tree) if a<b and not set(bm.faces[a].verts).intersection(bm.faces[b].verts)]
    print(ob.name,'area-weighted normal',tuple(round(x,3) for x in sum((f.normal*f.calc_area() for f in bm.faces),Vector())),'self',len(intersections))
    report['meshes'][ob.name]=dict(triangles=sum(len(f.verts)-2 for f in bm.faces),
        degenerate=sum(f.calc_area()<1e-10 for f in bm.faces),loose=sum(not v.link_faces for v in bm.verts),
        joinedComponentContacts=len(intersections))
    if '--debug' in sys.argv:
        with open(str(out/('body_check_'+ob.name+'.txt')),'w') as file:
            for i,j in intersections:
                print(i,j,bm.faces[i].calc_center_median(),bm.faces[j].calc_center_median(),file=file)
    bm.free()
bpy.ops.object.camera_add()
cam=bpy.context.object
scene.camera=cam
scene.render.engine='BLENDER_WORKBENCH'
scene.render.resolution_x=1160
scene.render.resolution_y=664
scene.render.resolution_percentage=100
s=scene.display.shading
s.light='STUDIO'
s.color_type='MATERIAL'
s.show_shadows=False
s.show_specular_highlight=True
s.show_cavity=True
s.cavity_type='WORLD'
s.curvature_ridge_factor=.85
s.show_backface_culling=True
s.background_type='WORLD'
scene.world=bpy.data.worlds.new('Studio')
scene.world.color=(.5,.51,.55)
scene.display.render_aa='8'
cam.data.type='ORTHO'
cam.data.ortho_scale=4.25
def shoot(label,pos):
    cam.location=pos
    cam.rotation_euler=(Vector((0,.13,.8))-cam.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(out/('body_'+label+'.png'))
    bpy.ops.render.render(write_still=True)
shoot('side',(6,.13,.8))
shoot('front',(4,-5,2.4))
shoot('back',(-4,5,2.45))
s.light='MATCAP';s.studio_light='metal_carpaint.exr';s.color_type='SINGLE';s.single_color=(.82,.82,.82)
shoot('matcap',(5,-3,1.8))
s.light='FLAT'
s.color_type='SINGLE';s.single_color=(.025,.035,.044)
s.show_backface_culling=False
for o in scene.objects:
    if o.type!='MESH':continue
    mod=o.modifiers.new('Wire','WIREFRAME');mod.thickness=.0011
shoot('wire',(5,-3,1.8))
for o in scene.objects:
    if o.type=='MESH':o.modifiers.clear()
s.show_backface_culling=True
for ob in scene.objects:
    if ob.name.startswith('Door'):ob.rotation_euler.z=radians(-58 if ob.name.endswith('L') else 58)
    if ob.name=='Hood':ob.rotation_euler.x=radians(-62)
    if ob.name=='Trunk':ob.rotation_euler.x=radians(65)
for o in scene.objects:o.show_wire=False
s.light='STUDIO';s.color_type='MATERIAL'
shoot('open',(5,-3,2.7))
def bv(name):
    ob=scene.objects[name]
    return BVHTree.FromPolygons([ob.matrix_world@v.co for v in ob.data.vertices],[tuple(p.vertices) for p in ob.data.polygons])
def check_sweep():
    body=bv('Body')
    for key,angle in [('Door_Front_L',-58),('Door_Front_R',58),('Hood',-62),('Trunk',65)]:
        ob=scene.objects[key]
        step=-1 if angle<0 else 1
        counts=[]
        for deg in range(0,angle+step,step):
            ob.rotation_euler[2 if 'Door' in key else 0]=radians(deg);bpy.context.view_layer.update()
            tree=bv(key)
            overlap=tree.overlap(body)
            counts.append(len(overlap))
            if deg in [0,step*2,step*7,step*18,step*29,step*44,angle]:
                print(key,deg,len(overlap))
                if overlap:
                    pts=[ob.matrix_world@ob.data.polygons[i].center for i,j in overlap]
                    print('range',[(round(min(p[k] for p in pts),4),round(max(p[k] for p in pts),4)) for k in range(3)])
        print('peak pairs',key,max(counts))
        report['sweep'][key]=dict(end=angle,step=step,samples=len(counts),maximumBodyOverlaps=max(counts))
        ob.rotation_euler=(0,0,0)
check_sweep()
bpy.context.view_layer.update()
glass=bv('Glass_Windshield')
normal=Vector((0,-1,.78)).normalized()
right=Vector((1,0,0))
up=normal.cross(right)
for label in ('Wiper_L','Wiper_R'):
    pivot=scene.objects[label].location
    gap=[]
    for deg in range(73):
        rotation=Quaternion(normal,radians(deg))
        for t in (.095,.184,.273,.362,.451):
            h=(.004 if pivot.x>0 else -.004)-.04*((pivot.x+t)**2-pivot.x**2)
            center=pivot+rotation@(right*t+up*.071+normal*h)
            point,n,idx,d=glass.find_nearest(center)
            gap.append((center-point).dot(n))
    report['blades'][label]=dict(minCenterGapMm=min(gap)*1000,maxCenterGapMm=max(gap)*1000)
    print(label,report['blades'][label])
(out/'body_check.json').write_text(json.dumps(report,indent=2))
assert all(e['maximumBodyOverlaps']==0 for e in report['sweep'].values())
assert all(not m["loose"] and not m["degenerate"] for m in report["meshes"].values())
