// Проверка прототипа в Chromium (Playwright): ошибки консоли, внешние запросы, достижимость экранов, переполнение
// по ширине 390 px, текст мельче 11 px (дизайн-система: вторичный текст ≥ 11 px), рамка телефона целиком в окне 1280×800.
// v2: жизненный цикл (рождения, смерти, наследование), «Род», «Кодекс», время по годам, раскраска держав во времени, старт 1066.
// Запуск: из корня репозитория `python3 -m http.server 8767 -d docs` и затем `node docs/prototype/check.js [http://127.0.0.1:8767/prototype/]`.
// Скриншоты (deviceScaleFactor 2) пишутся в docs/prototype/screenshots/.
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
    const ctx = await browser.newContext({ viewport, deviceScaleFactor: 2, hasTouch: viewport.width < 500, isMobile: false });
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
        if (el.closest('.mk-hand, .proto-map, .proto-handzone, svg, .proto-hscroll')) return;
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
  await page.evaluate(() => { location.hash = '#/map'; });
  await page.click('#btn-ruler');
  await visible(page, '#screen-char .proto-hero');
  await shot(page, '08-character');
  await page.evaluate(() => { document.querySelector('#screen-char .proto-scroll').scrollTop = 99999; });
  await shot(page, '09-character-sources');
  // Переход по семейной связи
  await page.click('#screen-char [data-char="ch.alfred"]');
  await page.waitForFunction(() => location.hash.includes('ch.alfred'));
  results.push('family link → ch.alfred: ok');

  // «Кодекс»: утверждения и источники с классами A/B/C
  await page.evaluate(() => { location.hash = '#/char/ch.alfred'; });
  await visible(page, '#screen-char [data-go-codex]');
  await page.click('[data-go-codex]');
  await visible(page, '#screen-codex .proto-ccard');
  const nClaims = await page.$$eval('#screen-codex .proto-ccard', (l) => l.length);
  const nBadges = await page.$$eval('#screen-codex .proto-ccard .proto-rel', (l) => l.length);
  results.push(`codex alfred: ${nClaims} утверждений, ${nBadges} значков A/B/C`);
  if (nClaims < 1 || nBadges < nClaims) problems.push('codex: claims without reliability badges');
  await shot(page, '20-codex');
  await page.click('[data-cf="A"]');
  const onlyA = await page.$$eval('#screen-codex .proto-ccard > header .proto-rel', (l) => l.every((x) => x.textContent.trim() === 'A'));
  if (!onlyA) problems.push('codex filter A shows other classes');
  await page.evaluate(() => { document.querySelector('#screen-codex .proto-scroll').scrollTop = 99999; });
  await shot(page, '21-codex-bottom');

  // «Род»: древо рода с портретами и ссылками
  await page.evaluate(() => { location.hash = '#/dynasty/dyn.wessex'; });
  await visible(page, '#screen-dynasty .proto-tcard');
  const nNodes = await page.$$eval('#screen-dynasty .proto-tcard', (l) => l.length);
  const nPortraits = await page.$$eval('#screen-dynasty .proto-tcard .mk-portrait', (l) => l.length);
  results.push(`dynasty tree: ${nNodes} узлов, ${nPortraits} портретов`);
  if (nNodes < 5 || nPortraits !== nNodes) problems.push('dynasty tree is too small or has nodes without portraits');
  await shot(page, '22-dynasty');
  await page.evaluate(() => { document.querySelector('#screen-dynasty .proto-scroll').scrollTop = 99999; });
  await shot(page, '23-dynasty-bottom');
  await page.click('#screen-dynasty .proto-tcard');
  await page.waitForFunction(() => location.hash.startsWith('#/char/'));
  results.push('dynasty node → character: ok');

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
  await page.evaluate(() => { location.hash = '#/map'; });
  await visible(page, '#screen-map');
  // v2: быстрые часы 10× и «+1 год» — время идёт по годам, державы перекрашиваются, события пишутся в Летопись.
  const fills0 = await page.evaluate(() => Object.fromEntries(Array.from(document.querySelectorAll('.proto-cell')).map((p) => [p.dataset.county, p.getAttribute('style')])));
  const j0 = await page.evaluate(() => window.MK_PROTO.state.j);
  await page.click('[data-speed="10"]');
  await page.waitForTimeout(1500);
  await page.click('[data-speed="0"]');
  const j10 = await page.evaluate(() => window.MK_PROTO.state.j);
  if (j10 - j0 < 60) problems.push('10× did not advance fast enough: +' + (j10 - j0));
  results.push(`10×: +${j10 - j0} дн. за 1,5 с`);
  for (let i = 0; i < 40; i++) {
    const st = await page.evaluate(() => { const S = window.MK_PROTO.state; return { j: S.j, end: S.endJ, pend: S.pending.length, ov: !document.querySelector('#overlay').hidden }; });
    if (st.j >= st.end) break;
    if (st.ov || st.pend) {
      await page.evaluate(() => window.MK_PROTO.openEvent(window.MK_PROTO.state.pending[0] || window.MK_PROTO.state.fired && Object.keys(window.MK_PROTO.state.fired).pop()));
      const opt = await page.$('[data-opt="0"]');
      if (opt) await opt.click();
      const done = await page.$('#ev-done');
      if (done) await done.click();
      continue;
    }
    await page.click('#btn-year');
  }
  const endInfo = await page.evaluate(() => { const S = window.MK_PROTO.state; const k = S.chronicle.reduce((a, e) => { a[e.kind] = (a[e.kind] || 0) + 1; return a; }, {}); return { y: Math.floor((S.j - S.startJ) / 365.25), kinds: k, died: Object.keys(S.died).length, succ: S.chronicle.filter((e) => /наследует|без держателя/.test(e.text)).length, recol: S.chronicle.filter((e) => /державе|сюзерена/.test(e.text)).length }; });
  results.push(`+1 год ×N: ${endInfo.y} лет, летопись ${JSON.stringify(endInfo.kinds)}, умерших ${endInfo.died}, наследований ${endInfo.succ}, смен державы ${endInfo.recol}`);
  if (endInfo.y < 15) problems.push('years did not play through: ' + endInfo.y);
  if (!endInfo.kinds.sim) problems.push('no simulation entries in the chronicle');
  if (!endInfo.died) problems.push('nobody died in 20 years');
  const fills1 = await page.evaluate(() => Object.fromEntries(Array.from(document.querySelectorAll('.proto-cell')).map((p) => [p.dataset.county, p.getAttribute('style')])));
  const changed = Object.keys(fills0).filter((k) => fills0[k] !== fills1[k]).length;
  results.push(`realm colour changes on the map: ${changed} графств`);
  if (changed < 1) problems.push('map colours did not change over 20 years');
  await shot(page, '19-map-years-later');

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

  // ── наследование игрока: играем за Бургреда, пока он не умер в симуляции; правление переходит к наследнику
  {
    const { ctx: c4, page: p4 } = await newPage({ width: 390, height: 844 });
    await p4.goto(BASE + '#/start', { waitUntil: 'networkidle' });
    await p4.waitForFunction(() => document.documentElement.dataset.ready === '1');
    await p4.click('[data-ruler="ch.burgred"]');
    await p4.click('#btn-rule');
    await visible(p4, '#screen-map');
    for (let i = 0; i < 20 && (await p4.evaluate(() => window.MK_PROTO.state.player === 'ch.burgred')); i++) await p4.evaluate(() => window.MK_PROTO.jumpYear());
    const heir = await p4.evaluate(() => { const S = window.MK_PROTO.state; return { player: S.player, reason: S.autoReason, name: S.ch[S.player] && S.ch[S.player].names.ru, born: !!(S.ch[S.player] && S.ch[S.player].born) }; });
    results.push(`player succession: Бургред → ${heir.player} (${heir.name}), пауза «${heir.reason}»`);
    if (heir.player === 'ch.burgred') problems.push('Burgred did not die/succeed within 20 years');
    else {
      const collapse = await p4.$('#ev-collapse');
      if (collapse) await collapse.click();
      await p4.waitForTimeout(300);
      await shot(p4, '24-succession');
      await p4.evaluate(() => { location.hash = '#/char/' + window.MK_PROTO.state.player; });
      await visible(p4, '#screen-char .proto-hero');
      await shot(p4, '25-heir-character');
      await p4.evaluate(() => { location.hash = '#/realm'; });
      await visible(p4, '#screen-realm .mk-breakdown');
      await shot(p4, '26-heir-realm');
    }
    await c4.close();
  }

  // ── 1066: те же экраны на выгрузке bi-1066
  {
    const { ctx: c5, page: p5 } = await newPage({ width: 390, height: 844 });
    await p5.goto(BASE, { waitUntil: 'networkidle' });
    await p5.waitForFunction(() => document.documentElement.dataset.ready === '1');
    await p5.click('[data-era="bi-1066"]');
    await p5.waitForSelector('[data-era="bi-1066"].is-selected');
    const era1066 = await p5.evaluate(() => { const b = document.querySelector('#era-1066'); return !b.disabled; });
    if (!era1066) problems.push('1066 era is disabled');
    await shot(p5, '27-start-1066');
    await p5.click('#btn-rule');
    await visible(p5, '#screen-map');
    await p5.waitForSelector('.mk-map-county');
    await shot(p5, '28-map-1066');
    for (let i = 0; i < 6; i++) await p5.evaluate(() => window.MK_PROTO.jumpYear());
    const y66 = await p5.evaluate(() => { const S = window.MK_PROTO.state; return { pack: S.pack, y: Math.floor((S.j - S.startJ) / 365.25), chron: S.chronicle.length, died: Object.keys(S.died).length, start: S.data.meta.start_date }; });
    results.push(`1066: ${y66.pack} from ${y66.start}, ${y66.y} лет, летопись ${y66.chron}, умерших ${y66.died}`);
    if (y66.pack !== 'bi-1066' || y66.y < 5) problems.push('1066 did not play');
    await p5.evaluate(() => { location.hash = '#/chronicle'; });
    await visible(p5, '#screen-chron .proto-entry');
    await shot(p5, '29-chronicle-1066');
    await p5.evaluate(() => { location.hash = '#/dynasty'; });
    await visible(p5, '#screen-dynasty .proto-tcard');
    await shot(p5, '30-dynasty-1066');
    await p5.evaluate(() => { location.hash = '#/codex/ch.harold_ii'; });
    await visible(p5, '#screen-codex .proto-ccard');
    await shot(p5, '31-codex-1066');
    await p5.evaluate(() => { location.hash = '#/cards'; });
    await visible(p5, '#screen-cards .mk-hand');
    await shot(p5, '32-cards-1066');
    await c5.close();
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
