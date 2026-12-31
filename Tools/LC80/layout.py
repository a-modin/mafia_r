"""1996 Toyota Land Cruiser VX HDJ80L 1HD-FT H151F, Europe LHD, Emerald Green Pearl.
Metres Blender x left, -y front, z up; origin on ground, between axles.
See refs/Exterior-8.jpg (right), -3 (left), -1 front, -5 rear, -12 wheels, preview.jpg.
L 4.820 y=-2.245..2.575; W 1.930 over flares; H 1.890. 275/70R16.
Body responsible for fender flares, ALL glass/seals inc sunroof and slim bars, panels & door frames, wheel wells and structure, sills.
Front metal y=-2.106 at center taper to -2.055 at sides, margin under lamp behind it. Headlights |x|=.40.. .805 and wrap clear corners to .89, z=.925..1.115, extending to y=-2.174. Amber strips below at z=.852. Grille |x|<.40 z=.80..1.115. Bumper z=.49...785 ends at y=-1.935. Hood |x|<.715 y=-2.12..-.76 z=1.124..1.262.
Rear face y=2.46 taper to 2.40; lamps |x|=.748.. .89 z=.735..1.106 wrap to side. Rear bumper z=.44.. .705 ends y=2.01. Trunk upper liftgate |x|<.733 z=1.026..1.83 rear glass; Tailgate lower fold-down |x|<.733 z=.711..1.02. Reverse on lower panel. Rear plate center z=.89. No spare on door.
Side maximum x=.896 at z=1.025, x=.88 at z=.80, x=.85 at sill z=.49. Belt z=1.245 x=.85, glass to z=1.79 x=.755. Doors y=-.69.. .32..1.224 with rear corner cut along rear flare (arches +/- .51 inner .61 outer, top .924/1.023). Handles z=1.09 y=.155/1.067. Strips on doors z=.61-.855. Running boards z=.436. Mirrors y=-.50 z=1.326. Windshield y=-.754 z=1.25 .. y=-.19 z=1.819. Parent rear flare portion to door.
Cabin footwell y=-.625..1.32 z=.565. Driver hip (.435,.055,.843), steering (.435,-.309,1.203); front seats. Rear bench hips y=.998. Rear luggage y=1.35..2.416 floor z=.716. Bay y=-2.06..-.769 x<.71 z=.54..1.118, keep wells clear.
All: save independent .blend meshes only, world positions, identity rotation and scale, pivot local origin on hinge/wheel/centroid as appropriate. Material names Paint (.023,.112,.115 linear), Glass, TireRubber, FlutedGlass, AmberLens, RedLens, ClearLens and otherwise unique. No hierarchy required, send object-parent map.
"""
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/LC80'
hubs={f'Wheel{a}_{s}':(i*x,y,.3957) for a,x,y in [('Front',.7975,-1.425),('Rear',.800,1.425)] for s,i in [('L',1),('R',-1)]}
pivots=dict(hubs,Door_Front_L=(.878,-.685,1.07),Door_Front_R=(-.878,-.685,1.07),
            Door_Rear_L=(.881,.331,1.07),Door_Rear_R=(-.881,.331,1.07),
            Hood=(0,-.766,1.25),Trunk=(0,2.218,1.822),Tailgate=(0,2.46,.717))
stations=[(-2.106,.812,.84,1.124),(-1.95,.876,1.04,1.171),(-1.425,.896,1.052,1.208),(-.755,.896,1.093,1.26),(-.19,.896,1.116,1.82),(.02,.896,1.116,1.872),(.55,.896,1.116,1.89),(1.425,.896,1.116,1.885),(2.10,.885,1.116,1.862),(2.229,.874,1.116,1.813),(2.415,.865,1.115,1.249),(2.46,.76,.971,1.103)]
if __name__=='__main__':
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    v=[]; f=[]
    for y,x,b,z in stations:
        h=min(1.245,z-.015)
        strip=[(x*.88,.475),(x,.56),(x,b),(x*.91,h),(.73,z-.035),(0,z)]
        strip+= [(-a,c) for a,c in strip[-2::-1]]
        k=len(v)
        v.extend([(a,y,c) for a,c in strip])
        if k:
            f.extend((i-11,i-10,i+1,i) for i in range(k,k+10))
    m=bpy.data.meshes.new("Sections");m.from_pydata(v,[],f)
    bpy.context.collection.objects.link(bpy.data.objects.new("Sections",m))
    for k,p in hubs.items():
        bpy.ops.mesh.primitive_cylinder_add(vertices=32,radius=.3957,depth=.275,location=p,rotation=(0,1.57079633,0))
        bpy.context.object.name=k
    for k,p in pivots.items():
        if k not in hubs: bpy.ops.object.empty_add(location=p,radius=.05);bpy.context.object.name=k
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'layout.blend'))
