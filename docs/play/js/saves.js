// «Сохранения» (жалоба владельца: «добавь возможность сохранения»): три закладки летописи и автосохранение. Каждая
// закладка — то, что отдаёт host.save() (зерно + журнал приказов; загрузка переигрывает журнал), и подпись веба:
// savedAt (настоящее время), ruler, realm, dateText. Лист открывается из «Ещё», кнопкой у карты и со старта
// («Загрузить…»); пока он открыт, время стоит. Только отображение и localStorage: мир меняют лишь приказы.
import { S, $, esc, toast, confirm2, setRunning, closeSheet } from './app.js';

export const AUTO_KEY = 'mk.play.save.v2';
const OLD_MANUAL = 'mk.play.save.manual.v1';
export const SLOT_KEY = (n) => 'mk.play.save.slot.' + n;
const SLOTS = [1, 2, 3];
const MONTHS = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];

// Игровая дата из ISO хоста «0867-03-04» → «4 марта 867»
export function gameDateRu(iso) {
  const m = /^(-?\d+)-(\d+)-(\d+)/.exec(String(iso || ''));
  return m ? Number(m[3]) + ' ' + MONTHS[Number(m[2]) - 1] + ' ' + Number(m[1]) : '';
}
// Настоящее время сохранения: «19.12.2026, 10:42»
function realRu(iso) {
  if (!iso) return '';
  const d = new Date(iso); if (Number.isNaN(d.getTime())) return '';
  const p = (n) => String(n).padStart(2, '0');
  return p(d.getDate()) + '.' + p(d.getMonth() + 1) + '.' + d.getFullYear() + ', ' + p(d.getHours()) + ':' + p(d.getMinutes());
}

function read(key) {
  let raw = null;
  try { raw = localStorage.getItem(key); } catch (e) { return null; }
  if (!raw) return null;
  let v = null;
  try { v = JSON.parse(raw); } catch (e) { return { raw, broken: true }; }
  return { raw, date: v.date || '', dateText: v.dateText || gameDateRu(v.date), ruler: v.ruler || '', realm: v.realm || '', savedAt: v.savedAt || null, seed: v.seed };
}

// Старое «Сохранить сейчас» (одно место) переезжает в слот 1 — один раз
export function migrateSaves() {
  try {
    const old = localStorage.getItem(OLD_MANUAL);
    if (!old) return;
    if (!localStorage.getItem(SLOT_KEY(1))) localStorage.setItem(SLOT_KEY(1), old);
    localStorage.removeItem(OLD_MANUAL);
  } catch (e) { /* хранилище недоступно — оставим как есть */ }
}
export function anySaves() {
  migrateSaves();
  return SLOTS.some((n) => !!read(SLOT_KEY(n))) || !!read(AUTO_KEY);
}

// Сохранение с подписью веба: JSON хоста + savedAt, ruler, realm, dateText (загрузка читает только поля хоста)
async function snapshot() {
  const raw = await S.host.save();
  const v = JSON.parse(raw);
  const h = (S.st && S.st.hud) || {};
  v.savedAt = new Date().toISOString();
  v.ruler = h.name || '';
  v.realm = h.title || '';
  v.dateText = (S.st && S.st.dateText) || gameDateRu(v.date);
  return JSON.stringify(v);
}

// ── Лист «Сохранения» ─────────────────────────────────────────────────────────
const P = { open: false, inGame: false, wasRunning: false };

export function openSaves({ inGame = !!S.st } = {}) {
  migrateSaves();
  P.inGame = inGame && !!S.st;
  if (!P.open && P.inGame) { P.wasRunning = !!S.running; if (S.running || S.fork) { S.fork = null; setRunning(false); } }
  if (P.inGame && S.sheet) closeSheet();
  P.open = true;
  render();
}
export function closeSaves({ resume = true } = {}) {
  const box = $('#saves'); if (box) box.remove();
  const was = P.open && P.inGame && P.wasRunning;
  P.open = false; P.wasRunning = false;
  document.body.classList.remove('has-saves');
  if (resume && was && S.st) { if (S.winOpen) S.wasRunning = true; else setRunning(true); } // под листом встало окно — время пойдёт после него
}

function row(n) {
  const s = read(SLOT_KEY(n));
  const when = s && !s.broken ? `<b>${esc(s.dateText || '—')}</b><small>${esc([s.ruler, s.realm].filter(Boolean).join(' · ') || 'летопись')}</small><small>${s.savedAt ? 'сохранено ' + esc(realRu(s.savedAt)) : 'сохранено раньше'}</small>` : s && s.broken ? '<b>Повреждено</b><small>прочесть нельзя</small>' : '<b class="saves__empty">Пусто</b><small>здесь ещё ничего не сохранено</small>';
  const acts = [];
  if (P.inGame) acts.push(`<button class="mk-btn mk-btn--primary" data-act="save-slot" data-slot="${n}">Сохранить сюда</button>`);
  if (s && !s.broken) acts.push(`<button class="mk-btn mk-btn--secondary" data-act="load-slot" data-slot="${n}">Загрузить</button>`);
  if (s) acts.push(`<button class="mk-btn mk-btn--tertiary" data-act="erase-slot" data-slot="${n}" aria-label="Стереть слот ${n}">Стереть</button>`);
  return `<li class="saves__row" data-slot="${n}"><div class="saves__n">${n}</div><div class="saves__info"><span class="saves__k">Слот ${n}</span>${when}</div><div class="saves__acts">${acts.join('')}</div></li>`;
}
function render() {
  let box = $('#saves');
  if (!box) {
    box = document.createElement('div');
    box.id = 'saves'; box.className = 'saves-wrap';
    box.addEventListener('click', (e) => { if (e.target === box) closeSaves(); });
    // в игре — внутри #game (тосты «Сохранено» поверх листа), со старта — поверх стартового экрана
    (P.inGame && !$('#game').hidden ? $('#game') : document.body).append(box);
  }
  document.body.classList.add('has-saves');
  const a = read(AUTO_KEY);
  const auto = a && !a.broken
    ? `<li class="saves__row saves__row--auto"><div class="saves__n"><i class="mk-i mk-i--hourglass mk-i--16"></i></div><div class="saves__info"><span class="saves__k">Автосохранение · ${esc(a.dateText || gameDateRu(a.date))}</span><small>игра пишет сама: на паузе, после приказа, раз в полминуты</small></div>${P.inGame ? '' : '<div class="saves__acts"><button class="mk-btn mk-btn--secondary" data-act="load-auto">Загрузить</button></div>'}</li>`
    : '<li class="saves__row saves__row--auto"><div class="saves__n"><i class="mk-i mk-i--hourglass mk-i--16"></i></div><div class="saves__info"><span class="saves__k">Автосохранение</span><small>появится после первой паузы</small></div></li>';
  box.innerHTML = `<section class="saves mk-vellum" role="dialog" aria-modal="true" aria-label="Сохранения">
    <div class="saves__head"><div><h2 class="saves__title">Сохранения</h2><p class="saves__sub">${P.inGame ? 'Время стоит, пока лист открыт · ' + esc((S.st && S.st.dateText) || '') : 'Выберите, откуда продолжить летопись'}</p></div>
      <button class="mk-btn mk-btn--icon" data-act="saves-close" aria-label="Закрыть"><i class="mk-i mk-i--close"></i></button></div>
    <ul class="saves__list">${SLOTS.map(row).join('')}${auto}</ul>
  </section>`;
}

async function loadRaw(raw, what) {
  closeSaves({ resume: false });
  try { if (S.continueSaved) await S.continueSaved(raw); }
  catch (e) {
    console.warn('save load:', e && e.message);
    const why = 'Это сохранение не читается: ' + String((e && e.message) || e).split('\n')[0] + '. Прежняя партия цела.';
    if (S.st) toast(why, 'bad'); else $('#start-status').textContent = why;
    return;
  }
  if (what) toast('Загружено: ' + what, 'good');
}

export const SAVES_ACT = {
  saves() { openSaves(); },
  'saves-close'() { closeSaves(); },
  async 'save-slot'(d) {
    if (!S.st || !S.host) return;
    const n = Number(d.slot), key = SLOT_KEY(n);
    const old = read(key);
    if (old && !old.broken && !(await confirm2('Записать поверх слота ' + n + '? Там сейчас ' + (old.dateText || 'сохранение') + (old.ruler ? ' (' + old.ruler + ')' : '') + '.', 'Записать'))) return;
    let text;
    try { text = await snapshot(); } catch (e) { toast('Сохранить не удалось: ' + e.message, 'bad'); return; }
    try { localStorage.setItem(key, text); } catch (e) { toast('Сохранить не удалось: в хранилище браузера нет места. Сотрите слот или автосохранение.', 'bad'); return; }
    if (S.autosave) await S.autosave(true);
    toast('Сохранено: ' + (S.st.dateText || '') + ' · слот ' + n, 'good');
    if (P.open) render();
  },
  async 'load-slot'(d) {
    const n = Number(d.slot), s = read(SLOT_KEY(n));
    if (!s || s.broken) return;
    if (P.inGame && !(await confirm2('Загрузить слот ' + n + ' — ' + (s.dateText || '') + '? Всё, что было после последнего сохранения, пропадёт.', 'Загрузить'))) return;
    await loadRaw(s.raw, (s.dateText || '') + ' · слот ' + n);
  },
  async 'load-auto'() {
    const s = read(AUTO_KEY); if (!s || s.broken) return;
    await loadRaw(s.raw, null);
  },
  async 'erase-slot'(d) {
    const n = Number(d.slot);
    if (!(await confirm2('Стереть слот ' + n + '? Вернуть его будет нельзя.', 'Стереть'))) return;
    try { localStorage.removeItem(SLOT_KEY(n)); } catch (e) { /* */ }
    toast('Слот ' + n + ' стёрт', 'info');
    render();
    if (!P.inGame) { const b = $('#btn-load'); if (b) b.hidden = !anySaves(); }
  },
  'load-menu'() { openSaves({ inGame: false }); },
};
