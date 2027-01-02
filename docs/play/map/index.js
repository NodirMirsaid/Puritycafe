// Точка входа модуля карты «древняя, но живая» для docs/play (и любой страницы без сборки).
//
//   import { mountMap } from './map/index.js';
//   const map = await mountMap(document.querySelector('canvas'), { season: 'winter' });
//   map.setRealmOwners({ 'cty.reading': 'kgd.wessex', … });   // владельцы графств из MK.Sim
//   map.setArmies([{ id, u, v, trail, color, label }]);          // u, v — из map.anchorOf('plc.*' | 'cty.*')
//   map.setSiteState('plc.wantage', { level: 3 }, { inkIn: true }); // развитие места «вписывается» пером
//
// Подробности интеграции — docs/dev/map-baker.md, раздел «Интеграция в docs/play».

import { loadPack, ensureSeason, loadImage } from './pack.js';
import { loadPaintData, paintSeason, openPack, openAtlas, warmUp } from './paint.js';
import { createMapRenderer, attachInput, loadMapFonts, REALM_COLORS } from './renderer.js';

// Разогрев, пока игрок смотрит заставку: пакет, поля и первый сезон пишутся в воркере заранее.
export const warmMap = (season = 'winter', pack = DEFAULT_PACK) => { loadMapFonts(); return warmUp(pack, season); };

export { loadPack, createMapRenderer, attachInput, loadMapFonts, REALM_COLORS };

const DEFAULT_PACK = new URL('../../prototype-map/data/wessex/', import.meta.url);

// Загрузить пакет, шрифты и создать рендерер с жестами (pan/zoom мышью, колесом и пальцами).
// opts: pack (URL каталога пакета), season, reducedMotion, strictHistory, frame (рамка), onTap(hit), drag (см. attachInput), fit (вписать весь лист).
export async function mountMap(canvas, opts = {}) {
  const season = opts.season || 'summer';
  // «Живой мир»: подложку пишет paint.js из растров пакета (opts.paint === false — прежняя акварель base_<сезон>.webp)
  const painted = opts.paint !== false;
  const url = opts.pack || DEFAULT_PACK;
  const [pack, atlas] = await Promise.all([
    painted ? openPack(url) : loadPack(url, { seasons: [season] }),
    painted ? openAtlas(opts.atlasScale || 3) : null,
    loadMapFonts(),
  ]);
  let paint = null;
  if (painted) {
    paint = await loadPaintData(pack);
    if (paint) await paintSeason(paint, season);
    else { pack.images.low = await loadImage(new URL('base_summer_low.webp', pack.base)); await ensureSeason(pack, season); }
  }
  const map = createMapRenderer(canvas, pack, { ...opts, paint, atlas });
  attachInput(canvas, map, { onTap: opts.onTap, drag: opts.drag });
  if (opts.view) map.setView(opts.view); else map.fitAll(0.07);
  await map.ready();
  return map;
}

// Месяц игры (1–12) → сезон пакета (manifest.season_months).
export function seasonOfMonth(pack, month) {
  for (const [s, ms] of Object.entries(pack.manifest.season_months)) if (ms.includes(month)) return s;
  return 'summer';
}
