// play/fix (AC-P-26): кеш Service Worker — повторный заход не ходит в сеть за рантаймом, данными и картой.
// Версия кеша = хеш сборки (sw.js?v=…, его пишет tools/mk-web/build.sh в data/version.json): новая сборка — новый кеш,
// старый удаляется при активации; внутри одной версии файлы согласованы (нет «mono runtime … out of sync»).
const V = new URL(self.location).searchParams.get('v') || 'dev';
const CACHE = 'mk-play-' + V;

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (e) => {
  e.waitUntil((async () => {
    for (const k of await caches.keys()) if (k.startsWith('mk-play-') && k !== CACHE) await caches.delete(k);
    await self.clients.claim();
  })());
});

self.addEventListener('fetch', (e) => {
  const req = e.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  if (url.origin !== self.location.origin) return;
  // записи музыки (audio/) — мимо кеша SW: их не берут заранее, браузер просит куски (Range), а Safari играет медиа
  // из SW только с ответом 206; пусть их ведут сеть и обычный кеш браузера, первый заход остаётся быстрым
  if (url.pathname.includes('/audio/')) return;
  // страница и номер сборки — всегда из сети (с откатом на кеш без сети)
  const fresh = url.pathname.endsWith('/version.json') || url.pathname.endsWith('/index.html') || url.pathname.endsWith('/play/') || url.pathname.endsWith('/sw.js');
  e.respondWith((async () => {
    const cache = await caches.open(CACHE);
    if (fresh) {
      try { const r = await fetch(req); if (r.ok) cache.put(req, r.clone()); return r; } catch (err) { const c = await cache.match(req); if (c) return c; throw err; }
    }
    const hit = await cache.match(req, { ignoreSearch: false });
    if (hit) return hit;
    const r = await fetch(req.url, { credentials: 'same-origin', cache: 'no-cache' }); // новый кеш не набирается из старого кеша браузера
    if (r.ok && r.status === 200) cache.put(req, r.clone());
    return r;
  })());
});
