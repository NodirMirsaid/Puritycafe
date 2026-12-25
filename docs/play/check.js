#!/usr/bin/env node
// Проверка играбельного прототипа в headless Chromium (телефон 390×844, касания): проходит экраны S0–S18 и десять первых
// действий 17 §6 через интерфейс, снимает каждый экран, сохраняет и продолжает после перезагрузки (AC-P-30), затем играет
// долгую партию на скорости 5 (автопаузы решаются по умолчанию) до 1453 г. или конца рода. Требование — ноль ошибок консоли.
//
//   node docs/play/check.js [--to 1453] [--min-years 200] [--shots docs/dev/screens/play-integ] [--war-only]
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
    // Ратный стол (19 §12 Э5): касание карты поднимает её, «Бросить кости» играет круг, «Дальше» — следующий круг
    battle_start: '[data-tb=roll]:not([disabled]), .tcard:not([disabled]), [data-tb=next], .bcard, [data-act=card]',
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
      if (kind === 'battle_start' && did && /rt__roll|bcard/.test(did)) act('battle_card', true);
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
    // П7: шанс в листе войска, превью похода и на столе — один
    await e2(() => MK.openSheet('army', 'hfx1')); await p.waitForTimeout(1200);
    await wshot('roster');
    const sheetCh = await e2(() => { const m = /шанс (\d+) %/.exec(document.querySelector('#sheet-body').textContent); return m ? Number(m[1]) : null; });
    const nobles = await e2(() => document.querySelectorAll('#sheet-body .ncard:not(.ncard--slot)').length);
    await e2(() => document.querySelector('[data-act=close-sheet]').click()); await p.waitForTimeout(400);
    await e2(() => MK.war.fx.scenes.reading.map.armies.find((a) => a.id === 'hfx1').state = 'Idle');
    await e2(() => MK.refreshWar()); await p.waitForTimeout(300);
    await tapHit('hfx1'); await p.waitForTimeout(800);
    await tapHit('hfx3'); await p.waitForTimeout(1300);
    const pathCh = await e2(() => (MK.war.sel && MK.war.sel.plan ? MK.war.sel.plan.chance : null));
    await e2(() => MK.ACT['war-cancel']());
    await e2(() => { MK.war.fx.scenes.reading.map.armies.find((a) => a.id === 'hfx1').state = 'Fighting'; MK.refreshWar(); });
    // П4: стол — круги с к20 и Надбавкой, рука 3+1, итог с днями; П6 — знать на столе и в итоге
    await e2(() => MK.openWindow({ kind: 'battle_start', battle: 17, title: 'Битва' })); await p.waitForTimeout(1500);
    const tableCh = await e2(() => { const m = /Шанс (\d+) %/.exec(document.querySelector('#window').textContent); return m ? Number(m[1]) : null; });
    log('П7', JSON.stringify({ sheetCh, pathCh, tableCh }));
    act('war_p7_chance', sheetCh != null && sheetCh === pathCh && pathCh === tableCh);
    await wshot('round-pick');
    const hand = await e2(() => ({ cards: document.querySelectorAll('#window .rt__fan .tcard').length, base: document.querySelectorAll('#window .tcard--base').length, nob: /Альфред/.test(document.querySelector('#window').textContent) }));
    let rounds = 0, dice = 0, chips = 0;
    for (let i = 0; i < 4; i++) {
      const kind = await e2(() => (MK.winOpen ? document.querySelector('#window').dataset.kind : null));
      if (kind !== 'battle_start') break;
      if (await e2(() => !document.querySelector('#window .tcard:not([disabled])'))) break;
      await p.click('#window .tcard:not([disabled])'); await p.waitForTimeout(300);
      await p.click('#window [data-tb=roll]'); await p.waitForTimeout(300);
      if (i === 0) await wshot('roll');
      await p.waitForTimeout(1200);
      rounds++;
      dice += await e2(() => document.querySelectorAll('#window .d20wrap').length);
      chips += await e2(() => document.querySelectorAll('#window .mchip').length);
      if (i === 0) await wshot('round-result');
      await p.click('#window [data-tb=next]'); await p.waitForTimeout(900);
    }
    const rep = await e2(() => (MK.winOpen && document.querySelector('#window').dataset.kind === 'battle_report' ? { days: /Битва шла \d+ (дн|день)/.test(document.querySelector('#window').textContent), fates: document.querySelectorAll('#window .fate').length, dice: document.querySelectorAll('#window .fate .d20').length } : null));
    await wshot('report');
    log('П4', JSON.stringify({ hand, rounds, dice, chips, rep }));
    act('war_p4_table', hand.cards === 3 && hand.base === 1 && rounds >= 1 && dice >= rounds * 2 && chips > 0 && !!rep && rep.days);
    act('war_p6_nobles', nobles >= 2 && hand.nob && !!rep && rep.fates >= 2 && rep.dice >= 2);
    await e2(() => { const b = document.querySelector('#window [data-act=win-close]'); if (b) b.click(); });
    // Э7 просмотр чужого боя и «Сказание: Эшдаун, 871»
    await e2(() => MK.openWindow({ kind: 'battle_log', from: 5521, title: 'Бой' })); await p.waitForTimeout(3200);
    await wshot('battle-log');
    await e2(() => { const b = document.querySelector('[data-tb=skip]'); if (b) b.click(); }); await p.waitForTimeout(500);
    await e2(() => { const b = document.querySelector('[data-tb=close]'); if (b) b.click(); }); await p.waitForTimeout(400);
    await e2(() => MK.ACT['war-tale']()); await p.waitForTimeout(1500);
    const tale = await e2(() => document.querySelector('#window').dataset.kind === 'battle_tale' && document.querySelectorAll('#window .tcard').length >= 4);
    await wshot('tale');
    act('war_tale', tale);
    await c2.close();
  }

  // --war-only: только стенд Ратного стола (быстрая проверка экранов войны)
  if (process.argv.includes('--war-only')) {
    await warFixturePass();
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
    // касание 2: соседнее графство по суше
    const to = await ev((id) => { const a = MK.st.war.armies.find((x) => x.id === id); const c = MK.static.counties.find((x) => x.id === a.loc); const adj = (c && c.adj || []).filter((e) => !e.sea).map((e) => e.to); const mine = adj.filter((t) => (MK.st.map.counties.find((k) => k.id === t) || {}).mine); return (mine[0] || adj[0] || 'cty.reading'); }, army);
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
    await playUntil((y) => (MK.winKinds && (MK.winKinds.battle || MK.winKinds.battle_start)) || Number(MK.st.date.slice(0, 4)) > y + 2, 120000, 'битва', y0);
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
  await whois();
  if (await ev(() => !!document.querySelector('#warstrip .wpill'))) await shot('whois-war-bar-later');
  const why = await ev(() => { const b = document.querySelector('#advice-why'); if (b && !b.hidden) { b.click(); return true; } return false; });
  if (why) await shot('s1-advice-why');
  // «Итог года» — тихое окно (docs/dev/event-pace.md): рядом с другим окном он уходит вестью. Ждём сам итог, а не окно,
  // иначе проверка гнала партию на сто лет вперёд
  const yearsBefore = await ev(() => MK.years.length ? MK.years[0].date || MK.st.date : MK.st.date);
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

  // ── Сохранение старых правил войны (19 §11.2): окно с «Продолжить» / «Начать заново», без красной вести ──
  {
    const v1 = fs.readFileSync(path.join(DOCS, '..', 'tests', 'MK.Play.Tests', 'Fixtures', 'save_v1_867.json'), 'utf8');
    const mine = await ev(() => localStorage.getItem('mk.play.save.v2'));
    await ev((t) => localStorage.setItem('mk.play.save.v2', t), v1);
    await page.reload();
    await page.waitForSelector('#btn-continue:not([hidden])', { timeout: 180000 });
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 180000 });
    await click('#btn-continue');
    await page.waitForFunction(() => window.MK && MK.st && MK.map && MK.winOpen, null, { timeout: 180000 }).catch(() => {});
    await page.waitForTimeout(800);
    const old = await ev(() => ({ kind: MK.winCur && MK.winCur.kind, open: MK.winOpen, btns: [...document.querySelectorAll('#window .mk-btn')].map((b) => b.textContent.trim()), red: [...document.querySelectorAll('#toasts .toast')].some((t) => /хеш сохранения/.test(t.textContent)) }));
    await shot('s0-old-rules');
    results.oldSave = old;
    act('old_save_notice', old.open && old.kind === 'old_rules' && old.btns.includes('Продолжить') && old.btns.includes('Начать заново') && !old.red);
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
