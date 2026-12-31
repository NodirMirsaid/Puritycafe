// Рендерер «древней карты» (14 §2, §8.5): Canvas2D, слои с кэшем, pan/zoom, LOD, сезоны, туман, анимации.
//
//   import { loadPack } from './pack.js';
//   import { createMapRenderer, attachInput } from './renderer.js';
//   const pack = await loadPack('../../prototype-map/data/wessex/');
//   const map = createMapRenderer(canvas, pack, { season: 'winter' });
//   attachInput(canvas, map);
//
// Слои (снизу вверх): подложка-акварель (WebP, сезон) → линии воды (две фазы «дыхания») → кэш «чернил»
// (размывы королевств, границы, дороги, реки, берег, холмы/деревья/тростник/виньетки по глубине, волны,
// подписи, туман, рамка) → динамика (корабли, дым, птицы, войска со следом, «вписывание» построек).
// Кэш перерисовывается только когда вид «успокоился»; во время жеста кэш сдвигается/масштабируется (телефоны).
// Кэш собирает воркер (paint-worker.js, тот же код — метод bake) и отдаёт готовыми картинками: главный поток только
// кладёт их на экран. Где воркеру холст или шрифты недоступны — тот же buildSteps кусками по кадрам здесь. Тяжёлым кадрам — облегчённый режим (light): без частиц, облаков и «дыхания» воды.

import { buildAtlas, drawArmy, INK, INK_FADED, RUBRIC, SEA_LINE, VELLUM_LIGHT, rng } from './glyphs.js';
import { ensureSeason } from './pack.js';
import { paintSeason } from './paint.js';

export const REALM_COLORS = {
  // цвета держав не спорят с цветами отношений (своё — синяя кромка, союз — зелёная, враг — алая)
  'kgd.wessex': '#E8AE2C',      // золото
  'kgd.mercia': '#8E5BC4',      // фиолет (морель)
  'kgd.northumbria': '#CC5C84', // розовая краппа
  'kgd.east_anglia': '#1F9AAE', // бирюза
  wales: '#2F9A5C',             // ярь-медянка
  cornwall_vassal: '#D8792A',   // сурик
};
const FONT_SC = '"Alegreya SC", "Palatino Linotype", Georgia, serif';
const FONT_NUM = '"Noto Sans", "PT Sans", system-ui, sans-serif';
const FONT_IT = '"Alegreya", "Palatino Linotype", Georgia, serif';
const RIVER = { // [русло, вода, струя]
  spring: ['rgba(8,56,70,0.6)', '#3FB4BE', '#C6F4EA'], summer: ['rgba(8,50,66,0.62)', '#38AAB8', '#D2F2E4'],
  autumn: ['rgba(10,44,58,0.62)', '#3E9FAA', '#F2DEB4'], winter: ['rgba(24,66,112,0.55)', '#5FAFD0', '#F2FAFF'],
};
const LABEL_LIGHT = '#FFF3D6';
const LABEL_HALO = 'rgba(20,12,8,0.78)';
const GOLD = '#E9C46A';
const FOREST_INK = '#4A5A2E';
const TABLE = '#120F0C';
const DEEP = '#04202E'; // пучина за краем листа

let fontsPromise = null;
// Шрифты дизайн-системы (OFL): Alegreya SC — имена мест и держав, Alegreya Italic — реки, леса, моря.
export function loadMapFonts(base = new URL('../../design-system/fonts/', import.meta.url)) {
  if (fontsPromise) return fontsPromise;
  if (typeof FontFace === 'undefined') return (fontsPromise = Promise.resolve());
  const faces = [
    ['Alegreya SC', 'AlegreyaSC-Regular.woff2', { weight: '400' }],
    ['Alegreya SC', 'AlegreyaSC-Medium.woff2', { weight: '500' }],
    ['Alegreya SC', 'AlegreyaSC-Bold.woff2', { weight: '700' }],
    ['Alegreya', 'Alegreya-Variable.woff2', { weight: '400 900' }],
    ['Alegreya', 'Alegreya-Italic-Variable.woff2', { weight: '400 900', style: 'italic' }],
  ];
  fontsPromise = Promise.all(faces.map(([fam, file, d]) => new FontFace(fam, `url(${new URL(file, base)})`, d).load()
    .then((f) => { (typeof document !== 'undefined' ? document : self).fonts.add(f); }).catch(() => {})));
  return fontsPromise;
}

const clamp = (x, a, b) => (x < a ? a : x > b ? b : x);
const ZOOM_MAX = 40;
let ZOOM_MIN = 0.9; // play/fix K-02: на узком экране можно отдалить до всего листа (Ирландия целиком)

function makeCanvas(w, h) {
  if (typeof document === 'undefined') return new OffscreenCanvas(Math.max(1, w | 0), Math.max(1, h | 0)); // в воркере
  const c = document.createElement('canvas'); c.width = Math.max(1, w | 0); c.height = Math.max(1, h | 0); return c;
}

// Детерминированная «бумага»: тайл зерна и волокон, накладывается умножением в экранных пикселях,
// чтобы при сильном приближении подложка не выглядела мыльной.
function paperTile(size = 256) {
  const c = makeCanvas(size, size), g = c.getContext('2d');
  const im = g.createImageData(size, size), d = im.data, r = rng(1867);
  for (let i = 0; i < size * size; i++) {
    const n = 236 + (r() - 0.5) * 34;
    d[i * 4] = n; d[i * 4 + 1] = n - 4; d[i * 4 + 2] = n - 14; d[i * 4 + 3] = 255;
  }
  g.putImageData(im, 0, 0);
  g.globalAlpha = 0.18; g.strokeStyle = '#8A6E4C'; g.lineWidth = 0.6;
  for (let i = 0; i < 40; i++) {
    const x = r() * size, y = r() * size, a = (r() - 0.5) * 0.5, l = 10 + r() * 40;
    g.beginPath(); g.moveTo(x, y); g.quadraticCurveTo(x + l * 0.5, y + a * 8 + (r() - 0.5) * 4, x + l, y + a * l * 0.3); g.stroke();
  }
  return c;
}

export function createMapRenderer(canvas, pack, opts = {}) {
  const ctx = canvas.getContext('2d', { alpha: false });
  const reduced = opts.reducedMotion ?? (typeof matchMedia !== 'undefined' && matchMedia('(prefers-reduced-motion: reduce)').matches);
  const S = {
    cx: pack.W / 2, cy: pack.H / 2, ppk: 2,
    season: opts.season || 'summer',
    fog: null, owners: null, selected: null, armies: [], ink: new Map(), siteOverride: new Map(),
    showFrame: opts.frame !== false, labelsOn: opts.labels !== false, strictHistory: !!opts.strictHistory,
    dpr: Math.min(opts.maxDpr || 2, (typeof devicePixelRatio !== 'undefined' ? devicePixelRatio : 1) || 1),
    paint: opts.paint || null, // живописная подложка (paint.js); нет — прежняя акварель из пакета
    capital: null,             // столица игрока [u, v]: золотое сияние
    light: !!opts.light, autoLight: opts.light == null, // облегчённый режим; сам включается, если кадры тяжёлые
    born: performance.now(), viewT: -1e9, want: true, gesture: false,
  };
  const atlas = opts.atlas || buildAtlas(opts.atlasScale || 3, 2048);
  const paper = paperTile();
  const caches = { front: null, back: null, job: null, thumb: null, fade: null, fadeT0: 0, get view() { return this.front && this.front.V; }, set dirty(v) { S.want = v; } };
  const perf = { longest: 0, builds: 0, buildMs: 0, frames: [] };
  const sitesById = new Map(pack.sites.map((s) => [s.id, s]));
  const countyById = new Map(pack.counties.map((c) => [c.id, c]));
  const lanes = new Map(pack.routes.filter((r) => r.kind === 'sea_lane').map((r) => [r.id, laneOf(r.pts)]));
  const listeners = new Set();
  let raf = 0, alive = !opts.bakeOnly; // bakeOnly — рендерер в воркере: только собирает кэш, кадров не гонит

  // ---------------------------------------------------------------- вид и преобразования

  let box = null;
  const measure = () => { box = null; };
  if (typeof ResizeObserver !== 'undefined') new ResizeObserver(() => { box = null; kick(); }).observe(canvas);
  function size() {
    if (!box || typeof ResizeObserver === 'undefined') {
      const w = canvas.clientWidth || canvas.width / S.dpr, h = canvas.clientHeight || canvas.height / S.dpr;
      box = { w, h, W: Math.round(w * S.dpr), H: Math.round(h * S.dpr) };
    }
    if (canvas.width !== box.W || canvas.height !== box.H) { canvas.width = box.W; canvas.height = box.H; S.want = true; }
    return box;
  }
  function zlevel(ppk = S.ppk) {
    const t = pack.manifest.lod_px_per_km;
    let z = 0; for (let i = 1; i < t.length; i++) if (ppk >= t[i]) z = i; return z;
  }
  function fitAll(margin = 0.02) {
    const { w, h } = size();
    S.ppk = Math.min(w / (pack.W * (1 + margin)), h / (pack.H * (1 + margin)));
    S.cx = pack.W / 2; S.cy = pack.H / 2; changed();
  }
  function setView(v) {
    if (v.cx != null) S.cx = v.cx; if (v.cy != null) S.cy = v.cy;
    if (v.ppk != null) S.ppk = clamp(v.ppk, ZOOM_MIN, ZOOM_MAX);
    if (v.lonlat) { /* зарезервировано: пересчёт lon/lat → км делает пекарь (manifest.frame) */ }
    clampView(); changed();
  }
  function clampView() {
    S.cx = clamp(S.cx, 0, pack.W); S.cy = clamp(S.cy, 0, pack.H);
  }
  function panBy(dx, dy) { S.cx -= dx / S.ppk; S.cy -= dy / S.ppk; clampView(); changed(true); }
  function zoomAt(f, x, y) {
    const { w, h } = size();
    ZOOM_MIN = Math.min(0.9, Math.min(w / pack.W, h / pack.H) * 0.98);
    const u = S.cx + (x - w / 2) / S.ppk, v = S.cy + (y - h / 2) / S.ppk;
    S.ppk = clamp(S.ppk * f, ZOOM_MIN, ZOOM_MAX);
    S.cx = u - (x - w / 2) / S.ppk; S.cy = v - (y - h / 2) / S.ppk; clampView(); changed(true);
  }
  function screenToWorld(x, y) { const { w, h } = size(); return [S.cx + (x - w / 2) / S.ppk, S.cy + (y - h / 2) / S.ppk]; }
  function worldToScreen(u, v) { const { w, h } = size(); return [(u - S.cx) * S.ppk + w / 2, (v - S.cy) * S.ppk + h / 2]; }

  function changed(gesture = false) {
    S.viewT = performance.now(); S.gesture = gesture; S.want = true;
    for (const f of listeners) f({ cx: S.cx, cy: S.cy, ppk: S.ppk, z: zlevel() });
    kick();
  }

  // ---------------------------------------------------------------- построение кэшей

  // Вид кэша: шире экрана на поле с каждой стороны, чтобы жест «тянуть» не открывал пустоту.
  function makeView(W, H) {
    const mx = Math.round(W * 0.28), my = Math.round(H * 0.18), cw = W + 2 * mx, ch = H + 2 * my, k = S.ppk * S.dpr;
    const cx = S.cx, cy = S.cy;
    return { cx, cy, ppk: S.ppk, k, W: cw, H: ch, M: mx, mx, my, dpr: S.dpr,
      x: (u) => (u - cx) * k + cw / 2, y: (v) => (v - cy) * k + ch / 2,
      u0: S.cx - cw / 2 / k, v0: S.cy - ch / 2 / k, u1: S.cx + cw / 2 / k, v1: S.cy + ch / 2 / k,
      z: zlevel(), season: S.season };
  }
  const inView = (V, bb, pad = 0) => !(bb[2] < V.u0 - pad || bb[0] > V.u1 + pad || bb[3] < V.v0 - pad || bb[1] > V.v1 + pad);

  // Набор холстов кэша: flat — всё неподвижное вместе, wa/wb — две фазы прибоя (вдвое мельче: линии мягкие).
  function sheet(B, V) {
    B = B || {};
    if (!B.flat || B.flat.width !== V.W || B.flat.height !== V.H) { B.flat = makeCanvas(V.W, V.H); B.wa = makeCanvas(V.W / 2, V.H / 2); B.wb = makeCanvas(V.W / 2, V.H / 2); }
    B.V = V; return B;
  }
  const LAST = {}; // что уже знает воркер: тяжёлые таблицы шлём только при перемене
  function bakeState(W, H) {
    const st = { W, H, cx: S.cx, cy: S.cy, ppk: S.ppk, dpr: S.dpr, season: S.season, selected: S.selected, labelsOn: S.labelsOn, showFrame: S.showFrame, strictHistory: S.strictHistory };
    if (LAST.owners !== S.owners) { LAST.owners = S.owners; st.owners = S.owners; st.colors = { ...REALM_COLORS }; }
    if (LAST.fog !== S.fog) { LAST.fog = S.fog; st.fog = S.fog; }
    if (LAST.sites !== S.sitesRev) { LAST.sites = S.sitesRev; st.sites = [...S.siteOverride]; }
    if (LAST.crowd !== S.crowd) { LAST.crowd = S.crowd; st.crowd = S.crowd; }
    // места, что «вписываются пером» прямо сейчас, воркер пока не рисует
    st.ink = [...S.ink.keys()];
    return st;
  }
  function remoteJob(W, H, V) {
    const job = caches.job = { V, remote: true }, t0 = performance.now(), L = [...S.paint.layers.values()][0];
    if (L) thumbOf(L);
    S.paint.bake(bakeState(W, H)).then((B) => {
      if (caches.job !== job || !alive) { for (const k in B) B[k].close && B[k].close(); return; }
      job.B = { ...B, V }; job.ms = performance.now() - t0; kick();
    }).catch((e) => { // воркер отказал — собираем сами
      console.warn('map: кэш собирает главный поток', e && e.message);
      S.paint.bake = null; caches.job = null;
      S.paint.takeLayers().then(() => { S.want = true; kick(); });
      S.want = false;
    });
  }
  function startJob() {
    const { W, H } = size(), V = makeView(W, H);
    S.want = false;
    if (S.paint && S.paint.bake) return remoteJob(W, H, V);
    if (caches.back && caches.back.remote) caches.back = null;
    caches.back = sheet(caches.back, V);
    caches.job = { V, it: buildSteps(caches.back, V), ms: 0 };
  }
  // Сделать кусок работы; true — кэш готов и подменён.
  function runJob(budget) {
    const j = caches.job;
    if (j.remote) {
      if (!j.B) return false;
      keepFade(j.V);
      const old = caches.front; caches.front = { ...j.B, remote: true }; caches.job = null; caches.ms = j.ms; perf.builds++; perf.buildMs = j.ms;
      if (old && old.remote) for (const k of ['flat', 'wa', 'wb']) old[k].close();
      return true;
    }
    const t0 = performance.now(); let done = false;
    while (!done) { const a = performance.now(); const st = j.it.next(); done = st.done; const b = performance.now(); if (b - a > perf.longest) perf.longest = b - a; if (b - t0 > budget || (st.value && budget < 1e8)) break; } // тяжёлая заливка — не больше одной за кадр: растр считается уже после скрипта
    j.ms += performance.now() - t0;
    if (!done) return false;
    keepFade(j.V);
    const f = caches.front; caches.front = caches.back; caches.back = f && !f.remote ? f : null; caches.job = null; caches.ms = j.ms; perf.builds++; perf.buildMs = j.ms;
    return true;
  }
  function keepFade(V) { // смена сезона: старый кадр растворится поверх нового
    if (!S._fadeRequested || !caches.front || V.season !== S.season) return;
    const f = caches.fade = makeCanvas(canvas.width, canvas.height); f.getContext('2d').drawImage(canvas, 0, 0); caches.fadeT0 = performance.now(); S._fadeRequested = false;
  }
  function* buildSteps(B, V) {
    const g = B.flat.getContext('2d', { alpha: false });
    yield* drawBase(g, V);
    yield* drawInk(g, V);
    yield* drawWaterlines(B.wa.getContext('2d'), B.wb.getContext('2d'), V);
    // средний прибой впечатан в неподвижный слой: во время жеста его хватает, «дыхание» добавляется только в покое
    g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha = 0.5; g.drawImage(B.wa, 0, 0, V.W, V.H); yield 1; g.drawImage(B.wb, 0, 0, V.W, V.H); g.globalAlpha = 1; yield 1;
  }
  function rebuild() { startJob(); while (!caches.job.remote && !runJob(1e9)); }

  // Вся страна маленькой картинкой: подкладывается, когда жест уводит вид за край кэша (не бывает чёрной пустоты).
  function thumbOf(L) {
    if (caches.thumb && caches.thumb.L === L) return caches.thumb.c;
    const w = 700, h = Math.round(700 * pack.H / pack.W), c = makeCanvas(w, h), g = c.getContext('2d');
    g.drawImage(L.seaS || L.sea, 0, 0, w, h); g.save(); g.scale(w / pack.W, w / pack.W); g.clip(S.paint.landPath, 'nonzero'); g.drawImage(L.landS || L.land, 0, 0, pack.W, pack.H); g.restore();
    caches.thumb = { L, c }; return c;
  }

  function* drawBase(g, V) {
    g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha = 1; g.globalCompositeOperation = 'source-over';
    g.fillStyle = S.paint ? DEEP : TABLE; g.fillRect(0, 0, V.W, V.H);
    const L = S.paint && (S.paint.layers.get(V.season) || [...S.paint.layers.values()][0]);
    g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
    // только видимый кусок — дешевле на телефоне
    const su0 = clamp(V.u0, 0, pack.W), sv0 = clamp(V.v0, 0, pack.H), su1 = clamp(V.u1, 0, pack.W), sv1 = clamp(V.v1, 0, pack.H);
    const part = (img) => {
      const pxk = img.width / pack.W;
      if (su1 > su0 && sv1 > sv0) g.drawImage(img, su0 * pxk, sv0 * pxk, (su1 - su0) * pxk, (sv1 - sv0) * pxk, V.x(su0), V.y(sv0), (su1 - su0) * V.k, (sv1 - sv0) * V.k);
    };
    if (L) {
      thumbOf(L); yield 1;
      g.save();
      g.beginPath(); g.rect(V.x(0), V.y(0), pack.W * V.k, pack.H * V.k); g.clip();
      part(L.sea); yield 1;
      // настоящий мазок моря с картины: плитка лежит на воде и растёт вместе с картой
      if (S.paint.seaTile) {
        const pat = g.createPattern(S.paint.seaTile, 'repeat'), q = clamp(V.k / 5, 0.42, 1.5), T = S.paint.seaTile.width * q;
        if (pat.setTransform) pat.setTransform(new DOMMatrix([q, 0, 0, q, V.x(0) % T, V.y(0) % T]));
        g.globalAlpha = V.ppk < 1.2 ? 0.34 : 0.46; g.fillStyle = pat; g.fillRect(0, 0, V.W, V.H); g.globalAlpha = 1;
      }
      yield 1;
      const zf = lwf(V) * V.dpr, winter = V.season === 'winter';
      const shore = new Path2D(); for (const r of pack.coast) if (inView(V, r.bb, 6)) trace(shore, r.pts, V, false);
      g.lineJoin = 'round'; g.lineCap = 'round';
      // мелководье светится, у самой кромки — пена
      for (const [wd, c] of [[20, 'rgba(64,196,190,0.10)'], [12, 'rgba(120,226,212,0.16)'], [6.4, 'rgba(206,248,236,0.26)'], [3.2, 'rgba(255,255,250,0.72)']]) { g.strokeStyle = c; g.lineWidth = wd * zf; g.stroke(shore); }
      yield 1;
      // суша: растр подложки, край — вектором берега
      g.save();
      g.setTransform(V.k, 0, 0, V.k, V.W / 2 - V.cx * V.k, V.H / 2 - V.cy * V.k);
      g.clip(S.paint.landPath, 'nonzero');
      g.setTransform(1, 0, 0, 1, 0, 0);
      part(L.land); yield 1;
      // крупный план: ход щетины поверх растянутой подложки держит резкость
      if (S.paint.grain && V.ppk > 1.5) {
        const pat = g.createPattern(S.paint.grain, 'repeat'), q = clamp(V.k / 7, 0.8, 2);
        if (pat.setTransform) pat.setTransform(new DOMMatrix([q, 0, 0, q, V.x(0) % (512 * q), V.y(0) % (512 * q)]));
        g.globalCompositeOperation = winter ? 'overlay' : 'soft-light'; g.globalAlpha = clamp((V.ppk - 1.2) * 0.16, 0.1, winter ? 0.3 : 0.72);
        g.fillStyle = pat; g.fillRect(0, 0, V.W, V.H); g.globalAlpha = 1; g.globalCompositeOperation = 'source-over'; yield 1;
      }
      // свет по кромке суши: песок и тёплый край, под ним тонкая тень — берег приподнят над водой
      g.strokeStyle = winter ? 'rgba(255,244,214,0.5)' : 'rgba(255,226,150,0.42)'; g.lineWidth = 4.4 * zf; g.stroke(shore);
      g.strokeStyle = 'rgba(64,36,14,0.5)'; g.lineWidth = 1.5 * zf; g.stroke(shore);
      g.restore(); g.restore(); yield 1;
      return;
    }
    const img = pack.images[`base_${V.season}`] instanceof Promise || !pack.images[`base_${V.season}`] ? pack.images.low : pack.images[`base_${V.season}`];
    if (img) part(img);
    // зерно холста (умножение), сильнее при приближении
    g.save();
    g.beginPath(); g.rect(V.x(0), V.y(0), pack.W * V.k, pack.H * V.k); g.clip();
    g.globalCompositeOperation = 'multiply'; g.globalAlpha = clamp(0.25 + V.ppk * 0.02, 0.25, 0.6);
    const pat = g.createPattern(paper, 'repeat');
    const ox = ((V.x(0) % 256) + 256) % 256, oy = ((V.y(0) % 256) + 256) % 256;
    pat.setTransform && pat.setTransform(new DOMMatrix([V.dpr, 0, 0, V.dpr, ox, oy]));
    g.fillStyle = pat; g.fillRect(0, 0, V.W, V.H);
    g.restore(); yield;
  }

  // Линии воды (water-lining): тонкие параллели берегу, гаснущие к открытому морю; фазы A/B «дышат» в рантайме.
  function* drawWaterlines(ga, gb, V) {
    for (const g of [ga, gb]) { g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, V.W, V.H); g.setTransform(0.5, 0, 0, 0.5, 0, 0); g.lineJoin = 'round'; g.lineCap = 'round'; }
    const zf = lwf(V), n = pack.waterlines.length;
    for (let i = 0; i < n; i++) {
      const wl = pack.waterlines[i];
      if (V.ppk < 1.6 && i >= 4) return;
      const g = i % 2 ? gb : ga, a = 0.62 * Math.pow(1 - i / (n + 1), 1.8);
      g.strokeStyle = `rgba(228,252,242,${a.toFixed(3)})`; g.lineWidth = Math.max(1, (i === 0 ? 1.9 : i === 1 ? 1.3 : 0.8) * zf * V.dpr);
      let k = 0; g.beginPath();
      for (const l of wl.lines) if (inView(V, l.bb, 2)) { trace(g, l.pts, V, false); if (++k % 400 === 0) { g.stroke(); g.beginPath(); yield; } }
      g.stroke(); yield;
    }
  }

  function lwf(V) { return clamp(0.75 + 0.07 * V.ppk, 0.8, 2.2); }
  function glyphScale(V) { return clamp(0.46 + 0.1 * V.ppk, 0.56, 2.0) * V.dpr; } // обзор мельче: леса и сёла не сливаются в пятна (метка UAT)

  function trace(g, P, V, closed) {
    const k = V.k, ox = V.W / 2 - V.cx * k, oy = V.H / 2 - V.cy * k;
    g.moveTo(P[0] * k + ox, P[1] * k + oy);
    // при отдалении пропускаем вершины, которые ближе ~0.7 px
    const step = Math.max(2, (2 * Math.floor(0.7 / Math.max(k * 0.2, 0.01))) | 0);
    for (let i = step; i < P.length - 2; i += step) g.lineTo(P[i] * k + ox, P[i + 1] * k + oy);
    g.lineTo(P[P.length - 2] * k + ox, P[P.length - 1] * k + oy);
    if (closed) g.closePath();
  }

  // ---------------------------------------------------------------- чернильный слой

  function ownerOf(cid) {
    if (S.owners && S.owners[cid]) return S.owners[cid];
    const c = countyById.get(cid); return c ? c.realm : null;
  }

  // Прямоугольники, которые закроют стяги, их таблички и печати битв (слой игры поверх карты) — в точках холста
  function crowdRects(V) {
    const d = V.dpr, small = V.ppk < 0.6;
    return (S.crowd || []).flatMap(({ u, v, n, seal }) => {
      const x = V.x(u), y = V.y(v), k = Math.min(n, 4), w = (small ? k * 15 + 6 : (k - 1) * 32 + 58) * d;
      const r = n ? [[x - w, y - (small ? 30 : 78) * d, x + w, y + (small ? 6 : k > 1 ? 66 : 28) * d]] : [];
      if (seal && !small) r.push([x - 62 * d, y - (n ? 176 : 74) * d, x + 62 * d, y - (n ? 70 : -30) * d]);
      return r;
    });
  }

  function* drawInk(g, V) {
    const occupied = crowdRects(V), crowd = occupied.slice();
    // всё картографическое — строго внутри листа. Между кусками состояние холста сбрасываем: клип ставит каждый кусок сам
    const inside = (f) => { g.save(); g.beginPath(); g.rect(V.x(0), V.y(0), pack.W * V.k, pack.H * V.k); g.clip(); f(); g.restore(); };
    for (const c of pack.counties) { if (c.bb === undefined) c.bb = bbOf(c.polys); if (!inView(V, c.bb, 4)) continue; inside(() => drawRealmWash(g, V, c)); yield; }
    inside(() => { drawBorders(g, V); }); yield;
    inside(() => { drawFields(g, V); }); yield;
    inside(() => { drawRoutes(g, V); }); yield;
    inside(() => { drawRivers(g, V); }); yield;
    const vis = visibleSites(V), items = glyphItems(V, vis); yield;
    for (let i = 0; i < items.length; i += 350) { inside(() => drawGlyphs(g, V, items, i, Math.min(items.length, i + 350))); yield; }
    yield* drawFog(g, V, inside);
    if (S.labelsOn) { inside(() => drawLabels(g, V, occupied, true, crowd)); yield; inside(() => drawSiteLabels(g, V, vis, occupied, crowd)); yield; inside(() => drawLabels(g, V, occupied, false)); yield; }
    inside(() => drawSelection(g, V)); yield;
    if (S.showFrame) drawOrnaments(g, V);
  }
  function bbOf(polys) {
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (const rings of polys) for (const P of rings) for (let i = 0; i < P.length; i += 2) { if (P[i] < x0) x0 = P[i]; if (P[i] > x1) x1 = P[i]; if (P[i + 1] < y0) y0 = P[i + 1]; if (P[i + 1] > y1) y1 = P[i + 1]; }
    return [x0, y0, x1, y1];
  }

  // Размыв королевств: прозрачная заливка цветом державы и светящаяся лента внутри её границы (14 §2.3 L12).
  function drawRealmWash(g, V, c) {
    const realm = ownerOf(c.id), col = REALM_COLORS[realm]; if (!col) return;
    const band = clamp(3 + V.ppk * 1.7, 5, 24) * V.dpr, winter = V.season === 'winter';
    const x0 = V.x(c.bb[0]), y0 = V.y(c.bb[1]), w = (c.bb[2] - c.bb[0]) * V.k, h = (c.bb[3] - c.bb[1]) * V.k;
    g.save();
    g.beginPath(); for (const rings of c.polys) for (const ring of rings) trace(g, ring, V, true);
    g.clip('evenodd');
    // держава читается по кайме; середину краска только подсвечивает — иначе цвет земли и сезона умирает
    // снег белый и берёт любую краску, поэтому зимой середины почти не касаемся: держава — только в кайме у границы
    g.fillStyle = col; g.globalAlpha = winter ? 0.025 : 0.11; g.fillRect(x0, y0, w, h);
    g.strokeStyle = col; g.lineJoin = 'round'; g.lineCap = 'round';
    for (const e of pack.edges) {
      if (e.a !== c.id && e.b !== c.id) continue;
      if (ownerOf(e.a === c.id ? e.b : e.a) === realm || !inView(V, e.bb, 20)) continue;
      const p = new Path2D(); trace(p, e.pts, V, false);
      for (const [wf, a] of winter ? [[2.1, 0.12], [1, 0.5]] : [[3.6, 0.13], [2.1, 0.2], [1, 0.46]]) { g.globalAlpha = a; g.lineWidth = band * wf; g.stroke(p); }
    }
    g.restore();
  }

  // Граница мягкой кистью: вершины не чаще 5 точек экрана, между ними — кривые (зубцы данных издали не дрожат)
  function traceSoft(g, P, V) {
    const k = V.k, ox = V.W / 2 - V.cx * k, oy = V.H / 2 - V.cy * k, min = 5 * V.dpr, n = P.length;
    let x = P[0] * k + ox, y = P[1] * k + oy; g.moveTo(x, y);
    for (let i = 2; i < n - 2; i += 2) {
      const nx = P[i] * k + ox, ny = P[i + 1] * k + oy; if (Math.hypot(nx - x, ny - y) < min) continue;
      g.quadraticCurveTo(x, y, (x + nx) / 2, (y + ny) / 2); x = nx; y = ny;
    }
    g.quadraticCurveTo(x, y, P[n - 2] * k + ox, P[n - 1] * k + oy);
  }
  function drawBorders(g, V) {
    const zf = lwf(V) * V.dpr;
    g.save(); g.lineCap = 'round'; g.lineJoin = 'round';
    for (const e of pack.edges) {
      if (!inView(V, e.bb, 2)) continue;
      const ra = ownerOf(e.a), rb = ownerOf(e.b);
      g.beginPath(); traceSoft(g, e.pts, V);
      if (String(ra).split('~')[0] === String(rb).split('~')[0] && ra !== rb) {
        // вассал внутри державы: тонкая светлая нить, чтобы не спорить с границей держав
        g.setLineDash([]); g.strokeStyle = 'rgba(40,20,10,0.4)'; g.lineWidth = 2.2 * zf; g.stroke();
        g.setLineDash([3 * zf, 2.4 * zf]); g.strokeStyle = 'rgba(255,238,190,0.9)'; g.lineWidth = 1 * zf; g.stroke();
      } else if (ra !== rb) {
        // граница держав: тёмная подложка и золотая нить стежком — читается на снегу, жнивье и лесе
        g.setLineDash([]); g.strokeStyle = 'rgba(28,14,8,0.72)'; g.lineWidth = 3.2 * zf; g.stroke();
        g.strokeStyle = '#FFDF8E'; g.lineWidth = 1.35 * zf;
        g.setLineDash([7 * zf, 3.2 * zf]); g.stroke();
      } else if (V.ppk >= 2.4) {
        // граница шира: мелкий пунктир; ненадёжная граница (класс C) — реже
        const rel = countyById.get(e.a)?.rel_boundary || 'B';
        g.setLineDash([]); g.strokeStyle = 'rgba(40,24,12,0.26)'; g.lineWidth = 2 * zf; g.stroke();
        g.strokeStyle = 'rgba(255,244,214,0.8)'; g.lineWidth = 0.95 * zf;
        g.setLineDash(rel === 'C' ? [0.6 * zf, 4.6 * zf] : [0.6 * zf, 3 * zf]); g.stroke();
      }
    }
    g.setLineDash([]); g.restore();
  }

  function drawRoutes(g, V) {
    const zf = lwf(V) * V.dpr;
    g.save(); g.lineCap = 'round'; g.lineJoin = 'round';
    for (const r of pack.routes) {
      if (!inView(V, r.bb, 2)) continue;
      if (r.kind === 'roman_road') {
        if (V.ppk < 1.6) continue;
        const ruin = r.cond === 'ruin' || r.rel === 'C';
        g.beginPath(); trace(g, r.pts, V, false);
        if (V.ppk >= 3) {
          // двойная линия: чернильный кант + светлое полотно
          g.setLineDash(ruin ? [6 * zf, 3 * zf] : []);
          g.strokeStyle = 'rgba(52,30,14,0.6)'; g.lineWidth = 2.8 * zf; g.stroke();
          g.strokeStyle = V.season === 'winter' ? '#D9B27A' : '#F1CF8C'; g.lineWidth = 1.5 * zf; g.stroke();
        } else {
          g.setLineDash([4 * zf, 2 * zf]); g.strokeStyle = 'rgba(84,48,20,0.55)'; g.lineWidth = 0.9 * zf; g.stroke();
        }
      } else if (r.kind === 'herepath') {
        if (V.ppk < 2.2) continue;
        g.beginPath(); trace(g, r.pts, V, false);
        g.setLineDash([0.3 * zf, 3.0 * zf]); g.strokeStyle = V.season === 'winter' ? 'rgba(120,76,36,0.8)' : 'rgba(250,220,150,0.9)'; g.lineWidth = 1.5 * zf; g.stroke();
      } else if (r.kind === 'dyke') {
        if (V.ppk < 1.8) continue;
        g.setLineDash(r.cond === 'ruin' ? [5 * zf, 2.5 * zf] : []);
        g.beginPath(); trace(g, r.pts, V, false);
        g.strokeStyle = 'rgba(59,42,28,0.85)'; g.lineWidth = 1.3 * zf; g.stroke();
        g.setLineDash([]);
        ticks(g, r.pts, V, 5 * zf, 3.2 * zf, 0.8 * zf);
      } else if (r.kind === 'sea_lane') {
        if (V.ppk < 1.2) continue;
        g.beginPath(); trace(g, r.pts, V, false);
        g.setLineDash([1.5 * zf, 5 * zf]); g.strokeStyle = 'rgba(190,240,232,0.42)'; g.lineWidth = 1 * zf; g.stroke();
      }
    }
    g.setLineDash([]); g.restore();
  }

  // Штрихи-«зубцы» вдоль вала (ров с одной стороны) — классический знак земляного вала.
  function ticks(g, P, V, every, len, w) {
    g.beginPath();
    let acc = 0;
    for (let i = 2; i < P.length; i += 2) {
      const x0 = V.x(P[i - 2]), y0 = V.y(P[i - 1]), x1 = V.x(P[i]), y1 = V.y(P[i + 1]);
      const L = Math.hypot(x1 - x0, y1 - y0); if (!L) continue;
      let s = every - acc;
      while (s <= L) {
        const t = s / L, x = x0 + (x1 - x0) * t, y = y0 + (y1 - y0) * t;
        const nx = -(y1 - y0) / L, ny = (x1 - x0) / L;
        g.moveTo(x, y); g.lineTo(x + nx * len, y + ny * len);
        s += every;
      }
      acc = (acc + L) % every;
    }
    g.lineWidth = w; g.strokeStyle = 'rgba(59,42,28,0.8)'; g.stroke();
  }

  // Реки сужаются к истоку: ширина — от площади водосбора в вершине (14 §3.6 R1).
  function drawRivers(g, V) {
    const zf = lwf(V) * V.dpr;
    const amin = V.ppk < 1.6 ? 900 : V.ppk < 3 ? 320 : V.ppk < 6 ? 120 : V.ppk < 12 ? 60 : 40;
    const width = (a) => clamp(0.35 + 0.62 * Math.log10(a / 30), 0.35, 3.4) * zf;
    g.save(); g.lineCap = 'round'; g.lineJoin = 'round';
    for (const r of pack.rivers) {
      if (r.amax < amin || !inView(V, r.bb, 3)) continue;
      const P = r.pts, A = r.a, n = A.length;
      // режем на куски с постоянной (квантованной) шириной
      let i0 = 0;
      while (i0 < n - 1) {
        if (A[i0] < amin) { i0++; continue; }
        const w0 = Math.round(width(A[i0]) * 4) / 4;
        let i1 = i0 + 1;
        while (i1 < n - 1 && Math.round(width(A[i1]) * 4) / 4 === w0) i1++;
        g.beginPath(); g.moveTo(V.x(P[i0 * 2]), V.y(P[i0 * 2 + 1]));
        for (let i = i0 + 1; i <= i1; i++) g.lineTo(V.x(P[i * 2]), V.y(P[i * 2 + 1]));
        // река ловит свет: тёмное русло, живая вода и светлая струя поверх
        const [bed, water, gl] = RIVER[V.season] || RIVER.summer;
        g.strokeStyle = bed; g.lineWidth = w0 + 1.8 * V.dpr; g.stroke();
        g.strokeStyle = water; g.lineWidth = Math.max(0.9 * V.dpr, w0); g.stroke();
        if (w0 > 1.5 * V.dpr) { g.strokeStyle = gl; g.globalAlpha = 0.75; g.lineWidth = w0 * 0.3; g.stroke(); g.globalAlpha = 1; }
        i0 = i1;
      }
    }
    g.restore();
  }

  // ---------------------------------------------------------------- глифы (холмы, деревья, тростник, виньетки)

  function frame(key) { return atlas.frames[key]; }
  function blit(g, key, x, y, sc, alpha = 1, sx = 1) {
    const f = atlas.frames[key]; if (!f) return null;
    const k = sc / atlas.scale;
    const w = f.w * k * sx, h = f.h * k;
    const dx = x - f.ax * k * sx, dy = y - f.ay * k;
    if (alpha !== 1) g.globalAlpha = alpha;
    g.drawImage(atlas.canvas, f.x, f.y, f.w, f.h, dx, dy, w, h);
    if (alpha !== 1) g.globalAlpha = 1;
    return [dx, dy, w, h];
  }

  // ---------------------------------------------------------------- [ИГРА] полосы пашни и хутора (L11, L13)
  // Участок виден, если уровень места ≥ его порога; разорённое место — поля «под паром» (бледные), хутора — без крыш.
  const FIELD_WASH = { // три краски сезона: поля лоскутами, как на картине жатвы
    winter: ['rgba(238,242,250,0.8)', 'rgba(196,172,128,0.6)', 'rgba(214,226,244,0.8)'], spring: ['rgba(122,176,62,0.75)', 'rgba(160,118,70,0.7)', 'rgba(170,204,92,0.75)'],
    summer: ['rgba(236,192,78,0.85)', 'rgba(128,160,60,0.75)', 'rgba(214,164,60,0.8)'], autumn: ['rgba(206,142,58,0.8)', 'rgba(138,88,50,0.75)', 'rgba(230,180,88,0.8)'] };
  function drawFields(g, V) {
    if (V.z < 2 || !pack.fields) return;
    const k = V.k, zf = lwf(V) * V.dpr;
    g.save(); g.lineCap = 'butt';
    for (const f of pack.fields) {
      if (f.u < V.u0 - 2 || f.u > V.u1 + 2 || f.v < V.v0 - 2 || f.v > V.v1 + 2) continue;
      const s = sitesById.get(f.site); if (!s) continue;
      const st = siteState(s);
      if (f.lvl > (st.level || 1) || ['abandoned', 'not_yet'].includes(st.state)) continue;
      const fog = fogOf(s.county); if (fog === 'unknown') continue;
      const burnt = st.state === 'burnt';
      const x = V.x(f.u), y = V.y(f.v), a = (f.angle * Math.PI) / 180;
      const L = f.len * k, W = f.wid * k;
      g.save(); g.translate(x, y); g.rotate(a);
      // контур участка «от руки»: слегка неровный четырёхугольник
      const j = (i) => ((f.variant * 7 + i * 13) % 5 - 2) * 0.04 * W;
      g.beginPath();
      g.moveTo(-L / 2 + j(1), -W / 2 + j(2)); g.lineTo(L / 2 + j(3), -W / 2 + j(4));
      g.lineTo(L / 2 + j(5), W / 2 + j(6)); g.lineTo(-L / 2 + j(7), W / 2 + j(8)); g.closePath();
      g.globalAlpha = (fog === 'heard' ? 0.4 : 1) * (burnt ? 0.35 : 1);
      g.fillStyle = burnt ? 'rgba(54,40,34,0.7)' : (FIELD_WASH[V.season] || FIELD_WASH.summer)[(f.variant + (f.strips || 0)) % 3]; g.fill();
      // полосы (гребни пахоты)
      g.strokeStyle = V.season === 'winter' ? 'rgba(96,120,170,0.4)' : 'rgba(84,50,20,0.34)'; g.lineWidth = Math.max(0.5, 0.55 * zf);
      g.beginPath();
      for (let i = 1; i < f.strips; i++) { const t = -W / 2 + (W * i) / f.strips; g.moveTo(-L / 2 + 1, t); g.lineTo(L / 2 - 1, t); }
      g.stroke();
      g.strokeStyle = V.season === 'winter' ? 'rgba(70,90,140,0.45)' : 'rgba(44,52,20,0.5)'; g.lineWidth = Math.max(0.5, 0.8 * zf);
      g.beginPath();
      g.moveTo(-L / 2 + j(1), -W / 2 + j(2)); g.lineTo(L / 2 + j(3), -W / 2 + j(4));
      g.lineTo(L / 2 + j(5), W / 2 + j(6)); g.lineTo(-L / 2 + j(7), W / 2 + j(8)); g.closePath(); g.stroke();
      g.restore();
    }
    // хутора: 2–3 крыши-штриха
    for (const h of pack.hamlets) {
      if (h.u < V.u0 - 1 || h.u > V.u1 + 1 || h.v < V.v0 - 1 || h.v > V.v1 + 1) continue;
      const s = sitesById.get(h.site); if (!s) continue;
      const st = siteState(s);
      if (h.lvl > (st.level || 1) || ['abandoned', 'not_yet'].includes(st.state)) continue;
      const fog = fogOf(s.county); if (fog === 'unknown') continue;
      hut(g, V.x(h.u), V.y(h.v), glyphScale(V) * 1.25, h.variant, st.state === 'burnt', fog === 'heard' ? 0.45 : 1);
    }
    g.restore();
  }
  function hut(g, x, y, sc, variant, burnt, alpha) {
    const n = 2 + (variant % 2);
    g.save(); g.globalAlpha = alpha; g.lineJoin = 'round';
    for (let i = 0; i < n; i++) {
      const dx = (i - (n - 1) / 2) * 5.2 * sc + ((variant + i) % 3 - 1) * 0.6 * sc, dy = (i % 2) * 1.6 * sc;
      const w = 4.2 * sc, h = 2.6 * sc, r = 2.6 * sc;
      const bx = x + dx, by = y + dy;
      g.beginPath(); g.rect(bx - w / 2, by - h, w, h);
      g.fillStyle = '#8A5E3A'; g.fill(); g.strokeStyle = 'rgba(28,17,12,0.8)'; g.lineWidth = 0.6 * S.dpr; g.stroke();
      if (!burnt) {
        g.beginPath(); g.moveTo(bx - w / 2 - 0.6 * sc, by - h); g.lineTo(bx, by - h - r); g.lineTo(bx + w / 2 + 0.6 * sc, by - h); g.closePath();
        g.fillStyle = S.season === 'winter' ? '#EEF3FC' : '#E0AE56'; g.fill(); g.stroke();
        g.beginPath(); g.moveTo(bx, by - h - r); g.lineTo(bx + w / 2 + 0.6 * sc, by - h); g.strokeStyle = 'rgba(59,42,28,0.5)'; g.stroke();
      } else {
        g.beginPath(); g.moveTo(bx - w / 2, by - h); g.lineTo(bx - 0.5 * sc, by - h - r * 0.6); g.moveTo(bx + 0.8 * sc, by - h - r * 0.4); g.lineTo(bx + w / 2, by - h); g.strokeStyle = '#2E241C'; g.stroke();
      }
    }
    g.restore();
  }

  function siteState(s) {
    const o = S.siteOverride.get(s.id);
    return { level: o?.level ?? s.level, state: o?.state ?? s.state, kind: o?.kind ?? s.kind };
  }
  function vignetteKey(s) {
    const st = siteState(s);
    const maxL = ['battle_site', 'council_site', 'holy_site', 'ruin'].includes(st.kind) ? 1 : st.kind === 'camp' ? 2 : st.kind === 'village' || st.kind === 'burh' ? 3 : 4;
    const lvl = clamp(st.level || 1, 1, maxL);
    // состояния пакета → состояния виньетки: declining рисуется как active, ruin — как заброшенное
    let state = st.state === 'ruin' ? 'abandoned' : st.state === 'declining' || !st.state ? 'active' : st.state;
    if (state === 'burnt' && ['battle_site', 'council_site', 'holy_site', 'ruin'].includes(st.kind)) state = 'active';
    return `v.${st.kind}.${lvl}.${state}${S.season === 'winter' ? '.snow' : ''}`;
  }
  const RANK_SCALE = { 1: 1.16, 2: 1.0, 3: 0.84, 4: 0.7 };
  function siteMaxRank(V) { return V.z === 0 ? (V.ppk < 1.6 ? 1 : 2) : V.z === 1 ? 3 : 4; }

  function visibleSites(V) {
    const maxR = siteMaxRank(V);
    const gs = glyphScale(V) * 1.12;
    const out = [];
    for (const s of pack.sites) {
      if (s.merge || s.rank > maxR || siteState(s).state === 'not_yet') continue;
      if (s.u < V.u0 - 5 || s.u > V.u1 + 5 || s.v < V.v0 - 5 || s.v > V.v1 + 5) continue;
      const key = vignetteKey(s), f = frame(key); if (!f) continue;
      // место растёт с обжитостью: выше уровень — крупнее знак
      const sc = gs * (RANK_SCALE[s.rank] || 0.64) * (0.92 + 0.07 * (siteState(s).level || 1));
      const x = V.x(s.u), y = V.y(s.v), k = sc / atlas.scale;
      out.push({ s, key, sc, x, y, rect: [x - f.ax * k, y - f.ay * k, f.w * k, f.h * k], fog: fogOf(s.county) });
    }
    return out;
  }

  function fogOf(cid) { return S.fog ? (S.fog[cid] || 'unknown') : 'known'; }

  // Что рисовать: горы, деревья, тростник, места и угодья — по глубине, дальние раньше
  function glyphItems(V, vis) {
    const z = V.z;
    const items = [];
    // поля виньеток: под ними и рядом холмы/деревья не рисуем
    const holes = vis.map((o) => [o.rect[0] - 2, o.rect[1] + o.rect[3] * 0.25, o.rect[0] + o.rect[2] + 2, o.rect[1] + o.rect[3] + 4]);
    const inHole = (x, y) => { for (const h of holes) if (x > h[0] && x < h[2] && y > h[1] && y < h[3]) return true; return false; };
    const pad = 4;
    for (const h of pack.hills) {
      if (h.lod > z || h.u < V.u0 - pad || h.u > V.u1 + pad || h.v < V.v0 - pad || h.v > V.v1 + pad) continue;
      // play/fix K-02: низины Англии без «гор» — мелкие холмы ниже 120 м, большие ниже 200 м и гряды ниже 150 м не рисуем (Мидлендс — 100–200 м)
      if (h.h != null && ((h.k === 'hill_s' && h.h < 120) || (h.k === 'hill_l' && h.h < 200) || (h.k === 'ridge' && h.h < 150))) continue;
      // живописная подложка сама показывает рельеф: знаки — только высокие холмы и горы
      if (S.paint && (h.k !== 'mount' || (V.ppk < 1.6 && h.s < 0.62))) continue;
      const x = V.x(h.u), y = V.y(h.v);
      if (inHole(x, y)) continue;
      items.push([h.v, 0, h, x, y]);
    }
    // издали лес уже написан мазками подложки; отдельные деревья — с приближением
    if (!S.paint || V.ppk >= 3.4) for (const t of pack.trees) {
      if (t.lod > z || t.u < V.u0 - 2 || t.u > V.u1 + 2 || t.v < V.v0 - 2 || t.v > V.v1 + 2) continue;
      const x = V.x(t.u), y = V.y(t.v);
      if (inHole(x, y)) continue;
      items.push([t.v, 1, t, x, y]);
    }
    if (z >= 1) for (const r of pack.reeds) {
      if (r.lod > z || r.u < V.u0 - 2 || r.u > V.u1 + 2 || r.v < V.v0 - 2 || r.v > V.v1 + 2) continue;
      items.push([r.v, 2, r, V.x(r.u), V.y(r.v)]);
    }
    for (const o of vis) if (!S.ink.has(o.s.id)) items.push([o.s.v + 0.01, 3, o, o.x, o.y]);
    // экономические объекты (14 §2.4.7): с Z2; пастбища — уже с Z1 (это угодье, а не постройка)
    for (const e of pack.eco) {
      if (z < (e.kind === 'pasture' ? 1 : 2) || e.u < V.u0 - 3 || e.u > V.u1 + 3 || e.v < V.v0 - 3 || e.v > V.v1 + 3) continue;
      if (S.strictHistory && e.rel === 'C') continue;
      items.push([e.v, 4, e, V.x(e.u), V.y(e.v)]);
    }
    return items.sort((a, b) => a[0] - b[0]);
  }
  function drawGlyphs(g, V, items, from, to) {
    const gs = glyphScale(V), season = V.season, z = V.z;
    for (let n = from; n < to; n++) {
      const [, type, o, x, y] = items[n];
      if (type === 0) {
        const sc = gs * (0.62 + 0.86 * o.s) * (o.k === 'mount' ? 1.1 : 1);
        const sx = o.k === 'ridge' || o.k === 'moor' ? 1 : clamp(0.9 + (o.w - 1) * 0.35, 0.9, 1.25);
        blit(g, `${o.k}.${o.var}.${season}`, x, y, sc * (V.ppk < 1.6 ? 0.82 : 1), 0.92, sx * (o.k === 'mount' ? 1.3 : 1));
      } else if (type === 1) {
        blit(g, `${o.species}.${o.variant}.${season}`, x, y, gs * 0.8 * o.scale * (z === 0 ? 1.25 : 1), clamp((V.ppk - 2.6) * 0.8, 0.5, 1));
      } else if (type === 2) {
        blit(g, `${o.kind}.${o.variant}.${season}`, x, y, gs * 0.75);
      } else if (type === 4) {
        // класс C — «по позднейшим данным»: выцветшие чернила (14 §3.8)
        const f = fogOf(o.county || (o.site && sitesById.get(o.site)?.county));
        if (f === 'unknown') continue;
        blit(g, `eco.${o.kind}`, x, y, gs * 0.72, (o.rel === 'C' ? 0.5 : 0.95) * (f === 'heard' ? 0.5 : 1));
      } else {
        const a = o.fog === 'unknown' ? 0 : o.fog === 'heard' ? 0.55 : 1;
        if (a <= 0) continue;
        // зимой у жилья теплится свет: золотое пятно на снегу
        if (season === 'winter' && siteState(o.s).state !== 'ruin') { const R = 30 * o.sc; g.globalAlpha = 0.55 * a; g.drawImage(glowSprite('255,168,60'), x - R, y - R * 0.72, R * 2, R * 1.2); g.globalAlpha = 1; }
        blit(g, o.key, x, y, o.sc, a);
      }
    }
  }

  // Мягкое пятно света: спрайт на каждый цвет один раз
  const glows = new Map();
  function glowSprite(rgb) {
    let c = glows.get(rgb); if (c) return c;
    c = makeCanvas(96, 96); const g = c.getContext('2d'), gr = g.createRadialGradient(48, 48, 0, 48, 48, 48);
    gr.addColorStop(0, `rgba(${rgb},1)`); gr.addColorStop(0.3, `rgba(${rgb},0.62)`); gr.addColorStop(0.65, `rgba(${rgb},0.2)`); gr.addColorStop(1, `rgba(${rgb},0)`);
    g.fillStyle = gr; g.fillRect(0, 0, 96, 96); glows.set(rgb, c); return c;
  }

  // ---------------------------------------------------------------- туман войны (14 §2.9): «недорисованная» карта

  // Туман — написанная мгла: маска графств рисуется мелко и растягивается, поэтому край мягкий, как размытый кистью.
  // «Неведомо» — глубокая сине-зелёная мгла с клубами, «слыхали» — та же мгла прозрачной дымкой.
  const mists = {};
  function mistTile(pale) {
    if (mists[pale]) return mists[pale];
    const n = 256, r = rng(5150), mist = mists[pale] = makeCanvas(n, n), g = mist.getContext('2d');
    g.fillStyle = pale ? '#C6D6DC' : '#0B2A38'; g.fillRect(0, 0, n, n);
    for (let i = 0; i < 90; i++) {
      const x = r() * n, y = r() * n, w = 26 + r() * 54, h = w * (0.34 + r() * 0.3), c = pale ? (r() < 0.5 ? '244,248,248' : '134,164,180') : r() < 0.42 ? '92,140,150' : r() < 0.6 ? '34,78,94' : '4,18,28', a = 0.12 + r() * 0.2;
      for (const ox of [0, -n, n]) for (const oy of [0, -n, n]) {
        if (x + ox < -w || x + ox > n + w || y + oy < -h || y + oy > n + h) continue;
        g.save(); g.translate(x + ox, y + oy); g.scale(w, h); const gr = g.createRadialGradient(0, 0, 0, 0, 0, 1); gr.addColorStop(0, `rgba(${c},${a})`); gr.addColorStop(1, `rgba(${c},0)`); g.fillStyle = gr; g.fillRect(-1, -1, 2, 2); g.restore();
      }
    }
    // «неведомо» — ещё и карандашный штрих: различается не только цветом
    if (!pale) { g.lineCap = 'round'; for (let i = 0; i < 150; i++) { const x = r() * n, y = r() * n, l = 7 + r() * 14; g.strokeStyle = `rgba(158,204,206,${0.1 + r() * 0.2})`; g.lineWidth = 0.7 + r() * 0.6; for (const ox of [0, -n]) for (const oy of [0, n]) { g.beginPath(); g.moveTo(x + ox, y + oy); g.lineTo(x + ox + l, y + oy - l); g.stroke(); } } }
    return mist;
  }
  function* drawFog(g, V, inside) {
    if (!S.fog) return;
    const q = 10 * V.dpr, w = Math.ceil(V.W / q), h = Math.ceil(V.H / q), s2 = 4;
    for (const kind of ['heard', 'unknown']) {
      const m = makeCanvas(w, h), mg = m.getContext('2d'); let any = false; mg.scale(1 / q, 1 / q);
      for (const c of pack.counties) {
        if (fogOf(c.id) !== kind || !inView(V, c.bb, 10)) continue;
        any = true; mg.beginPath(); for (const rings of c.polys) for (const ring of rings) trace(mg, ring, V, true);
        mg.fill('evenodd'); if (kind === 'unknown') { mg.lineWidth = q * 0.7; mg.stroke(); }
      }
      if (!any) continue;
      yield;
      // размыть: девять сдвинутых копий вместо фильтра blur
      const b = makeCanvas(w, h), bg = b.getContext('2d');
      for (let dx = -1; dx <= 1; dx++) for (let dy = -1; dy <= 1; dy++) { bg.globalCompositeOperation = 'lighter'; bg.globalAlpha = 1 / 9; bg.drawImage(m, dx * 0.9, dy * 0.9); }
      // клубы: плитка мглы, привязанная к земле, проступает по маске
      const c2 = makeCanvas(V.W / s2, V.H / s2), cg = c2.getContext('2d'); cg.imageSmoothingQuality = 'high'; cg.drawImage(b, 0, 0, c2.width, c2.height);
      cg.globalCompositeOperation = 'source-in';
      const pat = cg.createPattern(mistTile(kind === 'heard'), 'repeat'), z = clamp(V.k / 7, 0.5, 2); if (pat.setTransform) pat.setTransform(new DOMMatrix([z, 0, 0, z, V.x(0) / s2, V.y(0) / s2]));
      cg.fillStyle = pat; cg.fillRect(0, 0, c2.width, c2.height);
      yield;
      inside(() => { g.globalAlpha = kind === 'heard' ? 0.3 : 0.93; g.imageSmoothingQuality = 'high'; g.drawImage(c2, 0, 0, V.W, V.H); g.globalAlpha = 1; });
      yield 1;
    }
  }

  // ---------------------------------------------------------------- подписи

  function overlaps(occ, r) {
    for (const o of occ) if (r[0] < o[2] && r[2] > o[0] && r[1] < o[3] && r[3] > o[1]) return true;
    return false;
  }

  function spacedWidth(g, text, sp) {
    let w = 0; for (const ch of text) w += g.measureText(ch).width + sp; return w - sp;
  }
  function drawSpaced(g, text, x, y, sp, halo) {
    const total = spacedWidth(g, text, sp);
    let cx = x - total / 2;
    g.textAlign = 'left';
    for (const ch of text) {
      const w = g.measureText(ch).width;
      if (halo) g.strokeText(ch, cx, y);
      g.fillText(ch, cx, y); cx += w + sp;
    }
    return total;
  }

  // Текст по кривой: буквы стоят на касательной, строка всегда читается слева направо.
  function textOnPath(g, text, P, V, sp, occ, halo, claim = occ, dy = 0) {
    let pts = [];
    for (let i = 0; i < P.length; i += 2) pts.push([V.x(P[i]), V.y(P[i + 1]) + dy]);
    if (pts[0][0] > pts[pts.length - 1][0]) pts = pts.reverse();
    const cum = [0];
    for (let i = 1; i < pts.length; i++) cum.push(cum[i - 1] + Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]));
    const L = cum[cum.length - 1];
    const chars = [...text], ws = chars.map((c) => g.measureText(c).width);
    const total = ws.reduce((a, b) => a + b, 0) + sp * (chars.length - 1);
    if (total > L * 1.02 || total < 1) return false;
    const at = (s) => {
      s = clamp(s, 0, L);
      let i = 1; while (i < cum.length - 1 && cum[i] < s) i++;
      const t = (s - cum[i - 1]) / Math.max(1e-6, cum[i] - cum[i - 1]);
      return [pts[i - 1][0] + (pts[i][0] - pts[i - 1][0]) * t, pts[i - 1][1] + (pts[i][1] - pts[i - 1][1]) * t];
    };
    let s = (L - total) / 2;
    const place = [];
    const fs = parseFloat(g.font.match(/(\d+(\.\d+)?)px/)[1]);
    for (let i = 0; i < chars.length; i++) {
      const mid = s + ws[i] / 2;
      const a = at(mid - Math.max(ws[i], fs * 0.6)), b = at(mid + Math.max(ws[i], fs * 0.6));
      const ang = Math.atan2(b[1] - a[1], b[0] - a[0]);
      const p = at(mid);
      place.push([chars[i], p[0], p[1], ang, ws[i]]);
      s += ws[i] + sp;
    }
    const rects = place.map(([, x, y, , w]) => [x - w / 2 - 1, y - fs * 0.75, x + w / 2 + 1, y + fs * 0.3]);
    if (occ && rects.some((r) => overlaps(occ, r))) return false;
    for (const [ch, x, y, ang, w] of place) {
      g.save(); g.translate(x, y); g.rotate(ang);
      if (halo) { g.strokeText(ch, -w / 2, 0); }
      g.restore();
    }
    // буквы — вторым проходом: ореол соседней буквы не ложится на уже написанную
    for (const [ch, x, y, ang, w] of place) { g.save(); g.translate(x, y); g.rotate(ang); g.fillText(ch, -w / 2, 0); g.restore(); }
    if (claim) claim.push(...rects);
    return true;
  }

  function labelStyle(l, V) {
    const zs = clamp(0.94 + 0.045 * V.ppk, 1, 1.5) * V.dpr, px = (n) => Math.max(12 * V.dpr, Math.round(n * zs)); // не мельче 12 точек экрана
    const sea = V.season === 'winter' ? 'rgba(204,238,246,0.92)' : 'rgba(196,240,234,0.92)', deep = 'rgba(3,26,40,0.7)';
    switch (l.kind) {
      case 'realm': return { font: `700 ${px(19 * (V.z === 0 ? 1 : 1.3))}px ${FONT_SC}`, fill: '#FFE9AE', sp: 0.46, halo: 'rgba(30,14,6,0.82)', hw: 5.2 };
      case 'county': return { font: `italic 600 ${px(12.5)}px ${FONT_IT}`, fill: '#FFF3D6', sp: 0.12, halo: LABEL_HALO };
      case 'river': return { font: `italic 600 ${px(12)}px ${FONT_IT}`, fill: '#D6F6F4', sp: 0.1, halo: 'rgba(4,40,56,0.85)' };
      case 'forest': return { font: `italic 700 ${px(13)}px ${FONT_IT}`, fill: V.season === 'winter' ? '#E8F0FF' : V.season === 'autumn' ? '#FFDD9A' : '#DDF2A8', sp: 0.3, halo: 'rgba(10,26,16,0.85)' };
      case 'sea': return { font: `italic 500 ${px(20)}px ${FONT_IT}`, fill: sea, sp: 0.32, halo: deep };
      case 'sea_arm': return { font: `italic 500 ${px(13)}px ${FONT_IT}`, fill: sea, sp: 0.2, halo: deep };
      case 'land': return { font: `600 ${px(15)}px ${FONT_SC}`, fill: '#FFF0CC', sp: 0.3, halo: LABEL_HALO };
      case 'region': return { font: `italic 600 ${px(12)}px ${FONT_IT}`, fill: '#FBEBC4', sp: 0.22, halo: LABEL_HALO };
      case 'island': return { font: `italic 600 ${px(12.5)}px ${FONT_IT}`, fill: LABEL_LIGHT, sp: 0.12, halo: LABEL_HALO };
      default: return { font: `600 ${px(12)}px ${FONT_IT}`, fill: LABEL_LIGHT, sp: 0.1, halo: LABEL_HALO };
    }
  }

  function drawLabels(g, V, occ, realms, crowd = []) {
    const z = V.z;
    const list = pack.labels.filter((l) => (l.kind === 'realm') === realms && z >= l.lod[0] && z <= l.lod[1]).sort((a, b) => b.prio - a.prio);
    g.save(); g.lineJoin = 'round'; g.textBaseline = 'alphabetic';
    for (const l of list) {
      if (l.county && fogOf(l.county) === 'unknown') continue;
      const st = labelStyle(l, V);
      g.font = st.font; g.fillStyle = st.fill;
      if (st.halo) { g.strokeStyle = st.halo; g.lineWidth = (st.hw || 3.6) * V.dpr; }
      const fs = parseFloat(st.font.match(/(\d+)px/)[1]);
      const sp = st.sp * fs;
      if (l.path && l.path.length >= 4) {
        // державы — крупной рубрикой поверх всего, как на раскрашенных картах: коллизии не проверяются
        // …кроме знамён: имя уходит выше или ниже толпы войск, а негде — остаётся на месте бледнее
        if (l.kind === 'realm' && crowd.length && [0, -46, 46].some((dy) => textOnPath(g, l.text, l.path, V, sp, occ, !!st.halo, occ, dy * V.dpr))) continue;
        g.globalAlpha = l.kind === 'realm' && crowd.length ? 0.5 : 1;
        const ok = textOnPath(g, l.text, l.path, V, sp, l.kind === 'realm' ? null : occ, !!st.halo, occ);
        if (!ok && l.kind === 'realm') {
          // длинное имя (Восточная Англия) на короткой дуге — плотнее и мельче, как писец ужимает строку
          g.font = st.font.replace(/(\d+)px/, (m, n) => `${Math.max(12 * V.dpr, Math.round(n * 0.72))}px`);
          g.globalAlpha = 1;
          if (!crowd.length || ![0, -40, 40].some((dy) => textOnPath(g, l.text, l.path, V, sp * 0.35, occ, !!st.halo, occ, dy * V.dpr))) {
            g.globalAlpha = crowd.length ? 0.5 : 1;
            textOnPath(g, l.text, l.path, V, sp * 0.35, null, !!st.halo, occ);
          }
        }
        g.globalAlpha = 1;
      } else if (l.at) {
        const x = V.x(l.at[0]), y = V.y(l.at[1]);
        if (x < -200 || y < -50 || x > V.W + 200 || y > V.H + 50) continue;
        const w = spacedWidth(g, l.text, sp);
        const r = [x - w / 2 - 2, y - fs * 0.8, x + w / 2 + 2, y + fs * 0.3];
        if (overlaps(occ, r)) continue;
        drawSpaced(g, l.text, x, y, sp, !!st.halo);
        occ.push(r);
      }
    }
    g.restore();
  }

  function drawSiteLabels(g, V, vis, occ, crowd = []) {
    const zs = clamp(0.94 + 0.045 * V.ppk, 1, 1.45) * V.dpr;
    g.save(); g.lineJoin = 'round'; g.textBaseline = 'alphabetic';
    // занятые виньетками области — чтобы чужие подписи на них не лезли
    for (const o of vis) occ.push([o.rect[0] + o.rect[2] * 0.15, o.rect[1] + o.rect[3] * 0.3, o.rect[0] + o.rect[2] * 0.85, o.rect[1] + o.rect[3] * 0.9]);
    const order = [...vis].sort((a, b) => a.s.rank - b.s.rank);
    for (const o of order) {
      if (o.fog === 'unknown') continue;
      const s = o.s;
      const size = Math.max(12, s.rank === 1 ? 15 : s.rank === 2 ? 13.5 : 12.2) * zs;
      const weight = s.rank <= 2 ? 700 : 500;
      g.font = `${weight} ${Math.round(size)}px ${FONT_SC}`;
      g.fillStyle = o.fog === 'heard' ? 'rgba(247,236,208,0.78)' : (s.rank === 1 ? '#FFDB7A' : LABEL_LIGHT);
      g.strokeStyle = 'rgba(24,12,6,0.86)'; g.lineWidth = 3.8 * V.dpr;
      const text = s.ru || s.name;
      const sp = size * 0.04;
      const w = spacedWidth(g, text, sp);
      const bottom = o.rect[1] + o.rect[3];
      const cands = [
        [o.x, bottom + size * 0.85],
        [o.rect[0] + o.rect[2] + w / 2 + 2, o.y - size * 0.1],
        [o.rect[0] - w / 2 - 2, o.y - size * 0.1],
        [o.x, o.rect[1] + o.rect[3] * 0.2],
      ];
      // место под знамёнами: имя встаёт у края толпы — ниже табличек или сбоку, с чертой к месту
      const c = crowd.find((q) => o.x > q[0] && o.x < q[2] && o.y > q[1] - 6 * V.dpr && o.y < q[3] + 6 * V.dpr), far = cands.length;
      if (c && s.rank <= 2) cands.push([o.x, c[3] + size], [o.x - w * 0.6, c[3] + size], [o.x + w * 0.6, c[3] + size], [c[2] + w / 2 + 5 * V.dpr, o.y], [c[0] - w / 2 - 5 * V.dpr, o.y], [c[2] + w / 2 + 5 * V.dpr, o.y + size * 1.6], [c[0] - w / 2 - 5 * V.dpr, o.y + size * 1.6], [o.x, c[3] + size * 2.3]);
      for (const [n, [x, y]] of cands.entries()) {
        const r = [x - w / 2 - 1, y - size * 0.8, x + w / 2 + 1, y + size * 0.25];
        if (overlaps(occ, r)) continue;
        const sx = clamp(o.x, r[0], r[2]), sy = clamp(o.y, r[1], r[3]);
        if (n >= far && Math.hypot(sx - o.x, sy - o.y) > 72 * V.dpr) continue; // дальше имя уже спорит с соседями
        if (n > far) { // черта от имени к его месту
          g.save(); g.beginPath(); g.moveTo(sx, sy); g.lineTo(o.x, o.y); g.strokeStyle = 'rgba(24,12,6,0.6)'; g.lineWidth = 2.4 * V.dpr; g.stroke(); g.strokeStyle = LABEL_LIGHT; g.lineWidth = 1 * V.dpr; g.stroke(); g.restore();
        }
        drawSpaced(g, text, x, y, sp, true);
        occ.push(r);
        // форма эпохи вторым рядом курсивом на крупном плане
        if (V.ppk >= 9 && s.name && s.name !== text) {
          g.font = `italic 500 ${Math.round(Math.max(12 * V.dpr, size * 0.78))}px ${FONT_IT}`; g.fillStyle = 'rgba(255,240,206,0.88)';
          const y2 = y + size * 0.95, w2 = g.measureText(s.name).width;
          const r2 = [x - w2 / 2, y2 - size * 0.7, x + w2 / 2, y2 + size * 0.2];
          if (!overlaps(occ, r2)) { drawSpaced(g, s.name, x, y2, 0, true); occ.push(r2); }
        }
        break;
      }
    }
    g.restore();
  }

  function drawSelection(g, V) {
    if (!S.selected) return;
    const c = countyById.get(S.selected); if (!c) return;
    g.save(); g.beginPath();
    for (const rings of c.polys) for (const ring of rings) trace(g, ring, V, true);
    g.shadowColor = 'rgba(255,214,120,0.9)'; g.shadowBlur = 10 * V.dpr;
    g.strokeStyle = 'rgba(60,26,6,0.7)'; g.lineWidth = 5 * V.dpr; g.stroke(); g.shadowBlur = 0;
    g.strokeStyle = '#FFE08A'; g.lineWidth = 2.8 * V.dpr; g.stroke();
    g.restore();
  }

  // ---------------------------------------------------------------- рамка, картуш, роза ветров, масштаб (мировые координаты)

  // «Живой мир»: за краем листа — не стол и не рамка, а тёмная мгла неведомого; у края карта тонет в ней мягко
  function drawWorldEdge(g, V) {
    const x0 = V.x(0), y0 = V.y(0), x1 = V.x(pack.W), y1 = V.y(pack.H), d = V.dpr;
    const f = clamp(26 * V.k, 34 * d, 130 * d), C = '4,28,40';
    g.save();
    g.fillStyle = `rgb(${C})`;
    g.beginPath(); g.rect(-2, -2, V.W + 4, V.H + 4); g.rect(x0, y0, x1 - x0, y1 - y0); g.fill('evenodd');
    const band = (ax, ay, bx, by, rx, ry, rw, rh) => {
      const gr = g.createLinearGradient(ax, ay, bx, by);
      gr.addColorStop(0, `rgba(${C},1)`); gr.addColorStop(0.4, `rgba(${C},0.6)`); gr.addColorStop(1, `rgba(${C},0)`);
      g.fillStyle = gr; g.fillRect(rx, ry, rw, rh);
    };
    band(0, y0, 0, y0 + f, x0, y0, x1 - x0, f); band(0, y1, 0, y1 - f, x0, y1 - f, x1 - x0, f);
    band(x0, 0, x0 + f, 0, x0, y0, f, y1 - y0); band(x1, 0, x1 - f, 0, x1 - f, y0, f, y1 - y0);
    g.restore();
  }

  function drawOrnaments(g, V) {
    const k = V.k;
    if (S.paint) { drawWorldEdge(g, V); compass(g, V.x(62), V.y(548), 30 * k, V.dpr); scaleBar(g, V, V.x(22), V.y(612), k, V.dpr); return; }
    const x0 = V.x(0), y0 = V.y(0), x1 = V.x(pack.W), y1 = V.y(pack.H);
    const d = V.dpr;
    // Рамка листа (14 §2.7): поле-кайма с островной плетёнкой (две ленты «над-под»), угловые медальоны
    // со ступенчатым крестом, внутри — «лестница» градусов по 10 км. На крупных зумах — тонкая кайма.
    const m = clamp(12 * k, 8 * d, 46 * d);
    const inner = m * 0.3;
    g.save();
    g.lineJoin = 'miter';
    // поле каймы
    g.fillStyle = '#231A12';
    g.beginPath();
    g.rect(x0 - m, y0 - m, x1 - x0 + 2 * m, y1 - y0 + 2 * m);
    g.rect(x0 - inner, y0 - inner, x1 - x0 + 2 * inner, y1 - y0 + 2 * inner);
    g.fill('evenodd');
    g.strokeStyle = '#C9A85C'; g.lineWidth = 2.2 * d; g.strokeRect(x0 - m, y0 - m, x1 - x0 + 2 * m, y1 - y0 + 2 * m);
    g.lineWidth = 0.8 * d; g.strokeRect(x0 - m + 3 * d, y0 - m + 3 * d, x1 - x0 + 2 * m - 6 * d, y1 - y0 + 2 * m - 6 * d);
    g.strokeRect(x0, y0, x1 - x0, y1 - y0);
    g.strokeRect(x0 - inner, y0 - inner, x1 - x0 + 2 * inner, y1 - y0 + 2 * inner);
    // «лестница» по 10 км
    g.fillStyle = '#C9A85C';
    const cell = 10 * k;
    if (cell > 3 * d) {
      for (let i = 0; i * 10 < pack.W; i++) if (i % 2 === 0) {
        const xa = x0 + i * cell, w = Math.min(cell, x1 - xa);
        g.fillRect(xa, y0 - inner, w, inner * 0.45); g.fillRect(xa, y1 + inner * 0.55, w, inner * 0.45);
      }
      for (let j = 0; j * 10 < pack.H; j++) if (j % 2 === 1) {
        const ya = y0 + j * cell, h = Math.min(cell, y1 - ya);
        g.fillRect(x0 - inner, ya, inner * 0.45, h); g.fillRect(x1 + inner * 0.55, ya, inner * 0.45, h);
      }
    }
    // плетёнка в поле каймы
    const bw = m - inner - 4 * d; // ширина ленты плетения
    if (bw > 5 * d) {
      const mid = (inner + m - 3 * d) / 2;
      plait(g, x0 + 0, y0 - mid, x1 - 0, y0 - mid, bw, d);
      plait(g, x0 + 0, y1 + mid, x1 - 0, y1 + mid, bw, d);
      plait(g, x0 - mid, y0 + 0, x0 - mid, y1 - 0, bw, d);
      plait(g, x1 + mid, y0 + 0, x1 + mid, y1 - 0, bw, d);
      for (const [cx, cy] of [[x0 - mid, y0 - mid], [x1 + mid, y0 - mid], [x0 - mid, y1 + mid], [x1 + mid, y1 + mid]]) cornerBoss(g, cx, cy, (m - inner) * 0.62, d);
      // морской змей — только на поле рамки (АК-5), у нижнего края
      serpent(g, (x0 + x1) / 2 + (x1 - x0) * 0.22, y1 + mid, bw * 0.9, d);
    }
    g.restore();
    compass(g, V.x(62), V.y(548), 30 * k, d);
    cartouche(g, V, V.x(592), V.y(52), k, d);
    scaleBar(g, V, V.x(22), V.y(612), k, d);
  }

  // Двухленточная плетёнка вдоль отрезка: синусоиды в противофазе, на пересечениях верхняя лента прерывает нижнюю.
  function plait(g, xa, ya, xb, yb, w, d) {
    const L = Math.hypot(xb - xa, yb - ya); if (L < 4 * w) return;
    const ux = (xb - xa) / L, uy = (yb - ya) / L, nx = -uy, ny = ux;
    const per = w * 2.2, n = Math.max(2, Math.round(L / per)), P = L / n, A = w * 0.32;
    const pt = (s, ph) => { const o = A * Math.sin((s / P) * Math.PI * 2 + ph); return [xa + ux * s + nx * o, ya + uy * s + ny * o]; };
    const band = (ph, s0, s1) => {
      g.beginPath();
      for (let s = s0; s <= s1 + 0.01; s += P / 16) { const [x, y] = pt(s, ph); s === s0 ? g.moveTo(x, y) : g.lineTo(x, y); }
      g.strokeStyle = INK; g.lineWidth = w * 0.34 + 1.6 * d; g.stroke();
      g.strokeStyle = '#C9A85C'; g.lineWidth = w * 0.34 - 0.6 * d; g.stroke();
    };
    // сегменты между пересечениями (каждые P/2): чередуем, какая лента сверху
    for (let i = 0; i < n * 2; i++) {
      const s0 = i * P / 2, s1 = s0 + P / 2;
      const top = i % 2;
      band(top ? 0 : Math.PI, Math.max(0, s0 - P * 0.02), s1);
      band(top ? Math.PI : 0, s0 + P * 0.08, s1 - P * 0.08);
    }
    // точки-«узелки» киноварью между лентами
    g.fillStyle = RUBRIC;
    for (let i = 0; i < n; i++) { const s = i * P + P / 4; const [x, y] = [xa + ux * s, ya + uy * s]; g.beginPath(); g.arc(x + nx * A * 1.9, y + ny * A * 1.9, 0.9 * d, 0, 7); g.arc(x - nx * A * 1.9, y - ny * A * 1.9, 0.9 * d, 0, 7); g.fill(); }
  }

  function cornerBoss(g, x, y, r, d) {
    g.save(); g.translate(x, y);
    g.fillStyle = '#2E2218'; g.strokeStyle = '#C9A85C'; g.lineWidth = 1.2 * d;
    g.fillRect(-r, -r, 2 * r, 2 * r); g.strokeRect(-r, -r, 2 * r, 2 * r);
    // ступенчатый крест (островной орнамент)
    const a = r * 0.28, b = r * 0.72;
    g.beginPath();
    g.moveTo(-a, -b); g.lineTo(a, -b); g.lineTo(a, -a); g.lineTo(b, -a); g.lineTo(b, a); g.lineTo(a, a); g.lineTo(a, b);
    g.lineTo(-a, b); g.lineTo(-a, a); g.lineTo(-b, a); g.lineTo(-b, -a); g.lineTo(-a, -a); g.closePath();
    g.fillStyle = RUBRIC; g.fill(); g.stroke();
    g.beginPath(); g.arc(0, 0, a * 0.8, 0, 7); g.fillStyle = '#C9A85C'; g.fill(); g.stroke();
    g.restore();
  }

  // Морской змей из бестиарной традиции — орнамент поля рамки, не игровой объект (14 §2.7, АК-5).
  function serpent(g, x, y, h, d) {
    g.save(); g.translate(x, y);
    const L = h * 5.2;
    g.beginPath();
    for (let i = 0; i <= 40; i++) { const t = i / 40, px = -L / 2 + t * L, py = Math.sin(t * Math.PI * 2.5) * h * 0.28; i ? g.lineTo(px, py) : g.moveTo(px, py); }
    g.strokeStyle = INK; g.lineWidth = h * 0.36 + 1.8 * d; g.lineCap = 'round'; g.stroke();
    g.strokeStyle = '#6E8F86'; g.lineWidth = h * 0.36 - 0.4 * d; g.stroke();
    // чешуя
    g.strokeStyle = 'rgba(40,52,48,0.6)'; g.lineWidth = 0.6 * d;
    for (let i = 2; i < 38; i += 2) { const t = i / 40, px = -L / 2 + t * L, py = Math.sin(t * Math.PI * 2.5) * h * 0.28; g.beginPath(); g.arc(px, py, h * 0.1, 0.2, Math.PI - 0.2); g.stroke(); }
    // голова
    const hx = L / 2, hy = Math.sin(Math.PI * 2.5) * h * 0.28;
    g.beginPath(); g.moveTo(hx - h * 0.1, hy - h * 0.22); g.quadraticCurveTo(hx + h * 0.45, hy - h * 0.3, hx + h * 0.55, hy); g.quadraticCurveTo(hx + h * 0.4, hy + h * 0.12, hx - h * 0.1, hy + h * 0.2); g.closePath();
    g.fillStyle = '#6E8F86'; g.fill(); g.strokeStyle = INK; g.lineWidth = 1 * d; g.stroke();
    g.beginPath(); g.arc(hx + h * 0.18, hy - h * 0.07, 0.9 * d + h * 0.03, 0, 7); g.fillStyle = INK; g.fill();
    // хвост-завиток
    g.beginPath(); g.arc(-L / 2 - h * 0.18, 0, h * 0.18, 0, Math.PI * 1.5); g.lineWidth = 1.2 * d; g.stroke();
    g.restore();
  }

  function compass(g, x, y, R, d) {
    if (R < 22 * d) return; // на обзоре роза слишком мелка: буквы сторон не прочесть
    g.save(); g.translate(x, y);
    // румбы — тонкие линии к краям (классические rhumb lines), едва видимые
    g.strokeStyle = 'rgba(214,240,236,0.10)'; g.lineWidth = 0.6 * d;
    g.beginPath(); for (let i = 0; i < 16; i++) { const a = i * Math.PI / 8; g.moveTo(0, 0); g.lineTo(Math.cos(a) * R * 9, Math.sin(a) * R * 9); } g.stroke();
    g.beginPath(); g.arc(0, 0, R * 0.92, 0, 7); g.fillStyle = 'rgba(6,40,54,0.8)'; g.fill();
    g.lineWidth = 1.6 * d; g.strokeStyle = '#F0C45C'; g.stroke();
    g.beginPath(); g.arc(0, 0, R * 0.8, 0, 7); g.lineWidth = 0.5 * d; g.stroke();
    // 32 деления
    for (let i = 0; i < 32; i++) { const a = i * Math.PI / 16, r0 = R * 0.8, r1 = R * (i % 4 ? 0.86 : 0.92); g.beginPath(); g.moveTo(Math.cos(a) * r0, Math.sin(a) * r0); g.lineTo(Math.cos(a) * r1, Math.sin(a) * r1); g.stroke(); }
    const ray = (a, L, w, colL, colR) => {
      const ca = Math.cos(a), sa = Math.sin(a), px = -sa, py = ca;
      g.beginPath(); g.moveTo(0, 0); g.lineTo(ca * L, sa * L); g.lineTo(px * w, py * w); g.closePath(); g.fillStyle = colL; g.fill();
      g.beginPath(); g.moveTo(0, 0); g.lineTo(ca * L, sa * L); g.lineTo(-px * w, -py * w); g.closePath(); g.fillStyle = colR; g.fill();
      g.lineWidth = 0.6 * d; g.strokeStyle = '#3B2A1C';
      g.beginPath(); g.moveTo(px * w, py * w); g.lineTo(ca * L, sa * L); g.lineTo(-px * w, -py * w); g.stroke();
    };
    for (let i = 0; i < 8; i++) ray(Math.PI / 4 * i + Math.PI / 8, R * 0.5, R * 0.07, '#E9DCBC', '#B7A27E');
    for (let i = 0; i < 4; i++) ray(Math.PI / 2 * i + Math.PI / 4, R * 0.62, R * 0.1, '#F2E7CB', INK_FADED);
    for (let i = 0; i < 4; i++) ray(Math.PI / 2 * i, R * 0.78, R * 0.13, i === 3 ? RUBRIC : VELLUM_LIGHT, i === 3 ? '#7E2219' : INK);
    g.beginPath(); g.arc(0, 0, R * 0.06, 0, 7); g.fillStyle = '#C9A85C'; g.fill(); g.stroke();
    // север: «С» киноварью + лилия-капля
    g.font = `700 ${Math.round(R * 0.32)}px ${FONT_SC}`; g.textAlign = 'center'; g.fillStyle = GOLD;
    g.fillText('С', 0, -R * 0.98 - R * 0.06);
    g.font = `500 ${Math.round(R * 0.2)}px ${FONT_SC}`; g.fillStyle = LABEL_LIGHT;
    g.fillText('Ю', 0, R * 1.16); g.fillText('З', -R * 1.08, R * 0.07); g.fillText('В', R * 1.08, R * 0.07);
    g.restore();
  }

  function cartouche(g, V, x, y, k, d) {
    const w = 170 * k, h = 70 * k;
    if (w < 60) return;
    g.save(); g.translate(x, y);
    // свиток: прямоугольник с завитками по краям
    const r = h * 0.18;
    g.beginPath();
    g.moveTo(-w / 2 + r, -h / 2); g.lineTo(w / 2 - r, -h / 2);
    g.quadraticCurveTo(w / 2 + r * 0.4, -h / 2, w / 2, -h / 2 + r);
    g.lineTo(w / 2, h / 2 - r); g.quadraticCurveTo(w / 2 + r * 0.4, h / 2, w / 2 - r, h / 2);
    g.lineTo(-w / 2 + r, h / 2); g.quadraticCurveTo(-w / 2 - r * 0.4, h / 2, -w / 2, h / 2 - r);
    g.lineTo(-w / 2, -h / 2 + r); g.quadraticCurveTo(-w / 2 - r * 0.4, -h / 2, -w / 2 + r, -h / 2);
    g.closePath();
    g.fillStyle = 'rgba(20,16,12,0.82)'; g.fill();
    g.lineWidth = 1.6 * d; g.strokeStyle = '#C9A85C'; g.stroke();
    g.save(); g.scale(0.94, 0.88); g.lineWidth = 0.6 * d; g.stroke(); g.restore();
    // завитки свитка
    for (const sx of [-1, 1]) for (const sy of [-1, 1]) {
      g.beginPath(); g.arc(sx * (w / 2 - r * 0.2), sy * (h / 2 - r * 0.2), r * 0.55, 0, Math.PI * 1.6); g.lineWidth = 1 * d; g.stroke();
      g.beginPath(); g.arc(sx * (w / 2 - r * 0.2), sy * (h / 2 - r * 0.2), r * 0.22, 0, 7); g.fillStyle = '#C9A85C'; g.fill(); g.stroke();
    }
    g.textAlign = 'center'; g.fillStyle = GOLD;
    g.font = `700 ${Math.round(h * 0.3)}px ${FONT_SC}`;
    drawSpaced(g, 'УЭССЕКС', 0, -h * 0.06, h * 0.06, false);
    g.fillStyle = LABEL_LIGHT; g.font = `italic 400 ${Math.round(h * 0.15)}px ${FONT_IT}`;
    drawSpaced(g, 'и соседние земли англов, бриттов и франков', 0, h * 0.16, 0, false);
    g.font = `500 ${Math.round(h * 0.14)}px ${FONT_SC}`;
    drawSpaced(g, 'лета 867 · Wesseaxna rice', 0, h * 0.35, h * 0.01, false);
    g.restore();
  }

  function scaleBar(g, V, x, y, k, d) {
    const L = 100 * k; if (L < 90 * d) return;
    g.save();
    const h = Math.max(3 * d, 2.2 * k);
    g.lineWidth = 0.9 * d; g.strokeStyle = LABEL_LIGHT;
    for (let i = 0; i < 4; i++) { g.fillStyle = i % 2 ? VELLUM_LIGHT : '#1E1612'; g.fillRect(x + i * L / 4, y, L / 4, h); }
    g.strokeRect(x, y, L, h);
    g.font = `600 ${Math.round(Math.max(12 * d, h * 2.6))}px ${FONT_SC}`; g.fillStyle = LABEL_LIGHT; g.textAlign = 'center';
    for (const [t, v] of [[0, '0'], [0.5, '50'], [1, '100 км']]) g.fillText(v, x + t * L + (t === 1 ? 10 * d : 0), y - h * 0.8);
    g.restore();
  }

  // ---------------------------------------------------------------- динамика

  function laneOf(P) {
    const cum = [0];
    for (let i = 2; i < P.length; i += 2) cum.push(cum[cum.length - 1] + Math.hypot(P[i] - P[i - 2], P[i + 1] - P[i - 1]));
    return { P, cum, L: cum[cum.length - 1] };
  }
  function laneAt(l, t) {
    const s = clamp(t, 0, 1) * l.L;
    let i = 1; while (i < l.cum.length - 1 && l.cum[i] < s) i++;
    const a = (s - l.cum[i - 1]) / Math.max(1e-6, l.cum[i] - l.cum[i - 1]);
    const P = l.P;
    const u = P[(i - 1) * 2] + (P[i * 2] - P[(i - 1) * 2]) * a, v = P[(i - 1) * 2 + 1] + (P[i * 2 + 1] - P[(i - 1) * 2 + 1]) * a;
    return [u, v, P[i * 2] - P[(i - 1) * 2]];
  }

  // Лодки у пристаней: ближайшие к торговым местам точки моря из данных волн
  let boats = null;
  function boatSpots() {
    if (boats) return boats;
    boats = [];
    for (const s of pack.sites) {
      if (s.merge || (s.kind !== 'wic' && s.rank > 2)) continue;
      const near = pack.waves.filter((w) => Math.abs(w.u - s.u) < 26 && Math.abs(w.v - s.v) < 26).map((w) => [Math.hypot(w.u - s.u, w.v - s.v), w]).sort((a, b) => a[0] - b[0]);
      const lim = s.kind === 'wic' ? 26 : 13; let k = 0;
      for (const [d, w] of near) { if (d > lim || d < 4 || k > (s.kind === 'wic' ? 2 : 0)) break; boats.push({ u: w.u, v: w.v, county: s.county, ph: (w.u * 7.3 + w.v) % 6.3 }); k++; }
    }
    return boats;
  }

  function drawDynamic(g, t) {
    const cw = canvas.width, ch = canvas.height, k = S.ppk * S.dpr;
    const V = { x: (u) => (u - S.cx) * k + cw / 2, y: (v) => (v - S.cy) * k + ch / 2 };
    const on = (x, y, p = 60) => x > -p && y > -p && x < cw + p && y < ch + p;
    const gs = glyphScale({ ppk: S.ppk, dpr: S.dpr }), still = reduced || S.light, sec = still ? 3 : t / 1000, winter = S.season === 'winter';
    g.save();
    g.beginPath(); g.rect(V.x(0), V.y(0), pack.W * k, pack.H * k); g.clip();
    // блики солнца на воде: искры вспыхивают и гаснут на гребнях волн
    if (S.paint && !still) {
      const step = S.ppk < 1 ? 17 : S.ppk < 2.4 ? 7 : 2; let n = 0;
      g.fillStyle = '#FFF2C4';
      for (let i = 0; i < pack.waves.length && n < 70; i += step) {
        const w = pack.waves[i], a = Math.sin(sec * 1.5 + i * 2.4); if (a < 0.45) continue;
        const x = V.x(w.u), y = V.y(w.v); if (!on(x, y, 4)) continue; n++;
        const r = (a - 0.45) * 5.4 * S.dpr; g.globalAlpha = (a - 0.45) * 1.5;
        g.beginPath(); g.moveTo(x - r, y); g.lineTo(x, y - r * 0.28); g.lineTo(x + r, y); g.lineTo(x, y + r * 0.28); g.closePath(); g.fill();
      }
      g.globalAlpha = 1;
    }
    // корабли на морских путях: туда-обратно, два кадра (вёсла/парус), пенный след
    const ship = (key, x, y, sc, dir, wake) => {
      if (wake) { g.strokeStyle = 'rgba(232,252,246,0.6)'; g.lineWidth = 1.1 * S.dpr; g.beginPath(); for (const q of [-1, 1]) { g.moveTo(x - dir * 9 * sc, y + q); g.quadraticCurveTo(x - dir * 18 * sc, y + q * 2.4 * sc, x - dir * 30 * sc, y + q * 4 * sc); } g.stroke(); }
      blit(g, key, x, y, sc, 1, dir);
    };
    if (S.ppk >= 0.9) for (const sh of pack.ships) {
      const l = lanes.get(sh.lane); if (!l) continue;
      const ph = (sh.t0 + (still ? 0 : sec * sh.speed / 4)) % 2, tt = ph < 1 ? ph : 2 - ph;
      const [u, v, du] = laneAt(l, tt), dir = (ph < 1 ? du : -du) < 0 ? -1 : 1, x = V.x(u), y = V.y(v); if (!on(x, y)) continue;
      ship(`ship.${sh.kind}.${still ? 0 : Math.floor(sec * 1.4 + sh.t0 * 5) % 2}`, x, y + (still ? 0 : Math.sin(sec * 1.6 + sh.t0 * 9) * 0.8 * S.dpr), gs * 1.1, dir, true);
    }
    if (S.ppk >= 1.8) for (const b of boatSpots()) {
      if (S.fog && fogOf(b.county) === 'unknown') continue;
      const du = Math.sin(sec * 0.09 + b.ph) * 2.2, x = V.x(b.u + du), y = V.y(b.v); if (!on(x, y)) continue;
      ship(`ship.boat.${still ? 0 : Math.floor(sec * 1.2 + b.ph) % 2}`, x, y + (still ? 0 : Math.sin(sec * 1.9 + b.ph) * 0.7 * S.dpr), gs * 1.15, Math.cos(sec * 0.09 + b.ph) < 0 ? -1 : 1, false);
    }
    // столица игрока: золотое сияние и ровный обод на земле
    if (S.capital) {
      const x = V.x(S.capital[0]), y = V.y(S.capital[1]) - 4 * gs;
      if (on(x, y, 120)) {
        const p = still ? 0.6 : 0.5 + 0.5 * Math.sin(sec * 1.3), R = (24 + p * 4) * gs;
        g.globalAlpha = 0.3 + 0.2 * p; g.drawImage(glowSprite('255,206,92'), x - R * 1.5, y - R, R * 3, R * 2);
        g.globalAlpha = 0.9; g.lineWidth = 1.8 * S.dpr; g.strokeStyle = '#7A4A10'; g.beginPath(); g.ellipse(x, y + 5 * gs, 21 * gs, 8.4 * gs, 0, 0.25, Math.PI - 0.25); g.stroke();
        g.lineWidth = 1 * S.dpr; g.strokeStyle = '#FFE08A'; g.stroke(); g.globalAlpha = 1;
      }
    }
    if (S.ppk >= 1.3) smoke(g, V, sec, gs, still);
    // небо: тени облаков плывут над землёй и морем, стаи летят своим путём — в километрах карты, а не в пикселях экрана
    if (S.paint && !S.light) sky(g, V, sec);
    for (const a of S.armies) army(g, V, a, sec, gs);
    inkIn(g, V, t);
    g.restore();
    if (S.paint && !still) weather(g, sec, winter);
  }

  // Погода сезона лёгкими частицами экрана: зимой снег, осенью косой дождь наплывами, весной лепестки
  const flakes = []; { const r = rng(1224); for (let i = 0; i < 64; i++) flakes.push([r(), r(), 0.5 + r(), r() * 6.3]); }
  function weather(g, sec, winter) {
    const W = canvas.width, H = canvas.height, d = S.dpr;
    if (winter) {
      const spr = glowSprite('255,255,255'), sh = glowSprite('70,104,170');
      for (const [x0, y0, z, ph] of flakes) {
        const y = ((y0 + sec * 0.035 * z) % 1) * (H + 40) - 20, x = ((x0 + sec * 0.006 * z + Math.sin(sec * 0.5 + ph) * 0.012 + 1) % 1) * W, r = (1.7 + z * 2) * d;
        g.globalAlpha = 0.34; g.drawImage(sh, x - r * 1.5 + d, y - r * 1.5 + d, r * 3, r * 3); g.globalAlpha = 0.95; g.drawImage(spr, x - r, y - r, r * 2, r * 2);
      }
    } else if (S.season === 'autumn') {
      const wet = clamp(Math.sin(sec * 0.11) * 1.6, 0, 1); if (wet <= 0.02) return;
      g.strokeStyle = 'rgba(214,232,244,0.5)'; g.lineWidth = 1 * d; g.globalAlpha = wet; g.beginPath();
      for (const [x0, y0, z] of flakes) { const y = ((y0 + sec * 0.9 * z) % 1) * (H + 60) - 30, x = ((x0 - sec * 0.12 * z) % 1 + 1) % 1 * W, l = 13 * z * d; g.moveTo(x, y); g.lineTo(x - l * 0.2, y + l); }
      g.stroke();
    } else if (S.season === 'spring') {
      g.fillStyle = '#FFE9E6';
      for (let i = 0; i < 16; i++) { const [x0, y0, z, ph] = flakes[i], y = ((y0 + sec * 0.02 * z) % 1) * H, x = ((x0 + sec * 0.03 * z) % 1) * W, r = 2.2 * z * d; g.globalAlpha = 0.8; g.beginPath(); g.ellipse(x, y, r, r * (0.35 + 0.4 * Math.abs(Math.sin(sec * 1.6 + ph))), ph + sec * 0.6, 0, 7); g.fill(); }
    }
    g.globalAlpha = 1;
  }

  let cloudSprite = null;
  function cloud() {
    if (cloudSprite) return cloudSprite;
    const c = makeCanvas(256, 160), cg = c.getContext('2d'), r = rng(4410);
    for (let i = 0; i < 9; i++) {
      const x = 60 + r() * 136, y = 52 + r() * 56, rad = 26 + r() * 34;
      const gr = cg.createRadialGradient(x, y, 0, x, y, rad);
      gr.addColorStop(0, 'rgba(6,24,52,0.46)'); gr.addColorStop(0.5, 'rgba(6,24,52,0.26)'); gr.addColorStop(1, 'rgba(6,24,52,0)');
      cg.fillStyle = gr; cg.fillRect(0, 0, 256, 160);
    }
    return (cloudSprite = c);
  }
  const CLOUDS = [[40, 90, 210, 0.9], [300, 250, 260, 0.7], [520, 60, 180, 1.1], [180, 430, 240, 0.8], [600, 380, 200, 1.0], [420, 560, 230, 0.75]];
  const FLOCKS = [[80, 470, 1, -0.22, 5], [560, 240, -1, 0.16, 4], [330, 120, 1, 0.3, 6]];
  function sky(g, V, sec) {
    const k = S.ppk * S.dpr, t = reduced ? 0 : sec;
    const spr = cloud();
    g.save();
    g.globalAlpha = clamp(0.62 - S.ppk * 0.03, 0.36, 0.58);
    for (const [u0, v0, w, sp] of CLOUDS) {
      const span = pack.W + 2 * w;
      const u = ((u0 + t * 2.6 * sp) % span + span) % span - w, v = v0 + Math.sin(t * 0.02 + u0) * 8;
      const x = V.x(u), y = V.y(v), cw = w * k, ch = w * 0.62 * k;
      if (x > canvas.width || y > canvas.height || x + cw < 0 || y + ch < 0) continue;
      g.drawImage(spr, x, y, cw, ch);
    }
    g.restore();
    // стаи: пять-шесть «галочек» клином, машут крыльями; при «Уменьшить движение» стоят
    if (S.ppk < 0.9) return;
    g.save(); g.lineCap = 'round'; g.lineJoin = 'round';
    const wing = clamp(2.4 + S.ppk * 0.5, 3, 7) * S.dpr;
    for (const [u0, v0, dir, drift, n] of FLOCKS) {
      const span = pack.W + 160;
      const u = ((u0 + dir * t * 7) % span + span) % span - 80, v = v0 + drift * (u - u0) * 0.4 + Math.sin(t * 0.3 + u0) * 6;
      const x = V.x(u), y = V.y(v);
      if (x < -80 || y < -80 || x > canvas.width + 80 || y > canvas.height + 80) continue;
      for (let i = 0; i < n; i++) {
        const row = Math.ceil(i / 2), side = i % 2 ? 1 : -1;
        const bx = x - dir * row * wing * 2.3, by = y + side * row * wing * 1.5 + wing * 5; // тень стаи на земле — чуть ниже
        const fl = Math.sin(t * 7 + i * 1.7) * 0.45;
        for (const [oy, col, lw] of [[0, 'rgba(10,16,24,0.22)', 1.5], [-wing * 5, 'rgba(24,20,18,0.9)', 1.25]]) {
          g.beginPath();
          g.moveTo(bx - wing, by + oy - wing * (0.25 + fl)); g.quadraticCurveTo(bx - wing * 0.4, by + oy - wing * 0.5, bx, by + oy);
          g.quadraticCurveTo(bx + wing * 0.4, by + oy - wing * 0.5, bx + wing, by + oy - wing * (0.25 + fl));
          g.strokeStyle = col; g.lineWidth = lw * S.dpr; g.stroke();
        }
      }
    }
    g.restore();
  }

  // Дым над кровлями мягкими клубами; над сожжённым местом — чёрный столб и отсвет огня
  function smoke(g, V, sec, gs, still) {
    const W = canvas.width, H = canvas.height, light = glowSprite('244,240,232'), dark = glowSprite('34,26,26'); let k = 0;
    const cold = S.season === 'winter', maxR = siteMaxRank({ z: zlevel(), ppk: S.ppk });
    for (const s of pack.sites) {
      if (s.merge || s.rank > Math.min(3, maxR)) continue;
      const st = siteState(s), burnt = st.state === 'burnt';
      if (['abandoned', 'ruin', 'not_yet'].includes(st.state) || (S.fog && fogOf(s.county) !== 'known')) continue;
      const x = V.x(s.u), y = V.y(s.v); if (x < -50 || y < -60 || x > W + 50 || y > H + 90 || ++k > 26) continue;
      const q = gs * (RANK_SCALE[s.rank] || 0.64), n = still ? 2 : burnt ? 7 : 4, base = y - 14 * q;
      if (burnt) { const R = (15 + (still ? 0 : Math.sin(sec * 7 + s.u) * 1.6)) * q; g.globalAlpha = 0.75; g.drawImage(glowSprite('255,110,30'), x - R, y - R * 0.9, R * 2, R * 1.4); }
      for (let i = 0; i < n; i++) {
        const ph = (sec * (burnt ? 0.2 : 0.14) + i / n + (s.u % 1)) % 1, r = (2.2 + ph * (burnt ? 11 : 6)) * q, rise = (burnt ? 34 : 17) * q;
        g.globalAlpha = (burnt ? 0.78 : cold ? 0.62 : 0.42) * Math.sin(Math.PI * Math.min(1, ph * 1.15 + 0.08));
        g.drawImage(burnt ? dark : light, x + (ph * ph * 11 + Math.sin(ph * 5 + i) * 1.2 - 2) * q - r, base - ph * rise - r, r * 2, r * 2);
      }
    }
    g.globalAlpha = 1;
  }

  // Войско: чернильный след пройденного пути (пунктир «шагов») и миниатюра с качающимся стягом.
  const still = (sec) => (reduced || S.light ? 0 : -sec * 7 * S.dpr);
  function army(g, V, a, sec, gs) {
    const tr = a.trail || [];
    if (tr.length >= 4) {
      g.save(); g.lineCap = 'round'; g.lineJoin = 'round';
      g.beginPath(); g.moveTo(V.x(tr[0]), V.y(tr[1]));
      for (let i = 2; i < tr.length; i += 2) g.lineTo(V.x(tr[i]), V.y(tr[i + 1]));
      g.strokeStyle = 'rgba(20,10,6,0.5)'; g.lineWidth = 4 * S.dpr; g.setLineDash([0.1, 7 * S.dpr]); g.lineDashOffset = still(sec); g.stroke();
      g.strokeStyle = a.color || RUBRIC; g.lineWidth = 2.6 * S.dpr;
      g.stroke();
      g.restore();
    }
    if (a.noFigure) return; // стяг и миниатюру рисует слой игры (docs/play/js/mapview.js) в экранных пикселях
    const x = V.x(a.u), y = V.y(a.v);
    const dir = tr.length >= 4 ? (a.u - tr[tr.length - 4] < 0) : false;
    drawArmy(g, x, y, { color: a.color || RUBRIC, scale: gs * 0.95, phase: reduced ? 0.2 : sec * 0.9, flip: dir, label: a.label });
  }

  // «Вписывание» постройки: перо проходит слева направо, чернила ещё влажные (темнее) — затем кэш.
  function inkIn(g, V, t) {
    if (!S.ink.size) return;
    for (const [id, t0] of S.ink) {
      const s = sitesById.get(id); if (!s) { S.ink.delete(id); continue; }
      const p = clamp((t - t0) / 1600, 0, 1);
      const key = vignetteKey(s), f = frame(key); if (!f) continue;
      const sc = glyphScale({ ppk: S.ppk, dpr: S.dpr }) * 1.12 * (RANK_SCALE[s.rank] || 0.64) * (0.92 + 0.07 * (siteState(s).level || 1));
      const x = V.x(s.u), y = V.y(s.v), k = sc / atlas.scale;
      g.save(); g.beginPath(); g.rect(x - f.ax * k, y - f.ay * k, f.w * k * p, f.h * k); g.clip();
      blit(g, key, x, y, sc, 0.4 + 0.6 * p);
      g.restore();
      if (p < 1) {
        // кончик пера
        const px = x - f.ax * k + f.w * k * p, py = y - f.ay * k + f.h * k * (0.4 + 0.3 * Math.sin(p * 20));
        g.beginPath(); g.arc(px, py, 1.6 * S.dpr, 0, 7); g.fillStyle = INK; g.fill();
      } else { S.ink.delete(id); caches.dirty = true; }
    }
  }

  // ---------------------------------------------------------------- кадр

  function covered(V) { // весь ли экран накрыт кэшем при нынешнем виде
    const { W, H } = size(), sc = S.ppk / V.ppk, k = S.ppk * S.dpr, ox = W / 2 - (S.cx - V.cx) * k - V.W * sc / 2, oy = H / 2 - (S.cy - V.cy) * k - V.H * sc / 2;
    return { sc, ox, oy, full: ox <= 0 && oy <= 0 && ox + V.W * sc >= W && oy + V.H * sc >= H };
  }

  function compose(t, moving = false) {
    const { W, H } = size();
    if (!caches.front) { if (!caches.job) rebuild(); if (!caches.front) return; }
    const F = caches.front, V = F.V, c = covered(V), dw = V.W * c.sc, dh = V.H * c.sc, k = S.ppk * S.dpr;
    ctx.setTransform(1, 0, 0, 1, 0, 0); ctx.globalAlpha = 1;
    ctx.imageSmoothingEnabled = true;
    if (!c.full) {
      ctx.fillStyle = S.paint ? DEEP : TABLE; ctx.fillRect(0, 0, W, H);
      if (caches.thumb) ctx.drawImage(caches.thumb.c, W / 2 - S.cx * k, H / 2 - S.cy * k, pack.W * k, pack.H * k);
    }
    // тот же масштаб — кладём пиксель в пиксель: без пересчёта соседей кадр вдвое дешевле
    const same = Math.abs(c.sc - 1) < 1e-4, ox = same ? Math.round(c.ox) : c.ox, oy = same ? Math.round(c.oy) : c.oy;
    ctx.imageSmoothingEnabled = !same;
    if (same) ctx.drawImage(F.flat, ox, oy); else ctx.drawImage(F.flat, ox, oy, dw, dh);
    ctx.imageSmoothingEnabled = true;
    // прибой «дышит»: две фазы линий сменяют друг друга
    if (!S.light && !reduced && !moving) {
      const ph = Math.sin(t / 1000 * Math.PI * 2 / 5.5);
      ctx.globalAlpha = 0.5 * Math.abs(ph); ctx.drawImage(ph > 0 ? F.wa : F.wb, ox, oy, dw, dh); ctx.globalAlpha = 1;
    }
    drawDynamic(ctx, t);
    // смена сезона: старый кадр растворяется
    if (caches.fade) {
      const a = 1 - clamp((performance.now() - caches.fadeT0) / 1400, 0, 1);
      if (a <= 0 || caches.fade.width !== W) caches.fade = null; else { ctx.globalAlpha = a; ctx.drawImage(caches.fade, 0, 0); ctx.globalAlpha = 1; }
    }
  }

  // Кадры: жест, перелёт и переход сезона — на каждый кадр экрана; покой — 30 в секунду; облегчённый режим — 8.
  // Тяжело (долгие кадры подряд) — сами включаем облегчённый режим.
  let lastDraw = 0, lastT = 0;
  function watch(dt) {
    if (!S.autoLight || S.light || dt > 1000 || !caches.front || performance.now() - S.born < 2500) return; // первые секунды занимает сама загрузка
    const f = perf.frames; f.push(dt); if (f.length < 50) return;
    const mid = f.slice().sort((a, b) => a - b)[25]; f.length = 0;
    perf.median = mid; if (mid > 42) S.light = true;
  }
  const active = () => S.want || caches.job || caches.fade || S.ink.size > 0;
  function frameLoop(t) {
    raf = 0; if (!alive) return;
    if (lastT) watch(t - lastT); lastT = t;
    const now = performance.now(), moving = now - S.viewT < 140;
    if (S.want && !caches.job) {
      const c = caches.front && covered(caches.front.V);
      if (!caches.front || !moving || !c.full || c.sc > 2.4) startJob();
    }
    let swapped = false;
    if (caches.job) swapped = runJob(!caches.front ? 60 : moving ? 5 : 11);
    if (caches.front && ((moving || swapped || caches.fade || S.ink.size || S.poke || t - lastDraw >= (S.light ? 120 : 31)) && (!caches.job || caches.job.remote || moving || t - lastDraw > 60))) { S.poke = false; lastDraw = t; compose(t, moving); if (S.onReady) { const f = S.onReady; S.onReady = null; f(); } }
    if ((!reduced || active() || S.poke || moving || !caches.front) && !document.hidden) raf = requestAnimationFrame(frameLoop);
  }
  function kick() { S.poke = true; if (!raf && alive) raf = requestAnimationFrame(frameLoop); }
  const wake = () => { if (!document.hidden) { lastT = 0; kick(); } };
  if (typeof document !== 'undefined') document.addEventListener('visibilitychange', wake);

  // ---------------------------------------------------------------- API

  const api = {
    pack, atlas,
    get view() { return { cx: S.cx, cy: S.cy, ppk: S.ppk, z: zlevel(), season: S.season }; },
    get lastBuildMs() { return caches.ms; },
    get perfRaw() { return perf; },
    get perf() { return { ...perf, light: S.light, job: !!caches.job }; },
    get light() { return S.light; },
    get busy() { return !!(S.want || caches.job || caches.fade); },
    setLight(on) { S.light = !!on; S.autoLight = false; kick(); },
    setCapital(uv) { S.capital = uv || null; kick(); },
    refresh() { measure(); S.want = true; kick(); },
    setView, fitAll, panBy, zoomAt, screenToWorld, worldToScreen,
    async setSeason(season, { animate = true } = {}) {
      S.nextSeason = season;
      if (S.paint) await paintSeason(S.paint, season); else await ensureSeason(pack, season);
      if (season === S.season || S.nextSeason !== season) return;
      S._fadeRequested = animate && !reduced; S.season = season; caches.dirty = true; kick();
    },
    setFog(fog) { S.fog = fog; caches.dirty = true; kick(); },
    setRealmOwners(owners) { S.owners = owners; caches.dirty = true; kick(); },
    // где стоят войска и печати битв: подписи карты обходят эти места или уходят на второй план
    setCrowd(list) { S.crowd = list && list.length ? list : null; caches.dirty = true; kick(); },
    setSelected(cid) { S.selected = cid; caches.dirty = true; kick(); },
    setSiteState(id, st, { inkIn: animateIn = false } = {}) {
      S.siteOverride.set(id, { ...(S.siteOverride.get(id) || {}), ...st }); S.sitesRev = (S.sitesRev || 0) + 1;
      if (animateIn && !reduced) S.ink.set(id, performance.now());
      caches.dirty = true; kick();
    },
    setArmies(list) { S.armies = list || []; kick(); },
    setLabels(on) { S.labelsOn = on; caches.dirty = true; kick(); },
    // «Строгая история» (14 §3.8): прятать объекты класса C («по позднейшим данным»)
    setStrictHistory(on) { S.strictHistory = !!on; caches.dirty = true; kick(); },
    // Якорь сущности игры в км пакета: место (plc.*) → его точка; графство (cty.*) → центр (место ранга ≤ 2
    // этого графства, иначе подпись графства, иначе центр рамки полигона). Для армий и маркеров игры (docs/play).
    anchorOf(id) {
      const s = sitesById.get(id); if (s) return [s.u, s.v];
      const c = countyById.get(id); if (!c) return null;
      const seat = pack.sites.find((x) => x.county === id && x.rank <= 2 && !x.merge);
      if (seat) return [seat.u, seat.v];
      const l = pack.labels.find((x) => x.county === id && x.at); if (l) return [l.at[0], l.at[1]];
      const P = c.polys[0][0]; let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
      for (let i = 0; i < P.length; i += 2) { x0 = Math.min(x0, P[i]); x1 = Math.max(x1, P[i]); y0 = Math.min(y0, P[i + 1]); y1 = Math.max(y1, P[i + 1]); }
      return [(x0 + x1) / 2, (y0 + y1) / 2];
    },
    onView(f) { listeners.add(f); return () => listeners.delete(f); },
    // Попадание: сначала виньетки мест, затем шир по растру counties_id.png.
    hitTest(x, y) {
      const [u, v] = screenToWorld(x, y);
      const V = makeView(canvas.width, canvas.height);
      const sx = x * S.dpr + V.mx, sy = y * S.dpr + V.my;
      const vis = visibleSites(V);
      for (let i = vis.length - 1; i >= 0; i--) {
        const [rx, ry, rw, rh] = vis[i].rect;
        if (sx >= rx + rw * 0.1 && sx <= rx + rw * 0.9 && sy >= ry + rh * 0.2 && sy <= ry + rh) return { type: 'site', id: vis[i].s.id, site: vis[i].s, u, v };
      }
      const m = pack.idmap; const px = pack.manifest.data_px_km;
      if (m && u >= 0 && v >= 0 && u < pack.W && v < pack.H) {
        const i = m.ids[Math.floor(v / px) * m.w + Math.floor(u / px)];
        if (i > 0) { const c = pack.counties[i - 1]; return { type: 'county', id: c.id, county: c, u, v }; }
      }
      return { type: 'none', u, v };
    },
    renderNow() { measure(); caches.job = null; rebuild(); compose(performance.now()); },
    // Собрать кэш по присланному состоянию и отдать картинками (вызывает воркер)
    bake(st) {
      for (const k of ['cx', 'cy', 'ppk', 'dpr', 'season', 'selected', 'labelsOn', 'showFrame', 'strictHistory']) S[k] = st[k];
      if (st.colors) Object.assign(REALM_COLORS, st.colors);
      if ('owners' in st) S.owners = st.owners;
      if ('fog' in st) S.fog = st.fog;
      if ('crowd' in st) S.crowd = st.crowd;
      if (st.sites) S.siteOverride = new Map(st.sites);
      S.ink = new Map(st.ink.map((id) => [id, 0]));
      const V = makeView(st.W, st.H), B = caches.back = sheet(caches.back, V);
      for (const it = buildSteps(B, V); !it.next().done;);
      return { flat: B.flat.transferToImageBitmap(), wa: B.wa.transferToImageBitmap(), wb: B.wb.transferToImageBitmap() };
    },
    // первый кадр собирается кусками, как и всякий следующий: игра не замирает на загрузке
    async ready() { await loadMapFonts(); measure(); S.want = true; const p = new Promise((r) => { S.onReady = r; }); kick(); await p; },
    destroy() { alive = false; cancelAnimationFrame(raf); document.removeEventListener('visibilitychange', wake); listeners.clear(); },
  };
  fitAll();
  return api;
}

// Ввод: перетаскивание, колесо, щипок. Без зависимостей; pointer events.
// drag: { start(x, y) → true, если палец взял объект (тогда карта не двигается), move(x, y), end(x, y, hit), cancel() } —
// перетаскивание стяга войска к графству (19 §3.1); без drag всё как прежде.
export function attachInput(canvas, map, { onTap, drag } = {}) {
  const pts = new Map();
  let last = null, moved = 0, dragging = false;
  canvas.style.touchAction = 'none';
  canvas.addEventListener('pointerdown', (e) => {
    canvas.setPointerCapture(e.pointerId); pts.set(e.pointerId, [e.offsetX, e.offsetY]); moved = 0; last = null;
    if (pts.size === 1 && drag && drag.start(e.offsetX, e.offsetY)) dragging = true;
    else if (dragging && pts.size > 1) { dragging = false; drag.cancel && drag.cancel(); }
  });
  canvas.addEventListener('pointermove', (e) => {
    if (!pts.has(e.pointerId)) return;
    if (dragging) { const p0 = pts.get(e.pointerId); moved += Math.abs(e.offsetX - p0[0]) + Math.abs(e.offsetY - p0[1]); pts.set(e.pointerId, [e.offsetX, e.offsetY]); drag.move(e.offsetX, e.offsetY, moved); return; }
    const prev = pts.get(e.pointerId); pts.set(e.pointerId, [e.offsetX, e.offsetY]);
    if (pts.size === 1) { map.panBy(e.offsetX - prev[0], e.offsetY - prev[1]); moved += Math.abs(e.offsetX - prev[0]) + Math.abs(e.offsetY - prev[1]); }
    else if (pts.size === 2) {
      const [a, b] = [...pts.values()];
      const d = Math.hypot(a[0] - b[0], a[1] - b[1]), c = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2];
      if (last) { map.zoomAt(d / last.d, c[0], c[1]); map.panBy(c[0] - last.c[0], c[1] - last.c[1]); }
      last = { d, c }; moved += 10;
    }
  });
  const up = (e) => {
    if (dragging) {
      dragging = false; pts.delete(e.pointerId); last = null;
      if (moved < 10) { drag.cancel && drag.cancel(); if (onTap) onTap(map.hitTest(e.offsetX, e.offsetY), e); }
      else drag.end(e.offsetX, e.offsetY, map.hitTest(e.offsetX, e.offsetY));
      return;
    }
    if (pts.size === 1 && moved < 6 && onTap) onTap(map.hitTest(e.offsetX, e.offsetY), e);
    pts.delete(e.pointerId); last = null;
  };
  canvas.addEventListener('pointerup', up); canvas.addEventListener('pointercancel', up);
  canvas.addEventListener('wheel', (e) => { e.preventDefault(); map.zoomAt(Math.exp(-e.deltaY * 0.0015), e.offsetX, e.offsetY); }, { passive: false });
}
