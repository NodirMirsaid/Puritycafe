// Расстановка перед боем (спецификация 22, §13.3): строй врага открыт, его Запас — только числом; свои карты — строками
// по 48 px в трёх Колоннах и в Запасе. Карту можно перетащить или коснуться её, а затем места. Прогноз («Надо» по
// Колоннам, шанс, отказ с причиной) страница спрашивает у ведущего (deploy_preview) после каждой перестановки и сама
// ничего не решает: годится ли строй, знает только ведущий.
//
// Строй игрока (23 §4, ключи deploy.mine, formations, adviser): стол открывается строем игрока; Готовый строй — одной
// кнопкой, на ней имя и шанс от ведущего; «Как советует воевода» ставит его строй; «Запомнить строй» уходит вместе с
// «В бой». Раскладку каждого строя (cols, reserve) присылает ведущий: страница карт по правилам не раскладывает. Нет этих
// ключей (прежний ведущий) — расстановка прежняя: строй воеводы, «Переставить карты» и «В бой».
//
// Какой Готовый строй стоит, говорит имя, а не раскладка: два строя могут положить карты одинаково. lay.form — имя от ведущего
// (deploy.mine.formation) или строй, которого коснулся игрок; карта переложена рукой — имени нет.
import { icon, suitIcon } from './icons.js';
import { esc, num, artStyle, stackCard, backCard } from './cards.js';

/** Все свои отряды боя по id (из Колонн и из Запаса). */
export function myUnits(b) {
  const m = new Map();
  for (const c of b.cols || []) for (const u of c.units || []) if (u.side === b.me) m.set(u.id, u);
  for (const u of b.reserve || []) m.set(u.id, u);
  return m;
}
/** Раскладка, с которой открывается экран: как сейчас стоит у ведущего. */
export function layoutOf(b) {
  return { cols: (b.cols || []).map((c) => (c.units || []).filter((u) => u.side === b.me).map((u) => u.id)), reserve: (b.reserve || []).map((u) => u.id), form: (b.deploy && b.deploy.mine && b.deploy.mine.formation) || null };
}
export const sameLayout = (a, c) => JSON.stringify([a.cols.map((x) => x.slice().sort()), a.reserve.slice().sort()]) === JSON.stringify([c.cols.map((x) => x.slice().sort()), c.reserve.slice().sort()]);
/** Где карта стоит сейчас: номер Колонны, 'res' или null. */
export function placeOf(lay, id) {
  if (lay.reserve.includes(id)) return 'res';
  const i = lay.cols.findIndex((c) => c.includes(id));
  return i < 0 ? null : i;
}
/** Переложить карту: to — номер Колонны или 'res'. Это только место карты на экране; годится ли строй — скажет ведущий. */
export function moveCard(lay, id, to) {
  const out = { cols: lay.cols.map((c) => c.filter((x) => x !== id)), reserve: lay.reserve.filter((x) => x !== id) };
  if (to === 'res') out.reserve.push(id); else out.cols[to].push(id);
  return out;
}

// ── Строй игрока: что прислал ведущий ─────────────────────────────────────────────────
/** Ведущий знает строй игрока: есть deploy.mine. */
export const hasArray = (b) => !!(b.deploy && b.deploy.mine);
export const mineOf = (b) => (b.deploy && b.deploy.mine) || layoutOf(b);
export const adviserOf = (b) => (b.deploy && (b.deploy.adviser || b.deploy.auto)) || null;
export const formsOf = (b) => (b.deploy && b.deploy.formations) || [];
/** Готовый строй, который стоит на экране, — по имени; null — строй ручной или воеводы. */
export const formOf = (b, lay) => (lay.form && formsOf(b).find((f) => f.id === lay.form && f.ok !== false)) || null;
/** Имя строя у раскладки, которую собрали рукой: вернулась к той, что у ведущего, — его имя, иначе никакого. */
export const nameOf = (b, lay) => (sameLayout(lay, layoutOf(b)) ? layoutOf(b).form : null);
/** Можно ли запомнить строй: признак ведущего у расстановки или у карт; союзные карты он не трогает сам. */
export const canRemember = (b) => !!(b.deploy && b.deploy.canRemember) || [...myUnits(b).values()].some((u) => u.canRemember);

/** Тот же бой со своими картами по новому строю: «Надо», разбор и шанс — из прогноза; Мощь Колонн — только если он её прислал. */
export function draftOf(b, lay, pv, miss) {
  const units = myUnits(b), ok = pv && pv.ok && pv.cols;
  return { ...b, chanceTextRu: ok ? pv.chanceTextRu : '', cols: b.cols.map((c, i) => {
    const p = ok ? pv.cols[i] : null, pw = (c.power || []).slice();
    pw[b.me] = pv && pv.colsPower && pv.colsPower[i] != null ? pv.colsPower[i] : null;
    // главную карту нового строя назовёт ведущий, когда строй примут: до того на лице — первая из карт Колонны
    return { ...c, ...(p ? { need: p.need, parts: p.parts, sign: p.sign, signRu: p.signRu, signWhyRu: p.signWhyRu, arrows: p.arrows || [] } : { need: miss || pv ? '?' : c.need, arrows: [] }), draft: true, power: pw,
      main: (c.main || []).filter((m) => m.side !== b.me), units: [...(c.units || []).filter((u) => u.side !== b.me), ...(lay.cols[i] || []).map((id) => units.get(id)).filter(Boolean).map((u) => (u.main ? { ...u, main: false } : u))] };
  }) };
}
/** Ряд строёв под столом: Готовые строи с шансом, «Как советует воевода», «Запомнить строй», «О строях». */
export function arrayPanel(b, lay, { remember = false, canEdit = true, cap = true } = {}) {
  const forms = formsOf(b), ad = b.deploy.adviser, mine = mineOf(b), cur = formOf(b, lay);
  const chip = (act, id, name, n, on, off, cls = '') => `<button class="ln-form${on ? ' is-on' : ''}${off ? ' is-off' : ''}${cls}" data-ln="${act}"${id ? ` data-id="${esc(id)}"` : ''} aria-pressed="${!!on}" aria-label="${esc(name)}${on ? ', выбран' : ''}${n == null ? '' : ', поле за нами: ' + esc(n) + ' из 100'}${off ? '. ' + esc(off) : ''}"><span>${esc(name)}</span><b>${on ? icon('ok', { size: 12 }) + 'выбран' : off ? icon('bad', { size: 14 }) : n == null ? '' : esc(n)}</b></button>`;
  // «Как было» — только когда свой строй ручной (его кнопки в ряду нет и ни одна его не повторяет) и на столе уже не он
  const was = !mine.formation && !forms.some((f) => f.ok !== false && f.cols && sameLayout(f, mine)) && !sameLayout(mine, lay) ? chip('d-was', '', 'Как было', b.chance, false, '') : '';
  // подпись чисел над рядом — слова ведущего о поле («Удержим поле в N…» → «Удержим поле, из 100»)
  const field = (/^\p{L}+ поле/u.exec(b.chanceTextRu || '') || ['Поле за нами'])[0];
  const row = canEdit && b.cols.length > 1 && (forms.length || was) ? `${cap ? `<p class="ln-forms__cap">${esc(field)}, из 100</p>` : ''}<div class="ln-forms" role="group" aria-label="Готовые строи">${was}${forms.map((f) => chip('d-form', f.id, f.nameRu, f.chance, cur === f, f.ok === false ? f.whyNotRu || 'Сейчас не поставить' : '')).join('')}</div>` : '';
  const on = !!ad && sameLayout(ad, lay);
  const adv = canEdit && ad ? `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--side ln-btn--adviser${on ? ' is-on' : ''}" data-ln="d-auto" aria-pressed="${on}"${ad.textRu ? ` aria-label="Как советует воевода. ${esc(ad.textRu)}"` : ''}>${icon(on ? 'ok' : 'commander', { size: 16 })}<span>Как советует воевода${on || ad.chance == null ? '' : ` <b>${esc(ad.chance)}</b>`}</span></button>` : '';
  const keep = canEdit && canRemember(b) ? `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--side ln-btn--keep" data-ln="d-keep" role="checkbox" aria-checked="${remember}"><i class="ln-box${remember ? ' is-on' : ''}" aria-hidden="true">${remember ? icon('ok', { size: 14 }) : ''}</i><span>Запомнить строй</span></button>` : '';
  const about = forms.length ? `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--about" data-ln="d-about" aria-label="О строях: откуда слова и что видно о враге">${icon('help', { size: 20 })}</button>` : '';
  return row || adv || keep ? `<section class="ln-array">${row}${adv || keep || about ? `<div class="ln-foot__row">${adv}${keep}${about}</div>` : ''}</section>` : '';
}
/** Строки ведущего о строе, которым стол открылся: что поправлено, по чьему войску, слабое место. Игрок сменил строй — они уже не о нём. */
export const standNotes = (b, lay) => { const m = mineOf(b); return lay && !sameLayout(m, lay) ? [] : [m.fixedRu, m.leadArmyRu, (b.deploy || {}).worstRu].filter(Boolean); };
/** Лист «О строях»: слабое место, по чьему строю стоим, у каждого строя — откуда слова и почему сейчас нельзя. Всё — строки ведущего. */
export function arraySheet(b, lay) {
  const lines = standNotes(b, lay);
  return `<div class="ln-sheet__in" role="dialog" aria-label="О строях">
    <header class="ln-sheet__head"><div><b>О строях</b><small>Число на кнопке — поле за нами, из 100</small></div><button class="ln-x" data-ln="sheet-close" aria-label="Закрыть">${icon('bad', { size: 16 })}</button></header>
    ${lines.length ? `<ul class="ln-notes">${lines.map((t) => `<li>${icon('place', { size: 14 })}<span>${esc(t)}</span></li>`).join('')}</ul>` : ''}
    <ul class="ln-notes ln-notes--forms">${formsOf(b).map((f) => `<li>${icon(f.ok === false ? 'bad' : 'steady', { size: 14 })}<span><b>${esc(f.nameRu)}.</b> ${esc([f.ok === false ? f.whyNotRu : f.warnRu, f.sourceRu].filter(Boolean).map((t) => String(t).replace(/[.\s]+$/, '') + '.').join(' '))}</span></li>`).join('')}</ul>
  </div>`;
}

const row = (u, sel, canEdit) => `<button class="ln-drow${sel ? ' is-sel' : ''}${canEdit ? ' is-drag' : ''}" data-ln="d-card" data-id="${esc(u.id)}" aria-pressed="${sel}" aria-label="${esc(u.nameRu)}${u.ally ? ', союзник' : ''}, ${esc(u.suitRu)}, Мощь ${num(u.power)}${u.leader ? '. Ведёт ' + esc(u.leader.nameRu) : ''}">
  <span class="ln-drow__suit">${suitIcon(u.suit, 18, u.suitRu)}</span><span class="ln-drow__name">${esc(u.nameRu)}${u.ally ? `<em>${icon('numbers', { size: 12 })}союзник</em>` : ''}</span><b>${num(u.power)}</b></button>`;

/**
 * lay — { cols, reserve, sel }; pv — последний ответ deploy_preview (или null: строй тот, что стоит у ведущего);
 * pvMiss — ведущий прогноза не прислал; busy — ждём ответа; hint — строка стола (отказ ведущего), bad — она об ошибке.
 */
export function deployView(b, lay, { pv = null, pvMiss = false, busy = false, isAuto = true, canEdit = true, hint = '', bad = false, remember = false } = {}) {
  const arr = hasArray(b), mine = mineOf(b);
  const units = myUnits(b), foe = 1 - b.me, foeSide = b.sides[foe];
  const pvOk = pv && pv.ok && pv.cols;
  const need = (i) => (pvOk && pv.cols[i] ? pv.cols[i].need : pvMiss ? null : b.cols[i].need);
  const sel = lay.sel != null;
  const lanes = b.cols.map((c, i) => {
    const t = (b.tiles || [])[i] || {};
    const n = need(i);
    const ids = lay.cols[i] || [];
    const slot = !canEdit ? (ids.length ? '' : '<span class="ln-dslot">пусто</span>')
      : sel ? `<button class="ln-dput" data-ln="d-put" data-to="${i}" aria-label="Поставить в Колонну: ${esc(c.nameRu)}">${icon('fresh', { size: 14 })}сюда</button>`
      : `<span class="ln-dslot" aria-hidden="true">${icon('fresh', { size: 14 })}место для карты</span>`;
    return `<div class="ln-dlane" data-col="${i}">
      <div class="ln-dlane__foe">${stackCard(b, c, foe)}</div>
      <button class="ln-need ln-need--flat" data-ln="need" data-col="${i}" aria-label="${esc(c.nameRu)}. ${n == null ? 'Прогноза нет' : 'Надо ' + n + ' или больше'}. Показать разбор"><span class="ln-need__txt"><small>Надо</small><span class="ln-need__num"><b>${n == null ? '?' : esc(n) + '+'}</b></span></span></button>
      <div class="ln-tile"${artStyle(t.art)}><b>${esc(t.nameRu || '')}${t.work ? ' · ' + esc(t.work.nameRu) : ''}</b>${t.place ? `<small>${icon('place', { size: 12 })}обороне +${esc(t.place)}</small>` : ''}</div>
      <div class="ln-dcol${sel ? ' is-target' : ''}" data-drop="${i}">
        <span class="ln-dcol__name">${esc(c.nameRu)}</span>
        <span class="ln-dcol__tile">${esc(t.nameRu || '')}${t.work ? ' · ' + esc(t.work.nameRu) : ''}${t.place ? ` ${icon('place', { size: 12, title: 'обороне' })}+${esc(t.place)}` : ''}</span>
        ${ids.map((id) => (units.get(id) ? row(units.get(id), lay.sel === id, canEdit) : '')).join('')}
        ${slot}
      </div>
    </div>`;
  }).join('');
  const res = lay.reserve.map((id) => (units.get(id) ? row(units.get(id), lay.sel === id, canEdit) : '')).join('');
  const off = (pv && !pv.ok) || pvMiss;
  const chance = busy ? 'Воевода считает…' : off ? '' : esc((pvOk ? pv.chanceTextRu : b.chanceTextRu) || '');
  const line = hint ? esc(hint)
    : pv && !pv.ok ? esc(pv.whyNotRu || 'Ведущий такой строй не принял')
    : pvMiss ? 'Ведущий не прислал прогноз для этого строя'
    : !canEdit ? ''
    : sel ? 'Куда поставить? Коснитесь Колонны или Запаса.'
    : 'Перетащите карту или коснитесь её, затем Колонны.';
  const isBad = bad || (!hint && off);
  const notes = arr ? standNotes(b, lay) : (b.deploy && b.deploy.limitsRu) || [];
  return `<section class="ln-deploy">
    <div class="ln-dfoe"><b>${esc(foeSide.nameRu)}</b><span>строй открыт</span><span class="ln-dfoe__res">Запас врага ${backCard('Скрытая карта Запаса')} ${esc(foeSide.reserveCount || 0)}</span></div>
    <div class="ln-dlanes">${lanes}</div>
    <div class="ln-dres${sel ? ' is-target' : ''}" data-drop="res"><span class="ln-dres__name">${icon('reserve', { size: 14 })}Запас</span><div class="ln-dres__list">${res || (sel ? '' : `<span class="ln-dslot ln-dslot--res" aria-hidden="true">${canEdit ? 'место для карты' : 'пусто'}</span>`)}</div>
      ${sel && canEdit ? `<button class="ln-dput" data-ln="d-put" data-to="res" aria-label="Убрать в Запас">${icon('fresh', { size: 14 })}в Запас</button>` : ''}</div>
    <p class="ln-dchance" aria-live="polite">${chance}</p>
    <p class="ln-hint${isBad ? ' is-bad' : ''}" aria-live="polite">${isBad ? icon('panic', { size: 14 }) : ''}${line}</p>
    ${notes.length ? `<p class="ln-dlimits">${notes.map(esc).join(' · ')}</p>` : ''}
  </section>
  <footer class="ln-foot">
    <div class="ln-foot__row">
      ${arr ? `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--side" data-ln="d-back">Готовые строи</button>${sameLayout(mine, lay) ? '' : '<button class="mk-btn mk-btn--secondary ln-btn ln-btn--side" data-ln="d-was">Как было</button>'}${canRemember(b) ? `<button class="mk-btn mk-btn--secondary ln-btn ln-btn--side ln-btn--keep ln-btn--tall" data-ln="d-keep" role="checkbox" aria-checked="${remember}" aria-label="Запомнить строй"><i class="ln-box${remember ? ' is-on' : ''}" aria-hidden="true">${remember ? icon('ok', { size: 14 }) : ''}</i><span>Запомнить</span></button>` : ''}`
    : `<button class="mk-btn mk-btn--secondary ln-btn" data-ln="d-auto"${isAuto ? ' aria-pressed="true"' : ''}>${icon('commander', { size: 16 })}Как поставил воевода</button>`}
      <button class="mk-btn mk-btn--primary ln-btn ln-btn--go${off || busy ? ' is-off' : ''}" data-ln="d-go" data-auto="1"${off ? ' aria-disabled="true"' : ''}>В бой</button>
    </div>
  </footer>`;
}
