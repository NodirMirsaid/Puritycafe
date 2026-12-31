// Итог боя (спецификация 22, §13.6 и §12.2): победа или поражение, картина, Дух, «Помогло», «Помешало», потери, совет.
// Всё — готовые поля ведущего (battle_report). Страница ничего не складывает: проценты потерь и счёт Бросков приходят числами.
import { icon } from './icons.js';
import { esc, num, artStyle, beads } from './cards.js';

const li = (x, ok) => `<li class="ln-why ln-why--${ok ? 'ok' : 'bad'}"><span class="ln-why__ic">${icon(ok ? 'ok' : 'bad', { size: 14 })}</span><span class="ln-why__k">${icon(x.art || (ok ? 'glory' : 'panic'), { size: 16 }) || icon(ok ? 'glory' : 'panic', { size: 16 })}</span><span>${esc(x.ru)}</span></li>`;

export function reportView(b, r, { sample = false } = {}) {
  const won = r ? !!r.won : b.winner === b.me;
  const me = b.me, foe = 1 - me;
  const art = won ? 'res-field-held' : 'res-field-lost';
  const st = artStyle(art);
  const side = (s) => (r && r.sides || []).find((x) => x.side === s) || null;
  const mine = side(me), theirs = side(foe);
  const S = b.sides;
  const helped = (r && r.helped) || [], hurt = (r && r.hurt) || [];
  const cols = (r && r.cols) || [];
  return `<section class="ln-report ln-report--${won ? 'won' : 'lost'}">
    <div class="ln-report__pic${st ? '' : ' is-bare'}"${st}>
      <div class="ln-report__title"><span class="ln-report__badge">${icon(won ? 'glory' : 'shaken', { size: 18 })}${won ? 'Победа' : 'Поражение'}</span><b>${esc((r && r.title) || b.titleRu)}</b><small>${r ? `${esc(r.from)} — ${esc(r.to)}` : ''}</small></div>
    </div>
    <p class="ln-report__text">${esc((r && r.textRu) || '')}</p>
    <div class="ln-report__morale">
      <span><small>Наш Дух</small>${beads(S[me].morale, S[me].moraleStart)}<b>${esc(Math.max(0, S[me].morale))}</b></span>
      <span><small>Дух врага</small>${beads(S[foe].morale, S[foe].moraleStart)}<b>${esc(Math.max(0, S[foe].morale))}</b></span>
    </div>
    <div class="ln-report__lists">
      <div><h3>Помогло</h3><ul>${helped.length ? helped.map((x) => li(x, true)).join('') : '<li class="ln-why ln-why--none">Ничего особенного</li>'}</ul></div>
      <div><h3>Помешало</h3><ul>${hurt.length ? hurt.map((x) => li(x, false)).join('') : '<li class="ln-why ln-why--none">Ничего особенного</li>'}</ul></div>
    </div>
    ${cols.length ? `<div class="ln-report__cols">${cols.map((c) => `<span><b>${esc(c.nameRu)}</b>${icon('ok', { size: 12 })}${esc(c.wonRolls)} ${icon('bad', { size: 12 })}${esc(c.lostRolls)}${c.shakenAtEnd ? ` · ${icon('shaken', { size: 12 })}дрогнула` : ''}</span>`).join('')}</div>` : ''}
    ${mine && theirs ? `<p class="ln-report__loss">Потери: мы — <b>${num(mine.lossPct)} %</b> · враг — <b>${num(theirs.lossPct)} %</b></p>` : ''}
    ${r && r.pursuit && r.pursuit.textRu ? `<p class="ln-report__loss">${esc(r.pursuit.textRu)}</p>` : ''}
    ${(r && r.drillUp || []).map((d) => `<p class="ln-report__loss">${icon('drill', { size: 14 })}${esc(d.nameRu)}: Выучка ${esc(d.level)}</p>`).join('')}
    ${r && r.tipRu ? `<p class="ln-report__tip"><b>Совет.</b> ${esc(r.tipRu)}</p>` : ''}
    ${sample ? '<p class="ln-report__note">Бой сыгран по записи: исходы этой пробы заранее известны.</p>' : ''}
  </section>
  <footer class="ln-foot">
    <div class="ln-foot__row">
      <button class="mk-btn mk-btn--secondary ln-btn" data-ln="log">Запись боя</button>
      <button class="mk-btn mk-btn--secondary ln-btn" data-ln="again">Ещё раз</button>
      <button class="mk-btn mk-btn--primary ln-btn" data-ln="leave" data-auto="1">Дальше</button>
    </div>
  </footer>`;
}

/** Лист «Запись боя»: Круги, Наказы и Броски строками ведущего. */
export function logSheet(b, r) {
  const rounds = b.rounds || [];
  const losses = (r && r.sides || []).map((s) => `<li class="ln-log__side"><b>${esc((b.sides[s.side] || {}).nameRu || '')}</b><ul>${(s.units || []).map((u) => `<li>${esc(u.nameRu)}: ${num(u.before)} → ${num(u.after)}</li>`).join('')}</ul></li>`).join('');
  return `<div class="ln-sheet__in" role="dialog" aria-label="Запись боя">
    <header class="ln-sheet__head"><div><b>Запись боя</b><small>${esc(b.titleRu)}</small></div><button class="ln-x" data-ln="sheet-close" aria-label="Закрыть запись">${icon('bad', { size: 16 })}</button></header>
    <div class="ln-log">
      ${rounds.length ? rounds.map((R) => `<section><h3>${esc(R.nameRu)}</h3>
        ${(R.orders || []).map((o) => `<p class="ln-log__ord">${esc(o.textRu)}</p>`).join('')}
        ${(R.rolls || []).map((x) => `<p class="ln-log__roll"><span class="ln-log__die">${esc(x.kept)}</span><span>надо ${esc(x.need)}+ · ${esc(x.textRu)}</span></p>`).join('')}
        <p class="ln-log__mor">Дух после Круга: мы ${esc(Math.max(0, R.moraleAfter[b.me]))} · враг ${esc(Math.max(0, R.moraleAfter[1 - b.me]))}</p></section>`).join('') : '<p>Бросков ещё не было.</p>'}
      ${losses ? `<section><h3>Отряды: было → стало</h3><ul class="ln-log__loss">${losses}</ul></section>` : ''}
    </div>
  </div>`;
}
