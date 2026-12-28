"""Blender 4.4, run with blender -b --factory-startup -P Tools/Ikarus/refit_front.py -- --light
Use -- --rear for the trailer and combined preview, using the existing v3 front.
Omit --light for the dense v2 mesh. An optional source FBX follows --.
"""
import sys
from pathlib import Path
from math import atan2, sin, cos, pi, sqrt, hypot, radians, degrees
from statistics import median

import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OUT = Path(__file__).resolve().parents[2] / "Artifacts/Ikarus/Refit"
args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
rear = '--rear' in args
light = rear or '--light' in args
if rear:
    OUT = OUT / 'Rear'
elif light:
    args.remove('--light')
    OUT = OUT / "Light"
filename = "Ikarus-280-Front-v3" if light else "Ikarus-280-Front-v2"
if rear:
    filename = "Ikarus-280-Rear"
    front_path = OUT.parent / "Light/Ikarus-280-Front-v3.blend"
OUT.mkdir(exist_ok=True, parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.name = "Икарус-280 • задняя секция" if rear else "Икарус-280 • передняя секция"
# Work in mm. Station increases from nose to bellows. Blender -Y is forward,
# +X is driver's side. Origin is the turntable in the ArticulatedBus rig.
NOSE = 6940 if rear else 9560
END = NOSE-860
START = 180 if rear else 340
direction = -1 if rear else 1
vertices, faces, indices = [], [], {}
groups = {}


def point(p):
    key = tuple(round(v, 4) for v in p)
    if key not in indices:
        indices[key] = len(vertices)
        vertices.append((key[0] / 1000, direction*(key[1] - NOSE) / 1000, key[2] / 1000))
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


# Take robust measurements on both sides of the actual supplied FBX. Its
# scan is unit length and has door geometry mirrored onto the driver side.
# Rebuild the skin on clean section lines, discarding the scan afterwards.
import numpy as np
if rear:
    source=front_path
    # Same cleaned header and roof profile as the measured front v3.
    upper=1161
else:
    source = (Path(args[0]) if args else
              Path.home() / 'Downloads' / 'tripo_convert_fed1e9ac-652b-49c3-b4ad-d6e7fa097df7.fbx')
    bpy.ops.import_scene.fbx(filepath=str(source),use_anim=False)
    points = np.array([ob.matrix_world @ v.co for ob in scene.objects
                       if ob.type=='MESH' for v in ob.data.vertices])
    x,y,z = points.T
    x = abs(x)
    y = y-y.min()
    def section(h):
        slab = (abs(z-h)<.006)
        flank = x[slab & (y>.08) & (y<.52) & (x>.08)]
        front = y[slab & (x<.07) & (y<.035)]
        return np.median(flank), np.median(front)

    belt, base = section(.11)
    header, brow = section(.19)
    # Map nose rake and upper-body taper to a 2.5 m bus. Blend the cab width
    # with the frontal elevation (top/belt = 0.94), independent of mirror stems.
    rake = round((brow-base)*12300)
    upper = round(1230*(.94+header/belt)/2)
    assert 145 < rake < 230 and 1140 < upper < 1195
    print("Tripo datum: header half-width, screen rake",upper,rake)
    for ob in list(scene.objects):
        bpy.data.objects.remove(ob,do_unlink=True)
    bpy.data.orphans_purge(do_recursive=True)

seams=set()
reveal_cuts=set()
def crease(a,b):
    seams.update(range(len(faces),len(faces)+len(a)-1))
    strip(a,b)


# Heights and stations on the structural envelope. Width changes across
# the waist, the side pressing below the windows, and the rolled sill.
def width(h):
    if light and h>=-135:
        return sample(h,[(825,1231),(1930,upper),(1974,upper-2),(2025,upper-4)]) if h>825 else 1231
    return sample(h,[(-600,1175),(-565,1203),(-500,1213),(-320,1227),
                     (-135,1231),(110,1231),(265,1230),(290,1230),
                     (334,1230),(480,1232),(615,1230),
                     (733,1227),(755,1227),(801,1226),
                     (825,1225),(1930,upper),(1974,upper-2),(2025,upper-4)])


def side(sign,s,h,depth=0):
    if light:
        return (sign*(width(h)-depth),s,h)
    # Terminate both stampings short of the hinge pillars and front corner.
    relief=sample(h,[(290,0),(301,-6),(322,-6),(334,0),(755,0),
                     (767,9),(789,9),(801,0)]) if 290<h<801 else 0
    dist=min(s-340,END-s)
    if sign<0:
        dist=min(dist,max(s-1590,0),max(4430-s,s-5680,0))
    return (sign*(width(h)-depth+relief*min(1,dist/60)),s,h)


def perimeter(us,hs):
    n,m = len(us)-1,len(hs)-1
    return ([(i,0) for i in range(n)] + [(n,j) for j in range(m)] +
            [(i,m) for i in range(n,0,-1)] + [(0,j) for j in range(m,0,-1)] + [(0,0)])


def opening(label,surface,us,hs,margins,radius,depth,rounded=False):
    # Each opening is lofted from a rail to a pressed reveal and a flat
    # seat. Four segments per quarter circle on the side glazing.
    left,right,low,high=margins
    path=perimeter(us,hs)
    rows=[[surface(us[i],hs[j],0) for i,j in path]]
    # The low-density cage keeps the original aperture perimeter and depth.
    returns = [(0,0),(17,depth)] if light else [(0,0),(7,5),(11,depth-9),(17,depth)]
    for inset,d in returns:
        r=radius-inset
        def pos(axis,index,a,b):
            k = 2 if rounded else 1
            start,end=axis[0]+a+inset,axis[-1]-b-inset
            if index < k:
                return start,1,index
            if index > len(axis)-1-k:
                return end,-1,len(axis)-1-index
            # Keep all straight runs parallel to the bordering grid; absorb
            # differences only close to the curved corners.
            t=(axis[index]-axis[k])/(axis[-k-1]-axis[k])
            t0,t1 = start+r,end-r
            q=t0+t*(t1-t0)
            w=min(1,(index-k)/3,(len(axis)-1-index-k)/3)
            return q*(1-w)+axis[index]*w,0,0
        row=[]
        for i,j in path:
            u,du,ix=pos(us,i,left,right)
            v,dv,iy=pos(hs,j,low,high)
            if du and dv:
                angle=pi/4+(ix-iy)*pi/8
                u+=du*r*(1-cos(angle))
                v+=dv*r*(1-sin(angle))
            row.append(surface(u,v,d))
        rows.append(row)
    grid(rows)
    # Separate the return into strips at the four radiused corners.
    seat = 1 if light else 2
    for p,q in zip(rows[seat],rows[seat][1:]):
        reveal_cuts.add(tuple(sorted([point(p),point(q)])))
    for n,(i,j) in enumerate(path):
        if i in (0,len(us)-1) and j in (0,len(hs)-1):
            for a,b in zip(rows[seat:],rows[seat+1:]):
                reveal_cuts.add(tuple(sorted([point(a[n]),point(b[n])])))
    groups[label]=list(map(point,rows[-1][:-1]))


# Regular stations on both sides, with closer edge support at the pillars.
right=[340,1590,3010,4430,5680,7190,END]
left=[340,1220,2720,4220,5680,7190,END]
# Equal counts on either side of the roof. Each side can follow its
# own pillars without propagating their control loops to the opposite side.
tail=[5680,5738,5788,5970,6160,6350,6540,6730,6910,7082,7140,7190,
      7248,7298,7440,7580,7720,7860,8000,8140,8280,8420,8580,8642,END]
passenger=[340,414,598,790,970,1150,1330,1510,1590,1648,1698,1740,
           1920,2100,2280,2460,2610,2760,2902,2952,3010,3068,3118,3180,
           3350,3520,3690,3860,4020,4180,4322,4372,4430,4510,4690,4870,
           5050,5230,5410,5598]+tail
driver=[340,398,448,640,865,1112,1162,1220,1278,1328,1520,1740,
        1920,2100,2280,2460,2612,2662,2720,2778,2828,3000,3180,3370,
        3560,3750,3940,4112,4162,4220,4278,4328,4430,4620,4810,5000,
        5190,5380,5572,5622]+tail
assert len(passenger)==len(driver)
skirt=[-600,-535,-500,-390,-320,-214,-95,20,110,190,265]
waist=skirt+[290,301,322,334,480,615,670,715,755,767,789,801,825]
windows=[825,885,940,1090,1240,1390,1540,1600,1645,1700,1750,1820,1875,1930]
if light:
    # Span the flat panels, retaining support for each corner of the glass.
    tail=[5680,5738,5788,6230,6660,7082,7140,7190,
          7248,7298,7470,7660,7860,8060,8260,8420,8580,8642,END]
    passenger=[340,414,745,960,1180,1510,1590,1648,1698,1740,1970,2210,2460,2700,2902,
               2952,3010,3068,3118,3180,3360,3560,3950,4322,4372,4430,4510,4780,5050,5598]+tail
    driver=[340,398,448,725,987,1037,1095,1220,1278,1328,1740,1970,2210,2460,2612,
            2662,2720,2778,2828,3180,3650,4112,4162,4220,4278,4328,4430,
            4960,5572,5622]+tail
    assert len(passenger)==len(driver)
    skirt=[-600,-535,-320,-95,20,110,265]
    waist=skirt+[334,480,615,670,715,825]
    windows=[825,885,940,1270,1600,1645,1700,1750,1820,1875,1930]
if rear:
    # Coordinates are from the tail towards the turntable. The last axle
    # sits 2440 mm from the tail. Preserve the prefab's exact wheel centre.
    right=[180,560,1720,3260,4810,END]
    left=[180,1650,3120,4600,END]
    passenger=[180,238,288,452,502,560,635,965,1350,1640,1720,
               1778,1828,2030,2230,2440,2650,2860,3050,3160,3202,3260,
               3318,3368,3790,4240,4702,4752,4810,4885,5280,5640,6000,END]
    driver=[180,238,288,620,960,1120,1260,1542,1592,1650,1720,1765,
            1950,2180,2440,2680,2870,3012,3062,3120,3160,3228,
            3660,4090,4492,4542,4600,4658,4708,5120,5550,5972,6022,END]
    # The fore/aft edges of the arch must be present in both side grids.
    assert len(passenger)==len(driver)
heights=waist+windows[1:]+[1974,2025]
# A separate frontal parameterization avoids carrying the fine swage cuts
# into the expansive flat areas of the bonnet.
def interval(a,b):
    return stations[stations.index(a):stations.index(b)+1]


def arch(sign,axle):
    # A shallow superellipse matches the flatter crown of the FBX wheel cut.
    ss=interval(axle-720,axle+720)
    border=([(ss[0],h) for h in skirt[:-1]]+[(s,265) for s in ss]+
            [(ss[-1],h) for h in reversed(skirt[:-1])])
    profile=([(658,565,0),(611,528,19),(599,517,-43)] if light else
             [(658,565,0),(638,548,11),(611,528,19),(605,522,14),(599,517,-43)])
    rows=[[] for _ in range(len(profile)+1)]
    spring=skirt.index(-320)
    for j,(s,h) in enumerate(border):
        dx,dy=(s-axle)/720,max(0,h+320)/585
        if light and dy>0:
            # Redistribute rim vertices by angle. Leave the wing grid intact.
            span=len(border)-1-2*spring
            t=pi*(1-(j-spring)/span)
            theta=atan2(dy,dx)
            angle=theta+max(-.09,min(.09,.55*(t-theta)))*abs(cos(theta))**2
            dx,dy=cos(angle),sin(angle)
        length=(abs(dx)**2.55+dy**2.55)**(1/2.55)
        rows[0].append(side(sign,s,h))
        for ring,(rx,ry,rise) in enumerate(profile,1):
            u,v=axle+rx*dx/length,-320+ry*dy/length if dy else h
            rows[ring].append(side(sign,u,v,-rise))
    grid(rows)
    groups[f"Arch {sign:+} {axle}"]=list(map(point,rows[-1]))
    return ([r[0] for r in rows],[r[-1] for r in rows])


def hatch(sign,a,b):
    # Continuous sheet with a recessed stamped shut line, not stacked planes.
    ss=interval(a,b)
    hh=skirt[1:skirt.index(20)+1] if light else skirt[1:]
    path=perimeter(ss,hh)
    def gridline(values,offset):
        return [values[0]+offset+(v-values[0])*(1-2*offset/(values[-1]-values[0]))
                for v in values]
    rows=[]
    folds=([(0,0),(13,0),(18,6),(25,1)] if light else
           [(0,0),(12,0),(16,7),(21,7),(25,1)])
    for pad,depth in folds:
        us,vs=gridline(ss,pad),gridline(hh,pad)
        rows.append([side(sign,us[i],vs[j],depth) for i,j in path])
    strip(rows[0],rows[1])
    crease(rows[1],rows[2])
    if not light:
        crease(rows[2],rows[3])
    strip(rows[-2],rows[-1])
    grid([[side(sign,u,v,1) for u in us] for v in vs])


axles=[2440] if rear else [2460,7860]
door_indices=(1,4) if rear else (0,3)
edges={}
for sign in [-1,1]:
    stations=passenger if sign<0 else driver
    def panel(s,h,d):
        return side(sign,s,h,d)

    bounds=right if sign<0 else left
    for i,(a,b) in enumerate(zip(bounds,bounds[1:])):
        if light and not rear and sign>0 and i==0:
            # 125 mm of full-width pillar in addition to the two reveals.
            grid([[panel(s,h,0) for s in (1095,1220)] for h in windows])
            b=1095
        ss=interval(a,b)
        if sign<0 and i in door_indices:
            opening(f"Door {(4 if i==1 else 3) if rear else (1 if i==0 else 2)}",panel,ss,heights[:-4],
                    (33,33,26,28),50,87)
            grid([[panel(s,h,0) for s in ss] for h in heights[-5:-2]])
        else:
            opening(f"Side glazing {sign:+} {i+1}",panel,ss,windows,
                    (21,21,24,24),78,42,True)
    grid([[panel(s,h,0) for s in stations] for h in heights[-3:]])
    for axle in axles:
        edges[sign,axle]=arch(sign,axle)
    hatches=([(3180,4430),(5680,7140)] if sign<0 else
             [(340,1740),(3180,4430),(4430,5680),(5680,7140)])
    if rear:
        hatches=([(3160,4810)] if sign<0 else [(180,1720),(3160,4600),(4600,END)])
    for a,b in hatches:
        hatch(sign,a,b)
    for a,b in zip(stations,stations[1:]):
        if sign<0 and any(bounds[i]<=a<bounds[i+1] for i in door_indices):
            continue
        wheel=any(c-720<=a<c+720 for c in axles)
        service=any(l<=a<r for l,r in hatches)
        if service:
            grid([[panel(s,h,0) for s in [a,b]] for h in skirt[:2]])
        bottom=265 if wheel else (20 if light else 265) if service else -600
        grid([[panel(s,h,0) for s in [a,b]] for h in waist if h>=bottom])

# The side-to-nose sweep contracts as it rises to the leaned windscreen.
flat=980
half=[0,68,124,251,385,525,672,810,904,flat]
if light:
    half=[0,68,124,430,715,flat]
if rear:
    half=[0,185,309,375,550,630,805,flat]
full=[-u for u in half[:0:-1]]+half
def nose(x,h):
    if rear:
        return 16*(x/flat)**2 + sample(h,[(-600,70),(-535,32),(-320,12),
            (-95,2),(265,0),(615,0),(753,0),(775,-9),(800,-9),(825,3),(2025,56)])
    bow=29*(x/flat)**2
    return bow+sample(h,[(-600,152),(-565,103),(-500,72),(-390,61),
                         (-214,45),(190,16),(265,2),(480,0),(615,10),
                         (1700,10+rake),(1820,9+rake),(2025,9+rake)])


def end_surface(u,h,d=0):
    sign=-1 if u<0 else 1
    if light and not rear and abs(u)>=flat+200 and h in (-95,110):
        h+=(-95 if h==-95 else 80)*(1-(abs(u)-flat-200)/120)
    if abs(u)<=flat:
        return (u,nose(u,h)+d,h)
    a=(abs(u)-flat)/40*pi/16
    return (sign*(flat+(width(h)-flat-d)*sin(a)),
            START-(START-nose(flat,h)-d)*cos(a),h)


# Bring the surrounding skin close to the lamp and plate flanges
# without carrying any extra transverse cuts into the wheel arches.
lamp_rows=[-190,-103,-25,49,139]
plate_rows=[-192,-104,10,140,226]
def front(u,h,d=0):
    if rear and h in (670,715):
        h+=(83 if h==670 else 85)*min(1,(1300-abs(u))/200)
    if rear and -320<=h<=265:
        levels=[-320,-95,20,110,265]
        if h in levels:
            j=levels.index(h)
            h=sample(abs(u),[(0,plate_rows[j]),(375,plate_rows[j]),
                             (550,lamp_rows[j]),(1140,lamp_rows[j]),(1300,h)])
    return end_surface(u,h,d)


def us(bays):
    a=half+[flat+40*i for i in range(1,bays+1)]
    return [-u for u in a[:0:-1]]+a


if rear:
    # Single uninterrupted rear window. The two open lower pockets receive
    # the horizontal three-lamp units later. No glass or lamp meshes.
    back_window = heights[heights.index(825):]
    opening("Rear glazing",front,us(5),back_window,(31,31,29,25),91,45,True)
    # The sill crease is a shallow pressing in the steel skin.
    for a,b in zip(heights,heights[1:]):
        if a >= 825:
            start=5
        elif a >= 265 or b <= -320:
            grid([[front(u,h) for u in us(8)] for h in (a,b)])
            continue
        else:
            start=4
            for sign in (-1,1):
                grid([[front(sign*u,h) for u in [375,550]] for h in (a,b)])
        for sign in (-1,1):
            grid([[front(sign*(flat+40*i),h) for i in range(start,9)] for h in (a,b)])

    lamps=[550,630,805,flat,1020,1060,1100,1140]
    levels=[-320,-95,20,110,265]
    for sign in (-1,1):
        def rear_lamp(u,h,d):
            return end_surface(sign*u,h,d)
        opening(f"Tail lamp bay {sign:+}",rear_lamp,lamps,lamp_rows,(26,21,42,48),43,58)

    # Recessed number plate pressing, with a folded eyebrow and solid back.
    ux=[-375,-309,-185,0,185,309,375]
    rows=[]
    for pad,low,high,d in [(0,-320,265,0),(12,-150,184,0),(25,-137,168,12),
                           (39,-123,139,47)]:
        xx=[u*(1-pad/375) for u in ux]
        zz=plate_rows if not pad else [low,low+46,10,high-40,high]
        row=[]
        for i,j in perimeter(xx,zz):
            u,h=xx[i],zz[j]
            if j in (0,4) and i in (0,6) and pad:
                u+=12 if i==0 else -12
                h+=12 if j==0 else -12
            row.append(end_surface(u,h,d))
        rows.append(row)
    grid(rows)
    # Match the rounded corners of the final inset.
    plate=[[end_surface(u,h,47) for u in xx] for h in zz]
    for p,(i,j) in zip(rows[-1],perimeter(xx,zz)):
        plate[j][i]=p
    grid(plate)
else:
    # Lower valance and recessed aperture for the whole removable grille/light unit.
    bay=skirt.index(-320)
    grid([[front(u,h) for u in us(8)] for h in skirt[:bay+1]])
    bay_heights=[-320,-190,20,190,265] if light else skirt[bay:]
    opening("Lamp and grille bay",front,us(5),bay_heights,(20,20,77,36),55,75)
    # Bonnet metal: a fine seam around the broad detachable service panel.
    band=heights[heights.index(265):heights.index(615)+1]
    rows=[]
    for pad,depth in [(0,0),(11,0),(15,6),(20,6),(24,1)]:
        xx=[u*(1-pad/flat) for u in full]
        zz=[265+pad+(h-265)*(1-2*pad/350) for h in band]
        rows.append([front(xx[i],zz[j],depth) for i,j in perimeter(full,band)])
    strip(rows[0],rows[1])
    crease(rows[1],rows[2])
    crease(rows[2],rows[3])
    strip(rows[3],rows[4])
    grid([[front(u,h,1) for u in xx] for h in zz])

    # Narrow centre mullion, panoramic windscreen and the independent route box.
    for sign in [-1,1]:
        def wind(u,h,d):
            return front(sign*u,h,d)
        opening(f"Windscreen {sign:+}",wind,half+[1020,1060,1100,1140,1180,1220],
                heights[heights.index(615):heights.index(1700)+1],(13,25,22,20),78,43,True)
        for a,b in zip(heights,heights[1:]):
            if a < -320:
                continue
            start=5 if a<265 else 0 if a<615 else 6 if a<1700 else 5
            grid([[wind(flat+40*i,h,0) for i in range(start,9)] for h in (a,b)])
    opening("Route box",front,us(5),heights[heights.index(1700):],(26,26,23,27),64,51,True)

# Rolled eaves and pressed roof, transitioning continuously into the brow.
rail=[(upper-4,2025),(upper-10,2051),(upper-27,2078),(upper-56,2099),
      (upper-94,2110),(1030,2116)]
if light:
    rail=[rail[i] for i in [0,2,3,5]]
def crown(x):
    return 40*(1-(x/flat)**2)


def roof(s):
    return ([(-x,s,h) for x,h in rail]+[(x,s,2116+crown(x)) for x in full]+
            [(x,s,h) for x,h in reversed(rail)])


# Redistribute stations across the roof crown so pole support does not
# bunch a series of short edges all the way across the bus.
roof_rows=[]
for i,(a,b) in enumerate(zip(passenger,driver)):
    row=[]
    for x,s,h in roof(a):
        u=(x+rail[0][0])/(2*rail[0][0])
        t=a+(b-a)*u
        uniform=START+(END-START)*i/(len(passenger)-1)
        w=.85*(1-abs(2*u-1)**2)
        row.append((x,t+(uniform-t)*w,h))
    roof_rows.append(row)
grid(roof_rows)
def cap(x,k):
    t=(rail[0][0]-rail[k][0])/(rail[0][0]-1030)
    return (x,nose(x,2025)*(1-t)+(START-50)*t,rail[k][1]+t*crown(x))


grid([[cap(x,k) for x in full] for k in range(len(rail))])
strip([cap(x,len(rail)-1) for x in full],[(x,START,2116+crown(x)) for x in full])
for sign in [-1,1]:
    rows=[]
    for k,(w,h) in enumerate(rail):
        start=cap(flat,k)[1]
        row=[]
        for i in range(9):
            # Ease the last two rail loops into the corner's radial cap.
            ease = (4.2 if i%2 else 0)*max(0,k-len(rail)+3)/2
            row.append((sign*(flat+(w-flat+ease)*sin(i*pi/16)),
                        START-(START-start+ease)*cos(i*pi/16),h))
        rows.append(row)
    grid(rows)
    centre=(sign*flat,START,2116)
    for i in range(0,8,2):
        a,b,c=rows[-1][i:i+3]
        strip([a,b],[centre,c])

# Return to the bus's existing octagonal articulation ring. A shallow sill
# remains open underneath, and the rear section stays a separate asset.
outer=roof(END)
seat=[(-x,END,h) for x,h in [(1050,1955),(1035,1970),(1020,1985),(1000,1985),(972,1985),(940,1985)]]
if light:
    seat=[seat[i] for i in [0,2,3,5]]
seat += [(x*900/flat,END,1985) for x in full]
seat += [(-x,s,h) for x,s,h in reversed(seat[:len(rail)])]
strip(outer,seat)
portal=[point(p) for p in seat]
for sign in [-1,1]:
    start = heights.index(-95)
    inner=[(sign*1115,END,h) for h in heights[:start]]
    inner += [(sign*1020,END,-18),(sign*1020,END,105),(sign*1115,END,200)]
    inner += [(sign*1115,END,sample(h,[(190,244),(334,334),(1540,1540),
                     (1700,1660),(1820,1760),(1875,1798),(1930,1830),(1974,1860),
                     (2025,1890)])) for h in heights[start+3:]]
    inner[-4:]=[(sign*x,END,h) for x,h in
                [(1115,1890),(1090,1915),(1070,1935),(1050,1955)]]
    strip([side(sign,END,h) for h in heights],inner)
    portal.extend(map(point,inner[start+1:-1]))
grid([[(x*1020/flat,END,h) for x in full] for h in [-18,105]])
portal.extend([point((x*1020/flat,END,105)) for x in full[1:-1]])
groups["Bellows seat"]=portal

# Close the folded rocker lips into each wheel arch using its actual perimeter.
for sign in [-1,1]:
    stations=passenger if sign<0 else driver
    for a,b in zip([START]+[c+720 for c in axles],[c-720 for c in axles]+[END]):
        path=[side(sign,s,-600) for s in interval(a,b)]
        if a!=START:
            path=edges[sign,a-720][1][-2:0:-1]+path
        if b!=END:
            path+=edges[sign,b+720][0][1:-1]
        lip=[side(sign,s,-600,49) for x,s,h in path]
        if a!=START:
            lip[0]=edges[sign,a-720][1][-1]
        lip[-1]=edges[sign,b+720][0][-1] if b!=END else (sign*1115,END,-600)
        strip(path,lip)
strip([front(u,-600) for u in us(8)],[front(u,-600,49) for u in us(8)])

section_name = "Ikarus 280 • Rear" if rear else "Ikarus 280 • Front"
mesh = bpy.data.meshes.new(section_name+" shell")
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
    if light and e.is_manifold:
        heights_mm = {round(v.co.z*1000) for v in e.verts}
        if heights_mm=={825} and all(abs(v.co.x)>1.21 for v in e.verts):
            e.smooth = False
        if min(v.co.z for v in e.verts)>=2.024:
            e.smooth = e.calc_face_angle()<radians(42)
    a,b = [v.co for v in e.verts]
    roof_edge = all(abs(v.z-2.025) < 1e-5 for v in (a,b))
    side_edge = all(abs(v.y-direction*(START-NOSE)/1000) < 1e-5 and abs(v.x)>1.14 for v in (a,b))
    e.seam = tuple(sorted(v.index for v in e.verts)) in reveal_cuts or not e.is_manifold or e.calc_face_angle() > radians(50) or roof_edge or side_edge
bm.to_mesh(mesh)
bm.free()
body = bpy.data.objects.new(section_name+" Body",mesh)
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
for label,colour in [("Крыша • слоновая кость",(.87,.82,.71,1)),("Фальцы • тень",(.18,.062,.007,1))]:
    if light and label.startswith("Крыша"):
        continue
    mat = bpy.data.materials.new(label)
    mat.diffuse_color = colour
    mat.roughness = .42
    mesh.materials.append(mat)
for f in mesh.polygons:
    if f.index in seams:
        f.material_index = 1 if light else 2
    elif not light and f.center.z > 1.975 and f.center.y > -9.22:
        f.material_index = 1
body['Reference'] = source.name
body['Origin'] = "Turntable, +Z up and -Y forward"
body['Wheel stations'] = "4.50 m behind pivot" if rear else "7.10 m, 1.70 m from pivot"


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
    for i in set(i for a,i in angles if a<19 or a>162):
        print('ANGLE',i,coords(bm.faces[i]))
    assert all(len(f.verts)==4 and f.calc_area() > 1e-7 for f in bm.faces)
    assert parts == 1 and not (bad or hits or dups)
    # Bottom, bellows, 10 side windows, 2 doors, 2 windshields, equipment bay, route box.
    chi = len(bm.verts)-len(bm.edges)+len(bm.faces)
    # Rear: bottom, portal, 7 side windows, 2 doors, rear glass, 2 lamp bays.
    loops=14 if rear else 18
    assert chi == (2-loops)*(1 if data == mesh else 2), chi
    assert all(e.is_boundary or e.is_contiguous for e in bm.edges)
    bm.free()


audit(mesh)
def uv_layout(target=body,retries=2):
    # Keep seams independent of split normals. Unwrap the export again
    # after baking thickness so the inner skin and cut edges have real UVs.
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.unwrap(method='CONFORMAL',margin=.0006)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True,rotate_method='CARDINAL',shape_method='CONVEX',
                            margin_method='SCALED',margin=.0008)
    bpy.ops.uv.select_all(action='DESELECT')
    bpy.ops.uv.select_overlap(extend=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    data=target.data
    uv=data.uv_layers.active.data
    tri=np.array([[uv[i].uv for i in t.loops] for t in data.loop_triangles])
    area=np.linalg.det(tri[:,1:,:]-tri[:,0:1,:])
    print("UV",sum(l.select for l in uv),"selected after overlap check",
          np.sum(area<=0),"flipped",np.sum(abs(area)<1e-12),"collapsed",
          abs(area).sum()/2,"coverage",flush=True)
    # Offset surfaces at the jambs may need an additional seam at the
    # inside radius after solidifying. Isolate only the affected corners.
    overlap={key for f in data.polygons if uv[f.loop_start].select for key in f.edge_keys}
    if overlap and retries:
        for edge in data.edges:
            if edge.key in overlap:
                edge.use_seam=True
        return uv_layout(target,retries-1)
    assert not overlap and np.min(area)>0
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='DESELECT')
    bpy.ops.object.mode_set(mode='OBJECT')


uv_layout()
# Give the sheet metal real thickness on export, while retaining the
# lightweight welded quad cage for editing.
skin = body.modifiers.new("Толщина листа • 2 мм","SOLIDIFY")
skin.thickness = .002
skin.offset = -1
skin.use_even_offset = True
skin.show_in_editmode = False
bpy.context.view_layer.update()
audit(body.evaluated_get(bpy.context.evaluated_depsgraph_get()).data)

focus = Vector((0,-5.21,.8))
view = Vector((-6,-6.4,1.98))


if rear:
    focus=Vector((0,3.90,.78))
    view=Vector((-7,5.25,2.1))

def studio(shading):
    shading.light = 'STUDIO'
    shading.studio_light = 'paint.sl'
    shading.color_type = 'MATERIAL'
    shading.show_cavity = True
    shading.cavity_type = 'BOTH'
    shading.curvature_ridge_factor = 1.15
    shading.curvature_valley_factor = 1.35
    shading.show_object_outline = True


for area in bpy.context.screen.areas:
    if area.type == 'VIEW_3D':
        space = area.spaces.active
        space.region_3d.view_distance = 8.3 if rear else 10.1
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
def make_mouldings():
    # Keep the sheet planar. These two removable extrusions do not imprint
    # their topology onto the shell, door apertures or service covers.
    verts,polys,slots=[],[],[]
    def run(sign,a,b,z,height,depth,slot):
        # Six-point section, two all-quad end caps. Ends bevel back from the
        # edge of the opening, with no overlapping or coplanar faces.
        h=height/2
        cross=[(.5,-h),(depth-4,-h),(depth,4-h),(depth,h-4),(depth-4,h),(.5,h)]
        first=len(verts)
        for t in (a,b):
            for x,v in cross:
                station=t+(1 if t==a else -1)*max(0,x-3)*.65
                verts.append((sign*(1231+x)/1000,direction*(station-NOSE)/1000,(z+v)/1000))
        for i in range(6):
            j=(i+1)%6
            polys.append([first+i,first+j,first+j+6,first+i+6])
        for k in (first,first+6):
            polys.extend([(k,k+1,k+4,k+5),(k+1,k+2,k+3,k+4)])
        slots.extend([slot]*10)

    for sign in (-1,1):
        above=[(340,8690)] if sign>0 else [(1592,4428),(5682,8690)]
        below=([(340,1910),(3010,7310),(8410,8690)] if sign>0 else
               [(1592,1910),(3010,4428),(5682,7310),(8410,8690)])
        if rear:
            above=[(180,6070)] if sign>0 else [(180,558),(1722,4808)]
            below=([(180,1890),(2990,6070)] if sign>0 else
                   [(180,558),(1722,1890),(2990,4808)])
        for a,b in above:
            run(sign,a,b,800,41,12,0)
        for a,b in below:
            run(sign,a,b,105,58,18,1)

    m=bpy.data.meshes.new(section_name+" mouldings")
    m.from_pydata(verts,[],polys)
    m.update()
    assert not m.validate()
    obj=bpy.data.objects.new(m.name,m)
    scene.collection.objects.link(obj)
    for name,color,metallic in [("Подоконная планка",(.54,.51,.45,1),.85),
                                ("Молдинг • резина",(.013,.014,.017,1),.05)]:
        mat=bpy.data.materials.new(name)
        mat.diffuse_color=color
        mat.metallic=metallic
        mat.roughness=.34
        m.materials.append(mat)
    for poly,slot in zip(m.polygons,slots):
        poly.material_index=slot
    bm=bmesh.new()
    bm.from_mesh(m)
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
    bm.normal_update()
    for e in bm.edges:
        e.seam=e.calc_face_angle()>radians(65)
    assert all(v.is_manifold for v in bm.verts)
    assert all(len(f.verts)==4 for f in bm.faces)
    assert not BVHTree.FromBMesh(bm).overlap(BVHTree.FromPolygons(
        [v.co for v in mesh.vertices],[p.vertices[:] for p in mesh.polygons]))
    bm.to_mesh(m)
    bm.free()
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    uv_layout(obj)
    obj.select_set(False)
    bpy.context.view_layer.objects.active=body
    obj.color=(.28,.32,.36,1)
    return obj


trim=make_mouldings() if light else None

bpy.ops.wm.save_as_mainfile(filepath=str(OUT/(filename+'.blend')),compress=True)
body.select_set(True)
# Preserve the editable cage and the non-destructive modifier in the .blend.
# Bake a temporary copy in memory for the engine and inspection renders.
body.data = mesh.copy()
bpy.ops.object.modifier_apply(modifier=skin.name)
bm=bmesh.new()
bm.from_mesh(body.data)
bm.normal_update()
for e in bm.edges:
    a,b=[v.co for v in e.verts]
    roof_edge = all(abs(v.z-2.025)<.004 for v in (a,b))
    side_edge = all(abs(v.y-direction*(START-NOSE)/1000)<.004 and abs(v.x)>1.14 for v in (a,b))
    e.seam = e.seam or e.calc_face_angle()>radians(50) or roof_edge or side_edge
bm.to_mesh(body.data)
bm.free()
uv_layout()
if trim:
    trim.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(OUT/(filename+'.fbx')),use_selection=True,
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


render('Rear' if rear else 'Front',view,8.35 if rear else 9.95)
render('Driver',(7,-4.5*direction,1.7),8.35 if rear else 9.95)
render('Portal',(7,4.5*direction,2.6),8.35 if rear else 9.95)
scene.render.resolution_x = 1250
scene.render.resolution_y = 1250
render('Tail' if rear else 'Nose',(0,-direction,0),3.12)
scene.render.resolution_x = 1920
scene.render.resolution_y = 720
render('Doors',(-1,0,0),7.8 if rear else 9.45)
render('Left',(1,0,0),7.8 if rear else 9.45)
scene.render.resolution_y = 1080
scene.display.shading.color_type = 'OBJECT'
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
render('Rear-Wire' if rear else 'Front-Wire',view,8.35 if rear else 9.95)
if light:
    scene.render.resolution_y=720
    camera.data.clip_end=16.1
    render('Side-Wire',(-1,0,0),7.8 if rear else 9.45)

if rear:
    # Reload both editable meshes, not the solidified copies made for FBX.
    bpy.ops.wm.open_mainfile(filepath=str(OUT/(filename+'.blend')))
    scene=bpy.context.scene
    scene.name="Икарус-280 • кузов"
    def collection(label):
        col=bpy.data.collections.new(label)
        scene.collection.children.link(col)
        return col

    tractor=collection("01 • Передняя секция")
    joint=collection("02 • Временная гармошка")
    trailer=collection("03 • Задняя секция")
    for obj in list(scene.objects):
        scene.collection.objects.unlink(obj)
        trailer.objects.link(obj)
    with bpy.data.libraries.load(str(front_path),link=False) as (available,loaded):
        loaded.objects=list(available.objects)
    for obj in loaded.objects:
        tractor.objects.link(obj)
        for slot in obj.material_slots:
            mat=slot.material
            original=bpy.data.materials.get(mat.name.removesuffix('.001'))
            if (original and tuple(original.diffuse_color)==tuple(mat.diffuse_color)
                    and original.roughness==mat.roughness and original.metallic==mat.metallic):
                slot.material=original

    # Eight-point fabric seat of BusBellows. The end rings stay on the
    # actual mating planes. Keep the central passage empty.
    seat_profile=[(1115,200),(1115,1890),(1020,1985),(-1020,1985),
                  (-1115,1890),(-1115,200),(-1020,105),(1020,105)]
    ridge_profile=[(1207,163),(1207,1927),(1057,2077),(-1057,2077),
                   (-1207,1927),(-1207,163),(-1057,13),(1057,13)]
    folds=10
    fabric=[]
    pleats=[]
    for i in range(2*folds+1):
        for k,(x,z) in enumerate(ridge_profile if i%2 else seat_profile):
            fabric.append((x*.001,-.86+i*.86/folds,z*.001))
            if i:
                a=(i-1)*8+k
                b=(i-1)*8+(k+1)%8
                pleats.append((a,a+8,b+8,b))

    for col,direction in [(tractor,-1),(trailer,1)]:
        obj=next(o for o in col.objects if 'Body' in o.name)
        seat_id=obj.vertex_groups['Bellows seat'].index
        targets=[v.co for v in obj.data.vertices if any(g.group==seat_id for g in v.groups)]
        for x,z in seat_profile:
            expected=Vector((x*.001,.86*direction,z*.001))
            assert min((v-expected).length for v in targets)<1e-5,expected
    print('Joint verified: 16 matched corners',flush=True)
    rubber=bpy.data.materials.new('Гармошка • графит')
    rubber.diffuse_color=(.038,.046,.054,1)
    rubber.roughness=.83
    fabric_mesh=bpy.data.meshes.new("Bellows • draft")
    fabric_mesh.from_pydata(fabric,[],pleats)
    fabric_mesh.update()
    assert not fabric_mesh.validate()
    placeholder=bpy.data.objects.new("Bellows • временная",fabric_mesh)
    joint.objects.link(placeholder)
    fabric_mesh.materials.append(rubber)
    placeholder['Temporary']=True
    placeholder['Folds']=folds
    uv=fabric_mesh.uv_layers.new(name='Bellows UV')
    cross_lengths=[0.]
    for k,(x,z) in enumerate(seat_profile):
        u,v=seat_profile[(k+1)%8]
        cross_lengths.append(cross_lengths[-1]+hypot(u-x,v-z))
    for edge in fabric_mesh.edges:
        edge.use_seam=all(i%8==0 for i in edge.vertices)
    for poly in fabric_mesh.polygons:
        i,k=divmod(poly.index,8)
        for loop,(r,c) in zip(poly.loop_indices,((i,k),(i+1,k),(i+1,k+1),(i,k+1))):
            uv.data[loop].uv=(.01+.98*r/(folds*2),.01+.98*cross_lengths[c]/cross_lengths[-1])
    focus=Vector((0,-1.31,.78))
    view=Vector((-8,5.6,2.52))
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            region=area.spaces.active.region_3d
            region.view_distance=18.6
            region.view_rotation=view.to_track_quat('Z','Y')
            region.view_location=focus
    bpy.context.view_layer.objects.active=next(o for o in trailer.objects if 'Body' in o.name)
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Ikarus-280-Assembly.blend'),compress=True)

    camera=bpy.data.objects.new('Preview',bpy.data.cameras.new('Preview'))
    scene.collection.objects.link(camera)
    scene.camera=camera
    camera.data.type='ORTHO'
    scene.render.resolution_x=2400
    scene.render.resolution_y=1080
    render('Assembly',view,16.9)
    render('Assembly-Front',(8,-5.6,2.52),16.9)
    scene.render.resolution_y=560
    camera.data.clip_end=16.1
    render('Assembly-Right',(-1,0,0),17.6)
    render('Assembly-Left',(1,0,0),17.6)
