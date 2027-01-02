// Меню державы (спека 20): Казна (§1.2), S26 «Стройки» (§2), S27 «Владения» (§3), S28 «Вассалы» (§4), «Указатель» (§1.4).
// Только отображение: числа, причины и прогнозы — из запросов realm_works, domain, vassals (контракт §8.3).
import { S, esc, num, signed, countyName, submit, closeWindow, openWindow, openSheet, refreshSheet, isStalled } from '../app.js';
import { btn, win, close, dateRu, yearsRu, stallRu, firstWorkDay } from '../screens.js';
import { buildArt, placeArt, thumb } from '../art.js';
import { fieldRow, fieldBest, armyText } from './field.js';
import { hero, artRow, menuQuery, menuForecast, errorNote, summary, section, fold, mrow, linkRow, bar, sortOf, sortChips, hint, hintSeen, setHint,
  gold, goldS, goldPair, pct, count, opBadge, faceHtml, fillFaces, lastTab, registerBadge, visit, tabBadge, badgeHtml } from './common.js';

const TABS = [['treasury', 'Казна'], ['domain', 'Владения'], ['vassals', 'Вассалы'], ['works', 'Стройки']];
const DEBT_RU = { none: 'нет', empty: 'казна пуста', debt: 'долг', deep: 'глубокий долг', limit: 'предел долга' };
// те же слова, что у хоста (Forecasts.KindRu): «бург» — это стены и гайды, а не всякая усадьба
export const KIND_RU = { town: 'торг', castle: 'усадьба', temple: 'обитель', hillfort: 'городище', camp: 'стан' };
/** Род поселения рядом с именем — если имя само его не называет («Усадьба» — не «Усадьба · усадьба»). */
export const kindOnce = (name, kind) => (String(name || '').toLowerCase() === String(kind || '').toLowerCase() ? '' : kind || '');
const PACT_RU = { Balance: 'Равновесие', Treasury: 'Казна', Banners: 'Знамёна' };
const kv = (rows) => `<dl class="kv">${rows.filter(Boolean).map(([k, v]) => `<dt>${esc(k)}</dt><dd>${v}</dd>`).join('')}</dl>`;
const go = (tab, data = {}) => ({ tab, ...data });
const byName = (a, b) => String(a.nameRu).localeCompare(String(b.nameRu), 'ru');
const shortName = (s) => String(s || '').replace(/\s*\(.*\)\s*$/, '');
const mult = (m) => '×' + Number(m).toLocaleString('ru-RU', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
// «Рочестер · Кентербери», а не «Кентербери · Кентербери»: владение часто зовут как графство
const where = (holding, county) => (holding === shortName(county) ? holding : `${holding} · ${shortName(county)}`);
// слово с числом не разрывается переносом
const nw = (html) => `<span class="nw">${html}</span>`;
const lower1 = (s) => (s ? s[0].toLowerCase() + s.slice(1) : '');

registerBadge({ belt: 'realm', tab: 'works', query: 'realm_works', live: (st) => ((st.works && st.works.projects) || []).filter((p) => p.mine && isStalled(p.stall)).length });
registerBadge({ belt: 'realm', tab: 'domain', query: 'domain' });
registerBadge({ belt: 'realm', tab: 'vassals', query: 'vassals', args: { sort: 'power' } });

const Q = { works: () => menuQuery('realm_works'), domain: () => menuQuery('domain'), vassals: () => menuQuery('vassals', { sort: 'power' }) };
const BODY = { treasury: treasuryTab, domain: domainTab, vassals: vassalsTab, works: worksTab };

/** Лист «Держава»: Казна · Владения · Вассалы · Стройки. */
export async function realmSheet(target, tab, cur = {}) {
  const want = tab || target;
  const id = BODY[want] ? want : lastTab('realm', 'treasury');
  const cache = {};
  const body = await BODY[id](cache);
  if (S.sheet === cur) visit('realm', id, cache.q && !cache.q.error ? cache.q.badge : null);
  return { title: 'Держава', sub: S.st.hud.realmName, tabs: TABS.map(([k, ru]) => [k, ru, badgeHtml(tabBadge(k))]), tab: id, body, banner: movedNote(cur), after: (el) => { focusRow(el, cur); fillFaces(el); } };
}

// Первые три входа: куда делись «Витан» и «Законы» (§1.2)
function movedNote(cur) {
  // новичку говорить не о чем: он прежних «Титулов» и «Витана» в Державе не видел (см. newcomer)
  if (cur.moved == null) { const n = Number(hintSeen('moved')) || 0; cur.moved = n < 3; if (cur.moved) setHint('moved', n + 1); }
  return cur.moved ? '<button type="button" class="mmoved" data-act="menu-go" data-sheet="court" data-tab="witan">Витан и законы теперь во Дворе <i aria-hidden="true">›</i></button>' : '';
}
/** Первый запуск без сохранений: «теперь во Дворе» — только для тех, кто играл раньше. */
export function newcomer() { if (!hintSeen('moved')) setHint('moved', 3); }
// «под элдорменом ›» из листа графства ведёт сюда: строка на виду и подсвечена, один раз за открытие
function focusRow(el, cur) {
  const f = cur && cur.prefill && cur.prefill.focus;
  if (!f || cur.focused) return;
  const r = f === 'grants' ? el.querySelector('[data-fold=grants]') : [...el.querySelectorAll('[data-id]')].find((x) => x.dataset.id === String(f));
  if (!r) return;
  cur.focused = true;
  for (let d = r.closest('details'); d; d = d.parentElement && d.parentElement.closest('details')) d.open = true;
  r.classList.add('is-focus');
  r.scrollIntoView({ block: 'center' });
}

// ── Одна правда: «Удел N из M» во Владениях, в Казне и в Войске ──
export async function domainLimitRu(t) {
  const d = await Q.domain();
  if (!d.error && d.limit) return `${num(d.limit.used)} из ${num(d.limit.max)}`;
  return t && t.domainLimit != null ? `${num(t.domainCounties)} из ${num(t.domainLimit)}` : '';
}

// ── Казна ────────────────────────────────────────────────────────────────────
// Строки счёта — ссылки на соседние вкладки. Имя строки даёт хост; узнаём её по смыслу.
const LINE_TAB = [[/^вассалы/i, 'vassals'], [/удел|элдормен|без хозяина/i, 'domain'], [/^стройки/i, 'works']];
const lineTab = (n) => (LINE_TAB.find(([re]) => re.test(n)) || [])[1];
async function treasuryTab() {
  const [t, ts, d, v, w] = await Promise.all([S.host.query('treasury', {}), S.host.query('treasury_sheet', {}), Q.domain(), Q.vassals(), Q.works()]);
  const monthly = t.monthly != null ? t.monthly : t.net;
  const hud = S.st.hud.goldDelta || 0;
  const cell = (n) => { const tab = lineTab(n); return tab ? `<button type="button" class="lnk" data-act="menu-go" data-tab="${tab}">${esc(n)} ›</button>` : esc(n); };
  const m = monthly != null ? monthly : hud;
  let body = hero({ label: 'Казна', num: num(t.gold), unit: 'зол.', note: `<b class="${m < 0 ? 'bad' : 'good'}">${m < 0 ? '▾' : '▴'} ${goldS(m)}</b> в месяц${monthly == null ? ' (прогноз)' : ''}`, art: '<span class="mhero__coin" aria-hidden="true"><i class="mk-i mk-i--gold"></i></span>' },
    [['Престиж', num(t.prestige)], ['Благочестие', num(t.piety)], ['Долг', esc(DEBT_RU[ts.debtStage] || ts.debtStage)]]);
  const limit = await domainLimitRu(t);
  const q = !w.error ? w.queue : { active: (ts.queue || []).length, max: ts.queueSize };
  const pact = !v.error && v.contract ? v.contract.current : t.contract;
  body += section('Откуда деньги и куда', '<div class="mlinks">'
    + artRow({ label: 'Удел', sub: limit ? limit + ' графств' : '', num: !d.error ? goldS(d.direct.income) : '', unit: 'зол./мес', art: thumb(['pl-harvest']), act: 'menu-go', data: go('domain') })
    + (!d.error && d.abstract.counties.length ? artRow({ label: 'Под элдорменами', sub: count(d.abstract.counties.length, 'графство', 'графства', 'графств'), num: goldS(d.abstract.income), unit: 'зол./мес', art: thumb(['pl-867-05-witan']), act: 'menu-go', data: go('domain') }) : '')
    + artRow({ label: 'Вассалы', sub: !v.error && v.vassals.length ? count(v.vassals.length, 'человек', 'человека', 'человек') : '', num: !v.error ? (v.vassals.length ? goldS(v.summary.paid) : 'нет') : '', unit: !v.error && v.vassals.length ? 'зол./мес' : '', art: thumb(['pl-867-14-fyrd-home']), act: 'menu-go', data: go('vassals') })
    + artRow({ label: 'Стройки', sub: 'места для строек', num: q && q.max ? `${num(q.active)} из ${num(q.max)}` : '', art: thumb(['pl-build']), act: 'menu-go', data: go('works') })
    + linkRow('Ряд с вассалами', PACT_RU[pact] || '', 'menu-go', go('vassals')) + '</div>');
  const inc = t.income || [], exp = (t.expenses || []).filter((l) => l.value);
  body += section(t.net == null ? 'Счёт за месяц' : 'Счёт за прошлый месяц', inc.length || exp.length
    ? '<table class="tbl mtbl">' + inc.map((l) => `<tr><td>${cell(l.name)}</td><td class="good">+${gold(l.value)}</td></tr>`).join('') + exp.map((l) => `<tr><td>${cell(l.name)}</td><td class="bad">−${gold(l.value)}</td></tr>`).join('') + `<tr><th>Итого</th><th>${goldS(t.net != null ? t.net : hud)}</th></tr></table>`
    : `<p class="note">Счёт подведут 1-го числа. Прогноз: ${goldS(hud)} зол. в месяц.</p>`);
  return body;
}

// ── S26 «Стройки» ────────────────────────────────────────────────────────────
const slotsHtml = (slots) => {
  const s = (slots || []).slice(0, 4), run = s.filter((x) => x && x.building).length, has = s.filter((x) => x && !x.building).length;
  return `<span class="mslots" role="img" aria-label="построено ${has}, строится ${run}, пусто ${s.length - has - run}">${s.map((x) => `<i class="${x ? (x.building ? 'is-run' : 'is-on') : ''}"></i>`).join('')}</span>`;
};
const toggle = (on, act, data, title, sub) => `<button type="button" class="mswitch${on ? ' is-on' : ''}" role="switch" aria-checked="${!!on}" data-act="${act}"${Object.entries(data).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('')} data-on="${on ? 0 : 1}"><span class="mswitch__t"><b>${esc(title)}</b><small>${esc(sub)}</small></span><span class="mswitch__s">${on ? 'да' : 'нет'}</span></button>`;
const payback = (y) => (y != null && y !== '' && Number(y) > 0 ? 'окупится примерно за ' + yearsRu(y) : 'доход не растёт — польза в другом');

// польза словами ведущего («налог +0,36 зол./мес»); за сколько окупится — в подтверждении под «Подробнее»
const gives = (o) => esc((o.effectsRu || [])[0] || payback(o.paybackYears));

function projectRow(p) {
  const bad = isStalled(p.stall);
  const when = bad ? `<b class="bad">Стоит: ${esc(p.stallRu || stallRu(p.stall))}</b>`
    : p.done ? 'готово ' + esc(p.readyOnRu || dateRu(p.readyOn)) : `заказано · работы с ${esc(firstWorkDay(S.st.date))}, готово ${esc(p.readyOnRu || dateRu(p.readyOn))}`;
  return mrow({ title: p.nameRu, tag: where(p.holdingRu, p.countyRu), tone: bad ? 'bad' : '', act: 'open', id: p.id,
    data: p.holding ? { sheet: 'holding', target: p.holding } : { sheet: 'county', target: p.county, tab: 'hold' }, // у закладки владения ещё нет
    lead: buildArt(p.line, bad ? 'is-bad' : ''),
    lines: [`<span class="mprog">${bar(100 * p.done / (p.total || 1), `сделано ${p.done} из ${p.total} месяцев`)}<span>${num(p.done)} из ${num(p.total)} мес.</span></span>`, when, `платим ${gold(p.monthly)} зол./мес, уплачено ${num(p.paid)}`],
    foot: btn(`Остановить, вернём ${num(p.refund)} зол.`, 'cancel-build', { holding: p.holding, line: p.line, name: p.nameRu, refund: num(p.refund), paid: num(p.paid) }, 'danger') });
}
// «Что построить дальше» (24 §4.6): одно предложение ведущего — постройка или малая работа
function bestBlock(q) {
  const b = q.best, o = b && b.quote, title = 'Что построить дальше';
  const star = '<span class="mstar" aria-hidden="true">★</span>', open = o && { act: 'open', data: { sheet: 'holding', target: b.holding } };
  if (b && b.kind === 'field_work' && b.fieldWork) return section(title, fieldBest(b));
  const army = o && armyText(b.armyRu || o.armyRu, o.field), forArmy = army ? `<b>Для войска:</b> ${esc(army)}` : '';
  if (o && o.allowed !== false && !b.waitOn) return section(title, mrow({ title: o.nameRu, tag: where(b.holdingRu, b.countyRu), lead: buildArt(o.line) + star, ...open,
    lines: [`${num(o.price)} зол., задаток ${num(o.deposit)}`, forArmy || gives(o), o.brokeOn ? incomeLine(o) : ''],
    foot: btn('Строить', 'build', { holding: b.holding, line: o.line }, o.brokeOn ? '' : 'primary') }));
  if (o && b.waitOn) return section(title, mrow({ title: o.nameRu, tag: where(b.holdingRu, b.countyRu), lead: buildArt(o.line) + star, ...open,
    lines: [`после ${esc(b.waitOnRu || dateRu(b.waitOn))}: казна ещё платит за другую`, `${num(o.price)} зол. · ${gives(o)}`], foot: planBtn(o, b.holding) }));
  // не хватает только денег: та же лучшая стройка — с задатком и казной рядом, её можно положить в план
  if (o && o.refusal === 'NoGold') return section(title, mrow({ title: o.nameRu, tag: where(b.holdingRu, b.countyRu), lead: buildArt(o.line) + star, ...open,
    lines: [`<span class="bad">задаток ${num(o.deposit)} зол. · в казне ${num(q.gold)}</span>`, `всего ${num(o.price)} зол. · ${forArmy || gives(o)}`], foot: planBtn(o, b.holding) }));
  if (q.queue.active >= q.queue.max) return section(title, '<p class="note">Места для построек заняты. Следующую можно положить в план: откройте поселение ниже.</p>');
  // лучшего нет: ближайшая по окупаемости — с ценой и казной рядом; причины по каждой линии — в листе владения
  const near = q.counties.flatMap((c) => c.holdings.filter((h) => h.best).map((h) => ({ c, h, b: h.best }))).sort((x, y) => (Number(x.b.paybackYears) || 1e9) - (Number(y.b.paybackYears) || 1e9))[0];
  return section(title, (o && o.refusalRu ? `<p class="note">Сейчас начать нельзя: ${esc(lower1(o.refusalRu))}.</p>` : '<p class="note">Сейчас начать нечего.</p>')
    + (near ? mrow({ title: 'Ближайшая: ' + near.b.nameRu, tag: where(near.h.nameRu, near.c.nameRu), act: 'open', data: { sheet: 'holding', target: near.h.id }, lines: [`${num(near.b.price)} зол. · в казне ${num(q.gold)}`, payback(near.b.paybackYears)] }) : ''));
}
const digs = (c, q) => { const w = (q.fieldWorks || []).find((x) => x.county === c.county); return w ? `${esc(w.nameRu)}: ${num(w.done)} из ${num(w.total)} мес.` : ''; };
function countyWorks(c, q) {
  const run = q.projects.filter((p) => p.county === c.county).length, opts = c.holdings.reduce((s, h) => s + (h.optionsAllowed || 0), 0);
  const auto = (q.autoBuild.counties || []).find((x) => x.county === c.county);
  const inner = c.holdings.map((h) => `<button type="button" class="mhold" data-act="open" data-sheet="holding" data-target="${esc(h.id)}">${placeArt(h.kind)}<span class="mhold__b"><b>${esc(h.nameRu)}</b><small>${[esc(kindOnce(h.nameRu, h.kindRu || KIND_RU[String(h.kind).toLowerCase()])), h.optionsAllowed ? 'можно строить: ' + num(h.optionsAllowed) : ''].filter(Boolean).join(' · ')}</small></span>${slotsHtml(h.slots)}<i aria-hidden="true">›</i></button>`).join('')
    + `<button type="button" class="mhold mhold--field" data-act="open" data-sheet="county" data-target="${esc(c.county)}" data-tab="hold">${thumb(['g-field'])}<span class="mhold__b"><b>Поле края</b><small>${digs(c, q) || (c.fieldWorksAllowed ? 'можно малых работ: ' + num(c.fieldWorksAllowed) : 'ров, вешки, засека')}</small></span><i aria-hidden="true">›</i></button>`
    + (c.freeSites || []).map((f) => `<div class="opt"><div><div class="opt__name">＋ ${esc(f.nameRu)}</div><div class="opt__sub">новое поселение: ${esc(f.kindRu || KIND_RU[String(f.type).toLowerCase()] || '')} · ${num(f.price)} зол.</div></div>${btn('Основать', 'found-place', { county: c.county, site: f.site, place: f.place, type: f.type, name: f.nameRu }, '', f.allowed ? '' : f.reasonRu || 'Сейчас нельзя', !f.allowed)}</div>`).join('')
    + (q.autoBuild.realm ? '<p class="note">Управляющий строит сам по всей державе.</p>' : toggle(auto && auto.on, 'autobuild', { county: c.county }, 'Управляющий строит сам', 'только в этом графстве'));
  return fold('works:' + c.county, `<span class="mfold__t"><b>${esc(shortName(c.nameRu))}${c.capital ? ' ★' : ''}</b><small>${c.capital ? 'столица · ' : ''}${count(c.holdings.length, 'поселение', 'поселения', 'поселений')}${run || digs(c, q) ? ' · строится ' + (run + (digs(c, q) ? 1 : 0)) : ''}${opts ? ' · можно: ' + opts : ''}</small></span>`, inner, { data: { county: c.county } });
}
async function worksTab(out) {
  const q = out.q = await Q.works();
  if (q.error) return errorNote('о стройках');
  const own = q.counties.filter((c) => c.tenure === 'direct'), other = q.counties.filter((c) => c.tenure !== 'direct');
  const small = q.smallQueue || { active: 0, max: 0 }, field = q.fieldWorks || [], running = q.projects.length + field.length;
  // первый экран — до 80 слов (24 §3.2): два счёта мест, что идёт и одно предложение; управляющий, план и список краёв — ниже
  let body = summary(`<span class="nobr">Идёт построек <b>${num(q.queue.active)} из ${num(q.queue.max)}</b> ·</span> <span class="nobr">малых работ <b>${num(small.active)} из ${num(small.max)}</b></span>`, `В казне ${num(q.gold)}, за месяц ${goldS(q.monthlyNet)}`)
    + hint('works', `Постройки растят доход и стены, малые работы — поле боя. Задаток постройки — четверть цены, остальное понемногу каждый месяц; малую работу платят сразу. На что не хватает денег — кладите в план: начнётся само.`);
  body += bestBlock(q); // сначала — что делать, потом — что идёт
  if (running) body += section('Идут', q.projects.map(projectRow).join('') + field.map(fieldRow).join(''), { count: running, id: 'run' });
  body += toggle(q.autoBuild.realm, 'auto-realm', {}, 'Управляющий строит сам', 'по всей державе, лучшую стройку каждый месяц');
  if (q.plan.length) body += section('План', '<ol class="mplan">' + q.plan.map((p) => `<li><span><b>${esc(p.nameRu)}</b><small>${esc(where(p.holdingRu, p.countyRu))} · ${num(p.price)} зол.${p.waitRu ? '<br>' + esc(p.waitRu) : ''}</small></span><button type="button" class="mk-btn mk-btn--secondary" data-act="unplan-build" data-holding="${esc(p.holding)}" data-line="${esc(p.line)}" data-name="${esc(p.nameRu)}" aria-label="Убрать из плана: ${esc(p.nameRu)}">Убрать</button></li>`).join('') + '</ol>', { count: `${q.plan.length} из ${q.planSize}`, id: 'plan' });
  const gain = (c) => Math.min(1e9, ...c.holdings.map((h) => (h.best && Number(h.best.paybackYears)) || 1e9));
  own.sort(sortOf('works', 'gain') === 'name' ? byName : (a, b) => gain(a) - gain(b) || byName(a, b));
  if (own.length) body += section('Где строить', sortChips('works', 'gain', [['gain', 'Выгода'], ['name', 'Имя']]) + own.map((c) => countyWorks(c, q)).join(''), { id: 'where' });
  if (other.length) body += fold('works:other', `<span class="mfold__t"><b>Вне вашего удела</b><small>${count(other.length, 'графство', 'графства', 'графств')} · строить там нельзя</small></span>`, other.sort(byName).map((c) => mrow({ title: shortName(c.nameRu), lines: [esc(c.lockedRu || '')], act: 'menu-go', data: go('domain', { focus: c.county }) })).join(''));
  if (q.vassalProjects.length) body += section('Строят вассалы', '<ul class="list mlist">' + q.vassalProjects.map((p) => `<li><b>${esc(p.nameRu)}</b> — ${esc(p.payerRu)}, ${esc(shortName(p.countyRu))}<br><small>${esc(p.holdingRu)} · ${num(p.done)} из ${num(p.total)} мес.</small></li>`).join('') + '</ul>', { count: q.vassalProjects.length });
  return body;
}

// ── S27 «Владения» ───────────────────────────────────────────────────────────
const devLine = (c) => `Обжитость ${num(c.dev)} из ${num(c.devLimit)}${c.devPerYear ? ` <span class="nw ${c.devPerYear > 0 ? 'good' : 'bad'}">${c.devPerYear > 0 ? '↑' : '↓'} ${Math.abs(c.devPerYear).toLocaleString('ru-RU', { maximumFractionDigits: 2 })} в год</span>` : ''}`;
function countyRow(c, share) {
  const own = c.tenure === 'direct';
  const [raw, take] = goldPair(c.raw, c.take);
  const works = [nw('власть ' + pct(c.control)), count(c.holdings, 'поселение', 'поселения', 'поселений'), c.building ? count(c.building, 'стройка', 'стройки', 'строек') : '', own && c.freeSites ? nw('свободных мест: ' + num(c.freeSites)) : ''].filter(Boolean).join(' · ');
  return mrow({ title: shortName(c.nameRu) + (c.capital ? ' ★' : ''), tag: c.capital ? 'столица' : '', id: c.id, act: 'open', data: { sheet: 'county', target: c.id, tab: 'hold' }, foot: tenureBtn(c.id, c.tenureAction),
    num: own ? goldS(c.take) : '+' + take, unit: 'вам, зол./мес',
    lines: [own ? '' : `сбор ${raw} зол./мес · ваша доля ${nw(pct(share))}`, devLine(c), works + (c.treasurerHere ? ' · ' + nw('обустраивает Казначей') : '')] });
}
// «Взять в удел» / «Поставить элдормена» (§3.4): что выйдет или почему нельзя — на самой кнопке, слова и числа хоста
const TENURE_RU = { direct: 'Взять в удел', abstract: 'Поставить элдормена' };
export const tenureBtn = (id, a) => (a ? btn(TENURE_RU[a.to] + (a.ok ? '…' : ''), 'tenure', { county: id, to: a.to }, '', a.ok ? `доход державы ${goldS(a.deltaTotal)} зол./мес` : a.reasonRu || 'Сейчас нельзя', !a.ok) : '');
const DOMAIN_SORT = { income: (a, b) => b.take - a.take || byName(a, b), dev: (a, b) => b.dev - a.dev || byName(a, b), name: byName };
async function domainTab(out) {
  const [q, vq] = await Promise.all([Q.domain(), Q.vassals()]);
  out.q = q;
  const land = new Map((vq.vassals || []).map((v) => [String(v.id), v])); // кто из вассалов вольный и кто в недоимках
  if (q.error) {
    const r = await S.host.query('realm', {}).catch(() => ({})); // пожаловать землю можно и без сводки
    return errorNote('о владениях') + grantsBlock(r.grants, true);
  }
  const l = q.limit, sort = DOMAIN_SORT[sortOf('domain', 'income')] || DOMAIN_SORT.income;
  const inVas = q.vassals.reduce((s, v) => s + v.counties.length, 0);
  let body = summary(`Удел <b>${num(l.used)} из ${num(l.max)}</b>${l.multiplier < 1 ? ` · доход удела ${mult(l.multiplier)}` : ''}`, `${esc((q.titlesRu || []).map((t, i) => (i ? t : t[0].toUpperCase() + t.slice(1))).join(', '))} · графств ${num(q.counties)}${q.abstract.counties.length ? ' · ' + nw('под элдорменами ' + num(q.abstract.counties.length)) : ''}${inVas ? ' · ' + nw('у вассалов ' + num(inVas)) : ''}`)
    + (l.overLimit ? `<p class="note bad mwarn"><i class="mk-i mk-i--warning"></i> Удел сверх предела: каждое ваше графство даёт лишь ${mult(l.multiplier)} дохода. Лишнее графство можно отдать элдормену или пожаловать.</p>` : '')
    + hint('domain', 'Свой удел — земли, которыми правите сами: весь доход ваш, строить можно. Удел не бесконечен: сверх предела доход падает. Лишнее можно отдать элдормену — он платит долю, но строить там нельзя.')
    + fold('domain:limit', '<span class="mfold__t"><small>Откуда предел удела</small></span>', `<p class="note">Предел: ${esc(l.formulaRu)}. ${l.nextMultiplier != null && !l.overLimit && l.used >= l.max ? `Ещё одно графство в уделе — и доход всего удела станет ${mult(l.nextMultiplier)}. ` : ''}Деление земли на удел, элдорменов и вассалов — условность игры.</p>`, { cls: 'mfold--thin' })
    + fold('domain:words', '<span class="mfold__t"><small>Что значат слова</small></span>', '<p class="note"><b>Обжитость</b> — сколько земли распахано и заселено: чем больше, тем выше сбор и ополчение. <b>Власть</b> — насколько графство вас слушается: при 50 % придёт лишь половина сбора и людей. <b>Предел</b> — сколько графств можно держать самому без потерь.</p><p class="note"><b>Вассал</b> держит шир сам: строит на свои деньги и сам водит своих людей. <b>Элдормен</b> — ваш наместник: шир остаётся вашим, он лишь собирает его и платит вам долю; вернуть такой шир можно приказом, а пожалованный — нельзя.</p>', { cls: 'mfold--thin' })
    + sortChips('domain', 'income', [['income', 'Доход'], ['dev', 'Обжитость'], ['name', 'Имя']]);
  body += section('Свой удел', q.direct.counties.slice().sort(sort).map((c) => countyRow(c)).join('') || '<p class="note">Своей земли нет.</p>', { count: q.direct.counties.length, note: goldS(q.direct.income) + ' зол./мес', id: 'direct' });
  if (q.abstract.counties.length) body += section('Под элдорменами', '<p class="note">Шир ведёт элдормен: вам идёт доля по Ряду, строить там нельзя.</p>' + fold('abstract:why', '<span class="mfold__t"><small>Кто такой элдормен и как строить</small></span>', '<p class="note">Имя элдормена в источниках не сохранилось. Хотите строить — возьмите графство в удел.</p>', { cls: 'mfold--thin' }) + q.abstract.counties.slice().sort(sort).map((c) => countyRow(c, q.abstract.sharePct)).join(''), { count: q.abstract.counties.length, note: goldS(q.abstract.income) + ' зол./мес', id: 'abstract' });
  body += section('У вассалов', q.vassals.length ? q.vassals.map((v) => mrow({ title: v.nameRu, tag: v.titleRu + ((land.get(String(v.id)) || {}).autonomyRu ? ' · ' + land.get(String(v.id)).autonomyRu : ''), id: (v.counties[0] || {}).id, act: 'menu-go', data: go('vassals', { focus: v.id }),
    lines: [`${v.counties.map((c) => `${esc(shortName(c.nameRu))} · Обжитость ${num(c.dev)}`).join('<br>')}`, `платит вам <b class="good">${gold(v.paid)}</b> зол./мес · ${nw(pct(v.sharePct))}`, (land.get(String(v.id)) || {}).taxMultRu ? duesLine(land.get(String(v.id))) : ''] })).join('') + linkRow('Все вассалы', '', 'menu-go', go('vassals'))
    : '<p class="note">Вассалов нет: вся земля в вашей руке или под элдорменами.</p>', { count: q.vassals.length ? inVas : null, note: q.vassals.length ? goldS(q.vassals.reduce((s, v) => s + v.paid, 0)) + ' зол./мес' : '', id: 'vassals' });
  return body + grantsBlock(q.grants);
}
// Пожаловать графство: прежний раздел «Титулов», теперь внизу «Владений»
function grantsBlock(grants, open) {
  if (!grants || !grants.length) return '';
  return fold('grants', `<span class="mfold__t"><b>Пожаловать графство</b><small>${count(grants.length, 'графство', 'графства', 'графств')} на выбор</small></span>`,
    '<p class="note">Пожалованное графство уходит вассалу: удел меньше, ропот тише, на карте — его оттенок.</p>'
    + grants.map((g) => fold('grant:' + g.title, `<span class="mfold__t"><b>${esc(shortName(g.titleName))}${g.capital ? ' ★' : ''}</b><small>${g.capital ? 'столица' : ''}</small></span>`,
      (g.capital ? '<p class="note bad mwarn"><i class="mk-i mk-i--warning"></i> <span>Это ваша столица: отдадите — не будет ни дохода с неё, ни строек в ней.</span></p>' : '')
      + ((g.to || []).slice(0, 4).map((r) => btn(`Пожаловать: ${r.name}, ${r.age} ›`, 'grant', { title: g.title, to: r.id }, '', (r.landed ? 'уже с землёй' : 'без земли') + ' · умение «Хозяйство» ' + r.stewardship + (r.op != null ? ' · к вам ' + (r.op > 0 ? '+' : r.op < 0 ? '−' : '') + Math.abs(r.op) + ' ' + (r.opZoneRu || '').toLowerCase() : ''))).join('') || '<p class="note">Сейчас некому.</p>'))).join(''), { open });
}

// ── S28 «Вассалы» ────────────────────────────────────────────────────────────
const opLine = (v) => opBadge(v.op, v.opZoneRu, v.opZone) + ((v.opWhyRu || []).length ? ` <small class="opwhy">${esc(v.opWhyRu.slice(0, 3).join(', '))}</small>` : '');
const payLine = (v) => { const [g, p] = goldPair(v.gross, v.paid); return `Доход ${g} → ${nw(`вам <b class="good">${p} · ${pct(v.sharePct)}</b>`)}`; };
// Вольный даёт людей по согласию: слово хоста и рядом — чего не хватает
const levyLine = (v) => {
  if (v.sendsLevy === false) return `Ополчение ${num(v.levyOwn)} → <b class="bad">${esc(v.sendsLevyRu || 'не шлёт')}</b>${v.free && !v.free.consents && !v.free.fights ? ` <small>нужно расположение ${signed(v.free.need)}, сейчас ${signed(v.free.have)}</small>` : ''}`;
  return `Ополчение ${num(v.levyOwn)} → ${nw(`вам <b>${num(v.levyToUs)} · ${pct(v.levyPct)}</b>`)}${v.free ? ' <small>по своему согласию</small>' : ''}`;
};
/** Почему доля не та, что по Ряду (§4.3): недоимки или охотная уплата — от расположения к вам. */
const duesLine = (v) => (v.taxMultRu ? `<span class="mtag${v.arrears ? '' : ' mtag--good'}">${esc(v.taxMultRu)}</span> <small>${v.arrears ? 'платит меньше' : 'платит больше'}: расположение ${signed(v.op)}</small>` : '');
const freeLine = (v) => (v.autonomyRu ? `<span class="mtag mtag--free">${esc(v.autonomyRu)}</span> <small>подать наименьшая при любом Ряде</small>` : '');
const noteLine = (v) => (v.noteRu ? `<small class="mnoteline"><i class="mk-i mk-i--info" aria-hidden="true"></i><span>${esc(v.noteRu)}${relMark(v.noteReliability)}</span></small>` : '');
const REL_RU = { A: 'летопись или грамота того времени', B: 'вывод историков', C: 'предание' };
const relMark = (r) => (r ? ` <span class="relchip relchip--${esc(r)}" role="img" aria-label="надёжность: ${esc(REL_RU[r] || '')}">${esc(r)}</span>` : '');
/** «Отчего доля у всех разная»: ставка по Ряду и ступени расположения — числа хоста (contract.opinionSteps). */
function duesFold(c, free) {
  const base = (c.options.find((o) => o.key === c.current) || {}).taxPct;
  if (!(c.opinionSteps || []).length || base == null) return '';
  return fold('vassals:dues', '<span class="mfold__t"><small>Отчего доля у всех разная</small></span>', `<p class="note">По Ряду вассал отдаёт ${pct(base)} своего дохода. Обиженный платит не всё, преданный — с лихвой:</p><ul class="mdues">${c.opinionSteps.map((x) => `<li><span>расположение ${esc(x.opinionRu)}</span><b>${esc(x.multRu)} = ${pct(base * x.mult)}</b></li>`).join('')}</ul>${free.length ? `<p class="note">Вольный платит наименьшую долю — ${pct(free[0].free.taxPct)}. С лихвой не платит, но обиженный задолжает и он.</p>` : ''}<p class="note">Поднять расположение: дар, пир или похвала — в карточке вассала, «Действия».</p>`, { cls: 'mfold--thin' });
}
function pactBlock(c, free) {
  const cards = c.options.map((o) => {
    const on = o.key === c.current;
    const inner = `<b class="mpact__t">${esc(o.ru)}</b><span>налог ${pct(o.taxPct)}</span><span>людей ${pct(o.levyPct)}</span><span class="mpact__d">${on ? '✓ действует' : `${goldS(o.goldDelta)} зол./мес<br>${o.menDelta > 0 ? '+' : o.menDelta < 0 ? '−' : ''}${num(Math.abs(o.menDelta))} чел.`}</span>`;
    return on ? `<div class="mpact__c is-on" aria-current="true">${inner}</div>` : `<button type="button" class="mpact__c" data-act="tax-ask" data-level="${esc(o.key)}"${c.canChange ? '' : ' disabled'}>${inner}${c.canChange ? '<span class="mpact__go">Сменить ›</span>' : `<span class="mk-btn__reason">${esc(c.reasonRu || 'Сейчас нельзя')}</span>`}</button>`;
  }).join('');
  const until = c.cooldownUntil ? ` Снова можно с ${esc(dateRu(c.cooldownUntil))}.` : '';
  return section('Ряд: ' + ((c.options.find((o) => o.key === c.current) || {}).ru || PACT_RU[c.current] || ''), `<div class="mpact">${cards}</div><p class="note">Ряд — уговор: сколько вассалы и элдормены отдают серебром, сколько людьми. Сменить — ${num(c.cost.prestige)} престижа (у вас ${num(c.cost.have)}), не чаще раза в пять лет.${until}${free.length ? ` Вольных Ряд не касается: ${esc(free.map((v) => v.nameRu).join(', '))}.` : ''}</p>${duesFold(c, free)}`, { id: 'pact' });
}
/** «Задобрить ›»: недоимки и отказ в людях лечит расположение — сразу к дару. */
const courtBtn = (v) => (S.rp && (v.arrears || (v.free && !v.free.consents && !v.free.fights)) ? btn('Задобрить ›', 'court-deed', { id: v.id, deed: 'gift' }, '', 'дар, пир или похвала поднимут расположение') : '');
const VAS_SORT = { power: (a, b) => b.powerPct - a.powerPct || byName(a, b), paid: (a, b) => b.paid - a.paid || byName(a, b), op: (a, b) => a.op - b.op || byName(a, b) };
async function vassalsTab(out) {
  const q = out.q = await Q.vassals();
  if (q.error) return errorNote('о вассалах');
  const s = q.summary, list = q.vassals.slice().sort(VAS_SORT[sortOf('vassals', 'power')] || VAS_SORT.power);
  let body = list.length ? summary(`Вассалы платят <b>${gold(s.paid)} зол./мес</b> — ${pct(s.pctOfGross)} дохода`, `и дают ${num(s.levyToUs)} чел. — ${pct(s.pctOfLevy)} вашего ополчения`)
    + hint('vassals', 'Каждый вассал отдаёт вам долю своего дохода и часть людей. Сколько — решает Ряд: «Казна» берёт больше серебра, «Знамёна» — больше людей. Обиженный вассал платит не всё.')
    : summary('У вас нет вассалов', 'Пожалуйте графство верному человеку — он будет платить долю и водить людей.') + linkRow('Пожаловать', 'Владения', 'menu-go', go('domain'));
  if (list.length || (s.abstract && s.abstract.counties)) body += pactBlock(q.contract, list.filter((v) => v.free));
  if (list.length) {
    body += section('Вассалы', sortChips('vassals', 'power', [['power', 'Сила'], ['paid', 'Платит'], ['op', 'Расположение']]) + list.map((v) => mrow({ title: v.nameRu, tag: v.titleRu, id: v.id, lead: faceHtml(v.id, v.nameRu), act: 'court-person', data: { id: v.id }, cls: 'mrow--vassal', tone: v.op <= -50 ? 'bad' : '', foot: courtBtn(v),
      lines: [freeLine(v), v.minor ? '<b>Малолетний, правит опекун</b>' : '', payLine(v), duesLine(v), levyLine(v),
        `<span class="mprog">${bar(v.powerPct, `сила ${v.powerPct} % вашей`)}<span>сила ${pct(v.powerPct)} вашей</span></span>`,
        v.strongHand ? `<span class="mtag">Сильная рука</span> <small>${esc(v.strongHandRu || '')}</small>` : '', opLine(v), noteLine(v)] })).join(''), { count: list.length, note: 'доход — зол./мес', id: 'list' });
  }
  if (s.abstract && s.abstract.counties) body += '<div class="mlinks">' + linkRow('Под элдорменами', `${count(s.abstract.counties, 'шир', 'шира', 'широв')} · ${gold(s.abstract.income)} зол./мес · ${pct(s.abstract.sharePct).replace(' ', '\u00a0')}`, 'menu-go', go('domain')) + '</div>';
  return body;
}
/** Что значит «вольный» (§9.5): условия — слова хоста. */
export const termsList = (f) => `<ul class="mterms">${(f.termsRu || []).map((t) => `<li>${esc(t)}</li>`).join('')}</ul>`;
/** Блок «Земля и подати» на листе своего вассала (S9R); null — не наш вассал или сведений нет. Те же числа, что во «Вассалах». */
export async function landBlock(id) {
  const q = await Q.vassals();
  const v = !q.error && q.vassals.find((x) => String(x.id) === String(id));
  if (!v) return null;
  const el = document.createElement('section');
  el.className = 'rp-sec mland';
  el.innerHTML = `<h3 class="rp-sec__title"><span>Земля и подати</span></h3>
    <p class="mland__p"><b>${v.counties.map((c) => esc(c.nameRu)).join(', ')}</b> · ${v.subVassals ? 'своих вассалов: ' + num(v.subVassals) : 'своих вассалов нет'}</p>
    <p class="mland__p">${payLine(v)} <small>зол./мес</small></p>${v.taxMultRu ? `<p class="mland__p">${duesLine(v)}</p>` : ''}<p class="mland__p">${levyLine(v)}</p>
    <p class="mland__p">Казна ${num(v.gold)} зол. · сила ${pct(v.powerPct)} вашей</p>
    ${v.free ? `<p class="mland__p"><span class="mtag mtag--free">${esc(v.autonomyRu)}</span> вассал:</p>${termsList(v.free)}` : ''}${v.noteRu ? `<p class="mland__p">${noteLine(v)}</p>` : ''}
    ${linkRow('Все вассалы', 'Держава › Вассалы', 'menu-go', go('vassals', { focus: v.id }))}`;
  return el;
}

// ── Лист графства: чья рука (§2.2, §3.5) ─────────────────────────────────────
/** 'direct' | 'abstract' | 'vassal' | null (чужое). Хост без поля tenure — по сводке «Владений», без неё — по карте. */
export async function countyTenure(q, mc) {
  if (!q.mine) return null;
  if (q.tenure) return q.tenure;
  const d = await Q.domain();
  if (!d.error) {
    if (d.direct.counties.some((c) => c.id === q.id)) return 'direct';
    if (d.abstract.counties.some((c) => c.id === q.id)) return 'abstract';
    if (d.vassals.some((v) => v.counties.some((c) => c.id === q.id))) return 'vassal';
  }
  return mc.domain ? 'direct' : 'vassal';
}
/** Вассал, что держит графство, — из «Вассалов»; null — не вассальное или сведений нет. */
export async function countyVassal(q, tenure) {
  if (tenure !== 'vassal') return null;
  const v = await Q.vassals();
  return (!v.error && v.vassals.find((x) => String(x.id) === String(q.holder))) || null;
}
/** Подзаголовок листа графства — ссылка на строку во «Владениях». */
export const countySub = (q, tenure, dev, v) => `<button type="button" class="lnk msub" data-act="menu-go" data-tab="domain" data-focus="${esc(q.id)}">${tenure === 'direct' ? 'наш удел' : tenure === 'abstract' ? 'под элдорменом' : (v && v.free ? 'вольный вассал ' : 'у вассала ') + esc(q.holderName || '')} ›</button> · ${dev}`;
/** Одна строка вместо кнопок стройки: почему здесь не строим мы. */
export function countyLocked(q, tenure, v) {
  const lead = '<i class="mk-i mk-i--lock"></i>';
  if (tenure === 'abstract') return mrow({ title: 'Строить здесь нельзя', lines: ['Шир под элдорменом. Строить можно только в своём уделе.'], lead, act: 'menu-go', data: go('domain', { focus: q.id }), foot: tenureBtn(q.id, q.tenureAction) });
  if (v && v.free) return mrow({ title: 'Вам здесь строить нельзя', lead, act: 'menu-go', data: go('vassals', { focus: q.holder }),
    lines: [`${esc(shortName(q.name))} держит ${esc(q.holderName || '')} — <b>${esc(v.autonomyRu)}</b> вассал. На его земле вы не строите и своих людей не ставите: строит он сам.`, `Вам идёт подать — ${pct(v.sharePct)} его дохода.`, noteLine(v)] });
  return mrow({ title: 'Строит держатель: ' + (q.holderName || ''), lines: ['Земля вассала. Он платит вам долю и сам решает, что строить.'], lead, act: 'menu-go', data: go('vassals', { focus: q.holder }) });
}
/** Кнопка «В план» для линии, которой мешают только деньги или очередь (§2.2). */
export const planBtn = (o, holding) => (o.planAllowed == null || o.allowed || !['NoGold', 'QueueFull'].includes(o.refusal) ? ''
  : btn('В план', 'plan-build', { holding, line: o.line, name: o.nameRu }, '', o.planAllowed ? '' : o.planReasonRu || 'Сейчас нельзя', !o.planAllowed));

// ── «Указатель» (§1.4): все меню, каждое в одно касание ──────────────────────
const INDEX = [['Главы и дела', 'что делать и что за это дают', 'chapters', '', 'pl-867-01-longships'], ['Казна', 'Держава › Казна', 'realm', 'treasury', 'pl-market'], ['Владения', 'Держава › Владения', 'realm', 'domain', 'pl-harvest'], ['Вассалы', 'Держава › Вассалы', 'realm', 'vassals', 'pl-867-14-fyrd-home'], ['Стройки', 'Держава › Стройки', 'realm', 'works', 'pl-build'],
  ['Витан и законы', 'Двор › Витан', 'court', 'witan', 'pl-867-05-witan'], ['Дипломатия', 'Двор › Дипломатия', 'court', 'diplomacy', 'pl-867-07-feast'], ['Замыслы и тайны', 'Двор › Замыслы', 'court', 'schemes', 'pl-brothers'], ['Войска и войны', 'Войско', 'armies', '', 'pl-camp'], ['Летопись', 'Летопись', 'chronicle', '', 'pl-867-06-scriptorium']];
export const indexSection = () => section('Указатель', '<div class="mlinks mindex">' + INDEX.map(([ru, where, sheet, tab, art]) => linkRow(ru, where, 'menu-go', { sheet, tab }, thumb([art]) || ' ')).join('') + '</div>', { id: 'index' });

// ── Окно «Сменить Ряд»: цена, что изменится, когда (§1.7) ────────────────────
/** Чем стройка обернётся для казны (§0, «прогноз до приказа»): доход до и после; ниже нуля — когда опустеет казна. */
const incomeText = (q) => (q.netAfter == null || q.netBefore == null ? '' : `${goldS(q.netBefore)} → ${goldS(q.netAfter)} зол./мес`);
export const incomeRow = (q) => (incomeText(q) ? [['Доход, пока строим', `<b${q.netAfter < 0 ? ' class="bad"' : ''}>${incomeText(q)}</b>`]] : []);
// full = false — окно подтверждения: совет «дождаться или скопить» уходит под «Подробнее» (incomeAdvice)
export const incomeAdvice = (q) => (q.allowed === false || q.netAfter == null || q.netAfter >= 0 || !q.brokeOn ? '' : '<p class="note">Казна будет убывать. Надёжнее дождаться конца прежней стройки или скопить запас.</p>');
export const incomeWarn = (q, full = true) => (q.allowed === false || q.netAfter == null || q.netAfter >= 0 ? ''
  : q.brokeOn ? `<p class="note bad mwarn"><i class="mk-i mk-i--warning"></i> <span>${full ? 'Казна будет убывать. ' : ''}Работы встанут ≈ ${esc(q.brokeOnRu || dateRu(q.brokeOn))}: казна опустеет.${full ? ' Надёжнее дождаться конца прежней стройки или скопить запас.' : ''}</span></p>`
    : '<p class="note">Казна будет убывать, но запаса хватит на всю стройку.</p>');
function incomeLine(q) { const t = incomeText(q); return t ? `<span${q.netAfter < 0 ? ' class="bad"' : ''}>доход станет ${t}${q.brokeOn ? ` · казна опустеет ≈ ${esc(q.brokeOnRu || dateRu(q.brokeOn))}` : ''}</span>` : ''; }

export const REALM_WINDOWS = {
  // S4 «Пожаловать графство»: кому, что изменится, цена — до приказа; забрать назад без войны нельзя
  async confirm_grant(e) {
    const q = await menuForecast('grant_quote', { title: e.title, to: e.to });
    if (q.error) return win('Земля', 'Пожаловать графство', { html: errorNote('о пожаловании'), actions: close('Закрыть', true) });
    return win('Пожаловать графство', shortName(q.titleRu), {
      html: (q.warnRu ? `<p class="note bad mwarn mwarn--strong" role="alert"><i class="mk-i mk-i--warning"></i> <b>${esc(q.warnRu)}</b></p>` : '')
        + kv([['Кому', `<b>${esc(q.toRu || '')}</b>`], ...(q.rows || []).map((r) => [r.nameRu, esc(r.textRu)])]),
      actions: btn(q.capital ? 'Да, отдать столицу' : 'Да, пожаловать', 'grant-go', { title: e.title, to: e.to, name: shortName(q.titleRu) }, q.capital ? 'danger' : 'primary', q.ok ? '' : q.reasonRu || 'Сейчас нельзя', !q.ok) + close('Отмена', false, false) });
  },
  // S4 «Взять в удел» / «Поставить элдормена» (§3.4): итог первым, под ним — из чего он сложен; всё — ответ tenure_quote
  async confirm_tenure(e) {
    const q = await menuForecast('tenure_quote', { county: e.county, tenure: e.to });
    if (q.error || q.domainAfter == null) return win('Земля', TENURE_RU[e.to] || '', { html: q.reasonRu ? `<p class="note">${esc(q.reasonRu)}</p>` : errorNote('о графстве'), actions: close('Закрыть', true) });
    const take = e.to === 'direct', name = countyName(e.county), tone = (n) => (n <= -0.005 ? 'bad' : n >= 0.005 ? 'good' : '');
    const g2 = (n) => (n > 0 ? '+' : '') + gold(n, 2); // до сотых: слагаемые на экране складываются в итог
    const line = (ru, was, d) => `<li><span>${ru}${was ? `<small>${was}</small>` : ''}</span><b class="${tone(d)}">${g2(d)}</b></li>`;
    const over = q.domainAfter > q.limit;
    const parts = [line(`С графства ${esc(name)}`, `${gold(q.countyAfter, 2)} вместо ${gold(q.countyBefore, 2)}`, q.deltaCounty),
      Math.abs(q.deltaDomain) >= 0.005 ? line('С остального удела', q.multiplierAfter !== q.multiplierBefore ? `доход удела ${mult(q.multiplierAfter)} вместо ${mult(q.multiplierBefore)}` : '', q.deltaDomain) : '',
      Math.abs(q.deltaOther) >= 0.005 ? line('Двор, бурги и сюзерен', '', q.deltaOther) : ''].join('');
    return win(take ? 'Шир — под вашу руку' : 'Шир — под руку элдормена', `${TENURE_RU[e.to]}: ${name}`, {
      html: `<p class="mtotal">Доход державы <b class="${tone(q.deltaTotal)}">${g2(q.deltaTotal)} зол./мес</b></p><ul class="mledger">${parts}</ul>`
        + (over ? `<p class="note bad mwarn"><i class="mk-i mk-i--warning"></i> <span>Удел станет больше предела: каждое ваше графство будет давать ${mult(q.multiplierAfter)} дохода.</span></p>` : '')
        + kv([['Цена', 'без платы'], ['Удел', `${num(q.domainBefore)} → ${num(q.domainAfter)} <small>предел ${num(q.limit)}</small>`],
          q.deltaLevy ? ['Людей в сборе', `<b class="${q.deltaLevy < 0 ? 'bad' : 'good'}">${signed(q.deltaLevy)}</b>`] : null,
          q.controlHit ? ['Власть в графстве', `<b class="bad">−${num(q.controlHit)}</b> <small>шир привыкает к новой руке</small>`] : null,
          ['Стройки', take ? 'сможете строить здесь сами' : '<span class="bad">строить здесь вы больше не сможете</span>'],
          ['Когда', `на следующий день, доход — с ближайшего счёта${q.cooldownMonths ? `; снова сменить — через ${num(q.cooldownMonths)} мес.` : ''}`]]),
      actions: btn(take ? 'Да, взять в удел' : 'Да, поставить элдормена', 'tenure-go', { county: e.county, to: e.to, name }, q.deltaTotal < 0 ? '' : 'primary', q.ok ? '' : q.reasonRu || 'Сейчас нельзя', !q.ok) + close('Отмена', false, false) });
  },
  async confirm_tax(e) {
    const q = await menuForecast('tax_level_quote', { level: e.level });
    if (q.error) return win('Ряд с вассалами', 'Сменить Ряд', { html: errorNote('о Ряде'), actions: close('Закрыть', true) });
    return win('Ряд с вассалами', 'Ряд: ' + (PACT_RU[e.level] || ''), {
      html: kv([['Цена', `${num(q.prestigeCost)} престижа <small>у вас ${num(S.st.hud.prestige)}</small>`], ['Что изменится', esc(q.textRu || '') + (q.noteRu ? `<br><small>${esc(q.noteRu)}</small>` : '')], ['Когда', 'с ближайшего месячного счёта; снова сменить можно через пять лет']]),
      actions: btn('Сменить Ряд', 'tax-go', { level: e.level }, 'primary', q.ok ? '' : q.reasonRu || 'Сейчас нельзя', !q.ok) + close('Отмена', false, false) });
  },
};

// ── Действия ─────────────────────────────────────────────────────────────────
export const REALM_ACT = {
  /** Открыть вкладку любого раздела; focus — строка, которую показать и подсветить. */
  async 'menu-go'(d) { if (S.rpOpen && S.rp) S.rp.closeAll(); await openSheet(d.sheet || 'realm', '', d.tab || null, d.focus ? { focus: d.focus } : null); },
  async 'tax-ask'(d) { await openWindow({ kind: 'confirm_tax', level: d.level }); },
  async 'tax-go'(d) { await submit({ kind: 'set_tax_level', level: d.level }, 'Ряд изменён: ' + (PACT_RU[d.level] || '')); closeWindow(); await refreshSheet(); },
  async tenure(d) { await openWindow({ kind: 'confirm_tenure', county: d.county, to: d.to }); },
  async 'tenure-go'(d) {
    const ok = await submit({ kind: 'set_county_tenure', county: d.county, tenure: d.to }, d.to === 'direct' ? `Взято в удел: ${d.name}. Теперь здесь строите вы.` : `${d.name}: шир ведёт элдормен.`);
    closeWindow(); if (!ok) return;
    if (S.sheet && S.sheet.kind === 'realm') { S.sheet.prefill = { focus: d.county }; S.sheet.focused = false; } // графство ушло в другой раздел: показать, где оно теперь
    await refreshSheet();
  },
  async 'grant-go'(d) {
    const ok = await submit({ kind: 'grant_title', title: d.title, recipient: d.to }, `Пожаловано: ${d.name || 'графство'}. Цвет на карте сменится.`);
    closeWindow(); if (ok) await refreshSheet();
  },
  async 'auto-realm'(d) { await submit({ kind: 'set_build_automation', county: null, on: d.on === '1' }, d.on === '1' ? 'Управляющий строит сам по всей державе' : 'Стройки — по вашему слову'); await refreshSheet(); },
  async 'plan-build'(d) { await submit({ kind: 'plan_construction', holding: d.holding, line: Number(d.line), remove: false }, `В плане: ${d.name || 'стройка'}. Начнётся само, когда будут место и деньги.`); await refreshSheet(); },
  async 'unplan-build'(d) { await submit({ kind: 'plan_construction', holding: d.holding, line: Number(d.line), remove: true }, `Убрано из плана: ${d.name || 'стройка'}`); await refreshSheet(); },
  async 'found-place'(d) { await openWindow({ kind: 'confirm_found', site: Number(d.site), county: d.county, place: d.place, type: d.type, name: d.name }); },
};
/** Совет «сверх предела удела» ведёт туда, где приказ возможен: графство, которое выгоднее всего отдать элдормену; нет такого — к пожалованию. */
export async function countyToGive() {
  const d = await Q.domain();
  if (d.error) return '';
  const can = d.direct.counties.filter((c) => !c.capital && c.tenureAction && c.tenureAction.ok && c.tenureAction.to === 'abstract');
  return (can.sort((a, b) => b.tenureAction.deltaTotal - a.tenureAction.deltaTotal)[0] || {}).id || 'grants';
}
