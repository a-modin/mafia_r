"""ZAZ-968M, USSR 1986. Metres in Blender. X left, -Y front, Z up.
Dimensions taken from fig. 1 of Fuchadji & Stryuk (1988). Vertical
ordinates correspond to the car at kerb weight. Y measured from mid-axles.
"""
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/ZAZ968M'
hubs={'WheelFront_L':(.614,-1.08,.302),'WheelFront_R':(-.614,-1.08,.302),
      'WheelRear_L':(.606,1.08,.302),'WheelRear_R':(-.606,1.08,.302)}
# y, half width, shoulder, centre of deck / roof
stations=[(-1.63,.65,.803,.843),(-1.54,.70,.81,.875),(-1.08,.728,.82,.91),
          (-.74,.737,.825,.923),(-.64,.742,.826,.97),(-.34,.745,.83,1.34),
          (-.18,.745,.83,1.386),(.28,.745,.83,1.4),(.74,.742,.83,1.383),
          (.87,.737,.83,1.34),(1.14,.733,.83,.957),(1.21,.73,.83,.934),
          (1.7,.716,.828,.908),(1.87,.696,.82,.89),(1.92,.66,.818,.84)]
# Lid names refer to game slots, front and rear respectively.
pivots=dict(hubs,Door_Front_L=(.746,-.664,.81),Door_Front_R=(-.746,-.664,.81),
            Hood=(0,-.766,.92),Trunk=(0,1.215,.935))
# front face y=-1.63; rear face y=1.92. Headlight center x=+-.578,z=.704;
# side repeater y=-1.445 z=.675. Tail lamp x=+-.492,z=.687, size .34 x .136.
# door y=-.657..+.275 z=.308.. .923 at belt, side glass X=.673.. .555 at top z=1.32
# engine opening |x|<.57 y=1.22..1.875, luggage |x|<.56 y=-1.56..-.77
# Cabin y=-.72..1.05. Driver hips (+.315,.105,.515), steering centre (+.315,-.25,.875).
if __name__=='__main__':
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    v=[]; f=[]
    for y,x,b,z in stations:
        h=min(.92,z-.015)
        strip=[(x*.88,.25),(x,.56),(x,b),(x*.91,h),(.55,z-.035),(0,z)]
        strip+= [(-a,c) for a,c in strip[-2::-1]]
        k=len(v)
        v.extend([(a,y,c) for a,c in strip])
        if k:
            f.extend((i-11,i-10,i+1,i) for i in range(k,k+10))
    m=bpy.data.meshes.new("Sections");m.from_pydata(v,[],f)
    bpy.context.collection.objects.link(bpy.data.objects.new("Sections",m))
    for k,p in hubs.items():
        bpy.ops.mesh.primitive_cylinder_add(vertices=32,radius=.302,depth=.155,location=p,rotation=(0,1.57079633,0))
        bpy.context.object.name=k
    for k,p in pivots.items():
        if k not in hubs: bpy.ops.object.empty_add(location=p,radius=.05);bpy.context.object.name=k
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'layout.blend'))
