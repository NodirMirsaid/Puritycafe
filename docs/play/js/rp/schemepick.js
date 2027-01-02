// Мастер замысла (20 §6.1): вид → цель → (для «Подорвать доверие» — в чьих глазах) → подтверждение S4. Всё в одном листе,
// от вкладки «Замыслы» — не больше четырёх касаний. Доступность, шанс, риск и срок — ответы хоста rp.intrigue.kinds,
// rp.scheme_targets и прогноз interaction (тот же, что у «Действий»); команда 52 start_scheme.
import { h, icon, markSeal, candleMeter, candlePos, pushLayer, refreshLayers, signed, years, opinionBadge } from './core.js';
import { termRu } from './schemes.js';

const NO_ANSWER = 'Сведений нет: игра не ответила на этот вопрос. Закройте лист и откройте снова.';
const bare = (s) => String(s || '').replace(/^sch\./, '');
const ABOUT = {
  befriend: 'Завести дружбу: удача свяжет вас нитью «Друг».',
  sway: 'Располагать к себе понемногу, месяц за месяцем.',
  find_secret: 'Узнать одну из его тайн — если она есть.',
  undermine: 'Пустить о человеке худые слухи, чтобы третий стал думать о нём хуже.',
};
const pct = (v) => (v == null ? 0 : v) + ' %';

/**
 * Открыть мастер. opts: scheme и target — начать сразу с этого вида и человека.
 * rp.court (если игра его дала) отвечает на запросы и рисует лица; без него — rp.api.
 */
export async function openSchemePick(rp, { scheme = null, target = null } = {}) {
  const court = rp.court || {};
  const query = court.query || ((v, a) => rp.api.query(v, a).catch((e) => ({ error: String(e) })));
  const st = { step: 'kind', kind: null, row: null, third: null, groups: [], sort: 'near', all: {} };
  let close, kinds = [], busy = false;
  const body = h('div', { class: 'rp-sheet__body rp-pick__body' });
  const title = h('h2', {}), crumb = h('p', {}), kicker = h('span', { class: 'rp-acthead__k' });
  const back = h('button', { class: 'rp-head__close', type: 'button', 'aria-label': 'Назад', onclick: () => goBack() }, icon('back'));
  const sheet = h('section', { class: 'rp-sheet rp-pick mk-vellum', 'data-screen': 'S30-pick', role: 'dialog', 'aria-label': 'Начать замысел' },
    h('span', { class: 'mk-bottomsheet__handle' }),
    h('header', { class: 'rp-acthead' }, back, h('div', { class: 'rp-acthead__t' }, kicker, title, crumb),
      h('button', { class: 'rp-head__close', type: 'button', 'aria-label': 'Закрыть', onclick: () => close() }, icon('close'))),
    body);
  const fail = (text = NO_ANSWER) => body.replaceChildren(h('p', { class: 'rp-note', role: 'status' }, icon('info', 'mk-i--16'), text));
  const steps = () => (st.kind && st.kind.needsThird ? 4 : 3);
  const frame = (n, t, sub, canBack) => { kicker.textContent = `Начать замысел · шаг ${n} из ${steps()}`; title.textContent = t; crumb.textContent = sub || ''; back.hidden = !canBack; sheet.dataset.step = st.step; body.scrollTop = 0; };
  const face = (id, name) => { const s = h('span', {}); s.innerHTML = court.face ? court.face(id, name, 44) : `<span class="cface"><b>${(name || '?')[0]}</b></span>`; return s.firstElementChild; };
  // кто это: родство, место или титул и расположение к вам — одного имени мало, чтобы выбрать
  const who = (r) => [r.roleRu ? h('small', { class: 'rp-pick__role' }, r.roleRu) : null, r.op != null ? h('span', { class: 'crow__op' }, 'к вам ', opinionBadge(r.op, { zone: r.opZone })) : null];
  /** Сперва близкие (родня, места Витана, вассалы, соседи), прочие — под «Ещё N»; без признака near — все сразу. */
  const nearFirst = (key, rows, draw) => {
    const near = rows.filter((r) => r.near), rest = rows.filter((r) => !r.near);
    if (!near.length || rest.length < 2) return [...near, ...rest].map(draw);
    if (st.all[key]) return [...near, ...rest].map(draw);
    const more = h('button', { class: 'mk-btn mk-btn--secondary mk-btn--block rp-pick__more', type: 'button', onclick: () => { st.all[key] = true; more.replaceWith(...rest.map(draw)); if (court.fillFaces) court.fillFaces(body); } }, `Показать остальных: ${rest.length}`);
    return [...near.map(draw), more];
  };
  function goBack() {
    if (st.step === 'confirm') { if (st.kind.needsThird) showThird(); else showTargets(); } else if (st.step === 'third') showTargets(); else showKinds();
  }

  function showKinds() {
    st.step = 'kind'; st.kind = null; st.row = null; st.third = null;
    frame(1, 'Что задумать?', 'Один дружеский и один недобрый замысел сразу', false);
    if (!kinds.length) { fail(); return; }
    body.replaceChildren(h('div', { class: 'rp-acts' }, kinds.map((k) => h('button', { class: `rp-act rp-pick__kind${k.hostile ? ' is-hostile' : ''}${k.ok ? '' : ' is-off'}`, type: 'button', disabled: !k.ok, 'data-kind': bare(k.scheme),
      onclick: () => { st.kind = k; loadTargets(); } },
    h('span', { class: 'rp-act__top' }, icon(k.hostile ? 'emblem-plot' : 'emblem-people'), h('b', { class: 'rp-act__name' }, k.ru), h('span', { class: `rp-verdict ${k.hostile ? 'is-no' : 'is-yes'}` }, k.hostile ? 'недобрый' : 'дружеский')),
    k.whatRu || ABOUT[bare(k.scheme)] ? h('span', { class: 'rp-pick__about' }, k.whatRu || ABOUT[bare(k.scheme)]) : null,
    k.ok ? null : h('span', { class: 'mk-btn__reason' }, k.reasonRu || 'сейчас нельзя')))));
  }

  async function loadTargets() {
    st.step = 'target';
    frame(2, st.kind.ru, 'Кого наметить?', !scheme);
    body.replaceChildren(h('p', { class: 'rp-note' }, 'Прикидываем…'));
    const q = await query('rp.scheme_targets', { scheme: st.kind.scheme, third: null });
    if (st.step !== 'target') return;
    if (q.error) { fail(); return; }
    st.groups = (q.groups || []).filter((g) => (g.rows || []).length);
    if (target) { const row = st.groups.flatMap((g) => g.rows).find((r) => String(r.id) === String(target)); target = null; if (row && row.ok) { pick(row); return; } }
    showTargets();
  }
  const pick = (row) => { st.row = row; st.third = null; if (st.kind.needsThird) showThird(); else showConfirm(); };

  function showTargets() {
    st.step = 'target';
    frame(2, st.kind.ru, 'Кого наметить?', true);
    if (!st.groups.length) { fail('Подходящих людей сейчас нет.'); return; }
    const cmp = st.sort === 'near' ? (a, b) => (b.near ? 1 : 0) - (a.near ? 1 : 0) || b.chancePct - a.chancePct : st.sort === 'chance' ? (a, b) => b.chancePct - a.chancePct : (a, b) => (a.riskPct || 0) - (b.riskPct || 0) || b.chancePct - a.chancePct;
    const seg = h('div', { class: 'rp-seg rp-pick__sort', role: 'radiogroup', 'aria-label': 'Порядок' }, [['near', 'Близкие'], ['chance', 'Выше шанс'], ['risk', 'Ниже риск']].map(([k, ru]) => h('button', { class: `rp-seg__b${st.sort === k ? ' is-on' : ''}`, type: 'button', role: 'radio', 'aria-checked': st.sort === k ? 'true' : 'false', onclick: () => { st.sort = k; showTargets(); } }, st.sort === k ? icon('check', 'mk-i--16') : null, ru)));
    body.replaceChildren(seg, ...st.groups.map((g) => h('section', { class: 'rp-sec' }, h('h3', { class: 'rp-sec__title' }, h('span', {}, `${g.ru} (${g.rows.length})`)),
      // сперва те, на кого можно, затем закрытые — с причиной
      (st.sort === 'near' ? (rows, draw) => nearFirst(g.key || g.ru, rows, draw) : (rows, draw) => rows.map(draw))([...g.rows].sort((a, b) => (b.ok ? 1 : 0) - (a.ok ? 1 : 0) || cmp(a, b)), (r) => h('button', { class: `crow rp-pick__row${r.ok ? '' : ' is-off'}`, type: 'button', disabled: !r.ok, 'data-id': r.id, onclick: () => pick(r) },
        face(r.id, r.nameRu),
        h('span', { class: 'crow__t' }, h('b', {}, r.nameRu, r.age != null ? h('small', {}, ' · ' + years(r.age)) : null), who(r),
          h('span', { class: 'rp-pick__nums' }, h('span', {}, 'шанс ', h('b', {}, pct(r.chancePct))), h('span', { class: r.riskPct ? 'is-risk' : '' }, 'риск ', h('b', {}, pct(r.riskPct))), h('span', {}, r.months ? r.monthsRu || termRu(r.months) : termRu(0))),
          r.ok ? null : h('span', { class: 'mk-btn__reason' }, r.reasonRu || 'сейчас нельзя')),
        r.ok ? h('i', { class: 'crow__go', 'aria-hidden': 'true' }, '›') : null)))));
    if (court.fillFaces) court.fillFaces(body);
  }

  function showThird() {
    st.step = 'third';
    frame(3, 'В чьих глазах?', `О ком слухи: ${st.row.nameRu}. Выберите, кто им поверит.`, true);
    const opts = st.row.thirdOptions || [];
    if (!opts.length) { fail('Некому нашептать: подходящих людей рядом нет.'); return; }
    body.replaceChildren(h('div', { class: 'rp-pick__list' }, nearFirst('third', opts, (o) => h('button', { class: 'crow', type: 'button', 'data-id': o.id, onclick: () => { st.third = o; showConfirm(); } },
      face(o.id, o.nameRu), h('span', { class: 'crow__t' }, h('b', {}, o.nameRu), who(o)), h('i', { class: 'crow__go', 'aria-hidden': 'true' }, '›')))));
    if (court.fillFaces) court.fillFaces(body);
  }

  async function showConfirm() {
    st.step = 'confirm';
    frame(steps(), st.kind.ru, (st.third ? `О ком: ${st.row.nameRu}. Кто поверит: ${st.third.nameRu}` : st.row.nameRu), true);
    body.replaceChildren(h('p', { class: 'rp-note' }, 'Прикидываем…'));
    const action = 'sch.' + bare(st.kind.scheme);
    let f;
    try { f = await rp.api.forecast('interaction', { action, target: st.row.id, arg: 0, hook: null, third: st.third ? st.third.id : null }); } catch (e) { f = { error: String(e) }; }
    if (st.step !== 'confirm') return;
    if (!f || f.error) { fail(); return; }
    const months = f.months == null ? st.row.months : f.months;
    const cd = f.candle, at = cd && candlePos(cd.from, cd.burnFrom), to = cd && candlePos(cd.to, cd.burnTo);
    const why = h('p', { class: 'mk-btn__reason rp-pick__no', role: 'alert', hidden: true });
    const go = h('button', { class: 'mk-btn mk-btn--primary mk-btn--block', type: 'button', 'data-go': '1' }, 'Да, начать замысел');
    go.addEventListener('click', async () => {
      if (busy) return;
      busy = true;
      try {
        const r = await rp.api.submit({ kind: 'start_scheme', scheme: action, target: st.row.id, third: st.third ? st.third.id : null });
        if (r.status === 'rejected') { why.hidden = false; why.textContent = r.reason || 'Сейчас нельзя'; return; }
        close();
        rp.toast(`Замысел начат: ${st.kind.ru.toLowerCase()} — ${st.row.nameRu}`, 'good');
        await refreshLayers();
        if (court.changed) court.changed();
      } finally { busy = false; }
    });
    body.replaceChildren(h('div', { class: 'rp-pick__conf' },
      h('div', { class: 'rp-pick__three' },
        h('div', {}, h('b', {}, pct(f.chancePct)), h('small', {}, 'шанс')), h('div', { class: f.riskPct ? 'is-risk' : '' }, h('b', {}, pct(f.riskPct)), h('small', {}, 'риск раскрытия')),
        h('div', {}, h('b', {}, months ? `≈ ${months} мес.` : 'без срока'), h('small', {}, months ? 'срок' : 'пока не бросите'))),
      // строки о сроке не повторяем: срок уже в тройке чисел (и «≈ 0 мес.» у «Склонить» не показываем)
      h('ul', { class: 'rp-why__list rp-conf__reasons' }, (f.reasons || []).filter((r) => !/^(Срок|Риск раскрытия)/.test(r.textRu)).map((r) => h('li', { class: 'rp-why__row' }, h('span', {}, r.textRu), h('b', { class: r.v > 0 ? 'mk-good' : r.v < 0 ? 'mk-bad' : '' }, r.v ? signed(r.v) : '')))),
      months ? h('p', { class: 'rp-note' }, 'На полпути спросят: ускорить, выждать, затаиться или бросить.') : null,
      (f.marks || []).map((m) => h('div', { class: `rp-conf__mark ${m.mode === 'in' ? 'is-in' : 'is-against'}` }, markSeal(m, { size: 34 }),
        h('p', {}, h('b', {}, m.mode === 'in' ? 'В нраве' : m.cracks > 1 ? 'Против нрава — две трещины' : 'Против нрава — трещина'), h('br'), h('i', {}, m.innerRu)))),
      cd && at !== to ? h('div', { class: 'rp-conf__candle' }, h('span', { class: 'rp-conf__k' }, 'Свеча души'),
        candleMeter({ level: cd.from, burnPermille: cd.burnFrom, labelRu: '' }, { compact: true, preview: { at: to, worse: to > at } }), h('small', {}, to > at ? 'прогорит' : 'станет легче')) : null,
      h('dl', { class: 'rp-conf__out' },
        f.onSuccessRu && f.onSuccessRu !== '—' ? [h('dt', { class: 'mk-good' }, 'Если удастся'), h('dd', {}, f.onSuccessRu)] : null,
        f.onFailRu && f.onFailRu !== '—' ? [h('dt', { class: 'mk-bad' }, 'Если сорвётся'), h('dd', {}, f.onFailRu)] : null),
      h('footer', { class: 'rp-conf__foot' }, why, go)));
  }

  const q = await query('rp.intrigue', {});
  kinds = q.error ? [] : q.kinds || [];
  showKinds();
  close = pushLayer(sheet, { kind: 'sheet', name: 'scheme-pick' });
  const k = scheme && kinds.find((x) => bare(x.scheme) === bare(scheme) && x.ok);
  if (k) { st.kind = k; await loadTargets(); }
  return sheet;
}
