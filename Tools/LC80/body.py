"""HDJ80, 1996. Side lofts follow the wheel openings and move with their panels.
Blender +X is driver's side, -Y faces forward. Dimensions in metres.
"""
from pathlib import Path
import sys
import bpy, bmesh
from mathutils import Vector
from math import sin,cos,pi,sqrt
sys.path.insert(0,str(Path(__file__).parent.resolve()))
from layout import out,pivots,stations
def mix(a,b,t): return a+(b-a)*t
def curve(seq,t):
    for (x,a),(y,b) in zip(seq,seq[1:]):
        if t<=y:return mix(a,b,max(0,(t-x)/(y-x)))
    return seq[-1][1]
def xyz(a,b,t):return tuple(mix(x,y,t) for x,y in zip(a,b))
def span(a,b,n):return [mix(a,b,i/n) for i in range(n+1)]
def move(p,axis,offset):
    q=list(p);q[axis]+=offset;return tuple(q)
def mirror(row):
    return [(-x,y,z) for x,y,z in row[:0:-1]]+row
class Part:
    def __init__(self,name,p=None):
        self.name=name;self.v=[];self.f=[];self.m=[];self.p=p or pivots.get(name,(0,0,0))
        self.edges=[0]
    def face(self,points,m=0,flip=False):
        face=list(range(len(self.v),len(self.v)+len(points)))
        self.v+=points;self.f.append(face[::-1] if flip else face);self.m.append(m)
    def grid(self,rows,m=0,wrap=False,cap=False,flip=False):
        if cap:self.face(rows[0],m if type(m)==int else m[0])
        for a,b in zip(rows,rows[1:]):
            assert len(a)==len(b)
            for i in range(len(a) if wrap else len(a)-1):
                j=(i+1)%len(a)
                self.face([a[i],a[j],b[j],b[i]],m if type(m)==int else m[i],flip)
        if cap:self.face(rows[-1],m if type(m)==int else m[0],True)
        if wrap:self.edges.append(len(self.v))
    def skin(self,rows,d,m=0,inside=None,edge=None):
        # Fold the perimeter back on itself, keeping the outer quadrilateral flow.
        rear=[[tuple(Vector(p)+Vector(d)) for p in row] for row in rows] if type(d)!=list else d
        self.grid(rows,m);self.grid(rear,m if inside==None else inside,flip=True)
        for a,b in ((rows[0],rear[0]),(rows[-1],rear[-1]),([r[0] for r in rows],[r[0] for r in rear]),([r[-1] for r in rows],[r[-1] for r in rear])):
            self.grid([a,b],m if edge==None else edge)
        self.edges.append(len(self.v))
    def make(self):
        me=bpy.data.meshes.new(self.name)
        me.from_pydata([Vector(p)-Vector(self.p) for p in self.v],[],self.f)
        used=sorted(set(self.m))
        for i in used:me.materials.append(mats[i])
        for p,index in zip(me.polygons,self.m):
            p.material_index=used.index(index);p.use_smooth=True
        bm=bmesh.new();bm.from_mesh(me)
        verts=bm.verts[:]
        for x,y in zip(self.edges,self.edges[1:]+[len(verts)]):
            if y>x:bmesh.ops.remove_doubles(bm,verts=verts[x:y],dist=.000004)
        bmesh.ops.dissolve_degenerate(bm,edges=bm.edges[:],dist=.000002)
        if not self.name.startswith('Glass_'):bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
        bm.normal_update()
        for e in bm.edges:
            e.smooth=e.is_manifold and e.calc_face_angle()<.82 and e.link_faces[0].material_index==e.link_faces[1].material_index
        bm.to_mesh(me);bm.free();me.update()
        ob=bpy.data.objects.new(self.name,me);bpy.context.collection.objects.link(ob)
        ob.location=self.p
        return ob
def side(z):
    return curve([(.45,.83),(.483,.845),(.49,.85),(.56,.861),(.8,.88),(.971,.894),(1.025,.896),(1.09,.895),(1.138,.893),(1.154,.889),(1.16,.889),(1.19,.886),(1.214,.879),(1.23,.865),(1.245,.85),(1.79,.755)],z)
def belt(y):return curve([(-2.056,1.116),(-1.966,1.163),(-1.425,1.20),(-.755,1.245),(2.259,1.245),(2.406,1.207)],y)
def hoodZ(x,y):
    # Centre pressing and tapered ridge along each shoulder.
    w=abs(x)/.715
    return curve([(-2.12,1.124),(-2.086,1.147),(-1.95,1.171),(-1.425,1.208),(-.755,1.262)],y)-.019*w*w+curve([(.0,0),(.52,0),(.592,-.003),(.625,-.012),(.67,-.014),(.994,0)],w)*curve([(-2.12,0),(-2.028,.45),(-1.88,1),(-1,.8),(-.718,0)],y)
def top(y,x):
    r=x/.757
    return curve([(-.19,1.825),(-.11,1.857),(.02,1.876),(.55,1.89),(1.425,1.885),(2.10,1.862),(2.218,1.834)],y)-.025*r*r-.015*r**10
def port(s,y,z,d=0):
    trim=curve([(-2.055,.052),(-2.02,.024),(-1.95,.007),(-1.88,0),(2.233,0),(2.354,.012),(2.392,.026),(2.407,.055)],y)
    return (s*(side(z)-trim+d),y,z)
def lip(s,y,z):
    # Continuous shoulder line reparameterized to the deck and rear corner.
    f=min(1,max(0,(y+2.055)/1.30))
    return port(s,y,z,.028*(1-f)*max(0,(z-1.09)/.16))
def arc(s,front,door):
    c=-1.425 if front else 1.425
    # Inner wheel opening and the blending edge of the wide VX overfenders.
    points=[(-.51,.463,-.61,.474),(-.504,.516,-.607,.52),(-.482,.582,-.59,.595),(-.454,.659,-.569,.665),(-.412,.742,-.533,.77),(-.367,.797,-.483,.851),(-.313,.839,-.425,.921),(-.258,.87,-.355,.965),(-.18,.898,-.258,.998),(-.10,.912,-.136,1.017),(0,.916,0,1.023)]
    points+= [(-a,b,-c,d) for a,b,c,d in points[-2::-1]]
    if front:
        points=[(-.386,.781,-.608,.781),(-.37,.793,-.562,.824),(-.346,.814,-.513,.870)]+points[6:]
    if front:
        runs=[(body,points)]
    else:
        def notch(y):
            def interp(i):
                return curve([(p[i],p[i+1]) for p in points],y)
            return (y,interp(0),y,interp(2))
        runs=[(door,points[:8]+[notch(-.205)]),(body,[notch(-.198)]+points[9:])]
    for target,run in runs:
        rows=[];skin=[]
        for a,z,b,h in run:
            a+=c;b+=c
            def bulge(t,x):
                return s*x,mix(a,b,t),mix(z,h,t)
            end=port(s,b,h)
            rows.append([bulge(0,.897),bulge(0,.957),bulge(.04,.963),bulge(.16,.965),bulge(.45,.953),bulge(.75,.932),bulge(.945,abs(end[0])+.016),end,move(end,0,-.038*s),bulge(.0,.852)])
            high=1.106
            skin.append([end,port(s,b,high)])
        target.grid(rows,0,True,True)
        target.skin(skin,(-s*.038,0,0))
    if not front:
        # Fixed black backing in split sightline, behind moving rear fender.
        body.skin([[(s*x,y,z) for y in [1.207,1.258]] for x,z in [(.824,.903),(.795,.94),(.795,1.18),(.783,1.256),(.685,1.79)]],(-s*.021,0,0),1)
    # Wheel housing, black acoustic liner, independent of the moving rear flare.
    line=[(a+c,z) for a,z,*_ in points]
    def upper(y):
        return curve(line,y)
    inner=.487 if front else .616
    rows=[]
    for y,z in line:
        stop=.841 if not front and y<1.30 else .882
        rows.append([(s*x,y,z+dz) for x,dz in [(inner,0),(stop,-.004),(stop,.01),(inner,.012)]])
    body.grid(rows,1,True,True)
    body.skin([[(s*inner,y,.449),(s*inner,y,z)] for y,z in line],(-s*.011,0,0),1)
    if front:
        body.skin([[port(s,y,z) for z in [.774,.848,.922,1.022,1.106]] for y in [-2.055,-2.02,-1.925]],(-s*.038,0,0))
    else:
        body.skin([[port(s,y,z) for z in [.474,.613,.749,.892,1.006,1.106]] for y in [2.035,2.23,2.325,2.392,2.407]],(-s*.038,0,0))

def belt_skin(s,target,start,end,n):
    rows=[]
    for y in span(start,end,n):
        h=min(1.245,belt(y)) if y<2.30 else 1.245
        row=[]
        for u in [0,.31,.405,.58,.73,.876,1]:
            z=mix(1.106,h,u)
            q=y if y<=2.30 else mix(y,2.30,u*u)
            row.append(lip(s,q,z))
        rows.append(row)
    target.skin(rows,(-.038*s,0,0))
def door(s,tag,front):
    d=Part('Door_'+('Front_' if front else 'Rear_')+tag)
    # Pin just behind the leading edge, under the convex skin.
    d.p=(.894*s,(-.687 if front else .324),1.07)
    y1,y2=(-.687,.317) if front else (.324,1.220)
    y3=y2 if front else .815
    # Lower door skin stops at the stamp of the rear flare.
    d.skin([[port(s,y,z,-(.003 if y==y1 or y==y2 else 0)) for z in [.494,.501,.56,.809,.963,1.106]] for y in [y1,y1+.008]+span(y1+.045,y3-.038,3)+[y3-.007,y3]],(-s*.038,0,0))
    belt_skin(s,d,y1,y2,5)
    if not front:
        arc(s,False,d)
        belt_skin(s,body,1.227,2.407,9)
    else:
        arc(s,True,d)
        body.skin([[port(s,y,z) for z in [.474,.514,.56,.655,.809,.963,1.059,1.106]] for y in [-.815,-.694]],(-s*.038,0,0))
        belt_skin(s,body,-2.055,-.694,9)
    return d

def arches_and_sill(s):
    # Boxed rocker, seals and inner pillars, cut back around moving hinges.
    path=[(.751,.431),(.805,.431),(.838,.442),(.849,.456),(.849,.483),(.842,.487),(.802,.487),(.792,.524),(.751,.524)]
    body.grid([[(s*x,y,z) for x,z in path] for y in [-.813,-.425,.095,.534,.813]],0,True,True)
    for y,dy in [(-.699,.027),(.32,.048)]:
        path=[(.766,.498),(.786,.498),(.799,.643),(.816,.99),(.809,1.126),(.778,1.243),(.707,1.791),(.683,1.798),(.753,1.207),(.766,.966)]
        if y<0:path=path[:6]+path[-2:]
        body.grid([[(s*x,y+k+(.042 if z>1.5 and y>0 else 0),z) for x,z in path] for k in [-dy,dy]],4,True,True)
    # Back of door cut behind the flare.
    body.skin([[(s*x,y,z) for x in [.75,.79]] for y,z in [(.814,.48),(.865,.64),(.967,.821),(1.084,.923),(1.205,.975),(1.234,1.084),(1.234,1.235)]],(0,.026,0),4)

def side_glass(s,tag,k,d):
    # Door frames and body-mounted quarter glazing. t is upper window fraction.
    a,b,c,e,z1,z2= [(-.649,.317,-.058,.356,1.245,1.785),(.324,1.220,.363,1.178,1.245,1.794),(1.227,2.30,1.185,2.124,1.245,1.797)][k]
    def side_point(y,z,dx=0):return s*(side(z)+dx),y,z
    rows=[];rings=[]
    for t in [0,.031,.105,.36,.66,.877,.957,1]:
        z=mix(1.264 if k!=2 else 1.28,1.764 if k!=2 else 1.746,t)
        v=(z-z1)/(z2-z1)
        radius=curve([(0,.051),(.031,.02),(.105,.002),(.25,0)],min(t,1-t))
        lo=mix(a,c,v)+[.056,.043,.058][k]+radius*(1.85 if k==0 and t>.63 else .85)
        hi=mix(b,e,v)-[.032,.04,.092][k]-radius
        rows.append([side_point(y,z,-.006) for y in span(lo,hi,4)])
        rings.append((t,lo,hi,z))
    g=Part(('Glass_Door_F','Glass_Door_R','Glass_Quarter_')[k]+tag,side_point((a+b+c+e)/4,1.505,-.006))
    g.grid(rows,3,flip=s<0);g.make()
    pts=[(0,u,mix(rings[0][1],rings[0][2],u),rings[0][3]) for u in span(0,1,4)]
    pts+=[(v,1,hi,z) for v,lo,hi,z in rings[1:]]
    pts+=[(1,u,mix(rings[-1][1],rings[-1][2],u),rings[-1][3]) for u in span(1,0,4)[1:]]
    pts+=[(v,0,lo,z) for v,lo,hi,z in rings[-2:0:-1]]
    bead=[]
    for v,u,y,z in pts:
        endy=mix(mix(a,c,v),mix(b,e,v),u);endz=mix(z1,z2,v)
        def p(q,x):return side_point(mix(y,endy,q),mix(z,endz,q),x)
        bead.append([p(0,-.017),p(0,.001),p(.21,.006),p(.4,.002),p(1,0),p(1,-.036),p(.27,-.036)])
    d.grid(bead+[bead[0]],[1,1,1,0 if k==2 else 1,0,4,1],True)
    if k==2 or k==1:
        y0=1.737 if k==2 else 1.013
        d.grid([[side_point(y0+dy-.032*t,mix(rings[0][3]-.004,rings[-1][3]+.004,t),x) for dy,x in [(-.008,-.013),(-.008,.003),(.008,.003),(.008,-.013)]] for t in [0,.5,1]],1,True,True)
def roof():
    def p(x,y,dz=0):return (x,y,top(y,x)+dz)
    xs=[0,.21,.39,.565,.649,.713,.74,.757]
    ys=[-.19,-.153,-.11,-.068,.005,.22,.415,.588,1.04,1.425,1.764,2.10,2.150]
    def point(x,y):
        q=y+.048*(x/.822)**2*max(0,1-(y+.19)/.122)
        return x,q,top(y,x)
    for X,Y in [(xs,ys[:5]),(xs,ys[7:])]:
        body.skin([mirror([point(x,y) for x in X]) for y in Y],(0,0,-.021),0,4)
    for s in [-1,1]:
        body.skin([[point(x*s,y) for x in xs[2:]] for y in ys[4:8]],(0,0,-.021),0,4)
        # Gutter ties into roof edge above the top rubber.
        rows=[]
        for y in ys:
            x,q,z=point(.757*s,y)
            z=max(z,1.814)
            rows.append([(s*w,q,h) for w,h in [(.72,z-.008),(.753,z+.004),(.768,z+.005),(.77,z-.008),(.762,1.801),(.717,1.801)]])
        body.grid(rows,0,True,True)
        # Thin raised rails on the rear part of the roof.
        path=[(.432,.006),(.438,.029),(.457,.048),(.491,.058),(.528,.06),(1.256,.065),(1.84,.077),(1.883,.074),(1.902,.064),(1.918,.037),(1.926,.002)]
        rows=[]
        for y,z in path:
            rows.append([p(s*(.636+.009*sin(t)),y,z+.01*cos(t)) for t in [i*pi/3 for i in range(6)]])
        body.grid(rows,2,True,True)
        for y in [.438,1.256,1.917]:
            body.grid([[p(s*(.636+dx),y+dy,z) for dx,dy in [(-.016,-.025),(-.016,.025),(.016,.025),(.016,-.025)]] for z in [0,.038,.06 if y==1.256 else .04]],2,True,True)
    # Continuous foam seal between upper door frames and roof.
        body.grid([[(s*x,y,z) for x,z in [(.679,1.762),(.713,1.762),(.718,1.798),(.705,1.832),(.679,1.832)]] for y in [-.082,.27,.54,1.173,2.117]],1,True,True)
        body.grid([[(s*x,y,z) for x,z in [(.689,1.796),(.756,1.796),(.739,1.818),(.689,1.83)]] for y in [2.140,2.192,2.221]],0,True,True)
    body.skin([mirror([(x,y-.017*(x/.666)**2,top(y,x)-z) for x in [0,.21,.401,.561,.64,.673]]) for y,z in [(2.149,.003),(2.165,.006),(2.184,.011)]],(0,0,-.015))
    # A true roof opening, not an overlaid tinted patch.
    pane=Part('Glass_Sunroof',(0,.296,1.879))
    pane.grid([[p(x,y,-.002) for x in span(-.378,.378,8)] for y in span(.017,.576,4)],3);pane.make()
    ring=[]
    for dx,dy in [(1,1),(1,-1),(-1,-1),(-1,1)]:
        ring.append([p(dx*x,.2965+dy*y,z) for x,y,z in [(.378,.2795,-.009),(.378,.2795,0),(.386,.288,.002),(.391,.292,0),(.391,.292,-.019)]])
    body.grid(ring+[ring[0]],1,True)

def rear_y(x,z):
    return curve([(.711,2.46),(1.035,2.46),(1.085,2.458),(1.109,2.446),(1.133,2.448),(1.181,2.433),(1.25,2.403),(1.8,2.223),(1.831,2.217)],z)-mix(.017,.021,max(0,min(1,(z-1.026)/.224)))*(x/.73)**2

def windshield(front,d):
    if front:
        def surf(x,z,offset=0):
            return x,-.754+(z-1.25)*(.564/.569)+.048*(x/.822)**2-offset,z
        z1,z2=1.25,1.819
        w1,w2=.822,.737
    else:
        def surf(x,z,offset=0):
            return x,rear_y(x,z)+offset,z
        z1,z2=1.25,1.831
        w1,w2=.733,.678
    rows=[];rings=[]
    for t in [0,.024,.075,.16,.365,.625,.837,.92,.975,1]:
        z=mix(1.264,1.803 if front else 1.80,t)
        r=curve([(0,.064),(.024,.024),(.075,.006),(.16,0)],min(t,1-t))
        w=(mix(.822,.737,(z-1.25)/.569) if front else mix(.68,.602,t))-r
        rows.append([surf(x,z) for x in span(-w,w,12)])
        rings.append((t,w,z))
    g=Part('Glass_Windshield' if front else 'Glass_Rear',surf(0,1.535));g.grid(rows,3,flip=not front);g.make()
    bounds=[(0,u,u*rings[0][1],rings[0][2]) for u in span(-1,1,8)]
    bounds.extend((t,1,w,z) for t,w,z in rings[1:])
    bounds.extend((1,u,u*rings[-1][1],rings[-1][2]) for u in span(1,-1,8)[1:])
    bounds.extend((t,-1,-w,z) for t,w,z in rings[-2:0:-1])
    rail=[]
    for t,u,x,z in bounds:
        # Side posts are built into the same surround on the liftgate.
        ex=(mix(w1,w2,t)+(.018 if front else 0))*u;ez=mix(z1,z2,t)
        def q(r,k):
            x1,z1=mix(x,ex,r),mix(z,ez,r)
            return surf(x1,z1,k if front else k*curve([(1.68,1),(1.80,.44),(1.831,.4)],z1))
        rail.append([q(0,-.014),q(0,.002),q(.29,.0065),q(.55,.002),q(1,0),q(1,-.042),q(.45,-.042)])
    d.grid(rail+[rail[0]],[1,1,1,1 if front else 0,0,4,1],True)
    for s in [-1,1]:
        if front:
            body.grid([[(s*(side(z)-x), .59*((z-1.25)/.54)-.645+dy,z) for x,dy in [(.069,-.049),(.061,-.049),(.058,.024),(.069,.024)]] for z in [1.249,1.338,1.52,1.747,1.79]],1,True,True)
        post=[]
        for t in [0,.19,.39,.58,.79,1]:
            z=mix(1.248,1.797,t)
            end=port(s,mix(-.662,-.076,t) if front else mix(2.30,2.124,t),z)
            q=mix(1.25,1.819 if front else 1.813,t)
            w=mix(.840,.755,t) if front else mix(.742,.687,t)
            edge=surf(s*w,q)
            if front:
                post.append([edge,move(xyz(edge,end,.53),0,.005*s),end,move(end,0,-.04*s),move(edge,1,.035)])
            else:
                post.append([edge,move(xyz(edge,end,.42),1,.033),move(xyz(edge,end,.78),1,.031),end,move(end,0,-.035*s),move(edge,1,-.065)])
        body.grid(post,[0,0,0,4,4] if front else [0,0,0,0,4,4],True,True)

def front_fascia():
    # Narrow nose sheet behind grille and glass, plus ties to the wing ends.
    rows=[]
    for z in [.749,.785,.847,.906,1.0,1.074,1.091]:
        rows.append(mirror([(x,-2.106+.051*(x/.84)**2,z) for x in [0,.386,.702,.795,.846]]))
    body.skin(rows,(0,.032,0),1)
    # Cowl behind the moving bonnet.
    body.skin([mirror([(x,-.752+.048*(x/.822)**2,z) for x in [0,.38,.681,.782]]) for z in [.546,.827,1.07,1.219,1.248]],(0,.053,0),1)
    for s in [-1,1]:
        body.skin([[port(s,y,z,-.067) for y in [-.697,-.655]] for z in [1.207,1.218,1.243]],(-s*.022,0,0),1)
        wing=[]
        for y in [-2.055,-2.022,-1.966,-1.734,-1.425,-1.04,-.755,-.706]:
            flank=lip(s,y,belt(y))
            inner=(s*.719,y,hoodZ(.715,y)-.002)
            wing.append([inner,move(xyz(inner,flank,.2),2,.003),move(xyz(inner,flank,.56),2,.004),move(xyz(inner,flank,.83),2,.001),flank])
        body.skin(wing,(0,0,-.029))
def bonnet():
    d=Part('Hood')
    xs=[0,.11,.235,.36,.404,.432,.451,.48,.523,.611,.674,.708,.715]
    ys=[-2.12,-2.112,-2.095,-2.086,-2.046,-1.95,-1.813,-1.624,-1.425,-1.246,-1.085,-.904,-.811,-.766,-.76]
    rows=[]
    for y in ys:
        row=[]
        for x in xs:
            t=x/.715
            yy=y+mix(.05,.042,(y+2.12)/1.36)*t*t
            z=hoodZ(x,yy)+.004*max(0,1-(y+2.12)/.077)
            if y==-2.12:z=1.127-t*t*.002
            if x==.715 or y==-.76:z-=.003
            row.append((x,yy,z))
        rows.append(mirror(row))
    d.skin(rows,[[move(v,2,-curve([(-2.12,.005),(-2.053,.005),(-2.002,.018)],v[1])) for v in row] for row in rows])
    def pad(x,y):
        return x,y,hoodZ(x,y)-.027
    d.skin([[pad(x,y) for x in [-.537,-.418,-.289,0,.289,.418,.537]] for y in [-1.873,-1.661,-1.425,-1.186,-.93]],(0,0,.006),1)
    for s in [-1,1]:
        d.grid([[(s*x,y,hoodZ(x,y)-.017+d) for x,d in [(.566,0),(.586,-.022),(.63,-.022),(.649,0)]] for y in [-1.975,-1.86,-1.425,-1.084,-.862]],0,True,True)
    d.make()

def rear_fascia():
    for s in [-1,1]:
        rows=[]
        for z in [.458,.675,.75,.874,.973,1.045,1.106,1.162,1.19,1.212,1.226,1.245]:
            x=max(.741,.754-.048*max(0,(z-1.106)/.14))
            a=(s*.741,rear_y(.741,z),z)
            b=port(s,2.407 if z<1.106 else mix(2.407,2.30,((z-1.106)/.139)**2),z)
            rows.append([a,move(xyz(a,b,.42),1,.007),xyz(a,b,.79),b])
        body.skin(rows,(0,-.044,0))
    body.skin([mirror([(x,rear_y(x,z)-.018,z) for x in [0,.188,.386,.548,.702,.741]]) for z in [.454,.584,.672,.702]],(0,-.135,0))
    for upper in [False,True]:
        d=Part('Trunk' if upper else 'Tailgate')
        rows=[]
        zs=[1.026,1.032,1.085,1.109,1.133,1.181,1.232,1.25] if upper else [.711,.718,.743,.787,.924,.984,1.014,1.020]
        for z in zs:
            rows.append(mirror([(x,rear_y(x,z)-(.003 if x==.733 else 0),z) for x in [0,.147,.275,.384,.554,.662,.726,.733]]))
        d.skin(rows,(0,-.042,0),0,4)
        if upper:
            windshield(False,d)
            d.skin([mirror([(x,rear_y(x,1.831)-.004+offset,1.824-.016*(x/.666)**2+up) for x in [0,.212,.409,.56,.64,.668]]) for offset,up in [(-.019,.017),(-.012,.015),(.002,.007)]],(0,0,-.013))
        d.make()
def base():
    for s in [-1,1]:
        body.grid([[(s*x,y,z+curve([(-1.98,.15),(-1.18,.026),(-.74,0),(.827,0),(1.425,.068),(2.26,.124)],y)) for x,z in [(.39,.306),(.482,.306),(.482,.438),(.39,.438)]] for y in [-1.98,-1.41,-.741,.021,.827,1.425,2.26]],1,True,True)
    body.skin([[(x*(.487/.556 if y<=-.795 else 1),y,.489+curve([(-2.01,.066),(-1.41,0),(1.42,0),(2.4,.046)],y)) for x in [-.556,-.315,0,.315,.556]] for y in [-2.03,-1.425,-.795,-.462,.197,.844,1.425,1.88,2.412]],(0,0,-.069),1)
    body.skin([[(x,y,.493) for x in [-.78,-.552,.552,.78]] for y in [-.904,-.71,-.102,.444,.931]],(0,0,-.046),1)
    body.skin([[(x,y,.557) for x in [-.747,-.605,.605,.747]] for y in [1.907,2.124,2.347]],(0,0,-.089),1)

def build():
    global mats,body
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats=[]
    for name,color,metallic,rough in [('Paint',(.023,.112,.115,1),.47,.236),('Gasket',(.011,.013,.017,1),.03,.5),('Roof rail',(.48,.49,.5,1),.82,.21),('Glass',(.065,.105,.139,.34),.2,.22),('Headlining',(.25,.253,.25,1),.01,.8)]:
        m=bpy.data.materials.new(name);m.diffuse_color=color;m.metallic=metallic;m.roughness=rough
        mats.append(m)
    body=Part('Body')
    for s,tag in [(1,'L'),(-1,'R')]:
        arches_and_sill(s)
        for k in [0,1,2]:
            d=door(s,tag,k==0) if k!=2 else body
            side_glass(s,tag,k,d)
            if k!=2:d.make()
    windshield(True,body)
    roof()
    front_fascia()
    bonnet()
    rear_fascia()
    base()
    body.make()
    bpy.context.view_layer.update()
    total=0
    for ob in bpy.context.scene.objects:
        mesh=ob.data
        tris=sum(len(p.vertices)-2 for p in mesh.polygons)
        print(ob.name,tris,'bad',sum(p.area<1e-10 for p in mesh.polygons))
        total+=tris
    print('Total',total)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'body.blend'))
if __name__=='__main__':build()
