"""Running gear and glazing for the accepted UAZ panel stage. Coordinates in mm."""
import bpy,bmesh,sys,json
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree
from pathlib import Path
from math import *
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Wheels'
out.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(out.parent/'Panels/UAZ-31512-UM_Panels_v1.blend'))
sc=bpy.context.scene
sc.frame_set(1)
panels={o.get('Panel','Body'):o for o in sc.objects}
col=bpy.data.collections.new('Wheels')
sc.collection.children.link(col)
def mat(name,color,rough=.52,metal=0):
    m=bpy.data.materials.new(name)
    m.diffuse_color=(*color,1)
    m.metallic=metal
    m.roughness=rough
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=m.diffuse_color
    p.inputs['Roughness'].default_value=rough
    p.inputs['Metallic'].default_value=metal
    return m
tyre=mat('Шина • Я-245',(.025,.027,.029),.71)
tread=mat('Протектор',(.033,.035,.038),.76)
steel=mat('Штампованный диск',(.147,.157,.165),.4,.62)
iron=mat('Воронёная сталь',(.053,.06,.066),.46,.63)
nuts=mat('Крепёж колёс',(.26,.26,.24),.32,.72)
liner=mat('Ниши кузова',(.035,.044,.05),.66)
gasket=mat('Резина уплотнителей',(.016,.020,.023),.63)
glass=mat('Триплекс • дымчатое',(.12,.22,.27),.12)
glass.diffuse_color=(.12,.22,.27,.25)
glass.surface_render_method='BLENDED'
nodes=glass.node_tree.nodes; links=glass.node_tree.links
bs=nodes.get('Principled BSDF')
tr=nodes.new('ShaderNodeBsdfTransparent')
tr.inputs[0].default_value=(.895,.952,.968,1)
mix=nodes.new('ShaderNodeMixShader')
mix.inputs[0].default_value=.092
bs.inputs['Metallic'].default_value=.72
links.new(tr.outputs[0],mix.inputs[1]); links.new(bs.outputs[0],mix.inputs[2])
links.new(mix.outputs[0],nodes.get('Material Output').inputs[0])
class G:
    def __init__(self,m):
        self.v=[];self.f=[];self.m=m;self.ms=[]
    def add(self,p):
        self.v.append(V(p))
        return len(self.v)-1
    def line(self,pts):return [self.add(p) for p in pts]
    def q(self,*idx):
        assert len(set(idx))==4
        self.f.append(idx);self.ms.append(self.m)
    def band(self,a,b,cycle=True):
        assert len(a)==len(b)
        for i in range(0 if cycle else 1,len(a)):
            self.q(a[i-1],a[i],b[i],b[i-1])
    def cap(self,ids,w=None):
        n=len(ids)
        if n==6:self.q(*ids[:4]);self.q(ids[3],ids[4],ids[5],ids[0]);return
        if w is None:w=n//4
        h=n//2-w
        assert h>=1 and w>=1 and n==2*(w+h)
        a=ids[:w+1];b=ids[w:w+h+1];c=ids[w+h:2*w+h+1][::-1];d=([ids[0]]+ids[:2*w+h-1:-1])
        prev=a
        for j in range(1,h):
            v=j/h
            line=[d[j]]
            for i in range(1,w):
                u=i/w
                p=self.v[a[i]].lerp(self.v[c[i]],v)+self.v[d[j]].lerp(self.v[b[j]],u)
                p-=self.v[a[0]].lerp(self.v[a[-1]],u).lerp(self.v[c[0]].lerp(self.v[c[-1]],u),v)
                line.append(self.add(p))
            line.append(b[j]); self.band(prev,line,False);prev=line
        self.band(prev,c,False)
    def loft(self,paths,loop=False):
        rows=[self.line(row) for row in paths]
        for a,b in zip(rows,rows[1:]):self.band(a,b)
        if loop:self.band(rows[-1],rows[0])
        else:self.cap(rows[0]);self.cap(rows[-1])
    def rod(self,a,b,r,n=6,m=None,r2=None):
        if m:self.m=m
        z=(V(b)-V(a)).normalized()
        u=z.orthogonal().normalized();v=z.cross(u)
        self.loft([[V(p)+(u*cos(t*tau/n)+v*sin(t*tau/n))*radius for t in range(n)] for p,radius in [(a,r),(b,r2 or r)]])
    def prism(self,a,b,w,h,m=None,direction=None):
        if m:self.m=m
        z=(V(b)-V(a)).normalized()
        u=z.cross(V(direction or (1,0,0))).normalized()
        v=z.cross(u)
        self.loft([[V(p)+u*(w*i/2)+v*(h*j/2) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]] for p in [a,b]])
    def finish(self,name,origin=(0,0,0),parent=None,smooth=38):
        origin=V(origin)
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata([(p-origin)*.001 for p in self.v],[],self.f)
        mesh.update()
        for m in dict.fromkeys(self.ms):mesh.materials.append(m)
        for f,m in zip(mesh.polygons,self.ms):f.material_index=mesh.materials.find(m.name)
        assert not mesh.validate(),name
        bm=bmesh.new();bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.normal_update()
        for f in bm.faces:f.smooth=True
        for e in bm.edges:
            assert e.is_manifold,(name,e.index)
            e.smooth=e.calc_face_angle()<radians(smooth) and e.link_faces[0].material_index==e.link_faces[1].material_index
        bm.to_mesh(mesh);bm.free()
        o=bpy.data.objects.new(name,mesh);col.objects.link(o)
        o.location=origin*.001
        if parent:
            o.parent=panels[parent]
            o.location-=o.parent.location
        o.color=mesh.materials[0].diffuse_color
        o['UAZ part']='Wheels'
        o.show_wire=False
        return o

# Wheel in local axle/radial coordinates. Shared topology between rim and tyre.
def wheel(key,centre):
    g=G(tyre)
    sign=1 if key[-1]=='L' else -1
    spare=key=='Spare'
    def at(x,r,a):
        y,z=r*sin(a),r*cos(a)
        return V(centre)+(V((y,x,z)) if spare else V((sign*x,y,z)))
    n=32
    def circle(x,r):return g.line([at(x,r,i*tau/n) for i in range(n)])
    def span(line,profile):
        for x,r in profile:
            nxt=circle(x,r);g.band(line,nxt);line=nxt
        return line
    tire_in=circle(-87,203)
    # 32-station sidewalls fan into 32 alternating lug / groove pairs.
    # Each lug is part of the tyre skin, without hidden faces underneath.
    tire_out=circle(87,203)
    inner=span(tire_in,[(-107.5,265)])
    outer=span(tire_out,[(88,214),(95,218),(104,240),(107.5,265)])
    crown=[]
    for side,bead in [(-1,inner),(1,outer)]:
        def dense(x,r,delta,half=.36):
            return g.line([at(side*x,r,(j+delta+offset)*tau/n) for j in range(n) for offset in (-half,half)])
        # Transition on the mostly flat wall below the shoulder.
        base=dense(104,324,.31,.31)
        for j in range(0,n,2):
            a,b,c=(bead[i%n] for i in [j,j+1,j+2])
            h,i,k,l,m=(base[t%(2*n)] for t in range(2*j,2*j+5))
            g.q(a,b,i,h);g.q(b,c,m,l);g.q(b,l,k,i)
        lower=[dense(x,r,delta) for x,r,delta in [(93,352,.19),(69,370,.12),(5,372,-.14)]]
        g.band(base,lower[0])
        crown.append(lower[-1])
        upper=[dense(x,r,delta,.324) for x,r,delta in [(97,359,.19),(69,382,.12),(5,384,-.14)]]
        for j in range(0,2*n,2):
            k=(j-1)%(2*n)
            for a,b in zip(lower,lower[1:]):g.q(a[k],a[j],b[j],b[k])
            g.m=tread
            for a,b in zip(upper,upper[1:]):g.q(a[j],a[j+1],b[j+1],b[j])
            g.band([row[j] for row in lower]+[row[j+1] for row in lower[::-1]],
                   [row[j] for row in upper]+[row[j+1] for row in upper[::-1]])
            g.m=tyre
    g.band(*crown)
    g.m=steel
    front=span(tire_out,[(93,201),(92,191),(79,184),(54,178)])
    back=span(tire_in,[(-85,190),(39,178)])
    centre_outer=circle(69,108)
    centre_inner=circle(54,108)
    hub_lip=span(centre_outer,[(83,95),(83,52)])
    hub_in=span(centre_inner,[(67,90),(67,52)])
    g.band(hub_lip,hub_in)
    # Eight actual holes in the pressed wheel, wrapped quad for quad.
    for j in range(8):
        openings=[]
        for outer,inner,depth in [(front,centre_outer,61),(back,centre_inner,46)]:
            k=4*j
            rim=[outer[a%n] for a in range(k,k+5)]+[inner[a%n] for a in range(k+4,k-1,-1)]
            opening=[]
            for i in range(10):
                a=tau*(i-2)/10
                opening.append(g.add(at(depth-5*cos(a),143+21*cos(a),(k+2)*tau/n+.206*sin(a))))
            g.band(rim,opening)
            openings.append(opening)
        g.m=iron;g.band(*openings);g.m=steel
    if not spare:
        g.m=iron
        n=16
        start=circle(-48,48);g.cap(start)
        end=span(start,[(87,48),(94,45),(97,37),(127 if key[0]=='F' else 111,36)])
        g.m=steel;end=span(end,[(132 if key[0]=='F' else 116,31)])
        g.cap(end)
        for j in range(5):
            a=tau*j/5
            g.rod(at(83.4,74,a),at(104,74,a),13,6,nuts,11)
    return g.finish('Wheel_'+key,centre,None,35)

for side,s in [('L',1),('R',-1)]:
    wheel('F'+side,(722.5*s,-1190,380))
    wheel('R'+side,(722.5*s,1190,380))
wheel('Spare',(0,519,945))

def offset(poly,amount):
    out=[]
    for i,p in enumerate(poly):
        a=(p-poly[i-1]).normalized();b=(poly[(i+1)%len(poly)]-p).normalized()
        out.append(p+V((-a.y-b.y,a.x+b.x))*(amount/(1+a.dot(b))))
    return out

# Step the gasket from the opening towards the glass, preserving its actual rake.
def window(name,poly,project,parent,w):
    g=G(gasket)
    contour=lambda d,l:[project(p.x,p.y,l) for p in offset(poly,d)]
    g.loft([contour(d,l) for d,l in [(.8,-.4),(4,4),(12,4),(17,-1),(17,-21),(2,-21)]],True)
    origin=sum(contour(0,0),V())/len(poly)
    g.finish('Уплотнитель '+name,origin,parent,49)
    g=G(glass)
    a=g.line(contour(17.25,-8));b=g.line(contour(17.25,-13))
    g.cap(a,w);g.cap(b,w);g.band(a,b)
    o=g.finish('Стекло '+name,origin,parent)
    o['Glazing']=True
    o.show_transparent=True
    return o

for key in ['FL','FR','RL','RR','Tail']:
    o=panels[key]
    n=len(o.data.vertices)//2
    border=[o.matrix_world@v.co*1000 for v in o.data.vertices[n-22:n]]
    border=border[:11]+border[11:18][::-1]+border[18:][::-1]
    if key=='Tail':
        poly=[V((v.x,v.z)) for v in border]
        def rear(x,z,l=0):
            return V((x,1826+6-4*(x/413)**2-(z-1242)*.045+l,z))
        window(key,poly,rear,key,6)
        g=G(iron)
        for z in [1417,1505,1593]:g.rod(rear(-286,z,-43),rear(286,z,-43),5.5)
        for x in [-278,278]:g.prism(rear(x,1387,-34),rear(x,1623,-34),7,17)
        g.finish('Решётка '+key,rear(0,1505),key)
    else:
        s=1 if key[-1]=='L' else -1
        poly=[V((v.y,v.z)) for v in border]
        def side(y,z,l=0):
            return V((s*(826-(z-1242)*.1195+l),y,z))
        window(key,poly,side,key,6)
        g=G(iron)
        if key[0]=='F':
            g.prism(side(-245,1318,-2),side(-245,1730,-2),10,18,gasket,(0,1,0))
            g.prism(side(-245,1324,5),side(-245,1724,5),3,9,steel,(0,1,0))
            g.finish('Стойка форточки '+key,side(-245,1505),key)
        else:
            for j in range(9):
                y=335+j*61
                ztop=min(1761,1757-max(0,y-706)*2.34)
                g.rod(side(y,1285,-36),side(y,ztop,-36),5)
            g.prism(side(282,1500,-46),side(822,1500,-46),5.5,16,direction=(0,0,1))
            for z,start,end in [(1289,302,857),(1759,302,706)]:
                g.prism(side(start,z,-27),side(end,z,-27),4,15,direction=(0,0,1))
            g.finish('Решётка '+key,side(511,1505),key)

def wind(x,z,l=0):
    return V((x,-624+(z-1301)*192/451-13.7*(1-(x/703)**2)-l,z))
# Rounded gasket corners bridge the four corners of the stamped surround.
base=[(-713,1310),(-689,1303),(-519,1304),(-346,1306),(-173,1307),(0,1308),(173,1307),(346,1306),(519,1304),(689,1303),(713,1310)]
top=[(666,1745),(639,1751),(480,1753),(320,1754),(160,1756),(0,1757),(-160,1756),(-320,1754),(-480,1753),(-639,1751),(-666,1745)]
path=base+[(716,1336),(706,1451),(690,1602),(676,1722)]+top+[(-676,1722),(-690,1602),(-706,1451),(-716,1336)]
window('лобовое',list(map(V,path)),wind,None,10)
g=G(gasket)
g.prism(wind(0,1325,-1),wind(0,1740,-1),11,18)
g.finish('Стойка лобовой рамы',wind(0,1520))
for i,x in enumerate([354,-330]):
    g=G(iron)
    pivot=wind(x,1773,0)
    g.rod(wind(x,1773,10),wind(x,1773,31),13,8,steel)
    g.prism(wind(x,1773,38),wind(x-151,1535,38),8,12,iron)
    g.prism(wind(x-151,1535,29),wind(x-153,1532,21),12,13,iron)
    g.prism(wind(x-267,1359,1),wind(x-50,1693,1),9,7,gasket)
    g.prism(wind(x-240,1400,12),wind(x-76,1653,12),8,9,iron)
    wiper=g.finish('Wiper_'+('L' if i==0 else 'R'),pivot)
    axis=V((0,-.920,.392)).normalized()
    orient=V((0,0,1)).rotation_difference(axis)
    wiper.data.transform(orient.inverted().to_matrix().to_4x4())
    wiper.rotation_euler=orient.to_euler()
    wiper['Axis']='Z'
    wiper['World axis']=list(axis)

def tyre_bay(front,s):
    contour=([(-1630,615),(-1580,710),(-1526,793),(-1485,829),(-1452,843),(-1280,849),(-1106,849),(-960,845),(-926,835),(-904,817),(-866,760),(-790,636),(-715,517),(-690,470)] if front else
             [(697,470),(724,518),(804,650),(883,781),(907,818),(932,838),(985,845),(1189,849),(1391,848),(1472,829),(1505,792),(1565,677),(1587,630),(1608,582)])
    # Uniform sheet thickness along the arch. The return sits behind the rolled lip.
    g=G(liner)
    inner=offset(list(map(V,contour)),5)
    inner[0]=V((contour[0][0]-5,contour[0][1]+2))
    inner[-1]=V((contour[-1][0]+5,contour[-1][1]+2))
    width=419 if front else 560
    g.loft([[(s*width,y,z),(s*848,y,z),(s*848,Y,Z),(s*width,Y,Z)] for (y,z),(Y,Z) in zip(contour,inner)])
    g.loft([[(s*x,y,h) for x,h in [(width-5,465),(width-.23,465),(width-.23,z),(width-5,z)]] for y,z in contour])
    at=-1190 if front else 1190
    g.finish('Подкрылок '+('F' if front else 'R')+('L' if s>0 else 'R'),(s*702,at,733))
    g=G(gasket)
    y=-684 if front else 1629
    z=468 if front else 584
    g.loft([[(s*x,t+b,h) for x,b in [(583,0),(859,0),(859,10),(583,10)]] for t,h in [(y,z),(y+5,z-65),(y+45,156)]])
    g.finish('Брызговик '+('F' if front else 'R')+('L' if s>0 else 'R'),(s*720,y,z))
for axle,y in [('F',-1190),('R',1190)]:
    g=G(iron)
    for s in (-1,1):
        tyre_bay(axle=='F',s)
        g.rod((s*130,y,380),(s*638,y,380),46,10)
        g.rod((s*640,y,380),(s*670,y,380),119,12)
    g.loft([[(x,y+cos(i*tau/12)*r,380+sin(i*tau/12)*r) for i in range(12)] for x,r in [(-127,60),(-87,131),(-35,160),(35,160),(87,131),(127,60)]])
    g.finish('Мост '+axle,(0,y,380))
g=G(iron)
g.loft([[(515+r*cos(a*tau/12),y,z+r*sin(a*tau/12)) for a in range(12)] for y,z,r in [(1435,462,26),(1590,410,26),(1838,345,26),(1838,345,21),(1590,410,21),(1435,462,21)]],True)
g.finish('Выпуск • хвостовик',(515,1590,410))
for s in [-1,1]:
    g=G(iron)
    sections=[(-1672,527),(-1394,502),(-1000,502),(-719,417),(629,417),(940,502),(1456,502),(1792,484)]
    g.loft([[(s*x,y,z+d) for x,d in [(335,-59),(405,-59),(405,59),(335,59)]] for y,z in sections])
    for y in [-1190,1190]:
        g.loft([[(s*x,y+t,z+d) for x,d in [(341,-9),(399,-9),(399,9),(341,9)]] for t,z in [(-392,360),(-235,338),(0,323),(235,338),(392,360)]])
        for t in [-392,392]:
            k=y+t
            height=next(z0+(z1-z0)*(k-ya)/(yb-ya)-59 for (ya,z0),(yb,z1) in zip(sections,sections[1:]) if ya<=k<=yb)
            g.prism((s*370,k,369.25),(s*370,k,height-4),22,55)
    g.finish('Лонжерон и рессоры '+('L' if s>0 else 'R'),(370*s,0,430))
sc.frame_set(1)
bpy.context.view_layer.update()
if '--test' in sys.argv:
    exec(Path(__file__).with_name('wheels_audit.py').read_text())
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Wheels.blend'),compress=True)
if '--preview' in sys.argv:
    sc.render.engine='BLENDER_WORKBENCH'
    sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.075,.095,.135)
    sc.view_settings.view_transform='Standard'
    sh=sc.display.shading;sh.light='STUDIO';sh.studio_light='paint.sl';sh.color_type='MATERIAL'
    sh.show_cavity=True;sh.cavity_type='BOTH';sh.show_object_outline=True;sh.show_specular_highlight=True;sh.background_type='WORLD'
    sc.render.resolution_percentage=100
    cam=bpy.data.cameras.new('Review')
    cam.type='ORTHO'
    camera=bpy.data.objects.new('Review',cam)
    sc.collection.objects.link(camera)
    sc.camera=camera
    for o in col.objects:
        if o.get('Glazing'):o.hide_render=True
    def render(name,d,scale,focus=(0,.03,1.08),size=(1200,820),frame=1):
        sc.frame_set(frame)
        sc.render.resolution_x,sc.render.resolution_y=size
        cam.ortho_scale=scale
        camera.location=V(focus)+V(d).normalized()*10
        camera.rotation_euler=V(d).to_track_quat('Z','Y').to_euler()
        sc.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)
    render('Solid',(7,-5,2.4),4.82)
    render('Wheel',(8,-3,2),1.27,(.72,-1.19,.42))
    render('Rear',(-7,6,2.1),4.9)
    render('Window',(8,-2,2),1.82,(.78,.26,1.53))
    render('Open',(-7,6,3),5.95,frame=81)
