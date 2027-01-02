// Карта игры поверх «древней, но живой» карты (docs/play/map, пекарь map/baker): запечённые слои — рельеф, реки, леса,
// виньетки мест, сезоны, корабли — рисует рендерер; здесь только то, что знает симуляция: владельцы графств (и вассальные
// оттенки), войска со следом, путь похода с днями и снабжением, осадные кольца, строительные леса, кольца бургов,
// ладьи набегов, подпалины. Только отображение: ничего не пишет в мир.
import { mountMap, warmMap, REALM_COLORS } from '../map/index.js';
import { drawBanner, drawArmyDot, drawPin, drawBattleSeal, drawStackChip, drawArmy } from '../map/glyphs.js';
import { REL, KIND, thousands } from './war/contract.js';
import { REL_EDGE, armyVisible, fogOf } from './war/relations.js';

// Подпись печати битвы: место из названия хоста («Битва — Линкольн: A — B» → «Битва — Линкольн»), без скобок;
// стороны видны цветами половин печати, чья война — второй строкой. Полное название — в листе битвы.
const sealLabel = (b, mine) => {
  const t = String(b.title || '').split(':')[0].replace(/\s*\([^)]*\)/g, '').trim();
  return t || (mine ? 'Битва' : 'Чужая битва');
};
import { portrait, faceForCanvas, paintReady } from './art.js';
import { workSign } from './war/line/works.js';

// Пока игрок на заставке, карта первого месяца (январь) пишется в воркере: к началу партии она готова.
if (typeof window !== 'undefined') setTimeout(() => { warmMap('winter'); }, 250);
const LIGHT = typeof location !== 'undefined' ? new URLSearchParams(location.search).get('maplight') : null; // ?maplight=1|0 — облегчённый режим вручную

const SUPPLY = { green: '#4E7A3A', yellow: '#B8862B', red: '#A8321F' };
const INK = '#3B2A1C';
const word1 = (s) => String(s || '').split(' ')[0];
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
  static async create(host, { onTap, onDrag, mapUrl } = {}) {
    const mv = new MapView(host, onTap);
    mv.onDrag = onDrag || null;
    const drag = { start: (x, y) => mv.dragStart(x, y), move: (x, y, d) => mv.dragMove(x, y, d), end: (x, y, hit) => mv.dragEnd(x, y, hit), cancel: () => mv.dragCancel() };
    mv.map = await mountMap(mv.base, { season: 'winter', onTap: (hit, e) => mv.tap(hit, e), drag, pack: mapUrl, light: LIGHT === null ? undefined : LIGHT === '1' });
    mv.pack = mv.map.pack;
    mv.siteBase = new Map(mv.pack.sites.map((s) => [s.id, s.level || 1]));
    mv.siteCounty = new Map(mv.pack.sites.map((s) => [s.id, s.county]));
    mv.onMap = new Set(mv.pack.counties.map((c) => c.id));
    mv.map.onView(() => { mv.viewDirty = true; });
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
    this.armyHits = []; // зоны касания стягов в экранных пикселях: {id, x, y, w, h, fx, fy, rel}
    this.sealHits = []; this.pinHits = []; this.chipHits = [];
    this.imgs = new Map();
    paintReady.then(() => { this.imgs.clear(); this.dirty = true; }); // список картин пришёл позже первых стягов — лица берём заново
    this.reach = null;     // режим похода: { army, days: Map county → дни }
    this.dragging = null;  // перетаскивание стяга: { army, x, y, county }
    this.highlight = null; // подсветка войска (кнопка «Враг»): { id, until }
    this.inset = { top: 0, bottom: 0 }; // слои поверх карты (HUD, лента, карточка): центрирование их учитывает
    window.addEventListener('resize', () => this.resize());
  }

  resize() {
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    const w = this.host.clientWidth, h = this.host.clientHeight;
    this.over.width = Math.round(w * dpr); this.over.height = Math.round(h * dpr);
    this.dpr = dpr; this.w = w; this.h = h;
    if (this.map) this.map.refresh();
    this.dirty = true;
  }

  anchor(id) {
    if (!id || !this.map) return null;
    // Графство вне пакета карты (Рипон — Hrypum, север Нортумбрии): якорь — его главное место, если оно на карте
    // (подпись «Рипон» видна, значит и стяг войска там должен быть виден; ella-army-invisible). Иначе — не на карте.
    if (id.startsWith('cty.') && !this.onMap.has(id)) {
      const seat = this.pack.sites.find((x) => x.county === id && x.rank <= 2 && !x.merge) || this.pack.sites.find((x) => x.county === id);
      return seat ? [seat.u, seat.v] : null;
    }
    return this.map.anchorOf(id);
  }

  screenOf(id) { const a = this.anchor(id); return a ? this.map.worldToScreen(a[0], a[1]) : null; }

  // Стартовый вид: вписать точки в видимую полосу под HUD и лентой, над поясом (19 §2.6, П1). Стяг встаёт над своей
  // точкой (≈ 90 px), поэтому сверху запас под стяг: ни одно войско из набора не уходит под HUD.
  fit(ids) {
    const pts = (ids || []).map((id) => this.anchor(id)).filter(Boolean);
    if (!pts.length) { this.map.fitAll(0.04); return; }
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (const [u, v] of pts) { x0 = Math.min(x0, u); y0 = Math.min(y0, v); x1 = Math.max(x1, u); y1 = Math.max(y1, v); }
    const top = (this.inset.top || 0) + 96, bottom = (this.inset.bottom || 0) + 28;
    const visH = Math.max(120, this.h - top - bottom), visW = Math.max(120, this.w - 64);
    const ppk = Math.min(4.2, Math.max(0.7, Math.min(visW / Math.max(1, x1 - x0), visH / Math.max(1, y1 - y0))));
    const mid = (top + this.h - bottom) / 2;
    this.map.setView(this.clampView({ cx: (x0 + x1) / 2, cy: (y0 + y1) / 2 + (this.h / 2 - mid) / ppk, ppk }, Math.max(0, 100 - y0 * ppk)));
  }

  // Камера не уходит за край карты в видимой полосе: сверху край карты не ниже ленты, снизу — не выше пояса
  // (иначе между лентой и картой тёмная пустота с рамкой; map-void-north). Если полоса выше всей карты — по середине.
  // slack — сколько пикселей рамки допустить сверху: ровно столько, чтобы стяг у северного края (Эофорвик) встал под лентой.
  clampView(t, slack = 0) {
    if (!this.pack || !this.pack.H) return t;
    const k = t.ppk, top = (this.inset.top || 0) + slack, bottom = this.inset.bottom || 0;
    const lo = (this.h / 2 - top) / k, hi = this.pack.H - (this.h / 2 - bottom) / k;
    const cy = lo <= hi ? Math.min(hi, Math.max(lo, t.cy)) : (lo + hi) / 2;
    return { ...t, cy };
  }

  centerOn(id) {
    const a = this.anchor(id); if (!a) return;
    const v = this.map.view;
    this.map.setView({ cx: a[0], cy: a[1] + 30 / Math.max(1, v.ppk), ppk: Math.max(v.ppk, 2.2) });
  }

  // Камера к точке мира с учётом слоёв поверх карты (HUD, лента сверху; карточка войска, пояс снизу): цель — в середине
  // видимой полосы, а не под слоями (19 §2.6). ms — плавный перелёт (0 — сразу; при «Уменьшить движение» — сразу).
  focus(uv, { ppk, ms = 300 } = {}) {
    if (!uv || !this.map) return;
    const v = this.map.view;
    const k = ppk || Math.max(v.ppk, 2.4);
    const top = this.inset.top || 0, bottom = this.inset.bottom || 0;
    const visMid = (top + (this.h - bottom)) / 2;
    const target = this.clampView({ cx: uv[0], cy: uv[1] + (this.h / 2 - visMid) / k + 26 / k, ppk: k }, Math.max(0, 100 - uv[1] * k));
    const reduce = typeof matchMedia !== 'undefined' && matchMedia('(prefers-reduced-motion: reduce)').matches;
    cancelAnimationFrame(this.flyRaf || 0);
    if (!ms || reduce) { this.map.setView(target); return; }
    const from = { cx: v.cx, cy: v.cy, ppk: v.ppk }, t0 = performance.now();
    const step = (t) => {
      const f = Math.min(1, (t - t0) / ms), e = f < 0.5 ? 2 * f * f : 1 - Math.pow(-2 * f + 2, 2) / 2;
      this.map.setView({ cx: from.cx + (target.cx - from.cx) * e, cy: from.cy + (target.cy - from.cy) * e, ppk: from.ppk + (target.ppk - from.ppk) * e });
      if (f < 1) this.flyRaf = requestAnimationFrame(step);
    };
    this.flyRaf = requestAnimationFrame(step);
  }
  focusId(id, opt) { this.focus(this.anchor(id), opt); }
  focusArmy(id, opt) { const p = this.armyPos.get(id); if (p) this.focus([p.tu, p.tv], opt); }
  // Вписать набор точек мира с учётом слоёв (кнопка «⤢» ленты)
  fitPoints(pts) {
    if (!pts.length) return;
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (const [u, v] of pts) { x0 = Math.min(x0, u); y0 = Math.min(y0, v); x1 = Math.max(x1, u); y1 = Math.max(y1, v); }
    const visH = Math.max(120, this.h - (this.inset.top || 0) - (this.inset.bottom || 0));
    const ppk = Math.min(4.2, Math.max(0.7, Math.min((this.w - 120) / Math.max(1, x1 - x0), (visH - 150) / Math.max(1, y1 - y0))));
    this.focus([(x0 + x1) / 2, (y0 + y1) / 2], { ppk, ms: 300 });
  }

  reduceMotion() {
    if (this._rm === undefined) this._rm = typeof matchMedia !== 'undefined' ? matchMedia('(prefers-reduced-motion: reduce)') : null;
    return !!(this._rm && this._rm.matches);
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
    // туман войны (контракт: counties[].fog): нет поля у хоста — карта открыта целиком
    const R = st.rel || null;
    this.rel = R;
    const fogSig = R && R.fog ? JSON.stringify(R.fog) : '';
    if (fogSig !== this.fogSig) { this.fogSig = fogSig; this.map.setFog(R && R.fog ? { ...R.fog } : null); }
    this.relSig = R && R.counties ? [...R.counties].map(([id, o]) => id + ':' + o.rel + ':' + (o.war || '') + ':' + (o.fog || '')).join('|') : '';
    // сезон: акварель «перетекает» (А-13)
    if (st.season && st.season !== this.season) { this.season = st.season; this.map.setSeason(st.season); }
    // столица игрока светится на карте
    const cap = ((m.realms || []).find((r) => r.rel === 'mine' && r.capital) || {}).capital || (m.counties.find((c) => c.mine && c.domain) || {}).id || null;
    if (cap !== this.capital) { this.capital = cap; this.map.setCapital(cap ? this.anchor(cap) : null); }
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
    // войска: цель позиции (между графствами по доле шага); вид войны (контракт 19 §10.1) — из st.war, иначе сырые
    const seen = new Set();
    for (const a of (st.war ? st.war.armies : m.armies)) {
      const tgt = this.armyTarget(a);
      seen.add(a.id);
      let p = this.armyPos.get(a.id);
      if (!tgt) { if (p) this.armyPos.delete(a.id); continue; }
      if (!p) { p = { u: tgt[0], v: tgt[1], trail: [] }; this.armyPos.set(a.id, p); }
      p.tu = tgt[0]; p.tv = tgt[1]; p.a = a;
    }
    for (const k of [...this.armyPos.keys()]) if (!seen.has(k)) this.armyPos.delete(k);
    this.syncCrowd();
    this.dirty = true;
  }

  // Подписи карты пишутся в кэше под стягами: говорим рендереру, где стоят войска и битвы, — имена городов и держав их
  // обходят. Идущие войска не считаем: кэш карты не переписывается каждый день пути.
  syncCrowd() {
    if (!this.map.setCrowd) return;
    const at = new Map(), put = (id, uv, k) => { if (!uv) return; const o = at.get(id) || { u: uv[0], v: uv[1], n: 0, seal: false }; if (k) o.seal = true; else o.n++; at.set(id, o); };
    for (const p of this.armyPos.values()) { const a = p.a; if (a && !(a.next && (a.t || 0) > 0.03) && armyVisible(a, this.rel)) put(a.loc, this.anchor(a.loc)); }
    for (const b of ((this.st.war || {}).battles) || []) if (b.mine || b.war === 'mine' || fogOf(this.rel, b.county) !== 'unknown') put(b.county, this.anchor(b.county), true);
    const list = [...at.values()], sig = JSON.stringify(list);
    if (sig === this.crowdSig) return;
    this.crowdSig = sig; this.map.setCrowd(list);
  }

  armyTarget(a) {
    const A = this.anchor(a.loc); if (!A) return null;
    if (!a.next) return [A[0], A[1]];
    const B = this.anchor(a.next); if (!B) return [A[0], A[1]];
    const t = a.t || 0;
    return [A[0] + (B[0] - A[0]) * t, A[1] + (B[1] - A[1]) * t];
  }

  // ── Ввод: войско (по экрану) → место (его графство) → графство ───────────────
  // Касание выбирает ближайший стяг после раскладки веером; при равенстве первым идёт моё, затем враг (19 §2.3).
  armyAt(x, y) {
    const PRI = { mine: 0, enemy: 1, threat: 1, ally: 2, neutral: 3 };
    let best = null, bd = Infinity;
    for (const h of this.armyHits) {
      const inside = x >= h.x && x <= h.x + h.w && y >= h.y && y <= h.y + h.h;
      const d = inside ? 0 : Math.hypot(Math.max(h.x - x, 0, x - h.x - h.w), Math.max(h.y - y, 0, y - h.y - h.h));
      if (d > 14) continue;
      const score = d * 10 + (PRI[h.rel] != null ? PRI[h.rel] : 4);
      if (score < bd) { bd = score; best = h; }
    }
    return best;
  }
  tap(hit, e) {
    const x = e ? e.offsetX : 0, y = e ? e.offsetY : 0;
    const inRect = (h) => x >= h.x && x <= h.x + h.w && y >= h.y && y <= h.y + h.h;
    const chip = this.chipHits.find(inRect);
    const ah = chip ? null : this.armyAt(x, y);
    const army = chip ? null : ah ? ah.id : null;
    const seal = !army && !chip ? this.sealHits.find(inRect) : null;
    const pin = !army && !seal && !chip ? this.pinHits.find(inRect) : null;
    let county = null, site = null;
    if (hit && hit.type === 'site') { site = hit.id; county = this.siteCounty.get(hit.id) || null; }
    else if (hit && hit.type === 'county') county = hit.id;
    if (this.onTapCb) this.onTapCb({ army, county, site, x, y, battle: seal ? seal.b : null, pin: pin ? pin.p : null, stack: chip ? chip.ids : null });
  }

  // ── Перетаскивание своего стяга к графству (19 §3.1) ─────────────────────────
  dragStart(x, y) {
    if (!this.onDrag || this.onDrag.enabled && !this.onDrag.enabled()) return false;
    const h = this.armyAt(x, y);
    if (!h || h.rel !== 'mine' || !(x >= h.x && x <= h.x + h.w && y >= h.y && y <= h.y + h.h)) return false;
    this.dragging = { army: h.id, x, y, fx: h.fx, fy: h.fy, county: null, live: false };
    return true;
  }
  dragMove(x, y, moved) {
    const d = this.dragging; if (!d) return;
    d.x = x; d.y = y;
    if (moved > 10 && !d.live) { d.live = true; if (this.onDrag.begin) this.onDrag.begin(d.army); }
    if (!d.live) return;
    const hit = this.map.hitTest(x, y);
    const c = hit && hit.type === 'site' ? this.siteCounty.get(hit.id) : hit && hit.type === 'county' ? hit.id : null;
    if (c !== d.county) { d.county = c; if (c && this.onDrag.over) this.onDrag.over(d.army, c); }
    this.dirty = true;
  }
  dragEnd(x, y, hit) {
    const d = this.dragging; this.dragging = null; this.dirty = true;
    if (!d) return;
    const c = hit && hit.type === 'site' ? this.siteCounty.get(hit.id) : hit && hit.type === 'county' ? hit.id : d.county;
    if (this.onDrag.drop) this.onDrag.drop(d.army, c || null);
  }
  dragCancel() { const d = this.dragging; this.dragging = null; this.dirty = true; if (d && d.live && this.onDrag.cancel) this.onDrag.cancel(d.army); }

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
    // покой — 24 кадра в секунду (в облегчённом режиме 8), движение и жест — каждый кадр экрана; без движения — только по делу
    const still = this.reduceMotion(), live = !still && t - (this.drawT || 0) >= (this.map.light ? 125 : 41);
    // карту тянут: между перерисовками слой стягов просто едет вместе с ней (transform — почти даром); щипок рисуем каждый кадр
    const v = this.map.view, d = this.drawn, slide = this.viewDirty && !this.dirty && !moving && !this.dragging && d && d.ppk === v.ppk && t - (this.drawT || 0) < 48;
    if (slide) { const dx = Math.round((d.cx - v.cx) * v.ppk * this.dpr) / this.dpr, dy = Math.round((d.cy - v.cy) * v.ppk * this.dpr) / this.dpr; this.over.style.transform = `translate(${dx}px,${dy}px)`; this.slid = true; }
    else if (moving || this.dirty || this.viewDirty || this.dragging || live || (still && t - (this.drawT || 0) >= 500)) {
      this.drawT = t; this.draw(still ? 0 : t); this.dirty = this.viewDirty = false; this.drawn = v;
      if (this.slid) { this.over.style.transform = ''; this.slid = false; }
    }
    requestAnimationFrame((tt) => this.loop(tt));
  }

  // Рендерер карты рисует только чернильный след похода; стяги — слой игры в экранных пикселях (draw → banners).
  pushArmies() {
    const list = [];
    for (const [id, p] of this.armyPos) {
      const a = p.a; if (!a || !armyVisible(a, this.rel)) continue;
      const color = (REL[a.rel] || REL.neutral).fill;
      list.push({ id, u: p.u, v: p.v, trail: p.trail.length >= 4 ? p.trail.concat([p.u, p.v]) : [], color, label: '', noFigure: true });
    }
    this.armySig = list.length + '|' + (this.fogSig || '').length;
    this.map.setArmies(list);
  }

  // Портрет для медальона стяга: SVG дизайн-системы → Image (кэш по ключу)
  img(lead) {
    if (!lead) return null;
    const key = lead.portrait || lead.id;
    if (!key) return null;
    let im = this.imgs.get(key);
    if (im) return im;
    im = new Image();
    im.onload = () => { this.dirty = true; };
    if (faceForCanvas({ key: lead.portrait || lead.id }, (src) => { im.src = src; })) { this.imgs.set(key, im); return im; }
    try {
      const svg = portrait({ id: lead.portrait || lead.id, key: lead.portrait || undefined, name: lead.name, age: 34, ruler: !!lead.ruler }, 56, 'calm', { frame: false });
      im.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
    } catch (e) { /* портрет — украшение */ }
    this.imgs.set(key, im);
    if (this.imgs.size > 120) this.imgs.delete(this.imgs.keys().next().value);
    return im;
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
    // режим похода: достижимые графства тонируются по дням пути (19 §3.1)
    if (this.reach) this.drawReach(g, ppk);
    else this.drawRelationsCached(g, ppk);
    const R = this.rel;
    const hidden = (id) => fogOf(R, id) === 'unknown';

    // кольца бургов: двойной частокол вокруг места
    const mineC = new Set(st.map.counties.filter((c) => c.mine).map((c) => c.id));
    for (const s of (st.works && st.works.sites) || []) {
      if (!s.burh || hidden(s.county) || (ppk < 2.6 && !(mineC.has(s.county) && s.hides > 0))) continue;
      const p = S(s.place); if (!p) continue;
      // частокол бурга лежит на земле вокруг места: тёмный ров, поверх — золотистые колья
      const r = Math.max(15, 9.5 * Math.min(2.4, ppk)), ry = r * 0.5, cy = p[1] - 2;
      g.save(); g.lineCap = 'round';
      g.strokeStyle = 'rgba(28,16,8,0.6)'; g.lineWidth = 3.4; g.beginPath(); g.ellipse(p[0], cy, r, ry, 0, 0, Math.PI * 2); g.stroke();
      g.strokeStyle = '#F0C878'; g.lineWidth = 2; g.setLineDash([0.4, 3.4]); g.beginPath(); g.ellipse(p[0], cy - 0.6, r, ry, 0, 0, Math.PI * 2); g.stroke(); g.restore();
    }

    // строительные леса и молот: наши стройки всегда, чужие — при приближении
    for (const w of (st.works && st.works.projects) || []) {
      if (!w.place || (!w.mine && (ppk < 3 || hidden(w.county || this.siteCounty.get(w.place))))) continue;
      const p = S(w.place); if (!p) continue;
      g.save(); g.translate(p[0] + 12 * os, p[1] - 12 * os); g.scale(os, os);
      this.scaffold(g, 0, 0, w.total ? w.done / w.total : 0, w.mine, w.stall && w.stall !== 'None' && w.stall !== 'Waiting', sec);
      g.restore();
      if (w.mine && ppk >= 2) this.tag(g, p[0] + 18, p[1] + 10, (w.done === 0 && w.stall === 'Waiting' ? 'заказано, 0/' + w.total + ' мес.' : 'стройка ' + w.done + '/' + w.total + ' мес.'), '#3B2A1C', true);
    }

    // малые работы и вал: один щиток на край — с заступом и пунктиром, пока роют, с частоколом, когда заслон стоит (24 §4.3).
    // Сила стен u — от ведущего: единица — вал или починенная стена, половина — старая стена, с которой начали.
    // На общем плане — только знак, без подписи; месяцы подписаны вблизи, как у стройки. Свои края, чужие не раскрываем.
    const forts = new Map();
    for (const s of (st.works && st.works.sites) || []) if (Number(s.u) >= 1 && mineC.has(s.county)) forts.set(s.county, { done: true });
    for (const w of (st.works && st.works.fieldWorks) || []) if (mineC.has(w.county) && (!w.ready || !forts.has(w.county))) forts.set(w.county, { done: !!w.ready, w });
    for (const [id, f] of forts) {
      const p = S(id); if (!p) continue;
      // слева от места: справа леса стройки, под ним — имя; стоит войско — выше, рядом со стягом, чтобы его плашка знак не закрыла
      const held = st.map.armies.some((a) => a.loc === id && !a.next), x = p[0] - (held ? 40 : 27) * os, y = p[1] - (held ? 27 : 7) * os;
      workSign(g, x, y, 0.86 * os, f.done);
      if (!f.done && ppk >= 2) this.tag(g, x, y - 22 * os, word1(f.w.nameRu) + ' ' + f.w.done + '/' + f.w.total + ' мес.', '#3B2A1C', true);
    }

    // осады: кольцо с долей хода, развилка пульсирует
    for (const c of st.map.counties) {
      if (!c.siege || (!c.siege.mine && hidden(c.id))) continue;
      const p = S(c.id); if (!p) continue;
      const r = 22, pr = Math.max(0, Math.min(1, c.siege.p || 0));
      g.save();
      g.lineWidth = 8; g.strokeStyle = 'rgba(24,8,6,0.8)'; g.beginPath(); g.arc(p[0], p[1] - 8, r, 0, Math.PI * 2); g.stroke();
      g.lineWidth = 5; g.strokeStyle = 'rgba(255,240,206,0.95)';
      g.beginPath(); g.arc(p[0], p[1] - 8, r, 0, Math.PI * 2); g.stroke();
      g.lineWidth = 3; g.strokeStyle = c.siege.mine ? CINNABAR : realmColor(c.siege.by);
      g.beginPath(); g.arc(p[0], p[1] - 8, r, -Math.PI / 2, -Math.PI / 2 + pr * Math.PI * 2); g.stroke();
      if (c.siege.fork) { g.globalAlpha = 0.4 + 0.4 * Math.sin(sec * 5); g.lineWidth = 2; g.beginPath(); g.arc(p[0], p[1] - 8, r + 6, 0, Math.PI * 2); g.stroke(); }
      g.restore();
      // костры осаждающих по кольцу: осаду видно и без чтения дуги
      if (this.map.view.ppk >= 1) for (let i = 0; i < 6; i++) {
        const a = i / 6 * Math.PI * 2 + 0.3, fx = p[0] + Math.cos(a) * 30, fy = p[1] - 8 + Math.sin(a) * 26, f = 3.4 + Math.sin(sec * 8 + i * 2) * 0.7;
        g.fillStyle = 'rgba(255,120,30,0.4)'; g.beginPath(); g.arc(fx, fy, f * 2.2, 0, Math.PI * 2); g.fill();
        g.fillStyle = '#D8341A'; g.beginPath(); g.moveTo(fx - f * 0.9, fy + 2); g.quadraticCurveTo(fx - f, fy - f, fx, fy - f * 2); g.quadraticCurveTo(fx + f, fy - f, fx + f * 0.9, fy + 2); g.closePath(); g.fill();
        g.fillStyle = '#FFD35C'; g.beginPath(); g.arc(fx, fy - f * 0.2, f * 0.5, 0, Math.PI * 2); g.fill();
      }
      this.towerGlyph(g, p[0], p[1] - 8);
    }

    // play/fix K-04/V-16: дым над грабежом, гарь первый год, пепелище потом; V-06 стрелка Обжитости; V-11 знак перекрытой реки
    for (const c of st.map.counties) {
      if (!(c.pillage || c.burnt || c.ashes || c.devUp || c.blocked) || hidden(c.id)) continue;
      const p = S(c.id); if (!p) continue;
      if (c.pillage || c.burnt || c.ashes) {
        g.save();
        // пятно гари под местом
        g.globalAlpha = c.ashes ? 0.35 : 0.55;
        g.fillStyle = c.ashes ? '#6E655A' : '#2B2118';
        g.beginPath(); g.ellipse(p[0], p[1] + 4, 20, 9, 0, 0, Math.PI * 2); g.fill();
        // клубы дыма: живой грабёж — гуще и выше
        const n = c.pillage ? 5 : 0; // дым пожарища рисует сама карта (renderer: smoke)
        for (let i = 0; i < n; i++) {
          const t = (sec * 0.35 + i / n) % 1;
          g.globalAlpha = (1 - t) * (c.pillage ? 0.7 : 0.4);
          g.fillStyle = i % 2 ? '#4A423A' : '#6B625A';
          g.beginPath(); g.arc(p[0] + Math.sin(t * 6 + i) * 6, p[1] - 6 - t * (c.pillage ? 46 : 28), 5 + t * 9, 0, Math.PI * 2); g.fill();
        }
        if (c.pillage) { g.globalAlpha = 0.85; g.fillStyle = '#C2402F'; g.beginPath(); g.moveTo(p[0] - 6, p[1]); g.quadraticCurveTo(p[0], p[1] - 14 - Math.sin(sec * 9) * 3, p[0] + 6, p[1]); g.fill(); }
        g.restore();
        if (ppk >= 2 || c.pillage) this.tag(g, p[0], p[1] - 40, c.pillage ? 'грабят' : c.burnt ? 'гарь' : 'пепелище', c.pillage ? CINNABAR : '#3B2A1C', true);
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
    const MINE = REL.mine.fill;
    for (const [id, p] of this.armyPos) {
      const a = p.a; if (!a || a.rel !== 'mine' || !a.path || (this.preview && this.preview.army === id)) continue;
      const pts = [W2S(p.u, p.v)].concat(a.path.map((c) => S(c)).filter(Boolean));
      if (pts.length < 2) continue;
      g.save(); g.strokeStyle = 'rgba(46,95,168,0.8)'; g.lineWidth = 2; g.setLineDash([2, 5]); g.lineCap = 'round';
      g.beginPath(); g.moveTo(pts[0][0], pts[0][1]); for (const q of pts.slice(1)) g.lineTo(q[0], q[1]); g.stroke(); g.restore();
      const e = pts[pts.length - 1]; this.flagPin(g, e[0], e[1], MINE);
    }
    const pv = this.preview;
    if (pv && pv.path && pv.path.length) this.drawPreview(g, pv, sec, S, W2S);

    // стяги, печати битв, булавки двора (19 §2)
    this.drawWar(g, sec, ppk, S, W2S);
  }

  countyPaths() {
    if (!this.cpaths) {
      this.cpaths = new Map();
      for (const c of this.pack.counties) {
        const path = new Path2D();
        for (const poly of c.polys || []) for (const ring of poly) { if (!ring || ring.length < 6) continue; path.moveTo(ring[0], ring[1]); for (let i = 2; i < ring.length; i += 2) path.lineTo(ring[i], ring[i + 1]); path.closePath(); }
        this.cpaths.set(c.id, path);
      }
      // общие границы графств: кромка отношения рисуется по ним изнутри графства
      this.epaths = new Map();
      for (const e of this.pack.edges || []) {
        if (!e.pts || e.pts.length < 4) continue;
        const path = new Path2D(); path.moveTo(e.pts[0], e.pts[1]); for (let i = 2; i < e.pts.length; i += 2) path.lineTo(e.pts[i], e.pts[i + 1]);
        for (const id of [e.a, e.b]) { if (!id) continue; if (!this.epaths.has(id)) this.epaths.set(id, []); this.epaths.get(id).push({ other: id === e.a ? e.b : e.a, path }); }
      }
    }
    return this.cpaths;
  }

  // Слой отношений меняется редко (смена владельцев, войны, туман) — рисуем его в запасной холст и перерисовываем,
  // только когда сдвинулся вид или пришли новые отношения
  drawRelationsCached(g, ppk) {
    if (!this.rel || !this.rel.counties) return;
    const v = this.map.view;
    if (!this.relCv) { this.relCv = document.createElement('canvas'); this.relKey = ''; }
    const cv = this.relCv, sig = this.relSig + '|' + this.over.width + 'x' + this.over.height, view = v.cx + ',' + v.cy + ',' + v.ppk, now = performance.now();
    if (view !== this.relView) { this.relView = view; this.relT = now; }
    // пока карту тянут, кромки едут вместе с ней картинкой; заново рисуем, когда вид успокоился или уехал далеко
    const o = this.relAt, scale = o ? v.ppk / o.ppk : 1, dx = o ? (o.cx - v.cx) * v.ppk : 0, dy = o ? (o.cy - v.cy) * v.ppk : 0;
    const settled = now - this.relT > 130, far = !o || scale > 1.7 || scale < 0.6 || Math.abs(dx) > this.w * 0.2 || Math.abs(dy) > this.h * 0.14;
    if (sig !== this.relKey || far || (settled && (dx || dy || scale !== 1))) {
      this.relKey = sig; this.relAt = { cx: v.cx, cy: v.cy, ppk: v.ppk };
      const px = Math.round(this.w * 0.2), py = Math.round(this.h * 0.14), cw = Math.round((this.w + 2 * px) * this.dpr), ch = Math.round((this.h + 2 * py) * this.dpr);
      if (cv.width !== cw || cv.height !== ch) { cv.width = cw; cv.height = ch; }
      const c = cv.getContext('2d');
      c.setTransform(1, 0, 0, 1, 0, 0); c.clearRect(0, 0, cv.width, cv.height);
      c.setTransform(this.dpr, 0, 0, this.dpr, px * this.dpr, py * this.dpr);
      this.relPad = [px, py];
      this.drawRelations(c, ppk);
      return void this.blitRelations(g, 1, 0, 0);
    }
    this.blitRelations(g, scale, dx, dy);
  }
  blitRelations(g, k, dx, dy) {
    const cv = this.relCv, d = this.dpr, [px, py] = this.relPad;
    if (k === 1) { g.save(); g.setTransform(1, 0, 0, 1, 0, 0); g.imageSmoothingEnabled = false; g.drawImage(cv, Math.round((dx - px) * d), Math.round((dy - py) * d)); g.restore(); return; }
    const w = cv.width / d * k, h = cv.height / d * k;
    g.drawImage(cv, this.w / 2 + dx - w / 2, this.h / 2 + dy - h / 2, w, h);
  }

  // «Кто есть кто» на карте (жалоба владельца): кромка графства изнутри цветом отношения — своё синим, союзники зелёным,
  // враги алым с лёгкой заливкой, угроза рыжим пунктиром; чужие — без кромки. Акварель держав под кромкой остаётся.
  // Зона войны: косая штриховка — моя война алая, чужая бурая; плюс знак скрещённых клинков (не только цвет).
  // Туман: в «неведомом» графстве ни кромки, ни штриховки; в «слыхали» — бледнее.
  drawRelations(g, ppk) {
    const R = this.rel; if (!R || !R.counties) return;
    const paths = this.countyPaths();
    const v = this.map.view;
    const band = Math.max(3, Math.min(9, 2 + ppk * 1.6));
    g.save();
    g.transform(v.ppk, 0, 0, v.ppk, this.w / 2 - v.cx * v.ppk, this.h / 2 - v.cy * v.ppk);
    g.lineJoin = 'round'; g.lineCap = 'round';
    for (const [id, o] of R.counties) {
      const path = paths.get(id); if (!path || o.fog === 'unknown') continue;
      const col = REL_EDGE[o.rel];
      const dim = o.fog === 'heard' ? 0.55 : 1;
      if (!col && !o.war) continue;
      g.save();
      g.clip(path, 'evenodd');
      if (o.rel === 'enemy') { g.globalAlpha = 0.12 * dim; g.fillStyle = col; g.fill(path, 'evenodd'); }
      if (col) {
        for (const e of this.epaths.get(id) || []) {
          const other = R.counties.get(e.other);
          if (other && other.rel === o.rel && other.fog !== 'unknown') continue;
          // «Живой мир»: кромка светится изнутри графства — широкий мягкий ореол, полоса и яркая нить по самой границе
          g.strokeStyle = col;
          g.setLineDash([]);
          g.globalAlpha = 0.2 * dim; g.lineWidth = (band * 3.6) / v.ppk; g.stroke(e.path);
          g.setLineDash(o.rel === 'threat' ? [6 / v.ppk, 4 / v.ppk] : []);
          g.globalAlpha = 0.62 * dim; g.lineWidth = (band * 1.7) / v.ppk; g.stroke(e.path);
          g.globalAlpha = 0.95 * dim; g.lineWidth = (band * 0.7) / v.ppk; g.stroke(e.path);
        }
        g.setLineDash([]);
      }
      if (o.war) {
        // штриховка в экранных пикселях, клип графства остаётся
        g.save();
        g.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
        const HW = this.relPad[0] * 2 + this.w, HH = this.relPad[1] * 2 + this.h;
        g.globalAlpha = (o.war === 'mine' ? 0.62 : 0.44) * dim;
        g.strokeStyle = o.war === 'mine' ? '#C8201A' : '#4E3A2A'; g.lineWidth = o.war === 'mine' ? 2 : 1.4;
        g.beginPath();
        const step = o.war === 'mine' ? 9 : 12;
        for (let x = -HH; x < HW; x += step) { g.moveTo(x, HH); g.lineTo(x + HH, 0); }
        g.stroke();
        g.restore();
      }
      g.restore();
    }
    g.restore();
    // знак зоны войны у места графства (под стягами): алые клинки — наша война, бурые — чужая
    if (ppk >= 0.9) for (const [id, o] of R.counties) {
      if (!o.war || o.fog === 'unknown') continue;
      const p = this.screenOf(id); if (!p) continue;
      this.warMark(g, p[0] - 30, p[1] + 2, o.war === 'mine');
    }
  }

  // Скрещённые клинки на кружке Ø22: знак зоны войны (форма, а не только цвет)
  warMark(g, x, y, mine) {
    g.save(); g.translate(x, y);
    g.beginPath(); g.arc(0, 0, 11, 0, Math.PI * 2); g.fillStyle = mine ? '#A3201B' : '#6E5A44'; g.fill();
    g.lineWidth = 3.4; g.strokeStyle = 'rgba(20,8,6,0.9)'; g.stroke(); g.lineWidth = 1.6; g.strokeStyle = mine ? '#FFD35C' : '#E6DAC0'; g.stroke();
    g.strokeStyle = '#FFF6E2'; g.lineCap = 'round';
    for (const d of [1, -1]) {
      g.lineWidth = 2; g.beginPath(); g.moveTo(-5 * d, -5); g.lineTo(4.6 * d, 4.6); g.stroke();
      g.lineWidth = 1.7; g.beginPath(); g.moveTo(1.6 * d, 5.8); g.lineTo(5.8 * d, 1.6); g.stroke();
    }
    g.restore();
  }

  drawReach(g, ppk) {
    const R = this.reach; if (!R || !R.days) return;
    const v = this.map.view;
    this.countyPaths();
    g.save();
    g.transform(v.ppk, 0, 0, v.ppk, this.w / 2 - v.cx * v.ppk, this.h / 2 - v.cy * v.ppk);
    for (const [id, d] of R.days) {
      const path = this.cpaths.get(id); if (!path || id === R.from) continue;
      g.fillStyle = d <= 10 ? 'rgba(46,95,168,0.20)' : d <= 20 ? 'rgba(46,95,168,0.34)' : 'rgba(24,40,80,0.46)';
      g.fill(path, 'evenodd');
    }
    if (R.hover && this.cpaths.get(R.hover)) { g.lineWidth = 2.5 / v.ppk; g.strokeStyle = '#E0B12E'; g.stroke(this.cpaths.get(R.hover)); }
    g.restore();
    if (ppk >= 1.1) for (const [id, d] of R.days) {
      if (id === R.from || (this.preview && this.preview.to === id)) continue;
      const p = this.screenOf(id); if (!p) continue;
      this.tag(g, p[0], p[1] + 26, d + ' дн.', d <= 10 ? '#24467E' : d <= 20 ? '#1F3A66' : '#16294A', true);
    }
  }

  drawPreview(g, pv, sec, S, W2S) {
    const p0 = this.armyPos.get(pv.army);
    const pts = pv.path.map((n) => ({ id: n.id, xy: S(n.id), supply: n.supply, day: n.day, meet: n.meet })).filter((q) => q.xy);
    if (p0) pts.unshift({ id: null, xy: W2S(p0.u, p0.v), supply: 'green', day: 0 });
    if (pts.length < 2) return;
    const col = pv.color || REL.mine.fill;
    g.save(); g.lineCap = 'round';
    for (let i = 1; i < pts.length; i++) {
      const a = pts[i - 1].xy, b = pts[i].xy;
      g.strokeStyle = 'rgba(251,245,230,0.92)'; g.lineWidth = 8; g.setLineDash([]);
      g.beginPath(); g.moveTo(a[0], a[1]); g.lineTo(b[0], b[1]); g.stroke();
      g.strokeStyle = pts[i].meet ? '#A3201B' : pts[i].supply === 'red' ? '#A8321F' : col; g.lineWidth = 4; g.setLineDash([8, 6]); g.lineDashOffset = -sec * 20;
      g.beginPath(); g.moveTo(a[0], a[1]); g.lineTo(b[0], b[1]); g.stroke();
    }
    g.restore();
    // метки каждые 5 дней
    for (let k = 5; k < (pv.days || 0); k += 5) {
      for (let i = 1; i < pts.length; i++) {
        const d0 = pts[i - 1].day || 0, d1 = pts[i].day || 0;
        if (k <= d0 || k > d1 || d1 === d0) continue;
        const f = (k - d0) / (d1 - d0), a = pts[i - 1].xy, b = pts[i].xy;
        const x = a[0] + (b[0] - a[0]) * f, y = a[1] + (b[1] - a[1]) * f;
        g.save(); g.beginPath(); g.arc(x, y, 10, 0, Math.PI * 2); g.fillStyle = '#FBF5E6'; g.fill(); g.lineWidth = 1.5; g.strokeStyle = col; g.stroke();
        g.font = '700 12px "Noto Sans", system-ui, sans-serif'; g.fillStyle = col; g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText(String(k), x, y + 0.5); g.restore();
        break;
      }
    }
    // опасности пути
    for (const dg of pv.dangers || []) {
      const at = dg.county ? S(dg.county) : null; if (!at) continue;
      this.tag(g, at[0], at[1] - 46 - (dg.row || 0) * 18, dg.text, dg.kind === 'meet' || dg.kind === 'hunger' ? '#A3201B' : '#6B4A1A', true);
    }
    const end = pts[pts.length - 1];
    this.flagPin(g, end.xy[0], end.xy[1], col);
    this.tag(g, end.xy[0], end.xy[1] - 30, pv.label || '', col);
  }

  // ── Стяги: раскладка веером, разведение, рисунок, зоны касания ──────────────
  drawWar(g, sec, ppk, S, W2S) {
    const w = this.st && this.st.war;
    this.armyHits = []; this.sealHits = []; this.pinHits = []; this.chipHits = [];
    const ORDER = { mine: 0, ally: 1, enemy: 2, threat: 2, neutral: 3 };
    const items = [];
    const RL = this.rel;
    for (const [id, p] of this.armyPos) {
      const a = p.a; if (!a || !armyVisible(a, RL)) continue;
      const s = W2S(p.u, p.v);
      if (s[0] < -80 || s[1] < -120 || s[0] > this.w + 80 || s[1] > this.h + 120) continue;
      items.push({ id, a, sx: s[0], sy: s[1], moving: !!a.next && (a.t || 0) > 0.03 });
    }
    // группы: войска, стоящие в одном графстве
    const groups = new Map();
    for (const it of items) { const k = it.moving ? 'm:' + it.id : 'c:' + it.a.loc; if (!groups.has(k)) groups.set(k, []); groups.get(k).push(it); }
    const placed = [];
    const small = ppk < 0.6;
    const gap = small ? 30 : 64;
    for (const list of groups.values()) {
      list.sort((x, y) => (ORDER[x.a.rel] - ORDER[y.a.rel]) || ((y.a.men || 0) - (x.a.men || 0)));
      const over = list.length > 4;
      const show = over ? list.slice(0, 3) : list;
      const n = show.length + (over ? 1 : 0);
      const ax = list[0].sx, ay = list[0].sy;
      for (let i = 0; i < n; i++) {
        const off = (i - (n - 1) / 2) * gap;
        const x = ax + off, y = ay + (n > 1 ? 10 + Math.abs(off) * 0.14 : 0);
        const it = show[i];
        if (it) placed.push({ ...it, x, y, ax, ay, fan: n > 1, row: n > 1 ? i % 2 : 0, plateMax: n > 1 ? (i === n - 1 && it.a.host ? 146 : gap * 2 - 6) : it.a.host ? 172 : 132 });
        else placed.push({ chip: true, ids: list.slice(3).map((z) => z.id), x, y, ax, ay, fan: true, a: { rel: 'neutral' } });
      }
    }
    // разведение перекрытий между группами (по горизонтали)
    const rw = small ? 28 : 50, top = small ? 28 : 72, bot = small ? 2 : 22;
    for (let pass = 0; pass < 5; pass++) {
      let moved = false;
      for (let i = 0; i < placed.length; i++) for (let j = i + 1; j < placed.length; j++) {
        const A = placed[i], B = placed[j];
        const ox = rw - Math.abs(A.x - B.x), oy = (top + bot) - Math.abs(A.y - B.y);
        if (ox > 0 && oy > 0) {
          const d = (ox / 2 + 0.5) * (A.x <= B.x ? -1 : 1);
          A.x += d; B.x -= d; moved = true;
        }
      }
      if (!moved) break;
    }
    // подписи соседних стягов из разных групп (идущие войска, соседние графства): если таблички легли бы друг на друга,
    // правая уходит на ряд ниже — как в веере стопки
    if (!small) {
      const solo = placed.filter((p) => !p.chip).sort((x, y) => x.x - y.x);
      for (let i = 0; i < solo.length; i++) for (let j = i + 1; j < solo.length; j++) {
        const A = solo[i], B = solo[j];
        if (B.x - A.x >= 132) break;
        if (A.fan && B.fan && A.ax === B.ax && A.ay === B.ay) continue;
        const la = A.y + (A.row ? 24 : 0), lb = (r) => B.y + (r ? 24 : 0);
        if (Math.abs(la - lb(B.row || 0)) < 22) { const r = Math.abs(la - lb(0)) >= Math.abs(la - lb(1)) ? 0 : 1; if (r !== (B.row || 0)) { B.row = r; B.plateMax = B.plateMax || 132; } }
      }
    }
    // рисуем: чужие снизу, мои сверху, выбранное последним
    placed.sort((x, y) => (ORDER[y.a.rel] - ORDER[x.a.rel]) || ((x.id === this.selArmy) - (y.id === this.selArmy)));
    // «Уменьшить движение»: свечение стягов, печать битвы и шаг фигурок — постоянные (R11)
    const still = this.reduceMotion();
    const pulse = still ? 0.7 : 0.5 + 0.5 * Math.sin(sec * Math.PI * 2 / 1.2);
    const hl = this.highlight && this.highlight.until > performance.now() ? this.highlight.id : null;
    for (const it of placed) {
      if (Math.abs(it.x - it.ax) > 3 || Math.abs(it.y - it.ay) > 3) {
        g.save(); g.strokeStyle = 'rgba(30,22,16,0.55)'; g.lineWidth = 1; g.beginPath(); g.moveTo(it.x, it.y); g.lineTo(it.ax, it.ay); g.stroke();
        g.beginPath(); g.arc(it.ax, it.ay, 2.2, 0, Math.PI * 2); g.fillStyle = 'rgba(30,22,16,0.7)'; g.fill(); g.restore();
      }
      if (it.chip) {
        const r = drawStackChip(g, it.x, it.y, it.ids.length);
        this.chipHits.push({ ...r, ids: it.ids });
        continue;
      }
      const a = it.a, R = REL[a.rel] || REL.neutral;
      const isMeArmy = !!(w && w.me && w.me.army === a.id);
      if (small) {
        const r = drawArmyDot(g, it.x, it.y, { rel: a.rel, fill: R.fill, edge: R.edge, edgeW: R.edgeW, dashed: R.dashed, text: a.vis === 'rumor' ? '?' : thousands(a.men != null ? a.men : Number(String(a.menText || '').replace(/\D/g, '')) || null), star: isMeArmy });
        this.armyHits.push({ id: a.id, rel: a.rel, ...r, fx: it.x, fy: it.y });
        continue;
      }
      // миниатюра-декор 18 px у подножия
      if (a.vis !== 'rumor') drawArmy(g, it.x - 14, it.y + 1, { color: R.fill, scale: 0.72, phase: a.status && a.status.icon === 'march' && !still ? sec * 0.9 : 0.2, figures: 2 });
      const heirHere = !!(w && w.heir && w.heir.army === a.id);
      const r = drawBanner(g, it.x, it.y, {
        fill: R.fill, edge: R.edge, edgeW: R.edgeW, shape: R.shape, dashed: R.dashed, mine: a.rel === 'mine', rel: a.rel,
        host: !!a.host && a.rel !== 'mine' && a.rel !== 'ally', heat: still ? 0.5 : 0.5 + 0.5 * Math.sin(sec * 2.2), flap: still ? 0 : Math.sin(sec * 1.7),
        sway: still ? 0 : 0.055 * Math.sin(sec * 1.5 + it.ax * 0.03) + 0.018 * Math.sin(sec * 3.7 + it.ay * 0.05),
        war: RL && RL.armyWar ? RL.armyWar.get(a.id) || null : a.war || null,
        label: a.label, sub: a.host ? 'Великое войско' : '', rumor: a.vis === 'rumor',
        pips: a.vis === 'rumor' ? [] : (a.pips || []).map((k) => { const K = KIND[k] || {}; return { band: K.band, ink: K.ink, mark: K.cls === 'heavy_infantry' ? 'heavy' : K.cls === 'spearmen' ? 'spear' : K.cls === 'archers' ? 'bow' : 'dot' }; }),
        nobles: a.nobles ? { n: a.nobles.n, slots: a.nobles.slots, heir: heirHere } : null,
        crown: isMeArmy, status: a.status && a.status.icon !== 'idle' ? a.status : null,
        img: a.vis === 'rumor' ? null : this.img(a.lead), img2: a.lead && a.lead.co ? this.img(a.lead.co) : null, initial: a.lead ? a.lead.name : '?',
        realm: a.realm && a.rel !== 'mine' ? realmColor(a.realm) : null,
        selected: a.id === this.selArmy || a.id === hl, pulse: a.near ? pulse : 0,
        ring: a.rel === 'mine' ? '#E0B12E' : '#F4ECD8',
        plateDy: it.row ? 24 : 0, plateMax: it.fan ? it.plateMax : null,
      });
      this.armyHits.push({ id: a.id, rel: a.rel, x: r.x, y: r.y, w: r.w, h: r.h, fx: it.x, fy: it.y, label: a.label, plateH: r.plate.h, plate: r.plate, plateFont: a.rel === 'mine' ? 13 : 12 });
    }
    // печати битв
    // наша битва ложится первой и занимает лучшее место, чужие — вокруг неё
    for (const b of [...((w && w.battles) || [])].sort((x, y) => (y.war === 'mine' || y.mine ? 1 : 0) - (x.war === 'mine' || x.mine ? 1 : 0))) {
      if (!b.mine && b.war !== 'mine' && fogOf(RL, b.county) === 'unknown') continue;
      const p = S(b.county); if (!p) continue;
      const here = placed.some((it) => !it.chip && Math.hypot(it.ax - p[0], it.ay - p[1]) < 4);
      let x = p[0], y = here ? p[1] - 134 : p[1] - 34;
      // печать не ложится на стяги и на другие печати: поднимаем, пока не станет свободно
      const hitsAt = (sx, sy) => this.armyHits.some((h) => sx + 36 > h.x && sx - 36 < h.x + h.w && sy + 54 > h.y && sy - 34 < h.y + h.h) || this.sealHits.some((h) => Math.abs(h.x + 34 - sx) < 72 && Math.abs(h.y + 34 - sy) < 78);
      if (hitsAt(x, y)) {
        const C = [[0, -34], [-74, 0], [74, 0], [0, -68], [-74, -40], [74, -40], [0, -102], [-74, -80], [74, -80], [0, -138], [-80, -124], [80, -124], [-150, -20], [150, -20], [-150, -90], [150, -90]];
        const c = C.find(([dx, dy]) => !hitsAt(x + dx, y + dy));
        if (c) { g.save(); g.strokeStyle = 'rgba(30,22,16,0.5)'; g.setLineDash([2, 3]); g.beginPath(); g.moveTo(p[0], p[1]); g.lineTo(x + c[0], y + c[1] + 20); g.stroke(); g.restore(); x += c[0]; y += c[1]; }
      }
      const att = REL[(b.att && b.att.rel) || 'mine'] || REL.mine, def = REL[(b.def && b.def.rel) || 'enemy'] || REL.enemy;
      // чья битва: наша — алая печать «наша война», чужая — серая «не наша»; место — из названия от хоста
      // хост: war — чьей войны битва (наша война, даже если наших людей в сече нет); mine — наши люди в сече
      const mineB = b.war === 'mine' || b.war === 'others' ? b.war === 'mine' : b.mine !== false;
      const round = b.roundRu || (b.phased ? 'Сеча' : 'итог');
      const r = drawBattleSeal(g, x, y, { phased: b.phased, mine: mineB, pulse: still ? 0.7 : 0.5 + 0.5 * Math.sin(sec * Math.PI), spin: still ? 0 : sec * 0.12, sparks: still ? null : (sec * 0.45) % 1, attColor: att.fill, attEdge: att.edge, defColor: def.fill, defEdge: def.edge,
        label: sealLabel(b, mineB), sub: (mineB ? 'наша война · ' : 'не наша · ') + round });
      this.sealHits.push({ ...r, b });
    }
    // булавки двора: правитель и наследник не при войске
    for (const pin of (w && w.pins) || []) {
      const p = S(pin.county); if (!p) continue;
      const here = placed.filter((it) => Math.hypot(it.ax - p[0], it.ay - p[1]) < 4).length;
      const x = p[0] - (here ? 26 + here * 27 + 24 : 0) - (pin.kind === 'heir' ? 36 : 0), y = p[1] + (pin.kind === 'heir' ? 6 : 0);
      const r = drawPin(g, x, y, pin.kind === 'heir' ? { small: true, letter: 'Н' } : { img: this.img({ portrait: pin.key || null, id: pin.char, name: pin.name, ruler: true }), crown: true, label: pin.name + ' — ' + (pin.text || '') });
      this.pinHits.push({ ...r, p: pin });
    }
    // перетаскивание: призрак стяга у пальца и линия от войска
    const d = this.dragging;
    if (d && d.live) {
      g.save(); g.strokeStyle = REL.mine.fill; g.lineWidth = 3; g.setLineDash([6, 5]); g.beginPath(); g.moveTo(d.fx, d.fy); g.lineTo(d.x, d.y); g.stroke(); g.restore();
      const pa = this.armyPos.get(d.army);
      if (pa && pa.a) drawBanner(g, d.x, d.y + 30, { fill: REL.mine.fill, edge: REL.mine.edge, edgeW: 3, shape: 'shield', label: pa.a.label, mine: true, dim: true, img: this.img(pa.a.lead) });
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
    g.font = (small ? '700 12px ' : '700 14px ') + '"Alegreya SC", Georgia, serif';
    const w = g.measureText(text).width + 12, h = small ? 18 : 22;
    g.fillStyle = 'rgba(255,244,216,0.97)'; g.strokeStyle = color; g.lineWidth = 1.4;
    g.beginPath(); if (g.roundRect) g.roundRect(x - w / 2, y - h / 2, w, h, 3); else g.rect(x - w / 2, y - h / 2, w, h); g.fill(); g.stroke();
    g.fillStyle = color; g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText(text, x, y + 1);
    g.restore();
  }
}
