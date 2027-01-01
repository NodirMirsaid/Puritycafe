// Зов на странице (23 «Игрок ведёт войну» §2.2, §7.3, §8.1–8.2; договор — MUSTER-CONTRACT.md, образец — muster-sample.json).
// Только показ того, что прислал ведущий: сколько людей, за сколько дней, на сколько хватит казны и можно ли звать, считает он.
// Нет ключа (прежний ведущий) — здесь ничего не рисуется, окна и вести остаются прежними.
//   • блок сил и кнопки зова для существующих окон: «Война!», «Враг у границы», смерть правителя, Весть о вступлении, созыв;
//   • вопрос «Объявить войну?» с тремя ответами;
//   • знак «⚑ Созвать» на Ратной ленте (map.me.muster), и на свёрнутой;
//   • весть с кнопкой: висит, пока действует её keepWhile; одна на экране; над столом боя — значок;
//   • «Созвать подмогу» на итоге боя (battle_report.musterAgain).
// Новых окон и остановок времени здесь нет.
import { S, $, esc, num, dec, toast, submit, openWindow, closeWindow } from '../app.js';
import { moreHtml, splitLead } from '../lead.js';

const plural = (n, [one, few, many]) => { const a = Math.abs(n) % 10, b = Math.abs(n) % 100; return a === 1 && b !== 11 ? one : a >= 2 && a <= 4 && (b < 12 || b > 14) ? few : many; };
const nRu = (n, forms) => num(n) + '\u00a0' + plural(Math.round(n), forms);
const DAYS = ['день', 'дня', 'дней'], MONTHS = ['месяц', 'месяца', 'месяцев'], MEN = ['воин', 'воина', 'воинов'];
const has = (v) => v != null && v !== '';
const dot = (t) => { const s = String(t || '').trim(); return !s || /[.!?…]$/.test(s) ? s : s + '.'; };
const capital = (t) => { const s = String(t || ''); return s ? s[0].toUpperCase() + s.slice(1) : s; };

// ── Предложение ведущего ────────────────────────────────────────────────────────
/** Вариант зова «все»: в И1а он один (near и list — позже). */
const allOf = (o) => ((o && o.options) || []).find((x) => x.who === 'all') || null;
/** Предложение есть, и звать можно. */
export const canCall = (o) => !!o && !o.error && o.can !== false && !!allOf(o);
/** Ответ muster_offer: короткая форма из события, недостающие ключи — из запроса. Запрос неизвестен — одна короткая форма. */
export async function offerOf(short, args) {
  const full = S.host ? await S.host.query('muster_offer', args || {}).catch(() => null) : null;
  const ok = full && !full.error && typeof full === 'object' ? full : null;
  return short ? { ...(ok || {}), ...short } : ok;
}

// ── Строки ──────────────────────────────────────────────────────────────────────
function foeRu(e, { far = true } = {}) {
  if (!e) return '';
  const where = has(e.whereRu) ? ', ' + e.whereRu : '';
  const men = e.known !== false && e.men != null ? `У врага <b>${nRu(e.men, MEN)}</b>${esc(where)}.` : has(e.menTextRu) ? esc(dot(e.menTextRu)) + (where ? ' ' + esc(dot(capital(e.whereRu))) : '') : '';
  const march = has(e.marchOnRu) ? esc(dot(e.marchOnRu)) : far && e.daysToUs != null ? (e.daysToUs > 0 ? `До нас ${nRu(e.daysToUs, DAYS)} пути.` : 'Он уже у наших земель.') : '';
  return [men, men ? restRu(e) : '', march].filter(Boolean).join(' ');
}
/** Названное число — не всё, что есть у врага: так говорит ведущий (enemy.restRu), страница только показывает. */
const restRu = (e) => (e && has(e.restRu) ? esc(dot(e.restRu)) : '');
function oursRu(o, { home = false } = {}) {
  const f = o.field, h = o.home, out = [];
  if (f && f.men != null) out.push(f.men > 0 ? `У нас в поле <b>${num(f.men)}</b>` : 'В поле никого');
  if (h && h.men != null) out.push(home ? `дома <b>${num(h.men)}</b>` : h.men > 0 ? 'остальные дома' : 'дома никого');
  let t = out.length ? out[0] + (out[1] ? (home ? ', ' + out[1] : '. ' + capital(out[1])) : '') + '.' : '';
  if (h && has(h.absentRu)) t += ' ' + esc(dot(capital(h.absentRu)));
  return t;
}
const line = (cls, icon, html) => (html ? `<p class="mforce__l mforce__l--${cls}"><i aria-hidden="true">${icon}</i><span>${html}</span></p>` : '');
/** Блок сил «у врага / у нас». Чисел нет ни у одной стороны — готовая строка ведущего textRu. */
export function forcesHtml(o, opt = {}) {
  const foe = opt.foe === false ? '' : foeRu(o.enemy, opt), us = oursRu(o, opt);
  const body = line('foe', '⚔', foe) + line('us', '⚑', us) || (has(o.textRu) ? `<p class="mforce__l"><span>${esc(o.textRu)}</span></p>` : '');
  return body ? `<div class="mforce">${body}</div>` : '';
}
const daysRu = (x) => (x.lastDays != null ? (x.lastDays > 0 ? `Все придут за ${nRu(x.lastDays, DAYS)}.` : 'Все придут сегодня.') : '');
const purseRu = (x) => (has(x.purseRu) ? dot(x.purseRu) : x.monthsAffordable != null ? (x.monthsAffordable > 0 ? `Казны хватит на ${nRu(x.monthsAffordable, MONTHS)}.` : 'Казны не хватит и на месяц.') : '');
const label = (x) => x.nameRu || 'Созвать всех';
/** Главная кнопка зова: сколько придёт, за сколько дней, на сколько хватит казны. */
function callBtn(o, act, data = {}) {
  const x = allOf(o); if (!x) return '';
  const no = o.can === false;
  const sub = no ? [o.whyNotRu || 'Сейчас нельзя'] : [daysRu(x), purseRu(x)];
  return `<button class="mk-btn mk-btn--block mk-btn--primary mcall" data-act="${act}" data-who="all"${Object.entries(data).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('')}${no ? ' disabled' : ''}><span class="btn__label"><b class="mcall__t">${esc(label(x))}${x.men != null ? ' · ' + num(x.men) : ''}</b>${sub.filter(Boolean).map((t) => `<span class="mk-btn__reason">${esc(t)}</span>`).join('')}</span></button>`;
}
/** Предупреждения ведущего к зову — на виду: о них надо знать до касания. */
function warnHtml(o) {
  const x = allOf(o) || {};
  return [x.warnRu, o.harvestRu].filter(has).map((t) => `<p class="note mwarn"><i aria-hidden="true">!</i> ${esc(t)}</p>`).join('');
}
/** Что ещё стоит знать — под «Подробнее»: плата в месяц, срок службы, припас, полный текст вести. */
function detailHtml(o, rest = '', extra = '') {
  const x = allOf(o) || {}, rows = [];
  if (x.goldPerMonth != null) rows.push(`Плата войску — ${dec(x.goldPerMonth)} зол. в месяц${o.incomeMonth != null ? ' при доходе ' + dec(o.incomeMonth) : ''}${o.treasury != null ? '; в казне ' + num(o.treasury) : ''}.`);
  if (x.firstDays != null && x.firstDays !== x.lastDays) rows.push(`Первые подойдут через ${nRu(x.firstDays, DAYS)}.`);
  for (const t of [o.serveRu, x.supplyRu, rest]) if (has(t)) rows.push(t);
  const inner = rows.map((t) => `<p class="note">${esc(t)}</p>`).join('') + extra;
  return inner ? moreHtml(inner, { cls: 'mmore' }) : '';
}
const plain = (text, act, data = {}) => `<button class="mk-btn mk-btn--secondary" data-act="${act}"${Object.entries(data).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('')}>${esc(text)}</button>`;
const textHtml = (t) => (has(t) ? `<p class="win__text">${esc(t)}</p>` : '');

// ── Части окон (screens.js собирает из них существующие окна) ─────────────────────
/** «Война!»: кто объявил, чего хотят, силы, срок и цена; «Созвать всех», «О войне», «Позже». */
export async function warWindow(e) {
  if (!e.muster) return null;
  const o = await offerOf(e.muster, e.war ? { war: e.war } : {});
  if (!allOf(o)) return null;
  const { lead, rest } = splitLead(e.text, 8);
  return {
    html: textHtml(lead) + (has(o.stakeRu) ? `<p class="mstake">Чего хотят: ${esc(dot(o.stakeRu))}</p>` : '') + forcesHtml(o) + warnHtml(o) + detailHtml(o, rest),
    // у «Позже» нет data-auto, как и в прежнем окне: автоигра проверок по-прежнему зовёт знамёна, а не откладывает
    actions: callBtn(o, 'raise-close') + `<div class="mrow">${plain('О войне', 'win-open', { sheet: 'war', target: e.war })}${plain('Позже', 'win-close')}</div>`,
  };
}
/** «Враг у границы»: те же силы; зов — главная кнопка, пока ведущий его предлагает, иначе прежние «Показать / Дальше». */
export async function nearWindow(e) {
  if (!e.muster) return null;
  const o = await offerOf(e.muster, e.war ? { war: e.war } : {}), call = o.show !== false && canCall(o);
  const numbers = !!(o.enemy && o.enemy.known !== false && o.enemy.men != null);
  return {
    html: (numbers ? '' : textHtml(e.text)) + forcesHtml(o, { foe: numbers }) + (call ? warnHtml(o) : '') + detailHtml(o, numbers ? e.text : ''),
    actions: (call ? callBtn(o, 'raise-close') : '') + `<div class="mrow">${call ? plain('Показать', 'win-show', { county: e.county }) : `<button class="mk-btn mk-btn--primary" data-act="win-show" data-county="${esc(e.county)}">Показать</button>`}${plain('Дальше', 'win-close', { auto: 1 })}</div>`,
  };
}
/** Смерть правителя при идущей войне: чья война досталась, силы и зов; продолжить правление можно и без него. */
export function heirPart(e, next) {
  const o = e.muster; if (!o) return null;
  const call = o.show !== false && canCall(o);
  return {
    html: `<div class="mheir">${has(o.causeRu) ? `<p class="mstake">${esc(dot(o.causeRu))}</p>` : ''}${forcesHtml(o, { home: !call, far: false })}${call ? warnHtml(o) : ''}</div>`,
    actions: call ? callBtn(o, 'muster-heir', next) : '',
  };
}
/** Созыв по знаку на ленте: сколько, когда, почём; список широв — под «Подробнее», кнопка закреплена внизу. */
export async function callWindow(listHtml) {
  const o = await offerOf(null, {});
  if (!allOf(o)) return null;
  return {
    html: forcesHtml(o) + warnHtml(o) + detailHtml(o, '', listHtml),
    actions: callBtn(o, 'raise-close') + `<div class="mrow">${plain('Позже', 'win-close', { auto: 1 })}</div>`,
  };
}

/**
 * Лист войны (кнопка «О войне» в окне «Война!»): пока ведущий предлагает зов, та же кнопка стоит и в листе —
 * с людьми, сроком и ценой. Нового окна нет; предложения нет или война чужая — пустая строка.
 */
export async function sheetCall(war) {
  if (!sign(S.st)) return '';
  const o = await offerOf(null, war ? { war } : {});
  return o && o.show !== false && canCall(o) ? `<div class="msheet">${callBtn(o, 'raise')}</div>` : '';
}

// ── Весть двора с вариантом вступления в войну ─────────────────────────────────────
const joins = (list) => (Array.isArray(list) ? list : []).map((o, i) => ({ i: o.index != null ? o.index : i, o })).filter((x) => x.o && x.o.muster && x.o.musterOptionRu && canCall(x.o.muster));
/** Под вариантом вступления — строка сил и второй ответ «Вступить и созвать всех». page — окно Вести, обоих видов. */
export async function eventPart(page, e) {
  let list = joins(e.options);
  if (!list.length) { const all = await S.host.query('events', {}).catch(() => null); list = joins(((Array.isArray(all) ? all : []).find((x) => x.instance === e.instance) || {}).options); }
  for (const { i, o } of list) {
    const was = page.querySelector(`.rp-opt[data-index="${i}"]`) || page.querySelectorAll('.mk-option')[i];
    if (!was) continue;
    const x = allOf(o.muster), box = document.createElement('div');
    box.className = 'mjoin';
    // Весть держит предел слов (text-budget.json, event): под вариантом — люди и срок; о казне — только когда её не хватит
    box.innerHTML = `<button type="button" class="mk-btn mk-btn--secondary mk-btn--block mjoin__b"><span class="btn__label"><b>${esc(o.musterOptionRu)}${x.men != null ? ' · ' + num(x.men) : ''}</b><span class="mk-btn__reason">${esc([daysRu(x), x.monthsAffordable != null && x.monthsAffordable <= 0 ? purseRu(x) : ''].filter(Boolean).join(' '))}</span></span></button>`;
    box.firstChild.addEventListener('click', () => { if (was.disabled) return; join = e.instance; was.click(); });
    was.after(box);
  }
}
let join = null, later = null;
/** Ответ на Весть принят: следом — зов (команда 21). Война ещё не началась и зов отвергнут — он уйдёт, когда ответ исполнится. */
export async function afterChoice(instance) {
  if (join == null || String(join) !== String(instance)) return;
  join = null;
  const r = await S.host.submit({ kind: 'raise_army', who: 'all' }).catch(() => null);
  if (r && r.status === 'queued') { S.orders = (S.orders || 0) + 1; toast('Знамёна созваны', 'good', null, { keep: true, ms: 5000 }); } else later = { date: S.st && S.st.date };
}
/** Отказ варианта (ответ на Весть не принят) — зов за ним не идёт. */
export const forgetJoin = () => { join = null; };

// ── «Объявить войну?» ─────────────────────────────────────────────────────────────
/** Тот же вопрос, что и раньше, с тремя ответами: 'all' — объявить и созвать, 'only' — только объявить, null — отмена. */
export function askDeclare(o) {
  const x = allOf(o), e = o.enemy || {};
  if (window.__mkAutoConfirm) return Promise.resolve('all');
  return new Promise((resolve) => {
    const foe = e.known !== false && e.men != null ? `У них <b>${nRu(e.men, MEN)}</b>.` : has(e.menTextRu) ? esc(dot(e.menTextRu)) : '';
    const box = document.createElement('div');
    box.className = 'mk-confirm';
    box.innerHTML = `<article class="win mk-vellum win--muster mask" role="dialog" aria-modal="true" aria-label="Объявить войну?"><h2 class="win__title">Объявить войну?</h2>
      <div class="mforce">${line('foe', '⚔', [has(e.nameRu) ? 'Враг — ' + esc(dot(e.nameRu)) : '', foe, foe ? restRu(e) : ''].filter(Boolean).join(' '))}${line('us', '⚑', oursRu(o, { home: true }))}</div>${warnHtml(o)}
      <p class="mstake">Отступить без потерь будет нельзя.</p>
      <div class="win__actions"><button class="mk-btn mk-btn--primary mk-btn--block mcall" data-ok="all"><span class="btn__label"><b class="mcall__t">Объявить и созвать всех</b><span class="mk-btn__reason">${esc([daysRu(x), purseRu(x)].filter(Boolean).join(' '))}</span></span></button>
      <div class="mrow"><button class="mk-btn mk-btn--secondary" data-only>Только объявить</button><button class="mk-btn mk-btn--secondary" data-no>Отмена</button></div></div></article>`;
    const done = (v) => { box.remove(); resolve(v); };
    box.addEventListener('click', (ev) => {
      ev.stopPropagation();
      if (ev.target === box || ev.target.closest('[data-no]')) done(null);
      else if (ev.target.closest('[data-ok]')) done('all');
      else if (ev.target.closest('[data-only]')) done('only');
    });
    document.body.append(box);
  });
}

// ── Знак на Ратной ленте ───────────────────────────────────────────────────────────
const sign = (st) => { const m = st && st.map && st.map.me && st.map.me.muster; return m && m.show ? m : null; };
const PULSE_MS = 3600; // три вспышки; лента перерисовывается каждый день, поэтому вспышки продолжаются с того же места
let pulseAt = 0;
export function signChip(st) {
  const m = sign(st); if (!m) { pulseAt = 0; return ''; }
  const t = performance.now();
  if (!m.pulse) pulseAt = 0; else if (!pulseAt) pulseAt = t;
  const on = m.pulse && t - pulseAt < PULSE_MS;
  return `<button class="wmust${on ? ' is-pulse' : ''}"${on ? ` style="animation-delay:-${Math.round(t - pulseAt)}ms"` : ''} data-act="muster-sign" aria-label="Созвать. ${esc([m.causeRu, m.homeMen != null ? 'дома ' + num(m.homeMen) : ''].filter(Boolean).join(', '))}"><b><i aria-hidden="true">⚑</i> Созвать</b>${m.homeMen != null ? `<small>${num(m.homeMen)} дома</small>` : ''}</button>`;
}

// ── Весть с кнопкой ────────────────────────────────────────────────────────────────
const ALIVE = { muster: (st) => !!sign(st) };
/** Действует ли ещё весть: условие называет ведущий (keepWhile), страница его только смотрит. */
const alive = (ev) => { const f = ALIVE[(ev && ev.keepWhile) || 'muster']; return !!f && f(S.st); };
/** Весть зовёт созвать: в очереди она — угроза (calm.js). */
export const isCall = (ev) => !!(ev && ev.muster);
/** На экране висит весть с кнопкой (в войне прочие вести идут в ленту «Последние вести»). */
export const noteUp = () => !!$('#musternote');
/**
 * Число на кнопке вести — сколько людей дома сейчас: весть лежит долго, а дома за это время прибывает (вернулись разбитые)
 * и убывает. Свежее число ведущий шлёт каждый день со знаком (map.me.muster.homeMen); нет его — число самой вести.
 */
const noteGo = (ev) => { const x = allOf(ev.muster), m = sign(S.st), men = m && m.homeMen != null ? m.homeMen : x.men; return label(x) + (men != null ? ' · ' + num(men) : ''); };
function dropNote() { const n = $('#musternote'); if (n) n.remove(); document.body.classList.remove('has-musternote'); }
/** Показать весть с кнопкой. false — предложение уже умерло или кнопки нет: показать обычной вестью. */
export function showNote(text, tone, ev) {
  if (!isCall(ev) || !canCall(ev.muster) || !alive(ev)) return false;
  dropNote(); // таких вестей не больше одной: старая уже лежит в «Последних вестях»
  const el = document.createElement('div');
  el.id = 'musternote'; el.className = 'mcry mcry--' + tone; el.setAttribute('role', 'status');
  el.dataset.text = text;
  el._ev = ev;
  el.innerHTML = `<span class="mcry__ic" aria-hidden="true">⚑</span><button type="button" class="mcry__t"${ev.county ? ` data-act="muster-note" data-county="${esc(ev.county)}"` : ' data-act="muster-note"'}>${esc(text)}</button>
    <button type="button" class="mk-btn mk-btn--primary mcry__go" data-act="muster-call">${esc(noteGo(ev))}</button>
    <button type="button" class="mcry__x" data-act="muster-hush" aria-label="Закрыть весть">×</button>`;
  $('#game').append(el);
  document.body.classList.add('has-musternote');
  placeNote();
  return true;
}
function placeNote() { const n = $('#musternote'); if (n) document.body.style.setProperty('--mcry-h', n.offsetHeight + 'px'); }

/** На каждом состоянии: жива ли весть, не пора ли отправить отложенный зов. */
export function musterTick(st) {
  const n = $('#musternote');
  if (n && !alive(n._ev)) dropNote();
  else if (n) { const b = n.querySelector('.mcry__go'), t = noteGo(n._ev); if (b && b.textContent !== t) b.textContent = t; }
  for (const e of st.events || []) if (e.kind === 'battle_report' && e.musterAgain) again = { battle: String(e.battle), logFrom: e.logFrom, ev: e };
  if (later && st.date !== later.date) {
    later = null;
    S.host.submit({ kind: 'raise_army', who: 'all' }).then((r) => { if (r && r.status === 'queued') { S.orders = (S.orders || 0) + 1; toast('Знамёна созваны', 'good', null, { keep: true, ms: 5000 }); } else toast((r && r.reason) || 'Созвать не вышло', 'bad'); }, () => {});
  }
}
export function musterReset() { dropNote(); join = null; later = null; again = null; pulseAt = 0; }

// ── Итог проигранного боя ──────────────────────────────────────────────────────────
let again = null; // последний итог, который прислал ведущий (событие battle_report)
const againOf = (e, T) => {
  const rep = T && T.drv && T.drv.report, id = T && T.drv && T.drv.id;
  if (e.musterAgain) return e;
  if (again && ((id != null && String(id) === again.battle) || (e.logFrom != null && e.logFrom === again.logFrom))) return again.ev;
  return rep && rep.musterAgain && e.kind !== 'battle_log' ? rep : null;
};
function againHtml(src) {
  const m = src.musterAgain, x = canCall(src.muster) ? allOf(src.muster) : null;
  return `<div class="mrep"><p>${esc(m.textRu || '')}</p><button type="button" class="mk-btn mk-btn--primary" data-act="muster-again"><span class="btn__label"><b>Созвать подмогу</b>${x && daysRu(x) ? `<span class="mk-btn__reason">${esc(daysRu(x))}</span>` : ''}</span></button></div>`;
}
/** Стол рисует себя сам (war/line/table.js); на его итоге, над кнопками, встаёт строка зова. */
export function reportPart(node, e) {
  if (!node || !/^battle_(start|report|log)$/.test(e.kind)) return;
  const put = () => {
    if (!alive({ keepWhile: 'muster' })) return;
    const ln = node.matches('.ln') ? node : node.querySelector('.ln'), foot = ln ? ln.querySelector('.ln-report + .ln-foot') : node.querySelector('.win__actions, .rt__foot') || null;
    if ((ln && !foot) || node.querySelector('.mrep')) return;
    const src = againOf(e, ln && ln._ln); if (!src || !src.musterAgain || !src.musterAgain.show) return;
    if (foot) foot.insertAdjacentHTML('beforebegin', againHtml(src)); else node.insertAdjacentHTML('beforeend', againHtml(src));
    const next = foot && foot.querySelector('.mk-btn--primary'); if (next) next.classList.replace('mk-btn--primary', 'mk-btn--secondary'); // главная кнопка одна
    const rep = ln && ln.querySelector('.ln-report'); if (rep && rep.scrollHeight > rep.clientHeight + 1) rep.classList.add('is-tight');
  };
  put();
  new MutationObserver(put).observe(node, { childList: true, subtree: true });
}

// ── Касания ────────────────────────────────────────────────────────────────────────
const raise = (text) => submit({ kind: 'raise_army', who: 'all' }, text);
export const MUSTER_ACT = {
  'muster-sign'() { openWindow({ kind: 'raise_preview', title: 'Созыв' }); },
  async 'muster-call'() { const ev = ($('#musternote') || {})._ev; if (await raise('Знамёна созваны') && $('#musternote') && $('#musternote')._ev === ev) dropNote(); },
  'muster-hush'() { dropNote(); },
  async 'muster-note'(d) { dropNote(); if (d.county) await S.openSheet('county', d.county); },
  async 'muster-heir'(d) { await raise('Знамёна созваны'); await S.ACT[d.next](d.target ? { target: d.target } : {}); },
  async 'muster-again'(d, el) {
    const ln = el && el.closest('.ln'), out = ln && ln.querySelector('[data-ln=leave]');
    if (out) out.click(); else closeWindow();
    await raise('Подмога созвана');
  },
};
if (typeof window !== 'undefined') window.addEventListener('resize', placeNote);
