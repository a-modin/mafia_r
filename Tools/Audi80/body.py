"""Audi 80 Typ 89. Independent hand-lofted bodywork and movable panels.
ZJ part writer handles seam welding separately for each closed pressing."""
from pathlib import Path
import sys
import bpy,bmesh
from math import sin,cos,pi,sqrt
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).parent.resolve()))
from layout import out,pivots,nose,tail,belt
from surfaces import mix,curve,width,windshield,panel,side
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
            e.smooth=e.is_manifold and e.calc_face_angle()<.94 and e.link_faces[0].material_index==e.link_faces[1].material_index
        bm.to_mesh(me);bm.free();me.update()
        if self.name=="Body" or self.name.startswith("Door_"):
            # Share the designed flank normal at the junctions of the skins,
            # preserving hard edges on the actual returns and arch lips.
            normals=[norm.vector.copy() for norm in me.corner_normals]
            for p in me.polygons:
                if abs(p.normal.x)<.84 or me.materials[p.material_index].name!="Paint":continue
                for i in p.loop_indices:
                    x,y,z=me.vertices[me.loops[i].vertex_index].co+Vector(self.p)
                    if z>.946 or abs(y)>1.932 or abs(abs(x)-side(y,z))>.001:continue
                    a=(side(y+.035,z)-side(y-.035,z))/.07
                    b=(side(y,z+.035)-side(y,z-.035))/.07
                    normals[i]=Vector((1 if x>0 else -1,-a,-b)).normalized()
            me.normals_split_custom_set(normals)
        ob=bpy.data.objects.new(self.name,me);bpy.context.collection.objects.link(ob)
        ob.location=self.p
        return ob

def port(s,y,z,d=0):
    return s*(side(y,z)+d),y,z

def pane(s,k,u,v,inset=0):
    # Side openings share the lower glass strip and the roof's gutter.
    left=[-.758,.267,1.068][k]
    right=[.267,1.068,1.532][k]
    low=mix(left,right,u)
    high=mix([-.122,.328,.835][k],[.328,.835,.907][k],u)
    y=mix(low,high,v)
    if k==0:y-=.031*(1-u)*4*v*(1-v)
    if k>0:y+=.012*(u if k==1 else 1-u)*4*v*(1-v)
    z=mix(belt(low),[mix(1.297,1.334,u),mix(1.334,1.338,u),mix(1.338,1.328,u)][k],v)
    return port(s,y,z-.010*v,inset)

def windows(s,tag,k,host):
    # Compress radius of the triangular fixed light towards the rear pillar.
    n=4 if k!=2 else 3
    def limits(v):
        a,b=((.064,.041),(.041,.032),(.019,.052))[k]
        l,r=[(1.025,.45),(.8,.507),(.464,.072)][k]
        corner=curve([(0,.027),(.035,.007),(.10,0)],min(v,1-v)) if k!=2 else .004
        w=mix(l,r,v)
        return (a+corner)/w, 1-(b+corner)/w
    bottom=.065
    top=.922 if k!=2 else .846
    steps=[0,.052,.245,.55,.82,.955,1] if k!=2 else [0,.17,.4,.7,1]
    loop=[];rows=[]
    for v in steps:
        v2=mix(bottom,top,v)
        a,b=limits(v2)
        row=[]
        for u in span(0,1,n):
            u2=mix(a,b,u)
            row.append(pane(s,k,u2,v2,-.009))
            if u in (0,1) or v in (0,1):
                q=.006 if k!=2 else .001
                edge=mix(q,1-q,u)
                loop.append((u if v==0 else 1+v if u==1 else 3-u if v==1 else 4-v,edge,v,u2,v2))
        rows.append(row)
    gl=Part(('Glass_Door_F','Glass_Door_R','Glass_SideRear_')[k]+tag,pane(s,k,.5,.5,-.009))
    gl.grid(rows,3,flip=s<0);gl.make()
    ring=[]
    for key,u,v,a,b in sorted(loop):
        def p(t,d):return pane(s,k,mix(u,a,t),mix(v,b,t),d)
        ring.append([p(0,-.007),p(.18,.001),p(.74,.002),p(.94,.001),p(1,-.005),p(1,-.018),p(.03,-.018)])
    host.grid(ring+[ring[0]],[1,1,1,1,1,1,1],True)
    host.edges.append(len(host.v))

def door(s,tag,k):
    obj=Part('Door_'+('Rear_' if k else 'Front_')+tag)
    rows=[];back=[]
    for v in [0,.016,.143,.302,.43,.598,.74,.836,.925,.976,1]:
        a,b=panel(v,k)
        row=[];inside=[]
        for u in [0,.013,.18,.38,.59,.79,.982,1]:
            y=mix(a+.0035,b-.0035,u)
            z=mix(.278,belt(y)-.002,v)
            d=-.00032 if u in [0,1] or v in [0,1] else 0
            row.append(port(s,y,z,d))
            dy=.034 if u<.02 else -.035 if u>.98 else 0
            inside.append(port(s,y+dy,z,-.038))
        rows.append(row);back.append(inside)
    obj.skin(rows,back)
    obj.grid([[port(s,y,belt(y)+h,d) for d,h in [(-.005,-.006),(-.005,.009),(-.029,.009),(-.031,-.006)]] for y in span(a+(.023 if not k else .006),b-(.017 if k else .006),5)],1,True,True)
    windows(s,tag,k,obj)
    obj.make()

# Hood and shoulders. The crease drifts outboard and disappears into the A-post.
def hoodpoint(s,u,t):
    x=mix(.688,.737,t)*u
    y0=nose(x,.705)
    y1=-.969+.110*u*u
    y=mix(y0,y1,t)
    z=curve([(0,.705),(.012,.725),(.033,.744),(.071,.759),(.16,.781),(.38,.817),(.6,.846),(.84,.868),(1,.882)],t)
    z+=mix(-.022,.007,t)*u*u*min(1,t/.085)
    z+=curve([(0,0),(.72,0),(.79,.002),(.822,.006),(.86,.006),(.92,.001),(1,0)],u)*min(1,t/.1,(1-t)/.12)
    return s*x,y,z
hoodts=[0,.012,.033,.071,.16,.27,.38,.49,.60,.72,.84,.945,.99,1]
def hood():
    obj=Part('Hood')
    us=[0,.143,.29,.45,.61,.72,.79,.822,.86,.92,.986,1]
    rows=[mirror([hoodpoint(1,u,t) for u in us]) for t in hoodts]
    inner=[[(x*.994,y+max(0,.009-t*.08),z-min(.019,.004+.117*t)) for x,y,z in row] for row,t in zip(rows,hoodts)]
    obj.skin(rows,inner)
    # Stamped reinforcement and sound absorber.
    def pt(x,t,d):
        a,b,c=hoodpoint(1,abs(x),t)
        return (-a if x<0 else a),b,c-d
    obj.skin([[pt(u,t,.021) for u in span(-.692,.692,6)] for t in [.14,.27,.38,.49,.6,.72,.84,.9]],(0,0,-.008),5)
    for s in (-1,1):
        obj.grid([[pt(u*s,t,d) for u,d in [(.74,.017),(.79,.036),(.85,.036),(.909,.017)]] for t in hoodts[4:-2]],0,True,True)
    obj.make()
def shoulder(s,u,t):
    # Roll across wing to side. Nose wraps over the lamp corner.
    start=hoodpoint(s,1,t)
    end=port(s,mix(-1.945,-.758,t),curve([(0,.704),(.07,.717),(.38,.772),(.74,.818),(.84,.841),(.945,.88),(1,.902)],t))
    if t<.17:end=move(end,0,s*.01*(1-t/.17))
    if u==1:return end
    if u==0:return move(start,0,s*.004)
    p=xyz(move(start,0,s*.004),end,1-(1-u)**1.39)
    z=mix(start[2],end[2],1-cos(u*pi/2))
    return p[0],mix(p[1],mix(start[1],end[1],u),max(0,1-t/.25)),z+.003*sin(u*pi)
def fore(s):
    rows=[[shoulder(s,u,t) for u in [0,.30,.57,.79,.932,1]] for t in hoodts]
    body.skin(rows,[[(x-s*.003*u/5,y,z-.012) for u,(x,y,z) in enumerate(r)] for r in rows])
    # Seal the cowl, leaving the full bonnet free to rise.
    body.skin([[(s*x,y,z) for x,y,z in [( .741,-.858,.885),(.769,-.78,.882)]] ,
               [(s*x,y,z) for x,y,z in [(.686,-.858,.869),(.719,-.785,.88)]]],(0,0,-.011),1)

def deck(s,u,t):
    x=u*mix(.692,.686,t)
    y0=1.706-.093*(x/.737)**2
    y1=tail(x,.85)-.007
    z=curve([(0,.994),(.55,.99),(.795,.986),(.868,.981),(.916,.971),(.951,.951),(.981,.912),(1,.851)],t)
    return s*x,mix(y0,y1,t),z-.014*u*u*min(1,(1-t)/.15)
deckts=[0,.03,.245,.55,.795,.868,.916,.951,.981,1]
def aftedge(s,u,t):
    a=move(deck(s,1,t),0,s*.004)
    b=port(s,mix(1.532,1.945,t),curve([(0,belt(1.532)),(.72,.961),(.852,.949),(.91,.935),(.962,.897),(1,.849)],t))
    b=move(b,0,s*.028*t**6)
    p=xyz(a,b,1-(1-u)**1.39);z=mix(a[2],b[2],1-cos(u*pi/2))
    return p[0],mix(a[1],b[1],u),z+.003*sin(u*pi)
def aft(s):
    rows=[[aftedge(s,u,t) for u in [0,.28,.54,.79,.93,1]] for t in deckts]
    body.skin(rows,[[(x-s*.003*u/5,y,z-.011) for u,(x,y,z) in enumerate(r)] for r in rows])
    # Body return below rear lamps.
    rows=[]
    for z in [.581,.595,.612,.655,.669]:
        row=[(s*x,tail(x,z)-.007,z) for x in [.603,.626,.682,.731,.771,.791,.801]]
        row.extend([port(s,2.01,z),port(s,1.94,z)])
        rows.append(row)
    body.skin(rows,[[(x-s*.013*(u/8)**5,y-.014*(1-u/8),z) for u,(x,y,z) in enumerate(r)] for r in rows])
    body.skin([[(s*x,tail(x,z)-.063,z) for x in [.616,.718,.777]] for z in [.63,.78,.88]],(0,-.012,0),5)
def trunk():
    obj=Part('Trunk')
    rows=[mirror([deck(1,u,t) for u in [0,.2,.4,.56,.72,.86,.96,1]]) for t in deckts]
    obj.skin(rows,[[(x,y-.012*t**5,z-.015*(1-t**4)) for x,y,z in row] for row,t in zip(rows,deckts)])
    rows=[];back=[]
    for z in [.589,.598,.624,.651,.663,.67,.685,.753,.832,.848,.854]:
        row=[];inner=[]
        for x in [0,.13,.262,.275,.304,.312,.376,.477,.591,.597]:
            y=tail(x,z)-.007
            y=mix(y,2.13,min(1,max(0,(z-.651)/.021))*min(1,max(0,(.854-z)/.008))*min(1,max(0,(.312-x)/.03)))
            if x>=.312 and .67<=z<=.848:y=tail(x,z)-.06
            row.append((x,y,z));inner.append((x,tail(x,z)-.073,z))
        rows.append(mirror(row));back.append(mirror(inner))
    obj.skin(rows,back)
    obj.make()

def fender(s,rear):
    # Radial pressings transition to the common shoulder at equal quarter arcs.
    c=1.273 if rear else -1.273
    radius=.352 if rear else .347
    path=[(-1,.175,0)]+[(-cos(a),.30,sin(a)) for a in span(0,pi,18)]+[(1,.175,0)]
    arch=[];liners=[];inners=[];wipe=[]
    # At both ends the rolled flange disappears behind the wraparound skirt.
    z_end=.293 if rear else .187
    path[-1 if rear else 0]=(1 if rear else -1,z_end,0)

    for dy,z,dz in path:
        def point(r,x):
            return s*x,c+r*dy,z+r*dz
        q=point(.380,0);end=port(s,q[1],q[2])
        arch.append([point(radius,.794),point(radius,.839),point(radius+.005,.846),point(radius+.012,.8475),point(radius+.022,.842),end,move(end,0,-s*.014),point(radius+.009,.794)])
        gutter=.521 if rear else .426
        liners.append([point(radius,gutter),point(radius,.804),point(radius+.01,.804),point(radius+.01,gutter)])
        inners.append([point(radius,gutter),(s*gutter,c+radius*dy,.18+.103*max(0,dy) if rear else .17)])
        wipe.append(end)
    body.grid(arch,0,True,True)
    body.grid(liners,5,True,True)
    body.skin(inners,(-s*.012,0,0),5)
    # From the crest of each arch to the wing. Shared lip covers transitions.
    sign=1 if rear else -1
    edge=aftedge if rear else shoulder
    ts=deckts if rear else hoodts
    seam=[edge(s,1,t) for t in ts]
    if rear:
        seam=[port(s,y,belt(y)) for y in [1.067,1.176,1.286,1.414]]+seam
    midlevel=.694
    body.skin([[a,port(s,a[1],mix(a[2],midlevel,.57)),port(s,a[1],midlevel)] for a in (wipe[10:-1] if rear else wipe[1:-1])],(-s*.012,0,0))
    outer=[]
    for z in [z_end,.322,.389,.479,.586,.641,.669,.694]:
        y=c+sign*.380
        outer.append([port(s,mix(y,1.945*sign,u),z,-.018*u*max(0,(.43-z)/.14)) for u in [0,.38,.72,1]])
    body.skin(outer,(-s*.015,0,0))
    # Fill the section between the wheel lip and the door jamb.
    pillar=[]
    if rear:
        for x,y,z in wipe[:11]+[port(s,c,midlevel)]:
            doorY=panel(max(0,(z-.278)/.68),True)[1]+.006
            pillar.append([port(s,mix(doorY,y,u),z) for u in [0,.28,.66,1]])
    else:
        for z in [.175,.278,.364,.49,.575,.622,.657,.694]:
            doorY=panel(max(0,(z-.278)/.626))[0]-.004
            pillar.append([port(s,mix(doorY,c+.38,u),z) for u in [0,.34,.72,1]])
    body.skin(pillar,[[move(move(p,0,-s*.015),1,sign*min(.017,.30*abs(row[-1][1]-p[1]))) for p in row] for row in pillar])
    upper=[]
    for a in seam:
        y=a[1];row=[]
        for t in [0,.29,.58,.8,.927,1]:
            z=mix(midlevel,a[2],t)
            taper=max(0,1-abs(y-seam[0 if rear else -1][1])/.27)
            adj=(panel((z-.278)/(.68 if rear else .626),rear)[1 if rear else 0]+sign*.004-seam[0 if rear else -1][1])*taper
            row.append(port(s,y+adj,z) if t!=1 else a)
        upper.append(row)
    body.skin(upper,[[move(move(p,0,-s*.016),1,.003*sign if i==(0 if rear else len(upper)-1) else 0) for p in row] for i,row in enumerate(upper)])

def glass(rear):
    # Tapered laminated windscreen or rear pane, with a folded rubber seal.
    name='Glass_Rear' if rear else 'Glass_Windshield'
    g=Part(name,windshield(0,.5,rear))
    ts=span(0,1,7)
    us=span(-1,1,12)
    rows=[[windshield(u*width(t,rear),t,rear) for u in us] for t in ts]
    g.grid(rows,3,flip=rear)
    g.make()
    ring=[]
    for t,u in ([(0,u) for u in us[:-1]]+[(t,1) for t in ts[:-1]]+[(1,u) for u in us[:0:-1]]+[(t,-1) for t in ts[:0:-1]]):
        def p(a,h):
            v=mix(t,.5,.068*a)
            return move(windshield(width(v,rear)*u*(1-.026*a),v,rear),2,h)
        ring.append([p(-.21,-.008),p(-.21,.002),p(.66,.0035),p(1,0),p(1,-.013),p(-.16,-.016)])
    body.grid(ring+[ring[0]],1,True)
    body.edges.append(len(body.v))

def roof():
    rows=[];back=[]
    for t,z in [(0,1.31),(.032,1.328),(.075,1.346),(.146,1.363),(.265,1.378),(.415,1.388),(.556,1.395),(.664,1.397),(.786,1.393),(.86,1.388),(.942,1.375),(.983,1.361),(1,1.352)]:
        row=[]
        for u in [0,.166,.333,.5,.667,.833,1]:
            a=windshield(u*width(1),1)
            b=windshield(u*width(1,True),1,True)
            x,y,_=xyz(a,b,t)
            row.append((x+.018*4*t*(1-t)*u,y,z-mix(.027,.03,t)*u*u))
        rows.append(mirror(row))
    body.skin(rows,[[(x,y,z-(.003 if i in (0,len(rows)-1) else .016)) for x,y,z in row] for i,row in enumerate(rows)],0,4)
    for s in (-1,1):
        rail=[]
        for row in rows:
            a=row[0 if s<0 else -1]
            y=a[1]; z=curve([(-.188,1.285),(-.122,1.298),(.328,1.335),(.835,1.339),(.907,1.329),(.963,1.321)],y)
            y -= .056*max(0,1-(.963-y)/.11)
            b=port(s,y,z)
            rail.append([a,move(xyz(a,b,.47),2,.002),b,move(b,2,-.005),move(a,2,-.015)])
        body.grid(rail,[0,0,1,4,4],True,True)
        # Continuous seal behind the top edge of each closed door.
        body.grid([[port(s,y,z+dz,d) for d,dz in [(-.027,-.03),(-.027,-.003),(-.053,-.003),(-.053,-.03)]] for y,z in [(-.139,1.301),(.023,1.31),(.328,1.335),(.578,1.337),(.845,1.339)]],1,True,True)
        for k in (0,1):
            post=[]
            for t in span(0,1,7):
                a=windshield(s*width(t,k),t,k)
                b=pane(s,2 if k else 0,1 if k else 0,t)
                post.append([a,move(xyz(a,b,.44),0,s*.01*(1-t**6)),b,move(b,0,-s*.042),move(a,2,-.026)])
            body.grid(post,[0,0,1,4,4],True,True)
        # B-pillar and the backing plate behind the rear shut.
        for k in (0,1):
            col=[]
            for t in [0,.18,.47,.77,1]:
                a=pane(s,k,1,t)
                col.append([(a[0]-s*x,a[1]+y,a[2]) for x,y in [(.041,-.028),(.041,.032),(.061,.035),(.064,-.037)]])
            body.grid(col,1,True,True)
        # Rocker and jambs
        body.grid([[(s*x,y,z) for x,z in [(.713,.175),(.786,.175),(.805,.194),(.813,.258),(.811,.274),(.757,.274),(.757,.303),(.713,.303)]] for y in [-.887,-.79,-.415,0,.39,.755,.887]],1,True,True)
        for a,b in [(-.826,-.78),(.226,.289)]:
            body.grid([[port(s,y,z,d) for y,d in [(a,-.06),(b,-.06),(b,-.103),(a,-.103)]] for z in [.249,.536,.721,.856,.95 if a>0 else .90]],1,True,True)
        body.skin([[port(s,panel(t,True)[1]+d,mix(.278,.963,t),-.066) for d in [-.039,.044]] for t in [0,.22,.46,.61,.77,.89,1]],(-s*.034,0,0),1)

def foundation():
    # Shield and lower fascia under grille and turn signals.
    rows=[]
    for z in [.475,.518,.539,.553]:
        row=[(x,nose(x,z),z) for x in [0,.19,.39,.58,.695,.742,.785,.803]]
        row.extend([(.806,-1.993,z),(.803,-1.942,z)])
        rows.append(mirror(row))
    body.skin(rows,[[(x*.988,y+.021,z) for x,y,z in row] for row in rows])
    body.skin([[(x,-1.929,z) for x in [-.79,-.62,-.39,0,.39,.62,.79]] for z in [.27,.503,.625,.712]],(0,.026,0),5)
    # Firewall, rear bulkhead, chassis, spare wheel well, lower sills.
    body.skin([[windshield(u*.729,0) for u in span(-1,1,12)],[(u*.729,-.777,.263) for u in span(-1,1,12)]],(0,.026,0),5)
    body.skin([[(x*w,y,z) for x in [-1,-.70,0,.7,1]] for y,z,w in [(1.072,.26,.516),(1.2,.73,.516),(1.22,.78,.705),(1.286,.923,.736),(1.577,.956,.736)]],(0,.009,-.023),5)
    body.skin([[(x,y,.258) for x in [-.763,-.526,0,.526,.763]] for y in [-.902,-.627,-.213,.126,.52,.922]],(0,0,-.078),5)
    body.skin([[(u*w,y,z) for u in [-1,-.765,-.34,0,.34,.765,1]] for w,y,z in [(.72,-1.929,.258),(.771,-1.636,.225),(.431,-1.616,.22),(.431,-.873,.204),(.525,.86,.206),(.525,1.63,.32),(.775,1.663,.32),(.775,2.053,.348)]],(0,0,-.048),5)
    for s in [-1,1]:
        body.grid([[(s*x,y,z+d) for x,d in [(.328,0),(.386,0),(.386,.079),(.328,.079)]] for y,z in [(-1.899,.143),(-1.279,.12),(-.517,.134),(.59,.134),(1.527,.226),(1.966,.29)]],5,True,True)

def build():
    global mats,body
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats=[]
    for name,color,metallic,rough in [('Paint',(.205,.021,.043,1),.47,.236),('Gasket',(.011,.013,.017,1),.03,.5),('Aluminium',(.48,.49,.5,1),.82,.21),('Glass',(.065,.105,.139,.34),.2,.22),('Headlining',(.25,.253,.25,1),.01,.8),('Underseal',(.008,.009,.011,1),0,.87)]:
        m=bpy.data.materials.new(name);m.diffuse_color=color;m.metallic=metallic;m.roughness=rough
        mats.append(m)
    body=Part('Body')
    for s,tag in [(1,'L'),(-1,'R')]:
        for k in [0,1]:
            door(s,tag,k)
            fender(s,k)
        windows(s,tag,2,body)
        fore(s);aft(s)
    glass(False);glass(True)
    hood();trunk()
    foundation();roof()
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
