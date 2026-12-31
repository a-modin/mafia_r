"""Insert the built prefab in the catalogs and the free bay beside the Jeep.
Run from the root of the validation project, or pass its path as the first argument.
Preserve existing scene serialization, user layouts and the other vehicles."""
import re,sys
from pathlib import Path
base=Path(sys.argv[1] if len(sys.argv)>1 else '.')/'Assets/Driving'
car=base/'Models/Audi80/Audi80 Parked.prefab'
guid=re.search(r'^guid: (\w+)',Path(str(car)+'.meta').read_text(),re.M)[1]
s=car.read_text()
root=re.search(r'^--- !u!1 &(\d+)\nGameObject:\n(?:(?!^---).)*?m_Name: Audi80 Parked$',s,re.M|re.S)[1]
transform=re.search(r'^--- !u!4 &(\d+)\nTransform:\n(?:(?!^---).)*?m_GameObject: \{fileID: '+root+r'\}',s,re.M|re.S)[1]
ref=f'{{fileID: {root}, guid: {guid}, type: 3}}'
print(ref,transform)
def insert(scene,marker,make):
    path=base/'Scenes'/(scene+'.unity')
    text=path.read_text()
    if guid in text:return
    assert text.count(marker)==1
    path.write_text(make(text))
insert('ModelViewer','Jeep Grand Cherokee ZJ Limited',lambda t:re.sub(
    r'(  - category: [^\n]+\n    label: "Jeep Grand Cherokee ZJ Limited"\n    prefab: [^\n]+\n    supportsSandboxDamage: 0\n    supportsPropSnow: 0\n    animations: \[\]\n)',
    lambda m:m[1]+re.sub('prefab: .*','prefab: '+ref,m[1].replace('Jeep Grand Cherokee ZJ Limited','Audi 80 B3 1.8 S')),t))
insert('NewCourtyard','  zjPrefab: ',lambda t:re.sub(r'  zjPrefab: .*',lambda m:m[0]+'\n  audi80Prefab: '+ref,t))
def arena(t):
    assert '170120027' not in t and '170120028' not in t
    index=t.index('--- !u!1660057539')
    instance=t[t.index('--- !u!1001 &170120025'):index]
    instance=instance[:instance.index('    - target: {fileID: 370505810669871867')]+instance[instance.index('    m_RemovedComponents:'):]
    instance=instance.replace('170120025','170120027').replace('170120026','170120028').replace('6077358092350046813',transform).replace('0781cabc8c426464197adab0a147d5b2',guid).replace('value: -31.5','value: -36')
    return t[:index]+instance+t[index:]+'  - {fileID: 170120028}\n'
insert('SparringArena','--- !u!1001 &170120025',arena)
