"""1996 HDJ80 VX. Metric profiles (mm). Mesh utilities derived from ZAZ968M/optics.py."""
import sys, json
from pathlib import Path
from math import sin, cos, tau, radians
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).resolve().parent))
from layout import out,hubs

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.context.preferences.filepaths.save_version = 0

def material(name,color,rough=.3,metal=0,alpha=1):
    m = bpy.data.materials.new(name)
    m.diffuse_color=(*color,alpha)
    m.metallic=metal
    m.roughness=rough
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Metallic'].default_value=metal
    p.inputs['Roughness'].default_value=rough
    p.inputs['Alpha'].default_value=alpha
    if alpha<1:
        m.surface_render_method='BLENDED'
        m.use_transparency_overlap=False
    return m

rubber=material("TireRubber",(.019,.021,.025),.72)
steel=material("LC alloy",(.49,.52,.56),.31,.53)
dark=material("IronDrum",(.062,.065,.067),.52,.5)
chrome=material("NickelCap",(.62,.67,.72),.2,.73)
bezel=material("LampGasket",(.012,.014,.017),.5)
alloy=material("BrightTrim",(.55,.57,.6),.24,.51)
bowl=material("Parabolic",(.71,.74,.77),.19,.67)
bulb=material("LampPearl",(.81,.8,.69),.23,.2)
glass=material("FlutedGlass",(.52,.62,.7),.12,.07,.37)
amber=material("AmberLens",(.85,.143,.0035),.19,.09,.86)
red=material("RedLens",(.53,.002,.007),.19,.09,.89)
white=material("ClearLens",(.63,.68,.69),.23,.14,.72)
reflector=material("RubyReflector",(.44,.001,.005),.28,.2)

def relief(m):
    """Local-space preview of the ribs. Driving shaders provide the in-game relief."""
    nodes=m.node_tree.nodes
    links=m.node_tree.links
    shader=nodes.get('Principled BSDF')
    coords=nodes.new("ShaderNodeTexCoord")
    coords.location=(-1680,0)
    split=nodes.new("ShaderNodeSeparateXYZ")
    split.location=(-1480,0)
    links.new(coords.outputs['Object'],split.inputs[0])
    x,y,z=split.outputs
    def op(kind,a,b=0):
        n=nodes.new("ShaderNodeMath")
        n.operation=kind
        n.hide=True
        n.location=(-1270+(len(nodes)//6)*120,-(len(nodes)%6)*95)
        for i,k in enumerate([a,b]):
            if isinstance(k,(int,float)):n.inputs[i].default_value=k
            else:links.new(k,n.inputs[i])
        return n.outputs[0]
    def ridge(coord,pitch):
        return op('COSINE',op('MULTIPLY',coord,tau/pitch))
    if m==rubber:
        # Circumferential grooves with diagonal cuts across the shoulders.
        axial=op('ABSOLUTE',x)
        phase=op("MULTIPLY",op("ARCTAN2",y,z),68)
        lobes=op("COSINE",op("ADD",phase,op("MULTIPLY",axial,153)))
        cuts=op("POWER",op("MAXIMUM",lobes,0),3)
        groove=op("POWER",op("MAXIMUM",ridge(x,.046),0),6)
        crown=op("LESS_THAN",axial,.112)
        height=op("MULTIPLY",crown,op("MAXIMUM",cuts,groove))
        distance=.005
    elif m==glass:
        height=op('ADD',ridge(x,.0055),op("MULTIPLY",ridge(z,.014),.25))
        distance=.00035
    else:
        height=op("ADD",ridge(x,.006),ridge(z,.005))
        distance=.0004
    bump=nodes.new("ShaderNodeBump")
    bump.location=(-330,-50)
    bump.inputs['Strength'].default_value=.65
    bump.inputs['Distance'].default_value=distance
    bump.invert=m==rubber
    links.new(height,bump.inputs['Height'])
    links.new(bump.outputs['Normal'],shader.inputs['Normal'])

for m in (rubber,glass,red,amber,white,reflector):
    relief(m)
report={}
class Part:
    def __init__(self,name,center,axis='front'):
        self.name=name
        self.center=center
        self.axis=axis
        self.v=[]; self.f=[]; self.ms=[]
    def xyz(self,u,h,d):
        # u, h in plane. d points out of car.
        if self.axis=='front':return u,-d,h
        if self.axis=='rear':return u,d,h
        return d*self.axis,u,h
    def loft(self,sections,mat,close=False):
        loops=[]
        for row in sections:
            loops.append(list(range(len(self.v),len(self.v)+len(row))))
            self.v.extend(row)
        if close:loops.append(loops[0])
        else:
            self.f.extend((loops[0],loops[-1]))
            self.ms.extend([mat,mat])
        for a,b in zip(loops,loops[1:]):
            for i in range(len(a)):
                self.f.append((a[i-1],a[i],b[i],b[i-1]))
                self.ms.append(mat)
    def spin(self,profile,n,mat,close=False,u=0,h=0):
        self.loft([[self.xyz(u+r*cos(tau*i/n),h+r*sin(tau*i/n),d) for i in range(n)]
                   for d,r in profile],mat,close)
    def block(self,u,h,w,a,levels,mat,rad=1):
        # d, inset
        def row(d,i):
            x=w*.5-i;y=a*.5-i
            c=min(rad,x*.9,y*.9)
            if rad==0:return [self.xyz(u+X,h+Y,d) for X,Y in [(-x,-y),(x,-y),(x,y),(-x,y)]]
            return [self.xyz(u+X,h+Y,d) for X,Y in [
                (-x+c,-y),(x-c,-y),(x,-y+c),(x,y-c),(x-c,y),(-x+c,y),(-x,y-c),(-x,-y+c)]]
        self.loft([row(*level) for level in levels],mat)
    def emit(self,smooth=38):
        name=self.name
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata([Vector(p)*.001 for p in self.v],[],self.f)
        mesh.update()
        for mat in dict.fromkeys(self.ms):mesh.materials.append(mat)
        for f,m in zip(mesh.polygons,self.ms):f.material_index=mesh.materials.find(m.name)
        assert not mesh.validate(), name
        bm=bmesh.new()
        bm.from_mesh(mesh)
        bm.normal_update()
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.normal_update()
        assert all(e.is_contiguous or e.is_boundary for e in bm.edges),name
        assert min(f.calc_area() for f in bm.faces)>1e-10,name
        for f in bm.faces:f.smooth=True
        for e in bm.edges:e.smooth=e.is_manifold and e.calc_face_angle()<radians(smooth) and len({f.material_index for f in e.link_faces})==1
        # Detect crossings *within* each continuous shell; fitted items like
        # the rubber flap brackets penetrate the trim intentionally.
        bm.faces.ensure_lookup_table()
        todo=set(bm.faces)
        islands={}
        n=0
        while todo:
            stack=[todo.pop()]; n+=1
            while stack:
                f=stack.pop();islands[f.index]=n
                for e in f.edges:
                    for p in e.link_faces:
                        if p in todo: todo.remove(p);stack.append(p)
        tree=BVHTree.FromBMesh(bm)
        crossing=[(i,j) for i,j in tree.overlap(tree) if i<j and islands[i]==islands[j] and not set(bm.faces[i].verts).intersection(bm.faces[j].verts)]
        assert not crossing,(name,crossing[:8])
        bm.to_mesh(mesh)
        bm.free()
        obj=bpy.data.objects.new(name,mesh)
        sc.collection.objects.link(obj)
        obj.location=self.center
        uv=mesh.uv_layers.new(name='Surface')
        w,h=(obj.dimensions.y if type(self.axis)==int else obj.dimensions.x),obj.dimensions.z
        for loop in mesh.loops:
            v=mesh.vertices[loop.vertex_index].co
            uv.data[loop.index].uv=((v.y if type(self.axis)==int else v.x)/w+.5,v.z/h+.5)
        report[name]=sum(len(p.vertices)-2 for p in mesh.polygons)
        print(name,report[name])
        return obj
    def add(self,pt):
        self.v.append(pt);return len(self.v)-1
    def face(self,ids,m):
        self.f.append(ids);self.ms.append(m)
    def join(self,a,b,m):
        for i in range(len(a)):
            self.face([a[i-1],a[i],b[i],b[i-1]],m)
    def box(self,m,c,dim):
        x,y,z=c;w,l,h=[v/2 for v in dim]
        self.loft([[(x+i*w,y+j*l,z+k*h) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]] for k in (-1,1)],m)
    def tube(self,m,p,q,r,n=8):
        v=Vector(q)-Vector(p); a=v.orthogonal().normalized()*r;b=a.cross(v.normalized())
        self.loft([[Vector(t)+a*cos(tau*i/n)+b*sin(tau*i/n) for i in range(n)] for t in (p,q)],m)
    def pivot(self,p):
        d=(Vector(p)-Vector(self.center))*1000
        self.v=[Vector(v)-d for v in self.v];self.center=p

paint=material('Paint',(.023,.112,.115),.24,.2)
black=material('LC deep shadow',(.004,.006,.008),.55)
silver=material('LC gray metallic',(.262,.288,.313),.31,.45)
mirror=material('LC mirror',(.36,.44,.53),.09,.86)

def wheel(name,p):
    s=1 if p[0]>0 else -1
    t=Part("Tire_"+name[5]+name[-1],p,s)
    # 275/70 R16 cross-section, shoulder, bead, raised sidewall rings.
    half=[(97,203),(110,221),(133,272),(137.5,309),(136,337),(128,364),(115,383),(96,393),(65,395.7)]
    t.spin([(-x,r) for x,r in half]+half[::-1],36,rubber,True)
    t.emit(51)
    w=Part(name,p,s)
    def ring(d,r,n=30):
        return [w.add(w.xyz(r*cos(i*tau/n),r*sin(i*tau/n),d)) for i in range(n)]
    # One continuous cast shell. Angular subdivisions line up exactly around
    # the rim, perforated web and hub. Ten vertices around each vent.
    profile=[(52,190),(93,195),(107,203),(108,217),(101,217),(94,202),(-96,202),(-104,216),(-110,213),(-107,194),(19,189)]
    rim=[ring(x,r) for x,r in profile]
    for i,(a,b) in enumerate(zip(rim,rim[1:])):w.join(a,b,steel if i<8 else dark)
    hf=ring(87,96);hb=ring(14,96)
    for k in range(5):
        a=k*6
        def piece(r):return [r[i%30] for i in range(a-3,a+4)]
        f=piece(rim[0])+piece(hf)[::-1];b=piece(rim[-1])+piece(hb)[::-1]
        def vent(depth,scale):
            profile=[(-52,158),(-47,169),(-31,174),(0,177),(31,174),(47,169),(52,158),(46,136),(32,120),(16,114),(0,113),(-16,114),(-32,120),(-46,136)]
            result=[]
            for x,z in profile:
                x=x*scale; z=143+(z-143)*scale
                ang=k*tau/5
                d=depth+(180-z)*.37
                result.append(w.add(w.xyz(z*cos(ang)-x*sin(ang),z*sin(ang)+x*cos(ang),d)))
            return result
        r1=vent(58,1.08);r2=vent(43,.90);r3=vent(16,.88)
        w.join(f,r1,steel);w.join(r1,r2,steel);w.join(r2,r3,silver);w.join(r3,b,dark)
    w.face(hb,dark)
    for x,r in [(93,69),(94,50),(101,46)]:
        row=ring(x,r)
        w.join(hf,row,silver if r==69 else steel);hf=row
    w.face(hf,steel)
    for i in range(6):
        a=tau*(i+.22)/6
        y,z=70*cos(a),70*sin(a)
        w.spin([(87,17),(95,17)],8,bezel,False,y,z)
        w.spin([(95.2,10),(101,8)],6,dark,False,y,z)
    w.emit(52)
for name,p in hubs.items():wheel(name,p)

def front_light(s,side):
    p=(s*.590,-2.150,1.020)
    g=Part('HeadlightShell_'+side,p)
    # Backplate and satin bezel follow the shallow sweep of the front face.
    g.block(0,0,380,190,[(-103,4),(-43,0),(-40,3)],bezel,10)
    g.block(0,0,378,185,[(-39,0),(-34,1)],chrome,9)
    for u in (-84,84):
        w=168 if u*s<0 else 189
        g.block(u,0,w,168,[(-33,0),(-29,2)],silver,8)
        # Compound reflector parabolas and their H4 bulb assemblies.
        g.spin([(-28,12),(-28,39),(-17,68),(-7,79),(-3,78),(-5,72),(-15,59),(-23,32),(-23,12)],20,bowl,True,u)
        g.spin([(-27,11),(-11,11)],10,dark,False,u)
        g.spin([(-10.9,10),(0,14),(7,10),(9,5)],10,bulb,False,u)
        g.spin([(-18,77),(-10,80),(-8,79),(-13,76)],20,chrome,True,u)
    def warp(part):
        part.v=[(x,y+.126*s*x,z) for x,y,z in part.v]
    warp(g)
    # Bonnet lip overhangs the inboard edge of the headlamp: relieve
    # only the hidden rear portion of the rubber frame.
    g.v=[(x,y,min(z,94) if y>5 else z) for x,y,z in g.v]
    g.loft([[(s*(x-590),y+2150,h-1020) for x,y in [(752,-2120),(805,-2108),(858,-2073),(879,-2037),(892,-1973),(844,-1973),(734,-2044)]] for h in (777,927)],paint)
    # Wrapped parking light, folded black rubber and silvered backing.
    path=[(775,-2129,0,-1),(799,-2125,.2,-.98),(832,-2113,.4,-.92),(852,-2094,.8,-.6),(868,-2058,.97,-.24),(871,-2014,1,0)]
    def corner(part,pr,m):
        part.loft([[(s*(x+dx*d-590),y+dy*d+2150,z) for d,z in pr] for x,y,dx,dy in path],m)
    corner(g,[(-38,-94),(10,-94),(12,-90),(12,90),(4,95),(-38,95)],bezel)
    corner(g,[(12.6,-85),(15,-85),(15,85),(12.6,85)],bowl)
    g.emit(44)
    lens=Part('Headlight_'+side,p)
    # The front of the lens is stepped with a polished chamfer.
    lens.block(0,0,359,166,[(11,0),(16,0),(21,5),(23,29)],glass,6)
    warp(lens)
    corner(lens,[(15.7,-85),(20,-84),(24,-76),(24,75),(20,84),(15.7,85)],glass)
    lens.emit(44)
    pos=(s*.619,-2.122,.853)
    g=Part('FrontIndicatorShell_'+side,pos)
    g.block(0,0,340,86,[(-70,0),(12,0),(18,3)],bezel,8)
    g.block(0,0,312,65,[(18.2,0),(21,0)],bowl,5)
    g.spin([(21.1,10),(31,12),(37,5)],8,bulb)
    warp(g);g.emit()
    q=Part('PositionLamp_'+side,pos)
    q.block(0,0,315,66,[(38,0),(45,2),(47,5)],amber,6)
    warp(q);q.emit()
    rep=(s*.894,-.847,1.041)
    g=Part('RepeaterShell_'+side,rep,s)
    g.block(0,0,76,45,[(-7,0),(5,0)],bezel,4)
    g.block(0,0,71,41,[(5.1,0),(7,1)],chrome,3)
    g.spin([(7.2,6),(11,5)],6,bulb)
    g.emit()
    q=Part('SideMarker_'+side,rep,s)
    q.block(0,0,68,39,[(11.3,0),(15,2),(16,5)],amber,3)
    q.emit()
def rear_light(s,side):
    # The reverse light sits *outside* the tailgate on European 24V cars.
    line=[(746,2449,0,1),(785,2448,.05,1),(844,2442,.3,.95),(865,2429,.8,.6),(873,2406,.99,.1),(873,2353,1,0)]
    def bend(part,levels,m):
        part.loft([[(s*(x+dx*d)-1000*part.center[0],y+dy*d-1000*part.center[1],z-1000*part.center[2])
                    for d,z in levels] for x,y,dx,dy in line],m)
    shell=Part('TailLight_'+side,(s*.818,2.447,.921),'rear')
    bend(shell,[(-23,735),(4,735),(7,741),(7,1100),(4,1106),(-23,1106)],bezel)
    for key,a,b,mat in [('Running',742,805,red),('Tail light',809,937,red),('Reverse light',941,1007,white),('RearIndicator',1011,1099,amber)]:
        h=(a+b)*.5
        bend(shell,[(7.3,a+1),(10,a+1),(10,b-1),(7.3,b-1)],bowl)
        shell.spin([(12,9),(20,11),(24,4)],6,bulb,False,0,h-921)
        q=Part(key+'_'+side,(s*.818,2.447,h*.001),'rear')
        bend(q,[(10.3,a),(27,a),(32,a+4),(32,b-4),(27,b),(10.3,b),(10.3,b-3),(25.2,b-3),(25.2,a+3),(10.3,a+3)],mat)
        q.emit(42)
    shell.emit(40)
for s,side in [(1,'L'),(-1,'R')]:
    front_light(s,side)
    rear_light(s,side)


def badge(g,x,y,z,width,s=1):
    # Three ovals, the horizontal pair inset into the sloped frame.
    for i,(rx,rz,t,off,n) in enumerate(((.5,.336,.045,0,20),(.335,.142,.043,.143,14),(.115,.305,.044,-.018,14))):
        def loop(r,v):
            return [(x+width*(rx-r)*cos(tau*j/n),y+s*(i*.7+v),z+width*(off+(rz-r)*sin(tau*j/n))) for j in range(n)]
        g.loft([loop(0,0),loop(t*.5,sqrt(width)*.18),loop(t,0)],alloy,True)
from math import sqrt
def grille():
    g=Part('Grille',(0,0,0))
    def row(d,i):
        return [(x,-d,z) for x,z in [(-361+i,806+i),(361-i,806+i),(387-i,817+i),(410-i,912),(381-i,1087-i),(356-i,1117-i),(-356+i,1117-i),(-381+i,1087-i),(-410+i,912),(-387+i,817+i)]]
    g.loft([row(2097,0),row(2124,0)],black)
    g.loft([row(2125,0),row(2173,0),row(2180,6),row(2177,21),row(2125,24)],chrome,True)
    for x in range(-260,261,130):
        g.box(dark,(x,-2134,958),(9,18,259))
    for z in range(848,1099,34):
        w=375-abs(910-z)*.157
        g.loft([[(x,y,z+h) for y,h in [(-2142,-3),(-2164,-6),(-2169,1),(-2164,6),(-2142,6)]]
                for x in [-w,-w*.5,w*.5,w]],dark)
    g.loft([[(68*cos(tau*i/18),y,957+46*sin(tau*i/18)) for i in range(18)] for y in (-2169.5,-2175)],black)
    badge(g,0,-2175.5,957,138,-1)
    for s in (-1,1):
        g.loft([[(s*x,y+v,z) for v,z in [(0,911),(-4,915),(-4,920),(6,920),(6,911)]]
                for x,y in [(400,-2178),(741,-2137),(793,-2130),(861,-2094)]],chrome)
    # Rubber lip in front of the radiator, under the bonnet edge.
    g.loft([[(x,y+50*(x/715)**2,z-3*(x/715)**2) for y,z in
             [(-2127,1092),(-2127,1120),(-2108,1120),(-2108,1092)]]
            for x in range(-720,721,144)],black)
    g.pivot((0,-2.14,.957));g.emit(42)
grille()

def bumper(d,n):
    g=Part('Bumper_'+n,(0,0,0))
    front=d<0
    z,h,y=(490,295,2238) if front else (440,265,2575)
    profile=[(88,0),(21,17),(8,37),(3,63),(0,121),(0,h-61),(4,h-32),(15,h-12),(32,h-3),(68,h),(136,h),(155,h-29),(155,17),(142,3)]
    def face(x):
        return [(x,d*(y-v-34*(x/800)**2),z+a) for v,a in profile]
    xmax=765 if front else 432
    g.loft([face(xmax*i/7) for i in range(-7,8)],silver)
    for s in (-1,1):
        # End return narrows towards the body. The endcaps are separate from
        # the middle stamping so the vertical break line is retained.
        path=[(xmax+2,y-34*(xmax/800)**2,0,1.0,1.0,0)]
        if not front:
            path.extend([(x,y-34*(x/800)**2,0,1,1,max(0,(x-470)*.105)) for x in (523,680,755)])
        path.extend([(800,y-34,.10,.9,1,27),(852,y-46,.33,.74,1,40),(891,y-65,.66,.55,1,52),(922,y-101,1.11,.48,1,56),(936,y-156,tau/4,.53,1,57)])
        end=1934 if front else 2013
        path.extend([(939,y-184,tau/4,.55,1,57),(942,(end+y-184)/2,tau/4,.55,1,56),(941,end,tau/4,.5,1,52)])
        rows=[]
        for x,t,a,shrink,k,small in path:
            small=small if not front else 0
            rows.append([(s*(x-v*shrink*sin(a)-sin(a)*20*(1-f/h)**2),d*(t-v*shrink*cos(a)-(76*(f/h)-27 if front and t==end else 0)),z+f+(small if not front else 0)-small*f/h) for v,f in profile])
        g.loft(rows,silver)
        g.loft([face(s*(xmax-2)),face(s*(xmax+5))],dark)
        # Beaded edge along top of bumper, spacer and inboard bracket.
        g.box(dark,(s*420,d*(y-135),z+h*.56),(72,192,87))
        for i in range(6):
            a,b=tau*i/12,tau*(i+1)/12
            g.tube(dark,(s*(513+34*cos(a)),d*(y-91),z-47*sin(a)),(s*(513+34*cos(b)),d*(y-91),z-47*sin(b)),8,5)
    if front:
        for s in [-1,1]:
            # Black intake, three recessed louvers.
            def vent(i,d):
                return [(s*x,-(y-34*(x/800)**2+d),k) for x,k in [(248+i,619+i),(489-i,619+i),(510-i,631+i),(510-i,691-i),(499-i,701-i),(248+i,701-i)]]
            g.loft([vent(0,1.2),vent(0,3),vent(5,5),vent(9,4),vent(9,1.2)],dark,True)
            g.loft([vent(10,-1),vent(10,1.5)],black)
            for x in [325,398,472]:
                g.box(dark,(x*s,-(y-34*(x/800)**2+2.7),660),(7,2,63))
    else:
        g.box(bezel,(0,2503,703),(813,120,7))
        for x in (-350,350):
            g.box(dark,(x,2572,568),(18,10,170))
    g.pivot((0,d*(y-75)*.001,(z+h*.5)*.001))
    g.emit(44)
for d,n,p in [(-1,'Front',(0,-2.235,.639)),(1,'Rear',(0,2.475,.890))]:
    bumper(d,n)
    g=Part('Plate_Frame_'+n,p)
    g.block(0,0,539,130,[(-16,4),(-12,0),(9,0),(10,2)],bezel,6)
    if d>0:g.v=[(x,-y,z) for x,y,z in g.v]
    g.emit(32)

# Thin, single-sided lettering. Local strokes are small enough to stay on
# the contour; no transparent decals, fonts or extra texture dependencies.
glyph={
    'A':'003960 1454','C':'69090060','D':'00094967624000','E':'69090060 0454','F':'690900 0454',
    'H':'0009 0464 6069','I':'0959 2920 0050','L':'090060','N':'00096069','O':'0009696000','R':'0009696404 2460',
    'S':'690905656000','T':'0969 3930','U':'09006069','V':'093069','W':'0900366069','X':'0960 0069','Y':'093569 3530','4':'490464 4940',
    't':'191060 0666','u':'06006066','r':'000656','b':'0900606606','o':'0600606606'
}

def letters(g,word,p,w,h,s=0,mat=bulb):
    x,y,z=p
    u0=(len(word)*9-3)/2
    for i,c in enumerate(word):
        for run in glyph.get(c,'').split():
            pts=[Vector(((9*i+int(a)-u0)*w/(u0*2),(int(b)/9-.5)*h)) for a,b in zip(run[::2],run[1::2])]
            for j,(a,b) in enumerate(zip(pts,pts[1:])):
                if a==b:continue
                v=(b-a).normalized()*min(h*.091,w/(2*u0)*.88)
                t=Vector((-v.y,v.x))
                a,b=a-v*.79,b+v*.79
                def project(u,v):
                    if s:return (x+s*(j*.025+v*(.079 if z<900 else -.025)),y+s*u,z+v)
                    return (x-u,y+j*.025,z+v)
                g.face([g.add(project(*q)) for q in (a-t,b-t,b+t,a+t)],mat)

def strips(g,s,y0,y1,sl=0,sr=0):
    # Horizontal black rubber moulding and the four grey raised fins.
    for z,b,t,m in [(597,787,12,bezel),(798,873,17,bezel),(615,640,16,silver),(649,683,16,silver),(692,730,16,silver),(740,781,16,silver),(813,862,21,alloy)]:
        def edge(h,y):
            f=(h-597)/276
            dx=y0+f*sl if y<0 else y1+f*sr
            w=861+.079*(h-560)-max(0,(dx-2233)*.10)
            return s*w,dx,h
        lower,upper=(0,t) if m==bezel else (t-4,t)
        g.loft([[(x+s*k,y,h) for k,(x,y,h) in [(lower,edge(z,i)),(upper,edge(z,i)),(upper,edge(b,i)),(lower,edge(b,i))]] for i in (-1,1)],m)
fixed=Part('Trim_Fixed',(0,0,0))
for s,side in [(1,'L'),(-1,'R')]:
    for row,y in [('F',155),('R',1067)]:
        g=Part('Handle_'+row+side,(s*.891,y*.001,1.091),s)
        g.block(0,0,174,74,[(-1,0),(7,0),(10,4)],silver,9)
        g.block(0,0,162,63,[(10.2,0),(12,2)],black,7)
        g.block(0,8,145,30,[(12.3,1),(24,1),(27,5)],bezel,6)
        g.emit(40)
        g=Part('Trim_'+row+side,(0,0,0))
        if row=='F':strips(g,s,-682,315,2,0)
        else:strips(g,s,328,840,0,95)
        if row=='F':letters(g,'FOUR WHEEL DRIVE',(s*906,-410,838),470,25,s,dark)
        g.pivot((s*.886,.001*(y-330),.744))
        g.emit()
    letters(fixed,'turbo',(s*897,2128,1101),248,48,s)
    strips(fixed,s,-832,-700,-104,0)
    # Back rub strip starts behind the arch.
    for z,b,t,m in [(729,870,13,bezel),(739,783,17,silver),(811,858,18,alloy)]:
        def ends(h,dy):
            y=(2015-(h-729)*.59 if dy<0 else 2338)
            x=861+.079*(h-560)-max(0,(y-2233)*.1)
            return s*x,y,h
        k0=0 if m==bezel else 13
        fixed.loft([[(x+s*k,y,h) for k,(x,y,h) in [(k0,ends(z,i)),(t,ends(z,i)),(t,ends(b,i)),(k0,ends(b,i))]] for i in (-1,1)],m)
    # Black boots, mirror painted body and silvered glass.
    g=Part('Mirror_'+side,(0,0,0))
    g.loft([[(s*x,y,z) for y,z in [(-601,1207),(-614,1257),(-483,1368),(-438,1266),(-483,1207)]]
        for x in (814,872)],bezel)
    g.tube(bezel,(s*851,-508,1245),(s*957,-483,1293),33)
    def rim(y,i):
        return [(s*(970+(x*(1-i/99))),-485+y+.178*x,1326+(z*(1-i/83)))
            for x,z in [(-99,-63),(-87,-83),(72,-83),(96,-68),(99,-45),(99,53),(79,80),(-46,83),(-76,70),(-99,12)]]
    g.loft([rim(-65,38),rim(-51,14),rim(-21,2),rim(17,0),rim(19,5)],paint)
    g.loft([rim(20,3),rim(26,3),rim(27,8)],bezel)
    g.loft([rim(27.5,12),rim(29,13)],mirror)
    g.pivot((s*.932,-.5,1.292))
    g.emit(47)
    # Brushed aluminium side step and black rubber floor.
    fixed.box(steel,(s*859,0,410),(186,1680,47))
    fixed.box(bezel,(s*877,0,439),(144,1610,11))
    for x in (820,848,876,904,932):
        fixed.box(silver,(s*x,0,446),(8,1608,4))
    for y in (-817,817):
        fixed.box(bezel,(s*865,y,417),(186,60,63))
    for y in [-909,1949]:
        fixed.loft([[(s*x,y+v,z) for x,v in [(666,f-10),(950,f-10),(950,f+10),(666,f+10)]] for z,f in [(257,34),(441,0),(506,0)]],bezel)
    if s==1:
        fixed.box(bezel,(895,1878,1051),(5,186,149))
        fixed.box(paint,(898,1878,1051),(3,175,139))
# Muffler, turned-down right outlet and spare beneath cargo floor.
fixed.tube(dark,(-539,1850,394),(-550,2291,392),63,10)
fixed.tube(silver,(-550,2291,392),(-550,2546,381),34,12)
fixed.tube(black,(-550,2546.3,381),(-550,2546.9,381),29,12)
fixed.loft([[(r*cos(tau*i/20),2030+r*sin(tau*i/20),z) for i in range(20)] for z,r in [(238,201),(238,327),(264,382),(440,382),(452,361),(449,201)]],bezel,True)
fixed.tube(dark,(0,2030,268),(0,2030,452),201,12)
fixed.emit()
g=Part('Trunk_Fittings',(0,0,0))
g.box(bezel,(0,2463,1063),(753,34,61))
g.box(silver,(0,2480,1089),(749,4,5))
badge(g,551,2453,1077,92)
letters(g,'TOYOTA',(238,2484,1059),152,19)
letters(g,'LAND CRUISER',(-86,2484,1060),447,32)
g.tube(bezel,(0,2403,1210),(0,2444,1210),22)
g.tube(bezel,(0,2444,1210),(-178,2407,1322),11,6)
g.tube(bezel,(32,2388,1321),(-487,2376,1321),9,5)
g.tube(bezel,(32,2383,1316),(-487,2371,1316),6,4)
g.pivot((0,2.447,1.147));g.emit()
g=Part('Tailgate_Fittings',(0,0,0))
for s in (-1,1):
    g.box(dark,(s*555,2452,879),(205,13,79))
    g.box(reflector,(s*555,2463,879),(185,8,61))
letters(g,'4WD',(555,2459,965),158,31)
letters(g,'VX',(-555,2459,965),121,32)
g.pivot((0,2.455,.89));g.emit()
print('Total',sum(report.values()))
(out/'exterior.json').write_text(json.dumps(report,indent=2))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'exterior.blend'))
