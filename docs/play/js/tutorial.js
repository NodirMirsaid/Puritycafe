// «Как играть» (обучение новичка): приветствие простыми словами, показ на самом экране, список «Первые шаги».
// Хранится в localStorage; на мир не влияет. Открыть снова: «Ещё → Как играть».
import { S, esc, toast } from './app.js';

const KEY = 'mk.play.tutorial.v1';
const st = () => { try { return JSON.parse(localStorage.getItem(KEY) || '{}'); } catch (e) { return {}; } };
const put = (o) => { try { localStorage.setItem(KEY, JSON.stringify(Object.assign(st(), o))); } catch (e) { /* приватный режим */ } };
const robot = () => (typeof navigator !== 'undefined' && navigator.webdriver && !window.__mkTutorial) || S.autoplay;

const TOUR = [
  { t: null, h: 'Как играть — за минуту', p: (n) => `Вы — ${n}, король Уэссекса. Идёт 867 год, на Англию пришло Великое войско данов. Ваша цель простая: сберечь королевство и свой род. Игра идёт сама, день за днём, а вы принимаете решения.` },
  { t: '#hud', h: 'Это вы', p: () => 'Сверху — ваш портрет и дата. Ниже: казна (деньги приходят каждый месяц), войско и слава. Коснитесь любой цифры — откроется подробно.' },
  { t: '#warstrip', h: 'Все войска', p: () => 'В этой ленте все войска. «Я» — ваше. Оранжевое и красное — опасность: это Ивар и даны. Коснитесь войска — карта покажет, где оно.' },
  { t: '#map', h: 'Карта', p: () => 'Англия поделена на графства — области с границами. Коснитесь своего графства: увидите, что там есть и что можно построить. Флажки — войска.', pad: -60 },
  { t: '#clock', h: 'Время', p: () => '▶ — пустить время, ⏸ — остановить. Когда случится важное, игра сама встанет на паузу и спросит вас. Спешить некуда.' },
  { t: '#advice', h: 'Не знаете, что делать?', p: () => 'Смотрите сюда. «Совет» всегда подскажет следующий шаг, а кнопка «Сделать» сразу откроет нужное.' },
  { t: '.belt', h: 'Разделы', p: () => 'Держава — земля и деньги: казна, владения, вассалы, стройки. Войско — армии. Двор — люди: семья, витан, соседи, замыслы. Летопись — что уже случилось. Ещё — указатель всех меню, сохранения и «Как играть».' },
  { t: null, h: 'Готово', p: () => 'Начните с «Первых шагов» — список внизу слева. Каждое дело — пара касаний.' },
];
const STEPS = [
  ['build', 'Постройте что-нибудь', 'Нажмите «Сделать» в Совете внизу экрана — он предложит выгодную стройку'],
  ['time', 'Пустите время ▶', 'Кнопка внизу справа. Пауза — та же кнопка'],
  ['foe', 'Найдите врага', 'Коснитесь Ивара в ленте войск сверху'],
  ['realm', 'Загляните в Державу', 'Кнопка «Держава» внизу'],
  ['year', 'Доживите до весны 868 года', 'Просто играйте: время само дойдёт'],
];

/** «Первые шаги» ещё не пройдены и не скрыты: «Совет» на карте открыт и в войну (см. war/index.js). */
export const learning = () => !st().stepsDone;

let box = null, i = 0, wasRunning = false;
const spot = (s) => { const el = s.t ? document.querySelector(s.t) : null; return el && !el.hidden && el.getBoundingClientRect().width ? el : null; };
export function maybeTutorial() { if (!robot() && !st().tour) startTour(); else if (!robot() && !st().stepsDone) showSteps(); }
export function startTour() {
  wasRunning = !!S.running; if (S.running && S.setRunning) S.setRunning(false);
  i = 0; draw();
}
function end(skip) {
  if (box) { box.remove(); box = null; }
  put({ tour: skip ? 'skipped' : 'done' });
  if (wasRunning && !S.winOpen && S.setRunning) S.setRunning(true); // время шло до показа — идёт и дальше
  wasRunning = false;
  if (!st().stepsDone) showSteps();
}
function draw(dir = 1) {
  if (!box) {
    box = document.createElement('div'); box.className = 'tut'; box.setAttribute('role', 'dialog'); box.setAttribute('aria-modal', 'true');
    document.body.append(box);
    box.addEventListener('click', (e) => {
      const b = e.target.closest('[data-tut]'); if (!b) return; e.stopPropagation();
      const k = b.dataset.tut;
      if (k === 'skip') end(true); else if (k === 'back') { i = Math.max(0, i - 1); draw(-1); } else { i++; if (i >= TOUR.length) end(false); else draw(); }
    });
  }
  // шаг о том, чего сейчас нет на экране, пропускаем — и не считаем; «Назад» его тоже перескакивает
  const shown = TOUR.filter((x) => !x.t || spot(x));
  while (!shown.includes(TOUR[i])) i += dir;
  const s = TOUR[i], el = spot(s), at = shown.indexOf(s), last = shown.length - 1;
  const name = (S.st && S.st.hud && S.st.hud.name) || 'Этельред';
  let hole = '', pos = 'mid';
  if (el && s.t) {
    const r = el.getBoundingClientRect(), p = s.pad != null ? s.pad : 6, H = innerHeight;
    const x = Math.max(4, r.left - p), y = Math.max(4, r.top - p), w = Math.min(innerWidth - 8, r.width + 2 * p), hh = Math.min(H - 8, r.height + 2 * p);
    hole = `<div class="tut__hole" style="left:${x}px;top:${y}px;width:${w}px;height:${hh}px"></div>`;
    pos = r.top + r.height / 2 > H / 2 ? 'top' : 'bottom';
    if (s.t === '#map') pos = 'bottom';
  }
  const first = i === 0;
  box.innerHTML = `${hole || '<div class="tut__dim"></div>'}<article class="tut__card tut__card--${pos} mk-vellum">
    <div class="tut__kicker">${first ? 'Первый раз?' : 'Шаг ' + at + ' из ' + last}</div>
    <h2 class="tut__h">${esc(s.h)}</h2><p class="tut__p">${esc(s.p(name))}</p>
    <div class="tut__acts">${first ? '<button class="mk-btn mk-btn--primary mk-btn--block" data-tut="next">Покажите, как играть</button><button class="mk-btn mk-btn--tertiary mk-btn--block" data-tut="skip">Я разберусь сам</button>'
      : `<button class="mk-btn mk-btn--secondary" data-tut="back">Назад</button><button class="mk-btn mk-btn--primary" data-tut="next">${at === last ? 'Начать играть' : 'Дальше'}</button><button class="mk-btn mk-btn--tertiary" data-tut="skip">Пропустить</button>`}</div></article>`;
}

// ── «Первые шаги»: список с галочками, сам замечает сделанное ─────────────────────────────────────────
let panel = null, timer = 0;
function done() { return st().steps || {}; }
function mark(k) { const d = done(); if (d[k]) return; d[k] = 1; put({ steps: d }); toast('Готово: ' + STEPS.find((x) => x[0] === k)[1], 'good'); renderSteps(); }
export function showSteps() {
  if (robot() || panel) return;
  panel = document.createElement('aside'); panel.className = 'tutsteps mk-vellum'; panel.setAttribute('aria-label', 'Первые шаги');
  (document.getElementById('game') || document.body).append(panel);
  panel.addEventListener('click', (e) => { if (e.target.closest('[data-tut-x]')) { put({ stepsDone: 1 }); close(); return; } panel.classList.toggle('is-open'); e.stopPropagation(); });
  document.addEventListener('click', onClick, true);
  timer = setInterval(check, 1000);
  renderSteps();
}
function close() { if (panel) panel.remove(); panel = null; clearInterval(timer); document.removeEventListener('click', onClick, true); }
function onClick(e) {
  if (e.target.closest('[data-sheet="realm"]')) mark('realm');
  const c = e.target.closest('#warstrip button, #warstrip [role=button], #warstrip .wchip');
  const me = (S.st && S.st.hud && S.st.hud.name) || '';
  if (c && c.textContent && !(me && c.textContent.includes(me)) && !/^\s*Я\s*$/.test(c.textContent)) mark('foe');
}
function check() {
  if (!S.st) return;
  if (S.running) mark('time');
  if (((S.st.works && S.st.works.projects) || []).some((p) => p.mine)) mark('build');
  if ((S.st.date || '') >= '0868-03-01') mark('year');
}
function renderSteps() {
  if (!panel) return;
  const d = done(), n = STEPS.filter((x) => d[x[0]]).length;
  if (n === STEPS.length) { put({ stepsDone: 1 }); close(); toast('Вы освоились! Дальше подскажет «Совет»: на войне его открывает кнопка «Совет» в ленте войск.', 'good'); return; }
  panel.innerHTML = `<button class="tutsteps__head" aria-expanded="${panel.classList.contains('is-open')}"><b>Первые шаги</b> <span>${n} из ${STEPS.length}</span></button>
    <ol class="tutsteps__list">${STEPS.map(([k, t, h]) => `<li class="${d[k] ? 'is-done' : ''}"><b>${d[k] ? '✓ ' : ''}${esc(t)}</b><small>${esc(h)}</small></li>`).join('')}</ol>
    <button class="tutsteps__x mk-btn mk-btn--tertiary" data-tut-x>Скрыть список</button>`;
}
