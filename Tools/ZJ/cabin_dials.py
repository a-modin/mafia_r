"""Generate ZJ_Dials using Pillow. Static US cluster and controls from refs 34 and 37."""
from PIL import Image,ImageDraw,ImageFont
from math import sin,cos,pi
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/ZJ'
image=Image.new('RGB',(2048,1024),'#262931')
d=ImageDraw.Draw(image)
white='#fffcf0';off='#909497';amber='#ffbf5d';grey='#333844';black='#0c0e13';lcd='#82eed1'
def label(x,y,t,z=22,color=white):
    font=ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial Bold.ttf',z)
    d.text((x,y),t,font=font,fill=color,anchor="mm")
def polar(x,y,deg,r):return (x+r*sin(pi*deg/180),y-r*cos(pi*deg/180))
def circle(x,y,r,c):d.ellipse((x-r,y-r,x+r,y+r),fill=c)
def line(a,b,w=4,c=white):d.line([a,b],fill=c,width=w)
for x,tach in [(561,True),(973,False)]:
    y=226
    circle(x,y,200,black)
    circle(x,y,195,'#30333a')
    steps=35 if tach else 24
    for i in range(steps+1):
        a=-112+i*(224 if tach else 210)/steps
        pitch=5 if tach else 2
        line(polar(x,y,a,190),polar(x,y,a,163 if i%pitch==0 else 175),6 if i%pitch==0 else 3,amber if tach and i>26 else white)
        if i%pitch==0 and (tach or i):label(*polar(x,y,a,139),str(i//pitch if tach else i*5),29)
    if not tach:
        for i in range(20,181,20):
            a=-112+i*210/193
            line(polar(x,y,a,116),polar(x,y,a,110),5,amber)
            if i%40==20:label(*polar(x,y,a,96),str(i),17,amber)
        d.rectangle((x-76,331,x+76,365),fill=black)
        label(x,349,'0 8 8 0 7 6',24,lcd)
        label(x-50,288,'MPH',19)
        label(x+50,288,'km/h',19,amber)
    else:label(x,290,'x 1000 rpm',19)
    line((x,y+34),(x,y+190),2,'#848484')
    line((x,y),polar(x,y,-94 if tach else -112,183),9)
    line((x,y),polar(x,y,87,72),15,black)
    circle(x,y,32,black);circle(x,y,28,'#393c44')
    d.rectangle((x-200,445,x+200,482),fill='#171a24')
for i,(x,y,t,a) in enumerate([(114,389,['E','F'],-24),(243,196,['9','19'],0),(1290,196,['0','80'],9),(1417,389,['100','260'],-12)]):
    circle(x,y,99,black);circle(x,y,95,'#32343b')
    y+=39
    for j in range(-4,5):
        line(polar(x,y,j*11,126),polar(x,y,j*11,98 if j%2==0 else 110),4)
    for s,txt in zip([-1,1],t):label(*polar(x,y,s*44,82),txt,19)
    label(x,y-48,['FUEL','V','OIL','210'][i],18,amber)
    line((x,y),polar(x,y,a,122),6);circle(x,y,19,'#19191e')
# Cassette/CD receiver
d.rectangle((0,512,767,868),fill='#16171b')
def button(x,y,w,h,t,z=18):
    d.rounded_rectangle((x-w/2,y-h/2,x+w/2,y+h/2),radius=8,fill='#1d2027',outline=grey,width=4)
    label(x,y,t,z)
button(474,545,543,36,'CD')
button(80,572,130,86,'VOL')
button(46,662,69,41,'PWR')
button(128,662,79,41,'SCAN')
button(227,627,62,107,'SEEK')
button(694,627,76,107,'TUNE')
d.rectangle((269,574,647,682),fill=black)
label(451,626,'11:30',57,lcd)
button(459,723,250,57,'AUTO REVERSE')
for i,t in enumerate(['BASS','MID','TREB']):
    x=40+51*i
    label(x,718,t,13)
    button(x,786,38,95,'=')
for i,t in enumerate(['AM/FM','CD','TAPE']):button(220,720+i*46,100,42,t)
for i,t in enumerate(['1','2','3','4','5','6']):button(313+56*i,807,55,42,t)
button(687,765,98,126,'BAL')
# Climate panel and lighting control
d.rectangle((0,874,767,1023),fill='#13161d')
for x in [173,345]:
    for j in range(-7,8):
        line(polar(x,949,j*17,67),polar(x,949,j*17,60),3)
    circle(x,949,51,grey)
label(71,945,'AUTO',16);label(443,958,'OFF',16)
label(562,907,'Lo    *    A/C',26,lcd)
button(692,921,99,51,'A/C')
button(692,981,99,51,'RECIRC')
for j,t in enumerate(['HI','OFF','LO','PUSH']):
    button(845+j*170,921,151,87,t,32)
# Console and wheel
d.rectangle((780,528,1500,688),fill='#0c0c10')
for i,t in enumerate(['P','R','N','D','2','1']):label(840+i*119,612,t,85)
d.rectangle((780,706,1500,884),fill='#35251b')
label(1140,800,'Jeep',118,'#bb925c')
d.rectangle((1540,4,2043,507),fill='#30343f')
label(1792,216,'Jeep',155,'#1c1e25');label(1789,214,'Jeep',155,'#515661')
label(1792,377,'SRS AIRBAG',37,off)
# Engine labels
d.rectangle((1540,530,2043,793),fill='#14161b');label(1792,663,'12 V   |   650 A',61)
label(1792,598,'MAINTENANCE FREE',30,amber);label(1792,734,'TOP POST      +     NEG GROUND',29)
d.rectangle((1540,816,2043,1023),fill='#19191b');d.rectangle((1566,844,2011,910),fill='#e8cc33')
label(1792,878,'CAUTION    FAN',50,'#242227')
label(1792,955,'5.2 L  •  V8    GASOLINE',33)
image.save(out/'cabinDials.png')
