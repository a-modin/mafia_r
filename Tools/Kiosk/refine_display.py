"""Non-destructively refine the downloaded Tripo kiosk's display geometry.

Run with Blender 4.4: blender -b --python Tools/Kiosk/refine_display.py
All dimensions below use the original normalized Tripo coordinate system.
The final model is scaled to a 3.2 metre wide roof, with its source UVs intact.
"""
import bpy
import json
import math
from pathlib import Path
from mathutils import Vector
import numpy as np
import bmesh

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'output/kiosk-refinement'
ASSET = ROOT / 'Assets/KioskModel/Refined'
ASSET.mkdir(parents=True, exist_ok=True)
TEX = ASSET / 'Textures'
TEX.mkdir(exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(OUT/'source/soviet_grocery_kiosk_3d_model.fbx'))
body = next(o for o in bpy.context.scene.objects if o.type == 'MESH')
body.name = 'Kiosk_OriginalShell'
bpy.context.view_layer.objects.active = body
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bm=bmesh.new();bm.from_mesh(body.data)
print('SOURCE_TOPOLOGY',len(bm.verts),len(bm.faces),'boundary',sum(e.is_boundary for e in bm.edges),'volume',bm.calc_volume(signed=True),flush=True)
bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.000001)
print('WELDED_TOPOLOGY',len(bm.verts),len(bm.faces),'boundary',sum(e.is_boundary for e in bm.edges),'volume',bm.calc_volume(signed=True),flush=True)
bm.to_mesh(body.data);bm.free();body.data.update()
for im in bpy.data.images:
    if im.source == 'FILE':
        im.filepath = str(OUT/'source/soviet_grocery_kiosk_3d_model.fbm/soviet_grocery_kiosk_3d_model_basecolor.jpg')
        im.reload()
        import shutil
        dst = TEX/'Kiosk_BaseColor.jpg'
        shutil.copy2(im.filepath, dst)
        im.filepath = str(dst)

def textured_material(name, color, metallic=.0):
    # Exportable image textures: no Blender-only procedural shader dependencies.
    rng = np.random.default_rng(42)
    n = 512
    noise = rng.normal(0, .018, (n,n,1))
    streak = rng.normal(0,.01,(1,n,1))
    rgb = np.clip(np.array(color)[None,None,:] + noise + streak,0,1)
    rgba = np.concatenate((rgb,np.ones((n,n,1))),axis=2).astype(np.float32)
    im = bpy.data.images.new(name+'_BaseColor',width=n,height=n,alpha=False)
    im.pixels.foreach_set(rgba.ravel())
    im.filepath_raw = str(TEX/(name+'_BaseColor.png'))
    im.file_format='PNG';im.save()
    mat = bpy.data.materials.new(name);mat.use_nodes=True
    bsdf=mat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Roughness'].default_value=.82
    bsdf.inputs['Metallic'].default_value=metallic
    tex=mat.node_tree.nodes.new('ShaderNodeTexImage');tex.image=im
    mat.node_tree.links.new(tex.outputs['Color'],bsdf.inputs['Base Color'])
    return mat

interior=textured_material('Display_AgedInterior',(.24,.195,.135))
metal=textured_material('Display_ShelfMetal',(.52,.49,.40),.28)
edge=textured_material('Display_ShelfFront',(.63,.60,.51),.32)
body.data.materials.append(interior)

def box(name,lo,hi,mat,bevel=0):
    center=tuple((a+b)/2 for a,b in zip(lo,hi))
    dims=tuple(b-a for a,b in zip(lo,hi))
    bpy.ops.mesh.primitive_cube_add(size=1,location=center)
    o=bpy.context.object;o.name=name;o.dimensions=dims
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if mat:o.data.materials.append(mat)
    if bevel:
        m=o.modifiers.new('Small manufactured edge','BEVEL');m.width=bevel;m.segments=2
        bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=m.name)
        m=o.modifiers.new('Weighted corner normals','WEIGHTED_NORMAL');m.keep_sharp=True
        bpy.ops.object.modifier_apply(modifier=m.name)
    return o

# Cut only the display fields, retaining the textured facade rails and hatch frame.
openings=[
    ('Left',-.436,-.144,.238,.590),
    ('Right',.176,.443,.238,.590),
    ('CenterUpper',-.121,.146,.367,.590),
    ('ServingHatch',-.061,.093,.239,.350),
    ('HatchLeft',-.121,-.077,.239,.350),
    ('HatchRight',.108,.146,.239,.350),
]
# The source is not a closed volume (6247 boundary edges). Split its front
# polygons on exact aperture borders, interpolate the original UVs, then remove
# only the bounded facade faces. Boolean volume classification is invalid here.
bm=bmesh.new();bm.from_mesh(body.data)
planes=[(1,-.025)]
planes += [(0,x) for x in sorted({v for _,x0,x1,_,_ in openings for v in (x0,x1)})]
planes += [(2,z) for z in sorted({v for _,_,_,z0,z1 in openings for v in (z0,z1)})]
for axis,value in planes:
    co=[0.,0.,0.];co[axis]=value
    no=[0.,0.,0.];no[axis]=1.
    bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
        dist=.0000001,plane_co=co,plane_no=no,clear_inner=False,clear_outer=False)
remove=[]
for face in bm.faces:
    p=face.calc_center_median()
    if p.y>=-.025:continue
    if any(x0-1e-7<p.x<x1+1e-7 and z0-1e-7<p.z<z1+1e-7 for _,x0,x1,z0,z1 in openings):
        remove.append(face)
bmesh.ops.delete(bm,geom=remove,context='FACES')
bm.to_mesh(body.data);bm.free();body.data.update()
print('REMOVED_FRONT_FACES',len(remove),flush=True)

parts=[body]
# Dedicated liner pieces give the recess real sides, top, bottom and back.
for name,x0,x1,z0,z1 in openings:
    parts.append(box('Display_'+name+'_Back',(x0-.001,-.034,z0-.001),(x1+.001,-.022,z1+.001),interior))
    for label,lo,hi in [
        ('LeftReveal',(x0-.001,-.325,z0),(x0+.003,-.025,z1)),
        ('RightReveal',(x1-.003,-.325,z0),(x1+.001,-.025,z1)),
        ('Bottom',(x0,-.325,z0-.001),(x1,-.025,z0+.003)),
        ('Ceiling',(x0,-.325,z1-.003),(x1,-.025,z1+.001)),
    ]:
        parts.append(box('Display_'+name+'_'+label,lo,hi,interior))

# Three shelves in each large side display, two above the service hatch.
# Keep the front at the existing facade; shelf depth is 30 cm in metres.
SHELF_DEPTH_M = .30
SHELF_REAR = -.311 + SHELF_DEPTH_M / 3.2
for name,x0,x1,heights in [
    ('Left',-.431,-.149,[.317,.408,.487]),
    ('Right',.181,.438,[.317,.408,.487]),
    ('Center',-.116,.141,[.442,.516]),
]:
    for i,z in enumerate(heights,1):
        shelf=box(f'Shelf_{name}_{i}',(x0,-.311,z-.002),(x1,SHELF_REAR,z+.002),metal,.001)
        shelf['usable_depth_m']=SHELF_DEPTH_M
        parts.append(shelf)
        parts.append(box(f'Shelf_{name}_{i}_FrontLip',(x0,-.314,z-.003),(x1,-.309,z+.003),edge,.0007))
    for i,x in enumerate([x0+.009,x1-.009]):
        parts.append(box(f'Display_{name}_Upright_{i}',(x-.002,SHELF_REAR+.002,.243),(x+.002,SHELF_REAR+.008,.581),metal,.0005))

# Replace the formerly painted overhead strip light with separate geometry.
lightmat=bpy.data.materials.new('Display_WarmTube');lightmat.use_nodes=True
bsdf=lightmat.node_tree.nodes.get('Principled BSDF')
bsdf.inputs['Base Color'].default_value=(1,.84,.53,1)
bsdf.inputs['Emission Color'].default_value=(1,.71,.30,1)
bsdf.inputs['Emission Strength'].default_value=2
for name,x0,x1 in [('Left',-.414,-.165),('Center',-.103,.128),('Right',.196,.422)]:
    parts.append(box('Light_'+name+'_Housing',(x0-.004,-.276,.572),(x1+.004,-.252,.584),metal,.001))
    bpy.ops.mesh.primitive_cylinder_add(vertices=12,radius=.004,depth=x1-x0,
        location=((x0+x1)/2,-.280,.576),rotation=(0,math.pi/2,0))
    tube=bpy.context.object;tube.name='Light_'+name+'_Tube';tube.data.materials.append(lightmat)
    parts.append(tube)

# Verify the old painted panels have been opened before export.
bpy.context.view_layer.update()
probes=[]
for name,x0,x1,z0,z1 in openings:
    z=(z0+z1)/2
    # Ray test against the original shell only: first surface must be the rear of cut.
    hit,p,n,_=body.ray_cast(Vector(((x0+x1)/2,-2,z)),Vector((0,1,0)))
    assert hit and p.y>-.05,(name,tuple(p))
    probes.append({'opening':name,'shell_first_hit_y':round(p.y,5)})

for o in parts:
    o.location*=3.2;o.scale*=3.2
    bpy.context.view_layer.objects.active=o
    bpy.ops.object.select_all(action='DESELECT');o.select_set(True)
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    assert all(math.isfinite(v) for vert in o.data.vertices for v in vert.co)
    assert len(o.data.polygons)>0

# Export only model geometry; no camera, light or hidden source in game asset.
bpy.ops.object.select_all(action='DESELECT')
for o in parts:o.select_set(True)
bpy.context.view_layer.objects.active=body
bpy.ops.export_scene.fbx(filepath=str(ASSET/'KioskRefined.fbx'),use_selection=True,
    object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,
    bake_anim=False,path_mode='COPY',embed_textures=True,add_leaf_bones=False)
bpy.ops.export_scene.gltf(filepath=str(OUT/'KioskRefined.glb'),export_format='GLB',use_selection=True)

scene=bpy.context.scene;scene.unit_settings.system='METRIC'
scene.render.engine='CYCLES';scene.cycles.samples=32;scene.cycles.use_denoising=True
scene.render.resolution_x=1400;scene.render.resolution_y=1100;scene.render.resolution_percentage=100
scene.world=bpy.data.worlds.new('PreviewWorld');scene.world.use_nodes=True
scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.65,.65,.65,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value=.65
scene.view_settings.view_transform='AgX'
ld=bpy.data.lights.new('PreviewSoftbox','AREA');lo=bpy.data.objects.new('PreviewSoftbox',ld);scene.collection.objects.link(lo)
lo.location=(-3,-5,6);ld.energy=500;ld.shape='DISK';ld.size=5
lo.rotation_euler=(Vector((0,0,1.3))-lo.location).to_track_quat('-Z','Y').to_euler()
cd=bpy.data.cameras.new('PreviewCamera');cam=bpy.data.objects.new('PreviewCamera',cd);scene.collection.objects.link(cam);scene.camera=cam
cd.type='ORTHO';cd.ortho_scale=4.3
cam.location=(3.8,-7,3.0);target=Vector((0,0,1.18));cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
scene.render.filepath=str(OUT/'KioskRefined_Preview.png')
bpy.ops.render.render(write_still=True)
cam.location=(0,-6,1.23);target=Vector((0,0,1.23));cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
cd.ortho_scale=3.65
scene.render.filepath=str(OUT/'KioskRefined_Front.png')
bpy.ops.render.render(write_still=True)

# Leave the saved project ready to inspect, with just the kiosk selected.
bpy.ops.object.select_all(action='DESELECT');body.select_set(True);bpy.context.view_layer.objects.active=body
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_distance=5
            area.spaces.active.region_3d.view_location=(0,0,1.1)
            area.spaces.active.shading.type='MATERIAL'
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'KioskRefined.blend'))
report={'source_vertices':9990,'source_polygons':7488,'shelf_count':8,
    'shelf_depth_m':SHELF_DEPTH_M,
    'display_depth_m':.29*3.2,'roof_width_m':3.2,
    'objects':len(parts),'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in parts),
    'opening_probes':probes,
    'fbx':str(ASSET/'KioskRefined.fbx'),
    'notes':['No glass pane: openings intentionally unobstructed.','Eight individually editable shelf meshes.',
        'Original downloaded model and existing Kiosk.fbx are unchanged.']}
(OUT/'verification.json').write_text(json.dumps(report,indent=2))
print('VERIFICATION',json.dumps(report),flush=True)
