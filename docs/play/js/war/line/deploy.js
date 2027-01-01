// Расстановка перед боем (спецификация 22, §13.3): строй врага открыт, его Запас — только числом; свои карты — строками
// по 48 px в трёх Колоннах и в Запасе. Карту можно перетащить или коснуться её, а затем места. Прогноз («Надо» по
// Колоннам, шанс, отказ с причиной) страница спрашивает у ведущего (deploy_preview) после каждой перестановки и сама
// ничего не решает: годится ли строй, знает только ведущий.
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
  return { cols: (b.cols || []).map((c) => (c.units || []).filter((u) => u.side === b.me).map((u) => u.id)), reserve: (b.reserve || []).map((u) => u.id) };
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

const row = (u, sel, canEdit) => `<button class="ln-drow${sel ? ' is-sel' : ''}${canEdit ? ' is-drag' : ''}" data-ln="d-card" data-id="${esc(u.id)}" aria-pressed="${sel}" aria-label="${esc(u.nameRu)}, ${esc(u.suitRu)}, Мощь ${num(u.power)}${u.leader ? '. Ведёт ' + esc(u.leader.nameRu) : ''}">
  <span class="ln-drow__suit">${suitIcon(u.suit, 18, u.suitRu)}</span><span class="ln-drow__name">${esc(u.nameRu)}</span><b>${num(u.power)}</b></button>`;

/**
 * lay — { cols, reserve, sel }; pv — последний ответ deploy_preview (или null: строй тот, что стоит у ведущего);
 * pvMiss — ведущий прогноза не прислал; busy — ждём ответа; hint — строка стола (отказ ведущего), bad — она об ошибке.
 */
export function deployView(b, lay, { pv = null, pvMiss = false, busy = false, isAuto = true, canEdit = true, hint = '', bad = false } = {}) {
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
  return `<section class="ln-deploy">
    <div class="ln-dfoe"><b>${esc(foeSide.nameRu)}</b><span>строй открыт</span><span class="ln-dfoe__res">Запас врага ${backCard('Скрытая карта Запаса')} ${esc(foeSide.reserveCount || 0)}</span></div>
    <div class="ln-dlanes">${lanes}</div>
    <div class="ln-dres${sel ? ' is-target' : ''}" data-drop="res"><span class="ln-dres__name">${icon('reserve', { size: 14 })}Запас</span><div class="ln-dres__list">${res || (sel ? '' : `<span class="ln-dslot ln-dslot--res" aria-hidden="true">${canEdit ? 'место для карты' : 'пусто'}</span>`)}</div>
      ${sel && canEdit ? `<button class="ln-dput" data-ln="d-put" data-to="res" aria-label="Убрать в Запас">${icon('fresh', { size: 14 })}в Запас</button>` : ''}</div>
    <p class="ln-dchance" aria-live="polite">${chance}</p>
    <p class="ln-hint${isBad ? ' is-bad' : ''}" aria-live="polite">${isBad ? icon('panic', { size: 14 }) : ''}${line}</p>
    ${(b.deploy && b.deploy.limitsRu || []).length ? `<p class="ln-dlimits">${b.deploy.limitsRu.map(esc).join(' · ')}</p>` : ''}
  </section>
  <footer class="ln-foot">
    <div class="ln-foot__row">
      <button class="mk-btn mk-btn--secondary ln-btn" data-ln="d-auto"${isAuto ? ' aria-pressed="true"' : ''}>${icon('commander', { size: 16 })}Как поставил воевода</button>
      <button class="mk-btn mk-btn--primary ln-btn ln-btn--go${off || busy ? ' is-off' : ''}" data-ln="d-go" data-auto="1"${off ? ' aria-disabled="true"' : ''}>В бой</button>
    </div>
  </footer>`;
}
