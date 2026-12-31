// Живописная подложка карты: суша и море пишутся в браузере мазками (paint-core.js) — в воркере, чтобы игра не замирала;
// где воркеру холст недоступен, тем же кодом кусками в главном потоке. Здесь же контур суши для обрезки края вектором.

import { buildFields, paintLayers, grainTile, buildLandPath } from './paint-core.js';
import { loadImage, parsePack, finishPack } from './pack.js';
import { buildAtlas } from './glyphs.js';

const ART = new URL('../art/paint/', import.meta.url);
const clamp = (x, a, b) => (x < a ? a : x > b ? b : x);

let W = null, seq = 0; const wait = new Map();
function worker() {
  if (W !== null) return W;
  W = false;
  try {
    if (typeof Worker !== 'undefined' && typeof OffscreenCanvas !== 'undefined' && typeof createImageBitmap !== 'undefined') {
      W = new Worker(new URL('./paint-worker.js', import.meta.url), { type: 'module' });
      W.onmessage = (e) => { const p = wait.get(e.data.id); if (!p) return; wait.delete(e.data.id); if (e.data.ok) p.res(e.data.r); else p.rej(new Error(e.data.error)); };
      W.onerror = (e) => { const all = [...wait.values()]; wait.clear(); W = false; for (const p of all) p.rej(new Error('map worker: ' + (e.message || 'ошибка'))); };
    }
  } catch (e) { W = false; }
  return W;
}
const ask = (op, args) => { const w = worker(); if (!w) return Promise.reject(new Error('нет воркера')); const id = ++seq; return new Promise((res, rej) => { wait.set(id, { res, rej }); w.postMessage({ id, op, ...args }); }); };

// Передышка запасного пути: отдаём поток, когда кусок работы занял больше 12 мс.
let slice = 0;
const breath = () => { const t = performance.now(); if (t - slice < 12) return null; return new Promise((r) => setTimeout(() => { slice = performance.now(); r(); }, 0)); };

// Детальность суши: слабому телефону — по растру данных, остальным — в полтора раза подробнее.
const DETAIL = typeof navigator !== 'undefined' && navigator.deviceMemory && navigator.deviceMemory <= 2 ? 1 : 1.5;

const packs = new Map();
/** Пакет карты: данные разбирает воркер, картинки и карту графств — здесь. Повторный вызов отдаёт тот же пакет. */
export function openPack(base) {
  base = String(new URL(base, location.href));
  if (!packs.has(base)) packs.set(base, (async () => { let p; try { p = await ask('pack', { base }); } catch (e) { p = await parsePack(base); } return finishPack(p, base); })());
  return packs.get(base);
}
/** Атлас знаков (дома, деревья, горы, корабли) — тоже из воркера. */
let atlasP = null;
const ATLAS = 3;
export function openAtlas(scale = ATLAS) {
  return atlasP || (atlasP = ask('atlas', { scale }).catch(() => buildAtlas(scale, 2048)));
}
let warm = null;
/** Заранее, пока игрок смотрит заставку: пакет, поля, первый сезон и атлас. Ошибка не мешает: mountMap повторит путь. */
export function warmUp(base, season) {
  if (warm) return warm;
  return (warm = (async () => { try { const pack = await openPack(base); openAtlas(3); const P = await loadPaintData(pack); if (P) await paintSeason(P, season); } catch (e) { /* повторит mountMap */ } })());
}

/** Поля живописца. null — растров нет: рендерер берёт прежнюю подложку. */
export function loadPaintData(pack) {
  if (typeof document === 'undefined') return Promise.resolve(null);
  if (pack._paint) return pack._paint;
  return (pack._paint = (async () => {
    try {
      const P = { layers: new Map(), jobs: new Map() };
      try {
        const r = await ask('fields', { base: String(pack.base), artBase: String(ART) });
        P.remote = true; P.corners = r.corners;
        P.bake = (st) => ask('bake', { state: st, scale: ATLAS });
        // воркер не смог собрать кэш (нет шрифтов в воркере и т. п.) — забираем у него написанные слои и плитки
        P.takeLayers = async () => { const l = await ask('layers', {}); P.grain = l.grain; P.seaTile = l.seaTile; for (const [k, v] of P.layers) P.layers.set(k, { ...v, land: l.land, sea: l.sea }); P.whole = true; };
      } catch (e) {
        const [shade, sdf, mask] = await Promise.all(['hillshade.png', 'coast_sdf.png', 'watermask.png'].map((n) => loadImage(new URL(n, pack.base))));
        const F = P.F = await buildFields({ shade, sdf, mask, W: pack.W, hills: pack.hillsF, trees: pack.treesF }, breath);
        P.w = F.w; P.h = F.h; P.grain = grainTile(null);
        P.corners = [[2, 2], [F.w - 3, 2], [F.w - 3, F.h - 3], [2, F.h - 3]].map(([x, y]) => F.sdf[y * F.w + x] < 128);
      }
      P.landPath = buildLandPath(pack, P.corners);
      return P;
    } catch (e) {
      console.warn('map paint: растры пакета не загрузились, остаётся прежняя подложка', e && e.message);
      return null;
    }
  })());
}

/** Слои сезона { land, sea, thumb }. Держим один сезон: прежний кадр уже в кэше рендерера, память телефона не растёт. */
export function paintSeason(P, season) {
  if (P.layers.has(season)) return Promise.resolve(P.layers.get(season));
  if (P.jobs.has(season)) return P.jobs.get(season);
  const job = (async () => {
    const t0 = performance.now();
    const L = P.remote ? await ask('season', { season, scale: DETAIL, whole: !!P.whole }) : await paintLayers(P.F, season, DETAIL, breath);
    L.ms = performance.now() - t0;
    P.lastSeason = { season, ms: L.ms };
    P.jobs.delete(season);
    for (const [k, old] of P.layers) if (k !== season) { P.layers.delete(k); for (const n of ['land', 'sea', 'landS', 'seaS']) if (old[n] && old[n].close && !P.F) old[n].close(); }
    P.layers.set(season, L);
    return L;
  })();
  P.jobs.set(season, job);
  job.catch(() => P.jobs.delete(season));
  return job;
}
