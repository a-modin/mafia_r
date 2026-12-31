"""Editable body lofts. Run in Blender 4.4 from the project root."""
from pathlib import Path
import sys
import bpy, bmesh
from mathutils import Vector
from math import sin,cos,pi
sys.path.insert(0,str(Path(__file__).parent.resolve()))
from layout import out,pivots,stations

def lerp(a,b,t): return a+(b-a)*t
def curve(seq,t):
    for (x,a),(y,b) in zip(seq,seq[1:]):
        if t<=y:return lerp(a,b,max(0,(t-x)/(y-x)))
    return seq[-1][1]
def width(y):return curve([(a,b) for a,b,*_ in stations],y)
def waist(y):return curve([(a,c) for a,b,c,d in stations],y)
def offset(z,b):
    return curve([(.24,-.078),(.263,-.057),(.31,-.042),(.365,-.027),(.447,-.014),
                  (.511,-.009),(.525,-.009),(.533,-.014),(.543,-.012),(.61,-.004),
                  (.69,-.002),(.739,-.005),(.778,-.013),(b-.014,-.011),(b-.008,-.006),(b,0)],z)
def hoodZ(x,y):
    if y<0:return curve([(-1.63,.843),(-1.60,.865),(-1.54,.885),(-1.3,.904),(-1.08,.915),(-.766,.923)],y)-.018*(x/.56)**2
    return curve([(1.215,.935),(1.54,.927),(1.78,.908),(1.84,.895),(1.89,.873),(1.92,.84)],y)-.018*(x/.57)**2

class Mesh:
    def __init__(self,name,p=None):
        self.name=name
        self.v=[]; self.f=[]; self.ids=[]
        self.p=p or pivots.get(name,(0,0,0))
    def grid(self,rows,m=0,wrap=False,flip=False):
        for i,row in enumerate(rows):
            assert not i or len(row)==n, self.name
            j=len(self.v);n=len(row)
            self.v.extend(row)
            if i:
                for k in range(n if wrap else n-1):
                    a,b=j+k,j+(k+1)%n
                    q=(a-n,a,b,b-n)
                    self.f.append(q[::-1] if flip else q)
                    self.ids.append(m if isinstance(m,int) else m[i-1])
    def make(self,parent=None):
        mesh=bpy.data.meshes.new(self.name)
        mesh.from_pydata([Vector(p)-Vector(self.p) for p in self.v],[],self.f)
        used=sorted(set(self.ids))
        for i in used:mesh.materials.append(mats[i])
        for p,index in zip(mesh.polygons,self.ids):
            p.material_index=used.index(index)
            p.use_smooth=True
        bm=bmesh.new();bm.from_mesh(mesh)
        bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.000009)
        bmesh.ops.dissolve_degenerate(bm,edges=bm.edges[:],dist=.000001)
        # Each strip's winding follows the outside. Align all connected faces.
        if not self.name.startswith('Glass_'): bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
        bm.normal_update()
        for e in bm.edges:
            e.smooth=e.is_manifold and e.calc_face_angle()<.81 and e.link_faces[0].material_index==e.link_faces[1].material_index
        bm.to_mesh(mesh);bm.free()
        mesh.update()
        ob=bpy.data.objects.new(self.name,mesh);bpy.context.collection.objects.link(ob)
        ob.location=self.p
        if parent:
            ob.parent=parent;ob.location=Vector(self.p)-parent.location
        return ob

def shift(p,k,d):
    q=list(p);q[k]+=d;return tuple(q)

def side(s,y,z,extra=0):
    return (s*(width(y)+offset(z,waist(y))+extra),y,z)

def end_profile(front,b):
    return ([.365,.401,.447,.487,.511,.525,.533,.543,.615,.69,.74,.777,b-.014] if front else [.419,.446,.511,.525,.533,.54,.55,.641,.71,.768,.786,.797,.802])+[b-.008,b]

def arch(s,front):
    if front:
        arc=[(-1.63,.365),(-1.613,.336),(-1.56,.312),(-1.50,.308),(-1.478,.312),(-1.446,.334)]
        arc += [(-1.08-.355*cos(t),.302+.353*sin(t)) for t in (i*pi/24 for i in range(1,25))]
        arc+=[(-.702,.277),(-.691,.254),(-.674,.247),(-.661,.247)]
    else:
        arc=[(.279,.247),(.389,.247),(.52,.247),(.604,.248),(.648,.252),(.675,.263),(.702,.284),(.73,.316),(.802,.425),(.83,.46),(.866,.478),(.918,.485),(1.015,.487),(1.139,.487),(1.268,.487),(1.346,.484),(1.393,.473),(1.424,.451),(1.441,.423),(1.449,.382),(1.451,.335),(1.45,.306),(1.465,.298),(1.55,.305),(1.7,.32),(1.836,.345),(1.88,.369),(1.92,.419)]
    # Follow the stamped lip with loops, easing them into the crease and waist.
    rows=[]
    for i,(y,z) in enumerate(arc):
        y1,z1=arc[max(0,i-1)];y2,z2=arc[min(len(arc)-1,i+1)]
        dy,dz=Vector((z1-z2,y2-y1)).normalized()
        strength=1 if (5<=i<=30 if front else 6<=i<=19) else 0
        row=[side(s,y,z,-.022),side(s,y,z,.002*strength)]
        for r,d in [(.005,.007),(.013,.006),(.022,.001)]:
            row.append(side(s,y+r*dy*strength,z+r*(dz if strength else 1),d*strength))
        yy,zz=row[-1][1:]
        b=waist(yy)
        for k in [.452,.51,.525,.533,.543,.615,.69]:
            if not front:
                q=lerp(zz,.521,{.365:.4,.452:.7,.51:.975}[k]) if k<.52 else k
            elif k<.52:
                q=lerp(zz,max(.52,lerp(zz,.755,.28)),{.365:.32,.452:.65,.51:.94}[k])
            else:q=lerp(max(.525,lerp(zz,.755,.32)),.755,(k-.525)/.23)
            row.append(side(s,yy,q))
        row+=[side(s,yy,k) for k in [.777,b-.014,b-.008,b]]
        if i==(0 if front else len(arc)-1):
            # The fascia and the wing share the same end loop.
            row=[side(s,y,z,-.022)]+[side(s,y,k) for k in end_profile(front,b)]
        rows.append(row)
    body.grid(rows,flip=s<0)
    # Inner wheel housing in satin anti-gravel coating. Relieved at tyre shoulders.
    lo,hi=(4,31) if front else (6,21)
    a=arc[lo:hi+1];inner=.427 if front else .484
    shell=[]
    for j,(y,z) in enumerate(a):
        u=j/(len(a)-1)
        if front: yy,zz=y,z+.014
        else: yy,zz=1.08-.368*cos(pi*u),.29+.372*sin(pi*u)
        if front:
            shell.append([side(s,y,z,-.022),side(s,y,z+.003,-.036),(s*.594,yy,zz),(s*inner,yy,zz)])
        else:
            shell.append([side(s,y,z,-.022), (s*.695,y,z+.006),(s*.689,yy,zz),(s*inner,yy,zz)])
    body.grid(shell,1,flip=s<0)
    return rows

def sill(s,y,z,d):
    b=waist(y)
    x=width(y)
    return [(s*(x+dx),y,lerp(b,z,t)) for dx,t in [(0,0),(-.001,.17),(-.009,.38),(-.021,.59),(-.036,.78),(-.059,.93),(d-x,1)]]

def doorSide(s,tag):
    name='Door_Front_'+tag
    d=Mesh(name,(s*.746,-.664,.81))
    ys=[-.655,-.651,-.637,-.612,-.584,-.498,-.384,-.25,-.1,.035,.16,.205,.24,.261,.271,.273]
    lower=[.39,.359,.335,.319,.313]+[.311]*6+[.314,.323,.34,.362,.39]
    def cut(y):return lerp(-.596,.232,(y+.655)/.928)
    skin=[];unders=[]
    for y,z0 in zip(ys,lower):
        b=waist(y)
        row=[]
        for z in [z0,lerp(z0,.511,.4),lerp(z0,.511,.75),.511,.525,.533,.543,.61,.69,.739,.778,b-.014,b-.008,b]:
            row.append(side(s,y,z))
        for x,t in [(-.001,.17),(-.009,.38),(-.021,.59),(-.036,.78),(-.059,.93),(-.068,1)]:
            row.append((s*(width(y)+x),lerp(y,cut(y),t),lerp(b,.919,t)))
        skin.append(row)
        unders.append([(s*.67,y,z0-.005),(s*.684,y,z0-.005),side(s,y,z0-.005),
                       side(s,y,.286),side(s,y,.256),(s*.655,y,.237),(s*.632,y,.237),(s*.632,y,.311),(s*.647,y,.311)])
    d.grid(skin,flip=s<0)
    body.grid(unders,flip=s>0)
    # Fold all returns into the recess under the outer skin.
    border=skin[0]+[r[-1] for r in skin[1:]]+skin[-1][-2::-1]+[r[0] for r in skin[-2:0:-1]]
    inner=[(s*.665,lerp(y,-.16,.077),lerp(z,.606,.066)) for x,y,z in border]
    d.grid([border,[shift(p,0,-s*.005) for p in border],inner],wrap=True)
    d.grid([inner,[(s*.657,y,z) for _,y,z in inner]],1,True)
    # Inner steel panel behind the trim card.
    d.grid([[(s*.657,y,z) for z in [.352,.482,.68,.886]] for y in [-.609,-.39,-.18,.014,.235]],flip=s>0)
    # Recessed weatherstrip and outer sill for the entire doorway.
    # Run the gasket around both pillars and over the roof rail,
    # leaving the opening clear to access the front seats.
    strip=skin[0][::-1]+[r[0] for r in skin[1:]]+skin[-1][1:]
    body.grid([[(s*.634,lerp(y,-.17,-.02),lerp(z,.608,-.03)) for x,y,z in strip],[(s*.641,y,z) for x,y,z in strip],
               [(s*.641,lerp(y,-.17,.085),lerp(z,.608,.09)) for x,y,z in strip]],1)
    for lower,upper,sign in [(-.609,-.285,-1),(.244,.237,1)]:
        rows=[]
        for t in (0,.067,.55,1):
            z=lerp(.884,1.346,t)
            pos=lerp(lower,upper,t)
            if sign<0:pos=lerp(lower,upper,max(0,(z-.919)/.424))
            x=topX(z)
            rows.append([(s*(x+dx),pos+dy*sign,z) for dx,dy in [(-.033,.013),(-.032,-.029),
                          (-.037,-.036),(-.044,-.029),(-.044,.009),(-.042,.022),(-.036,.022)]])
        body.grid(rows,1,True)
    # Concealed roof seal overlaps the door frame from the cabin side.
    body.grid([[(s*x,y,z) for x,z in [(.547,1.316),(.552,1.317),(.552,1.338),(.54,1.338),(.54,1.32)]]
               for y in [-.3,-.24,-.08,.06,.25]],1,True)
    for edge,direction in [(skin[0],-1),(skin[-1],1)]:
        edge=[p for j,p in enumerate(edge) if j not in {1,2,7,9,13,16,18}]
        lip=[shift(p,1,.005*direction) for p in edge]
        body.grid([[(s*.629,y+direction*t,z) for t in (-.054,.024)] for x,y,z in edge],1,flip=s*direction>0)

        uy=edge[0][1]
        body.grid([[(s*(width(uy)+offset(z,waist(uy))-.002),uy+direction*t,z) for t in (.001,.008)] for z in (.247,.286,.315,.382)],flip=s*direction>0)
        body.grid([[(s*.648,uy+t,z) for t in (-.02,.022)] for z in (.245,.315,.393)],0,flip=s>0)
        body.grid([[(x,y,z),(s*.638,y,z),(s*.638,y+.002*direction,z),(x-s*.003,y+.002*direction,z)]
                   for x,y,z in lip],0,True)
    return d

def lids(front):
    name='Hood' if front else 'Trunk'
    obj=Mesh(name)
    a,b,w=(-1.63,-.766,.56) if front else (1.215,1.92,.57)
    ys=[a,a+.009,a+.03,a+.062,a+.09,-1.435,-1.3,-1.205,-1.08,-.956,-.865,-.811,-.78,b] if front else [a,a+.012,1.285,1.402,1.54,1.61,1.689,1.78,1.813,1.84,1.868,1.89,1.908,b]
    xs=[0,.11,.203,.282,.312,.322,.333,.348,.384,.451,.505,w-.012,w]
    xs=[-x for x in xs[:0:-1]]+xs
    rows=[]
    for y in ys:
        row=[]
        for x in xs:
            t=1-(y-a)/(b-a) if front else (y-a)/(b-a)
            r=curve([(0,0),(.09,.002),(.44,.004),(.75,.008),(.89,.008),(.94,.004),(1,0)],t)
            bump=(r if front or y<1.675 else 0)*curve([(.282,0),(.312,.17),(.322,.82),(.333,1),(.348,.72),(.384,.32),(.451,.06),(.505,0)],abs(x))
            row.append((x,y,hoodZ(x,y)+bump))
        rows.append(row)
    obj.grid(rows,flip=True)
    border=rows[0]+[r[-1] for r in rows[1:]]+rows[-1][-2::-1]+[r[0] for r in rows[-2:0:-1]]
    def inside(p):
        x,y,z=p
        return (x*.989,lerp(y,(a+b)*.5,.016),hoodZ(x,y)-.011)
    obj.grid([border,[shift(p,2,-.007) for p in border],[inside(p) for p in border]],wrap=True)
    obj.grid([[inside(p) for p in row] for row in rows])
    obj.make()
    for s in [1,-1]:
        body.grid([sill(s,y,hoodZ(w,y),w+.004)+[(s*(w+.004),y,hoodZ(w,y)-.03),(s*(w-.016),y,hoodZ(w,y)-.03)] for y in ys],flip=s<0)
        body.grid([[(s*x,y,hoodZ(w,y)+z) for x,z in [(w-.017,-.029),(w-.015,-.019),(w-.01,-.017),(w-.006,-.025)]] for y in ys],1,flip=s<0)

def ends(front):
    y=-1.63 if front else 1.92
    b=waist(y)
    def end(x,z):
        recess=0 if front else .016*curve([(.274,1),(.282,.65),(.289,0)],abs(x))*curve([(.54,0),(.55,.9),(.556,1),(.786,1),(.797,.73),(.802,0)],z)
        return x,y-recess,z
    xs=[0,.126,.254,.372,.482,.562,.6,.634,.65] if front else [0,.16,.241,.274,.282,.289,.411,.52,.568,.613,.641,.66]
    xs=[-x for x in xs[:0:-1]]+xs
    zs=end_profile(front,b)
    rows=[]
    for x in xs:
        row=[]
        for z in zs:
            xx=x+offset(z,b)*curve([(.55,0),(xs[-1],1)],abs(x))
            row.append(end(xx,z))
        rows.append(row)
    body.grid(rows,flip=not front)
    zslope=-1 if front else 1
    body.grid([[(x,y,b),(x,y-.006*zslope,b+.006),(x,y-.017*zslope,b+.008),(x,y-.063*zslope,b+.006),(x,y-.065*zslope,b-.014)] for x in xs],flip=not front)
    body.grid([[row[0],(row[0][0],y-.07*zslope,zs[0]-.023),(row[0][0],y-.18*zslope,zs[0]-.042)] for row in rows],flip=front)

def topX(z): return .676-.1*(z-.919)/.424

def canopy(front):
    # A and C pillars wrap into the roof. Compound curvatures differ by end.
    q=-1 if front else 1
    def surf(u,t,depth=0):
        z=.919+.424*t
        y=(-.726+.331*t if front else 1.19-.275*t)
        x=u*topX(z)
        bow=.064*u*u
        if front:
            # Keep the swept area near cylindrical. The ends roll into
            # the pillars, and the rubber gasket returns into the header.
            bow=lerp(.0507*x*x+(.064-.0507*topX(z)**2)*abs(u)**18,bow,max(0,(t-.94)/.06))
        return x,y-q*bow+depth*q,z
    # Match the side aperture to the transition between fender and roof.
    for s in (-1,1):
        a,b=(-.661,-.601) if front else (.279,.237)
        yn=-.766 if front else 1.215
        end=surf(s,0)[1]
        rows=[]
        for i in range(7):
            t=i/6
            y=lerp(a,yn,t)
            row=sill(s,y,lerp(.919,hoodZ(.56,yn),t),lerp(.676,.565,t))
            row=[(x,yy+(1-t)*(b-a)*j/6,z) for j,(x,yy,z) in enumerate(row)]
            if not front:
                row[-1]=(s*.676,lerp(.237,1.126,t),.919)
                row[-2]=(s*.683,lerp(.244,1.207,t),.912)
            rows.append(row)
        body.grid(rows,flip=(s<0)==front)
        body.grid([[(s*lerp(.676,topX(1.343),t),lerp(e,f,t),.919+.424*t)
                    for e,f in [(end,surf(s,1)[1]),(b if front else 1.117,-.278 if front else .819)]] for t in (0,.18,.45,.69,1)],flip=s<0 if front else s>0)
        body.grid([[(s*(lerp(.676,topX(1.343),t)-.025),lerp(e,f,t),.918+.424*t)
                    for e,f in [(end,surf(s,1)[1]),(b if front else 1.118,-.271 if front else .817)]] for t in (0,.18,.45,.69,1)],flip=s>0 if front else s<0)
        body.grid([[(s*(lerp(.676,.576,t)+dx),lerp(e,f,t)+dy,.919+.424*t)
                    for e,f,dx,dy in [(end,surf(s,1)[1],-.05,-q*.011),(end,surf(s,1)[1],-.038,-q*.035),
                     (b if front else 1.117,-.278 if front else .819,-.036,q*.002),
                     (b if front else 1.117,-.278 if front else .819,-.009,q*.003),
                     (end,surf(s,1)[1],-.006,-q*.003),(end,surf(s,1)[1],-.043,-q*.006)]]
                    for t in (0,.3,.64,1)],0,True)
    # A shallow cowl and parcel shelf close the gap around the curved windscreen.
    us=[-1,-.93,-.83,-.69,-.55,-.4,-.23,0,.23,.4,.55,.69,.83,.93,1]
    row=[surf(u,0) for u in us]
    yn=-.761 if front else 1.211
    border=[(.56*u,yn,hoodZ(.56*u,yn)) for u in us]
    body.grid([row,border,[shift(p,2,-.032) for p in border]],flip=front)
    body.grid([[(x,y,z-.015) for x,y,z in row],[(x,y,z-.028) for x,y,z in border]],flip=not front)
    # Return at ends of side quadrants and filler above the quarter panel.
    for s in (-1,1):
        edge=[surf(s,0),(s*.56,yn,hoodZ(.56,yn)),(s*.676,-.601 if front else .237,.919)]
        if front:body.grid([edge[:2],[edge[-1]]*2],flip=s<0)
        else:
            body.grid([[(s*x,y,z) for x,y,z in [( .676,1.126,.919),(.683,1.207,.912),(.574,1.215,.917),(.56,yn,hoodZ(.56,yn))]],
                       [(s*lerp(.676,.56,t),lerp(1.126,yn,t),lerp(.919,hoodZ(.56,yn),t)) for t in [0,.38,.72,1]]],flip=s>0)
    pane=Mesh('Glass_Windshield' if front else 'Glass_Rear')
    rows=[];frame=[]
    for t in [0,.013,.046,.09,.16,.34,.5,.66,.84,.91,.954,.987,1]:
        a=curve([(0,.058),(.013,.029),(.046,.012),(.09,.003),(.16,0)],min(t,1-t))
        v=.068+t*.874
        w=.924-a
        rows.append([surf(u*w,v) for u in us[::2]])
        strip=[surf(u*w,v) for u in us[::2]]
        frame.append((strip,w,v,t))
    pane.grid(rows,3,flip=front)
    # Boundary described in windshield parameters for rounded gaskets.
    bounds=[(u*frame[0][1],frame[0][2],u,0) for u in us[::2]]
    bounds.extend((w,v,1,t) for strip,w,v,t in frame[1:])
    bounds.extend((u*frame[-1][1],frame[-1][2],u,1) for u in us[-3::-2])
    bounds.extend((-w,v,-1,t) for strip,w,v,t in frame[-2:0:-1])
    seal=[]
    for u,v,du,t in bounds:
        seal.append([surf(u,v,-.014),surf(u,v,.003),
            surf(lerp(u,du,.26),lerp(v,t,.26),.009),
            surf(lerp(u,du,.62),lerp(v,t,.62),.005),
            surf(lerp(u,du,.66),lerp(v,t,.66),0),
            surf(du,t,0),surf(du,t,-.03),
            surf(u,v,-.025),surf(u,v,-.014)])
    for i,mat in enumerate([1,1,1,1,0,0,0,1]): body.grid([[r[i],r[i+1]] for r in seal+[seal[0]]],mat,flip=front)
    pane.make()

def roof():
    rows=[]
    for v,z in [(0,1.343),(.019,1.358),(.055,1.374),(.123,1.388),(.232,1.395),(.39,1.399),(.5,1.4),(.665,1.397),(.82,1.389),(.91,1.38),(.96,1.366),(.983,1.355),(1,1.343)]:
        row=[]
        for u,w in [(0,0),(.21,.02),(.4,.06),(.58,.13),(.74,.204),(.83,.27),(.9,.35),(.95,.47),(.982,.63),(.994,.8),(1,1)]:
            x=.576*u
            row.append((x,lerp(-.395+.064*u*u,.915-.064*u*u,v),lerp(z,1.343,w)))
        row=[(-x,y,z) for x,y,z in row[:0:-1]]+row
        rows.append(row)
    body.grid(rows,flip=True)
    body.grid([[shift(p,2,-.01) for p in row[::4]] for row in rows[::3]])
    for s in (-1,1):
        body.grid([[(s*x,y,z) for x,z in [(.534,1.35),(.579,1.34),(.584,1.34),(.585,1.344),(.582,1.347),(.572,1.342)]] for y in [-.331,-.29,-.19,.21,.59,.79,.851]],flip=s<0)

def sideWindows(s,tag,door):
    def xy(y,z,d=0):return s*(topX(z)+d),y,z
    for front,target in [(True,door),(False,body)]:
        a,b,c,d=(-.596,.232,-.274,.224) if front else (.237,1.117,.229,.819)
        rows=[];bounds=[]
        zlo=.934 if front else .942
        zhi=1.301 if front else 1.3
        vline=-.198
        us=[0,.18,.36,.53,.7,.85,1]
        if front:
            vent=Mesh('Glass_Vent_'+tag,xy(-.312,1.092))
            doorpane=Mesh('Glass_Door_'+tag,xy(-.039,1.112))
        else:
            quarter=Mesh('Glass_Quarter_'+tag,xy(.571,1.112))
        vr=[];dr=[]
        for t in [0,.014,.047,.096,.157,.34,.55,.78,.86,.92,.968,.992,1]:
            z=lerp(zlo,zhi,t)
            v=(z-.919)/.424
            r=curve([(0,.053),(.012,.029),(.042,.013),(.09,.003),(.16,0)],min(t,1-t))
            wlo=lerp(a,c,v)+.034+r*(.9 if front and t>.5 else 1)
            whi=lerp(b,d,v)-.036-r
            if front:
                vr.append([xy(lerp(wlo,vline-.008,u),z,-.006) for u in [0,.5,1]])
                dr.append([xy(lerp(vline+.008,whi,u),z,-.006) for u in us])
            else:rows.append([xy(lerp(wlo,whi,u),z,-.006) for u in us])
            bounds.append((wlo,whi,z,t))
        if front:
            vent.grid(vr,3,flip=s>0);doorpane.grid(dr,3,flip=s>0)
            target.grid([[xy(vline+y,z,dp) for y,dp in [(-.01,-.015),(-.009,.003),(-.005,.006),(.005,.006),(.009,.003),(.01,-.015),(-.01,-.015)]] for z in [zlo-.004,1.115,zhi+.002]],2,flip=s>0)
        else:
            quarter.grid(rows,3,flip=s>0)
        border=[(lerp(bounds[0][0],bounds[0][1],u),zlo,u,0) for u in us]
        border += [(hi,z,1,t) for lo,hi,z,t in bounds[1:]]
        border += [(lerp(bounds[-1][0],bounds[-1][1],u),zhi,u,1) for u in us[-2::-1]]
        border += [(lo,z,0,t) for lo,hi,z,t in bounds[-2:0:-1]]
        seal=[]
        for y,z,u,t in border:
            outer=lerp(lerp(a,c,t),lerp(b,d,t),u)
            height=lerp(.919,1.328 if front else 1.343,t)
            def p(q,h):return xy(lerp(y,outer,q),lerp(z,height,q),h)
            seal.append([p(0,-.013),p(0,.001),p(.17,.005),p(.4,.004),p(.45,0),p(1,0),p(1,-.026),p(.35,-.026),p(0,-.013)])
        # Each column runs from the inner flange to the painted surround and back.
        for i,mat in enumerate([1,1,2 if front else 1,1,0,0,0,1]):
            target.grid([[r[i],r[i+1]] for r in seal+[seal[0]]],mat,flip=s<0)
        if front:
            parent=door.make()
            vent.make(parent);doorpane.make(parent)
        else:quarter.make()

def wipers():
    n=Vector((0,-1,.78)).normalized()
    xaxis=Vector((1,0,0))
    up=n.cross(xaxis)
    for tag,x in [('L',.081),('R',-.423)]:
        yy=-.721+.0507*x*x
        origin=Vector((x,yy,.933))
        w=Mesh('Wiper_'+tag,origin)
        def p(x,y,z):
            return tuple(origin+x*xaxis+y*up+z*n)
        def beam(a,b,r,h,mat):
            a=Vector(a);b=Vector(b)
            dx=(b-a).normalized()
            dy=Vector((0,0,1)).cross(dx).normalized()*r
            dz=dx.cross(dy).normalized()*h
            w.grid([[p(*(v+dy*i+dz*j)) for i,j in [(-1,-1),(-1,1),(1,1),(1,-1)]] for v in [a,b]],mat,True)
        w.grid([[p(r*cos(t*pi/6),r*sin(t*pi/6),z) for t in range(12)] for z,r in [(-.022,.021),(.006,.021),(.016,.017),(.016,.009),(.022,.009),(.022,0)]],[1,1,1,2,2],True)
        beam((0,0,.017),(.095,.038,.019),.009,.006,2)
        beam((.09,.038,.019),(.273,.072,.012-.04*((x+.273)**2-x*x)),.005,.004,2)
        # Segmented steel blade and rubber edge follow the parking curvature.
        def height(t):return (.004 if x>0 else -.004)-.04*((x+t)**2-x**2)
        for t,u in [(.095,.184),(.184,.273),(.273,.362),(.362,.451)]:
            beam((t,.071,height(t)),(u,.071,height(u)),.004,.005,1)
            beam((t,.071,height(t)+.008),(u,.071,height(u)+.008),.006,.003,2)
        w.make()

def build():
    global mats,body
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats=[]
    for name,color,metallic,rough in [('Paint',(.68,.32,.052,1),.1,.27),('Window rubber',(.011,.013,.017,1),.03,.5),('Window surround',(.48,.49,.5,1),.82,.21),('Glass',(.14,.211,.253,.34),.2,.22)]:
        m=bpy.data.materials.new(name)
        m.diffuse_color=color;m.metallic=metallic;m.roughness=rough
        mats.append(m)
    body=Mesh('Body')
    for s,tag in [(1,'L'),(-1,'R')]:
        arch(s,True);arch(s,False)
        sideWindows(s,tag,doorSide(s,tag))
    for front in (True,False):
        lids(front);ends(front);canopy(front)
    roof()
    # Wrapped fascia and roof corners. Use one map for adjoining panels.
    def wrap(p):
        x,y,z=p
        if z>1.297:
            side=curve([(.515,0),(.547,.08),(.57,.4),(.59,1)],abs(x))
            corner=curve([(-.33,1),(-.29,.35),(-.25,0),(.768,0),(.812,.35),(.854,1)],y)
            x*=1-.017*side*corner*curve([(1.297,0),(1.32,.19),(1.34,.83),(1.355,1)],z)
            z-=.005*side*corner
        if y>1.877 and z>.8:
            z-=.017*curve([(1.877,0),(1.90,.3),(1.92,1)],y)*curve([(.8,0),(.813,.85),(.818,1)],z)*curve([(.3,0),(.5,.8),(.55,1),(.575,1),(.616,0)],abs(x))
        if y< -1.5 or y>1.82:
            front=y<0
            d=y+1.63 if front else 1.92-y
            ex=max(0,abs(x)-offset(min(z,waist(y)),waist(y))-(.604 if front else .618))
            f=curve([(0,0),(.021,.075),(.035,.39),(.046,1),(.06,1)],ex)*curve([(0,1),(.016,.48),(.037,.15),(.073,0)],d)
            y+=(1 if front else -1)*.014*f
            x*=1-.006*f
            low=curve([(.353,1),(.392,.48),(.45,.1),(.47,0)],z-(0 if front else .044))
            y+=(1 if front else -1)*low*.036*curve([(0,1),(.08,.3),(.124,0)],d)
        return x,y,z
    body.v=list(map(wrap,body.v))
    body.make()
    wipers()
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
if __name__=='__main__':
    build()
    if '--preview-body' in sys.argv:
        exec((Path(__file__).parent/'body_review.py').read_text())
