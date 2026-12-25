// S21 — замыслы и тайны (18 §15.5, §7): свои замыслы — три числа (шанс, риск, осталось) и точка решения;
// замыслы против вас — «что-то затевают» и подозреваемый; тайны в руках — держать, разгласить, сохранить; рычаги.
// Разделы рисует renderSchemes — одна функция для этой страницы и для вкладки «Замыслы» листа «Двор» (20 §6).
import { h, mk, icon, portrait, markSeal, pushLayer, head, section } from './core.js';

function dial(pct, kind) {
  const v = pct == null ? null : Math.max(0, Math.min(100, pct));
  return h('span', { class: `rp-dial rp-dial--${kind}`, style: `--_p:${v ?? 0}`, role: 'img', 'aria-label': (kind === 'risk' ? 'Риск раскрытия ' : 'Шанс успеха ') + (v == null ? 'нет' : v + ' %') },
    h('b', {}, v == null ? '—' : v + '%'));
}

/** «≈ 4 мес.»; у «Склонить» срока нет — оно идёт, пока не бросите (20 §6.1). */
export const termRu = (n) => (n ? `≈ ${n} мес.` : 'без срока — пока не бросите');

/**
 * Разделы замыслов и тайн. data — ответы rp.schemes и rp.secrets одним объектом (или rp.intrigue целиком).
 * opts: rp; submit(cmd); refresh(); split — дела, что ждут решения, вынести первым разделом «Решить сейчас»;
 * onWitan() — «Назначить ›» при пустом месте Соглядатая; onHook(hook) — «Пустить ›» у рычага; onDrop(scheme) — «Бросить» вне развилки.
 */
export function renderSchemes(data, { rp, submit, refresh, split = false, onWitan, onHook, onDrop } = {}) {
  const note = (...t) => h('p', { class: 'rp-note' }, ...t);
  const decide = async (cmd, c) => {
    const r = await submit(cmd);
    if (r.status === 'rejected') rp.toast(r.reason, 'bad'); else { rp.toast(c.labelRu + ': ' + c.effRu, 'good'); refresh(); }
  };
  const mineRow = (x) => {
    const done = x.months ? Math.round(((x.months - x.monthsLeft) / x.months) * 100) : 0;
    return h('div', { class: `rp-scheme rp-scheme--${x.kind}${x.decision ? ' is-decision' : ''}`, 'data-scheme': x.id },
      h('div', { class: 'rp-scheme__top' }, portrait(x.target, { size: 's', round: true, onTap: () => rp.openCharacter(x.target.id) }),
        h('div', { class: 'rp-scheme__t' }, h('span', { class: 'rp-scheme__kind' }, x.kind === 'hostile' ? 'Недобрый замысел' : 'Дружеский замысел'),
          h('b', {}, x.labelRu, ' → ', x.target.name), x.third ? h('small', {}, 'кто поверит: ', x.third.name) : null, h('small', {}, x.skillRu || ''))),
      h('div', { class: 'rp-scheme__nums' },
        h('div', {}, dial(x.chancePct, 'chance'), h('small', {}, 'шанс')),
        h('div', {}, dial(x.riskPct, 'risk'), h('small', {}, x.riskPct == null ? 'не раскрыть' : 'риск')),
        x.months ? h('div', { class: 'rp-scheme__time' }, h('b', {}, '≈ ' + x.monthsLeft), h('small', {}, 'мес. осталось'))
          : h('div', { class: 'rp-scheme__time' }, h('b', {}, '∞'), h('small', {}, 'пока не бросите'))),
      x.months ? h('div', { class: 'rp-quill', role: 'img', 'aria-label': `Пройдено ${done} %` }, h('span', { style: `width:${done}%` })) : null,
      x.mark ? h('p', { class: 'rp-scheme__mark' }, markSeal(x.mark, { size: 22 }), h('i', {}, x.mark.innerRu)) : null,
      x.onSuccessRu ? h('p', { class: 'rp-scheme__out' }, h('span', { class: 'mk-good' }, 'Успех: '), x.onSuccessRu, x.onFailRu ? [h('br'), h('span', { class: 'mk-bad' }, 'Провал: '), x.onFailRu] : null) : null,
      x.decision ? h('div', { class: 'rp-scheme__decide' }, h('p', {}, mk.manicule(), 'Половина пути. Решите, как быть дальше'),
        h('div', { class: 'rp-scheme__choices' }, (x.choices || []).map((c) => h('button', { class: `mk-btn ${c.choice === 'wait' ? 'mk-btn--gilded' : 'mk-btn--secondary'}`, type: 'button',
          onclick: () => decide({ kind: 'scheme_decision', scheme: x.id, choice: c.choice }, c) },
        h('span', { class: 'btn__label' }, c.labelRu, h('small', {}, c.effRu))))))
        // бросить можно в любой день (команда 53), а не только на полпути
        : onDrop ? h('button', { class: 'rp-link rp-scheme__drop', type: 'button', onclick: () => onDrop(x) }, 'Бросить замысел…') : null);
  };
  const againstRow = (x) => h('div', { class: 'rp-scheme rp-scheme--against' },
    h('div', { class: 'rp-scheme__top' }, h('span', { class: 'rp-hood', 'aria-hidden': 'true' }, '?'),
      h('div', { class: 'rp-scheme__t' }, h('span', { class: 'rp-scheme__kind' }, 'Против вас'), h('b', {}, x.ownerKnown ? x.labelRu : 'Что-то затевают'), h('small', {}, x.targetRu || ''))),
    h('div', { class: 'rp-quill rp-quill--danger', role: 'img', 'aria-label': x.strengthRu }, h('span', { style: `width:${x.progressPct || 30}%` })),
    h('p', { class: 'rp-scheme__out' }, x.whyRu || '', ' — ', h('b', {}, x.strengthRu)),
    x.suspect ? h('div', { class: 'rp-suspect' }, portrait(x.suspect, { size: 'xs', round: true }), h('span', {}, 'Подозреваемый: ', h('b', {}, x.suspect.name)),
      h('button', { class: 'mk-btn mk-btn--secondary rp-suspect__btn', type: 'button', onclick: () => rp.openActions(x.suspect.id, { focus: 'task' }) }, 'Сыск')) : null);
  const secretRow = (x) => h('div', { class: 'rp-secret', 'data-secret': x.id },
    h('div', { class: 'rp-secret__top' }, h('span', { class: 'rp-letter', 'aria-hidden': 'true' }, mk.seal('', { size: 'sm' })),
      h('div', { class: 'rp-scheme__t' }, h('b', {}, x.about.name, ' · ', x.labelRu), x.againstRu ? h('small', { class: x.againstRu === 'Против вас' ? 'mk-bad' : '' }, x.againstRu) : null, h('small', {}, `Тяжесть: ${x.severityRu} · ${x.inYourAnnalsRu}`), x.howRu ? h('small', {}, x.howRu) : null)),
    x.decided ? h('p', { class: 'rp-secret__done' }, icon('check', 'mk-i--16'), x.decisionRu) :
      h('div', { class: 'rp-secret__choices' }, (x.choices || []).map((c) => h('button', { class: `rp-secret__c${c.mark ? (c.mark.mode === 'in' ? ' is-in' : ' is-against') : ''}`, type: 'button',
        onclick: () => decide({ kind: 'secret_decision', secret: x.id, choice: c.choice }, c) },
      c.mark ? markSeal(c.mark, { size: 24 }) : null, h('span', {}, h('b', {}, c.labelRu), h('small', {}, c.effRu))))));
  const hookRow = (who, x, sub, act) => h('div', { class: `rp-hookrow${x.strong ? ' is-strong' : ''}` }, portrait(who, { size: 'xs', round: true }),
    h('div', { class: 'rp-scheme__t' }, h('b', {}, who.name), h('small', {}, icon('lock', 'mk-i--16'), sub)), act);
  const hookBtn = (x) => (onHook ? h('button', { class: 'mk-btn mk-btn--secondary rp-suspect__btn', type: 'button', disabled: !!x.cooldownRu, onclick: () => onHook(x) },
    h('span', { class: 'btn__label' }, 'Пустить ›', x.cooldownRu ? h('span', { class: 'mk-btn__reason' }, 'снова — ' + x.cooldownRu.replace(/^до /, 'с ')) : null)) : null);

  const mine = data.mine || [], against = data.against || [], secrets = data.secrets || [];
  const dueMine = split ? mine.filter((x) => x.decision) : [], dueSecrets = split ? secrets.filter((x) => !x.decided) : [];
  const restMine = mine.filter((x) => !dueMine.includes(x)), restSecrets = secrets.filter((x) => !dueSecrets.includes(x));
  const due = dueMine.length + dueSecrets.length;
  const out = [];
  if (due) { const el = section(`Решить сейчас (${due})`, ...dueMine.map(mineRow), ...dueSecrets.map(secretRow)); el.id = 'court-due'; el.classList.add('is-due'); out.push(el); }
  out.push(section('Ваши замыслы', ...(restMine.length ? restMine.map(mineRow) : [note(dueMine.length ? 'Других замыслов нет.' : split ? 'Замыслов нет. Начните: ＋ Начать замысел.' : 'Замыслов нет. Начать — в «Действиях» персонажа, вкладка «Замыслы»')])));
  const deaf = data.spymaster === null; // место Соглядатая пусто: молчание ничего не значит
  out.push(section('Против вас', ...(against.length ? against.map(againstRow) : [deaf
    ? note('Некому слушать: место Соглядатая пусто ', onWitan ? h('button', { class: 'rp-link', type: 'button', onclick: onWitan }, 'Назначить ›') : null)
    : note('Соглядатаи ничего не слышали')])));
  const court = data.court || [];
  if (court.length) out.push(section('При дворе и у вассалов', h('ul', { class: 'rp-courtplots' }, court.map((x) => h('li', {},
    h('b', {}, x.ownerRu, ' → ', x.targetRu), h('span', {}, x.kindRu, ' · ', x.progressPct + ' %'),
    h('div', { class: 'rp-quill', role: 'img', 'aria-label': `Пройдено ${x.progressPct} %` }, h('span', { style: `width:${x.progressPct}%` })))))));
  if (restSecrets.length || !dueSecrets.length) out.push(section('Тайны в руках', ...(restSecrets.length ? restSecrets.map(secretRow) : [note(data.secretsEmptyRu || 'Чужих тайн вы не знаете.')])));
  const hooks = (data.hooks || []).map((x) => hookRow(x.over, x, x.labelRu + (x.strong ? ' — крепкий рычаг' : ' — сгорит, когда пустите'), hookBtn(x)));
  const over = (data.hooksOverMe || []).map((x) => hookRow(x.holder, x, `${x.labelRu} над вами`, null));
  out.push(section('Рычаги', note('Рычаг — то, чем можно надавить на человека: Услуга сгорает после раза, Узда остаётся.'), ...(hooks.length || over.length ? [hooks.length ? h('div', { class: 'rp-hookbox' }, h('h4', {}, 'Ваши'), hooks) : null, over.length ? h('div', { class: 'rp-hookbox is-over' }, h('h4', {}, 'Над вами'), over) : null].filter(Boolean)
    : [note('Рычагов нет')])));
  return out;
}

export async function openSchemes(rp) {
  const api = rp.api;
  let close;
  const body = h('div', { class: 'rp-page__body' });
  const page = h('article', { class: 'rp-page rp-schemes mk-vellum', 'data-screen': 'S21', 'aria-label': 'Замыслы и тайны' },
    head('Замыслы и тайны', 'Что вы затеяли, что затевают против вас, чьи тайны в ваших руках', { onClose: () => close() }), body);
  const render = async () => {
    const [s, t] = await Promise.all([api.query('rp.schemes', {}), api.query('rp.secrets', {})]);
    body.replaceChildren(...renderSchemes({ mine: s.mine, against: s.against, secrets: t.secrets, hooks: t.hooks, hooksOverMe: t.hooksOverMe }, { rp, submit: (cmd) => api.submit(cmd), refresh: render }),
      h('div', { class: 'rp-endmark' }, h('span', { class: 'mk-endmark' })));
  };
  await render();
  close = pushLayer(page, { kind: 'screen', name: 'schemes' });
  return page;
}
