// Кости и лоток: общий бросок к20 для любого экрана (война, стройка, хозяйство, двор).
//
// Модуль ТОЛЬКО ПОКАЗЫВАЕТ бросок. Значение кости, строки Надбавки, сумму, порог и исход считает ведущий (host); здесь
// ничего не решается и ничего не бросается. Модуль ни от чего не зависит: его можно звать с любой страницы.
// Стили — css/dice.css. Все состояния с готовыми вызовами — dice-demo.html.
//
// ── Самый частый случай: лоток целиком ──────────────────────────────────────────────────────────────────────────
//   import { diceCheck } from './dice.js';
//   const box = diceCheck({
//     title: 'Поднять вал', sub: 'Стройка · Винчестер',        // sub необязателен
//     target: 14,                                               // порог; null — порога нет
//     mods: [{ ru: 'Мастер-плотник', v: 2 }, { ru: 'Распутица', v: -1 }],
//     chance: { fail: 25, hard: 20, ok: 40, great: 15 },        // проценты от ведущего; null — полосы нет
//     approaches: [{ id: 'fast', title: 'Спешно', line: 'Гнать людей до темноты', cost: '30 монет', gives: ['Срок вдвое короче'],
//                    art: 'art/paint/pl-build.webp', pos: '50% 60%',   // картина необязательна
//                    off: false, why: '' }],                    // off: true + why — нельзя, и почему
//     picked: 'fast',
//     luck: { have: 2, max: 3 },                                // жетоны Удачи; null — кнопки переброса нет
//     onPick:   async (id) => ({ mods, chance, target }),       // что изменил подход (любые из полей) или ничего
//     onRoll:   async (id) => result,                           // ← ведущий бросает; null — бросок не состоялся
//     onReroll: async () => result,                             // ← ведущий перебрасывает за Удачу
//     onDone:   (result) => {},                                 // «Дальше»
//     words: { roll: 'Бросить кость', done: 'Дальше' },
//   });
//   parent.append(box.root);
//
//   result = {
//     die: 17,                 // что лежит на столе; при перебросе — dice: [старая, новая], kept: 0 | 1
//                              // (какая из них в счёте; не дать dice — старая встанет рядом сама, в счёте будет die)
//     mods: [{ ru, v }],       // строки Надбавки по порядку (если не дать — прежние)
//     total: 19, target: 14,   // сумма и порог — от ведущего
//     band: 'ok',              // 'fail' Провал · 'hard' С трудом · 'ok' Успех · 'great' Блестяще
//     text: 'Вал поднят к зиме',   // что вышло, одной строкой (необязательно)
//     luck: { have: 1, max: 3 },   // сколько Удачи осталось (необязательно)
//   }
//   box.set({ … })   — переменить любые поля до броска;  box.roll() — бросить без касания кнопки;
//   box.skip()       — сразу к итогу;  box.stage → 'ready' | 'roll' | 'done';  box.destroy().
//
// ── Части по отдельности ────────────────────────────────────────────────────────────────────────────────────────
//   dieHtml(value, { tone, size, drop, nat, cls })  → строка: лежащая кость. value null — «?». tone: 'bone' (мы), 'jet'
//        (враг), 'brass' (Удача), 'garnet'. drop — отброшенная; nat: 'glory' | 'rout' — сияние и трещина.
//   flyDice(tray, [{ slot, value, tone, size, from, delay }], { ms, sound }) → { done: Promise, skip() }
//        кости влетают в лоток tray и встают на места slot (в slot уже лежит dieHtml с верным значением; на время полёта
//        он спрятан классом is-flying). from: 'left' | 'right' | 'top' | 'bottom'. Пропуск — skip() или касание tray.
//   countTo(el, from, to, ms) → Promise   — число набегает;   signed(n) → «+2», «−1», «±0»
//   chanceHtml(chance, { hit }) → строка: полоса четырёх исходов;   bandHtml(band, text, nat) → плашка исхода
//   approachesHtml(list, picked) → строка: карты подходов ([data-dk=pick][data-id]);   luckHtml({ have, max }) → жетоны
//   burst(tray, slot) → золотые искры;   BANDS — слова и значки исходов;   still() — «меньше движения»?
//   setDiceSound(fn) — куда отдавать звук (js/sfx.js подключается сам): fn(name), имена — SOUNDS.
//
// Полёт — 1,15 с, касание лотка пропускает; при «меньше движения» всё встаёт сразу, без полёта и без звука качения.

// ── Мелочи ─────────────────────────────────────────────────────────────────────────────────────────────────────
const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const clamp = (x, a = 0, b = 1) => Math.max(a, Math.min(b, x));
export const still = () => typeof matchMedia !== 'undefined' && matchMedia('(prefers-reduced-motion: reduce)').matches;
export const signed = (n) => (n > 0 ? '+' + n : n < 0 ? '−' + Math.abs(n) : '±0');

export const SOUNDS = ['dice_rattle', 'dice_bounce', 'dice_land', 'dice_tick', 'dice_pick', 'band_fail', 'band_hard', 'band_ok', 'band_great'];
let sound = () => {};
export function setDiceSound(fn) { sound = typeof fn === 'function' ? fn : () => {}; }

const svg = (d, vb = 24) => `<svg viewBox="0 0 ${vb} ${vb}" aria-hidden="true" focusable="false">${d}</svg>`;
/** Четыре исхода: слово, строка по умолчанию, значок (форма у каждого своя — цвет не единственный признак). */
export const BANDS = {
  fail: { ru: 'Провал', icon: svg('<path d="M4 3.5 11 3l-1.6 5 3 3.2-2.6 3.6 1.4 5.6C6.6 18 4 14 4 9.200z" fill="currentColor"/><path d="M13.600 3 20 3.500v5.700c0 4.600-2.400 8.500-6.500 10.900l-1.200-5.100 2.700-3.900-3-3.100z" fill="currentColor" opacity=".72"/>') },
  hard: { ru: 'С трудом', icon: svg('<path d="M12 2.500 20 5v5.500c0 5-3.200 8.900-8 11-4.800-2.100-8-6-8-11V5z" fill="none" stroke="currentColor" stroke-width="2.200" stroke-linejoin="round"/><path d="M12 5v14c-3.600-1.900-5.700-4.900-5.700-8.500V6.700z" fill="currentColor"/>') },
  ok: { ru: 'Успех', icon: svg('<path d="M12 2 20.500 4.800v6c0 5.200-3.400 9-8.500 11.200C6.900 19.800 3.500 16 3.500 10.800v-6z" fill="currentColor"/><path d="m7.600 11.600 3.200 3.300 5.800-6.600" fill="none" stroke="var(--dk-ic, #0d2620)" stroke-width="2.600" stroke-linecap="round" stroke-linejoin="round"/>') },
  great: { ru: 'Блестяще', icon: svg('<path d="M3 18.500 2 7.500l5.400 4L12 3l4.600 8.500 5.400-4-1 11z" fill="currentColor"/><path d="M3.400 20.200h17.200v2H3.400z" fill="currentColor"/><circle cx="12" cy="14.800" r="1.900" fill="var(--dk-ic, #5a0f18)"/>') },
};
const ORDER = ['fail', 'hard', 'ok', 'great'];

// ── Тело кости: настоящий двадцатигранник ─────────────────────────────────────────────────────────────────────────
const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const norm = (a) => { const l = Math.hypot(...a) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };
const mul = (A, B) => A.map((r) => [0, 1, 2].map((j) => r[0] * B[0][j] + r[1] * B[1][j] + r[2] * B[2][j]));
const app = (M, v) => [dot(M[0], v), dot(M[1], v), dot(M[2], v)];
function rot(axis, a) {
  const [x, y, z] = norm(axis), c = Math.cos(a), s = Math.sin(a), t = 1 - c;
  return [[t * x * x + c, t * x * y - s * z, t * x * z + s * y], [t * x * y + s * z, t * y * y + c, t * y * z - s * x], [t * x * z - s * y, t * y * z + s * x, t * z * z + c]];
}
const PHI = (1 + Math.sqrt(5)) / 2;
const V = [[-1, PHI, 0], [1, PHI, 0], [-1, -PHI, 0], [1, -PHI, 0], [0, -1, PHI], [0, 1, PHI], [0, -1, -PHI], [0, 1, -PHI], [PHI, 0, -1], [PHI, 0, 1], [-PHI, 0, -1], [-PHI, 0, 1]].map(norm);
const FACES = [];
for (let i = 0; i < 12; i++) for (let j = i + 1; j < 12; j++) for (let k = j + 1; k < 12; k++) {
  const e = (a, b) => Math.hypot(...sub(V[a], V[b])) < 1.1;
  if (!e(i, j) || !e(j, k) || !e(i, k)) continue;
  let f = [i, j, k];
  let n = norm(cross(sub(V[j], V[i]), sub(V[k], V[i])));
  if (dot(n, V[i]) < 0) { f = [i, k, j]; n = n.map((x) => -x); }
  FACES.push({ v: f, n, num: 0 });
}
{ // противоположные грани в сумме дают 21, соседние числа разбросаны
  const lows = [1, 14, 8, 5, 17, 11, 3, 19, 6, 12]; let q = 0;
  for (const f of FACES) if (!f.num) { f.num = lows[q++]; FACES.find((g) => dot(g.n, f.n) < -0.99).num = 21 - f.num; }
}
/** Положение, в котором число v смотрит на игрока и читается прямо (лёгкий наклон — чтобы кость была телом, а не значком). */
function restPose(v, seed = 0) {
  const f = FACES.find((x) => x.num === v) || FACES.find((x) => x.num === 20);
  const up = norm(sub(V[f.v[0]], f.n.map((x) => x * dot(V[f.v[0]], f.n))));
  const right = cross(up, f.n);
  const M = [right, up, f.n]; // грань → к зрителю, её вершина → вверх
  const k = ((seed * 7919) % 13) / 13 - 0.5;
  return mul(mul(rot([1, 0, 0], 0.17), rot([0, 1, 0], -0.13)), mul(rot([0, 0, 1], k * 0.2), M));
}

// ── Материалы ────────────────────────────────────────────────────────────────────────────────────────────────────
const TONES = {
  bone: { hi: '#FFF8E4', mid: '#EFDDB4', lo: '#C79F62', num: '#4A170F', cut: '#FFFDF2', edge: '#FFF9E6', line: '#5A3A1C', speck: 'rgba(120,74,30,.20)', spec: 0.55, shade: '52,24,10' },
  jet: { hi: '#46606A', mid: '#20353D', lo: '#0E1B21', num: '#F3DFAF', cut: '#050B0E', edge: '#8FB0B8', line: '#04090B', speck: 'rgba(170,215,220,.12)', spec: 0.85, shade: '0,6,10' },
  brass: { hi: '#FFEDB0', mid: '#E3AE45', lo: '#8E5A17', num: '#3C1C05', cut: '#FFF6CF', edge: '#FFF1BD', line: '#4A2A08', speck: 'rgba(90,50,8,.18)', spec: 0.95, shade: '54,24,0' },
  garnet: { hi: '#E2475A', mid: '#A01729', lo: '#4F0712', num: '#FFE1A0', cut: '#2B0308', edge: '#FF9CA4', line: '#24030A', speck: 'rgba(255,170,170,.14)', spec: 0.95, shade: '24,0,6' },
};
const ALIAS = { mine: 'bone', foe: 'jet' };
const toneOf = (t) => (TONES[t] ? t : ALIAS[t] || 'bone');
const TX = 168; // сторона полотна грани
const TRI = [[TX / 2, 3], [4, TX * 0.866 + 1], [TX - 4, TX * 0.866 + 1]]; // вершины грани обходятся против часовой: верх, лево, право
const faceCache = new Map();
const FONT = '"Noto Sans", "PT Sans", system-ui, sans-serif';
function canvas(w, h) { const c = document.createElement('canvas'); c.width = w; c.height = h; return c; }
function faceTex(tone, num) {
  const key = tone + num;
  if (faceCache.has(key)) return faceCache.get(key);
  const T = TONES[tone], c = canvas(TX, TX), g = c.getContext('2d');
  const cx = TX / 2, cy = TX * 0.58;
  const gr = g.createRadialGradient(cx, cy, 4, cx, cy, TX * 0.62);
  gr.addColorStop(0, T.hi); gr.addColorStop(0.5, T.mid); gr.addColorStop(1, T.lo);
  g.fillStyle = gr; g.fillRect(0, 0, TX, TX);
  let s = 867 + (typeof num === 'number' ? num * 31 : 7); // поры и прожилки: у каждой грани свои, но всегда те же
  const r = () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; };
  g.fillStyle = T.speck; g.strokeStyle = T.speck; g.lineWidth = 1;
  for (let i = 0; i < 70; i++) { g.beginPath(); g.ellipse(r() * TX, r() * TX, 0.5 + r() * 1.3, 0.4 + r() * 0.8, r() * 3, 0, 7); g.fill(); }
  for (let i = 0; i < 9; i++) { const x = r() * TX, y = r() * TX; g.beginPath(); g.moveTo(x, y); g.quadraticCurveTo(x + 14, y + (r() - 0.5) * 12, x + 26 + r() * 20, y + (r() - 0.5) * 18); g.stroke(); }
  if (num != null) {
    const txt = String(num), px = txt.length > 1 ? 62 : 72;
    g.font = `700 ${px}px ${FONT}`; g.textAlign = 'center'; g.textBaseline = 'middle';
    const y = TX * 0.605;
    g.fillStyle = T.cut; g.globalAlpha = 0.85; g.fillText(txt, cx + 1.8, y + 2.2); g.globalAlpha = 1; // кромка реза ловит свет
    g.fillStyle = T.num; g.fillText(txt, cx, y);
    if (num === 6 || num === 9) { g.fillStyle = T.cut; g.fillRect(cx - 17, y + 31.5, 38, 6); g.fillStyle = T.num; g.fillRect(cx - 19, y + 29, 38, 6); }
  }
  faceCache.set(key, c);
  return c;
}
function mapTri(g, img, p) { // полотно грани → треугольник на экране (аффинно)
  const [a, b, c] = TRI, [A, B, C] = p;
  const d = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1]);
  const m11 = ((B[0] - A[0]) * (c[1] - a[1]) - (C[0] - A[0]) * (b[1] - a[1])) / d;
  const m12 = ((B[1] - A[1]) * (c[1] - a[1]) - (C[1] - A[1]) * (b[1] - a[1])) / d;
  const m21 = ((C[0] - A[0]) * (b[0] - a[0]) - (B[0] - A[0]) * (c[0] - a[0])) / d;
  const m22 = ((C[1] - A[1]) * (b[0] - a[0]) - (B[1] - A[1]) * (c[0] - a[0])) / d;
  g.transform(m11, m12, m21, m22, A[0] - m11 * a[0] - m21 * a[1], A[1] - m12 * a[0] - m22 * a[1]);
  g.drawImage(img, 0, 0);
}
const LIGHT = norm([-0.55, 0.72, 0.62]);
const HALF = norm([LIGHT[0], LIGHT[1], LIGHT[2] + 1]);
/** Нарисовать кость: g — контекст, (cx, cy) — центр, R — радиус, M — положение, blank — на верхней грани «?». */
function drawDie(g, cx, cy, R, M, tone, blank = null) {
  const T = TONES[tone];
  const P = V.map((v) => { const p = app(M, v), k = 5 / (5 - p[2]); return { s: [cx + p[0] * R * k, cy - p[1] * R * k], p }; });
  g.lineJoin = 'round';
  for (const f of FACES) {
    const n = app(M, f.n), c = app(M, V[f.v[0]]);
    if (n[2] * 5 - dot(n, c) <= 0.02) continue; // грань отвёрнута
    const pts = f.v.map((i) => P[i].s);
    const path = () => { g.beginPath(); g.moveTo(...pts[0]); g.lineTo(...pts[1]); g.lineTo(...pts[2]); g.closePath(); };
    g.save(); path(); g.clip();
    mapTri(g, faceTex(tone, blank != null && f.num === 20 ? '?' : f.num), pts);
    g.restore();
    // свет: каждая вершина освещена по-своему, грань — переход от светлой к тёмной
    const lit = f.v.map((i) => 0.42 + 0.62 * Math.max(0, dot(n, LIGHT)) * 0.75 + 0.36 * dot(P[i].p, LIGHT));
    const hi = lit.indexOf(Math.max(...lit)), lo = lit.indexOf(Math.min(...lit));
    const gr = g.createLinearGradient(...pts[hi], ...pts[lo]);
    const col = (l) => (l < 0.8 ? `rgba(${T.shade},${clamp((0.8 - l) * 1.12, 0, 0.86)})` : `rgba(255,250,232,${clamp((l - 0.8) * 0.5, 0, 0.3)})`);
    gr.addColorStop(0, col(lit[hi])); gr.addColorStop(1, col(lit[lo]));
    path(); g.fillStyle = gr; g.fill();
    const sp = Math.pow(Math.max(0, dot(n, HALF)), 26) * T.spec;
    if (sp > 0.02) { g.fillStyle = `rgba(255,252,240,${sp * 0.5})`; g.fill(); }
    g.strokeStyle = T.line; g.lineWidth = Math.max(0.6, R * 0.022); g.globalAlpha = 0.55; g.stroke(); // ребро: тень
    g.globalAlpha = clamp(dot(n, LIGHT) * 0.9, 0.08, 0.9); g.strokeStyle = T.edge; g.lineWidth = Math.max(0.5, R * 0.012); g.stroke(); // и блик на фаске
    g.globalAlpha = 1;
  }
}

const imgCache = new Map();
function dieImage(value, tone, big) {
  const key = tone + '|' + value + '|' + (big ? 1 : 0);
  if (imgCache.has(key)) return imgCache.get(key);
  const px = big ? 300 : 132, c = canvas(px, px), g = c.getContext('2d');
  drawDie(g, px / 2, px / 2, px * 0.475, restPose(value == null ? 20 : value, value || 0), tone, value == null ? true : null);
  const url = c.toDataURL('image/webp', 0.92);
  imgCache.set(key, url);
  return url;
}
if (typeof document !== 'undefined' && document.fonts && document.fonts.load) { // цифры выбиты шрифтом игры: пришёл шрифт — перебить
  document.fonts.load('700 60px "Noto Sans"', '0123456789?').then(() => { faceCache.clear(); imgCache.clear(); }).catch(() => {});
}

export function dieHtml(value, { tone = 'bone', size = 64, drop = false, nat = null, cls = '' } = {}) {
  const t = toneOf(tone);
  return `<span class="dk-die dk-die--${t} ${cls}${drop ? ' is-drop' : ''}${nat ? ' is-' + nat : ''}" style="--sz:${size}px"><img src="${dieImage(value, t, size > 60)}" alt="" draggable="false">${nat === 'rout' ? '<svg class="dk-die__crack" viewBox="0 0 64 64" aria-hidden="true"><path d="M20 7l5 8-4 6 3 6M25 15l9-2 4 4M59 24l-9 3-2 7 4 6-5 6 1 8M48 34l-7 1M8 40l7 2 4-3 4 8-3 8M23 47l8 3" fill="none"/></svg>' : ''}<b class="d20__n">${value == null ? '?' : value}</b></span>`;
}

// ── Полёт ────────────────────────────────────────────────────────────────────────────────────────────────────────
const FLIGHT = 1150;
const HITS = [0.36, 0.62, 0.8, 0.92]; // касания стола, доли полёта; последнее — кость встала
const TOPS = [1.5, 0.95, 0.36, 0.1];  // высота дуги перед каждым касанием, в радиусах
function heightAt(t) {
  let a = 0;
  for (let i = 0; i < HITS.length; i++) {
    if (t < HITS[i]) { const u = (t - a) / (HITS[i] - a); return i === 0 ? TOPS[0] * (1 - u * u) : TOPS[i] * 4 * u * (1 - u); }
    a = HITS[i];
  }
  return 0;
}
const live = new WeakMap(); // лоток → идущий полёт

export function flyDice(tray, list, { ms = FLIGHT, sound: snd = true } = {}) {
  const prev = live.get(tray); if (prev) prev.skip();
  const slots = list.filter((d) => d && d.slot);
  let finish; const done = new Promise((r) => { finish = r; });
  const land = () => { for (const d of slots) { d.slot.classList.remove('is-flying'); d.slot.classList.add('is-landed'); } };
  if (still() || ms <= 0 || !slots.length || !tray.isConnected) { land(); finish(); return { done, skip() {} }; }
  const box = tray.getBoundingClientRect(), W = tray.clientWidth, H = tray.clientHeight; // поле внутри каймы
  const dpr = Math.min(2, window.devicePixelRatio || 1);
  const cv = canvas(Math.round(W * dpr), Math.round(H * dpr)); cv.className = 'dk-fly'; cv.setAttribute('aria-hidden', 'true');
  const g = cv.getContext('2d');
  const dice = slots.map((d, i) => {
    const b = d.slot.getBoundingClientRect(), R = (d.size || Math.min(b.width, b.height) || 64) * 0.475;
    const to = [b.left - box.left + b.width / 2 - tray.clientLeft, b.top - box.top + b.height / 2 - tray.clientTop];
    const from = d.from || (i % 2 ? 'right' : 'left');
    const st = from === 'left' ? [-R * 1.4, H * 0.92] : from === 'right' ? [W + R * 1.4, H * 0.1] : from === 'top' ? [to[0] + W * 0.3, -R * 1.5] : [to[0] - W * 0.24, H + R * 1.5];
    const dir = norm([to[0] - st[0], -(to[1] - st[1]), 0]);
    const ax = [-dir[1], dir[0], 0.25 + 0.2 * i]; // катится туда, куда летит
    return { to, st, R, M: restPose(d.value, d.value), tone: toneOf(d.tone), delay: d.delay || 0, ax, spin: 13 + 1.7 * i, bow: (i % 2 ? -1 : 1) * Math.min(26, W * 0.06), hit: 0, dust: [] };
  });
  const total = ms + Math.max(...dice.map((d) => d.delay));
  let raf = 0, t0 = 0, over = false;
  const end = () => {
    if (over) return; over = true;
    cancelAnimationFrame(raf); clearTimeout(guard); tray.removeEventListener('pointerdown', end);
    land(); cv.remove(); live.delete(tray);
    if (snd) sound('dice_land');
    finish();
  };
  const guard = setTimeout(end, total + 500); // вкладка спит — кадров нет, а итог нужен
  const frame = (now) => {
    if (over) return;
    if (!t0) t0 = now;
    const el = now - t0;
    if (el >= total) { end(); return; }
    g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, W, H);
    for (const d of dice) {
      const t = clamp((el - d.delay) / ms); if (t <= 0) continue;
      const e = 1 - Math.pow(1 - clamp(t / 0.95), 2.3), h = heightAt(t);
      const x = d.st[0] + (d.to[0] - d.st[0]) * e + Math.sin(e * Math.PI) * d.bow, y = d.st[1] + (d.to[1] - d.st[1]) * e;
      while (d.hit < HITS.length && t >= HITS[d.hit]) {
        const k = 1 - d.hit / HITS.length;
        if (snd && d.hit < 3) sound('dice_bounce');
        for (let i = 0; i < 7; i++) { const a = i / 7 * 6.28 + d.hit; d.dust.push({ x, y: y + d.R * 0.5, vx: Math.cos(a) * 60 * k, vy: Math.sin(a) * 26 * k - 18 * k, at: el }); }
        d.hit++;
      }
      // тень: чем выше кость, тем тень дальше и бледнее
      const sx = x + h * d.R * 0.32, sy = y + d.R * (0.2 + h * 0.34), sr = d.R * (1.02 + h * 0.2);
      const sg = g.createRadialGradient(sx, sy, sr * 0.3, sx, sy, sr); const al = 0.62 / (1 + h * 0.9);
      sg.addColorStop(0, `rgba(10,2,4,${al})`); sg.addColorStop(1, 'rgba(10,2,4,0)');
      g.fillStyle = sg; g.beginPath(); g.ellipse(sx, sy, sr, sr * 0.86, 0, 0, 7); g.fill();
      for (const p of d.dust) { const q = (el - p.at) / 300; if (q < 1) { g.fillStyle = `rgba(255,214,140,${0.55 * (1 - q)})`; g.beginPath(); g.arc(p.x + p.vx * q, p.y + p.vy * q, 1.5 * (1 - q * 0.5), 0, 7); g.fill(); } }
      // вращение гаснет, ось слегка гуляет, в конце кость качается на грани
      const q = Math.pow(1 - clamp(t / 0.93), 1.75), rock = t > 0.8 ? Math.sin((t - 0.8) * 44) * 0.085 * (1 - t) / 0.2 : 0;
      const ax = [d.ax[0] + 0.5 * Math.sin(q * 5), d.ax[1] + 0.35 * Math.cos(q * 4) * q, d.ax[2]];
      drawDie(g, x, y - h * d.R * 0.62, d.R * (1 + h * 0.1), mul(rot(ax, d.spin * q + rock), d.M), d.tone);
    }
    raf = requestAnimationFrame(frame);
  };
  for (const d of slots) { d.slot.classList.remove('is-landed'); d.slot.classList.add('is-flying'); }
  tray.append(cv);
  if (snd) sound('dice_rattle');
  tray.addEventListener('pointerdown', end);
  raf = requestAnimationFrame(frame);
  const api = { done, skip: end };
  live.set(tray, api);
  return api;
}

/** Золотые искры из места slot (выпало 20, исход «Блестяще»). Само убирается. */
export function burst(tray, slot, { n = 46, color = ['#FFF3C4', '#FFD66B', '#F2A93B'] } = {}) {
  if (still() || !tray.isConnected) return;
  const box = tray.getBoundingClientRect(), b = slot.getBoundingClientRect(), dpr = Math.min(2, window.devicePixelRatio || 1);
  const W = tray.clientWidth, H = tray.clientHeight, cv = canvas(Math.round(W * dpr), Math.round(H * dpr)); cv.className = 'dk-fly'; cv.setAttribute('aria-hidden', 'true');
  const g = cv.getContext('2d'), x0 = b.left - box.left - tray.clientLeft + b.width / 2, y0 = b.top - box.top - tray.clientTop + b.height / 2;
  const p = Array.from({ length: n }, (_, i) => { const a = i * 2.399, v = 70 + (i * 53 % 170); return { a, v, r: 1 + (i * 7 % 5) * 0.45, c: color[i % color.length], l: 0.6 + (i * 13 % 10) / 22 }; });
  tray.append(cv); let t0 = 0;
  const f = (now) => {
    if (!t0) t0 = now; const t = (now - t0) / 1000;
    if (t > 1.1 || !cv.isConnected) { cv.remove(); return; }
    g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, W, H);
    for (const q of p) {
      const k = t / q.l; if (k >= 1) continue; const e = 1 - Math.pow(1 - k, 2.4), d = b.width * 0.4 + q.v * e * 0.75;
      g.globalAlpha = 1 - k * k; g.fillStyle = q.c; g.beginPath(); g.arc(x0 + Math.cos(q.a) * d, y0 + Math.sin(q.a) * d + 60 * t * t, q.r * (1 - k * 0.4), 0, 7); g.fill();
    }
    requestAnimationFrame(f);
  };
  requestAnimationFrame(f);
}

/** Число набегает от from к to. */
export async function countTo(el, from, to, ms = 240) {
  if (!el) return;
  if (!still() && ms > 0 && from !== to) {
    const n = Math.min(Math.abs(to - from), 8);
    for (let i = 1; i < n; i++) { el.textContent = String(Math.round(from + (to - from) * i / n)); await sleep(ms / n); if (!el.isConnected) return; }
  }
  el.textContent = String(to);
}

// ── Готовые куски разметки ───────────────────────────────────────────────────────────────────────────────────────
export function chanceHtml(ch, { hit = null } = {}) {
  if (!ch) return '';
  const v = ORDER.map((k) => Math.max(0, Math.round(Number(ch[k]) || 0)));
  const label = ORDER.map((k, i) => `${BANDS[k].ru} ${v[i]} %`).join(', ');
  return `<div class="dk-chance${hit ? ' has-hit' : ''}" role="img" aria-label="Чего ждать: ${label}">
    <div class="dk-chance__bar">${ORDER.map((k, i) => (v[i] ? `<i class="dk-b--${k}${hit === k ? ' is-hit' : ''}" style="flex-grow:${v[i]}"></i>` : '')).join('')}</div>
    <div class="dk-chance__keys">${ORDER.map((k, i) => `<span class="dk-b--${k}${hit === k ? ' is-hit' : ''}${v[i] ? '' : ' is-zero'}">${BANDS[k].icon}<b>${v[i]} %</b><small>${BANDS[k].ru}</small></span>`).join('')}</div>
  </div>`;
}
export function bandHtml(band, text, nat = null) {
  const B = BANDS[band] || BANDS.ok;
  const raw = nat === 'glory' ? 'Двадцать на кости' : nat === 'rout' ? 'Единица на кости' : '';
  return `<div class="dk-band dk-b--${BANDS[band] ? band : 'ok'}${nat ? ' is-' + nat : ''}" role="status"><span class="dk-band__ic">${B.icon}</span><div class="dk-band__t">${raw ? `<em>${raw}</em>` : ''}<b>${B.ru}</b>${text ? `<small>${esc(text)}</small>` : ''}</div></div>`;
}
const LOCK = svg('<path d="M6 10V7.500a6 6 0 0 1 12 0V10h1.500v11h-15V10zm2.800 0h6.400V7.500a3.200 3.200 0 0 0-6.400 0z" fill="currentColor"/>');
export function approachesHtml(list, picked) {
  if (!list || !list.length) return '';
  return `<div class="dk-apps dk-apps--${Math.min(4, list.length)}" role="radiogroup" aria-label="Как взяться за дело">${list.map((a) => `<button type="button" class="dk-app${picked === a.id ? ' is-on' : ''}${a.off ? ' is-off' : ''}" data-dk="pick" data-id="${esc(a.id)}" role="radio" aria-checked="${picked === a.id}"${a.off ? ' aria-disabled="true"' : ''}>
      <span class="dk-app__art"${a.art ? ` style="background-image:url('${esc(a.art)}');background-position:${esc(a.pos || '50% 50%')}"` : ''}>${a.icon || ''}</span>
      <b class="dk-app__n">${esc(a.title)}</b>
      <span class="dk-app__l">${esc(a.line || '')}</span>
      ${a.off ? `<span class="dk-app__why">${LOCK}${esc(a.why || 'Сейчас нельзя')}</span>` : (a.gives || []).map((g) => `<span class="dk-app__g">${esc(g)}</span>`).join('')}
      <span class="dk-app__cost">${esc(a.cost || 'Даром')}</span>
      <i class="dk-app__on" aria-hidden="true">Выбрано</i>
    </button>`).join('')}</div>`;
}
const TOKEN = svg('<circle cx="12" cy="12" r="10.500" fill="url(#dk-tok)" stroke="#5c3608" stroke-width="1"/><circle cx="12" cy="12" r="7.800" fill="none" stroke="#7a4c10" stroke-width="1"/><path d="m12 5.800 1.800 4.400 4.400 1.800-4.400 1.800L12 18.200l-1.800-4.400L5.800 12l4.400-1.800z" fill="#7a1220"/><defs><radialGradient id="dk-tok" cx=".35" cy=".3" r=".9"><stop offset="0" stop-color="#fff4c4"/><stop offset=".45" stop-color="#ecb84c"/><stop offset="1" stop-color="#99611a"/></radialGradient></defs>');
export function luckHtml({ have = 0, max = have } = {}) {
  const n = Math.max(have, max);
  return `<span class="dk-luck" role="img" aria-label="Удача: ${have} из ${n}">${Array.from({ length: Math.min(n, 6) }, (_, i) => `<i class="${i < have ? 'on' : ''}">${TOKEN}</i>`).join('')}</span>`;
}

// ── Лоток целиком ────────────────────────────────────────────────────────────────────────────────────────────────
export function diceCheck(spec) {
  const s = { mods: [], chance: null, target: null, approaches: null, picked: null, luck: null, ...spec };
  const words = { roll: 'Бросить кость', done: 'Дальше', ...(spec.words || {}) };
  const root = document.createElement('section');
  root.className = 'dk'; root.setAttribute('aria-label', s.title || 'Бросок');
  let stage = 'ready', res = null, busy = false, hurry = false, flight = null, gone = false, first = null;
  const $ = (q) => root.querySelector(q);
  const needPick = () => !!(s.approaches && s.approaches.length && !s.picked);
  const rows = (mods, lit) => (mods && mods.length ? mods : [{ ru: 'Надбавок нет', v: null }]).map((m) => `<li class="${lit ? 'is-lit' : ''}${m.v < 0 ? ' is-neg' : ''}"><span>${esc(m.ru)}</span><b>${m.v == null ? '' : signed(m.v)}</b></li>`).join('');
  const natOf = (r) => { const d = r.dice ? r.dice[r.kept || 0] : r.die; return d === 20 ? 'glory' : d === 1 ? 'rout' : null; };
  const slotsHtml = (r, landed) => {
    if (!r) return `<span class="dk-slot is-wait">${dieHtml(null, { tone: s.tone || 'bone', size: 124 })}</span>`;
    const two = r.dice && r.dice.length > 1;
    return (two ? r.dice : [r.die]).map((v, i) => { const keep = !two || i === (r.kept || 0); return `<span class="dk-slot${keep ? ' is-keep' : ' is-spare'}${landed ? ' is-landed' : ''}" data-i="${i}">${dieHtml(v, { tone: i ? 'brass' : s.tone || 'bone', size: two ? 88 : 124, nat: keep && landed ? natOf(r) : null })}</span>`; }).join('');
  };
  const acts = () => {
    if (stage === 'roll') return '<button type="button" class="mk-btn mk-btn--secondary dk__skip" data-dk="skip">Сразу к итогу</button>';
    if (stage === 'done') {
      const L = s.luck, can = !!(L && s.onReroll && !res.dice);
      return `${can ? `<button type="button" class="mk-btn mk-btn--secondary dk__luck" data-dk="luck"${L.have > 0 ? '' : ' disabled'}>${luckHtml(L)}<span>${L.have > 0 ? 'Перебросить за Удачу' : 'Удачи не осталось'}</span></button>` : ''}
        <button type="button" class="mk-btn mk-btn--primary dk__go" data-dk="done">${esc(words.done)}</button>`;
    }
    return `<button type="button" class="mk-btn mk-btn--primary dk__go" data-dk="roll"${needPick() ? ' disabled' : ''}>${needPick() ? 'Сначала выберите подход' : esc(words.roll)}</button>`;
  };
  function paint() {
    if (gone) return;
    root.dataset.stage = stage;
    root.dataset.band = stage === 'done' && res ? res.band : '';
    const done = stage === 'done', mods = (res && res.mods) || s.mods, target = res && res.target != null ? res.target : s.target;
    const sum = mods.reduce((a, m) => a + (m.v || 0), 0);
    root.innerHTML = `<header class="dk__head"><b>${esc(s.title || '')}</b>${s.sub ? `<small>${esc(s.sub)}</small>` : ''}</header>
      ${stage === 'ready' ? approachesHtml(s.approaches, s.picked) : ''}
      <div class="dk__tray${done && natOf(res) ? ' is-' + natOf(res) : ''}"><i class="dk__rays" aria-hidden="true"></i>
        <div class="dk__slots${res && res.dice ? ' is-two' : ''}">${slotsHtml(res, done)}</div>
        <div class="dk__tally"><small class="dk__k">Надбавка</small><ul>${rows(mods, done || stage === 'ready')}</ul>
          <div class="dk__sum"><span><small>${stage === 'ready' ? 'к броску' : 'вышло'}</small><b data-sum>${done ? res.total : stage === 'ready' ? signed(sum) : '…'}</b></span>${target != null ? `<span class="dk__need"><small>нужно</small><b>${target}</b></span>` : ''}</div></div>
      </div>
      <div class="dk__out">${done ? bandHtml(res.band, res.text, natOf(res)) : chanceHtml(s.chance)}</div>
      <div class="dk__acts">${acts()}</div>`;
  }
  const beat = (ms) => (hurry || still() ? Promise.resolve() : sleep(ms));
  async function play(r, again) {
    res = r; if (r.mods) s.mods = r.mods; if (r.luck) s.luck = r.luck;
    stage = 'roll'; hurry = false; paint();
    const tray = $('.dk__tray'), slots = [...root.querySelectorAll('.dk-slot')];
    const die = r.dice ? r.dice[r.kept || 0] : r.die;
    const list = r.dice ? [{ slot: slots[1], value: r.dice[1], tone: 'brass', size: 88, from: 'right' }] : [{ slot: slots[0], value: r.die, tone: s.tone || 'bone', size: 124, from: 'left' }];
    if (r.dice) slots[0].classList.add('is-landed');
    flight = flyDice(tray, list); await flight.done; flight = null;
    if (gone) return;
    root.classList.add('is-landed');
    if (r.dice) { slots.forEach((x, i) => x.classList.toggle('is-judged', i !== (r.kept || 0))); await beat(260); }
    const sumEl = $('[data-sum]'); let run = die; sumEl.textContent = String(run); sumEl.classList.add('is-live');
    const li = [...root.querySelectorAll('.dk__tally li')];
    await beat(180);
    for (let i = 0; i < li.length && !gone; i++) {
      const m = s.mods[i]; li[i].classList.add('is-lit');
      if (m && m.v) { if (!hurry) sound('dice_tick'); const to = run + m.v; await countTo(sumEl, run, to, hurry ? 0 : 90); run = to; await beat(130); }
    }
    if (gone) return;
    sumEl.textContent = String(r.total); await beat(200);
    if (gone) return;
    root.classList.remove('is-landed');
    stage = 'done'; paint(); root.classList.add('is-fresh'); setTimeout(() => root.classList.remove('is-fresh'), 1400);
    sound('band_' + (BANDS[r.band] ? r.band : 'ok'));
    const keep = $('.dk-slot.is-keep');
    if (keep && (r.band === 'great' || natOf(r) === 'glory')) burst($('.dk__tray'), keep);
    void again;
  }
  async function roll(again = false) {
    if (busy || gone || (!again && (stage !== 'ready' || needPick())) || (again && stage !== 'done')) return null;
    busy = true;
    try {
      const old = res, r = await (again ? s.onReroll && s.onReroll(old) : s.onRoll && s.onRoll(s.picked));
      if (!r || gone) return null;
      if (!again) first = r;
      if (again && !r.dice) { r.dice = [first.die, r.die]; r.kept = r.kept != null ? r.kept : 1; /* в счёт идёт та кость, что прислал хозяин */ }
      await play(r, again);
      return r;
    } finally { busy = false; }
  }
  const skip = () => { hurry = true; if (flight) flight.skip(); };
  async function choose(id) {
    const a = (s.approaches || []).find((x) => x.id === id);
    if (!a || a.off || stage !== 'ready' || s.picked === id) return;
    s.picked = id; sound('dice_pick'); paint();
    const ch = s.onPick && await s.onPick(id);
    if (ch && s.picked === id && stage === 'ready') { Object.assign(s, ch); paint(); }
  }
  root.addEventListener('click', (ev) => {
    const el = ev.target.closest('[data-dk]');
    if (!el) { if (stage === 'roll' && ev.target.closest('.dk__tray')) skip(); return; }
    ev.stopPropagation();
    const k = el.dataset.dk;
    if (k === 'pick') choose(el.dataset.id);
    else if (k === 'roll') roll();
    else if (k === 'luck') roll(true);
    else if (k === 'skip') skip();
    else if (k === 'done' && !busy && s.onDone) s.onDone(res);
  });
  paint();
  return {
    root, roll: () => roll(), reroll: () => roll(true), skip, pick: choose,
    set(patch) { Object.assign(s, patch); if (stage === 'ready') paint(); },
    /** Показать готовый итог без броска (например, вернулись на экран). */
    show(r) { res = r; first = first || r; if (r.mods) s.mods = r.mods; if (r.luck) s.luck = r.luck; stage = 'done'; paint(); },
    get stage() { return stage; }, get result() { return res; },
    destroy() { gone = true; skip(); root.remove(); },
  };
}
