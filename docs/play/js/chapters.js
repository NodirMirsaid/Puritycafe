// «Главы» и «Дела» на странице (21 «Завязка» §6): указатель дела над поясом, лист главы, торжественные листы главы,
// весть «Дело сделано» с кнопкой «Забрать» и праздник награды. Только показ: мир меняет одна команда claim_deed.
//   • указатель (#goal) — ровно один: следующее дело, счёт, награда, «Вести меня»; ждёт награда — «Забрать»;
//   • над указателем — строка «Что построить дальше» и приглашение на «Пробу боя» (js/nextbuild.js, 24 §4.6, §5.2);
//   • лист «Главы и дела» (SHEETS.chapters) — все дела, «зачем» и «как», справка «Что было на самом деле», тизер;
//   • смена главы — весть сверху «Глава I окончена: сделано 4 из 6» (24 §2.4), часы идут; касание открывает окно
//     chapter_turn: «Глава окончена» и титульный лист следующей — коротко, списки и справка под «Подробнее».
import { splitLead, moreHtml } from './lead.js';
import { S, $, esc, num, toast, submit, openSheet, closeSheet, openWindow, mk } from './app.js';
import { fold } from './menus/common.js';
import { sfx } from './sfx.js';
import { graduate } from './tutorial.js';
import { NEXT_ACT, nextBuildState, nextBuildReset } from './nextbuild.js';

const reduced = () => typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches;
const AREA_ICON = { land: 'target-county', people: 'emblem-people', war: 'war', dynasty: 'emblem-legacy', faith: 'piety' };
const REWARD = [['prestige', 'Престиж', 'prestige'], ['piety', 'Благочестие', 'piety'], ['gold', 'Золото', 'gold']];

// ── Данные: ответ запроса chapters живёт, пока не сменилась короткая строка состояния st.deeds ──
const D = { q: null, sig: '', at: 0, busy: null, dirty: false, timer: 0, claiming: new Map(), toastFor: new Map(), snap: {}, turn: null, rulerOffered: false, html: '' };

export const allDeeds = (q) => (q ? [...((q.chapter && q.chapter.deeds) || []), ...(q.carried || []), ...((q.evergreen && q.evergreen.deeds) || [])] : []);
const findDeed = (id) => allDeeds(D.q).find((d) => d.id === id) || (D.q && D.q.next && D.q.next.id === id ? D.q.next : null);

/** Свежий ответ chapters (без троттлинга): для листа, окон и после награды. */
export async function freshChapters() {
  if (!S.host || !S.st) return D.q;
  try {
    const q = await S.host.query('chapters', {});
    if (q && !q.error) {
      D.q = q; D.at = performance.now();
      if (q.chapter) D.snap[q.chapter.id] = q.chapter;
      if ((q.counts && q.counts.claimed >= 3) || (q.past || []).length) graduate(); // освоился: «Совет» в войну дальше по кнопке
      for (const [id, t] of D.claiming) { const d = allDeeds(q).find((x) => x.id === id); if (!d || !d.claimable || performance.now() - t > 6000) D.claiming.delete(id); }
    }
  } catch (e) { /* указатель остаётся на прежних данных */ }
  renderGoal();
  return D.q;
}
function schedule() {
  if (D.timer) return;
  const wait = S.running ? Math.max(0, 900 - (performance.now() - D.at)) : 0;
  D.timer = setTimeout(async () => {
    D.timer = 0;
    if (D.busy) { D.dirty = true; return; }
    D.busy = freshChapters();
    await D.busy; D.busy = null;
    if (D.dirty) { D.dirty = false; schedule(); }
  }, wait);
}

/** Новая партия или загрузка: прежние данные дел к новой не относятся. */
export function resetChapters() {
  clearTimeout(D.timer);
  Object.assign(D, { q: null, sig: '', at: 0, dirty: false, timer: 0, snap: {}, turn: null, rulerOffered: false, html: '' });
  D.claiming.clear(); D.toastFor.clear();
  hideGuide();
  nextBuildReset(); // строка «Что построить дальше» живёт у указателя дела (js/nextbuild.js)
  const g = $('#goal'); if (g) { g.hidden = true; g.innerHTML = ''; }
}

/** На каждом состоянии (app.js applyState): указатель, подсказка «как», обновление данных при перемене. */
export function chaptersState(st) {
  const d = st && st.deeds;
  document.body.classList.toggle('has-goal', !!d);
  nextBuildState(st);
  if (!d) { const g = $('#goal'); if (g) g.hidden = true; return; }
  const sig = JSON.stringify([d.chapter, d.claimable, d.open, d.next && d.next.id, d.next && d.next.have]);
  if (sig !== D.sig || !D.q) { D.sig = sig; schedule(); }
  renderGoal();
  guideTick();
}

// ── Награда: значки и слова ──
function rewardHtml(r, cls = '') {
  if (!r) return '';
  const parts = REWARD.filter(([k]) => Number(r[k]) > 0).map(([k, ru, ic]) => `<span class="rw__i"><i class="mk-i mk-i--${ic} mk-i--16" aria-hidden="true"></i>${esc(ru)}&nbsp;+${num(r[k])}</span>`);
  return `<span class="rw ${cls}">${parts.length ? parts.join(' ') : esc(r.textRu || '')}</span>`;
}
/** «годы 867–868», но «год 871»: глава бывает и в один год. */
const yearsRu = (y) => (/\d\D+\d/.test(String(y || '')) ? 'годы ' : 'год ') + String(y || '');
const countRu = (d) => (Number(d.need) > 0 ? `${num(d.have)} из ${num(d.need)}` : num(d.have));
const pctOf = (d) => (d.pct != null ? d.pct : Number(d.need) > 0 ? Math.max(0, Math.min(100, Math.round(100 * d.have / d.need))) : 0);
const bar = (p, cls = '') => `<span class="mbar ${cls}" aria-hidden="true"><i style="width:${Math.max(0, Math.min(100, Math.round(p)))}%"></i></span>`;

/** Дела, награда за которые ждёт (и не забирается прямо сейчас). */
const waiting = (q) => allDeeds(q).filter((x) => x.claimable && !D.claiming.has(x.id));
const sumReward = (list) => { const r = { prestige: 0, piety: 0, gold: 0 }; for (const d of list) for (const k of Object.keys(r)) r[k] += Number(d.reward && d.reward[k]) || 0; r.textRu = REWARD.filter(([k]) => r[k] > 0).map(([k, ru]) => `${ru} +${r[k]}`).join(', '); return r; };

// ── Указатель дела: одна узкая строка над поясом ──
function goalModel() {
  const d = S.st && S.st.deeds; if (!d) return null;
  const q = D.q;
  if (d.claimable > 0 && q) {
    const ready = waiting(q);
    if (ready.length >= 3) return { mode: 'claims', list: ready, n: ready.length, d };
    const c = [q.claimNext, ...ready].find((x) => x && x.claimable && !D.claiming.has(x.id));
    if (c) return { mode: 'claim', deed: c, n: Math.max(1, ready.length), d };
  }
  const nx = d.next; if (!nx) return { mode: 'none', d };
  const full = (q && q.next && q.next.id === nx.id ? q.next : null) || (q ? allDeeds(q).find((x) => x.id === nx.id) : null) || {};
  return { mode: 'next', deed: { ...full, ...nx, pct: Number(nx.need) > 0 ? Math.round(100 * Math.min(nx.have, nx.need) / nx.need) : (full.pct || 0) }, d };
}
function renderGoal() {
  const box = $('#goal'); if (!box) return;
  const m = goalModel();
  if (!m) { box.hidden = true; return; }
  const king = !m.d.chapter || (m.deed && m.deed.evergreen);
  const where = king ? 'Дела короля' : 'Глава ' + (m.d.numeral || '');
  const seal = (inner, extra = '') => `<span class="mk-seal mk-seal--sm goal__seal${extra}" aria-hidden="true">${inner}</span>`;
  let html;
  if (m.mode === 'claims') {
    const sum = sumReward(m.list);
    html = `<button type="button" class="goal__main" data-act="goal-open" aria-label="${esc(`Сделано дел: ${m.n}, награды ждут: ${sum.textRu}. Открыть все дела`)}">
      ${seal('<i class="mk-i mk-i--check"></i>', ' is-ready')}<span class="mbadge goal__n" aria-hidden="true">${m.n}</span>
      <span class="goal__body"><b class="goal__title">Наград ждёт: ${m.n}</b><span class="goal__line">${rewardHtml(sum, 'goal__rw')}</span></span></button>
      <button type="button" class="mk-btn mk-btn--primary goal__go goal__go--claim" data-act="deed-claim-all">Забрать все</button>`;
  } else if (m.mode === 'claim') {
    const x = m.deed;
    html = `<button type="button" class="goal__main" data-act="goal-open" data-deed="${esc(x.id)}" aria-label="${esc(`Дело сделано: ${x.titleRu}. Награда ждёт: ${x.reward.textRu}. Открыть все дела`)}">
      ${seal('<i class="mk-i mk-i--check"></i>', ' is-ready')}${m.n > 1 ? `<span class="mbadge goal__n" aria-label="наград ждёт: ${m.n}">${m.n}</span>` : ''}
      <span class="goal__body"><b class="goal__title">Сделано: ${esc(x.titleRu)}</b><span class="goal__line"><span class="goal__lbl">награда ждёт:</span>${rewardHtml(x.reward, 'goal__rw')}</span></span></button>
      <button type="button" class="mk-btn mk-btn--primary goal__go goal__go--claim" data-act="deed-claim" data-deed="${esc(x.id)}">Забрать</button>`;
  } else if (m.mode === 'next') {
    const x = m.deed;
    html = `<button type="button" class="goal__main" data-act="goal-open" data-deed="${esc(x.id)}" aria-label="${esc(`${where}. Дело: ${x.titleRu}. ${x.progressRu || ''}. ${x.reward ? 'Награда: ' + x.reward.textRu + '. ' : ''}Открыть все дела`)}">
      ${seal(king ? '<i class="mk-i mk-i--prestige"></i>' : esc(m.d.numeral || ''))}
      <span class="goal__body"><b class="goal__title"><span class="goal__k">Дело.</span> ${esc(x.titleRu)}</b><span class="goal__line">${bar(x.pct, 'goal__bar')}<span class="goal__count">${esc(countRu(x))}</span>${x.reward ? rewardHtml(x.reward, 'goal__rw') : ''}</span></span></button>
      <button type="button" class="mk-btn mk-btn--secondary goal__go" data-act="goal-go" data-deed="${esc(x.id)}" aria-label="Вести меня: открыть место, где делается это дело">Вести меня</button>`;
  } else {
    html = `<button type="button" class="goal__main" data-act="goal-open">${seal('<i class="mk-i mk-i--check"></i>')}<span class="goal__body"><b class="goal__title">Все дела сделаны</b><span class="goal__line">откройте список дел</span></span></button>`;
  }
  box.dataset.mode = m.mode;
  if (m.deed) box.dataset.deed = m.deed.id; else delete box.dataset.deed;
  if (html !== D.html) { D.html = html; box.innerHTML = html; }
  box.hidden = false;
}

// ── «Вести меня»: открыть место дела, сказать «как» и подсветить нужную кнопку ──
const firstOnlyOpens = /^Откройте «[^»]+»(?:, вкладку «[^»]+»)?\.\s+/;
const NAV_HINT = {
  'court/witan': ['.seat:has(.seat__idle) .ctask:first-child .ctask__b', '.ctask:first-child .ctask__b'],
  'realm/works': ['.mrow__foot [data-act=build]', '.mhold', '[data-act=build]'],
  'court/diplomacy': ['.crow--ally', '.crow'],
  'realm/vassals': ['.mrow__tap'],
  'realm/treasury': ['.mlink'],
  'armies/': ['[data-act=raise]', '[data-act=open][data-sheet=army]'],
};
let guide = null; // { deed, el, timer, key, opened }
export async function leadTo(id) {
  const deed = findDeed(id) || (await freshChapters(), findDeed(id));
  if (!deed) return;
  const n = deed.nav || {}, A = S.ACT;
  let key = (n.sheet || '') + '/' + (n.tab || '');
  if (S.rpOpen && S.rp) S.rp.closeAll();
  try {
    switch (n.sheet) {
      case 'realm': await A['menu-go']({ sheet: 'realm', tab: n.tab || '' }); break;
      case 'court': await A.open({ sheet: 'court', tab: n.tab || '' }); break;
      case 'armies': await openSheet('armies', ''); break;
      case 'county': { const t = n.target || ((S.st.map.counties.find((c) => c.domain) || {}).id); if (t) await openSheet('county', t, n.tab || 'hold'); break; }
      case 'character':
        // женитьба делается у Свахи: там невесты и кнопка «Сватать», которую называет «как» дела
        if (/«Сватать»/.test(deed.howRu || '')) { await openSheet('matchmaker', n.target || (S.st.map.me && S.st.map.me.char) || ''); key = 'matchmaker/'; } else await A.open({ sheet: 'character', target: n.target || '' });
        break;
      case 'chronicle': await openSheet('chronicle', ''); break;
      default: if (S.sheet) closeSheet(); if (S.map) S.map.fit(S.st.map.counties.filter((c) => c.mine).map((c) => c.id)); break;
    }
  } catch (e) { console.error(e); }
  showGuide(deed, key);
}
function showGuide(deed, key) {
  hideGuide();
  const el = document.createElement('div');
  el.className = 'toast toast--info ch-guide'; el.dataset.keep = '1'; el.setAttribute('role', 'status');
  const how = key === 'matchmaker/' ? 'Это Сваха: здесь невесты. Выберите одну и нажмите «Сватать» — сваты уйдут в тот же день.' : String(deed.howRu || '').replace(firstOnlyOpens, '');
  el.innerHTML = `<span class="mk-manicule ch-guide__hand" aria-hidden="true"></span><span class="toast__t"><b>${esc(deed.titleRu)}</b> <span class="ch-guide__n">${esc(countRu(deed))}</span><br>${esc(how)}</span><button type="button" class="mk-btn mk-btn--icon ch-guide__x" data-act="guide-close" aria-label="Убрать подсказку"><i class="mk-i mk-i--close mk-i--16"></i></button>`;
  $('#toasts').prepend(el);
  const n = deed.nav || {};
  guide = { deed, el, key, words: quoted(how), at: performance.now(), onMap: !n.sheet || n.sheet === 'map' };
  guide.timer = setInterval(guideTick, 400);
  guideTick();
}
export function hideGuide() {
  if (!guide) return;
  clearInterval(guide.timer);
  guide.el.remove();
  document.querySelectorAll('.ch-glow').forEach((x) => x.classList.remove('ch-glow'));
  guide = null;
}
// слова в «кавычках» из «как» — подписи кнопок; названия раздела и вкладки («Откройте «Двор», вкладку «Я»») — не кнопки
const quoted = (s) => [...String(s).matchAll(/(откройте|вкладку|вкладке|раздел|разделе|лист|листе)?\s*«([^»]{3,40})»/gi)].filter((m) => !m[1]).map((m) => m[2].toLowerCase()).map((w) => w.slice(0, Math.max(5, w.length - 2)));
function guideTick() {
  if (!guide) return;
  const fresh = findDeed(guide.deed.id) || guide.deed;
  const age = performance.now() - guide.at;
  // дело сделано, лист закрыли или подсказка на карте отжила своё — уходит
  if (fresh.done || fresh.claimable || (fresh.state && fresh.state !== 'open')
    || (!guide.onMap && age > 1500 && !S.sheet && !S.rpOpen && !S.winOpen) || (guide.onMap && age > 12000)) { hideGuide(); return; }
  if (!guide.el.isConnected) $('#toasts').prepend(guide.el); // вести вытеснили подсказку — она возвращается
  const live = S.st && S.st.deeds && S.st.deeds.next && S.st.deeds.next.id === guide.deed.id ? S.st.deeds.next : fresh;
  const nEl = guide.el.querySelector('.ch-guide__n'), txt = countRu(live);
  if (nEl && nEl.textContent !== txt) nEl.textContent = txt;
  glow();
}
function glow() {
  const root = S.rpOpen ? document.querySelector('#rp-root .rp-layer:last-child') : $('#sheet-body');
  if (!root || !guide) return;
  if (root.querySelector('.ch-glow')) return;
  let hits = [];
  if (guide.words.length) {
    const cand = [...root.querySelectorAll('button, summary')].filter((b) => b.offsetParent !== null && !b.disabled && b.textContent.trim().length <= 48);
    hits = cand.filter((b) => { const t = b.textContent.toLowerCase(); return guide.words.some((w) => t.includes(w)); });
  }
  // запасная отметка — только когда «как» не называет кнопку: иначе она показала бы не ту (не «Залатать стены», а первую стройку)
  if (!hits.length && !guide.words.length) for (const sel of NAV_HINT[guide.key] || []) { try { hits = [...root.querySelectorAll(sel)].filter((b) => b.offsetParent !== null); } catch (e) { hits = []; } if (hits.length) break; }
  hits.slice(0, 3).forEach((b) => b.classList.add('ch-glow'));
}

// ── Награда: команда, печать, числа летят в счётчики, счётчики досчитывают ──
async function claim(id, from) {
  if (!id || D.claiming.has(id)) return;
  D.claiming.set(id, performance.now()); // до первого ожидания: второе касание «Забрать» сюда уже не пройдёт
  const r0 = from && from.isConnected ? from.getBoundingClientRect() : null;
  const before = S.st && S.st.hud ? { prestige: S.st.hud.prestige, piety: S.st.hud.piety, gold: S.st.hud.gold } : null;
  const deed = findDeed(id) || (await freshChapters(), findDeed(id));
  const ok = await submit({ kind: 'claim_deed', deed: id }, null);
  if (!ok) { D.claiming.delete(id); renderGoal(); return; }
  S.claims = (S.claims || 0) + 1;
  D.toastFor.delete(id);
  document.querySelectorAll(`#toasts .toast [data-deed="${CSS.escape(id)}"]`).forEach((b) => b.closest('.toast').remove());
  if (deed) celebrate(deed, before, r0);
  await freshChapters();
  if (S.sheet && S.sheet.kind === 'chapters' && S.refreshSheet) S.refreshSheet();
  offerRuler();
}

/** Все ждущие награды разом: приказы уходят вместе, день проходит один, печать одна — с общей суммой. */
async function claimAll(from) {
  const list = waiting(D.q);
  if (list.length < 2) { if (list[0]) await claim(list[0].id, from); return; }
  if (S.submitting || S.loading) return;
  const now = performance.now();
  list.forEach((d) => D.claiming.set(d.id, now)); // до первого ожидания: второе касание сюда уже не пройдёт
  renderGoal();
  const r0 = from && from.isConnected ? from.getBoundingClientRect() : null;
  const before = S.st && S.st.hud ? { prestige: S.st.hud.prestige, piety: S.st.hud.piety, gold: S.st.hud.gold } : null;
  const taken = [], last = list[list.length - 1];
  for (const d of list) {
    let ok = false;
    try {
      if (d === last) ok = await submit({ kind: 'claim_deed', deed: d.id }, null); // с последним приказом проходит день (если часы стоят)
      else { const r = await S.host.submit({ kind: 'claim_deed', deed: d.id }); ok = !!r && r.status !== 'rejected'; if (ok) S.orders = (S.orders || 0) + 1; }
    } catch (e) { ok = false; }
    if (ok) taken.push(d); else D.claiming.delete(d.id);
  }
  if (!taken.length) { renderGoal(); return; }
  S.claims = (S.claims || 0) + taken.length;
  D.toastFor.clear();
  document.querySelectorAll('#toasts .toast--deed').forEach((x) => x.remove());
  celebrate({ id: 'all', capstone: taken.some((d) => d.capstone), reward: sumReward(taken) }, before, r0);
  await freshChapters();
  if (S.sheet && S.sheet.kind === 'chapters' && S.refreshSheet) S.refreshSheet();
  offerRuler();
}
const HUD_EL = { gold: () => $('#hud-gold'), prestige: () => $('#hud-prestige'), piety: () => $('#hud-prestige') };
const holds = new Map(); // счётчик HUD на время полёта: держим старое число и досчитываем до нового
function setCounter(key, v) {
  const el = HUD_EL[key](); if (!el) return;
  if (key === 'piety') { const s = el.querySelector('small'); if (s) s.textContent = '· ' + num(v); return; }
  const n = el.firstChild; if (n && n.nodeType === 3) n.nodeValue = num(v) + ' ';
}
function holdLoop() {
  const now = performance.now();
  for (const [k, h] of holds) {
    const x = now < h.t0 ? 0 : Math.min(1, (now - h.t0) / h.dur), e = 1 - Math.pow(1 - x, 3);
    setCounter(k, Math.round(h.from + (h.to - h.from) * e));
    if (x >= 1) { holds.delete(k); if (S.st && S.st.hud) setCounter(k, S.st.hud[k]); } // в конце — настоящее число из состояния
  }
  if (holds.size) requestAnimationFrame(holdLoop);
}
function celebrate(deed, before, r0) {
  const layer = document.createElement('div');
  layer.className = 'ch-fx'; layer.setAttribute('aria-hidden', 'true');
  document.body.append(layer);
  const g = $('#goal'), gr = g && !g.hidden ? g.getBoundingClientRect() : null;
  const src = r0 && r0.width ? r0 : gr || { left: innerWidth / 2 - 20, top: innerHeight / 2, width: 40, height: 40 };
  const cx = src.left + src.width / 2, cy = src.top + src.height / 2;
  const still = reduced();
  // печать
  const stamp = document.createElement('div');
  stamp.className = 'ch-stamp' + (deed.capstone ? ' ch-stamp--cap' : '');
  stamp.style.left = Math.max(44, Math.min(innerWidth - 44, cx)) + 'px'; stamp.style.top = cy + 'px';
  stamp.innerHTML = '<span class="mk-seal mk-seal--lg"><i class="mk-i mk-i--check"></i></span><b>Получено</b>';
  layer.append(stamp);
  setTimeout(() => sfx('stamp'), still ? 0 : 170);
  // числа: каждое летит к своему счётчику HUD
  const r = deed.reward || {}; let k = 0, endAt = 0;
  for (const [key, ru, ic] of REWARD) {
    const v = Number(r[key]) || 0; if (!v) continue;
    const target = HUD_EL[key](), tr = target ? target.getBoundingClientRect() : null;
    const delay = still ? 0 : 420 + k * 170, dur = still ? 0 : 760;
    if (before) { holds.set(key, { from: before[key], to: before[key] + v, t0: performance.now() + delay + dur, dur: still ? 0 : 520 }); endAt = Math.max(endAt, delay + dur + 520); }
    if (tr && !still) {
      const fly = document.createElement('span');
      fly.className = 'ch-fly'; fly.innerHTML = `<i class="mk-i mk-i--${ic}"></i>+${num(v)}`;
      fly.style.left = cx + 'px'; fly.style.top = cy + 'px';
      layer.append(fly);
      const dx = tr.left + Math.min(tr.width, 40) / 2 - cx, dy = tr.top + tr.height / 2 - cy;
      const a = fly.animate([
        { transform: 'translate(-50%,-50%) scale(.6)', opacity: 0 },
        { transform: `translate(calc(-50% + ${(k - 0.5) * 36}px), calc(-50% - 54px)) scale(1.25)`, opacity: 1, offset: 0.22 },
        { transform: `translate(calc(-50% + ${dx * 0.55 + (k ? 30 : -30)}px), calc(-50% + ${dy * 0.5}px)) scale(1.1)`, opacity: 1, offset: 0.62 },
        { transform: `translate(calc(-50% + ${dx}px), calc(-50% + ${dy}px)) scale(.7)`, opacity: 0.9 },
      ], { duration: dur, delay, easing: 'cubic-bezier(.3,.1,.3,1)', fill: 'both' });
      const stat = target.closest('.hstat');
      a.onfinish = () => { fly.remove(); if (stat) { stat.classList.remove('is-bump'); void stat.offsetWidth; stat.classList.add('is-bump'); setTimeout(() => stat.classList.remove('is-bump'), 700); } };
      if (!k) setTimeout(() => sfx('coin'), delay + dur - 40);
    } else if (!k) setTimeout(() => sfx('coin'), 260);
    k++;
  }
  if (holds.size) requestAnimationFrame(holdLoop);
  S.lastCelebration = { deed: deed.id, at: performance.now(), flies: k };
  setTimeout(() => layer.remove(), Math.max(1700, endAt + 300));
}

// Нрав и цель жизни короля раньше стояли перед первым ходом; теперь их предлагают после первой взятой награды
async function offerRuler() {
  if (D.rulerOffered || !S.rp || S.autoplay) return;
  D.rulerOffered = true;
  try {
    const c = await S.rp.api.query('rp.character', {});
    if (!c || c.error || c.vow) return;
    setTimeout(() => toast('Посмотрите, каков ваш король, и выберите ему Зарок — цель на всю жизнь.', 'info', null, { action: { act: 'ruler-intro', label: 'Посмотреть' }, ms: 14000, keep: true }), 2400);
  } catch (e) { /* ролевого слоя нет — нечего предлагать */ }
}

// ── События хода: «дело сделано» — вестью с кнопкой, смена главы — одним окном ──
/** true — событие разобрано здесь, общий показ app.js его пропускает. */
export function chapterEvent(e) {
  if (!e || !e.kind) return false;
  if (e.kind === 'deed_done') {
    if (e.mode !== 'off') { D.toastFor.set(e.deed, e); setTimeout(() => deedToast(e, 0), 900); }
    D.sig = ''; // данные дел обновятся на этом же состоянии
    return true;
  }
  if (e.kind === 'chapter_ended' || e.kind === 'chapter_opened') {
    if (!D.turn) { D.turn = {}; queueMicrotask(flushTurn); }
    if (e.kind === 'chapter_ended') { D.turn.ended = e; D.turn.snapshot = D.snap[e.chapter] || null; } else D.turn.opened = e;
    return true;
  }
  return false;
}
// Весть «Дело сделано» не вытесняет итог приказа и подсказку «Время стоит…»: ждёт, пока они уйдут (до 12 с), — «Забрать»
// всё это время уже есть на указателе. Она одна: прежняя уступает новой, счёт ждущих наград — число на указателе.
function deedToast(e, tries) {
  if (D.toastFor.get(e.deed) !== e || D.claiming.has(e.deed)) return; // награду уже забрали (или берут), или дело сделано заново
  const others = [...$('#toasts').children].some((t) => !t.classList.contains('toast--deed') && !t.classList.contains('ch-guide'));
  if ((others || S.winOpen) && tries < 20) { setTimeout(() => deedToast(e, tries + 1), 600); return; }
  if (S.winOpen) return;
  document.querySelectorAll('#toasts .toast--deed').forEach((x) => x.remove());
  D.toastFor.delete(e.deed);
  toast(`Дело сделано: «${e.deedRu}». Награда: ${(e.reward && e.reward.textRu) || ''}`, 'good', { deed: e.deed }, { action: { act: 'deed-claim', label: 'Забрать', data: { deed: e.deed } }, ms: 10000, keep: true });
}
function flushTurn() {
  const t = D.turn; D.turn = null;
  if (!t) return;
  hideGuide();
  document.querySelectorAll('#toasts .toast--deed').forEach((x) => x.remove()); // «Забрать» остаётся на указателе; заголовок листа вести не закрывают
  D.toastFor.clear();
  const e = t.opened || t.ended;
  D.lastTurn = { kind: 'chapter_turn', mode: 'pause', date: e.date, title: t.ended ? `Глава ${t.ended.numeral} окончена` : `Глава ${t.opened.numeral}. ${t.opened.chapterRu}`, ended: t.ended || null, opened: t.opened || null, snapshot: t.snapshot || null };
  // решения смена главы не ждёт: весть сверху, время идёт; лист «Глава окончена» — по касанию и из «Последних вестей»
  toast(t.ended ? `Глава ${t.ended.numeral} окончена: сделано ${num(t.ended.done)} из ${num(t.ended.total)}` : `Глава ${t.opened.numeral}: ${t.opened.chapterRu}`, 'good', { chapterEnd: true }, { ms: 9000 });
}

// ── Торжественные листы ──
/** Титульный лист главы: номер, название, годы, угроза, дела с наградами и одна кнопка. btn — готовая разметка кнопки. */
export function titlePage(ch, deeds, btn, note = '') {
  const el = document.createElement('article');
  el.className = 'chp mk-binding';
  el.setAttribute('aria-label', `Глава ${ch.numeral}. ${ch.titleRu}`);
  const intro = splitLead(ch.introRu, 18);
  el.innerHTML = `<div class="chp__art"></div>
    <header class="chp__head"><span class="mk-seal mk-seal--lg chp__seal" aria-hidden="true">${esc(ch.numeral || '')}</span>
      <p class="chp__kicker">Глава ${esc(ch.numeral || '')}${ch.yearsRu ? ' · ' + esc(yearsRu(ch.yearsRu)) : ''}</p>
      <h1 class="chp__title mk-gilt">${esc(ch.titleRu || '')}</h1></header>
    <div class="chp__sheet mk-vellum">
      <p class="chp__intro">${esc(intro.lead)}</p>
      ${moreHtml(`${intro.rest ? `<p class="chp__intro chp__intro--rest">${esc(intro.rest)}</p>` : ''}
      ${deeds && deeds.length ? `<h2 class="mk-rubric chp__h">Дела этой главы</h2><ol class="chp__deeds">${deeds.map((d) => `<li class="${d.capstone ? 'is-cap' : ''}"><span class="chp__d"><b>${esc(d.titleRu)}</b>${d.capstone ? '<small>главное дело главы</small>' : ''}</span>${rewardHtml(d.reward, 'chp__rw')}</li>`).join('')}</ol>` : ''}
      <p class="chp__note">${esc(note || 'Сделали дело — заберите награду. Не успели к концу главы — наказания нет.')}</p>`, { label: deeds && deeds.length ? `Дела главы: ${deeds.length}` : 'Подробнее' })}
    </div>
    <footer class="chp__foot">${btn}</footer>`;
  el.querySelector('.chp__art').append(mk.plate(ch.plate || 'pl-867-05-witan', { alt: 'Гравюра к главе: ' + (ch.titleRu || ''), settle: true }));
  return el;
}
const plainSource = (s) => String(s || '').replace(/\bs\.\s?a\.\s*/g, 'под годом ');
function historyHtml(list, legend) {
  if (!list || !list.length) return '<p class="note">Справки нет.</p>';
  const lg = Object.fromEntries((legend || []).map((x) => [x.mark, x.textRu]));
  return list.map((h) => `<div class="hist"><p class="hist__t">${esc(h.textRu)}</p>${h.noteRu ? `<p class="hist__n">Оговорка: ${esc(plainSource(h.noteRu))}</p>` : ''}
    <p class="hist__s"><b class="hist__m" aria-hidden="true">${esc(h.reliability)}</b><span>Источник: ${esc(plainSource(h.sourceRu))}. Надёжность ${esc(h.reliability)}${lg[h.reliability] ? ' — ' + esc(lg[h.reliability]) : ''}.</span></p></div>`).join('');
}
function endPage(ended, snapshot, q, hasNext) {
  const past = ((q && q.past) || []).find((p) => p.id === ended.chapter) || {};
  const deeds = ((snapshot && snapshot.deeds) || []).map((d) => { const c = (q.carried || []).find((x) => x.id === d.id); return { ...d, claimable: !!c, state: c ? 'done' : d.claimed ? 'claimed' : d.done ? 'done' : 'missed' }; });
  const done = past.done != null ? past.done : ended.done, total = past.total != null ? past.total : ended.total, missed = past.missed != null ? past.missed : ended.missed;
  const sum = { prestige: 0, piety: 0, gold: 0 };
  for (const d of deeds) if (d.state === 'claimed') for (const k of Object.keys(sum)) sum[k] += Number(d.reward[k]) || 0;
  const el = document.createElement('article');
  el.className = 'chp chp--end mk-binding';
  const waiting = deeds.filter((d) => d.claimable).length;
  el.innerHTML = `<header class="chp__head chp__head--end"><span class="mk-seal mk-seal--lg chp__seal" aria-hidden="true"><i class="mk-i mk-i--check"></i></span>
      <p class="chp__kicker">Глава ${esc(ended.numeral)} окончена</p><h1 class="chp__title mk-gilt">${esc(ended.chapterRu)}</h1>
      <p class="chp__score">Сделано дел: <b>${num(done)} из ${num(total)}</b>${missed ? ` · не успели: ${num(missed)}` : ''}</p></header>
    <div class="chp__sheet mk-vellum">
      ${sum.prestige + sum.piety + sum.gold > 0 ? `<p class="chp__sum">Наград за главу: ${rewardHtml(sum)}</p>` : ''}
      ${waiting ? `<p class="chp__note">Наград ждёт: ${num(waiting)}. Забрать можно и в новой главе.</p>` : ''}
      ${moreHtml(`<h2 class="mk-rubric chp__h">Что вы успели</h2>
      ${deeds.length ? `<ul class="chp__done">${deeds.map((d) => `<li class="is-${d.state}"><i class="mk-i mk-i--${d.state === 'missed' ? 'cross' : 'check'} mk-i--16" aria-hidden="true"></i><span><b>${esc(d.titleRu)}</b><small>${d.state === 'missed' ? 'не успели' : d.claimable ? 'сделано — награда ждёт' : 'сделано, награда получена'}</small></span></li>`).join('')}</ul>` : ''}
      <h2 class="mk-rubric chp__h">Что было на самом деле</h2>
      ${historyHtml((past.history || []).slice(0, 3), q && q.legend)}
      ${(past.history || []).length > 3 ? '<p class="chp__note">Вся справка — в листе «Главы и дела», вкладка «Прошлые главы».</p>' : ''}`, { label: 'Что успели и как было на самом деле' })}
    </div>
    <footer class="chp__foot">${hasNext ? '<button type="button" class="mk-btn mk-btn--primary mk-btn--block" data-chp="next">Дальше — новая глава</button>' : '<button type="button" class="mk-btn mk-btn--primary mk-btn--block" data-act="win-close" data-auto="1">Дальше</button>'}</footer>`;
  return el;
}
const GO_BTN = '<button type="button" class="mk-btn mk-btn--primary mk-btn--block" data-act="win-close" data-auto="1">За дело</button>';
export const CHAPTER_WINDOWS = {
  // смена главы: «Глава окончена» (что успели, что было на самом деле), затем титульный лист новой — одно окно
  async chapter_turn(e) {
    const q = (await freshChapters()) || {};
    const box = document.createElement('div');
    box.className = 'chw';
    const pages = [];
    if (e.ended) pages.push(endPage(e.ended, e.snapshot, q, !!(e.opened && q.chapter)));
    if (e.opened && q.chapter) pages.push(titlePage(q.chapter, q.chapter.deeds, GO_BTN, q.chapter.untilRu ? `Сделали дело — заберите награду. Глава идёт до ${q.chapter.untilRu}; не успели — наказания нет.` : ''));
    if (!pages.length) return null;
    pages.forEach((p, i) => { p.hidden = i > 0; box.append(p); });
    box.addEventListener('click', (ev) => {
      if (!ev.target.closest('[data-chp=next]')) return;
      pages[0].hidden = true; pages[1].hidden = false; pages[1].scrollTop = 0; sfx('page');
    });
    sfx('page');
    return box;
  },
};

// ── Лист «Главы и дела» ──
const STATE_MARK = { open: '<span class="deed__ring"></span>', done: '<span class="mk-seal mk-seal--sm"><i class="mk-i mk-i--seal"></i></span>', claimed: '<i class="mk-i mk-i--check"></i>', missed: '<i class="mk-i mk-i--cross"></i>' };
function deedCard(d, isNext) {
  const state = d.claimable && D.claiming.has(d.id) ? 'claimed' : d.state;
  const acts = state === 'done' ? `<button type="button" class="mk-btn mk-btn--primary mk-btn--block" data-act="deed-claim" data-deed="${esc(d.id)}"><span class="btn__label">Забрать награду<span class="mk-btn__reason">${esc(d.reward.textRu)}</span></span></button>`
    : state === 'open' ? `<button type="button" class="mk-btn mk-btn--secondary mk-btn--block" data-act="deed-lead" data-deed="${esc(d.id)}"><span class="btn__label">Вести меня${isNext ? '<span class="mk-btn__reason">откроется место, где это делается</span>' : ''}</span></button>` : '';
  const stateRu = state === 'claimed' && d.state !== 'claimed' ? 'Награда получена' : d.stateRu;
  const tail = state === 'claimed' && d.evergreen ? '' : d.doneRu && state !== 'open' ? ` · ${esc(d.doneRu)}` : '';
  return `<article class="deed deed--${esc(state)}${d.capstone ? ' deed--cap' : ''}${isNext ? ' is-next' : ''}" data-deed="${esc(d.id)}">
    ${d.capstone ? '<p class="deed__cap"><i class="mk-i mk-i--prestige mk-i--16" aria-hidden="true"></i> Главное дело главы</p>' : ''}
    <header class="deed__head"><span class="deed__mark" aria-hidden="true">${STATE_MARK[state] || ''}</span>
      <div class="deed__t"><b>${esc(d.titleRu)}</b><small><i class="mk-i mk-i--${AREA_ICON[d.area] || 'quill'} mk-i--16" aria-hidden="true"></i>${esc(d.areaRu || '')} · <span class="deed__state">${esc(stateRu)}</span>${tail}${d.evergreen && d.round ? ` · наград взято: ${num(d.round)}` : ''}</small></div></header>
    <div class="deed__prog">${bar(state === 'open' ? pctOf(d) : state === 'missed' ? pctOf(d) : 100)}<span>${esc(d.progressRu || '')}</span></div>
    <p class="deed__rwline"><span>Награда:</span> ${rewardHtml(d.reward)}</p>
    ${moreHtml(`<p class="deed__why"><b>Зачем.</b> ${esc(d.whyRu || '')}</p><p class="deed__how"><b>Как.</b> ${esc(d.howRu || '')}</p>`, { label: 'Зачем и как', cls: 'deed__more', id: 'deed:' + d.id })}
    ${acts ? `<div class="deed__acts">${acts}</div>` : ''}</article>`;
}
export async function chaptersSheet(target, tab, cur) {
  const q = await freshChapters();
  if (!q || !q.enabled) return { title: 'Главы и дела', sub: '', body: '<p class="note">В этой партии глав и дел нет.</p>' };
  const ch = q.chapter, nextId = q.next ? q.next.id : '';
  const nClaim = (list) => (list || []).filter((d) => d.claimable && !D.claiming.has(d.id)).length;
  const badge = (n) => (n ? `<span class="mbadge" aria-label="наград ждёт: ${n}">${n}</span>` : '');
  const tabs = [];
  if (ch) tabs.push(['now', 'Глава ' + ch.numeral, badge(nClaim(ch.deeds) + nClaim(q.carried))]);
  tabs.push(['king', 'Дела короля', badge(nClaim(q.evergreen && q.evergreen.deeds) + (ch ? 0 : nClaim(q.carried)))]);
  if ((q.past || []).length) tabs.push(['past', 'Прошлые главы']);
  // куда открыть: к делу, на которое указали, иначе — к текущей главе
  const focus = cur && cur.prefill && cur.prefill.focus;
  if (focus && !tab) { const fd = allDeeds(q).find((d) => d.id === focus); tab = fd && fd.evergreen ? 'king' : 'now'; }
  if (!tabs.some((t) => t[0] === tab)) tab = tabs[0][0];
  let title = 'Главы и дела', sub = '', body = '';
  const ready = waiting(q);
  const all = ready.length >= 2 && tab !== 'past' ? `<div class="chs__all"><span><b>Наград ждёт: ${ready.length}</b><small>${rewardHtml(sumReward(ready))}</small></span><button type="button" class="mk-btn mk-btn--primary" data-act="deed-claim-all">Забрать все</button></div>` : '';
  const carried = (q.carried || []).length ? `<section class="sec"><h3 class="sec__title">Награды прошлых глав</h3><p class="note">Эти дела сделаны раньше. Награда ждёт.</p>${q.carried.map((d) => deedCard(d, false)).join('')}</section>` : '';
  if (tab === 'now' && ch) {
    title = `Глава ${ch.numeral}. ${ch.titleRu}`;
    sub = `${yearsRu(ch.yearsRu)} · дел сделано ${num(q.counts.done)} из ${num(q.counts.total)}`;
    // Первый экран листа (24 §3.2: не больше 80 слов): первая строка вступления, срок и дела. Остальное вступление и
    // день конца главы — под «Подробнее»; «Зачем и как» каждого дела закрыто, пока его не попросили: что делать, скажет
    // кнопка «Вести меня».
    const intro = splitLead(ch.introRu, 10);
    body += `<div class="chs__top"><div class="chs__art" data-plate="${esc(ch.plate || '')}" data-alt="${esc('Гравюра к главе: ' + ch.titleRu)}"></div><p class="chs__intro">${esc(intro.lead)}</p></div>`;
    body += `<p class="chs__left"><i class="mk-i mk-i--hourglass mk-i--16" aria-hidden="true"></i> До конца главы ${esc(ch.leftRu || '')}. Не успеете — наказания нет.</p>`;
    body += moreHtml((intro.rest ? `<p class="chs__intro">${esc(intro.rest)}</p>` : '') + (ch.untilRu ? `<p class="note">Глава идёт до ${esc(ch.untilRu)}.</p>` : ''), { cls: 'chs__more', id: 'ch:intro:' + ch.id });
    body += all + carried;
    body += `<section class="sec"><h3 class="sec__title">Дела главы</h3>${ch.deeds.map((d) => deedCard(d, d.id === nextId)).join('')}</section>`;
    body += fold('ch:history:' + ch.id, '<span class="mfold__t"><b>Что было на самом деле</b><small>история этих лет и откуда она известна</small></span>', historyHtml(ch.history, q.legend), { cls: 'chs__hist' });
    if (q.teaser) body += `<section class="teaser"><div class="teaser__art" data-plate="${esc(q.teaser.plate || '')}" data-alt="${esc('Гравюра к главе: ' + q.teaser.titleRu)}"></div><div class="teaser__b"><small>Дальше — глава ${esc(q.teaser.numeral)} · годы ${esc(q.teaser.yearsRu)}</small><b>${esc(q.teaser.titleRu)}</b><p>${esc(q.teaser.teaserRu)}</p><p class="note"><i class="mk-i mk-i--lock mk-i--16" aria-hidden="true"></i> ${esc(q.teaser.opensRu)}.</p></div></section>`;
    body += '<p class="chs__again"><button type="button" class="lnk" data-act="prologue-replay">Вся предыстория: пять сцен</button></p>';
  } else if (tab === 'past') {
    title = 'Прошлые главы'; sub = 'что вы успели и что было на самом деле';
    body += q.past.map((p) => `<article class="pastch"><header class="pastch__h"><span class="mk-seal mk-seal--sm" aria-hidden="true">${esc(p.numeral)}</span><div><b>${esc(p.titleRu)}</b><small>${esc(yearsRu(p.yearsRu))} · сделано дел ${num(p.done)} из ${num(p.total)}${p.missed ? ` · не успели ${num(p.missed)}` : ''} · наград взято ${num(p.claimed)}</small></div></header>
      ${fold('ch:history:' + p.id, '<span class="mfold__t"><b>Что было на самом деле</b></span>', historyHtml(p.history, q.legend), { cls: 'chs__hist' })}</article>`).join('');
  } else {
    const ev = q.evergreen || { titleRu: 'Дела короля', introRu: '', deeds: [] };
    title = ev.titleRu; sub = 'не кончаются: взяли награду — дело открылось снова';
    body += `<p class="chs__intro">${esc(ev.introRu || '')}</p>` + all + (ch ? '' : carried) + ev.deeds.map((d) => deedCard(d, d.id === nextId)).join('');
  }
  return {
    title, sub, tabs, tab, body,
    after(root) {
      root.querySelectorAll('[data-plate]').forEach((box) => { if (box.dataset.plate) box.append(mk.plate(box.dataset.plate, { alt: box.dataset.alt || '', settle: false })); });
      if (focus && !cur.focused) {
        cur.focused = true;
        const el = root.querySelector(`.deed[data-deed="${CSS.escape(focus)}"]`);
        if (el) { el.scrollIntoView({ block: 'center' }); el.classList.add('is-focus'); }
      }
    },
  };
}

// ── Действия ──
export const CHAPTER_ACT = {
  ...NEXT_ACT,
  // весть «Глава окончена» и строка в «Последних вестях»: открыть лист смены главы
  'chapter-end'(d, el) { if (el && el.classList && el.classList.contains('toast')) el.remove(); if (D.lastTurn) openWindow({ ...D.lastTurn }); },
  async 'goal-open'(d) { hideGuide(); await openSheet('chapters', '', null, d.deed ? { focus: d.deed } : null); },
  async 'goal-go'(d) { await leadTo(d.deed); },
  async 'deed-lead'(d) { await leadTo(d.deed); },
  async 'deed-claim'(d, el) { await claim(d.deed, el); },
  async 'deed-claim-all'(d, el) { await claimAll(el); },
  'guide-close'() { hideGuide(); },
  async 'ruler-intro'(d, el) { const t = el && el.closest('.toast'); if (t) t.remove(); if (S.rp) await S.rp.openIntro({ onDone: () => {} }); },
};

/** Один раз при запуске страницы: «Совет» рядом с указателем — узкая строка, полный текст по касанию. */
export function initChapters() {
  S.chapters = { data: () => D.q, fresh: freshChapters, leadTo, guide: () => guide };
    const adv = $('#advice'), text = $('#advice-text');
  if (!adv || !text) return;
  adv.addEventListener('click', (e) => { if (!document.body.classList.contains('has-goal') || e.target.closest('button')) return; adv.classList.toggle('is-open'); });
  new MutationObserver(() => { if (text.textContent !== adv.dataset.shown) { adv.dataset.shown = text.textContent; adv.classList.remove('is-open'); } }).observe(text, { childList: true, characterData: true, subtree: true });
}
