// «Надо N+»: крупная надпись над Колонной и нижний лист с разбором (спецификация 22, §13.1–13.2).
// Число «Надо», строки разбора, их знак и подсказки приходят от ведущего готовыми (CONTRACT.md §3). Здесь только показ:
// основа — первой строкой, дальше строки как прислал ведущий, знак каждой — из dNeed (минус — легче, плюс — труднее),
// предел «Надо» — последней. Сумм страница не считает и правил не пересказывает.
import { dieHtml } from '../../dice.js';
import { icon } from './icons.js';
import { esc } from './cards.js';

const sgn = (n) => (n > 0 ? '+' + n : n < 0 ? '−' + Math.abs(n) : '0');
/** Признак кости от ведущего: 20 — Слава, 1 — Смятение, иначе ничего. */
export const natOf = (roll) => (roll && roll.nat === 20 ? 'glory' : roll && roll.nat === 1 ? 'rout' : null);

/** Знак кости словами ведущего: «Благой знак — Благословение епископа». Знака нет — null. */
export const signText = (x) => (x && x.sign && x.signRu ? x.signRu + (x.signWhyRu ? ' — ' + x.signWhyRu : '') : null);

/** Кнопка «Надо» в Колонне. next — что станет после выбранного Наказа (число от ведущего); roll — бросок этого Круга. */
export function needButton(col, { next = null, roll = null, flying = false } = {}) {
  const need = roll ? roll.need : col.need;
  let die;
  if (roll) {
    const dice = roll.dice || [roll.kept];
    const keptAt = dice.indexOf(roll.kept);
    die = dice.map((v, i) => `<span class="ln-need__slot${i === keptAt ? ' is-kept' : ' is-drop'}${flying ? ' is-flying' : ''}" data-die="${esc(v)}">${dieHtml(v, { tone: 'bone', size: i === keptAt ? 40 : 26, drop: i !== keptAt, nat: i === keptAt ? natOf(roll) : null })}</span>`).join('');
  } else {
    die = `<span class="ln-need__slot is-wait">${dieHtml(null, { tone: 'bone', size: 40 })}</span>${col.sign ? `<span class="ln-need__slot is-wait is-second">${dieHtml(null, { tone: 'bone', size: 26 })}</span>` : ''}`;
  }
  let big = `<b>${esc(need)}+</b>`, word = 'Надо', aria = `Надо ${need} или больше`;
  if (!roll && next != null && next !== col.need) {
    const easier = next < col.need;
    big = `<b>${esc(next)}+</b>`; // прежнее число — в подписи: на виду слово «легче» или «труднее» со стрелкой и новое «Надо»
    word = `${icon(easier ? 'easier' : 'harder', { size: 10 })}${easier ? 'легче' : 'труднее'}`;
    aria = `Сейчас надо ${col.need}, станет ${next}: ${easier ? 'легче' : 'труднее'}`;
  }
  const sign = !roll && col.sign && col.signRu ? `<span class="ln-need__sign">${icon(col.sign > 0 ? 'good-sign' : 'bad-sign', { size: 12 })}${esc(col.signRu)}</span>` : '';
  const signAria = signText(roll || col); // после Броска знак назван в строке под «Надо» (table.js)
  return `<button class="ln-need${roll ? ' is-rolled' : ''}${next != null && next !== col.need ? (next < col.need ? ' is-easier' : ' is-harder') : ''}" data-ln="need" data-col="${col.col}" aria-label="${esc(col.nameRu)}. ${esc(aria)}${signAria ? '. ' + esc(signAria) : ''}. Показать разбор">
    <span class="ln-need__dice">${die}</span>
    <span class="ln-need__txt"><small${word === 'Надо' ? ' class="ln-need__word--plain"' : ''}>${word}</small><span class="ln-need__num">${big}</span></span>${sign}
  </button>`;
}

/**
 * Нижний лист «Из чего сложилось Надо» (§13.2). parts — строки ведущего (сейчас, для предложенного строя или на момент
 * Броска); need — итог от ведущего; roll — Бросок, если лист открыт после него.
 */
export function needSheet(b, col, { parts = null, need = null, title = null, roll = null, signRu = undefined, sign = undefined } = {}) {
  const list = parts || col.parts || [];
  const who = (p) => (p.side == null ? '' : `<small class="ln-part__who ln-part__who--${p.side === b.me ? 'me' : 'foe'}">${esc((b.sides[p.side] || {}).shortRu || '')}</small>`);
  const row = (p) => {
    const d = Number(p.dNeed) || 0;
    if (p.id === 'base') return `<li class="ln-part ln-part--base"><span class="ln-part__ru">${icon(p.art, { size: 16 })}${esc(p.ru)}</span><b>${esc(p.dNeed)}</b>${p.hintRu ? `<em>${esc(p.hintRu)}</em>` : ''}</li>`;
    const mark = d ? `<span class="ln-part__dir">${icon(d > 0 ? 'harder' : 'easier', { size: 12 })}<small>${d > 0 ? 'труднее' : 'легче'}</small></span>` : '<span class="ln-part__dir"><small>не меняет</small></span>';
    return `<li class="ln-part ln-part--${esc(p.id)}${d > 0 ? ' is-up' : d < 0 ? ' is-down' : ''}"><span class="ln-part__ru">${icon(p.art, { size: 16 })}${esc(p.ru)}${who(p)}</span>${mark}<b>${sgn(d)}</b>${p.hintRu ? `<em>${esc(p.hintRu)}</em>` : ''}</li>`;
  };
  const n = need != null ? need : col.need;
  const sRu = signRu === undefined ? signText(col) : signRu, sDir = sign === undefined ? col.sign : sign;
  const thrown = roll ? `<p class="ln-sheet__note ln-sheet__note--roll">${icon(roll.winner === b.me ? 'ok' : 'bad', { size: 14 })}<span>Выпало <b>${esc(roll.kept)}</b>${(roll.dice || []).length > 1 ? ` (кости: ${roll.dice.map(esc).join(' и ')})` : ''}. ${esc(roll.textRu || '')}</span></p>` : '';
  return `<div class="ln-sheet__in" role="dialog" aria-label="Разбор: ${esc(col.nameRu)}">
    <header class="ln-sheet__head"><div><b>Надо ${esc(n)}+</b><small>${esc(title || col.nameRu)}</small></div><button class="ln-x" data-ln="sheet-close" aria-label="Закрыть разбор">${icon('bad', { size: 16 })}</button></header>
    <ul class="ln-parts">
      ${list.map(row).join('')}
      <li class="ln-part ln-part--sum"><span class="ln-part__ru">Итого надо</span><b>${esc(n)}+</b></li>
    </ul>
    ${sRu ? `<p class="ln-sheet__note">${icon(sDir > 0 ? 'good-sign' : 'bad-sign', { size: 14 })}${esc(sRu)}</p>` : ''}
    ${thrown}
  </div>`;
}
