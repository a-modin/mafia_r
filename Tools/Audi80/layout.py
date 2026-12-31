"""Germany Audi 80 B3 Typ 89 1.8 S Kat PM 5MT 1990 LHD. See References/Audi80/profile.jpg and ref1,3,5,7,11,15,23,25,27,29 (Audi 80 NL launch brochure). 
Metres Blender world X left, -Y front, Z up, origin ground at midpoint of axles. Meshes only applied transforms world locations, NO parenting in part files. Paint linear (.205,.021,.043), Glass, TireRubber, Gasket black, others unique. Names as Tools/ZJ/assembly.py, importer.
Dimensions mm ±5: 4393 x 1695 excluding mirrors x 1397, base 2546 tracks 1411/1430, 175/70 R14. Estimates from side photo (perspective and gutter), ±60mm ±4°: overhangs 927+920, sill Z .175, arch crowns .65 clearance .05, moulding .50-.57, handles .835-.876, bumper top .524 front .585 rear. Hood chord 7.7°, front glass 32°, roof 1°, rear glass -29°, deck -2°. Width mirrors ~1.93. Floor .275, hip (.355,-.03,.49), rear y=.805. Engine y=-1.98..-.96 x ±.65 max z=.73 less arches. Cargo y=1.22..2.065 floor .43. 
FRONT Bumper y=-2.200..-1.63 z=.17.. .524, x .84. grille |x|<.39, lamp .39.. .808 turn outer .69.. .808 wrap side to y=-1.94. z=.553.. .704. Body provides painted bottom strip z=.51.. .553 and hood above; fender starts y=-1.95 below .704, lip over lamp. 
REAR bumper y=1.63..2.193 z=.28.. .585, x .84. lamps .315.. .812 z=.669.. .849, amber .709.. .812 wrapping forward to y=1.94. fixed outer block x=.60.. .812; inner block on Trunk x=.315.. .60 reverse inner .315.. .415. Trunk drops to .589; width ±.695 taper to ±.60 under .85. Body painted fixed strip under outer block. rear plate trunk z=.753 flat plane y=2.130. Fixed triangular rear quarter lights separate Glass_SideRear_L/R. 
"""
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/Audi80'
hubs={f'Wheel{a}_{s}':(i*x,y,.3003) for a,y,x in [('Front',-1.273,.7055),('Rear',1.273,.715)] for s,i in [('L',1),('R',-1)]}
pivots=dict(hubs,Door_Front_L=(.814,-.85,.9),Door_Front_R=(-.814,-.85,.9),
            Door_Rear_L=(.814,.233,.92),Door_Rear_R=(-.814,.233,.92),
            Hood=(0,-.96,.882),Trunk=(0,1.694,.994))
def nose(x,z=.63):return -2.153+.15*(z-.63)+.134*(abs(x)/.81)**3
def tail(x,z=.75):return 2.154-.055*(z-.75)-.104*(abs(x)/.812)**4
def belt(y): return .9+.033*(y+.86)
def flank(z): # max skin before protection strip
    return min(.835,.835-.15*max(0,z-.68)-.31*max(0,z-.94)-.20*max(0,.39-z))
profile=[(-2.2,.51),(-2.14,.704),(-2.06,.757),(-1.83,.8),(-1.45,.845),(-.96,.882),(-.28,1.31),(-.12,1.358),(.39,1.393),(.6,1.397),(.895,1.385),(1.05,1.352),(1.694,.994),(2.08,.981),(2.139,.85),(2.15,.59),(2.193,.565)]
if __name__=='__main__':
    import bpy,json,math
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    v=[]; f=[]
    for y,z in profile:
        x=min(.835,.68+min(y+2.2,2.193-y)*.77)
        h=min(belt(y),z-.04)
        strip=[(x*.90,.18),(x,.525),(min(x,flank(h)),h),(min(x,flank(z))-.04,z-.025),(0,z)]
        strip+= [(-a,c) for a,c in strip[-2::-1]]
        k=len(v)
        v.extend([(a,y,c) for a,c in strip])
        if k:f.extend((i-9,i-8,i+1,i) for i in range(k,k+8))
    m=bpy.data.meshes.new("Sections");m.from_pydata(v,[],f)
    bpy.context.collection.objects.link(bpy.data.objects.new("Sections",m))
    for k,p in hubs.items():
        bpy.ops.mesh.primitive_cylinder_add(vertices=32,radius=.3003,depth=.175,location=p,rotation=(0,1.57079633,0))
        bpy.context.object.name=k
    for k,p in pivots.items():
        if k not in hubs: bpy.ops.object.empty_add(location=p,radius=.05);bpy.context.object.name=k
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'layout.blend'))
    (out/'draft.json').write_text(json.dumps([[v.co.y,v.co.z] for v in list(m.vertices)[4::9]]))
