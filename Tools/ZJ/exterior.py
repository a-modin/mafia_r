"""US ZJ Limited 1996. Component profiles in mm, LC80 validation helpers."""
import sys, json
from pathlib import Path
from math import sin, cos, tau, radians
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).resolve().parent))
from layout import out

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



dark=material("IronDrum",(.062,.065,.067),.52,.5)
chrome=material("NickelCap",(.62,.67,.72),.2,.73)
bezel=material("LampGasket",(.012,.014,.017),.5)
bowl=material("Parabolic",(.71,.74,.77),.19,.67)
bulb=material("LampPearl",(.81,.8,.69),.23,.2)
glass=material("FlutedGlass",(.52,.62,.7),.12,.07,.37)
amber=material("AmberLens",(.85,.143,.0035),.19,.09,.86)
red=material("RedLens",(.53,.002,.007),.19,.09,.89)
white=material("ClearLens",(.63,.68,.69),.23,.14,.72)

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
    if m==glass:
        height=op('ADD',ridge(x,.0055),op("MULTIPLY",ridge(z,.014),.25))
        distance=.00035
    else:
        height=op("ADD",ridge(x,.006),ridge(z,.005))
        distance=.0004
    bump=nodes.new("ShaderNodeBump")
    bump.location=(-330,-50)
    bump.inputs['Strength'].default_value=.65
    bump.inputs['Distance'].default_value=distance

    links.new(height,bump.inputs['Height'])
    links.new(bump.outputs['Normal'],shader.inputs['Normal'])

for m in (glass,red,amber,white):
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
        # the lock barrels penetrate the trim intentionally.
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
        assert all(e.is_manifold for e in bm.edges),name
        bm.to_mesh(mesh)
        bmesh.ops.triangulate(bm,faces=list(bm.faces))
        assert min(f.calc_area() for f in bm.faces)>1e-10,name
        assert bm.calc_volume(signed=True)>0,name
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

paint=material('Paint',(.09,.136,.075),.24,.2)
black=material('ZJ deep shadow',(.004,.006,.008),.55)
silver=material('ZJ gray metallic',(.262,.288,.313),.31,.45)
mirror=material('ZJ mirror',(.36,.44,.53),.09,.86)

def grille():
    # Seven recessed wells. The painted vertical dividers have visible dark
    # joints. The vanes sit in front of the radiator, behind the rolled lips.
    g=Part('Grille',(0,0,0))
    def xyz(x,z,d):
        return x,-d+11*(x/476)**2+.013*(z-812),z
    g.loft([[xyz(x,z,d) for x,z in [(-476,692),(-454,668),(454,668),(476,692),(476,959),(-476,959)]]
            for d in [2069,2072]],black)
    for i in range(-3,4):
        def loop(w,h,r,d):
            # Outer outboard lower corners of the bezel are rounded.
            left=r if r<20 or i==-3 else 3
            right=r if r<20 or i==3 else 3
            top=3 if r>=20 else r
            return [g.add(xyz(i*136+x,z+812,d)) for x,z in [
                (-w,-h+left),(-w+left,-h),(w-right,-h),(w,-h+right),(w,h-top),(w-top,h),(-w+top,h),(-w,h-top)]]
        a=loop(67,145,23 if abs(i)==3 else 3,2071)
        g.face(a,bezel)
        for w,h,r,d,m in [
                (67,145,23 if abs(i)==3 else 3,2123,paint),
                (64,143,21 if abs(i)==3 else 2,2127,paint),
                (49,118,12,2127,paint),(46,115,9,2124,paint),
                (43,112,8,2074,bezel)]:
            b=loop(w,h,r,d)
            g.join(a,b,m)
            a=b
        g.face(a,black)
        for x in (-27,-9,9,27):
            def bar(z):
                return [xyz(i*136+x+u,z,d) for u,d in [(0,2073),(1.3,2107),(-1.3,2107)]]
            g.loft([bar(699),bar(925)],dark)
        for z in [780,849]:
            g.loft([[xyz(i*136+x,z+v,d) for v,d in [(-1,2073),(1,2073),(0,2104)]] for x in [-45,45]],dark)
    g.pivot((0,-2.096,.812));g.emit(39)

def front_light(s,side):
    p=(s*.596,-2.100,.878)
    g=Part('HeadlightShell_'+side,p)
    def warp(part):
        part.v=[(x,y+.065*s*x+.038*z,z) for x,y,z in part.v]
    # Single rectangular US module. Varying eccentricity of stations forms
    # the transition from a round socket to the octagonal reflector lip.
    def dish(d,w,h,e):
        def expo(x):return (-1 if x<0 else 1)*abs(x)**e
        return [g.xyz(w*expo(cos(i*tau/24)),h*expo(sin(i*tau/24)),d) for i in range(24)]
    # Sink into housing, keeping the inside visible after the lens is lost.
    g.block(0,0,239,160,[(-92,8),(-60,0),(-55,3)],bezel,6)
    for w,h,r,d,m in [(119,80,.20,-56,bezel),(119,80,.20,0,bezel),(114,75,.22,1,bezel),(112,73,.23,1,chrome),(110,71,.28,-1,bowl),(102,65,.4,-9,bowl),(80,55,.62,-25,bowl),(53,40,.86,-37,bowl),(29,27,1,-45,bowl),(13,13,1,-46,bowl)]:
        row=[g.add(v) for v in dish(d,w,h,r)]
        if d==-56:g.face(row,bezel)
        else:g.join(last,row,m)
        last=row
    g.face(last,dark)
    g.spin([(-46,12),(-33,13),(-30,9)],12,dark)
    g.spin([(-29.7,9),(-18,10),(-13,6),(-11,3)],12,bulb)
    g.spin([(-16,12),(-10,11),(-7,6)],12,chrome)
    warp(g);g.emit(44)
    lens=Part('Headlight_'+side,p)
    lens.block(0,0,229,149,[(2,0),(6,0),(11,5),(12,19)],glass,5)
    warp(lens);lens.emit()
    # The US spec marker has a white front half and an amber side reflector.
    path=[(718,-2094,0,-1),(756,-2091,.09,-.99),(789,-2085,.27,-.96),(807,-2073,.69,-.72),
          (818,-2056,.95,-.31),(823,-2041,.99,-.10),(825,-2024,1,0)]
    def corner(part,pr,m,line=path):
        part.loft([[(s*(x+dx*d)-part.center[0]*1000,y+dy*d-part.center[1]*1000,z-part.center[2]*1000)
                    for d,z in pr] for x,y,dx,dy in line],m)
    pos=(s*.793,-2.088,.878)
    g=Part('RepeaterShell_'+side,pos)
    corner(g,[(-22,798),(3,798),(5,802),(5,952),(2,957),(-22,957)],bezel)
    corner(g,[(5.1,805),(7,805),(7,950),(5.1,950)],bowl)
    g.spin([(4,8),(10,9),(12,6)],8,bulb,False,-37*s,0)
    # Folded metal return behind the edge of the marker unit.
    g.loft([[(s*x-s*793,y+2088,z-878) for x,y in [(798,-2023),(838,-2023),(838,-2008),(798,-2008)]]
            for z in [703,947]],paint)
    g.emit()
    q=Part('SideMarker_'+side,pos)
    corner(q,[(7.2,804),(12,804),(16,809),(16,947),(12,952),(7.2,952),(7.2,948),(13,946),(13,810),(7.2,808)],white)
    q.ms[1]=amber
    q.ms[-30:]=[amber]*30
    q.emit()
    pos=(s*.639,-2.101,.750)
    g=Part('FrontIndicatorShell_'+side,pos)
    line=[(477,-2109,0,-1),(553,-2105,.06,-1),(643,-2100,.06,-1)]+path
    corner(g,[(-40,704),(1,704),(2,795),(-40,795)],bezel,line)
    corner(g,[(2.5,708),(5,708),(5,791),(2.5,791)],bowl,line)
    for u in (-87,62):
        v=-u*.06
        g.spin([(6+v,11),(9+v,12),(10+v,6)],8,amber,False,s*u,0)
    g.emit()
    q=Part('PositionLamp_'+side,pos)
    corner(q,[(5.2,708),(12,708),(16,712),(16,746),(15,749),(16,752),(16,787),(12,791),(5.2,791),(5.2,788),(14,786),(14,713),(5.2,711)],white,line)
    q.emit()
    pos=(s*.612,-2.143,.503)
    g=Part('FogShell_'+side,pos)
    g.block(0,0,162,63,[(-55,0),(5,0),(9,2)],bezel,8)
    g.block(0,0,150,55,[(9.1,0),(11,1)],bowl,5)
    g.spin([(11.1,6),(15,7),(18,3)],8,bulb)
    g.emit()
    q=Part('Fog_'+side,pos)
    q.block(0,0,149,52,[(18.2,0),(21,0),(24,3)],glass,5)
    q.emit()

def rear_light(s,side):
    line=[(665,2211,0,1),(719,2208,.06,1),(772,2204,.2,.98),
          (801,2193,.54,.84),(817,2170,.92,.4),(824,2132,.99,.1),(825,2066,1,0)]
    def bend(part,levels,m):
        part.loft([[(s*(x+dx*d)-1000*part.center[0],y+dy*d-1000*part.center[1],z-1000*part.center[2])
                    for d,z in levels] for x,y,dx,dy in line],m)
    shell=Part('TailLight_'+side,(s*.748,2.211,.878),'rear')
    bend(shell,[(-17,735),(4,735),(7,740),(7,1015),(4,1020),(-17,1020)],bezel)
    for key,a,b,mat in [('Running',740,790,red),('RearIndicator',793,846,amber),
                        ('Reverse light',849,890,white),('Tail light',893,1015,red)]:
        h=(a+b)*.5
        bend(shell,[(7.3,a+1),(10,a+1),(10,b-1),(7.3,b-1)],bowl)
        shell.spin([(7,9),(15,10),(17,4)],6,bulb,False,0,h-878)
        q=Part(key+'_'+side,(s*.748,2.211,h*.001),'rear')
        profile=[(10.3,a),(19,a),(24,a+5)]
        if key=='Tail light':profile.extend([(24,949),(22.5,953),(24,958)])
        profile.extend([(24,b-5),(19,b),(10.3,b)])
        bend(q,profile,mat)
        q.emit(42)
    shell.emit(40)

grille()
for s,side in [(1,'L'),(-1,'R')]:
    front_light(s,side)
    rear_light(s,side)

def bumpers(front):
    # Constant section over the mouldings, tapered around the bumper corners.
    # Dropped centre forms the loading sill at the rear and grille bed in front.
    g=Part('Bumper_Front' if front else 'Bumper_Rear',(0,0,0))
    d=-1 if front else 1
    t=2184 if front else 2279
    start=365 if front else 415
    top=702 if front else 721
    curve=[(0,t,0,0),(358,t-1,0,0),(444,t-2,0,0)]
    if front:
        curve+=[(477,t-3,0,0),(500,t-3,0,.4),(523,t-4,0,1),(542,t-5,0,1),(695,t-10,0,1)]
    else:
        curve+=[(600,t-5,0,0),(649,t-6,0,0),(657,t-6,0,.25),(664,t-7,0,.92),(675,t-8,0,1)]
    curve += [(769,t-17,.14,1),(812,t-26,.31,1),(844,t-42,.66,1),
               (864,t-70,1.15,1),(872,t-108,1.52,1),
               (875,1900,tau/4,1),(874,1812 if front else 1815,tau/4,1)]
    def section(x,y,a,k):
        # The apron tucks up towards the corners, low next to the wheel.
        lo=start
        hi=top-(1-k)*(37 if front else 125)
        z=hi-65
        v=hi-122
        # The lower air dam cuts back to admit independent fog modules.
        cavity=1 if front and 523<=abs(x)<=695 else 0
        vent=1 if front and abs(x)<443 else 0
        profile=[(122,lo),(70,lo),(51,lo+13),(46+18*cavity+18*vent,lo+32),
                 (16+48*cavity+40*vent,lo+65),(9+55*cavity+26*vent,lo+117+39*cavity),
                 (3,lo+129+37*cavity),(0,v-18),(6,v-8),(10,v),(6,v+9),(0,v+13),
                 (0,z-15),(k*9,z-7),(k*11,z+5),(0,z+16),(1,hi-17),
                 (6,hi-7),(17,hi-2),(45,hi),(149,hi),(158,hi-21),(153,lo+7)]
        if not front:
            # Compact middle between the tow hitch and the step.
            profile=[(115,lo),(80,lo),(48,lo+6),(31,lo+17),(12,lo+42),(3,lo+60),
                     (0,lo+75),(0,v-9+42*(1-k)),(k*7,v+1+35*(1-k)),(k*9,v+6+34*(1-k)),(k*4,v+12+32*(1-k)),(0,v+17+30*(1-k)),
                     (0,z-13+16*(1-k)),(k*7,z-7+14*(1-k)),(k*9,z+5+12*(1-k)),(0,z+14+9*(1-k)),(1,hi-13),
                     (6,hi-5),(16,hi-1),(38,hi),(144,hi),(157,hi-25),(151,lo+6)]
        profile=[v for j,v in enumerate(profile) if j not in (2,18)]
        def point(i,h):
            w=max(0,min(1,(lo+168-h)/168))
            station=y-cos(a)*i*(1-.56*abs(sin(a)))
            rise=max(0,min(1,(station-1815)/(275 if front else 380)))*(102 if front else 77)
            return (x-sin(a)*i*(1-.63*abs(sin(a))),d*station,h+rise*w)
        return [point(i,h) for i,h in profile]
    sections=[]
    for s in (-1,1):
        for x,y,a,k in (curve[:0:-1] if s<0 else curve):
            sections.append(section(s*x,y,s*a,k))
    g.loft(sections,paint)
    for s in (-1,1):
        # Matching small body-colour rub blocks with a seam.
        j=430*s
        h=529 if front else 531
        q=Part('',(0,0,0),'front' if front else 'rear')
        q.block(j,h,152,134,[(t-38,0),(t+2,0),(t+5,3),(t+16,7),(t+(17 if front else 21),17)],paint,10)
        g.loft([q.v[i:i+8] for i in range(0,len(q.v),8)],paint)
        g.ms[-32:-24]=[bezel]*8
        g.box(dark,(s*410,d*(t-177),492),(76,138,84))
    if front:
        # Split intake, six slots. A dark inner cavity behind the lower lip.
        g.box(black,(0,-2118,494),(793,12,39))
        for x in [-360,-240,-120,0,120,240,360]:
            g.loft([[(x+i,y,h) for y,h in [(-2110,466),(-2130,467),(-2159,510),(-2110,512)]]
                    for i in (-12,12)],paint)
        g.box(bezel,(0,-2051,453),(1340,51,25))
    else:
        g.box(bezel,(0,2224,596),(1262,78,11))
        for y in [2197,2216,2235,2254]:
            g.box(dark,(0,y,602),(1249,9,4))
    g.pivot((0,d*(t-80)*.001,.53));g.emit(42)
bumpers(True)
bumpers(False)

def handles(s,side):
    for row,y in [('F',154),('R',1015)]:
        g=Part('Handle_'+row+side,(s*.849,y*.001,.956),s)
        g.block(0,0,204,49,[(-10,0),(8,0),(11,3)],bezel,6)
        g.block(0,0,159,44,[(11.3,1),(24,1),(26,4)],black,6)
        g.block(74,0,35,23,[(25,0),(28,0)],dark,2)
        if row=='F':
            g.spin([(-3,15),(9,15)],10,bezel,False,69,-78)
            g.spin([(9.2,9),(11,8)],8,chrome,False,69,-78)
            g.box(black,(s*12,69,-78),(1.2,3,11))
        g.emit(40)
    # Inclined sail panel, pedestal, painted mirror housing and glass.
    g=Part('Mirror_'+side,(0,0,0))
    g.loft([[(s*x,y,z) for y,z in [(-669,1062),(-637,1109),(-547,1170),(-537,1148),(-502,1062)]]
            for x in (802,843)],bezel)
    g.loft([[(s*x,y,z) for y,z in [(-645,1074),(-630,1128),(-570,1134),(-568,1074)]]
            for x in (838,889)],paint)
    def rim(y,i):
        return [(s*(927+x*(1-i/97)),-575+y+.184*x,1128+z*(1-i/71))
            for x,z in [(-85,-56),(-72,-66),(61,-66),(87,-51),(95,-34),(94,34),(75,57),(53,65),(-40,63),(-65,48),(-78,24)]]
    g.loft([rim(-73,35),rim(-59,14),rim(-28,3),rim(28,0),rim(34,3)],paint)
    g.loft([rim(35,3),rim(37,6),rim(36,12),rim(29,12)],bezel,True)
    g.loft([rim(34.5,13),rim(35.5,14)],mirror)
    g.pivot((s*.921,-.575,1.128));g.emit(48)

def roof_z(x,y):
    # Same crown and camber as the shell. Use a deeper foot to bridge ribs.
    pts=[(-183,1610),(-96,1628),(90,1639),(640,1648),(1320,1644),(1870,1631),(2035,1603)]
    for (a,b),(c,d) in zip(pts,pts[1:]):
        if y<=c:return b+(d-b)*(y-a)/(c-a)-19*(x/712)**2-12*(x/712)**10
def rack():
    g=Part('Trim_Fixed',(0,0,0))
    for s,side in [(1,'L'),(-1,'R')]:
        handles(s,side)
        for x in [118,353]:
            g.loft([[(s*(x+i),y,roof_z(x,y)+h) for i,h in [(-17,-8),(17,-8),(15,6),(-15,6)]]
                    for y in (676,1320,1827)],bezel)
        for dr,m in [(0,bezel),(19,dark)]:
            p=[(-22,-7),(22,-7),(19,18),(-19,18)] if dr==0 else [(-14,-3),(14,-3),(10,9),(-10,9)]
            g.loft([[(s*(578+i),y,roof_z(578,y)+dr+h) for i,h in p]
                    for y in (55,95,640,1320,1820)],m)
        for y in (440,1462):
            def ring(x,i):
                return [(s*x,y+v,roof_z(578,y)+h) for v,h in [
                    (-119+i,20+i*.30),(-90+i,41-i*.16),(-54+i,55-i*.42),
                    (31-i,55-i*.42),(75-i,43-i*.18),(106-i,20+i*.30)]]
            g.loft([ring(552,0),ring(604,0),ring(604,30),ring(552,30)],bezel,True)
    for y in (440,1462):
        g.loft([[(x,y+v,roof_z(578,y)+h+13*(1-(x/570)**2))
                 for v,h in [(-28,34),(-13,27),(28,30),(27,42),(-12,46)]]
                for x in (-565,0,565)],bezel)
    # Turn-down tip and exhaust box, trailer receiver.
    g.tube(dark,(-539,1738,341),(-584,2090,344),58,10)
    g.loft([[(x+r*cos(tau*i/12),y,z+r*sin(tau*i/12)) for i in range(12)]
            for x,y,z,r in [(-584,2080,345,34),(-601,2180,340,34),(-608,2272,308,34),
                            (-608,2272,308,29),(-601,2180,340,29),(-584,2080,345,29)]],silver,True)
    g.tube(black,(-602,2197,337),(-603,2201,334),29,12)
    g.box(dark,(0,2061,375),(955,52,55))
    g.loft([[(i*k,y,349+j*k) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
            for y,k in [(2035,34),(2288,34),(2288,27),(2035,27)]],bezel,True)
    g.pivot((0,.975,1.005));g.emit(41)
rack()

print('Total',sum(report.values()))
(out/'exterior.json').write_text(json.dumps(report,indent=2))
from sections import fit
fit(bpy.context.scene.objects)
bpy.ops.wm.save_as_mainfile(filepath=str(out/'exterior.blend'))
