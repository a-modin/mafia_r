"""Measure identical landmarks on source, re-import and full Unity prefab.
Each input is a dictionary mesh name -> vertices (world xyz, metres, Blender).
Run after assembly.py --export and the Unity geometry test. Needs Pillow."""
import json
from pathlib import Path
from math import degrees, atan2, cos, sin, pi
out=Path(__file__).resolve().parents[2]/'Artifacts'/'Audi80'
ref=out.parents[1]/'References'/'Audi80'/'profile.jpg'

def bounds(pts,i):
    a=[p[i] for p in pts]
    return min(a),max(a)

def extent(pts,i):
    a,b=bounds(pts,i)
    return b-a

def center(pts):
    return tuple(sum(bounds(pts,i))/2 for i in range(3))

def feature(pts,q):
    return min(pts,key=lambda v:sum((v[i]-v0)**2 for i,v0 in enumerate(q)))

def hull(pts):
    """Convex side projection for each individual pane."""
    points=sorted(set((v[1],v[2]) for v in pts))
    def half(seq):
        a=[]
        for p in seq:
            while len(a)>1:
                x,y=a[-2];u,v=a[-1]
                if (u-x)*(p[1]-y)-(v-y)*(p[0]-x)>1e-4:break
                a.pop()
            a.append(p)
        return a[:-1]
    loop=half(points)+half(reversed(points))
    return [(0,y,z) for y,z in loop+[loop[0]]]

def measure(pts):
    m={k:[tuple(t*1000 for t in xyz) for xyz in entries] for k,entries in pts.items() if entries}
    body=m['Body']
    trunk=m['Trunk']
    tires=[m['Tire_'+wheel] for wheel in ('FL','FR','RL','RR')]
    fl,fr,rl,rr=map(center,tires)
    origin=fl[1]
    front,rear=bounds([p for k,v in m.items() if k.startswith(('Bumper_','Plate_Frame_')) for p in v],1)
    def centerline(k):return [v for v in m[k] if abs(v[0])<1]
    def ends(k):
        line=centerline(k)
        extremes=bounds(line,1)
        return tuple(max((p for p in line if abs(p[1]-end)<.25),key=lambda p:p[2]) for end in extremes)
    wind=ends('Glass_Windshield'); rearwindow=ends('Glass_Rear')
    top=(wind[1],rearwindow[0])
    # End the deck chord at the last tangent before the steep rear radius.
    lid=(min(centerline('Trunk'),key=lambda p:(round(p[1]),-p[2])),
         max((p for p in centerline('Trunk') if p[2]>=980),key=lambda p:p[1]))
    bonnet=ends('Hood')
    # Landmarks identify the top and bottom corners of the stamped apertures,
    # including the B-pillar carrier. They are never substituted for vertices.
    pillars={
        'A':((800,-758,903),(640,-122,1287)),
        'B':((745,239,936),(580,300,1324)),
        'C':((630,907,1318),(780,1532,979))}
    chords=dict(hood=bonnet,wind=wind,roof=top,back=rearwindow,deck=lid)
    chords.update({k:[feature(body,a),feature(body,b)] for k,(a,b) in pillars.items()})
    result={}
    def row(label,source,target,band,actual):
        result[label]=(source,target,band,actual)
    row('Длина с рамкой номера','A',4393,5,rear-front)
    row('Длина по бамперам','A',4393,5,rear-min(v[1] for v in m['Bumper_Front']))
    row('Ширина по аркам','A',1695,5,extent(body,0))
    if m.get('Mirror_L') and m.get('Mirror_R'):
        row('Ширина с зеркалами','Э',1930,60,extent(m['Mirror_L']+m['Mirror_R'],0))
    row('Крыша от земли','A',1397,5,max(p[2] for p in body))
    row('База слева','A',2546,5,rl[1]-origin)
    row('База справа','A',2546,5,rr[1]-fr[1])
    row('Колея спереди','B',1411,5,abs(fl[0]-fr[0]))
    row('Колея сзади','B',1430,5,abs(rl[0]-rr[0]))
    row('Передний свес','Ф',927,100,origin-front)
    row('Задний свес','Ф',920,100,rear-rl[1])
    row('Просвет под лонжеронами','B',120,12,min(v[2] for v in body))
    for label,tire in zip(('FL','FR','RL','RR'),tires):
        row('Шина '+label+' · диаметр','Р',600.6,2,extent(tire,2))
        row('Шина '+label+' · ширина','Р',175,2,extent(tire,0))
    row('Центр ступицы от земли без нагрузки','Р',300.3,2,fl[2])
    for key,hub,t in [('Передняя',fl,tires[0]),('Задняя',rl,tires[2])]:
        crown=min(p[2] for p in body if abs(hub[1]-p[1])<1 and p[0]>790 and p[2]>560)
        row(key+' арка · верх','Ф',650,60,crown)
        row(key+' арка · просвет над шиной','Ф',50,40,crown-max(v[2] for v in t))
    row('Низ видимого порога','Ф',175,60,feature(body,(786,0,175))[2])
    row('Верх переднего бампера','Ф',524,60,max(v[2] for v in m['Bumper_Front']))
    row('Верх заднего бампера','Ф',585,60,max(v[2] for v in m['Bumper_Rear']))
    row('Основание лобового от передней оси','Ф',313,80,wind[0][1]-origin)
    for k,i,q in [('A',0,515),('B',0,1510),('C',1,2805)]:
        row('Стойка '+k+' у пояса от передней оси','Ф',q,80,chords[k][i][1]-origin)
    for title,key,q,target in [('передний','Front',(835,-823,546),450),('средний','Rear',(835,260,560),1530),('задний','Rear',(835,950,556),2230)]:
        row('Дверной шов от передней оси · '+title,'Ф',target,80,feature(m['Door_'+key+'_L'],q)[1]-origin)
    for key,k,z,t in [('переднего','FL',930,360),('заднего','RL',965,335)]:
        glass=m['Glass_Door_'+k]
        row('Низ '+key+' окна','Ф',z,60,min(p[2] for p in glass))
        row('Высота '+key+' окна по крайним точкам','Ф',t,60,extent(glass,2))
    names=['Капот','Лобовое стекло','Крыша','Заднее стекло','Крышка багажника']
    for name,(a,b),length,za,zb in zip(names,list(chords.values())[:5],
            [1180,680,1330,644,386],[704,882,1310,1352,994],[882,1310,1352,994,981]):
        row(name+' · проекция','Ф',length,80,b[1]-a[1])
        row(name+' · высота начала','Ф',za,60,a[2])
        row(name+' · высота конца','Ф',zb,60,b[2])
    row('Задний свес крышки до крайней точки от петли','Э',460,60,max(v[1] for v in trunk)-lid[0][1])
    if 'Luggage' in m:
        cargo=m['Luggage']
        floor=feature(cargo,(530,1216,430))
        back=feature(cargo,(531,1288,422))
        sill=feature(cargo,(608,1980,375))
        row('Багажник · высота пола','Э',430,60,floor[2])
        row('Багажник · пол под обшивкой','Э',845,60,extent([p for p in cargo if abs(p[2]-floor[2])<1],1))
        row('Багажник · от стенки до порога','—',None,None,sill[1]-back[1])
    angles=[degrees(atan2(b[2]-a[2],b[1]-a[1])) for a,b in chords.values()]
    for name,target,angle in zip(names+['Стойка A','Стойка B','Стойка C'],[7.7,32,1,-29,-2,31,81,-29],angles):
        row(name+' · °','Ф',target,4,angle)
    for idx,goal in enumerate([24.3,-31,-30,27]):
        row(names[idx]+' → '+names[idx+1]+' · °','Ф',goal,6,(angles[idx+1]-angles[idx]+180)%360-180)
    return result,m,chords,fl,rl,front,rear

def overlay(data,stage):
    from PIL import Image,ImageFont,ImageDraw
    _,meshes,chords,fl,rl,front,rear=data
    fac=2
    canvas=Image.new('RGB',(1496*fac,815*fac),'#162330')
    photo=Image.open(ref).convert('RGB')
    canvas.paste(photo.resize((1400*fac,photo.height*fac),Image.Resampling.LANCZOS),(48*fac,104*fac))
    pen=ImageDraw.Draw(canvas)
    blue='#06cfea';red='#ed3351';white='#f3f6f7';dim='#b9ccdc';gold='#eb9651'
    def label(x,y,msg,size=20,color=white,bold=False,anchor='lm'):
        file=Path('/System/Library/Fonts/Supplemental')/('Arial Bold.ttf' if bold else 'Arial.ttf')
        font=ImageFont.truetype(str(file) if file.exists() else 'DejaVuSans.ttf',size*fac)
        pen.text((x*fac,y*fac),msg,font=font,fill=color,anchor=anchor)
    def line(points,color,stroke=2):
        pen.line([(int(fac*x),int(fac*y)) for x,y in points],fill=color,width=int(stroke*fac),joint='curve')
    def pixel(p):
        return 48+298+(p[1]-fl[1])*800/2546,104+489-p[2]*800/2546
    def trace(vertices,col=red,stroke=2):
        line(list(map(pixel,vertices)),col,stroke)
    def dot(p,r=3):
        x,y=pixel(p)
        pen.ellipse(((x-r)*fac,(y-r)*fac,(x+r)*fac,(y+r)*fac),fill=white,outline=red,width=fac*2)
    label(48,42,'Audi 80 B3   /   1.8 S',33,bold=True)
    label(48,78,'Германия, 1990    ·    175/70 R14    ·    5-ступенчатая МКП',18,dim)
    for x,col,caption in [(740,red,'Центральное сечение'),(1025,blue,'Стёкла'),(1175,gold,'Ступицы и шины')]:
        line([(x,60),(x+31,60)],col,3);label(x+44,59,caption,18)
    # Centreline envelope per component, reduced only where the inner face
    # sits behind the outer stamping. Use the actual vertices at the crests.
    def outer(name,a,b):
        cloud=[p for p in meshes[name] if abs(p[0])<1 and a[1]-.1<=p[1]<=b[1]+.1]
        # A monotone upper hull excludes the absorber under the bonnet and
        # the floor pan below the roof. Each chord is handled independently.
        points=[a]+sorted((p for p in cloud if a[1]+1<p[1]<b[1]-1),key=lambda p:p[1])+[b]
        spine=[]
        for p in points:
            while len(spine)>1:
                _,x,y=spine[-2]
                _,u,v=spine[-1]
                if (u-x)*(p[2]-y)-(v-y)*(p[1]-x)<0:break
                spine.pop()
            spine.append(p)
        return spine
    for k,obj in zip(['hood','wind','roof','back','deck'],['Hood','Glass_Windshield','Body','Glass_Rear','Trunk']):
        a,b=chords[k];trace(outer(obj,a,b),red,2.4);dot(a,4);dot(b,4)
    for obj in ['Glass_Door_FL','Glass_Door_RL','Glass_SideRear_L']:
        trace(hull(meshes[obj]),blue,2.2)
    for i,hub in enumerate([fl,rl]):
        r=extent(meshes['Tire_'+('RL' if i else 'FL')],2)*.5
        trace([(0,hub[1]+r*cos(j*pi/64),hub[2]+r*sin(j*pi/64)) for j in range(129)],gold,2.3)
        x,y=pixel(hub)
        line([(x-11,y),(x+11,y)],gold,3);line([(x,y-11),(x,y+11)],gold,3)
    dims=[front,fl[1],rl[1],rear]
    for i,val in enumerate(dims):
        x,_=pixel((0,val,0))
        for y in range(395 if i in (0,3) else 515,616,11):line([(x,y),(x,y+5)],gold,1.3)
        line([(x,618),(x,638)],gold,2)
        if i:
            a,_=pixel((0,dims[i-1],0))
            line([(a,628),(x,628)],gold,1.5)
            label((x+a)/2,653,f'{val-dims[i-1]:.0f} мм',20,white,True,'mm')
    label(48,708,f'{stage}   /   Длина {rear-front:.0f} мм    ·    Ширина {extent(meshes["Body"],0):.0f} мм    ·    Высота {max(p[2] for p in meshes["Body"]):.0f} мм',25,bold=True)
    label(48,751,'Фото из буклета Audi 80, 1986, с. 32–33. Масштаб по базе 2 546 мм, одна шкала по обеим осям. Задняя ось модели не подгонялась.',18,dim)
    label(48,782,'Разворот снят в перспективе. На сгибе есть полоса, нижний край шин обрезан. Наложение показывает разницу с фотографией.',18,dim)
    canvas.resize((1496,815),Image.Resampling.LANCZOS).save(out/'overlay.png')

def report(stages):
    last=list(stages)[-1]
    result,_,chords,fl,*_=stages[last]
    md=['# Audi 80 B3 1.8 S · контроль геометрии','',
        '[Наложение профилей](overlay.png) · [Фотография](../../References/Audi80/profile.jpg) · [Повторить измерения](../../Tools/Audi80/profile.py)','',
        'Сравнение проведено в миллиметрах, углы указаны в градусах. Продольная ось идёт от передней оси к корме, высота отсчитывается от земли. Знак угла положительный при подъёме к корме. Для каждой хорды использован atan2 по перепаду высот и продольной проекции. Последний столбец сравнивает доступные этапы с целью. Отклонение дано для этапа '+last+'.','',
        '- **A** — [ADAC, Audi 80 1.8 S Kat., Maße und Gewichte](https://www.adac.de/rund-ums-fahrzeug/autokatalog/marken-modelle/audi/80/b3/253710/), паспортные значения. Длина учитывает рамку номера, отдельно проверены бамперы.',
        '- **B** — [сводка Audi 80 Typ 89](https://audi80.ru/Techinfo/Outer/), клиренс и колея. Из двух вариантов задней колеи взят 1430 мм.',
        '- **Р** — из типоразмера у ADAC. Наружный диаметр равен 14 × 25,4 + 2 × 175 × 0,70. Для статической сетки шины принята форма без сжатия. Радиус под нагрузкой требует замера подвески в сцене.',
        '- **Ф** — ориентиры из [буклета Audi 80, с. 32–33](https://autocatalogarchive.com/wp-content/uploads/2023/03/Audi-80-1986-NL-1-1.pdf#page=32) и [компоновки](../../Tools/Audi80/layout.py). Это ранняя европейская фотография B3 для сравнения формы. Из-за перспективы, сгиба и обрезки снимка координаты приблизительные. По центрам (298, 395) и (1098, 393) масштаб равен 3,1825 мм/пиксель. Уровень земли около 489 пикселей. Бамперы на фото занимают около 1327 пикселей или 4223 мм, что на 170 мм меньше паспортной длины. Масштаб не корректировался. Для двух свесов принят допуск по 100 мм. Для кромок принято 60–80 мм и для наклона 4°. Прохождение этих проверок подтверждает согласие с заданной компоновкой в пределах допуска.',
        '- **Э** — инженерное предположение, прямого заводского размера нет. Пол измерен между краями детали и отдельно между внутренними поверхностями обивки передней стенки и заднего порога. Вторая величина лучше описывает полезную длину.','',
        '| Параметр | Основание | Цель | ± | '+' | '.join(stages)+' | Δ | Статус |',
        '|---|:---:|---:|---:|'+'---:|'*len(stages)+'---:|---|']
    def fmt(x):
        if x is None:return '—'
        return f'{x:.2f}'.rstrip('0').rstrip('.').replace('.',',')
    for label,(source,target,band,value) in result.items():
        values=[data[0].get(label,(None,)*4)[3] for data in stages.values()]
        delta=value-target if target is not None else None
        status='нет эталона' if target is None else 'нет замера' if None in values else 'в допуске' if all(abs(t-target)<=band+.00001 for t in values) else 'вне допуска'
        md.append('| '+' | '.join([label,source,fmt(target),fmt(band)]+[fmt(v) for v in values]+[fmt(delta),status])+' |')
    md.extend(['','## Хорды на этапе '+last,'','Продольное расстояние от передней оси и высота, мм. Для капота и крышки взято центральное продольное сечение. Крышка заканчивается у начала заднего скругления. Для A и C взяты углы боковых проёмов, для B — передняя кромка несущей стойки. Визуальный наклон стоек отличается от наклона центрального сечения стекла.','',
        '| Участок | От оси, начало | Высота | От оси, конец | Высота |','|---|---:|---:|---:|---:|'])
    for name,(a,b) in zip(['Капот','Лобовое стекло','Крыша','Заднее стекло','Крышка','A','B','C'],chords.values()):
        md.append('| '+name+' | '+' | '.join(fmt(v) for v in [a[1]-fl[1],a[2],b[1]-fl[1],b[2]])+' |')
    md.extend(['','## Прямая сверка по фотографии','',
        'Метка Ф обозначает компоновочные оценки. Заводской буклет даёт только изображение. Ниже приведены отдельно видимые на снимке точки по одной шкале. При базе 800 пикселей погрешность отметки кромки на 2–3 пикселя даёт 6–10 мм, а ошибка проекции вдали от осей существенно больше. Визуальный край стекла на фотографии не всегда лежит в центральной плоскости.',
        '','| Ориентир | Пиксели, X и Y | Фото, мм | Модель, мм | Разница, мм |','|---|---:|---:|---:|---:|'])
    for title,x,y,dist in [('Передний свес',30,335,fl[1]-stages[last][-2]),
            ('Задний свес',1357,315,stages[last][-1]-stages[last][4][1]),
            ('Вершина крыши',870,69,result['Крыша от земли'][3]),
            ('Основание лобового, высота',399,208,chords['wind'][0][2]),
            ('Основание заднего, высота',1230,185,chords['back'][1][2]),
            ('Верх переднего бампера',46,324,result['Верх переднего бампера'][3]),
            ('Верх заднего бампера',1346,307,result['Верх заднего бампера'][3])]:
        photo=(298-x if title=='Передний свес' else x-1098 if title=='Задний свес' else 489-y)*2546/800
        md.append(f'| {title} | ({x}, {y}) | {fmt(photo)} | {fmt(dist)} | {fmt(dist-photo)} |')
    (out/'profile.md').write_text('\n'.join(md)+'\n')
    overlay(stages[last],last)
    print('Проверено',len(result),'строк. Этапы',list(stages))
    print('\n'.join(s for s in md if 'вне допуска' in s or 'нет замера' in s))

if __name__=='__main__':
    stages={}
    for title,prefix in [('Blender','source'),('FBX','fbx'),('Unity','unity')]:
        path=out/(prefix+'Points.json')
        if path.exists():stages[title]=measure(json.loads(path.read_text()))
    if not stages:raise SystemExit('Run the Audi80 assembly script with --export first')
    report(stages)
