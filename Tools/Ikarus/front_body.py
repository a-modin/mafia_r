"""Blender 4.4, run with blender -b --factory-startup -P Tools/Ikarus/front_body.py"""
from pathlib import Path
from math import sin, cos, pi, sqrt, hypot, radians, degrees
from statistics import median

import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OUT = Path(__file__).resolve().parents[2] / "Artifacts/Ikarus"
OUT.mkdir(exist_ok=True, parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.name = "Икарус-280 • передняя секция"
# Work in mm. Station increases from nose to bellows. Blender -Y is forward,
# +X is driver's side. Origin is the turntable in the ArticulatedBus rig.
NOSE = 9560
END = 8700
vertices, faces, indices = [], [], {}
groups = {}


def point(p):
    key = tuple(round(v, 4) for v in p)
    if key not in indices:
        indices[key] = len(vertices)
        vertices.append((key[0] / 1000, (key[1] - NOSE) / 1000, key[2] / 1000))
    return indices[key]


def strip(a, b):
    assert len(a) == len(b)
    for i in range(len(a) - 1):
        face = tuple(map(point, [a[i], a[i+1], b[i+1], b[i]]))
        assert len(set(face)) == 4, face
        faces.append(face)


def grid(rows):
    for a, b in zip(rows, rows[1:]):
        strip(a, b)


def sample(t, profile):
    for (a, x), (b, y) in zip(profile, profile[1:]):
        if t <= b:
            return x + (y-x)*(t-a)/(b-a)
    return profile[-1][1]


def width(z):
    return sample(z, [(-520,1217), (-456,1233), (-320,1239), (0,1241),
                      (330,1241), (383,1244), (405,1244), (630,1243),
                      (780,1240), (1960,1228)])


def side(sign, s, z, depth=0):
    return (sign*(width(z)-depth), s, z)


# Continuous loops around each cutout: outer panel, tangent points along
# radiused corners, rolled edge and return into the aperture. The outer
# perimeter matches adjacent patches exactly, including their edge counts.
def aperture(label, surface, us, zs, margins, radius, depth):
    left, right, low, high = margins

    def ring(inset, d, r):
        def span(axis, a, b):
            start, end = axis[0]+a+inset, axis[-1]-b-inset
            return [start] + [start+r+(v-axis[1])/(axis[-2]-axis[1])*(end-start-2*r)
                              for v in axis[1:-1]] + [end]

        xs = span(us, left, right)
        ys = span(zs, low, high)
        cut = r*(1-sqrt(.5))
        result = []
        for i,j in perimeter:
            x,y = xs[i],ys[j]
            if i in (0,n) and j in (0,m):
                x += cut if i == 0 else -cut
                y += cut if j == 0 else -cut
            result.append(surface(x,y,d))
        return result

    n,m = len(us)-1,len(zs)-1
    perimeter = ([(i,0) for i in range(n)] + [(n,j) for j in range(m)] +
                 [(i,m) for i in range(n,0,-1)] + [(0,j) for j in range(m,0,-1)] + [(0,0)])
    border = [surface(us[i],zs[j],0) for i,j in perimeter]
    loops = [border,ring(0,0,radius),ring(8,6,radius-8),ring(12,depth,radius-12)]
    grid(loops)
    groups[label] = list(map(point,loops[-1][:-1]))


# Stations at panel edges. A shared longitudinal grid runs across the roof.
stations = [210,310,465,615,765,915,1110,1220,1330,1390,1480,1590,1730,
            1880,2025,2170,2315,2460,2605,2720,2850,2960,3075,3190,
            3340,3500,3660,3820,3980,4100,4220,4330,4440,4550,4710,4870,
            5030,5190,5350,5510,5620,5720,5830,5990,6150,6310,6470,6630,
            6790,6950,7070,7130,7210,7320,7455,7590,7725,7860,7995,8130,
            8265,8400,8520,8590,END]
skirt = [-520,-456,-320,-155,5,160,235,355]
waist = skirt + [400,520,630,780]
lights = [780,892,1050,1210,1370,1530,1690,1848,1960]
heights = waist + lights[1:]


def interval(a,b):
    return stations[stations.index(a):stations.index(b)+1]


def arch(sign, axle):
    # Radial topology from the wheel opening into the rectangular wing.
    ss = interval(axle-730, axle+730)
    boundary = ([(ss[0],z) for z in skirt[:-1]] + [(s,skirt[-1]) for s in ss]
                + [(ss[-1],z) for z in reversed(skirt[:-1])])
    rings = [[] for _ in range(5)]
    for s,z in boundary:
        dx,h = s-axle,max(0,z+320)
        length = hypot(dx,h)
        rings[0].append(side(sign,s,z))
        for loop,(r,relief) in enumerate([(658,0),(630,9),(605,9),(599,-40)],1):
            u,v = axle+r*dx/length, -320+r*h/length if h else z
            rings[loop].append(side(sign,u,v,-relief))
    grid(rings)
    groups[f"Arch {sign:+} {axle}"] = list(map(point,rings[-1]))


for sign in [-1,1]:
    def panel(s,z,d):
        return side(sign,s,z,d)

    bounds = ([210,1480,2960,4440,5720,7210,END] if sign < 0 else
              [210,1220,2720,4220,5720,7210,END])
    for i,(a,b) in enumerate(zip(bounds,bounds[1:])):
        if sign < 0 and i in (0,3):
            aperture(f"Door {1 if i == 0 else 2}",panel,interval(a,b),heights,
                     (45,45,33,96),47,74)
        else:
            aperture(f"Window {sign:+} {i+1}",panel,interval(a,b),lights,
                     (26,26,34,32),82,36)
    for axle in [2460,7860]:
        arch(sign,axle)
    for a,b in zip(stations,stations[1:]):
        if sign < 0 and (b <= 1480 or 4440 <= a < 5720):
            continue
        start = 355 if (1730 <= a < 3190 or 7130 <= a < 8590) else -520
        grid([[panel(s,z,0) for s in [a,b]] for z in waist if z >= start])


# Crown and rolled cant rails. The same rail profile turns around each
# front corner, closing into the convex leading edge of the roof.
rail = [(1228,1960),(1224,1997),(1208,2030),(1180,2055),(1143,2071),(1100,2078)]
half = [0,100,260,420,580,740,890,985,1050]
xs = [-x for x in half[:0:-1]] + half
def crown(x):
    return 32*(1-(x/1050)**2)


def roof(s):
    return ([(-x,s,z) for x,z in rail] + [(x,s,2078+crown(x)) for x in xs] +
            [(x,s,z) for x,z in reversed(rail)])


grid([roof(s) for s in stations])
# Front skin: mild bow below the windscreen, deeper tuck under the nose,
# swept-back header and rounded A pillars.
def nose(x,z):
    return 23*(x/1050)**2 + sample(z,[(-520,70),(-456,37),(-320,12),(-155,0),
                                      (355,0),(630,9),(1960,76)])


def face(x,z,d=0):
    return (x,nose(x,z)+d,z)


def corner(sign,i,z,d=0):
    angle = pi*i/8
    return (sign*(1050+(width(z)-1050-d)*sin(angle)),
            210-(210-nose(1050,z)-d)*cos(angle),z)


# Unfilled full-width bay for the headlight clusters and radiator grille.
grid([[face(x,z) for x in xs] for z in skirt[:3]])
aperture("Front equipment bay",face,xs,skirt[2:],(33,33,70,62),68,62)
grid([[face(x,z) for x in xs] for z in [355,400,520,630]])
for sign in [-1,1]:
    # The windshield wraps part way around the front corners.
    def glass(u,z,d):
        return face(sign*u,z,d) if u <= 1050 else corner(sign,(u-1050)/62,z,d)

    aperture(f"Windscreen {sign:+}",glass,half+[1112,1174],heights[heights.index(630):],
             (16,26,40,36),95,38)
    for a,b in zip(heights,heights[1:]):
        grid([[corner(sign,i,z) for i in range(0 if a < 630 else 2,5)] for z in [a,b]])


def cap(x,k):
    t = (1228-rail[k][0])/128
    return (x,nose(x,1960)*(1-t)+155*t,rail[k][1]+t*crown(x))


grid([[cap(x,k) for x in xs] for k in range(len(rail))])
strip([cap(x,len(rail)-1) for x in xs],[(x,210,2078+crown(x)) for x in xs])
for sign in [-1,1]:
    rows = []
    for k,(w,h) in enumerate(rail):
        start = cap(1050,k)[1]
        rows.append([(sign*(1050+(w-1050)*sin(i*pi/8)),210-(210-start)*cos(i*pi/8),h)
                     for i in range(5)])
    grid(rows)
    a,b,c,d,e = rows[-1]
    centre = (sign*1050,210,2078)
    strip([a,b],[centre,c])
    strip([centre,c],[e,d])

# Rear portal matches the eight points in BusBellows.Profile in the plane
# of the first fabric ring. There is no rear bulkhead closing the aisle.
outer = roof(END)
seat = []
for k in range(len(rail)):
    seat.append((-(1115-95*k/5), END, 1890+95*k/5))
seat += [(x*950/1050,END,1985) for x in xs]
seat += [(-x,s,z) for x,s,z in reversed(seat[:len(rail)])]
strip(outer,seat)
portal = [point(p) for p in seat]
for sign in [-1,1]:
    inner = [(sign*1115,END,z) for z in [-520,-456,-320,-155]]
    inner += [(sign*1020,END,-18),(sign*1020,END,105),(sign*1115,END,200)]
    inner += [(sign*1115,END,z) for z in heights[7:-1]] + [(sign*1115,END,1890)]
    strip([side(sign,END,z) for z in heights],inner)
    portal.extend(map(point,inner[5:-1]))
grid([[(x*1020/1050,END,z) for x in xs] for z in [-18,105]])
portal.extend([point((x*1020/1050,END,105)) for x in xs[1:-1]])
groups["Bellows seat"] = portal

# Fold the exposed sill under the bus. At the arch the return terminates
# on the last wheel lip loop, keeping one continuous lower boundary.
def sill(sign,s):
    return side(sign,s,-520,49)


for sign in [-1,1]:
    for a,b in [(210,1730),(3190,7130),(8590,END)]:
        ss = interval(a,b)
        if a != 210:
            ss = [a-125,a-100,a-72] + ss
        if b != END:
            ss += [b+72,b+100,b+125]
        hem = [side(sign,s,-520,-9 if s <= a-100 or s >= b+100 else 0) for s in ss]
        fold = [sill(sign,s) for s in ss]
        if a != 210:
            fold[0] = side(sign,a-131,-520,40)
        if b != END:
            fold[-1] = side(sign,b+131,-520,40)
        if b == END:
            fold[-1] = (sign*1115,END,-520)
        strip(hem,fold)
    strip([corner(sign,i,-520) for i in range(5)],
          [corner(sign,i,-520,49) for i in range(5)])
strip([face(x,-520) for x in xs],[face(x,-520,49) for x in xs])

mesh = bpy.data.meshes.new("Ikarus 280 • Front shell")
mesh.from_pydata(vertices,[],faces)
mesh.update()
assert not mesh.validate(verbose=True)
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
bm.normal_update()
if max(bm.faces,key=lambda f:f.calc_center_median().z).normal.z < 0:
    bmesh.ops.reverse_faces(bm,faces=bm.faces[:])
    bm.normal_update()
for f in bm.faces:
    f.smooth = True
for e in bm.edges:
    e.smooth = e.is_manifold and e.calc_face_angle() < radians(29)
    a,b = [v.co for v in e.verts]
    roof_edge = all(abs(v.z-1.96) < 1e-5 for v in (a,b))
    side_edge = all(abs(v.y+9.35) < 1e-5 and abs(v.x)>1.21 for v in (a,b))
    e.seam = not e.smooth or roof_edge or side_edge
bm.to_mesh(mesh)
bm.free()
body = bpy.data.objects.new("Ikarus 280 • Front Body",mesh)
scene.collection.objects.link(body)
bpy.context.view_layer.objects.active = body
body.select_set(True)
for label,ids in groups.items():
    body.vertex_groups.new(name=label).add(ids,1,'REPLACE')
paint = bpy.data.materials.new("Икарус • охра")
paint.diffuse_color = (.95,.44,.038,1)
paint.metallic = .16
paint.roughness = .36
mesh.materials.append(paint)
body.color = paint.diffuse_color


def audit(data):
    bm = bmesh.new()
    bm.from_mesh(data)
    bm.normal_update()
    bm.faces.ensure_lookup_table()
    tree = BVHTree.FromBMesh(bm)
    hits = [(i,j) for i,j in tree.overlap(tree)
            if i<j and not set(bm.faces[i].verts).intersection(bm.faces[j].verts)]
    dups = bmesh.ops.find_doubles(bm,verts=bm.verts[:],dist=.0001)['targetmap']
    bad = [v for v in bm.verts if not v.is_manifold]
    lengths = [e.calc_length() for e in bm.edges]
    area = sum(f.calc_area() for f in bm.faces)
    unvisited = set(bm.verts)
    parts = 0
    while unvisited:
        stack = [unvisited.pop()]
        parts += 1
        while stack:
            v = stack.pop()
            for e in v.link_edges:
                w = e.other_vert(v)
                if w in unvisited:
                    unvisited.remove(w)
                    stack.append(w)
    boundary = [e for e in bm.edges if e.is_boundary]
    angles = [(degrees(l.calc_angle()),l.face.index) for f in bm.faces for l in f.loops]
    print('MESH',len(bm.verts),'vertices',len(bm.faces),'quads',parts,'islands',len(boundary),'boundary edges',
          len(bad),'bad fans',len(hits),'crossings',len(dups),'duplicates', flush=True)
    print('SIZE',round(area,3),'m²',round(len(bm.faces)/area,2),'quads/m²',
          'median edge mm',round(median(lengths)*1000,2),'angles',min(angles),max(angles), flush=True)
    def coords(f):
        return [tuple(round(x*1000) for x in v.co) for v in f.verts]
    for i,j in hits[:6]:
        print('HIT',coords(bm.faces[i]),coords(bm.faces[j]))
    print('FANS',[tuple(v.co) for v in bad[:6]])
    for i in set(i for a,i in angles if a<17 or a>163):
        print('ANGLE',i,coords(bm.faces[i]))
    assert all(len(f.verts)==4 and f.calc_area() > 1e-7 for f in bm.faces)
    assert parts == 1 and not (bad or hits or dups)
    # Bottom, bellows, 10 side windows, 2 doors, 2 windshields, equipment bay.
    chi = len(bm.verts)-len(bm.edges)+len(bm.faces)
    assert chi == (2-17 if data == mesh else 2*(2-17)), chi
    assert all(e.is_boundary or e.is_contiguous for e in bm.edges)
    bm.free()


audit(mesh)
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.unwrap(method='ANGLE_BASED',margin=.002)
bpy.ops.mesh.select_all(action='DESELECT')
bpy.ops.object.mode_set(mode='OBJECT')
# Give the sheet metal real thickness on export, while retaining the
# lightweight welded quad cage for editing.
skin = body.modifiers.new("Толщина листа • 2 мм","SOLIDIFY")
skin.thickness = .002
skin.offset = -1
skin.use_even_offset = True
bpy.context.view_layer.update()
audit(body.evaluated_get(bpy.context.evaluated_depsgraph_get()).data)

focus = Vector((0,-5.21,.8))
view = Vector((-7,-5,2.95))


def studio(shading):
    shading.light = 'STUDIO'
    shading.studio_light = 'paint.sl'
    shading.color_type = 'OBJECT'
    shading.show_cavity = True
    shading.cavity_type = 'BOTH'
    shading.curvature_ridge_factor = 1.15
    shading.curvature_valley_factor = 1.35
    shading.show_object_outline = True


for area in bpy.context.screen.areas:
    if area.type == 'VIEW_3D':
        space = area.spaces.active
        space.region_3d.view_distance = 10.1
        space.region_3d.view_rotation = view.to_track_quat('Z','Y')
        space.region_3d.view_location = focus
        space.region_3d.view_perspective = 'ORTHO'
        space.overlay.show_floor = False
        space.overlay.show_axis_x = space.overlay.show_axis_y = False
        space.overlay.show_cursor = False
        space.overlay.show_stats = True
        space.clip_start = .01
        studio(space.shading)
scene.unit_settings.system = 'METRIC'
scene.view_settings.view_transform = 'Standard'
scene.world = bpy.data.worlds.new("Studio")
scene.world.color = (.09,.115,.15)
scene.render.engine = 'BLENDER_WORKBENCH'
scene.render.resolution_x = 1920
scene.render.resolution_y = 1080
scene.render.resolution_percentage = 100
studio(scene.display.shading)
scene.display.shading.background_type = 'WORLD'
bpy.context.preferences.filepaths.save_version = 0
body.select_set(False)
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Ikarus-280-Front.blend'),compress=True)
body.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(OUT/'Ikarus-280-Front.fbx'),use_selection=True,
                         axis_forward='-Z',axis_up='Y',use_mesh_modifiers=True,
                         bake_space_transform=True,add_leaf_bones=False,bake_anim=False)
# Inspection cameras and topology lines exist only during preview rendering.
camera = bpy.data.objects.new('Preview',bpy.data.cameras.new('Preview'))
scene.collection.objects.link(camera)
scene.camera = camera
camera.data.type = 'ORTHO'


def render(label,d,scale):
    camera.data.ortho_scale = scale
    camera.location = focus + Vector(d).normalized()*16
    camera.rotation_euler = Vector(d).to_track_quat('Z','Y').to_euler()
    scene.render.filepath = str(OUT/(label+'.png'))
    bpy.ops.render.render(write_still=True)


render('Front',view,9.95)
render('Driver',(7,4.5,2.6),9.95)
scene.render.resolution_y = 720
render('Doors',(-1,0,0),9.45)
render('Left',(1,0,0),9.45)
scene.render.resolution_y = 1080
wire = bpy.data.curves.new('Edge loops','CURVE')
wire.dimensions = '3D'
wire.bevel_depth = .0024
wire.bevel_resolution = 0
for e in mesh.edges:
    spline = wire.splines.new('POLY')
    spline.points.add(1)
    for p,i in zip(spline.points,e.vertices):
        p.co = (*mesh.vertices[i].co,1)
lines = bpy.data.objects.new('Wire',wire)
scene.collection.objects.link(lines)
lines.color = (.005,.01,.016,1)
body.color = (.42,.55,.65,1)
render('Front-Wire',view,9.95)
