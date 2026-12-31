// Расстановка перед боем (спецификация 22, §13.3): строй врага открыт, его Запас — только числом; свои карты — строками
// по 48 px в трёх Колоннах и в Запасе. Касание карты — касание места. Прогноз («Надо» по Колоннам, шанс, отказ с причиной)
// страница спрашивает у ведущего (deploy_preview) после каждой перестановки и сама ничего не решает.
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
/** Переложить карту: to — номер Колонны или 'res'. Это только место карты на экране; годится ли строй — скажет ведущий. */
export function moveCard(lay, id, to) {
  const out = { cols: lay.cols.map((c) => c.filter((x) => x !== id)), reserve: lay.reserve.filter((x) => x !== id) };
  if (to === 'res') out.reserve.push(id); else out.cols[to].push(id);
  return out;
}

const row = (u, sel) => `<button class="ln-drow${sel ? ' is-sel' : ''}" data-ln="d-card" data-id="${esc(u.id)}" aria-pressed="${sel}" aria-label="${esc(u.nameRu)}, ${esc(u.suitRu)}, Мощь ${num(u.power)}">
  <span class="ln-drow__suit">${suitIcon(u.suit, 18, u.suitRu)}</span><span class="ln-drow__name">${esc(u.nameRu)}</span><b>${num(u.power)}</b></button>`;

/**
 * lay — { cols, reserve, sel }; pv — последний ответ deploy_preview (или null: прогноза нет); busy — ждём ответа.
 * canGo — примет ли ведущий такой строй; whyNo — почему нет.
 */
export function deployView(b, lay, { pv = null, pvMiss = false, busy = false, canGo = true, whyNo = '', isAuto = true, canEdit = true } = {}) {
  const units = myUnits(b), foe = 1 - b.me, foeSide = b.sides[foe];
  const need = (i) => (pv && pv.ok && pv.cols && pv.cols[i] ? pv.cols[i].need : pvMiss ? null : b.cols[i].need);
  const sel = lay.sel != null;
  const lanes = b.cols.map((c, i) => {
    const t = (b.tiles || [])[i] || {};
    const n = need(i);
    const ids = lay.cols[i] || [];
    return `<div class="ln-dlane" data-col="${i}">
      <div class="ln-dlane__foe">${stackCard(b, c, foe)}</div>
      <button class="ln-need ln-need--flat" data-ln="need" data-col="${i}" aria-label="${esc(c.nameRu)}. ${n == null ? 'Прогноза нет' : 'Надо ' + n + ' или больше'}. Показать разбор"><span class="ln-need__txt"><small>Надо</small><span class="ln-need__num"><b>${n == null ? '?' : n + '+'}</b></span></span></button>
      <div class="ln-tile"${artStyle(t.art)}><b>${esc(t.nameRu || '')}${t.work ? ' · ' + esc(t.work.nameRu) : ''}</b>${t.place ? `<small>${icon('place', { size: 12 })}обороне +${esc(t.place)}</small>` : ''}</div>
      <div class="ln-dcol${sel ? ' is-target' : ''}">
        <span class="ln-dcol__name">${esc(c.nameRu)}</span>
        ${ids.map((id) => (units.get(id) ? row(units.get(id), lay.sel === id) : '')).join('')}
        ${sel && canEdit ? `<button class="ln-dput" data-ln="d-put" data-to="${i}">${icon('fresh', { size: 14 })}сюда</button>` : (ids.length ? '' : '<span class="ln-dcol__empty">пусто</span>')}
      </div>
    </div>`;
  }).join('');
  const res = lay.reserve.map((id) => (units.get(id) ? row(units.get(id), lay.sel === id) : '')).join('');
  const chance = pv && pv.ok ? pv.chance : pvMiss || (pv && !pv.ok) ? null : b.chance;
  const line = busy ? 'Воевода считает…'
    : pv && !pv.ok ? esc(pv.whyNotRu || 'Так строй не поставить')
    : pvMiss ? 'Для такого строя прогноза нет'
    : sel ? 'Куда поставить? Коснитесь Колонны или Запаса'
    : chance != null ? `${b.attacker === b.me ? 'Возьмём поле' : 'Удержим поле'} в ${esc(chance)} случаях из 100` : esc(b.chanceTextRu || '');
  const bad = (pv && !pv.ok) || pvMiss;
  return `<section class="ln-deploy">
    <div class="ln-dfoe"><b>${esc(foeSide.nameRu)}</b><span>строй открыт</span><span class="ln-dfoe__res">Запас врага ${backCard('Скрытая карта Запаса')} ${esc(foeSide.reserveCount || 0)}</span></div>
    <div class="ln-dlanes">${lanes}</div>
    <div class="ln-dres${sel ? ' is-target' : ''}"><span class="ln-dres__name">${icon('reserve', { size: 14 })}Запас</span><div class="ln-dres__list">${res || '<span class="ln-dcol__empty">пусто</span>'}</div>
      ${sel && canEdit ? `<button class="ln-dput" data-ln="d-put" data-to="res">${icon('fresh', { size: 14 })}в Запас</button>` : ''}</div>
    <p class="ln-hint${bad ? ' is-bad' : ''}" aria-live="polite">${bad ? icon('panic', { size: 14 }) : ''}${line}</p>
    ${(b.deploy && b.deploy.limitsRu || []).length ? `<p class="ln-dlimits">${b.deploy.limitsRu.map(esc).join(' · ')}</p>` : ''}
  </section>
  <footer class="ln-foot">
    <div class="ln-foot__row">
      <button class="mk-btn mk-btn--secondary ln-btn" data-ln="d-auto"${isAuto ? ' aria-pressed="true"' : ''}>${icon('commander', { size: 16 })}Как поставил воевода</button>
      <button class="mk-btn mk-btn--primary ln-btn ln-btn--go${canGo ? '' : ' is-off'}" data-ln="d-go"${canGo ? '' : ` data-why="${esc(whyNo)}" aria-disabled="true"`}>В бой</button>
    </div>
  </footer>`;
}
