#!/usr/bin/env node
// Проверка ролевого слоя (поток rp/ui) в headless Chromium на фикстурах: 390×844, DPR 2, касания.
// Обходит все экраны 18 §15 — «Ваш правитель», Зарок, лист правителя и других лиц, разбор расположения, действия и
// подтверждение, Весть до и после выбора, паутину, замыслы, Летопись (три вкладки), смену роли «Теперь вы — Альфред»
// и Зарок наследника — и снимает каждый в docs/dev/screens/rp-ui/. Ноль ошибок консоли, иначе код выхода 1.
//
//   node docs/play/js/rp/check-rp.js [--shots docs/dev/screens/rp-ui] [--serve]
//
// Сервер отдаёт docs/play, а /ds/* — прямо из docs/design-system (сборка tools/mk-web/build.sh не нужна).
// --serve — только поднять сервер на :8790 для ручного просмотра rp.html.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');

const PLAY = path.resolve(__dirname, '..', '..');
const DS = path.resolve(PLAY, '..', 'design-system');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = path.resolve(arg('shots', path.join(PLAY, '..', 'dev', 'screens', 'rp-ui')));
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.woff2': 'font/woff2', '.woff': 'font/woff', '.ttf': 'font/ttf', '.svg': 'image/svg+xml', '.png': 'image/png' };

function serve(port = 0) {
  const srv = http.createServer((req, res) => {
    let p = decodeURIComponent(new URL(req.url, 'http://x').pathname);
    if (p.endsWith('/')) p += 'rp.html';
    let base = PLAY;
    if (p.startsWith('/ds/')) { base = DS; p = p.slice(3); }
    const file = path.join(base, p);
    if (!file.startsWith(base) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end('not found'); return; }
    res.writeHead(200, { 'Content-Type': MIME[path.extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-store' });
    fs.createReadStream(file).pipe(res);
  });
  return new Promise((resolve) => srv.listen(port, '127.0.0.1', () => resolve(srv)));
}

const log = (...a) => console.log('[check-rp]', ...a);

(async () => {
  if (process.argv.includes('--serve')) { const s = await serve(8790); log('http://127.0.0.1:' + s.address().port + '/rp.html'); return; }
  const { chromium } = require('playwright');
  fs.mkdirSync(SHOTS, { recursive: true });
  for (const f of fs.readdirSync(SHOTS)) if (f.endsWith('.png')) fs.unlinkSync(path.join(SHOTS, f));
  const srv = await serve();
  const base = 'http://127.0.0.1:' + srv.address().port + '/';
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const errors = [], shots = [], steps = [];
  page.on('console', (m) => { if (m.type() === 'error') errors.push('console: ' + m.text()); });
  page.on('pageerror', (e) => errors.push('pageerror: ' + (e.stack || e.message)));
  page.on('requestfailed', (r) => errors.push('requestfailed: ' + r.url()));
  page.on('response', (r) => { if (r.status() >= 400) errors.push('http ' + r.status() + ': ' + r.url()); });

  let n = 0;
  // Буквицы золотятся ~1,2 с (--duration-gilding): окна с буквицей ждём дольше.
  const settle = () => page.evaluate(() => !!document.querySelector('.rp-layer:not(.is-closing) .mk-illum[data-animate]:not([data-animate="off"]), .rp-layer:not(.is-closing) .mk-illum:not([data-animate])'))
    .then((illum) => page.waitForTimeout(illum ? 1700 : 500));
  const shot = async (name) => {
    await settle();
    await page.evaluate(() => document.fonts.ready);
    const f = path.join(SHOTS, String(++n).padStart(2, '0') + '-' + name + '.png');
    await page.screenshot({ path: f });
    shots.push(path.basename(f));
    log('shot', path.basename(f));
  };
  const step = (s) => { steps.push(s); log(s); };
  const top = (sel) => page.locator('.rp-layer:not(.is-closing)').last().locator(sel).first();
  const scroll = async (sel, to) => {
    await page.evaluate(([s, t]) => {
      const layers = document.querySelectorAll('.rp-layer:not(.is-closing)'); const L = layers[layers.length - 1];
      const el = L.querySelector(s) || L; el.scrollTop = t === 'end' ? el.scrollHeight : t;
    }, [sel, to]);
  };
  const expect = async (sel) => { await page.waitForSelector(sel, { timeout: 8000 }); };
  const rp = (js) => page.evaluate(js);
  const closeAll = () => rp(() => window.RP.closeAll());

  try {
    // ── Первая минута: «Ваш правитель» → Зарок ──
    await page.goto(base + 'rp.html');
    await page.waitForFunction(() => document.documentElement.dataset.ready === '1');
    await expect('[data-screen="S23-start"] .rp-tcard');
    step('S23-start: «Ваш правитель»');
    await shot('ruler-intro');
    await scroll('.rp-intro__scroll', 'end');
    await shot('ruler-intro-traits');
    await top('.rp-tcard').tap();
    await expect('.rp-pop .rp-tip__basis');
    await shot('trait-tip');
    await rp(() => window.RP.closeTop());
    await top('.rp-intro__foot .mk-btn').tap();
    await expect('[data-screen="S23"] .rp-vow');
    step('S23: Зарок');
    await shot('vow-offer');
    await top('.rp-vow.is-chronicle').tap();
    await scroll('.rp-vows', 'end');
    await shot('vow-chosen');
    await top('.rp-vowpage__foot .mk-btn--primary').tap();
    await page.waitForFunction(() => window.RP.layers() === 0);

    // ── HUD: медальон правителя и Круг короля ──
    step('HUD: портрет-кнопка, Круг короля');
    await shot('hud');

    // ── S9R: лист правителя ──
    await page.locator('#hud-me').tap();
    await expect('[data-screen="S9R"] .rp-vowcard');
    step('S9R: лист правителя');
    await shot('sheet-ruler');
    await scroll('.rp-page__body', 520);
    await shot('sheet-ruler-mid');
    await scroll('.rp-page__body', 'end');
    await shot('sheet-ruler-end');
    await scroll('.rp-page__body', 0);
    await top('.rp-trait').tap();
    await expect('.rp-pop .rp-tip__voice');
    await shot('sheet-trait-tip');
    await rp(() => window.RP.closeTop());
    await top('.rp-vowcard').tap();
    await expect('[data-screen="S23-view"]');
    await shot('vow-view');
    await closeAll();

    // ── Вульфхер: другой человек, неприязнь, Зарубки, повод ──
    await rp(() => window.RP.openCharacter('8589934651'));
    await expect('[data-screen="S9R"] .rp-hero__op');
    step('S9R: Вульфхер (неприязнь, Зарубки)');
    await shot('sheet-wulfhere');
    await top('.rp-hero__op .rp-op').tap();
    await expect('.rp-pop .rp-why__list');
    step('S25: разбор расположения');
    await shot('opinion-breakdown');
    await rp(() => window.RP.closeTop());
    await scroll('.rp-page__body', 'end');
    await shot('sheet-wulfhere-end');

    // ── S19: действия → S4 подтверждение ──
    await top('.rp-bar__main').tap();
    await expect('[data-screen="S19"] .rp-act');
    step('S19: действия');
    await shot('actions');
    await page.locator('[data-screen="S19"] .mk-tab').nth(2).tap().catch(() => {});
    await shot('actions-tab');
    await page.locator('[data-screen="S19"] .mk-tab').first().tap();
    await page.locator('[data-screen="S19"] .rp-act:not(.is-off)').first().tap();
    await expect('[data-screen="S4-rp"] .rp-conf__verdict');
    step('S4: подтверждение с прогнозом');
    await shot('confirm');
    await rp(() => window.RP.closeTop());
    await rp(() => window.RP.closeTop());
    await closeAll();

    // ── Порождённый игрой: Осрик; Альфред ──
    await rp(() => window.RP.openCharacter('8589935201'));
    await expect('[data-screen="S9R"] .rp-note--gen');
    step('S9R: Осрик (человек этой партии)');
    await shot('sheet-osric');
    await closeAll();
    await rp(() => window.RP.openCharacter('8589934594'));
    await expect('[data-screen="S9R"]');
    await shot('sheet-alfred');
    await rp(() => window.RP.openActions('8589934594', { focus: 'trait.bold' }));
    await expect('[data-screen="S4-rp"]');
    await shot('confirm-alfred-hunt');
    await closeAll();

    // ── S13R: Весть «Secundarius» на Думе ──
    await rp(() => window.RP.openEvent(3));
    await expect('[data-screen="S13R"] .rp-opt');
    step('S13R: Весть до выбора');
    await shot('event-witan');
    await page.evaluate(() => { const e = document.querySelector('.rp-event'); e.scrollTop = e.querySelector('.rp-opts').offsetTop - 120; });
    await shot('event-witan-options');
    await page.locator('.rp-opt').first().tap();
    await expect('.rp-after .rp-after__mem');
    step('S13R: после выбора — кто запомнит');
    await page.evaluate(() => { const e = document.querySelector('.rp-event'); e.scrollTop = e.querySelector('.rp-after').offsetTop - 200; });
    await shot('event-witan-after');
    await page.evaluate(() => { const e = document.querySelector('.rp-event'); e.scrollTop = e.scrollHeight; });
    await shot('event-witan-annals');
    await top('.rp-after .mk-btn--primary').tap();
    await rp(() => window.RP.openEvent(5));
    await expect('[data-screen="S13R"] .rp-opt');
    step('S13R: пир (обезличенная ситуация [ИГРА])');
    await shot('event-feast');
    await page.evaluate(() => { const e = document.querySelector('.rp-event'); e.scrollTop = e.querySelector('.rp-opts').offsetTop - 60; });
    await shot('event-feast-options');
    await closeAll();

    // ── S20 паутина, S21 замыслы ──
    await rp(() => window.RP.openWeb(''));
    await expect('[data-screen="S20"] .rp-web__node');
    step('S20: паутина двора');
    await shot('web');
    await scroll('.rp-page__body', 'end');
    await shot('web-list');
    await closeAll();
    await rp(() => window.RP.openSchemes());
    await expect('[data-screen="S21"] .rp-scheme');
    step('S21: замыслы и тайны');
    await shot('schemes');
    await scroll('.rp-page__body', 560);
    await shot('schemes-against');
    await scroll('.rp-page__body', 'end');
    await shot('schemes-secrets');
    await closeAll();

    // ── S24 Летопись рода ──
    await rp(() => window.RP.openAnnals());
    await expect('[data-screen="S24"] .rp-year');
    step('S24: Летопись — анналы');
    await shot('annals');
    await page.locator('.rp-book__tabs .mk-tab').nth(1).tap();
    await expect('.rp-rulerpage');
    step('S24: страница правителя');
    await shot('annals-ruler');
    await page.evaluate(() => { const b = document.querySelector('.rp-book__body'); b.scrollTop = b.scrollHeight; });
    await shot('annals-ruler-end');
    await page.locator('.rp-book__tabs .mk-tab').nth(2).tap();
    await shot('annals-deeds');
    await closeAll();

    // ── S22 смена роли → S23 Зарок наследника ──
    await page.locator('[data-go="succeed"]').tap();
    await expect('[data-screen="S22"] .rp-tcard');
    step('S22: «Теперь вы — Альфред»');
    await shot('who-now');
    await scroll('.rp-intro__scroll', 640);
    await shot('who-now-mid');
    await scroll('.rp-intro__scroll', 'end');
    await shot('who-now-court');
    await top('.rp-intro__foot .mk-btn').tap();
    await expect('[data-screen="S23"] .rp-vow');
    step('S23: Зарок нового правителя');
    await shot('vow-alfred');
    await top('.rp-vow').tap();
    await top('.rp-vowpage__foot .mk-btn--primary').tap();
    await page.waitForFunction(() => window.RP.layers() === 0);
    await rp(() => window.RP.openCharacter(''));
    await expect('[data-screen="S9R"] .rp-vowcard');
    await shot('sheet-alfred-ruler');
    await closeAll();
    await rp(() => window.RP.openAnnals({ tab: 'deeds' }));
    await expect('.rp-deedsec');
    step('S24: памятные дела двух правлений');
    await shot('annals-deeds-871');
    await closeAll();
    await shot('hud-alfred');
  } catch (e) {
    errors.push('step failed: ' + (e.stack || e.message));
    await page.screenshot({ path: path.join(SHOTS, 'zz-failure.png') }).catch(() => {});
  }

  // ── Встраивание в игру: index.html?rp=fixture (нужен собранный WASM: tools/mk-web/build.sh) ──
  if (fs.existsSync(path.join(PLAY, '_framework', 'dotnet.js'))) {
    try {
      await page.goto(base + 'index.html?rp=fixture');
      await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
      await page.tap('#btn-start');
      await page.waitForSelector('#window:not([hidden]) [data-act="rp-intro"]', { timeout: 60000 });
      await page.tap('#window [data-act="rp-intro"]');
      await expect('[data-screen="S23-start"]');
      step('игра: «Начать правление» → «Ваш правитель»');
      await shot('game-intro');
      await page.evaluate(() => window.MK.rp.closeAll());
      await page.waitForSelector('#hud-me:not([hidden]) .rp-portrait');
      await shot('game-hud');
      await page.tap('#hud-me');
      await expect('[data-screen="S9R"]');
      await shot('game-sheet');
      await page.evaluate(() => window.MK.rp.closeAll());
    } catch (e) {
      errors.push('game step failed: ' + (e.stack || e.message));
    }
  } else {
    step('игра: пропущено — docs/play/_framework не собран (tools/mk-web/build.sh)');
  }
  await browser.close();
  srv.close();
  fs.writeFileSync(path.join(SHOTS, 'check-rp.json'), JSON.stringify({ steps, shots, errors }, null, 2) + '\n');
  log(`${shots.length} снимков, ${errors.length} ошибок`);
  for (const e of errors) console.error('  ', e);
  process.exit(errors.length ? 1 : 0);
})();
