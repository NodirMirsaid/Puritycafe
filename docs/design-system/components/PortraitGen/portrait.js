/*
 * MKPortrait — процедурный генератор портретов «книжная миниатюра / гравюра».
 * Детерминирован: один и тот же ДНК + персона => один и тот же SVG (байт в байт).
 * Без зависимостей; работает в браузере (window.MKPortrait) и в Node (module.exports).
 * Формат ДНК, ГСЧ и наследование описаны в README.md — их перенимает симуляция на C#.
 */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.MKPortrait = factory();
})(typeof self !== 'undefined' ? self : this, function () {
  'use strict';

  var VERSION = 1;

  /* ---------- детерминированные хеш и ГСЧ (переносятся в C# один к одному) ---------- */

  // FNV-1a 32 бит по кодовым единицам UTF-16 (как String в JS и C#).
  function hash32(str) {
    var h = 0x811c9dc5;
    for (var i = 0; i < str.length; i++) { h ^= str.charCodeAt(i); h = Math.imul(h, 0x01000193); }
    return h >>> 0;
  }
  // mulberry32: 32-битное состояние, [0, 1).
  function rng(seed) {
    var a = (typeof seed === 'string' ? hash32(seed) : seed) >>> 0;
    return function () {
      a = (a + 0x6D2B79F5) | 0;
      var t = Math.imul(a ^ (a >>> 15), 1 | a);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }
  function gauss(r) { var u = r() || 1e-9, v = r(); return Math.sqrt(-2 * Math.log(u)) * Math.cos(2 * Math.PI * v); }
  function clamp(v, a, b) { return v < a ? a : v > b ? b : v; }
  function byte(v) { return clamp(Math.round(v), 0, 255); }
  function lerp(a, b, t) { return a + (b - a) * t; }
  function pick(r, weights) { // weights: [[value, w], ...]
    var s = 0, i; for (i = 0; i < weights.length; i++) s += weights[i][1];
    var x = r() * s; for (i = 0; i < weights.length; i++) { x -= weights[i][1]; if (x < 0) return weights[i][0]; }
    return weights[weights.length - 1][0];
  }

  /* ---------- ДНК: 16 генов по 1 байту ---------- */

  // kind: idx — индекс варианта (байт % n); sl — ползунок 0..255; pack — два поля в байте.
  var GENES = [
    { key: 'face', kind: 'idx', n: 6, ru: 'форма лица' },
    { key: 'jaw', kind: 'sl', ru: 'ширина челюсти' },
    { key: 'chin', kind: 'sl', ru: 'подбородок (длина и ширина)' },
    { key: 'cheek', kind: 'sl', ru: 'скулы' },
    { key: 'nose', kind: 'idx', n: 8, ru: 'форма носа' },
    { key: 'noseSize', kind: 'sl', ru: 'размер носа' },
    { key: 'eyes', kind: 'idx', n: 6, ru: 'разрез глаз' },
    { key: 'eyeSet', kind: 'sl', ru: 'посадка глаз' },
    { key: 'brows', kind: 'idx', n: 6, ru: 'брови' },
    { key: 'mouth', kind: 'idx', n: 6, ru: 'рот и губы' },
    { key: 'ears', kind: 'idx', n: 4, ru: 'уши' },
    { key: 'hairTex', kind: 'pack', ru: 'фактура волос (биты 0–1) и склонность к облысению (биты 2–7)' },
    { key: 'hairTone', kind: 'sl', ru: 'светлота волос (0 — чёрные, 255 — льняные)' },
    { key: 'hairRed', kind: 'sl', ru: 'рыжина волос' },
    { key: 'eyeColor', kind: 'idx', n: 6, ru: 'цвет глаз' },
    { key: 'skin', kind: 'sl', ru: 'тон кожи в окне региона' }
  ];
  var FACE = ['oval', 'round', 'long', 'square', 'heart', 'diamond'];
  var NOSE = ['straight', 'aquiline', 'snub', 'broad', 'long', 'roman', 'button', 'crooked'];
  var EYES = ['almond', 'round', 'hooded', 'narrow', 'down', 'up'];
  var BROWS = ['straight', 'arched', 'angled', 'bushy', 'thin', 'low'];
  var MOUTH = ['even', 'full', 'thin', 'wide', 'small', 'bow'];
  var EYECOL = ['#3a2414', '#5b3a1f', '#76672f', '#56744a', '#76858a', '#4c74a3'];
  var EYECOL_RU = ['тёмно-карие', 'карие', 'ореховые', 'зелёные', 'серые', 'голубые'];
  var TEX = ['straight', 'wavy', 'curly', 'thick'];

  // Группы костюма и априорные распределения для «основателей» (у кого нет родителей в данных).
  // Это игровое допущение [ИГРА]: облик людей IX в. не известен; распределения правдоподобны для северо-запада Европы.
  var CULT = {
    anglo_saxon: 'saxon', saxon: 'saxon', norse_danish: 'norse', norse: 'norse', norse_gaelic: 'norsegael',
    irish: 'gael', pictish_gaelic: 'gael', gael: 'gael', welsh: 'briton', cornish: 'briton', cumbric: 'briton',
    briton: 'briton', frankish: 'frank', frank: 'frank'
  };
  var PRIORS = {
    saxon: { tone: 0.52, sd: 0.2, red: 0.08, eyes: [[0, 1], [1, 2], [2, 1.5], [3, 1], [4, 2], [5, 2.5]] },
    norse: { tone: 0.6, sd: 0.2, red: 0.09, eyes: [[0, 0.5], [1, 1], [2, 1], [3, 1], [4, 2.5], [5, 3.5]] },
    norsegael: { tone: 0.52, sd: 0.22, red: 0.12, eyes: [[0, 1], [1, 1.5], [2, 1], [3, 1], [4, 2], [5, 2.5]] },
    gael: { tone: 0.45, sd: 0.22, red: 0.14, eyes: [[0, 1], [1, 1.5], [2, 1], [3, 1.5], [4, 2], [5, 2.5]] },
    briton: { tone: 0.38, sd: 0.2, red: 0.08, eyes: [[0, 1.5], [1, 2.5], [2, 1.5], [3, 1], [4, 1.5], [5, 1.5]] },
    frank: { tone: 0.4, sd: 0.22, red: 0.06, eyes: [[0, 2], [1, 2.5], [2, 1.5], [3, 1], [4, 1.5], [5, 1.5]] }
  };
  function group(culture) { return CULT[culture] || 'saxon'; }

  function dnaFromId(id, o) {
    o = o || {};
    var r = rng('dna:' + id), g = [], i;
    for (i = 0; i < 16; i++) g.push(Math.floor(r() * 256));
    var pr = PRIORS[group(o.culture)];
    g[12] = byte((pr.tone + gauss(r) * pr.sd) * 255);
    g[13] = r() < pr.red ? 175 + Math.floor(r() * 81) : Math.floor(r() * 110);
    g[14] = pick(r, pr.eyes) + 6 * Math.floor(r() * 42);
    if (o.family) { // «фамильное ядро» рода (06 §14.6): нос, размер носа, челюсть, подбородок
      var fr = rng('fam:' + o.family);
      var core = [4, 5, 1, 2];
      for (i = 0; i < core.length; i++) {
        var base = Math.floor(fr() * 256), k = core[i];
        g[k] = k === 4 ? base : byte(base + (r() - 0.5) * 24);
      }
    }
    return g;
  }

  // Наследование: каждый ген — от отца или матери (50/50), мутация с вероятностью mutation.
  // Порядок вызовов ГСЧ на ген: выбор родителя, проверка мутации, [сдвиг] — важен для переноса в C#.
  function inheritDNA(childId, father, mother, o) {
    o = o || {};
    var mut = o.mutation == null ? 0.05 : o.mutation;
    var r = rng('inh:' + childId), out = [];
    for (var i = 0; i < 16; i++) {
      var v = (r() < 0.5 ? father : mother)[i];
      if (r() < mut) {
        var gk = GENES[i].kind, d = r();
        if (gk === 'idx') v = (v + (d < 0.5 ? 255 : 1)) % 256;
        else if (gk === 'pack') v = (v & 3) | (clamp((v >> 2) + (d < 0.5 ? -4 : 4), 0, 63) << 2);
        else v = byte(v + Math.round((d * 2 - 1) * 20));
      }
      out.push(v);
    }
    return out;
  }

  function encodeDNA(g) { var s = ''; for (var i = 0; i < 16; i++) s += (g[i] < 16 ? '0' : '') + g[i].toString(16); return s; }
  function decodeDNA(hex) { var g = []; for (var i = 0; i < 16; i++) g.push(parseInt(hex.substr(i * 2, 2), 16) || 0); return g; }

  function genes(g) {
    return {
      face: FACE[g[0] % 6], jaw: g[1] / 255, chin: g[2] / 255, cheek: g[3] / 255,
      nose: NOSE[g[4] % 8], noseSize: g[5] / 255, eyes: EYES[g[6] % 6], eyeSet: g[7] / 255,
      brows: BROWS[g[8] % 6], mouth: MOUTH[g[9] % 6], ears: g[10] % 4,
      tex: TEX[g[11] & 3], bald: (g[11] >> 2) / 63, tone: g[12] / 255, red: g[13] / 255,
      eyeColor: g[14] % 6, skin: g[15] / 255
    };
  }

  // Разрешить ДНК всего состава: явная ДНК > наследование от родителей > основатель (с ядром рода).
  function resolveCast(list) {
    var by = {}, memo = {};
    list.forEach(function (c) { by[c.id] = c; });
    function get(id) {
      if (memo[id]) return memo[id];
      var c = by[id];
      if (!c) return null;
      if (c.dna) return (memo[id] = typeof c.dna === 'string' ? decodeDNA(c.dna) : c.dna);
      var f = c.father ? get(c.father) : null, m = c.mother ? get(c.mother) : null;
      var d;
      if (f || m) {
        f = f || dnaFromId(id + ':father', { culture: c.culture });
        m = m || dnaFromId(id + ':mother', { culture: c.culture });
        d = inheritDNA(id, f, m);
      } else d = dnaFromId(id, { culture: c.culture, family: c.house || c.dynasty });
      return (memo[id] = d);
    }
    var out = {};
    list.forEach(function (c) { out[c.id] = get(c.id); });
    return out;
  }

  /* ---------- цвет ---------- */

  function hx(h) { return [parseInt(h.substr(1, 2), 16), parseInt(h.substr(3, 2), 16), parseInt(h.substr(5, 2), 16)]; }
  function toHex(c) { return '#' + c.map(function (v) { v = byte(v); return (v < 16 ? '0' : '') + v.toString(16); }).join(''); }
  function mix(a, b, t) { var A = hx(a), B = hx(b); return toHex([lerp(A[0], B[0], t), lerp(A[1], B[1], t), lerp(A[2], B[2], t)]); }
  function ramp(stops, t) {
    t = clamp(t, 0, 1) * (stops.length - 1);
    var i = Math.min(Math.floor(t), stops.length - 2);
    return mix(stops[i], stops[i + 1], t - i);
  }
  var INK = '#2a1b10', INK2 = '#5a4030', VELLUM = '#f1e6cc';
  var PIG = { // пигменты книжной миниатюры (согласованы с tokens.css: her-*, metal-*)
    gold: '#c99a3b', goldL: '#ead08a', goldD: '#86601f', silver: '#b8b8b0', silverD: '#6f706a', bronze: '#a0693a',
    gules: '#b42e28', vermil: '#c4482e', azure: '#2b5a97', lapis: '#34508a', vert: '#2f7543', verdi: '#4f8a68',
    purpure: '#6b356d', ochre: '#b48a45', umber: '#6b4a2e', white: '#efe7d4', linen: '#e4d9bf', black: '#2a2622',
    wool: '#8a7a62', sable: '#1e1a16', rose: '#b5534a'
  };
  var SKIN = ['#f3dcc4', '#ecd0b2', '#e3bf9b', '#d6ab84', '#c79870'];
  var HAIR = ['#1f1610', '#36241a', '#55382a', '#7a5534', '#9b7546', '#bb9a5f', '#d6c08a'];
  var RED = ['#6e2c18', '#94401f', '#b55a2a', '#c87a43'];
  var GROUNDS = { saxon: '#2c3f63', norse: '#5b2b22', norsegael: '#4b3226', gael: '#2f4a37', briton: '#57472a', frank: '#4b2d4d' };

  /* ---------- геометрия и запись путей ---------- */

  function n(v) { var s = (Math.round(v * 10) / 10).toString(); return s; }
  function P(p) { return n(p[0]) + ' ' + n(p[1]); }
  // Catmull-Rom -> кубические Безье. closed: замкнуть. Возвращает "M ... C ..." (+ Z).
  function spline(pts, closed, k) {
    k = k == null ? 1 / 6 : k;
    var m = pts.length, s = 'M' + P(pts[0]);
    var last = closed ? m : m - 1;
    for (var i = 0; i < last; i++) {
      var p0 = pts[closed ? (i - 1 + m) % m : Math.max(i - 1, 0)], p1 = pts[i], p2 = pts[(i + 1) % m],
        p3 = pts[closed ? (i + 2) % m : Math.min(i + 2, m - 1)];
      var c1 = [p1[0] + (p2[0] - p0[0]) * k, p1[1] + (p2[1] - p0[1]) * k];
      var c2 = [p2[0] - (p3[0] - p1[0]) * k, p2[1] - (p3[1] - p1[1]) * k];
      s += 'C' + P(c1) + ' ' + P(c2) + ' ' + P(p2);
    }
    return s + (closed ? 'Z' : '');
  }
  // Часть сплайна без начального M — для склейки контуров.
  function splineTail(pts) { return spline(pts, false).replace(/^M[^C]*/, ''); }
  function poly(pts, closed) { return 'M' + pts.map(P).join('L') + (closed ? 'Z' : ''); }

  /* ---------- персона: всё негенетическое ---------- */

  function ageStage(a) { return a < 3 ? 'infant' : a < 10 ? 'child' : a < 16 ? 'adolescent' : a < 30 ? 'youth' : a < 50 ? 'mature' : a < 65 ? 'elder' : 'old'; }
  var STAGE_RU = { infant: 'младенец', child: 'дитя', adolescent: 'отрок', youth: 'юность', mature: 'зрелость', elder: 'пожилой', old: 'старость' };
  var CLERGY = { archbishop: 1, bishop: 1, abbot: 1, abbess: 1, priest: 1, monk: 1, nun: 1, deacon: 1 };
  var EMOTIONS = ['calm', 'joy', 'sorrow', 'anger', 'fear', 'cunning', 'pain', 'grief'];
  var EMO_RU = { calm: 'спокойствие', joy: 'радость / торжество', sorrow: 'печаль', anger: 'гнев', fear: 'страх', cunning: 'хитрость', pain: 'боль', grief: 'скорбь' };

  // Выбор причёски, бороды и убора по культуре, полу, возрасту, рангу. Сид — id персонажа (не ген).
  function persona(o, G) {
    var r = rng('style:' + (o.seed || o.id || 'x'));
    var grp = group(o.culture), age = o.age == null ? 30 : o.age, st = ageStage(age), sex = o.sex === 'f' ? 'f' : 'm';
    var rank = o.rank || 'noble', clergy = !!CLERGY[rank];
    var p = { grp: grp, age: age, stage: st, sex: sex, rank: rank, clergy: clergy };
    var hairW, beardW;
    if (sex === 'm') {
      hairW = {
        saxon: [['short', 3.5], ['combed', 4.5], ['long', 2]], norse: [['long', 4], ['tied', 3.5], ['short', 2.5]],
        norsegael: [['long', 4], ['tied', 3], ['combed', 3]], gael: [['long', 6], ['combed', 4]],
        briton: [['combed', 5], ['long', 3], ['short', 2]], frank: [['short', 7], ['combed', 3]]
      }[grp];
      beardW = {
        saxon: [['none', 2.5], ['short', 2.5], ['full', 2], ['moustache', 2], ['pointed', 1]],
        norse: [['full', 3], ['long', 2.5], ['forked', 2], ['short', 1.5], ['moustache', 1]],
        norsegael: [['full', 3], ['forked', 3], ['long', 2], ['short', 2]],
        gael: [['forked', 3], ['pointed', 2.5], ['full', 2], ['short', 1.5], ['none', 1]],
        briton: [['full', 3], ['short', 3], ['pointed', 2], ['none', 2]],
        frank: [['moustache', 5], ['none', 3], ['short', 2]]
      }[grp];
      p.hair = pick(r, hairW);
      p.beard = pick(r, beardW);
      if (clergy) { p.hair = 'tonsure'; p.beard = r() < 0.85 ? 'none' : 'short'; }
      if (age < 17) p.beard = 'none';
      else if (age < 21 && (p.beard === 'long' || p.beard === 'forked')) p.beard = 'short';
      if (st === 'child' || st === 'infant') p.hair = st === 'infant' ? 'wisps' : (r() < 0.5 ? 'short' : 'combed');
      // облысение по возрасту и гену
      var b = G.bald * clamp((age - 28) / 40, 0, 1.2);
      p.recede = clamp(b * 1.4, 0, 1);
      if (!clergy && b > 0.62 && (p.hair === 'short' || p.hair === 'combed')) p.hair = 'bald';
    } else {
      var married = o.married != null ? o.married : age >= 18;
      p.married = married;
      if (rank === 'nun' || rank === 'abbess') p.hair = 'veil';
      else if (st === 'infant') p.hair = 'wisps';
      else if (st === 'child' || st === 'adolescent' || !married) p.hair = grp === 'norse' || grp === 'gael' || grp === 'norsegael' ? (r() < 0.6 ? 'braids' : 'loose') : (r() < 0.7 ? 'loose' : 'braids');
      else p.hair = grp === 'norse' ? (r() < 0.5 ? 'knot' : 'veil') : grp === 'gael' ? (r() < 0.5 ? 'veil' : 'braids') : 'veil';
      p.beard = 'none';
      p.recede = 0;
    }
    if (o.hair) p.hair = o.hair;
    if (o.beard) p.beard = o.beard;
    if (p.hair === 'tonsure') p.tonsure = o.tonsure || 'roman'; // 867: римская тонзура повсеместно (см. README)
    // головной убор
    var hw = 'none';
    if (rank === 'king') hw = grp === 'saxon' ? 'diadem' : grp === 'frank' ? 'crown' : (grp === 'norse' || grp === 'norsegael') ? 'none' : 'circlet';
    if (rank === 'queen') hw = 'circlet';
    if (sex === 'f' && !p.married && (rank === 'princess' || rank === 'noblewoman') && p.hair !== 'veil') hw = 'fillet';
    if ((rank === 'chieftain' || (rank === 'king' && (grp === 'norse' || grp === 'norsegael'))) && r() < 0.35 && p.hair !== 'long') hw = 'cap';
    if (o.helmet) hw = 'helmet';
    if (o.headwear) hw = o.headwear;
    p.headwear = hw;
    // одежда
    p.cloak = pick(r, {
      saxon: [[PIG.vermil, 2], [PIG.lapis, 2], [PIG.verdi, 1.5], [PIG.purpure, 1], [PIG.ochre, 1]],
      norse: [[PIG.gules, 2], [PIG.lapis, 1.5], [PIG.wool, 2], [PIG.verdi, 1]],
      norsegael: [[PIG.gules, 1.5], [PIG.verdi, 2], [PIG.wool, 2], [PIG.purpure, 1]],
      gael: [[PIG.verdi, 2], [PIG.purpure, 1.5], [PIG.gules, 1.5], [PIG.ochre, 1], [PIG.wool, 1]],
      briton: [[PIG.verdi, 1.5], [PIG.ochre, 1.5], [PIG.gules, 1.5], [PIG.lapis, 1], [PIG.wool, 1]],
      frank: [[PIG.purpure, 2], [PIG.gules, 2], [PIG.lapis, 1.5], [PIG.verdi, 1]]
    }[grp]);
    p.tunic = pick(r, [[PIG.linen, 2], [PIG.ochre, 1], [PIG.verdi, 1], [PIG.azure, 1], [PIG.rose, 1], [PIG.white, 1]]);
    if (p.tunic === p.cloak) p.tunic = PIG.linen;
    if (rank === 'king' || rank === 'queen') p.cloak = grp === 'frank' ? PIG.purpure : grp === 'norse' || grp === 'norsegael' ? PIG.gules : p.cloak;
    p.veil = pick(r, [[PIG.white, 3], [PIG.linen, 2], [PIG.azure, 1], [PIG.purpure, 1]]);
    if (rank === 'nun' || rank === 'abbess') p.veil = PIG.black;
    p.greyJitter = r() * 0.3 - 0.15;
    return p;
  }

  /* ---------- рендер ---------- */

  function render(dna, o) {
    o = o || {};
    if (typeof dna === 'string') dna = decodeDNA(dna);
    var G = genes(dna), p = persona(o, G);
    var uid = o.uid || ('p' + hash32(encodeDNA(dna) + JSON.stringify([o.seed || o.id, o.age, o.rank, o.emotion, o.sex, o.culture, o.dead, o.facing, o.px])).toString(36));
    var px = o.px || 256, lod = px < 90 ? 0 : px < 150 ? 1 : 2;
    var SW = px < 90 ? 1.9 : px < 150 ? 1.3 : 1; // утолщение линий на малых размерах
    var dead = !!o.dead, ill = !!o.ill;
    var emo = EMOTIONS.indexOf(o.emotion) >= 0 ? o.emotion : 'calm';
    function T(c) { // тонировка: сепия для умерших, бледность для больных
      if (dead) { var A = hx(c), l = (0.3 * A[0] + 0.59 * A[1] + 0.11 * A[2]) / 255; return ramp(['#2b1c10', '#7a5a3a', '#d8c39a', '#f2e6c8'], l); }
      return c;
    }
    var out = [];
    function add(s) { out.push(s); }
    function path(d, fill, stroke, sw, extra) {
      return '<path d="' + d + '" fill="' + (fill ? T(fill) : 'none') + '"' + (stroke ? ' stroke="' + T(stroke) + '" stroke-width="' + n(sw * SW) + '"' : '') + (extra || '') + '/>';
    }

    var age = p.age, st = p.stage, fem = p.sex === 'f';
    var c = st === 'infant' ? 1 : clamp((15 - age) / 12, 0, 1); c = c * c * (3 - 2 * c); // «детскость»
    var old = clamp((age - 45) / 30, 0, 1);
    var build = o.build || 'normal';

    // --- лицо: размеры по генам ---
    var FS = { oval: [29, 0.78, 6, 0], round: [31, 0.86, 7.5, -2], long: [27.5, 0.75, 5.5, 4], square: [30, 0.92, 8.5, 0], heart: [30, 0.7, 4.5, 1], diamond: [28, 0.75, 5, 1] }[G.face];
    var W = FS[0] + (fem ? -1.3 : 0) + (build === 'stout' ? 2 : build === 'thin' ? -1.5 : 0) - c * 1;
    var jawF = FS[1] + (G.jaw - 0.5) * 0.14 + (fem ? -0.06 : 0) + (build === 'stout' ? 0.08 : 0) - c * 0.04;
    var chinW = FS[2] + (G.chin - 0.5) * 3 - (fem ? 1 : 0);
    var cx = 80, yaw = 0.3;
    var top = lerp(34, 41, c), browY = lerp(70, 77, c), eyeY = lerp(77, 84, c), noseY = lerp(95, 96.5, c), mouthY = lerp(104.5, 103.5, c);
    var chinY = lerp(121 + FS[3] + (G.chin - 0.5) * 5 - (fem ? 2.5 : 0), 114, c), jawY = lerp(109 + FS[3] * 0.5, 106, c);
    if (old > 0) { jawY += old * 2; chinY += old * 1; }
    var jw = W * jawF;
    var midX = cx + W * Math.sin(yaw);
    function X(u, R) { return cx + (R || W) * Math.sin(u * Math.PI / 2 + yaw); }
    var cheekB = (G.cheek - 0.5) * 3;
    var chinX = midX + 1.2;

    var headPts = [
      [cx + W * 0.99, browY - 7], [cx + W * 0.87, top + 13], [cx + W * 0.36, top + 0.5], [cx - W * 0.38, top + 0.5],
      [cx - W * 0.96, top + 15], [cx - W * 1.1, browY + 1], [cx - W * 1.04, eyeY + 12], [cx - jw, jawY],
      [chinX - chinW - 3, chinY - 3.5], [chinX, chinY], [chinX + chinW * 0.75, chinY - 2.2], [cx + jw * 0.98, jawY - 6],
      [cx + W * 0.97, noseY - 3], [cx + W * 1.03 + cheekB, eyeY + 3], [cx + W * 0.98, browY + 1.5]
    ];
    if (build === 'stout' || old > 0.5) headPts.splice(8, 0, [cx - jw * 0.55, jawY + 6 + old * 2]);
    var headD = spline(headPts, true);

    // --- цвета ---
    var skin = ramp(SKIN, G.skin * 0.85 + (p.grp === 'norse' ? -0.05 : 0));
    if (ill) skin = mix(skin, '#c9c9a0', 0.35);
    var skinSh = mix(skin, '#8a5a3c', 0.32), skinHi = mix(skin, '#fff6e6', 0.35);
    var hairBase = G.red > 0.68 ? ramp(RED, (G.red - 0.68) / 0.32 * 0.6 + G.tone * 0.4) : ramp(HAIR, G.tone * (1 - c * 0.15) + c * 0.12);
    var grey = clamp((age - 34) / 36 + p.greyJitter, 0, 1); grey = grey * grey;
    var hairC = mix(hairBase, '#d9d4c8', grey * 0.9);
    var hairD = mix(hairC, INK, 0.45), browC = mix(mix(hairBase, '#cfcabd', grey * 0.6), INK, 0.2);
    var lipC = mix(skin, PIG.vermil, fem ? 0.42 : 0.3);
    var eyeC = EYECOL[G.eyeColor];

    // --- ранг: металл рамки ---
    var royal = { king: 1, queen: 1, prince: 1, princess: 1 }[p.rank], nobleR = { ealdorman: 1, chieftain: 1, noble: 1, noblewoman: 1 }[p.rank];
    var metal = p.clergy ? ({ archbishop: 'gold', bishop: 'gold', abbot: 'bronze', abbess: 'bronze' }[p.rank] || 'bronze') : royal ? 'gold' : nobleR ? 'silver' : p.rank === 'thegn' ? 'bronze' : 'ink';
    var MET = { gold: [PIG.goldL, PIG.gold, PIG.goldD], silver: ['#e6e6df', PIG.silver, PIG.silverD], bronze: ['#d9a66e', PIG.bronze, '#64401f'], ink: ['#cbb991', '#a08a62', '#5f4c33'] }[metal];

    var defs = [];
    var frameD = 'M6 196V62A74 56 0 0 1 154 62V196Z', innerD = 'M12 192V63A68 50 0 0 1 148 63V192Z';
    defs.push('<clipPath id="' + uid + 'f"><path d="' + innerD + '"/></clipPath>');
    defs.push('<clipPath id="' + uid + 'h"><path d="' + headD + '"/></clipPath>');
    defs.push('<linearGradient id="' + uid + 'g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="' + T(MET[0]) + '"/><stop offset=".5" stop-color="' + T(MET[1]) + '"/><stop offset="1" stop-color="' + T(MET[2]) + '"/></linearGradient>');

    // --- фон: плашка культуры + орнамент ---
    var ground = o.ground || GROUNDS[p.grp];
    var bg = [];
    bg.push(path(innerD, ground));
    if (lod >= 1) {
      var motif = {
        saxon: 'M5 2v6M2 5h6', norse: 'M0 8l4-6 4 6', norsegael: 'M0 8l4-6 4 6', gael: 'M5 5m-2 0a2 2 0 1 0 4 0a2 2 0 1 0-4 0',
        briton: 'M5 1l4 4-4 4-4-4z', frank: 'M5 2l1 3 3 0-2.5 2 1 3-2.5-2-2.5 2 1-3-2.5-2 3 0z'
      }[p.grp];
      defs.push('<pattern id="' + uid + 'p" width="10" height="10" patternUnits="userSpaceOnUse"><path d="' + motif + '" fill="none" stroke="' + T(PIG.goldL) + '" stroke-width=".7" opacity=".28"/></pattern>');
      bg.push('<path d="' + innerD + '" fill="url(#' + uid + 'p)"/>');
      // светлый ореол-отмывка за головой (не нимб: без контура)
      bg.push('<ellipse cx="' + n(cx + 2) + '" cy="' + n(browY + 4) + '" rx="54" ry="58" fill="' + T(mix(ground, VELLUM, 0.22)) + '" opacity=".55"/>');
    }

    var fig = []; // фигура (зеркалится при facing:left)
    function F(s) { fig.push(s); }

    // --- тело и одежда ---
    var bs = 1 - c * 0.28; // ширина плеч
    function bx(x) { return cx + (x - cx) * bs; }
    var nb = lerp(150, 146, c);
    var neckL = cx - W * (fem ? 0.55 : 0.62) * (build === 'stout' ? 1.15 : 1), neckR = cx + W * (fem ? 0.52 : 0.6) * (build === 'stout' ? 1.15 : 1);
    var shoulderY = lerp(160, 166, c);
    var bodyD = 'M' + n(bx(-4)) + ' 200L' + n(bx(1)) + ' ' + n(shoulderY + 24) + 'C' + n(bx(5)) + ' ' + n(shoulderY + 9) + ' ' + n(bx(20)) + ' ' + n(shoulderY + 2) + ' ' + n(bx(38)) + ' ' + n(shoulderY - 1) +
      'C' + n(bx(50)) + ' ' + n(shoulderY - 4) + ' ' + n(neckL - 2) + ' ' + n(nb + 1) + ' ' + n(neckL) + ' ' + n(nb - 3) + 'L' + n(neckR) + ' ' + n(nb - 4) +
      'C' + n(neckR + 4) + ' ' + n(nb + 1) + ' ' + n(bx(118)) + ' ' + n(shoulderY - 5) + ' ' + n(bx(132)) + ' ' + n(shoulderY - 1) +
      'C' + n(bx(146)) + ' ' + n(shoulderY + 4) + ' ' + n(bx(155)) + ' ' + n(shoulderY + 16) + ' ' + n(bx(163)) + ' 200Z';
    var necklineD = 'M' + n(neckL - 1) + ' ' + n(nb - 2) + 'Q' + n(midX - 4) + ' ' + n(nb + 13) + ' ' + n(neckR + 1) + ' ' + n(nb - 3);
    var B = [bx(42), shoulderY + 1]; // фибула на правом плече фигуры (слева для зрителя)
    var hemGold = royal || p.rank === 'ealdorman' || p.rank === 'noblewoman' || p.rank === 'chieftain';
    var bodyBits = [];
    function bodyHatch(clipD, x0) { // гравюрная штриховка теневой стороны одежды
      if (lod < 2) return '';
      var id = uid + 'c' + bodyBits.length;
      defs.push('<clipPath id="' + id + '"><path d="' + clipD + '"/></clipPath>');
      var d = '';
      for (var y = shoulderY - 6; y < 206; y += 2.6) d += 'M' + n(x0 + (y - shoulderY) * 0.25) + ' ' + n(y) + 'l26 -9';
      bodyBits.push(1);
      return '<path d="' + d + '" stroke="' + T(INK) + '" stroke-width=".45" opacity=".55" clip-path="url(#' + id + ')"/>';
    }

    if (st === 'infant') {
      F(path(bodyD, PIG.white, INK, 1.1));
      F(path('M' + n(bx(30)) + ' 176Q80 168 ' + n(bx(132)) + ' 178M' + n(bx(24)) + ' 190Q80 180 ' + n(bx(140)) + ' 192', null, INK2, 0.7));
    } else if (p.clergy && !fem) {
      // казула (колоколом), амикт, орфрей; паллий у архиепископа; у монаха — ряса с куколем
      var monk = p.rank === 'monk' || p.rank === 'abbot';
      var vest = monk ? (p.grp === 'gael' ? '#d8cfbb' : '#2f2a26') : p.rank === 'archbishop' ? PIG.purpure : p.rank === 'bishop' ? PIG.vermil : PIG.verdi;
      var chas = 'M' + n(bx(-4)) + ' 200C' + n(bx(4)) + ' ' + n(shoulderY + 12) + ' ' + n(bx(24)) + ' ' + n(shoulderY - 4) + ' ' + n(neckL) + ' ' + n(nb - 3) + 'L' + n(neckR) + ' ' + n(nb - 4) + 'C' + n(bx(136)) + ' ' + n(shoulderY - 4) + ' ' + n(bx(156)) + ' ' + n(shoulderY + 12) + ' ' + n(bx(164)) + ' 200Z';
      F(path(chas, vest, INK, 1.2));
      F(bodyHatch(chas, bx(112)));
      if (monk) {
        F(path('M' + n(neckL - 14) + ' ' + n(nb + 8) + 'C' + n(neckL - 12) + ' ' + n(nb - 8) + ' ' + n(neckR + 10) + ' ' + n(nb - 10) + ' ' + n(neckR + 14) + ' ' + n(nb + 6) + 'C' + n(neckR) + ' ' + n(nb + 2) + ' ' + n(neckL) + ' ' + n(nb + 2) + ' ' + n(neckL - 14) + ' ' + n(nb + 8) + 'Z', mix(vest, INK, 0.15), INK, 1));
        F(path('M' + n(bx(40)) + ' 186q8 8 4 14M' + n(bx(122)) + ' 184q-6 8-2 16', null, INK, 0.6));
      } else {
        F(path('M' + n(midX - 4) + ' ' + n(nb + 8) + 'L' + n(midX - 5) + ' 200h9L' + n(midX + 4) + ' ' + n(nb + 8) + 'Z', PIG.gold, INK, 0.8));
        F(path(necklineD, null, PIG.white, 5.5) + path(necklineD, null, INK, 0.6));
        if (p.rank === 'archbishop') {
          var pal = 'M' + n(neckL - 9) + ' ' + n(nb + 6) + 'Q' + n(midX - 2) + ' ' + n(nb + 26) + ' ' + n(neckR + 9) + ' ' + n(nb + 4) + 'M' + n(midX - 0.5) + ' ' + n(nb + 15) + 'V200';
          F(path(pal, null, INK, 7) + path(pal, null, PIG.white, 5.4));
          F(path('M' + n(midX - 0.5) + ' ' + n(nb + 27) + 'v6m-3-3h6M' + n(midX - 0.5) + ' ' + n(nb + 42) + 'v6m-3-3h6M' + n(neckL - 3) + ' ' + n(nb + 9) + 'v5m-2.5-2.5h5M' + n(neckR + 3) + ' ' + n(nb + 8) + 'v5m-2.5-2.5h5', null, INK, 1.4));
        }
      }
      if (p.rank === 'bishop' || p.rank === 'archbishop' || p.rank === 'abbot' || p.rank === 'abbess') {
        // посох (островной посох-крюк), вне фигуры справа
        F(path('M138 200V86', null, PIG.goldD, 3.2) + path('M138 200V86', null, PIG.gold, 1.8) + path('M138 88c0-14 16-14 16-3 0 7-8 8-9 3', null, PIG.goldD, 3.4) + path('M138 88c0-14 16-14 16-3 0 7-8 8-9 3', null, PIG.goldL, 1.6));
      }
      F(path('M' + n(midX - 2) + ' ' + n(nb + 30) + 'v12m-5-7h10', null, p.rank === 'priest' ? PIG.goldL : 'none', 0));
    } else if (fem) {
      F(path(bodyD, p.tunic, INK, 1.2));
      // мантия на оба плеча, застёгнута фибулой на груди
      var mL = 'M' + n(bx(-4)) + ' 200L' + n(bx(1)) + ' ' + n(shoulderY + 24) + 'C' + n(bx(5)) + ' ' + n(shoulderY + 9) + ' ' + n(bx(20)) + ' ' + n(shoulderY + 2) + ' ' + n(bx(38)) + ' ' + n(shoulderY - 1) + 'C' + n(bx(50)) + ' ' + n(shoulderY - 3) + ' ' + n(neckL - 4) + ' ' + n(nb + 3) + ' ' + n(neckL - 2) + ' ' + n(nb + 6) + 'C' + n(neckL + 2) + ' ' + n(nb + 16) + ' ' + n(midX - 6) + ' ' + n(nb + 28) + ' ' + n(midX - 9) + ' 200Z';
      var mR = 'M' + n(bx(163)) + ' 200C' + n(bx(155)) + ' ' + n(shoulderY + 16) + ' ' + n(bx(146)) + ' ' + n(shoulderY + 4) + ' ' + n(bx(132)) + ' ' + n(shoulderY - 1) + 'C' + n(bx(118)) + ' ' + n(shoulderY - 5) + ' ' + n(neckR + 5) + ' ' + n(nb + 1) + ' ' + n(neckR + 2) + ' ' + n(nb + 4) + 'C' + n(neckR - 2) + ' ' + n(nb + 16) + ' ' + n(midX + 6) + ' ' + n(nb + 28) + ' ' + n(midX + 8) + ' 200Z';
      if (st !== 'child') {
        F(path(mL, p.cloak, INK, 1.2) + path(mR, p.cloak, INK, 1.2));
        F(bodyHatch(mR, bx(110)));
        if (hemGold) F(path('M' + n(neckL - 1) + ' ' + n(nb + 7) + 'C' + n(neckL + 3) + ' ' + n(nb + 17) + ' ' + n(midX - 6) + ' ' + n(nb + 29) + ' ' + n(midX - 8) + ' 200M' + n(neckR + 1) + ' ' + n(nb + 5) + 'C' + n(neckR - 3) + ' ' + n(nb + 17) + ' ' + n(midX + 5) + ' ' + n(nb + 29) + ' ' + n(midX + 7) + ' 200', null, PIG.gold, 2.2));
        F(path('M' + n(bx(24)) + ' 178q6 10 4 22M' + n(bx(136)) + ' 176q-6 10-4 24', null, INK, 0.6));
      }
      F(path(necklineD, null, hemGold ? PIG.gold : mix(p.tunic, INK, 0.3), 2.6) + path(necklineD, null, INK, 0.5));
    } else {
      // мужчина: туника + плащ, застёгнутый на правом плече
      F(path(bodyD, p.tunic, INK, 1.2));
      var cloakFar = 'M' + n(neckR - 2) + ' ' + n(nb - 1) + 'C' + n(neckR + 6) + ' ' + n(nb + 3) + ' ' + n(bx(118)) + ' ' + n(shoulderY - 4) + ' ' + n(bx(132)) + ' ' + n(shoulderY) +
        'C' + n(bx(146)) + ' ' + n(shoulderY + 5) + ' ' + n(bx(155)) + ' ' + n(shoulderY + 16) + ' ' + n(bx(163)) + ' 200L' + n(midX + 2) + ' 200C' + n(midX + 3) + ' 184 ' + n(neckR - 4) + ' ' + n(nb + 12) + ' ' + n(neckR - 2) + ' ' + n(nb - 1) + 'Z';
      var cloakNear = 'M' + n(bx(-4)) + ' 200L' + n(bx(1)) + ' ' + n(shoulderY + 24) + 'C' + n(bx(5)) + ' ' + n(shoulderY + 9) + ' ' + n(bx(20)) + ' ' + n(shoulderY + 1) + ' ' + n(B[0]) + ' ' + n(B[1]) +
        'C' + n(B[0] + 6) + ' ' + n(B[1] + 12) + ' ' + n(B[0] + 10) + ' 186 ' + n(B[0] + 12) + ' 200Z';
      var tunicVis = !(st === 'child');
      if (tunicVis) {
        F(path(cloakFar, p.cloak, INK, 1.2) + path(cloakNear, p.cloak, INK, 1.2));
        F(bodyHatch(cloakFar, bx(112)));
        // складки
        F(path('M' + n(neckR + 4) + ' ' + n(nb + 8) + 'C' + n(neckR + 4) + ' ' + n(nb + 22) + ' ' + n(midX + 10) + ' 186 ' + n(midX + 12) + ' 200M' + n(bx(118)) + ' ' + n(shoulderY + 6) + 'q-4 16 0 34M' + n(B[0] - 2) + ' ' + n(B[1] + 4) + 'q-10 14-12 34M' + n(B[0] + 1) + ' ' + n(B[1] + 5) + 'q-2 16 2 30', null, INK, 0.7));
        if (hemGold) F(path('M' + n(B[0]) + ' ' + n(B[1]) + 'C' + n(B[0] + 6) + ' ' + n(B[1] + 12) + ' ' + n(B[0] + 10) + ' 186 ' + n(B[0] + 12) + ' 200M' + n(neckR - 2) + ' ' + n(nb - 1) + 'C' + n(neckR - 4) + ' ' + n(nb + 12) + ' ' + n(midX + 3) + ' 184 ' + n(midX + 2) + ' 200', null, PIG.gold, 2.4));
      }
      F(path(necklineD, null, royal || nobleR ? PIG.gold : mix(p.tunic, INK, 0.35), 3) + path(necklineD, null, INK, 0.5));
      if (lod >= 1) F(path(necklineD, null, royal || nobleR ? PIG.goldL : PIG.linen, 0.9, ' stroke-dasharray=".8 2.2"'));
      // украшения: фибула / кольцевая брошь / гривна и браслеты
      if (tunicVis) {
        var gg = p.grp;
        if (gg === 'gael' || gg === 'briton' || gg === 'norsegael') { // кольцевая (пеннанулярная) брошь
          var bm = royal || nobleR ? PIG.silver : PIG.bronze;
          F('<circle cx="' + n(B[0]) + '" cy="' + n(B[1]) + '" r="5.2" fill="none" stroke="' + T(INK) + '" stroke-width="' + n(3.4 * SW) + '"/><circle cx="' + n(B[0]) + '" cy="' + n(B[1]) + '" r="5.2" fill="none" stroke="' + T(bm) + '" stroke-width="' + n(2 * SW) + '"/>' + path('M' + n(B[0] - 7) + ' ' + n(B[1] - 7) + 'L' + n(B[0] + 9) + ' ' + n(B[1] + 12), null, bm, 1.2));
        } else {
          var disc = gg === 'frank' || royal ? PIG.gold : PIG.silver;
          F('<circle cx="' + n(B[0]) + '" cy="' + n(B[1]) + '" r="5.4" fill="' + T(disc) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.9 * SW) + '"/>' + path('M' + n(B[0] - 3.4) + ' ' + n(B[1]) + 'h6.8M' + n(B[0]) + ' ' + n(B[1] - 3.4) + 'v6.8', null, gg === 'saxon' ? PIG.sable : PIG.gules, 1.3) + '<circle cx="' + n(B[0]) + '" cy="' + n(B[1]) + '" r="1.3" fill="' + T(PIG.goldL) + '"/>');
          if (gg === 'frank' && royal) F(path('M' + n(B[0] - 2) + ' ' + n(B[1] + 5) + 'v5M' + n(B[0] + 2) + ' ' + n(B[1] + 5) + 'v5', null, PIG.goldD, 0.8));
        }
        if ((gg === 'norse' || gg === 'norsegael') && (royal || nobleR)) {
          // гривна (шейное кольцо) и браслеты на плече — находки IX в. [A как предметы]
          var nr = 'M' + n(neckL - 3) + ' ' + n(nb + 1) + 'Q' + n(midX - 3) + ' ' + n(nb + 15) + ' ' + n(neckR + 3) + ' ' + n(nb);
          F(path(nr, null, INK, 4) + path(nr, null, PIG.silver, 2.6) + path(nr, null, PIG.silverD, 0.7, ' stroke-dasharray="1.5 1.5"'));
          F(path('M' + n(bx(14)) + ' 186l20 3M' + n(bx(13)) + ' 191l20 3', null, INK, 3.4) + path('M' + n(bx(14)) + ' 186l20 3M' + n(bx(13)) + ' 191l20 3', null, PIG.silver, 2));
        }
      }
    }

    // --- шея ---
    var neckD = 'M' + n(neckL) + ' ' + n(jawY - 6) + 'C' + n(neckL - 0.5) + ' ' + n(jawY + 18) + ' ' + n(neckL - 1) + ' ' + n(nb - 4) + ' ' + n(neckL - 2) + ' ' + n(nb + 4) +
      'Q' + n(midX - 4) + ' ' + n(nb + 12) + ' ' + n(neckR + 2) + ' ' + n(nb + 2) + 'C' + n(neckR + 1) + ' ' + n(nb - 8) + ' ' + n(neckR) + ' ' + n(chinY + 6) + ' ' + n(neckR - 2) + ' ' + n(chinY - 8) + 'Z';

    // --- волосы: задняя масса ---
    var v = G.tex === 'curly' ? 5.5 : G.tex === 'thick' ? 4.5 : G.tex === 'wavy' ? 4 : 3;
    if (fem) v += 1;
    function outer(vv) {
      return [[cx + W * 1.0 + vv * 0.5, browY - 5], [cx + W * 0.9 + vv * 0.8, top + 12 - vv * 0.3], [cx + W * 0.38, top - vv], [cx - W * 0.4, top - vv], [cx - W * 0.98 - vv, top + 14], [cx - W * 1.14 - vv, browY + 2]];
    }
    var backHair = '', frontHair = '', strands = '', partLine = '';
    var hl = function (rec) { // линия роста волос: от дальнего виска к ближнему и вниз висок
      return [[cx + W * 0.97, browY - 6 - rec * 3], [cx + W * 0.7, browY - 13 - rec * 7], [midX - 1, browY - 16 - rec * 12], [cx - W * 0.32, browY - 14 - rec * 9], [cx - W * 0.7, browY - 9 - rec * 5], [cx - W * 0.78, eyeY + 1]];
    };
    var rec = p.recede || 0;
    var H = p.hair, long = 0;
    if (H === 'long') long = fem ? 34 : 26;
    if (H === 'loose') long = 40;
    if (H === 'tonsure' && p.tonsure === 'insular') long = 18;
    if (long) {
      var L = nb + long - 150 + 150;
      backHair = spline([[cx - W * 0.4, top + 2], [cx - W * 1.12 - v, browY - 4], [cx - W * 1.22 - v, jawY], [cx - W * 1.2 - v, L - 6], [cx - W * 0.95, L + 2], [cx - W * 0.4, L - 4], [cx + W * 0.4, L - 8],
        [cx + W * 0.95 + v * 0.5, L - 4], [cx + W * 1.12 + v * 0.6, jawY + 6], [cx + W * 1.05 + v * 0.6, browY - 2], [cx + W * 0.5, top + 2]], true);
    } else if (H === 'tied') {
      backHair = spline([[cx - W * 0.9, browY + 6], [cx - W * 1.32 - v, noseY + 2], [cx - W * 1.2 - v, jawY + 22], [cx - W * 1.0, nb + 14], [cx - W * 0.95, jawY + 10], [cx - W * 0.92, noseY + 4]], true);
    } else if (H === 'knot') {
      backHair = spline([[cx - W * 0.95, browY + 2], [cx - W * 1.38 - v, browY + 2], [cx - W * 1.42 - v, noseY + 4], [cx - W * 1.05, noseY + 8]], true);
    }

    // --- волосы: передняя масса ---
    var o6 = outer(v);
    if (H === 'short' || H === 'combed' || H === 'long' || H === 'tied' || H === 'tonsure' || H === 'loose' || H === 'braids' || H === 'knot' || H === 'wisps') {
      var hline = hl(H === 'loose' || H === 'braids' ? 0 : rec);
      var down = H === 'short' || H === 'tied' || H === 'wisps' ? 0 : H === 'combed' ? 1 : 2;
      if (H === 'tonsure' && p.tonsure === 'roman') down = 0;
      var nearSide;
      if (down === 0) nearSide = [[cx - W * 1.15 - v * 0.6, eyeY + 2], [cx - W * 1.03, noseY + 2], [cx - W * 0.92, noseY - 1], [cx - W * 0.8, eyeY + 3]];
      else if (down === 1) nearSide = [[cx - W * 1.16 - v * 0.8, eyeY + 4], [cx - W * 1.08, noseY + 6], [cx - W * 0.84, noseY + 4], [cx - W * 0.74, eyeY + 3]];
      else nearSide = [[cx - W * 1.2 - v, eyeY + 8], [cx - W * 1.14, jawY + 8], [cx - W * 0.86, jawY + 2], [cx - W * 0.8, noseY], [cx - W * 0.72, eyeY + 2]];
      if (fem && (H === 'loose' || H === 'braids')) { // пробор по центру, волосы закрывают уши
        hline = [[cx + W * 0.97, browY - 2], [cx + W * 0.78, browY - 12], [midX + 1, browY - 17], [cx - W * 0.3, browY - 15], [cx - W * 0.66, browY - 8], [cx - W * 0.74, eyeY + 2]];
      }
      var pts = o6.concat(nearSide);
      frontHair = spline(pts, false) + 'L' + P(hline[hline.length - 1]) + splineTail(hline.slice().reverse()) + 'Z';
      if (H === 'wisps') frontHair = spline([[cx + W * 0.85, top + 14], [cx + W * 0.3, top + 1], [cx - W * 0.5, top + 2], [cx - W * 0.9, top + 14], [cx - W * 0.5, top + 8], [cx, top + 7], [cx + W * 0.5, top + 9]], true);
      // пряди
      if (lod >= 1 && H !== 'wisps') {
        var root = [midX - 2 + (fem ? 2 : 0), top + 1];
        var tips = [];
        var sh = o6.concat(nearSide);
        var nT = lod === 2 ? 15 : 8;
        for (var i = 0; i <= nT; i++) {
          var t = i / nT;
          var a = hline[Math.min(Math.floor(t * (hline.length - 1)), hline.length - 2)], b2 = hline[Math.min(Math.floor(t * (hline.length - 1)) + 1, hline.length - 1)];
          var f = t * (hline.length - 1) - Math.floor(t * (hline.length - 1));
          if (t === 1) f = 1;
          tips.push([lerp(a[0], b2[0], f), lerp(a[1], b2[1], f)]);
        }
        var wav = G.tex === 'wavy' ? 3 : G.tex === 'curly' ? 4.5 : 1.2;
        tips.forEach(function (tp, k) {
          var mx = (root[0] + tp[0]) / 2 + (k % 2 ? wav : -wav) * 0.6, my = (root[1] + tp[1]) / 2 - 3;
          strands += 'M' + P(root) + 'Q' + n(mx) + ' ' + n(my) + ' ' + P(tp);
        });
        // пряди по наружному контуру и вниз по ближней стороне
        for (var j = 1; j < sh.length - 1; j++) {
          var q = sh[j], q2 = [lerp(q[0], cx - W * 0.2, 0.42), lerp(q[1], top + 22, 0.42)];
          strands += 'M' + P(q2) + 'Q' + n(lerp(q2[0], q[0], 0.5) + wav) + ' ' + n(lerp(q2[1], q[1], 0.5)) + ' ' + P(q);
        }
        if (H === 'combed' || H === 'long' || H === 'loose' || H === 'braids') partLine = 'M' + n(midX - 1) + ' ' + n(hline[2][1] + 0.5) + 'Q' + n(midX - 2) + ' ' + n(top + 8) + ' ' + n(cx - 1) + ' ' + n(top);
      }
    }
    var tonsureD = '';
    if (H === 'tonsure') {
      if (p.tonsure === 'roman') tonsureD = 'M' + n(cx - W * 0.72) + ' ' + n(top + 6) + 'C' + n(cx - W * 0.6) + ' ' + n(top + 15) + ' ' + n(cx + W * 0.6) + ' ' + n(top + 16) + ' ' + n(cx + W * 0.84) + ' ' + n(top + 7) + 'L' + n(cx + W * 0.9) + ' ' + n(top - 6) + 'L' + n(cx - W * 0.8) + ' ' + n(top - 6) + 'Z';
      else tonsureD = 'M' + n(cx - W * 0.86) + ' ' + n(browY + 2) + 'C' + n(cx - W * 0.7) + ' ' + n(top + 8) + ' ' + n(cx - W * 0.2) + ' ' + n(top + 2) + ' ' + n(cx + W * 0.2) + ' ' + n(top) + 'L' + n(cx + W * 1.2) + ' ' + n(top - 8) + 'L' + n(cx + W * 1.2) + ' ' + n(browY) + 'Z';
    }
    if (H === 'bald') {
      frontHair = spline([[cx - W * 0.82, browY - 4], [cx - W * 1.12 - v * 0.6, browY - 2], [cx - W * 1.17 - v * 0.6, eyeY + 6], [cx - W * 1.05, noseY + 2], [cx - W * 0.92, noseY - 1], [cx - W * 0.86, eyeY + 2]], true);
    }

    // --- борода и усы ---
    var beardD = '', mousD = '', beardStr = '';
    var bd = p.beard;
    var mL = [X(-0.26, W * 0.95), mouthY], mR = [X(0.24, W * 0.95), mouthY];
    var BL = { short: 3, full: 9, pointed: 14, long: 24, forked: 20, moustache: 0, none: 0 }[bd] || 0;
    if (BL) {
      var bp = [[cx - W * 0.98, eyeY + 3], [cx - W * 0.72, noseY], [mL[0] - 3, mouthY - 0.5], [midX + 1, mouthY + 4.5], [mR[0] + 2.5, mouthY - 1], [cx + W * 0.92, noseY - 3],
        [cx + W * 0.98 + 0.5, jawY - 6]];
      var low = [];
      if (bd === 'forked') low = [[chinX + chinW + 4, chinY + BL * 0.5], [chinX + 4, chinY + BL], [chinX + 0.5, chinY + BL * 0.55], [chinX - 3.5, chinY + BL * 0.95], [cx - jw - 1, jawY + 5]];
      else if (bd === 'pointed') low = [[chinX + chinW + 3, chinY + BL * 0.35], [chinX + 1.5, chinY + BL], [cx - jw * 0.6, jawY + 8], [cx - jw - 2, jawY + 3]];
      else if (bd === 'long') low = [[cx + jw * 0.98 + 2, jawY + 8], [chinX + chinW + 4, chinY + BL * 0.8], [chinX - 1, chinY + BL], [cx - jw * 0.7, jawY + BL * 0.75], [cx - jw - 2, jawY + 6]];
      else low = [[chinX + chinW + 2, chinY + BL * 0.5 - 1], [chinX + 0.5, chinY + BL], [chinX - chinW - 5, chinY + BL * 0.6 - 1], [cx - jw - 1.5, jawY + 2]];
      var all = bp.concat(low);
      beardD = spline(all, true);
      if (lod >= 1) {
        for (var s2 = 0; s2 < (lod === 2 ? 14 : 7); s2++) {
          var t2 = s2 / (lod === 2 ? 13 : 6);
          var x0 = lerp(cx - W * 0.92, cx + W * 0.9, t2), y0 = lerp(eyeY + 6, noseY + 2, Math.abs(t2 - 0.45) < 0.25 ? 1 : 0.4);
          var x1 = lerp(cx - jw, chinX + chinW + 3, t2) + (t2 - 0.5) * 2, y1 = chinY + BL * (1 - Math.abs(t2 - 0.55) * 1.2) - 1;
          beardStr += 'M' + n(x0) + ' ' + n(y0) + 'Q' + n((x0 + x1) / 2 + (s2 % 2 ? 2 : -2)) + ' ' + n((y0 + y1) / 2) + ' ' + n(x1) + ' ' + n(y1);
        }
        if (bd === 'long' && (p.grp === 'norse' || p.grp === 'norsegael')) { // косица в бороде
          for (var k2 = 0; k2 < 4; k2++) beardStr += 'M' + n(chinX - 3) + ' ' + n(chinY + 6 + k2 * 4) + 'l3 2.5 3-2.5';
        }
      }
    }
    if (bd !== 'none' && bd) {
      var droop = bd === 'moustache' ? (p.grp === 'frank' ? 5 : 7) : 2;
      mousD = 'M' + n(mL[0] - 2.5) + ' ' + n(mouthY + droop) + 'C' + n(mL[0] - 2) + ' ' + n(mouthY - 3) + ' ' + n(midX - 3) + ' ' + n(noseY + 1) + ' ' + n(midX + 1.5) + ' ' + n(noseY + 3.5) +
        'C' + n(midX + 5) + ' ' + n(noseY + 1) + ' ' + n(mR[0] + 1) + ' ' + n(mouthY - 3) + ' ' + n(mR[0] + 2) + ' ' + n(mouthY + droop * 0.8) +
        'C' + n(mR[0] - 1) + ' ' + n(mouthY - 0.5) + ' ' + n(midX + 4) + ' ' + n(mouthY - 2.2) + ' ' + n(midX + 1.5) + ' ' + n(mouthY - 1.5) + 'C' + n(midX - 2) + ' ' + n(mouthY - 2.2) + ' ' + n(mL[0] + 1) + ' ' + n(mouthY - 0.5) + ' ' + n(mL[0] - 2.5) + ' ' + n(mouthY + droop) + 'Z';
    }

    // --- эмоции: параметры ---
    var E = { calm: [0, 0, 1, 0, 0], joy: [-1.2, -0.6, 0.85, 1, 0], sorrow: [-2.2, 0.8, 0.82, -0.7, 0], anger: [2.6, -1.4, 0.8, -0.5, 0], fear: [-2.4, -2.2, 1.25, -0.3, 1], cunning: [0.6, -0.8, 0.72, 0.5, 0], pain: [-1.6, 1, 0.45, -0.8, 1], grief: [-2.8, 1.2, 0.65, -1, 0] }[emo];
    var browIn = E[0], browOut = E[1], open = E[2] * (old > 0.6 ? 0.9 : 1), smile = E[3], mouthOpen = E[4];

    // --- лицо: черты ---
    var feat = [];
    function FT(s) { feat.push(s); }
    var eyeU = 0.29 + (G.eyeSet - 0.5) * 0.06;
    var ew = 12.2 * (1 + c * 0.16) * (fem ? 1.05 : 1), eh = ew * 0.36;
    var ET = { almond: [1, 0, 0], round: [1.22, 0, 0], hooded: [0.92, 0, 1], narrow: [0.8, 0, 0], down: [1, -1.6, 0], up: [1, 1.6, 0] }[G.eyes];
    eh *= ET[0];
    var gaze = emo === 'grief' || emo === 'sorrow' ? [0.12, 0.35] : emo === 'cunning' ? [0.3, 0] : [0.18, 0];
    function eye(u, near) {
      var ex = X(u * (near ? -1 : 1)), ey = eyeY;
      var fw = Math.cos(u * (near ? -1 : 1) * Math.PI / 2 + yaw); // ракурс
      var w = ew * fw, h = eh * open, dir = near ? 1 : -1;
      var inner = [ex + dir * w / 2, ey + 0.6], outer2 = [ex - dir * w / 2, ey - ET[1] * 0.7];
      var up = [ex + dir * w * 0.1, ey - h * 1.55], lo = [ex - dir * w * 0.02, ey + eh * 0.95];
      var shape = 'M' + P(inner) + 'Q' + P(up) + ' ' + P(outer2) + 'Q' + P(lo) + ' ' + P(inner) + 'Z';
      var id = uid + (near ? 'en' : 'ef');
      defs.push('<clipPath id="' + id + '"><path d="' + shape + '"/></clipPath>');
      var ir = eh * 0.62 * (1 + c * 0.1), ix = ex + w * gaze[0] * 0.6, iy = ey - h * 0.15 + gaze[1] * 2;
      var s = '';
      // впадина глаза (тень)
      if (lod >= 1) s += '<ellipse cx="' + n(ex) + '" cy="' + n(ey - 1.5) + '" rx="' + n(w * 0.7) + '" ry="' + n(eh * 1.8) + '" fill="' + T(skinSh) + '" opacity=".35"/>';
      s += '<path d="' + shape + '" fill="' + T('#f4ecda') + '"/>';
      s += '<g clip-path="url(#' + id + ')"><circle cx="' + n(ix) + '" cy="' + n(iy) + '" r="' + n(ir) + '" fill="' + T(eyeC) + '" stroke="' + T(INK) + '" stroke-width=".5"/><circle cx="' + n(ix) + '" cy="' + n(iy) + '" r="' + n(ir * 0.45) + '" fill="' + T(INK) + '"/></g>';
      if (emo === 'fear') s += path('M' + P(inner) + 'Q' + P([up[0], up[1] - 0.5]) + ' ' + P(outer2), null, '#f4ecda', 0.01);
      s += path('M' + P(inner) + 'Q' + P(up) + ' ' + P(outer2) + 'l' + n(-dir * 1.6) + ' ' + n(0.8), null, INK, 1.25);
      s += path('M' + P([inner[0] - dir * 1, inner[1] + 0.6]) + 'Q' + P(lo) + ' ' + P([outer2[0] + dir * 0.5, outer2[1] + 0.4]), null, INK2, 0.55);
      var cr = ET[2] ? 0.6 : 1.25;
      s += path('M' + P([inner[0] - dir * 1.2, inner[1] - h * 0.7]) + 'Q' + P([up[0], up[1] - eh * cr]) + ' ' + P([outer2[0] + dir * 0.6, outer2[1] - h * 0.55]), null, INK2, 0.6);
      if (old > 0.2 || emo === 'pain') s += path('M' + P([inner[0] - dir * 0.5, ey + eh * 1.4]) + 'Q' + P([ex, ey + eh * 2.6]) + ' ' + P([outer2[0] + dir * 1, ey + eh * 1.5]), null, INK2, 0.45);
      if (old > 0.35 && lod >= 1) s += path('M' + P([outer2[0] - dir * 1.5, ey - 1]) + 'l' + n(-dir * 3) + ' -1.5M' + P([outer2[0] - dir * 1.5, ey + 1]) + 'l' + n(-dir * 3.2) + ' 0.6M' + P([outer2[0] - dir * 1.2, ey + 2.6]) + 'l' + n(-dir * 2.6) + ' 2', null, INK2, 0.4);
      return { s: s, inner: inner, outer: outer2, ex: ex, w: w };
    }
    var eN = eye(eyeU, true), eF = eye(eyeU, false);
    // брови
    var BT = { straight: [0.8, 2.2, 0.5], arched: [3, 2.1, 0.55], angled: [2.4, 2.2, 0.72], bushy: [1.4, 3.3, 0.5], thin: [2, 1.3, 0.55], low: [1, 2.4, 0.5] }[G.brows];
    var bth = BT[1] * (fem ? 0.6 : 1) * (1 - c * 0.3), barch = BT[0];
    function brow(e, near) {
      var dir = near ? 1 : -1;
      var by = browY + (G.brows === 'low' ? 1.5 : 0) + (fem ? -1 : 0);
      var inB = [e.inner[0] + dir * 1.5, by + 1 + browIn * (emo === 'cunning' && !near ? -1.5 : 1)];
      var outB = [e.outer[0] - dir * (near ? 2.5 : 1), by + 1.5 + browOut * (emo === 'cunning' && !near ? -2 : 1)];
      var pk = [lerp(inB[0], outB[0], BT[2]), Math.min(inB[1], outB[1]) - barch];
      return path('M' + P(inB) + 'Q' + P(pk) + ' ' + P(outB) + 'Q' + P([pk[0], pk[1] + bth * 0.8]) + ' ' + P([inB[0] + dir * 0.4, inB[1] + bth]) + 'Z', browC, INK, 0.45);
    }
    // нос
    var NT = { straight: [0, 0, 0, 0], aquiline: [2, 1.5, 0, 0], snub: [-0.5, -2.5, -1.2, 0], broad: [0, 0, 0, 2.5], long: [0.5, 3, 0.6, 0], roman: [1.4, 1, 0.3, 1], button: [-0.5, -2, -0.6, -0.5], crooked: [1, 0.5, 0, 0] }[G.nose];
    var nsz = (0.88 + G.noseSize * 0.28) * (1 - c * 0.35) * (fem ? 0.92 : 1) * (1 + old * 0.06);
    var tipY = noseY - 1.5 + NT[1] * nsz, tipX = midX + 3.5 + (NT[2] + 1.5) * nsz * 1.3;
    var noseW = (5.5 + NT[3]) * nsz;
    var nS = [midX + 1.6, eyeY - 1.5], nM = [midX + 3 + NT[0] * nsz + (G.nose === 'crooked' ? 1 : 0), lerp(eyeY, tipY, 0.5)];
    var noseD = 'M' + P(nS) + 'Q' + P(nM) + ' ' + P([tipX, tipY - 2]) + 'Q' + n(tipX + 1.6) + ' ' + n(tipY + 2.4) + ' ' + n(tipX - 2.4) + ' ' + n(tipY + 2.6);
    var alaD = 'M' + n(tipX - 3.4) + ' ' + n(tipY + 2.6) + 'Q' + n(tipX - 5) + ' ' + n(tipY + 3.6) + ' ' + n(tipX - 3.6 - noseW * 0.7) + ' ' + n(tipY + 2) + 'Q' + n(tipX - 3.8 - noseW) + ' ' + n(tipY - 0.6) + ' ' + n(tipX - 2.5 - noseW * 0.8) + ' ' + n(tipY - 3.2);
    var noseSh = 'M' + P(nS) + 'Q' + P(nM) + ' ' + P([tipX, tipY - 2]) + 'L' + n(tipX + 4) + ' ' + n(tipY + 1) + 'Q' + n(nM[0] + 5) + ' ' + n(nM[1]) + ' ' + n(nS[0] + 4) + ' ' + n(nS[1] + 1) + 'Z';
    // рот
    var mw = { even: 1, full: 1, thin: 0.95, wide: 1.18, small: 0.82, bow: 0.95 }[G.mouth] * (1 - c * 0.12) * (fem ? 0.95 : 1);
    var ul = { even: 1.6, full: 2.2, thin: 0.9, wide: 1.5, small: 1.7, bow: 2 }[G.mouth] * (fem ? 1.25 : 1) * (1 - old * 0.35);
    var ll = ul * 1.25;
    var mc = [midX + 1.8, mouthY];
    var mlx = mc[0] - (mc[0] - mL[0]) * mw, mrx = mc[0] + (mR[0] - mc[0]) * mw;
    var cornerY = mouthY - smile * 2.2 + (G.mouth === 'thin' && old > 0.4 ? 0.8 : 0);
    var cornerYL = cornerY, cornerYR = cornerY;
    if (emo === 'cunning') { cornerYL = mouthY + 0.3; cornerYR = mouthY - 2.4; }
    var midDip = mouthY + (smile > 0 ? smile * 1.2 : smile * 0.4);
    var gap = mouthOpen ? 2.6 : 0;
    var mouthS = '';
    var bow = G.mouth === 'bow' ? 1.1 : 0.5;
    mouthS += path('M' + n(mlx) + ' ' + n(cornerYL) + 'C' + n(mlx + 3) + ' ' + n(mouthY - ul) + ' ' + n(mc[0] - 3) + ' ' + n(mouthY - ul - 0.3) + ' ' + n(mc[0]) + ' ' + n(mouthY - ul + bow) +
      'C' + n(mc[0] + 2.5) + ' ' + n(mouthY - ul - 0.3) + ' ' + n(mrx - 2.5) + ' ' + n(mouthY - ul) + ' ' + n(mrx) + ' ' + n(cornerYR) + 'Q' + n(mc[0]) + ' ' + n(midDip) + ' ' + n(mlx) + ' ' + n(cornerYL) + 'Z', lipC);
    mouthS += path('M' + n(mlx + 1) + ' ' + n(cornerYL + 0.3 + gap) + 'Q' + n(mc[0]) + ' ' + n(mouthY + ll * 2.1 + gap) + ' ' + n(mrx - 1) + ' ' + n(cornerYR + 0.3 + gap) + 'Q' + n(mc[0]) + ' ' + n(midDip + 0.6 + gap) + ' ' + n(mlx + 1) + ' ' + n(cornerYL + 0.3 + gap) + 'Z', mix(lipC, skin, 0.25));
    if (gap) mouthS += path('M' + n(mlx + 1) + ' ' + n(cornerYL + 0.3) + 'Q' + n(mc[0]) + ' ' + n(midDip) + ' ' + n(mrx - 1) + ' ' + n(cornerYR + 0.3) + 'L' + n(mrx - 1.5) + ' ' + n(cornerYR + gap) + 'Q' + n(mc[0]) + ' ' + n(midDip + gap + 0.8) + ' ' + n(mlx + 1.5) + ' ' + n(cornerYL + gap) + 'Z', '#3a1c14') +
      path('M' + n(mlx + 3) + ' ' + n(midDip + 0.2) + 'Q' + n(mc[0]) + ' ' + n(midDip + 1.3) + ' ' + n(mrx - 3) + ' ' + n(midDip + 0.1), null, '#efe6d2', 0.9);
    mouthS += path('M' + n(mlx - 0.5) + ' ' + n(cornerYL - 0.2) + 'Q' + n(mc[0]) + ' ' + n(midDip + 0.2) + ' ' + n(mrx + 0.3) + ' ' + n(cornerYR - 0.2), null, INK, 1);
    mouthS += path('M' + n(mlx + 2) + ' ' + n(cornerYL - 0.6) + 'C' + n(mlx + 4) + ' ' + n(mouthY - ul) + ' ' + n(mc[0] - 3) + ' ' + n(mouthY - ul - 0.3) + ' ' + n(mc[0]) + ' ' + n(mouthY - ul + bow) + 'C' + n(mc[0] + 2.5) + ' ' + n(mouthY - ul - 0.3) + ' ' + n(mrx - 3) + ' ' + n(mouthY - ul) + ' ' + n(mrx - 1.5) + ' ' + n(cornerYR - 0.6), null, INK2, 0.45);
    mouthS += path('M' + n(mc[0] - 3) + ' ' + n(mouthY + ll * 2.1 + gap + 1.8) + 'Q' + n(mc[0]) + ' ' + n(mouthY + ll * 2.1 + gap + 2.8) + ' ' + n(mc[0] + 3) + ' ' + n(mouthY + ll * 2.1 + gap + 1.6), null, INK2, 0.6);
    // ухо (ближнее)
    var ES = [[1, 1], [0.86, 0.9], [1.12, 1.05], [1, 1.2]][G.ears];
    var es = ES[0] * (1 + old * 0.1) * (1 - c * 0.1);
    var ex0 = cx - W * 0.84, eyT = browY + 3, eyB = noseY + 3 * es + (ES[1] - 1) * 4;
    var earD = 'M' + n(ex0) + ' ' + n(eyT + 1) + 'C' + n(ex0 - 6 * es * ES[1]) + ' ' + n(eyT - 3) + ' ' + n(ex0 - 10 * es * ES[1]) + ' ' + n(eyT + 6) + ' ' + n(ex0 - 8.4 * es * ES[1]) + ' ' + n(lerp(eyT, eyB, 0.55)) +
      'C' + n(ex0 - 7.5 * es) + ' ' + n(eyB - 4) + ' ' + n(ex0 - 6 * es) + ' ' + n(eyB + 2) + ' ' + n(ex0 - 1.5) + ' ' + n(eyB) + 'Z';
    var earIn = 'M' + n(ex0 - 2) + ' ' + n(eyT + 3) + 'C' + n(ex0 - 7 * es) + ' ' + n(eyT + 2) + ' ' + n(ex0 - 7 * es) + ' ' + n(lerp(eyT, eyB, 0.6)) + ' ' + n(ex0 - 3.5) + ' ' + n(lerp(eyT, eyB, 0.62)) + 'M' + n(ex0 - 3.2) + ' ' + n(lerp(eyT, eyB, 0.4)) + 'q-2 2 0 5';

    // --- сборка головы ---
    if (backHair) F(path(backHair, hairC, INK, 1.1) + (lod >= 1 ? path(backHair, null, hairD, 0.5, ' stroke-dasharray="7 3" opacity=".7"') : ''));
    // косы (женщины, дети) — поверх плеч
    function braid(x0, y0, x1, y1) {
      var s = '', k = 0;
      for (var t = 0; t <= 1.001; t += 0.125) {
        var x = lerp(x0, x1, t), y = lerp(y0, y1, t);
        s += '<ellipse cx="' + n(x + (k++ % 2 ? 1 : -1)) + '" cy="' + n(y) + '" rx="4" ry="3.4" fill="' + T(hairC) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.6 * SW) + '"/>';
      }
      return s;
    }
    F(path(neckD, skin, INK, 1.1));
    if (lod >= 1) { // тень под подбородком
      defs.push('<clipPath id="' + uid + 'n"><path d="' + neckD + '"/></clipPath>');
      var nh = '';
      for (var yy = jawY - 8; yy < chinY + 14; yy += 2.3) nh += 'M' + n(neckL - 4) + ' ' + n(yy + 6) + 'l40 -12';
      F('<g clip-path="url(#' + uid + 'n)"><path d="' + spline([[neckL - 4, jawY - 4], [chinX, chinY + 7], [neckR + 6, chinY + 4], [neckR + 6, jawY - 20]], false) + 'Z" fill="' + T(skinSh) + '" opacity=".7"/>' + (lod >= 2 ? '<path d="' + nh + '" stroke="' + T(INK) + '" stroke-width=".4" opacity=".5"/>' : '') + '</g>');
      if (!fem && age > 16 && BL < 9) F(path('M' + n(midX - 1) + ' ' + n(chinY + 12) + 'q1.5 2.5 0 5', null, INK2, 0.6));
    }
    if (H === 'braids' && fem) F(braid(cx - W * 1.05, jawY - 2, cx - W * 1.15, 192));
    // голова
    F(path(headD, skin, null, 0));
    var hg = '';
    // тень дальней стороны: отмывка + штриховка
    var shD = spline([[cx + W * 0.52, browY - 12], [cx + W * 0.66, eyeY + 7], [cx + W * 0.5, noseY + 7], [cx + W * 0.36, jawY + 2], [chinX + 2, chinY + 3], [cx + W * 1.4, chinY + 4], [cx + W * 1.4, browY - 14]], true);
    hg += path(shD, skinSh, null, 0, ' opacity=".55"');
    if (lod >= 2) {
      var hd = '';
      for (var y3 = browY - 14; y3 < chinY + 6; y3 += 2.3) {
        var bxv = y3 < eyeY + 7 ? lerp(cx + W * 0.6, cx + W * 0.68, (y3 - browY + 14) / 21) : y3 < noseY + 7 ? lerp(cx + W * 0.68, cx + W * 0.54, (y3 - eyeY - 7) / (noseY - eyeY)) : lerp(cx + W * 0.54, cx + W * 0.4, (y3 - noseY - 7) / (chinY - noseY));
        hd += 'M' + n(bxv + 3) + ' ' + n(y3) + 'l18 -9';
      }
      hg += '<path d="' + hd + '" stroke="' + T(INK) + '" stroke-width=".42" opacity=".6"/>';
    }
    // свет на ближней скуле и лбу
    hg += '<ellipse cx="' + n(X(-0.3)) + '" cy="' + n(browY - 8) + '" rx="10" ry="5" fill="' + T(skinHi) + '" opacity=".5"/>';
    // румянец (канон миниатюры)
    hg += '<ellipse cx="' + n(X(-0.42)) + '" cy="' + n(noseY - 2) + '" rx="5.5" ry="4" fill="' + T(PIG.vermil) + '" opacity="' + (emo === 'joy' || emo === 'anger' ? '.3' : '.18') + '"/><ellipse cx="' + n(X(0.6)) + '" cy="' + n(noseY - 3) + '" rx="3" ry="3.4" fill="' + T(PIG.vermil) + '" opacity=".14"/>';
    if (tonsureD) hg += path(tonsureD, skin, null, 0); // выбритая макушка рисуется до волос — волосы обрезаются ниже
    F('<g clip-path="url(#' + uid + 'h)">' + hg + '</g>');
    // ухо, затем передние волосы
    if (!(H === 'veil' || H === 'loose')) F(path(earD, skin, INK, 0.9) + path(earD, skinSh, null, 0, ' opacity=".35"') + path(earIn, null, INK2, 0.6));
    if (frontHair) {
      var fhClip = '';
      if (tonsureD) {
        defs.push('<clipPath id="' + uid + 't"><path d="M0 0H160V200H0Z' + tonsureD + '" clip-rule="evenodd"/></clipPath>');
        fhClip = ' clip-path="url(#' + uid + 't)"';
      }
      F('<g' + fhClip + '>' + path(frontHair, hairC, INK, 1.05) + (strands ? '<g clip-path="url(#' + uid + 'r)">' + path(strands, null, hairD, 0.55) + '</g>' : '') + (partLine ? path(partLine, null, hairD, 0.8) : '') + '</g>');
      if (strands) defs.push('<clipPath id="' + uid + 'r"><path d="' + frontHair + '"/></clipPath>');
      if (tonsureD) F(path(tonsureD.replace(/L.*$/, ''), null, INK2, 0.6));
    }
    // контур головы поверх (кроме макушки под волосами)
    F(path(spline(headPts.slice(5).concat([headPts[0]]), false), null, INK, 1.25));
    if (H === 'tonsure' || H === 'bald' || H === 'wisps') F(path(spline(headPts.slice(0, 6), false), null, INK, 1.25));
    // морщины
    var wr = '';
    if (old > 0 || emo === 'anger' || emo === 'pain') {
      var fl = Math.ceil(old * 3);
      for (var w2 = 0; w2 < fl; w2++) { var fy = browY - 6 - w2 * 3.2; wr += 'M' + n(X(-0.35)) + ' ' + n(fy + 1) + 'Q' + n(midX) + ' ' + n(fy - 1.5) + ' ' + n(X(0.45)) + ' ' + n(fy + 0.6); }
      if (old > 0.15) wr += 'M' + n(tipX - 3.5 - noseW) + ' ' + n(tipY - 1) + 'Q' + n(mlx - 4.5) + ' ' + n(mouthY - 4) + ' ' + n(mlx - 2.5 - old * 2) + ' ' + n(mouthY + 3 + old * 3);
      if (old > 0.45) wr += 'M' + n(mrx + 1.5) + ' ' + n(mouthY - 3) + 'q2 4 1 8M' + n(mlx - 1) + ' ' + n(mouthY + 4) + 'q-1 4 0 7';
      if (emo === 'anger' || emo === 'pain') wr += 'M' + n(midX - 1) + ' ' + n(browY - 3) + 'v5M' + n(midX + 2) + ' ' + n(browY - 2.5) + 'v4';
    }
    if (smile > 0.5 && age > 20) wr += 'M' + n(tipX - 3.5 - noseW) + ' ' + n(tipY) + 'Q' + n(mlx - 4) + ' ' + n(mouthY - 3) + ' ' + n(mlx - 2) + ' ' + n(mouthY + 2);
    if (build === 'thin') wr += 'M' + n(X(-0.55)) + ' ' + n(noseY - 2) + 'q2 6 1 12';
    // нос и черты
    FT(path(noseSh, skinSh, null, 0, ' opacity=".5"'));
    FT(eN.s + eF.s + brow(eN, true) + brow(eF, false));
    FT(path(noseD, null, INK, 1) + path(alaD, null, INK, 0.9) + path('M' + n(tipX - 1.4) + ' ' + n(tipY + 1.6) + 'q-1.4 -1 -2.6 0', null, INK, 0.8));
    if (wr) FT(path(wr, null, INK2, 0.55, ' opacity=".8"'));
    FT(mouthS);
    if (emo === 'grief' || emo === 'pain' && false) FT(path('M' + n(eN.ex + 1) + ' ' + n(eyeY + eh + 1) + 'q-1 6 0.5 12', null, '#9fc0d8', 1.4) + '<circle cx="' + n(eN.ex + 0.8) + '" cy="' + n(eyeY + eh + 14) + '" r="1.3" fill="' + T('#9fc0d8') + '"/>');
    F(feat.join(''));
    // борода поверх рта
    if (beardD) {
      F(path(beardD, hairC, INK, 1) + (beardStr ? '<g clip-path="url(#' + uid + 'b)">' + path(beardStr, null, hairD, 0.55) + '</g>' : ''));
      if (beardStr) defs.push('<clipPath id="' + uid + 'b"><path d="' + beardD + '"/></clipPath>');
      // открыть рот поверх бороды
      F(mouthS);
    }
    if (mousD) F(path(mousD, mix(hairC, INK, 0.08), INK, 0.8));

    // --- покрывало (женщины, монахини) ---
    if (H === 'veil') {
      var vc = p.veil, vd = mix(vc, INK, 0.3);
      var vb = spline([[cx + W * 1.08, browY - 8], [cx + W * 0.96, top + 4], [cx + W * 0.3, top - 5], [cx - W * 0.55, top - 4], [cx - W * 1.2, top + 14], [cx - W * 1.4, browY + 10], [cx - W * 1.45, jawY + 16], [cx - W * 1.6, nb + 18],
        [cx - W * 0.8, nb + 16], [cx - W * 0.66, jawY + 6], [cx - W * 0.82, noseY], [cx - W * 0.74, browY - 2], [cx - W * 0.2, browY - 13], [midX + 2, browY - 14], [cx + W * 0.72, browY - 11]], true);
      F(path(vb, vc, INK, 1.1));
      if (lod >= 1) F(path('M' + n(cx - W * 0.6) + ' ' + n(top + 4) + 'Q' + n(cx - W * 1.2) + ' ' + n(browY + 8) + ' ' + n(cx - W * 1.25) + ' ' + n(nb + 10) + 'M' + n(cx - W * 0.2) + ' ' + n(top) + 'Q' + n(cx - W * 1.0) + ' ' + n(browY) + ' ' + n(cx - W * 1.0) + ' ' + n(jawY + 14) + 'M' + n(cx + W * 0.4) + ' ' + n(top) + 'Q' + n(cx + W * 1.0) + ' ' + n(top + 8) + ' ' + n(cx + W * 1.05) + ' ' + n(browY - 6), null, vd, 0.6));
    }
    if (H === 'loose') { // распущенные волосы закрывают уши
      F(path(spline([[cx - W * 0.74, browY - 6], [cx - W * 1.16 - v, eyeY], [cx - W * 1.22 - v, jawY + 6], [cx - W * 1.15, nb + 24], [cx - W * 0.9, nb + 20], [cx - W * 0.84, jawY], [cx - W * 0.78, noseY - 2]], true), hairC, INK, 1) +
        (lod >= 1 ? path('M' + n(cx - W * 0.85) + ' ' + n(eyeY) + 'q-6 20-2 46M' + n(cx - W * 1.0) + ' ' + n(eyeY - 2) + 'q-4 24-1 48', null, hairD, 0.55) : ''));
    }

    // --- головные уборы ---
    var hb = H === 'veil' ? 2 : 0; // поверх покрывала чуть выше
    var bandPts = [[cx + W * 1.03 + v * 0.4, browY - 9 - hb], [cx + W * 0.7, browY - 17 - hb], [midX, browY - 19.5 - hb], [cx - W * 0.4, browY - 18 - hb], [cx - W * 0.9 - v * 0.5, browY - 13 - hb], [cx - W * 1.14 - v, browY - 6 - hb]];
    var bandD = spline(bandPts, false);
    var hw = p.headwear;
    if (hw === 'diadem' || hw === 'circlet' || hw === 'fillet' || hw === 'crown') {
      var bwid = hw === 'fillet' ? 2 : hw === 'crown' ? 5.5 : 4;
      var bcol = hw === 'fillet' ? (p.rank === 'princess' ? PIG.gold : PIG.vermil) : PIG.gold;
      if (hw === 'diadem') F(path('M' + P(bandPts[5]) + 'q-6 8-5 18M' + n(bandPts[5][0] + 1) + ' ' + n(bandPts[5][1] + 1) + 'q-1 10 3 16', null, INK, 2.6) + path('M' + P(bandPts[5]) + 'q-6 8-5 18M' + n(bandPts[5][0] + 1) + ' ' + n(bandPts[5][1] + 1) + 'q-1 10 3 16', null, PIG.goldL, 1.4));
      F(path(bandD, null, INK, bwid + 1.4) + path(bandD, null, bcol, bwid));
      if (hw === 'diadem' && lod >= 1) { // жемчужный ряд, как на бюстах монет IX в.
        var pd = '';
        for (var i4 = 0; i4 < 9; i4++) {
          var t4 = (i4 + 0.5) / 9, seg = Math.min(Math.floor(t4 * 5), 4), ff = t4 * 5 - seg;
          var px4 = lerp(bandPts[seg][0], bandPts[seg + 1][0], ff), py4 = lerp(bandPts[seg][1], bandPts[seg + 1][1], ff);
          pd += '<circle cx="' + n(px4) + '" cy="' + n(py4) + '" r="1.2" fill="' + T(PIG.white) + '" stroke="' + T(INK) + '" stroke-width=".3"/>';
        }
        F(pd);
      }
      if (hw === 'crown') {
        var cj = '';
        for (var i5 = 0; i5 < 4; i5++) {
          var t5 = (i5 + 0.5) / 4.5, sg = Math.min(Math.floor(t5 * 5), 4), f5 = t5 * 5 - sg;
          var x5 = lerp(bandPts[sg][0], bandPts[sg + 1][0], f5), y5 = lerp(bandPts[sg][1], bandPts[sg + 1][1], f5);
          cj += '<rect x="' + n(x5 - 1.6) + '" y="' + n(y5 - 1.6) + '" width="3.2" height="3.2" fill="' + T(i5 % 2 ? PIG.gules : PIG.azure) + '" stroke="' + T(INK) + '" stroke-width=".4"/>';
          cj += path('M' + n(x5 - 2) + ' ' + n(y5 - 2.6) + 'l2-4 2 4', PIG.gold, INK, 0.5);
        }
        F(cj);
      }
      if (hw === 'circlet' && lod >= 1) F(path(bandD, null, PIG.goldD, 0.8, ' stroke-dasharray="1 5"'));
    } else if (hw === 'cap') {
      var capD = spline([[cx + W * 1.05 + v * 0.4, browY - 7], [cx + W * 0.85, top + 2], [cx + W * 0.1, top - 13], [cx - W * 0.7, top - 4], [cx - W * 1.12 - v, top + 16], [cx - W * 1.16 - v, browY - 2]], false) + 'Q' + n(midX - 4) + ' ' + n(browY - 22) + ' ' + n(cx + W * 1.05 + v * 0.4) + ' ' + n(browY - 7) + 'Z';
      F(path(capD, p.cloak === PIG.gules ? PIG.lapis : PIG.gules, INK, 1.1) + path('M' + n(cx - W * 1.16 - v) + ' ' + n(browY - 2) + 'Q' + n(midX - 4) + ' ' + n(browY - 22) + ' ' + n(cx + W * 1.05 + v * 0.4) + ' ' + n(browY - 7), null, PIG.silver, 3) + path('M' + n(cx + W * 0.1) + ' ' + n(top - 12) + 'q-6 12-14 22M' + n(cx + W * 0.1) + ' ' + n(top - 12) + 'q4 10 12 20', null, INK, 0.6));
    } else if (hw === 'helmet') {
      var hel = spline([[cx + W * 1.07, browY - 6], [cx + W * 0.95, top + 4], [cx + W * 0.1, top - 6], [cx - W * 0.8, top + 2], [cx - W * 1.18, top + 18], [cx - W * 1.2, browY + 6]], false) + 'L' + n(cx - W * 1.0) + ' ' + n(browY + 6) + 'Q' + n(midX - 6) + ' ' + n(browY - 10) + ' ' + n(cx + W * 1.07) + ' ' + n(browY - 6) + 'Z';
      F(path(hel, '#8d8f8a', INK, 1.2) + path('M' + n(cx + W * 0.4) + ' ' + n(top - 3) + 'Q' + n(cx - W * 0.2) + ' ' + n(top + 6) + ' ' + n(midX - 1) + ' ' + n(browY - 9), null, '#55574f', 2.2) +
        path('M' + n(cx - W * 1.2) + ' ' + n(browY + 3) + 'Q' + n(midX - 6) + ' ' + n(browY - 13) + ' ' + n(cx + W * 1.07) + ' ' + n(browY - 6), null, PIG.bronze, 3) +
        path('M' + n(midX + 1) + ' ' + n(browY - 9) + 'L' + n(midX + 3) + ' ' + n(noseY - 6) + 'L' + n(midX + 6) + ' ' + n(noseY - 7) + 'L' + n(midX + 4) + ' ' + n(browY - 9) + 'Z', '#8d8f8a', INK, 0.8));
    }
    if (fem && H === 'veil' && (p.rank === 'queen' || p.rank === 'noblewoman' || p.rank === 'princess') && hw === 'none') { /* без убора */ }

    // --- украшения женщин и духовенства ---
    if (fem && st !== 'child' && st !== 'infant') {
      var bc = royal || p.rank === 'noblewoman' ? PIG.gold : PIG.bronze;
      var chestB = [midX - 3, nb + 12];
      if (p.grp === 'norse') {
        F('<ellipse cx="' + n(bx(48)) + '" cy="' + n(shoulderY + 6) + '" rx="6" ry="4.4" fill="' + T(bc) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.8 * SW) + '"/><ellipse cx="' + n(bx(114)) + '" cy="' + n(shoulderY + 5) + '" rx="5" ry="4" fill="' + T(bc) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.8 * SW) + '"/>' + path('M' + n(bx(50)) + ' ' + n(shoulderY + 10) + 'Q80 ' + n(shoulderY + 24) + ' ' + n(bx(112)) + ' ' + n(shoulderY + 9), null, PIG.azure, 1.6, ' stroke-dasharray="1.6 1.4"'));
      } else if (p.rank !== 'nun') {
        F('<circle cx="' + n(chestB[0]) + '" cy="' + n(chestB[1]) + '" r="4.4" fill="' + T(bc) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.8 * SW) + '"/><circle cx="' + n(chestB[0]) + '" cy="' + n(chestB[1]) + '" r="1.6" fill="' + T(royal ? PIG.gules : PIG.azure) + '"/>');
      }
      if (p.rank === 'nun' || p.rank === 'abbess') F(path('M' + n(midX - 3) + ' ' + n(nb + 14) + 'v12m-4.5-7.5h9', null, PIG.gold, 1.8));
    }
    // слёзы скорби
    if (emo === 'grief') F(path('M' + n(eN.ex + 1) + ' ' + n(eyeY + eh + 1) + 'q-1.2 6 0.4 12', null, '#a8c6d8', 1.3) + '<circle cx="' + n(eN.ex + 0.6) + '" cy="' + n(eyeY + eh + 14) + '" r="1.3" fill="' + T('#a8c6d8') + '"/>');
    // шрам (черта)
    if (o.scar) F(path('M' + n(X(-0.55)) + ' ' + n(eyeY + 4) + 'l8 12M' + n(X(-0.55) + 1.5) + ' ' + n(eyeY + 7) + 'l2.4-1.4M' + n(X(-0.55) + 4) + ' ' + n(eyeY + 11) + 'l2.4-1.4', null, '#8c3b2a', 0.9));

    // --- рамка ранга ---
    var fr = [];
    fr.push('<path d="' + frameD + innerD + '" fill="url(#' + uid + 'g)" fill-rule="evenodd" stroke="' + T(INK) + '" stroke-width="' + n(1.1 * SW) + '"/>');
    if (lod >= 1) {
      // тиснение: пунктир «пунсона» и внутренняя линия
      fr.push('<path d="M9 194V62.5A71 53 0 0 1 151 62.5V194Z" fill="none" stroke="' + T(MET[2]) + '" stroke-width=".9" stroke-dasharray="0 3.2" stroke-linecap="round"/>');
    }
    // навершие арки
    if (p.clergy) fr.push(path('M80 0v14M74 5h12', null, INK, 4) + path('M80 0v14M74 5h12', null, MET[1], 2.2));
    else if (royal) fr.push('<path d="M80 1l5 5-5 5-5-5z" fill="' + T(PIG.gules) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.8 * SW) + '"/>');
    // знак рода (условный, не геральдика — DS-06)
    if (o.house && o.house.color) {
      var hc = o.house.color, hm = o.house.metal || (metal === 'silver' ? PIG.white : PIG.goldL), ch = o.house.charge || 'cross';
      var chD = { cross: 'M80 181v18M71 190h18', saltire: 'M74 184l12 12M86 184l-12 12', pale: 'M80 180v20', bend: 'M73 183l14 14', chevron: 'M72 196l8-10 8 10', fess: 'M70 190h20' }[ch] || '';
      fr.push('<circle cx="80" cy="190" r="10.5" fill="url(#' + uid + 'g)" stroke="' + T(INK) + '" stroke-width="' + n(0.9 * SW) + '"/><circle cx="80" cy="190" r="8" fill="' + T(hc) + '" stroke="' + T(INK) + '" stroke-width=".6"/>');
      fr.push('<g clip-path="url(#' + uid + 'a)">' + path(chD, null, hm, 3.4) + '</g>');
      defs.push('<clipPath id="' + uid + 'a"><circle cx="80" cy="190" r="8"/></clipPath>');
    }

    var flip = o.facing === 'left' ? ' transform="matrix(-1 0 0 1 160 0)"' : '';
    var svg = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 200"' + (o.width ? ' width="' + o.width + '" height="' + Math.round(o.width * 1.25) + '"' : '') + ' role="img"' + (o.title ? ' aria-label="' + String(o.title).replace(/"/g, '&quot;') + '"' : '') + '>' +
      '<defs>' + defs.join('') + '</defs>' +
      '<g clip-path="url(#' + uid + 'f)">' + bg.join('') + '<g' + flip + ' stroke-linecap="round" stroke-linejoin="round">' + fig.join('') + '</g></g>' +
      (o.frame === false ? '' : fr.join('')) + '</svg>';
    return svg;
  }

  // Описание облика для Книги знаний/отладки (русский текст).
  function describe(dna, o) {
    if (typeof dna === 'string') dna = decodeDNA(dna);
    var G = genes(dna), p = persona(o || {}, G);
    return {
      stage: p.stage, stageRu: STAGE_RU[p.stage], hair: p.hair, beard: p.beard, headwear: p.headwear, tonsure: p.tonsure || null,
      face: G.face, nose: G.nose, eyes: G.eyes, eyeColorRu: EYECOL_RU[G.eyeColor], texture: G.tex, group: p.grp
    };
  }

  return {
    VERSION: VERSION, GENES: GENES, EMOTIONS: EMOTIONS, EMO_RU: EMO_RU, STAGE_RU: STAGE_RU,
    hash32: hash32, rng: rng, dnaFromId: dnaFromId, inheritDNA: inheritDNA, encodeDNA: encodeDNA, decodeDNA: decodeDNA,
    genes: genes, resolveCast: resolveCast, ageStage: ageStage, persona: persona, render: render, describe: describe
  };
});
