"""Generate original printed textures for the newsstand. Requires Pillow and macOS fonts."""
from pathlib import Path
import random
from PIL import Image, ImageDraw, ImageFont

out = Path(__file__).resolve().parents[2] / "Assets/Driving/Resources"
rng = random.Random(1996)
ink, red, blue, paper, gold = "#212633", "#ad2820", "#123e78", "#ece0bd", "#ffcb38"


def label(im, box, text, color, font="Arial Black"):
    x, y, w, h = box
    face = ImageFont.truetype("/System/Library/Fonts/Supplemental/" + font + ".ttf", 100)
    l, t, r, b = face.getbbox(text)
    mask = Image.new("L", (r-l, b-t))
    ImageDraw.Draw(mask).text((-l, -t), text, font=face, fill=255)
    im.paste(color, (x, y, x+w, y+h), mask.resize((w, h), Image.Resampling.LANCZOS))


def city(d, x, y, w, h, color):
    d.rectangle((x, y, x+w, y+h), "#bab8a8")
    for a in range(x, x+w-20, 22):
        top = rng.randint(y+5, y+h-18)
        d.rectangle((a, top, a+21, y+h), color)
        for b in range(top+4, y+h-4, 9):
            for c in (3, 10, 16):
                if rng.random() < .7:
                    d.rectangle((a+c, b, a+c+3, b+4), paper)


def columns(d, top, bottom):
    for x in range(12, 300, 75):
        for y in range(top, bottom, 5):
            d.line((x, y, x+rng.randint(53, 69), y), ink, 2)


sign = Image.new("RGB", (1024, 128), "#153d76")
d = ImageDraw.Draw(sign)
for y in (8, 118):
    d.rectangle((0, y, 1024, y+2), "#96b2c2")
for x in (0, 858):
    for y in (49, 58, 67):
        d.rectangle((x, y, x+166, y+3), paper)
for x, letter in zip(range(238, 789, 96), "ПРЕССА"):
    label(sign, (x, 39, 68, 46), letter, "#fff1cb")
label(sign, (269, 93, 486, 17), "ГАЗЕТЫ   •   ЖУРНАЛЫ   •   ОТКРЫТКИ", paper, "Arial Bold")
sign.save(out / "KioskPressSign.png")

atlas = Image.new("RGB", (2048, 2048))
papers = [("ВЕСТИ", "Зима пришла в город"), ("Вечер", "Цены и зарплаты"),
          ("КУРЬЕР", "Город ждёт перемен"), ("СПОРТ", "Кубок наш!"),
          ("ТВ неделя", "Полная программа"), ("СЕГОДНЯ", "Рынок открыт"),
          ("РАЙОН", "Новый маршрут"), ("ГОЛОС", "Что нас ждёт?")]
magazines = [("АВТО", "#145689"), ("КРОССВОРД", "#b43127"),
             ("ОРБИТА", "#182751"), ("ДАЧА", "#19654f"),
             ("Скорость", "#ac2320"), ("Сканворд", "#234487"),
             ("КОСМОС", "#552662"), ("УРОЖАЙ", "#824320")]
for i, (title, subtitle) in enumerate(papers + magazines):
    im = Image.new("RGB", (320, 420), [paper, "#dcdace", "#e4d7b6"][i % 3] if i < 8 else subtitle)
    d = ImageDraw.Draw(im)
    if i < 8:
        color = [ink, red, blue, "#226349"][i % 4]
        label(im, (11, 8, 295, 10), "СУББОТА  •  14 ДЕКАБРЯ 1996   № 48   •   800 РУБ.", ink, "Arial Bold")
        label(im, (9, 26, 299, 64), title, color, "Georgia Bold" if i % 2 else "Arial Black")
        d.rectangle((10, 95, 308, 101), color)
        label(im, (11, 109, 294, 32), subtitle, ink, "Times New Roman Bold")
        columns(d, 155, 411)
        x = 10 if i % 2 else 158
        city(d, x, 153, 150, 104, "#53514c")
        d.rectangle((10, 272, 310, 307), color)
        label(im, (18, 279, 280, 20), "Программа ТВ на неделю", paper, "Arial Bold")
    else:
        d.polygon([(0, 110), (320, 230), (320, 350), (0, 306)], "#da8136" if i % 2 else "#237897")
        label(im, (10, 15, 299, 62), title, gold if i % 2 else paper)
        label(im, (15, 86, 155, 14), "ДЕКАБРЬ • 1996", paper)
        if i % 4 == 0:
            d.polygon([(16,232),(64,217),(109,157),(225,157),(258,212),(305,232),(305,278),(16,278)],gold)
            d.polygon([(79,213),(117,167),(216,167),(244,210)],ink)
            d.rectangle((165,165,171,214),gold)
            for x in (77,242):
                d.ellipse((x-30,240,x+30,300),ink)
                d.ellipse((x-15,255,x+15,285),paper)
        elif i % 4 == 1:
            for x in range(26,290,24):
                for y in range(113,325,24):
                    d.rectangle((x,y,x+21,y+21),paper if rng.random()>.24 else ink)
        elif i % 4 == 2:
            for n in range(65):
                x,y = rng.randrange(320),rng.randrange(110,345)
                d.ellipse((x,y,x+3,y+3),paper)
            d.ellipse((65,126,254,315),gold)
            d.ellipse((102,132,260,288),"#d04b31")
            d.line((7,286,309,155),paper,12)
        else:
            for x,y in [(98,241),(208,226),(155,170)]:
                d.ellipse((x-65,y-65,x+65,y+65),"#d63420",gold,3)
                d.ellipse((x-24,y-73,x+22,y-45),"#497b2b")
                d.ellipse((x-38,y-37,x-23,y-13),paper)
        label(im,(12,355,238,38),["ТЕСТ-ДРАЙВ","100 ЗАДАЧ","МИР ЗВЁЗД","ВАШ САД"][i%4],paper)
        d.rectangle((264,348,310,409),paper)
        for x in range(269,307,4):
            d.line((x,352,x,402),ink,rng.randint(1,3))
    d.line((4,0,4,419),"#998672",3)
    atlas.paste(im.resize((512,512), Image.Resampling.LANCZOS), (512*(i%4),512*(i//4)))
atlas.save(out / "KioskPressCovers.png")
