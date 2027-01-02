// Обучение войне в первые минуты (19 §9): подсказки не блокируют игру, каждую можно пропустить, «Я знаю войну» —
// больше не показывать. Хранится в localStorage; на мир не влияет.
// Темп (24 §3.3): подсказка — не длиннее 15 слов и не поверх другого обучения: первая («Вы — …») ждёт, пока уйдут пролог,
// титульный лист, окна и строка обучения у места.
import { S, esc } from '../app.js';
import { sinceBreak, noteBreak, CALM_MS } from '../calm.js';

const KEY = 'mk.play.war.hints.v1';
let seen = null;
const load = () => { if (seen) return seen; try { seen = JSON.parse(localStorage.getItem(KEY) || '{}'); } catch (e) { seen = {}; } return seen; };
const save = () => { try { localStorage.setItem(KEY, JSON.stringify(seen)); } catch (e) { /* приватный режим */ } };
/** Первые три месяца партии. Дата ведущего — с ведущим нулём («0867-01-01»); без нуля её пишут стенды. */
export const isEarly = (date) => /^0?867-0[1-3]/.test(String(date || ''));
const early = () => !!(S.war && S.war.fx) || isEarly(S.st && S.st.date);

const TEXT = {
  start: (w) => `Вы — ${w.me ? w.me.name : 'король'}: синий щит с венцом. Кнопка «Я» в ленте вернёт к вам.`,
  foe: (w, a) => `${a && a.label ? a.label : 'Враг'}: ${a && a.host ? 'Великое войско данов' : 'вымпел с ласточкиным хвостом — враг'}. Коснитесь стяга — что о нём известно.`,
  select: () => 'Коснитесь графства — путь с днями. Потом «Выступить». Или просто потяните щит к графству.',
  roster: () => 'Карта — люди одного шира или дружины. Бьются они по-разному. Знать даёт свои Приёмы.',
  tale: () => 'Первый урок боя — «Сказание: Винчестер, 860» в листе «Войско». Мир оно не тронет.',
};
/** Текст подсказки шага (для проверки длины: docs/play/check-line.js). */
export const hintText = (step, w, a) => (TEXT[step] ? TEXT[step](w || {}, a) : '');
export function hint(step, a) {
  const s = load();
  if (s.off || s[step] || !early() || !S.st || !S.st.war) return;
  if (S.autoplay && !(S.war && S.war.fx)) return;
  const f = TEXT[step]; if (!f) return;
  s[step] = 1; save();
  show(f(S.st.war, a));
}
function show(text) {
  let el = document.getElementById('warhint');
  if (!el) {
    el = document.createElement('aside');
    el.id = 'warhint'; el.className = 'warhint mk-vellum'; el.setAttribute('role', 'note');
    document.getElementById('game').append(el);
    el.addEventListener('click', (e) => {
      const b = e.target.closest('[data-wh]'); if (!b) return;
      e.stopPropagation();
      if (b.dataset.wh === 'off') { load().off = 1; save(); }
      el.hidden = true;
    });
  }
  el.innerHTML = `<p>${esc(text)}</p><div class="warhint__acts"><button class="mk-btn mk-btn--secondary" data-wh="ok">Понятно</button><button class="mk-btn mk-btn--tertiary" data-wh="off">Я знаю войну</button></div>`;
  el.hidden = false; noteBreak();
  document.documentElement.style.setProperty('--warhint-h', el.offsetHeight + 10 + 'px');
  clearTimeout(show.t); show.t = setTimeout(() => { el.hidden = true; }, 14000);
}
// Первая подсказка не спорит с прологом и обучением: ждёт, пока экран три секунды подряд свободен — нет пролога, окна
// (титульный лист главы), листа, ролевого окна, показа «Как играть» и строки обучения у места. Не дождалась за первые
// месяцы партии — не показывается вовсе (hint сам сверяет дату).
const QUIET_MS = 3000, TICK_MS = 500, GIVE_UP_MS = 10 * 60 * 1000;
export const busyScreen = () => document.body.classList.contains('has-prologue') || !!S.winOpen || !!S.sheet || !!S.rpOpen || !!document.querySelector('.tut, .coach');
let waitTimer = 0;
export function startHints() {
  clearInterval(waitTimer);
  const t0 = Date.now(); let quietAt = 0;
  waitTimer = setInterval(() => {
    const now = Date.now();
    if (load().off || load().start || now - t0 > GIVE_UP_MS) { clearInterval(waitTimer); waitTimer = 0; return; }
    if (busyScreen()) { quietAt = 0; return; }
    if (!quietAt) quietAt = now;
    if (now - quietAt < QUIET_MS || sinceBreak() < CALM_MS) return; // и не следом за вестью, окном или строкой обучения (24 §2.2)
    clearInterval(waitTimer); waitTimer = 0;
    hint('start');
  }, TICK_MS);
}
