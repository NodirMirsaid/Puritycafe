// Пять музыкальных традиций (10 §3) и сочинители пьес прототипа. Чистые функции: пьеса — список нот во времени
// (секунды от начала), голоса синтеза живут в voices.js. Эпоха I «Псалом и лира» (867–999, 10 §2.2): монодия, бурдон,
// параллельный органум, гетерофония; 1–4 инструмента, мужской хор 4–8.
//
// Паспорт (10 §14.4) у каждой пьесы — piece.meta.sources. Метки надёжности — как в 10: [A] источник, [B] реконструкция,
// [C] наша гипотеза. Мелодии — новые, сочинённые генератором в ладах традиции; исторические формулы (псалмовые тоны,
// органум) взяты только как каркас; тексты распевов — общественное достояние (Вульгата, литургия), звучат гласными.
// Запреты 10 §1.3 соблюдаются составом: ни оркестра, ни синтезаторных пэдов, ни волынок, бойрана, uilleann и
// тин-вистла, ни органа в церкви (тем более византийской), ни поздних мелодий.

import { rng, hz, scale, genLine, organum as organumRaw, psalmVerse, PSALM_TONES, transposeInScale, MODES, inMode } from './theory.js';

// ── Тексты (гласные для хора, 10 §9.2: только исторические тексты общественного достояния, без сокращений) ──
// '*' — граница полустиший псалмового стиха (медианта тона). Греческие тексты — в средневековом произношении (§9.2:
// «произношение — историческое»): итацизм η, ει, οι, υ → i, ου → u, придыхание не звучит.
const TEXTS = {
  kyrie: 'Kyrie eleison', // литания процессии (греческий возглас латинского обряда) [A]
  ps109: 'Dixit Dominus Domino meo: * Sede a dextris meis, donec ponam inimicos tuos scabellum pedum tuorum.', // Пс. 109:1 (Вульгата) [A]
  ps109ant: 'Dixit Dominus Domino meo: Sede a dextris meis.', // антифон к Пс. 109 (воскресная вечерня) [A]
  gloria: 'Gloria Patri, et Filio, et Spiritui Sancto. * Sicut erat in principio, et nunc, et semper, et in saecula saeculorum. Amen.', // малое славословие [A]
  ps120: 'Levavi oculos meos in montes, unde veniet auxilium mihi.', // Пс. 120:1 [A]
  ps116: 'Laudate Dominum, omnes gentes; laudate eum, omnes populi.', // Пс. 116:1 [A]
  // краткий респонсорий повечерия на Пс. 30:6: R. — кантор, повтор R. — схола, V. — кантор, вторая половина R. — схола [A — текст]
  inmanusR: 'In manus tuas, Domine, commendo spiritum meum.',
  inmanusV: 'Redemisti nos, Domine, Deus veritatis.',
  inmanusR2: 'Commendo spiritum meum.',
  phos: 'Fos ilaron agias doxis athanatu Patros, uraniu, agiu, makaros, Iisu Christe', // «Φῶς ἱλαρόν» [A], произношение [B]
  trisagion: 'Agios o Theos, agios ischiros, agios athanatos, eleison imas', // Трисвятое «Ἅγιος ὁ Θεός» [A], произношение [B]
  requiem: 'Requiem aeternam dona eis, Domine, et lux perpetua luceat eis.', // интроит заупокойной мессы (текст) [A]
  profundis: 'De profundis clamavi ad te, Domine: Domine, exaudi vocem meam.', // Пс. 129:1 [A]
};
export function vowels(text) {
  const out = [];
  for (const ch of text.toLowerCase()) {
    const v = ch === 'y' ? 'i' : ch;
    if ('aeiou'.includes(v) && out[out.length - 1] !== v + '|') out.push(v);
    else if (ch === ' ') out.push(' ');
  }
  // слоги ≈ гласные; дифтонги ae/au/ou сводим к одной гласной
  const res = [];
  for (let i = 0; i < out.length; i++) {
    if (out[i] === ' ') continue;
    const n = out[i + 1];
    if ((out[i] === 'a' && (n === 'e' || n === 'u')) || (out[i] === 'o' && n === 'u')) { res.push(out[i] === 'o' ? 'u' : out[i]); i++; continue; }
    res.push(out[i]);
  }
  return res;
}

// ── Традиции: параметры 10 §3.1–3.6 (центры, лады, темпы, тембры-подписи), лейтмотивы — новые по заданию 10 §3 ──
// Лейтмотивы — полутоны от финала (проверяются на лад в check-music.js).
export const TRADITIONS = {
  english: {
    ru: 'Английская', era1: 'лира (hearpe), мужской хор, псалом, рог, ручной колокол',
    centres: [{ final: 50, mode: 'dorian' }, { final: 55, mode: 'mixolydian' }], // D, G (10 §3.6)
    bpm: { peace: [60, 72], tension: [66, 76], war: [88, 100], battle: [104, 120], mourn: [50, 56] },
    // «Земля и колокол»: шаг вверх на кварту и медленное нисхождение по ступеням (10 §3.1) — мелодия наша [C]
    motif: [0, 5, 7, 5, 3, 2, 0],
    lead: 'lyre', base: 12, leadLo: 9, leadHi: 26, rhythm: 'free',
    peace: [['air', 3], ['chant', 2]], chant: 'psalm', organum: true, text: 'ps109', anti: 'ps109ant',
    drum: 'shield', horn: 'horn', bell: 'handbell', knell: 'bell', drone: 'choir',
    spaces: { air: 'hall', chant: 'church', pulse: 'hall', death: 'church' },
    sources: ['Лира типа Саттон-Ху/Таплоу (реконструкция) [A/B]; «hearpe» в поэзии [A]', 'Рог и ручной колокол [B]'],
  },
  scottish: {
    ru: 'Шотландская', era1: 'треугольная рамная арфа, смычковая лира (crott), рога, кельтский колокол, костяная флейта',
    centres: [{ final: 57, mode: 'mixolydian' }, { final: 52, mode: 'dorian' }], // A, E
    bpm: { peace: [54, 66], tension: [60, 72], war: [84, 96], battle: [100, 116], mourn: [46, 54] },
    // «Камень Скона»: пентатоника, широкий скачок вверх на сексту и медленное возвращение (10 §3.2) [C]
    motif: [0, 9, 7, 4, 2, 0],
    lead: 'harp', base: 0, leadLo: -2, leadHi: 19, rhythm: 'slow', penta: true,
    peace: [['air', 3], ['flute', 2], ['chant', 1]], chant: 'antiphon', text: 'ps120',
    drum: 'frame', horn: 'horn', bell: 'handbell', knell: 'handbell', drone: 'bowed', flute: true, // звон — ручной (10 §3.2, §8.2)
    spaces: { air: 'hall', chant: 'church', pulse: 'field', death: 'church' },
    sources: ['Арфисты на пиктских камнях IX в. (крест Дапплин и др.) [B]', 'Офисы святых — Инчкольмский антифонарий [A], здесь только стиль; мелодии новые [C]'],
  },
  irish: {
    ru: 'Ирландская', era1: 'арфа (cruit), тимпан, деревянная дудка (feadán), рога, ручной колокол',
    // ровно два центра, как у всех (10 AU-06, §3.6 — D и G): подписи совпадают с музыкой по высоте (§5.7, AC-04);
    // эолийский цвет из §3.6 — внутри этих центров не используем, чтобы не было третьего центра
    centres: [{ final: 50, mode: 'dorian' }, { final: 55, mode: 'mixolydian' }], // D, G
    bpm: { peace: [63, 76], tension: [66, 78], war: [90, 102], battle: [104, 122], mourn: [48, 56] },
    // «Жезл и холм»: дорийский D, волнистая линия в пределах сексты с опеванием (10 §3.3) [C]
    motif: [0, 3, 2, 5, 3, 7, 5, 2, 3, 0],
    lead: 'harp', base: 12, leadLo: 10, leadHi: 29, rhythm: 'triple', ornaments: true,
    peace: [['flute', 3], ['air', 2], ['chant', 1]], chant: 'antiphon', text: 'ps116',
    drum: 'frame', horn: 'horn', bell: 'handbell', knell: 'handbell', drone: 'bowed', flute: true,
    spaces: { air: 'hall', chant: 'church', pulse: 'field', death: 'church' },
    sources: ['Cruit и тимпан в ранней литературе [B]; форма тимпана — реконструкция [C]', 'Орнаменты — по аналогии с поздней практикой, помечено [C]; бойран, uilleann и тин-вистл не звучат'],
  },
  // Эпоха I (10 §3.4): «монодия распева + бурдон»; подпись эпох I–II — хор беневентанского распева. Инструменты
  // эпохи I — только на юге: уд «с I на Сицилии и юге», рамочный барабан — акцент юга и Сицилии; виела, трубы и
  // накеры — с эпох II–III. Поэтому вне юга ведёт хор с бурдоном, а «Напряжение» и «Война» — хор (литания), бурдон и
  // колокол; уд и рамочный барабан звучат только с акцентом «юг» (сицилийская и южнолангобардская культуры, accentOf).
  italian: {
    ru: 'Итальянская', era1: 'беневентанский и староримский распев (кантор и схола) с бурдоном, колокол; на юге и Сицилии — уд и рамочный барабан',
    centres: [{ final: 53, mode: 'lydian' }, { final: 50, mode: 'dorian' }], // F, D
    bpm: { peace: [76, 92], tension: [72, 84], war: [96, 108], battle: [110, 126], mourn: [52, 60] },
    // «Площадь и колокол»: восходящая квинта и тритоновая «искра» си (10 §3.4) [C]
    motif: [0, 7, 6, 7, 4, 2, 0],
    lead: 'choir', base: 0, leadLo: -2, leadHi: 12, rhythm: 'lilt',
    peace: [['chant', 1]], chant: 'responsory', text: 'inmanusR',
    drum: null, horn: null, bell: 'bell', knell: 'bell', drone: 'choir',
    spaces: { air: 'hall', chant: 'church', pulse: 'church', death: 'church' },
    sources: ['Беневентанский распев (свитки Exultet, X–XI вв.) [A] — здесь стиль, мелодии новые [C]', 'Вне юга в эпохе I — только хор, бурдон и колокол (10 §3.4: инструменты — с эпохи II) [B]'],
    accents: {
      // юг (Беневенто, Салерно, Капуя) и Сицилия: уд и рамочный барабан рядом с латинским хором (10 §3.4)
      south: {
        era1: 'беневентанский распев (кантор и схола), колокол, уд южного двора, рамочный барабан',
        lead: 'oud', base: 12, leadLo: 7, leadHi: 24, peace: [['chant', 3], ['air', 2]], drum: 'frame',
        spaces: { air: 'hall', chant: 'church', pulse: 'hall', death: 'church' },
        sources: ['Беневентанский распев (свитки Exultet, X–XI вв.) [A] — здесь стиль, мелодии новые [C]', 'Уд на юге и Сицилии с эпохи I [B]; увеличенная секунда не используется (10 §3.4)'],
      },
    },
  },
  byzantine: {
    ru: 'Византийская', era1: 'хор псалтов с исоном, симандр; при дворе — смычковая лира; в войске — трубы и барабаны',
    centres: [{ final: 50, mode: 'echos1' }, { final: 48, mode: 'echos4pl' }], // D (1-й глас), C (4-й плагальный)
    bpm: { peace: [56, 68], tension: [60, 70], war: [88, 100], battle: [100, 116], mourn: [48, 56] },
    // «Порфира»: медленное восхождение на кварту (D–G, вершина — IV ступень, не квинта) с мелизматическим поворотом
    // вокруг неё, исон на финале (10 §3.5) [C]
    motif: [0, 2, 3, 5, 3, 2, 3, 5, 3, 2, 0],
    lead: 'lyra', base: 12, leadLo: 10, leadHi: 26, rhythm: 'melisma',
    peace: [['chant', 3], ['bowed', 2]], chant: 'echos', text: 'phos',
    drum: 'big', horn: 'bukina', bell: 'simantron', knell: 'simantron', drone: 'ison',
    spaces: { air: 'hall', chant: 'great', pulse: 'field', death: 'great' },
    sources: ['Богослужение без инструментов [A]; исон — деликатно, для эпохи I тише [B]', 'Лира (смычковая) — Ибн Хордадбех, IX в. [A]; трубы и барабаны войска — «Тактика» Льва VI [A/B]', 'Орган не звучит: в Византии он светский (Книга церемоний) [A], а в прототипе нет придворной сцены'],
  },
};
export const TRAD_IDS = Object.keys(TRADITIONS);
for (const k of TRAD_IDS) TRADITIONS[k].id = k;

// Культура правителя → традиция (10 §4.2). Культуры среза 867: anglo_saxon, irish, welsh, norse_danish, pictish_gaelic,
// norse_gaelic, cumbric, cornish, frankish.
export const CULTURE_TRADITION = {
  anglo_saxon: 'english', english: 'english', anglo_danish: 'english', norse_danish: 'english', norwegian: 'english', danish: 'english', swedish: 'english', frankish: 'english', norman: 'english', saxon: 'english',
  irish: 'irish', welsh: 'irish', cornish: 'irish', breton: 'irish', norse_gaelic: 'irish',
  pictish_gaelic: 'scottish', gaelic: 'scottish', scottish: 'scottish', pictish: 'scottish', cumbric: 'scottish',
  italian: 'italian', lombard: 'italian', tuscan: 'italian', sicilian: 'italian', venetian: 'italian', sardinian: 'italian',
  greek: 'byzantine', bulgarian: 'byzantine', serbian: 'byzantine', armenian: 'byzantine', georgian: 'byzantine',
};
export const traditionOf = (culture) => CULTURE_TRADITION[String(culture || '').toLowerCase()] || 'english';
// Акцент внутри традиции (10 §4.1): юг Италии и Сицилия — уд и рамочный барабан в эпохе I (10 §3.4)
export const CULTURE_ACCENT = { sicilian: 'south', lombard: 'south' };
export const accentOf = (culture) => CULTURE_ACCENT[String(culture || '').toLowerCase()] || '';
/** Традиция с акцентом: поля акцента поверх основы (id — традиции, accent — ключ акцента). */
export function traditionWith(trad, accent) {
  const B = TRADITIONS[trad] || TRADITIONS.english;
  const A = accent && B.accents && B.accents[accent];
  return A ? { ...B, ...A, id: B.id, accent } : B;
}

// Голоса, разрешённые традиции в эпохе I (10 §3.1–3.5). Проверка: check-music.js — пьеса не зовёт голос вне списка.
export const ALLOWED_ERA1 = {
  english: ['lyre', 'choir', 'cantor', 'horn', 'handbell', 'bell', 'shield'],
  scottish: ['harp', 'bowed', 'flute', 'choir', 'horn', 'handbell', 'bell', 'frame', 'tap'],
  irish: ['harp', 'bowed', 'flute', 'choir', 'keen', 'horn', 'handbell', 'frame', 'tap'], // keen — плач в сцене смерти (10 §6.3) [C]
  italian: ['choir', 'cantor', 'bell', 'handbell'], // вне юга: распев, бурдон, колокол (10 §3.4)
  italian_south: ['choir', 'cantor', 'bell', 'handbell', 'oud', 'frame', 'tap'], // акцент «юг»: + уд и рамочный барабан
  byzantine: ['choir', 'cantor', 'ison', 'lyra', 'bukina', 'big', 'frame', 'tap', 'simantron'],
};
export const FORBIDDEN = ['bagpipe', 'highland_pipes', 'bodhran', 'uilleann', 'tin_whistle', 'orchestra', 'synth_pad', 'organ', 'violin_section'];

// ── Ритмы (в долях) ──
// free — речевой ритм аллитерационного стиха [C]; slow — протяжно с рубато, «шотландский щипок» редок (10 §1.3);
// triple — 3/4 и 9/8 [C]; lilt — лёгкий 6/8; chant — ровные слоги, удлинения на каденциях; melisma — долгие тоны и бегущие обороты.
function rhythm(r, n, style) {
  const out = [];
  for (let i = 0; i < n; i++) {
    const last = i === n - 1;
    let d;
    switch (style) {
      case 'free': d = last ? 3 : r.weighted([[1, 6], [2, 3], [1.5, 1], [0.5, 1.5]]); break;
      case 'slow': d = last ? 4 : r.weighted([[2, 4], [1, 4], [3, 1.5], [1.5, 1]]); break;
      case 'lilt': d = last ? 3 : r.weighted([[1, 5], [0.5, 4], [1.5, 2]]); break;
      case 'chant': d = last ? 2.5 : r.weighted([[1, 7], [0.5, 2], [2, 1]]); break;
      case 'melisma': d = last ? 4 : r.weighted([[2, 3], [1, 3], [0.5, 4]]); break;
      default: d = 1;
    }
    out.push(d);
  }
  // в «slow» короткое-длинное (Scotch snap) допускаем как редкое украшение: убираем пары 0.5→1.5, если они есть
  if (style === 'slow') for (let i = 1; i < out.length; i++) if (out[i - 1] < 1 && out[i] > out[i - 1] * 2) out[i - 1] = 1;
  return out;
}
// 3/4 (или 9/8 по три доли): такты из фигур по три восьмых
function tripleRhythm(r, bars) {
  const pats = [[[1, 1, 1], 4], [[2, 1], 3], [[1, 2], 1.5], [[1.5, 0.5, 1], 1.5]];
  const out = [];
  for (let b = 0; b < bars; b++) out.push(...(b === bars - 1 ? [3] : r.weighted(pats)));
  return out;
}

// ── Партитура ──
class Score {
  constructor(r, T, centre, bpm, kind) {
    this.r = r; this.T = T; this.final = centre.final; this.mode = centre.mode; this.bpm = bpm; this.spb = 60 / bpm; this.kind = kind;
    this.events = []; this.voices = new Set();
  }
  b(x) { return x * this.spb; }
  add(ev) {
    if (ev.m != null) ev.f = hz(ev.m, this.final);
    if (ev.ms) ev.fs = ev.ms.map((m) => hz(m, this.final));
    if (ev.notes) for (const n of ev.notes) n.f = hz(n.m, this.final);
    this.voices.add(ev.i);
    this.events.push(ev);
    return ev;
  }
  sc(lo, hi, mode) { return scale(this.final, mode || this.mode, this.final + lo, this.final + hi); }
  // ближайшая нота лада (лейтмотив, записанный для одного лада, звучит и во втором центре традиции)
  snap(m) { for (const d of [0, 1, -1, 2, -2]) if (inMode(m + d, this.final, this.mode)) return m + d; return m; }
  done(space, title, sources, extra = {}) {
    this.events.sort((a, b) => a.t - b.t);
    let end = 0;
    for (const e of this.events) end = Math.max(end, e.t + (e.d || 0) + (e.v === 'pluck' ? 1.5 : e.v === 'bell' ? 4 : 0.6), ...(e.notes || []).map((n) => n.t + n.d));
    return { trad: this.T.id, kind: this.kind, final: this.final, mode: this.mode, bpm: this.bpm, space, dur: end + 0.5, events: this.events, voices: [...this.voices], meta: { title, sources }, ...extra };
  }
}

// мелодическая фраза: высоты по контуру, ритм по стилю традиции
function phraseNotes(s, r, { len, lo, hi, start, end, peak, style, leapP, maxLeap, motif }) {
  const T = s.T;
  const mode = T.penta && r.chance(0.7) ? (MODES.penta_major.every((x) => MODES[s.mode].includes(x)) ? 'penta_major' : 'penta_minor') : s.mode;
  const sc = s.sc(lo, hi, mode);
  let notes;
  if (motif) notes = motif.map((x) => s.snap(s.final + x + (T.base || 0)));
  else notes = genLine(r, sc, { len, start: s.final + start, end: s.final + end, peak: s.final + peak, leapP: leapP == null ? 0.3 : leapP, maxLeap: maxLeap || 7, peakAt: r.range(0.35, 0.65) });
  const durs = style === 'triple' ? fitTriple(r, notes.length) : rhythm(r, notes.length, style);
  return notes.map((m, i) => ({ m, b: durs[i] || 1 }));
}
function fitTriple(r, n) {
  let d = tripleRhythm(r, Math.max(2, Math.ceil(n / 2.2)));
  while (d.length < n) d.splice(d.length - 1, 0, 1);
  if (d.length > n) { d = d.slice(0, n - 1); d.push(3); }
  return d;
}
// орнаменты: форшлаг сверху («cut») перед долгими нотами, группетто (10 §3.3, по аналогии — [C])
function ornamentInto(r, s, notes, sc) {
  const out = [];
  for (const n of notes) {
    const prev = out.length ? out[out.length - 1].m : null;
    if (n.b >= 2 && r.chance(0.35) && !(prev != null && Math.abs((sc.find((m) => m > n.m) || n.m + 2) - prev) === 6)) {
      const up = sc.find((m) => m > n.m) || n.m + 2;
      out.push({ m: up, b: 0.12, grace: true }, { m: n.m, b: n.b - 0.12 });
    } else if (n.b >= 1.5 && r.chance(0.2)) {
      const up = sc.find((m) => m > n.m) || n.m + 2; const dn = [...sc].reverse().find((m) => m < n.m) || n.m - 2;
      out.push({ m: n.m, b: 0.25 }, { m: up, b: 0.17 }, { m: n.m, b: 0.17 }, { m: dn, b: 0.17 }, { m: n.m, b: n.b - 0.76 });
    } else out.push(n);
  }
  return out;
}

// ── Пьесы «Мира» ──
// air: ведущий инструмент (лира/арфа/уд/лира смычковая) + бурдон или открытые квинты; форма A A' B A'' (10 §5.4: S1+S3)
function air(s, r, o = {}) {
  const T = s.T;
  const lead = o.lead || T.lead;
  const lo = T.leadLo, hi = T.leadHi;
  const style = T.rhythm;
  let t = r.range(0.6, 1.4);
  const base = T.base || 0;
  const phrases = o.phrases || (T.rhythm === 'slow' ? r.int(3, 4) : r.int(4, 5));
  const sc = s.sc(lo, hi);
  const accomp = lead === 'lyre' || lead === 'harp' || lead === 'oud';
  const motifPhrase = phraseNotes(s, r, { motif: T.motif, lo, hi, style });
  for (let p = 0; p < phrases; p++) {
    let notes;
    const B = p === phrases - 2;
    if (p === 0) notes = motifPhrase;
    else if (p === 1) notes = phraseNotes(s, r, { len: r.int(6, 9), lo, hi, start: base + (s.mode === 'lydian' ? 7 : 7), end: base + (r.chance(0.5) ? 7 : 0), peak: base + 9, style });
    else if (B) notes = phraseNotes(s, r, { len: r.int(7, 10), lo, hi, start: base + 7, end: base + 7, peak: base + 12, style, leapP: 0.4 });
    else notes = phraseNotes(s, r, { len: r.int(6, 9), lo, hi, start: base + 4, end: base, peak: base + 7, style });
    if (T.ornaments) notes = ornamentInto(r, s, notes, sc);
    // рубато: фраза чуть быстрее в середине, замедление в каденции
    const rub = r.range(0.95, 1.05);
    let bt = 0;
    const lineNotes = [];
    notes.forEach((n, i) => {
      const slow = i >= notes.length - 2 ? 1.12 : 1;
      const dt = s.b(n.b) * rub * slow;
      const jitter = n.grace ? 0 : r.range(-0.015, 0.015);
      if (accomp) s.add({ t: t + bt + jitter, v: 'pluck', i: lead, m: n.m, d: Math.max(0.35, dt * (lead === 'harp' ? 2.6 : 1.6)), g: n.grace ? 0.35 : 0.62 + r.range(-0.08, 0.08), pan: lead === 'harp' ? -0.1 : 0.05 });
      else lineNotes.push({ t: t + bt, m: n.m, d: dt * 0.98 });
      bt += dt;
    });
    if (!accomp) s.add({ t, v: 'line', i: lead, notes: lineNotes, g: lead === 'flute' ? 0.42 : 0.4, pan: 0.08 });
    // аккомпанемент: открытая квинта (финал + квинта) щипком в начале фразы и на середине — гетерофония эпохи I
    if (accomp) {
      const dy = [s.final + base - 12, s.final + base - 5].filter((m) => m >= s.final - 12);
      const strum = (tt, g) => dy.forEach((m, k) => s.add({ t: tt + k * 0.035, v: 'pluck', i: lead, m: m + 12 * (m < s.final ? 1 : 0), d: 2.5, g, pan: -0.15, acc: true }));
      strum(t, 0.32);
      if (bt > s.b(6)) strum(t + bt * 0.5, 0.24);
    }
    t += bt + s.b(r.pick([1, 1.5, 2]));
  }
  // бурдон для смычковых/духовых ведущих голосов — S1 «Основа» (10 §5.4)
  if (!accomp) {
    const di = lead === 'lyra' ? 'lyra' : 'bowed';
    s.add({ t: 0, v: 'drone', i: di, ms: [s.final, s.final + 7], d: t + 1.5, g: 0.18, pan: -0.2 });
    // арфа подхватывает каденции (Ирландия/Шотландия)
    if (T.lead === 'harp') for (let k = 0; k < phrases; k++) s.add({ t: (t / phrases) * (k + 1) - 0.2, v: 'pluck', i: 'harp', m: s.final + 12, d: 3, g: 0.28, pan: -0.25, acc: true });
  }
  if (T.bell && o.bell !== false && r.chance(0.35)) s.add({ t: 0.05, v: 'bell', i: T.bell === 'simantron' ? 'simantron' : 'handbell', m: s.final + 24 + 7, g: 0.25, pan: 0.3 });
  const what = { lyre: 'лира', harp: 'арфа', oud: 'уд', flute: 'деревянная дудка', lyra: 'смычковая лира', bowed: 'смычковая лира' }[lead] || lead;
  return s.done(T.spaces.air, 'Мир: ' + what, [...T.sources, 'Мелодия — новая, в ладу ' + s.mode + ' от ' + noteName(s.final) + '; первая фраза — лейтмотив традиции [C]']);
}

// chant: хор. Варианты: psalm (англ.: антифон + стихи псалма 1-го/8-го тона с органумом в кварту), antiphon (шотл./ирл.:
// новый антифон унисоном), responsory (итал.: кантор → схола), echos (виз.: глас + исон, антифонно двумя хорами).
function chant(s, r, o = {}) {
  const T = s.T;
  const kind = o.kind || T.chant;
  // слоги текста по порядку; когда нот больше, чем слогов, последний слог тянется (мелизм), текст не идёт по кругу
  let text = [];
  let vi = 0;
  const setText = (key) => { text = vowels(TEXTS[key]); vi = 0; };
  const vow = () => text[Math.min(vi++, text.length - 1)];
  setText(o.text || T.text);
  let t = 0.8;
  const sources = [];
  const lineOf = (notes, style, perSyl = 1) => {
    const durs = rhythm(r, notes.length, style);
    let bt = 0; let v = vow(); const out = [];
    notes.forEach((m, i) => {
      if (i % perSyl === 0 && i) v = vow();
      const dt = s.b(durs[i]) * (i >= notes.length - 2 ? 1.15 : 1);
      out.push({ t: t + bt, m, d: dt, vow: v }); bt += dt;
    });
    return { notes: out, len: bt };
  };
  const neumatic = (len, start, end, peak, lo, hi) => genLine(r, s.sc(lo, hi), { len, start: s.final + start, end: s.final + end, peak: s.final + peak, leapP: 0.22, maxLeap: 7, peakAt: r.range(0.3, 0.6), repeatP: 0.35 });
  const syl = (key) => vowels(TEXTS[key]).length;
  if (kind === 'psalm') {
    // антифон «Dixit Dominus… Sede a dextris meis» — новая силлабическая мелодия [C], по ноте на слог
    const antiKey = T.anti || 'ps109ant';
    const anti = neumatic(syl(antiKey), 0, 0, 7, -2, 12);
    setText(antiKey);
    const A = lineOf(anti, 'chant', 1);
    s.add({ t, v: 'line', i: 'choir', notes: A.notes, g: 0.5, n: 4, pan: 0 });
    t += A.len + s.b(1.5);
    const tone = s.mode === 'dorian' ? 1 : 8;
    // стих псалма, затем малое славословие на тот же тон; речитатив на теноре — по слогам каждого полустишия
    const verses = [T.text, 'gloria'];
    for (let v = 0; v < verses.length; v++) {
      const [h1, h2] = TEXTS[verses[v]].split('*').map((x) => vowels(x).length);
      const P = PSALM_TONES[tone];
      const verse = psalmVerse(r, tone, s.final, { n1: Math.max(1, h1 - P.inton.length - P.mediant.length), n2: Math.max(1, h2 - P.term.length) });
      setText(verses[v]); // текст каждого стиха — с начала
      const pm = verse.map((x) => x.m);
      let bt = 0; const pr = [], org = [];
      const om = T.organum ? organumRaw(pm, s.final, 5, s.mode) : null;
      verse.forEach((x, i) => {
        const dt = s.b(x.mark === 'long' ? 2.5 : x.mark === 'rec' ? 0.62 : 1);
        const vv = vow();
        pr.push({ t: t + bt, m: x.m, d: dt, vow: vv });
        if (om) org.push({ t: t + bt, m: om[i], d: dt, vow: vv });
        bt += dt;
      });
      s.add({ t, v: 'line', i: 'choir', notes: pr, g: 0.48, n: 3, pan: -0.15 });
      if (om && v === 1) s.add({ t, v: 'line', i: 'choir', notes: org, g: 0.34, n: 2, pan: 0.2, organal: true });
      t += bt + s.b(1.5);
    }
    sources.push('Псалмовый тон ' + tone + ': каркас формулы (интонация, тенор, медианта, окончание) — «Commemoratio brevis», ≈ 900 [A/B]; высоты каденций — наша реконструкция [C]',
      'Органум в кварту в славословии — «Musica enchiriadis», IX в. [A]; правило границы упрощено [B]',
      'Антифон — новая мелодия [C]; тексты — антифон и стих Пс. 109:1, малое славословие полностью (Вульгата, литургия), гласными [A]');
    if (r.chance(0.5)) {
      setText(antiKey);
      const A2 = lineOf(anti, 'chant', 1);
      s.add({ t, v: 'line', i: 'choir', notes: A2.notes, g: 0.5, n: 4, pan: 0 });
      t += A2.len;
    }
  } else if (kind === 'antiphon') {
    for (let p = 0; p < 3; p++) {
      const ph = neumatic(r.int(9, 13), p === 1 ? 7 : 0, p === 2 ? 0 : r.pick([7, 3, 2]), p === 1 ? 10 : 7, -2, 12);
      const A = lineOf(ph, 'chant', 2);
      s.add({ t, v: 'line', i: 'choir', notes: A.notes, g: 0.5, n: 4, pan: p % 2 ? 0.12 : -0.12 });
      t += A.len + s.b(1.5);
    }
    sources.push('Антифон в стиле офисов островных святых — новая мелодия в ладу ' + s.mode + ' [C]', 'Текст — ' + (T.text === 'ps120' ? 'Пс. 120:1' : 'Пс. 116:1') + ' (Вульгата), гласными [A]');
  } else if (kind === 'responsory') {
    // краткий респонсорий: кантор запевает R., схола повторяет, кантор — V., схола — вторая половина R.; каждая часть —
    // со своего текста, по ноте на слог; повторяющаяся каденционная формула — черта беневентанского распева [B]
    const cad = [4, 2, 4, 0].map((x) => s.snap(s.final + x));
    const parts = [['inmanusR', true], ['inmanusR', false], ['inmanusV', true], ['inmanusR2', false]];
    for (const [key, solo] of parts) {
      setText(key);
      const ph = [...neumatic(Math.max(3, syl(key) - cad.length + 1), solo ? 4 : 7, 4, solo ? 9 : 11, -1, 12).slice(0, -1), ...cad];
      const A = lineOf(ph, 'chant', 1);
      s.add({ t, v: 'line', i: solo ? 'cantor' : 'choir', notes: A.notes, g: solo ? 0.5 : 0.48, n: solo ? 1 : 5, pan: solo ? 0.1 : -0.1 });
      t += A.len + s.b(solo ? 0.8 : 1.6);
    }
    sources.push('Чередование кантора и схолы, повторяющаяся каденционная формула — черты беневентанского распева [B]', 'Мелодия — новая в ладу ' + s.mode + ' [C]; текст — краткий респонсорий повечерия «In manus tuas» на Пс. 30:6 (Вульгата), гласными [A — текст]; что так пели в Беневенто эпохи I, не утверждаем [C]');
  } else {
    // echos: мелизматический распев в гласе, антифонно (правый и левый клирос) [A], тихий исон на финале [B]
    for (let p = 0; p < 4; p++) {
      const ph = neumatic(r.int(9, 13), p % 2 ? 3 : 0, p === 3 ? 0 : r.pick([0, 3, 7]), p % 2 ? 9 : 7, -2, 10);
      const A = lineOf(ph, 'melisma', 3);
      s.add({ t, v: 'line', i: 'choir', notes: A.notes, g: 0.48, n: 4, pan: p % 2 ? 0.35 : -0.35 });
      t += A.len + s.b(1.2);
    }
    sources.push('Антифонное пение двух клиросов [A]; исон — деликатно, для эпохи I тише [B]', 'Мелодия — новая, ' + (s.mode === 'echos1' ? '1-й глас (финал D)' : '4-й плагальный (финал C)') + ', диатоника [C]; текст — «Φῶς ἱλαρόν», гласными в средневековом произношении [A/B]');
  }
  // бурдон хора: в Византии — исон; в латинских распевах бурдона нет (кроме тихого гула в Италии — 10 §3.4 «монодия + бурдон»)
  if (T.drone === 'ison') s.add({ t: 0.6, v: 'drone', i: 'ison', ms: [s.final - 12 + 12], d: t, g: 0.14, pan: 0 });
  if (T.id === 'italian') s.add({ t: 0.6, v: 'drone', i: 'choir', ms: [s.final], d: t, g: 0.1, pan: 0, vow: 'u' }); // «монодия распева + бурдон» (10 §3.4) [C]
  if (T.bell && r.chance(0.7)) {
    const bi = T.bell === 'simantron' ? 'simantron' : T.bell;
    if (bi === 'simantron') simantron(s, r, 0, 0.32, 6); else s.add({ t: 0, v: 'bell', i: bi, m: s.final + (bi === 'bell' ? 12 : 24), g: 0.3, pan: 0.25 });
  }
  return s.done(T.spaces.chant, kind === 'psalm' ? 'Мир: псалом' : kind === 'echos' ? 'Мир: «Свет тихий»' : kind === 'responsory' ? 'Мир: беневентанский распев' : 'Мир: антифон', [...sources]);
}

// flute: деревянная/костяная дудка над бурдоном смычковой лиры/тимпана, арфа подхватывает (Шотландия, Ирландия)
function fluteAir(s, r) {
  const T = s.T;
  let t = 0.8;
  const notes = [];
  const phrases = r.int(4, 5);
  const fb = s.final >= 55 ? 12 : 24; // финал дудки: A4 у шотландцев, D5 у ирландцев
  const sc = s.sc(fb - 5, fb + 12);
  const T2 = { ...T, base: fb };
  const s2 = Object.assign(Object.create(Object.getPrototypeOf(s)), s, { T: T2 });
  for (let p = 0; p < phrases; p++) {
    let ph = phraseNotes(s2, r, p === 0 ? { motif: T.motif, lo: fb - 5, hi: fb + 12, style: T.rhythm } : { len: r.int(6, 9), lo: fb - 5, hi: fb + 12, start: fb + (p % 2 ? 7 : 4), end: p === phrases - 1 ? fb : fb + r.pick([7, 2]), peak: fb + 9, style: T.rhythm });
    if (T.ornaments) ph = ornamentInto(r, s, ph, sc);
    for (const n of ph) { const dt = s.b(n.b); notes.push({ t, m: n.m, d: dt * 0.96 }); t += dt; }
    t += s.b(r.pick([1, 1.5]));
  }
  s.add({ t: 0.8, v: 'line', i: 'flute', notes, g: 0.36, pan: 0.12 });
  s.add({ t: 0, v: 'drone', i: 'bowed', ms: [s.final, s.final + 7], d: t + 1, g: 0.16, pan: -0.25 });
  for (let k = 0; k * s.b(6) < t - 1; k++) if (r.chance(0.6)) s.add({ t: 0.8 + k * s.b(6), v: 'pluck', i: 'harp', m: s.final + r.pick([12, 19, 24]), d: 3, g: 0.24, pan: -0.3, acc: true });
  return s.done(T.spaces.air, 'Мир: дудка и бурдон', [...T.sources, 'Костяные и деревянные дудки известны по раскопкам [B]; мелодия — новая [C]']);
}

// bowed: смычковая лира двора (Византия) над собственным бурдоном
function bowedAir(s, r) {
  return air(s, r, { lead: 'lyra', bell: false });
}

// ── «Напряжение», «Война», «Битва» (10 §5.3): остинато, бурдон, рога; S2 ритм + S3 мелодия + S6 тяжесть ──
const PATTERNS = {
  english: { tension: 'X...x...........', war: 'X...x...X...x.x.', battle: 'X.x.X.x.X.x.XxXx' },
  scottish: { tension: 'X.....x.........', war: 'X..xX.x.X..xX.x.', battle: 'X.xxX.x.X.xxX.xx' },
  irish: { tension: 'X.....x.....', war: 'X.xX.xX.xX.x', battle: 'XxxXxxXxxXxX' }, // 6/8: 12 шестнадцатых = такт
  italian: { tension: 'X.......x.......', war: 'X...x.x.X...x.x.', battle: 'X.xxX.x.X.xxX.xx' },
  byzantine: { tension: 'B.......x.......', war: 'B...x...X...x...', battle: 'B.x.X.x.B.x.X.xx' },
};
function pulse(s, r, mood) {
  const T = s.T;
  const pat = PATTERNS[T.id][mood];
  const unit = s.b(T.id === 'irish' ? 0.5 : 0.25); // шестнадцатая (в 6/8 — восьмая, 12 на такт из двух долей по 3)
  const barLen = unit * pat.length;
  const bars = mood === 'tension' ? r.int(10, 14) : mood === 'war' ? r.int(14, 18) : r.int(12, 16);
  const dur = bars * barLen;
  const t0 = 0.4;
  // S1: бурдон
  const di = T.drone === 'choir' ? 'choir' : T.drone === 'ison' ? 'ison' : 'bowed';
  s.add({ t: 0, v: 'drone', i: di, ms: mood === 'tension' ? [s.final] : [s.final, s.final + 7], d: dur + 1.5, g: mood === 'tension' ? 0.16 : 0.2, pan: 0, vow: 'o' });
  // S2: ритм
  for (let b = 0; b < bars; b++) {
    if (mood !== 'tension' && b === bars - 1 && r.chance(0.5)) continue;
    let firstStrong = true;
    for (let k = 0; k < pat.length; k++) {
      const c = pat[k];
      if (c === '.') continue;
      const tt = t0 + b * barLen + k * unit + r.range(-0.006, 0.006);
      const strong = c === 'X' || c === 'B';
      if (!T.drum) {
        // без барабана (Италия вне юга, эпоха I): пульс — колокол на первой доле такта, ручной колокол на сильных
        if (!strong) continue;
        const big = firstStrong; firstStrong = false;
        s.add({ t: tt, v: 'bell', i: big ? 'bell' : 'handbell', m: s.final + (big ? 12 : 24), g: (big ? 0.34 : 0.2) * (mood === 'tension' ? 0.75 : 1) * r.range(0.9, 1.05), pan: big ? -0.1 : 0.2 });
        continue;
      }
      const inst = c === 'B' ? 'big' : T.drum === 'shield' ? 'shield' : !strong && T.drum !== 'big' ? 'tap' : 'frame';
      s.add({ t: tt, v: 'drum', i: inst, g: (strong ? 0.6 : 0.34) * (mood === 'tension' ? 0.6 : 1) * r.range(0.9, 1.05), pan: inst === 'tap' ? 0.2 : -0.05 });
    }
  }
  // S3: остинато ведущего инструмента — однотактовый мотив вокруг финала, варьируется по ступеням
  const leadI = T.lead === 'lyra' ? 'lyra' : T.lead;
  const base = T.base || 0;
  const lo = base - 3, hi = base + 12;
  const sc = s.sc(lo, hi);
  const ost = genLine(r, sc, { len: mood === 'tension' ? 4 : 6, start: s.final + base, end: s.final + base + (mood === 'tension' ? 2 : 0), peak: s.final + base + (mood === 'battle' ? 7 : 5), leapP: 0.4, maxLeap: 7 });
  const ostDur = barLen / ost.length;
  const lineNotes = [];
  const kyrie = vowels(TEXTS.kyrie);
  let prevLast = null;
  for (let b = 0; b < bars; b++) {
    if (mood === 'tension' ? b % 2 === 1 : b % 4 === 3 && r.chance(0.5)) continue;
    const shift = b % 8 >= 4 ? r.pick([0, 1, -1]) : 0;
    let notes = shift ? transposeInScale(ost, sc, shift) : ost;
    // секвенция не должна давать тритон ни внутри мотива, ни на стыке тактов
    const tri = (arr, p) => arr.some((m, k) => Math.abs(m - (k ? arr[k - 1] : p == null ? m : p)) === 6);
    if (shift && tri(notes, prevLast)) notes = ost;
    if (tri(notes, prevLast)) notes = [notes[0] === prevLast + 6 || notes[0] === prevLast - 6 ? prevLast : notes[0], ...notes.slice(1)];
    prevLast = notes[notes.length - 1];
    notes.forEach((m, k) => {
      const tt = t0 + b * barLen + k * ostDur;
      if (leadI === 'choir') lineNotes.push({ t: tt, m, d: ostDur * 0.94, vow: kyrie[k % kyrie.length] }); // литания «Kyrie eleison»
      else if (leadI === 'lyra' || leadI === 'flute') lineNotes.push({ t: tt, m, d: ostDur * 0.92 });
      else s.add({ t: tt, v: 'pluck', i: leadI, m, d: ostDur * (mood === 'tension' ? 3 : 1.4), g: (mood === 'tension' ? 0.38 : 0.5) * (k === 0 ? 1.1 : 0.9), pan: 0.12, damp: mood !== 'tension' });
    });
  }
  if (lineNotes.length) s.add(leadI === 'choir' ? { t: lineNotes[0].t, v: 'line', i: 'choir', notes: lineNotes, g: 0.36, n: 4, pan: 0.1 } : { t: lineNotes[0].t, v: 'line', i: 'lyra', notes: lineNotes, g: 0.32, pan: 0.15 });
  // рога: зов и ответ издалека (10 §5.6: мост — рог традиции)
  const hornEvery = mood === 'tension' ? 8 : mood === 'war' ? 4 : 2;
  const root = s.final + (s.final >= 55 ? 0 : 12);
  for (let b = 1; T.horn && b < bars; b += hornEvery) {
    const tt = t0 + b * barLen;
    if (mood === 'tension') { s.add({ t: tt, v: 'horn', i: T.horn, m: root, d: s.b(3), g: 0.22, pan: 0.5, far: true }); continue; }
    hornCall(s, r, tt, root, mood === 'battle' ? 0.42 : 0.36, false);
    if (tt + barLen < dur) hornCall(s, r, tt + barLen, root, 0.24, true);
  }
  // битва: хор с органумом (Англия) или аккламационный унисон — S5/S6
  if (mood === 'battle' && (T.id === 'english' || T.id === 'byzantine' || T.id === 'italian')) {
    const ph = genLine(r, s.sc(-2, 12), { len: 8, start: s.final, end: s.final, peak: s.final + 7, leapP: 0.2, maxLeap: 5 });
    const tv = vowels(T.id === 'byzantine' ? TEXTS.trisagion : TEXTS.ps109);
    for (let rep = 0; rep < 2; rep++) {
      const st = t0 + barLen * (4 + rep * 6);
      if (st + barLen * 3 > dur) break;
      const nn = ph.map((m, k) => ({ t: st + k * barLen * 0.375, m, d: barLen * 0.37, vow: tv[k % tv.length] }));
      s.add({ t: st, v: 'line', i: 'choir', notes: nn, g: 0.34, n: 4, pan: -0.1 });
      if (T.organum) s.add({ t: st, v: 'line', i: 'choir', notes: organumRaw(ph, s.final, 5, s.mode).map((m, k) => ({ ...nn[k], m })), g: 0.26, n: 2, pan: 0.15, organal: true });
    }
  }
  const ru = { tension: 'Напряжение', war: 'Война', battle: 'Битва' }[mood];
  const what = { english: 'удары щитов (стена щитов), рог, лира', scottish: 'рамочный барабан, рога в долине, арфа', irish: 'набег: рамочный барабан в 6/8, рога, арфа', italian: T.drum ? 'рамочный барабан и уд юга' : 'колокол, бурдон и хор (литания «Kyrie»)', byzantine: 'барабаны и трубы тагм, исон' }[T.id];
  return s.done(T.spaces.pulse, ru + ': ' + what, [...T.sources, 'Ритм и остинато — новые [C]' + (T.horn ? '; рог — 1–2 натуральных тона [B]' : '')]);
}
function hornCall(s, r, t, root, g, far) {
  const T = s.T;
  const pats = T.horn === 'bukina'
    ? [[[0, 1], [7, 0.5], [12, 1.5]], [[0, 0.5], [0, 0.5], [7, 2]], [[7, 1], [12, 1], [7, 1], [0, 2]]]
    : [[[0, 1.5], [0, 0.5], [0, 2]], [[0, 2], [7, 2]], [[0, 0.75], [0, 0.75], [0, 2.5]]];
  let tt = t;
  for (const [iv, b] of r.pick(pats)) { s.add({ t: tt, v: 'horn', i: T.horn, m: root + iv, d: s.b(b) * 0.92, g, pan: far ? 0.45 : -0.2, far }); tt += s.b(b); }
}
// симандр: деревянное било — ускоряющиеся удары [C: ритм наш, практика — A]
function simantron(s, r, t, g, n = 8) {
  let tt = t, gap = 0.62;
  for (let k = 0; k < n; k++) { s.add({ t: tt, v: 'bell', i: 'simantron', m: s.final + 31 + (k % 3 === 2 ? 2 : 0), g: g * (k % 3 === 0 ? 1 : 0.8), pan: 0.2 }); tt += gap; gap = Math.max(0.16, gap * 0.84); }
  return tt;
}

// ── Великий момент: смерть государя (10 §6.3, §6.1): тишина → звон ×3 → ядро → кода (лейтмотив одним инструментом) ──
// Срок: вместе со вступлением дирижёра (1,3 с: музыка гаснет за 1,2 с — music.js greatMoment) сцена не длиннее 30 с
// (§6.1, `09` A.11): ядро кончается к DEATH.coreEnd, последняя нота коды — не позже DEATH.codaLast, хвост — до ≈ 28 с.
// Звон: Англия, Италия — колокол (3 удара через 2,5 с); Византия — симандр; Ирландия — ручной колокол (§6.3).
// Шотландия — ручной колокол: §6.3 относит её к «колоколу», но §3.2 (ручные колокола кельтского типа — «смерть,
// святость») и §8.2 (mom_: «шотл. (ручной)») — к ручному; следуем §3.2/§8.2, расхождение §6.3 — к правке документа.
// Ядро: Англия и Италия — «Requiem aeternam», Шотландия — Пс. 129, Византия — Трисвятое; Ирландия — арфа и плач
// (стилизованный женский плач без слов, [C]) — латинского мужского хора у ирландцев в этой сцене нет (§6.3).
const DEATH = { first: 1.2, every: 2.5, coreEnd: 20, codaLast: 24 };
function death(s, r) {
  const T = s.T;
  let t = DEATH.first;
  for (let k = 0; k < 3; k++) {
    if (T.knell === 'simantron') s.add({ t, v: 'bell', i: 'simantron', m: s.final + 31, g: 0.5, pan: 0 });
    else s.add({ t, v: 'bell', i: T.knell, m: s.final + (T.knell === 'bell' ? 12 : 24), g: 0.55, pan: 0, big: true });
    if (k < 2) t += DEATH.every;
  }
  t += 1.2; // ядро вступает в гул последнего удара
  let src;
  if (T.id === 'irish') { t = keen(s, r, t); src = 'Плач — стилизация без слов: женский голос и арфа [C]'; }
  else {
    const text = vowels(T.id === 'byzantine' ? TEXTS.trisagion : T.id === 'scottish' ? TEXTS.profundis : TEXTS.requiem);
    const ph = genLine(r, s.sc(-2, 9), { len: 8, start: s.final, end: s.final, peak: s.final + 5, leapP: 0.15, maxLeap: 5 });
    // доли: ровно, две последние ноты шире, последняя — долгая; шаг сжат, если медленный темп не влезает в ядро
    const w = ph.map((_, k) => (k >= ph.length - 2 ? 1.2 : 1));
    const units = w.slice(0, -1).reduce((a, b) => a + b, 0) + 2.2;
    const dt = Math.min(s.b(1.15), (DEATH.coreEnd - t) / units);
    let tt = t;
    const nn = ph.map((m, k) => { const n = { t: tt, m, d: k === ph.length - 1 ? dt * 2.2 : dt * w[k] * 1.02, vow: text[Math.min(k, text.length - 1)] }; tt += dt * w[k]; return n; });
    s.add({ t, v: 'line', i: 'choir', notes: nn, g: 0.5, n: 5, pan: 0 });
    if (T.organum) s.add({ t, v: 'line', i: 'choir', notes: organumRaw(ph, s.final, 5, s.mode).map((m, k) => ({ ...nn[k], m })), g: 0.32, n: 2, pan: 0.2, organal: true });
    const last = nn[nn.length - 1];
    if (T.drone === 'ison') s.add({ t, v: 'drone', i: 'ison', ms: [s.final], d: last.t + last.d - t + 0.5, g: 0.13 });
    t = last.t + last.d;
    src = 'Распев — новая мелодия на текст ' + (T.id === 'byzantine' ? 'Трисвятого' : T.id === 'scottish' ? 'Пс. 129' : 'интроита «Requiem aeternam»') + ', гласными [A/C]';
  }
  t += 0.8;
  // кода: лейтмотив традиции одним инструментом, медленно и тихо; шаг сжат так, чтобы сцена уложилась в срок
  const motif = T.motif.slice(0, 5).concat(T.motif.slice(-1)).map((x) => s.snap(s.final + (T.lead === 'choir' ? 0 : 12) + x));
  const sp = Math.min(s.b(1.3), (DEATH.codaLast - t) / (motif.length - 1));
  if (T.lead === 'lyra' || T.lead === 'choir') {
    // смычковая лира — линией; у хоровой традиции (Италия вне юга) мотив поёт кантор
    const i = T.lead === 'lyra' ? 'lyra' : 'cantor';
    s.add({ t, v: 'line', i, notes: motif.map((m, k) => ({ t: t + k * sp, m, d: k === motif.length - 1 ? Math.min(3, sp * 2.5) : sp * 0.96, vow: i === 'cantor' ? 'a' : undefined })), g: i === 'cantor' ? 0.4 : 0.3 });
  } else motif.forEach((m, k) => s.add({ t: t + k * sp, v: 'pluck', i: T.lead, m, d: 2.5, g: 0.42, pan: 0 }));
  return s.done(T.spaces.death, 'Великий момент: смерть государя', ['Погребальный звон ×3 через 2,5 с (10 §6.3)', src, 'Кода — лейтмотив традиции [C]'], { moment: true });
}
// ирландский плач: голос скользит вниз от высокого тона к финалу, фразы с вздохом; арфа держит финал и квинту
function keen(s, r, t0) {
  const ph = [];
  for (let p = 0; p < 2; p++) ph.push(genLine(r, s.sc(10, 22), { len: 6, start: s.final + (p ? 19 : 22), end: s.final + 12, peak: s.final + 22, leapP: 0.2, maxLeap: 5, peakAt: 0.2 }));
  const units = ph.reduce((a, x) => a + x.length + 1.4, 0) + 1.2;
  const dt = Math.min(s.b(1.1), (DEATH.coreEnd - t0) / units);
  let t = t0;
  ph.forEach((line, p) => {
    const notes = line.map((m, k) => ({ t: t + k * dt, m, d: k === line.length - 1 ? dt * 2.2 : dt * 0.98, vow: k % 3 === 2 ? 'a' : 'o' }));
    s.add({ t, v: 'line', i: 'keen', notes, g: 0.42, pan: 0.05 });
    // арфа: финал и квинта в начале фразы, отклик октавой на каденции
    s.add({ t: t + 0.02, v: 'pluck', i: 'harp', m: s.final, d: 3, g: 0.3, pan: -0.2, acc: true });
    s.add({ t: t + 0.05, v: 'pluck', i: 'harp', m: s.final + 7, d: 3, g: 0.24, pan: -0.2, acc: true });
    const cad = notes[notes.length - 1];
    s.add({ t: cad.t, v: 'pluck', i: 'harp', m: s.final + 12, d: 2.5, g: 0.26, pan: -0.25, acc: true });
    t = cad.t + cad.d + (p ? 0 : dt * 0.6);
  });
  return t;
}

// ── Стингеры (10 §6.9, 5.7): 1–6 с, в тональном центре традиции ──
function stinger(s, r, id) {
  const T = s.T;
  const sig = T.lead === 'lyra' ? 'lyra' : T.lead;
  const up = s.final + (sig === 'choir' ? 0 : 12); // у хоровой традиции подпись поёт кантор — в его регистре
  const hr = s.final + (s.final >= 55 ? 0 : 12);
  const pl = (t, m, g = 0.5, d = 2) => (sig === 'lyra' ? s.add({ t, v: 'line', i: 'lyra', notes: [{ t, m, d }], g: g * 0.7 })
    : sig === 'choir' ? s.add({ t, v: 'line', i: 'cantor', notes: [{ t, m, d: Math.min(d, 1.6), vow: 'a' }], g: g * 0.8 })
      : s.add({ t, v: 'pluck', i: sig, m, d, g, pan: 0 }));
  // зов: рог традиции; где рога в эпохе I нет (Италия) — колокол коммуны (10 §6.9 «Италия — колокол-Мартинелла»)
  const call = (t, m, d, g, far) => (T.horn ? s.add({ t, v: 'horn', i: T.horn, m, d, g, far, pan: far ? 0.4 : 0 })
    : s.add({ t, v: 'bell', i: 'bell', m: s.final + 12 + (m - hr), g: g * 0.85, pan: far ? 0.4 : 0 }));
  // глухой удар: барабан традиции; без барабана — ручной колокол
  const thud = (t, g, kind) => (T.drum ? s.add({ t, v: 'drum', i: kind || (T.drum === 'shield' ? 'shield' : 'frame'), g, pan: 0 })
    : s.add({ t, v: 'bell', i: 'handbell', m: s.final + 24, g: g * 0.6, pan: 0 }));
  switch (id) {
    case 'event': // Весть: глухой удар печати + двухнотный «зов» в кварту (10 §5.7)
      thud(0, 0.4);
      if (T.bell === 'simantron') s.add({ t: 0.02, v: 'bell', i: 'simantron', m: s.final + 31, g: 0.3 });
      pl(0.12, up, 0.5); pl(0.42, inMode(up + 5, s.final, s.mode) ? up + 5 : up + 7, 0.5, 2.5); // в лидийском кварта — тритон: тогда квинта
      break;
    case 'decision': // решение: каденция на финал (10 §5.7 «успех — разрешение на тонику»)
      pl(0, up + 2, 0.36, 1.2); pl(0.16, up, 0.5, 2.5); pl(0.17, up - 5, 0.3, 2.5);
      break;
    case 'built': // «Деяние»: восходящая фраза 3–4 ноты + колокольчик
      [0, 2, 4, 7].map((x) => s.sc(0, 24).find((m) => m >= up + x) || up).forEach((m, k) => pl(k * 0.17, m, 0.42, 1.6));
      s.add({ t: 0.7, v: 'bell', i: T.bell === 'simantron' ? 'simantron' : 'handbell', m: up + 24 + 7, g: 0.22 });
      break;
    case 'war': { // объявление войны: рог традиции ×3 (10 §6.9)
      let tt = 0;
      for (let k = 0; k < 3; k++) { call(tt, hr + (k === 2 && T.horn === 'bukina' ? 7 : 0), k === 2 ? 1.4 : 0.55, 0.42, false); tt += 0.75; }
      thud(0, 0.5, T.drum === 'big' ? 'big' : undefined);
      break;
    }
    case 'alarm': // набег: дальний рог дважды и глухой удар
      call(0, hr, 0.9, 0.3, true);
      call(1.1, hr, 1.4, 0.3, true);
      thud(0.05, 0.35);
      break;
    case 'peace': { // мир заключён: каденция хора (открытая квинта → унисон на финале)
      const v = vowels(TEXTS.gloria);
      const iv = inMode(s.final + 5, s.final, s.mode) ? 5 : 4;
      s.add({ t: 0, v: 'line', i: 'choir', notes: [{ t: 0, m: s.final + 7, d: 1.3, vow: v[0] }, { t: 1.3, m: s.final + iv, d: 0.6, vow: v[1] }, { t: 1.9, m: s.final, d: 2.4, vow: 'a' }], g: 0.45, n: 4 });
      s.add({ t: 0, v: 'line', i: 'choir', notes: [{ t: 0, m: s.final, d: 1.3, vow: v[0] }, { t: 1.3, m: s.final, d: 0.6, vow: v[1] }, { t: 1.9, m: s.final, d: 2.4, vow: 'a' }], g: 0.32, n: 2 });
      break;
    }
    case 'victory': // победа: рога восходящей квинтой + хор на финале
      call(0, hr, 0.6, 0.45, false);
      call(0.65, hr + 7, 1.6, 0.45, false);
      s.add({ t: 0.7, v: 'line', i: 'choir', notes: [{ t: 0.7, m: s.final + 7, d: 2.6, vow: 'a' }], g: 0.36, n: 4 });
      s.add({ t: 0.7, v: 'line', i: 'choir', notes: [{ t: 0.7, m: s.final, d: 2.6, vow: 'o' }], g: 0.3, n: 3 });
      break;
    case 'defeat': // поражение: одинокий рог, нисходящий и далёкий
      call(0, hr, 1.2, 0.32, true);
      call(1.4, hr - 5 < s.final ? s.final + 12 : s.final + 7, 2.2, 0.26, true);
      break;
    default: return null;
  }
  return s.done('hall', 'Стингер: ' + id, ['Подпись в тональном центре традиции (10 §5.7) [C]'], { stinger: id });
}

// ── Сборка ──
export const MOODS = ['peace', 'tension', 'war', 'battle'];
function pickCentre(T, r, mood) {
  if (mood === 'tension' || mood === 'mourn') return T.centres[0];
  return r.chance(0.65) ? T.centres[0] : T.centres[1];
}
/**
 * Сочинить пьесу. trad — ключ TRADITIONS; what — 'peace' | 'tension' | 'war' | 'battle' | 'death' | стингер
 * ('event','decision','built','war_declared','alarm','peace_made','victory','defeat'); seed — зерно.
 * opt.accent — акцент традиции (accentOf: 'south' у Италии); opt.form — для «Мира» принудительно 'air' | 'chant' | 'flute' | 'bowed'; opt.centre — { final, mode } тонального
 * центра (для стингера — центр звучащей пьесы, для пьесы после моста — центр моста).
 */
export function compose(trad, what, seed, opt = {}) {
  const T = traditionWith(trad, opt.accent);
  const r = rng(seed);
  const stingers = { event: 'event', decision: 'decision', built: 'built', war_declared: 'war', alarm: 'alarm', peace_made: 'peace', victory: 'victory', defeat: 'defeat' };
  if (stingers[what]) {
    // подпись — в тональном центре звучащей музыки (10 AU-06, §5.7, AC-04): opt.centre даёт дирижёр
    const c = opt.centre || T.centres[0];
    return stinger(new Score(r, T, c, 90, 'stinger'), r, stingers[what]);
  }
  const mood = what === 'death' ? 'mourn' : what;
  const c = opt.centre || pickCentre(T, r, mood);
  const [lo, hi] = T.bpm[mood] || T.bpm.peace;
  const s = new Score(r, T, c, Math.round(r.range(lo, hi)), what);
  if (what === 'death') return death(s, r);
  if (what === 'tension' || what === 'war' || what === 'battle') return pulse(s, r, what);
  let form = opt.form || r.weighted(T.peace);
  if (T.lead === 'choir' && form !== 'chant') form = 'chant'; // без ведущего инструмента (Италия вне юга) — только распев
  if (form === 'chant') return chant(s, r);
  if (form === 'flute') return fluteAir(s, r);
  if (form === 'bowed') return bowedAir(s, r);
  return air(s, r);
}

export function noteName(m) { return ['C', 'C#', 'D', 'Eb', 'E', 'F', 'F#', 'G', 'Ab', 'A', 'Bb', 'B'][((m % 12) + 12) % 12]; }
