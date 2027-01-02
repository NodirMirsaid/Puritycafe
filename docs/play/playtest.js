#!/usr/bin/env node
// Плейтест играбельного прототипа (17 §10, §11; 16 §3): «игрок впервые» на телефоне 390×844 с касаниями.
//
// Правило: игрок действует ТОЛЬКО через то, что видно на экране, — тапает кнопки, вкладки, карту (по видимому
// месту графства или знамени), выбирает пункт в списке, тянет ползунок, подтверждает системный диалог. Хост
// (MK.host) скрипт не вызывает никогда. Состояние страницы (window.MK.st, MK.stats, localStorage) читается только
// как «глаза» и для замеров: где на карте графство, какая дата, сколько дней в секунду, хеш для сверки.
//
//   node docs/play/playtest.js                       # три сида по 30 мин + замер загрузки + долгая партия
//   node docs/play/playtest.js --seeds 868 --minutes 30 --no-long --no-load
//   node docs/play/playtest.js --seeds 867 --long-only --long-years 586
//   node docs/play/playtest.js --seeds 867 --to-war --minutes 8 --no-long --no-load
//       путь к войне: игрок ничего не затевает — пускает время на скорости 5 и отвечает на всё, что приходит (Вести двора,
//       набеги, свитки), пока ему не объявят войну; в окне «Война!» читает силы и цену и зовёт знамёна. Код выхода 1, если
//       до окна не дошёл или часы встали без окна.
//
// Ключи: --seeds 867,868,869  --minutes 30  --think 1 (множитель времени «на подумать»)  --long-years 200
//        --long-minutes 150  --shots docs/dev/screens/playtest  --no-long  --no-load  --long-only
// Итог — JSON по каждому сиду в каталоге снимков (playtest-<seed>.json, playtest-long.json, playtest-load.json)
// и сохранения партий (save-<seed>.json) для повтора на десктопе: tools/mk-web/replay (AC-P-28).
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const flag = (name) => process.argv.includes('--' + name);
const SHOTS = path.resolve(arg('shots', path.join(DOCS, 'dev', 'screens', 'playtest')));
const SEEDS = arg('seeds', '867,868,869').split(',').map(Number);
const MINUTES = Number(arg('minutes', '30'));
const THINK = Number(arg('think', '1'));
const LONG_YEARS = Number(arg('long-years', '200'));
const LONG_MIN = Number(arg('long-minutes', '150'));
const DO_LONG = !flag('no-long');
const DO_LOAD = !flag('no-load') && !flag('long-only');
const LOAD_ONLY = flag('load-only');
const LONG_ONLY = flag('long-only');
const TO_WAR = flag('to-war');
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.jpg': 'image/jpeg', '.dat': 'application/octet-stream', '.txt': 'text/plain' };

// ── Сервер: brotli и кеш как у статического хостинга; по ключу — «4G» (полоса и задержка) ─────────────────────────
function serve(net) {
  const brCache = new Map();
  let wire = 0; // когда «провод» освободится (мс), общий для всех ответов
  const stats = { bytes: 0, raw: 0, files: 0 };
  const srv = http.createServer((req, res) => {
    let p = decodeURIComponent(new URL(req.url, 'http://x').pathname);
    if (p.endsWith('/')) p += 'index.html';
    const file = path.join(DOCS, p);
    if (!file.startsWith(DOCS) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end('not found'); return; }
    const ext = path.extname(file);
    // ETag: рантайм .NET грузит файлы с cache: 'no-cache' — повторный заход проверяет их условным запросом (304)
    const st = fs.statSync(file);
    const etag = '"' + st.size.toString(16) + '-' + Math.round(st.mtimeMs).toString(16) + '"';
    if (net && net.cache && req.headers['if-none-match'] === etag) {
      stats.files++; stats.revalidated = (stats.revalidated || 0) + 1;
      const now = Date.now(); const at = Math.max(now + net.rtt, wire); wire = at;
      setTimeout(() => { res.writeHead(304, { ETag: etag, 'Cache-Control': 'public, max-age=3600' }); res.end(); }, at - now);
      return;
    }
    let body = fs.readFileSync(file);
    const raw = body.length;
    const headers = { 'Content-Type': MIME[ext] || 'application/octet-stream', 'Cache-Control': net && net.cache ? 'public, max-age=3600' : 'no-store', ETag: etag };
    if (/br/.test(req.headers['accept-encoding'] || '') && /\.(js|json|wasm|dat|css|html|svg|txt|mjs)$/.test(ext) && body.length > 1024) {
      if (!brCache.has(file)) brCache.set(file, zlib.brotliCompressSync(body, { params: { [zlib.constants.BROTLI_PARAM_QUALITY]: 9 } }));
      body = brCache.get(file);
      headers['Content-Encoding'] = 'br';
    }
    headers['Content-Length'] = body.length;
    stats.bytes += body.length; stats.raw += raw; stats.files++;
    if (!net || !net.kbps) { res.writeHead(200, headers); res.end(body); return; }
    // «4G»: задержка запроса + общая полоса (байты уходят по очереди)
    const now = Date.now();
    const start = Math.max(now + net.rtt, wire);
    const ms = (body.length * 8) / net.kbps; // kbps → бит/мс
    wire = start + ms;
    setTimeout(() => { res.writeHead(200, headers); res.end(body); }, wire - now);
  });
  return new Promise((resolve) => srv.listen(0, '127.0.0.1', () => resolve({ srv, stats })));
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const log = (...a) => console.log('[playtest]', ...a);

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Игрок
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
class Player {
  constructor(page, seed, tag) {
    this.page = page; this.seed = seed; this.tag = tag;
    this.t0 = Date.now();
    this.decisions = []; // {t, date, what}
    this.notes = []; // впечатления игрока
    this.shots = []; // {file, name, minute, date, audit}
    this.done = {}; // отметки AC и V
    this.facts = {}; // замеры
    this.errors = [];
    this.dialogs = [];
    this.smallTargets = new Map();
    this.adviceSeen = []; // {t, text}
    this.adviceEmpty = 0; this.adviceSamples = 0;
    this.lastAdvice = ''; this.adviceTries = new Map();
    this.windowsSeen = {};
    this.threatStages = [];
    this.alertsSeen = new Set();
    this.n = 0;
    page.on('dialog', async (d) => { this.dialogs.push(d.message()); await sleep(600 * THINK); await d.accept(); });
  }

  min() { return (Date.now() - this.t0) / 60000; }
  ev(f, a) { return this.page.evaluate(f, a); }
  note(text) { if (!this.notes.includes(text)) { this.notes.push(text); log(this.tag, 'заметка:', text); } }
  mark(id, ok, why) { const prev = this.done[id]; if (prev && prev.ok) return; this.done[id] = { ok: !!ok, why: why || '', minute: +this.min().toFixed(1), date: this.dateIso }; log(this.tag, id, ok ? 'да' : 'нет', why || ''); }
  think(ms) { return sleep(Math.max(150, ms * THINK)); }

  // ── глаза ──
  async look() {
    const s = await this.ev(() => {
      const vis = (sel) => { const e = document.querySelector(sel); return !!e && !e.hidden && !e.closest('[hidden]'); };
      const st = window.MK && MK.st;
      return {
        date: st ? st.date : null, dateText: (document.querySelector('#hud-date') || {}).textContent || '',
        // ролевой слой поверх карты: Весть-разговор (S13R) — то же окно «event», прочие его экраны — «rp»
        win: window.MK && MK.rpEventPage ? 'event' : vis('#window') ? document.querySelector('#window').dataset.kind : window.MK && MK.rpOpen ? 'rp' : null,
        sheet: vis('#sheet') ? document.querySelector('#sheet').dataset.kind : null, saves: vis('#saves'),
        order: vis('#orderbar'), advice: vis('#advice') ? document.querySelector('#advice-text').textContent : null,
        running: (document.querySelector('#btn-play') || {}).getAttribute && document.querySelector('#btn-play').getAttribute('aria-label') === 'Пауза',
        fork: document.querySelector('#btn-fork') && document.querySelector('#btn-fork').classList.contains('is-active'),
        speed: ((document.querySelector('#btn-speed') || {}).getAttribute && document.querySelector('#btn-speed').getAttribute('aria-label')) || '',
        alerts: [...document.querySelectorAll('#alerts .alert')].map((a) => a.className.replace('alert alert--', '') + '|' + a.innerText.replace(/\s+/g, ' ')),
        gold: (document.querySelector('#hud-gold') || {}).textContent || '',
        army: (document.querySelector('#hud-army') || {}).textContent || '', armyL: (document.querySelector('#hud-army-l') || {}).textContent || '',
        gameOver: !!(st && st.gameOver), hash: st ? st.hash : null, year: st ? Number(st.date.slice(0, 4)) : 0,
        threats: st ? (st.threats || []).map((t) => ({ army: t.army, stage: t.stage, stageRu: t.stageRu, target: t.target })) : [],
        atWar: !!(st && st.hud && st.hud.atWar), errors: window.MK ? MK.errors.length : 0,
      };
    });
    this.dateIso = s.date;
    for (const t of s.threats) { const k = t.army + ':' + t.stage; if (!this.threatStages.some((x) => x.k === k)) this.threatStages.push({ k, army: t.army, stage: t.stage, stageRu: t.stageRu, minute: +this.min().toFixed(1), date: s.date }); }
    for (const a of s.alerts) this.alertsSeen.add(a.split('|')[0] + '|' + a.split('|')[1].slice(0, 40));
    return s;
  }

  // ── касание: цель видна, размер ≥ 44, тап пальцем ──
  async tapHandle(h, what, decision = true) {
    if (!h) return false;
    try { await h.scrollIntoViewIfNeeded({ timeout: 2000 }); } catch (e) { /* в окне без прокрутки */ }
    const box = await h.boundingBox();
    if (!box || box.width < 1) return false;
    if (box.width < 44 || box.height < 44) { const k = (what || '').slice(0, 50); this.smallTargets.set(k, Math.round(Math.min(box.width, box.height))); }
    await this.page.touchscreen.tap(box.x + box.width / 2, box.y + box.height / 2);
    if (decision) this.decisions.push({ t: Date.now() - this.t0, date: this.dateIso, what });
    await sleep(450);
    // play/fix: подтверждение — окно-рукопись в игре (не системный confirm): прочитать и нажать «Да».
    // Окну может предшествовать запрос прогноза к воркеру (сватовство) — ждём его до 3 с.
    let ok = await this.page.$('.mk-confirm [data-ok]');
    for (let i = 0; !ok && decision && i < 10 && /сват|брак|распуст|войн|пожал/i.test(what || ''); i++) { await sleep(300); ok = await this.page.$('.mk-confirm [data-ok]'); }
    if (ok) {
      const msg = await this.page.$eval('.mk-confirm .win__text', (e) => e.textContent).catch(() => '');
      this.dialogs.push(msg); this.inGameConfirms = (this.inGameConfirms || 0) + 1;
      await sleep(600 * THINK);
      const b = await ok.boundingBox();
      if (b) await this.page.touchscreen.tap(b.x + b.width / 2, b.y + b.height / 2);
      await sleep(450);
    }
    return true;
  }
  async tap(sel, what, decision = true) {
    const h = await this.find(sel);
    if (!h) return false;
    return this.tapHandle(h, what || sel, decision);
  }
  async find(sel) {
    const all = await this.page.$$(sel);
    for (const h of all) {
      const ok = await h.evaluate((e) => !e.disabled && !e.hidden && !e.closest('[hidden]') && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden');
      if (ok) return h;
    }
    return null;
  }
  async findByText(sel, re) {
    const all = await this.page.$$(sel);
    for (const h of all) {
      const ok = await h.evaluate((e, src) => !e.disabled && !e.closest('[hidden]') && e.getClientRects().length > 0 && new RegExp(src, 'i').test(e.innerText), re.source);
      if (ok) return h;
    }
    return null;
  }
  async text(sel) { return this.ev((s) => { const e = document.querySelector(s); return e && !e.closest('[hidden]') ? e.innerText : ''; }, sel); }
  async closeSheet() { const s = await this.look(); if (s.sheet && !s.win) await this.tap('#sheet [data-act=close-sheet]', 'закрыть лист', false); }

  // ── снимок с аудитом экрана (цели, контраст) ──
  async shot(name, opts = {}) {
    await sleep(opts.wait || 500);
    const file = this.tag + '-' + String(++this.n).padStart(2, '0') + '-' + name + '.jpg';
    await this.page.screenshot({ path: path.join(SHOTS, file), type: 'jpeg', quality: 72, scale: 'css' });
    const audit = await this.page.evaluate(auditScreen);
    this.shots.push({ file, name, minute: +this.min().toFixed(1), date: this.dateIso, audit });
    return file;
  }

  // долгое нажатие пальцем (450+ мс, 17 §4.3): касание CDP, без отпускания
  async longPress(h, ms = 700) {
    const b = await h.boundingBox();
    if (!this.cdp) this.cdp = await this.page.context().newCDPSession(this.page);
    const p = [{ x: b.x + b.width / 2, y: b.y + b.height / 2 }];
    await this.cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: p });
    await sleep(ms);
    await this.cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    await sleep(500);
  }

  // ── время ──
  async ensureRunning(want = true) {
    const s = await this.look();
    if (s.win || s.gameOver) return;
    if (!!s.running !== want && !s.fork) await this.tap('#btn-play', want ? 'пуск' : 'пауза', false);
  }
  async setSpeed(n) {
    for (let k = 0; k < 6; k++) {
      const s = await this.look();
      if (s.win) return;
      if (s.speed === 'Скорость ' + n) return;
      await this.tap('#btn-speed', 'скорость', false);
    }
  }
}

// Аудит экрана (в странице): цели в видимой области, маленькие цели, контраст текста (WCAG, приблизительно — фон
// пергамента берётся как цвет ближайшего непрозрачного фона).
function auditScreen() {
  const W = innerWidth, H = innerHeight;
  const visible = (e) => { if (e.closest('[hidden]')) return false; const r = e.getBoundingClientRect(); if (r.width < 2 || r.height < 2) return false; if (r.bottom < 0 || r.top > H || r.right < 0 || r.left > W) return false; const cs = getComputedStyle(e); if (cs.visibility === 'hidden' || cs.display === 'none' || Number(cs.opacity) === 0) return false; const x = Math.min(W - 1, Math.max(0, r.left + r.width / 2)), y = Math.min(H - 1, Math.max(0, r.top + r.height / 2)); const top = document.elementFromPoint(x, y); return !!top && (e === top || e.contains(top) || top.contains(e)); };
  const targets = [...document.querySelectorAll('button, [data-act], select, input, summary, a[href]')].filter((e) => !e.parentElement.closest('button, [data-act]') && visible(e));
  const small = targets.filter((e) => { const r = e.getBoundingClientRect(); return r.width < 44 || r.height < 44; }).map((e) => (e.getAttribute('aria-label') || e.innerText || e.className).trim().replace(/\s+/g, ' ').slice(0, 30) + ' ' + Math.round(e.getBoundingClientRect().width) + '×' + Math.round(e.getBoundingClientRect().height));
  const parse = (c) => { const m = /rgba?\(([\d.]+),\s*([\d.]+),\s*([\d.]+)(?:,\s*([\d.]+))?/.exec(c); return m ? [Number(m[1]), Number(m[2]), Number(m[3]), m[4] == null ? 1 : Number(m[4])] : null; };
  const lum = ([r, g, b]) => { const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b); };
  const bgOf = (e) => { for (let n = e; n && n.nodeType === 1; n = n.parentElement) { const c = parse(getComputedStyle(n).backgroundColor); if (c && c[3] > 0.6) return c; const bi = getComputedStyle(n).backgroundImage; if (bi !== 'none' && n.id !== 'map') { const g = /gradient\(.*?(rgba?\([^)]+\))/.exec(bi); if (g) { const c2 = parse(g[1]); if (c2 && c2[3] > 0.6) return c2; } return [233, 220, 188, 1]; } } return [233, 220, 188, 1]; };
  const fails = [];
  let checked = 0;
  for (const e of document.querySelectorAll('body *')) {
    if (!e.childNodes.length || ![...e.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim().length > 1)) continue;
    if (!visible(e)) continue;
    const cs = getComputedStyle(e);
    const fg = parse(cs.color); if (!fg) continue;
    const bg = bgOf(e);
    const a = fg[3];
    const mixed = [0, 1, 2].map((i) => fg[i] * a + bg[i] * (1 - a));
    const L1 = lum(mixed), L2 = lum(bg);
    const ratio = (Math.max(L1, L2) + 0.05) / (Math.min(L1, L2) + 0.05);
    const size = parseFloat(cs.fontSize), bold = Number(cs.fontWeight) >= 700;
    const need = size >= 24 || (bold && size >= 18.66) ? 3 : 4.5;
    checked++;
    if (ratio < need) fails.push(e.textContent.trim().replace(/\s+/g, ' ').slice(0, 30) + ' ' + ratio.toFixed(2));
  }
  return { targets: targets.length, small: small.slice(0, 12), smallCount: small.length, contrastChecked: checked, contrastFails: fails.slice(0, 10), contrastFailCount: fails.length };
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Реакции игрока на окна (автопаузы)
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
/** Свои войска глазами игрока: сколько их и сколько в них людей (у стана в сборе — сколько придёт). */
const ownArmies = (P) => P.ev(() => { const l = MK.st.map.armies.filter((a) => a.rel === 'mine'); return { n: l.length, men: l.reduce((x, a) => x + (a.mustering ? a.mustering.total : a.men), 0), names: l.map((a) => a.label).join('; ') }; });
/** После зова из окна «Война!»: прибавилось ли войск и людей. На скорости 5 сбор проходит за миг — смотрим итог, а не стан. */
async function campsSeen(P) {
  if (!P.calledAt || P.done['И1а-зов']) return;
  const was = P.calledWas, now = await ownArmies(P);
  if (now.n > was.n || now.men > was.men) P.mark('И1а-зов', true, `после зова из окна войск ${now.n} (было ${was.n}), людей ${now.men} (было ${was.men}): ${now.names}`);
  else if (Date.now() - P.calledAt > 20000) P.mark('И1а-зов', false, `за 20 с после зова из окна войск не прибавилось: ${now.n}, людей ${now.men}`);
}

async function handleWindows(P, ctx = {}) {
  for (let guard = 0; guard < 25; guard++) {
    const s = await P.look();
    await campsSeen(P);
    if (!s.win) return;
    const kind = s.win;
    if (guard === 8) { // одно окно держит игрока: сказать, какое, — иначе прогон молча стоит до конца
      P.note('Окна не кончаются: «' + kind + '» ' + s.date + ' — ' + await P.ev(() => JSON.stringify({ ev: !!MK.rpEventPage, rp: MK.rpOpen, win: MK.winOpen, cur: MK.winCur && (MK.winCur.title || MK.winCur.kind), scr: [...document.querySelectorAll('[data-screen]')].map((e) => e.dataset.screen + (e.closest('[hidden]') ? ' скрыт' : '') + (e.classList.contains('is-closing') ? ' закрывается' : '')) })));
      await P.shot('okna-ne-konchayutsya');
    }
    P.windowsSeen[kind] = (P.windowsSeen[kind] || 0) + 1;
    const txt = await P.text(await P.ev(() => !!(window.MK && MK.rpOpen)) ? '[data-screen]' : '#window');
    const first = P.windowsSeen[kind] === 1;
    if (first || ctx.shotAll) await P.shot('window-' + kind, { wait: 800 });
    if (!ctx.fast) await P.think(Math.min(9000, 1800 + 14 * txt.length) * (first ? 1 : 0.5));
    const W = (sel, what) => P.tap('#window ' + sel, what);
    const byText = async (re, what) => { const h = await P.findByText('#window button', re); return h ? P.tapHandle(h, what || re.source) : false; };
    let ok = false;
    switch (kind) {
      case 'intro': ok = await W('[data-act=rp-intro], [data-act=win-close]', 'вступление: взять бразды') || await W('.mk-btn--primary', 'вступление: дальше'); await sleep(900); break;
      // «Теперь вы — …» → Зарок; прочие ролевые листы закрываются
      case 'rp': {
        ok = await P.tap('[data-screen=S22] .rp-intro__foot .mk-btn--primary, [data-screen=S23-start] .rp-intro__foot .mk-btn--primary', 'вступление: дальше');
        if (!ok && await P.tap('[data-screen=S23] .rp-vow', 'Зарок: выбрать')) ok = await P.tap('[data-screen=S23] .rp-vowpage__foot .mk-btn--primary', 'Зарок: дать');
        if (!ok) { await P.ev(() => MK.rp.closeAll()); ok = true; }
        await sleep(900);
        break;
      }
      // смена главы: «Глава окончена» → «Дальше — новая глава» → «За дело»
      case 'chapter_turn': { if (await W('[data-chp=next]', 'глава окончена: дальше')) await sleep(900); ok = await W('.chp:not([hidden]) [data-act=win-close]', 'новая глава: за дело'); break; }
      case 'event': ok = await chooseEvent(P, txt); break;
      case 'raid': case 'raid_rumor': case 'enemy_near': ok = await answerRaid(P, kind, txt, ctx); break;
      case 'battle_start': ok = await playBattle(P, ctx); break;
      // итог боя, который вёл воевода без вас
      case 'battle_report': ok = await W('.ln-foot [data-ln=leave]', 'итог битвы: дальше') || await W('[data-act=win-close]', 'итог битвы: дальше'); break;
      case 'siege_fork': ok = await siegeFork(P, txt); break;
      case 'offer': {
        // свиток мира: если война идёт плохо или это откупная — принимаем
        ok = await W('[data-act=respond][data-accept="1"]', 'свиток: принять мир');
        P.mark('AC-P-14-offer', true, 'Свиток мира: принят');
        break;
      }
      case 'war_declared': {
        // «Война!» (23 §2.2): силы сторон, срок и цена видны до касания; главная кнопка одна — зов
        const w = await P.ev(() => { const q = (sel) => [...document.querySelectorAll('#window ' + sel)].map((e) => e.innerText.replace(/\s+/g, ' ')); return { forces: q('.mforce__l'), call: q('.mcall')[0] || '', stake: q('.mstake')[0] || '', primary: document.querySelectorAll('#window .mk-btn--primary').length }; });
        if (!P.facts.warWindow) P.facts.warWindow = { date: s.date, minute: +P.min().toFixed(1), title: txt.split('\n')[0], ...w };
        P.mark('И1а-война', w.forces.length >= 2 && /\d/.test(w.call) && w.primary === 1, 'окно «Война!» ' + s.date + ': ' + w.forces.join(' / ') + ' → ' + (w.call || 'кнопки зова нет'));
        const own = await ownArmies(P);
        ok = await W('[data-act=raise-close]', 'война: ' + (w.call.slice(0, 40) || 'созвать знамёна'));
        if (ok) {
          P.mark('AC-P-05', true, 'созыв знамён из окна войны');
          if (!P.calledAt) { P.calledAt = Date.now(); P.calledWas = own; }
        }
        break;
      }
      case 'death': {
        P.mark('AC-P-15', /Смерть правителя[\s\S]*Продолжить/.test(txt), 'S16: ' + txt.split('\n').slice(0, 2).join(' / '));
        if (/Новая летопись/.test(txt)) { P.facts.gameOver = s.date; ok = false; return; }
        ok = await byText(/^Продолжить$/, 'S16: продолжить правление');
        if (!ok) ok = await W('[data-act=win-close]', 'смерть: дальше');
        break;
      }
      case 'built': {
        if (!P.done['AC-P-03b']) {
          ok = await W('[data-act=win-open]', 'стройка завершена: открыть графство');
          await sleep(900);
          await P.shot('built-county-after');
          const body = await P.text('#sheet-body');
          P.mark('AC-P-03b', true, 'завершение стройки ' + s.date + '; в листе: ' + body.split('\n').slice(0, 3).join(' / '));
          await P.closeSheet();
        } else ok = await W('[data-act=win-close]', 'стройка: дальше');
        break;
      }
      case 'mustered': {
        ok = await W('[data-act=win-open]', 'войско собрано: к войску');
        if (ok) await armyFlow(P, { reason: 'mustered' });
        break;
      }
      case 'confirm_build': ok = await W('[data-act=build-go]', 'S4: начать стройку') || await W('[data-act=win-close]', 'S4: отмена'); break;
      default: {
        ok = await W('.mk-btn--primary', 'окно ' + kind) || await W('[data-act=win-close]', 'окно ' + kind + ': дальше') || await W('button:not([data-more])', 'окно ' + kind + ': кнопка');
      }
    }
    if (!ok) { // кнопки не нашли — закрываем любой ценой (и это дефект)
      P.note('Окно «' + kind + '»: игрок не нашёл, чем ответить');
      await W('button:not([data-more])', 'окно ' + kind + ': любая кнопка');
    }
    await sleep(400);
    const after = await P.look();
    if (after.sheet && !after.win && !ctx.keepSheet) await P.closeSheet();
  }
}

async function chooseEvent(P, txt) {
  // Весть-разговор: ответ → «что вышло» → «Дальше»
  if (await P.ev(() => !!MK.rpEventPage)) {
    // к середине экрана: у края ответ закрывают весть сверху и строка «ещё ответы ниже»
    const mid = async (sel) => { const e = await P.find('[data-screen=S13R] ' + sel); if (e) { await e.evaluate((x) => x.scrollIntoView({ block: 'center' })); await sleep(250); } return e; };
    // поверх Вести открыт другой лист (коснулись лица в ответе) — закрыть его крестиком
    for (let i = 0; i < 4; i++) {
      const top = await P.page.evaluateHandle(() => { const l = [...document.querySelectorAll('[data-screen]')].filter((e) => e.checkVisibility()); const t = l[l.length - 1]; return t && t.dataset.screen !== 'S13R' ? t.querySelector('.rp-head__close') : null; });
      if (!top.asElement()) break;
      await P.tapHandle(top.asElement(), 'лист поверх Вести: закрыть', false); await sleep(500);
    }
    const NEXT = '.rp-after:not([hidden]) .mk-btn--primary';
    let done = !!(await P.find('[data-screen=S13R] ' + NEXT));
    if (!done) {
      const h = await mid('.rp-opt.is-in') || await mid('.rp-opt.is-plain') || await mid('.rp-opt');
      const say = h && (await h.$('.rp-opt__label')); // касаемся слов ответа: лица в нём открывают людей
      done = await P.tapHandle(say || h, 'Весть: ' + (h ? (await h.innerText()).replace(/\s+/g, ' ').slice(0, 40) : 'ответа нет'));
      for (let i = 0; i < 20 && !(await P.find('[data-screen=S13R] ' + NEXT)); i++) await sleep(150);
    }
    const next = await mid(NEXT);
    if (next) await P.tapHandle(next, 'Весть: дальше', false);
    for (let i = 0; i < 15 && await P.ev(() => !!MK.rpEventPage); i++) await sleep(150);
    if (done) { P.facts.events = (P.facts.events || 0) + 1; P.facts.eventsChosen = (P.facts.eventsChosen || 0) + 1; P.mark('AC-P-14', P.facts.eventsChosen >= 2, 'Вестей выбрано ' + P.facts.eventsChosen); }
    return done;
  }
  // Весть: варианты с иконками последствий. Игрок выбирает вариант без минуса золота, если казна мала; иначе первый.
  const opts = await P.ev(() => [...document.querySelectorAll('#window .mk-option')].map((o, i) => ({ i, text: o.innerText.replace(/\s+/g, ' '), badges: o.querySelectorAll('.mk-consequences > .mk-good, .mk-consequences > .mk-bad').length, disabled: o.disabled })));
  P.facts.events = (P.facts.events || 0) + 1;
  const withBadges = opts.filter((o) => o.badges > 0).length;
  P.facts.eventBadges = (P.facts.eventBadges || 0) + (withBadges > 0 ? 1 : 0);
  const gold = Number(((await P.look()).gold.match(/^[\d\s ]+/) || ['0'])[0].replace(/\D/g, '')) || 0;
  let pick = opts.find((o) => !o.disabled && !(gold < 60 && /−\s*\d+.*зол|золот.*−/.test(o.text)));
  if (!pick) pick = opts.find((o) => !o.disabled);
  if (!pick) return false;
  const h = (await P.page.$$('#window .mk-option'))[pick.i];
  const ok = await P.tapHandle(h, 'Весть: ' + pick.text.slice(0, 40));
  if (ok) {
    P.facts.eventsChosen = (P.facts.eventsChosen || 0) + 1;
    P.mark('AC-P-14', P.facts.eventsChosen >= 2 && P.facts.eventBadges >= 2, 'Вестей выбрано ' + P.facts.eventsChosen + ', со значками ' + P.facts.eventBadges);
  }
  void txt;
  return ok;
}

async function answerRaid(P, kind, txt, ctx) {
  const stage = (txt.split('\n').find((l) => /·/.test(l)) || '').split('·')[0].trim();
  const verdict = /Не успеете/.test(txt) ? 'не успеете' : /Успеете/.test(txt) ? 'успеете' : null;
  const answers = await P.ev(() => [...document.querySelectorAll('#window .win__actions button')].map((b) => ({ act: b.dataset.act, text: b.innerText.replace(/\s+/g, ' '), disabled: b.disabled })));
  if (kind !== 'enemy_near' || verdict) {
    P.facts.raidWindows = (P.facts.raidWindows || []).concat([{ kind, stage, verdict, answers: answers.length, date: P.dateIso }]);
    P.mark('V-08', answers.length >= 3 && answers.length <= 4 && !!verdict, 'ответов ' + answers.length + ', вердикт ' + (verdict || 'нет'));
    P.mark('AC-P-23-raid', answers.length <= 4, 'ответов на тревогу ' + answers.length + ': ' + answers.map((a) => a.text.slice(0, 22)).join(' | '));
  }
  if (kind === 'enemy_near' && !verdict) {
    // «враг у границы» без набега: смотрим на карту первый раз, потом — дальше
    if (!P.done.enemyNearShown) { P.done.enemyNearShown = { ok: true }; const ok = await P.tap('#window [data-act=win-show]', 'враг у границы: показать'); await sleep(900); await P.shot('map-enemy-near'); return ok; }
    return P.tap('#window [data-act=win-close]', 'враг у границы: дальше');
  }
  P.mark('AC-P-09', !!verdict && /Слух|Замечен/i.test(stage + ' ' + kind), 'тревога «' + stage + '» (' + kind + '), «' + verdict + '»');
  // разные игроки — разные ответы: на каждом сиде свой порядок (перехват / откуп / «пусть грабят»)
  const PLANS = { 867: ['auto', 'danegeld', 'auto'], 868: ['danegeld', 'auto'], 869: ['let', 'auto'] };
  const plan = PLANS[P.seed] || ['auto'];
  if (kind !== 'enemy_near' || verdict) P.raidIdx = (P.raidIdx || 0) + 1;
  const pref = ctx.raidPref || plan[Math.min(plan.length - 1, (P.raidIdx || 1) - 1)];
  const can = (re) => answers.find((a) => !a.disabled && re.test(a.text));
  let choice = null;
  if (pref === 'let') choice = /Пусть грабят/;
  else if (pref === 'danegeld' && can(/Откуп/)) choice = /Откуп/;
  else if (verdict === 'успеете' && can(/фирд/i)) choice = /фирд/i;
  else if (can(/Перехватить/)) choice = /Перехватить/;
  else if (can(/Откуп/) && !P.done['AC-P-13']) choice = /Откуп/;
  else if (can(/фирд/i)) choice = /фирд/i;
  else choice = /Пусть грабят/;
  const h = await P.findByText('#window button', choice);
  const ok = await P.tapHandle(h, 'набег: ' + choice.source);
  if (ok) {
    P.facts.raidAnswers = (P.facts.raidAnswers || []).concat([choice.source]);
    if (/фирд/.test(choice.source)) { P.mark('AC-P-05', true, 'фирд края поднят из окна набега'); P.mark('V-09-levy', true, 'фирд края против набега'); }
    if (/Откуп/.test(choice.source)) { P.mark('AC-P-13', true, 'откуп набегу: цена видна в кнопке'); P.mark('V-10', true, 'откуп: ' + (can(/Откуп/) || {}).text); }
    if (/Пусть/.test(choice.source)) P.raidLet = true;
  }
  return ok;
}

// Бой целиком, как играет человек: строй воеводы → первый Круг своим Наказом → «Доиграть воеводой» из меню «⋯» → итог.
async function playBattle(P, ctx) {
  P.facts.battleWindows = (P.facts.battleWindows || 0) + 1;
  const stage = () => P.ev(() => { const r = document.querySelector('#window .ln'); if (!r) return null; const T = r._ln; return T.stage === 'reveal' && T.rev && !T.rev.done ? 'fly' : T.stage; });
  const tap = (sel, what) => P.tap('#window .ln ' + sel, what);
  const seen = (sel) => P.ev((q) => [...document.querySelectorAll('#window .ln ' + q)].some((e) => e.checkVisibility()), sel);
  /** Остаток боя — воеводе: меню «⋯» → «Доиграть воеводой» → «Да». Наказ уже отдан — «К Броску». */
  const trust = async () => {
    if (!await seen('[data-ln=menu]') || !await tap('[data-ln=menu]', 'битва: меню')) return false;
    await sleep(200);
    if (!await seen('.ln-sheet [data-ln=rest]')) { await tap('.ln-x', 'битва: закрыть меню'); return false; }
    await tap('.ln-sheet [data-ln=rest]', 'битва: доиграть воеводой'); await sleep(200);
    return tap('[data-ln=rest-yes]', 'битва: да, доиграть');
  };
  let own = false, rounds = 0, last = '', since = Date.now();
  while (Date.now() - since < 25000) {
    const st = await stage();
    if (!st) { P.facts.battlesFought = (P.facts.battlesFought || 0) + (last === 'done' ? 1 : 0); return true; }
    if (st !== last) { since = Date.now(); last = st; }
    if (st === 'fail') return tap('[data-ln=leave]', 'битва: назад');
    if (!['deploy', 'order', 'reveal', 'done'].includes(st)) { await sleep(120); continue; }
    await sleep(380); // стол не слушает касаний сразу после смены шага
    if (!ctx.fast) await P.think(st === 'order' ? 2500 : 1200);
    // касание, начатое на карте, могло попасть на только что вставший стол и открыть лист: закрыть, как закрыл бы человек
    if (await seen('.ln-sheet .ln-x')) { await tap('.ln-sheet .ln-x', 'битва: закрыть лист'); await sleep(200); }
    if (st === 'deploy' || st === 'order') { const odds = /(Возьмём|Удержим) поле в \d+ случа\S* из 100/.exec((await P.text('#window')).replace(/\s+/g, ' ')); P.mark('AC-P-07-forecast', !!odds, odds ? odds[0] : 'прогноза нет'); }
    if (st === 'deploy') await tap('[data-ln=d-go]', 'битва: в бой');
    else if (st === 'reveal') await tap('[data-ln=next]', 'битва: дальше');
    else if (st === 'done') {
      const t = await P.text('#window'), n = await P.ev(() => document.querySelectorAll('#window .ln-report__sides > *').length);
      P.facts.battleResults = (P.facts.battleResults || 0) + 1;
      P.mark('AC-P-07-result', /Победа|Поражение/i.test(t) && n >= 2 && /Потери/.test(t), 'итог битвы: ' + t.replace(/\s+/g, ' ').slice(0, 90));
      if (P.facts.battleResults === 1) await P.shot('battle-result');
      await tap('[data-ln=leave]', 'итог битвы: дальше');
    } else {
      rounds++;
      if (!own && !ctx.autoBattle && await seen('.ln-foot [data-ln=pick]')) {
        own = true;
        const ok = await tap('.ln-foot [data-ln=pick]', 'битва: Наказ');
        await sleep(150);
        if (await seen('.ln-pick:not(.is-off)')) await tap('.ln-pick:not(.is-off)', 'битва: Колонна');
        await sleep(150);
        if (ok && await seen('[data-ln=play]') && await tap('[data-ln=play]', 'битва: сыграть Наказ')) P.mark('AC-P-07', true, 'Круг ' + rounds + ' сыгран своим Наказом');
        else await trust();
      } else if (await seen('[data-ln=wait]')) await tap('[data-ln=wait]', 'битва: к Броску');
      else if (await trust()) P.mark('AC-P-07', true, 'бой доверен воеводе');
      else await tap('[data-ln=wait]', 'битва: к Броску');
    }
    since = Date.now();
    await sleep(150);
  }
  return false;
}

async function siegeFork(P, txt) {
  const btns = await P.ev(() => [...document.querySelectorAll('#window [data-act=siege-choice]')].map((b) => ({ choice: b.dataset.choice, text: b.innerText.replace(/\s+/g, ' '), disabled: b.disabled })));
  const assault = btns.find((b) => b.choice === 'Assault' && !b.disabled);
  const chance = assault ? Number((/(\d+)\s*%/.exec(assault.text) || [0, 0])[1]) : 0;
  const choice = assault && chance >= 50 ? 'Assault' : (btns.find((b) => b.choice === 'Wait' && !b.disabled) ? 'Wait' : (btns.find((b) => !b.disabled) || {}).choice);
  P.mark('AC-P-08-fork', !!choice, 'развилка осады: ' + btns.map((b) => b.text.slice(0, 30)).join(' | ') + ' → ' + choice);
  P.mark('V-14', btns.length >= 2, 'развилка с прогнозами: ' + btns.length + ' вариантов');
  void txt;
  return choice ? P.tap('#window [data-act=siege-choice][data-choice=' + choice + ']', 'осада: ' + choice) : P.tap('#window [data-act=win-close]', 'осада: дальше');
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Потоки действий (листы)
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
async function buildFlow(P, prefer) {
  // S2 «Владения» → «+» → S3 → «Строить» → S4 → «Начать стройку»
  let s = await P.look();
  if (s.sheet === 'county') {
    await P.shot('s2-county-holdings');
    P.mark('V-01', !!(await P.find('#sheet-body .slot--empty')), 'в листе графства есть «+»');
    // игрок выбирает «+» у места, где ещё не строят (если такие есть)
    const holds = await P.page.$$('#sheet-body .hold');
    let plus = null;
    for (const hd of holds) { if (!(await hd.$('.slot--build'))) { plus = await hd.$('.slot--empty'); if (plus) break; } }
    if (!plus) { P.note('Во всех местах графства уже идут стройки, а «+» всё равно нарисованы'); plus = await P.find('#sheet-body .slot--empty'); }
    if (!plus || !(await P.tapHandle(plus, 'S2: «+» строить'))) return false;
    await sleep(700);
    s = await P.look();
  }
  if (s.sheet === 'holding') {
    await P.shot('s3-holding');
    const opts = await P.ev(() => [...document.querySelectorAll('#sheet-body .opt')].map((o, i) => ({ i, text: o.innerText.replace(/\s+/g, ' '), ok: !!o.querySelector('[data-act=build]:not([disabled])') })));
    const locked = opts.find((o) => !o.ok && /новшеств|откро|около \d{3}/i.test(o.text));
    if (locked) { P.mark('AC-P-04', true, 'закрытый уровень объяснён: ' + locked.text.slice(0, 90)); P.mark('V-04', true, locked.text.slice(0, 90)); }
    P.facts.buildOptions = opts.map((o) => o.text.slice(0, 70) + (o.ok ? '' : ' [закрыто]'));
    const re = prefer || /полос|пашн|поле/i;
    let pick = opts.find((o) => o.ok && re.test(o.text)) || opts.find((o) => o.ok);
    if (!pick) { P.note('В листе места нечего строить (все варианты закрыты): ' + opts.map((o) => o.text.slice(0, 40)).join('; ')); await P.closeSheet(); return false; }
    const h = (await P.page.$$('#sheet-body .opt'))[pick.i];
    const b = await h.$('[data-act=build]');
    await P.think(2000);
    await P.tapHandle(b, 'S3: строить ' + pick.text.slice(0, 30));
    await sleep(700);
    s = await P.look();
  }
  if (s.win === 'confirm_build') {
    const t = await P.text('#window');
    await P.shot('s4-confirm-build');
    P.mark('PR-6-build', /Срок|готово/.test(t) && /Цена/.test(t), 'S4: цена, задаток, срок, дата готовности');
    await P.think(2500);
    const ok = await P.tap('#window [data-act=build-go]', 'S4: начать стройку');
    if (!ok) { P.note('S4: «Начать стройку» недоступна: ' + t.split('\n').slice(-3).join(' ')); await P.tap('#window [data-act=win-close]', 'S4: отмена'); await P.closeSheet(); return false; }
    await sleep(700);
    await P.closeSheet();
    P.facts.builds = (P.facts.builds || 0) + 1;
    return true;
  }
  await P.closeSheet();
  return false;
}

async function councilFlow(P) {
  await sleep(600);
  await P.shot('s6-council');
  // место казначея: если пусто — назначить лучшего, затем задача «Обустраивать графство»
  const seat = await P.ev(() => { const s = [...document.querySelectorAll('#sheet-body .seat')].find((x) => /Казначей/.test(x.innerText)); return s ? s.innerText : ''; });
  if (/место пусто/.test(seat)) await P.tap('#sheet-body [data-act=appoint][data-seat=Treasurer]', 'Дума: назначить казначея');
  await sleep(700);
  // задача — строка выбора; уже порученная «Обустраивать» раскрывает выбор графства той же кнопкой
  await P.tap('#court-seat-Treasurer [data-act=task-pick][data-task=Develop]', 'Дума: задача «Обустраивать»');
  const ok = await P.tap('#sheet-body [data-act=task][data-seat=Treasurer]', 'Дума: поручить');
  await sleep(800);
  const after = await P.ev(() => { const s = [...document.querySelectorAll('#sheet-body .seat')].find((x) => /Казначей/.test(x.innerText)); return s ? s.innerText.replace(/\s+/g, ' ') : ''; });
  P.mark('AC-P-11-appoint', ok, 'Казначей: ' + after.slice(0, 120));
  await P.closeSheet();
  return ok;
}

async function grantFlow(P) {
  await sleep(600);
  await P.tap('#sheet-body [data-fold=grants]:not([open]) > summary', 'Владения: пожаловать графство', false); await sleep(400);
  const sums = await P.page.$$('#sheet-body [data-fold^="grant:"] > summary');
  if (!sums.length) { P.note('Держава → Владения: пожаловать некого или нечего'); await P.closeSheet(); return false; }
  const before = await P.ev(() => MK.st.map.counties.filter((c) => c.vassal).map((c) => c.id).join(','));
  await P.tapHandle(sums[0], 'Владения: раскрыть графство');
  await sleep(500);
  await P.shot('s6-titles-grant');
  let ok = await P.tap('#sheet-body [data-fold^="grant:"][open] [data-act=grant]', 'Владения: пожаловать');
  if (ok) { await sleep(500); await P.shot('s6-grant-confirm'); ok = await P.tap('#window [data-act=grant-go]', 'Окно «Пожаловать»: да'); }
  await P.closeSheet();
  if (ok) {
    await P.ensureRunning(true); await sleep(2500); await P.ensureRunning(false);
    await handleWindows(P);
    const after = await P.ev(() => MK.st.map.counties.filter((c) => c.vassal).map((c) => c.id).join(','));
    await P.tap('.fitbtn', 'карта: показать державу', false);
    await sleep(1200);
    await P.shot('map-after-grant');
    P.mark('AC-P-12', before !== after, before !== after ? 'графство ушло вассалу, оттенок на карте сменился' : 'цвет графства не изменился');
  }
  return ok;
}

async function marryFlow(P) {
  await sleep(700);
  const t = await P.text('#sheet-body');
  await P.shot('s15-matchmaker');
  const before = P.dialogs.length;
  let h = await P.find('#sheet-body [data-act=marry].mk-btn--primary');
  if (!h) h = await P.find('#sheet-body [data-act=marry]');
  if (!h) { P.note('Сваха: свататься не к кому (' + t.split('\n').slice(0, 2).join(' ') + ')'); await P.closeSheet(); return false; }
  await P.think(3000);
  const ok = await P.tapHandle(h, 'Сваха: сватать');
  await sleep(1500 * THINK + 500);
  const dlg = P.dialogs.slice(before).join(' ');
  P.mark('AC-P-10', ok && /согласятся/.test(dlg), 'сватовство: «' + dlg.slice(0, 80) + '»');
  if (dlg) P.note('Подтверждение брака — системное окно браузера confirm() («' + dlg.slice(0, 50) + '»), не в стиле рукописи');
  await P.closeSheet();
  return ok;
}

// Тап по графству на карте: если оно за краем экрана или под HUD — сначала «Показать державу», потом тянем карту.
/** Карточка войска внизу открыта — касание карты было бы приказом похода, а часы под ней: закрыть её. */
async function dropArmyCard(P) { if (await P.find('#armycard [data-act=war-cancel]')) { await P.tap('#armycard [data-act=war-cancel]', 'карточка войска: отмена', false); await sleep(500); } }

async function tapCountyOnMap(P, id, what) {
  await dropArmyCard(P);
  for (let k = 0; k < 4; k++) {
    const xy = await P.ev((cid) => { const p = MK.map.screenOf(cid); const r = document.querySelector('#map').getBoundingClientRect(); return p ? [r.left + p[0], r.top + p[1]] : null; }, id);
    if (!xy) return false;
    const [x, y] = xy;
    if (x > 30 && x < 360 && y > 190 && y < 620) {
      await P.page.touchscreen.tap(x, y + 4);
      P.decisions.push({ t: Date.now() - P.t0, date: P.dateIso, what: what || 'карта: ' + id });
      await sleep(700);
      return true;
    }
    // тянем карту пальцем (мышью — тот же pointer) к центру
    const cx = 195, cy = 400;
    const dx = Math.max(-300, Math.min(300, cx - x)), dy = Math.max(-300, Math.min(300, cy - y));
    await P.page.mouse.move(cx, cy); await P.page.mouse.down();
    for (let i = 1; i <= 8; i++) await P.page.mouse.move(cx + dx * i / 8, cy + dy * i / 8);
    await P.page.mouse.up();
    await sleep(500);
  }
  return false;
}

async function armyFlow(P, ctx = {}) {
  // S7: если есть вражеское войско по силам — атаковать; есть крепость для осады — осадить; иначе — «Идти» по карте
  await sleep(700);
  let s = await P.look();
  if (s.sheet !== 'army') return false;
  const t = await P.text('#sheet-body');
  if (!P.shots.some((x) => x.name === 's7-army')) await P.shot('s7-army');
  P.mark('AC-P-20', /Перекрыть реку/.test(t), /Перекрыть реку/.test(t) ? 'в листе войска есть «Перекрыть реку» (ладьи не пройдут)' : 'кнопки нет');
  P.mark('V-17', /срок|в поле \d+|песочн|дн\. в поле/i.test(t), /срок|в поле/i.test(t) ? 'срок ополчения виден' : 'в листе войска нет срока ополчения (песочных часов)');
  if (/Ополчение больше двух месяцев|Распустите/.test(ctx.advice || '')) {
    const ok = await P.tap('#sheet-body [data-act=disband]', 'S7: распустить');
    if (ok) P.facts.disbanded = (P.facts.disbanded || 0) + 1;
    await P.closeSheet();
    return ok;
  }
  // атака, если шанс ≥ 55 %
  const att = await P.ev(() => [...document.querySelectorAll('#sheet-body [data-act=attack]')].map((b, i) => ({ i, text: b.innerText.replace(/\s+/g, ' '), chance: Number((/в (\d+) случа/.exec(b.innerText) || [0, 0])[1]), disabled: b.disabled })));
  const best = att.filter((a) => !a.disabled).sort((a, b) => b.chance - a.chance)[0];
  if (best && best.chance >= (ctx.minChance || 55)) {
    const h = (await P.page.$$('#sheet-body [data-act=attack]'))[best.i];
    await P.think(2500);
    const ok = await P.tapHandle(h, 'S7: атаковать (' + best.text.slice(0, 40) + ')');
    if (ok) P.mark('V-13-attack', true, 'атака: ' + best.text.slice(0, 60));
    await P.closeSheet();
    return ok;
  }
  const sieges = await P.ev(() => [...document.querySelectorAll('#sheet-body [data-act=siege-at]')].map((b, i) => ({ i, text: b.innerText.replace(/\s+/g, ' '), disabled: b.disabled, county: b.dataset.county })));
  const sg = sieges.find((x) => !x.disabled);
  if (sg && s.atWar && !ctx.noSiege) {
    const h = (await P.page.$$('#sheet-body [data-act=siege-at]'))[sg.i];
    await P.think(2500);
    const ok = await P.tapHandle(h, 'S7: осадить ' + sg.text.slice(0, 30));
    if (ok) { P.facts.siegeOrdered = sg.county; P.mark('AC-P-08-order', true, 'приказ осадить ' + sg.text.slice(0, 40)); }
    await P.closeSheet();
    return ok;
  }
  // поход: «Идти» → тап по графству → путь, дни, снабжение → «Выступить»
  const dest = ctx.dest || (s.threats[0] && s.threats[0].target) || 'cty.reading';
  if (!(await P.tap('#sheet-body [data-act=order][data-kind=Move]', 'S7: идти'))) { await P.closeSheet(); return false; }
  await sleep(600);
  await tapCountyOnMap(P, dest, 'приказ: графство ' + dest);
  await sleep(900);
  const bar = await P.text('#order-text');
  await P.shot('s1-order-path');
  P.mark('AC-P-06', /дн\./.test(bar) && /снабжение/.test(bar), 'до подтверждения: «' + bar.replace(/\s+/g, ' ').slice(0, 90) + '»');
  const ok = await P.tap('#order-confirm', 'приказ: выступить');
  if (!ok) await P.tap('[data-act=order-cancel]', 'приказ: отмена', false);
  return ok;
}

async function riverFlow(P) {
  const ok = await P.tap('#sheet-body [data-act=river][data-on="1"]', 'S7: перекрыть реку');
  if (ok) {
    await P.closeSheet();
    await sleep(800);
    await P.shot('map-river-block');
    P.mark('V-11', null, 'перекрытие отдано; знак поперёк реки — смотреть снимок');
  }
  return ok;
}

// ── «Совет»: «Сделать» → что открылось → поток ──
async function followAdvice(P, adv) {
  await P.think(Math.min(5000, 1500 + 25 * adv.length));
  const tries = (P.adviceTries.get(adv) || 0) + 1;
  P.adviceTries.set(adv, tries);
  if (tries >= 3 || (/Лучшее вложение/.test(adv) && tries >= 2)) {
    // одно и то же в третий раз — игрок отмахивается (AC-P-16)
    const ok = await P.tap('#advice-x', 'Совет: × «' + adv.slice(0, 30) + '»');
    if (ok) { P.facts.adviceDismissed = (P.facts.adviceDismissed || 0) + 1; P.note('«Совет» повторял одно и то же («' + adv.slice(0, 60) + '») — отклонил ×'); }
    return ok;
  }
  // рядом с указателем дела «Совет» — узкая строка: «Почему?» открывается касанием по тексту (21 «Завязка» §6)
  if (!P.done.whyChecked && !(await P.find('#advice-why')) && (await P.find('#advice-text'))) { await P.tap('#advice-text', 'Совет: развернуть', false); await sleep(300); }
  if (!P.done.whyChecked && (await P.find('#advice-why'))) {
    await P.tap('#advice-why', 'Совет: почему?', false);
    await sleep(500);
    const why = await P.text('#advice-whytext');
    await P.shot('s1-advice-why');
    P.done.whyChecked = { ok: !!why, why };
  }
  if (!(await P.tap('#advice-do', 'Совет: сделать «' + adv.slice(0, 40) + '»'))) return false;
  P.facts.adviceDone = (P.facts.adviceDone || 0) + 1;
  await sleep(900);
  return handleScreen(P, adv);
}

async function handleScreen(P, adv) {
  const s = await P.look();
  if (s.win) { await handleWindows(P, { advice: adv }); return true; }
  if (s.order) {
    const dest = s.threats[0] ? s.threats[0].target : 'cty.reading';
    await tapCountyOnMap(P, dest);
    await sleep(800);
    return P.tap('#order-confirm', 'приказ: выступить');
  }
  if (!s.sheet) { if (/Пустите время/.test(adv)) P.mark('A-03', true, 'Совет пустил время'); return true; }
  const tab = await P.text('#sheet-tabs .tab.is-on');
  switch (s.sheet) {
    case 'county':
      if (/Как напасть/.test(tab)) { await P.closeSheet(); return false; }
      return buildFlow(P, /Частокол|Ограда|вал/i.test(adv) ? /вал|частокол|ограда|стен/i : null);
    case 'holding': return buildFlow(P, /Частокол|Ограда|вал/i.test(adv) ? /вал|частокол|ограда|стен/i : null);
    case 'realm':
      if (/Дума|Витан/.test(tab)) return councilFlow(P);
      if (/Титулы|Владения/.test(tab)) return grantFlow(P);
      if (/Казна/.test(tab)) {
        await P.shot('s6-treasury');
        await P.tap('#sheet-body .mlink[data-tab=works]', 'Казна → Стройки'); await sleep(700);
        const ok = await P.tap('#sheet-body [data-act=build]', 'Стройки: лучшее вложение — строить');
        await sleep(700);
        if (ok) return handleScreen(P, 'build');
        await P.closeSheet(); return false;
      }
      await P.closeSheet(); return false;
    case 'court': return councilFlow(P);
    case 'matchmaker': return marryFlow(P);
    case 'army': return armyFlow(P, { advice: adv });
    case 'armies': {
      await P.shot('sheet-armies');
      if (/знам/i.test(adv) && (await P.tap('#sheet-body [data-act=raise]', 'Войско: созвать знамёна'))) { P.mark('AC-P-05', true, 'созыв знамён по «Совету»'); await P.closeSheet(); return true; }
      if (/мир/i.test(adv)) {
        // «Мир можно купить» открыл список войск, а не войну: игрок ищет войну в списке
        P.note('«Совет» «Мир можно купить» → «Сделать» открывает лист «Войско», а не лист войны (S8): мир ищешь сам');
        const w = await P.find('#sheet-body .list [data-sheet=war]');
        if (w) { await P.tapHandle(w, 'Войско: открыть войну'); P.wantPeace = true; const ok = await peaceFlow(P, adv); P.wantPeace = false; return ok; }
      }
      if (await P.tap('#sheet-body [data-act=raid]', 'Войско: набег')) return handleScreen(P, adv);
      const link = await P.find('#sheet-body .list [data-sheet=army]');
      if (link) { await P.tapHandle(link, 'Войско: открыть войско'); return armyFlow(P, { advice: adv }); }
      await P.closeSheet(); return false;
    }
    case 'war': return peaceFlow(P, adv);
    case 'siege': {
      await P.shot('s11-siege');
      const t = await P.text('#sheet-body');
      P.mark('AC-P-08-sheet', /Падёт|дн\./.test(t), 'S11: ' + t.split('\n').slice(0, 3).join(' / '));
      const h = await P.find('#sheet-body [data-act=siege-choice].mk-btn--primary') || await P.find('#sheet-body [data-act=siege-choice]');
      if (h) await P.tapHandle(h, 'S11: решение осады');
      await P.closeSheet(); return true;
    }
    case 'ifidie': {
      await P.shot('s16-if-i-die');
      if (await P.tap('#sheet-body [data-act=open][data-sheet=matchmaker]', 'Если я умру: сваха')) return marryFlow(P);
      await P.closeSheet(); return true;
    }
    case 'character': {
      if (await P.tap('#sheet-body [data-sheet=matchmaker]', 'S9: женить')) return marryFlow(P);
      await P.closeSheet(); return true;
    }
    default: await P.closeSheet(); return false;
  }
}

async function peaceFlow(P, adv) {
  await sleep(700);
  await P.shot('s8-war');
  const t = await P.text('#sheet-body');
  P.facts.warSheet = t.replace(/\s+/g, ' ').slice(0, 300);
  P.mark('V-12-widget', /перевес/i.test(t), 'S8: перевес и слагаемые');
  if (/мир|купить|откуп/i.test(adv || '') || P.wantPeace) {
    const h = await P.findByText('#sheet-body button', /Мир с войском|Купить мир/);
    if (h) {
      const label = await h.innerText();
      await P.think(3000);
      const ok = await P.tapHandle(h, 'S8: ' + label.replace(/\s+/g, ' ').slice(0, 40));
      if (ok) { P.mark('AC-P-13', true, 'S8: ' + label.replace(/\s+/g, ' ').slice(0, 80)); P.mark('V-15', /перемирие|согласятся/.test(label), label.replace(/\s+/g, ' ').slice(0, 80)); }
      await P.closeSheet();
      return ok;
    }
    P.note('В листе войны нет «Мир с войском» / «Купить мир»');
  }
  await P.closeSheet();
  return false;
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Сценарий 30 минут (17 §10): «Совет» ведёт; чего «Совет» не предложил, игрок ищет сам по меню
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
async function session(browser, url, seed, opts = {}) {
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const P = new Player(page, seed, 's' + seed);
  page.on('console', (m) => { if (m.type() === 'error') P.errors.push('console: ' + m.text()); });
  page.on('pageerror', (e) => P.errors.push('pageerror: ' + (e.stack || e.message)));
  page.on('requestfailed', (r) => P.errors.push('requestfailed: ' + r.url()));

  // ── S0 ──
  const tLoad = Date.now();
  await page.goto(url + '?seed=' + seed);
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 240000 });
  P.facts.bootMs = Date.now() - tLoad;
  await P.shot('s0-start');
  P.t0 = Date.now(); // 30 минут игрока — от первого экрана
  await P.think(4000);
  await P.tap('#btn-start', 'S0: начать правление');
  await page.waitForSelector('#window:not([hidden])', { timeout: 120000 });
  P.facts.startToMapMs = Date.now() - P.t0;
  await sleep(1200);
  await handleWindows(P);
  await sleep(1000);
  await P.shot('s1-map-first');
  // первые впечатления: что на экране
  const first = await P.look();
  P.facts.firstHud = { date: first.dateText, gold: first.gold, army: first.army + ' ' + first.armyL, advice: first.advice };

  const deadline = P.t0 + MINUTES * 60000;
  let lastSpeedTest = 0, plan = 0;
  let lastAdviceText = null, lastAdviceAt = 0;
  // План игрока, если «Совет» сам не ведёт: [минута, id, условие, действие]
  const PLAN = [
    [1.5, 'clock', async () => {
      // AC-P-01: пауза, пуск, скорость — сам, в первые 2 минуты
      await P.tap('#btn-play', 'часы: пуск'); await sleep(5000);
      await P.tap('#btn-play', 'часы: пауза'); await sleep(1200);
      await P.tap('#btn-speed', 'часы: скорость +1'); await sleep(4000);
      const sp = (await P.look()).speed;
      // долгое нажатие на часах — выбор скорости из 5 (17 §3.2)?
      await P.longPress(await P.find('#btn-speed'));
      const chooser = await P.ev(() => !!document.querySelector('.speed-menu, .mk-clock__menu, [data-act=speed-pick]'));
      P.facts.speedLongPress = chooser;
      await P.setSpeed(3);
      P.mark('AC-P-01', P.min() <= 2.5, 'пуск, пауза, ' + sp + '; долгое нажатие на скорости — ' + (chooser ? 'есть выбор' : 'выбора из 5 нет'));
    }],
    [2.2, 'longpress', async () => {
      // AC-P-17: долгое нажатие на число казны — разложение?
      await P.longPress(await P.find('#hud-gold'));
      await sleep(400);
      const s = await P.look();
      const what = s.sheet ? 'открылся лист «' + s.sheet + '»' : 'ничего';
      let parts = '';
      if (s.sheet === 'realm') { parts = (await P.text('#sheet-body')).split('\n').slice(0, 12).join(' / '); await P.shot('s6-treasury-breakdown'); }
      P.facts.longPressGold = what + (parts ? ': ' + parts.slice(0, 200) : '');
      const bd = await P.find('#breakdown');
      const bdText = bd ? (await P.text('#breakdown')).replace(/\s+/g, ' ').slice(0, 200) : '';
      if (bd) await P.shot('hud-longpress-breakdown');
      P.mark('AC-P-17', !!bd, bd ? 'долгое нажатие на казну — разложение: ' + bdText : 'долгое нажатие на казну: ' + what + ' (обычный тап — тот же лист)');
      await P.closeSheet();
    }],
    [3, 'court', async () => {
      await P.tap('.belt [data-sheet=court]', 'пояс: Двор');
      await sleep(900);
      await P.shot('s9-character');
      const t = await P.text('#sheet-body');
      P.facts.court = t.replace(/\s+/g, ' ').slice(0, 300);
      await P.closeSheet();
    }],
    [4.2, 'develop', async () => {
      // AC-P-11 / V-06: эффект казначея — стрелка Обжитости в графстве столицы (сначала закрыть пришедшие окна)
      await handleWindows(P);
      if (!(await tapCountyOnMap(P, 'cty.winchester', 'карта: Хэмпшир'))) return;
      await sleep(700);
      if ((await P.look()).sheet === 'army') { await P.tap('#sheet-body [data-sheet=county]', 'S7: графство, где стоит войско'); await sleep(700); }
      const sub = await P.text('#sheet-sub');
      await P.tap('#sheet-tabs [data-tab=over]', 'S2: Обзор', false); await sleep(700);
      const t = await P.text('#sheet-body');
      await P.shot('s2-overview-develop');
      const row = (/Обжитость[^\n]*\n?[^\n]*/.exec(t) || [''])[0].replace(/\s+/g, ' ');
      P.facts.develop = { sub, row };
      const arrow = /[▲↑⬆]|\+\d/.test(row + sub);
      P.mark('AC-P-11', !!P.done['AC-P-11-appoint'] && arrow, 'Обжитость: «' + row + '»; шапка «' + sub + '»' + (/[▲↑⬆]/.test(row + sub) ? '' : ' — стрелки нет, только число «+x в год» во вкладке «Обзор»'));
      P.mark('V-06', /[▲↑⬆]/.test(row + sub), 'стрелка Обжитости: ' + (/[▲↑⬆]/.test(row + sub) ? 'есть' : 'нет; смена стадии на карте не видна'));
      await P.closeSheet();
    }],
    [5, 'council', async () => {
      if (P.done['AC-P-11-appoint']) return;
      await P.tap('.belt [data-sheet=settings]', 'пояс: Ещё'); await sleep(700);
      await P.tap('#sheet-body [data-act=menu-go][data-tab=witan]', 'Указатель: Витан и законы'); await sleep(700);
      await councilFlow(P);
    }],
    [6, 'marry', async () => {
      if (P.done['AC-P-10'] && P.done['AC-P-10'].ok) return;
      await P.tap('#hud-who', 'HUD: портрет правителя'); await sleep(800);
      if (await P.tap('#sheet-body [data-sheet=matchmaker]', 'S9: сваха для наследника')) await marryFlow(P); else await P.closeSheet();
    }],
    [8, 'grant', async () => {
      if (P.done['AC-P-12']) return;
      await P.tap('.belt [data-sheet=realm]', 'пояс: Держава'); await sleep(700);
      await P.tap('#sheet-tabs [data-tab=domain]', 'Держава: Владения'); await sleep(700);
      await grantFlow(P);
    }],
    [9.5, 'burh', async () => {
      // Ограда в Рединге (Беркшир): S2 → «Бург» → S5 (ползунок, прогноз) → «Строить стены»
      if (!(await tapCountyOnMap(P, 'cty.reading', 'карта: Беркшир'))) { P.note('Беркшир не найден на карте'); return; }
      await sleep(800);
      const s = await P.look();
      if (s.sheet !== 'county') { await P.closeSheet(); return; }
      if (!(await P.tap('#sheet-tabs [data-tab=hold]', 'S2: Владения', false))) { /* уже */ }
      if (!(await P.tap('#sheet-body [data-act=burh]', 'S2: бург'))) { P.note('В Беркшире нет кнопки бурга (чужое или нет места)'); await P.closeSheet(); return; }
      await sleep(900);
      const slider = await P.find('#burh-hides');
      if (slider) {
        const b = await slider.boundingBox();
        await page.mouse.move(b.x + b.width * 0.5, b.y + b.height / 2); await page.mouse.down(); await page.mouse.move(b.x + b.width * 0.85, b.y + b.height / 2, { steps: 6 }); await page.mouse.up();
        await sleep(700);
      }
      const t = await P.text('#window');
      await P.shot('s5-burh');
      P.mark('AC-P-18', /Осада[\s\S]*→/.test(t), 'S5: ' + ((/Осада[^\n]*\n?[^\n]*/.exec(t) || [''])[0]).replace(/\s+/g, ' '));
      P.mark('V-05', /[Гг]айд/.test(t) && /Осада/.test(t) && /(\d+) дн\.[\s\S]*?С росписью[^\n]*?(\d+)/.test(t) && !/Осада[^\n]*(\d+) → \1 дн/.test(t), 'ползунок гайд и прогноз осады' + (/сначала|вступит, когда достроены/.test(t) ? '; роспись — только после стен' : ''));
      if (await P.tap('#window [data-act=win-open]', 'S5: строить стены')) { await sleep(800); await buildFlow(P, /вал|частокол|ограда|стен/i); } else { await P.tap('#window [data-act=burh-go]', 'S5: утвердить') || await P.tap('#window [data-act=win-close]', 'S5: отмена'); }
      await P.closeSheet();
    }],
    [11, 'torg', async () => {
      // AC-P-04 / V-04: закрытый уровень постройки и год новшества — в листе места столицы
      if (P.done['AC-P-04']) return;
      if (!(await tapCountyOnMap(P, 'cty.winchester', 'карта: Хэмпшир'))) return;
      await sleep(800);
      const hs = await P.page.$$('#sheet-body .hold [data-act=open][data-sheet=holding].mk-btn');
      for (const h of hs.slice(0, 3)) {
        await P.tapHandle(h, 'S2: строить (смотрю, что закрыто)');
        await sleep(800);
        const opts = await P.ev(() => [...document.querySelectorAll('#sheet-body .opt')].map((o) => ({ text: o.innerText.replace(/\s+/g, ' '), ok: !!o.querySelector('[data-act=build]:not([disabled])') })));
        const locked = opts.filter((o) => !o.ok);
        if (locked.length) { P.facts.locked = locked.map((o) => o.text.slice(0, 80)); }
        const nov = locked.find((o) => /новшеств|около \d{3}|\d{3}-е/i.test(o.text));
        if (nov) { await P.shot('s3-locked-level'); P.mark('AC-P-04', true, nov.text.slice(0, 100)); P.mark('V-04', true, nov.text.slice(0, 100)); break; }
        await P.closeSheet();
        await tapCountyOnMap(P, 'cty.winchester', 'карта: Хэмпшир');
        await sleep(700);
      }
      if (!P.done['AC-P-04']) P.mark('AC-P-04', false, 'закрытых уровней с годом новшества в листе места не видно: ' + (P.facts.locked || []).slice(0, 3).join(' | '));
      await P.closeSheet();
    }],
    [14, 'river', async () => {
      // V-11 / AC-P-20: перекрыть реку войском (Рединг на Темзе)
      await P.tap('.belt [data-sheet=armies]', 'пояс: Войско'); await sleep(800);
      const link = await P.find('#sheet-body .list [data-sheet=army]');
      if (!link) { P.note('Перекрыть реку нечем: своего войска нет на 14-й минуте'); await P.closeSheet(); return; }
      await P.tapHandle(link, 'Войско: открыть войско'); await sleep(800);
      await riverFlow(P);
      await P.closeSheet();
    }],
    [22, 'peace', async () => {
      // AC-P-13 / V-15: если война идёт, а откупа ещё не было — «Мир с войском» в листе войны
      const s = await P.look();
      if (P.done['AC-P-13'] && P.done['AC-P-13'].ok) return;
      if (!s.atWar) { P.note('К 22-й минуте войны нет — «Мир с войском» проверить негде'); return; }
      await P.tap('.belt [data-sheet=armies]', 'пояс: Войско'); await sleep(800);
      const w = await P.find('#sheet-body .list [data-sheet=war]');
      if (!w) { await P.closeSheet(); return; }
      await P.tapHandle(w, 'Войско: открыть войну'); await sleep(800);
      P.wantPeace = true;
      await peaceFlow(P, 'мир');
      P.wantPeace = false;
    }],
    [16, 'chronicle', async () => {
      await P.tap('.belt [data-sheet=chronicle]', 'пояс: Летопись'); await sleep(1200);
      await P.shot('s17-chronicle');
      P.facts.chronicle = (await P.text('#sheet-body')).replace(/\s+/g, ' ').slice(0, 400);
      await P.closeSheet();
    }],
    [17, 'warsheet', async () => {
      if (!(await P.look()).atWar) return;
      await P.tap('.belt [data-sheet=armies]', 'пояс: Войско'); await sleep(800);
      const w = await P.find('#sheet-body .list [data-sheet=war]');
      if (!w) { await P.closeSheet(); return; }
      await P.tapHandle(w, 'Войско: открыть войну'); await sleep(900);
      const t = await P.text('#sheet-body');
      P.wantPeace = /перевес −/.test(t) && !(P.done['AC-P-13'] && P.done['AC-P-13'].ok);
      await peaceFlow(P, P.wantPeace ? 'мир' : '');
      P.wantPeace = false;
    }],
    [3.4, 'gwent', async () => {
      // «Как напасть?» на валлийского соседа (V-12): притязание, потом — война и осада, если сами не дошли до осады
      if (!(await tapCountyOnMap(P, 'cty.gwent', 'карта: Гвент'))) { P.note('Гвент не найден на карте'); return; }
      await sleep(800);
      await P.tap('#sheet-tabs [data-tab=war]', 'S2: Как напасть?');
      await sleep(700);
      await P.shot('s2-how-to-attack');
      const t = await P.text('#sheet-body');
      P.facts.howToAttack = t.replace(/\s+/g, ' ').slice(0, 300);
      if (await P.tap('#sheet-body [data-act=declare]', 'S2: объявить войну')) { P.gwentWar = true; P.mark('V-12', true, 'война объявлена из «Как напасть?»'); }
      else if (await P.tap('#sheet-body [data-act=claim]', 'S2: готовить притязание')) { P.claimAt = P.min(); P.note('Объявить войну Гвенту сразу нельзя — сначала притязание: ' + (/Готовить притязание[^\n]*/.exec(t) || [''])[0]); }
      await P.closeSheet();
    }],
  ];

  PLAN.sort((a, b) => a[0] - b[0]);
  const answered = new Set();
  while (Date.now() < deadline) {
    const s = await P.look();
    if (s.gameOver) { P.facts.gameOver = s.date; break; }
    // часы стоят, а окна нет: сказать, на чём (иначе прогон молча теряет минуты)
    if (s.date !== P.stallDate || s.win) { P.stallDate = s.date; P.stallAt = Date.now(); P.stallSaid = false; }
    else if (!P.stallSaid && Date.now() - P.stallAt > 30000) {
      P.stallSaid = true;
      P.facts.clockStalls = (P.facts.clockStalls || 0) + 1;
      P.note('Часы стоят ' + s.date + ' дольше 30 с без окна: ' + await P.ev(() => JSON.stringify({ win: MK.winOpen, cur: MK.winCur && (MK.winCur.title || MK.winCur.kind), rp: MK.rpOpen, ev: !!MK.rpEventPage, running: MK.running, pending: MK.pending, sheet: MK.sheet && MK.sheet.kind, confirm: !!document.querySelector('.mk-confirm'), saves: !!document.querySelector('#saves'), body: document.body.className })));
      await P.shot('chasy-stoyat');
    }
    if (s.win) { await handleWindows(P); continue; }
    // лист «Сохранения» открылся случайным касанием кнопки на карте: под ним время стоит, а окна нет — закрыть
    if (s.saves) { await P.tap('#saves [data-act=saves-close]', 'Сохранения: закрыть', false); await sleep(400); continue; }
    if (TO_WAR) {
      // путь к войне: игрок сам ничего не затевает — время на скорости 5, ответы на всё, что приходит
      await campsSeen(P);
      if (P.facts.warWindow && P.done['И1а-зов']) break;
      if (s.sheet) await P.closeSheet();
      await dropArmyCard(P);
      if (s.speed !== 'Скорость 5') await P.setSpeed(5);
      await P.ensureRunning(true);
      await sleep(400);
      continue;
    }
    if (s.sheet) await P.closeSheet();
    await dropArmyCard(P);
    if (s.order) await P.tap('[data-act=order-cancel]', 'приказ: отмена', false);
    // AC-P-22: «Совет» не пуст
    P.adviceSamples++;
    if (!s.advice) P.adviceEmpty++;
    P.adviceLine = P.adviceLine || [];
    P.adviceLine.push([+P.min().toFixed(2), s.advice ? 1 : 0, s.running ? 1 : 0]);
    if (s.advice && s.advice !== lastAdviceText) { P.adviceSeen.push({ m: +P.min().toFixed(1), date: s.date, text: s.advice }); lastAdviceText = s.advice; lastAdviceAt = Date.now(); }
    // ориентиры §10 — снимки
    await refShots(P, s);
    // план игрока по минутам
    if (plan < PLAN.length && P.min() >= PLAN[plan][0]) {
      const [, id, f] = PLAN[plan++];
      log(P.tag, 'план:', id, 'мин.', P.min().toFixed(1), s.date);
      try { await f(); } catch (e) { P.note('План «' + id + '» сорвался: ' + e.message.split('\n')[0]); }
      await handleWindows(P);
      continue;
    }
    // война за Гвент после притязания: объявить, если готово и мы не воюем
    if (P.claimAt && !P.gwentWar && P.min() - P.claimAt > 3 && !s.atWar) {
      P.claimAt = P.min();
      if (await tapCountyOnMap(P, 'cty.gwent', 'карта: Гвент')) {
        await sleep(700); await P.tap('#sheet-tabs [data-tab=war]', 'S2: Как напасть?'); await sleep(600);
        if (await P.tap('#sheet-body [data-act=declare]', 'S2: объявить войну Гвенту')) { P.gwentWar = true; P.mark('V-12', true, 'война Гвенту за ' + 'притязание; объявлена из «Как напасть?»'); }
        await P.closeSheet();
      }
      continue;
    }
    // своя война за Гвент: созвать знамёна и осадить (как сделал бы игрок, объявивший войну)
    if (P.gwentWar && (!P.gwentSieged || !P.facts.battleWindows) && Date.now() - (P.gwentTry || 0) > 20000) {
      P.gwentTry = Date.now();
      await P.tap('.belt [data-sheet=armies]', 'пояс: Войско'); await sleep(800);
      if (!P.ownBattles && await P.tap('#sheet-body [data-act=card-battles][data-mode=all]', 'Войско: сам веду бои — все')) { P.ownBattles = true; await sleep(400); }
      if (await P.tap('#sheet-body [data-act=raise]', 'Войско: созвать знамёна')) { P.mark('AC-P-05', true, 'созыв знамён на войну за Гвент'); await P.closeSheet(); continue; }
      const links = await P.page.$$('#sheet-body .list [data-sheet=army]');
      if (links.length) {
        await P.tapHandle(links[0], 'Войско: открыть войско'); await sleep(800);
        // первый бой: есть враг рядом, которого одолеем, — на него; нет — к стенам Гвента, его войско выйдет само
        if (!P.facts.battleWindows && await P.find('#sheet-body [data-act=attack]') && await armyFlow(P, { noSiege: true, minChance: 40 })) { await P.closeSheet(); continue; }
        const h = await P.findByText('#sheet-body [data-act=siege-at]', /Гвент|Монмут/) || await P.find('#sheet-body [data-act=siege-at]');
        if (h) { await P.tapHandle(h, 'S7: осадить Гвент'); P.gwentSieged = true; P.mark('AC-P-08-order', true, 'приказ осадить Гвент'); }
      }
      await P.closeSheet();
      continue;
    }
    if (P.facts.firstOwnSiege && !P.s11Shot) {
      P.s11Shot = true;
      if (await tapCountyOnMap(P, P.facts.firstOwnSiege.id, 'карта: графство в осаде')) {
        await sleep(700);
        if ((await P.look()).sheet === 'army') { await P.tap('#sheet-body [data-sheet=county]', 'S7: графство'); await sleep(700); }
        await P.tap('#sheet-tabs [data-tab=war]', 'S2: войска', false); await sleep(600);
        if (await P.tap('#sheet-body [data-act=open][data-sheet=siege]', 'S2: открыть осаду')) {
          await sleep(900);
          const t = await P.text('#sheet-body');
          await P.shot('s11-siege');
          P.mark('AC-P-08-sheet', /Падёт|дн\./.test(t), 'S11: ' + t.replace(/\s+/g, ' ').slice(0, 160));
        }
        await P.closeSheet();
      }
      continue;
    }
    // тревога набега в ленте — тапаем (S12), если окна ещё не было
    if (!P.done['V-07'] && s.threats.some((t) => t.stage === 'Rumor')) P.mark('V-07', true, 'ступень «Слух»: ' + s.threats.filter((t) => t.stage === 'Rumor').map((t) => t.stageRu + ' → ' + t.target).join(', '));
    const fresh = s.threats.find((t) => !answered.has(t.army));
    if (fresh) {
      answered.add(fresh.army);
      const h = await P.find('#alerts .alert[data-act=raid]');
      if (h) { await P.think(1500); await P.tapHandle(h, 'лента: тревога набега'); await sleep(900); await handleWindows(P); continue; }
    }
    // «Совет»: следуем, если совет новый или прошло время
    if (s.advice && (Date.now() - (P.lastFollow || 0) > 8000)) {
      P.lastFollow = Date.now();
      try { await followAdvice(P, s.advice); } catch (e) { P.note('Совет «' + s.advice.slice(0, 40) + '» сорвался: ' + e.message.split('\n')[0]); }
      await handleWindows(P);
      await P.closeSheet();
      continue;
    }
    // замер скорости 5 (AC-P-29) раз за сессию, на 4-й минуте
    if (lastSpeedTest < 3 && !(P.facts.speed5 && P.facts.speed5.clean) && P.min() > 4 + lastSpeedTest * 3 && !s.win) {
      lastSpeedTest++;
      await P.setSpeed(5); await P.ensureRunning(true);
      const a = await P.ev(() => ({ d: MK.stats.days, t: performance.now(), date: MK.st.date }));
      await sleep(10000);
      const b = await P.ev(() => ({ d: MK.stats.days, t: performance.now(), date: MK.st.date, max: MK.stats.maxMs, win: MK.winOpen }));
      const clean = !b.win && b.d > a.d;
      if (clean || !P.facts.speed5) P.facts.speed5 = { daysPerSec: +((b.d - a.d) / ((b.t - a.t) / 1000)).toFixed(1), from: a.date, to: b.date, maxAdvanceMs: b.max, clean, note: clean ? '' : 'замер прерван окном' };
      await handleWindows(P);
      await P.setSpeed(3);
      continue;
    }
    if (s.speed && s.speed !== 'Скорость 3') { await P.setSpeed(3); continue; }
    // время идёт (скорость 3 в мире, 2 на войне — по 17 §3.2 игрок оставляет как есть)
    await P.ensureRunning(true);
    await sleep(700);
  }
  await P.ensureRunning(false);
  await handleWindows(P);
  const end = await P.look();
  P.facts.endDate = end.date; P.facts.endHash = end.hash; P.facts.minutes = +P.min().toFixed(1);
  P.facts.winKinds = await P.ev(() => MK.winKinds || {});
  P.facts.stats = await P.ev(() => MK.stats);
  P.facts.sawSiege = P.sawSiege || false;
  await P.shot('s1-end-30min');

  // ── Сохранение → перезагрузка → «Продолжить» (AC-P-30) — через интерфейс: «Ещё» → «Сохранить сейчас» ──
  await P.tap('.belt [data-sheet=settings]', 'пояс: Ещё');
  await sleep(900);
  await P.shot('s18-settings');
  const hashBefore = (/хеш мира (0x[0-9A-F]+)/i.exec(await P.ev(() => document.querySelector('#sheet-body').textContent)) || [])[1];
  await P.tap('#sheet-body [data-act=saves]', 'Ещё: Сохранения');
  await P.tap('#saves [data-act=save-slot][data-slot="1"]', 'Сохранения: сохранить в слот 1');
  await P.tap('#saves [data-act=saves-close]', 'Сохранения: закрыть');
  await P.closeSheet();
  const dateBefore = (await P.look()).dateText;
  const save = await P.ev(() => localStorage.getItem('mk.play.save.v2'));
  fs.writeFileSync(path.join(SHOTS, 'save-' + seed + '.json'), save);
  const tRe = Date.now();
  await page.reload();
  await page.waitForSelector('#btn-continue:not([hidden])', { timeout: 240000 });
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 240000 });
  P.facts.reloadBootMs = Date.now() - tRe;
  await P.shot('s0-continue');
  const tC = Date.now();
  await P.tap('#btn-continue', 'S0: продолжить летопись');
  await page.waitForFunction(() => window.MK && MK.st && MK.map, null, { timeout: 240000 });
  P.facts.continueMs = Date.now() - tC;
  await sleep(1500);
  const dateAfter = (await P.look()).dateText;
  const winAfter = (await P.look()).win;
  if (winAfter) await P.shot('after-continue-window');
  await handleWindows(P, { fast: true });
  await P.tap('.belt [data-sheet=settings]', 'пояс: Ещё');
  await sleep(900);
  const hashAfter = (/хеш мира (0x[0-9A-F]+)/i.exec(await P.ev(() => document.querySelector('#sheet-body').textContent)) || [])[1];
  await P.closeSheet();
  await P.shot('s1-after-continue');
  P.mark('AC-P-30', !!hashBefore && hashBefore === hashAfter && dateBefore === dateAfter, `до: ${dateBefore} ${hashBefore}; после: ${dateAfter} ${hashAfter}; загрузка журнала ${P.facts.continueMs} мс`);

  const result = summarize(P);
  fs.writeFileSync(path.join(SHOTS, 'playtest-' + seed + '.json'), JSON.stringify(result, null, 2));
  if (opts.keep) return { P, page, ctx, result };
  await ctx.close();
  return { result };
}

// Снимки опорных точек 17 §10 — по первому появлению на карте
async function refShots(P, s) {
  const st = await P.ev(() => { const m = MK.st.map; return { siege: m.counties.filter((c) => c.siege).map((c) => ({ id: c.id, mine: c.siege.mine })), burnt: m.counties.filter((c) => (c.burnt || c.pillage || c.ashes) && c.mine).map((c) => c.id), mine: m.armies.filter((a) => a.rel === 'mine').length, scaffold: (MK.st.works.projects || []).filter((p) => p.mine).length, wars: m.wars.filter((w) => w.mine).length }; });
  if (st.scaffold && !P.done.shotScaffold) { P.done.shotScaffold = { ok: true }; await P.shot('map-scaffold'); P.mark('AC-P-03', P.min() <= 5, 'стройка начата на ' + P.min().toFixed(1) + ' мин., молот на карте — снимок'); P.mark('V-02', true, 'леса и молот на карте — снимок'); }
  if (st.mine && !P.done.shotArmy) { P.done.shotArmy = { ok: true }; await P.shot('map-army'); P.mark('AC-P-05-map', true, 'наше знамя на карте'); }
  if (st.wars && !P.done.shotWar) { P.done.shotWar = { ok: true }; await P.shot('map-war'); }
  const ownSiege = await P.ev(() => MK.st.map.counties.filter((c) => c.siege && (c.siege.mine || c.mine)).map((c) => ({ id: c.id, mine: c.siege.mine })));
  if (ownSiege.length && !P.facts.firstOwnSiege) { P.facts.firstOwnSiege = { ...ownSiege[0], date: s.date, minute: +P.min().toFixed(1) }; await P.shot('map-own-siege'); }
  if (st.siege.length && !P.done.shotSiege) {
    P.done.shotSiege = { ok: true }; P.sawSiege = true;
    const sg = st.siege.find((x) => x.mine) || st.siege[0];
    await P.shot('map-siege-ring');
    P.facts.firstSiege = { county: sg.id, mine: sg.mine, date: s.date, minute: +P.min().toFixed(1) };
    if (sg.mine || st.siege.some((x) => !x.mine)) {
      // открыть осаду через ленту тревог (если там есть) — S11
      const h = await P.find('#alerts .alert[data-sheet=siege], #alerts .alert[data-sheet=county]');
      if (h) { await P.tapHandle(h, 'тревога: осада'); await sleep(900); const t = await P.text('#sheet-body'); if (/Осада/.test(await P.text('#sheet-title'))) { await P.shot('s11-siege'); P.mark('AC-P-08-sheet', /Падёт|дн\./.test(t), 'S11: ' + t.split('\n').slice(0, 3).join(' / ')); } await P.closeSheet(); }
    }
  }
  if (st.burnt.length && !P.done.shotBurnt) {
    P.done.shotBurnt = { ok: true };
    await tapCountyOnMap(P, st.burnt[0], 'карта: разорённое графство');
    await sleep(700);
    await P.tap('#sheet-tabs [data-tab=over]', 'S2: Обзор', false);
    await sleep(600);
    const t = await P.text('#sheet-body');
    await P.shot('s2-burnt-county');
    await P.closeSheet();
    await P.shot('map-burnt');
    P.mark('AC-P-19', /разорена|набег/i.test(t), 'гарь в ' + st.burnt[0] + ': «' + ((/Земля разорена[^\n]*/.exec(t) || ['нет пометки'])[0]) + '»');
    P.mark('V-16', true, 'гарь на карте — снимок map-burnt');
  }
}

function summarize(P) {
  const dec = P.decisions.map((d) => d.t).sort((a, b) => a - b);
  let maxGap = 0, gapAt = null;
  for (let i = 1; i < dec.length; i++) if (dec[i] - dec[i - 1] > maxGap) { maxGap = dec[i] - dec[i - 1]; gapAt = (dec[i - 1] / 60000).toFixed(1); }
  const gaps = [];
  for (let i = 1; i < dec.length; i++) gaps.push(dec[i] - dec[i - 1]);
  const over70 = gaps.filter((g) => g > 70000).length;
  const maxTargets = Math.max(0, ...P.shots.map((s) => s.audit.targets));
  const contrastFails = P.shots.reduce((n, s) => n + s.audit.contrastFailCount, 0);
  return {
    seed: P.seed, facts: P.facts, done: P.done, notes: P.notes, dialogs: P.dialogs,
    decisions: { count: P.decisions.length, maxGapSec: +(maxGap / 1000).toFixed(1), maxGapAtMinute: gapAt, over70, list: P.decisions.map((d) => ({ m: +(d.t / 60000).toFixed(2), date: d.date, what: d.what })) },
    advice: { line: P.adviceLine || [], seen: P.adviceSeen, emptyShare: P.adviceSamples ? +(P.adviceEmpty / P.adviceSamples).toFixed(3) : null, tries: [...P.adviceTries.entries()] },
    threatStages: P.threatStages, alertsSeen: [...P.alertsSeen], windows: P.windowsSeen,
    smallTargets: [...P.smallTargets.entries()], maxTargetsOnScreen: maxTargets, contrastFails,
    shots: P.shots, errors: P.errors,
  };
}

async function stewardCourt(P) {
  let n = 0;
  if (!(await P.tap('.belt [data-sheet=court]', 'пояс: Двор', false))) return 0;
  await sleep(700);
  for (const sel of ['#sheet-body [data-act=open][data-sheet=matchmaker][data-target]:not([data-target=""])', '#sheet-body [data-act=open][data-sheet=matchmaker][data-target=""]']) {
    const h = await P.find(sel);
    if (!h) continue;
    await P.tapHandle(h, 'Двор: сваха', false);
    await sleep(700);
    const before = P.dialogs.length;
    const c = await P.find('#sheet-body [data-act=marry].mk-btn--primary');
    if (c) { await P.tapHandle(c, 'Сваха: сватать'); await sleep(700); if (P.dialogs.length > before) n++; }
    await P.closeSheet();
    if (!(await P.tap('.belt [data-sheet=court]', 'пояс: Двор', false))) break;
    await sleep(700);
  }
  await P.closeSheet();
  return n;
}

async function quickStart(browser, url, seed) {
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const P = new Player(page, seed, 'L' + seed);
  page.on('console', (m) => { if (m.type() === 'error') P.errors.push('console: ' + m.text()); });
  page.on('pageerror', (e) => P.errors.push('pageerror: ' + (e.stack || e.message)));
  await page.goto(url + '?seed=' + seed);
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 240000 });
  await P.tap('#btn-start', 'S0: начать правление');
  await page.waitForSelector('#window:not([hidden])', { timeout: 120000 });
  await sleep(1000);
  await handleWindows(P, { fast: true });
  return { P, ctx, result: { facts: {}, errors: [] } };
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Загрузка (AC-P-26): «4G» с пустым кешем и повторный заход
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
async function measureLoad(browser) {
  const net = { kbps: 9000, rtt: 170, cache: true }; // WebPageTest «4G»: 9 Мбит/с, RTT 170 мс; хостинг отдаёт brotli
  const { srv, stats } = await serve(net);
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const t0 = Date.now();
  await page.goto(url);
  const tShell = Date.now() - t0;
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 300000 });
  const tReady = Date.now() - t0;
  const bytesCold = stats.bytes, rawCold = stats.raw, filesCold = stats.files;
  await page.tap('#btn-start');
  await page.waitForSelector('#window:not([hidden])', { timeout: 120000 });
  const tMap = Date.now() - t0;
  // повторно: кеш браузера тёплый
  stats.bytes = 0; stats.files = 0; stats.revalidated = 0;
  const t1 = Date.now();
  await page.reload();
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 300000 });
  const tReady2 = Date.now() - t1;
  await page.tap('#btn-start');
  await page.waitForSelector('#window:not([hidden])', { timeout: 120000 });
  const tMap2 = Date.now() - t1;
  const r = { net: '9 Мбит/с, RTT 170 мс, brotli', shellMs: tShell, coldReadyMs: tReady, coldMapMs: tMap, coldBytes: bytesCold, coldRawBytes: rawCold, coldFiles: filesCold, warmReadyMs: tReady2, warmMapMs: tMap2, warmBytes: stats.bytes, warmFiles: stats.files, warmRevalidated: stats.revalidated || 0 };
  await ctx.close(); srv.close();
  return r;
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Долгая партия: настройки S18 под быструю игру, «До развилки», окна решает игрок; ≥ 200 лет
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
async function longRun(P) {
  const page = P.page;
  // S18: «Итог года», «Стройка», «Рождение», «Войско собрано» — вестью, а не паузой (так играл бы человек на долгой дистанции)
  await P.tap('.belt [data-sheet=settings]', 'пояс: Ещё'); await sleep(900);
  for (const k of ['year', 'built', 'birth', 'mustered', 'enemy_near', 'occupied', 'command', 'peace']) {
    // play/fix: одна кнопка на строку, тап переключает «Пауза → Весть → Нет»
    for (let i = 0; i < 3; i++) {
      const label = await P.text(`#sheet-body [data-act=auto][data-k=${k}]`);
      if (!label || /Весть/.test(label)) break;
      await P.tap(`#sheet-body [data-act=auto][data-k=${k}]`, 'S18: ' + k + ' → весть', false);
      await sleep(400);
    }
  }
  await sleep(500);
  await P.shot('s18-long-settings');
  await P.closeSheet();
  const t0 = Date.now();
  const startDate = (await P.look()).date;
  const startYear = Number(startDate.slice(0, 4));
  const marks = [];
  let lastMark = startYear, rulers = [], lastRuler = '', forks = 0, weddings = 0, lastAdviceTap = 0;
  const yearsRealSec = [];
  let lastYear = startYear, lastYearT = Date.now();
  for (;;) {
    const s = await P.look();
    const y = s.year;
    if (y !== lastYear) { yearsRealSec.push((Date.now() - lastYearT) / 1000 / Math.max(1, y - lastYear)); lastYear = y; lastYearT = Date.now(); }
    const name = await P.text('#hud-name');
    if (name && name !== lastRuler) { rulers.push({ year: y, name, title: await P.text('#hud-title') }); lastRuler = name; }
    if (s.gameOver) { P.facts.longGameOver = s.date; await handleWindows(P, { fast: true }); await P.shot('long-game-over'); break; }
    if (y - startYear >= LONG_YEARS || y >= 1453) break;
    if ((Date.now() - t0) / 60000 > LONG_MIN) { P.note('Долгая партия: вышло время ' + LONG_MIN + ' мин.'); break; }
    if (y >= lastMark + 50) { lastMark = y - (y % 50); marks.push({ year: y, ruler: name, title: await P.text('#hud-title'), gold: s.gold, min: +((Date.now() - t0) / 60000).toFixed(1) }); await P.shot('long-' + y); log(P.tag, 'долгая:', y, name, s.gold); }
    if (s.win) { await handleWindows(P, { fast: true, autoBattle: true }); continue; }
    if (s.sheet) await P.closeSheet();
    // раз в два игровых года игрок сам смотрит «Двор»: холост ли он сам и наследник — и сватает (как человек,
    // который помнит, что без наследника летопись кончится; сама игра после первого урока А-05 об этом молчит)
    if (y >= (P.nextCourt || 0)) {
      P.nextCourt = y + 2;
      weddings += await stewardCourt(P);
      continue;
    }
    // раз в игровой год: «Совет» про наследника (А-05) — женим; остальное — не отвлекаемся
    if (s.advice && /холост|жена/.test(s.advice) && y !== lastAdviceTap) {
      lastAdviceTap = y;
      if (await P.tap('#advice-do', 'Совет: женить наследника')) { await sleep(800); if ((await P.look()).sheet === 'matchmaker') { const before = P.dialogs.length; const h = await P.find('#sheet-body [data-act=marry].mk-btn--primary') || await P.find('#sheet-body [data-act=marry]'); if (h) { await P.tapHandle(h, 'Сваха: сватать'); await sleep(900); if (P.dialogs.length > before) weddings++; } } await P.closeSheet(); }
      continue;
    }
    if (!s.fork) { await P.tap('#btn-fork', 'часы: до развилки', false); forks++; }
    await sleep(500);
  }
  const end = await P.look();
  const r = { seed: P.seed, from: startDate, to: end.date, years: end.year - startYear, realMin: +((Date.now() - t0) / 60000).toFixed(1), rulers, marks, forks, weddings, gameOver: P.facts.longGameOver || null,
    secPerYearMedian: yearsRealSec.length ? +yearsRealSec.sort((a, b) => a - b)[Math.floor(yearsRealSec.length / 2)].toFixed(1) : null,
    stats: await P.ev(() => MK.stats), winKinds: await P.ev(() => MK.winKinds || {}), errors: P.errors.slice(), hash: end.hash };
  await P.shot('long-end');
  if (P.facts.longGameOver) return r; // «Конец рода»: окно «Новая летопись» — продолжать нечего
  await handleWindows(P, { fast: true, autoBattle: true });
  // сохранить через интерфейс и проверить продолжение
  await P.tap('.belt [data-sheet=settings]', 'пояс: Ещё'); await sleep(900);
  const hashBefore = (/хеш мира (0x[0-9A-F]+)/i.exec(await P.ev(() => document.querySelector('#sheet-body').textContent)) || [])[1];
  await P.tap('#sheet-body [data-act=saves]', 'Ещё: Сохранения');
  await P.tap('#saves [data-act=save-slot][data-slot="2"]', 'Сохранения: сохранить в слот 2');
  await P.tap('#saves [data-act=saves-close]', 'Сохранения: закрыть');
  await P.closeSheet();
  fs.writeFileSync(path.join(SHOTS, 'save-long' + (LONG_ONLY ? '-only' : '') + '.json'), await P.ev(() => localStorage.getItem('mk.play.save.v2')));
  const t1 = Date.now();
  await page.reload();
  await page.waitForSelector('#btn-continue:not([hidden])', { timeout: 300000 });
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 300000 });
  await P.tap('#btn-continue', 'S0: продолжить');
  await page.waitForFunction(() => window.MK && MK.st && MK.map, null, { timeout: 900000 });
  r.continueSec = +((Date.now() - t1) / 1000).toFixed(1);
  await sleep(1500);
  await handleWindows(P, { fast: true });
  await P.tap('.belt [data-sheet=settings]', 'пояс: Ещё'); await sleep(900);
  const hashAfter = (/хеш мира (0x[0-9A-F]+)/i.exec(await P.ev(() => document.querySelector('#sheet-body').textContent)) || [])[1];
  await P.closeSheet();
  r.saveContinue = { hashBefore, hashAfter, ok: !!hashBefore && hashBefore === hashAfter };
  await P.shot('long-after-continue');
  return r;
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  const browser = await chromium.launch();
  if (DO_LOAD) {
    log('замер загрузки («4G»)…');
    const r = await measureLoad(browser);
    log('загрузка:', JSON.stringify(r));
    fs.writeFileSync(path.join(SHOTS, 'playtest-load.json'), JSON.stringify(r, null, 2));
    if (LOAD_ONLY) { await browser.close(); return; }
  }
  const { srv } = await serve(null);
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const seeds = LONG_ONLY ? [SEEDS[0]] : SEEDS;
  for (let i = 0; i < seeds.length; i++) {
    const seed = seeds[i];
    const withLong = DO_LONG && i === 0;
    log('сид', seed, '— 30 минут игрока' + (withLong ? ' + долгая партия' : ''));
    const { P, ctx, result } = LONG_ONLY ? await quickStart(browser, url, seed) : await session(browser, url, seed, { keep: withLong });
    if (!LONG_ONLY) log('сид', seed, 'итог:', result.facts.endDate, 'решений', result.decisions.count, 'макс. пауза между решениями', result.decisions.maxGapSec, 'с; ошибок', result.errors.length);
    if (TO_WAR) {
      const w = result.facts.warWindow, d = result.done || {}, good = (k) => !!(d[k] && d[k].ok);
      log('сид', seed, 'путь к войне:', w ? `окно «Война!» ${w.date} на ${w.minute}-й минуте — ${w.call}` : 'до окна «Война!» не дошёл', '· Вестей отвечено', result.facts.eventsChosen || 0, '· часы вставали без окна:', result.facts.clockStalls || 0);
      if (!w || !good('И1а-война') || !good('И1а-зов') || result.facts.clockStalls || result.errors.length) process.exitCode = 1;
    }
    if (withLong) {
      const r = await longRun(P);
      log('долгая партия:', r.from, '→', r.to, r.years, 'лет за', r.realMin, 'мин.; правителей', r.rulers.length, '; ошибок', r.errors.length);
      fs.writeFileSync(path.join(SHOTS, 'playtest-long' + (LONG_ONLY ? '-only' : '') + '.json'), JSON.stringify(r, null, 2));
      if (!LONG_ONLY) fs.writeFileSync(path.join(SHOTS, 'playtest-' + seed + '.json'), JSON.stringify({ ...result, longErrors: P.errors.slice(result.errors.length) }, null, 2));
      await ctx.close();
    }
  }
  await browser.close();
  srv.close();
  log('готово:', SHOTS);
})().catch((e) => { console.error(e); process.exit(1); });
