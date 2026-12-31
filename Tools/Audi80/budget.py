"""Generate the grouped triangle report from Audi80Preview.Compare and Audi80Tests."""
import re,sys
from pathlib import Path
src=Path(sys.argv[1]).read_text(errors='replace')
groups=[
    ('Кузов',10000,3500,('Body',)),
    ('Салон',8000,3000,('Seat','Cabin','Console','Dashboard','GearLever','Handbrake','Instruments','Steering','Pedals')),
    ('Моторный отсек',7500,0,('EngineBay',)),
    ('Двери и карты',5000,2000,('Door_', 'DoorCard')),
    ('Капот',2000,600,('Hood',)),
    ('Багажник и крышка',2000,700,('Trunk','Luggage')),
    ('Передняя оптика',4000,2000,('Headlight','FrontIndicator','PositionLamp','Repeater','SideMarker','Fog')),
    ('Задняя оптика',2000,1200,('Tail','RearIndicator','Reverse light','StopStrip')),
    ('Колёса',12000,5000,('Tire','Wheel')),
    ('Остекление',1000,900,('Glass_',)),
    ('Бамперы',3000,1400,('Bumper',)),
    ('Решётка',1000,600,('Grille',)),
    ('Отделка, дворники, номера',3500,2100,('Exhaust_Tips','Plate','Handle','Mirror','Trim','Wiper','Rear registration','Front registration')),
]
def collect(mode):
    count,materials,line=re.search(r'^Audi80 parts '+mode+r' (\d+) (\d+) (.+)$',src,re.M).groups()
    values=[0]*len(groups)
    for part in line.split('|'):
        name,num=part.split('=')
        if name.startswith('TrunkLamp_'): name='TailLight'
        if name=='Trunk_Fittings': name='Trim'
        idx,=[i for i,g in enumerate(groups) if name.startswith(g[3])]
        values[idx]+=int(num)
    total,snow=map(int,re.search(r'^Audi80 '+mode+r': (\d+) \+ snow (\d+)',src,re.M).groups())
    assert total==sum(values)
    return values,total,snow,count,materials
a,b=map(collect,['Full','Low'])
print('| Узел | План LOD0 | Факт LOD0 | План LOD1 | Факт LOD1 |')
print('|---|---:|---:|---:|---:|')
for (name,x,y,_),u,v in zip(groups,a[0],b[0]):
    print(f'| {name} | {x} | {u} | {y} | {v} |')
print(f'| **Итого** | 61000 | **{a[1]}** | 23000 | **{b[1]}** |')
print(f'| Предел и запас | 75000 | {75000-a[1]} | 30000 | {30000-b[1]} |')
print(f'| Снег сверх модели | 5000 | {a[2]} | 2500 | {b[2]} |')
print(f'| Объекты / материалы | | {a[3]} / {a[4]} | | {b[3]} / {b[4]} |')
