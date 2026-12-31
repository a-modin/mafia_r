"""Printed panels for the open shelter. Uses the same system fonts as maps.py."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

out = Path("Assets/Driving/Models/PhoneBooth")
def font(face,size):
    return ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial "+face+".ttf",size)

rng = np.random.default_rng(42)
def print_panel(im,name):
    y,x=np.mgrid[0:im.height,0:im.width]
    shadow=np.exp(-np.minimum.reduce([x,y,im.width-x,im.height-y])/12)
    pixels=np.array(im)*(1-.36*shadow[:,:,None])+rng.normal(0,3,shadow.shape)[:,:,None]
    Image.fromarray(pixels.clip(0,255).astype('uint8')).save(out/(name+'.png'))

sign=Image.new("RGB",(1024,128),(59,72,86))
d=ImageDraw.Draw(sign)
for i,c in enumerate("ТАКСОФОН"):
    d.text((127+110*i,62),c,font=font("Black",96),anchor="mm",fill=(247,246,233))
print_panel(sign,"BlueSign")

info=Image.new("RGB",(512,512),(221,220,204))
d=ImageDraw.Draw(info)
blue=(30,72,96)
d.rectangle((0,0,512,90),fill=blue)
d.text((256,44),"ТАКСОФОН",font=font("Bold",49),anchor="mm",fill=(245,244,227))
d.text((256,148),"ПОРЯДОК НАБОРА",font=font("Narrow Bold",43),anchor="mm",fill=blue)
for i,line in enumerate(["Снимите трубку", "Опустите жетон", "Наберите номер"]):
    y=227+i*74
    d.ellipse((35,y-26,87,y+26),fill=blue)
    d.text((61,y),str(i+1),font=font("Bold",35),anchor="mm",fill="white")
    d.text((112,y),line,font=font("Narrow Bold",41),anchor="lm",fill=(30,38,47))
d.rectangle((0,427,512,512),fill=blue)
d.text((256,470),"01   02   03   04   бесплатно",font=font("Narrow Bold",37),anchor="mm",fill=(245,245,232))
print_panel(info,"Instructions")
