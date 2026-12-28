"""Blender 4.4: blender -b --factory-startup -P Tools/Ikarus/glazing.py
Build closed door leaves and glazed inserts on the original v3 body in mm.
The source blend is read only. No external files required in the result.
"""
import bpy, bmesh, sys
from pathlib import Path
from math import sin, cos, pi, radians, hypot
from mathutils import Vector
from mathutils.bvhtree import BVHTree

BASE = Path(__file__).resolve().parents[2]/'Artifacts/Ikarus/Refit'
OUT = BASE/'Glazed'
OUT.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(BASE/'Rear/Ikarus-280-Assembly.blend'))
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
scene.name='Икарус-280 • двери и остекление'
bpy.ops.object.select_all(action='DESELECT')
paint=bpy.data.materials['Икарус • охра']

def material(label, color, roughness, metal=0):
    m=bpy.data.materials.new(label)
    m.diffuse_color=(*color,1)
    m.roughness=roughness
    m.metallic=metal
    return m

gasket=material('EPDM • уплотнитель',(.014,.017,.021),.49)
edge=material('Профиль • анодированный',(.043,.051,.058),.32,.42)
alloy=material('Алюминий • сатин',(.56,.59,.61),.3,.76)
steel=material('Окантовка • светлая',(.68,.69,.65),.23,.86)
liner=material('Обивка • графит',(.024,.027,.035),.72)
def glazing(label,tint,amount):
    # A thin sheet shader. Split the extinction between the front and back faces.
    m=material(label,(.088,.132,.169),.09)
    m.diffuse_color=(.083,.126,.159,.36)
    m.use_nodes=True
    m.surface_render_method='DITHERED'
    m.use_transparent_shadow=True
    nodes=m.node_tree.nodes
    link=m.node_tree.links.new
    nodes.clear()
    def node(t,x,y):
        a=nodes.new('ShaderNode'+t)
        a.location=(x,y)
        return a
    tr=node('BsdfTransparent',-200,90)
    tr.inputs[0].default_value=(*tint,1)
    gl=node('BsdfAnisotropic',-200,-70)
    gl.inputs['Color'].default_value=(.82,.9,1,1)
    gl.inputs['Roughness'].default_value=.095
    mix=node('MixShader',135,150)
    fres=node('LayerWeight',-535,335)
    fres.inputs[0].default_value=.32
    mapf=node('Math',-200,350)
    mapf.operation='MULTIPLY_ADD'
    mapf.inputs[1].default_value=.25
    mapf.inputs[2].default_value=amount
    link(fres.outputs[1],mapf.inputs[0])
    link(mapf.outputs[0],mix.inputs[0])
    link(tr.outputs[0],mix.inputs[1])
    link(gl.outputs[0],mix.inputs[2])
    link(mix.outputs[0],node('OutputMaterial',376,150).inputs[0])
    return m

glass=glazing('Стекло • салон',(.66,.735,.77),.082)
clear=glazing('Стекло • кабина',(.77,.841,.884),.073)
smoke=glazing('Стекло • маршрутоуказатель',(.62,.67,.73),.059)

def collection(root,title):
    c=bpy.data.collections.new(title)
    root.children.link(c)
    return c

# All profiles use the same local axes: horizontal station, elevation, depth inward.
def side(sign):
    return lambda u,h,d:(sign*(1231-(h-825)*70/1105-d),u,h)

def door(u,h,d):
    w=1213-max(0,h-490)*.047-max(0,-320-h)*.102
    return (-w+d,u,h)

def end(rear):
    def surface(u,h,d):
        if rear:
            drop=3+53*(h-825)/1200 if h>=825 else -9+(h-800)*.48
            depth=drop+16*(min(abs(u),980)/980)**2
            start=180
        else:
            drop=10+(h-615)*186/1085 if h<=1700 else 196-min(1,(h-1700)/120)
            depth=drop+29*(min(abs(u),980)/980)**2
            start=340
        x=u
        if abs(u)>980:
            a=(abs(u)-980)*pi/640
            w=1231-min(1105,max(0,h-825))*70/1105-max(0,h-1930)*4/95
            x=(1 if u>0 else -1)*(980+(w-980-d)*sin(a))
            y=start-(start-depth-d)*cos(a)
        else:
            y=depth+d
        return (x,6940-y if rear else y-9560,h)
    return surface

def shrink(box,d):
    a,b,c,e,r=box
    return (a+d,b-d,c+d,e-d,r-d)

def patch(box,n=2,xs=(),zs=()):
    # Square parameter grid with rounded corners. Concentric corner sectors
    # preserve the tangent points on each edge even on a curved windscreen.
    a,b,c,e,r=box
    assert min(r,b-a-2*r,e-c-2*r)>0,box
    assert all(a+r<t<b-r for t in xs) and all(c+r<t<e-r for t in zs), (box,xs,zs)
    xx=[a+r,*xs,b-r]
    zz=[c+r,*zs,e-r]
    nx=len(xx)-1+2*n
    nz=len(zz)-1+2*n
    def vertex(i,j):
        k,l=min(i,nx-i),min(j,nz-j)
        sx=1 if i<=nx/2 else -1
        sz=1 if j<=nz/2 else -1
        x=xx[max(0,min(i-n,len(xx)-1))]
        z=zz[max(0,min(j-n,len(zz)-1))]
        if min(k,l)<n:
            t=pi/4*(1+(min(n,k)-min(n,l))/(n-min(k,l)))
            rr=r*(1-min(k,l)/n)
            x-=sx*rr*cos(t)
            z-=sz*rr*sin(t)
        return x,z
    boundary=([(i,0) for i in range(nx)]+[(nx,j) for j in range(nz)]
              +[(i,nz) for i in range(nx,0,-1)]+[(0,j) for j in range(nz,0,-1)])
    return vertex,boundary,nx,nz

class Part:
    def __init__(self,surf):
        self.surf=surf
        self.v=[]
        self.f=[]
        self.m=[]
        self.slots=[]
        self.seams=set()
    def vert(self,x,z,d):
        self.v.append(Vector(self.surf(x,z,d))*.001)
        return len(self.v)-1
    def face(self,inds,mat):
        self.f.append(inds)
        if mat not in self.slots: self.slots.append(mat)
        self.m.append(self.slots.index(mat))
    def join(self,r,s,m):
        assert len(r)==len(s)
        for i in range(len(r)):
            self.face((r[i-1],r[i],s[i],s[i-1]),m)
        self.seams.add(tuple(sorted((r[0],s[0]))))
    def ring(self,rows,n=2,xs=(),zs=()):
        paths=[]
        for box,d,m in rows:
            fn,bound,_,_=patch(box,n,xs,zs)
            paths.append([self.vert(*fn(i,j),d) for i,j in bound])
        for k,(_,_,m) in enumerate(rows):
            self.join(paths[k],paths[(k+1)%len(paths)],m)
    def plate(self,box,depth,back,m,n=2,xs=(),zs=()):
        fn,bound,nx,ny=patch(box,n,xs,zs)
        rims=[]
        for d in [depth,back]:
            grid=[[self.vert(*fn(i,j),d) for i in range(nx+1)] for j in range(ny+1)]
            for a,b in zip(grid,grid[1:]):
                for i in range(nx): self.face((a[i],a[i+1],b[i+1],b[i]),m)
            rims.append([grid[j][i] for i,j in bound])
        self.join(*rims,m)
    def bar(self,a,b,c,e,d,f,m):
        # Keep a tenth of a millimetre of assembly clearance on mating faces.
        a,b,c,e,d,f=a+.09,b-.09,c+.09,e-.09,d+.09,f-.09
        rows=[[self.vert(x,z,t) for x,z in [(a,c),(b,c),(b,e),(a,e)]] for t in (d,f)]
        self.join(*rows,m)
        for row in rows:self.face(row,m)
    def finish(self,col,name,origin=None,parent=None):
        me=bpy.data.meshes.new(name)
        if origin is None: origin=sum(self.v,Vector())/len(self.v)
        me.from_pydata([v-origin for v in self.v],[],self.f)
        me.update()
        assert not me.validate(verbose=True),name
        for mat in self.slots: me.materials.append(mat)
        for p,i in zip(me.polygons,self.m):p.material_index=i
        bm=bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
        bm.normal_update()
        for f in bm.faces:
            assert f.calc_area()>1e-10 and len(f.verts)==4,name
            f.smooth=True
        for e in bm.edges:
            assert e.is_manifold and e.is_contiguous,name
            e.smooth=e.calc_face_angle()<radians(53)
            e.seam=not e.smooth or tuple(sorted(v.index for v in e.verts)) in self.seams
        for v in bm.verts: assert v.is_manifold
        assert bm.calc_volume(signed=True)>0,name
        bm.to_mesh(me)
        bm.free()
        obj=bpy.data.objects.new(name,me)
        col.objects.link(obj)
        if parent:
            obj.parent=parent
            obj.location=origin-parent.location
        else:
            obj.location=origin
        added.append(obj)
        return obj

added=[]
def seal(p,box,xs=(),zs=(),slim=False):
    # Narrow flange on the painted reveal, rounded EPDM lip, dark inner return.
    # Zero is the exposed sheet metal. The glass sits at 14..20 mm.
    over=20 if slim else 26
    p.ring([(shrink(box,i),d,m) for i,d,m in [
        (-over,1,gasket),(-over+3,-5,gasket),(-over+10,-8,gasket),
        (-1,-8,edge),(3,-6,gasket),(10,2,gasket),
        (10,26,gasket),(-1,37,gasket),(-over+2,3,gasket)]],xs=xs,zs=zs)

def rail(p,a,b,h):
    p.bar(a,b,h-23,h+23,2,14,edge)
    p.bar(a,b,h-17,h+16,-4,2,alloy)
    p.bar(a,b,h-16,h-11,-6,-4,steel)
    p.bar(a,b,h+8,h+11,-5,-4,steel)
    p.bar(a,b,h-22,h+22,20,29,edge)

def flank(col,label,sign,a,b):
    surf=side(sign)
    frame=Part(surf)
    pane=Part(surf)
    box=(a,b,866,1889,61)
    seal(frame,box)
    window=shrink(box,10)
    mid=(a+b)/2
    if b-a>900:
        # Fixed lower glass and two upper sliding lights, with a bright track.
        h=1602
        rail(frame,a+16,b-16,h)
        frame.bar(mid-12,mid+12,h+23,1873,2,27,edge)
        frame.bar(mid-8,mid+8,h+19,1873,-2,2,alloy)
        frame.bar(mid+4,mid+8,h+19,1873,-3,-2,steel)
        frame.ring([(shrink(box,i),d,m) for i,d,m in
                   [(10.2,4,steel),(16,4,edge),(16,13.9,edge),(10.2,13.9,edge)]])
        # Divide a common radius-matched pane along its track and top post.
        fn,bound,nx,ny=patch(shrink(box,10),2,(mid,),(h,))
        for i0,i1,j0,j1 in [(0,nx,0,3),(0,3,3,ny),(3,nx,3,ny)]:
            rims=[]
            for d in (14,20):
                g={}
                for j in range(j0,j1+1):
                    for i in range(i0,i1+1):
                        x,z=fn(i,j)
                        if j==3:z+=4 if j0==3 else -4
                        if i==3 and j0==3:x+=12 if i0==3 else -12
                        g[i,j]=pane.vert(x,z,d)
                        if i>i0 and j>j0:
                            pane.face([g[i-1,j-1],g[i,j-1],g[i,j],g[i-1,j]],glass)
                rims.append([g[i,j0] for i in range(i0,i1)]+[g[i1,j] for j in range(j0,j1)]
                         +[g[i,j1] for i in range(i1,i0,-1)]+[g[i0,j] for j in range(j1,j0,-1)])
            pane.join(*rims,glass)
        frame.bar(a+10.2,b-10.2,h-4,h+4,14,20,edge)
        frame.bar(mid-12,mid+12,h+4,h+23,14,20,edge)
    else:
        pane.plate(window,14,20,clear if sign==1 else glass)
    frame.finish(col,label+' • рама')
    pane.finish(col,label+' • стекло')

def screen(col,label,box,xs,zs,kind):
    surf=end(kind=='back')
    frame=Part(surf)
    pane=Part(surf)
    seal(frame,box,xs,zs,kind=='front')
    pane.plate(shrink(box,10),14,20,smoke if kind=='route' else clear,xs=xs,zs=zs)
    if kind=='route':
        # Empty dark cassette, no baked-in route or placard.
        frame.plate(shrink(box,7),37,43,liner,xs=xs)
    frame.finish(col,label+' • рама')
    pane.finish(col,label+' • стекло')

def jamb(u,h,d):
    # Interpolate between recessed leaf seals and the pressed door opening.
    if d>0: return door(u,h,d)
    w=1231-max(0,h-825)*70/1105-max(0,-135-h)*.028-max(0,-320-h)*.068
    return (-w+d,u,h)

def stamped_leaf(leaf,lo,hi,aperture):
    # Isolate the curved cutout in the upper half and continue vertical loops
    # down the kick panel. Only the perimeter receives the 4 mm folded edge.
    fn,bd,nx,nz=patch(aperture,2,zs=(770,1010,1270))
    def skin(pad,d,fill):
        xs=[lo+pad,lo+78,lo+155,hi-155,hi-78,hi-pad]
        zs=[360,465,550,770,1010,1270,1519,1611,1722-pad]
        grid={(i,j):leaf.vert(xs[i],zs[j],d) for i,j in bd}
        inner=[grid[i,j] for i,j in bd]
        for j,h in [(-1,15),(-2,-320),(-3,-515+pad)]:
            for i,x in enumerate(xs):
                grid[i,j]=leaf.vert(x,h,d)
                if i and fill:
                    leaf.face([grid[i-1,j],grid[i,j],grid[i,j+1],grid[i-1,j+1]],paint)
        outer=([grid[i,-3] for i in range(nx)]+[grid[nx,j] for j in range(-3,nz)]
               +[grid[i,nz] for i in range(nx,0,-1)]+[grid[0,j] for j in range(nz,-3,-1)])
        return inner,outer
    def hem(d,pad):
        fn,b,_,_=patch(shrink(aperture,pad),2,zs=(770,1010,1270))
        return [leaf.vert(*fn(i,j),d) for i,j in b]
    front,A=skin(4,0,True)
    back,B=skin(4,41,True)
    def sidewall(d):
        return [leaf.vert(lo if i==0 else hi if i==nx else [0,lo+78,lo+155,hi-155,hi-78][i],
                 [-515,-320,15,360,465,550,770,1010,1270,1519,1611,1722][j+3],d)
                for i,j in ([(i,-3) for i in range(nx)]+[(nx,j) for j in range(-3,nz)]
                   +[(i,nz) for i in range(nx,0,-1)]+[(0,j) for j in range(nz,-3,-1)])]
    for chain in [[front,hem(0,0),hem(5,4),hem(37,4),hem(41,0),back],[A,sidewall(4),sidewall(37),B]]:
        for p,q in zip(chain,chain[1:]):leaf.join(p,q,paint)

def entrance(root,number,a,b):
    col=collection(root,'Дверь %d'%number)
    x=(a+b)*.5
    rim=Part(jamb)
    box=(a,b,-557,1775,33)
    rim.ring([(shrink(box,i),d,gasket) for i,d in
             [(-21,0),(-18,-4),(-11,-4),(6,2),(15,6),(15,48),(0,64),(-17,-.1)]],
             n=1,zs=(-320,490,825))
    # Aluminium drip cap, recessed lintel and stainless step nosing.
    rim.bar(a-32,b+32,1799,1827,-17,-1,edge)
    rim.bar(a-36,b+36,1795,1825,-29,-17,alloy)
    rim.bar(a-36,b+36,1794,1801,-33,-29,steel)
    rim.bar(a+27,b-27,1723,1757,2,45,gasket)
    rim.bar(a+26,b-26,-539,-516,4,50,edge)
    rim.bar(a+26,b-26,-539,-529,-9,0,alloy)
    rim.finish(col,'D%d • портал и порог'%number)
    for code,lo,hi,axis in [('A',a+17,x-16,a+32),('B',x+16,b-17,b-32)]:
        label='D%d%s'%(number,code)
        leaf=Part(door)
        origin=Vector(door(axis,0,23))*.001
        # The skin surrounds a true through opening, with no polygon behind the glass.
        aperture=(lo+79,hi-79,474,1595,76)
        stamped_leaf(leaf,lo,hi,aperture)
        # Meeting stiles and lower scuff strip travel with each leaf.
        sa,sb=(hi,x-.25) if code=='A' else (x+.25,lo)
        for z1,z2 in [(-516,-320),(-320,490),(490,1723)]:
            leaf.bar(sa,sb,z1,z2,-4,40,gasket)
        leaf.bar(lo+6,hi-6,-516,-482,-5,0,edge)
        leaf.bar(lo+8,hi-8,-486,-480,-6,-5,steel)
        # Flush rectangular latch cup, enamel surround and lock tongue.
        hub=lo+42 if code=='A' else hi-42
        cup=(hub-25,hub+25,48,162,9)
        leaf.ring([(cup,-.15,paint),(cup,-7,paint),(shrink(cup,6),-10,paint),
                   (shrink(cup,8),-2,edge),(shrink(cup,8),-.15,edge)],n=1)
        leaf.bar(hub-12,hub+12,57,153,-2,0,gasket)
        leaf.bar(hub-6,hub+6,70,133,-8,-2,alloy)
        leaf.ring([(shrink(aperture,i),d,m) for i,d,m in
                   [(-15,-.4,gasket),(-12,-6,gasket),(-6,-9,gasket),
                    (9,-9,edge),(15,-5,gasket),(21,4,gasket),(21,29,gasket),
                    (14,38,gasket),(5,38,gasket),(5,-.4,gasket)]])
        obj=leaf.finish(col,label+' • створка',origin)
        obj['Door']=number
        obj['Hinge axis']='local Z'
        pane=Part(door)
        pane.plate(shrink(aperture,21),12,18,glass,zs=(930,1250))
        pane.finish(col,label+' • стекло',origin,obj)

for body in list(scene.objects):
    if 'Body' not in body.name:continue
    rear='Rear' in body.name
    section=body.users_collection[0]
    windows=collection(section,'Остекление • '+('прицеп' if rear else 'тягач'))
    doors=collection(section,'Двери • '+('прицеп' if rear else 'тягач'))
    groups={}
    for group in body.vertex_groups:
        vs=[v.co*1000 for v in body.data.vertices if any(g.group==group.index for g in v.groups)]
        groups[group.name]=tuple((round(min(axis)),round(max(axis))) for axis in zip(*vs))
    for label,(xx,(a,b),zz) in groups.items():
        if label.startswith('Side glazing'):
            sign=int(label.split()[2])
            name=('L' if sign==1 else 'R')+('2' if rear else '1')+'.'+label.split()[3]
            assert zz==(866,1889)
            flank(windows,name,sign,a,b)
        if label.startswith('Door'):
            assert zz==(-557,1775)
            entrance(doors,int(label[-1]),a,b)
    if rear:
        screen(windows,'Заднее',(-1132,1132,871,1983,74),
               (-1040,-980,-725,-365,0,365,725,980,1040),(1160,1510,1810),'back')
    else:
        for sign in [-1,1]:
            lo,hi=sorted([sign*30,sign*1178])
            xs=sorted(sign*x for x in (350,670,880,980,1020,1060,1100))
            screen(windows,'Лобовое '+('L' if sign>0 else 'R'),(lo,hi,654,1663,61),
                   xs,(825,1090,1360,1530),'front')
        screen(windows,'Маршрутоуказатель',(-1117,1117,1740,1981,47),
               (-1050,-1015,-980,-695,-380,0,380,695,980,1015,1050),(),'route')
        post=Part(end(False))
        post.bar(-13,13,632,1684,-6,-.2,gasket)
        post.bar(-9,9,636,1680,-11,-6,alloy)
        post.bar(-3,3,636,1680,-12,-11,steel)
        post.finish(windows,'Лобовое • центральная планка')

print('NEW',len(added),'parts',sum(len(o.data.polygons) for o in added),'quads',flush=True)

# Keep the original UVs of the five source parts intact. Each new component
# is unwrapped as a separate editable mesh.
import numpy as np
def unwrap(obj):
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    data=obj.data
    for attempt in range(3):
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        if attempt==0:
            bpy.ops.uv.smart_project(angle_limit=radians(55),island_margin=.002,area_weight=.35)
        else:
            bpy.ops.uv.unwrap(method='CONFORMAL',margin=.0012)
        bpy.ops.uv.select_all(action='DESELECT')
        bpy.ops.uv.select_overlap(extend=False)
        bpy.ops.object.mode_set(mode='OBJECT')
        uv=data.uv_layers.active.data
        tris=np.array([[uv[i].uv for i in t.loops] for t in data.loop_triangles])
        area=np.linalg.det(tris[:,1:,:]-tris[:,0:1,:])
        bad={key for f in data.polygons if uv[f.loop_start].select for key in f.edge_keys}
        for t,ar in zip(data.loop_triangles,area):
            if ar<1e-12:bad.update(data.polygons[t.polygon_index].edge_keys)
        if not bad:break
        for e in data.edges:
            if e.key in bad: e.use_seam=True
    assert not bad,(obj.name,len(bad))
    obj.select_set(False)

if '--draft' not in sys.argv:
    bpy.context.view_layer.update()
    assert len(added)==63
    for o in added:
        bm=bmesh.new()
        bm.from_mesh(o.data)
        tree=BVHTree.FromBMesh(bm)
        bm.faces.ensure_lookup_table()
        for i,j in tree.overlap(tree):
            # Adjacent coplanar faces share the entire common edge.
            assert set(bm.faces[i].edges).intersection(bm.faces[j].edges),o.name
        bm.free()
        unwrap(o)
    print('PASS 63 meshes, UV and self-intersection checks',flush=True)

scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
scene.render.engine='CYCLES'
scene.cycles.samples=16
scene.cycles.use_denoising=True
scene.cycles.max_bounces=5
scene.cycles.transparent_max_bounces=16
scene.render.resolution_percentage=100
scene.view_settings.exposure=-.40
scene.world.use_nodes=True
world=scene.world.node_tree
nodes=world.nodes
bg=nodes.get('Background')
bg.inputs[0].default_value=(.47,.56,.71,1)
bg.inputs[1].default_value=.65
# Use a self-contained sky with narrow softbox reflections.
coord=nodes.new('ShaderNodeTexCoord')
coord.location=(-1100,100)
sep=nodes.new('ShaderNodeSeparateXYZ')
sep.location=(-900,100)
world.links.new(coord.outputs['Normal'],sep.inputs[0])
mapr=nodes.new('ShaderNodeMapRange')
mapr.location=(-710,100)
mapr.inputs[1].default_value=-1
world.links.new(sep.outputs[2],mapr.inputs[0])
ramp=nodes.new('ShaderNodeValToRGB')
ramp.location=(-480,100)
world.links.new(mapr.outputs[0],ramp.inputs[0])
world.links.new(ramp.outputs[0],bg.inputs[0])
def band(at,color):
    e=ramp.color_ramp.elements.new(at)
    e.color=(*color,1)
ramp.color_ramp.elements[0].color=(.16,.19,.24,1)
ramp.color_ramp.elements[1].color=(1.34,1.52,1.95,1)
band(.38,(.22,.26,.33))
band(.485,(.36,.41,.5))
band(.51,(.79,.93,1.17))
band(.63,(1.02,1.17,1.44))
band(.76,(1.82,1.88,2.1))
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        sp=area.spaces.active
        sp.shading.type='MATERIAL'
        sp.shading.studio_light='studio.exr'
        sp.shading.studiolight_background_alpha=0
        sp.shading.studiolight_intensity=1.05
        sp.region_3d.view_rotation=Vector((-8,-5.7,1.9)).to_track_quat('Z','Y')
        sp.region_3d.view_distance=16
        sp.overlay.show_stats=False
        sp.overlay.show_extras=False
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active=next(o for o in added if o.name.startswith('D1A • створка'))
if '--draft' not in sys.argv:
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Ikarus-280-Glazed.blend'),compress=True)
    bpy.ops.export_scene.fbx(filepath=str(OUT/'Ikarus-280-Glazed.fbx'),object_types={'MESH'},
         axis_forward='-Z',axis_up='Y',use_mesh_modifiers=True,
         bake_space_transform=True,add_leaf_bones=False,bake_anim=False)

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
    scene.render.filepath=str((Path(bpy.app.tempdir) if '--draft' in sys.argv else OUT)/(title+'.png'))
    bpy.ops.render.render(write_still=True)

if '--draft' in sys.argv:
    scene.cycles.samples=6
    shot('Test',(-.12,-8.07,.99),(-6,-6.8,1.35),6.25,1100,730)
    shot('TestSide',(0,-1.31,.78),(-1,0,0),17.6,1800,390)
    shot('TestBack',(0,5.75,.95),(-5,7,1.6),6.45,1040,680)
else:
    shot('Ikarus-280',(0,-1.31,.78),(-8,-5.7,1.9),16.7,2400,1030)
    shot('Cab',(-.1,-7.98,1.0),(-6,-6.8,1.25),6.25,1660,1120)
    shot('Rear',(0,-1.31,.78),(8,5.7,1.95),16.7,2180,950)
    shot('Doors',(0,-1.31,.78),(-1,0,0),17.45,2630,540)
    shot('Driver',(0,-1.31,.78),(1,0,0),17.45,2630,540)
