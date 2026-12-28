"""blender -b --factory-startup -P Tools/Ikarus/complete.py
Use -- --draft for inspection or -- --export for the game FBX without renders.
+x left, -y forward, z up. The turntable is the origin of both sections.
"""
import bpy,bmesh,sys,math
from pathlib import Path
from math import sin,cos,pi,radians,sqrt
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
from coach_mesh import material,collection,Part,added,slab,circle,unwrap,shrink

base=Path(__file__).resolve().parents[2]/'Artifacts/Ikarus/Refit'
out=base/'Complete'
out.mkdir(exist_ok=True)
draft='--draft' in sys.argv
bpy.ops.wm.open_mainfile(filepath=str(base/'Exterior/Ikarus-280-Exterior.blend'))
scene=bpy.context.scene
scene.name='Икарус-280 • обе секции'
bpy.context.preferences.filepaths.save_version=0
bpy.ops.object.select_all(action='DESELECT')
front,joint,rear=sorted(scene.collection.children,key=lambda c:c.name)
assert len(joint.objects)==1 and joint.objects[0].get('Temporary')
bpy.data.objects.remove(joint.objects[0],do_unlink=True)
bpy.data.collections.remove(joint)
bpy.data.orphans_purge(do_recursive=True)
paint=bpy.data.materials['Икарус • охра']
metal=bpy.data.materials['Алюминий • сатин']
seal=bpy.data.materials['EPDM • уплотнитель']
tire=material('Шина • резина',(.023,.024,.026),.68)
rim=material('Диск • сталь',(.32,.33,.32),.39,.53)
hub=material('Ступица • графит',(.084,.083,.074),.42,.51)
frame=material('Шасси • чёрная эмаль',(.038,.042,.044),.58,.26)
floor=material('Пол • графит',(.089,.089,.084),.67)
lining=material('Облицовка • слоновая кость',(.58,.51,.37),.52)
vinyl=material('Сиденья • коричневый винил',(.165,.068,.036),.43)
rail=material('Поручни • янтарная эмаль',(.93,.398,.028),.34,.17)
stripe=material('Ступени • сигнальная кромка',(.99,.615,.047),.43)
steel=material('Поручни • нержавейка',(.43,.438,.433),.31,.69)
dashboard=material('Кабина • бакелит',(.048,.046,.041),.41)
cream=material('Плафоны • матовое стекло',(.81,.8,.68),.34)

class Mesh(Part):
    def __init__(self):super().__init__(lambda x,z,y:(x,y,z))
    def box(self,x,y,z,w,l,h,m):
        self.bar(x-w/2,x+w/2,z-h/2,z+h/2,y-l/2,y+l/2,m)
    def soft(self,x,y,z,w,l,h,m,r=15,b=5):
        slab(self,(x-w/2,x+w/2,z-h/2,z+h/2,r),y-l/2,y+l/2,m,b)
    def pipe(self,points,r,m,n=8,loop=False):
        pts=list(map(Vector,points))
        paths=[]
        v=(pts[1]-pts[-1 if loop else 0]).normalized()
        up=min([Vector(a) for a in ((1,0,0),(0,1,0),(0,0,1))],key=lambda a:abs(a.dot(v)))
        for i,c in enumerate(pts):
            prev=pts[i-1] if i or loop else c
            after=pts[(i+1)%len(pts)] if loop or i+1<len(pts) else c
            v=((after-c).normalized()+(c-prev).normalized()).normalized()
            up=(up-up.dot(v)*v).normalized()
            across=up.cross(v).normalized()
            ring=[]
            for j in range(n):
                u=c+r*(up*cos(2*pi*j/n)+across*sin(2*pi*j/n))
                ring.append(self.vert(u.x,u.z,u.y))
            paths.append(ring)
        if loop: paths.append(paths[0])
        else:
            for row in (paths[0],paths[-1]):
                for k in range(1,n-1,2):self.face([row[i] for i in (0,k,k+1,k+2)],m)
        for a,b in zip(paths,paths[1:]):self.join(a,b,m)
    def rod(self,a,b,r,m,n=8): self.pipe([a,b],r,m,n)

# Six wheel pivots. One additional tyre on each side of the driven axle.
axes=[-7100,-1700,4500]
wheels=[]
def wheel(col,k,y,sign):
    x=1060*sign
    p=Part(lambda u,h,d:(x+sign*d,y+u,h-420))
    # Section from the inboard bead, over the tyre crown, back to the outboard bead.
    section=[(278,-102),(324,-134),(395,-142),(454,-132),(490,-115),
             (505,-98),(510,-82)]
    for t in [-51,0,51]:
        section.extend([(510,t-6),(500,t-3),(500,t+3),(510,t+6)])
    section.extend([(510,82),(505,98),(490,115),(454,132),(400,142),(354,141),
                    (349,144),(344,141),(323,137),(293,120),(278,106)])
    circle(p,0,0,section,tire,8,True)
    if k==1:
        circle(p,0,0,[(r,d-299) for r,d in section],tire,7,True)
        circle(p,0,0,[(252,-411),(281,-411),(281,-187),(252,-187)],hub,6,True)
        circle(p,0,0,[(63,-313),(244,-313),(255,-263),(255,-91),(62,-91)],hub,5)
    circle(p,0,0,[(260,-117),(282,-117),(288,-103),(280,92),(296,118),
                   (295,126),(280,132),(268,121),(258,86)],rim,8,True)
    # Dished wheel centre. Vent openings have a continuous rolled lip and
    # a recessed dark brake drum, with the studs staggered between them.
    d=107 if k==0 else 28
    circle(p,0,0,[(74,-90),(255,-90),(261,-64),(261,-36),(243,-10),
                  (184,d-19),(153,d),(70,d)],rim,8)
    for j in range(10):
        a=j*pi/5
        def vent(q,z,t):
            reach=209+z
            return (x+sign*((243-reach)*(d-9)/59-10+t),y+reach*cos(a)-q*sin(a),reach*sin(a)+q*cos(a)-420)
        local=Part(vent)
        slab(local,(-35,35,-20,20,16),2,7,hub,1.8)
        slab(local,(-30,30,-15,15,12),7.1,9,seal)
        merge(p,local)
        b=a+pi/10
        u,h=132*cos(b),132*sin(b)
        circle(p,u,h,[(17,d+.3),(17,d+6),(13,d+7),(13,d+23)],hub,2)
    circle(p,0,0,[(83,d+.1),(98,d+3),(97,d+14),(73,d+22),(68,153),(56,163)],hub,5)
    circle(p,0,0,[(51,163.1),(51,166),(43,171)],rim,4)
    name='Axle%d%s'%(k+1,'L' if sign>0 else 'R')
    obj=p.finish(col,name,Vector((x,y,-420))*.001)
    wheels.append(obj)

def merge(p,q):
    ofs=len(p.v)
    p.v.extend(q.v)
    for face,idx in zip(q.f,q.m):p.face([v+ofs for v in face],q.slots[idx])

doorways=[(-9170,-8020),(-5080,-3930),(910,2080),(5270,6330)]
entrances=[]

def folding_doors(index,a,b):
    # Two equal links on each side. The middle pin is outside the skins,
    # leaving room for the rubber and glazing when the leaves fold together.
    key='D%d'%index
    col=bpy.data.objects[key+'A • створка'].users_collection[0]
    for obj in list(col.objects):
        if obj.name.startswith((key+'A',key+'B')): bpy.data.objects.remove(obj,do_unlink=True)
    mid=(a+b)*.5
    for s,post,letters in [(1,a,'AC'),(-1,b,'BD')]:
        pivot=post+s*63
        pin=(mid+pivot)*.5
        for i,code in enumerate(letters):
            origin=Vector((-1212 if i else -1192,pin if i else pivot,0))*.001
            lo,hi=sorted((pin+s*5,mid-s*12) if i else (post+s*21,pin-s*5))
            label=key+code
            leaf=Part(lambda u,h,d:(-1201+d,u,h))
            # Tall, individually glazed panes with pressed edges and EPDM seals.
            outer=(lo,hi,-486,1717,12)
            window=(lo+42,hi-42,441,1609,56)
            leaf.ring([(outer,4,paint),(shrink(outer,4),0,paint),(window,0,paint),
                       (window,32,paint),(shrink(outer,4),32,paint),(outer,28,paint)])
            leaf.ring([(shrink(window,k),d,seal) for k,d in
                       [(-9,0),(-7,-4),(-2,-6),(8,-6),(12,2),(12,29),(6,35),(-7,35),(-9,32)]])
            leaf.bar(lo+3,hi-3,-486,-454,-4,1,frame)
            leaf.bar(lo+4,hi-4,-462,-457,-5,-4,metal)
            if i:
                y=mid-s*8
                leaf.bar(y-4,y+4,-485,1717,0,18,seal)
            else:
                leaf.bar(pin-5,pin+5,-484,1717,1,18,seal)
                y=post+s*43
                leaf.bar(y-12,y+12,51,162,-5,0,frame)
                leaf.bar(y-5,y+5,64,146,-8,-5,metal)
                for h in (-348,278,1496):
                    leaf.bar(pin-7,pin+7,h,h+72,-15,-1,frame)
                    leaf.bar(pin-8,pin+8,h+29,h+43,-16,-2,metal)
            ob=leaf.finish(col,label+' • створка',origin)
            ob['Door']=index
            if i:
                hinge=bpy.data.objects[key+letters[0]+' • створка']
                ob.parent=hinge
                ob.location=origin-hinge.location
            pane=Part(leaf.surf)
            slab(pane,shrink(window,9),12,18,bpy.data.materials['Стекло • салон'],1,2,zs=(770,1270))
            glass=pane.finish(col,label+' • стекло',origin,ob)
            glass.location=(0,0,0)

def clearance_lights(root,back):
    # Roof identification lights, plus low side markers clear of doors and arches.
    m=bpy.data.materials['Стоп и габарит • рубин' if back else 'Указатель поворота • янтарь']
    mounts,bulbs=Mesh(),Mesh()
    for x in ([-922,922] if back else [-184,0,184]):
        y=6775 if back else -9180
        z=2125 if back else 2144
        mounts.soft(x,y,z,111,75,31,frame,12,5)
        bulbs.soft(x,y,z+22,92,64,34,m,14,9)
    mounts.finish(root,'Опоры габаритов')
    bulbs.finish(root,'Габариты на крыше')
    p=Part(lambda u,h,d:(d,u,h))
    g=Part(p.surf)
    for y in ([2460,4940,6570] if back else [-7730,-5410,-3520,-1030]):
        for s in (-1,1):
            slab(p,(y-63,y+63,307,369,14),*sorted((s*1220,s*1238)),frame,4,2)
            slab(g,(y-55,y+55,314,362,11),*sorted((s*1237,s*1252)),bpy.data.materials['Указатель поворота • янтарь'],5,2)
    p.finish(root,'Опоры боковых огней')
    g.finish(root,'Боковые огни')

def roof_details(root,salon,back):
    # Late 280 interpretation. Centres are between the rail hangers, in mm
    # from the swivel. Three larger exit lids and two shorter ventilators.
    lids=[(2430,245),(4680,390)] if back else [(-7430,390),(-5100,245),(-2770,390)]
    start,end=(910,6660) if back else (-9040,-910)
    sheet=material('Крыша • стык листов',(.51,.221,.024),.52)
    lid=material('Крыша • стеклопластик',(.69,.68,.59),.48)
    def crown(x,y,d):
        return (x,y,2156-40*min(1,(x/980)**2)+d)
    p=Part(crown)
    for x in (-999,999):
        p.bar(x-10,x+10,start,end,-4,7,sheet)
        p.bar(x-7,x+7,start,end,-2,10,paint)
    # Shallow lap joints follow the same cross sections as the roof skin.
    for y in range(start+210,end,690):
        slab(p,(-992,992,y-7,y+7,5),-3,5,sheet,xs=range(-735,736,245))
        slab(p,(-990,990,y-4,y+4,3),2,7,paint,xs=range(-735,736,245))
    p.finish(root,'Крыша • стыки панелей')
    inside=Part(lambda x,y,z:(x,y,z))
    for i,(y,h) in enumerate(lids):
        p=Part(crown)
        box=(-431,431,y-h,y+h,55)
        for inset,lo,hi,m,r in [(0,-4,18,paint,5),(12,16,33,seal,4),
                                (-6,31,57,lid,9),(20,54,64,lid,4)]:
            slab(p,shrink(box,inset),lo,hi,m,r,2,xs=(-245,0,245))
        p.finish(root,f'Крыша • люк {i+(4 if back else 1)}')
        slab(inside,box,2032,2053,lining,5,2)
        slab(inside,shrink(box,28),2026,2034,seal,3,2)
        slab(inside,shrink(box,40),2023,2031,cream,3,2)
        for d in (-1,1):
            v=y+d*(h-93)
            for x in (-90,90):
                inside.bar(x-9,x+9,v-9,v+9,1990,2026,frame)
            slab(inside,(-100,100,v-10,v+10,9),1978,1995,frame,5)
    inside.finish(salon,'Салон • люки и рукоятки')

def steps(col,index,a,b):
    # Well spans the opening. The floor is cut back to the landing, leaving
    # full-depth treads behind the existing folding edges of the leaves.
    c=(a+b)/2
    w=b-a-42
    p=Mesh()
    for i in range(3):
        x=-1142+240*i
        level=-505+204*i
        p.box(x+120,c,level-26,240,w,36,frame)
        p.box(x+121,c,level-4,212,w-12,8,floor)
        for j in range(4):p.box(x+51+42*j,c,level+1.4,6,w-34,2.8,seal)
        p.box(x+12,c,level-6,26,w-3,16,stripe)
        p.box(x+3,c,level-23,9,w-3,18,metal)
        p.box(x+234,c,level+80,12,w,160,frame)
        p.box(x+226,c,level+80,4,w-8,157,floor)
    p.box(-408,c,101,28,w,10,stripe)
    for s in (-1,1):
        v=c+s*(w/2+9)
        p.box(-781,v,-230,722,18,670,frame)
        p.box(-774,v-s*10,50,684,3,100,metal)
        p.box(-779,v-s*11,90,699,4,26,stripe)
    obj=p.finish(col,'Вход %d • три ступени'%index)
    obj['Tread (mm)']=240
    obj['Rise (mm)']=204
    entrances.append(obj)
    p=Mesh()
    for s in (-1,1):
        v=c+s*(w/2-89)
        # The lower post clears the folded pair by starting on the second step.
        path=[(-815,v,-301),(-815,v,502),(-810,v,536),(-791,v,565),
              (-762,v,591),(-413,v,1002),(-383,v,1021),(-351,v,1029),(-290,v,1029)]
        p.pipe(path,18,rail,10)
        p.rod((-290,v,108),(-290,v,1960),18,rail,10)
        for x,z in [(-815,-300),(-290,106)]:
            p.rod((x,v,z),(x,v,z+18),41,steel,10)
            p.rod((x,v,z+18),(x,v,z+76),23,seal)
        p.rod((-290,v,995),(-290,v,1063),23,steel)
        p.rod((-290,v,1908),(-290,v,2052),29,steel)
        # Horizontal guard beside the top of the stairwell.
        p.rod((-300,v,600),(-852,v,600),13,steel)
        p.rod((-852,v,595),(-852,v,659),16,steel)
    p.finish(col,'Вход %d • поручни'%index)

def chassis(col,isrear,start,stop,axles,openings):
    p=Mesh()
    # Full-width deck except for the four real stair wells.
    mid=(start+stop)/2
    length=stop-start
    p.box(0,mid,70,844,length,70,floor)
    for side in (-1,1):
        last=start
        wells=sorted([(y-598,y+598) for y in axles]+(openings if side<0 else []))
        for a,b in wells+[(stop,stop)]:
            p.box(side*788,(last+a)/2,70,732,a-last,70,floor)
            if a+598 in axles:
                edge=562 if a+598==-1700 else 666
                p.box(side*(edge+422)/2,(a+b)/2,70,edge-422,b-a,70,floor)
            last=b
    for s in (-1,1):
        p.box(s*339,mid,-82,102,length,226,frame)
        p.box(s*339,mid,-193,136,length,14,hub)
    for i in range(1,int(length/530)):
        y=start+530*i
        if any(abs(y-v)<680 for v in axles):continue
        side=-397 if any(a-50<y<b+50 for a,b in openings) else -1130
        p.box((1130+side)/2,y,-14,1130-side,69,87,frame)
    # Wheel housings: underfloor liners, raised seat plinths, axle tubes and hubs.
    for y in axles:
        dual=y==-1700
        inside=562 if dual else 666
        p.rod((-1070,y,-390),(1070,y,-390),70,frame,12)
        for s in (-1,1):
            p.box(s*(inside+1148)/2,y,252,1148-inside,1196,46,floor)
            p.box(s*inside,y,-70,17,1185,599,frame)
            for k in (-1,1):
                p.box(s*(inside+1148)/2,y+k*591,-118,1148-inside,14,695,frame)
            p.rod((s*430,y,-378),(s*564,y,-378),127,hub,12)
            for diff in (-300,300):p.rod((s*491,y+diff,-342),(s*491,y+diff,-56),86,frame)
            p.box(s*489,y,-361,98,890,41,frame)
        if dual:p.rod((-155,y,-390),(155,y,-390),177,hub,14)
    # Close lower side bays and sills, leaving clearance for tyre travel.
    for s in (-1,1):
        cuts=sorted([(y-606,y+606) for y in axles]+(openings if s<0 else []))
        last=start
        for a,b in cuts+[(stop,stop)]:
            if a-last>25:
                p.box(s*790,(a+last)/2,-515,748,a-last,27,frame)
                p.box(s*1151,(a+last)/2,-251,22,a-last,523,frame)
            last=b
    p.box(0,mid,-235,763,length,52,frame)
    for y in (start+23,stop-23):
        p.box(0,y,-249,2240,42,562,frame)
    # Underfloor articulation support. Two shallow forks rotate with their own
    # rigid bodies. The flexible passage above is entirely Unity's BusBellows.
    heading=1 if isrear else -1
    level=-289 if isrear else -159
    for s in (-1,1):
        p.rod((s*335,heading*868,level),(s*97,heading*138,level),73,frame,8)
    p.rod((0,0,level-53),(0,0,level+53),234,frame,20)
    if not isrear:p.rod((0,0,-374),(0,0,-80),94,hub,12)
    if not isrear:
        p.soft(156,-4480,-344,939,1550,324,frame,52,14)
        for i in range(6):p.box(110,-5020+211*i,-513,628,116,22,hub)
        p.rod((148,-3710,-374),(0,-1700,-390),53,hub,12)
        p.rod((810,-5345,-390),(810,-3850,-390),162,hub,12)
        p.pipe([(509,-4440,-427),(676,-4177,-464),(770,-3890,-453),(795,-2700,-439),
                (909,-2490,-443),(1196,-2346,-465)],39,frame,10)
    else:
        for x in (-260,260):p.rod((x,2450,-394),(x,3450,-394),133,hub,12)
    p.finish(col,'Шасси • прицеп' if isrear else 'Шасси • тягач')

def interior(col,isrear,start,stop,axles):
    p=Mesh()
    centre=(start+stop)/2
    length=stop-start
    p.box(0,centre+(0 if isrear else 77),2064,2070,length-(0 if isrear else 154),32,lining)
    for x in (-675,675):
        p.box(x,centre,2040,158,length-124,23,frame)
        for i in range(int(length/1320)):
            p.box(x,start+687+1320*i,2018,128,978,27,cream)
    for x in (-290,310):
        p.rod((x,start+120,1852),(x,stop-100,1852),17,rail)
        for i in range(int(length/1140)+1):
            y=start+160+i*(length-310)/int(length/1140)
            p.rod((x,y,1842),(x,y,2056),14,steel)
    # Right-hand stanchions meet each entrance. Left-hand posts serve seat rows.
    for y in ([1340,2830,4370,5910] if isrear else [-7580,-6220,-4770,-3330,-1860]):
        p.rod((310,y,110),(310,y,1853),17,rail)
        p.rod((310,y,106),(310,y,148),33,steel)
        p.rod((310,y,1836),(310,y,1881),24,steel)
    for s in (-1,1):
        for i in range(int(length/750)):
            y=start+411+750*i
            if s<0 and any(a-250<y<b+250 for a,b in doorways):continue
            x=s*290
            p.pipe([(x,y-53,1852),(x,y-23,1730),(x,y-74,1650),(x,y-66,1636),
                    (x,y+66,1636),(x,y+74,1650),(x,y+23,1730),(x,y-7,1852)],10,seal,6)
    p.finish(col,'Салон • потолок и поручни')
    # The frames are separate from the pads so upholstery is easy to edit.
    p=Mesh()
    seats=Mesh()
    rows=([1405,2145,2905,3670,4430,5190,5945] if isrear else
          [-7440,-6690,-5940,-5190,-4440,-3690,-2940,-2190,-1440])
    count=0
    for y in rows:
        positions=[525,956]
        if all(y+322<a or y-309>b for a,b in doorways):positions.append(-856)
        for x in positions:
            count+=1
            basez=275 if any(abs(y-u)<800 and abs(x)>645 for u in axles) else 105
            p.box(x,y, (basez+497)/2,80,224,497-basez,frame)
            p.box(x,y,503,375,341,34,frame)
            seats.soft(x,y,570,407,402,102,vinyl,33,19)
            for s in (-1,1):
                p.rod((x+s*164,y+174,478),(x+s*164,y+240,1142),13,steel,6)
            # Tilt backrests around the cushion seam.
            first=len(seats.v)
            seats.soft(x,y+172,886,400,99,585,vinyl,53,18)
            for v in seats.v[first:]:v.y+=(v.z-.60)*.107
            p.pipe([(x-158,y+221,1110),(x-158,y+232,1205),(x-147,y+232,1233),
                    (x-122,y+232,1242),(x+122,y+232,1242),(x+147,y+232,1233),
                    (x+158,y+232,1205),(x+158,y+221,1110)],12,steel,6)
    p.finish(col,'Сиденья • каркасы и скобы')
    seats.finish(col,'Сиденья • подушки и спинки')['Passengers']=count

def cab(col):
    p=Mesh()
    p.box(570,-8634,250,1132,1390,290,frame)
    p.box(570,-8634,410,1132,1390,30,floor)
    p.box(690,-8530,613,258,289,374,frame)
    p.soft(690,-8530,852,511,490,112,dashboard,43,20)
    p.soft(690,-8297,1122,493,103,655,dashboard,61,24)
    p.soft(690,-8277,1510,293,124,153,dashboard,54,24)
    p.soft(534,-9251,861,1070,236,288,dashboard,53,20)
    p.soft(695,-9103,1021,600,167,168,frame,37,14)
    for x,r in [(550,51),(695,64),(840,51)]:
        circle(p,x,1020,[(-0+r,-9020),(r,-9008),(r-6,-9004)],steel,3)
        circle(p,x,1020,[(r-8,-9003),(r-8,-8999)],seal,3)
        p.rod((x,-8998,1020),(x+r*.41,-8998,1020+r*.66),3,stripe,6)
    mid=Vector((690,-8960,1300))
    p.rod((690,-9140,671),mid,36,dashboard,10)
    def steering(t,r):
        return mid+Vector((cos(t)*r,-sin(t)*r*.743,sin(t)*r*.669))
    p.pipe([steering(i*pi/16,183) for i in range(32)],16,seal,8,True)
    for t in (0,pi,1.5*pi):p.rod(mid,steering(t,176),16,dashboard)
    p.rod(mid-Vector((0,21,24)),mid+Vector((0,21,24)),51,seal,12)
    p.box(570,-7918,644,1132,40,1070,lining)
    for x in (11,1136):p.rod((x,-7918,1166),(x,-7918,2052),20,steel)
    p.rod((9,-7918,1185),(1134,-7918,1185),17,steel)
    p.finish(col,'Кабина • кресло, приборы и руль')

def hatch(col):
    # A flush service door below the rear glass with two top hinges and a lip pull.
    p=Part(lambda x,h,d:(x,6940-16*(x/980)**2-d,h))
    xs=(-691,-310,0,310,691)
    slab(p,(-975,975,262,741,37),-12,9,seal,5,2,xs)
    slab(p,(-966,966,271,732,31),-23,-12.1,paint,5,2,xs)
    for x in [-681,681]:
        slab(p,(x-83,x+83,712,749,6),-34,-23.1,paint,3)
        slab(p,(x-71,x+71,725,742,5),-45,-34.2,hub,3)
        circle(p,x,316,[(13,-34),(15,-30),(15,-23.2)],steel,2)
    slab(p,(-112,112,289,341,12),-28,-23.2,seal,2)
    slab(p,(-120,120,326,350,7),-57,-28.3,paint,5)
    p.finish(col,'Корма • сервисный люк')

for isrear,root,start,stop in [(False,front,-9338,-860),(True,rear,860,6814)]:
    rolling=collection(root,'Колёса')
    salon=collection(root,'Салон')
    under=collection(root,'Рама и днище')
    stations=axes[2:] if isrear else axes[:2]
    for y in stations:
        for sign in (-1,1):wheel(rolling,axes.index(y),y,sign)
    for i,(a,b) in enumerate(doorways):
        if (a>0)==isrear:
            folding_doors(i+1,a,b)
            steps(salon,i+1,a,b)
    clearance_lights(root,isrear)
    roof_details(root,salon,isrear)
    chassis(under,isrear,start,stop,stations,doorways[2:] if isrear else doorways[:2])
    interior(salon,isrear,start,stop,stations)
    if isrear:hatch(root)
    else:cab(salon)
print('COMPLETE',len(added),'parts',sum(len(o.data.polygons) for o in added),'quads',flush=True)
bpy.context.view_layer.update()
if not draft:
    for obj in added:
        print('UV',obj.name,flush=True)
        unwrap(obj)
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=front.objects.get('Ikarus 280 • Front Body')
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'Ikarus-280.blend'),compress=True)
# Studio lights and camera exist only for the inspection views.
cam=bpy.data.objects.new('Preview',bpy.data.cameras.new('Preview'))
scene.collection.objects.link(cam)
scene.camera=cam
cam.data.type='ORTHO'
def softbox(pos,size,height,power,color,at=(0,-1.3,1)):
    lamp=bpy.data.lights.new('Softbox','AREA')
    lamp.shape='RECTANGLE'
    lamp.size=size
    lamp.size_y=height
    lamp.energy=power
    lamp.color=color
    obj=bpy.data.objects.new('Softbox',lamp)
    scene.collection.objects.link(obj)
    obj.location=pos
    obj.rotation_euler=(Vector(pos)-Vector(at)).to_track_quat('Z','Y').to_euler()
# Broad cards below the horizon give the glass a soft reflection of the ground.
softbox((-8,4,-1.7),12,2.4,410,(.78,.87,1))
softbox((5,-12,-1),4,2,170,(.92,.94,1))
softbox((-5,-8,8),12,5,1700,(1,.91,.8))
softbox((5,3,7),12,4,1500,(.88,.94,1))
softbox((-6,6,4),9,2,550,(1,.96,.91))
softbox((2,-14,5),4,4,600,(1,.96,.86))
def shot(title,at,direction,width,w,h):
    scene.render.resolution_x=w
    scene.render.resolution_y=h
    cam.data.ortho_scale=width
    cam.location=Vector(at)+Vector(direction).normalized()*24
    cam.rotation_euler=Vector(direction).to_track_quat('Z','Y').to_euler()
    scene.render.filepath=str(((out/'Draft') if '--draft' in sys.argv else out)/(title+'.png'))
    bpy.ops.render.render(write_still=True)
scene.cycles.samples=4 if draft else 11
if '--export' not in sys.argv:
    shot('Assembly',(0,-1.31,.61),(-9,-6.5,1.56),16.65,1500 if draft else 2360,650 if draft else 1020)
    shot('Tail',(0,5.25,.58),(5,7,1.16),6.43,990 if draft else 1480,695 if draft else 1040)
    shot('Chassis',(0,-1.31,-.23),(-2.2,-1,-9),19.6,1300 if draft else 1880,690 if draft else 990)
    for obj in scene.objects:
        if 'створка' in obj.name:
            obj.rotation_euler.z=radians(85)*dict(A=-1,B=1,C=2,D=-2)[obj.name[2]]
    for y in (-7.2,-4.6,-2.1,2.4,5.1):
        softbox((0,y,1.97),1.25,1.05,29,(1,.91,.76),(0,y,0))
    shot('Boarding',(-.76,-4.505,.42),(-1,.035,.61),3.12,910 if draft else 1250,1020 if draft else 1400)
    shot('Entries',(0,-1.31,.58),(-1,0,.24),17.5,1900 if draft else 2640,436 if draft else 624)
    cam.data.type='PERSP'
    cam.data.lens=18
    cam.data.clip_start=.025
    cam.location=(.03,-1.01,1.51)
    cam.rotation_euler=Vector((.04,-1,-.123)).to_track_quat('-Z','Y').to_euler()
    scene.render.resolution_x=1024 if draft else 1560
    scene.render.resolution_y=682 if draft else 1040
    scene.render.filepath=str(((out/'Draft') if draft else out)/'Interior.png')
    bpy.ops.render.render(write_still=True)
