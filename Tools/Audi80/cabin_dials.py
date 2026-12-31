"""European Audi 80 1.8 S instruments and five-speed pattern, see ref5, ref25."""
from PIL import Image,ImageDraw,ImageFont
from math import sin,cos,pi
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'Artifacts/Audi80'
image=Image.new('RGB',(2048,1024),'#121316')
d=ImageDraw.Draw(image)
white='#fffcf0';off='#909497';amber='#eb6731';grey='#333844';black='#0c0e13';lcd='#82eed1'
def label(x,y,t,z=22,color=white):
    font=ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial Bold.ttf',z)
    d.text((x,y),t,font=font,fill=color,anchor="mm")
def polar(x,y,deg,r):return (x+r*sin(pi*deg/180),y-r*cos(pi*deg/180))
def circle(x,y,r,c):d.ellipse((x-r,y-r,x+r,y+r),fill=c)
def line(a,b,w=4,c=white):d.line([a,b],fill=c,width=w)
for x,tach in [(456,True),(1080,False)]:
    y=252
    circle(x,y,245,black)
    circle(x,y,238,'#1f2124')
    steps=35 if tach else 44
    for i in range(steps+1):
        a=-142+268*i/steps
        pitch=5 if tach else 4
        line(polar(x,y,a,232),polar(x,y,a,196 if i%pitch==0 else 214),6 if i%pitch==0 else 3,amber if tach and i>31 else white)
        if i%pitch==0:label(*polar(x,y,a,172),str(i*(2 if tach else 5)),28)
    if tach:label(x,y-55,'1/min x 100',17)
    else:
        d.rectangle((x-99,y-77,x+99,y-45),fill=black)
        label(x,y-59,'1 3 0 8 9 2',24)
        d.rectangle((x-70,y+59,x+70,y+91),fill=black)
        label(x,y+75,'0 6 1 4',22)
        label(x,y+126,'km/h',20)
    line((x,y),polar(x,y,-142,212),9,amber)
    circle(x,y,19,'#101215')
for x,a,t in [(114,-16,['50','120']),(1422,13,['R','1/1'])]:
    circle(x,349,112,black);circle(x,349,106,'#222327')
    for j in range(-4,5):line(polar(x,389,j*12,134),polar(x,389,j*12,111),3)
    for s,txt in zip([-1,1],t):label(*polar(x,389,s*44,90),txt,18)
    line((x,389),polar(x,389,a,127),6,amber)
    circle(x,389,12,'#131318')
for j in range(4):
    for k in range(3):d.rectangle((704+45*k,230+34*j,745+45*k,261+34*j),fill='#242427')
# Blaupunkt-era cassette receiver, vent section, heater face, accessory switches.
d.rectangle((0,512,767,767),fill='#252528')
d.rectangle((34,540,324,586),fill=black)
label(173,618,'Audi gamma',23)
d.rectangle((355,537,727,615),fill=black)
label(556,572,'FM  103.7   TP',34,'#b37550')
for i,c in enumerate(['B','T','1','2','3','4','5','6']):
    x=180+72*i
    d.rectangle((x-30,659,x+30,725),fill=black)
    label(x,695,c,19)
circle(73,686,52,black);circle(73,686,43,grey)
d.rectangle((0,768,767,1023),fill='#191a1c')
for i,x in enumerate([136,384,632]):
    for j in range(-7,8):
        line(polar(x,900,j*19,108),polar(x,900,j*19,94),10 if i==1 else 4,
             ('#3d95cd' if j<0 else '#e2522f') if i==1 else white)
    circle(x,900,76,black)
for i,t in enumerate(['off',' ! ',' < ',' > ',' ~ ',' + ','ABS',' / ']):
    x=780+95*i
    d.rectangle((x,512,x+92,680),fill='#2b2c2f',outline=off,width=2)
    label(x+46,564,t,19)
for i in range(3):
    x=780+i*256
    d.rectangle((x,690,x+242,1023),fill='#0c1012',outline='#545456',width=5)
    for j in range(5):line((x,713+j*70),(x+240,713+j*70),6,'#424347')
    for j in range(7):line((x+22+j*33,693),(x+22+j*33,1020),6,'#626565')
    d.rectangle((x+107,821,x+135,898),fill='#737374')
# Wheel horn pad and 5-speed shifter.
d.rectangle((1540,4,2045,255),fill='#252627')
for i in range(4):
    x=1633+i*106
    for q,c in [(4,'#080809'),(-2,'#454749')]:
        d.ellipse((x-73,53+q,x+73,199+q),outline=c,width=11)
d.rectangle((1540,512,2047,1023),fill='#131518')
for x,t,u in [(1634,'1','2'),(1793,'3','4'),(1952,'5','R')]:
    label(x,600,t,70);label(x,934,u,70)
    line((x,660),(x,874),10)
line((1634,767),(1952,767),10)
image.save(out/'Audi80Dials.png')
