"""Generate pressed wheels, optics and 968M fascia. Local profile dimensions in mm."""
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
steel=material("IvorySteel",(.63,.61,.52),.41,.2)
dark=material("IronDrum",(.062,.065,.067),.52,.5)
chrome=material("NickelCap",(.62,.67,.72),.2,.73)
bezel=material("LampGasket",(.012,.014,.017),.5)
alloy=material("BrightTrim",(.55,.57,.6),.24,.51)
bowl=material("Parabolic",(.71,.74,.77),.19,.67)
bulb=material("LampPearl",(.81,.8,.69),.23,.2)
glass=material("FlutedGlass",(.58,.68,.78),.12,.07,.37)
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
        groove=op("POWER",op("MAXIMUM",ridge(x,.032),0),6)
        crown=op("LESS_THAN",axial,.064)
        height=op("MULTIPLY",crown,op("MAXIMUM",cuts,groove))
        distance=.004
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
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.normal_update()
        assert all(e.is_contiguous for e in bm.edges),name
        assert min(f.calc_area() for f in bm.faces)>1e-10,name
        for f in bm.faces:f.smooth=True
        for e in bm.edges:e.smooth=e.calc_face_angle()<radians(smooth)
        tree=BVHTree.FromBMesh(bm)
        crossing=[(i,j) for i,j in tree.overlap(tree) if i<j and not set(bm.faces[i].verts).intersection(bm.faces[j].verts)]
        assert not crossing,(name,crossing[:10])
        bm.to_mesh(mesh)
        bm.free()
        obj=bpy.data.objects.new(name,mesh)
        sc.collection.objects.link(obj)
        obj.location=self.center
        # Planar mapping at the optical axis. Game tyre and lens shaders use local space.
        uv=mesh.uv_layers.new(name='Surface')
        w,h=(obj.dimensions.y if type(self.axis)==int else obj.dimensions.x),obj.dimensions.z
        for loop in mesh.loops:
            v=mesh.vertices[loop.vertex_index].co
            uv.data[loop.index].uv=((v.y if type(self.axis)==int else v.x)/w+.5,v.z/h+.5)
        report[name]=sum(len(p.vertices)-2 for p in mesh.polygons)
        print(name,report[name])
        return obj

for name,p in hubs.items():
    s=1 if p[0]>0 else -1
    # Radial profile, 13 inch rolled steel rim, separate domed bright cap.
    w=Part(name,p,s)
    w.spin([(-46,104),(-46,133),(-53,156),(-58,166),(-58,176),(-53,177),
            (-50,166),(-29,162),(-15,150),(18,150),(29,162),(51,166),(54,177),(59,176),
            (59,169),(55,167),(48,159),(31,154),(25,142),(27,137),(40,131),(40,112),(34,108)],24,steel,True)
    w.spin([(-39,95),(-39,103),(42,103),(46,101)],12,dark)
    w.spin([(46.3,101),(49,109),(57,109),(61,105),(62,96),(68,86),(78,45),(80,16)],24,chrome)
    w.emit()
    t=Part("Tire_"+name[5]+name[-1],p,s)
    t.spin([(-45,170),(-59,179),(-73,208),(-77.5,238),(-75,268),(-65,288),(-55,297),
            (-41,301),(-20,302),(20,302),(41,301),(55,297),(65,288),(72,274),(74,262),
            (76.8,259),(76,254),(77.5,232),(73,208),(67,194),(59,179),(45,170)],32,rubber,True)
    t.emit()

def front_lamp(s,side):
    p=(s*.578,-1.63,.704)
    g=Part("HeadlightShell"+side,p)
    # Thick black gasket, rolled edge and silvered reflector.
    g.spin([(-18,91),(-18,107),(5,112),(32,110),(37,106),(38,100),(33,99),(30,91)],24,bezel,True)
    g.spin([(33.1,89),(33.2,98),(38,97),(39,91),(37,88)],24,chrome,True)
    g.spin([(1,12),(1,23),(8,52),(21,77),(29,90),(32,88),(25,76),(12,51),(5,23),(5,12)],24,bowl,True)
    g.spin([(2,10),(12,10),(14,7)],8,dark)
    g.spin([(14.3,7),(22,9),(28,7),(30,4)],8,bulb)
    g.emit(44)
    lens=Part("Headlight"+side,p)
    lens.spin([(32.4,87),(39,87),(45,81),(50,56),(53,30),(54,12)],24,glass)
    lens.emit(50)
    # Turn signal at either end of the horizontal strip.
    p=(s*.36,-1.63,.704)
    g=Part("FrontIndicatorShell"+side,p)
    g.block(0,0,124,66,[(-5,0),(11,0),(14,2)],bezel,4)
    g.block(0,0,113,55,[(14.1,0),(16,1)],bowl,2)
    g.spin([(16.2,8),(20,9),(23,5)],10,bulb)
    g.emit()
    lens=Part("PositionLamp"+side,p)
    lens.block(0,0,119,60,[(24,3),(16.2,3),(16.2,0),(29,0),(32,4)],amber,3)
    lens.emit()
    # Round side repeater, black seal and chrome ring.
    p=(s*.702,-1.445,.675)
    g=Part("RepeaterShell"+side,p,s)
    g.spin([(-6,29),(4,29),(6,27)],12,bezel)
    g.spin([(6.1,27),(10,27),(11,24)],12,chrome)
    g.spin([(11.1,7),(14,7),(17,4)],8,bulb)
    g.emit()
    lens=Part("SideMarker"+side,p,s)
    lens.spin([(18,13),(11.2,17),(11.2,23),(24,21),(29,16),(30,11)],12,amber)
    lens.emit()

def tail_lamp(s,side):
    # Measured in the photograph from the number plate outwards.
    p=(s*.492,1.92,.687)
    g=Part("TailLight"+side,p,'rear')
    g.block(0,0,340,136,[(-9,0),(8,0),(11,2)],bezel,4)
    for x,w,z,h in [(-129,74,0,127),(-37,104,-23,81),(53,71,0,127),(127,73,0,127)]:
        g.block(s*x,z,w,h,[(11.1,0),(13,2)],bowl,2)
        g.spin([(13.1,10),(18,12),(23,6)],8,bulb,u=s*x,h=z)
    g.block(-37*s,42,106,43,[(11.1,0),(30,0),(33,2)],reflector,1)
    g.emit()
    for part,x,w,z,h,m in [
        ("Tail light",-129,76,0,131,red),
        ("Reverse light",-37,107,-22.5,86,white),
        ("Running",53,72,0,131,red),
        ("RearIndicator",127,75,0,131,amber)]:
        lens=Part(part+side,p,'rear')
        lens.block(s*x,z,w,h,[(24,3),(13.1,3),(13.1,0),(31,0),(33,2)],m,1)
        lens.emit()

for s,side in [(1,"_L"),(-1,"_R")]:
    front_lamp(s,side)
    tail_lamp(s,side)

# Painted plastic centre strip with the right-offset silver 968M logotype.
g=Part("Grille",(0,-1.63,.704))
g.block(0,0,594,66,[(-4,0),(18,0),(21,2)],bezel,4)
for h in (-29,29):
    g.block(0,h,588,4,[(21.05,0),(23,0)],alloy,0)
for x,w in [(-127,330),(257,68)]:
    g.block(x,0,w,25,[(21.05,0),(22.5,0)],alloy,0)
for x in (-276,-18,276):
    g.spin([(22.6,6),(24,6)],8,bezel,u=x)
# Closed 7-segment outlines. Front view is towards positive Y.
for x,digit in [(64,'9'),(110,'6'),(156,'8')]:
    for z in (-11,0,11):
        g.block(x,z,38,4,[(21.05,0),(23,0)],alloy,.6)
    for sign in (-1,1):
        for row in (-1,1):
            if (sign==row==-1 and digit=='9') or (sign==row==1 and digit=='6'):continue
            g.block(x+sign*16,row*5.5,6,6.8,[(21.05,0),(23,0)],alloy,.5)
for u in (182,215):
    g.block(u,0,6,26,[(21.05,0),(23,0)],alloy,0)
for sign in (-1,1):
    g.loft([[g.xyz(198.5+sign*u,z,y) for u,z in [(0.15,-7),(12.8,6),(12.8,13),(.15,.5)]]
            for y in (21.05,23)],alloy)
g.emit()

report['total']=sum(report.values())
print('Total triangles', report['total'])
(out/'optics.json').write_text(json.dumps(report,indent=2))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'optics.blend'))

if '--render' in sys.argv:
    # Render after saving to keep the editable part library free of cameras and studio props.
    sc.render.engine='CYCLES'
    sc.cycles.samples=6
    sc.cycles.use_denoising=True
    sc.render.resolution_x=1024
    sc.render.resolution_y=560
    sc.render.resolution_percentage=100
    sc.world=bpy.data.worlds.new("Overcast")
    sc.world.color=(.25,.27,.3)
    sc.world.use_nodes=True
    sc.world.node_tree.nodes.get('Background').inputs[0].default_value=(.24,.26,.31,1)
    bpy.ops.object.camera_add()
    cam=sc.camera=bpy.context.object
    cam.data.type='ORTHO'
    for pos,power,width in [((1,-3,4),245,2),((3,4,3),380,2),((-1,1,2),180,1.4)]:
        bpy.ops.object.light_add(type='AREA',location=pos)
        l=bpy.context.object
        l.data.energy=power
        l.data.shape='RECTANGLE'
        l.data.size=width
        l.data.size_y=.5
        l.rotation_euler=(Vector((0,0,.4))-Vector(pos)).to_track_quat('-Z','Y').to_euler()
    for title,point,offset,scale in [
        ('Front',(0,-1.63,.704),(.36,-3,.43),1.52),
        ('Tail',(.49,1.92,.687),(.9,3,.6),.48),
        ('Wheel',(.614,-1.08,.302),(3,-1.6,.6),1.26),
        ('Rim',(.614,-1.08,.302),(3,-1.95,.7),.76)]:
        for obj in sc.objects:
            if obj.type=='MESH':
                wheels=obj.name.startswith(('Wheel','Tire'))
                side=obj.name.endswith('_L') or obj.name.endswith('_FL')
                obj.hide_render=not ((title=='Front' and obj.location.y < -1.32)
                        or (title=='Tail' and obj.location.y>1.8 and side)
                        or (title in ['Wheel','Rim'] and wheels and side and obj.location.y<0
                            and (title!='Rim' or not obj.name.startswith('Tire'))))
        cam.location=Vector(point)+Vector(offset)
        cam.rotation_euler=(-Vector(offset)).to_track_quat('-Z','Y').to_euler()
        cam.data.ortho_scale=scale
        sc.render.filepath=str(out/('Optics'+title+'.png'))
        bpy.ops.render.render(write_still=True)
