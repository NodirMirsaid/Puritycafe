#!/usr/bin/env node
// Проверка читаемости: контраст текста с подложкой на листах «Двор» и «Держава» и на их окнах (образцы ответов, ?menufix=1).
// Подложка считается сложением всех фонов от корня до надписи (полупрозрачные слои, градиенты — по средней краске остановок),
// краска текста — с учётом прозрачности. Порог: 4,5 для обычного текста, 3 для крупного (от 24 px или жирный от 18,5 px).
// Погашенные кнопки мерятся мягче (3): их причина написана рядом.
// Экраны войны — на настоящей партии с образцом зова (check-muster.js, js/war/muster-sample.json). Строй войска в листе «Колода» — там же; стол боя
// (расстановка, Круг, совет, «О строях», перестановка) — на образце js/war/line/sample-array.json, без живого боя.
//
//   node docs/play/check-contrast.js [--shots <папка>] [--report out.json] [--w 390 --h 844]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Корень сайта — docs/. Код выхода 1, если есть нечитаемое.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const { patchHost, FIX } = require('./check-muster.js');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = path.resolve(arg('shots', path.join(require('os').tmpdir(), 'mk-check-contrast')));
const W = +arg('w', 390), H = +arg('h', 844);
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.jpg': 'image/jpeg', '.mp3': 'audio/mpeg', '.dat': 'application/octet-stream', '.blat': 'application/octet-stream' };

function serve() {
  const srv = http.createServer((req, res) => {
    let p = decodeURIComponent(new URL(req.url, 'http://x').pathname);
    if (p.endsWith('/')) p += 'index.html';
    const file = path.join(DOCS, p);
    if (!file.startsWith(DOCS) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end('not found'); return; }
    res.writeHead(200, { 'Content-Type': MIME[path.extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-store' });
    fs.createReadStream(file).pipe(res);
  });
  return new Promise((resolve) => srv.listen(0, '127.0.0.1', () => resolve(srv)));
}

const log = (...a) => console.log('[contrast]', ...a);
const R = { screens: [], bad: [], errors: [] };

// Мерка, что живёт на странице
function installMeter() {
  const cvs = document.createElement('canvas'); cvs.width = cvs.height = 1; const cx = cvs.getContext('2d', { willReadFrequently: true });
  const memo = new Map();
  const rgba = (c) => { // любая запись цвета → [r, g, b, a] через холст
    if (!c || c === 'transparent') return [0, 0, 0, 0];
    if (memo.has(c)) return memo.get(c);
    const m = c.match(/^rgba?\(\s*([\d.]+)[,\s]+([\d.]+)[,\s]+([\d.]+)(?:[,/\s]+([\d.]+%?))?\s*\)$/);
    let v;
    if (m) v = [+m[1], +m[2], +m[3], m[4] == null ? 1 : (m[4].endsWith('%') ? parseFloat(m[4]) / 100 : +m[4])];
    else { cx.clearRect(0, 0, 1, 1); cx.fillStyle = '#000'; cx.fillStyle = c; cx.fillRect(0, 0, 1, 1); const d = cx.getImageData(0, 0, 1, 1).data; v = [d[0], d[1], d[2], d[3] / 255]; }
    memo.set(c, v); return v;
  };
  const over = (top, under) => { const a = top[3] + under[3] * (1 - top[3]); if (a <= 0) return [0, 0, 0, 0]; return [0, 1, 2].map((i) => (top[i] * top[3] + under[i] * under[3] * (1 - top[3])) / a).concat(a); };
  const lum = (c) => { const f = (x) => { x /= 255; return x <= 0.03928 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2]); };
  const ratio = (a, b) => { const x = lum(a), y = lum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
  // краски градиента: средняя по остановкам (каждая со своей прозрачностью)
  const gradient = (img) => {
    const cols = [...img.matchAll(/rgba?\([^)]*\)|#[0-9a-fA-F]{3,8}\b|color\([^)]*\)/g)].map((m) => rgba(m[0]));
    if (!cols.length) return null;
    const a = cols.reduce((s, c) => s + c[3], 0) / cols.length; if (a <= 0) return [0, 0, 0, 0];
    return [0, 1, 2].map((i) => cols.reduce((s, c) => s + c[i] * c[3], 0) / cols.reduce((s, c) => s + c[3], 0)).concat(a);
  };
  const chain = (el) => { const out = []; for (let e = el; e && e.nodeType === 1; e = e.parentElement) out.push(e); return out.reverse(); };
  const clipText = (s) => s.webkitBackgroundClip === 'text' || s.backgroundClip === 'text';
  const backdrop = (el) => {
    let bg = [6, 17, 26, 1], pic = false; // под всем — ночь страницы
    for (const e of chain(el)) {
      const s = getComputedStyle(e), op = parseFloat(s.opacity);
      if (clipText(s)) continue; // градиент — заливка букв, а не подложка
      let layer = rgba(s.backgroundColor);
      const img = s.backgroundImage;
      if (img && img !== 'none') {
        if (/gradient/.test(img)) { // слои градиента — снизу вверх поверх цвета
          for (const g of img.split(/,(?=\s*(?:repeating-)?(?:linear|radial|conic)-gradient|\s*url\()/).reverse()) { const c = /gradient/.test(g) ? gradient(g) : null; if (c) layer = over(c, layer); }
        }
        if (/url\(/.test(img)) pic = true;
      }
      if (layer[3] > 0) { const l = [layer[0], layer[1], layer[2], layer[3] * (isNaN(op) ? 1 : op)]; bg = over(l, bg); if (l[3] > 0.9 && !/url\(/.test(img || '')) pic = false; }
    }
    return { bg, pic };
  };
  const opacityOf = (el) => chain(el).reduce((a, e) => a * (parseFloat(getComputedStyle(e).opacity) || (getComputedStyle(e).opacity === '0' ? 0 : 1)), 1);
  window.__contrast = (rootSel) => {
    const live = (e) => !e.closest('.is-closing') && e.getClientRects().length;
    const root = rootSel === 'top' ? ([...document.querySelectorAll('.rp-layer')].filter(live).pop() || [...document.querySelectorAll('#window:not([hidden]) .win, #sheet:not([hidden])')].filter(live)[0])
      : [...document.querySelectorAll(rootSel)].find(live);
    if (!root) return { miss: true, items: [] };
    const items = [], seen = new Set();
    const tw = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    for (let n = tw.nextNode(); n; n = tw.nextNode()) {
      const t = n.nodeValue.replace(/\s+/g, ' ').trim(); if (!t || !/[\p{L}\p{N}]/u.test(t)) continue;
      const el = n.parentElement; if (!el || seen.has(el)) continue;
      const s = getComputedStyle(el);
      if (s.visibility === 'hidden' || s.display === 'none' || !el.getClientRects().length) continue;
      if (el.closest('.mk-vh, [hidden], [aria-hidden=true]')) continue;
      const r = el.getBoundingClientRect(); if (r.width < 2 || r.height < 2) continue;
      const clip = el.closest('details:not([open])'); if (clip && !el.closest('summary')) continue;
      seen.add(el);
      const op = opacityOf(el); if (op <= 0.02) continue;
      const { bg, pic } = backdrop(el);
      // буквы, залитые градиентом (background-clip: text): краска — средняя по градиенту ближайшего такого предка
      let fg0 = rgba(s.webkitTextFillColor && s.webkitTextFillColor !== 'currentcolor' ? s.webkitTextFillColor : s.color);
      const ct = chain(el).reverse().find((e) => clipText(getComputedStyle(e)));
      if (ct && fg0[3] < 0.5) { const g = gradient(getComputedStyle(ct).backgroundImage); if (g) fg0 = g; }
      const fg = over([fg0[0], fg0[1], fg0[2], fg0[3] * op], bg);
      const px = parseFloat(s.fontSize), bold = (+s.fontWeight || 400) >= 600, big = px >= 24 || (bold && px >= 18.5);
      const off = !!el.closest('button:disabled, [aria-disabled=true], .is-disabled');
      const need = big || off ? 3 : 4.5, c = ratio(fg, bg);
      if (c < need) items.push({ text: t.slice(0, 48), c: +c.toFixed(2), need, px, cls: (el.className && el.className.baseVal === undefined ? String(el.className) : '').slice(0, 60) || el.tagName.toLowerCase(),
        up: (el.parentElement && String(el.parentElement.className || '').slice(0, 40)) || '', fg: fg.slice(0, 3).map(Math.round).join(','), bg: bg.slice(0, 3).map(Math.round).join(','), pic, off, op: +op.toFixed(2),
        btn: ((b) => (b ? (String(b.className || b.tagName).slice(0, 50) + (b.disabled ? ' [disabled]' : '')) : ''))(el.closest('button, summary, a')) });
    }
    return { miss: false, items };
  };
}

(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const browser = await chromium.launch();
  try {
    const ctx = await browser.newContext({ viewport: { width: W, height: H }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
    let page = await ctx.newPage();
    await page.addInitScript(installMeter);
    page.on('console', (m) => { if (m.type() === 'error') { R.errors.push('console: ' + m.text()); log('ОШИБКА консоли:', m.text()); } });
    page.on('pageerror', (e) => { R.errors.push('pageerror: ' + (e.stack || e.message)); log('ОШИБКА страницы:', e.message); });
    await page.goto(url + '?nosw&menufix=1');
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
    await page.tap('#btn-start');
    await page.waitForSelector('#game:not([hidden])', { timeout: 60000 });
    await page.waitForFunction(() => window.MK && MK.rp && MK.rp.court, null, { timeout: 30000 });
    await page.waitForTimeout(1500);
    const ev = (f, a) => page.evaluate(f, a);
    const clear = async () => { await ev(() => { for (let i = 0; i < 6 && MK.winOpen; i++) MK.ACT['win-close'](); MK.rp.closeAll(); MK.ACT['close-sheet'](); }); await page.waitForTimeout(400); };
    const tap = async (sel) => { const l = page.locator(sel).filter({ visible: true }).first(); if (!(await l.count())) return false; await l.scrollIntoViewIfNeeded(); await page.waitForTimeout(300); await l.tap({ timeout: 5000 }); await page.waitForTimeout(650); return true; };
    // замер: открыть все «Подробнее» и свёртки в корне, потом померить
    const measure = async (name, root) => {
      await ev(() => { for (const d of document.querySelectorAll('#sheet details:not([open]), .rp-layer details:not([open])')) d.open = true; });
      await page.waitForTimeout(250);
      const r = await ev((sel) => window.__contrast(sel), root);
      const file = name.replace(/[^\p{L}\p{N}]+/gu, '-') + '.png';
      await page.screenshot({ path: path.join(SHOTS, file), scale: 'css', fullPage: false });
      R.screens.push({ name, root, miss: r.miss, bad: r.items.length });
      for (const i of r.items) R.bad.push({ screen: name, ...i });
      log(r.miss ? 'НЕТ ЭКРАНА' : r.items.length ? 'НЕЧИТАЕМО ' + r.items.length : 'чисто', name, r.miss ? '(' + root + ')' : '');
      for (const i of r.items.slice(0, 40)) log('    ', i.c + ' < ' + i.need, `«${i.text}»`, i.px + 'px', 'текст', i.fg, 'на', i.bg, i.pic ? '(под картинкой)' : '', '.' + i.cls.split(' ')[0], '‹ .' + i.up.split(' ')[0], i.op < 1 ? 'прозр. ' + i.op : '', i.btn ? '[' + i.btn + ']' : '');
      return r;
    };
    await clear();

    // касание без прокрутки и ожидания видимости: первый видимый элемент получает click
    const click = async (sel, wait = 750) => { const ok = await ev((q) => { const e = [...document.querySelectorAll(q)].find((x) => x.getClientRects().length && !x.disabled && !x.closest('.is-closing')); if (!e) return false; e.scrollIntoView({ block: 'center' }); e.click(); return true; }, sel); if (ok) await page.waitForTimeout(wait); return ok; };
    const act = async (name, d = {}, wait = 800) => { await ev(([n, x]) => MK.ACT[n] && MK.ACT[n](x), [name, d]); await page.waitForTimeout(wait); };
    const back = async () => { await ev(() => MK.rp.closeTop()); await page.waitForTimeout(450); };

    // ── Двор: «Я» и три вкладки ──
    await act('belt', { sheet: 'court' }, 1000);
    await measure('Двор · Я', 'top');
    for (const [tab, ru] of [['witan', 'Витан'], ['diplomacy', 'Дипломатия'], ['schemes', 'Замыслы']]) {
      await act('court-tab', { tab }, 1000);
      await click('[data-act=hint-ok]', 300);
      await measure('Двор · ' + ru, '#sheet');
    }
    // ── Ветка Соглядатая: рычаг, мастер замысла (вид → цель → подтверждение), страница тайн ──
    if (await click('.rp-hookrow .mk-btn')) { await measure('Замыслы · окно рычага', 'top'); await back(); }
    if (await click('#sheet [data-act=scheme-pick]', 900)) {
      await measure('Замыслы · выбор вида', 'top');
      if (await click('.rp-pick .rp-pick__kind:not(.is-off)', 900)) {
        await measure('Замыслы · выбор цели', 'top');
        if (await click('.rp-pick .rp-pick__row:not(.is-off)', 900)) await measure('Замыслы · подтверждение', 'top');
      }
      await ev(() => MK.rp.closeAll()); await page.waitForTimeout(450);
    }
    await ev(() => MK.rp.openSchemes()); await page.waitForTimeout(800);
    await measure('Замыслы и тайны · страница', 'top');
    await ev(() => MK.rp.closeAll()); await page.waitForTimeout(450);
    // лист первого придворного и его «Действия» (оттуда тоже начинают замысел)
    const someone = await ev(() => { const c = document.querySelector('#sheet [data-act=court-person][data-id]'); return c ? c.dataset.id : null; });
    await act('court-tab', { tab: 'diplomacy' }, 900);
    const ruler = someone || await ev(() => { const c = document.querySelector('#sheet [data-act=court-person][data-id], #sheet .crow[data-id]'); return c ? c.dataset.id : null; });
    if (ruler) {
      await ev((id) => MK.rp.openCharacter(id), ruler); await page.waitForTimeout(900);
      await measure('Лист человека', 'top');
      await ev((id) => MK.rp.openActions(id), ruler); await page.waitForTimeout(900);
      await measure('Действия с человеком', 'top');
      await ev(() => MK.rp.closeAll()); await page.waitForTimeout(450);
    }
    await clear();

    // ── Остальные листы ленты и их вкладки ──
    for (const sheet of ['realm', 'armies', 'chronicle', 'settings']) {
      await act('belt', { sheet }, 1000);
      await click('[data-act=hint-ok]', 300);
      await measure('Лента · ' + sheet, 'top');
      const tabs = await ev(() => [...document.querySelectorAll('#sheet .tab[data-tab]')].filter((e) => e.getClientRects().length).map((e) => [e.dataset.act, e.dataset.tab]));
      for (const [a2, t] of tabs.slice(1)) { if (await click(`#sheet .tab[data-tab="${t}"]`, 900)) { await click('[data-act=hint-ok]', 300); await measure(`Лента · ${sheet} · ${t}`, 'top'); } }
      await clear();
    }

    // ── Война: окна зова, листы войны, войска и графства ──
    await page.close(); page = await ctx.newPage();
    await page.addInitScript(installMeter);
    await page.addInitScript(() => { try { localStorage.setItem('mk.play.ui.v1', JSON.stringify({ prologue: 1, tut: 1, tour: 1 })); } catch (e) { /* */ } });
    page.on('console', (m) => { if (m.type() === 'error') { R.errors.push('console: ' + m.text()); log('ОШИБКА консоли:', m.text()); } });
    page.on('pageerror', (e) => { R.errors.push('pageerror: ' + (e.stack || e.message)); log('ОШИБКА страницы:', e.message); });
    await page.goto(url + '?nosw=1&prologue=0');
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
    await page.tap('#btn-start');
    await page.waitForFunction(() => window.MK && MK.st && MK.rp, null, { timeout: 90000 });
    await page.waitForTimeout(1500); await clear();
    // своя война настоящая: лист войны рисует её по ответу ведущего
    const war = await ev(async () => {
      MK.setRunning(false);
      await MK.host.submit({ kind: 'declare_war', cb: 'Subjugation', target: 'cty.gwent' });
      const st = await MK.host.advance(1), e = (st.events || []).find((x) => x.war != null); MK.applyState({ ...st, events: [] });
      const r = await MK.host.query('realm', {}).catch(() => null), all = (r && r.wars) || (st.map.wars || []); return { id: e ? e.war : (all[0] || {}).id, at: st.hud.atWar };
    });
    if (war.id == null) log('войны нет:', JSON.stringify(war));
    await ev(patchHost, FIX);
    await ev(([s, t]) => { Object.assign(window.__mus, { war: true, notes: true, quote: true, threats: t, sign: s }); window.__mus.show(); }, [FIX.map.me.muster, FIX.threats]); await page.waitForTimeout(600);
    const E = FIX.events;
    const more = () => ev(() => { for (const b of document.querySelectorAll('#window [data-more][aria-expanded=false], .mk-confirm [data-more][aria-expanded=false], #sheet [data-more][aria-expanded=false]')) b.click(); });
    const window1 = async (name, e) => { await ev((x) => { MK.winClosedAt = -1e9; window.__mus.show([x]); }, e); await page.waitForSelector('#window:not([hidden]) .win', { timeout: 8000 }); await page.waitForTimeout(700); await measure(name, '#window .win'); await more(); await page.waitForTimeout(300); await measure(name + ' · раскрыто', '#window .win'); await clear(); };
    await measure('Война · лента', '#warstrip');
    await ev(async () => { const m = await import('./js/war/onboard.js'); localStorage.removeItem('mk.play.war.hints.v1'); m.hint('select'); }); await page.waitForTimeout(300); await measure('Война · подсказка', '#warhint'); await ev(() => { const h = document.querySelector('#warhint'); if (h) h.hidden = true; });
    await window1('Война · «Война!»', E.war_declared);
    await window1('Война · набег', E.raid);
    await window1('Война · враг у границы', E.enemy_near);
    await ev(() => MK.ACT['muster-sign']()); await page.waitForSelector('#window .win--muster'); await page.waitForTimeout(700); await measure('Война · созыв', '#window .win'); await more(); await page.waitForTimeout(300); await measure('Война · созыв · раскрыто', '#window .win'); await clear();
    await ev(() => { MK.ACT.declare({ cb: 'Claim', target: 'cty.gwent' }); }); await page.waitForSelector('.mk-confirm .mforce'); await page.waitForTimeout(500); await measure('Война · «Объявить войну?»', '.mk-confirm .win'); await ev(() => document.querySelector('.mk-confirm [data-no]').click()); await page.waitForTimeout(400);
    await ev((e) => { window.__mus.event = true; window.__mus.show([{ kind: 'event', mode: 'pause', instance: e.instance, title: e.title }]); }, E.event); await page.waitForSelector('.mjoin', { timeout: 8000 }); await page.waitForTimeout(700); await measure('Война · Весть с выбором', 'top'); await ev(() => { window.__mus.event = false; }); await clear();
    await ev((e) => { window.__calm.flush(); window.__mus.show([e]); }, E.occupied); await page.waitForSelector('#musternote', { timeout: 15000 }); await page.waitForTimeout(400); await measure('Война · весть с кнопкой', '#musternote'); await ev(() => MK.ACT['muster-hush']());
    const ids = await ev(() => ({ mine: (MK.st.map.armies.find((a) => a.rel === 'mine') || {}).id, host: (MK.st.map.armies.find((a) => a.host) || {}).id }));
    for (const [name, sheet, id] of [['Война · своё войско', 'army', ids.mine], ['Война · войско врага', 'army', ids.host], ['Война · лист войны', 'war', war.id], ['Война · графство', 'county', 'cty.winchester'], ['Война · графство врага', 'county', 'cty.gwent']]) {
      if (id == null) { R.screens.push({ name, miss: true, bad: 0 }); R.errors.push('нет экрана: ' + name); log('НЕТ ЭКРАНА', name); continue; }
      await ev(([a, b]) => MK.openSheet(a, b), [sheet, id]); await page.waitForTimeout(1000); await more(); await measure(name, '#sheet'); await clear();
    }
    // «Строй» в листе войска: карта выбрана (места «сюда»), отказ ведущего, «О строях» (23 §3.1)
    await ev((i) => MK.openSheet('army', i), ids.mine); await page.waitForSelector('#sheet-body .warr', { timeout: 8000 }); await page.waitForTimeout(600);
    await click('#sheet-body .warr__about', 300); await click('#sheet-body .warr__card', 300); await measure('Война · строй войска, карта выбрана', '#sheet-body .warr');
    if (await click('#sheet-body .warr__put', 900)) await measure('Война · строй войска, ответ ведущего', '#sheet-body .warr');
    await ev(() => { const u = document.querySelector('#sheet-body .warr__undo'); if (u) u.click(); }); await clear();
    // стол: расстановка строем игрока и Круг (образец ответов ведущего)
    for (const [i, name] of [[0, 'расстановка'], [3, 'Круг']]) {
      await ev(async (k) => { const j = await (await fetch('./js/war/line/sample-array.json')).json(), b = j.steps.filter((s) => s.name === 'battles')[k].response[0]; MK.openWindow({ kind: 'line_battle', drv: { battle: b, report: null, live: true, resumed: false, preview: async () => null } }); }, i);
      await page.waitForSelector('#window .ln', { timeout: 8000 }); await page.waitForTimeout(700); await measure('Стол · ' + name, '#window .ln');
      if (i) { await click('#window [data-ln=advice]', 400); await measure('Стол · совет воеводы', '#window .ln'); await click('#window [data-ln=menu]', 400); await measure('Стол · меню «⋯»', '#window .ln-sheet'); }
      else { await click('#window [data-ln=d-keep]', 400); await measure('Стол · расстановка, «Запомнить строй»', '#window .ln'); await click('#window [data-ln=d-about]', 400); await measure('Стол · «О строях»', '#window .ln-sheet'); await click('#window .ln-x', 400); await click('#window [data-ln=d-edit]', 400); await measure('Стол · перестановка', '#window .ln'); }
      await clear();
    }
    // «Поле края» и малые работы: свободная клетка, подтверждение, идёт, готово, «Стройки», клетка с работой на столе
    await ev(() => MK.openSheet('county', 'cty.exeter')); await page.waitForSelector('#sheet .fld', { timeout: 8000 }); await page.waitForTimeout(900); await measure('Поле · лист края', '#sheet');
    await ev(() => document.querySelector('#sheet .fld__tile .fld__plus').closest('.fld__tile').click()); await page.waitForSelector('#window [data-act=field-go]', { timeout: 8000 }); await page.waitForTimeout(700); await measure('Поле · подтверждение', '#window .win'); await more(); await page.waitForTimeout(300); await measure('Поле · подтверждение · раскрыто', '#window .win');
    await ev(() => document.querySelector('#window [data-act=field-go]').click()); await page.waitForTimeout(1200);
    await ev(async () => { const st = await MK.host.advance(1); MK.applyState({ ...st, events: [] }); await MK.openSheet('county', 'cty.exeter'); }); await page.waitForSelector('#sheet .fld__tile.is-run', { timeout: 8000 }); await page.waitForTimeout(900); await measure('Поле · работа идёт', '#sheet');
    await ev(() => document.querySelector('#sheet .fld__tile.is-run').click()); await page.waitForSelector('#window [data-act=field-stop]', { timeout: 8000 }); await page.waitForTimeout(700); await measure('Поле · окно идущей работы', '#window .win'); await clear();
    await ev(() => MK.openSheet('realm', '', 'works')); await page.waitForTimeout(1000); await measure('Поле · «Стройки»', '#sheet'); await clear();
    await ev(async () => { let st; for (let i = 0; i < 60; i++) { st = await MK.host.advance(5); const f = (await MK.host.query('county_sheet', { id: 'cty.exeter' })).field; if (f.tiles.some((t) => t.work)) break; } MK.applyState({ ...st, events: [] }); for (let i = 0; i < 8 && MK.winOpen; i++) MK.ACT['win-close'](); await MK.openSheet('county', 'cty.exeter'); }); await page.waitForSelector('#sheet .fld__tile.is-work', { timeout: 8000 }); await page.waitForTimeout(900); await measure('Поле · работа готова', '#sheet'); await clear();
    await ev(async () => { const c = await MK.host.query('county_sheet', { id: 'cty.dorchester' }); await MK.openSheet('holding', c.holdings[0].id); }); await page.waitForSelector('#sheet .opt__army', { timeout: 8000 }); await page.waitForTimeout(700); await ev(() => document.querySelector('#sheet .opt__army').scrollIntoView({ block: 'center' })); await measure('Поле · «Для войска» в списке построек', '#sheet'); await clear();
    await ev(async () => { const j = await (await fetch('./js/war/line/sample-array.json')).json(), b = j.steps.filter((s) => s.name === 'battles')[3].response[0]; b.tiles[0].work = { id: 'ditch', nameRu: 'Ров через дорогу', art: 'w-ditch' }; b.tiles[0].place = 1; MK.openWindow({ kind: 'line_battle', drv: { battle: b, report: null, live: true, resumed: false, preview: async () => null } }); });
    await page.waitForSelector('#window .ln-tile', { timeout: 8000 }); await page.waitForTimeout(700); await ev(() => document.querySelector('#window .ln-tile').click()); await page.waitForTimeout(500); await measure('Поле · клетка с работой на столе', '#window .ln-sheet:not([hidden])'); await clear();
    await ev((i) => MK.ACT['war-chip']({ army: i }), ids.mine); await page.waitForTimeout(700); await measure('Война · карточка войска', '#armycard');

    const bad = R.bad.length;
    log(`экранов ${R.screens.length}, нечитаемых надписей ${bad}, ошибок консоли ${R.errors.length}`);
    const rep = arg('report', ''); if (rep) fs.writeFileSync(rep, JSON.stringify(R, null, 1));
    await browser.close(); srv.close();
    process.exit(bad || R.errors.length ? 1 : 0);
  } catch (e) { console.error(e); await browser.close(); srv.close(); process.exit(2); }
})();
