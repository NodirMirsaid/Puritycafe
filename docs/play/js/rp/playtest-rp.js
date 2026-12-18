#!/usr/bin/env node
// Ролевой плейтест (поток rp/playtest, 18 §13, §16): «скептичный новичок, который любит истории о людях».
// Телефон 390×844, касания. Игрок действует ТОЛЬКО через видимые элементы: тапает кнопки, вкладки, портреты, варианты
// Вестей, долго жмёт на вариант, листает. Хост (MK.host) скрипт не вызывает и слои кодом не закрывает. Состояние
// страницы (MK.st, виды rp.* через MK.rp.api.query) читается только как «глаза» и для замеров (AC-RP-03, -07, -09).
//
// Каждый сид играется своим характером игрока (персона): «благочестивый и осторожный», «дерзкий и мирской» и «идущий
// за нравом» (печать «в нраве», если есть). Персона выбирает варианты по видимым словам варианта, а не по данным.
//
//   NODE_PATH=$(npm root -g) node docs/play/js/rp/playtest-rp.js                 # три сида параллельно, 30 мин + смена роли
//   node docs/play/js/rp/playtest-rp.js --seeds 867 --personas pious --minutes 5 --succession-minutes 0
//
// Ключи: --seeds 867,868,869  --personas pious,bold,nature  --minutes 30 (живая игра)  --succession-minutes 25
//        (перемотка до смерти правителя на скорости 5, затем год за наследника; 0 — без неё)  --think 0.6 (доля
//        расчётного времени чтения, которое игрок «думает»)  --shots docs/dev/screens/playtest-rp  --serial
// Итог — playtest-rp-<seed>.json в каталоге снимков: Вести, выборы, люди, Летопись, замеры AC-RP.
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Корень сайта — docs/.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..', '..', '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const flag = (name) => process.argv.includes('--' + name);
const SHOTS = path.resolve(arg('shots', path.join(DOCS, 'dev', 'screens', 'playtest-rp')));
const SEEDS = arg('seeds', '867,868,869').split(',').map(Number);
const PERSONA_KEYS = arg('personas', 'pious,bold,nature').split(',');
const MINUTES = Number(arg('minutes', '30'));
const SUCC_MIN = Number(arg('succession-minutes', '25'));
const THINK = Number(arg('think', '0.6'));
const SERIAL = flag('serial');
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.jpg': 'image/jpeg', '.dat': 'application/octet-stream', '.txt': 'text/plain' };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const log = (...a) => console.log('[rp-playtest]', ...a);

// ── Персоны: что игрок любит и чего избегает (по словам на кнопке) ─────────────────────────────────────────────
const PIOUS_LIKE = /молит|молеб|месс|церк|епископ|аббат|монах|монаст|бог[ау]?\b|божь|господ|покая|исповед|милост|милосерд|прост|прощ|\bмир\b|миром|мира\b|перемири|переговор|выжд|подожд|ждать|осторож|сдерж|клятв|обет|совет|\bдар\b|одар|пожертв|свят|храм|пост\b|смирен|уступ|откуп|укры|за стен|бург|не спеш|витан|прими|принять|утеш|навест|заботл|честн/i;
const PIOUS_HATE = /напас|напад|удар|казн|жесток|\bбой\b|в бой|битв|набег|отомст|мест[ьи]|мстить|силой|граб|захват|насмеш|высме|гнев|пир\b|пира\b|охот|угроз|запуга|ослеп|убит|устран|прогнать|выгнать|отказать|наказ|плен|выкуп.*не|бросить|в цепи/i;
const PERSONAS = {
  pious: { key: 'pious', ru: 'благочестивый и осторожный', speed: 3, like: PIOUS_LIKE, hate: PIOUS_HATE, seal: 0,
    vow: /церк|вер[аы]|бог|свят|мир|благочест|храм|молит|книг|закон/i, act: /дар|похвал|утеш|молит|пир|навест|совет|сблиз/i, actHate: /насмеш|угроз|запуга|склонить|тайн|устран/i },
  bold: { key: 'bold', ru: 'дерзкий, гордый и мирской', speed: 4, like: PIOUS_HATE, hate: PIOUS_LIKE, seal: 0,
    vow: /войн|меч|слав|земл|корон|покор|побед|держав/i, act: /насмеш|угроз|запуга|склонить|тайн|требов|осад/i, actHate: /дар|утеш|молит/i },
  nature: { key: 'nature', ru: 'идущий за голосом нрава', speed: 3, like: /$^/, hate: /$^/, seal: 6,
    vow: /$^/, act: /$^/, actHate: /$^/ },
};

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

// Время чтения: ≈ 17 знаков в секунду (внимательное чтение с телефона) + 3 с на решение.
const readSec = (chars) => Math.round(chars / 17 + 3);
const median = (a) => { if (!a.length) return 0; const s = [...a].sort((x, y) => x - y); return s[Math.floor(s.length / 2)]; };
const num = (s) => { const m = /([+−-])?\s*(\d+)/.exec(String(s || '').replace(/\u2212/g, '−')); return m ? (m[1] === '−' || m[1] === '-' ? -1 : 1) * Number(m[2]) : 0; };

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
class Player {
  constructor(page, seed, persona) {
    this.page = page; this.seed = seed; this.P = persona; this.tag = String(seed);
    this.t0 = Date.now(); this.n = 0;
    this.R = {
      seed, persona: persona.key, personaRu: persona.ru, shots: [], errors: [], notes: [],
      start: {}, events: [], windows: {}, actions: [], visits: [], circle: [], hud: [], ui5: { texts: [] },
      opinionChecks: [], candleChecks: [], memoryVoice: [], schemes: null, annals: null, end: {}, succession: null, s19: {},
    };
    page.on('dialog', async (d) => { await sleep(500); await d.accept(); });
  }
  min() { return (Date.now() - this.t0) / 60000; }
  ev(f, a) { return this.page.evaluate(f, a); }
  note(t) { if (!this.R.notes.includes(t)) { this.R.notes.push(t); log(this.tag, 'заметка:', t); } }
  think(sec) { return sleep(Math.max(300, sec * 1000 * this.thinkK)); }
  get thinkK() { return this.fast ? THINK * 0.15 : THINK; }

  async shot(name) {
    await sleep(450);
    const file = `${this.tag}-${String(++this.n).padStart(2, '0')}-${name}.jpg`;
    await this.page.screenshot({ path: path.join(SHOTS, file), type: 'jpeg', quality: 70, scale: 'css' });
    this.R.shots.push({ file, name, minute: +this.min().toFixed(1), date: await this.dateText() });
    return file;
  }
  async dateText() { return this.ev(() => (document.querySelector('#hud-date') || {}).textContent || (window.MK && MK.st ? MK.st.date : '')); }
  async year() { return this.ev(() => (window.MK && MK.st && MK.st.date ? Number(String(MK.st.date).slice(0, 4)) : 0)); }

  // ── что сейчас на экране ──
  async look() {
    return this.ev(() => {
      const layers = [...document.querySelectorAll('.rp-layer')].filter((l) => !l.classList.contains('is-closing'));
      const top = layers[layers.length - 1];
      const scr = top ? top.querySelector('[data-screen]') : null;
      const win = document.querySelector('#window');
      const vis = (e) => !!e && !e.hidden && !e.closest('[hidden]');
      return {
        rp: top ? (scr ? scr.dataset.screen : top.dataset.rp) : null, rpName: top ? top.dataset.rp : null, rpCount: layers.length,
        win: vis(win) && win.children.length ? win.dataset.kind : null,
        sheet: vis(document.querySelector('#sheet')) ? document.querySelector('#sheet').dataset.kind : null,
        order: vis(document.querySelector('#orderbar')),
        running: (document.querySelector('#btn-play') || { getAttribute: () => '' }).getAttribute('aria-label') === 'Пауза',
        speed: (document.querySelector('#btn-speed') || { getAttribute: () => '' }).getAttribute('aria-label') || '',
        gameOver: !!(window.MK && MK.st && MK.st.gameOver), date: window.MK && MK.st ? MK.st.date : null,
        player: window.MK && MK.st ? MK.st.player : null,
      };
    });
  }

  // ── касание пальцем: элемент виден и не перекрыт ──
  async visibleHandle(sel, re) {
    for (const hd of await this.page.$$(sel)) {
      const ok = await hd.evaluate((e, src) => !e.disabled && !e.closest('[hidden]') && !e.closest('.is-closing') && e.getClientRects().length > 0
        && getComputedStyle(e).visibility !== 'hidden' && (!src || new RegExp(src, 'i').test(e.innerText || e.getAttribute('aria-label') || '')), re ? re.source : null);
      if (ok) return hd;
    }
    return null;
  }
  async tapHandle(hd) {
    if (!hd) return false;
    for (let k = 0; k < 3; k++) {
      try { await hd.scrollIntoViewIfNeeded({ timeout: 1500 }); } catch (e) { /* без прокрутки */ }
      const box = await hd.boundingBox();
      if (!box || box.width < 1) return false;
      const x = box.x + box.width / 2, y = box.y + Math.min(box.height / 2, 22);
      const free = await this.page.evaluate(([el, px, py]) => { const t = document.elementFromPoint(px, py); return !!t && (t === el || el.contains(t)); }, [hd, x, y]);
      if (free || k === 2) { await this.page.touchscreen.tap(x, y); await sleep(380); return true; }
      await sleep(700);
    }
    return false;
  }
  async tap(sel, re) { return this.tapHandle(await this.visibleHandle(sel, re)); }
  // Пролистать пальцем до элемента (листание — не выбор)
  async scrollTo(sel) { const hd = await this.visibleHandle(sel); if (hd) { await hd.scrollIntoViewIfNeeded({ timeout: 1500 }).catch(() => {}); await sleep(300); } return !!hd; }
  async has(sel) { return !!(await this.visibleHandle(sel)); }
  async longPress(hd, ms = 650) {
    const b = await hd.boundingBox();
    if (!b) return;
    if (!this.cdp) this.cdp = await this.page.context().newCDPSession(this.page);
    const p = [{ x: b.x + b.width / 2, y: b.y + Math.min(b.height / 2, 22) }];
    await this.cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: p });
    await sleep(ms);
    await this.cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    await sleep(500);
  }
  // Закрыть верхний ролевой слой видимой кнопкой «Закрыть» / тапом мимо поповера
  async closeTopLayer() {
    const s = await this.look();
    if (!s.rp) return false;
    if (s.rpName === 'pop') { await this.page.touchscreen.tap(195, 830); await sleep(400); return true; }
    const btn = await this.page.evaluateHandle(() => {
      const layers = [...document.querySelectorAll('.rp-layer')].filter((l) => !l.classList.contains('is-closing'));
      const top = layers[layers.length - 1];
      return top ? top.querySelector('.rp-head__close, .rp-vowpage__foot .mk-btn--secondary') : null;
    });
    const el = btn.asElement();
    if (el) return this.tapHandle(el);
    return false;
  }
  async closeAllLayers() { for (let k = 0; k < 8; k++) { const s = await this.look(); if (!s.rp || ['S13R', 'S22', 'S23', 'S23-start'].includes(s.rp)) return; if (!(await this.closeTopLayer())) return; } }

  async ensureRunning(want = true) {
    const s = await this.look();
    if (s.win || s.rp || s.gameOver) return;
    if (s.running !== want) await this.tap('#btn-play');
  }
  async setSpeed(n) {
    for (let k = 0; k < 6; k++) { const s = await this.look(); if (s.speed === 'Скорость ' + n || s.win || s.rp) return; await this.tap('#btn-speed'); }
    await this.ensureRunning(false);
  }
  // Глаза: ролевые виды без изменения мира
  q(view, a = {}) { return this.ev(([v, x]) => MK.rp.api.query(v, x), [view, a]); }

  // ── Строки UI первых 5 минут (AC-RP-35) ──
  async sampleUi() {
    if (this.min() > 5) return;
    const t = await this.ev(() => document.body.innerText);
    this.R.ui5.texts.push(t);
  }
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Весть S13R: прочесть, взвесить персоной, выбрать, прочесть исход, «Дальше»
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
function scoreOption(P, o) {
  let s = 0;
  const t = o.text;
  s += (t.match(new RegExp(P.like.source, 'gi')) || []).length * 2;
  s -= (t.match(new RegExp(P.hate.source, 'gi')) || []).length * 2;
  if (P.seal) s += o.cls === 'is-in' ? P.seal : o.cls === 'is-against' ? -P.seal : 0;
  if (/только по нраву/i.test(o.only || '') && P.key === 'nature') s += 2;
  return s;
}

async function handleEvent(pl) {
  const P = pl.P;
  const info = await pl.ev(() => {
    const p = [...document.querySelectorAll('[data-screen=S13R]')].find((x) => !x.closest('.is-closing'));
    if (!p) return null;
    const tx = (s) => ((p.querySelector(s) || {}).innerText || '').trim();
    return {
      title: tx('.rp-event__title'), kicker: tx('.rp-event__kicker'), text: tx('.rp-event__text'), reply: tx('.rp-reply'), note: tx('.rp-event__note'),
      actors: [...p.querySelectorAll('.rp-cast__who')].map((w) => ({ name: (w.querySelector('b') || {}).textContent, label: (w.querySelector('small') || {}).textContent, op: ((w.querySelector('.rp-op') || {}).textContent || '').trim() })),
      options: [...p.querySelectorAll('.rp-opt')].map((o, i) => ({ i, label: (o.querySelector('.rp-opt__label') || {}).textContent || '', cls: /is-in/.test(o.className) ? 'is-in' : /is-against/.test(o.className) ? 'is-against' : 'is-plain',
        voices: [...o.querySelectorAll('.rp-opt__voice')].map((v) => v.innerText.replace(/\s+/g, ' ')), hint: (o.querySelector('.rp-opt__hint') || {}).textContent || '',
        only: (o.querySelector('.rp-opt__only') || {}).textContent || '', candle: (o.querySelector('.rp-opt__candle') || {}).textContent || '',
        remembers: [...o.querySelectorAll('.rp-opt__mem')].map((m) => m.textContent), text: o.innerText.replace(/\s+/g, ' '), disabled: o.disabled })),
      chars: p.innerText.length, hidden: tx('.rp-event__hidden'),
      leak: /как было|иначе, чем было/i.test([...p.querySelectorAll('.rp-opts, .rp-event__text, .rp-event__head')].map((x) => x.innerText).join(' ')),
      braces: /\{[a-z_]+\}|undefined|null|NaN/.test(p.innerText),
    };
  });
  if (!info) return false;
  const e = { ...info, minute: +pl.min().toFixed(1), date: await pl.dateText(), ruler: (await pl.look()).player, readSec: readSec(info.chars) };
  const nEv = pl.R.events.length;
  if (nEv < 3 || /Надрыв|надрыв/.test(info.title + info.kicker) || (nEv % 9 === 0)) { await pl.shot('vest-' + nEv); await pl.scrollTo('[data-screen=S13R] .rp-opt:last-child'); await pl.shot('vest-' + nEv + '-options'); }

  // Голос памяти (AC-RP-09, глаза): есть ли у главного актёра Зарубка |v| ≥ 2 о правителе — и сослалась ли на неё реплика
  try {
    const ids = await pl.ev(async () => { const inst = MK.winCur && MK.winCur.instance; if (inst == null) return null; const q = await MK.rp.api.query('rp.event', { instance: inst }); return { main: q.actors && q.actors[0] ? q.actors[0].person.id : null, instance: inst }; });
    if (ids && ids.main) {
      const op = await pl.q('rp.opinion', { a: ids.main });
      const mems = (op.reasons || []).filter((r) => r.memory && Math.abs(r.v) >= 2);
      if (mems.length) {
        const blob = (info.reply + ' ' + info.text).toLowerCase();
        const refs = mems.some((m) => { const q = /«([^»]{6,})»/.exec(m.textRu || ''); return (q && blob.includes(q[1].slice(0, 18).toLowerCase())) || /помн|не забыл|не забыла|тогда, в \d|в \d{3}[- ]м/.test(blob); });
        pl.R.memoryVoice.push({ title: info.title, actor: info.actors[1] && info.actors[1].name, memories: mems.map((m) => m.textRu + ' ' + m.v), reply: info.reply, refs });
      }
      e.instance = ids.instance;
    }
  } catch (err) { /* вид недоступен — без замера */ }

  // Долгое нажатие на первом варианте — один раз за партию (предпросмотр свечи и кто запомнит)
  if (!pl.longDone && info.options.length > 1) {
    const h0 = (await pl.page.$$('[data-screen=S13R] .rp-opt'))[0];
    if (h0) { await h0.scrollIntoViewIfNeeded().catch(() => {}); await pl.longPress(h0); await pl.shot('vest-longpress'); e.preview = await pl.ev(() => ((document.querySelector('.rp-pop') || {}).innerText || '').slice(0, 400)); await pl.closeTopLayer(); pl.longDone = true; }
  }

  await pl.think(e.readSec);
  const live = e.options.filter((o) => !o.disabled);
  if (!live.length) { pl.note('Весть без доступных вариантов: ' + info.title); return false; }
  const scored = live.map((o) => ({ o, s: scoreOption(P, { ...o, text: o.label + ' ' + o.label + ' ' + o.voices.join(' ') + ' ' + o.hint }) }));
  scored.sort((a, b) => b.s - a.s || a.o.i - b.o.i);
  const pick = scored[0].o;
  e.picked = { label: pick.label, cls: pick.cls, candle: pick.candle, voices: pick.voices, score: scored[0].s, tie: scored.length > 1 && scored[1].s === scored[0].s };
  const before = await pl.q('rp.character', {}).catch(() => null);
  const hd = (await pl.page.$$('[data-screen=S13R] .rp-opt'))[pick.i];
  await pl.tapHandle(hd);
  for (let i = 0; i < 40 && !(await pl.has('[data-screen=S13R] .rp-after:not([hidden]) .mk-btn--primary')); i++) await sleep(120);
  const chosen = await pl.ev(() => { const c = [...document.querySelectorAll('[data-screen=S13R] .rp-opt.is-chosen')].find((x) => !x.closest('.is-closing')); return c ? (c.querySelector('.rp-opt__label') || {}).textContent : null; });
  if (chosen !== pick.label) { pl.note('Касание выбрало не тот вариант: хотел «' + pick.label + '», выбрано «' + chosen + '» (' + info.title + ')'); e.picked.actual = chosen; }
  e.after = await pl.ev(() => { const a = [...document.querySelectorAll('[data-screen=S13R] .rp-after')].find((x) => !x.closest('.is-closing')); return a && !a.hidden ? a.innerText.replace(/\n+/g, ' | ').slice(0, 600) : null; });
  const after = await pl.q('rp.character', {}).catch(() => null);
  if (before && after && before.candle && after.candle && before.person.id === after.person.id) {
    const a = before.candle.level * 1000 + (before.candle.burnPermille || 0), b = after.candle.level * 1000 + (after.candle.burnPermille || 0);
    const said = /прогорит/.test(pick.candle) ? 'worse' : /легче/.test(pick.candle) ? 'better' : /не дрогнет/.test(pick.candle) ? 'same' : 'none';
    const got = b > a ? 'worse' : b < a ? 'better' : 'same';
    pl.R.candleChecks.push({ title: info.title, said, got, from: before.candle, to: after.candle, ok: said === 'none' ? got === 'same' || true : said === got });
    e.candle = { from: before.candle.labelRu, to: after.candle.labelRu, said, got };
  }
  if (nEv < 3 || nEv % 9 === 0) await pl.shot('vest-' + nEv + '-after');
  await pl.think(Math.min(6, readSec((e.after || '').length) - 2));
  pl.R.events.push(e);
  log(pl.tag, `${e.date} · ${info.kicker} · «${info.title}» [${info.actors.map((a) => a.name).join(', ')}] → ${pick.label} (${pick.cls})`);
  if (!(await pl.tap('[data-screen=S13R] .rp-after:not([hidden]) .mk-btn--primary'))) { pl.note('Весть без «Дальше»: ' + info.title); return false; }
  return true;
}

// ── Окна игры (война, набег, стройка, смерть…) ──────────────────────────────────────────────────────────────
async function handleWindow(pl, kind) {
  const P = pl.P;
  pl.R.windows[kind] = (pl.R.windows[kind] || 0) + 1;
  const txt = await pl.ev(() => document.querySelector('#window').innerText);
  if (pl.R.windows[kind] === 1 && kind !== 'intro') await pl.shot('window-' + kind);
  await pl.think(Math.min(8, readSec(txt.length) / 2));
  if (kind === 'death') {
    pl.R.deathText = (pl.R.deathText || []).concat(txt.slice(0, 600));
    if (await pl.has('#window [data-act=rp-succeed]')) { await pl.shot('death'); return pl.tap('#window [data-act=rp-succeed]'); }
    if (/Новая летопись/.test(txt) && !(await pl.has('#window button:not([data-act=new])'))) { pl.R.gameOver = true; return false; }
  }
  const btns = await pl.ev(() => [...document.querySelectorAll('#window button')].filter((b) => !b.disabled && b.getClientRects().length).map((b, i) => ({ i, text: b.innerText.replace(/\s+/g, ' ').trim(), act: b.dataset.act || '', auto: b.hasAttribute('data-auto'), opt: b.classList.contains('mk-option') })));
  if (!btns.length) return false;
  const all = await pl.page.$$('#window button');
  const live = [];
  for (const b of all) if (await b.evaluate((e) => !e.disabled && e.getClientRects().length > 0)) live.push(b);
  const opts = btns.filter((b) => b.opt);
  let pick = null;
  if (opts.length) {
    const sc = opts.map((o) => ({ o, s: scoreOption(P, { text: o.text, cls: 'is-plain' }) + (o.auto ? 1 : 0) })).sort((a, b) => b.s - a.s || a.o.i - b.o.i);
    pick = sc[0].o;
  } else if (kind === 'war_declared') pick = btns.find((b) => (P.key === 'bold' ? b.act === 'raise-close' : b.act === 'win-close')) || btns[0];
  else if (kind === 'offer') pick = btns.find((b) => (P.key === 'bold' ? /Отверг|Отказ/i.test(b.text) : b.act === 'respond')) || btns.find((b) => b.act === 'respond') || btns[0];
  else pick = btns.find((b) => b.auto) || btns.find((b) => b.act === 'win-close') || btns.find((b) => !/win-open|win-show|new/.test(b.act)) || btns[0];
  (pl.R.windowChoices = pl.R.windowChoices || []).push({ kind, date: await pl.dateText(), pick: pick.text });
  const ok = await pl.tapHandle(live[pick.i]);
  await sleep(300);
  const s = await pl.look();
  if (s.sheet && !s.win) await pl.tap('#sheet [data-act=close-sheet]');
  if (s.order) await pl.tap('[data-act=order-cancel]');
  return ok;
}

// ── «Теперь вы — …» и новый Зарок ─────────────────────────────────────────────────────────────────────────
async function handleWhoNow(pl) {
  const t = await pl.ev(() => { const p = document.querySelector('[data-screen=S22]'); return p ? p.innerText : ''; });
  const traits = await pl.ev(() => [...document.querySelectorAll('[data-screen=S22] .rp-tcard__name')].map((x) => x.textContent));
  pl.R.succession = pl.R.succession || {};
  Object.assign(pl.R.succession, { whoNowText: t.slice(0, 2500), traits, minute: +pl.min().toFixed(1), date: await pl.dateText(),
    remember: await pl.ev(() => [...document.querySelectorAll('[data-screen=S22] .rp-remember li')].map((x) => x.innerText.replace(/\s+/g, ' '))),
    near: await pl.ev(() => [...document.querySelectorAll('[data-screen=S22] .rp-near__p')].map((x) => x.innerText.replace(/\s+/g, ' '))) });
  await pl.shot('who-now');
  await pl.tap('[data-screen=S22] .rp-tcards');
  await pl.shot('who-now-traits');
  if (await pl.tap('[data-screen=S22] .rp-whonow__sec')) await pl.shot('who-now-memory');
  const last = await pl.page.$$('[data-screen=S22] .rp-whonow__sec');
  if (last.length) { await last[last.length - 1].scrollIntoViewIfNeeded().catch(() => {}); await pl.shot('who-now-court'); }
  await pl.think(readSec(t.length));
  await pl.tap('[data-screen=S22] .rp-intro__foot .mk-btn--primary');
  await sleep(800);
}

async function handleVow(pl, heir) {
  const P = pl.P;
  const vows = await pl.ev(() => [...document.querySelectorAll('[data-screen=S23] .rp-vow')].map((v, i) => ({ i, name: v.querySelector('.rp-vow__name').textContent, text: v.innerText.replace(/\s+/g, ' '), chronicle: v.classList.contains('is-chronicle') })));
  await pl.shot(heir ? 'heir-vow' : 'vow-offer');
  await pl.think(readSec(vows.map((v) => v.text).join(' ').length) * 0.6);
  let pick = vows.find((v) => P.vow.test(v.text)) || (P.key === 'nature' ? vows.find((v) => /по нраву/.test(v.text)) : null) || vows.find((v) => v.chronicle) || vows[0];
  if (P.key === 'bold' && !P.vow.test(pick.text)) pick = vows.find((v) => !v.chronicle) || pick;
  const hds = await pl.page.$$('[data-screen=S23] .rp-vow');
  await pl.tapHandle(hds[pick.i]);
  await pl.shot(heir ? 'heir-vow-chosen' : 'vow-chosen');
  await pl.tap('[data-screen=S23] .rp-vowpage__foot .mk-btn--primary');
  (heir ? (pl.R.succession = pl.R.succession || {}) : pl.R.start).vow = { name: pick.name, all: vows.map((v) => v.name), minute: +pl.min().toFixed(2) };
  log(pl.tag, 'Зарок:', pick.name);
  await sleep(700);
}

// ── Всё, что всплывает: отвечать, пока экран не освободится ──────────────────────────────────────────────────
async function settle(pl) {
  for (let k = 0; k < 30; k++) {
    const s = await pl.look();
    if (s.gameOver) return 'over';
    if (s.rp === 'S13R') { await handleEvent(pl); continue; }
    if (s.rp === 'S22') { await handleWhoNow(pl); continue; }
    if (s.rp === 'S23') { await handleVow(pl, !!(pl.R.succession && pl.R.succession.whoNowText)); continue; }
    if (s.rp === 'S23-start') { await pl.tap('[data-screen=S23-start] .rp-intro__foot .mk-btn--primary'); continue; }
    if (s.rp) { await pl.closeTopLayer(); continue; }
    if (s.win) { if (!(await handleWindow(pl, s.win))) { if (pl.R.gameOver) return 'over'; await sleep(400); } continue; }
    if (s.sheet) { await pl.tap('#sheet [data-act=close-sheet]'); continue; }
    return null;
  }
  return 'stuck';
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
// Любопытство: лист, человек из Круга, «почему», действие, Нити, Замыслы, Летопись
// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
async function readCircle(pl) {
  return pl.ev(() => [...document.querySelectorAll('#hud-circle .rp-circle__p')].map((b) => b.getAttribute('aria-label')));
}

async function visitSelf(pl, shots) {
  await pl.ensureRunning(false);
  if (!(await pl.tap('#hud-me'))) return;
  await sleep(600);
  const t = await pl.ev(() => (document.querySelector('[data-screen=S9R]') || {}).innerText || '');
  pl.R.visits.push({ what: 'self', minute: +pl.min().toFixed(1), date: await pl.dateText(), text: t.slice(0, 1500) });
  if (shots) { await pl.shot('sheet-self'); await pl.tap('[data-screen=S9R] .rp-vowcard'); await pl.shot('sheet-self-vow'); if ((await pl.look()).rp === 'S23-view') await pl.closeTopLayer(); }
  await pl.think(readSec(t.length) * 0.4);
  await pl.closeAllLayers();
}

async function visitPerson(pl, idx, { shots, act }) {
  await pl.ensureRunning(false);
  const circle = await pl.page.$$('#hud-circle .rp-circle__p');
  if (!circle.length) return;
  const hd = circle[idx % circle.length];
  await pl.tapHandle(hd);
  await sleep(700);
  if ((await pl.look()).rp !== 'S9R') return;
  const sheet = await pl.ev(() => (document.querySelector('[data-screen=S9R]') || {}).innerText || '');
  const name = sheet.split('\n')[0];
  const v = { what: 'person', name, minute: +pl.min().toFixed(1), date: await pl.dateText(), text: sheet.slice(0, 1600) };
  pl.R.visits.push(v);
  if (shots) await pl.shot('person-' + idx);
  await pl.think(readSec(sheet.length) * 0.4);
  // «почему» — разбор расположения (AC-RP-07)
  if (await pl.tap('[data-screen=S9R] .rp-hero__op .rp-op, [data-screen=S9R] .rp-hero__op button')) {
    await sleep(500);
    const why = await pl.ev(() => {
      const w = document.querySelector('.rp-why');
      if (!w) return null;
      const total = (w.querySelector('.rp-why__head .rp-op, .rp-why__head span span') || w.querySelector('.rp-why__head')).innerText;
      const rows = [...w.querySelectorAll('.rp-why__row')].map((r) => ({ text: r.querySelector('span').innerText, v: (r.querySelector('b') || {}).textContent || '0', memory: r.classList.contains('is-memory') }));
      return { total, rows };
    });
    if (why) {
      const sum = why.rows.reduce((a, r) => a + num(r.v), 0);
      const tot = num(why.total);
      const memNoYear = why.rows.filter((r) => r.memory && !/\b(8|9|1[0-4])\d{2}\b/.test(r.text)).length;
      pl.R.opinionChecks.push({ name, total: tot, sum, ok: sum === tot, memories: why.rows.filter((r) => r.memory).length, memNoYear, rows: why.rows });
      v.why = why;
      if (shots) await pl.shot('person-' + idx + '-why');
    }
    await pl.closeTopLayer();
  }
  if (act) await doAction(pl, name, shots);
  await pl.closeAllLayers();
}

async function doAction(pl, name, shots) {
  const P = pl.P;
  if (!(await pl.tap('[data-screen=S9R] .rp-bar__main'))) return;
  await sleep(700);
  if ((await pl.look()).rp !== 'S19') return;
  const tabs = await pl.ev(() => [...document.querySelectorAll('[data-screen=S19] .mk-tab')].map((t) => t.textContent));
  const rows = [];
  for (let ti = 0; ti < Math.max(1, tabs.length); ti++) {
    if (tabs.length) { const th = (await pl.page.$$('[data-screen=S19] .mk-tab'))[ti]; await pl.tapHandle(th); await sleep(300); }
    const r = await pl.ev((tab) => [...document.querySelectorAll('[data-screen=S19] .rp-act')].map((x, i) => ({ tab, i, name: (x.querySelector('.rp-act__name') || {}).textContent, off: x.classList.contains('is-off'),
      verdict: ((x.querySelector('.rp-verdict') || {}).textContent || '').trim(), mark: !!x.querySelector('.rp-act__mark'), text: x.innerText.replace(/\s+/g, ' ') })), tabs[ti] || '');
    rows.push(...r);
  }
  const key = (pl.R.succession && pl.R.succession.whoNowText) ? 'heir' : 'first';
  if (!pl.R.s19[key]) { pl.R.s19[key] = { target: name, ruler: (await pl.look()).player, rows: rows.map((r) => r.tab + ': ' + r.name + (r.off ? ' (закрыто)' : '')) }; if (shots) await pl.shot('actions'); }
  const cand = rows.filter((r) => !r.off && !/нет/i.test(r.verdict.slice(0, 3)))
    .map((r) => ({ r, s: (P.act.test(r.name) ? 4 : 0) - (P.actHate.test(r.name) ? 4 : 0) + (P.key === 'nature' && /в нраве/.test(r.text) ? 4 : 0) - (P.key === 'nature' && /против/.test(r.text) ? 4 : 0) - (/Ускор|Брос/.test(r.name) ? 9 : 0) }))
    .sort((a, b) => b.s - a.s || a.r.i - b.r.i);
  const tried = pl.R.actions.filter((a) => a.target === name).map((a) => a.name);
  const pick = (cand.find((c) => !tried.includes(c.r.name)) || cand[0] || {}).r;
  if (!pick) { pl.note('Нет доступного действия с ' + name); return; }
  if (pick.tab) { const th = (await pl.page.$$('[data-screen=S19] .mk-tab'))[tabs.indexOf(pick.tab)]; await pl.tapHandle(th); await sleep(300); }
  await pl.tapHandle((await pl.page.$$('[data-screen=S19] .rp-act'))[pick.i]);
  await sleep(700);
  if ((await pl.look()).rp !== 'S4-rp') return;
  const conf = await pl.ev(() => document.querySelector('[data-screen=S4-rp]').innerText.replace(/\n+/g, ' | '));
  if (shots || pl.R.actions.length === 0) await pl.shot('action-confirm');
  await pl.think(readSec(conf.length) * 0.5);
  await pl.tap('[data-screen=S4-rp] .rp-conf__foot .mk-btn:first-child');
  await sleep(600);
  const rejected = (await pl.look()).rp === 'S4-rp';
  const toast = await pl.ev(() => [...document.querySelectorAll('.toast, .mk-toast, #toasts > *')].map((t) => t.innerText).slice(-2).join(' / '));
  pl.R.actions.push({ target: name, name: pick.name, tab: pick.tab, verdict: pick.verdict, confirm: conf.slice(0, 400), rejected, toast, date: await pl.dateText(), minute: +pl.min().toFixed(1) });
  log(pl.tag, 'действие:', pick.name, '→', name, rejected ? '(отказ)' : '', toast);
}

async function visitBook(pl, what, shots) {
  await pl.ensureRunning(false);
  if (!(await pl.tap('#hud-me'))) return;
  await sleep(600);
  const n = what === 'web' ? 1 : what === 'schemes' ? 2 : 3;
  await pl.tap(`[data-screen=S9R] .rp-bar .mk-btn--gilded:nth-child(${n})`);
  await sleep(1000);
  const scr = (await pl.look()).rp;
  const t = await pl.ev((s) => { const p = document.querySelector(`[data-screen=${s}]`); return p ? p.innerText : ''; }, scr);
  pl.R.visits.push({ what, screen: scr, minute: +pl.min().toFixed(1), date: await pl.dateText(), text: t.slice(0, 3000) });
  if (shots) await pl.shot(what);
  if (what === 'annals' && scr === 'S24') {
    const tabs = await pl.page.$$('[data-screen=S24] .mk-tab');
    const book = { annals: t };
    for (let i = 1; i < tabs.length; i++) {
      await pl.tapHandle((await pl.page.$$('[data-screen=S24] .mk-tab'))[i]);
      await sleep(700);
      book[i === 1 ? 'rulers' : 'deeds'] = await pl.ev(() => document.querySelector('[data-screen=S24] .rp-book__body').innerText);
      if (shots) await pl.shot('annals-' + (i === 1 ? 'rulers' : 'deeds'));
    }
    pl.R.annals = book;
  }
  await pl.think(readSec(t.length) * 0.3);
  await pl.closeAllLayers();
}

// ═════════════════════════════════════════════════════════════════════════════════════════════════════════════
async function run(seed, persona, url) {
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const pl = new Player(page, seed, persona);
  page.on('console', (m) => { if (m.type() === 'error') pl.R.errors.push('console: ' + m.text()); });
  page.on('pageerror', (e) => pl.R.errors.push('pageerror: ' + (e.stack || e.message).slice(0, 400)));
  try {
    await page.goto(url + '?seed=' + seed);
    await page.evaluate(() => localStorage.clear());
    await page.reload();
    await page.waitForSelector('#btn-start:not([disabled])', { timeout: 240000 });
    await pl.shot('title');
    pl.t0 = Date.now();
    await pl.tap('#btn-start');
    await page.waitForFunction(() => window.MK && MK.st && MK.map && MK.winOpen, null, { timeout: 180000 });
    await sleep(1500);
    await pl.sampleUi();
    await pl.shot('intro-window');
    const introTxt = await pl.ev(() => document.querySelector('#window').innerText);
    pl.R.start.introWindow = introTxt.slice(0, 800);
    await pl.think(readSec(introTxt.length) * 0.5);
    // «Ваш правитель»
    if (await pl.tap('#window [data-act=rp-intro]')) {
      await page.waitForSelector('[data-screen=S23-start]', { timeout: 20000 });
      await sleep(800);
      await pl.sampleUi();
      const ruler = await pl.ev(() => ({ text: document.querySelector('[data-screen=S23-start]').innerText,
        traits: [...document.querySelectorAll('[data-screen=S23-start] .rp-tcard')].map((c) => ({ name: (c.querySelector('.rp-tcard__name') || {}).textContent, depth: (c.querySelector('.rp-tcard__depth') || {}).textContent, basis: (c.querySelector('.rp-tcard__basis') || {}).textContent })),
        interp: (document.querySelector('[data-screen=S23-start] .rp-intro__interp') || {}).innerText || '' }));
      Object.assign(pl.R.start, ruler, { rulerMinute: +pl.min().toFixed(2) });
      await pl.shot('your-ruler');
      await pl.tap('[data-screen=S23-start] .rp-tcard');
      await sleep(500);
      pl.R.start.traitTip = await pl.ev(() => ((document.querySelector('.rp-pop') || {}).innerText || ''));
      await pl.shot('your-ruler-trait-tip');
      await pl.closeTopLayer();
      await pl.think(readSec(ruler.text.length) * 0.6);
      await pl.tap('[data-screen=S23-start] .rp-intro__foot .mk-btn--primary');
      await page.waitForSelector('[data-screen=S23]', { timeout: 15000 });
      await sleep(600);
      await pl.sampleUi();
      await handleVow(pl, false);
      pl.R.start.vowMinute = +pl.min().toFixed(2);
      pl.R.start.vowGameDate = await pl.dateText();
    } else pl.note('В окне вступления нет кнопки к «Ваш правитель»');
    await settle(pl);
    await sleep(1000);
    await pl.shot('hud');
    pl.R.circle.push({ minute: +pl.min().toFixed(1), date: await pl.dateText(), who: await readCircle(pl) });

    // ── Живая игра: MINUTES минут реального времени ──
    await pl.setSpeed(persona.speed);
    const deadline = pl.t0 + MINUTES * 60000;
    let lastVisit = Date.now(), visitN = 0, lastCircle = Date.now(), lastHud = 0;
    const plan = ['self', 'person', 'person-act', 'annals', 'person-act', 'web', 'person-act', 'schemes', 'person-act', 'self', 'person-act', 'annals'];
    while (Date.now() < deadline) {
      const r = await settle(pl);
      if (r === 'over') break;
      if (r === 'stuck') { pl.note('Экран не освобождается'); await pl.shot('stuck'); }
      await pl.sampleUi();
      if (Date.now() - lastHud > 20000) {
        lastHud = Date.now();
        pl.R.hud.push({ minute: +pl.min().toFixed(1), date: await pl.dateText(), me: await pl.ev(() => (document.querySelector('#hud-me') || { getAttribute: () => '' }).getAttribute('aria-label')) });
      }
      if (Date.now() - lastCircle > 120000) { lastCircle = Date.now(); pl.R.circle.push({ minute: +pl.min().toFixed(1), date: await pl.dateText(), who: await readCircle(pl) }); }
      if (Date.now() - lastVisit > 140000 * Math.max(0.3, MINUTES / 30)) {
        lastVisit = Date.now();
        const what = plan[visitN % plan.length];
        const first = !pl.R.visits.some((v) => v.what === what.replace('-act', ''));
        try {
          if (what === 'self') await visitSelf(pl, first);
          else if (what.startsWith('person')) await visitPerson(pl, visitN, { shots: first || visitN < 4, act: what.endsWith('act') });
          else await visitBook(pl, what, first);
        } catch (err) { pl.note('Сбой визита ' + what + ': ' + err.message.slice(0, 120)); await pl.closeAllLayers(); }
        visitN++;
        await settle(pl);
        await pl.setSpeed(persona.speed);
      }
      await pl.ensureRunning(true);
      await sleep(400);
    }
    await pl.ensureRunning(false);
    await settle(pl);
    pl.R.end.minute = +pl.min().toFixed(1);
    pl.R.end.date = await pl.dateText();
    pl.R.end.circle = await readCircle(pl);
    await pl.shot('end-hud');
    await visitSelf(pl, true);
    await visitPerson(pl, 0, { shots: true, act: false });
    await visitPerson(pl, 1, { shots: true, act: false });
    await visitBook(pl, 'schemes', true);
    await visitBook(pl, 'web', true);
    await visitBook(pl, 'annals', true);
    pl.R.end.annals = pl.R.annals;
    pl.R.end.character = await pl.q('rp.character', {}).catch(() => null);
    pl.R.end.deeds = await pl.q('rp.memorable_deeds', { character: (pl.R.end.character && pl.R.end.character.person.id || '').split('@')[0] }).catch(() => null);
    log(pl.tag, `30 минут: ${pl.R.end.date}, Вестей ${pl.R.events.length}, действий ${pl.R.actions.length}`);

    // ── Смена роли: перемотка до смерти правителя ──
    if (SUCC_MIN > 0) {
      pl.fast = true;
      const ruler0 = (await pl.look()).player;
      const t1 = Date.now() + SUCC_MIN * 60000;
      await pl.setSpeed(5);
      let heirT = 0;
      while (Date.now() < t1) {
        const r = await settle(pl);
        if (r === 'over') break;
        const s = await pl.look();
        if (s.player && s.player !== ruler0 && !heirT) {
          heirT = Date.now();
          pl.fast = false;
          pl.R.succession = pl.R.succession || {};
          pl.R.succession.newRuler = s.player;
          await sleep(1200);
          await pl.shot('heir-hud');
          await visitSelf(pl, true);
          await visitPerson(pl, 0, { shots: true, act: true });
          await pl.setSpeed(3);
        }
        if (heirT && Date.now() - heirT > 4 * 60000) break;
        await pl.ensureRunning(true);
        await sleep(400);
      }
      await pl.ensureRunning(false);
      await settle(pl);
      pl.R.end.afterSuccDate = await pl.dateText();
      if (heirT) { await visitBook(pl, 'annals', true); pl.R.succession.annals = pl.R.annals; }
      else pl.note('Смена роли не наступила за ' + SUCC_MIN + ' мин перемотки (дата ' + (await pl.dateText()) + ')');
    }
  } catch (err) {
    pl.R.errors.push('script: ' + (err.stack || err.message).slice(0, 600));
    log(pl.tag, 'СБОЙ:', err.message);
    await pl.shot('crash').catch(() => {});
  }
  pl.R.minutes = +pl.min().toFixed(1);
  fs.writeFileSync(path.join(SHOTS, `playtest-rp-${seed}.json`), JSON.stringify(summarize(pl.R), null, 1));
  await browser.close();
  return pl.R;
}

// ── Замеры AC-RP по увиденному ─────────────────────────────────────────────────────────────────────────────
function summarize(R) {
  const ev = R.events;
  const first30 = ev.filter((e) => e.minute <= MINUTES);
  const personal = first30.filter((e) => e.actors.length >= 2);
  const court = first30.filter((e) => /Весть двора/.test(e.kicker));
  const titlesByRuler = {};
  for (const e of ev) { const k = e.ruler + '|' + e.title; titlesByRuler[k] = (titlesByRuler[k] || 0) + 1; }
  const mains = {};
  for (const e of ev.filter((x) => /Весть двора/.test(x.kicker))) { const n = e.actors[1] && e.actors[1].name; if (n) mains[n] = (mains[n] || 0) + 1; }
  const mainList = Object.entries(mains).sort((a, b) => b[1] - a[1]);
  const totalMain = mainList.reduce((a, [, c]) => a + c, 0);
  const optAll = ev.flatMap((e) => e.options);
  const ui5 = R.ui5.texts.join('\n');
  const TERMS = ['Нрав', 'Зарок', 'Разлад', 'Цельность', 'Летопись', 'Свеча', 'Нити', 'Зарубк', 'Надрыв', 'Круг короля', 'Натяжение', 'Узел'];
  const termsSeen = TERMS.filter((t) => new RegExp(t, 'i').test(ui5));
  const allText = ev.map((e) => e.text + ' ' + e.options.map((o) => o.text).join(' ') + ' ' + (e.after || '')).join('\n') + R.visits.map((v) => v.text).join('\n');
  const razladNum = /Разлад[^\n.]{0,12}\d|\d+\s*Разлад/i.test(allText + ui5);
  // «Отголосок»: кто сказал «запомнит» в выбранном варианте — вернулся ли главным актёром позже
  const echo = [];
  ev.forEach((e, i) => {
    const pickOpt = e.options.find((o) => o.label === (e.picked || {}).label);
    for (const m of (pickOpt && pickOpt.remembers) || []) {
      const who = m.replace(/ запомнит$/, '');
      echo.push({ who, at: e.date, title: e.title, back: ev.slice(i + 1).some((x) => x.actors[1] && x.actors[1].name === who) });
    }
  });
  const ac = {
    'AC-RP-01': { vowMinute: R.start.vowMinute, traits: (R.start.traits || []).length, interp: !!R.start.interp, ok: (R.start.traits || []).length >= 3 && !!R.start.interp && R.start.vowMinute != null && R.start.vowMinute <= 2.5 },
    'AC-RP-02': { options: optAll.length, sealedOrSilent: optAll.filter((o) => o.cls !== 'is-plain' ? o.voices.length > 0 : !!o.hint).length, withVoice: optAll.filter((o) => o.voices.length).length },
    'AC-RP-03': { checks: R.candleChecks.length, mismatches: R.candleChecks.filter((c) => c.said !== 'none' && c.said !== c.got) },
    'AC-RP-04': { personal: personal.length, court: court.length, courtDistinct: new Set(court.map((e) => e.title)).size, all30: first30.length },
    'AC-RP-05': { repeats: Object.entries(titlesByRuler).filter(([, c]) => c > 1).map(([k, c]) => k + ' ×' + c) },
    'AC-RP-07': { checks: R.opinionChecks.length, sumMismatch: R.opinionChecks.filter((c) => !c.ok).length, memoriesWithoutYear: R.opinionChecks.reduce((a, c) => a + c.memNoYear, 0) },
    'AC-RP-09': { withMemory: R.memoryVoice.length, referenced: R.memoryVoice.filter((m) => m.refs).length },
    'AC-RP-10': { breakdownEvents: ev.filter((e) => /надрыв/i.test(e.title + ' ' + e.kicker + ' ' + e.text)).map((e) => e.date + ' ' + e.title), hudCandle: R.hud.map((h) => h.date + ': ' + (h.me || '').replace(/^.*Свеча — /, '')) },
    'AC-RP-14': { leaks: ev.filter((e) => e.leak).map((e) => e.title) },
    'AC-RP-28': { medianReadSec: median(ev.map((e) => e.readSec)), medianChars: median(ev.map((e) => e.chars)) },
    'AC-RP-30': { razladWithNumber: razladNum },
    'AC-RP-31': { mains: mainList, top5share: totalMain ? Math.round(mainList.slice(0, 5).reduce((a, [, c]) => a + c, 0) * 100 / totalMain) : 0, threeTimes: mainList.filter(([, c]) => c >= 3).length },
    'AC-RP-33': { first: R.s19.first, heir: R.s19.heir },
    'AC-RP-34': { remembered: echo.length, returned: echo.filter((x) => x.back).length, list: echo },
    'AC-RP-35': { termsSeen, count: termsSeen.filter((t) => !['Натяжение', 'Узел'].includes(t)).length, forbidden: termsSeen.filter((t) => ['Натяжение', 'Узел'].includes(t)) },
    placeholders: ev.filter((e) => e.braces).map((e) => e.title),
  };
  const out = { ...R, ac };
  delete out.ui5;
  out.ui5Terms = termsSeen;
  return out;
}

(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  for (const s of SEEDS) for (const f of fs.readdirSync(SHOTS)) if (f.startsWith(s + '-') && /\.jpg$/.test(f)) fs.unlinkSync(path.join(SHOTS, f));
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const jobs = SEEDS.map((s, i) => () => run(s, PERSONAS[PERSONA_KEYS[i % PERSONA_KEYS.length]] || PERSONAS.nature, url));
  const res = [];
  if (SERIAL) for (const j of jobs) res.push(await j());
  else res.push(...(await Promise.all(jobs.map((j, i) => sleep(i * 20000).then(j)))));
  srv.close();
  for (const r of res) log(`сид ${r.seed} (${r.personaRu}): Вестей ${r.events.length}, действий ${r.actions.length}, ошибок ${r.errors.length}, снимков ${r.shots.length}`);
  process.exit(res.some((r) => r.errors.some((e) => e.startsWith('script') || e.startsWith('pageerror'))) ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
