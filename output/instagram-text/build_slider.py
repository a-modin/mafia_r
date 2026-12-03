from pathlib import Path
import hashlib,json
from PIL import Image,ImageDraw,ImageFont,ImageChops
ROOT=Path('/Users/andrey/Desktop/untitled folder 3')
OUT=Path(__file__).resolve().parent/'final-slider'
OUT.mkdir(exist_ok=True)
(OUT/'Надписи отдельно').mkdir(exist_ok=True)
FONTS={'h':'/System/Library/Fonts/Supplemental/Impact.ttf','b':'/System/Library/Fonts/Supplemental/Arial Bold.ttf'}
COLORS={'c':(255,231,195,255),'o':(255,169,35,255)}
# Coordinates follow the supplied references; each image retains its native size.
slides=[
('Ночь/instagram-night-02-building.png',(1080,1440),[
('А что, если бы',86,199,390,64,'h','c'),('GTA была',86,275,268,61,'h','c'),('в России',86,350,246,61,'h','c'),('90-х?',346,346,157,65,'h','o'),('Я решил сделать игру',87,439,400,34,'b','c'),('про девяностые',87,481,302,27,'b','c')]),
('День/instagram-slide-05-headlights.png',(1086,1448),[
('Создаю знакомые',88,205,505,66,'h','c'),('с детства',88,285,268,56,'h','c'),('дворы',88,350,205,64,'h','o'),('Те самые хрущёвки,',87,429,366,33,'b','c'),('дорожки и скамейки',87,466,379,31,'b','c')]),
('День/Изображение ChatGPT 28 нояб. 2026 г., 16_35_31.png',(1086,1448),[
('Про',91,226,110,71,'h','c'),('Жигули',217,224,235,73,'h','o'),('тоже',91,309,156,48,'h','c'),('не забываю',91,366,360,59,'h','c'),('Постепенно буду добавлять',89,453,425,28,'b','c'),('новые модели авто',89,488,298,22,'b','c')]),
('Ночь/instagram-night-01-turn.png',(1086,1448),[
('Вдохновляюсь',87,188,376,53,'h','c'),('такими играми как',86,262,473,50,'h','c'),('GTA 2 и Mafia',88,314,353,58,'h','o'),('В них я проводил',88,396,310,31,'b','c'),('часы напролет',88,439,266,25,'b','c')]),
('День/instagram-slide-06-panel-building.png',(1080,1440),[
('Подписывайся',328,476,422,72,'h','o'),('и сохраняй',380,549,318,70,'h','c'),('этот пост',399,625,281,46,'h','c'),('Лайки и репосты очень',345,708,390,30,'b','c'),('поддержат мой проект',347,743,383,31,'b','c'),('@city90game',399,797,281,41,'b','o')])]
report=[]
previews=[]
for i,(relative,reference_size,lines) in enumerate(slides,1):
    source=ROOT/relative
    initial_hash=hashlib.sha256(source.read_bytes()).hexdigest()
    base=Image.open(source)
    original=base.convert('RGBA')
    layer=Image.new('RGBA',base.size,(0,0,0,0))
    sx,sy=base.width/reference_size[0],base.height/reference_size[1]
    for t,x,y,w,h,ft,col in lines:
        f=ImageFont.truetype(FONTS[ft],320)
        box=f.getbbox(t)
        mask=Image.new('L',(box[2]-box[0]+12,box[3]-box[1]+12),0)
        ImageDraw.Draw(mask).text((6-box[0],6-box[1]),t,font=f,fill=255)
        w,h=round(w*sx),round(h*sy)
        mask=mask.crop(mask.getbbox()).resize((w,h),Image.Resampling.LANCZOS)
        glyph=Image.new('RGBA',(w,h),COLORS[col]);glyph.putalpha(mask)
        layer.paste(glyph,(round(x*sx),round(y*sy)))
    final=Image.alpha_composite(original,layer).convert(base.mode)
    path=OUT/f'{i:02}.png'
    kw={'icc_profile':base.info['icc_profile']} if base.info.get('icc_profile') else {}
    final.save(path,**kw)
    layer.save(OUT/'Надписи отдельно'/f'{i:02}-text.png')
    saved=Image.open(path).convert('RGBA')
    outside=layer.getchannel('A').point(lambda a:255 if a==0 else 0)
    delta=ImageChops.difference(original,saved)
    for channel in delta.split():
        assert ImageChops.multiply(channel,outside).getbbox() is None
    assert hashlib.sha256(source.read_bytes()).hexdigest()==initial_hash
    assert saved.size==base.size
    report.append({'slide':i,'source':str(source),'source_sha256':initial_hash,'size':base.size,'changed_pixels_outside_text':0})
    thumb=final.convert('RGB');thumb.thumbnail((270,362))
    previews.append(thumb)
    print(f'{i:02}.png: {base.size}, outside text: 0 changed pixels; source unchanged')
(OUT/'verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2))
contact=Image.new('RGB',(270*5,362),(35,35,35))
for i,thumb in enumerate(previews):contact.paste(thumb,(270*i,0))
contact.save(OUT.parent/'slider-preview.jpg')
