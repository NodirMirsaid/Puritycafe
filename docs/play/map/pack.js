// Загрузчик пакета карты (docs/prototype-map/data/<pack>/), формат 1 — см. docs/dev/map-baker.md.
// Все координаты пакета — километры кадра: u вправо, v вниз от левого верхнего угла (14 §8, CR-14-MAP-01).
// Плоские массивы координат [u0,v0,u1,v1,…] превращаются в Float32Array, чтобы рендер не плодил объекты.

const F32 = (a) => (a instanceof Float32Array ? a : Float32Array.from(a));

async function json(base, name) {
  const r = await fetch(new URL(name, base));
  if (!r.ok) throw new Error(`map pack: ${name} → HTTP ${r.status}`);
  return r.json();
}

// Картинки — через <img> (onload): createImageBitmap/decode() зависают в безголовом Chrome с виртуальным временем,
// а <img> одинаково работает в браузерах телефонов. В воркере (нет document) — fetch + createImageBitmap.
export async function loadImage(url) {
  if (typeof document === 'undefined') {
    const r = await fetch(url);
    if (!r.ok) throw new Error(`map pack: ${url} → HTTP ${r.status}`);
    return createImageBitmap(await r.blob());
  }
  return new Promise((res, rej) => {
    const im = new Image();
    im.onload = () => res(im);
    im.onerror = () => rej(new Error(`map pack: не загрузилось ${url}`));
    im.src = String(url);
  });
}

function bbox(pts) {
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  for (let i = 0; i < pts.length; i += 2) {
    const x = pts[i], y = pts[i + 1];
    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
  }
  return [x0, y0, x1, y1];
}

function polyline(pts, extra = {}) {
  const p = F32(pts);
  return { ...extra, pts: p, bb: bbox(p) };
}

// Разобрать данные пакета: только числа и строки, без картинок и document — поэтому годится и для воркера (paint-worker.js).
export async function parsePack(base) {
  base = new URL(base, location.href);
  const manifest = await json(base, 'manifest.json');
  const [water, relief, veg, routes, shires, sites, labels, sea, fields] = await Promise.all(
    ['water', 'relief', 'vegetation', 'routes', 'shires', 'sites', 'labels', 'sea', 'fields'].map((n) => json(base, `${n}.json`)),
  );
  const pack = { base: String(base), manifest, W: manifest.frame.width_km, H: manifest.frame.height_km, images: {} };

  pack.coast = water.coast.map((r) => polyline(r));
  pack.waterlines = water.waterlines.map((w) => ({ d: w.d, lines: w.lines.map((l) => polyline(l)) }));
  pack.rivers = water.rivers.map((r) => {
    const o = polyline(r.pts);
    o.a = Float32Array.from(r.a);
    o.amax = o.a[o.a.length - 1];
    return o;
  }).sort((a, b) => a.amax - b.amax);

  pack.hills = relief.hills;
  const tf = veg.tree_fields, rf = veg.reed_fields;
  pack.trees = veg.trees.map((t) => Object.fromEntries(tf.map((k, i) => [k, t[i]])));
  pack.reeds = veg.reeds.map((t) => Object.fromEntries(rf.map((k, i) => [k, t[i]])));
  pack.areas = veg.areas;

  pack.routes = routes.routes.map((r) => polyline(r.pts, { ...r, pts: undefined }));
  pack.counties = shires.counties.map((c, i) => ({
    ...c, index: i + 1, polys: c.polys.map((rings) => rings.map(F32)),
  }));
  pack.edges = shires.edges.map((e) => polyline(e.pts, { ...e, pts: undefined }));
  pack.realms = shires.realms.map((r) => ({ id: r.id, polys: r.polys.map((rings) => rings.map(F32)) }));
  pack.sites = sites.sites;
  pack.eco = sites.eco || [];
  pack.labels = labels.labels.map((l) => (l.path ? { ...l, path: F32(l.path) } : l));
  const wf = sea.wave_fields;
  pack.waves = sea.waves.map((t) => Object.fromEntries(wf.map((k, i) => [k, t[i]])));
  pack.ships = sea.ships;
  // [ИГРА] полосы пашни и хутора: видимы, если уровень места ≥ lvl участка (рост Обжитости дорисовывает поля)
  const ff = fields.field_fields, hf = fields.hamlet_fields;
  pack.fields = fields.fields.map((t) => Object.fromEntries(ff.map((k, i) => [k, t[i]])));
  pack.hamlets = fields.hamlets.map((t) => Object.fromEntries(hf.map((k, i) => [k, t[i]])));

  // то, что нужно живописцу подложки: холмы [u,v,h,s] и деревья [u,v]
  pack.hillsF = new Float32Array(pack.hills.length * 4);
  pack.hills.forEach((h, i) => { pack.hillsF[i * 4] = h.u; pack.hillsF[i * 4 + 1] = h.v; pack.hillsF[i * 4 + 2] = h.h || 0; pack.hillsF[i * 4 + 3] = h.s || 0.5; });
  pack.treesF = new Float32Array(pack.trees.length * 2);
  pack.trees.forEach((t, i) => { pack.treesF[i * 2] = t.u; pack.treesF[i * 2 + 1] = t.v; });
  // рисуем только горы — мелкие холмы показывает сама живопись; лишние знаки по проводам не гоняем
  return pack;
}

// Довесить картинки к разобранному пакету. opts.low — нужна ли прежняя акварель (запасная подложка).
export async function finishPack(pack, base, opts = {}) {
  pack.base = new URL(base, location.href); pack.images = pack.images || {};
  await Promise.all([
    opts.low ? loadImage(new URL('base_summer_low.webp', pack.base)).then((i) => { pack.images.low = i; }) : null,
    opts.hitTest !== false ? loadIdMap(new URL('counties_id.png', pack.base)).then((m) => { pack.idmap = m; }) : null,
  ]);
  return pack;
}

// Загрузить пакет целиком. base — URL каталога пакета (со слешем на конце). opts.seasons — какие подложки грузить сразу.
export async function loadPack(base, opts = {}) {
  const pack = await finishPack(await parsePack(base), base, { low: true, hitTest: opts.hitTest });
  await Promise.all((opts.seasons || ['summer']).map((s) => ensureSeason(pack, s)));
  return pack;
}

export async function ensureSeason(pack, season) {
  const key = `base_${season}`;
  if (!pack.images[key]) pack.images[key] = loadImage(new URL(`${key}.webp`, pack.base));
  pack.images[key] = await pack.images[key];
  return pack.images[key];
}

async function loadIdMap(url) {
  const img = await loadImage(url);
  const c = typeof OffscreenCanvas !== 'undefined' ? new OffscreenCanvas(img.width, img.height) : Object.assign(document.createElement('canvas'), { width: img.width, height: img.height });
  const ctx = c.getContext('2d', { willReadFrequently: true });
  ctx.drawImage(img, 0, 0);
  const d = ctx.getImageData(0, 0, img.width, img.height).data;
  const ids = new Uint8Array(img.width * img.height);
  for (let i = 0; i < ids.length; i++) ids[i] = d[i * 4];
  return { w: img.width, h: img.height, ids };
}
