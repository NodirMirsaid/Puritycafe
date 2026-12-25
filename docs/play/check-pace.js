#!/usr/bin/env node
// Темп перерывов (docs/dev/event-pace.md): играет начало партии (Уэссекс, 867, настройки по умолчанию) три игровых года как
// игрок, который отвечает на окна и Вести первым разумным вариантом (автоигра app.js), и считает каждый перерыв: окна,
// которые останавливают время (по видам; Вести — исторические, системные и Вести двора), советы-тосты и прочие тосты.
// Реальные секунды между перерывами — это дни хода часов между ними × секунды на день скорости (1 — 2 с, 3 — 0,6 с):
// время, пока окно открыто, не идёт, поэтому оно не считается.
//
//   node docs/play/check-pace.js [--years 3] [--out <файл.json>] [--shots <папка>] [--max-modal-per-year N]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Выход 3 — если окон больше порога.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const YEARS = Number(arg('years', '3'));
const OUT = arg('out', '');
const SHOTS = arg('shots', '');
const MAX_MODAL = Number(arg('max-modal-per-year', '0'));
const SEC_PER_DAY = { 1: 2.0, 3: 0.6 }; // js/app.js SPEEDS
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.dat': 'application/octet-stream', '.txt': 'text/plain', '.ogg': 'audio/ogg', '.mp3': 'audio/mpeg' };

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

const log = (...a) => console.log('[pace]', ...a);
const median = (xs) => { if (!xs.length) return null; const s = [...xs].sort((a, b) => a - b); const m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; };

// Перехват внутри страницы: окна (через счётчик countWindow в app.js), тосты (по #toasts), ответы хоста (виды событий).
function instrument() {
  const S = window.MK;
  const P = (window.__pace = { modal: [], toast: [], hostToast: [], rpToast: [], advice: [], start: null, err: [] });
  const day = () => (S.st ? S.st.day : 0);
  let wc = S.winCount || 0;
  Object.defineProperty(S, 'winCount', {
    configurable: true,
    get() { return wc; },
    set(v) {
      wc = v;
      const e = S.winCur || {};
      const row = { kind: e.kind, day: day(), title: e.title || '', user: !!e.user };
      P.modal.push(row);
      if (e.kind === 'event' && e.instance != null) {
        S.host.query('events', {}).then((list) => {
          const c = (list || []).find((x) => x.instance === e.instance);
          if (c) { row.eventId = c.eventId; row.historical = !!c.historical; row.title = c.titleRu || row.title; }
        }).catch(() => {});
      }
    },
  });
  new MutationObserver((ms) => {
    for (const m of ms) for (const n of m.addedNodes) if (n.classList && n.classList.contains('toast')) P.toast.push({ day: day(), text: n.dataset.text || n.textContent });
  }).observe(document.querySelector('#toasts'), { childList: true });
  const adv = S.host.advance.bind(S.host);
  S.host.advance = async (days) => {
    const st = await adv(days);
    for (const e of st.events || []) if (e.mode === 'toast') P.hostToast.push({ kind: e.kind, day: st.day, title: e.title || '' });
    for (const t of st.rpToasts || []) P.rpToast.push({ kind: t.kind, day: st.day, text: t.textRu });
    S.adviceAt = -1e9; // совет перечитывается после каждого хода, как на скорости 1–3 (раз в 1,5 с — меньше двух дней)
    return st;
  };
}

(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html?nosw=1';
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 1, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const errors = [];
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
  page.on('pageerror', (e) => errors.push(e.message));
  await page.goto(url);
  await page.evaluate(() => localStorage.clear());
  await page.reload();
  const ev = (f, a) => page.evaluate(f, a);
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
  await page.click('#btn-start');
  await page.waitForFunction(() => window.MK && window.MK.st, null, { timeout: 120000 });
  await ev(instrument);
  // Вводные экраны (окно «Уэссекс, 867 год», «Теперь вы — …», Зарок) — не перерывы игры: проходим их до первого хода.
  const settleRp = () => ev(() => {
    if (!MK.rpOpen || MK.rpEventPage) return false;
    const go = document.querySelector('[data-screen=S22] .rp-intro__foot .mk-btn--primary, [data-screen=S23-start] .rp-intro__foot .mk-btn--primary');
    if (go) { go.click(); return true; }
    const vow = document.querySelector('[data-screen=S23] .rp-vow');
    if (vow) { vow.click(); const ok = document.querySelector('[data-screen=S23] .rp-vowpage__foot .mk-btn--primary'); if (ok) ok.click(); return true; }
    MK.rp.closeAll();
    return true;
  });
  for (let i = 0; i < 40; i++) {
    if (await settleRp()) { await page.waitForTimeout(400); continue; }
    if (await ev(() => MK.winOpen)) { await ev(() => { const b = document.querySelector('#window .mk-btn--primary, #window [data-act=win-close]'); if (b) b.click(); }); await page.waitForTimeout(400); continue; }
    break;
  }
  const startDay = await ev(() => { window.__pace.modal.length = 0; window.__pace.toast.length = 0; window.__pace.start = MK.st.day; return MK.st.day; });
  const startDate = await ev(() => MK.st.date);
  // Автоигра: окна решает app.js (autoResolve — первый разумный вариант), часы после окна идут дальше (настройка по умолчанию).
  // Ход по два дня — чтобы совет и тосты перечитывались так же часто, как на скорости 3 (≈ 2,5 дня на 1,5 с).
  await ev(() => { window.__mkAutoConfirm = true; MK.autoplay = true; MK.shotHold = false; MK.turbo = true; MK.turboBatch = 2; MK.setSpeed(5); MK.setRunning(true); });
  const endDay = startDay + Math.round(YEARS * 365.25);
  const t0 = Date.now();
  let shotN = 0;
  for (;;) {
    const s = await ev(() => ({ day: MK.st.day, date: MK.st.date, go: MK.st.gameOver, run: MK.running, win: MK.winOpen, rp: MK.rpOpen && !MK.rpEventPage }));
    if (s.go || s.day >= endDay) break;
    if (Date.now() - t0 > 40 * 60000) { log('время вышло на', s.date); break; }
    if (s.rp && !s.win) { await settleRp(); await page.waitForTimeout(300); continue; }
    if (!s.run && !s.win) await ev(() => MK.setRunning(true));
    if (SHOTS && s.win && shotN < 3) { fs.mkdirSync(SHOTS, { recursive: true }); await page.screenshot({ path: path.join(SHOTS, 'pace-' + (++shotN) + '.jpg'), type: 'jpeg', quality: 70 }); }
    await page.waitForTimeout(300);
  }
  await ev(() => { MK.autoplay = false; MK.setRunning(false); });
  await page.waitForTimeout(800);
  const P = await ev(() => window.__pace);
  const endDate = await ev(() => MK.st.date);
  // Правило тихих окон (app.js CALM_KINDS): сообщение без решения сразу после окна — весть сверху, Весть с выбором — окно.
  const calm = await ev(async () => {
    const m = await import('./js/app.js');
    for (let i = 0; i < 20 && MK.winOpen; i++) { m.closeWindow(); await new Promise((r) => setTimeout(r, 50)); }
    MK.winClosedAt = performance.now();
    const toasts = document.querySelectorAll('#toasts .toast').length;
    const soft = m.pushWindow({ kind: 'peace', mode: 'pause', title: 'Мир', text: 'проверка темпа' });
    const toasted = document.querySelectorAll('#toasts .toast').length > toasts || !!document.querySelector('#toasts .toast[data-text^="Мир"]');
    MK.winClosedAt = -1e9;
    const late = m.pushWindow({ kind: 'peace', mode: 'pause', title: 'Мир', text: 'проверка темпа' });
    m.closeWindow();
    return { soft, toasted, late };
  });
  const calmOk = calm.soft === false && calm.toasted && calm.late === true;
  await browser.close();
  srv.close();

  const yrs = (endDay - startDay) / 365.25;
  const modal = P.modal.filter((m) => !m.user && m.day >= startDay && m.day < endDay);
  // Вести по происхождению: ev.h_/ev.p_ — исторические (узлы и личные эпизоды), ev.s_ — системные, ev.c_ — двора
  const cat = (m) => {
    if (m.kind !== 'event') return m.kind;
    const id = m.eventId || '';
    if (m.historical || /^ev\.[hp]_/.test(id)) return 'event:historical';
    if (/^ev\.s_/.test(id)) return 'event:system';
    if (/^ev\.c_/.test(id)) return 'event:court';
    return 'event:' + (id || '?');
  };
  const stats = (days) => {
    const gaps = [];
    for (let i = 1; i < days.length; i++) gaps.push(days[i] - days[i - 1]);
    const md = median(gaps);
    return { count: days.length, perYear: +(days.length / yrs).toFixed(1), medianGapDays: md, medianSecX1: md == null ? null : +(md * SEC_PER_DAY[1]).toFixed(0), medianSecX3: md == null ? null : +(md * SEC_PER_DAY[3]).toFixed(0), within7days: gaps.filter((g) => g <= 7).length };
  };
  const groups = {};
  for (const m of modal) (groups[cat(m)] = groups[cat(m)] || []).push(m.day);
  const toasts = P.toast.filter((t) => t.day >= startDay && t.day < endDay);
  const adviceDays = toasts.filter((t) => /^Совет: /.test(t.text)).map((t) => t.day);
  const otherToastDays = toasts.filter((t) => !/^Совет: /.test(t.text)).map((t) => t.day);
  const hostToastKinds = {};
  for (const t of P.hostToast.filter((x) => x.day >= startDay && x.day < endDay)) hostToastKinds[t.kind] = (hostToastKinds[t.kind] || 0) + 1;
  const all = [...modal.map((m) => m.day), ...toasts.map((t) => t.day)].sort((a, b) => a - b);
  const report = {
    from: startDate, to: endDate, years: +yrs.toFixed(2), realSec: Math.round((Date.now() - t0) / 1000),
    modalAll: stats(modal.map((m) => m.day)),
    vestiAll: stats(modal.filter((m) => m.kind === 'event').map((m) => m.day)),
    modalByKind: Object.fromEntries(Object.entries(groups).sort().map(([k, v]) => [k, stats(v)])),
    adviceToasts: stats(adviceDays),
    otherToasts: stats(otherToastDays),
    hostToastKinds,
    rpToasts: P.rpToast.filter((x) => x.day >= startDay && x.day < endDay).length,
    everything: stats(all),
    // по игровым годам от начала: окна всего / из них Вести (видно, где мирные годы, а где война)
    byYear: Array.from({ length: Math.ceil(yrs - 1e-9) }, (_, i) => { const a = startDay + Math.round(i * 365.25), b = startDay + Math.round((i + 1) * 365.25); const ms = modal.filter((m) => m.day >= a && m.day < b); return { year: i + 1, modal: ms.length, vesti: ms.filter((m) => m.kind === 'event').length, war: ms.filter((m) => m.kind !== 'event' && m.kind !== 'intro').length }; }),
    toastList: toasts.map((t) => ({ day: t.day - startDay, text: t.text })),
    modalList: modal.map((m) => ({ day: m.day - startDay, kind: cat(m), title: m.title })),
    calmRule: { ...calm, ok: calmOk },
    errors,
  };
  const pad = (s, n) => String(s).padEnd(n);
  log('с', startDate, 'по', endDate, '(' + report.years + ' г.), реальных секунд прогона', report.realSec);
  log(pad('категория', 22), pad('штук', 6), pad('в год', 7), pad('медиана, дн', 12), pad('x1, с', 7), pad('x3, с', 7), '≤7 дн');
  const row = (k, s) => log(pad(k, 22), pad(s.count, 6), pad(s.perYear, 7), pad(s.medianGapDays == null ? '—' : s.medianGapDays, 12), pad(s.medianSecX1 == null ? '—' : s.medianSecX1, 7), pad(s.medianSecX3 == null ? '—' : s.medianSecX3, 7), s.within7days);
  row('ОКНА (все)', report.modalAll);
  row('  из них Вести', report.vestiAll);
  for (const [k, s] of Object.entries(report.modalByKind)) row('  ' + k, s);
  row('советы (тост)', report.adviceToasts);
  row('прочие тосты', report.otherToasts);
  row('ВСЁ вместе', report.everything);
  log('по годам (окна / Вести / прочие окна):', report.byYear.map((y) => y.year + ': ' + y.modal + '/' + y.vesti + '/' + y.war).join(', '));
  log('тосты хоста по видам:', JSON.stringify(hostToastKinds), 'ролевых тостов:', report.rpToasts);
  for (const m of report.modalList) log('  +' + m.day + ' дн', m.kind, m.title);
  if (errors.length) log('ошибки консоли:', errors.length, errors.slice(0, 5).join(' | '));
  log('тихое окно сразу после другого — весть сверху, через 20 с — окно:', calmOk ? 'да' : 'НЕТ ' + JSON.stringify(calm));
  if (OUT) fs.writeFileSync(OUT, JSON.stringify(report, null, 2));
  if (!calmOk) process.exit(3);
  if (MAX_MODAL && report.modalAll.perYear > MAX_MODAL) { log('окон в год больше порога', MAX_MODAL); process.exit(3); }
})().catch((e) => { console.error(e); process.exit(1); });
