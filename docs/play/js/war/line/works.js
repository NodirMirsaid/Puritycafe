// Рисунки работ на Поле края (22 §6.2, §14; 24 §4.2): ров, вешки, засека, вал, бург, стена, стан, мост. Картин для них нет,
// поэтому каждый — один SVG 96×48, нарисованный кодом поверх картины клетки: земля внизу, работа поперёк неё, чернильный
// контур и светлый верх, чтобы форма читалась и на тёмном лесу, и на светлом поле. Формы разные — цвет не единственный знак.
//
//   workArt('w-ditch')                      → строка <svg…>
//   workArt(key, { title, cls, plan })      plan — работа ещё идёт: рисунок пунктиром
//   workSign(ctx, key, x, y, k, { done })   тот же знак крошечным — для холста карты (js/mapview.js)
const INK = '#160C05', EARTH = '#8C6636', EARTH_HI = '#C79A58', EARTH_LO = '#4A3018', WOOD = '#A87B45', WOOD_HI = '#E2BC7C', STONE = '#A9A493', STONE_HI = '#DAD5C2', PIT = '#1C1109';
const p = (d, fill, sw = 1.4) => `<path d="${d}" fill="${fill}" stroke="${INK}" stroke-width="${sw}" stroke-linejoin="round" stroke-linecap="round"/>`;
const l = (d, c = INK, w = 1.4) => `<path d="${d}" fill="none" stroke="${c}" stroke-width="${w}" stroke-linecap="round" stroke-linejoin="round"/>`;
const pales = (from, to, step, top, foot) => { let s = ''; for (let x = from; x <= to; x += step) { const y = top + ((x * 7) % 3); s += p(`M${x} ${foot}V${y + 3}l2.6-3 2.6 3V${foot}z`, WOOD, 1.1); } return s; };
const bank = (y) => p(`M-2 48V${y + 8}Q20 ${y} 48 ${y}T98 ${y + 8}V48z`, EARTH) + l(`M3 ${y + 8}Q22 ${y + 2.5} 48 ${y + 2.5}T93 ${y + 8}`, EARTH_HI, 1.6);

const WORK = {
  // ров в разрезе: земля, глубокая чёрная яма с кольями на дне, за ней вынутая земля валом с заострёнными кольями к врагу.
  // Вид сбоку, а не сверху: дуга поперёк клетки читалась мостом
  ditch: [[64, 20], [71, 16], [78, 14]].map(([x, y]) => p(`M${x} ${y + 8}l-13-12 1-3 4 .5 12 12z`, WOOD_HI, 1.1)).join('')
    + p('M-2 29H24L34 46H50L58 27Q66 15 78 15T98 25V50H-2z', EARTH) + p('M24 29L34 46H50L58 27L54 27L50 30H30z', PIT, 1.8)
    + [[34, 46], [40, 46], [46, 46]].map(([x, y]) => p(`M${x - 1.6} ${y}V${y - 8}l1.6-3 1.6 3v8z`, WOOD_HI, 1)).join('')
    + l('M-1 30.500H22M60 27.500Q67 17.500 78 17.500T96 26', EARTH_HI, 1.8) + l('M8 37h8M6 43h14M66 30h9M70 38h16M62 43h10', EARTH_LO, 1.5),
  // вешки через топь: шесты с лоскутами, от них круги по воде
  stakes: l('M4 43h20M30 46h26M62 42h28', '#BFD6D2', 1.4) + [[12, 15], [29, 9], [46, 13], [63, 8], [80, 14]].map(([x, y]) => p(`M${x} 44V${y}l2-2.5 2 2.500v${44 - y}z`, WOOD_HI, 1.2) + p(`M${x + 4} ${y + 2}l10 2.5-10 4z`, '#F3E4BC', 1.1)).join(''),
  // засека: поваленные стволы крест-накрест, острые сучья к врагу
  abatis: p('M2 41L86 27l2 6L4 47z', WOOD) + p('M10 27L92 38l-1 6L9 33z', WOOD_HI) + [[16, 28, -5, -13], [32, 30, -3, -16], [49, 32, 2, -17], [66, 30, 5, -16], [80, 30, 9, -13]].map(([x, y, a, b]) => p(`M${x - 2.2} ${y}l${a + 2} ${b} ${-a + 2.6} ${-b}z`, WOOD_HI, 1.1)).join('') + l('M14 41l66-11M18 31l66 9', '#6B4A26', 1.1),
  // вал: насыпь с частоколом
  rampart: pales(8, 84, 6.4, 11, 32) + bank(27) + l('M6 21.500h84', INK, 1.6),
  // бург: вал, частокол и воротная башня
  burh: pales(4, 88, 6.4, 14, 34) + p('M36 36V11h24v25z', WOOD_HI) + p('M32 12l16-9 16 9z', '#7A3B22') + p('M43 36V25a5 5 0 0 1 10 0v11z', PIT) + bank(31),
  // старая стена: каменные ряды с выбоинами
  old_wall: p('M4 44V20h9v-5h11v9h12v-4h9v10h13V19h10v6h9v-9h10v8h5v20z', STONE) + l('M5 29h31M58 29h33M5 37h86M17 20v9M30 29v8M46 37v7M62 29v8M76 25v4M24 37v7M70 37v7', '#5F5A4C', 1.1) + l('M14 16.500h9M69 17.500h7', STONE_HI, 1.5),
  // залатанная стена: камень, а пролом забран брёвнами
  patched_wall: p('M4 44V16h86v28z', STONE) + l('M5 25h26M62 25h27M5 34h26M62 34h27M17 16v9M12 25v9M24 34v9M74 16v9M82 25v9M70 34v9', '#5F5A4C', 1.1) + [18, 24.5, 31, 37.5].map((y) => p(`M28 ${y}h38v6H28z`, WOOD_HI, 1.1)).join('') + p('M31 14h4.500v30H31zM58.5 14H63v30h-4.500z', WOOD, 1.1) + l('M6 17.800h20M66 17.800h22', STONE_HI, 1.5),
  // вал стана: шатры за насыпью
  camp: p('M14 32L27 9l13 23z', '#EFE0B8') + p('M52 32L66 7l14 25z', '#D8B98A') + l('M27 9v23M66 7v25', '#7A5A34', 1.2) + bank(29),
  // мост: брёвна на быках через воду
  bridge: l('M2 44h22M36 46h24M70 43h22', '#BFD6D2', 1.4) + p('M22 44V26h6v18zM45 44V24h6v20zM68 44V26h6v18z', WOOD) + p('M-2 24Q48 14 98 24v6Q48 20-2 30z', WOOD_HI) + l('M10 22.500v6M24 20.500v6M38 19.500v6M58 19.500v6M72 20.500v6M86 22.500v6', '#6B4A26', 1.1),
};
const idOf = (key) => String(key || '').replace(/^w-/, '').replace(/-/g, '_');
export const hasWorkArt = (key) => !!WORK[idOf(key)];
/** Рисунок работы; неизвестная — насыпь вала: пустого места на клетке не бывает. */
export function workArt(key, { title = '', cls = '', plan = false } = {}) {
  const inner = WORK[idOf(key)] || WORK.rampart;
  return `<svg class="wart${plan ? ' wart--plan' : ''}${cls ? ' ' + cls : ''}" viewBox="-1 0 98 48" preserveAspectRatio="xMidYMax meet" ${title ? `role="img" aria-label="${String(title).replace(/[&<"]/g, '')}"` : 'aria-hidden="true"'}>${inner}</svg>`;
}

// ── Знак на карте: щиток с силуэтом работы. Идёт — пустой с пунктиром и молотком, готово — залитый, с галкой снизу ──
/** k — масштаб (1 — щиток 20 px). Обе формы разные: цвет не единственный знак. */
export function workSign(g, x, y, k, done) {
  g.save(); g.translate(x, y); g.scale(k, k); g.lineJoin = 'round'; g.lineCap = 'round';
  g.beginPath(); g.moveTo(-10, -9); g.lineTo(10, -9); g.lineTo(10, 3); g.quadraticCurveTo(10, 9, 0, 13); g.quadraticCurveTo(-10, 9, -10, 3); g.closePath();
  g.fillStyle = done ? '#F3DFAE' : '#1B2A2F'; g.fill();
  g.setLineDash(done ? [] : [3.2, 2.4]); g.lineWidth = 1.8; g.strokeStyle = done ? '#2A1705' : '#F3DFAE'; g.stroke(); g.setLineDash([]);
  if (done) { // частокол на насыпи — заслон стоит
    g.fillStyle = '#2A1705';
    for (const px of [-6.5, -2.2, 2.1, 6.4]) { g.beginPath(); g.moveTo(px - 1.5, 3); g.lineTo(px - 1.5, -4); g.lineTo(px, -6.5); g.lineTo(px + 1.5, -4); g.lineTo(px + 1.5, 3); g.closePath(); g.fill(); }
    g.beginPath(); g.moveTo(-8, 4); g.quadraticCurveTo(0, 0.5, 8, 4); g.lineTo(7, 7); g.quadraticCurveTo(0, 9.5, -7, 7); g.closePath(); g.fill();
  } else { // заступ: землю ещё роют
    g.strokeStyle = '#F3DFAE'; g.fillStyle = '#F3DFAE'; g.lineWidth = 2;
    g.beginPath(); g.moveTo(5, -6); g.lineTo(-2, 2); g.stroke();
    g.beginPath(); g.moveTo(-3.5, 0.2); g.lineTo(0.2, 3.8); g.quadraticCurveTo(-1.5, 8, -6.5, 7.5); g.quadraticCurveTo(-7, 3, -3.5, 0.2); g.closePath(); g.fill();
    g.beginPath(); g.moveTo(3, -7.5); g.lineTo(7, -4); g.stroke();
  }
  g.restore();
}
