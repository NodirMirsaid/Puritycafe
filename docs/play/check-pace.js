#!/usr/bin/env node
// Темп перерывов (docs/dev/event-pace.md): играет начало партии (Уэссекс, 867, настройки по умолчанию) три игровых года как
// игрок, который отвечает на окна и Вести первым разумным вариантом (автоигра app.js), и считает каждый перерыв: окна,
// которые останавливают время (по видам; Вести — исторические, системные и Вести двора), советы-тосты и прочие тосты.
// Реальные секунды между перерывами — это дни хода часов между ними × секунды на день скорости (1 — 2 с, 3 — 0,6 с):
// время, пока окно открыто, не идёт, поэтому оно не считается.
//
//   node docs/play/check-pace.js [--years 3] [--out <файл.json>] [--shots <папка>] [--max-modal-per-year N]
//
// Деятельный игрок (docs/game-spec/24-temp-stroika-voina.md §6.4): настоящий старт новичка (пролог и обучение включены),
// бот строит на всё золото, созывает войско при угрозе, воюет, забирает награды, читает каждое окно. Время модельное:
// 0,6 с на игровой день + 160 слов в минуту + 1–3 с на касание; тосты слова считают, времени не добавляют.
//
//   node docs/play/check-pace.js --active [--seed 867] [--minutes 60] [--until 873] [--words] [--stage p0|t0|t1]
//                                [--out <итог.json>] [--raw <запись.json> [--reuse]]
//
// Пороги и бюджет слов — docs/play/text-budget.json; --words проверяет ещё и слова на экранах. --until — год, до которого
// играть не меньше (873 — шесть игровых лет для счёта по годам; для короткой пробы — 868). --raw пишет запись прогона,
// --reuse разбирает готовую запись без нового прогона.
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Выход 3 — если порог превышен.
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

// ═════════ Деятельный игрок (--active) ═════════
// В странице до загрузки: виртуальные часы и «настоящий новичок» (пролог и обучение включены).
function activeInit() {
  window.__vt = 0; window.__mkPrologue = true; window.__mkTutorial = true; window.__mkAutoConfirm = true;
  const real = performance.now.bind(performance);
  performance.now = () => real() + window.__vt; // 600 мс на игровой день + время чтения: правила «не чаще N секунд» как у человека
}

// В странице: бот и запись каждого перерыва (окно, тост, шаг обучения, сцена) со словами и модельным временем.
function activeInstall() {
  const S = window.MK;
  const B = (window.__bot = { items: [], orders: [], days: [], war: [], refus: {}, raids: {}, advice: [], sheets: [], errors: [], stop: false, start: null, step: 0 });
  const day = () => (S.st ? S.st.day : 0);
  const words = (t) => (String(t || '').match(/[\p{L}\p{N}][\p{L}\p{N}’'\-]*/gu) || []).length;
  B.words = words;
  const item = (type, kind, text, extra) => { const it = { type, kind, day: day(), date: S.st ? S.st.date : null, words: words(text), text: String(text || '').slice(0, 1500), pause: 0, ...extra }; B.items.push(it); return it; };
  B.item = item;
  // окна
  let wc = S.winCount || 0, fresh = null;
  Object.defineProperty(S, 'winCount', { configurable: true, get: () => wc, set: (v) => { wc = v; const e = S.winCur || {}; fresh = { e, it: item('window', e.kind, '', { title: e.title || '', user: !!e.user, instance: e.instance }), lines: new Set(), n: 0 }; } });
  // тосты: каждая весть, что встала над картой; строка обучения у места (.coach) — шаг обучения без паузы игры
  let tapped = 0;
  new MutationObserver((ms) => {
    for (const m of ms) for (const n of m.addedNodes) if (n.classList && n.classList.contains('toast')) {
      const t = n.querySelector('.toast__t') ? n.querySelector('.toast__t').textContent : n.textContent;
      if (n.classList.contains('ch-guide')) continue;
      const btn = n.querySelector('.toast__btn');
      item('toast', /^Совет: /.test(t) ? 'advice' : n.classList.contains('toast--deed') ? 'deed' : n.classList.contains('toast--good') ? 'good' : n.classList.contains('toast--bad') ? 'bad' : 'info', t + (btn ? ' ' + btn.textContent : ''));
      // деятельный игрок касается вести о конце главы: лист «Глава окончена» читается и считается
      if (n.dataset.act === 'chapter-end' && tapped++ < 4) setTimeout(() => { if (n.isConnected && !S.winOpen) n.click(); }, 0);
    }
  }).observe(document.querySelector('#toasts'), { childList: true });
  const seenCoach = new WeakSet();
  new MutationObserver(() => { for (const c of document.querySelectorAll('.coach')) if (!seenCoach.has(c) && c.innerText.trim()) { seenCoach.add(c); const it = item('tutorial', 'coach', c.innerText); it.pause = it.words * 0.375 + 1; window.__vt += it.pause * 1000; } }).observe(document.body, { childList: true, subtree: true });
  let lastHint = '';
  new MutationObserver(() => { const h = document.querySelector('#warhint'); if (h && !h.hidden && h.textContent !== lastHint) { lastHint = h.textContent; const it = item('hint', 'war', h.querySelector('p').textContent); it.pause = it.words * 0.375 + 1; window.__vt += it.pause * 1000; setTimeout(() => { const b = h.querySelector('[data-wh=ok]'); if (b) b.click(); }, 0); } }).observe(document.querySelector('#game'), { childList: true, subtree: true, attributes: true, attributeFilter: ['hidden'] });
  const q0 = S.host.query.bind(S.host);
  let lastTop = null;
  S.host.query = async (v, a) => { const r = await q0(v, a); if (v === 'advice' && S.st && Array.isArray(r)) { const t = r[0]; const id = t ? t.id + '|' + t.textRu : ''; if (id !== lastTop) { lastTop = id; if (t) B.advice.push({ day: day(), id: t.id, screen: t.screen, k: t.targetKind, line: t.line, text: t.textRu, words: words(t.textRu) }); } } return r; };
  const q = (v, a) => q0(v, a || {});
  // свои приказы: прямо в хост, исполнятся на ближайшем дне (как при идущих часах)
  const order = async (cmd) => { const r = await S.host.submit(cmd); const ok = !!r && r.status !== 'rejected'; if (ok) S.orders = (S.orders || 0) + 1; else B.refus['cmd:' + cmd.kind + ':' + (r && r.reason)] = (B.refus['cmd:' + cmd.kind + ':' + (r && r.reason)] || 0) + 1; return ok; };
  const act = (kind, sec, extra) => { B.war.push({ day: day(), date: S.st.date, kind, ...extra }); item('action', kind, '', { pause: sec }); };

  async function textOf(html) { const d = document.createElement('div'); d.style.cssText = 'position:absolute;left:-9999px;top:0;width:390px'; if (typeof html === 'string') d.innerHTML = html; else d.append(html); document.body.append(d); const t = d.innerText; d.remove(); return t; }
  // Лист справки (24 §3.2): words — весь видимый текст до «Подробнее»; first — то, что входит в первый экран листа
  // (ширина 390, высота тела листа 600 px: телефон 390×844 без шапки листа и пояса); paras — абзацы (p) под «Подробнее»,
  // строки списков и таблиц абзацами не считаются.
  function sheetMeasure(html) {
    const d = document.createElement('div'); d.style.cssText = 'position:absolute;left:-9999px;top:0;width:390px';
    if (typeof html === 'string') d.innerHTML = html; else d.append(html);
    document.body.append(d);
    const top = d.getBoundingClientRect().top, w = document.createTreeWalker(d, NodeFilter.SHOW_TEXT), rg = document.createRange();
    let first = '';
    for (let n = w.nextNode(); n; n = w.nextNode()) { if (!n.nodeValue.trim()) continue; rg.selectNodeContents(n); const r = rg.getClientRects()[0]; if (r && r.top - top < 600 && !n.parentElement.closest('.mk-vh, .sr')) first += ' ' + n.nodeValue; }
    const paras = [...d.querySelectorAll('.mk-more__body p')].map((p) => ({ w: words(p.textContent), t: p.textContent.trim().slice(0, 40) })).filter((p) => p.w > 0);
    const out = { words: words(d.innerText), first: words(first), paras };
    d.remove();
    return out;
  }
  B.readSheets = async () => {
    const sc = await import('./js/screens.js');
    const mine = S.st.map.counties.find((c) => c.domain).id;
    for (const [k, t, tab] of [['realm', '', ''], ['realm', '', 'works'], ['armies', '', ''], ['county', mine, 'hold'], ['chronicle', '', ''], ['settings', '', ''], ['chapters', '', '']]) {
      try { const r = await sc.SHEETS[k](t, tab || null, { kind: k }); const m = sheetMeasure(r.body); B.sheets.push({ sheet: k + (tab ? '/' + tab : ''), ...m }); } catch (e) { B.sheets.push({ sheet: k, err: String(e.message) }); }
    }
  };
  let confirmRead = 0;
  async function readConfirm(holding, line) { const sc = await import('./js/screens.js'); try { const n = await sc.WINDOWS.confirm_build({ kind: 'confirm_build', holding, line }); return await textOf(n); } catch (e) { return ''; } }

  // ── стройка: всё, на что хватает золота; сначала по «Совету», затем «лучшее вложение», затем самое окупаемое ──
  async function build() {
    const w = await q('realm_works');
    if (!w || w.error) return;
    const d = { day: day(), date: S.st.date, active: w.queue.active, max: w.queue.max, gold: w.gold, net: w.monthlyNet, atWar: !!(S.st.hud && S.st.hud.atWar), threats: (S.st.threats || []).length, ordered: 0, block: null };
    B.days.push(d);
    if (w.queue.active >= w.queue.max) { d.block = 'места'; return; }
    const own = w.counties.filter((c) => c.tenure === 'direct');
    const go = async (holding, line, how, name) => {
      const txt = confirmRead < 3 ? await readConfirm(holding, line) : '';
      if (!(await order({ kind: 'start_construction', holding, line }))) return false;
      d.ordered = 1; B.orders.push({ day: day(), date: S.st.date, how, name, gold: w.gold });
      item('action', 'build', txt, { pause: confirmRead++ < 3 ? 6 + words(txt) * 0.375 : 8 });
      return true;
    };
    const adv = (await q('advice', { paused: false }))[0];
    if (adv && adv.screen === 'S4' && adv.targetKind === 'holding' && adv.line >= 0) { if (await go(adv.targetId, adv.line, 'совет', adv.textRu)) return; }
    // «после стройки»: за одну уже платим — строка «Что построить дальше» просит подождать, и игрок ждёт
    if (w.best && w.best.waitOn) { d.block = 'ждём: платим за другую'; return; }
    if (w.best && w.best.quote && w.best.quote.allowed) { if (await go(w.best.holding, w.best.quote.line, 'лучшее вложение', w.best.quote.nameRu)) return; }
    // строка «Что построить дальше» зовёт копить на малую работу — игрок копит, а не тратит те же деньги на первую попавшуюся стройку
    if (w.best && w.best.kind === 'field_work') { const f = w.best.fieldWork; if (f && !f.ok && f.cost > w.gold) { d.block = 'копим на малую работу'; return; } if (f && f.ok) return; }
    const opts = own.reduce((s, c) => s + c.holdings.reduce((a, h) => a + (h.optionsAllowed || 0), 0), 0);
    const sites = own.flatMap((c) => (c.freeSites || []).map((f) => ({ ...f, county: c.county })));
    if (opts > 0 || B.step % 5 === 0) {
      const all = [], why = {};
      for (const c of own) for (const h of c.holdings) { const r = await q('holding', { id: h.id }); for (const o of r.options || []) { if (o.allowed) all.push({ holding: h.id, ...o }); else why[o.refusal] = (why[o.refusal] || 0) + 1; } }
      for (const k in why) B.refus[k] = (B.refus[k] || 0) + why[k];
      d.why = why;
      if (all.length) { all.sort((a, b) => (a.paybackYears || 1e9) - (b.paybackYears || 1e9) || a.price - b.price); if (await go(all[0].holding, all[0].line, 'список', all[0].nameRu)) return; }
      d.block = why.NoGold ? 'золото' : Object.keys(why).sort((a, b) => why[b] - why[a])[0] || 'нечего';
    }
    const site = sites.find((f) => f.allowed);
    if (site) { if (await order({ kind: 'found_holding', county: site.county, place: site.place, type: String(site.type)[0].toUpperCase() + String(site.type).slice(1) })) { d.ordered = 1; d.block = null; B.orders.push({ day: day(), date: S.st.date, how: 'основать', name: site.nameRu, gold: w.gold }); item('action', 'build', '', { pause: 8 }); return; } }
    if (!d.block) d.block = d.why ? 'прочее' : (opts === 0 ? 'нет вариантов (не проверено)' : 'прочее');
    if (!d.why && opts === 0) { const prev = [...B.days].reverse().find((x) => x.why); if (prev) d.block = prev.why.NoGold ? 'золото' : prev.block; }
  }

  // ── малые работы (24 §4.1): свой счёт мест, свой приказ. Сначала совет «Что построить дальше», затем свои края по порядку:
  // работа с лучшей прибавкой к шансу дома. Игрок, как и страница, видит только цену, срок и шанс из прогноза ведущего.
  let digRead = 0;
  async function readField(county, col, work) { const sc = await import('./js/screens.js'); try { return await textOf(await sc.WINDOWS.field({ kind: 'field', county, col, work })); } catch (e) { return ''; } }
  async function dig() {
    const w = await q('realm_works');
    if (!w || w.error || !w.smallQueue || w.smallQueue.active >= w.smallQueue.max) return;
    const go = async (county, work, col, how, name) => {
      const txt = digRead < 3 ? await readField(county, col, work) : '';
      if (!(await order({ kind: 'field_work', county, work, col }))) return false;
      B.orders.push({ day: day(), date: S.st.date, how: 'малая работа · ' + how, name, gold: w.gold, field: { county, work, col } });
      item('action', 'build', txt, { pause: digRead++ < 3 ? 6 + words(txt) * 0.375 : 8 });
      return true;
    };
    const b = w.best && w.best.kind === 'field_work' ? w.best.fieldWork : null;
    if (b && b.ok) { await go(b.county, b.work, b.col, 'лучшее вложение', b.nameRu); return; }
    if (B.step % 5) return; // совета нет — свои края обходим раз в пять шагов: на день это не влияет, а прогон короче
    let top = null;
    for (const c of w.counties.filter((x) => x.tenure === 'direct')) {
      const cs = await q('county_sheet', { id: c.county });
      for (const o of ((cs && cs.field && cs.field.options) || []).filter((x) => x.ok)) {
        const f = await S.host.forecast('field_work_quote', { county: c.county, work: o.work, col: o.col });
        const gain = f && f.chance ? f.chance.after - f.chance.before : 0;
        if (gain > 0 && (!top || gain > top.gain)) top = { gain, county: c.county, work: o.work, col: o.col, name: o.nameRu };
      }
    }
    if (top) await go(top.county, top.work, top.col, 'поле края', top.name);
  }

  // ── война: знамёна при угрозе и войне, фирд против набега, атака/перехват/осада ──
  let lastMuster = -999, calm = 0; const levied = new Set(), ordered = {};
  async function war() {
    const st = S.st, th = st.threats || [];
    for (const t of th) if (!B.raids[t.army]) B.raids[t.army] = { day: day(), date: st.date, stage: t.stage, target: t.target, by: t.raiderName };
    const need = th.length || (st.hud && st.hud.atWar);
    const mine = st.map.armies.filter((a) => a.rel === 'mine');
    calm = need ? 0 : calm + 1;
    for (const t of th) if (!levied.has(t.army) && t.stage !== 'Rumor') { levied.add(t.army); if (await order({ kind: 'raise_local_levy', county: t.target })) act('фирд', 4); }
    if (need && !mine.length && day() - lastMuster > 30) { lastMuster = day(); if (await order({ kind: 'raise_army' })) act('созыв', 4); return; }
    if (!need && calm > 30) for (const a of mine) if (await order({ kind: 'disband_army', army: a.id })) { act('роспуск', 3); calm = 0; }
    if (!need || day() % 5) return;
    for (const a of mine) {
      if (a.state === 'Mustering') continue;
      const r = await q('army', { id: a.id });
      if (!r || r.error || r.inBattle) continue;
      const set = async (cmd, label, key) => { if (ordered[a.id] === key) return; ordered[a.id] = key; if (await order(cmd)) act(label, 5); };
      const best = (r.enemies || []).filter((e) => e.days >= 0).sort((x, y) => y.chance - x.chance)[0];
      const sg = (r.siegeTargets || []).slice().sort((x, y) => x.days - y.days)[0];
      const raid = th.find((t) => t.stage !== 'Rumor');
      if (best && best.chance >= 45) await set({ kind: 'move_army', army: a.id, order: 'Attack', target: best.id }, 'атака', 'A' + best.id);
      else if (raid) await set({ kind: 'move_army', army: a.id, order: 'Attack', target: raid.army }, 'перехват', 'R' + raid.army);
      else if (sg && st.hud.atWar && !(r.enemies || []).some((e) => e.days <= 10)) await set({ kind: 'move_army', army: a.id, order: 'Siege', county: sg.id }, 'приказ осады', 'S' + sg.id);
    }
  }
  // прочее деятельное: награды за дела
  async function chores() {
    if (!(S.st.deeds && S.st.deeds.claimable > 0) || day() % 10) return;
    const c = await q('chapters');
    for (const d of [...((c.chapter && c.chapter.deeds) || []), ...(c.carried || []), ...((c.evergreen && c.evergreen.deeds) || [])]) if (d.claimable) { if (await order({ kind: 'claim_deed', deed: d.id })) item('action', 'claim', '', { pause: 3 }); break; }
  }

  const adv0 = S.host.advance.bind(S.host);
  let lastGoal = '';
  const own = { sieges: {} };
  S.host.advance = async (days) => {
    try { B.step++; window.__vt += 600 * days; const had = B.orders.length; await build(); if (B.orders.length === had) await dig(); await war(); await chores(); } catch (e) { B.errors.push('bot: ' + e.message); }
    const st = await adv0(days);
    for (const e of st.events || []) B.war.push({ day: st.day, date: st.date, kind: 'ev:' + e.kind, title: e.title, mode: e.mode });
    for (const c of (st.map && st.map.counties) || []) { if (c.siege) { const k = c.id + (c.siege.mine ? ':наша' : ':чужая'); if (!(c.siege.mine || c.domain || c.mine)) continue; if (!own.sieges[k] || st.day - own.sieges[k] > 30) B.war.push({ day: st.day, date: st.date, kind: c.siege.mine ? 'осада наша' : 'осада на нас', title: c.id }); own.sieges[k] = st.day; } }
    for (const t of st.rpToasts || []) B.war.push({ day: st.day, date: st.date, kind: 'rp:' + t.kind, title: t.textRu });
    const g = (document.querySelector('#goal .goal__title') || {}).textContent || '';
    if (g && g !== lastGoal) { lastGoal = g; item('panel', 'goal', (document.querySelector('#goal') || {}).innerText); }
    const nb = document.querySelector('#nextbuild'); // строка «Что построить дальше» (24 §4.6): на виду ли она в этот день
    B.nb = B.nb || { days: 0, shown: 0, lines: {} };
    if (nb && !nb.hidden && nb.getClientRects().length) { const t = nb.innerText.replace(/\s+/g, ' ').trim(); if (t && !B.nb.lines[t]) B.nb.lines[t] = words(t); }
    if (!(st.hud && st.hud.atWar) && !(st.threats || []).length) { B.nb.days++; if (nb && !nb.hidden && nb.getClientRects().length) B.nb.shown++; }
    return st;
  };

  // ── окна: прочитать и ответить ──
  let clicks = 0;
  function finish(f) {
    const it = f.it, t = [...f.lines].filter(Boolean).join('\n'), w = words(t) - (f.vh || 0);
    it.words = w; it.first = f.first; it.text = t.slice(0, 1500);
    const p = w * 0.375 + 3; window.__vt += Math.max(0, p - (it.pause || 0)) * 1000; it.pause = p;
  }
  async function loop() {
    while (!B.stop) {
      await new Promise((r) => setTimeout(r, 15));
      try {
        if (S.rpOpen && !S.rpEventPage && !S.winOpen) {
          const layer = [...document.querySelectorAll('[data-screen]')].pop();
          if (layer) { const it = item('rp', layer.dataset.screen, layer.innerText); it.first = it.words; it.title = layer.getAttribute('aria-label') || layer.dataset.screen; it.pause = it.words * 0.375 + 3; }
          S.rp.closeAll(); continue;
        }
        if (S.winOpen && fresh) {
          const f = fresh, e = f.e;
          if (e !== S.winCur) { if (fresh === f) fresh = null; continue; }
          const node = e.kind === 'event' && S.rpEventPage ? S.rpEventPage : document.querySelector('#window');
          // слово под буквицей стоит в разметке дважды (видимое и для чтения вслух, .mk-vh): на экране оно одно
          const read = () => { for (const l of (node.innerText || '').split('\n')) f.lines.add(l.trim()); f.vh = Math.max(f.vh || 0, [...node.querySelectorAll('.mk-vh')].filter((x) => x.getClientRects().length).reduce((a, x) => a + words(x.textContent), 0)); };
          if (f.n === 0) {
            await new Promise((r) => setTimeout(r, 80)); read(); f.first = words([...f.lines].join('\n')) - f.vh;
            f.it.choices = node.querySelectorAll('.win__actions .mk-btn, .mk-option').length;
            f.it.muster = !!node.querySelector('.win--muster'); // окно с силами сторон и созывом: свой предел слов (23 §8)
            if (e.kind === 'event') {
              const ev = await q('events'); const c = (ev || []).find((x) => x.instance === e.instance);
              if (c) { f.it.eventId = c.eventId; f.it.historical = !!c.historical; f.it.title = c.titleRu; }
              // бюджет Вести: первая строка и подписи ответов (24 §3.2)
              const ld = node.querySelector('.rp-lead'); if (ld) f.it.lead = words(ld.innerText) - [...ld.querySelectorAll('.mk-vh')].reduce((a, x) => a + words(x.textContent), 0);
              f.it.opts = [...node.querySelectorAll('.rp-opt__label')].map((x) => words(x.innerText));
            }
          } else read();
          f.n++;
          if (e.kind === 'event' && S.rpEventPage) {
            const page = S.rpEventPage;
            const opt = page.querySelector('.rp-opt.is-in:not([disabled])') || page.querySelector('.rp-opt.is-plain:not([disabled])') || page.querySelector('.rp-opt:not([disabled])');
            if (opt && !f.chosen) { opt.click(); f.chosen = true; for (let i = 0; i < 40 && !page.querySelector('.rp-after:not([hidden]) .mk-btn--primary'); i++) await new Promise((r) => setTimeout(r, 30)); read(); }
            finish(f); const next = page.querySelector('.rp-after:not([hidden]) .mk-btn--primary'); fresh = null; if (next) next.click(); else { S.rp.closeAll(); S.rpEventPage = null; S.ACT['win-close'](); }
            continue;
          }
          const box = document.querySelector('#window');
          const vis = (s) => [...box.querySelectorAll(s)].find((b) => !b.disabled && b.getClientRects().length);
          let pick = null;
          if (e.kind === 'raid' || e.kind === 'raid_rumor') pick = vis('[data-act=levy]') || vis('[data-act=attack]') || vis('[data-act=win-close]');
          else if (e.kind === 'war_declared') pick = vis('[data-act=raise-close]');
          else if (e.kind === 'chapter_turn') pick = vis('[data-chp=next]') || vis('[data-act=win-close]');
          else if (e.kind === 'built' || e.kind === 'mustered' || e.kind === 'enemy_near') pick = vis('[data-act=win-close]');
          // Стол боя: строй воеводы; остаток боя отдан воеводе из меню «⋯» («Доиграть воеводой»), с итога — на карту
          else if (e.kind === 'line_battle') {
            pick = vis('[data-ln=intro-next]') || vis('[data-ln=d-go]:not([aria-disabled=true])') || vis('[data-ln=next]') || vis('[data-ln=rest-yes]') || vis('.ln-sheet [data-ln=rest]') || vis('[data-ln=menu]') || vis('[data-ln=leave][data-auto]');
            read(); f.n++;
            if (pick) pick.click();
            await new Promise((r) => setTimeout(r, 200));
            if (!S.winOpen || S.winCur !== e) { finish(f); fresh = null; } else if (f.n > 400) { finish(f); B.errors.push('проба боя не кончилась'); S.ACT['win-close'](); fresh = null; }
            continue;
          }
          pick = pick || vis('[data-auto]') || (e.kind === 'battle_start' && (vis('[data-ln=rest-yes]') || vis('.ln-sheet [data-ln=rest]') || vis('[data-ln=menu]'))) || vis('.mk-option') || vis('.mk-btn--primary') || vis('[data-act=win-close]');
          finish(f);
          if (pick) pick.click(); else S.ACT['win-close']();
          await new Promise((r) => setTimeout(r, e.kind === 'battle_start' ? 250 : 60));
          if (fresh === f && (!S.winOpen || S.winCur !== e)) fresh = null; else if (fresh === f && f.n > 150) { B.errors.push('окно не закрылось: ' + e.kind); S.ACT['win-close'](); fresh = null; }
          continue;
        }
        if (S.winOpen && !fresh) { if (++clicks > 700) { clicks = 0; B.errors.push('окно без счётчика ' + (S.winCur && S.winCur.kind)); S.ACT['win-close'](); } continue; }
        clicks = 0;
        if (S.sheet) S.ACT['close-sheet']();
        // приглашение на «Пробу боя» в строке под указателем дела: деятельный игрок принимает его один раз
        const trial = !B.trial && document.querySelector('#nextbuild:not([hidden]) .nextb__go[data-act="line-trial"]');
        if (trial && trial.getClientRects().length) { B.trial = day(); item('action', 'trial', '', { pause: 2 }); trial.click(); await new Promise((r) => setTimeout(r, 120)); continue; }
        if (!S.running && !S.winOpen && !S.rpOpen && !S.st.gameOver) S.setRunning(true);
      } catch (e) { B.errors.push('loop: ' + e.message); }
    }
  }
  B.go = () => { B.start = day(); S.turbo = true; S.turboBatch = 1; S.setSpeed(5); loop(); S.setRunning(true); };
}

// ── разбор записи: те же правила счёта, что в замере базы (отчёт v8/pace) и в спецификации 24 §2.1 ──
const A_MOD = new Set(['window', 'toast', 'hint', 'prologue', 'tutorial', 'rp', 'start']);
const A_WIN = { line_battle: 'проба боя', chapter_turn: 'смена главы', battle_start: 'стол битвы', battle_report: 'итог битвы', battle: 'итог битвы', enemy_near: 'враг у границы', war_declared: 'объявлена война', supply_red: 'голод в войске', death: 'смерть', raid: 'набег' };
function aClass(i) {
  const t = i.type, k = i.kind, x = i.text || '';
  if (t === 'prologue') return 'пролог';
  if (t === 'tutorial') return 'обучение';
  if (t === 'start') return 'стартовый экран';
  if (t === 'hint') return 'подсказка войны';
  if (t === 'rp') return 'окно ролевого слоя';
  if (t === 'window') {
    if (k === 'event') { const e = i.eventId || ''; return 'окно: Весть ' + (i.historical || /^ev\.[hp]_/.test(e) ? 'историческая' : e.startsWith('ev.c_') ? 'двора' : 'системная'); }
    return 'окно: ' + (A_WIN[k] || k);
  }
  if (t === 'toast') {
    if (k === 'advice') return 'тост: совет';
    if (k === 'deed') return 'тост: дело сделано';
    if (k === 'good' && /^Стройк[аи] (заверш|готов)|^Готов/.test(x)) return 'тост: стройка готова';
    if (k === 'good' && x.startsWith('Кто вы теперь')) return 'тост: смена правителя';
    if (k === 'good') return 'отклик на свой приказ';
    if (k === 'bad' && /^(Приказ не исполнен|Нельзя|Не хватает|Ошибка)/.test(x)) return 'отклик на свой приказ';
    for (const [rx, n] of [[/запомнит/, 'двор: «запомнит это»'], [/просит/, 'двор: просьба'], [/Войско собрано|Собралось/, 'войско собрано'], [/[Гг]олод/, 'голод в войске'], [/Стройк/, 'стройка'], [/Итог /, 'итог года'], [/союзника напали/, 'на союзника напали'], [/Родил|Рожден/, 'рождение'], [/Глава/, 'глава']]) if (rx.test(x)) return 'тост: ' + n;
    return 'тост: прочие вести';
  }
  return t + ':' + k;
}
// вид экрана для бюджета слов (text-budget.json)
function aBudgetKind(i) {
  if (i.type === 'toast') return 'toast';
  if (i.type === 'prologue') return i.kind === 'chapter_title' ? 'chapter_title' : 'prologue_scene';
  if (i.type === 'tutorial') return 'tutorial_step';
  if (i.type === 'start') return 'start';
  if (i.type === 'rp') return 'rp_window';
  if (i.type !== 'window') return null;
  if (i.kind === 'line_battle') return null; // стол пробы — бюджет js/war (check-line.js), не этой проверки
  if (i.kind === 'event') return 'event';
  if (i.kind === 'battle_start') return 'battle_round';
  if (i.kind === 'battle' || i.kind === 'battle_report') return 'battle_report';
  if (i.kind === 'chapter_turn') return 'chapter_end';
  if (i.kind === 'confirm_build') return 'confirm_build';
  if (i.muster) return 'muster_window'; // «Война!», враг у границы, созыв, наследник — с силами сторон и кнопкой созыва
  if (['raid', 'raid_rumor', 'offer', 'siege_fork', 'old_rules', 'plot_found', 'scheme_mid'].includes(i.kind) || (i.choices || 0) >= 3) return 'window_choice';
  return 'window_plain';
}
const aYear = (i) => (i.date ? Number(i.date.slice(0, 4)) : 867);
const aPct = (xs, p) => { const s = [...xs].sort((a, b) => a - b); return s.length ? s[Math.min(s.length - 1, Math.round(p * (s.length - 1)))] : null; };

function activeAnalyze(d, minutes) {
  let acc = 0;
  const it = d.items;
  for (const i of it) { i.gd = i.day > 0 ? Math.max(0, i.day - d.start) : 0; i.t = i.gd * 0.6 + acc; acc += i.pause || 0; i.cls = aClass(i); }
  // не перерыв: отклик на свой приказ (и отказ тоже) и окно, которое игрок открыл сам (лист «Глава окончена» по касанию вести)
  const isInt = (i) => A_MOD.has(i.type) && i.cls !== 'отклик на свой приказ' && !(i.type === 'window' && i.user);
  const worded = it.filter((i) => A_MOD.has(i.type)); // слова считаются со всего прочитанного, и с открытого самим
  const ints = it.filter(isInt);
  // 24 §2.1: стол боя и его итог — один перерыв (итог в пределах 30 игровых дней после стола не считается отдельно)
  let lastTable = -1e9;
  for (const i of ints) { if (i.type === 'window' && i.kind === 'battle_start') lastTable = i.gd; i.merged = i.type === 'window' && (i.kind === 'battle' || i.kind === 'battle_report') && i.gd - lastTable <= 30; }
  const spec = ints.filter((i) => !i.merged);
  const cuts = [10, 30, minutes].filter((m, k, a) => m <= minutes && a.indexOf(m) === k);
  const upTo = (list, m) => list.filter((i) => i.t <= m * 60);
  const R = { seed: d.seed, endDate: d.endDate, modelMin: +(((d.end - d.start) * 0.6 + acc) / 60).toFixed(1), clockMin: +(((d.end - d.start) * 0.6) / 60).toFixed(1), cuts };
  R.breaksRaw = cuts.map((m) => upTo(ints, m).length);
  R.breaks = cuts.map((m) => upTo(spec, m).length);
  R.windows = cuts.map((m) => upTo(ints, m).filter((i) => i.type === 'window' || i.type === 'rp').length);
  R.toasts = cuts.map((m) => upTo(ints, m).filter((i) => i.type === 'toast').length);
  R.words = cuts.map((m) => upTo(worded, m).reduce((a, i) => a + i.words, 0));
  R.pauseMin = cuts.map((m) => +(it.filter((i) => i.t <= m * 60).reduce((a, i) => a + (i.pause || 0), 0) / 60).toFixed(1));
  // чтение без стола боя и своих заказов
  const reading = (i) => ['prologue', 'tutorial', 'start', 'hint', 'rp'].includes(i.type) || (i.type === 'window' && !['battle_start', 'battle', 'battle_report', 'line_battle', 'siege_fork', 'confirm_build', 'confirm_found'].includes(i.kind));
  R.readMin = +(upTo(it.filter(reading), minutes).reduce((a, i) => a + (i.pause || 0), 0) / 60).toFixed(1);
  // по видам
  const byCls = {};
  for (const i of upTo(ints, minutes)) (byCls[i.cls] = byCls[i.cls] || []).push(i.words);
  R.byClass = Object.entries(byCls).map(([c, w]) => ({ cls: c, n: w.length, median: median(w), p90: aPct(w, 0.9), max: Math.max(...w), sum: w.reduce((a, b) => a + b, 0) })).sort((a, b) => b.n - a.n);
  // по годам 867–870, без вступления
  const game = spec.filter((i) => !['prologue', 'tutorial', 'start'].includes(i.type) || i.kind === 'coach');
  const years = [867, 868, 869, 870].filter((y) => y < Number((d.endDate || '0873').slice(0, 4)));
  // мирный год — по ведущему: война шла не больше десятой части своих дней (868-й на одном зерне мирный, на другом — нет)
  R.peaceYears = years.map((y) => { const ds = (d.days || []).filter((x) => Number(x.date.slice(0, 4)) === y); return !ds.length || ds.filter((x) => x.atWar).length <= ds.length / 10; });
  R.perYear = years.map((y) => game.filter((i) => aYear(i) === y).length);
  R.readWindowsPerYear = years.map((y) => game.filter((i) => aYear(i) === y && (i.type === 'window' || i.type === 'rp') && reading(i)).length);
  R.plainVestiPerYear = years.map((y) => game.filter((i) => aYear(i) === y && /^окно: Весть (двора|системная)/.test(i.cls)).length);
  // пары ближе 20 с хода часов
  const gd = upTo(game, minutes).map((i) => i.gd * 0.6), gaps = gd.slice(1).map((x, k) => x - gd[k]);
  R.pairs = gaps.length; R.closePairs = gaps.filter((g) => g <= 20).length; R.closeShare = gaps.length ? +(R.closePairs / gaps.length).toFixed(2) : 0; R.medianGapSec = median(gaps);
  // до первого своего решения
  const fi = it.findIndex((i) => i.type === 'action');
  const before = (fi < 0 ? it : it.slice(0, fi)).filter((i) => ['start', 'prologue', 'tutorial', 'window', 'rp', 'hint'].includes(i.type));
  R.first = { screens: before.length, words: before.reduce((a, i) => a + i.words, 0), sec: fi < 0 ? null : Math.round(it[fi].t), what: fi < 0 ? null : it[fi].kind, list: before.map((i) => i.type + ':' + i.kind + ' ' + i.words) };
  // бюджет слов по видам экранов: слова на экране до первого касания (first), у тостов — весь текст
  const bud = {};
  for (const i of worded) { const k = aBudgetKind(i); if (!k) continue; (bud[k] = bud[k] || []).push({ w: i.first != null ? i.first : i.words, title: i.title || (i.text || '').replace(/\n/g, ' ').slice(0, 60) }); if (k === 'event') { if (i.lead != null) (bud.event_lead = bud.event_lead || []).push({ w: i.lead, title: i.title }); for (const o of i.opts || []) (bud.event_option = bud.event_option || []).push({ w: o, title: i.title }); } }
  for (const a of it.filter((i) => i.type === 'action' && i.kind === 'build' && i.words)) (bud.confirm_build = bud.confirm_build || []).push({ w: a.words, title: 'подтверждение стройки' });
  for (const a of d.advice || []) (bud.line = bud.line || []).push({ w: a.words, title: a.text });
  for (const [t, w] of Object.entries((d.nb && d.nb.lines) || {})) (bud.line = bud.line || []).push({ w, title: t });
  // справка: первый экран листа (до «Подробнее») и абзацы под ним — B.readSheets
  for (const x of d.sheets || []) { if (x.first != null) (bud.sheet_first = bud.sheet_first || []).push({ w: x.first, title: 'лист ' + x.sheet }); for (const p of x.paras || []) (bud.help_para = bud.help_para || []).push({ w: p.w, title: 'лист ' + x.sheet + ': ' + p.t }); }
  R.budget = Object.fromEntries(Object.entries(bud).map(([k, xs]) => { const w = xs.map((x) => x.w), top = xs.reduce((a, b) => (b.w > a.w ? b : a)); return [k, { n: w.length, median: median(w), max: top.w, worst: top.title }]; }));
  R.sheets = d.sheets;
  // стройка и война — для строки «было → стало»
  const og = d.orders.map((o) => o.day);
  R.build = { orders: d.orders.length, small: d.orders.filter((o) => o.field).length, byYear: [867, 868, 869, 870, 871, 872].map((y) => d.orders.filter((o) => Number(o.date.slice(0, 4)) === y).length), medianGapDays: median(og.slice(1).map((x, k) => x - og[k])) };
  const fb = it.find((i) => i.type === 'window' && (i.kind === 'battle_start' || i.kind === 'line_battle'));
  R.firstBattleMin = fb ? +(fb.t / 60).toFixed(1) : null;
  R.firstBattleKind = fb ? (fb.kind === 'line_battle' ? 'проба боя' : 'битва') : null;
  const tr = it.find((i) => i.type === 'window' && i.kind === 'line_battle');
  R.trial = tr ? { min: +(tr.t / 60).toFixed(1), words: tr.words, sec: Math.round(tr.pause || 0) } : null;
  R.battles = [867, 868, 869, 870, 871, 872].map((y) => it.filter((i) => i.type === 'window' && i.kind === 'battle_start' && aYear(i) === y).length);
  R.nextBuildShare = d.nb && d.nb.days ? +(d.nb.shown / d.nb.days).toFixed(2) : null;
  R.top = [...upTo(ints, minutes)].sort((a, b) => b.words - a.words).slice(0, 12).map((i) => ({ words: i.words, first: i.first, cls: i.cls, title: i.title || (i.text || '').replace(/\n/g, ' ').slice(0, 50) }));
  R.errors = [...(d.errors || []), ...(d.pageErrors || [])];
  return R;
}

async function activeMain() {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  const SEED = arg('seed', '867'), MINUTES = Number(arg('minutes', '60')), UNTIL = Number(arg('until', '873')), STAGE = arg('stage', 't1'); // пороги идущего пакета: прежние (p0, t0) — только для сравнения со старой сборкой
  const WORDS = process.argv.includes('--words'), RAW = arg('raw', '');
  const budget = JSON.parse(fs.readFileSync(path.join(__dirname, 'text-budget.json'), 'utf8'));
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
  let d;
  if (RAW && fs.existsSync(RAW) && process.argv.includes('--reuse')) d = JSON.parse(fs.readFileSync(RAW, 'utf8')); // разбор готовой записи без прогона
  else {
    const srv = await serve();
    const browser = await chromium.launch();
    const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, locale: 'ru-RU' });
    await ctx.addInitScript(activeInit);
    const page = await ctx.newPage();
    const errors = [];
    page.on('pageerror', (e) => errors.push(e.message));
    page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
    await page.goto('http://127.0.0.1:' + srv.address().port + '/play/index.html?nosw=1&seed=' + SEED);
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
    await page.evaluate(activeInstall);
    const ev = (f, a) => page.evaluate(f, a);
    await ev(() => { const it = window.__bot.item('start', 'start', document.querySelector('#start .start__foot').innerText); it.pause = it.words * 0.375 + 2; });
    await page.click('#btn-start');
    await page.waitForFunction(() => window.MK.st, null, { timeout: 120000 });
    // пролог: сцены по одной; титульный лист главы — если он ещё отдельный экран
    await page.waitForSelector('#prologue .pro__scene.is-on:not(.pro__scene--title)', { timeout: 60000 });
    for (let i = 0; i < 20; i++) {
      await sleep(1200);
      const r = await ev(() => {
        const root = document.querySelector('#prologue'); if (!root || root.classList.contains('is-leaving')) return 'done';
        const ch = root.querySelector('.pro__chapter');
        const node = ch || [...root.querySelectorAll('.pro__scene.is-on')].pop();
        const it = window.__bot.item('prologue', ch ? 'chapter_title' : 'scene', root.querySelector('.pro__top') && !ch ? root.querySelector('.pro__top').innerText + '\n' + node.innerText + '\n' + root.querySelector('.pro__foot').innerText : node.innerText); it.pause = it.words * 0.375 + 1;
        const b = ch ? root.querySelector('[data-pro=go]') : node.querySelector('[data-pro=chapter], [data-pro=go]');
        (b || node).click(); return b && b.dataset.pro === 'go' ? 'done' : 'next';
      });
      if (r === 'done') break;
    }
    // обучение: прежний показ карточками (.tut) или строка у места (.coach, её считает наблюдатель в странице)
    await page.waitForSelector('.tut, .coach', { timeout: 8000 }).catch(() => {});
    for (let i = 0; i < 20; i++) {
      await sleep(500);
      const more = await ev(() => { const c = document.querySelector('.tut__card'); if (!c) return false; const it = window.__bot.item('tutorial', 'step', c.innerText); it.pause = it.words * 0.375 + 2; c.querySelector('[data-tut=next]').click(); return true; });
      if (!more) break;
    }
    await sleep(1500);
    await ev(() => window.__bot.readSheets());
    await ev(() => window.__bot.go());
    const t0 = Date.now(); let last = 0;
    for (;;) {
      await sleep(3000);
      const s = await ev(() => ({ date: MK.st.date, go: MK.st.gameOver, days: MK.st.day - window.__bot.start, read: window.__bot.items.reduce((a, x) => a + x.pause, 0), win: MK.winOpen && MK.winCur && MK.winCur.kind }));
      if (Date.now() - last > 30000) { last = Date.now(); log(s.date, 'модель, мин', ((s.days * 0.6 + s.read) / 60).toFixed(1), s.win || '', 'ошибок', errors.length); }
      if (s.go || (Number(s.date.slice(0, 4)) >= UNTIL && s.days * 0.6 + s.read >= MINUTES * 60 + 60)) break;
      if (Date.now() - t0 > 9 * 60000) { log('лимит прогона (9 мин) на', s.date); break; }
    }
    d = await ev(() => { const B = window.__bot; B.stop = true; MK.setRunning(false); const { items, orders, days, war, refus, raids, advice, sheets, errors, start, nb } = B; return { items, orders, days, war, refus, raids, advice, sheets, errors, start, nb, end: MK.st.day, endDate: MK.st.date, gameOver: MK.st.gameOver }; });
    d.pageErrors = errors; d.seed = SEED; d.wallSec = Math.round((Date.now() - t0) / 1000);
    await browser.close(); srv.close();
    if (RAW) fs.writeFileSync(RAW, JSON.stringify(d));
  }
  const R = activeAnalyze(d, MINUTES);
  const pad = (s, n) => String(s).padEnd(n);
  const P = budget.pace[STAGE] || budget.pace.p0;
  log('зерно', R.seed, 'до', R.endDate, '· модельных минут', R.modelMin, '(часы', R.clockMin + ')', '· стадия', STAGE);
  log(pad('мера', 44), R.cuts.map((m) => pad(m + ' мин', 8)).join(''));
  log(pad('перерывов (24 §2.1: стол и итог боя — один)', 44), R.breaks.map((x) => pad(x, 8)).join(''), 'порог', P.breaks.join(' / '));
  log(pad('перерывов (счёт замера базы)', 44), R.breaksRaw.map((x) => pad(x, 8)).join(''));
  log(pad('  из них окон', 44), R.windows.map((x) => pad(x, 8)).join(''));
  log(pad('  из них тостов', 44), R.toasts.map((x) => pad(x, 8)).join(''));
  log(pad('слов на окнах и тостах', 44), R.words.map((x) => pad(x, 8)).join(''), 'порог за час', budget.hour['words_' + STAGE] || budget.hour.words_p0);
  log(pad('минут на паузе', 44), R.pauseMin.map((x) => pad(x, 8)).join(''), '· чтение без боя и заказов:', R.readMin, 'порог', P.read_minutes);
  log('перерывов в минуту:', R.cuts.map((m, k) => (R.breaks[k] / m).toFixed(2)).join(' / '), '· по годам 867–870 без вступления:', R.perYear.join(', '), 'порог', P.per_year);
  log('окон чтения по годам:', R.readWindowsPerYear.join(', '), '· не-исторических Вестей:', R.plainVestiPerYear.join(', '));
  log('пар ближе 20 с хода часов:', R.closePairs, 'из', R.pairs, '(' + Math.round(R.closeShare * 100) + ' %), медиана промежутка', R.medianGapSec, 'с');
  log('до первого решения:', R.first.screens, 'экранов,', R.first.words, 'слов,', R.first.sec, 'с (' + R.first.what + ');', R.first.list.join(' · '));
  log('стройка: заказов', R.build.orders, `(из них малых работ ${R.build.small})`, '(' + R.build.byYear.join('/') + '), медиана между ними', R.build.medianGapDays, 'дн.; строка «дальше» на виду:', R.nextBuildShare == null ? '—' : Math.round(R.nextBuildShare * 100) + ' % мирных дней');
  log('бои: первый стол на', R.firstBattleMin, 'мин (' + (R.firstBattleKind || '—') + '); столов по годам', R.battles.join('/'), R.trial ? '· проба боя: на ' + R.trial.min + ' мин, ' + R.trial.words + ' слов' : '· пробы боя не было');
  log(pad('вид перерыва', 34), pad('штук', 6), pad('медиана', 9), pad('90 %', 6), pad('макс', 6), 'слов');
  for (const c of R.byClass) log(pad(c.cls, 34), pad(c.n, 6), pad(c.median, 9), pad(c.p90, 6), pad(c.max, 6), c.sum);
  log('самые длинные:', R.top.slice(0, 8).map((t) => t.words + ' ' + t.cls + ' «' + t.title + '»').join(' | '));
  if (R.errors.length) log('ошибки:', R.errors.length, R.errors.slice(0, 5).join(' | '));
  // пороги
  const fails = [], warn = [];
  const rank = { p0: 0, t0: 1, t1: 2 }, on = (st) => rank[st || 'p0'] <= rank[STAGE];
  P.breaks.forEach((lim, k) => { const m = [10, 30, 60][k], idx = R.cuts.indexOf(m); if (idx >= 0 && R.breaks[idx] > lim) fails.push(`перерывов за ${m} мин: ${R.breaks[idx]} > ${lim}`); });
  const hourIdx = R.cuts.indexOf(60), F = budget.first_decision;
  if (R.first.words > F.words) fails.push(`слов до первого решения: ${R.first.words} > ${F.words}`);
  if (R.first.screens > F.screens) fails.push(`экранов до первого решения: ${R.first.screens} > ${F.screens}`);
  if (R.first.sec != null && R.first.sec > F.sec) fails.push(`секунд до первого решения: ${R.first.sec} > ${F.sec}`);
  if (R.perYear.some((n, k) => R.peaceYears[k] && n > P.per_year)) warn.push(`перерывов в мирный год: ${R.perYear.map((n, k) => n + (R.peaceYears[k] ? '' : ' (война)')).join(', ')} > ${P.per_year}`);
  // 24 §2.2: порог пакета; вне боёв — отдельной строкой, чтобы было видно, сколько близких пар даёт сама война
  if (R.closeShare > P.close_pairs_share) fails.push(`пар ближе 20 с: ${Math.round(R.closeShare * 100)} % > ${Math.round(P.close_pairs_share * 100)} %`);
  if (hourIdx >= 0 && R.readMin > P.read_minutes) warn.push(`минут чтения вне боя: ${R.readMin} > ${P.read_minutes}`);
  if (WORDS) {
    const lim = budget.hour['words_' + STAGE] || budget.hour.words_p0;
    if (hourIdx >= 0 && R.words[hourIdx] > lim) fails.push(`слов за час: ${R.words[hourIdx]} > ${lim}`);
    log(pad('бюджет слов: вид экрана', 28), pad('штук', 6), pad('медиана', 9), pad('норма', 7), pad('макс', 6), pad('предел', 8), 'стадия');
    for (const [k, b] of Object.entries(budget.screens)) {
      const m = R.budget[k]; if (!m) continue;
      const bad = m.max > b.max, soft = m.median > b.norm;
      log(pad(k + ' — ' + b.ru, 28).slice(0, 44), pad(m.n, 6), pad(m.median, 9), pad(b.norm, 7), pad(m.max, 6), pad(b.max, 8), (b.stage || 'p0') + (bad ? '  ВЫШЕ ПРЕДЕЛА: «' + m.worst + '»' : soft ? '  медиана выше нормы' : ''));
      if (bad || soft) (on(b.stage) ? fails : warn).push(`${b.ru}: ${bad ? 'макс ' + m.max + ' > ' + b.max + ' («' + m.worst + '»)' : 'медиана ' + m.median + ' > ' + b.norm}` + (on(b.stage) ? '' : ' — стадия ' + b.stage));
    }
  }
  for (const w of warn) log('замечание (не роняет проверку на этой стадии):', w);
  for (const f of fails) log('ПРЕВЫШЕНО:', f);
  if (OUT) fs.writeFileSync(OUT, JSON.stringify(R, null, 2));
  log(fails.length ? 'итог: порогов превышено — ' + fails.length : 'итог: в порогах');
  process.exit(fails.length ? 3 : R.errors.length ? 1 : 0);
}

(async () => {
  if (process.argv.includes('--active')) return activeMain();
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
  // Вступление встаёт чуть позже пролога и может открыться раньше автоигры — тогда его решаем здесь, иначе прогон стоит на 1 января
  await ev(() => { window.__mkAutoConfirm = true; MK.autoplay = true; MK.shotHold = false; MK.turbo = true; MK.turboBatch = 2; MK.setSpeed(5); MK.setRunning(true); if (MK.winOpen) MK.resolveNow(); });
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
    if (window.__calm) window.__calm.flush(); // весть стоит в очереди (js/calm.js): показать сейчас
    const fed = !!window.__calm && window.__calm.feed().some((r) => /^Мир/.test(r.text)); // или уже в «Последних вестях»
    const toasted = fed || document.querySelectorAll('#toasts .toast').length > toasts || !!document.querySelector('#toasts .toast[data-text^="Мир"]');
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
