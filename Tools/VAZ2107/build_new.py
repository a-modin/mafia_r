"""New, independently authored VAZ-2107 low-poly model. No legacy assets loaded.
Build: Blender --background --python Tools/VAZ2107/build_new.py
"""
import bpy, bmesh, math, json
from pathlib import Path
from mathutils import Vector, Matrix
P=Path(__file__).resolve().parents[2]; OUT=P/'Artifacts/VAZ2107_New'; OUT.mkdir(parents=True,exist_ok=True)
PRE=OUT/'previews'; PRE.mkdir(exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
S=bpy.context.scene
asset=bpy.data.collections.new('VAZ 2107 | GAME ASSET'); S.collection.children.link(asset)
studio=bpy.data.collections.new('STUDIO | excluded from export');S.collection.children.link(studio)
root=bpy.data.objects.new('VAZ2107',None);asset.objects.link(root)
root['authorship']='New geometry generated from scratch; no previous meshes loaded.'
root['units']='metres';root['front']='Blender -Y; Unity +Z';root['glass']='None'

def mat(name,c,metal=0,rough=.5):
 m=bpy.data.materials.new(name);m.diffuse_color=(*c,1);m.use_nodes=True
 p=m.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(*c,1);p.inputs['Metallic'].default_value=metal;p.inputs['Roughness'].default_value=rough
 return m
paint=mat('01 • Baltic blue enamel',(.19,.37,.48),.35,.32)
black=mat('02 • Rubber and black trim',(.018,.023,.027),0,.72)
chrome=mat('03 • Satin aluminium',(.55,.59,.61),.8,.28)
inside=mat('04 • Charcoal upholstery',(.055,.065,.073),0,.9)
light=mat('05 • Headlamp ivory',(.75,.80,.75),.25,.24)
red=mat('06 • Red tail lamps',(.43,.018,.012),.12,.25)
amber=mat('07 • Amber indicators',(.95,.29,.025),.15,.3)
white=mat('08 • Plate and reverse lamps',(.8,.82,.77),.05,.45)

def seq(a,b,n):return [a+(b-a)*i/n for i in range(n+1)]
def lerp(a,b,t):return tuple(x+(y-x)*t for x,y in zip(a,b))
def interp(t,keys):
 if t<=keys[0][0]:return keys[0][1]
 for (a,u),(b,v) in zip(keys,keys[1:]):
  if t<=b:return u+(v-u)*(t-a)/(b-a)
 return keys[-1][1]

def side_y(x,z):
 return interp(z,[(.30,.75),(.38,.782),(.58,.807),(.78,.815),(.84,.814),(.87,.800),(1.02,.766)])-max(0,abs(x)-1.65)*.045

def side(x,z,s=1,off=0):return (x,s*(side_y(x,z)+off),z)
def cabin(x,z,s=1):return (x,s*interp(z,[(.995,side_y(x,.995)),(1.39,.650),(1.44,.64)]),z)

class Mesh:
 def __init__(self):self.v=[];self.f=[];self.lookup={}
 def vert(self,p):
  k=tuple(round(float(x),7) for x in p)
  if k not in self.lookup:self.lookup[k]=len(self.v);self.v.append(k)
  return self.lookup[k]
 def face(self,ps):
  ids=[self.vert(p) for p in ps]
  if len(set(ids))==len(ids):self.f.append(ids)
 def grid(self,fn,us,vs):
  for u,v in zip(us,us[1:]):
   for a,b in zip(vs,vs[1:]):self.face([fn(u,a),fn(v,a),fn(v,b),fn(u,b)])
 def ribbon(self,a,b,closed=False):
  for i in range(len(a) if closed else len(a)-1):
   j=(i+1)%len(a);self.face([a[i],a[j],b[j],b[i]])
 def obj(self,name,material=paint,pivot=(0,0,0),thick=0):
  me=bpy.data.meshes.new(name+' | quad mesh');me.from_pydata([tuple(Vector(v)-Vector(pivot)) for v in self.v],[],self.f);me.update()
  bm=bmesh.new();bm.from_mesh(me);bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=0.000002);bmesh.ops.recalc_face_normals(bm,faces=bm.faces);bm.to_mesh(me);bm.free()
  o=bpy.data.objects.new(name,me);asset.objects.link(o);o.parent=root;o.location=pivot;me.materials.append(material)
  if thick:
   mod=o.modifiers.new('Panel thickness','SOLIDIFY');mod.thickness=thick;mod.offset=-1;mod.use_even_offset=True
  return o

def box(name,loc,dim,material=black,bevel=.008):
 bpy.ops.mesh.primitive_cube_add(size=1,location=loc);o=bpy.context.object;o.name=name;o.dimensions=dim
 bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 for c in list(o.users_collection):c.objects.unlink(o)
 asset.objects.link(o);o.parent=root;o.data.materials.append(material)
 if bevel:
  m=o.modifiers.new('Small manufactured edge','BEVEL');m.width=min(bevel,min(dim)*.22);m.segments=1
  bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=m.name)
 return o

def rod(name,a,b,r,material=black,n=8):
 d=Vector(b)-Vector(a);bpy.ops.mesh.primitive_cylinder_add(vertices=n,radius=r,depth=d.length,location=(Vector(a)+Vector(b))/2)
 o=bpy.context.object;o.name=name;o.rotation_euler=d.to_track_quat('Z','Y').to_euler();bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
 for c in list(o.users_collection):c.objects.unlink(o)
 asset.objects.link(o);o.parent=root;o.data.materials.append(material);return o

def combine(objects,name,pivot=None):
 bpy.ops.object.select_all(action='DESELECT')
 for o in objects:
  o.select_set(True);bpy.context.view_layer.objects.active=o
  for mod in list(o.modifiers):bpy.ops.object.modifier_apply(modifier=mod.name)
 bpy.context.view_layer.objects.active=objects[0];bpy.ops.object.join();o=bpy.context.object;o.name=name
 if pivot is not None:
  delta=Vector(pivot)-o.location;o.data.transform(Matrix.Translation(-delta));o.location=pivot
 return o

# Side fenders: ordered quad strips from a 12-segment wheel opening to the shoulder.
shells=[]
for sign,label in [(1,'L'),(-1,'R')]:
 for front,cx,xa,xb in [(True,1.212,.795,2.07),(False,-1.212,-2.07,-.795)]:
  radius=.405; cz=.32
  arc=[(cx+radius*math.cos(t),cz+.385*math.sin(t)) for t in seq(math.pi,0,12)]
  base=[(xa,.32)]+arc+[(xb,.32)]
  # Avoid effectively duplicate arch/door corners, retain neat vertical strip widths.
  def upper(x):
   if front:return .997-max(0,x-1.1)*.042
   return .995 if x<=-1.13 else interp(x,[(-1.13,.995),(-1.04,.79),(-.88,.59),(-.795,.38)])
  m=Mesh()
  for (x0,z0),(x1,z1) in zip(base,base[1:]):
   m.grid(lambda u,v:side(x0+(x1-x0)*u,(z0+(z1-z0)*u)*(1-v)+upper(x0+(x1-x0)*u)*v,sign),[0,1],[0,.18,.40,.63,.80,.87,1])
  # Inward rolled flange follows the same wheel-opening border.
  ring=[side(x,z,sign) for x,z in arc]
  m.ribbon(ring,[(x,y-sign*.026,z-.004) for x,y,z in ring])
  shells.append(m.obj(('FrontFender_' if front else 'RearQuarter_')+label,thick=.009))
 # Independent sill has enough width to read when doors are open.
 shells.append(box('Sill_'+label,(-.01,sign*.736,.345),(1.57,.085,.10),paint,.012))
 # Shoulder rails next to hood/trunk.
 for a,b,w in [(.82,2.055,.655),(-2.055,-1.47,.64)]:
  m=Mesh();m.grid(lambda x,t:(x,sign*(w+(side_y(x,.99)-w)*t),.998-max(0,x-1.1)*.042),seq(a,b,7),[0,.5,1]);shells.append(m.obj('DeckShoulder_'+label,thick=.009))

# Roof with a gentle crown and explicit cross-car quad rows.
roof=Mesh();roof.grid(lambda x,t:(x,.653*t,1.423+.032*(1-t*t)-.025*((x+.23)/.76)**4),seq(-.98,.47,10),seq(-1,1,10));shells.append(roof.obj('Roof',thick=.012))
# Windscreen/rear window frames as rings. Window centre remains genuinely empty.
for name,outer,inner in [
 ('Windscreen',[(.98,-.755,1.008),(.98,.755,1.008),(.47,.653,1.398),(.47,-.653,1.398)],[(.92,-.705,1.043),(.92,.705,1.043),(.466,.613,1.367),(.466,-.613,1.367)]),
 ('RearWindow',[(-1.49,.755,1.008),(-1.49,-.755,1.008),(-.98,-.653,1.398),(-.98,.653,1.398)],[(-1.43,.697,1.044),(-1.43,-.697,1.044),(-.985,-.605,1.363),(-.985,.605,1.363)])]:
 m=Mesh()
 for i in range(4):
  j=(i+1)%4;m.grid(lambda u,v:lerp(lerp(outer[i],outer[j],u),lerp(inner[i],inner[j],u),v),seq(0,1,6),[0,1])
 shells.append(m.obj(name+'Frame',thick=.012))
 # Narrow opaque rubber gasket only around the opening; no glass surface.
 g=Mesh();centre=sum((Vector(p) for p in inner),Vector())/4
 g.ribbon(inner,[tuple(Vector(p)+(centre-Vector(p))*.012) for p in inner],True)
 shells.append(g.obj(name+'Seal',black,thick=.006))
for sign,label in [(1,'L'),(-1,'R')]:
 # A/B/C pillars, each an explicit surface, roof rails separate folded metal.
 m=Mesh();m.grid(lambda u,v:cabin(.78+(.43-.78)*v+.055*u,1.0+.397*v,sign),[0,1],seq(0,1,6));shells.append(m.obj('A_Pillar_'+label,thick=.025))
 m=Mesh();m.grid(lambda u,v:cabin(-.145+.046*u,1.00+.398*v,sign),[0,1],seq(0,1,5));shells.append(m.obj('B_Pillar_'+label,black,thick=.035))
 m=Mesh();m.grid(lambda u,v:cabin((-1.14+(.23*v))-.33*u*(1-v)-.07*u*v,1.0+.397*v,sign),[0,.5,1],seq(0,1,6));shells.append(m.obj('C_Pillar_'+label,thick=.02))
 shells.append(rod('RainGutter_'+label,(-.98,sign*.659,1.398),(.47,sign*.659,1.398),.008,chrome))
# Fascias: boxed sheet-metal strips; lamp sockets are filled by independent opaque lamps.
shells += [box('FrontValance',(2.04,0,.445),(.055,1.51,.25),paint,.02),box('FrontUpperRail',(2.06,0,.944),(.06,1.52,.042),paint,.008),box('RearPanel',(-2.045,0,.67),(.05,1.53,.54),paint,.015)]

shells.append(box('RearTopRail',(-2.045,0,.963),(.05,1.53,.048),paint,.006))

# Four separate doors; skin follows the same body section with a real reveal gap.
doors=[]
for sign,label in [(1,'L'),(-1,'R')]:
 for front in [True,False]:
  a,b=(-.135,.785) if front else (-1.115,-.145)
  def back(z):return a if front else interp(z,[(.391,-.778),(.59,-.863),(.79,-1.023),(.995,-1.115)])
  m=Mesh();m.grid(lambda u,z:side(back(z)+(b-back(z))*u,z,sign),seq(0,1,7),[.391,.46,.59,.70,.79,.84,.87,.94,.995])
  # Continuous window frame with an open centre.
  outline=[(b,.995),(a,.995),(-.135,1.383),(.418,1.383)] if front else [(b,.995),(a,.995),(-.905,1.383),(b,1.383)]
  centre=(sum(p[0] for p in outline)/4,sum(p[1] for p in outline)/4)
  innerloop=[(x+(centre[0]-x)*.075,z+(centre[1]-z)*.095) for x,z in outline]
  for i in range(4):
   j=(i+1)%4
   m.grid(lambda u,v:cabin(*lerp(lerp(outline[i],outline[j],u),lerp(innerloop[i],innerloop[j],u),v),sign),seq(0,1,7),[0,1])
  pivot=(b,sign*.754,.67)
  door=m.obj('Door_'+('Front_' if front else 'Rear_')+label,pivot=pivot,thick=.012)
  bpy.context.view_layer.objects.active=door
  bpy.ops.object.modifier_apply(modifier=door.modifiers[0].name)
  # Low-detail inset trim and handle move with the door.
  trim=box('DoorCard',( (a+b)/2,sign*.755,.68),((b-a)*.80,.025,.40),inside,.025)
  h=box('ExteriorHandle',(a+.16,sign*.815,.912),(.135,.025,.035),chrome,.006)
  pocket=box('HandlePocket',(a+.16,sign*.801,.905),(.166,.018,.052),black,.006)
  rail=box('BeltTrim',((a+b)/2,sign*.786,.983),(b-a,.012,.014),chrome,.002)
  # Join only fittings to panel, retain the authored body skin without triangulation.
  bpy.ops.object.select_all(action='DESELECT')
  for o in [door,trim,h,pocket,rail]:o.select_set(True)
  bpy.context.view_layer.objects.active=door;bpy.ops.object.join()
  door['opening_axis']='local Z';door['open_degrees']=-sign*62;door['hinge']='front vertical edge';doors.append(door)

# Front-hinged bonnet. Raised centre and creases are explicit topology, not normal maps.
m=Mesh()
def bonnet(x,t):
 ridge=interp(abs(t),[(0,.031),(.52,.031),(.59,.018),(.72,.010),(1,0)])
 return (x,.649*t,1.002-max(0,x-1.1)*.042+ridge)
m.grid(bonnet,seq(.989,2.045,9),[-1,-.85,-.72,-.59,-.52,-.26,0,.26,.52,.59,.72,.85,1])
hood=m.obj('Hood',pivot=(2.015,0,.95),thick=.016);hood['opening_axis']='local X after orientation';hood['open_degrees']=68
m=Mesh();m.grid(lambda x,t:(x,.634*t,1.003+.018*(1-t*t)-.018*((x+1.49)/.56)**2),seq(-2.034,-1.505,6),seq(-1,1,10))
trunk=m.obj('Trunk',pivot=(-1.505,0,1.0),thick=.016);trunk['opening_axis']='local X after orientation';trunk['open_degrees']=66

# Characteristic 2107 rectangular headlamps and tall central chrome grille.
fixed=[]
fixed.append(box('GrilleBlack',(2.075,0,.811),(.045,.69,.26),black,.008))
for y in [-.354,.354]:fixed.append(box('GrilleSide',(2.107,y,.814),(.025,.021,.279),chrome,.003))
for z in [.674,.954]:fixed.append(box('GrilleRim',(2.106,0,z),(.025,.73,.02),chrome,.003))
for z in seq(.705,.925,8):fixed.append(box('GrilleSlat',(2.108,0,z),(.024,.684,.010),chrome,.001))
for y in seq(-.31,.31,12):fixed.append(box('GrilleVertical',(2.096,y,.814),(.013,.008,.246),chrome,.001))
fixed.append(box('LadaBadge',(2.13,0,.825),(.018,.043,.074),black,.004))
fixed.append(rod('BadgeMark',(2.143,-.009,.80),(2.143,.008,.847),.003,chrome,6))
for s in [-1,1]:
 fixed.append(box('HeadlampSurround',(2.075,s*.556,.807),(.055,.372,.254),black,.012))
 fixed.append(box('HeadlampFrame',(2.11,s*.535,.813),(.018,.294,.217),chrome,.008))
 fixed.append(box('Headlamp',(2.122,s*.535,.813),(.016,.266,.185),light,.009))
 fixed.append(box('FrontIndicator',(2.119,s*.72,.813),(.021,.055,.188),amber,.005))
 for yy in seq(.422,.648,8):fixed.append(box('LensFlute',(2.132,s*yy,.813),(.004,.003,.160),chrome,.0005))
 fixed.append(box('SideRepeater',(1.72,s*.8,.867),(.072,.014,.032),amber,.003))
 # Broad segmented rear lamps.
 fixed.append(box('TailLampHousing',(-2.079,s*.545,.792),(.042,.384,.190),black,.007))
 for yy,w,ma in [(.415,.105,white),(.535,.12,red),(.665,.11,amber)]:
  fixed.append(box('TailLampSegment',(-2.105,s*yy,.815),(.018,w,.107),ma,.003))
 fixed.append(box('TailBrake',(-2.106,s*.545,.738),(.018,.352,.039),red,.003))
 # Bumpers characteristic dark ends and aluminium face.
 for x in [2.105,-2.12]:
  fixed.append(box('BumperEnd',(x,s*.756,.496),(.155,.14,.125),black,.026))
  fixed.append(box('BumperOverrider',(x+(.085 if x>0 else -.085),s*.48,.502),(.052,.062,.147),black,.008))
 fixed.append(box('SideMoulding',(-.03,s*.816,.60),(1.53,.014,.025),black,.003))
 # Mirrors attached to front doors below, so opening carries mirror.
 mirror=[rod('MirrorArm',(.66,s*.79,1.024),(.67,s*.91,1.075),.012,chrome),box('MirrorHousing',(.67,s*.948,1.103),(.13,.055,.095),black,.012),box('MirrorOpaqueFace',(.602,s*.948,1.103),(.006,.043,.077),chrome,.004)]
 d=bpy.data.objects.get('Door_Front_'+('L' if s==1 else 'R'))
 bpy.ops.object.select_all(action='DESELECT')
 for o in [d]+mirror:o.select_set(True)
 bpy.context.view_layer.objects.active=d;bpy.ops.object.join()
for x in [2.105,-2.12]:fixed.append(box('BumperBar',(x,0,.496),(.13,1.43,.115),chrome,.015))
for x in [2.177,-2.118]:
 fixed.append(box('PlateFrame',(x,0,.57 if x>0 else .78),(.018,.46,.105),black,.006))
 fixed.append(box('Plate',(x+(.011 if x>0 else -.011),0,.57 if x>0 else .78),(.009,.428,.080),white,.003))
fixed.append(box('FrontLowerRail',(2.06,0,.647),(.06,1.52,.063),paint,.008))
# Bonnet cooling slots, attached to moving hood.
bpy.context.view_layer.objects.active=hood
bpy.ops.object.modifier_apply(modifier=hood.modifiers[0].name)
for sy in [-1,1]:
 for y in seq(.17,.49,6):
  o=box('HoodVent',(1.08,sy*y,1.034),(.09,.012,.005),black,.002)
  bpy.ops.object.select_all(action='DESELECT');o.select_set(True);hood.select_set(True);bpy.context.view_layer.objects.active=hood;bpy.ops.object.join()

# Wheels are four independent centred meshes: 24 segments, sculpted tyre profile, steel rim.
wheels=[]
for x,axle in [(1.212,'Front'),(-1.212,'Rear')]:
 for s,label in [(1,'L'),(-1,'R')]:
  centre=(x,s*.727,.302);components=[]
  def lathe(name,profile,material):
   m=Mesh();rings=[]
   for y,r in profile:rings.append([(x+r*math.cos(t),s*(.727+y),.302+r*math.sin(t)) for t in seq(0,2*math.pi,24)[:-1]])
   for a,b in zip(rings,rings[1:]):m.ribbon(a,b,True)
   return m.obj(name,material,pivot=centre)
  components.append(lathe('Tyre',[(-.092,.184),(-.098,.253),(-.072,.292),(-.038,.302),(.038,.302),(.072,.292),(.098,.253),(.092,.184),(-.092,.184)],black))
  components.append(lathe('SteelRim',[(-.08,.184),(.084,.184),(.098,.170),(.082,.154),(.065,.125),(.075,.073),(.082,.055),(.03,.055),(-.08,.184)],chrome))
  # Radial dark recesses give readable steel-wheel perforations without costly booleans.
  for t in seq(0,2*math.pi,10)[:-1]:
   p=(x+.129*math.cos(t),s*(.727+.082),.302+.129*math.sin(t))
   components.append(rod('RimVent',p,(p[0],p[1]+s*.002,p[2]),.016,black,6))
  components.append(rod('Hub',(x,s*(.727+.062),.302),(x,s*(.727+.109),.302),.056,chrome,12))
  for t in seq(0,2*math.pi,4)[:-1]:
   xx=x+.043*math.cos(t);zz=.302+.043*math.sin(t)
   components.append(rod('WheelBolt',(xx,s*.838,zz),(xx,s*.845,zz),.009,black,6))
  wheel=combine(components,'Wheel_'+axle+'_'+label,centre);wheel['spin_axis']='local X';wheel['radius_m']=.302;wheels.append(wheel)

# Simple solid cabin and engine/trunk bays: no see-through bottom, no glass.
interior=[]
for cx in [1.212,-1.212]:
 for sign in [-1,1]:
  m=Mesh();m.grid(lambda t,u:(cx+.402*math.cos(t),sign*(.60+.19*u),.32+.38*math.sin(t)),seq(0,math.pi,12),[0,1]);interior.append(m.obj('Wheelhouse',black,thick=.008))
interior.append(box('CabinFloor',(-.15,0,.355),(1.92,1.40,.06),inside,.02))
interior.append(box('TransmissionTunnel',(-.10,0,.44),(1.65,.19,.17),inside,.04))
interior.append(box('Firewall',(.81,0,.66),(.06,1.40,.56),inside,.015))
interior.append(box('Dashboard',(.66,0,.975),(.25,1.37,.14),inside,.025))
for y in [-.37,.37]:
 interior.append(box('FrontSeatBase',(.04,y,.515),(.48,.49,.17),inside,.035))
 o=box('FrontSeatBack',(-.21,y,.78),(.13,.49,.49),inside,.035);o.rotation_euler.y=-.14;interior.append(o)
 interior.append(box('Headrest',(-.245,y,1.062),(.12,.25,.16),inside,.025))
interior.append(box('RearBenchBase',(-.76,0,.54),(.43,1.23,.17),inside,.03))
interior.append(box('RearBenchBack',(-1.02,0,.79),(.12,1.23,.46),inside,.035))
interior.append(box('RearParcelShelf',(-1.24,0,.985),(.40,1.28,.035),inside,.01))
interior.append(rod('SteeringColumn',(.66,.39,.84),(.39,.39,.96),.025,inside,8))
bpy.ops.mesh.primitive_torus_add(major_segments=16,minor_segments=6,location=(.37,.39,.98),major_radius=.142,minor_radius=.012,rotation=(0,math.pi/2-.40,0))
o=bpy.context.object;o.name='SteeringWheel'
for c in list(o.users_collection):c.objects.unlink(o)
asset.objects.link(o);o.parent=root;o.data.materials.append(black);bpy.ops.object.transform_apply(location=False,rotation=True,scale=True);interior.append(o)
interior.append(rod('SteeringSpoke',(.37,.25,.98),(.37,.53,.98),.009,black))
interior.append(rod('GearLever',(.15,0,.51),(.10,0,.70),.012,black))
for name,xa,xb in [('EngineBay',.86,1.99),('TrunkWell',-1.99,-1.15)]:
 interior.append(box(name+'Floor',((xa+xb)/2,0,.40),(xb-xa,1.25,.055),inside,.012))
 for s in [-1,1]:interior.append(box(name+'Wall',((xa+xb)/2,s*.615,.66),(xb-xa,.035,.48),inside,.012))
interior.append(box('EngineBlock',(1.38,0,.64),(.58,.46,.36),inside,.045))
interior.append(box('EngineCover',(1.40,0,.844),(.48,.21,.065),chrome,.018))
interior.append(box('Radiator',(1.93,0,.70),(.055,1.03,.40),black,.01))
interior.append(box('Battery',(1.15,-.44,.72),(.25,.19,.24),black,.015))
interior.append(rod('Exhaust',(-1.92,-.45,.27),(-2.18,-.45,.27),.033,chrome,10))
# Consolidate static parts while keeping panels/wheels independently usable.
body=combine(shells,'Body');trim=combine(fixed,'ExteriorTrim');cabinobj=combine(interior,'Interior')

# Finish source mesh normals and UVs; no topology-destroying decimation/subdivision.
for o in list(asset.objects):
 if o.type!='MESH':continue
 bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
 # UVs for later repainting. Materials already use solid PBR colours.
 bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(angle_limit=math.radians(66),island_margin=.025);bpy.ops.object.mode_set(mode='OBJECT')
 bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
 for f in bm.faces:f.smooth=o.name in ['Body','Hood','Trunk'] or o.name.startswith(('Door_','Wheel_'))
 for e in bm.edges:
  if e.is_manifold:e.smooth=e.calc_face_angle()<math.radians(32)
 bm.to_mesh(o.data);bm.free()
 # Final coordinate convention: front -Y, right +X, up +Z.
 R=Matrix.Rotation(-math.pi/2,4,'Z');o.data.transform(R);o.location=R@o.location
 o['export']='Unity FBX';o['original_geometry']=True
S.unit_settings.system='METRIC';S.unit_settings.scale_length=1
root['moving_parts']='4 doors, hood, trunk, 4 wheels';root['style']='low poly; explicit quad strips, no subdivision'

# Studio and evidence renders, isolated from exported asset.
def move_studio(o):
 for c in list(o.users_collection):c.objects.unlink(o)
 studio.objects.link(o)
def coord(v):return (v[1],-v[0],v[2])
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.007));o=bpy.context.object;o.name='StudioFloor';move_studio(o);o.data.materials.append(mat('Studio warm grey',(.24,.27,.29),0,.85))
for name,power,loc,size in [('Key',1100,(3,4,6),5),('Fill',850,(0,-4,4),4),('Rim',1300,(-4,1,5),3)]:
 d=bpy.data.lights.new(name,'AREA');d.energy=power;d.shape='DISK';d.size=size;o=bpy.data.objects.new(name,d);studio.objects.link(o);o.location=coord(loc);o.rotation_euler=(Vector((0,0,.7))-o.location).to_track_quat('-Z','Y').to_euler()
d=bpy.data.cameras.new('Camera');cam=bpy.data.objects.new('Camera',d);studio.objects.link(cam);S.camera=cam;d.type='ORTHO'
def view(loc,scale=5.6):cam.location=coord(loc);cam.rotation_euler=(Vector((0,0,.75))-cam.location).to_track_quat('-Z','Y').to_euler();d.ortho_scale=scale
S.render.engine='CYCLES';S.cycles.samples=24;S.cycles.use_denoising=True;S.render.threads_mode='FIXED';S.render.threads=8
S.render.resolution_x=1400;S.render.resolution_y=1000;S.render.resolution_percentage=100
S.world=bpy.data.worlds.new('World');S.world.use_nodes=True;S.world.node_tree.nodes['Background'].inputs[0].default_value=(.42,.46,.52,1);S.world.node_tree.nodes['Background'].inputs[1].default_value=.5
S.view_settings.view_transform='AgX'
# Hinge demonstration is timeline-only in Blender, exported FBX remains static/rest pose.
for o in doors+[hood,trunk]:
 o.rotation_euler=(0,0,0);o.keyframe_insert(data_path='rotation_euler',frame=1)
 axis=2 if o in doors else 0;o.rotation_euler[axis]=math.radians(o['open_degrees']);o.keyframe_insert(data_path='rotation_euler',frame=60)
 o.keyframe_insert(data_path='rotation_euler',frame=100)
 o.rotation_euler=(0,0,0);o.keyframe_insert(data_path='rotation_euler',frame=150)
S.frame_end=150;S.frame_set(1)
S.timeline_markers.new('CLOSED / export pose',frame=1);S.timeline_markers.new('OPEN / hinge demonstration',frame=60)
view((5,6,3.5))
for screen in bpy.data.screens:
 for a in screen.areas:
  if a.type=='VIEW_3D':
   a.spaces.active.region_3d.view_distance=6;a.spaces.active.region_3d.view_location=(0,0,.7);a.spaces.active.clip_end=200
   a.spaces.active.shading.color_type='MATERIAL'
readme=bpy.data.texts.new('READ ME');readme.write('VAZ-2107 low poly, original from-scratch approximation.\nNo previous models imported. No glass. All dimensions in metres.\nBlender front -Y, Unity FBX front +Z. 4 wheels separate.\nDoors rotate local Z in Blender, local Y in Unity. Hood/trunk and wheels: local X.\nTimeline 1 closed, 60 open, 150 closed. FBX exported without animation.\nSource quad surfaces remain editable. Some mechanical primitives use triangles/ngon caps.\nUVs are automatically packed per object; solid-colour materials included.\nNo driving controller, collisions or LOD chain included.\n')
bpy.ops.object.select_all(action='DESELECT')
for o in asset.objects:o.select_set(True)
bpy.context.view_layer.objects.active=body
# Save and export the game asset only.
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'VAZ2107.blend'))
bpy.ops.export_scene.fbx(filepath=str(OUT/'VAZ2107.fbx'),use_selection=True,object_types={'MESH','EMPTY'},use_mesh_modifiers=True,add_leaf_bones=False,bake_anim=False,axis_forward='-Z',axis_up='Y',apply_unit_scale=True)
bpy.ops.export_scene.gltf(filepath=str(OUT/'VAZ2107.glb'),export_format='GLB',use_selection=True,export_apply=True,export_animations=False)
# Quantitative audit of evaluated geometry.
audit={};dep=bpy.context.evaluated_depsgraph_get()
for o in asset.objects:
 if o.type!='MESH':continue
 ev=o.evaluated_get(dep);me=ev.to_mesh();me.calc_loop_triangles();bm=bmesh.new();bm.from_mesh(me)
 audit[o.name]={'source_faces':len(o.data.polygons),'source_quads':sum(len(f.vertices)==4 for f in o.data.polygons),'triangles':len(me.loop_triangles),'degenerate_faces':sum(f.calc_area()<1e-10 for f in bm.faces),'loose_vertices':sum(not v.link_edges for v in bm.verts),'nonmanifold_junctions':sum(len(e.link_faces)>2 for e in bm.edges),'boundary_edges':sum(e.is_boundary for e in bm.edges),'pivot':list(o.location),'uv':bool(o.data.uv_layers)}
 bm.free();ev.to_mesh_clear()
(OUT/'mesh_audit.json').write_text(json.dumps(audit,indent=2))
for name,loc,scale,frame in [('front',(5,6,3.0),5.4,1),('rear',(-5,-6,3.1),5.4,1),('open',(5,6,3.7),6.1,60),('side',(0,7,1.0),4.9,1)]:
 S.frame_set(frame);view(loc,scale);S.render.filepath=str(PRE/(name+'.png'));bpy.ops.render.render(write_still=True)
# Wire preview from actual source edges.
S.frame_set(1);view((5,6,3.0),5.4)
wirecol=bpy.data.collections.new('TOPOLOGY | preview only');S.collection.children.link(wirecol)
for original in [body]+doors+[hood,trunk]:
 o=original.copy();o.data=original.data.copy();wirecol.objects.link(o);o.animation_data_clear()
 for mod in list(o.modifiers):o.modifiers.remove(mod)
 o.data.materials.clear();o.data.materials.append(black)
 mod=o.modifiers.new('Source edges','WIREFRAME');mod.thickness=.0018;mod.offset=1;mod.use_replace=True
S.render.filepath=str(PRE/'topology.png');bpy.ops.render.render(write_still=True)
# Wire not persisted into deliverable; source files remain clean.
print('BUILD_COMPLETE',sum(v['triangles'] for v in audit.values()),flush=True)
