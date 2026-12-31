// Orthographic silhouette audit. Run after blockout.py --render with sharp on NODE_PATH.
const sharp = require('sharp')
const fs = require('node:fs')
const path = require('node:path')
const out = path.resolve(__dirname, '../../Artifacts/UAZ31512/02')
const ref = process.argv[2] || path.join(require('node:os').homedir(), 'Desktop/УАЗ-31512-УМ — Милиция 1996/02 Проекции')
const width=1680, height=1000
const mask = filename => sharp(filename).resize(width,height).extractChannel(3).raw().toBuffer()
const layers=[]
const scores={}
const labels=['ЛЕВЫЙ БОРТ','ПРАВЫЙ БОРТ','СПЕРЕДИ','СЗАДИ']
async function compare(key,index) {
    const reference=fs.readdirSync(ref).find(s=>s.startsWith('0'+(index+1)+' ') && s.endsWith('.png'))
    const actual=path.join(out,key+'.png')
    const a=await mask(actual), b=await mask(path.join(ref,reference))
    let both=0, either=0
    const edge=Buffer.alloc(width*height*4)
    for (let i=0;i<a.length;i++){
        const car=a[i]>127, target=b[i]>127
        if(car || target) either++
        if(car && target) both++
        if(!target) continue
        if([i+1,i-1,i+width,i-width].every(j=>b[j]>127)) continue
        for(let dx=-2;dx<=2;dx++)for(let dy=-2;dy<=2;dy++)
            edge.writeUInt32BE(0xff6314ff,(i+dx+width*dy)*4)
    }
    const score=(100*both/either).toFixed(2)
    scores[key]=Number(score)
    const raw={width,height,channels:4}
    const data=await sharp(actual).flatten({background:'#f1f3f5'}).composite([{input:edge,raw}]).png().toBuffer()
    const area=index<2?{left:0,top:0,width,height}:{left:370,top:0,width:940,height}
    const image=await sharp(data).extract(area).resize(area.width/2).png().toBuffer()
    const x=index<2?24:896, y=index%2?705:155
    layers.push({input:image,left:x,top:y})
    const header='<svg xmlns="http://www.w3.org/2000/svg" width="460" height="44"><text font-family="Arial" font-weight="bold" font-size="18" x="14" y="29" fill="#243746">'+labels[index]+'    /    '+score.replace('.',',')+' %</text></svg>'
    layers.push({input:Buffer.from(header),left:x,top:y-42})
}
async function main(){
    for(const [i,key] of ['Left','Right','Front','Rear'].entries()) await compare(key,i)
    const head='<svg xmlns="http://www.w3.org/2000/svg" width="1390" height="108"><g font-family="Arial"><text x="36" y="46" font-weight="bold" font-size="31" fill="#233344">УАЗ-31512-УМ   /   Проверка силуэта</text><path d="M37 78h44" stroke="#ff6314" stroke-width="5"/><text x="97" y="84" font-size="18" fill="#394959">Контур принятой схемы</text><text x="1350" text-anchor="end" y="84" font-size="18" fill="#394959">Совпадение силуэтов по площади (IoU)    •    одинаковый масштаб</text></g></svg>'
    layers.push({input:Buffer.from(head),top:0,left:0})
    await sharp({create:{width:1390,height:1230,channels:3,background:'#ffffff'}}).composite(layers).png().toFile(path.join(out,'Overlay.png'))
    fs.writeFileSync(path.join(out,'overlap.json'), JSON.stringify(scores,null,2))
    console.log(scores)
}
main().catch(e=>{console.error(e);process.exitCode=1})
