const fs=require('node:fs'),path=require('node:path'),sharp=require('sharp')
const out=path.resolve(__dirname,'../../Artifacts/UAZ31512/Assembly/Textures')
fs.mkdirSync(out,{recursive:true})
async function make(name,paint){
 const stamp=(x,y,w,txt)=>`<text x="${x}" y="${y}" text-anchor="middle" fill="#fafbff" font-family="Arial" font-size="${w}" font-weight="bold" letter-spacing="2">${txt}</text>`
 // 2 px per 3.9 mm lengthwise, 1 px per 1.95 mm in height.
 const svg=`<svg width="2048" height="2048" xmlns="http://www.w3.org/2000/svg"><rect width="2048" height="2048" fill="${paint}"/>
 ${[0,1,2].map((k)=>`<rect x="0" y="${k*512+136}" width="2048" height="115" fill="#174993"/>`).join('')}
 ${stamp(879,211,41,'МИЛИЦИЯ')}${stamp(1712,221,72,'074')}
 ${stamp(1169,723,41,'МИЛИЦИЯ')}${stamp(336,733,72,'074')}
 ${stamp(1024,1240,56,'МИЛИЦИЯ')}</svg>`
 await sharp(Buffer.from(svg)).png().toFile(path.join(out,name+'.png'))
}
Promise.all([make('PatrolWhite','#e2e5e3'),make('PatrolBrown','#80503b')]).catch(e=>{console.error(e);process.exitCode=1})
