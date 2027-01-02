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
  const pic = facePaint(ch);
  if (pic) return paintedFace(pic, ch, px, emotion, { frame });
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

// ── Живописный портрет ───────────────────────────────────────────────────────────────────────────────────────
// Картина человека — ключ p-<id содержания>, точки и подчёркивания заменены дефисами: ch.aethelred_i → p-ch-aethelred-i.
// Картины пишут взрослых: у ребёнка до 14 лет — своя (p-…-child) или рисованное лицо. Нет картины — рисованное лицо.
// Смерть, недуг и чувство у картины видны не чертами лица, а знаком: чёрная лента с крестом, склянка, печатка чувства.
const faceKey = (key) => 'p-' + String(key || '').replace(/[._]+/g, '-');
/** Картина лица или null: ch — { key | portrait, age }. */
export function facePaint(ch) {
  const id = ch && (ch.key || ch.portrait); if (!id || !PAINT.size) return null;
  const k = faceKey(id);
  if (ch.age != null && ch.age < 14) return ch.alive === false ? null : paint(k + '-child');
  return paint(k) || paint('p-' + String(id).replace(/\./g, '-'));
}
const S2 = 'fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"';
const FACE_MARK = { // чувство → [слово, рисунок 24×24, тон]
  joy: ['радость', `<g ${S2}><circle cx="12" cy="12" r="4.4"/><path d="M12 3v2.4M12 18.6V21M3 12h2.4M18.6 12H21M5.6 5.6l1.7 1.7M16.7 16.7l1.7 1.7M18.4 5.6l-1.7 1.7M7.3 16.7l-1.7 1.7"/></g>`, 'good'],
  sorrow: ['печаль', '<path fill="currentColor" d="M12 3.5c3.4 4.6 5.4 7.6 5.4 10.6a5.4 5.4 0 0 1-10.8 0c0-3 2-6 5.4-10.6z"/>', 'cold'],
  anger: ['гнев', '<path fill="currentColor" d="M12.6 2.8c.5 3.2 4.9 5.4 4.9 10.6a5.5 5.5 0 0 1-11 .2c0-2.6 1.4-4 2.5-5.6.3 1.4.9 2 1.7 2.4-.3-2.9.3-5.4 1.9-7.6z"/>', 'bad'],
  fear: ['страх', `<path ${S2} d="M3 12c2.6-4.2 5.6-6.3 9-6.3s6.4 2.1 9 6.3c-2.6 4.2-5.6 6.3-9 6.3S5.6 16.2 3 12z"/><circle cx="12" cy="12" r="2.6" fill="currentColor"/>`, 'warn'],
  pain: ['недуг', `<path ${S2} d="M9.5 3.5h5M10.5 3.5v5L6 17.6a2 2 0 0 0 1.8 2.9h8.4a2 2 0 0 0 1.8-2.9L13.5 8.5v-5"/><path fill="currentColor" d="M8.3 15h7.4l1.3 2.8c.3.7-.1 1.2-.8 1.2H7.8c-.7 0-1.1-.5-.8-1.2z"/>`, 'warn'],
  grief: ['скорбь', `<path ${S2} d="M12 3.5v17M7 8.5h10"/>`, 'dark'],
};
FACE_MARK.ill = FACE_MARK.pain; FACE_MARK.dead = ['умер', FACE_MARK.grief[1], 'dark'];
function paintedFace(p, ch, px, emotion, { frame } = {}) {
  const dead = ch.alive === false, ill = ch.ill || ch.ailment || emotion === 'pain' || emotion === 'ill';
  const mk = dead ? 'dead' : ill ? 'pain' : FACE_MARK[emotion] ? emotion : '';
  const [word, icon, tone] = mk ? FACE_MARK[mk] : ['', '', ''];
  const mourn = dead || emotion === 'grief';
  const cls = ['pface', frame === false ? 'pface--bare' : 'pface--framed', px <= 56 ? 'pface--s' : '', mourn ? 'is-mourn' : '', ill && !dead ? 'is-ill' : ''].filter(Boolean).join(' ');
  const said = [ch.name, word].filter(Boolean).join(', ') || p.alt;
  // свой тег, а не span: правила мест (.wme span, .lcard span…) написаны для подписей и картину не заденут
  return `<mk-face class="${cls}" style="--px:${px}px"><img class="pface__img" src="${escA(p.url)}" alt="${escA(said)}" width="${p.w}" height="${p.h}" decoding="async" draggable="false" style="object-position:${p.focus};transform-origin:${p.focus}">${mourn ? '<i class="pface__band" aria-hidden="true"></i>' : ''}${mk && px >= 30 ? `<i class="pface__mark pface__mark--${tone}" aria-hidden="true"><svg viewBox="0 0 24 24">${icon}</svg></i>` : ''}</mk-face>`;
}
const escA = (t) => String(t == null ? '' : t).replace(/[&"<>]/g, (c) => ({ '&': '&amp;', '"': '&quot;', '<': '&lt;', '>': '&gt;' }[c]));
/** Для холста карты: картина лица, обрезанная вокруг точки внимания до кадра 4:5, — data URL; нет картины — null. */
export function faceForCanvas(ch, done) {
  const p = facePaint(ch); if (!p) return false;
  const im = new Image(); im.decoding = 'async';
  im.onload = () => {
    const c = document.createElement('canvas'); c.width = 112; c.height = 140;
    const [fx, fy] = p.focus.split(' ').map((x) => parseFloat(x) / 100), w = im.naturalWidth, h = im.naturalHeight, k = Math.min(w / 112, h / 140) / 1.25, sw = 112 * k, sh = 140 * k;
    c.getContext('2d').drawImage(im, Math.max(0, Math.min(w - sw, w * fx - sw / 2)), Math.max(0, Math.min(h - sh, h * fy - sh * 0.42)), sw, sh, 0, 0, 112, 140);
    done(c.toDataURL('image/webp', 0.9));
  };
  im.src = p.url;
  return true;
}

/** Медальон: <span class="pmed">svg или картина</span> */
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
// ── Постройки: картина b-<вид> из списка, а нет её — значок кодом на эмалевой плашке ─────────────────────────
// Номер линии стройки (хост) → вид (имена линий — как в balance/construction.yaml), слово и рисунок 24×24.
const LINES = [
  ['market', ['b-trade'], 'M4 10h16M5.5 10v9.5M18.5 10v9.5M4 10l2-5h12l2 5c0 1.5-1.3 2.3-2.7 2.3S14.7 11.5 14.7 10c0 1.5-1.3 2.3-2.7 2.3S9.3 11.5 9.3 10c0 1.5-1.3 2.3-2.7 2.3S4 11.5 4 10zM8 16.5h8'],
  ['craft', ['b-craft-quarter', 'b-workshop', 'b-workshops', 'b-smithy'], 'M3.5 9.5H14c3 0 5-1 6.5-2.5v4c-2 .7-3.5 2-4 4.5h-7C9 13 7 11.5 3.5 11zM10.5 15.5v2.5h5v-2.5M8 20.5h10M8 6.5h5'],
  ['farms', ['b-fields', 'b-field', 'b-farm', 'b-mill'], 'M12 21V8M12 8c-2-1.5-2-3.5 0-5.5 2 2 2 4 0 5.5zM12 13c-3 .3-4.5-1.2-4.7-4 2.7 0 4.5 1.2 4.7 4zM12 13c3 .3 4.5-1.2 4.7-4-2.7 0-4.5 1.2-4.7 4zM12 18c-3 .3-4.5-1.2-4.7-4 2.7 0 4.5 1.2 4.7 4zM12 18c3 .3 4.5-1.2 4.7-4-2.7 0-4.5 1.2-4.7 4z'],
  ['church', ['b-minster'], 'M12 2.5v5M10 4.5h4M12 7.5l-4 4v9h8v-9zM8 14.5l-4 2v4h4M16 14.5l4 2v4h-4M10.5 20.5v-4a1.5 1.5 0 0 1 3 0v4'],
  ['roads', ['b-road', 'b-bridge'], 'M2.5 14.5c5-5.5 14-5.5 19 0M2.5 14.5V19M21.5 14.5V19M7 11.5V19M12 10.5V19M17 11.5V19M2.5 8.5C8 3.5 16 3.5 21.5 8.5M7 6.5v5M12 5v5.5M17 6.5v5'],
  ['harbor', ['b-harbour', 'b-port', 'b-wharf'], 'M3 14.5h18c-.8 3-2.5 4.5-5 4.5H8c-2.5 0-4.2-1.5-5-4.5zM12 14.5V3.5M12 4.5c3.5 1 5.5 3.5 6 7.5h-6M12 6c-2.5 1-4 3-4.5 6H12M2 21.5c1.7-1 3.3-1 5 0s3.3 1 5 0 3.3-1 5 0 3.3 1 5 0'],
  ['walls', ['b-palisade', 'b-burh'], 'M4 20.5V8l2-3 2 3v12.5zM8 20.5V8l2-3 2 3v12.5zM12 20.5V8l2-3 2 3v12.5zM16 20.5V8l2-3 2 3v12.5zM3 12h18M3 17h18'],
  ['barracks', ['b-hall', 'b-household'], 'M2.5 12L12 4.5l9.5 7.5M5 10.5v10h14v-10M10 20.5v-5h4v5M12 4.5V2M9 11.5h6'],
  ['stables', ['b-stable', 'b-horses'], 'M7 20.5c0-5 1-7 3-8.5L6.5 14 4 12l4.5-6.5L9.5 3l2 2.5c5 .5 7.5 5 7.5 15M11.5 9.5h.1M15 9c1 1.5 1.5 3 1.5 5'],
  ['archery', ['b-archery-range', 'b-range'], 'M7 3c7 3 10 6 10 9s-3 6-10 9M7 3v18M3 12h18M18 9.5l3 2.5-3 2.5M3 10l2 2-2 2'],
  ['school', ['b-scriptorium'], 'M12 7c-2-1.7-5-2-9-1.5V18c4-.5 7-.2 9 1.5 2-1.7 5-2 9-1.5V5.5C17 5 14 5.3 12 7zM12 7v12.5M6 9.5c1.5 0 2.7.2 3.7.7M6 13c1.5 0 2.7.2 3.7.7M18 9.5c-1.5 0-2.7.2-3.7.7M18 13c-1.5 0-2.7.2-3.7.7'],
  ['town-walls', ['b-walls', 'b-burh'], 'M3.5 20.5V6.5h3v2.5h3V6.5h5v2.5h3V6.5h3v14zM9.5 20.5V16a2.5 2.5 0 0 1 5 0v4.5M3.5 12.5h17'],
  ['mint', ['b-coin'], 'M12 3.5a6 6 0 1 0 0 12 6 6 0 0 0 0-12zM12 6.5v6M9.5 9.5h5M5 18.5c2 1.5 4.3 2.2 7 2.2s5-.7 7-2.2M5 15.5v3M19 15.5v3'],
];
// Род поселения: картина из тех, что уже есть (торг, скрипторий, бург), пока своей (b-town…) нет
const PLACE = { town: ['b-town', 'pl-market'], temple: ['b-temple', 'pl-brothers', 'pl-867-06-scriptorium'], castle: ['b-castle', 'pl-burh'], hillfort: ['b-hillfort', 'pl-burh'], camp: ['b-camp', 'pl-camp'] };
/** Плашка с картиной по первому ключу, что есть в списке; нет ни одной — пустая строка. size: '' | 'l'. */
export function thumb(keys, cls = '') {
  const p = paintAny(keys);
  return p ? `<span class="bart bart--paint ${cls}" aria-hidden="true"><img src="${escA(p.url)}" alt="" loading="lazy" decoding="async" style="object-position:${p.focus}"></span>` : '';
}
/** Картина или значок постройки по номеру её линии; рядом всегда стоит название, поэтому для чтеца скрыта. */
export function buildArt(line, cls = '') {
  const L = LINES[Number(line)];
  if (L) { const t = thumb(['b-' + L[0], ...L[1]], cls); if (t) return t; }
  return `<span class="bart bart--icon ${cls}" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="${L ? L[2] : 'M4 20.5h16M6 20.5V10l6-5 6 5v10.5'}"/></svg></span>`;
}
export const placeArt = (kind, cls = '') => thumb(PLACE[String(kind || '').toLowerCase()] || PLACE.town, cls);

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
