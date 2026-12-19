// Контракт SIM ↔ WEB (19 §10): всё, что WEB знает о войне, проходит через этот файл.
// Хост отдаёт либо поля контракта (ступени С0–С2), либо нынешние данные (rel, men, loc, owner, state, path; бой фазами
// с картами −2…+4). Здесь ответ хоста приводится к форме контракта: недостающее выводится, чего не вывести — null.
// Интеграция с симуляцией трогает только этот файл. Ничего не пишет в мир.

export const REL = {
  mine: { ru: 'Моё', fill: '#2E5FA8', edge: '#E0B12E', edgeW: 3, shape: 'shield', mark: '' },
  ally: { ru: 'Союз', fill: '#2F7D4F', edge: '#F4ECD8', edgeW: 2, shape: 'flag', mark: '' },
  enemy: { ru: 'Враг', fill: '#A3201B', edge: '#1E1612', edgeW: 3, shape: 'swallow', mark: '⚔' },
  threat: { ru: 'Угроза', fill: '#C8561E', edge: '#1E1612', edgeW: 2, shape: 'swallow', mark: '!', dashed: true },
  neutral: { ru: 'Чужое', fill: '#7C7468', edge: '#3B2A1C', edgeW: 1, shape: 'pennant', mark: '' },
};
export const ROUNDS_RU = ['Сшибка', 'Сеча', 'Перелом'];
export const STANCE = {
  push: { ru: 'Натиск', color: '#A8321F', beats: 'flank' },
  wall: { ru: 'Стена', color: '#2E5FA8', beats: 'push' },
  flank: { ru: 'Обход', color: '#2F7D4F', beats: 'wall' },
};
// Полоса вида карты отряда (§12 Э3): двор золото, тэны серебро, фирд бурый, весь край серый, епископ пурпур,
// горожане охра, лучники зелень, дружина сажа, корабельные тёмная синь.
export const KIND = {
  'u.hired': { short: 'двор', band: '#C99A2E', ink: '#2B1E10', cls: 'heavy_infantry' },
  'u.thegns': { short: 'тэны', band: '#A9ADB3', ink: '#1E2024', cls: 'heavy_infantry' },
  'u.fyrd': { short: 'фирд', band: '#7A5634', ink: '#F4ECD8', cls: 'spearmen' },
  'u.landfyrd': { short: 'край', band: '#8E8A82', ink: '#1E1A16', cls: 'levy' },
  'u.church': { short: 'церковь', band: '#6E3F7A', ink: '#F4ECD8', cls: 'spearmen' },
  'u.town': { short: 'город', band: '#B9852F', ink: '#1E1A16', cls: 'spearmen' },
  'u.bow': { short: 'лучники', band: '#4E7A3A', ink: '#F4ECD8', cls: 'archers' },
  'u.retinue': { short: 'дружина', band: '#2F2A26', ink: '#F4ECD8', cls: 'heavy_infantry' },
  'u.crew': { short: 'корабл.', band: '#24395A', ink: '#F4ECD8', cls: 'spearmen' },
  'u.n_bow': { short: 'стрелки', band: '#3E5B33', ink: '#F4ECD8', cls: 'archers' },
  'u.band': { short: 'ватага', band: '#5A4A3A', ink: '#F4ECD8', cls: 'spearmen' },
  'u.settlers': { short: 'поселенцы', band: '#8A7A55', ink: '#1E1A16', cls: 'levy' },
  'u.teulu': { short: 'дружина', band: '#3F6B4A', ink: '#F4ECD8', cls: 'heavy_infantry' },
  'u.celt_levy': { short: 'ополч.', band: '#7E8A6A', ink: '#1E1A16', cls: 'levy' },
  'u.horse': { short: 'конные', band: '#6B4E2E', ink: '#F4ECD8', cls: 'light_cavalry' },
  'u.knights': { short: 'рыцари', band: '#4A4F5A', ink: '#F4ECD8', cls: 'heavy_cavalry' },
  'u.engines': { short: 'машины', band: '#5C5246', ink: '#F4ECD8', cls: 'siege_engines' },
};
// Значок стяга и вид карты от хоста: «hired» (Pip без «u.»), «u.hired» или прежний класс войска (войско без карт).
const PIP_CLASS = { levy: 'u.landfyrd', spearmen: 'u.fyrd', heavy_infantry: 'u.thegns', archers: 'u.bow', light_cavalry: 'u.horse', heavy_cavalry: 'u.knights', siege_engines: 'u.engines' };
export const kindKey = (k) => (!k ? k : KIND[k] ? k : KIND['u.' + k] ? 'u.' + k : PIP_CLASS[k] || k);
// Прежние 7 классов (ступень С0) → временные виды карт для значков стяга.
const CLASS_KIND = { levy: 'u.landfyrd', spearmen: 'u.fyrd', heavyInfantry: 'u.thegns', archers: 'u.bow', lightCavalry: 'u.crew', heavyCavalry: 'u.retinue', siegeEngines: 'u.town' };
const CLASS_RU = { levy: 'Ополчение', spearmen: 'Копейщики', heavyInfantry: 'Тяжёлая пехота', archers: 'Лучники', lightCavalry: 'Лёгкие всадники', heavyCavalry: 'Тяжёлые всадники', siegeEngines: 'Осадные машины' };
const STATE_ICON = { Idle: 'idle', Marching: 'march', Mustering: 'muster', Sieging: 'siege', Fighting: 'battle', Retreating: 'broken' };
export const ICON_GLYPH = { idle: '', march: '➝', muster: '⧗', siege: '♜', battle: '⚔', camp: '☾', boat: '⛵', broken: '↯' };

const NB = '\u202f'; // узкий неразрывный пробел в тысячах (дизайн-система: «1 240»)
export const numRu = (n) => (n == null || !Number.isFinite(Number(n)) ? '?' : Math.round(Number(n)).toString().replace(/\B(?=(\d{3})+(?!\d))/g, NB));
export const thousands = (n) => (n == null ? '?' : n >= 1000 ? (Math.round(n / 100) / 10).toString().replace('.', ',') + ' т.' : String(Math.round(n)));
const round500 = (n) => Math.max(500, Math.round(n / 500) * 500);
const daysRu = (d) => numRu(d) + ' дн.';

// ── Ступень данных хоста: 0 — нынешние, 1 — поля С0 карты, 2 — колода и кости ──────────────────────
export function levelOf(st) {
  const m = st && st.map;
  if (!m) return 0;
  const a = (m.armies || [])[0];
  if (m.battles !== undefined || m.me !== undefined || (a && a.label !== undefined)) return 1;
  return 0;
}

// Соседи по суше (S.static.counties[].adj): переходы и дни пути.
export function graphOf(stat) {
  if (stat && stat.__graph) return stat.__graph;
  const g = new Map();
  for (const c of (stat && stat.counties) || []) g.set(c.id, (c.adj || []).map((x) => ({ to: x.to, sea: !!x.sea, river: !!x.river, days: Number(x.days) || 1 })));
  if (stat) Object.defineProperty(stat, '__graph', { value: g, enumerable: false });
  return g;
}
// Переходы (число шагов) от множества графств по суше; предел — maxHops.
export function hops(stat, from, maxHops = 6) {
  const g = graphOf(stat);
  const d = new Map();
  const q = [];
  for (const f of from) if (f && !d.has(f)) { d.set(f, 0); q.push(f); }
  while (q.length) {
    const c = q.shift(); const k = d.get(c);
    if (k >= maxHops) continue;
    for (const e of g.get(c) || []) if (!e.sea && !d.has(e.to)) { d.set(e.to, k + 1); q.push(e.to); }
  }
  return d;
}
// Дни пути (Дейкстра по суше) от графства: для тонировки достижимых графств в режиме похода.
export function travelDays(stat, from, maxDays = 40) {
  const g = graphOf(stat);
  const d = new Map([[from, 0]]);
  const open = [[0, from]];
  while (open.length) {
    open.sort((a, b) => a[0] - b[0]);
    const [k, c] = open.shift();
    if (k > d.get(c) || k > maxDays) continue;
    for (const e of g.get(c) || []) {
      if (e.sea) continue;
      const nk = k + e.days;
      if (nk <= maxDays && nk < (d.has(e.to) ? d.get(e.to) : Infinity)) { d.set(e.to, nk); open.push([nk, e.to]); }
    }
  }
  return d;
}

// ── 10.1 map ──────────────────────────────────────────────────────────────────
/**
 * Привести карту войны к контракту. ctx: { stat (S.static), names (id → имя графства), ruler (ответ query character игрока),
 * keys (Map packed id → ch.* ключ портрета) }. Возвращает { level, me, heir, pins, armies, battles, myCounties, capital }.
 */
export function normMap(st, ctx = {}) {
  const m = (st && st.map) || {};
  const level = levelOf(st);
  const cname = (id) => (ctx.names && ctx.names[id]) || id || '';
  const myCounties = new Set((m.counties || []).filter((c) => c.mine).map((c) => c.id));
  const domain = (m.counties || []).filter((c) => c.domain).map((c) => c.id);
  const capital = (ctx.capital && myCounties.has(ctx.capital)) ? ctx.capital : domain.includes('cty.winchester') ? 'cty.winchester' : domain[0] || [...myCounties][0] || null;
  const threatArmies = new Map((st && st.threats || []).map((t) => [t.army, t]));
  const player = st && st.player;
  const ruler = ctx.ruler || null;
  const heirId = ruler && ruler.heir && ruler.heir.id;
  const keys = ctx.keys || new Map();
  if (ruler && ruler.id && ruler.key) keys.set(ruler.id, ruler.key);

  const armies = (m.armies || []).map((a) => (a.label !== undefined && a.vis ? fillArmy(a, cname) : deriveArmy(a, { player, heirId, threatArmies, keys, cname, ruler })));
  // Удалённость чужих от моей земли — для режима войны и пульса «враг в 1 переходе»
  const near = hops(ctx.stat, [...myCounties], 4);
  for (const a of armies) {
    if (a.rel === 'enemy' || a.rel === 'threat') { a.hopsToMe = near.has(a.loc) ? near.get(a.loc) : 99; a.near = a.hopsToMe <= 1; }
    else { a.hopsToMe = null; a.near = false; }
  }

  // me / heir / pins
  let me = m.me || null, heir = m.heir || null, pins = m.pins || null;
  if (!me && player) {
    me = { char: player, name: (st.hud && st.hud.name) || (ruler && ruler.name) || '', county: capital, army: null, derived: true };
    const withMe = armies.find((a) => a.lead && a.lead.ruler && a.rel === 'mine' && a.withRuler);
    if (withMe) { me.army = withMe.id; me.county = withMe.loc; }
  }
  if (!heir && ruler && ruler.heir && ruler.heir.id) heir = { char: ruler.heir.id, name: ruler.heir.name, county: me ? me.county : capital, army: null, derived: true };
  if (!pins) {
    pins = [];
    if (me && !me.army && me.county) pins.push({ char: me.char, name: me.name, kind: 'ruler', county: me.county, text: 'при дворе · ' + cname(me.county), key: ruler && ruler.key, derived: true });
    if (heir && !heir.army && heir.county) pins.push({ char: heir.char, name: heir.name, kind: 'heir', county: heir.county, text: 'наследник · ' + cname(heir.county), derived: true });
  } else for (const p of pins) if (!p.key && keys.has(p.char)) p.key = keys.get(p.char);

  // battles: печати
  let battles = m.battles || null;
  if (!battles) battles = deriveBattles(armies);
  return { level, me, heir, pins, armies, battles, myCounties, capital };
}

function fillArmy(a, cname) {
  // Поля С0 есть — только доводим мелочи (подпись, значок состояния), не перетирая данных хоста.
  const o = { ...a };
  o.lead = a.lead || null;
  o.pips = (a.pips || []).map(kindKey);
  o.nobles = a.nobles || { n: 0, slots: 2 };
  if (!o.status) o.status = statusOf(a, cname);
  if (!o.menText) o.menText = a.vis === 'exact' ? numRu(a.men) : a.vis === 'seen' && a.men ? '≈' + NB + numRu(round500(a.men)) : '?';
  if (!o.label) o.label = (o.lead ? o.lead.name : a.ownerName || '?') + ' · ' + o.menText;
  if (o.orderCounty === undefined) o.orderCounty = (a.path && a.path.length ? a.path[a.path.length - 1] : null);
  if (o.orderTarget === undefined) o.orderTarget = null;
  return o;
}

function deriveArmy(a, { player, heirId, threatArmies, keys, cname }) {
  const th = threatArmies.get(a.id);
  let rel = a.rel || 'neutral';
  const landless = String(a.realm || '').startsWith('ch.');
  const host = landless && !a.raid && (a.men || 0) >= 1200;
  if (rel !== 'mine' && rel !== 'ally' && rel !== 'enemy' && (th || host)) rel = 'threat';
  const ruler = a.owner === player;
  const lead = { id: a.owner, name: a.ownerName || '?', nameGen: a.ownerName || '?', portrait: keys.get(a.owner) || null, ruler, heir: a.owner === heirId, co: null };
  const menText = numRu(a.men);
  const pips = a.raid ? ['u.band'] : host ? ['u.crew', 'u.retinue'] : a.state === 'Mustering' ? ['u.fyrd'] : ['u.fyrd', 'u.thegns'];
  const out = {
    id: a.id, owner: a.owner, ownerName: a.ownerName, realm: a.realm, rel, vis: 'exact', men: a.men, menText,
    label: (host ? (a.ownerName || 'Войско') : lead.name) + ' · ' + menText, lead,
    host, forage: false, raid: !!a.raid,
    nobles: { n: 0, slots: ruler ? 3 : 2 }, pips,
    state: a.state, stateText: a.stateText,
    loc: a.loc, next: a.next || null, t: a.t || 0,
    order: a.order || 'None', orderCounty: a.path && a.path.length ? a.path[a.path.length - 1] : null, orderTarget: null,
    path: a.path || null,
    mustering: a.state === 'Mustering' ? { ready: 0, total: a.men, readyIn: a.readyIn || 0, marchAt: 0.3 } : null,
    battle: null, siege: null, derived: true,
  };
  if (th) out.threatTarget = th.target;
  out.status = statusOf(out, cname);
  return out;
}

export function statusOf(a, cname = (x) => x) {
  const icon = a.state === 'Mustering' ? 'muster' : STATE_ICON[a.state] || 'idle';
  let days = null, text = a.stateText || '';
  if (icon === 'muster') { days = a.mustering ? a.mustering.readyIn : a.readyIn; text = 'сбор' + (days ? ', ' + daysRu(days) : ''); }
  else if (icon === 'march') { const to = a.orderCounty || (a.path && a.path[a.path.length - 1]); days = a.eta != null ? a.eta : a.path ? Math.max(1, (a.path.length - 1) * 4) : null; text = '➝ ' + cname(to) + (days ? ', ' + (a.eta != null ? '' : '≈ ') + daysRu(days) : ''); }
  else if (icon === 'idle') text = 'стоит · ' + cname(a.loc);
  else if (icon === 'siege') text = 'осада · ' + cname(a.loc);
  else if (icon === 'battle') text = 'в бою · ' + cname(a.loc);
  return { icon, days, text };
}

function deriveBattles(armies) {
  const by = new Map();
  for (const a of armies) if (a.state === 'Fighting') { if (!by.has(a.loc)) by.set(a.loc, []); by.get(a.loc).push(a); }
  const out = [];
  for (const [county, list] of by) {
    const ours = list.find((a) => a.rel === 'mine' || a.rel === 'ally');
    const theirs = list.find((a) => a !== ours && a.rel !== (ours && ours.rel));
    const att = ours || list[0], def = theirs || list.find((a) => a !== att) || null;
    out.push({ key: 'd' + county, id: null, county, phased: !!ours, mine: !!(ours && ours.rel === 'mine'), round: null, roundRu: 'Сеча',
      att: { army: att.id, label: att.lead ? att.lead.name : '', rel: att.rel }, def: def ? { army: def.id, label: def.lead ? def.lead.name : '', rel: def.rel } : null, derived: true });
  }
  return out;
}

// Режим войны (§2.6): война, угроза ≤ 4 переходов от моей земли или мой бой.
export function warModeOf(st, w) {
  if (!st || !w) return false;
  if (st.hud && st.hud.atWar) return true;
  if ((w.battles || []).some((b) => b.mine)) return true;
  return w.armies.some((a) => (a.rel === 'enemy' || a.rel === 'threat') && a.hopsToMe != null && a.hopsToMe <= 4);
}

// Порядок фишек ленты: мои по людям, союзники, враги и угрозы по удалённости от столицы.
export function stripOrder(w, stat) {
  const d = hops(stat, [w.capital], 30);
  const far = (a) => (d.has(a.loc) ? d.get(a.loc) : 99);
  const mine = w.armies.filter((a) => a.rel === 'mine').sort((x, y) => (y.men || 0) - (x.men || 0));
  const ally = w.armies.filter((a) => a.rel === 'ally').sort((x, y) => (y.men || 0) - (x.men || 0));
  const foes = w.armies.filter((a) => a.rel === 'enemy' || a.rel === 'threat').sort((x, y) => far(x) - far(y) || (y.men || 0) - (x.men || 0));
  return { mine, ally, foes };
}

// ── 10.2 army ─────────────────────────────────────────────────────────────────
export function normArmy(q, a, st) {
  if (!q || q.error) return null;
  if (Array.isArray(q.units)) {
    // колода от хоста (С1+С2): виды с «u.», срок службы −1 — бессрочно (двор), снабжение словом, подпись врагов
    const units = q.units.map((u) => ({ ...u, kind: kindKey(u.kind), serveLeft: u.serveLeft != null && u.serveLeft >= 0 ? u.serveLeft : null }));
    const lead = q.lead || (a && a.lead ? { ...a.lead, title: '' } : null);
    const enemies = (q.enemies || []).map((e) => ({ ...e, label: e.label || ((e.owner || '?') + ' · ' + numRu(e.men)) }));
    const supply = { green: 'сытно', yellow: 'впроголодь', red: 'голод' }[q.supplyColor] || null;
    return { ...q, units, lead, enemies, supply, supplyNum: q.supply, nobles: q.nobles || [], deck: q.deck || [], label: q.label || (a && a.label), level: 2 };
  }
  // нынешний ответ: 7 классов → карты-заглушки; без классов — одна карта ополчения (§12 «нет карт — одна карта»)
  const units = [];
  let k = 1;
  for (const c of Object.keys(CLASS_KIND)) {
    const men = Number(q[c] || 0);
    if (men > 0) units.push({ id: -(k++), kind: CLASS_KIND[c], nameRu: CLASS_RU[c] + (q.locName ? ' (' + q.locName + ')' : ''), class: c, men, menMax: men, atk: null, def: null, morale: null, traits: [], grants: [], leader: null, ready: q.state !== 'собирается', readyIn: q.readyIn || 0, serveLeft: q.levyTerm ? Math.max(0, q.levyTerm - (q.levyDays || 0)) : null, overdue: q.levyTerm ? q.levyDays > q.levyTerm : false, derived: true });
  }
  if (!units.length && q.men) units.push({ id: -1, kind: 'u.fyrd', nameRu: 'Ополчение' + (q.locName ? ' (' + q.locName + ')' : ''), class: 'levy', men: q.men, menMax: q.men, atk: null, def: null, morale: null, traits: [], grants: [], leader: null, ready: true, derived: true });
  const rel = (a && a.rel) || q.rel || 'neutral';
  return {
    id: q.id, rel, vis: (a && a.vis) || 'exact', label: (a && a.label) || ((q.commander || q.ownerName) + ' · ' + numRu(q.men)),
    men: q.men, state: q.state, supply: { green: 'сытно', yellow: 'впроголодь', red: 'голод' }[q.supplyColor] || q.supplyColor || null, supplyColor: q.supplyColor,
    dest: q.dest || null, destName: q.destName || null, eta: q.eta != null ? q.eta : null, loc: q.loc, locName: q.locName,
    owner: q.owner, ownerName: q.ownerName,
    lead: { id: (a && a.lead && a.lead.id) || q.owner, name: q.commander || q.ownerName || '—', title: q.commander && q.commander !== q.ownerName ? 'полководец ' + (q.ownerName ? 'при ' + q.ownerName : '') : '', portrait: a && a.lead ? a.lead.portrait : null, martial: q.martial != null ? q.martial : null, prowess: null, ability: null, grants: [], src: null, rel: null },
    nobles: [], units, deck: [], morale: null,
    enemies: (q.enemies || []).map((e) => ({ id: e.id, label: e.owner + ' · ' + numRu(e.men), chance: e.chance, chanceLo: null, chanceHi: null, forecast: e.forecast, days: e.days, mods: [], locName: e.locName, men: e.men })),
    siegeTargets: q.siegeTargets || [], blocking: !!q.blocking, inBattle: !!q.inBattle, order: q.order, levyDays: q.levyDays, levyTerm: q.levyTerm,
    can: { move: rel === 'mine', split: false, merge: [], disband: rel === 'mine' && !q.inBattle, assignCommander: false, assignNoble: false },
    level: 0, derived: true,
  };
}

// ── 10.3 battles ──────────────────────────────────────────────────────────────
export function normBattle(b, ctx = {}) {
  if (!b) return null;
  if (Array.isArray(b.sides)) {
    // бой на костях (С2): чипы Надбавки круга → modParts, имена карт кругов из руки или каталога, виды карт с «u.»
    const names = new Map();
    for (const c of [...(b.hand || []), b.base].filter(Boolean)) names.set(c.id, c.nameRu);
    const nm = (id) => (id ? names.get(id) || (ctx.cardName ? ctx.cardName(id) : id) : null);
    const rounds = (b.rounds || []).map((r) => ({ ...r, modParts: r.modParts || r.chips || null, cardsRu: r.cardsRu || (r.cards ? { att: nm(r.cards.att), def: nm(r.cards.def) } : null) }));
    const sides = b.sides.map((x) => ({ ...x, units: (x.units || []).map((u) => ({ ...u, kind: kindKey(u.kind) })) }));
    return { ...b, sides, rounds, legacy: false };
  }
  // нынешний фазовый бой: одна фаза, рука из карт со значением, шанс
  const me = b.attacker ? 'att' : 'def';
  const w = ctx.war;
  const here = w ? w.armies.filter((a) => a.loc === b.county) : [];
  const ours = here.filter((a) => a.rel === 'mine' || a.rel === 'ally');
  const theirs = here.filter((a) => a.rel !== 'mine' && a.rel !== 'ally');
  const sideOf = (list, rel) => {
    const top = list.slice().sort((x, y) => (y.men || 0) - (x.men || 0))[0];
    const men = list.reduce((s, a) => s + (a.men || 0), 0) || null;
    return { side: null, rel: top ? top.rel : rel, men, menText: men ? numRu(men) : '?', lead: top ? top.lead : { name: rel === 'mine' ? 'Наше войско' : 'Враг' }, nobles: [], units: [], morale: null, moraleStart: null, moraleParts: [], mods: [], modTotal: null, tendency: null };
  };
  const us = { ...sideOf(ours, 'mine'), side: me };
  const them = { ...sideOf(theirs, 'enemy'), side: me === 'att' ? 'def' : 'att' };
  const round = Math.max(0, Number(b.phaseIndex || 1) - 1);
  return {
    id: b.id, county: b.county, place: b.place, title: 'Битва — ' + (b.place || ''), great: null,
    date: ctx.dateText || '', endsOn: b.phaseEnds || '', days: null,
    round, roundRu: ['Сшибка', 'Сеча', 'Погоня'][round] || b.phaseRu, roundEnds: b.phaseEnds, skirmish: false,
    me, terrain: null, river: false, fort: null,
    sides: me === 'att' ? [us, them] : [them, us],
    rounds: [],
    hand: (b.hand || []).map((c) => ({ id: c.id, nameRu: c.nameRu, stance: null, stanceRu: null, textRu: (c.value > 0 ? '+' : c.value < 0 ? '−' : '±') + Math.abs(c.value || 0) + ' к перевесу', condRu: c.hintRu || '', ok: true, value: c.value })),
    base: null, enemyCard: { known: false, stance: null }, canRetreat: false,
    chance: b.chance != null ? b.chance : null, chanceLo: null, chanceHi: null, forecast: b.forecast || null,
    decided: false, winner: null, played: !!b.played, phase: b.phaseIndex, legacy: true,
  };
}
export const sideOf = (b, who) => (b.sides || []).find((s) => s.side === who) || null;
export const mySide = (b) => sideOf(b, b.me);
export const foeSide = (b) => sideOf(b, b.me === 'att' ? 'def' : 'att');

// ── 10.4 итог: battle_report или прежнее событие battle ─────────────────────────
export function normReport(e) {
  if (!e) return null;
  if (e.kind === 'battle_report' || Array.isArray(e.sides)) return { ...e, legacy: false };
  const ourLossPct = e.ourMen ? Math.round(100 * (e.ourLoss || 0) / e.ourMen) : null;
  const theirLossPct = e.theirMen ? Math.round(100 * (e.theirLoss || 0) / e.theirMen) : null;
  const m = /длилось ([^.]+)\./.exec(e.text || '');
  return {
    kind: 'battle_report', battle: e.battle || null, title: e.title, won: !!e.won, from: e.date || '', to: e.date || '', days: null, daysText: m ? m[1] : null,
    rounds: [], pursuit: null,
    sides: [
      { side: 'me', units: [{ nameRu: 'Наше войско', before: e.ourMen, after: e.ourMen != null ? e.ourMen - (e.ourLoss || 0) : null, scattered: 0 }], fates: [], lossPct: ourLossPct },
      { side: 'foe', units: [{ nameRu: e.enemy ? 'Войско: ' + e.enemy : 'Враг', before: e.theirMen, after: e.theirMen != null ? e.theirMen - (e.theirLoss || 0) : null, scattered: 0 }], fates: [], lossPct: theirLossPct },
    ],
    score: e.score, prestige: e.prestige, chance: e.chance, forecast: e.forecast, factors: e.factors || [], textRu: e.text, legacy: true,
  };
}
