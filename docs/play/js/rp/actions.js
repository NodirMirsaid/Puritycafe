// S19 — личные действия (18 §15.3, §6): вкладки-намерения, у каждого действия цена, откат, прогноз согласия с причинами
// и печать нрава; тап — подтверждение (S4) с полным прогнозом, свечой, исходами и рычагом. Команда 51 `interact`.
import { h, mk, icon, portrait, traitMedal, markSeal, candleMeter, candlePos, pushLayer, refreshLayers, signed, opinionBadge } from './core.js';
import { openOpinion } from './sheet.js';

const GROUP_ICON = { friendship: 'emblem-people', family: 'emblem-legacy', power: 'emblem-council', peace: 'piety', secret: 'emblem-plot', trait: 'seal' };
const VERDICT_CLASS = { yes: 'is-yes', unlikely: 'is-maybe', no: 'is-no', free: 'is-free', sure: 'is-free', scheme: 'is-maybe' };
const VERB = { gift: 'Одарить', praise: 'Похвалить', confide: 'Открыть душу', task: 'Дать поручение', appoint: 'Призвать в витан', oath: 'Призвать к клятве',
  rebuke: 'Упрекнуть', banish: 'Удалить от двора', reconcile: 'Предложить мир', ask_help: 'Просить серебра', ask_help_army: 'Просить войска', matchmake: 'Сватать',
  'trait.straight': 'Сказать в лицо', 'trait.bold': 'Выехать на ловы', 'trait.devout': 'Стоять всенощную', 'trait.industrious': 'Объехать удел',
  'sch.undermine': 'Начать замысел', 'sch.sway': 'Начать замысел', 'sch.find_secret': 'Начать замысел', 'sch.befriend': 'Начать замысел' };

function verdictPill(f) {
  if (!f) return h('span', { class: 'rp-verdict is-free' }, '…');
  const pct = f.verdict === 'unlikely' && f.chancePct != null ? ` ≈ ${f.chancePct} %` : '';
  return h('span', { class: `rp-verdict ${VERDICT_CLASS[f.verdict] || ''}` }, f.verdictRu + pct);
}

/** Открыть меню действий над персонажем target; focus — сразу подтверждение этого действия. */
export async function openActions(rp, target, { focus, self = false } = {}) {
  const api = rp.api;
  let c = await api.query('rp.character', { id: target });
  if (!c || c.error) return null;
  let me = await api.query('rp.character', {});
  const p = c.person;
  if (self || c.self) return openSelfActions(rp, c, focus);
  let groups = [], forecasts = {};
  const load = async () => {
    const q = await api.query('rp.interactions', { target }), fresh = {};
    const list = (q.groups || []).filter((g) => g.actions && g.actions.length);
    await Promise.all(list.flatMap((g) => g.actions.filter((a) => a.available).map(async (a) => {
      fresh[a.action] = await api.forecast('interaction', { action: a.action, target, arg: 0, hook: null });
    })));
    groups = list; forecasts = fresh;
  };
  await load();
  let close, showOff = false, active = groups.findIndex((g) => g.actions.some((a) => a.action === focus));
  if (active < 0) active = 0;

  const list = h('div', { class: 'rp-acts' });
  const tabs = h('div', { class: 'mk-tabs rp-tabs', role: 'tablist' });
  const render = () => {
    tabs.replaceChildren(...groups.map((g, i) => h('button', { class: `mk-tab${i === active ? ' is-active' : ''}`, role: 'tab', type: 'button', onclick: () => { active = i; render(); } },
      icon(GROUP_ICON[g.id] || 'seal', 'mk-i--16'), g.labelRu)));
    const g = groups[active];
    if (!g) { list.replaceChildren(h('p', { class: 'rp-note' }, 'С этим человеком у вас пока нет дел: он далеко от двора')); return; }
    // пустая вкладка не должна выглядеть сломанной: одна строка «почему пусто» (UAT F9)
    const none = !g.actions.some((a) => a.available) && !showOff ? h('p', { class: 'rp-note' }, 'Сейчас доступных дел нет. Отметьте «Показать недоступные» — там написано, почему.') : null;
    list.replaceChildren(...(none ? [none] : []), ...g.actions.filter((a) => a.available || showOff || a.action === 'matchmake').map((a) => actionRow(a, forecasts[a.action])),
      h('label', { class: 'rp-showoff' }, h('input', { type: 'checkbox', checked: showOff, onchange: (e) => { showOff = e.target.checked; render(); } }), 'Показать недоступные'));
  };
  const actionRow = (a, f) => {
    // Сватовство делается через «Сваху» (лист игры), а не здесь: строка ведёт туда, а не стоит запертой (UAT F7)
    if (a.action === 'matchmake' && !a.available) {
      const go = h('button', { class: 'rp-act', type: 'button' },
        h('span', { class: 'rp-act__top' }, h('b', { class: 'rp-act__name' }, a.labelRu), icon('seal', 'mk-i--16')),
        h('span', { class: 'rp-act__meta' }, h('span', { class: 'rp-act__why' }, 'Через Сваху: подберёт пару и скажет, согласятся ли')));
      go.addEventListener('click', () => { close(); document.dispatchEvent(new CustomEvent('rp:open-sheet', { detail: { sheet: 'matchmaker', target } })); });
      return go;
    }
    const row = h('button', { class: `rp-act${a.available ? '' : ' is-off'}`, type: 'button', disabled: !a.available },
      h('span', { class: 'rp-act__top' }, h('b', { class: 'rp-act__name' }, a.labelRu), a.available ? verdictPill(f) : h('span', { class: 'rp-verdict is-off' }, icon('lock', 'mk-i--16'))),
      h('span', { class: 'rp-act__meta' },
        a.costRu ? h('span', {}, icon(/престиж/.test(a.costRu) ? 'prestige' : 'gold', 'mk-i--16'), a.costRu) : null,
        a.cooldownRu ? h('span', {}, icon('hourglass', 'mk-i--16'), a.cooldownRu) : null,
        !a.available ? h('span', { class: 'rp-act__why' }, a.whyRu) : null),
      a.available && f && f.reasons && f.reasons.length && f.verdict !== 'free' ? h('span', { class: 'rp-act__reasons' },
        f.reasons.slice(0, 3).map((r) => h('span', { class: r.v > 0 ? 'mk-good' : r.v < 0 ? 'mk-bad' : '' }, r.textRu + (r.v && !/[+−-]\d+$/.test(r.textRu) ? ' ' + signed(r.v) : '')))) : null,
      (a.mark || (f && f.marks && f.marks[0])) ? h('span', { class: 'rp-act__mark' }, markSeal(a.mark || f.marks[0], { size: 24 }),
        h('i', {}, (a.mark || f.marks[0]).innerRu)) : null);
    // «Подорвать доверие» нужен третий — «в чьих глазах»: его спрашивает мастер замысла (20 §6.1)
    if (a.available) row.addEventListener('click', () => { if (rp.court && a.action === 'sch.undermine') { close(); rp.openSchemePick({ scheme: a.action, target }); } else openConfirm(rp, { a, f, c, me, target }); });
    return row;
  };
  const traits = h('div', { class: 'rp-acthead__traits' });
  const renderTraits = () => traits.replaceChildren(...[
    c.opinionOfPlayer ? opinionBadge(c.opinionOfPlayer.total, { zone: c.opinionOfPlayer.zone, onTap: (el) => openOpinion(api, p.id, me.person.id, el) }) : null,
    ...(c.traits || []).map((t) => h('span', { class: 'rp-chip' }, traitMedal(t, { size: 20 }), t.depthRu))].filter(Boolean));
  const sheet = h('section', { class: 'rp-sheet mk-vellum', 'data-screen': 'S19', 'aria-label': 'Действия: ' + p.name },
    h('span', { class: 'mk-bottomsheet__handle' }),
    h('header', { class: 'rp-acthead' }, portrait(p, { size: 's', round: true }),
      h('div', { class: 'rp-acthead__t' }, h('span', { class: 'rp-acthead__k' }, 'Действия'), h('h2', {}, p.name), h('p', {}, p.rankRu)),
      h('button', { class: 'rp-head__close', type: 'button', 'aria-label': 'Закрыть', onclick: () => close() }, icon('close'))),
    traits, tabs, h('div', { class: 'rp-sheet__body' }, list));
  renderTraits(); render();
  close = pushLayer(sheet, { kind: 'sheet', name: 'actions', refresh: async () => {
    const [c1, me1] = await Promise.all([api.query('rp.character', { id: target }), api.query('rp.character', {}), load()]);
    if (c1 && !c1.error) c = c1;
    if (me1 && !me1.error) me = me1;
    active = Math.max(0, Math.min(active, groups.length - 1));
    renderTraits(); render();
  } });
  if (focus) {
    const a = groups.flatMap((g) => g.actions).find((x) => x.action === focus && x.available);
    if (a) openConfirm(rp, { a, f: forecasts[a.action], c, me, target });
  }
  return sheet;
}

/** Подтверждение (S4): весь прогноз до решения. Смена суммы или поручения перерисовывает его по новому ответу хоста. */
export function openConfirm(rp, { a, f, c, me, target }) {
  const api = rp.api;
  f = f || { reasons: [], marks: [] };
  const verb = VERB[a.action] || a.labelRu;
  const sumOf = (n) => (f.sums || []).find((s) => s.gold === n);
  let close, useHook = false, seq = 0;
  // сумма по умолчанию — та, на которую хватает казны
  let arg = a.needsArg === 'gift_amount' ? ((f.sums || []).some((s) => s.ok) && !(sumOf(25) || {}).ok ? f.sums.find((s) => s.ok).gold : 25) : 0;
  const pick = async (n) => {
    arg = n; draw();
    const at = ++seq, r = await api.forecast('interaction', { action: a.action, target, arg: n, hook: null }).catch(() => null);
    if (at !== seq || !r || r.error || r.verdict === 'unknown') return;
    f = r; draw();
  };
  const seg = (label, opts) => h('div', { class: 'rp-seg', role: 'radiogroup', 'aria-label': label }, opts.map(([n, ru, gold]) => {
    const no = gold && sumOf(n) && !sumOf(n).ok;
    return h('button', { class: `rp-seg__b${n === arg ? ' is-on' : ''}`, type: 'button', role: 'radio', 'aria-checked': n === arg ? 'true' : 'false', disabled: !!no, onclick: () => pick(n) },
      gold ? icon('gold', 'mk-i--16') : null, ru, no ? h('small', { class: 'mk-btn__reason' }, /золот/i.test(sumOf(n).reasonRu || '') ? 'мало золота' : 'нельзя') : null);
  }));
  const go = async () => {
    const r = a.action.startsWith('sch.') ? await api.submit({ kind: 'start_scheme', scheme: a.action, target, third: null })
      : await api.submit({ kind: 'interact', action: a.action, target, arg, hook: useHook ? target : null });
    if (r.status === 'rejected') { rp.toast(r.reason || 'Сейчас нельзя', 'bad'); return; }
    close();
    rp.toast(a.action.startsWith('sch.') ? 'Замысел задуман: ' + a.labelRu.toLowerCase() + '. С ходом времени он появится в «Замыслах»' : f.verdict === 'no' ? 'Приказ отдан. Ответ придёт с гонцом' : 'Сделано: ' + a.labelRu.toLowerCase(), f.verdict === 'no' ? 'info' : 'good');
    await refreshLayers(); // лист человека и «Действия» под окном: новое расположение и новые отказы
    if (rp.court && rp.court.changed) rp.court.changed();
  };
  const parts = () => {
    const sum = a.needsArg === 'gift_amount' ? sumOf(arg) : null, short = sum && (f.sums || []).find((s) => !s.ok);
    const argRow = a.needsArg === 'gift_amount' ? seg('Сумма дара', [10, 25, 50, 100].map((n) => [n, String(n), true]))
      : a.needsArg === 'task_kind' ? seg('Поручение', ['Посольство', 'Объезд', 'Сыск'].map((n, i) => [i, n])) : null;
    const cd = f.candle;
    const candleRow = cd && (cd.burnFrom !== cd.burnTo || cd.from !== cd.to) ? h('div', { class: 'rp-conf__candle' },
      h('span', { class: 'rp-conf__k' }, 'Свеча души'),
      candleMeter({ level: cd.from, burnPermille: cd.burnFrom, labelRu: '' }, { compact: true, preview: { at: candlePos(cd.to, cd.burnTo), worse: candlePos(cd.to, cd.burnTo) > candlePos(cd.from, cd.burnFrom) } }),
      h('small', {}, candlePos(cd.to, cd.burnTo) > candlePos(cd.from, cd.burnFrom) ? 'прогорит' : 'станет легче')) : null;
    const hook = f.hook ? h('label', { class: `rp-hook${f.hook.available ? '' : ' is-off'}` },
      h('input', { type: 'checkbox', checked: useHook, disabled: !f.hook.available, onchange: (e) => { useHook = e.target.checked; } }),
      icon('lock', 'mk-i--16'), h('span', {}, f.hook.available ? 'Пустить в ход Услугу (+50)' : f.hook.textRu)) : null;
    // правило не пускает (не «откажет», а «нельзя») — кнопка погашена с той же причиной; у дара причина своя у каждой суммы
    const no = sum ? (sum.ok ? '' : sum.reasonRu || 'сейчас нельзя') : f.blocked && !a.needsArg ? f.blockedRu || f.verdictRu || 'сейчас нельзя' : '';
    const cost = sum ? `${sum.gold} золота` : Object.entries(f.cost || {}).map(([k, v]) => `${v} ${k === 'gold' ? 'золота' : k === 'prestige' ? 'престижа' : k}`).join(', ');
    const op = f.opinion, idle = !!(sum && sum.ok && op && sum.after === op.now); // память о даре хранят не все
    const gain = idle ? `к вам ${signed(op.now)} — дар этого не изменит` : sum && op ? `к вам ${signed(op.now)} → ${signed(sum.after)}${op.allianceNeed != null ? `; для союза нужно ${signed(op.allianceNeed)}` : ''}` : f.onSuccessRu && f.onSuccessRu !== '—' ? f.onSuccessRu : '';
    const cheaper = sum && sum.ok && !idle && (f.sums || []).find((s) => s.gold < sum.gold && s.ok && s.after === sum.after);
    const goBtn = h('button', { class: `mk-btn ${f.verdict === 'no' || idle ? 'mk-btn--secondary' : 'mk-btn--primary'} mk-btn--block`, type: 'button', disabled: !!no, onclick: go },
      no ? [h('span', {}, verb), h('span', { class: 'mk-btn__reason' }, no)] : f.verdict === 'no' ? verb + ' всё равно' : verb);
    return [
      h('span', { class: 'mk-bottomsheet__handle' }),
      h('header', { class: 'rp-conf__head' },
        h('div', { class: 'rp-conf__faces' }, portrait(me.person, { size: 'xs', round: true }), h('span', { class: 'rp-conf__arrow' }), portrait(c.person, { size: 'xs', round: true })),
        h('h2', {}, a.labelRu), h('p', {}, c.person.name + ' · ' + c.person.rankRu)),
      h('div', { class: `rp-conf__verdict ${VERDICT_CLASS[f.verdict] || ''}` },
        h('span', { class: 'rp-conf__vlabel' }, f.verdict === 'free' || f.verdict === 'sure' || f.verdict === 'scheme' ? '' : 'Согласится?'),
        h('b', {}, f.verdictRu || '—'), f.verdict === 'unlikely' && f.chancePct != null ? h('span', { class: 'rp-conf__pct' }, `≈ ${f.chancePct} %`) : null),
      argRow, cheaper ? h('p', { class: 'rp-note' }, `Столько же даст и дар в ${cheaper.gold} золота.`) : null, short ? h('p', { class: 'rp-note rp-conf__short' }, short.reasonRu) : null,
      f.reasons && f.reasons.length ? h('ul', { class: 'rp-why__list rp-conf__reasons' }, f.reasons.map((r) => h('li', { class: 'rp-why__row' }, h('span', {}, r.textRu),
        h('b', { class: r.v > 0 ? 'mk-good' : r.v < 0 ? 'mk-bad' : '' }, r.v ? signed(r.v) : ''))),
        f.score != null ? h('li', { class: 'rp-why__row is-total' }, h('span', {}, 'Итог'), h('b', {}, signed(f.score))) : null) : null,
      ...(f.marks || []).map((m) => h('div', { class: `rp-conf__mark ${m.mode === 'in' ? 'is-in' : 'is-against'}` }, markSeal(m, { size: 34 }),
        h('p', {}, h('b', {}, m.mode === 'in' ? 'В нраве' : m.cracks > 1 ? 'Против нрава — две трещины' : 'Против нрава — трещина'), h('br'), h('i', {}, m.innerRu)))),
      candleRow,
      h('dl', { class: 'rp-conf__out' },
        cost ? [h('dt', {}, 'Цена'), h('dd', { 'data-cost': '1' }, cost)] : null,
        gain ? [h('dt', { class: idle ? '' : 'mk-good' }, sum || f.verdict === 'free' || f.verdict === 'sure' ? 'Итог' : f.verdict === 'scheme' ? 'Если удастся' : 'Если согласится'), h('dd', { 'data-gain': '1' }, gain)] : null,
        f.onFailRu && f.onFailRu !== '—' ? [h('dt', { class: 'mk-bad' }, f.verdict === 'scheme' ? 'Если сорвётся' : 'Если откажет'), h('dd', {}, f.onFailRu)] : null),
      (f.remembers || []).length ? h('div', { class: 'rp-conf__mem' }, f.remembers.map((r) => h('span', { class: r.valence > 0 ? 'mk-good' : 'mk-bad' },
        portrait(r.person, { size: 'xs', round: true, cls: 'rp-portrait--tiny' }), `${r.person.name} запомнит: «${r.textRu}»`))) : null,
      hook,
      h('footer', { class: 'rp-conf__foot' }, goBtn, h('button', { class: 'mk-btn mk-btn--tertiary mk-btn--block', type: 'button', onclick: () => close() }, 'Отмена'))].filter(Boolean);
  };
  const body = h('section', { class: 'rp-sheet rp-conf mk-vellum', 'data-screen': 'S4-rp', 'aria-label': 'Подтверждение: ' + a.labelRu });
  const draw = () => body.replaceChildren(...parts());
  draw();
  close = pushLayer(body, { kind: 'sheet', name: 'confirm' });
  if (a.needsArg === 'gift_amount') pick(arg); // прогноз списка считан для суммы 0
  return body;
}

/** Свои дела по нраву (§6.3) — с листа правителя. */
async function openSelfActions(rp, c, focus) {
  const acts = c.actionsSelf || [];
  let close;
  const target = acts.find((a) => a.action === focus) || acts[0];
  const sheet = h('section', { class: 'rp-sheet mk-vellum', 'data-screen': 'S19-self' },
    h('span', { class: 'mk-bottomsheet__handle' }),
    h('header', { class: 'rp-acthead' }, h('div', { class: 'rp-acthead__t' }, h('h2', {}, 'Дела по нраву'), h('p', {}, 'Их нет у правителя с другим нравом')),
      h('button', { class: 'rp-head__close', type: 'button', 'aria-label': 'Закрыть', onclick: () => close() }, icon('close'))),
    h('div', { class: 'rp-sheet__body rp-acts' }, acts.map((a) => {
      const t = (c.traits || []).find((x) => x.id === a.trait);
      return h('div', { class: `rp-act rp-act--self${a === target ? ' is-focus' : ''}` }, h('span', { class: 'rp-act__top' }, t ? traitMedal(t, { size: 28 }) : null, h('b', { class: 'rp-act__name' }, a.labelRu)),
        t ? h('span', { class: 'rp-act__mark' }, h('i', {}, `${t.name} в вас: «${t.innerInRu || ''}»`)) : null);
    })));
  close = pushLayer(sheet, { kind: 'sheet', name: 'self-actions' });
  return sheet;
}
