// Итог боя (спецификация 22, §13.6; CONTRACT.md §6): победа или поражение, картина, Дух и потери сторон, «Помогло»,
// «Помешало», счёт Бросков по Колоннам, совет. Всё — готовые поля ведущего (battle.report): картина — report.art,
// потери — report.sides[] (проценты и люди приходят числами), слова — textRu. Страница ничего не складывает.
import { icon } from './icons.js';
import { esc, num, artStyle, beads, sideFace } from './cards.js';

const li = (x, ok) => `<li class="ln-why ln-why--${ok ? 'ok' : 'bad'}"><span class="ln-why__ic">${icon(ok ? 'ok' : 'bad', { size: 14 })}</span><span class="ln-why__k">${icon(x.art, { size: 16 }) || icon(ok ? 'glory' : 'panic', { size: 16 })}</span><span>${esc(x.ru)}</span></li>`;

// Что сверх песочницы бывает у боя мира (CONTRACT.md §10.4): перевес войны, престиж, стяг, Погоня, судьбы знати, летопись.
const FATE = { ok: ['ok', 'цел'], wounded: ['shaken', 'ранен'], captured: ['hidden', 'в плену'], dead: ['bad', 'пал'] };
const gain = (v) => '+' + String(Math.abs(Number(v))).replace('.', ',');
function worldPart(b, r) {
  if (!r || !b.world) return '';
  const own = b.world.mine !== false;
  const to = r.won ? (own ? 'нам' : b.sides[b.winner].nameRu) : own ? 'врагу' : b.sides[b.winner].nameRu;
  const lines = [];
  if (r.score) lines.push(`Перевес в войне — ${to}: <b>${gain(r.score)}</b>`);
  if (r.prestige) lines.push(`Престиж — ${to}: <b>${gain(r.prestige)}</b>`);
  if (r.banner) lines.push(r.banner === 'taken' ? (own ? 'Взят стяг врага' : 'Взят стяг') : own ? 'Наш стяг потерян' : 'Стяг потерян');
  const P = r.pursuit || {};
  const fates = (side, head) => {
    const list = (r.fates || []).filter((f) => f.side === side);
    return list.length ? `<h3>${esc(head)}</h3><ul class="ln-fates">${list.map((f) => { const [ic, ru] = FATE[f.fate] || FATE.ok; return `<li class="ln-fate ln-fate--${esc(f.fate)}">${sideFace({ nameRu: f.name, portrait: f.portrait }, 28)}<span><b>${esc(f.name)}</b><small>${icon(ic, { size: 12 })}${ru}${(f.roll || []).length ? ' · бросок ' + f.roll.map(esc).join(', ') : ''}${f.why ? ' · ' + esc(f.why) : ''}</small></span></li>`; }).join('')}</ul>` : '';
  };
  const f = fates(b.me, own ? 'Наша знать' : b.sides[b.me].nameRu) + fates(1 - b.me, own ? 'Знать врага' : b.sides[1 - b.me].nameRu);
  return `${lines.length ? `<p class="ln-report__loss">${lines.join(' · ')}</p>` : ''}
    ${P.textRu ? `<p class="ln-report__loss">${icon('retreat', { size: 14 })} ${esc(P.textRu)}</p>` : ''}
    ${f ? `<div class="ln-report__lists"><div>${f}</div></div>` : ''}
    ${own && r.chance != null ? `<p class="ln-report__note">Прогноз перед боем — «${esc(r.forecast)}»: победа в ${esc(r.chance)} ${Number(r.chance) % 10 === 1 && Number(r.chance) % 100 !== 11 ? 'случае' : 'случаях'} из 100.</p>` : ''}
    ${(r.notesRu || []).map((n) => `<p class="ln-report__note">${esc(n)}</p>`).join('')}`;
}

export function reportView(b, r, { again = true } = {}) {
  const won = r ? !!r.won : b.winner === b.me;
  const own = !b.world || b.world.mine !== false; // чужой бой из журнала: без «нас» и без «Победа / Поражение»
  const me = b.me, foe = 1 - me;
  const st = artStyle(r && r.art);
  const loss = (s) => (r && r.sides || []).find((x) => x.side === s) || null;
  const S = b.sides, tale = b.tale || {};
  const helped = (r && r.helped) || [], hurt = (r && r.hurt) || [];
  const cols = (r && r.cols) || [];
  const sideBox = (s, label) => {
    const L = loss(s);
    return `<div class="ln-report__side ln-report__side--${s === me ? 'me' : 'foe'}">
      <small>${esc(label)}</small>
      <span class="ln-report__mor"><em>Дух</em>${beads(S[s].morale, S[s].moraleStart)}<b>${esc(Math.max(0, S[s].morale))}</b></span>
      ${L ? `<span class="ln-report__lost"><em>Потери</em><b>${num(L.lossPct)} %</b><i>${num(L.lost)} из ${num(L.before)}</i></span>` : ''}
    </div>`;
  };
  const list = (head, rows, ok) => (rows.length ? `<div><h3>${head}</h3><ul>${rows.map((x) => li(x, ok)).join('')}</ul></div>` : '');
  return `<section class="ln-report ln-report--${won ? 'won' : 'lost'}">
    <div class="ln-report__pic${st ? '' : ' is-bare'}"${st}>
      <div class="ln-report__title"><span class="ln-report__badge">${icon(won || !own ? 'glory' : 'shaken', { size: 18 })}${!own ? 'Чужой бой' : won ? 'Победа' : 'Поражение'}</span><b>${esc(b.titleRu || '')}</b><small>${esc([b.placeRu, r && r.from && r.to && r.from !== r.to ? r.from + ' — ' + r.to : b.dateRu].filter(Boolean).join(' · '))}</small></div>
    </div>
    <p class="ln-report__text">${esc([r && r.textRu, r && r.endRu].filter(Boolean).join(' '))}</p>
    ${tale.historyRu ? `<p class="ln-report__hist">${esc(tale.historyRu)}${tale.review === 'ai_draft' ? ' <small>[проверить]</small>' : ''}</p>` : ''}
    <div class="ln-report__sides">${sideBox(me, (own ? 'Мы · ' : '') + S[me].nameRu)}${sideBox(foe, S[foe].nameRu)}</div>
    ${r && r.lossRu ? `<p class="ln-report__loss">${esc(r.lossRu)}</p>` : ''}
    ${helped.length || hurt.length ? `<div class="ln-report__lists">${list(own ? 'Помогло' : 'Помогло: ' + esc(S[me].nameRu), helped, true)}${list('Помешало', hurt, false)}</div>` : ''}
    ${cols.length ? `<div class="ln-report__cols">${cols.map((c) => `<span><b>${esc(c.nameRu)}</b><i>${icon('ok', { size: 12, title: 'Бросков выиграно' })}${esc(c.wonRolls)}</i><i>${icon('bad', { size: 12, title: 'Бросков проиграно' })}${esc(c.lostRolls)}</i>${c.shakenAtEnd ? `<i>${icon('shaken', { size: 12 })}дрогнула</i>` : ''}</span>`).join('')}</div>` : ''}
    ${b.world ? worldPart(b, r) : r && r.pursuit && r.pursuit.textRu ? `<p class="ln-report__loss">${esc(r.pursuit.textRu)}</p>` : ''}
    ${r && r.tipRu ? `<button class="ln-report__tip" data-ln="tip" aria-label="Совет. ${esc(r.tipRu)}"><span><b>Совет.</b> ${esc(r.tipRu)}</span></button>` : ''}
  </section>
  <footer class="ln-foot">
    <div class="ln-foot__row">
      <button class="mk-btn mk-btn--secondary ln-btn" data-ln="log">Ход боя</button>
      ${again ? '<button class="mk-btn mk-btn--secondary ln-btn" data-ln="again">Ещё раз</button>' : ''}
      <button class="mk-btn mk-btn--primary ln-btn" data-ln="leave" data-auto="1">Дальше</button>
    </div>
  </footer>`;
}

/** Лист «Совет» — полный текст, когда на итоге он свёрнут до одной строки. */
export function tipSheet(r) {
  return `<div class="ln-sheet__in" role="dialog" aria-label="Совет">
    <header class="ln-sheet__head"><div><b>Совет</b></div><button class="ln-x" data-ln="sheet-close" aria-label="Закрыть совет">${icon('bad', { size: 16 })}</button></header>
    <p class="ln-sheet__text">${esc((r && r.tipRu) || '')}</p>
  </div>`;
}

/** Лист «Ход боя»: Круги, Наказы и Броски строками ведущего; отряды — было и стало. */
export function logSheet(b, r) {
  const rounds = b.rounds || [];
  const losses = (r && r.sides || []).map((s) => `<li class="ln-log__side"><b>${esc(s.nameRu || '')}: ${num(s.before)} → ${num(s.after)}</b><ul>${(s.units || []).map((u) => `<li>${esc(u.nameRu)}: ${num(u.before)} → ${num(u.after)}</li>`).join('')}</ul></li>`).join('');
  return `<div class="ln-sheet__in" role="dialog" aria-label="Ход боя">
    <header class="ln-sheet__head"><div><b>Ход боя</b><small>${esc(b.titleRu)}</small></div><button class="ln-x" data-ln="sheet-close" aria-label="Закрыть">${icon('bad', { size: 16 })}</button></header>
    <div class="ln-log">
      ${rounds.length ? rounds.map((R) => `<section><h3>${esc(R.nameRu)}</h3>
        ${(R.orders || []).map((o) => `<p class="ln-log__ord">${esc(o.textRu)}</p>`).join('')}
        ${(R.rolls || []).map((x) => `<p class="ln-log__roll"><span class="ln-log__die">${esc(x.kept)}</span><span>надо ${esc(x.need)}+ · ${esc(x.textRu)}</span></p>`).join('')}
        <p class="ln-log__mor">Дух после Круга: ${esc(b.sides[b.me].shortRu)} ${esc(Math.max(0, R.moraleAfter[b.me]))} · ${esc(b.sides[1 - b.me].shortRu)} ${esc(Math.max(0, R.moraleAfter[1 - b.me]))}</p></section>`).join('') : '<p>Бросков не было.</p>'}
      ${((b.world && b.world.notesRu) || []).length ? `<section><h3>Летопись боя</h3>${b.world.notesRu.map((n) => `<p>${esc(n)}</p>`).join('')}</section>` : ''}
      ${losses ? `<section><h3>Отряды: было → стало</h3><ul class="ln-log__loss">${losses}</ul></section>` : ''}
    </div>
  </div>`;
}
