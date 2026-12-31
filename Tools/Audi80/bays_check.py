"""Inspect bay clearances on the local component files."""
from pathlib import Path
import bpy,bmesh,sys,json
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from math import radians
sys.path.insert(0,str(Path(__file__).parent.resolve()))
from layout import out
bpy.ops.wm.open_mainfile(filepath=str(out/'body.blend'))
scene=bpy.context.scene
for f in ('gear','bays','exterior'):
    with bpy.data.libraries.load(str(out/(f+'.blend'))) as (src,lib):
        lib.objects=src.objects[:]
    for o in lib.objects:
        if o.type=='MESH':scene.collection.objects.link(o)
bpy.context.view_layer.update()
parts={o.name:o for o in scene.objects if o.type=='MESH'}
def tree(name):
    bm=bmesh.new();o=parts[name];bm.from_mesh(o.data);bm.transform(o.matrix_world)
    return BVHTree.FromBMesh(bm),bm
report={}
for name,base,angle in [('Hood','EngineBay',-62),('Trunk','Luggage',82)]:
    A,ba=tree(base)
    ba.faces.ensure_lookup_table()
    report[name]={}
    for t in (0,.05,.2,.4,.6,.8,1):
        parts[name].rotation_euler[0]=radians(angle*t);bpy.context.view_layer.update()
        B,bb=tree(name)
        hits=A.overlap(B);bb.free()
        report[name][str(t)]=len(hits)
        if hits: print(name,t,len(hits),[tuple(round(x,3) for x in ba.faces[a].calc_center_median()) for a,b in hits[:6]])
    ba.free()
for name in parts:
    if name not in ("EngineBay","Luggage") and not name.startswith(('Tire','Wheel','Headlight','Tail','TrunkLamp','Running','Reverse','RearIndicator','PositionLamp')):continue
    A,ba=tree(name);ba.faces.ensure_lookup_table()
    shells={};i=0
    for f in ba.faces:
        if f in shells:continue
        queue=[f];shells[f]=i
        for g in queue:
            for e in g.edges:
                for other in e.link_faces:
                    if other not in shells:
                        queue.append(other);shells[other]=i
        i+=1
    hits=[(i,j) for i,j in A.overlap(A) if i<j and shells[ba.faces[i]]==shells[ba.faces[j]] and not set(ba.faces[i].verts).intersection(ba.faces[j].verts)]
    report[name]=len(hits)
    if hits: print('Self',name,len(hits),[tuple(round(x,3) for x in ba.faces[a].calc_center_median()) for a,b in hits[:6]])
    ba.free()
(out/'bays_check.json').write_text(json.dumps(report,indent=2))
for name in ('TrunkLamp','Running','Reverse light','Trunk_Fittings','Plate_Frame_Rear'):
    for tag in ('_L','_R',''):
        if name+tag in parts:parts[name+tag].hide_render=True
def camera(pos,at=(0,0,.72),lens=56):
    cam.location=pos;cam.rotation_euler=(Vector(at)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
    cam.data.lens=lens
bpy.ops.object.camera_add();cam=scene.camera=bpy.context.object
cam.data.clip_start=.01
scene.render.engine='BLENDER_WORKBENCH'
scene.render.resolution_percentage=100
scene.render.resolution_x=1120;scene.render.resolution_y=680
scene.render.film_transparent=False
scene.world=bpy.data.worlds.new('Studio');scene.world.color=(.12,.14,.17)
sh=scene.display.shading
sh.light='STUDIO';sh.color_type='MATERIAL';sh.show_cavity=True;sh.cavity_type='BOTH'
sh.curvature_ridge_factor=1.35;sh.curvature_valley_factor=1.4
scene.display.render_aa='8'
scene.view_settings.view_transform='AgX'
def shot(name,pos,at=(0,0,.72),lens=56):
    camera(pos,at,lens)
    scene.render.filepath=str(out/(name+'.png'));bpy.ops.render.render(write_still=True)
sh.show_backface_culling=True
shot('BaysFront',(.22,-3.39,2.88),(0,-1.47,.65),64)
shot('BaysRear',(-.22,3.55,1.67),(0,1.77,.73),43)
# Tire-to-body clearance with steering lock. Rigid wheels; excluding rubber deformation.
from mathutils import Matrix
from layout import hubs
tested={}
for key,hub in hubs.items():
    front='Front' in key
    tire=parts['Tire_'+key[5]+key[-1]]
    for name in ('Body','Bumper_Front' if front else 'Bumper_Rear','EngineBay' if front else 'Luggage'):
        A,ba=tree(name)
        for t in ([-34,-15,0,15,34] if front else [0]):
            for h in [-90,-45,0,20,40]:
                tire.matrix_world=Matrix.Translation(Vector(hub)+Vector((0,0,h*.001))) @ Matrix.Rotation(radians(t),4,'Z')
                bpy.context.view_layer.update()
                B,bb=tree(tire.name)
                hits=A.overlap(B)
                gap=min(A.find_nearest(v.co)[3] for v in bb.verts)
                tested['%s %s %ddeg %dmm'%(key,name,t,h)]={'overlaps':len(hits),'mmAtVertex':round(gap*1000,3)}
                if hits and not t and not h and key.endswith('L'):
                    ba.faces.ensure_lookup_table()
                    print(name,key,t,h,len(hits),[tuple(round(x,3) for x in ba.faces[a].calc_center_median()) for a in set(u for u,w in hits)])
                bb.free()
        ba.free()
(out/'wheel_check.json').write_text(json.dumps(tested,indent=2))
# Verify clearance between the light units and moving sheet metal.
groups=[(['TrunkLamp_L','Running_L','Reverse light_L'],['TailLight_L','Tail light_L','RearIndicator_L','Luggage','Body','Bumper_Rear']),
        (['Trunk'],['TailLight_L','Tail light_L','RearIndicator_L']),(['Hood'],['Headlight_L','HeadlightShell_L','PositionLamp_L'])]
report={}
for moving,fixed in groups:
    lid='Hood' if moving==['Hood'] else 'Trunk'
    pivot=parts[lid].location.copy()
    for part in moving:
        orig=Matrix.Translation(parts[part].location.copy())
        for base in fixed:
            A,ba=tree(base);ba.faces.ensure_lookup_table()
            for angle in ([0,-5,-25,-46,-62] if lid=='Hood' else [0,5,25,48,66,82]):
                parts[part].matrix_world=Matrix.Translation(pivot) @ Matrix.Rotation(radians(angle),4,'X') @ Matrix.Translation(-pivot) @ orig
                bpy.context.view_layer.update()
                B,bb=tree(part)
                hits=A.overlap(B);bb.free()
                report[f'{part} {base} {angle}']=len(hits)
                if hits:print(part,base,angle,len(hits),[tuple(round(x,3) for x in ba.faces[a].calc_center_median()) for a in set(u for u,w in hits)][:2])
            ba.free()
(out/'optics_clearance.json').write_text(json.dumps(report,indent=2))
