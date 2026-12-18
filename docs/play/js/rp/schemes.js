// S21 — замыслы и тайны (18 §15.5, §7): свои замыслы — три числа (шанс, риск, осталось) и точка решения;
// замыслы против вас — «что-то затевают» и подозреваемый; тайны в руках — держать, разгласить, сохранить; рычаги.
import { h, mk, icon, portrait, markSeal, pushLayer, head, section } from './core.js';

function dial(pct, kind) {
  const v = pct == null ? null : Math.max(0, Math.min(100, pct));
  return h('span', { class: `rp-dial rp-dial--${kind}`, style: `--_p:${v ?? 0}`, role: 'img', 'aria-label': (kind === 'risk' ? 'Риск раскрытия ' : 'Шанс успеха ') + (v == null ? 'нет' : v + ' %') },
    h('b', {}, v == null ? '—' : v + '%'));
}

export async function openSchemes(rp) {
  const api = rp.api;
  let close;
  const body = h('div', { class: 'rp-page__body' });
  const page = h('article', { class: 'rp-page rp-schemes mk-vellum', 'data-screen': 'S21', 'aria-label': 'Замыслы и тайны' },
    head('Замыслы и тайны', 'Что вы затеяли, что затевают против вас, чьи тайны в ваших руках', { onClose: () => close() }), body);
  const render = async () => {
    const [s, t] = await Promise.all([api.query('rp.schemes', {}), api.query('rp.secrets', {})]);
    const mine = (s.mine || []).map((x) => {
      const done = x.months ? Math.round(((x.months - x.monthsLeft) / x.months) * 100) : 0;
      return h('div', { class: `rp-scheme rp-scheme--${x.kind}${x.decision ? ' is-decision' : ''}` },
        h('div', { class: 'rp-scheme__top' }, portrait(x.target, { size: 's', round: true, onTap: () => rp.openCharacter(x.target.id) }),
          h('div', { class: 'rp-scheme__t' }, h('span', { class: 'rp-scheme__kind' }, x.kind === 'hostile' ? 'Враждебный замысел' : 'Личный замысел'),
            h('b', {}, x.labelRu, ' → ', x.target.name), h('small', {}, x.skillRu || ''))),
        h('div', { class: 'rp-scheme__nums' },
          h('div', {}, dial(x.chancePct, 'chance'), h('small', {}, 'шанс')),
          h('div', {}, dial(x.riskPct, 'risk'), h('small', {}, x.riskPct == null ? 'не раскрыть' : 'риск')),
          h('div', { class: 'rp-scheme__time' }, h('b', {}, '≈ ' + x.monthsLeft), h('small', {}, 'мес. осталось'))),
        h('div', { class: 'rp-quill', role: 'img', 'aria-label': `Пройдено ${done} %` }, h('span', { style: `width:${done}%` })),
        x.mark ? h('p', { class: 'rp-scheme__mark' }, markSeal(x.mark, { size: 22 }), h('i', {}, x.mark.innerRu)) : null,
        x.onSuccessRu ? h('p', { class: 'rp-scheme__out' }, h('span', { class: 'mk-good' }, 'Успех: '), x.onSuccessRu, x.onFailRu ? [h('br'), h('span', { class: 'mk-bad' }, 'Провал: '), x.onFailRu] : null) : null,
        x.decision ? h('div', { class: 'rp-scheme__decide' }, h('p', {}, mk.manicule(), 'Половина пути. Решите, как быть дальше'),
          h('div', { class: 'rp-scheme__choices' }, (x.choices || []).map((c) => h('button', { class: `mk-btn ${c.choice === 'wait' ? 'mk-btn--gilded' : 'mk-btn--secondary'}`, type: 'button', onclick: async () => {
            const r = await api.submit({ kind: 'scheme_decision', scheme: x.id, choice: c.choice });
            if (r.status === 'rejected') rp.toast(r.reason, 'bad'); else { rp.toast(c.labelRu + ': ' + c.effRu, 'good'); render(); }
          } }, h('span', { class: 'btn__label' }, c.labelRu, h('small', {}, c.effRu)))))) : null);
    });
    const against = (s.against || []).map((x) => h('div', { class: 'rp-scheme rp-scheme--against' },
      h('div', { class: 'rp-scheme__top' }, h('span', { class: 'rp-hood', 'aria-hidden': 'true' }, '?'),
        h('div', { class: 'rp-scheme__t' }, h('span', { class: 'rp-scheme__kind' }, 'Против вас'), h('b', {}, x.ownerKnown ? x.labelRu : 'Что-то затевают'), h('small', {}, x.targetRu || ''))),
      h('div', { class: 'rp-quill rp-quill--danger', role: 'img', 'aria-label': x.strengthRu }, h('span', { style: `width:${x.progressPct || 30}%` })),
      h('p', { class: 'rp-scheme__out' }, x.whyRu || '', ' — ', h('b', {}, x.strengthRu)),
      x.suspect ? h('div', { class: 'rp-suspect' }, portrait(x.suspect, { size: 'xs', round: true }), h('span', {}, 'Подозреваемый: ', h('b', {}, x.suspect.name)),
        h('button', { class: 'mk-btn mk-btn--secondary rp-suspect__btn', type: 'button', onclick: () => rp.openActions(x.suspect.id, { focus: 'task' }) }, 'Сыск')) : null));
    const secrets = (t.secrets || []).map((x) => h('div', { class: 'rp-secret' },
      h('div', { class: 'rp-secret__top' }, h('span', { class: 'rp-letter', 'aria-hidden': 'true' }, mk.seal('', { size: 'sm' })),
        h('div', { class: 'rp-scheme__t' }, h('b', {}, x.about.name, ' · ', x.labelRu), h('small', {}, `Тяжесть: ${x.severityRu} · ${x.inYourAnnalsRu}`), x.howRu ? h('small', {}, x.howRu) : null)),
      x.decided ? h('p', { class: 'rp-secret__done' }, icon('check', 'mk-i--16'), x.decisionRu) :
        h('div', { class: 'rp-secret__choices' }, (x.choices || []).map((c) => h('button', { class: `rp-secret__c${c.mark ? (c.mark.mode === 'in' ? ' is-in' : ' is-against') : ''}`, type: 'button', onclick: async () => {
          const r = await api.submit({ kind: 'secret_decision', secret: x.id, choice: c.choice });
          if (r.status === 'rejected') rp.toast(r.reason, 'bad'); else { rp.toast(c.labelRu + ': ' + c.effRu, 'good'); render(); }
        } }, c.mark ? markSeal(c.mark, { size: 24 }) : null, h('span', {}, h('b', {}, c.labelRu), h('small', {}, c.effRu)))))));
    const hooks = (t.hooks || []).map((x) => h('span', { class: `rp-hookchip${x.strong ? ' is-strong' : ''}` }, icon('lock', 'mk-i--16'), `${x.labelRu} над ${x.over.name}`));
    body.replaceChildren(
      section('Ваши замыслы', ...(mine.length ? mine : [h('p', { class: 'rp-note' }, 'Замыслов нет. Начать — в «Действиях» персонажа, вкладка «Замыслы»')])),
      section('Против вас', ...(against.length ? against : [h('p', { class: 'rp-note' }, 'Соглядатаи ничего не слышали')])),
      section('Тайны в руках', ...(secrets.length ? secrets : [h('p', { class: 'rp-note' }, 'Чужих тайн вы не знаете')])),
      section('Рычаги', hooks.length ? h('div', { class: 'rp-hooks' }, hooks) : h('p', { class: 'rp-note' }, 'Ни Узды, ни Услуги. Тайна, которую держат в руке, становится рычагом')),
      h('div', { class: 'rp-endmark' }, h('span', { class: 'mk-endmark' })));
  };
  await render();
  close = pushLayer(page, { kind: 'screen', name: 'schemes' });
  return page;
}
