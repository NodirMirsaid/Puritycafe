// Карта игры поверх «древней, но живой» карты (docs/play/map, пекарь map/baker): запечённые слои — рельеф, реки, леса,
// виньетки мест, сезоны, корабли — рисует рендерер; здесь только то, что знает симуляция: владельцы графств (и вассальные
// оттенки), войска со следом, путь похода с днями и снабжением, осадные кольца, строительные леса, кольца бургов,
// ладьи набегов, подпалины. Только отображение: ничего не пишет в мир.
import { mountMap, REALM_COLORS } from '../map/index.js';

const SUPPLY = { green: '#4E7A3A', yellow: '#B8862B', red: '#A8321F' };
const INK = '#3B2A1C';
const CINNABAR = '#B2472F';
// Пигменты для держав, которых нет в пакете карты (ключ — титул или «ch.<id>» безземельного вождя).
const PIGMENTS = ['#5B6E8C', '#7A5C3E', '#5E7F6A', '#8C5A6E', '#6B6B3A', '#3F6468', '#8A6A2E', '#6C4F7F', '#4F6B4A', '#7F4A3A'];
const KNOWN = {
  'kgd.gwynedd': '#3F8657', 'kgd.powys': '#4E9465', 'kgd.dyfed': '#367A4C', 'kgd.seisyllwg': '#4A8C5C', 'kgd.brycheiniog': '#5A9A6A',
  'kgd.glywysing': '#3A7650', 'kgd.gwent': '#467F58', 'kgd.cornwall': '#C07A2C', 'kgd.kernow': '#C07A2C',
};

function hashStr(s) { let h = 2166136261; for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); } return h >>> 0; }
function hex(c) { return [parseInt(c.slice(1, 3), 16), parseInt(c.slice(3, 5), 16), parseInt(c.slice(5, 7), 16)]; }
function mix(a, b, t) { const A = hex(a), B = hex(b); return '#' + A.map((v, i) => Math.round(v + (B[i] - v) * t).toString(16).padStart(2, '0')).join(''); }

export function realmColor(key) {
  if (!key) return '#8C7357';
  if (REALM_COLORS[key]) return REALM_COLORS[key];
  if (KNOWN[key]) return (REALM_COLORS[key] = KNOWN[key]);
  // Великое войско и прочие безземельные вожди (ключ ch.*) — сажа; остальные — по хешу из пигментов.
  const c = key.startsWith('ch.') ? '#2F2A26' : PIGMENTS[hashStr(key) % PIGMENTS.length];
  REALM_COLORS[key] = c;
  return c;
}

export class MapView {
  static async create(host, { onTap, mapUrl } = {}) {
    const mv = new MapView(host, onTap);
    mv.map = await mountMap(mv.base, { season: 'winter', onTap: (hit, e) => mv.tap(hit, e), pack: mapUrl });
    mv.pack = mv.map.pack;
    mv.siteBase = new Map(mv.pack.sites.map((s) => [s.id, s.level || 1]));
    mv.siteCounty = new Map(mv.pack.sites.map((s) => [s.id, s.county]));
    mv.onMap = new Set(mv.pack.counties.map((c) => c.id));
    mv.map.onView(() => { mv.dirty = true; });
    mv.resize();
    requestAnimationFrame((t) => mv.loop(t));
    return mv;
  }

  constructor(host, onTap) {
    this.host = host;
    this.onTapCb = onTap;
    this.base = document.createElement('canvas');
    this.base.className = 'map__base';
    this.over = document.createElement('canvas');
    this.over.className = 'map__over';
    host.append(this.base, this.over);
    this.ctx = this.over.getContext('2d');
    this.st = null;
    this.armyPos = new Map(); // id → {u, v, trail: []}
    this.preview = null;
    this.selArmy = null;
    this.selCounty = null;
    this.siteLevels = new Map();
    this.burnt = new Set();
    this.season = 'winter';
    this.dirty = true;
    this.lastT = 0;
    this.armyHits = [];
    window.addEventListener('resize', () => this.resize());
  }

  resize() {
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    const w = this.host.clientWidth, h = this.host.clientHeight;
    this.over.width = Math.round(w * dpr); this.over.height = Math.round(h * dpr);
    this.dpr = dpr; this.w = w; this.h = h;
    if (this.map) this.map.renderNow();
    this.dirty = true;
  }

  anchor(id) {
    if (!id || !this.map) return null;
    if (id.startsWith('cty.') && !this.onMap.has(id)) return null;
    return this.map.anchorOf(id);
  }

  screenOf(id) { const a = this.anchor(id); return a ? this.map.worldToScreen(a[0], a[1]) : null; }

  fit(ids) {
    const pts = (ids || []).map((id) => this.anchor(id)).filter(Boolean);
    if (!pts.length) { this.map.fitAll(0.04); return; }
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (const [u, v] of pts) { x0 = Math.min(x0, u); y0 = Math.min(y0, v); x1 = Math.max(x1, u); y1 = Math.max(y1, v); }
    const pad = 70;
    const ppk = Math.min(4.2, Math.max(1.1, Math.min(this.w / (x1 - x0 + pad * 2), (this.h * 0.62) / (y1 - y0 + pad * 2))));
    this.map.setView({ cx: (x0 + x1) / 2, cy: (y0 + y1) / 2 + 20, ppk });
  }

  centerOn(id) {
    const a = this.anchor(id); if (!a) return;
    const v = this.map.view;
    this.map.setView({ cx: a[0], cy: a[1] + 30 / Math.max(1, v.ppk), ppk: Math.max(v.ppk, 2.2) });
  }

  select(county) { this.selCounty = county; this.map.setSelected(county && this.onMap.has(county) ? county : null); this.dirty = true; }

  // ── Состояние симуляции → слои карты ───────────────────────────────────────
  setState(st) {
    this.st = st;
    const m = st.map;
    // владельцы: держава верхнего сюзерена; вассалы — светлее, со своей границей (пожалование видно сразу)
    const owners = {};
    for (const c of m.counties) {
      if (!this.onMap.has(c.id) || !c.realm) continue;
      const base = realmColor(c.realm);
      if (c.vassal && c.holder) {
        const key = c.realm + '~' + c.holder;
        if (!REALM_COLORS[key]) REALM_COLORS[key] = mix(base, '#F2E7CB', 0.42);
        owners[c.id] = key;
      } else owners[c.id] = c.realm;
    }
    const sig = JSON.stringify(owners);
    if (sig !== this.ownersSig) { this.ownersSig = sig; this.map.setRealmOwners(owners); }
    // сезон: акварель «перетекает» (А-13)
    if (st.season && st.season !== this.season) { this.season = st.season; this.map.setSeason(st.season); }
    // подпалины набегов: главное место графства
    const burnt = new Set(m.counties.filter((c) => c.burnt || c.pillage).map((c) => c.id));
    for (const s of this.pack.sites) {
      if (s.rank > 3 || s.merge) continue;
      const was = this.burnt.has(s.county), now = burnt.has(s.county);
      if (was !== now) this.map.setSiteState(s.id, { state: now ? 'burnt' : (s.state || 'active') });
    }
    this.burnt = burnt;
    // достроенное «вписывается» пером: уровень виньетки = уровень места 867 г. + построенное с тех пор
    for (const s of (st.works && st.works.sites) || []) {
      if (!this.siteBase.has(s.place)) continue;
      const lvl = Math.min(4, this.siteBase.get(s.place) + Math.floor((s.built || 0) / 2) + (s.burh ? 1 : 0));
      const prev = this.siteLevels.get(s.place);
      if (prev !== lvl) {
        this.siteLevels.set(s.place, lvl);
        if (prev !== undefined || lvl !== this.siteBase.get(s.place)) this.map.setSiteState(s.place, { level: lvl }, { inkIn: prev !== undefined });
      }
    }
    // войска: цель позиции (между графствами по доле шага)
    const seen = new Set();
    for (const a of m.armies) {
      const tgt = this.armyTarget(a);
      seen.add(a.id);
      let p = this.armyPos.get(a.id);
      if (!tgt) { if (p) this.armyPos.delete(a.id); continue; }
      if (!p) { p = { u: tgt[0], v: tgt[1], trail: [] }; this.armyPos.set(a.id, p); }
      p.tu = tgt[0]; p.tv = tgt[1]; p.a = a;
    }
    for (const k of [...this.armyPos.keys()]) if (!seen.has(k)) this.armyPos.delete(k);
    this.dirty = true;
  }

  armyTarget(a) {
    const A = this.anchor(a.loc); if (!A) return null;
    if (!a.next) return [A[0], A[1]];
    const B = this.anchor(a.next); if (!B) return [A[0], A[1]];
    const t = a.t || 0;
    return [A[0] + (B[0] - A[0]) * t, A[1] + (B[1] - A[1]) * t];
  }

  // ── Ввод: войско (по экрану) → место (его графство) → графство ───────────────
  tap(hit, e) {
    const x = e ? e.offsetX : 0, y = e ? e.offsetY : 0;
    let army = null, best = 30 * 30;
    for (const h of this.armyHits) { const d = (h.x - x) ** 2 + (h.y - 12 - y) ** 2; if (d < best) { best = d; army = h.id; } }
    let county = null, site = null;
    if (hit && hit.type === 'site') { site = hit.id; county = this.siteCounty.get(hit.id) || null; }
    else if (hit && hit.type === 'county') county = hit.id;
    if (this.onTapCb) this.onTapCb({ army, county, site, x, y });
  }

  // ── Кадр: плавный ход войск + оверлей ────────────────────────────────────────
  loop(t) {
    const dt = this.lastT ? Math.min(0.25, (t - this.lastT) / 1000) : 0;
    this.lastT = t;
    let moving = false;
    const k = Math.min(1, dt * 5);
    for (const p of this.armyPos.values()) {
      const du = p.tu - p.u, dv = p.tv - p.v;
      if (Math.abs(du) + Math.abs(dv) > 0.05) {
        p.u += du * k; p.v += dv * k; moving = true;
        const last = p.trail.length ? p.trail.slice(-2) : null;
        if (!last || Math.hypot(last[0] - p.u, last[1] - p.v) > 2.5) { p.trail.push(p.u, p.v); if (p.trail.length > 40) p.trail.splice(0, 2); }
      } else { p.u = p.tu; p.v = p.tv; }
    }
    if (moving || this.dirty || this.armySig === undefined) this.pushArmies();
    this.draw(t);
    this.dirty = false;
    requestAnimationFrame((tt) => this.loop(tt));
  }

  pushArmies() {
    const list = [];
    for (const [id, p] of this.armyPos) {
      const a = p.a; if (!a) continue;
      const color = a.rel === 'mine' ? CINNABAR : realmColor(a.realm);
      const men = a.men >= 1000 ? (a.men / 1000).toLocaleString('ru-RU', { maximumFractionDigits: 1 }) + ' тыс.' : String(a.men);
      list.push({ id, u: p.u, v: p.v, trail: p.trail.length >= 4 ? p.trail.concat([p.u, p.v]) : [], color, label: men });
    }
    this.armySig = list.length;
    this.map.setArmies(list);
  }

  draw(t) {
    const g = this.ctx, dpr = this.dpr;
    g.setTransform(1, 0, 0, 1, 0, 0);
    g.clearRect(0, 0, this.over.width, this.over.height);
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    const st = this.st; if (!st) return;
    const S = (id) => this.screenOf(id);
    const W2S = (u, v) => this.map.worldToScreen(u, v);
    const ppk = this.map.view.ppk;
    const sec = t / 1000;
    // знаки поверх карты растут с приближением: на обзорном масштабе не закрывают подписи и друг друга (метка UAT «иконки крупные»)
    const os = Math.max(0.7, Math.min(1.5, 0.45 + 0.22 * ppk));

    // кольца бургов: двойной частокол вокруг места
    const mineC = new Set(st.map.counties.filter((c) => c.mine).map((c) => c.id));
    for (const s of (st.works && st.works.sites) || []) {
      if (!s.burh || (ppk < 2.6 && !(mineC.has(s.county) && s.hides > 0))) continue;
      const p = S(s.place); if (!p) continue;
      const r = Math.max(14, 9 * Math.min(2.4, ppk));
      g.save(); g.strokeStyle = 'rgba(59,42,28,0.75)'; g.lineWidth = 1.4; g.setLineDash([2, 2.5]);
      g.beginPath(); g.arc(p[0], p[1] - 6, r, 0, Math.PI * 2); g.stroke();
      g.setLineDash([]); g.lineWidth = 0.8; g.beginPath(); g.arc(p[0], p[1] - 6, r + 3, 0, Math.PI * 2); g.stroke(); g.restore();
    }

    // строительные леса и молот: наши стройки всегда, чужие — при приближении
    for (const w of (st.works && st.works.projects) || []) {
      if (!w.place || (!w.mine && ppk < 3)) continue;
      const p = S(w.place); if (!p) continue;
      g.save(); g.translate(p[0] + 12 * os, p[1] - 12 * os); g.scale(os, os);
      this.scaffold(g, 0, 0, w.total ? w.done / w.total : 0, w.mine, w.stall && w.stall !== 'None' && w.stall !== 'Waiting', sec);
      g.restore();
      if (w.mine && ppk >= 2) this.tag(g, p[0] + 18, p[1] + 10, (w.done === 0 && w.stall === 'Waiting' ? 'заказано, 0/' + w.total + ' мес.' : 'стройка ' + w.done + '/' + w.total + ' мес.'), '#3B2A1C', true);
    }

    // осады: кольцо с долей хода, развилка пульсирует
    for (const c of st.map.counties) {
      if (!c.siege) continue;
      const p = S(c.id); if (!p) continue;
      const r = 22, pr = Math.max(0, Math.min(1, c.siege.p || 0));
      g.save();
      g.lineWidth = 4; g.strokeStyle = 'rgba(242,231,203,0.85)';
      g.beginPath(); g.arc(p[0], p[1] - 8, r, 0, Math.PI * 2); g.stroke();
      g.lineWidth = 3; g.strokeStyle = c.siege.mine ? CINNABAR : realmColor(c.siege.by);
      g.beginPath(); g.arc(p[0], p[1] - 8, r, -Math.PI / 2, -Math.PI / 2 + pr * Math.PI * 2); g.stroke();
      if (c.siege.fork) { g.globalAlpha = 0.4 + 0.4 * Math.sin(sec * 5); g.lineWidth = 2; g.beginPath(); g.arc(p[0], p[1] - 8, r + 6, 0, Math.PI * 2); g.stroke(); }
      g.restore();
      this.towerGlyph(g, p[0], p[1] - 8);
    }

    // play/fix K-04/V-16: дым над грабежом, гарь первый год, пепелище потом; V-06 стрелка Обжитости; V-11 знак перекрытой реки
    for (const c of st.map.counties) {
      if (!(c.pillage || c.burnt || c.ashes || c.devUp || c.blocked)) continue;
      const p = S(c.id); if (!p) continue;
      if (c.pillage || c.burnt || c.ashes) {
        g.save();
        // пятно гари под местом
        g.globalAlpha = c.ashes ? 0.35 : 0.55;
        g.fillStyle = c.ashes ? '#6E655A' : '#2B2118';
        g.beginPath(); g.ellipse(p[0], p[1] + 4, 20, 9, 0, 0, Math.PI * 2); g.fill();
        // клубы дыма: живой грабёж — гуще и выше
        const n = c.pillage ? 5 : c.burnt ? 3 : 0;
        for (let i = 0; i < n; i++) {
          const t = (sec * 0.35 + i / n) % 1;
          g.globalAlpha = (1 - t) * (c.pillage ? 0.7 : 0.4);
          g.fillStyle = i % 2 ? '#4A423A' : '#6B625A';
          g.beginPath(); g.arc(p[0] + Math.sin(t * 6 + i) * 6, p[1] - 6 - t * (c.pillage ? 46 : 28), 5 + t * 9, 0, Math.PI * 2); g.fill();
        }
        if (c.pillage) { g.globalAlpha = 0.85; g.fillStyle = '#C2402F'; g.beginPath(); g.moveTo(p[0] - 6, p[1]); g.quadraticCurveTo(p[0], p[1] - 14 - Math.sin(sec * 9) * 3, p[0] + 6, p[1]); g.fill(); }
        g.restore();
        if (ppk >= 2 || c.pillage) this.tag(g, p[0], p[1] + 22, c.pillage ? 'грабят' : c.burnt ? 'гарь' : 'пепелище', c.pillage ? CINNABAR : '#3B2A1C', true);
      }
      if (c.devUp) {
        g.save(); g.translate(p[0] - 16 * os, p[1] - 4); g.scale(os * 0.7, os * 0.7);
        g.fillStyle = '#3E6B2E'; g.strokeStyle = 'rgba(242,231,203,0.9)'; g.lineWidth = 2;
        const bob = Math.sin(sec * 2) * 2;
        g.beginPath(); g.moveTo(0, -16 + bob); g.lineTo(8, -4 + bob); g.lineTo(3, -4 + bob); g.lineTo(3, 8 + bob); g.lineTo(-3, 8 + bob); g.lineTo(-3, -4 + bob); g.lineTo(-8, -4 + bob); g.closePath();
        g.stroke(); g.fill(); g.restore();
        if (ppk >= 2) this.tag(g, p[0] - 24, p[1] + 16, 'Обжитость ↑', '#3E6B2E', true);
      }
      if (c.blocked) {
        g.save(); g.translate(p[0] + 22, p[1] + 14);
        g.strokeStyle = 'rgba(242,231,203,0.9)'; g.lineWidth = 6; g.beginPath(); g.moveTo(-14, 0); g.lineTo(14, 0); g.stroke();
        g.strokeStyle = CINNABAR; g.lineWidth = 3; g.beginPath(); g.moveTo(-14, 0); g.lineTo(14, 0); g.stroke();
        for (const x of [-9, 0, 9]) { g.beginPath(); g.moveTo(x, -6); g.lineTo(x, 6); g.stroke(); }
        g.restore();
        this.tag(g, p[0] + 22, p[1] + 30, 'река перекрыта', CINNABAR, true);
      }
    }

    // набеги: ладья у места, пунктир к цели, подпись ступени тревоги
    for (const th of st.threats || []) {
      const from = th.loc ? S(th.loc) : null; const to = S(th.target);
      if (to && from) {
        g.save(); g.strokeStyle = 'rgba(47,42,38,0.8)'; g.lineWidth = 2; g.setLineDash([5, 5]); g.lineDashOffset = -sec * 12;
        g.beginPath(); g.moveTo(from[0], from[1]); g.lineTo(to[0], to[1]); g.stroke(); g.restore();
        this.arrowHead(g, from, to, '#2F2A26');
      }
      const at = from || to; if (!at) continue;
      this.longship(g, at[0] - 18, at[1] + 10, sec);
      this.tag(g, at[0] - 18, at[1] + 26, th.stageRu || 'Набег', th.stage === 'Pillaging' ? CINNABAR : '#2F2A26');
    }

    // пути наших войск (куда идут) и предпросмотр приказа
    for (const [id, p] of this.armyPos) {
      const a = p.a; if (!a || a.rel !== 'mine' || !a.path || (this.preview && this.preview.army === id)) continue;
      const pts = [W2S(p.u, p.v)].concat(a.path.map((c) => S(c)).filter(Boolean));
      if (pts.length < 2) continue;
      g.save(); g.strokeStyle = 'rgba(178,71,47,0.75)'; g.lineWidth = 2; g.setLineDash([2, 5]); g.lineCap = 'round';
      g.beginPath(); g.moveTo(pts[0][0], pts[0][1]); for (const q of pts.slice(1)) g.lineTo(q[0], q[1]); g.stroke(); g.restore();
      const e = pts[pts.length - 1]; this.flagPin(g, e[0], e[1], CINNABAR);
    }
    const pv = this.preview;
    if (pv && pv.path && pv.path.length) {
      const p0 = this.armyPos.get(pv.army);
      const pts = pv.path.map((n) => ({ xy: S(n.id), supply: n.supply, day: n.day })).filter((q) => q.xy);
      if (p0) pts.unshift({ xy: W2S(p0.u, p0.v), supply: 'green' });
      g.save(); g.lineCap = 'round';
      for (let i = 1; i < pts.length; i++) {
        g.strokeStyle = 'rgba(242,231,203,0.9)'; g.lineWidth = 7; g.setLineDash([]);
        g.beginPath(); g.moveTo(pts[i - 1].xy[0], pts[i - 1].xy[1]); g.lineTo(pts[i].xy[0], pts[i].xy[1]); g.stroke();
        g.strokeStyle = SUPPLY[pts[i].supply] || SUPPLY.green; g.lineWidth = 4; g.setLineDash([7, 6]); g.lineDashOffset = -sec * 20;
        g.beginPath(); g.moveTo(pts[i - 1].xy[0], pts[i - 1].xy[1]); g.lineTo(pts[i].xy[0], pts[i].xy[1]); g.stroke();
        if (pts[i].day != null && i < pts.length - 1) this.tag(g, pts[i].xy[0], pts[i].xy[1] - 10, pts[i].day + ' дн.', INK, true);
      }
      g.restore();
      const end = pts[pts.length - 1];
      if (end) { this.flagPin(g, end.xy[0], end.xy[1], SUPPLY[end.supply] || CINNABAR); this.tag(g, end.xy[0], end.xy[1] - 34, pv.label || '', CINNABAR); }
    }

    // попадания по войскам (экранные точки) и кольцо выбранного войска
    this.armyHits = [];
    for (const [id, p] of this.armyPos) {
      const s = W2S(p.u, p.v);
      this.armyHits.push({ id, x: s[0], y: s[1] });
      if (id === this.selArmy) {
        g.save(); g.strokeStyle = CINNABAR; g.lineWidth = 2; g.globalAlpha = 0.7 + 0.3 * Math.sin(sec * 4);
        g.beginPath(); g.ellipse(s[0], s[1] + 1, 16, 6, 0, 0, Math.PI * 2); g.stroke(); g.restore();
      }
    }
  }

  // ── Маленькие рисунки пером ──────────────────────────────────────────────────
  scaffold(g, x, y, p, mine, stalled, sec) {
    g.save(); g.translate(x, y);
    g.strokeStyle = INK; g.lineWidth = 1.1; g.lineCap = 'round';
    // леса: две стойки, перекладины, укосина
    g.beginPath(); g.moveTo(-7, 8); g.lineTo(-7, -8); g.moveTo(5, 8); g.lineTo(5, -8);
    g.moveTo(-9, 2); g.lineTo(7, 2); g.moveTo(-9, -4); g.lineTo(7, -4); g.moveTo(-7, 8); g.lineTo(5, -4); g.stroke();
    // молот (качается, если стройка идёт)
    const sw = stalled ? 0 : Math.sin(sec * 6) * 0.5;
    g.save(); g.translate(9, -10); g.rotate(-0.6 + sw);
    g.strokeStyle = '#6B4A2A'; g.lineWidth = 1.6; g.beginPath(); g.moveTo(0, 0); g.lineTo(0, 9); g.stroke();
    g.fillStyle = mine ? CINNABAR : '#5E5040'; g.fillRect(-3.5, -2.5, 7, 4); g.restore();
    // доля готовности — дуга под лесами
    g.lineWidth = 2.4; g.strokeStyle = 'rgba(242,231,203,0.9)'; g.beginPath(); g.arc(-1, 12, 6, Math.PI, Math.PI * 2); g.stroke();
    g.strokeStyle = stalled ? '#A8321F' : mine ? '#4E7A3A' : '#5E5040'; g.lineWidth = 1.8;
    g.beginPath(); g.arc(-1, 12, 6, Math.PI, Math.PI + Math.PI * Math.max(0.04, p)); g.stroke();
    g.restore();
  }

  towerGlyph(g, x, y) {
    g.save(); g.translate(x, y); g.fillStyle = 'rgba(242,231,203,0.92)'; g.strokeStyle = INK; g.lineWidth = 1;
    g.beginPath(); g.moveTo(-5, 6); g.lineTo(-5, -5); g.lineTo(-3, -5); g.lineTo(-3, -7); g.lineTo(-1, -7); g.lineTo(-1, -5); g.lineTo(1, -5); g.lineTo(1, -7); g.lineTo(3, -7); g.lineTo(3, -5); g.lineTo(5, -5); g.lineTo(5, 6); g.closePath();
    g.fill(); g.stroke(); g.restore();
  }

  longship(g, x, y, sec) {
    g.save(); g.translate(x, y + Math.sin(sec * 2) * 0.8);
    g.fillStyle = '#2F2A26'; g.strokeStyle = '#2F2A26'; g.lineWidth = 1.2;
    g.beginPath(); g.moveTo(-14, -2); g.quadraticCurveTo(0, 6, 14, -2); g.lineTo(16, -8); g.quadraticCurveTo(13, -3, 10, -2); g.lineTo(-10, -2); g.quadraticCurveTo(-13, -3, -16, -8); g.closePath(); g.fill();
    g.beginPath(); g.moveTo(0, -2); g.lineTo(0, -16); g.stroke();
    g.fillStyle = '#A8321F'; g.beginPath(); g.moveTo(-6, -15); g.lineTo(6, -15); g.lineTo(5, -6); g.lineTo(-5, -6); g.closePath(); g.fill();
    g.strokeStyle = '#F2E7CB'; g.lineWidth = 0.8; g.beginPath(); g.moveTo(-6, -12); g.lineTo(6, -12); g.moveTo(-5.5, -9); g.lineTo(5.5, -9); g.stroke();
    g.restore();
  }

  flagPin(g, x, y, color) {
    g.save(); g.strokeStyle = INK; g.lineWidth = 1.2; g.beginPath(); g.moveTo(x, y); g.lineTo(x, y - 20); g.stroke();
    g.fillStyle = color; g.beginPath(); g.moveTo(x, y - 20); g.lineTo(x + 11, y - 17); g.lineTo(x, y - 13); g.closePath(); g.fill(); g.stroke();
    g.beginPath(); g.ellipse(x, y, 4, 1.6, 0, 0, Math.PI * 2); g.fillStyle = 'rgba(59,42,28,0.35)'; g.fill(); g.restore();
  }

  arrowHead(g, a, b, color) {
    const ang = Math.atan2(b[1] - a[1], b[0] - a[0]);
    g.save(); g.translate(b[0], b[1]); g.rotate(ang); g.fillStyle = color;
    g.beginPath(); g.moveTo(0, 0); g.lineTo(-10, -5); g.lineTo(-10, 5); g.closePath(); g.fill(); g.restore();
  }

  tag(g, x, y, text, color, small) {
    if (!text) return;
    g.save();
    g.font = (small ? '600 11px ' : '600 13px ') + '"Alegreya SC", Georgia, serif';
    const w = g.measureText(text).width + 12, h = small ? 16 : 20;
    g.fillStyle = 'rgba(244,233,206,0.94)'; g.strokeStyle = color; g.lineWidth = 1;
    g.beginPath(); if (g.roundRect) g.roundRect(x - w / 2, y - h / 2, w, h, 3); else g.rect(x - w / 2, y - h / 2, w, h); g.fill(); g.stroke();
    g.fillStyle = color; g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText(text, x, y + 1);
    g.restore();
  }
}
