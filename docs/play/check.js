#!/usr/bin/env node
// Проверка играбельного прототипа в headless Chromium (390×844, касания).
// Сценарий: старт → притязание на Гвент → скорость 5 → объявить войну → созвать знамёна → поход/осада → ≥ 3 года игры →
// открыть каждый лист → сохранить/загрузить (хеш) → 50 и 100 лет в браузере. Требования: ноль ошибок консоли, дата > 870.
//
//   node docs/play/check.js [--years 100] [--to 1453] [--shots docs/dev/screens/play-web]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright (require('playwright')).
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const ROOT = __dirname;
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = path.resolve(arg('shots', path.join(ROOT, '..', 'dev', 'screens', 'play-web')));
const LONG_YEARS = Number(arg('years', '100'));
const TO_YEAR = Number(arg('to', '0'));
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.dat': 'application/octet-stream', '.blat': 'application/octet-stream', '.png': 'image/png', '.txt': 'text/plain' };

function serve() {
  const srv = http.createServer((req, res) => {
    let p = decodeURIComponent(new URL(req.url, 'http://x').pathname);
    if (p.endsWith('/')) p += 'index.html';
    const file = path.join(ROOT, p);
    if (!file.startsWith(ROOT) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end('not found'); return; }
    res.writeHead(200, { 'Content-Type': MIME[path.extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-store' });
    fs.createReadStream(file).pipe(res);
  });
  return new Promise((resolve) => srv.listen(0, '127.0.0.1', () => resolve(srv)));
}

const log = (...a) => console.log('[check]', ...a);
const results = { steps: [], windows: {}, errors: [], shots: [] };

(async () => {
  if (!fs.existsSync(path.join(ROOT, '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/index.html';
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const watch = (p, tag) => {
    p.on('console', (m) => { if (m.type() === 'error') results.errors.push(tag + ' console: ' + m.text()); });
    p.on('pageerror', (e) => results.errors.push(tag + ' pageerror: ' + (e.stack || e.message)));
    p.on('requestfailed', (r) => results.errors.push(tag + ' requestfailed: ' + r.url()));
  };
  watch(page, 'ui');
  let n = 0;
  const shot = async (name) => { const f = path.join(SHOTS, String(++n).padStart(2, '0') + '-' + name + '.png'); await page.screenshot({ path: f, scale: 'css' }); results.shots.push(path.basename(f)); };
  const st = () => page.evaluate(() => ({ date: MK.st.date, dateText: MK.st.dateText, paused: MK.st.paused, running: MK.running, win: MK.winOpen, gameOver: MK.st.gameOver, hud: MK.st.hud }));
  const step = (s) => { results.steps.push(s); log(s); };

  // Закрыть окна автопауз, запомнив по одному снимку каждого вида.
  async function settle() {
    for (let k = 0; k < 20; k++) {
      const kind = await page.evaluate(() => (MK.winOpen ? document.querySelector('#window').dataset.kind : null));
      if (!kind) return;
      results.windows[kind] = (results.windows[kind] || 0) + 1;
      if (results.windows[kind] === 1) await shot('window-' + kind);
      const pick = await page.evaluate(() => {
        const w = document.querySelector('#window');
        const order = ['[data-act=raise-close]', '[data-act=siege-choice][data-choice=Wait]:not([disabled])', '[data-act=win-close]', '[data-act=win-open]', '[data-act=win-show]', 'button:not([disabled])'];
        for (const s of order) { const b = w.querySelector(s); if (b) return s; }
        return null;
      });
      if (!pick) throw new Error('окно без кнопок: ' + kind);
      await page.click('#window ' + pick);
      await page.waitForTimeout(80);
      if (await page.evaluate(() => !!MK.sheet && !MK.winOpen)) await page.click('[data-act=close-sheet]');
    }
  }

  // Играть на текущей скорости, пока не выполнится условие (с автопаузами).
  async function playUntil(cond, maxMs, label) {
    const t0 = Date.now();
    for (;;) {
      await settle();
      const s = await st();
      if (s.gameOver) throw new Error('конец рода во время проверки');
      if (await page.evaluate(cond)) { if (s.running) await page.click('#btn-play'); await page.waitForTimeout(100); return s; }
      if (Date.now() - t0 > maxMs) throw new Error('не дождались: ' + label + ' (дата ' + s.date + ')');
      if (!s.running && !s.win) await page.click('#btn-play');
      await page.waitForTimeout(250);
    }
  }

  async function tapCounty(id) {
    await page.evaluate((cid) => { MK.map.centerOn(cid); MK.map.draw(); }, id);
    const [x, y] = await page.evaluate((cid) => { const r = MK.map.cv.getBoundingClientRect(); const p = MK.map.screenOf(cid); return [r.left + p[0], r.top + p[1]]; }, id);
    await page.touchscreen.tap(x, y);
    await page.waitForTimeout(250);
  }

  async function openBelt(sheet) {
    if (await page.evaluate(() => !!MK.sheet)) await page.click('[data-act=close-sheet]');
    await page.click(`.belt [data-sheet=${sheet}]`);
    await page.waitForSelector('#sheet:not([hidden])');
    await page.waitForTimeout(150);
  }

  try {
    await page.goto(url);
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 90000 });
    await page.evaluate(() => { window.__mkAutoConfirm = true; localStorage.clear(); });
    await shot('start');
    await page.click('#btn-start');
    await page.waitForSelector('#game:not([hidden])', { timeout: 90000 });
    await page.waitForTimeout(500);
    step('старт: ' + (await st()).dateText);
    await settle();
    await shot('map-867');

    // Как напасть? — в 867 законного повода нет, готовим притязание на Гвент.
    await tapCounty('cty.gwent');
    await page.waitForSelector('#sheet[data-kind=county]');
    await shot('county-gwent');
    await page.click('#sheet [data-act=claim]');
    step('притязание на Гвент начато');
    await page.click('[data-act=close-sheet]');

    // Скорость 5, ждём готовности притязания (27 мес.).
    await page.keyboard.press('Digit5');
    await page.click('#btn-play');
    await page.waitForTimeout(1500);
    await shot('running-speed5');
    await playUntil(async () => {
      const q = await MK.host.query('county', { id: 'cty.gwent' });
      return (q.declare || []).some((d) => d.ok && d.cb === 'Claim');
    }, 240000, 'притязание');
    step('притязание готово: ' + (await st()).dateText);

    // Объявить войну по притязанию.
    await tapCounty('cty.gwent');
    await page.waitForSelector('#sheet[data-kind=county] [data-act=declare][data-cb=Claim]');
    await shot('county-declare');
    await page.click('#sheet [data-act=declare][data-cb=Claim]');
    await playUntil(() => MK.st.hud.atWar, 30000, 'война');
    step('война объявлена: ' + (await st()).dateText);

    // Созвать знамёна (Войско).
    await openBelt('armies');
    if (await page.$('#sheet [data-act=raise]:not([disabled])')) { await page.click('#sheet [data-act=raise]'); step('знамёна созваны'); }
    await page.waitForTimeout(200);
    await shot('sheet-armies');
    await page.click('[data-act=close-sheet]');
    await playUntil(() => MK.st.map.armies.some((a) => a.rel === 'mine' && a.state !== 'Mustering'), 60000, 'сбор войска');
    step('войско собрано: ' + (await st()).dateText);

    // Тап по знамени → лист войска → «Осадить» → тап по Гвенту → подтвердить.
    const banner = await page.evaluate(() => {
      const mine = MK.st.map.armies.filter((a) => a.rel === 'mine' && a.state !== 'Mustering').sort((a, b) => b.men - a.men)[0];
      MK.map.centerOn(mine.loc); MK.map.draw();
      const b = MK.map.banners.find((x) => x.army === mine.id); const r = MK.map.cv.getBoundingClientRect();
      return { id: mine.id, x: r.left + b.x, y: r.top + b.y - 4 };
    });
    await page.touchscreen.tap(banner.x, banner.y);
    await page.waitForSelector('#sheet[data-kind=army]');
    await page.waitForTimeout(200);
    await shot('sheet-army');
    await page.click('#sheet [data-act=order][data-kind=Siege]');
    await tapCounty('cty.gwent');
    await page.waitForSelector('#order-confirm:not([disabled])', { timeout: 10000 });
    await page.waitForTimeout(200);
    await shot('order-preview');
    await page.click('#order-confirm');
    step('приказ: осада Гвента');

    // Играем дальше на скорости 5 до середины 870 года (≥ 3 лет от старта).
    await page.waitForTimeout(300);
    await page.click('#btn-play');
    await page.waitForTimeout(2500);
    await shot('march');
    await settle();
    if (await page.$('#alerts [data-sheet=war]')) {
      if (await page.evaluate(() => MK.running)) await page.click('#btn-play');
      await page.click('#alerts [data-sheet=war]');
      await page.waitForSelector('#sheet[data-kind=war]');
      await page.waitForTimeout(200);
      await shot('sheet-war-869');
      await page.click('[data-act=close-sheet]');
    }
    await playUntil(() => MK.st.date >= '0870-07-01', 300000, '870 год');
    step('дата: ' + (await st()).dateText);
    await shot('map-870');

    // Каждый лист.
    await tapCounty('cty.winchester');
    await page.waitForSelector('#sheet[data-kind=county]');
    await shot('sheet-county');
    await page.click('[data-act=close-sheet]');
    const ids = await page.evaluate(() => ({ army: (MK.st.map.armies.find((a) => a.rel === 'mine') || MK.st.map.armies[0] || {}).id, war: (MK.st.map.wars.find((w) => w.mine) || MK.st.map.wars[0] || {}).id }));
    if (ids.army) { await page.evaluate((id) => MK.map.h.onTap({ army: id }), ids.army); await page.waitForSelector('#sheet[data-kind=army]'); await page.waitForTimeout(150); await shot('sheet-army-870'); }
    if (ids.war) {
      // Лист войны — через ленту тревог, если там есть война, иначе через лист «Войско».
      if (await page.evaluate(() => !!MK.sheet)) await page.click('[data-act=close-sheet]');
      const chip = await page.$('#alerts [data-sheet=war]');
      if (chip) await chip.click(); else { await openBelt('armies'); await page.click('#sheet [data-sheet=war]'); }
      await page.waitForSelector('#sheet[data-kind=war]');
      await page.waitForTimeout(200);
      await shot('sheet-war');
    }
    for (const s of ['realm', 'armies', 'court', 'chronicle', 'settings']) { await openBelt(s); await shot('sheet-' + s); }
    // Сохранить из настроек и проверить загрузку по журналу (хеш).
    await page.click('#sheet [data-act=save]');
    await page.waitForFunction(() => { const v = localStorage.getItem('mk.play.save.v1'); return v && JSON.parse(v).date === MK.st.date; }, null, { timeout: 10000 });
    const saveCheck = await page.evaluate(async () => {
      const save = localStorage.getItem('mk.play.save.v1');
      const before = JSON.parse(save).hash;
      const r = await MK.host.load('bi-867', save);
      return { before, after: r.state.hash, matches: r.hashMatches, date: r.state.date };
    });
    step('сохранение/загрузка: ' + JSON.stringify(saveCheck));
    if (!saveCheck.matches || saveCheck.before !== saveCheck.after) throw new Error('хеш после загрузки не совпал');
    results.ui = await st();
    results.perf = await page.evaluate(() => MK.stats);

    // «До развилки»: крутим время до первой смерти в роду (S16), не дольше 60 лет.
    if (await page.evaluate(() => !!MK.sheet)) await page.click('[data-act=close-sheet]');
    let forks = 0;
    while (!results.windows.death && forks < 60) {
      await page.click('#btn-fork');
      forks++;
      await page.waitForFunction(() => !MK.fork, null, { timeout: 60000 });
      await settle();
      const s = await st();
      if (s.gameOver || s.date > '0927-01-01') break;
    }
    results.fork = { clicks: forks, date: (await st()).date, death: !!results.windows.death };
    step('до развилки: ' + JSON.stringify(results.fork));
    await shot('after-forks');

    // Долгая игра в браузере: 50 и 100 лет (и при желании — до 1453).
    const page2 = await ctx.newPage();
    watch(page2, 'long');
    await page2.goto(url);
    await page2.waitForSelector('#btn-start:not([disabled])', { timeout: 90000 });
    const target = TO_YEAR > 0 ? TO_YEAR : 867 + LONG_YEARS;
    results.long = await page2.evaluate(async (endYear) => {
      const r0 = await MK.host.init({ pack: 'bi-867', seed: 867, mode: 'chronicle', difficulty: 'chronicler' });
      const t0 = performance.now();
      const marks = [];
      let s = r0.state; let pauses = 0; let calls = 0;
      const pad = (y) => String(y).padStart(4, '0');
      const want = [917, 967, 1066, 1200, 1453].filter((y) => y <= endYear);
      while (s.date < pad(endYear) + '-01-01' && !s.gameOver) {
        s = await MK.host.advance(365); calls++;
        if (s.paused) pauses++;
        while (want.length && s.date >= pad(want[0]) + '-01-01') {
          const y = want.shift();
          const [chr, ch, cty] = await Promise.all([MK.host.query('character', {}), MK.host.query('chronicle', {}), MK.host.query('county', { id: 'cty.winchester' })]);
          marks.push({ year: y, date: s.date, hash: s.hash, ruler: chr.name, age: chr.age, title: s.hud.title, gold: s.hud.gold, counties: s.map.counties.filter((c) => c.mine).length, armies: s.map.armies.length, wars: s.map.wars.length, chronicle: (ch.entries || []).length, winchester: cty.holderName, sec: Math.round((performance.now() - t0) / 100) / 10 });
        }
      }
      const save = await MK.host.save();
      const back = await MK.host.load('bi-867', save);
      return { end: s.date, gameOver: s.gameOver, calls, pauses, marks, sec: Math.round((performance.now() - t0) / 100) / 10, saveBytes: save.length, reloadHashMatches: back.hashMatches };
    }, target);
    step('долгая игра: ' + JSON.stringify(results.long));
    if (!results.long.reloadHashMatches) throw new Error('долгая игра: хеш после загрузки не совпал');
    if (!results.long.gameOver && results.long.end < String(target).padStart(4, '0')) throw new Error('долгая игра не дошла до ' + target);
  } catch (e) {
    results.fatal = String(e && e.stack || e);
    try { await shot('failure'); } catch (err) { /* ignore */ }
  }

  await browser.close();
  srv.close();
  const finalDate = results.ui ? results.ui.date : '';
  const ok = !results.fatal && results.errors.length === 0 && finalDate > '0870-01-01';
  console.log(JSON.stringify({ ok, finalDate, errors: results.errors, fatal: results.fatal, windows: results.windows, steps: results.steps, perf: results.perf, long: results.long, shots: results.shots }, null, 2));
  process.exit(ok ? 0 : 1);
})();
