// Обучение войне в первые минуты (19 §9): подсказки не блокируют игру, каждую можно пропустить, «Я знаю войну» —
// больше не показывать. Хранится в localStorage; на мир не влияет.
import { S, esc } from '../app.js';

const KEY = 'mk.play.war.hints.v1';
let seen = null;
const load = () => { if (seen) return seen; try { seen = JSON.parse(localStorage.getItem(KEY) || '{}'); } catch (e) { seen = {}; } return seen; };
const save = () => { try { localStorage.setItem(KEY, JSON.stringify(seen)); } catch (e) { /* приватный режим */ } };
const early = () => !!(S.war && S.war.fx) || /^867-0[1-3]/.test((S.st && S.st.date) || '');

const TEXT = {
  start: (w) => `Вы — ${w.me ? w.me.name : 'король'}. Синий щит с золотой каймой и венцом — вы и ваш двор.${w.heir && w.heir.army && w.me && w.heir.army === w.me.army ? ' ' + w.heir.name + ', ваш наследник, при вас.' : ''} Кнопка «Я» в ленте вернёт к вам.`,
  foe: (w, a) => `${a && a.label ? a.label : 'Враг'}: ${a && a.host ? 'Великое войско. О его станах знали все королевства.' : 'вымпел с ласточкиным хвостом — враг.'} Коснитесь стяга — что о нём известно.`,
  select: () => 'Коснитесь графства — путь с днями. Потом «Выступить». Или просто потяните щит к графству.',
  roster: () => 'Каждая карта — люди одного шира или дружины. Разные люди сражаются по-разному. Знать даёт свои приёмы.',
  tale: () => 'Сыграйте «Сказание: Винчестер, 860» в листе «Войско» — первый урок боя, на ваш мир не влияет.',
};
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
  el.hidden = false;
  clearTimeout(show.t); show.t = setTimeout(() => { el.hidden = true; }, 14000);
}
export function startHints() { setTimeout(() => hint('start'), 900); }
