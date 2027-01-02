// Картины для войны: лица карт боя, карт отрядов, фоны сторон и отчёта. Список картин — art/paint/manifest.json: новая
// картина в папке подхватывается сама; нет картины — старая гравюра (design-system/assets/Engravings), нет и её — цвет.
// Картины не грузятся заранее: браузер берёт файл, когда карта с ним появилась на экране.
const DIR = 'art/paint/', ENG = '../design-system/assets/Engravings/';
const have = new Map(); // ключ → запись манифеста
let loaded = false;
export const paintReady = (typeof fetch === 'undefined' ? Promise.resolve() : fetch(DIR + 'manifest.json').then((r) => (r.ok ? r.json() : null)).then((m) => {
  for (const it of (m && m.items) || []) if (it && it.key && it.file) have.set(it.key, it);
}).catch(() => {})).then(() => { loaded = true; });
export const paintIs = (key) => have.has(key);

// Чего нет среди картин — чем заменить: сначала другой картиной, затем гравюрой
const SWAP = {
  'pl-burh': ['pl-867-04-york'], 'pl-867-03-breach': ['pl-867-04-york'], 'pl-camp': ['pl-867-04-york'], 'pl-marsh': ['pl-867-01-longships'],
  'u-welsh': ['u-spear'], 'u-dane-hird': ['u-heavy', 'pl-867-02-shieldwall'], 'u-dane-crew': ['pl-867-01-longships'],
};
const ENGR = { 'pl-867-01-longships': 1, 'pl-867-02-shieldwall': 1, 'pl-867-03-breach': 1, 'pl-867-04-york': 1, 'pl-867-05-witan': 1, 'pl-867-14-fyrd-home': 1 };
export function paintUrl(key) {
  for (const k of [key, ...(SWAP[key] || [])]) if (have.has(k)) return DIR + have.get(k).file;
  if (!loaded) return '';
  const e = ENGR[key] ? key : (SWAP[key] || []).find((k) => ENGR[k]) || 'pl-867-02-shieldwall';
  return ENG + e + '.svg';
}
/** Строка style для полотна: [ключ, точка «x% y%», приближение в % ширины]. */
export function artStyle([key, pos, zoom] = []) {
  const u = key && paintUrl(key);
  if (!u) return '';
  const it = have.get(key);
  return ` style="background-image:url('${u}');background-position:${pos || (it && it.focus) || '50% 50%'}${zoom ? `;background-size:${zoom}%` : ''}"`;
}

// Вид отряда → картина (u.* — виды карт из contract.js)
const KIND_ART = {
  'u.hired': ['u-heavy', '44% 12%', 170], 'u.thegns': ['u-heavy', '92% 26%', 190], 'u.fyrd': ['u-spear', '30% 24%', 135], 'u.landfyrd': ['u-levy', '40% 16%', 140],
  'u.church': ['pl-867-05-witan', '92% 50%', 250], 'u.town': ['u-levy', '92% 40%', 180], 'u.bow': ['u-archers', '20% 12%', 130], 'u.n_bow': ['u-archers', '70% 30%', 170],
  'u.retinue': ['u-dane-hird', '44% 16%', 150], 'u.crew': ['u-dane-crew', '50% 18%', 135], 'u.band': ['u-dane-crew', '92% 46%', 200], 'u.settlers': ['u-levy', '10% 46%', 190],
  'u.teulu': ['u-welsh', '48% 8%', 150], 'u.celt_levy': ['u-welsh', '78% 62%', 180], 'u.horse': ['u-horse', '60% 10%', 140], 'u.knights': ['u-knights', '52% 14%', 140], 'u.engines': ['u-siege', '60% 50%', 125],
};
// Своя картина, нарисованная под карту или отряд (ключ «c-<карта>», «u-<вид>»), главнее куска общей: пришла в манифест — встала сама
const own = (key, base) => (have.has(key) && !(base && base[0] === key) ? [key] : null);
export const kindArt = (kind) => own('u-' + String(kind).replace(/^u\./, '').replace(/_/g, '-'), KIND_ART[kind]) || KIND_ART[kind] || ['u-spear', '30% 24%', 135];
export function kindByName(name = '') {
  const n = name.toLowerCase();
  for (const [re, k] of [[/двор/, 'u.hired'], [/тэн|тяж[её]лая пех/, 'u.thegns'], [/фирд|копей/, 'u.fyrd'], [/епископ|церк|аббат/, 'u.church'], [/стрел/, 'u.n_bow'], [/лучник/, 'u.bow'], [/корабел/, 'u.crew'], [/валли|телу/, 'u.teulu'], [/дружин/, 'u.retinue'], [/ватаг/, 'u.band'], [/горож/, 'u.town'], [/рыцар|тяж[её]лые всад/, 'u.knights'], [/всадник|конн/, 'u.horse'], [/машин|осадн/, 'u.engines'], [/ополч|край/, 'u.landfyrd']]) if (re.test(n)) return k;
  return null;
}

// Карта боя → картина: у каждой карты свой кусок
const CARD_ART = {
  hold_line: ['u-spear', '14% 46%', 175], shield_wall: ['u-spear', '66% 52%', 150], slope: ['pl-867-02-shieldwall', '50% 20%', 170], arrow_rain: ['u-archers', '24% 10%', 125],
  feigned_flight: ['u-horse', '6% 40%', 190], run_down: ['u-horse', '60% 14%', 130], rally: ['start', '12% 27%', 210], base_push: ['pl-867-02-shieldwall', '88% 54%', 200],
  base_flank: ['pl-867-01-longships', '30% 64%', 170], uphill: ['pl-867-02-shieldwall', '10% 48%', 190], two_divisions: ['pl-867-02-shieldwall', '50% 46%', 104], sortie: ['pl-867-04-york', '66% 54%', 260],
  hold_field: ['pl-867-02-shieldwall', '14% 14%', 210], lid_charge: ['u-heavy', '40% 14%', 135], royal_banner: ['pl-867-02-shieldwall', '8% 14%', 260], await_mass: ['pl-867-05-witan', '88% 50%', 260],
  forage_catch: ['u-levy', '40% 14%', 140], blessing: ['pl-867-05-witan', '88% 46%', 230], champion: ['u-dane-hird', '44% 16%', 130], horse_charge: ['u-knights', '52% 16%', 125],
  rampart: ['pl-burh', '50% 46%', 170], crews_landing: ['u-dane-crew', '50% 16%', 120], fen_ambush: ['pl-marsh', '20% 70%', 180], ambush: ['u-archers', '92% 40%', 190],
  dawn_sortie: ['pl-867-04-york', '86% 26%', 200], fen_refuge: ['pl-marsh', '70% 60%', 170], to_ships: ['pl-867-01-longships', '10% 22%', 170], night_slip: ['pl-camp', '20% 20%', 170],
};
const STANCE_ART = { push: ['u-heavy', '40% 14%', 135], wall: ['u-spear', '66% 52%', 150], flank: ['u-horse', '60% 14%', 130] };
export const cardArt = (id, stance) => own('c-' + String(id).replace(/_/g, '-'), CARD_ART[id]) || CARD_ART[id] || STANCE_ART[stance] || ['pl-867-02-shieldwall', '50% 46%', 104];

/** Фон стороны боя: по преобладающим отрядам — даны, валлийцы или саксы. */
export function sideArt(units, mine) {
  const ks = (units || []).map((u) => u.kind);
  if (ks.some((k) => k === 'u.teulu' || k === 'u.celt_levy')) return ['u-welsh', '50% 24%', 100];
  if (ks.some((k) => k === 'u.retinue' || k === 'u.crew' || k === 'u.band')) return ['u-dane-hird', '60% 12%', 105];
  return mine ? ['pl-867-02-shieldwall', '0% 22%', 150] : ['u-heavy', '50% 14%', 105];
}
