// Пролог (21 «Завязка» §6.3; темп — 24 §3.3): после «Начать правление» — три сцены во весь экран из данных хоста («Йорк
// взят», «Кто вы», «Что на кону»), на каждой одна строка; последняя отдаёт игрока карте кнопкой «За дело». Титульного
// листа главы в первом показе нет: первое дело уже стоит на указателе. Остаток текста сцены и источник — под значком ⓘ.
// Все пять сцен целиком — «Вся предыстория» в листе глав (replay). Сцена — картина во весь экран (art/paint; нет картины — гравюра) с медленным проходом, внизу на тёмной
// подложке дата, название и две-три короткие строки крупно; сцены сменяются наплывом, строки приходят по одной.
// Касание в любом месте — дальше; «Пропустить» ведёт сразу к титульному листу главы. Источник сцены — под значком ⓘ.
// Показывается только в новой партии; при «Продолжить» и загрузке — никогда. Музыка начинается с первого касания
// (js/music.js), звук переворота листа — js/sfx.js. При «меньше движения» картина стоит, строки не выезжают.
// Картины грузятся по одной: текущая и следующая сцена, не все сразу.
import { S, esc, mk } from './app.js';
import { splitLead } from './lead.js';
import { sfx } from './sfx.js';
import { picture, paint } from './art.js';

const reduced = () => typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches;
const param = (k) => new URLSearchParams(location.search).get(k);
/** Проверки и стенды идут без пролога (как и без показа «Как играть»), пока сами его не попросят: window.__mkPrologue. */
export const wantPrologue = () => !(typeof navigator !== 'undefined' && navigator.webdriver && !window.__mkPrologue) && !S.autoplay && param('warfix') !== '1' && param('menufix') !== '1' && !param('noprologue');

const sentences = (t) => String(t || '').split(/(?<=[.!?…])\s+/).filter(Boolean);
const plainSource = (s) => String(s || '').replace(/\bs\.\s?a\.\s*/g, 'под годом ');
const FIRST_SHOW = /_(york|king|stake)$/; // сцены первого показа; остальные — в «Всей предыстории»
const LEAD_WORDS = 10;   // строка сцены: первое предложение (24 §3.2: сцена 16 слов, предел 20 — с датой, названием и кнопкой)
const MIN_TITLE_MS = 1300; // заставка не мелькает, даже если летопись открылась мгновенно
const TAP_GUARD_MS = 320;  // двойное касание не перелистывает две сцены

/**
 * Открыть пролог сразу (заставка), пока хост создаёт партию. Возвращает { begin(onDone), abort() }.
 * begin зовут, когда партия готова: он берёт сцены у хоста и ведёт показ; onDone — когда нажато «За дело».
 * replay — просмотр из листа главы: без титульного листа, по окончании просто закрывается.
 */
export function openPrologue({ replay = false } = {}) {
  const t0 = performance.now();
  const root = document.createElement('div');
  root.id = 'prologue'; root.className = 'pro mk-binding';
  root.setAttribute('role', 'dialog'); root.setAttribute('aria-modal', 'true'); root.setAttribute('aria-label', 'Пролог');
  root.innerHTML = `<header class="pro__top"><ol class="pro__pips" aria-hidden="true"></ol><button type="button" class="pro__skip" data-pro="skip" hidden>Пропустить</button></header>
    <div class="pro__stage"><section class="pro__scene pro__scene--title is-on"><p class="pro__brand">Средневековые королевства</p><h1 class="pro__big mk-gilt">Летопись первая</h1><div class="mk-rule mk-rule--short" aria-hidden="true"></div><p class="pro__wait" role="status">Летописец открывает книгу…</p></section></div>
    <footer class="pro__foot" hidden><button type="button" class="pro__src" data-pro="src" aria-label="Откуда это известно" aria-expanded="false"><i class="mk-i mk-i--info" aria-hidden="true"></i></button><span class="pro__hint">Коснитесь экрана — дальше</span></footer>
    <aside class="pro__note mk-vellum" hidden></aside>`;
  // заставка пролога — та же картина, что на первом экране, в тени: переход без пустого тёмного листа
  if (paint('start')) { const back = picture('start', { format: 'fill', eager: true, cls: 'pro__back' }); back.setAttribute('aria-hidden', 'true'); root.querySelector('.pro__scene--title').prepend(back); }
  document.body.append(root);
  document.body.classList.add('has-prologue');
  const stage = root.querySelector('.pro__stage'), foot = root.querySelector('.pro__foot'), note = root.querySelector('.pro__note');
  const pips = root.querySelector('.pro__pips'), skip = root.querySelector('.pro__skip');
  let scenes = [], at = -1, lastTap = 0, done = null, closed = false; const onChapter = false;
  const timing = { openedAt: Date.now(), scenes: [] }; // для проверки: когда какая сцена показана
  S.prologue = { state: () => ({ at, of: scenes.length, chapter: onChapter, closed, note: !note.hidden, timing }) };

  function close(cb) {
    if (closed) return; closed = true;
    document.removeEventListener('keydown', onKey, true);
    root.classList.add('is-leaving');
    setTimeout(() => { root.remove(); document.body.classList.remove('has-prologue'); }, reduced() ? 0 : 420);
    if (cb) cb();
  }
  function sceneNode(s, i) {
    const el = document.createElement('section');
    el.className = 'pro__scene pro__scene--' + (i % 2 ? 'b' : 'a');
    el.setAttribute('aria-label', `Сцена ${i + 1} из ${scenes.length}: ${s.titleRu}`);
    const last = i === scenes.length - 1;
    el.innerHTML = `<div class="pro__art"><div class="pro__pan"></div></div>
      <div class="pro__text"><p class="pro__date">${esc(s.dateRu || '')}</p><h1 class="pro__title mk-gilt">${esc(s.titleRu || '')}</h1>
        ${sentences(replay ? s.textRu : splitLead(s.textRu, LEAD_WORDS).lead).map((x, k) => `<p class="pro__line" style="--k:${k}">${esc(x)}</p>`).join('')}
        ${last && !replay ? '<button type="button" class="mk-btn mk-btn--primary mk-btn--block pro__go" data-pro="go">За дело</button>' : ''}</div>`;
    const id = s.plate || 'pl-867-05-witan', pic = paint(id), pan = el.querySelector('.pro__pan');
    if (pic) { el.classList.add('pro__scene--paint'); pan.style.setProperty('--ar', pic.w + ' / ' + pic.h); }
    pan.append(picture(id, { alt: s.plateAltRu || '', format: 'fill', settle: true, eager: true }));
    return el;
  }
  function show(i) {
    if (closed) return;
    at = i; note.hidden = true; root.querySelector('.pro__src').setAttribute('aria-expanded', 'false');
    const s = scenes[i], last = i === scenes.length - 1;
    const old = stage.querySelector('.pro__scene.is-on');
    const el = sceneNode(s, i);
    stage.append(el);
    requestAnimationFrame(() => { el.classList.add('is-on'); if (old) { old.classList.remove('is-on'); old.classList.add('is-out'); setTimeout(() => old.remove(), reduced() ? 0 : 950); } });
    pips.innerHTML = scenes.map((_, k) => `<li class="${k < i ? 'is-done' : k === i ? 'is-on' : ''}"></li>`).join('');
    pips.setAttribute('aria-label', `Сцена ${i + 1} из ${scenes.length}`);
    skip.hidden = false; foot.hidden = false;
    root.querySelector('.pro__hint').textContent = last && !replay ? '' : '›';
    root.querySelector('.pro__hint').setAttribute('aria-label', last ? 'Коснитесь экрана — закрыть' : 'Коснитесь экрана — дальше');
    root.classList.toggle('is-last', last);
    timing.scenes.push({ i, ms: Date.now() - timing.openedAt });
    if (i > 0) sfx('page');
    preload(scenes[i + 1]);
  }
  function preload(sc) { if (!sc) return; const pic = paint(sc.plate), im = new Image(); im.src = pic ? pic.url : mk.assets.engravings + sc.plate + '.svg'; }
  // «Пропустить» и Esc: сразу к карте. Титульный лист главы первый показ больше не открывает (24 §3.3).
  function toChapter() {
    if (closed) return;
    close(done);
  }
  function next() {
    const now = performance.now();
    if (now - lastTap < TAP_GUARD_MS || at < 0 || onChapter) return;
    lastTap = now;
    if (at < scenes.length - 1) show(at + 1);
    else if (replay) close(done); // в первом показе последнюю сцену закрывает только её кнопка: ставка должна быть прочитана
  }
  function showNote() {
    const s = scenes[at]; if (!s) return;
    const open = note.hidden;
    note.hidden = !open;
    root.querySelector('.pro__src').setAttribute('aria-expanded', String(open));
    if (!open) return;
    const lg = { A: 'летопись или грамота того времени', B: 'поздний, но надёжный автор или вывод историков', C: 'предание, житие или догадка' };
    const more = replay ? '' : splitLead(s.textRu, LEAD_WORDS).rest;
    note.innerHTML = `${more ? `<h2 class="pro__note-h">Подробнее</h2><p class="pro__claim pro__more">${esc(more)}</p>` : ''}<h2 class="pro__note-h">Откуда это известно</h2>${(s.claims || []).map((c) => `<p class="pro__claim">${esc(c.textRu)}${c.noteRu ? ` <em>Оговорка: ${esc(plainSource(c.noteRu))}</em>` : ''}<small><b class="hist__m" aria-hidden="true">${esc(c.reliability)}</b> ${esc(plainSource(c.sourceRu))}. Надёжность ${esc(c.reliability)} — ${esc(lg[c.reliability] || '')}.</small></p>`).join('') || `<p class="pro__claim">${esc(plainSource(s.sourceRu))}</p>`}
      <button type="button" class="mk-btn mk-btn--secondary mk-btn--block" data-pro="src">Понятно</button>`;
  }
  root.addEventListener('click', (e) => {
    const b = e.target.closest('[data-pro]');
    if (b) {
      e.stopPropagation();
      const k = b.dataset.pro;
      if (k === 'skip') toChapter();
      else if (k === 'src') showNote();
      else if (k === 'chapter') toChapter();
      else if (k === 'go') close(done);
      return;
    }
    if (e.target.closest('.pro__note')) return;
    if (!note.hidden) { note.hidden = true; root.querySelector('.pro__src').setAttribute('aria-expanded', 'false'); return; }
    next();
  });
  function onKey(e) {
    if (closed) return;
    if (e.code === 'Escape') { e.preventDefault(); e.stopPropagation(); if (at >= 0) toChapter(); }
    else if (['Space', 'Enter', 'ArrowRight'].includes(e.code) && !e.target.closest('button')) { e.preventDefault(); e.stopPropagation(); next(); }
  }
  document.addEventListener('keydown', onKey, true);

  return {
    /** Партия готова: взять сцены и начать. Нет сцен (пакет без пролога) — закрыться и вернуть false. */
    async begin(onDone) {
      done = onDone || null;
      let p = null;
      try { p = await S.host.query('prologue', {}); } catch (e) { p = null; }
      scenes = ((p && p.scenes) || []).slice().sort((a, b) => a.order - b.order);
      const short = scenes.filter((x) => FIRST_SHOW.test(String(x.id || '')));
      if (!replay && scenes.length > 3) scenes = short.length === 3 ? short : scenes.slice(-3);
      if (!scenes.length) { close(); return false; }
      // первая картина — заранее, чтобы сцена не открывалась пустой рамой; следующие — по одной, пока читается текущая
      preload(scenes[0]);
      const wait = Math.max(0, MIN_TITLE_MS - (performance.now() - t0));
      setTimeout(() => show(0), replay ? 0 : wait);
      return true;
    },
    abort() { close(); },
  };
}

export const PROLOGUE_ACT = {
  async 'prologue-replay'() { if (document.querySelector('#prologue')) return; const p = openPrologue({ replay: true }); await p.begin(null); },
};
