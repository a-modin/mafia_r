"""Generate contact surfaces and blade motion from the same pressings as the FBX."""
import math,json
from math import sin,cos,pi
from layout import out
from surfaces import mix,curve,width,windshield
from body import hoodpoint,shoulder,deck,aftedge
from mathutils import Vector,Quaternion

def unity(p):return [-p[0],p[2],-p[1]]
def sample():
    surfaces=[]
    def sheet(name,parent,cols,rows,fn):
        low=[];high=[]
        for j in range(rows+1):
            t=.5-.5*cos(pi*j/rows)
            for i in range(cols+1):
                u=cos(pi*i/cols)
                x,y,z,roll=fn(u,t)
                allowance=.009
                if name in ('Hood','Trunk'):allowance+=.004
                if name.startswith('Glass'):allowance=.008
                z+=allowance
                low.extend(unity((x,y,z)))
                depth=(.095 if name=='Body' else .073)*(1+.058*sin(10*x+4*y)+.037*cos(13*y-6*x)+.025*sin(21*y+17*x))
                # Overlap both rakes at the header. The roof edge rolls down
                # onto the higher end of the screen drift, hiding the joint.
                if name=='Body':
                    lip=(1-t)**20+t**20
                    depth-=.028*lip
                    y+=.016*(t**20-(1-t)**20)
                elif name.startswith('Glass'):
                    v=t if name=='Glass_Windshield' else 1-t
                    depth+=.029*v**14
                    y+=(.012 if name=='Glass_Windshield' else -.012)*v**10
                high.extend(unity((x*(1+.022*roll),y,z+depth*(1-roll)-.017*roll)))
        surfaces.append(dict(name=name,parent=parent,cols=cols,rows=rows,seat=low,full=high))
    def bonnet(u,t):
        x,y,z=hoodpoint(1,abs(u),t)
        return math.copysign(x+.007*abs(u),u),y-.009+.024*t,z,(1-t)**38
    def lid(u,t):
        x,y,z=deck(1,abs(u),t)
        return math.copysign(x+.006*abs(u),u),y-.017+.024*t,z,t**50
    sheet('Hood','Hood',20,16,bonnet)
    sheet('Trunk','Trunk',20,12,lid)
    def wing(u,t,s,rear):
        a=(1+s*u)*.5
        x,y,z=(aftedge if rear else shoulder)(s,a,t)
        return x+s*mix(-.009,.008,a),y+(.02*t-.012),z,max(a**5,t**50 if rear else (1-t)**38)
    for s in (-1,1):
        for rear in (False,True):
            sheet(('Quarter ' if rear else 'Fender ')+str(-s),'Body',8,12 if rear else 16,lambda u,t:wing(u,t,s,rear))
    def screen(u,t,back):
        v=1-t if back else t
        x,y,z=windshield(u*width(v,back),v,back)
        return x+mix(.065,.049,v)*u**5,y+.016*(t-.5),z+.009*u**6,u**22
    sheet('Glass_Windshield','Glass_Windshield',20,12,lambda u,t:screen(u,t,False))
    sheet('Glass_Rear','Glass_Rear',20,12,lambda u,t:screen(u,t,True))
    def roof(u,t):
        a=windshield(u*width(1),1)
        b=windshield(u*width(1,True),1,True)
        y=mix(a[1],b[1],t)
        z=curve([(0,1.31),(.032,1.328),(.075,1.346),(.146,1.363),(.265,1.378),(.415,1.388),(.556,1.395),(.664,1.397),(.786,1.393),(.86,1.388),(.942,1.375),(.983,1.361),(1,1.352)],t)
        return mix(a[0],b[0],t)+.018*4*t*(1-t)*u+.053*u**7,y+.021*(t-.5),z-mix(.027,.03,t)*u*u,u**22
    sheet('Body','Body',22,18,roof)
    (out/'caps.json').write_text(json.dumps(dict(items=surfaces)))
