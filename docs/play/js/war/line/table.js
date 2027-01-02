// Стол «Колонны» (спецификация 22, §13.1): Колонны, над каждой к20 и «Надо N+», Круги, общий Дух сторон.
// Один Наказ на Круг одним жестом: касание карты (Запас, Приём или Наказ) — касание Колонны — «Сыграть».
//
// Стол один на два случая: песочница (водитель host.js) и бой мира (водитель live.js); различие — в водителе. У боя мира
// между Наказом и Броском проходят дни: их проживает водитель, стол показывает (stage 'wait').
//
// Правил, их чисел и их слов здесь нет. Всё, что видно на столе, — поля объекта боя от ведущего (CONTRACT.md): «Надо», будущие «Надо» (ifEnter, ifCol), разбор (parts), броски, ступени исхода, Дух, шанс, сцены
// сказания, подсказки на Круг, справка «Как играть». Стол их показывает, запоминает, что выбрал игрок, и отправляет
// один ход. Отказ ведущего — строкой на месте. Новых окон стол не открывает: разбор, карты Колонны, Дух, справка и
// ход боя — нижние листы внутри стола.
//
// Слова (24 §3.2, пакет Т0): на экране Круга — не больше 60 слов вместе с кнопками. На виду то, что нужно для одного
// решения — какой Наказ какой Колонне: Мощь сторон числом, «Надо N+», метки, рука с именами Приёмов, Дух и шанс. Имена
// отрядов, день Круга, строки Бросков и пояснения — в подписях для чтения с экрана, в листах по касанию и в «Ходе боя».
//
// Первый бой игрока и сказания (учебный стол, teach) объясняют знаки словами, каждый один раз за бой — до 80 слов на
// экран: строка под рукой — слова ведущего (tale.hintRu или help[order]); над Колонной стоит её имя, у чисел на картах —
// слово «Мощь», у потери после Броска — слово «Дух», у местности — «обороне»; на расстановке карты названы по имени, а
// прогноз стоит полной строкой ведущего. В следующих боях те же числа стоят на тех же местах без слов; слово «Мощь»
// остаётся на расстановке, пока на ней нет ряда Готовых строёв: с ним место слов занимают имена строёв и их шансы.
//
// Ход игрока (23 §5): главная кнопка Круга — «Сыграть и бросить кости» по выбранному Наказу; без выбора — второстепенная
// «Бросить без Наказа». Воевода советует по касанию («Совет воеводы»: касание выделяет карту и Колонну, кости не летят), а
// доиграть бой за игрока, отступить и «Как играть» — в меню «⋯» шапки.
import { S, closeWindow, openWindow, toast } from '../../app.js';
import { sfx } from '../../sfx.js';
import { flyDice, burst, still } from '../../dice.js';
import { paintReady } from '../../art.js';
import { openLine } from './host.js';
import { icon } from './icons.js';
import { workArt, hasWorkArt } from './works.js';
import { esc, num, menRu, artStyle, stackCard, reserveCard, handCard, backCard, sideFace, unitRow, beads } from './cards.js';
import { needButton, needSheet, natOf, signText } from './need.js';
import { deployView, layoutOf, moveCard, placeOf, sameLayout, formsOf, formOf, adviserOf, mineOf, hasArray, arrayPanel, arraySheet, draftOf, nameOf } from './deploy.js';
import { reportView, logSheet } from './report.js';

const H = (html) => { const t = document.createElement('template'); t.innerHTML = html.trim(); return t.content.firstElementChild; };
const STEP_MS = 800, FLY_MS = 1150, DRAG_PX = 10, TAP_MS = 300;
const daysRu = (n) => { const a = n % 100, b = a % 10; return n + ' ' + (a > 10 && a < 20 ? 'дней' : b === 1 ? 'день' : b >= 2 && b <= 4 ? 'дня' : 'дней'); };
// Первый бой игрока (проба или настоящий): строка под рукой объясняет ход словами ведущего. Память — в localStorage, на мир не влияет.
const SEEN = 'mk.play.line.seen.v1';
const firstBattle = () => { try { return !localStorage.getItem(SEEN); } catch (e) { return false; } };
const battleSeen = () => { try { localStorage.setItem(SEEN, '1'); } catch (e) { /* приватный режим */ } };
/** Учебный стол: первый бой игрока или сказание (проба боя) — знаки стола подписаны словами. */
const teach = (T) => !!(T.first || (T.drv && T.drv.battle && T.drv.battle.tale));

/** Окно стола. e.tale — 'trial' | 'winchester_860' (песочница) или e.drv — водитель боя мира (или обещание водителя). */
export function lineWindow(e = {}) {
  const root = H('<div class="ln" lang="ru" data-stage="load"><div class="ln-main"><p class="ln-load">Ставим стол…</p></div><div class="ln-sheet" hidden></div></div>');
  const T = { root, tale: e.drv ? '' : e.tale || 'trial', drv: null, stage: 'load', scene: 0, sel: null, target: null, hint: '', bad: false, ask: false, busy: false, lay: null, pv: null, pvMiss: false, edit: false, remember: false, adv: false, rest: false, first: firstBattle(), rev: null, wait: null, fly: null, timers: [], drag: null, dragEnd: 0, tapAt: performance.now(), closed: false, auto: () => autoPlay(T) };
  root._ln = T;
  root.addEventListener('click', (ev) => onClick(T, ev));
  root.addEventListener('pointerdown', (ev) => dragStart(T, ev));
  Promise.all([e.drv || openLine(S, T.tale), paintReady.catch(() => null)]).then(([drv]) => { T.drv = drv; start(T); }).catch((err) => fail(T, err));
  return root;
}

const main = (T) => T.root.querySelector('.ln-main');
const B = (T) => T.drv.battle;
/**
 * Что показывает стол: пока кости летят — бой, каким он был до хода (Дух, шанс, метки, Мощь); легли — новый. На расстановке,
 * когда игрок сменил строй, — тот же бой со своими картами по новому строю и числами прогноза ведущего.
 */
const V = (T) => (T.rev && !T.rev.done && T.rev.was ? T.rev.was : T.stage === 'deploy' && T.lay && !atHost(T) ? draftOf(B(T), T.lay, T.pv, T.pvMiss) : B(T));
/** Строй на экране — тот, что стоит у ведущего: прогноз уже в объекте боя. */
const atHost = (T) => sameLayout(T.lay, layoutOf(B(T)));
const scenesOf = (b) => (b.tale && b.tale.scenes) || [];
const helpOf = (b, id) => (b.help || []).find((h) => h.id === id) || null;

const live = (T) => !!(T.drv && T.drv.live);
/** Второй тап двойного касания не должен попасть в кнопку, которая только что встала под палец. */
const guard = (T) => { if (!T.autoOn) T.tapAt = performance.now(); };

/** Ведущий не ответил: строка об ошибке и «Назад». Запасного боя нет. */
function fail(T, err, title = 'Стол не накрыт') {
  stopFly(T);
  T.stage = 'fail'; T.busy = false; T.root.dataset.stage = 'fail';
  const why = String((err && err.message) || err || '');
  main(T).innerHTML = `<div class="ln-fail" role="alert"><p class="ln-load">${esc(title)}</p><p class="ln-fail__why">${icon('panic', { size: 14 })}${esc(why)}</p></div>
    <footer class="ln-foot"><div class="ln-foot__row"><button class="mk-btn mk-btn--primary ln-btn" data-ln="leave" data-auto="1">Назад</button></div></footer>`;
}

function start(T) {
  const b = B(T);
  T.sel = null; T.target = null; T.hint = ''; T.bad = false; T.ask = false; T.rev = null; T.busy = false;
  T.lay = { ...layoutOf(b), sel: null }; T.pv = null; T.pvMiss = false; T.edit = false; T.remember = false; T.adv = false; T.rest = false; T.first = firstBattle();
  if (T.drv.resumed && (b.rounds || []).length) T.scene = scenesOf(b).length; // вступление уже видели
  T.stage = T.scene < scenesOf(b).length ? 'intro' : stageOf(b);
  if (T.drv.resumed && T.stage === 'order') T.hint = 'Бой ждал вас.';
  T.drv.resumed = false;
  render(T);
}
const stageOf = (b) => (b.decided || b.phase === 'done' ? 'done' : b.phase === 'deploy' ? 'deploy' : 'order');

// ── Отрисовка ────────────────────────────────────────────────────────────────────────
function render(T) {
  const b = B(T);
  if (T.root.dataset.stage !== T.stage) guard(T);
  if (T.stage !== 'deploy') T.edit = false; // перестановка — только до боя
  T.root.dataset.stage = T.stage;
  T.root.dataset.cols = String(b.columns || (b.cols || []).length);
  T.root.dataset.teach = teach(T) ? '1' : '';
  { const si = T.stage === 'order' ? selInfo(T) : null; T.root.dataset.sel = si ? si.kind : ''; }
  const m = main(T);
  if (T.stage === 'intro') { m.innerHTML = introView(T); return; }
  if (T.stage === 'deploy') {
    // Первый экран — строй на том же столе, что и Круг: строй игрока (deploy.mine), ряд Готовых строёв и «В бой»; у
    // прежнего ведущего — строй воеводы и два ответа. Карты своих Колонн строками (перестановка) лежат тут же, но закрыты,
    // пока игрок их не попросил.
    const full = deployView(b, T.lay, { pv: T.pv, pvMiss: T.pvMiss, busy: T.busy, isAuto: isAuto(T), canEdit: canEdit(T), hint: T.hint, bad: T.bad, remember: T.remember });
    m.innerHTML = head(T, 'Расстановка') + (T.edit ? full : foeBar(T) + field(T) + meBar(T) + deployCall(T) + `<div class="ln-dedit" hidden>${full}</div>`);
    return;
  }
  if (T.stage === 'done') {
    battleSeen();
    m.innerHTML = head(T, 'Итог', false) + reportView(b, T.drv.report, { again: !!T.drv.restart }); // что это итог, говорит сам лист: «Победа», «Поражение»
    return;
  }
  m.innerHTML = head(T) + foeBar(T) + field(T) + meBar(T) + (T.stage === 'reveal' ? revealPanel(T) : T.stage === 'wait' ? waitPanel(T) : handZone(T) + foot(T));
}

/** Шапка стола узкая: место без графства в скобках («Рединг»); полное имя — в листах и в подписи. */
const shortPlace = (b) => String(b.titleShortRu || b.titleRu || '').replace(/\s*\([^)]*\)$/, '');

function head(T, label, chip = true) {
  const b = V(T), rev = T.stage === 'reveal' && T.rev ? T.rev.round : null;
  const r = rev ? rev.n : (b.round || 0), name = label || (rev ? rev.nameRu : b.roundNameRu) || '';
  // пройденные Круги и текущий; сколько их всего, стол не знает и не рисует
  const pips = Array.from({ length: r + 1 }, (_, i) => `<i class="${i < r ? 'is-done' : 'is-on'}"></i>`).join('');
  // сказание и проба боя: на расстановке под именем — когда это было и что бой не из летописи (слова ведущего)
  const when = T.stage === 'deploy' && b.tale && b.dateRu ? `<small>${esc(b.dateRu)}</small>` : '';
  return `<header class="ln-head">
    <button class="ln-headbtn" data-ln="leave" aria-label="Выйти из боя"><svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="M15 4 7 12l8 8" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"/></svg></button>
    <div class="ln-head__t" title="${esc((live(T) && T.stage !== 'done' && S.st && S.st.dateText) || b.dateRu || '')}"><b aria-label="${esc(b.titleRu || b.titleShortRu || '')}">${esc(shortPlace(b))}</b>${when}</div>
    ${chip ? `<div class="ln-round" aria-label="${esc(name)}${label ? '' : ', Круг ' + (r + 1)}"><b>${esc(name)}</b>${label ? '' : `<span class="ln-round__pips">${pips}</span>`}</div>` : '<span></span>'}
    ${menuRows(T).length > 1 ? '<button class="ln-headbtn" data-ln="menu" aria-label="Ещё: доиграть воеводой, отступить, как играть"><svg viewBox="0 0 24 24" width="24" height="24" aria-hidden="true" fill="currentColor"><circle cx="5" cy="12" r="2.3"/><circle cx="12" cy="12" r="2.3"/><circle cx="19" cy="12" r="2.3"/></svg></button>'
    : `<button class="ln-headbtn" data-ln="help" aria-label="Как играть">${icon('help', { size: 22 })}</button>`}
  </header>`;
}

function foeBar(T) {
  const b = V(T), s = b.sides[1 - b.me];
  const most = s.reserveCount > 0 && s.handCount > 0 ? 1 : 4; // рядом и Запас, и Приёмы: по одной рубашке, число говорит остальное
  const backs = (n, label) => (n > 0 ? `<span class="ln-hid__grp"><small>${label}</small>${Array.from({ length: Math.min(n, most) }, () => backCard(label + ': скрытая карта')).join('')}<b>${esc(n)}</b></span>` : '');
  const mor = s.morale;
  return `<section class="ln-side ln-side--foe">
    <button class="ln-side__who" data-ln="morale" data-side="${s.side}" aria-label="${esc(s.nameRu)}. Дух ${Math.max(0, mor)} из ${esc(s.moraleStart)}. Показать, из чего он сложился">
      ${sideFace(s.lead)}<span class="ln-side__name"><b>${esc(s.nameRu)}</b><span class="ln-side__mor"><small>Дух</small>${beads(mor, s.moraleStart)}<b>${Math.max(0, mor)}</b></span></span>
    </button>
    <div class="ln-hid">${backs(s.reserveCount, 'Запас')}${backs(s.handCount, 'Приёмы')}</div>
  </section>`;
}
function meBar(T) {
  const b = V(T), s = b.sides[b.me];
  const mor = s.morale;
  return `<section class="ln-side ln-side--me">
    <button class="ln-side__who" data-ln="morale" data-side="${s.side}" aria-label="Мы: ${esc(s.nameRu)}. Дух ${Math.max(0, mor)} из ${esc(s.moraleStart)}. Показать, из чего он сложился">
      ${sideFace(s.lead)}<span class="ln-side__name"><b>Вы</b><span class="ln-side__mor"><small>Дух</small>${beads(mor, s.moraleStart)}<b>${Math.max(0, mor)}</b></span></span>
    </button>
    ${chanceBox(b, T.stage === 'deploy' && teach(T), T.stage === 'deploy' && b !== B(T) ? B(T) : null)}
  </section>`;
}
/**
 * Шанс — слова ведущего (chanceTextRu). На расстановке учебного боя строка стоит целиком: «Удержим поле в 56 случаях из
 * 100» — так игрок читает, что это за число. Дальше она короче: её первое слово и то же число («Удержим 56 из 100»);
 * полная — в подписи. Любую другую строку ведущего стол показывает как есть. Счёта здесь нет.
 *
 * Игрок сменил строй (was — бой, как он стоит у ведущего): рядом с новым числом — прежнее, «Удержим 37, было 43» со стрелкой:
 * стало ли лучше, видно сразу («из 100» — в подписи ряда строёв под полосой). Оба числа — ответы ведущего.
 */
const CHANCE = /^(\S+) поле в (\d+) (случа\S+) из 100$/;
function chanceBox(b, whole = false, was = null) {
  const full = String(b.chanceTextRu || ''), m = CHANCE.exec(full), p = was ? CHANCE.exec(String(was.chanceTextRu || '')) : null;
  if (m && p) {
    // знаки названы по «Надо»: harder — остриём вверх, easier — вниз; здесь вверх — шанс вырос
    const d = Number(m[2]) - Number(p[2]), ru = d > 0 ? 'лучше' : d < 0 ? 'хуже' : 'так же';
    return `<div class="ln-chance ln-chance--new ${d > 0 ? 'is-up' : d < 0 ? 'is-down' : ''}" role="img" aria-label="${esc(full)}. Было ${esc(p[2])}: ${ru}" title="${esc(full)}"><small>${esc(m[1])}</small> <b>${esc(m[2])}</b><br><span class="ln-chance__was">${d ? icon(d > 0 ? 'harder' : 'easier', { size: 12 }) : ''}${ru}, было ${esc(p[2])}</span></div>`;
  }
  return `<div class="ln-chance${whole ? ' ln-chance--whole' : ''}" role="img" aria-label="${esc(full)}" title="${esc(full)}">${!m ? esc(full) : whole ? `<small>${esc(m[1])} поле в</small> <b>${esc(m[2])}</b> ${esc(m[3])} из 100` : `<small>${esc(m[1])}</small> <b>${esc(m[2])}</b> из 100`}</div>`;
}

// что выбрано и куда это можно сыграть — только из полей ведущего
function selInfo(T, sel = T.sel) {
  const b = B(T), s = sel;
  if (!s) return null;
  if (s.type === 'unit') {
    const u = (b.reserve || []).find((x) => String(x.id) === String(s.id)); if (!u) return null;
    const at = (col) => (u.ifEnter || []).find((y) => y.col === col);
    return { kind: 'unit', name: u.nameRu, who: [u.nameRu, u.suitRu, menRu(u.men)].filter(Boolean).join(', '), text: '', body: (col) => ({ order: 'unit', unit: u.id, col }), cols: (u.ifEnter || []).map((x) => x.col),
      next: (col, where) => { const x = at(where); return where === col && x ? x.need : null; },
      note: (col) => { const x = at(col); return x && x.freshOk && x.fresh ? `«Свежие силы» +${x.fresh}` : ''; } };
  }
  if (s.type === 'card') {
    const c = (b.hand || []).find((x) => x.id === s.id); if (!c) return null;
    const noCol = !(c.cols || []).length;
    return { kind: 'card', name: c.nameRu, text: c.textRu, noCol, body: (col) => (noCol ? { order: 'card', card: c.id } : { order: 'card', card: c.id, col }), cols: c.cols || [],
      next: (col, where) => { const x = (c.ifCol || []).find((y) => y.col === col); return x && x.needs ? x.needs[where] : null; },
      note: (col) => { const x = (c.ifCol || []).find((y) => y.col === col); return (x && x.noteRu) || c.textRu || ''; } };
  }
  const o = (b.orders || []).find((x) => x.kind === s.id); if (!o) return null;
  return { kind: 'order', name: o.nameRu, text: o.textRu, body: (col) => ({ order: o.kind, col }), cols: o.ifCol ? o.ifCol.map((x) => x.col) : (b.cols || []).map((c) => c.col),
    next: (col, where) => { const x = (o.ifCol || []).find((y) => y.col === col); return x && x.needs ? x.needs[where] : null; },
    note: () => o.textRu || '' };
}
/** Наказы, которые дают Колонне (кнопки первого ряда); «без Наказа» и «воевода» — кнопки второго ряда. */
const colOrders = (b) => (b.orders || []).filter((o) => o.kind !== 'none' && o.kind !== 'auto');
const orderOf = (b, kind) => (b.orders || []).find((o) => o.kind === kind) || null;

function field(T) {
  const b = V(T), si = T.stage === 'order' ? selInfo(T) : null, landedAll = !!T.rev && T.rev.done;
  const round = T.rev ? T.rev.round : null;
  const one = (b.cols || []).length === 1;
  const foe = 1 - b.me, tch = teach(T), dep = T.stage === 'deploy';
  // лицо карты: сказание в одну Колонну — полное; расстановка — слово «Мощь», в учебном бою и имя; Круг — число (в учебном бою со словом)
  // С рядом Готовых строёв имена карт и слово «Мощь» уходят под касание: их место в пределе слов — у имён строёв.
  const strip = dep && hasArray(b);
  const face = one ? {} : { name: dep && tch && !strip, word: (dep && !strip) || tch, count: false };
  const lanes = (b.cols || []).map((c, i) => {
    const t = (b.tiles || [])[i] || {};
    const roll = round ? (round.rolls || []).find((x) => x.col === c.col) : null;
    const next = si && !si.noCol ? (T.target != null ? si.next(T.target, c.col) : si.cols.includes(c.col) ? si.next(c.col, c.col) : null) : null;
    const sideOfCard = (id) => ((c.units || []).find((u) => u.id === id) || {}).side;
    const marks = (side) => {
      const st = (c.status || []).filter((x) => x.side === side).map((x) => `<span class="ln-mark ln-mark--${esc(x.id)}">${icon(x.art || x.id, { size: 12 })}${esc(x.ru)}</span>`).join('');
      // стрелка рода: from — карта, чья Надбавка; рисуется у её стороны остриём к врагу. Число уже учтено в «Надо».
      const ar = (c.arrows || []).filter((a) => sideOfCard(a.from) === side).map((a) => `<span class="ln-mark ln-mark--arrow">${icon(side === b.me ? 'harder' : 'easier', { size: 10 })}${esc(a.textRu || '')} <b>+${esc(a.v)}</b></span>`).join('');
      return st + ar;
    };
    const res = (side) => {
      if (!roll || roll.winner === side) return '';
      const loss = (roll.moraleLoss || [])[side];
      // одна строка «что случилось» на Колонну: знак исхода (наш Бросок или нет), ступень словом и потеря Духа — числом с
      // бусиной Духа, той же, что в полосах сторон (в учебном бою — и словом «Дух»); вся строка ведущего — в подписи и в «Ходе боя»
      return `<span class="ln-res ln-res--${esc(roll.rung)} ln-res--${side === b.me ? 'me' : 'foe'}" data-res="${c.col}" aria-label="${esc(roll.textRu)}"><b>${icon(side === b.me ? 'bad' : 'ok', { size: 12 })}${esc(roll.rungRu)}</b>${loss ? `<small>−${esc(loss)}<i class="ln-bead" aria-hidden="true"></i>${tch ? 'Дух' : ''}</small>` : ''}</span>`;
    };
    let pick = '';
    if (si && !si.noCol) {
      const can = si.cols.includes(c.col), on = T.target === c.col;
      const why = 'Сюда это сыграть нельзя';
      pick = `<button class="ln-pick${can ? '' : ' is-off'}${on ? ' is-on' : ''}" data-ln="target" data-col="${c.col}"${can ? '' : ` data-why="${esc(why)}"`} aria-label="${esc(si.name)}: ${esc(c.nameRu)}${can ? '' : '. ' + why}" aria-pressed="${on}"><span>${on ? icon('ok', { size: 12 }) + 'сюда' : can ? (T.target == null ? 'сюда?' : icon('fresh', { size: 14 })) : icon('bad', { size: 12 })}</span></button>`;
    }
    // имя Колонны — над ней: слова ведущего о Наказах и Бросках («в Правое крыло», «слева») ссылаются на него. Оно стоит
    // в учебном бою; в следующих боях Колонны узнаются по месту, имя — в листе Колонны (касание карты). Пока игрок
    // выбирает, куда сыграть карту, на его месте стоит ответ Колонны — «сюда?»; Колонна выбрана — слово только у неё, у
    // прочих знак: их ещё можно коснуться
    return `<div class="ln-lane${roll ? ' is-rolled' : ''}${roll && landedAll ? (roll.winner === b.me ? ' is-won' : ' is-lost') : ''}" data-col="${c.col}" role="group" aria-label="${esc(c.nameRu)}"${artStyle(t.art)}>
      ${one || pick || !tch ? '' : `<span class="ln-lane__name">${esc(c.nameRu)}</span>`}
      ${stackCard(b, c, foe, face)}
      <div class="ln-marks ln-marks--foe">${marks(foe)}${res(foe)}</div>
      ${needButton(c, { next, roll, flying: !!roll && !T.rev.done })}
      ${roll && roll.sign && roll.signRu ? `<span class="ln-rolled" data-res="${c.col}" title="${esc(signText(roll))}">${icon(roll.sign > 0 ? 'good-sign' : 'bad-sign', { size: 12 })}${esc(roll.signRu)}</span>` : ''}
      <div class="ln-marks ln-marks--me">${res(b.me)}${marks(b.me)}</div>
      ${stackCard(b, c, b.me, face)}
      ${notable(t) ? `<button class="ln-tile" data-ln="tile" data-col="${c.col}" aria-label="Местность: ${esc(t.nameRu || '')}${t.work ? ', ' + esc(t.work.nameRu) : ''}${t.place ? ', обороне +' + esc(t.place) : ''}"><b>${esc(tileShort(t))}</b>${t.place ? `<small>${icon('place', { size: 12 })}${tch || (dep && !strip) ? 'обороне ' : ''}+${esc(t.place)}</small>` : ''}</button>` : ''}
      ${pick}
    </div>`;
  }).join('');
  return `<section class="ln-field${T.rev ? ' is-reveal' : ''}${T.rev && !T.rev.done ? ' is-flying' : ''}">${lanes}</section>`;
}

/**
 * Местность, о которой есть что сказать (своя Надбавка, работа или примета от ведущего). Ровное поле видно по картине
 * Колонны. Кому Надбавка, плашка говорит словом («обороне +1») в учебном бою и на расстановке без ряда Готовых строёв; в
 * следующих боях — тем же знаком и числом, слово — в подписи и в листе места (касание).
 */
/** Имя работы на плашке — одним словом («Ров», «Вешки», «Стена»): целиком оно в подписи и в листе места. */
const workShort = (n) => { const w = String(n || '').split(' '), i = /ая$/.test(w[0]) && w[1] ? 1 : 0; return w[i][0].toUpperCase() + w[i].slice(1); };
/** Плашка клетки: на ровном поле видна сама работа («Ров»), в ином месте — место и работа («Болото · Вешки»). */
const tileShort = (t) => (!t.work ? t.nameRu || '' : (t.id === 'field' ? '' : (t.nameRu || '') + ' · ') + workShort(t.work.nameRu));
const notable = (t) => !!(t && (t.place || t.work || (t.notesRu || []).length));

function hintText(T) {
  const b = B(T), si = selInfo(T);
  if (T.hint) return T.hint;
  if (T.ask === 'rest') return 'Точно? Дальше решит воевода.';
  if (T.ask) return 'Точно отступить? Бой на этом кончится.';
  if (T.adv && b.advice) return adviceText(b.advice);
  if (si) {
    // Выбор сделал сам игрок: слова ведущего о выбранном; куда его сыграть — говорит кнопка внизу, Колонна отмечена на
    // поле словом «сюда». Имя Приёма написано на его карте, имя Наказа — на нажатой кнопке; у отряда Запаса имя, род и
    // число воинов — здесь.
    const text = si.noCol || T.target == null ? si.text || '' : si.note(T.target) || '';
    return si.kind === 'unit' ? `${si.who}. ${text}`.trim() : text || si.name;
  }
  if (b.tale && b.tale.hintRu) return b.tale.hintRu; // сказание и проба: строка-указатель ведущего на этот Круг
  const when = live(T) ? timeHint(b) : '';
  // первый бой игрока, первый Круг: как ходить — словами ведущего из «Как играть»; дальше это живёт под «?»
  const how = T.first && !(b.rounds || []).length && !(b.world && b.world.orderGiven) ? helpOf(b, 'order') : null;
  // в бою мира место призыва занимает срок Броска: карты и кнопки обведены ободком, а слов на столе не больше 60
  // первые бои (advice.open ведущего): на месте призыва — сам совет; выделит ход всё равно только касание кнопки
  const call = !canPlay(b) || (b.world && b.world.orderGiven) ? '' : b.advice && b.advice.open && b.advice.kind !== 'none' ? adviceText(b.advice) : when ? '' : 'Коснитесь карты или кнопки.';
  return `${how ? how.textRu : call} ${when}`.trim();
}
/** Совет на Круг — одна строка слов ведущего: что сделать и что это даст; «почему» подробнее — в подписи строки. */
const adviceText = (a) => String(a.textRu || a.whyRu || '').replace(/[.\s]+$/, '') + '.';
/** Бой мира: когда Бросок. Игрок не гадает, почему кости ещё не летят; день Круга — в подписи строки. */
function timeHint(b) {
  const w = b.world || {}, n = Number(w.daysToRound), own = b.sides[b.me].order;
  const when = n > 0 ? `Бросок через ${daysRu(n)}.` : 'Бросок сегодня.';
  return w.orderGiven ? `${own && own.textRu ? 'Наказ: ' + own.textRu.replace(/^Вы: /, '') : 'Наказ отдан'}. ${when}` : when;
}
const hintTitle = (T) => { const b = B(T), w = b.world; return T.adv && b.advice && b.advice.whyRu ? b.advice.whyRu : live(T) && w && w.roundEndsRu ? `${b.roundNameRu || 'Круг'} — ${w.roundEndsRu}` : ''; };
function setHint(T, text, bad) {
  T.hint = text; T.bad = !!bad;
  const el = T.root.querySelector('.ln-hint'); if (!el) return; // на первом экране расстановки — его строка, на экране перестановки — её
  el.classList.toggle('is-bad', !!bad);
  el.innerHTML = (bad ? icon('panic', { size: 14 }) : '') + esc(text);
}

function handZone(T) {
  const b = B(T);
  const units = (b.reserve || []).map((u) => {
    const sel = !!T.sel && T.sel.type === 'unit' && String(T.sel.id) === String(u.id);
    return reserveCard(u, { sel, word: teach(T), off: (u.ifEnter || []).length ? '' : 'Этот отряд сейчас не ввести' });
  }).join('');
  const cards = (b.hand || []).map((c) => {
    const sel = !!T.sel && T.sel.type === 'card' && T.sel.id === c.id;
    return handCard(c, { sel, off: c.ok === false ? (c.whyNotRu || 'Сейчас не сыграть') : '' });
  }).join('');
  const none = !units && !cards; // рука пуста: места она не занимает, слов о ней нет
  const text = hintText(T), title = hintTitle(T);
  return `<section class="ln-hand${none ? ' is-empty' : ''}${!T.sel && !T.ask && hasOrders(b) ? ' is-calling' : ''}" aria-label="${none ? 'Запас пуст, Приёмов нет' : 'Запас и Приёмы'}">${units}${cards}</section>
    <p class="ln-hint${T.bad ? ' is-bad' : ''}" aria-live="polite"${title ? ` title="${esc(title)}"` : ''}>${T.bad ? icon('panic', { size: 14 }) : ''}${esc(text)}</p>`;
}

/** Есть чем распорядиться, кроме Запаса: тогда рука зовёт к себе ободком. */
const hasOrders = (b) => colOrders(b).length > 0 || (b.hand || []).some((c) => c.ok);
/** Есть из чего выбрать Наказ: карта Запаса, Приём или Наказ Колонне. */
const canPlay = (b) => hasOrders(b) || (b.reserve || []).some((u) => (u.ifEnter || []).length);

/**
 * Низ Круга (23 §5.1). Главная кнопка — всегда ход игрока: «Сыграть и бросить кости», когда выбраны карта и Колонна, или
 * «Бросить кости», когда выбирать не из чего. Пока выбор есть, а игрок не выбрал, бросок без Наказа — второстепенная.
 * «Пусть решает воевода» на столе нет: весь остаток боя доигрывает воевода из меню «⋯».
 */
function foot(T) {
  const b = B(T), si = selInfo(T);
  const ord = colOrders(b).map((o) => {
    const sel = !!T.sel && T.sel.type === 'order' && T.sel.id === o.kind;
    return `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--ord${sel ? ' is-sel' : ''}" data-ln="pick" data-type="order" data-id="${esc(o.kind)}" aria-pressed="${sel}">${icon('o-' + o.kind, { size: 16 })}<span>${esc(o.nameRu)}</span></button>`;
  }).join('');
  let row1 = ord ? `<div class="ln-foot__row ln-foot__row--ord">${ord}</div>` : '';
  let row2;
  if (T.ask) {
    const rest = T.ask === 'rest';
    row1 = '';
    row2 = `<button class="mk-btn ln-btn ln-btn--danger" data-ln="${rest ? 'rest-yes' : 'retreat-yes'}">${icon(rest ? 'commander' : 'retreat', { size: 16 })}${rest ? 'Да, доиграть' : 'Да, отступить'}</button><button class="mk-btn mk-btn--secondary ln-btn" data-ln="ask-no">Остаться</button>`;
  } else if (si) {
    // выбрана карта руки: дальше — только «куда» и «Сыграть…»; ряд Наказов уступает место словам ведущего о карте
    if (si.kind !== 'order') row1 = '';
    const ready = si.noCol || T.target != null;
    row2 = `<button class="mk-btn mk-btn--primary ln-btn ln-btn--go${ready ? '' : ' is-off'}" data-ln="play"${ready ? '' : ' aria-disabled="true"'}>${ready ? 'Сыграть и бросить кости' : 'Выберите Колонну'}</button>
      <button class="mk-btn mk-btn--secondary ln-btn ln-btn--side ln-btn--cancel" data-ln="cancel" aria-label="Отмена">${icon('bad', { size: 18 })}</button>`;
  } else if (b.world && b.world.orderGiven) {
    row2 = `<button class="mk-btn mk-btn--primary ln-btn ln-btn--go" data-ln="wait" data-auto="1" title="${esc(b.world.roundEndsRu || '')}"><span>К Броску</span></button>`;
  } else {
    const pick = canPlay(b), none = orderOf(b, 'none');
    const adv = pick && b.advice ? `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--side ln-btn--adv" data-ln="advice" aria-label="Совет воеводы" aria-pressed="${!!T.adv}">${icon('commander', { size: 16 })}<span>Совет</span></button>` : '';
    row2 = adv + (pick ? `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--roll" data-ln="roll"${none && none.textRu ? ` title="${esc(none.textRu)}"` : ''}><span>Бросить без Наказа</span></button>`
      : '<button class="mk-btn mk-btn--primary ln-btn ln-btn--go" data-ln="roll"><span>Бросить кости</span></button>');
  }
  return `<footer class="ln-foot${row1 ? ' has-ord' : ''}">${row1}<div class="ln-foot__row ln-foot__row--go">${row2}</div></footer>`;
}

/** Строки летописи боя, которых до этого хода не было. */
const newNotes = (T) => { const now = (B(T).world || {}).notesRu || [], was = ((T.rev.was || {}).world || {}).notesRu || []; return now.slice(was.length); };
function revealPanel(T) {
  const b = B(T), R = T.rev.round, done = T.rev.done;
  const ord = (R.orders || []).slice().sort((x, y) => (x.side === b.me) - (y.side === b.me));
  const ordIcon = (o) => icon(o.kind === 'unit' ? 'reserve' : o.kind === 'card' ? 'glory' : 'o-' + o.kind, { size: 14 }) || icon('commander', { size: 14 });
  // Наказы обеих сторон — то новое, чего до Броска игрок не знал. Исход каждой Колонны и Знак стоят в самой Колонне;
  // строки Бросков словами ведущего и причина Знака — в подписях этих меток, в разборе «Надо» (касание) и в «Ходе боя».
  return `<section class="ln-reveal" aria-live="polite" aria-label="${esc(R.nameRu)}">
    ${ord.map((o) => `<p class="ln-reveal__ord ln-reveal__ord--${o.side === b.me ? 'me' : 'foe'}">${ordIcon(o)}${esc(o.textRu)}</p>`).join('')}
    ${done ? newNotes(T).map((n) => `<p class="ln-reveal__note">${esc(n)}</p>`).join('') : ''}
  </section>
  <footer class="ln-foot"><div class="ln-foot__row">
    <button class="mk-btn mk-btn--primary ln-btn ln-btn--go" data-ln="next" data-auto="1">${done ? (stageOf(b) === 'done' ? 'Итог боя' : 'Дальше') : 'Пропустить'}</button>
  </div></footer>`;
}

/** Дни до Круга (бой мира): что приказано, сколько осталось. Место то же, что у исхода Круга, — стол не прыгает. */
function waitPanel(T) {
  const b = B(T), w = b.world || {}, W = T.wait, own = b.sides[b.me].order;
  const left = Math.max(0, Number(w.daysToRound) || 0), total = Math.max(W.total, left), gone = total - left;
  const text = (own && own.textRu) || W.label;
  // счёт дней — кружками (прожитый залит); словами он — в подписи: за полторы секунды ожидания строку всё равно не прочесть
  const count = W.retreat ? 'Отступаем' : left > 0 ? `До Круга ${daysRu(left)}${w.roundEndsRu ? ' — ' + w.roundEndsRu : ''}` : 'Сегодня Круг';
  return `<section class="ln-reveal ln-wait" aria-live="polite" aria-label="${esc(count)}">
    ${text ? `<p class="ln-reveal__ord ln-reveal__ord--me">${icon('commander', { size: 14 })}${esc(text)}</p>` : ''}
    ${W.retreat ? '' : `<div class="ln-wait__days" role="img" aria-label="${esc(count)}">${Array.from({ length: total }, (_, i) => `<i class="${i < gone ? 'is-gone' : ''}"></i>`).join('')}</div>`}
  </section>
  <footer class="ln-foot"><div class="ln-foot__row"><button class="mk-btn mk-btn--primary ln-btn ln-btn--go is-off" aria-disabled="true">${W.retreat ? 'Отступаем…' : 'Дни идут…'}</button></div></footer>`;
}
/** Водитель прожил день: перерисовать счёт. Стол закрыли или игру сменили — дни больше не идут. */
const onDay = (T) => () => {
  if (T.closed || !T.root.isConnected) { T.drv.stop(); return; }
  T.stage = 'wait'; render(T);
};

/**
 * Расстановка, первый экран: строй уже стоит. Ведущий прислал строй игрока (deploy.mine) — под столом ряд Готовых строёв с
 * шансом, совет воеводы и отметка «Запомнить строй»; прежний ведущий — два ответа: «Переставить карты» или «В бой».
 */
function deployCall(T) {
  const b = B(T), edit = canEdit(T), arr = hasArray(b), off = T.pvMiss || (T.pv && !T.pv.ok);
  const text = T.hint || (arr ? (T.pv && !T.pv.ok ? T.pv.whyNotRu : T.pvMiss ? NO_FORECAST : sameLayout(mineOf(b), T.lay) && mineOf(b).fixedRu) || '' : 'Строй поставил воевода.');
  const bad = T.bad || (!T.hint && off);
  return `${arr ? arrayPanel(b, T.lay, { remember: T.remember, canEdit: edit, cap: !T.hint }) : ''}<p class="ln-hint${bad ? ' is-bad' : ''}" aria-live="polite">${bad ? icon('panic', { size: 14 }) : ''}${esc(text)}</p>
  <footer class="ln-foot"><div class="ln-foot__row">
    ${edit ? `<button class="mk-btn mk-btn--secondary ln-btn${arr ? ' ln-btn--side' : ''}" data-ln="d-edit"${arr ? ' aria-label="Переставить карты"' : ''}>${arr ? 'Переставить' : 'Переставить карты'}</button>` : ''}
    <button class="mk-btn mk-btn--primary ln-btn ln-btn--go${T.busy || off ? ' is-off' : ''}" data-ln="d-go" data-auto="1"${off ? ' aria-disabled="true"' : ''}>В бой</button>
  </div></footer>`;
}
const NO_FORECAST = 'Ведущий не прислал прогноз для этого строя';

/** Картины вступления — tale.scenes[] от ведущего, по одной. */
function introView(T) {
  const b = B(T), list = scenesOf(b), sc = list[T.scene], last = T.scene === list.length - 1;
  const st = artStyle(sc.art);
  return `<section class="ln-intro">
    <div class="ln-intro__pic${st ? '' : ' is-bare'}"${st} role="img" aria-label="${esc(sc.titleRu)}"></div>
    <div class="ln-intro__txt"><small>Сказание · ${T.scene + 1} из ${list.length}</small><h2>${esc(sc.titleRu)}</h2><p>${esc(sc.textRu)}</p>${sc.sourceRu ? `<p class="ln-intro__src">${esc(sc.sourceRu)}</p>` : ''}</div>
  </section>
  <footer class="ln-foot"><div class="ln-foot__row">
    <button class="mk-btn mk-btn--secondary ln-btn ln-btn--side" data-ln="leave">Выйти</button>
    <button class="mk-btn mk-btn--primary ln-btn ln-btn--go" data-ln="intro-next" data-auto="1">${last ? 'К бою' : 'Дальше'}</button>
  </div></footer>`;
}

// ── Листы внутри стола ──────────────────────────────────────────────────────────────────
function openSheet(T, html) {
  const sh = T.root.querySelector('.ln-sheet');
  sh.innerHTML = `<button class="ln-sheet__scrim" data-ln="sheet-close" aria-label="Закрыть"></button>${html}`;
  sh.hidden = false;
}
function closeSheet(T) { const sh = T.root.querySelector('.ln-sheet'); sh.hidden = true; sh.innerHTML = ''; }
const xBtn = (label) => `<button class="ln-x" data-ln="sheet-close" aria-label="${label}">${icon('bad', { size: 16 })}</button>`;

function stackSheet(T, colId, side) {
  const b = V(T), c = b.cols.find((x) => x.col === colId);
  const units = (c.units || []).filter((u) => u.side === side);
  const mainId = ((c.main || []).find((m) => m.side === side) || {}).unit;
  const marks = (c.status || []).filter((x) => x.side === side).map((x) => `<li>${icon(x.art || x.id, { size: 14 })}<span><b>${esc(x.ru)}.</b> ${esc(x.textRu || '')}</span></li>`).join('');
  // свойства карт — один раз на лист, словами ведущего
  const traits = new Map(); for (const u of units) for (const t of u.traits || []) if (t.textRu && !traits.has(t.id)) traits.set(t.id, t);
  const arrows = (c.arrows || []).filter((a) => units.some((u) => u.id === a.from)).map((a) => `<li>${icon('harder', { size: 14 })}<span>${esc(a.textRu || '')} <b>+${esc(a.v)}</b></span></li>`).join('');
  return `<div class="ln-sheet__in" role="dialog" aria-label="Карты Колонны">
    <header class="ln-sheet__head"><div><b>${side === b.me ? 'Наши' : esc(b.sides[side].nameRu)} · ${esc(c.nameRu)}</b><small>${(c.power || [])[side] == null ? '' : `Мощь Колонны ${num(c.power[side])} · `}карт: ${units.length}</small></div>${xBtn('Закрыть карты')}</header>
    ${marks || arrows ? `<ul class="ln-notes">${marks}${arrows}</ul>` : ''}
    <ul class="ln-urows">${units.map((u) => unitRow(u, { main: u.id === mainId })).join('')}</ul>
    ${traits.size ? `<ul class="ln-traits">${[...traits.values()].map((t) => `<li><b>${esc(t.ru)}.</b> ${esc(t.textRu)}</li>`).join('')}</ul>` : ''}
  </div>`;
}
function tileSheet(T, colId) {
  const b = V(T), c = b.cols.find((x) => x.col === colId), t = (b.tiles || []).find((x) => x.col === colId) || {};
  const st = artStyle(t.art), ws = t.work ? artStyle(t.work.art) : '';
  return `<div class="ln-sheet__in" role="dialog" aria-label="Местность">
    <header class="ln-sheet__head"><div><b>${esc(t.nameRu || '')}${t.work ? ' · ' + esc(t.work.nameRu) : ''}</b><small>${esc(c.nameRu)}</small></div>${xBtn('Закрыть')}</header>
    <div class="ln-tilepics"><span class="ln-tilepic${st ? '' : ' is-bare'}"${st}>${st ? '' : icon('place', { size: 28 })}</span>${t.work ? `<span class="ln-tilepic${ws ? '' : ' is-bare'}"${ws}>${ws ? '' : hasWorkArt(t.work.art) ? workArt(t.work.art) : icon('brace', { size: 28 })}<small>${esc(t.work.nameRu)}</small></span>` : ''}</div>
    ${t.withoutRu ? `<p class="ln-sheet__note ln-without">${esc(t.withoutRu)}</p>` : ''}
    <ul class="ln-notes">${(t.notesRu || []).map((n) => `<li>${icon('place', { size: 14 })}<span>${esc(n)}</span></li>`).join('') || '<li><span></span><span>Особых примет у этого места нет.</span></li>'}</ul>
  </div>`;
}
function moraleSheet(T, side) {
  const b = V(T), s = b.sides[side], rule = helpOf(b, 'morale');
  return `<div class="ln-sheet__in" role="dialog" aria-label="Дух">
    <header class="ln-sheet__head"><div><b>Дух: ${Math.max(0, s.morale)} из ${esc(s.moraleStart)}</b><small>${side === b.me ? 'Мы · ' : ''}${esc(s.nameRu)} · ${menRu(s.men)}</small></div>${xBtn('Закрыть')}</header>
    <ul class="ln-parts">${(s.moraleParts || []).map((p) => `<li class="ln-part"><span class="ln-part__ru">${esc(p.ru)}</span><b>${p.v > 0 ? '+' + esc(p.v) : p.v < 0 ? '−' + Math.abs(p.v) : '0'}</b></li>`).join('')}
      <li class="ln-part ln-part--sum"><span class="ln-part__ru">Дух в начале боя</span><b>${esc(s.moraleStart)}</b></li></ul>
    ${s.lead ? `<p class="ln-sheet__note">${sideFace(s.lead, 28)}Полководец — ${esc(s.lead.nameRu)}</p>` : ''}
    ${rule ? `<p class="ln-sheet__rule">${esc(rule.textRu)}</p>` : ''}
  </div>`;
}
/** Меню «⋯» шапки: то, что решает не Круг, а весь бой, и справка. */
function menuRows(T) {
  const b = B(T), on = T.stage === 'order' && !T.busy;
  const row = (act, ic, name, text, cls = '') => `<li><button class="ln-orow${cls}" data-ln="${act}">${icon(ic, { size: 20 })}<span><b>${name}</b><small>${text}</small></span></button></li>`;
  return [on && orderOf(b, 'auto') ? row('rest', 'commander', 'Доиграть воеводой', 'Остаток боя решит он') : '',
    on && b.advice && canPlay(b) && !T.sel && !(b.world && b.world.orderGiven) ? row('advice', 'commander', 'Совет: ' + esc(adviceText(b.advice)), esc(b.advice.whyRu || '')) : '',
    on && b.canRetreat ? row('retreat', 'retreat', 'Отступить', 'Бой на этом кончится', ' ln-orow--retreat') : '',
    row('help', 'help', 'Как играть', 'Правила стола коротко')].filter(Boolean);
}
const menuSheet = (T) => `<div class="ln-sheet__in" role="dialog" aria-label="Ещё">
    <header class="ln-sheet__head"><div><b>${esc(B(T).titleShortRu || B(T).titleRu || 'Бой')}</b><small>${esc(B(T).roundNameRu || '')}</small></div>${xBtn('Закрыть')}</header>
    <ul class="ln-orows">${menuRows(T).join('')}</ul>
  </div>`;
/** «Как играть»: строки help[] от ведущего — только открытые на этой ступени боя. */
function helpSheet(T) {
  const b = T.drv ? B(T) : null, list = (b && b.help) || [];
  const ic = (h) => icon(h.art, { size: 18 }) || icon('help', { size: 18 });
  return `<div class="ln-sheet__in" role="dialog" aria-label="Как играть">
    <header class="ln-sheet__head"><div><b>Как играть</b><small>${esc((b && b.titleRu) || '')}</small></div>${xBtn('Закрыть')}</header>
    ${b && b.tale && b.tale.textRu ? `<p class="ln-sheet__text">${esc(b.tale.textRu)}</p>` : ''}
    <ul class="ln-help">${list.map((h) => `<li>${ic(h)}<span><b>${esc(h.titleRu)}.</b> ${esc(h.textRu)}</span></li>`).join('')}</ul>
  </div>`;
}

// ── Расстановка: касанием и перетаскиванием ───────────────────────────────────────────────
const canEdit = (T) => !!(B(T).deploy && B(T).deploy.canEdit);
/**
 * Что уходит ведущему по «В бой». Стоит Готовый строй — его имя (с картами: песочница знает только их); стоит строй воеводы
 * и запоминать его не просили — auto; иначе — карты по местам. remember — «Запомнить строй» (23 §7.2, команда 65).
 */
const deployBody = (T) => {
  const b = B(T), f = formOf(b, T.lay), lay = { cols: T.lay.cols, reserve: T.lay.reserve }, rem = T.remember ? { remember: true } : {};
  return f ? { ...lay, formation: f.id, ...rem } : isAuto(T) && !T.remember ? { auto: true } : { ...lay, ...rem };
};
const isAuto = (T) => { const a = adviserOf(B(T)); return !!a && sameLayout(T.lay, { cols: a.cols || [], reserve: a.reserve || [] }); };
const cardId = (T, raw) => [...T.lay.cols.flat(), ...T.lay.reserve].find((x) => String(x) === String(raw));

/** Поставить карту на место и спросить у ведущего прогноз для нового строя. */
async function place(T, id, to) {
  T.hint = ''; T.bad = false;
  if (id == null || placeOf(T.lay, id) === to) { T.lay.sel = null; render(T); return; }
  const lay = moveCard(T.lay, id, to);
  await setLay(T, lay, nameOf(B(T), lay));
}
/** Новый строй на столе: стоит ли он у ведущего уже — числа в объекте боя; нет — прогноз (deploy_preview). */
async function setLay(T, lay, form = null) {
  T.lay = { cols: lay.cols.map((c) => c.slice()), reserve: lay.reserve.slice(), form, sel: null };
  T.pv = null; T.pvMiss = false;
  if (atHost(T)) { render(T); return; }
  T.busy = true; render(T);
  const pv = await T.drv.preview({ cols: T.lay.cols, reserve: T.lay.reserve });
  T.busy = false; T.pv = pv; T.pvMiss = !pv;
  if (T.stage === 'deploy') render(T);
}

function dragStart(T, ev) {
  if (T.stage !== 'deploy' || T.busy || T.drag || !T.drv || !canEdit(T)) return;
  const el = ev.target.closest && ev.target.closest('.ln-drow');
  if (!el || !T.root.contains(el)) return;
  const d = T.drag = { id: cardId(T, el.dataset.id), el, x: ev.clientX, y: ev.clientY, pid: ev.pointerId, on: false, ghost: null, over: null };
  const move = (e) => {
    if (e.pointerId !== d.pid) return;
    if (!d.on) {
      if (Math.hypot(e.clientX - d.x, e.clientY - d.y) < DRAG_PX) return;
      d.on = true;
      const r = el.getBoundingClientRect();
      d.dx = d.x - r.left; d.dy = d.y - r.top;
      d.ghost = el.cloneNode(true); d.ghost.classList.add('ln-drow--ghost'); d.ghost.removeAttribute('data-ln');
      d.ghost.style.width = r.width + 'px'; d.ghost.style.height = r.height + 'px';
      T.root.appendChild(d.ghost);
      el.classList.add('is-lifted'); T.root.classList.add('is-dragging');
    }
    e.preventDefault();
    const box = T.root.getBoundingClientRect();
    d.ghost.style.transform = `translate(${e.clientX - box.left - d.dx}px, ${e.clientY - box.top - d.dy}px)`;
    const over = dropAt(T, e.clientX, e.clientY);
    if (over !== d.over) { if (d.over) d.over.classList.remove('is-over'); if (over) over.classList.add('is-over'); d.over = over; }
  };
  const end = (e) => {
    if (e.pointerId !== d.pid) return;
    window.removeEventListener('pointermove', move); window.removeEventListener('pointerup', end); window.removeEventListener('pointercancel', end);
    T.drag = null;
    if (!d.on) return; // простое касание: дальше сработает click — выбор карты
    T.dragEnd = performance.now();
    if (d.ghost) d.ghost.remove();
    T.root.classList.remove('is-dragging');
    const over = e.type === 'pointerup' ? dropAt(T, e.clientX, e.clientY) : null;
    if (!over) { render(T); return; }
    place(T, d.id, over.dataset.drop === 'res' ? 'res' : Number(over.dataset.drop));
  };
  window.addEventListener('pointermove', move, { passive: false }); window.addEventListener('pointerup', end); window.addEventListener('pointercancel', end);
}
function dropAt(T, x, y) {
  for (const z of T.root.querySelectorAll('[data-drop]')) { const r = z.getBoundingClientRect(); if (x >= r.left && x <= r.right && y >= r.top && y <= r.bottom) return z; }
  return null;
}

// ── Действия ─────────────────────────────────────────────────────────────────────────
async function onClick(T, ev) {
  const el = ev.target.closest('[data-ln]');
  if (!el || !T.root.contains(el)) return;
  if (performance.now() - T.tapAt < TAP_MS) return; // второй тап двойного касания: им открыли стол или сменили шаг
  if (performance.now() - T.dragEnd < 350) return;  // касание, которым закончилось перетаскивание
  const a = el.dataset.ln, d = el.dataset;
  if (a === 'sheet-close') { closeSheet(T); return; }
  if (el.closest('.ln-sheet')) closeSheet(T); // выбор в листе: лист закрывается, действие идёт дальше
  if (a === 'leave') { leave(T); return; }
  if (!T.drv || T.busy || T.stage === 'fail') return;
  const b = B(T);
  if (a === 'help') { openSheet(T, helpSheet(T)); return; }
  if (a === 'intro-next') { T.scene++; start(T); return; }
  if (a === 'need') {
    const c = b.cols.find((x) => String(x.col) === d.col); if (!c) return;
    if (T.stage === 'deploy' && T.pv && T.pv.ok && T.pv.cols) { const p = T.pv.cols.find((x) => String(x.col) === d.col); if (p) { openSheet(T, needSheet(b, c, { parts: p.parts, need: p.need, sign: p.sign, signRu: signText(p), title: c.nameRu + ' · для этого строя' })); return; } }
    if (T.stage === 'deploy' && (T.pvMiss || (T.pv && !T.pv.ok))) { setHint(T, (T.pv && T.pv.whyNotRu) || 'Ведущий не прислал прогноз для этого строя', true); return; }
    const roll = T.rev ? (T.rev.round.rolls || []).find((x) => x.col === c.col) : null;
    openSheet(T, needSheet(b, c, roll ? { need: roll.need, parts: roll.parts, sign: roll.sign, signRu: signText(roll), roll: T.rev.done ? roll : null, title: c.nameRu + ' · на момент Броска' } : {}));
    return;
  }
  if (a === 'stack') { openSheet(T, stackSheet(T, Number(d.col), Number(d.side))); return; }
  if (a === 'tile') { openSheet(T, tileSheet(T, Number(d.col))); return; }
  if (a === 'morale') { openSheet(T, moraleSheet(T, Number(d.side))); return; }
  if (a === 'log') { openSheet(T, logSheet(b, T.drv.report)); return; }
  if (a === 'menu') { openSheet(T, menuSheet(T)); return; }
  if (a === 'd-about') { openSheet(T, arraySheet(b, T.lay)); return; }
  if (a === 'again') {
    T.busy = true;
    const res = await T.drv.restart();
    if (!res.ok) { fail(T, new Error(res.error)); return; }
    T.scene = scenesOf(B(T)).length; start(T); return;
  }

  // расстановка
  if (a === 'd-edit') { T.edit = true; T.hint = ''; T.bad = false; render(T); return; }
  if (a === 'd-card') {
    if (!canEdit(T)) { setHint(T, 'В этом бою строй ставит воевода', false); return; }
    const id = cardId(T, d.id);
    T.lay.sel = T.lay.sel === id ? null : id; T.hint = ''; T.bad = false; render(T); return;
  }
  if (a === 'd-put') { if (T.lay.sel != null) await place(T, T.lay.sel, d.to === 'res' ? 'res' : Number(d.to)); return; }
  if (a === 'd-auto') { T.hint = ''; T.bad = false; await setLay(T, adviserOf(b), nameOf(b, adviserOf(b))); return; }
  if (a === 'd-was') { T.hint = ''; T.bad = false; await setLay(T, mineOf(b), layoutOf(b).form); return; }
  if (a === 'd-back') { T.edit = false; T.lay.sel = null; T.hint = ''; T.bad = false; render(T); return; }
  if (a === 'd-keep') { T.remember = !T.remember; render(T); return; }
  if (a === 'd-form') { // Готовый строй: карты раскладывает ведущий; негодный объясняет почему
    const f = formsOf(b).find((x) => x.id === d.id); if (!f) return;
    if (f.ok === false) { setHint(T, f.whyNotRu || 'Сейчас этот строй не поставить', true); return; }
    T.hint = f.warnRu || ''; T.bad = false; await setLay(T, f, f.id); return;
  }
  if (a === 'd-go') {
    if ((T.pv && !T.pv.ok) || (hasArray(b) && T.pvMiss)) { setHint(T, (T.pv && T.pv.whyNotRu) || (T.pvMiss ? NO_FORECAST : 'Ведущий такой строй не принял'), true); return; }
    T.busy = true;
    const before = b;
    render(T);
    const res = await T.drv.deploy(deployBody(T));
    T.lay.sel = null;
    settle(T, before, res); return;
  }

  // Круг
  if (d.why && a !== 'play') { setHint(T, d.why, true); return; }
  if (a === 'pick') {
    const same = T.sel && T.sel.type === d.type && String(T.sel.id) === d.id;
    T.sel = same ? null : { type: d.type, id: d.type === 'unit' ? Number(d.id) : d.id };
    T.target = null; T.hint = ''; T.bad = false; T.ask = false; T.adv = false;
    const si = selInfo(T);
    if (si && !si.noCol && b.cols.length === 1 && si.cols.length === 1) T.target = si.cols[0];
    render(T); return;
  }
  if (a === 'advice') { takeAdvice(T); return; }
  if (a === 'target') { T.target = Number(d.col); T.adv = false; T.hint = ''; T.bad = false; render(T); return; }
  if (a === 'cancel') { T.sel = null; T.adv = false; T.target = null; T.hint = ''; T.bad = false; render(T); return; }
  if (a === 'play') {
    const si = selInfo(T); if (!si) return;
    if (!si.noCol && T.target == null) { setHint(T, 'Сначала коснитесь Колонны', true); return; }
    const at = b.cols.length > 1 && !si.noCol ? (b.cols.find((c) => c.col === T.target) || {}).nameRu : '';
    await send(T, si.body(T.target), si.name + (at ? ' — ' + at : '')); return;
  }
  if (a === 'roll') { const o = orderOf(b, 'none'); await send(T, { order: 'none' }, o ? o.nameRu : ''); return; }
  if (a === 'wait') { await send(T, null, ''); return; }
  if (a === 'retreat' || a === 'rest') { T.ask = a; T.sel = null; T.target = null; T.adv = false; T.hint = ''; T.bad = false; render(T); return; }
  if (a === 'ask-no') { T.ask = false; render(T); return; }
  if (a === 'rest-yes') { await playRest(T); return; }
  if (a === 'retreat-yes') { await send(T, { order: 'retreat' }, ''); return; }
  if (a === 'next') {
    if (T.rev && !T.rev.done) { guard(T); if (T.fly) T.fly.skip(); else landed(T); return; }
    toStage(T); return;
  }
}

/** Совет воеводы: выделить на столе ход, который он выбрал бы (advice ведущего). Кости не летят — решает игрок. */
function takeAdvice(T) {
  const b = B(T), a = b.advice; if (!a) return;
  T.hint = ''; T.bad = false; T.ask = false;
  if (T.adv) { T.adv = false; render(T); return; } // второе касание убирает совет без выбора («без Наказа»)
  const sel = a.kind === 'unit' ? { type: 'unit', id: a.unit } : a.kind === 'card' ? { type: 'card', id: a.card } : colOrders(b).some((o) => o.kind === a.kind) ? { type: 'order', id: a.kind } : null;
  const si = sel && selInfo(T, sel);
  T.sel = si ? sel : null;
  T.target = si && !si.noCol && a.col != null && si.cols.includes(a.col) ? a.col : null;
  T.adv = true;
  render(T);
}
/** «Доиграть воеводой»: остаток боя — его Наказы, Круг за Кругом; на столе — последний Бросок и итог. */
async function playRest(T) {
  let before = B(T), res = { ok: true };
  T.ask = false; T.adv = false; T.rest = true; T.busy = true;
  while (stageOf(B(T)) === 'order') {
    before = B(T);
    T.wait = { label: 'Бой ведёт воевода', total: Number((before.world || {}).daysToRound) || 0, retreat: false };
    res = await T.drv.order(live(T) ? { order: 'auto' } : { order: 'auto', all: true }, onDay(T));
    if (!res.ok || T.closed || !T.root.isConnected || (B(T).rounds || []).length <= (before.rounds || []).length) break;
  }
  T.rest = false;
  settle(T, before, res);
}

/** Один ход ведущему (body — Наказ; null — Наказ уже отдан, ждём Круга). label — что приказано, пока ведущий не прислал своих слов. */
async function send(T, body, label) {
  const before = B(T);
  T.busy = true;
  T.wait = { label, total: Number((before.world || {}).daysToRound) || 0, retreat: !!body && body.order === 'retreat' };
  settle(T, before, await (body ? T.drv.order(body, onDay(T)) : T.drv.wait(onDay(T))));
}
/** Ответ на ход: новый Круг — кости летят; отказ — строкой на месте, бой остаётся прежним. */
function settle(T, before, res) {
  T.busy = false;
  if (T.closed || !T.root.isConnected) { // стол закрыли в тот самый день, когда бой решился: итог не теряется
    if (res.ok && T.drv.past && T.closed) openWindow({ kind: 'battle_log', from: T.drv.report.logFrom, title: 'Битва' });
    return;
  }
  T.ask = false;
  if (res.gone) { fail(T, new Error(res.error), 'Бой окончен'); return; }
  if (!res.ok) { T.stage = stageOf(B(T)); render(T); setHint(T, res.error, true); return; }
  T.sel = null; T.target = null; T.adv = false; T.hint = ''; T.bad = false;
  const b = B(T), R = (b.rounds || [])[(b.rounds || []).length - 1];
  if (R && (b.rounds || []).length > (before.rounds || []).length && (R.rolls || []).length) {
    T.stage = 'reveal'; T.rev = { round: R, done: false, was: T.drv.prev || before };
    render(T); fly(T);
  } else toStage(T);
}
/** К следующему шагу боя: расстановка, Наказ или итог. */
function toStage(T) {
  T.rev = null; T.stage = stageOf(B(T)); T.hint = ''; T.bad = false;
  render(T);
  if (T.stage !== 'done' || !live(T) || !T.drv.id || !T.drv.prev) return;
  const r = T.drv.report; T.drv.prev = null; // победа звучит, когда игрок увидел итог, а не пока летят кости
  if (!r || S.autoplay) return;
  sfx(r.won ? 'band_great' : 'band_fail');
  if (r.won && S.music) S.music.won();
}

/** Выйти из-за стола. Бой мира, который ещё идёт, остаётся ждать на карте. */
function leave(T) {
  stopFly(T);
  if (live(T) && T.stage === 'reveal' && stageOf(B(T)) === 'done') { toStage(T); return; } // бой решён: сначала итог
  T.closed = true;
  const b = T.drv && B(T);
  if (!live(T) || T.drv.past || T.stage === 'fail') { closeWindow(); return; }
  T.drv.stop();
  S.holdAfterWin = true; // часы не пойдут сами: бой ждёт игрока
  closeWindow();
  if (S.map && b.county) S.map.centerOn(b.county);
  toast('Бой ждёт вас. Пустите время — его поведёт воевода.', 'info', null, { action: { act: 'battle-open', label: 'К бою', data: { battle: b.id, title: b.titleRu || 'Битва' } }, ms: 9000, keep: true });
}

/** Автоигра (долгие проверки, S.autoplay): строй и Круги — воеводе, показ — без ожидания. */
function autoPlay(T) {
  if (T.autoOn) return;
  T.autoOn = true; T.tapAt = -1e9;
  const tick = () => {
    if (T.closed || !T.root.isConnected) return;
    if (!T.busy) { const el = main(T).querySelector('[data-auto]'); if (el) el.click(); else if (T.stage === 'order') send(T, { order: 'auto' }, ''); }
    setTimeout(tick, 30);
  };
  tick();
}

// кости влетают в Колонны слева направо; касание поля или «Пропустить» — сразу к итогу Круга
function fly(T) {
  const fieldEl = T.root.querySelector('.ln-field');
  const list = [];
  [...T.root.querySelectorAll('.ln-lane')].forEach((lane, i) => {
    lane.querySelectorAll('.ln-need__slot').forEach((slot, k) => list.push({ slot, value: Number(slot.dataset.die), tone: 'bone', size: slot.classList.contains('is-kept') ? 40 : 26, from: i % 2 ? 'right' : 'left', delay: i * STEP_MS + k * 140 }));
    const t = setTimeout(() => show(T, lane.dataset.col), still() ? 0 : i * STEP_MS + FLY_MS);
    T.timers.push(t);
  });
  if (!fieldEl || !list.length) { landed(T); return; }
  T.fly = flyDice(fieldEl, list, { ms: FLY_MS });
  T.fly.done.then(() => { if (T.rev && !T.rev.done) landed(T); });
}
function show(T, col) { T.root.querySelectorAll(`[data-res="${col}"]`).forEach((el) => el.classList.add('is-shown')); const lane = T.root.querySelector(`.ln-lane[data-col="${col}"]`), x = T.rev && (T.rev.round.rolls || []).find((r) => String(r.col) === String(col)); if (lane && x) lane.classList.add(x.winner === B(T).me ? 'is-won' : 'is-lost'); }
function stopFly(T) { for (const t of T.timers) clearTimeout(t); T.timers = []; if (T.fly) { const f = T.fly; T.fly = null; f.skip(); } }
function landed(T) {
  if (!T.rev || T.rev.done) return;
  T.rev.done = true; stopFly(T);
  render(T);
  T.root.querySelectorAll('[data-res]').forEach((el) => el.classList.add('is-shown'));
  const fieldEl = T.root.querySelector('.ln-field');
  for (const x of T.rev.round.rolls || []) if (natOf(x) === 'glory') { const slot = T.root.querySelector(`.ln-lane[data-col="${x.col}"] .ln-need__slot.is-kept`); if (slot && fieldEl) burst(fieldEl, slot); }
}
