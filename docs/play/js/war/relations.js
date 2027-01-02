// Кто есть кто (жалоба владельца: «показывай цветами, где союзники, где враги, где наши; если идёт война — что идёт;
// если воюем не мы — что это не мы; туман войны»). Контракт хоста: map.counties[].fog/rel/war, map.realms,
// map.wars[].attackers/defenders/front/started/title, armies[].war, battles[].mine/title. Есть поле — берём его;
// нет (старая сборка) — выводим из нынешних данных; туман не выводим: нет fog — карта открыта (кроме стенда ?fogjs=1).
// Только отображение: ничего не пишет в мир.
import { hops } from './contract.js';

// Цвета отношений — те же, что у стягов (REL в contract.js); здесь — кромка графства и подписи.
export const REL_EDGE = { mine: '#2E5FA8', ally: '#2F7D4F', enemy: '#B8261B', threat: '#C8561E' };
export const REL_RU = { mine: 'Свои', ally: 'Союзники', enemy: 'Враги', threat: 'Угроза', neutral: 'Чужие' };
const RELS = new Set(['mine', 'ally', 'enemy', 'threat', 'neutral']);
const FOGS = new Set(['known', 'heard', 'unknown']);

const DEV_FOG = typeof location !== 'undefined' && new URLSearchParams(location.search).has('fogjs');
const clean = (s) => String(s || '').replace(/\s*\(.*\)\s*$/, '');

/**
 * st — ответ хоста (st.map, st.war уже приведён normMap), stat — S.static (realms: ключ → имя).
 * Возвращает { counties: Map id → {rel, war, fog}, fog: {id → fog} | null, realms: Map key → {...}, wars: [...],
 *   myWars, otherWars, armyWar: Map army → 'mine'|'others'|null, realmName(key) }.
 */
export function relationsOf(st, stat) {
  const m = (st && st.map) || {};
  const counties = m.counties || [];
  const names = (stat && stat.realms) || {};
  const myRealms = new Set(counties.filter((c) => c.mine && c.realm).map((c) => c.realm));
  const armies = (st && st.war && st.war.armies) || m.armies || [];
  const host = armies.find((a) => a.host);
  // новые поля контракта есть (map.realms или rel у графств) — отсутствие war значит «не в войне»
  const hostNew = Array.isArray(m.realms) || counties.some((c) => RELS.has(c.rel));
  const hostRealm = host ? host.realm : null;

  // державы: из контракта или из владельцев графств
  const realms = new Map();
  for (const r of m.realms || []) if (r && r.key) realms.set(r.key, { key: r.key, name: r.name || clean(names[r.key]) || r.key, rel: r.threat && r.rel !== 'enemy' ? 'threat' : RELS.has(r.rel) ? r.rel : null, threat: !!r.threat, atWar: !!r.atWar, wars: r.wars || [], capital: r.capital || null, host: false });
  for (const c of counties) if (c.realm && !realms.has(c.realm)) realms.set(c.realm, { key: c.realm, name: clean(names[c.realm]) || c.realm, rel: null, atWar: false, wars: [], capital: null, derived: true });
  const realmName = (k) => {
    if (!k) return '—';
    if (k === hostRealm) return 'Великое войско';
    const r = realms.get(k);
    return (r && r.name) || clean(names[k]) || k;
  };

  // войны: стороны — списки держав (контракт) или одна держава с каждой стороны
  const wars = (m.wars || []).map((w) => {
    const attackers = Array.isArray(w.attackers) && w.attackers.length ? w.attackers.slice() : [w.attackerRealm].filter(Boolean);
    const defenders = Array.isArray(w.defenders) && w.defenders.length ? w.defenders.slice() : [w.defenderRealm].filter(Boolean);
    const sideA = attackers.map(realmName), sideD = defenders.map(realmName);
    return {
      id: w.id, mine: !!w.mine, lead: !!w.lead, cb: w.cb || '', score: w.score, started: w.started || null,
      attacker: w.attacker || '', defender: w.defender || '', attackers, defenders,
      // своё название войны — от хоста («Уэссекс против Великого войска»); без него — «Мерсия — Великое войско»
      title: w.title || (sideA[0] || w.attacker || '?') + ' — ' + (sideD[0] || w.defender || '?'),
      short: (sideA[0] || w.attacker || '?') + ' — ' + (sideD[0] || w.defender || '?'),
      front: Array.isArray(w.front) ? w.front.slice() : null, hostTitle: !!w.title,
    };
  });
  // на какой стороне я в своей войне; враги — держатели другой стороны
  const enemyRealms = new Set();
  const allyRealms = new Set();
  for (const w of wars) {
    if (!w.mine) continue;
    const meA = w.attackers.some((k) => myRealms.has(k)), meD = w.defenders.some((k) => myRealms.has(k));
    const foes = meA ? w.defenders : meD ? w.attackers : [];
    const friends = meA ? w.attackers : meD ? w.defenders : [];
    for (const k of foes) enemyRealms.add(k);
    for (const k of friends) if (!myRealms.has(k)) allyRealms.add(k);
    w.foes = foes.map(realmName); w.friends = friends.filter((k) => !myRealms.has(k)).map(realmName);
    // своя война без названия от хоста: сначала мы, потом враг — «Уэссекс — Великое войско»
    const me = [...friends].find((k) => myRealms.has(k));
    if (!w.hostTitle && me && foes.length) w.title = realmName(me) + ' — ' + realmName(foes[0]);
  }
  for (const r of realms.values()) {
    if (r.rel) continue;
    r.rel = myRealms.has(r.key) ? 'mine' : enemyRealms.has(r.key) ? 'enemy' : allyRealms.has(r.key) ? 'ally' : r.key === hostRealm ? 'threat' : 'neutral';
  }
  for (const w of wars) {
    const sides = [...w.attackers, ...w.defenders];
    for (const k of sides) { const r = realms.get(k); if (r && r.derived) { r.atWar = true; if (!r.wars.includes(w.id)) r.wars.push(w.id); } }
  }
  const relOfRealm = (k) => { const r = realms.get(k); return r ? r.rel : 'neutral'; };

  // войско в войне: контракт (a.war) или держава войска — сторона какой-либо войны
  const warOfRealm = (k) => {
    if (!k) return null;
    let res = null;
    for (const w of wars) if (w.attackers.includes(k) || w.defenders.includes(k)) { if (w.mine) return { kind: 'mine', war: w }; res = res || { kind: 'others', war: w }; }
    return res;
  };
  const armyWar = new Map();
  for (const a of armies) {
    if (a.war === 'mine' || a.war === 'others' || hostNew) { armyWar.set(a.id, a.war === 'mine' || a.war === 'others' ? a.war : null); continue; }
    const w = warOfRealm(a.realm);
    armyWar.set(a.id, w ? w.kind : null);
  }

  // графства: отношение, зона войны, туман
  const out = new Map();
  const front = new Map(wars.map((w) => [w.id, new Set(w.front || [])]));
  let anyFog = false;
  for (const c of counties) {
    // хост пишет графству отношение державы (mine/ally/enemy/neutral), угрозу — флагом державы (realms[].threat)
    let rel = RELS.has(c.rel) ? c.rel : c.mine ? 'mine' : relOfRealm(c.realm);
    if (rel === 'neutral' && relOfRealm(c.realm) === 'threat') rel = 'threat';
    const fog = FOGS.has(c.fog) ? c.fog : null;
    if (fog) anyFog = true;
    out.set(c.id, { rel, war: c.war === 'mine' || c.war === 'others' ? c.war : null, fog, realm: c.realm, siege: c.siege || null });
  }
  // новая сборка хоста: отсутствие war у графства значит «не зона войны», а не «не знаю»
  const hostHasWar = hostNew;
  const hostHasFront = wars.some((w) => Array.isArray(w.front));
  if (!hostHasWar || !hostHasFront) {
    // выводим зоны войны: осада, печать битвы, войско воюющей державы на земле противника
    const mark = (id, kind, war) => {
      const o = out.get(id); if (!o) return;
      if (!hostHasWar && (!o.war || kind === 'mine')) o.war = kind;
      if (war && !hostHasFront) front.get(war.id).add(id);
    };
    for (const c of counties) {
      if (!c.siege) continue;
      const w = warOfRealm(c.siege.by) || warOfRealm(c.realm);
      mark(c.id, c.siege.mine || (w && w.kind === 'mine') ? 'mine' : 'others', w && w.war);
    }
    for (const b of m.battles || (st.war && st.war.battles) || []) {
      const att = armies.find((a) => b.att && a.id === b.att.army);
      const w = (att && warOfRealm(att.realm)) || null;
      mark(b.county, b.mine ? 'mine' : w ? w.kind : 'others', w && w.war);
    }
    for (const a of armies) {
      const o = out.get(a.loc); if (!o || !a.realm) continue;
      for (const w of wars) {
        const inA = w.attackers.includes(a.realm), inD = w.defenders.includes(a.realm);
        if (!inA && !inD) continue;
        const foes = inA ? w.defenders : w.attackers;
        if (foes.includes(o.realm)) mark(a.loc, w.mine ? 'mine' : 'others', w);
      }
      // враг на моей земле — моя война, даже без записи о войне (набег, Великое войско)
      if ((a.rel === 'enemy') && o.rel === 'mine') mark(a.loc, 'mine', null);
    }
  }
  for (const w of wars) w.front = [...(front.get(w.id) || [])];

  // стенд ?fogjs=1: хост тумана не прислал — грубый туман из переходов (≤ 1 — знаем, 2–3 — слыхали), без памяти.
  // Только для просмотра на старых сборках; в игре туман — всегда от хоста.
  if (!anyFog && DEV_FOG && stat) {
    const seeds = [];
    for (const [id, o] of out) if (o.rel === 'mine' || o.rel === 'ally') seeds.push(id);
    for (const a of armies) if (a.rel === 'mine' || a.rel === 'ally') { seeds.push(a.loc); if (a.next) seeds.push(a.next); }
    const d = hops(stat, seeds, 3);
    for (const [id, o] of out) { const k = d.has(id) ? d.get(id) : 99; o.fog = k <= 1 ? 'known' : k <= 3 ? 'heard' : 'unknown'; }
    anyFog = true;
  }
  // свои и союзные графства никогда не в тумане (контракт: known)
  let fogMap = null;
  if (anyFog) {
    fogMap = {};
    for (const [id, o] of out) { if (o.rel === 'mine' || o.rel === 'ally') o.fog = 'known'; fogMap[id] = o.fog || 'known'; }
  }

  const myWars = wars.filter((w) => w.mine);
  const otherWars = wars.filter((w) => !w.mine);
  return { counties: out, fog: fogMap, realms, wars, myWars, otherWars, armyWar, realmName, relOfRealm, myRealms };
}

// Видно ли войско при тумане: свои и союзные — всегда; Великое войско — хотя бы по слухам, всегда (19 §2); набег
// хост шлёт, только когда его заметили; прочие — не в «неведомом» графстве.
export function armyVisible(a, R) {
  if (!R || !R.fog || !a) return true;
  if (a.rel === 'mine' || a.rel === 'ally' || a.host || a.vis === 'rumor') return true;
  const f = R.fog[a.loc];
  const g = a.next ? R.fog[a.next] : null;
  return (f && f !== 'unknown') || (g && g !== 'unknown') || (!f && !R.counties.has(a.loc));
}
export const fogOf = (R, id) => (R && R.fog ? R.fog[id] || 'known' : 'known');

// Даты войны: «с 1 ноября 866»
const MONTHS = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];
export function sinceRu(iso) {
  const m = /^(-?\d+)-(\d+)-(\d+)/.exec(String(iso || ''));
  if (!m) return '';
  return 'с ' + Number(m[3]) + ' ' + MONTHS[Number(m[2]) - 1] + ' ' + Number(m[1]);
}
