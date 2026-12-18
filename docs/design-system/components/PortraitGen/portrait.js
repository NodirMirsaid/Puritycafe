/*
 * MKPortrait — процедурный генератор портретов в манере книжной миниатюры IX–X вв.
 * (контур железо-галловыми чернилами, плоская отмывка минеральными пигментами,
 * зеленоватая «подмалёвочная» тень на лице, белильные блики, сусальное золото с пунсоном).
 *
 * Детерминирован: одна и та же ДНК + персона => один и тот же SVG (байт в байт).
 * ES-модуль без зависимостей и без сборки:
 *   import { render, dnaFromId } from '../design-system/components/PortraitGen/portrait.js';
 * В обычном <script> не грузится — только type="module" (заодно кладёт globalThis.MKPortrait).
 * Формат ДНК, ГСЧ и наследование — README.md (их перенимает симуляция на C#).
 */
'use strict';

export var VERSION = 3; // версия рисунка (ключ кэша растров); формат ДНК не менялся

/* ---------- детерминированные хеш и ГСЧ (переносятся в C# один к одному) ---------- */

// FNV-1a 32 бит по кодовым единицам UTF-16 (как String в JS и C#).
export function hash32(str) {
  var h = 0x811c9dc5;
  for (var i = 0; i < str.length; i++) { h ^= str.charCodeAt(i); h = Math.imul(h, 0x01000193); }
  return h >>> 0;
}
// mulberry32: 32-битное состояние, [0, 1).
export function rng(seed) {
  var a = (typeof seed === 'string' ? hash32(seed) : seed) >>> 0;
  return function () {
    a = (a + 0x6D2B79F5) | 0;
    var t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
// Приближённо нормальное N(0,1) по Ирвину — Холлу (4 равномерных): только + − × — побитово одинаково в JS и C# (double IEEE 754).
function gauss(r) { return (r() + r() + r() + r() - 2) * 1.7320508075688772; }
function clamp(v, a, b) { return v < a ? a : v > b ? b : v; }
function byte(v) { return clamp(Math.floor(v + 0.5), 0, 255); } // в C#: Math.Floor(v + 0.5), не Math.Round (банковское)
function lerp(a, b, t) { return a + (b - a) * t; }
function pick(r, weights) { // weights: [[value, w], ...]
  var s = 0, i; for (i = 0; i < weights.length; i++) s += weights[i][1];
  var x = r() * s; for (i = 0; i < weights.length; i++) { x -= weights[i][1]; if (x < 0) return weights[i][0]; }
  return weights[weights.length - 1][0];
}

/* ---------- ДНК: 16 генов по 1 байту ---------- */

// kind: idx — индекс варианта (байт % n); sl — ползунок 0..255; pack — два поля в байте.
export var GENES = [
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
var EYECOL = ['#3a2414', '#5b3a1f', '#6e6230', '#4f6e48', '#6c7b80', '#3f6896'];
var EYECOL_RU = ['тёмно-карие', 'карие', 'ореховые', 'зелёные', 'серые', 'голубые'];
var TEX = ['straight', 'wavy', 'curly', 'thick'];

// Группы костюма и априорные распределения для «основателей» (у кого нет родителей в данных).
// Игровое допущение [ИГРА]: облик людей IX в. не известен; распределения правдоподобны для северо-запада Европы.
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
export function group(culture) { return CULT[culture] || 'saxon'; }

export function dnaFromId(id, o) {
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
export function inheritDNA(childId, father, mother, o) {
  o = o || {};
  var mut = o.mutation == null ? 0.05 : o.mutation;
  var r = rng('inh:' + childId), out = [];
  for (var i = 0; i < 16; i++) {
    var v = (r() < 0.5 ? father : mother)[i];
    if (r() < mut) {
      var gk = GENES[i].kind, d = r();
      if (gk === 'idx') v = (v + (d < 0.5 ? 255 : 1)) % 256;
      else if (gk === 'pack') v = (v & 3) | (clamp((v >> 2) + (d < 0.5 ? -4 : 4), 0, 63) << 2);
      else v = byte(v + Math.floor((d * 2 - 1) * 20 + 0.5));
    }
    out.push(v);
  }
  return out;
}

export function encodeDNA(g) { var s = ''; for (var i = 0; i < 16; i++) s += (g[i] < 16 ? '0' : '') + g[i].toString(16); return s; }
export function decodeDNA(hex) { var g = []; for (var i = 0; i < 16; i++) g.push(parseInt(hex.substr(i * 2, 2), 16) || 0); return g; }

export function genes(g) {
  return {
    face: FACE[g[0] % 6], jaw: g[1] / 255, chin: g[2] / 255, cheek: g[3] / 255,
    nose: NOSE[g[4] % 8], noseSize: g[5] / 255, eyes: EYES[g[6] % 6], eyeSet: g[7] / 255,
    brows: BROWS[g[8] % 6], mouth: MOUTH[g[9] % 6], ears: g[10] % 4,
    tex: TEX[g[11] & 3], bald: (g[11] >> 2) / 63, tone: g[12] / 255, red: g[13] / 255,
    eyeColor: g[14] % 6, skin: g[15] / 255
  };
}

// ДНК всего состава: явная ДНК > наследование от родителей > основатель (с ядром рода).
export function resolveCast(list) {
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
// Пигменты — из tokens.css (--pigment-*, --her-*, --metal-*): одна палитра с картой и буквицами.
var INK = '#33200f', INK2 = '#6a4a2e', LEAD = '#fbf3e2';
var PIG = {
  gold: '#d2a33e', goldL: '#f2d88a', goldD: '#8a6220', silver: '#b9b9b1', silverL: '#efeee8', silverD: '#686862',
  bronze: '#a0693a', bronzeL: '#dcae78', bronzeD: '#5a381b',
  lapis: '#25479a', woad: '#3b5277', vermil: '#cf3b25', minium: '#dd6b35', verdi: '#2e866d', orpi: '#e6b42c',
  folium: '#7a3a76', murex: '#4a1a3e', gules: '#b42e28', azure: '#2b5a97', vert: '#2f7543',
  lead: '#f7f0e0', vellum: '#efe2c4', vshade: '#d8c29a', ochre: '#b8873f', umber: '#6b4a2e', wool: '#8f7f62',
  linen: '#e9ddc2', black: '#2b2521', rose: '#c0675a'
};
var SKIN = ['#f5dfc6', '#efd1b1', '#e6c09a', '#d8aa80', '#c6976c'];
var HAIR = ['#21170f', '#3a2618', '#5a3b24', '#7e5732', '#a07a45', '#c3a265', '#dcc58e'];
var RED = ['#6e2c18', '#94401f', '#b55a2a', '#cc7c43'];
var GROUNDS = { saxon: '#25479a', norse: '#8e3a22', norsegael: '#5a3a62', gael: '#1f6a55', briton: '#7a5a22', frank: '#6a2c62' };

/* ---------- запись путей (компактно: 1 знак после запятой, относительные lineto) ---------- */

function n(v) {
  var s = String(Math.round(v * 10) / 10);
  if (s.charAt(0) === '0' && s.length > 1) s = s.slice(1); else if (s.slice(0, 2) === '-0' && s.length > 2) s = '-' + s.slice(2);
  return s;
}
function P(p) { var b = n(p[1]); return n(p[0]) + (b.charAt(0) === '-' ? '' : ' ') + b; }
function r1(v) { return Math.round(v * 10) / 10; }
// Ломаная как "M x y l dx dy dx dy..." по округлённым точкам (без накопления ошибки).
function polyRel(pts, close) {
  var x = r1(pts[0][0]), y = r1(pts[0][1]), s = 'M' + P([x, y]) + 'l';
  for (var i = 1; i < pts.length; i++) {
    var X = r1(pts[i][0]), Y = r1(pts[i][1]), dx = n(X - x), dy = n(Y - y);
    s += (i > 1 && dx.charAt(0) !== '-' ? ' ' : '') + dx + (dy.charAt(0) === '-' ? '' : ' ') + dy;
    x = X; y = Y;
  }
  return s + (close ? 'z' : '');
}
// Catmull-Rom -> кубические Безье.
// Пишется относительными 'c' от округлённой текущей точки (короче и без накопления ошибки).
function spline(pts, closed, k) {
  k = k == null ? 1 / 6 : k;
  var m = pts.length, x = r1(pts[0][0]), y = r1(pts[0][1]), s = 'M' + P([x, y]) + 'c';
  var last = closed ? m : m - 1;
  function rel(q) { return [r1(q[0]) - x, r1(q[1]) - y]; }
  for (var i = 0; i < last; i++) {
    var p0 = pts[closed ? (i - 1 + m) % m : Math.max(i - 1, 0)], p1 = pts[i], p2 = pts[(i + 1) % m],
      p3 = pts[closed ? (i + 2) % m : Math.min(i + 2, m - 1)];
    var a = rel([p1[0] + (p2[0] - p0[0]) * k, p1[1] + (p2[1] - p0[1]) * k]), b = rel([p2[0] - (p3[0] - p1[0]) * k, p2[1] - (p3[1] - p1[1]) * k]), e = rel(p2);
    s += (i ? (n(a[0]).charAt(0) === '-' ? '' : ' ') : '') + P(a) + (n(b[0]).charAt(0) === '-' ? '' : ' ') + P(b) + (n(e[0]).charAt(0) === '-' ? '' : ' ') + P(e);
    x = r1(p2[0]); y = r1(p2[1]);
  }
  return s + (closed ? 'Z' : '');
}
function splineTail(pts) { return spline(pts, false).replace(/^M[^c]*/, ''); } // продолжение из точки pts[0]
// Отсчёты сплайна Catmull-Rom (для «нажима пера»).
function sample(pts, per) {
  var out = [], m = pts.length;
  for (var i = 0; i < m - 1; i++) {
    var p0 = pts[Math.max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Math.min(i + 2, m - 1)];
    for (var k = 0; k < per; k++) {
      var t = k / per, t2 = t * t, t3 = t2 * t, q = [];
      for (var a = 0; a < 2; a++) q.push(0.5 * (2 * p1[a] + (p2[a] - p0[a]) * t + (2 * p0[a] - 5 * p1[a] + 4 * p2[a] - p3[a]) * t2 + (3 * p1[a] - p0[a] - 3 * p2[a] + p3[a]) * t3));
      out.push(q);
    }
  }
  out.push(pts[m - 1]);
  return out;
}
// Равномерная (по длине) выборка M точек ломаной.
function resample(pts, M) {
  var L = [0], i;
  for (i = 1; i < pts.length; i++) L.push(L[i - 1] + Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]));
  var out = [], j = 0, tot = L[L.length - 1] || 1;
  for (i = 0; i < M; i++) {
    var d = tot * i / (M - 1);
    while (j < L.length - 2 && L[j + 1] < d) j++;
    var f = (d - L[j]) / ((L[j + 1] - L[j]) || 1);
    out.push([lerp(pts[j][0], pts[j + 1][0], f), lerp(pts[j][1], pts[j + 1][1], f)]);
  }
  return out;
}
// Штрих пером с нажимом: залитая фигура, толщина w в середине, сходит на нет к концам (a, b — доли сужения).
function stroke(pts, w, a, b, per) {
  var s = sample(pts, per || 3), L = s.length, left = [], right = [];
  a = a == null ? 0.35 : a; b = b == null ? 0.35 : b;
  for (var i = 0; i < L; i++) {
    var t = i / (L - 1), q = s[i], qa = s[Math.max(i - 1, 0)], qb = s[Math.min(i + 1, L - 1)];
    var dx = qb[0] - qa[0], dy = qb[1] - qa[1], d = Math.sqrt(dx * dx + dy * dy) || 1;
    var f = Math.min(1, a ? t / a : 1, b ? (1 - t) / b : 1);
    var hw = w * (0.14 + 0.86 * Math.sqrt(Math.max(f, 0))) / 2;
    left.push([q[0] - dy / d * hw, q[1] + dx / d * hw]);
    right.unshift([q[0] + dy / d * hw, q[1] - dx / d * hw]);
  }
  return polyRel(left.concat(right), true);
}
// Прядь-«запятая»: широкая у корня, острая на конце (канон островных и каролингских миниатюр).
function lock(p0, p1, bend, w) {
  var dx = p1[0] - p0[0], dy = p1[1] - p0[1], d = Math.sqrt(dx * dx + dy * dy) || 1, nx = -dy / d, ny = dx / d;
  var mx = (p0[0] + p1[0]) / 2 + nx * bend, my = (p0[1] + p1[1]) / 2 + ny * bend;
  var a = [p0[0] + nx * w / 2, p0[1] + ny * w / 2], b = [p0[0] - nx * w / 2, p0[1] - ny * w / 2];
  return 'M' + P(a) + 'Q' + P([mx + nx * w * 0.45, my + ny * w * 0.45]) + ' ' + P(p1) + 'Q' + P([mx - nx * w * 0.35, my - ny * w * 0.35]) + ' ' + P(b) + 'Z';
}

/* ---------- персона: всё негенетическое ---------- */

export function ageStage(a) { return a < 3 ? 'infant' : a < 10 ? 'child' : a < 16 ? 'adolescent' : a < 30 ? 'youth' : a < 50 ? 'mature' : a < 65 ? 'elder' : 'old'; }
export var STAGE_RU = { infant: 'младенец', child: 'дитя', adolescent: 'отрок', youth: 'юность', mature: 'зрелость', elder: 'пожилой', old: 'старость' };
var CLERGY = { archbishop: 1, bishop: 1, abbot: 1, abbess: 1, priest: 1, monk: 1, nun: 1, deacon: 1 };
export var EMOTIONS = ['calm', 'joy', 'sorrow', 'anger', 'fear', 'cunning', 'pain', 'grief'];
export var EMO_RU = { calm: 'спокойствие', joy: 'радость / торжество', sorrow: 'печаль', anger: 'гнев', fear: 'страх', cunning: 'хитрость (замысел)', pain: 'боль / болезнь', grief: 'скорбь' };
var EMO_ALIAS = { triumph: 'joy', happy: 'joy', sad: 'sorrow', scheming: 'cunning', ill: 'pain' };
export var RANKS = ['king', 'queen', 'prince', 'princess', 'ealdorman', 'chieftain', 'noble', 'noblewoman', 'thegn', 'commoner',
  'archbishop', 'bishop', 'abbot', 'abbess', 'priest', 'monk', 'nun'];

// Причёска, борода, убор, цвета одежды — по культуре, полу, возрасту, рангу. Сид — id персонажа (не ген).
export function persona(o, G) {
  var r = rng('style:' + (o.seed || o.id || 'x'));
  var grp = group(o.culture), age = o.age == null ? 30 : o.age, st = ageStage(age), sex = o.sex === 'f' ? 'f' : 'm';
  var rank = o.rank || (sex === 'f' ? 'noblewoman' : 'noble'), clergy = !!CLERGY[rank];
  var p = { grp: grp, age: age, stage: st, sex: sex, rank: rank, clergy: clergy };
  if (sex === 'm') {
    var hairW = {
      saxon: [['short', 3], ['combed', 4.5], ['long', 2.5]], norse: [['long', 4], ['tied', 3.5], ['short', 2]],
      norsegael: [['long', 4], ['tied', 3], ['combed', 3]], gael: [['long', 6], ['combed', 4]],
      briton: [['combed', 5], ['long', 3], ['short', 2]], frank: [['short', 6], ['combed', 4]]
    }[grp];
    var beardW = {
      saxon: [['none', 2.5], ['short', 2.5], ['full', 2], ['moustache', 2], ['pointed', 1.2]],
      norse: [['full', 3], ['long', 2.5], ['forked', 2], ['short', 1.5], ['moustache', 1]],
      norsegael: [['full', 3], ['forked', 3], ['long', 2], ['short', 2]],
      gael: [['forked', 3], ['pointed', 2.5], ['full', 2], ['short', 1.5], ['none', 1]],
      briton: [['full', 3], ['short', 3], ['pointed', 2], ['none', 2]],
      frank: [['moustache', 5], ['none', 3], ['short', 2]]
    }[grp];
    p.hair = pick(r, hairW);
    p.beard = pick(r, beardW);
    if (clergy) { p.hair = 'tonsure'; r(); p.beard = 'none'; } // латинское духовенство IX в. брилось: упрёк греков в письме Николая I (867), ответ Ратрамна (868); r() — сохранить порядок ГСЧ
    if (age < 17) p.beard = 'none';
    else if (age < 21 && p.beard !== 'none' && p.beard !== 'moustache') p.beard = 'short';
    if (st === 'child' || st === 'infant') p.hair = st === 'infant' ? 'wisps' : (r() < 0.5 ? 'short' : 'combed');
    var b = G.bald * clamp((age - 28) / 40, 0, 1.2);
    p.recede = clamp(b * 1.4, 0, 1);
    if (!clergy && b > 0.62 && (p.hair === 'short' || p.hair === 'combed')) p.hair = 'bald';
  } else {
    var married = o.married != null ? o.married : age >= 18;
    p.married = married;
    if (rank === 'nun' || rank === 'abbess') p.hair = 'veil';
    else if (st === 'infant') p.hair = 'wisps';
    else if (st === 'child' || st === 'adolescent' || !married) p.hair = grp === 'norse' || grp === 'gael' || grp === 'norsegael' ? (r() < 0.6 ? 'braids' : 'loose') : (r() < 0.6 ? 'loose' : 'braids');
    else p.hair = grp === 'norse' ? (r() < 0.5 ? 'knot' : 'veil') : 'veil';
    p.beard = 'none';
    p.recede = 0;
  }
  if (o.hair) p.hair = o.hair;
  if (o.beard) p.beard = o.beard;
  if (p.hair === 'tonsure') p.tonsure = o.tonsure || 'roman'; // в 867 г. — римская (венчиком) повсеместно, см. README
  var hw = 'none';
  if (rank === 'king') hw = grp === 'saxon' ? 'diadem' : grp === 'frank' ? 'crown' : (grp === 'norse' || grp === 'norsegael') ? 'none' : 'circlet';
  if (rank === 'queen') hw = 'circlet';
  if (sex === 'f' && (rank === 'princess' || rank === 'noblewoman') && p.hair !== 'veil' && st !== 'child' && st !== 'infant') hw = 'fillet';
  if ((rank === 'chieftain' || (rank === 'king' && (grp === 'norse' || grp === 'norsegael'))) && r() < 0.4) hw = 'cap';
  if (st === 'infant') hw = 'coif';
  if (o.helmet) hw = 'helmet';
  if (o.headwear) hw = o.headwear;
  p.headwear = hw;
  p.cloak = pick(r, {
    saxon: [[PIG.vermil, 2], [PIG.lapis, 1.5], [PIG.verdi, 1.5], [PIG.folium, 1.2], [PIG.ochre, 1]],
    norse: [[PIG.gules, 2], [PIG.woad, 1.5], [PIG.wool, 2], [PIG.verdi, 1]],
    norsegael: [[PIG.gules, 1.5], [PIG.verdi, 2], [PIG.wool, 2], [PIG.folium, 1]],
    gael: [[PIG.verdi, 1.5], [PIG.folium, 1.5], [PIG.gules, 1.5], [PIG.orpi, 1], [PIG.woad, 1]],
    briton: [[PIG.verdi, 1.5], [PIG.ochre, 1.5], [PIG.gules, 1.5], [PIG.woad, 1], [PIG.wool, 1]],
    frank: [[PIG.folium, 2], [PIG.gules, 2], [PIG.lapis, 1.5], [PIG.verdi, 1]]
  }[grp]);
  p.tunic = pick(r, [[PIG.linen, 2], [PIG.ochre, 1], [PIG.verdi, 1], [PIG.azure, 1], [PIG.rose, 1], [PIG.minium, 0.7]]);
  if (p.tunic === p.cloak) p.tunic = PIG.linen;
  if (rank === 'king' || rank === 'queen') p.cloak = grp === 'frank' ? PIG.folium : grp === 'norse' || grp === 'norsegael' ? PIG.gules : grp === 'saxon' ? pick(r, [[PIG.vermil, 3], [PIG.folium, 2], [PIG.verdi, 1], [PIG.minium, 1]]) : p.cloak;
  p.veil = pick(r, [[PIG.lead, 3], [PIG.linen, 2], [PIG.woad, 1], [PIG.folium, 0.8]]);
  if (rank === 'nun' || rank === 'abbess') p.veil = PIG.black;
  if (rank === 'nun') { p.cloak = '#3a302a'; p.tunic = PIG.linen; } // монахиня — тёмная некрашеная шерсть; у аббатисы из знати — дорогие ткани (Альдхельм, «О девстве», порицает)
  p.greyJitter = r() * 0.3 - 0.15;
  // цвет казулы: канона литургических цветов в IX в. нет (он складывается к ок. 1200) — разные пигменты, у архиепископа чаще пурпур
  p.vest = pick(r, rank === 'archbishop' ? [[PIG.folium, 3], [PIG.vermil, 1], [PIG.lapis, 1]] : [[PIG.vermil, 2], [PIG.folium, 1.5], [PIG.verdi, 1.5], [PIG.lapis, 1], [PIG.ochre, 1], [PIG.gules, 1]]);
  // сложение — облик, не ген (симуляция может передать o.build из черт): у взрослых ~ каждый пятый плотный, каждый седьмой худой
  p.build = o.build || (st === 'infant' || st === 'child' ? 'normal' : pick(r, [['normal', 13], ['stout', 4], ['thin', 3]]));
  return p;
}

/* ---------- рендер ---------- */

export function render(dna, o) {
  o = o || {};
  if (typeof dna === 'string') dna = decodeDNA(dna);
  var G = genes(dna), p = persona(o, G);
  var sid = o.seed || o.id || encodeDNA(dna);
  var uid = o.uid || ('p' + (hash32(encodeDNA(dna) + '|' + JSON.stringify([sid, o.age, o.rank, o.emotion, o.sex, o.culture, o.dead, o.ill, o.scar, o.helmet, o.facing, o.px, o.frame])) % 1679616).toString(36));
  var px = o.px || 256, lod = px < 96 ? 0 : px < 170 ? 1 : 2;
  var SW = lod === 0 ? 1.7 : lod === 1 ? 1.2 : 1; // толще перо на малых размерах
  var dead = !!o.dead, ill = !!o.ill;
  var emo = EMO_ALIAS[o.emotion] || (EMOTIONS.indexOf(o.emotion) >= 0 ? o.emotion : 'calm');
  var J = rng('ink:' + sid); // «рука» писца: мелкое дрожание контуров, своё у каждого
  function T(c) { // сепия для умерших
    if (!dead || c === 'none' || c.charAt(0) !== '#') return c;
    var A = hx(c), l = (0.3 * A[0] + 0.59 * A[1] + 0.11 * A[2]) / 255;
    return ramp(['#2b1c10', '#6e5034', '#cdb48a', '#f2e6c8'], l);
  }
  function fl(d, col, w) { return '<path d="' + d + '" fill="' + T(col) + '" stroke="' + T(INK) + '" stroke-width="' + n(w * SW) + '"/>'; } // заливка с контуром
  function fill(d, col, extra) { return '<path d="' + d + '" fill="' + T(col) + '"' + (extra || '') + '/>'; }
  function line(d, col, w, extra) { return '<path d="' + d + '" fill="none" stroke="' + T(col) + '" stroke-width="' + n(w * SW) + '"' + (extra || '') + '/>'; }
  function pen(pts, w, a, b, col, per) { return fill(stroke(pts, w * SW, a, b, per || (pts.length > 5 ? 2 : 3)), col || INK); }
  function jit(pts, a) { return pts.map(function (q) { return [q[0] + (J() - 0.5) * a, q[1] + (J() - 0.5) * a]; }); }

  var defs = [], bg = [], fig = [], fr = [];
  function F(s) { if (s) fig.push(s); }

  var age = p.age, st = p.stage, fem = p.sex === 'f';
  var c = st === 'infant' ? 1 : clamp((15 - age) / 12, 0, 1); c = c * c * (3 - 2 * c); // «детскость»
  var old = clamp((age - 38) / 34, 0, 1);
  var build = p.build;

  /* --- лицо: размеры по генам --- */
  // ревью: прежний разброс давал «одно лицо» при одинаковой причёске — размах форм и ползунков увеличен
  var FS = { oval: [26.5, 0.8, 6, 0], round: [29.5, 0.9, 8, -3], long: [24.8, 0.74, 5, 6], square: [28.5, 0.97, 9.5, 0], heart: [27.5, 0.68, 4, 1.5], diamond: [25.6, 0.74, 4.5, 2] }[G.face];
  var W = FS[0] + (fem ? -1.4 : 0) + (build === 'stout' ? 2 : build === 'thin' ? -1.5 : 0) + c * 1.2; // у детей щёки полнее
  var jawF = FS[1] + (G.jaw - 0.5) * 0.26 + (fem ? -0.07 : 0) + (build === 'stout' ? 0.08 : 0) - c * 0.05;
  var chinW = FS[2] + (G.chin - 0.5) * 4.5 - (fem ? 1 : 0);
  var PZ = rng('pose:' + sid), cx = 75 + PZ() * 2.4, yaw = 0.27 + PZ() * 0.15; // свой поворот головы у каждого (не ген)
  var vE = (G.eyeSet - 0.5) * 3 * (1 - c), vN = (G.noseSize - 0.5) * 3.5 * (1 - c); // высота глаз и длина средней трети лица
  var top = lerp(27, 36, c), browY = lerp(62, 74, c) + vE * 0.8, eyeY = lerp(70, 81, c) + vE, noseY = lerp(88, 92, c) + vN * 0.7, mouthY = lerp(98, 99.5, c) + vN;
  var chinY = lerp(114 + FS[3] + (G.chin - 0.5) * 8 + vN * 0.6 - (fem ? 2.5 : 0), 106, c), jawY = lerp(103 + FS[3] * 0.5, 99, c);
  if (old > 0) { jawY += old * 2; chinY += old * 1; }
  var jw = W * jawF;
  var midX = cx + W * Math.sin(yaw);
  function X(u, R) { return cx + (R || W) * Math.sin(u * Math.PI / 2 + yaw); }
  var cheekB = (G.cheek - 0.5) * 5;
  var chinX = midX + 1.5;

  // контур головы (по часовой от макушки): дальняя сторона — профиль, ближняя — щека и челюсть
  var headPts = [
    [cx + 2, top], [cx + W * 0.8, top + 7], [cx + W * 1.0, browY - 9], [cx + W * 1.05, browY - 1], [cx + W * 0.97 + cheekB * 0.3, eyeY + 1],
    [cx + W * 1.02 + cheekB, eyeY + 9], [cx + W * 0.9, noseY + 3], [cx + jw * 0.92, mouthY + 1], [chinX + chinW * 0.8, chinY - 2.5], [chinX, chinY],
    [chinX - chinW - 3, chinY - 3], [cx - jw, jawY], [cx - W * 1.0, noseY - 2], [cx - W * 1.07, browY], [cx - W * 0.98, top + 16], [cx - W * 0.6, top + 4]
  ];
  if (build === 'stout' || old > 0.5) headPts.splice(11, 0, [cx - jw * 0.55, jawY + 6 + old * 2]);
  headPts = jit(headPts, 0.6);
  var headD = spline(headPts, true);

  /* --- цвета --- */
  var skin = ramp(SKIN, G.skin * 0.85 + (p.grp === 'norse' ? -0.05 : 0) + c * -0.05);
  if (ill) skin = mix(skin, '#c8c9a0', 0.38);
  var verd = '#7d7442'; // зеленоватая тень (подмалёвок) — как в миниатюрах
  var skinSh = mix(mix(skin, verd, 0.22), '#8a5f3e', 0.26), skinSh2 = mix(skin, '#5a4426', 0.5);
  var hairBase = G.red > 0.68 ? ramp(RED, (G.red - 0.68) / 0.32 * 0.6 + G.tone * 0.4) : ramp(HAIR, G.tone * (1 - c * 0.15) + c * 0.12);
  var grey = clamp((age - 30) / 32 + p.greyJitter, 0, 1); grey = Math.pow(grey, 1.5);
  var hairC = mix(hairBase, '#dcd6c8', grey * 0.9);
  var hairD = mix(hairC, INK, 0.62), hairL = mix(hairC, LEAD, 0.45), browC = mix(mix(hairBase, '#cfcabd', grey * 0.6), INK, 0.35);
  var lipC = mix(skin, PIG.vermil, fem ? 0.5 : 0.36);
  var eyeC = EYECOL[G.eyeColor];

  /* --- ранг: металл рамки --- */
  var royal = { king: 1, queen: 1, prince: 1, princess: 1 }[p.rank], nobleR = { ealdorman: 1, chieftain: 1, noble: 1, noblewoman: 1 }[p.rank];
  var metal = p.clergy ? ({ archbishop: 'gold', bishop: 'gold', abbot: 'bronze', abbess: 'bronze' }[p.rank] || 'ink') : royal ? 'gold' : nobleR ? 'silver' : p.rank === 'thegn' ? 'bronze' : 'ink';
  if (o.metal) metal = o.metal;
  var MET = { gold: [PIG.goldL, PIG.gold, PIG.goldD], silver: [PIG.silverL, PIG.silver, PIG.silverD], bronze: [PIG.bronzeL, PIG.bronze, PIG.bronzeD], ink: ['#efe2c4', '#d8c29a', '#8a7048'] }[metal];

  var frameD = 'M4 197V60A76 57 0 0 1 156 60V197Z', innerD = 'M11 191V61A69 51 0 0 1 149 61V191Z';
  defs.push('<clipPath id="' + uid + 'f"><path d="' + innerD + '"/></clipPath>');
  defs.push('<clipPath id="' + uid + 'h"><path d="' + headD + '"/></clipPath>');
  defs.push('<linearGradient id="' + uid + 'g" x1="0" y1="0" x2=".7" y2="1"><stop offset="0" stop-color="' + T(MET[0]) + '"/><stop offset=".45" stop-color="' + T(MET[1]) + '"/><stop offset=".7" stop-color="' + T(MET[0]) + '"/><stop offset="1" stop-color="' + T(MET[2]) + '"/></linearGradient>');
  // штриховка гравёра: одна прямая, одна встречная
  defs.push('<pattern id="' + uid + 'x" width="2.4" height="2.4" patternUnits="userSpaceOnUse" patternTransform="rotate(-38)"><path d="M0 1.2h2.4" stroke="' + T(INK) + '" stroke-width=".5"/></pattern>');
  if (lod >= 2) defs.push('<pattern id="' + uid + 'y" width="2.8" height="2.8" patternUnits="userSpaceOnUse" patternTransform="rotate(40)"><path d="M0 1.4h2.8" stroke="' + T(INK) + '" stroke-width=".42"/></pattern>');
  // румянец
  defs.push('<radialGradient id="' + uid + 'r"><stop offset="0" stop-color="' + T(PIG.vermil) + '" stop-opacity=".42"/><stop offset="1" stop-color="' + T(PIG.vermil) + '" stop-opacity="0"/></radialGradient>');
  var HATCH = 'url(#' + uid + 'x)', HATCH2 = lod >= 2 ? 'url(#' + uid + 'y)' : HATCH;

  /* --- фон: плашка культуры с белильными «тройками» точек, как в рукописях --- */
  var ground = o.ground || GROUNDS[p.grp];
  bg.push(fill(innerD, ground));
  if (lod >= 1) {
    var dotC = p.grp === 'norse' || p.grp === 'briton' ? PIG.goldL : PIG.lead;
    defs.push('<pattern id="' + uid + 'p" width="16" height="16" patternUnits="userSpaceOnUse"><g fill="' + T(dotC) + '" opacity=".55"><circle cx="4" cy="3.2" r=".9"/><circle cx="2.6" cy="5.6" r=".9"/><circle cx="5.4" cy="5.6" r=".9"/><circle cx="12" cy="12.5" r=".7"/></g></pattern>');
    bg.push(fill(innerD, 'url(#' + uid + 'p)'));
    // светлая «отмывка» к верху арки и тёмная к низу — объём плашки
    defs.push('<linearGradient id="' + uid + 'l" x2="0" y2="1"><stop offset="0" stop-color="' + T(LEAD) + '" stop-opacity=".16"/><stop offset=".5" stop-color="' + T(INK) + '" stop-opacity="0"/><stop offset="1" stop-color="' + T(INK) + '" stop-opacity=".35"/></linearGradient>');
    bg.push(fill(innerD, 'url(#' + uid + 'l)'));
    // неровность отмывки по пергаменту (фильтр шума — только на фоне, лица чистые)
    if (o.grain !== false) {
      defs.push('<filter id="' + uid + 'w" x="0" y="0" width="1" height="1"><feTurbulence type="fractalNoise" baseFrequency=".07 .1" numOctaves="3" seed="' + (hash32(sid) % 97) + '"/><feColorMatrix values="0 0 0 0 .25 0 0 0 0 .15 0 0 0 0 .05 1.4 0 0 0 -.5"/></filter>');
      bg.push('<rect x="11" y="10" width="138" height="181" filter="url(#' + uid + 'w)" opacity=".5"/>');
    }
  }

  /* --- тело и одежда --- */
  var bs = 1 - c * 0.3; // ширина плеч
  function bx(x) { return cx + (x - cx) * bs; }
  var nb = lerp(127, 118, c); // основание шеи: у детей шея короче, плечи выше
  var stout = build === 'stout' ? 1.12 : 1;
  var neckL = cx - W * (fem ? 0.44 : 0.52) * stout, neckR = cx + W * (fem ? 0.52 : 0.62) * stout;
  var shY = lerp(137, 129, c);
  var bodyD = 'M' + P([bx(-6), 200]) + 'L' + P([bx(-3), shY + 30]) + 'C' + P([bx(1), shY + 12]) + ' ' + P([bx(16), shY + 2]) + ' ' + P([bx(36), shY - 1]) +
    'C' + P([bx(48), shY - 3]) + ' ' + P([neckL - 3, nb + 2]) + ' ' + P([neckL, nb - 4]) + 'L' + P([neckR, nb - 5]) +
    'C' + P([neckR + 3, nb + 1]) + ' ' + P([bx(114), shY - 5]) + ' ' + P([bx(130), shY - 1]) +
    'C' + P([bx(147), shY + 4]) + ' ' + P([bx(158), shY + 16]) + ' ' + P([bx(166), 200]) + 'Z';
  var neckline = [[neckL - 2, nb - 2], [midX - 3, nb + 9], [neckR + 2, nb - 3]];
  var necklineD = spline(neckline, false);
  var B = [bx(40), shY + 2]; // фибула на правом плече фигуры (слева для зрителя)
  var hemGold = royal || p.rank === 'ealdorman' || p.rank === 'noblewoman' || p.rank === 'chieftain';
  var clipN = 0;
  function shade(clipD, shapeD, strength) { // отмывка тени + гравюрная штриховка внутри формы
    var id = uid + 'c' + (clipN++);
    defs.push('<clipPath id="' + id + '"><path d="' + clipD + '"/></clipPath>');
    return '<g clip-path="url(#' + id + ')">' + fill(shapeD, INK, ' opacity="' + (strength || 0.22) + '"') + (lod >= 1 ? fill(shapeD, HATCH, ' opacity=".55"') : '') + '</g>';
  }
  function folds(list, col) { // складки: тёмный штрих + белильный блик рядом (каролингская манера)
    var s = '';
    var dk = '', lt = '';
    list.forEach(function (f) {
      var a = f[0], b = f[f.length - 1], m = f[f.length >> 1], dx = b[0] - a[0], dy = b[1] - a[1], d = Math.sqrt(dx * dx + dy * dy) || 1;
      var bend = ((m[0] - a[0]) * -dy + (m[1] - a[1]) * dx) / d * 1.6;
      dk += lock(a, b, bend, 1.7 * SW);
      if (lod >= 1) lt += lock([a[0] - 1.6, a[1] + 1.5], [b[0] - 2, b[1]], bend, 1.1 * SW);
    });
    return fill(dk, mix(col, INK, 0.6)) + (lt ? fill(lt, mix(col, LEAD, 0.6)) : '');
  }
  function band(d, w, col, pearls) { // кайма: золото с жемчугом
    var s = line(d, INK, w + 1.2) + line(d, col, w);
    if (pearls && lod >= 1) s += line(d, PIG.lead, w * 0.42, ' stroke-dasharray="0 ' + n(w * 1.2) + '" stroke-linecap="round"');
    return s;
  }
  // тень дальнего плеча и бока — по форме, а не половиной фигуры
  var farShadow = 'M' + P([neckR + 4, nb - 6]) + 'C' + P([bx(118), shY + 2]) + ' ' + P([bx(136), shY + 12]) + ' ' + P([bx(134), 200]) + 'H170V' + n(shY - 30) + 'Z';

  if (st === 'infant') {
    F(fill(bodyD, PIG.lead) + shade(bodyD, farShadow, 0.12) + line('M' + P([bx(28), 174]) + 'Q80 164 ' + P([bx(134), 176]) + 'M' + P([bx(22), 188]) + 'Q80 178 ' + P([bx(142), 190]), INK2, 0.8) + line(bodyD, INK, 1.3));
  } else if (p.clergy && !fem) {
    // казула колоколом, амикт; паллий у архиепископа; у монаха — ряса с куколем. Митр в 867 г. нет.
    var monk = p.rank === 'monk' || p.rank === 'abbot';
    var vest = monk ? (p.grp === 'gael' ? '#d8cfbb' : '#3a302a') : p.vest;
    var chas = 'M' + P([bx(-6), 200]) + 'C' + P([bx(2), shY + 12]) + ' ' + P([bx(22), shY - 5]) + ' ' + P([neckL, nb - 4]) + 'L' + P([neckR, nb - 5]) + 'C' + P([bx(138), shY - 5]) + ' ' + P([bx(158), shY + 12]) + ' ' + P([bx(166), 200]) + 'Z';
    F(fill(chas, vest) + shade(chas, farShadow));
    F(folds([[[bx(30), shY + 8], [bx(22), 175], [bx(18), 200]], [[bx(52), shY + 6], [bx(48), 178], [bx(50), 200]], [[bx(122), shY + 4], [bx(130), 178], [bx(136), 200]]], vest));
    if (monk) {
      var cowl = 'M' + P([neckL - 16, nb + 10]) + 'C' + P([neckL - 14, nb - 10]) + ' ' + P([neckR + 10, nb - 12]) + ' ' + P([neckR + 16, nb + 8]) + 'C' + P([neckR, nb + 4]) + ' ' + P([neckL, nb + 4]) + ' ' + P([neckL - 16, nb + 10]) + 'Z';
      F(fl(cowl, mix(vest, INK, 0.18), 1.1));
    } else {
      F(band('M' + P([midX - 1, nb + 8]) + 'V200', 7, PIG.gold, true)); // орфрей
      F(line(necklineD, INK, 6.6) + line(necklineD, PIG.lead, 5.2) + line(necklineD, INK2, 0.5)); // амикт
      if (p.rank === 'archbishop') { // паллий — белая полоса с чёрными крестами
        var pal = 'M' + P([neckL - 12, nb + 8]) + 'Q' + P([midX - 2, nb + 30]) + ' ' + P([neckR + 12, nb + 6]);
        var palV = 'M' + P([midX - 1, nb + 19]) + 'V200';
        F(line(pal + palV, INK, 7.4) + line(pal + palV, PIG.lead, 6));
        var cr = '';
        [[midX - 1, nb + 32], [midX - 1, nb + 50], [neckL - 5, nb + 13], [neckR + 6, nb + 12]].forEach(function (q) { cr += 'M' + P([q[0], q[1] - 2.6]) + 'v5.2m-2.6-2.6h5.2'; });
        F(line(cr, PIG.black, 1.5));
      }
    }
    if (p.rank === 'bishop' || p.rank === 'archbishop' || p.rank === 'abbot' || p.rank === 'abbess') {
      // посох-крюк (островной тип), за плечом справа
      var cz = 'M139 200V92', ch2 = 'M139 93c0-15 15-16 15-4 0 7-7 9-9 4';
      F(line(cz, INK, 4.2) + line(cz, PIG.gold, 2.6) + line(ch2, INK, 4.6) + line(ch2, PIG.gold, 2.8) + (lod >= 1 ? line(ch2, PIG.goldL, 1, ' stroke-dasharray="0 2.4" stroke-linecap="round"') : ''));
    }
    F(line(chas, INK, 1.3));
  } else if (fem) {
    F(fill(bodyD, p.tunic));
    // мантия на оба плеча, сколота фибулой на груди
    var mL = 'M' + P([bx(-6), 200]) + 'L' + P([bx(-3), shY + 30]) + 'C' + P([bx(1), shY + 12]) + ' ' + P([bx(16), shY + 2]) + ' ' + P([bx(36), shY - 1]) + 'C' + P([bx(48), shY - 2]) + ' ' + P([neckL - 4, nb + 4]) + ' ' + P([neckL - 2, nb + 8]) + 'C' + P([neckL + 2, nb + 20]) + ' ' + P([midX - 7, nb + 30]) + ' ' + P([midX - 10, 200]) + 'Z';
    var mR = 'M' + P([bx(166), 200]) + 'C' + P([bx(158), shY + 16]) + ' ' + P([bx(147), shY + 4]) + ' ' + P([bx(130), shY - 1]) + 'C' + P([bx(114), shY - 5]) + ' ' + P([neckR + 5, nb + 2]) + ' ' + P([neckR + 2, nb + 6]) + 'C' + P([neckR - 2, nb + 20]) + ' ' + P([midX + 6, nb + 30]) + ' ' + P([midX + 8, 200]) + 'Z';
    if (st !== 'child') {
      F(fill(mL, p.cloak) + fill(mR, p.cloak) + shade(mR, farShadow));
      F(folds([[[bx(22), shY + 10], [bx(26), 178], [bx(24), 200]], [[bx(40), shY + 6], [bx(46), 180], [bx(44), 200]], [[bx(128), shY + 6], [bx(124), 180], [bx(128), 200]]], p.cloak));
      if (hemGold) F(band('M' + P([neckL - 1, nb + 9]) + 'C' + P([neckL + 3, nb + 21]) + ' ' + P([midX - 7, nb + 31]) + ' ' + P([midX - 9, 200]), 2.6, PIG.gold, true) + band('M' + P([neckR + 1, nb + 7]) + 'C' + P([neckR - 3, nb + 21]) + ' ' + P([midX + 5, nb + 31]) + ' ' + P([midX + 7, 200]), 2.6, PIG.gold, true));
      F(line(mL, INK, 1.2) + line(mR, INK, 1.2));
    } else F(shade(bodyD, farShadow));
    F(band(necklineD, 2.8, hemGold ? PIG.gold : mix(p.tunic, INK, 0.3), hemGold));
  } else {
    // мужчина: туника + плащ, сколотый на правом плече; правая рука свободна
    F(fill(bodyD, p.tunic) + shade(bodyD, 'M' + P([bx(-10), 150]) + 'C' + P([bx(10), 170]) + ' ' + P([bx(20), 180]) + ' ' + P([bx(30), 200]) + 'H-10Z', 0.16));
    var cloakD = 'M' + P(B) + 'C' + P([B[0] + 14, nb + 12]) + ' ' + P([neckR - 6, nb + 9]) + ' ' + P([neckR + 2, nb - 2]) + 'C' + P([neckR + 6, nb + 2]) + ' ' + P([bx(116), shY - 5]) + ' ' + P([bx(131), shY]) +
      'C' + P([bx(148), shY + 5]) + ' ' + P([bx(158), shY + 16]) + ' ' + P([bx(166), 200]) + 'L' + P([B[0] + 16, 200]) + 'C' + P([B[0] + 10, 184]) + ' ' + P([B[0] + 5, 166]) + ' ' + P(B) + 'Z';
    var backD = 'M' + P([bx(-6), 200]) + 'L' + P([bx(-3), shY + 30]) + 'C' + P([bx(0), shY + 18]) + ' ' + P([bx(4), shY + 10]) + ' ' + P([bx(10), shY + 6]) + 'C' + P([bx(6), shY + 26]) + ' ' + P([bx(6), 186]) + ' ' + P([bx(8), 200]) + 'Z';
    if (st !== 'child') {
      F(fl(backD, mix(p.cloak, INK, 0.25), 1));
      F(fill(cloakD, p.cloak) + shade(cloakD, farShadow));
      // складки веером от фибулы — главный «рукописный» мотив драпировки
      F(folds([[[B[0] + 4, B[1] + 4], [B[0] + 18, 168], [B[0] + 30, 186], [B[0] + 34, 200]], [[B[0] + 6, B[1] + 2], [B[0] + 28, 160], [B[0] + 50, 178], [B[0] + 58, 200]],
        [[B[0] + 8, B[1] - 1], [B[0] + 36, nb + 18], [B[0] + 66, 166], [B[0] + 82, 188]], [[bx(126), shY + 6], [bx(124), 172], [bx(128), 200]]], p.cloak));
      if (hemGold) F(band('M' + P(B) + 'C' + P([B[0] + 5, 166]) + ' ' + P([B[0] + 10, 184]) + ' ' + P([B[0] + 16, 200]), 2.6, PIG.gold, true));
      F(line(cloakD, INK, 1.25));
      // рукав и рука под плащом — складки туники
      F(folds([[[bx(14), shY + 14], [bx(16), 180], [bx(12), 200]], [[bx(26), shY + 10], [bx(30), 182], [bx(28), 200]]], p.tunic));
    } else F(shade(bodyD, farShadow));
    F(band(necklineD, 3, royal || nobleR ? PIG.gold : mix(p.tunic, INK, 0.35), royal || nobleR));
    F(line(bodyD, INK, 1.3));
    if (st !== 'child') {
      var gg = p.grp;
      if (gg === 'gael' || gg === 'briton' || gg === 'norsegael') { // кольцевая (пеннанулярная) брошь с иглой
        var bm = royal || nobleR ? PIG.silver : PIG.bronze;
        F('<circle cx="' + n(B[0]) + '" cy="' + n(B[1]) + '" r="5.6" fill="none" stroke="' + T(INK) + '" stroke-width="' + n(3.6 * SW) + '"/><circle cx="' + n(B[0]) + '" cy="' + n(B[1]) + '" r="5.6" fill="none" stroke="' + T(bm) + '" stroke-width="' + n(2.1 * SW) + '"/>' + line('M' + P([B[0] - 8, B[1] - 8]) + 'L' + P([B[0] + 10, B[1] + 13]), INK, 2.2) + line('M' + P([B[0] - 8, B[1] - 8]) + 'L' + P([B[0] + 10, B[1] + 13]), bm, 1.1));
      } else { // дисковая фибула с крестом и гранатами
        var disc = gg === 'frank' || royal ? PIG.gold : PIG.silver;
        F('<circle cx="' + n(B[0]) + '" cy="' + n(B[1]) + '" r="5.8" fill="' + T(disc) + '" stroke="' + T(INK) + '" stroke-width="' + n(1 * SW) + '"/>' + line('M' + P([B[0] - 3.6, B[1]]) + 'h7.2M' + P([B[0], B[1] - 3.6]) + 'v7.2', gg === 'saxon' ? PIG.gules : PIG.black, 1.5) + '<circle cx="' + n(B[0] - 1.6) + '" cy="' + n(B[1] - 1.8) + '" r="1.1" fill="' + T(LEAD) + '"/>');
      }
      if ((gg === 'norse' || gg === 'norsegael') && (royal || nobleR)) {
        // серебряная гривна и браслеты — находки IX в. [A как предметы]
        var nr = 'M' + P([neckL - 3, nb + 1]) + 'Q' + P([midX - 3, nb + 16]) + ' ' + P([neckR + 3, nb]);
        F(line(nr, INK, 4.4) + line(nr, PIG.silver, 3) + line(nr, PIG.silverD, 0.8, ' stroke-dasharray="1.4 1.4"'));
        var ar = 'M' + P([bx(9), 179]) + 'q9 3.5 18 1.5M' + P([bx(8), 185]) + 'q9 3.5 18 1.5'; // браслеты на рукаве, не у края рамки
        F(line(ar, INK, 3.8) + line(ar, PIG.silver, 2.3));
      }
    }
  }

  /* --- шея --- */
  var neckD = 'M' + P([neckL + 1, jawY - 8]) + 'C' + P([neckL, jawY + 14]) + ' ' + P([neckL - 1, nb - 6]) + ' ' + P([neckL - 2, nb + 4]) +
    'Q' + P([midX - 4, nb + 12]) + ' ' + P([neckR + 2, nb + 2]) + 'C' + P([neckR + 1, nb - 8]) + ' ' + P([neckR, chinY + 4]) + ' ' + P([neckR - 2, chinY - 8]) + 'Z';

  /* --- волосы --- */
  var v = G.tex === 'curly' ? 5.5 : G.tex === 'thick' ? 4.5 : G.tex === 'wavy' ? 4 : 3;
  if (fem) v += 1;
  var rec = p.recede || 0;
  var H = p.hair, long = 0;
  if (H === 'long') long = fem ? 34 : 24;
  if (H === 'loose') long = 40;
  if (H === 'tonsure' && p.tonsure === 'insular') long = 16;
  var backHair = '';
  if (long) {
    var Lb = nb + long - 8;
    backHair = spline([[cx - W * 0.4, top + 2], [cx - W * 1.12 - v, browY - 4], [cx - W * 1.25 - v, jawY], [cx - W * 1.22 - v, Lb - 6], [cx - W * 0.95, Lb + 2], [cx - W * 0.4, Lb - 6], [cx + W * 0.35, Lb - 10],
      [cx + W * 0.95 + v * 0.5, Lb - 8], [cx + W * 1.12 + v * 0.6, jawY + 4], [cx + W * 1.08 + v * 0.6, browY - 2], [cx + W * 0.5, top + 2]], true);
  } else if (H === 'tied') {
    backHair = spline([[cx - W * 0.9, browY + 6], [cx - W * 1.32 - v, noseY + 2], [cx - W * 1.22 - v, jawY + 22], [cx - W * 1.0, nb + 12], [cx - W * 0.95, jawY + 10], [cx - W * 0.92, noseY + 4]], true);
  } else if (H === 'knot') {
    backHair = spline([[cx - W * 0.95, browY + 2], [cx - W * 1.4 - v, browY + 1], [cx - W * 1.45 - v, noseY + 4], [cx - W * 1.05, noseY + 8]], true);
  }
  var outerH = [[cx + W * 1.02 + v * 0.5, browY - 5], [cx + W * 0.92 + v * 0.8, top + 10 - v * 0.3], [cx + W * 0.38, top - v], [cx - W * 0.42, top - v * 0.9], [cx - W * 1.0 - v, top + 14], [cx - W * 1.15 - v, browY + 2]];
  function hl(rc) { // линия роста волос: от дальнего виска к ближнему
    return [[cx + W * 0.98, browY - 6 - rc * 3], [cx + W * 0.7, browY - 13 - rc * 7], [midX - 1, browY - 16 - rc * 12], [cx - W * 0.32, browY - 14 - rc * 9], [cx - W * 0.7, browY - 9 - rc * 5], [cx - W * 0.8, eyeY + 1]];
  }
  var frontHair = '', hline = null, nearSide = null, lockD = '', lockL = '';
  var LOCKS = H === 'short' || H === 'combed' || H === 'long' || H === 'tied' || H === 'tonsure' || H === 'loose' || H === 'braids' || H === 'knot';
  if (LOCKS || H === 'wisps') {
    hline = hl(H === 'loose' || H === 'braids' ? 0 : rec);
    var down = H === 'short' || H === 'tied' || H === 'wisps' || H === 'knot' ? 0 : H === 'combed' ? 1 : 2; // loose/braids/long — до челюсти, уши закрыты
    if (H === 'tonsure') down = 0;
    if (down === 0) nearSide = [[cx - W * 1.13 - v * 0.6, browY + 8], [cx - W * 1.07, eyeY + 4], [cx - W * 0.94, eyeY + 1], [cx - W * 0.84, browY + 3]]; // над ухом
    else if (down === 1) nearSide = [[cx - W * 1.17 - v * 0.8, eyeY + 4], [cx - W * 1.1, noseY + 6], [cx - W * 0.86, noseY + 4], [cx - W * 0.76, eyeY + 3]];
    else nearSide = [[cx - W * 1.22 - v, eyeY + 8], [cx - W * 1.16, jawY + 8], [cx - W * 0.88, jawY + 2], [cx - W * 0.82, noseY], [cx - W * 0.74, eyeY + 2]];
    if (fem && (H === 'loose' || H === 'braids')) hline = [[cx + W * 0.98, browY - 2], [cx + W * 0.78, browY - 12], [midX + 1, browY - 17], [cx - W * 0.3, browY - 15], [cx - W * 0.66, browY - 8], [cx - W * 0.76, eyeY + 2]];
    // волнистый («лопастной») край шапки волос: прядь за прядью
    var O16 = resample(sample(jit(outerH.concat(nearSide.slice(0, 2)), 0.8), 3), lod === 0 ? 8 : 16);
    var lob = O16.map(function (q, k) { var dx = q[0] - cx, dy = q[1] - browY - 4, d = Math.sqrt(dx * dx + dy * dy) || 1, a = (k % 2 ? 1 : -0.3) * (0.5 + v * 0.22); return [q[0] + dx / d * a, q[1] + dy / d * a]; });
    frontHair = spline(lob.concat(nearSide.slice(2)), false) + 'L' + P(hline[hline.length - 1]) + splineTail(hline.slice().reverse()) + 'Z';
    if (H === 'wisps') frontHair = spline([[cx + W * 0.85, top + 14], [cx + W * 0.3, top + 1], [cx - W * 0.5, top + 2], [cx - W * 0.9, top + 14], [cx - W * 0.5, top + 8], [cx, top + 7], [cx + W * 0.5, top + 9]], true);
    // пряди-«запятые» от макушки к линии роста и вниз по ближней стороне
    if (LOCKS && lod >= 1) {
      // пряди рядами вдоль «шапки» волос: между внешним силуэтом и линией роста (манера каролингских голов)
      var M = 24, O = resample(sample(lob, 2), M), Hl = resample(sample(hline, 3), M);
      var bands = lod === 2 ? [0.25, 0.62] : [0.4], seg = lod === 2 ? 6 : 8, wv = G.tex === 'curly' ? 1.6 : G.tex === 'wavy' ? 1 : 0.4;
      bands.forEach(function (lam, bi) {
        for (var a0 = -(bi % 2) * seg / 2; a0 < M - 2; a0 += seg) {
          var pts = [];
          for (var k = Math.max(0, Math.round(a0)); k <= Math.min(M - 1, Math.round(a0 + seg)); k++) {
            var ll = lam + Math.sin(k * 1.7 + bi) * 0.05 * wv;
            pts.push([lerp(O[k][0], Hl[k][0], ll), lerp(O[k][1], Hl[k][1], ll)]);
          }
          if (pts.length < 3) continue;
          var p0 = pts[0], p1 = pts[pts.length - 1], pm = pts[pts.length >> 1], ddx = p1[0] - p0[0], ddy = p1[1] - p0[1], dl = Math.sqrt(ddx * ddx + ddy * ddy) || 1;
          var bd0 = ((pm[0] - p0[0]) * -ddy + (pm[1] - p0[1]) * ddx) / dl * 2; // прогиб пряди по дуге
          lockD += lock(p0, p1, bd0, 2.8);
          lockL += lock([p0[0] + 1, p0[1] + 1.6], [lerp(p0[0], p1[0], 0.8), lerp(p0[1], p1[1], 0.8) + 1.6], bd0 * 0.8, 1.3);
        }
      });
      if (G.tex === 'curly' && lod >= 2) { // завитки по краю (кудри)
        for (var k3 = 1; k3 < M - 1; k3 += 3) { var e = O[k3]; lockD += 'M' + P([e[0] + 2.2, e[1] + 1]) + 'a2.2 2.2 0 1 1-2.2-2.2a1.3 1.3 0 1 1 1.1 1.5z'; }
      }
    }
  }
  var tonsureD = '';
  if (H === 'tonsure') {
    if (p.tonsure === 'roman') tonsureD = 'M' + P([cx - W * 0.74, top + 7]) + 'C' + P([cx - W * 0.6, top + 16]) + ' ' + P([cx + W * 0.6, top + 17]) + ' ' + P([cx + W * 0.86, top + 8]) + 'L' + P([cx + W * 0.9, top - 8]) + 'L' + P([cx - W * 0.8, top - 8]) + 'Z';
    else tonsureD = 'M' + P([cx - W * 0.86, browY + 2]) + 'C' + P([cx - W * 0.7, top + 8]) + ' ' + P([cx - W * 0.2, top + 2]) + ' ' + P([cx + W * 0.2, top]) + 'L' + P([cx + W * 1.2, top - 8]) + 'L' + P([cx + W * 1.2, browY]) + 'Z';
  }
  if (H === 'bald') {
    frontHair = spline([[cx - W * 0.8, browY - 6], [cx - W * 1.12 - v * 0.6, browY - 3], [cx - W * 1.18 - v * 0.6, eyeY + 6], [cx - W * 1.05, noseY + 2], [cx - W * 0.92, noseY - 1], [cx - W * 0.86, eyeY + 2]], true);
    lockD = lod >= 1 ? lock([cx - W * 0.9, browY - 3], [cx - W * 1.05, noseY], -1.5, 2.6) + lock([cx - W * 1.05, browY], [cx - W * 0.95, noseY + 1], 1.5, 2) : '';
  }

  /* --- борода и усы --- */
  var beardD = '', mousD = '', bLocks = '', bLocksL = '';
  var bd = p.beard;
  var mLc = [X(-0.26, W * 0.95), mouthY], mRc = [X(0.24, W * 0.95), mouthY];
  var BL = { short: 3, full: 9, pointed: 14, long: 24, forked: 20, moustache: 0, none: 0 }[bd] || 0;
  if (BL) {
    var bp = [[cx - W * 0.99, eyeY + 3], [cx - W * 0.74, noseY], [mLc[0] - 3, mouthY - 0.5], [midX + 1, mouthY + 4.5], [mRc[0] + 2.5, mouthY - 1], [cx + W * 0.9, noseY - 2],
      [cx + W * 0.95, jawY - 6]];
    var low;
    if (bd === 'forked') low = [[chinX + chinW + 4, chinY + BL * 0.5], [chinX + 5, chinY + BL], [chinX + 0.5, chinY + BL * 0.55], [chinX - 4, chinY + BL * 0.95], [cx - jw - 1, jawY + 5]];
    else if (bd === 'pointed') low = [[chinX + chinW + 3, chinY + BL * 0.35], [chinX + 1.5, chinY + BL], [cx - jw * 0.6, jawY + 8], [cx - jw - 2, jawY + 3]];
    else if (bd === 'long') low = [[cx + jw * 0.98 + 2, jawY + 8], [chinX + chinW + 4, chinY + BL * 0.8], [chinX - 1, chinY + BL], [cx - jw * 0.7, jawY + BL * 0.75], [cx - jw - 2, jawY + 6]];
    else low = [[chinX + chinW + 2, chinY + BL * 0.5 - 1], [chinX + 0.5, chinY + BL], [chinX - chinW - 5, chinY + BL * 0.6 - 1], [cx - jw - 1.5, jawY + 2]];
    beardD = spline(jit(bp.concat(low), 0.6), true);
    if (lod >= 1) {
      var nb2 = lod === 2 ? 9 : 5;
      for (var s2 = 0; s2 < nb2; s2++) {
        var t2 = (s2 + 0.5) / nb2;
        var x0 = lerp(cx - W * 0.9, cx + W * 0.86, t2), y0 = lerp(eyeY + 8, noseY + 4, Math.abs(t2 - 0.45) < 0.25 ? 1 : 0.4);
        var x1 = lerp(cx - jw, chinX + chinW + 3, t2), y1 = chinY + BL * (1 - Math.abs(t2 - 0.55) * 1.1) - 1;
        if (bd === 'forked') { x1 += t2 < 0.55 ? -2 : 3; }
        var lk = lock([x0, y0], [x1, y1], (s2 % 2 ? 2 : -2), s2 % 2 ? 3 : 1.8);
        if (s2 % 2) bLocks += lk; else bLocksL += lk;
      }
      if (bd === 'long' && (p.grp === 'norse' || p.grp === 'norsegael')) { // косица в бороде
        for (var k2 = 0; k2 < 4; k2++) bLocks += 'M' + P([chinX - 3, chinY + 6 + k2 * 4]) + 'l3 2.6 3-2.6-3 1.2z';
      }
    }
  }
  if (bd && bd !== 'none') {
    var droop = bd === 'moustache' ? 3.2 : 2;
    mousD = 'M' + P([mLc[0] - 3, mouthY + droop]) + 'C' + P([mLc[0] - 2, mouthY - 3]) + ' ' + P([midX - 3, noseY + 1]) + ' ' + P([midX + 1.5, noseY + 3.5]) +
      'C' + P([midX + 5, noseY + 1]) + ' ' + P([mRc[0] + 1, mouthY - 3]) + ' ' + P([mRc[0] + 2, mouthY + droop * 0.8]) +
      'C' + P([mRc[0] - 1, mouthY - 0.5]) + ' ' + P([midX + 4, mouthY - 2.2]) + ' ' + P([midX + 1.5, mouthY - 1.5]) + 'C' + P([midX - 2, mouthY - 2.2]) + ' ' + P([mLc[0] + 1, mouthY - 0.5]) + ' ' + P([mLc[0] - 3, mouthY + droop]) + 'Z';
  }

  /* --- эмоции --- */
  var E = { calm: [0, 0, 1, 0.2, 0], joy: [-1.2, -1, 0.78, 1.5, 0], sorrow: [-2.6, 1, 0.8, -0.9, 0], anger: [3.6, -2, 0.74, -0.8, 0], fear: [-2.6, -2.4, 1.25, -0.3, 1], cunning: [0.6, -0.8, 0.7, 0.5, 0], pain: [-1.8, 1, 0.45, -0.8, 1], grief: [-3, 1.2, 0.62, -1, 0] }[emo];
  var browIn = E[0], browOut = E[1], open = E[2] * (old > 0.6 ? 0.9 : 1), smile = E[3], mouthOpen = E[4];

  /* --- черты лица --- */
  var feat = [];
  var eyeU = 0.29 + (G.eyeSet - 0.5) * 0.1;
  var ew = 12 * (1 + c * 0.12) * (fem ? 1.05 : 1), eh = ew * 0.37;
  var ET = { almond: [1, 0, 0], round: [1.3, 0, 0], hooded: [0.85, 0, 1], narrow: [0.7, 0, 0], down: [1, -2.2, 0], up: [1, 2.2, 0] }[G.eyes];
  eh *= ET[0];
  var gaze = emo === 'grief' || emo === 'sorrow' ? [0.12, 0.35] : emo === 'cunning' ? [0.32, 0] : [0.2, 0];
  function eye(u, near) {
    var ex = X(u * (near ? -1 : 1)), ey = eyeY;
    var fw = Math.cos(u * (near ? -1 : 1) * Math.PI / 2 + yaw);
    var w = ew * fw, h = eh * open, dir = near ? 1 : -1;
    var inner = [ex + dir * w / 2, ey + 0.8], outer = [ex - dir * w / 2, ey - ET[1] * 0.7];
    var up = [ex + dir * w * 0.1, ey - h * 1.38], lo = [ex - dir * w * 0.02, ey + eh * 0.95];
    var shape = 'M' + P(inner) + 'Q' + P(up) + ' ' + P(outer) + 'Q' + P(lo) + ' ' + P(inner) + 'Z';
    var id = uid + (near ? 'e' : 'q');
    defs.push('<clipPath id="' + id + '"><path d="' + shape + '"/></clipPath>');
    var ir = eh * 0.9 * (1 + c * 0.1), ix = ex + w * gaze[0] * 0.6, iy = ey - h * 0.02 + gaze[1] * 2;
    var s = '';
    // глазная впадина — зеленоватая отмывка под бровью
    s += '<ellipse cx="' + n(ex + dir * 0.5) + '" cy="' + n(ey - 2.2) + '" rx="' + n(w * 0.72) + '" ry="' + n(eh * 1.9) + '" fill="' + T(skinSh) + '" opacity=".55"/>';
    s += fill(shape, '#f3ead6');
    s += '<g clip-path="url(#' + id + ')"><circle cx="' + n(ix) + '" cy="' + n(iy) + '" r="' + n(ir) + '" fill="' + T(eyeC) + '"/><circle cx="' + n(ix) + '" cy="' + n(iy) + '" r="' + n(ir * 0.5) + '" fill="' + T(INK) + '"/>' +
      fill('M' + P([inner[0], inner[1] - 6]) + 'L' + P([outer[0], outer[1] - 6]) + 'L' + P([outer[0], ey - h * 0.55]) + 'Q' + P([ex, ey - h * 1.2]) + ' ' + P([inner[0], ey - h * 0.5]) + 'Z', INK, ' opacity=".28"') + '</g>';
    s += '<circle cx="' + n(ix - dir * ir * 0.35) + '" cy="' + n(iy - ir * 0.4) + '" r="' + n(ir * 0.26) + '" fill="' + T(LEAD) + '"/>';
    // верхнее веко — главный штрих лица
    s += pen([[inner[0] + dir * 0.4, inner[1] + 0.3], [lerp(inner[0], up[0], 0.6), up[1] + h * 0.45], [lerp(up[0], outer[0], 0.5), up[1] + h * 0.55], [outer[0] - dir * 1.4, outer[1] + 0.8]], 1.7 + (fem ? 0.2 : 0), 0.25, 0.3);
    s += pen([[inner[0] - dir * 1, inner[1] + 0.8], [lo[0], ey + eh * 0.98], [outer[0] + dir * 0.6, outer[1] + 0.6]], 0.75, 0.4, 0.4, INK2);
    var crs = ET[2] ? 0.55 : 1.2; // складка века
    s += pen([[inner[0] - dir * 1.5, inner[1] - h * 0.8], [up[0], up[1] - eh * crs], [outer[0] + dir * 0.8, outer[1] - h * 0.55]], 0.8, 0.4, 0.4, INK2);
    if (old > 0.2 || emo === 'pain') s += pen([[inner[0] - dir * 0.5, ey + eh * 1.5], [ex, ey + eh * 2.6], [outer[0] + dir * 1, ey + eh * 1.6]], 0.6, 0.4, 0.4, INK2);
    if (old > 0.35 && lod >= 1) s += line('M' + P([outer[0] - dir * 1.5, ey - 1]) + 'l' + n(-dir * 3) + ' -1.5M' + P([outer[0] - dir * 1.5, ey + 1]) + 'l' + n(-dir * 3.2) + ' .6M' + P([outer[0] - dir * 1.2, ey + 2.6]) + 'l' + n(-dir * 2.6) + ' 2', INK2, 0.45);
    return { s: s, inner: inner, outer: outer, ex: ex, w: w };
  }
  var eN = eye(eyeU, true), eF = eye(eyeU, false);
  var BT = { straight: [0.8, 2.3, 0.5], arched: [3, 2.2, 0.55], angled: [2.4, 2.3, 0.72], bushy: [1.4, 3.9, 0.5], thin: [2, 1.2, 0.55], low: [1, 2.8, 0.5] }[G.brows];
  var bth = BT[1] * (fem ? 0.62 : 1) * (1 - c * 0.3), barch = BT[0];
  function brow(e, near) {
    var dir = near ? 1 : -1;
    var by = browY + (G.brows === 'low' ? 1.5 : 0) + (fem ? -1 : 0);
    var cun = emo === 'cunning' && !near;
    var inB = [e.inner[0] + dir * 1.5, by + 1 + browIn * (cun ? -1.5 : 1)];
    var outB = [e.outer[0] - dir * (near ? 2.5 : 1), by + 1.5 + browOut * (cun ? -2 : 1)];
    var pk = [lerp(inB[0], outB[0], BT[2]), Math.min(inB[1], outB[1]) - barch];
    return fill(stroke([inB, pk, outB], bth * 1.5, 0.15, 0.6, 3), browC);
  }
  // нос: линия спинки от дальней брови к кончику, ноздря ближней стороны
  var NT = { straight: [0, 0, 0, 0], aquiline: [3, 1.8, 0.3, 0], snub: [-0.8, -3, -1.4, 0.5], broad: [0, 0, 0, 3.8], long: [0.6, 4.2, 0.8, 0], roman: [2, 1.4, 0.4, 1.2], button: [-0.6, -2.4, -0.8, -0.8], crooked: [1.4, 0.6, 0, 0.4] }[G.nose];
  var nsz = (0.84 + G.noseSize * 0.38) * (1 - c * 0.35) * (fem ? 0.92 : 1) * (1 + old * 0.06);
  var tipY = noseY - 1.5 + NT[1] * nsz, tipX = midX + 3.8 + (NT[2] + 1.5) * nsz * 1.3;
  var noseW = (5.5 + NT[3]) * nsz;
  var nS = [eF.inner[0] - 2.2, browY + 3], nM = [midX + 3.2 + NT[0] * nsz + (G.nose === 'crooked' ? 1 : 0), lerp(eyeY, tipY, 0.5)];
  var noseLine = pen([nS, [nS[0] + 0.6, eyeY], nM, [tipX + 0.6, tipY - 1], [tipX - 0.4, tipY + 2.3], [tipX - 2.6, tipY + 2.8]], 1.25, 0.25, 0.15);
  var alaD = pen([[tipX - 3.4, tipY + 2.8], [tipX - 5.2, tipY + 3.5], [tipX - 3.8 - noseW * 0.8, tipY + 1.6], [tipX - 3.6 - noseW * 0.86, tipY - 1.2], [tipX - 2.6 - noseW * 0.7, tipY - 3.4]], 1.15, 0.15, 0.5);
  var noseSh = 'M' + P(nS) + 'Q' + P(nM) + ' ' + P([tipX + 0.5, tipY - 2]) + 'L' + P([tipX + 4, tipY + 1.5]) + 'Q' + P([nM[0] + 5.5, nM[1]]) + ' ' + P([nS[0] + 4.5, nS[1] + 2]) + 'Z';
  // рот
  var mw = { even: 1, full: 1.04, thin: 0.96, wide: 1.24, small: 0.78, bow: 0.92 }[G.mouth] * (1 - c * 0.12) * (fem ? 0.95 : 1);
  var ul = { even: 1.6, full: 2.5, thin: 0.75, wide: 1.5, small: 1.8, bow: 2.1 }[G.mouth] * (fem ? 1.25 : 1) * (1 - old * 0.35);
  var ll = ul * 1.25;
  var mc = [midX + 2, mouthY];
  var mlx = mc[0] - (mc[0] - mLc[0]) * mw, mrx = mc[0] + (mRc[0] - mc[0]) * mw;
  var cornerY = mouthY - smile * 2.2 + (G.mouth === 'thin' && old > 0.4 ? 0.8 : 0), cyL = cornerY, cyR = cornerY;
  if (emo === 'cunning') { cyL = mouthY + 0.3; cyR = mouthY - 2.4; }
  var midDip = mouthY + (smile > 0 ? smile * 1.2 : smile * 0.4);
  var gap = mouthOpen ? 2.6 : 0, bow = G.mouth === 'bow' ? 1.1 : 0.5;
  var mouthS = '';
  mouthS += fill('M' + P([mlx, cyL]) + 'C' + P([mlx + 3, mouthY - ul]) + ' ' + P([mc[0] - 3, mouthY - ul - 0.3]) + ' ' + P([mc[0], mouthY - ul + bow]) +
    'C' + P([mc[0] + 2.5, mouthY - ul - 0.3]) + ' ' + P([mrx - 2.5, mouthY - ul]) + ' ' + P([mrx, cyR]) + 'Q' + P([mc[0], midDip]) + ' ' + P([mlx, cyL]) + 'Z', mix(lipC, INK, 0.12));
  mouthS += fill('M' + P([mlx + 1, cyL + 0.3 + gap]) + 'Q' + P([mc[0], mouthY + ll * 2.1 + gap]) + ' ' + P([mrx - 1, cyR + 0.3 + gap]) + 'Q' + P([mc[0], midDip + 0.6 + gap]) + ' ' + P([mlx + 1, cyL + 0.3 + gap]) + 'Z', lipC);
  if (gap) mouthS += fill('M' + P([mlx + 1, cyL + 0.3]) + 'Q' + P([mc[0], midDip]) + ' ' + P([mrx - 1, cyR + 0.3]) + 'L' + P([mrx - 1.5, cyR + gap]) + 'Q' + P([mc[0], midDip + gap + 0.8]) + ' ' + P([mlx + 1.5, cyL + gap]) + 'Z', '#3a1c14') +
    line('M' + P([mlx + 3, midDip + 0.2]) + 'Q' + P([mc[0], midDip + 1.3]) + ' ' + P([mrx - 3, midDip + 0.1]), '#efe6d2', 0.9);
  mouthS += pen([[mlx - 0.8, cyL - 0.2], [lerp(mlx, mc[0], 0.5), lerp(cyL, midDip, 0.75)], [mc[0], midDip + 0.2], [lerp(mc[0], mrx, 0.5), lerp(midDip, cyR, 0.4)], [mrx + 0.4, cyR - 0.2]], 1.3, 0.3, 0.3);
  mouthS += fill('M' + P([mc[0] - 3.5, mouthY + ll * 2.1 + gap + 1.6]) + 'Q' + P([mc[0], mouthY + ll * 2.1 + gap + 3.6]) + ' ' + P([mc[0] + 3.5, mouthY + ll * 2.1 + gap + 1.4]) + 'Q' + P([mc[0], mouthY + ll * 2.1 + gap + 2.4]) + ' ' + P([mc[0] - 3.5, mouthY + ll * 2.1 + gap + 1.6]) + 'Z', skinSh2, ' opacity=".6"');
  if (lod >= 1) mouthS += line('M' + P([mc[0] - 1.5, mouthY + ll * 1.2 + gap]) + 'h3', LEAD, 0.8, ' opacity=".7"');
  // ухо (ближнее)
  var ES = [[1, 1], [0.86, 0.9], [1.12, 1.05], [1, 1.2]][G.ears];
  var es = ES[0] * (1 + old * 0.1) * (1 - c * 0.1);
  var ex0 = cx - W * 0.86, eyT = browY + 4, eyB = noseY + 3 * es + (ES[1] - 1) * 4;
  var earD = 'M' + P([ex0, eyT + 1]) + 'C' + P([ex0 - 6 * es * ES[1], eyT - 3]) + ' ' + P([ex0 - 10 * es * ES[1], eyT + 6]) + ' ' + P([ex0 - 8.4 * es * ES[1], lerp(eyT, eyB, 0.55)]) +
    'C' + P([ex0 - 7.5 * es, eyB - 4]) + ' ' + P([ex0 - 6 * es, eyB + 2]) + ' ' + P([ex0 - 1.5, eyB]) + 'Z';
  var earIn = 'M' + P([ex0 - 2, eyT + 3]) + 'C' + P([ex0 - 7 * es, eyT + 2]) + ' ' + P([ex0 - 7 * es, lerp(eyT, eyB, 0.6)]) + ' ' + P([ex0 - 3.5, lerp(eyT, eyB, 0.62)]) + 'M' + P([ex0 - 3.2, lerp(eyT, eyB, 0.4)]) + 'q-2 2 0 5';

  /* --- сборка головы --- */
  if (backHair) {
    var bl = '', bll = '';
    if (long && lod >= 1) { // длинные пряди, падающие на плечи
      var Lb2 = nb + long - 10;
      for (var i7 = 0; i7 < 4; i7++) {
        var xa = cx - W * (1.0 + i7 * 0.06) - v * 0.3 * i7;
        bl += lock([xa + 1, browY + 2 + i7 * 6], [xa - 2 + (i7 % 2) * 3, Lb2 - (i7 % 2) * 6], (i7 % 2 ? 2 : -2), 3);
        if (i7 % 2) bll += lock([xa + 2.5, browY + 8 + i7 * 6], [xa + 1, Lb2 - 14], 1.5, 1.4);
        if (i7 < 2) bl += lock([cx + W * (0.98 + i7 * 0.1), jawY - 6], [cx + W * (0.9 + i7 * 0.12), Lb2 - 10], 1.5, 2.6);
      }
    }
    // задняя масса волос — за плечами (под одеждой), видна у шеи и над плечами
    fig.unshift(fill(backHair, hairC) + (lod >= 1 ? fill(backHair, HATCH, ' opacity=".3"') : '') + (bl ? fill(bl, hairD, ' opacity=".85"') + fill(bll, hairL) : '') + line(backHair, INK, 1.1));
  }
  function braid(x0, y0, x1, y1) { // коса: сужающаяся лента с «ёлочкой» звеньев
    var mx = lerp(x0, x1, 0.5) - 2, my = lerp(y0, y1, 0.5), hb = '';
    for (var t = 0.06; t < 0.95; t += 0.1) {
      var x = lerp(x0, x1, t) - Math.sin(t * Math.PI) * 2, y = lerp(y0, y1, t), w = 3.4 - t * 1.4;
      hb += 'M' + P([x - w, y - 1.5]) + 'L' + P([x, y + 2]) + 'L' + P([x + w, y - 1.5]);
    }
    return fl(stroke([[x0, y0], [mx, my], [x1, y1]], 7.5, 0.02, 0.5, 3), hairC, 0.8) + line(hb, hairD, 0.8) + line('M' + P([x1, y1]) + 'l-1.5 5m1.5-5 1.5 5', INK, 0.8);
  }
  F(fill(neckD, skin));
  // тень под подбородком: отмывка + штриховка
  var chinSh = spline([[neckL - 4, jawY - 4], [chinX - 2, chinY + 7], [neckR + 6, chinY + 4], [neckR + 6, jawY - 20]], false) + 'Z';
  defs.push('<clipPath id="' + uid + 'n"><path d="' + neckD + '"/></clipPath>');
  F('<g clip-path="url(#' + uid + 'n)">' + fill(chinSh, skinSh, ' opacity=".8"') + (lod >= 1 ? fill(chinSh, HATCH, ' opacity=".5"') : '') + fill('M' + P([neckR - 6, jawY]) + 'L' + P([neckR + 4, jawY]) + 'L' + P([neckR + 4, nb + 8]) + 'L' + P([neckR - 3, nb + 8]) + 'Z', skinSh2, ' opacity=".35"') + '</g>');
  F(line(neckD.replace(/Q.*$/, ''), INK, 1.1) + line('M' + P([neckR + 2, nb + 2]) + 'C' + P([neckR + 1, nb - 8]) + ' ' + P([neckR, chinY + 4]) + ' ' + P([neckR - 2, chinY - 8]), INK, 1.1));
  if (!fem && age > 16 && BL < 9 && lod >= 1) F(line('M' + P([midX - 1, chinY + 11]) + 'q1.5 2.5 0 5', INK2, 0.7));
  if (H === 'braids' && fem) F(braid(cx - W * 1.06, jawY - 2, cx - W * 1.16, 190));
  // голова: тон, затем лепка формы внутри контура
  F(fill(headD, skin));
  var hg = '';
  var shD = spline([[cx + W * 0.5, browY - 14], [cx + W * 0.62, eyeY + 6], [midX + 6, noseY + 4], [cx + W * 0.42, mouthY + 4], [chinX + 2, chinY + 2], [cx + W * 1.5, chinY + 4], [cx + W * 1.5, browY - 16]], true);
  hg += fill(shD, skinSh, ' opacity=".6"');
  var shD2 = spline([[cx + W * 0.84, browY - 6], [cx + W * 0.8, eyeY + 10], [cx + W * 0.66, mouthY + 2], [chinX + 4, chinY + 1], [cx + W * 1.5, chinY], [cx + W * 1.5, browY - 8]], true);
  hg += fill(shD2, skinSh2, ' opacity=".35"');
  if (lod >= 2) hg += fill(shD2, HATCH2, ' opacity=".5"');
  // тень под скулой ближней стороны и у виска
  hg += fill(spline([[cx - W * 0.95, noseY - 4], [cx - W * 0.55, noseY + 4], [cx - W * 0.5, mouthY + 6], [cx - jw - 2, jawY + 2], [cx - W * 1.2, noseY]], true), skinSh, ' opacity=".4"');
  hg += fill(spline([[cx - W * 1.1, browY - 16], [cx - W * 0.75, browY - 6], [cx - W * 0.85, eyeY + 4], [cx - W * 1.2, eyeY + 6]], true), skinSh, ' opacity=".35"');
  // румянец — канон миниатюры
  var blush = emo === 'joy' || emo === 'anger' ? 1 : (fem || c > 0.3 ? 0.75 : 0.45) + G.cheek * 0.3;
  hg += '<ellipse cx="' + n(X(-0.42)) + '" cy="' + n(noseY - 2) + '" rx="7.5" ry="6" fill="url(#' + uid + 'r)"' + (blush >= 1 ? '' : ' opacity="' + n(blush) + '"') + '/><ellipse cx="' + n(X(0.62)) + '" cy="' + n(noseY - 3) + '" rx="4" ry="5" fill="url(#' + uid + 'r)" opacity=".6"/>';
  if (tonsureD) hg += fill(tonsureD, skin);
  F('<g clip-path="url(#' + uid + 'h)">' + hg + '</g>');
  // ухо, затем передние волосы
  if (!(H === 'veil' || H === 'loose' || (H === 'long' && fem))) F(fl(earD, mix(skin, skinSh, 0.4), 1) + line(earIn, INK2, 0.7));
  if (frontHair) {
    var fhClip = '';
    if (tonsureD) {
      defs.push('<clipPath id="' + uid + 't"><path d="M0 0H160V200H0Z' + tonsureD + '" clip-rule="evenodd"/></clipPath>');
      fhClip = ' clip-path="url(#' + uid + 't)"';
    }
    defs.push('<clipPath id="' + uid + 'k"><path d="' + frontHair + '"/></clipPath>');
    F('<g' + fhClip + '>' + fill(frontHair, hairC) + '<g clip-path="url(#' + uid + 'k)">' + (lod >= 1 ? fill(frontHair, HATCH, ' opacity=".22"') : '') + (lockD ? fill(lockD, hairD, ' opacity=".85"') : '') + (lockL ? fill(lockL, hairL, ' opacity=".8"') : '') + '</g>' + line(frontHair, INK, 1.15) + '</g>');
    if (tonsureD) F(line(tonsureD.replace(/L.*$/, ''), INK2, 0.7));
  }
  // контур лица пером с нажимом: ближняя щека и челюсть, дальний профиль
  var hp = headPts, sh = hp.length - 16, nearC = [];
  for (var i6 = 13 + sh; i6 >= 9; i6--) nearC.push(hp[i6]);
  F(pen(nearC, 1.55, 0.25, 0.1));
  F(pen([hp[1], hp[2], hp[3], hp[4], hp[5], hp[6], hp[7], hp[8], hp[9]], 1.3, 0.3, 0.15));
  if (H === 'tonsure' || H === 'bald' || H === 'wisps') F(pen([hp[13 + sh], hp[14 + sh], hp[15 + sh], hp[0], hp[1], hp[2]], 1.4, 0.2, 0.2));
  // морщины
  var wr = '';
  if (old > 0 || emo === 'anger' || emo === 'pain') {
    var fl = Math.ceil(old * 3);
    for (var w2 = 0; w2 < fl; w2++) { var fy = browY - 6 - w2 * 3.2; wr += 'M' + P([X(-0.35), fy + 1]) + 'Q' + P([midX, fy - 1.5]) + ' ' + P([X(0.45), fy + 0.6]); }
    if (old > 0.15) wr += 'M' + P([tipX - 3.5 - noseW, tipY - 1]) + 'Q' + P([mlx - 4.5, mouthY - 4]) + ' ' + P([mlx - 2.5 - old * 2, mouthY + 3 + old * 3]);
    if (old > 0.45) wr += 'M' + P([mrx + 1.5, mouthY - 3]) + 'q2 4 1 8M' + P([mlx - 1, mouthY + 4]) + 'q-1 4 0 7';
    if (emo === 'anger' || emo === 'pain') wr += 'M' + P([midX - 1, browY - 3]) + 'v5M' + P([midX + 2, browY - 2.5]) + 'v4';
  }
  if (smile > 0.5 && age > 20) wr += 'M' + P([tipX - 3.5 - noseW, tipY]) + 'Q' + P([mlx - 4, mouthY - 3]) + ' ' + P([mlx - 2, mouthY + 2]);
  if (build === 'thin') wr += 'M' + P([X(-0.55), noseY - 2]) + 'q2 6 1 12';
  feat.push(fill(noseSh, skinSh, ' opacity=".55"'));
  feat.push(eN.s + eF.s + brow(eN, true) + brow(eF, false));
  feat.push(noseLine + alaD + fill('M' + P([tipX - 1.2, tipY + 1.8]) + 'q-1.6-1.2-3 0q1.6 .8 3 0z', INK));
  // белильные блики: лоб, спинка носа, скула, подбородок
  if (lod >= 1) {
    var hiL = mix(skin, LEAD, 0.75);
    feat.push(pen([[X(-0.42), browY - 9], [X(-0.15), browY - 11.5], [X(0.15), browY - 10.5]], 1.8, 0.4, 0.4, hiL));
    feat.push(pen([[midX + 0.6, eyeY - 2], [midX + 1.4, lerp(eyeY, tipY, 0.55)], [tipX - 2.4, tipY - 1.2]], 1.3, 0.3, 0.4, hiL));
    feat.push(pen([[X(-0.62), eyeY + 6], [X(-0.42), eyeY + 4.5], [X(-0.22), eyeY + 5.5]], 1.4, 0.4, 0.4, hiL));
    if (BL < 3) feat.push(pen([[chinX - 3, chinY - 4], [chinX - 0.5, chinY - 5], [chinX + 2, chinY - 4.4]], 1.1, 0.4, 0.4, hiL));
  }
  if (wr) feat.push(line(wr, INK2, 0.6, ' opacity=".85"'));
  if (!BL) feat.push(mouthS); // при бороде рот рисуется поверх неё
  F(feat.join(''));
  if (beardD) {
    defs.push('<clipPath id="' + uid + 'b"><path d="' + beardD + '"/></clipPath>');
    F(fill(beardD, hairC) + '<g clip-path="url(#' + uid + 'b)">' + (lod >= 1 ? fill(beardD, HATCH, ' opacity=".22"') : '') + (bLocks ? fill(bLocks, hairD, ' opacity=".85"') : '') + (bLocksL ? fill(bLocksL, hairL, ' opacity=".8"') : '') + '</g>' + line(beardD, INK, 1.05));
    F(mouthS);
  }
  if (mousD) F(fill(mousD, mix(hairC, INK, 0.12)) + (lod >= 1 ? fill(lock([midX, noseY + 4], [mLc[0] - 2, mouthY + droop - 1], -1, 1.6) + lock([midX + 3, noseY + 4], [mRc[0] + 1, mouthY + droop * 0.7], 1, 1.4), hairD) : '') + line(mousD, INK, 0.9));

  /* --- покрывало (женщины, монахини) --- */
  if (H === 'veil') {
    var vc = p.veil, vd = mix(vc, INK, 0.35);
    var vb = spline([[cx + W * 1.1, browY - 8], [cx + W * 0.98, top + 4], [cx + W * 0.3, top - 6], [cx - W * 0.55, top - 5], [cx - W * 1.22, top + 14], [cx - W * 1.44, browY + 10], [cx - W * 1.5, jawY + 16], [cx - W * 1.66, nb + 20],
      [cx - W * 0.8, nb + 18], [cx - W * 0.66, jawY + 6], [cx - W * 0.83, noseY], [cx - W * 0.76, browY - 2], [cx - W * 0.2, browY - 13], [midX + 2, browY - 14], [cx + W * 0.74, browY - 11]], true);
    defs.push('<clipPath id="' + uid + 'v"><path d="' + vb + '"/></clipPath>');
    F(fill(vb, vc) + '<g clip-path="url(#' + uid + 'v)">' + fill(spline([[cx - W * 0.4, top - 8], [cx - W * 1.0, browY], [cx - W * 1.2, nb + 22], [cx - W * 2, nb + 22], [cx - W * 2, top - 8]], true), INK, ' opacity=".14"') + (lod >= 1 ? fill('M' + P([cx - W * 0.8, top]) + 'L' + P([cx - W * 1.0, nb + 22]) + 'L' + P([cx - W * 2, nb + 22]) + 'L' + P([cx - W * 2, top]) + 'Z', HATCH, ' opacity=".35"') : '') + '</g>');
    F(folds([[[cx - W * 0.55, top + 2], [cx - W * 1.15, browY + 8], [cx - W * 1.25, nb + 12]], [[cx - W * 0.1, top - 1], [cx - W * 0.95, browY + 2], [cx - W * 1.02, jawY + 14]], [[cx + W * 0.45, top], [cx + W * 0.95, top + 8], [cx + W * 1.02, browY - 5]]], vc));
    if (p.rank === 'nun' || p.rank === 'abbess') { // белый плат под чёрным покрывалом вокруг лица
      var wb = spline([[cx + W * 0.76, browY - 10], [midX + 2, browY - 13], [cx - W * 0.2, browY - 12], [cx - W * 0.74, browY - 1], [cx - W * 0.8, noseY], [cx - W * 0.7, jawY + 2]], false); // без подбородочной повязки — она позднее (XII–XIII вв.)
      F(line(wb, INK, 4.2) + line(wb, PIG.lead, 3));
    }
    F(line(vb, INK, 1.2));
  }
  /* --- головные уборы --- */
  var hb = H === 'veil' ? 2 : 0;
  var bandPts = [[cx + W * 1.04 + v * 0.4, browY - 9 - hb], [cx + W * 0.7, browY - 17 - hb], [midX, browY - 19.5 - hb], [cx - W * 0.4, browY - 18 - hb], [cx - W * 0.9 - v * 0.5, browY - 13 - hb], [cx - W * 1.15 - v, browY - 6 - hb]];
  var bandD = spline(bandPts, false);
  var hw = p.headwear;
  function along(k) { var t = k * 5, sg = Math.min(Math.floor(t), 4), ff = t - sg; return [lerp(bandPts[sg][0], bandPts[sg + 1][0], ff), lerp(bandPts[sg][1], bandPts[sg + 1][1], ff)]; }
  if (hw === 'diadem' || hw === 'circlet' || hw === 'fillet' || hw === 'crown') {
    var bwid = hw === 'fillet' ? 2.2 : hw === 'crown' ? 5.5 : 4.2;
    var bcol = hw === 'fillet' ? (p.rank === 'princess' ? PIG.gold : PIG.vermil) : PIG.gold;
    if (hw === 'diadem') { // ленты диадемы на затылке — как на бюстах монет IX в.
      var rib = 'M' + P(bandPts[5]) + 'q-7 8-6 19M' + P([bandPts[5][0] + 1, bandPts[5][1] + 1]) + 'q-1 11 4 17';
      F(line(rib, INK, 3) + line(rib, PIG.gold, 1.6));
    }
    F(line(bandD, INK, bwid + 1.5) + line(bandD, bcol, bwid) + (hw !== 'fillet' && lod >= 1 ? line(bandD, PIG.goldL, bwid * 0.3, ' transform="translate(0 -' + n(bwid * 0.22) + ')"') : ''));
    if (hw === 'diadem' && lod >= 1) F(line(bandD, INK, 3.1, ' stroke-dasharray="0 5.6"') + line(bandD, LEAD, 2.3, ' stroke-dasharray="0 5.6"')); // жемчужный ряд
    if (hw === 'crown') { // каролингский венец с каменьями (без лилий — поздние)
      var cj = '';
      for (var i5 = 0; i5 < 4; i5++) {
        var q5 = along((i5 + 0.5) / 4.5);
        cj += fill('M' + P([q5[0] - 2.4, q5[1] - 2]) + 'l2.4-5 2.4 5z', PIG.gold, ' stroke="' + T(INK) + '" stroke-width=".5"');
        cj += '<rect x="' + n(q5[0] - 1.6) + '" y="' + n(q5[1] - 1.6) + '" width="3.2" height="3.2" fill="' + T(i5 % 2 ? PIG.gules : PIG.lapis) + '" stroke="' + T(INK) + '" stroke-width=".4"/>';
      }
      F(cj);
    }
    if (hw === 'circlet' && lod >= 1) F(line(bandD, PIG.goldD, 0.9, ' stroke-dasharray="0 4" stroke-linecap="round"'));
  } else if (hw === 'cap') {
    var capD = spline([[cx + W * 1.06 + v * 0.4, browY - 7], [cx + W * 0.85, top + 2], [cx + W * 0.1, top - 13], [cx - W * 0.7, top - 4], [cx - W * 1.13 - v, top + 16], [cx - W * 1.17 - v, browY - 2]], false) + 'Q' + P([midX - 4, browY - 22]) + ' ' + P([cx + W * 1.06 + v * 0.4, browY - 7]) + 'Z';
    var capC = p.cloak === PIG.gules ? PIG.woad : PIG.gules;
    F(fill(capD, capC) + fill(capD, HATCH, ' opacity=".25"') + line(capD, INK, 1.1) + line('M' + P([cx - W * 1.17 - v, browY - 2]) + 'Q' + P([midX - 4, browY - 22]) + ' ' + P([cx + W * 1.06 + v * 0.4, browY - 7]), INK, 4.2) + line('M' + P([cx - W * 1.17 - v, browY - 2]) + 'Q' + P([midX - 4, browY - 22]) + ' ' + P([cx + W * 1.06 + v * 0.4, browY - 7]), PIG.silver, 3) +
      folds([[[cx + W * 0.1, top - 11], [cx - W * 0.2, top], [cx - W * 0.5, top + 10]], [[cx + W * 0.1, top - 11], [cx + W * 0.4, top - 2], [cx + W * 0.6, top + 8]]], capC));
  } else if (hw === 'coif') { // льняной чепчик младенца
    var cf = spline([[cx + W * 1.06, browY - 2], [cx + W * 0.95, top + 2], [cx + W * 0.2, top - 6], [cx - W * 0.7, top - 2], [cx - W * 1.2, top + 16], [cx - W * 1.22, eyeY + 6], [cx - W * 1.05, jawY + 6], [cx - W * 0.7, jawY + 4],
      [cx - W * 0.82, noseY - 2], [cx - W * 0.78, browY - 4], [cx - W * 0.2, browY - 12], [midX + 2, browY - 13], [cx + W * 0.78, browY - 9]], true);
    F(fl(cf, PIG.lead, 1.1) + folds([[[cx - W * 0.1, top - 3], [cx - W * 0.9, browY - 4], [cx - W * 1.05, eyeY + 4]], [[cx + W * 0.4, top - 1], [cx + W * 0.9, top + 8], [cx + W * 0.98, browY - 4]]], PIG.lead));
  } else if (hw === 'helmet') { // простой купол с наносником [B]; без рогов и без «очков»
    var hel = spline([[cx + W * 1.08, browY - 6], [cx + W * 0.96, top + 4], [cx + W * 0.1, top - 7], [cx - W * 0.8, top + 2], [cx - W * 1.19, top + 18], [cx - W * 1.21, browY + 6]], false) + 'L' + P([cx - W * 1.0, browY + 6]) + 'Q' + P([midX - 6, browY - 10]) + ' ' + P([cx + W * 1.08, browY - 6]) + 'Z';
    F(fill(hel, '#8c8e88') + fill(hel, HATCH, ' opacity=".35"') + pen([[cx + W * 0.5, top - 3], [cx + W * 0.1, top + 4], [midX - 1, browY - 10]], 2.6, 0.2, 0.2, LEAD) + line(hel, INK, 1.2) +
      line('M' + P([cx - W * 1.21, browY + 3]) + 'Q' + P([midX - 6, browY - 13]) + ' ' + P([cx + W * 1.08, browY - 6]), PIG.bronze, 3) +
      fill('M' + P([midX + 1, browY - 9]) + 'L' + P([midX + 3, noseY - 6]) + 'L' + P([midX + 6, noseY - 7]) + 'L' + P([midX + 4, browY - 9]) + 'Z', '#8c8e88', ' stroke="' + T(INK) + '" stroke-width=".8"'));
  }

  /* --- украшения женщин и духовенства --- */
  if (fem && st !== 'child' && st !== 'infant') {
    var bc = royal || p.rank === 'noblewoman' ? PIG.gold : PIG.bronze;
    var chestB = [midX - 3, nb + 13];
    if (p.grp === 'norse') { // парные «черепаховидные» фибулы и бусы
      F('<ellipse cx="' + n(bx(48)) + '" cy="' + n(shY + 6) + '" rx="6" ry="4.6" fill="' + T(bc) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.9 * SW) + '"/><ellipse cx="' + n(bx(114)) + '" cy="' + n(shY + 5) + '" rx="5" ry="4.2" fill="' + T(bc) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.9 * SW) + '"/>' + line('M' + P([bx(50), shY + 10]) + 'Q' + P([80, shY + 24]) + ' ' + P([bx(112), shY + 9]), PIG.azure, 1.8, ' stroke-dasharray="1.6 1.4"'));
    } else if (p.rank !== 'nun') {
      F('<circle cx="' + n(chestB[0]) + '" cy="' + n(chestB[1]) + '" r="4.8" fill="' + T(bc) + '" stroke="' + T(INK) + '" stroke-width="' + n(0.9 * SW) + '"/><circle cx="' + n(chestB[0]) + '" cy="' + n(chestB[1]) + '" r="1.8" fill="' + T(royal ? PIG.gules : PIG.lapis) + '"/>');
    }
    if (p.rank === 'nun' || p.rank === 'abbess') F(line('M' + P([midX - 3, nb + 14]) + 'v12m-4.5-7.5h9', PIG.gold, 1.8));
  }
  if (p.clergy && !fem && p.rank === 'priest') F(line('M' + P([midX - 2, nb + 30]) + 'v12m-5-7h10', PIG.goldL, 1.6));
  if (emo === 'grief') F(pen([[eN.ex + 1, eyeY + eh + 1], [eN.ex - 0.2, eyeY + eh + 6], [eN.ex + 0.4, eyeY + eh + 12]], 1.4, 0.1, 0.2, '#9cc0d6') + '<circle cx="' + n(eN.ex + 0.5) + '" cy="' + n(eyeY + eh + 13.5) + '" r="1.4" fill="' + T('#9cc0d6') + '"/>');
  if (o.scar) F(pen([[X(-0.6), eyeY + 3], [X(-0.5), eyeY + 10], [X(-0.42), eyeY + 16]], 1.4, 0.2, 0.2, '#8c3b2a') + line('M' + P([X(-0.6) + 1, eyeY + 7]) + 'l3-1.4M' + P([X(-0.5) + 1, eyeY + 12]) + 'l3-1.4', '#8c3b2a', 0.7));

  /* --- рамка ранга: сусальное золото с пунсоном, киноварная филёнка --- */
  fr.push('<path d="' + frameD + innerD + '" fill="url(#' + uid + 'g)" fill-rule="evenodd"/>');
  if (lod >= 1) fr.push(line('M7.5 194V60.5A72.5 54 0 0 1 152.5 60.5V194Z', MET[2], 1.1, ' stroke-dasharray="0 3.1" stroke-linecap="round"'));
  fr.push(line(innerD, metal === 'ink' ? INK2 : PIG.minium, 1.4) + line(innerD, INK, 0.5) + line(frameD, INK, 1.1));
  if (royal && lod >= 1) { // каменья по дуге: гранат и лазурит
    var gm = ['', ''], gh = '';
    [[80, 6.5], [21, 30], [139, 30], [7.5, 120], [152.5, 120]].forEach(function (q, k) {
      gm[k % 2] += 'M' + P([q[0], q[1] - 3.2]) + 'l2.6 3.2-2.6 3.2-2.6-3.2z'; gh += 'M' + P([q[0] - 0.8, q[1] - 1]) + 'h.1';
    });
    fr.push(fill(gm[0], PIG.gules, ' stroke="' + T(INK) + '" stroke-width=".6"') + fill(gm[1], PIG.lapis, ' stroke="' + T(INK) + '" stroke-width=".6"') + line(gh, LEAD, 1.3));
  }
  if (p.clergy) fr.push(line('M80 0v13M74 4.5h12', INK, 4.4) + line('M80 0v13M74 4.5h12', MET[1], 2.6));
  // медальон рода (условный знак, не геральдика — DS-06)
  if (o.house && o.house.color) {
    var hc = o.house.color, hm = o.house.metal || (metal === 'silver' ? PIG.lead : PIG.goldL), chg = o.house.charge || 'cross';
    var chD = { cross: 'M80 180v20M70 190h20', saltire: 'M73 183l14 14M87 183l-14 14', pale: 'M80 179v22', bend: 'M72 182l16 16', chevron: 'M71 196l9-10 9 10', fess: 'M69 190h22' }[chg] || '';
    fr.push('<circle cx="80" cy="190" r="11.5" fill="url(#' + uid + 'g)" stroke="' + T(INK) + '" stroke-width="' + n(1 * SW) + '"/>' + (lod >= 1 ? '<circle cx="80" cy="190" r="10.2" fill="none" stroke="' + T(MET[2]) + '" stroke-width=".9" stroke-dasharray="0 2.4" stroke-linecap="round"/>' : '') + '<circle cx="80" cy="190" r="8.4" fill="' + T(hc) + '" stroke="' + T(INK) + '" stroke-width=".7"/>');
    defs.push('<clipPath id="' + uid + 'a"><circle cx="80" cy="190" r="8.4"/></clipPath>');
    fr.push('<g clip-path="url(#' + uid + 'a)">' + line(chD, hm, 3.6) + '</g>');
  }

  var grain = '';

  var flip = o.facing === 'left' ? ' transform="matrix(-1 0 0 1 160 0)"' : '';
  // повторяющиеся длинные контуры (заливка + обрезка + обводка) — один раз в <defs>, дальше <use>
  var body = defs.join('') + '\u0001<g clip-path="url(#' + uid + 'f)">' + bg.join('') + '<g' + flip + ' stroke-linecap="round" stroke-linejoin="round">' + fig.join('') + '</g></g>' + (o.frame === false ? '' : fr.join('')) + grain;
  var seen = {}, re = /<path d="([^"]{60,})"/g, mm, extra = [], ri = 0;
  while ((mm = re.exec(body))) seen[mm[1]] = (seen[mm[1]] || 0) + 1;
  for (var dd in seen) if (seen[dd] > 1) {
    var rid = uid + 'u' + (ri++).toString(36);
    body = body.split('<path d="' + dd + '"').join('<use href="#' + rid + '"');
    extra.push('<path id="' + rid + '" d="' + dd + '"/>');
  }
  // соседние пути с одинаковыми атрибутами — в один элемент (меньше узлов DOM и байт)
  var prev;
  do { prev = body; body = body.replace(/<path d="([^"]*)"((?: (?:fill|stroke|stroke-width|opacity)="[^"]*")+)\/><path d="([^"]*)"\2\/>/g, '<path d="$1$3"$2/>'); } while (body !== prev);
  var cut = body.indexOf('\u0001');
  return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 200"' + (o.width ? ' width="' + o.width + '" height="' + Math.round(o.width * 1.25) + '"' : '') + ' role="img"' + (o.title ? ' aria-label="' + String(o.title).replace(/[<&"]/g, '') + '"' : '') + '>' +
    '<defs>' + extra.join('') + body.slice(0, cut) + '</defs>' + body.slice(cut + 1) + '</svg>';
}

// Описание облика для Книги знаний и отладки (русский текст).
export function describe(dna, o) {
  if (typeof dna === 'string') dna = decodeDNA(dna);
  var G = genes(dna), p = persona(o || {}, G);
  return {
    stage: p.stage, stageRu: STAGE_RU[p.stage], hair: p.hair, beard: p.beard, headwear: p.headwear, tonsure: p.tonsure || null,
    face: G.face, nose: G.nose, eyes: G.eyes, eyeColorRu: EYECOL_RU[G.eyeColor], texture: G.tex, group: p.grp
  };
}

// Удобный вход для игры: персонаж из пакета + год => SVG.
export function portraitOf(ch, dnaMap, o) {
  o = o || {};
  var year = o.year || 867, age = ch.born != null ? year - ch.born : 30;
  var opts = { id: ch.id, culture: ch.culture, sex: ch.sex, age: age, rank: ch.rank, married: ch.married, title: ch.ru };
  for (var k in o) if (k !== 'year') opts[k] = o[k];
  return render(dnaMap[ch.id] || dnaFromId(ch.id, { culture: ch.culture, family: ch.house || ch.dynasty }), opts);
}

var MKPortrait = {
  VERSION: VERSION, GENES: GENES, EMOTIONS: EMOTIONS, EMO_RU: EMO_RU, STAGE_RU: STAGE_RU, RANKS: RANKS,
  hash32: hash32, rng: rng, group: group, dnaFromId: dnaFromId, inheritDNA: inheritDNA, encodeDNA: encodeDNA, decodeDNA: decodeDNA,
  genes: genes, resolveCast: resolveCast, ageStage: ageStage, persona: persona, render: render, describe: describe, portraitOf: portraitOf
};
if (typeof globalThis !== 'undefined') globalThis.MKPortrait = MKPortrait;
export default MKPortrait;
