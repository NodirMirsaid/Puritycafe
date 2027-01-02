// S13R — Весть как окно разговора (18 §15.2, §11.3): гравюра, портреты участников, реплика, текст с буквицей,
// варианты-грамоты с печатями нрава («в нраве» / «против нрава»), голосом правителя, ценой для свечи и тем, кто запомнит.
// После выбора — ответная реплика, «кто запомнит», «как было / иначе, чем было», строка Летописи.
// Темп (24 §3.2): до касания видны заголовок, первая строка (до 20 слов), ответы с печатью нрава словом и ценой золотом;
// остаток текста, реплика, источник, пояснение свечи и нрава, голоса нрава и «кто запомнит» — под «Подробнее ▾»
// (и по долгому нажатию на ответе, как прежде). Ничего не убрано.
import { h, mk, icon, portrait, opinionBadge, markSeal, candleMeter, candlePos, pushLayer, signed, popover } from './core.js';
import { openOpinion } from './sheet.js';
import { splitLead, moreNode } from '../lead.js';

const ROMAN = ['I', 'II', 'III', 'IV'];

function consequences(o) {
  const row = h('span', { class: 'rp-opt__cons' });
  for (const b of o.badges || []) row.append(h('span', { class: b.good ? 'mk-good' : 'mk-bad' }, icon(b.icon || 'seal', 'mk-i--16'), b.textRu));
  for (const r of o.remembers || []) row.append(h('span', { class: `rp-opt__mem ${r.valence > 0 ? 'mk-good' : 'mk-bad'}` }, portrait(r.person, { size: 'xs', round: true, cls: 'rp-portrait--tiny' }),
    `${r.person.name} запомнит`));
  return row;
}

function candleCost(o, candle) {
  if (!o.candle) return null;
  const from = candlePos(o.candle.from, o.candle.burnFrom), to = candlePos(o.candle.to, o.candle.burnTo);
  const worse = to > from;
  // «свеча» — совесть правителя; слово-метафора плюс простое пояснение (UAT CX-08)
  const word = !worse ? (to < from ? 'свече легче: совести спокойнее' : 'свеча не дрогнет: совесть спокойна') : (o.candle.to > o.candle.from ? 'свеча прогорит до нового яруса: тяжело ранит совесть' : 'свеча прогорит: ранит совесть');
  return h('span', { class: `rp-opt__candle ${worse ? 'is-worse' : 'is-better'}` }, icon('candle-discord', 'mk-i--16'), word);
}

function optionEl(o, i, onChoose) {
  const marks = o.marks || [];
  const main = marks.find((m) => m.mode === 'against') || marks[0];
  const seal = main ? markSeal(main, { size: 46 }) : mk.seal(ROMAN[i] || String(i + 1), { color: 'brown' });
  const idx = o.index ?? i;
  // золото — единственная цена, что видна сразу: её платят из казны сейчас; прочее — в подробностях
  const gold = (o.badges || []).filter((b) => /золот|зол\./i.test(b.textRu || ''));
  const rest = (o.badges || []).filter((b) => !gold.includes(b));
  const btn = h('button', { class: `rp-opt${main ? (main.mode === 'in' ? ' is-in' : ' is-against') : ' is-plain'}`, type: 'button', 'data-index': idx },
    h('span', { class: 'rp-opt__seal' }, seal),
    h('span', { class: 'rp-opt__body' },
      h('span', { class: 'rp-opt__label' }, o.labelRu),
      marks.length || gold.length ? h('span', { class: 'rp-opt__tags' },
        // две черты нрава, что сходятся в одном, дают одну метку, а не «в нраве · в нраве»
        ...[...new Map(marks.map((m) => [m.mode === 'in' ? 'в нраве' : m.cracks > 1 ? 'против нрава ×2' : 'против нрава', m])).entries()]
          .map(([word, m]) => h('span', { class: `rp-opt__vk rp-opt__tag ${m.mode === 'in' ? 'is-in' : 'is-against'}` }, word)),
        ...gold.map((b) => h('span', { class: `rp-opt__price ${b.good ? 'mk-good' : 'mk-bad'}` }, icon('gold', 'mk-i--16'), b.textRu))) : null,
      h('span', { class: 'rp-opt__more' },
        o.onlyTraitRu ? h('span', { class: 'rp-opt__only' }, o.onlyTraitRu) : null,
        ...marks.map((m) => h('span', { class: `rp-opt__voice ${m.mode === 'in' ? 'is-in' : 'is-against'}` }, m.innerRu)),
        !marks.length ? h('span', { class: 'rp-opt__hint' }, o.hintRu || 'нрав молчит') : null,
        h('span', { class: 'rp-opt__row' }, candleCost(o), consequences({ ...o, badges: rest })))));
  btn.addEventListener('pointerdown', () => { btn._t = setTimeout(() => { btn._long = true; previewPop(o, btn); }, 450); });
  btn.addEventListener('pointerup', () => clearTimeout(btn._t));
  btn.addEventListener('pointerleave', () => clearTimeout(btn._t));
  btn.addEventListener('click', (e) => { if (btn._long) { btn._long = false; e.preventDefault(); return; } onChoose(o, idx, btn); });
  return btn;
}

function previewPop(o, anchor) {
  const c = o.candle;
  popover(anchor, h('div', { class: 'rp-tip' }, h('b', { class: 'rp-tip__name' }, o.labelRu),
    c ? h('div', {}, h('p', { class: 'rp-tip__sub' }, 'Свеча души после выбора'),
      candleMeter({ level: c.to, burnPermille: c.burnTo, labelRu: '' }, { preview: { at: candlePos(c.to, c.burnTo), worse: candlePos(c.to, c.burnTo) > candlePos(c.from, c.burnFrom) } })) : null,
    (o.remembers || []).length ? h('ul', { class: 'rp-tip__marks' }, o.remembers.map((r) => h('li', { class: r.valence > 0 ? 'is-halo' : 'is-shadow' }, `${r.person.name} запомнит ${r.classRu || ''}: «${r.textRu}»`))) : null,
    ...(o.marks || []).map((m) => h('p', { class: 'rp-tip__desc' }, h('b', {}, m.mode === 'in' ? 'В нраве: ' : 'Против нрава: '), m.innerRu)),
    (o.badges || []).length ? h('p', { class: 'rp-tip__desc' }, o.badges.map((b) => b.textRu).join(' · ')) : null,
    o.onlyTraitRu ? h('p', { class: 'rp-tip__desc' }, o.onlyTraitRu) : null,
    o.hintRu ? h('p', { class: 'rp-tip__desc' }, o.hintRu) : null), { wide: true });
}

// Реплики персонажей в Вестях придуманы игрой, а не взяты из хроник: тихая пометка, а не ярлык (UAT CX-11).
const REPLY_KIND = 'слова придуманы для игры';
// Служебные пометки составителей («[проверить]», «[ИГРА]») игроку не показываются (UAT CX-11).
const cleanSource = (src) => String(src || '').replace(/\s*\[[^\]]*\]/g, '').trim();
const answersRu = (n) => (n === 1 ? 'один ответ' : n >= 2 && n <= 4 ? ['', '', 'два', 'три', 'четыре'][n] + ' ответа' : n + ' ответов');

// Что значат свеча, нрав, Цельность и печати на вариантах (UAT CX-08). С первой же Вести свёрнуто (24 §3.2): раскрытое
// пояснение стоило первой Вести 96 слов до первого ответа. Лежит под «Подробнее», кнопка та же.
function explainer() {
  const seen = true;
  const body = h('div', { class: 'rp-explain__body', hidden: seen },
    h('p', {}, h('b', {}, 'Нрав'), ' — характер правителя (Ревностный, Честный, Гневливый…). Он виден на печатях вариантов.'),
    h('p', {}, h('b', {}, 'В нраве'), ' — поступок по характеру: совесть спокойна. ', h('b', {}, 'Против нрава'), ' — поступок через силу: совесть ранена (×2 — ранена вдвойне).'),
    h('p', {}, h('b', {}, 'Свеча'), ' — совесть правителя. Против нрава она прогорает; когда прогорит до конца яруса, приходит Надрыв: правитель срывается и обретает дурную привычку.'),
    h('p', {}, h('b', {}, 'Цельность'), ' — верность себе: растёт от поступков по нраву, тускнеет от поступков против нрава и от брошенного Зарока.'),
    h('p', {}, h('b', {}, '«… запомнит»'), ' — этот человек не забудет вашего решения: оно изменит его отношение к вам.'),
    h('p', {}, 'Долгое нажатие на варианте — подробности: свеча после выбора и кто что запомнит.'));
  const btn = h('button', { class: 'rp-explain__btn', type: 'button', 'aria-expanded': String(!seen) }, icon('info', 'mk-i--16'), 'Что значат свеча, нрав и печати?');
  btn.addEventListener('click', () => { body.hidden = !body.hidden; btn.setAttribute('aria-expanded', String(!body.hidden)); });
  return h('div', { class: 'rp-explain rp-event__help' }, btn, body);
}

function watchCue(page, opts, cue) {
  const all = opts.querySelectorAll('.rp-opt'), first = all[0], last = all[all.length - 1];
  if (!first || typeof IntersectionObserver === 'undefined') return;
  // первый ответ не виден — «↓ N ответа ниже»; первый виден, а последний ещё нет — «↓ ещё ответы ниже»; все видны — подсказки нет
  const text = cue.textContent, seen = new Map();
  const io = new IntersectionObserver((ents) => {
    for (const en of ents) seen.set(en.target, en.isIntersecting);
    const done = page.classList.contains('is-decided') || seen.get(last);
    cue.hidden = !!done;
    cue.textContent = seen.get(first) && first !== last ? '↓ ещё ответы ниже' : text;
  }, { root: page, threshold: 0.6 });
  io.observe(first); if (last !== first) io.observe(last);
}

/** Открыть Весть по номеру экземпляра; onDone — после «Дальше». */
export async function openEvent(rp, instance, { onDone } = {}) {
  const api = rp.api;
  const e = await api.query('rp.event', { instance });
  if (!e || e.error) { rp.toast('Весть недоступна', 'bad'); return null; }
  const me = await api.query('rp.character', {});
  const actor = (e.actors || [])[0];
  let close;
  const opts = h('div', { class: 'rp-opts', role: 'group', 'aria-label': 'Решение' });
  const after = h('div', { class: 'rp-after', hidden: true });

  const cast = actor ? h('div', { class: 'rp-cast' },
    h('div', { class: 'rp-cast__who is-you' }, portrait(me.person, { size: 's', label: me.person.name + ' — вы', onTap: () => rp.openCharacter('') })),
    h('div', { class: 'rp-cast__gap', 'aria-hidden': 'true' }),
    h('div', { class: 'rp-cast__who' }, portrait(actor.person, { size: 's', facing: 'left', onTap: () => rp.openCharacter(actor.person.id) }),
      h('b', {}, actor.person.name), h('small', {}, actor.labelRu || actor.person.rankRu || ''))) : null;

  const choose = async (o, i, btn) => {
    if (e.chosen != null || e.choosing) return;
    // сразу видно, что выбор принят: ответ подсвечен, остальные заперты, пока летопись пишет
    e.choosing = true;
    const all = [...opts.querySelectorAll('.rp-opt')];
    const mine = all.find((b) => Number(b.dataset.index) === i);
    for (const b of all) b.disabled = true;
    if (mine) { mine.classList.add('is-pending'); mine.setAttribute('aria-busy', 'true'); }
    const undo = () => { e.choosing = false; for (const b of all) b.disabled = false; if (mine) { mine.classList.remove('is-pending'); mine.removeAttribute('aria-busy'); } };
    let r;
    try { r = await api.submit({ kind: 'choose_event_option', instance: e.instance, option: i }); } catch (err) { undo(); rp.toast('Летопись не ответила — попробуйте ещё раз', 'bad'); return; }
    if (r.status === 'rejected') { undo(); rp.toast(r.reason || 'Нельзя', 'bad'); return; }
    e.choosing = false; if (mine) { mine.classList.remove('is-pending'); mine.removeAttribute('aria-busy'); }
    e.chosen = i;
    const q = await api.query('rp.event', { instance: e.instance });
    showAfter(o, i, q.outcome || null);
  };

  function showAfter(o, i, out) {
    for (const b of opts.querySelectorAll('.rp-opt')) {
      b.disabled = true;
      b.classList.toggle('is-chosen', Number(b.dataset.index) === i);
      b.classList.toggle('is-faded', Number(b.dataset.index) !== i);
    }
    page.classList.add('is-decided');
    const chosen = opts.querySelector('.is-chosen');
    if (chosen) chosen.append(h('span', { class: 'rp-opt__stamp', 'aria-hidden': 'true' }, 'Решено'));
    after.hidden = false;
    const hist = out && out.asHistory != null ? splitLead(out.historyRu.replace(/^(Как было|Иначе, чем было):\s*/, ''), 20) : null;
    const more = moreNode([
      out && out.replyRu && actor ? h('div', { class: 'rp-after__reply' }, portrait(actor.person, { size: 'xs', round: true }),
        h('p', {}, h('b', {}, actor.person.name + ': '), '«' + out.replyRu + '»', h('small', { class: 'rp-reply__kind' }, ' ' + REPLY_KIND))) : null,
      ...(o.remembers || []).filter((m) => m.textRu).map((m) => h('p', { class: 'rp-after__q' }, h('b', {}, m.person.name + ': '), h('q', {}, m.textRu))),
      hist && hist.rest ? h('p', { class: 'rp-after__rest' }, hist.rest) : null,
      out && out.annalsRu ? h('div', { class: 'rp-after__annals' }, h('span', { class: 'rp-after__k' }, 'В Летопись рода'),
        mk.illum('В этот год ' + out.annalsRu, { style: 'wessex', lines: 2, animate: false })) : null,
    ], { cls: 'rp-after__more' });
    after.replaceChildren(...[
      ...(o.remembers || []).map((m) => h('div', { class: `rp-after__mem ${m.valence > 0 ? 'is-good' : 'is-bad'}` },
        icon('target-character', 'mk-i--16'),
        h('p', {}, h('b', {}, `${m.person.name} запомнит это`), h('span', {}, ` ${m.classRu || ''} · ${signed(m.valence)}`)))),
      (o.marks || []).length ? h('div', { class: 'rp-after__marks' }, o.marks.map((m) => h('span', { class: m.mode === 'in' ? 'mk-good' : 'mk-bad' },
        markSeal(m, { size: 22 }), m.mode === 'in' ? `${m.traitRu}: свече легче` : `${m.traitRu}: свеча прогорела`))) : null,
      hist ? h('div', { class: `rp-after__hist ${out.asHistory ? 'is-as' : 'is-else'}` },
        h('span', { class: 'rp-margin' }, out.asHistory ? 'как было' : 'иначе, чем было'), h('p', {}, hist.lead)) : null,
      more,
      h('button', { class: 'mk-btn mk-btn--primary mk-btn--block', type: 'button', onclick: () => { close(); if (onDone) onDone(i); } }, 'Дальше')].filter(Boolean));
    mk.illuminate(after);
    after.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }

  (e.options || []).forEach((o, i) => opts.append(optionEl(o, i, choose)));
  const nOpts = (e.options || []).length;
  // UAT CX-12: варианты ниже текста — внизу окна кнопка-подсказка «↓ N ответа», пока они не видны
  const cue = h('button', { class: 'rp-event__cue', type: 'button', hidden: true, onclick: () => opts.scrollIntoView({ behavior: 'smooth', block: 'start' }) },
    '↓ ' + answersRu(nOpts) + ' ниже');
  const plate = e.plate ? { id: e.plate, alt: e.plateAltRu } : rp.plateFor ? rp.plateFor(e.titleRu, e.textRu) : null;
  // первая строка — целые предложения с начала, пока слов не больше 20; остаток и всё пояснительное — под «Подробнее»
  const { lead, rest } = splitLead(e.textRu, 17); // первое предложение — всегда; следующие — пока строка не длиннее 17 слов
  const kick = String(e.kickerRu || '').split(' · ');
  const sources = e.historical && e.sources && e.sources.length ? e.sources.map(cleanSource).filter(Boolean).join('; ') : '';
  const details = moreNode([
    rest ? h('p', { class: 'rp-event__rest' }, rest) : null,
    e.replyRu && actor ? h('p', { class: 'rp-event__said' }, h('b', {}, actor.person.name + ': '), '«' + e.replyRu + '»', h('small', { class: 'rp-reply__kind' }, ' ' + REPLY_KIND)) : null,
    actor ? h('p', { class: 'rp-event__rel' }, 'Как ' + actor.person.name + ' относится к вам: ', opinionBadge(actor.opinion, { onTap: (el) => openOpinion(api, actor.person.id, me.person.id, el) })) : null,
    sources ? h('p', { class: 'rp-event__note' },
      h('span', { class: 'mk-chronicle-seal', 'aria-label': 'Печать Летописи' }, icon('seal'), h('b', { 'aria-hidden': 'true' }, 'Л')),
      h('span', {}, 'Историческая Весть. ' + sources)) : null,
    kick.length > 1 ? h('p', { class: 'rp-event__when' }, kick.slice(1).join(' · ')) : null,
    explainer(),
  ], { cls: 'rp-event__more' });
  const page = h('article', { class: `rp-event mk-vellum mk-frame mk-frame--r2-wessex${e.historical ? ' is-historical' : ''}`, 'data-screen': 'S13R', 'data-more-host': '', 'aria-label': 'Весть. ' + e.titleRu },
    plate ? mk.plate(plate.id, { alt: plate.alt || e.titleRu, cls: 'rp-event__plate' }) : null,
    h('header', { class: 'rp-event__head' },
      h('span', { class: 'rp-event__kicker' }, e.historical ? h('span', { class: 'mk-chronicle-seal rp-event__hseal', 'aria-hidden': 'true' }, icon('seal'), h('b', {}, 'Л')) : null, e.historical ? 'Историческая Весть' : kick[0] || ''),
      h('h2', { class: 'rp-event__title' }, e.titleRu), mk.rule('knot')),
    cast,
    mk.illum(lead, { style: 'wessex', year: e.year || 867, lines: 3, cls: 'rp-event__text rp-lead' }),
    details,
    opts,
    (e.hidden || []).length ? h('p', { class: 'rp-event__hidden' }, icon('info', 'mk-i--16'), e.hidden.map((x) => x.countRu).join(' · ')) : null,
    after,
    cue);
  close = pushLayer(h('div', { class: 'rp-event-wrap' }, page), { kind: 'window', name: 'event' });
  mk.illuminate(page);
  watchCue(page, opts, cue);
  if (e.chosen != null) showAfter((e.options || []).find((o, k) => (o.index ?? k) === e.chosen) || {}, e.chosen, e.outcome);
  return page;
}
