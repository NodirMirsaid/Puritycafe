// Лист «Двор» (20 §1.3): Я · Витан (с «Законами») · S29 Дипломатия · S30 Замыслы, и блок «Держава и договоры»
// на листе чужого правителя. Только отображение и приказы; все числа и отказы — из ответов хоста (договор 20 §8.3).
import { S, esc, num, dec, signed, submit, toast, openSheet, closeSheet, refreshSheet, openCharacterSheet } from '../app.js';
import { SHEETS, btn } from '../screens.js';
import { h, pushLayer, zoneOf, years } from '../rp/core.js';
import { renderSchemes } from '../rp/schemes.js';
import { WHOIS_ACT } from '../war/whois.js';
import { sinceRu } from '../war/relations.js';
import { cq, cf, csubmit, hintHtml, hintDone, visit, lastTab, faceHtml, fillFaces, NO_ANSWER } from './court-ui.js';

const TABS = [['me', 'Я', 'target-character'], ['witan', 'Витан', 'emblem-council'], ['diplomacy', 'Дипломатия', 'seal'], ['schemes', 'Замыслы', 'emblem-plot']];
const VIEW = { diplomacy: 'diplomacy', schemes: 'rp.intrigue' };
const sec = (t, inner, cls = '') => `<section class="sec ${cls}"><h3 class="sec__title">${esc(t)}</h3>${inner}</section>`;
const errLine = () => `<p class="note cerr" role="status"><i class="mk-i mk-i--info mk-i--16" aria-hidden="true"></i>${esc(NO_ANSWER)}</p>`;
const dayRu = (iso) => sinceRu(iso).replace(/^с /, '');
const yearOf = (iso) => { const m = /^(-?\d+)-/.exec(String(iso || '')); return m ? Number(m[1]) : ''; };
const low = (s) => (s ? s[0].toLowerCase() + s.slice(1) : '');

// ── Полоса вкладок и значки ───────────────────────────────────────────────────
function badgeOf(tab) {
  if (tab === 'me') return { count: (S.st && S.st.pending) || 0, dot: false };
  const q = S.cache && S.cache[VIEW[tab]];
  const b = (q && q.badge) || {};
  return { count: b.count || 0, dot: !!b.dot && !(S.ui.seen && S.ui.seen[tab]) };
}
/** Значок пояса «Двор» = Я + Дипломатия + Замыслы (20 §1.6): число дел; дел нет, а возможность есть — точка. */
export function courtBadge() {
  const all = ['me', 'diplomacy', 'schemes'].map(badgeOf);
  return { count: all.reduce((s, b) => s + b.count, 0), dot: all.some((b) => b.dot) };
}
/** Полоса .court-tabs — одна и та же в листе «Двор» и на листе своего правителя. */
export function courtTabs(active) {
  return TABS.map(([id, label, ic]) => {
    const b = badgeOf(id), on = id === active;
    return `<button class="tab court-tab${on ? ' is-on' : ''}" type="button" role="tab" aria-selected="${on}" data-act="court-tab" data-tab="${id}"><i class="mk-i mk-i--${ic}" aria-hidden="true"></i>${label}${b.count ? `<b class="court-tab__n" aria-label="ждут решения: ${b.count}">${b.count}</b>` : b.dot ? '<b class="court-tab__dot" aria-label="есть возможность"></b>' : ''}</button>`;
  }).join('');
}
let pulse = { month: '', at: 0, player: '' };
/** Месячный пульс: свежие ответы «Дипломатии» и «Замыслов» для значков. Ответ на экране обновляет их и сам. */
export function pulseCourt(st, force) {
  const month = String(st.date || '').slice(0, 7), now = performance.now();
  if (!force && ((month === pulse.month && st.player === pulse.player) || now - pulse.at < 4000)) return;
  pulse = { month, at: now, player: st.player };
  cq('diplomacy'); if (S.rp) cq('rp.intrigue');
}

/** Открыть «Двор» на вкладке; без вкладки — на последней (по умолчанию «Я» — лист правителя). */
export async function openCourt(tab, prefill) {
  const t = tab || lastTab();
  if (S.rp) S.rp.closeAll();
  if (t === 'me' && await openCharacterSheet('')) { visit('me'); return; }
  await openSheet('court', '', t, prefill);
}

// ── Витан и Законы (перенесены из Державы) ───────────────────────────────────────
const SEATS = [
  ['Treasurer', 'Казначей', 'stewardship', 'Хозяйство', [['Develop', 'Обустраивать графство', true], ['Taxes', 'Собирать подати', false]]],
  ['Marshal', 'Воевода', 'martial', 'Меч', [['Defend', 'Укрепить рубеж', true], ['Levy', 'Сбор ополчения', false]]],
  ['Envoy', 'Посланник', 'diplomacy', 'Слово', []],
  ['Spymaster', 'Соглядатай', 'intrigue', 'Тень', [['Watch', 'Дозор', true]]],
  ['Chaplain', 'Духовник', 'learning', 'Книга', [['Church', 'Ладить с церковью', false]]]];
const cap = (s) => (s ? s[0].toUpperCase() + s.slice(1) : s);
const OPZ = { enemy: 'is-down', cold: 'is-down', neutral: 'is-flat', warm: 'is-up', devoted: 'is-up' };
const op = (v, ru, zone = zoneOf(v)) => `<span class="rp-op rp-op--${esc(zone)}"><i class="rp-op__arrow ${OPZ[zone] || 'is-flat'}" aria-hidden="true"></i><b>${signed(v)}</b><span class="rp-op__zone">${esc(ru || '')}</span></span>`;

export async function witanBody(cur) {
  const c = await S.host.query('council', {});
  if (!c || c.error) return errLine();
  const pre = (cur && cur.prefill) || {};
  let body = '<p class="note">Витан — совет знати и епископов при короле. В нём пять мест: член витана с задачей сам работает каждый месяц.</p>';
  for (const [seat, ru, skill, skillRu, tasks] of SEATS) {
    const sv = (c.seats || []).find((x) => cap(x.seat) === seat) || {};
    const has = !!sv.member && sv.member !== '0';
    const all = (c.candidates || []).filter((x) => !x.seat || x.seat === seat).sort((a, b) => b[skill] - a[skill]);
    const cands = all.slice(0, 12);
    const now = all.find((x) => x.id === sv.member);
    if (now && !cands.includes(now)) cands.unshift(now);
    const mood = has && c.opinions && c.opinions[sv.member];
    const effect = sv.effectRu && sv.effectRu !== sv.taskRu && tasks.length ? ' — ' + esc(sv.effectRu) : '';
    body += `<div class="seat" id="court-seat-${seat}"><div class="seat__head"><b>${ru}</b><small>${has ? esc(sv.memberRu) + ` · ${skillRu} ` + num(sv.skill) : 'место пусто'}</small></div>
      ${seat === 'Spymaster' ? '<p class="note cgloss">В игре — тот, кто слушает двор.</p>' : ''}
      ${mood && mood.op != null ? `<p class="seat__op">${op(mood.op, mood.opZoneRu, mood.opZone)}</p>` : ''}
      ${tasks.length ? `<p class="note">${esc(sv.taskRu || '')}${effect}</p>` : ''}
      ${cands.length ? `<select id="seat-${seat}" aria-label="${ru}: кого назначить" data-member="${esc(has ? sv.member : '')}">${cands.map((x) => `<option value="${esc(x.id)}"${x.id === sv.member ? ' selected' : ''}>${esc(x.name)} · ${years(x.age)} · ${skillRu} ${x[skill]}</option>`).join('')}</select>` : ''}
      ${btn('Назначить', 'appoint', { seat }, '', !cands.length ? 'некого назначить' : now ? 'уже на этом месте' : '', !cands.length || !!now)}`;
    if (tasks.length && has) {
      const curTask = pre.seat === seat ? pre.task : cap(sv.task);
      body += `<select id="task-${seat}" aria-label="${ru}: задача">${tasks.map(([t, n, land]) => `<option value="${t}"${land ? ' data-land="1"' : ''}${t === curTask ? ' selected' : ''}>${n}</option>`).join('')}</select>`;
      if (tasks.some((t) => t[2])) body += `<select id="tcty-${seat}" aria-label="${ru}: графство">${(c.domain || []).map((d) => `<option value="${esc(d.id)}">${esc(d.name)} · Обжитость ${d.dev}</option>`).join('')}</select>`;
      body += btn('Поручить', 'task', { seat }, pre.seat === seat ? 'primary' : '');
    }
    body += '</div>';
  }
  return body;
}
export async function lawsBody() {
  const d = await S.host.query('ifidie', {});
  if (!d || d.error) return errLine();
  const row = (k, v) => `<dt>${esc(k)}</dt><dd>${v}</dd>`;
  return `<dl class="kv">${row('Закон наследования', esc(d.lawRu))}${row('Наследник', d.heir && d.heir !== '0' ? `<button class="lnk" data-act="court-person" data-id="${esc(d.heir)}">${esc(d.heirName + ', ' + years(d.heirAge))}</button>` : '<span class="bad">нет</span>')}${row('Путь', esc(d.routeRu || ''))}</dl>`
    + btn('Если я умру…', 'open', { sheet: 'ifidie', target: '' }, 'gilded');
}
/** Списки Витана: «Назначить» гаснет с причиной, пока выбран тот, кто уже сидит; графство — только для задач о земле. */
function wireWitan(root) {
  for (const [seat] of SEATS) {
    const who = root.querySelector('#seat-' + seat), b = root.querySelector(`[data-act=appoint][data-seat=${seat}]`);
    if (who && b) {
      const sync = () => {
        const same = who.value === who.dataset.member;
        b.disabled = same;
        b.querySelector('.btn__label').innerHTML = 'Назначить' + (same ? '<span class="mk-btn__reason">уже на этом месте</span>' : '');
      };
      who.addEventListener('change', sync); sync();
    }
    const task = root.querySelector('#task-' + seat), land = root.querySelector('#tcty-' + seat);
    if (task && land) {
      const sync = () => { land.hidden = !task.selectedOptions[0] || !task.selectedOptions[0].dataset.land; };
      task.addEventListener('change', sync); sync();
    }
  }
}

// ── S29 Дипломатия ───────────────────────────────────────────────────────────
let farOpen = false;
const HINT_DIP = 'Здесь все государи за вашими рубежами: кто союзник, кто враг, кто с кем воюет. Коснитесь имени — откроется, что он о вас думает и что можно ему предложить.';
function allianceRu(a) { return a ? `${a.kind === 'marriage' ? 'брачный' : 'договорной'} союз${a.since ? ' с ' + yearOf(a.since) + ' года' : ''}` : ''; }
function rulerRow(r) {
  const facts = [];
  if (r.atWarWithUs) facts.push('<b class="bad">воюет с вами</b>');
  if (r.alliance) facts.push(`<b class="good">${esc(allianceRu(r.alliance))}</b>`);
  facts.push(r.borders ? 'граничит' : 'не граничит');
  if (r.grievance) facts.push('<span class="bad">есть обида</span>');
  if (r.truceUntil) facts.push('перемирие до ' + esc(dayRu(r.truceUntil)));
  const ask = r.alliance || r.atWarWithUs || !r.allianceCheck ? '' : r.allianceCheck.ok
    ? '<small class="crow__ask good"><i class="mk-i mk-i--check mk-i--16" aria-hidden="true"></i>союз возможен</small>'
    : r.allianceCheck.reasonRu ? `<small class="crow__ask">союз: ${esc(low(low(r.allianceCheck.reasonRu).replace(/^он[аи]? не хо[чт]\S*: /, '')))}</small>` : '';
  return `<button class="crow crow--${esc(r.group)}" type="button" data-act="court-person" data-id="${esc(r.id)}">${faceHtml(r.id, r.nameRu)}
    <span class="crow__t"><b>${esc(r.nameRu)}</b><small class="crow__title">${esc(r.titleRu || r.realmRu || '')}</small>
      <small>${facts.join(' · ')}</small>
      <span class="crow__op">к вам ${op(r.opToUs, r.opToUsZoneRu)}<small>от вас ${signed(r.opFromUs)}</small></span>${ask}</span>
    <i class="crow__go" aria-hidden="true">›</i></button>`;
}
async function diplomacyBody() {
  const q = await cq('diplomacy');
  if (q.error) return errLine();
  visit('diplomacy', q.badge);
  const s = q.summary || {};
  const by = (g) => (q.rulers || []).filter((r) => r.group === g);
  const ally = by('ally'), foe = by('foe'), near = by('neighbour'), far = by('far');
  const env = q.envoy;
  let body = hintHtml('diplomacy', HINT_DIP);
  body += `<p class="csum"><b>${s.wars ? 'Война' : 'Мир'}</b><span>союзов ${num(s.allies)}</span><span>войн ${num(s.wars)}</span><span>перемирий ${num(s.truces)}</span></p>`;
  body += env ? `<p class="note cline">Посланник: <b>${esc(env.nameRu)}</b> · Слово ${num(env.skill)}</p>`
    : '<p class="note cline">Место Посланника пусто <button class="lnk" data-act="court-witan" data-seat="Envoy">Назначить ›</button></p>';
  if ((q.ourWars || []).length) body += sec('Наши войны', q.ourWars.map((w) => `<button class="crow crow--war" type="button" data-act="open" data-sheet="war" data-target="${esc(w.id)}"><span class="cface cface--war" aria-hidden="true"><i class="mk-i mk-i--war"></i></span>
    <span class="crow__t"><b>${esc(w.nameRu)}</b><small>против: ${esc(w.enemyRu)}</small>${w.scorePct != null ? `<small>перевес <b class="${w.scorePct < 0 ? 'bad' : 'good'}">${signed(w.scorePct)} %</b></small>` : ''}</span><i class="crow__go" aria-hidden="true">›</i></button>`).join(''), 'is-war');
  body += sec(`Союзники (${ally.length})`, ally.map(rulerRow).join('') || '<p class="note">Союзников нет. Союз даёт брак или договор: соседу нужно быть к вам расположенным (+25 и выше).</p>');
  if (near.length) body += sec(`Соседи (${near.length})`, near.map(rulerRow).join(''));
  if (foe.length) body += sec(`Угрозы и недруги (${foe.length})`, foe.map(rulerRow).join(''));
  if (far.length) body += `<details class="cfar"${farOpen ? ' open' : ''}><summary><span class="sec__title">Дальние (${far.length})</span></summary>${far.map(rulerRow).join('')}</details>`;
  const others = q.otherWars || [];
  if (others.length) body += sec(`Чужие войны (${others.length})`, '<p class="note">Воюют другие — не вы.</p>' + others.map((w) => {
    const seen = S.st && S.st.rel && (S.st.rel.wars || []).find((x) => String(x.id) === String(w.id) && (x.front || []).length);
    return `<div class="cother"><p><i class="mk-i mk-i--war mk-i--16" aria-hidden="true"></i><span><b>${esc(w.attackerRu)}</b> против: <b>${esc(w.defenderRu)}</b>${w.since ? `<small>${esc(sinceRu(w.since))}</small>` : ''}</span></p>
      ${btn('Показать на карте ›', 'court-warmap', { war: w.id }, '', seen ? '' : 'где идут бои — вестей нет', !seen)}</div>`;
  }).join(''));
  return body;
}

// ── «Держава и договоры» на листе чужого правителя (S9R) ─────────────────────────
/** Блок для S9R: null — человек не государь другой державы. Кнопки берут отказ из тех же проверок, что и приказы. */
async function treatiesBlock(c) {
  const id = c.person.id;
  if (!c.person.ruler) return null;
  const q = await cq('diplomacy');
  const box = (inner) => { const el = h('section', { class: 'rp-sec ctreaty' }); el.innerHTML = `<h3 class="rp-sec__title"><span>Держава и договоры</span></h3>${inner}`; return el; };
  if (q.error) {
    const p = await S.host.query('character', { id }).catch(() => null);
    return p && !p.error && (!p.liege || p.liege === '0') ? box(errLine()) : null;
  }
  const r = (q.rulers || []).find((x) => String(x.id) === String(id));
  if (!r) return null;
  const [acts, match] = await Promise.all([S.rp.api.query('rp.interactions', { target: id }).catch(() => null), S.host.query('matchmaker', { id }).catch(() => null)]);
  const find = (a) => ((acts && acts.groups) || []).flatMap((g) => g.actions || []).find((x) => x.action === a);
  const deed = (a, label) => { const x = find(a); return x ? btn(label, 'court-deed', { id, deed: a }, '', x.available ? x.costRu || '' : x.whyRu || 'сейчас нельзя', !x.available) : ''; };
  const lines = [`${esc(r.realmRu)} · графств ${num(r.counties)} · ${r.borders ? 'граничит с вами' : 'не граничит с вами'}`,
    [r.faithRu, r.cultureRu].filter(Boolean).map(esc).join(' · ')];
  if (r.atWarWithUs) lines.push('<b class="bad">Вы воюете друг с другом</b>');
  lines.push(r.alliance ? `<b class="good">${esc(cap(allianceRu(r.alliance)))}</b>` : 'Союза нет');
  const d = r.danegeld;
  lines.push((r.truceUntil ? 'Перемирие до ' + esc(dayRu(r.truceUntil)) : 'Перемирия нет') + ' · '
    + (d && d.paidTimes ? `откуп платили раз: ${num(d.paidTimes)}${d.lastOn ? ', последний — ' + esc(dayRu(d.lastOn)) : ''}${d.nextMult > 1 ? `; следующий дороже в ${dec(d.nextMult)} раза` : ''}` : 'откуп ему не платили'));
  if (r.grievance) lines.push('<span class="bad">Между вами обида</span>');
  if ((r.ourClaims || []).length) lines.push('Ваши притязания: ' + r.ourClaims.map((x) => esc(typeof x === 'string' ? x : x.nameRu || '')).join(', '));
  const cb = r.casusBelli || {}, ac = r.allianceCheck || {};
  const why = cb.any ? `Повод к войне: <b>${esc(low(cb.bestRu || 'есть'))}</b>` : `Законного повода нет${cb.prepRu ? ' · ' + esc(low(cb.prepRu)) : ''}`;
  const war = r.atWarWithUs && r.warId != null ? btn('Лист войны ›', 'court-war', { war: r.warId }, 'danger')
    : cb.county ? btn('Как напасть? ›', 'howattack', { county: cb.county }, 'danger', cb.any ? '' : 'сначала притязание') : '';
  const wed = match && !match.error && match.subjectBlockerRu;
  return box(`<ul class="ctreaty__l">${lines.filter(Boolean).map((x) => `<li>${x}</li>`).join('')}</ul>
    ${btn('Предложить союз', 'ally', { id }, ac.ok ? 'primary' : '', ac.ok ? 'он согласен' : low(ac.reasonRu) || 'сейчас нельзя', !ac.ok)}
    <div class="cgrid">${deed('gift', 'Дар')}${deed('feast', 'Пир')}${btn('Сватать ›', 'court-wed', { id }, '', wed ? low(wed) : 'через Сваху', !!wed)}${war}</div>
    <p class="note">${why}${!cb.any && cb.county && !r.atWarWithUs ? ` <button class="lnk" data-act="howattack" data-county="${esc(cb.county)}">Готовить притязание ›</button>` : ''}</p>`);
}

/** Окно подтверждения (S4) тремя строками: цена, что изменится, когда. Возвращает true, если игрок согласился. */
function ask({ kicker, title, sub, rows, yes, reason }) {
  return new Promise((resolve) => {
    let ok = false, close;
    const go = h('button', { class: 'mk-btn mk-btn--primary mk-btn--block', type: 'button', disabled: !!reason, onclick: () => { ok = true; close(); } },
      h('span', { class: 'btn__label' }, yes, reason ? h('span', { class: 'mk-btn__reason' }, reason) : null));
    const el = h('section', { class: 'rp-sheet rp-conf mk-vellum', 'data-screen': 'court-ask', role: 'dialog', 'aria-label': title },
      h('span', { class: 'mk-bottomsheet__handle' }),
      h('header', { class: 'rp-conf__head' }, kicker ? h('span', { class: 'rp-acthead__k' }, kicker) : null, h('h2', {}, title), sub ? h('p', {}, sub) : null),
      h('dl', { class: 'rp-conf__out' }, rows.filter(([, v]) => v).flatMap(([k, v]) => [h('dt', {}, k), h('dd', {}, v)])),
      h('footer', { class: 'rp-conf__foot' }, go, h('button', { class: 'mk-btn mk-btn--tertiary mk-btn--block', type: 'button', onclick: () => close() }, 'Отмена')));
    close = pushLayer(el, { kind: 'sheet', name: 'court-ask', onClose: () => resolve(ok) });
  });
}

// ── S30 Замыслы ──────────────────────────────────────────────────────────────
const HINT_SCH = 'Замысел — тайное дело на месяцы: один дружеский и один недобрый сразу. У каждого три числа: шанс, риск раскрытия, срок. Если раскроют — будет обида. Соглядатай бережёт двор.';
async function schemesBody() {
  const el = h('div', { class: 'cschemes' });
  const q = S.rp ? await cq('rp.intrigue') : { error: 'no rp' };
  if (q.error) { el.innerHTML = errLine(); return el; }
  visit('schemes', q.badge);
  const spy = q.spymaster, def = q.defence || {}, sl = q.slots || {};
  const kinds = q.kinds || [], open = kinds.some((k) => k.ok);
  const slot = (x, ru) => (x ? `${ru} ${num(x.used)} из ${num(x.max)}` : '');
  const parts = (def.parts || []).map((p) => `${esc(p.ru)} ${num(p.v)}`).join(' + ');
  el.innerHTML = hintHtml('schemes', HINT_SCH)
    + `<div class="cspy">${spy ? faceHtml(spy.id, spy.nameRu, 44) : '<span class="cface cface--none" aria-hidden="true"><b>?</b></span>'}
      <div class="cspy__t"><b>${spy ? 'Соглядатай: ' + esc(spy.nameRu) : 'Место Соглядатая пусто'}</b><small>${spy ? `Тень ${num(spy.skill)} · ${esc(spy.taskRu ? low(spy.taskRu) : 'без задачи')}` : 'двор никто не слушает'}</small></div>
      <button class="lnk" data-act="court-witan" data-seat="Spymaster">${spy ? 'Поручить ›' : 'Назначить ›'}</button></div>`
    + (def.value != null ? `<p class="note cline">Защита двора <b>${num(def.value)}</b>${parts ? ' = ' + parts : ''}</p>` : '')
    + btn('＋ Начать замысел', 'scheme-pick', {}, 'primary', open ? '' : (kinds.find((k) => k.reasonRu) || {}).reasonRu || 'сейчас нельзя', !open)
    + `<p class="note cslots">Места: ${[slot(sl.personal, 'дружеский'), slot(sl.hostile, 'недобрый')].filter(Boolean).join(' · ')}</p>`;
  el.append(...renderSchemes(q, { rp: S.rp, submit: csubmit, refresh: () => refreshSheet(), split: true, onWitan: () => COURT_ACT['court-witan']({ seat: 'Spymaster' }), onHook: (x) => useHook(x, q), onDrop: dropScheme }));
  return el;
}
async function dropScheme(x) {
  if (!(await ask({ kicker: 'Подтвердите', title: 'Бросить замысел', sub: `${x.labelRu} · ${x.target.name}`,
    rows: [['Цена', 'без платы'], ['Что изменится', 'дело остановится, пройденные месяцы пропадут, место под замысел освободится'], ['Когда', 'на следующий день после приказа']], yes: 'Да, бросить' }))) return;
  const r = await csubmit({ kind: 'scheme_decision', scheme: x.id, choice: 'abandon' });
  toast(r.status === 'rejected' ? r.reason || 'Сейчас нельзя' : 'Замысел оставлен: ' + x.target.name, r.status === 'rejected' ? 'bad' : 'good');
  refreshSheet();
}
/** Пустить рычаг (use_hook): только то, что из этого листа можно проверить; брак — через Сваху. */
async function useHook(x, q) {
  const over = x.over, plot = (q.against || []).find((a) => a.ownerKnown && a.owner && String(a.owner.id) === String(over.id));
  const wars = ((S.st && S.st.rel && S.st.rel.myWars) || []);
  const list = [['oath', 'Взять клятву', 'Поклянётся в верности и десять лет будет к вам чуть теплее (+5).', '']];
  if (over.ruler) list.push(['join_war', 'Позвать в вашу войну', 'Встанет на вашу сторону в идущей войне.', wars.length ? '' : 'вы ни с кем не воюете']);
  list.push(['leave_plot', 'Бросить замысел против вас', 'Его недобрый замысел прекратится.', plot ? '' : 'явного замысла против вас за ним нет']);
  let close;
  const el = h('section', { class: 'rp-sheet rp-conf mk-vellum', 'data-screen': 'court-hook', role: 'dialog', 'aria-label': 'Пустить рычаг' },
    h('span', { class: 'mk-bottomsheet__handle' }),
    h('header', { class: 'rp-conf__head' }, h('h2', {}, 'Пустить рычаг'), h('p', {}, `${x.labelRu} · ${over.name}`)),
    h('p', { class: 'note' }, x.strong ? 'Узда останется у вас, но снова пустить её можно только через 10 лет.' : 'Услуга — слабый рычаг: после этого она сгорит.'),
    h('div', { class: 'cpurposes' }, list.map(([purpose, ru, eff, why]) => h('button', { class: 'mk-btn mk-btn--secondary mk-btn--block', type: 'button', disabled: !!why, onclick: async () => {
      const r = await csubmit({ kind: 'use_hook', over: over.id, purpose, arg: null });
      if (r.status === 'rejected') { toast(r.reason || 'Сейчас нельзя', 'bad'); return; }
      close(); toast(`${ru}: ${over.name}`, 'good'); refreshSheet();
    } }, h('span', { class: 'btn__label' }, ru, h('small', { class: why ? 'mk-btn__reason' : '' }, why || eff))))),
    h('footer', { class: 'rp-conf__foot' }, h('button', { class: 'mk-btn mk-btn--tertiary mk-btn--block', type: 'button', onclick: () => close() }, 'Отмена')));
  close = pushLayer(el, { kind: 'sheet', name: 'court-hook' });
}

// ── Лист ─────────────────────────────────────────────────────────────────────
export async function courtSheet(target, tab, cur) {
  let t = tab || target || lastTab();
  const laws = t === 'laws' || target === 'laws';
  if (laws) t = 'witan';
  if (!TABS.some(([id]) => id === t)) t = 'me';
  const title = 'Двор', sub = (S.ruler && S.ruler.name) || S.st.hud.realmName;
  if (t === 'me') { // без ролевого слоя «Я» — прежний лист персонажа под той же полосой
    const r = await SHEETS.character('');
    return { ...r, tab: 'me', tabs: null, tabsHtml: courtTabs('me') };
  }
  let body, after = null;
  const jump = cur && !cur.jumped ? (cur.prefill || {}) : {}; // прокрутка к месту — один раз, а не на каждом обновлении листа
  if (t === 'witan') {
    body = await witanBody(cur) + `<div id="court-laws">${sec('Законы', await lawsBody())}</div>`;
    visit('witan');
    after = (root) => { wireWitan(root); if (laws || jump.laws) reach(root, '#court-laws'); else if (jump.seat) reach(root, '#court-seat-' + jump.seat); };
  } else if (t === 'diplomacy') {
    body = await diplomacyBody();
    after = (root) => { const d = root.querySelector('.cfar'); if (d) d.addEventListener('toggle', () => { farOpen = d.open; if (d.open) fillFaces(root); }); fillFaces(root); };
  } else {
    body = await schemesBody();
    after = (root) => { fillFaces(root); if (jump.due) reach(root, '#court-due'); };
  }
  if (cur) cur.jumped = true;
  return { title, sub, tab: t, tabsHtml: courtTabs(t), body, noRefresh: t === 'witan', after };
}
function reach(root, sel) { const el = root.querySelector(sel); if (el) root.scrollTop += el.getBoundingClientRect().top - root.getBoundingClientRect().top - 6; }

export const COURT_ACT = {
  async 'court-tab'(d) {
    if (S.sheet && S.sheet.kind === 'court' && d.tab !== 'me') { S.sheet.tab = d.tab; S.sheet.target = ''; S.sheet.prefill = null; await refreshSheet(true); return; }
    await openCourt(d.tab);
  },
  'court-hint'(d, el) { hintDone(d.id); const box = el && el.closest('.chint'); if (box) box.remove(); },
  async 'court-witan'(d) { await openCourt('witan', { seat: d.seat, task: d.seat === 'Spymaster' ? 'Watch' : null }); },
  async 'court-due'(d, el) { if (el) el.remove(); await openCourt('schemes', { due: true }); },
  // лист человека открывается поверх «Двора»: закрыли — вернулись к той же строке
  async 'court-person'(d) { if (S.rp && await S.rp.openCharacter(d.id)) return; await openSheet('character', d.id); },
  'court-warmap'(d) { closeSheet(); WHOIS_ACT['wars-show']({ war: d.war }); },
  async 'court-war'(d) { S.rp.closeAll(); await openSheet('war', d.war); },
  async 'court-wed'(d) { S.rp.closeAll(); await openSheet('matchmaker', d.id); },
  async 'court-deed'(d) { await S.rp.openActions(d.id, { focus: d.deed }); },
  async howattack(d) { S.rp.closeAll(); await openSheet('county', d.county, 'war'); },
  async ally(d) {
    const [f, q] = await Promise.all([cf('alliance_quote', { partner: d.id }), cq('diplomacy')]);
    if (f.error) { toast(NO_ANSWER, 'bad'); return; }
    const r = (q.rulers || []).find((x) => String(x.id) === String(d.id)) || {};
    const m = /^(Без платы)\.?\s*(.*)$/s.exec(f.textRu || '');
    if (!(await ask({ kicker: 'Подтвердите', title: 'Предложить союз', sub: [r.nameRu, r.titleRu].filter(Boolean).join(' · '),
      rows: [['Цена', m ? 'без платы' : null], ['Что изменится', m ? m[2] : f.textRu], ['Он к вам', f.have != null ? `${signed(f.have)}, для союза нужно ${signed(f.need)}` : null], ['Когда', f.ok ? 'на следующий день после приказа' : null]],
      yes: 'Да, предложить', reason: f.ok ? '' : low(f.reasonRu) || 'сейчас нельзя' }))) return;
    if (!(await submit({ kind: 'propose_alliance', partner: d.id }, 'Союз заключён: ' + (r.nameRu || '')))) return;
    if (S.rp.layers()) { S.rp.closeAll(); await S.rp.openCharacter(d.id); }
  },
  async 'scheme-pick'() { await S.rp.openSchemePick(); },
};

/** Крючки для ролевого слоя: он не знает о листах игры (стенд rp.html живёт без них). */
export function courtHooks() {
  return {
    tabs() { const el = h('nav', { class: 'court-tabs', role: 'tablist', 'aria-label': 'Двор' }); el.innerHTML = courtTabs('me'); return el; },
    treaties: treatiesBlock,
    query: cq, submit: csubmit, face: faceHtml, fillFaces,
    changed: () => { cq('rp.intrigue'); },
  };
}
