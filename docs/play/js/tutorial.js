// «Как играть» (обучение новичка): приветствие простыми словами и показ на самом экране. Показ кончается на указателе
// дела (#goal, js/chapters.js) — он один и ведёт дальше; прежнего списка «Первые шаги» больше нет (21 «Завязка» §6).
// Хранится в localStorage; на мир не влияет. Открыть снова: «Ещё → Как играть».
// Темп (24 §3.3): новичку показ сам больше не открывается. Вместо восьми карточек — три строки у места, каждая один
// раз, без затемнения и без паузы: где первое дело, как пустить время, где забрать награду. Полный показ — по кнопке.
import { S, esc } from './app.js';
import { sinceBreak, noteBreak, CALM_MS } from './calm.js';
import { nextBuildReady, nextBuildOffer } from './nextbuild.js';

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
  { t: '#advice', h: 'Совет', p: () => 'Здесь — что выгодно прямо сейчас. Кнопка «Сделать» сразу откроет нужное. Коснитесь текста — совет развернётся целиком.' },
  { t: '.belt', h: 'Разделы', p: () => 'Держава — земля и деньги: казна, владения, вассалы, стройки. Войско — армии. Двор — люди: семья, витан, соседи, замыслы. Летопись — что уже случилось. Ещё — указатель всех меню, сохранения и «Как играть».' },
  { t: '#goal', h: 'Не знаете, что делать?', p: () => 'Смотрите сюда. Здесь всегда одно дело: что сделать, сколько уже сделано и что за это дадут. «Вести меня» откроет нужное место и покажет кнопку. Сделали — здесь же появится «Забрать» награду.' },
];
/** Игрок ещё осваивается (не взял трёх наград за дела): «Совет» на карте открыт и в войну (см. war/index.js). */
export const learning = () => !st().stepsDone;
/** Освоился: три награды взяты или первая глава позади (зовёт js/chapters.js). Дальше «Совет» в войну — по кнопке. */
export function graduate() { if (!st().stepsDone) put({ stepsDone: 1 }); }

let box = null, i = 0, wasRunning = false;
const sel = (s) => (typeof s.t === 'function' ? s.t() : s.t);
const spot = (s) => { const el = s.t ? document.querySelector(sel(s)) : null; return el && !el.hidden && el.getBoundingClientRect().width ? el : null; };
export function maybeTutorial() { if (!robot() && !st().tour) startCoach(); }

// ── Три строки у места ──
// Первая строка ведёт к постройке (24 §3.3): строка «Что построить дальше» с кнопкой «Строить» стоит над указателем дела.
// Нечего или не на что строить — строка показывает на указатель дела, как прежде.
const COACH = [
  { id: 'goal', t: () => (nextBuildOffer() ? '#nextbuild' : '#goal'), text: () => (nextBuildOffer() ? 'Начните с постройки. Коснитесь «Строить»' : 'Ваше первое дело — здесь. Коснитесь «Вести меня»'), when: () => nextBuildReady() },
  { id: 'clock', t: '#clock', text: 'Приказ отдан. Пустите время: ▶', when: () => (S.orders || 0) > 0 && !S.running },
  { id: 'claim', t: '#goal', text: 'Дело сделано. Заберите награду здесь', when: () => !!(S.st && S.st.deeds && S.st.deeds.claimable > 0) && sinceBreak() >= CALM_MS }, // не следом за вестью или окном (24 §2.2)
];
const COACH_MS = 12000;
let coachTimer = 0, line = null, lineAt = 0;
const quiet = () => !S.st || S.winOpen || S.sheet || S.rpOpen || box || document.body.classList.contains('has-prologue');
function dropLine() { if (line) { line.remove(); line = null; } }
function startCoach() {
  if (coachTimer) return;
  coachTimer = setInterval(() => {
    const seen = st().coach || {};
    if (COACH.every((c) => seen[c.id])) { clearInterval(coachTimer); coachTimer = 0; dropLine(); put({ tour: 'coached' }); return; }
    if (line) { if (quiet() || performance.now() - lineAt > COACH_MS) dropLine(); else place(); return; }
    if (quiet()) return;
    const c = COACH.find((x) => !seen[x.id] && x.when() && spot(x));
    if (!c) return;
    put({ coach: { ...seen, [c.id]: 1 } });
    const text = typeof c.text === 'function' ? c.text() : c.text;
    line = document.createElement('button'); line.type = 'button'; line.className = 'coach'; line.dataset.t = sel(c);
    line.setAttribute('aria-label', text + '. Коснитесь, чтобы убрать');
    line.innerHTML = `<span class="coach__t">${esc(text)}</span>`;
    line.addEventListener('click', dropLine);
    document.body.append(line); lineAt = performance.now(); noteBreak(); place();
    // касание самого места убирает строку: дальше игрок идёт сам
    const el = spot(c); if (el) el.addEventListener('pointerdown', dropLine, { once: true, capture: true });
  }, 700);
}
// строка встаёт у своего места: над ним, если оно в нижней половине экрана, иначе под ним; стрелка смотрит на место
function place() {
  const el = line && document.querySelector(line.dataset.t); if (!el || !el.getBoundingClientRect().width) { dropLine(); return; }
  const r = el.getBoundingClientRect(), up = r.top + r.height / 2 > innerHeight / 2;
  line.classList.toggle('coach--up', up);
  line.style.top = up ? '' : Math.round(r.bottom + 8) + 'px';
  line.style.bottom = up ? Math.round(innerHeight - r.top + 8) + 'px' : '';
  line.style.setProperty('--ax', Math.round(Math.min(Math.max(r.left + r.width / 2, 28), innerWidth - 28)) + 'px');
}
export function startTour() {
  dropLine();
  wasRunning = !!S.running; if (S.running && S.setRunning) S.setRunning(false);
  i = 0; draw();
}
function end(skip) {
  if (box) { box.remove(); box = null; }
  put({ tour: skip ? 'skipped' : 'done' });
  if (wasRunning && !S.winOpen && S.setRunning) S.setRunning(true); // время шло до показа — идёт и дальше
  wasRunning = false;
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
