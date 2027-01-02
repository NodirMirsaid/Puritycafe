// «Поле края» (24 «Тише события» §4.1–4.4; 22 §6): три клетки, на которых войско примет бой дома, и малые работы на них.
// Только показ: местность, работы, цены, сроки, «шанс дома» и отказы — ответы ведущего (county_sheet.field, прогноз
// field_work_quote, вид realm_works — контракт WORKS-CONTRACT.md). Приказ один: field_work (заказ и отмена).
//   • fieldBlock(field, county)  — блок для листа края: клетки рисунком и словом, как Колонны на Ратном столе;
//   • окно field { county, col, work? } — касание клетки: можно строить — подтверждение, идёт работа — её срок и «Остановить»,
//     иначе — что клетка даёт обороне;
//   • armyText(armyRu, field)    — «Для войска: …» одной строкой для списка построек и подтверждения.
import { S, esc, num, submit, closeWindow, openWindow, refreshSheet, confirm2, isStalled } from '../app.js';
import { btn, win, close, dateRu } from '../screens.js';
import { moreHtml } from '../lead.js';
import { sfx } from '../sfx.js';
import { artStyle, hasArt } from '../war/line/cards.js';
import { workArt } from '../war/line/works.js';
import { menuQuery, menuForecast, errorNote, section, mrow, bar, count } from './common.js';

const low = (s) => (s ? s[0].toLowerCase() + s.slice(1) : '');
const word1 = (s) => String(s || '').split(' ')[0];
const monthsRu = (n) => count(n, 'месяц', 'месяца', 'месяцев');
const goldRu = (n) => num(n) + ' зол.';
const readyRu = (x) => x.readyOnRu || dateRu(x.readyOn);

/** «Для войска» одной строкой: что станет с полем и шанс дома, если ведущий их прислал; иначе — его же слова. Пусто — войску ничего. */
export function armyText(armyRu, field) {
  const c = field && field.chance, e = field && field.effectRu;
  const gain = c && c.after !== c.before ? `шанс отбиться ${c.before} → ${c.after}` : '';
  return e ? [low(e.split(':')[0]), gain].filter(Boolean).join(', ') : low(armyRu || '');
}
/** Картина клетки с работой поверх: plan — работа ещё идёт (пунктир). */
function pic(t, work, { plan = false, cls = '', inner = '' } = {}) {
  const st = artStyle(t.art), own = work && hasArt(work.art) ? artStyle(work.art) : '';
  return `<span class="fld__pic${cls ? ' ' + cls : ''}"${own && !plan ? own : st}>${inner}${work && (!own || plan) ? workArt(work.art, { plan }) : ''}</span>`;
}
/** Что клетка даёт обороне — словами ведущего, коротко: полный текст стоит в окне клетки. */
function defRu(t) {
  const has = (re) => (t.notesRu || []).some((n) => re.test(n));
  const all = [t.place ? `обороне +${t.place}` : '', has(/^Обороне легче/) ? 'нам легче' : '', has(/^Врагу труднее/) ? 'врагу труднее' : '', has(/^Тесно/) ? 'врагу тесно' : ''].filter(Boolean);
  return all.join(', ') || ((t.notesRu || []).length ? 'есть примета' : 'защиты нет');
}
function tileBtn(t, f, county) {
  const b = t.building, opts = (f.options || []).filter((o) => o.col === t.col), o = opts.find((x) => x.ok);
  const later = !o && !b && !t.work && f.mine ? opts[0] : null; // сейчас нельзя (мест или золота нет) — работа с листа не пропадает
  const now = b ? `<span class="fld__run">${esc(word1(b.nameRu))}: ещё ${num(b.monthsLeft)} мес.</span>`
    : t.work && t.fromRu === 'Малая работа' ? '<span class="fld__ok">✓ готово</span>'
      : o && !t.work ? `<span class="fld__add">${esc(word1(o.nameRu))} ${goldRu(o.cost).replace(' ', '\u00a0')}</span>` : later ? `<span class="fld__add is-later">${esc(word1(later.nameRu))} · потом</span>` : '';
  const say = `${t.colRu}: ${t.nameRu}${t.work ? ', ' + t.work.nameRu : ''}. ${defRu(t)}.${b ? ` Идёт: ${b.nameRu}, ещё ${b.monthsLeft} мес.` : o ? ` Можно: ${o.nameRu}, ${o.cost} зол.` : later ? ` Потом: ${later.nameRu}. ${later.whyNotRu || ''}` : ''}`;
  return `<button type="button" class="fld__tile${t.work ? ' is-work' : ''}${b ? ' is-run' : ''}" data-act="field-tile" data-county="${esc(county)}" data-col="${t.col}" aria-label="${esc(say)}">
    ${pic(t, t.work || b, { plan: !t.work && !!b, inner: `<small class="fld__col">${esc(t.colRu)}</small>${o && !b && !t.work ? '<i class="fld__plus" aria-hidden="true">+</i>' : ''}` })}
    <span class="fld__t"><b>${esc(t.nameRu)}</b>${t.work ? `<span class="fld__work">${esc(t.work.nameRu)}</span>` : ''}<span class="fld__def">${esc(defRu(t))}</span>${now}</span></button>`;
}
/** Блок «Поле края» листа края. Без поля (старая сборка) — пусто. */
export function fieldBlock(f, county) {
  if (!f || !(f.tiles || []).length) return '';
  const small = f.smallQueue || {}, stuck = f.mine && !f.underWay && (f.options || []).length && !f.options.some((o) => o.ok) ? (f.options[0].whyNotRu || '') : '';
  const line = f.underWay ? runLine(f.underWay) : stuck ? esc(stuck) : '';
  return section('Поле края', `<div class="fld" role="group" aria-label="Поле края: три клетки">${f.tiles.map((t) => tileBtn(t, f, county)).join('')}</div>${line ? `<p class="note fld__line">${line}</p>` : ''}`,
    { note: f.mine ? `идёт малых работ: ${num(small.active)} из ${num(small.max)}` : '', id: 'field' });
}
const runLine = (w) => (isStalled(w.stall) ? `<b class="bad">Стоит: ${esc(w.stallRu || '')}</b>` : `${esc(w.nameRu)}: готово ${esc(readyRu(w))}`);

/** Строка идущей малой работы в листе «Стройки». */
export function fieldRow(w) {
  const bad = isStalled(w.stall);
  return mrow({ title: w.nameRu, tag: `${w.countyRu} · ${low(w.colRu)}`, tone: bad ? 'bad' : '', act: 'field-tile', data: { county: w.county, col: w.col }, id: 'field:' + w.county,
    lead: `<span class="bart fld__thumb">${workArt(w.art)}</span>`,
    lines: [`<span class="mprog">${bar(100 * w.done / (w.total || 1), `сделано ${w.done} из ${w.total} месяцев`)}<span>${num(w.done)} из ${num(w.total)} мес.</span></span>`, bad ? runLine(w) : 'готово ' + esc(readyRu(w))] });
}
/** Предложение малой работы (realm_works.best вида field_work) строкой листа «Стройки». */
export function fieldBest(b) {
  const q = b.fieldWork;
  return mrow({ title: q.nameRu, tag: `${q.countyRu} · ${low(q.colRu)}`, lead: `<span class="bart fld__thumb">${workArt(q.art)}</span><span class="mstar" aria-hidden="true">★</span>`, act: 'field-tile', data: { county: q.county, col: q.col, work: q.work },
    lines: [`${goldRu(q.cost)} · ${num(q.months)} мес.`, chanceRu(q.chance) || esc(b.armyRu || q.effectRu || ''), q.ok ? '' : `<span class="bad">${esc(q.whyNotRu || '')}</span>`],
    foot: q.ok ? btn('Строить', 'field-tile', { county: q.county, col: q.col, work: q.work }, 'primary') : '' });
}
const chanceRu = (c) => (c ? `Шанс отбиться: <b${c.after > c.before ? ' class="good"' : ''}>${num(c.before)} → ${num(c.after)}</b>` : '');

// ── Окно клетки ──────────────────────────────────────────────────────────────
const notes = (t) => ((t.notesRu || []).length ? `<ul class="factors">${t.notesRu.map((n) => `<li>${esc(n)}</li>`).join('')}</ul>` : '');
const source = (f) => (f.noteRu ? `<p class="note">Место: ${esc(f.noteRu)}.${f.relRu ? ' ' + esc(f.relRu[0].toUpperCase() + f.relRu.slice(1)) + '.' : ''}${f.sourceRu ? ` Источник: ${esc(f.sourceRu)}${f.locus ? ', ' + esc(f.locus) : ''}.` : ''}</p>` : '');
const placeName = (id) => S.names[id] || id;

export const FIELD_WINDOWS = {
  async field(e) {
    const cs = await menuQuery('county_sheet', { id: e.county }), f = cs && cs.field, t = f && (f.tiles || []).find((x) => x.col === Number(e.col));
    if (!t) return win('Поле края', placeName(e.county), { html: errorNote('о поле края'), actions: close('Закрыть', true) });
    const b = t.building, all = (f.options || []).filter((o) => o.col === t.col);
    if (!b && all.length) return orderWindow(e, f, t, all);
    const mine = f.underWay && f.underWay.col === t.col ? f.underWay : null;
    const more = notes(t) + (t.fromRu && t.work ? `<p class="note">${esc(t.fromRu)}.</p>` : '') + source(f);
    const html = pic(t, t.work || b, { plan: !t.work && !!b, cls: 'fld__pic--wide' })
      + `<p class="fldq"><b>${esc(defRu(t))}</b></p>${b ? `<p class="fldq">${mine ? runLine(mine) : `${esc(b.nameRu)}: ещё ${num(b.monthsLeft)} мес.${b.fromRu ? ' (' + esc(b.fromRu) + ')' : ''}`}</p>` : ''}` + (more ? moreHtml(more) : '');
    return win(`${placeName(e.county)} · ${t.colRu}`, t.nameRu + (t.work ? ' · ' + t.work.nameRu : ''), { html,
      actions: (mine ? btn(`Остановить, вернём ${goldRu(mine.refund)}`, 'field-stop', { county: e.county, name: mine.nameRu, refund: num(mine.refund), paid: num(mine.paid) }, 'danger') : '') + close('Закрыть', !mine) });
  },
};
// Подтверждение (24 §4.1: «Ров через дорогу · 20 зол. · 3 месяца · Шанс отбиться: 43 → 49»): до касания — цена, срок и шанс, остальное — «Подробнее»
async function orderWindow(e, f, t, all) {
  const o = all.find((x) => x.work === e.work) || all.find((x) => x.ok) || all[0];
  const q = await menuForecast('field_work_quote', { county: e.county, work: o.work, col: t.col });
  if (q.error) return win('Малая работа', o.nameRu, { html: errorNote('о работе'), actions: close('Закрыть', true) });
  const cell = (q.tiles || []).find((x) => x.col === t.col), a = cell && cell.before, z = cell && cell.after, c = q.chance;
  const two = z ? `<div class="fldq__two">${[[a, 'Сейчас'], [z, 'Станет']].map(([x, ru]) => `<figure>${pic(x, x.work)}<figcaption><small>${ru}</small><b>${esc(defRu(x))}</b></figcaption></figure>`).join('<i aria-hidden="true">→</i>')}</div>` : '';
  const pick = all.length > 1 ? `<div class="chips fldq__pick" role="group" aria-label="Какая работа">${all.map((x) => `<button type="button" class="chip${x.work === o.work ? ' is-on' : ''}" aria-pressed="${x.work === o.work}" data-act="field-tile" data-county="${esc(e.county)}" data-col="${t.col}" data-work="${esc(x.work)}">${esc(word1(x.nameRu))}</button>`).join('')}</div>` : '';
  const more = (z ? notes(z) : `<p class="note">${esc(q.effectRu || '')}</p>`) + (c ? `<p class="note">Шанс — из 100, если соберём дома ${num(c.homeMen)} человек.</p>` : '')
    + `<p class="note">В казне ${num(q.gold)}, останется ${num(q.goldAfter)}. Плата сразу, работы — с 1-го числа.</p>` + source(f);
  return win(`${q.countyRu} · ${q.colRu}`, q.nameRu, {
    html: pick + two + `<p class="fldq"><b>${goldRu(q.cost)}</b> · <b>${monthsRu(q.months)}</b>, до ${esc(readyRu(q))}</p>${c ? `<p class="fldq fldq--chance">${chanceRu(c)}<br><small>${esc(c.vsRu)}</small></p>` : ''}${moreHtml(more)}${q.ok ? '' : `<p class="note bad">${esc(q.whyNotRu || 'Сейчас нельзя')}</p>`}`,
    actions: btn('Строить', 'field-go', { county: q.county, work: q.work, col: q.col, name: q.nameRu, place: q.countyRu, ready: readyRu(q) }, 'primary', '', !q.ok) + close('Отмена', false, false) });
}

export const FIELD_ACT = {
  async 'field-tile'(d) { await openWindow({ kind: 'field', county: d.county, col: Number(d.col), work: d.work || null }); },
  async 'field-go'(d) {
    const ok = await submit({ kind: 'field_work', county: d.county, work: d.work, col: Number(d.col) }, `Заказано: ${d.name}, ${d.place}`, { needsTime: 'Время стоит: работы пойдут вместе с часами.' });
    if (ok) sfx('coin');
    closeWindow();
    if (S.sheet) await refreshSheet();
  },
  async 'field-stop'(d) {
    if (!(await confirm2(`Остановить «${d.name}»? Вернётся ${d.refund} зол. из ${d.paid}. Сделанное пропадёт.`, 'Остановить'))) return;
    await submit({ kind: 'field_work', county: d.county, cancel: true }, `${d.name}: работа остановлена, вернулось ${d.refund} зол.`);
    closeWindow();
    if (S.sheet) await refreshSheet();
  },
};
