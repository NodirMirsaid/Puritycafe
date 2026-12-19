// Портреты (PortraitGen, map/portraits) и гравюры (ui/engravings) для листов и окон игры.
// Только отображение: ДНК исторических лиц — из состава пакета (CAST), рождённых в игре — из их id и родителей.
import { resolveCast, render, dnaFromId, inheritDNA } from '../../design-system/components/PortraitGen/portrait.js';
import { CAST } from '../../design-system/components/PortraitGen/cast-bi867.js';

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
  for (const [re, id, alt] of PLATES) if (re.test(s)) return { id, alt };
  return { id: 'pl-867-05-witan', alt: 'Гравюра: король и уитан' };
}

/** Значки последствий Вести (EffectBadge.Icon) → значок дизайн-системы. */
export const BADGE_ICON = {
  gold: 'gold', prestige: 'prestige', piety: 'piety', opinion: 'emblem-people', county: 'target-county', garrison: 'emblem-martial',
  health: 'emblem-omen', marriage: 'emblem-legacy', war: 'war', peace: 'seal', edge: 'emblem-martial', army: 'war', siege: 'emblem-martial', other: 'quill',
};
