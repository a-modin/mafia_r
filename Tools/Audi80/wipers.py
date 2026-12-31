"""LHD blades. Each arm rotates in its local tangent plane on the curved screen."""
import bpy, bmesh, math
from mathutils import Vector
from layout import out
def wipers():
    rubber=bpy.data.materials.new('Wiper Rubber')
    rubber.diffuse_color=(.012,.014,.017,1)
    rubber.roughness=.69
    steel=bpy.data.materials.new('Wiper Steel')
    steel.diffuse_color=(.032,.04,.05,1)
    steel.metallic=.61
    steel.roughness=.32
    for side,x0 in [('L',.606),('R',-.046)]:
        mesh=bpy.data.meshes.new('Wiper_'+side)
        mesh.materials.append(rubber);mesh.materials.append(steel)
        n=Vector((.375*x0,-1,.68/.428)).normalized()
        up=Vector((0,.68/.428,1)).normalized()
        along=n.cross(up)
        pivot=Vector((x0,-.96+.110*(x0/.737)**2,.882+.007*(x0/.737)**2+.006))
        def p(x,y,z):
            return pivot+along*x+up*y+n*(z-.099*x*x)
        bm=bmesh.new()
        def beam(a,b,w,h,mat=1):
            t=(b-a).normalized()
            u=n.cross(t).normalized()
            v=t.cross(u)
            vs=[bm.verts.new(q+u*(u0*w/2)+v*(v0*h/2)-pivot) for q in (a,b) for u0,v0 in [(1,1),(1,-1),(-1,-1),(-1,1)]]
            for ii in [(0,1,2,3),(7,6,5,4)]+[(i,i+4,(i+1)%4+4,(i+1)%4) for i in range(4)]:
                bm.faces.new([vs[j] for j in ii]).material_index=mat
        beam(p(-.024,0,.026),p(.053,.01,.03),.033,.038,0)
        beam(p(.048,.01,.032),p(.37,.093,.037),.018,.016)
        beam(p(.364,.093,.037),p(.445,.093,.029),.022,.025)
        for t in [.134,.378]:
            beam(p(t,.093,.016),p(t+.12,.093,.032),.016,.011)
            beam(p(t+.12,.093,.032),p(t+.244,.093,.016),.016,.011)
        for i in range(4):
            beam(p(.134+i*.122,.093,.010),p(.256+i*.122,.093,.010),.012,.017,0)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(mesh);bm.free()
        obj=bpy.data.objects.new(mesh.name,mesh)
        bpy.context.scene.collection.objects.link(obj)
        obj.location=pivot
