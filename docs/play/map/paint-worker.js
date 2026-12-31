// Воркер карты: разбирает пакет, пишет подложку сезона и атлас знаков и собирает кэш вида (суша, море, леса, дороги,
// места, подписи, туман) вне главного потока — телефон не замирает, на экран ложатся готовые картинки.
// Протокол: {id, op, ...} → {id, ok, r} | {id, error}. Операции: pack, fields, season, atlas, bake, layers.
import { buildFields, paintLayers, grainTile, buildLandPath } from './paint-core.js';
import { parsePack } from './pack.js';
import { buildAtlas } from './glyphs.js';
import { createMapRenderer, loadMapFonts } from './renderer.js';

// Передышка: пока пишется сезон, пропускаем вперёд просьбы собрать кэш — карта под пальцем не ждёт.
const ch = new MessageChannel(); let wake = null, slice = 0;
ch.port1.onmessage = () => { const w = wake; wake = null; slice = performance.now(); if (w) w(); };
const breath = () => (performance.now() - slice < 30 ? null : new Promise((r) => { wake = r; ch.port2.postMessage(0); }));

const bitmap = async (url) => { const r = await fetch(url); if (!r.ok) throw new Error(url + ' ' + r.status); return createImageBitmap(await r.blob()); };
let packing = null, fields = null, atlas = null, renderer = null, raw = {};
const paint = { layers: new Map(), landPath: null, grain: null, seaTile: null };

// Фактуры кисти приходят через опись картин (art/paint/manifest.json): есть ключ — берём, нет — пишем без них.
async function brushes(artBase) {
  try {
    const r = await fetch(new URL('manifest.json', artBase)); if (!r.ok) return {};
    const list = (await r.json()).items || [];
    const get = async (k) => { const e = list.find((x) => x && x.key === k); if (!e || !e.file) return null; try { return await bitmap(new URL(e.file, artBase)); } catch (x) { return null; } };
    return { brush: await get('tx-brush'), brushSea: await get('tx-sea') };
  } catch (e) { return {}; }
}
const corners = (P) => [[2, 2], [P.w - 3, 2], [P.w - 3, P.h - 3], [2, P.h - 3]].map(([x, y]) => P.sdf[y * P.w + x] < 128);
const small = (c) => createImageBitmap(c, { resizeWidth: 700, resizeHeight: Math.round(700 * c.height / c.width), resizeQuality: 'medium' });

const ops = {
  async pack({ base }) { packing = packing || parsePack(base); return [await packing]; },
  async fields({ base, artBase }) {
    fields = fields || (async () => {
      const [pack, shade, sdf, mask, br] = await Promise.all([packing || (packing = parsePack(base)), ...['hillshade.png', 'coast_sdf.png', 'watermask.png'].map((n) => bitmap(new URL(n, base))), brushes(artBase)]); raw = br;
      const P = await buildFields({ shade, sdf, mask, W: pack.W, hills: pack.hillsF, trees: pack.treesF, ...br }, breath);
      paint.landPath = buildLandPath(pack, corners(P)); paint.grain = grainTile(raw.brush); paint.seaTile = raw.brushSea ? await createImageBitmap(raw.brushSea, { resizeWidth: 768, resizeHeight: 768, resizeQuality: 'high' }) : null;
      return P;
    })();
    return [{ corners: corners(await fields) }];
  },
  // whole — главный поток собирает кэш сам: отдаём ему полные слои
  async season({ season, scale, whole }) {
    const L = await paintLayers(await fields, season, scale, breath);
    const r = { landS: await small(L.land), seaS: await small(L.sea) };
    paint.layers.clear(); paint.layers.set(season, L);
    if (whole) { r.land = await createImageBitmap(L.land); r.sea = await createImageBitmap(L.sea); }
    return [r, Object.values(r)];
  },
  async layers() {
    const L = [...paint.layers.values()][0], r = { land: await createImageBitmap(L.land), sea: await createImageBitmap(L.sea), grain: await createImageBitmap(paint.grain), seaTile: paint.seaTile ? await createImageBitmap(paint.seaTile) : null };
    return [r, Object.values(r).filter(Boolean)];
  },
  async atlas({ scale }) { atlas = atlas || buildAtlas(scale, 2048); const canvas = await createImageBitmap(atlas.canvas); return [{ canvas, frames: atlas.frames, scale: atlas.scale }, [canvas]]; },
  async bake({ state, scale }) {
    if (!renderer) {
      if (typeof FontFace === 'undefined' || !self.fonts) throw new Error('нет шрифтов в воркере');
      await loadMapFonts();
      atlas = atlas || buildAtlas(scale, 2048);
      renderer = renderer || createMapRenderer(new OffscreenCanvas(1, 1), await packing, { paint, atlas, bakeOnly: true, reducedMotion: true });
    }
    const r = renderer.bake(state);
    return [r, Object.values(r)];
  },
};

self.onmessage = async (e) => {
  const { id, op } = e.data;
  try { const [r, tr] = await ops[op](e.data); self.postMessage({ id, ok: true, r }, tr || []); } catch (x) { self.postMessage({ id, error: String((x && x.message) || x) }); }
};
