"""Common stations for all the ZJ lofts, in metres relative to the axles.
The frames, lights, glass and their hinges must use the same section at a seam.
"""
from mathutils import Vector

def ramp(x,a,b):
    return min(1.,max(0.,(x-a)/(b-a)))

def section(name,p):
    x,y,z=p
    # Keep the mounting plates and the entire optional guard rigid.
    if name in ('BrushGuard','Plate_Frame_Front'):
        return Vector((x,y+.046,z))
    if name.startswith('Handle_'):
        return Vector((x,y,z+(.050 if name[7]=='F' else .059)))
    if name.startswith('Trim_F') and name!='Trim_Fixed':
        return Vector((x,y+.035,z+.045))
    # Carry the rising sill through the fixed quarters and across the rear pane.
    belt=.038*ramp(y,-.58,2.)*ramp(z,1.019,1.069)*ramp(1.56-z,0,.49)
    if y<-.79:
        # The grille is raked and the side markers turn back into the wings.
        # Taper out ahead of the tyre, well before the scuttle.
        nose=ramp(-y,1.87,1.995)
        rake=ramp(z,.699,.96)*(.038+.029*ramp(abs(x),.46,.825))
        y+=nose*(.046+rake)
    elif y>.6:
        # 1JA802 overhangs 810 / 1000. Additional rake above the waist
        # gives a 0.573:1 rear screen. Continue over the roof to its seam.
        waist=ramp(y,1.82,2.005)
        pillar=ramp(y,.6,1.08)
        y+=.045*waist-.240*min(.541,max(0.,z-1.048))*pillar
        if name=='Trim_Fixed' and z<.5:
            z+=.089*ramp(y,1.74,2.12)
    return Vector((x,y,z+belt))

def fit(objects):
    import bpy
    bpy.context.view_layer.update()
    for ob in objects:
        if ob.type!='MESH' or ob.name.startswith(('Wheel','Tire_')):continue
        origin=ob.location.copy()
        pivot=section(ob.name,origin)
        for v in ob.data.vertices:
            v.co=section(ob.name,v.co+origin)-pivot
        ob.location=pivot
        ob.data.update()
    bpy.context.view_layer.update()
