"""Reopen the interior and test it with the running gear and glazing in place."""
from pathlib import Path
import bpy,bmesh,sys,itertools,json,math
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Interior'
full='--full' in sys.argv
bpy.ops.wm.open_mainfile(filepath=str((out.parent/'Assembly/UAZ-31512-UM_1996.blend') if full else out/'Interior.blend'))
sc=bpy.context.scene
panels={o.get('Panel'):o for o in sc.objects if o.get('Panel')}
interior=bpy.data.collections['Interior']
if full:wheels=bpy.data.collections['Wheels']
else:
    with bpy.data.libraries.load(str(out.parent/'Wheels/Wheels.blend'),link=False) as (src,dst):
        dst.collections=['Wheels']
    wheels=dst.collections[0]
    sc.collection.children.link(wheels)
for o in list(wheels.all_objects):
    if not full and o.parent and o.parent.get('Panel'):
        inverse=o.matrix_parent_inverse.copy()
        o.parent=panels[o.parent.get('Panel')]
        o.matrix_parent_inverse=inverse
    if o.get('Glazing'):o.hide_render=True
sc.frame_set(1)
bpy.context.view_layer.update()
if '--test' in sys.argv:
    dg=bpy.context.evaluated_depsgraph_get()
    for o in interior.objects:
        if o.parent:
            assert (o.parent.matrix_world @ o.matrix_parent_inverse).translation.length<.0001,o.name
    errors=[]
    quads=0
    angle_range=[]
    comps=0
    for o in interior.objects:
        b=bmesh.new();b.from_mesh(o.data);b.normal_update()
        b.faces.ensure_lookup_table()
        tree=BVHTree.FromBMesh(b)
        hits=[(i,j) for i,j in tree.overlap(tree) if i<j and not set(b.faces[i].verts).intersection(b.faces[j].verts)]
        pending=set(b.faces)
        bad_volume=0
        while pending:
            comps+=1
            q=[pending.pop()]
            v=0
            while q:
                f=q.pop()
                for e in f.edges:
                    for g in e.link_faces:
                        if g in pending:pending.remove(g);q.append(g)
                vs=[p.co for p in f.verts]
                v+=sum(vs[0].dot(vs[i].cross(vs[i+1])) for i in range(1,len(vs)-1))
            if v<=0:bad_volume+=1
        quads+=len(b.faces)
        angle_range.extend([math.degrees(l.calc_angle()) for face in b.faces for l in face.loops])
        err=dict(non_quads=sum(len(f.verts)!=4 for f in b.faces),loose=sum(not v.link_faces for v in b.verts),
            bad_vertices=sum(not v.is_manifold for v in b.verts),bad_edges=sum(not(e.is_manifold and e.is_contiguous) for e in b.edges),
            duplicates=len(bmesh.ops.find_doubles(b,verts=list(b.verts),dist=.00001)['targetmap']),
            intersections=len(hits),concave=sum(not all(l.is_convex for l in f.loops) for f in b.faces),zero_area=sum(f.calc_area()<1.e-10 for f in b.faces),volume=bad_volume)
        if any(err.values()):errors.append((o.name,err));print('BAD',o.name,err)
        b.free()
    print('Totals',quads,comps,'Angle range',min(angle_range),max(angle_range))
    def group(o):return o.get('Panel') or (o.parent and o.parent.get('Panel'))
    def tree(o):
        a=o.evaluated_get(dg)
        return BVHTree.FromPolygons([a.matrix_world@v.co for v in a.data.vertices],[tuple(p.vertices) for p in a.data.polygons])
    objs=list(sc.objects)
    moving=[o for o in objs if group(o)]
    stationary=[o for o in objs if not group(o)]
    inside=set(interior.objects)
    tests=0
    wheels_set=set(wheels.all_objects)
    fixed={o:tree(o) for o in stationary}
    collisions={}
    for frame in range(1,82):
        sc.frame_set(frame)
        t={o:tree(o) for o in moving}
        for a,b in itertools.chain(itertools.product(moving,stationary),itertools.combinations(moving,2)):
            if (a not in inside and b not in inside) or group(a)==group(b):continue
            tests+=1
            if t[a].overlap(t[b] if b in t else fixed[b]):
                collisions.setdefault((a.name,b.name),[]).append(frame)
    for (a,b),ids in collisions.items(): print('MOTION',a,b,ids[0],ids[-1])
    for a in inside.intersection(stationary):
        for b in wheels_set.intersection(stationary):
            if fixed[a].overlap(fixed[b]):print('WHEELS',a.name,b.name)
    print('Tests',tests,'Errors',len(errors),'Contacts',len(collisions))
    (out/'audit.json').write_text(json.dumps(dict(quads=quads,angles=[round(min(angle_range),2),round(max(angle_range),2)],components=comps,errors=errors,tests=tests,contacts=[(a,b,min(v),max(v)) for (a,b),v in collisions.items()]),ensure_ascii=False,indent=2))
if '--render' in sys.argv:
    sc.render.engine='BLENDER_WORKBENCH'
    sc.world=bpy.data.worlds.new('Studio')
    sc.world.color=(.28,.315,.35)
    sc.view_settings.view_transform='Standard'
    sh=sc.display.shading
    sh.light='STUDIO'
    sh.studio_light='paint.sl'
    sh.color_type='TEXTURE'
    sh.show_cavity=True
    sh.cavity_type='BOTH'
    sh.show_object_outline=False
    sh.show_specular_highlight=True
    sh.background_type='WORLD'
    sc.render.resolution_percentage=100
    cam=bpy.data.cameras.new('Review')
    camera=bpy.data.objects.new('Review',cam)
    sc.collection.objects.link(camera)
    sc.camera=camera
    cam.clip_start=.01
    def render(name,pos,target,lens=19,size=(1440,940),frame=1):
        sc.frame_set(frame)
        sc.render.resolution_x,sc.render.resolution_y=size
        cam.lens=lens
        camera.location=V(pos)
        camera.rotation_euler=(V(target)-V(pos)).to_track_quat('-Z','Y').to_euler()
        sc.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)
    render('Driver',(.418,.057,1.58),(.20,-.57,1.174),17)
    render('Passenger',(-.415,.057,1.58),(-.14,-.6,1.157),17)
    render('Dashboard',(.008,.144,1.294),(.009,-.61,1.1),15)
    render('Fittings',(.031,-.066,1.23),(.085,-.414,1.116),18)
    render('Rear',(0,1.93,1.295),(0,.665,1.232),18,frame=81)
    render('Bench',(.295,.726,1.594),(-.39,1.185,1.095),16)
    render('Door',(1.72,-.03,1.277),(.042,-.067,1.008),26,frame=81)
    render('Entry',(1.68,.78,1.45),(0,.83,1.136),28,frame=81)
    render('Partition',(0,1.544,1.223),(0,.27,1.222),23)

    render('Road',(.437,.082,1.56),(.256,-.59,1.292),14,(1560,1000))
    render('Control',(.11,.142,1.49),(.101,-.56,1.032),13.8,(1560,1000))
    render('Spare',(-.169,1.939,1.295),(.104,.449,1.184),19,(1450,995),81)
    render('Access',(1.18,.59,1.344),(-.342,1.12,1.017),18,(1580,980),81)
    render('Mirror',(.30,.147,1.59),(-.009,-.491,1.701),19)
    render('Pedal',(.546,-.361,.908),(.455,-.449,.647),17,frame=81)
    sh.color_type='MATERIAL'
    for o in list(interior.objects):
        cu=bpy.data.curves.new('Edges','CURVE')
        cu.dimensions='3D'
        cu.bevel_depth=.00068
        cu.bevel_resolution=0
        for edge in o.data.edges:
            line=cu.splines.new('POLY');line.points.add(1)
            for pt,idx in zip(line.points,edge.vertices):pt.co=(*o.data.vertices[idx].co,1)
        w=bpy.data.objects.new('Edges',cu)
        sc.collection.objects.link(w)
        w.parent=o;cu.materials.append(bpy.data.materials['UM • Резина'])
    render('DashboardWire',(.11,.142,1.49),(.101,-.56,1.032),13.8,(1740,1110))
    render('RearWire',(0,1.93,1.295),(0,.665,1.232),18,(1740,1110),81)
