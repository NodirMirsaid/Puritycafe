// S20 — Паутина двора (18 §15.4): правитель в центре, Круг короля по окружности, нити по видам, замыслы — пунктиром к цели.
// Ниже — список Нитей с отбором «Семья / Двор / Соседи / Враги». Тап по лицу — лист персонажа.
import { h, mk, icon, portrait, warmthTag, signed, pushLayer, head } from './core.js';

const KIND = {
  kin: { ru: 'Кровь', color: 'var(--pigment-lapis)' },
  marriage: { ru: 'Брак и любовь', color: 'var(--pigment-vermilion)' },
  friend: { ru: 'Друг', color: 'var(--pigment-verdigris)' },
  confidant: { ru: 'Наперсник', color: 'var(--pigment-verdigris)' },
  rival: { ru: 'Соперник', color: 'var(--pigment-minium)' },
  blood_enemy: { ru: 'Кровный враг', color: 'var(--pigment-iron-gall)' },
  mentor: { ru: 'Наставник', color: 'var(--pigment-gold-shadow)' },
  patron: { ru: 'Покровитель', color: 'var(--pigment-gold-shadow)' },
  plot: { ru: 'Замысел', color: 'var(--pigment-murex)' },
};
const FAMILY = new Set(['kin', 'marriage']);

export async function openWeb(rp, id) {
  const api = rp.api;
  const me = await api.query('rp.character', id ? { id } : {});
  const center = me.person;
  const [circle, mine, schemes] = await Promise.all([api.query('rp.court_circle', {}), api.query('rp.bonds', { id: center.id }), api.query('rp.schemes', {})]);
  const nodes = new Map();
  const add = (p, extra = {}) => { if (p && p.id !== center.id && !nodes.has(p.id)) nodes.set(p.id, { p, ...extra }); };
  for (const b of mine.bonds || []) add(b.with, { bond: b });
  for (const c of (circle.circle || [])) add(c.person, { tag: c.tagRu, opinion: c.opinion, newFace: c.newFace });
  for (const c of (circle.circle || [])) { const n = nodes.get(c.person.id); if (n) { n.tag = c.tagRu; n.opinion = c.opinion; n.newFace = c.newFace; } }
  const list = [...nodes.values()].slice(0, 12);
  const others = await Promise.all(list.map((n) => api.query('rp.bonds', { id: n.p.id })));

  const W = 358, R = 136, C = W / 2;
  const pos = new Map([[center.id, { x: C, y: C }]]);
  list.forEach((n, i) => { const a = -Math.PI / 2 + (i / list.length) * Math.PI * 2; pos.set(n.p.id, { x: C + R * Math.cos(a), y: C + R * Math.sin(a) }); });
  const ns = 'http://www.w3.org/2000/svg';
  const svg = document.createElementNS(ns, 'svg');
  svg.setAttribute('viewBox', `0 0 ${W} ${W}`); svg.setAttribute('class', 'rp-web__edges'); svg.setAttribute('aria-hidden', 'true');
  const defs = document.createElementNS(ns, 'defs');
  defs.innerHTML = '<marker id="rpPlotArrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0 0L10 5L0 10z" fill="#5E2A57"/></marker>';
  svg.append(defs);
  const seen = new Set();
  const edge = (a, b, kind, { warmth, dashed, arrow, label } = {}) => {
    const k = [a, b].sort().join('|') + kind;
    if (seen.has(k) || !pos.has(a) || !pos.has(b)) return;
    seen.add(k);
    const A = pos.get(a), B = pos.get(b);
    const mx = (A.x + B.x) / 2, my = (A.y + B.y) / 2;
    const bend = a === center.id || b === center.id ? 0 : 0.22;
    const cx = mx + (C - mx) * bend, cy = my + (C - my) * bend;
    const path = document.createElementNS(ns, 'path');
    path.setAttribute('d', `M${A.x.toFixed(1)} ${A.y.toFixed(1)} Q${cx.toFixed(1)} ${cy.toFixed(1)} ${B.x.toFixed(1)} ${B.y.toFixed(1)}`);
    path.setAttribute('class', `rp-web__e rp-web__e--${kind}${warmth ? ' is-' + warmth : ''}${dashed ? ' is-dashed' : ''}`);
    path.setAttribute('stroke', KIND[kind] ? KIND[kind].color : '#6b5a44');
    if (arrow) path.setAttribute('marker-end', 'url(#rpPlotArrow)');
    svg.append(path);
    if (label) {
      const t = document.createElementNS(ns, 'text');
      const lx = A.x + (B.x - A.x) * 0.38, ly = A.y + (B.y - A.y) * 0.38;
      t.setAttribute('x', lx.toFixed(1)); t.setAttribute('y', (ly - 7).toFixed(1)); t.setAttribute('class', 'rp-web__elabel'); t.textContent = label;
      svg.append(t);
    }
  };
  for (const b of mine.bonds || []) edge(center.id, b.with.id, b.bond, { warmth: b.warmth, dashed: b.warmth === 'cold' });
  others.forEach((ob, i) => { for (const b of ob.bonds || []) if (b.with.id !== center.id) edge(list[i].p.id, b.with.id, b.bond, { warmth: b.warmth }); });
  for (const s of (schemes.against || [])) {
    const who = s.ownerKnown ? s.owner : s.suspect;
    if (who && pos.has(who.id)) edge(who.id, center.id, 'plot', { dashed: true, arrow: true, label: s.ownerKnown ? 'замысел' : 'замысел?' });
  }
  for (const s of (schemes.mine || [])) if (s.target && pos.has(s.target.id)) edge(center.id, s.target.id, s.kind === 'hostile' ? 'plot' : 'friend', { dashed: true, arrow: s.kind === 'hostile' });

  const graph = h('div', { class: 'rp-web', style: `--_w:${W}px` }, svg,
    h('div', { class: 'rp-web__node is-center', style: `left:${C}px;top:${C}px` }, portrait(center, { size: 's', round: true, onTap: () => rp.openCharacter(center.id) }),
      h('b', {}, center.name)),
    ...list.map((n) => {
      const P = pos.get(n.p.id);
      const plots = (schemes.against || []).some((s) => (s.ownerKnown ? s.owner : s.suspect) && (s.ownerKnown ? s.owner : s.suspect).id === n.p.id);
      return h('div', { class: `rp-web__node${plots ? ' is-plot' : ''}${n.newFace ? ' is-new' : ''}`, style: `left:${P.x.toFixed(1)}px;top:${P.y.toFixed(1)}px` },
        portrait(n.p, { size: 'xs', round: true, onTap: () => rp.openCharacter(n.p.id) }),
        h('b', {}, n.p.name), plots ? h('span', { class: 'rp-web__flag', title: 'подозревается в замысле' }, '?') : null);
    }));

  const legend = h('div', { class: 'rp-legend' }, Object.entries(KIND).filter(([k]) => !['confidant', 'patron'].includes(k)).map(([k, v]) =>
    h('span', {}, h('i', { class: `rp-legend__sw${k === 'plot' || k === 'rival' ? ' is-dashed' : ''}`, style: `--_c:${v.color}` }), v.ru)));

  const filters = [['all', 'Все'], ['family', 'Семья'], ['court', 'Двор'], ['near', 'Соседи'], ['foes', 'Враги']];
  let flt = 'all';
  const rows = h('ul', { class: 'rp-bonds rp-bonds--web' });
  const cat = (n) => {
    const b = n.bond;
    if (b && FAMILY.has(b.bond)) return 'family';
    if ((b && (b.bond === 'rival' || b.bond === 'blood_enemy')) || (n.opinion != null && n.opinion < -10)) return 'foes';
    if (/корол|вождь/i.test(n.p.rankRu || '')) return 'near';
    return 'court';
  };
  const renderRows = () => {
    const items = list.filter((n) => flt === 'all' || cat(n) === flt).sort((a, b) => Math.abs(b.opinion ?? b.bond?.opinion ?? 0) - Math.abs(a.opinion ?? a.bond?.opinion ?? 0) || (a.p.id < b.p.id ? -1 : 1));
    rows.replaceChildren(...items.map((n) => h('li', {}, h('button', { class: 'rp-bond', type: 'button', onclick: () => rp.openCharacter(n.p.id) },
      portrait(n.p, { size: 'xs', round: true }),
      h('span', { class: 'rp-bond__text' }, h('b', {}, n.p.name), h('small', {}, n.bond ? n.bond.labelRu : n.tag || n.p.rankRu)),
      n.bond ? warmthTag(n.bond.warmth, n.bond.warmthRu) : n.tag ? h('span', { class: 'rp-bond__tag' }, n.tag) : null,
      (n.opinion ?? n.bond?.opinion) != null ? h('span', { class: `rp-bond__op ${(n.opinion ?? n.bond.opinion) > 10 ? 'mk-good' : (n.opinion ?? n.bond.opinion) < -10 ? 'mk-bad' : ''}` }, signed(n.opinion ?? n.bond.opinion)) : null))));
    if (!items.length) rows.append(h('li', { class: 'rp-note' }, 'Никого'));
  };
  const seg = h('div', { class: 'rp-seg rp-seg--wide' }, filters.map(([k, t]) => h('button', { class: `rp-seg__b${k === flt ? ' is-on' : ''}`, type: 'button', onclick: (e) => {
    flt = k; for (const b of e.currentTarget.parentNode.children) b.classList.toggle('is-on', b === e.currentTarget); renderRows();
  } }, t)));
  renderRows();

  let close;
  const page = h('article', { class: 'rp-page rp-webpage mk-vellum', 'data-screen': 'S20', 'aria-label': 'Паутина двора' },
    head('Паутина двора', `${center.name} и Круг короля · ${list.length} лиц`, { onClose: () => close() }),
    h('div', { class: 'rp-page__body' }, h('div', { class: 'rp-web__frame' }, graph), legend, mk.rule('leaf'), seg, rows));
  close = pushLayer(page, { kind: 'screen', name: 'web' });
  return page;
}
