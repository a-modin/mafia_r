"""Grand Cherokee ZJ Limited US, 1996. Side lofts follow the wheel openings and move with their panels.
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
    return curve([(.36,.791),(.43,.838),(.45,.852),(.696,.853),(.855,.856),(.97,.853),(1.022,.847),(1.037,.843),(1.045,.837),(1.06,.827),(1.069,.818),(1.546,.716)],z)
def port(s,y,z,d=0):
    return s*(side(z)+d-curve([(-2.01,.023),(-1.955,.006),(-1.835,0),(1.93,0),(2.065,.009)],y)),y,z
def hoodZ(x,y):
    # Central spine and two prominent reliefs along both shoulders.
    t=abs(x)/.711
    dz=curve([(0,.005),(.045,.005),(.054,.000),(.64,.000),(.671,-.001),(.703,-.016),(.73,-.016),(1,-.005)],t)
    return curve([(-2.122,.965),(-2.114,.977),(-2.085,.992),(-2.043,1.003),(-1.75,1.062),(-1.28,1.117),(-.748,1.152)],y)-.005*t*t+dz*curve([(-2.122,0),(-2.06,0),(-2.017,.2),(-2.005,1),(-1.003,1),(-.795,.55),(-.748,.21)],y)
def top(y,x):
    return curve([(-.183,1.61),(-.096,1.628),(.09,1.639),(.64,1.648),(1.32,1.644),(1.87,1.631),(2.035,1.603)], y) - .019*(x/.712)**2 - .012*(x/.712)**10

# Straight shoulders with an almost horizontal crown, square-ended wheel arches.
def sidepanels(s,tag):
    a=Part('Door_Front_'+tag);b=Part('Door_Rear_'+tag)
    def flank(part,ys,zs):
        skin=[];inside=[]
        for i,y in enumerate(ys):
            row=[];back=[]
            for z in zs:
                d=.005 if i==0 else .002 if (i==len(ys)-1 and part==a) else 0
                row.append(port(s,y,z,-d))
                shift=0
                if part==b and i==0:shift=.029
                if part==a and i==len(ys)-1:shift=-.007
                if part==a and i==0:shift=.035
                if i==1 and part in (a,b):shift=.035
                back.append(port(s,y+shift,z,-.038))
            skin.append(row);inside.append(back)
        part.skin(skin,inside)
    flank(a,[-.787,-.777,-.62,-.43,-.23,-.024,.165,.266,.277],[.431,.451,.535,.694,.855,.968,1.022,1.037,1.045,1.069])
    flank(b,[.285,.295,.46,.66,.82],[.431,.451,.535,.694,.855,.968,1.022,1.037,1.045,1.069])
    def rib(part,y1,y2):
        section=[(.85,.441),(.856,.441),(.865,.451),(.867,.564),(.866,.579),(.871,.585),(.873,.592),(.871,.598),(.865,.604),(.865,.621),(.871,.627),(.873,.634),(.871,.64),(.865,.646),(.866,.669),(.863,.681),(.854,.691),(.847,.69)]
        rows=[]
        for y in ([y1,y2] if part==body else [y1,y1+.012,(y1+y2)*.5,y2-.012,y2]):
            inset=0 if part==body else .004 if y==y1 or y==y2 else 0
            rows.append([(s*(x-inset if x>.85 else x-.012),y,z+.037) for x,z in section])
        part.grid(rows,0,True,True)
    rib(a,-.778,.272);rib(b,.301,.846);rib(body,-.853,-.809)
    # Inner lip, outer stamping. Outer vertices hit the adjoining panels exactly.
    path=[(-.437,.435,-.524,.437),(-.434,.452,-.523,.457),(-.429,.543,-.519,.551),(-.421,.619,-.51,.64),(-.406,.678,-.493,.71),(-.384,.721,-.46,.773),(-.347,.758,-.414,.823),(-.303,.779,-.354,.858),(-.241,.793,-.279,.878),(-.17,.799,-.175,.887),(-.08,.801,-.085,.89),(0,.802,0,.891)]
    path+=[(-a,b,-c,d) for a,b,c,d in path[-2::-1]]
    # The arch tapers inward at the shoulders. Keep the 100 mm jounce envelope.
    path=[(u*(1-.111*min(1,max(0,(z-.46)/.266))),z+.026*max(0,(z-.61)/.192),
           v,h+.009*max(0,(h-.70)/.191)) for u,z,v,h in path]
    for front,c in [(True,-1.345),(False,1.345)]:
        def arch(part,segment):
            rows=[];panel=[]
            for u,z,v,h in segment:
                def face(t,x):return s*x,c+mix(u,v,t),mix(z,h,t)
                q=port(s,c+v,h)
                rows.append([face(0,.847),face(0,.892),face(.055,.9),face(.31,.9),face(.51,.895),face(.88,.866),q,move(q,0,-.039*s),face(.016,.814)])
                e=.905
                panel.append([q,port(s,c+v,e)])
            part.grid(rows,0,True,True)
            part.skin(panel,(-.045*s,0,0))
        if front:arch(body,path)
        else:
            arch(b,path[:9]+[(-.171,.824,-.175,.896)])
            arch(body,[(-.167,.8246,-.167,.896)]+path[10:])
        # Wheel wells, inner liner.
        # Sloped front liner sits between the stamped engine bay and the swept tyre.
        def lining(z):
            return curve([(.30,.444),(.49,.444),(.654,.459),(.805,.519)],z) if front else .584
        rows=[]
        for y,z,*_ in path:
            inner=lining(z)
            width=.81 if not front and y<-.137 else .851
            rows.append([(s*x,c+y,z+dz) for x,dz in [(inner,0),(width,0),(width,.012),(inner,.012)]])
        body.grid(rows,5,True,True)
        body.skin([[(s*lining(h),c+y,h) for h in span(.309,z,4 if front else 1)]
                   for y,z,*_ in path],(-s*.013,0,0),5)
    body.skin([[port(s,y,z) for z in [.705,.794,.855,.905]] for y in [-2.005,-1.95,-1.87]],(-s*.035,0,0))
    body.skin([[port(s,y,z) for z in [.426,.69,.809,.905]] for y in [-.82,-.797]],(-s*.035,0,0))
    body.skin([[port(s,y,z) for z in [.713,.787,.855,.905]] for y in [1.87,1.97,2.065]],(-s*.035,0,0))
    for target,ys in [(b,[.82,.875,.986,1.09,1.162,1.17]),(body,[1.178,1.187,1.319,1.436,1.582,1.703,1.83,1.95,2.065])]:
        target.skin([[port(s,y,z) for z in [.905,.968,1.022,1.037,1.045,1.069]] for y in ys],(-s*.045,0,0))
    wing=[]
    for y in [-2.103,-2.085,-2.059,-2.009,-1.95,-1.87,-1.74,-1.553,-1.345,-1.19,-1.02,-.91,-.797]:
        rim=hoodZ(.711,y)
        lip=port(s,y,rim-.019 if y>=-2.009 else .964)
        inner=(s*.715,y,rim)
        wing.append([inner,move(xyz(inner,lip,.55),2,.003),move(xyz(inner,lip,.86),2,.003),lip])
    body.skin(wing,[[move(v,2,-.005 if v[1]<-2.009 else -.015) for v in row] for row in wing])
    body.skin([[port(s,y,mix(.905,hoodZ(.711,y)-.019,u)) for u in [0,.466,.813,1]] for y in [-2.005,-1.95,-1.87,-1.74,-1.553,-1.345,-1.19,-1.02,-.91,-.797]],(-s*.034,0,0))
    # Rockers and supporting pillars below the waist.
    body.grid([[(s*x,y,z) for x,z in [(.747,.333),(.798,.333),(.825,.342),(.848,.366),(.85,.41),(.842,.426),(.779,.426),(.779,.463),(.747,.463)]] for y in [-.913,-.769,-.31,.155,.61,.867]],0,True,True)
    for y in [-.785,.281,1.174]:
        body.grid([[(s*x,y+dy,z) for x,dy in [(.746,-.045),(.761,-.045),(.769,-.017),(.771,.017),(.762,.046),(.746,.046)]] for z in ([.827,.925,1.052] if y>1 else [.417,.681,.851,1.052])],1,True,True)
    body.skin([[(s*x,y,z) for x in [.742,.797]] for y,z in [(.818,.416),(.86,.61),(.94,.761),(1.023,.837),(1.17,.852)]],(0,.038,0),1)
    # Tank filler on driver's side, thin rubber reveal and painted centre.
    if s>0:
        body.grid([[port(s,1.863+r*cos(i*pi/12),.936+r*sin(i*pi/12),dx) for i in range(24)] for r,dx in [(.078,-.001),(.078,.003),(.073,.004),(.07,.005)]],[1]*24,True,True)
        body.m[-1]=0
    for k,d in enumerate([a,b,body]):
        side_glass(s,tag,k,d)
        if k<2:d.make()

def side_glass(s,tag,k,d):
    a,b,c,e=[(-.673,.277,-.094,.324),(.285,1.17,.332,1.098),(1.178,2.147,1.106,1.974)][k]
    def side_point(y,z,dx=0):return s*(side(z)+dx),y,z
    rows=[];rings=[]
    for t in [0,.026,.076,.35,.72,.92,.974,1]:
        z=mix(1.079,1.535,t)
        v=(z-1.069)/.498
        radius=curve([(0,.021),(.026,.005),(.076,0)],min(t,1-t))
        lo=mix(a,c,v)+[.041,.052,.082][k]+radius*(2 if k==0 and t>.63 else .75)
        hi=mix(b,e,v)-[.044,.052,.118][k]-radius
        rows.append([side_point(y,z,-.007) for y in span(lo,hi,4)])
        rings.append((t,lo,hi,z))
    g=Part(('Glass_Door_F','Glass_Door_R','Glass_Quarter_')[k]+tag,side_point((a+b+c+e)/4,1.304,-.007))
    g.grid(rows,3,flip=s<0);g.make()
    pts=[(0,u,mix(rings[0][1],rings[0][2],u),rings[0][3]) for u in span(0,1,4)]
    pts+=[(v,1,hi,z) for v,lo,hi,z in rings[1:]]
    pts+=[(1,u,mix(rings[-1][1],rings[-1][2],u),rings[-1][3]) for u in span(1,0,4)[1:]]
    pts+=[(v,0,lo,z) for v,lo,hi,z in rings[-2:0:-1]]
    bead=[]
    for v,u,y,z in pts:
        endy=mix(mix(a,c,v),mix(b,e,v),u);endz=mix(1.069,1.567,v)
        def p(q,x):return side_point(mix(y,endy,q),mix(z,endz,q),x)
        bead.append([p(0,-.018),p(0,.002),p(.27,.005),p(.43,.001),p(1,0),p(1,-.032),p(.33,-.032)])
    d.grid(bead+[bead[0]],[1,1,1,0,0,4,1],True)
    if k==1:
        d.grid([[side_point(.855+dy-.004*t,mix(1.076,1.539,t),x) for dy,x in [(-.013,-.016),(-.013,.002),(.013,.002),(.013,-.016)]] for t in [0,.5,1]],1,True,True)
    if k==2:
        for y0 in [2.066,2.11]:
            body.grid([[side_point(y0+dy-.156*t,mix(1.092,1.526,t),x) for dy,x in [(-.015,.001),(-.01,.013),(.001,.013),(.01,.0)]] for t in [0,.5,1]], [1,0,0,0], True,True)
    if k<2:
        # Fixed inner B/C pillar.
        body.grid([[side_point(mix(b,e,t)+dy,mix(1.048,1.574,t),x) for dy,x in [(-.034,-.062),(.036,-.062),(.036,-.073),(-.034,-.073)]] for t in [0,.31,.66,1]], [1,4,4,4],True,True)
def roof():
    def p(x,y,dz=0):return x,y,top(y,x)+dz
    xs=[0,.18,.39,.551,.656,.693,.712]
    ys=[-.183,-.148,-.096,-.045,.09,.268,.455,.64,.926,1.32,1.60,1.87,1.998]
    def point(x,y):
        return x,y+.055*(x/.817)**2*max(0,1-(y+.183)/.14),top(y,x)
    for X,Y in [(xs,ys[:5]),(xs,ys[7:])]:
        body.skin([mirror([point(x,y) for x in X]) for y in Y],(0,0,-.021),0,4)
    for s in [-1,1]:
        body.skin([[point(x*s,y) for x in xs[2:]] for y in ys[4:8]],(0,0,-.021),0,4)
        rows=[]
        for y in ys[2:]:
            x,q,z=point(.712*s,y)
            rows.append([(s*w,q,h) for w,h in [(.675,max(z-.012,1.582)),(.699,max(z+.011,1.589)),(.712,max(z,1.584)),(.718,max(z-.009,1.58)),(.717,1.571),(.675,1.571)]])
        body.grid(rows,0,True,True)
        body.grid([[(s*x,y,z) for x,z in [(.643,1.526),(.675,1.526),(.679,1.568),(.675,1.59),(.643,1.59)]] for y in [-.142,.272,.54,1.118,1.542,1.973]],1,True,True)
    # Close the gaps between the curved windscreen header and the roof.
    for y0,w,d in [(-.181,.673,.055),(1.977,.637,0)]:
        rows=[]
        for x in span(-w,w,12):
            q=y0+d*(x/.817)**2
            rows.append([(x,q+dy,z) for dy,z in ([(0,1.569),(.004,1.599),(.034,1.598),(.037,1.565)] if d else [(0,1.551),(0,1.594),(.023,1.592),(.024,1.552)])])
        body.grid(rows,1,True,True)
    pane=Part('Glass_Sunroof',(0,.365,1.642))
    pane.grid([[p(x,y,-.002) for x in span(-.378,.378,8)] for y in span(.102,.628,4)],3);pane.make()
    ring=[]
    for dx,dy in [(1,1),(1,0),(1,-1),(.5,-1),(0,-1),(-.5,-1),(-1,-1),(-1,0),(-1,1),(-.5,1),(0,1),(.5,1)]:
        ring.append([p(dx*x,.365+dy*y,z) for x,y,z in [(.378,.263,-.009),(.378,.263,0),(.386,.27,0),(.391,.276,0),(.391,.276,-.019)]])
    body.grid(ring+[ring[0]],1,True)

def rear_y(x,z):
    return 2.228-.015*(x/.653)**2-max(0,z-1.048)*.333

def windshield(front,d):
    if front:
        def surf(x,z,offset=0):
            return x,-.76+(z-1.148)*(.577/.426)+.055*(x/.817)**2-offset,z
        z1,z2=1.148,1.574
        w1,w2=.773,.673
    else:
        def surf(x,z,offset=0):
            return x,rear_y(x,z)+offset,z
        z1,z2=1.048,1.586
        w1,w2=.653,.628
    rows=[];rings=[]
    for t in [0,.024,.075,.16,.365,.625,.837,.92,.975,1]:
        z=mix(1.161 if front else 1.079,1.555 if front else 1.53,t)
        r=curve([(0,.057),(.024,.022),(.075,.006),(.16,0)],min(t,1-t))
        w=mix(w1,w2,t)-(.018 if front else .029)-r
        rows.append([surf(x,z) for x in span(-w,w,12)])
        rings.append((t,w,z))
    g=Part('Glass_Windshield' if front else 'Glass_Rear',surf(0,1.307));g.grid(rows,3,flip=not front);g.make()
    bounds=[(0,u,u*rings[0][1],rings[0][2]) for u in span(-1,1,8)]
    bounds.extend((t,1,w,z) for t,w,z in rings[1:])
    bounds.extend((1,u,u*rings[-1][1],rings[-1][2]) for u in span(1,-1,8)[1:])
    bounds.extend((t,-1,-w,z) for t,w,z in rings[-2:0:-1])
    rail=[]
    for t,u,x,z in bounds:
        ex=mix(w1,w2,t)*u;ez=mix(z1,z2,t)
        def q(r,k):return surf(mix(x,ex,r),mix(z,ez,r),k)
        rail.append([q(0,-.014),q(0,.002),q(.29,.0065),q(.55,.002),q(1,0),q(1,-.032),q(.45,-.032)])
    d.grid(rail+[rail[0]],[1,1,1,1 if front else 0,0,4,1],True)
    for s in [-1,1]:
        post=[]
        for t in [0,.19,.39,.58,.79,1]:
            z=mix(1.074,1.567,t)
            end=(s*side(z),mix(-.69,-.108,t) if front else mix(2.147,1.974,t),z)
            h=mix(z1,z2,t)
            edge=surf(s*(mix(w1,w2,t)+(0 if front else .008)),h)
            if front:
                post.append([edge,move(xyz(edge,end,.53),0,.005*s),end,move(end,0,-.03*s),move(edge,1,.022)])
            else:
                post.append([edge,move(xyz(edge,end,.42),1,.018),move(xyz(edge,end,.78),1,.019),end,move(end,0,-.038*s),move(edge,1,-.061)])
        body.grid(post,[0,0,0,4,4] if front else [0,0,0,0,4,4],True,True)
        if front:
            body.grid([[(s*(side(z)-x),mix(-.694,-.108,(z-1.069)/.498)+dy,z) for x,dy in [(.074,-.021),(.061,-.021),(.061,.037),(.074,.037)]] for z in [1.052,1.18,1.309,1.439,1.584]],1,True,True)

def front_fascia():
    body.skin([mirror([(x,-2.042+.03*(x/.837)**2,z) for x in [0,.214,.389,.476,.672,.784,.833]]) for z in [.396,.638,.701,.804,.953]],(0,.029,0),1)
    body.skin([mirror([(x,-.76+.055*(x/.817)**2,z) for x in [0,.235,.391,.582,.675,.765]]) for z in [.386,.722,.988,1.148]],(0,.045,0),1)
    for s in [-1,1]:
        body.grid([[(s*x,y,max(1.076,z+dz)) for x,y,z in [(.714,-.797,1.139),(.714,-.725,1.143),(.778,-.708,1.144),(.819,-.699,1.093),(.814,-.797,1.139)]] for dz in [-.068,0]],0,True,True)
def bonnet():
    d=Part('Hood')
    xs=[0,.032,.038,.12,.246,.368,.455,.477,.5,.519,.61,.697,.711]
    ys=[-2.122,-2.114,-2.085,-2.043,-2.017,-2.005,-1.876,-1.75,-1.536,-1.28,-1.145,-1.003,-.876,-.795,-.774]
    rows=[]
    for y in ys:
        row=[]
        for x in xs:
            t=x/.711
            yy=y+mix(.019,.042,(y+2.122)/1.348)*t*t
            z=hoodZ(x,y)+.006*t*t if y==-2.122 else hoodZ(x,y)
            if y==-.774:z-=.004
            row.append((x,yy,z))
        rows.append(mirror(row))
    d.skin(rows,[[move(v,2,-curve([(-2.122,.005),(-2.066,.006),(-2.007,.019)],v[1])) for v in row] for row in rows])
    d.skin([[(x,y,hoodZ(x,y)-.027) for x in [-.461,-.402,-.29,0,.29,.402,.461]] for y in [-1.889,-1.69,-1.446,-1.195,-.93]],(0,0,.009),1)
    for s in [-1,1]:
        d.grid([[(s*x,y,hoodZ(x,y)-.017+d) for x,d in [(.559,0),(.581,-.022),(.626,-.022),(.646,0)]] for y in [-1.975,-1.86,-1.425,-1.084,-.862]],0,True,True)
    d.make()
def rear_fascia():
    for s in [-1,1]:
        rows=[]
        for z in [1.022,1.039,1.048,1.069]:
            a=(s*.661,rear_y(.661,z),z)
            b=(s*side(z),2.147,z)
            rows.append([a,move(xyz(a,b,.42),1,.013),move(xyz(a,b,.79),1,.021),b,port(s,2.065,z)])
        body.skin(rows,[[move(move(p,0,-s*.01*(i/4)),1,-.034*(1-i/4)) for i,p in enumerate(r)] for r in rows])
        body.skin([[(s*x,2.123,z) for x in [.661,.72,.792,.819]] for z in [.506,.72,.864,1.038]],(0,-.06,0),1)
        body.grid([[(s*x,2.19+y,z) for x,y in [(.659,0),(.691,0),(.691,-.08),(.659,-.08)]] for z in [.686,.815,.946,1.038]],0,True,True)
    body.skin([mirror([(x,2.173,z) for x in [0,.295,.547,.678,.809]]) for z in [.474,.614,.716]],(0,-.091,0))
    d=Part('Trunk')
    rows=[]
    for z in [.729,.737,.753,.778,.79,.799,.817,.91,1.003,1.019,1.027,1.042,1.048]:
        def face(x):
            r=max(abs(z-.91)/.093,x/.205)
            inset=curve([(0,1),(1,1),(1.08,.17),(1.135,0)],r)
            return x,mix(rear_y(x,z),2.196,inset),z
        rows.append(mirror([face(x) for x in [0,.127,.19,.205,.226,.237,.424,.614,.647,.653]]))
    d.skin(rows,[[(x,2.155,z) for x,y,z in row] for row in rows],0,4)
    windshield(False,d)
    d.make()
def base():
    for s in [-1,1]:
        body.grid([[(s*x,y,z+curve([(-1.997,.15),(-1.18,.068),(-.74,0),(.827,0),(1.425,.09),(2.106,.124)],y)) for x,z in [(.362,.272),(.43,.272),(.43,.411),(.362,.411)]] for y in [-1.997,-1.41,-.741,.021,.827,1.425,2.106]],1,True,True)
    body.skin([[(x*(.437/.584 if y<=-.795 else 1),y,.412+curve([(-2.01,.014),(-1.41,0),(.69,0),(1.28,.074),(2.16,.124)],y)) for x in [-.584,-.315,0,.315,.584]] for y in [-2.038,-1.345,-.795,-.382,.197,.69,1.28,1.88,2.154]],(0,0,-.061),1)
    body.skin([[(x,y,.45) for x in [-.778,-.55,.55,.778]] for y in [-.897,-.71,-.102,.444,.891]],(0,0,-.052),1)
    body.skin([[(x,y,.56) for x in [-.761,-.586,.586,.761]] for y in [1.783,1.973,2.15]],(0,0,-.089),1)

def build():
    global mats,body
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats=[]
    for name,color,metallic,rough in [('Paint',(.09,.136,.075,1),.47,.236),('Gasket',(.011,.013,.017,1),.03,.5),('Roof rail',(.48,.49,.5,1),.82,.21),('Glass',(.065,.105,.139,.34),.2,.22),('Headlining',(.25,.253,.25,1),.01,.8),('ZJ wheel liner',(.0015,.0017,.002,1),0,.95)]:
        m=bpy.data.materials.new(name);m.diffuse_color=color;m.metallic=metallic;m.roughness=rough
        mats.append(m)
    body=Part('Body')
    for s,tag in [(1,'L'),(-1,'R')]:
        sidepanels(s,tag)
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
    from sections import fit
    fit(bpy.context.scene.objects)
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'body.blend'))
if __name__=='__main__':build()
