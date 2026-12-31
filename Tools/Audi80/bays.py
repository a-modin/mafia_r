"""Engine bay and carpeted boot. Castings and plumbing use metres in body frame.
Photographs of the 1990 1.8 S at netclassic.it/modello/81962bd256b255ef102805d36aab461652479180
for equipment locations. Single-point injection, round air cleaner. Omit retrofit LPG.
"""
import bpy,bmesh,sys,json
from math import cos,sin,pi
from pathlib import Path
from mathutils import Vector as V
sys.path.insert(0,str(Path(__file__).parent))
from layout import out
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
def material(key,rgb,m=0,r=.4):
    mat=bpy.data.materials.new(key)
    mat.diffuse_color=(*rgb,1);mat.metallic=m;mat.roughness=r
    return mat
paint=material('Paint',(.205,.021,.043),.47,.236)
rub=material('Gasket',(.011,.013,.017),.03,.5)
black=material('Graphite ABS',(.034,.035,.038),.08,.384)
steel=material('Aged alloy',(.224,.219,.209),.54,.376)
cast=material('Casting',(.108,.10,.086),.44,.515)
nylon=material('Nylon tank',(.715,.645,.44),.012,.29)
blue=material('Blue lid',(.057,.147,.31))
yellow=material('Service cap',(.99,.48,.012))
carpet=material('Boot carpet',(.045,.044,.043),0,.87)
stats={}
def start():
    global bm,slots
    bm=bmesh.new();slots=[]
def face(vs,m,smooth=False):
    if m not in slots:slots.append(m)
    f=bm.faces.new(vs);f.material_index=slots.index(m);f.smooth=smooth
def ring(points):return [bm.verts.new(p) for p in points]
def bridge(a,b,m,smooth=True):
    for i in range(len(a)):face([a[i-1],a[i],b[i],b[i-1]],m,smooth)
def finish(name,center):
    for v in bm.verts:v.co-=V(center)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    assert all(e.is_manifold and e.is_contiguous for e in bm.edges),name
    assert all(f.calc_area()>1e-10 for f in bm.faces),name
    mesh=bpy.data.meshes.new(name)
    for m in slots:mesh.materials.append(m)
    bm.to_mesh(mesh);bm.free();mesh.update()
    obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj);obj.location=center
    stats[name]=sum(len(p.vertices)-2 for p in mesh.polygons)
    print(name,stats[name])
tau=2*pi
def loft(rows,m,smooth=False):
    prev=None
    for points in rows:
        row=ring(points)
        if prev:bridge(prev,row,m,smooth)
        else:face(row,m)
        prev=row
    face(prev,m)
def box(c,size,m,b=0):
    def section(k):
        x,y=size[0]/2-k,size[1]/2-k
        r=b-k
        if not b:return [(-x,-y),(-x,y),(x,y),(x,-y)]
        return [(-x+r,-y),(-x,-y+r),(-x,y-r),(-x+r,y),(x-r,y),(x,y-r),(x,-y+r),(x-r,-y)]
    h=size[2]/2
    slices=[(-h,0),(h-b,0),(h,b*.65)] if b else [(-h,0),(h,0)]
    loft([[V(c)+V((x,y,z)) for x,y in section(k)] for z,k in slices],m)
def pipe(path,r,m=black,n=7):
    pts=list(map(V,path)); rows=[]
    for i,p in enumerate(pts):
        d=(pts[min(i+1,len(pts)-1)]-pts[max(i-1,0)]).normalized()
        u=(prev.rotation_difference(d)@u) if i else d.orthogonal().normalized()
        prev=d;v=d.cross(u)
        rows.append([p+r*(u*cos(tau*j/n)+v*sin(tau*j/n)) for j in range(n)])
    loft(rows,m,True)
def post(x,y,z,r,h,m=black,n=12):
    pipe([(x,y,z),(x,y,z+h)],r,m,n)
def disc(x,y,z,r,h,m=black,n=12):
    pipe([(x,y,z),(x,y+h,z)],r,m,n)
start()
# Strut towers, painted returns, front cross member, hood catches.
for s in [-1,1]:
    ys=[(-1.916,.691),(-1.805,.714),(-1.594,.754),(-1.24,.789),(-.987,.794),(-.875,.742)]
    loft([[(s*x,y,h+z) for x,z in [(.62,0),(.72,.006),(.73,-.047),(.62,-.064)]] for y,h in ys],paint)
    loft([[(s*x,y,h+z) for x,z in [(.427,-.185),(.48,-.17),(.61,-.165),(.61,-.194),(.44,-.216)]] for y,h in ys[:2]+[(-1.64,.742)]],paint)
    for y,h in ys[1:-2]:post(s*.647,y,h,.011,.008,steel,6)
    post(s*.483,-1.218,.647,.127,.116,paint,16)
    post(s*.483,-1.218,.761,.097,.022,paint,16)
    post(s*.483,-1.218,.781,.045,.02,rub)
    post(s*.483,-1.218,.80,.028,.005,steel)
    post(s*.483,-1.218,.805,.013,.008,cast,6)
    box((s*.537,-1.918,.687),(.32,.058,.048),paint,.011)
    post(s*.50,-1.914,.698,.023,.02,rub)
box((0,-1.951,.676),(.82,.09,.078),paint,.014)
box((0,-1.949,.712),(.088,.054,.011),rub)
box((0,-1.948,.718),(.017,.036,.009),steel)
box((0,-.974,.771),(1.282,.076,.073),black,.013)
pipe([(-.59,-.98,.805),(-.466,-1.009,.821),(0,-1.015,.824),(.59,-.98,.823),(.605,-.98,.805)],.012,rub)
# Longitudinal SOHC unit, cast head and cambelt guard
box((-.05,-1.475,.418),(.328,.476,.306),cast,.026)
box((-.074,-1.48,.597),(.298,.445,.113),steel,.018)
box((-.081,-1.481,.666),(.196,.431,.073),cast,.027)
box((-.081,-1.481,.652),(.213,.441,.012),rub)
for x in [-.167,.005]:
    for j in range(5):post(x,-1.647+j*.081,.682,.009,.014,steel,6)
for x in [-.115,-.08,-.045]:box((x,-1.48,.703),(.007,.38,.006),steel)
post(-.097,-1.626,.698,.043,.033,rub,14)
box((-.097,-1.626,.731),(.066,.017,.007),black)
disc(-.086,-1.745,.603,.109,.051,black,20)
disc(-.086,-1.751,.603,.083,.01,rub,20)
box((-.082,-1.714,.467),(.196,.068,.229),black,.019)
disc(-.062,-1.785,.416,.08,.063,cast,18)
# Alternator, belt and pulley
disc(.146,-1.728,.528,.084,.144,steel,16)
for j in range(12):
    t=j*tau/12
    disc(.146+.064*cos(t),-1.731,.528+.064*sin(t),.012,.005,rub,6)
disc(.146,-1.77,.528,.042,.044,black)
disc(.146,-1.778,.528,.018,.02,steel,6)
for s in [-1,1]:pipe([(-.062,-1.754,.416+s*.073),(.145,-1.754,.528+s*.038)],.009,rub)
# Four intake branches, throttle body, plenum and distributor leads
for j in range(4):
    y=-1.342-.092*j
    pipe([(-.19,y,.584),(-.236,y,.599),(-.252,y,.65),(-.231,-1.49+(1.5-j)*.036,.689)],.027,steel)
    pipe([(.069,y,.59),(.105,y,.638),(.172,y+.01,.655),(.196,-1.359,.62),(.195,-1.325,.578)],.006,rub,6)
post(.196,-1.325,.399,.056,.177,cast)
post(.196,-1.325,.548,.059,.044,black)
post(-.232,-1.49,.649,.083,.057,steel,14)
post(-.232,-1.49,.704,.091,.042,black,14)
box((-.291,-1.5,.721),(.191,.126,.041),black,.012)
# Round filter housing with radial ribs
x,y=-.43,-1.55
for r,h,z,m in [(.148,.104,.622,black),(.158,.016,.719,rub),(.152,.011,.735,black),(.114,.004,.746,rub)]:
    post(x,y,z,r,h,m,24)
for i in range(18):
    u,v=cos(tau*i/18),sin(tau*i/18)
    pipe([(x+.014*u,y+.014*v,.752),(x+.145*u,y+.145*v,.747)],.0037,black,4)
pipe([(-.43,-1.574,.66),(-.443,-1.743,.595),(-.536,-1.873,.527)],.052,black,10)
# Radiator, fan, upper and lower hoses, service points
box((.004,-1.861,.469),(.734,.067,.407),rub,.012)
box((.004,-1.855,.667),(.713,.078,.043),black,.01)
for j in range(16):box((0,-1.823,.312+j*.021),(.683,.008,.006),cast)
disc(-.142,-1.825,.478,.144,.035,black,16)
for j in range(6):
    t=tau*j/6
    pipe([(-.142,-1.79,.478),(-.142+.123*cos(t),-1.79,.478+.123*sin(t))],.018,cast,5)
disc(-.142,-1.816,.478,.052,.044,rub)
box((.224,-1.854,.69),(.103,.05,.002),nylon)
pipe([(.274,-1.833,.62),(.306,-1.695,.611),(.281,-1.541,.664),(.216,-1.495,.689),(.03,-1.495,.673)],.021,black,10)
pipe([(-.251,-1.819,.383),(-.306,-1.756,.38),(-.298,-1.635,.314),(-.21,-1.53,.317)],.023,rub)
post(.142,-1.522,.535,.009,.137,cast,6)
post(.142,-1.522,.662,.013,.062,yellow,7)
# Battery and its insulating cover, brake booster, power steering fluid
box((-.289,-1.134,.633),(.298,.208,.234),rub,.02)
box((-.289,-1.134,.755),(.303,.216,.069),black,.018)
box((-.143,-1.14,.734),(.052,.049,.044),paint,.006)
pipe([(-.135,-1.14,.733),(-.082,-1.105,.681),(-.023,-1.11,.533),(.214,-1.138,.513)],.009,rub)
disc(.235,-1.151,.599,.135,.11,rub,20)
disc(.235,-1.207,.599,.043,.069,cast)
post(.235,-1.19,.603,.058,.093,nylon)
post(.235,-1.19,.693,.043,.025,yellow)
pipe([(.243,-1.209,.64),(.33,-1.242,.64),(.356,-1.278,.577),(.35,-1.421,.352)],.008,black)
box((.517,-1.453,.674),(.18,.169,.119),nylon,.03)
box((.517,-1.453,.682),(.185,.174,.008),nylon)
post(.508,-1.44,.731,.03,.032,blue)
pipe([(.468,-1.529,.699),(.447,-1.564,.696),(.413,-1.622,.697),(.382,-1.711,.644),(.329,-1.845,.564)],.011,rub)
box((.51,-1.657,.582),(.143,.15,.187),black,.012)
post(.51,-1.657,.671,.036,.023,steel)
box((.51,-1.794,.525),(.156,.106,.23),nylon,.018)
post(.51,-1.794,.632,.039,.037,blue)
pipe([(.521,-1.67,.531),(.488,-1.697,.433),(.346,-1.678,.357),(.15,-1.664,.342)],.014,rub)
# Vacuum hose to servo, injection loom, battery return and coolant clamps.
pipe([(.175,-1.132,.655),(.073,-1.192,.718),(.056,-1.331,.733),(.025,-1.38,.744),(-.21,-1.412,.736)],.008,rub)
pipe([(-.028,-1.122,.49),(-.033,-1.142,.727),(-.059,-1.184,.78),(-.227,-1.263,.775),(-.262,-1.301,.744),(-.255,-1.478,.723)],.006,black)
pipe([(-.397,-1.154,.756),(-.412,-1.244,.728),(-.376,-1.315,.666),(-.355,-1.316,.53),(-.22,-1.397,.498)],.008,rub)
pipe([(-.186,-1.491,.736),(-.145,-1.56,.74),(.016,-1.611,.739),(.08,-1.605,.705),(.103,-1.589,.615)],.011,rub)
pipe([(.053,-1.495,.675),(.066,-1.495,.677)],.023,steel,10)
pipe([(.301,-1.687,.615),(.299,-1.676,.619)],.023,steel,10)
pipe([(.35,-1.276,.612),(.313,-1.292,.658),(.291,-1.247,.694),(.28,-1.214,.694)],.005,cast)
box((-.227,-1.468,.746),(.079,.021,.005),cast)
post(-.228,-1.478,.747,.008,.005,steel,6)
finish('EngineBay',(0,-1.48,.45))
start()
box((0,1.63,.405),(1.06,.827,.05),carpet)
box((0,1.252,.684),(1.062,.071,.524),carpet)
box((0,2.01,.473),(1.216,.061,.196),carpet)
box((0,2.006,.572),(1.167,.072,.012),black)
box((0,2.008,.579),(.115,.046,.006),rub)
box((0,2.008,.582),(.026,.034,.006),steel)
for s in [-1,1]:
    loft([[(s*x,y,z) for x,z in [(.496,.383),(.505,.65),(.551,.722),(.588,.764),(.591,.91),(.61,.91),(.692,.909),(.692,.671),(.578,.666),(.566,.383)]] for y in (1.226,1.548,2.028)],carpet)
    pipe([(s*.598,2.001,.552),(s*.598,2.002,.86),(s*.619,1.966,.925),(s*.626,1.891,.928),(s*.63,1.657,.91),(s*.61,1.555,.902)],.012,rub,6)
    box((s*.589,2.02,.739),(.059,.026,.325),black)
# Vertical full-size spare, partially sunk below cargo floor
x,y,z=.407,1.645,.622
def turn(profile,m,n):
    rows=[ring((x+u,y+r*cos(tau*j/n),z+r*sin(tau*j/n)) for j in range(n)) for u,r in profile]
    for j,row in enumerate(rows):bridge(row,rows[j-1],m)
turn([(-.072,.179),(-.086,.226),(-.079,.276),(-.056,.299),(.056,.299),(.08,.276),(.086,.237),(.072,.179)],rub,22)
turn([(-.07,.181),(-.075,.167),(-.028,.138),(-.019,.061),(.013,.061),(.026,.181)],cast,22)
pipe([(.36,y,z),(.46,y,z)],.057,black,12)
for i in range(10):
    t=i*tau/10
    a,b=y+.119*cos(t),z+.119*sin(t)
    pipe([(.38,a,b),(.391,a,b)],.016,rub,5)
finish('Luggage',(0,1.69,.55))
(out/'bays.json').write_text(json.dumps(stats))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'bays.blend'))
