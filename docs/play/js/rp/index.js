// Ролевой слой интерфейса (поток rp/ui, `18` §15): одна точка входа для игры (js/app.js) и для стенда фикстур (rp.html).
//
//   const rp = await createRp({ host, mode: 'live' | 'fixture' });
//   if (rp.available) { rp.openCharacter(id); rp.openEvent(instance); … }
//
// В живом режиме все данные — виды `rp.*` и прогнозы SimHost по договору `18` §18.5–§18.8; если сборка симуляции
// ролевого модуля ещё не знает (вид отвечает ошибкой), available = false, и игра показывает прежние листы.
import { createApi } from './api.js';
import { h, portrait, candleMeter, stone, opinionBadge, toast, setToastSink, closeAll, closeTop, layers, setRoot } from './core.js';
import { openCharacter, openOpinion } from './sheet.js';
import { openIntro, openVow } from './intro.js';
import { openEvent } from './event.js';
import { openActions } from './actions.js';
import { openWeb } from './web.js';
import { openSchemes } from './schemes.js';
import { openSchemePick } from './schemepick.js';
import { openAnnals } from './annals.js';
import { openWhoNow } from './succession.js';

export async function createRp({ host, mode = 'live', fixturesUrl, toastSink, root, plateFor } = {}) {
  const api = await createApi({ host, mode, fixturesUrl });
  if (toastSink) setToastSink(toastSink);
  if (root) setRoot(root);
  const available = await api.probe();
  let player = null;
  const rp = {
    api, mode, available, plateFor,
    toast,
    playerId: () => player,
    async refreshPlayer() { const c = await api.query('rp.character', {}); if (c && !c.error) player = c.person.id; return c; },
    openCharacter: (id) => openCharacter(rp, id),
    openOpinion: (a, b, anchor) => openOpinion(api, a, b, anchor),
    openIntro: (o) => openIntro(rp, o),
    openVow: (o) => openVow(rp, o),
    openEvent: (instance, o) => openEvent(rp, instance, o),
    openActions: (target, o) => openActions(rp, target, o),
    openWeb: (id) => openWeb(rp, id),
    openSchemes: () => openSchemes(rp),
    openSchemePick: (o) => openSchemePick(rp, o),
    /** Крючки листа «Двор» (js/menus/court.js) — ставит игра; на стенде rp.html их нет. */
    court: null,
    openAnnals: (o) => openAnnals(rp, o),
    openWhoNow: (o) => openWhoNow(rp, o),
    closeAll, closeTop, layers,
    /** Портрет правителя для HUD: медальон, свеча и камень; тап — свой лист. */
    async hudPortrait(el) {
      const c = await rp.refreshPlayer();
      if (!c || c.error) return;
      el.replaceChildren(portrait(c.person, { size: 'xs', round: true }), c.integrity ? stone(c.integrity, { size: 14 }) : '',
        c.candle ? candleMeter(c.candle, { compact: true }) : '');
      el.dataset.level = c.candle ? c.candle.level : 0;
      el.setAttribute('aria-label', `${c.person.name}: лист правителя. Свеча — ${c.candle ? c.candle.labelRu : ''}`);
    },
    /** «Круг короля» (`18` §8.5) — лента лиц под HUD; тап — лист персонажа. */
    async courtStrip(el) {
      const q = await api.query('rp.court_circle', {});
      if (!q || q.error) { el.hidden = true; return; }
      el.hidden = false;
      el.replaceChildren(...(q.circle || []).map((c) => h('button', { class: `rp-circle__p rp-circle__p--${c.zone || 'neutral'}${c.newFace ? ' is-new' : ''}${c.plots ? ' is-plot' : ''}`,
        type: 'button', 'aria-label': `${c.person.name}: ${c.tagRu}`, onclick: () => rp.openCharacter(c.person.id) },
        portrait(c.person, { size: 'xs', round: true }), h('span', { class: 'rp-circle__name' }, c.person.name))));
    },
    /** Ответ Advance (`18` §18.8): rpToasts — тостами, rpEvents — окнами S13R по очереди. Возвращает true, если открыто окно. */
    onAdvance(st, { pause } = {}) {
      for (const t of st.rpToasts || []) toast(t.textRu, t.kind === 'refused' ? 'bad' : t.kind === 'memory' ? 'info' : 'good');
      const evs = st.rpEvents || [];
      if (!evs.length) return false;
      if (pause) pause();
      const next = (i) => { if (i < evs.length) openEvent(rp, evs[i].instance, { onDone: () => next(i + 1) }); };
      next(0);
      return true;
    },
  };
  api.on((ev) => rp.onAdvance(ev));
  if (available) await rp.refreshPlayer();
  return rp;
}

export { opinionBadge };
