from pathlib import Path
import hashlib
from PIL import Image, ImageDraw, ImageFont, ImageChops

source=Path('/Users/andrey/Desktop/untitled folder 3/Ночь/instagram-night-02-building.png')
out=Path(__file__).resolve().parent
before=hashlib.sha256(source.read_bytes()).hexdigest()
base=Image.open(source)
assert base.size == (1080,1440)
original=base.convert('RGBA')
layer=Image.new('RGBA',base.size,(0,0,0,0))
cream=(255,231,195,255)
orange=(255,169,35,255)
impact='/System/Library/Fonts/Supplemental/Impact.ttf'
body='/System/Library/Fonts/Supplemental/Arial Bold.ttf'

def text(t,x,y,w,h,font,color):
    f=ImageFont.truetype(font,320)
    box=f.getbbox(t)
    m=Image.new('L',(box[2]-box[0]+12,box[3]-box[1]+12),0)
    ImageDraw.Draw(m).text((6-box[0],6-box[1]),t,font=f,fill=255)
    m=m.crop(m.getbbox()).resize((w,h),Image.Resampling.LANCZOS)
    glyph=Image.new('RGBA',(w,h),color)
    glyph.putalpha(m)
    layer.paste(glyph,(x,y))

text('А что, если бы',86,199,390,64,impact,cream)
text('GTA была',86,275,268,61,impact,cream)
text('в России',86,350,246,61,impact,cream)
text('90-х?',346,346,157,65,impact,orange)
text('Я решил сделать игру',87,439,400,34,body,cream)
text('про девяностые',87,481,302,27,body,cream)
result=Image.alpha_composite(original,layer)
final=result.convert(base.mode)
kwargs={}
if base.info.get('icc_profile'): kwargs['icc_profile']=base.info['icc_profile']
final.save(out/'instagram-night-02-with-text.png',**kwargs)
layer.save(out/'text-overlay.png')
# Compare the reloaded deliverable to the original outside the text's alpha mask.
saved=Image.open(out/'instagram-night-02-with-text.png').convert('RGBA')
diff=ImageChops.difference(original,saved)
mask=layer.getchannel('A')
outside=mask.point(lambda a:255 if a==0 else 0)
for channel in diff.split():
    assert ImageChops.multiply(channel,outside).getbbox() is None
assert hashlib.sha256(source.read_bytes()).hexdigest()==before
print('Verified: 1080×1440; zero changed pixels outside text; original file unchanged.')
print(out/'instagram-night-02-with-text.png')
