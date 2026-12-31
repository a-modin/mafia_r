/** Side contour measured by hand on the 1200 px-wide reproduction of
 * Canary Island Rover 1996 HDJ80, Exterior-8.  Align at both axle centres
 * and compensate small camera roll.  This is a perspective reference,
 * not an orthographic plan.  Run after body_review.py. */
const fs = require('node:fs')
const root = require('node:path').resolve(__dirname, '../../Artifacts/LC80')
const scale = 1160 / 5.65
const point = (y, z) => [580 + (y - .13) * scale, 332 + (1.06 - z) * scale]
const projection = (x, v) => {
  const t = (x - 428) / (909 - 428)
  return point(1.425 - t * 2.85, .3957 + (496 - t * 12 - v) * 2.85 / (909 - 428))
}
const trace = p => '<polyline points="' + p.map(x => projection(...x).map(v => v.toFixed(1)).join(',')).join(' ') + '"/>'
const wheel = y => {
  const [x, v] = point(y, .3957)
  return '<circle cx="'+ x +'" cy="'+ v +'" r="'+ .3957*scale +'"/><path d="M'+ (x-8) +' '+v+'h16m-8 -8v16"/>'
}
const result = `<svg xmlns="http://www.w3.org/2000/svg" width="1160" height="720" viewBox="0 0 1160 720">
 <rect width="1160" height="720" fill="#192c33"/>
 <image width="1160" height="664" href="data:image/png;base64,${fs.readFileSync(root+'/body_side.png').toString('base64')}"/>
 <g fill="none" stroke="#fd9c43" stroke-width="2.6" stroke-linejoin="round">
 ${trace([[996,422],[994,379],[983,368],[970,361],[946,357],[881,352],[805,348],[778,343],[763,332],[700,277],[686,268],[671,264],[652,262],[566,258],[392,256],[336,256],[319,259],[307,269],[300,284],[277,352],[266,369],[265,426]])}
 ${trace([[768,347],[462,346],[291,346]])}
 ${trace([[963,407],[947,392],[928,384],[909,380],[885,380],[862,384],[844,392],[828,409],[814,435],[798,470]])}
 ${trace([[522,471],[510,441],[501,423],[487,407],[469,397],[445,392],[415,391],[388,394],[370,401],[352,416],[340,439]])}
 ${trace([[775,352],[787,409],[786,448],[778,469],[528,469]])}
 ${trace([[605,267],[611,352],[612,445],[610,468]])}
 </g>
 <g fill="none" stroke="#85def8" stroke-width="2" stroke-dasharray="6 4">${wheel(-1.425)}${wheel(1.425)}</g>
 <g fill="#10272d" font-family="Helvetica,Arial,sans-serif">
 <text x="54" y="61" font-size="26" font-weight="700">Land Cruiser 80 VX · контур кузова</text>
 <text x="54" y="93" font-size="17">Профиль по фотографии правого борта, совмещённый по центрам передней и задней осей</text>
 <text x="54" y="621" font-size="16">Фотография снята с перспективой. Разница между проекциями особенно заметна у крыши и свесов.</text>
 <text x="54" y="644" font-size="16">Исходный снимок — Canary Island Rover, HDJ80 1996, Exterior-8. Оранжевая линия проведена вручную.</text>
 <path d="M54 692h34" stroke="#fd9c43" stroke-width="3"/><text x="104" y="698" fill="#fff" font-size="16">Контур на фотографии</text>
 <path d="M417 692h34" stroke="#85def8" stroke-width="3"/><text x="468" y="698" fill="#fff" font-size="16">275/70 R16</text>
 <text x="745" y="698" fill="#fff" font-size="16">Колёсная база 2 850 мм</text></g>
</svg>`
fs.writeFileSync(root+'/body_profile.svg',result)
