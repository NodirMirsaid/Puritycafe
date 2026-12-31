// Стол «Колонны» (спецификация 22, §13.1): три Колонны, над каждой к20 и «Надо N+», три Круга, общий Дух сторон.
// Один Наказ на Круг одним жестом: касание карты (Запас, Приём или Наказ) — касание Колонны — «Сыграть».
//
// Правил и расчётов здесь нет. Всё, что видно на столе, — поля объекта боя от ведущего (js/war/line/host.js):
// «Надо», будущие «Надо» (ifEnter, ifCol), разбор, броски, ступени исхода, Дух, шанс, тексты. Стол их показывает,
// запоминает, что выбрал игрок, и отправляет один ход. Новых окон стол не открывает: разбор, карты Колонны, Дух и
// запись боя — нижние листы внутри стола.
import { S, closeWindow } from '../../app.js';
import { flyDice, burst, still } from '../../dice.js';
import { paintReady } from '../../art.js';
import { openLine } from './host.js';
import { icon } from './icons.js';
import { esc, num, menRu, artStyle, stackCard, reserveCard, handCard, backCard, face, sideFace, unitRow, beads } from './cards.js';
import { needButton, needSheet } from './need.js';
import { deployView, layoutOf, moveCard, sameLayout } from './deploy.js';
import { reportView, logSheet } from './report.js';

const H = (html) => { const t = document.createElement('template'); t.innerHTML = html.trim(); return t.content.firstElementChild; };
const STEP_MS = 800, FLY_MS = 1150;

// Вступление сказания: две картины и по две строки. Источник — «Англосаксонская хроника», год 860.
const INTRO = {
  winchester_860: [
    { art: 't-860-ships', title: 'Винчестер, 860', text: 'Большая корабельная рать поднялась от моря и взяла Винчестер приступом. Город разграблен; рать, гружённая добычей, тянется назад к кораблям.' },
    { art: 't-860-fyrds', title: 'Два фирда', text: 'Элдормен Осрик с людьми Хэмпшира и элдормен Этельвульф с людьми Беркшира перехватили её в поле. Хэмпшир уже в строю, Беркшир стоит в Запасе.', src: 'По «Англосаксонской хронике», год 860' },
  ],
};
const HELP = [
  ['need', 'Над каждой Колонной — «Надо N+». Столько должно выпасть на кости, чтобы Колонна взяла верх. Коснитесь «Надо» — увидите, из чего оно сложилось.'],
  ['reserve', 'За Круг — один Наказ: ввести карту из Запаса, сыграть Приём или отдать Наказ Колонне. Коснитесь карты, затем Колонны.'],
  ['morale', 'Проигранный Бросок отнимает Дух: «Потеснили» — 1, «Смяли» — 2, «Опрокинули» — 3. У кого Дух кончился — тот сломлен. После Перелома побеждает тот, у кого Духа больше.'],
  ['commander', '«Пусть решает воевода» — воевода сам выберет Наказ и бросит кости в этом Круге.'],
];

/** Окно стола. e.tale — 'trial' | 'winchester_860'; e.sample — играть запись, не спрашивая ведущего. */
export function lineWindow(e = {}) {
  const root = H('<div class="ln" lang="ru" data-stage="load"><div class="ln-main"><p class="ln-load">Ставим стол…</p></div><div class="ln-sheet" hidden></div></div>');
  const T = { root, tale: e.tale || 'trial', drv: null, stage: 'load', intro: 0, sel: null, target: null, hint: '', bad: false, ask: false, busy: false, lay: null, pv: null, pvMiss: false, rev: null, fly: null, timers: [], openedAt: performance.now() };
  root._ln = T;
  root.addEventListener('click', (ev) => onClick(T, ev));
  const sample = !!e.sample || /[?&]linesample\b/.test(typeof location !== 'undefined' ? location.search : '');
  Promise.all([openLine(S, T.tale, { sample }), paintReady.catch(() => null)]).then(([drv]) => {
    T.drv = drv;
    start(T);
  }).catch((err) => {
    console.error(err);
    T.stage = 'fail'; root.dataset.stage = 'fail';
    main(T).innerHTML = `<p class="ln-load">Стол не накрыть: нет ответа ведущего и нет записи боя.</p><footer class="ln-foot"><div class="ln-foot__row"><button class="mk-btn mk-btn--primary ln-btn" data-ln="leave" data-auto="1">Закрыть</button></div></footer>`;
  });
  return root;
}

const main = (T) => T.root.querySelector('.ln-main');
const B = (T) => T.drv.battle;

function start(T) {
  const b = B(T);
  T.sel = null; T.target = null; T.hint = ''; T.bad = false; T.ask = false; T.rev = null; T.busy = false;
  T.lay = { ...layoutOf(b), sel: null }; T.pv = null; T.pvMiss = false;
  T.stage = INTRO[T.tale] && T.intro < INTRO[T.tale].length ? 'intro' : stageOf(b);
  render(T);
}
const stageOf = (b) => (b.decided || b.phase === 'done' ? 'done' : b.phase === 'deploy' ? 'deploy' : 'order');

// ── Отрисовка ────────────────────────────────────────────────────────────────────────
function render(T) {
  const b = B(T);
  T.root.dataset.stage = T.stage;
  T.root.dataset.cols = String(b.columns || (b.cols || []).length);
  T.root.dataset.mode = T.drv.mode;
  const m = main(T);
  if (T.stage === 'intro') { m.innerHTML = introView(T); return; }
  if (T.stage === 'deploy') {
    const body = deployBody(T);
    const pvBad = T.pv && !T.pv.ok;
    const takes = T.drv.takes(body);
    m.innerHTML = head(T, 'Расстановка') + deployView(b, T.lay, {
      pv: T.pv, pvMiss: T.pvMiss, busy: T.busy, isAuto: isAuto(T), canEdit: !!(b.deploy && b.deploy.canEdit),
      canGo: !pvBad && takes, whyNo: pvBad ? (T.pv.whyNotRu || 'Так строй не поставить') : 'В записи боя есть только строй воеводы. Нажмите «Как поставил воевода».',
    });
    if (T.hint) setHint(T, T.hint, true);
    return;
  }
  if (T.stage === 'done') { m.innerHTML = head(T, 'Итог') + reportView(b, T.drv.report, { sample: T.drv.mode === 'sample' }); return; }
  m.innerHTML = head(T) + foeBar(T) + field(T) + meBar(T) + (T.stage === 'reveal' ? revealPanel(T) : handZone(T) + foot(T));
}

function head(T, label) {
  const b = B(T), rev = T.stage === 'reveal' && T.rev ? T.rev.round : null;
  const r = rev ? rev.n : (b.round || 0), name = label || (rev ? rev.nameRu : b.roundNameRu) || '';
  const pips = [0, 1, 2].map((i) => `<i class="${i < r ? 'is-done' : i === r ? 'is-on' : ''}"></i>`).join('');
  return `<header class="ln-head">
    <button class="ln-headbtn" data-ln="leave" aria-label="Выйти из боя"><svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="M15 4 7 12l8 8" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"/></svg></button>
    <div class="ln-head__t"><b>${esc(b.titleRu || 'Бой')}</b><small>${esc(b.placeRu || '')}${T.drv.mode === 'sample' ? ' · по записи' : ''}</small></div>
    <div class="ln-round" aria-label="${esc(name)}${label ? '' : ', Круг ' + (r + 1) + ' из 3'}"><b>${esc(name)}</b>${label ? '' : `<span class="ln-round__pips">${pips}</span>`}</div>
    <button class="ln-headbtn" data-ln="help" aria-label="Как играть">${icon('help', { size: 22 })}</button>
  </header>`;
}

function foeBar(T) {
  const b = B(T), s = b.sides[1 - b.me];
  const backs = (n, label) => (n > 0 ? `<span class="ln-hid__grp"><small>${label}</small>${Array.from({ length: Math.min(n, 4) }, () => backCard(label + ': скрытая карта')).join('')}<b>${n}</b></span>` : '');
  const mor = T.rev && !T.rev.done ? T.rev.before.sides[1 - b.me].morale : s.morale;
  return `<section class="ln-side ln-side--foe">
    <button class="ln-side__who" data-ln="morale" data-side="${s.side}" aria-label="${esc(s.nameRu)}. Дух ${Math.max(0, mor)} из ${s.moraleStart}. Показать, из чего он сложился">
      ${sideFace(s.lead)}<span class="ln-side__name"><b>${esc(s.nameRu)}</b><span class="ln-side__mor"><small>Дух</small>${beads(mor, s.moraleStart)}<b>${Math.max(0, mor)}</b></span></span>
    </button>
    <div class="ln-hid">${backs(s.reserveCount, 'Запас')}${backs(s.handCount, 'Приёмы')}${T.stage === 'order' ? '<span class="ln-hid__note">Наказ скрыт</span>' : ''}</div>
  </section>`;
}
function meBar(T) {
  const b = B(T), s = b.sides[b.me];
  const mor = T.rev && !T.rev.done ? T.rev.before.sides[b.me].morale : s.morale;
  return `<section class="ln-side ln-side--me">
    <button class="ln-side__who" data-ln="morale" data-side="${s.side}" aria-label="Мы: ${esc(s.nameRu)}. Дух ${Math.max(0, mor)} из ${s.moraleStart}. Показать, из чего он сложился">
      ${sideFace(s.lead)}<span class="ln-side__name"><b>Вы · ${esc(s.nameRu)}</b><span class="ln-side__mor"><small>Дух</small>${beads(mor, s.moraleStart)}<b>${Math.max(0, mor)}</b></span></span>
    </button>
    <div class="ln-chance">${esc(b.chanceTextRu || '')}</div>
  </section>`;
}

// что выбрано и куда это можно сыграть — только из полей ведущего
function selInfo(T) {
  const b = B(T), s = T.sel;
  if (!s) return null;
  if (s.type === 'unit') {
    const u = (b.reserve || []).find((x) => String(x.id) === String(s.id)); if (!u) return null;
    return { kind: 'unit', name: u.nameRu, text: 'Отряд из Запаса входит в бой один раз.', body: (col) => ({ order: 'unit', unit: u.id, col }), cols: (u.ifEnter || []).map((x) => x.col),
      next: (col, at) => { const x = (u.ifEnter || []).find((y) => y.col === at); return at === col && x ? x.need : null; },
      note: (col) => { const x = (u.ifEnter || []).find((y) => y.col === col); return x ? (x.freshOk ? `Свежие силы +${x.fresh}` : 'Отряд мал: «Свежих сил» не будет') : ''; } };
  }
  if (s.type === 'card') {
    const c = (b.hand || []).find((x) => x.id === s.id); if (!c) return null;
    const noCol = !(c.cols || []).length;
    return { kind: 'card', name: c.nameRu, text: c.textRu, noCol, body: (col) => (noCol ? { order: 'card', card: c.id } : { order: 'card', card: c.id, col }), cols: c.cols || [],
      next: (col, at) => { const x = (c.ifCol || []).find((y) => y.col === col); return x && x.needs ? x.needs[at] : null; },
      note: (col) => { const x = (c.ifCol || []).find((y) => y.col === col); return x ? x.noteRu || '' : ''; } };
  }
  const o = (b.orders || []).find((x) => x.kind === s.id); if (!o) return null;
  return { kind: 'order', name: o.nameRu, text: o.textRu, body: (col) => ({ order: o.kind, col }), cols: o.ifCol ? o.ifCol.map((x) => x.col) : (b.cols || []).map((c) => c.col),
    next: (col, at) => { const x = (o.ifCol || []).find((y) => y.col === col); return x && x.needs ? x.needs[at] : null; },
    note: () => o.textRu || '' };
}
/** Куда ведущий примет выбранное (у записи — что записано). */
const openCols = (T, si) => si.cols.filter((c) => T.drv.takes(si.body(c)));

function field(T) {
  const b = B(T), si = T.stage === 'order' ? selInfo(T) : null;
  const round = T.rev ? T.rev.round : null;
  const open = si && !si.noCol ? openCols(T, si) : [];
  const one = (b.cols || []).length === 1;
  const lanes = (b.cols || []).map((c, i) => {
    const t = (b.tiles || [])[i] || {};
    const roll = round ? (round.rolls || []).find((x) => x.col === c.col) : null;
    const next = si && !si.noCol ? (T.target != null ? si.next(T.target, c.col) : open.includes(c.col) ? si.next(c.col, c.col) : null) : null;
    const marks = (side) => {
      const st = (c.status || []).filter((x) => x.side === side).map((x) => `<span class="ln-mark ln-mark--${esc(x.id)}">${icon(x.art || x.id, { size: 12 })}${esc(x.ru)}</span>`).join('');
      const ar = (c.arrows || []).filter((a) => a.from === side).map((a) => `<span class="ln-mark ln-mark--arrow" title="${esc(a.textRu)}">${esc(a.textRu)} <b>+${esc(a.v)}</b></span>`).join('');
      return st + ar;
    };
    const res = (side) => {
      if (!roll || roll.winner === side) return '';
      const loss = (roll.moraleLoss || [])[side];
      return `<span class="ln-res ln-res--${esc(roll.rung)} ln-res--${side === b.me ? 'me' : 'foe'}" data-res="${c.col}" aria-label="${esc(roll.textRu)}"><b>${icon('r-' + roll.rung, { size: 12 })}${esc(roll.rungRu)}</b>${loss ? `<small>−${esc(loss)} Дух</small>` : ''}</span>`;
    };
    const foe = 1 - b.me;
    let pick = '';
    if (si && !si.noCol) {
      const can = open.includes(c.col), on = T.target === c.col;
      const why = si.cols.includes(c.col) ? 'Этого хода нет в записи боя' : 'Сюда это сыграть нельзя';
      pick = `<button class="ln-pick${can ? '' : ' is-off'}${on ? ' is-on' : ''}" data-ln="target" data-col="${c.col}"${can ? '' : ` data-why="${esc(why)}"`} aria-label="${esc(si.name)}: ${esc(c.nameRu)}${can ? '' : '. ' + why}" aria-pressed="${on}"><span>${on ? icon('ok', { size: 12 }) + 'сюда' : can ? 'сюда?' : si.cols.includes(c.col) ? 'нет в записи' : 'нельзя'}</span></button>`;
    }
    return `<div class="ln-lane${roll ? ' is-rolled' : ''}${roll && roll.winner === b.me ? ' is-won' : roll ? ' is-lost' : ''}" data-col="${c.col}"${artStyle(t.art)}>
      ${one || pick ? '' : `<span class="ln-lane__name">${esc(c.nameRu)}</span>`}
      ${stackCard(b, c, foe)}
      <div class="ln-marks ln-marks--foe">${marks(foe)}${res(foe)}</div>
      ${needButton(c, { next, roll, flying: !!roll && !T.rev.done })}
      ${roll ? `<span class="ln-rolled" data-res="${c.col}">выпало <b>${esc(roll.kept)}</b></span>` : ''}
      <div class="ln-marks ln-marks--me">${res(b.me)}${marks(b.me)}</div>
      ${stackCard(b, c, b.me)}
      <button class="ln-tile" data-ln="tile" data-col="${c.col}" aria-label="Местность: ${esc(t.nameRu || '')}${t.work ? ', ' + esc(t.work.nameRu) : ''}"><b>${esc(t.nameRu || '')}${t.work ? ' · ' + esc(t.work.nameRu) : ''}</b>${t.place ? `<small>${icon('place', { size: 12 })}обороне +${esc(t.place)}</small>` : ''}</button>
      ${pick}
    </div>`;
  }).join('');
  return `<section class="ln-field${T.rev ? ' is-reveal' : ''}${T.rev && !T.rev.done ? ' is-flying' : ''}">${lanes}</section>`;
}

function hintText(T) {
  const b = B(T), si = selInfo(T);
  if (T.hint) return T.hint;
  if (T.ask) return 'Отступить — значит отдать поле. Бой закончится поражением.';
  if (si) {
    if (si.noCol) return `${si.name}. ${si.text || ''}`;
    if (T.target == null) return `Куда? Коснитесь Колонны. ${si.text || ''}`;
    const col = (b.cols || []).find((c) => c.col === T.target);
    return `${si.name} — ${col ? col.nameRu : ''}. ${si.note(T.target) || ''}`;
  }
  if (b.step === 0) {
    const u = (b.reserve || [])[0];
    if (!(b.rounds || []).length) return 'Коснитесь «Надо» над Колонной — увидите, из чего оно сложилось. Затем бросайте кости.';
    if (u) return `Введите Запас: коснитесь карты «${u.nameRu}», затем Колонны.`;
  }
  return 'Один Наказ на Круг: карта из Запаса, Приём или Наказ Колонне. Или сразу бросайте кости.';
}
function setHint(T, text, bad) {
  T.hint = text; T.bad = !!bad;
  const el = T.root.querySelector('.ln-hint'); if (!el) return;
  el.classList.toggle('is-bad', !!bad);
  el.innerHTML = (bad ? icon('panic', { size: 14 }) : '') + esc(text);
}

function handZone(T) {
  const b = B(T);
  const REC = 'Этого хода нет в записи боя';
  const off = (si) => (si.noCol ? (T.drv.takes(si.body()) ? '' : REC) : openCols(T, si).length ? '' : REC);
  const units = (b.reserve || []).map((u) => {
    const sel = T.sel && T.sel.type === 'unit' && String(T.sel.id) === String(u.id), si = selInfoFor(T, { type: 'unit', id: u.id });
    const why = si ? off(si) : 'Сейчас не ввести';
    return reserveCard(u, { sel, off: why, offTag: why === REC ? 'нет в записи' : 'не сейчас' });
  }).join('');
  const cards = (b.hand || []).map((c) => {
    const sel = T.sel && T.sel.type === 'card' && T.sel.id === c.id, si = selInfoFor(T, { type: 'card', id: c.id });
    const why = c.ok === false ? (c.whyNotRu || 'Сейчас не сыграть') : si ? off(si) : '';
    return handCard(c, { sel, off: why, offTag: why === REC ? 'нет в записи' : 'не сейчас' });
  }).join('');
  const empty = !units && !cards ? '<span class="ln-hand__none">Запас пуст, Приёмов нет</span>' : '';
  return `<section class="ln-hand" aria-label="Запас и Приёмы">${units}${cards}${empty}</section>
    <p class="ln-hint${T.bad ? ' is-bad' : ''}" aria-live="polite">${T.bad ? icon('panic', { size: 14 }) : ''}${esc(hintText(T))}</p>`;
}
function selInfoFor(T, sel) { const keep = T.sel; T.sel = sel; const si = selInfo(T); T.sel = keep; return si; }

function foot(T) {
  const b = B(T), si = selInfo(T);
  const ord = (b.orders || []).map((o) => {
    const sel = T.sel && T.sel.type === 'order' && T.sel.id === o.kind;
    const info = selInfoFor(T, { type: 'order', id: o.kind });
    const dead = info && !openCols(T, info).length;
    return `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--ord${sel ? ' is-sel' : ''}${dead ? ' is-off' : ''}" data-ln="pick" data-type="order" data-id="${esc(o.kind)}" aria-pressed="${!!sel}"${dead ? ' data-why="Этого хода нет в записи боя"' : ''}>${icon('o-' + o.kind, { size: 16 })}<span>${esc(o.nameRu)}${dead ? '<small>нет в записи</small>' : ''}</span></button>`;
  }).join('');
  const retreat = b.canRetreat ? (T.ask
    ? `<button class="mk-btn ln-btn ln-btn--danger" data-ln="retreat-yes">${icon('retreat', { size: 16 })}Да, отступить</button><button class="mk-btn mk-btn--secondary ln-btn" data-ln="retreat-no">Остаться</button>`
    : `<button class="mk-btn ln-btn ln-btn--retreat${T.drv.takes({ order: 'retreat' }) ? '' : ' is-off'}" data-ln="retreat"${T.drv.takes({ order: 'retreat' }) ? '' : ' data-why="Отступления нет в записи этого места боя"'}>${icon('retreat', { size: 16 })}Отступить</button>`) : '';
  const row1 = T.ask ? `<div class="ln-foot__row ln-foot__row--ask">${retreat}</div>` : (ord || retreat ? `<div class="ln-foot__row ln-foot__row--ord">${ord}${retreat ? '<span class="ln-foot__gap"></span>' + retreat : ''}</div>` : '');
  let row2;
  if (si) {
    const ready = si.noCol || T.target != null;
    row2 = `<button class="mk-btn mk-btn--primary ln-btn ln-btn--go${ready ? '' : ' is-off'}" data-ln="play"${ready ? '' : ' data-why="Сначала коснитесь Колонны" aria-disabled="true"'}>${ready ? 'Сыграть и бросить кости' : 'Выберите Колонну'}</button>
      <button class="mk-btn mk-btn--secondary ln-btn ln-btn--side" data-ln="cancel">Отмена</button>`;
  } else {
    const auto = T.drv.takes({ order: 'auto' });
    row2 = `<button class="mk-btn mk-btn--primary ln-btn ln-btn--go" data-ln="roll"><span>Бросить кости</span><small>без Наказа</small></button>
      <button class="mk-btn mk-btn--secondary ln-btn ln-btn--side${auto ? '' : ' is-off'}" data-ln="auto" data-auto="1"${auto ? '' : ' data-why="Хода воеводы нет в записи этого места боя"'}>${icon('commander', { size: 16 })}Пусть решает воевода</button>`;
  }
  return `<footer class="ln-foot">${row1}<div class="ln-foot__row">${row2}</div></footer>`;
}

function revealPanel(T) {
  const b = B(T), R = T.rev.round, done = T.rev.done;
  const ord = (R.orders || []).slice().sort((x, y) => (x.side === b.me) - (y.side === b.me));
  return `<section class="ln-reveal" aria-live="polite">
    <h3>${esc(R.nameRu)}</h3>
    ${ord.map((o) => `<p class="ln-reveal__ord ln-reveal__ord--${o.side === b.me ? 'me' : 'foe'}">${icon(o.kind === 'unit' ? 'reserve' : o.kind === 'card' ? 'glory' : o.kind === 'none' ? 'hidden' : 'o-' + o.kind, { size: 14 })}${esc(o.textRu)}</p>`).join('')}
    <ul class="ln-reveal__rolls${done ? ' is-done' : ''}">${(R.rolls || []).map((x) => `<li class="${x.winner === b.me ? 'is-won' : 'is-lost'}" data-res="${x.col}">${icon(x.winner === b.me ? 'ok' : 'bad', { size: 14 })}<span>${esc(x.textRu)}</span></li>`).join('')}</ul>
  </section>
  <footer class="ln-foot"><div class="ln-foot__row">
    <button class="mk-btn mk-btn--primary ln-btn ln-btn--go" data-ln="next" data-auto="1">${done ? (b.decided ? 'Итог боя' : 'Дальше') : 'Пропустить'}</button>
  </div></footer>`;
}

function introView(T) {
  const list = INTRO[T.tale], sc = list[T.intro], last = T.intro === list.length - 1;
  const st = artStyle(sc.art);
  return `<section class="ln-intro">
    <div class="ln-intro__pic${st ? '' : ' is-bare'}"${st} role="img" aria-label="${esc(sc.title)}"></div>
    <div class="ln-intro__txt"><small>Сказание · ${T.intro + 1} из ${list.length}</small><h2>${esc(sc.title)}</h2><p>${esc(sc.text)}</p>${sc.src ? `<p class="ln-intro__src">${esc(sc.src)}</p>` : ''}</div>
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
  const b = B(T), c = b.cols.find((x) => x.col === colId), t = (b.tiles || []).find((x) => x.col === colId) || {};
  const units = (c.units || []).filter((u) => u.side === side);
  const mainId = ((c.main || []).find((m) => m.side === side) || {}).unit;
  return `<div class="ln-sheet__in" role="dialog" aria-label="Карты Колонны">
    <header class="ln-sheet__head"><div><b>${side === b.me ? 'Наши' : esc(b.sides[side].nameRu)} · ${esc(c.nameRu)}</b><small>Мощь Колонны ${num((c.power || [])[side])} · карт: ${units.length}</small></div>${xBtn('Закрыть карты')}</header>
    <ul class="ln-urows">${units.map((u) => unitRow(u, { main: u.id === mainId })).join('')}</ul>
    <p class="ln-sheet__rule">Главная карта — самая сильная в Колонне. По её роду считаются стрелки родов и «Стойкие».</p>
  </div>`;
}
function tileSheet(T, colId) {
  const b = B(T), c = b.cols.find((x) => x.col === colId), t = (b.tiles || []).find((x) => x.col === colId) || {};
  const st = artStyle(t.art), ws = t.work ? artStyle(t.work.art) : '';
  return `<div class="ln-sheet__in" role="dialog" aria-label="Местность">
    <header class="ln-sheet__head"><div><b>${esc(t.nameRu || '')}${t.work ? ' · ' + esc(t.work.nameRu) : ''}</b><small>${esc(c.nameRu)}</small></div>${xBtn('Закрыть')}</header>
    <div class="ln-tilepics"><span class="ln-tilepic${st ? '' : ' is-bare'}"${st}>${st ? '' : icon('place', { size: 28 })}</span>${t.work ? `<span class="ln-tilepic${ws ? '' : ' is-bare'}"${ws}>${ws ? '' : icon('brace', { size: 28 })}<small>${esc(t.work.nameRu)}</small></span>` : ''}</div>
    <ul class="ln-notes">${(t.notesRu || []).map((n) => `<li>${icon('place', { size: 14 })}${esc(n)}</li>`).join('') || '<li>Ровное место: никому не помогает.</li>'}</ul>
  </div>`;
}
function moraleSheet(T, side) {
  const b = B(T), s = b.sides[side];
  return `<div class="ln-sheet__in" role="dialog" aria-label="Дух">
    <header class="ln-sheet__head"><div><b>Дух: ${Math.max(0, s.morale)} из ${esc(s.moraleStart)}</b><small>${side === b.me ? 'Мы · ' : ''}${esc(s.nameRu)} · ${menRu(s.men)}</small></div>${xBtn('Закрыть')}</header>
    <ul class="ln-parts">${(s.moraleParts || []).map((p) => `<li class="ln-part"><span class="ln-part__ru">${esc(p.ru)}</span><b>${p.v > 0 ? '+' + p.v : p.v < 0 ? '−' + Math.abs(p.v) : '0'}</b></li>`).join('')}
      <li class="ln-part ln-part--sum"><span class="ln-part__ru">Дух в начале боя</span><b>${esc(s.moraleStart)}</b></li></ul>
    ${s.lead ? `<p class="ln-sheet__note">${face(s.lead, 28)}Полководец — ${esc(s.lead.nameRu)}</p>` : ''}
    <p class="ln-sheet__rule">Дух общий для всего войска. Кончился — строй сломлен.</p>
  </div>`;
}
function helpSheet() {
  return `<div class="ln-sheet__in" role="dialog" aria-label="Как играть">
    <header class="ln-sheet__head"><div><b>Как играть</b><small>Три Колонны, три Круга, общий Дух</small></div>${xBtn('Закрыть')}</header>
    <ul class="ln-help">${HELP.map(([ic, t]) => `<li>${icon(ic === 'need' ? 'glory' : ic, { size: 18 })}<span>${esc(t)}</span></li>`).join('')}</ul>
  </div>`;
}

// ── Действия ─────────────────────────────────────────────────────────────────────────
const deployBody = (T) => (isAuto(T) ? { auto: true } : { cols: T.lay.cols, reserve: T.lay.reserve });
const isAuto = (T) => { const a = (B(T).deploy || {}).auto; return !!a && sameLayout(T.lay, { cols: a.cols || [], reserve: a.reserve || [] }); };

async function onClick(T, ev) {
  const el = ev.target.closest('[data-ln]');
  if (!el || !T.root.contains(el)) return;
  if (performance.now() - T.openedAt < 300) return; // второй тап двойного касания, открывшего стол
  const a = el.dataset.ln, d = el.dataset;
  if (a === 'sheet-close') { closeSheet(T); return; }
  if (a === 'leave') { stopFly(T); closeWindow(); return; }
  if (a === 'help') { openSheet(T, helpSheet()); return; }
  if (!T.drv || T.busy) return;
  const b = B(T);
  if (a === 'intro-next') { T.intro++; start(T); return; }
  if (a === 'need') {
    const c = b.cols.find((x) => String(x.col) === d.col); if (!c) return;
    if (T.stage === 'deploy' && T.pv && T.pv.ok && T.pv.cols) { const p = T.pv.cols.find((x) => String(x.col) === d.col); if (p) { openSheet(T, needSheet(b, c, { parts: p.parts, need: p.need })); return; } }
    if (T.stage === 'deploy' && (T.pvMiss || (T.pv && !T.pv.ok))) { setHint(T, 'Для такого строя разбора нет', true); return; }
    const roll = T.rev ? (T.rev.round.rolls || []).find((x) => x.col === c.col) : null;
    openSheet(T, needSheet(b, c, roll ? { need: roll.need, parts: T.rev.before.cols.find((x) => x.col === c.col).parts, title: c.nameRu + ' · до Наказов Круга' } : {}));
    return;
  }
  if (a === 'stack') { openSheet(T, stackSheet(T, Number(d.col), Number(d.side))); return; }
  if (a === 'tile') { openSheet(T, tileSheet(T, Number(d.col))); return; }
  if (a === 'morale') { openSheet(T, moraleSheet(T, Number(d.side))); return; }
  if (a === 'log') { openSheet(T, logSheet(b, T.drv.report)); return; }
  if (a === 'again') { await T.drv.restart(); T.intro = (INTRO[T.tale] || []).length; start(T); return; }

  // расстановка
  if (a === 'd-card') {
    if (!(b.deploy && b.deploy.canEdit)) { setHint(T, 'В этом бою строй ставит воевода', false); return; }
    const id = [...T.lay.cols.flat(), ...T.lay.reserve].find((x) => String(x) === d.id);
    T.lay.sel = T.lay.sel === id ? null : id; T.hint = ''; render(T); return;
  }
  if (a === 'd-put') {
    if (T.lay.sel == null) return;
    const to = d.to === 'res' ? 'res' : Number(d.to);
    T.lay = { ...moveCard(T.lay, T.lay.sel, to), sel: null }; T.hint = '';
    if (isAuto(T)) { T.pv = null; T.pvMiss = false; render(T); return; }
    T.busy = true; render(T);
    const pv = await T.drv.preview({ cols: T.lay.cols, reserve: T.lay.reserve });
    T.busy = false; T.pv = pv; T.pvMiss = !pv; render(T); return;
  }
  if (a === 'd-auto') { const au = b.deploy.auto; T.lay = { cols: au.cols.map((c) => c.slice()), reserve: au.reserve.slice(), sel: null }; T.pv = null; T.pvMiss = false; T.hint = ''; render(T); return; }
  if (a === 'd-go') {
    if (d.why) { setHint(T, d.why, true); return; }
    T.busy = true;
    const res = await T.drv.deploy(deployBody(T));
    T.busy = false;
    if (!res.ok) { setHint(T, res.error, true); return; }
    T.hint = ''; T.bad = false; T.stage = stageOf(B(T)); render(T); return;
  }

  // Круг
  if (d.why && a !== 'play') { setHint(T, d.why, true); return; }
  if (a === 'pick') {
    const same = T.sel && T.sel.type === d.type && String(T.sel.id) === d.id;
    T.sel = same ? null : { type: d.type, id: d.type === 'unit' ? Number(d.id) : d.id };
    T.target = null; T.hint = ''; T.bad = false; T.ask = false;
    const si = selInfo(T);
    if (si && !si.noCol) { const open = openCols(T, si); if (b.cols.length === 1 && open.length === 1) T.target = open[0]; }
    render(T); return;
  }
  if (a === 'target') { T.target = Number(d.col); T.hint = ''; T.bad = false; render(T); return; }
  if (a === 'cancel') { T.sel = null; T.target = null; T.hint = ''; T.bad = false; render(T); return; }
  if (a === 'play') {
    const si = selInfo(T); if (!si) return;
    if (!si.noCol && T.target == null) { setHint(T, 'Сначала коснитесь Колонны', true); return; }
    await send(T, si.body(T.target)); return;
  }
  if (a === 'roll') { await send(T, { order: 'none' }); return; }
  if (a === 'auto') { await send(T, { order: 'auto' }); return; }
  if (a === 'retreat') { T.ask = true; T.sel = null; T.target = null; T.hint = ''; render(T); return; }
  if (a === 'retreat-no') { T.ask = false; render(T); return; }
  if (a === 'retreat-yes') { await send(T, { order: 'retreat' }); return; }
  if (a === 'next') {
    if (T.rev && !T.rev.done) { if (T.fly) T.fly.skip(); else landed(T); return; }
    T.rev = null; T.stage = stageOf(B(T)); T.hint = ''; T.bad = false; render(T); return;
  }
}

async function send(T, body) {
  const before = B(T);
  T.busy = true;
  const res = await T.drv.order(body);
  T.busy = false;
  if (!res.ok) { setHint(T, res.error, true); return; }
  T.sel = null; T.target = null; T.ask = false; T.hint = ''; T.bad = false;
  const b = B(T), R = (b.rounds || [])[(b.rounds || []).length - 1];
  if (R && (b.rounds || []).length > (before.rounds || []).length && (R.rolls || []).length) {
    T.stage = 'reveal'; T.rev = { round: R, before, done: false };
    render(T); fly(T);
  } else { T.rev = null; T.stage = stageOf(b); render(T); }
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
function show(T, col) { T.root.querySelectorAll(`[data-res="${col}"]`).forEach((el) => el.classList.add('is-shown')); }
function stopFly(T) { for (const t of T.timers) clearTimeout(t); T.timers = []; if (T.fly) { const f = T.fly; T.fly = null; f.skip(); } }
function landed(T) {
  if (!T.rev || T.rev.done) return;
  T.rev.done = true; stopFly(T);
  render(T);
  T.root.querySelectorAll('[data-res]').forEach((el) => el.classList.add('is-shown'));
  const fieldEl = T.root.querySelector('.ln-field');
  for (const x of T.rev.round.rolls || []) if (x.nat === 'glory') { const slot = T.root.querySelector(`.ln-lane[data-col="${x.col}"] .ln-need__slot.is-kept`); if (slot && fieldEl) burst(fieldEl, slot); }
}
