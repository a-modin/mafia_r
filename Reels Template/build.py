from pathlib import Path
import struct, zlib
import xml.etree.ElementTree as ET

OUT = Path(__file__).parent
W, H = 1080, 1920

# Conservative editing guide, not a platform guarantee.
pixels = bytearray(W * H * 4)
def rect(x0,y0,x1,y1,color):
    row = bytes(color) * (x1-x0)
    for y in range(y0,y1):
        start=(y*W+x0)*4
        pixels[start:start+len(row)]=row
rect(0,0,W,300,(255,74,92,90))
rect(0,1440,W,H,(255,74,92,110))
rect(0,300,90,1440,(255,74,92,70))
rect(900,300,W,1440,(255,74,92,100))
for x0,y0,x1,y1 in [(90,300,900,304),(90,1436,900,1440),(90,300,94,1440),(896,300,900,1440)]:
    rect(x0,y0,x1,y1,(72,230,187,255))
def chunk(kind,data):
    return struct.pack('>I',len(data))+kind+data+struct.pack('>I',zlib.crc32(kind+data)&0xffffffff)
raw=b''.join(b'\0'+pixels[y*W*4:(y+1)*W*4] for y in range(H))
(OUT/'Reels Safe Zones.png').write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',W,H,8,6,0,0,0))+chunk(b'IDAT',zlib.compress(raw))+chunk(b'IEND',b''))

root=ET.Element('fcpxml',version='1.15')
resources=ET.SubElement(root,'resources')
ET.SubElement(resources,'format',id='r1',frameDuration='1/60s',width='1080',height='1920',colorSpace='1-1-1 (Rec. 709)')
ET.SubElement(resources,'effect',id='r2',name='Basic Title',uid='.../Titles.localized/Bumper:Opener.localized/Basic Title.localized/Basic Title.moti')
library=ET.SubElement(root,'library')
event=ET.SubElement(library,'event',name='Reels — Шаблоны')
project=ET.SubElement(event,'project',name='REELS — МАСТЕР 1080×1920 60p')
seq=ET.SubElement(project,'sequence',format='r1',duration='30s',tcStart='0s',tcFormat='NDF',audioLayout='stereo',audioRate='48k')
spine=ET.SubElement(seq,'spine')
gap=ET.SubElement(spine,'gap',name='Место для видео — 30 секунд',offset='0s',start='0s',duration='30s')
styles=[('01 — Заголовок','ТВОЙ ЗАГОЛОВОК\nВ ДВЕ СТРОКИ',0,5,64,'Bold','-60 480'),
        ('02 — Подпись','Основной текст\nили короткая подпись',5,20,48,'Medium','-60 -310'),
        ('03 — Финал','СЛЕДИ ЗА РАЗРАБОТКОЙ\nПродолжение в профиле',25,5,52,'Bold','-60 0')]
for i,(name,text,offset,duration,size,face,pos) in enumerate(styles,1):
    title=ET.SubElement(gap,'title',ref='r2',lane='1',offset=f'{offset}s',name=name,start='3600s',duration=f'{duration}s',role='titles')
    ET.SubElement(title,'param',name='Position',key='9999/999166631/999166633/1/100/101',value=pos)
    ET.SubElement(title,'param',name='Flatten',key='9999/999166631/999166633/2/351',value='1')
    ET.SubElement(ET.SubElement(title,'text'),'text-style',ref=f'ts{i}').text=text
    definition=ET.SubElement(title,'text-style-def',id=f'ts{i}',name=name)
    ET.SubElement(definition,'text-style',font='Helvetica Neue',fontSize=str(size),fontFace=face,fontColor='1 1 1 1',strokeColor='0.02 0.02 0.02 1',strokeWidth='3',shadowColor='0 0 0 0.8',shadowOffset='0 -3',shadowBlurRadius='6',alignment='center')
    ET.SubElement(title,'note').text='Копируй этот титр для сохранения стиля и позиции. Длинный текст разбивай на короткие строки.'
ET.indent(root)
(OUT/'Reels Master.fcpxml').write_text('<?xml version="1.0" encoding="UTF-8"?>\n<!DOCTYPE fcpxml>\n'+ET.tostring(root,encoding='unicode'),encoding='utf-8')

(OUT/'Начни здесь.txt').write_text('''ЗАГОТОВКА REELS — 1080×1920, 60 кадров/с, Rec.709

1. Импортируй Reels Master.fcpxml через File → Import → XML.
2. Перед каждым роликом дублируй проект REELS — МАСТЕР (Command-D).
3. Замени чёрную заглушку своим видео. Сохрани подключённые титры:
   можно сначала добавить видео над заглушкой на свободный слой.
4. Копируй нужный титр через Option-перетаскивание и меняй текст.
   Титры уже имеют одинаковую гарнитуру, обводку, тень и позиции.
5. Маска: View в окне просмотра → Choose Custom Overlay → Add Custom Overlay.
   Выбери Reels Safe Zones.png. Включай через Show Custom Overlay.
   Не добавляй PNG на таймлайн: оверлей просмотра не попадает в экспорт.

СТИЛИ
01 — Заголовок: Helvetica Neue Bold, 64.
02 — Подпись: Helvetica Neue Medium, 48.
03 — Финал: Helvetica Neue Bold, 52.
Белый текст, тёмная обводка 3, мягкая тень, выравнивание по центру.
Чтобы стиль появился в меню пресетов: выбери текст титра → Text Inspector
→ меню стилей сверху → Save All Format and Appearance Attributes.
Позицию удобнее сохранять копированием самого титра.

МАСКА
Зелёная рамка: рабочая область x=90…900, y=300…1440 пикселей.
Красные области: места, где лучше не размещать важный текст.
Это консервативная авторская направляющая, не официальная гарантия Meta.
Интерфейс, раскрытое описание и обрезка в ленте могут отличаться.
Проверяй готовый ролик в предпросмотре Instagram.
Длинный текст разбивай на строки; автоматического обхода лиц и объектов нет.

Документация Apple:
https://support.apple.com/guide/final-cut-pro/verded6d49d7/mac
https://support.apple.com/guide/final-cut-pro/verc5832fb0c/mac
''',encoding='utf-8')
print('Created XML, RGBA mask and instructions:',OUT)
