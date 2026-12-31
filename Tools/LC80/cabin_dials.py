"""Generate the shared HDJ80 instrument & detail atlas using Pillow."""
from PIL import Image,ImageDraw,ImageFont
from math import sin,cos,pi
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/LC80'
image=Image.new('RGB',(2048,1024),'#161823')
d=ImageDraw.Draw(image)
white='#fffcf0';off='#909497';needle='#ffa613';red='#ee3b20';grey='#333844';black='#0c0e13'
def label(x,y,t,z=22,color=white):
    font=ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial Bold.ttf',z)
    d.text((x,y),t,font=font,fill=color,anchor="mm")
def polar(x,y,deg,r):return (x+r*sin(pi*deg/180),y-r*cos(pi*deg/180))
def circle(x,y,r,c):d.ellipse((x-r,y-r,x+r,y+r),fill=c)
def line(a,b,w=4,c=white):d.line([a,b],fill=c,width=w)
def din(x,y,t):
    for i,letter in enumerate(t):
        px=x+i*24
        d.rectangle((px-11,y-15,px+11,y+15),fill='#171717')
        label(px,y,letter,27)
for x,tach in [(483,True),(1053,False)]:
    y=254
    circle(x,y,216,black)
    circle(x,y,208,'#2b2e37')
    steps=30 if tach else 36
    for i in range(steps+1):
        a=-116+i*(232 if tach else 220)/steps
        pitch=5 if tach else 4
        line(polar(x,y,a,205),polar(x,y,a,176 if i%pitch==0 else 183),7 if i%pitch==0 else 4,red if tach and i>21 else white)
        if i%pitch==0:label(*polar(x,y,a,145),str(i//pitch if tach else i*5),34)
    if tach:
        for xx in (x-58,x+58):circle(xx,177,12,black);circle(xx,177,7,'#702124')
        label(x-58,210,'T.BELT',18)
    else:
        din(x-60,202,'061827')
        din(x-37,316,'0385')
    label(x,359,'x1000r/min' if tach else 'km/h',24)
    line((x,y),polar(x,y,-89 if tach else -116,202),8,needle)
    circle(x,y,34,black);circle(x,y,30,'#44444b')
    d.rectangle((x-213,387,x+213,481),fill='#161823')
    d.rectangle((x-205,401,x+205,451),fill='#12131b')
for x,s in [(140,1),(1396,-1)]:
    for y,t,b,a in [(177,'H','L',25),(314,'H','C',32)] if s==1 else [(177,'18V','0',30),(314,'F','E',9)]:
        circle(x,y,93,'#25272e')
        for i in range(-2,3):
            ang=90*s+i*15
            line(polar(x,y,ang,95),polar(x,y,ang,59 if i%2==0 else 79),5)
        for i in range(-30,30):line(polar(x,y,90*s+i,57),polar(x,y,90*s+i+1,57),3)
        label(x+s*77,y-66,t,23);label(x+s*77,y+66,b,23)
        line((x,y),polar(x,y,s*(90+a),91),7,needle);circle(x,y,20,'#14151b')
for s in (-1,1):
    x=768+s*86
    d.polygon([(x-20*s,63),(x+18*s,63),(x+18*s,50),(x+41*s,73),(x+18*s,96),(x+18*s,82),(x-20*s,82)],fill='#0e1518')
d.rectangle((750,133,786,436),fill='#13141a')
# Control head for factory HVAC, cassette and radio stack.
d.rectangle((0,512,767,1023),fill='#121316')
for j,t in enumerate(['A/C','AUTO','OFF','LO','MED','HI','F/R']):
    x=15+j*106
    d.rounded_rectangle((x,530,x+99,589),radius=6,fill=grey)
    label(x+50,559,t,24)
for i in range(20):
    d.rectangle((68+22*i,612,85+22*i,631),fill='#2678cc' if i<9 else red)
line((70,658),(508,658),6,grey);d.rectangle((330,640,386,672),fill='#545867')
label(637,643,'22.5°C',38,'#9ddd91')
d.rectangle((114,707,664,861),fill=black)
d.rectangle((184,741,594,829),fill='#182625')
label(389,785,'FM1  100.8   ST',44,'#96cb9f')
for x in (74,694):
    circle(x,787,52,grey);circle(x,787,47,black);line((x,741),(x,752))
for i,t in enumerate(['1','2','3','4','5','6','AM','FM']):
    x=21+91*i
    d.rounded_rectangle((x,872,x+80,918),4,fill='#23262c')
    label(x+39,897,t,20)
label(130,964,'TOYOTA',28,off);label(510,966,'AUTO REVERSE   •   DOLBY NR',22,off)
# Engine labels and moulded steering-wheel badge
d.rectangle((780,528,1500,688),fill='#232527')
label(1140,612,'1HD-FT',142)
d.rectangle((780,706,1500,884),fill='#989CA3')
label(1140,800,'24 VALVE',118,'#656b76');label(1140,794,'24 VALVE',118,'#d7dbe0')
d.rectangle((780,910,1500,1010),fill='#1d6486');label(1140,963,'TURBO DIESEL',70)
d.rectangle((1540,4,2043,507),fill='#27303b')
for ring in [(1620,96,1964,310),(1731,97,1853,309),(1630,90,1954,203)]:
    d.ellipse(ring,outline='#b8c2c7',width=16)
label(1792,377,'SRS AIRBAG',37,off)
d.rectangle((1540,530,2043,793),fill='#1f2c32');label(1792,662,'13:42',136,'#82b387')
d.rectangle((1540,816,2043,1023),fill='#1769b4');d.rectangle((1566,844,2011,988),fill=white)
label(1792,922,'12V     80D26',52,'#103b7c')
image.save(out/'LC80Dials.png')
