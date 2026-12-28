"""Common millimetre geometry and UV helpers, run inside Blender."""
import bpy, bmesh, sys
from pathlib import Path
from math import sin,cos,pi,radians,sqrt,atan2
from mathutils import Vector
from mathutils.bvhtree import BVHTree
def material(label, color, roughness, metal=0):
    m=bpy.data.materials.new(label)
    m.diffuse_color=(*color,1)
    m.roughness=roughness
    m.metallic=metal
    return m

def collection(root,title):
    c=bpy.data.collections.new(title)
    root.children.link(c)
    return c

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
            e.smooth=e.calc_face_angle()<radians(46)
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


def gridpart(p,fn,nx,ny,m):
    rows=[[fn(i,j) for i in range(nx+1)] for j in range(ny+1)]
    for a,b in zip(rows,rows[1:]):
        for i in range(nx):p.face((a[i],a[i+1],b[i+1],b[i]),m)
    return rows

def slab(p,box,d,f,m,r=0,n=1,xs=(),zs=()):
    # Closed, rolled-edged panel. Keep central face loops across any surface bend.
    assert 0<=r<min((f-d)/2,box[-1]),(box,d,f,r)
    fn,bd,nx,ny=patch(shrink(box,r),n,xs,zs)
    ends=[]
    for dep in (d,f):
        g=gridpart(p,lambda i,j:p.vert(*fn(i,j),dep),nx,ny,m)
        ends.append([g[j][i] for i,j in bd])
    path=[ends[0]]
    if r:
        for dep,off in [(d+.29*r,.29*r),(d+r,0),(f-r,0),(f-.29*r,.29*r)]:
            vtx,_,_,_=patch(shrink(box,off),n,xs,zs)
            path.append([p.vert(*vtx(i,j),dep) for i,j in bd])
    path.append(ends[1])
    for a,b in zip(path,path[1:]):p.join(a,b,m)

def circle(p,x,z,profile,m,n=4,loop=False):
    # Revolve a section. A square-to-disk grid closes the poles without triangle fans.
    rows=[]
    for k,(r,d) in enumerate(profile):
        if not loop and k in (0,len(profile)-1):
            def vert(i,j):
                a,b=2*i/n-1,2*j/n-1
                return p.vert(x+r*a*sqrt(1-.5*b*b),z+r*b*sqrt(1-.5*a*a),d)
            g=gridpart(p,vert,n,n,m)
            row=g[0][:-1]+[g[j][-1] for j in range(n)]+g[-1][:0:-1]+[g[j][0] for j in range(n,0,-1)]
        else:
            row=[p.vert(x+r*cos(t*pi/(2*n)-3*pi/4),z+r*sin(t*pi/(2*n)-3*pi/4),d) for t in range(n*4)]
        rows.append(row)
    if loop:rows.append(rows[0])
    for a,b in zip(rows,rows[1:]):p.join(a,b,m)

