"""1990 Audi 80 B3 European black trim, in mm. See References/Audi80.
Blender component and mesh checks follow the ZJ exterior helper.
"""
import sys, json
from pathlib import Path
from math import sin, cos, tau, radians
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).resolve().parent))
from layout import out, nose, tail
from surfaces import curve, side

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

vinyl=material("Anthracite PP",(.027,.030,.034),.49)
rubber=material("EPDM",(.015,.018,.02),.59)
shadow=material("Deep recess",(.004,.0045,.006),.53)
graphite=material("Satin grille",(.034,.036,.041),.34)
chrome=material("Bright trim",(.76,.80,.85),.21,.64)
steel=material("Exhaust steel",(.18,.17,.155),.48,.61)
glass=material("Silvered mirror",(.37,.48,.56),.09,.77)
paper=material("D oval",(.78,.764,.68),.54)
def plates():
    for name,s,z,d in [('Front',-1,432,2200),('Rear',1,753,2142)]:
        g=Part('Plate_Frame_'+name,(0,0,0))
        def loop(offset,inset):
            w,h=270-inset,66-inset
            return [(x,s*(d-offset),z+v) for x,v in [(-w+4,-h),(w-4,-h),(w,-h+4),(w,h-4),(w-4,h),(-w+4,h),(-w,h-4),(-w,-h+4)]]
        g.loft([loop(*q) for q in [(14,0),(2,0),(0,2),(0,9),(3,9)]],rubber)
        g.pivot((0,s*(d-7)/1000,z/1000))
        g.emit()
def bumper(front):
    s=-1 if front else 1
    g=Part('Bumper_'+('Front' if front else 'Rear'),(0,0,0))
    # Section offsets from the plan line. Taper gently toward the wheel wells.
    top=524 if front else 585
    if front:
        section=[(0,-54),(0,-18),(-3,-8),(-11,-1),(-22,0),(-78,-1),(-84,-4),(-88,-9),(-94,-6),(-143,-8),(-176,-16),(-257,-47),(-283,-62),(-313,-94),(-338,-136),(-347,-160),(-301,-168),(-230,-103),(-130,-62)]
        span=2200
    else:
        section=[(0,-56),(0,-20),(-4,-9),(-12,-2),(-24,0),(-73,-1),(-79,-4),(-83,-9),(-89,-6),(-137,-9),(-204,-24),(-245,-42),(-268,-65),(-278,-77),(-286,-76),(-297,-92),(-302,-122),(-253,-116),(-192,-86),(-108,-58)]
        span=2193
    path=[(0,0,0),(139,0,0),(273,0,0),(302,2,.09),(350,7,.13) ,(460,25,.183),(543,42,.225),(620,60,.264),(688,80,.296),(749,102,.423),
          (776,116,.58),(798,133,.77),(813,157,.91),(821,185,.97),(829,239,.99), (838,span-1840,1),(844,span-1620,1)]
    def row(j):
        a,b,u=path[abs(j)]
        v=max(0,1-u*u)**.5
        t=max(0,min(1,(a-350)/450))
        end=max(0,min(1,(b-280)/(span-1620-280)))
        scale=(1-.63*t*t)*(1-.37*end)
        row=[]
        for dz,offset in section:
            # Frame recessed in the front rub strip. Rear skirt cleared for the pipe.
            recess=9 if front and a<=273 and dz>=-143 else 0
            lift=26*max(0,min(1,(-dz-205)/65)) if not front and j>0 and 302<=a<=383 else 0
            # Curve terminates just outside the tyre envelope
            run=35*end*max(0,min(1,(-dz-20)/148))
            row.append(((1 if j>=0 else -1)*(a+offset*u*scale),s*(span-b+offset*v*scale-recess+run),top+dz+lift))
        return row
    g.loft([row(i) for i in range(-len(path)+1,len(path))],vinyl)
    if front:
        # Vent rims follow both the bumper crown and the skirt inclination.
        def pos(x,z,d):
            planar=curve([(a,b) for a,b,u in path],abs(x))
            section_d=curve(list(reversed([(top+h,d) for h,d in section[1:16]])),z)
            return x,-span+planar-section_d*(1-.63*max(0,(abs(x)-350)/450)**2)-d,z
        def slot(c,w):
            def row(i,h,d):
                u=abs(i)
                shift=(1 if c>0 else -1)*h*.38 if c else 0
                x=c+(w+(0 if c else h*.37))*i+shift
                return pos(x,309+h*min(1,(1.10-u)*4.3),d)
            stations=(-1,-.971,-.7,-.55,0,.55,.7,.971,1) if not c else (-1,-.76,0,.76,1)
            g.loft([[row(i,h,d) for h,d in [(-39,-6),(-39,4),(39,4),(39,-6)]] for i in stations],shadow)
            for h in (-12,12):
                g.loft([[row(i,h+v,d) for v,d in [(-3,4),(1,8),(3,4)]] for i in stations[1:-1]],graphite)
        slot(0,504)
        for c in (-606,606):slot(c,59)
    g.pivot((0,s*(span-202)/1000,(top-140)/1000));g.emit(39)
def grille():
    g=Part('Grille',(0,0,0))
    def pt(x,z,ext): return x,nose(x/1000,z/1000)*1000-ext,z
    xs=[-389,-262,0,262,389]
    g.loft([[pt(x,z,d) for z,d in [(553,-45),(553,-19),(698,-19),(698,-45)]] for x in xs],shadow)
    for z in [553,690]:
        g.loft([[pt(x,z+i,e) for i,e in [(0,-24),(0,0),(8,0),(8,-24)]] for x in xs],rubber)
    for x in (-385,385):
        g.loft([[pt(x+i,z,e) for i,e in [(-4,-27),(-4,0),(4,0),(4,-27)]] for z in (561,690)],rubber)
    for n in range(9):
        z=569+15*n
        g.loft([[pt(x,z+i,d) for i,d in [(-2,-24),(-2,-4),(2,-3),(3,-24)]] for x in xs],graphite)
    # Audi four interlocking roundels on the upper radiator grille.
    for i in range(4):
        x=(i-1.5)*64
        g.loft([[pt(x+r*cos(tau*j/16),632+r*sin(tau*j/16),d+(i%2)*1.3) for j in range(16)]
                for r,d in [(47,-4),(47,4),(41,4),(41,-4)]],chrome,True)
    g.pivot((0,-2.131,.63));g.emit(37)
def trim():
    fixed=Part('Trim_Fixed',(0,0,0))
    for s,tag in [(1,'L'),(-1,'R')]:
        for row,a,b,n in [('F',-815,252,9),('R',258,934,7),('',-943,-835,2)]:
            g=Part('Trim_'+row+tag,(0,0,0),s) if row else fixed
            def band(t):
                ans=[]
                for x,dz in [(831,0),(842,0),(847.5,6),(847.5,60),(845,65),(836,70),(829,70)]:
                    z=500+dz if row=='R' else 500+dz+(a+(b-a)*t-255)*.022
                    y=a+t*(b-a+(.43*dz-4 if row=='R' else 0))
                    if not row:y-=(1-t)*.63*dz
                    ans.append((s*x,y,z))
                return ans
            g.loft([band(i/n) for i in range(n+1)],vinyl)
            if row:
                g.pivot((s*.838,(a+b)*.0005,.535));g.emit(32)
        # small oval at trailing edge of the front fender
        fixed.loft([[(s*x,-880+r*cos(tau*j/10),508+r*.61*sin(tau*j/10)) for j in range(10)]
                for x,r in [(847,17),(849,17),(849,14),(847,14)]],steel,True)
    fixed.pivot((0,-.896,.514));fixed.emit()
def doors():
    for s,tag in [(1,'L'),(-1,'R')]:
        for row,y,z in [('F',100,832),('R',922,860)]:
            g=Part('Handle_'+row+tag,(0,0,0),s)
            g.block(y,z-16,109,66,[(-10,1),(3,2)],rubber,22)
            g.block(y,z,151,43,[(-9,0),(7,0),(10,3)],vinyl,8)
            g.block(y-(11 if row=='F' else 0),z,116 if row=='F' else 132,31,[(10,0),(14,2)],graphite,5)
            if row=='F':
                g.spin([(9,9),(12,9)],8,chrome,False,y+56,z)
                g.box(shadow,(s*12.3,y+56,z),(1,3,11))
            g.v=[(x+s*side(u/1000,v/1000)*1000,u,v) for x,u,v in g.v]
            g.pivot((s*.82,y*.001,z*.001));g.emit(38)
        g=Part('Mirror_'+tag,(0,0,0),s)
        g.loft([[(s*(side(y/1000,z/1000)*1000+d),y,z) for y,z in
                 [(-749,903),(-722,931),(-549,1039),(-538,1039),(-538,908)]]
                 for d in (-8,6)],rubber)
        g.loft([[(s*x,y,z) for y,z in poly] for x,poly in [
            (776,[(-704,889),(-693,946),(-612,964),(-597,900)]),
            (803,[(-698,896),(-690,951),(-621,971),(-602,905)]),
            (842,[(-682,935),(-672,955),(-634,981),(-610,950)])]],vinyl)
        def contour(y,b):
            return [(s*(883+x*(1-b/82)),-640+y+.21*x,997+h*(1-b/58))
                    for x,h in [(-81,-44),(-73,-58),(48,-52),(70,-45),(82,-32),(81,33),(72,45),(55,50),(-57,57),(-73,51),(-81,37)]]
        g.loft([contour(-59,28),contour(-48,11),contour(-18,1),contour(27,0),contour(33,4)],vinyl)
        g.loft([contour(32,3),contour(35,5),contour(35,9),contour(29,9)],rubber,True)
        g.loft([contour(32,10),contour(34,11)],glass)
        g.pivot((s*.802,-.657,.938));g.emit(50)
def badges():
    g=Part('Trunk_Fittings',(0,0,0),'rear')
    def surf(x,z,d):return x,tail(x/1000,z/1000)*1000-7+d,z
    # Letterform strokes in the narrow mid-eighties Audi script.
    def stroke(x,z,points,r=1.65,m=chrome,depth=4):
        rows=[]
        closed=points[-1]==points[0]
        if closed:points=points[:-1]
        for i,(u,v) in enumerate(points):
            a,b=points[i-1 if closed else max(0,i-1)]
            c,e=points[(i+1)%len(points) if closed else min(len(points)-1,i+1)]
            mag=((c-a)**2+(e-b)**2)**.5
            w=(e-b)*r/mag
            h=(c-a)*r/mag
            rows.append([surf(x-u+w*l,z+v+h*l,d) for l,d in [(-1,-1),(-1,depth),(1,depth),(1,-1)]])
        g.loft(rows,m,closed)
    digit=[(3,0),(0,4),(0,15),(3,19),(25,19),(28,15),(28,4),(25,0),(3,0)]
    for x,paths in [
        (620, [[(0,0),(22,18),(43,0)],[(9,6),(34,6)]]),
        (573, [[(0,13),(0,4),(5,0),(22,0),(27,4),(27,13)]]),
        (541, [[(28,12),(28,1),(5,1),(0,4),(0,9),(5,12),(28,12)],[(15,20),(29,13)]]),
        (507, [[(0,0),(0,14)]]),
        (476, [digit,[(0,9),(28,9)]]),
        (442, [digit]),
        (-470,[[(0,14),(7,19),(7,0)]]),(-484,[[(0,0),(0,3)]]),
        (-491,[digit,[(0,9),(28,9)]]),
        (-545,[[(26,18),(4,18),(0,14),(4,10),(24,9),(28,5),(24,0),(0,0)]])]:
        for path in paths:stroke(x,884,path)
    # D country sticker. Ellipse and letter follow trunk curvature.
    def oval(w,h,d):
        return [surf(465+w*cos(tau*j/24),627+h*sin(tau*j/24),d) for j in range(24)]
    g.loft([oval(61,32,-1),oval(61,32,1.9)],paper)
    g.loft([oval(57,29,1.3),oval(57,29,2.4),oval(54,27,2.4),oval(54,27,1.3)],shadow,True)
    stroke(480,608,[(0,0),(0,38)],4,shadow,2.8)
    stroke(480,608,[(0,36),(17,36),(26,32),(30,24),(30,14),(26,6),(17,2),(0,2)],3.5,shadow,2.8)
    g.pivot((0,2.128,.858));g.emit(31)
def pipe():
    g=Part('Exhaust_Tips',(0,0,0),'rear')
    g.loft([[(330+w*cos(tau*j/10),y,226+h*sin(tau*j/10)) for j in range(10)]
            for y,w,h in [(1390,75,60),(1412,112,71),(1890,112,71),(1915,87,53)]],steel)
    g.spin([(1910,26),(2148,26),(2150,24),(2150,22),(1910,22)],14,steel,True,330,235)
    g.spin([(2070,23),(2072,23)],12,shadow,False,330,235)
    g.pivot((.33,1.895,.235));g.emit()
plates();grille();bumper(True);bumper(False);trim();doors();badges();pipe()
print('Total',sum(report.values()))
(out/'exterior.json').write_text(json.dumps(report,indent=2))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'exterior.blend'))
