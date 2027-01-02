/* Medieval Kingdoms — манускриптные компоненты «Живой летописи» как ES-модуль без сборки.
 *
 *   <link rel="stylesheet" href="…/design-system/tokens.css">
 *   <link rel="stylesheet" href="…/design-system/components/bundle.css">
 *   <script type="module">
 *     import * as mk from '…/design-system/components/mk.js';
 *     document.body.append(mk.eventCard({ … }));
 *   </script>
 *
 * Модуль только строит DOM: классы и вид — в bundle.css, буквицы — components/initial.js
 * (подгружается сам), гравюры и виньетки — assets/Engravings. Пути к ассетам считаются от
 * адреса модуля (import.meta.url), поэтому страница может лежать где угодно.
 * Текст вставляется через textContent — HTML из данных не исполняется.
 * Документация и примеры: README дизайн-системы, раздел «Как подключать в игре (docs/play)».
 */

const HERE = new URL('.', import.meta.url);
export const assets = {
  engravings: new URL('../assets/Engravings/', HERE).href,
  ornaments: new URL('../assets/Ornaments/', HERE).href,
  initials: new URL('../assets/Initials/', HERE).href,
};

// ───────── буквицы ─────────
let initialsReady = null;
/** Загружает components/initial.js один раз и возвращает window.MKInitials. */
export function initials() {
  if (!initialsReady) {
    window.MKInitials = Object.assign(window.MKInitials || {}, { base: assets.initials, manual: true });
    initialsReady = import(new URL('./initial.js', HERE).href).then(() => window.MKInitials);
  }
  return initialsReady;
}
/** Размечает все .mk-illum внутри root: буквица, капитель, разметка для диктора. */
export async function illuminate(root = document) {
  const api = await initials();
  api.render(root);
  return root;
}
/** Стиль буквицы по культуре и году (README, «Выбор стиля»). */
export async function styleFor(culture, year) {
  return (await initials()).styleFor(culture, year);
}

// ───────── мелкие помощники ─────────
/** h('div', {class: 'x', 'aria-label': '…'}, child, 'text') */
export function h(tag, attrs = {}, ...kids) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs || {})) {
    if (v == null || v === false) continue;
    if (k === 'style' && typeof v === 'object') Object.assign(el.style, v);
    else if (k.startsWith('on') && typeof v === 'function') el.addEventListener(k.slice(2), v);
    else if (k === 'text') el.textContent = v;
    else el.setAttribute(k, v === true ? '' : v);
  }
  for (const c of kids.flat()) if (c != null && c !== false) el.append(c instanceof Node ? c : document.createTextNode(String(c)));
  return el;
}
const icon = (name, extra = '') => h('i', { class: `mk-i mk-i--${name}${extra ? ' ' + extra : ''}`, 'aria-hidden': 'true' });
const ROMAN = ['I', 'II', 'III', 'IV', 'V', 'VI'];
const FRAME_OF = { insular: 'insular', wessex: 'wessex', norse: 'norse', romanesque: 'wessex', byzantine: 'byzantine' };
/** Рама по стилю и году: винчестерский аканф (X–XI вв.) до 950 г. — анахронизм (README, «Уэссекс · Винчестер»),
 *  поэтому англосаксонские листы IX в. получают островную раму, как и их буквицы (initial.js, STAND_IN). */
const frameFor = (d, st, fallback) => d.frame || (st === 'wessex' && d.year && d.year < 950 ? 'insular' : FRAME_OF[st]) || fallback;

/** Иллюминированный абзац: <p class="mk-illum">; буквицу рисует illuminate(). */
export function illum(text, { style, culture, year, lines, variant, cls = '', animate } = {}) {
  return h('p', { class: `mk-illum ${cls}`.trim(), 'data-style': style, 'data-culture': culture, 'data-year': year, 'data-lines': lines,
    'data-variant': variant, 'data-animate': animate === false ? 'off' : null }, text);
}

/** Гравюра: id листа из assets/Engravings (без .svg) или полный src. settle — проявление «чернила оседают». */
export function plate(id, { alt = '', format = 'plate', settle = false, wash = true, caption, kicker, cls = '' } = {}) {
  const src = /[/.]/.test(id) ? id : assets.engravings + id + '.svg';
  const fig = h('figure', { class: `mk-engraving mk-engraving--${format} ${cls}`.trim() });
  if (settle && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
    fig.classList.add('is-settling'); fig.setAttribute('role', 'img'); fig.setAttribute('aria-label', alt);
    for (const l of ['l0', 'l1', 'l2', 'l3']) fig.append(h('img', { class: `mk-engraving__${l}`, src: `${src}#${l}`, alt: '', decoding: 'async' }));
  } else {
    fig.append(h('img', { src, alt, decoding: 'async' }));
  }
  if (wash) fig.append(h('img', { class: 'mk-engraving__wash', src: `${src}#wash`, alt: '', decoding: 'async' }));
  if (caption || kicker) fig.append(h('figcaption', { class: 'mk-engraving__caption' }, kicker ? h('span', { class: 'mk-engraving__kicker' }, kicker) : null, caption ? h('h3', {}, caption) : null));
  return fig;
}

/** Восковая печать с буквой, цифрой или значком: seal('II'), seal({icon: 'seal'}, {color: 'green'}). */
export function seal(content, { color = 'red', size = '' } = {}) {
  const el = h('span', { class: `mk-seal${color !== 'red' ? ' mk-seal--' + color : ''}${size ? ' mk-seal--' + size : ''}`, 'aria-hidden': 'true' });
  if (content && typeof content === 'object' && content.icon) el.append(icon(content.icon)); else if (content != null) el.textContent = content;
  return el;
}
export const ribbon = (text, { vellum = false, tag = 'span' } = {}) => h(tag, { class: `mk-ribbon${vellum ? ' mk-ribbon--vellum' : ''}` }, text);
export const cartouche = (title, sub) => h('span', { class: `mk-cartouche${sub ? ' mk-cartouche--stack' : ''}` }, title, sub ? h('small', {}, sub) : null);
export const rule = (kind = 'knot') => h('div', { class: `mk-rule${kind !== 'knot' ? ' mk-rule--' + kind : ''}`, role: 'separator', 'aria-hidden': 'true' });
export const rubric = (text, { tag = 'h3', alt = false } = {}) => h(tag, { class: `mk-rubric${alt ? ' mk-rubric--alt' : ''}` }, text);
export const manicule = () => h('span', { class: 'mk-manicule', 'aria-hidden': 'true' });

/** Ряд последствий: [{icon: 'prestige', value: '+50', good: true}, {icon: 'gold', value: '−40', good: false}, {chance: 'успех ≈ 55 %'}] */
export function consequences(list = []) {
  const row = h('span', { class: 'mk-consequences' });
  for (const c of list) {
    if (c.chance) { row.append(h('span', { class: 'mk-chance' }, c.chance)); continue; }
    row.append(h('span', { class: c.good ? 'mk-good' : 'mk-bad', 'aria-label': `${c.good ? 'выгода' : 'потеря'}: ${c.label || ''} ${c.value}`.trim() },
      c.icon ? icon(c.icon) : null, c.text ? c.text + ' ' : '', c.value));
  }
  return row;
}

/** Вариант-«запечатанная грамота»: {label, effects, chance, disabled, reason}. */
export function option(o, i = 0, onChoose) {
  const btn = h('button', { class: 'mk-option mk-option--sealed', type: 'button', disabled: !!o.disabled, 'data-id': o.id },
    seal(o.mark || ROMAN[i] || String(i + 1), { color: o.seal || 'red' }),
    h('span', { class: 'mk-option__body' },
      h('span', { class: 'mk-option__label' }, o.label),
      o.effects || o.chance ? consequences([...(o.effects || []), ...(o.chance ? [{ chance: o.chance }] : [])]) : null,
      o.disabled && o.reason ? h('span', { class: 'mk-option__reason' }, icon('lock', 'mk-i--16'), o.reason) : null));
  if (onChoose && !o.disabled) btn.addEventListener('click', () => onChoose(o, i));
  return btn;
}

/**
 * Весть-лист (EventCard): плита + рубрика + буквица + печать «Летопись» + варианты-печати.
 * eventCard({ plate: 'pl-867-04-york' | {id, alt}, kicker, title, text, style | culture, year, lines,
 *             note: 'Англосаксонская хроника, 868 · класс A', options: [...], onChoose(option, i), frame: 'wessex', urgent, open })
 * Бюджет орнамента: плита 2 + рама Р2 2 + буквица 3 1 + печати 1 = 6.
 */
export function eventCard(d) {
  const st = d.style || 'wessex';
  const art = d.plate ? (typeof d.plate === 'string' ? { id: d.plate } : d.plate) : null;
  const card = h('article', { class: `mk-event mk-event--folio mk-vellum mk-frame mk-frame--r2-${frameFor(d, st, 'wessex')}${d.urgent ? ' is-urgent' : ''}${d.open ? ' is-opening' : ''}`,
    'aria-label': `Весть. ${d.title}` },
    art ? plate(art.id, { alt: art.alt || d.title, settle: !!art.settle, cls: 'mk-event__engr' }) : null,
    h('header', { class: 'mk-event__head' },
      d.kicker ? h('span', { class: 'mk-event__kicker' }, d.kicker) : null,
      h('h2', { class: 'mk-event__title' }, d.title), rule('knot')),
    illum(d.text, { style: d.style, culture: d.culture, year: d.year, lines: d.lines || 3, cls: 'mk-event__text' }),
    d.note ? h('p', { class: 'mk-event__note' }, h('span', { class: 'mk-chronicle-seal', 'aria-label': 'Печать Летописи' }, icon('seal'), h('b', { 'aria-hidden': 'true' }, 'Л')), h('span', {}, d.note)) : null,
    h('div', { class: 'mk-event__options', role: 'group', 'aria-label': 'Решение' }, (d.options || []).map((o, i) => option(o, i, d.onChoose))));
  illuminate(card);
  return card;
}

/**
 * Диалог с персонажем (DialogPage): медальон-портрет, имя на ленте, речь с буквицей культуры говорящего.
 * dialogPage({ speaker: {name, role, mono, img, realm: 'wessex'}, style | culture, year, text: ['…', '…'], aside, replies, onChoose, frame })
 * Бюджет: Р2 2 + буквица 3 1 + лента 1 + печати 1 = 5.
 */
export function dialogPage(d) {
  const sp = d.speaker || {};
  const st = d.style || 'wessex';
  const med = h('div', { class: 'mk-dialog__medallion', style: sp.realm ? `--_culture: var(--realm-${sp.realm})` : null },
    sp.img ? h('img', { src: sp.img, alt: '' }) : h('span', { class: 'mk-dialog__mono', 'aria-hidden': 'true' }, sp.mono || (sp.name || '?')[0]),
    h('span', { class: 'mk-dialog__pearls', 'aria-hidden': 'true' }));
  const texts = [].concat(d.text || []);
  const page = h('section', { class: `mk-dialog mk-vellum mk-frame mk-frame--r2-${frameFor(d, st, 'wessex')}`, 'aria-label': `Говорит ${sp.name}` },
    h('header', { class: 'mk-dialog__speaker' }, med, ribbon(sp.name || ''), sp.role ? h('span', { class: 'mk-dialog__role' }, sp.role) : null),
    texts.map((t, i) => i === 0 ? illum(t, { style: d.style, culture: d.culture, year: d.year, lines: 3, cls: 'mk-dialog__text' }) : h('p', { class: 'mk-dialog__text' }, t)),
    d.aside ? h('p', { class: 'mk-dialog__aside' }, manicule(), d.aside) : null,
    d.replies ? h('div', { class: 'mk-dialog__replies', role: 'group', 'aria-label': 'Ответ' }, d.replies.map((o, i) => option(o, i, d.onChoose))) : null);
  illuminate(page);
  return page;
}

/**
 * Летопись: глава и записи с малыми буквицами (2 строки), даты рубрикой.
 * chronicle({ chapter: {title, sub, vignette: 'tail-quill'}, entries: [{date, sub, text, style, source}] })
 * Бюджет: Р1 1 + концовка 1 + записи 0 (повторяющиеся строки считаются один раз).
 */
export function chronicle(d) {
  const root = h('section', { class: 'mk-chronicle mk-vellum mk-vellum--ruled mk-frame mk-frame--r1', 'aria-label': 'Летопись' });
  if (d.chapter) root.append(h('header', { class: 'mk-chronicle__chapter' }, h('h3', {}, d.chapter.title), d.chapter.sub ? h('span', {}, d.chapter.sub) : null, rule('leaf')));
  for (const e of d.entries || []) {
    root.append(h('article', { class: 'mk-chronicle__entry' },
      h('time', { class: 'mk-chronicle__date', datetime: e.datetime }, e.date, e.sub ? h('small', {}, e.sub) : null),
      illum(e.text, { style: e.style, culture: e.culture, year: e.year, lines: e.lines || 2, animate: false }),
      e.source ? h('div', { class: 'mk-source' }, e.source) : null));
  }
  if (d.chapter && d.chapter.vignette !== false) root.append(plate(d.chapter.vignette || 'tail-quill', { format: 'tail', wash: true }));
  illuminate(root);
  return root;
}

/**
 * Великий момент во фронтисписе: тяжёлая рама Р3 по стилю, золотое заглавие, буквица 4 строк
 * (или плита вместо буквицы: plate) и действия.
 * momentFrame({ kicker, title, date, text, style, frame: 'insular', plate, cast: [Node], ribbon, actions: [{label, primary, onClick}] })
 * Бюджет: Р3 4 + буквица 4 2 = 6, либо Р3 4 + плита 2 (текст — без буквицы).
 */
export function momentFrame(d) {
  const st = d.style || 'insular';
  const root = h('section', { class: `mk-moment mk-moment--folio mk-binding mk-frame mk-frame--r3-${frameFor(d, st, 'insular')}`, 'aria-label': d.title },
    d.kicker ? h('span', { class: 'mk-moment__kicker' }, d.kicker) : null,
    h('h2', { class: 'mk-moment__title mk-gilt' }, d.title),
    d.date ? h('span', { class: 'mk-moment__date' }, d.date) : null,
    d.cast ? h('div', { class: 'mk-moment__cast' }, d.cast) : null,
    d.ribbon ? ribbon(d.ribbon) : null,
    d.plate ? plate(typeof d.plate === 'string' ? d.plate : d.plate.id, { alt: d.plate.alt || d.title, cls: 'mk-moment__plate' }) : null,
    d.text ? (d.plate ? h('p', { class: 'mk-moment__text' }, d.text) : illum(d.text, { style: d.style, culture: d.culture, year: d.year, lines: 4 })) : null,
    d.actions ? h('div', { class: 'mk-moment__actions' }, d.actions.map(a => h('button', { class: `mk-btn mk-btn--block ${a.primary ? 'mk-btn--primary' : 'mk-btn--gilded'}`, type: 'button', onclick: a.onClick }, a.label))) : null);
  illuminate(root);
  return root;
}

/**
 * Стартовый экран-фронтиспис: гравюра 9 : 19,5 во весь экран, название на ленте, текст и одна кнопка.
 * frontispiece({ id: 'frontispiece-867', title: 'Уэссекс · 867', text, action: {label, onClick}, settle: true })
 */
export function frontispiece(d) {
  const fig = plate(d.id || 'frontispiece-867', { format: 'frontis', alt: d.alt || d.title, settle: d.settle !== false });
  fig.append(h('div', { class: 'mk-engraving__banner' }, d.title));
  const root = h('section', { class: 'mk-frontis', 'aria-label': d.title }, fig,
    h('div', { class: 'mk-frontis__foot' },
      d.text ? h('p', { class: 'mk-frontis__text' }, d.text) : null,
      d.action ? h('button', { class: 'mk-btn mk-btn--primary mk-btn--block', type: 'button', onclick: d.action.onClick }, d.action.label) : null));
  return root;
}
