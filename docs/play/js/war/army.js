// Войско как колода (19 §12 Э2–Э4): карточка войска 168 px, лист «Состав» (полководец, знать, карты отрядов, Приёмы,
// разбор Духа) и «Созыв». Без данных колоды — одна карта ополчения (§12: «нет карт — одна карта»). Только показ.
import { esc, countyName } from '../app.js';
import { portrait } from '../art.js';
import { REL, KIND, numRu, STANCE } from './contract.js';
import { artStyle, kindArt } from './paint.js';

const SUPPLY_RU = { green: 'сытно', yellow: 'впроголодь', red: 'голод' };
const leadCh = (l, ruler) => (l ? { id: l.portrait || l.id || l.name, key: l.portrait || undefined, name: l.name, age: 34, ruler: !!(ruler || l.ruler) } : null);
export const face = (l, px, opt) => { const ch = leadCh(l); return ch ? portrait(ch, px, 'calm', opt) : ''; };

// Мини-стяг формы отношения (для ленты, листов, стола): щит, стяг, ласточкин хвост, флажок
export function miniBanner(rel, px = 22) {
  const R = REL[rel] || REL.neutral; const s = px;
  const dash = R.dashed ? ' stroke-dasharray="3 2"' : '';
  const sw = Math.max(1.2, R.edgeW * 0.6);
  const lit = '<path d="M3 3.500 H19" stroke="#fff" stroke-opacity=".45" stroke-width="1.200"/>', pole = '<path d="M3 1.500 V21" stroke="#5c360c" stroke-width="2.400" stroke-linecap="round"/><path d="M2.600 1.500 V20.500" stroke="#f2cc74" stroke-width="1" stroke-linecap="round"/>';
  let d;
  if (R.shape === 'shield') d = `<circle cx="11" cy="11" r="8.6" fill="${R.fill}" stroke="${R.edge}" stroke-width="${sw}"${dash}/><path d="M11 3.500V18.500M3.500 11H18.500" stroke="${R.edge}" stroke-width="1.300"/><circle cx="11" cy="11" r="2.8" fill="${R.edge}" stroke="#5c360c" stroke-width=".7"/><path d="M5.500 7.500A6.600 6.600 0 0 1 11 4.400" fill="none" stroke="#fff" stroke-opacity=".5" stroke-width="1.300" stroke-linecap="round"/>`;
  else if (R.shape === 'flag') d = `<rect x="3" y="3.5" width="16" height="13" rx="1" fill="${R.fill}" stroke="${R.edge}" stroke-width="${sw}"/>${lit}${pole}`;
  else if (R.shape === 'swallow') d = `<path d="M3 3.5 H19 L14 10 L19 16.5 H3 Z" fill="${R.fill}" stroke="${R.edge}" stroke-width="${sw}"${dash} stroke-linejoin="round"/>${lit}${pole}`;
  else d = `<path d="M3 3 L19 10 L3 17 Z" fill="${R.fill}" stroke="${R.edge}" stroke-width="${sw}" stroke-linejoin="round"/>${pole}`;
  return `<svg class="mban" width="${s}" height="${s}" viewBox="0 0 22 22" aria-hidden="true">${d}</svg>`;
}
export const stanceGlyph = (st, px = 18) => {
  const c = st && STANCE[st] ? STANCE[st].color : '#7A6448';
  if (st === 'push') return `<svg width="${px}" height="${px}" viewBox="0 0 20 20" aria-hidden="true"><path d="M3 4 L17 10 L3 16 L7 10 Z" fill="${c}"/></svg>`;
  if (st === 'wall') return `<svg width="${px}" height="${px}" viewBox="0 0 20 20" aria-hidden="true"><path d="M4 3 H16 V9 C16 13 13 16 10 17.5 C7 16 4 13 4 9 Z" fill="${c}"/></svg>`;
  if (st === 'flank') return `<svg width="${px}" height="${px}" viewBox="0 0 20 20" aria-hidden="true"><path d="M3 15 C5 6 13 3 17 5" fill="none" stroke="${c}" stroke-width="3" stroke-linecap="round"/><path d="M14 2 L18 5 L14 8" fill="none" stroke="${c}" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/></svg>`;
  return `<svg width="${px}" height="${px}" viewBox="0 0 20 20" aria-hidden="true"><circle cx="10" cy="10" r="6" fill="none" stroke="${c}" stroke-width="2.4"/></svg>`;
};
const kindOf = (k) => KIND[k] || { short: 'отряд', band: '#8E8A82', ink: '#1E1A16' };
export const miniCard = (u, secret) => {
  const K = kindOf(u.kind);
  return `<span class="mcard${secret ? ' is-back' : ''}" style="--band:${K.band};--bink:${K.ink}"><i class="mcard__art" aria-hidden="true"${secret ? '' : artStyle(kindArt(u.kind))}></i><b>${secret || u.men == null ? '?' : numRu(u.men)}</b><small>${esc(K.short)}</small></span>`;
};

// ── Э2. Карточка войска ─────────────────────────────────────────────────────────
export function cardHtml(a, q, sel) {
  const R = REL[a.rel] || REL.neutral;
  const lead = a.lead || {};
  // Великое войско — раньше «короля»: вождь войска держит свой стан, но королём от этого не становится
  const who = esc(lead.name || a.ownerName || '?') + (lead.co ? ' и ' + esc(lead.co.name) : '') + (a.host ? ' · Великое войско' : lead.ruler ? ', король' : '');
  const st = a.status && a.status.text ? a.status.text : '';
  const sup = q && q.supplyColor ? ` · <span class="dot dot--${esc(q.supplyColor)}"></span>${esc(SUPPLY_RU[q.supplyColor] || '')}` : '';
  const units = q && q.units && q.units.length ? q.units : null;
  const secret = a.vis === 'rumor' ? true : a.vis === 'seen';
  const ribbon = units ? units.slice(0, 6).map((u) => miniCard(u, secret && u.men == null)).join('') + (units.length > 6 ? `<span class="mcard mcard--more">+${units.length - 6}</span>` : '')
    : (a.pips || []).map((k) => miniCard({ kind: k, men: null }, true)).join('') || miniCard({ kind: 'u.fyrd', men: a.men }, false);
  const mine = a.rel === 'mine';
  let acts = '';
  let line = '';
  if (sel && sel.march && sel.plan) {
    const p = sel.plan;
    line = `<p class="armycard__plan">${esc(p.sub || '')}</p>`;
    acts = `<button class="mk-btn mk-btn--primary armycard__go" data-act="war-go" data-kind="${esc(p.kind)}">${esc(p.label)}</button>`
      + (p.alt ? `<button class="mk-btn mk-btn--secondary" data-act="war-go" data-kind="${esc(p.alt.kind)}">${esc(p.alt.label)}</button>` : '')
      + '<button class="mk-btn mk-btn--secondary" data-act="war-cancel">Отмена</button>';
  } else if (sel && sel.march) {
    line = `<p class="armycard__plan armycard__plan--hint">Коснитесь графства на карте — путь и дни. Или потяните щит.</p>`;
    acts = `<button class="mk-btn mk-btn--secondary" data-act="war-roster" data-army="${esc(a.id)}">Состав</button>`
      + (q && q.can && q.can.disband ? `<button class="mk-btn mk-btn--secondary" data-act="war-disband" data-army="${esc(a.id)}">Распустить</button>` : '')
      + '<button class="mk-btn mk-btn--secondary" data-act="war-cancel">Закрыть</button>';
  } else {
    const en = q && mine ? null : null; void en;
    acts = `<button class="mk-btn mk-btn--primary" data-act="war-roster" data-army="${esc(a.id)}">${mine ? 'Состав' : a.vis === 'rumor' ? 'Что известно' : 'Состав и шанс'}</button>`
      + '<button class="mk-btn mk-btn--secondary" data-act="war-cancel">Закрыть</button>';
  }
  return `<div class="armycard__top">
      <span class="armycard__face" style="--rel:${R.fill};--edge:${R.edge}">${a.vis === 'rumor' ? '<b>?</b>' : face(lead, 52, { frame: false })}</span>
      <div class="armycard__who"><b>${a.vis === 'rumor' ? '? · по вестям' : who}</b><span>${miniBanner(a.rel, 16)}<em>${esc(a.vis === 'rumor' ? 'по вестям' : a.menText || numRu(a.men))}</em>${st ? ' · ' + esc(st) : ''}${sup}</span></div>
      <button class="mk-btn mk-btn--icon armycard__x" data-act="war-cancel" aria-label="Закрыть"><i class="mk-i mk-i--close mk-i--16"></i></button>
    </div>
    ${a.foodRu || a.hostRu ? `<p class="armycard__food"><i aria-hidden="true">${a.foodRu ? '⧗' : '☾'}</i> ${esc(a.foodRu || a.hostRu)}</p>` : ''}
    <div class="armycard__units">${ribbon}</div>
    ${line}
    <div class="armycard__acts">${acts}</div>`;
}

// ── Э3. Состав ────────────────────────────────────────────────────────────────
// 19 §8: «ⓘ Как было» — что о человеке говорят источники (how_ru), с источником и надёжностью; предания помечены в тексте.
const howBox = (x, cls) => (x.how ? `<details class="howbox ${cls}"><summary>ⓘ Как было</summary><p>${esc(x.how)}</p>${x.src ? `<small>${relChip(x.rel)} ${esc(x.src)}</small>` : ''}</details>` : '');
const relChip = (r) => (r ? `<span class="relchip relchip--${esc(r)}" title="Надёжность источника">${esc(r)}</span>` : '');
function leadBlock(l, can, own, army) {
  if (!l) return '';
  const stats = [l.martial != null ? `Воинское ${l.martial}` : '', l.prowess != null ? `Удаль ${l.prowess}` : ''].filter(Boolean).join(' · ');
  return `<article class="lcard">
    <span class="lcard__face">${face(l, 64, { frame: false })}</span>
    <div class="lcard__body"><small class="lcard__k">Полководец</small><b class="lcard__n">${esc(l.name)}</b>${l.title ? `<small class="lcard__t">${esc(l.title)}</small>` : ''}
      ${stats ? `<span class="lcard__s">${esc(stats)}</span>` : ''}${l.ability ? `<span class="lcard__a">${esc(l.ability.ru)}</span>` : ''}
      ${l.nameNote ? `<small class="lcard__note">${esc(l.nameNote)}</small>` : ''}
      ${l.src ? `<span class="lcard__src">${relChip(l.rel)} ${esc(l.src)}</span>` : ''}${howBox(l, 'lcard__how')}</div>
    ${own ? `<button class="mk-btn mk-btn--secondary lcard__swap" ${can && can.assignCommander ? `data-act="war-assign" data-army="${esc(army)}"` : 'disabled'}>Сменить${can && can.assignCommander ? '' : '<span class="mk-btn__reason">не сейчас</span>'}</button>` : ''}
  </article>
  <div class="wpick" data-pick="lead" hidden></div>`;
}
function nobleBlock(list, slots, can, own, army) {
  const n = Math.max(slots || 0, (list || []).length);
  if (!n) return '';
  let html = '';
  for (let i = 0; i < n; i++) {
    const x = (list || [])[i];
    const slot = x && x.slot ? x.slot : i + 1;
    if (x && x.id && !x.hidden) html += `<article class="ncard"><span class="ncard__face">${face(x, 48, { frame: false })}</span><b>${esc(x.name)}</b><small>${esc(x.title || '')}</small>${x.prowess != null ? `<small>Удаль ${x.prowess}</small>` : ''}${x.ability ? `<span class="ncard__a">${esc(x.ability.ru)}</span>` : ''}${x.nameNote ? `<small class="ncard__note">${esc(x.nameNote)}</small>` : ''}${x.src || x.how ? `<span class="ncard__src">${relChip(x.rel)}</span>${howBox(x, 'ncard__how')}` : ''}${own && can && can.assignNoble ? `<button class="ncard__off" data-act="war-noble-off" data-army="${esc(army)}" data-slot="${slot}" aria-label="Снять из знати">×</button>` : ''}</article>`;
    else if (x && x.hidden) html += '<article class="ncard is-back"><b>?</b><small>знатный</small></article>';
    else if (own) html += `<button class="ncard ncard--slot" ${can && can.assignNoble ? `data-act="war-noble" data-army="${esc(army)}" data-slot="${slot}"` : 'disabled'}><b>+</b><small>Назначить</small></button>`;
    else html += '<article class="ncard ncard--empty"><b>—</b><small>место пусто</small></article>';
  }
  return `<div class="nrow">${html}</div><div class="wpick" data-pick="noble" hidden></div>`;
}
function unitCard(u, secret, deck = new Map()) {
  const K = kindOf(u.kind);
  if (secret) return `<article class="ucard is-back" style="--band:${K.band};--bink:${K.ink}"><header>${esc(K.short)}</header><b class="ucard__n">?</b><small>${esc(u.nameRu || '')}</small><p class="ucard__note">Знаем лишь по молве</p></article>`;
  const stats = u.atk != null ? `<span class="ucard__st"><i title="Атака">⚔ ${u.atk}</i><i title="Защита">⛨ ${u.def}</i><i title="Дух">✦ ${signedN(u.morale)}</i></span>` : '';
  const grants = (u.grants || []).map((g) => deck.get(g)).filter(Boolean).join(', '); // имена Приёмов — из ответа ведущего
  const serve = u.serveLeft != null && u.serveLeft >= 0 ? `<span class="ucard__srv${u.overdue ? ' is-bad' : ''}"><i style="width:${Math.max(6, Math.min(100, Math.round(100 * u.serveLeft / 40)))}%"></i>ещё ${u.serveLeft} дн.</span>` : '';
  const ready = u.ready === false ? `<span class="ucard__ready">подойдёт через ${u.readyIn || '?'} дн.</span>` : '';
  return `<article class="ucard${u.ready === false ? ' is-coming' : ''}" style="--band:${K.band};--bink:${K.ink}" data-act="war-unit" data-unit="${u.id != null && u.id > 0 ? u.id : ''}">
    <span class="ucard__art" aria-hidden="true"${artStyle(kindArt(u.kind))}></span><header>${esc(K.short)}</header>
    <b class="ucard__n">${numRu(u.men)}</b>
    <small class="ucard__name">${esc(u.nameRu)}</small>
    ${stats}
    ${(u.traits || []).length ? `<span class="ucard__tr">${esc(u.traits.map((t) => t.ru).join(' · '))}</span>` : ''}
    ${u.region && u.region.ru ? `<span class="ucard__rg" title="Свойство края">${esc(u.region.ru)}</span>` : ''}
    ${grants ? `<span class="ucard__gr">Даёт: ${esc(grants)}</span>` : ''}
    ${u.leader ? `<span class="ucard__ld">Вожак: ${esc(u.leader.name || u.leader)}</span>` : ''}
    ${serve}${ready}
    <span class="ucard__codex">${u.src ? relChip(u.rel) + ' ' + esc(u.src) : u.derived ? 'по нынешней записи войска' : '[ИГРА]'}</span>
  </article>`;
}
const signedN = (n) => (n == null ? '—' : n > 0 ? '+' + n : n < 0 ? '−' + Math.abs(n) : '0');

export function rosterBody(q, a, ordersHtml, others) {
  const secret = q.vis === 'rumor' || q.vis === 'seen';
  let html = '';
  if (q.vis === 'rumor') html += '<p class="note">Мы знаем о них лишь по молве: ни числа, ни вождя наверняка.</p>';
  const own = q.rel === 'mine';
  // чем Великое войско отличается от нашего — строки ведущего (23 §6.2); нет их — ничего
  const notes = (a && a.hostNotesRu) || q.hostNotesRu || [];
  if (notes.length) html += `<h4 class="sec__title">Чем это войско отличается</h4><ul class="whost">${notes.map((t) => `<li>${esc(t)}</li>`).join('')}</ul>`;
  html += leadBlock(q.lead, q.can, own, q.id);
  const slots = q.nobleSlots != null ? q.nobleSlots : a && a.nobles ? a.nobles.slots : (q.nobles || []).length;
  if ((q.nobles || []).length || slots) html += `<h4 class="sec__title">Знать</h4>${nobleBlock(q.nobles, slots, q.can, own, q.id)}`;
  const units = q.units || [];
  const total = units.reduce((s, u) => s + (u.men || 0), 0);
  html += `<h4 class="sec__title">Отряды <small>${units.length} ${units.length === 1 ? 'карта' : units.length < 5 ? 'карты' : 'карт'}${total ? ' · ' + numRu(total) : ''}</small></h4>`;
  html += `<div class="ugrid" data-army="${esc(q.id)}">${units.map((u) => unitCard(u, secret && u.men == null, new Map((q.deck || []).map((c) => [c.id, c.nameRu])))).join('') || unitCard({ kind: 'u.fyrd', nameRu: 'Ополчение', men: q.men }, false)}</div>`;
  if (q.reserveHiddenRu) html += `<p class="note">${esc(q.reserveHiddenRu)}</p>`; // Запас врага закрыт и здесь: слова — от ведущего
  // Соединить / Разделить (команды 59, 60): только своё войско, по флагам хоста can.merge / can.split
  if (own && q.can) {
    const merge = (q.can.merge || []).map((id) => { const o = (others || []).find((x) => x.id === id); return `<button class="mk-btn mk-btn--secondary" data-act="war-merge" data-army="${esc(q.id)}" data-other="${esc(id)}">Соединить с «${esc(o ? o.label : id)}»</button>`; }).join('');
    const split = q.can.split ? `<button class="mk-btn mk-btn--secondary" data-act="war-split-mode" data-army="${esc(q.id)}">Разделить</button><button class="mk-btn mk-btn--primary" data-act="war-split" data-army="${esc(q.id)}" hidden>Отделить отмеченные</button>` : '';
    if (merge || split) html += `<div class="wdeck-acts">${merge}${split}</div>`;
  }
  if ((q.deck || []).length) {
    html += `<h4 class="sec__title">Приёмы отрядов <small>${q.deck.length}</small></h4><div class="deck">${q.deck.map((c) => `<span class="dchip"><b>${esc(c.nameRu)}</b>${c.from && c.from.length ? `<small>${esc(c.from.join(', '))}</small>` : ''}</span>`).join('')}</div>`;
  }
  if (q.morale && q.morale.parts) html += `<h4 class="sec__title">Дух ${q.morale.total} — если принять бой здесь</h4><table class="tbl tbl--morale">${q.morale.parts.map((p) => `<tr><td>${esc(p.ru)}</td><td>${signedN(p.v)}</td></tr>`).join('')}</table>${q.morale.capRu ? `<p class="note">${esc(q.morale.capRu)}</p>` : ''}`;
  if ((q.enemies || []).length && q.rel === 'mine' && q.level > 0) html += `<h4 class="sec__title">Враги рядом</h4><ul class="list">${q.enemies.map((e) => `<li>${esc(e.label)} — <b>${esc(e.oddsRu || e.chance + ' из 100')}</b>${e.days != null ? ' · ' + e.days + ' дн.' : ''}</li>`).join('')}</ul>`;
  if (ordersHtml) html += ordersHtml;
  return html;
}

// ── Э4. Созыв: план симуляции до приказа (запрос muster_plan) — кто, сколько, через сколько дней, какими картами ──
const PLAN_KIND = { 'u.fyrd': 'фирд', 'u.thegns': 'тэны', 'u.town': 'горожане', 'u.church': 'церковь', 'u.celt_levy': 'ополчение', 'u.crew': 'дружина', 'u.band': 'ватага' };
export const musterDaysRu = (p) => (p && p.ok ? (p.daysMin === p.daysMax ? p.daysMin + ' дн.' : p.daysMin + '–' + p.daysMax + ' дн.') : '');
export function raisePreview(plan) {
  const rows = (plan && plan.rows) || [];
  if (!rows.length) return '<p class="note">Созывать некого: у державы нет своих широв.</p>';
  const chip = (c) => { const K = KIND[c.kind] || KIND['u.fyrd']; return `<span class="mcard" style="--band:${K.band};--bink:${K.ink}"><i class="mcard__art" aria-hidden="true"${artStyle(kindArt(c.kind))}></i><b>${esc(PLAN_KIND[c.kind] || c.ru)}</b><small>${numRu(c.men)}</small></span>`; };
  const shire = (r) => (r.name || '').replace(/^(.*) \((.*)\)$/, (m, a, b) => b);
  return `<p class="note">Знамёна созывают по ширам: каждый шир приходит своим ходом и в свой срок к месту сбора.</p>
    <ul class="list raise__list">${rows.map((r) => `<li><span class="raise__cards">${(r.cards || []).map(chip).join('')}</span><span class="raise__who"><b>${esc(shire(r))}</b><small>${r.vassal ? 'ведёт ' + esc(r.vassal) + ' · ' : ''}${numRu(r.men)} · к ${esc(r.pointName)} за ${r.days} дн.</small></span></li>`).join('')}</ul>
    <p class="raise__sum"><b>${rows.length} ${rows.length === 1 ? 'отряд' : rows.length < 5 ? 'отряда' : 'отрядов'} · ${numRu(plan.total)} · сбор ${musterDaysRu(plan)}</b> <small>Двор короля уже в поле и идёт сразу; войско с приказом выступает, когда подойдёт треть.</small></p>`;
}
