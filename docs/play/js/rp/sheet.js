// S9R — лист персонажа (18 §15.1) и S25 — разбор расположения (18 §15.8).
import { h, mk, icon, portrait, traitMedal, pips, candleMeter, stone, opinionBadge, warmthTag, signed, years, SKILLS, ZONE_RU,
  pushLayer, head, section, popover, onLong, markSeal } from './core.js';

/** Подсказка нрава: суть, засвидетельствованное дело, основание («интерпретация составителей»), мерило веры и культуры, голос. */
export function traitTip(t, anchor) {
  const body = h('div', { class: 'rp-tip' },
    h('div', { class: 'rp-tip__head' }, traitMedal(t, { size: 34 }),
      h('div', {}, h('b', { class: 'rp-tip__name' }, t.depthRu || t.name), h('span', { class: 'rp-tip__sub' }, t.depthRu && t.depthRu !== t.name ? `${t.name} · ` : '', (t.depthWordRu || '').toLowerCase(), pips(t.depth || 1)))),
    h('p', { class: 'rp-tip__desc' }, t.descRu || ''),
    t.noteRu ? h('p', { class: 'rp-tip__deed' }, icon('quill', 'mk-i--16'), t.noteRu) : null,
    h('p', { class: `rp-tip__basis rp-tip__basis--${t.basis}` }, t.basisRu || ''),
    h('ul', { class: 'rp-tip__marks' },
      h('li', { class: 'is-' + (t.aura || 'none') }, t.auraRu || ''),
      t.valued ? h('li', { class: 'is-valued' }, 'Ценят при дворе: англосаксы чтут этот нрав') : null,
      t.scorned ? h('li', { class: 'is-scorned' }, 'Не терпят при дворе') : null,
      t.grownInPlay ? h('li', {}, 'Нрав, обретённый в этой партии') : null),
    t.innerInRu ? h('div', { class: 'rp-tip__voice' },
      h('p', {}, h('span', { class: 'rp-tip__vk is-in' }, 'в нраве'), '«' + t.innerInRu + '»'),
      h('p', {}, h('span', { class: 'rp-tip__vk is-against' }, 'против'), '«' + t.innerAgainstRu + '»')) : null);
  return popover(anchor, body);
}

export function traitRow(t) {
  const row = h('button', { class: `rp-trait rp-trait--${t.aura || 'none'}`, type: 'button' },
    traitMedal(t, { size: 42 }),
    h('span', { class: 'rp-trait__text' },
      h('b', { class: 'rp-trait__name' }, t.depthRu || t.name),
      h('span', { class: 'rp-trait__sub' }, t.depthRu && t.depthRu !== t.name ? t.name + ' · ' : '', (t.depthWordRu || '').toLowerCase())),
    h('span', { class: 'rp-trait__side' }, pips(t.depth || 1),
      h('span', { class: 'rp-trait__tags' },
        // понятные слова вместо «нимб / тень / чтут» (UAT CX-08); подробности — долгим нажатием на нрав
        t.aura === 'halo' ? h('span', { class: 'rp-tag rp-tag--halo' }, 'добродетель') : t.aura === 'shadow' ? h('span', { class: 'rp-tag rp-tag--shadow' }, 'порок') : null,
        t.valued ? h('span', { class: 'rp-tag rp-tag--valued' }, 'в чести') : null)));
  onLong(row, (el) => traitTip(t, el));
  return row;
}

/** S25: разбор расположения a → b. */
export async function openOpinion(api, a, b, anchor) {
  const q = await api.query('rp.opinion', { a, b });
  if (q.error) return popover(anchor, h('p', { class: 'rp-note' }, 'Разбор недоступен: ' + q.error));
  const rows = (q.reasons || []).slice(0, 8).map((r) => h('li', { class: `rp-why__row${r.memory ? ' is-memory' : ''}` },
    h('span', { class: 'rp-why__text' }, r.textRu, r.memory ? h('small', {}, ' · ' + r.memory.classRu) : null),
    h('b', { class: r.v > 0 ? 'mk-good' : r.v < 0 ? 'mk-bad' : '' }, signed(r.v))));
  if (q.memories && q.memories.more) rows.push(h('li', { class: 'rp-why__row is-more' }, h('span', {}, `ещё ${q.memories.more} воспоминания`), h('b', {}, signed(q.memories.moreV || 0))));
  if (q.otherV) rows.push(h('li', { class: 'rp-why__row is-more' }, h('span', {}, 'прочее'), h('b', {}, signed(q.otherV))));
  const who = q.a ? q.a.name : '';
  return popover(anchor, h('div', { class: 'rp-why' },
    h('div', { class: 'rp-why__head' }, q.a ? portrait(q.a, { size: 'xs', round: true }) : null,
      h('div', {}, h('b', {}, `${who} → вам`), h('span', {}, opinionBadge(q.total, { zone: q.zone })))),
    h('ul', { class: 'rp-why__list' }, rows),
    h('p', { class: 'rp-why__foot' }, 'Расположение — сумма причин; Зарубки памяти стареют, «навсегда» — не стареют.')), { wide: true });
}

/** S9R: лист персонажа. id пустой — свой правитель. */
export async function openCharacter(rp, id) {
  const c = await rp.api.query('rp.character', id ? { id } : {});
  if (!c || c.error) { rp.toast('Лист недоступен: ' + (c && c.error), 'bad'); return null; }
  let close, page = await characterPage(rp, c, () => close());
  const refresh = async () => {
    const n = await rp.api.query('rp.character', { id: c.person.id });
    if (!n || n.error) return;
    const next = await characterPage(rp, n, () => close()), top = page.querySelector('.rp-page__body').scrollTop;
    page.replaceWith(next); page = next;
    page.querySelector('.rp-page__body').scrollTop = top;
  };
  close = pushLayer(page, { kind: 'screen', name: 'character', refresh });
  mk.illuminate(page);
  return page;
}
async function characterPage(rp, c, close) {
  const api = rp.api;
  const p = c.person, self = !!c.self;
  const openOther = (q) => { if (q && q.id !== p.id) rp.openCharacter(q.id); };

  const facts = h('div', { class: 'rp-hero__facts' },
    h('p', { class: 'rp-hero__age' }, years(p.age), ' · ', c.healthRu || 'здоров', c.ailment ? h('span', { class: 'rp-tag rp-tag--ill' }, 'недуг') : null),
    c.integrity ? h('div', { class: 'rp-hero__line' }, stone(c.integrity, { size: 22 }), h('span', {}, 'Цельность: ', h('b', {}, c.integrity.labelRu),
      h('small', { class: 'rp-gloss' }, ' — верность своему нраву: растёт от поступков по нраву'))) : null,
    c.candle ? h('div', { class: 'rp-hero__candle' }, h('span', { class: 'rp-hero__lbl' }, 'Свеча души: ', h('b', {}, c.candle.labelRu),
      h('small', { class: 'rp-gloss' }, ' — совесть: гаснет от поступков против нрава')), candleMeter(c.candle, { compact: true })) : null,
    c.heir ? h('p', { class: 'rp-hero__line' }, 'Наследник: ', h('button', { class: 'rp-link', type: 'button', onclick: () => rp.openCharacter(c.heir.id) }, c.heir.name)) : null,
    !self && c.opinionOfPlayer ? h('div', { class: 'rp-hero__op' }, h('span', { class: 'rp-hero__lbl' }, 'К вам'),
      opinionBadge(c.opinionOfPlayer.total, { zone: c.opinionOfPlayer.zone, big: true, onTap: (el) => openOpinion(api, p.id, rp.playerId(), el) })) : null);

  const hero = h('div', { class: 'rp-hero' },
    h('div', { class: 'rp-hero__pic' }, portrait({ ...p, ill: !!c.ailment }, { size: 'l' }), c.integrity ? stone(c.integrity, { size: 30 }) : null),
    facts);

  const traits = section(self ? 'Ваш нрав' : 'Нрав', h('div', { class: 'rp-traits' }, (c.traits || []).map(traitRow)),
    c.interpretationRu ? h('button', { class: 'rp-interp', type: 'button', onclick: (e) => popover(e.currentTarget, h('div', { class: 'rp-tip' },
      h('b', { class: 'rp-tip__name' }, 'Почему такой нрав'), h('p', { class: 'rp-tip__desc' }, c.traitBasisRu || c.interpretationRu),
      h('p', { class: 'rp-tip__basis' }, c.interpretationRu)), { wide: true }) }, mk.manicule(), h('span', {}, c.interpretationRu)) : null,
    c.extra && c.extra.length ? h('div', { class: 'rp-extra' }, c.extra.map((x) => h('span', { class: 'rp-chip', title: x.noteRu || '' }, x.nameRu))) : null);

  // Навыки без различий (в данных старта их нет — у всех поровну) ничего не говорят: тогда ряд не показываем.
  const skillVals = SKILLS.filter(([k]) => c.skills && c.skills[k] != null).map(([k]) => c.skills[k]);
  const skills = new Set(skillVals).size <= 1 ? null : h('div', { class: 'rp-skills' }, SKILLS.filter(([k]) => c.skills && c.skills[k] != null).map(([k, n]) => h('div', { class: 'rp-skill' }, h('b', {}, c.skills[k]), h('small', {}, n))));
  const edu = c.education ? h('p', { class: 'rp-edu' }, icon('quill', 'mk-i--16'), h('span', {}, h('b', {}, c.education.nameRu), c.education.levelRu ? ' · ' + c.education.levelRu.toLowerCase() : ''), c.education.noteRu ? h('small', {}, c.education.noteRu) : null) : null;

  let vowBlock = null;
  if (self) {
    if (c.vow) {
      const ms = c.vow.milestones || [];
      const done = ms.filter((m) => m.done).length, next = ms.find((m) => !m.done);
      vowBlock = h('button', { class: 'rp-vowcard', type: 'button', onclick: () => rp.openVow({ readonly: true, character: c }) },
        h('span', { class: 'rp-vowcard__kicker' }, 'Зарок', c.vow.chronicle ? h('span', { class: 'rp-vowcard__seal', title: 'Исторический — печать Летописи' }, 'Л') : null),
        h('b', { class: 'rp-vowcard__name' }, c.vow.nameRu),
        h('span', { class: 'rp-beads' }, ms.map((m) => h('i', { class: m.done ? 'is-done' : '' }))), h('small', { class: 'rp-vowcard__count' }, `${done} из ${ms.length}`),
        next ? h('span', { class: 'rp-vowcard__next' }, 'Следующая веха: ', next.textRu.toLowerCase()) : null);
    } else {
      vowBlock = h('button', { class: 'rp-vowcard is-empty', type: 'button', onclick: () => rp.openVow({}) },
        h('span', { class: 'rp-vowcard__kicker' }, 'Зарок'), h('b', { class: 'rp-vowcard__name' }, 'Цель жизни не названа'), h('span', { class: 'rp-vowcard__next' }, 'Дать Зарок →'));
    }
  }

  let toYou = null;
  if (!self && c.opinionOfPlayer) {
    const top = c.opinionOfPlayer.top || [];
    toYou = section('Что он думает о вас'.replace('он', p.sex === 'f' ? 'она' : 'он'),
      h('ul', { class: 'rp-reasons' }, top.map((r) => h('li', { class: r.memory ? 'is-memory' : '' },
        r.memory && r.memory.date ? h('span', { class: 'rp-reasons__year' }, String(r.memory.date).slice(1, 4)) : h('span', { class: 'rp-reasons__dot' }),
        h('span', { class: 'rp-reasons__t' }, (r.textRu || '').replace(/^Помнит: в \d+ (— )?/, 'Помнит: ')), h('b', { class: r.v > 0 ? 'mk-good' : 'mk-bad' }, signed(r.v))))),
      h('button', { class: 'rp-link rp-link--more', type: 'button', onclick: (e) => openOpinion(api, p.id, rp.playerId(), e.currentTarget) }, 'Все причины и Зарубки →'));
  }
  const land = !self && rp.landBlock ? await rp.landBlock(p.id).catch(() => null) : null; // свой вассал: подать и люди
  // повод зовёт к делу: если дело сейчас нельзя, кнопка гаснет с той же причиной, что и в «Действиях»
  const deed = !self && c.occasion ? await api.query('rp.interactions', { target: p.id }).then((q) => (q.groups || []).flatMap((g) => g.actions || []).find((a) => a.action === c.occasion.action), () => null) : null;
  const noDeed = deed && !deed.available ? deed.whyRu || 'Сейчас нельзя' : '';
  const wants = !self && (c.wants || c.occasion) ? h('div', { class: 'rp-wants' },
    c.wants ? h('p', {}, h('span', { class: 'rp-wants__k' }, 'Хочет'), c.wants.textRu.replace(/^Хочет /, '')) : null,
    c.occasion ? h('div', { class: 'rp-occasion' }, h('span', { class: 'rp-wants__k' }, 'Повод'), h('span', { class: 'rp-occasion__t' }, c.occasion.textRu),
      h('button', { class: 'mk-btn mk-btn--secondary rp-occasion__btn', type: 'button', disabled: !!noDeed, onclick: () => rp.openActions(p.id, { focus: c.occasion.action }) }, h('span', { class: 'btn__label' }, 'Решить', noDeed ? h('span', { class: 'mk-btn__reason' }, noDeed) : null))) : null) : null;

  const bonds = (c.bonds || []).slice(0, 4);
  const close4 = bonds.length ? section(self ? 'Близкие' : 'Нити', h('ul', { class: 'rp-bonds' }, bonds.map((b) => h('li', {},
    h('button', { class: 'rp-bond', type: 'button', onclick: () => openOther(b.with) },
      portrait(b.with, { size: 'xs', round: true }),
      h('span', { class: 'rp-bond__text' }, h('b', {}, b.with.name), h('small', {}, b.labelRu)),
      warmthTag(b.warmth, b.warmthRu),
      b.opinion != null ? h('span', { class: `rp-bond__op ${b.opinion > 10 ? 'mk-good' : b.opinion < -10 ? 'mk-bad' : ''}` }, signed(b.opinion)) : null)))),
    h('button', { class: 'rp-link rp-link--more', type: 'button', onclick: () => rp.openWeb(p.id) }, 'Паутина двора →')) : null;

  const family = (c.family || []).filter((f) => !bonds.some((b) => b.with.id === f.person.id));
  const fam = family.length ? section('Семья', h('ul', { class: 'rp-fam' }, family.map((f) => h('li', {},
    h('button', { class: 'rp-bond', type: 'button', onclick: () => openOther(f.person) }, portrait(f.person, { size: 'xs', round: true }),
      h('span', { class: 'rp-bond__text' }, h('b', {}, f.person.name), h('small', {}, f.roleRu))))))) : null;

  const selfActs = self && c.actionsSelf ? section('Дела по нраву', h('div', { class: 'rp-selfacts' }, c.actionsSelf.map((a) => {
    const t = (c.traits || []).find((x) => x.id === a.trait);
    return h('button', { class: 'rp-selfact', type: 'button', onclick: () => rp.openActions(p.id, { focus: a.action, self: true }) },
      t ? traitMedal(t, { size: 30 }) : null, h('span', {}, a.labelRu));
  }))) : null;

  const generated = c.generated ? h('p', { class: 'rp-note rp-note--gen' }, icon('info', 'mk-i--16'), c.noteRu || 'Человек этой партии') :
    c.noteRu ? h('p', { class: 'rp-note' }, c.noteRu) : null;

  const bar = h('footer', { class: 'rp-bar' },
    self ? [h('button', { class: 'mk-btn mk-btn--gilded', type: 'button', onclick: () => rp.openWeb(p.id) }, icon('target-character', 'mk-i--16'), 'Паутина'),
      h('button', { class: 'mk-btn mk-btn--gilded', type: 'button', onclick: () => rp.openSchemes() }, icon('emblem-plot', 'mk-i--16'), 'Замыслы'),
      h('button', { class: 'mk-btn mk-btn--gilded', type: 'button', onclick: () => rp.openAnnals() }, icon('quill', 'mk-i--16'), 'Летопись')]
      : [h('button', { class: 'mk-btn mk-btn--primary rp-bar__main', type: 'button', onclick: () => rp.openActions(p.id) }, 'Действия'),
        h('button', { class: 'mk-btn mk-btn--gilded', type: 'button', onclick: () => rp.openWeb(p.id) }, 'Нити')]);

  // Лист своего правителя — вкладка «Я» Двора: под шапкой та же полоса, что в листе «Двор» (20 §1.3).
  // У чужого государя — «Держава и договоры» (20 §5.1). Оба даёт игра через rp.court; на стенде rp.html их нет.
  const strip = self && rp.court ? rp.court.tabs() : null;
  const treaties = !self && rp.court ? await rp.court.treaties(c).catch(() => null) : null;

  const page = h('article', { class: 'rp-page rp-s9 mk-vellum', 'data-screen': 'S9R', 'aria-label': 'Лист: ' + p.name },
    head(p.name, p.rankRu, { onClose: () => close() }), strip,
    h('div', { class: 'rp-page__body' }, hero, treaties, mk.rule('knot'), traits, generated,
      section(null, edu, skills), vowBlock, land, toYou, wants, close4, fam, selfActs, h('div', { class: 'rp-endmark' }, h('span', { class: 'mk-endmark' }))),
    bar);
  return page;
}
