// Ратный стол (19 §12 Э5–Э7): три круга, видимая к20 с Надбавкой по строкам, Благой/Дурной знак — две кости,
// Дух бусинами, стойки, рука из 3 карт и «Держать строй»; итог (Э6) с бросками судьбы знати; просмотр чужого боя (Э7);
// «Сказание: Эшдаун, 871» (§9) — песочница вне мира. Нынешний хост без костей — прежние карты фазы в той же раме.
import { S, esc, submit, closeWindow, pushWindow, toast, countyName } from '../app.js';
import { normBattle, normReport, numRu, ROUNDS_RU, STANCE, KIND, REL } from './contract.js';
import { WEIGHTS, rng, roll, roundResult, odds, cardOf, beats } from './dice.js';
import { face, miniBanner, stanceGlyph } from './army.js';
import { artStyle, cardArt, kindArt, kindByName, sideArt, paintReady, paintIs } from './paint.js';
import { dieHtml, flyDice, countTo, burst } from '../dice.js';
import { sfx } from '../sfx.js';

const reduce = () => typeof matchMedia !== 'undefined' && matchMedia('(prefers-reduced-motion: reduce)').matches;
const still = reduce;
const FACE = new Map(); // id знатного → ключ портрета: итог боя шлёт только имя и бросок
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const sg = (n) => (n > 0 ? '+' + n : n < 0 ? '−' + Math.abs(n) : '±0');
const duh = (n) => { const a = Math.abs(n) % 100, b = a % 10; return a > 10 && a < 20 ? 'Духа' : b === 1 ? 'Дух' : b >= 2 && b <= 4 ? 'Духа' : 'Духа'; };
const other = (s) => (s === 'att' ? 'def' : 'att');
const sideOf = (b, s) => (b.sides || []).find((x) => x.side === s) || {};
const H = (html) => { const t = document.createElement('template'); t.innerHTML = html.trim(); return t.content.firstElementChild; };

// ── к20 ─────────────────────────────────────────────────────────────────────────
export function dieSvg(n, { tone = 'mine', drop = false, nat = null, size = 64 } = {}) {
  return dieHtml(n, { tone, drop, nat, size, cls: 'd20 d20--' + tone });
}
/**
 * Круг разыгрывается на глазах: кости влетают и встают → строки Надбавки ложатся по одной, сумма набегает → печать
 * итога и потери Духа. Касание лотка — сразу к итогу. Числа — от симуляции, здесь только показ.
 */
async function rollDice(root) {
  const tray = root.querySelector('.rt__tray--done'); if (!tray) return;
  const wraps = [...tray.querySelectorAll('.d20wrap[data-final]')], sums = [...tray.querySelectorAll('.rt__sum b[data-to]')];
  const cols = [...tray.querySelectorAll('.rt__dcol')].map((c) => [...c.querySelectorAll('.rt__chips .mchip')]);
  let hurry = still() || !!S.autoplay || !wraps.length;
  const wait = async (ms) => { if (!hurry && tray.isConnected) await sleep(ms); };
  if (!hurry) {
    tray.addEventListener('pointerdown', () => { hurry = true; });
    for (const b of sums) b.textContent = b.dataset.from;
    root._fly = flyDice(tray, wraps.map((w, i) => ({ slot: w, value: Number(w.dataset.final), tone: w.dataset.tone, size: Number(w.dataset.size), from: w.dataset.tone === 'mine' ? 'bottom' : 'top', delay: i * 45 })));
    await root._fly.done; root._fly = null;
    await wait(160);
    const run = sums.map((b) => Number(b.dataset.from)), n = Math.max(...cols.map((c) => c.length), 0);
    for (let i = 0; i < n; i++) {
      let any = false;
      cols.forEach((c, k) => { const m = c[i]; if (!m) return; m.classList.add('is-lit'); const v = Number(m.dataset.v || 0); if (v) { any = true; countTo(sums[k], run[k], run[k] + v, hurry ? 0 : 70); run[k] += v; } });
      if (any && !hurry) sfx('dice_tick');
      await wait(120);
    }
    await wait(150);
  }
  if (!tray.isConnected) return;
  for (const b of sums) { b.dataset.done = '1'; b.textContent = b.dataset.to; }
  cols.flat().forEach((m) => m.classList.add('is-lit'));
  const v = root.querySelector('.rt__verdict');
  if (!still() && !S.autoplay && v) {
    v.classList.add('is-fresh'); tray.classList.add('is-judged');
    sfx(v.dataset.sting);
    const g = tray.querySelector('.d20wrap .is-glory'); if (g) burst(tray, g);
  }
  // низкий экран: итог круга не должен остаться под кнопкой
  if (root.scrollHeight > root.clientHeight + 4) root.scrollTo({ top: root.scrollHeight, behavior: still() ? 'auto' : 'smooth' });
}

// ── Части стола ────────────────────────────────────────────────────────────────
const beads = (m0, start, tone, lost = 0) => {
  const m = m0 == null ? m0 : Math.max(0, m0); // Дух не уходит ниже нуля на виду: разгромленный — 0
  const n = Math.max(start || 0, m || 0, 1);
  let h = '';
  for (let i = 0; i < n; i++) h += `<i class="${i < (m || 0) ? 'on' : i < (m || 0) + lost ? 'lost' : ''}"></i>`;
  return `<span class="beads beads--${tone}" aria-label="Дух ${m} из ${n}">${h}</span><b class="beads__n">${m == null ? '?' : m}/${n}</b>`;
};
function unitChips(units, more) {
  const u = units || [];
  return u.slice(0, 4).map((x) => { const K = KIND[x.kind] || { short: 'отряд', band: '#8E8A82', ink: '#1E1A16' }; return `<span class="uchip" style="--band:${K.band};--bink:${K.ink}">${esc(K.short)}${x.men != null ? ' <b>' + numRu(x.men) + '</b>' : ''}</span>`; }).join('') + (u.length > 4 || more > 0 ? `<span class="uchip uchip--more">+${Math.max(u.length - 4, 0) + (more || 0)}</span>` : '');
}
function sideBand(s, who, live, lost = 0) {
  for (const n of [s.lead, s.lead && s.lead.co, ...(s.nobles || [])]) if (n && n.id && n.portrait) FACE.set(n.id, n.portrait);
  const tone = who === 'me' ? 'gold' : 'red';
  const l = s.lead || {};
  const nobles = (s.nobles || []).filter((n) => n.state !== 'dead' && n.name);
  const co = l.co ? ` и ${esc(l.co.name)}` : '';
  return `<section class="rt__side rt__side--${who}"><i class="rt__sbg" aria-hidden="true"${artStyle(sideArt(s.units, who === 'me'))}></i>
    <span class="rt__face rt__face--${who}">${face(l, 52, { frame: false })}${l.co ? `<span class="rt__face2">${face(l.co, 30, { frame: false })}</span>` : ''}</span>
    <div class="rt__sbody">
      <div class="rt__who">${miniBanner(s.rel || (who === 'me' ? 'mine' : 'enemy'), 16)}<b>${esc(l.name || '?')}${co}</b><span class="rt__men">${esc(s.menText || numRu(s.men))}</span></div>
      ${nobles.length ? `<div class="rt__nob">${nobles.map((n) => `<span class="rt__nf">${face(n, 28, { frame: false })}<small>${esc(n.name)}</small></span>`).join('')}</div>` : ''}
      <div class="rt__units">${unitChips(s.units, s.more)}</div>
      <div class="rt__duh"><span class="rt__duhl">Дух</span>${beads(live ? live.morale : s.morale, s.moraleStart, tone, lost)}</div>
    </div>
  </section>`;
}
function head(b) {
  const pips = ROUNDS_RU.map((r, i) => `<span class="rt__pip${i < (b.round || 0) || (b.decided && i <= b.round) ? ' is-done' : i === b.round ? ' is-on' : ''}">${i === b.round && !b.decided ? '●' : i < b.round ? '●' : '○'} ${r}</span>`).join('');
  const marks = [b.terrain && b.terrain.id !== 'plain' ? `<span class="rt__mark">⛰ ${esc(b.terrain.ru)}</span>` : '', b.estimate ? '<span class="rt__mark">числа — [оценка]</span>' : '', b.river ? '<span class="rt__mark">≈ переправа</span>' : '', b.fort ? '<span class="rt__mark">▥ стан</span>' : ''].join('');
  return `<header class="rt__head"><div class="rt__title"><b>${esc(b.title || 'Битва')}</b><small>${esc(b.date || '')}${b.endsOn && b.endsOn !== b.date ? ' · до ' + esc(b.endsOn) : ''}</small></div>
    <div class="rt__pips">${pips}${marks}</div>
    <button class="rt__help" data-tb="help" aria-label="Как играть">?</button></header>`;
}
const chips = (list) => list.filter((m) => m && m.v).map((m) => `<span data-v="${m.sign ? 0 : m.v}" class="mchip${m.sign ? ' mchip--sign' : ''}${m.v < 0 ? ' is-neg' : ''}">${esc(m.ru)}${m.sign ? '' : ' ' + sg(m.v)}</span>`).join('');
// Разведка (19 §6): враг уже выбрал карту этого круга — та же карта и будет сыграна
function scoutHtml(e) {
  if (!e || !e.known) return '';
  const C = e.id ? { ...cardOf(e.id), ...e } : e;
  const st = C.stance || e.stance;
  return `<span class="rt__scout">${stanceGlyph(st, 14)}<small>Разведка: враг играет</small><b>«${esc(C.nameRu || (STANCE[st] || {}).ru || '?')}»</b></span>`;
}
// Шанс — печатью посреди сукна: дуга, число, слово. Взята карта — печать показывает шанс с ней.
function ring(ch, word, lo, hi) {
  return `<span class="rt__ring" style="--p:${ch}"><small>Шанс </small><b>${ch} %</b></span>${word ? `<em class="rt__fc">${esc(word)}${lo != null ? ` <span>(${lo}–${hi})</span>` : ''}</em>` : ''}`;
}
function info(b, picked) {
  const c = picked && [...(b.hand || []), b.base].find((x) => x && x.id === picked);
  if (!c) return '<span>Возьмите карту и бросьте кости. У кого кость с Надбавкой больше — за тем и круг.</span>';
  const C = { ...cardOf(c.id), ...c };
  return `<span><b>${esc(C.nameRu)}</b> ${esc(C.textRu || '')}</span><small>${[C.condRu ? (c.ok === false ? '✗ ' : '✓ ') + esc(C.condRu) : '', C.from ? 'от: ' + esc(C.from) : '', C.src ? `${C.rel ? `<i class="relchip relchip--${esc(C.rel)}">${esc(C.rel)}</i> ` : ''}${esc(C.src)}` : ''].filter(Boolean).join(' · ')}</small>`;
}
function trayPick(b, tip, picked) {
  const me = sideOf(b, b.me), foe = sideOf(b, other(b.me));
  const ch = b.chance;
  const col = (s, tone, name) => `<div class="rt__dcol rt__dcol--${tone}"><small class="rt__dl${s.tendency && tone === 'foe' ? ' rt__tend' : ''}">${s.tendency && tone === 'foe' ? `${stanceGlyph(s.tendency.id, 14)}<span>${esc(s.tendency.ru)}</span>` : name}</small>${dieSvg(null, { tone, size: 74 })}<div class="rt__chips">${chips(s.mods || []) || '<span class="mchip is-zero">Надбавка ±0</span>'}</div>${tone === 'foe' ? scoutHtml(b.enemyCard) : ''}</div>`;
  return `<section class="rt__tray rt__tray--pick${paintIs('tx-table') ? ' is-painted' : ''}">
    ${col(me, 'mine', 'Мы')}
    <div class="rt__mid" data-mid>${ch != null ? ring(ch, b.forecast, b.chanceLo, b.chanceHi) : '<div class="rt__vs">против</div>'}</div>
    ${col(foe, 'foe', 'Враг')}
  </section>
  <section class="rt__info${tip && !picked ? ' rt__tip' : ''}" data-info aria-live="polite">${tip && !picked ? esc(tip) : info(b, picked)}</section>`;
}
function trayRound(b, r) {
  const me = b.me, fo = other(me);
  const tone = (s) => (s === me ? 'mine' : 'foe');
  const col = (s) => {
    const dice = (r.dice && r.dice[s]) || [r.kept[s]];
    const kept = r.kept[s];
    let keptShown = false;
    const ds = dice.map((v) => { const isKept = v === kept && !keptShown; if (isKept) keptShown = true; const size = isKept ? 100 : 48; return `<span data-final="${v}" data-tone="${tone(s)}" data-size="${size}" class="d20wrap">${dieSvg(v, { tone: tone(s), drop: !isKept, nat: isKept ? (r.nat && r.nat[s]) : null, size })}</span>`; }).join('');
    const parts = (r.modParts && r.modParts[s]) || [];
    const sign = r.sign && r.sign[s] ? [{ ru: (r.sign[s] > 0 ? '✦ Благой знак' : '✧ Дурной знак') + ((r.sign[s + 'Why'] || [])[0] ? ': ' + r.sign[s + 'Why'][0].replace(/^Стойка: /, '') : ''), v: r.sign[s], sign: true }] : [];
    const card = r.cardsRu && r.cardsRu[s] ? `<span class="rt__card">${stanceGlyph(r.stances && r.stances[s], 13)} ${esc(r.cardsRu[s])}</span>` : r.cards && r.cards[s] ? `<span class="rt__card">${stanceGlyph(r.stances && r.stances[s], 13)} ${esc(cardOf(r.cards[s]).nameRu)}</span>` : '';
    const natTxt = r.nat && r.nat[s] === 'glory' ? '<span class="rt__nat rt__nat--glory">Слава!</span>' : r.nat && r.nat[s] === 'rout' ? '<span class="rt__nat rt__nat--rout">Смятение</span>' : '';
    return `<div class="rt__dcol rt__dcol--${tone(s)}${r.winner === s ? ' is-winner' : r.winner ? ' is-loser' : ''}"><small class="rt__dl">${s === me ? 'Мы' : 'Враг'}</small>${card}<div class="rt__dice">${ds}</div>${natTxt}
      <div class="rt__sum"><small>${kept} ${sg(r.mod[s]).replace('±0', '+ 0')} =</small> <b data-from="${kept}" data-to="${r.total[s]}">${r.total[s]}</b></div>
      <div class="rt__chips">${chips(sign)}${chips(parts.length ? parts : [{ ru: 'Надбавка', v: r.mod[s] }])}</div></div>`;
  };
  const lost = r.dmg ? r.dmg[me] : 0, dealt = r.dmg ? r.dmg[fo] : 0, diff = Math.abs(r.total[me] - r.total[fo]);
  const out = r.winner === me ? 'win' : r.winner === fo ? 'loss' : 'draw';
  const word = { win: 'Круг за нами', loss: 'Круг за врагом', draw: 'Ничья' }[out];
  // цена круга: кто сколько Духа потерял; потерять могут и оба (Смятение)
  const foeLoss = dealt ? `<b class="good">враг теряет ${dealt} ${duh(dealt)}</b>` : '', ourLoss = lost ? `<b class="bad">мы теряем ${lost} ${duh(lost)}</b>` : '';
  const verdict = out === 'draw' ? '<b>оба теряют по 1</b>' : (out === 'win' ? [foeLoss, ourLoss] : [ourLoss, foeLoss]).filter(Boolean).join(', ') || '<b>никто не дрогнул</b>';
  const sting = out === 'win' ? (dealt >= 4 || (r.nat && r.nat[me] === 'glory') ? 'band_great' : 'band_ok') : out === 'loss' ? 'band_fail' : 'band_hard';
  return `<section class="rt__tray rt__tray--done${paintIs('tx-table') ? ' is-painted' : ''}" data-round="${r.n}">
    ${col(me)}<div class="rt__vs">против</div>${col(fo)}
  </section>
  <section class="rt__verdict rt__verdict--${out}" data-sting="${sting}" role="status" aria-live="polite">
    <span class="rt__vic" aria-hidden="true">${VIC[out]}</span>
    <div class="rt__vt"><b class="rt__big">${word}</b><span class="rt__cost"><span>${r.total[me]} против ${r.total[fo]}${diff ? ' · перевес ' + diff : ''}</span>${verdict}</span>${(r.events || []).length ? `<small class="rt__ev">${esc(r.events.join(' · '))}</small>` : ''}</div>
  </section>
  ${(b.rounds || []).length > 1 ? `<div class="rt__log">${b.rounds.map((x) => `<span class="${x.winner === me ? 'is-win' : x.winner ? 'is-loss' : ''}"><small>${esc(x.ru)}</small>${x.winner === me ? '▲' : x.winner ? '▼' : '='} ${x.total[me]} : ${x.total[fo]}</span>`).join('')}</div>` : ''}`;
}
// Печати итога: у победы, поражения и ничьей своя форма, не только цвет
const VIC = {
  win: '<svg viewBox="0 0 48 48"><path d="M24 4 42 10v12c0 11-7 18-18 23C13 40 6 33 6 22V10z" fill="currentColor"/><path d="M24 9v30M11 20h26" stroke="var(--vk)" stroke-width="4"/><circle cx="24" cy="20" r="6" fill="currentColor" stroke="var(--vk)" stroke-width="3"/></svg>',
  loss: '<svg viewBox="0 0 48 48"><path d="M21 5 6 10v12c0 9 5 15.500 12 20l2-9-5-7 7-7-4-6zM26 4l16 6v12c0 11-7 18-17 23l-2-1 3-11-5-7 7-7-5-7z" fill="currentColor"/></svg>',
  draw: '<svg viewBox="0 0 48 48"><path d="M8 8l24 26M40 8 16 34M10 40l8-8M38 40l-8-8M9 31l9 9M39 31l-9 9" fill="none" stroke="currentColor" stroke-width="4.500" stroke-linecap="round"/></svg>',
};
function handHtml(b, picked) {
  if (b.legacy) {
    return `<section class="rt__hand rt__hand--legacy">${(b.hand || []).map((c) => `<button class="tcard tcard--legacy${picked === c.id ? ' is-up' : ''}" data-tb="pick" data-card="${esc(c.id)}"${b.played ? ' disabled' : ''}>
      <span class="tcard__v">${esc(c.value > 0 ? '+' + c.value : String(c.value))}</span><b class="tcard__n">${esc(c.nameRu)}</b><small class="tcard__t">${esc(c.condRu || '')}</small><span class="tcard__fx">к перевесу</span></button>`).join('')}</section>`;
  }
  const card = (c, small) => {
    const C = { ...cardOf(c.id), ...c };
    const st = C.stance; const S2 = st ? STANCE[st] : null;
    const ch = C.preview && C.preview.chance != null ? C.preview.chance : null;
    const up = ch != null && b.chance != null ? ch - b.chance : 0;
    return `<button class="tcard${small ? ' tcard--base' : ''} tcard--${esc(st || 'none')}${picked === c.id ? ' is-up' : ''}" data-tb="pick" data-card="${esc(c.id)}"${c.ok === false || b.decided ? ' disabled' : ''}>
      <span class="tcard__art" aria-hidden="true"${artStyle(cardArt(c.id, st))}></span>
      <span class="tcard__band">${stanceGlyph(st, 14)}<em>${esc(S2 ? S2.ru : 'вне стоек')}</em></span>
      <b class="tcard__n">${esc(C.nameRu)}</b>
      <span class="tcard__fx">${esc(C.textRu || '')}</span>
      ${ch != null ? `<span class="tcard__foot"><small>шанс</small><b class="tcard__ch">${ch} %</b>${up ? `<i class="${up > 0 ? 'up' : 'down'}">${up > 0 ? '▲' : '▼'}</i>` : ''}</span>` : ''}
    </button>`;
  };
  return `<section class="rt__hand"><div class="rt__fan">${(b.hand || []).map((c) => card(c, false)).join('')}</div>${b.base ? card(b.base, true) : ''}</section>`;
}
// «Карты в бою»: значение партии (ведущий отдаёт его в каждом состоянии); S.ui.cardBattles бывает лишь на стенде
function cardMode() { const m = (S.ui && S.ui.cardBattles) || (S.st && S.st.cardBattles); return m === 'all' || m === 'never' ? m : 'big'; }
const hit = (r, side) => (r && r.dmg && r.dmg[side]) || 0; // сколько Духа сбито в этом круге
function foot(b, state) {
  if (state === 'result') return `<footer class="rt__foot"><button class="mk-btn mk-btn--primary mk-btn--block" data-tb="next" data-auto="1">${b.decided || b.winner ? 'Итог битвы' : 'Дальше · ' + (ROUNDS_RU[(b.round || 0)] || '')}</button></footer>`;
  if (state === 'view') return `<footer class="rt__foot"><button class="mk-btn mk-btn--primary mk-btn--block" data-tb="skip" data-auto="1">Пропустить</button></footer>`;
  if (state === 'viewdone') return `<footer class="rt__foot"><button class="mk-btn mk-btn--primary mk-btn--block" data-tb="close" data-auto="1">Закрыть</button></footer>`;
  const setting = cardMode();
  return `<footer class="rt__foot">
    <button class="mk-btn mk-btn--primary rt__roll" data-tb="roll" disabled>Бросить кости</button>
    <button class="mk-btn mk-btn--secondary" data-tb="auto" data-auto="1" title="Полководец выберет карту и бросит кости за вас — только в этом круге">Этот круг — полководцу</button>
    ${b.canRetreat ? '<button class="mk-btn mk-btn--secondary" data-tb="retreat">Отступить</button>' : '<button class="mk-btn mk-btn--secondary" data-tb="later" title="Закрыть стол; время стоит. Когда пустите его, круг сыграет полководец">Позже · к карте</button>'}
    <button class="mk-btn mk-btn--secondary rt__set" data-tb="setting" aria-label="Карты в бою">Карты в бою: ${{ big: 'Крупные', all: 'Все', never: 'Никогда' }[setting] || 'Крупные'} ▾</button>
  </footer>`;
}

// ── Окно стола ──────────────────────────────────────────────────────────────────
/**
 * drv — откуда берётся бой: { get() → контракт-бой | null, play(card) → bool, local } (живой хост, стенд, сказание).
 * opts — { tale: шаги-подсказки, history: «Как было» }.
 */
export function tableNode(drv, opts = {}) {
  const root = H(`<article class="rtable${drv.local ? ' is-local' : ''}" role="dialog" aria-label="Ратный стол"></article>`);
  let b = null, picked = null, state = 'pick', idle = 0, busy = false;
  const live = (s) => ({ morale: sideOf(b, s).morale });
  const fit = () => { if (root.isConnected) root.classList.toggle('is-tight', root.scrollHeight > root.clientHeight + 2); };
  const paint = () => {
    const me = sideOf(b, b.me), foe = sideOf(b, other(b.me));
    const last = state === 'result' ? b.rounds[b.rounds.length - 1] : null;
    root.dataset.state = state;
    root.classList.toggle('is-legacy', !!b.legacy);
    const tip = opts.tale && state === 'pick' ? (opts.tale[b.round] || '') : '';
    root.innerHTML = head(last ? { ...b, round: last.n, decided: false } : b) + sideBand(foe, 'foe', live(foe.side), hit(last, foe.side)) + (last ? trayRound(b, last) : b.legacy ? trayLegacy(b) : trayPick(b, tip, picked)) + sideBand(me, 'me', live(me.side), hit(last, me.side))
      + (state === 'pick' ? handHtml(b, picked) : opts.history && b.winner && state === 'result' ? `<section class="rt__hist">${opts.history}</section>` : '<section class="rt__hand rt__hand--rest"></section>') + foot(b, state);
    const rb = root.querySelector('[data-tb=roll]'); if (rb) rb.disabled = !picked;
    // не влезает в экран — убираем второстепенное (отряды, имена знати), чтобы рука и кнопка были видны без прокрутки
    root.classList.remove('is-tight'); if (root.isConnected) fit(); else requestAnimationFrame(fit);
  };
  const load = async () => { b = await drv.get(); if (!b) return false; return true; };
  const doPlay = async (card) => {
    if (busy) return; busy = true;
    try {
      const n0 = (b.rounds || []).length;
      const ok = await drv.play(card, b);
      if (!ok) { busy = false; return; }
      if (b.legacy && !drv.local) { closeWindow(); return; }
      const nb = await drv.get();
      if (!nb) { // бой решён и снят с карты: итог придёт свитком
        b = { ...b, decided: true, winner: b.winner || '?' };
        state = 'result'; paint();
        { const v = root.querySelector('.rt__verdict'); if (v) v.remove(); }
        root.querySelector('.rt__tray').outerHTML = `<section class="rt__tray"><div class="rt__res"><span class="rt__big">Бой решён</span><small>Итог — в свитке</small></div></section>`;
        return;
      }
      b = nb;
      if ((b.rounds || []).length > n0) {
        // итог круга (Надбавка, суммы, приговор, Дух) открывается, когда кости встали (dice-reveal-before-stop)
        state = 'result'; picked = null; root.classList.add('is-settling'); paint();
        await rollDice(root);
        root.classList.remove('is-settling');
        root.querySelectorAll('.beads').forEach((x) => x.classList.add('is-pulse'));
        if (S.autoplay) { await sleep(500); const nx = root.querySelector('[data-tb=next]'); if (nx) nx.click(); }
      } else { state = 'pick'; picked = null; paint(); }
    } finally { busy = false; }
  };
  root.addEventListener('click', async (ev) => {
    const el = ev.target.closest('[data-tb]'); if (!el || el.disabled) return;
    ev.stopPropagation(); idle = 0;
    const k = el.dataset.tb;
    if (k === 'pick') {
      if (picked === el.dataset.card) { await doPlay(picked); return; }
      picked = el.dataset.card; sfx('dice_pick');
      if (!b.legacy) { // печать шанса и строка под лотком — уже с этой картой
        const c = [...(b.hand || []), b.base].find((x) => x && x.id === picked), ch = c && c.preview && c.preview.chance;
        const mid = root.querySelector('[data-mid]'), inf = root.querySelector('[data-info]');
        if (mid && ch != null) mid.innerHTML = ring(ch, 'с этой картой');
        if (inf) { inf.classList.remove('rt__tip'); inf.innerHTML = info(b, picked); }
      }
      root.querySelectorAll('.tcard').forEach((c) => c.classList.toggle('is-up', c.dataset.card === picked));
      const rb = root.querySelector('[data-tb=roll]'); if (rb) { rb.disabled = false; rb.textContent = b.legacy ? 'Сыграть карту' : 'Бросить кости'; }
      return;
    }
    if (k === 'roll' && picked) { await doPlay(picked); return; }
    if (k === 'auto') { await doPlay('auto'); return; }
    if (k === 'retreat') { await doPlay('retreat'); return; }
    // «Позже»: стол закрыт, время стоит — видно печать битвы на карте; круг сыграет полководец, когда пустите время
    if (k === 'later') { if (!drv.local) S.holdAfterWin = true; closeWindow(); if (!drv.local && b && b.county && S.map) S.map.focusId(b.county, { ms: 300 }); return; }
    if (k === 'setting') {
      // «Карты в бою» меняет правила партии (команда 62 в журнале), поэтому её значение — у ведущего (st.cardBattles);
      // на стенде без ведущего — своё, в S.ui
      const order = ['big', 'all', 'never']; const nx = order[(order.indexOf(cardMode()) + 1) % 3];
      if (drv.local) S.ui.cardBattles = nx;
      else {
        if (S.st) S.st.cardBattles = nx;
        S.host.submit({ kind: 'set_card_battles', mode: nx }).then((r) => { if (r && r.status === 'rejected') S.host.submit({ kind: 'set_auto_battle', on: nx === 'never' }); }).catch(() => {});
      }
      el.textContent = 'Карты в бою: ' + { big: 'Крупные', all: 'Все', never: 'Никогда' }[nx] + ' ▾'; return;
    }
    if (k === 'help') { toast('Выберите карту и бросьте кости: к20 + Надбавка. Стойка, что бьёт стойку врага, даёт Благой знак — две кости, берётся большая. Проигравший круг теряет Дух; Дух 0 — строй сломлен.', 'info', null, { ms: 9000 }); return; }
    if (k === 'next') {
      if (root._fly) { root._fly.skip(); return; } // второе касание, пока кость летит, — к итогу круга, а не мимо него
      if (b.decided || b.winner) { closeWindow(); if (drv.report) { const rep = drv.report(b); if (rep) pushWindow({ kind: 'battle_report', mode: 'pause', title: rep.title, rep }); } return; }
      state = 'pick'; picked = null; paint();
      if (S.autoplay) { const a = root.querySelector('[data-tb=auto]'); setTimeout(() => a && a.click(), 200); }
    }
  });
  // 20 с бездействия — «Этот круг — полководцу?»
  const iv = setInterval(() => { if (!root.isConnected) { clearInterval(iv); return; } if (state === 'pick' && ++idle === 20) { const a = root.querySelector('[data-tb=auto]'); if (a) a.classList.add('is-nudge'); } }, 1000);
  return { root, async start() { if (!(await load())) return false; await paintReady; state = b.decided ? 'result' : 'pick'; if (b.decided && !(b.rounds || []).length) state = 'pick'; paint(); return true; } };
}
function trayLegacy(b) {
  const ch = b.chance;
  return `<section class="rt__tray rt__tray--legacy"><div class="rt__res"><small class="rt__dl">${esc(b.roundRu || '')}${b.roundEnds ? ' · до ' + esc(b.roundEnds) : ''}</small>
    ${ch != null ? `<b class="rt__big">Шанс ${ch} %</b>${b.forecast ? ` · ${esc(b.forecast)}` : ''}<span class="rt__bar"><i style="width:${ch}%"></i></span>` : ''}
    <small class="rt__rule">${b.played ? 'Карта этой фазы сыграна — бой идёт сам.' : 'Карта добавит или отнимет перевес в этой фазе.'}</small></div></section>`;
}

// ── Драйверы ───────────────────────────────────────────────────────────────────
export function liveDriver(id) {
  return {
    local: false,
    async get() {
      const list = await S.host.query('battles', {});
      const raw = (list || []).find((x) => x.id === id) || null;
      if (!raw) return null;
      return normBattle(raw, { war: S.st.war, dateText: S.st.dateText, cardName: (x) => cardOf(x).nameRu });
    },
    async play(card, b) {
      return submit({ kind: 'battle_card', battle: id, phase: b.legacy ? b.phase : b.round, card }, card === 'auto' ? 'Бой доверен полководцу' : card === 'retreat' ? 'Войско отступает' : b.legacy ? 'Карта сыграна' : '');
    },
  };
}
// Песочница: бой целиком в памяти, кости честные (стенд и сказание)
export function localDriver(b, { report } = {}) {
  return {
    local: true,
    async get() { return b; },
    async play(card) { playRound(b, card); return true; },
    report: report || ((x) => sandboxReport(x)),
  };
}

// ── Окна ────────────────────────────────────────────────────────────────────────
export async function battleWindow(e) {
  const id = Number(e.battle);
  const fxb = S.war && S.war.fx ? S.war.fx.battles.find((x) => x.id === id) : null;
  const drv = fxb ? localDriver(fxb) : liveDriver(id);
  const t = tableNode(drv);
  if (!(await t.start())) return null;
  return t.root;
}

export async function logWindow(e) {
  const raw = await S.host.query('battle_log', { from: e.from });
  if (!raw || raw.error) return null;
  const log = normBattle({ ...raw, hand: [], sides: raw.sides || [] }, { cardName: (x) => cardOf(x).nameRu });
  const b = { ...log, round: 0, hand: [], decided: false, me: log.me || 'att', rounds: [], date: log.date };
  for (const s of b.sides) { s.morale = s.moraleStart != null ? s.moraleStart : s.morale; }
  await paintReady;
  const root = H('<article class="rtable rtable--view" role="dialog" aria-label="Просмотр боя"></article>');
  let k = 0, stop = false;
  const paint = (done) => {
    const me = sideOf(b, b.me), foe = sideOf(b, other(b.me));
    const r = b.rounds[b.rounds.length - 1];
    root.innerHTML = head({ ...b, round: Math.min(2, k), decided: done }) + sideBand(foe, 'foe', { morale: foe.morale }, hit(r, foe.side)) + (r ? trayRound(b, r) : `<section class="rt__tray"><div class="rt__res"><span class="rt__big">Войска сходятся…</span><small>${esc(log.src || '')}</small></div></section>`) + sideBand(me, 'me', { morale: me.morale }, hit(r, me.side))
      + `<section class="rt__hist">${done ? `<p><b>${esc(log.outcomeRu || '')}</b></p>${log.pursuit ? `<p>${esc(log.pursuit.textRu || '')}</p>` : ''}${(log.fates || []).map((f) => `<p class="fate">${esc(f.name)} — <b>${(f.roll || []).join(' / ')}</b> — ${esc(f.textRu || f.fate)}</p>`).join('')}<p class="note">${esc(log.src || '')}</p>` : '<p class="note">Враги и союзники воюют по тем же правилам: те же к20, Надбавка и Дух.</p>'}</section>`
      + foot(b, done ? 'viewdone' : 'view');
  };
  const apply = (r) => { b.rounds.push(r); if (r.moraleAfter) for (const s of b.sides) s.morale = r.moraleAfter[s.side]; k = r.n + 1; };
  root.addEventListener('click', (ev) => {
    const el = ev.target.closest('[data-tb]'); if (!el) return; ev.stopPropagation();
    if (el.dataset.tb === 'skip') { stop = true; while (b.rounds.length < log.rounds.length) apply(log.rounds[b.rounds.length]); if (root._fly) root._fly.skip(); root.classList.remove('is-settling'); paint(true); }
    if (el.dataset.tb === 'close') closeWindow();
    if (el.dataset.tb === 'help') toast('Просмотр: круги проигрываются сами. «Пропустить» — сразу к итогу.', 'info');
  });
  paint(false);
  (async () => {
    await sleep(reduce() ? 300 : 1200);
    for (const r of log.rounds) {
      if (stop || !root.isConnected) return;
      apply(r); root.classList.add('is-settling'); paint(false); await rollDice(root); if (stop) return; root.classList.remove('is-settling'); await sleep(reduce() ? 900 : 1700);
    }
    if (!stop && root.isConnected) paint(true);
  })();
  return root;
}

const clampPct = (x) => Math.max(3, Math.min(100, Math.round(x)));
// Э6. Свиток итога
export function reportNode(e) {
  const rep = e.rep ? e.rep : normReport(e);
  const me = rep.me || (S.war && S.war.lastMe) || 'att';
  const mine = rep.legacy ? rep.sides.find((s) => s.side === 'me') : rep.sides.find((s) => s.side === me);
  const foe = rep.legacy ? rep.sides.find((s) => s.side === 'foe') : rep.sides.find((s) => s.side !== me);
  const days = rep.days ? `Битва шла ${rep.days} ${rep.days % 10 === 1 && rep.days % 100 !== 11 ? 'день' : rep.days % 10 >= 2 && rep.days % 10 <= 4 && (rep.days % 100 < 12 || rep.days % 100 > 14) ? 'дня' : 'дней'}${rep.from && rep.to && rep.from !== rep.to ? ' (' + rep.from + ' — ' + rep.to + ')' : ''}` : rep.daysText ? 'Битва длилась ' + rep.daysText : '';
  const sum = (s, k) => (s && s.units || []).reduce((n, u) => n + (u.before != null && u[k] != null ? u[k] : 0), 0);
  const unitRows = (s) => (s && s.units || []).filter((u) => u.before != null).map((u) => {
    const p = u.after != null && u.before ? clampPct(100 * u.after / u.before) : 100, kind = u.kind || kindByName(u.nameRu);
    return `<li class="rrow"><span class="rrow__art" aria-hidden="true"${kind ? artStyle(kindArt(kind)) : ''}></span><span class="rrow__t"><b>${esc(u.nameRu)}</b><span class="rrow__bar"><i style="width:${p}%"></i></span></span><span class="rrow__n">${numRu(u.before)} <i>→</i> <b>${u.after == null ? '?' : numRu(u.after)}</b>${u.scattered ? `<small>${numRu(u.scattered)} разбежались</small>` : ''}</span></li>`;
  }).join('');
  const army = (s, name, cls, none) => { const rows = unitRows(s), a = sum(s, 'before'), z = sum(s, 'after'); return `<section class="rside rside--${cls}"><h4>${name}${s && s.lossPct != null ? `<span>потери <b>${s.lossPct} %</b></span>` : ''}</h4>${rows ? `${s.units.length > 1 && a ? `<p class="rside__sum">${numRu(a)} <i>→</i> <b>${numRu(z)}</b> <small>человек</small></p>` : ''}<ul>${rows}</ul>` : `<p class="rreport__note">${none}</p>`}</section>`; };
  const FATE = { ok: 'цел', wounded: 'ранен', dead: 'пал', captured: 'в плену', fled: 'бежал' };
  const FIC = { ok: '<path d="m4 12 5 5L20 6"/>', wounded: '<path d="M12 3s6.500 7.300 6.500 11.500a6.500 6.500 0 0 1-13 0C5.500 10.300 12 3 12 3z"/>', dead: '<path d="M12 3v18M6 8.500h12"/>', captured: '<path d="M5 4v16M12 4v16M19 4v16M3 8h18M3 16h18"/>', fled: '<path d="M4 12h15M13 6l6 6-6 6"/>' };
  const fateRow = (f) => `<li class="fate fate--${esc(f.fate)}"><span class="fate__f">${FACE.has(f.id) ? face({ id: f.id, name: f.name, portrait: FACE.get(f.id) }, 40, { frame: false }) : `<b>${esc(String(f.name || '?')[0])}</b>`}</span><span class="fate__n"><b>${esc(f.name)}</b>${f.textRu && /\(/.test(f.textRu) ? `<small>${esc(f.textRu.replace(/^[^(]*/, ''))}</small>` : ''}</span><span class="fate__d">${(f.roll || []).map((v) => dieSvg(v, { tone: 'mine', size: 36 })).join('')}</span><span class="fate__w"><svg viewBox="0 0 24 24" aria-hidden="true">${FIC[f.fate] || FIC.ok}</svg>${esc(FATE[f.fate] || f.fate)}</span></li>`;
  const fateList = (s, name) => (s && (s.fates || []).length ? `<h5>${name}</h5><ul class="rreport__fates">${s.fates.map(fateRow).join('')}</ul>` : '');
  const fates = fateList(mine, 'Наши') + fateList(foe, 'Враги');
  const roundsStrip = (rep.rounds || []).map((r) => { const w = r.winner === me ? 'win' : r.winner ? 'loss' : 'draw'; return `<span class="rstrip rstrip--${w}"><small>${esc(r.ru)}</small><b>${r.total[me]} : ${r.total[other(me)]}</b><em>${{ win: '▲ за нами', loss: '▼ за врагом', draw: '= ничья' }[w]}</em></span>`; }).join('');
  const P = rep.pursuit, gain = (v, name) => `<span class="rgain${v > 0 ? ' is-up' : v < 0 ? ' is-down' : ''}"><b>${sg(v || 0)}</b><small>${name}</small></span>`;
  const el = H(`<article class="win mk-vellum rreport ${rep.won ? 'win--good' : 'win--bad'}"></article>`);
  const fill = () => {
    el.innerHTML = `<header class="rhero"${artStyle(rep.won ? (paintIs('res-field-held') ? ['res-field-held'] : ['pl-867-02-shieldwall', '30% 26%', 118]) : (paintIs('res-field-lost') ? ['res-field-lost'] : ['pl-867-04-york', '60% 40%', 112]))}>
      <div class="win__kicker">Итог битвы · ${esc(rep.to || rep.from || S.st.dateText)}</div>
      <h2 class="win__title"><b>${rep.won ? 'Победа' : 'Поражение'}</b><span>${esc(rep.title || 'Битва')}</span></h2></header>
    <div class="rreport__in">
    ${rep.textRu ? `<p class="win__text">${esc(rep.textRu)}</p>` : ''}
    <div class="rgains">${gain(rep.score, 'перевес в войне')}${gain(rep.prestige, 'престиж')}</div>
    ${roundsStrip ? `<div class="rreport__rounds">${roundsStrip}</div>` : ''}
    ${days ? `<p class="rreport__days">${esc(days)}${rep.chance != null ? `. Шанс был ${rep.chance} %${rep.forecast ? ' — «' + esc(rep.forecast) + '»' : ''}` : ''}</p>` : ''}
    ${army(mine, 'Наше войско', 'me', 'Счёта нет')}
    ${army(foe, 'Враг', 'foe', 'Числа врага известны лишь по молве')}
    ${fates ? `<section class="rfates"><h4>Судьбы знати</h4>${fates}</section>` : ''}
    ${P ? `<div class="rreport__pursuit${P.ok ? ' is-ok' : ''}">${P.roll ? dieSvg(P.roll, { tone: 'mine', size: 44 }) : ''}<span><b>Погоня</b> ${esc(String(P.textRu || '').replace(/^Погоня\s+/, ''))}</span></div>` : ''}
    ${(rep.factors || []).length ? `<ul class="factors">${rep.factors.map((f) => '<li>' + esc(f) + '</li>').join('')}</ul>` : ''}
    </div>
    <div class="win__actions"><button class="mk-btn mk-btn--primary mk-btn--block" data-act="win-close" data-auto="1"><span class="btn__label">Дальше</span></button></div>`;
  };
  fill(); paintReady.then(() => { if (!el.querySelector('.rhero').style.backgroundImage) fill(); });
  if (!S.autoplay) setTimeout(() => { if (el.isConnected) sfx(rep.won ? 'band_great' : 'band_fail'); }, 250);
  return el;
}

// ── Песочница: розыгрыш круга по правилам §5 ─────────────────────────────────────
const FOE_DECK = ['base_push', 'lid_charge', 'shield_wall', 'sortie', 'arrow_rain', 'hold_line', 'hold_field', 'base_flank'];
const R = rng();
const pick = (arr) => arr[Math.floor(R() * arr.length)];
function aiCard(b, side) {
  const s = sideOf(b, side);
  const deck = (side === b.me ? b._myDeck : b._foeDeck) || FOE_DECK;
  let ok = deck.map(cardOf).filter((c) => !c.rounds || c.rounds.includes(b.round));
  if (!ok.length) ok = [cardOf('hold_line')];
  const pref = s.tendency && s.tendency.id;
  const w = ok.flatMap((c) => (c.stance === pref ? [c, c] : [c]));
  return pick(w);
}
function deal(b) {
  const deck = (b._myDeck || ['shield_wall', 'base_push', 'base_flank', 'two_divisions', 'hold_field', 'run_down', 'rally']).filter((id) => { const c = cardOf(id); return !c.rounds || c.rounds.includes(b.round); });
  const hand = [];
  const pool = deck.slice();
  while (hand.length < 3 && pool.length) hand.push(pool.splice(Math.floor(R() * pool.length), 1)[0]);
  b.hand = hand.map((id) => ({ id, ...cardOf(id), ok: true }));
  b.base = { id: 'hold_line', ...cardOf('hold_line') };
  previews(b);
}
function oddsFor(b, extraMe = 0, signMe = 0, nowMe = 0) {
  const me = b.me; const att = sideOf(b, 'att'), def = sideOf(b, 'def');
  const mods = [0, 1, 2].map((r) => [att.modTotal || 0, def.modTotal || 0]);
  const signs = [[0, 0], [0, 0], [0, 0]];
  const ix = me === 'att' ? 0 : 1;
  mods[b.round][ix] += extraMe; signs[b.round][ix] = signMe;
  const mA = (att.morale || 1) + (me === 'att' ? nowMe : 0), mD = (def.morale || 1) + (me === 'def' ? nowMe : 0);
  const p = odds({ mods, signs, mA, mD, from: b.round, holdField: b._holdField || null, skirmish: b.skirmish });
  return Math.round(100 * (me === 'att' ? p : 1 - p));
}
function previews(b) {
  b.chance = oddsFor(b); b.chanceLo = Math.max(1, b.chance - 8); b.chanceHi = Math.min(99, b.chance + 8);
  b.forecast = b.chance >= 65 ? 'Перевес' : b.chance >= 45 ? 'Равные силы' : 'Перевес у врага';
  for (const c of [...(b.hand || []), b.base].filter(Boolean)) { const C = cardOf(c.id); c.preview = { chance: oddsFor(b, C.roll || 0, C.sign || 0, C.now || 0) }; }
}
export function playRound(b, cardId) {
  if (b.decided) return;
  const me = b.me, fo = other(me);
  const r = b.round, weight = b.skirmish ? 2 : WEIGHTS[r];
  if (cardId === 'retreat') { b.decided = true; b.winner = fo; b.retreated = true; b.rounds.push({ n: r, ru: ROUNDS_RU[r], weight, cards: {}, stances: {}, sign: {}, dice: { [me]: [1], [fo]: [1] }, kept: { [me]: 0, [fo]: 0 }, mod: { [me]: 0, [fo]: 0 }, total: { [me]: 0, [fo]: 0 }, winner: fo, dmg: { [me]: 0, [fo]: 0 }, nat: {}, events: ['Войско отступило'], textRu: 'Войско отступило' }); return; }
  const mineC = cardId === 'auto' ? aiCard(b, me) : cardOf(cardId);
  const foeC = b._foeScript && b._foeScript[r] ? cardOf(b._foeScript[r]) : aiCard(b, fo);
  const C = { [me]: mineC, [fo]: foeC };
  const sign = { att: 0, def: 0, attWhy: [], defWhy: [] };
  for (const s of ['att', 'def']) {
    const o = other(s);
    if (beats(C[s].stance, C[o].stance) && !(C[o].noFoeStance2 && r === 1)) { sign[s] += 1; sign[s + 'Why'].push(`Стойка: ${STANCE[C[s].stance].ru} бьёт ${STANCE[C[o].stance].ru}`); }
    if (C[s].sign) { sign[s] += C[s].sign; sign[s + 'Why'].push(C[s].nameRu); }
    if (C[o].foeSign) { sign[s] += C[o].foeSign; sign[s + 'Why'].push(C[o].nameRu); }
    sign[s] = Math.max(-1, Math.min(1, sign[s]));
  }
  const parts = { att: [], def: [] }, mod = { att: 0, def: 0 };
  for (const s of ['att', 'def']) {
    const sd = sideOf(b, s), o = other(s);
    for (const m of sd.mods || []) { if (C[o].cancelsTerrain && m.id === 'terrain') continue; if (m.v) { parts[s].push({ ru: m.ru, v: m.v }); mod[s] += m.v; } }
    if (C[s].roll) { parts[s].push({ ru: C[s].nameRu, v: C[s].roll }); mod[s] += C[s].roll; }
    if (C[s].now) sd.morale += C[s].now;
    if (C[s].holdField) b._holdField = s;
  }
  const ra = roll(sign.att, R), rd = roll(sign.def, R);
  const x = roundResult(ra.kept, rd.kept, { modA: mod.att, modD: mod.def, weight, holdA: !!C.att.hold, holdD: !!C.def.hold, bonusA: C.att.bonus || 0, bonusD: C.def.bonus || 0 });
  const dmg = { att: x.dmgA, def: x.dmgD };
  if (x.winner && C[other(x.winner)].selfLoss) dmg[other(x.winner)] += C[other(x.winner)].selfLoss;
  const A = sideOf(b, 'att'), D = sideOf(b, 'def');
  A.morale -= dmg.att; D.morale -= dmg.def;
  const events = [];
  if (x.natA === 'glory' || x.natD === 'glory') events.push('Слава: двадцать на кости');
  if (x.natA === 'rout' || x.natD === 'rout') events.push('Смятение: единица на кости');
  const tm = x.winner === me ? `враг теряет ${dmg[fo]} ${duh(dmg[fo])}` : x.winner === fo ? `мы теряем ${dmg[me]} ${duh(dmg[me])}` : 'ничья';
  b.rounds.push({ n: r, ru: ROUNDS_RU[r], weight, cards: { att: C.att.id, def: C.def.id }, cardsRu: { att: C.att.nameRu, def: C.def.nameRu }, stances: { att: C.att.stance, def: C.def.stance }, sign,
    dice: { att: ra.dice, def: rd.dice }, kept: { att: ra.kept, def: rd.kept }, mod, modParts: parts, total: { att: x.ta, def: x.td }, winner: x.winner, dmg, nat: { att: x.natA, def: x.natD }, events,
    textRu: `${x.ta} против ${x.td} — ${tm}`, moraleAfter: { att: A.morale, def: D.morale } });
  if (A.morale <= 0 || D.morale <= 0 || r >= 2 || b.skirmish) {
    b.decided = true;
    b.winner = A.morale > D.morale ? 'att' : D.morale > A.morale ? 'def' : b._holdField || 'def';
  } else { b.round = r + 1; b.roundRu = ROUNDS_RU[b.round]; deal(b); }
}
function sandboxReport(b) {
  const me = b.me, won = b.winner === me;
  const fates = (s, lost) => [s.lead, ...(s.nobles || [])].filter((n) => n && n.name && n.id).map((n) => {
    const v = 1 + Math.floor(R() * 20);
    const fate = v <= (lost ? 2 : 1) ? 'dead' : v <= (lost ? 6 : 4) ? 'wounded' : 'ok';
    return { id: n.id, name: n.name, roll: [v], fate, textRu: `${n.name} — ${v}` };
  });
  const units = (s, lost) => (s.units || []).map((u) => { const k = lost ? 0.62 + R() * 0.12 : 0.86 + R() * 0.08; return { nameRu: u.nameRu, before: u.men, after: u.men == null ? null : Math.round(u.men * k), scattered: 0 }; });
  const pv = 1 + Math.floor(R() * 20);
  const rep = {
    kind: 'battle_report', battle: b.id, title: b.title, me, won, from: b.date, to: b.endsOn || b.date, days: b.days || null, rounds: b.rounds,
    pursuit: b.retreated ? null : { by: b.winner, roll: pv, mod: 3, threshold: 12, ok: pv + 3 >= 12, textRu: pv + 3 >= 12 ? `Погоня удалась: ${pv + 3} против 12` : `Погоня не удалась: ${pv + 3} против 12` },
    sides: ['att', 'def'].map((s) => { const sd = sideOf(b, s), lost = b.winner !== s; return { side: s, units: units(sd, lost), fates: fates(sd, lost), lossPct: lost ? 32 : 9 }; }),
    score: won ? 14 : -14, prestige: won ? 20 : 0, textRu: b.retreated ? 'Войско отступило, сохранив строй.' : won ? 'Враг сломлен и бежит с поля.' : 'Наш строй сломлен: поле за врагом.', sandbox: true,
  };
  if (S.war) S.war.lastMe = me;
  return rep;
}

// ── Стенд: фикстура боя у Рединга (?warfix=1) ──────────────────────────────────────
export function fxBattle(fx) {
  for (const b of fx.battles) if (!b._init) { b._init = true; b._myDeck = ['shield_wall', 'two_divisions', 'base_push', 'base_flank', 'hold_field', 'run_down', 'rally', 'lid_charge', 'royal_banner']; b._foeDeck = FOE_DECK; }
  return fx.battles.filter((b) => !b.decided);
}
export function fxSubmitCard(fx, cmd) {
  const b = fx.battles.find((x) => x.id === Number(cmd.battle));
  if (!b || b.decided) return { status: 'rejected', reason: 'Бой уже решён' };
  playRound(b, cmd.card);
  return { status: 'queued' };
}

// ── «Сказание: Эшдаун, 871» (§9): песочница вне мира ───────────────────────────────
const TALE_TIPS = [
  'Шаг 1. к20 + Надбавка — у кого больше, тот выиграл круг. Даны стоят на склоне: у них «Холм» +2. «Вверх по склону» снимает это.',
  'Шаг 2. Стойки: Стена бьёт Натиск, Натиск — Обход, Обход — Стену. Кто угадал стойку — Благой знак: две кости, берётся большая.',
  'Шаг 3. Дух: проигравший круг теряет Дух, в Сече вдвое. У кого Дух кончился — строй сломлен.',
];
const TALE_HISTORY = `<h4 class="sec__title">Как было</h4>
  <p>Даны встали на высоте двумя полками: в одном короли Багсекг и Хальфдан, в другом ярлы. Король Этельред долго молился в шатре и не шёл, пока не кончилась месса; Альфред, не дождавшись, повёл свой полк вверх по склону против ярлов. Сеча шла у одинокого тернового дерева. Даны были разбиты и бежали до ночи.</p>
  <p>Пали король Багсекг и ярлы Сидрок Старый, Сидрок Младший, Осберн, Френа и Харальд.</p>
  <p class="note"><span class="relchip relchip--A">A</span> Ассер, «Жизнь короля Альфреда», гл. 37–39; «Англосаксонская хроника», 871. Численность войск — <b>[оценка]</b>: источники её не называют.</p>`;
export function taleBattle() {
  const lead = (id, name, portrait, martial, extra) => ({ id, name, nameGen: name, portrait, martial, ...extra });
  const b = {
    id: 'tale', title: 'Сказание: Эшдаун', date: 'январь 871', endsOn: '', days: 1, round: 0, roundRu: 'Сшибка', skirmish: false, me: 'att',
    terrain: { id: 'hill', ru: 'даны на холме' }, river: false, fort: 0, estimate: true,
    sides: [
      { side: 'att', rel: 'mine', men: null, menText: '≈ 2 000', lead: lead('t_aeth', 'Этельред', 'ch.aethelred_i', 7), nobles: [{ id: 't_alf', name: 'Альфред', portrait: 'ch.alfred', state: 'ok' }],
        units: [{ kind: 'u.hired', nameRu: 'Королевский двор', men: null }, { kind: 'u.thegns', nameRu: 'Тэны', men: null }, { kind: 'u.fyrd', nameRu: 'Фирд', men: null }],
        morale: 9, moraleStart: 9, mods: [{ id: 'cmd', ru: 'Альфред впереди', v: 1 }], modTotal: 1, tendency: null },
      { side: 'def', rel: 'enemy', men: null, menText: '≈ 2 500', lead: lead('t_half', 'Хальфдан', 'ch.halfdan', 8, { co: { name: 'Багсекг', portrait: 'ch.bagsecg' } }), nobles: [{ id: 't_bag', name: 'Багсекг', portrait: 'ch.bagsecg', state: 'ok' }, { id: 't_sid', name: 'Сидрок Старый', portrait: 'ch.sidroc_old', state: 'ok' }],
        units: [{ kind: 'u.retinue', nameRu: 'Полк королей', men: null }, { kind: 'u.retinue', nameRu: 'Полк ярлов', men: null }, { kind: 'u.crew', nameRu: 'Корабельные', men: null }],
        morale: 10, moraleStart: 10, mods: [{ id: 'terrain', ru: 'Холм', v: 2 }, { id: 'power', ru: 'Числом', v: 1 }], modTotal: 3, tendency: { id: 'wall', ru: 'Враг держит высоту' } },
    ],
    rounds: [], hand: [], base: null, enemyCard: { known: false }, canRetreat: false, decided: false, winner: null,
    _myDeck: ['await_mass', 'uphill', 'shield_wall', 'two_divisions', 'base_push', 'hold_field', 'run_down', 'rally'], _foeDeck: ['shield_wall', 'hold_line', 'base_push', 'sortie', 'hold_field'],
  };
  b.hand = ['await_mass', 'uphill', 'shield_wall'].map((id) => ({ id, ...cardOf(id), ok: true }));
  b.base = { id: 'hold_line', ...cardOf('hold_line') };
  // modTotal учитывает «Холм»: «Вверх по склону» снимает его в круге (cancelsTerrain)
  previews(b);
  return b;
}
export async function taleWindow() {
  const b = taleBattle();
  const t = tableNode(localDriver(b, { report: (x) => ({ ...sandboxReport(x), title: 'Сказание: Эшдаун', textRu: (x.winner === x.me ? 'Вы победили, как победили западные саксы в 871 году.' : 'Кости легли иначе, чем в 871 году.') + ' Сказание не меняет вашей летописи.', score: 0, prestige: 0 }) }), { tale: TALE_TIPS, history: TALE_HISTORY });
  await t.start();
  return t.root;
}
void countyName; void REL;
