// Тихие вести (24 «Тише события» §2.4–2.5). Только показ: мир не меняется, сообщений игра не теряет.
//   • очередь: над картой одна весть; пока открыто окно или лист — ждёт, и это ожидание в срок не идёт;
//   • порядок важности: отказ приказа — сразу и мимо очереди; затем угроза, война, стройка, семья, двор и прочее;
//   • угроза (осада, занятый или разграбленный край, слух о набеге, голод, враг у границы, замысел) показывается первой,
//     сразу после закрытия окна, не устаревает и не глушится правилом «та же весть раз в год»;
//   • весть о войне (собрано, мир, на союзника напали) — не чаще раза в 10 секунд, тоже не устаревает;
//   • мелочь (готовая стройка, семья, итог года) ждёт тихой минуты: 25 секунд без окон и вестей; семья и прочее,
//     прождав на открытой карте дольше минуты, уходят в «Последние вести» без показа;
//   • слияние: «войско собрано» по краям — одна весть с общим числом; голод — одна на державу в 30 дней;
//     готовые стройки за 10 дней — одна; рождения не в семье правителя — только в ленту;
//   • не вести вовсе: «дело сделано» («Забрать» ждёт на указателе), «просит милости» (знак на «Дворе»),
//     «запомнит это» (сказано на последнем листе самой Вести), «Совет: …» (строка совета меняется сама);
//   • тихие виды без окна: голод в войске и повторный «враг у границы». Враг, который стоит в нашем крае, и первое
//     войско каждой войны — всегда окном; каждое следующее войско — вестью-угрозой. Если игрок сам включил
//     этому виду паузу в «Ещё → Когда останавливать время» — он её получает;
//   • лента «Последние вести» — верх листа «Летопись», 30 строк: туда попадает всё, что слито, отложено или не показано.
// app.js зовёт отсюда четыре функции: calmToast (в toast), calmWindow (в pushWindow), calmTick (в applyState),
// calmReset (в setup). Числа дней до пакета Т1 живут здесь; потом — balance/pace.yaml (24 §2.6).
import { S, $, esc, toast, UI_KEY } from './app.js';
import { moreHtml, splitLead, words } from './lead.js';
import { isCall, noteUp } from './war/muster.js';

const GAP_MS = 10000;      // между двумя вестями о войне
const CALM_GAP_MS = 25000; // мелочь ждёт тихой минуты: столько без окон и вестей (24 §2.2: пары ближе 20 с — редкость)
const URGENT_GAP_MS = 4500; // две угрозы подряд: вторая — когда первая прочитана
const URGENT_MS = 7000;    // угроза висит над картой дольше обычной вести
const STALE_MS = 60000;    // семья и прочее: дольше на открытой карте не ждут — в ленту без показа
const FEED_ROWS = 30;
const SUPPLY_DAYS = 30;    // «голод в войске»: одна весть на державу
const ENEMY_NEAR_DAYS = 60; // то же войско у границы второй раз (после загрузки) — только в ленту
const MUSTER_DAYS = 60;     // «войско собрано»: одна весть, остальные сборы — в ленту
const REPEAT_DAYS = 365;    // та же весть слово в слово (на союзника напали те же) — не чаще раза в год; угроз не касается
const TOAST_WORDS = 12;     // над картой — не длиннее; полный текст — в ленте
const MERGE_DAYS = 10;     // сколько ждём, чтобы слить одинаковые
const QUIET_DAYS = { mustered: 4, built: 2 }; // слитая весть выходит, когда столько дней не было новой такой же

/** Виды, которым окно по умолчанию не нужно: решения не ждут, место открывается касанием вести. */
// «Раскрыт замысел» (plot_found) сюда не входит: в его окне есть выбор («Беречь двор»), а тише делаются окна без выбора.
// Чтобы и он шёл вестью (24 §2.4), достаточно добавить вид в это множество — остальное уже написано ниже.
export const QUIET_KINDS = new Set(['supply_red', 'enemy_near']);

const C = { queue: [], shownAt: -1e9, shownPri: 9, pumpAt: 0, feed: [], unseen: 0, groups: {}, last: {}, seen: {}, war: false, nearWars: {}, nearArmy: {}, timer: 0 };
const now = () => performance.now();
const day = () => (S.st ? S.st.day : 0);
const dateRu = () => (S.st ? S.st.dateText : '');

/** Игрок сам выбрал режим этому виду (строка настроек) — его слово сильнее тихого умолчания. */
export function calmChose(kind, mode) {
  if (!QUIET_KINDS.has(kind)) return;
  S.ui.calmOwn = { ...(S.ui.calmOwn || {}), [kind]: mode };
  try { localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); } catch (e) { /* приватный режим */ }
}
/** Что показать в настройках: тихий вид, которому игрок паузу не включал, — «Только сообщить». */
export function calmMode(kind, hostMode) {
  if (!QUIET_KINDS.has(kind) || hostMode !== 'pause') return hostMode;
  return (S.ui.calmOwn || {})[kind] === 'pause' ? 'pause' : 'toast';
}
const ownPause = (kind) => (S.ui.calmOwn || {})[kind] === 'pause';

// ── лента «Последние вести» ──
function actOf(ev) {
  if (!ev) return null;
  if (ev.deed) return { act: 'goal-open', deed: ev.deed };
  if (ev.plots) return { act: 'court-plots' };
  if (ev.due) return { act: 'court-due' };
  if (ev.chapterEnd) return { act: 'chapter-end' };
  if (ev.person) return { act: 'open', sheet: 'character', target: ev.person };
  if (ev.kind === 'raid_rumor' && ev.army) return { act: 'raid', army: ev.army };
  if (ev.kind === 'built') return { act: 'menu-go', tab: 'works' };
  if (ev.county) return { act: 'open', sheet: 'county', target: ev.county };
  if (ev.army) return { act: 'open', sheet: 'army', target: ev.army };
  return null;
}
function feed(text, tone, ev, shown, waiting, fresh) {
  const row = { text: String(text), tone, date: dateRu(), day: day(), act: actOf(ev), shown: !!shown };
  const top = C.feed[0];
  if (!fresh && top && top.text === row.text && top.day === row.day) return top; // та же мелочь в тот же день — одна строка; угроза — всегда новая
  C.feed.unshift(row);
  if (C.feed.length > FEED_ROWS) C.feed.length = FEED_ROWS;
  if (!shown && !waiting) { C.unseen++; paintBadge(); } // ждущая в очереди весть значок не зажигает: её ещё покажут
  return row;
}
function paintBadge() {
  const b = $('#badge-feed'); if (!b) return;
  b.hidden = !C.unseen; b.textContent = C.unseen ? String(Math.min(C.unseen, 9)) + (C.unseen > 9 ? '+' : '') : '';
  if (C.unseen) b.setAttribute('aria-label', 'непрочитанных вестей: ' + C.unseen); else b.removeAttribute('aria-label');
}
const TONE_RU = { bad: 'тревога', good: 'добрая весть', info: 'весть' };
/** Блок для верха листа «Летопись»: пять строк на виду, остальные под «Подробнее». Открытие листа гасит счётчик. */
export function feedHtml() {
  C.unseen = 0; paintBadge();
  if (!C.feed.length) return '';
  const row = (r) => {
    const data = r.act ? Object.entries(r.act).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('') : '';
    const inner = `<span class="feed__mark feed__mark--${esc(r.tone)}" aria-hidden="true">${r.tone === 'bad' ? '!' : r.tone === 'good' ? '✓' : '•'}</span><span class="feed__t"><span class="sr">${TONE_RU[r.tone] || 'весть'}: </span>${esc(r.text)}<small>${esc(r.date)}${r.shown ? '' : ' · не показывалась'}</small></span>`;
    return r.act ? `<button type="button" class="feed__row"${data}>${inner}<i class="feed__go" aria-hidden="true">›</i></button>` : `<div class="feed__row">${inner}</div>`;
  };
  const head = C.feed.slice(0, 5).map(row).join(''), tail = C.feed.slice(5).map(row).join('');
  return `<section class="feed" aria-label="Последние вести"><h3 class="sec__title">Последние вести</h3>${head}${tail ? moreHtml(tail, { label: 'Ещё вести: ' + (C.feed.length - 5), cls: 'feed__more' }) : ''}</section>`;
}
export const calmFeed = () => C.feed;

// ── очередь ──
const PRI = { threat: 2, war: 3, works: 4, family: 5, other: 6 };
function rank(text, tone, ev) {
  const k = ev && ev.kind;
  if (ev && ev.chapterEnd) return PRI.war; // конец главы — редкая весть: ждёт своей очереди, но не теряется
  if (isCall(ev) || (ev && ev.keep)) return PRI.threat; // весть с кнопкой созыва (23 §2.2) — угроза: первой и не теряется
  if (k === 'supply_red' || k === 'enemy_near' || k === 'raid_rumor' || k === 'raid' || k === 'occupied' || k === 'plot_found' || (ev && ev.plots) || /^(Голод|Осада|Набег|Раскрыт замысел|Сговор против вас)/.test(text)) return PRI.threat;
  if (k === 'ally_war' || k === 'mustered' || k === 'peace' || k === 'siege_ended' || k === 'war_declared' || k === 'battle_phase' || /^(Собралось|Войско собрано|Мир|На союзника)/.test(text)) return PRI.war;
  if (k === 'built' || /^(Стройк|Готов)/.test(text)) return PRI.works;
  if (k === 'birth' || k === 'ruler_ill' || k === 'death' || /^(Рождение|Родил)/.test(text)) return PRI.family;
  return PRI.other;
}
function enqueue(text, tone, ev, opt) {
  opt = opt || {};
  const pri = rank(text, tone, ev), threat = pri <= PRI.threat;
  const same = C.queue.find((q) => q.text === text);
  if (same) { same.n++; return; }
  // слово в слово та же мелочь недавно уже была — второй раз только в ленту. Угрозы это не касается: повторная осада
  // или разграбление того же края — новая беда, и её показывают
  const seen = C.seen[text];
  if (!threat && seen != null && day() - seen < REPEAT_DAYS && ev && ev.kind !== 'command') { feed(text, tone, ev, false); return; }
  if (ev && ev.kind) C.seen[text] = day();
  const { short, ...rest } = opt; // short — что сказать над картой; в ленте всегда полный текст
  // в ленту — сразу: пока весть ждёт своей очереди, её уже можно найти в «Летописи»
  C.queue.push({ text, short: short || '', tone, ev, opt: rest, at: now(), wait: 0, pri, n: 1, row: feed(text, tone, ev, false, true, threat) });
  pump();
}
const busy = () => !!(S.winOpen || S.sheet || S.rpOpen || S.loading || document.body.classList.contains('has-prologue'));
function pump(force) {
  const t = now(), dt = Math.min(Math.max(0, t - (C.pumpAt || t)), 5000); C.pumpAt = t;
  if (!C.queue.length) return;
  const hold = busy();
  // срок идёт только на открытой карте: пока игрок за столом боя, в окне или в листе, вести его ждут
  if (!hold) for (const q of C.queue) q.wait += dt;
  // семья и прочее, прождав на открытой карте дольше минуты, уходят в ленту без показа; угроза, война и стройка — нет
  for (const q of C.queue.filter((x) => x.pri > PRI.works && x.wait > STALE_MS)) { C.queue.splice(C.queue.indexOf(q), 1); if (q.n > 1) q.row.text += ' ×' + q.n; C.unseen++; paintBadge(); }
  if (!C.queue.length || hold) return;
  C.queue.sort((a, b) => a.pri - b.pri || a.at - b.at);
  const q = C.queue[0], sinceToast = t - C.shownAt, sinceBreak = Math.min(sinceToast, t - (S.winClosedAt || -1e9));
  // угроза — первой и сразу (после другой угрозы — когда та прочитана); война — раз в 10 секунд; мелочь — в тихую минуту
  const ready = force || (q.pri <= PRI.threat ? C.shownPri > PRI.threat || sinceToast >= URGENT_GAP_MS : q.pri === PRI.war ? sinceToast >= GAP_MS : sinceBreak >= CALM_GAP_MS);
  if (!ready) return;
  C.queue.shift();
  // в войне, пока висит весть с кнопкой созыва, прочее (не угрозы) идёт в «Последние вести» (23 §2.2)
  if (!force && q.pri > PRI.threat && noteUp() && document.body.classList.contains('is-warmode') && !(q.ev && q.ev.chapterEnd)) { if (q.n > 1) q.row.text += ' ×' + q.n; C.unseen++; paintBadge(); return; }
  C.shownAt = t; C.shownPri = q.pri;
  const text = q.text + (q.n > 1 ? ' ×' + q.n : '');
  q.row.text = text; q.row.shown = true;
  // над картой — первая фраза (до 12 слов): подсказка «тап по знамени» и оговорки остаются в ленте
  const short = clip((q.short || q.text.replace(/\. Тап по знамени — приказы\.?$/, '')) + (q.n > 1 ? ' ×' + q.n : ''));
  toast(short, q.tone, q.ev, { ...(q.pri <= PRI.threat ? { ms: URGENT_MS } : {}), ...q.opt, now: true });
}

// Весть над картой — не длиннее 12 слов: целые фразы с начала; длинная первая фраза режется по запятой или двоеточию,
// а если и так не выходит — по двенадцатому слову с многоточием. Полный текст всегда есть в ленте.
function clip(text) {
  if (words(text) <= TOAST_WORDS) return text;
  let out = splitLead(text, TOAST_WORDS).lead.replace(/\.$/, '');
  if (words(out) <= TOAST_WORDS) return out;
  const parts = out.split(/(?<=[:;,])\s+|\s+(?=[—(])/); let acc = '';
  for (const p of parts) { const next = acc ? acc + ' ' + p : p; if (words(next) > TOAST_WORDS) break; acc = next; }
  if (words(acc) >= 4) return acc.replace(/[:;,]$/, '') + '…';
  return out.split(/\s+/).slice(0, TOAST_WORDS).join(' ') + '…';
}

// ── слияние: одна весть вместо пачки ──
function group(key, item, render) {
  const g = C.groups[key] || (C.groups[key] = { items: [], first: day(), last: day(), render });
  g.items.push(item); g.last = day();
}
function flushGroups(force) {
  for (const [key, g] of Object.entries(C.groups)) {
    if (!force && day() - g.last < (QUIET_DAYS[key] || 2) && day() - g.first < MERGE_DAYS) continue;
    delete C.groups[key];
    const r = g.render(g.items);
    if (r) enqueue(r.text, r.tone || 'info', r.ev || null, {});
  }
}
const menOf = (text) => { const m = /(\d[\d\s\u00a0]*)\s*воин/.exec(String(text || '')); return m ? Number(m[1].replace(/[\s\u00a0]/g, '')) : 0; };
const numRu = (n) => Math.round(n).toLocaleString('ru-RU');
const plural = (n, one, few, many) => { const a = n % 10, b = n % 100; return a === 1 && b !== 11 ? one : a >= 2 && a <= 4 && (b < 12 || b > 14) ? few : many; };
function musteredRu(items) {
  // один сбор за 60 дней — вестью; следующие отряды того же созыва видны на карте и в ленте
  if (C.last.muster != null && day() - C.last.muster < MUSTER_DAYS) { for (const x of items) feed(x.text, 'info', x.ev, false); return null; }
  C.last.muster = day();
  if (items.length === 1) return { text: items[0].text, ev: items[0].ev };
  const men = items.reduce((a, x) => a + menOf(x.text), 0);
  const big = items.reduce((a, b) => (menOf(b.text) > menOf(a.text) ? b : a));
  return { text: `Собралось ${numRu(men)} ${plural(men, 'человек', 'человека', 'человек')} из ${items.length} ${plural(items.length, 'края', 'краёв', 'краёв')}`, ev: big.ev };
}
function builtRu(items) {
  if (items.length === 1) return { text: items[0].text, tone: 'good', ev: items[0].ev };
  return { text: `Готово строек: ${items.length}. ${items.map((x) => String(x.ev.text || '').split(' — ')[0]).join(', ')}`, tone: 'good', ev: items[0].ev };
}

/**
 * Весть идёт через очередь. true — разобрано здесь (поставлено в очередь, слито или ушло в ленту), false — показать сразу.
 * Сразу и мимо очереди: отказ и ошибка, отклик на собственный приказ, весть с кнопкой, которая ждёт касания.
 */
export function calmToast(text, tone, ev, opt) {
  text = String(text || '');
  if (!S.st) return false;
  const k = ev && ev.kind;
  if (tone === 'bad' && (!ev || k === 'command')) { feed(text, tone, ev, true); return false; }
  // не вести: место, где это и так лежит, названо в шапке файла
  if (ev && ev.deed) { feed(text, 'good', ev, false); return true; }
  if (ev && ev.advice) return true;
  if (ev && ev.person && /запомнит это|просит (милости|дара)/.test(text)) { feed(text, tone, ev, false); return true; }
  if (/^Раскрыт замысел/.test(text) && C.last.plotDay === day()) return true; // эта же весть уже пришла от автопаузы
  if (/^(Ничего не нашли|Замысел (не )?удался)/.test(text)) { feed(text, tone, ev, true); return false; } // итог своего замысла — сразу, как отклик на приказ
  if (opt && (opt.keep || opt.action) && !(ev && ev.chapterEnd)) return false; // отклик на свой приказ и подсказка с кнопкой
  // вести своего боя — сразу: Круг, который вёл воевода, зовёт к столу, а распавшийся бой объясняет, куда делось окно
  if (k === 'battle_round' || k === 'battle_off') { feed(text, tone, ev, true); return false; }
  if (!ev && tone !== 'info') return false; // страничные итоги действий («Зарок дан», «Летопись восстановлена»)
  if (k === 'mustered') { group('mustered', { text, ev }, musteredRu); return true; }
  if (k === 'built') { group('built', { text, ev }, builtRu); return true; }
  if (k === 'supply_red') {
    if (C.last.supply != null && day() - C.last.supply < SUPPLY_DAYS) { feed(text, 'bad', ev, false); return true; }
    C.last.supply = day();
    // в ленте — весь текст хоста (войско тает от болезней и голода); над картой — где и что делать
    enqueue(text, 'bad', ev, { ...opt, short: 'Голод в войске: ' + String(ev.text || '').split(' не прокормит')[0] + '. Люди гибнут — уведите часть' });
    return true;
  }
  if (k === 'enemy_near') {
    // хост шлёт эту весть один раз на войско: каждое новое войско — весть-угроза. Только то же самое войско
    // второй раз за 60 дней (хост напоминает после загрузки) идёт в ленту
    const id = ev.army || text;
    if (C.nearArmy[id] != null && day() - C.nearArmy[id] < ENEMY_NEAR_DAYS) { feed(text, 'bad', ev, false); return true; }
    C.nearArmy[id] = day();
    enqueue(text, 'bad', ev, opt); return true;
  }
  if (k === 'birth') {
    const me = String((S.st.hud && S.st.hud.name) || '').split(' ')[0];
    if (!me || !String(ev.text || text).includes(me)) { feed(text, tone, ev, false); return true; } // не дитя правителя — в ленту и «Итог года»
  }
  enqueue(text, tone, ev, opt);
  return true;
}

/**
 * Окно автопаузы или тихая весть? true — окна не будет: весть уже в очереди, часы идут (app.js pushWindow вернёт false).
 * Голод в войске — весть с переходом к войску. «Враг у границы» — окном, если войско уже стоит в нашем крае, и
 * первый раз за каждую войну; остальные войска — весть-угроза (каждое). Раскрытый замысел — весть, решение ждёт
 * в листе «Замыслы».
 */
function nearOf(e) {
  const st = S.st || {}, armies = (st.war && st.war.armies) || (st.map && st.map.armies) || [];
  const a = armies.find((x) => x.id === e.army) || {}, c = ((st.map && st.map.counties) || []).find((x) => x.id === e.county) || {};
  return { war: a.war ? 'w:' + a.war : 'r:' + (a.realm || a.owner || ''), inside: !!(c.mine || c.domain) };
}
export function calmWindow(e) {
  if (!e || e.user || !QUIET_KINDS.has(e.kind) || ownPause(e.kind)) return false;
  const text = e.title + (e.text ? ': ' + e.text : '');
  if (e.kind === 'enemy_near') {
    if (e.army && (S.st.threats || []).some((t) => t.army === e.army)) return false; // это набег на нас: окно с выбором
    const n = nearOf(e);
    if (n.inside) { C.nearWars[n.war] = day(); return false; }                          // враг в нашем крае — всегда окно
    if (C.nearWars[n.war] == null) { C.nearWars[n.war] = day(); return false; }         // первое войско этой войны — окно
  }
  if (e.kind === 'plot_found') { C.last.plotDay = day(); calmToast(text, 'bad', { ...e, plots: true }, { ms: 7000 }); return true; }
  calmToast(text, 'bad', e, {});
  return true;
}

/** На каждом состоянии (app.js applyState): счёт дней для слияния, война началась или кончилась, очередь. */
export function calmTick(st) {
  const war = !!(st && st.hud && st.hud.atWar);
  C.war = war;
  // «первое войско — окном» считается по каждой войне: кончилась война — её счёт снят, новая война начнёт свой
  const wars = new Set(((st && st.map && st.map.wars) || []).filter((w) => w.mine).map((w) => 'w:' + w.id));
  for (const k of Object.keys(C.nearWars)) if (!war || (k.startsWith('w:') && !wars.has(k))) delete C.nearWars[k];
  flushGroups(false);
  pump();
}

/** Новая партия или загрузка: очередь и лента прежней партии в новую не переходят. */
export function calmReset() {
  C.queue.length = 0; C.feed.length = 0; C.unseen = 0; C.groups = {}; C.last = {}; C.seen = {}; C.war = false; C.nearWars = {}; C.nearArmy = {}; C.shownAt = -1e9; C.shownPri = 9; C.pumpAt = 0;
  paintBadge();
  if (!C.timer) C.timer = setInterval(() => { if (S.st) { flushGroups(false); pump(); } }, 500);
}

// для проверок: состояние очереди и ленты
if (typeof window !== 'undefined') window.__calm = { state: () => ({ queue: C.queue.length, feed: C.feed.length, unseen: C.unseen, groups: Object.keys(C.groups) }), feed: () => C.feed, queue: () => C.queue.map((q) => ({ text: q.text, pri: q.pri, wait: Math.round(q.wait) })), flush: () => { flushGroups(true); C.shownAt = -1e9; pump(true); } };
