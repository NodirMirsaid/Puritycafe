// Листы S2–S18 и окна S4/S5/S10–S16 (17 §4). Каждый лист — запрос к хосту (только чтение) и кнопки-приказы.
import { S, toast, esc, num, dec, signed, countyName, countyKey, submit, closeWindow, mk, portrait, medallion, plateFor, BADGE_ICON, isStalled } from './app.js';
import { reportNode, taleWindow } from './war/table.js'; // прежний стол: только сказание «Эшдаун» и записи старых боёв без Кругов
import { lineWindow } from './war/line/table.js';
import { openLive, openPast } from './war/line/live.js';
import { rosterBody, raisePreview, musterDaysRu, gathered, face as warFace, miniBanner } from './war/army.js';
import { normArmy } from './war/contract.js';
import { realmSheet, countyTenure, countyVassal, countySub, countyLocked, tenureBtn, planBtn, domainLimitRu, indexSection, KIND_RU, kindOnce, incomeRow, incomeWarn, incomeAdvice, REALM_WINDOWS } from './menus/realm.js';
import { courtSheet, COURT_WINDOWS } from './menus/court.js';
import { fieldBlock, armyText, FIELD_WINDOWS } from './menus/field.js'; // «Поле края» и малые работы (24 §4)
import { menuQuery, menuForecast, stats } from './menus/common.js';
import { buildArt, placeArt } from './art.js';
import { chaptersSheet, CHAPTER_WINDOWS } from './chapters.js';
import { sfxSettingsHtml } from './sfx.js';
import { feedHtml } from './calm.js';
import { moreHtml } from './lead.js';
import { warWindow, nearWindow, heirPart, callWindow, eventPart, sheetCall } from './war/muster.js';

const row = (k, v) => `<dt>${esc(k)}</dt><dd>${v}</dd>`;
const section = (t, inner) => `<section class="sec"><h3 class="sec__title">${esc(t)}</h3>${inner}</section>`;
const link = (text, sheet, target, tab) => `<button class="lnk" data-act="open" data-sheet="${esc(sheet)}" data-target="${esc(target)}"${tab ? ` data-tab="${esc(tab)}"` : ''}>${esc(text)}</button>`;
export function btn(label, act, data, kind = '', reason = '', disabled = false) {
  const attrs = Object.entries(data || {}).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('');
  const cls = 'mk-btn mk-btn--block ' + (kind === 'primary' ? 'mk-btn--primary' : kind === 'danger' ? 'mk-btn--danger' : kind === 'gilded' ? 'mk-btn--gilded' : 'mk-btn--secondary');
  return `<button class="${cls}" data-act="${act}"${attrs}${disabled ? ' disabled' : ''}><span class="btn__label">${esc(label)}${reason ? `<span class="mk-btn__reason">${esc(reason)}</span>` : ''}</span></button>`;
}
const kindRu = (k) => KIND_RU[String(k || '').toLowerCase()] || k;
const SUPPLY_RU = { green: 'сытно', yellow: 'впроголодь', red: 'голод' };
const cap = (s) => (s ? s[0].toUpperCase() + s.slice(1) : s);
const MONTHS = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];
// Стройки засчитывают месяц работ 1-го числа (месячный расчёт). Первое 1-е число после даты iso, плюс k месяцев.
function firstAfter(iso, k = 0) {
  const m = /^(\d{3,4})-(\d\d)-(\d\d)/.exec(iso || '');
  if (!m) return null;
  let y = Number(m[1]), mo = Number(m[2]) + 1 + k;
  while (mo > 12) { mo -= 12; y++; }
  return [y, mo];
}
export const firstWorkDay = (iso) => { const f = firstAfter(iso); return f ? '1 ' + MONTHS[f[1] - 1] : '1-го числа'; };
export const finishRu = (iso, left) => { const f = firstAfter(iso, Math.max(0, left - 1)); return f ? '1 ' + MONTHS[f[1] - 1] + ' ' + f[0] : ''; };
// «за 18 лет», «за 18,2 года» (после дроби — «года»), «за 1 год»
export const yearsRu = (y) => {
  const n = Math.round(Number(y) * 10) / 10;
  if (!Number.isFinite(n)) return '—';
  if (n % 1) return dec(n) + ' года';
  const a = n % 100, b = n % 10;
  return num(n) + (a > 10 && a < 20 ? ' лет' : b === 1 ? ' год' : b >= 2 && b <= 4 ? ' года' : ' лет');
};
// Причины, по которым стройка стоит (Sheets.StallCodes / StallReason); «waiting» и «none» — не беда, а обычный ход дел.
const STALL_RU = { gold: 'нет денег', raid: 'набег', siege: 'осада', debt: 'долги', workers: 'нет рук', war: 'война' };
export const stallRu = (s) => STALL_RU[String(s || '').toLowerCase()] || String(s || '');
// Коротко для слота: «ждёт 1 февраля» / «идёт» / «стоит: нет денег».
function slotStatus(done, stall) {
  if (isStalled(stall)) return `<small class="bad">стоит: ${esc(stallRu(stall))}</small>`;
  if (String(stall || '').toLowerCase() === 'waiting' || done === 0) return `<small class="muted">ждёт ${esc(firstWorkDay(S.st && S.st.date))}</small>`;
  return '<small class="muted">идёт</small>';
}
// Строка состояния стройки: когда засчитают месяц и когда готово — или почему стоит.
export function buildStatus(done, total, stall) {
  if (isStalled(stall)) return `<small class="bad">стоит: ${esc(stallRu(stall))}</small>`;
  const left = total - done;
  const when = finishRu(S.st && S.st.date, left);
  if (String(stall || '').toLowerCase() === 'waiting' || done === 0) return `<small class="muted">заказано · работы с ${esc(firstWorkDay(S.st && S.st.date))}${when ? ', готово ' + esc(when) : ''}</small>`;
  return `<small class="muted">${when ? 'готово ' + esc(when) : 'идёт'}</small>`;
}
const withLevel = (name, level) => (/ур\.\s*\d/.test(name || '') ? esc(name) : `${esc(name)} <small>ур. ${level}</small>`);
export const dateRu = (iso) => { const m = /^(\d{3,4})-(\d\d)-(\d\d)/.exec(iso || ''); return m ? Number(m[3]) + ' ' + MONTHS[Number(m[2]) - 1] + ' ' + Number(m[1]) : (iso || ''); };
// Источники Вестей: читаемое имя вместо ID (content/sources.yaml)
const SOURCES = { 'src.asc': '«Англосаксонская хроника»', 'src.asser': 'Ассер, «Жизнь короля Альфреда»', 'src.burghal_hidage': 'Бургальная роспись', 'src.hill_rumble1996': 'Hill & Rumble 1996' };
const srcRu = (s) => String(s).replace(/src\.[a-z0-9_]+/g, (id) => SOURCES[id] || id);
// «год / года / лет» и родительный после «в»: «в 61 год», «в 22 года».
const yrs = (n) => { const a = Math.abs(n) % 100, b = a % 10; return num(n) + (a > 10 && a < 20 ? ' лет' : b === 1 ? ' год' : b >= 2 && b <= 4 ? ' года' : ' лет'); };
// Расположение к вам с главной причиной (18 §13): значок как на листе персонажа и строка «почему».
const OPZ = { enemy: 'is-down', cold: 'is-down', neutral: 'is-flat', warm: 'is-up', devoted: 'is-up' };
const opHtml = (x, why = true) => (x && x.op != null
  ? `<span class="rp-op rp-op--${esc(x.opZone)}"><i class="rp-op__arrow ${OPZ[x.opZone] || 'is-flat'}" aria-hidden="true"></i><b>${signed(x.op)}</b><span class="rp-op__zone">${esc(x.opZoneRu || '')}</span></span>${why && x.opWhy ? ` <small class="opwhy">${esc(x.opWhy)}</small>` : ''}`
  : '');
const ageRu = (f) => (f.alive ? yrs(f.age) : f.age > 0 && f.age < 120 ? '† в ' + yrs(f.age) : '†');

/** Прогноз боя словами ведущего: «Возьмём поле в 37 случаях из 100»; биться не с кем — почему. */
const oddsRu = (f) => (!f || f.error ? '' : f.ok === false ? f.whyNotRu || '' : f.chanceTextRu || '');

export const AUTO_KINDS = [
  ['АП1', 'event', 'Весть ждёт решения', true], ['АП2', 'war_declared', 'Нам объявили войну'],
  ['АП2', 'ally_war', 'На союзника напали'],
  ['АП4', 'death', 'Смерть в семье и правителя'], ['АП5', 'battle_start', 'Начало битвы: строй и Наказы'], ['АП6', 'battle', 'Итог битвы'],
  ['АП7', 'plot_found', 'Раскрыт замысел против вас'], ['АП7', 'scheme_mid', 'Ваш замысел на полпути'],
  ['АП8', 'offer', 'Свиток: предложение мира'], ['АП8', 'peace', 'Мир заключён'],
  ['АП9', 'siege_fork', 'Развилка осады'], ['АП10', 'built', 'Стройка завершена'], ['АП11', 'birth', 'Рождение'], ['АП12', 'supply_red', 'Голод в войске'],
  ['АП13', 'raid_rumor', 'Слух о набеге'], ['АП13', 'enemy_near', 'Враг у границы'], ['АП13', 'raid', 'Набег на наши земли'],
  ['АП14', 'ap14', 'Новый совет'], ['—', 'year', 'Итог года'], ['—', 'mustered', 'Войско собрано'], ['—', 'occupied', 'Осада и потеря графства'], ['—', 'command', 'Приказ не исполнен'],
];

function meter(v, label) {
  const p = Math.max(0, Math.min(100, Math.round(v * 100)));
  return `<div class="mk-meter"><div class="mk-meter__bar"><div class="mk-meter__fill" style="--v:${p}%"></div></div>${label ? `<div class="mk-meter__legend"><span>${esc(label)}</span><span>${p} %</span></div>` : ''}</div>`;
}
const effects = (list) => (list || []).map((t) => `<li>${esc(t)}</li>`).join('');

// Прежние адреса «Державы» (20 §1.2): советы, тосты и проверки открывают их по-старому.
export const SHEET_ALIAS = { 'realm/titles': ['realm', 'domain'], 'realm/council': ['court', 'witan'], 'realm/laws': ['court', 'witan', { laws: true }] };

/** «Сбор 3,24 → вам 2,9 зол./мес»: сбор шира и то, что из него доходит до вас, — та же строка, что во «Владениях». */
async function countyTake(q) {
  const d = q.mine ? await menuQuery('domain') : null;
  const c = d && !d.error && [...d.direct.counties, ...d.abstract.counties].find((x) => x.id === q.id);
  return dec(q.income, 2) + (c ? ` → вам <b>${dec(c.take, 2)}</b>` : '') + ' зол./мес';
}

export const SHEETS = {
  // «Главы и дела» (21 «Завязка»): все дела главы, «Дела короля», прошлые главы — js/chapters.js
  chapters: chaptersSheet,
  // ── S2 Графство: Владения (стройки), Войска (фирд края, «Как напасть?»), Обзор ──
  async county(id, tab) {
    const [q, cs] = await Promise.all([S.host.query('county', { id }), S.host.query('county_sheet', { id }).catch(() => null)]);
    const st = S.st;
    const mc = st.map.counties.find((c) => c.id === id) || {};
    const tenure = await countyTenure(q, mc); // наш удел, под элдорменом или у вассала: строим только в уделе
    const vassal = await countyVassal(q, tenure);
    tab = tab || (q.mine ? 'hold' : 'over');
    const tabs = [['hold', 'Поселения'], ['war', q.mine ? 'Войска' : 'Как напасть?'], ['over', 'Обзор']];
    let body = '';
    if (tab === 'over') {
      body += stats([['Обжитость', num(q.development)], ['Ополчение', num(q.levy)], ['Гарнизон', num(q.garrison)]]) + `<dl class="kv kv--plain">${row('Держатель', link(q.holderName || '—', 'character', q.holder))}${row('Держава', esc(q.realmName))}${row('Местность', esc(q.terrain))}
        ${row('Обжитость', num(q.development) + (mc.devUp ? ' <b class="good">↑</b>' : '') + (cs ? ` <small>из ${num(cs.developmentLimit)}, +${dec(cs.growthPerYear, 2)} в год${mc.devUp ? ' — обустраивает Казначей' : ''}</small>` : ''))}${row('Власть', num(q.control) + ' %')}
        ${row('Сбор', await countyTake(q))}${row('Ополчение', num(q.levy))}${row('Прокорм', num(q.supply) + ' воинов')}
        ${row('Укрепления', num(q.fort) + ' · гарнизон ' + num(q.garrison))}${cs && cs.siege ? row('Осада', cs.siege.noWalls ? 'без стен — займут за ' + num(cs.siege.days) + ' дн.' : 'около ' + num(cs.siege.days) + ' дн.') : ''}</dl>`;
      if (mc.pillage) body += '<p class="note bad">Набег: ватага грабит графство прямо сейчас — над полями дым.</p>';
      else if (mc.burnt) body += '<p class="note bad">Земля разорена набегом: гарь, поля пусты, Обжитость упала.</p>';
      else if (mc.ashes) body += '<p class="note">Пепелище после набега: земля оправляется.</p>';
    } else if (tab === 'hold') {
      if (!cs) body += '<p class="note">Сведений о поселениях нет.</p>';
      else {
        if (tenure && tenure !== 'direct') body += countyLocked(q, tenure, vassal);
        body += fieldBlock(cs.field, id);
        for (const h of cs.holdings || []) body += holdingBlock(h, tenure === 'direct');
        if (tenure === 'direct' && (cs.freeSites || []).length) {
          body += section('Свободные места', cs.freeSites.map((f) => {
            const qt = f.quote || {};
            return `<div class="opt opt--art">${placeArt(f.kind)}<div><div class="opt__name">${esc(f.nameRu)} <small>${esc(kindRu(f.kind))}</small></div><div class="opt__sub">${qt.price ? num(qt.price) + ' зол., ' + num(qt.months) + ' мес.' : ''}</div></div>
              ${btn('Основать', 'found', { site: f.site, county: id, place: f.place, type: cap(f.kind), name: f.nameRu }, '', qt.allowed ? '' : qt.refusalRu || 'Сейчас нельзя', !qt.allowed)}</div>`;
          }).join(''));
        }
        if (tenure === 'direct') body += `<div class="chips"><span class="note">Управляющий строит сам:</span><button class="chip${cs.autoBuild ? ' is-on' : ''}" data-act="autobuild" data-county="${esc(id)}" data-on="${cs.autoBuild ? 0 : 1}">${cs.autoBuild ? 'да' : 'нет'}</button></div>` + (q.tenureAction ? section('Чья рука', tenureBtn(id, q.tenureAction)) : '');
      }
    } else {
      body += cs ? fieldBlock(cs.field, id) : ''; // поле, на котором здесь примут бой: своё — для обороны, чужое — куда идём
      if (mc.siege) body += section('Осада', meter(mc.siege.p || 0, mc.siege.mine ? 'наша осада' : 'осаждают') + btn('Открыть осаду', 'open', { sheet: 'siege', target: id }, mc.siege.fork ? 'primary' : ''));
      if (q.armies && q.armies.length) body += section('Войска здесь', '<ul class="list">' + q.armies.map((a) => `<li>${link((a.owner || a.ownerName || 'Войско') + ' — ' + num(a.men), 'army', a.id)}</li>`).join('') + '</ul>');
      if (q.mine) {
        const lq = await S.host.forecast('levy_quote', { county: id }).catch(() => null);
        body += section('Оборона', btn('Поднять фирд края' + (lq && lq.ok && lq.men ? ' · ' + num(lq.men) : ''), 'levy', { county: id }, (st.threats || []).some((t) => t.target === id) ? 'primary' : '', lq && !lq.error ? (lq.ok ? levyTermRu(lq) : lq.whyNotRu || '') : 'местное ополчение, без созыва знамён'));
        const myArmies = st.map.armies.filter((a) => a.rel === 'mine' && a.state !== 'Mustering');
        if (myArmies.length) body += myArmies.slice(0, 3).map((a) => btn('Вести войско из ' + countyName(a.loc) + ' сюда', 'order', { army: a.id, kind: 'Move' }, '', num(a.men) + ' воинов')).join('');
      } else if (q.declare) {
        let inner = '';
        const ok = q.declare.filter((d) => d.ok);
        for (const d of ok) inner += btn('Объявить войну: ' + d.cbName, 'declare', { cb: d.cb, target: d.target }, 'primary', `цель — ${d.targetName}; противник — ${d.defender || ''}; престиж −${num(d.prestigeCost)}`);
        if (q.claim) {
          const c = q.claim;
          if (c.has) inner += `<p class="note good">Притязание на ${esc(q.name)} готово.</p>`;
          else if (c.daysLeft != null) inner += `<p class="note">Притязание готовится: будет ${esc(c.readyOn)} (через ${num(c.daysLeft)} дн.).</p>`;
          else inner += btn(`Готовить притязание — ${c.months} мес., ${num(c.cost)} зол.`, 'claim', { title: c.title }, ok.length ? '' : 'primary', c.ok ? 'законный повод к войне за это графство' : c.reason, !c.ok);
        }
        const mine = st.map.armies.filter((a) => a.rel === 'mine' && a.state !== 'Mustering');
        if (mine.length && st.hud.atWar) inner += mine.slice(0, 2).map((a) => btn('Осадить войском из ' + countyName(a.loc), 'siege-at', { army: a.id, county: id }, '', num(a.men) + ' воинов')).join('');
        const no = q.declare.filter((d) => !d.ok);
        if (no.length) inner += '<details class="why"><summary>Почему нельзя иначе</summary><ul class="list">' + no.map((d) => `<li><b>${esc(d.cbName)}</b>: ${esc(d.reason)}</li>`).join('') + '</ul></details>';
        body += section('Как напасть?', inner);
      }
    }
    const dev = 'Обжитость ' + num(q.development) + (mc.devUp ? ' ↑' : '');
    return { title: q.name, sub: q.realmName, subHtml: tenure ? countySub(q, tenure, dev, vassal) : '', tabs, tab, body };
  },

  // ── S3 Владение: слоты и что можно строить ──
  async holding(id) {
    const h = await S.host.query('holding', { id });
    if (h.error) return { title: 'Владение', body: '<p>Нет сведений.</p>' };
    let body = holdingBlock(h, true, true);
    // во владении идёт стройка: одна строка объяснения вместо «Здесь уже строят» у каждого варианта
    const busy = (h.slots || []).some((s) => s.monthsTotal > 0);
    // своя причина линии (не тот род владения, не та эпоха) приходит от хоста вместо «Здесь уже строят» (BUILD-09)
    const waitsBusy = (o) => busy && !o.allowed && o.refusal === 'AlreadyBuilding';
    // причина стоит внутри блока выбора: к нему прокручивают, и серые кнопки не остаются без объяснения
    let why = '';
    if (busy) why += '<p class="note">Здесь уже строят. Следующую стройку здесь можно заказать, когда закончится нынешняя.</p>';
    // места заняты по всей державе: это сказано один раз сверху, а у строк остаются цена, срок и польза
    const full = (h.options || []).find((o) => o.refusal === 'QueueFull');
    if (full) why += `<p class="note mwarn"><i class="mk-i mk-i--info"></i> <span>${esc(full.refusalRu || 'Все места для строек заняты')}. Стройку можно положить в план: начнётся сама, когда освободится место и хватит денег.</span></p>`;
    // первая польза — главное число строки, крупно; остальное и цена — мелкой строкой
    // постройка, которая меняет поле или усиливает войско, говорит это одной строкой (24 §4.3); шанс дома — прогноз ведущего
    const army = {};
    await Promise.all((h.options || []).filter((o) => o.armyRu).map(async (o) => { const bq = await menuForecast('build_quote', { holding: id, line: o.line }); army[o.line] = armyText(o.armyRu, bq.field); }));
    const forArmy = (o) => (army[o.line] ? `<span class="opt__army"><b>Для войска:</b> ${esc(army[o.line])}</span>` : '');
    const costs = (o) => { const [top, ...rest] = o.effectsRu || [], more = rest.filter((m) => !(o.armyRu && m.split(' ')[0] === o.armyRu.split(' ')[0])); // ополчение названо строкой «Для войска»
      return `${top ? `<b class="opt__gain">${esc(top)}</b>` : ''}<span class="opt__cost">${num(o.price)} зол. · ${num(o.months)} мес.</span>${more.length ? ' · ' + esc(more.join('; ')) : ''}`; };
    const optSub = (o) => (o.allowed || waitsBusy(o) || o.refusal === 'QueueFull' ? costs(o) : o.refusal === 'NoGold' ? `${costs(o)}<br><span class="bad">${esc(o.refusalRu || 'Не хватает денег')}</span>` : esc(o.refusalRu || 'Сейчас нельзя'));
    const buildingOf = (o) => (h.slots || []).find((s) => s.monthsTotal > 0 && s.line === o.line);
    body += '<div id="hold-build">' + why + section(busy ? 'Что построить потом' : 'Что построить', (h.options || []).map((o) => { const b = buildingOf(o); return `<div class="opt opt--art${b ? ' opt--building' : ''}${o.allowed || b ? '' : ' is-off'}">${buildArt(o.line)}<div><div class="opt__name">${withLevel(o.nameRu, o.level)}</div>
      <div class="opt__sub">${b ? `<b class="good">Заказано · строится ${b.monthsDone}/${b.monthsTotal} мес.</b>` : optSub(o)}${b ? '' : forArmy(o)}</div></div>
      ${b ? '' : planBtn(o, id) || btn('Строить', 'build', { holding: id, line: o.line }, '', '', !o.allowed)}</div>`; }).join('') || '<p class="note">Строить нечего.</p>') + '</div>';
    const locks = (h.options || []).filter((o) => o.lockRu);
    if (locks.length) body += section('Закрыто до новшеств', locks.map((o) => `<div class="opt"><div><div class="opt__name"><span class="lock"><i class="mk-i mk-i--lock"></i>${esc(o.lockRu.split(':')[0])}</span></div><div class="opt__sub">${esc(o.lockRu.split(':').slice(1).join(':').trim())}</div></div>${btn('Закрыто', 'build', { holding: id, line: o.line }, '', '', true)}</div>`).join(''));
    return { title: h.nameRu, sub: [kindOnce(h.nameRu, kindRu(h.kind)), 'налог '].filter(Boolean).join(' · ') + dec(h.tax, 2) + ' зол./мес', body };
  },

  // ── S6 Держава: Казна · Владения · Вассалы · Стройки (js/menus/realm.js) ──
  async realm(target, tab, cur) { return realmSheet(target, tab, cur); },

  async treasury() { return SHEETS.realm('treasury'); },

  // ── Войско (пояс): все наши войска, сбор знамён, войны ──
  async armies() {
    const t = await S.host.query('treasury', {});
    const limit = await domainLimitRu(t);
    const plan = await S.host.query('muster_plan', {}).catch(() => null);
    S.musterPlan = plan;
    const mine = S.st.map.armies.filter((a) => a.rel === 'mine');
    // «Эксетер — 0 из 583, все подойдут через 7 дн.»: подошедшие из созванных (бьются только они) и срок последней карты
    let body = mine.length ? '<ul class="list">' + mine.map((a) => `<li>${link(countyName(a.loc) + ' — ' + (a.menText || num(a.men)), 'army', a.id)} <small>${esc(a.stateText)}${a.readyIn ? ', все подойдут через ' + a.readyIn + ' дн.' : ''}</small></li>`).join('') + '</ul>' : `<p class="note">Войско распущено по домам: знамёна созывают по ширам${plan && plan.ok ? ' за ' + musterDaysRu(plan) : ''}.</p>`;
    body += `<dl class="kv">${row('Полная сила', num(t.fullStrength))}${row('Дружина', num(t.menAtArms))}${limit ? row('Удел', limit) : ''}</dl>`;
    body += btn('Созвать знамёна', 'raise', {}, 'primary', t.canRaise ? 'сбор ' + (musterDaysRu(plan) || 'по ширам') + ', содержание войска в поле дорого' : t.raiseReason, !t.canRaise);
    const threats = S.st.threats || [];
    if (threats.length) body += section('Набеги', threats.map((th) => btn(`${th.stageRu}: ${th.raiderName} → ${th.targetName}`, 'raid', { army: th.army }, 'primary', num(th.men) + ' воинов')).join(''));
    const wars = S.st.map.wars.filter((w) => w.mine);
    if (wars.length) body += section('Войны', '<ul class="list">' + wars.map((w) => `<li>${link('Война: ' + w.attacker + ' — ' + w.defender, 'war', w.id)} <small>${esc(w.cb)}${w.score != null ? ', перевес ' + signed(w.score) + ' %' : ''}</small></li>`).join('') + '</ul>');
    body += `<button class="lnk" data-act="win-raise">Что придёт по созыву ▸</button> <button class="lnk" data-act="open" data-sheet="war_codex" data-target="">Ратное дело: что было, что предание ▸</button>`;
    // какие бои игрок ведёт сам — правило партии (команда в журнале), значение отдаёт ведущий
    const mode = S.st.cardBattles || 'big';
    const modes = [['big', 'крупные'], ['all', 'все'], ['never', 'никакие']];
    body += section('Битвы', `<div class="chips chips--fight" role="group" aria-label="Какие бои вести самому"><span class="note">Сам веду бои:</span>${modes.map(([k, ru]) => `<button class="chip${k === mode ? ' is-on' : ''}" data-act="card-battles" data-mode="${k}" aria-pressed="${k === mode}">${ru}</button>`).join('')}</div><p class="note">Остальные ведёт воевода, итог вы увидите.</p>`
      + '<div class="tale"><b>Сказание: Эшдаун, 871</b><p class="note">Бой из летописи по прежним правилам стола: одна карта на Круг. Бои вашего мира идут иначе — тремя Колоннами. На мир не влияет.</p>' + btn('Сыграть сказание', 'war-tale', {}, 'gilded', 'Этельред и Альфред против Хальфдана и Багсекга') + '</div>'
      // стол «Колонны» (спецификация 22): короткое сказание-обучение и проба боя в три Колонны; на мир не влияют
      + '<div class="tale"><b>Сказание: Винчестер, 860</b><p class="note">Первый урок боя на одной Колонне: «Надо», бросок, Запас. Меньше минуты.</p>' + btn('Сыграть сказание', 'line-tale', {}, 'gilded', 'Осрик и Этельвульф против корабельной рати') + '</div>'
      + '<div class="tale"><b>Проба боя</b><p class="note">Колонны, Круги и общий Дух: расстановка, Запас, Приёмы и Наказы. Две-четыре минуты.</p>' + btn('Начать пробу', 'line-trial', {}, 'gilded', 'Уэссекс держит поле у Винчестера') + '</div>');
    return { title: 'Войско', sub: num(S.st.hud.armyRaised) + ' под знамёнами из ' + num(S.st.hud.armyTotal), body };
  },

  // ── Кодекс «Ратное дело» (19 §15): что в бою — условность стола, что — из источников, что — предание ──
  async war_codex() {
    const rel = (r) => `<span class="relchip relchip--${esc(r)}">${esc(r)}</span>`;
    const li = (t, r, src) => `<li>${t} <small>${rel(r)} ${esc(src)}</small></li>`;
    let body = '<p class="note">Буквы надёжности: A — летопись или грамота того времени, B — поздний, но надёжный автор или исследование, C — предание, житие, сага.</p>';
    body += section('Кости и стол', '<ul class="list codex">'
      + li('к20, «Надо N+», Колонны и Дух — условность Ратного стола, а не обычай IX века.', '[ИГРА]', 'правила стола')
      + li('Игра не утверждает, что даны или англы играли в кости.', '[ИГРА]', 'правила стола')
      + li('В зимнем стане Великого войска в Торксее (872–873) нашли свинцовые фишки игры хнефатафл; игральных костей там нет.', 'B', 'Hadley & Richards 2016')
      + '</ul>');
    body += section('Как собирали войско', '<ul class="list codex">'
      + li('Войско шло по ширам за своим элдорменом: «люди Сомерсета, Уилтшира и часть Хэмпшира».', 'A', 'ASC 878')
      + li('Короли бились двумя полками: полк королей и полк ярлов.', 'A', 'ASC 871; Ассер гл. 37')
      + li('Деление на «отборный» и «весь» фирд — [ИГРА], спорная модель: её предложил Hollister, оспаривает Abels.', '[ИГРА]', 'спорная модель')
      + li('Числа войск в игре — [оценка]: летописи почти не дают чисел.', '[оценка]', 'вывод')
      + '</ul>');
    body += section('Предания — в бою их нет', '<p class="note">Эти рассказы известны по поздним текстам. В игре они только здесь, с пометкой «предание».</p><ul class="list codex">'
      + li('Прозвище Ивара «Бескостный» — предание.', 'C', 'саги XIII в.')
      + li('Вожди войска — сыновья Рагнара Лодброка; Рагнар в змеиной яме — предание.', 'C', 'саги XII–XIII вв.')
      + li('Знамя «Ворон», сотканное дочерьми Рагнара, — предание. Взятие знамени в Девоне — в летописи.', 'C', 'Анналы св. Неота; ASC 878 (A)')
      + li('Альфред и сожжённые лепёшки — предание.', 'C', 'Житие св. Неота')
      + li('Альфред-арфист в стане данов — предание.', 'C', 'Вильям Мальмсберийский, XII в.')
      + li('Видение св. Кутберта Альфреду в Этелни — предание.', 'C', 'Historia de sancto Cuthberto')
      + li('Стрелы и волк над головой короля Эдмунда — предание.', 'C', 'Аббон, ок. 985')
      + li('Имя «Убба» — позднее; летопись зовёт его братом Ивара и Хальфдана.', 'C', 'Аббон, Гаймар; ASC 878 (A)')
      + '</ul>');
    return { title: 'Ратное дело', sub: 'кодекс', body, noRefresh: true };
  },

  // ── S7 Войско → Э3 «Состав»: полководец, знать, карты отрядов, колода, разбор Духа; приказы ниже ──
  async army(id) {
    const q = await S.host.query('army', { id });
    if (!q || q.error) return { title: 'Войско', body: '<p>Войска больше нет.</p>' };
    const wa = S.st.war ? S.st.war.armies.find((a) => a.id === id) : null;
    const qn = normArmy(q, wa, S.st) || {};
    const mine = (qn.rel || q.rel) === 'mine';
    // прогноз боя — один на всю игру: слова ведущего (battle_odds)
    if (mine) await Promise.all([...(q.enemies || []).slice(0, 3), ...(qn.enemies || []).slice(0, 3)].map(async (en) => { en.oddsRu = oddsRu(await S.host.forecast('battle_odds', { army: id, target: en.id }).catch(() => null)); }));
    const where = q.locName || countyName(q.loc);
    let info = `<dl class="kv">${q.ownerName ? row('Владелец', link(q.ownerName, 'character', q.owner)) : ''}${where ? row('Где', link(where, 'county', q.loc)) : ''}${row('Состояние', esc(wa && wa.status && wa.status.text ? wa.status.text : q.state || '') + (q.dest && q.dest !== q.loc ? ' → ' + esc(q.destName || q.dest) + (q.eta != null ? ', ≈ ' + q.eta + ' дн.' : '') : ''))}
      ${q.supplyColor ? row('Снабжение', `<span class="dot dot--${esc(q.supplyColor)}"></span>${esc(SUPPLY_RU[q.supplyColor] || q.supplyColor)}${q.supplyLimit != null ? ` <small>(прокорм ${num(q.supplyLimit)})</small>` : ''}`) : ''}
      ${q.levyTerm ? row('Срок ополчения', `<span class="hourglass ${q.levyDays > q.levyTerm ? 'bad' : ''}"><i class="mk-i mk-i--hourglass"></i> в поле ${num(q.levyDays)} дн. из ${num(q.levyTerm)}</span>${q.levyDays > q.levyTerm ? ' <small class="bad">тэны ропщут — распустите</small>' : ''}`) : ''}
      ${q.blocking ? row('Река', '<b class="bad">перекрыта</b> — ладьи не пройдут мимо') : ''}</dl>`;
    let orders = '';
    if (mine) {
      const mustering = (wa || {}).state === 'Mustering' || q.state === 'собирается';
      let o = '<div class="grid2">' + btn('Идти', 'order', { army: id, kind: 'Move' }, 'primary', mustering ? 'выступит, когда подойдёт треть' : 'коснитесь графства на карте') + btn('Осадить', 'order', { army: id, kind: 'Siege' }, '', 'выбрать крепость на карте', mustering) + '</div>';
      if (q.siegeTargets && q.siegeTargets.length) o += '<h4 class="sec__title">Осадить</h4>' + q.siegeTargets.slice(0, 3).map((t) => btn(t.name, 'siege-at', { army: id, county: t.id }, '', `${t.days} дн. пути · укрепления ${t.fort} · гарнизон ${num(t.garrison)}`, mustering)).join('');
      if (q.enemies && q.enemies.length) o += '<h4 class="sec__title">Атаковать</h4>' + q.enemies.slice(0, 3).map((en) => btn(`${en.owner || en.label}: ${en.men != null ? num(en.men) : ''}${en.locName ? ' в ' + en.locName : ''}`, 'attack', { army: id, target: en.id }, en.chance >= 60 ? 'primary' : '', [en.oddsRu, en.days ? en.days + ' дн. пути' : ''].filter(Boolean).join(' · '), mustering)).join('');
      o += '<div class="grid2">' + (q.blocking ? btn('Открыть реку', 'river', { army: id, on: 0 }, '', 'река перекрыта') : btn('Перекрыть реку', 'river', { army: id, on: 1 }, '', mustering || q.order === 'Move' ? 'войско должно стоять у реки' : 'ладьи не пройдут мимо', mustering)) + btn('Распустить', 'disband', { army: id }, 'danger', q.inBattle ? 'идёт битва — нельзя' : 'воины по домам', !!q.inBattle) + '</div>';
      orders = section('Приказы', o);
    } else if (qn.vis !== 'rumor' && (qn.rel || q.rel) !== 'neutral' && (qn.rel || q.rel) !== 'ally' && !((wa && wa.host) && (qn.rel || q.rel) === 'threat')) {
      // «Атаковать» — только врага в войне и набег у наших земель; Великое войско до войны с нами и нейтралов не предлагаем
      const myArmies = (S.st.war ? S.st.war.armies : S.st.map.armies).filter((a) => a.rel === 'mine' && a.state !== 'Mustering');
      if (myArmies.length) {
        let inner = '';
        for (const m of myArmies.slice(0, 3)) {
          const f = await S.host.forecast('battle_odds', { army: m.id, target: id }).catch(() => null);
          inner += btn(`Наше войско из ${countyName(m.loc)} (${m.menText || num(m.men)})`, 'attack', { army: m.id, target: id }, f && f.chance >= 60 ? 'primary' : '', oddsRu(f));
        }
        orders = section('Атаковать', inner);
      }
    }
    const body = info + rosterBody(qn, wa, orders, S.st.war ? S.st.war.armies : []);
    const label = qn.label || (wa && wa.label) || (q.ownerName + ' · ' + num(q.men));
    // своё войско: имя вождя — строкой заголовка, число — под ним; вместе они занимали три строки на телефоне
    const men = (wa && wa.menText) || num(q.men), own = label.endsWith(' · ' + men) ? label.slice(0, -(' · ' + men).length) : label;
    return { title: mine ? own : label, sub: mine ? 'наше войско · ' + gathered(men) : { rumor: 'по вестям', seen: 'по донесениям дозорных', exact: 'видно' }[qn.vis] || '', face: wa && wa.vis !== 'rumor' ? warFace(wa.lead, 52) : '', body };
  },

  // ── S8 Война и Мир ──
  async war(id) {
    const q = await S.host.query('war', { id });
    if (q.error) return { title: 'Война', body: '<p>Эта война окончена.</p>' };
    const score = Number(q.score || 0);
    const pos = (v) => 50 + Math.max(-100, Math.min(100, v)) / 2;
    let body = `<p class="lead">${esc(q.attacker)} против ${esc(q.defender)} — <i>${esc(q.cb)}</i>. Цель: ${esc(q.target)}. Началась ${esc(q.started)}, идёт ${num(q.months)} мес.</p>
      <div class="mk-meter"><div class="mk-meter__bar"><div class="mk-meter__fill" style="--v:${pos(score)}%"></div><div class="mk-meter__mark" style="left:${pos(q.scoreOffer)}%"></div></div>
      <div class="mk-meter__legend"><span>−100</span><span>перевес ${signed(score)} %</span><span>+100</span></div></div>
      <p class="note">Требовать цель войны можно с перевесом ${num(q.scoreOffer)} %, навязать силой — с ${num(q.scoreEnforce)} %.</p>`;
    // зов (23 §2.2): из окна «Война!» сюда ведёт «О войне» — предложение созыва не теряется и здесь
    if (q.side && q.side !== 'None') body = (await sheetCall(id).catch(() => '')) + body;
    body += section('Из чего перевес', '<table class="tbl"><tr><th></th><th>мы</th><th>враг</th></tr>' + (q.parts || []).map((p) => `<tr><td>${esc(p.name)}</td><td class="good">${dec(p.ours)}</td><td class="bad">${dec(p.theirs)}</td></tr>`).join('') + '</table>');
    if (q.armies && q.armies.length) body += section('Войска', '<ul class="list">' + q.armies.map((a) => `<li class="${a.ours ? 'good' : 'bad'}">${link(a.owner + ' — ' + num(a.men), 'army', a.id)} <small>${esc(a.loc)}</small></li>`).join('') + '</ul>');
    let peace = (q.peace || []).map((p) => btn(p.text, 'peace', { war: id, kind: p.kind }, p.kind === 'Demand' ? 'primary' : p.kind === 'Concede' ? 'danger' : '', p.ok ? '' : p.reason, !p.ok)).join('');
    try {
      const bp = await S.host.forecast('buy_peace', { war: id });
      if (bp && bp.price != null && !bp.error) peace += btn('Купить мир: ' + num(bp.price) + ' зол.', 'peace', { war: id, kind: 'BuyPeace' }, '', bp.affordable ? `перемирие на ${bp.truceYears} г. · согласятся ≈ ${Math.round(Number(bp.keepChance || bp.will || 0) * 100)} %` : 'казна не потянет', !bp.affordable);
    } catch (e) { /* мира купить нельзя */ }
    if (q.danegeld && q.danegeld.ok) peace += btn('Мир с войском (откуп): ' + num(q.danegeld.cost) + ' зол.', 'danegeld', { raider: q.danegeld.raider }, '', 'перемирие на ' + q.danegeld.truceYears + ' г.');
    if (peace) body += section('Мир', peace);
    return { title: 'Война', sub: q.cb, body };
  },

  // ── S9 Персонаж: портрет, умения, семья, «Женить», «Если я умру» ──
  async character(id) {
    const q = await S.host.query('character', id ? { id } : {});
    if (q.error) return { title: 'Персонаж', body: '<p>Нет сведений.</p>' };
    let body = `<dl class="kv">${row('Возраст', q.alive ? num(q.age) : '† ' + esc(q.died || ''))}${row('Родился', num(q.born))}${row('Титул', esc(q.title || '—'))}${row('Здоровье', esc(q.health))}
      ${q.liegeName ? row('Сюзерен', link(q.liegeName, 'character', q.liege)) : ''}${q.prisoner ? row('Плен', 'в плену') : ''}</dl>`;
    body += section('Умения', '<div class="skills">' + q.skills.map((s) => `<div class="skill"><b>${num(s.value)}</b><small>${esc(s.name)}</small></div>`).join('') + '</div>');
    if (q.heir && q.heir.id) body += section('Наследник', `<p>${link(q.heir.name, 'character', q.heir.id)} <small>получит титулов: ${q.heir.titles}</small></p>`);
    if (q.family && q.family.length) body += section('Семья', q.family.map((f) => `<div class="person">${medallion({ ...f, culture: q.culture }, 40)}<div class="person__body"><b>${link(f.name, 'character', f.id)}</b><small>${esc(f.role)} · ${ageRu(f)}</small></div></div>`).join(''));
    const acts = [];
    if (q.alive && !q.married && q.age >= 14 && !q.clergy) acts.push(btn('Женить', 'open', { sheet: 'matchmaker', target: q.id }, 'primary', 'Сваха подберёт пару и союз'));
    if (q.player) acts.push(btn('Если я умру…', 'open', { sheet: 'ifidie', target: '' }, 'gilded', 'кто наследует и что потеряем'));
    if (q.player) acts.push(btn('Сваха: женить наследника', 'open', { sheet: 'matchmaker', target: '' }, ''));
    if (acts.length) body += section('Дела', acts.join(''));
    if (q.titles && q.titles.length) body += section('Титулы', '<ul class="list">' + q.titles.map((t) => `<li>${t.tier === 1 ? link(t.name, 'county', t.id) : esc(t.name)}</li>`).join('') + '</ul>');
    return { title: q.name + (q.player ? ' (вы)' : ''), sub: (q.title || '') + (q.alive ? ' · ' + yrs(q.age) : ''), face: portrait(q, 72, q.alive ? 'calm' : 'grief'), body };
  },

  // ── Двор (20 §1.3): Я · Витан с «Законами» · Дипломатия (S29) · Замыслы (S30) — js/menus/court.js ──
  court: courtSheet,

  // ── S15 Сваха ──
  async matchmaker(id) {
    const m = await S.host.query('matchmaker', id ? { id } : {});
    let body = '';
    if (m.subjectBlockerRu) body += `<p class="note bad">${esc(m.subjectName)}: ${esc(m.subjectBlockerRu)}</p>`;
    const cand = (c, star) => {
      const f = c.forecast || {};
      const verdict = f.blocker ? (f.blockerRu || f.blocker) : (c.verdictRu || (f.accepts ? 'Согласятся' : 'Откажут'));
      const ok = !f.blocker && (f.accepts || c.verdictRu === 'Согласятся');
      return `<div class="person">${medallion({ id: c.id, name: c.name, age: c.age, female: true }, 48)}<div class="person__body"><b>${star ? '★ ' : ''}${esc(c.name)}, ${c.age}</b>
        <small>${esc(c.tagRu || '')}${(c.reasonsRu || []).length ? ' · ' + esc(c.reasonsRu.join('; ')) : ''}</small><small><span class="verdict verdict--${ok ? 'ok' : 'no'}">${esc(verdict)}</span></small></div>
        ${btn('Сватать', 'marry', { a: m.subject, b: c.id }, star && ok ? 'primary' : '', '', !!f.blocker)}</div>`;
    };
    if ((m.recommended || []).length) body += section('Сваха советует', m.recommended.map((c) => cand(c, true)).join(''));
    if ((m.more || []).length) body += section('Ещё невесты', m.more.slice(0, 8).map((c) => cand(c, false)).join(''));
    if (!body) body = '<p class="note">Подходящей пары нет.</p>';
    return { title: 'Сваха', sub: 'для: ' + (m.subjectName || '—'), body };
  },

  // ── «Если я умру» (S16-предпросмотр) ──
  async ifidie() {
    const d = await S.host.query('ifidie', {});
    let body = `<dl class="kv">${row('Наследник', d.heir && d.heir !== '0' ? link(d.heirName + ', ' + d.heirAge, 'character', d.heir) : '<span class="bad">нет — род прервётся</span>')}${row('Закон', esc(d.lawRu))}${row('Путь', esc(d.routeRu || ''))}${row('Графств останется', num(d.counties))}</dl>`;
    if ((d.heirTitles || []).length) body += section('Наследник получит', '<p class="note">' + d.heirTitles.map(esc).join(', ') + '</p>');
    if ((d.othersTitles || []).length) body += section('Уйдёт другим', '<p class="note bad">' + d.othersTitles.map(esc).join(', ') + '</p>');
    if ((d.displeased || []).length) body += section('Будут недовольны', '<p class="note">' + d.displeased.map(esc).join(', ') + '</p>');
    if ((d.actionsRu || []).length) body += section('Что сделать сейчас', '<ul class="list">' + d.actionsRu.map((a) => '<li>' + esc(a) + '</li>').join('') + '</ul>' + btn('Сваха: женить наследника', 'open', { sheet: 'matchmaker', target: '' }, 'primary'));
    return { title: 'Если я умру', sub: d.ailing ? 'правитель нездоров' : '', body };
  },

  // ── S11 Осада ──
  async siege(id) {
    const [sq, f] = await Promise.all([S.host.query('siege', { id }), S.host.forecast('siege2', { county: id }).catch(() => null)]);
    let body = meter(sq.progress || (f && f.progress) || 0, sq.besieger || 'осада');
    if (sq.daysLeft != null) body += `<p class="note">Падёт ≈ ${esc(sq.fallsOn)} (через ${num(sq.daysLeft)} дн.). Осаждающих: ${num(sq.men)}, гарнизон ${num(sq.garrison)}.</p>`;
    if (f && !f.error) body += `<dl class="kv">${row('Стены (U)', dec(f.fortU, 1))}${row('Припасы', num(f.supplies) + ' дн.')}${row('Пролом', f.breach ? 'есть' : 'нет')}${row('Штурм', f.assaultAllowed ? 'успех ≈ ' + Math.round(Number(f.assaultChance) * 100) + ' %' : 'рано')}${row('Подкуп', num(f.bribeCost) + ' зол.')}</dl>`;
    if (sq.mine && sq.choices) body += section(sq.fork ? 'Развилка осады' : 'Решение', sq.choices.map((c) => btn(c.name, 'siege-choice', { county: id, choice: c.choice }, c.choice === 'Assault' && sq.fork ? 'primary' : '', c.ok ? c.text : c.reason, !c.ok)).join(''));
    return { title: 'Осада: ' + countyName(id), sub: sq.mine ? 'наша осада' : 'осаждают нас', body };
  },

  // ── S17 Летопись и итог года ──
  async chronicle(all) {
    const q = await S.host.query('chronicle', { all: all === 'all' });
    const wrap = document.createElement('div');
    wrap.insertAdjacentHTML('beforeend', feedHtml()); // всё, что слито, отложено или не показано вестью (js/calm.js)
    const y = S.years[0];
    if (y) wrap.insertAdjacentHTML('beforeend', `<section class="year"><h3 class="sec__title">${esc(y.title)}</h3><dl class="kv">${row('Казна', num(y.gold) + ' <small>' + signed(y.goldDelta) + ' за год</small>')}${row('Графств в уделе', num(y.counties))}${row('В державе', num(y.realm))}${row('Обжитость', num(y.development))}${row('Войско', num(y.army))}</dl></section>`);
    if (S.rp) wrap.insertAdjacentHTML('beforeend', '<button class="mk-btn mk-btn--primary mk-btn--block rp-bookbtn" data-act="rp-annals"><i class="mk-i mk-i--quill mk-i--16"></i> Летопись рода: анналы, правители, памятные дела</button>');
    wrap.insertAdjacentHTML('beforeend', `<div class="chips"><button class="chip${all === 'all' ? '' : ' is-on'}" data-act="open" data-sheet="chronicle" data-target="">Наш род</button><button class="chip${all === 'all' ? ' is-on' : ''}" data-act="open" data-sheet="chronicle" data-target="all">Все земли</button></div>`);
    const entries = (q.entries || []).slice(0, 60);
    if (entries.length) {
      const byYear = [];
      for (const e of entries) { const last = byYear[byYear.length - 1]; if (last && last.year === e.year) last.items.push(e); else byYear.push({ year: e.year, items: [e] }); }
      for (const g of byYear.slice(0, 6)) {
        wrap.append(mk.chronicle({ chapter: { title: g.year + ' год', vignette: false }, entries: g.items.map((e) => ({ date: e.date, text: e.text, style: 'insular' })) }));
      }
    } else wrap.insertAdjacentHTML('beforeend', '<p class="note">Летопись пока пуста.</p>');
    return { title: 'Летопись', sub: S.st.dateText, body: wrap, noRefresh: true };
  },

  // ── S18 Настройки и автопаузы АП1–АП14 ──
  async settings() {
    const q = await S.host.query('settings', {});
    // play/fix (AC-P-23): одна кнопка на строку — тап переключает «Пауза → Весть → Нет» (было по три сегмента)
    const seg = (k, locked) => {
      const cur = k === 'ap14' ? (S.ui.ap14 || 'off') : q[k]; // совет молчит, пока игрок сам не включит
      const order = k === 'ap14' ? ['toast', 'off'] : k === 'enemy_near' ? ['auto', 'pause', 'toast', 'off'] : ['pause', 'toast', 'off'];
      const next = order[(order.indexOf(cur) + 1) % order.length];
      // на кнопке — то, что сейчас; тап меняет по кругу (подпись под словом говорит, что это переключатель)
      // «По обстановке» (24 §2.4): окно — первое войско войны и войско в нашем крае, о прочих — весть
      const ruNow = { auto: 'По обстановке', pause: 'Остановить время', toast: 'Только сообщить', off: 'Молчать' };
      return `<button class="seg__b is-on seg__b--${esc(cur)}" data-act="auto" data-k="${k}" data-m="${next}"${locked ? ' disabled' : ''} aria-label="${esc(ruNow[cur] || cur)}: сменить">${esc(ruNow[cur] || cur)}<small>${locked ? 'всегда' : 'сменить'}</small></button>`;
    };
    // игроку — без служебных номеров АП
    const resume = S.ui.resume === 'stop' ? 'stop' : 'go';
    const resumeBtn = `<button class="seg__b is-on seg__b--${resume === 'go' ? 'toast' : 'pause'}" data-act="auto" data-k="resume" data-m="${resume === 'go' ? 'stop' : 'go'}">${resume === 'go' ? 'Идёт дальше' : 'Стоит, пока не пустите'}<small>сменить</small></button>`;
    let body = section('Как играть', btn('Как играть — показать за минуту', 'tutorial', {}, 'primary', 'кто вы, что делать, где что на экране'));
    // «Сохранения» — первым в «Ещё»: три слота и автосохранение (js/saves.js)
    body += section('Сохранения', btn('Сохранения…', 'saves', {}, 'primary', 'три слота: сохранить сюда, загрузить, стереть; там же автосохранение'));
    body += indexSection();
    body += section('Когда останавливать время', '<table class="tbl tbl--set">' + `<tr><td><b>После окна автопаузы время</b><br><small class="muted">если часы шли, когда пришла весть</small></td><td>${resumeBtn}</td></tr>` + AUTO_KINDS.map(([, k, n, locked]) => `<tr><td>${esc(n)}</td><td>${seg(k, locked)}</td></tr>`).join('') + '</table><p class="note">Весть, которая ждёт решения, и смерть правителя всегда останавливают время: без вашего решения оно не идёт.</p>');
    body += section('Партия', `<p class="note">Уэссекс, 867 · ${S.opts && S.opts.mode === 'free' ? 'вольная история' : 'летопись'} · ${S.opts && S.opts.difficulty === 'warlord' ? 'военачальник' : 'летописец'}. Игра сохраняется сама.</p>`
      + moreHtml('<p class="note">Сохранение — на каждой паузе, после каждого приказа и раз в полминуты, пока идёт время.</p>', { label: 'Когда сохраняется' })
      + btn('Новая игра', 'new-game', {}, 'danger')
      + `<details class="why"><summary>Для разработчика</summary><p class="note">Зерно ${esc(S.opts && S.opts.seed)} · хеш мира ${esc(S.st.hash)}</p></details>`);
    // музыка, звуки и скорость — по разделу в одно касание: первый экран листа «Ещё» — меню, а не справка (24 §3.2)
    if (S.music) body += moreHtml(S.music.settingsHtml({ btn, section, esc }) + sfxSettingsHtml(), { label: 'Музыка и звуки', cls: 'set-more', id: 'set-music' }); // js/music.js, js/sfx.js
    body += moreHtml('<p class="note">Тап по часам — скорость +1, долгое нажатие — выбор из пяти: 1 — две секунды на день, 3 — месяц за 18 секунд, 5 — двадцать дней в секунду. Дни не пропускаются: если устройство не успевает, время идёт медленнее.</p>', { label: 'Скорость времени', cls: 'set-more' });
    // без перерисовки по часам: ползунок громкости иначе пересоздаётся каждые 1,2 с и обрывает перетаскивание;
    // переключатели и прослушивания перерисовывают лист сами, строку «Звучит…» музыка обновляет на месте
    return { title: 'Ещё', sub: 'все меню и настройки', body, noRefresh: true };
  },
};

function holdingBlock(h, mine, full) {
  let empty = 0; // зовёт строить только первое пустое место, остальные молчат: так видно, что построено
  const slots = (h.slots || []).slice(0, 4).map((s) => {
    if (s.monthsTotal > 0) return `<div class="slot slot--build${isStalled(s.stall) ? ' is-stalled' : ''}">${buildArt(s.line)}<b>${esc(s.buildingRu || s.lineRu || 'стройка')}</b><small class="slot__n">${s.monthsDone}/${s.monthsTotal} мес.</small><div class="mk-meter__bar"><div class="mk-meter__fill" style="--v:${Math.round(100 * s.monthsDone / s.monthsTotal)}%"></div></div>${slotStatus(s.monthsDone, s.stall)}</div>`;
    if (s.line >= 0 && s.level > 0) return `<div class="slot slot--built">${buildArt(s.line)}<b>${esc(s.lineRu)}</b><small class="slot__n">${esc(s.levelRu || 'ур. ' + s.level)}</small></div>`;
    if (!mine) return '<div class="slot slot--void"><small>пусто</small></div>';
    const first = !empty++;
    return `<button class="slot slot--empty${first ? '' : ' slot--quiet'}" ${full ? 'data-act="hold-build"' : `data-act="open" data-sheet="holding" data-target="${esc(h.id)}"`} aria-label="${first ? 'Строить' : 'Свободное место: строить'}"><i aria-hidden="true">+</i><small>${first ? 'строить' : 'место'}</small></button>`;
  }).join('');
  const kind = kindOnce(h.nameRu, kindRu(h.kind));
  let html = `<div class="hold"><div class="hold__head">${placeArt(h.kind, 'bart--place')}<span class="hold__t"><b>${esc(h.nameRu)}</b><small>${[esc(kind), 'гарнизон ' + num(h.garrison)].filter(Boolean).join(' · ')}</small></span><span class="hold__n"><b>${dec(h.tax, 2)}</b><small>налог, зол./мес</small></span></div><div class="slots">${slots}</div>`;
  // под слотами — полная строка о каждой стройке: что, сколько сделано, когда пойдут работы и когда готово
  for (const s of (h.slots || []).filter((x) => x.monthsTotal > 0)) html += `<p class="note buildline"><b>${esc(s.buildingRu || s.lineRu || 'Стройка')}</b> · ${s.monthsDone}/${s.monthsTotal} мес. · ${buildStatus(s.monthsDone, s.monthsTotal, s.stall).replace(/^<small class="muted">|<\/small>$/g, '')}</p>`;
  if (mine && !full) html += h.kind === 'temple' ? btn('Строить', 'open', { sheet: 'holding', target: h.id }, '') : `<div class="grid2">${btn('Строить', 'open', { sheet: 'holding', target: h.id }, '')}${btn(h.burh ? 'Бург: роспись' : 'Бург: стены и гайды', 'burh', { holding: h.id, name: h.nameRu, burh: h.burh ? 1 : 0 }, '', h.burh ? 'гайды и гарнизон' : 'сначала вал и частокол')}</div>`;
  // у каждой стройки — своя кнопка: приказ называет линию, а возврат на ней — тот, что вернёт хост
  if (mine && full) for (const s of (h.slots || []).filter((x) => x.monthsTotal > 0)) html += btn('Остановить: ' + (s.buildingRu || s.lineRu || 'стройка'), 'cancel-build', { holding: h.id, line: s.line, name: s.buildingRu || s.lineRu || 'стройка', refund: num(s.refund || 0), paid: num(s.paid || 0) }, 'danger', 'вернётся ' + num(s.refund || 0) + ' зол. из ' + num(s.paid || 0) + ' уплаченных');
  return html + '</div>';
}

// ── Окна ─────────────────────────────────────────────────────────────────────
const H = mk.h;
// «срока нет» ведущий прежних версий шлёт наибольшим целым — это слова, а не дни (23 §2.8)
const daysText = (n) => (n == null || n >= 2147483647 ? 'срок неизвестен' : 'через ' + num(n) + ' дн.');
/** Срок фирда края: готовая строка ведущего; нет её — дни при слове. */
const levyTermRu = (v) => v.textRu || (v.days != null ? 'встанет за ' + num(v.days) + ' дн.' : '');
export function win(kicker, title, parts, tone) {
  const el = H('article', { class: 'win mk-vellum' + (tone ? ' win--' + tone : '') });
  el.innerHTML = (parts.plate ? '' : '') + `<div class="win__kicker">${esc(kicker || '')}</div><h2 class="win__title">${esc(title || '')}</h2>`;
  if (parts.plate) el.prepend(mk.plate(parts.plate.id, { alt: parts.plate.alt || title, settle: false }));
  if (parts.face) el.insertAdjacentHTML('beforeend', `<div style="display:flex;gap:12px;align-items:center;margin-bottom:8px">${parts.face}<div>${parts.faceText || ''}</div></div>`);
  if (parts.text) el.append(mk.illum(parts.text, { style: 'insular', lines: 3, cls: 'win__text' }));
  if (parts.html) el.insertAdjacentHTML('beforeend', parts.html);
  if (parts.actions) el.insertAdjacentHTML('beforeend', `<div class="win__actions">${parts.actions}</div>`);
  return el;
}
export const close = (label = 'Дальше', primary = true, auto = true) => btn(label, 'win-close', auto ? { auto: 1 } : {}, primary ? 'primary' : '');
/**
 * Набег, когда ведущий назвал лучший ответ (23 §2.8: threats[].best): он — главная кнопка и стоит первым, остальные — ниже,
 * всего не больше четырёх. Срок фирда края — на его кнопке, отдельного «успеете / не успеете» нет: спорить не с чем.
 */
async function raidAnswers(e, th, eta, dg) {
  const best = th.best || e.best, q = await S.host.forecast('levy_quote', { county: th.target }).catch(() => null), quote = q && !q.error ? q : null;
  const lv = th.levy || e.levy || quote, no = quote && quote.ok === false ? quote.whyNotRu || 'Сейчас нельзя' : '';
  const mine = S.st.map.armies.filter((a) => a.rel === 'mine' && a.state !== 'Mustering').sort((x, y) => y.men - x.men)[0];
  const answers = {
    intercept: mine && ((k) => btn('Перехватить войском · ' + num(mine.men), 'attack', { army: mine.id, target: th.army, close: 1 }, k, 'стоит: ' + countyName(mine.loc))),
    levy: (k) => btn('Поднять фирд края' + (!no && lv && lv.men ? ' · ' + num(lv.men) : ''), 'levy', { county: th.target, close: 1 }, k, no || (lv ? levyTermRu(lv) : ''), !!no), // поднять нельзя — числа на кнопке нет: оно уже ничего не обещает
    pay: dg && !dg.error && dg.price != null && ((k) => btn('Откупиться: ' + num(dg.price) + ' зол.', 'danegeld', { raider: th.raider, close: 1 }, k, dg.affordable ? 'мир на ' + dg.truceYears + ' г.' : 'казна не потянет', !dg.affordable)),
    let: (k) => btn('Пусть грабят', 'win-close', {}, k),
  };
  const order = [best, 'intercept', 'levy', 'pay', 'let'].filter((k, i, all) => answers[k] && all.indexOf(k) === i);
  const ok = eta && !eta.error;
  const html = (th.afterRu ? `<p class="note">${esc(th.afterRu)}</p>` : '') + (ok ? moreHtml(`<dl class="kv">${row('Будет у цели', eta.raidArrives > 0 ? daysText(eta.raidArrives) : 'уже у цели')}${row('Уйдёт', daysText(eta.raidLeaves))}</dl>`, { label: 'Когда придут и уйдут' }) : '');
  const el = win(th.stageRu + ' · ' + S.st.dateText, 'Набег: ' + th.raiderName + ' → ' + th.targetName, { plate: { id: 'pl-867-01-longships', alt: 'Гравюра: ладьи' }, text: `В ватаге около ${num(th.men)} воинов.`, html, actions: order.map((k) => answers[k](k === order[0] ? 'primary' : '')).join('') }, 'bad');
  el.classList.add('win--answers'); // на низком экране картина ниже: все ответы видны без прокрутки (war.css)
  return el;
}
/** Окно зова: картина ниже обычной, низ с кнопками закреплён — кнопка созыва всегда на экране. */
function musterWin(kicker, title, parts, tone) { const el = win(kicker, title, parts, tone); el.classList.add('win--muster'); return el; }

export const WINDOWS = {
  ...REALM_WINDOWS, ...FIELD_WINDOWS, ...COURT_WINDOWS, ...CHAPTER_WINDOWS,
  async generic(e) {
    const tone = e.kind === 'death' || e.kind === 'supply_red' || e.kind === 'occupied' ? 'bad' : e.won ? 'good' : '';
    let actions = close();
    if (e.kind === 'enemy_near') actions = btn('Показать', 'win-show', { county: e.county }, 'primary') + close('Дальше', false);
    if (e.kind === 'supply_red') actions = btn('К войску', 'win-open', { sheet: 'army', target: e.army }, 'primary') + close('Дальше', false);
    if (e.kind === 'mustered') actions = btn('К войску', 'win-open', { sheet: 'army', target: e.army }, 'primary') + close('Дальше', false);
    if (e.kind === 'war_declared') actions = btn('Созвать знамёна', 'raise-close', {}, 'primary') + btn('Открыть войну', 'win-open', { sheet: 'war', target: e.war }) + close('Позже', false, false);
    if (e.kind === 'built') actions = btn('Открыть графство', 'win-open', { sheet: 'county', target: e.county, tab: 'hold' }, 'primary') + close('Дальше', false);
    if (e.kind === 'peace') actions = close();
    const KP = { peace: ['pl-867-14-fyrd-home', 'Гравюра: фирд возвращается домой'], enemy_near: ['pl-867-01-longships', 'Гравюра: ладьи у берега'], war_declared: ['pl-867-02-shieldwall', 'Гравюра: стена щитов'],
      supply_red: ['pl-867-14-fyrd-home', 'Гравюра: усталое войско'], mustered: ['pl-867-02-shieldwall', 'Гравюра: войско в строю'], built: ['pl-867-06-scriptorium', 'Гравюра: мастера за работой'],
      birth: ['pl-867-07-feast', 'Гравюра: пир в честь рождения'], occupied: ['pl-867-03-breach', 'Гравюра: пролом в стене'] };
    // ладьи — только для войска с моря (Великое войско, ватаги); у границы валлийцы или англы — стена щитов
    if (e.kind === 'enemy_near') { const ea = S.st.war && e.army ? S.st.war.armies.find((a) => a.id === e.army) : null; if (ea && !ea.host && !ea.raid) KP.enemy_near = ['pl-867-02-shieldwall', 'Гравюра: войско у границы']; }
    // зов (23 §8.1): силы сторон, срок, цена и кнопка — если ведущий прислал поле muster; иначе окно прежнее
    const call = e.kind === 'war_declared' ? await warWindow(e) : e.kind === 'enemy_near' ? await nearWindow(e) : null;
    if (call) return musterWin(e.date || S.st.dateText, e.title, { plate: { id: KP[e.kind][0], alt: KP[e.kind][1] }, ...call });
    const plate = KP[e.kind] ? { id: KP[e.kind][0], alt: KP[e.kind][1] } : plateFor(e.title, e.text);
    return win(e.date || S.st.dateText, e.title, { plate, text: e.text || ' ', actions }, tone);
  },

  async intro(e) {
    return win('Начало правления · ' + e.date, 'Уэссекс, 867 год', {
      plate: { id: 'pl-867-01-longships', alt: 'Гравюра: ладьи данов у берега' },
      text: 'Даны взяли Эофорвик. Вы — Этельред, король Уэссекса. Время стоит, пока не пустите часы.',
      html: moreHtml('<p class="note">Великое войско данов осенью 866 года взяло Эофорвик, и Нортумбрия в смятении. Этельред I второй год правит Уэссексом; его брат Альфред — наследник.</p><p class="note">Тап по графству — владения и стройки; тап по знамени — приказы войску; «Совет» внизу подскажет следующий шаг.</p>'),
      actions: btn('Взять бразды правления', S.rp ? 'rp-intro' : 'win-close', { auto: 1 }, 'primary'),
    });
  },

  // S13 Весть: гравюра, буквица, печати-варианты с последствиями
  async event(e) {
    const list = await S.host.query('events', {});
    const ev = (list || []).find((x) => x.instance === e.instance);
    if (!ev) return null;
    const year = Number((S.st.date || '').slice(0, 4)) || 867;
    const card = mk.eventCard({
      plate: plateFor(ev.titleRu, ev.textRu), kicker: 'Весть · ' + S.st.dateText + (ev.daysLeft ? ' · ответ за ' + ev.daysLeft + ' дн.' : ''),
      title: ev.titleRu, text: ev.textRu, style: 'insular', year,
      note: (ev.sources || []).length ? ev.sources.map(srcRu).join('; ') + (ev.historical ? ' · историческое' : '') : (ev.historical ? 'Историческое событие' : '[ИГРА]'),
      options: (ev.options || []).map((o, i) => ({
        label: o.labelRu, id: String(i),
        effects: (o.badges || []).map((b) => ({ icon: BADGE_ICON[b.icon] || 'quill', value: b.textRu, good: !/^[−-]/.test(b.textRu) })),
        chance: o.hintRu || null,
      })),
      onChoose: async (o, i) => { const ok = await submit({ kind: 'choose_event_option', instance: ev.instance, option: i }, 'Решение записано: ' + o.label); if (ok) { (S.answered = S.answered || new Set()).add(ev.instance); closeWindow(); } },
      open: true,
    });
    const def = card.querySelectorAll('.mk-option')[ev.defaultOption || 0];
    if (def) def.setAttribute('data-auto', '1');
    await eventPart(card, { ...e, options: ev.options });
    return card;
  },

  // S4 Подтверждение стройки
  async confirm_build(e) {
    const q = await S.host.forecast('build_quote', { holding: e.holding, line: e.line });
    // первый месяц работ засчитают 1-го числа: срок готовности из прогноза минус (срок − 1) месяцев
    const start = q.readyOn ? firstWorkDay(S.st.date) : '';
    const paused = !S.running && !S.resumeAfter;
    // 24 §3.2: до касания — всё, на что игрок соглашается и что получает: полная цена (сколько сразу и сколько потом),
    // первая строка пользы, когда готово и какая малая работа пропадёт. За сколько окупится, доход на время работ, прочие эффекты и оговорки — под «Подробнее».
    const gives = (q.effectsRu || [])[0], restFx = (q.effectsRu || []).slice(1);
    const forArmy = armyText(q.armyRu, q.field);
    const html = q.error ? `<p class="note bad">${esc(q.error)}</p>` : `<dl class="kv">${row('Цена', `<b>${num(q.price)} зол.</b>: ${num(q.deposit)} сразу, ${dec(q.monthly, 2)} в месяц`)}${gives ? row('Даёт', esc(gives)) : ''}${forArmy ? row('Для войска', esc(forArmy)) : ''}${row('Готово', esc(dateRu(q.readyOn)) + ' · ' + num(q.months) + ' мес.')}</dl>${q.field && q.field.lostRu ? `<p class="note bad">${esc(q.field.lostRu)}: на поле края место двум работам</p>` : ''}${q.brokeOn ? incomeWarn(q, false) : ''}`
      + moreHtml(`<dl class="kv">${row('Задаток', num(q.deposit) + ' зол. спишут сразу, остальное — по ' + dec(q.monthly, 2) + ' зол. каждый месяц работ')}${start ? row('Работы', 'с ' + esc(start)) : ''}${q.paybackYears ? row('Окупится', 'за ' + yearsRu(q.paybackYears)) : ''}${incomeRow(q).map(([k, v]) => row(k, v)).join('')}</dl>${q.brokeOn ? '' : incomeWarn(q, false)}${restFx.length ? `<ul class="factors">${effects(restFx)}</ul>` : ''}${incomeAdvice(q)}`
        + (q.allowed && paused ? '<p class="note">Время сейчас стоит: задаток спишут сразу, а работы пойдут, когда пустите часы ▶.</p>' : ''))
      + (q.allowed ? '' : `<p class="note bad">${esc(q.refusalRu)}</p>`);
    return win('Стройка', q.nameRu || 'Стройка', { html, actions: btn('Начать стройку', 'build-go', { holding: e.holding, line: e.line, name: q.nameRu || '', deposit: num(q.deposit) }, q.brokeOn ? '' : 'primary', q.allowed ? '' : q.refusalRu || 'Сейчас нельзя', !q.allowed) + close('Отмена', false, false) });
  },
  async confirm_found(e) {
    const q = await S.host.forecast('found_quote', { site: e.site });
    const html = `<dl class="kv">${row('Цена', num(q.price) + ' зол.')}${row('Срок', num(q.months) + ' мес.')}${incomeRow(q).map(([k, v]) => row(k, v)).join('')}</dl>${incomeWarn(q)}<ul class="factors">${effects(q.effectsRu)}</ul>${q.allowed ? '' : `<p class="note bad">${esc(q.refusalRu)}</p>`}`;
    return win('Новое поселение', e.name, { html, actions: btn('Основать', 'found-go', { county: e.county, place: e.place, type: e.type, name: e.name || '' }, q.brokeOn ? '' : 'primary', q.allowed ? '' : q.refusalRu || 'Сейчас нельзя', !q.allowed) + close('Отмена', false) });
  },

  // S5 Бург: ползунок гайд и прогноз
  async burh(e) {
    const f0 = await S.host.forecast('burh', { holding: e.holding, hides: 0 });
    const max = Math.max(100, f0.hidesListed || 1200);
    const el = win('Бургальная роспись', 'Бург: ' + (e.name || ''), {
      html: `<p class="note">Каждая гайда земли даёт человека на стену. Больше гайд — дольше осада, но меньше людей в поле.</p>
        <input id="burh-hides" class="slider" type="range" min="0" max="${max}" step="100" value="${Math.min(max, Math.round(max / 2 / 100) * 100)}">
        <div id="burh-out"></div>`,
      actions: (e.burh === '1' ? btn('Утвердить роспись', 'burh-go', { holding: e.holding }, 'primary')
        : `<p class="note bad">Роспись вступит, когда достроены стены: вал и частокол (S3 «Что построить»).</p>` + btn('Строить стены', 'win-open', { sheet: 'holding', target: e.holding }, 'primary')) + close('Отмена', false),
    });
    const upd = async () => {
      const v = Number(el.querySelector('#burh-hides').value);
      const walls = e.burh !== '1';
      const f = await S.host.forecast('burh', { holding: e.holding, hides: v, assumeWalls: walls });
      if (walls) {
        const f1 = await S.host.forecast('burh', { holding: e.holding, hides: 0, assumeWalls: true });
        el.querySelector('#burh-out').innerHTML = `<p class="note">Прогноз, если построить вал и частокол:</p><dl class="kv">${row('Осада сейчас', num(f.siegeDaysBefore) + ' дн.')}${row('С валом', num(f1.siegeDaysAfter) + ' дн.')}${row('С росписью ' + num(v) + ' гайд', '<b>' + num(f.siegeDaysAfter) + '</b> дн.')}${row('Ополчение в поле', num(f.fieldLevyBefore) + ' → ' + num(f.fieldLevyAfter))}</dl>`;
        return;
      }
      el.querySelector('#burh-out').innerHTML = `<dl class="kv">${row('Гайд', num(v) + ' из ' + num(f.hidesListed))}${row('Стена (U)', dec(f.u, 1))}${row('Гарнизон', num(f.garrison))}${row('Осада', num(f.siegeDaysBefore) + ' → <b>' + num(f.siegeDaysAfter) + '</b> дн.')}${row('Ополчение в поле', num(f.fieldLevyBefore) + ' → ' + num(f.fieldLevyAfter))}${row('Содержание', dec(f.upkeep, 2) + ' зол./мес')}</dl>`;
    };
    el.querySelector('#burh-hides').addEventListener('input', upd);
    upd();
    return el;
  },

  // Бой мира — стол «Колонны» (js/war/line/table.js) с водителем live.js; решённый бой — тот же стол на итоге.
  // Боя уже нет (решился, пока окно ждало очереди) — без пустого окна: печать на карте откроет его запись.
  async battle_start(e) {
    let drv;
    try { drv = await openLive(S, e.battle); } catch (err) { drv = Promise.reject(err); }
    if (!drv) { toast('Битва уже решена: запись — под печатью битвы на карте', 'info', null, { now: true }); return null; }
    return lineWindow({ ...e, drv });
  },
  battle_log(e) { return lineWindow({ ...e, drv: openPast(S, e.from) }); },
  async battle_tale() { return taleWindow(); },
  line_battle(e) { return lineWindow(e); },
  async raise_preview() {
    const t = await S.host.query('treasury', {});
    const plan = await S.host.query('muster_plan', {}).catch(() => null);
    S.musterPlan = plan;
    const call = await callWindow(raisePreview(plan));
    if (call) return musterWin('Созыв · ' + S.st.dateText, 'Созвать знамёна', call);
    return musterWin('Созыв · ' + S.st.dateText, 'Созвать знамёна', { html: raisePreview(plan), actions: btn('Созвать знамёна', 'raise-close', {}, 'primary', t.canRaise ? 'сбор ' + (musterDaysRu(plan) || 'по ширам') : t.raiseReason, !t.canRaise) + close('Позже', false, true) });
  },

  // S12 Набег: «успеете / не успеете», фирд края, откуп, перекрыть реку
  async raid(e) {
    const th = (S.st.threats || []).find((t) => t.army === e.army);
    const [eta, dg] = await Promise.all([S.host.forecast('raid_eta', { army: e.army }).catch(() => null), th ? S.host.forecast('danegeld2', { raider: th.raider }).catch(() => null) : null]);
    if (!th) return WINDOWS.generic({ ...e, title: e.title || 'Набег', text: e.text || 'Ватага ушла.' });
    if (th.best || e.best) return raidAnswers(e, th, eta, dg);
    const inTime = eta && !eta.error ? eta.inTime : null;
    let html = '';
    if (eta && !eta.error) html += `<p><span class="verdict verdict--${inTime ? 'ok' : 'no'}">${inTime ? 'Успеете' : 'Не успеете'}</span> <small>${eta.labelRu && !/^(не )?успеете$/i.test(eta.labelRu) ? esc(eta.labelRu) : (inTime ? 'фирд встанет раньше, чем ватага уйдёт' : 'ватага уйдёт раньше, чем встанет фирд')}</small></p>
      ${moreHtml(`<dl class="kv">${row('Ватага', num(eta.raidMen || th.men) + ' воинов')}${row('Будет у цели', eta.raidArrives > 0 ? daysText(eta.raidArrives) : 'уже у цели')}${row('Фирд края', (eta.levyMen > 0 ? num(eta.levyMen) + ' воинов' : 'сколько соберётся') + ' за ' + num(eta.levyDays) + ' дн.')}${row('Уйдёт', daysText(eta.raidLeaves))}</dl>${S.st.map.me && S.st.map.me.muster ? '<p class="note">Знамёна можно созвать и после.</p>' : ''}`, { label: 'Числа: ватага, фирд, сроки' })}`;
    // play/fix (AC-P-23): не больше 4 ответов — фирд, войско (перехват), откуп, «Пусть грабят»; река — в листе войска
    // вердикт «Успеете / Не успеете» уже стоит строкой выше: под кнопкой фирда он не повторяется
    let actions = btn('Поднять фирд края: ' + th.targetName, 'levy', { county: th.target, close: 1 }, inTime ? 'primary' : '', eta && !eta.error ? '' : inTime ? 'застанет ватагу у нас' : 'не застанет ватагу');
    const mine = S.st.map.armies.filter((a) => a.rel === 'mine' && a.state !== 'Mustering').sort((x, y) => y.men - x.men);
    if (mine.length) actions += btn('Перехватить войском из ' + countyName(mine[0].loc), 'attack', { army: mine[0].id, target: th.army, close: 1 }, '', num(mine[0].men) + ' воинов');
    if (dg && !dg.error && dg.price != null) actions += btn('Откупиться: ' + num(dg.price) + ' зол.', 'danegeld', { raider: th.raider, close: 1 }, inTime ? '' : 'primary', dg.affordable ? 'мир с войском на ' + dg.truceYears + ' г.' : 'казна не потянет', !dg.affordable);
    actions += close('Пусть грабят', false, false);
    return win(th.stageRu + ' · ' + S.st.dateText, 'Набег: ' + th.raiderName + ' → ' + th.targetName, { plate: { id: 'pl-867-01-longships', alt: 'Гравюра: ладьи' }, text: `В ватаге около ${num(th.men)} воинов.`, html, actions }, 'bad');
  },
  async raid_rumor(e) { return WINDOWS.raid(e); },
  async enemy_near(e) { return e.army && (S.st.threats || []).some((t) => t.army === e.army) ? WINDOWS.raid(e) : WINDOWS.generic(e); },

  // S11 Развилка осады
  async siege_fork(e) {
    const sq = await S.host.query('siege', { id: e.county });
    const html = `<p class="note">Осталось ≈ ${num(sq.daysLeft)} дн., падёт ≈ ${esc(sq.fallsOn || '')}. Гарнизон ${num(sq.garrison)}, наших ${num(sq.men)}.</p>`;
    const actions = (sq.choices || []).map((c) => btn(c.name, 'siege-choice', { county: e.county, choice: c.choice, close: 1 }, c.choice === 'Wait' ? '' : 'primary', c.ok ? c.text : c.reason, !c.ok)).join('') || close();
    return win('Осада · ' + S.st.dateText, e.title, { plate: { id: 'pl-867-03-breach', alt: 'Гравюра: пролом в стене' }, text: e.text, html, actions });
  },

  // S14 Свиток: предложение мира
  async offer(e) {
    return win('Свиток · ' + S.st.dateText, e.title, {
      plate: { id: 'pl-867-05-witan', alt: 'Гравюра: послы перед уитаном' }, text: e.text,
      actions: btn('Принять мир', 'respond', { from: e.from, war: e.war, accept: 1 }, 'primary') + btn('Отказать', 'respond', { from: e.from, war: e.war, accept: 0 }),
    });
  },

  // Свиток итога: сказание «Эшдаун» и записи боёв старых сохранений, где Кругов нет
  async battle(e) { return reportNode(e); },
  async battle_report(e) { return e.rep || e.logFrom == null ? reportNode(e) : lineWindow({ ...e, drv: openPast(S, e.logFrom) }); },

  // S16 Смерть и восшествие: продолжаем наследником
  async death(e) {
    if (e.gameOver) return win('Конец летописи', e.title, { plate: { id: 'pl-867-08-burial', alt: 'Гравюра: погребение' }, text: e.text, actions: btn('Новая летопись', 'new-game', {}, 'primary') });
    if (!e.handover) return WINDOWS.generic(e);
    const acc = await S.host.query('accession', {}).catch(() => null);
    const heir = await S.host.query('character', {});
    const html = acc && !acc.error ? `<dl class="kv">${row('Правил', yrs(acc.years))}${row('Наследник', esc(acc.newRulerName) + ', ' + yrs(acc.newRulerAge))}${row('Титулы', esc((acc.titles || []).join(', ')))}${row('Казна', num(acc.gold) + ' зол.')}${row('Войны', (acc.wars || []).length ? esc(acc.wars.join(', ')) : 'нет')}${(e.endedAlliances || []).length ? row('Союзы кончились', esc(e.endedAlliances.map((a) => `${a.nameRu} (${a.realmRu})`).join(', '))) : ''}</dl>${e.endedRu ? `<p class="note">${esc(e.endedRu)}</p>` : ''}${acc.adviceRu ? `<p class="note">${esc(acc.adviceRu)}</p>` : ''}` : '';
    const next = S.rp ? 'rp-succeed' : 'win-close';
    const war = heirPart(e, { next, target: e.heir || '' }); // война досталась наследнику (23 §2.2, строка 14)
    const el = win(e.date || '', e.title, { plate: { id: 'pl-867-08-burial', alt: 'Гравюра: погребение короля' }, text: e.text, html: (war ? war.html : '') + (html ? moreHtml(html, { label: 'Наследство' }) : ''), actions: (war ? war.actions : '') + btn('Продолжить', next, { target: e.heir || '', auto: 1 }, war && war.actions ? '' : 'primary') }, 'bad');
    if (war) el.classList.add('win--muster');
    el.insertAdjacentHTML('afterbegin', '');
    const face = document.createElement('div');
    face.style.cssText = 'display:flex;gap:12px;align-items:center;margin:6px 0';
    // Окно смерти говорит об ушедшем: его портрет (траурный), годы — и стрелка к тому, кто примет власть.
    const dead = e.who ? await S.host.query('character', { id: e.who }).catch(() => null) : null;
    face.innerHTML = dead && !dead.error
      ? medallion(dead, 72) + `<div style="flex:1"><b style="font:700 18px/22px var(--font-display)">${esc(dead.name)} †</b><br><small>${esc(dead.born ? dead.born + '–' : '')}${esc(String((e.date || '').match(/\d{3,4}$/) || ''))}</small></div>`
        + `<div style="text-align:center;font-size:12px;line-height:14px">→<br>${medallion(heir, 44)}<br><small>${esc(heir.name)}</small></div>`
      : medallion(heir, 72) + `<div><b style="font:700 18px/22px var(--font-display)">${esc(heir.name)}</b><br><small>${esc(heir.title || '')}, ${yrs(heir.age)}</small></div>`;
    el.querySelector('.win__title').after(face);
    return el;
  },

  // S17 Итог года (если «Итог года» на паузе)
  async year(e) {
    const html = `<dl class="kv">${row('Казна', num(e.gold) + ' <small>' + signed(e.goldDelta) + ' за год</small>')}${row('Графств в уделе', num(e.counties))}${row('В державе', num(e.realm))}${row('Обжитость', num(e.development))}${row('Войско', num(e.army))}</dl>${(e.events || []).length ? '<ul class="factors">' + e.events.map((t) => '<li>' + esc(t) + '</li>').join('') + '</ul>' : ''}`;
    return win('Летопись', e.title, { plate: { id: 'pl-867-06-scriptorium', alt: 'Гравюра: писец за летописью' }, html, actions: close() });
  },
};
