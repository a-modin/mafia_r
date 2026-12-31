"""Glass, metal and shut-line landmarks, metres in body frame."""
from layout import flank, nose, tail, belt

def mix(x,y,t):
    return x+(y-x)*t

def curve(samples,x):
    for (a,y),(b,z) in zip(samples,samples[1:]):
        if x<=b:
            return mix(y,z,max(0,(x-a)/(b-a)))
    return samples[-1][1]

def width(t,rear=False):
    return mix(.737,.584 if rear else .590,t)+.008*4*t*(1-t)

def windshield(x,t,rear=False):
    """x physical metres, t 0 lower edge to 1 upper edge; returns x,y,z."""
    u=(x/width(t,rear))**2
    if rear:
        y=mix(1.694-.093*u,1.05-.087*u,t)+.015*4*t*(1-t)
        z=mix(.994-.015*u,1.352-.03*u,t)+.014*4*t*(1-t)
    else:
        y=mix(-.96+.110*u,-.28+.092*u,t)-.017*4*t*(1-t)
        z=mix(.882+.007*u,1.31-.027*u,t)+.009*4*t*(1-t)
    return x,y,z

def panel(t,k=False):
    z=mix(.278,.958 if k else .904,t)
    a=curve([(.28,-.812),(.55,-.823),(.745,-.822),(.84,-.804),(.905,-.758)],z)
    b=.255+.011*max(0,(z-.76)/.18)
    c=curve([(.28,.885),(.39,.89),(.5,.934),(.57,.964),(.68,1.06),(.79,1.113),(.86,1.104),(.97,1.067)],z)
    return (b,c) if k else (a,b)

def side(y,z):
    return curve([(.17,.749),(.206,.798),(.27,.814),(.36,.824),(.473,.8345),(.57,.835),(.66,.8335),(.78,.826),(.86,.814),(.909,.797),(.96,.783),(1.05,.752),(1.22,.68),(1.34,.617)],z)-.032*min(1,max(0,(abs(y)-1.61)/.335)**1.72)
