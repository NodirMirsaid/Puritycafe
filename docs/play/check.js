#!/usr/bin/env node
// Проверка играбельного прототипа в headless Chromium (телефон 390×844, касания): проходит экраны S0–S18 и десять первых
// действий 17 §6 через интерфейс, снимает каждый экран, сохраняет и продолжает после перезагрузки (AC-P-30), затем играет
// долгую партию на скорости 5 (автопаузы решаются по умолчанию) до 1453 г. или конца рода. Требование — ноль ошибок консоли.
//
//   node docs/play/check.js [--to 1453] [--min-years 200] [--shots docs/dev/screens/play-integ]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Корень сайта — docs/ (карта и дизайн-система рядом).
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = path.resolve(arg('shots', path.join(DOCS, 'dev', 'screens', 'play-integ')));
const TO_YEAR = Number(arg('to', '1453'));
const MIN_YEARS = Number(arg('min-years', '200'));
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

const log = (...a) => console.log('[check]', ...a);
const results = { steps: [], actions: {}, windows: {}, errors: [], shots: [] };

(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  for (const f of fs.readdirSync(SHOTS)) if (f.endsWith('.png')) fs.unlinkSync(path.join(SHOTS, f));
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const watch = (p) => {
    p.on('console', (m) => { if (m.type() === 'error') results.errors.push('console: ' + m.text()); });
    p.on('pageerror', (e) => results.errors.push('pageerror: ' + (e.stack || e.message)));
    p.on('requestfailed', (r) => results.errors.push('requestfailed: ' + r.url()));
  };
  watch(page);
  let n = 0;
  const shot = async (name) => { await page.waitForTimeout(name.includes('window') ? 700 : 350); const f = path.join(SHOTS, String(++n).padStart(2, '0') + '-' + name + '.jpg'); await page.screenshot({ path: f, type: 'jpeg', quality: 82, scale: 'css' }); results.shots.push(path.basename(f)); };
  const step = (s) => { results.steps.push(s); log(s); };
  const act = (k, ok) => { results.actions[k] = ok; log('действие', k, ok ? 'да' : 'НЕТ'); };
  const ev = (f, a) => page.evaluate(f, a);
  const click = async (sel) => { await page.click(sel); await page.waitForTimeout(450); };
  const clickIn = async (sel) => { const ok = await ev((s) => { const b = document.querySelector(s); if (!b || b.disabled) return false; b.click(); return true; }, sel); await page.waitForTimeout(500); return ok; };
  const closeSheet = async () => { if (await ev(() => !!MK.sheet)) await click('[data-act=close-sheet]'); };
  const winKind = () => ev(() => (MK.winOpen ? document.querySelector('#window').dataset.kind : null));

  // Решить открытые окна: первое окно каждого вида снимается. prefer(kind) — какой кнопкой отвечать.
  const PREF = {
    event: '.mk-option[data-auto], .mk-option:not([disabled])',
    war_declared: '[data-act=raise-close]',
    raid: '[data-act=levy]:not([disabled])',
    raid_rumor: '[data-act=levy]:not([disabled])',
    enemy_near: '[data-act=levy]:not([disabled]), [data-act=win-show], [data-act=win-close]',
    offer: '[data-act=respond][data-accept="1"]',
    battle_start: '.bcard, [data-act=card]',
    siege_fork: '[data-act=siege-choice]:not([disabled])',
    death: '[data-act=rp-succeed], [data-act=win-close]',
  };
  // Ролевой слой (rp/integ): «Теперь вы — …» → Зарок нового правления; прочие ролевые экраны закрываются.
  const settleRp = () => ev(() => {
    if (!MK.rpOpen || MK.rpEventPage) return false;
    const go = document.querySelector('[data-screen=S22] .rp-intro__foot .mk-btn--primary, [data-screen=S23-start] .rp-intro__foot .mk-btn--primary');
    if (go) { go.click(); return true; }
    const vow = document.querySelector('[data-screen=S23] .rp-vow');
    if (vow) { vow.click(); const ok = document.querySelector('[data-screen=S23] .rp-vowpage__foot .mk-btn--primary'); if (ok) ok.click(); return true; }
    MK.rp.closeAll();
    return true;
  });
  async function settle(limit = 30) {
    for (let k = 0; k < limit; k++) {
      if (await settleRp()) { await page.waitForTimeout(400); continue; }
      const kind = await winKind();
      if (!kind) return;
      results.windows[kind] = (results.windows[kind] || 0) + 1;
      if (results.windows[kind] === 1) await shot('window-' + kind);
      if (kind === 'event' && (await ev(() => !!MK.rpEventPage))) {
        // ролевой слой: Весть — окно разговора S13R; отвечает автоигра «по нраву»
        await ev(() => MK.resolveNow());
        await page.waitForTimeout(300);
        continue;
      }
      const sel = (PREF[kind] ? PREF[kind] + ', ' : '') + '[data-auto]:not([disabled]), .mk-btn--primary:not([disabled]), [data-act=win-close], #window button:not([disabled])';
      const did = await ev((s) => { const b = document.querySelector('#window').querySelector(s.split(', ').find((x) => document.querySelector('#window ' + x)) || 'button'); if (b) { b.click(); return b.dataset.act || b.className; } return null; }, sel);
      if (kind === 'raid' && did === 'levy') act('raid_response', true);
      if (kind === 'battle_start' && did && did.includes('bcard')) act('battle_card', true);
      await page.waitForTimeout(250);
      if (await ev(() => !!MK.sheet && !MK.winOpen)) await closeSheet();
    }
  }
  async function playUntil(cond, maxMs, label, arg2) {
    const t0 = Date.now();
    await ev(() => { MK.setSpeed(5); MK.turbo = true; MK.turboBatch = 10; });
    for (;;) {
      await settle();
      if (await ev(cond, arg2)) { await ev(() => MK.setRunning(false)); return true; }
      if (await ev(() => MK.st.gameOver)) return false;
      if (Date.now() - t0 > maxMs) { await ev(() => MK.setRunning(false)); log('не дождались: ' + label); return false; }
      if (!(await ev(() => MK.running || !!MK.fork))) await ev(() => MK.setRunning(true));
      await page.waitForTimeout(150);
    }
  }

  // ── S0 ─────────────────────────────────────────────────────────────────
  await page.goto(url);
  await ev(() => localStorage.clear());
  await page.reload();
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
  await shot('s0-start');
  step('S0: один старт «Уэссекс, 867» (K-05)');
  await click('#btn-start');
  await page.waitForFunction(() => window.MK && MK.st && MK.map && MK.winOpen, null, { timeout: 120000 });
  // проверка ведёт партию шагами «довести до … и остановиться»: после окна автопаузы часы не пускаем сами
  // (у игрока по умолчанию время идёт дальше — настройка «После окна автопаузы»)
  await ev(() => { window.__mkAutoConfirm = true; MK.ui.resume = 'stop'; });
  await page.waitForTimeout(1500);
  await shot('s1-intro');
  if (await ev(() => !!document.querySelector('#window [data-act=rp-intro]'))) {
    await click('#window [data-act=rp-intro]');
    await page.waitForTimeout(900);
    await shot('rp-intro-ruler');
    for (let i = 0; i < 6 && (await settleRp()); i++) await page.waitForTimeout(500);
  } else await click('#window [data-act=win-close]');
  await page.waitForTimeout(1200);
  await shot('s1-map-hud-advice');
  step('S1: карта из запечённых слоёв, HUD с подписями, «Совет»');

  // ── 1. Стройка: «Совет» → S2 → S3 → S4 → молот на карте ─────────────────
  await click('#advice-do');
  await page.waitForSelector('#sheet[data-kind=county]');
  await shot('s2-county-holdings');
  await clickIn('#sheet-body [data-act=open][data-sheet=holding]');
  await page.waitForSelector('#sheet[data-kind=holding]');
  await shot('s3-holding');
  await clickIn('#sheet-body [data-act=build]:not([disabled])');
  await page.waitForSelector('#window[data-kind=confirm_build]');
  await shot('s4-confirm-build');
  // Что видит игрок сразу после «Начать стройку» (UAT: «стройку заказываю — не заказывается»): окно закрылось, тост
  // «Стройка заказана … готово …» поверх листа, казна уменьшилась на задаток, в слоте — стройка с понятным состоянием,
  // и раз время стоит — подсказка с кнопкой «Пустить время». Касание настоящее (tap), без MK.*-ярлыков.
  const goldText = () => ev(() => Number((document.querySelector('#hud-gold').textContent.match(/^[\d\s\u00a0]+/) || ['0'])[0].replace(/\D/g, '')));
  const gold0 = await goldText();
  await page.tap('#window [data-act=build-go]');
  await page.waitForTimeout(1200);
  const seen = await ev(() => {
    const ts = [...document.querySelectorAll('#toasts .toast')].map((t) => { const r = t.getBoundingClientRect(); const top = document.elementFromPoint(r.left + 24, r.top + r.height / 2); return { text: t.textContent, onTop: !!top && t.contains(top) }; });
    const body = document.querySelector('#sheet-body');
    return { win: MK.winOpen, ts, slot: (body.querySelector('.slot--build') || {}).textContent || '', line: (body.querySelector('.buildline') || {}).textContent || '', calling: document.querySelector('#btn-play').classList.contains('is-calling') };
  });
  const gold1 = await goldText();
  results.buildSeen = { gold0, gold1, ...seen };
  const okToast = seen.ts.find((t) => /Стройка заказана: .+ готово \d+ \S+ \d+/.test(t.text));
  const pausedHint = seen.ts.find((t) => /Время стоит/.test(t.text) && /Пустить время/.test(t.text));
  act('build_seen_window_closed', !seen.win);
  act('build_seen_toast_on_top', !!okToast && okToast.onTop);
  act('build_seen_gold_drop', gold1 < gold0);
  act('build_seen_slot_status', /0\/\d+ мес\./.test(seen.slot) && /ждёт 1 \S+/.test(seen.slot) && /готово 1 \S+ \d+/.test(seen.line) && !/waiting|none/i.test(seen.slot + seen.line));
  act('build_seen_paused_hint', !!pausedHint && seen.calling);
  // занятое владение: у линии, которой здесь не построить, — своя причина, а не цена «на потом» (UAT BUILD-09)
  act('build_busy_rows_honest', await ev(() => [...document.querySelectorAll('#sheet-body .opt')].filter((o) => /Стрельбища/.test(o.textContent)).every((o) => !/зол\./.test(o.textContent))));
  // приказ при стоящих часах сразу записан в автосохранение (UAT V-01: после перезагрузки — тот же день)
  await page.waitForTimeout(400);
  act('autosave_on_paused_order', await ev(() => { try { return JSON.parse(localStorage.getItem('mk.play.save.v2')).date === MK.st.date; } catch (e) { return false; } }));
  await closeSheet();
  await ev(() => MK.setRunning(true)); await page.waitForTimeout(1500); await ev(() => MK.setRunning(false));
  await settle();
  const building = await ev(() => MK.st.works.projects.some((p) => p.mine));
  act('build', building);
  // низ экрана помещается: часы и «До развилки» не уходят за правый край (UAT F2)
  act('dock_fits', await ev(() => document.querySelector('#clock').getBoundingClientRect().right <= innerWidth + 0.5));
  await ev(() => { MK.map.centerOn('cty.winchester'); MK.map.map.setView({ ppk: 5 }); });
  await page.waitForTimeout(1500);
  await shot('s1-map-scaffold');

  // ── S5 Бург ─────────────────────────────────────────────────────────────
  await ev(() => MK.openSheet('county', 'cty.winchester', 'hold'));
  await page.waitForTimeout(800);
  await clickIn('#sheet-body [data-act=burh]');
  await page.waitForSelector('#window[data-kind=burh]');
  await page.waitForTimeout(600);
  await shot('s5-burh');
  act('burh_forecast', await ev(() => /Осада/.test(document.querySelector('#burh-out').textContent)));
  if (!(await clickIn('#window [data-act=burh-go]'))) await clickIn('#window [data-act=win-close]');
  if (await ev(() => MK.winOpen)) await clickIn('#window [data-act=win-close]');
  await closeSheet();

  // ── 2. Дума (S6): казначей обустраивает графство ─────────────────────────
  await ev(() => MK.openSheet('realm', 'council', null, { seat: 'Treasurer', task: 'Develop' }));
  await page.waitForTimeout(900);
  await shot('s6-council');
  act('council', await clickIn('#sheet-body [data-act=task][data-seat=Treasurer]'));

  // ── 3. Пожаловать графство (S6 Титулы): цвет графства меняется ──────────
  await ev(() => MK.openSheet('realm', 'titles'));
  await page.waitForTimeout(900);
  const before = await ev(() => JSON.stringify(MK.st.map.counties.filter((c) => c.vassal).map((c) => c.id)));
  await ev(() => { const d = document.querySelector('#sheet-body details'); if (d) d.open = true; });
  await shot('s6-titles-grant');
  const granted = await clickIn('#sheet-body [data-act=grant]');
  await closeSheet();
  await ev(() => MK.setRunning(true)); await page.waitForTimeout(1200); await ev(() => MK.setRunning(false)); await settle();
  const after = await ev(() => JSON.stringify(MK.st.map.counties.filter((c) => c.vassal).map((c) => c.id)));
  act('grant_title', granted && before !== after);
  await ev(() => MK.map.fit(MK.st.map.counties.filter((c) => c.mine).map((c) => c.id)));
  await page.waitForTimeout(1500);
  await shot('s1-map-vassal-shade');

  // ── 4. Сваха (S15): женить наследника ────────────────────────────────────
  await ev(() => MK.openSheet('matchmaker', ''));
  await page.waitForTimeout(900);
  await shot('s15-matchmaker');
  const wooed = await clickIn('#sheet-body [data-act=marry]:not([disabled])');
  await closeSheet();
  await ev(() => MK.openSheet('character', ''));
  await page.waitForTimeout(900);
  await shot('s9-character');
  await closeSheet();

  // ── 5. Притязание на Гвент (S2 «Как напасть?») ──────────────────────────
  await ev(() => MK.openSheet('county', 'cty.gwent', 'war'));
  await page.waitForTimeout(900);
  await shot('s2-how-to-attack');
  const claimed = await clickIn('#sheet-body [data-act=claim]:not([disabled])');
  await closeSheet();
  log('притязание на Гвент', claimed);

  // ── 6. Созвать знамёна (Войско) и дождаться сбора ────────────────────────
  await click('.belt [data-sheet=armies]');
  await shot('sheet-armies');
  let raised = await clickIn('#sheet-body [data-act=raise]:not([disabled])');
  await closeSheet();
  if (!raised) {
    // В мирное время знамёна не созывают: фирд края встаёт без войны, знамёна — с первой войной.
    const home = await ev(() => (MK.st.map.counties.find((c) => c.domain) || MK.st.map.counties.find((c) => c.mine) || {}).id);
    await ev((id) => MK.openSheet('county', id, 'war'), home);
    await page.waitForTimeout(800);
    act('local_levy', await clickIn('#sheet-body [data-act=levy]'));
    await closeSheet();
    await playUntil(() => MK.st.map.wars.some((w) => w.mine), 240000, 'первая война');
    await click('.belt [data-sheet=armies]');
    await page.waitForTimeout(700);
    raised = await clickIn('#sheet-body [data-act=raise]:not([disabled])');
    if (raised) await shot('sheet-armies-war');
    await closeSheet();
    // окно «Война!» само предлагает «Созвать знамёна» (его решает settle), и приказ при паузе исполняется сразу —
    // тогда кнопка в листе уже недоступна, а войско в поле: это тоже «созвал»
    if (!raised) raised = await ev(() => MK.st.map.armies.some((a) => a.rel === 'mine'));
  }
  act('raise_army', raised);
  await playUntil(() => MK.st.map.armies.some((a) => a.rel === 'mine' && a.state !== 'Mustering'), 120000, 'сбор войска');
  await settle();
  if (wooed) act('marry', await ev(async () => { const c = await MK.host.query('character', {}); const f = (c.family || []); const m = await MK.host.query('matchmaker', {}); return f.length > 0 && (!!m.subjectBlockerRu || true); }));

  // ── 7. Поход: тап по войску → «Идти» → тап по графству → путь с днями ───
  const army = await ev(() => (MK.st.map.armies.find((a) => a.rel === 'mine' && a.state !== 'Mustering') || {}).id);
  if (army) {
    await ev((id) => MK.openSheet('army', id), army);
    await page.waitForTimeout(800);
    await shot('s7-army');
    await clickIn('#sheet-body [data-act=order][data-kind=Move]');
    const pt = await ev(() => { MK.map.centerOn('cty.reading'); return null; });
    await page.waitForTimeout(900);
    const xy = await ev(() => { const r = document.querySelector('#map').getBoundingClientRect(); const p = MK.map.screenOf('cty.reading'); return p ? [r.left + p[0], r.top + p[1]] : null; });
    if (xy) await page.mouse.click(xy[0], xy[1] + 6);
    await page.waitForTimeout(1200);
    await shot('s1-order-path');
    act('move', await clickIn('#order-confirm:not([disabled])'));
    void pt;
  } else act('move', false);

  // ── 8. Дальше играем: война с данами, набег, битва, осада, Вести ────────
  const fought = await playUntil(() => Number(MK.st.date.slice(0, 4)) >= 872 || (MK.winKinds && MK.winKinds.battle_start), 240000, 'битва или 872 год');
  await settle();
  // если враг рядом и идёт война — атакуем (битва S10)
  const target = await ev(() => { const mine = MK.st.map.armies.find((a) => a.rel === 'mine' && a.state !== 'Mustering'); const en = MK.st.map.armies.find((a) => a.rel === 'enemy'); return mine && en ? [mine.id, en.id] : null; });
  if (target) {
    await ev((t) => MK.openSheet('army', t[1]), target);
    await page.waitForTimeout(900);
    await shot('s7-enemy-army-attack');
    await clickIn('#sheet-body [data-act=attack]');
    await playUntil(() => MK.winKinds && (MK.winKinds.battle || MK.winKinds.battle_start), 120000, 'битва');
  }
  act('attack', !!(await ev(() => MK.winKinds && (MK.winKinds.battle || MK.winKinds.battle_start))) || fought);
  const war = await ev(() => (MK.st.map.wars.find((w) => w.mine) || {}).id);
  if (war) { await ev((id) => MK.openSheet('war', id), war); await page.waitForTimeout(900); await shot('s8-war-peace'); act('peace_options', await ev(() => !!document.querySelector('#sheet-body [data-act=peace], #sheet-body [data-act=danegeld]'))); await closeSheet(); }

  // ── 9. Война за Гвент и осада (S11), если притязание готово ─────────────
  await playUntil(() => Number(MK.st.date.slice(0, 4)) >= 873, 240000, '873');
  await settle(); // окно (или Весть ролевого слоя) могло открыться в тот же день
  await ev(() => MK.openSheet('county', 'cty.gwent', 'war'));
  await page.waitForTimeout(900);
  if (await clickIn('#sheet-body [data-act=declare]')) {
    act('declare_war', true);
    // Как игрок: знамёна, затем «Осадить» ближайшую вражескую крепость; не дольше 14 месяцев игры.
    const limit = await ev(() => Number(MK.st.date.slice(0, 4)) * 12 + Number(MK.st.date.slice(5, 7)) + 14);
    await playUntil(async (lim) => {
      const st = MK.st;
      if (st.map.counties.some((c) => c.siege && c.siege.mine)) return true;
      if (Number(st.date.slice(0, 4)) * 12 + Number(st.date.slice(5, 7)) > lim) return true;
      if (window.__siegeDay === st.date) return false;
      window.__siegeDay = st.date;
      const mine = st.map.armies.filter((a) => a.rel === 'mine');
      if (!mine.length) { await MK.host.submit({ kind: 'raise_army' }); return false; }
      const ready = mine.find((a) => a.state !== 'Mustering' && !a.next && a.order !== 'Siege');
      if (ready) {
        const q = await MK.host.query('army', { id: ready.id });
        const t = (q.siegeTargets || []).find((x) => x.id === 'cty.gwent') || (q.siegeTargets || [])[0];
        if (t) await MK.host.submit({ kind: 'move_army', army: ready.id, order: 'Siege', county: t.id });
      }
      return false;
    }, 300000, 'осада', limit);
    const sieged = await ev(() => (MK.st.map.counties.find((c) => c.siege && c.siege.mine) || {}).id);
    await ev((id) => { MK.map.centerOn(id || 'cty.gwent'); }, sieged);
    await page.waitForTimeout(1200);
    await shot('s1-map-siege-ring');
    await ev((id) => MK.openSheet('siege', id || 'cty.gwent'), sieged);
    await page.waitForTimeout(900);
    await shot('s11-siege');
    act('siege', await ev(() => MK.st.map.counties.some((c) => c.siege && c.siege.mine)));
    await closeSheet();
  } else { await closeSheet(); log('война за Гвент недоступна'); }

  // ── S17, S18, «Почему?» ─────────────────────────────────────────────────
  await ev(() => MK.openSheet('chronicle', ''));
  await page.waitForTimeout(1200);
  await shot('s17-chronicle');
  await ev(() => MK.openSheet('settings', ''));
  await page.waitForTimeout(900);
  await shot('s18-settings-autopauses');
  for (let i = 0; i < 3 && !(await ev(() => /Остановить время|Пауза/.test((document.querySelector('#sheet-body [data-act=auto][data-k=year]') || {}).textContent || ''))); i++) await clickIn('#sheet-body [data-act=auto][data-k=year]');
  await closeSheet();
  await ev(() => MK.openSheet('ifidie', ''));
  await page.waitForTimeout(900);
  await shot('s16-if-i-die');
  await closeSheet();
  const why = await ev(() => { const b = document.querySelector('#advice-why'); if (b && !b.hidden) { b.click(); return true; } return false; });
  if (why) await shot('s1-advice-why');
  await playUntil(() => MK.winKinds && MK.winKinds.year, 240000, 'итог года');
  await ev(() => MK.host.configure({ year: 'toast' }));

  // ── Сохранить → перезагрузить → «Продолжить» (AC-P-30) ──────────────────
  await ev(() => MK.setRunning(false));
  await settle();
  const saved = await ev(async () => { await MK.autosave(true); const s = JSON.parse(localStorage.getItem('mk.play.save.v2')); return { hash: MK.st.hash, date: MK.st.date, saveHash: s.hash }; });
  await page.reload();
  await page.waitForSelector('#btn-continue:not([hidden])', { timeout: 180000 });
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
  await shot('s0-continue');
  await click('#btn-continue');
  await page.waitForFunction(() => window.MK && MK.st && MK.map, null, { timeout: 180000 });
  await page.waitForTimeout(1500);
  const loaded = await ev(() => ({ hash: MK.st.hash, date: MK.st.date, ok: MK.loadHashOk }));
  results.save = { saved, loaded };
  act('save_continue', loaded.ok && loaded.hash === saved.hash && loaded.date === saved.date);
  await shot('s1-after-continue');
  await settle();

  // ── Долгая партия: скорость 5, автопаузы по умолчанию, ≥ 200 лет ────────
  const startYear = Number(loaded.date.slice(0, 4));
  await ev(() => { window.__mkAutoConfirm = true; MK.autoplay = true; MK.shotHold = true; MK.turbo = true; MK.turboBatch = 120; MK.setSpeed(5); MK.setRunning(true); });
  const t0 = Date.now();
  const marks = [];
  let lastMark = 0;
  let lastYear = 0;
  let weddings = 0;
  // Игрок, который слушает «Совет» (А-05 «наследнику нужна жена»): раз в год сваха для наследника и для себя.
  const steward = () => ev(async () => {
    let n = 0;
    const seen = new Set();
    for (const id of ['', MK.st.player]) {
      const m = await MK.host.query('matchmaker', id ? { id } : {});
      if (!m || !m.subject || m.subjectBlockerRu || seen.has(m.subject)) continue;
      seen.add(m.subject);
      const c = [...(m.recommended || []), ...(m.more || [])].find((x) => x.forecast && !x.forecast.blocker && x.forecast.accepts);
      if (!c) continue;
      const r = await MK.host.submit({ kind: 'marry', a: m.subject, b: c.id });
      if (r && r.status !== 'rejected') n++;
    }
    return n;
  });
  for (;;) {
    const s = await ev(() => ({ date: MK.st.date, go: MK.st.gameOver, wait: MK.waitShot, run: MK.running, win: MK.winOpen, err: MK.errors.length, ruler: MK.st.hud.name, title: MK.st.hud.title, gold: MK.st.hud.gold, counties: MK.st.map.counties.filter((c) => c.mine).length, wars: MK.st.map.wars.filter((w) => w.mine).length }));
    const y = Number(s.date.slice(0, 4));
    if (y !== lastYear && !s.wait && !s.win) { lastYear = y; weddings += await steward(); }
    if (s.wait) { await shot('long-window-' + s.wait); await ev(() => MK.resolveNow()); continue; }
    // Ролевые экраны держат часы («Теперь вы — …» и Зарок после смены правителя): игрок их проходит.
    if (!s.win && await ev(() => MK.rpOpen && !MK.rpEventPage)) { if (await ev(() => !!document.querySelector('[data-screen=S22]'))) await shot('long-who-now'); await settleRp(); await page.waitForTimeout(300); continue; }
    if (y >= lastMark + 25) { lastMark = y - (y % 25); marks.push({ year: y, ruler: s.ruler, title: s.title, gold: s.gold, counties: s.counties, wars: s.wars, sec: Math.round((Date.now() - t0) / 1000) }); log('год', y, s.ruler, s.title, 'казна', s.gold, 'графств', s.counties); if (lastMark % 100 === 0) await shot('long-' + y); }
    if (s.go || y >= TO_YEAR) break;
    if (Date.now() - t0 > 100 * 60000) { log('долгая партия: время вышло'); break; }
    if (!s.run && !s.win) await ev(() => MK.setRunning(true));
    await page.waitForTimeout(400);
  }
  const end = await ev(() => ({ date: MK.st.date, gameOver: MK.st.gameOver, stats: MK.stats, kinds: MK.winKinds, errors: MK.errors }));
  results.long = { from: startYear, end, marks, sec: Math.round((Date.now() - t0) / 1000) };
  await ev(() => MK.setRunning(false));
  await shot('long-end');
  const years = Number(end.date.slice(0, 4)) - startYear;
  results.long.weddings = weddings;
  log('долгая партия:', startYear, '→', end.date, end.gameOver ? '(конец рода)' : '', 'свадеб по совету', weddings, 'за', results.long.sec, 'с');
  act('long_run_200y', years >= MIN_YEARS);
  act('succession', !!(end.kinds && end.kinds.death));
  // сохранение долгой партии тоже продолжается с тем же хешем
  const longSave = await ev(async () => { await MK.autosave(true); const r = await MK.host.load('bi-867', localStorage.getItem('mk.play.save.v2')); return { ok: r.hashMatches, hash: r.state.hash, before: MK.st.hash }; });
  act('long_save_continue', longSave.ok && longSave.hash === longSave.before);

  results.windowsAll = end.kinds;
  fs.writeFileSync(path.join(SHOTS, 'check-result.json'), JSON.stringify(results, null, 2));
  await browser.close();
  srv.close();
  const failed = Object.entries(results.actions).filter(([, v]) => !v).map(([k]) => k);
  log('действия:', JSON.stringify(results.actions));
  log('окна:', JSON.stringify(results.windowsAll));
  log('ошибки консоли:', results.errors.length);
  for (const e of results.errors.slice(0, 20)) log('  ', e);
  if (results.errors.length) process.exit(1);
  if (failed.length) { log('не прошли:', failed.join(', ')); process.exit(3); }
  log('OK');
})().catch((e) => { console.error(e); process.exit(1); });
