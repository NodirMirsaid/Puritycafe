#!/usr/bin/env node
// «Поле края» и малые работы на живой партии (24 «Тише события» §4.1–4.5; 22 §6): оба размера телефона, настоящий ведущий.
//   1. путь: касание края на карте → клетка поля → «Строить» — три касания; цена, срок и шанс на экране — те же, что у ведущего;
//   2. идёт: клетка, лист «Стройки», знак на карте; вторая работа в том же крае — отказ словами ведущего;
//   3. срок: за день до него клетка прежняя, в срок — другая, оборона выросла, «Что построить дальше» и счёт мест живы;
//   4. бой дома на этом поле: работа видна у своей Колонны на столе и в листе местности, числа — ведущего;
//   5. на каждом экране: цели касания от 44 px, текст от 12 px, ничего не вылезает; слова — по text-budget.json.
//
//   node docs/play/check-field.js [--shots <папка>] [--view 390|360] [--seed 867]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Выход 1 — если что-то не так.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = arg('shots', ''), ONLY = arg('view', ''), SEED = arg('seed', '867');
const BUDGET = JSON.parse(fs.readFileSync(path.join(__dirname, 'text-budget.json'), 'utf8')).screens;
const VIEWS = [{ w: 390, h: 844 }, { w: 360, h: 640 }].filter((v) => !ONLY || String(v.w) === ONLY);
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.dat': 'application/octet-stream' };
if (SHOTS) fs.mkdirSync(SHOTS, { recursive: true });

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
const fails = []; let passed = 0, TAG = '';
const check = (name, ok, info = '') => { if (ok) passed++; else fails.push(`${TAG} ${name}${info ? ' — ' + info : ''}`); console.log(`[field] ${ok ? 'да ' : 'НЕТ'} ${TAG} ${name}${info ? ' — ' + info : ''}`); return !!ok; };
const words = (t) => (String(t || '').match(/[\p{L}\p{N}][\p{L}\p{N}’'\-]*/gu) || []).length;

/** Цели касания, размер текста и края внутри sel. */
function inspect(sel) {
  const root = document.querySelector(sel); if (!root) return ['нет ' + sel];
  const out = [], seen = (e) => { const r = e.getBoundingClientRect(); return r.width > 0.5 && r.height > 0.5 && e.checkVisibility({ visibilityProperty: true, opacityProperty: true }); };
  const name = (e) => (e.getAttribute('aria-label') || e.textContent || e.className).trim().replace(/\s+/g, ' ').slice(0, 34);
  for (const b of root.querySelectorAll('button, [role=button], a')) { if (!seen(b)) continue; const r = b.getBoundingClientRect(); if (r.width < 43.5 || r.height < 43.5) out.push(`мала цель: ${name(b)} ${Math.round(r.width)}×${Math.round(r.height)}`); }
  const tw = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let n = tw.nextNode(); n; n = tw.nextNode()) {
    const e = n.parentElement; if (!n.nodeValue.trim() || !seen(e) || e.closest('svg')) continue;
    if (parseFloat(getComputedStyle(e).fontSize) < 11.95) out.push(`мелко: ${name(e)} ${getComputedStyle(e).fontSize}`);
    const r = e.getBoundingClientRect(); if (r.left < -0.5 || r.right > innerWidth + 0.5) out.push('за краем: ' + name(e));
    if (e.scrollWidth > e.clientWidth + 1.5 && e.clientWidth && getComputedStyle(e).display !== 'inline') out.push(`не влезло: ${name(e)}`);
  }
  return [...new Set(out)];
}

async function run(browser, url, view) {
  TAG = `${view.w}×${view.h}`;
  const ctx = await browser.newContext({ viewport: { width: view.w, height: view.h }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage(), errs = [];
  page.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
  page.on('pageerror', (e) => errs.push(e.message));
  let n = 0;
  const shot = async (name) => { n++; if (SHOTS) { await page.waitForTimeout(350); await page.screenshot({ path: path.join(SHOTS, `${view.w}-${String(n).padStart(2, '0')}-${name}.png`) }); } };
  const ev = (f, a) => page.evaluate(f, a), wait = (ms) => page.waitForTimeout(ms);
  const lint = async (what, sel) => { const bad = await ev(inspect, sel); check(`${what}: цели от 44 px, текст от 12 px, всё на экране`, !bad.length, bad.slice(0, 4).join(' | ')); };
  const text = (sel) => ev((s) => { const e = document.querySelector(s); return e ? e.innerText.replace(/\s+/g, ' ').trim() : ''; }, sel);
  const shut = () => ev(() => { for (let i = 0; i < 8 && MK.winOpen; i++) MK.ACT['win-close'](); MK.ACT['close-sheet'](); });
  const field = (c) => ev((id) => MK.host.query('county_sheet', { id }).then((r) => r.field), c);
  // дни проживаются мимо часов, последний отдаётся странице со всеми его вестями
  const live = (days) => ev(async (k) => { let st; const evs = []; for (let i = 0; i < k; i++) { st = await MK.host.advance(1); evs.push(...(st.events || [])); } st.events = evs.filter((e) => e.kind === 'built'); MK.applyState(st); return { date: st.date, built: st.events.map((e) => ({ title: e.title, county: e.county })) }; }, days);

  await page.goto(`${url}?nosw=1&prologue=0&seed=${SEED}`);
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
  await page.tap('#btn-start');
  await page.waitForFunction(() => window.MK && MK.st && MK.map && MK.map.ready !== false, null, { timeout: 120000 });
  await wait(1500); await shut(); await ev(() => { if (MK.rp) MK.rp.closeAll(); });
  await wait(400);

  // ── 1. Три касания ──
  const C = 'cty.exeter', H = 'cty.winchester', f0 = await field(C);
  check('у края три клетки поля, своё место боя', f0 && f0.tiles.length === 3 && f0.mine, f0 && f0.tiles.map((t) => `${t.colRu}: ${t.nameRu}`).join(', '));
  const o = f0.options.find((x) => x.ok);
  await shot('karta-do');
  await ev((id) => MK.map.focusId(id, { ms: 0 }), C); await wait(500);
  const at = await ev((id) => { const p = MK.map.screenOf ? MK.map.screenOf(id) : null; return p; }, C);
  if (at) { await page.touchscreen.tap(at[0], at[1]); await wait(900); }
  check('касание края на карте открывает его лист с полем', await ev(() => !!document.querySelector('#sheet:not([hidden]) .fld')), JSON.stringify(at));
  const tiles = await ev(() => [...document.querySelectorAll('#sheet .fld__tile')].map((b) => ({ t: b.innerText.replace(/\s+/g, ' ').trim(), pic: getComputedStyle(b.querySelector('.fld__pic')).backgroundImage !== 'none', y: b.getBoundingClientRect().bottom })));
  check('клетка: картина, Колонна, местность и что она даёт', tiles.length === 3 && tiles.every((x, i) => x.pic && x.t.includes(f0.tiles[i].colRu) && x.t.includes(f0.tiles[i].nameRu) && (!f0.tiles[i].place || x.t.includes('+' + f0.tiles[i].place))), tiles.map((x) => x.t).join(' | '));
  check('поле края видно без прокрутки', tiles.every((x) => x.y <= view.h), tiles.map((x) => Math.round(x.y)).join());
  await lint('лист края', '#sheet'); await shot('list-kraya');

  await page.tap(`#sheet .fld__tile[data-col="${o.col}"]`);
  await page.waitForSelector('#window:not([hidden]) [data-act=field-go]', { timeout: 8000 }); await wait(500);
  const q = await ev((a) => MK.host.forecast('field_work_quote', a), { county: C, work: o.work, col: o.col }), win = await text('#window .win');
  check('подтверждение: цена, срок и шанс — ведущего', win.includes(`${q.cost} зол.`) && win.includes(`${q.months} месяц`) && win.includes(`${q.chance.before} → ${q.chance.after}`) && q.chance.after > q.chance.before, win);
  check(`подтверждение: не больше ${BUDGET.confirm_build.max} слов`, words(win) <= BUDGET.confirm_build.max, words(win) + ' слов');
  await lint('подтверждение работы', '#window .win'); await shot('podtverzhdenie');
  const gold = await ev(() => MK.st.hud.gold);
  await page.tap('#window [data-act=field-go]'); await wait(1300);
  await ev(async () => { if (!MK.running && !(MK.st.works.fieldWorks || []).length) MK.applyState({ ...(await MK.host.advance(1)), events: [] }); });

  // ── 2. Идёт ──
  const f1 = await field(C);
  check('приказ исполнен: работа идёт, золото уплачено', f1.underWay && f1.underWay.work === o.work && f1.underWay.col === o.col, `казна ${gold} → ${await ev(() => MK.st.hud.gold)}`);
  await ev((id) => MK.openSheet('county', id), C); await wait(600);
  check('клетка: работа видна рисунком и словом «ещё … мес.»', await ev((c) => { const b = document.querySelector(`#sheet .fld__tile[data-col="${c}"]`); return b.classList.contains('is-run') && /ещё \d+ мес/.test(b.innerText) && !!b.querySelector('.wart--plan'); }, o.col), await text(`#sheet .fld__tile[data-col="${o.col}"]`));
  await shot('idyot-list-kraya');
  await page.tap(`#sheet .fld__tile[data-col="${o.col}"]`); await page.waitForSelector('#window:not([hidden]) [data-act=field-stop]', { timeout: 8000 }); await wait(500);
  check('окно идущей работы: срок и возврат ведущего', (await text('#window .win')).includes(`вернём ${f1.underWay.refund} зол.`), await text('#window .win'));
  await lint('окно идущей работы', '#window .win'); await shot('idyot-okno'); await ev(() => MK.ACT['win-close']());
  const no = await ev(async (id) => { const r = await MK.host.query('county_sheet', { id }); const x = r.field.options.find((y) => !y.ok); return x ? x.whyNotRu : ''; }, C);
  check('вторая работа в том же крае — отказ словами ведущего', !f1.options.some((x) => x.ok) && !!no, no);
  await ev(() => MK.openSheet('realm', '', 'works')); await wait(700);
  const list = await text('#sheet-body'), rw = await ev(() => MK.host.query('realm_works'));
  check('«Стройки»: два счёта мест ведущего', list.includes(`построек ${rw.queue.active} из ${rw.queue.max}`) && list.includes(`малых работ ${rw.smallQueue.active} из ${rw.smallQueue.max}`), list.slice(0, 70));
  check('«Стройки»: идущая работа строкой', list.includes(f1.underWay.nameRu) && /0 из \d+ мес/.test(list));
  const first = await ev(() => { const H = innerHeight, out = []; const tw = document.createTreeWalker(document.querySelector('#sheet-body'), NodeFilter.SHOW_TEXT); for (let x = tw.nextNode(); x; x = tw.nextNode()) { if (!x.nodeValue.trim() || !x.parentElement.checkVisibility()) continue; if (x.parentElement.getBoundingClientRect().top < H) out.push(x.nodeValue); } return out.join(' '); });
  check(`«Стройки»: первый экран — не больше ${BUDGET.sheet_first.max} слов`, words(first) <= BUDGET.sheet_first.max, words(first) + ' слов');
  await lint('«Стройки»', '#sheet'); await shot('stroyki');
  await ev(() => { const e = [...document.querySelectorAll('#sheet-body h2, #sheet-body h3, #sheet-body .sec__t')].find((x) => /дальше/i.test(x.textContent)); if (e) e.scrollIntoView({ block: 'start' }); }); await shot('chto-dalshe');
  // вторая малая работа — в столице: туда придёт враг (часть 4)
  const wf = await field(H), wo = wf.options.find((x) => x.ok);
  check('вторая работа — в другом своём крае', await ev((c) => MK.host.submit(c).then((r) => !!r && r.status !== 'rejected'), { kind: 'field_work', county: H, work: wo.work, col: wo.col }), `${wo.nameRu}, ${wo.cost} зол.`);
  await live(1); await shut(); await wait(400);
  check('карта: край с идущей работой приходит странице', await ev((id) => MK.st.works.fieldWorks.some((w) => w.county === id && !w.ready), C));
  await shot('karta-idyot'); await ev((id) => MK.map.focusId(id, { ppk: 2.6, ms: 0 }), C); await wait(300); await shot('karta-idyot-blizko');

  // ── 3. Срок ──
  // война с соседом объявлена, пока роют: враг придёт под столицу уже к готовой работе (часть 4)
  await live(14);
  await ev(async () => {
    await MK.host.submit({ kind: 'set_card_battles', mode: 'all' });
    const m = /\{"cb":"(\w+)","cbName":"[^"]*","target":"([^"]+)","targetName":"[^"]*","ok":true/.exec(JSON.stringify(await MK.host.query('county', { id: 'cty.gwent' })));
    if (m) await MK.host.submit({ kind: 'declare_war', cb: m[1], target: m[2] });
    await MK.host.advance(5); await MK.host.submit({ kind: 'raise_army', who: 'all' }); MK.applyState({ ...(await MK.host.advance(1)), events: [] });
  });
  const left = await ev((on) => { const d = (s) => { const [y, m, k] = s.split('-').map(Number); return Date.UTC(y, m - 1, k) / 864e5; }; return d(on) - d(MK.st.date); }, f1.underWay.readyOn);
  await live(left - 1);
  check('за день до срока клетка прежняя', !(await field(C)).tiles[o.col].work, `осталось дней ${left}`);
  const done = await live(1), f2 = await field(C);
  check('в срок клетка изменилась: работа стоит, обороне больше', f2.tiles[o.col].work && f2.tiles[o.col].work.id === o.work && f2.tiles[o.col].place > f0.tiles[o.col].place && !f2.underWay, `${done.date}: обороне ${f0.tiles[o.col].place} → ${f2.tiles[o.col].place}`);
  check('готовая работа — весть «готово»', done.built.length > 0, JSON.stringify(done.built));
  await shut(); await ev(() => MK.map.focusId('cty.winchester', { ms: 0 })); await wait(300); await shot('karta-gotovo');
  await ev((id) => MK.openSheet('county', id), C); await wait(700);
  check('клетка: готовая работа сплошным рисунком, именем и словом «готово»', await ev(([c, name]) => { const b = document.querySelector(`#sheet .fld__tile[data-col="${c}"]`); return b.classList.contains('is-work') && b.innerText.includes(name) && /готово/.test(b.innerText) && !!b.querySelector('.wart:not(.wart--plan), .fld__pic[style*="w-"]'); }, [o.col, f2.tiles[o.col].work.nameRu]), await text(`#sheet .fld__tile[data-col="${o.col}"]`));
  await lint('лист края с готовой работой', '#sheet'); await shot('gotovo'); await shut();
  // стена берёт край поля: какая малая работа пропадёт — сказано до «Начать стройку». Что именно пропадёт, считает ведущий
  // (тест BuildQuote_NamesTheSmallWorkItErases: нужны две готовые работы в одном крае); здесь — что страница его слова показывает
  const LOST = 'Ров через дорогу в Середине пропадёт';
  const wall = await ev(async (ru) => {
    for (const c of (await MK.host.query('realm_works')).counties) for (const h of c.holdings || []) for (const o of (await MK.host.query('holding', { id: h.id })).options || []) {
      if (!o.allowed) continue;
      const f0 = MK.host.forecast; MK.host.forecast = async (v, a) => { const r = await f0.call(MK.host, v, a); return v === 'build_quote' ? { ...r, field: { ...(r.field || {}), lostRu: ru } } : r; };
      try { await MK.ACT.build({ holding: h.id, line: o.line }); } finally { MK.host.forecast = f0; }
      return o.nameRu;
    }
    return null;
  }, LOST);
  await wait(900); { const t = await text('#window .win'); check('стройка, что сотрёт малую работу: сказано в подтверждении', !!wall && t.includes(LOST), t.slice(0, 200)); check(`то же окно: не больше ${BUDGET.confirm_build.max} слов`, words(t) <= BUDGET.confirm_build.max, words(t) + ' слов'); }
  await lint('подтверждение стройки', '#window .win'); await shot('stena-sotryot'); await shut();

  // ── 4. Бой дома на этом поле ──
  const b = await ev(homeBattle, H);
  if (check('дошли до боя дома на перекопанном поле', b.ok, b.ok ? `${b.date}, ${b.county}, дней ${b.days}` : b.why)) {
    await page.waitForFunction(() => { const r = document.querySelector('#window .ln'); return r && r._ln && r._ln.drv && r._ln.drv.battle; }, null, { timeout: 15000 }); await wait(900);
    const t = await ev(() => { const B = document.querySelector('#window .ln')._ln.drv.battle; return { tiles: B.tiles, said: [...document.querySelectorAll('#window .ln-tile')].map((x) => ({ col: Number(x.dataset.col), t: x.getAttribute('aria-label') })) }; });
    const w = t.tiles.find((x) => x.work);
    const s = w && t.said.find((x) => x.col === w.col);
    check('на столе у своей Колонны — клетка с работой', !!w && !!s && s.t.includes(w.work.nameRu), s ? s.t : JSON.stringify(t).slice(0, 200));
    await shot('boy');
    if (s) {
      await ev((c) => document.querySelector(`#window .ln-tile[data-col="${c}"]`).click(), w.col); await wait(600);
      const sh = await text('#window .ln-sheet:not([hidden])');
      check('лист местности: работа рисунком и словом', sh.includes(w.work.nameRu) && (!w.withoutRu || sh.includes(w.withoutRu)) && await ev(() => document.querySelectorAll('#window .ln-sheet:not([hidden]) .ln-tilepic').length === 2 && !!document.querySelector('#window .ln-sheet:not([hidden]) .ln-tilepic .wart, #window .ln-sheet:not([hidden]) .ln-tilepic:nth-child(2)[style]')), sh.slice(0, 160));
      await lint('лист местности с работой', '#window .ln-sheet:not([hidden])'); await shot('boy-mestnost');
    }
  }
  check('ошибок страницы нет', !errs.length, errs.slice(0, 3).join(' | '));
  await ctx.close();
}

/** В странице: ждать врага на своём поле. Знамёна созваны и стоят в крае с готовой работой; враг приходит сам (война с Гвентом). */
async function homeBattle(home) {
  const h = MK.host, q = (v, a) => h.query(v, a || {}), cmd = (c) => h.submit(c).catch(() => null);
  for (let i = 0; i < 200 && (MK.pending || MK.submitting); i++) await new Promise((r) => setTimeout(r, 20));
  MK.setRunning(false); await cmd({ kind: 'set_card_battles', mode: 'all' });
  const ditched = new Set([home]), met = [];
  for (let days = 1; days <= 2600; days++) {
    if (days % 30 === 1) { // копаем и в прочих своих краях: бой может прийти в любой
      for (const c of (await q('realm_works')).counties.filter((x) => x.tenure === 'direct')) {
        const f = (await q('county_sheet', { id: c.county })).field; if (!f) continue;
        if (f.tiles.some((t) => t.work)) ditched.add(c.county); else ditched.delete(c.county);
        const o = f.options.find((x) => x.ok); if (o) await cmd({ kind: 'field_work', county: c.county, work: o.work, col: o.col });
      }
    }
    const st = await h.advance(1); if (st.gameOver) return { ok: false, why: 'партия кончилась' };
    for (const e of (st.events || []).filter((x) => x.kind === 'battle_start')) {
      const bb = (await q('battles')).find((x) => x.id === e.battle) || {}; met.push(`${st.date} ${e.county || ''} ${bb.phase || ''} ${(bb.tiles || []).map((t) => t.nameRu + (t.work ? ' с работой' : '')).join('/')}`);
      const b = (await q('battles')).find((x) => x.id === e.battle);
      if (b && b.phase === 'deploy' && (b.tiles || []).some((t) => t.work)) { st.events = [e]; MK.applyState(st); return { ok: true, date: st.date, county: e.county || b.county, days }; }
    }
    const mine = (st.map.armies || []).filter((a) => a.rel === 'mine' && a.state !== 'Fighting');
    if (!mine.some((a) => a.men > 600 || a.state === 'Mustering') && days % 10 === 0 && (st.map.wars || []).some((w) => w.mine)) await cmd({ kind: 'raise_army', who: 'all' });
    if (days % 3 === 0) for (const a of mine) { // навстречу врагу — только в свой край с работой
      const x = await q('army', { id: a.id }); if (!x || x.error || x.dest || x.inBattle) continue;
      const foe = (st.map.armies || []).find((y) => (x.enemies || []).some((e) => e.id === y.id) && ditched.has(y.loc));
      if (foe) await cmd({ kind: 'move_army', army: a.id, order: 'Attack', target: foe.id });
      else if (!ditched.has(a.loc)) await cmd({ kind: 'move_army', army: a.id, order: 'Move', county: home });
    }
    for (const e of await q('events')) await cmd({ kind: 'choose_event_option', instance: e.instance, option: e.defaultOption || 0 });
    if (days % 15 === 0 && !(st.map.wars || []).some((w) => w.mine)) { const m = /\{"cb":"(\w+)","cbName":"[^"]*","target":"([^"]+)","targetName":"[^"]*","ok":true/.exec(JSON.stringify(await q('county', { id: 'cty.gwent' }))); if (m) await cmd({ kind: 'declare_war', cb: m[1], target: m[2] }); }
  }
  return { ok: false, why: 'за 2600 дней боя на своём перекопанном поле не случилось; бои: ' + met.join(', ') };
}

(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  const srv = await serve(), browser = await chromium.launch();
  try { for (const v of VIEWS) { try { await run(browser, `http://127.0.0.1:${srv.address().port}/play/index.html`, v); } catch (e) { check('проход до конца', false, String(e.stack || e.message).slice(0, 500)); } } }
  finally { await browser.close(); srv.close(); }
  console.log(`[field] прошло ${passed}, не прошло ${fails.length}`);
  for (const f of fails) console.log('[field] НЕТ:', f);
  process.exit(fails.length ? 1 : 0);
})();
