// Малые звуки интерфейса, собранные из генераторов Web Audio: ни одного звукового файла.
//   stamp — печать ложится на воск (награда взята); coin — монета (уплата, золото в казну);
//   page — переворот листа (открыт лист); horn — рог (объявлена война).
// Подчиняются настройке звука: выключена музыка — молчат и они. Громкость — всегда ниже музыки: общий уровень
// берётся у музыки (js/music.js, тот же ползунок) и умножается на 0,5. Свой выключатель — «Ещё → Музыка → Звуки кнопок».
import { S, UI_KEY } from './app.js';

const QUIET = 0.5;             // доля от уровня музыки: звук кнопки не громче пьесы
const GAP = { stamp: 0.12, coin: 0.06, page: 0.18, horn: 2.5 }; // тот же звук не чаще, чем раз в столько секунд
let own = null;                // свой контекст, если музыка своего не завела
const last = {};
const stat = { played: {}, skipped: 0, level: 0 };

const director = () => (S.music && S.music.director) || null;
export const sfxOn = () => !(S.ui && S.ui.sfx === false);
export function setSfx(on) { S.ui.sfx = !!on; try { localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); } catch (e) { /* приватный режим */ } }

/** Уровень 0…1: ноль, если звук выключен. Всегда не больше уровня музыки. */
export function sfxLevel() {
  const d = director();
  if (!sfxOn() || !d || !d.prefs || !d.prefs.music) return 0;
  const v = Math.max(0, Math.min(1, Number(d.prefs.vol) || 0));
  return Math.pow(v, 1.6) * QUIET;
}

function context() {
  const d = director();
  if (d && d.ctx && d.ctx.state !== 'closed') return d.ctx;
  if (own && own.state !== 'closed') return own;
  const AC = window.AudioContext || window.webkitAudioContext;
  if (!AC) return null;
  try { own = new AC(); } catch (e) { own = null; }
  return own;
}

// ── Кирпичи: затухающий тон и полоса шума ──
function tone(ctx, out, { type = 'sine', f0, f1 = f0, t = 0, dur = 0.2, gain = 0.5, attack = 0.004 }) {
  const at = ctx.currentTime + t, o = ctx.createOscillator(), g = ctx.createGain();
  o.type = type;
  o.frequency.setValueAtTime(f0, at);
  if (f1 !== f0) o.frequency.exponentialRampToValueAtTime(Math.max(1, f1), at + dur);
  g.gain.setValueAtTime(0.0001, at);
  g.gain.linearRampToValueAtTime(gain, at + attack);
  g.gain.exponentialRampToValueAtTime(0.0001, at + dur);
  o.connect(g); g.connect(out);
  o.start(at); o.stop(at + dur + 0.03);
  return o;
}
let noiseBuf = null;
function noise(ctx, out, { t = 0, dur = 0.2, gain = 0.3, type = 'bandpass', f0 = 1000, f1 = f0, q = 0.8, attack = 0.01 }) {
  if (!noiseBuf || noiseBuf.sampleRate !== ctx.sampleRate) {
    noiseBuf = ctx.createBuffer(1, Math.round(ctx.sampleRate * 0.6), ctx.sampleRate);
    const d = noiseBuf.getChannelData(0);
    let seed = 867; // один и тот же шум при каждом запуске
    for (let i = 0; i < d.length; i++) { seed = (seed * 1664525 + 1013904223) >>> 0; d[i] = seed / 2147483648 - 1; }
  }
  const at = ctx.currentTime + t, src = ctx.createBufferSource(), flt = ctx.createBiquadFilter(), g = ctx.createGain();
  src.buffer = noiseBuf;
  flt.type = type; flt.Q.value = q;
  flt.frequency.setValueAtTime(f0, at);
  if (f1 !== f0) flt.frequency.exponentialRampToValueAtTime(f1, at + dur);
  g.gain.setValueAtTime(0.0001, at);
  g.gain.linearRampToValueAtTime(gain, at + attack);
  g.gain.exponentialRampToValueAtTime(0.0001, at + dur);
  src.connect(flt); flt.connect(g); g.connect(out);
  src.start(at); src.stop(at + dur + 0.03);
}

const VOICES = {
  // глухой удар печати и короткий хруст воска
  stamp(ctx, out) {
    tone(ctx, out, { type: 'sine', f0: 150, f1: 46, dur: 0.22, gain: 0.9 });
    tone(ctx, out, { type: 'triangle', f0: 320, f1: 110, dur: 0.07, gain: 0.35 });
    noise(ctx, out, { type: 'lowpass', f0: 1400, f1: 300, dur: 0.09, gain: 0.45, attack: 0.002 });
  },
  // звон монеты: два негармоничных обертона и отзвук второй монеты
  coin(ctx, out) {
    for (const [t, k] of [[0, 1], [0.075, 1.19]]) {
      tone(ctx, out, { type: 'sine', f0: 2090 * k, dur: 0.32, gain: 0.34, t });
      tone(ctx, out, { type: 'sine', f0: 3320 * k, dur: 0.2, gain: 0.2, t });
      tone(ctx, out, { type: 'triangle', f0: 5270 * k, dur: 0.07, gain: 0.1, t });
    }
  },
  // шелест листа: полоса шума, уходящая вверх
  page(ctx, out) {
    noise(ctx, out, { type: 'bandpass', f0: 700, f1: 3200, q: 0.7, dur: 0.24, gain: 0.5, attack: 0.05 });
    noise(ctx, out, { type: 'highpass', f0: 2500, dur: 0.1, gain: 0.14, t: 0.16, attack: 0.02 });
  },
  // рог: квинта, медленная атака, лёгкая дрожь, фильтр раскрывается и гаснет
  horn(ctx, out) {
    const at = ctx.currentTime, flt = ctx.createBiquadFilter(), g = ctx.createGain(), lfo = ctx.createOscillator(), lg = ctx.createGain();
    flt.type = 'lowpass'; flt.Q.value = 1.2;
    flt.frequency.setValueAtTime(260, at); flt.frequency.linearRampToValueAtTime(880, at + 0.35); flt.frequency.linearRampToValueAtTime(420, at + 1.3);
    g.gain.setValueAtTime(0.0001, at); g.gain.linearRampToValueAtTime(0.5, at + 0.16); g.gain.setValueAtTime(0.5, at + 0.85); g.gain.exponentialRampToValueAtTime(0.0001, at + 1.45);
    lfo.frequency.value = 5.2; lg.gain.value = 1.6; lfo.connect(lg);
    for (const [f, type] of [[146.8, 'sawtooth'], [220.2, 'sawtooth'], [73.4, 'triangle']]) {
      const o = ctx.createOscillator(); o.type = type;
      o.frequency.setValueAtTime(f * 0.94, at); o.frequency.linearRampToValueAtTime(f, at + 0.12); // рог «въезжает» в ноту
      lg.connect(o.frequency); o.connect(flt); o.start(at); o.stop(at + 1.5);
    }
    flt.connect(g); g.connect(out); lfo.start(at); lfo.stop(at + 1.5);
  },
};

/** Сыграть звук по имени. Молчит, если звук выключен, контекст не разрешён касанием или тот же звук только что был. */
export function sfx(name) {
  try {
    const level = sfxLevel(), voice = VOICES[name];
    stat.level = level;
    if (!voice || level <= 0) { stat.skipped++; return false; }
    const ctx = context();
    if (!ctx) { stat.skipped++; return false; }
    if (ctx.state === 'suspended') ctx.resume().catch(() => {});
    if (ctx.state !== 'running') { stat.skipped++; return false; } // без касания звук запрещён — не копим очередь
    const now = ctx.currentTime;
    if (last[name] != null && now - last[name] < (GAP[name] || 0.1)) return false;
    last[name] = now;
    const out = ctx.createGain(), limit = ctx.createDynamicsCompressor();
    out.gain.value = level * 0.55; // сумма голосов одного звука не выходит за уровень
    limit.threshold.value = -14; limit.ratio.value = 8; limit.attack.value = 0.002; limit.release.value = 0.12;
    out.connect(limit); limit.connect(ctx.destination);
    voice(ctx, out);
    setTimeout(() => { try { out.disconnect(); limit.disconnect(); } catch (e) { /* уже снят */ } }, 2200);
    stat.played[name] = (stat.played[name] || 0) + 1;
    return true;
  } catch (e) { return false; }
}

/** Для проверок: сколько раз что звучало и на каком уровне (уровень музыки — у S.music.director). */
export const sfxStats = () => ({ ...stat, played: { ...stat.played }, on: sfxOn(), names: Object.keys(VOICES) });
/** Один раз при запуске страницы (app.js main): ручки для проверок. */
export function initSfx() { S.sfx = sfx; S.sfxStats = sfxStats; S.sfxLevel = sfxLevel; }

/** Строка настроек: кладётся в лист «Ещё» рядом с музыкой. */
export const sfxSettingsHtml = () => `<section class="sec"><h3 class="sec__title">Звуки кнопок</h3>
  <p class="note">Печать, монета, шелест листа, рог войны. Всегда тише музыки. Если музыка выключена — молчат и они.</p>
  <button class="mk-btn mk-btn--block mk-btn--secondary" data-act="sfx-toggle" aria-pressed="${sfxOn()}"><span class="btn__label">Звуки кнопок: ${sfxOn() ? 'включены' : 'выключены'}<span class="mk-btn__reason">нажмите, чтобы ${sfxOn() ? 'выключить' : 'включить'}</span></span></button></section>`;
export const SFX_ACT = {
  async 'sfx-toggle'() { setSfx(!sfxOn()); if (sfxOn()) sfx('coin'); if (S.refreshSheet) await S.refreshSheet(); },
};
