// S24 — Летопись рода как книга (18 §15.7, §11.4): погодные записи «В этот год…» по годам с пометками на полях
// «как было / иначе, чем было», страница правителя с миниатюрой и «Три памятных дела».
import { h, mk, icon, portrait, traitMedal, stone, pushLayer, head } from './core.js';

const ROM = [[1000, 'M'], [900, 'CM'], [500, 'D'], [400, 'CD'], [100, 'C'], [90, 'XC'], [50, 'L'], [40, 'XL'], [10, 'X'], [9, 'IX'], [5, 'V'], [4, 'IV'], [1, 'I']];
const roman = (n) => ROM.reduce((s, [v, r]) => { while (n >= v) { s += r; n -= v; } return s; }, '');
const sentence = (t) => (/^В этот год/.test(t) ? t : 'В этот год ' + t.charAt(0).toLowerCase() + t.slice(1));

function annalsPage(q) {
  const page = h('div', { class: 'rp-book__page rp-annals' });
  for (const y of q.years || []) {
    const block = h('section', { class: 'rp-year' },
      h('h3', { class: 'rp-year__n' }, h('span', { class: 'rp-year__rom' }, roman(y.year)), h('span', { class: 'rp-year__ar' }, String(y.year))));
    y.lines.forEach((l, i) => {
      const text = i === 0 ? sentence(l.textRu) : l.textRu;
      block.append(h('div', { class: `rp-entry${l.asHistory === true ? ' is-as' : l.asHistory === false ? ' is-else' : ''}` },
        i === 0 ? mk.illum(text, { style: 'wessex', year: y.year, lines: 2, animate: false, cls: 'rp-entry__text' }) : h('p', { class: 'rp-entry__text' }, text),
        l.marginRu ? h('aside', { class: 'rp-entry__margin' }, h('b', {}, l.marginRu), l.noteRu ? h('small', {}, l.noteRu) : null) :
          l.noteRu ? h('aside', { class: 'rp-entry__margin is-quiet' }, h('small', {}, l.noteRu)) : null));
    });
    page.append(block);
  }
  page.append(mk.plate('tail-quill', { format: 'tail' }));
  return page;
}

function rulerPage(q, rp) {
  const v = q.vow;
  return h('div', { class: 'rp-book__page rp-rulerpage' },
    h('div', { class: 'rp-rulerpage__mini' }, portrait(q.person, { size: 'm', onTap: () => rp.openCharacter(q.person.id) })),
    h('h3', { class: 'rp-rulerpage__name' }, q.nameLineRu || q.person.name),
    h('p', { class: 'rp-rulerpage__reign' }, q.reignRu, q.yearsRu ? ' · ' + q.yearsRu : '', q.bynameRu ? h('span', {}, ' · «' + q.bynameRu + '»') : null),
    mk.rule('leaf'),
    v ? h('p', { class: 'rp-rulerpage__vow' }, h('span', { class: 'rp-rulerpage__k' }, 'Зарок'), `«${v.nameRu}» — ${v.stateRu}`, v.of ? ` (${v.done} из ${v.of})` : '') : null,
    h('div', { class: 'rp-rulerpage__traits' }, (q.traits || []).map((t) => h('span', { class: 'rp-chip' }, traitMedal(t, { size: 20 }), t.depthRu)),
      q.integrity ? h('span', { class: 'rp-chip' }, stone(q.integrity, { size: 16 }), q.integrity.labelRu) : null),
    h('h4', { class: 'rp-rulerpage__k' }, 'Три памятных дела'),
    h('ol', { class: 'rp-deeds' }, (q.deeds || []).map((d) => h('li', {}, h('span', { class: 'rp-deeds__y' }, d.dateRu), h('span', { class: 'rp-deeds__t' }, d.textRu),
      d.asHistory === true ? h('span', { class: 'rp-deeds__m is-as' }, 'как было') : d.asHistory === false ? h('span', { class: 'rp-deeds__m is-else' }, 'иначе') : h('span', { class: 'rp-deeds__m' }, 'по выбору')))),
    q.lastWordsRu ? h('div', { class: 'rp-said' }, h('span', { class: 'rp-rulerpage__k' }, 'Сказал перед смертью'), h('q', {}, q.lastWordsRu), h('small', {}, q.lastWordsKind || 'игровая реплика')) : null,
    q.saidRu ? h('div', { class: 'rp-said' }, h('span', { class: 'rp-rulerpage__k' }, 'Что сказали о нём'),
      h('p', {}, portrait(q.saidRu.person, { size: 'xs', round: true, cls: 'rp-portrait--tiny' }), h('b', {}, q.saidRu.person.name + ': '), h('q', {}, q.saidRu.textRu)), h('small', {}, q.saidRu.kindRu)) : null,
    q.diffRu ? h('p', { class: 'rp-rulerpage__diff' }, icon('seal', 'mk-i--16'), q.diffRu) : null);
}

export async function openAnnals(rp, { tab = 'annals' } = {}) {
  const api = rp.api;
  const [annals, page] = await Promise.all([api.query('rp.annals', {}), api.query('rp.ruler_page', {})]);
  let close;
  const body = h('div', { class: 'rp-book__body' });
  const tabs = h('div', { class: 'mk-tabs rp-tabs rp-book__tabs', role: 'tablist' });
  const TABS = [['annals', 'Анналы'], ['rulers', 'Правители'], ['deeds', 'Памятные дела']];
  const show = (k) => {
    tab = k;
    tabs.replaceChildren(...TABS.map(([id, t]) => h('button', { class: `mk-tab${id === k ? ' is-active' : ''}`, type: 'button', role: 'tab', onclick: () => show(id) }, t)));
    if (k === 'annals') body.replaceChildren(annalsPage(annals));
    else if (k === 'rulers') body.replaceChildren(page && !page.error ? rulerPage(page, rp) : h('p', { class: 'rp-note' }, 'Страница правителя появится, когда его правление окончится'));
    else body.replaceChildren(h('div', { class: 'rp-book__page' }, h('h3', { class: 'rp-rulerpage__name' }, 'Памятные дела рода'),
      h('ol', { class: 'rp-deeds rp-deeds--big' }, ((page && page.deeds) || []).map((d) => h('li', {}, h('span', { class: 'rp-deeds__y' }, d.dateRu),
        h('span', { class: 'rp-deeds__t' }, (page.person ? page.person.name + ': ' : '') + d.textRu.charAt(0).toLowerCase() + d.textRu.slice(1)))))));
    mk.illuminate(body);
    body.scrollTop = 0;
  };
  const book = h('article', { class: 'rp-page rp-book', 'data-screen': 'S24', 'aria-label': 'Летопись рода' },
    head('Летопись рода', 'Дом Уэссекса · книга этой партии', { onClose: () => close() }),
    tabs, h('div', { class: 'rp-book__leaf mk-vellum mk-vellum--ruled' }, body));
  show(tab);
  close = pushLayer(book, { kind: 'screen', name: 'annals' });
  return book;
}
