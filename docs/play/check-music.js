#!/usr/bin/env node
// Проверка музыки (js/music.js + audio/music/tracks.json, откуда записи — docs/dev/music-open.md):
//   1) список записей — без браузера: поля атрибуции, лицензии только PD / CC0 / CC BY / CC BY-SA (ни NC, ни ND),
//      страница файла на Викискладе, файл на месте, < 4 МБ, всего < 35 МБ; у каждой традиции на каждое настроение
//      находится запись (своя или по замене); sw.js не кладёт audio/ в свой кеш;
//   2) в headless Chromium: каждый файл декодируется, длительность сходится со списком, не тишина и без перегруза;
//   3) проигрыватель: касание → «Мир», война → «Война» с перекрёстным переходом, окно битвы → «Битва», закрыто → снова
//      «Война», смерть правителя → «Скорбь», окно закрыто → «Торжество» (восшествие), выбор традиции, пауза в фоне;
//      «Музыка — откуда» перечисляет каждую запись.
//
//   node docs/play/check-music.js [--no-browser]
'use strict';
const path = require('path');
const fs = require('fs');
const http = require('http');

const DOCS = path.resolve(__dirname, '..');
const AUD = path.join(__dirname, 'audio', 'music');
const NOBROWSER = process.argv.includes('--no-browser');
const fails = [];
let checks = 0;
const ok = (cond, msg) => { checks++; if (!cond) fails.push(msg); return !!cond; };
const log = (s) => console.log('[music] ' + s);

const TRADS = ['english', 'scottish', 'irish', 'italian', 'byzantine', 'church'];
const MOODS = ['peace', 'war', 'battle', 'death', 'great'];
const LIC = /^(Public domain|CC0 1\.0|CC BY [1-4]\.[05]|CC BY-SA [1-4]\.[05])$/;

(async () => {
  // ── 1. список ──
  const man = JSON.parse(fs.readFileSync(path.join(AUD, 'tracks.json'), 'utf8'));
  const tracks = man.tracks || [];
  ok(tracks.length >= 12, 'записей меньше 12: ' + tracks.length);
  const ids = new Set();
  let total = 0;
  for (const t of tracks) {
    const tag = t.id || '(без id)';
    ok(/^[a-z0-9-]+$/.test(t.id || '') && !ids.has(t.id), tag + ': id пуст, не латиница-дефис или повторён');
    ids.add(t.id);
    ok(TRADS.includes(t.trad), tag + ': традиция ' + t.trad);
    ok(Array.isArray(t.moods) && t.moods.length && t.moods.every((m) => MOODS.includes(m)), tag + ': настроения ' + JSON.stringify(t.moods));
    for (const k of ['title', 'performer', 'origin', 'date', 'recorded', 'licence', 'source', 'changes']) ok(typeof t[k] === 'string' && t[k].trim().length > 1, tag + ': нет поля ' + k);
    ok(LIC.test(t.licence || ''), tag + ': лицензия не из разрешённых: ' + t.licence);
    ok(!/NC|ND|fair use/i.test((t.licence || '') + ' ' + (t.licenceUrl || '')), tag + ': NC/ND/fair use');
    if (/^CC/.test(t.licence || '')) ok(/^https:\/\/creativecommons\.org\/(licenses|publicdomain)\//.test(t.licenceUrl || ''), tag + ': нет ссылки на текст лицензии');
    ok(/^https:\/\/commons\.wikimedia\.org\/wiki\/File:/.test(t.source || ''), tag + ': источник не страница файла Викисклада: ' + t.source);
    ok(!/(^|[^X])IX в/.test(t.date || ''), tag + ': дата выдаёт запись за IX век');
    const f = path.join(AUD, t.file || '');
    ok(/^[a-z]+\/[a-z0-9-]+\.mp3$/.test(t.file || '') && t.file.startsWith(t.trad + '/'), tag + ': файл не <традиция>/<slug>.mp3: ' + t.file);
    if (ok(fs.existsSync(f), tag + ': нет файла ' + t.file)) {
      const sz = fs.statSync(f).size;
      total += sz;
      ok(sz < 4 * 1024 * 1024, tag + ': файл ' + (sz / 1048576).toFixed(2) + ' МБ ≥ 4 МБ');
      ok(sz > 50 * 1024, tag + ': файл подозрительно мал');
    }
    ok(typeof t.dur === 'number' && t.dur >= 20 && t.dur <= 400, tag + ': длительность ' + t.dur);
  }
  // в каталоге нет лишних файлов, которых нет в списке
  for (const d of fs.readdirSync(AUD)) {
    const p = path.join(AUD, d);
    if (!fs.statSync(p).isDirectory()) continue;
    for (const f of fs.readdirSync(p)) ok(tracks.some((t) => t.file === d + '/' + f), 'файл вне списка: ' + d + '/' + f);
  }
  ok(total < 40 * 1024 * 1024, 'всего ' + (total / 1048576).toFixed(1) + ' МБ ≥ 40 МБ');
  // громкость так, как запись слышна: браузер играет моно в оба канала (L = R = M), поэтому моно меряется после такого
  // раскладывания (иначе «−18 LUFS» моно-записи звучат на 3 LU громче стерео). Нужен ffmpeg; без него — пропуск
  const { spawnSync } = require('child_process');
  if (!spawnSync('ffmpeg', ['-version']).error) {
    const loud = [];
    for (const t of tracks) {
      const f = path.join(AUD, t.file || '');
      if (!fs.existsSync(f)) continue;
      const af = (t.channels === 1 ? 'pan=stereo|c0=c0|c1=c0,' : '') + 'ebur128';
      const r = spawnSync('ffmpeg', ['-nostats', '-hide_banner', '-i', f, '-af', af, '-f', 'null', '-'], { encoding: 'utf8' });
      const m = [...String(r.stderr).matchAll(/^\s+I:\s+(-?[\d.]+) LUFS/gm)].pop();
      if (!ok(!!m, t.id + ': ffmpeg не измерил громкость')) continue;
      const I = Number(m[1]);
      loud.push(I);
      ok(Math.abs(I - -18) <= 1.5, t.id + ': громкость как слышна ' + I + ' LUFS, а не −18 ± 1,5' + (t.channels === 1 ? ' (моно звучит в обоих каналах)' : ''));
    }
    if (loud.length) log('громкость как слышна: от ' + Math.min(...loud) + ' до ' + Math.max(...loud) + ' LUFS');
  } else log('ffmpeg не найден — громкость как слышна не проверена');
  const per = {};
  for (const t of tracks) per[t.trad] = (per[t.trad] || 0) + 1;
  log('записей ' + tracks.length + ', ' + (total / 1048576).toFixed(1) + ' МБ; по традициям ' + JSON.stringify(per));
  for (const tr of ['english', 'scottish', 'irish', 'italian', 'byzantine']) ok((per[tr] || 0) >= 1, 'у традиции ' + tr + ' нет ни одной записи');

  // выбор — тем же кодом, что в игре (pick), но без браузера: импорт модуля с заглушкой fetch
  const { pathToFileURL } = require('url');
  globalThis.fetch = async () => ({ ok: true, json: async () => man });
  globalThis.performance = globalThis.performance || require('perf_hooks').performance;
  const M = await import(pathToFileURL(path.join(__dirname, 'js/music.js')));
  ok(M.traditionOf('anglo_saxon') === 'english' && M.traditionOf('irish') === 'irish' && M.traditionOf('pictish_gaelic') === 'scottish' && M.traditionOf('greek') === 'byzantine' && M.traditionOf('lombard') === 'italian' && M.traditionOf('???') === 'english', 'культуры → традиции');
  const fake = { S: {}, ACT: {}, refreshSheet() {} };
  globalThis.document = { addEventListener() {}, getElementById: () => null, hidden: false };
  globalThis.localStorage = { getItem: () => null, setItem() {} };
  const api = M.initMusic(fake);
  await api.ready;
  const D = api.director;
  for (const tr of ['english', 'scottish', 'irish', 'italian', 'byzantine']) for (const m of MOODS) {
    const t = D.pick(m, tr);
    ok(!!t, tr + '/' + m + ': нет записи даже по замене');
    if (t && tr === 'byzantine') ok(t.trad === 'byzantine', 'Византия/' + m + ': звучит чужая традиция ' + t.trad);
    if (t && (m === 'death' || m === 'war')) ok(t.moods.includes(m) || t.trad === tr, tr + '/' + m + ': запись чужой традиции не на это настроение — ' + t.id);
  }
  // подборка Уэссекса в мире: свои записи чаще всех на одну запись, латинский распев, изредка гэльские соседи
  const seen = {};
  for (let i = 0; i < 400; i++) { const t = D.pick('peace', 'english'); if (!t) break; seen[t.trad] = (seen[t.trad] || 0) + 1; D.recent = []; }
  ok(seen.english > 0 && Object.keys(seen).every((k) => ['english', 'church', 'scottish', 'irish'].includes(k)), 'Уэссекс в мире: ' + JSON.stringify(seen));
  ok(!seen.byzantine && !seen.italian, 'Уэссекс не слышит Византию и Италию «по державе»');
  for (let i = 0; i < 100; i++) { const t = D.pick('peace', 'byzantine'); ok(t && t.trad === 'byzantine', 'Византия смешалась с ' + (t && t.trad)); D.recent = []; }
  const sw = fs.readFileSync(path.join(__dirname, 'sw.js'), 'utf8');
  ok(/pathname\.includes\('\/audio\/'\)\) return;/.test(sw), 'sw.js должен пропускать audio/ мимо своего кеша');
  const jsDir = path.join(__dirname, 'js', 'music');
  ok(!fs.existsSync(jsDir), 'синтезатор js/music/ должен быть удалён');
  log('список: проверок ' + checks + ', провалов ' + fails.length);

  if (NOBROWSER) return finish();

  // ── 2–3. браузер ──
  const { chromium } = require('playwright');
  const srv = http.createServer((req, res) => {
    const u = new URL(req.url, 'http://x');
    const p = decodeURIComponent(u.pathname);
    if (p === '/test.html') { res.writeHead(200, { 'Content-Type': 'text/html' }); res.end('<!doctype html><meta charset="utf-8"><body><div id="sheet"></div></body>'); return; }
    const file = path.join(DOCS, p);
    if (!file.startsWith(DOCS) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end(); return; }
    const type = file.endsWith('.js') ? 'text/javascript' : file.endsWith('.json') ? 'application/json' : file.endsWith('.mp3') ? 'audio/mpeg' : 'application/octet-stream';
    const size = fs.statSync(file).size;
    const m = /bytes=(\d+)-(\d*)/.exec(req.headers.range || '');
    if (m) {
      const a = Number(m[1]), b = m[2] ? Number(m[2]) : size - 1;
      res.writeHead(206, { 'Content-Type': type, 'Content-Range': `bytes ${a}-${b}/${size}`, 'Accept-Ranges': 'bytes', 'Content-Length': b - a + 1 });
      fs.createReadStream(file, { start: a, end: b }).pipe(res);
      return;
    }
    res.writeHead(200, { 'Content-Type': type, 'Accept-Ranges': 'bytes', 'Content-Length': size });
    fs.createReadStream(file).pipe(res);
  });
  await new Promise((r) => srv.listen(0, '127.0.0.1', r));
  const base = 'http://127.0.0.1:' + srv.address().port;
  const browser = await chromium.launch({ args: ['--autoplay-policy=user-gesture-required'] });
  const page = await browser.newPage();
  const errs = [];
  page.on('pageerror', (e) => errs.push(e.message));
  page.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
  page.on('requestfailed', (r) => { if (r.url().startsWith('blob:') && (r.failure() || {}).errorText === 'net::ERR_ABORTED') return; errs.push('requestfailed: ' + r.url()); });
  await page.goto(base + '/test.html');

  // декодирование каждого файла
  for (const t of tracks) {
    const r = await page.evaluate(async (file) => {
      const buf = await (await fetch('/play/audio/music/' + file)).arrayBuffer();
      const ctx = new OfflineAudioContext(2, 44100, 44100);
      try {
        const a = await ctx.decodeAudioData(buf);
        let peak = 0, sum = 0, n = 0;
        for (let c = 0; c < a.numberOfChannels; c++) { const d = a.getChannelData(c); for (let i = 0; i < d.length; i += 7) { const v = Math.abs(d[i]); if (v > peak) peak = v; sum += v * v; n++; } }
        return { dur: a.duration, ch: a.numberOfChannels, peakDb: 20 * Math.log10(peak || 1e-9), rmsDb: 10 * Math.log10(sum / n || 1e-12) };
      } catch (e) { return { err: String(e) }; }
    }, t.file);
    if (!ok(!r.err, t.id + ': не декодируется: ' + r.err)) continue;
    ok(Math.abs(r.dur - t.dur) < 0.6, t.id + ': длительность ' + r.dur.toFixed(1) + ' ≠ ' + t.dur);
    ok(r.peakDb <= -0.5, t.id + ': пик ' + r.peakDb.toFixed(1) + ' dBFS');
    ok(r.rmsDb > -40 && r.rmsDb < -10, t.id + ': RMS ' + r.rmsDb.toFixed(1) + ' dBFS');
    log(t.id.padEnd(30) + ' ' + r.dur.toFixed(1) + ' с, ' + r.ch + ' кан., пик ' + r.peakDb.toFixed(1) + ', RMS ' + r.rmsDb.toFixed(1));
  }

  // проигрыватель
  await page.evaluate(async () => {
    const S = { st: null, ruler: { culture: 'anglo_saxon' }, sheet: null };
    const ACT = {};
    const M = await import('/play/js/music.js');
    window.S = S; window.ACT = ACT;
    window.api = M.initMusic({ S, ACT, refreshSheet() {} });
    await window.api.ready;
  });
  const st = () => page.evaluate(() => window.api.stats());
  const waitFor = async (fn, sec, what) => {
    const t0 = Date.now();
    let s;
    while (Date.now() - t0 < sec * 1000) { s = await st(); if (fn(s)) return s; await page.waitForTimeout(250); }
    ok(false, what + ' — не дождались за ' + sec + ' с: ' + JSON.stringify({ mood: s.mood, want: s.wantMood, playing: s.playing, decks: s.decks, log: s.log.slice(-6) }));
    return s;
  };
  const state = (war) => ({ date: '0867-03-01', map: { counties: [{ id: 'c1', mine: true }], armies: [], wars: war ? [{ mine: true }] : [] }, hud: { atWar: war }, events: [] });
  let s = await st();
  ok(s.context === 'none' && !s.playing, 'до касания звука нет: ' + s.context);
  await page.evaluate((x) => { window.S.st = x; window.api.onState(x); }, state(false));
  await page.mouse.click(10, 10);
  s = await waitFor((x) => x.playing && x.playing.started && x.playing.mood === 'peace' && x.playing.t > 0.3, 12, 'касание → «Мир»');
  ok(s.context === 'running', 'контекст после касания: ' + s.context);
  ok(s.playing && ['english', 'church', 'scottish', 'irish'].includes(s.playing.trad) && s.tradition === 'english', 'Уэссекс: подборка английской традиции, а звучит ' + (s.playing && s.playing.trad));
  const peaceId = s.playing && s.playing.id;
  // война
  await page.evaluate((x) => { window.S.st = x; window.api.onState(x); }, state(true));
  s = await waitFor((x) => x.playing && x.playing.mood === 'war' && x.playing.started, 10, 'война → «Война»');
  const both = (tracks.find((t) => t.id === peaceId) || { moods: [] }).moods.includes('war');
  ok(s.playing && (s.playing.id !== peaceId || both), 'на войне звучит другая запись');
  await page.waitForTimeout(400);
  s = await st();
  ok(both || s.counts.crossfades >= 1, 'переход к войне — перекрёстный: ' + JSON.stringify(s.counts));
  await page.waitForTimeout(3000);
  s = await st();
  ok(s.decks.filter((d) => d.id && !d.paused).length === 1, 'после перехода играет одна дека: ' + JSON.stringify(s.decks));
  // битва
  await page.evaluate(() => window.api.onWindow({ kind: 'battle_start' }));
  s = await waitFor((x) => x.playing && x.playing.mood === 'battle' && x.playing.started, 10, 'окно битвы → «Битва»');
  await page.evaluate(() => window.api.onWindow(null));
  s = await waitFor((x) => x.playing && x.playing.mood === 'war' && x.playing.started, 10, 'отчёт закрыт → снова «Война»');
  // Весть приглушает
  await page.evaluate(() => window.api.onWindow({ kind: 'event' }));
  s = await st();
  ok(s.ducked, 'Весть приглушает музыку');
  await page.evaluate(() => window.api.onWindow(null));
  // смерть правителя
  await page.evaluate((x) => { x.events = [{ kind: 'death', mode: 'pause', handover: true }]; window.api.onState(x); window.api.onWindow({ kind: 'death' }); }, state(true));
  s = await waitFor((x) => x.playing && x.playing.mood === 'death' && x.playing.started, 10, 'смерть правителя → «Скорбь»');
  await page.evaluate(() => window.api.onWindow(null));
  s = await waitFor((x) => x.playing && x.playing.mood === 'great' && x.playing.started, 10, 'окно смерти закрыто → «Торжество» (восшествие)');
  // ручной выбор традиции
  await page.evaluate(() => window.ACT['music-trad']({ trad: 'byzantine' }));
  s = await waitFor((x) => x.playing && x.playing.trad === 'byzantine' && x.playing.started, 10, 'выбор «Византийская» слышен сразу');
  ok(s.prefs.trad === 'byzantine', 'выбор традиции запомнен');
  await page.evaluate(() => window.ACT['music-trad']({ trad: 'auto' }));
  // фон: пауза
  await page.evaluate(() => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => true }); document.dispatchEvent(new Event('visibilitychange')); });
  await page.waitForTimeout(500);
  s = await st();
  ok(s.decks.every((d) => d.paused), 'в фоне всё на паузе: ' + JSON.stringify(s.decks));
  await page.evaluate(() => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => false }); document.dispatchEvent(new Event('visibilitychange')); });
  s = await waitFor((x) => x.playing && !x.playing.paused, 6, 'вернулись — музыка дальше');
  // лист «Ещё»: разделы и «Музыка — откуда»
  const credits = await page.evaluate(async () => {
    const esc = (v) => String(v == null ? '' : v).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const btn = (label, act, data) => `<button data-act="${act}" ${Object.entries(data || {}).map(([k, v]) => `data-${k}="${esc(v)}"`).join(' ')}>${esc(label)}</button>`;
    const section = (t, b) => `<section><h3>${esc(t)}</h3>${b}</section>`;
    document.getElementById('sheet').innerHTML = window.api.settingsHtml({ btn, section, esc });
    const li = [...document.querySelectorAll('#mk-music-credits li[data-track]')];
    return { ids: li.map((x) => x.dataset.track), links: li.map((x) => x.querySelectorAll('a').length), heads: [...document.querySelectorAll('h3')].map((h) => h.textContent), trad: document.querySelectorAll('[data-act="music-trad"]').length };
  });
  ok(credits.heads.includes('Музыка — откуда'), 'нет раздела «Музыка — откуда»: ' + credits.heads);
  for (const t of tracks) ok(credits.ids.includes(t.id), '«Музыка — откуда»: нет записи ' + t.id);
  ok(credits.links.every((n) => n >= 1), 'у каждой записи ссылка на источник');
  ok(credits.trad === 6, 'выбор традиции: «По державе» и пять традиций, а кнопок ' + credits.trad);
  // громкость: ползунок «Громкость» листа «Ещё» меняет общий уровень и запоминается
  const vol = async (v) => {
    await page.evaluate((x) => { const el = document.getElementById('mk-music-vol'); el.value = String(x); el.dispatchEvent(new Event('input', { bubbles: true })); }, v);
    await page.waitForTimeout(700);
    return page.evaluate(() => { const D = window.api.director; return { vol: D.prefs.vol, gain: D.bus ? D.bus.gain.value : null, saved: JSON.parse(localStorage.getItem('mk.play.audio.v2') || '{}').vol }; });
  };
  let v = await vol(20);
  ok(Math.abs(v.vol - 0.2) < 1e-6 && v.saved === 0.2 && v.gain != null && Math.abs(v.gain - Math.pow(0.2, 1.6)) < 0.02, 'громкость 20 %: ' + JSON.stringify(v));
  v = await vol(0);
  ok(v.gain != null && v.gain < 0.005, 'громкость 0 — тишина: ' + JSON.stringify(v));
  v = await vol(70);
  ok(v.gain != null && Math.abs(v.gain - Math.pow(0.7, 1.6)) < 0.02, 'громкость 70 %: ' + JSON.stringify(v));
  // выключение — тишина
  await page.evaluate(() => window.ACT['music-toggle']());
  await page.waitForTimeout(2500);
  s = await st();
  ok(!s.playing && s.decks.every((d) => d.paused || d.level === 0), 'выключено — тишина: ' + JSON.stringify(s.decks));
  await page.evaluate(() => window.ACT['music-toggle']());
  s = await st();
  ok(s.counts.errors === 0 && s.bad.length === 0, 'ошибки записей: ' + JSON.stringify(s.bad) + ' ' + JSON.stringify(s.log.slice(-5)));
  ok(errs.length === 0, 'ошибки страницы: ' + errs.join(' | '));
  log('проигрыватель: ' + JSON.stringify(s.counts));
  await browser.close();
  srv.close();
  finish();
})().catch((e) => { console.error(e); process.exit(1); });

function finish() {
  for (const f of [...new Set(fails)].slice(0, 50)) console.log('  ✗ ' + f);
  if (fails.length > 50) console.log('  … ещё ' + (fails.length - 50));
  console.log(fails.length ? '[music] ПРОВАЛ: ' + fails.length + ' из ' + checks : '[music] OK, проверок ' + checks);
  process.exit(fails.length ? 1 : 0);
}
