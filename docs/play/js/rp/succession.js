// S22 — «Теперь вы — …» (18 §15.6, §9.5): новый правитель — другой человек со своими нравами, памятью о предшественнике,
// близкими и тем, что о нём думает двор. «Далее» — S23, его собственный Зарок.
// Темп (24 §3.2, вид экрана rp_window): до касания — кто вы теперь, Цельность и свеча, три нрава по имени (описание —
// по касанию нрава). Память, близкие, мнение двора и строка об интерпретации — под «Подробнее».
import { h, mk, icon, portrait, candleMeter, stone, pushLayer, years, signed } from './core.js';
import { traitCard } from './intro.js';
import { moreNode } from '../lead.js';

export async function openWhoNow(rp, { onDone } = {}) {
  const q = await rp.api.query('rp.who_now', {});
  if (!q || q.error) return null;
  const p = q.person, pre = q.predecessor;
  let close;
  const court = q.court || {};
  const tot = (court.devoted || 0) + (court.neutral || 0) + (court.hostile || 0) || 1;
  const page = h('article', { class: 'rp-page rp-whonow mk-binding', 'data-screen': 'S22', 'aria-label': 'Теперь вы — ' + p.name },
    h('div', { class: 'rp-intro__scroll' },
      h('div', { class: 'rp-whonow__pass' },
        pre ? h('div', { class: 'rp-whonow__pre' }, portrait(pre, { size: 's', round: true }), h('small', {}, pre.name, h('br'), '† ', q.dateRu || '')) : null,
        h('span', { class: 'rp-whonow__arrow', 'aria-hidden': 'true' })),
      h('p', { class: 'rp-intro__kicker' }, 'Смена роли · правление ' + (q.reign || 2)),
      h('h1', { class: 'rp-intro__title mk-gilt' }, 'Теперь вы — ' + p.name),
      h('div', { class: 'rp-whonow__hero' },
        h('div', { class: 'rp-intro__frame' }, portrait(p, { size: 'l', emotion: 'grief' })),
        h('div', { class: 'rp-whonow__facts' },
          h('p', {}, h('b', {}, p.rankRu), h('br'), years(p.age)),
          q.integrity ? h('p', { class: 'rp-hero__line' }, stone(q.integrity, { size: 20 }), 'Цельность: ', h('b', {}, q.integrity.labelRu)) : null,
          q.candle ? h('div', {}, h('span', { class: 'rp-hero__lbl' }, 'Свеча: ', h('b', {}, q.candle.labelRu)), candleMeter(q.candle, { compact: true })) : null,
          (q.extra || []).length ? h('div', { class: 'rp-extra' }, q.extra.map((x) => h('span', { class: `rp-chip${x.id === 'tr.hidden_ailment' ? ' is-ill' : ''}`, title: x.noteRu }, x.nameRu))) : null)),
      h('p', { class: 'rp-intro__lead' }, 'Вы — другой человек: что ' + (q.predecessorKinRu || 'предшественнику') + ' легко, вам может стоить души.'),
      h('div', { class: 'rp-tcards rp-tcards--brief' }, (q.traits || []).map(traitCard)),
      moreNode([
      h('div', { class: 'rp-intro__interp' }, mk.manicule(), h('p', {}, q.interpretationRu || '')),
      (q.remember || []).length || q.lastWordsRu ? h('section', { class: 'rp-whonow__sec' }, h('h3', { class: 'mk-rubric' }, 'Что вы помните'),
        h('ul', { class: 'rp-remember' }, (q.remember || []).map((m) => h('li', {}, h('span', { class: 'rp-remember__y' }, m.dateRu), h('span', {}, m.textRu),
          m.valence ? h('b', { class: m.valence > 0 ? 'mk-good' : 'mk-bad' }, signed(m.valence)) : null))),
        q.lastWordsRu ? h('p', { class: 'rp-whonow__last' }, h('span', {}, (pre ? pre.name : 'Предшественник') + ' перед смертью: '), h('q', {}, q.lastWordsRu), h('small', {}, ' игровая реплика')) : null) : null,
      (q.near || []).length ? h('section', { class: 'rp-whonow__sec' }, h('h3', { class: 'mk-rubric' }, 'Кто рядом'),
        h('div', { class: 'rp-near' }, q.near.map((n) => h('button', { class: 'rp-near__p', type: 'button', onclick: () => rp.openCharacter(n.person.id) },
          portrait(n.person, { size: 's', round: true }), h('b', {}, n.person.name), h('small', {}, n.labelRu))))) : null,
      h('section', { class: 'rp-whonow__sec' }, h('h3', { class: 'mk-rubric' }, 'Что о вас думают'),
        h('div', { class: 'rp-courtbar', role: 'img', 'aria-label': `Преданы ${court.devoted}, ровно ${court.neutral}, недруги ${court.hostile}` },
          h('span', { class: 'is-dev', style: `flex:${court.devoted}` }), h('span', { class: 'is-neu', style: `flex:${court.neutral}` }), h('span', { class: 'is-hos', style: `flex:${court.hostile}` })),
        h('div', { class: 'rp-courtnums' }, h('span', { class: 'mk-good' }, h('b', {}, court.devoted), ' преданы'), h('span', {}, h('b', {}, court.neutral), ' ровно'),
          h('span', { class: 'mk-bad' }, h('b', {}, court.hostile), ' недруги')),
        court.memoryRu ? h('p', { class: 'rp-whonow__mem' }, icon('target-character', 'mk-i--16'), `«${court.memoryRu}» — у ${court.memoryCount} человек двора`) : null,
        court.shadowRu ? h('p', { class: 'rp-whonow__mem is-bad' }, icon('target-character', 'mk-i--16'), `«${court.shadowRu}» — у ${court.shadowCount}`) : null,
        q.inherited && q.inherited.memories ? h('small', { class: 'rp-whonow__inh' }, `Двор помнит ${pre ? pre.name : 'прежнего правителя'}: ${q.inherited.memories} ${q.inherited.memories % 10 === 1 && q.inherited.memories % 100 !== 11 ? 'Зарубка переходит' : 'Зарубок переходят'} на вас`) : null),
      ], { label: 'Память, близкие и двор', cls: 'rp-whonow__more' })),
    h('footer', { class: 'rp-intro__foot' },
      h('button', { class: 'mk-btn mk-btn--primary mk-btn--block', type: 'button', onclick: () => {
        close();
        if (q.vowOffer) rp.openVow({ fresh: true, kicker: p.name + ' · Зарок нового правления', onDone }); else if (onDone) onDone();
      } }, q.vowOffer ? 'Далее: Зарок' : 'Править')));
  close = pushLayer(page, { kind: 'screen', name: 'who-now', scrim: false });
  return page;
}
