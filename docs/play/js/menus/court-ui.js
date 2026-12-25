// Общие мелочи листа «Двор» (20 §1.3, §1.6, §1.7): запрос с одной честной строкой вместо сбоя, образцы ответов
// для вёрстки (?menufix=1), память вкладки, подсказка «Понятно», лица в строках. Только отображение.
import { S, UI_KEY, esc, renderBadges } from '../app.js';
import { portrait } from '../art.js';

export const FIX = new URLSearchParams(location.search).get('menufix') === '1';
export const NO_ANSWER = 'Сведений нет: игра не ответила на этот вопрос. Закройте лист и откройте снова.';
const FIX_VIEWS = new Set(['diplomacy', 'rp.intrigue', 'rp.scheme_targets']);
const CACHED = new Set(['diplomacy', 'rp.intrigue']);

let fix = null;
async function fixtures() {
  if (!fix) fix = await (await fetch('js/menus/fixtures-court.json', { cache: 'no-store' })).json();
  return fix;
}

/** Запрос к хосту. Сбой и «нет такого вида» — { error }, без исключений: экран покажет одну строку. */
export async function cq(view, args = {}) {
  let r;
  try {
    if (FIX && FIX_VIEWS.has(view)) {
      const f = await fixtures();
      r = view === 'rp.scheme_targets' ? f[view][args.scheme] || { error: 'no fixture' } : f[view];
      r = JSON.parse(JSON.stringify(r));
    } else r = await S.host.query(view, args);
  } catch (e) { r = { error: String((e && e.message) || e) }; }
  if (!r) r = { error: 'empty' };
  if (CACHED.has(view) && !r.error) {
    S.cache = S.cache || {}; S.cache[view] = r;
    const tab = view === 'diplomacy' ? 'diplomacy' : 'schemes';
    if (S.ui.seen && S.ui.seen[tab] && !(r.badge && r.badge.dot)) { delete S.ui.seen[tab]; saveUi(); } // возможность ушла — следующая снова зажжёт точку
    renderBadges();
  }
  return r;
}
export async function cf(kind, args = {}) {
  try {
    if (FIX && kind === 'alliance_quote') return (await fixtures()).alliance_quote[args.partner] || { error: 'no fixture' };
    return (await S.host.forecast(kind, args)) || { error: 'empty' };
  } catch (e) { return { error: String((e && e.message) || e) }; }
}
/** Приказ ролевого слоя. Решения по образцам (?menufix=1) меняют только образец: таких замыслов в партии нет. */
export async function csubmit(cmd) {
  if (FIX && ['scheme_decision', 'secret_decision', 'use_hook'].includes(cmd.kind)) {
    const q = (await fixtures())['rp.intrigue'];
    if (cmd.kind === 'scheme_decision') {
      q.due = q.due.filter((d) => d.schemeId !== cmd.scheme);
      q.mine = cmd.choice === 'abandon' ? q.mine.filter((x) => x.id !== cmd.scheme) : q.mine.map((x) => (x.id === cmd.scheme ? { ...x, decision: false, choices: [] } : x));
    } else if (cmd.kind === 'secret_decision') {
      q.due = q.due.filter((d) => d.secretId !== cmd.secret);
      q.secrets = q.secrets.map((x) => (x.id === cmd.secret ? { ...x, decided: true, decisionRu: 'Решено' } : x));
    } else q.hooks = q.hooks.filter((x) => x.strong || x.over.id !== cmd.over);
    q.badge.count = q.due.length;
    return { status: 'queued' };
  }
  return S.rp.api.submit(cmd);
}

export function saveUi() { try { localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); } catch (e) { /* приватный режим */ } }
export function lastTab() { const t = S.ui.lastTab; return (t && typeof t === 'object' && t.court) || 'me'; }
/** Вкладку открыли: запомнить её и погасить точку «есть возможность» (по свежему ответу её запроса). */
export function visit(tab, badge) {
  let changed = false;
  if (!S.ui.lastTab || typeof S.ui.lastTab !== 'object') S.ui.lastTab = {};
  S.ui.seen = S.ui.seen || {};
  if (S.ui.lastTab.court !== tab) { S.ui.lastTab.court = tab; changed = true; }
  if (badge && badge.dot && !S.ui.seen[tab]) { S.ui.seen[tab] = 1; changed = true; }
  if (changed) { saveUi(); renderBadges(); }
}

// ── Подсказка первого входа ──
const HINTS = 'mk.hints';
const hints = () => { try { return JSON.parse(localStorage.getItem(HINTS) || '{}') || {}; } catch (e) { return {}; } };
export function hintHtml(id, text) {
  const seen = hints();
  if (Array.isArray(seen) ? seen.includes(id) : seen[id]) return '';
  return `<div class="chint" role="note" data-hint="${esc(id)}"><p>${esc(text)}</p><button class="mk-btn mk-btn--secondary" data-act="court-hint" data-id="${esc(id)}">Понятно</button></div>`;
}
export function hintDone(id) {
  const seen = hints();
  if (Array.isArray(seen)) { if (!seen.includes(id)) seen.push(id); } else seen[id] = 1;
  try { localStorage.setItem(HINTS, JSON.stringify(seen)); } catch (e) { /* */ }
}

// ── Лица: договор отдаёт только имя, а портрет рисуют по человеку — берём его из запроса character один раз в год ──
const people = new Map();
const year = () => String((S.st && S.st.date) || '').slice(0, 4);
function faceSvg(id, px) {
  const p = people.get(year() + '|' + id);
  return p ? portrait(p, px) || '' : '';
}
/** Место под лицо; пока человека не знаем — первая буква имени. */
export function faceHtml(id, name, px = 48) {
  return `<span class="cface" data-face="${esc(id)}" data-px="${px}" aria-hidden="true">${faceSvg(id, px) || `<b>${esc((name || '?')[0])}</b>`}</span>`;
}
const watchers = new WeakMap(); // у листа и у мастера замысла — свои наблюдатели
export function fillFaces(root) {
  if (watchers.has(root)) watchers.get(root).disconnect();
  const w = new IntersectionObserver((list) => {
    for (const e of list) if (e.isIntersecting) { w.unobserve(e.target); fillFace(e.target); }
  }, { rootMargin: '120px' });
  watchers.set(root, w);
  root.querySelectorAll('.cface[data-face]').forEach((el) => { if (!el.querySelector('svg')) w.observe(el); });
}
async function fillFace(el) {
  const id = el.dataset.face, key = year() + '|' + id;
  if (!people.has(key)) {
    let p = null;
    try { const c = await S.host.query('character', { id }); if (c && !c.error && c.id) p = c; } catch (e) { /* останется буква */ }
    if (people.size > 300) people.clear();
    people.set(key, p);
  }
  const svg = faceSvg(id, Number(el.dataset.px) || 48);
  if (svg) el.innerHTML = svg;
}
