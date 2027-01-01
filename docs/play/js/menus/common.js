// Общее для меню державы и двора (спека 20 §1.6–1.7): карточка-строка, сводная строка, подсказка, разделы, значки
// и кэш запросов. Экраны — realm.js (Стройки, Владения, Вассалы) и court.js (Дипломатия, Замыслы).
import { S, UI_KEY, esc, signed } from '../app.js';
import { portrait } from '../art.js';
import { zoneOf } from '../rp/core.js';
import { splitLead, moreHtml } from '../lead.js';

const HINT_KEY = 'mk.hints';
export const saveUi = () => { try { localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); } catch (e) { /* приватный режим */ } };

// ── Числа и слова (§1.7): золото — один знак после запятой, меньше одного золотого — два; проценты — целые ──
const digits = (n) => (Math.abs(Number(n)) < 0.995 && Math.abs(Number(n)) >= 0.005 ? 2 : 1);
const fmt1 = (n, d = digits(n)) => Math.abs(Number(n)).toLocaleString('ru-RU', { minimumFractionDigits: d, maximumFractionDigits: d });
const isNum = (n) => n != null && n !== '' && Number.isFinite(Number(n));
export const gold = (n, d) => (isNum(n) ? (Number(n) <= -0.005 ? '−' : '') + fmt1(n, d) : '—');
export const goldS = (n) => (isNum(n) ? (Number(n) >= 0.005 ? '+' : Number(n) <= -0.005 ? '−' : '') + fmt1(n) : '—');
/** Сумма и доля от неё — с одной точностью: «1,73 → 0,35», иначе проценты рядом с ними не сходятся. */
export const goldPair = (a, b) => { const d = Math.max(digits(a), digits(b)); return [gold(a, d), gold(b, d)]; };
export const pct = (n) => (isNum(n) ? Math.round(Number(n)) + ' %' : '—');
export const plural = (n, one, few, many) => { const a = Math.abs(Math.round(n)) % 100, b = a % 10; return a > 10 && a < 20 ? many : b === 1 ? one : b >= 2 && b <= 4 ? few : many; };
/** «2 графства», «5 графств» */
export const count = (n, one, few, many) => Math.round(n).toLocaleString('ru-RU') + ' ' + plural(n, one, few, many);

// ── Запросы: ответ живёт, пока не сменился день и не отдан приказ; последний лежит в S.cache[имя] ──
export const MENU_FIX = new URLSearchParams(location.search).get('menufix') === '1';
// Образцы для вёрстки (?menufix=1): { query: { 'имя' | 'имя:значение': ответ }, forecast: … }. В сборку для игроков не входят.
let fixLoaded = null;
export const fixtures = () => (fixLoaded = fixLoaded || Promise.all(['realm', 'court'].map((n) => fetch(new URL(`./fixtures-${n}.json`, import.meta.url)).then((r) => (r.ok ? r.json() : {}), () => ({})))));
async function fixture(part, name, args) {
  const keys = [...Object.values(args || {}).map((v) => name + ':' + v), name];
  for (const f of await fixtures()) for (const k of keys) if (f[part] && f[part][k] !== undefined) return JSON.parse(JSON.stringify(f[part][k]));
  return undefined;
}
const mem = new Map();
const stamp = () => ((S.st && S.st.date) || '') + '|' + ((S.st && S.st.hash) || '') + '|' + (S.orders || 0);
async function ask(part, name, args) {
  if (MENU_FIX) { const f = await fixture(part, name, args); if (f !== undefined) return f; }
  try { return (await S.host[part](name, args)) || { error: 'empty' }; } catch (e) { return { error: String((e && e.message) || e) }; }
}
/** Запрос меню. Не бросает: при сбое — { error }, экран показывает errorNote(). */
export function menuQuery(name, args = {}) {
  const key = name + JSON.stringify(args), at = stamp(), old = mem.get(key);
  if (old && old.at === at) return old.p;
  const p = ask('query', name, args).then((q) => {
    if (q.error) { if (mem.get(key) && mem.get(key).p === p) mem.delete(key); } else (S.cache = S.cache || {})[name] = q;
    return q;
  });
  mem.set(key, { at, p });
  return p;
}
export const menuForecast = (name, args = {}) => ask('forecast', name, args);
/** Одна честная строка вместо сломанного экрана. what — «о стройках», «о вассалах»… */
export const NO_ANSWER = 'Сведений нет: игра не ответила. Закройте лист и откройте его снова.';
export const errorNote = (what) => `<p class="note mnote" role="status">Сведений ${esc(what)} сейчас нет: летописец не ответил. Закройте лист и откройте его снова.</p>`;

// ── Кирпичи экрана (строки HTML; всё, что пришло с хоста, экранирует вызывающий или сам кирпич — см. подписи) ──
const attrs = (act, data) => ` data-act="${esc(act)}"` + Object.entries(data || {}).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('');
/** Сводная строка вверху вкладки: ответ на главный вопрос. html — готовая разметка, note — вторая строка. */
export const summary = (html, note = '') => `<div class="msum"><p class="msum__t">${html}</p>${note ? `<p class="msum__n">${note}</p>` : ''}</div>`;
/** Раздел: section('Идут', html, { count: 2, note: '+12,1 зол./мес', id: 'run' }). */
export const section = (title, inner, { count: n = null, note = '', id = '' } = {}) =>
  `<section class="sec msec"${id ? ` data-sec="${esc(id)}"` : ''}><h3 class="sec__title msec__t"><span>${esc(title)}${n != null ? ` <b class="msec__n">${esc(n)}</b>` : ''}</span>${note ? `<small>${esc(note)}</small>` : ''}</h3>${inner}</section>`;
/** Сворачиваемый раздел: сам помнит, что его раскрыли (S.fold), и не закрывается при обновлении листа. */
export const fold = (id, head, inner, { open = false, cls = '', data = {} } = {}) => {
  const on = (S.fold || {})[id];
  return `<details class="mfold ${cls}" data-fold="${esc(id)}"${Object.entries(data).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('')}${(on == null ? open : on) ? ' open' : ''}><summary>${head}</summary>${inner}</details>`;
};
document.addEventListener('toggle', (e) => { const f = e.target.dataset && e.target.dataset.fold; if (f && e.target.isConnected) (S.fold = S.fold || {})[f] = e.target.open; }, true);
/**
 * Карточка-строка .mrow: касание по всей площади открывает лист сущности.
 * title — текст; lines — готовый HTML по строке; lead — портрет или значок слева; foot — кнопки и полосы под строкой;
 * num и unit — главное число строки, крупно справа (текст); act и data — действие по касанию; id — для подсветки (data-id); tone — '' | 'bad' | 'warn' | 'good'.
 */
export function mrow({ title, tag = '', num: big = '', unit = '', lines = [], lead = '', foot = '', act = '', data = {}, id = '', tone = '', cls = '' }) {
  const body = `${lead ? `<span class="mrow__lead">${lead}</span>` : ''}<span class="mrow__body"><b class="mrow__t">${esc(title)}${tag ? ` <small>${esc(tag)}</small>` : ''}</b>${lines.filter(Boolean).map((l) => `<span class="mrow__l">${l}</span>`).join('')}</span>${big ? `<span class="mrow__num"><b>${esc(big)}</b>${unit ? `<small>${esc(unit)}</small>` : ''}</span>` : ''}${act ? '<i class="mrow__go" aria-hidden="true">›</i>' : ''}`;
  return `<div class="mrow${tone ? ' mrow--' + tone : ''}${cls ? ' ' + cls : ''}"${id ? ` data-id="${esc(id)}"` : ''}>${act ? `<button type="button" class="mrow__tap"${attrs(act, data)}>${body}</button>` : `<div class="mrow__tap">${body}</div>`}${foot ? `<div class="mrow__foot">${foot}</div>` : ''}</div>`;
}
/** Строка-ссылка во всю ширину: слева — что, справа — где лежит или сколько. */
export const linkRow = (label, right, act, data, art = '') => `<button type="button" class="mlink${art ? ' mlink--art' : ''}"${attrs(act, data)}>${art}<b>${esc(label)}</b><span>${esc(right || '')}</span><i aria-hidden="true">›</i></button>`;
/** Строка-ссылка с картиной: слева картина и имя с пояснением, справа — главное число крупно. num и unit — текст. */
export const artRow = ({ label, sub = '', num = '', unit = '', art = '', act, data }) => `<button type="button" class="mlink mlink--big"${attrs(act, data)}>${art}<b>${esc(label)}${sub ? `<small>${esc(sub)}</small>` : ''}</b><span>${num ? `<em>${esc(num)}</em>` : ''}${unit ? `<small>${esc(unit)}</small>` : ''}</span><i aria-hidden="true">›</i></button>`;
/** Главное число раздела крупно и до трёх спутников: hero({ art, label, num, unit, note }, [[слово, готовый HTML], …]). num — текст, note — HTML. */
export const hero = (m, side = []) => `<div class="mhero">${m.art || ''}<p class="mhero__t"><small>${esc(m.label)}</small> <b>${esc(m.num)}${m.unit ? ` <i>${esc(m.unit)}</i>` : ''}</b>${m.note ? ` <span>${m.note}</span>` : ''}</p></div>` + stats(side);
export const stats = (list) => (list.length ? `<dl class="mstats">${list.map(([k, v]) => `<div><dt>${esc(k)}</dt><dd>${v}</dd></div>`).join('')}</dl>` : '');
/** Полоса доли 0–100 с подписью: цвет не единственный знак. */
export const bar = (p, label = '') => { const v = Math.max(0, Math.min(100, Math.round(Number(p) || 0))); return `<span class="mbar" role="img" aria-label="${esc(label || v + ' %')}"><i style="width:${v}%"></i></span>`; };

// ── Расположение: знак, число, слово. Слово — от хоста, зона — тоже, а без неё — по числу ──
const OP_ARROW = { enemy: 'is-down', cold: 'is-down', neutral: 'is-flat', warm: 'is-up', devoted: 'is-up' };
export const opBadge = (v, ru, zone) => { const z = OP_ARROW[zone] ? zone : zoneOf(v); return `<span class="rp-op rp-op--${z}"><i class="rp-op__arrow ${OP_ARROW[z]}" aria-hidden="true"></i><b>${signed(v)}</b><span class="rp-op__zone">${esc(ru || '')}</span></span>`; };

// ── Лица: договор отдаёт имя, а портрет рисуют по человеку — берём его из запроса character один раз в год ──
const people = new Map();
const faceKey = (id) => String((S.st && S.st.date) || '').slice(0, 4) + '|' + id;
const faceSvg = (id, px) => { const p = people.get(faceKey(id)); return p ? portrait(p, px) || '' : ''; };
/** Место под лицо; пока человека не знаем — первая буква имени. Рисует fillFaces, когда строка видна. */
export const faceHtml = (id, name, px = 48) => `<span class="cface" data-face="${esc(id)}" data-px="${px}" aria-hidden="true">${faceSvg(id, px) || `<b>${esc((name || '?')[0])}</b>`}</span>`;
const watchers = new WeakMap(); // у листа и у мастера замысла — свои наблюдатели
export function fillFaces(root) {
  if (watchers.has(root)) watchers.get(root).disconnect();
  const w = new IntersectionObserver((list) => { for (const e of list) if (e.isIntersecting) { w.unobserve(e.target); fillFace(e.target); } }, { rootMargin: '120px' });
  watchers.set(root, w);
  root.querySelectorAll('.cface[data-face]').forEach((el) => { if (!el.querySelector('svg, img')) w.observe(el); });
}
async function fillFace(el) {
  const id = el.dataset.face, key = faceKey(id);
  if (!people.has(key)) {
    const c = await S.host.query('character', { id }).catch(() => null); // нет ответа — останется буква
    if (people.size > 300) people.clear();
    people.set(key, c && !c.error && c.id ? c : null);
  }
  const svg = faceSvg(id, Number(el.dataset.px) || 48);
  if (svg) el.innerHTML = svg;
}

// ── Сортировка: выбор помнит S.ui.sort[меню] ──
export const sortOf = (menu, def) => ((S.ui.sort || {})[menu]) || def;
export const sortChips = (menu, def, opts) => `<div class="msort" role="group" aria-label="Порядок"><span>Порядок:</span>${opts.map(([k, ru]) => { const on = sortOf(menu, def) === k; return `<button type="button" class="chip${on ? ' is-on' : ''}" aria-pressed="${on}" data-act="menu-sort" data-menu="${esc(menu)}" data-key="${esc(k)}">${esc(ru)}</button>`; }).join('')}</div>`;

// ── Подсказка первого входа: «Понятно» — и больше не показывается (localStorage['mk.hints']) ──
const hints = () => { try { return JSON.parse(localStorage.getItem(HINT_KEY) || '{}') || {}; } catch (e) { return {}; } };
export const hintSeen = (key) => hints()[key] || 0;
export function setHint(key, v = 1) { const h = hints(); h[key] = v; try { localStorage.setItem(HINT_KEY, JSON.stringify(h)); } catch (e) { /* приватный режим */ } }
// подсказка первого входа: одна строка, остальное — под «Подробнее» (24 §3.2: справка читается по касанию)
const hintText = (text) => { const { lead, rest } = splitLead(text, 16); return `<p>${esc(lead)}</p>` + (rest ? moreHtml(`<p>${esc(rest)}</p>`) : ''); };
export const hint = (key, text) => (hintSeen(key) ? '' : `<aside class="mhint" data-hint="${esc(key)}">${hintText(text)}<button type="button" class="mk-btn mk-btn--secondary" data-act="hint-ok" data-key="${esc(key)}">Понятно</button></aside>`);

// ── Последняя вкладка раздела (§0 п. 5) ──
export const lastTab = (sheet, def) => ((S.ui.lastTab || {})[sheet]) || def;
export function rememberTab(sheet, tab) { if (lastTab(sheet) === tab) return; S.ui.lastTab = { ...(S.ui.lastTab || {}), [sheet]: tab }; saveUi(); }

// ── Значки (§1.6): число — ждут решения; точка — есть возможность, гаснет, когда вкладку открыли ──
const BADGES = [];
const LIVE = new Map(); // вкладка → последний ответ { count, dot }
/**
 * Значок вкладки: belt — 'realm' | 'court', tab — id вкладки, query — запрос, чьё поле badge читаем (обновляется раз
 * в месяц и при открытии), live(st) — число прямо из состояния, если оно известно без запроса (важнее ответа),
 * on() — есть ли у вкладки что спрашивать (без ролевого слоя замыслов нет).
 */
export function registerBadge({ belt, tab, query = null, args = {}, live = null, on = () => true }) { BADGES.push({ belt, tab, query, args, live, on }); }
const seenMap = () => S.ui.seen || {};
// «fresh» — номера новостей, которые надо увидеть, но решать нечего (раскрытый замысел): новая считается, пока вкладку не открыли
const seenIds = (tab) => ((S.ui.seenIds || {})[tab]) || [];
const unseen = (tab, b) => (b.fresh || []).filter((id) => !seenIds(tab).includes(id)).length;
/** Новая партия или загрузка: «уже видел» относится к прежней партии, как и ответы хоста. */
export function resetBadges() { LIVE.clear(); mem.clear(); people.clear(); S.cache = {}; pulse = ''; S.ui.seen = {}; S.ui.seenIds = {}; saveUi(); }
/** Запомнить значок из свежего ответа запроса; dot погас — следующая возможность снова зажжёт точку. */
export function noteBadge(tab, badge) {
  const b = badge || { count: 0, dot: false };
  LIVE.set(tab, b);
  if (!b.dot && seenMap()[tab]) { S.ui.seen = { ...seenMap() }; delete S.ui.seen[tab]; saveUi(); }
}
/** Вкладку открыли: запомнить её, взять значок из свежего ответа и погасить точку. */
export function visit(belt, tab, badge) { rememberTab(belt, tab); if (badge) { noteBadge(tab, badge); markSeen(tab); } paintBelt(belt); }
/** Точка «есть возможность» гаснет до новой возможности. */
export function markSeen(tab) {
  const b = LIVE.get(tab) || {};
  if (unseen(tab, b)) { S.ui.seenIds = { ...(S.ui.seenIds || {}), [tab]: b.fresh.slice() }; saveUi(); }
  if (seenMap()[tab] || !b.dot) return;
  S.ui.seen = { ...seenMap(), [tab]: 1 }; saveUi();
}
/** { count, dot } вкладки с учётом «уже видел». */
export function tabBadge(tab) {
  const b = LIVE.get(tab) || { count: 0, dot: false }, reg = BADGES.find((x) => x.tab === tab);
  const n = reg && reg.live && S.st ? reg.live(S.st) : null;
  return { count: n != null ? n : (b.count || 0) + unseen(tab, b), dot: !!b.dot && !seenMap()[tab] };
}
export const badgeHtml = (b) => (b && b.count ? `<span class="mbadge" aria-label="ждут решения: ${esc(b.count)}">${esc(b.count)}</span>` : b && b.dot ? '<span class="mbadge mbadge--dot" role="img" aria-label="есть новая возможность"></span>' : '');
/** Значок кнопки пояса: сумма чисел вкладок, а без чисел — точка. */
export function paintBelt(belt) {
  const el = document.getElementById('badge-' + belt); if (!el) return;
  const all = BADGES.filter((x) => x.belt === belt).map((x) => tabBadge(x.tab));
  const n = all.reduce((s, b) => s + b.count, 0), dot = !n && all.some((b) => b.dot);
  el.hidden = !n && !dot;
  el.textContent = n || '';
  el.classList.toggle('mk-badge--dot', dot);
  if (dot) el.setAttribute('aria-label', 'есть возможность'); else el.removeAttribute('aria-label');
}
let pulse = '', pulsing = false, pulsedAt = 0;
/** Зовёт renderBadges (app.js) на каждом состоянии: рисует значки, а раз в месяц и после приказа обновляет запросы. */
export function menuBadges(st, force) {
  const belts = [...new Set(BADGES.map((x) => x.belt))];
  belts.forEach(paintBelt);
  const at = String((st && st.date) || '').slice(0, 7) + '|' + (S.orders || 0);
  // на скорости 5 месяц длится полторы секунды: новые запросы — не раньше, чем пришли прежние, и не чаще раза в 1,5 с
  if (!st || (at === pulse && !force) || pulsing || (S.running && performance.now() - pulsedAt < 1500)) return;
  pulse = at; pulsing = true; pulsedAt = performance.now();
  Promise.all(BADGES.filter((b) => b.query && b.on()).map((b) => menuQuery(b.query, b.args).then((q) => { if (!q.error) { noteBadge(b.tab, q.badge); paintBelt(b.belt); } }))).finally(() => { pulsing = false; });
}

/** Действия, общие для обоих меню: подключаются в app.js рядом с WAR_ACT. */
export const MENU_ACT = {
  'hint-ok'(d, el) { setHint(d.key); const box = el && el.closest('.mhint'); if (box) box.remove(); },
  async 'menu-sort'(d) { S.ui.sort = { ...(S.ui.sort || {}), [d.menu]: d.key }; saveUi(); if (S.refreshSheet) await S.refreshSheet(); },
};
