#!/usr/bin/env node
// Проверка ролевого отыгрыша в живой игре (поток rp/integ, 18 §13): headless Chromium 390×844, касания.
// Старт → «Ваш правитель» → Зарок → три года на скорости 4 с ответами на Вести через окно разговора → листы, три действия,
// замысел → перемотка до смерти Этельреда → «Теперь вы — …» → Зарок наследника → игра наследником. Ноль ошибок консоли.
//
//   node docs/play/check-rp-integ.js [--shots docs/dev/screens/rp-integ] [--years 3] [--max-death-year 940] [--report out.json]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Корень сайта — docs/.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = path.resolve(arg('shots', path.join(DOCS, 'dev', 'screens', 'rp-integ')));
const YEARS = Number(arg('years', '3'));
const MAX_DEATH_YEAR = Number(arg('max-death-year', '940'));
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.dat': 'application/octet-stream', '.txt': 'text/plain' };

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

const log = (...a) => console.log('[rp-integ]', ...a);
const R = { steps: [], checks: {}, events: [], toasts: 0, errors: [], shots: [] };

(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  for (const f of fs.readdirSync(SHOTS)) if (/\.(png|jpg)$/.test(f)) fs.unlinkSync(path.join(SHOTS, f));
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  // Слой, который закрывается (160 мс анимации), уже не в счёт.
  await page.addInitScript(() => { window.__q = (s) => [...document.querySelectorAll(s)].find((e) => !e.closest('.is-closing')) || null; });
  page.on('console', (m) => { if (m.type() === 'error') { R.errors.push('console: ' + m.text()); log('ОШИБКА консоли:', m.text()); } });
  page.on('pageerror', (e) => { R.errors.push('pageerror: ' + (e.stack || e.message)); log('ОШИБКА страницы:', e.message); });
  page.on('requestfailed', (r) => R.errors.push('requestfailed: ' + r.url()));

  let n = 0;
  const shot = async (name) => {
    await page.waitForTimeout(450);
    const f = path.join(SHOTS, String(++n).padStart(2, '0') + '-' + name + '.jpg');
    await page.screenshot({ path: f, type: 'jpeg', quality: 82, scale: 'css' });
    R.shots.push(path.basename(f));
  };
  const step = (s) => { R.steps.push(s); log(s); };
  const check = (k, ok) => { R.checks[k] = !!ok; log('проверка', k, ok ? 'да' : 'НЕТ'); };
  const ev = (f, a) => page.evaluate(f, a);
  const tap = async (sel) => { const ok = await ev((s) => { const b = __q(s); if (!b || b.disabled) return false; b.click(); return true; }, sel); await page.waitForTimeout(500); return ok; };
  const has = (sel) => ev((s) => !!__q(s), sel);
  const year = () => ev(() => { const d = String(MK.st.date || ''); const m = /^(\d{3,4})-/.exec(d); return m ? Number(m[1]) : Number((/(\d{3,4})/.exec(MK.st.dateText || '') || [0, 0])[1]); });
  const scrollTo = (sel) => ev((s) => { const el = __q(s); if (el) el.scrollIntoView({ block: 'center' }); return !!el; }, sel);
  const topLayer = () => ev(() => { const ls = document.querySelectorAll('[data-screen]'); return ls.length ? ls[ls.length - 1].dataset.screen : null; });
  const closeRp = async () => { await ev(() => MK.rp && MK.rp.closeAll()); await page.waitForTimeout(250); };

  // Ответ на Весть через окно разговора S13R: варианты чередуются — «в нраве», «против нрава», без печати.
  let answered = 0;
  const PLAN = ['is-in', 'is-against', 'is-in', 'is-plain', 'is-in', 'is-against'];
  async function answerEvent({ shots = false } = {}) {
    const info = await ev(() => {
      const p = __q('[data-screen=S13R]');
      if (!p) return null;
      const opts = [...p.querySelectorAll('.rp-opt')];
      return {
        title: (p.querySelector('.rp-event__title') || {}).textContent,
        kicker: (p.querySelector('.rp-event__kicker') || {}).textContent,
        actors: [...p.querySelectorAll('.rp-cast__who')].map((w) => (w.querySelector('b') || w.querySelector('[aria-label]') || w).textContent || (w.querySelector('[aria-label]') || w).getAttribute('aria-label') || ''),
        reply: (p.querySelector('.rp-reply') || {}).textContent || null,
        options: opts.map((o) => ({ label: (o.querySelector('.rp-opt__label') || {}).textContent, cls: o.className.replace('rp-opt', '').trim(), voices: o.querySelectorAll('.rp-opt__voice').length, seal: !!o.querySelector('.rp-opt__seal *') })),
        braces: /\{[a-e]\}/.test(p.textContent),
        undef: /undefined|null|NaN/.test(p.textContent),
      };
    });
    if (!info) return false;
    R.events.push(info);
    if (shots) { await shot('event-' + answered + '-window'); await scrollTo('[data-screen=S13R] .rp-opts'); await shot('event-' + answered + '-options'); }
    const want = PLAN[answered % PLAN.length];
    const picked = await ev((w) => {
      const p = __q('[data-screen=S13R]');
      const b = p.querySelector('.rp-opt.' + w + ':not([disabled])') || p.querySelector('.rp-opt:not([disabled])');
      if (!b) return null;
      b.click();
      return (b.querySelector('.rp-opt__label') || {}).textContent;
    }, want);
    answered++;
    for (let i = 0; i < 40 && !(await has('[data-screen=S13R] .rp-after:not([hidden]) .mk-btn--primary')); i++) await page.waitForTimeout(100);
    info.picked = picked;
    info.after = await ev(() => { const a = __q('[data-screen=S13R] .rp-after'); return a && !a.hidden ? a.textContent.slice(0, 300) : null; });
    if (shots) { await scrollTo('[data-screen=S13R] .rp-after'); await shot('event-' + (answered - 1) + '-after'); }
    if (!(await tap('[data-screen=S13R] .rp-after:not([hidden]) .mk-btn--primary'))) {
      log('Весть без «Дальше»:', info.title, '→', picked, JSON.stringify(await ev(() => [...document.querySelectorAll('.toast, .mk-toast')].map((t) => t.textContent).slice(0, 3))));
      await ev(() => MK.resolveNow());
      await page.waitForTimeout(400);
    }
    return true;
  }

  // Прочие окна игры (война, набег, битва…) решаются как в check.js: данные по умолчанию.
  async function settleWindows(eventShots) {
    for (let k = 0; k < 40; k++) {
      if (await has('[data-screen=S13R]')) { await answerEvent({ shots: eventShots && answered < 4 }); continue; }
      if (await has('[data-screen=S22]')) return 'who-now';
      const kind = await ev(() => (MK.winOpen && !__q('#window').hidden ? __q('#window').dataset.kind : null));
      if (!kind) {
        // Весть открывается асинхронно: пока окно игры занято (winOpen), ролевые слои не трогаем.
        const st = await ev(() => ({ win: MK.winOpen, rp: MK.rpOpen }));
        if (st.win) { await page.waitForTimeout(200); continue; }
        if (st.rp) { await closeRp(); continue; }
        return null;
      }
      if (kind === 'death' && (await has('#window [data-act=rp-succeed]'))) return 'death';
      await ev(() => {
        const box = __q('#window');
        const b = box.querySelector('[data-auto]:not([disabled])') || box.querySelector('.mk-option:not([disabled])') || box.querySelector('.mk-btn--primary:not([disabled])') || box.querySelector('[data-act=win-close]') || box.querySelector('button:not([disabled])');
        if (b) b.click();
      });
      await page.waitForTimeout(300);
    }
    return null;
  }

  async function play(untilYear, { speed = 4, turbo = false, eventShots = false, stopOnDeath = true, maxMs = 600000 } = {}) {
    const t0 = Date.now();
    let tlog = t0;
    await ev(([s, t]) => { MK.setSpeed(s); MK.turbo = t; MK.turboBatch = 30; }, [speed, turbo]);
    for (;;) {
      if (Date.now() - tlog > 15000) {
        tlog = Date.now();
        log('…', JSON.stringify(await ev(() => ({ date: MK.st.dateText, running: MK.running, win: MK.winOpen, rp: MK.rpOpen, kind: (__q('#window') || {}).dataset ? __q('#window').dataset.kind : null,
          hidden: __q('#window').hidden, page: MK.rpEventPage ? (MK.rpEventPage.isConnected ? 'in' : 'detached') : 'none', cur: MK.winCur && MK.winCur.instance, queue: (MK.windows || []).length, layers: [...document.querySelectorAll('.rp-layer')].map((l) => l.dataset.rp + (l.classList.contains('is-closing') ? '×' : '')) }))));
      }
      const w = await settleWindows(eventShots);
      if (w && stopOnDeath) { await ev(() => MK.setRunning(false)); return w; }
      if ((await year()) >= untilYear) { await ev(() => MK.setRunning(false)); return 'year'; }
      if (await ev(() => MK.st.gameOver)) return 'over';
      if (Date.now() - t0 > maxMs) { await ev(() => MK.setRunning(false)); return 'timeout'; }
      if (!(await ev(() => MK.running || MK.winOpen || MK.rpOpen))) await ev(() => MK.setRunning(true));
      await page.waitForTimeout(200);
    }
  }

  // ── Старт ──────────────────────────────────────────────────────────────
  await page.goto(url);
  await ev(() => localStorage.clear());
  await page.reload();
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
  await page.click('#btn-start');
  await page.waitForFunction(() => window.MK && MK.st && MK.map && MK.winOpen, null, { timeout: 120000 });
  await page.waitForTimeout(1500);
  check('rp_layer_live', await ev(() => !!MK.rp && MK.rp.available && MK.rp.mode === 'live'));
  await shot('start-intro-window');
  step('Старт: окно вступления, кнопка ведёт к «Ваш правитель»');
  check('intro_button', await tap('#window [data-act=rp-intro]'));
  await page.waitForSelector('[data-screen=S23-start]', { timeout: 15000 });
  await page.waitForTimeout(800);
  await shot('your-ruler');
  check('intro_traits', (await ev(() => document.querySelectorAll('[data-screen=S23-start] .rp-tcard').length)) >= 3);
  await tap('[data-screen=S23-start] .rp-tcard');
  await shot('your-ruler-trait-tip');
  await ev(() => MK.rp.closeTop());
  await page.waitForTimeout(300);
  await scrollTo('[data-screen=S23-start] .rp-intro__interp');
  await shot('your-ruler-interpretation');
  await tap('[data-screen=S23-start] .rp-intro__foot .mk-btn--primary');
  await page.waitForSelector('[data-screen=S23]', { timeout: 15000 });
  await shot('vow-offer');
  const vowName = await ev(() => { const v = __q('[data-screen=S23] .rp-vow.is-chronicle') || __q('[data-screen=S23] .rp-vow'); v.click(); return v.querySelector('.rp-vow__name').textContent; });
  await page.waitForTimeout(300);
  await shot('vow-chosen');
  await tap('[data-screen=S23] .rp-vowpage__foot .mk-btn--primary');
  await page.waitForTimeout(800);
  step('Зарок дан: ' + vowName);
  await ev(() => { if (MK.winOpen && !__q('#window').hidden) { const b = __q('#window [data-act=win-close]'); if (b) b.click(); } });
  await page.waitForTimeout(1200);
  await shot('hud-portrait-circle');
  check('hud_portrait', await ev(() => !__q('#hud-me').hidden && !!__q('#hud-me svg, #hud-me img')));
  check('hud_circle', await ev(() => document.querySelectorAll('#hud-circle .rp-circle__p').length > 0));

  // ── Три года на скорости 4: Вести через окно разговора ─────────────────
  const y0 = await year();
  const firstEventAt = Date.now();
  const r1 = await play(y0 + YEARS, { speed: 4, eventShots: true });
  step(`Сыграно до ${await year()} (${r1}), Вестей отвечено ${answered}`);
  check('vow_taken', await ev(async () => { const c = await MK.rp.api.query('rp.character', {}); return !!(c.vow && c.vow.nameRu); }));
  check('first_personal_event', R.events.length > 0 && !!R.events[0].title);
  check('events_answered', answered >= 6);
  check('events_have_actors', R.events.filter((e) => e.actors.length >= 2).length >= Math.ceil(R.events.length / 2));
  // У каждого варианта — печать (нрава или номерная); нрав правителя говорит хотя бы в трёх Вестях из четырёх.
  check('events_seals_everywhere', R.events.every((e) => e.options.every((o) => o.seal)) && R.events.filter((e) => e.options.some((o) => o.cls !== 'is-plain')).length >= Math.ceil(R.events.length * 0.75));
  check('events_no_placeholders', R.events.every((e) => !e.braces && !e.undef));
  log('первая Весть:', R.events[0] && R.events[0].title, '·', R.events[0] && R.events[0].kicker, `(${Math.round((Date.now() - firstEventAt) / 1000)} с)`);

  // ── Листы: свой, чужой, разбор расположения ────────────────────────────
  await closeRp();
  await tap('#hud-me');
  await page.waitForSelector('[data-screen=S9R]', { timeout: 10000 });
  await shot('sheet-self');
  await scrollTo('[data-screen=S9R] .rp-vowcard');
  await shot('sheet-self-vow');
  await closeRp();
  const circle = await ev(() => [...document.querySelectorAll('#hud-circle .rp-circle__p')].map((b) => b.getAttribute('aria-label')));
  step('Круг короля: ' + circle.join(' | '));
  await tap('#hud-circle .rp-circle__p');
  await page.waitForSelector('[data-screen=S9R]', { timeout: 10000 });
  await shot('sheet-other');
  check('sheet_other_opinion', await has('[data-screen=S9R] .rp-hero__op'));
  await tap('[data-screen=S9R] .rp-hero__op button, [data-screen=S9R] .rp-hero__op .rp-op');
  await page.waitForTimeout(500);
  await shot('opinion-why');
  check('opinion_reasons', await has('.rp-why__list li'));
  await ev(() => MK.rp.closeTop());
  await page.waitForTimeout(300);
  await scrollTo('[data-screen=S9R] .rp-reasons');
  await shot('sheet-other-reasons');

  // ── Три действия ───────────────────────────────────────────────────────
  const done = [];
  const targets = await ev(() => [...document.querySelectorAll('#hud-circle .rp-circle__p')].length);
  for (let t = 0; t < Math.max(1, targets) && done.length < 3; t++) {
    await closeRp();
    await ev((i) => document.querySelectorAll('#hud-circle .rp-circle__p')[i].click(), t);
    await page.waitForSelector('[data-screen=S9R]', { timeout: 10000 });
    await tap('[data-screen=S9R] .rp-bar__main');
    await page.waitForSelector('[data-screen=S19]', { timeout: 10000 });
    await page.waitForTimeout(600);
    if (t === 0) await shot('actions');
    for (let k = 0; k < 4 && done.length < 3; k++) {
      const label = await ev((skip) => {
        const rows = [...document.querySelectorAll('[data-screen=S19] .rp-act:not(.is-off)')].filter((r) => !skip.includes(r.querySelector('.rp-act__name').textContent));
        const pick = rows.find((r) => !r.querySelector('.rp-verdict.is-no')) || null;
        if (!pick) return null;
        pick.click();
        return pick.querySelector('.rp-act__name').textContent;
      }, done);
      if (!label) break;
      await page.waitForSelector('[data-screen=S4-rp]', { timeout: 10000 });
      if (done.length === 0) await shot('action-confirm');
      const before = await ev(() => MK.rp.api.query('rp.character', {}).then((c) => JSON.stringify(c.candle)));
      await tap('[data-screen=S4-rp] .rp-conf__foot .mk-btn:first-child');
      await page.waitForTimeout(500);
      const rejected = await has('[data-screen=S4-rp]');
      if (rejected) { await ev(() => MK.rp.closeTop()); continue; }
      done.push(label);
      step('Действие: ' + label + ' (свеча до: ' + before + ')');
    }
  }
  check('three_interactions', done.length >= 3);
  await closeRp();

  // ── Замысел ────────────────────────────────────────────────────────────
  let schemeStarted = false;
  for (let t = 0; t < Math.max(1, targets) && !schemeStarted; t++) {
    await closeRp();
    await ev((i) => document.querySelectorAll('#hud-circle .rp-circle__p')[i].click(), t);
    await page.waitForSelector('[data-screen=S9R]', { timeout: 10000 });
    await tap('[data-screen=S9R] .rp-bar__main');
    await page.waitForSelector('[data-screen=S19]', { timeout: 10000 });
    await page.waitForTimeout(500);
    const tabOk = await ev(() => { const tb = [...document.querySelectorAll('[data-screen=S19] .mk-tab')].find((b) => /Замыслы|Тайное/.test(b.textContent)); if (tb) tb.click(); return !!tb; });
    if (!tabOk) continue;
    await page.waitForTimeout(400);
    if (t === 0 || !schemeStarted) await shot('actions-schemes-tab');
    const ok = await ev(() => { const r = __q('[data-screen=S19] .rp-act:not(.is-off)'); if (r) r.click(); return !!r; });
    if (!ok) continue;
    await page.waitForSelector('[data-screen=S4-rp]', { timeout: 10000 });
    await shot('scheme-confirm');
    await tap('[data-screen=S4-rp] .rp-conf__foot .mk-btn:first-child');
    if (await has('[data-screen=S4-rp]')) continue; // отказ — другой человек
    // приказы исполняются с ходом времени: пустить часы на пару дней
    await closeRp();
    await ev(() => { MK.setSpeed(1); MK.setRunning(true); });
    await page.waitForTimeout(1500);
    await ev(() => MK.setRunning(false));
    await settleWindows(false);
    schemeStarted = await ev(async () => { const s = await MK.rp.api.query('rp.schemes', {}); return (s.mine || []).length > 0; });
    break;
  }
  check('scheme_started', schemeStarted);
  await closeRp();
  await tap('#hud-me');
  await page.waitForSelector('[data-screen=S9R]', { timeout: 10000 });
  await tap('[data-screen=S9R] .rp-bar .mk-btn--gilded:nth-child(2)');
  await page.waitForSelector('[data-screen=S21]', { timeout: 10000 });
  await shot('schemes');
  await closeRp();
  await tap('#hud-me');
  await page.waitForSelector('[data-screen=S9R]', { timeout: 10000 });
  await tap('[data-screen=S9R] .rp-bar .mk-btn--gilded:nth-child(1)');
  await page.waitForTimeout(900);
  await shot('web');
  await closeRp();
  await ev(() => MK.rp.openAnnals());
  await page.waitForTimeout(900);
  await shot('annals');
  await closeRp();

  // ── Расположение с причиной в списках: вассалы и Дума (18 §13) ───────────
  await tap('[data-act=belt][data-sheet=realm]');
  await page.waitForSelector('#sheet[data-kind=realm]', { timeout: 10000 });
  await tap('#sheet [data-act=tab][data-tab=vassals]');
  await page.waitForTimeout(700);
  const vassalOps = await ev(() => document.querySelectorAll('#sheet-body .mrow .rp-op').length);
  await shot('realm-vassals-opinion');
  await ev(() => MK.openSheet('realm', 'council')); // прежний адрес: Витан теперь во Дворе
  await page.waitForTimeout(700);
  const seatOps = await ev(() => document.querySelectorAll('#sheet-body .seat__op .rp-op').length);
  await shot('council-opinion');
  step(`Расположение в списках: вассалов ${vassalOps}, мест Думы ${seatOps}`);
  check('lists_show_opinion', vassalOps + seatOps > 0);
  await tap('[data-act=close-sheet]');

  // ── Перемотка до смерти Этельреда ──────────────────────────────────────
  const ruler0 = await ev(() => MK.st.player);
  const r2 = await play(MAX_DEATH_YEAR, { speed: 5, turbo: true, stopOnDeath: true, maxMs: 900000 });
  const deathYear = await year();
  step(`Перемотка: ${r2} в ${deathYear}`);
  check('ruler_died', r2 === 'death' || r2 === 'who-now');
  if (r2 === 'death') {
    await ev(() => { const b = __q('#window'); b.scrollTop = 0; });
    await shot('death-window');
    check('succession_button', await tap('#window [data-act=rp-succeed]'));
    await page.waitForSelector('[data-screen=S22]', { timeout: 15000 });
  }
  if (await has('[data-screen=S22]')) {
    await page.waitForTimeout(900);
    await shot('now-you-are');
    await scrollTo('[data-screen=S22] .rp-tcards');
    await shot('now-you-are-traits');
    await scrollTo('[data-screen=S22] .rp-whonow__sec:last-of-type');
    await shot('now-you-are-court');
    const who = await ev(() => __q('[data-screen=S22] .rp-intro__title').textContent);
    step(who);
    check('who_now_title', /Теперь вы — /.test(who));
    await tap('[data-screen=S22] .rp-intro__foot .mk-btn--primary');
    await page.waitForTimeout(700);
    if (await has('[data-screen=S23]')) {
      await shot('heir-vow');
      await ev(() => { const v = __q('[data-screen=S23] .rp-vow.is-chronicle') || __q('[data-screen=S23] .rp-vow'); v.click(); });
      await tap('[data-screen=S23] .rp-vowpage__foot .mk-btn--primary');
    }
  }
  await settleWindows(false);
  const ruler1 = await ev(() => MK.st.player);
  check('new_ruler', ruler1 && ruler1 !== ruler0);
  await page.waitForTimeout(1500);
  await shot('heir-hud');

  // ── Игра наследником ───────────────────────────────────────────────────
  const before = answered;
  const r3 = await play((await year()) + 1, { speed: 4, eventShots: false, stopOnDeath: true });
  step(`Наследник: ${r3}, новых Вестей ${answered - before}`);
  await closeRp();
  await tap('#hud-me');
  await page.waitForSelector('[data-screen=S9R]', { timeout: 10000 });
  await shot('heir-sheet');
  await closeRp();
  await ev(() => MK.rp.openAnnals({ tab: 'rulers' }));
  await page.waitForTimeout(1000);
  await shot('annals-rulers');
  check('annals_two_rulers', (await ev(() => document.querySelectorAll('.rp-rulerpage').length)) >= 2);
  await closeRp();

  check('zero_console_errors', R.errors.length === 0);
  if (arg('report', '')) fs.writeFileSync(path.resolve(arg('report', '')), JSON.stringify(R, null, 1));
  log('проверки:', JSON.stringify(R.checks));
  if (R.errors.length) log('ошибки:', R.errors.slice(0, 10).join('\n'));
  await browser.close();
  srv.close();
  const failed = Object.entries(R.checks).filter(([, v]) => !v).map(([k]) => k);
  log(failed.length ? 'НЕ ПРОШЛО: ' + failed.join(', ') : 'OK');
  process.exit(failed.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
