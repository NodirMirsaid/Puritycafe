// Первая строка и «Подробнее» (24 «Тише события» §3.1): на экране до касания — одна мысль, остальное в одно касание.
// Ничего не удаляется: остаток текста, источник, пометки надёжности и пояснения лежат под кнопкой «Подробнее ▾».
// Модуль без зависимостей: им пользуются и окна игры, и ролевой слой (стенд rp.html), и проверки.

/** Слова так же, как их считает проверка темпа (check-pace.js --words): буквы и числа, дефис внутри слова. */
export const words = (t) => (String(t || '').match(/[\p{L}\p{N}][\p{L}\p{N}’'\-]*/gu) || []).length;

// Сокращения, после которых точка не кончает предложение: «878 г. Альфред…», «гл. 30», «s. a. 867».
const ABBR = /(?:^|[\s(«"])(?:г|гг|в|вв|св|ок|т|д|н|э|гл|см|им|ср|a|s)\.$/i;
/** Текст по предложениям (с их пробелами убранными). */
export function sentences(text) {
  const raw = String(text || '').trim().split(/(?<=[.!?…][»")]?)\s+(?=[«"„(A-ZА-ЯЁ{—–0-9])/u);
  const out = [];
  for (const s of raw) { if (out.length && ABBR.test(out[out.length - 1])) out[out.length - 1] += ' ' + s; else if (s) out.push(s); }
  return out;
}

/**
 * Первая строка: целые предложения с начала, пока слов не больше max. Первое предложение берётся всегда —
 * если оно длиннее max, это дело вычитки текста (проверка бюджета его покажет), а не обрезки на полуслове.
 */
export function splitLead(text, max = 20) {
  const ss = sentences(text);
  if (!ss.length) return { lead: '', rest: '' };
  let n = 1, w = words(ss[0]);
  while (n < ss.length && w + words(ss[n]) <= max) { w += words(ss[n]); n++; }
  return { lead: ss.slice(0, n).join(' '), rest: ss.slice(n).join(' ') };
}

const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

/** Разметка сворачиваемого блока: кнопка «Подробнее ▾» (касание ≥ 44 px) и скрытое тело. inner — готовая разметка. */
const OPEN = new Set(); // блоки с id помнят, что их раскрыли: лист перерисовывается после каждого переключателя
export function moreHtml(inner, { label = 'Подробнее', cls = '', open = false, id = '' } = {}) {
  if (!inner) return '';
  if (id && OPEN.has(id)) open = true;
  return `<div class="mk-more ${cls}${open ? ' is-open' : ''}"${id ? ` data-more-id="${esc(id)}"` : ''}><button type="button" class="mk-more__btn" data-more aria-expanded="${open}"><span>${esc(label)}</span><i class="mk-more__chev" aria-hidden="true">▾</i></button><div class="mk-more__body"${open ? '' : ' hidden'}>${inner}</div></div>`;
}
/** То же узлом: children — узлы или строки. */
export function moreNode(children, opt = {}) {
  const list = (Array.isArray(children) ? children : [children]).filter((x) => x != null && x !== '');
  if (!list.length) return null;
  const t = document.createElement('template');
  t.innerHTML = moreHtml('<i></i>', opt);
  const el = t.content.firstElementChild, body = el.querySelector('.mk-more__body');
  body.replaceChildren(...list);
  return el;
}
/** Абзац: первая строка на виду, остаток — под «Подробнее». Короткий текст остаётся как есть. */
export function leadHtml(text, { max = 20, cls = 'note', label } = {}) {
  const { lead, rest } = splitLead(text, max);
  return `<p class="${cls}">${esc(lead)}</p>` + (rest ? moreHtml(`<p class="${cls}">${esc(rest)}</p>`, { label }) : '');
}

// Одно делегированное касание на всю страницу: блок раскрывается и сворачивается, окно под ним не закрывается.
if (typeof document !== 'undefined' && !document.__mkMore) {
  document.__mkMore = true;
  document.addEventListener('click', (e) => {
    const b = e.target.closest && e.target.closest('[data-more]');
    if (!b) return;
    e.preventDefault(); e.stopPropagation();
    const box = b.closest('.mk-more'), body = box && box.querySelector(':scope > .mk-more__body');
    if (!body) return;
    const open = body.hidden;
    body.hidden = !open; box.classList.toggle('is-open', open); b.setAttribute('aria-expanded', String(open));
    if (box.dataset.moreId) { if (open) OPEN.add(box.dataset.moreId); else OPEN.delete(box.dataset.moreId); }
    // у Вести «Подробнее» раскрывает и голоса нрава на ответах: страница узнаёт об этом по своему классу
    const host = box.closest('[data-more-host]'); if (host) host.classList.toggle('is-detailed', open);
    if (open) body.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  }, true);
}
