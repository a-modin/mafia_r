"""Jeep Grand Cherokee ZJ Limited US 1996 facelift 5.2 V8. References/ZJ/2.jpg profile, 13-14 right, 8-12 rear, 0,15-21 front, 3-4 cabin 5 motor 22 wheel.
Blender metres X left -Y front Z up, ground midway between axles. 4.500 x 1.800 x 1.648 plus rails. Component lofts below are before sections.fit(). P225/70R16
Final bumper planes y=-2.155 / +2.345, centre of base y=0. Guard to -2.277. Body half-width .900 at the flares.
Finished front screen from y=-.760 z=1.148 to y=-.183 z=1.574. Hood hinge y=-.753 z=1.155.
Body lofts include seals, glass, door skins, wheel wells and side mouldings. Doors y=-.79.. .281..1.174 z=.43+.
Rear screen starts at section y=2.228 z=1.048. sections.fit() applies the overhang, tailgate rake and rising beltline
to the upper shell, seals, hinges and trim. Read Artifacts/ZJ/dimensions.json for component bounds after fitting.
Cabin floor z=.46 y=-.735..1.25. driver hip (.403,-.012,.692) steering (.403,-.36,1.04). bench hips y=.914. luggage y=1.24..2.172 floor .62 spare left. engine bay |x|<.681 y=-2.035..-.783 z=.45.. .951 avoid wells.
Mesh objects only identity rotation/scale world positions, no parents. Names match Tools/LC80/assembly.py, material Paint (.09,.136,.075) Glass TireRubber FlutedGlass AmberLens ClearLens RedLens otherwise unique.
"""
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/ZJ'
hubs={f'Wheel{a}_{s}':(i*.7365,y,.3607) for a,y in [('Front',-1.345),('Rear',1.345)] for s,i in [('L',1),('R',-1)]}
pivots=dict(hubs,Door_Front_L=(.84,-.785,.92),Door_Front_R=(-.84,-.785,.92),
            Door_Rear_L=(.847,.29,.92),Door_Rear_R=(-.847,.29,.92),
            Hood=(0,-.753,1.155),Trunk=(0,2.045,1.589))
stations=[(-2.055,.825,.81,.975),(-1.95,.847,.845,.99),(-1.345,.856,.855,1.112),(-.755,.856,.855,1.158),(-.183,.856,.855,1.59),(.02,.856,.855,1.637),(.55,.856,.855,1.648),(1.345,.856,.855,1.64),(1.966,.856,.855,1.62),(2.045,.856,.855,1.585),(2.192,.846,.855,1.078),(2.222,.67,.855,1.05)]
if __name__=='__main__':
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    v=[]; f=[]
    for y,x,b,z in stations:
        h=min(1.065,z-.015)
        strip=[(x*.88,.38),(x,.43),(x,b),(x*.96,h),(.711,z-.035),(0,z)]
        strip+= [(-a,c) for a,c in strip[-2::-1]]
        k=len(v)
        v.extend([(a,y,c) for a,c in strip])
        if k:
            f.extend((i-11,i-10,i+1,i) for i in range(k,k+10))
    m=bpy.data.meshes.new("Sections");m.from_pydata(v,[],f)
    bpy.context.collection.objects.link(bpy.data.objects.new("Sections",m))
    for k,p in hubs.items():
        bpy.ops.mesh.primitive_cylinder_add(vertices=32,radius=.3607,depth=.225,location=p,rotation=(0,1.57079633,0))
        bpy.context.object.name=k
    for k,p in pivots.items():
        if k not in hubs: bpy.ops.object.empty_add(location=p,radius=.05);bpy.context.object.name=k
    import sys
    sys.path.insert(0,str(Path(__file__).parent))
    from sections import section
    for v in m.vertices:v.co=section("Body",v.co)
    for o in bpy.context.scene.objects:
        if o.type=="EMPTY":o.location=section(o.name,o.location)
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'layout.blend'))
