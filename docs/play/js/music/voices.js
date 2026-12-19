// Голоса синтеза (Web Audio). Физически мотивированные модели вместо сэмплов — прототип до живой записи (10 AU-15):
//   щипковые (лира, арфа, уд) — алгоритм Карплуса — Стронга, заранее посчитанный в буфер на каждую высоту;
//   хор и кантор — формантный синтез гласных (a, o, e, i, u) на «голосовом» спектре, несколько певцов с расстройкой;
//   плач (keen) — один женский голос без слов: те же гласные с формантами выше на ≈ 17 %, широкое вибрато и
//   скольжение между тонами — стилизация ирландского плача по умершему (10 §6.3) [C];
//   смычковые (кротта, тимпан, лира) — пила через формантные фильтры корпуса + шум смычка;
//   дудка — синус с обертонами и дыханием; рог и букина — пила с «раскрытием» фильтра и подъездом высоты;
//   рамочный барабан, удар щита, большой барабан — шумовой импульс + тон с падающей высотой;
//   колокол, ручной колокол, симандр — неармонические парциалы с затуханием.
// Пространство — свёртка с синтезированной импульсной характеристикой (зал, церковь, собор); считается заранее
// (Engine.warm), по одной за тик, и один свёрточный узел на пространство обслуживает обе шины.
// Ни одного сэмпла и ни одного внешнего файла; ничего «узнаваемо синтезаторного» (10 §1.3): фильтры и огибающие
// подобраны под акустические прототипы.

const VOWELS = { // мужские форманты (Гц), F1–F3 + «певческая форманта» ≈ 2,8 кГц
  a: [730, 1090, 2440, 2850],
  o: [500, 850, 2400, 2800],
  e: [480, 1720, 2450, 2900],
  i: [300, 2100, 2800, 3200],
  u: [330, 760, 2300, 2800],
};
const VG = [20, 18, 14, 10]; // усиление формант, дБ (резонансы тракта на 20–30 дБ над впадинами)
const VQ = [6, 8, 10, 6];

export const SPACES = {
  hall: { rt: 1.5, wet: 0.24, pre: 0.012, bright: 0.55 }, // деревянный зал, RT60 1,2–2,0 (10 §2.2, эпоха I)
  church: { rt: 1.8, wet: 0.3, pre: 0.02, bright: 0.45 }, // малая каменная церковь эпохи I: RT60 1,2–2,0 (10 §2.2)
  great: { rt: 5.5, wet: 0.45, pre: 0.035, bright: 0.4 }, // «пространство Святой Софии» (10 §3.5)
  field: { rt: 0.9, wet: 0.14, pre: 0.008, bright: 0.6 }, // поле, долина
};

export function makeIR(ctx, space) {
  const sp = SPACES[space] || SPACES.hall;
  const sr = ctx.sampleRate;
  const len = Math.floor(sr * Math.min(7, sp.rt * 1.25 + sp.pre));
  const buf = ctx.createBuffer(2, len, sr);
  let seed = 12345 + Math.floor(sp.rt * 1000);
  const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296 * 2 - 1; };
  for (let ch = 0; ch < 2; ch++) {
    const d = buf.getChannelData(ch);
    let y = 0;
    const pre = Math.floor(sp.pre * sr);
    for (let n = pre; n < len; n++) {
      const t = (n - pre) / sr;
      const env = Math.exp((-6.91 * t) / sp.rt);
      // хвост темнеет: однополюсный ФНЧ с убывающей частотой среза
      const a = Math.max(0.06, sp.bright * Math.exp(-t / (sp.rt * 0.45)));
      y += a * (rnd() - y);
      d[n] = y * env;
    }
    // ранние отражения
    for (let k = 0; k < 7; k++) {
      const n = pre + Math.floor((0.004 + 0.011 * k + 0.003 * ch) * sr * (1 + sp.rt / 4));
      if (n < len) d[n] += (k % 2 ? -1 : 1) * 0.5 * Math.pow(0.8, k);
    }
    // нормализация энергии
    let e = 0; for (let n = 0; n < len; n++) e += d[n] * d[n];
    const g = 1 / Math.sqrt(e + 1e-9) * 0.9;
    for (let n = 0; n < len; n++) d[n] *= g;
  }
  return buf;
}

// ── Карплус — Стронг: буфер струны на высоту ──
const PLUCK = {
  lyre: { t60: 1.7, bright: 0.7, pos: 0.18, s: 0.32, dur: 2.4, body: [[220, 4, 1.4], [540, 3, 1.8], [2800, -6, 0.7]] }, // жильная лира: тёмная, короткая
  harp: { t60: 3.6, bright: 0.92, pos: 0.12, s: 0.1, dur: 3.8, trim: 1.25, body: [[380, 3, 1.2], [1500, 2, 1.5]] }, // проволочная/жильная арфа: звон
  oud: { t60: 1.3, bright: 0.88, pos: 0.09, s: 0.25, dur: 2.0, trim: 1.7, body: [[180, 4, 1.6], [950, 4, 2.2], [3200, -4, 0.7]] }, // уд: плектр, носовой корпус
};
const KS_SR = 24000;

// Удары: f0→f1 — тон с падающей высотой; parts — [отношение, амплитуда, затухание с]; nf/nq/nd — шум удара.
const HITS = {
  frame: { len: 0.7, f0: 170, f1: 72, td: 0.22, nf: 260, nq: 1.1, nd: 0.12, slap: 0.35, ring: 190 },
  big: { len: 1.2, f0: 120, f1: 46, td: 0.5, nf: 140, nq: 1.4, nd: 0.25, slap: 0.2, ring: 110 },
  tap: { len: 0.25, f0: 420, f1: 380, td: 0.04, nf: 1900, nq: 2.2, nd: 0.045, slap: 0.6 },
  // щит: липовая доска с железным умбоном, удар древком (стена щитов) [C]
  shield: { len: 0.6, f0: 115, f1: 88, td: 0.12, nf: 640, nq: 2.0, nd: 0.07, slap: 0.5, base: 1, parts: [[430, 0.3, 0.1], [710, 0.3, 0.1], [1380, 0.12, 0.32]], jit: 0.03 },
  // бронзовый колокол, не настроенный (± 1,5 %), как средневековые: гул, прима, малая терция, квинта, номинал…
  bell: { len: 6, nf: 'f3', nq: 1, nd: 0.03, slap: 0.15, parts: [[0.5, 0.45, 5.5], [1, 0.55, 3.8], [1.19, 0.4, 3], [1.5, 0.22, 2.4], [2, 0.5, 2.2], [2.5, 0.18, 1.3], [2.66, 0.16, 1.2], [3.01, 0.12, 1], [4.07, 0.08, 0.7]] },
  bellbig: { len: 8, nf: 'f3', nq: 1, nd: 0.03, slap: 0.15, parts: [[0.5, 0.45, 7.7], [1, 0.55, 5.3], [1.19, 0.4, 4.2], [1.5, 0.22, 3.4], [2, 0.5, 3.1], [2.5, 0.18, 1.8], [2.66, 0.16, 1.7], [3.01, 0.12, 1.4], [4.07, 0.08, 1]] },
  // железный клёпаный колокол кельтского типа: глухой, короткий
  handbell: { len: 2.2, nf: 'f3', nq: 1, nd: 0.03, slap: 0.2, parts: [[1, 0.6, 1.3], [1.42, 0.35, 0.9], [2.05, 0.3, 0.6], [2.73, 0.2, 0.45], [3.41, 0.12, 0.3]] },
  // симандр — деревянное било: стук с неармоническими модами доски
  simantron: { len: 0.4, nf: 900, nq: 2, nd: 0.05, slap: 0.55, parts: [[0.5, 0.6, 0.12], [1.15, 0.35, 0.07], [1.95, 0.2, 0.045]], jit: 0.03 },
};
function bp(f, Q, sr) { // RBJ, полосовой с 0 дБ в пике
  const w = 2 * Math.PI * Math.min(f, sr * 0.45) / sr, al = Math.sin(w) / (2 * Q), a0 = 1 + al;
  return { b0: al / a0, b2: -al / a0, a1: -2 * Math.cos(w) / a0, a2: (1 - al) / a0 };
}

export class Voices {
  constructor(ctx) {
    this.ctx = ctx;
    this.cache = new Map();
    this.active = 0;
    this.peak = 0;
    this.byVoice = {};
    this.noiseBuf = this.makeNoise(2);
    this.wave = this.glottal();
  }
  makeNoise(sec) {
    const ctx = this.ctx;
    const b = ctx.createBuffer(1, Math.floor(ctx.sampleRate * sec), ctx.sampleRate);
    const d = b.getChannelData(0);
    let s = 987654321;
    for (let i = 0; i < d.length; i++) { s = (s * 1664525 + 1013904223) >>> 0; d[i] = s / 4294967296 * 2 - 1; }
    return b;
  }
  glottal() {
    // спектр голосовой щели: гармоники ~1/k^1.15 (≈ −7 дБ/окт), до 48 гармоник
    const n = 48, re = new Float32Array(n + 1), im = new Float32Array(n + 1);
    for (let k = 1; k <= n; k++) im[k] = Math.pow(k, -1.0) * (k % 2 ? 1 : 0.9);
    return this.ctx.createPeriodicWave(re, im, { disableNormalization: false });
  }
  count(v, d) { this.active += d; this.peak = Math.max(this.peak, this.active); this.byVoice[v] = (this.byVoice[v] || 0) + (d > 0 ? 1 : 0); }
  track(src, v) { this.count(v, 1); src.onended = () => this.count(v, -1); return src; }

  ksBuffer(inst, f) {
    const key = inst + ':' + f.toFixed(2);
    const hit = this.cache.get(key);
    if (hit) { this.cache.delete(key); this.cache.set(key, hit); return hit; }
    const P = PLUCK[inst];
    const sr = KS_SR;
    const len = Math.floor(sr * P.dur);
    const buf = this.ctx.createBuffer(1, len, sr);
    const y = buf.getChannelData(0);
    const D = sr / f - P.s; // задержка петли с поправкой на фазу усредняющего фильтра
    const rho = Math.pow(10, -3 / (f * P.t60)); // потери за период для T60
    // возбуждение: шумовой щипок, сглаженный (яркость) и с гребёнкой точки щипка
    const N = Math.max(2, Math.floor(D));
    let seed = Math.floor(f * 1000) + inst.length;
    const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296 * 2 - 1; };
    const ex = new Float32Array(N);
    let lp = 0;
    for (let i = 0; i < N; i++) { lp += P.bright * (rnd() - lp); ex[i] = lp; }
    const pp = Math.max(1, Math.floor(P.pos * N));
    for (let i = N - 1; i >= pp; i--) ex[i] -= ex[i - pp];
    let mean = 0; for (let i = 0; i < N; i++) mean += ex[i]; mean /= N;
    for (let i = 0; i < N; i++) y[i] = ex[i] - mean;
    for (let n = N; n < len; n++) {
      const pos = n - D;
      const i0 = Math.floor(pos), fr = pos - i0;
      const a = i0 >= 0 ? y[i0] : 0, b = i0 + 1 >= 0 && i0 + 1 < n ? y[i0 + 1] : 0;
      const c = i0 - 1 >= 0 ? y[i0 - 1] : 0;
      const x0 = a + fr * (b - a), x1 = c + fr * (a - c);
      y[n] = rho * ((1 - P.s) * x0 + P.s * x1);
    }
    // нормализация пика
    let pk = 0; for (let n = 0; n < len; n++) pk = Math.max(pk, Math.abs(y[n]));
    if (pk > 0) for (let n = 0; n < len; n++) y[n] /= pk;
    this.cache.set(key, buf);
    if (this.cache.size > 48) this.cache.delete(this.cache.keys().next().value);
    return buf;
  }

  // корпус инструмента: общий на пьесу (меньше узлов)
  body(bus, inst) {
    bus.bodies = bus.bodies || {};
    if (bus.bodies[inst]) return bus.bodies[inst];
    const ctx = this.ctx;
    let first = null, last = null;
    for (const [f, g, q] of PLUCK[inst].body) {
      const b = ctx.createBiquadFilter();
      b.type = g < 0 && f > 2000 ? 'highshelf' : 'peaking'; b.frequency.value = f; b.gain.value = g; b.Q.value = q;
      if (!first) first = b; else last.connect(b);
      last = b;
    }
    last.connect(bus.input);
    bus.bodies[inst] = first;
    return first;
  }

  pan(bus, p) {
    if (!p || !this.ctx.createStereoPanner) return bus.input;
    bus.pans = bus.pans || {};
    const k = Math.round(p * 10);
    if (!bus.pans[k]) { const n = this.ctx.createStereoPanner(); n.pan.value = k / 10; n.connect(bus.input); bus.pans[k] = n; }
    return bus.pans[k];
  }

  /** Сыграть событие пьесы в момент t (секунды контекста). bus = { input, wet } — вход пьесы. */
  play(ev, t, bus) {
    switch (ev.v) {
      case 'pluck': return this.pluck(ev, t, bus);
      case 'line': return this.line(ev, t, bus);
      case 'drone': return this.drone(ev, t, bus);
      case 'horn': return this.horn(ev, t, bus);
      case 'drum': return this.drum(ev, t, bus);
      case 'bell': return this.bell(ev, t, bus);
      default: return [];
    }
  }

  pluck(ev, t, bus) {
    const ctx = this.ctx;
    const src = ctx.createBufferSource();
    src.buffer = this.ksBuffer(ev.i, ev.f);
    const g = ctx.createGain();
    const amp = (ev.g || 0.5) * 1.5 * (PLUCK[ev.i].trim || 1);
    g.gain.setValueAtTime(amp, t);
    const P = PLUCK[ev.i];
    const end = t + Math.min(P.dur, Math.max(0.2, ev.d || P.dur));
    // глушение пальцем: мягкий спад после длительности ноты
    if (ev.damp || (ev.d && ev.d < P.dur - 0.3)) g.gain.setTargetAtTime(0, end - 0.05, ev.damp ? 0.05 : 0.12);
    src.connect(g);
    const body = this.body(bus, ev.i);
    if (ev.pan && ctx.createStereoPanner) { const p = ctx.createStereoPanner(); p.pan.value = ev.pan; g.connect(p); p.connect(body); } else g.connect(body);
    src.start(t);
    src.stop(Math.min(t + P.dur, end + 0.6));
    this.track(src, ev.i);
    return [src];
  }

  // Линия: хор / кантор / исон / смычковая лира / дудка. Одни генераторы на всю фразу, высоты и гласные автоматизируются.
  line(ev, t0, bus, droneMode = false) {
    const ctx = this.ctx;
    const notes = ev.notes;
    if (!notes || !notes.length) return [];
    const kind = ev.i;
    const vocal = kind === 'choir' || kind === 'cantor' || kind === 'ison' || kind === 'keen';
    const fk = kind === 'keen' ? 1.17 : 1; // женский тракт короче: форманты выше
    const shift = t0 - ev.t; // ноты даны во времени пьесы
    const T = (x) => x + shift;
    const start = T(notes[0].t), last = notes[notes.length - 1];
    const end = T(last.t + last.d);
    const out = ctx.createGain();
    out.gain.value = 0;
    const srcs = [];
    let head; // вход тембрального тракта
    if (vocal) {
      // тракт: ФВЧ → ФНЧ → 4 резонанса (пиковые фильтры каскадом, как полюса голосового тракта)
      const hp = ctx.createBiquadFilter(); hp.type = 'highpass'; hp.frequency.value = 85; hp.Q.value = 0.6;
      const lp = ctx.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.value = kind === 'ison' ? 1800 : kind === 'keen' ? 4200 : 3600; lp.Q.value = 0.5;
      hp.connect(lp);
      let prev = lp;
      const fm = [];
      const v0 = VOWELS[notes[0].vow] || VOWELS.a;
      for (let k = 0; k < 4; k++) {
        const b = ctx.createBiquadFilter(); b.type = 'peaking'; b.frequency.value = v0[k] * fk; b.gain.value = VG[k] - (kind === 'ison' ? 3 : 0); b.Q.value = VQ[k];
        prev.connect(b); prev = b; fm.push(b);
      }
      prev.connect(out);
      head = hp;
      let lastV = notes[0].vow;
      for (const n of notes) {
        if (n.vow && n.vow !== lastV) { const F = VOWELS[n.vow] || VOWELS.a; fm.forEach((b, k) => b.frequency.setTargetAtTime(F[k] * fk, T(n.t) - 0.02, 0.035)); lastV = n.vow; }
      }
    } else if (kind === 'flute') {
      const lp = ctx.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.value = 5000;
      lp.connect(out);
      head = lp;
    } else {
      // смычковые: корпус (пиковые) + лёгкий ФНЧ
      const lp = ctx.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.value = kind === 'lyra' ? 3000 : 2400; lp.Q.value = 0.7;
      const b1 = ctx.createBiquadFilter(); b1.type = 'peaking'; b1.frequency.value = 290; b1.gain.value = 6; b1.Q.value = 1.6;
      const b2 = ctx.createBiquadFilter(); b2.type = 'peaking'; b2.frequency.value = 1100; b2.gain.value = 5; b2.Q.value = 1.8;
      const b3 = ctx.createBiquadFilter(); b3.type = 'peaking'; b3.frequency.value = 2600; b3.gain.value = 3; b3.Q.value = 2;
      const hp = ctx.createBiquadFilter(); hp.type = 'highpass'; hp.frequency.value = 110;
      hp.connect(lp); lp.connect(b1); b1.connect(b2); b2.connect(b3); b3.connect(out);
      head = hp;
    }
    // генераторы
    const singers = vocal ? Math.max(1, ev.n || (kind === 'cantor' || kind === 'keen' ? 1 : 3)) : kind === 'flute' ? 1 : 2;
    const vibDepth = kind === 'keen' ? 32 : kind === 'cantor' ? 22 : kind === 'choir' ? 13 : kind === 'ison' ? 6 : kind === 'lyra' ? 14 : kind === 'flute' ? 10 : 5;
    const amp = (ev.g || 0.5) * (vocal ? 0.075 / Math.sqrt(singers) : kind === 'flute' ? 0.32 : 0.11);
    for (let s = 0; s < singers; s++) {
      const o = ctx.createOscillator();
      if (vocal) o.setPeriodicWave(this.wave); else if (kind === 'flute') o.type = 'sine'; else o.type = 'sawtooth';
      const det = singers > 1 ? (s - (singers - 1) / 2) * (vocal ? 7 : 6) + (Math.sin(s * 12.9898) * 3) : 0;
      o.detune.value = det;
      const off = vocal && singers > 1 ? Math.abs(Math.sin(s * 78.233)) * 0.03 : 0;
      o.frequency.setValueAtTime(notes[0].f, start - 0.05);
      for (const n of notes) o.frequency.setTargetAtTime(n.f, T(n.t) + off - 0.01, kind === 'keen' ? 0.09 : vocal ? 0.03 : kind === 'flute' ? 0.012 : 0.02);
      // вибрато (с задержкой у инструментов)
      const lfo = ctx.createOscillator(); lfo.frequency.value = 4.6 + 0.9 * Math.abs(Math.sin(s * 3.7 + 1));
      const lg = ctx.createGain(); lg.gain.value = 0;
      lg.gain.setValueAtTime(0, start);
      lg.gain.linearRampToValueAtTime(vibDepth, start + (vocal ? 0.5 : 0.8));
      lfo.connect(lg); lg.connect(o.detune);
      const sg = ctx.createGain(); sg.gain.value = 1;
      o.connect(sg); sg.connect(head);
      if (kind === 'flute') {
        // 2-я и 3-я гармоники (деревянная дудка: почти синус)
        for (const [mult, gg] of [[2, 0.18], [3, 0.05]]) {
          const h = ctx.createOscillator(); h.type = 'sine';
          h.frequency.setValueAtTime(notes[0].f * mult, start - 0.05);
          for (const n of notes) h.frequency.setTargetAtTime(n.f * mult, T(n.t) - 0.01, 0.012);
          lg.connect(h.detune);
          const hg = ctx.createGain(); hg.gain.value = gg; h.connect(hg); hg.connect(head);
          h.start(start - 0.05); h.stop(end + 0.5); srcs.push(h);
        }
      }
      o.start(start - 0.05); o.stop(end + 0.6); lfo.start(start - 0.05); lfo.stop(end + 0.6);
      srcs.push(o, lfo);
    }
    // шум: дыхание дудки, смычок, придыхание певцов
    if (kind === 'flute' || kind === 'bowed' || kind === 'lyra' || vocal) {
      const nz = ctx.createBufferSource(); nz.buffer = this.noiseBuf; nz.loop = true;
      const bp = ctx.createBiquadFilter(); bp.type = 'bandpass';
      bp.frequency.value = kind === 'flute' ? notes[0].f * 2 : vocal ? 2500 : 3200; bp.Q.value = kind === 'flute' ? 3 : 0.8;
      if (kind === 'flute') for (const n of notes) bp.frequency.setTargetAtTime(n.f * 2, T(n.t), 0.02);
      const ng = ctx.createGain(); ng.gain.value = kind === 'flute' ? 0.09 : vocal ? 0.025 : 0.04;
      nz.connect(bp); bp.connect(ng); ng.connect(head);
      nz.start(start - 0.05, Math.random() * 1.5); nz.stop(end + 0.6); srcs.push(nz);
    }
    // огибающая: вступление, артикуляция слогов/смычка, паузы внутри линии, затухание
    const G = out.gain;
    const att = vocal ? 0.12 : kind === 'flute' ? 0.05 : droneMode ? 1.2 : 0.14;
    G.setValueAtTime(0, start - 0.05);
    G.linearRampToValueAtTime(amp, start + att);
    for (let i = 1; i < notes.length; i++) {
      const p = notes[i - 1], n = notes[i];
      const gap = n.t - (p.t + p.d);
      const at = T(n.t);
      if (gap > 0.12) {
        G.setTargetAtTime(0, T(p.t + p.d) - 0.02, 0.05);
        G.setTargetAtTime(amp, at - 0.01, att / 2.5);
      } else if (!droneMode) {
        // слог / новый штрих: короткий провал
        G.setTargetAtTime(amp * (vocal ? 0.72 : kind === 'flute' ? 0.55 : 0.65), at - 0.03, 0.012);
        G.setTargetAtTime(amp, at + 0.01, vocal ? 0.05 : 0.03);
      }
    }
    G.setTargetAtTime(0, end - 0.05, vocal ? 0.12 : 0.09);
    // выход: панорама, сухой + влажный (дальние голоса — больше зала)
    let dst = out;
    if (ev.pan && ctx.createStereoPanner) { const p = ctx.createStereoPanner(); p.pan.value = ev.pan; out.connect(p); dst = p; }
    dst.connect(bus.input);
    this.track(srcs[0], kind);
    return srcs;
  }

  drone(ev, t, bus) {
    // бурдон: длинная линия на каждом тоне, медленное «дыхание» громкости
    const all = [];
    const inst = ev.i === 'ison' ? 'ison' : ev.i === 'choir' ? 'choir' : ev.i === 'lyra' ? 'lyra' : 'bowed';
    (ev.ms || []).forEach((m, k) => {
      const f = ev.fs[k];
      const notes = [{ t: ev.t, m, f, d: ev.d, vow: ev.vow || (inst === 'ison' ? 'o' : 'u') }];
      const e2 = { ...ev, i: inst, notes, g: (ev.g || 0.2) * (k ? 0.7 : 1), n: inst === 'choir' || inst === 'ison' ? 2 : undefined };
      all.push(...this.line(e2, t, bus, true));
    });
    return all;
  }

  // Рог / букина: аддитивный синтез в буфер на высоту (≈ 15 гармоник, без узлов-фильтров на каждую ноту):
  // подъезд высоты на атаке, «раскрытие» тембра (наклон спектра от тёмного к яркому), резонанс раструба, выдох.
  hornBuffer(kind, f, far) {
    const key = 'horn:' + kind + ':' + f.toFixed(1) + (far ? ':far' : '');
    const hit = this.cache.get(key);
    if (hit) return hit;
    const sr = this.ctx.sampleRate;
    const buk = kind === 'bukina';
    const len = Math.floor(sr * 3.2);
    const buf = this.ctx.createBuffer(1, len, sr);
    const y = buf.getChannelData(0);
    const fc = buk ? 1150 : 620; // резонанс раструба
    const top = (far ? 0.6 : 1) * (buk ? 4200 : 2600);
    const K = Math.max(1, Math.min(18, Math.floor(top / f)));
    const res = [];
    for (let k = 1; k <= K; k++) { const fk = f * k; res.push(1 + 1.2 * Math.exp(-Math.pow((fk - fc) / (fc * 0.55), 2))); }
    let ph = 0;
    let seed = Math.floor(f * 31);
    const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296 * 2 - 1; };
    const c = bp(buk ? 2200 : 1300, 1, sr);
    let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
    for (let n = 0; n < len; n++) {
      const t = n / sr;
      const fr = f * (1 - 0.045 * Math.exp(-t / 0.025));
      ph += 2 * Math.PI * fr / sr;
      // наклон спектра: тёмная атака → яркое «раскрытие» к 60 мс → чуть мягче в протяжке
      const p = t < 0.06 ? 2.6 - 1.4 * (t / 0.06) : 1.2 + 0.35 * (1 - Math.exp(-(t - 0.06) / 0.25));
      let v = 0;
      for (let k = 1; k <= K; k++) v += Math.sin(ph * k) * res[k - 1] / Math.pow(k, p);
      const env = Math.min(1, t / 0.05) * (0.85 + 0.15 * Math.exp(-t / 0.2)) * (1 + 0.02 * Math.sin(2 * Math.PI * 4.5 * t) * Math.min(1, t));
      // выдох на атаке
      const nzv = rnd() * 0.35 * Math.exp(-t / 0.03) * Math.min(1, t / 0.01);
      const o = c.b0 * nzv + c.b2 * x2 - c.a1 * y1 - c.a2 * y2; x2 = x1; x1 = nzv; y2 = y1; y1 = o;
      y[n] = v * env + o;
    }
    let pk = 0; for (let n = 0; n < len; n++) pk = Math.max(pk, Math.abs(y[n]));
    for (let n = 0; n < len; n++) y[n] /= pk || 1;
    this.cache.set(key, buf);
    if (this.cache.size > 96) this.cache.delete(this.cache.keys().next().value);
    return buf;
  }

  horn(ev, t, bus) {
    const ctx = this.ctx;
    const src = ctx.createBufferSource();
    src.buffer = this.hornBuffer(ev.i, ev.f, !!ev.far);
    const d = Math.max(0.25, Math.min(3, ev.d || 1));
    const g = ctx.createGain();
    const amp = (ev.g || 0.4) * 0.5;
    g.gain.setValueAtTime(amp, t);
    g.gain.setTargetAtTime(0, t + d - 0.04, 0.06);
    src.connect(g);
    let dst = g;
    if (ev.pan && ctx.createStereoPanner) { const p = ctx.createStereoPanner(); p.pan.value = ev.pan; g.connect(p); dst = p; }
    dst.connect(bus.input);
    if (ev.far && bus.wet) dst.connect(bus.wet);
    src.start(t); src.stop(t + d + 0.4);
    this.track(src, ev.i);
    return [src];
  }

  // Удары и колокола считаются один раз в буфер (обычный JS, без узлов на каждый удар): дёшево для телефона.
  hitBuffer(kind, f, variant) {
    const key = 'hit:' + kind + ':' + (f ? f.toFixed(1) : '') + ':' + variant;
    const hit = this.cache.get(key);
    if (hit) return hit;
    const sr = this.ctx.sampleRate;
    const P = HITS[kind];
    const len = Math.floor(sr * P.len);
    const buf = this.ctx.createBuffer(1, len, sr);
    const y = buf.getChannelData(0);
    let seed = 1013 + variant * 7919 + Math.floor((f || 1) * 13);
    const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296 * 2 - 1; };
    const jit = () => 1 + rnd() * (P.jit || 0.015);
    // тон с падающей высотой (мембрана, удар по щиту)
    if (P.f0) {
      let ph = 0;
      const td = P.td * jit();
      for (let n = 0; n < len; n++) {
        const t = n / sr;
        const fr = P.f1 + (P.f0 - P.f1) * Math.exp(-t / (td * 0.25));
        ph += 2 * Math.PI * fr / sr;
        const env = Math.min(1, t / 0.003) * Math.exp(-t / (td / 3));
        y[n] += Math.sin(ph) * env;
      }
    }
    // парциалы (колокол, било, дерево щита)
    for (const [ratio, a, d] of P.parts || []) {
      const fr = (f || P.base) * ratio * jit();
      const w = 2 * Math.PI * fr / sr;
      const tau = d / 4;
      const nmax = Math.min(len, Math.floor(sr * d * 1.6));
      for (let n = 0; n < nmax; n++) { const t = n / sr; y[n] += a * Math.min(1, t / 0.002) * Math.exp(-t / tau) * Math.sin(w * n); }
    }
    // шум удара через полосовой фильтр (+ «звон» мембраны выше 300 Гц — слышно в динамике телефона, 10 §11.3)
    if (P.nf) {
      const nf = P.nf === 'f3' ? (f || 400) * 3 : P.nf;
      const c1 = bp(nf, P.nq, sr), c2 = P.ring ? bp(P.ring * 2.3, 3, sr) : null;
      let x1 = 0, x2 = 0, y1 = 0, y2 = 0, u1 = 0, u2 = 0, v1 = 0, v2 = 0;
      const nmax = Math.min(len, Math.floor(sr * (P.nd * 4 + 0.05)));
      for (let n = 0; n < nmax; n++) {
        const t = n / sr;
        const x = rnd() * Math.exp(-t / (P.nd / 3));
        const o = c1.b0 * x + c1.b2 * x2 - c1.a1 * y1 - c1.a2 * y2;
        x2 = x1; x1 = x; y2 = y1; y1 = o;
        let r = 0;
        if (c2) { r = c2.b0 * o + c2.b2 * u2 - c2.a1 * v1 - c2.a2 * v2; u2 = u1; u1 = o; v2 = v1; v1 = r; }
        y[n] += o * P.slap * 1.6 + r * 0.6;
      }
    }
    this.cache.set(key, buf);
    if (this.cache.size > 96) this.cache.delete(this.cache.keys().next().value);
    return buf;
  }

  drum(ev, t, bus) { return this.hit(ev, t, bus, ev.i, null, 0.5); }
  bell(ev, t, bus) {
    const kind = ev.i === 'bell' && ev.big ? 'bellbig' : ev.i;
    return this.hit(ev, t, bus, kind, ev.f, 0.3);
  }
  hit(ev, t, bus, kind, f, scale) {
    const ctx = this.ctx;
    if (!HITS[kind]) return [];
    const variant = kind === 'bell' || kind === 'bellbig' ? 0 : Math.floor(Math.random() * 4);
    const src = ctx.createBufferSource();
    src.buffer = this.hitBuffer(kind, f, variant);
    const g = ctx.createGain(); g.gain.value = (ev.g || 0.5) * scale;
    src.connect(g);
    let dst = g;
    if (ev.pan && ctx.createStereoPanner) { const p = ctx.createStereoPanner(); p.pan.value = ev.pan; g.connect(p); dst = p; }
    dst.connect(bus.input);
    src.start(t);
    this.track(src, ev.i);
    return [src];
  }
}
