// Звуковой движок: граф шин (10 §11.1), планировщик с упреждением, свёртка пространства, оффлайн-рендер.
// Шины: Music (фон, Великие моменты) и SFX (стингеры, печати) → мастер: ФВЧ (динамики телефона, 10 §11.3) →
// мягкий компрессор → лимитер (истинный пик ≤ −1 dBFS, 10 AU-12) → выход.
// Планировщик: ноты ставятся на время AudioContext за LOOKAHEAD секунд вперёд из таймера раз в 250 мс —
// никакой работы в каждом кадре, никаких setTimeout на ноту.

import { Voices, makeIR, SPACES } from './voices.js';

export const LOOKAHEAD = 1.6;
const MAX_VOICES = 28;

export class Engine {
  constructor(ctx, o = {}) {
    this.ctx = ctx;
    this.offline = !!o.offline;
    this.voices = new Voices(ctx);
    this.handles = new Set();
    this.irs = {};
    this.revs = {};
    this.stats = { scheduled: 0, skipped: 0, errors: 0, byVoice: {}, pieces: 0, lastError: '' };
    const out = ctx.createGain(); out.gain.value = 0.9;
    const lim = ctx.createDynamicsCompressor();
    lim.threshold.value = -6; lim.knee.value = 0; lim.ratio.value = 20; lim.attack.value = 0.002; lim.release.value = 0.12;
    const comp = ctx.createDynamicsCompressor();
    comp.threshold.value = -22; comp.knee.value = 12; comp.ratio.value = 2.5; comp.attack.value = 0.015; comp.release.value = 0.3;
    const hp = ctx.createBiquadFilter(); hp.type = 'highpass'; hp.frequency.value = 75; hp.Q.value = 0.6;
    this.master = ctx.createGain(); this.master.gain.value = 1;
    this.master.connect(hp); hp.connect(comp); comp.connect(lim); lim.connect(out); out.connect(ctx.destination);
    this.limiter = lim;
    this.music = ctx.createGain(); this.music.gain.value = 1;
    this.duck = ctx.createGain(); this.duck.gain.value = 1;
    this.music.connect(this.duck); this.duck.connect(this.master);
    this.sfx = ctx.createGain(); this.sfx.gain.value = 1;
    this.sfx.connect(this.master);
  }

  // Пространство: по одному свёрточному узлу на вид (зал, церковь, собор, поле), лениво; тишина на входе их не нагружает
  reverb(space, bus) {
    const k = SPACES[space] ? space : 'hall';
    const key = k + ':' + (bus === this.sfx ? 's' : 'm');
    if (!this.revs[key]) {
      if (!this.irs[k]) this.irs[k] = makeIR(this.ctx, k);
      const c = this.ctx.createConvolver();
      c.normalize = false;
      c.buffer = this.irs[k];
      c.connect(bus);
      this.revs[key] = c;
    }
    return this.revs[key];
  }

  /** Поставить пьесу на время when (секунды контекста). opt: { bus: 'music'|'sfx', gain } */
  play(piece, when, opt = {}) {
    const ctx = this.ctx;
    const busNode = opt.bus === 'sfx' ? this.sfx : this.music;
    const g = ctx.createGain(); g.gain.value = opt.gain == null ? 1 : opt.gain;
    const input = ctx.createGain();
    input.connect(g);
    g.connect(busNode);
    const sp = SPACES[piece.space] || SPACES.hall;
    const send = ctx.createGain(); send.gain.value = sp.wet;
    const rev = this.reverb(piece.space, busNode);
    g.connect(send); send.connect(rev);
    // «дальние» голоса (рог из долины): отдельная посылка в пространство
    const far = ctx.createGain(); far.gain.value = 1; far.connect(rev);
    const h = { piece, t0: when, idx: 0, g, far, bus: { input, wet: far }, srcs: [], end: when + piece.dur, stopped: false, stopAt: 0 };
    this.handles.add(h);
    this.stats.pieces++;
    this.pump(this.offline ? Infinity : undefined);
    return h;
  }

  /** Расставить ноты, чьё время наступает в пределах упреждения. Зовётся таймером раз в 250 мс. */
  pump(horizon) {
    const ctx = this.ctx;
    const now = ctx.currentTime;
    const hz = horizon == null ? now + LOOKAHEAD : horizon;
    for (const h of this.handles) {
      const evs = h.piece.events;
      while (h.idx < evs.length) {
        const ev = evs[h.idx];
        const t = h.t0 + ev.t;
        if (t > hz) break;
        h.idx++;
        if (h.stopped) continue;
        // опоздавшие короткие ноты (вкладка спала) — пропускаем, длинные линии — начинаем с «сейчас»
        if (!this.offline && t < now - 0.08 && ev.v !== 'line' && ev.v !== 'drone') { this.stats.skipped++; continue; }
        if (!this.offline && this.voices.active > MAX_VOICES && (ev.v === 'pluck' || ev.v === 'drum')) { this.stats.skipped++; continue; }
        try {
          const at = this.offline ? t : Math.max(t, now + 0.005);
          const s = this.voices.play(ev, at, h.bus);
          for (const x of s) h.srcs.push(x);
          this.stats.scheduled++;
          this.stats.byVoice[ev.i] = (this.stats.byVoice[ev.i] || 0) + 1;
        } catch (e) {
          this.stats.errors++; this.stats.lastError = String(e && e.message || e);
        }
      }
      if (!this.offline && ((h.idx >= evs.length && now > h.end + 2) || (h.stopped && now > h.stopAt + 0.3))) this.release(h);
    }
  }

  /** Плавно увести пьесу (переход состояния, 10 §5.6). */
  stop(h, fade = 2) {
    if (!h || h.stopped) return;
    const now = this.ctx.currentTime;
    h.stopped = true;
    h.stopAt = now + fade;
    for (const p of [h.g.gain, h.far.gain]) {
      p.cancelScheduledValues(now);
      p.setValueAtTime(p.value, now);
      p.linearRampToValueAtTime(0, now + fade);
    }
    for (const s of h.srcs) { try { s.stop(now + fade + 0.05); } catch (e) { /* уже остановлен */ } }
  }

  release(h) {
    this.handles.delete(h);
    try { h.g.disconnect(); h.far.disconnect(); } catch (e) { /* уже */ }
    h.srcs.length = 0;
  }

  setDuck(db, tau = 0.15) {
    const v = Math.pow(10, db / 20);
    this.duck.gain.setTargetAtTime(v, this.ctx.currentTime, tau);
  }
  setLevels(music, sfx) {
    const t = this.ctx.currentTime;
    this.music.gain.setTargetAtTime(music, t, 0.08);
    this.sfx.gain.setTargetAtTime(sfx, t, 0.08);
  }
}

/** Оффлайн-рендер пьес в AudioBuffer (проверка уровней, WAV для прослушивания). items: [{ piece, at, bus }] */
export async function renderOffline(OfflineCtx, items, seconds, sampleRate = 44100) {
  const ctx = new OfflineCtx(2, Math.ceil(seconds * sampleRate), sampleRate);
  const eng = new Engine(ctx, { offline: true });
  for (const it of items) eng.play(it.piece, it.at || 0.05, { bus: it.bus || 'music', gain: it.gain });
  const buf = await ctx.startRendering();
  return { buf, stats: { ...eng.stats, peakVoices: eng.voices.peak } };
}

/** Пик и среднеквадратичный уровень (dBFS) буфера. */
export function levels(buf) {
  let pk = 0, ss = 0, n = 0;
  for (let ch = 0; ch < buf.numberOfChannels; ch++) {
    const d = buf.getChannelData(ch);
    for (let i = 0; i < d.length; i++) { const a = Math.abs(d[i]); if (a > pk) pk = a; ss += d[i] * d[i]; n++; }
  }
  const db = (x) => (x > 0 ? 20 * Math.log10(x) : -Infinity);
  return { peakDb: db(pk), rmsDb: db(Math.sqrt(ss / Math.max(1, n))) };
}
