// Строка «Что построить дальше» (24 «Тише события» §4.6) и приглашение на «Пробу боя» (24 §5.2). Одна строка у
// указателя дела, прямо над ним (#nextbuild), без окна и без паузы. Только показ: мир меняют прежние приказы (стройку — окно
// подтверждения, пробу боя — её стол; проба на мир не влияет).
//   • «Дальше: Торжище у ворот · 78 зол., задаток 20» и кнопка «Строить» — она открывает готовое подтверждение;
//   • «Дальше: Ров через дорогу · Эксетер · 20 зол.» — малая работа, когда ведущий предлагает её (realm_works.best вида
//     field_work): та же кнопка «Строить» открывает подтверждение с шансом дома;
//   • «Потом: Торжище у ворот · Винчестер · после 1 июля 867» — когда месяц не потянет две постройки сразу (waitOn);
//   • «Копим: Торжище у ворот · 12 из 20 зол., ещё 2 мес.» — когда не хватает на задаток;
//   • «Все места заняты: 3 из 3 · ближайшая стройка готова 1 января 868»;
//   • после первой заказанной постройки — один раз «Проба боя: две минуты за столом. На мир не влияет» с кнопками
//     «Начать» и «×»: отказ — одно касание, больше не предлагается (помнит браузер, как и обучение). Приглашение
//     ждёт, пока часы пойдут и пройдёт три недели: в день заказа игроку хватает «пустите время» и итога приказа;
//   • в войну и при угрозе набега строка прячется: там место приказам войску.
// Данные — запрос realm_works (поле best), его хост уже отдаёт листу «Стройки»; обновление — раз в игровой месяц,
// после своего приказа и когда стройка готова. Зовёт js/chapters.js: nextBuildState (на каждом состоянии) и
// nextBuildReset (новая партия или загрузка).
import { S, $, esc, num } from './app.js';
import { dateRu } from './screens.js';

const KEY = 'mk.play.nextbuild.v1';
const st0 = () => { try { return JSON.parse(localStorage.getItem(KEY) || '{}'); } catch (e) { return {}; } };
const put = (o) => { try { localStorage.setItem(KEY, JSON.stringify(Object.assign(st0(), o))); } catch (e) { /* приватный режим */ } };
/** Проверки и стенды идут без приглашения на пробу (как без пролога и обучения), пока сами не попросят: window.__mkTutorial. */
const robot = () => (typeof navigator !== 'undefined' && navigator.webdriver && !window.__mkTutorial) || S.autoplay;

const N = { q: null, month: '', orders: -1, busy: false, ready: false, html: '', skipped: false, firstDay: null, done: '', doneAt: 0 };
const TRIAL_AFTER_DAYS = 21;
const DONE_MS = 30000; // «Готово: …» стоит в строке столько — без вести над картой (js/calm.js)
/** Готово без вести: «Готово: Ров через дорогу» — второй строкой, пока игрок её не увидел и не начал следующее. */
export function tellBuilt(names) { N.done = names; N.doneAt = performance.now(); if (N.ready) { N.html = ''; render(); } setTimeout(() => { N.html = ''; render(); }, DONE_MS + 50); }
const short = (s) => String(s || '').replace(/\s*\([^)]*\)\s*$/, '');
const peace = (st) => !!st && !st.gameOver && !(st.hud && st.hud.atWar) && !(st.threats || []).length;

/** Первый ответ хоста получен: обучение ждёт его, чтобы показать на строку, а не мимо. */
export const nextBuildReady = () => N.ready;
/** Можно ли прямо сейчас заказать предложенную постройку (строка с кнопкой «Строить» на виду). */
export const nextBuildOffer = () => { const b = $('#nextbuild'); return !!(b && !b.hidden && b.querySelector('[data-act=build], [data-act=field-tile]')); };

async function load(month, orders) {
  N.busy = true;
  try { const q = await S.host.query('realm_works', {}); if (q && !q.error) N.q = q; } catch (e) { /* строка остаётся на прежних данных */ }
  N.month = month; N.orders = orders; N.busy = false; N.ready = true;
  render();
}

function trialWanted(q, st) {
  if (N.skipped || robot() || st0().trial) return false;
  if (!((q.projects || []).length > 0 || (q.queue && q.queue.active > 0))) return false; // первая постройка ещё не заказана
  if (N.firstDay == null) N.firstDay = st.day;
  return st.day - N.firstDay >= TRIAL_AFTER_DAYS;
}

const line = (kicker, title, sub, data, label) => { const done = N.done && performance.now() - N.doneAt < DONE_MS ? 'Готово: ' + N.done : ''; if (done) { sub = '✓ ' + done; label = done + '. ' + label; } return `<button type="button" class="nextb__main"${data} aria-label="${esc(label)}"><span class="nextb__body"><b class="nextb__title"><span class="nextb__k">${esc(kicker)}</span> ${esc(title)}</b><span class="nextb__sub">${esc(sub)}</span></span></button>`; };
const WORKS = ' data-act="menu-go" data-sheet="realm" data-tab="works"';

function model(st) {
  const q = N.q;
  if (!q || !peace(st)) return null;
  if (trialWanted(q, st)) {
    return { mode: 'trial', html: line('Проба боя:', 'две минуты', 'За столом. На мир не влияет', ' data-act="line-trial"', 'Проба боя: две минуты за столом. На мир не влияет. Начать')
      + '<button type="button" class="mk-btn mk-btn--primary nextb__go" data-act="line-trial">Начать</button>'
      + '<button type="button" class="mk-btn mk-btn--icon nextb__x" data-act="trial-skip" aria-label="Не надо: больше не предлагать пробу боя"><i class="mk-i mk-i--close mk-i--16" aria-hidden="true"></i></button>' };
  }
  const b = q.best, w = b && b.kind === 'field_work' ? b.fieldWork : null, o = b && b.quote, max = q.queue ? q.queue.max : 0, active = q.queue ? q.queue.active : 0;
  const where = b ? short(b.countyRu || b.holdingRu) : '';
  if (w && w.ok) {
    const c = w.chance, gain = c && c.after > c.before ? ` · отбиться ${num(c.before)} → ${num(c.after)}` : '', sub = `${where} · ${num(w.cost)} зол.${gain}`;
    return { mode: 'build', html: line('Дальше:', w.nameRu, sub, WORKS, `Что построить дальше: ${w.nameRu}, ${where}, ${num(w.cost)} зол.${gain ? `, шанс отбиться дома ${num(c.before)} → ${num(c.after)}` : ''}. Открыть все стройки`)
      + `<button type="button" class="mk-btn mk-btn--primary nextb__go" data-act="field-tile" data-county="${esc(w.county)}" data-col="${esc(w.col)}" data-work="${esc(w.work)}" aria-label="Строить: ${esc(w.nameRu)}. Откроется подтверждение с ценой">Строить</button>` };
  }
  if (w && Number(q.gold) < Number(w.cost)) {
    const need = Number(w.cost) - Number(q.gold), net = Number(q.monthlyNet);
    const sub = `${num(Math.max(0, Math.floor(Number(q.gold))))} из ${num(w.cost)} зол.${net > 0 ? `, ещё ${num(Math.ceil(need / net))} мес.` : ', доход не растёт'}`;
    return { mode: 'save', html: line('Копим:', w.nameRu, sub, WORKS, `Копим на малую работу: ${w.nameRu}, ${sub}. Открыть все стройки`) };
  }
  if (o && b.waitOn) { // вторая постройка ждёт, пока оплатим первую: казне на обе не хватит
    const sub = `${where ? where + ' · ' : ''}после ${b.waitOnRu || dateRu(b.waitOn)}`;
    return { mode: 'wait', html: line('Потом:', o.nameRu, sub, WORKS, `Следующая постройка: ${o.nameRu}, ${sub}: сейчас казна оплачивает другую. Открыть все стройки`) };
  }
  if (o && o.allowed !== false) {
    const sub = `${where ? where + ' · ' : ''}${num(o.price)} зол., задаток ${num(o.deposit)}`;
    return { mode: 'build', html: line('Дальше:', o.nameRu, sub, WORKS, `Что построить дальше: ${o.nameRu}, ${sub}. Открыть все стройки`)
      + `<button type="button" class="mk-btn mk-btn--primary nextb__go" data-act="build" data-holding="${esc(b.holding)}" data-line="${esc(o.line)}" aria-label="Строить: ${esc(o.nameRu)}. Откроется подтверждение с ценой">Строить</button>` };
  }
  if (o && o.refusal === 'NoGold') {
    const need = Number(o.deposit) - Number(q.gold), net = Number(q.monthlyNet);
    const wait = need > 0 && net > 0 ? `, ещё ${num(Math.ceil(need / net))} мес.` : net > 0 ? '' : ', доход не растёт';
    const sub = `${num(Math.max(0, Math.floor(Number(q.gold))))} из ${num(o.deposit)} зол.${wait}`;
    return { mode: 'save', html: line('Копим:', o.nameRu, sub, WORKS, `Копим на постройку: ${o.nameRu}, ${sub}. Открыть все стройки`) };
  }
  const small = q.smallQueue || {};
  if (max && active >= max) {
    const soon = (q.projects || []).concat(q.fieldWorks || []).filter((p) => p.readyOn).sort((x, y) => String(x.readyOn).localeCompare(String(y.readyOn)))[0];
    const sub = soon ? 'ближайшая готова ' + (soon.readyOnRu || dateRu(soon.readyOn)) : 'новую можно положить в план';
    return { mode: 'full', html: line('Стройки:', `места заняты, ${num(active + (small.active || 0))} из ${num(max + (small.max || 0))}`, sub, WORKS, `Стройки: места для построек заняты. ${sub}. Открыть все стройки`) };
  }
  const why = o && o.refusalRu ? String(o.refusalRu).replace(/\.$/, '') : 'откройте список и выберите сами';
  return { mode: 'none', html: line('Стройки:', 'начать пока нечего', why, WORKS, `Стройки: начать пока нечего. ${why}. Открыть все стройки`) };
}

function render() {
  const box = $('#nextbuild'); if (!box) return;
  const m = model(S.st);
  if (!m) { box.hidden = true; return; }
  if (m.html !== N.html) { N.html = m.html; box.innerHTML = m.html; }
  box.dataset.mode = m.mode;
  box.hidden = false;
}

/** На каждом состоянии: раз в игровой месяц, после своего приказа и после готовой стройки — свежий ответ хоста. */
export function nextBuildState(st) {
  if (!st || !S.host) return;
  const month = String(st.date || '').slice(0, 7), orders = S.orders || 0;
  const built = (st.events || []).some((e) => e.kind === 'built');
  if (!N.busy && (!N.ready || month !== N.month || orders !== N.orders || built)) load(month, orders);
  render();
}

/** Новая партия или загрузка: данные прежней партии к новой не относятся. Отказ от пробы помнит браузер. */
export function nextBuildReset() {
  Object.assign(N, { q: null, month: '', orders: -1, busy: false, ready: false, html: '', skipped: false, firstDay: null, done: '', doneAt: 0 });
  const box = $('#nextbuild'); if (box) { box.hidden = true; box.innerHTML = ''; }
}

export const NEXT_ACT = {
  'trial-skip'() { N.skipped = true; put({ trial: 'skipped' }); render(); },
};

// Принятое приглашение тоже больше не повторяется: сама проба остаётся в листе «Войско».
if (typeof document !== 'undefined' && !document.__mkNextBuild) {
  document.__mkNextBuild = true;
  document.addEventListener('click', (e) => {
    const b = e.target.closest && e.target.closest('#nextbuild [data-act="line-trial"]');
    if (b) { N.skipped = true; put({ trial: 'taken' }); setTimeout(render, 0); }
  }, true);
}
