// Метки тестировщика (UAT / F&F): кнопка «Метка» → касание места → тип и текст → запись в базу страницы.
// К метке прикладывается контекст: какой лист или окно открыто, что под пальцем, дата в игре, правитель,
// сборка и сохранение партии (зерно + журнал приказов) — по нему разработчик повторяет ровно этот момент.
// Без базы (локальная разработка) метки копятся в localStorage и их можно скопировать текстом.
import { S, $, esc, toast, setRunning } from './app.js';

const LOCAL_KEY = 'mk.feedback.local';
const NAME_KEY = 'mk.feedback.name';
const KINDS = [
  ['bug', 'Не работает', 'Ошибка, сломано, не то число'],
  ['unclear', 'Непонятно', 'Не ясно, что делать или что значит'],
  ['improve', 'Доработать', 'Работает, но плохо или некрасиво'],
  ['idea', 'Идея', 'Чего не хватает'],
];
const STATUS_RU = { new: 'принята', seen: 'смотрю', fixed: 'исправлено', wontfix: 'не будем', question: 'вопрос к вам' };

const F = { env: null, db: null, dbTried: false, mode: false, pin: null, mine: [] };

// ── окружение сборки ─────────────────────────────────────────────────────────
async function loadEnv() {
  try {
    const r = await fetch('data/env.json', { cache: 'no-store' });
    if (r.ok) return await r.json();
  } catch (e) { /* локально файла нет */ }
  return { env: 'dev', label: 'DEV', feedback: true };
}

async function loadBuild() {
  try {
    const r = await fetch('data/version.json', { cache: 'no-store' });
    if (r.ok) return (await r.json()).v || null;
  } catch (e) { /* нет файла */ }
  return null;
}

async function getDb() {
  if (F.dbTried) return F.db;
  F.dbTried = true;
  if (!(window.claude && typeof window.claude.use === 'function')) return null;
  try {
    F.db = await Promise.race([window.claude.use('db'), new Promise((res) => setTimeout(() => res(null), 12000))]);
  } catch (e) { F.db = null; }
  return F.db;
}

// ── контекст метки ───────────────────────────────────────────────────────────
function cssPath(el) {
  const parts = [];
  for (let n = el; n && n.nodeType === 1 && parts.length < 6 && n !== document.body; n = n.parentElement) {
    let p = n.tagName.toLowerCase();
    if (n.id) { parts.unshift(p + '#' + n.id); break; }
    const cls = [...n.classList].filter((c) => !c.startsWith('is-')).slice(0, 2);
    if (cls.length) p += '.' + cls.join('.');
    parts.unshift(p);
  }
  return parts.join(' > ');
}

function visibleTitle(sel) {
  const el = document.querySelector(sel);
  if (!el || el.hidden || el.offsetParent === null) return '';
  return (el.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 120);
}

function screenContext() {
  const sheet = S.sheet ? { kind: S.sheet.kind, target: S.sheet.target ?? null, tab: S.sheet.tab ?? null } : null;
  return {
    sheet,
    sheetTitle: visibleTitle('#sheet-title'),
    windowTitle: S.winOpen ? (visibleTitle('#window h1') || visibleTitle('#window h2') || visibleTitle('#window h3')) : '',
    rpOpen: !!(S.rpOpen || document.querySelector('#rp-root.is-open')),
    rpTitle: document.querySelector('#rp-root.is-open') ? visibleTitle('#rp-root.is-open h1') || visibleTitle('#rp-root.is-open h2') : '',
    start: !!(document.querySelector('#start') && !document.querySelector('#start').hidden),
  };
}

async function captureState() {
  const st = S.st || {};
  let save = null;
  try { if (S.host) save = await S.host.save(); } catch (e) { save = null; }
  if (save && save.length > 600000) save = null; // документ базы не резиновый; очень долгая партия — без журнала
  return {
    date: st.dateText || null,
    ruler: (st.hud && st.hud.name) || null,
    realm: (st.hud && st.hud.title) || null,
    gold: st.hud ? st.hud.gold : null,
    speed: S.speed, running: !!S.running,
    save,
    errors: (S.errors || []).slice(-5).map((e) => String(e).slice(0, 300)),
  };
}

// ── UI ───────────────────────────────────────────────────────────────────────
function el(html) { const t = document.createElement('template'); t.innerHTML = html.trim(); return t.content.firstElementChild; }

function mountButton() {
  // маленький язычок с одной буквой среды (U — UAT, F — F&F, D — DEV): не мешает игре, полное имя — в меню
  const letter = (String(F.env.label || F.env.env || 'M').trim()[0] || 'M').toUpperCase();
  const b = el(`<button id="fb-btn" class="fb-btn" type="button" aria-label="Оставить метку (${esc(F.env.label)})" title="Метка · ${esc(F.env.label)}">${esc(letter)}</button>`);
  b.addEventListener('click', (e) => { e.stopPropagation(); if (F.mode) leaveMarkMode(); else openMenu(); });
  document.body.appendChild(b);
  const layer = el('<div id="fb-layer" class="fb-layer" hidden><div class="fb-hint">Коснитесь места, где что-то не так<button type="button" class="fb-hint__x" aria-label="Отмена">×</button></div></div>');
  layer.addEventListener('click', onMarkTap, true);
  layer.querySelector('.fb-hint__x').addEventListener('click', (e) => { e.stopPropagation(); leaveMarkMode(); });
  document.body.appendChild(layer);
}

function openMenu() {
  closePanel();
  const n = F.mine.length;
  const p = el(`<div id="fb-panel" class="fb-panel fb-panel--menu" role="dialog" aria-label="Метки">
    <div class="fb-panel__head"><b>Метки тестировщика</b><small>${esc(F.env.label)} · сборка ${esc(F.env.build || '—')}</small><button type="button" class="fb-x" data-fb="close" aria-label="Закрыть">×</button></div>
    <button type="button" class="mk-btn mk-btn--primary mk-btn--block" data-fb="mark">Отметить место на экране</button>
    <button type="button" class="mk-btn mk-btn--secondary mk-btn--block" data-fb="general">Написать без места</button>
    <button type="button" class="mk-btn mk-btn--secondary mk-btn--block" data-fb="list">Мои метки${n ? ' (' + n + ')' : ''}</button>
    <p class="fb-note">Игра встаёт на паузу. К метке прикладываются экран, дата в игре и запись партии — я повторю ровно ваш момент.</p>
  </div>`);
  p.addEventListener('click', (e) => {
    const a = e.target.closest('[data-fb]'); if (!a) return;
    const k = a.dataset.fb;
    if (k === 'close') closePanel();
    else if (k === 'mark') { closePanel(); enterMarkMode(); }
    else if (k === 'general') { closePanel(); openForm(null); }
    else if (k === 'list') openList();
  });
  document.body.appendChild(p);
}

function pause() { try { if (S.running) setRunning(false); } catch (e) { /* ignore */ } }

function enterMarkMode() {
  F.mode = true; pause();
  $('#fb-layer').hidden = false;
  $('#fb-btn').classList.add('is-on');
}

function leaveMarkMode() {
  F.mode = false;
  $('#fb-layer').hidden = true;
  $('#fb-btn').classList.remove('is-on');
  if (F.pin) { F.pin.remove(); F.pin = null; }
}

function onMarkTap(e) {
  if (e.target.closest('.fb-hint')) return;
  e.preventDefault(); e.stopPropagation();
  const layer = $('#fb-layer');
  layer.hidden = true;
  const under = document.elementFromPoint(e.clientX, e.clientY);
  layer.hidden = false;
  const vw = window.innerWidth, vh = window.innerHeight;
  const target = under && !under.closest('#fb-btn') ? {
    path: cssPath(under),
    text: (under.textContent || under.getAttribute('aria-label') || '').replace(/\s+/g, ' ').trim().slice(0, 160),
    role: under.getAttribute('role') || under.tagName.toLowerCase(),
  } : null;
  const spot = { x: +(e.clientX / vw).toFixed(4), y: +(e.clientY / vh).toFixed(4), vw, vh };
  if (F.pin) F.pin.remove();
  F.pin = el(`<div class="fb-pin" style="left:${e.clientX}px;top:${e.clientY}px"></div>`);
  document.body.appendChild(F.pin);
  layer.hidden = true;
  openForm({ spot, target });
}

function openForm(where) {
  closePanel(); pause();
  const name = localStorage.getItem(NAME_KEY) || '';
  const p = el(`<div id="fb-panel" class="fb-panel" role="dialog" aria-label="Новая метка">
    <div class="fb-panel__head"><b>${where ? 'Метка на экране' : 'Метка без места'}</b>${where && where.target && where.target.text ? `<small>«${esc(where.target.text.slice(0, 60))}»</small>` : ''}<button type="button" class="fb-x" data-fb="cancel" aria-label="Отмена">×</button></div>
    <div class="fb-kinds" role="radiogroup" aria-label="Что это">
      ${KINDS.map(([id, ru, hint], i) => `<label class="fb-kind"><input type="radio" name="fb-kind" value="${id}"${i === 0 ? ' checked' : ''}><span><b>${ru}</b><small>${hint}</small></span></label>`).join('')}
    </div>
    <textarea id="fb-text" class="fb-text" rows="4" maxlength="2000" placeholder="Что не так или что сделать? Например: «Казна показывает не число»"></textarea>
    <label class="fb-sev"><input type="checkbox" id="fb-block"> Мешает играть дальше</label>
    <input id="fb-name" class="fb-name" type="text" maxlength="40" placeholder="Ваше имя (необязательно)" value="${esc(name)}">
    <div class="fb-row"><button type="button" class="mk-btn mk-btn--secondary" data-fb="cancel">Отмена</button><button type="button" class="mk-btn mk-btn--primary" data-fb="send">Отправить</button></div>
  </div>`);
  p.addEventListener('click', async (e) => {
    const a = e.target.closest('[data-fb]'); if (!a) return;
    if (a.dataset.fb === 'cancel') { closePanel(); leaveMarkMode(); return; }
    if (a.dataset.fb === 'send') {
      const text = $('#fb-text').value.trim();
      if (!text) { $('#fb-text').focus(); $('#fb-text').classList.add('is-bad'); return; }
      a.disabled = true; a.textContent = 'Сохраняю…';
      const nm = $('#fb-name').value.trim(); localStorage.setItem(NAME_KEY, nm);
      await send({
        kind: (p.querySelector('input[name=fb-kind]:checked') || {}).value || 'bug',
        text, blocking: $('#fb-block').checked, tester: nm || null, where,
      });
      closePanel(); leaveMarkMode();
    }
  });
  document.body.appendChild(p);
  setTimeout(() => { const t = $('#fb-text'); if (t) t.focus(); }, 50);
}

function closePanel() { const p = $('#fb-panel'); if (p) p.remove(); }

function newId() {
  const r = crypto.getRandomValues(new Uint32Array(2));
  return 'fb_' + Date.now().toString(36) + '_' + r[0].toString(36) + r[1].toString(36).slice(0, 4);
}

async function send(entry) {
  const id = newId();
  const doc = {
    id, ...entry,
    env: F.env.env, build: F.env.build || null,
    screen: screenContext(), state: await captureState(),
    ua: navigator.userAgent.slice(0, 200), at: new Date().toISOString(),
    status: 'new', reply: null,
  };
  const db = await getDb();
  let ok = false;
  if (db) {
    try { await db.doc('feedback/' + id).set(doc); ok = true; } catch (e) { ok = false; }
  }
  if (!ok) {
    const arr = JSON.parse(localStorage.getItem(LOCAL_KEY) || '[]'); arr.push(doc);
    try { localStorage.setItem(LOCAL_KEY, JSON.stringify(arr.slice(-50))); } catch (e) { /* квота */ }
  }
  F.mine.unshift({ id, kind: doc.kind, text: doc.text, at: doc.at, status: 'new', reply: null, local: !ok });
  rememberMine();
  toast(ok ? 'Метка сохранена — спасибо!' : 'Метка сохранена на этом устройстве (база недоступна)', ok ? 'good' : 'info');
  refreshBadge();
}

function rememberMine() { try { localStorage.setItem('mk.feedback.mine', JSON.stringify(F.mine.slice(0, 200))); } catch (e) { /* */ } }

async function openList() {
  closePanel();
  const p = el(`<div id="fb-panel" class="fb-panel" role="dialog" aria-label="Мои метки">
    <div class="fb-panel__head"><b>Мои метки</b><small>статус ставит разработчик</small><button type="button" class="fb-x" data-fb="close" aria-label="Закрыть">×</button></div>
    <ol class="fb-list"><li class="fb-note">Загружаю…</li></ol>
    <div class="fb-row"><button type="button" class="mk-btn mk-btn--secondary" data-fb="copy">Скопировать текстом</button><button type="button" class="mk-btn mk-btn--primary" data-fb="close">Готово</button></div>
  </div>`);
  p.addEventListener('click', async (e) => {
    const a = e.target.closest('[data-fb]'); if (!a) return;
    if (a.dataset.fb === 'close') closePanel();
    if (a.dataset.fb === 'copy') {
      const local = localStorage.getItem(LOCAL_KEY) || '[]';
      const txt = F.mine.map((m, i) => `${i + 1}. [${m.kind}] ${m.text}`).join('\n') + (local !== '[]' ? '\n\n' + local : '');
      try { await navigator.clipboard.writeText(txt); toast('Скопировано', 'good'); } catch (err) { toast('Не удалось скопировать', 'bad'); }
    }
  });
  document.body.appendChild(p);
  await syncStatuses();
  const ol = p.querySelector('.fb-list');
  if (!F.mine.length) { ol.innerHTML = '<li class="fb-note">Пока меток нет.</li>'; return; }
  ol.innerHTML = F.mine.map((m) => `<li class="fb-item fb-item--${esc(m.status)}">
    <div class="fb-item__top"><span class="fb-tag">${esc((KINDS.find((k) => k[0] === m.kind) || ['', m.kind])[1])}</span><span class="fb-st">${esc(STATUS_RU[m.status] || m.status)}${m.local ? ' · на устройстве' : ''}</span></div>
    <div class="fb-item__text"></div>${m.reply ? '<div class="fb-item__reply"></div>' : ''}</li>`).join('');
  [...ol.children].forEach((li, i) => {
    li.querySelector('.fb-item__text').textContent = F.mine[i].text;
    const r = li.querySelector('.fb-item__reply'); if (r) r.textContent = 'Ответ: ' + F.mine[i].reply;
  });
}

async function syncStatuses() {
  const db = await getDb();
  if (!db) return;
  await Promise.all(F.mine.filter((m) => !m.local).slice(0, 40).map(async (m) => {
    try {
      const snap = await db.doc('feedback/' + m.id).get();
      if (snap.exists) { const d = snap.data(); m.status = d.status || m.status; m.reply = d.reply || null; }
    } catch (e) { /* нет сети — оставим как было */ }
  }));
  rememberMine();
  refreshBadge();
}

function refreshBadge() {
  const b = $('#fb-btn'); if (!b) return;
  const news = F.mine.filter((m) => m.status === 'fixed' || m.status === 'question').length;
  b.classList.toggle('has-news', news > 0);
}

export async function initFeedback() {
  F.env = await loadEnv();
  if (!F.env.build) F.env.build = await loadBuild();
  if (F.env.feedback === false) return;
  try { F.mine = JSON.parse(localStorage.getItem('mk.feedback.mine') || '[]'); } catch (e) { F.mine = []; }
  mountButton();
  document.documentElement.dataset.env = F.env.env;
  setTimeout(syncStatuses, 20000);
}
