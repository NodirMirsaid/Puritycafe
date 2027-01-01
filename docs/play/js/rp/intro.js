// Первая минута (18 §13.1): «Ваш правитель» — портрет, три нрава с глубиной, строка «интерпретация по источникам»,
// затем S23 — выбор Зарока (команда 49). Тот же S23 открывается после «Кто вы теперь» (S22) и с листа правителя.
// Темп (24 §3.2, вид экрана rp_window): нрав — имя, глубина и основание, описание — по касанию; у Зарока до касания
// видны название, число вех и награда, «зачем» и сами вехи раскрывает выбранная грамота.
import { h, mk, icon, portrait, traitMedal, pips, pushLayer, years, popover } from './core.js';
import { traitTip } from './sheet.js';
import { moreNode } from '../lead.js';

function traitCard(t) {
  const card = h('button', { class: `rp-tcard rp-tcard--${t.aura || 'none'}`, type: 'button', 'aria-label': `${t.depthRu}: ${t.descRu}` },
    traitMedal(t, { size: 46 }),
    h('b', { class: 'rp-tcard__name' }, t.depthRu || t.name),
    h('span', { class: 'rp-tcard__depth' }, pips(t.depth || 1), ' ', (t.depthWordRu || '').toLowerCase()),
    h('span', { class: 'rp-tcard__desc' }, t.descRu || ''),
    h('span', { class: `rp-tcard__basis rp-tcard__basis--${t.basis}` }, t.basis === 'source' ? 'по источнику' : t.basis === 'inference' ? 'по делам' : t.basis === 'game' ? 'нрав игры' : 'задан игрой'));
  card.addEventListener('click', () => traitTip(t, card));
  return card;
}
export { traitCard };

/** «Ваш правитель»: открывается при старте новой партии; «Дальше» ведёт к Зароку. */
export async function openIntro(rp, { onDone } = {}) {
  const c = await rp.api.query('rp.character', {});
  if (!c || c.error) return null;
  const p = c.person;
  let close;
  const page = h('article', { class: 'rp-page rp-intro mk-binding', 'data-screen': 'S23-start', 'aria-label': 'Ваш правитель' },
    h('div', { class: 'rp-intro__scroll' },
      // время года — по дате партии (HUD), а не постоянное: партия начинается 1 января
      h('p', { class: 'rp-intro__kicker' }, ['Уэссекс', ((document.getElementById('hud-season') || {}).textContent || '').split(' · ')[0], '867'].filter(Boolean).join(' · ').replace(/ · 867$/, ' 867')),
      h('h1', { class: 'rp-intro__title mk-gilt' }, 'Ваш правитель'),
      h('div', { class: 'rp-intro__hero' },
        h('div', { class: 'rp-intro__frame' }, portrait(p, { size: 'xl' })),
        mk.ribbon(p.name),
        h('p', { class: 'rp-intro__rank' }, p.rankRu, ' · ', years(p.age))),
      h('p', { class: 'rp-intro__lead' }, 'Вы — не трон, а человек. Коснитесь нрава — что он значит.'),
      h('div', { class: 'rp-tcards rp-tcards--brief' }, (c.traits || []).map(traitCard)),
      h('div', { class: 'rp-intro__interp' }, mk.manicule(), h('p', {}, c.interpretationRu || 'Нравы — интерпретация составителей'),
        h('button', { class: 'rp-link', type: 'button', onclick: (e) => {
          popover(e.currentTarget, h('div', { class: 'rp-tip' }, h('b', { class: 'rp-tip__name' }, 'Почему такой нрав'),
            h('p', { class: 'rp-tip__desc' }, c.traitBasisRu || ''), h('p', { class: 'rp-tip__basis' }, 'Тап по нраву — источник и основание.')), { wide: true });
        } }, 'Почему так'))),
    h('footer', { class: 'rp-intro__foot' },
      h('button', { class: 'mk-btn mk-btn--primary mk-btn--block', type: 'button', onclick: () => { close(); rp.openVow({ fresh: true, onDone }); } }, 'Выбрать Зарок')));
  close = pushLayer(page, { kind: 'screen', name: 'intro', scrim: false });
  return page;
}

/** S23 — Зарок: три цели жизни, у исторической — печать «Летопись». */
export async function openVow(rp, { fresh = false, readonly = false, character, onDone, kicker } = {}) {
  const api = rp.api;
  const c = character || await api.query('rp.character', {});
  if (readonly && c.vow) return openVowView(rp, c);
  const q = await api.query('rp.vow_offer', {});
  if (!q || q.error) { rp.toast('Зарок недоступен', 'bad'); return null; }
  let sel = null, close;
  const confirm = h('button', { class: 'mk-btn mk-btn--primary mk-btn--block', type: 'button', disabled: true }, 'Поклясться');
  const cards = q.offers.map((v) => {
    const card = h('button', { class: `rp-vow${v.chronicle ? ' is-chronicle' : ''}`, type: 'button', 'aria-pressed': 'false' },
      h('span', { class: 'rp-vow__top' },
        v.chronicle ? h('span', { class: 'mk-chronicle-seal rp-vow__seal', 'aria-label': 'Печать Летописи' }, icon('seal'), h('b', { 'aria-hidden': 'true' }, 'Л')) : h('span', { class: 'rp-vow__num' }, ''),
        h('span', { class: 'rp-vow__titles' }, h('b', { class: 'rp-vow__name' }, v.nameRu),
          h('span', { class: 'rp-vow__meta' }, `${v.milestones.length} ${v.milestones.length < 5 ? 'вехи' : 'вех'}`, v.traitRu ? ' · по нраву: ' + v.traitRu : ''))),
      h('span', { class: 'rp-vow__why' }, v.whyRu),
      h('ol', { class: 'rp-vow__steps' }, v.milestones.map((m) => h('li', {}, m))),
      h('span', { class: 'rp-vow__reward' }, icon('prestige', 'mk-i--16'), v.rewardRu));
    card.addEventListener('click', () => {
      sel = v.id;
      for (const x of page.querySelectorAll('.rp-vow')) { x.classList.toggle('is-on', x === card); x.setAttribute('aria-pressed', x === card ? 'true' : 'false'); }
      confirm.disabled = false;
      confirm.textContent = 'Поклясться: «' + v.nameRu + '»';
    });
    return card;
  });
  confirm.addEventListener('click', async () => {
    if (!sel) return;
    const r = await api.submit({ kind: 'choose_vow', vow: sel });
    if (r.status === 'rejected') { rp.toast(r.reason || 'Нельзя', 'bad'); return; }
    close();
    rp.toast('Зарок дан. Он — в Летописи и на вашем листе', 'good');
    if (onDone) onDone(sel);
  });
  const page = h('article', { class: 'rp-page rp-vowpage mk-vellum', 'data-screen': 'S23', 'aria-label': 'Зарок' },
    h('header', { class: 'rp-vowpage__head' },
      h('p', { class: 'rp-vowpage__kicker' }, kicker || (c.person ? c.person.name + ' · Зарок' : 'Зарок')),
      h('h2', { class: 'rp-vowpage__title' }, 'Кем остаться в Летописи'),
      mk.rule('knot'),
      h('p', { class: 'rp-vowpage__lead' }, 'Одна цель на всю жизнь. Коснитесь грамоты — её вехи.')),
    h('div', { class: 'rp-vows rp-vows--brief' }, cards),
    // Здесь игрок впервые встречает эти слова — короткое пояснение до первой Вести (CX-08)
    moreNode([h('p', { class: 'rp-vowpage__note' }, 'Вехи видны на листе правителя, исполненный Зарок впишут в Летопись рода.'),
      h('p', { class: 'rp-vowpage__note' }, icon('info', 'mk-i--16'), q.abandonRu || 'Отказ потом: свеча прогорит, Цельность потускнеет'),
      h('p', { class: 'rp-vowpage__note' }, h('span', {}, h('b', {}, 'Свеча'), ' — совесть правителя: прогорает от поступков против нрава. ', h('b', {}, 'Цельность'), ' — верность себе: растёт от поступков по нраву, тускнеет от брошенного Зарока. ', h('b', {}, 'Витан'), ' — совет знати и епископов при короле.'))], { label: 'Подробнее: отказ, свеча, Цельность' }),
    h('footer', { class: 'rp-vowpage__foot' }, confirm,
      fresh ? null : h('button', { class: 'rp-link rp-vowpage__later', type: 'button', onclick: () => close() }, 'Решить позже')));
  close = pushLayer(page, { kind: 'screen', name: 'vow', scrim: false });
  return page;
}

function openVowView(rp, c) {
  const v = c.vow;
  let close;
  const page = h('article', { class: 'rp-page rp-vowpage mk-vellum', 'data-screen': 'S23-view' },
    h('header', { class: 'rp-vowpage__head' },
      h('p', { class: 'rp-vowpage__kicker' }, c.person.name + ' · Зарок'),
      h('h2', { class: 'rp-vowpage__title' }, v.nameRu), mk.rule('knot')),
    h('ol', { class: 'rp-milestones' }, v.milestones.map((m) => h('li', { class: m.done ? 'is-done' : '' }, h('span', { class: 'rp-milestones__mark' }), h('span', {}, m.textRu)))),
    h('footer', { class: 'rp-vowpage__foot' },
      h('button', { class: 'mk-btn mk-btn--secondary mk-btn--block', type: 'button', onclick: () => close() }, 'Закрыть'),
      h('button', { class: 'rp-link rp-vowpage__later', type: 'button', onclick: async () => {
        const r = await rp.api.submit({ kind: 'abandon_vow' });
        if (r.status === 'rejected') rp.toast(r.reason, 'bad'); else { rp.toast('Зарок оставлен. Свеча прогорела, Цельность потускнела', 'bad'); close(); }
      } }, 'Отказаться от Зарока')));
  close = pushLayer(page, { kind: 'screen', name: 'vow-view', scrim: false });
  return page;
}
