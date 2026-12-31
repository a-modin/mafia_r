"""Outer fittings for the 31512-UM. Millimetre stations, no live modifiers on the fittings."""
import bpy,bmesh,numpy as np,sys
from pathlib import Path
from math import *
from mathutils import Vector as V,Matrix
root=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512'
out=root/'Exterior'
out.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(root/'Panels/UAZ-31512-UM_Panels_v1.blend'))
sc=bpy.context.scene
sc.name='УАЗ-31512-УМ • Наружные детали'
sc.frame_set(1)
orig={o.get('Panel','Body'):o for o in sc.objects}
col=bpy.data.collections.new('Exterior')
sc.collection.children.link(col)
groups={}
def group(name):
    global active
    if name not in groups:
        groups[name]=bpy.data.collections.new(name)
        col.children.link(groups[name])
    active=groups[name]
def material(label,color,metal=0,rough=.42,pattern=None):
    m=bpy.data.materials.new(label)
    m.diffuse_color=(*color,1)
    m.metallic=metal
    m.roughness=rough
    m.use_nodes=True
    nodes=m.node_tree.nodes
    bs=nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=m.diffuse_color
    bs.inputs['Roughness'].default_value=rough
    bs.inputs['Metallic'].default_value=metal
    if pattern:
        # A small packed tile keeps the lens prisms and expanded metal off the mesh.
        w=512
        y,x=np.mgrid[0:w,0:w]/w
        if pattern=='grille':
            f=np.minimum(abs(np.sin(8*pi*(x+y))),abs(np.sin(8*pi*(x-y))))
            v=.17+.97*np.clip((.46-f)*4,0,1)
        elif pattern=='clear':
            a=np.cos(2*pi*(18*x+np.floor(y*6)*.25))
            v=.69+.16*a+.12*np.sin(2*pi*y*6)+.14*np.clip(a,0,1)**4
            v+=.2*np.cos(6*pi*((x-.5)**2+(y-.5)**2))
        else:
            v=.78+.15*np.sin(2*pi*x*15)+.15*np.cos(2*pi*y*21)
        px=np.ones((w,w,4),dtype='f')
        for i,c in enumerate(color):px[:,:,i]=np.clip(v*c,0,1)**(1/2.2)
        im=bpy.data.images.new(label+' • tile',width=w,height=w)
        im.pixels.foreach_set(px.ravel())
        im.pack()
        t=nodes.new('ShaderNodeTexImage')
        t.image=im
        t.location=(-590,260)
        nodes.active=t
        m.node_tree.links.new(t.outputs[0],bs.inputs['Base Color'])
        bump=nodes.new('ShaderNodeBump')
        bump.location=(-300,-80)
        bump.inputs['Strength'].default_value=.23
        bump.inputs['Distance'].default_value=.0007
        m.node_tree.links.new(t.outputs[0],bump.inputs['Height'])
        m.node_tree.links.new(bump.outputs[0],bs.inputs['Normal'])
    return m
paint=orig['Body'].data.materials[0]
steel=material('УМ | Графит',(.047,.06,.073),.54,.38)
rubber=material('УМ | Резина',(.013,.018,.023),.03,.58)
shadow=material('УМ | Тень',(.005,.007,.009),.01,.8)
gridmat=material('УМ | Просечка',(.071,.081,.094),.5,.4,'grille')
zinc=material('УМ | Цинк',(.365,.399,.402),.79,.32)
chrome=material('УМ | Отражатель',(.65,.713,.735),.81,.16)
mirror=material('УМ | Зеркало',(.465,.616,.715),.96,.07)
bulb=material('УМ | Лампа',(.98,.88,.62),.1,.19)
lens=material('УМ | Фара',(.74,.816,.814),.27,.15,'clear')
amber=material('УМ | Поворот',(.996,.256,.013),.18,.19,'amber')
red=material('УМ | Стоп',(.73,.016,.009),.2,.22,'red')
blue=material('УМ | Синий колпак',(.014,.093,.82),.24,.15,'blue')
ivory=material('УМ | Светлый пластик',(.81,.825,.774),.15,.22,'white')

def circ(r,n=12):
    return [(r*cos(i*tau/n-3*pi/4),r*sin(i*tau/n-3*pi/4)) for i in range(n)]
def rr(w,h,r):
    a=w/2-r;b=h/2-r
    assert min(a,b)>.01,(w,h,r)
    q=[]
    for i,(x,y) in enumerate([(a,-b),(a,b),(-a,b),(-a,-b)]):
        for j in range(3):
            ang=pi*((i-1)/2+j/4)
            q.append((x+r*cos(ang),y+r*sin(ang)))
    return q[-2:]+q[:-2]
def rect(w,h):return [(x*w/2,y*h/2) for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]]
def planar(seq,axis,pos):
    return [V((u,pos,v) if axis=='Y' else (pos,u,v) if axis=='X' else (u,v,pos)) for u,v in seq]
def layer(xyz,axis,pattern):
    return [V(xyz)+p for p in planar(pattern,axis,0)]
def cap(g,ring):
    # Coons patch bounded by four equal arcs. Never triangulate a fan into a pole.
    n=len(ring)//4
    assert n*4==len(ring)
    p=lambda i:V(ring[i%len(ring)])
    prev=None
    for j in range(n+1):
        t=j/n
        row=[]
        for i in range(n+1):
            u=i/n
            a=p(i).lerp(p(3*n-i),t)
            b=p(4*n-j).lerp(p(n+j),u)
            c=p(0).lerp(p(n),u).lerp(p(3*n).lerp(p(2*n),u),t)
            row.append(p(i) if j==0 else p(3*n-i) if j==n else p(-j) if i==0 else p(n+j) if i==n else a+b-c)
        if prev:g.strip(prev,row,False)
        prev=row
class Mesh:
    def __init__(self):
        self.v=[];self.f=[];self.lookup={}
    def pt(self,p):
        key=tuple(round(x,2) for x in p)
        if key not in self.lookup:
            self.lookup[key]=len(self.v);self.v.append(V(key))
        return self.lookup[key]
    def face(self,*ps):
        ids=[self.pt(p) for p in ps]
        assert len(set(ids))==4,(ps,ids)
        self.f.append(ids)
    def strip(self,a,b,wrap=True):
        assert len(a)==len(b),(len(a),len(b))
        for i in range(len(a)-int(not wrap)):
            j=(i+1)%len(a)
            self.face(a[i],a[j],b[j],b[i])
    def loft(self,rows,loop=False):
        for a,b in zip(rows,rows[1:]):self.strip(a,b)
        if loop:self.strip(rows[-1],rows[0])
        else:cap(self,rows[0]);cap(self,rows[-1])
    def make(self,name,mat,parent='',cut=38,uv='Y',role='',pivot=None):
        m=bpy.data.meshes.new(name)
        cen=V(pivot) if pivot else sum(self.v,V())/len(self.v)
        m.from_pydata([(p-cen)*.001 for p in self.v],[],self.f)
        m.update()
        assert not m.validate(),name
        bm=bmesh.new();bm.from_mesh(m)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        if bm.calc_volume(signed=True)<0:bmesh.ops.reverse_faces(bm,faces=list(bm.faces))
        bm.normal_update()
        for e in bm.edges:
            assert e.is_manifold,(name,e.index)
            e.smooth=e.calc_face_angle()<radians(cut)
        for f in bm.faces:f.smooth=True
        bm.to_mesh(m);bm.free()
        o=bpy.data.objects.new(name,m)
        active.objects.link(o)
        m.materials.append(mat)
        o.location=cen*.001
        if parent:
            o.parent=orig[parent]
            o.matrix_parent_inverse=o.parent.matrix_world.inverted()
        if role:o['Function']=role
        o.color=mat.diffuse_color
        if mat in (gridmat,lens,amber,red,ivory,blue):
            uvmap=m.uv_layers.new(name='Optics')
            a,b={'X':(1,2),'Y':(0,2),'Z':(0,1)}[uv]
            for i,l in enumerate(m.loops):
                p=m.vertices[l.vertex_index].co
                u,v=p[a],p[b]
                if mat==blue:u=atan2(p.y,p.x)/tau;v=p.z/.17
                else:
                    d=.11 if mat==gridmat else .186 if mat==lens else .095
                    u/=d;v/=d
                uvmap.data[i].uv=(u+.5,v+.5)
        return o

def solid(name,rows,mat,parent='',loop=False,**kw):
    g=Mesh();g.loft(rows,loop)
    return g.make(name,mat,parent,**kw)
def section(name,axis,center,sections,mat,parent='',loop=False,**kw):
    return solid(name,[[V(center)+p for p in planar(q,axis,d)] for d,q in sections],mat,parent,loop,**kw)
def box(name,cen,dims,mat,parent='',axis='Y',r=0,**kw):
    a,b,c=dims
    u,v,d={'Y':(a,c,b),'X':(b,c,a),'Z':(a,b,c)}[axis]
    shape=rr(u,v,r) if r else rect(u,v)
    if r and (min(u,v)<=86 or "Буфер" in name):
        a,b=u/2,v/2
        k=min(r*.67,a*.49,b*.49)
        shape=[(-a,-b+k),(-a+k,-b),(a-k,-b),(a,-b+k),(a,b-k),(a-k,b),(-a+k,b),(-a,b-k)]
    return section(name,axis,cen,[(-d/2,shape),(d/2,shape)],mat,parent,**kw)
def rod(name,p,q,r,mat,parent='',n=8,**kw):
    axis=V(q)-V(p)
    rot=axis.to_track_quat('Z','Y')
    shape=[rot@p for p in planar(circ(r,n),'Z',0)]
    return solid(name,[[V(c)+s for s in shape] for c in (p,q)],mat,parent,cut=56,**kw)
def lathe(name,axis,cen,profile,mat,n=12,parent='',loop=False,**kw):
    return section(name,axis,cen,[(d,circ(r,n)) for d,r in profile],mat,parent,loop,**kw)

group('01  •  Облицовка и бампер')
def contour(a,b,n,h,r):
    # Four corner bisectors, then tangent points and straight runs.
    q=[]
    for i,k in enumerate([n,4,n,4]):
        x,y=[(-a+r,-b+r),(a-r,-b+r),(a-r,b-r),(-a+r,b-r)][i]
        X,Y=[(a-r,-b+r),(a-r,b-r),(-a+r,b-r),(-a+r,-b+r)][i]
        ang=-3*pi/4+i*pi/2
        q.append((x+r*cos(ang),y+r*sin(ang)))
        for j in range(k-1):
            t=j/(k-2)
            q.append((x+(X-x)*t+r*cos(ang+pi/4),y+(Y-y)*t+r*sin(ang+pi/4)))
    return q
g=Mesh()
def grille_patch(x0,x1,z0,z1,n,w,h,r,zc):
    xc=(x0+x1)/2
    xs=[x0+(x1-x0)*j/n for j in range(n+1)]
    zs=[z0+(z1-z0)*j/4 for j in range(5)]
    def outer(y):
        return [V((x,y,z)) for x,z in ([(x,z0) for x in xs[:-1]]+[(x1,z) for z in zs[:-1]]+[(x,z1) for x in xs[:0:-1]]+[(x0,z) for z in zs[:0:-1]])]
    def inner(d,y):
        return [V((xc+x,y,zc+z)) for x,z in contour(w/2+d,h/2+d,n,h,r+d)]
    prev=outer(-1757)
    for row in [inner(7,-1757),inner(0,-1751),inner(-1,-1734)]:
        g.strip(prev,row);prev=row
    for j in range(4):
        g.strip([(x,-1726,zs[j]) for x in xs],[(x,-1726,zs[j+1]) for x in xs],False)
for x in [-450,-150,150]:grille_patch(x,x+300,629,759,4,247,57,24,709)
grille_patch(-450,450,759,896,12,845,102,47,828)
grille_patch(-450,450,896,1057,12,821,116,53,975)
def outerline(x,i,y):
    # Pressed headlamp lands roll down directly under the bonnet edge.
    h=[1057,1048,1027,1010,974,958][i]
    zs=[629+130*j/4 for j in range(4)]+[759+137*j/4 for j in range(4)]+[896+(h-896)*j/4 for j in range(5)]
    return [V((x,y,z)) for z in zs]
for s in (-1,1):
    for y in (-1757,-1726):
        lines=[outerline(s*x,i,y) for i,x in enumerate([450,548,613,656,677,698])]
        for a,b in zip(lines,lines[1:]):g.strip(a,b,False)
# Cap just the exterior perimeter, leave a recessed return around every opening.
from collections import Counter
edges=Counter(tuple(sorted((a,b))) for f in g.f for a,b in zip(f,f[1:]+f[:1]))
# Inset backs of the vents terminate in the same shell; the screen sits on top.
for e,c in edges.items():
    if c!=1:continue
    a,b=[g.v[i] for i in e]
    if abs(a.y+1757)<.1:g.face(a,b,b+V((0,31,0)),a+V((0,31,0)))
# Fill recessed backings with transversals, separate material by face.
for x0,x1,z,n,w,h,r in [(-450,-150,709,4,247,57,24),(-150,150,709,4,247,57,24),(150,450,709,4,247,57,24),(-450,450,828,12,845,102,47),(-450,450,975,12,821,116,53)]:
    q=[V(((x0+x1)/2+x,-1734,z+v)) for x,v in contour(w/2-1,h/2-1,n,h,r-1)]
    # Rectangular transfinite patch for a non-square ring.
    last=None
    for j in range(5):
        row=[]
        for i in range(n+1):
            u=i/n;t=j/4
            row.append(q[i].lerp(q[2*n+4-i],t)+q[-j].lerp(q[n+j],u)-q[0].lerp(q[n],u).lerp(q[n+4+n].lerp(q[n+4],u),t))
        if last:g.strip(last,row,False)
        last=row
mask=g.make('Облицовка • пять проёмов',paint)
mask.data.materials.append(gridmat)
uv=mask.data.uv_layers.new(name='Screen')
for f in mask.data.polygons:
    if all(abs((mask.data.vertices[i].co.y+mask.location.y)*1000+1734)<.02 for i in f.vertices):f.material_index=1
for i,l in enumerate(mask.data.loops):
    p=mask.data.vertices[l.vertex_index].co
    uv.data[i].uv=(p.x/.118,p.z/.118)
# One continuous folded channel. Truncate the corners in plan.
def beam(x0,x1,y,z,w,h,mat,name):
    rows=[]
    for x,inset in [(x0,11),(x0+19,0),(x1-19,0),(x1,11)]:
        a=w/2-inset;b=h/2-inset;d=8
        shape=[(-a,-b+d),(-a+d,-b),(a-d,-b),(a,-b+d),(a,b-d),(a-d,b),(-a+d,b),(-a,b-d)]
        rows.append([V((x,y+u,z+v)) for u,v in shape])
    return solid(name,rows,mat,cut=34)
beam(-889,889,-1807,573,112,135,steel,'Бампер • передний')
for s in [-1,1]:
    box('Кронштейн лонжерона',(s*403,-1710,571),(78,115,89),steel)
    box('Буфер',(s*403,-1827,565),(61,94,205),steel,axis='X',r=20)
    for z in [516,613]:rod('Болт буфера',(s*403,-1874,z),(s*403,-1881,z),11,zinc,n=8)
    box('Крепление троса',(s*403,-1774,655),(43,91,23),steel,axis='X',r=8)
box('Площадка номера • передняя',(0,-1867,574),(542,8,121),rubber,r=9)
# Winged circular badge, set in front of top recess.
lathe('Эмблема • кольцо','Y',(0,-1764,976),[(-4,30),(-4,24),(4,24),(4,30)],zinc,16,loop=True)
for s in [-1,1]:
    solid('Эмблема • крыло',[layer((s*x,-1764,z),'X',rect(5,h)) for x,z,h in [(0,973,13),(37,985,11),(115,1015,3)]],chrome)

group('02  •  Передняя оптика')
for s,side in [(1,'L'),(-1,'R')]:
    p=(s*568,-1757,925)
    def lamp(label,profile,mat,n=16,**kw):
        return lathe(label+' • '+side,'Y',p,profile,mat,n,**kw)
    lamp('Фара • корпус',[(0,107),(-9,113),(-32,110),(-32,99),(-6,96),(-6,59)],rubber,16)
    lamp('Фара • обод',[(-30,110),(-43,109),(-49,104),(-49,94),(-35,94),(-30,99)],steel,16,loop=True)
    lamp('Фара • кант',[(-40,93.8),(-48,93.8),(-50,90),(-40,90)],chrome,16,loop=True)
    lamp('Фара • рефлектор',[(-7,48),(-10,72),(-35,96),(-39,91),(-19,61),(-14,28)],chrome,16)
    lamp('Фара • патрон',[(-14,22),(-24,18)],steel,8)
    lamp('Фара • лампа',[(-24,13),(-34,13),(-40,8)],bulb,8)
    lamp('Фара • рассеиватель',[(-43,88),(-50,89),(-59,64),(-63,34)],lens,16,role='Lens')
    p=(s*595,-1757,726)
    lamp('Подфарник • корпус',[(0,62),(-14,65),(-36,61),(-36,54),(-9,54)],rubber)
    lamp('Подфарник • кольцо',[(-34,61),(-41,59),(-41,53),(-34,53)],zinc,loop=True)
    lamp('Подфарник • отражатель',[(-10,37),(-30,52),(-33,49),(-17,29)],chrome,12)
    for d,material_,label in [(1,amber,'Поворот'),(-1,ivory,'Габарит')]:
        rod('Подфарник • лампа',(p[0],-1774,726+d*21),(p[0],-1789,726+d*21),9,bulb)
        halves=[]
        for y,r in [(-35,51),(-44,51),(-53,42)]:
            q=[(r*cos(t*pi/6),d*(2+(r-2)*sin(t*pi/6))) for t in range(7)]+[(0,d*2)]
            halves.append(layer((p[0],p[1]+y,p[2]),'Y',q))
        solid(label+' • '+side,halves,material_,role='Lens')
    box('Разделитель подфарника',(p[0],-1791,726),(103,34,3),steel)
group('03  •  Ступень и кормовые фонари')
for s,side in [(1,'L'),(-1,'R')]:
    beam(min(s*470,s*872),max(s*470,s*872),1851,524,105,143,steel,'Бампер • '+side)
    box('Опора бампера',(s*566,1756,517),(126,106,82),steel)
    for x in [516,804]:rod('Болт кормы',(s*x,1903,526),(s*x,1910,526),11,zinc)
    box('Подвес ступени',(s*248,1791,459),(37,47,247),steel)
    box('Ступень • упор',(s*248,1820,351),(37,157,31),steel)
    x=s*728
    p=(x,1826,849)
    def rear(label,rows,mat,**kw):
        return section(label+' • '+side,'Y',p,rows,mat,**kw)
    rear('Фонарь • башмак',[(-40,rr(114,227,22)),(6,rr(123,241,26)),(21,rr(116,234,24))],rubber)
    rear('Фонарь • обод',[(21,rr(115,233,24)),(33,rr(112,228,22)),(33,rr(99,215,16)),(21,rr(99,215,16))],steel,loop=True)
    for idx,(z,h,mat,label) in enumerate([(916,79,amber,'Поворот'),(842,61,red,'Стоп'),(771,71,red,'Габарит')]):
        p=(x,1826,z)
        rear('Фонарь • чаша '+label,[(21,rr(79,h-12,9)),(30,rr(96,h-2,12)),(30,rr(87,h-9,11)),(24,rr(54,h-19,9))],chrome)
        rod('Фонарь • лампа',(x,1850,z),(x,1862,z),11,bulb)
        rear('Фонарь • '+label,[(37,rr(98,h-1,12)),(50,rr(97,h-2,12)),(55,rr(91,h-7,10))],mat,role='Lens')
    for z in [806,877]:
        box('Перегородка',(x,1855,z),(100,16,3),steel)
    p=(x,1826,668)
    lathe('Катафот • гнездо','Y',p,[(-31,44),(15,47),(21,42)],rubber,12)
    lathe('Катафот • '+side,'Y',p,[(21,39),(26,38)],red,12,role='Lens')
box('Ступень • площадка',(0,1830,369),(532,150,28),steel,axis='Z',r=27)
for y in [1786,1828,1870]:box('Ступень • риф',(0,y,385),(454,8,4),zinc)
box('Номерная площадка • сзади',(542,1831,825),(232,13,154),rubber,r=12)
box('Номерной фонарь',(542,1844,930),(127,38,38),steel,axis='Y',r=9)
box('Номерной фонарь • окно',(542,1846,908),(96,26,6),ivory,role='Lens')
group('04  •  Дверная арматура')
for s,side in [(1,'L'),(-1,'R')]:
    for k,y in [('F',-559),('R',241)]:
        code=k+side
        for z,base in [(663,874),(1123,828)]:
            # Hinge barrels straddle the axis. The leaves travel with their respective panel.
            box('Петля • основание '+code,(s*((base+880)/2),y-23,z),(886-base,39,58),paint,axis='X',r=6)
            box('Петля • створка '+code,(s*((base+884)/2),y+25,z),(885-base+6,40,49),paint,code,axis='X',r=6)
            rod('Ось петли '+code,(s*881,y,z-37),(s*881,y,z+37),3.7,zinc,n=8)
        y0=31 if k=='F' else 801
        for yp in [y0-60,y0+60]:
            box('Ручка • опора '+code,(s*840,yp,1145),(32,30,29),rubber,code,'X',7)
        solid('Ручка • '+code,[layer((s*x,y0+d,1145),'Y',rect(w,h)) for x,d,w,h in [(850,-78,13,21),(858,-60,18,26),(859,55,18,26),(854,78,15,23)]],steel,code)
        rod('Ручка • кнопка '+code,(s*862,y0+58,1145),(s*871,y0+58,1145),8,zinc,code)
    # Filler cover follows the fixed triangular area of the B post.
    poly=[(-30,594),(145,594),(158,606),(158,846),(139,861),(124,858),(-38,625),(-40,607)]
    for dx,shrink,mat,name in [(875.4,1,rubber,'Бак • зазор'),(878,.954,paint,'Бак • крышка')]:
        rows=[]
        for xx in (dx-2,dx+1):
            rows.append([V((s*xx,75+(y-75)*shrink,720+(z-720)*shrink)) for y,z in poly])
        solid(name,rows,mat)
    box('Захват люка',(s*883,125,726),(8,18,44),steel)
for z in [823,1507]:
    y=1826 if z==823 else 1815
    box('Задняя петля • основание',(-449,(y+1844)/2,z),(51,1846-y,77),paint,r=6)
    box('Задняя петля • полотно',(-381,(y+1844)/2,z),(51,1846-y,62),paint,'Tail',r=7)
    rod('Палец задней двери',(-418,1838,z-46),(-418,1838,z+46),11,zinc)
box('Замок • упор',(452,1841,1033),(53,30,77),steel,r=9)
box('Замок • основание',(365,1845,1033),(94,31,86),steel,'Tail',r=10)
box('Замок • засов',(403,1868,1032),(151,18,31),zinc,'Tail',r=7)
rod('Замок • личинка',(367,1873,1034),(367,1884,1034),12,steel,'Tail')
for x in [358,472]:box('Скоба • лапа',(x,1839,1483),(28,49,101),zinc,'Tail' if x==358 else '',r=6)
for z in [1443,1523]:box('Скоба • перемычка',(413,1871,z),(128,13,13),zinc,'Tail')
box('Скоба • рукоять',(473,1871,1483),(13,13,74),steel,'Tail')

group('05  •  Зеркала и капот')
for s,side in [(1,'L'),(-1,'R')]:
    box('Зеркало • пятка',(s*837,-586,1253),(33,46,74),steel,axis='X',r=11)
    rod('Кронштейн зеркала',(s*848,-586,1253),(s*964,-697,1401),12,steel)
    rod('Зеркало • шарнир',(s*964,-697,1388),(s*964,-697,1433),17,steel)
    def mirror_row(d,w,h,r):
        return [V((s*(978+.91*u+.415*d),-703-.415*u+.91*d,1464+v)) for u,v in rr(w,h,r)]
    solid('Зеркало • корпус '+side,[mirror_row(*a) for a in [(-26,96,162,20),(-13,124,197,23),(17,127,201,23),(22,119,193,21),(22,106,179,15),(15,106,179,15)]],rubber)
    solid('Зеркало • полотно '+side,[mirror_row(16,104,177,15),mirror_row(20,104,177,15)],mirror)
    p=(s*699,-795,1090)
    lathe('Повторитель • основание','X',p,[(s*-5,37),(s*9,41),(s*16,36)],rubber,12,parent="Hood")
    lathe('Повторитель • отражатель','X',p,[(s*16,33),(s*21,31)],chrome,12,parent="Hood")
    lathe('Повторитель • '+side,'X',p,[(s*21,33),(s*32,30),(s*37,22)],amber,12,parent="Hood",uv='X',role='Lens')
    # Stamped cooling slots track the two planar shoulder facets.
    for i in range(6):
        y=-1140+i*34
        z=1228+(y+1155)*.084
        lo=1028+(z-1028-66)*.535
        rows=[]
        for dx in [0,4]:
            rows.append([V((s*(x+dx),y+off,h)) for x,off,h in [(700,-7,lo-22),(700,7,lo-22),(696,7,lo),(673,7,z-65),(648,7,z-46),(648,-7,z-46),(673,-7,z-65),(696,-7,lo)]])
        g=Mesh()
        g.strip(*rows)
        for q in rows:g.strip([q[0],q[7],q[6],q[5]],q[1:5],False)
        g.make('Жалюзи • '+side,shadow,'Hood')
    box('Навес капота',(s*457,-679,1254),(82,31,11),paint,'Hood')
    rod('Ось капота',(s*413,-657,1268),(s*501,-657,1268),9,zinc,n=8)

group('06  •  Спецсигнал')
p=(0,177,1996)
lathe('Маяк • подошва','Z',p,[(-12,103),(9,102),(19,96)],rubber,16)
lathe('Маяк • платформа','Z',p,[(19,96),(35,96),(40,90)],steel,16)
lathe('Маяк • лампа','Z',p,[(40,17),(72,17),(76,24),(118,22),(129,11)],bulb,12)
lathe('Маяк • колпак','Z',p,[(41,86),(161,77),(178,66),(184,43)],blue,16,role='Lens')
exec(Path(__file__).with_name('exterior_save.py').read_text())
