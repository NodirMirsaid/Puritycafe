// Карта на canvas (S1): пергамент, чернила, красные рубрики. Только отображение — никакой игровой логики.
// Мир в координатах проекции прототипа (viewBox 0 0 760 885), ячейки графств — Вороной по центрам,
// обрезанный береговой линией (Великобритания и Ирландия отдельно, как в docs/prototype).

const SUPPLY = { green: '#3F7A4A', yellow: '#C7862E', red: '#B4332A' };
const FALLBACK = ['#8C7A5B', '#7E6A8A', '#5E8A86', '#A0705A', '#6C7C4E', '#8A5C6A', '#5A6E8C', '#9A8650', '#6F6A5E', '#9B6B4E'];
const TINT = { winter: 'rgba(214,226,238,0.20)', spring: 'rgba(150,180,110,0.07)', summer: 'rgba(240,206,120,0.06)', autumn: 'rgba(176,108,52,0.10)' };

function css(name) { return getComputedStyle(document.documentElement).getPropertyValue(name).trim(); }
function hashStr(s) { let h = 2166136261; for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); } return h >>> 0; }

function polyOf(sub) {
  const pts = [];
  sub.replace(/(-?\d+\.?\d*)[ ,](-?\d+\.?\d*)/g, (_, x, y) => { pts.push([Number(x), Number(y)]); return ''; });
  return pts;
}
function inPoly(pt, poly) {
  let inside = false;
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
    const [xi, yi] = poly[i]; const [xj, yj] = poly[j];
    if (((yi > pt[1]) !== (yj > pt[1])) && (pt[0] < ((xj - xi) * (pt[1] - yi)) / (yj - yi) + xi)) inside = !inside;
  }
  return inside;
}
/** Ячейка Вороного: прямоугольник, обрезанный полуплоскостями «ближе к своему центру» (Сазерленд — Ходжмен). */
function voronoiCell(i, sites, box) {
  let poly = [[box[0], box[1]], [box[2], box[1]], [box[2], box[3]], [box[0], box[3]]];
  const [px, py] = sites[i];
  for (let k = 0; k < sites.length && poly.length; k++) {
    if (k === i) continue;
    const [qx, qy] = sites[k];
    const nx = qx - px; const ny = qy - py;
    const c = (nx * (px + qx)) / 2 + (ny * (py + qy)) / 2;
    const out = [];
    for (let a = 0; a < poly.length; a++) {
      const A = poly[a]; const B = poly[(a + 1) % poly.length];
      const da = nx * A[0] + ny * A[1] - c; const db = nx * B[0] + ny * B[1] - c;
      if (da <= 0) out.push(A);
      if ((da <= 0) !== (db <= 0)) { const t = da / (da - db); out.push([A[0] + t * (B[0] - A[0]), A[1] + t * (B[1] - A[1])]); }
    }
    poly = out;
  }
  return poly;
}

export class MapView {
  constructor(canvas, mapData, staticData, handlers) {
    this.cv = canvas;
    this.ctx = canvas.getContext('2d');
    this.h = handlers;
    this.data = mapData;
    this.names = {};
    for (const c of staticData.counties) this.names[c.id] = c.name.replace(/\s*\(.*\)\s*$/, '');
    this.colorTokens = mapData.colorTokens || {};
    this.c = {};
    for (const c of mapData.counties) this.c[c.id] = c;
    this.state = null;
    this.armyPos = {};
    this.selCounty = null;
    this.selArmy = null;
    this.preview = null;
    this.hint = null;
    this.season = 'winter';
    this.cam = { s: 1, x: 0, y: 0 };
    this.dirty = true;
    this.colors = { sea: css('--map-sea') || '#BCC3B4', land: css('--map-land') || '#E6D7B5', ink: css('--ink') || '#1E1A16', muted: css('--ink-muted') || '#5A4E40', rubric: css('--rubric') || '#A3281D', gold: css('--metal-gold') || '#C99A3B', sheet: css('--bg-sheet') || '#EFE3C8' };
    this.buildGeometry();
    this.bindInput();
    this.resize();
    window.addEventListener('resize', () => this.resize());
  }

  buildGeometry() {
    const path = this.data.coast;
    this.coast = new Path2D(path);
    const subs = path.split(/(?=M)/).filter((p) => p.trim());
    const polys = subs.map(polyOf);
    const bbox = polys.map((p) => p.reduce((b, [x, y]) => [Math.min(b[0], x), Math.min(b[1], y), Math.max(b[2], x), Math.max(b[3], y)], [1e9, 1e9, -1e9, -1e9]));
    const dublin = (this.c['cty.dublin'] || this.data.counties[0]).xy;
    const ie = polys.findIndex((p) => inPoly(dublin, p));
    const continent = bbox.findIndex((b) => b[2] >= 760);
    this.clipGb = new Path2D(subs.filter((_, k) => k !== ie && k !== continent).join(''));
    this.clipIe = new Path2D(ie >= 0 ? subs[ie] : '');
    const box = [-20, -20, 780, 905];
    this.cells = {};
    const groups = [this.data.counties.filter((c) => !c.irish), this.data.counties.filter((c) => c.irish)];
    groups.forEach((list, g) => {
      const sites = list.map((c) => c.xy);
      list.forEach((c, i) => {
        const poly = voronoiCell(i, sites, box);
        const p = new Path2D();
        poly.forEach(([x, y], k) => (k ? p.lineTo(x, y) : p.moveTo(x, y)));
        p.closePath();
        this.cells[c.id] = { poly, path: p, irish: g === 1, sites, index: i, list };
      });
    });
    // Соседи по общей стороне — для границ держав.
    this.edges = [];
    for (const c of this.data.counties) {
      const cell = this.cells[c.id];
      const { poly } = cell;
      for (let a = 0; a < poly.length; a++) {
        const A = poly[a]; const B = poly[(a + 1) % poly.length];
        const mx = (A[0] + B[0]) / 2; const my = (A[1] + B[1]) / 2;
        const dx = B[0] - A[0]; const dy = B[1] - A[1];
        const len = Math.hypot(dx, dy) || 1;
        const ox = mx + (dy / len) * 0.8; const oy = my - (dx / len) * 0.8;
        const ox2 = mx - (dy / len) * 0.8; const oy2 = my + (dx / len) * 0.8;
        const other = this.nearest(cell.list, [ox, oy], c.id) || this.nearest(cell.list, [ox2, oy2], c.id);
        if (other && other > c.id) this.edges.push({ a: c.id, b: other, A, B });
      }
    }
    // Узор моря.
    const pc = document.createElement('canvas'); pc.width = 28; pc.height = 14;
    const px = pc.getContext('2d');
    px.strokeStyle = 'rgba(90,78,64,0.35)'; px.lineWidth = 1;
    px.beginPath(); px.moveTo(0, 8); px.bezierCurveTo(4.6, 4, 9.4, 4, 14, 8); px.bezierCurveTo(18.6, 12, 23.4, 12, 28, 8); px.stroke();
    this.wave = this.ctx.createPattern(pc, 'repeat');
  }

  nearest(list, pt, self) {
    let best = null; let bd = 1e18; let selfD = 1e18;
    for (const c of list) {
      const d = (c.xy[0] - pt[0]) ** 2 + (c.xy[1] - pt[1]) ** 2;
      if (c.id === self) { selfD = d; continue; }
      if (d < bd) { bd = d; best = c.id; }
    }
    return bd < selfD ? best : null;
  }

  realmColor(key) {
    if (!key) return null;
    const tok = this.colorTokens[key];
    if (tok) { const v = css('--' + tok); if (v) return v; }
    return FALLBACK[hashStr(key) % FALLBACK.length];
  }

  resize() {
    const r = this.cv.getBoundingClientRect();
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    this.dpr = dpr;
    this.w = Math.max(1, r.width); this.hgt = Math.max(1, r.height);
    this.cv.width = Math.round(this.w * dpr); this.cv.height = Math.round(this.hgt * dpr);
    if (!this.fitted) this.fit();
    this.dirty = true;
  }

  fit(ids) {
    const list = ids && ids.length ? ids.map((i) => this.c[i]).filter(Boolean) : this.data.counties;
    let [x0, y0, x1, y1] = list.reduce((b, c) => [Math.min(b[0], c.xy[0]), Math.min(b[1], c.xy[1]), Math.max(b[2], c.xy[0]), Math.max(b[3], c.xy[1])], [1e9, 1e9, -1e9, -1e9]);
    const pad = 70; x0 -= pad; y0 -= pad; x1 += pad; y1 += pad;
    const s = Math.min(this.w / (x1 - x0), (this.hgt - 40) / (y1 - y0));
    this.cam.s = Math.max(0.35, Math.min(6, s));
    this.cam.x = this.w / 2 - ((x0 + x1) / 2) * this.cam.s;
    this.cam.y = this.hgt / 2 - ((y0 + y1) / 2) * this.cam.s;
    this.fitted = true;
    this.dirty = true;
  }

  centerOn(id) {
    const c = this.c[id]; if (!c) return;
    this.cam.x = this.w / 2 - c.xy[0] * this.cam.s;
    this.cam.y = this.hgt * 0.4 - c.xy[1] * this.cam.s;
    this.dirty = true;
  }

  toScreen([x, y]) { return [x * this.cam.s + this.cam.x, y * this.cam.s + this.cam.y]; }
  toWorld(sx, sy) { return [(sx - this.cam.x) / this.cam.s, (sy - this.cam.y) / this.cam.s]; }

  setState(st) {
    this.state = st;
    this.season = st.season || this.season;
    this.counties = {};
    for (const c of st.map.counties) this.counties[c.id] = c;
    const seen = {};
    for (const a of st.map.armies) {
      seen[a.id] = true;
      const tgt = this.armyTarget(a);
      if (!this.armyPos[a.id] || !tgt) this.armyPos[a.id] = tgt ? [tgt[0], tgt[1]] : null;
    }
    for (const k of Object.keys(this.armyPos)) if (!seen[k]) delete this.armyPos[k];
    this.dirty = true;
  }

  armyTarget(a) {
    const A = this.c[a.loc]; if (!A) return null;
    if (!a.next || !this.c[a.next]) return A.xy;
    const B = this.c[a.next].xy; const t = a.t || 0;
    return [A.xy[0] + (B[0] - A.xy[0]) * t, A.xy[1] + (B[1] - A.xy[1]) * t];
  }

  // ── Ввод: перетаскивание, щипок, колесо, тап ──────────────────────────────
  bindInput() {
    const cv = this.cv;
    const ptrs = new Map();
    let pinch = null; let moved = 0; let down = null;
    cv.addEventListener('pointerdown', (e) => {
      cv.setPointerCapture(e.pointerId);
      ptrs.set(e.pointerId, [e.offsetX, e.offsetY]);
      if (ptrs.size === 1) { down = [e.offsetX, e.offsetY]; moved = 0; }
      if (ptrs.size === 2) {
        const [p, q] = [...ptrs.values()];
        pinch = { d: Math.hypot(p[0] - q[0], p[1] - q[1]), s: this.cam.s, mid: [(p[0] + q[0]) / 2, (p[1] + q[1]) / 2], cam: { ...this.cam } };
        moved = 99;
      }
    });
    cv.addEventListener('pointermove', (e) => {
      if (!ptrs.has(e.pointerId)) return;
      const prev = ptrs.get(e.pointerId);
      ptrs.set(e.pointerId, [e.offsetX, e.offsetY]);
      if (ptrs.size === 2 && pinch) {
        const [p, q] = [...ptrs.values()];
        const d = Math.hypot(p[0] - q[0], p[1] - q[1]);
        const s = Math.max(0.35, Math.min(8, pinch.s * d / pinch.d));
        const w = [(pinch.mid[0] - pinch.cam.x) / pinch.cam.s, (pinch.mid[1] - pinch.cam.y) / pinch.cam.s];
        const mid = [(p[0] + q[0]) / 2, (p[1] + q[1]) / 2];
        this.cam.s = s; this.cam.x = mid[0] - w[0] * s; this.cam.y = mid[1] - w[1] * s;
        this.dirty = true;
      } else if (ptrs.size === 1) {
        const dx = e.offsetX - prev[0]; const dy = e.offsetY - prev[1];
        moved += Math.abs(dx) + Math.abs(dy);
        if (moved > 8) { this.cam.x += dx; this.cam.y += dy; this.dirty = true; }
      }
    });
    const up = (e) => {
      if (!ptrs.has(e.pointerId)) return;
      ptrs.delete(e.pointerId);
      if (ptrs.size < 2) pinch = null;
      if (ptrs.size === 0 && moved <= 8 && down) this.tap(down[0], down[1]);
      if (ptrs.size === 0) down = null;
    };
    cv.addEventListener('pointerup', up);
    cv.addEventListener('pointercancel', (e) => { ptrs.delete(e.pointerId); pinch = null; down = null; });
    cv.addEventListener('wheel', (e) => {
      e.preventDefault();
      const f = Math.exp(-e.deltaY * 0.0015);
      const s = Math.max(0.35, Math.min(8, this.cam.s * f));
      const w = this.toWorld(e.offsetX, e.offsetY);
      this.cam.s = s; this.cam.x = e.offsetX - w[0] * s; this.cam.y = e.offsetY - w[1] * s;
      this.dirty = true;
    }, { passive: false });
  }

  hitArmy(sx, sy) {
    if (!this.state) return null;
    let best = null; let bd = 26 * 26;
    for (const b of this.banners || []) {
      const d = (b.x - sx) ** 2 + (b.y - 14 - sy) ** 2;
      if (d < bd) { bd = d; best = b.army; }
    }
    return best;
  }

  hitCounty(sx, sy) {
    const [wx, wy] = this.toWorld(sx, sy);
    const ctx = this.ctx;
    ctx.save(); ctx.setTransform(1, 0, 0, 1, 0, 0);
    let hit = null;
    if (ctx.isPointInPath(this.coast, wx, wy)) {
      for (const id of Object.keys(this.cells)) {
        const cell = this.cells[id];
        if (ctx.isPointInPath(cell.path, wx, wy) && ctx.isPointInPath(cell.irish ? this.clipIe : this.clipGb, wx, wy)) { hit = id; break; }
      }
    }
    ctx.restore();
    return hit;
  }

  tap(sx, sy) {
    const army = this.hitArmy(sx, sy);
    const county = this.hitCounty(sx, sy);
    this.h.onTap({ army, county, x: sx, y: sy });
  }

  /** Экранная точка центра графства (для проверок и подсказок). */
  screenOf(id) { const c = this.c[id]; return c ? this.toScreen(c.xy) : null; }

  // ── Отрисовка ────────────────────────────────────────────────────────────
  frame(dt) {
    let moving = false;
    if (this.state) {
      const k = Math.min(1, dt * 6);
      for (const a of this.state.map.armies) {
        const tgt = this.armyTarget(a); const p = this.armyPos[a.id];
        if (!tgt || !p) continue;
        const dx = tgt[0] - p[0]; const dy = tgt[1] - p[1];
        if (Math.abs(dx) + Math.abs(dy) > 0.05) { p[0] += dx * k; p[1] += dy * k; moving = true; } else { p[0] = tgt[0]; p[1] = tgt[1]; }
      }
    }
    const pulse = this.state && this.state.map.counties.some((c) => c.siege && c.siege.fork);
    if (moving || pulse || this.preview) this.dirty = true;
    if (this.dirty) { this.draw(); this.dirty = false; }
  }

  draw() {
    const ctx = this.ctx; const { s, x, y } = this.cam; const dpr = this.dpr; const C = this.colors;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = C.sea; ctx.fillRect(0, 0, this.w, this.hgt);
    ctx.setTransform(dpr * s, 0, 0, dpr * s, dpr * x, dpr * y);
    ctx.fillStyle = this.wave; ctx.fillRect(-400, -400, 1560, 1700);
    // Отмели и суша.
    ctx.save(); ctx.beginPath(); ctx.rect(0, 0, 760, 885); ctx.clip();
    ctx.strokeStyle = C.land; ctx.globalAlpha = 0.55; ctx.lineWidth = 7; ctx.stroke(this.coast); ctx.globalAlpha = 1;
    ctx.restore();
    ctx.fillStyle = C.land; ctx.fill(this.coast);
    const st = this.state;
    const t = performance.now() / 1000;
    // Ячейки графств.
    for (const clipKey of ['gb', 'ie']) {
      ctx.save(); ctx.clip(clipKey === 'gb' ? this.clipGb : this.clipIe);
      for (const id of Object.keys(this.cells)) {
        const cell = this.cells[id];
        if ((clipKey === 'ie') !== cell.irish) continue;
        const cs = st && this.counties[id];
        const col = cs ? this.realmColor(cs.realm) : this.realmColor(this.c[id].kingdom);
        if (col) { ctx.globalAlpha = cs && cs.mine ? 0.72 : 0.55; ctx.fillStyle = col; ctx.fill(cell.path); ctx.globalAlpha = 1; }
        if (cs && cs.occ) this.hatch(cell.path, this.realmColor(cs.occ) || C.rubric, 7);
        if (cs && cs.burnt) this.ash(cell, id);
        ctx.strokeStyle = 'rgba(30,26,22,0.28)'; ctx.lineWidth = 0.6; ctx.stroke(cell.path);
      }
      ctx.restore();
    }
    // Границы держав — двойная линия чернилами.
    if (st) {
      ctx.save(); ctx.clip(this.coast);
      ctx.lineCap = 'round';
      for (const e of this.edges) {
        const a = this.counties[e.a]; const b = this.counties[e.b];
        if (!a || !b || a.realm === b.realm) continue;
        const mine = a.mine !== b.mine;
        ctx.strokeStyle = mine ? C.rubric : C.ink; ctx.lineWidth = mine ? 2.2 : 1.4; ctx.globalAlpha = mine ? 0.9 : 0.7;
        ctx.beginPath(); ctx.moveTo(e.A[0], e.A[1]); ctx.lineTo(e.B[0], e.B[1]); ctx.stroke();
      }
      ctx.globalAlpha = 1; ctx.restore();
    }
    ctx.save(); ctx.beginPath(); ctx.rect(0, 0, 760, 885); ctx.clip();
    ctx.strokeStyle = C.ink; ctx.lineWidth = 1.2; ctx.lineJoin = 'round'; ctx.stroke(this.coast);
    ctx.restore();
    if (this.selCounty && this.cells[this.selCounty]) {
      ctx.save(); ctx.clip(this.cells[this.selCounty].irish ? this.clipIe : this.clipGb);
      ctx.strokeStyle = C.gold; ctx.lineWidth = 3; ctx.stroke(this.cells[this.selCounty].path);
      ctx.restore();
    }
    // Сезон.
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = TINT[this.season] || 'transparent'; ctx.fillRect(0, 0, this.w, this.hgt);
    this.drawLabels();
    if (st) {
      this.drawSieges(t);
      this.drawPaths();
      this.drawPreview();
      this.drawArmies();
    }
    if (this.hint) this.drawHint();
  }

  hatch(path, color, step) {
    const ctx = this.ctx;
    ctx.save(); ctx.clip(path);
    ctx.strokeStyle = color; ctx.lineWidth = 1.6; ctx.globalAlpha = 0.85;
    ctx.beginPath();
    for (let k = -900; k < 1700; k += step) { ctx.moveTo(k, -20); ctx.lineTo(k - 905, 905); }
    ctx.stroke();
    ctx.restore();
  }

  ash(cell, id) {
    const ctx = this.ctx; const c = this.c[id];
    ctx.save(); ctx.clip(cell.path);
    ctx.fillStyle = 'rgba(52,36,24,0.30)'; ctx.fill(cell.path);
    ctx.fillStyle = 'rgba(30,20,14,0.55)';
    const h = hashStr(id);
    for (let k = 0; k < 7; k++) {
      const ox = (((h >> (k * 3)) & 15) - 7) * 2.2; const oy = (((h >> (k * 3 + 2)) & 15) - 7) * 2.2;
      ctx.beginPath(); ctx.arc(c.xy[0] + ox, c.xy[1] + oy, 1.6, 0, Math.PI * 2); ctx.fill();
    }
    ctx.restore();
  }

  drawLabels() {
    const ctx = this.ctx; const s = this.cam.s; const C = this.colors;
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
    const placed = [];
    const free = (x0, y0, x1, y1) => !placed.some((r) => x0 < r[2] && x1 > r[0] && y0 < r[3] && y1 > r[1]);
    if (s >= 0.9) {
      const size = Math.max(9, Math.min(13, 6 + 3 * s));
      ctx.font = `500 ${size}px Alegreya, Georgia, serif`;
      // Сначала свои и выбранное графство, затем остальные; надпись, налезающая на уже стоящую, не пишется.
      const list = [...this.data.counties].sort((a, b) => this.labelRank(a.id) - this.labelRank(b.id) || (a.id < b.id ? -1 : 1));
      for (const c of list) {
        const [sx, sy] = this.toScreen(c.xy);
        if (sx < -60 || sy < -20 || sx > this.w + 60 || sy > this.hgt + 20) continue;
        const name = this.names[c.id] || c.name;
        const hw = ctx.measureText(name).width / 2 + 2;
        if (!free(sx - hw, sy + 16 - size / 2, sx + hw, sy + 16 + size / 2)) continue;
        placed.push([sx - hw, sy + 16 - size / 2, sx + hw, sy + 16 + size / 2]);
        ctx.lineWidth = 3; ctx.strokeStyle = 'rgba(239,227,200,0.85)'; ctx.strokeText(name, sx, sy + 16);
        ctx.fillStyle = C.ink; ctx.fillText(name, sx, sy + 16);
      }
    }
    if (this.state && s < 2.2) {
      // Имена держав рубрикой по центру их земель.
      const sum = {};
      for (const c of this.state.map.counties) {
        const g = this.c[c.id]; if (!g) continue;
        const k = c.realm; (sum[k] = sum[k] || { x: 0, y: 0, n: 0 });
        sum[k].x += g.xy[0]; sum[k].y += g.xy[1]; sum[k].n++;
      }
      ctx.font = `600 ${Math.round(11 + s * 3)}px "Alegreya SC", Georgia, serif`;
      for (const k of Object.keys(sum)) {
        if (sum[k].n < 3) continue;
        const name = (this.h.realmName && this.h.realmName(k)) || '';
        if (!name) continue;
        const [sx, sy] = this.toScreen([sum[k].x / sum[k].n, sum[k].y / sum[k].n]);
        ctx.lineWidth = 4; ctx.strokeStyle = 'rgba(239,227,200,0.75)'; ctx.strokeText(name.toUpperCase(), sx, sy - 10);
        ctx.fillStyle = C.rubric; ctx.fillText(name.toUpperCase(), sx, sy - 10);
      }
    }
  }

  labelRank(id) {
    if (id === this.selCounty) return 0;
    const c = this.counties && this.counties[id];
    return c && c.mine ? 1 : 2;
  }

  drawSieges(t) {
    const ctx = this.ctx; const C = this.colors;
    for (const c of this.state.map.counties) {
      if (!c.siege) continue;
      const g = this.c[c.id]; if (!g) continue;
      const [sx, sy] = this.toScreen(g.xy);
      const r = 15;
      const against = c.mine && !c.siege.mine;
      ctx.lineWidth = 5; ctx.strokeStyle = 'rgba(30,26,22,0.35)';
      ctx.beginPath(); ctx.arc(sx, sy, r, 0, Math.PI * 2); ctx.stroke();
      ctx.strokeStyle = against ? C.rubric : (c.siege.mine ? C.gold : C.ink);
      ctx.beginPath(); ctx.arc(sx, sy, r, -Math.PI / 2, -Math.PI / 2 + Math.PI * 2 * Math.max(0.02, c.siege.p)); ctx.stroke();
      // Зубцы стены.
      ctx.fillStyle = C.ink;
      for (let k = 0; k < 8; k++) { const a = (k / 8) * Math.PI * 2; ctx.fillRect(sx + Math.cos(a) * (r + 4) - 1.5, sy + Math.sin(a) * (r + 4) - 1.5, 3, 3); }
      if (c.siege.fork) {
        ctx.strokeStyle = C.gold; ctx.lineWidth = 2; ctx.globalAlpha = 0.5 + 0.5 * Math.sin(t * 5);
        ctx.beginPath(); ctx.arc(sx, sy, r + 9, 0, Math.PI * 2); ctx.stroke(); ctx.globalAlpha = 1;
      }
    }
  }

  drawPaths() {
    const ctx = this.ctx; const C = this.colors;
    ctx.save(); ctx.setLineDash([2, 5]); ctx.lineCap = 'round';
    for (const a of this.state.map.armies) {
      if (!a.path || !a.path.length) continue;
      if (a.rel === 'neutral' && a.id !== this.selArmy) continue;
      const p = this.armyPos[a.id]; if (!p) continue;
      const pts = [this.toScreen(p), ...a.path.map((id) => this.c[id] && this.toScreen(this.c[id].xy)).filter(Boolean)];
      ctx.strokeStyle = a.rel === 'enemy' ? C.rubric : C.ink;
      ctx.lineWidth = a.id === this.selArmy ? 3 : 2; ctx.globalAlpha = a.rel === 'mine' || a.id === this.selArmy ? 0.9 : 0.6;
      ctx.beginPath(); pts.forEach(([sx, sy], k) => (k ? ctx.lineTo(sx, sy) : ctx.moveTo(sx, sy))); ctx.stroke();
      const end = pts[pts.length - 1];
      ctx.setLineDash([]); ctx.beginPath(); ctx.arc(end[0], end[1], 3.5, 0, Math.PI * 2); ctx.fillStyle = ctx.strokeStyle; ctx.fill(); ctx.setLineDash([2, 5]);
    }
    ctx.restore();
  }

  drawPreview() {
    const pv = this.preview; if (!pv || !pv.path || !pv.path.length) return;
    const ctx = this.ctx;
    const p0 = this.armyPos[pv.army];
    const pts = pv.path.map((n) => ({ xy: this.c[n.id] && this.toScreen(this.c[n.id].xy), supply: n.supply })).filter((q) => q.xy);
    if (p0) pts[0] = { xy: this.toScreen(p0), supply: pts[0] ? pts[0].supply : 'green' };
    ctx.save(); ctx.lineCap = 'round'; ctx.setLineDash([3, 6]); ctx.lineDashOffset = -(performance.now() / 60) % 9;
    for (let k = 1; k < pts.length; k++) {
      ctx.strokeStyle = SUPPLY[pts[k].supply] || SUPPLY.green; ctx.lineWidth = 4;
      ctx.beginPath(); ctx.moveTo(pts[k - 1].xy[0], pts[k - 1].xy[1]); ctx.lineTo(pts[k].xy[0], pts[k].xy[1]); ctx.stroke();
    }
    ctx.restore();
    const end = pts[pts.length - 1];
    if (end) {
      const label = pv.label || '';
      ctx.font = '600 13px "Noto Sans", system-ui, sans-serif';
      const w = ctx.measureText(label).width + 16;
      ctx.fillStyle = 'rgba(43,33,24,0.92)'; ctx.strokeStyle = this.colors.gold; ctx.lineWidth = 1;
      const bx = end.xy[0] - w / 2; const by = end.xy[1] - 44;
      ctx.beginPath(); ctx.roundRect ? ctx.roundRect(bx, by, w, 24, 6) : ctx.rect(bx, by, w, 24); ctx.fill(); ctx.stroke();
      ctx.fillStyle = '#F4EBD8'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText(label, end.xy[0], by + 12);
      ctx.beginPath(); ctx.arc(end.xy[0], end.xy[1], 6, 0, Math.PI * 2); ctx.fillStyle = SUPPLY[end.supply] || SUPPLY.green; ctx.fill();
    }
  }

  drawArmies() {
    const ctx = this.ctx; const C = this.colors;
    this.banners = [];
    const groups = {};
    for (const a of this.state.map.armies) {
      const p = this.armyPos[a.id]; if (!p) continue;
      const key = Math.round(p[0] / 6) + ':' + Math.round(p[1] / 6);
      (groups[key] = groups[key] || []).push(a);
    }
    const order = { neutral: 0, ally: 1, enemy: 2, mine: 3 };
    const all = Object.values(groups).flatMap((g) => g.map((a, k) => ({ a, k, n: g.length })));
    all.sort((u, v) => (order[u.a.rel] - order[v.a.rel]) || (u.a.id < v.a.id ? -1 : 1));
    for (const { a, k, n } of all) {
      const [sx0, sy0] = this.toScreen(this.armyPos[a.id]);
      const sx = sx0 + (k - (n - 1) / 2) * 20; const sy = sy0 - 2;
      const col = this.realmColor(a.realm) || C.muted;
      const sel = a.id === this.selArmy;
      const mustering = a.state === 'Mustering';
      ctx.globalAlpha = a.rel === 'neutral' ? 0.7 : 1;
      // Древко.
      ctx.strokeStyle = C.ink; ctx.lineWidth = 2;
      ctx.beginPath(); ctx.moveTo(sx, sy); ctx.lineTo(sx, sy - 30); ctx.stroke();
      // Полотнище с ласточкиным хвостом.
      ctx.beginPath(); ctx.moveTo(sx, sy - 30); ctx.lineTo(sx + 20, sy - 30); ctx.lineTo(sx + 15, sy - 24.5); ctx.lineTo(sx + 20, sy - 19); ctx.lineTo(sx, sy - 19); ctx.closePath();
      ctx.fillStyle = col; ctx.fill();
      ctx.lineWidth = a.rel === 'enemy' || sel ? 2.4 : 1.2; ctx.strokeStyle = sel ? C.gold : (a.rel === 'enemy' ? C.rubric : C.ink); ctx.stroke();
      if (a.raid) { ctx.fillStyle = C.rubric; ctx.beginPath(); ctx.arc(sx + 7, sy - 24.5, 2.4, 0, Math.PI * 2); ctx.fill(); }
      if (a.rel === 'mine') { ctx.fillStyle = C.gold; ctx.beginPath(); ctx.arc(sx, sy - 31, 2.6, 0, Math.PI * 2); ctx.fill(); }
      // Подпись численности.
      const label = a.men >= 1000 ? (a.men / 1000).toFixed(1).replace('.', ',') + 'т' : String(a.men);
      ctx.font = '600 10px "Noto Sans", system-ui, sans-serif'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
      const w = ctx.measureText(label).width + 6;
      ctx.fillStyle = mustering ? 'rgba(239,227,200,0.85)' : 'rgba(43,33,24,0.88)';
      ctx.fillRect(sx - w / 2, sy + 1, w, 12);
      ctx.fillStyle = mustering ? C.ink : '#F4EBD8'; ctx.fillText(label, sx, sy + 7.5);
      ctx.globalAlpha = 1;
      this.banners.push({ army: a.id, x: sx + 8, y: sy - 10 });
    }
  }

  drawHint() {
    const ctx = this.ctx;
    ctx.font = '600 13px "Noto Sans", system-ui, sans-serif';
    const w = ctx.measureText(this.hint).width + 24;
    const bx = (this.w - w) / 2; const by = 10;
    ctx.fillStyle = 'rgba(163,40,29,0.94)';
    ctx.beginPath(); ctx.roundRect ? ctx.roundRect(bx, by, w, 30, 8) : ctx.rect(bx, by, w, 30); ctx.fill();
    ctx.fillStyle = '#FBF4E4'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText(this.hint, this.w / 2, by + 15);
  }
}
