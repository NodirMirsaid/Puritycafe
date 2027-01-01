// Карты стола «Колонны»: только разметка по готовым данным ведущего (спецификация 22, §12.1, §13.1, §8.3).
// На лице карты не больше четырёх вещей: рисунок со значком рода, имя, люди, Мощь. Остальное — по касанию (лист Колонны).
// Картина берётся из манифеста (js/art.js, paint(key)); нет картины — запасной вид: тон и крупный значок рода.
import { paint, portrait, facePaint } from '../../art.js';
import { icon, suitIcon } from './icons.js';

export const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
export const num = (n) => (n == null ? '—' : Math.round(Number(n)).toLocaleString('ru-RU'));
/** «воин» по числу: 1 воин, 2 воина, 5 воинов. */
export const menRu = (n) => { const a = Math.abs(n) % 100, b = a % 10; return num(n) + ' ' + (a > 10 && a < 20 ? 'воинов' : b === 1 ? 'воин' : b >= 2 && b <= 4 ? 'воина' : 'воинов'); };

/** style="…" с картиной; пусто, если картины нет (тогда работает запасной вид из css). */
export function artStyle(key) {
  const p = key ? paint(key) : null;
  if (!p) return '';
  const f = /^\d{1,3}% \d{1,3}%$/.test(p.focus || '') ? p.focus : '50% 40%';
  return ` style="background-image:url('${esc(p.url)}');background-position:${f}"`;
}
export const hasArt = (key) => !!(key && paint(key));

/** Рисунок карты: картина + значок рода в углу; lead — ещё и лицо Вожака, если он ведёт этот отряд и лицо есть. */
export function artBox(u, cls = '', lead = false) {
  const st = artStyle(u.art);
  return `<span class="ln-art${st ? '' : ' is-bare'}${cls ? ' ' + cls : ''}"${st}>${st ? '' : `<span class="ln-art__big">${suitIcon(u.suit, 34, u.suitRu)}</span>`}<span class="ln-suit">${suitIcon(u.suit, 18, u.suitRu)}</span>${lead && face(u.leader, 28) ? `<span class="ln-art__lead">${face(u.leader, 28)}</span>` : ''}</span>`;
}

/**
 * Карта Колонны на столе: главная карта стороны и Мощь всей Колонны. Что на лице, решает стол (24 §3.2):
 *   name  — имя главной карты (расстановка первого боя, сказание в одну Колонну, экран перестановки);
 *   word  — слово «Мощь» перед числом (расстановка и Круги первого боя; дальше число узнаётся по месту);
 *   count — остальные карты словами «ещё N»; иначе стопкой — уголками за главной.
 * Чего на лице нет, есть в подписи для чтения с экрана и в листе Колонны (касание).
 */
export function stackCard(b, col, side, { name = true, word = true, count = true } = {}) {
  const mine = side === b.me;
  const units = (col.units || []).filter((u) => u.side === side);
  const mainId = ((col.main || []).find((m) => m.side === side) || {}).unit;
  const main = units.find((u) => u.id === mainId) || units.find((u) => u.main) || units[0];
  if (!main) return `<div class="ln-stack ln-stack--empty">Пусто</div>`;
  const rest = units.filter((u) => u !== main);
  const more = !rest.length ? '' : count ? `<span class="ln-stack__more" aria-label="и ещё карт: ${rest.length}">ещё ${rest.length}</span>` : `<span class="ln-stack__pile" aria-hidden="true">${'<i></i>'.repeat(Math.min(rest.length, 3))}</span>`;
  const pw = Array.isArray(col.power) ? col.power[side] : main.power;
  return `<button class="ln-stack ln-stack--${mine ? 'me' : 'foe'}${name ? '' : ' ln-stack--bare'}${word ? ' has-word' : ''}" data-ln="stack" data-col="${col.col}" data-side="${side}" aria-label="${esc((mine ? 'Наши: ' : 'Враг: ') + main.nameRu)}, ${esc(main.suitRu)}, Мощь Колонны ${num(pw)}${rest.length ? ', и ещё карт: ' + rest.length : ''}${main.leader ? '. Ведёт ' + esc(main.leader.nameRu) : ''}. Показать карты">
    ${artBox(main, '', true)}${more}
    ${name ? `<span class="ln-stack__name">${esc(main.nameRu)}</span>` : ''}
    <span class="ln-stack__pw">${word ? '<small>Мощь</small>' : ''}<b>${num(pw)}</b></span>
  </button>`;
}

/**
 * Отметка на карте руки: выбрана (галочка) или сейчас не сыграть (песочные часы). Слов карты она не закрывает: на карте
 * с рисунком стоит в её углу (cardMark), на низком экране, где рисунка нет, — в строке перед словом (inMark; какая из
 * двух видна, решает css). Слова отметки — в подписи карты и в строке стола по касанию.
 */
const markOf = (sel, off, cls) => (sel ? `<span class="${cls} ${cls}--sel" aria-hidden="true">${icon('ok', { size: 12 })}</span>` : off ? `<span class="${cls} ${cls}--off" aria-hidden="true">${icon('later', { size: 12 })}</span>` : '');
const cardMark = (sel, off) => markOf(sel, off, 'ln-card__mark'), inMark = (sel, off) => markOf(sel, off, 'ln-card__in');

/** Карта отряда в руке (Запас): слово «Запас», рисунок с родом и Мощь (word — со словом «Мощь»). Имя и люди — в подписи и в строке стола по касанию. */
export function reserveCard(u, { sel = false, off = '', word = false } = {}) {
  return `<button class="ln-card ln-card--unit${sel ? ' is-sel' : ''}${off ? ' is-off' : ''}" data-ln="pick" data-type="unit" data-id="${esc(u.id)}" aria-pressed="${sel}" aria-label="Запас: ${esc(u.nameRu)}, ${esc(u.suitRu || '')}, ${menRu(u.men)}, Мощь ${num(u.power)}${off ? '. ' + esc(off) : ''}"${off ? ` data-why="${esc(u.nameRu + '. ' + off)}"` : ''}>
    <span class="ln-card__tag">${inMark(sel, off)}${icon('reserve', { size: 12 })}Запас</span>
    ${artBox(u, '', true)}
    <span class="ln-card__nums">${word ? '<small>Мощь</small>' : ''}<b>${num(u.power)}</b></span>${cardMark(sel, off)}
  </button>`;
}
/**
 * Карта Приёма в руке: рисунок и имя. Приём, который в этом Круге не сыграть, лежит с тем же именем, приглушённый и с
 * песочными часами: игрок видит, что у него припасено на следующие Круги. По касанию строка стола называет его и говорит
 * словами ведущего, когда он играется.
 */
export function handCard(c, { sel = false, off = '' } = {}) {
  const st = artStyle(c.art);
  return `<button class="ln-card ln-card--trick${sel ? ' is-sel' : ''}${off ? ' is-off' : ''}" data-ln="pick" data-type="card" data-id="${esc(c.id)}" aria-pressed="${sel}" aria-label="${esc(c.templateRu || 'Приём')}: ${esc(c.nameRu)}${off ? '. ' + esc(off) : ''}"${off ? ` data-why="${esc(c.nameRu + '. ' + off)}"` : ''}>
    <span class="ln-art${st ? '' : ' is-bare'}"${st}>${st ? '' : `<span class="ln-art__big">${icon('glory', { size: 30 })}</span>`}</span>
    <span class="ln-card__name">${inMark(sel, off)}${esc(c.nameRu)}</span>${cardMark(sel, off)}
  </button>`;
}
/** Рубашка скрытой карты врага. */
export const backCard = (label) => `<span class="ln-back" role="img" aria-label="${esc(label)}">${icon('hidden', { size: 14 })}</span>`;

/**
 * Лицо полководца или вожака. Ведущий присылает portrait — id человека или null; картина лица лежит в манифесте под
 * ключом p-<id>, где точки и подчёркивания заменены дефисами (js/art.js). Нет id или нет картины — пусто.
 */
export function face(l, px = 36) {
  if (!l || !l.portrait || !facePaint({ key: l.portrait })) return '';
  try { return `<span class="ln-face" style="--px:${px}px">${portrait({ id: l.portrait, key: l.portrait, name: l.nameRu }, px, 'calm', { frame: false })}</span>`; } catch (e) { return ''; }
}

/** Лицо в полосе стороны: картины нет — знак полководца в том же ободке, чтобы полосы были одного строя. */
export const sideFace = (l, px = 34) => face(l, px) || `<span class="ln-face ln-face--sign" style="--px:${px}px" aria-hidden="true">${icon('commander', { size: 20 })}</span>`;

/** Строка отряда в листе Колонны: всё, чего нет на лице карты. */
export function unitRow(u, { main = false } = {}) {
  const tr = (u.traits || []).map((t) => `<span class="ln-chip">${esc(t.ru)}</span>`).join('');
  const lv = (n, word, ic) => (n > 0 ? `<span class="ln-chip">${icon(ic, { size: 12 })}${word} ${n}</span>` : '');
  return `<li class="ln-urow">
    ${artBox(u)}
    <div class="ln-urow__txt">
      <b>${esc(u.nameRu)}</b>${main ? '<span class="ln-chip ln-chip--main">главная карта</span>' : ''}
      <span class="ln-urow__nums">${suitIcon(u.suit, 14, u.suitRu)} ${esc(u.suitRu || '')} · ${menRu(u.men)} · Мощь <b>${num(u.power)}</b></span>
      <span class="ln-urow__chips">${tr}${lv(u.drill, 'Выучка', 'drill')}${lv(u.gear, 'Снаряжение', 'gear')}</span>
      ${u.leader ? `<span class="ln-urow__lead">${face(u.leader, 28)}Ведёт ${esc(u.leader.nameRu)}</span>` : ''}
    </div>
  </li>`;
}

/** Бусины Духа: сколько осталось из начального. Число рядом — цвет и форма не единственный признак. */
export function beads(now, start) {
  const n = Math.max(0, Number(now) || 0), all = Math.max(n, Number(start) || 0);
  let s = '';
  for (let i = 0; i < all; i++) s += `<i class="${i < n ? 'is-on' : ''}"></i>`;
  return `<span class="ln-beads${all > 8 ? ' is-many' : ''}" aria-hidden="true">${s}</span>`;
}
