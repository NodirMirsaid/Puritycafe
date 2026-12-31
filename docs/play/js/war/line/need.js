// «Надо N+»: крупная надпись над Колонной и нижний лист с разбором (спецификация 22, §13.1–13.2).
// Число «Надо», строки разбора и подсказки приходят от ведущего готовыми (cols[].need, cols[].parts). Здесь только показ:
// строка стороны игрока рисуется как «легче» (▼, минус), строка врага — как «труднее» (▲, плюс). Сумм страница не считает.
import { dieHtml } from '../../dice.js';
import { icon } from './icons.js';
import { esc } from './cards.js';

const sgn = (n) => (n > 0 ? '+' + n : n < 0 ? '−' + Math.abs(n) : '0');

/** Кнопка «Надо» в Колонне. next — что станет после выбранного Наказа (число от ведущего); roll — бросок этого Круга. */
export function needButton(col, { next = null, roll = null, flying = false } = {}) {
  const need = roll ? roll.need : col.need;
  let die;
  if (roll) {
    const dice = roll.dice || [roll.kept];
    const keptAt = dice.indexOf(roll.kept);
    const nat = roll.nat === 'glory' ? 'glory' : roll.nat ? 'rout' : null;
    die = dice.map((v, i) => `<span class="ln-need__slot${i === keptAt ? ' is-kept' : ' is-drop'}${flying ? ' is-flying' : ''}" data-die="${v}">${dieHtml(v, { tone: 'bone', size: i === keptAt ? 40 : 26, drop: i !== keptAt, nat: i === keptAt ? nat : null })}</span>`).join('');
  } else {
    die = `<span class="ln-need__slot is-wait">${dieHtml(null, { tone: 'bone', size: 40 })}</span>${col.sign ? `<span class="ln-need__slot is-wait is-second">${dieHtml(null, { tone: 'bone', size: 26 })}</span>` : ''}`;
  }
  let big = `<b>${esc(need)}+</b>`, word = 'Надо', aria = `Надо ${need} или больше`;
  if (!roll && next != null && next !== col.need) {
    const easier = next < col.need;
    big = `<s>${esc(col.need)}+</s><b>${esc(next)}+</b>`;
    word = `${icon(easier ? 'easier' : 'harder', { size: 10 })}${easier ? 'легче' : 'труднее'}`;
    aria = `Сейчас надо ${col.need}, станет ${next}: ${easier ? 'легче' : 'труднее'}`;
  }
  const sign = !roll && col.sign ? `<span class="ln-need__sign">${icon(col.sign > 0 ? 'good-sign' : 'bad-sign', { size: 12 })}${col.sign > 0 ? 'Благой знак' : 'Дурной знак'}</span>` : '';
  return `<button class="ln-need${roll ? ' is-rolled' : ''}${next != null && next !== col.need ? (next < col.need ? ' is-easier' : ' is-harder') : ''}" data-ln="need" data-col="${col.col}" aria-label="${esc(col.nameRu)}. ${esc(aria)}. Показать разбор">
    <span class="ln-need__dice">${die}</span>
    <span class="ln-need__txt"><small>${word}</small><span class="ln-need__num">${big}</span></span>${sign}
  </button>`;
}

/** Нижний лист «Из чего сложилось Надо» (§13.2). parts — строки ведущего; me — сторона игрока. */
export function needSheet(b, col, { parts = null, need = null, title = null } = {}) {
  const list = parts || col.parts || [];
  const me = b.me;
  const base = list.filter((p) => p.side == null);
  const foe = list.filter((p) => p.side != null && p.side !== me);
  const mine = list.filter((p) => p.side === me);
  const row = (p, kind) => {
    const v = kind === 'base' ? esc(p.v) : sgn(kind === 'mine' ? -p.v : p.v);
    // строка «за нас» с отрицательным значением (например, «Дрогнула» у нас) делает «Надо» выше — стрелка смотрит по итогу
    const up = kind === 'foe' ? p.v > 0 : kind === 'mine' ? p.v < 0 : null;
    const mark = up == null ? '' : `<span class="ln-part__dir">${icon(up ? 'harder' : 'easier', { size: 12 })}<small>${up ? 'труднее' : 'легче'}</small></span>`;
    return `<li class="ln-part ln-part--${kind}${up === true ? ' is-up' : up === false ? ' is-down' : ''}"><span class="ln-part__ru">${esc(p.ru)}</span>${mark}<b>${v}</b>${p.hintRu ? `<em>${esc(p.hintRu)}</em>` : ''}</li>`;
  };
  const group = (head, rows, kind) => (rows.length ? `<li class="ln-part__head">${head}</li>${rows.map((p) => row(p, kind)).join('')}` : '');
  const n = need != null ? need : col.need;
  return `<div class="ln-sheet__in" role="dialog" aria-label="Разбор: ${esc(col.nameRu)}">
    <header class="ln-sheet__head"><div><b>Надо ${esc(n)}+</b><small>${esc(title || col.nameRu)} · бросок к20</small></div><button class="ln-x" data-ln="sheet-close" aria-label="Закрыть разбор">${icon('bad', { size: 16 })}</button></header>
    <ul class="ln-parts">
      ${base.map((p) => row(p, 'base')).join('')}
      ${group('Враг', foe, 'foe')}
      ${group('Мы', mine, 'mine')}
      <li class="ln-part ln-part--sum"><span class="ln-part__ru">Итого надо</span><b>${esc(n)}+</b></li>
    </ul>
    ${col.signRu ? `<p class="ln-sheet__note">${icon(col.sign > 0 ? 'good-sign' : 'bad-sign', { size: 14 })}${esc(col.signRu)}</p>` : ''}
    <p class="ln-sheet__rule">Выпало столько или больше — Колонна берёт верх. 20 — всегда удача, 1 — всегда неудача.</p>
  </div>`;
}
