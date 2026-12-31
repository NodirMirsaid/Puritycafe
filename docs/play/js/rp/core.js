// Ролевой интерфейс (18 §15): общие кирпичи — портреты, нравы-медальоны, свеча Разлада, камень Цельности,
// расположение, печати нрава, слои (экран, лист, поповер). Только отображение: состояние меняют команды через Submit.
import * as mk from '../../../design-system/components/mk.js';
import { render, resolveCast, portraitOf, dnaFromId } from '../../../design-system/components/PortraitGen/portrait.js';
import { CAST } from '../../../design-system/components/PortraitGen/cast-bi867.js';
import { portrait as gamePortrait, facePaint } from '../art.js';

export { mk };
export const h = mk.h;

// ───────── числа и слова ─────────
export const signed = (n) => (n > 0 ? '+' : n < 0 ? '−' : '±') + Math.abs(Math.round(n));
export const ZONE_RU = { enemy: 'Враг', cold: 'Неприязнь', neutral: 'Ровно', warm: 'Расположен', devoted: 'Предан' };
export const zoneOf = (v) => (v <= -51 ? 'enemy' : v <= -11 ? 'cold' : v <= 10 ? 'neutral' : v <= 50 ? 'warm' : 'devoted');
export function years(n) {
  const a = Math.abs(n) % 100, b = a % 10;
  return n + ' ' + (a > 10 && a < 20 ? 'лет' : b === 1 ? 'год' : b >= 2 && b <= 4 ? 'года' : 'лет');
}
export const SKILLS = [['diplomacy', 'Слово'], ['martial', 'Меч'], ['stewardship', 'Хозяйство'], ['intrigue', 'Тень'], ['learning', 'Книга'], ['prowess', 'Удаль']];

// Значок нрава (собственный набор иконок дизайн-системы; смысл несёт кайма медальона, а не рисунок).
const TRAIT_ICON = {
  'tr.devout': 'piety', 'tr.doubter': 'quill', 'tr.bold': 'war', 'tr.timid': 'hourglass', 'tr.straight': 'seal', 'tr.sly': 'emblem-plot',
  'tr.openhanded': 'gold', 'tr.miserly': 'gold', 'tr.meek': 'emblem-people', 'tr.irascible': 'warning', 'tr.industrious': 'quill',
  'tr.idle': 'hourglass', 'tr.clement': 'emblem-legacy', 'tr.pitiless': 'emblem-martial', 'tr.modest': 'emblem-tiding', 'tr.haughty': 'prestige',
  'tr.sociable': 'emblem-people', 'tr.solitary': 'emblem-omen',
};
export const icon = (name, cls = '') => h('i', { class: `mk-i mk-i--${name}${cls ? ' ' + cls : ''}`, 'aria-hidden': 'true' });

// ───────── портреты (PortraitGen, книжная миниатюра) ─────────
const DNA = resolveCast(CAST);
const BY_KEY = new Map(CAST.map((c) => [c.id, c]));
const svgCache = new Map();
const RANK_OF = [[/корол[ья]?\b|король|королева/i, null], [/епископ/i, 'bishop'], [/элдормен/i, 'ealdorman'], [/тэн|рив/i, 'thegn'], [/вождь|ярл/i, 'chieftain'], [/этелинг|сын|принц/i, 'prince']];
function rankFor(p) {
  if (p.rank) return p.rank;
  const r = p.rankRu || '';
  if (/королева/i.test(r)) return 'queen';
  if (/король/i.test(r)) return 'king';
  for (const [re, v] of RANK_OF) if (v && re.test(r)) return v;
  return p.sex === 'f' ? 'noblewoman' : 'noble';
}
/** SVG-строка портрета человека из ответа вида: исторические — по составу bi-867, порождённые — по id. */
export function portraitSvg(p, { px = 128, emotion = 'calm', frame = true, facing } = {}) {
  // живописный портрет — та же картина, что в листах игры (art.js); рисованное лицо — когда картины нет
  const pic = facePaint({ ...p, key: p.key || p.portrait });
  if (pic) return gamePortrait({ ...p, key: p.key || p.portrait }, px, emotion, { frame, facing });
  const key = [p.portrait || p.key || p.id, p.age, rankFor(p), emotion, p.alive === false ? 'd' : 'a', frame ? 'f' : 'n', facing || '', px].join('|');
  if (svgCache.has(key)) return svgCache.get(key);
  const o = { px, emotion, rank: rankFor(p), age: p.age, dead: p.alive === false, frame, facing, title: p.name };
  const ch = BY_KEY.get(p.portrait || p.key);
  let svg;
  try {
    // Живая игра: тот же художник, что у листов и окон игры (art.js), — одно лицо на всех экранах.
    if (p.female !== undefined) svg = gamePortrait({ ...p, key: p.key || p.portrait || null }, px, emotion, { frame, facing });
    else if (ch) svg = portraitOf({ ...ch, born: p.age != null ? 867 - p.age : ch.born }, DNA, { ...o, year: 867 });
    else svg = render(dnaFromId(String(p.id), { culture: p.culture || 'anglo_saxon' }), { ...o, id: String(p.id), culture: p.culture || 'anglo_saxon', sex: p.sex || 'm' });
  } catch (e) { svg = null; }
  svgCache.set(key, svg);
  return svg;
}
/** Портрет-кнопка: size xs 40 · s 56 · m 96 · l 128 · xl 160 (ширина; кадр 4:5). round — медальон. */
export function portrait(p, { size = 'm', emotion, round = false, onTap, label, cls = '' } = {}) {
  const px = { xs: 48, s: 64, m: 112, l: 140, xl: 180 }[size] || 112;
  const el = h(onTap ? 'button' : 'span', { class: `rp-portrait rp-portrait--${size}${round ? ' rp-portrait--round' : ''}${p && p.alive === false ? ' is-dead' : ''} ${cls}`.trim(),
    type: onTap ? 'button' : null, 'aria-label': label || (p ? p.name : '') });
  const svg = p ? portraitSvg(p, { px, emotion, frame: !round }) : null;
  if (svg) el.innerHTML = svg; else el.append(h('span', { class: 'rp-portrait__mono' }, p ? (p.name || '?')[0] : '?'));
  if (onTap) el.addEventListener('click', (e) => { e.stopPropagation(); onTap(p); });
  return el;
}

// ───────── нравы ─────────
/** Медальон нрава: нимб (добродетель веры) — золотое сияние; тень (порок) — тёмная кайма; «ценят при дворе» — лавр. */
export function traitMedal(t, { size = 40 } = {}) {
  return h('span', { class: `rp-medal rp-medal--${t.aura || 'none'}${t.valued ? ' is-valued' : ''}`, style: `--_s:${size}px`, 'aria-hidden': 'true' },
    icon(TRAIT_ICON[t.id] || 'seal'));
}
export function pips(depth, of = 3) {
  const el = h('span', { class: 'rp-pips', 'aria-label': `глубина ${depth} из ${of}` });
  for (let i = 0; i < of; i++) el.append(h('i', { class: i < depth ? 'is-on' : '' }));
  return el;
}
export function traitIcon(id) { return TRAIT_ICON[id] || 'seal'; }

// ───────── свеча Разлада (без чисел, RP-D12) ─────────
const CANDLE_RU = ['Спокоен', 'Тяжело на душе', 'На пределе', 'Надрыв'];
/** Свеча: три яруса (Спокоен / Тяжело на душе / На пределе) и метки Надрыва между ними; пламя — где горит сейчас. */
export function candleMeter(c, { compact = false, preview } = {}) {
  const pos = (lv, burn) => Math.min(99.5, ((lv || 0) + (burn || 0) / 1000) / 3 * 100);
  const at = pos(c.level, c.burnPermille);
  const el = h('div', { class: `rp-candle${compact ? ' rp-candle--compact' : ''} is-l${c.level || 0}`, role: 'img',
    'aria-label': `Разлад: ${c.labelRu || CANDLE_RU[c.level || 0]}` },
    h('div', { class: 'rp-candle__track' },
      h('span', { class: 'rp-candle__wax', style: `width:${at}%` }),
      preview ? h('span', { class: `rp-candle__prev${preview.worse ? ' is-worse' : ''}`, style: `left:${Math.min(at, preview.at)}%;width:${Math.abs(preview.at - at)}%` }) : null,
      h('span', { class: 'rp-candle__notch', style: 'left:33.33%' }), h('span', { class: 'rp-candle__notch', style: 'left:66.66%' }),
      h('span', { class: 'rp-candle__flame', style: `left:${preview ? preview.at : at}%` })),
    compact ? null : h('div', { class: 'rp-candle__labels' },
      ['Спокоен', 'Тяжело на душе', 'На пределе'].map((t, i) => h('span', { class: i === (c.level || 0) ? 'is-on' : '' }, t))));
  return el;
}
export function candlePos(level, burn) { return Math.min(99.5, ((level || 0) + (burn || 0) / 1000) / 3 * 100); }

// ───────── камень Цельности в перстне ─────────
export function stone(ig, { size = 28 } = {}) {
  const lv = ig ? ig.level : 'ordinary';
  return h('span', { class: `rp-stone rp-stone--${lv}`, style: `--_s:${size}px`, role: 'img', 'aria-label': 'Цельность: ' + (ig ? ig.labelRu : '—') });
}

// ───────── расположение ─────────
/** Число расположения с зоной; тап — разбор причин (S25). */
export function opinionBadge(total, { zone, onTap, big = false } = {}) {
  const z = zone || zoneOf(total);
  const el = h(onTap ? 'button' : 'span', { class: `rp-op rp-op--${z}${big ? ' rp-op--big' : ''}`, type: onTap ? 'button' : null,
    'aria-label': `Расположение ${signed(total)}, ${ZONE_RU[z]}` },
    h('i', { class: `rp-op__arrow ${total > 10 ? 'is-up' : total < -10 ? 'is-down' : 'is-flat'}`, 'aria-hidden': 'true' }),
    h('b', {}, signed(total)), h('span', { class: 'rp-op__zone' }, ZONE_RU[z]));
  if (onTap) el.addEventListener('click', (e) => { e.stopPropagation(); onTap(el); });
  return el;
}
export function warmthTag(w, word) {
  return h('span', { class: `rp-warmth rp-warmth--${w}` }, h('i', { 'aria-hidden': 'true' }), word);
}

// ───────── печати нрава: «в нраве» и «против нрава» ─────────
/** Печать: в нраве — зелёный воск с знаком нрава; против — киноварь с 1–2 трещинами. */
export function markSeal(m, { size = 34 } = {}) {
  const inn = m.mode === 'in';
  const el = h('span', { class: `rp-mark ${inn ? 'rp-mark--in' : 'rp-mark--against'} rp-mark--c${m.cracks || 0}`, style: `--_s:${size}px`,
    title: (inn ? 'В нраве: ' : 'Против нрава: ') + (m.traitRu || '') },
    h('span', { class: 'rp-mark__wax' }, icon(TRAIT_ICON[m.trait] || 'seal')),
    m.cracks ? h('span', { class: 'rp-mark__crack', 'aria-hidden': 'true' }) : null);
  return el;
}
export function markLine(m) {
  const inn = m.mode === 'in';
  return h('span', { class: `rp-markline ${inn ? 'is-in' : 'is-against'}` }, markSeal(m, { size: 26 }),
    h('span', {}, h('b', {}, inn ? 'в нраве' : m.cracks > 1 ? 'против нрава ×2' : 'против нрава'), ' · ', m.traitRu || ''));
}

// ───────── слои: экран, лист, поповер ─────────
let ROOT = null;
const stack = [];
export function setRoot(el) { ROOT = el; }
export function root() {
  if (!ROOT) { ROOT = h('div', { id: 'rp-root', class: 'rp-root' }); document.body.append(ROOT); }
  return ROOT;
}
/** Слой: kind screen (во весь экран), sheet (нижний лист), pop (поповер), window (окно Вести). Возвращает закрыватель. */
export function pushLayer(el, { kind = 'sheet', onClose, scrim = true, name, refresh = null } = {}) {
  const r = root();
  const wrap = h('div', { class: `rp-layer rp-layer--${kind}`, 'data-rp': name || kind });
  const closeFn = () => closeLayer(wrap);
  if (scrim) {
    const s = h('div', { class: 'rp-scrim' });
    // Тап мимо закрывает слой, только если палец и опустился на подложку: отпускание долгого нажатия, которое открыло
    // поповер (вариант Вести, нрав), приходит кликом уже на подложку и иначе сразу закрывало подсказку.
    let armed = false;
    s.addEventListener('pointerdown', () => { armed = true; });
    if (kind !== 'screen' && kind !== 'window') s.addEventListener('click', () => { if (armed) closeFn(); armed = false; });
    wrap.append(s);
  }
  wrap.append(el);
  r.append(wrap);
  stack.push({ wrap, onClose, refresh });
  r.classList.add('is-open');
  document.dispatchEvent(new CustomEvent('rp:layers', { detail: { open: stack.length } }));
  return closeFn;
}
export function closeLayer(wrap) {
  const i = stack.findIndex((s) => s.wrap === wrap);
  if (i < 0) return;
  const [s] = stack.splice(i, 1);
  s.wrap.classList.add('is-closing');
  setTimeout(() => s.wrap.remove(), 160);
  if (!stack.length) root().classList.remove('is-open');
  document.dispatchEvent(new CustomEvent('rp:layers', { detail: { open: stack.length } }));
  if (s.onClose) s.onClose();
}
export function closeTop() { if (stack.length) closeLayer(stack[stack.length - 1].wrap); }
export function closeAll() { while (stack.length) closeLayer(stack[stack.length - 1].wrap); }
export const layers = () => stack.length;
/** Приказ исполнен: открытые листы перечитывают свои данные — расположение на них то же, что в списках. */
export async function refreshLayers() { for (const s of [...stack]) if (s.refresh && stack.includes(s)) await s.refresh().catch((e) => console.warn('rp refresh:', e && e.message)); }

/** Шапка листа: назад/закрыть, рубрика, подзаголовок. */
export function head(title, sub, { onClose, back = false, gilt = false } = {}) {
  return h('header', { class: `rp-head${gilt ? ' rp-head--gilt' : ''}` },
    h('button', { class: 'rp-head__close', type: 'button', 'aria-label': back ? 'Назад' : 'Закрыть', onclick: onClose }, icon(back ? 'back' : 'close')),
    h('div', { class: 'rp-head__text' }, h('h2', { class: 'rp-head__title' }, title), sub ? h('p', { class: 'rp-head__sub' }, sub) : null));
}
export function section(title, ...kids) {
  return h('section', { class: 'rp-sec' }, title ? h('h3', { class: 'rp-sec__title' }, h('span', {}, title)) : null, ...kids);
}

/** Поповер у якоря (подсказка нрава, разбор расположения). Закрывается тапом мимо. */
export function popover(anchor, content, { wide = false } = {}) {
  const box = h('div', { class: `rp-pop mk-vellum${wide ? ' rp-pop--wide' : ''}`, role: 'dialog' }, content);
  const close = pushLayer(box, { kind: 'pop', name: 'pop' });
  const r = anchor && anchor.getBoundingClientRect ? anchor.getBoundingClientRect() : null;
  requestAnimationFrame(() => {
    const W = window.innerWidth, H = window.innerHeight, bw = box.offsetWidth, bh = box.offsetHeight;
    let x = r ? r.left + r.width / 2 - bw / 2 : (W - bw) / 2, y = r ? r.bottom + 8 : (H - bh) / 2;
    if (r && y + bh > H - 12) y = Math.max(12, r.top - bh - 8);
    x = Math.max(10, Math.min(W - bw - 10, x));
    box.style.left = x + 'px'; box.style.top = y + 'px';
    box.classList.add('is-in');
  });
  return close;
}

// ───────── тосты ─────────
let toastSink = null;
export function setToastSink(fn) { toastSink = fn; }
export function toast(text, tone = 'info') {
  if (toastSink) { toastSink(text, tone); return; }
  const box = root().querySelector('.rp-toasts') || root().appendChild(h('div', { class: 'rp-toasts', 'aria-live': 'polite' }));
  const el = h('div', { class: `mk-toast rp-toast rp-toast--${tone}` }, text);
  box.prepend(el);
  setTimeout(() => el.remove(), 3600);
}

/** Долгое нажатие (450 мс, 17 §4.3) или тап — для разборов. */
export function onLong(el, fn, { tapToo = true } = {}) {
  let t = null, fired = false;
  el.addEventListener('pointerdown', () => { fired = false; t = setTimeout(() => { fired = true; fn(el); }, 450); });
  const cancel = () => clearTimeout(t);
  el.addEventListener('pointerup', cancel); el.addEventListener('pointerleave', cancel); el.addEventListener('pointercancel', cancel);
  el.addEventListener('click', (e) => { if (fired) { e.preventDefault(); return; } if (tapToo) { e.stopPropagation(); fn(el); } });
  el.addEventListener('contextmenu', (e) => e.preventDefault());
  return el;
}
