"""Check the active build, or run on its own to inspect the saved blend and draw a wireframe."""
if 'col' not in globals():
    import bpy,bmesh,json,sys
    from mathutils import Vector as V, Matrix
    from mathutils.bvhtree import BVHTree
    from math import radians
    from pathlib import Path
    out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Wheels'
    bpy.ops.wm.open_mainfile(filepath=str(out/'Wheels.blend'))
    sc=bpy.context.scene
    col=bpy.data.collections['Wheels']
    sc.frame_set(1)
assert len([o for o in col.objects if o.get('Glazing')])==6
assert all(o.type=='MESH' and min(o.scale)>0 for o in col.objects)
def xyz(v):return tuple(round(a*1000,1) for a in v)
d={}
for o in col.objects:
    b=bmesh.new();b.from_mesh(o.data);b.normal_update()
    b.faces.ensure_lookup_table()
    tree=BVHTree.FromBMesh(b)
    hits=[(i,j) for i,j in tree.overlap(tree) if i<j and not set(b.faces[i].verts).intersection(b.faces[j].verts)]
    doubles=len(bmesh.ops.find_doubles(b,verts=list(b.verts),dist=.00005)['targetmap'])
    concave=[f for f in b.faces if not all(l.is_convex for l in f.loops)]
    bad=[e for e in b.edges if not e.is_contiguous or not e.is_manifold]
    pending=set(b.faces)
    volumes=[]
    while pending:
        f=pending.pop()
        stack=[f];shell=[f]
        while stack:
            for e in stack.pop().edges:
                for f in e.link_faces:
                    if f in pending:
                        pending.remove(f);stack.append(f);shell.append(f)
        volumes.append(sum(f.calc_area()*f.normal.dot(f.calc_center_median())/3 for f in shell))
    d[o.name]=dict(quads=len(b.faces),non_quads=sum(len(f.verts)!=4 for f in b.faces),degenerate=sum(f.calc_area()<1.e-10 for f in b.faces),
                   shells=len(volumes),negative=sum(v<=0 for v in volumes),bad=len(bad),loose=sum(not v.link_faces for v in b.verts),concave=len(concave),intersections=len(hits),doubles=doubles)
    print('AUDIT',o.name,d[o.name])
    def coord(f):return [xyz(v.co+o.location) for v in f.verts]
    for i,j in hits[:3]:print('HIT',o.name,i,j,coord(b.faces[i]),coord(b.faces[j]))
    for f in concave[:2]:print('BAD',o.name,coord(f))
    b.free()
def worldtree(o):
    m=o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    return BVHTree.FromPolygons([o.matrix_world@v.co for v in m.vertices],[tuple(p.vertices) for p in m.polygons])
from itertools import combinations
trees={o:worldtree(o) for o in sc.objects}
seats=[]
for a,b in combinations(trees,2):
    hits=trees[a].overlap(trees[b])
    if hits:
        seats.append([a.name,b.name])
        print('PAIR',a.name,b.name,len(hits))
fail={}
moving={o for o in sc.objects if o.parent or o.get('Panel')}
for frame in range(1,82):
    sc.frame_set(frame)
    for o in moving:trees[o]=worldtree(o)
    for a,b in combinations(trees,2):
        if not (a in moving or b in moving) or (a.parent or a)==(b.parent or b):continue
        if trees[a].overlap(trees[b]):
            fail.setdefault(a.name+' / '+b.name,[]).append(frame)
for pair,frames in fail.items():print('MOTION',pair,min(frames),max(frames))
sc.frame_set(1)
trees={o:worldtree(o) for o in sc.objects}
steer={}
for key in ('FL','FR'):
    wheelobj=bpy.data.objects['Wheel_'+key]
    def posed(k):
        matrix=wheelobj.matrix_world@Matrix.Rotation(radians(k),4,'Z')
        return BVHTree.FromPolygons([matrix@v.co for v in wheelobj.data.vertices],[tuple(p.vertices) for p in wheelobj.data.polygons])
    for n in range(0,36,1):
        colliders=set()
        for k in (-n,n):
            wt=posed(k)
            for so in trees:
                if so is wheelobj or 'Мост' in so.name:continue
                if wt.overlap(trees[so]):colliders.add(so.name)
        if colliders:
            steer[key]=n-1
            print('Steer limit',key,n,colliders)
            break
    else:steer[key]=35
assert min(steer.values())==35
assert not fail
assert all(all(not v for k,v in obj.items() if k not in ('quads','shells')) for obj in d.values())
(out/'Audit.json').write_text(json.dumps(dict(objects=d,motion=fail,frames=81,seated_parts=seats,steer_deg_excluding_axles=steer,total_quads=sum(q['quads'] for q in d.values())),ensure_ascii=False,indent=2))
if '--wire' in sys.argv:
    sc.render.engine='BLENDER_WORKBENCH'
    sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.075,.095,.135)
    sc.view_settings.view_transform='Standard'
    sh=sc.display.shading;sh.light='STUDIO';sh.studio_light='paint.sl';sh.color_type='OBJECT'
    sh.show_cavity=True;sh.cavity_type='BOTH';sh.show_object_outline=True;sh.show_specular_highlight=True;sh.background_type='WORLD'
    sc.render.resolution_percentage=100
    cam=bpy.data.cameras.new('Review')
    cam.type='ORTHO'
    camera=bpy.data.objects.new('Review',cam)
    sc.collection.objects.link(camera)
    sc.camera=camera
    for o in sc.objects:
        if o.type=='MESH':o.hide_render=True
    cu=bpy.data.curves.new('Edges','CURVE')
    cu.dimensions='3D';cu.bevel_depth=.00054;cu.bevel_resolution=0
    o=bpy.data.objects['Wheel_FL'];o.hide_render=False;o.color=(.46,.54,.59,1)
    for edge in o.data.edges:
        line=cu.splines.new('POLY');line.points.add(1)
        for pt,idx in zip(line.points,edge.vertices):pt.co=(*(o.matrix_world@o.data.vertices[idx].co),1)
    wire=bpy.data.objects.new('Edges',cu)
    sc.collection.objects.link(wire)
    wire.color=(.003,.009,.013,1)
    sc.render.resolution_x=sc.render.resolution_y=1320
    cam.ortho_scale=.87
    axis=V((7,-4,2.1)).normalized()
    camera.location=o.location+axis*10
    camera.rotation_euler=axis.to_track_quat('Z','Y').to_euler()
    sc.render.filepath=str(out/'WheelWire.png')
    bpy.ops.render.render(write_still=True)
