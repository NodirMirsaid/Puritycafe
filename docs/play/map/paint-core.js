// Живописец карты: из растров пакета (отмывка рельефа, расстояние до берега, болота) и положения холмов с деревьями
// пишет сушу и море сезона мазками масляной кисти. Не знает ни о document, ни о рендерере, поэтому работает и в
// воркере (paint-worker.js), и — запасным путём — в главном потоке кусками. Берег здесь не режется: край суши чёткой
// линией обрезает рендерер (landPath), сюда входит запас за берег.

const clamp = (x, a, b) => (x < a ? a : x > b ? b : x);
const smooth = (t) => { t = clamp(t, 0, 1); return t * t * (3 - 2 * t); };

export function rng(seed) {
  let a = seed >>> 0;
  return () => { a = (a + 0x6D2B79F5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}

export function canvasOf(w, h) {
  w = Math.max(1, w | 0); h = Math.max(1, h | 0);
  if (typeof document === 'undefined') return new OffscreenCanvas(w, h);
  const c = document.createElement('canvas'); c.width = w; c.height = h; return c;
}
const ctxOf = (c, read) => c.getContext('2d', read ? { willReadFrequently: true } : undefined);

function channels(img, w, h, list) {
  const g = ctxOf(canvasOf(w, h), true);
  g.drawImage(img, 0, 0, w, h);
  const d = g.getImageData(0, 0, w, h).data;
  return list.map((ch) => { const out = new Uint8Array(w * h); for (let i = 0, j = ch; i < out.length; i++, j += 4) out[i] = d[j]; return out; });
}

// Плавный шум: случайные сетки разной частоты, растянутые сглаживанием.
function noiseField(w, h, seed, octaves) {
  const r = rng(seed), g = ctxOf(canvasOf(w, h), true);
  g.fillStyle = '#808080'; g.fillRect(0, 0, w, h);
  g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
  for (const [n, a] of octaves) {
    const m = Math.max(2, Math.round(n * h / w)), c = canvasOf(n, m), cg = ctxOf(c), im = cg.createImageData(n, m);
    for (let i = 0; i < n * m; i++) { const v = (r() * 255) | 0; im.data[i * 4] = im.data[i * 4 + 1] = im.data[i * 4 + 2] = v; im.data[i * 4 + 3] = 255; }
    cg.putImageData(im, 0, 0);
    g.globalAlpha = a; g.drawImage(c, 0, 0, w, h);
  }
  const d = g.getImageData(0, 0, w, h).data, f = new Uint8Array(w * h);
  for (let i = 0; i < f.length; i++) f[i] = d[i * 4];
  return f;
}

/**
 * Поля живописца. src: { shade, sdf, mask — картинки; W — ширина кадра в км; hills: Float32Array [u,v,h,s,…];
 * trees: Float32Array [u,v,…]; brush, brushSea — фактуры кисти (картинки) или null }. breath — передышка между кусками.
 */
export async function buildFields(src, breath) {
  const w = src.sdf.width, h = src.sdf.height, fk = w / src.W;
  const P = { w, h, pxk: fk };
  [P.sdf] = channels(src.sdf, w, h, [0]); await breath();
  [P.shade] = channels(src.shade, w, h, [0]); await breath();
  [P.marsh, P.flood] = channels(src.mask, w, h, [2, 3]); await breath();
  const blob = canvasOf(24, 24);
  { const g = ctxOf(blob), gr = g.createRadialGradient(12, 12, 0, 12, 12, 12);
    gr.addColorStop(0, 'rgba(255,255,255,1)'); gr.addColorStop(0.55, 'rgba(255,255,255,0.45)'); gr.addColorStop(1, 'rgba(255,255,255,0)');
    g.fillStyle = gr; g.fillRect(0, 0, 24, 24); }
  const field = async (draw) => {
    const g = ctxOf(canvasOf(w, h), true); g.fillStyle = '#000'; g.fillRect(0, 0, w, h);
    await draw(g);
    const d = g.getImageData(0, 0, w, h).data, f = new Uint8Array(w * h);
    for (let i = 0; i < f.length; i++) f[i] = d[i * 4];
    return f;
  };
  P.up = await field(async (g) => {
    const H = src.hills;
    for (let i = 0; i < H.length; i += 4) {
      const a = clamp((H[i + 2] - 70) / 420, 0, 1); if (a <= 0.02) continue;
      const r = (7 + 9 * H[i + 3]) * fk;
      g.globalAlpha = a * 0.34; g.drawImage(blob, H[i] * fk - r, H[i + 1] * fk - r, r * 2, r * 2);
      if (i % 4000 === 0) await breath();
    }
  }); await breath();
  P.wood = await field(async (g) => {
    const T = src.trees, r = 3.3 * fk; g.globalAlpha = 0.5;
    for (let i = 0; i < T.length; i += 2) { g.drawImage(blob, T[i] * fk - r, T[i + 1] * fk - r, r * 2, r * 2); if (i % 4000 === 0) await breath(); }
  }); await breath();
  P.noise = noiseField(w, h, 867, [[14, 1], [46, 0.5], [130, 0.28]]); await breath();
  P.quilt = noiseField(w, h, 871, [[70, 1], [190, 0.5]]); await breath();
  P.brush = src.brush ? grainOf(src.brush, 512) : null;
  P.brushSea = src.brushSea ? grainOf(src.brushSea, 512) : null;
  return P;
}

// Фактура настоящей кисти → серый рельеф мазка вокруг середины (128): цвет картины уходит, остаётся ход щетины.
// Плитка складывается зеркально вдвое, чтобы края сходились.
function grainOf(img, n) {
  const c = canvasOf(n, n), g = ctxOf(c, true);
  const s = Math.min(img.width, img.height);
  g.drawImage(img, (img.width - s) / 2, (img.height - s) / 2, s, s, 0, 0, n, n);
  const lowC = canvasOf(24, 24), lg = ctxOf(lowC, true); lg.imageSmoothingQuality = 'high'; lg.drawImage(c, 0, 0, 24, 24);
  const upC = canvasOf(n, n), ug = ctxOf(upC, true); ug.imageSmoothingQuality = 'high'; ug.drawImage(lowC, 0, 0, n, n);
  const im = g.getImageData(0, 0, n, n), d = im.data, l = ug.getImageData(0, 0, n, n).data;
  for (let i = 0; i < d.length; i += 4) {
    const a = d[i] * 0.3 + d[i + 1] * 0.59 + d[i + 2] * 0.11, b = l[i] * 0.3 + l[i + 1] * 0.59 + l[i + 2] * 0.11;
    d[i] = d[i + 1] = d[i + 2] = clamp(128 + (a - b) * 2.1, 0, 255); d[i + 3] = 255;
  }
  g.putImageData(im, 0, 0);
  const t = canvasOf(n * 2, n * 2), tg = ctxOf(t);
  for (const [sx, sy] of [[1, 1], [-1, 1], [1, -1], [-1, -1]]) { tg.save(); tg.translate(sx < 0 ? n * 2 : 0, sy < 0 ? n * 2 : 0); tg.scale(sx, sy); tg.drawImage(c, 0, 0); tg.restore(); }
  return t;
}

/** Плитка фактуры 512×512 для крупных планов: ход щетины вокруг серого, края сходятся. Есть кисть с картины — берём её. */
export function grainTile(brush) {
  const n = 512, c = canvasOf(n, n), g = ctxOf(c), r = rng(5021);
  g.fillStyle = '#808080'; g.fillRect(0, 0, n, n);
  if (brush) { // рельеф мазка усиливаем вокруг серого: плитка с картины нарочно тихая
    g.drawImage(brush, 0, 0, n, n); const im = g.getImageData(0, 0, n, n), d = im.data;
    for (let i = 0; i < d.length; i += 4) d[i] = d[i + 1] = d[i + 2] = clamp(128 + ((d[i] + d[i + 1] + d[i + 2]) / 3 - 128) * 1.7, 0, 255);
    g.putImageData(im, 0, 0); return c;
  }
  g.lineCap = 'round';
  for (let i = 0; i < 5200; i++) {
    const x = r() * n, y = r() * n, a = -0.5 + Math.sin(x / n * 6.283) * 0.5 + Math.cos(y / n * 6.283) * 0.6 + (r() - 0.5) * 0.5, L = 7 + r() * 20, v = 128 + (r() - 0.5) * 120;
    g.globalAlpha = 0.34; g.lineWidth = 1 + r() * 3.4; g.strokeStyle = `rgb(${v | 0},${v | 0},${v | 0})`;
    const dx = Math.cos(a) * L / 2, dy = Math.sin(a) * L / 2;
    for (const ox of x < 30 ? [0, n] : x > n - 30 ? [0, -n] : [0]) for (const oy of y < 30 ? [0, n] : y > n - 30 ? [0, -n] : [0]) {
      g.beginPath(); g.moveTo(x - dx + ox, y - dy + oy); g.quadraticCurveTo(x + ox + dy * 0.2, y + oy - dx * 0.2, x + dx + ox, y + dy + oy); g.stroke();
    }
  }
  return c;
}

// ── Палитры сезонов ─────────────────────────────────────────────────────────────────────────────────────────────
// Взяты с картин игры: золотой низкий свет, сине-зелёная тень, свежая зелень стройки, золото жатвы, иней на склоне.
// low — низины (луг, нива, пар), up — нагорья, top — вершины, wood — лес (тень, середина, блик), marsh, sand;
// lit/shd — чем пишется свет и чем тень; sea — мель, середина, глубь, пучина; glint — гребень волны.
export const PAL = {
  spring: {
    low: [[92, 158, 58], [142, 186, 76], [170, 142, 92]], up: [132, 140, 76], top: [158, 146, 122],
    wood: [[18, 66, 44], [52, 112, 52], [150, 182, 82]], marsh: [78, 142, 118], sand: [240, 214, 150],
    lit: [255, 236, 158], shd: [14, 54, 66], sea: [[104, 206, 190], [26, 134, 142], [10, 82, 100], [6, 50, 68]], glint: [222, 250, 230], sun: 0.8, snow: 0,
  },
  summer: {
    low: [[104, 138, 44], [232, 184, 70], [198, 160, 62]], up: [136, 128, 64], top: [140, 108, 112],
    wood: [[12, 48, 34], [34, 84, 42], [122, 144, 56]], marsh: [66, 124, 92], sand: [246, 216, 146],
    lit: [255, 222, 136], shd: [14, 42, 54], sea: [[100, 208, 194], [20, 128, 140], [8, 76, 96], [5, 44, 64]], glint: [255, 238, 190], sun: 1, snow: 0,
  },
  autumn: {
    low: [[162, 130, 50], [206, 142, 54], [132, 88, 48]], up: [150, 90, 46], top: [132, 94, 82],
    wood: [[74, 28, 20], [164, 66, 24], [240, 160, 52]], marsh: [118, 116, 70], sand: [238, 198, 132],
    lit: [255, 208, 118], shd: [38, 30, 54], sea: [[108, 188, 172], [28, 112, 124], [11, 66, 84], [7, 38, 54]], glint: [255, 216, 156], sun: 1.15, snow: 0,
  },
  // снег холодный, с синевой в тени; ни одна краска не уходит в красное — иначе под краской державы он сиреневеет
  winter: {
    low: [[200, 226, 246], [240, 250, 255], [208, 200, 168]], up: [186, 215, 236], top: [238, 250, 255],
    wood: [[20, 54, 82], [56, 98, 126], [234, 247, 255]], marsh: [126, 178, 200], sand: [222, 204, 160],
    lit: [252, 240, 208], shd: [30, 98, 150], sea: [[112, 190, 198], [24, 108, 134], [9, 62, 92], [6, 36, 60]], glint: [255, 230, 186], sun: 1.1, snow: 1,
  },
};

/** Написать сезон. Возвращает { land, sea } — холсты (в воркере OffscreenCanvas). scale — детальность суши к растру. */
export async function paintLayers(P, season, scale, breath) {
  const pal = PAL[season] || PAL.summer;
  const { w, h, sdf, shade, marsh, flood, up, wood, noise, quilt } = P;
  // 1) подмалёвок: цвет и свет в разрешении данных
  const under = canvasOf(w, h), ug = ctxOf(under, true), BAND = 64;
  const col = P._col && P._col.length === w * h * 3 ? P._col : (P._col = new Uint8Array(w * h * 3));
  const [L0, L1, L2] = pal.low, [W0, W1, W2] = pal.wood;
  for (let y0 = 0; y0 < h; y0 += BAND) {
    const rows = Math.min(BAND, h - y0), im = ug.createImageData(w, rows), d = im.data;
    for (let yy = 0; yy < rows; yy++) {
      const y = y0 + yy;
      for (let x = 0; x < w; x++) {
        const i = y * w + x, sd = sdf[i]; if (sd > 146) continue;
        const U = up[i] / 255, T = Math.min(1, wood[i] / 165), N = (noise[i] - 128) / 128, Q = (quilt[i] - 128) / 128;
        // низина: луг, нива и пар лоскутами
        const m = smooth(0.5 + N * 1.1 + Q * 1.3), f = smooth((Q * 1.5 - N * 0.9 - 0.12) * 2.2);
        let r = L0[0] + (L1[0] - L0[0]) * m, g = L0[1] + (L1[1] - L0[1]) * m, b = L0[2] + (L1[2] - L0[2]) * m;
        // зимой жухлая трава проступает сквозь снег: на юге больше, на севере и в горах почти нет
        const fk = pal.snow ? smooth(f * 0.95 + (y / h - 0.86) * 0.9) * 0.6 * (1 - smooth(U * 1.9)) : f * 0.6;
        r += (L2[0] - r) * fk; g += (L2[1] - g) * fk; b += (L2[2] - b) * fk;
        const u1 = smooth(U * 1.5), u2 = smooth((U - 0.5) / 0.42);
        r += (pal.up[0] - r) * u1; g += (pal.up[1] - g) * u1; b += (pal.up[2] - b) * u1;
        r += (pal.top[0] - r) * u2; g += (pal.top[1] - g) * u2; b += (pal.top[2] - b) * u2;
        const mr = marsh[i] / 255 * 0.75;
        if (mr > 0) { r += (pal.marsh[0] - r) * mr; g += (pal.marsh[1] - g) * mr; b += (pal.marsh[2] - b) * mr; }
        if (season === 'spring' && flood[i] > 8) { const q = flood[i] / 255 * 0.55; r += (92 - r) * q; g += (176 - g) * q; b += (186 - b) * q; }
        const t1 = smooth(T * 1.1) * (pal.snow ? 0.62 : 0.86);
        if (t1 > 0) { const k = clamp(0.35 + Q * 0.8, 0, 1); r += (W0[0] + (W1[0] - W0[0]) * k - r) * t1; g += (W0[1] + (W1[1] - W0[1]) * k - g) * t1; b += (W0[2] + (W1[2] - W0[2]) * k - b) * t1; }
        if (sd > 112) { const s = smooth((sd - 112) / 16) * 0.55 * (1 - t1); r += (pal.sand[0] - r) * s; g += (pal.sand[1] - g) * s; b += (pal.sand[2] - b) * s; }
        // свет: крупная форма нагорий (склон к северо-западу светел) и мелкий рельеф отмывки
        const x4 = x < w - 5 ? 5 : 0, y4 = y < h - 5 ? 5 * w : 0, xm = x > 5 ? 5 : 0, ym = y > 5 ? 5 * w : 0;
        const big = (up[i + x4 + y4] - up[i - xm - ym]) / 255;
        const sh = clamp((shade[i] - 180) / (shade[i] < 180 ? 34 : 20) + big * 1.7 + 0.04, -1.5, 1.4);
        if (sh < 0) {
          const k = Math.min(0.88, -sh * (pal.snow ? 0.8 : 0.72)); // тень прозрачная и цветная, не серая
          r += (pal.shd[0] + r * 0.18 - r) * k; g += (pal.shd[1] + g * 0.2 - g) * k; b += (pal.shd[2] + b * 0.2 - b) * k;
        } else { const k = Math.min(0.72, sh * 0.62); r += (pal.lit[0] - r) * k; g += (pal.lit[1] - g) * k; b += (pal.lit[2] - b) * k * 0.9; }
        // крупный свет: солнце с запада греет край земли, восток и низины уходят в глубокий тон
        const gn = (pal.snow ? 0.94 : 0.97) + N * 0.1 + (0.5 - x / w) * 0.12;
        r = clamp(r * gn, 0, 255); g = clamp(g * gn, 0, 255); b = clamp(b * gn, 0, 255);
        const o = (yy * w + x) * 4, c = i * 3;
        d[o] = r; d[o + 1] = g; d[o + 2] = b; d[o + 3] = 255; col[c] = r; col[c + 1] = g; col[c + 2] = b;
      }
    }
    ug.putImageData(im, 0, y0);
    await breath();
  }
  // 2) мазки: кисть идёт вдоль склонов, цвет берёт с подмалёвка и чуть уводит в тепло или холод
  const lw = Math.round(w * scale), lh = Math.round(h * scale), land = canvasOf(lw, lh), lg = ctxOf(land);
  lg.imageSmoothingEnabled = true; lg.imageSmoothingQuality = 'high'; lg.drawImage(under, 0, 0, lw, lh);
  under.width = under.height = 1;
  const r = rng(867001); lg.lineCap = 'round';
  const dirAt = (x, y, i) => {
    const s = 6, gx = (x > s && x < w - s ? up[i + s] - up[i - s] : 0), gy = (y > s && y < h - s ? up[i + s * w] - up[i - s * w] : 0);
    const flat = 60 / (60 + gx * gx + gy * gy), a = Math.atan2(gx, -gy);
    // к берегу кисть ложится вдоль линии воды
    if (sdf[i] > 108 && x > s && x < w - s && y > s && y < h - s) { const sx = sdf[i + s] - sdf[i - s], sy = sdf[i + s * w] - sdf[i - s * w]; if (Math.abs(sx) + Math.abs(sy) > 6) return Math.atan2(sx, -sy); }
    return a * (1 - flat) + (((noise[i] - 128) / 128) * 1.6 - 0.35) * flat;
  };
  const pass = async (step, wd, len, alpha, jit, ridge) => {
    let n = 0;
    for (let y = step / 2; y < h; y += step) {
      for (let x = step / 2; x < w; x += step) {
        const px = clamp(Math.round(x + (r() - 0.5) * step * 1.3), 0, w - 1), py = clamp(Math.round(y + (r() - 0.5) * step * 1.3), 0, h - 1), i = py * w + px;
        const q = r(), q2 = r(), q3 = r();
        if (sdf[i] > 140) continue;
        const c = i * 3, v = 1 + (q - 0.5) * jit, warm = (q2 - 0.5) * jit * (pal.snow ? 26 : 60), a = dirAt(px, py, i) + (q3 - 0.5) * 0.5;
        const T = wood[i] / 255, L = len * (0.6 + q * 0.8) * scale * (T > 0.4 ? 0.55 : 1), W = wd * (0.7 + q3 * 0.6) * scale;
        const dx = Math.cos(a) * L / 2, dy = Math.sin(a) * L / 2, X = px * scale, Y = py * scale;
        const cr = clamp(col[c] * v + warm, 0, 255) | 0, cg = clamp(col[c + 1] * v + warm * 0.25, 0, 255) | 0, cb = clamp(col[c + 2] * v - warm * 0.7, 0, 255) | 0;
        lg.globalAlpha = alpha; lg.lineWidth = W; lg.strokeStyle = `rgb(${cr},${cg},${cb})`;
        lg.beginPath(); lg.moveTo(X - dx, Y - dy); lg.quadraticCurveTo(X + dy * 0.18, Y - dx * 0.18, X + dx, Y + dy); lg.stroke();
        if (ridge && q2 > 0.45) { // гребень густой краски ловит свет с северо-запада
          const nx = -Math.abs(Math.sin(a)) * W * 0.32, ny = -Math.abs(Math.cos(a)) * W * 0.32;
          lg.globalAlpha = ridge; lg.lineWidth = W * 0.3; lg.strokeStyle = `rgb(${Math.min(255, cr + 46)},${Math.min(255, cg + 42)},${Math.min(255, cb + 26)})`;
          lg.beginPath(); lg.moveTo(X - dx * 0.8 + nx, Y - dy * 0.8 + ny); lg.lineTo(X + dx * 0.7 + nx, Y + dy * 0.7 + ny); lg.stroke();
        }
        if (++n % 600 === 0) await breath();
      }
    }
  };
  await pass(9, 6.5, 17, 0.5, 0.2, 0);
  await pass(4.6, 2.7, 9.5, 0.62, 0.26, 0.42);
  // 3) кроны: лес пишется пятнами — тень, крона, блик
  lg.globalAlpha = 1;
  const spots = [];
  for (let y = 1.5; y < h; y += 3) for (let x = 1.5; x < w; x += 3) {
    const px = clamp(Math.round(x + (r() - 0.5) * 4.4), 0, w - 1), py = clamp(Math.round(y + (r() - 0.5) * 4.4), 0, h - 1), i = py * w + px, q = r();
    if (wood[i] < 84 + q * 60 || sdf[i] > 126 || (quilt[i] > 168 && q > 0.35)) { r(); continue; } // поляны
    spots.push(px, py, q, r(), clamp((quilt[i] - 92) / 66, 0, 1));
  }
  const dab = (X, Y, R, a, sq) => { lg.beginPath(); lg.ellipse(X, Y, R, R * sq, a, 0, 6.3); lg.fill(); };
  await breath();
  lg.globalAlpha = 0.5; lg.fillStyle = `rgb(${W0[0] * 0.55 | 0},${W0[1] * 0.55 | 0},${W0[2] * 0.62 | 0})`;
  for (let k = 0; k < spots.length; k += 5) { const R = (1.3 + spots[k + 3] * 1.2) * scale; dab(spots[k] * scale + R * 0.7, spots[k + 1] * scale + R * 0.75, R * 1.25, 0.6, 0.8); if (k % 4000 === 0) await breath(); }
  for (let k = 0; k < spots.length; k += 5) {
    const q = spots[k + 2], q2 = spots[k + 3], mix = spots[k + 4], X = spots[k] * scale, Y = spots[k + 1] * scale, R = (0.8 + q2 * q2 * 1.7) * scale, t = q * 0.4 + mix * 0.75;
    lg.globalAlpha = 0.86; lg.fillStyle = `rgb(${W0[0] + (W1[0] - W0[0]) * t | 0},${W0[1] + (W1[1] - W0[1]) * t | 0},${W0[2] + (W1[2] - W0[2]) * t | 0})`;
    dab(X, Y, R, q * 3, 0.78);
    if (q2 > (pal.snow ? 0.1 : 0.4)) { lg.globalAlpha = (pal.snow ? 0.85 : 0.35 + mix * 0.4) * (0.45 + q * 0.55); lg.fillStyle = `rgb(${W2[0]},${W2[1]},${W2[2]})`; dab(X - R * 0.26, Y - R * 0.34, R * (pal.snow ? 0.62 : 0.4 + q * 0.3), -0.6 + q, 0.5); }
    if (k % 3000 === 0) await breath();
  }
  // весной по лугам — цвет садов, летом маки не выдумываем: только светлые капли
  if (season === 'spring') for (let k = 0; k < 5200; k++) {
    const px = (r() * w) | 0, py = (r() * h) | 0, i = py * w + px, q = r(); if (sdf[i] > 120 || up[i] > 110 || quilt[i] < 118) continue;
    lg.globalAlpha = 0.8; lg.fillStyle = q > 0.5 ? '#FFF6E4' : '#F7D3D0'; lg.beginPath(); lg.arc(px * scale, py * scale, (0.5 + q * 0.7) * scale, 0, 6.3); lg.fill();
  }
  if (P.brush) { lg.globalAlpha = 0.5; lg.globalCompositeOperation = 'soft-light'; lg.fillStyle = lg.createPattern(P.brush, 'repeat'); lg.fillRect(0, 0, lw, lh); lg.globalCompositeOperation = 'source-over'; }
  lg.globalAlpha = 1;
  await breath();

  // ── Море ──────────────────────────────────────────────────────────────────────────────────────────────────────
  const ss = 0.8, sw = Math.round(w * ss), sh2 = Math.round(h * ss), sea = canvasOf(sw, sh2), sg = ctxOf(sea);
  const S0 = pal.sea[0], S1 = pal.sea[1], S2 = pal.sea[2], S3 = pal.sea[3];
  const seaCol = (i, x, y, out) => {
    const sd = sdf[i], t = clamp((sd - 126) / 129, 0, 1), N = (noise[i] - 128) / 128, Q = (quilt[i] - 128) / 128;
    const a = smooth(t * 5.5), c = smooth((t - 0.14) / 0.46 + N * 0.2), e = smooth((t - 0.5) / 0.5 + N * 0.35);
    for (let k = 0; k < 3; k++) { let v = S0[k] + (S1[k] - S0[k]) * a; v += (S2[k] - v) * c; v += (S3[k] - v) * e; out[k] = v; }
    const ex = Math.min(x, w - 1 - x) / w, ey = Math.min(y, h - 1 - y) / h, k = (1 - 0.34 * (1 - smooth(Math.min(ex, ey) * 5))) * (1.06 + N * 0.2 + Q * 0.1);
    out[0] *= k; out[1] *= k; out[2] *= k;
  };
  const cc = [0, 0, 0];
  for (let y0 = 0; y0 < sh2; y0 += BAND) {
    const rows = Math.min(BAND, sh2 - y0), im = sg.createImageData(sw, rows), d = im.data;
    for (let yy = 0; yy < rows; yy++) for (let x = 0; x < sw; x++) {
      const fx = Math.min(w - 1, x / ss | 0), fy = Math.min(h - 1, (y0 + yy) / ss | 0); seaCol(fy * w + fx, fx, fy, cc);
      const o = (yy * sw + x) * 4; d[o] = clamp(cc[0], 0, 255); d[o + 1] = clamp(cc[1], 0, 255); d[o + 2] = clamp(cc[2], 0, 255); d[o + 3] = 255;
    }
    sg.putImageData(im, 0, y0); await breath();
  }
  sg.lineCap = 'round';
  const G = pal.glint;
  // низкое солнце с юго-запада: дорожка золотых мазков по воде, гаснет к северу и востоку
  const sunAt = (x, y) => { const lx = x / w - 0.16, ly = y / h - 0.8, d = lx * 0.5 + ly * 0.87, e = lx * 0.87 - ly * 0.5; return Math.exp(-(d * d * 26 + e * e * 3.2)) * pal.sun; };
  let n = 0;
  for (const [step, wd, len, al, jit] of [[13, 5, 26, 0.4, 0.22], [6.5, 1.9, 13, 0.5, 0.42]]) {
    for (let y = step / 2; y < h; y += step) for (let x = step / 2; x < w; x += step) {
      const px = clamp(Math.round(x + (r() - 0.5) * step * 1.4), 0, w - 1), py = clamp(Math.round(y + (r() - 0.5) * step * 1.4), 0, h - 1), i = py * w + px, q = r(), q2 = r(), q3 = r();
      const sd = sdf[i]; if (sd < 124) continue;
      seaCol(i, px, py, cc);
      let a = ((noise[i] - 128) / 128) * 0.7 + (q3 - 0.5) * 0.25; // зыбь почти вдоль горизонта
      if (sd < 190 && px > 6 && px < w - 6 && py > 6 && py < h - 6) { const sx = sdf[i + 6] - sdf[i - 6], sy = sdf[i + 6 * w] - sdf[i - 6 * w]; if (Math.abs(sx) + Math.abs(sy) > 6) { let t = Math.atan2(sx, -sy); if (t > Math.PI / 2) t -= Math.PI; if (t < -Math.PI / 2) t += Math.PI; const k = 1 - (sd - 124) / 66; a = a * (1 - k) + t * k; } }
      const sun = sunAt(px, py), patch = smooth((noise[(i + 777) % noise.length] - 116) / 34), gold = step < 8 && q < sun * 0.5 * patch && sd > 150, crest = !gold && q > 0.97 - patch * 0.16 && step < 8, v = 1 + (q - 0.5) * jit;
      let cr = cc[0] * v, cg = cc[1] * v, cb = cc[2] * v;
      if (crest) { const k = 0.2 + q2 * 0.3; cr += (G[0] - cr) * k; cg += (G[1] - cg) * k; cb += (G[2] - cb) * k; }
      if (gold) { const k = 0.35 + q2 * 0.5; cr += (255 - cr) * k; cg += (204 - cg) * k; cb += (118 - cb) * k; a *= 0.3; }
      const L = len * (0.4 + q2) * ss * (gold ? 0.55 : crest ? 0.8 : 1.15), dx = Math.cos(a) * L / 2, dy = Math.sin(a) * L / 2, X = px * ss, Y = py * ss;
      sg.globalAlpha = al; sg.lineWidth = wd * (gold ? 0.8 : crest ? 0.55 : 0.6 + q3 * 0.7) * ss; sg.strokeStyle = `rgb(${clamp(cr, 0, 255) | 0},${clamp(cg, 0, 255) | 0},${clamp(cb, 0, 255) | 0})`;
      sg.beginPath(); sg.moveTo(X - dx, Y - dy); sg.quadraticCurveTo(X + dy * 0.3, Y - Math.abs(dx) * 0.22, X + dx, Y + dy); sg.stroke();
      if (++n % 600 === 0) await breath();
    }
  }
  if (P.brushSea || P.brush) { sg.globalAlpha = 0.5; sg.globalCompositeOperation = 'soft-light'; sg.fillStyle = sg.createPattern(P.brushSea || P.brush, 'repeat'); sg.fillRect(0, 0, sw, sh2); sg.globalCompositeOperation = 'source-over'; }
  sg.globalAlpha = 1;
  return { land, sea };
}

// Берег пакета — ломаные; большие массивы суши обрезаны рамкой листа и не замкнуты. Замыкаем по рамке той стороной,
// где углы листа — суша (по coast_sdf): тогда сушу можно залить и обрезать вектором.
export function buildLandPath(pack, land) {
  const W = pack.W, H = pack.H, path = new Path2D(), e = 1.6;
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
        const cw = walk(a, b, 1), ccw = walk(a, b, -1), ok = (cs) => cs.every((c) => land[c]);
        const use = ok(cw) && ok(ccw) ? (cw.length <= ccw.length ? cw : ccw) : ok(cw) ? cw : ok(ccw) ? ccw : (cw.length <= ccw.length ? cw : ccw);
        // за рамку с запасом, чтобы край суши не просвечивал у каймы
        for (const c of use) path.lineTo(corner[c][0] + (corner[c][0] ? 4 : -4), corner[c][1] + (corner[c][1] ? 4 : -4));
      }
    }
    path.closePath();
  }
  return path;
}
