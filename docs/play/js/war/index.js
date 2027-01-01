// Война на карте (19 §2–§3, §12 Э1–Э2): вид войны в состоянии (st.war), Ратная лента и режим войны, выбор стяга,
// поход в три касания, перетаскивание с «Отменить», стенд ?warfix=1. Только отображение и приказы через host.submit.
import { S, $, esc, toast, submit, openSheet, closeSheet, openWindow, countyName, refreshSheet } from '../app.js';
import { portrait } from '../art.js';
import { normMap, warModeOf, stripOrder, travelDays, graphOf, REL, numRu, normArmy } from './contract.js';
import { cardHtml, miniBanner } from './army.js';
import { hint as onboardHint } from './onboard.js';
import { relationsOf, armyVisible } from './relations.js';
import { warPills, WHOIS_ACT } from './whois.js';
import { learning } from '../tutorial.js';
import { signChip } from './muster.js';

const Q = new URLSearchParams(location.search);
export const W = {
  fx: null,            // фикстуры стенда (?warfix=1)
  scene: Q.get('scene') || 'reading',
  mode: false,         // режим войны (§2.6)
  advice: null,        // «Совет» на войне: null — пока игрок не решил сам (см. learning)
  open: false,         // лента раскрыта вне войны
  sel: null,           // { army, march, to, plan, q }
  armyQ: new Map(),    // кэш ответа army для карточки
  foeIx: -1,
  token: 0,
};

// ── Стенд: фикстуры подменяют вид войны и ответы хоста по войскам hfx* ─────────────
export async function initWar() {
  S.war = W;
  buildDom();
  if (!Q.has('warfix')) return;
  try { W.fx = await (await fetch('js/war/fixtures.json', { cache: 'no-store' })).json(); } catch (e) { console.error(e); return; }
  const h = S.host;
  if (h.__warfix) return;
  h.__warfix = true;
  const q0 = h.query.bind(h), s0 = h.submit.bind(h), f0 = h.forecast.bind(h);
  const isFx = (id) => typeof id === 'string' && id.startsWith('hfx');
  h.query = async (view, args = {}) => {
    const fx = W.fx;
    if (view === 'army' && isFx(args.id)) return fx.army[args.id] ? JSON.parse(JSON.stringify(fx.army[args.id])) : fxArmyFromMap(args.id);
    if (view === 'path' && isFx(args.army)) return fxPath(args.army, args.county);
    return q0(view, args);
  };
  h.forecast = async (kind, args = {}) => {
    if (kind === 'battle_odds' && isFx(args.army)) {
      const q = W.fx.army[args.army]; const e = q && (q.enemies || []).find((x) => x.id === args.target);
      const n = e ? e.chance : 50; return { ok: true, chance: n, chanceTextRu: `Возьмём поле в ${n} ${n % 10 === 1 && n % 100 !== 11 ? 'случае' : 'случаях'} из 100`, forecast: e ? e.forecast : 'Равные силы', fieldTiles: [], partsRu: [] };
    }
    return f0(kind, args);
  };
  h.submit = async (cmd) => {
    if (cmd.kind === 'move_army' && isFx(cmd.army)) {
      const a = fxArmies().find((x) => x.id === cmd.army);
      if (a) {
        a.order = cmd.order; a.orderCounty = cmd.order === 'None' ? null : cmd.county || null; a.orderTarget = cmd.target || null;
        if (cmd.order === 'None' || !cmd.county) { a.state = 'Idle'; a.path = null; a.status = { icon: 'idle', text: 'стоит · ' + countyName(a.loc) }; }
        else { const p = fxPath(a.id, cmd.county); a.state = 'Marching'; a.path = p.path.map((x) => x.id); a.status = { icon: 'march', days: p.days, text: '➝ ' + countyName(cmd.county) + ', ' + p.days + ' дн.' }; }
        W.fxLast = { ...cmd };
      }
      return { status: 'queued' };
    }
    return s0(cmd);
  };
}
const fxScene = () => (W.fx && W.fx.scenes[W.scene]) || null;
const fxArmies = () => { const sc = fxScene(); return sc ? sc.map.armies : []; };
function fxArmyFromMap(id) {
  const a = fxArmies().find((x) => x.id === id); if (!a) return { error: 'нет' };
  return { id: a.id, rel: a.rel, vis: a.vis, label: a.label, men: a.men, state: a.stateText, loc: a.loc, locName: countyName(a.loc), owner: a.owner, ownerName: a.ownerName, commander: a.lead && a.lead.name, enemies: [], siegeTargets: [] };
}
function fxPath(army, county) {
  const a = fxArmies().find((x) => x.id === army);
  const from = a ? a.loc : null;
  if (!from || !county) return { ok: false, reason: 'Нет пути' };
  // Дейкстра с восстановлением пути по суше
  const g = graphOf(S.static);
  const d = new Map([[from, 0]]), prev = new Map(), open = [[0, from]];
  while (open.length) {
    open.sort((x, y) => x[0] - y[0]);
    const [k, c] = open.shift();
    if (c === county) break;
    if (k > d.get(c)) continue;
    for (const e of g.get(c) || []) { if (e.sea) continue; const nk = k + e.days; if (nk < (d.has(e.to) ? d.get(e.to) : Infinity)) { d.set(e.to, nk); prev.set(e.to, c); open.push([nk, e.to]); } }
  }
  if (!d.has(county)) return { ok: false, reason: 'Туда нет пути' };
  const path = []; for (let c = county; c && c !== from; c = prev.get(c)) path.unshift({ id: c, supply: 'green' });
  const foes = fxArmies().filter((x) => x.loc === county && (x.rel === 'enemy' || x.rel === 'threat'));
  const q = W.fx.army[army];
  const enemies = foes.map((f) => { const e = q && (q.enemies || []).find((x) => x.id === f.id); return { id: f.id, owner: f.lead ? f.lead.name : f.ownerName, men: f.men, chance: e ? e.chance : 50, forecast: e ? e.forecast : '' }; });
  return { ok: true, days: Math.max(1, Math.round(d.get(county))), to: county, toName: countyName(county), hostile: false, path, enemies };
}

// ── Состояние: вид войны (контракт §10.1) ──────────────────────────────────────
export function warState(st) {
  const sc = fxScene();
  const src = sc ? { ...st, map: { ...st.map, ...sc.map } } : st;
  try { st.war = normMap(src, { stat: S.static, names: S.names, ruler: S.ruler, capital: null }); } catch (e) { console.error(e); st.war = null; }
  if (st.war && sc) st.war.fixture = W.scene;
  if (st.war && sc && sc.date) st.war.dateText = sc.date;
  // кто есть кто: отношения графств и держав, зоны войны, туман (контракт хоста или вывод из нынешних полей)
  try { st.rel = relationsOf({ ...src, war: st.war }, S.static); } catch (e) { console.error(e); st.rel = null; }
  return st.war;
}

export function afterState(st) {
  const w = st.war; if (!w) return;
  W.mode = warModeOf(st, w) || !!W.fx;
  document.body.classList.toggle('is-warmode', W.mode);
  if (W.advice == null) document.body.classList.toggle('is-advice', learning()); // новичку «Совет» виден и на войне; дальше — как решил игрок
  document.body.classList.toggle('is-strip', W.mode || W.open);
  renderStrip(st);
  // выбранное войско исчезло (распущено, разбито) — карточка сходит
  if (W.sel && !w.armies.some((a) => a.id === W.sel.army)) clearSel();
  else if (W.sel) renderCard();
  layout();
}

// ── Разметка: верх ленты под HUD, низ — пояс или карточка; камера учитывает слои ─────
function layout() {
  const hud = $('#hud'), strip = $('#warstrip'), card = $('#armycard'), dock = document.querySelector('.dock');
  if (!hud || !S.map) return;
  let top = Math.round(hud.getBoundingClientRect().bottom);
  // вне войны ярлык «Войска (N)» встаёт под полосой рода, чтобы не лечь на портреты
  const circ = $('#hud-circle');
  if (strip.dataset.state === 'tag' && circ && !circ.hidden && circ.offsetHeight) top = Math.round(circ.getBoundingClientRect().bottom) + 2;
  strip.style.top = top + 'px';
  document.body.style.setProperty('--strip-b', (top + (strip.hidden ? 0 : strip.offsetHeight)) + 'px');
  if (dock) document.body.style.setProperty('--dock-h', Math.round(window.innerHeight - dock.getBoundingClientRect().top) + 'px');
  S.map.inset.top = top + (strip.hidden ? 0 : strip.offsetHeight);
  S.map.inset.bottom = !card.hidden ? card.offsetHeight : dock ? Math.round(window.innerHeight - dock.getBoundingClientRect().top) : 140;
}

function buildDom() {
  if ($('#warstrip')) return;
  const game = $('#game');
  const strip = document.createElement('nav');
  strip.id = 'warstrip'; strip.className = 'warstrip'; strip.setAttribute('aria-label', 'Ратная лента');
  $('#hud').after(strip);
  const card = document.createElement('section');
  card.id = 'armycard'; card.className = 'armycard mk-vellum'; card.hidden = true; card.setAttribute('aria-label', 'Карточка войска');
  game.append(card);
  window.addEventListener('resize', layout);
  if (window.ResizeObserver) new ResizeObserver(layout).observe(document.querySelector('.dock')); // «Совет» раскрылся — «Первые шаги» и камера знают
}

// ── Ратная лента (§2.6) ───────────────────────────────────────────────────────
const chipStatus = (a) => {
  const s = a.status || {}; const ic = { march: '➝', muster: '⧗', siege: '♜', battle: '⚔', camp: '☾', boat: '⛵', broken: '↯' }[s.icon] || '';
  if (!ic) return '';
  return ic + (s.days ? s.days + 'д' : '');
};
function chip(a) {
  const R = REL[a.rel] || REL.neutral;
  const name = a.vis === 'rumor' ? '?' : a.host ? (a.lead && a.lead.name) || a.ownerName : (a.lead && a.lead.name) || a.ownerName || '?';
  const men = a.vis === 'rumor' ? 'по вестям' : a.menText || numRu(a.men);
  const st = chipStatus(a);
  const where = a.rel !== 'mine' && a.status && a.status.icon === 'camp' ? countyName(a.loc) : '';
  return `<button class="wchip wchip--${esc(a.rel)}${a.hostRu ? ' wchip--host' : ''}${W.sel && W.sel.army === a.id ? ' is-on' : ''}" data-act="war-chip" data-army="${esc(a.id)}" aria-label="${esc(R.ru + ': ' + a.label + (a.hostRu ? '. ' + a.hostRu : ''))}">
    ${miniBanner(a.rel, 22)}<span class="wchip__t"><b>${esc(name)}</b><small>${esc(men)}${st ? ' <i>' + esc(st) + '</i>' : ''}${where ? ' · ' + esc(where) : ''}</small>${a.hostRu ? `<em class="wchip__host">${esc(a.hostRu)}</em>` : ''}</span>${a.rel === 'threat' ? '<em class="wchip__bang">!</em>' : ''}</button>`;
}
function renderStrip(st) {
  const el = $('#warstrip'); const w = st.war;
  const mineN = w.armies.filter((a) => a.rel === 'mine').length;
  // строка войн под HUD: «⚔ Идёт война: …» и «Чужая война: …» — всегда, в мире и в войне
  const pills = warPills(st);
  const call = signChip(st); // «⚑ Созвать · N дома» (23 §2.2): закреплена после «Я», видна и на свёрнутой ленте
  if (!W.mode && !W.open) {
    el.innerHTML = `<div class="warbar"><button class="warstrip__tag" data-act="war-strip" data-on="1"><i class="mk-i mk-i--war mk-i--16"></i> Войска (${mineN})</button>${call}${pills}</div>`;
    el.dataset.state = 'tag';
    return;
  }
  // туман: войска в «неведомых» графствах не видны ни на карте, ни в ленте
  const o = stripOrder({ ...w, armies: w.armies.filter((a) => armyVisible(a, st.rel)) }, S.static);
  W.foes = o.foes;
  const me = S.ruler ? portrait(S.ruler, 40, 'calm', { frame: false }) : '';
  const ME = `<button class="wme" data-act="war-me" aria-label="Я: где правитель">${me}<span>Я</span></button>`;
  const alerts = [...document.querySelectorAll('#alerts > *')].slice(0, 2).map((n) => { const c = n.cloneNode(true); c.classList.add('wchip', 'wchip--alert'); return c.outerHTML; }).join('');
  el.dataset.state = 'row';
  el.innerHTML = (pills ? `<div class="warbar warbar--over">${pills}</div>` : '') + (call ? `<div class="warstrip__bar"><div class="warstrip__pin">${ME}${call}</div>` : '') + `<div class="warstrip__row">
    ${call ? '' : ME}
    <span class="warstrip__sep"></span>
    ${o.mine.map(chip).join('')}${o.ally.map(chip).join('')}
    <button class="wfoe${o.foes.length ? ' has-foes' : ''}" data-act="war-foe" aria-label="Враг: следующий">‖<i class="mk-i mk-i--war mk-i--16"></i>‖${o.foes.length ? `<b class="wfoe__n">${o.foes.length}</b>` : ''}</button>
    ${o.foes.length ? o.foes.map(chip).join('') : '<span class="wchip wchip--none">Врагов не видно</span>'}
    ${alerts}
    <span class="warstrip__sep"></span>
    <button class="wbtn" data-act="war-fit" aria-label="Показать все войска">⤢</button>
    ${W.mode ? `<button class="wbtn wbtn--word" data-act="war-help" aria-pressed="${document.body.classList.contains('is-advice')}">Совет</button>` : ''}
    ${!W.mode ? '<button class="wbtn" data-act="war-strip" data-on="0" aria-label="Свернуть ленту">×</button>' : ''}
  </div>` + (call ? '</div>' : '');
}

// ── Выбор войска, режим похода (§3.1) ──────────────────────────────────────────
const armyOf = (id) => (S.st && S.st.war ? S.st.war.armies.find((a) => a.id === id) : null);
export async function selectArmy(id, { fly = true, march = true } = {}) {
  const a = armyOf(id); if (!a) return;
  if (S.order) return; // прежний поход из листа ещё открыт
  W.sel = { army: id, march: march && a.rel === 'mine' && a.state !== 'Fighting', to: null, plan: null };
  S.map.selArmy = id;
  S.map.preview = null;
  if (W.sel.march) {
    const from = a.next && a.t > 0.5 ? a.next : a.loc;
    S.map.reach = { army: id, from, days: travelDays(S.static, from, 40), hover: null };
    showHint('Куда идти? Коснитесь графства — или потяните щит');
  } else { S.map.reach = null; showHint(null); }
  S.map.dirty = true;
  renderCard();
  layout();
  if (fly) S.map.focusArmy(id);
  renderStrip(S.st);
  onboardHint('select', a);
  // ответ army для ленты мини-карт (кэш на 3 с)
  const c = W.armyQ.get(id);
  if (!c || performance.now() - c.at > 3000) {
    const q = await S.host.query('army', { id }).catch(() => null);
    W.armyQ.set(id, { at: performance.now(), q: normArmy(q, armyOf(id), S.st) });
    if (W.sel && W.sel.army === id) renderCard();
  }
}
export function clearSel() {
  W.sel = null;
  if (S.map) { S.map.selArmy = null; S.map.preview = null; S.map.reach = null; S.map.dirty = true; }
  showHint(null);
  $('#armycard').hidden = true;
  document.body.classList.remove('has-card');
  layout();
  if (S.st && S.st.war) renderStrip(S.st);
}
function showHint(text) { const h = $('#hint'); if (!h) return; h.textContent = text || ''; h.hidden = !text; }

function renderCard() {
  const a = W.sel && armyOf(W.sel.army);
  const el = $('#armycard');
  if (!a) { el.hidden = true; return; }
  const c = W.armyQ.get(a.id);
  el.innerHTML = cardHtml(a, c ? c.q : null, W.sel);
  el.hidden = false;
  document.body.classList.add('has-card');
}

// Путь к графству: превью на карте, опасности, кнопки карточки
const RIVER_TXT = 'Переправа через реку';
// Прогноз боя от ведущего (battle_odds): слова и поле встречи. target — войско или графство.
const odds = async (army, target) => { const f = await S.host.forecast('battle_odds', { army, target }).catch(() => null); return f && f.ok && f.chance != null ? f : null; };
const fieldRu = (f) => (f && (f.fieldTiles || []).length ? 'поле: ' + f.fieldTiles.map((t) => t.nameRu + (t.work ? ' (' + t.work.nameRu + ')' : '')).join(', ') : '');
const attackSub = (who, days, f) => [who, days ? days + ' дн.' : '', f && f.chanceTextRu, fieldRu(f)].filter(Boolean).join(' · ');
async function plan(county, { quiet = false } = {}) {
  const sel = W.sel; if (!sel) return;
  const a = armyOf(sel.army); if (!a) return;
  if (county === a.loc && !a.next) { sel.to = null; sel.plan = { kind: 'Defend', county, label: 'Встать в оборону здесь', days: 0 }; S.map.preview = null; renderCard(); return; }
  const tok = ++W.token;
  const q = await S.host.query('path', { army: a.id, county }).catch(() => null);
  if (tok !== W.token || W.sel !== sel) return;
  if (!q || !q.ok) { if (!quiet) toast((q && q.reason) || 'Туда не пройти', 'bad'); return; }
  const foe = (q.enemies || [])[0];
  const f = foe ? await odds(a.id, foe.id) : null;
  if (tok !== W.token || W.sel !== sel) return;
  const n = q.path.length || 1;
  const g = graphOf(S.static);
  const dangers = [];
  let prev = a.next && a.t > 0.5 ? a.next : a.loc;
  const path = q.path.map((p, i) => {
    const e = (g.get(prev) || []).find((x) => x.to === p.id); prev = p.id;
    if (e && e.river && !dangers.some((d) => d.kind === 'river')) dangers.push({ kind: 'river', county: p.id, text: RIVER_TXT });
    if (p.supply === 'red' && !dangers.some((d) => d.kind === 'hunger')) dangers.push({ kind: 'hunger', county: p.id, text: 'Голод' });
    return { ...p, day: Math.max(1, Math.round(q.days * (i + 1) / n)) };
  });
  if (q.hostile) dangers.push({ kind: 'foreign', county, text: 'Чужая земля' });
  if (foe) { path[path.length - 1].meet = true; dangers.push({ kind: 'meet', county, text: `Встреча: ${foe.owner} ≈ ${numRu(foe.men)} на ${q.days}-й день` }); }
  dangers.forEach((d, i) => { d.row = dangers.slice(0, i).filter((x) => x.county === d.county).length; });
  const col = REL.mine.fill;
  S.map.preview = { army: a.id, to: county, path, days: q.days, dangers, color: col, label: q.days + ' дн.' };
  if (S.map.reach) S.map.reach.hover = county;
  S.map.dirty = true;
  sel.to = county; sel.q = q;
  // цель за краем видимой полосы — вписать войско и цель вместе (слои учтены)
  const dst = S.map.anchor(county), pa = S.map.armyPos.get(a.id);
  const sp = S.map.screenOf(county);
  if (dst && pa && sp && (sp[0] < 30 || sp[0] > S.map.w - 30 || sp[1] < S.map.inset.top + 30 || sp[1] > S.map.h - 200)) S.map.fitPoints([dst, [pa.tu, pa.tv]]);
  if (foe) sel.plan = { kind: 'Attack', county, target: foe.id, days: q.days, chance: f ? f.chance : foe.chance, label: `Напасть · ${f ? f.chance : foe.chance} %`, sub: attackSub(foe.owner, q.days, f), alt: { kind: 'Move', label: 'Просто идти' } };
  else if (q.hostile) sel.plan = { kind: 'Siege', county, days: q.days, label: `Осадить · ${q.toName}`, sub: `${q.days} дн. пути · чужая земля`, alt: { kind: 'Move', label: 'Пройти' } };
  else sel.plan = { kind: 'Move', county, days: q.days, label: `Выступить · ${q.days} дн.`, sub: `➝ ${q.toName}`, alt: { kind: 'Defend', label: 'Оборона там' } };
  showHint(null);
  renderCard();
  onboardHint('plan', a);
}
async function planAttack(targetId) {
  const sel = W.sel; const a = sel && armyOf(sel.army); const t = armyOf(targetId);
  if (!a || !t) return;
  await plan(t.loc, { quiet: true });
  if (W.sel !== sel) return;
  const f = await odds(a.id, t.id);
  if (W.sel !== sel) return;
  const ch = f ? f.chance : null;
  const days = sel.plan ? sel.plan.days : null;
  sel.to = t.loc;
  sel.plan = { kind: 'Attack', county: t.loc, target: t.id, days, chance: ch, label: 'Напасть' + (ch != null ? ' · ' + ch + ' %' : ''), sub: attackSub(t.label, days, f) };
  renderCard();
}

async function go(kind) {
  const sel = W.sel; if (!sel || !sel.plan) return false;
  const p = sel.plan; const k = kind || p.kind;
  const cmd = { kind: 'move_army', army: sel.army, order: k, county: p.county };
  if (k === 'Attack' || k === 'Follow') cmd.target = p.target;
  const a = armyOf(sel.army);
  const prevOrder = a ? { order: a.order || 'None', county: a.orderCounty, target: a.orderTarget } : null;
  const ok = await submit(cmd, k === 'Attack' ? 'Войско идёт в атаку' : k === 'Siege' ? 'Войско выступило на осаду' : k === 'Defend' ? 'Войско встаёт в оборону' : `Войско выступило: ➝ ${countyName(p.county)}${p.days ? ', ' + p.days + ' дн.' : ''}`);
  if (ok) { W.lastOrder = { cmd, prev: prevOrder }; clearSel(); onboardHint('moved', a); }
  return ok;
}

// ── Перетаскивание (§3.1): отпустили — приказ сразу, 5 с «Отменить» ──────────────
export const dragHooks = {
  enabled: () => !S.winOpen && !S.sheet && !S.order && !S.rpOpen,
  begin(army) { selectArmy(army, { fly: false }); },
  over(army, county) { if (W.sel && W.sel.army === army) plan(county, { quiet: true }); },
  async drop(army, county) {
    if (!W.sel || W.sel.army !== army || !county) return;
    const a = armyOf(army);
    if (!a || county === a.loc) { clearSel(); return; }
    if (W.sel.to !== county) await plan(county, { quiet: true });
    if (!W.sel || !W.sel.plan) { clearSel(); return; }
    const p = W.sel.plan;
    const prev = { order: a.order || 'None', county: a.orderCounty, target: a.orderTarget };
    const cmd = { kind: 'move_army', army, order: p.kind === 'Siege' ? 'Move' : p.kind, county: p.county };
    if (p.kind === 'Attack') cmd.target = p.target;
    const r = await S.host.submit(cmd);
    clearSel();
    if (!r || r.status === 'rejected') { toast((r && r.reason) || 'Сейчас нельзя', 'bad'); return; }
    S.orders = (S.orders || 0) + 1;
    W.undo = { army, prev, at: performance.now() };
    W.lastOrder = { cmd, prev, drag: true };
    toast(`Войско выступило: ➝ ${countyName(p.county)}${p.days ? ' · ' + p.days + ' дн.' : ''}`, 'good', null, { action: { act: 'war-undo', label: 'Отменить' }, ms: 5000, keep: true });
    await S.applyNowWar();
  },
  cancel() { if (W.sel) { S.map.preview = null; S.map.dirty = true; } },
};

// ── Касание карты: печати, булавки, фишка «+N», стяги, поход ─────────────────────
export function onMapTap(t) {
  if (S.winOpen || S.order) return false;
  if (t.battle) { openBattle(t.battle); return true; }
  if (t.pin) { const p = t.pin; toast(p.name + ' — ' + (p.text || ''), 'info', p.kind === 'ruler' ? { person: p.char } : null); return true; }
  if (t.stack) { W.chooser = t.stack; if (!W.sel) selectArmy(t.stack[0], { fly: false, march: false }); renderChooser(t.stack); return true; }
  const sel = W.sel;
  if (sel && sel.march) {
    if (t.army) {
      const a = armyOf(t.army);
      if (t.army === sel.army) { clearSel(); return true; }
      if (a && (a.rel === 'enemy' || a.rel === 'threat')) { planAttack(t.army); return true; }
      if (a && a.rel === 'ally') { (async () => { await plan(a.loc, { quiet: true }); if (W.sel && W.sel.plan) { W.sel.plan = { ...W.sel.plan, kind: 'Follow', target: a.id, label: 'Идти следом', sub: a.label }; renderCard(); } })(); return true; }
      // чужое, но не вражеское войско стоит на пути: касание его стяга — касание графства под ним
      if (a && a.rel !== 'mine' && a.loc) {
        const foe = ((S.st.war && S.st.war.armies) || []).find((x) => x.loc === a.loc && (x.rel === 'enemy' || x.rel === 'threat'));
        if (foe) planAttack(foe.id); else if (sel.to === a.loc && sel.plan) go(); else plan(a.loc);
        return true;
      }
      selectArmy(t.army); return true;
    }
    if (t.county) {
      if (sel.to === t.county && sel.plan) { go(); return true; }
      plan(t.county); return true;
    }
    return true;
  }
  if (t.army) { selectArmy(t.army); return true; }
  if (sel) { clearSel(); }
  return false;
}
function renderChooser(ids) {
  const el = $('#armycard');
  el.innerHTML = `<div class="armycard__pick"><b>Войска здесь</b>${ids.map((id) => { const a = armyOf(id); return a ? `<button class="wchip wchip--${esc(a.rel)}" data-act="war-chip" data-army="${esc(id)}">${miniBanner(a.rel, 22)}<span class="wchip__t"><b>${esc(a.lead ? a.lead.name : a.ownerName)}</b><small>${esc(a.menText || '')}</small></span></button>` : ''; }).join('')}</div>`;
  el.hidden = false;
}

export async function openBattle(b) {
  if (b.phased && b.id != null) { openWindow({ kind: 'battle_start', mode: 'pause', battle: b.id, title: 'Битва' }); return; }
  if (b.logFrom != null) { openWindow({ kind: 'battle_log', from: b.logFrom, title: 'Битва' }); return; }
  toast('Бой идёт: исход будет в летописи', 'info');
}

// ── Кнопки ленты и карточки ─────────────────────────────────────────────────────
function meTarget() {
  const w = S.st && S.st.war; if (!w || !w.me) return null;
  if (w.me.army) return { army: w.me.army };
  return { county: w.me.county };
}
// Список людей для полководца или знати: родня и двор правителя (взрослые мужчины), сам правитель — для полководца.
async function pickPerson(el, cmd, where) {
  const box = el && el.closest('#sheet-body') ? el.closest('#sheet-body').querySelector(`.wpick[data-pick=${where}]`) : null;
  if (!box) return;
  if (!box.hidden && box.dataset.cmd === JSON.stringify(cmd)) { box.hidden = true; return; }
  const [me, circle] = await Promise.all([S.host.query('character', {}).catch(() => null), S.host.query('rp.court_circle', {}).catch(() => null)]);
  const seen = new Set(); const list = [];
  const add = (p, note) => { if (!p || !p.id || seen.has(p.id) || p.alive === false || p.female || (p.age != null && p.age < 16)) return; seen.add(p.id); list.push({ id: p.id, name: p.name, note, key: p.key || p.portrait }); };
  if (me && cmd.kind === 'assign_commander') add({ id: me.id, name: me.name, age: me.age, key: me.key }, 'вы сами');
  for (const c of (circle && circle.circle) || []) add(c.person, c.person.rankRu || c.tagRu || '');
  for (const f of (me && me.family) || []) add(f, (f.role || '').toLowerCase());
  box.dataset.cmd = JSON.stringify(cmd);
  box.innerHTML = list.length ? `<p class="note">${cmd.kind === 'assign_commander' ? 'Кого поставить во главе войска?' : 'Кого взять в знать войска?'}</p>`
    + list.slice(0, 10).map((p) => `<button class="mk-btn mk-btn--secondary wpick__p" data-act="war-pick" data-char="${esc(p.id)}" data-cmd="${esc(JSON.stringify(cmd))}"><b>${esc(p.name)}</b>${p.note ? ` <small>${esc(p.note)}</small>` : ''}</button>`).join('')
    : '<p class="note">При дворе нет взрослых мужчин, кого можно поставить.</p>';
  box.hidden = false;
  box.scrollIntoView({ block: 'nearest' });
}

export const WAR_ACT = {
  ...WHOIS_ACT,
  'war-strip'(d) { W.open = d.on === '1'; afterState(S.st); },
  'war-me'() {
    const t = meTarget(); if (!t) return;
    if (t.army) { S.map.focusArmy(t.army); const a = armyOf(t.army); if (a) S.map.highlight = { id: a.id, until: performance.now() + 1600 }; }
    else S.map.focusId(t.county);
    onboardHint('me');
  },
  'war-foe'() {
    const foes = W.foes || []; if (!foes.length) { toast('Врагов не видно', 'info'); return; }
    W.foeIx = (W.foeIx + 1) % foes.length;
    const a = foes[W.foeIx];
    S.map.focusArmy(a.id);
    S.map.highlight = { id: a.id, until: performance.now() + 2400 };
    S.map.dirty = true;
    onboardHint('foe', a);
  },
  'war-fit'() {
    const w = S.st.war; const pts = [];
    for (const a of w.armies) if (a.rel === 'mine' || a.rel === 'enemy' || a.rel === 'threat') { const p = S.map.armyPos.get(a.id); if (p) pts.push([p.tu, p.tv]); }
    if (!pts.length) { const mine = S.st.map.counties.filter((c) => c.mine).map((c) => c.id); S.map.fit(mine); return; }
    S.map.fitPoints(pts);
  },
  'war-help'() { W.advice = !document.body.classList.contains('is-advice'); document.body.classList.toggle('is-advice', W.advice); renderStrip(S.st); layout(); },
  'war-chip'(d) { selectArmy(d.army); },
  async 'war-go'(d) { await go(d.kind || null); },
  'war-cancel'() { clearSel(); },
  async 'war-roster'(d) { const id = d.army || (W.sel && W.sel.army); clearSel(); await openSheet('army', id); },
  async 'war-undo'(d, el) {
    const t = el && el.closest('.toast'); if (t) t.remove();
    const u = W.undo; if (!u) return;
    W.undo = null;
    const cmd = { kind: 'move_army', army: u.army, order: u.prev.order || 'None' };
    if (u.prev.county) cmd.county = u.prev.county;
    if (u.prev.target) cmd.target = u.prev.target;
    W.lastUndo = cmd;
    await submit(cmd, 'Приказ отменён');
  },
  async 'war-disband'(d) { clearSel(); await S.ACT.disband({ army: d.army }); },
  async 'win-raise'() { openWindow({ kind: 'raise_preview', title: 'Созыв' }); },
  'war-unit'(d, el) {
    if (!el) return;
    const grid = el.closest('.ugrid');
    if (grid && grid.classList.contains('is-split')) { // режим «Разделить»: касание отмечает карту
      if (!d.unit) return;
      el.classList.toggle('is-picked');
      const n = grid.querySelectorAll('.ucard.is-picked').length;
      const b = document.querySelector('#sheet-body [data-act=war-split]');
      if (b) { b.hidden = !n; b.textContent = 'Отделить отмеченные (' + n + ')'; }
      return;
    }
    el.classList.toggle('is-open');
  },
  // Полководец и знать (команды 43, 58): выбор из своего круга — родня и двор; проверки делает хост
  async 'war-assign'(d, el) { await pickPerson(el, { kind: 'assign_commander', army: d.army }, 'lead'); },
  async 'war-noble'(d, el) { await pickPerson(el, { kind: 'assign_noble', army: d.army, slot: Number(d.slot) }, 'noble'); },
  async 'war-pick'(d) {
    const cmd = JSON.parse(d.cmd);
    cmd.character = d.char;
    if (await submit(cmd, cmd.kind === 'assign_commander' ? 'Полководец назначен' : 'Знатный при войске')) { W.armyQ.clear(); await refreshSheet(); }
  },
  async 'war-noble-off'(d) {
    if (await submit({ kind: 'assign_noble', army: d.army, slot: Number(d.slot), character: null }, 'Место в знати свободно')) { W.armyQ.clear(); await refreshSheet(); }
  },
  async 'war-merge'(d) {
    if (await submit({ kind: 'merge_armies', army: d.army, other: d.other }, 'Войска соединены')) { W.armyQ.clear(); await refreshSheet(); }
  },
  'war-split-mode'(d, el) {
    const grid = document.querySelector('#sheet-body .ugrid'); if (!grid) return;
    const on = grid.classList.toggle('is-split');
    el.textContent = on ? 'Отмена' : 'Разделить';
    if (!on) { grid.querySelectorAll('.is-picked').forEach((x) => x.classList.remove('is-picked')); const b = document.querySelector('#sheet-body [data-act=war-split]'); if (b) b.hidden = true; }
    else toast('Отметьте карты, которые уйдут в новое войско', 'info');
  },
  async 'war-split'(d) {
    const units = [...document.querySelectorAll('#sheet-body .ugrid .ucard.is-picked')].map((x) => Number(x.dataset.unit)).filter((x) => x > 0);
    if (!units.length) return;
    if (await submit({ kind: 'split_army', army: d.army, units }, 'Войско разделено')) { W.armyQ.clear(); await refreshSheet(); }
  },
  async 'war-tale'() { closeSheet(); openWindow({ kind: 'battle_tale', title: 'Сказание: Эшдаун, 871' }); },
  // стол «Колонны» (спецификация 22, пакет 1): сказание на одной Колонне и проба боя на трёх
  'line-tale'() { closeSheet(); openWindow({ kind: 'line_battle', tale: 'winchester_860', title: 'Сказание: Винчестер, 860' }); },
  'line-trial'() { closeSheet(); openWindow({ kind: 'line_battle', tale: 'trial', title: 'Проба боя' }); },
};
export { esc };
