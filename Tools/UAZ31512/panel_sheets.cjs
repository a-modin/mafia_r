// Contact sheets of Blender renders with the local reference photos.
const sharp = require('sharp')
const path = require('node:path')
const out = path.resolve(__dirname, '../../Artifacts/UAZ31512/Panels')
const ref = process.argv[2] || path.join(require('node:os').homedir(), 'Desktop/УАЗ-31512-УМ — Милиция 1996/03 Фото прототипов')
const bg = '#19232e'
async function sheet(file, rows, width, height) {
    const cellW=width+14,cellH=height+55,items=[]
    for (let [i,row] of rows.entries()) {
        for (let [j,[name,title]] of row.entries()) {
            const src=name.endsWith('.jpg') ? path.join(ref,name) : path.join(out,name+'.png')
            const input=await sharp(src).resize(width,height,{fit:'contain',background:bg}).png().toBuffer()
            const left=14+j*cellW,top=i*cellH
            const label=Buffer.from(`<svg width="${width}" height="48"><text x="1" y="33" fill="#d3e2ef" font-size="21" font-family="Arial">${title}</text></svg>`)
            items.push({input:label,top,left},{input,top:top+48,left})
        }
    }
    await sharp({create:{width:cellW*rows[0].length+14,height:rows.length*cellH+8,channels:3,background:bg}})
        .composite(items).png().toFile(path.join(out,file+'.png'))
}
async function run(){
    await sheet('Comparison',[
        [['02 Левый борт — профиль.jpg','Прототип   /   Левый борт'],['Profile','УАЗ-31512-УМ   /   Боковые двери']],
        [['04 Спереди справа — капот и решётка.jpg','Прототип   /   Передняя часть'],['HoodGap','Капот   /   Стык с крыльями']],
        [['05 Сзади справа — дверь с окном.jpg','Прототип   /   Задняя дверь с окном'],['TailGap','Корма   /   Распашная дверь']]
    ],710,438)
    await sheet('Travel', ['Front','Rear'].map(key=>[1,21,41,61,81].map(i=>[key+i,(key==='Front'?'Слева':'Справа')+'   /   Кадр '+i])),460,340)
    await sheet('Details',[[['SideGap','Боковые двери'],['TailGap','Задняя дверь']],[['HoodGap','Капот'],['OpenWire','Сетка при полном открытии']]],900,670)
}
run().catch(e=>{console.error(e);process.exitCode=1})
