// Лист «Двор» (20 §1.3): Я · Витан (с «Законами») · S29 Дипломатия · S30 Замыслы, и блок «Держава и договоры»
// на листе чужого правителя. Только отображение и приказы; все числа и отказы — из ответов хоста (договор 20 §8.3).
import { S, esc, num, dec, signed, submit, toast, openSheet, closeSheet, closeWindow, refreshSheet, openCharacterSheet } from '../app.js';
import { SHEETS, btn, win, close } from '../screens.js';
import { h, pushLayer, years } from '../rp/core.js';
import { renderSchemes } from '../rp/schemes.js';
import { WHOIS_ACT } from '../war/whois.js';
import { sinceRu } from '../war/relations.js';
import { termsList } from './realm.js';
import { MENU_FIX, fixtures, menuQuery, menuForecast, NO_ANSWER, errorNote, summary, section, fold, hint, opBadge, faceHtml, fillFaces,
  lastTab, registerBadge, visit, tabBadge, badgeHtml, menuBadges } from './common.js';

const TABS = [['me', 'Я', 'target-character'], ['witan', 'Витан', 'emblem-council'], ['diplomacy', 'Дипломатия', 'seal'], ['schemes', 'Замыслы', 'emblem-plot']];
const dayRu = (iso) => sinceRu(iso).replace(/^с /, '');
const yearOf = (iso) => { const m = /^(-?\d+)-/.exec(String(iso || '')); return m ? Number(m[1]) : ''; };
const low = (s) => (s ? s[0].toLowerCase() + s.slice(1) : '');

// ── Полоса вкладок и значки ───────────────────────────────────────────────────
// Значок пояса «Двор» = Я + Дипломатия + Замыслы (20 §1.6)
registerBadge({ belt: 'court', tab: 'me', live: (st) => st.pending || 0 });
registerBadge({ belt: 'court', tab: 'diplomacy', query: 'diplomacy' });
registerBadge({ belt: 'court', tab: 'schemes', query: 'rp.intrigue', on: () => !!S.rp });
/** Полоса .court-tabs — одна и та же в листе «Двор» и на листе своего правителя. */
export function courtTabs(active) {
  return TABS.map(([id, label, ic]) => {
    const on = id === active;
    return `<button class="tab court-tab${on ? ' is-on' : ''}" type="button" role="tab" aria-selected="${on}" data-act="court-tab" data-tab="${id}"><i class="mk-i mk-i--${ic}" aria-hidden="true"></i>${label}${badgeHtml(tabBadge(id))}</button>`;
  }).join('');
}
/** Открыть «Двор» на вкладке; без вкладки — на последней (по умолчанию «Я» — лист правителя). */
export async function openCourt(tab, prefill) {
  const t = tab || lastTab('court', 'me');
  if (S.rp) S.rp.closeAll();
  if (t === 'me' && await openCharacterSheet('')) { visit('court', 'me'); return; }
  await openSheet('court', '', t, prefill);
}

// ── Витан и Законы (перенесены из Державы) ───────────────────────────────────────
const SEATS = [
  ['Treasurer', 'Казначей', 'stewardship', 'Хозяйство', [['Develop', 'Обустраивать графство', true], ['Taxes', 'Собирать подати', false]]],
  ['Marshal', 'Воевода', 'martial', 'Меч', [['Defend', 'Укрепить рубеж', true], ['Levy', 'Сбор ополчения', true]]],
  ['Envoy', 'Посланник', 'diplomacy', 'Слово', []],
  ['Spymaster', 'Соглядатай', 'intrigue', 'Тень', [['Watch', 'Дозор', false], ['GuardCourt', 'Беречь двор', false], ['FindSecrets', 'Искать тайны', false]]],
  ['Chaplain', 'Духовник', 'learning', 'Книга', [['Church', 'Ладить с церковью', false]]]];
const cap = (s) => (s ? s[0].toUpperCase() + s.slice(1) : s);
const shortLand = (n) => String(n || '').replace(/\s*\(.*\)\s*$/, '');
/**
 * Задачи места — строками выбора: имя, что даст (слова хоста) и отметка нынешней. Касание раскрывает строку: где
 * (для задач о земле) и «Поручить». tasks: [{ task, ru, land, effects: [[графство | '', слова]] }]; now — { task, county }.
 */
function taskRows(seat, tasks, now, lands, open) {
  return `<div class="ctasks" role="group" aria-label="Что поручить">${tasks.map((t) => {
    const on = t.task === now.task, at = t.land ? ((on && lands.find((l) => l.id === now.county)) || lands[0] || {}).id || '' : '';
    const eff = (t.effects.find(([c]) => !t.land || c === at) || [])[1] || '', weak = /не действует|не увидит/.test(eff);
    const body = `<i class="ctask__m" aria-hidden="true">${on ? '✓' : ''}</i><span class="ctask__t"><b>${esc(t.ru)}</b>${on ? ' <em>поручено</em>' : ''}<small class="ctask__e${weak ? ' bad' : ''}">${esc(eff)}</small></span>`;
    if (on && !t.land) return `<div class="ctask is-on" data-task="${esc(t.task)}" aria-current="true"><div class="ctask__b">${body}</div></div>`;
    const shown = open === t.task;
    return `<div class="ctask${on ? ' is-on' : ''}${shown ? ' is-open' : ''}" data-task="${esc(t.task)}"${on ? ' aria-current="true"' : ''} data-effects="${esc(JSON.stringify(t.effects))}">
      <button type="button" class="ctask__b" data-act="task-pick" data-seat="${seat}" data-task="${esc(t.task)}" aria-expanded="${shown}">${body}<i class="ctask__go" aria-hidden="true">▾</i></button>
      <div class="ctask__more"${shown ? '' : ' hidden'}>${t.land ? `<div class="ctask__lands" role="group" aria-label="В каком графстве">${lands.map((l) => `<button type="button" class="chip${l.id === at ? ' is-on' : ''}" aria-pressed="${l.id === at}" data-act="task-land" data-county="${esc(l.id)}">${esc(shortLand(l.name))}<small>обжитость ${num(l.dev)}</small></button>`).join('')}</div>` : ''}
      ${btn('Поручить', 'task', { seat, task: t.task, county: at, name: t.ru }, 'primary', on ? 'сейчас: ' + shortLand((lands.find((l) => l.id === now.county) || {}).name) : '')}</div></div>`;
  }).join('')}</div>`;
}
export async function witanBody(cur) {
  const c = await S.host.query('council', {});
  if (!c || c.error) return errorNote('о Витане');
  const pre = (cur && cur.prefill) || {}, lands = c.domain || [];
  let body = '<p class="note">Витан — совет знати и епископов при короле. Член витана с задачей сам работает каждый месяц.</p>';
  for (const [seat, ru, skill, skillRu, tasks] of SEATS) {
    const sv = (c.seats || []).find((x) => cap(x.seat) === seat) || {};
    const has = !!sv.member && sv.member !== '0';
    const all = (c.candidates || []).filter((x) => !x.seat || x.seat === seat).sort((a, b) => b[skill] - a[skill]);
    const cands = all.slice(0, 12);
    const now = all.find((x) => x.id === sv.member);
    if (now && !cands.includes(now)) cands.unshift(now);
    const mood = has && c.opinions && c.opinions[sv.member];
    const face = has ? faceHtml(sv.member, sv.memberRu, 44) : '<span class="cface cface--none" aria-hidden="true"><b>?</b></span>';
    const who = `${face}<span class="crow__t"><b>${has ? esc(sv.memberRu) : 'место пусто'}</b>${has ? `<small>${skillRu} ${num(sv.skill)}${now && now.age != null ? ' · ' + years(now.age) : ''}</small>` : ''}${mood && mood.op != null ? `<span class="crow__op">к вам ${opBadge(mood.op, mood.opZoneRu, mood.opZone)}</span>` : ''}${mood && mood.plottedRu ? `<small class="bad seat__plot"><i class="mk-i mk-i--warning mk-i--16" aria-hidden="true"></i>${esc(mood.plottedRu)}</small>` : ''}</span>`;
    const task = cap(sv.task), at = lands.find((l) => l.id === sv.target || l.packed === sv.target);
    const busy = has && tasks.some(([t]) => t === task);
    body += `<div class="seat" id="court-seat-${seat}"><div class="seat__head"><b>${ru}</b>${has && tasks.length && !busy ? '<small class="seat__idle"><i class="mk-i mk-i--warning mk-i--16" aria-hidden="true"></i>без дела — поручите ниже</small>' : ''}</div>
      ${seat === 'Spymaster' ? '<p class="note cgloss">В игре — тот, кто слушает двор.</p>' : ''}
      ${has ? `<button type="button" class="crow seat__who" data-act="court-person" data-id="${esc(sv.member)}">${who}<i class="crow__go" aria-hidden="true">›</i></button>` : `<div class="crow seat__who">${who}</div>`}`;
    if (tasks.length && has) {
      const eff = (c.taskEffects || []).filter((x) => cap(x.seat) === seat);
      body += taskRows(seat, tasks.map(([t, n, land]) => ({ task: t, ru: n, land, effects: eff.filter((x) => cap(x.task) === t).map((x) => [x.county || '', x.effectRu]) })),
        { task, county: at && at.id }, lands, pre.seat === seat && pre.task !== task ? pre.task : null);
    }
    // человек на месте меняется редко: список — под строкой, а у пустого места он открыт сразу
    body += cands.length ? fold('witan:' + seat, `<span class="mfold__t"><small>${has ? 'Назначить другого' : 'Кого назначить'}</small></span>`,
      `<select id="seat-${seat}" aria-label="${ru}: кого назначить" data-member="${esc(has ? sv.member : '')}">${cands.map((x) => `<option value="${esc(x.id)}"${x.id === sv.member ? ' selected' : ''}>${esc(x.name)} · ${years(x.age)} · ${skillRu} ${x[skill]}</option>`).join('')}</select>
      <div class="seat__do"${now ? ' hidden' : ''}><p class="note seat__eff" role="status"></p>${btn('Назначить', 'appoint', { seat, ru }, 'primary')}</div>`, { cls: 'mfold--thin seat__fold', open: !has || !!(mood && mood.plottedRu) }) : '<p class="note">Назначить некого.</p>';
    body += '</div>';
  }
  return body;
}
export async function lawsBody() {
  const d = await S.host.query('ifidie', {});
  if (!d || d.error) return errorNote('о законах');
  const row = (k, v) => `<dt>${esc(k)}</dt><dd>${v}</dd>`;
  return `<dl class="kv">${row('Закон наследования', esc(d.lawRu))}${row('Наследник', d.heir && d.heir !== '0' ? `<button class="lnk" data-act="court-person" data-id="${esc(d.heir)}">${esc(d.heirName + ', ' + years(d.heirAge))}</button>` : '<span class="bad">нет</span>')}${row('Путь', esc(d.routeRu || ''))}</dl>`
    + btn('Если я умру…', 'open', { sheet: 'ifidie', target: '' }, 'gilded');
}
/** «Назначить» появляется, когда в списке выбран другой человек. */
function wireWitan(root) {
  for (const [seat] of SEATS) {
    const who = root.querySelector('#seat-' + seat), b = root.querySelector(`[data-act=appoint][data-seat=${seat}]`);
    if (!who || !b) continue;
    // до приказа: что даст та же задача с другим человеком и как он к вам — слова хоста (appoint_quote)
    let seq = 0;
    const eff = b.closest('.seat__do').querySelector('.seat__eff');
    const sync = async () => {
      const same = who.value === who.dataset.member, at = ++seq;
      b.closest('.seat__do').hidden = same;
      eff.textContent = '';
      if (same) return;
      b.dataset.name = who.selectedOptions[0].textContent.split(' · ')[0];
      const q = await menuForecast('appoint_quote', { seat, character: who.value });
      if (at !== seq || q.error) return;
      eff.innerHTML = [q.taskRu ? `<b>${esc(q.taskRu)}</b>: ${q.nowRu && q.nowRu !== q.thenRu ? `${esc(low(q.nowRu))} → ${esc(low(q.thenRu))}` : esc(low(q.thenRu)) + (q.nowRu ? ' — как и сейчас' : '')}` : '',
        q.op != null ? `к вам ${opBadge(q.op, q.opZoneRu, q.opZone)}` : '', q.plottedRu ? `<b class="bad">${esc(q.plottedRu)}</b>` : ''].filter(Boolean).join('<br>');
    };
    who.addEventListener('change', sync); sync();
  }
}

// ── S29 Дипломатия ───────────────────────────────────────────────────────────
const HINT_DIP = 'Здесь все государи за вашими рубежами: кто союзник, кто враг, кто с кем воюет. Коснитесь имени — откроется, что он о вас думает и что можно ему предложить.';
function allianceRu(a) { return a ? `${a.kind === 'marriage' ? 'брачный' : 'договорной'} союз${a.since ? ' с ' + yearOf(a.since) + ' года' : ''}` : ''; }
/** Вольный вассал (§9.5): в чужие державы не входит, но ведёт свои войны и союзы. */
function freeRow(r) {
  const f = r.free || {}, facts = [r.ours ? 'ваш вольный вассал' : 'вольный вассал: ' + esc(r.liegeRealmRu || r.liegeRu || '')];
  facts.push((r.wars || []).length ? '<b class="bad">воюет: ' + r.wars.map((w) => esc(w.nameRu)).join(', ') + '</b>' : 'войн не ведёт');
  if ((r.allies || []).length) facts.push('в союзе: ' + r.allies.map((a) => esc(a.nameRu)).join(', '));
  return `<button class="crow crow--free" type="button" data-act="court-person" data-id="${esc(r.id)}">${faceHtml(r.id, r.nameRu)}
    <span class="crow__t"><b>${esc(r.nameRu)}</b><small class="crow__title">${esc(r.titleRu || '')}</small><small>${facts.join(' · ')}</small>
      <span class="crow__op">к вам ${opBadge(r.opToUs, r.opToUsZoneRu, r.opToUsZone)}</span>${r.ours && f.consentRu ? `<small class="crow__ask${f.consents ? ' good' : ''}">${esc(low(f.consentRu))}</small>` : ''}</span>
    <i class="crow__go" aria-hidden="true">›</i></button>`;
}
const bordersRu = (r) => (r.borders ? (r.bySea ? 'через море' : 'граничит') : 'не граничит');
function rulerRow(r) {
  const facts = [];
  if (r.atWarWithUs) facts.push('<b class="bad">воюет с вами</b>');
  if (r.alliance) facts.push(`<b class="good">${esc(allianceRu(r.alliance))}</b>`);
  for (const w of r.wars || []) facts.push(`<b>${w.withUs ? 'воюет рядом с вами' : 'воюет'}: ${esc(w.textRu)}</b>`);
  facts.push(bordersRu(r));
  if (r.grievance) facts.push('<span class="bad">есть обида</span>');
  if (r.truceUntil) facts.push('перемирие до ' + esc(dayRu(r.truceUntil)));
  const ask = r.alliance || r.atWarWithUs || !r.allianceCheck ? '' : r.allianceCheck.ok
    ? '<small class="crow__ask good"><i class="mk-i mk-i--check mk-i--16" aria-hidden="true"></i>союз возможен</small>'
    : r.allianceCheck.reasonRu ? `<small class="crow__ask">союз: ${esc(low(low(r.allianceCheck.reasonRu).replace(/^он[аи]? не хо[чт]\S*: /, '')))}</small>` : '';
  return `<button class="crow crow--${esc(r.group)}" type="button" data-act="court-person" data-id="${esc(r.id)}">${faceHtml(r.id, r.nameRu)}
    <span class="crow__t"><b>${esc(r.nameRu)}</b><small class="crow__title">${esc(r.titleRu || r.realmRu || '')}</small>
      <small>${facts.join(' · ')}</small>${r.alliance && r.alliance.helpRu ? `<small>${esc(r.alliance.helpRu)}</small>` : ''}
      <span class="crow__op">к вам ${opBadge(r.opToUs, r.opToUsZoneRu, r.opToUsZone)}<small>от вас ${signed(r.opFromUs)}</small></span>${ask}</span>
    <i class="crow__go" aria-hidden="true">›</i></button>`;
}
async function diplomacyBody() {
  const q = await menuQuery('diplomacy');
  if (q.error) return errorNote('о соседях');
  visit('court', 'diplomacy', q.badge);
  const s = q.summary || {};
  const by = (g) => (q.rulers || []).filter((r) => r.group === g);
  const ally = by('ally'), foe = by('foe'), near = by('neighbour'), far = by('far');
  const env = q.envoy;
  let body = summary(`<b>${s.wars ? 'Война' : 'Мир'}</b> · союзов ${num(s.allies)} · войн ${num(s.wars)} · перемирий ${num(s.truces)}`,
    env ? `Посланник: ${esc(env.nameRu)} · Слово ${num(env.skill)}` : 'Место Посланника пусто <button class="lnk" data-act="court-witan" data-seat="Envoy">Назначить ›</button>')
    + hint('diplomacy', HINT_DIP);
  if ((q.ourWars || []).length) body += section('Наши войны', q.ourWars.map((w) => `<button class="crow crow--war" type="button" data-act="open" data-sheet="war" data-target="${esc(w.id)}"><span class="cface cface--war" aria-hidden="true"><i class="mk-i mk-i--war"></i></span>
    <span class="crow__t"><b>${esc(w.nameRu)}</b><small>против: ${esc(w.enemyRu)}</small>${w.scorePct != null ? `<small>перевес <b class="${w.scorePct < 0 ? 'bad' : 'good'}">${signed(w.scorePct)} %</b></small>` : ''}</span><i class="crow__go" aria-hidden="true">›</i></button>`).join(''), { count: q.ourWars.length, id: 'ours' });
  body += section('Союзники', ally.map(rulerRow).join('') || '<p class="note">Союзников нет. Союз даёт брак или договор: соседу нужно быть к вам расположенным (+25 и выше).</p>', { count: ally.length || null, id: 'ally' });
  const free = q.freeVassals || [];
  if (free.length) body += section('Вольные вассалы', free.map(freeRow).join('') + (free[0].free ? fold('diplomacy:free', '<span class="mfold__t"><small>Что значит «вольный»</small></span>', termsList(free[0].free), { cls: 'mfold--thin' }) : ''), { count: free.length, id: 'free' });
  if (near.length) body += section('Соседи', near.map(rulerRow).join(''), { count: near.length, id: 'near' });
  if (foe.length) body += section('Угрозы и недруги', foe.map(rulerRow).join(''), { count: foe.length, id: 'foe' });
  if (far.length) body += fold('diplomacy:far', `<span class="mfold__t"><b>Дальние</b><small>${num(far.length)} ${far.length === 1 ? 'государь' : 'государей'} за чужими землями</small></span>`, far.map(rulerRow).join(''));
  const others = q.otherWars || [];
  if (others.length) body += section('Чужие войны', '<p class="note">Воюют другие — не вы.</p>' + others.map((w) => {
    const seen = S.st && S.st.rel && (S.st.rel.wars || []).find((x) => String(x.id) === String(w.id) && (x.front || []).length);
    return `<div class="cother"><p><i class="mk-i mk-i--war mk-i--16" aria-hidden="true"></i><span><b>${esc(w.attackerRu)}</b> против: <b>${esc(w.defenderRu)}</b>${w.since ? `<small>${esc(sinceRu(w.since))}</small>` : ''}</span></p>
      ${btn('Показать на карте ›', 'court-warmap', { war: w.id }, '', seen ? '' : 'где идут бои — вестей нет', !seen)}</div>`;
  }).join(''), { count: others.length, id: 'others' });
  return body;
}

// ── «Держава и договоры» на листе чужого правителя (S9R) ─────────────────────────
/** Блок для S9R: null — человек не государь другой державы. Кнопки берут отказ из тех же проверок, что и приказы. */
async function treatiesBlock(c) {
  const id = c.person.id;
  if (!c.person.ruler) return null;
  const q = await menuQuery('diplomacy');
  const box = (inner) => { const el = h('section', { class: 'rp-sec ctreaty' }); el.innerHTML = `<h3 class="rp-sec__title"><span>Держава и договоры</span></h3>${inner}`; return el; };
  if (q.error) {
    const p = await S.host.query('character', { id }).catch(() => null);
    return p && !p.error && (!p.liege || p.liege === '0') ? box(errorNote('о договорах')) : null;
  }
  const r = (q.rulers || []).find((x) => String(x.id) === String(id));
  if (!r) return null;
  const [acts, match] = await Promise.all([S.rp.api.query('rp.interactions', { target: id }).catch(() => null), S.host.query('matchmaker', { id }).catch(() => null)]);
  const find = (a) => ((acts && acts.groups) || []).flatMap((g) => g.actions || []).find((x) => x.action === a);
  const deed = (a, label) => { const x = find(a); return x ? btn(label, 'court-deed', { id, deed: a }, '', x.available ? x.costRu || '' : x.whyRu || 'сейчас нельзя', !x.available) : ''; };
  const lines = [`${esc(r.realmRu)} · графств ${num(r.counties)} · ${r.borders ? (r.bySea ? 'от вас через море' : 'граничит с вами') : 'не граничит с вами'}`,
    [r.faithRu ? 'вера: ' + esc(r.faithRu) : '', r.cultureRu ? 'обычай: ' + esc(r.cultureRu) : ''].filter(Boolean).join(' · ')];
  if (r.atWarWithUs) lines.push('<b class="bad">Вы воюете друг с другом</b>');
  if ((r.wars || []).length) lines.push(`Воюет: ${r.wars.map((w) => esc(w.textRu)).join(', ')}`);
  lines.push(r.alliance ? `<b class="good">${esc(cap(allianceRu(r.alliance)))}</b>${r.alliance.helpRu ? ': ' + esc(r.alliance.helpRu) : ''}` : 'Союза нет');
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
    ${btn(r.alliance && ac.ok ? 'Скрепить союз договором' : 'Предложить союз', 'ally', { id }, ac.ok ? 'primary' : '', ac.ok ? 'он согласен' : low(ac.reasonRu) || 'сейчас нельзя', !ac.ok)}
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
  const q = S.rp ? await menuQuery('rp.intrigue') : { error: 'no rp' };
  if (q.error) { el.innerHTML = errorNote('о замыслах'); return el; }
  visit('court', 'schemes', q.badge);
  const spy = q.spymaster, def = q.defence || {}, sl = q.slots || {};
  const kinds = q.kinds || [], open = kinds.some((k) => k.ok);
  const slot = (x, ru) => (x ? `${ru} ${num(x.used)} из ${num(x.max)}` : '');
  const parts = (def.parts || []).map((p) => `${esc(p.ru)} ${num(p.v)}`).join(' + ');
  el.innerHTML = hint('schemes', HINT_SCH)
    + `<div class="cspy">${spy ? faceHtml(spy.id, spy.nameRu, 44) : '<span class="cface cface--none" aria-hidden="true"><b>?</b></span>'}
      <div class="cspy__t"><b>${spy ? 'Соглядатай: ' + esc(spy.nameRu) : 'Место Соглядатая пусто'}</b><small>${spy ? `Тень ${num(spy.skill)} · ${esc(spy.taskRu ? low(spy.taskRu) : 'без задачи')}` : 'двор никто не слушает'}</small>${spy && spy.lastRu ? `<small>${esc(spy.lastRu)}</small>` : ''}${spy && spy.plottedRu ? `<small class="bad">${esc(spy.plottedRu)}: сам на себя он не донесёт</small>` : ''}</div>
      <button class="lnk" data-act="court-witan" data-seat="Spymaster">${spy ? (spy.plottedRu ? 'Назначить другого ›' : 'В витан ›') : 'Назначить ›'}</button></div>`
    + (def.value != null ? `<p class="note cline">Защита двора <b>${num(def.value)}</b>${parts ? ' = ' + parts : ''}. Чем она выше, тем труднее чужому замыслу против вас.</p>` : '')
    + (spy && (spy.tasks || []).length ? fold('schemes:spy', `<span class="mfold__t"><b>Что делает Соглядатай</b><small>${esc((spy.tasks.find((t) => t.current) || {}).effectRu || 'без дела — выберите задачу')}</small></span>`, taskRows('Spymaster', spy.tasks.map((t) => ({ task: t.task, ru: t.ru, land: false, effects: [['', t.effectRu]] })), { task: spy.task }, [], null), { cls: 'cspyfold' }) : '')
    + btn('＋ Начать замысел', 'scheme-pick', {}, 'primary', open ? '' : (kinds.find((k) => k.reasonRu) || {}).reasonRu || 'сейчас нельзя', !open)
    + `<p class="note cslots">Места: ${[slot(sl.personal, 'дружеский'), slot(sl.hostile, 'недобрый')].filter(Boolean).join(' · ')}</p>`;
  el.append(...renderSchemes(q, { rp: S.rp, submit: csubmit, refresh: () => refreshSheet(), split: true, onWitan: () => COURT_ACT['court-witan']({ seat: 'Spymaster' }), onHook: useHook, onDrop: dropScheme }));
  return el;
}
/** Приказ ролевого слоя. Решения по образцам (?menufix=1) меняют только образец: таких замыслов в партии нет. */
async function csubmit(cmd) {
  if (!MENU_FIX || !['scheme_decision', 'secret_decision', 'use_hook'].includes(cmd.kind)) return S.rp.api.submit(cmd);
  const q = (await fixtures()).map((f) => f.query && f.query['rp.intrigue']).find(Boolean);
  if (cmd.kind === 'scheme_decision') {
    q.due = q.due.filter((d) => d.schemeId !== cmd.scheme);
    q.mine = cmd.choice === 'abandon' ? q.mine.filter((x) => x.id !== cmd.scheme) : q.mine.map((x) => (x.id === cmd.scheme ? { ...x, decision: false, choices: [] } : x));
  } else if (cmd.kind === 'secret_decision') {
    q.due = q.due.filter((d) => d.secretId !== cmd.secret);
    q.secrets = q.secrets.map((x) => (x.id === cmd.secret ? { ...x, decided: true, decisionRu: 'Решено' } : x));
  } else q.hooks = q.hooks.filter((x) => x.strong || x.over.id !== cmd.over);
  q.badge.count = q.due.length;
  S.orders = (S.orders || 0) + 1;
  return { status: 'queued' };
}
async function dropScheme(x) {
  if (!(await ask({ kicker: 'Подтвердите', title: 'Бросить замысел', sub: `${x.labelRu} · ${x.target.name}`,
    rows: [['Цена', 'без платы'], ['Что изменится', 'дело остановится, пройденные месяцы пропадут, место под замысел освободится'], ['Когда', 'на следующий день после приказа']], yes: 'Да, бросить' }))) return;
  const r = await csubmit({ kind: 'scheme_decision', scheme: x.id, choice: 'abandon' });
  toast(r.status === 'rejected' ? r.reason || 'Сейчас нельзя' : 'Замысел оставлен: ' + x.target.name, r.status === 'rejected' ? 'bad' : 'good');
  refreshSheet();
}
/** Пустить рычаг (use_hook): что можно и почему нельзя — ответ хоста (hooks[].purposes), здесь только слова; брак — через Сваху. */
const PURPOSE = {
  oath: ['Взять клятву', 'Поклянётся в верности и десять лет будет к вам чуть теплее (+5).'],
  join_war: ['Позвать в вашу войну', 'Встанет на вашу сторону в идущей войне.'],
  leave_plot: ['Бросить замысел против вас', 'Его недобрый замысел прекратится.'],
  yield_claim: ['Отступиться от притязания', 'Откажется от притязания на вашу землю.'],
};
async function useHook(x) {
  const over = x.over;
  const list = (x.purposes || []).filter((p) => PURPOSE[p.purpose]).map((p) => [p.purpose, ...PURPOSE[p.purpose], p.ok ? '' : low(p.reasonRu) || 'сейчас нельзя']);
  let close;
  const el = h('section', { class: 'rp-sheet rp-conf mk-vellum', 'data-screen': 'court-hook', role: 'dialog', 'aria-label': 'Пустить рычаг' },
    h('span', { class: 'mk-bottomsheet__handle' }),
    h('header', { class: 'rp-conf__head' }, h('h2', {}, 'Пустить рычаг'), h('p', {}, `${x.labelRu} · ${over.name}`)),
    h('p', { class: 'note' }, x.strong ? 'Узда останется у вас, но снова пустить её можно только через 10 лет.' : 'Услуга — слабый рычаг: после этого она сгорит.'),
    list.length ? null : h('p', { class: 'note mnote', role: 'status' }, NO_ANSWER),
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
  let t = tab || target || lastTab('court', 'me');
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
    body = await witanBody(cur) + `<div id="court-laws">${section('Законы', await lawsBody())}</div>`;
    visit('court', 'witan');
    after = (root) => { wireWitan(root); fillFaces(root); if (laws || jump.laws) reach(root, '#court-laws'); else if (jump.seat) reach(root, '#court-seat-' + jump.seat); };
  } else if (t === 'diplomacy') {
    body = await diplomacyBody();
    after = fillFaces;
  } else {
    body = await schemesBody();
    after = (root) => { fillFaces(root); if (jump.due) reach(root, '#court-due'); };
  }
  if (cur) cur.jumped = true;
  return { title, sub, tab: t, tabsHtml: courtTabs(t), body, noRefresh: t === 'witan', after };
}
function reach(root, sel) { const el = root.querySelector(sel); if (el) root.scrollTop += el.getBoundingClientRect().top - root.getBoundingClientRect().top - 6; }

// АП7 (20 §6.4 п. 6): раскрыт замысел против вас; свой замысел ждёт решения. Вид — от автопаузы, слова — хоста
const plotWin = (e, kicker, foot, label, data, tone) => {
  const el = win(kicker + ' · ' + (e.date || S.st.dateText), e.title, { html: `<div class="cplot">${faceHtml(e.who, e.whoRu, 64)}<div><b>${esc(e.whoRu || '')}</b><p>${esc(e.text || '')}</p></div></div><p class="note">${foot}</p>`, actions: btn(label, 'plot-open', data, 'primary') + close('Позже', false) }, tone);
  fillFaces(el);
  return el;
};
export const COURT_WINDOWS = {
  plot_found: async (e) => plotWin(e, 'Двор', e.byGuard ? 'Вам помогла задача «Беречь двор».' : 'Кто бережёт двор, узнаёт о таком раньше: поручите это Соглядатаю.', 'К замыслам', {}, 'bad'),
  scheme_mid: async (e) => plotWin(e, 'Ваш замысел', 'Пока не решите, дело идёт своим чередом.', 'Решить сейчас', { due: 1 }, ''),
};

export const COURT_ACT = {
  async 'court-tab'(d) {
    if (S.sheet && S.sheet.kind === 'court' && d.tab !== 'me') { S.sheet.tab = d.tab; S.sheet.target = ''; S.sheet.prefill = null; await refreshSheet(true); return; }
    await openCourt(d.tab);
  },
  async 'court-witan'(d) { await openCourt('witan', { seat: d.seat }); },
  /** Строка задачи: раскрыть её и свернуть соседние. */
  'task-pick'(d, el) {
    const row = el.closest('.ctask'), open = !row.classList.contains('is-open');
    for (const r of row.parentElement.children) {
      const on = r === row && open, more = r.querySelector('.ctask__more');
      r.classList.toggle('is-open', on); if (more) { more.hidden = !on; r.querySelector('.ctask__b').setAttribute('aria-expanded', String(on)); }
    }
  },
  /** Графство задачи: итог в строке и приказ на кнопке — уже о нём. */
  'task-land'(d, el) {
    const row = el.closest('.ctask'), x = JSON.parse(row.dataset.effects || '[]').find(([c]) => c === d.county);
    row.querySelectorAll('.ctask__lands .chip').forEach((b) => { b.classList.toggle('is-on', b === el); b.setAttribute('aria-pressed', String(b === el)); });
    row.querySelector('[data-act=task]').dataset.county = d.county;
    if (x) row.querySelector('.ctask__e').textContent = x[1];
  },
  async 'court-plots'(d, el) { if (el && el.classList.contains('toast')) el.remove(); await openCourt('schemes'); },
  // из окна АП7: часы не пускаем — игрок идёт решать
  async 'plot-open'(d) { S.holdAfterWin = true; closeWindow(); await openCourt('schemes', d.due ? { due: true } : null); },
  async 'court-due'(d, el) { if (el) el.remove(); await openCourt('schemes', { due: true }); },
  // лист человека открывается поверх «Двора»: закрыли — вернулись к той же строке
  async 'court-person'(d) { if (S.rp && await S.rp.openCharacter(d.id)) return; await openSheet('character', d.id); },
  'court-warmap'(d) { closeSheet(); WHOIS_ACT['wars-show']({ war: d.war }); },
  async 'court-war'(d) { S.rp.closeAll(); await openSheet('war', d.war); },
  async 'court-wed'(d) { S.rp.closeAll(); await openSheet('matchmaker', d.id); },
  async 'court-deed'(d) { await S.rp.openActions(d.id, { focus: d.deed }); },
  async howattack(d) { S.rp.closeAll(); await openSheet('county', d.county, 'war'); },
  async ally(d) {
    const [f, q] = await Promise.all([menuForecast('alliance_quote', { partner: d.id }), menuQuery('diplomacy')]);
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
    query: menuQuery, submit: csubmit, face: faceHtml, fillFaces,
    changed: () => menuBadges(S.st, true),
  };
}
