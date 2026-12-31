"""Visual checks and measurements for Grand Cherokee ZJ shell."""
from pathlib import Path
import bpy,bmesh,sys,json
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from math import radians
sys.path.insert(0,str(Path(__file__).parent.resolve()))
from layout import out
bpy.ops.wm.open_mainfile(filepath=str(out/'body.blend'))
scene=bpy.context.scene
report=dict(meshes={},sweep={},together={})
for ob in scene.objects:
    me=ob.data
    bm=bmesh.new();bm.from_mesh(me)
    bm.verts.ensure_lookup_table();bm.faces.ensure_lookup_table()
    bm.transform(ob.matrix_world)
    tree=BVHTree.FromBMesh(bm)
    intersections=[(a,b) for a,b in tree.overlap(tree) if a<b and not set(bm.faces[a].verts).intersection(bm.faces[b].verts)]
    # Distinguish intersections within a shell from contact between
    # separately formed pieces such as rubber gaskets and their carriers.
    shells={}
    vol=[]
    for f in bm.faces:
        if f in shells:continue
        queue=[f];shells[f]=len(vol)
        for g in queue:
            for e in g.edges:
                for other in e.link_faces:
                    if other not in shells:
                        queue.append(other);shells[other]=len(vol)
        vol.append(sum(g.calc_center_median().dot(g.normal)*g.calc_area()/3 for g in queue))
    selfhit=[(i,j) for i,j in intersections if shells[bm.faces[i]]==shells[bm.faces[j]]]
    print(ob.name,'area-weighted normal',tuple(round(x,3) for x in sum((f.normal*f.calc_area() for f in bm.faces),Vector())),'self',len(selfhit),'combined',len(intersections)-len(selfhit))
    report['meshes'][ob.name]=dict(triangles=sum(len(f.verts)-2 for f in bm.faces),
        degenerate=sum(f.calc_area()<1e-10 for f in bm.faces),loose=sum(not v.link_faces for v in bm.verts),
        shells=len(vol),signedVolumes=vol if not ob.name.startswith('Glass_') else [],
        boundaries=sum(e.is_boundary for e in bm.edges),
        nonManifoldEdges=sum(len(e.link_faces)>2 for e in bm.edges),
        selfIntersections=len(selfhit),
        joinedComponentContacts=len(intersections)-len(selfhit))
    if '--debug' in sys.argv:
        with open(str(out/('body_check_'+ob.name+'.txt')),'w') as file:
            for i,j in selfhit:
                print(i,j,bm.faces[i].calc_center_median(),bm.faces[j].calc_center_median(),file=file)
    bm.free()
def bind(pane,parent):
    child=scene.objects[pane]
    m=child.matrix_world.copy()
    child.parent=scene.objects[parent]
    child.matrix_world=m
for a in ('Front','Rear'):
    for s in ('L','R'):bind('Glass_Door_'+a[0]+s,'Door_'+a+'_'+s)
bind('Glass_Rear','Trunk')
panels=dict(Door_Front_L=-58,Door_Front_R=58,Door_Rear_L=-58,Door_Rear_R=58,Hood=-62,Trunk=97)
def rotate(key,degrees):
    scene.objects[key].rotation_euler[2 if 'Door' in key else 0]=radians(degrees)
if '--no-frames' not in sys.argv:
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
    cam.data.ortho_scale=5.15
    def shoot(label,pos):
        cam.location=pos
        cam.rotation_euler=(Vector((0,.05,.95))-cam.location).to_track_quat('-Z','Y').to_euler()
        scene.render.filepath=str(out/('body_'+label+'.png'))
        bpy.ops.render.render(write_still=True)
    shoot('side',(6,.05,.95))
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
    for key,angle in panels.items():rotate(key,angle)
    for o in scene.objects:o.show_wire=False
    s.light='STUDIO';s.color_type='MATERIAL'
    cam.data.ortho_scale=6.9
    shoot('open',(5,-3,2.7))
    shoot('open_back',(-4,6,2.85))
    for key in panels:rotate(key,0)
    bpy.context.view_layer.update()
def bv(name):
    ob=scene.objects[name]
    return BVHTree.FromPolygons([ob.matrix_world@v.co for v in ob.data.vertices],[tuple(p.vertices) for p in ob.data.polygons])
def check_sweep():
    body=bv('Body')
    fixed={key:bv(key) for key in panels}
    for key,angle in panels.items():
        ob=scene.objects[key]
        step=-1 if angle<0 else 1
        counts=[];glass=[];adjacent=[]
        for deg in range(0,angle+step,step):
            ob.rotation_euler[2 if 'Door' in key else 0]=radians(deg);bpy.context.view_layer.update()
            tree=bv(key)
            overlap=tree.overlap(body)
            counts.append(len(overlap))
            glass.append(sum(len(bv(panel.name).overlap(body)) for panel in ob.children))
            adjacent.append(sum(len(tree.overlap(fixed[other])) for other in panels if other!=key))
            if deg in [0,step*2,step*7,step*18,step*29,step*44,angle]:
                print(key,deg,len(overlap))
                if overlap and '--debug' in sys.argv and not key.endswith('_R'):
                    with open(out/('body_inter_'+key+str(deg)+'.txt'),'w') as file:
                        for i,j in overlap:
                            print(i,j,ob.matrix_world@ob.data.polygons[i].center,scene.objects['Body'].data.polygons[j].center,file=file)
                if overlap:
                    pts=[ob.matrix_world@ob.data.polygons[i].center for i,j in overlap]
                    print('range',[(round(min(p[k] for p in pts),4),round(max(p[k] for p in pts),4)) for k in range(3)])
        print('peak pairs',key,max(counts),max(glass),max(adjacent))
        report['sweep'][key]=dict(end=angle,step=step,samples=len(counts),maximumBodyOverlaps=max(counts),maximumGlassBodyOverlaps=max(glass),maximumSiblingOverlaps=max(adjacent))
        ob.rotation_euler=(0,0,0)
    for pct in range(0,101,2):
        for key in panels:rotate(key,panels[key]*pct/100)
        bpy.context.view_layer.update()
        opened={key:bv(key) for key in panels}
        for key in panels:
            for other in panels:
                if key>=other:continue
                if opened[key].overlap(opened[other]):report["together"].setdefault(key+"_"+other,[]).append(pct)
check_sweep()
(out/'body_review.json').write_text(json.dumps(report,indent=2))

def reference_overlay():
    """Trace of References/ZJ/2.jpg at original resolution. Align both
    wheel centres and compensate roll, keeping perspective error visible."""
    from base64 import b64encode
    scale=1160/5.15
    def point(y,z):
        return 580+(y-.05)*scale,332+(.95-z)*scale
    def project(x,y):
        t=(x-237)/595
        return point(-1.345+t*2.69,.3607+(491-t*8-y)*2.69/595)
    lines=[
        [(70,408),(76,354),(90,335),(121,314),(153,294),(213,279),(301,263),(349,256),(461,196),(486,181),(513,177),(751,180),(936,192),(966,200),(979,211),(1010,282),(1021,318),(1026,333),(1021,394)],
        [(355,338),(641,329),(826,324),(1010,319)],
        [(144,415),(159,406),(178,404),(208,402),(272,403),(294,408),(307,418),(343,483)],
        [(745,469),(778,415),(794,407),(813,404),(848,400),(889,401),(910,404),(920,410),(928,464)],
        [(383,481),(362,435),(355,390),(357,349),(367,309),(467,228),(514,195)],
        [(632,199),(616,328),(612,414),(615,464)],
        [(792,200),(823,330),(824,387),(796,395),(773,410)],
        [(381,482),(741,475)],
    ]
    content=[]
    for line in lines:
        pts=' '.join('%.1f,%.1f'%project(x,y) for x,y in line)
        content.append('<polyline points="'+pts+'"/>')
    wheel=[]
    for y in [-1.345,1.345]:
        x,z=point(y,.3607)
        wheel.append(f'<circle cx="{x}" cy="{z}" r="{.3607*scale}"/><path d="M{x-8} {z}h16m-8 -8v16"/>')
    img=b64encode((out/'body_side.png').read_bytes()).decode()
    (out/'body_profile.svg').write_text(f'''<svg xmlns="http://www.w3.org/2000/svg" width="1160" height="732">
<rect width="1160" height="732" fill="#17232a"/>
<image width="1160" height="664" href="data:image/png;base64,{img}"/>
<g fill="none" stroke="#ff9e39" stroke-width="2.4" stroke-linejoin="round">{''.join(content)}</g>
<g fill="none" stroke="#5fe4ff" stroke-width="2" stroke-dasharray="6 4">{''.join(wheel)}</g>
<g font-family="Helvetica, sans-serif" fill="#10272d">
<text x="54" y="61" font-size="26" font-weight="700">Jeep Grand Cherokee ZJ Limited · 1996</text>
<text x="54" y="93" font-size="17">Совмещение левого борта по центрам колёс. На модели показаны кузов и стёкла.</text>
<text x="54" y="616" font-size="16">Источник контура — Bring a Trailer, лот 198491, снимок 4490. Контур обведён вручную.</text>
<text x="54" y="641" font-size="16">При сравнении с ортогональной проекцией учитывай перспективу и наклон камеры на фотографии.</text>
<path d="M54 698h34" stroke="#ff9e39" stroke-width="3"/><text x="104" y="704" fill="white" font-size="16">Контур на фотографии</text>
<path d="M417 698h34" stroke="#5fe4ff" stroke-width="3"/><text x="468" y="704" fill="white" font-size="16">225/70 R16</text>
<text x="745" y="704" fill="white" font-size="16">Колёсная база 2 690 мм</text></g>
</svg>''')
if '--no-frames' not in sys.argv:reference_overlay()
