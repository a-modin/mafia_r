"""Audi 80 Typ 89. Triangular prism lighting sections and original slotted wheel covers.
Axes, assembly names, lamp interfaces and hub coordinates from layout.py.
"""
import bpy,bmesh,sys,json
from math import cos,sin,pi
from pathlib import Path
from mathutils import Vector as V
sys.path.insert(0,str(Path(__file__).parent))
from layout import out,hubs,nose,tail
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
def material(key,rgb,m=0,r=.4,a=1):
    mat=bpy.data.materials.new(key)
    mat.diffuse_color=(*rgb,a);mat.metallic=m;mat.roughness=r
    return mat
rubber=material('TireRubber',(.019,.021,.023),0,.76)
steel=material('Wheel steel',(.039,.042,.044),.43)
silver=material('Argent cap',(.53,.558,.59),.31,.33)
grey=material('Ring relief',(.084,.086,.091),.52)
rub=material('LampGasket',(.011,.013,.017),0,.46)
mirror=material('Parabolic',(.53,.59,.63),.82,.18)
satin=material('Lamp surround',(.225,.247,.25),.68,.23)
bulb=material('Bulb pearl',(.91,.855,.7),.12,.14)
amber=material('AmberLens',(.97,.241,.005),.06,.17)
red=material('RedLens',(.489,.011,.008),.07,.15)
clear=material('ClearLens',(.663,.69,.683),.11,.22)
lens=material('FlutedGlass',(.55,.614,.635),0,.14,.35)
stats={}
def start():
    global bm,slots
    bm=bmesh.new();slots=[]
def face(vs,m,smooth=False):
    if m not in slots:slots.append(m)
    f=bm.faces.new(vs);f.material_index=slots.index(m);f.smooth=smooth
def ring(points):return [bm.verts.new(p) for p in points]
def bridge(a,b,m,smooth=True):
    for i in range(len(a)):face([a[i-1],a[i],b[i],b[i-1]],m,smooth)
def finish(name,center):
    for v in bm.verts:v.co-=V(center)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    assert all(e.is_manifold and e.is_contiguous for e in bm.edges),name
    assert all(f.calc_area()>1e-10 for f in bm.faces),name
    mesh=bpy.data.meshes.new(name)
    for m in slots:mesh.materials.append(m)
    bm.to_mesh(mesh);bm.free();mesh.update()
    obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj);obj.location=center
    stats[name]=sum(len(p.vertices)-2 for p in mesh.polygons)
    print(name,stats[name])
tau=2*pi
for key,hub in hubs.items():
    s=1 if key[-1]=='L' else -1
    def point(x,r,t):return V(hub)+V((x*s,r*sin(t),r*cos(t)))
    def turn(profile,m,n=40,offset=0):
        loops=[ring(point(x,r,i*tau/n)+V((0,offset,0)) for i in range(n)) for x,r in profile]
        for j,a in enumerate(loops):bridge(loops[j-1],a,m)
    start()
    # 175/70 R14. Winter tyre shader adds grooves in wheel space.
    turn([(.071,.1778),(.081,.194),(.086,.218),(.0875,.243),(.084,.27),(.076,.29),(.066,.298),
          (0,.3003),(-.066,.298),(-.076,.29),(-.084,.27),(-.0875,.243),(-.086,.218),(-.081,.194),(-.071,.1778)],rubber)
    finish('Tire_'+key[5]+key[-1],hub)
    start()
    turn([(-.076,.176),(-.072,.182),(.072,.182),(.076,.177),(.066,.164),(-.069,.164)],steel,36)
    # Back face, recessed black annulus, vent edges, domed centre.
    profile=[(-.03,.099),(.028,.171),(.076,.186),(.08,.182),(.081,.157),(.075,.154),(.075,.137),(.08,.134),(.083,.129),(.087,.054)]
    loops=[ring(point(x,r,i*tau/40) for i in range(40)) for x,r in profile]
    face(loops[0],steel);face(loops[-1],silver)
    for i in range(1,len(loops)):bridge(loops[i-1],loops[i],steel if i in (1,2,6) else silver,i not in (4,6))
    for j in range(20):
        t=tau*j/20
        a,b=[ring(point(x,r,t+q) for r,q in [(.134,-.015),(.156,-.015),(.156,.015),(.134,.015)]) for x in (.074,.080)]
        bridge(a,b,silver,False);face(a,silver);face(b,silver)
    for j in range(4):
        turn([(.0873+j%2*.0008,.014),(.0873+j%2*.0008,.018),(.088+j%2*.0008,.016)],grey,12,.026*(j-1.5))
    finish(key,hub)

for rear in (False,True):
    for s,side in [(1,'_L'),(-1,'_R')]:
        # u follows the corner onto the wing. d is inset from the visible face.
        zlow,zhigh=(.669,.849) if rear else (.553,.704)
        cz=(zlow+zhigh)/2
        def P(u,z,d):
            sign=1 if rear else -1
            shape=tail if rear else nose
            roll=.812 if rear else .808
            u0=.782
            if u<u0:
                x=u-.62*d*max(0,(u-.712)/.07);y=shape(u,z)+sign*(.004-d)
            else:
                t=(u-u0)/.048
                if t<1:
                    k=t*t
                    x=u0+(roll-u0)*(2*t-k)-(.62+.38*t)*d
                    y=(1-t)*shape(u0,z)+t*(2.006 if rear else -1.997)+sign*(.004-d*(1-.5*t))
                else:
                    k=(u-.83)/.066
                    x=roll+( .808-roll)*k-d
                    y=sign*((2.010 if rear else 2.001)*(1-k)+1.944*k-.5*(1-k)*d)
            return V((s*x,y,z))
        def shell(a,b,n,depth,m,trim=.003):
            # extruded longitudinal sections with a return supporting the glass
            for i in range(n+1):
                u=a+(b-a)*i/n
                row=ring(P(u,z,d) for z,d in [(zlow,depth),(zlow,trim),(zhigh,trim),(zhigh,depth)])
                if i:bridge(prev,row,m,False)
                else:face(row,m)
                prev=row
            face(row,m)
        def pane(key,a,b,n,m):
            start()
            for i in range(n+1):
                u=a+(b-a)*i/n
                edge=.003 if i==0 or i==n or (key=="Running" and i==n//2) else 0
                lo=zlow+.004+edge
                hi=zhigh-.004-edge
                row=ring(P(u,z,d) for z,d in [(lo,.004),(lo+.004,edge),(hi-.004,edge),(hi,.004)])
                if i:bridge(prev,row,m)
                else:face(row,m)
                prev=row
            face(row,m)
            finish(key+side,P((a+b)*.5,cz,.001))
        def well(a,b,depth,n=12):
            # Rounded rectangular bezel blending into a parabolic bowl.
            cx=(a+b)*.5
            w=(b-a)*.49;h=(zhigh-zlow)*.465
            def arc(r,d,p):
                def pow1(x):return (-1 if x<0 else 1)*abs(x)**p
                return ring(P(cx+w*r*pow1(cos((i+.5)*tau/n)),cz+h*r*pow1(sin((i+.5)*tau/n)),d) for i in range(n))
            outer=arc(1,.007,.28)
            bands=[(.84,.013,.4,satin),(.54,depth*.77,.7,mirror),(.23,depth,1,mirror)]
            if not rear and a<.6:bands.insert(1,(.74,depth*.45,.55,mirror))
            prev=outer
            for r,d,p,m in bands:
                row=arc(r,d,p)
                bridge(prev,row,m,m==mirror);prev=row
            face(prev,satin)
            back=arc(.99,depth+.003,.28)
            bridge(back,outer,rub,False);face(back,rub)
            # Replaceable capsule.
            r=.014 if rear else .017
            for i,(k,d) in enumerate([(r*.7,depth+.001),(r,depth*.6),(r*.62,.015)]):
                row=ring(P(cx+k*cos(t*tau/8),cz+k*sin(t*tau/8),d) for t in range(8))
                if i:bridge(prev,row,bulb if i==2 else satin)
                else:face(row,satin)
                prev=row
            face(row,bulb)
        if not rear:
            pane('Headlight',.395,.687,9,lens)
            pane('PositionLamp',.694,.894,10,amber)
            start()
            shell(.39,.691,8,.107,rub,.091)
            # Continuous seal over the inboard part of the assembly.
            a,b=.39,.691
            prev=None
            for inset,d in [(0,.093),(0,.003),(.007,.003),(.007,.093)]:
                us=[a+inset+(b-a-2*inset)*i/8 for i in range(9)]
                row=ring([P(u,zlow+inset,d) for u in us]+[P(u,zhigh-inset,d) for u in us[::-1]])
                if prev:bridge(prev,row,rub,False)
                else:first=row
                prev=row
            bridge(prev,first,rub,False)
            well(.397,.685,.084,32)
            shell(.692,.896,10,.041,rub,.034)
            well(.693,.787,.030,16)
            finish('HeadlightShell'+side,P(.541,cz,.04))
        else:
            pane('Tail light',.607,.708,3,red)
            pane('RearIndicator',.711,.894,8,amber)
            # Two red segments behind one breakable cover.
            pane('Running',.417,.591,6,red)
            pane('Reverse light',.318,.414,3,clear)
            start()
            shell(.603,.896,10,.043,rub,.036)
            well(.606,.708,.032,10)
            well(.71,.79,.032,10)
            finish('TailLight'+side,P(.714,cz,.025))
            start()
            shell(.315,.595,6,.043,rub,.036)
            well(.318,.414,.032,10)
            well(.418,.591,.032,10)
            if s==-1:
                # The boot lock is in the upper half of the RH reversing lens.
                for i,(r,d) in enumerate([(.018,.012),(.018,-.003),(.016,-.006),(.011,-.006),(.010,-.004)]):
                    row=ring(P(.365+r*cos(j*tau/12),.807+r*sin(j*tau/12),d) for j in range(12))
                    if i:bridge(prev,row,mirror if i!=4 else grey,i==1)
                    else:face(row,rub)
                    prev=row
                face(row,satin)
                for i,d in enumerate([-.0041,-.005]):
                    row=ring(P(.365+x,.807+z,d) for x,z in [(-.007,-.001),(.007,-.001),(.007,.001),(-.007,.001)])
                    if i:bridge(prev,row,rub,False)
                    face(row,rub)
                    prev=row
            finish('TrunkLamp'+side,P(.458,cz,.025))
(out/'gear.json').write_text(json.dumps(stats,indent=2))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'gear.blend'))
if '--frames' in sys.argv:
    scene=bpy.context.scene
    bpy.ops.object.camera_add()
    cam=scene.camera=bpy.context.object
    cam.data.clip_start=.01
    scene.render.engine='BLENDER_WORKBENCH'
    scene.render.resolution_percentage=100
    scene.render.resolution_x=740;scene.render.resolution_y=480
    scene.world=bpy.data.worlds.new('Studio');scene.world.color=(.12,.14,.17)
    sh=scene.display.shading;sh.light='STUDIO';sh.color_type='MATERIAL';sh.show_cavity=True;sh.cavity_type='BOTH'
    scene.display.render_aa='8'
    def shot(name,pos,at,lens):
        cam.location=pos;cam.rotation_euler=(V(at)-V(pos)).to_track_quat('-Z','Y').to_euler()
        cam.data.lens=lens
        scene.render.filepath=str(out/(name+'.png'));bpy.ops.render.render(write_still=True)
    shot('Wheel',(1.83,-1.69,.485),hubs['WheelFront_L'],34)
    shot('GearTail',(1.055,3.01,.928),(.566,2.1,.755),51)
    bpy.data.objects['Headlight_L'].hide_render=True
    shot('GearNose',(.9,-2.98,.735),(.576,-2.08,.633),58)
