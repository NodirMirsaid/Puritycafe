// Музыкальная теория прототипа (10 §2–3): строй, лады, генерация мелодий и распевов. Чистые функции без Web Audio —
// проверяются в node (docs/play/check-music.js). Всё сочинение — оригинальное, по правилам ладов традиции;
// исторические формулы (псалмовые тоны, органум «Musica enchiriadis») помечены источником и меткой надёжности.

// ── Случайность с зерном: каждая пьеса воспроизводима по зерну (паспорт трека, 10 §14.4) ──
export function rng(seed) {
  let a = (seed >>> 0) || 0x9e3779b9;
  const f = () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  f.int = (lo, hi) => lo + Math.floor(f() * (hi - lo + 1));
  f.pick = (arr) => arr[Math.floor(f() * arr.length)];
  f.chance = (p) => f() < p;
  f.range = (lo, hi) => lo + f() * (hi - lo);
  f.weighted = (pairs) => { // [[value, weight], …]
    let s = 0; for (const [, w] of pairs) s += Math.max(0, w);
    let x = f() * s;
    for (const [v, w] of pairs) { x -= Math.max(0, w); if (x <= 0) return v; }
    return pairs[pairs.length - 1][0];
  };
  return f;
}

// ── Строй ──
// A = 440 Гц для всей игры (10 §3.6). Внутри лада — пифагорейский строй от финала: чистые кварты и квинты, как в
// трактатах IX–XI вв. (органум «Musica enchiriadis» строится на чистых консонансах) [B: пифагорейский строй — норма
// средневековой теории]. Высота финала — равномерная от A440, чтобы подписи и музыка совпадали (10 §5.7).
const PYTH = [1, 256 / 243, 9 / 8, 32 / 27, 81 / 64, 4 / 3, 729 / 512, 3 / 2, 128 / 81, 27 / 16, 16 / 9, 243 / 128];
export const etHz = (m) => 440 * Math.pow(2, (m - 69) / 12);
export function hz(m, final) {
  if (final == null) return etHz(m);
  const d = Math.round(m) - final;
  const oct = Math.floor(d / 12);
  const pc = ((d % 12) + 12) % 12;
  return etHz(final) * PYTH[pc] * Math.pow(2, oct) * Math.pow(2, (m - Math.round(m)) / 12);
}

export const NOTE = { C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 };
/** 'D4' → 62, 'F#3' → 54, 'Bb3' → 58 */
export function midi(name) {
  const m = /^([A-G])(#|b)?(-?\d)$/.exec(name);
  if (!m) throw new Error('note ' + name);
  return 12 * (Number(m[3]) + 1) + NOTE[m[1]] + (m[2] === '#' ? 1 : m[2] === 'b' ? -1 : 0);
}

// ── Лады (10 §3.6): полутоны от финала. Только диатоника (эпохи I–II; хроматика Византии — с эпохи III, 10 §1.3) ──
export const MODES = {
  dorian: [0, 2, 3, 5, 7, 9, 10],
  mixolydian: [0, 2, 4, 5, 7, 9, 10],
  lydian: [0, 2, 4, 6, 7, 9, 11],
  aeolian: [0, 2, 3, 5, 7, 8, 10],
  ionian: [0, 2, 4, 5, 7, 9, 11],
  // «гептатоника с пропусками» шотландской традиции [C, 10 §3.2]: опорная пентатоника внутри лада
  penta_major: [0, 2, 4, 7, 9], // внутри миксолидийского/ионийского
  penta_minor: [0, 3, 5, 7, 10], // внутри дорийского/эолийского
  hexa_dorian: [0, 2, 3, 5, 7, 10], // дорийский без VI
  // Византийские гласы, базовая диатоника эпохи I [B; точные интервалы гласов — у консультанта-псалта, 10 §3.5]
  echos1: [0, 2, 3, 5, 7, 9, 10], // 1-й глас, финал D («па»)
  echos4pl: [0, 2, 4, 5, 7, 9, 11], // 4-й плагальный, финал C («ни»)
  echos3: [0, 2, 4, 5, 7, 9, 10], // 3-й глас, финал F («га»), с си-бемолем [C]
};

/** Звукоряд лада от финала в диапазоне [lo, hi] (MIDI). */
export function scale(final, mode, lo, hi) {
  const iv = MODES[mode];
  if (!iv) throw new Error('mode ' + mode);
  const out = [];
  for (let m = lo; m <= hi; m++) {
    const pc = (((m - final) % 12) + 12) % 12;
    if (iv.includes(pc)) out.push(m);
  }
  return out;
}
export const inMode = (m, final, mode) => MODES[mode].includes((((Math.round(m) - final) % 12) + 12) % 12);
const nearestIdx = (sc, m) => { let b = 0; for (let i = 1; i < sc.length; i++) if (Math.abs(sc[i] - m) < Math.abs(sc[b] - m)) b = i; return b; };

// ── Мелодия: контур (подъём к вершине, спуск к каденции), шаги и малые скачки, заполнение скачка ──
// opts: { len, start, end, peak, peakAt (0..1), leapP, maxLeap (полутоны), noTritone, cadence: [..] (последние ступени) }
export function genLine(r, sc, o) {
  const len = Math.max(3, o.len | 0);
  const maxLeap = o.maxLeap == null ? 7 : o.maxLeap;
  const startI = nearestIdx(sc, o.start), endI = nearestIdx(sc, o.end), peakI = nearestIdx(sc, o.peak == null ? o.start + 7 : o.peak);
  const peakAt = o.peakAt == null ? 0.55 : o.peakAt;
  const target = (k) => {
    const x = k / (len - 1);
    if (x <= peakAt) return startI + (peakI - startI) * Math.sin((x / peakAt) * Math.PI / 2);
    return peakI + (endI - peakI) * (1 - Math.cos(((x - peakAt) / (1 - peakAt)) * Math.PI / 2));
  };
  const out = [startI];
  let lastLeap = 0;
  for (let k = 1; k < len; k++) {
    const cur = out[k - 1];
    if (k === len - 1) { out.push(endI); break; }
    const t = target(k);
    const cands = [];
    for (let d = -4; d <= 4; d++) {
      const j = cur + d;
      if (j < 0 || j >= sc.length) continue;
      const semis = Math.abs(sc[j] - sc[cur]);
      if (semis > maxLeap) continue;
      if (o.noTritone !== false && semis === 6) continue;
      // после скачка — шаг в обратную сторону (заполнение)
      if (lastLeap && Math.sign(d) === Math.sign(lastLeap)) continue;
      if (lastLeap && Math.abs(d) > 1) continue;
      let w = d === 0 ? (o.repeatP == null ? 0.25 : o.repeatP) : Math.abs(d) === 1 ? 1 : Math.abs(d) === 2 ? (o.leapP == null ? 0.35 : o.leapP) : (o.leapP == null ? 0.35 : o.leapP) * 0.35;
      w *= Math.exp(-Math.abs(j - t) * (o.pull == null ? 0.9 : o.pull));
      cands.push([j, w]);
    }
    const j = cands.length ? r.weighted(cands) : cur + (t > cur ? 1 : -1);
    const d = j - cur;
    lastLeap = Math.abs(d) >= 2 ? d : 0;
    out.push(Math.max(0, Math.min(sc.length - 1, j)));
  }
  // избегаем тритона между двумя последними нотами каденции (переход к финалу шагом)
  const notes = out.map((i) => sc[i]);
  if (len >= 2 && Math.abs(notes[len - 1] - notes[len - 2]) > 4) {
    const fi = endI, above = sc[fi + 1], below = sc[fi - 1];
    const prev = notes[len - 3];
    const fine = (x) => x != null && (prev == null || (Math.abs(x - prev) !== 6 && Math.abs(x - prev) <= (o.maxLeap || 7)));
    notes[len - 2] = fine(above) ? above : fine(below) ? below : notes[len - 1];
  }
  return notes;
}

/** Мотив, сдвинутый по ступеням лада (секвенция) — для вариаций лейтмотива. */
export function transposeInScale(notes, sc, steps) {
  return notes.map((m) => { const i = nearestIdx(sc, m) + steps; return sc[Math.max(0, Math.min(sc.length - 1, i))]; });
}

// ── Псалмовые тоны (формулы речитации). Источник структуры: «Commemoratio brevis de tonis et psalmis modulandis»
// (≈ 900, круг «Musica enchiriadis») [A — существование и строение тонов: интонация, тенор, медианта, окончание];
// конкретные высоты каденций — по поздним диастематическим записям римской традиции (Liber Usualis, XX в. редакция
// средневековых формул) [B]. Мы берём только общеизвестный каркас формулы, не современную редакцию целиком.
// Ступени даны полутонами от финала; тенор — речитативный тон.
export const PSALM_TONES = {
  // 1-й тон (протус автентический): финал D, тенор A (V ступень), интонация F–G–A [B]. Медианта — опевание тенора
  // сверху и снизу; в средневековых записях верхний звук здесь часто си-бемоль, у нас си дорийского лада [C].
  // Окончание — спуск к финалу D через G–F–E [B: каркас окончания 1-го тона; точный вариант окончания — C].
  1: { final: 0, tenor: 7, inton: [3, 5, 7], mediant: [7, 9, 7, 5, 7], term: [7, 5, 3, 5, 2, 0], mode: 'dorian' },
  // 8-й тон (тетрардус плагальный): финал G, тенор C (IV ступень), интонация G–A–C [B]; медианта C–D–C–B–C,
  // окончание C–A–B–A–G [B/C]. Тритона F–B нет: фа в формуле не звучит.
  8: { final: 0, tenor: 5, inton: [0, 2, 5], mediant: [5, 7, 5, 4, 5], term: [5, 2, 4, 2, 0], mode: 'mixolydian' },
};

/** Стих псалма: число слогов речитатива на теноре — по длине полустиший. syll — диапазон [от, до] (случайно) или
 *  { n1, n2 } — ровно столько речитативных слогов в первом и втором полустишии (по тексту стиха). */
export function psalmVerse(r, tone, finalMidi, syll = [6, 10]) {
  const T = PSALM_TONES[tone];
  const fixed = syll && !Array.isArray(syll);
  const n1 = fixed ? syll.n1 : r.int(syll[0], syll[1]), n2 = fixed ? syll.n2 : r.int(syll[0], syll[1]);
  const deg = [...T.inton, ...Array(n1).fill(T.tenor), ...T.mediant, ...Array(n2).fill(T.tenor), ...T.term];
  // ритм речитатива: ровные слоги, удлинение на каденциях (медианта и окончание)
  const marks = [];
  const a = T.inton.length, b = a + n1, c = b + T.mediant.length, d = c + n2;
  for (let i = 0; i < deg.length; i++) marks.push(i === c - 1 || i === deg.length - 1 ? 'long' : (i >= b && i < c) || i >= d ? 'cad' : i < a ? 'int' : 'rec');
  return deg.map((s, i) => ({ m: finalMidi + s, mark: marks[i] }));
}

// ── Параллельный органум «Musica enchiriadis» (IX в.) [A — трактат; правило границы — B, упрощено]:
// голос органалис на кварту ниже главного; не опускается ниже граничного тона (на тон ниже финала) — тогда держит его
// (косвенное движение), на каденции сходится в унисон (occursus). Тритон по вертикали запрещён (кварта на B–F
// именно поэтому и обходится трактатом). ──
export function organum(principal, finalMidi, interval = 5, mode = 'dorian') {
  const floor = finalMidi - 2; // граничный тон (C под D, F под G)
  const ok = (o, m) => inMode(o, finalMidi, mode) && m - o !== 6 && o >= floor - (m - interval < floor ? 0 : 99);
  const out = principal.map((m) => {
    if (m - interval < floor) { // косвенное движение: держим границу (или унисон, если главный ниже неё)
      for (let o = Math.min(m, floor); o >= floor - 2; o--) if (inMode(o, finalMidi, mode) && m - o !== 6) return o;
      return m;
    }
    // параллельная кварта; если она вне лада или даёт тритон — ближайший консонанс снизу (терция), иначе унисон
    for (const d of [interval, 4, 3]) if (ok(m - d, m)) return m - d;
    return m;
  });
  // occursus: на каденции голоса сходятся в унисон
  if (out.length >= 2) out[out.length - 1] = principal[principal.length - 1];
  return out;
}

// ── Проверки для тестов и паспорта: запреты 10 §1.3 и правила ладов ──
export function checkLine(notes, final, mode, o = {}) {
  const errs = [];
  for (let i = 0; i < notes.length; i++) {
    if (!inMode(notes[i], final, mode)) errs.push('вне лада: ' + notes[i] + ' в ' + mode + ' от ' + final);
    if (i && Math.abs(notes[i] - notes[i - 1]) === 6 && o.noTritone !== false) errs.push('мелодический тритон: ' + notes[i - 1] + '→' + notes[i]);
    if (i && Math.abs(notes[i] - notes[i - 1]) > (o.maxLeap || 12)) errs.push('скачок шире ' + (o.maxLeap || 12) + ': ' + notes[i - 1] + '→' + notes[i]);
  }
  if (o.lo != null && Math.min(...notes) < o.lo) errs.push('ниже диапазона');
  if (o.hi != null && Math.max(...notes) > o.hi) errs.push('выше диапазона');
  return errs;
}
export function checkOrganum(principal, organal) {
  const errs = [];
  for (let i = 0; i < principal.length; i++) {
    const v = principal[i] - organal[i];
    if (![0, 2, 3, 4, 5, 7, 12].includes(v)) errs.push('органум: недопустимая вертикаль ' + v);
  }
  return errs;
}
