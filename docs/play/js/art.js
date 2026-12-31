// Портреты (PortraitGen, map/portraits), живописные картины (art/paint) и гравюры (ui/engravings) для листов и окон игры.
// Только отображение: ДНК исторических лиц — из состава пакета (CAST), рождённых в игре — из их id и родителей.
import { resolveCast, render, dnaFromId, inheritDNA } from '../../design-system/components/PortraitGen/portrait.js';
import { CAST } from '../../design-system/components/PortraitGen/cast-bi867.js';
import { plate as engraving } from '../../design-system/components/mk.js';

const DNA = resolveCast(CAST);
const BY_ID = new Map(CAST.map((c) => [c.id, c]));
const cache = new Map();
const HOUSE_COLOR = { 'house.wessex': '#B2472F', 'dyn.mercia_burgred': '#4F74A0' };

const CULT = (c) => (c || '').replace(/^cul\./, '') || 'anglo_saxon';

function rankOf(ch) {
  if (ch.clergy) return ch.female ? 'abbess' : 'bishop';
  const t = (ch.title || '').toLowerCase();
  if (ch.ruler && /уэссекс|мерси|нортумбр|англи|король|кенинг|гвинед|повис|дивед/.test(t)) return ch.female ? 'queen' : 'king';
  if (ch.ruler) return ch.female ? 'noblewoman' : 'ealdorman';
  return ch.female ? 'noblewoman' : 'noble';
}

const KEYS = new Map(); // packed id → content key (из ответов хоста), чтобы дети наследовали черты родителей
export function remember(ch) { if (ch && ch.id && ch.key) KEYS.set(ch.id, ch.key); }
function parentDna(packed) {
  if (!packed) return null;
  const key = KEYS.get(packed);
  return (key && DNA[key]) || DNA['pk.' + packed] || null;
}

/** DNA for a character answer of the host (query character / family entries): CAST by content key, else inherited, else from id. */
function dnaOf(ch) {
  if (ch.key && DNA[ch.key]) return DNA[ch.key];
  const id = 'pk.' + ch.id;
  if (DNA[id]) return DNA[id];
  const f = parentDna(ch.father), m = parentDna(ch.mother);
  const culture = CULT(ch.culture);
  const d = f || m ? inheritDNA(id, f || dnaFromId(id + 'f', { culture }), m || dnaFromId(id + 'm', { culture }), {}) : dnaFromId(id, { culture, family: ch.house || undefined });
  DNA[id] = d;
  return d;
}

/**
 * SVG-портрет: ch — {id, key, name, female, age, alive, culture, house, married, title, ruler, clergy}; px — размер показа.
 * emotion: calm | joy | sorrow | anger | fear | grief | pain.
 */
export function portrait(ch, px = 96, emotion = 'calm', { frame, facing } = {}) {
  if (!ch || !ch.id) return '';
  remember(ch);
  const cast = ch.key ? BY_ID.get(ch.key) : null;
  const rank = cast && cast.rank && !(ch.ruler && cast.rank === 'prince') ? cast.rank : rankOf(ch);
  const k = [ch.id, ch.age, rank, emotion, ch.alive === false, px, frame === false ? 'n' : 'f', facing || ''].join('|');
  if (cache.has(k)) return cache.get(k);
  const svg = render(dnaOf(ch), {
    id: ch.key || ch.id, culture: (cast && cast.culture) || CULT(ch.culture), sex: ch.female ? 'f' : 'm', age: ch.age == null ? 30 : ch.age,
    rank, emotion, married: !!ch.married, dead: ch.alive === false, px, title: ch.name, frame: frame !== false, facing,
    house: HOUSE_COLOR[cast && cast.house] ? { color: HOUSE_COLOR[cast.house], charge: 'cross', metal: 'or' } : undefined,
  });
  cache.set(k, svg);
  if (cache.size > 400) cache.delete(cache.keys().next().value);
  return svg;
}

/** Медальон: <span class="pmed">svg</span> */
export function medallion(ch, px = 64, emotion) { return `<span class="pmed" style="--px:${px}px">${portrait(ch, px, emotion)}</span>`; }

// ── Гравюры к Вестям и окнам: по смыслу заголовка/текста ───────────────────────
const PLATES = [
  [/эофорвик|йорк|york|нортумбр/i, 'pl-867-04-york', 'Гравюра: даны у стен Эофорвика'],
  [/свадьб|брак|пир|сват|невест/i, 'pl-867-07-feast', 'Гравюра: пир в зале'],
  [/похорон|смерть|умер|скончал|погреб|кончин/i, 'pl-867-08-burial', 'Гравюра: погребение'],
  [/болезн|недуг|хвор|лихорад/i, 'pl-867-13-ruler-ill', 'Гравюра: больной правитель'],
  [/осад|стен|пролом|штурм/i, 'pl-867-03-breach', 'Гравюра: пролом в стене'],
  [/битв|сеч|стена щитов|сражен|эшдаун|ashdown/i, 'pl-867-02-shieldwall', 'Гравюра: стена щитов'],
  [/ладь|корабл|набег|даны|викинг|войско с моря|великое войско/i, 'pl-867-01-longships', 'Гравюра: ладьи у берега'],
  [/фирд|домой|распуст|ополчен/i, 'pl-867-14-fyrd-home', 'Гравюра: фирд возвращается домой'],
  [/книг|минстер|монах|епископ|церк|обител|писц|учён/i, 'pl-867-06-scriptorium', 'Гравюра: скрипторий'],
  [/призыв|совет|уитан|собран|посол|дума|бургред/i, 'pl-867-05-witan', 'Гравюра: король и уитан'],
];
export function plateFor(...texts) {
  const s = texts.filter(Boolean).join(' ');
  for (const [re, id, alt] of PLATES) if (re.test(s)) return { id, alt: (paint(id) || {}).alt || alt };
  return { id: 'pl-867-05-witan', alt: (paint('pl-867-05-witan') || {}).alt || 'Гравюра: король и уитан' };
}

// ── Живописные картины (art/paint): ведут облик; гравюра остаётся запасной ───────────────────────────────────
// Список картин — art/paint/manifest.json (ключ, файл, размер, подпись для незрячих, точка, которую нельзя обрезать).
// Ключ картины = id гравюры: картина, добавленная в список позже, встаёт на место гравюры без правки кода;
// нет картины — показывается прежняя гравюра. Грузятся по одной, когда нужны (loading="lazy"), а не все сразу.
const PAINT_DIR = new URL('../art/paint/', import.meta.url).href;
const PAINT = new Map();
let paintLoaded = false;
/** Обещание списка картин (Map ключ → картина); без сети и без списка — пустой, игра идёт на гравюрах. */
export const paintReady = (typeof fetch === 'function' ? fetch(PAINT_DIR + 'manifest.json').then((r) => (r.ok ? r.json() : null)).catch(() => null) : Promise.resolve(null)).then((m) => {
  for (const it of (m && m.items) || []) {
    if (!it || !it.key || !it.file || /[\\/]|\.\./.test(it.file)) continue;
    PAINT.set(it.key, { key: it.key, url: PAINT_DIR + it.file, w: Number(it.w) || 1024, h: Number(it.h) || 1280, alt: it.altRu || '', focus: /^\d{1,3}% \d{1,3}%$/.test(it.focus || '') ? it.focus : '50% 50%' });
  }
  paintLoaded = true;
  if (typeof document !== 'undefined') { upgradeAll(document); syncSheetArt(); }
  return PAINT;
});
/** Картина по ключу: { key, url, w, h, alt, focus } или null (нет такой или список ещё не пришёл). */
export function paint(key) { return PAINT.get(key) || null; }
/** Первая из картин, что есть в списке: paintAny('pl-camp', 'pl-867-02-shieldwall'). */
export function paintAny(...keys) { for (const k of keys.flat()) { const p = PAINT.get(k); if (p) return p; } return null; }

function paintImg(p, { alt, eager = false } = {}) {
  const im = document.createElement('img');
  im.className = 'mk-paint__img'; im.alt = alt || p.alt || ''; im.decoding = 'async'; im.loading = eager ? 'eager' : 'lazy';
  im.width = p.w; im.height = p.h; im.style.objectPosition = p.focus; im.draggable = false;
  im.addEventListener('load', () => im.classList.add('is-in'), { once: true });
  im.src = p.url;
  if (im.complete && im.naturalWidth) im.classList.add('is-in');
  return im;
}
/**
 * Картинка по id: картина, если она есть в списке, иначе гравюра дизайн-системы. Подпись (alt) есть всегда.
 * format — как у гравюры (plate | fill); eager — грузить сразу (первый экран), иначе по мере показа.
 */
export function picture(id, { alt = '', format = 'plate', cls = '', eager = false, settle = false } = {}) {
  const p = paint(id);
  if (!p) return engraving(id, { alt: alt || 'Гравюра', format, cls, settle });
  const fig = document.createElement('figure');
  fig.className = `mk-engraving mk-engraving--${format} mk-paint ${cls}`.trim();
  fig.dataset.paint = p.key;
  fig.append(paintImg(p, { eager }));
  return fig;
}
/** Гравюра, уже стоящая на странице (её поставил лист Вести или окно дизайн-системы), меняется на картину, если та есть. */
function upgrade(fig) {
  if (fig.classList.contains('mk-paint') || /mk-engraving--(tail|frontis|vignette|cartouche)/.test(fig.className)) return;
  const im = fig.querySelector('img'); if (!im) return;
  const m = /Engravings\/([\w-]+)\.svg/.exec(im.getAttribute('src') || ''); if (!m) return;
  const p = paint(m[1]); if (!p) return;
  for (const x of [...fig.querySelectorAll(':scope > img')]) x.remove();
  fig.classList.remove('is-settling'); fig.classList.add('mk-paint'); fig.dataset.paint = p.key;
  fig.removeAttribute('role'); fig.removeAttribute('aria-label');
  fig.prepend(paintImg(p, { eager: true }));
}
function upgradeAll(root) {
  if (!PAINT.size || !root.querySelectorAll) return;
  if (root.matches && root.matches('.mk-engraving')) upgrade(root);
  for (const f of root.querySelectorAll('.mk-engraving:not(.mk-paint)')) upgrade(f);
}

// ── Картина в шапке листа: полоса с заголовком поверх, сворачивается при прокрутке ───────────────────────────
// По виду листа и вкладке — список подходящих ключей; берётся первая картина, что есть. Нет ни одной — шапка прежняя.
const SHEET_ART = {
  'realm/works': ['pl-build'], 'realm/treasury': ['pl-market', 'pl-harvest'], 'realm/vassals': ['pl-fyrd', 'pl-867-14-fyrd-home', 'pl-harvest'], realm: ['pl-harvest'],
  'court/family': ['pl-867-07-feast', 'pl-867-05-witan'], court: ['pl-867-05-witan'],
  armies: ['pl-camp', 'pl-867-02-shieldwall'], army: ['pl-camp', 'pl-867-02-shieldwall'], siege: ['pl-867-03-breach', 'pl-867-04-york'],
  'county/armies': ['pl-camp', 'pl-867-02-shieldwall'], county: ['pl-burh', 'pl-market', 'pl-harvest'], holding: ['pl-burh', 'pl-build'],
  chronicle: ['pl-867-06-scriptorium', 'pl-brothers', 'pl-867-05-witan'], settings: ['pl-marsh', 'pl-brothers', 'pl-867-01-longships'],
  character: ['pl-867-05-witan'],
};
let sheetArtKey = null;
function syncSheetArt() {
  const sheet = document.querySelector('#sheet'); if (!sheet) return;
  const kind = sheet.dataset.kind || '';
  const tab = (sheet.querySelector('#sheet-tabs .tab.is-on') || { dataset: {} }).dataset.tab || '';
  const own = kind === 'chapters' ? (sheet.querySelector('#sheet-body [data-plate]') || { dataset: {} }).dataset.plate : null;
  const p = sheet.hidden ? null : paintAny(own ? [own] : [], SHEET_ART[kind + '/' + tab] || [], SHEET_ART[kind] || []);
  const key = p ? p.key : '';
  if (key === sheetArtKey && (!key || sheet.querySelector(':scope > .sheet__art'))) return;
  sheetArtKey = key;
  const old = sheet.querySelector(':scope > .sheet__art');
  if (old) old.remove();
  sheet.classList.toggle('has-art', !!p);
  if (!p) return;
  const fig = document.createElement('figure');
  fig.className = 'sheet__art mk-paint'; fig.dataset.paint = p.key;
  fig.append(paintImg(p, { eager: true }));
  sheet.prepend(fig);
}
function watchPage() {
  const sheet = document.querySelector('#sheet');
  if (sheet && typeof MutationObserver === 'function') {
    const mo = new MutationObserver(syncSheetArt);
    mo.observe(sheet, { attributes: true, attributeFilter: ['data-kind', 'hidden'] });
    const tabs = sheet.querySelector('#sheet-tabs'), body = sheet.querySelector('#sheet-body');
    if (tabs) mo.observe(tabs, { childList: true });
    // шапка сворачивается, как только лист прокручен, и раскрывается у самого верха
    if (body) body.addEventListener('scroll', () => { const on = body.scrollTop > (sheet.classList.contains('is-scrolled') ? 0 : 28); if (on !== sheet.classList.contains('is-scrolled')) sheet.classList.toggle('is-scrolled', on); }, { passive: true });
    if (body) new MutationObserver(() => { if (sheet.dataset.kind === 'chapters') syncSheetArt(); if (!body.scrollTop) sheet.classList.remove('is-scrolled'); }).observe(body, { childList: true });
  }
  if (typeof MutationObserver === 'function') {
    new MutationObserver((list) => { if (!PAINT.size) return; for (const m of list) for (const n of m.addedNodes) if (n.nodeType === 1) upgradeAll(n); })
      .observe(document.body, { childList: true, subtree: true });
  }
  // заставка: картина во весь экран; не загрузилась — остаётся сцена, нарисованная кодом
  const start = document.querySelector('#start'), sp = document.querySelector('#start-paint');
  if (start && sp) {
    const ok = () => start.classList.add('has-paint'), bad = () => { start.classList.add('no-paint'); sp.remove(); };
    if (sp.complete) (sp.naturalWidth ? ok : bad)(); else { sp.addEventListener('load', ok, { once: true }); sp.addEventListener('error', bad, { once: true }); }
  }
}
if (typeof document !== 'undefined') { if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', watchPage, { once: true }); else watchPage(); }

/** Значки последствий Вести (EffectBadge.Icon) → значок дизайн-системы. */
export const BADGE_ICON = {
  gold: 'gold', prestige: 'prestige', piety: 'piety', opinion: 'emblem-people', county: 'target-county', garrison: 'emblem-martial',
  health: 'emblem-omen', marriage: 'emblem-legacy', war: 'war', peace: 'seal', edge: 'emblem-martial', army: 'war', siege: 'emblem-martial', other: 'quill',
};
