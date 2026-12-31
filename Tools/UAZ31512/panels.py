"""Stage 4. Run in Blender 4.4. Rebuild v2 with a wider stationary lower B post."""
import bpy, bmesh, sys, runpy
from math import radians
from mathutils import Vector as V
from pathlib import Path
from collections import Counter

source=Path(__file__).resolve()
shell=runpy.run_path(str(source.with_name('body.py')),init_globals={'PANEL_FIT':True})
sc,body,mat=(shell[k] for k in ('sc','obj','mat'))
out=shell['OUT'].parent/'Panels'
out.mkdir(exist_ok=True)
file=out/'UAZ-31512-UM_Panels_v1.blend'
sc.name='УАЗ-31512-УМ  •  Панели v1'
sc.frame_start=1
sc.frame_end=81
sc.render.fps=30
for frame,title in [(1,'Закрыто'),(41,'Половина хода'),(81,'Открыто')]:
    sc.timeline_markers.new(title,frame=frame)
panels=[]

def rail(path,z):
    for a,b in zip(path,path[1:]):
        if a.z<=z<=b.z:return a.lerp(b,(z-a.z)/(b.z-a.z))
    raise ValueError(z)

class Skin:
    def __init__(self):
        self.points=[]
        self.inner=[]
        self.outer=[]
    def add(self,p,d):
        self.points.append(V(p))
        self.inner.append(V(p)+V(d))
        return len(self.points)-1
    def band(self,a,b):
        assert len(a)==len(b)
        for i in range(len(a)-1):
            self.outer.append((a[i],a[i+1],b[i+1],b[i]))
    def build(self,name,code,pivot,axis,angle):
        n=len(self.points)
        count=Counter(tuple(sorted((a,b))) for face in self.outer for a,b in zip(face,face[1:]+face[:1]))
        faces=self.outer+[tuple(i+n for i in reversed(f)) for f in self.outer]
        faces.extend((a,b,b+n,a+n) for (a,b),c in count.items() if c==1)
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata([(p-V(pivot))*.001 for p in self.points+self.inner],[],faces)
        mesh.update()
        assert not mesh.validate()
        bm=bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        if bm.calc_volume(signed=True)<0:bmesh.ops.reverse_faces(bm,faces=list(bm.faces))
        bm.normal_update()
        for f in bm.faces:f.smooth=True
        for e in bm.edges:
            assert e.is_manifold
            e.smooth=(e.verts[0].index<n)==(e.verts[1].index<n) and e.calc_face_angle()<radians(42)
            if any(min(v.index for v in f.verts)<n<=max(v.index for v in f.verts) for f in e.link_faces):
                e.smooth=False
        bm.to_mesh(mesh)
        bm.free()
        o=bpy.data.objects.new(name,mesh)
        sc.collection.objects.link(o)
        mesh.materials.append(mat)
        o.color=body.color
        o.show_wire=o.show_all_edges=True
        o.location=V(pivot)*.001
        o['Panel']=code
        o['Axis']='XYZ'[axis]
        o['Open degrees']=angle
        o['Outer faces']=len(self.outer)
        for frame,value in ((1,0),(81,angle)):
            o.rotation_euler[axis]=radians(value)
            o.keyframe_insert(data_path='rotation_euler',index=axis,frame=frame)
        o.rotation_euler[axis]=0
        panels.append(o)

def framed(s,levels,limits,point,low,high,inset,r):
    # Six spans across the skin. Wrap the last row around the window,
    # with a 45-degree station at each corner and no terminated edge loops.
    def row(z):
        a,b=limits(z)
        return [point(a+(b-a)*i/6,z) for i in range(7)]
    lower=[row(z) for z in levels]
    for a,b in zip(lower,lower[1:]):s.band(a,b)
    top=row(1795 if high>1700 else 1749)
    z0=levels[-1]
    z1=1795 if high>1700 else 1749
    def jamb(k):
        return [point(limits(z)[k],z) for z in [z0+(z1-z0)*i/5 for i in range(1,5)]]
    rim=lower[-1]+jamb(1)+top[::-1]+jamb(0)[::-1]
    def edge(z,k):
        return limits(z)[k]+(1 if k==0 else -1)*inset
    def cross(z,sign):
        a,b=edge(z,0),edge(z,1)
        h=z+sign*r*.293
        # A raked jamb needs a longer tangent at its acute lower corner.
        da=max(0,edge(z+sign*r,0)-a)
        db=max(0,b-edge(z+sign*r,1))
        return ([point(edge(h,0)+.293*r+.38*da,h)]+
                [point(a+r+da+(b-a-2*r-da-db)*i/4,z) for i in range(5)]+
                [point(edge(h,1)-.293*r-.38*db,h)])
    def side(k):
        return [point(edge(z,k),z) for z in [low+r+(high-low-2*r)*i/3 for i in range(4)]]
    inside=cross(low,1)+side(1)+cross(high,-1)[::-1]+side(0)[::-1]
    s.band(rim+rim[:1],inside+inside[:1])

def side_door(sign,front):
    s=Skin()
    a,b=(shell['left_outline'],[r[0] for r in shell['mid']]) if front else (shell['hinge_line'],shell['right_outline'])
    def limits(z):
        return rail(a,z).y+7,rail(b,z).y-8
    def point(y,z):
        l,h=limits(z)
        t=(y-l)/(h-l)
        x=rail(a,z).x*(1-t)+rail(b,z).x*t+1.6+4*t*(1-t)*(3 if z<1242 else 1)
        thickness=32 if z<1110 else 24
        return s.add((sign*x,y,z),(-sign*thickness,2-6*t,5 if z==529 else (-5 if z==1795 else 0)))
    framed(s,[529,674,813,927,973,1011,1110,1242],limits,point,1300,1748,42,49)
    label=('Передняя' if front else 'Задняя')+' '+('левая' if sign>0 else 'правая')
    code=('F' if front else 'R')+('L' if sign>0 else 'R')
    s.build(label,code,(sign*881,-559 if front else 241,820),2,(-70 if front else -73)*sign)

def tailgate():
    s=Skin()
    path=[r[-1] for r in shell['quarter']]+[r[-1] for r in shell['rear'][1:]]
    def point(x,z):
        y=rail(path,z).y+2+4*(1-(x/413)**2)
        return s.add((x,y,z),(-x*.007,-32,0))
    framed(s,[645,788,927,1084,1242],lambda z:(-413,413),point,1340,1668,152,61)
    s.build('Распашная дверь','Tail',(-418,1838,1130),2,96)

def bonnet():
    s=Skin()
    prev=None
    # Developed cross sections. Rows turn down into a short front lip.
    for y,z,drop,side_y,base,dy,dz in [
        (-659,1261,0,-652,1028,0,-1),
        (-819,1252,0,-819,1028,0,-1),
        (-987,1241,0,-987,1028,0,-1),
        (-1155,1228,0,-1155,1028,0,-1),
        (-1323,1213,0,-1323,1028,0,-1),
        (-1491,1196,0,-1491,1028,0,-1),
        (-1632,1177,0,-1620,1028,0,-1),
        (-1699,1165,2,-1681,1025,.24,-.97),
        (-1738,1146,6,-1714,1017,.68,-.73),
        (-1756,1115,12,-1736,1001,.95,-.31),
        (-1760,1078,17,-1759,980,1,0)]:
        row=[]
        for j in range(-8,9):
            i=abs(j)
            sign=1 if j>=0 else -1
            x,fall,t,n=[(0,0,0,0),(154,1,.04,.018),(308,5,.16,.037),(455,11,.34,.06),
                        (565,20,.54,.14),(626,35,.73,.39),(668,66,.87,.79),
                        (690,115,.96,.97),(695,0,1,1)][i]
            h=z-fall if i<7 else (base+(z-base-66)*.535 if i==7 else base)
            x+=6*t-drop*t
            if y==-659 and i==7:x=695
            if i>=6 and drop:
                h=[(1098,1060,1025),(1086,1052,1017),(1066,1038,1001),(1033,1008,980)][[2,6,12,17].index(drop)][i-6]
            yy=y+(side_y-y)*t
            k=(1-n*n)**.5
            v=V((-sign*n,k*dy,k*dz))
            if drop:
                tilt=[.26,.53,.77,.885][[2,6,12,17].index(drop)]
                normal=V((-sign*(1-tilt**2)**.5,tilt,0))
                v=V((0,dy,dz)).lerp(normal,n).normalized()
            row.append(s.add((x*sign,yy,h),v*16))
        if prev:s.band(prev,row)
        prev=row
    s.build('Капот','Hood',(0,-657,1268),0,-62)

for sign in [1,-1]:
    side_door(sign,True)
    side_door(sign,False)
tailgate()
bonnet()
sc.frame_set(1)
bpy.context.view_layer.update()
for o in panels:
    print('MESH',o.name,len(o.data.polygons))
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(file),compress=True)
