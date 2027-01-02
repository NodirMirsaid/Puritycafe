#!/usr/bin/env node
// Проверка играбельного прототипа в headless Chromium (телефон 390×844, касания): проходит экраны S0–S18 и десять первых
// действий 17 §6 через интерфейс, снимает каждый экран, сохраняет и продолжает после перезагрузки (AC-P-30), затем играет
// долгую партию на скорости 5 (автопаузы решаются по умолчанию) до 1453 г. или конца рода. Требование — ноль ошибок консоли.
//
//   node docs/play/check.js [--to 1453] [--min-years 200] [--shots docs/dev/screens/play-integ] [--war-only | --menus-only]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Корень сайта — docs/ (карта и дизайн-система рядом).
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');
const { reachBattle } = require('./battle-walk.js');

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
    // музыка играет из Blob в памяти (js/music.js); его чтение, прерванное перезагрузкой или сменой записи, — не сбой сети
    p.on('requestfailed', (r) => { if (r.url().startsWith('blob:') && (r.failure() || {}).errorText === 'net::ERR_ABORTED') return; results.errors.push('requestfailed: ' + r.url()); });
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
      if (kind === 'battle_start') {
        // Ратный стол: бой доводит воевода теми же кнопками, что и игрок (MK.resolveNow), до закрытия стола
        await ev(() => MK.resolveNow());
        const done = await page.waitForFunction(() => !document.querySelector('#window .ln'), null, { timeout: 60000 }).then(() => true, () => false);
        act('battle_table', done);
        await page.waitForTimeout(250);
        if (!done) return;
        continue;
      }
      const sel = (PREF[kind] ? PREF[kind] + ', ' : '') + '[data-auto]:not([disabled]), .mk-btn--primary:not([disabled]), [data-act=win-close], #window button:not([disabled])';
      const did = await ev((s) => { const b = document.querySelector('#window').querySelector(s.split(', ').find((x) => document.querySelector('#window ' + x)) || 'button'); if (b) { b.click(); return b.dataset.act || b.className; } return null; }, sel);
      if (kind === 'raid' && did === 'levy') act('raid_response', true);
      await page.waitForTimeout(250);
      if (await ev(() => !!MK.sheet && !MK.winOpen)) await closeSheet();
    }
  }
  // Остановить часы, как это делает игрок кнопкой «Пауза» (она снимает и «пустить часы после окна»), и дождаться, пока
  // ход в работнике и окна сойдут. Голый setRunning(false) не держит: окно, которое автоигра уже закрывает (Весть-разговор
  // уходит с задержкой), по «После окна» снова пускает часы, и турбо-ход в 120 дней идёт, пока проверка сохраняет и
  // загружает — хеш на экране тогда от другого дня, чем сохранение.
  async function stopClock() {
    let calm = 0;
    for (let k = 0; k < 80 && calm < 3; k++) {
      await ev(() => { MK.wasRunning = false; MK.resumeAfter = false; MK.holdAfterWin = false; MK.fork = null; MK.setRunning(false); });
      await settle();
      await page.waitForTimeout(250);
      calm = (await ev(() => !MK.running && !MK.pending && !MK.winOpen && !MK.rpOpen && !MK.fork)) ? calm + 1 : 0;
    }
    if (calm < 3) log('часы не встали перед сохранением');
    return calm >= 3;
  }
  // «Кто есть кто» (жалоба владельца): пока идёт партия, строка войн честна — есть наша война → алая «Идёт война»,
  // есть чужая → бурая «Чужая война»; отдельно ловим чужую войну Великого войска с Нортумбрией (весна 867)
  const whoisSeen = { mine: 0, mineMiss: 0, others: 0, othersMiss: 0, othersRed: 0, gaNorth: 0, gaNorthPill: 0, firstMine: null, firstGaNorth: null };
  async function whois() {
    const w = await ev(() => {
      const R = MK.st && MK.st.rel; if (!R) return null;
      const pillO = document.querySelector('#warstrip .wpill--others'), pillM = document.querySelector('#warstrip .wpill--mine');
      const north = new Set(['kgd.northumbria', 'cty.bamburgh']);
      const ga = (MK.st.war && MK.st.war.armies || []).filter((a) => a.host).map((a) => a.realm);
      const gaNorth = R.otherWars.some((x) => { const s = [...x.attackers, ...x.defenders]; return s.some((k) => north.has(k)) && s.some((k) => ga.includes(k) || k === 'cty.york'); });
      const bg = pillO ? getComputedStyle(pillO).backgroundColor : '';
      const m = /(\d+), (\d+), (\d+)/.exec(bg);
      return { date: MK.st.date, mine: R.myWars.length, others: R.otherWars.length, pillM: !!pillM, pillO: !!pillO, red: !!(m && Number(m[1]) > 150 && Number(m[2]) < 80), gaNorth };
    });
    if (!w) return;
    if (w.mine) { whoisSeen.mine++; if (!w.pillM) whoisSeen.mineMiss++; if (!whoisSeen.firstMine) whoisSeen.firstMine = w.date; }
    if (w.others) { whoisSeen.others++; if (!w.pillO) whoisSeen.othersMiss++; if (w.red) whoisSeen.othersRed++; }
    if (w.gaNorth) { whoisSeen.gaNorth++; if (w.pillO) whoisSeen.gaNorthPill++; if (!whoisSeen.firstGaNorth) whoisSeen.firstGaNorth = w.date; }
  }
  async function playUntil(cond, maxMs, label, arg2) {
    const t0 = Date.now();
    await ev(() => { MK.setSpeed(5); MK.turbo = true; MK.turboBatch = 10; });
    // условие стережёт сама страница: пока проверка спрашивает снаружи, турбо успевает прогнать десятки лет
    await ev(`(() => { clearInterval(window.__mkGuard); const c = ${cond}; const a = ${JSON.stringify(arg2 === undefined ? null : arg2)};
      let busy = false; window.__mkGuard = setInterval(async () => { if (busy || !MK.running) return; busy = true; try { if (await c(a)) MK.setRunning(false); } catch (e) { /* ещё не готово */ } busy = false; }, 20); })()`);
    const guardOff = () => ev(() => clearInterval(window.__mkGuard));
    for (;;) {
      await settle();
      if (await ev(cond, arg2)) { await guardOff(); await ev(() => MK.setRunning(false)); log('  … ' + label + ' — ' + await ev(() => MK.st.date) + ', ' + Math.round((Date.now() - t0) / 1000) + ' с'); return true; }
      await whois(); // после условия: проверка строки войн не сдвигает миг, когда шаг проверки останавливает часы
      if (await ev(() => MK.st.gameOver)) { await guardOff(); return false; }
      if (Date.now() - t0 > maxMs) { await guardOff(); await ev(() => MK.setRunning(false)); log('не дождались: ' + label); return false; }
      if (!(await ev(() => MK.running || !!MK.fork))) await ev(() => MK.setRunning(true));
      await page.waitForTimeout(150);
    }
  }

  // Отдельный контекст (своё localStorage): стенд не трогает сохранение основной партии.
  async function warFixturePass() {
    const c2 = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
    const p = await c2.newPage();
    watch(p);
    const e2 = (f, a) => p.evaluate(f, a);
    let k = 0;
    const wshot = async (name) => { await p.waitForTimeout(400); const f = path.join(SHOTS, 'war-' + String(++k).padStart(2, '0') + '-' + name + '.png'); await p.screenshot({ path: f }); results.shots.push(path.basename(f)); };
    const boot = async (scene) => {
      await p.goto(url + '?warfix=1&nosw&scene=' + scene);
      await e2(() => { localStorage.clear(); localStorage.setItem('mk.play.war.hints.v1', '{"off":1}'); });
      await p.reload();
      await p.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
      await p.click('#btn-start');
      await p.waitForFunction(() => window.MK && MK.st && MK.st.war && MK.map && MK.map.armyHits.length > 0, null, { timeout: 180000 });
      await p.waitForTimeout(1200);
      await e2(() => { if (MK.rp && MK.rpOpen) MK.rp.closeAll(); });
      await p.waitForTimeout(500);
    };
    // центр видимой полосы карты (между лентой и поясом/карточкой) — «Я» и ‖⚔‖ ставят цель туда
    const centred = (id) => e2((id) => { const h = MK.map.armyHits.find((x) => x.id === id); if (!h) return null; const mid = (MK.map.inset.top + MK.map.h - MK.map.inset.bottom) / 2; return { dx: Math.round(h.fx - MK.map.w / 2), dy: Math.round(h.fy - mid), inBand: h.y >= MK.map.inset.top && h.y + h.h <= MK.map.h - MK.map.inset.bottom }; }, id);
    // П1: где я и где Ивар
    await boot('start');
    const p1 = await e2(() => {
      const w = MK.st.war; const me = w.armies.find((a) => a.rel === 'mine' && a.lead && a.lead.ruler); const iv = w.armies.find((a) => a.host);
      const hit = (a) => a && MK.map.armyHits.find((h) => h.id === a.id);
      const band = (h) => !!h && h.y >= MK.map.inset.top && h.y + h.h <= MK.map.h - MK.map.inset.bottom; // стяг не под HUD и лентой
      return { meSeen: band(hit(me)), ivarSeen: band(hit(iv)), me: !!me && me.loc === 'cty.winchester', ivar: !!iv && iv.rel === 'threat' && /Ивар/.test(iv.label) && iv.loc === 'cty.york' && iv.vis !== 'rumor', meHit: hit(me), size: !!hit(me) && hit(me).w >= 40 && hit(me).h >= 60, font: !!hit(me) && hit(me).plateFont >= 12, ivId: iv && iv.id, meId: me && me.id };
    });
    await wshot('start');
    await p.click('[data-act=war-foe]'); await p.waitForTimeout(900);
    const cFoe = await centred(p1.ivId);
    await wshot('enemy');
    await p.click('[data-act=war-me]'); await p.waitForTimeout(900);
    const cMe = await centred(p1.meId);
    // в середине видимой полосы или (у края карты камера не уходит в пустоту) целиком в ней
    const near = (c) => !!c && Math.abs(c.dx) <= 60 && (Math.abs(c.dy) <= 90 || c.inBand);
    log('П1', JSON.stringify({ ...p1, cFoe, cMe }));
    act('war_p1_where', p1.me && p1.ivar && p1.size && p1.font && p1.meSeen && p1.ivarSeen && near(cFoe) && near(cMe));
    // П2: три войска в одном графстве — три зоны касания без перекрытия; печать битвы видна
    await boot('reading');
    await wshot('battle-map');
    const p2 = await e2(() => {
      const hs = MK.map.armyHits; let overlap = 0;
      for (let i = 0; i < hs.length; i++) for (let j = i + 1; j < hs.length; j++) { const a = hs[i], b = hs[j]; if (a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h) overlap++; }
      const at = MK.st.war.armies.filter((a) => a.loc === 'cty.reading').length;
      return { hits: hs.length, at, overlap, seals: MK.map.sealHits.length, rels: [...new Set(hs.map((h) => h.rel))] };
    });
    log('П2', JSON.stringify(p2));
    act('war_p2_stacks', p2.at >= 3 && p2.overlap === 0 && p2.seals >= 1 && p2.rels.length >= 3);
    // П3: стяг → графство → «Выступить» ≤ 3 касаний; перетаскивание отдаёт move_army и «Отменить»
    const tapHit = async (id) => { const r = await e2((id) => { const h = MK.map.armyHits.find((x) => x.id === id); return h ? [h.x + h.w / 2, h.y + 24] : null; }, id); if (r) await p.mouse.click(r[0], r[1]); return !!r; };
    let taps = 0;
    if (await tapHit('hfx2')) taps++;
    await p.waitForTimeout(900);
    const tw = await e2(() => MK.map.screenOf('cty.winchester'));
    if (tw) { await p.mouse.click(tw[0], tw[1] + 4); taps++; }
    await p.waitForTimeout(1300);
    await wshot('march');
    if (await e2(() => { const b = document.querySelector('#armycard [data-act=war-go]'); if (b) b.click(); return !!b; })) taps++;
    await p.waitForTimeout(900);
    const march = await e2(() => MK.war.fxLast || null);
    // перетаскивание Этельвульфа к Чичестеру
    await e2(() => MK.map.focusId('cty.reading', { ppk: 2.4, ms: 0 })); await p.waitForTimeout(600);
    const from = await e2(() => { const h = MK.map.armyHits.find((x) => x.id === 'hfx2'); return h ? [h.x + h.w / 2, h.y + 24] : null; });
    const dest = await e2(() => MK.map.screenOf('cty.chichester'));
    let dragged = null;
    if (from && dest) {
      await e2(() => { MK.war.fxLast = null; });
      await p.mouse.move(from[0], from[1]); await p.mouse.down();
      for (let i = 1; i <= 12; i++) { await p.mouse.move(from[0] + (dest[0] - from[0]) * i / 12, from[1] + (dest[1] + 4 - from[1]) * i / 12); await p.waitForTimeout(40); }
      await p.waitForTimeout(700);
      await wshot('drag');
      await p.mouse.up();
      await p.waitForTimeout(900);
      dragged = await e2(() => ({ cmd: MK.war.fxLast, undo: !!document.querySelector('#toasts [data-act=war-undo]') }));
    }
    log('П3', JSON.stringify({ taps, march, dragged }));
    act('war_p3_march', !!march && march.kind === 'move_army' && taps <= 3 && !!dragged && !!dragged.cmd && dragged.cmd.kind === 'move_army' && dragged.undo);
    // П7: прогноз в листе войска, в превью похода и у ведущего — один
    await e2(() => MK.openSheet('army', 'hfx1')); await p.waitForTimeout(1200);
    await wshot('roster');
    const sheetCh = await e2(() => { const m = /в (\d+) случа\S* из 100/.exec(document.querySelector('#sheet-body').textContent); return m ? Number(m[1]) : null; });
    const nobles = await e2(() => document.querySelectorAll('#sheet-body .ncard:not(.ncard--slot)').length);
    await e2(() => document.querySelector('[data-act=close-sheet]').click()); await p.waitForTimeout(400);
    await e2(() => MK.war.fx.scenes.reading.map.armies.find((a) => a.id === 'hfx1').state = 'Idle');
    await e2(() => MK.refreshWar()); await p.waitForTimeout(300);
    await tapHit('hfx1'); await p.waitForTimeout(800);
    await tapHit('hfx3'); await p.waitForTimeout(1300);
    await wshot('attack-plan');
    const path7 = await e2(() => ({ ch: MK.war.sel && MK.war.sel.plan ? MK.war.sel.plan.chance : null, card: (document.querySelector('#armycard') || {}).textContent || '' }));
    const hostCh = await e2(() => MK.host.forecast('battle_odds', { army: 'hfx1', target: 'hfx3' }).then((o) => o.chance));
    log('П7', JSON.stringify({ sheetCh, path: path7.ch, hostCh, card: path7.card.replace(/\s+/g, ' ').slice(0, 160) }));
    act('war_p7_chance', sheetCh != null && sheetCh === path7.ch && path7.ch === hostCh && path7.card.includes(String(hostCh)));
    await e2(() => MK.ACT['war-cancel']());
    // Э7 «Сказание: Эшдаун, 871» — бой по прежним правилам на старом столе; уйдёт вместе с ним
    await e2(() => MK.ACT['war-tale']()); await p.waitForTimeout(1500);
    const tale = await e2(() => document.querySelector('#window').dataset.kind === 'battle_tale' && document.querySelectorAll('#window .tcard').length >= 4);
    await wshot('tale');
    act('war_tale', tale);
    // П4, П6, Э7: настоящий бой мира на новом столе — ведущий живой, партия своя. Подробный осмотр стола — check-line.js --world.
    await p.goto(url + '?nosw&seed=867');
    await e2(() => localStorage.clear());
    await p.reload();
    await p.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
    await p.click('#btn-start');
    await p.waitForFunction(() => window.MK && MK.st && MK.host && MK.ACT, null, { timeout: 180000 });
    await p.waitForTimeout(1500);
    await e2(() => { for (let i = 0; i < 6 && MK.winOpen; i++) MK.ACT['win-close'](); if (MK.rp) MK.rp.closeAll(); });
    const got = await reachBattle(p, {});
    log('бой мира:', JSON.stringify(got));
    const tb = () => e2(() => { const r = document.querySelector('#window .ln'), T = r && r._ln; return T ? { stage: T.stage, rounds: T.drv ? (T.drv.battle.rounds || []).length : 0, landed: !!(T.rev && T.rev.done), dice: r.querySelectorAll('.ln-need .d20').length } : null; });
    const tbWait = (f) => p.waitForFunction(f, null, { timeout: 12000 }).then(() => true, () => false);
    let live = { ok: got.ok, rounds: 0 };
    if (got.ok) {
      await tbWait(() => { const r = document.querySelector('#window .ln'); return !!r && r._ln.stage === 'deploy'; }); await p.waitForTimeout(400);
      live.deploy = await e2(() => { const r = document.querySelector('#window .ln'), b = r._ln.drv.battle; return r.querySelectorAll('.ln-drow').length === b.cols.reduce((n, c) => n + c.units.filter((u) => u.side === b.me).length, 0) + b.reserve.length && r.querySelector('.ln-dchance').textContent.trim() === b.chanceTextRu; });
      await wshot('battle-deploy');
      await p.click('#window [data-ln=d-go]');
      for (let i = 0; i < 8; i++) {
        await tbWait(() => { const r = document.querySelector('#window .ln'); return !!r && ['order', 'done'].includes(r._ln.stage); }); await p.waitForTimeout(400);
        const s = await tb(); if (!s || s.stage !== 'order') break;
        if (i === 0) { live.need = await e2(() => { const r = document.querySelector('#window .ln'), b = r._ln.drv.battle; return [...r.querySelectorAll('.ln-need__num b')].map((x) => x.textContent).join() === b.cols.map((c) => c.need + '+').join() && r.querySelector('.ln-chance').getAttribute('aria-label') === b.chanceTextRu; }); await wshot('battle-order'); }
        await p.click('#window .ln-foot [data-ln=roll], #window .ln-foot [data-ln=wait]');
        await tbWait(() => { const r = document.querySelector('#window .ln'); return !!r && r._ln.stage === 'reveal' && !!r._ln.rev && r._ln.rev.done; }); await p.waitForTimeout(350);
        live.rounds++;
        if (i === 0) await wshot('battle-round');
        await p.click('#window [data-ln=next]');
      }
      await wshot('battle-report');
      live.rep = await e2(() => { const r = document.querySelector('#window .ln'), R = r && r._ln.drv.report; return R ? { days: /Битва шла \d+ (дн|день)/.test(r.textContent), fates: r.querySelectorAll('.ln-fate').length, want: R.fates.length, rolls: [...r.querySelectorAll('.ln-fate')].filter((f) => /бросок \d+/.test(f.textContent)).length, from: R.logFrom, won: R.won, badge: r.querySelector('.ln-report__badge').textContent.trim() } : null; });
      await e2(() => document.querySelector('#window [data-ln=leave]').click()); await p.waitForTimeout(500);
      await e2(() => { for (let i = 0; i < 9 && MK.winOpen; i++) MK.ACT['win-close'](); });
      if (live.rep) { await e2((f) => MK.openWindow({ kind: 'battle_log', from: f, title: 'Бой' }), live.rep.from); live.past = await tbWait(() => { const r = document.querySelector('#window .ln-report'); return !!r; }); await wshot('battle-log'); }
    }
    log('П4', JSON.stringify(live));
    act('war_p4_table', !!live.deploy && !!live.need && live.rounds >= 1 && !!live.rep && live.rep.days && live.rep.badge === (live.rep.won ? 'Победа' : 'Поражение'));
    act('war_p6_nobles', nobles >= 2 && !!live.rep && live.rep.fates > 0 && live.rep.fates === live.rep.want && live.rep.rolls > 0);
    act('war_e7_log', !!live.past);
    await c2.close();
  }

  // ── Меню державы и двора (20 §8.5, волны M1 и M2) — на живом хосте, в своём контексте (своё localStorage) ──────────────
  // Касания — настоящие (page.tap: цель видна и не закрыта). Мир готовят приказы MK.host.submit и ход часов. Чего мир не
  // дал за отведённый срок, то пишется в results.skipped с причиной и не считается пройденным.
  async function menusPass() {
    const t0 = Date.now();
    results.skipped = {};
    const G = { mute: [], latin: [], wide: [], low: [] }; // AC-G1, G3, G4 и цели касания — копятся со всех листов
    const ok = (k, v, info) => { act('menu_' + k, !!v); if (!v && info !== undefined) log('   ', k + ':', typeof info === 'string' ? info : JSON.stringify(info)); };
    const skip = (k, why) => { results.skipped['menu_' + k] = why; log('пропущено', 'menu_' + k, '—', why); };
    // одна партия — одна страница со своим localStorage; две идут рядом, чтобы блок укладывался примерно в минуту
    const party = async (qs, patch) => {
      const c3 = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 1, hasTouch: true, isMobile: true, locale: 'ru-RU' });
      const p = await c3.newPage();
      watch(p);
      if (patch) await patch(p);
      const e3 = (f, a) => p.evaluate(f, a);
      const pause = (ms) => p.waitForTimeout(ms);
      const query = (view, args) => e3(([v, a]) => MK.host.query(v, a), [view, args || {}]);
      const mshot = async (name) => { await pause(200); await p.screenshot({ path: path.join(SHOTS, name + '.png') }); results.shots.push(name + '.png'); };
      const tapEl = async (sel) => { const l = p.locator(sel).filter({ visible: true }).first(); await l.scrollIntoViewIfNeeded({ timeout: 5000 }); await pause(90); await l.tap({ timeout: 5000 }); await pause(330); };
      const text = (sel) => e3((s) => { const x = [...document.querySelectorAll(s)].find((n) => n.offsetParent !== null && !n.closest('.is-closing')); return x ? x.innerText : ''; }, sel);
      const has = (sel) => e3((s) => [...document.querySelectorAll(s)].some((n) => n.offsetParent !== null && !n.closest('.is-closing')), sel);
      const clear = async () => { await e3(() => { for (let i = 0; i < 6 && MK.winOpen; i++) MK.ACT['win-close'](); MK.rp.closeAll(); MK.ACT['close-sheet'](); }); await pause(260); };
      // меню: кнопка пояса, затем вкладка — два касания (IA1)
      const belt = async (sheet, tab) => { await clear(); await tapEl(`[data-act=belt][data-sheet=${sheet}]`); await tapEl(sheet === 'court' ? `.court-tab[data-tab=${tab}]` : `#sheet .tab[data-tab=${tab}]`); await pause(150); };
      const openTab = (sheet, tab) => e3(([s, t]) => MK.ACT['menu-go']({ sheet: s, tab: t }), [sheet, tab]).then(() => pause(330));
      const ready = async () => {
        await p.waitForFunction(() => window.MK && MK.st && MK.map && MK.rp && MK.rp.court && !document.querySelector('#game').hidden, null, { timeout: 180000 });
        await pause(700);
        await e3(() => { MK.ui.resume = 'stop'; });
        await clear();
      };
      const start = async (qs) => { await p.goto(url + qs); await p.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 }); await p.tap('#btn-start'); await ready(); };
      // часы идут до условия или до срока; окна решаются по умолчанию, как в долгой партии
      const runUntil = async (cond, until, batch = 5) => {
        await clear();
        await e3((b) => { window.__mkAutoConfirm = true; MK.autoplay = true; MK.turbo = true; MK.turboBatch = b; MK.setSpeed(5); MK.setRunning(true); }, batch);
        const from = Date.now(); let hit = false;
        while (Date.now() - from < 25000) {
          const s = await e3(() => ({ date: MK.st.date, run: MK.running, win: MK.winOpen, over: MK.st.gameOver }));
          hit = cond ? await e3(cond) : false;
          if (hit || s.over || s.date >= until) break;
          if (!s.win && await e3(() => MK.rpOpen && !MK.rpEventPage)) { await e3(() => MK.rp.closeAll()); continue; }
          if (!s.run && !s.win) await e3(() => MK.setRunning(true));
          await pause(80);
        }
        for (let i = 0; i < 60; i++) {
          await e3(() => { MK.wasRunning = false; MK.resumeAfter = false; MK.setRunning(false); if (MK.winOpen) MK.resolveNow(); }); // тост живёт 4 с: окно того же дня решаем сразу
          if (await e3(() => !MK.pending && !MK.winOpen && !MK.running)) break;
          await pause(120);
        }
        await e3(() => { window.__mkAutoConfirm = false; MK.autoplay = false; MK.turbo = false; });
        return hit;
      };
      // AC-G1, G3, G4 на открытом листе: причина у каждой погашенной кнопки, без латиницы, полоса и лист помещаются
      const lint = async (name, root = '#sheet') => {
        const r = await e3((sel) => {
          const el = [...document.querySelectorAll(sel)].find((x) => x.offsetParent !== null && !x.closest('.is-closing')); if (!el) return { mute: ['нет ' + sel], latin: [], wide: [], low: [] };
          const vis = (b) => b.offsetParent !== null && b.getBoundingClientRect().height > 0;
          const btns = [...el.querySelectorAll('button')].filter(vis), strips = [...document.querySelectorAll('.court-tabs, #sheet .tabs')].filter(vis);
          return { mute: btns.filter((b) => b.disabled && !((b.querySelector('.mk-btn__reason') || {}).textContent || '').trim()).map((b) => b.textContent.trim().slice(0, 40)),
            latin: [...(el.innerText.match(/\b[A-Za-z]{4,}\b/g) || []), ...(el.innerText.match(/не моделируется|undefined|\bNaN\b|\[object/g) || [])],
            wide: [...(el.scrollWidth > el.clientWidth + 1 ? ['лист'] : []), ...strips.filter((s) => s.scrollWidth > s.clientWidth).map(() => 'вкладки')],
            low: btns.filter((b) => { const q = b.getBoundingClientRect(); return q.height < 43.5 || q.width < 43.5; }).map((b) => b.textContent.trim().slice(0, 30)) };
        }, root);
        for (const k of Object.keys(G)) for (const x of r[k]) G[k].push(name + ': ' + x);
      };
      const at = () => e3(() => MK.sheet && [MK.sheet.kind, (document.querySelector('#sheet .tab.is-on') || { dataset: {} }).dataset.tab].join('/'));
      await start(qs);
      return { c3, p, e3, pause, query, mshot, tapEl, text, has, clear, belt, openTab, ready, runUntil, lint, at };
    };
    // I7: «Над вами» и пустое место Соглядатая — на образцах ответов (?menufix=1): живой мир их сам не даёт. Идёт рядом, своей страницей.
    const spyless = async () => {
      const { c3, openTab, text, has, mshot, lint } = await party('?nosw&menufix=1', (p) => p.route('**/fixtures-realm.json', (r) => {
        // V6: вассал с расположением −60 (в живой партии такого на старте нет; счёт хоста проверяет PowerMenusM2HostTests)
        const f = JSON.parse(fs.readFileSync(path.join(DOCS, 'play', 'js', 'menus', 'fixtures-realm.json'), 'utf8')), v = f.query.vassals.vassals.find((x) => x.autonomy === 'ordinary');
        Object.assign(v, { nameRu: 'Обиженный', op: -60, opZone: 'enemy', opZoneRu: 'Враг', taxMult: 0.6, arrears: true, taxMultRu: 'недоимки ×0,60', sharePct: 12, paid: Math.round(v.gross * 12) / 100 });
        return r.fulfill({ json: f });
      }).then(() => p.route('**/fixtures-court.json', (r) => {
        const f = JSON.parse(fs.readFileSync(path.join(DOCS, 'play', 'js', 'menus', 'fixtures-court.json'), 'utf8')), q = f.query['rp.intrigue'];
        q.spymaster = null; q.against = [];
        return r.fulfill({ json: f });
      })));
      await openTab('realm', 'vassals');
      const sore = await text('#sheet-body .mrow--vassal.mrow--bad'); await lint('недоимки'); await c3.pages()[0].evaluate(() => document.querySelector('#sheet-body .mrow--vassal.mrow--bad').scrollIntoView({ block: 'center' })); await mshot('menu-vassals-arrears');
      ok('V6', /Обиженный/.test(sore) && /недоимки ×0,60/.test(sore) && /· 12 %/.test(sore) && /платит меньше: расположение −60/.test(sore), sore);
      await openTab('court', 'schemes'); await mshot('menu-schemes-nospy');
      const t = await text('#sheet-body'), r = [/Над вами/i.test(t), /Некому слушать/.test(t), await has('#sheet-body [data-act=court-witan]')];
      await c3.close();
      ok('I7', r.every(Boolean), r);
    };

    const line = (t, re) => (t.income.find((x) => re.test(x.name)) || { value: NaN }).value;
    const near = (a, b, n) => Math.abs(a - b) <= 0.01 + 0.0051 * n; // слагаемые округлены до сотых каждое

    // ── Партия 2: только смотрим, мир не меняется ──
    const looks = async () => {
      const { c3, e3, pause, query, mshot, tapEl, text, has, clear, openTab, lint, at } = await party('?nosw');
      const D = await query('domain'), V = await query('vassals'), T = await query('treasury');
      // AC-G2: одно число во Владениях, в Казне и в Войске
      await openTab('realm', 'treasury'); await lint('treasury'); await mshot('menu-treasury');
      const g2 = [await text('#sheet-body')];
      await e3(() => MK.openSheet('armies', '')); await pause(500); g2.push(await text('#sheet-body'));
      ok('G2', T.domainCounties === D.limit.used && T.domainLimit === D.limit.max && g2.every((s) => new RegExp(`Удел[\\s\\S]{0,12}${D.limit.used} из ${D.limit.max}`).test(s)) && !g2.some((s) => /в уделе/i.test(s)), g2.map((s) => (/Удел[\s\S]{0,20}/.exec(s) || [''])[0]));

      // ── Вассалы ──
      await openTab('realm', 'vassals');
      const cards = () => e3(() => [...document.querySelectorAll('#sheet-body .mrow--vassal')].map((c) => ({ id: c.dataset.id, t: c.innerText })));
      const v1 = await cards();
      ok('V1', v1.length === 4 && ['Дунгарт', 'Этельвульф', 'Эанвульф', 'Вульфхер'].every((n) => v1.some((c) => c.t.includes(n))) && v1.every((c) => {
        // вольный вассал (20 §9.5) без согласия людей не даёт: карточка говорит это словами хоста, а не долей
        const v = V.vassals.find((x) => x.id === c.id);
        return /вам [\d,]+ · \d+ %/.test(c.t) && (v.autonomy === 'free' && !v.sendsLevy ? c.t.includes(v.sendsLevyRu) : /Ополчение [\d\s]+ → вам [\d\s]+ · \d+ %/.test(c.t));
      }), v1);
      const v3 = await e3(() => [...document.querySelectorAll('#sheet-body .mpact__c')].map((c) => ({ t: c.innerText.replace(/\s+/g, ' '), off: c.disabled === true, why: (c.querySelector('.mk-btn__reason') || {}).textContent || '' })));
      ok('V3', V.contract.options.map((o) => o.taxPct + '/' + o.levyPct).join() === '20/25,30/15,10/40' && V.contract.options.every((o, i) => v3[i] && v3[i].t.includes(`налог ${o.taxPct} %`) && v3[i].t.includes(`людей ${o.levyPct} %`)) && v3.filter((c) => c.off).length === 2 && v3.filter((c) => c.off).every((c) => /престижа: 0 из 200/.test(c.why)), v3);
      const order = async (k) => { await tapEl(`#sheet-body .msort [data-key=${k}]`); return (await cards()).map((c) => c.id); };
      const sorted = (ids, f) => ids.length === V.vassals.length && ids.every((id, i) => !i || V.vassals.find((v) => v.id === ids[i - 1])[f] >= V.vassals.find((v) => v.id === id)[f]);
      ok('V4', sorted(await order('paid'), 'paid') && sorted(await order('power'), 'powerPct'));
      const first = (await cards())[0], payRe = /вам ([\d,]+) · (\d+) %/, menRe = /→ вам ([\d\s]+) · (\d+) %/g;
      await tapEl('#sheet-body .mrow--vassal .mrow__tap'); await pause(400);
      const land = await text('.mland');
      ok('V5', /Земля и подати/i.test(land) && String(payRe.exec(land)) === String(payRe.exec(first.t)) && String([...land.matchAll(menRe)].pop()) === String([...first.t.matchAll(menRe)].pop()), [land, first.t]);
      await lint('лист вассала', '[data-screen=S9R] .mland'); await mshot('menu-vassal-card');

      // ── Листы графств: чья рука ──
      const cty = {};
      for (const id of ['cty.wilton', 'cty.chichester', 'cty.winchester']) {
        await clear(); await e3((c) => MK.openSheet('county', c, 'hold'), id); await pause(600);
        cty[id] = { t: await text('#sheet'), build: await e3(() => document.querySelectorAll('#sheet-body [data-act=build], #sheet-body [data-act=found], #sheet-body .slot--empty').length) };
        await mshot('menu-county-' + id.slice(4));
      }
      ok('W6', cty['cty.wilton'].build === 0 && /Строит держатель/.test(cty['cty.wilton'].t) && cty['cty.chichester'].build === 0 && /Строить здесь нельзя/.test(cty['cty.chichester'].t), cty);
      ok('O4', /под элдорменом/.test(cty['cty.chichester'].t) && /наш удел/.test(cty['cty.winchester'].t) && /\+\s*строить/.test(cty['cty.winchester'].t) && cty['cty.winchester'].build > 0, cty);

      // ── Прежние адреса и Указатель ──
      const old = {};
      for (const t of ['titles', 'council', 'laws']) { await clear(); await e3((x) => MK.openSheet('realm', x), t); await pause(900); old[t] = await at(); }
      const laws = await e3(() => { const a = document.querySelector('#court-laws'), b = document.querySelector('#sheet-body'); if (!a) return false; const x = a.getBoundingClientRect(), y = b.getBoundingClientRect(); return x.top < y.bottom - 40 && x.bottom > y.top; });
      ok('IA3', old.titles === 'realm/domain' && old.council === 'court/witan' && old.laws === 'court/witan' && laws, [old, laws]);
      ok('IA4', /Соглядатай/.test(await text('#court-seat-Spymaster')) && !/Дозорный/.test(await text('#sheet-body')));
      await lint('witan'); await mshot('menu-witan');
      // Витан: «Назначить» появляется с выбором другого человека; у каждой задачи — строка с тем, что она даст, а не список системы
      await tapEl('[data-fold="witan:Treasurer"] > summary');
      const seat = await e3(() => {
        const s = document.querySelector('#seat-Treasurer'), b = document.querySelector('#court-seat-Treasurer .seat__do'), t = [...document.querySelectorAll('.ctask')];
        const r = [b.hidden, t.every((x) => /[А-Яа-я]{4}/.test(x.querySelector('.ctask__e').textContent)) && t.length]; s.selectedIndex = (s.selectedIndex + 1) % s.options.length; s.dispatchEvent(new Event('change', { bubbles: true })); r.push(b.hidden);
        return r.concat([...document.querySelectorAll('#sheet-body select')].filter((x) => !/^seat-/.test(x.id)).length, t.filter((x) => x.querySelector('.ctask__lands')).map((x) => x.dataset.task).join());
      });
      ok('witan_seat', seat[0] === true && seat[1] === 8 && seat[2] === false && seat[3] === 0 && seat[4] === 'Develop,Defend,Levy', seat);
      const pick = await e3(() => { const x = document.querySelector('#seat-Treasurer'); return [x.value, x.selectedOptions[0].textContent.split(' · ')[0]]; });
      const quote = await e3((c) => MK.host.forecast('appoint_quote', { seat: 'Treasurer', character: c }), pick[0]); await pause(300);
      const eff = (await text('#court-seat-Treasurer .seat__eff')).toLowerCase();
      ok('witan_preview', quote.nameRu === pick[1] && eff.includes(quote.taskRu.toLowerCase()) && eff.includes(quote.thenRu.toLowerCase()) && /к вам/.test(eff), [eff, quote]);
      // задача о земле: другое графство меняет слова итога, приказ уходит с ним, строка становится нынешней
      await tapEl('#court-seat-Treasurer [data-act=task-pick][data-task=Develop]'); await tapEl('#court-seat-Treasurer [data-task=Develop] [data-act=task-land][data-county="cty.exeter"]');
      const effect = await text('#court-seat-Treasurer [data-task=Develop] .ctask__e'); await lint('витан: задача'); await mshot('menu-witan-task');
      await tapEl('#court-seat-Treasurer [data-act=task]'); await pause(500);
      const sat = (await query('council')).seats.find((x) => x.seat.toLowerCase() === 'treasurer');
      ok('witan_task', /Эксетер/.test(effect) && sat.effectRu === effect && /поручено/.test(await text('#court-seat-Treasurer .ctask.is-on')) && await has('#court-seat-Treasurer .ctask.is-on[data-task=Develop]'), [effect, sat]);

      // ── Пожаловать: окно с прогнозом, у столицы — особое предупреждение; «Отмена» ничего не меняет ──
      const seats0 = V.vassals.length, asked = [];
      for (const g of (await query('domain')).grants.filter((x) => x.to.length).slice(0, 6)) {
        await e3(([t, to]) => MK.ACT.grant({ title: t, to }), [g.title, g.to[0].id]); await pause(300);
        const w = await text('#window'), warned = await has('#window .mwarn--strong');
        asked.push([g.capital === true, warned, /Удел|Доход/.test(w) && /Назад/.test(w)]);
        if (g.capital) { await lint('пожаловать столицу', '#window'); await mshot('menu-grant-capital'); } else if (asked.length === 1) { await lint('пожаловать', '#window'); await mshot('menu-grant'); }
        await tapEl('#window [data-act=win-close]');
      }
      ok('grant_forecast', asked.length > 0 && asked.some((x) => x[0]) && asked.every(([capital, warned, said]) => said && capital === warned) && (await query('vassals')).vassals.length === seats0, asked);

      // ── Лист открывается с начала, а «‹» возвращает на прежнее место ──
      await openTab('realm', 'works');
      await tapEl('#sheet-body [data-sec=where] > .mfold > summary'); await tapEl('#sheet-body [data-sec=where] .mhold');
      const deep = await e3(() => ({ kind: MK.sheet.kind, top: document.querySelector('#sheet-body').scrollTop, was: MK.sheet.back && MK.sheet.back.top }));
      await tapEl('#sheet-body .slot--empty'); await pause(700);
      const jumped = await e3(() => { const a = document.querySelector('#hold-build').getBoundingClientRect(), b = document.querySelector('#sheet-body').getBoundingClientRect(); return document.querySelector('#hold-build').classList.contains('is-focus') && a.top < b.bottom - 100 && a.top > b.top - 40; });
      const label = await text('#sheet-banner [data-act=sheet-back]'); await mshot('menu-holding');
      await tapEl('#sheet-banner [data-act=sheet-back]');
      const home = await e3(() => ({ top: document.querySelector('#sheet-body').scrollTop, open: !!document.querySelector('#sheet-body [data-sec=where] > .mfold[open]') }));
      ok('back', deep.kind === 'holding' && deep.top === 0 && /Стройки/.test(label) && (await at()) === 'realm/works' && home.open && deep.was > 0 && Math.abs(home.top - deep.was) < 3, [deep, label, home]);
      ok('slot_plus', jumped);
      await e3(() => { document.querySelector('#sheet-body').scrollTop = 9999; }); await e3(() => MK.ACT['close-sheet']());
      await tapEl('[data-act=belt][data-sheet=settings]');
      ok('sheet_from_top', await e3(() => document.querySelector('#sheet-body').scrollTop === 0));

      // ── Новичок: «Совет» виден и на войне, показ считает только показанное и кончается на указателе дела; указатель
      //    один и листам не мешает (прежний список «Первые шаги» убран намеренно: 21 «Завязка» §6) ──
      await clear();
      const advice = () => e3(() => ({ war: document.body.classList.contains('is-warmode'), box: getComputedStyle(document.querySelector('#advice')).display !== 'none', pill: getComputedStyle(document.querySelector('.advice-open')).display !== 'none' }));
      const a0 = await advice();
      await e3(() => { window.__mkTutorial = true; MK.ACT.tutorial(); }); await pause(700);
      const tour = [];
      for (let i = 0; i < 12 && await has('.tut__kicker'); i++) { const k = await text('.tut__kicker'), m = /Шаг (\d+) из (\d+)/i.exec(k); if (m) tour.push([Number(m[1]), Number(m[2]), await text('.tut__h')]); await tapEl('.tut [data-tut=next]'); }
      ok('tour_count', tour.length > 3 && tour.every(([n, all], i) => n === i + 1 && all === tour.length) && tour.some((x) => /Не знаете, что делать/i.test(x[2])), tour);
      ok('tour_ends_on_goal', tour.length > 0 && /Не знаете, что делать/i.test(tour[tour.length - 1][2]), tour[tour.length - 1]);
      // указатель дела: ровно один, на карте виден, под листом не торчит
      const tracker = () => e3(() => { const g = document.querySelector('#goal'), r = g.getBoundingClientRect(), top = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
        return { n: document.querySelectorAll('#goal, .goal, .tutsteps').length, shown: !g.hidden && r.height > 0, onTop: !!top && g.contains(top) }; });
      const steps = [await tracker()]; await mshot('menu-newcomer');
      await e3(() => MK.openSheet('settings', '')); await pause(300); steps.push(await tracker()); await clear();
      ok('one_tracker', steps[0].n === 1 && steps[0].shown && steps[0].onTop, steps[0]);
      ok('steps_yield', steps[0].onTop && !steps[1].onTop, steps);
      // «освоился» раньше ставил крестик на «Первых шагах»; теперь — три взятые награды (js/chapters.js → graduate). Здесь — прямо.
      await e3(() => { const k = 'mk.play.tutorial.v1'; localStorage.setItem(k, JSON.stringify(Object.assign(JSON.parse(localStorage.getItem(k) || '{}'), { stepsDone: 1 }))); MK.applyState(MK.st); }); await pause(200);
      const a1 = await advice(); let a2 = null;
      if (a1.war) { await tapEl('.advice-open'); a2 = await advice(); }
      ok('advice_seen', a0.box && (!a1.war || (a1.pill && !a1.box && a2.box)), [a0, a1, a2]);
      const index = () => e3(() => MK.ACT.belt({ sheet: 'settings' })).then(() => pause(330));
      await clear(); await tapEl('[data-act=belt][data-sheet=settings]');
      const rows = await e3(() => [...document.querySelectorAll('[data-sec=index] .mlink')].map((b) => ({ sheet: b.dataset.sheet, tab: b.dataset.tab || '' })));
      await e3(() => document.querySelector('[data-sec=index]').scrollIntoView()); await mshot('menu-index'); await lint('index', '[data-sec=index]');
      const went = [];
      for (let i = 0; i < rows.length; i++) {
        if (i) await index();
        await tapEl(`[data-sec=index] .mlink >> nth=${i}`); await pause(60);
        const now = await at(), want = rows[i].sheet + (rows[i].tab ? '/' + rows[i].tab : '');
        if (now && (rows[i].tab ? now === want : now.startsWith(rows[i].sheet + '/'))) went.push(want); else log('    указатель:', want, '→', now);
      }
      ok('IA2', rows.length === 10 && went.length === 10 && rows[0].sheet === 'chapters', [rows, went]); // десятая строка — «Главы и дела» (21 «Завязка»)
      await c3.close();
    };

    // ── Партия 1: приказы и ход времени ──
    const orders = async () => {
      const { c3, p, e3, pause, query, mshot, tapEl, text, has, clear, belt, openTab, ready, runUntil, lint, at } = await party('?nosw');
      await e3(() => localStorage.removeItem('mk.hints'));

      // ── Первый день: пять меню за два касания, подсказки, числа ──
      const MENUS = [['realm', 'works', /построек \d из \d ·\s+малых работ \d из \d/], ['realm', 'domain', /Удел \d+ из \d+/], ['realm', 'vassals', /Вассалы платят/], ['court', 'diplomacy', /союзов \d+/], ['court', 'schemes', /Защита двора/]];
      const opened = [], hints = [];
      for (const [sheet, tab, sign] of MENUS) {
        await belt(sheet, tab);
        if (sign.test(await text('#sheet-body'))) opened.push(tab);
        if (await has(`.mhint[data-hint=${tab}]`)) hints.push(tab);
        await lint(tab);
        await mshot('menu-' + tab);
        if (await has('.mhint')) await tapEl('.mhint [data-act=hint-ok]');
      }
      ok('IA1', opened.length === 5, opened);
      const D = await query('domain'), V = await query('vassals'), W = await query('realm_works'), T = await query('treasury'), DP = await query('diplomacy');
      await openTab('realm', 'domain');
      const own = /Удел (\d+) из (\d+)/.exec(await text('#sheet-body')) || [];
      ok('O1', own[1] && Number(own[1]) === D.limit.used && Number(own[2]) === D.limit.max, own);
      const inVas = V.vassals.reduce((s, v) => s + v.counties.length, 0);
      ok('O2', D.direct.counties.length === 4 && D.abstract.counties.map((c) => c.id).sort().join() === 'cty.chichester,cty.essex' && inVas === 4 && D.counties === 10, [D.direct.counties.length, D.abstract.counties.map((c) => c.id), inVas, D.counties]);
      const takes = (l) => l.reduce((s, c) => s + c.take, 0);
      ok('O3', near(takes(D.direct.counties), line(T, /свой удел/i), 4) && near(takes(D.abstract.counties), line(T, /элдорменами/i), 2), [takes(D.direct.counties), takes(D.abstract.counties), T.income]);

      // ── Дипломатия ──
      await belt('court', 'diplomacy');
      await e3(() => document.querySelectorAll('#sheet-body details').forEach((d) => { d.open = true; }));
      const groups = { ally: 'ally', neighbour: 'neighbour', foe: 'foe', far: 'far' };
      const drawn = await e3(() => [...document.querySelectorAll('#sheet-body .crow[data-act=court-person]:not(.crow--free)')].map((r) => ({ id: r.dataset.id, g: (/crow--(\w+)/.exec(r.className) || [])[1] })));
      ok('D1', drawn.length === DP.rulers.length && DP.rulers.every((r) => groups[r.group] && drawn.filter((x) => x.id === r.id && x.g === r.group).length === 1), [drawn.length, DP.rulers.length]);
      const nb = DP.rulers.find((r) => r.group === 'neighbour' && !r.alliance && !r.allianceCheck.ok) || DP.rulers.find((r) => r.group === 'neighbour' && !r.alliance);
      await tapEl(`.crow[data-id="${nb.id}"]`); await pause(400);
      const ally = await e3(() => { const b = document.querySelector('.ctreaty [data-act=ally]'); return b && { off: b.disabled, why: (b.querySelector('.mk-btn__reason') || {}).textContent || '' }; });
      ok('D3', ally && (!ally.off || /[А-Яа-я]{3}/.test(ally.why)), ally);
      await lint('правитель', '.ctreaty'); await mshot('menu-ruler');
      if (await has('.ctreaty [data-act=howattack]')) {
        await tapEl('.ctreaty [data-act=howattack]'); await pause(500);
        const war = await at(), county = await e3(() => MK.sheet && MK.sheet.target);
        ok('D5', war === 'county/war' && DP.rulers.find((r) => r.id === nb.id) && (await e3((c) => (MK.st.map.counties.find((x) => x.id === c) || {}).mine, county)) === false, [war, county]);
      } else ok('D5', false, 'нет кнопки «Как напасть?»');
      const willing = DP.rulers.find((r) => r.allianceCheck.ok);
      if (willing) {
        await belt('court', 'diplomacy');
        await e3(() => document.querySelectorAll('#sheet-body details').forEach((d) => { d.open = true; }));
        await tapEl(`.crow[data-id="${willing.id}"]`); await tapEl('.ctreaty [data-act=ally]'); await mshot('menu-diplomacy-ask');
        await tapEl('[data-screen=court-ask] .mk-btn--primary'); await pause(500);
        await belt('court', 'diplomacy');
        const al = await text('#sheet-body [data-sec=ally]');
        ok('D4', al.includes(willing.nameRu) && /договорной союз/.test(al), al);
        await mshot('menu-diplomacy-ally');
        const rel = await e3(() => MK.st.map.counties.filter((c) => c.rel === 'ally').map((c) => c.id));
        const mapped = (await query('diplomacy')).rulers.find((r) => r.id === willing.id);
        ok('D6_ally', rel.length > 0 && rel.length === mapped.counties, [rel, mapped.counties]);
      } else { skip('D4', 'никто не расположен на +25'); skip('D6_ally', 'нет союзника'); }

      // дар: цена и расположение — по выбранной сумме; лист, список и хост после дара говорят одно число
      const opOf = async (id) => (await query('diplomacy')).rulers.find((r) => r.id === id).opToUs;
      const num1 = (s) => { const m = /[+−-]?\d+/.exec(String(s).replace(/\s/g, '')); return m ? Number(m[0].replace('−', '-')) : NaN; };
      let poor = null;
      for (const r of (await query('diplomacy')).rulers) { const f = await e3((id) => MK.host.forecast('interaction', { action: 'gift', target: id, arg: 25, hook: null }), r.id); if (f.sums && f.sums[1].ok && f.sums[1].after !== f.opinion.now) { poor = { r, f }; break; } }
      if (poor) {
        await belt('court', 'diplomacy'); await e3(() => document.querySelectorAll('#sheet-body details').forEach((d) => { d.open = true; }));
        await tapEl(`.crow[data-id="${poor.r.id}"]`); await tapEl('.ctreaty [data-deed=gift]'); await pause(400);
        const said = [];
        for (const [i, s] of poor.f.sums.entries()) {
          const off = await e3((n) => { const b = document.querySelectorAll('[data-screen="S4-rp"] .rp-seg__b')[n]; return [b.disabled, (b.querySelector('.mk-btn__reason') || {}).textContent || '']; }, i);
          if (!s.ok) { said.push(off[0] && !!off[1]); continue; }
          await tapEl(`[data-screen="S4-rp"] .rp-seg__b >> nth=${i}`); await pause(250);
          said.push((await text('[data-screen="S4-rp"] [data-cost]')) === s.gold + ' золота' && num1((await text('[data-screen="S4-rp"] [data-gain]')).split('→')[1]) === s.after);
        }
        await tapEl('[data-screen="S4-rp"] .rp-seg__b >> nth=1'); await pause(250); await lint('дар', '[data-screen="S4-rp"]'); await mshot('menu-gift');
        await tapEl('[data-screen="S4-rp"] .rp-conf__foot .mk-btn'); await pause(900);
        await e3(() => MK.rp.closeTop()); await pause(300);
        const now = await opOf(poor.r.id), sheet = num1(await text('[data-screen=S9R] .rp-hero__op .rp-op b')), again = await e3(() => { const b = document.querySelector('.ctreaty [data-deed=gift]'); return b.disabled && b.querySelector('.mk-btn__reason').textContent; });
        await e3(() => MK.rp.closeTop()); await pause(600);
        const list = num1(await text(`.crow[data-id="${poor.r.id}"] .rp-op b`));
        ok('gift_one_truth', said.every(Boolean) && now === poor.f.sums[1].after && sheet === now && list === now && /снова можно с \d/.test(again || ''), { said, now, sheet, list, again, want: poor.f.sums });
      } else skip('gift_one_truth', 'нет государя, который запомнит дар');

      // ── Замыслы ──
      await clear(); await e3(() => MK.ACT['rp-schemes']({})); await pause(500);
      ok('I1', opened.includes('schemes') && (await at()) === 'court/schemes', await at());
      // от вкладки: «＋», вид, цель, «Да» — четыре касания
      await tapEl('[data-act=scheme-pick]'); await mshot('menu-schemes-wizard'); await lint('мастер', '[data-screen=S30-pick]');
      const near0 = [await text('.rp-pick')];
      await tapEl('.rp-pick [data-kind=befriend]');
      const tg = await e3(() => [...document.querySelectorAll('.rp-pick__row')].map((x) => x.innerText)); near0.push(...tg); await mshot('menu-schemes-target'); await lint('цели', '[data-screen=S30-pick]');
      await tapEl('.rp-pick__row:not([disabled])'); near0.push(await text('.rp-pick')); await mshot('menu-schemes-confirm');
      const said = (/(\d+)\s*%/.exec(await text('.rp-pick__three')) || [])[1];
      await tapEl('.rp-pick [data-go]'); await pause(500);
      let mine = (await query('rp.intrigue')).mine;
      ok('I2', tg.length > 0 && tg.every((t) => /\d+ %/.test(t)) && mine.length === 1 && /Сблизиться/.test(await text('#sheet-body')), [tg.length, mine]);
      const said4 = [[said, mine[0] && mine[0].chancePct]];
      // недобрый замысел: двое, приказ уходит с третьим; цель — самая подозрительная из доступных
      const sus = (await query('rp.scheme_targets', { scheme: 'sch.undermine' })).groups.flatMap((g) => g.rows).filter((r) => r.ok).sort((a, b) => a.chancePct - b.chancePct)[0];
      await tapEl('[data-act=scheme-pick]'); await tapEl('.rp-pick [data-kind=undermine]');
      near0.push(await text('.rp-pick'));
      for (let i = 0; i < 4 && await has('.rp-pick__more'); i++) await tapEl('.rp-pick__more'); // прочие люди — под «Показать остальных»
      await tapEl(`.rp-pick__row[data-id="${sus.id}"]`);
      const third = /В чьих глазах/i.test(await text('.rp-pick')); await mshot('menu-schemes-third');
      await e3(() => { MK.__sent = []; const s = MK.host.submit.bind(MK.host); MK.host.submit = (c) => { MK.__sent.push(c); return s(c); }; });
      await tapEl('.rp-pick__list .crow'); near0.push(await text('.rp-pick'));
      const said2 = (/(\d+)\s*%/.exec(await text('.rp-pick__three')) || [])[1];
      await tapEl('.rp-pick [data-go]'); await pause(500);
      const cmd = await e3(() => MK.__sent.find((c) => c.kind === 'start_scheme'));
      ok('I3', third && cmd && /undermine/.test(cmd.scheme) && cmd.third && cmd.third !== cmd.target, cmd);
      mine = (await query('rp.intrigue')).mine;
      said4.push([said2, (mine.find((m) => /undermine/.test(m.scheme || m.action || '') || m.hostile) || mine[1] || {}).chancePct]);
      ok('I4', mine.length === 2 && said4.every(([a, b]) => a != null && Number(a) === b), said4);
      await openTab('court', 'schemes'); await lint('замыслы идут'); await mshot('menu-schemes-mine');
      near0.push(await text('#sheet-body'));
      const sway = await query('rp.scheme_targets', { scheme: 'sch.sway' });
      near0.push(...sway.groups.flatMap((g) => g.rows).map((r) => r.monthsRu));
      ok('I5', !near0.some((t) => /≈ 0/.test(t)), near0.find((t) => /≈ 0/.test(t)));

      // ── Стройки ──
      await openTab('realm', 'works');
      const head = async () => Number((/построек (\d) из \d/.exec(await text('#sheet-body')) || [])[1]);
      const inWhere = await e3(() => document.querySelectorAll('#sheet-body [data-sec=where] > .mfold').length);
      ok('W7', inWhere === D.direct.counties.length && W.counties.filter((c) => c.tenure === 'direct').map((c) => c.county).sort().join() === D.direct.counties.map((c) => c.id).sort().join(), inWhere);
      const h0 = await head();
      await tapEl('#sheet-body [data-act=build]'); await pause(250);
      const asked = await e3(() => MK.winOpen && document.querySelector('#window').dataset.kind); await mshot('menu-works-confirm');
      await tapEl('#window [data-act=build-go]'); await pause(500);
      const run1 = (await query('realm_works')).projects;
      ok('W1', h0 === W.queue.active && (await head()) === run1.length, [h0, run1.length]);
      ok('W2', asked === 'confirm_build' && run1.length === 1 && (await text('#sheet-body [data-sec=run]')).toLowerCase().includes(run1[0].nameRu.toLowerCase()), [asked, run1]);
      await mshot('menu-works-run');
      // W3: стройка с линией ≠ 0 (прежде отмена всегда называла линию 0)
      const pickLine = async (want) => { // свободное владение и линия, как их видит игрок в листе владения
        for (const c of (await query('realm_works')).counties.filter((x) => x.tenure === 'direct')) for (const h of c.holdings) {
          const o = ((await query('holding', { id: h.id })).options || []).find(want); if (o) return { h, o };
        }
        return null;
      };
      const buildVia = async (x) => { await clear(); await e3((id) => MK.openSheet('holding', id), x.h.id); await pause(450); await tapEl(`#sheet-body [data-act=build][data-line="${x.o.line}"]:not([disabled])`); await tapEl('#window [data-act=build-go]'); await pause(400); };
      const second = await pickLine((o) => o.allowed && o.line > 0);
      if (second) {
        await buildVia(second);
        const pr = (await query('realm_works')).projects.find((x) => x.line === second.o.line && x.holding === second.h.id);
        await openTab('realm', 'works');
        const btnSel = `#sheet-body [data-act=cancel-build][data-holding="${second.h.id}"][data-line="${second.o.line}"]`;
        const label = await text(btnSel), n = Number((/вернём (\d+)/.exec(label) || [])[1]);
        const g0 = Number((await query('treasury_sheet')).gold);
        await tapEl(btnSel);
        const dlg = await e3(() => (document.querySelector('.win__text') && [...document.querySelectorAll('.win__text')].pop().textContent) || ''); await mshot('menu-works-stop');
        await e3(() => { MK.__sent = []; }); // подмена submit выше: приказ виден проверке
        await tapEl('[data-ok]'); await pause(500);
        const g1 = Number((await query('treasury_sheet')).gold), left = await e3(() => MK.st.works.projects.length), sent = await e3(() => MK.__sent.find((c) => c.kind === 'cancel_construction'));
        ok('W3', pr && pr.line !== 0 && n === pr.refund && n > 0 && Math.abs(g1 - g0 - n) < 0.011 && left === 1 && sent && sent.line === second.o.line && dlg.includes(`Вернётся ${n} зол.`) && !/не вернётся/i.test(dlg), { label, dlg, g0, g1, left, sent });
      } else skip('W3', 'нет доступной линии, кроме первой');
      // W4: заполнить очередь (или остаться без денег) — и положить следующую стройку в план
      for (let i = 0; i < 3; i++) { const x = await pickLine((o) => o.allowed); if (!x) break; await buildVia(x); }
      const wait = await pickLine((o) => !o.allowed && ['NoGold', 'QueueFull'].includes(o.refusal) && o.planAllowed);
      if (wait) {
        await clear(); await e3((id) => MK.openSheet('holding', id), wait.h.id); await pause(450);
        await tapEl(`#sheet-body [data-act=plan-build][data-line="${wait.o.line}"]`);
        const stay = await at(); await openTab('realm', 'works');
        const pl = await e3(() => { const l = document.querySelector('#sheet-body .mplan'); return l ? { head: l.closest('.sec').querySelector('h3').innerText.replace(/\s+/g, ' '), rows: [...l.querySelectorAll('li')].map((x) => x.innerText) } : null; });
        await e3(() => { const l = document.querySelector('#sheet-body .mplan'); if (l) l.scrollIntoView({ block: 'center' }); }); await mshot('menu-works-plan'); await lint('план');
        await tapEl('#sheet-body .mplan [data-act=unplan-build]');
        ok('W4', /^holding/.test(stay) && pl && /1/.test(pl.head) && /3/.test(pl.head) && pl.rows.length === 1 && pl.rows[0].includes(wait.h.nameRu) && (await query('realm_works')).plan.length === 0, [wait.o.refusal, pl]);
      } else skip('W4', 'нет линии с «мало денег» или «очередь полна», годной в план');

      // ── Месяц прошёл: счета сходятся ──
      await runUntil(null, '0867-02-03');
      const T2 = await query('treasury'), V2 = await query('vassals');
      const paid = V2.vassals.reduce((s, v) => s + v.paid, 0), inc = T2.income.reduce((s, x) => s + x.value, 0);
      ok('V2', T2.preview === false && near(paid, line(T2, /^вассалы/i), V2.vassals.length) && Math.abs(inc - T2.gross) <= 0.0101 + 0.005 * T2.income.length, [T2.date, paid, inc, T2.gross, T2.income]);

      // ── Замысел на полпути; чужие войны; стройка встала ──
      const due = await runUntil(() => !!document.querySelector('.toast[data-act=court-due]'), '0867-12-01', 2);
      if (due && await has('.toast[data-act=court-due]')) {
        await p.waitForFunction(() => { const b = document.querySelector('#badge-court'); return b && !b.hidden && Number(b.textContent) >= 1 + (MK.st.pending || 0); }, null, { timeout: 4000 }).catch(() => {});
        const n0 = await e3(() => Number(document.querySelector('#badge-court').textContent)), wait0 = await e3(() => MK.st.pending || 0);
        await tapEl('.toast[data-act=court-due]'); await pause(500);
        const seen = await has('#court-due'); await mshot('menu-schemes-due'); await lint('решить сейчас');
        await tapEl('#court-due .rp-scheme__choices .mk-btn:not([disabled])'); await pause(600);
        const q = await query('rp.intrigue'), n1 = await e3(() => (document.querySelector('#badge-court').hidden ? 0 : Number(document.querySelector('#badge-court').textContent) || 0));
        ok('I6', seen && n0 >= 1 && q.due.length === 0 && n1 === n0 - 1 && n0 - wait0 === 1, { seen, n0, n1, wait0, due: q.due.length });
      } else skip('I6', 'замысел не дошёл до половины к декабрю 867');
      // казна пустеет: пиры и дары тратят остаток, три стройки берут больше дохода
      if ((await query('realm_works')).queue.active > 0) {
        const rich = async () => Number((await query('treasury_sheet')).gold);
        const court = (await query('rp.scheme_targets', { scheme: 'sch.sway' })).groups.flatMap((g) => g.rows);
        for (let i = 0; i < court.length && await rich() > 10; i++) await e3(([id, arg]) => MK.host.submit({ kind: 'interact', action: 'gift', target: id, arg, hook: null }).then(() => MK.host.advance(1)), [court[i].id, (await rich()) >= 50 ? 50 : (await rich()) >= 25 ? 25 : 10]);
        const stood = await runUntil(async () => (await MK.host.query('realm_works', {})).projects.some((x) => x.stall && !['none', 'waiting', ''].includes(String(x.stall).toLowerCase())), '0868-03-01', 5);
        if (stood) {
          await e3(() => MK.applyState(MK.st)); await pause(700);
          const bd = await e3(() => { const b = document.querySelector('#badge-realm'); return b.hidden ? 0 : Number(b.textContent); });
          await tapEl('[data-act=belt][data-sheet=realm]'); await pause(300);
          const tb = await text('#sheet .tab[data-tab=works] .mbadge');
          await openTab('realm', 'works'); await mshot('menu-works-stalled'); await lint('стоит');
          ok('W8', bd >= 1 && Number(tb) >= 1 && /Стоит:/.test(await text('#sheet-body')), [bd, tb]);
        } else skip('W8', 'ни одна стройка не встала до марта 868');
      } else skip('W8', 'к этому дню не строится ничего');
      const other = (await query('diplomacy')).otherWars;
      if (!other.length) await runUntil(async () => (await MK.host.query('diplomacy', {})).otherWars.length > 0, '0869-01-01', 5);
      const wars = (await query('diplomacy')).otherWars;
      if (wars.length) {
        await openTab('court', 'diplomacy');
        const shown = await e3(() => document.querySelectorAll('#sheet-body .cother').length);
        ok('D6_wars', shown === wars.length && wars.every((w) => w.ours === false), [shown, wars]); await lint('чужие войны');
        await e3(() => { const w = document.querySelector('#sheet-body .cother'); if (w) w.scrollIntoView({ block: 'center' }); }); await mshot('menu-diplomacy-others');
      } else skip('D6_wars', 'до 869 г. чужих войн не случилось');

      // ── «Вся держава» и подсказки переживают перезагрузку ──
      await openTab('realm', 'works');
      await e3(() => { MK.__sent = []; });
      await tapEl('#sheet-body [data-act=auto-realm]'); await pause(400);
      const auto = await e3(() => MK.__sent.find((c) => c.kind === 'set_build_automation'));
      await e3(() => MK.autosave(true)); await clear();
      await p.reload(); await p.waitForSelector('#btn-continue:not([hidden])', { timeout: 180000 }); await p.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 }); await p.tap('#btn-continue'); await ready();
      const again = [];
      for (const [sheet, tab] of MENUS) { await openTab(sheet, tab); if (await has('.mhint')) again.push(tab); if (tab === 'works') ok('W5', auto && auto.county === null && auto.on === true && (await query('realm_works')).autoBuild.realm === true && await has('#sheet-body [data-act=auto-realm][data-on="0"]'), auto); }
      ok('G5', hints.length === 5 && again.length === 0, [hints, again]);
      await c3.close();
    };

    // ── Партия 3: правила волны M2 — удел и элдормен, вольный Корнуолл, родня за рубежом, Соглядатай, АП7 ──
    const rules = async () => {
      const { c3, e3, pause, query, mshot, tapEl, text, has, clear, openTab, runUntil, lint, at } = await party('?nosw');
      // хост говорит со страницей: все вести ролевого слоя — в __rp, приказы — в __sent
      await e3(() => { MK.__rp = []; MK.__sent = []; const a = MK.host.advance.bind(MK.host), s = MK.host.submit.bind(MK.host);
        MK.host.advance = async (...x) => { const r = await a(...x); MK.__rp.push(...((r && r.rpToasts) || []).map((t) => t.textRu)); return r; }; MK.host.submit = (c) => { MK.__sent.push(c); return s(c); }; });

      // D2: родня — с первого дня в «Союзниках», и на листе государя то же
      const DP = await query('diplomacy'), kin = DP.rulers.find((r) => r.nameRu === 'Бургред');
      await openTab('court', 'diplomacy');
      const row = await text(`#sheet-body [data-sec=ally] .crow[data-id="${kin.id}"]`), relKin = await e3(() => MK.st.map.counties.filter((c) => c.rel === 'ally').length);
      await tapEl(`.crow[data-id="${kin.id}"]`); await pause(400);
      const pact = await text('.ctreaty'); await lint('родич', '.ctreaty'); await mshot('menu-ruler-kin');
      ok('D2', kin.alliance && kin.alliance.kind === 'marriage' && /брачный союз с 853/.test(row) && row.includes(kin.alliance.helpRu) && /Брачный союз с 853/.test(pact) && relKin === kin.counties, [row, pact, relKin]);

      // Корнуолл: вольный во «Вассалах», в «Дипломатии», на листе человека и в листе графства — теми же словами
      const V = await query('vassals'), free = V.vassals.find((v) => v.autonomy === 'free');
      await openTab('court', 'diplomacy');
      const inDip = await text('#sheet-body [data-sec=free]');
      await openTab('realm', 'vassals'); await e3((id) => document.querySelector(`#sheet-body [data-id="${id}"]`).scrollIntoView({ block: 'center' }), free.id);
      const card = await text(`#sheet-body [data-id="${free.id}"]`); await mshot('menu-vassals-free');
      ok('cornwall_card', free.nameRu === 'Дунгарт' && /вольный/.test(card) && /· 10 %/.test(card) && card.includes(free.noteRu) && free.noteReliability === 'B' && await has(`#sheet-body [data-id="${free.id}"] .relchip--B`) && (free.free.consents || (card.includes(free.sendsLevyRu) && /нужно расположение \+25/.test(card))), card);
      ok('cornwall_diplomacy', DP.freeVassals.length === 1 && !DP.rulers.some((r) => r.id === free.id) && /Дунгарт/.test(inDip) && /вольный вассал/.test(inDip) && inDip.toLowerCase().includes(free.free.consentRu.toLowerCase()), inDip);
      await tapEl(`#sheet-body [data-id="${free.id}"] .mrow__tap`); await pause(400);
      const terms = await text('.mland'); await lint('вольный вассал', '.mland'); await mshot('menu-vassal-free');
      ok('cornwall_terms', free.free.termsRu.length === 6 && free.free.termsRu.every((t) => terms.includes(t)) && /^Вольность держится на титуле: /.test(free.free.termsRu[5]), terms);
      // человек открылся поверх списка: назад — тот же список на том же месте; у несогласного — «Задобрить» прямо на карточке
      const listAt = await e3(() => document.querySelector('#sheet-body').scrollTop);
      await e3(() => MK.rp.closeAll()); await pause(500);
      ok('vassal_back', (await at()) === 'realm/vassals' && listAt > 0 && (await e3(() => document.querySelector('#sheet-body').scrollTop)) === listAt, [await at(), listAt]);
      const sweet = V.vassals.filter((v) => v.arrears || (v.free && !v.free.consents && !v.free.fights)).map((v) => v.id);
      const sweetUi = await e3(() => [...document.querySelectorAll('#sheet-body [data-act=court-deed][data-deed=gift]')].map((b) => b.dataset.id));
      ok('vassal_sweeten', sweet.sort().join() === sweetUi.sort().join(), [sweet, sweetUi]);
      await clear(); await e3(() => MK.openSheet('county', 'cty.cornwall', 'hold')); await pause(600);
      const land = await text('#sheet'); await lint('Корнуолл'); await mshot('menu-county-cornwall');
      ok('cornwall_county', /Вам здесь строить нельзя/i.test(land) && /вольный вассал/.test(land) && land.includes(free.noteRu) && !(await has('#sheet-body [data-act=build], #sheet-body [data-act=found], #sheet-body [data-act=tenure], #sheet-body .slot--empty')), land);
      await clear(); await e3(() => MK.ACT['tax-ask']({ level: 'Banners' })); await pause(400);
      ok('cornwall_pact', /Вольных Ряд не касается: Дунгарт/.test(await text('#window')), await text('#window')); await lint('Ряд', '#window'); await mshot('menu-pact'); await clear();
      // V6 на живом мире: доля на карточке — ставка Ряда на множитель хоста, а не равная — с причиной
      const base = V.contract.options.find((o) => o.key === V.contract.current).taxPct;
      ok('dues_live', V.contract.opinionSteps.length === 4 && V.vassals.every((v) => Math.abs(v.sharePct - (v.free ? v.free.taxPct : base) * v.taxMult) <= 1 && (v.taxMult === 1) === !v.taxMultRu), V.vassals.map((v) => [v.sharePct, v.taxMult, v.taxMultRu]));

      // Витан, собранный сам: Воевода — мирянин и мужчина, Духовник — из духовных, если они есть при дворе, вольный вассал не сидит нигде
      const C = await query('council'), sits = async (k) => { const m = C.seats.find((x) => x.seat.toLowerCase() === k); return { name: m.memberRu, p: (await query('character', { id: m.member })) }; };
      const marshal = await sits('marshal'), chaplain = await sits('chaplain'), clergy = async (x) => { const q = await query('rp.character', { id: x.p.id }); return q.person ? q.person.clergy : null; };
      let priests = 0; for (const x of C.candidates) if ((await query('character', { id: x.id })).clergy) priests++; // духовных при дворе на старте может не быть — тогда мирянин-мужчина
      await openTab('court', 'witan'); await mshot('menu-witan-start');
      ok('council_fill', C.seats.every((x) => x.member && x.member !== '0' && x.member !== free.id) && marshal.p.sex !== 'f' && !marshal.p.female && (await clergy(marshal)) === false && ((await clergy(chaplain)) === true || (!priests && chaplain.p.sex !== 'f' && !chaplain.p.female))
        && (await text('#court-seat-Marshal')).includes(marshal.name) && (await text('#court-seat-Chaplain')).includes(chaplain.name), [marshal.name, chaplain.name, await clergy(marshal), await clergy(chaplain), priests]);

      // I8: «Беречь двор» — защита двора выше ровно на половину Тени Соглядатая
      await openTab('court', 'schemes');
      const guard = async () => Number((/Защита двора (\d+)/.exec(await text('#sheet-body')) || [])[1]), g0 = await guard(), spy = (await query('rp.intrigue')).spymaster;
      await tapEl('[data-fold="schemes:spy"] > summary');
      const said = await text('.cspyfold [data-task=GuardCourt]'); await lint('Соглядатай'); await mshot('menu-schemes-spy');
      await tapEl('.cspyfold [data-act=task-pick][data-task=GuardCourt]'); await tapEl('.cspyfold [data-task=GuardCourt] [data-act=task]'); await pause(500);
      const g1 = await guard(), half = Math.floor(spy.skill / 2); await mshot('menu-schemes-guard');
      await openTab('court', 'witan');
      ok('I8', spy.tasks.length === 3 && half > 0 && said.includes('Защита двора +' + half) && g1 === g0 + half && await has('#court-seat-Spymaster .ctask.is-on[data-task=GuardCourt]') && (await query('rp.intrigue')).spymaster.task === 'GuardCourt', [g0, g1, spy.skill, said]);

      // O5: прогноз на кнопке = окно = счёт после приказа
      await openTab('realm', 'domain');
      const chi = async () => { const d = await query('domain'); return [...d.direct.counties, ...d.abstract.counties].find((c) => c.id === 'cty.chichester'); };
      const D0 = await query('domain'), act0 = (await chi()).tenureAction, net0 = (await query('realm_works')).monthlyNet;
      const btnT = '#sheet-body [data-act=tenure][data-county="cty.chichester"]', label = await text(btnT);
      await tapEl(btnT); await pause(300);
      const win = await text('#window'); await lint('взять в удел', '#window'); await mshot('menu-tenure-take');
      const q = await e3(() => MK.host.forecast('tenure_quote', { county: 'cty.chichester', tenure: 'direct' }));
      const ru2 = (n) => (n < 0 ? '−' : '+') + Math.abs(n).toFixed(2).replace('.', ',');
      await tapEl('#window [data-act=tenure-go]'); await pause(600);
      const D1 = await query('domain'), net1 = (await query('realm_works')).monthlyNet; await mshot('menu-tenure-done');
      const placed = await has('#sheet-body [data-sec=direct] [data-id="cty.chichester"]'), mark = await has('#sheet .tab[data-tab=domain] .mbadge'), used = /Удел 5 из 4/.test(await text('#sheet-body'));
      const sent = await e3(() => MK.__sent.find((c) => c.kind === 'set_county_tenure'));
      await clear(); await e3(() => MK.openSheet('county', 'cty.chichester', 'hold')); await pause(600);
      const plus = await e3(() => [...document.querySelectorAll('#sheet-body .slot--empty')].some((b) => !b.disabled)); await lint('взятое графство');
      ok('O5', D0.limit.used === 4 && D0.limit.max === 4 && /Взять в удел/.test(label) && act0.deltaTotal === q.deltaTotal && /×0,85/.test(win) && win.includes(ru2(q.deltaTotal)) && Math.abs(q.deltaDomain + q.deltaCounty + q.deltaOther - q.deltaTotal) <= 0.021
        && sent && sent.tenure === 'direct' && D1.limit.used === 5 && used && placed && mark && plus, { label, win, q, sent, used, placed, mark, plus });
      ok('tenure_forecast', Math.abs(net1 - net0 - q.deltaTotal) <= 0.1, [net0, net1, q.deltaTotal]); // месячный итог державы — с одним знаком
      // O6: снова сменить нельзя — и на листе графства, и во «Владениях» сказано, с какого дня; столицу не отдают
      const why = (sel) => e3((s) => { const b = document.querySelector(s); return b && [b.disabled, (b.querySelector('.mk-btn__reason') || {}).textContent || '']; }, sel);
      const onSheet = await why('#sheet-body [data-act=tenure]'); await openTab('realm', 'domain');
      const again = await why(btnT), cap = await why('#sheet-body [data-act=tenure][data-county="cty.winchester"]'); await lint('удел сверх предела');
      ok('O6', again && again[0] && /снова можно с \d+ [а-я]+ 868/.test(again[1]) && onSheet && onSheet[1] === again[1] && cap && cap[0] && cap[1] === 'Столицу не отдают', [again, onSheet, cap]);

      // АП7 (раскрытый замысел — весть, окном — по выбору игрока; 24 §2.4): строки в «Когда останавливать время», окно «Раскрыт замысел», свой замысел на полпути — окном
      await openTab('settings', '');
      const mode = (k) => text(`#sheet-body [data-act=auto][data-k=${k}]`), m0 = [await mode('plot_found'), await mode('scheme_mid')];
      await e3(() => document.querySelector('#sheet-body [data-k=plot_found]').scrollIntoView({ block: 'center' })); await mshot('menu-settings-plots');
      await tapEl('#sheet-body [data-act=auto][data-k=scheme_mid]'); await tapEl('#sheet-body [data-act=auto][data-k=scheme_mid]'); // «только сообщить» → «молчать» → «остановить время»
      const set = await query('settings');
      ok('ap7_settings', /Только сообщить/.test(m0[0]) && /Только сообщить/.test(m0[1]) && set.scheme_mid === 'pause' && set.plot_found === 'toast', [m0, set.scheme_mid, set.plot_found]);
      await clear();
      await e3((v) => { MK.applyState({ ...MK.st, rpToasts: [], events: [{ kind: 'plot_found', mode: 'pause', date: MK.st.dateText, title: 'Раскрыт замысел против вас', text: 'Подорвать доверие — ' + v.nameRu + '. Соглядатай узнал о нём раньше, чем замысел дошёл до половины.', who: v.id, whoRu: v.nameRu, byGuard: true }] }); }, V.vassals.find((v) => !v.free));
      await pause(500);
      const foundWin = [await e3(() => document.querySelector('#window').dataset.kind), await text('#window')]; await lint('раскрыт замысел', '#window'); await mshot('menu-plot-found');
      await tapEl('#window [data-act=plot-open]'); await pause(500);
      ok('ap7_window', foundWin[0] === 'plot_found' && /Беречь двор/.test(foundWin[1]) && (await at()) === 'court/schemes' && !(await e3(() => MK.running)), [foundWin, await at()]);
      // «Сыскать тайну» у того, за кем тайн нет: полпути — окном АП7, исход — «Ничего не нашли», а не «удался»
      await clear();
      const goal = (await query('rp.scheme_targets', { scheme: 'sch.find_secret' })).groups.flatMap((g) => g.rows).filter((r) => r.ok).sort((a, b) => b.chancePct - a.chancePct)[0];
      const begun = goal && await e3((id) => MK.host.submit({ kind: 'start_scheme', scheme: 'sch.find_secret', target: id, third: null }).then((r) => r.status), goal.id);
      if (begun === 'queued') {
        await runUntil(() => MK.__rp.some((t) => /^(Ничего не нашли|Замысел (не )?удался|Раскрыт замысел: Сыскать)/.test(t)), '0868-06-01', 3);
        const said2 = await e3(() => MK.__rp.filter((t) => /Ничего не нашли|удался|Раскрыт замысел/.test(t))), halfway = await e3(() => (MK.winKinds || {}).scheme_mid || 0);
        ok('ap7_midpoint', halfway >= 1 || said2.some((t) => /Раскрыт/.test(t)), [halfway, said2]);
        if (said2.some((t) => t === 'Ничего не нашли: ' + goal.nameRu)) ok('nothing_found', !said2.some((t) => /Замысел удался: Сыскать/.test(t)), said2); else skip('nothing_found', 'замысел кончился иначе: ' + said2.join('; '));
      } else skip('ap7_midpoint', 'некого выведывать');
      await clear(); await openTab('court', 'schemes');
      await e3((n) => MK.applyState({ ...MK.st, events: [], rpToasts: [{ kind: 'scheme', textRu: 'Ничего не нашли: ' + n, person: null }] }), goal ? goal.nameRu : 'Вульфхер'); await pause(200);
      ok('nothing_toast', await has('.toast--info') && /Ничего не нашли/.test(await text('.toast--info'))); await mshot('menu-nothing-found');
      await c3.close();
    };

    // ── Партия 5: «Завязка» — пролог, указатель дела, «Вести меня», награда, лист главы, смена главы (21 §6) ──
    const zavyazka = async () => {
      // проверки идут без пролога (как и без показа «Как играть»), пока сами не попросят: window.__mkPrologue
      const { c3, p, e3, pause, query, mshot, tapEl, text, has, clear, openTab, ready, lint, at } = await party('?nosw', (pg) => pg.addInitScript(() => { window.__mkPrologue = true; }));
      const pro = () => e3(() => (MK.prologue ? MK.prologue.state() : null));
      const scene0 = () => p.waitForFunction(() => MK.prologue && MK.prologue.state().at === 0, null, { timeout: 60000 });

      // «Пропустить»: видна, не меньше 44 px, ведёт сразу к титульному листу главы
      ok('prologue_shown', await has('.pro__stage'));
      await scene0();
      const sk = await e3(() => { const b = document.querySelector('#prologue [data-pro=skip]'), r = b.getBoundingClientRect(); return { text: b.textContent.trim(), w: r.width, h: r.height, shown: !b.hidden }; });
      await tapEl('#prologue [data-pro=skip]'); await pause(300);
      await pause(600); ok('prologue_skip', sk.shown && sk.text === 'Пропустить' && sk.w >= 44 && sk.h >= 44 && !(await e3(() => !!document.querySelector('#prologue'))) && await has('#goal'), sk);

      // новая партия целиком: сцены листаются касанием, у каждой дата, название, одна–три строки и гравюра
      await p.reload(); await p.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 }); await p.tap('#btn-start');
      await p.waitForSelector('#prologue', { timeout: 3000 }); await ready(); await scene0();
      const n = (await pro()).of, seen = [];
      for (let i = 0; i < n; i++) {
        await p.waitForFunction((k) => MK.prologue.state().at === k, i, { timeout: 5000 }); await pause(360);
        seen.push(await e3(() => { const sc = document.querySelector('#prologue .pro__scene.is-on'), lines = [...sc.querySelectorAll('.pro__line')];
          return { date: sc.querySelector('.pro__date').textContent.trim(), title: sc.querySelector('.pro__title').textContent.trim(), lines: lines.length, words: lines.reduce((a, x) => a + x.textContent.trim().split(/\s+/).length, 0), art: !!sc.querySelector('.mk-engraving img') }; }));
        if (i === 0) {
          await mshot('zav-prologue-scene'); await lint('zav-prologue', '.pro__stage');
          await tapEl('#prologue [data-pro=src]');
          const note = await text('.pro__note');
          ok('prologue_source', (await pro()).at === 0 && /Откуда это известно/i.test(note) && /Надёжность [ABC]/.test(note), note.slice(0, 160));
          await tapEl('.pro__note [data-pro=src]');
        }
        if (i < n - 1) { await p.touchscreen.tap(195, 560); await pause(60); }
      }
      // быстрый читатель — 300 слов в минуту; на касание и взгляд на гравюру — ещё секунда на сцену (обычный, 200 слов, — около 50 с)
      const words = seen.reduce((a, x) => a + x.words + x.title.split(/\s+/).length + x.date.split(/\s+/).length, 0), readSec = Math.round(words / 300 * 60 + n);
      ok('prologue_scenes', n === 3 && seen.every((x) => x.date && x.title && x.lines >= 1 && x.lines <= 3 && x.art) && new Set(seen.map((x) => x.title)).size === n, seen);
      ok('prologue_under_40s', readSec < 40, `${words} слов, ${readSec} с`);
      // последняя сцена называет ставку и отдаёт игрока главе одной кнопкой: касание мимо кнопки её не закрывает
      await p.touchscreen.tap(195, 300); await pause(450);
      const lastSc = await pro();
      await mshot('zav-prologue-last');
      const q0 = await query('chapters');
      const lastBtn = await e3(() => [...document.querySelectorAll('#prologue .pro__scene.is-on button')].map((x) => x.textContent.trim()));
      ok('chapter_opening', lastSc.at === n - 1 && !lastSc.closed && lastBtn.length === 1 && lastBtn[0] === 'За дело', [lastSc, lastBtn]);
      await tapEl('#prologue [data-pro=go]'); await pause(700);
      ok('prologue_to_map', !(await has('.pro__stage')) && !(await e3(() => !!document.querySelector('#prologue'))) && !(await e3(() => MK.winOpen)) && await has('#goal'));

      // ── Указатель дела: ровно один, показывает следующее дело хоста, счёт и награду ──
      const goal = () => e3(() => { const g = document.querySelector('#goal'); return { mode: g.dataset.mode, deed: g.dataset.deed, text: g.innerText.replace(/\s+/g, ' '), n: document.querySelectorAll('#goal, .goal, .tutsteps').length, hidden: g.hidden }; });
      const g0 = await goal(), d1 = q0.next;
      ok('goal_next', g0.n === 1 && !g0.hidden && g0.mode === 'next' && g0.deed === d1.id && g0.text.includes(d1.titleRu) && g0.text.includes(d1.reward.textRu.split(',')[0]) && g0.text.includes(`${d1.have} из ${d1.need}`) && /Вести меня/.test(g0.text), [g0, d1.id]);
      await mshot('zav-map-goal');
      // карта не потеряла высоту: пояс с указателем и узким «Советом» не выше прежнего пояса с высокой карточкой «Совета»
      const dock = () => e3(() => { const r = document.querySelector('.dock').getBoundingClientRect(); return { h: Math.round(r.height), inset: MK.map.inset.bottom, want: Math.round(innerHeight - r.top) }; });
      const hNew = await dock();
      await e3(() => { document.body.classList.remove('has-goal'); document.querySelector('#goal').hidden = true; }); await pause(250);
      const hOld = await dock();
      await e3(() => MK.applyState(MK.st)); await pause(250);
      const hBack = await dock();
      ok('map_height', hNew.h <= hOld.h && hBack.h === hNew.h && Math.abs(hNew.inset - hNew.want) <= 2, { new: hNew, old: hOld });

      // ── «Вести меня» ведёт туда, куда велит подсказка хоста, и показывает, что нажать ──
      const navOf = (d) => d.nav.sheet + '/' + (d.nav.tab || '');
      await tapEl('#goal [data-act=goal-go]'); await pause(600);
      ok('goal_leads', (await at()) === navOf(d1) && await has('.ch-guide') && await has('#sheet-body .ch-glow'), [await at(), navOf(d1)]);
      await mshot('zav-lead-me');
      // дело первой главы — занять трёх советников: делаем его теми же касаниями, что и игрок
      for (let i = 0; i < d1.need; i++) {
        await e3(() => { const seat = [...document.querySelectorAll('#sheet-body .seat')].find((x) => x.querySelector('.seat__idle')); if (seat) seat.querySelector('.ctask__b').click(); }); await pause(250);
        await e3(() => { const b = [...document.querySelectorAll('#sheet-body [data-act=task]')].find((x) => x.offsetParent); if (b) b.click(); }); await pause(650);
      }
      await clear(); await pause(600);
      const g1 = await goal();
      // весть «Дело сделано» ждёт, пока уйдёт итог приказа («Поручено…»), и не вытесняет его
      const order = await text('#toasts'), tooSoon = await has('#toasts .toast--deed');
      await pause(1500);
      ok('goal_claimable', g1.n === 1 && g1.mode === 'claim' && g1.deed === d1.id && /Забрать/.test(g1.text) && g1.text.includes(d1.titleRu), g1);
      ok('deed_done_toast', !(await has('#toasts .toast--deed')) && !tooSoon && !(await e3(() => MK.winOpen)) && (await e3(() => window.__calm.feed().some((r) => /^Дело сделано/.test(r.text) && r.act && r.act.act === 'goal-open'))), [order, await e3(() => window.__calm.feed().map((r) => r.text))]);
      await mshot('zav-deed-ready');

      // ── Награда: приходит один раз, даже при двойном касании; печать и числа летят; повтор хост отклоняет ──
      const hud = () => e3(() => ({ prestige: MK.st.hud.prestige, piety: MK.st.hud.piety, shown: document.querySelector('#hud-prestige').textContent.replace(/\s+/g, ' ').trim(), sfx: MK.sfxStats() }));
      const h0 = await hud();
      await e3(() => { const b = document.querySelector('#goal [data-act=deed-claim]'); b.click(); b.click(); });
      await pause(520);
      const fx = await e3(() => ({ stamp: !!document.querySelector('.ch-stamp'), fly: document.querySelectorAll('.ch-fly').length })); await mshot('zav-claim');
      await pause(2900);
      const h1 = await hud(), g2 = await goal(), rw = d1.reward;
      ok('claim_reward', h1.prestige === h0.prestige + rw.prestige && h1.piety === h0.piety + rw.piety && h1.shown.startsWith(String(h1.prestige)) && g2.mode === 'next' && g2.deed !== d1.id, [h0.prestige, h1.prestige, h1.shown, rw, g2]);
      ok('claim_fx', fx.stamp && fx.fly >= 1 && !(await has('.ch-stamp')), fx);
      const twice = await e3((id) => MK.host.submit({ kind: 'claim_deed', deed: id }), d1.id);
      await pause(300);
      const h2 = await hud();
      ok('claim_once', twice.status === 'rejected' && /уже получена/.test(twice.reason || '') && h2.prestige === h1.prestige && !(await has('#goal [data-act=deed-claim]')), [twice, h2.prestige]);
      // звуки: печать прозвучала, тише музыки, а при выключенном звуке молчит
      const lvl = await e3(() => { const d = MK.music && MK.music.director, on = MK.sfxLevel(), music = d ? d.masterLevel() : null; MK.ACT['sfx-toggle'](); const off = MK.sfxLevel(), b = MK.sfxStats().played.stamp || 0; MK.sfx('stamp'); const a = MK.sfxStats().played.stamp || 0; MK.ACT['sfx-toggle'](); return { on, music, off, mute: a === b, back: MK.sfxLevel() }; });
      ok('sfx', (h1.sfx.played.stamp || 0) >= 1 && lvl.off === 0 && lvl.mute && lvl.back === lvl.on && (lvl.music == null || lvl.on <= lvl.music), [h1.sfx, lvl]);

      // ── Лист «Главы и дела»: все дела с состоянием, счётом и наградой, «зачем» и «как», главное дело, справка, тизер ──
      await clear(); await tapEl('#goal .goal__main'); await pause(500);
      const q1 = await query('chapters');
      const sh = await e3(() => { const b = document.querySelector('#sheet-body'), cards = [...b.querySelectorAll('.deed')];
        return { kind: MK.sheet && MK.sheet.kind, cards: cards.map((c) => ({ id: c.dataset.deed, state: (c.querySelector('.deed__state') || {}).textContent || '', prog: !!c.querySelector('.deed__prog .mbar') && c.querySelector('.deed__prog').textContent.trim().length > 3, rw: !!c.querySelector('.deed__rwline .rw'), why: (c.querySelector('.deed__why') || {}).textContent || '', how: (c.querySelector('.deed__how') || {}).textContent || '', lead: !!c.querySelector('[data-act=deed-lead]'), claim: !!c.querySelector('[data-act=deed-claim]'), cap: c.classList.contains('deed--cap') && /Главное дело/i.test((c.querySelector('.deed__cap') || {}).textContent || ''), next: c.classList.contains('is-next') })),
          hist: b.querySelectorAll('.chs__hist .hist').length, marks: [...b.querySelectorAll('.chs__hist .hist__m')].map((x) => x.textContent), src: [...b.querySelectorAll('.chs__hist .hist__s')].every((x) => /Источник: .{6,}/.test(x.textContent)), histHead: (b.querySelector('.chs__hist summary') || {}).textContent || '',
          teaser: (b.querySelector('.teaser b') || {}).textContent || '', tabs: [...document.querySelectorAll('#sheet .tab')].map((t) => t.dataset.tab) }; });
      const byId = Object.fromEntries(q1.chapter.deeds.map((d) => [d.id, d]));
      ok('chapter_sheet', sh.kind === 'chapters' && sh.cards.length === q1.chapter.deeds.length && sh.cards.every((c) => byId[c.id] && c.state && c.prog && c.rw && c.why.length > 10 && c.how.length > 10 && c.lead === (byId[c.id].state === 'open') && c.claim === !!byId[c.id].claimable)
        && sh.cards.filter((c) => c.cap).length === 1 && sh.cards.filter((c) => c.next).length === 1 && /получен/i.test(sh.cards.find((c) => c.id === d1.id).state), sh.cards.map((c) => [c.id, c.state, c.lead, c.claim, c.cap]));
      ok('chapter_history', /Что было на самом деле/i.test(sh.histHead) && sh.hist === q1.chapter.history.length && sh.hist > 0 && sh.marks.length === sh.hist && sh.marks.every((m) => /^[ABC]$/.test(m)) && sh.src, [sh.hist, sh.marks]);
      ok('chapter_teaser', !!q1.teaser && sh.teaser === q1.teaser.titleRu, sh.teaser);
      await lint('chapters'); await mshot('zav-chapter-sheet');
      // «Вести меня» в карточке дела — туда же, куда подсказка хоста
      const d2 = q1.next;
      await tapEl(`#sheet-body .deed[data-deed="${d2.id}"] [data-act=deed-lead]`); await pause(600);
      ok('sheet_leads', (await at()) === navOf(d2) && await has('.ch-guide'), [await at(), navOf(d2)]);
      await clear(); await openTab('chapters', 'king');
      ok('kings_deeds', (await e3(() => document.querySelectorAll('#sheet-body .deed').length)) === q1.evergreen.deeds.length && q1.evergreen.deeds.length > 0);
      await lint('chapters/king'); await mshot('zav-kings-deeds'); await clear();

      // ── Смена главы: одно окно — «Глава окончена» (что успели, что было на самом деле), затем титульный лист новой ──
      await e3(() => { window.__mkAutoConfirm = true; MK.autoplay = true; MK.shotHold = true; MK.turbo = true; MK.turboBatch = 5; MK.setSpeed(5); MK.setRunning(true); });
      let turn = false;
      for (const from = Date.now(); Date.now() - from < 90000;) {
        const w = await e3(() => ({ wait: MK.waitShot, date: MK.st.date, over: !!MK.st.gameOver, run: MK.running, win: MK.winOpen, rp: MK.rpOpen && !MK.rpEventPage }));
        if (await e3(() => window.__calm.feed().some((r) => /^Глава \S+ окончена/.test(r.text)))) { turn = true; break; }
        if (w.over || w.date > '0870') break;
        if (w.wait) await e3(() => MK.resolveNow()); else if (w.rp && !w.win) await e3(() => MK.rp.closeAll()); else if (!w.run && !w.win) await e3(() => MK.setRunning(true));
        await pause(120);
      }
      await e3(() => { window.__mkAutoConfirm = false; MK.autoplay = false; MK.shotHold = false; MK.turbo = false; MK.waitShot = null; MK.wasRunning = false; MK.resumeAfter = false; }); await pause(500);
      if (turn) {
        const fedTurn = await e3(() => window.__calm.feed().find((r) => /^Глава \S+ окончена/.test(r.text)));
        ok('chapter_turn_quiet', !(await e3(() => MK.winOpen && MK.winCur && MK.winCur.kind === 'chapter_turn')) && fedTurn.act && fedTurn.act.act === 'chapter-end', fedTurn);
        await e3(() => { for (let i = 0; i < 6 && MK.winOpen; i++) MK.ACT['win-close'](); if (MK.rp) MK.rp.closeAll(); MK.setRunning(false); MK.ACT['chapter-end']({}, null); }); await pause(900);
        const q2 = await query('chapters');
        const end = await e3(() => { const w = document.querySelector('#window'), c = w.querySelector('.chp--end'), r = c.querySelector('.chp__head').getBoundingClientRect(), wr = w.getBoundingClientRect();
          return { title: c.querySelector('.chp__title').textContent, score: c.querySelector('.chp__score').textContent, rows: c.querySelectorAll('.chp__done li').length, hist: c.querySelectorAll('.hist').length, headIn: r.top >= wr.top - 1, toasts: document.querySelectorAll('#toasts .toast--deed').length, auto: !!w.querySelector('[data-auto]'), next: !!c.querySelector('[data-chp=next]'), wins: MK.winCount }; });
        const was = q2.past[q2.past.length - 1] || {};
        ok('chapter_end', end.title === q0.chapter.titleRu && end.score.includes(`${was.done} из ${was.total}`) && end.rows === q0.chapter.deeds.length && end.hist > 0 && end.headIn && !end.toasts && end.auto && end.next, [end, was.done, was.total]);
        await mshot('zav-chapter-end'); await lint('zav-chapter-end', '#window .chp--end');
        await tapEl('#window [data-chp=next]'); await pause(500);
        const open2 = await e3(() => { const c = [...document.querySelectorAll('#window .chp')].find((x) => !x.hidden); return { end: c.classList.contains('chp--end'), title: c.querySelector('.chp__title').textContent, deeds: c.querySelectorAll('.chp__deeds li').length, btns: [...c.querySelectorAll('button:not(.mk-more__btn)')].map((b) => b.textContent.trim()), wins: MK.winCount }; });
        ok('chapter_next', !open2.end && open2.title === q2.chapter.titleRu && open2.deeds === q2.chapter.deeds.length && open2.btns.length === 1 && open2.btns[0] === 'За дело' && open2.wins === end.wins, open2);
        await mshot('zav-chapter-next'); await lint('zav-chapter-next', '#window .chp:not([hidden])');
        await tapEl('#window .chp:not([hidden]) [data-act=win-close]'); await pause(400);
        for (let i = 0; i < 20 && await e3(() => MK.winOpen || MK.pending); i++) { await e3(() => { MK.setRunning(false); if (MK.winOpen) MK.resolveNow(); }); await pause(120); }
        await e3(() => MK.setRunning(false)); await clear();
        await openTab('chapters', 'past');
        ok('past_chapters', (await e3(() => document.querySelectorAll('#sheet-body .pastch').length)) === q2.past.length && q2.past.length >= 1 && /Что было на самом деле/i.test(await text('#sheet-body')));
        await lint('chapters/past'); await mshot('zav-past-chapters'); await clear();
        // ── Наград накопилось много: указатель и лист берут их одной кнопкой, день проходит один, дважды не взять ──
        const q3 = await query('chapters');
        const ready3 = [...q3.chapter.deeds, ...(q3.carried || []), ...q3.evergreen.deeds].filter((d) => d.claimable);
        if (ready3.length >= 3) {
          const sum = ready3.reduce((a, d) => a + (d.reward.prestige || 0), 0), gold = ready3.reduce((a, d) => a + (d.reward.gold || 0), 0);
          const g3 = await goal();
          await mshot('zav-goal-claims');
          await openTab('chapters', 'now');
          const inSheet = await e3(() => { const b = document.querySelector('#sheet-body .chs__all [data-act=deed-claim-all]'); return b ? { h: Math.round(b.getBoundingClientRect().height), text: document.querySelector('#sheet-body .chs__all').textContent } : null; });
          await mshot('zav-claim-all'); await clear();
          const b3 = await e3(() => ({ p: MK.st.hud.prestige, gold: MK.st.hud.gold, date: MK.st.date, claims: MK.claims || 0 }));
          await e3(() => { const b = document.querySelector('#goal [data-act=deed-claim-all]'); b.click(); b.click(); });
          await p.waitForFunction((n) => (MK.claims || 0) > n && !MK.submitting, b3.claims, { timeout: 15000 }).catch(() => null);
          await pause(600);
          // взятая награда сама может закрыть следующее дело (престиж вырос) — поэтому смотрим на те дела, что ждали
          const q4 = await query('chapters'), all4 = [...((q4.chapter || {}).deeds || []), ...(q4.carried || []), ...q4.evergreen.deeds];
          const stuck = ready3.filter((d) => all4.some((x) => x.id === d.id && x.claimable && (x.round || 0) === (d.round || 0))).map((d) => d.id);
          const a3 = await e3(() => ({ p: MK.st.hud.prestige, gold: MK.st.hud.gold, date: MK.st.date, claims: MK.claims || 0, left: MK.st.deeds.claimable, fx: (MK.lastCelebration || {}).deed }));
          const days = Math.round((Date.parse('1' + a3.date.slice(1)) - Date.parse('1' + b3.date.slice(1))) / 864e5);
          // сверху — не вдвое: в тот же день престиж может прийти и от мира (видели +15), поэтому взятое дважды ловят число приказов и удвоенная сумма
          ok('claim_all', g3.mode === 'claims' && /Наград ждёт: \d+/.test(g3.text) && !!inSheet && inSheet.h >= 44 && !stuck.length && a3.claims - b3.claims === ready3.length && a3.p - b3.p >= sum && a3.p - b3.p < 2 * sum && a3.gold - b3.gold >= gold && days === 1 && a3.fx === 'all', [g3, inSheet, b3, a3, sum, gold, days, stuck]);
          await pause(1800);
        } else skip('claim_all', 'к смене главы наград накопилось меньше трёх: ' + ready3.length);
      } else skip('chapter_end', 'глава не сменилась за отведённое время');

      // ── «Продолжить»: пролога нет, указатель на месте ──
      await e3(() => MK.autosave(true)); await clear();
      await p.reload(); await p.waitForSelector('#btn-continue:not([hidden])', { timeout: 180000 }); await p.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 }); await p.tap('#btn-continue');
      const early = await p.waitForSelector('#prologue', { timeout: 1500 }).then(() => true, () => false);
      await ready(); await pause(1200);
      ok('prologue_not_on_continue', !early && !(await e3(() => !!document.querySelector('#prologue') || !!MK.prologue)) && (await goal()).n === 1 && !(await goal()).hidden, early);
      await c3.close();
    };

    const parts = await Promise.allSettled([orders(), looks(), spyless(), rules()]);
    parts.push(...await Promise.allSettled([zavyazka()])); // после остальных и одна: в ней долгий прогон до конца главы
    parts.forEach((r, n) => { if (r.status === 'rejected') { act('menu_block_' + ['orders', 'looks', 'spyless', 'rules', 'zavyazka'][n], false); log('блок меню оборвался:', r.reason && (r.reason.stack || r.reason.message)); } });
    ok('G1', !G.mute.length, G.mute); ok('G3', !G.latin.length, G.latin); ok('G4', !G.wide.length, G.wide); ok('touch44', !G.low.length, G.low);
    log('меню державы и двора:', Object.keys(results.actions).filter((k) => k.startsWith('menu_') && results.actions[k]).length, 'да, пропущено', Object.keys(results.skipped).length, 'за', Math.round((Date.now() - t0) / 1000), 'с');
  }

  // --war-only: только стенд Ратного стола; --menus-only: только меню державы и двора (быстрые проверки экранов)
  if (process.argv.includes('--war-only') || process.argv.includes('--menus-only')) {
    if (process.argv.includes('--war-only')) await warFixturePass(); else await menusPass();
    fs.writeFileSync(path.join(SHOTS, 'check-result.json'), JSON.stringify(results, null, 2));
    await browser.close(); srv.close();
    const bad = Object.entries(results.actions).filter(([, v]) => !v).map(([k]) => k);
    log('действия:', JSON.stringify(results.actions)); log('ошибки консоли:', results.errors.length); for (const e of results.errors.slice(0, 20)) log('  ', e);
    process.exit(results.errors.length ? 1 : bad.length ? 3 : 0);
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

  // ── Кто есть кто: стяги и фишки цветом отношения, легенда, туман (жалоба владельца) ──
  {
    // табличка стяга: своё — синий тон, угроза (Великое войско) — рыжий; фишки ленты тоже разного цвета
    const rel = await ev(() => {
      const cv = document.querySelector('#map .map__over'); const g = cv.getContext('2d'); const k = cv.width / cv.clientWidth;
      const px = (h) => { const p = h.plate; if (!p) return null; const d = g.getImageData(Math.round((p.x + 3) * k), Math.round((p.y + p.h / 2) * k), 1, 1).data; return [d[0], d[1], d[2]]; };
      const hit = (r) => MK.map.armyHits.find((h) => h.rel === r);
      const chip = (r) => { const c = document.querySelector('#warstrip .wchip--' + r); return c ? getComputedStyle(c).backgroundColor : null; };
      return { mine: hit('mine') ? px(hit('mine')) : null, threat: hit('threat') ? px(hit('threat')) : null, neutral: hit('neutral') ? px(hit('neutral')) : null, chipMine: chip('mine'), chipThreat: chip('threat'), rels: [...new Set(MK.map.armyHits.map((h) => h.rel))] };
    });
    results.whoisBanners = rel;
    const blue = (c) => !!c && c[2] > c[0] + 25;
    const orange = (c) => !!c && c[0] > c[2] + 50 && c[0] > 100;
    act('whois_banner_colors', blue(rel.mine) && orange(rel.threat) && (!rel.chipMine || rel.chipMine !== rel.chipThreat));
    // легенда «Кто есть кто» — у карты, одно касание
    await page.tap('.fitbtn--legend');
    await page.waitForTimeout(500);
    await shot('whois-legend');
    const lg = await ev(() => { const p = document.querySelector('#mkpop[data-kind=legend]'); return p ? { rows: p.querySelectorAll('.lg__row').length, text: p.innerText } : null; });
    act('whois_legend', !!lg && lg.rows >= 9 && /Союзники/.test(lg.text) && /Враги/.test(lg.text) && /Угроза/.test(lg.text) && /Чужие/.test(lg.text) && /Неведомо/.test(lg.text));
    await clickIn('#mkpop [data-act=pop-close]');
    // туман: хост прислал fog — свои графства известны, неведомое есть, рендерер его рисует; нет fog — пропуск
    const fog = await ev(() => {
      const cs = MK.st.map.counties; if (!cs.some((c) => c.fog)) return null;
      return { unknown: cs.filter((c) => c.fog === 'unknown').length, mineFogged: cs.filter((c) => c.mine && c.fog !== 'known').length, rendered: !!MK.map.fogSig, mineRel: cs.filter((c) => c.mine && MK.st.rel.fog[c.id] !== 'known').length };
    });
    results.whoisFog = fog;
    if (fog) act('whois_fog', fog.unknown > 0 && fog.mineFogged === 0 && fog.mineRel === 0 && fog.rendered);
    else log('туман: хост не прислал counties[].fog — проверка тумана пропущена');
    await whois();
  }

  // ── 1. Стройка: «Совет» → S2 → S3 → S4 → молот на карте ─────────────────
  // в режиме войны (Великое войско в ≤ 4 переходах, 19 §2.6) советы свёрнуты в «?» ленты — раскрываем, как игрок
  if (await ev(() => document.body.classList.contains('is-warmode') && !document.body.classList.contains('is-advice'))) await click('#warstrip [data-act=war-help]');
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
  act('build_seen_window_closed', !seen.win);
  act('build_seen_toast_on_top', !!okToast && okToast.onTop);
  act('build_seen_gold_drop', gold1 < gold0);
  act('build_seen_slot_status', /0\/\d+ мес\./.test(seen.slot) && /ждёт 1 \S+/.test(seen.slot) && /готово 1 \S+ \d+/.test(seen.line) && !/waiting|none/i.test(seen.slot + seen.line));
  // поверх листа подсказки нет: её кнопка закрывала «Строить» и «Закрыть»; она приходит, как только лист закрыт
  const early = seen.ts.some((t) => /Время стоит/.test(t.text));
  // занятое владение: у линии, которой здесь не построить, — своя причина, а не цена «на потом» (UAT BUILD-09)
  act('build_busy_rows_honest', await ev(() => [...document.querySelectorAll('#sheet-body .opt')].filter((o) => /Стрельбища/.test(o.textContent)).every((o) => !/зол\./.test(o.textContent))));
  // приказ при стоящих часах сразу записан в автосохранение (UAT V-01: после перезагрузки — тот же день)
  await page.waitForTimeout(400);
  act('autosave_on_paused_order', await ev(() => { try { return JSON.parse(localStorage.getItem('mk.play.save.v2')).date === MK.st.date; } catch (e) { return false; } }));
  await closeSheet();
  await page.waitForTimeout(900);
  const late = await ev(() => [...document.querySelectorAll('#toasts .toast')].some((t) => /Время стоит/.test(t.textContent) && /Пустить время/.test(t.textContent)));
  act('build_seen_paused_hint', !early && late && seen.calling);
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
  const askedGrant = await clickIn('#sheet-body [data-act=grant]');
  await page.waitForSelector('#window[data-kind=confirm_grant]', { timeout: 5000 }).catch(() => {});
  await page.waitForTimeout(400);
  // сперва прогноз: пока игрок не подтвердил, земля его, а в окне — предел, доход и «назад нельзя»
  act('grant_asks_first', askedGrant && await ev((b) => /Удел[\s\S]*Доход[\s\S]*Назад/.test((document.querySelector('#window[data-kind=confirm_grant]') || {}).innerText || '')
    && JSON.stringify(MK.st.map.counties.filter((c) => c.vassal).map((c) => c.id)) === b, before));
  await shot('s6-grant-confirm');
  const granted = await clickIn('#window [data-act=grant-go]');
  await closeSheet();
  await ev(() => MK.setRunning(true)); await page.waitForTimeout(1200); await ev(() => MK.setRunning(false)); await settle();
  const after = await ev(() => JSON.stringify(MK.st.map.counties.filter((c) => c.vassal).map((c) => c.id)));
  act('grant_title', granted && before !== after);
  await ev(() => MK.map.fit(MK.st.map.counties.filter((c) => c.mine).map((c) => c.id)));
  await page.waitForTimeout(1500);
  await shot('s1-map-vassal-shade');

  // ── Меню державы и двора (20 §8.5): блок после S6, своя партия ────────────
  await menusPass();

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
  // строка войн под HUD — снимок на стоящих часах (снимок во время хода сдвигал бы дни приказов проверки)
  await whois();
  if (await ev(() => !!document.querySelector('#warstrip .wpill'))) await shot('whois-war-bar');
  if (wooed) act('marry', await ev(async () => { const c = await MK.host.query('character', {}); const f = (c.family || []); const m = await MK.host.query('matchmaker', {}); return f.length > 0 && (!!m.subjectBlockerRu || true); }));

  // ── 7. Поход в три касания (19 §3.1): стяг → графство → «Выступить» ──
  act('war_view', await ev(() => !!(MK.st.war && Array.isArray(MK.st.war.armies) && MK.st.war.armies.every((a) => a.label && a.rel))));
  const army = await ev(() => (MK.st.war.armies.find((a) => a.rel === 'mine' && a.state !== 'Mustering') || {}).id);
  if (army) {
    await ev((id) => MK.openSheet('army', id), army);
    await page.waitForTimeout(800);
    await shot('s7-army');
    await closeSheet();
    // касание 1: свой стяг на карте
    await ev((id) => MK.map.focusArmy(id, { ms: 0 }), army);
    await page.waitForTimeout(700);
    const mapXY = async (f, a) => { const r = await ev(f, a); if (!r) return null; const o = await ev(() => { const b = document.querySelector('#map').getBoundingClientRect(); return [b.left, b.top]; }); return [o[0] + r[0], o[1] + r[1]]; };
    let taps = 0;
    const bxy = await mapXY((id) => { const h = MK.map.armyHits.find((x) => x.id === id); return h ? [h.x + h.w / 2, h.y + 24] : null; }, army);
    if (bxy) { await page.mouse.click(bxy[0], bxy[1]); taps++; }
    await page.waitForTimeout(900);
    const card = await ev(() => !document.querySelector('#armycard').hidden && !!MK.map.reach);
    await shot('s1-war-select');
    // касание 2: соседнее графство по суше, где не стоит другой стяг: касание стяга выбрало бы его, а не графство
    const to = await ev((id) => { const a = MK.st.war.armies.find((x) => x.id === id); const c = MK.static.counties.find((x) => x.id === a.loc); const land = (c && c.adj || []).filter((e) => !e.sea).map((e) => e.to); const free = land.filter((t) => !MK.st.map.armies.some((x) => x.loc === t)); const adj = free.length ? free : land; const mine = adj.filter((t) => (MK.st.map.counties.find((k) => k.id === t) || {}).mine); return (mine[0] || adj[0] || 'cty.reading'); }, army);
    // соседнее графство может лежать за краем экрана (Кентербери → Чичестер): сначала показать его, выбор стяга остаётся
    await ev((c) => MK.map.focusId(c), to);
    await page.waitForTimeout(900);
    const cxy = await mapXY((c) => MK.map.screenOf(c), to);
    if (cxy) { await page.mouse.click(cxy[0], cxy[1] + 6); taps++; }
    await page.waitForTimeout(1300);
    await shot('s1-order-path');
    const planned = await ev(() => !!(MK.war.sel && MK.war.sel.plan && MK.map.preview));
    // касание 3: «Выступить»
    const go = await clickIn('#armycard [data-act=war-go]');
    if (go) taps++;
    await page.waitForTimeout(800);
    const sent = await ev(() => !!(MK.war.lastOrder && MK.war.lastOrder.cmd.kind === 'move_army'));
    log('поход:', { card, planned, go, sent, taps, to });
    act('move', sent);
    act('march_3_taps', sent && taps <= 3 && card && planned);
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
    // не дольше двух игровых лет: враг мог уйти, а мир — наступить
    const y0 = await ev(() => Number(MK.st.date.slice(0, 4)));
    await playUntil((y) => (MK.winKinds && (MK.winKinds.battle_report || MK.winKinds.battle_start)) || Number(MK.st.date.slice(0, 4)) > y + 2, 120000, 'битва', y0);
  }
  act('attack', !!(await ev(() => MK.winKinds && (MK.winKinds.battle_report || MK.winKinds.battle_start))) || fought);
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
  await whois();
  if (await ev(() => !!document.querySelector('#warstrip .wpill'))) await shot('whois-war-bar-later');
  const why = await ev(() => { const b = document.querySelector('#advice-why'); if (b && !b.hidden) { b.click(); return true; } return false; });
  if (why) await shot('s1-advice-why');
  // «Итог года» — тихое окно (docs/dev/event-pace.md): рядом с другим окном он уходит вестью. Ждём сам итог, а не окно,
  // иначе проверка гнала партию на сто лет вперёд
  const yearsBefore = await ev(() => MK.st.date);
  await playUntil((d0) => (MK.winKinds && MK.winKinds.year) || Number(MK.st.date.slice(0, 4)) > Number(String(d0).slice(0, 4)) + 1, 240000, 'итог года', yearsBefore);
  await ev(() => MK.host.configure({ year: 'toast' }));

  // ── Сохранить → перезагрузить → «Продолжить» (AC-P-30) ──────────────────
  await stopClock();
  const saved = await ev(async () => { await MK.autosave(true); const s = JSON.parse(localStorage.getItem('mk.play.save.v2')); return { hash: MK.st.hash, date: MK.st.date, saveHash: s.hash, saveDate: s.date }; });
  await page.reload();
  await page.waitForSelector('#btn-continue:not([hidden])', { timeout: 180000 });
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
  await shot('s0-continue');
  await click('#btn-continue');
  await page.waitForFunction(() => window.MK && MK.st && MK.map, null, { timeout: 180000 });
  await page.waitForTimeout(1500);
  const loaded = await ev(() => ({ hash: MK.st.hash, date: MK.st.date, ok: MK.loadHashOk }));
  results.save = { saved, loaded };
  act('save_continue', loaded.ok && saved.saveHash === saved.hash && loaded.hash === saved.hash && loaded.date === saved.date);
  await shot('s1-after-continue');
  await settle();

  // ── «Сохранения»: кнопка у карты → слот 2 → перезагрузка → «Загрузить…» → слот 2 → тот же день и хеш ──
  {
    await stopClock();
    await page.tap('.fitbtn--save');
    await page.waitForTimeout(600);
    const open = await ev(() => ({ open: !!document.querySelector('#saves .saves'), running: MK.running, slots: document.querySelectorAll('#saves .saves__row').length }));
    await clickIn('#saves [data-act=save-slot][data-slot="2"]');
    await page.waitForTimeout(800);
    await shot('saves-slot2-saved');
    const s2 = await ev(() => { const v = JSON.parse(localStorage.getItem('mk.play.save.slot.2') || 'null'); return { date: MK.st.date, hash: MK.st.hash, v: v && { date: v.date, hash: v.hash, savedAt: v.savedAt, ruler: v.ruler, realm: v.realm, dateText: v.dateText }, toast: [...document.querySelectorAll('#toasts .toast')].map((t) => t.textContent).join(' | ') }; });
    await clickIn('#saves [data-act=saves-close]');
    // старое одно «Сохранить сейчас» переезжает в слот 1 при запуске
    await ev(() => { localStorage.removeItem('mk.play.save.slot.1'); localStorage.setItem('mk.play.save.manual.v1', localStorage.getItem('mk.play.save.slot.2')); });
    await page.reload();
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
    await page.waitForSelector('#btn-load:not([hidden])', { timeout: 30000 });
    const mig = await ev(() => ({ slot1: !!localStorage.getItem('mk.play.save.slot.1'), old: !!localStorage.getItem('mk.play.save.manual.v1') }));
    await shot('s0-load-button');
    await click('#btn-load');
    await page.waitForTimeout(500);
    await shot('s0-saves-list');
    await clickIn('#saves [data-act=load-slot][data-slot="2"]');
    await page.waitForFunction(() => window.MK && MK.st && MK.map && !document.querySelector('#game').hidden, null, { timeout: 180000 });
    await page.waitForTimeout(1500);
    const l2 = await ev(() => ({ date: MK.st.date, hash: MK.st.hash, ok: MK.loadHashOk }));
    results.saveSlots = { open, s2, mig, l2 };
    act('saves_sheet_pauses', open.open && !open.running && open.slots >= 4);
    act('saves_slot_meta', !!s2.v && s2.v.date === s2.date && !!s2.v.savedAt && !!s2.v.ruler && !!s2.v.dateText && /Сохранено: .+ · слот 2/.test(s2.toast));
    act('saves_migrate_manual', mig.slot1 && !mig.old);
    act('saves_slot2_reload', l2.ok && l2.date === s2.date && l2.hash === s2.hash);
    await settle();
  }

  // ── Сохранение старых правил войны (19 §11.2): одна спокойная весть, без окна и без красной вести ──
  {
    const v1 = fs.readFileSync(path.join(DOCS, '..', 'tests', 'MK.Play.Tests', 'Fixtures', 'save_v1_867.json'), 'utf8');
    const mine = await ev(() => localStorage.getItem('mk.play.save.v2'));
    await ev((t) => localStorage.setItem('mk.play.save.v2', t), v1);
    await page.reload();
    await page.waitForSelector('#btn-continue:not([hidden])', { timeout: 180000 });
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
    await click('#btn-continue');
    await page.waitForFunction(() => window.MK && MK.st && MK.map && document.querySelector('#toasts .toast'), null, { timeout: 180000 }).catch(() => {});
    await page.waitForTimeout(300);
    const old = await ev(() => ({ kind: MK.winCur && MK.winCur.kind, open: MK.winOpen, told: [...document.querySelectorAll('#toasts .toast')].some((t) => /по новым правилам/.test(t.textContent)), red: [...document.querySelectorAll('#toasts .toast')].some((t) => /хеш сохранения/.test(t.textContent)) }));
    await shot('s0-old-rules');
    results.oldSave = old;
    act('old_save_notice', old.told && old.kind !== 'old_rules' && !old.red);
    await ev((t) => localStorage.setItem('mk.play.save.v2', t), mine);
    await page.reload();
    await page.waitForSelector('#btn-continue:not([hidden])', { timeout: 180000 });
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
    await click('#btn-continue');
    await page.waitForFunction(() => window.MK && MK.st && MK.map, null, { timeout: 180000 });
    await page.waitForTimeout(1500);
    await settle();
  }

  // строка войн: наша война видна алой, чужие — бурыми (не алыми); война Великого войска с Нортумбрией — чужая
  results.whois = whoisSeen;
  log('кто есть кто:', JSON.stringify(whoisSeen));
  act('whois_war_banner', whoisSeen.mine > 0 && whoisSeen.mineMiss === 0);
  act('whois_others_chip', whoisSeen.others > 0 && whoisSeen.othersMiss === 0 && whoisSeen.othersRed === 0);
  act('whois_others_ga_northumbria', whoisSeen.gaNorth > 0 && whoisSeen.gaNorthPill === whoisSeen.gaNorth);

  // ── Стенд Ратного стола (?warfix=1): приёмка 19 §13 П1–П4, П6, П7 на фикстурах ────
  await warFixturePass();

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
  const stopped = await stopClock();
  await shot('long-end');
  const years = Number(end.date.slice(0, 4)) - startYear;
  results.long.weddings = weddings;
  log('долгая партия:', startYear, '→', end.date, end.gameOver ? '(конец рода)' : '', 'свадеб по совету', weddings, 'за', results.long.sec, 'с');
  act('long_run_200y', years >= MIN_YEARS);
  act('succession', !!(end.kinds && end.kinds.death));
  // сохранение долгой партии тоже продолжается с тем же хешем
  // (сохраняется тот мир, что на экране: хеш и день сохранения — те же, что у MK.st, и загрузка приходит к ним же)
  const longSave = await ev(async () => {
    const before = { hash: MK.st.hash, date: MK.st.date };
    await MK.autosave(true);
    const text = localStorage.getItem('mk.play.save.v2');
    const meta = JSON.parse(text);
    const r = await MK.host.load('bi-867', text);
    return { ok: r.hashMatches, hash: r.state.hash, date: r.state.date, before, saveHash: meta.hash, saveDate: meta.date, still: !MK.running && !MK.pending };
  });
  results.longSave = { ...longSave, stopped };
  if (!(longSave.ok && longSave.saveHash === longSave.before.hash && longSave.hash === longSave.before.hash)) log('долгое сохранение:', JSON.stringify(results.longSave));
  act('long_save_continue', stopped && longSave.ok && longSave.saveHash === longSave.before.hash && longSave.saveDate === longSave.before.date && longSave.hash === longSave.before.hash && longSave.date === longSave.before.date);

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
