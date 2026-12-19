// Звуковой движок: граф шин (10 §11.1), планировщик с упреждением, свёртка пространства, оффлайн-рендер.
// Шины: Music (фон, Великие моменты) и SFX (стингеры, печати) → мастер: ФВЧ (динамики телефона, 10 §11.3) →
// мягкий компрессор → лимитер (истинный пик ≤ −1 dBFS, 10 AU-12) → выход.
// Планировщик: ноты ставятся на время AudioContext за LOOKAHEAD секунд вперёд из таймера раз в 250 мс —
// никакой работы в каждом кадре, никаких setTimeout на ноту.
// Пространство: по одному свёрточному узлу на вид (зал, церковь, собор, поле), общему для шин Music и SFX. Чтобы
// громкость и приглушение шины действовали и на её «хвост», уровень шины — управляющий сигнал (постоянный источник
// → усиление), он ведёт и сухой тракт, и посылки шины в общие свёртки. Импульсные характеристики считаются заранее,
// по одной за тик после включения звука (warm), а не внутри первой пьесы.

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
    // управляющий сигнал 1.0 → уровень шины (setLevels) → [приглушение у музыки] → усиления сухого тракта и посылок
    const one = ctx.createConstantSource ? ctx.createConstantSource() : ctx.createBufferSource();
    if (!ctx.createConstantSource) { const b = ctx.createBuffer(1, 128, ctx.sampleRate); b.getChannelData(0).fill(1); one.buffer = b; one.loop = true; }
    else one.offset.value = 1;
    one.start(0);
    this.one = one;
    this.lvlM = ctx.createGain(); this.lvlM.gain.value = 1; // уровень музыки
    this.duck = ctx.createGain(); this.duck.gain.value = 1; // приглушение музыки под Весть и знаки
    this.lvlS = ctx.createGain(); this.lvlS.gain.value = 1; // уровень SFX
    one.connect(this.lvlM); this.lvlM.connect(this.duck); one.connect(this.lvlS);
    this.ctlM = this.duck; this.ctlS = this.lvlS;
    // шины: вход пьес (сухой тракт) — усиление 0 + управляющий сигнал шины
    this.music = this.ctlGain(this.ctlM); this.music.connect(this.master);
    this.sfx = this.ctlGain(this.ctlS); this.sfx.connect(this.master);
    this.sends = { m: {}, s: {} }; // посылки шин в общие свёртки, по пространству
  }

  ctlGain(ctl) { const g = this.ctx.createGain(); g.gain.value = 0; ctl.connect(g.gain); return g; }

  // общий свёрточный узел пространства; без готовой характеристики — считаем на месте (оффлайн-рендер и запасной путь)
  conv(k) {
    if (!this.revs[k]) {
      if (!this.irs[k]) this.irs[k] = makeIR(this.ctx, k);
      const c = this.ctx.createConvolver();
      c.normalize = false;
      c.buffer = this.irs[k];
      c.connect(this.master);
      this.revs[k] = c;
    }
    return this.revs[k];
  }
  /** Подготовить одно ещё не готовое пространство (зовётся из таймера после включения звука). true — всё готово. */
  warm() {
    for (const k of Object.keys(SPACES)) if (!this.revs[k]) { this.conv(k); return false; }
    return true;
  }
  // посылка шины в пространство: её уровень — тот же управляющий сигнал, что у сухого тракта шины
  reverb(space, bus) {
    const k = SPACES[space] ? space : 'hall';
    const b = bus === this.sfx ? 's' : 'm';
    if (!this.sends[b][k]) {
      const g = this.ctlGain(b === 's' ? this.ctlS : this.ctlM);
      g.connect(this.conv(k));
      this.sends[b][k] = g;
    }
    return this.sends[b][k];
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
    this.lvlM.gain.setTargetAtTime(music, t, 0.08);
    this.lvlS.gain.setTargetAtTime(sfx, t, 0.08);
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
