// ZAZ-968M printed instrument faces. Run with Node and sharp.
const sharp = require("sharp")
const path = require("path")
const parts = [
  '<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="256" viewBox="0 0 1024 256">',
  '<defs><linearGradient id="dial" x1="0%" y1="0%" x2="0%" y2="100%"><stop offset="0%" stop-color="#161619"/><stop offset="52%" stop-color="#3b3634"/><stop offset="100%" stop-color="#1b1b1f"/></linearGradient></defs>',
  '<rect width="1024" height="256" fill="url(#dial)"/>'
]
const polar = (x,y,deg,rx,ry=rx) => [x + rx*Math.sin(deg*Math.PI/180), y - ry*Math.cos(deg*Math.PI/180)]
const white = '#f9f4e3'
function line(a,b,width=3,color=white) {
  parts.push(`<path d="M${a}L${b}" stroke-width="${width}" stroke="${color}" />`)
}
function label([x,y],s,size=16,color=white){
  parts.push(`<text font-family="Arial" font-weight="bold" text-anchor="middle" x="${x}" y="${y+size*.33}" font-size="${size}" fill="${color}">${s}</text>`)
}
function lamp([x,y],r,fill){
  parts.push(`<circle cx="${x}" cy="${y}" r="${r}" fill="${fill}"/>`)
}
// Horizontal speedometer and six-drum mechanical odometer
for(let i=0;i<17;i++){
  const a=-108+i*13.5
  line(polar(192,148,a,158,103),polar(192,148,a,i%2?144:134,i%2?92:86),i%2?2:4)
  if(i%2===0)label(polar(192,148,a,108,66),10*i,21)
}
label([192,115],"km/h",16)
parts.push('<rect x="131" y="200" width="122" height="26" fill="#141418"/>')
for (const [i,n] of [...'028240'].entries())label([142+i*20,213],n,19)
label([192,236],"km",11)
lamp([192,148],17,'#414145')
line([230,135],[40,180],4)
for(const x of [488,696]){
  const fuel=x===488
  for(let i=0;i<7;i++){
    const a=10*i-30
    line(polar(x,118,a,76),polar(x,118,a,i%3?68:62),i%3?2:4)
  }
  for(const [i,t] of (fuel?['0','0.5','П']:['40','80','120']).entries())label([x+(i-1)*25,77],t,13)
  label([x,129],fuel?'БЕНЗИН':'°C',12)
  line([x,110],polar(x,118,fuel?-13:-34,72),3)
  for(const [i,col] of [fuel?'#8f3528':'#3e94d4',fuel?'#267665':'#994434',fuel?'#22876d':'#765346'].entries()){
    const p=polar(x,128,124+i*56,71)
    lamp(p,15,'#151616');lamp(p,11,col)
    label(p,(fuel?['+','V','↔']:['D','!','O'])[i],11)
  }
}
lamp([912,128],106,'#15151b')
for(let i=1;i<=60;i++){
  line(polar(912,128,i*6,97),polar(912,128,i*6,i%5?94:87),i%5?1:4)
  if(i%5===0)label(polar(912,128,i*6,67),i/5,21)
}
line([912,128],polar(912,128,41,53),8)
line([912,128],polar(912,128,130,80),5)
line([912,128],polar(912,128,229,85),2,'#d75425')
lamp([912,128],7,white)
parts.push('</svg>')
sharp(Buffer.from(parts.join(''))).png().toFile(path.resolve(__dirname,'../../Artifacts/ZAZ968M/Dials.png'))
