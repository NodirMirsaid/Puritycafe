// Глифы «древней карты» (14 §2.4): холмы в профиль, деревья по сезонам, тростник, волны, корабли, виньетки мест
// по типу и уровню, эмблемы экономики, миниатюры армий. Всё рисуется процедурно пером Canvas2D — одним кодом
// для рантайма (атлас строится при загрузке под DPR устройства) и для пекаря (B10: атлас PNG для Unity).
// Рисунок наш собственный: ни одна историческая карта не копируется (14 §2.1 АК-6). Облик построек — [ИГРА]-стилизация.

export const INK = '#3B2A1C';
export const INK_FADED = '#7A6448';
export const RUBRIC = '#A8342A';
export const SEA_LINE = '#5E7C80';
export const VELLUM_LIGHT = '#F2E7CB';

// Кроны: [тень, середина, блик] — те же тона, что у лесов живописной подложки (paint-core.js)
const SEASON_TREE = {
  spring: [['#174A30', '#3F8A3C', '#A9CE62'], ['#1C5434', '#549A46', '#C2DC7A'], ['#16462F', '#367C3C', '#93BE58'], ['#205A36', '#64A24C', '#F2E9D8']],
  summer: [['#0E3524', '#256034', '#7C9C46'], ['#123C28', '#2F6E3A', '#8CA84C'], ['#0C2F22', '#1F552F', '#6C8E40'], ['#14422A', '#38763C', '#A0B254']],
  autumn: [['#5A1D12', '#B04A1C', '#F0A23C'], ['#6A2A12', '#CC701E', '#F8C454'], ['#4E1612', '#96341A', '#E07C30'], ['#66300F', '#B8821E', '#F4D068']],
  winter: null,
};
const SEASON_HILL = {
  spring: ['rgba(170,190,120,0.30)', null],
  summer: ['rgba(185,196,140,0.30)', null],
  autumn: ['rgba(206,176,110,0.32)', null],
  winter: [null, '#FBF8EF'],
};

// ------------------------------------------------------------------ утилиты пера

export function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6D2B79F5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function wob(r, a) { return (r() - 0.5) * 2 * a; }

// Линия «пером»: лёгкая дрожь руки, сглаженная квадратичными кривыми.
function pen(ctx, pts, r, j = 0.25) {
  ctx.beginPath();
  const p = pts.map(([x, y]) => [x + wob(r, j), y + wob(r, j)]);
  ctx.moveTo(p[0][0], p[0][1]);
  for (let i = 1; i < p.length - 1; i++) {
    const mx = (p[i][0] + p[i + 1][0]) / 2, my = (p[i][1] + p[i + 1][1]) / 2;
    ctx.quadraticCurveTo(p[i][0], p[i][1], mx, my);
  }
  ctx.lineTo(p[p.length - 1][0], p[p.length - 1][1]);
}

function stroke(ctx, w, col = INK, cap = 'round') {
  ctx.lineWidth = w; ctx.strokeStyle = col; ctx.lineCap = cap; ctx.lineJoin = 'round'; ctx.stroke();
}

function seg(ctx, x0, y0, x1, y1, w, col = INK) {
  ctx.beginPath(); ctx.moveTo(x0, y0); ctx.lineTo(x1, y1); stroke(ctx, w, col);
}

// Профиль холма: точки контура от левого основания через вершину к правому (y вниз).
function hillProfile(w, h, peak, r, bumps = 0) {
  const pts = [];
  const n = 18;
  for (let i = 0; i <= n; i++) {
    const t = i / n;
    let x = t * w;
    // асимметричный купол: подъём до peak, спуск после
    const u = t < peak ? t / peak : (1 - t) / (1 - peak);
    let y = h - h * Math.pow(Math.sin(Math.min(1, u) * Math.PI / 2), 1.35);
    if (bumps) y += Math.sin(t * Math.PI * (bumps * 2 + 1)) * h * 0.06;
    pts.push([x, y + wob(r, h * 0.02)]);
  }
  return pts;
}

function fillHill(ctx, pts, base, fill) {
  ctx.beginPath();
  ctx.moveTo(pts[0][0], base);
  for (const [x, y] of pts) ctx.lineTo(x, y);
  ctx.lineTo(pts[pts.length - 1][0], base);
  ctx.closePath();
  ctx.fillStyle = fill; ctx.fill();
}

// Штриховка теневой (восточной, правой) стороны: короткие штрихи поперёк склона, от контура внутрь холма,
// как у гравированных «кротовин»; длина — доля высоты склона в этой точке, к подножию штрихи короче.
function hatchRight(ctx, pts, base, peakIdx, r, density, w) {
  const right = pts.slice(peakIdx);
  const n = Math.max(3, Math.round(right.length * density));
  for (let k = 1; k < n; k++) {
    const i = Math.min(right.length - 2, Math.round(k * (right.length - 1) / n));
    const [x, y] = right[i], [x2, y2] = right[i + 1];
    const tx = x2 - x, ty = y2 - y, tl = Math.hypot(tx, ty) || 1;
    // внутренняя нормаль (в тело холма) с наклоном вниз
    let nx = -ty / tl, ny = tx / tl;
    if (ny < 0) { nx = -nx; ny = -ny; }
    const dxn = nx * 0.55 - 0.25, dyn = ny * 0.55 + 0.75;
    const dl = Math.hypot(dxn, dyn);
    const len = Math.min(base - y, 9) * (0.42 + r() * 0.22);
    if (len < 0.8) continue;
    ctx.beginPath();
    ctx.moveTo(x - nx * 0.1, y + 0.35);
    ctx.lineTo(x + dxn / dl * len, y + dyn / dl * len);
    stroke(ctx, w * (0.85 + r() * 0.3), 'rgba(59,42,28,0.85)');
  }
}

// Тень склона: лёгкая сепийная заливка правой половины (свет с северо-запада, 14 §2.4.1).
function shadeRight(ctx, pts, base, peakIdx, W) {
  ctx.save();
  ctx.beginPath(); ctx.moveTo(pts[0][0], base); for (const [x, y] of pts) ctx.lineTo(x, y); ctx.lineTo(W, base); ctx.closePath(); ctx.clip();
  const [px] = pts[peakIdx];
  const g = ctx.createLinearGradient(px - 2, 0, W, 0);
  g.addColorStop(0, 'rgba(120,88,56,0.0)'); g.addColorStop(0.25, 'rgba(120,88,56,0.20)'); g.addColorStop(1, 'rgba(120,88,56,0.30)');
  ctx.fillStyle = g; ctx.fillRect(px - 2, 0, W - px + 4, base + 1);
  ctx.restore();
}

// Гора живописной карты: светлая западная грань, синяя восточная, снежная шапка; без пера и контура.
const MOUNT = {
  spring: ['#C9BE92', '#5E7466', '#F4F2EA'], summer: ['#CDBB8C', '#56665E', '#EDE6D2'],
  autumn: ['#D8AE78', '#66505C', '#F0E2CC'], winter: ['#FFF3DC', '#6C8FCB', '#FFFFFF'],
};
function drawMount(ctx, variant, season, S) {
  const r = rng(1400 + variant * 31), W = 34, H = 24, pad = 3, [lit, shd, cap] = MOUNT[season] || MOUNT.summer;
  ctx.save(); ctx.scale(S, S); ctx.translate(pad, pad);
  const peak = (px, h, w) => {
    const top = H - h, L = px - w * (0.5 + r() * 0.08), R = px + w * (0.52 + r() * 0.08), rx = px + w * (0.08 + r() * 0.1);
    const ridge = [[px, top], [px + w * 0.05, top + h * 0.34], [rx - w * 0.04, top + h * 0.62], [rx + w * 0.06, H]];
    const face = (side, col) => {
      ctx.beginPath(); ctx.moveTo(px, top);
      if (side < 0) { ctx.quadraticCurveTo(px - w * 0.2, top + h * 0.38, L, H); } else { ctx.quadraticCurveTo(px + w * 0.24, top + h * 0.34, R, H); }
      ctx.lineTo(rx, H); for (const [x, y] of ridge.slice().reverse()) ctx.lineTo(x, y); ctx.closePath();
      const g = ctx.createLinearGradient(0, top, 0, H); g.addColorStop(0, col); g.addColorStop(0.55, col); g.addColorStop(1, col + '00'); ctx.fillStyle = g; ctx.fill();
    };
    face(-1, lit); face(1, shd);
    for (let i = 0; i < 7; i++) { // мазки вдоль склона
      const t = 0.25 + r() * 0.6, left = r() < 0.5, x = px + (left ? -1 : 1) * w * 0.42 * t * (0.3 + r() * 0.6), y = top + h * t;
      ctx.globalAlpha = 0.35; seg(ctx, x, y, x + (left ? -1 : 1) * w * 0.07, y + h * 0.17, 0.9, left ? '#FFF6DE' : '#22364E'); ctx.globalAlpha = 1;
    }
    const sc = season === 'winter' ? 0.62 : season === 'summer' ? 0.16 : 0.26;
    ctx.beginPath(); ctx.moveTo(px, top - 0.3); ctx.lineTo(px - w * 0.24 * sc * 1.7, top + h * sc); ctx.lineTo(px - w * 0.05, top + h * sc * 0.72); ctx.lineTo(px + w * 0.03, top + h * sc); ctx.closePath(); ctx.fillStyle = cap; ctx.globalAlpha = 0.95; ctx.fill(); ctx.globalAlpha = 1;
  };
  if (variant % 2) peak(W * 0.76, H * 0.6, W * 0.44); else peak(W * 0.22, H * 0.56, W * 0.42);
  peak(W * (0.45 + (variant % 3) * 0.04), H * (0.88 + (variant % 3) * 0.05), W * 0.62);
  ctx.restore();
  return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + W / 2) * S, ay: (pad + H - 1.5) * S };
}

function drawHill(ctx, kind, variant, season, S) {
  if (kind === 'mount') return drawMount(ctx, variant, season, S);
  const r = rng(1000 + variant * 31 + kind.length * 7);
  const [wash, snow] = SEASON_HILL[season] || [null, null];
  let W, Hh, peak, bumps = 0;
  if (kind === 'hill_s') { W = 22; Hh = 10 + variant % 3; peak = 0.4 + (variant % 4) * 0.05; }
  else if (kind === 'hill_l') { W = 30; Hh = 15 + variant % 3 * 1.5; peak = 0.38 + (variant % 3) * 0.06; }
  else if (kind === 'ridge') { W = 46; Hh = 12 + variant % 2 * 2; peak = 0.45; bumps = 1 + variant % 2; }
  else if (kind === 'moor') { W = 34; Hh = 9 + variant % 2; peak = 0.5; bumps = 1; }
  else { W = 30; Hh = 22 + variant % 3 * 3; peak = 0.45 + (variant % 3) * 0.04; }
  const pad = 3;
  const w = (W + pad * 2) * S, h = (Hh + pad * 2) * S;
  ctx.save();
  ctx.scale(S, S);
  ctx.translate(pad, pad);
  const base = Hh;
  let pts;
  if (kind === 'mount') {
    // зубчатые пики
    pts = [];
    const peaks = 2 + variant % 2;
    for (let i = 0; i <= 24; i++) {
      const t = i / 24;
      const env = Math.sin(t * Math.PI);
      const saw = Math.abs(((t * peaks + 0.2 * (variant % 2)) % 1) - 0.5) * 2;
      pts.push([t * W, base - base * env * (0.55 + 0.45 * (1 - saw)) + wob(r, 0.4)]);
    }
  } else if (kind === 'ridge') {
    pts = [];
    const nb = 3 + variant % 2;
    for (let i = 0; i <= 30; i++) {
      const t = i / 30;
      const env = Math.pow(Math.sin(t * Math.PI), 0.7);
      const bump = 0.75 + 0.25 * Math.cos(t * Math.PI * 2 * nb);
      pts.push([t * W, base - base * env * bump + wob(r, 0.3)]);
    }
  } else {
    pts = hillProfile(W, Hh, peak, r, bumps);
  }
  let peakIdx = 0;
  for (let i = 1; i < pts.length; i++) if (pts[i][1] < pts[peakIdx][1]) peakIdx = i;
  // заливка велени (холм закрывает то, что позади)
  fillHill(ctx, pts, base, 'rgba(244,234,210,0.78)');
  shadeRight(ctx, pts, base, peakIdx, W);
  if (wash) {
    ctx.save();
    ctx.beginPath(); ctx.moveTo(pts[0][0], base); for (const [x, y] of pts) ctx.lineTo(x, y); ctx.lineTo(W, base); ctx.closePath(); ctx.clip();
    ctx.fillStyle = wash; ctx.fillRect(0, 0, W * 0.6, base + 1);
    ctx.restore();
  }
  if (kind === 'moor' || kind === 'heath') {
    ctx.save();
    ctx.beginPath(); ctx.moveTo(pts[0][0], base); for (const [x, y] of pts) ctx.lineTo(x, y); ctx.lineTo(W, base); ctx.closePath(); ctx.clip();
    ctx.fillStyle = season === 'winter' ? 'rgba(200,190,170,0.25)' : 'rgba(176,140,110,0.32)';
    ctx.fillRect(0, 0, W, base);
    ctx.restore();
  }
  if (snow) {
    ctx.save();
    ctx.beginPath(); ctx.moveTo(pts[0][0], base); for (const [x, y] of pts) ctx.lineTo(x, y); ctx.lineTo(W, base); ctx.closePath(); ctx.clip();
    const top = pts[peakIdx][1];
    const sl = top + (base - top) * (kind === 'mount' ? 0.55 : 0.42);
    ctx.beginPath(); ctx.moveTo(0, -2);
    ctx.lineTo(W, -2);
    for (let x = W; x >= 0; x -= 2.5) ctx.lineTo(x, sl + Math.sin(x * 0.9 + variant) * 1.1 + wob(r, 0.5));
    ctx.closePath(); ctx.fillStyle = snow; ctx.fill();
    ctx.restore();
  }
  // штриховка тени
  hatchRight(ctx, pts, base, peakIdx, r, kind === 'hill_s' ? 0.75 : 0.9, kind === 'mount' ? 0.55 : 0.45);
  if (kind === 'hill_l' || kind === 'mount') {
    // линии склона (вторая «складка»)
    const mid = pts[Math.min(pts.length - 1, peakIdx + 3)];
    pen(ctx, [[mid[0] - 2, mid[1] + 2], [mid[0] - 1, (mid[1] + base) / 2], [mid[0] + 1.5, base - 1]], r, 0.2);
    stroke(ctx, 0.6);
  }
  if (kind === 'moor') {
    for (let i = 0; i < 7; i++) {
      const x = 4 + r() * (W - 8);
      const y = base - 1 - r() * (base * 0.5);
      seg(ctx, x, y, x + wob(r, 0.5), y - 1.6 - r() * 1.2, 0.5, INK_FADED);
    }
  }
  // контур
  pen(ctx, pts, r, 0.15);
  stroke(ctx, kind === 'hill_s' ? 0.95 : 1.1);
  // основание: короткие штрихи земли
  seg(ctx, -1.5, base + 0.2, 3, base + 0.2, 0.6);
  seg(ctx, W - 3, base + 0.2, W + 1.5, base + 0.2, 0.6);
  ctx.restore();
  return { w, h, ax: (pad + W / 2) * S, ay: (pad + Hh) * S };
}

// ------------------------------------------------------------------ деревья (14 §2.4.2)

function crownPath(ctx, cx, cy, rx, ry, r, lobes = 7) {
  ctx.beginPath();
  for (let i = 0; i <= lobes; i++) {
    const a0 = (i / lobes) * Math.PI * 2 - Math.PI / 2;
    const a1 = ((i + 1) / lobes) * Math.PI * 2 - Math.PI / 2;
    const am = (a0 + a1) / 2;
    const k = 1.18 + wob(r, 0.08);
    const x0 = cx + Math.cos(a0) * rx, y0 = cy + Math.sin(a0) * ry;
    const xm = cx + Math.cos(am) * rx * k, ym = cy + Math.sin(am) * ry * k;
    const x1 = cx + Math.cos(a1) * rx, y1 = cy + Math.sin(a1) * ry;
    if (i === 0) ctx.moveTo(x0, y0);
    ctx.quadraticCurveTo(xm, ym, x1, y1);
  }
  ctx.closePath();
}

function drawTree(ctx, sp, variant, season, S) {
  const r = rng(2000 + variant * 17 + sp.length * 13);
  const cols = SEASON_TREE[season];
  const pad = 2;
  let W = 13, H = 15;
  if (sp === 'beech') { W = 11; H = 17; }
  if (sp === 'conifer') { W = 10; H = 17; }
  if (sp === 'willow') { W = 13; H = 11; }
  ctx.save(); ctx.scale(S, S); ctx.translate(pad, pad);
  const cx = W / 2, base = H, done = () => { ctx.restore(); return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + cx) * S, ay: (pad + H) * S }; };
  const dab = (x, y, rx, ry, a, col, al = 1) => { ctx.globalAlpha = al; ctx.fillStyle = col; ctx.beginPath(); ctx.ellipse(x, y, rx, ry, a, 0, 7); ctx.fill(); ctx.globalAlpha = 1; };
  // тень на земле: солнце на северо-западе, тень длинная к юго-востоку
  dab(cx + 2.6, base - 0.2, W * 0.42, 1.5, 0.12, season === 'winter' ? '#33508A' : '#0E2418', 0.4);
  if (sp === 'conifer') {
    const snow = season === 'winter';
    for (let i = 4; i >= 0; i--) {
      const y = 2.6 + (H - 5.4) * i / 4, w = 1.0 + (W / 2 - 1) * i / 4;
      ctx.beginPath(); ctx.moveTo(cx, y - 3.4); ctx.quadraticCurveTo(cx + w * 0.6, y - 0.6, cx + w, y + 1.2); ctx.quadraticCurveTo(cx, y + 2.4, cx - w, y + 1.2); ctx.quadraticCurveTo(cx - w * 0.6, y - 0.6, cx, y - 3.4);
      ctx.fillStyle = i % 2 ? '#143A34' : '#1B4A3C'; ctx.fill();
      ctx.save(); ctx.clip(); ctx.beginPath(); ctx.moveTo(cx + 0.4, y - 4); ctx.lineTo(cx - w * 0.15, y - 0.2); ctx.lineTo(cx - w * 0.35, y + 1); ctx.lineTo(cx - w - 1, y + 1.6); ctx.lineTo(cx - w - 1, y - 4); ctx.closePath();
      ctx.fillStyle = snow ? '#F2F7FF' : '#4F8A4E'; ctx.fill(); ctx.restore();
    }
    seg(ctx, cx, H - 1.6, cx, H, 1.2, '#2E1E16');
    return done();
  }
  const R = sp === 'willow' ? 5 : sp === 'beech' ? 4.4 : 5.4, Ry = sp === 'beech' ? 6 : sp === 'willow' ? 3.6 : 4.8;
  const cy = sp === 'willow' ? H - 5.8 : Ry + 1.2;
  pen(ctx, [[cx - 0.2, base], [cx, cy + 1], [cx + 0.2, cy - 1]], r, 0.1); stroke(ctx, 1.3, '#2E1E16');
  if (!cols) {
    // зима: тёплая дымка голых веток, снег на западной стороне кроны
    for (let i = 0; i < 9; i++) { const a = r() * 6.3, k = Math.sqrt(r()) * 0.75; dab(cx + Math.cos(a) * R * k, cy + Math.sin(a) * Ry * k, R * 0.42, Ry * 0.36, a, i % 3 ? '#5A6E98' : '#3A4A70', 0.55); }
    const br = (x, y, a, len, d) => {
      if (d > 3 || len < 1.1) return;
      const x1 = x + Math.cos(a) * len, y1 = y + Math.sin(a) * len;
      seg(ctx, x, y, x1, y1, Math.max(0.35, 1 - d * 0.24), '#2C2A3E');
      br(x1, y1, a - 0.46 + wob(r, 0.15), len * 0.7, d + 1); br(x1, y1, a + 0.46 + wob(r, 0.15), len * 0.7, d + 1);
    };
    br(cx, cy + 2, -Math.PI / 2 + wob(r, 0.1), Ry * 0.8, 0);
    for (let i = 0; i < 11; i++) { const a = Math.PI * (0.85 + r() * 0.85), k = 0.3 + r() * 0.62; dab(cx + Math.cos(a) * R * k, cy + Math.sin(a) * Ry * k, 1.5, 0.75, -0.5, '#EEF4FD', 0.85); }
    return done();
  }
  const c = cols[variant % cols.length];
  // крона мазками: тёмная масса, середина, свет сверху слева
  for (let i = 0; i < 8; i++) { const a = i / 8 * 6.3, k = 0.62; dab(cx + 0.5 + Math.cos(a) * R * k, cy + 0.6 + Math.sin(a) * Ry * k, R * 0.5, Ry * 0.46, a, c[0]); }
  dab(cx + 0.3, cy + 0.4, R * 0.7, Ry * 0.7, 0, c[0]);
  for (let i = 0; i < 9; i++) { const a = r() * 6.3, k = Math.sqrt(r()) * 0.72; dab(cx - 0.7 + Math.cos(a) * R * k, cy - 0.6 + Math.sin(a) * Ry * k, R * 0.34, Ry * 0.24, a * 0.4 - 0.4, c[1], 0.9); }
  for (let i = 0; i < 8; i++) { const a = Math.PI * (0.95 + r() * 0.7), k = 0.25 + r() * 0.5; dab(cx - 0.4 + Math.cos(a) * R * k, cy - 0.3 + Math.sin(a) * Ry * k, R * 0.24, Ry * 0.13, -0.6, c[2], 0.85); }
  return done();
}

// ------------------------------------------------------------------ болота и вода (14 §2.4.3)

function drawReed(ctx, kind, variant, season, S) {
  const r = rng(3000 + variant * 11 + kind.length);
  const W = 12, H = 9, pad = 1.5;
  ctx.save(); ctx.scale(S, S); ctx.translate(pad, pad);
  const col = season === 'winter' ? '#6F6250' : INK;
  if (kind === 'reed') {
    const n = 4 + variant % 2;
    for (let i = 0; i < n; i++) {
      const x = 2 + i * (W - 4) / (n - 1) + wob(r, 0.4);
      const hh = 4 + r() * 4.5;
      pen(ctx, [[x, H], [x + wob(r, 0.6), H - hh * 0.5], [x + wob(r, 1.1), H - hh]], r, 0.1);
      stroke(ctx, 0.55, col);
      if (r() < 0.45) { ctx.beginPath(); ctx.ellipse(x + 0.2, H - hh - 0.6, 0.55, 1.3, 0, 0, 7); ctx.fillStyle = season === 'winter' ? '#8A7A62' : '#6B4A2E'; ctx.fill(); }
    }
    seg(ctx, 0.5, H, W - 0.5, H, 0.55, col);
  } else {
    for (let i = 0; i < 3; i++) {
      const y = H - 1 - i * 2.2;
      const x0 = 1 + i * 1.5 + wob(r, 0.6);
      seg(ctx, x0, y, x0 + W - 3 - i * 2.4, y, 0.5, SEA_LINE);
    }
    for (let i = 0; i < 3; i++) { const x = 3 + i * 3 + wob(r, 0.5); seg(ctx, x, H - 2.5, x + wob(r, 0.4), H - 5.5 - r() * 1.5, 0.45, col); }
  }
  ctx.restore();
  return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + W / 2) * S, ay: (pad + H) * S };
}

function drawWave(ctx, variant, season, S) {
  const r = rng(4000 + variant * 7);
  const W = 16, H = 5, pad = 1.5;
  ctx.save(); ctx.scale(S, S); ctx.translate(pad, pad);
  const n = 2 + variant % 2;
  for (let i = 0; i < n; i++) {
    const x = i * (W / n) + wob(r, 0.5);
    const w = W / n * 0.95;
    ctx.beginPath(); ctx.moveTo(x, H);
    ctx.quadraticCurveTo(x + w * 0.35, H - 3.8 + wob(r, 0.5), x + w * 0.62, H - 1.6);
    ctx.quadraticCurveTo(x + w * 0.5, H - 0.3, x + w * 0.42, H - 1.4);
    stroke(ctx, 0.75, SEA_LINE);
  }
  ctx.restore();
  return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + W / 2) * S, ay: (pad + H) * S };
}

// ------------------------------------------------------------------ корабли (14 §2.4.5)

function drawShip(ctx, kind, frame, S) {
  const r = rng(5000 + kind.length * 3);
  const pad = 2;
  const W = kind === 'longship' ? 34 : kind === 'boat' ? 12 : 26;
  const H = kind === 'boat' ? 8 : 26;
  ctx.save(); ctx.scale(S, S); ctx.translate(pad, pad);
  const wl = H - 4; // ватерлиния
  if (kind === 'boat') {
    ctx.beginPath(); ctx.moveTo(0, wl - 2); ctx.quadraticCurveTo(W / 2, wl + 3, W, wl - 2); ctx.lineTo(W - 2, wl - 1); ctx.quadraticCurveTo(W / 2, wl + 1, 2, wl - 1); ctx.closePath();
    ctx.fillStyle = '#9A7650'; ctx.fill(); stroke(ctx, 0.7);
    seg(ctx, W / 2, wl - 1, W / 2 + 3, wl - 6, 0.6); // гребец/весло
    ctx.beginPath(); ctx.arc(W / 2, wl - 3.2, 1.1, 0, 7); ctx.fillStyle = INK; ctx.fill();
    ctx.restore();
    return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + W / 2) * S, ay: (pad + wl) * S };
  }
  // корпус
  ctx.beginPath();
  if (kind === 'longship') {
    ctx.moveTo(1, wl - 9);
    ctx.quadraticCurveTo(0, wl - 2, 6, wl);
    ctx.lineTo(W - 6, wl);
    ctx.quadraticCurveTo(W, wl - 2, W - 1, wl - 9);
    ctx.quadraticCurveTo(W - 3, wl - 4, W - 7, wl - 3.5);
    ctx.lineTo(7, wl - 3.5);
    ctx.quadraticCurveTo(3, wl - 4, 1, wl - 9);
  } else {
    ctx.moveTo(1, wl - 6);
    ctx.quadraticCurveTo(2, wl + 1, 9, wl + 0.5);
    ctx.lineTo(W - 7, wl + 0.5);
    ctx.quadraticCurveTo(W - 1, wl, W - 1, wl - 7);
    ctx.lineTo(W - 4, wl - 5);
    ctx.lineTo(4, wl - 5);
    ctx.closePath();
  }
  ctx.fillStyle = kind === 'longship' ? '#7C5A3A' : '#8F6B45'; ctx.fill();
  stroke(ctx, 0.85);
  // доски
  seg(ctx, 6, wl - 1.7, W - 6, wl - 1.7, 0.4, 'rgba(59,42,28,0.7)');
  if (kind === 'longship') {
    // завитки штевней
    ctx.beginPath(); ctx.arc(2.6, wl - 10, 1.6, 0.5, 4.2); stroke(ctx, 0.8);
    ctx.beginPath(); ctx.arc(W - 2.6, wl - 10, 1.6, -1.1, 2.6); stroke(ctx, 0.8);
    // вёсла (кадр анимации)
    const ph = frame % 2 ? 1.6 : -1.2;
    for (let i = 0; i < 6; i++) { const x = 9 + i * 3.3; seg(ctx, x, wl - 2, x + ph, wl + 3.2, 0.55); }
    // щиты
    for (let i = 0; i < 5; i++) { ctx.beginPath(); ctx.arc(10 + i * 3.4, wl - 4.2, 1.15, 0, 7); ctx.fillStyle = i % 2 ? '#C9A85C' : '#A8342A'; ctx.fill(); ctx.lineWidth = 0.4; ctx.strokeStyle = INK; ctx.stroke(); }
  }
  // мачта и парус
  const mx = W / 2;
  seg(ctx, mx, wl - 4, mx, 2, 0.9);
  const sw = kind === 'longship' ? 9 : 7;
  const billow = frame % 2 ? 1.4 : 0.6;
  ctx.beginPath();
  ctx.moveTo(mx - sw, 4); ctx.lineTo(mx + sw, 4);
  ctx.quadraticCurveTo(mx + sw + billow, 10, mx + sw - 0.5, 15);
  ctx.lineTo(mx - sw + 0.5, 15);
  ctx.quadraticCurveTo(mx - sw + billow, 10, mx - sw, 4);
  ctx.closePath();
  ctx.fillStyle = '#FFF0CC'; ctx.fill();
  if (kind === 'longship') {
    ctx.save(); ctx.clip();
    for (let i = -sw; i < sw; i += 4) { ctx.fillStyle = '#B02A1E'; ctx.fillRect(mx + i, 3, 2, 13); }
    ctx.restore();
  }
  ctx.lineWidth = 0.75; ctx.strokeStyle = INK; ctx.stroke();
  seg(ctx, mx - sw - 0.5, 4, mx + sw + 0.5, 4, 0.9);
  // снасти
  seg(ctx, mx, 2.5, 3, wl - 7, 0.35);
  seg(ctx, mx, 2.5, W - 3, wl - 7, 0.35);
  ctx.restore();
  return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + W / 2) * S, ay: (pad + wl) * S };
}

// ------------------------------------------------------------------ виньетки мест (14 §2.4.4)

// Дома пишутся красками: светлая и теневая грань, крыша с бликом, тонкий тёмный край держит силуэт на пёстрой земле.
const ROOF = { thatch: '#D9A74E', wood: '#8A5A34', stone: '#B9C0C4', tile: '#B65A38', burnt: '#2A201C' };
const WALL = { wood: '#A9784A', stone: '#EFE2C4', plaster: '#F4E8CC' };
const EDGE = 'rgba(28,17,12,0.82)';
let SNOW = false; // зимние виньетки: снег на крышах и свет в окнах

function tint(c, k) { // светлее (k > 0) или темнее (k < 0) — в сторону золота и сине-зелёной тени
  const n = parseInt(c.slice(1), 16), T = k > 0 ? [255, 236, 184] : [18, 30, 44], a = Math.abs(k);
  const v = [n >> 16, (n >> 8) & 255, n & 255].map((x, i) => Math.round(x + (T[i] - x) * a)); return `rgb(${v[0]},${v[1]},${v[2]})`;
}
function lightWindow(ctx, x, y, w, h) {
  if (!SNOW) { ctx.fillStyle = '#33211A'; ctx.fillRect(x, y, w, h); return; }
  ctx.fillStyle = 'rgba(255,176,64,0.4)'; ctx.beginPath(); ctx.arc(x + w / 2, y + h / 2, Math.max(w, h) * 1.25, 0, 7); ctx.fill();
  ctx.fillStyle = '#FFD778'; ctx.fillRect(x, y, w, h);
}

function house(ctx, x, y, w, h, r, o = {}) {
  const roofH = h * (o.steep ? 0.95 : 0.8), wallH = h - roofH * 0.5, burnt = o.burnt, wc = burnt ? '#4A3A32' : o.stone ? WALL.stone : WALL.wood;
  // торец и длинная стена: торец на свету, стена в тени
  const gw = w * 0.34;
  ctx.fillStyle = tint(wc, 0.22); ctx.fillRect(x, y - wallH, gw, wallH);
  ctx.fillStyle = tint(wc, -0.34); ctx.fillRect(x + gw, y - wallH, w - gw, wallH);
  ctx.lineWidth = 0.5; ctx.strokeStyle = EDGE; ctx.strokeRect(x, y - wallH, w, wallH);
  if (burnt) {
    for (let i = 0; i < 4; i++) { const xx = x + w * (0.12 + i * 0.25); seg(ctx, xx, y - wallH, xx + 0.8, y - wallH - roofH * (0.45 + r() * 0.5), 0.8, '#1C1412'); }
    ctx.fillStyle = 'rgba(232,96,28,0.85)'; ctx.fillRect(x + w * 0.4, y - wallH * 0.55, Math.max(1, w * 0.18), wallH * 0.4);
    return;
  }
  if (w > 4.5) lightWindow(ctx, x + w * 0.52, y - wallH * 0.68, Math.max(1, w * 0.13), wallH * 0.42);
  ctx.fillStyle = '#2A1A14'; ctx.fillRect(x + gw * 0.32, y - wallH * 0.62, gw * 0.4, wallH * 0.62);
  // фронтон торца и скат
  const rc = o.roof || ROOF.thatch, ex = 0.9, ry = y - wallH, px = x + gw / 2;
  ctx.beginPath(); ctx.moveTo(x - ex * 0.4, ry + 0.2); ctx.lineTo(px, ry - roofH); ctx.lineTo(x + gw, ry + 0.2); ctx.closePath(); ctx.fillStyle = tint(wc, 0.3); ctx.fill();
  ctx.beginPath(); ctx.moveTo(px, ry - roofH); ctx.lineTo(x + w - gw * 0.35, ry - roofH); ctx.lineTo(x + w + ex, ry + 0.6); ctx.lineTo(x + gw, ry + 0.6); ctx.closePath();
  const g = ctx.createLinearGradient(0, ry - roofH, 0, ry); g.addColorStop(0, SNOW ? '#FFFFFF' : tint(rc, 0.42)); g.addColorStop(0.45, SNOW ? '#E3EBF8' : rc); g.addColorStop(1, SNOW ? '#9DB4DC' : tint(rc, -0.36));
  ctx.fillStyle = g; ctx.fill(); ctx.lineWidth = 0.55; ctx.strokeStyle = EDGE; ctx.stroke();
  ctx.save(); ctx.clip(); ctx.globalAlpha = SNOW ? 0.14 : 0.3;
  for (let xx = px; xx < x + w + 1; xx += 1.5) seg(ctx, xx, ry - roofH, xx + gw * 0.5, ry + 0.6, 0.4, '#3A2214');
  ctx.restore();
  // ближний свес торца
  seg(ctx, x - ex, ry + 0.6, px, ry - roofH, 1.0, SNOW ? '#F7FAFF' : tint(rc, 0.15)); seg(ctx, px, ry - roofH, x + gw, ry + 0.6, 0.8, SNOW ? '#C9D8F0' : tint(rc, -0.2));
}

function church(ctx, x, y, w, h, r, o = {}) {
  const stone = o.stone;
  if (o.apse) {
    ctx.beginPath(); ctx.moveTo(x + w, y); ctx.lineTo(x + w, y - h * 0.4); ctx.quadraticCurveTo(x + w + w * 0.3, y - h * 0.38, x + w + w * 0.32, y); ctx.closePath();
    ctx.fillStyle = tint(stone ? WALL.stone : WALL.wood, -0.3); ctx.fill(); ctx.lineWidth = 0.5; ctx.strokeStyle = EDGE; ctx.stroke();
  }
  house(ctx, x, y, w, h * 0.72, r, { stone, roof: stone ? '#7F8E96' : ROOF.wood, burnt: o.burnt, steep: true });
  if (o.tower) {
    const tx = x - w * 0.28, tw = w * 0.36, th = h * 1.15, wc = stone ? WALL.stone : WALL.wood;
    ctx.fillStyle = tint(wc, 0.25); ctx.fillRect(tx, y - th, tw * 0.45, th); ctx.fillStyle = tint(wc, -0.3); ctx.fillRect(tx + tw * 0.45, y - th, tw * 0.55, th);
    ctx.lineWidth = 0.5; ctx.strokeStyle = EDGE; ctx.strokeRect(tx, y - th, tw, th);
    ctx.beginPath(); ctx.moveTo(tx - 0.8, y - th); ctx.lineTo(tx + tw / 2, y - th - h * 0.36); ctx.lineTo(tx + tw + 0.8, y - th); ctx.closePath();
    ctx.fillStyle = SNOW ? '#EAF1FC' : '#6B7C86'; ctx.fill(); ctx.stroke();
    lightWindow(ctx, tx + tw * 0.34, y - th * 0.84, tw * 0.28, th * 0.13);
    o.crossAt = [tx + tw / 2, y - th - h * 0.36];
  }
  const [cxp, cyp] = o.crossAt || [x + w * 0.17, y - h * 1.03];
  if (!o.burnt) for (const [lw, c] of [[1.7, EDGE], [0.95, '#FFD25A']]) { seg(ctx, cxp, cyp + 0.4, cxp, cyp - 4.4, lw, c); seg(ctx, cxp - 1.7, cyp - 2.9, cxp + 1.7, cyp - 2.9, lw, c); }
}

function fence(ctx, x0, x1, y, h, r, palisade = false) {
  if (palisade) {
    ctx.fillStyle = '#3A2517'; ctx.fillRect(x0 - 0.4, y - h * 0.8, x1 - x0 + 0.8, h * 0.8);
    for (let x = x0; x <= x1; x += 1.7) {
      const hh = h * (0.86 + r() * 0.24);
      ctx.beginPath(); ctx.moveTo(x - 0.7, y); ctx.lineTo(x - 0.7, y - hh); ctx.lineTo(x, y - hh - 1.2); ctx.lineTo(x + 0.7, y - hh); ctx.lineTo(x + 0.7, y); ctx.closePath(); ctx.fillStyle = r() > 0.5 ? '#B07C46' : '#8E6036'; ctx.fill();
      seg(ctx, x + 0.75, y, x + 0.75, y - hh, 0.35, EDGE); if (SNOW) seg(ctx, x - 0.4, y - hh - 0.5, x + 0.3, y - hh - 0.6, 0.6, '#FFFFFF');
    }
  } else {
    for (let x = x0; x <= x1; x += 2.6) seg(ctx, x, y, x + wob(r, 0.2), y - h * (0.8 + r() * 0.3), 0.7, '#5E3E26');
    seg(ctx, x0, y - h * 0.4, x1, y - h * 0.45, 0.55, '#9A6C40'); seg(ctx, x0, y - h * 0.78, x1, y - h * 0.8, 0.55, '#B88650');
  }
}

function ground(ctx, x0, x1, y, r) {
  // утоптанная земля под посадом и мягкая тень к юго-востоку
  const cx = (x0 + x1) / 2, rx = (x1 - x0) / 2 + 3;
  const g = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
  if (SNOW) { g.addColorStop(0, 'rgba(255,206,120,0.75)'); g.addColorStop(0.55, 'rgba(236,190,130,0.4)'); g.addColorStop(1, 'rgba(120,150,210,0)'); }
  else { g.addColorStop(0, 'rgba(190,140,80,0.85)'); g.addColorStop(0.6, 'rgba(150,108,62,0.5)'); g.addColorStop(1, 'rgba(90,70,40,0)'); }
  ctx.save(); ctx.translate(cx, y - 1.5); ctx.scale(rx, 6.5); ctx.fillStyle = g; ctx.fillRect(-1, -1, 2, 2); ctx.restore();
  ctx.fillStyle = 'rgba(12,22,34,0.28)'; ctx.beginPath(); ctx.ellipse(cx + 2.5, y + 1.2, rx * 0.86, 2, 0, 0, 7); ctx.fill();
}

function wall(ctx, x0, y0, x1, y1, r, broken, h = 3.2) {
  h *= 1.25;
  const len = Math.hypot(x1 - x0, y1 - y0), n = Math.max(2, Math.round(len / 3));
  for (let i = 0; i < n; i++) {
    if (broken && r() < broken) continue;
    const t0 = i / n, t1 = (i + 1) / n, ax = x0 + (x1 - x0) * t0, ay = y0 + (y1 - y0) * t0, bx = x0 + (x1 - x0) * t1, by = y0 + (y1 - y0) * t1, hh = h * (broken ? 0.55 + r() * 0.45 : 1);
    ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.lineTo(bx, by - hh); ctx.lineTo(ax, ay - hh); ctx.closePath();
    const g = ctx.createLinearGradient(0, ay - hh, 0, ay); g.addColorStop(0, '#FFF3D4'); g.addColorStop(0.3, i % 2 ? '#DCCBA4' : '#D2BF98'); g.addColorStop(1, '#8C7F72'); ctx.fillStyle = g; ctx.fill();
    ctx.lineWidth = 0.35; ctx.strokeStyle = 'rgba(40,26,18,0.5)'; ctx.stroke();
    ctx.fillStyle = SNOW ? '#FFFFFF' : '#E9D9B2'; ctx.fillRect(ax + (bx - ax) * 0.15, Math.min(ay, by) - hh - 0.9, Math.max(0.8, Math.abs(bx - ax) * 0.5), 1);
    seg(ctx, ax, ay, bx, by, 0.7, EDGE);
  }
}

function tower(ctx, x, y, w, h, r, ruin) {
  h *= 1.15;
  ctx.fillStyle = '#FBEBC8'; ctx.fillRect(x - w / 2, y - h, w * 0.45, h); ctx.fillStyle = '#9B8D7E'; ctx.fillRect(x - w * 0.05, y - h, w * 0.55, h);
  ctx.lineWidth = 0.5; ctx.strokeStyle = EDGE; ctx.strokeRect(x - w / 2, y - h, w, h);
  if (!ruin) { ctx.beginPath(); ctx.moveTo(x - w / 2 - 0.8, y - h); ctx.lineTo(x, y - h - w * 0.9); ctx.lineTo(x + w / 2 + 0.8, y - h); ctx.closePath(); ctx.fillStyle = SNOW ? '#F1F6FF' : '#B4472C'; ctx.fill(); ctx.stroke(); lightWindow(ctx, x - w * 0.12, y - h * 0.75, w * 0.26, h * 0.18); }
}

function drawVignette(ctx, kind, level, state, S, snow = false) {
  SNOW = snow;
  try { return vignette(ctx, kind, level, state, S); } finally { SNOW = false; }
}
function vignette(ctx, kind, level, state, S) {
  const r = rng(6000 + kind.length * 97 + level * 13 + (state === 'burnt' ? 5 : 0));
  const burnt = state === 'burnt';
  const faded = state === 'abandoned';
  const W = 44, H = 38, pad = 3;
  ctx.save(); ctx.scale(S, S); ctx.translate(pad, pad);
  if (faded) ctx.globalAlpha = 0.55;
  const y = H - 4;
  const cx = W / 2;
  const L = level;
  switch (kind) {
    case 'royal_vill': {
      ground(ctx, 6, W - 6, y, r);
      if (L >= 2) fence(ctx, 4, W - 4, y + 0.5, 4.5, r, true); else fence(ctx, 6, W - 8, y + 0.5, 3.2, r, false);
      if (L >= 3) church(ctx, W - 15, y - 1, 7, 12, r, { burnt });
      house(ctx, cx - 10, y - 1, 17, 13 + (L >= 2 ? 2 : 0), r, { steep: true, stone: L >= 4, roof: L >= 4 ? ROOF.wood : ROOF.thatch, burnt });
      house(ctx, 5, y - 0.5, 6, 6, r, { burnt });
      if (L >= 2) house(ctx, W - 22, y - 0.3, 6, 7, r, { burnt });
      if (L >= 3) house(ctx, 10, y + 1, 5, 5, r, { burnt });
      break;
    }
    case 'minster': {
      ground(ctx, 6, W - 6, y, r);
      fence(ctx, 5, W - 5, y + 0.8, L >= 2 ? 3.5 : 3, r, false);
      const stone = L >= 2;
      church(ctx, cx - 8, y - 1, 15, 15 + L, r, { stone, apse: L >= 2, tower: L >= 3, burnt, gold: L >= 4 });
      if (L >= 4) church(ctx, W - 12, y - 0.5, 7, 9, r, { stone: true, burnt });
      if (L >= 2) house(ctx, 6, y - 0.5, 6, 6, r, { burnt });
      if (L >= 3) house(ctx, W - 13, y + 0.5, 5, 5, r, { burnt });
      break;
    }
    case 'roman_town': {
      // кольцо стен в лёгкой перспективе: задняя стена выше, передняя ниже
      ground(ctx, 2, W - 2, y, r);
      const broken = L <= 1 ? 0.45 : L === 2 ? 0.22 : 0.0;
      wall(ctx, 6, y - 11, W - 6, y - 11, r, broken, 3.6);
      if (L >= 2 && !burnt) church(ctx, cx - 4, y - 5, 8, 11, r, { stone: true, apse: L >= 3 });
      for (let i = 0; i < 2 + L; i++) house(ctx, 8 + i * (W - 22) / (1 + L), y - 3 + (i % 2) * 2.5, 5, 5.5, r, { burnt });
      if (L >= 3) { seg(ctx, cx, y - 10, cx, y - 1, 0.4, 'rgba(59,42,28,0.6)'); }
      wall(ctx, 3, y, 6, y - 11, r, broken, 3.6);
      wall(ctx, W - 6, y - 11, W - 3, y, r, broken, 3.6);
      wall(ctx, 3, y, W - 3, y, r, broken, 3.2);
      if (L >= 2) { tower(ctx, 4, y, 3.6, 6.5, r, L === 2); tower(ctx, W - 4, y, 3.6, 6.5, r, L === 2); }
      if (L >= 3) tower(ctx, cx, y + 0.3, 4.5, 7.5, r, false);
      break;
    }
    case 'wic': {
      // берег слева, вода справа; пристань-мостки; дома вдоль берега
      ctx.fillStyle = 'rgba(38,138,150,0.85)';
      ctx.beginPath(); ctx.moveTo(W * 0.6, y + 2); ctx.quadraticCurveTo(W * 0.68, y - 7, W * 0.9, y - 8); ctx.quadraticCurveTo(W + 2.5, y - 7, W + 2, y - 1); ctx.quadraticCurveTo(W * 0.96, y + 3.6, W * 0.78, y + 3.4); ctx.closePath(); ctx.fill();
      for (let i = 0; i < 3; i++) seg(ctx, W * 0.72 + i * 3, y + 1 - i * 2.4, W - 1, y + 1 - i * 2.4, 0.4, SEA_LINE);
      ground(ctx, 2, W * 0.66, y, r);
      const n = 3 + L;
      for (let i = 0; i < n; i++) house(ctx, 2 + i * (W * 0.6 / n), y - (i % 2) * 2, W * 0.6 / n * 0.85, 6.5 + (i % 3), r, { burnt });
      // мостки
      ctx.fillStyle = '#9C7651'; ctx.fillRect(W * 0.6, y - 1.2, W * 0.32, 1.4);
      for (let i = 0; i < 4; i++) seg(ctx, W * 0.62 + i * 3.5, y - 1, W * 0.62 + i * 3.5, y + 2.2, 0.5);
      if (L >= 2) { drawMiniBoat(ctx, W * 0.8, y - 2.5, r); drawMiniBoat(ctx, W * 0.9, y + 1.5, r); }
      if (L >= 2) house(ctx, 6, y - 7, 9, 6, r, { roof: ROOF.wood, burnt });
      if (L >= 4) fence(ctx, 1, W * 0.58, y + 1.2, 3.4, r, true);
      // якорь-знак
      anchor(ctx, W * 0.86, 12);
      break;
    }
    case 'burh': {
      ground(ctx, 3, W - 3, y, r);
      ctx.beginPath(); ctx.ellipse(cx, y - 5, W / 2 - 4, 7, 0, 0, Math.PI * 2);
      if (L <= 1) { ctx.setLineDash([2, 2]); stroke(ctx, 0.8, INK_FADED); ctx.setLineDash([]); }
      else { ctx.fillStyle = 'rgba(150,130,90,0.25)'; ctx.fill(); stroke(ctx, 1.6, '#8A6E47'); ctx.beginPath(); ctx.ellipse(cx, y - 5, W / 2 - 4, 7, 0, 0, Math.PI * 2); stroke(ctx, 0.6); }
      if (L >= 2) { fence(ctx, 6, W - 6, y + 1.5, 4.2, r, true); }
      if (L >= 3) { tower(ctx, 8, y + 1.5, 4, 8, r, false); tower(ctx, W - 8, y + 1.5, 4, 8, r, false); }
      house(ctx, cx - 6, y - 4, 7, 7, r, { burnt });
      house(ctx, cx + 3, y - 6, 6, 6, r, { burnt });
      break;
    }
    case 'village': {
      ground(ctx, 4, W - 4, y, r);
      // поле полосами
      ctx.save(); ctx.globalAlpha = faded ? 0.5 : 0.9;
      for (let i = 0; i < 5; i++) seg(ctx, W - 16 + i * 1.6, y + 1, W - 6 + i * 1.6, y - 6, 0.4, 'rgba(120,96,60,0.8)');
      ctx.restore();
      const n = L === 1 ? 3 : L === 2 ? 5 : 6;
      for (let i = 0; i < n; i++) house(ctx, 5 + i * 4.6 + wob(r, 0.6), y - (i % 2) * 2.5, 5.2, 5.8, r, { burnt });
      if (L >= 2) church(ctx, 6, y - 4, 6, 8, r, { burnt });
      if (L >= 3) drawMill(ctx, W - 9, y - 1, r);
      break;
    }
    case 'camp': {
      ground(ctx, 3, W - 3, y, r);
      ctx.beginPath(); ctx.ellipse(cx, y - 4, W / 2 - 5, 6.5, 0, 0, Math.PI * 2); ctx.fillStyle = 'rgba(168,52,42,0.08)'; ctx.fill();
      fence(ctx, 6, W - 6, y + 1.5, 4.5, r, true);
      for (let i = 0; i < 4; i++) { const x = 10 + i * 6; ctx.beginPath(); ctx.moveTo(x, y - 2); ctx.lineTo(x + 2.5, y - 8); ctx.lineTo(x + 5, y - 2); ctx.closePath(); ctx.fillStyle = '#E7D9B9'; ctx.fill(); stroke(ctx, 0.6); }
      drawMiniBoat(ctx, W - 7, y + 2.5, r, true);
      if (L >= 2) { ctx.beginPath(); ctx.ellipse(cx, y - 4, W / 2 - 3, 8, 0, 0, Math.PI * 2); stroke(ctx, 1.2, '#8A6E47'); }
      break;
    }
    case 'ruin': {
      ground(ctx, 4, W - 4, y, r);
      wall(ctx, 6, y - 8, W - 8, y - 9, r, 0.55, 3);
      wall(ctx, 4, y, W - 4, y, r, 0.6, 2.6);
      for (let i = 0; i < 3; i++) { ctx.save(); ctx.translate(10 + i * 9, y - 11); ctx.scale(0.5, 0.5); drawTree(ctx, 'oak', i, 'summer', 1); ctx.restore(); }
      break;
    }
    case 'battle_site': {
      seg(ctx, cx - 7, y - 14, cx + 7, y, 1.2);
      seg(ctx, cx + 7, y - 14, cx - 7, y, 1.2);
      seg(ctx, cx - 8.5, y - 4.5, cx - 3.5, y - 1.5, 1.0); seg(ctx, cx + 8.5, y - 4.5, cx + 3.5, y - 1.5, 1.0);
      ctx.beginPath(); ctx.arc(cx - 7.5, y - 14.5, 1, 0, 7); ctx.arc(cx + 7.5, y - 14.5, 1, 0, 7); ctx.fillStyle = INK; ctx.fill();
      break;
    }
    case 'council_site':
    case 'holy_site': {
      ground(ctx, cx - 9, cx + 9, y, r);
      ctx.beginPath(); ctx.moveTo(cx - 9, y); ctx.quadraticCurveTo(cx, y - 8, cx + 9, y); ctx.closePath(); ctx.fillStyle = VELLUM_LIGHT; ctx.fill(); stroke(ctx, 0.8);
      ctx.beginPath(); ctx.rect(cx - 1.2, y - 15, 2.4, 9); ctx.fillStyle = WALL.stone; ctx.fill(); stroke(ctx, 0.7);
      if (kind === 'holy_site') { seg(ctx, cx - 3, y - 12.5, cx + 3, y - 12.5, 0.9); }
      else { for (let i = 0; i < 3; i++) { ctx.beginPath(); ctx.arc(cx - 6 + i * 6, y - 4.5, 0.9, 0, 7); ctx.fillStyle = INK; ctx.fill(); } }
      break;
    }
    default:
      house(ctx, cx - 4, y, 8, 8, r, { burnt });
  }
  if (burnt) {
    // пепелище: гарь и тлеющие угли у земли, дым рисует рендерер
    ctx.beginPath(); ctx.ellipse(cx, y + 0.5, W * 0.36, 2.2, 0, 0, 7);
    ctx.fillStyle = 'rgba(30,18,14,0.5)'; ctx.fill();
    for (let i = 0; i < 9; i++) { ctx.fillStyle = i % 2 ? '#FF9A3C' : '#D8431C'; ctx.beginPath(); ctx.arc(cx + wob(r, W * 0.32), y - r() * 5, 0.5 + r() * 0.6, 0, 7); ctx.fill(); }
  }
  ctx.restore();
  return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + cx) * S, ay: (pad + y) * S };
}

function anchor(ctx, x, y) {
  seg(ctx, x, y - 3, x, y + 3, 0.7);
  seg(ctx, x - 2, y - 1.5, x + 2, y - 1.5, 0.6);
  ctx.beginPath(); ctx.arc(x, y + 0.6, 2.6, 0.3, Math.PI - 0.3); stroke(ctx, 0.7);
  ctx.beginPath(); ctx.arc(x, y - 3.8, 0.8, 0, 7); stroke(ctx, 0.5);
}

function drawMiniBoat(ctx, x, y, r, viking = false) {
  ctx.beginPath(); ctx.moveTo(x - 5, y - 1.5); ctx.quadraticCurveTo(x, y + 1.6, x + 5, y - 1.5); ctx.lineTo(x + 4, y - 0.8); ctx.quadraticCurveTo(x, y + 0.2, x - 4, y - 0.8); ctx.closePath();
  ctx.fillStyle = '#7C5A3A'; ctx.fill(); ctx.lineWidth = 0.55; ctx.strokeStyle = INK; ctx.stroke();
  seg(ctx, x, y - 0.6, x, y - 6, 0.5);
  if (viking) { ctx.beginPath(); ctx.arc(x - 5, y - 2.6, 0.9, 0.5, 4); stroke(ctx, 0.5); }
  ctx.beginPath(); ctx.moveTo(x - 2.2, y - 5.6); ctx.lineTo(x + 2.2, y - 5.6); ctx.lineTo(x + 2, y - 2.4); ctx.lineTo(x - 2, y - 2.4); ctx.closePath();
  ctx.fillStyle = viking ? '#D9B9A0' : '#EFE3C6'; ctx.fill(); ctx.lineWidth = 0.45; ctx.stroke();
}

function drawMill(ctx, x, y, r) {
  house(ctx, x - 4, y, 6, 6, r, { roof: ROOF.wood });
  ctx.beginPath(); ctx.arc(x + 4, y - 3, 3.2, 0, Math.PI * 2); ctx.fillStyle = '#C9B48A'; ctx.fill(); stroke(ctx, 0.6);
  for (let i = 0; i < 6; i++) { const a = i * Math.PI / 3; seg(ctx, x + 4, y - 3, x + 4 + Math.cos(a) * 3.2, y - 3 + Math.sin(a) * 3.2, 0.4); }
}

// ------------------------------------------------------------------ эмблемы экономики (14 §2.4.7)

function drawEco(ctx, kind, S) {
  const r = rng(7000 + kind.length * 41);
  const W = 18, H = 16, pad = 2;
  ctx.save(); ctx.scale(S, S); ctx.translate(pad, pad);
  const y = H - 2, cx = W / 2;
  // медальон-подложка: лёгкий круг велени (читается поверх отмывок)
  ctx.beginPath(); ctx.ellipse(cx, y - 5, 8.5, 7, 0, 0, 7); ctx.fillStyle = 'rgba(242,231,203,0.7)'; ctx.fill();
  switch (kind) {
    case 'saltern':
      for (let i = 0; i < 3; i++) { ctx.strokeStyle = SEA_LINE; ctx.lineWidth = 0.6; ctx.strokeRect(2 + i * 4, y - 3, 3.4, 2.6); ctx.fillStyle = 'rgba(143,170,166,0.6)'; ctx.fillRect(2 + i * 4, y - 3, 3.4, 2.6); }
      house(ctx, 10, y - 3.5, 6, 5.5, r, { roof: ROOF.wood });
      ctx.beginPath(); ctx.ellipse(13, y - 10.5, 1.6, 1.0, 0, 0, 7); ctx.ellipse(14.5, y - 12.5, 1.8, 1.1, 0, 0, 7); ctx.fillStyle = 'rgba(240,235,225,0.9)'; ctx.fill(); ctx.lineWidth = 0.4; ctx.strokeStyle = INK_FADED; ctx.stroke();
      break;
    case 'lead_mine':
    case 'tin_works':
      ctx.beginPath(); ctx.moveTo(1, y); ctx.quadraticCurveTo(6, y - 9, 11, y); ctx.closePath(); ctx.fillStyle = kind === 'tin_works' ? '#B9B4A6' : '#8E8A80'; ctx.fill(); stroke(ctx, 0.7);
      for (let i = 0; i < 4; i++) seg(ctx, 5 + i * 1.5, y - 1, 6 + i * 1.5, y - 5, 0.35);
      seg(ctx, 13, y, 13, y - 8, 0.8); seg(ctx, 17, y, 17, y - 8, 0.8); seg(ctx, 12, y - 8, 18, y - 8, 0.9);
      ctx.beginPath(); ctx.arc(15, y - 8, 1.4, 0, 7); stroke(ctx, 0.6); seg(ctx, 15, y - 7, 15, y - 2, 0.4);
      break;
    case 'iron_works':
      ctx.beginPath(); ctx.moveTo(4, y); ctx.quadraticCurveTo(4, y - 10, 9, y - 10); ctx.quadraticCurveTo(14, y - 10, 14, y); ctx.closePath(); ctx.fillStyle = '#B07A55'; ctx.fill(); stroke(ctx, 0.8);
      ctx.fillStyle = '#E2A33A'; ctx.beginPath(); ctx.arc(9, y - 2.5, 1.8, Math.PI, 0); ctx.fill();
      ctx.beginPath(); ctx.ellipse(10, y - 12.5, 1.5, 1, 0, 0, 7); ctx.ellipse(11.5, y - 14, 1.8, 1.1, 0, 0, 7); ctx.fillStyle = 'rgba(91,81,72,0.55)'; ctx.fill();
      break;
    case 'watermill':
      ctx.fillStyle = 'rgba(143,170,166,0.6)'; ctx.fillRect(0, y - 1, W, 2.2);
      drawMill(ctx, cx, y - 0.5, r);
      break;
    case 'fishery':
      ctx.fillStyle = 'rgba(143,170,166,0.6)'; ctx.fillRect(0, y - 7, W, 7);
      ctx.beginPath(); ctx.moveTo(2, y - 6); ctx.lineTo(cx, y - 1); ctx.lineTo(W - 2, y - 6); stroke(ctx, 0.9, '#7C5A3A');
      for (let i = 0; i <= 6; i++) { const t = i / 6; const x = 2 + t * (W - 4); const yy = y - 6 + (1 - Math.abs(t - 0.5) * 2) * 5; seg(ctx, x, yy - 1.5, x, yy + 1.2, 0.5); }
      break;
    case 'quarry':
      for (const [x, yy, w, h] of [[2, y - 4, 5, 4], [7, y - 4, 5, 4], [4.5, y - 8, 5, 4], [12, y - 3, 4, 3]]) {
        ctx.beginPath(); ctx.rect(x, yy, w, h); ctx.fillStyle = WALL.stone; ctx.fill(); stroke(ctx, 0.6);
        seg(ctx, x + w * 0.6, yy, x + w * 0.6, yy + h, 0.3, 'rgba(59,42,28,0.5)');
      }
      break;
    case 'mint':
      ctx.beginPath(); ctx.arc(cx, y - 6, 6, 0, 7); ctx.fillStyle = '#D8C48E'; ctx.fill(); stroke(ctx, 0.9, '#8A6E2A');
      ctx.beginPath(); ctx.arc(cx, y - 6, 4.6, 0, 7); stroke(ctx, 0.4, '#8A6E2A');
      seg(ctx, cx, y - 9.5, cx, y - 2.5, 0.9, '#6B5420'); seg(ctx, cx - 3.5, y - 6, cx + 3.5, y - 6, 0.9, '#6B5420');
      for (let i = 0; i < 4; i++) { const a = Math.PI / 4 + i * Math.PI / 2; ctx.beginPath(); ctx.arc(cx + Math.cos(a) * 2.6, y - 6 + Math.sin(a) * 2.6, 0.55, 0, 7); ctx.fillStyle = '#6B5420'; ctx.fill(); }
      break;
    case 'market':
      seg(ctx, 3, y, 3, y - 7, 0.7); seg(ctx, W - 3, y, W - 3, y - 7, 0.7);
      ctx.beginPath(); ctx.moveTo(1, y - 7); ctx.lineTo(W - 1, y - 7); ctx.lineTo(W - 3, y - 11); ctx.lineTo(3, y - 11); ctx.closePath();
      ctx.fillStyle = '#C46B4F'; ctx.fill(); stroke(ctx, 0.7);
      for (let i = 0; i < 4; i++) ctx.fillStyle = '#EFE3C6', ctx.fillRect(4 + i * 3, y - 11, 1.4, 4);
      ctx.fillStyle = '#9C7651'; ctx.fillRect(4, y - 3.5, W - 8, 2);
      break;
    case 'pasture':
      for (let i = 0; i < 3; i++) sheep(ctx, 4 + i * 5, y - (i % 2) * 2.5, r);
      break;
    case 'woodland_use':
      pig(ctx, cx, y - 1, r);
      break;
    default:
      ctx.beginPath(); ctx.arc(cx, y - 6, 4, 0, 7); stroke(ctx, 0.8);
  }
  ctx.restore();
  return { w: (W + pad * 2) * S, h: (H + pad * 2) * S, ax: (pad + cx) * S, ay: (pad + y) * S };
}

function sheep(ctx, x, y, r) {
  ctx.beginPath(); ctx.ellipse(x, y - 2.4, 2.4, 1.6, 0, 0, 7); ctx.fillStyle = '#F4EEDC'; ctx.fill(); ctx.lineWidth = 0.5; ctx.strokeStyle = INK; ctx.stroke();
  ctx.beginPath(); ctx.ellipse(x + 2.4, y - 3, 0.8, 0.65, 0, 0, 7); ctx.fillStyle = INK; ctx.fill();
  seg(ctx, x - 1.3, y - 1, x - 1.3, y + 0.2, 0.4); seg(ctx, x + 1.2, y - 1, x + 1.2, y + 0.2, 0.4);
}

function pig(ctx, x, y, r) {
  ctx.beginPath(); ctx.ellipse(x, y - 2.6, 3.2, 2.0, 0, 0, 7); ctx.fillStyle = '#C9A08A'; ctx.fill(); ctx.lineWidth = 0.5; ctx.strokeStyle = INK; ctx.stroke();
  ctx.beginPath(); ctx.ellipse(x + 3.4, y - 2.6, 0.7, 0.9, 0, 0, 7); ctx.stroke();
  seg(ctx, x - 2, y - 1, x - 2, y + 0.3, 0.45); seg(ctx, x + 1.8, y - 1, x + 1.8, y + 0.3, 0.45);
}

// ------------------------------------------------------------------ армии (14 §6.2)

export function drawArmy(ctx, x, y, opts) {
  // Миниатюра: 3 фигурки с копьями и щитами + стяг. Рисуется в рантайме (цвет стяга и фаза шага — динамика).
  const { color = RUBRIC, scale = 1, phase = 0, figures = 3, flip = false, alpha = 1, label } = opts;
  ctx.save();
  ctx.translate(x, y); ctx.scale(scale * (flip ? -1 : 1), scale);
  ctx.globalAlpha = alpha;
  ctx.beginPath(); ctx.ellipse(0, 0.5, 11, 2.4, 0, 0, 7); ctx.fillStyle = 'rgba(59,42,28,0.22)'; ctx.fill();
  for (let i = 0; i < figures; i++) {
    const fx = -6 + i * 6, bob = Math.sin(phase * Math.PI * 2 + i * 1.7) * 0.7;
    const fy = -bob;
    // ноги (шаг)
    const st = Math.sin(phase * Math.PI * 2 + i) * 1.4;
    seg(ctx, fx, fy - 4, fx - st, fy, 0.9); seg(ctx, fx, fy - 4, fx + st, fy, 0.9);
    // тело
    ctx.beginPath(); ctx.moveTo(fx - 1.6, fy - 4); ctx.lineTo(fx + 1.6, fy - 4); ctx.lineTo(fx + 1.1, fy - 9); ctx.lineTo(fx - 1.1, fy - 9); ctx.closePath();
    ctx.fillStyle = '#8C7357'; ctx.fill(); ctx.lineWidth = 0.6; ctx.strokeStyle = INK; ctx.stroke();
    ctx.beginPath(); ctx.arc(fx, fy - 10.4, 1.4, 0, 7); ctx.fillStyle = '#E7D2B4'; ctx.fill(); ctx.stroke();
    ctx.beginPath(); ctx.arc(fx, fy - 11, 1.5, Math.PI, 0); ctx.fillStyle = '#7D7A72'; ctx.fill();
    // копьё
    seg(ctx, fx + 2.2, fy - 1, fx + 3.4, fy - 16, 0.6);
    ctx.beginPath(); ctx.moveTo(fx + 3.4, fy - 16); ctx.lineTo(fx + 2.8, fy - 14.2); ctx.lineTo(fx + 4.0, fy - 14.3); ctx.closePath(); ctx.fillStyle = INK; ctx.fill();
    // щит
    ctx.beginPath(); ctx.arc(fx - 1.6, fy - 6.4, 2.4, 0, 7); ctx.fillStyle = color; ctx.fill(); ctx.lineWidth = 0.6; ctx.stroke();
    ctx.beginPath(); ctx.arc(fx - 1.6, fy - 6.4, 0.6, 0, 7); ctx.fillStyle = '#C9A85C'; ctx.fill();
  }
  // стяг
  const bx = 7.5;
  seg(ctx, bx, 0, bx, -22, 0.8);
  const wave = Math.sin(phase * Math.PI * 2) * 1.2;
  ctx.beginPath(); ctx.moveTo(bx, -22); ctx.quadraticCurveTo(bx + 5, -22 + wave, bx + 10, -21); ctx.lineTo(bx + 8, -18.5); ctx.lineTo(bx + 10, -16); ctx.quadraticCurveTo(bx + 5, -17 + wave, bx, -16.5); ctx.closePath();
  ctx.fillStyle = color; ctx.fill(); ctx.lineWidth = 0.6; ctx.strokeStyle = INK; ctx.stroke();
  ctx.restore();
  if (label) {
    ctx.save(); ctx.font = `600 ${Math.round(10 * scale)}px "Alegreya SC", Georgia, serif`;
    ctx.textAlign = 'center'; ctx.lineWidth = 3; ctx.strokeStyle = 'rgba(242,231,203,0.9)';
    ctx.strokeText(label, x, y + 11 * scale); ctx.fillStyle = INK; ctx.fillText(label, x, y + 11 * scale); ctx.restore();
  }
}

// ------------------------------------------------------------------ атлас

export const SEASONS = ['winter', 'spring', 'summer', 'autumn'];
export const HILL_KINDS = ['hill_s', 'hill_l', 'ridge', 'moor', 'mount'];
export const TREE_SPECIES = ['oak', 'beech', 'conifer', 'willow'];
export const SITE_KINDS = ['royal_vill', 'minster', 'roman_town', 'wic', 'burh', 'village', 'camp', 'ruin', 'battle_site', 'council_site', 'holy_site'];
export const ECO_KINDS = ['saltern', 'lead_mine', 'iron_works', 'tin_works', 'watermill', 'fishery', 'quarry', 'mint', 'market', 'pasture', 'woodland_use'];

// Список всех спрайтов: key → функция рисования (ctx, S) → {w,h,ax,ay}.
export function glyphList() {
  const L = [];
  for (const season of SEASONS) {
    for (const k of HILL_KINDS) for (let v = 0; v < 6; v++) L.push([`${k}.${v}.${season}`, (c, S) => drawHill(c, k, v, season, S)]);
    for (const sp of TREE_SPECIES) for (let v = 0; v < 4; v++) L.push([`${sp}.${v}.${season}`, (c, S) => drawTree(c, sp, v, season, S)]);
    for (const k of ['reed', 'tuft']) for (let v = 0; v < 4; v++) L.push([`${k}.${v}.${season}`, (c, S) => drawReed(c, k, v, season, S)]);
  }
  for (let v = 0; v < 4; v++) L.push([`wave.${v}`, (c, S) => drawWave(c, v, 'summer', S)]);
  for (const k of ['longship', 'trader', 'boat']) for (let f = 0; f < 2; f++) L.push([`ship.${k}.${f}`, (c, S) => drawShip(c, k, f, S)]);
  for (const k of SITE_KINDS) {
    const maxL = ['battle_site', 'council_site', 'holy_site', 'ruin'].includes(k) ? 1 : k === 'camp' ? 2 : k === 'village' || k === 'burh' ? 3 : 4;
    for (let l = 1; l <= maxL; l++) for (const st of ['active', 'burnt', 'abandoned']) {
      if (st === 'burnt' && ['battle_site', 'council_site', 'holy_site', 'ruin'].includes(k)) continue;
      L.push([`v.${k}.${l}.${st}`, (c, S) => drawVignette(c, k, l, st, S)]);
      L.push([`v.${k}.${l}.${st}.snow`, (c, S) => drawVignette(c, k, l, st, S, true)]);
    }
  }
  for (const k of ECO_KINDS) L.push([`eco.${k}`, (c, S) => drawEco(c, k, S)]);
  return L;
}

// Строит атлас: полки (shelf packing) по высоте. scale — пикселей атласа на 1 «точку» рисунка.
export function buildAtlas(scale = 2, maxW = 2048) {
  const items = glyphList();
  const probe = makeCanvas(8, 8).getContext('2d');
  // размеры: рисуем «вхолостую» в маленький холст ради возвращаемых габаритов
  const sized = items.map(([key, fn]) => {
    probe.save(); const m = fn(probe, scale); probe.restore();
    return { key, fn, w: Math.ceil(m.w) + 2, h: Math.ceil(m.h) + 2, ax: m.ax + 1, ay: m.ay + 1 };
  });
  sized.sort((a, b) => b.h - a.h || a.key.localeCompare(b.key));
  let x = 0, y = 0, rowH = 0;
  for (const it of sized) {
    if (x + it.w > maxW) { x = 0; y += rowH; rowH = 0; }
    it.x = x; it.y = y; x += it.w; rowH = Math.max(rowH, it.h);
  }
  const H = y + rowH;
  const canvas = makeCanvas(maxW, H);
  const ctx = canvas.getContext('2d');
  const frames = {};
  for (const it of sized) {
    ctx.save(); ctx.translate(it.x + 1, it.y + 1); it.fn(ctx, scale); ctx.restore();
    frames[it.key] = { x: it.x, y: it.y, w: it.w, h: it.h, ax: it.ax, ay: it.ay };
  }
  return { canvas, frames, scale };
}

export function makeCanvas(w, h) {
  if (typeof OffscreenCanvas !== 'undefined') return new OffscreenCanvas(w, h);
  if (typeof document === 'undefined') return new OffscreenCanvas(w, h); // в воркере
  const c = document.createElement('canvas'); c.width = w; c.height = h; return c;
}

// ------------------------------------------------------------------ стяг войска (19 §2.1–2.5)
// Рисуется в экранных пикселях постоянного размера (ctx уже в CSS-пикселях): 44×64, зона касания 48×64.
// (x, y) — подножие древка (точка войска на карте); полотнище над ним, табличка подписи под ним.

const BANNER_FONT = '"Noto Sans", "PT Sans", system-ui, sans-serif';
const BANNER_DISPLAY = '"Alegreya SC", Georgia, serif';

function bannerPath(ctx, shape, x, y) {
  // y — верх полотнища; полотнище 44×40
  const L = x - 22, R = x + 22, T = y, B = y + 40;
  ctx.beginPath();
  if (shape === 'shield') {
    // круглый щит: умбон рисуется отдельно
    ctx.arc(x, T + 20, 20.5, 0, Math.PI * 2);
  } else if (shape === 'flag') {
    ctx.moveTo(L + 2, T); ctx.lineTo(R - 2, T); ctx.lineTo(R - 2, B - 4); ctx.lineTo(L + 2, B - 4); ctx.closePath();
  } else if (shape === 'swallow') {
    ctx.moveTo(L + 2, T); ctx.lineTo(R - 2, T); ctx.lineTo(R - 2, B); ctx.lineTo(x, B - 11); ctx.lineTo(L + 2, B); ctx.closePath();
  } else {
    // треугольный флажок остриём вниз
    ctx.moveTo(L + 1, T); ctx.lineTo(R - 1, T); ctx.lineTo(x, B + 2); ctx.closePath();
  }
}

/** Значок состояния 14 px (вектор, не шрифт): idle|march|muster|siege|battle|camp|boat|broken. */
export function drawStatusIcon(ctx, x, y, icon, color = INK) {
  if (!icon || icon === 'idle') return false;
  ctx.save(); ctx.translate(x, y);
  ctx.beginPath(); ctx.arc(0, 0, 8, 0, Math.PI * 2); ctx.fillStyle = 'rgba(244,236,216,0.96)'; ctx.fill();
  ctx.lineWidth = 1; ctx.strokeStyle = 'rgba(43,33,24,0.75)'; ctx.stroke();
  ctx.strokeStyle = color; ctx.fillStyle = color; ctx.lineWidth = 1.5; ctx.lineCap = 'round'; ctx.lineJoin = 'round';
  ctx.beginPath();
  switch (icon) {
    case 'march': ctx.moveTo(-4.5, 0); ctx.lineTo(4, 0); ctx.moveTo(1, -3.2); ctx.lineTo(4.5, 0); ctx.lineTo(1, 3.2); ctx.stroke(); break;
    case 'muster': ctx.moveTo(-3.5, -4.5); ctx.lineTo(3.5, -4.5); ctx.lineTo(-3.5, 4.5); ctx.lineTo(3.5, 4.5); ctx.closePath(); ctx.stroke(); ctx.beginPath(); ctx.moveTo(-1.5, 3.6); ctx.lineTo(1.5, 3.6); ctx.lineTo(0, 1.5); ctx.closePath(); ctx.fill(); break;
    case 'siege': ctx.rect(-3.5, -2, 7, 6.5); ctx.moveTo(-3.5, -2); ctx.lineTo(-3.5, -4.5); ctx.lineTo(-1.5, -4.5); ctx.lineTo(-1.5, -3); ctx.lineTo(1.5, -3); ctx.lineTo(1.5, -4.5); ctx.lineTo(3.5, -4.5); ctx.lineTo(3.5, -2); ctx.fill(); break;
    case 'battle': ctx.moveTo(-4.5, -4.5); ctx.lineTo(4.5, 4.5); ctx.moveTo(4.5, -4.5); ctx.lineTo(-4.5, 4.5); ctx.moveTo(-5, 1.5); ctx.lineTo(-1.5, 5); ctx.moveTo(5, 1.5); ctx.lineTo(1.5, 5); ctx.stroke(); break;
    case 'camp': ctx.arc(0, 0, 5, 0.6, Math.PI * 2 - 0.6); ctx.arc(2.6, 0, 3.6, Math.PI * 2 - 1.1, 1.1, true); ctx.closePath(); ctx.fill(); break;
    case 'boat': ctx.moveTo(-5, 1); ctx.quadraticCurveTo(0, 5, 5, 1); ctx.closePath(); ctx.fill(); ctx.beginPath(); ctx.moveTo(0, 1); ctx.lineTo(0, -5); ctx.lineTo(3.5, -1.5); ctx.lineTo(0, -1.5); ctx.stroke(); break;
    case 'broken': ctx.moveTo(-1, -5); ctx.lineTo(1.5, -1); ctx.lineTo(-1.5, 1); ctx.lineTo(1, 5); ctx.stroke(); break;
    default: ctx.arc(0, 0, 2, 0, Math.PI * 2); ctx.fill();
  }
  ctx.restore();
  return true;
}

// Табличка имени цветом отношения (жалоба владельца «показывай цветами»): тёмный тон того же пигмента, что стяг,
// и значок формы слева — кольцо союза, скрещённые клинки врага, «!» угрозы (цвет — не единственный признак).
export const PLATE_TONE = {
  mine: { bg: 'rgba(22,50,96,0.93)', edge: '#E0B12E' },
  ally: { bg: 'rgba(24,84,50,0.93)', edge: '#A8D8B0' },
  enemy: { bg: 'rgba(124,20,14,0.93)', edge: '#F3A593' },
  threat: { bg: 'rgba(146,62,18,0.93)', edge: '#F6C88E' },
  neutral: { bg: 'rgba(58,48,38,0.86)', edge: null },
};

/** Значок отношения 12×12 (вектор): ally — кольцо, enemy — скрещённые клинки, threat — «!», mine — малый щит. */
export function relMark(ctx, kind, x, y, color = '#FBF5E6') {
  if (!kind || kind === 'neutral') return false;
  ctx.save(); ctx.translate(x, y);
  ctx.strokeStyle = color; ctx.fillStyle = color; ctx.lineCap = 'round'; ctx.lineJoin = 'round';
  if (kind === 'ally') { ctx.lineWidth = 1.8; ctx.beginPath(); ctx.arc(0, 0, 4.4, 0, Math.PI * 2); ctx.stroke(); ctx.beginPath(); ctx.arc(0, 0, 1.4, 0, Math.PI * 2); ctx.fill(); }
  else if (kind === 'enemy' || kind === 'war') {
    for (const d of [1, -1]) { ctx.lineWidth = 1.7; ctx.beginPath(); ctx.moveTo(-4.6 * d, -4.6); ctx.lineTo(4 * d, 4); ctx.stroke(); ctx.lineWidth = 1.3; ctx.beginPath(); ctx.moveTo(1.4 * d, 5.4); ctx.lineTo(5.4 * d, 1.4); ctx.stroke(); }
  } else if (kind === 'threat') {
    ctx.lineWidth = 1.4; ctx.beginPath(); ctx.moveTo(0, -5.4); ctx.lineTo(5.6, 4.6); ctx.lineTo(-5.6, 4.6); ctx.closePath(); ctx.stroke();
    ctx.lineWidth = 1.6; ctx.beginPath(); ctx.moveTo(0, -2); ctx.lineTo(0, 1.2); ctx.stroke(); ctx.beginPath(); ctx.arc(0, 3, 0.9, 0, Math.PI * 2); ctx.fill();
  } else if (kind === 'mine') {
    ctx.lineWidth = 1.4; ctx.beginPath(); ctx.moveTo(-4, -4.5); ctx.lineTo(4, -4.5); ctx.lineTo(4, 0); ctx.quadraticCurveTo(4, 4, 0, 5.5); ctx.quadraticCurveTo(-4, 4, -4, 0); ctx.closePath(); ctx.stroke();
  }
  ctx.restore();
  return true;
}

function plate(ctx, x, y, text, { size = 12, sub = '', subSize = 12, italic = false, maxW = 132, edge = null, tone = null, mark = null } = {}) {
  ctx.save();
  let font = `${italic ? 'italic ' : ''}700 ${size}px ${BANNER_FONT}`;
  ctx.font = font;
  let t = text || '';
  const mw = mark && mark !== 'neutral' ? 14 : 0; // место под значок отношения слева
  // тесно — сначала на пункт мельче, потом многоточие
  if (size > 12 && ctx.measureText(t).width > maxW - 12 - mw) { size -= 1; font = `${italic ? 'italic ' : ''}700 ${size}px ${BANNER_FONT}`; ctx.font = font; }
  // тесно — ужимается имя, а число за точкой остаётся целым
  const dot = t.lastIndexOf(' · '), tail = dot > 0 ? t.slice(dot) : '';
  let head = dot > 0 ? t.slice(0, dot) : t;
  while (head.length > 3 && ctx.measureText(t).width > maxW - 12 - mw) { head = head.slice(0, -2).trimEnd() + '…'; t = head + tail; }
  let w = Math.min(maxW, Math.ceil(ctx.measureText(t).width) + 12 + mw);
  let subT = sub;
  if (sub) { ctx.font = `600 ${subSize}px ${BANNER_FONT}`; while (subT.length > 3 && ctx.measureText(subT).width > maxW - 12) subT = subT.slice(0, -2).trimEnd() + '…'; w = Math.max(w, Math.min(maxW, Math.ceil(ctx.measureText(subT).width) + 12)); }
  const sh = subSize + 4;
  const h = sub ? size + 7 + sh - 3 : size + 7;
  const top = y - (sub ? sh - 3 : 0) - (size + 7) / 2;
  ctx.fillStyle = tone ? tone.bg : 'rgba(30,22,16,0.82)';
  ctx.beginPath(); if (ctx.roundRect) ctx.roundRect(x - w / 2, top, w, h, 3); else ctx.rect(x - w / 2, top, w, h); ctx.fill();
  const ed = edge || (tone && tone.edge);
  if (ed) { ctx.strokeStyle = ed; ctx.lineWidth = 1.2; ctx.stroke(); }
  ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  if (subT) { ctx.font = `600 ${subSize}px ${BANNER_FONT}`; ctx.fillStyle = '#FFE3A0'; ctx.fillText(subT, x, top + sh / 2); }
  ctx.font = font; ctx.fillStyle = '#FBF5E6';
  const ty = top + h - (size + 7) / 2 + 0.5;
  if (mw) {
    const tw = Math.min(ctx.measureText(t).width, w - 12 - mw);
    relMark(ctx, mark, x - (tw + mw) / 2 + 5, ty - 0.5, (tone && tone.edge) || '#FBF5E6');
    ctx.fillText(t, x + mw / 2, ty);
  } else ctx.fillText(t, x, ty);
  ctx.restore();
  return { x: x - w / 2, y: top, w, h };
}

function medallionImg(ctx, x, y, r, img, ring) {
  ctx.save();
  ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fillStyle = '#EADDBF'; ctx.fill();
  if (img && img.complete && img.naturalWidth) {
    ctx.save(); ctx.clip();
    const w = r * 2.3, h = w * 1.25;
    ctx.drawImage(img, x - w / 2, y - h * 0.36, w, h);
    ctx.restore();
  }
  ctx.lineWidth = 1.8; ctx.strokeStyle = ring || '#E0B12E'; ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.stroke();
  ctx.restore();
}

function crown(ctx, x, y) {
  // венец 12 px: золотой обруч с тремя зубцами
  ctx.save(); ctx.translate(x, y);
  ctx.beginPath(); ctx.moveTo(-7, 3); ctx.lineTo(-7, -3); ctx.lineTo(-3.5, 0); ctx.lineTo(0, -5); ctx.lineTo(3.5, 0); ctx.lineTo(7, -3); ctx.lineTo(7, 3); ctx.closePath();
  ctx.fillStyle = '#E0B12E'; ctx.fill(); ctx.lineWidth = 1; ctx.strokeStyle = '#5A3E12'; ctx.stroke();
  ctx.fillStyle = '#A3201B'; ctx.beginPath(); ctx.arc(0, 0.5, 1.3, 0, Math.PI * 2); ctx.fill();
  ctx.restore();
}

/** Чёрные крылья ворона за стягом Великого войска. flap −1…1 — взмах. */
function ravenWings(ctx, x, y, flap) {
  for (const d of [-1, 1]) {
    ctx.save(); ctx.translate(x + d * 14, y); ctx.scale(d, 1); ctx.rotate(flap * 0.07);
    ctx.beginPath(); ctx.moveTo(-4, -8); ctx.quadraticCurveTo(12, -24, 29, -22); ctx.lineTo(25, -14); ctx.lineTo(31, -9); ctx.lineTo(24, -4); ctx.lineTo(28, 3); ctx.lineTo(20, 5); ctx.lineTo(21, 13); ctx.lineTo(12, 11); ctx.lineTo(9, 18); ctx.lineTo(-4, 14); ctx.closePath();
    ctx.fillStyle = '#150C0E'; ctx.fill(); ctx.lineWidth = 1.6; ctx.lineJoin = 'round'; ctx.strokeStyle = '#FF7A2E'; ctx.stroke();
    ctx.strokeStyle = 'rgba(255,190,130,0.4)'; ctx.lineWidth = 1; ctx.beginPath(); ctx.moveTo(0, -4); ctx.lineTo(22, -14); ctx.moveTo(0, 2); ctx.lineTo(20, -4); ctx.moveTo(0, 8); ctx.lineTo(16, 5); ctx.stroke();
    ctx.restore();
  }
}

/**
 * Стяг. o: { fill, edge, edgeW, shape, dashed, mark, label, sub, pips: [{band, ink}], nobles: {n, slots, heir},
 * crown, status: {icon, days}, img, img2, realm, selected, pulse (0…1), rumor, mine, dim }.
 * Возвращает зону касания {x, y, w, h}.
 */
export function drawBanner(ctx, x, y, o) {
  const top = y - 64 - (o.selected ? 4 : 0), host = !!o.host;
  ctx.save();
  if (o.dim) ctx.globalAlpha = 0.55;
  // тень под древком
  ctx.beginPath(); ctx.ellipse(x + 3, y + 1, host ? 20 : 12, host ? 5 : 3.4, 0, 0, Math.PI * 2); ctx.fillStyle = 'rgba(10,8,14,0.45)'; ctx.fill();
  // Великое войско: зарево за чёрными крыльями ворона — угрозу видно раньше, чем прочтёшь табличку
  if (host) {
    const R = 50 + 5 * (o.heat || 0), gr = ctx.createRadialGradient(x, top + 26, 6, x, top + 26, R);
    gr.addColorStop(0, `rgba(255,150,40,${0.75 + 0.2 * (o.heat || 0)})`); gr.addColorStop(0.45, 'rgba(226,64,18,0.5)'); gr.addColorStop(1, 'rgba(160,20,8,0)');
    ctx.fillStyle = gr; ctx.fillRect(x - R, top + 26 - R, R * 2, R * 2);
    ravenWings(ctx, x, top + 16, o.flap || 0);
  }
  // древко с золотым навершием
  ctx.strokeStyle = '#24160D'; ctx.lineWidth = 3.4; ctx.lineCap = 'round';
  ctx.beginPath(); ctx.moveTo(x, top - 1); ctx.lineTo(x, y); ctx.stroke();
  ctx.strokeStyle = '#8A5A2C'; ctx.lineWidth = 1.4; ctx.beginPath(); ctx.moveTo(x - 0.4, top); ctx.lineTo(x - 0.4, y - 1); ctx.stroke();
  // полотнище качается: лёгкий перекос от древка вниз, без перерисовки формы
  if (o.sway) ctx.transform(1, 0, o.sway, 1, -o.sway * top, 0);
  // пульс врага у границы / выбор
  if (o.pulse > 0 || o.selected) {
    ctx.save();
    bannerPath(ctx, o.shape, x, top);
    ctx.shadowColor = o.selected ? 'rgba(255,206,92,0.98)' : `rgba(236,60,24,${0.45 + 0.5 * o.pulse})`;
    ctx.shadowBlur = o.selected ? 18 : 10 + 12 * o.pulse;
    ctx.fillStyle = o.fill; ctx.fill();
    ctx.restore();
  }
  // тень полотнища на земле: стяг стоит над картой, а не нарисован на ней (без размытия — дёшево на каждый кадр)
  ctx.save(); ctx.translate(3.5, 5); bannerPath(ctx, o.shape, x, top); ctx.fillStyle = 'rgba(8,8,16,0.42)'; ctx.fill(); ctx.restore();
  // полотнище: сукно со складками, свет слева сверху
  bannerPath(ctx, o.shape, x, top);
  ctx.fillStyle = o.fill; ctx.fill();
  if (host) { ctx.fillStyle = 'rgba(18,8,6,0.62)'; ctx.fill(); }
  const gr = ctx.createLinearGradient(x - 22, top, x + 22, top + 14);
  gr.addColorStop(0, 'rgba(255,244,206,0.42)'); gr.addColorStop(0.24, 'rgba(255,255,255,0.05)'); gr.addColorStop(0.42, 'rgba(255,240,206,0.2)'); gr.addColorStop(0.62, 'rgba(0,0,0,0.12)'); gr.addColorStop(0.78, 'rgba(255,240,206,0.1)'); gr.addColorStop(1, 'rgba(0,0,0,0.36)');
  ctx.fillStyle = gr; ctx.fill();
  // тёмный обвод снаружи держит силуэт на пёстрой земле, по нему — кайма отношения
  const ew = o.edgeW || 2;
  ctx.lineJoin = 'round'; ctx.lineWidth = ew + 2.4; ctx.strokeStyle = 'rgba(18,10,8,0.9)'; ctx.stroke();
  ctx.lineWidth = host ? 3 : ew; ctx.strokeStyle = host ? '#FF8A3C' : o.rel === 'ally' ? '#BFE6B8' : o.rel === 'enemy' ? '#FFC9A0' : o.edge || INK;
  if (o.dashed) ctx.setLineDash([5, 3]);
  ctx.stroke(); ctx.setLineDash([]);
  // перекладина
  ctx.lineWidth = 4; ctx.strokeStyle = '#24160D'; ctx.beginPath(); ctx.moveTo(x - 22, top); ctx.lineTo(x + 22, top); ctx.stroke();
  ctx.lineWidth = 2; ctx.strokeStyle = o.rumor ? '#9A8E7C' : '#D9A43C'; ctx.stroke();
  if (!o.crown) { ctx.beginPath(); ctx.arc(x, top - 3, 2.8, 0, Math.PI * 2); ctx.fillStyle = o.rumor ? '#9A8E7C' : '#F0C45C'; ctx.fill(); ctx.lineWidth = 1; ctx.strokeStyle = '#3A220C'; ctx.stroke(); }
  if (o.shape === 'shield') { ctx.lineWidth = 1; ctx.strokeStyle = 'rgba(0,0,0,0.45)'; ctx.beginPath(); ctx.arc(x, top + 20, 17, 0, Math.PI * 2); ctx.stroke(); }
  // держава: знак 6×6 пигмента державы
  if (o.realm) { ctx.fillStyle = o.realm; ctx.fillRect(x - 17, top + 4, 6, 6); ctx.lineWidth = 0.8; ctx.strokeStyle = '#F4ECD8'; ctx.strokeRect(x - 17, top + 4, 6, 6); }
  const my = top + (o.shape === 'pennant' ? 15 : 18);
  if (o.rumor) {
    ctx.font = `700 22px ${BANNER_DISPLAY}`; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillStyle = '#FBF5E6'; ctx.fillText('?', x, my + 1);
  } else if (o.img2) {
    // два вождя: медальон делится на два полупортрета
    ctx.save(); ctx.beginPath(); ctx.rect(x - 14, my - 14, 14, 28); ctx.clip(); medallionImg(ctx, x - 4, my, 14, o.img, o.ring); ctx.restore();
    ctx.save(); ctx.beginPath(); ctx.rect(x, my - 14, 14, 28); ctx.clip(); medallionImg(ctx, x + 4, my, 14, o.img2, o.ring); ctx.restore();
    ctx.strokeStyle = o.ring || '#E0B12E'; ctx.lineWidth = 1.4; ctx.beginPath(); ctx.moveTo(x, my - 14); ctx.lineTo(x, my + 14); ctx.stroke();
  } else {
    medallionImg(ctx, x, my, 14, o.img, o.ring);
    if (!o.img || !o.img.naturalWidth) { ctx.font = `700 13px ${BANNER_DISPLAY}`; ctx.fillStyle = INK; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText((o.initial || '?').slice(0, 1), x, my + 1); }
  }
  // знать: до 3 точек (золотая — есть, пустая — свободный слот); наследник — с обводкой
  if (o.nobles && o.nobles.slots && !o.rumor) {
    const n = Math.min(3, o.nobles.slots), k = Math.min(n, o.nobles.n || 0);
    const y0 = o.shape === 'pennant' ? my + 15 : top + 36.5;
    for (let i = 0; i < n; i++) {
      const px = x + (i - (n - 1) / 2) * 7;
      ctx.beginPath(); ctx.arc(px, y0, 2.4, 0, Math.PI * 2);
      if (i < k) { ctx.fillStyle = '#E9C24A'; ctx.fill(); ctx.lineWidth = i === 0 && o.nobles.heir ? 1.6 : 0.8; ctx.strokeStyle = i === 0 && o.nobles.heir ? '#FBF5E6' : '#3B2A1C'; ctx.stroke(); }
      else { ctx.lineWidth = 1; ctx.strokeStyle = 'rgba(251,245,230,0.85)'; ctx.stroke(); }
    }
  }
  if (o.crown) crown(ctx, x, top - 4);
  // союз: светлое кольцо вокруг медальона (форма, а не только зелень полотнища)
  if (o.rel === 'ally' && !o.rumor) { ctx.save(); ctx.lineWidth = 1.6; ctx.strokeStyle = '#DDF0DF'; ctx.setLineDash([3, 2]); ctx.beginPath(); ctx.arc(x, my, 17.5, 0, Math.PI * 2); ctx.stroke(); ctx.restore(); }
  // войско в войне: клинки справа на полотнище — алые в нашей войне, бурые в чужой («воюют не с нами»)
  if (o.war && o.rel !== 'mine') {
    ctx.save(); ctx.translate(x + 21, top + 24);
    ctx.beginPath(); ctx.arc(0, 0, 7.5, 0, Math.PI * 2); ctx.fillStyle = o.war === 'mine' ? '#7C140E' : '#5A4A3A'; ctx.fill();
    ctx.lineWidth = 1; ctx.strokeStyle = 'rgba(251,245,230,0.9)'; ctx.stroke();
    ctx.restore();
    relMark(ctx, 'war', x + 21, top + 24, '#FBF5E6');
  }
  // значки видов отрядов под полотнищем (10×10, до трёх)
  const pips = (o.pips || []).slice(0, 3);
  if (pips.length) {
    const w = pips.length * 10 + (pips.length - 1) * 2;
    let px = x - w / 2; const py = top + 43;
    for (const p of pips) {
      ctx.fillStyle = p.band || '#7A5634'; ctx.fillRect(px, py, 10, 10);
      ctx.lineWidth = 1; ctx.strokeStyle = 'rgba(30,22,16,0.9)'; ctx.strokeRect(px + 0.5, py + 0.5, 9, 9);
      ctx.fillStyle = p.ink || '#F4ECD8';
      if (p.mark === 'heavy') ctx.fillRect(px + 3, py + 3, 4, 4);
      else if (p.mark === 'spear') ctx.fillRect(px + 4.5, py + 2, 1.2, 6);
      else if (p.mark === 'bow') { ctx.beginPath(); ctx.arc(px + 4, py + 5, 3, -1.2, 1.2); ctx.lineWidth = 1.2; ctx.strokeStyle = p.ink || '#F4ECD8'; ctx.stroke(); }
      else { ctx.beginPath(); ctx.arc(px + 5, py + 5, 1.5, 0, Math.PI * 2); ctx.fill(); }
      px += 12;
    }
  }
  // значок состояния справа сверху
  if (o.status && o.status.icon) drawStatusIcon(ctx, x + 22, top + 1, o.status.icon, o.statusColor || INK);
  if (o.mark && !o.status) { /* значок отношения пишется на полотнище только без значка состояния */ }
  if (o.sway) ctx.transform(1, 0, -o.sway, 1, o.sway * top, 0);
  // табличка; в веере соседние таблички уходят на второй ряд (plateDy) с тонким поводком
  if (o.plateDy) { ctx.strokeStyle = 'rgba(30,22,16,0.6)'; ctx.lineWidth = 1; ctx.beginPath(); ctx.moveTo(x, y + 2); ctx.lineTo(x, y + o.plateDy + 2); ctx.stroke(); }
  const tone = PLATE_TONE[o.rel] || (o.mine ? PLATE_TONE.mine : null);
  const pr = plate(ctx, x, y + 11 + (o.plateDy || 0), o.label, { size: o.mine ? 13 : 12, sub: o.sub, italic: !!o.rumor, edge: o.mine ? '#E0B12E' : null, maxW: o.plateMax || 132, tone, mark: o.rel === 'mine' ? null : o.rel });
  ctx.restore();
  return { x: x - 24, y: top - (o.crown ? 8 : host ? 6 : 0), w: 48, h: Math.max(64, pr.y + pr.h - top), plate: pr };
}

/** Булавка при малом масштабе (ppk < 0,6): кружок Ø24 цвета отношения с числом в тысячах; у войска правителя — «★». */
export function drawArmyDot(ctx, x, y, o) {
  ctx.save();
  ctx.font = `700 12px ${BANNER_FONT}`; // число не мельче 12 точек: кружок вытягивается под него
  const hw = Math.max(13, ctx.measureText(o.text).width / 2 + 6);
  const pill = () => { ctx.beginPath(); if (ctx.roundRect) ctx.roundRect(x - hw, y - 25, hw * 2, 26, 13); else ctx.rect(x - hw, y - 25, hw * 2, 26); };
  pill(); ctx.fillStyle = o.fill; ctx.fill(); ctx.lineWidth = (o.edgeW || 2) + 2; ctx.strokeStyle = 'rgba(18,10,8,0.85)'; ctx.stroke();
  ctx.lineWidth = o.edgeW || 2; ctx.strokeStyle = o.edge || INK; if (o.dashed) ctx.setLineDash([3, 2]); ctx.stroke(); ctx.setLineDash([]);
  ctx.fillStyle = '#FBF5E6'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  ctx.fillText(o.text, x, y - 11.5);
  if (o.star) { ctx.font = `700 13px ${BANNER_FONT}`; ctx.fillStyle = '#FFD768'; ctx.fillText('★', x + hw, y - 24); }
  // значок отношения у кружка (форма, а не только цвет): кольцо союза, клинки врага, «!» угрозы
  if (o.rel === 'ally') { ctx.lineWidth = 1.4; ctx.strokeStyle = '#2F7D4F'; ctx.setLineDash([3, 2]); ctx.beginPath(); ctx.arc(x, y - 12, hw + 4, 0, Math.PI * 2); ctx.stroke(); ctx.setLineDash([]); }
  else if (o.rel === 'enemy' || o.rel === 'threat') { ctx.beginPath(); ctx.arc(x - hw, y - 23, 7, 0, Math.PI * 2); ctx.fillStyle = '#1E1612'; ctx.fill(); relMark(ctx, o.rel, x - hw, y - 23, '#FBF5E6'); }
  ctx.restore();
  return { x: x - hw - 1, y: y - 26, w: hw * 2 + 2, h: 28 };
}

/** Булавка двора (§2.5): портрет Ø30 и подпись «Этельред — при дворе · Винчестер»; у наследника — малая с буквой «Н». */
export function drawPin(ctx, x, y, o) {
  ctx.save();
  const r = o.small ? 10 : 15;
  const cy = y - r - 8;
  ctx.beginPath(); ctx.moveTo(x - 5, cy + r - 2); ctx.lineTo(x, y); ctx.lineTo(x + 5, cy + r - 2); ctx.closePath(); ctx.fillStyle = '#E0B12E'; ctx.fill();
  ctx.lineWidth = 1; ctx.strokeStyle = '#5A3E12'; ctx.stroke();
  if (o.small) {
    ctx.beginPath(); ctx.arc(x, cy, r, 0, Math.PI * 2); ctx.fillStyle = '#2E5FA8'; ctx.fill(); ctx.lineWidth = 2; ctx.strokeStyle = '#E0B12E'; ctx.stroke();
    ctx.font = `700 12px ${BANNER_DISPLAY}`; ctx.fillStyle = '#FBF5E6'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText(o.letter || 'Н', x, cy + 1);
  } else {
    medallionImg(ctx, x, cy, r, o.img, '#E0B12E');
    ctx.lineWidth = 2.4; ctx.strokeStyle = '#E0B12E'; ctx.beginPath(); ctx.arc(x, cy, r + 1, 0, Math.PI * 2); ctx.stroke();
    if (o.crown) crown(ctx, x, cy - r - 3);
  }
  const pr = o.label ? plate(ctx, x, y + 10, o.label, { size: 12, maxW: 240, edge: '#E0B12E' }) : null;
  ctx.restore();
  return { x: x - r - 2, y: cy - r - (o.crown ? 8 : 2), w: 2 * r + 4, h: y - (cy - r) + (pr ? pr.h + 4 : 0) };
}

function miniFlag(ctx, x, y, color, edge, flip) {
  ctx.save(); ctx.translate(x, y); if (flip) ctx.scale(-1, 1);
  ctx.strokeStyle = '#3B2A1C'; ctx.lineWidth = 1.4; ctx.beginPath(); ctx.moveTo(0, 8); ctx.lineTo(0, -12); ctx.stroke();
  ctx.beginPath(); ctx.moveTo(0, -15); ctx.lineTo(17, -15); ctx.lineTo(17, -1); ctx.lineTo(8.5, -5); ctx.lineTo(0, -1); ctx.closePath();
  ctx.fillStyle = color; ctx.fill(); ctx.lineWidth = 3; ctx.strokeStyle = '#1A0C08'; ctx.stroke(); ctx.lineWidth = 1.2; ctx.strokeStyle = edge || '#1E1612'; ctx.stroke();
  ctx.restore();
}

/**
 * Битва на карте — самое заметное, что на ней есть: костёр лучей за сургучной печатью, золотые клинки, стяги сторон,
 * искры. pulse 0…1, spin — поворот лучей, sparks — фаза искр 0…1 (null — без искр). Чужая битва — без огня, серая.
 */
export function drawBattleSeal(ctx, x, y, o) {
  const ours = o.mine !== false, hot = ours && o.phased, p = o.pulse || 0, s = ours ? 1.14 + (hot ? 0.07 : 0.03) * p : 0.86;
  if (ours) {
    const R = (hot ? 78 : 56) + 9 * p, gl = ctx.createRadialGradient(x, y, 8, x, y, R);
    gl.addColorStop(0, `rgba(255,214,110,${0.85 + 0.15 * p})`); gl.addColorStop(0.35, `rgba(255,120,30,${0.6 + 0.2 * p})`); gl.addColorStop(1, 'rgba(200,24,8,0)');
    ctx.save(); ctx.fillStyle = gl; ctx.fillRect(x - R, y - R, R * 2, R * 2);
    ctx.translate(x, y); ctx.rotate(o.spin || 0);
    const n = 14; ctx.beginPath();
    for (let i = 0; i < n; i++) { const a = (i / n) * Math.PI * 2, L = (i % 2 ? 41 : 53) + 5 * p; ctx.moveTo(Math.cos(a - 0.1) * 26, Math.sin(a - 0.1) * 26); ctx.lineTo(Math.cos(a) * L, Math.sin(a) * L); ctx.lineTo(Math.cos(a + 0.1) * 26, Math.sin(a + 0.1) * 26); }
    ctx.fillStyle = '#FFCB52'; ctx.strokeStyle = 'rgba(130,24,8,0.85)'; ctx.lineWidth = 1.6; ctx.stroke(); ctx.fill(); ctx.restore();
  }
  ctx.save(); ctx.translate(x, y); ctx.scale(s, s);
  // сургуч: неровный край
  ctx.beginPath();
  for (let i = 0; i <= 24; i++) { const a = (i / 24) * Math.PI * 2, r = 26 + (i % 2 ? 1.6 : -0.6); ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r); }
  ctx.closePath();
  const gr = ctx.createRadialGradient(-8, -9, 3, 0, 0, 28);
  // наша битва — алый сургуч; чужая — серо-бурый (не наша война); итог прошедшей — темнее
  gr.addColorStop(0, !ours ? '#A89C8A' : o.phased ? '#F0563A' : '#C25036'); gr.addColorStop(0.55, !ours ? '#6E6456' : o.phased ? '#B42418' : '#8A2A1A'); gr.addColorStop(1, !ours ? '#3E382F' : '#5C0E0A');
  ctx.fillStyle = gr; ctx.fill(); ctx.lineWidth = 2; ctx.strokeStyle = 'rgba(30,6,4,0.95)'; ctx.stroke();
  ctx.beginPath(); ctx.arc(0, 0, 20.5, 0, Math.PI * 2); ctx.lineWidth = 1.6; ctx.strokeStyle = ours ? '#F0C45C' : 'rgba(236,224,200,0.6)'; ctx.stroke();
  // клинки: сталь с бликом, золотые рукояти
  ctx.lineCap = 'round';
  for (const d of [1, -1]) {
    ctx.lineWidth = 6; ctx.strokeStyle = 'rgba(40,6,4,0.75)'; ctx.beginPath(); ctx.moveTo(-14 * d, -14); ctx.lineTo(12 * d, 12); ctx.stroke();
    ctx.lineWidth = 3.4; ctx.strokeStyle = '#E8EEF4'; ctx.beginPath(); ctx.moveTo(-14 * d, -14); ctx.lineTo(8 * d, 8); ctx.stroke();
    ctx.lineWidth = 1.2; ctx.strokeStyle = '#8FA3B8'; ctx.beginPath(); ctx.moveTo(-12.4 * d, -13.2); ctx.lineTo(8 * d, 7.2); ctx.stroke();
    ctx.strokeStyle = ours ? '#FFD35C' : '#CDBB94'; ctx.lineWidth = 3; ctx.beginPath(); ctx.moveTo(3.4 * d, 11.4); ctx.lineTo(11.4 * d, 3.4); ctx.stroke(); ctx.beginPath(); ctx.moveTo(9 * d, 9); ctx.lineTo(13 * d, 13); ctx.stroke();
  }
  ctx.restore();
  if (hot && o.sparks != null) for (let i = 0; i < 9; i++) { // искры летят вверх
    const t = (o.sparks + i * 0.377) % 1, a = i * 2.4, sx = x + Math.cos(a) * (22 + 16 * t) + Math.sin(t * 7 + i) * 3, sy = y + Math.sin(a) * 18 - t * 46;
    ctx.globalAlpha = 1 - t; ctx.fillStyle = i % 2 ? '#FFE79A' : '#FF9A3C'; ctx.beginPath(); ctx.arc(sx, sy, 2.1 - t, 0, Math.PI * 2); ctx.fill(); ctx.globalAlpha = 1;
  }
  miniFlag(ctx, x - (ours ? 33 : 27), y + 2, o.attColor, o.attEdge, true);
  miniFlag(ctx, x + (ours ? 33 : 27), y + 2, o.defColor, o.defEdge, false);
  const pr = plate(ctx, x, y + (ours ? 44 : 38) + (o.sub ? 8 : 0), o.label || 'Битва', { size: 13, sub: o.sub || '', subSize: 12, maxW: 230, tone: ours ? PLATE_TONE.enemy : PLATE_TONE.neutral });
  return { x: x - 34, y: y - 34, w: 68, h: 68 + pr.h + (o.sub ? 8 : 0) };
}

/** Фишка «+N» стопки (> 4 войск в графстве). */
export function drawStackChip(ctx, x, y, n) {
  ctx.save();
  ctx.beginPath(); if (ctx.roundRect) ctx.roundRect(x - 15, y - 44, 30, 26, 4); else ctx.rect(x - 15, y - 44, 30, 26);
  ctx.fillStyle = 'rgba(30,22,16,0.88)'; ctx.fill(); ctx.lineWidth = 1.2; ctx.strokeStyle = '#E0B12E'; ctx.stroke();
  ctx.font = `700 13px ${BANNER_FONT}`; ctx.fillStyle = '#FBF5E6'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText('+' + n, x, y - 30.5);
  ctx.restore();
  return { x: x - 24, y: y - 64, w: 48, h: 64 };
}
