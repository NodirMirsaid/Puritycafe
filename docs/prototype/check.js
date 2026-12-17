// Проверка прототипа в Chromium (Playwright): ошибки консоли, внешние запросы, достижимость экранов, переполнение
// по ширине 390 px, текст мельче 11 px (дизайн-система: вторичный текст ≥ 11 px), рамка телефона целиком в окне 1280×800.
// Запуск: из корня репозитория `python3 -m http.server 8767 -d docs` и затем `node docs/prototype/check.js [http://127.0.0.1:8767/prototype/]`.
// Скриншоты (deviceScaleFactor 1, чтобы не раздувать репозиторий) пишутся в docs/prototype/screenshots/.
'use strict';
const { chromium } = require('playwright');
const path = require('path');
const fs = require('fs');

const BASE = process.argv[2] || 'http://127.0.0.1:8767/prototype/';
const OUT = path.join(__dirname, 'screenshots');

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const browser = await chromium.launch();
  const problems = [];
  const results = [];
  const errors = [];

  async function newPage(viewport) {
    const ctx = await browser.newContext({ viewport, deviceScaleFactor: 1, hasTouch: viewport.width < 500, isMobile: false });
    const page = await ctx.newPage();
    page.on('console', (m) => { if (m.type() === 'error') errors.push(`[console] ${m.text()}`); });
    page.on('pageerror', (e) => errors.push(`[pageerror] ${e.message}`));
    page.on('requestfailed', (r) => errors.push(`[requestfailed] ${r.url()} ${r.failure() && r.failure().errorText}`));
    page.on('response', (r) => { if (r.status() >= 400) errors.push(`[http ${r.status()}] ${r.url()}`); });
    page.on('request', (r) => { const u = r.url(); if (!u.startsWith('http://127.0.0.1') && !u.startsWith('http://localhost') && !u.startsWith('data:')) errors.push(`[external] ${u}`); });
    return { ctx, page };
  }

  async function overflow(page, name) {
    const o = await page.evaluate(() => {
      const de = document.documentElement;
      const res = { doc: de.scrollWidth - de.clientWidth, items: [] };
      const screen = Array.from(document.querySelectorAll('.proto-screen')).find((s) => !s.hidden);
      const scope = screen ? [screen, ...document.querySelectorAll('#overlay:not([hidden]) *')] : [];
      const root = screen ? screen.getBoundingClientRect() : { left: 0, right: de.clientWidth };
      const check = (el) => {
        if (!el.getBoundingClientRect) return;
        const cs = getComputedStyle(el);
        if (cs.display === 'none' || cs.visibility === 'hidden') return;
        // Карта, веер карт и подписи карты намеренно выходят за край (обрезаются контейнером).
        if (el.closest('.mk-hand, .proto-map, .proto-handzone, svg')) return;
        if (el.scrollWidth > el.clientWidth + 1 && (cs.overflowX === 'auto' || cs.overflowX === 'scroll')) res.items.push('scroll-x: ' + (el.id || el.className));
        const r = el.getBoundingClientRect();
        if (r.width > 0 && (r.right > root.right + 1 || r.left < root.left - 1)) res.items.push(`${el.tagName.toLowerCase()}.${String(el.className).slice(0, 40)} [${Math.round(r.left)}..${Math.round(r.right)}]`);
      };
      if (screen) screen.querySelectorAll('*').forEach(check);
      document.querySelectorAll('#overlay:not([hidden]) *').forEach(check);
      res.items = res.items.slice(0, 8);
      void scope;
      return res;
    });
    const ok = o.doc <= 0 && o.items.length === 0;
    if (!ok) problems.push(`${name}: overflow doc=${o.doc} ${o.items.join(' | ')}`);
    return ok;
  }

  /** Видимый текст мельче 11 px (кроме SVG карты и графика: их подписи масштабируются вместе с картинкой). */
  async function smallText(page, name) {
    const items = await page.evaluate(() => {
      const out = [];
      const vw = document.documentElement.clientWidth; const vh = document.documentElement.clientHeight;
      const screen = Array.from(document.querySelectorAll('.proto-screen')).find((s) => !s.hidden);
      const ov = document.querySelector('#overlay:not([hidden])');
      [screen, ov].filter(Boolean).forEach((root) => root.querySelectorAll('*').forEach((el) => {
        if (el.closest('svg')) return;
        const own = Array.from(el.childNodes).some((n) => n.nodeType === 3 && n.textContent.trim());
        if (!own) return;
        const cs = getComputedStyle(el);
        if (cs.display === 'none' || cs.visibility === 'hidden') return;
        const r = el.getBoundingClientRect();
        if (!r.width || r.bottom < 0 || r.top > vh || r.right < 0 || r.left > vw) return;
        if (parseFloat(cs.fontSize) < 11) out.push(`${el.tagName.toLowerCase()}.${String(el.className).slice(0, 30)} ${cs.fontSize} «${el.textContent.trim().slice(0, 20)}»`);
      }));
      return Array.from(new Set(out)).slice(0, 6);
    });
    if (items.length) problems.push(`${name}: text < 11px: ${items.join(' | ')}`);
    return items.length === 0;
  }

  async function shot(page, name) {
    await page.waitForTimeout(250);
    await page.screenshot({ path: path.join(OUT, name + '.png') });
    const ok = await overflow(page, name);
    const ok2 = await smallText(page, name);
    results.push(`${name}: ${ok && ok2 ? 'ok' : !ok ? 'OVERFLOW' : 'SMALL TEXT'}`);
  }
  const visible = (page, sel) => page.waitForSelector(sel, { state: 'visible', timeout: 8000 });

  // ── телефон 390×844
  const { ctx, page } = await newPage({ width: 390, height: 844 });
  await page.goto(BASE, { waitUntil: 'networkidle' });
  await page.waitForFunction(() => document.documentElement.dataset.ready === '1');
  await visible(page, '#screen-start');
  await shot(page, '01-start');
  await page.click('[data-ruler="ch.aethelred_i"]');
  await page.evaluate(() => { document.querySelector('#start-body').scrollTop = 99999; });
  await shot(page, '02-start-rulers');

  await page.click('#btn-rule');
  await visible(page, '#screen-map');
  await page.waitForSelector('.mk-map-county');
  await shot(page, '03-map');

  // Время: 1× несколько дней, затем перемотка до первой Вести.
  await page.click('[data-speed="1"]');
  await page.waitForTimeout(600);
  await page.click('[data-speed="0"]');
  const advanced = await page.evaluate(() => window.MK_PROTO.state.j - window.MK_PROTO.state.startJ);
  if (advanced <= 0) problems.push('time did not advance at 1×');
  results.push(`time 1×: +${advanced} дн.`);

  // Лист графства
  await page.evaluate(() => window.MK_PROTO.openCounty('cty.winchester'));
  await visible(page, '#county-sheet .mk-bottomsheet');
  await shot(page, '04-county-sheet');
  // Тап по ячейке карты
  await page.click('#sheet-close');
  const cell = await page.$('.proto-cell.is-player');
  const box = cell && (await cell.boundingBox());
  if (box) { await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2); }
  const sheetShown = await page.evaluate(() => !document.querySelector('#county-sheet').hidden);
  results.push(`tap cell → sheet: ${sheetShown}`);
  if (!sheetShown) problems.push('tap on county cell did not open sheet');
  await page.evaluate(() => { const b = document.querySelector('#sheet-close'); if (b) b.click(); });

  // Перемотка к Вести H-01.n1 (21 марта 867)
  await page.evaluate(() => { const S = window.MK_PROTO.state; window.MK_PROTO.fastForward(S.startJ + 79); });
  await visible(page, '#overlay .mk-event');
  await shot(page, '05-event-h01');
  await page.click('[data-opt="0"]');
  await visible(page, '.proto-result');
  await shot(page, '06-event-result');
  await page.click('#ev-done');
  await visible(page, '#screen-map');
  await page.click('[data-speed="3"]');
  await page.waitForTimeout(500);
  await page.click('[data-speed="0"]');
  await shot(page, '07-map-later');

  // Персонаж
  await page.click('#btn-ruler');
  await visible(page, '#screen-char .proto-hero');
  await shot(page, '08-character');
  await page.evaluate(() => { document.querySelector('#screen-char .proto-scroll').scrollTop = 99999; });
  await shot(page, '09-character-sources');
  // Переход по семейной связи
  await page.click('#screen-char [data-char="ch.alfred"]');
  await page.waitForFunction(() => location.hash.includes('ch.alfred'));
  results.push('family link → ch.alfred: ok');

  // Держава
  await page.evaluate(() => { location.hash = '#/realm'; });
  await visible(page, '#screen-realm .mk-breakdown');
  await shot(page, '10-realm-treasury');
  await page.click('[data-tab="vassals"]');
  await shot(page, '11-realm-vassals');

  // Карты
  await page.evaluate(() => { location.hash = '#/cards'; });
  await visible(page, '#screen-cards .mk-hand');
  const nCards = await page.$$eval('#screen-cards .mk-hand .mk-card', (l) => l.length);
  results.push(`hand: ${nCards} карт`);
  if (nCards !== 5) problems.push('hand is not 5 cards: ' + nCards);
  await shot(page, '12-cards');
  await page.click('[data-card="card.feast"]', { position: { x: 24, y: 70 } });
  await visible(page, '#overlay .mk-card--lg');
  await shot(page, '13-card-detail');
  await page.click('#card-play');
  await page.waitForSelector('#overlay', { state: 'hidden' });
  const nAfter = await page.$$eval('#screen-cards .mk-hand .mk-card', (l) => l.length);
  results.push(`after play: ${nAfter} карт`);
  // Весть «Осада Ноттингема» через плитку
  await page.click('#tiding');
  await visible(page, '#overlay .mk-event');
  await shot(page, '14-event-nottingham');
  await page.click('[data-opt="0"]');
  await visible(page, '.proto-result');
  await page.click('#ev-done');

  // Летопись
  await page.evaluate(() => { location.hash = '#/chronicle'; });
  await visible(page, '#screen-chron .proto-entry');
  const nEntries = await page.$$eval('#screen-chron .proto-entry', (l) => l.length);
  results.push(`chronicle: ${nEntries} записей`);
  await shot(page, '15-chronicle');
  await page.click('[data-filter="player"]');
  await shot(page, '16-chronicle-mine');
  await ctx.close();

  // ── Нортумбрия: другой вариант Вести
  {
    const { ctx: c2, page: p2 } = await newPage({ width: 390, height: 844 });
    await p2.goto(BASE + '#/start', { waitUntil: 'networkidle' });
    await p2.waitForFunction(() => document.documentElement.dataset.ready === '1');
    await p2.click('[data-ruler="ch.osberht"]');
    await p2.click('#btn-rule');
    await visible(p2, '#screen-map');
    await p2.evaluate(() => { const S = window.MK_PROTO.state; window.MK_PROTO.fastForward(S.startJ + 70); });
    await visible(p2, '#overlay .mk-event');
    await shot(p2, '17-event-northumbria');
    await c2.close();
  }

  // ── десктоп: рамка телефона целиком в окне 1280×800 (раньше при 844 px верх HUD и кнопка «Править» уходили за край)
  {
    const { ctx: c3, page: p3 } = await newPage({ width: 1280, height: 800 });
    await p3.goto(BASE, { waitUntil: 'networkidle' });
    await p3.waitForFunction(() => document.documentElement.dataset.ready === '1');
    const fit = async (what) => {
      const r = await p3.evaluate(() => { const b = document.querySelector('#device').getBoundingClientRect(); return { top: b.top, bottom: b.bottom, vh: innerHeight }; });
      if (r.top < 0 || r.bottom > r.vh) problems.push(`desktop ${what}: phone frame ${Math.round(r.top)}..${Math.round(r.bottom)} outside 0..${r.vh}`);
    };
    await fit('start');
    const rule = await p3.evaluate(() => { const b = document.querySelector('#btn-rule').getBoundingClientRect(); return b.bottom <= innerHeight && b.top >= 0; });
    if (!rule) problems.push('desktop: «Править» is outside the viewport');
    await p3.click('#btn-rule');
    await visible(p3, '#screen-map');
    await fit('map');
    await p3.waitForSelector('.mk-map-county');
    await p3.waitForTimeout(300);
    await p3.screenshot({ path: path.join(OUT, '18-desktop-frame.png') });
    results.push('18-desktop-frame: ok');
    await c3.close();
  }

  await browser.close();
  console.log(results.join('\n'));
  if (errors.length) console.log('ERRORS:\n' + errors.join('\n'));
  if (problems.length) console.log('PROBLEMS:\n' + problems.join('\n'));
  console.log(`summary: screens=${results.filter((r) => /^\d\d-/.test(r)).length} errors=${errors.length} problems=${problems.length}`);
  process.exit(errors.length || problems.length ? 1 : 0);

})().catch((e) => { console.error(e); process.exit(2); });
