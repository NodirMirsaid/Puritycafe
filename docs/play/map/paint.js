// Живописная подложка карты («Живой мир»): суша и море пишутся в браузере из данных пакета — отмывка рельефа
// (hillshade.png), расстояние до берега (coast_sdf.png), болота и разливы (watermask.png), высоты холмов и
// положение деревьев (relief.json, vegetation.json). Один раз на сезон, полосами, чтобы не подвешивать телефон.
// Результат — два холста в разрешении данных пакета: land (суша с запасом за берег) и sea (вдвое мельче, море гладкое).
// Берег режется вектором (landPath), поэтому край суши чёткий на любом приближении.

import { loadImage } from './pack.js';
import { rng } from './glyphs.js';

const clamp = (x, a, b) => (x < a ? a : x > b ? b : x);
const smooth = (t) => { t = clamp(t, 0, 1); return t * t * (3 - 2 * t); };

function canvasOf(w, h) { const c = document.createElement('canvas'); c.width = w; c.height = h; return c; }
function channel(img, w, h, ch) {
  const c = canvasOf(w, h), g = c.getContext('2d', { willReadFrequently: true });
  g.drawImage(img, 0, 0, w, h);
  const d = g.getImageData(0, 0, w, h).data, out = new Uint8Array(w * h);
  for (let i = 0, j = ch; i < out.length; i++, j += 4) out[i] = d[j];
  return out;
}

// Мягкое пятно для «полей» (нагорья, лесная тень): один спрайт, дальше drawImage — быстрее градиента на каждый знак.
function blobSprite(size = 24) {
  const c = canvasOf(size, size), g = c.getContext('2d');
  const gr = g.createRadialGradient(size / 2, size / 2, 0, size / 2, size / 2, size / 2);
  gr.addColorStop(0, 'rgba(255,255,255,1)'); gr.addColorStop(0.55, 'rgba(255,255,255,0.45)'); gr.addColorStop(1, 'rgba(255,255,255,0)');
  g.fillStyle = gr; g.fillRect(0, 0, size, size);
  return c;
}

// Плавный шум: мелкая случайная сетка, растянутая сглаживанием, две октавы.
function noiseField(w, h, seed) {
  const r = rng(seed), out = canvasOf(w, h), g = out.getContext('2d', { willReadFrequently: true });
  g.fillStyle = '#808080'; g.fillRect(0, 0, w, h);
  for (const [n, a] of [[14, 1], [46, 0.5], [130, 0.28]]) {
    const m = Math.max(2, Math.round(n * h / w)), c = canvasOf(n, m), cg = c.getContext('2d');
    const im = cg.createImageData(n, m);
    for (let i = 0; i < n * m; i++) { const v = (r() * 255) | 0; im.data[i * 4] = im.data[i * 4 + 1] = im.data[i * 4 + 2] = v; im.data[i * 4 + 3] = 255; }
    cg.putImageData(im, 0, 0);
    g.globalAlpha = a; g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
    g.drawImage(c, 0, 0, w, h);
  }
  const d = g.getImageData(0, 0, w, h).data, f = new Uint8Array(w * h);
  for (let i = 0; i < f.length; i++) f[i] = d[i * 4];
  return f;
}

/** Загрузить растры пакета и собрать поля. Возвращает null, если чего-то нет (тогда рендерер берёт прежнюю подложку). */
export async function loadPaintData(pack) {
  if (typeof document === 'undefined') return null;
  try {
    const [shadeI, sdfI, maskI] = await Promise.all(['hillshade.png', 'coast_sdf.png', 'watermask.png'].map((n) => loadImage(new URL(n, pack.base))));
    const w = sdfI.width, h = sdfI.height;
    const P = { w, h, pxk: w / pack.W };
    P.sdf = channel(sdfI, w, h, 0);
    P.shade = channel(shadeI, w, h, 0);
    {
      const c = canvasOf(w, h), g = c.getContext('2d', { willReadFrequently: true });
      g.drawImage(maskI, 0, 0, w, h);
      const d = g.getImageData(0, 0, w, h).data;
      P.marsh = new Uint8Array(w * h); P.flood = new Uint8Array(w * h);
      for (let i = 0; i < w * h; i++) { P.marsh[i] = d[i * 4 + 2]; P.flood[i] = d[i * 4 + 3]; }
    }
    // поля в разрешении данных: нагорья (по высоте знаков холмов) и лесная тень (по деревьям)
    const fw = P.fw = w, fh = P.fh = h, fk = fw / pack.W;
    const blob = blobSprite();
    const field = (draw) => {
      const c = canvasOf(fw, fh), g = c.getContext('2d', { willReadFrequently: true });
      g.fillStyle = '#000'; g.fillRect(0, 0, fw, fh);
      draw(g);
      const d = g.getImageData(0, 0, fw, fh).data, f = new Uint8Array(fw * fh);
      for (let i = 0; i < f.length; i++) f[i] = d[i * 4];
      return f;
    };
    P.up = field((g) => {
      for (const hl of pack.hills) {
        const a = clamp(((hl.h || 0) - 70) / 420, 0, 1); if (a <= 0.02) continue;
        const r = (7 + 9 * (hl.s || 0.5)) * fk;
        g.globalAlpha = a * 0.34; g.drawImage(blob, hl.u * fk - r, hl.v * fk - r, r * 2, r * 2);
      }
    });
    P.wood = field((g) => {
      g.globalAlpha = 0.5;
      for (const t of pack.trees) { const r = 3.1 * fk; g.drawImage(blob, t.u * fk - r, t.v * fk - r, r * 2, r * 2); }
    });
    P.noise = noiseField(fw, fh, 867);
    P.landPath = buildLandPath(pack, P);
    P.layers = new Map(); P.jobs = new Map();
    return P;
  } catch (e) {
    console.warn('map paint: растры пакета не загрузились, остаётся прежняя подложка', e && e.message);
    return null;
  }
}

// Берег пакета — ломаные; большие массивы суши обрезаны рамкой листа и не замкнуты. Замыкаем по рамке той стороной,
// где углы листа — суша (по coast_sdf): тогда сушу можно залить и обрезать вектором.
function buildLandPath(pack, P) {
  const W = pack.W, H = pack.H, path = new Path2D(), e = 1.6;
  const isLand = (u, v) => P.sdf[clamp(Math.round(v * P.pxk), 0, P.h - 1) * P.w + clamp(Math.round(u * P.pxk), 0, P.w - 1)] < 128;
  // положение точки на рамке по часовой стрелке от левого верхнего угла: 0…4
  const per = (x, y) => (y <= e ? x / W : x >= W - e ? 1 + y / H : y >= H - e ? 2 + (W - x) / W : x <= e ? 3 + (H - y) / H : null);
  const corner = [[0, 0], [W, 0], [W, H], [0, H]];
  const walk = (a, b, dir) => { // углы рамки между a и b при обходе по (dir=1) или против часовой
    const out = []; let t = a;
    for (let k = 0; k < 4; k++) {
      const next = dir > 0 ? Math.floor(t + 1e-9) + 1 : Math.ceil(t - 1e-9) - 1;
      const span = dir > 0 ? ((b - t) % 4 + 4) % 4 : ((t - b) % 4 + 4) % 4;
      const step = dir > 0 ? next - t : t - next;
      if (step >= span - 1e-9) break;
      out.push(((next % 4) + 4) % 4); t = next;
    }
    return out;
  };
  for (const r of pack.coast) {
    const p = r.pts, n = p.length; if (n < 6) continue;
    path.moveTo(p[0], p[1]);
    for (let i = 2; i < n; i += 2) path.lineTo(p[i], p[i + 1]);
    const closed = Math.abs(p[0] - p[n - 2]) < 0.02 && Math.abs(p[1] - p[n - 1]) < 0.02;
    if (!closed) {
      const a = per(p[n - 2], p[n - 1]), b = per(p[0], p[1]);
      if (a != null && b != null) {
        const cw = walk(a, b, 1), ccw = walk(a, b, -1);
        const ok = (cs) => cs.every((c) => isLand(corner[c][0] + (corner[c][0] ? -2 : 2), corner[c][1] + (corner[c][1] ? -2 : 2)));
        let use = ok(cw) && ok(ccw) ? (cw.length <= ccw.length ? cw : ccw) : ok(cw) ? cw : ok(ccw) ? ccw : (cw.length <= ccw.length ? cw : ccw);
        // за рамку с запасом, чтобы край суши не просвечивал у каймы
        for (const c of use) path.lineTo(corner[c][0] + (corner[c][0] ? 4 : -4), corner[c][1] + (corner[c][1] ? 4 : -4));
      }
    }
    path.closePath();
  }
  return path;
}

// Палитры сезонов: [низина-луг, низина-пашня, нагорье, вершины, лес, болото, песок берега], море: [мель, середина, глубь].
const PAL = {
  spring: { a: [126, 158, 84], b: [164, 170, 100], up: [150, 138, 92], top: [150, 142, 124], wood: [62, 108, 60], marsh: [92, 128, 104], sand: [214, 200, 146], sea: [[86, 158, 160], [30, 92, 112], [15, 50, 74]], snow: 0 },
  summer: { a: [124, 148, 76], b: [172, 164, 92], up: [156, 132, 86], top: [142, 130, 112], wood: [48, 88, 52], marsh: [88, 120, 92], sand: [220, 202, 144], sea: [[80, 160, 166], [26, 90, 114], [13, 48, 76]], snow: 0 },
  autumn: { a: [156, 142, 72], b: [190, 154, 80], up: [150, 116, 78], top: [136, 118, 104], wood: [136, 82, 40], marsh: [112, 116, 82], sand: [214, 194, 140], sea: [[78, 142, 150], [28, 82, 104], [14, 44, 68]], snow: 0 },
  winter: { a: [120, 136, 100], b: [156, 154, 114], up: [150, 150, 132], top: [190, 198, 206], wood: [64, 84, 70], marsh: [108, 128, 124], sand: [204, 198, 168], sea: [[84, 134, 148], [28, 70, 96], [12, 36, 60]], snow: 1 },
};

const tick = () => new Promise((res) => setTimeout(res, 0));

/** Написать слои сезона (кэш в P.layers). Полосами по 96 строк; между полосами отдаём управление. */
export function paintSeason(P, season) {
  if (P.layers.has(season)) return Promise.resolve(P.layers.get(season));
  if (P.jobs.has(season)) return P.jobs.get(season);
  const job = (async () => {
    const pal = PAL[season] || PAL.summer;
    const { w, h, fw, fh, sdf, shade, marsh, flood, up, wood, noise } = P;
    const land = canvasOf(w, h), lg = land.getContext('2d');
    const BAND = 96;
    for (let y0 = 0; y0 < h; y0 += BAND) {
      const rows = Math.min(BAND, h - y0), im = lg.createImageData(w, rows), d = im.data;
      for (let yy = 0; yy < rows; yy++) {
        const y = y0 + yy, fy = y * fw;
        for (let x = 0; x < w; x++) {
          const i = y * w + x, sd = sdf[i];
          if (sd > 142) continue; // открытое море: слой суши прозрачен
          const fi = fy + x;
          const U = up[fi] / 255, T = Math.min(1, wood[fi] / 170), N = (noise[fi] - 128) / 128;
          const grain = (((i * 2654435761) >>> 24) - 128) / 128;
          // низина: луг ↔ пашня по шуму
          const m = smooth(0.5 + N * 1.6);
          let r = pal.a[0] + (pal.b[0] - pal.a[0]) * m, g = pal.a[1] + (pal.b[1] - pal.a[1]) * m, b = pal.a[2] + (pal.b[2] - pal.a[2]) * m;
          // нагорья и вершины
          const u1 = smooth(U * 1.5), u2 = smooth((U - 0.55) / 0.4);
          r += (pal.up[0] - r) * u1; g += (pal.up[1] - g) * u1; b += (pal.up[2] - b) * u1;
          r += (pal.top[0] - r) * u2; g += (pal.top[1] - g) * u2; b += (pal.top[2] - b) * u2;
          // лесная тень под кронами
          const t1 = smooth(T) * (pal.snow ? 0.46 : 0.78);
          r += (pal.wood[0] - r) * t1; g += (pal.wood[1] - g) * t1; b += (pal.wood[2] - b) * t1;
          // болота; весной — разлив
          const mr = marsh[i] / 255 * 0.7;
          if (mr > 0) { r += (pal.marsh[0] - r) * mr; g += (pal.marsh[1] - g) * mr; b += (pal.marsh[2] - b) * mr; }
          if (season === 'spring' && flood[i] > 8) { const f = flood[i] / 255 * 0.5; r += (96 - r) * f; g += (150 - g) * f; b += (160 - b) * f; }
          // прибрежная полоса: песок и светлая кромка
          if (sd > 110) { const s = smooth((sd - 110) / 18) * 0.42 * (1 - t1); r += (pal.sand[0] - r) * s; g += (pal.sand[1] - g) * s; b += (pal.sand[2] - b) * s; }
          // свет и тень рельефа: тень холодная, свет тёплый
          const sh = (shade[i] - 180) * 1.25;
          if (sh < 0) { const k = Math.max(0.34, 1 + sh / 118); r *= k; g *= k; b = b * k + (1 - k) * 34; }
          else { const k = Math.min(1, sh / 60); r += (255 - r) * k * 0.42; g += (250 - g) * k * 0.38; b += (226 - b) * k * 0.26; }
          // зимой снег ложится на светлые склоны и вершины
          if (pal.snow) { const sn = clamp(-0.3 + U * 1.15 + Math.max(0, sh) / 200 + N * 0.14, 0, 0.66) * (1 - t1 * 0.6); r += (228 - r) * sn; g += (234 - g) * sn; b += (242 - b) * sn; }
          const gn = 1 + grain * 0.035 + N * 0.05;
          const o = (yy * w + x) * 4;
          d[o] = clamp(r * gn, 0, 255); d[o + 1] = clamp(g * gn, 0, 255); d[o + 2] = clamp(b * gn, 0, 255); d[o + 3] = 255;
        }
      }
      lg.putImageData(im, 0, y0);
      await tick();
    }
    // море: вдвое мельче — оно гладкое
    const sw = w >> 1, sh2 = h >> 1;
    const sea = canvasOf(sw, sh2), sg = sea.getContext('2d');
    const im = sg.createImageData(sw, sh2), d = im.data, S0 = pal.sea[0], S1 = pal.sea[1], S2 = pal.sea[2];
    for (let y = 0; y < sh2; y++) {
      const ey = Math.min(y, sh2 - 1 - y) / sh2;
      for (let x = 0; x < sw; x++) {
        const fi = y * sw + x, si = Math.min(h - 1, y * 2) * w + Math.min(w - 1, x * 2), sd = sdf[si];
        const t = clamp((sd - 124) / 131, 0, 1), N = (noise[si] - 128) / 128;
        const a = smooth(t * 3.2), c = smooth((t - 0.22) / 0.78 + N * 0.18);
        let r = S0[0] + (S1[0] - S0[0]) * a, g = S0[1] + (S1[1] - S0[1]) * a, b = S0[2] + (S1[2] - S0[2]) * a;
        r += (S2[0] - r) * c; g += (S2[1] - g) * c; b += (S2[2] - b) * c;
        // к краям листа море темнее: взгляд держится на островах
        const ex = Math.min(x, sw - 1 - x) / sw, edge = 1 - 0.3 * (1 - smooth(Math.min(ex, ey) * 5));
        const k = edge * (1 + N * 0.09);
        const o = fi * 4;
        d[o] = clamp(r * k, 0, 255); d[o + 1] = clamp(g * k, 0, 255); d[o + 2] = clamp(b * k, 0, 255); d[o + 3] = 255;
      }
    }
    sg.putImageData(im, 0, 0);
    const L = { land, sea };
    // держим два последних сезона: смена сезона туда-обратно без пересчёта, память не растёт
    if (P.layers.size >= 2) P.layers.delete(P.layers.keys().next().value);
    P.layers.set(season, L); P.jobs.delete(season);
    return L;
  })();
  P.jobs.set(season, job);
  return job;
}
