// Итог боя (спецификация 22, §13.6; CONTRACT.md §6; бюджет слов — 24 §3.2, пакет Т0: не больше 45 слов до «Подробнее»).
// На виду: исход одним словом и строка ведущего о том, почему бой кончился так, — целиком; потери и Дух сторон таблицей в
// два столбца; главная причина исхода (при победе — «Помогло», при поражении — «Помешало») строкой ведущего целиком, с
// пояснением; судьбы знати одной строкой. Под «Подробнее» — всё остальное, ничего не удалено: перевес войны и престиж
// первой строкой, место и дни, потери долей и «из скольких», все причины обеих сторон с пояснениями, счёт Бросков по
// Колоннам, Погоня, судьбы с бросками, прогноз, летопись и совет. Всё —
// готовые поля ведущего (battle.report); страница ничего не складывает.
import { icon } from './icons.js';
import { esc, num, artStyle, beads, sideFace } from './cards.js';
import { moreHtml } from '../../lead.js';

const li = (x, ok) => `<li class="ln-why ln-why--${ok ? 'ok' : 'bad'}"><span class="ln-why__ic">${icon(ok ? 'ok' : 'bad', { size: 14 })}</span><span class="ln-why__k">${icon(x.art, { size: 16 }) || icon(ok ? 'glory' : 'panic', { size: 16 })}</span><span>${esc(x.ru)}</span></li>`;

// Что сверх песочницы бывает у боя мира (CONTRACT.md §10.4): перевес войны, престиж, стяг, Погоня, судьбы знати, летопись.
const FATE = { ok: ['ok', 'цел'], wounded: ['shaken', 'ранен'], captured: ['hidden', 'в плену'], dead: ['bad', 'пал'] };
const gain = (v) => '+' + String(Math.abs(Number(v))).replace('.', ',');
/** Что дал бой войне: перевес, престиж, стяг — первой строкой под «Подробнее». */
function gainsLine(b, r) {
  if (!r || !b.world) return '';
  const own = b.world.mine !== false;
  const to = r.won ? (own ? 'нам' : b.sides[b.winner].nameRu) : own ? 'врагу' : b.sides[b.winner].nameRu;
  const lines = [];
  if (r.score) lines.push(`Перевес в войне — ${to}: <b>${gain(r.score)}</b>`);
  if (r.prestige) lines.push(`Престиж — ${to}: <b>${gain(r.prestige)}</b>`);
  if (r.banner) lines.push(r.banner === 'taken' ? (own ? 'Взят стяг врага' : 'Взят стяг') : own ? 'Наш стяг потерян' : 'Стяг потерян');
  return lines.length ? `<p class="ln-report__gain">${lines.join(' · ')}</p>` : '';
}
function worldPart(b, r) {
  if (!r || !b.world) return '';
  const own = b.world.mine !== false;
  const P = r.pursuit || {};
  const fates = (side, head) => {
    const list = (r.fates || []).filter((f) => f.side === side);
    return list.length ? `<h3>${esc(head)}</h3><ul class="ln-fates">${list.map((f) => { const [ic, ru] = FATE[f.fate] || FATE.ok; return `<li class="ln-fate ln-fate--${esc(f.fate)}">${sideFace({ nameRu: f.name, portrait: f.portrait }, 28)}<span><b>${esc(f.name)}</b><small>${icon(ic, { size: 12 })}${ru}${(f.roll || []).length ? ' · бросок ' + f.roll.map(esc).join(', ') : ''}${f.why ? ' · ' + esc(f.why) : ''}</small></span></li>`; }).join('')}</ul>` : '';
  };
  const f = fates(b.me, own ? 'Наша знать' : b.sides[b.me].nameRu) + fates(1 - b.me, own ? 'Знать врага' : b.sides[1 - b.me].nameRu);
  return `${P.textRu ? `<p class="ln-report__loss">${icon('retreat', { size: 14 })} ${esc(P.textRu)}</p>` : ''}
    ${f ? `<div class="ln-report__lists"><div>${f}</div></div>` : ''}
    ${own && r.chance != null ? `<p class="ln-report__note">Прогноз перед боем — «${esc(r.forecast)}»: победа в ${esc(r.chance)} ${Number(r.chance) % 10 === 1 && Number(r.chance) % 100 !== 11 ? 'случае' : 'случаях'} из 100.</p>` : ''}
    ${(r.notesRu || []).map((n) => `<p class="ln-report__note">${esc(n)}</p>`).join('')}`;
}

/**
 * Судьбы знати одной строкой: кто пал, ранен или в плену — поимённо (не больше двух, наши первыми; остальные числом);
 * все целы — так и сказано. Броски судьбы и причины — в списке под «Подробнее».
 */
function fatesLine(b, r, own) {
  const all = (r && r.fates) || [];
  if (!all.length) return '';
  const hit = all.filter((f) => f.fate && f.fate !== 'ok');
  if (!hit.length) return `<p class="ln-report__fates">${icon('ok', { size: 14 })}Знать цела</p>`;
  const one = (f) => { const ru = (FATE[f.fate] || FATE.ok)[1]; return `<span class="ln-report__fate ln-report__fate--${f.side === b.me ? 'me' : 'foe'}">${icon(f.side === b.me ? 'bad' : 'ok', { size: 12, title: own ? (f.side === b.me ? 'наш' : 'враг') : b.sides[f.side].nameRu })}${esc(f.name)} ${ru}</span>`; };
  const shown = hit.slice().sort((x, y) => (y.side === b.me) - (x.side === b.me)).slice(0, 2);
  return `<p class="ln-report__fates">${shown.map(one).join(' ')}${hit.length > shown.length ? ` <span class="ln-report__fate">ещё ${hit.length - shown.length}</span>` : ''}</p>`;
}

/** Причина целиком; её пояснение после двоеточия уходит под «Подробнее», когда над кнопками встаёт «Созвать подмогу» (css/line.css). */
const causeText = (t) => { const s = String(t || ''), i = s.indexOf(': '); return i < 0 ? esc(s) : `${esc(s.slice(0, i))}<span class="ln-cause__why">${esc(s.slice(i))}</span>`; };

export function reportView(b, r, { again = true } = {}) {
  const won = r ? !!r.won : b.winner === b.me;
  const own = !b.world || b.world.mine !== false; // чужой бой из журнала: без «нас» и без «Победа / Поражение»
  const me = b.me, foe = 1 - me;
  const st = artStyle(r && r.art);
  const loss = (s) => (r && r.sides || []).find((x) => x.side === s) || null;
  const S = b.sides, tale = b.tale || {};
  const helped = (r && r.helped) || [], hurt = (r && r.hurt) || [];
  const cols = (r && r.cols) || [];
  // строка таблицы сторон: кто, сколько воинов потерял (число и доля полосой), сколько Духа осталось
  const sideBox = (s, label, full) => {
    const L = loss(s);
    return `<div class="ln-report__side ln-report__side--${s === me ? 'me' : 'foe'}" role="row" aria-label="${esc(full)}">
      <small role="rowheader">${esc(label)}</small>
      <span class="ln-report__lost" role="cell"${L ? ` title="${num(L.lossPct)} %: ${num(L.lost)} из ${num(L.before)}"` : ''}>${L ? `<b>${num(L.lost)}</b><span class="ln-report__bar" role="img" aria-label="${num(L.lossPct)} % из ${num(L.before)}"><i style="width:${Math.max(0, Math.min(100, Number(L.lossPct) || 0))}%"></i></span>` : ''}</span>
      <span class="ln-report__mor" role="cell">${beads(S[s].morale, S[s].moraleStart)}<b>${esc(Math.max(0, S[s].morale))}</b></span>
    </div>`;
  };
  // На виду — одна причина: главная (первая в списке ведущего) из тех, что объясняют исход: при победе — «Помогло», при
  // поражении — «Помешало»; нет такой — главная из другого списка. Стоит строкой ведущего целиком: без пояснения («без
  // этого бросок остался бы за нами») не видно, чья она и что случилось. Остальные причины обеих сторон — под
  // «Подробнее». Причин нет — нет и строки.
  const lead = (won ? helped : hurt).length ? won : !won; // какой список объясняет исход: true — «Помогло»
  const top = (lead ? helped : hurt)[0];
  const causes = top ? `<li class="ln-cause ln-cause--${lead ? 'ok' : 'bad'} ln-cause--lead">${icon(lead ? 'ok' : 'bad', { size: 14 })}<b>${lead ? 'Помогло' : 'Помешало'}</b><span>${causeText(top.ru)}</span></li>` : '';
  const list = (head, rows, ok) => (rows.length ? `<div><h3>${head}</h3><ul>${rows.map((x) => li(x, ok)).join('')}</ul></div>` : '');
  const when = [b.placeRu, r && r.from && r.to && r.from !== r.to ? r.from + ' — ' + r.to : b.dateRu].filter(Boolean).join(' · ');
  const text = [r && r.textRu, r && r.endRu].filter(Boolean).join(' ');
  const more = `
    <p class="ln-report__head"><b>${esc(b.titleRu || '')}</b>${when ? `<small>${esc(when)}</small>` : ''}</p>
    ${gainsLine(b, r)}
    ${text ? `<p class="ln-report__text">${esc(text)}</p>` : ''}
    ${tale.historyRu ? `<p class="ln-report__hist">${esc(tale.historyRu)}${tale.review === 'ai_draft' ? ' <small>[проверить]</small>' : ''}</p>` : ''}
    <p class="ln-report__loss">${[me, foe].map((s) => { const L = loss(s); return L ? `${esc(s === me && own ? 'Мы' : S[s].nameRu)}: потери ${num(L.lossPct)} %, ${num(L.lost)} из ${num(L.before)}` : ''; }).filter(Boolean).join(' · ')}</p>
    ${r && r.lossRu ? `<p class="ln-report__loss">${esc(r.lossRu)}</p>` : ''}
    ${helped.length || hurt.length ? `<div class="ln-report__lists">${list(own ? 'Помогло' : 'Помогло: ' + esc(S[me].nameRu), helped, true)}${list('Помешало', hurt, false)}</div>` : ''}
    ${r && (r.worksRu || []).length ? r.worksRu.map((w) => `<p class="ln-report__loss ln-report__work">${esc(w)}</p>`).join('') : ''}
    ${cols.length ? `<div class="ln-report__cols">${cols.map((c) => `<span><b>${esc(c.nameRu)}</b><i>${icon('ok', { size: 12, title: 'Бросков выиграно' })}${esc(c.wonRolls)}</i><i>${icon('bad', { size: 12, title: 'Бросков проиграно' })}${esc(c.lostRolls)}</i>${c.shakenAtEnd ? `<i>${icon('shaken', { size: 12 })}дрогнула</i>` : ''}</span>`).join('')}</div>` : ''}
    ${b.world ? worldPart(b, r) : r && r.pursuit && r.pursuit.textRu ? `<p class="ln-report__loss">${esc(r.pursuit.textRu)}</p>` : ''}
    ${r && r.tipRu ? `<p class="ln-report__tip"><b>Совет.</b> ${esc(r.tipRu)}</p>` : ''}`;
  return `<section class="ln-report ln-report--${won ? 'won' : 'lost'}">
    <div class="ln-report__pic${st ? '' : ' is-bare'}"${st} role="img" aria-label="${esc(b.titleRu || '')}${when ? '. ' + esc(when) : ''}">
      <div class="ln-report__title"><span class="ln-report__badge">${icon(won || !own ? 'glory' : 'shaken', { size: 18 })}${!own ? 'Чужой бой' : won ? 'Победа' : 'Поражение'}</span>${r && r.endRu ? `<b class="ln-report__end">${esc(r.endRu)}</b>` : ''}</div>
    </div>
    <div class="ln-report__sides" role="table" aria-label="Потери и Дух сторон">
      <div class="ln-report__shead" role="row"><span role="columnheader"></span><em role="columnheader">Потери</em><em role="columnheader">Дух</em></div>
      ${sideBox(me, own ? 'Мы' : S[me].shortRu || S[me].nameRu, (own ? 'Мы: ' : '') + S[me].nameRu)}${sideBox(foe, S[foe].shortRu || S[foe].nameRu, S[foe].nameRu)}
    </div>
    ${causes ? `<ul class="ln-causes">${causes}</ul>` : ''}
    ${fatesLine(b, r, own)}
    ${moreHtml(more, { cls: 'ln-more' })}
  </section>
  <footer class="ln-foot">
    <div class="ln-foot__row">
      <button class="mk-btn mk-btn--secondary ln-btn" data-ln="log">Ход боя</button>
      ${again ? '<button class="mk-btn mk-btn--secondary ln-btn" data-ln="again">Ещё раз</button>' : ''}
      <button class="mk-btn mk-btn--primary ln-btn" data-ln="leave" data-auto="1">Дальше</button>
    </div>
  </footer>`;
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
