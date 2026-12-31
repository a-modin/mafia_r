"""Generate original instrument face texels at print resolution (Python + Pillow)."""
from PIL import Image,ImageDraw,ImageFont
from pathlib import Path
import math
out=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Interior'
out.mkdir(parents=True,exist_ok=True)
font='/System/Library/Fonts/Supplemental/Arial Narrow Bold.ttf'
for i,(label,numbers,angle) in enumerate([
    ('КМ/Ч','0 20 40 60 80 100 120 140 160',126),
    ('Б','0 ½ П',68), ('°C','40 80 120',68), ('КГС/СМ²','0 2 4 6',68), ('А','−30 0 +30',68)
]):
    paper='#f3edd6'; face='#202424'
    im=Image.new('RGB',(1024,1024),face)
    d=ImageDraw.Draw(im)
    def tx(xy,val,sz,colour=paper):
        d.text(xy,val,font=ImageFont.truetype(font,sz),fill=colour,anchor='mm')
    def at(a,r):
        return 512+r*math.sin(math.radians(a)),(512 if i==0 else 683)-r*math.cos(math.radians(a))
    nums=numbers.split()
    count=(len(nums)-1)*(5 if i==0 else 4)
    for k in range(count+1):
        a=-angle+2*angle*k/count
        major=k%(5 if i==0 else 4)==0
        outer=452 if i==0 else 493
        d.line((at(a,outer),at(a,outer-(47 if major else 26))),paper,12 if major else 6)
    for k,num in enumerate(nums):
        a=-angle+2*angle*k/(len(nums)-1)
        tx(at(a,332 if i==0 else 372),num,77 if i==0 else 84)
    tx((512,832),label,69 if i==0 else 92)
    if i==0:
        d.rectangle((335,621,689,707),'#101010',outline='#938974',width=4)
        for k,num in enumerate('062174'):
            tx((364+59*k,663),num,67)
    a=[-125,-14,6,-11,0][i]
    d.polygon([at(a+90,22),at(a,424),at(a-90,22),at(a,-75)],fill='#ffac70')
    x,z=at(a,0)
    d.ellipse((x-47,z-47,x+47,z+47),'#444543',outline='#b9b8a8',width=4)
    im.resize((512 if not i else 256,)*2,Image.Resampling.LANCZOS).save(out/f'Dial{i}.png')
