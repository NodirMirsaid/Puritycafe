#!/usr/bin/env node
// Проверка «Страницы зова» (23 «Игрок ведёт войну» §2.2, §8.1–8.2, §9 И1а-WEB и И2; договор — js/war/MUSTER-CONTRACT.md).
// Headless Chromium, касания, два экрана: 390×844 и 360×640.
//
//   node docs/play/check-muster.js --sample [--shots <папка>] [--view 390|360]
//       ответы ведущего о зове подменены образцом js/war/muster-sample.json; мир под ними настоящий. Проверяется:
//       окна «Война!» (и по молве, и мятеж), «Враг у границы», смерть правителя, «Созыв», вопрос «Объявить войну?», Весть
//       о вступлении, итог боя; знак на ленте — после «Позже», на свёрнутой, при трёх своих войсках; весть с кнопкой — через
//       30 секунд и после трёх новых вестей, над столом боя, после смерти предложения; кнопка созыва целиком на экране,
//       цели от 44 px, текст от 12 px, чисел и слов не больше предела, сокращённых имён нет; прежний ведущий без ключей.
//       И2: «Ближних · N», место сбора строкой, знак на угрозу без войны, фирд края на «Слух», окно набега по best, подписи войск.
//   node docs/play/check-muster.js [--shots <папка>] [--view 390|360] [--only declare,join,later,call,one,near,point,raid,threat] [--seed <зерно>]
//       живой ведущий, настоящая партия за Уэссекс, ничего не подменено; зерно каждая сцена ищет сама по списку SCENES. Дни до войны идут шагом ведущего, Вести в
//       пути получают ответ по умолчанию; дальше страница живёт сама. Девять прогонов на каждом экране (все — около четырёх
//       минут на экран; на занятой машине запускать по экрану: --view 390, затем --view 360):
//       declare — день первый: «Объявить войну?» → «Объявить и созвать всех» → война и станы;
//       join    — Весть двора с вариантом вступления → «Вступить и созвать всех» → ответ, за ним зов;
//       later   — Великое войско объявляет войну: окно «Война!» с силами, ценой, «Ближними» и местом сбора → «Позже» → знак на
//                 ленте → лист войны → «Созыв» → зов;
//       call    — «Созвать всех» из окна → станы; больший стан распущен → знак вернулся и зовёт подмогу; Двор разбит → итог боя
//                 с «Созвать подмогу»; весть с кнопкой видна через 30 секунд и после трёх новых вестей; подмога принята.
//       И2 (23 §2.5, §2.8, §6.3, §9):
//       one     — «Созвать всех»: все станы в одном месте; подпись Великого войска на фишке и три строки в его листе; «Свой
//                 припас» на карточке своего войска; все подошли — одно войско; зима, а окна «Голод в войске» нет;
//       near    — «Ближних» → собираются только они, знак зовёт остальных (и стоит при трёх своих войсках) → ближние пришли
//                 одним войском → знак → «Созвать подмогу» → остаток; всего в поле — как один полный зов;
//       point   — место сбора меняют касанием: в окне «Война!» (сроки и «Ближние» — уже этого места) и в листе войны; зов
//                 уходит с point, станы встают там;
//       raid    — Двор на дальнем краю удела; слух о набеге → весть «Поднять фирд края · успеет»; лист графства с людьми и
//                 сроком фирда; окно набега с главной кнопкой по best; команда 37; фирд встаёт до вреда; окно «Замечены»;
//       threat  — Великое войско рядом, войны нет: знак на ленте, «Созыв» называет Повод, зов принят без войны.
//       Заодно ключи ответов ведущего сверяются с образцом. Знак на свёрнутой ленте живьём не встречается: в войне лента
//       раскрыта, а Повод «Великое войско рядом» (10 дней пути) на этом зерне всегда ближе четырёх переходов — лента раскрыта
//       и тогда. Свёрнутая лента со знаком и закрытое место сбора («там стоит враг») проверены в --sample.
//
// Код выхода: 0 — сошлось, 1 — нет, 2 — проверять нечего. Нужны собранный docs/play (tools/mk-web/build.sh) и playwright.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SAMPLE = process.argv.includes('--sample');
const SHOTS = path.resolve(arg('shots', path.join(require('os').tmpdir(), 'mk-check-muster')));
const ONLY = arg('view', '');
const VIEWS = [{ w: 390, h: 844 }, { w: 360, h: 640 }].filter((v) => !ONLY || String(v.w) === ONLY);
const FIX = JSON.parse(fs.readFileSync(path.join(__dirname, 'js/war/muster-sample.json'), 'utf8'));
const BUDGET = JSON.parse(fs.readFileSync(path.join(__dirname, 'text-budget.json'), 'utf8')).screens;
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp' };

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
const R = { checks: [], errors: [] };
let TAG = '';
const log = (...a) => console.log('[muster]', ...a);
const check = (name, ok, info = '') => { R.checks.push({ name: TAG + ' ' + name, ok: !!ok }); log(ok ? 'да ' : 'НЕТ', TAG, name, info !== '' ? '— ' + info : ''); return !!ok; };

/** Осмотр части экрана: слова и числа до «Подробнее», цели, размер текста, края, сокращённые имена. */
function inspect([sel, vw, vh]) {
  const root = document.querySelector(sel); if (!root) return { miss: true };
  const seen = (el) => { const r = el.getBoundingClientRect(); return r.width > 0.5 && r.height > 0.5 && el.checkVisibility({ opacityProperty: true, visibilityProperty: true }); };
  const text = []; const tiny = [];
  const tw = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let n = tw.nextNode(); n; n = tw.nextNode()) {
    const t = n.nodeValue.trim(), el = n.parentElement; if (!t || !seen(el) || el.closest('.mk-vh, .sr')) continue;
    text.push([t, !!el.closest('.win__kicker')]);
    const fs = parseFloat(getComputedStyle(el).fontSize); if (fs < 11.9) tiny.push(t.slice(0, 20) + ' ' + fs);
  }
  const all = text.map((x) => x[0]).join(' '), body = text.filter((x) => !x[1]).map((x) => x[0]).join(' ');
  const low = [], out = [];
  for (const b of root.querySelectorAll('button')) {
    if (!seen(b)) continue;
    const r = b.getBoundingClientRect(), nm = (b.getAttribute('aria-label') || b.textContent).trim().slice(0, 24);
    if (r.width < 43.5 || r.height < 43.5) low.push(`${nm} ${Math.round(r.width)}×${Math.round(r.height)}`);
    if (b.scrollWidth > b.clientWidth + 1.5 && !b.closest('.warstrip__row')) out.push('надпись шире кнопки: ' + nm);
  }
  for (const el of root.querySelectorAll('*')) { const r = el.getBoundingClientRect(); if (seen(el) && (r.left < -1 || r.right > vw + 1) && !el.closest('.warstrip__row, .warbar')) out.push(el.className + ' ' + Math.round(r.right)); }
  const main = root.querySelector('.mcall, .mcry__go, [data-act=muster-again]'), m = main && main.getBoundingClientRect();
  let hit = false; if (m) { const t = document.elementFromPoint(m.left + m.width / 2, m.top + m.height / 2); hit = !!t && (t === main || main.contains(t)); }
  return {
    text: all, words: (all.match(/[\p{L}\p{N}][\p{L}\p{N}’'\-]*/gu) || []).length,
    nums: body.match(/\d+(?:[\s\u00a0\u202f]\d{3})*(?:[.,]\d+)?/g) || [],
    short: (all.match(/(?:Фирд|Тэны|Горож|Ополч)[а-яё]* [А-ЯЁ][а-яё]{0,3}\.|Горож\.|Подр\./g) || []),
    low: [...new Set(low)], tiny: [...new Set(tiny)], out: [...new Set(out)].slice(0, 5), bad: /undefined|NaN|\[object|\bnull\b/.test(all),
    main: m ? { top: Math.round(m.top), bottom: Math.round(m.bottom), whole: m.top >= 0 && m.bottom <= vh && m.left >= 0 && m.right <= vw && hit } : null,
  };
}

async function open(browser, url, V, seed = 867) {
  const ctx = await browser.newContext({ viewport: { width: V.w, height: V.h }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  page.on('console', (m) => { if (m.type() === 'error') { R.errors.push(m.text()); log('ОШИБКА консоли:', m.text()); } });
  page.on('pageerror', (e) => { R.errors.push(e.message); log('ОШИБКА страницы:', e.stack || e.message); });
  await page.addInitScript(() => { try { localStorage.setItem('mk.play.ui.v1', JSON.stringify({ prologue: 1, tut: 1, tour: 1 })); } catch (e) { /* */ } });
  await page.goto(url + '/play/?nosw=1&prologue=0&seed=' + seed);
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
  await page.tap('#btn-start');
  await page.waitForFunction(() => window.MK && MK.st && MK.rp, null, { timeout: 90000 });
  await page.waitForTimeout(1200);
  return { ctx, page };
}
/** Убрать всё, что открывается на старте: пролог, показ экрана, вступление. */
const clear = (page) => page.evaluate(async () => {
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  for (let i = 0; i < 30; i++) {
    const skip = document.querySelector('#prologue [data-pro=skip], #prologue [data-act^="pro-skip"], .tut__card [data-tut=skip]'); if (skip) skip.click();
    if (MK.winOpen) MK.ACT['win-close'](); if (MK.rp) MK.rp.closeAll(); if (MK.sheet) MK.ACT['close-sheet']();
    await wait(80);
    if (i > 4 && !MK.winOpen && !MK.rpOpen && !document.querySelector('#prologue, .tut__card')) break;
  }
  MK.setRunning(false);
  return { pro: !!document.querySelector('#prologue'), tut: !!document.querySelector('.tut__card') };
});

// ── Ведущий с образцом: запросы и приказы о зове отвечает образец, остальное — настоящий мир ─────────────────────────
function patchHost(FX) {
  const copy = (x) => JSON.parse(JSON.stringify(x)), h = MK.host, q0 = h.query.bind(h), s0 = h.submit.bind(h);
  const X = window.__mus = { cmds: [], asks: [], sign: null, war: false, legacy: false, rejectRaise: 0, mine: 0, battle: null };
  h.query = async (v, a) => {
    if (v === 'muster_offer') { X.asks.push(a || {}); if (X.legacy) return q0(v, a); 
      if (a && a.cb) return copy(FX.muster_offer_declare);
      const o = copy(X.threat ? FX.muster_offer_threat : a && a.point === FX.muster_offer_point.point ? FX.muster_offer_point : FX.muster_offer);
      if (X.only) o.options = o.options.filter((x) => x.who === 'all'), delete o.point, delete o.points; // ведущий И1а: ни «Ближних», ни места
      return o;
    }
    if (X.event && (v === 'events' || v === 'rp.event')) {
      const e = FX.events.event;
      if (v === 'events') return [{ instance: e.instance, eventId: 'sample', titleRu: e.title, textRu: 'Образец Вести: союзник просит помощи против общего врага.', options: copy(e.options), defaultOption: 0 }];
      return { instance: e.instance, eventId: 'sample', titleRu: e.title, textRu: 'Образец Вести: союзник просит помощи против общего врага.', kickerRu: 'Весть', actors: [], options: e.options.map((o) => ({ index: o.index, labelRu: o.labelRu, badges: [], marks: [], remembers: [] })) };
    }
    if (v === 'battle_log' && X.battle) return X.battle;
    return q0(v, a);
  };
  h.submit = async (c) => {
    if (['raise_army', 'declare_war', 'choose_event_option', ...(X.threats ? ['raise_local_levy', 'danegeld', 'pay_danegeld', 'move_army'] : [])].includes(c.kind)) {
      X.cmds.push(copy(c));
      if (c.kind === 'raise_army' && X.rejectRaise > 0) { X.rejectRaise--; return { status: 'rejected', reason: 'Пока мир — звать некого' }; }
      return { status: 'queued' };
    }
    return s0(c);
  };
  const f0 = h.forecast.bind(h);
  h.forecast = async (kind, a) => {
    if (kind === 'levy_quote') return X.quote ? copy(FX.levy_quote) : f0(kind, a);
    if (X.threats && kind === 'danegeld2') return { price: 120, affordable: true, truceYears: 1 };
    if (X.threats && kind === 'raid_eta') return { raidArrives: 2, raidLeaves: 11, levyMen: 310, levyDays: 3, raidMen: 480, inTime: true };
    return f0(kind, a);
  };
  // каждое состояние несёт map.me.muster образца; войну и лишние войска рисуем поверх настоящего мира
  const a0 = h.advance.bind(h);
  X.paint = (st) => {
    st = copy(st); st.events = st.events || []; if (X.legacy) return st;
    st.map.me = { ...(st.map.me || {}) }; if (X.sign) st.map.me.muster = copy(X.sign); else delete st.map.me.muster;
    if (X.war) st.hud.atWar = true;
    if (X.calm) { st.hud.atWar = false; st.map.armies = st.map.armies.filter((x) => x.rel === 'mine'); }
    const one = st.map.armies.find((x) => x.rel === 'mine');
    if (X.threats) st.threats = copy(X.threats);
    if (X.peace) { st.hud.atWar = false; st.map.armies = st.map.armies.filter((x) => x.rel === 'mine' || x.host); for (const x of st.map.armies) if (x.host) x.loc = 'cty.orkney'; } // войны нет, на карте — мы и Великое войско вдали
    if (X.notes) { // подписи войск (И2): своему — припас, Великому войску — стан и три отличия
      const [food, host] = FX.map.armies, big = st.map.armies.find((x) => x.host);
      if (one) one.foodRu = food.foodRu; if (big) { big.hostRu = host.hostRu; big.hostNotesRu = copy(host.hostNotesRu); }
    }
    if (one) for (let i = 1; i < X.mine; i++) st.map.armies.push({ ...copy(one), id: 'sample-' + i });
    return st;
  };
  h.advance = async (n) => X.paint(await a0(n));
  X.base = copy(MK.st);
  X.show = (events = []) => { const st = X.paint(X.base); st.events = copy(events); MK.applyState(st); };
}

/** Снимок, осмотр, суд экрана и касание — общие для образца и живой игры. */
function kit(page, V, pre = '') {
  const ev = (f, a) => page.evaluate(f, a), wait = (ms) => page.waitForTimeout(ms);
  const shot = async (name, gray = true) => {
    const f = path.join(SHOTS, `${pre}${name}-${V.w}.png`); await page.screenshot({ path: f, scale: 'css' });
    if (gray) { await ev(() => { document.documentElement.style.filter = 'grayscale(1)'; }); await page.screenshot({ path: path.join(SHOTS, `${pre}${name}-${V.w}-gray.png`), scale: 'css' }); await ev(() => { document.documentElement.style.filter = ''; }); }
  };
  const look = (sel) => ev(inspect, [sel, V.w, V.h]);
  const judge = async (name, sel, budget, opt = {}) => {
    const q = await look(sel); if (q.miss) { check(name + ': есть на экране', false); return q; }
    // окно с кнопкой «Ближних · 1 430 · 14 дней» (И2, 23 §8.1) несёт на два числа больше: предел — numbersNear
    let lim = BUDGET[budget]; if (lim && lim.numbersNear && await ev((x) => !!document.querySelector(x + ' .mnear'), sel)) lim = { ...lim, numbers: lim.numbersNear };
    if (opt.call !== false) check(name + ': кнопка созыва целиком на экране и не закрыта', q.main && q.main.whole, q.main ? `${q.main.top}–${q.main.bottom} из ${V.h}` : 'кнопки нет');
    check(name + ': цели от 44 px, текст от 12 px, за край не выходит', !q.low.length && !q.tiny.length && !q.out.length && !q.bad, [...q.low, ...q.tiny, ...q.out].join('; '));
    if (lim) check(name + ': слов и чисел в пределах', q.words <= lim.max && (!lim.numbers || q.nums.length <= lim.numbers), `слов ${q.words} ≤ ${lim.max}${lim.numbers ? `, чисел ${q.nums.length} ≤ ${lim.numbers} (${q.nums.join('; ')})` : ''}`);
    check(name + ': сокращённых имён нет', !q.short.length, q.short.join(', '));
    return q;
  };
  const tap = async (sel) => { const l = page.locator(sel).filter({ visible: true }).first(); await l.tap({ timeout: 6000 }); await wait(450); };
  return { ev, wait, shot, look, judge, tap };
}

async function sample(browser, url, V) {
  TAG = V.w + '×' + V.h;
  const { ctx, page } = await open(browser, url, V);
  const { ev, wait, shot, look, judge, tap } = kit(page, V);
  const win = async (e) => { await ev((x) => { MK.winClosedAt = -1e9; window.__mus.show([x]); }, e); await page.waitForSelector('#window:not([hidden]) .win', { timeout: 6000 }); await wait(700); };
  const shut = async () => { await ev(() => { for (let i = 0; i < 8 && MK.winOpen; i++) MK.ACT['win-close'](); MK.rp.closeAll(); if (MK.sheet) MK.ACT['close-sheet'](); MK.setRunning(false); }); await wait(450); };
  const last = (kind) => ev((k) => window.__mus.cmds.filter((c) => c.kind === k).pop() || null, kind);
  try {
    const left = await clear(page);
    if (left.pro || left.tut) log('на старте остались', JSON.stringify(left));
    await ev(patchHost, FIX);
    const E = FIX.events, SIGN = FIX.map.me.muster;

    // ── 0. Прежний ведущий: ключей нет ──
    await ev(() => { window.__mus.legacy = true; window.__mus.show(); });
    await win({ ...E.war_declared, muster: undefined });
    let t = await ev(() => document.querySelector('#window').innerText);
    check('ключей нет: прежнее окно «Война!»', /Созвать знамёна/.test(t) && !(await ev(() => !!document.querySelector('.mforce, .wmust, .mcry'))));
    await shut();
    await ev(() => { MK.ACT.declare({ cb: 'x', target: 'cty.gwent' }); }); await page.waitForSelector('.mk-confirm'); await wait(200);
    check('ключей нет: прежний вопрос об объявлении войны', await ev(() => !document.querySelector('.mk-confirm .mforce') && !!document.querySelector('.mk-confirm [data-ok]')));
    await tap('.mk-confirm [data-no]');
    await ev(() => { window.__mus.legacy = false; window.__mus.cmds.length = 0; });

    // ── 1. «Война!» ──
    await ev((s) => { window.__mus.sign = s; window.__mus.war = true; }, SIGN);
    await win(E.war_declared);
    let q = await judge('«Война!»', '#window .win', 'muster_window');
    await shot('voina');
    check('«Война!»: числа обеих сторон и срок; о казне — слова ведущего', ['1 955', '400', '2 655', '25'].every((n) => q.nums.map((x) => x.replace(/[\u00a0\u202f]/g, ' ')).includes(n)) && /Доход покрывает плату/.test(q.text) && !/Казны хватит/.test(q.text), q.nums.join('; '));
    check('«Война!»: чего хотят; слов «30–60» нет', /Чего хотят: стан и дань/.test(q.text) && !/30–60/.test(q.text));
    check('«Война!»: одна главная кнопка', await ev(() => document.querySelectorAll('#window .mk-btn--primary').length) === 1);
    await tap('#window .mmore [data-more]'); await wait(350);
    q = await look('#window .win');
    check('«Война!», «Подробнее» раскрыто: кнопка созыва на экране', q.main.whole && /5,3 зол/.test(q.text), `${q.main.top}–${q.main.bottom}`);
    await shot('voina-podrobnee', false);
    await tap('#window [data-act=win-close]');
    // ── 2. Знак после «Позже» ──
    const signAt = () => ev(() => { const b = document.querySelector('.wmust'); if (!b) return null; const r = b.getBoundingClientRect(), t = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return { l: r.left, r: r.right, w: Math.round(r.width), h: Math.round(r.height), hit: !!t && b.contains(t), text: b.innerText.replace(/\s+/g, ' ') }; });
    const signOk = (s) => s && s.hit && s.l >= 0 && s.r <= V.w && s.w >= 124 && s.h >= 44 && /Созвать 2 655 дома/.test(s.text);
    await wait(400); let s = await signAt();
    check('«Позже»: знак на раскрытой ленте целиком', signOk(s), JSON.stringify(s));
    await shot('znak');
    await judge('лента со знаком', '#warstrip', null, { call: false });
    await ev(() => { window.__mus.mine = 3; window.__mus.show(); }); await wait(300);
    s = await signAt(); const chips = await ev(() => document.querySelectorAll('.warstrip__row .wchip--mine').length);
    check('знак при трёх своих войсках', signOk(s) && chips >= 3, 'своих фишек ' + chips);
    await ev(() => { const r = document.querySelector('.warstrip__row'); r.scrollLeft = 400; }); await wait(150);
    const s2 = await signAt(); check('лента прокручена — знак на месте', signOk(s2) && Math.abs(s2.l - s.l) < 1);
    await shot('znak-tri-voiska', false);
    check('вспышек три, и только в первый день', await ev(() => { const a = getComputedStyle(document.querySelector('.wmust')); return a.animationName === 'none' || a.animationIterationCount === '3'; }));
    await wait(3800); await ev(() => window.__mus.show()); check('знак замер', await ev(() => !document.querySelector('.wmust.is-pulse')));
    await ev(() => { window.__mus.mine = 0; window.__mus.war = false; window.__mus.calm = true; window.__mus.show(); }); await wait(300);
    const strip = await ev(() => document.querySelector('#warstrip').dataset.state);
    s = await signAt(); check('знак на свёрнутой ленте', strip === 'tag' && signOk(s), strip + ' ' + JSON.stringify(s));
    await shot('znak-svernuta');
    // ── 3. Второе касание: знак → «Созвать всех» ──
    await tap('.wmust'); await page.waitForSelector('#window .win--muster'); await wait(600);
    q = await judge('«Созыв»', '#window .win', 'muster_window'); await shot('sozyv', false);
    await tap('#window .mmore [data-more]'); await wait(350); q = await look('#window .win');
    check('«Созыв»: список широв раскрыт, кнопка на экране', q.main.whole, `${q.main.top}–${q.main.bottom}`);
    await shot('sozyv-shiry', false);
    await tap('#window .mcall'); let c = await last('raise_army');
    check('знак → «Созвать»: команда 21 с who: all за два касания', c && c.who === 'all', JSON.stringify(c));
    await shut();

    // ── 4. Прочие окна ──
    await ev(() => { window.__mus.calm = false; window.__mus.war = true; window.__mus.show(); });
    await win(E.war_declared_rumour); q = await judge('«Война!» по молве', '#window .win', 'muster_window');
    check('по молве: числа врага нет, слова есть', /неизвестно/.test(q.text) && !/1.955/.test(q.text)); await shot('voina-molva', false); await shut();
    await win(E.war_declared_vassal); q = await judge('«Война!», мятеж вассала', '#window .win', 'muster_window'); check('мятеж: «Не придут: люди мятежника»', /Не придут: люди мятежника/.test(q.text)); check('казна тает: «Казны хватит на 22 месяца»', /Казны хватит на 22.месяца/.test(q.text)); await shot('voina-myatezh', false); await shut();
    await win(E.enemy_near); await judge('«Враг у границы»', '#window .win', 'muster_window'); await shot('vrag-u-granicy', false); await shut();
    await win({ ...E.enemy_near, army: 'sample-foe-2', muster: { ...E.enemy_near.muster, show: false } }).catch(() => null);
    check('«Враг у границы», предложения нет: «Показать» — главная', await ev(() => { const b = document.querySelector('#window .mk-btn--primary'); return !document.querySelector('#window .mcall') && !!b && b.dataset.act === 'win-show'; })); await shut();
    await win(E.death); q = await judge('смерть правителя', '#window .win', 'muster_window'); check('смерть: «Вам досталась война»', /Вам досталась война с/.test(q.text)); await shot('smert', false); await shut();

    // ── 5. Весть с вариантом вступления ──
    await ev((e) => { window.__mus.event = true; window.__mus.cmds.length = 0; window.__mus.rejectRaise = 1; window.__mus.show([{ kind: 'event', mode: 'pause', instance: e.instance, title: e.title }]); }, E.event);
    await page.waitForSelector('.mjoin', { timeout: 6000 }); await wait(700);
    await page.locator('.mjoin__b').scrollIntoViewIfNeeded(); await wait(300);
    q = await look('.rp-event'); check('Весть: цели от 44 px, текст от 12 px', !q.low.length && !q.tiny.length && !q.bad, [...q.low, ...q.tiny].join('; '));
    check('Весть: слов не больше предела', q.words <= BUDGET.event.max, q.words + ' ≤ ' + BUDGET.event.max);
    await shot('vest-vstupit', false);
    await tap('.mjoin__b'); await wait(500);
    let order = await ev(() => window.__mus.cmds.map((x) => x.kind + (x.who ? ':' + x.who : '')));
    check('«Вступить и созвать всех»: ответ, за ним зов', order.slice(0, 2).join(',') === 'choose_event_option,raise_army:all', order.join(','));
    await ev(() => { window.__mus.event = false; MK.rp.closeAll(); }); await shut();
    await ev(async () => { const st = window.__mus.paint(window.__mus.base); st.date = '0867-12-31'; st.events = []; MK.applyState(st); }); await wait(300);
    order = await ev(() => window.__mus.cmds.map((x) => x.kind));
    check('зов отвергнут до войны — ушёл один раз на следующий день', order.filter((x) => x === 'raise_army').length === 2, order.join(','));
    await ev(() => window.__mus.show());

    // ── 6. «Объявить войну?» ──
    for (const [how, sel] of [['all', '[data-ok]'], ['only', '[data-only]'], ['нет', '[data-no]']]) {
      await ev(() => { window.__mus.cmds.length = 0; window.__mus.asks.length = 0; MK.ACT.declare({ cb: 'Claim', target: 'cty.gwent' }); });
      await page.waitForSelector('.mk-confirm .mforce'); await wait(450);
      if (how === 'all') { q = await judge('«Объявить войну?»', '.mk-confirm .win', 'muster_ask'); await shot('obyavit'); check('вопрос: запрос назвал цель войны', await ev(() => window.__mus.asks.some((a) => a.target === 'cty.gwent'))); check('вопрос: названное число врага — не всё его войско, так и сказано', q.text.includes(FIX.muster_offer_declare.enemy.restRu), q.text.slice(0, 140)); }
      await tap('.mk-confirm ' + sel); c = await last('declare_war');
      check('вопрос, ответ «' + how + '»', how === 'нет' ? !c : c && (how === 'all' ? c.muster === 'all' : c.muster === undefined), JSON.stringify(c));
    }
    await shut(); await ev(() => document.querySelectorAll('#toasts .toast').forEach((x) => x.remove()));

    // ── 7. Весть с кнопкой ──
    await ev((e) => { window.__calm.flush(); window.__mus.cmds.length = 0; window.__mus.show([e]); }, E.occupied);
    await page.waitForSelector('#musternote', { timeout: 15000 }); await wait(500);
    await judge('весть с кнопкой', '#musternote', 'muster_note'); await shot('vest');
    const t0 = Date.now();
    for (const [i, x] of [['built', 'Стройка завершена', 'Мельница — Винчестер'], ['peace', 'Мир', 'Соседи помирились'], ['occupied', 'Осада', 'Осаждён другой край']].entries()) { await ev((y) => window.__mus.show([y]), { kind: x[0], mode: 'toast', title: x[1], text: x[2] + ' ' + i, county: 'cty.winchester' }); await wait(1500); }
    check('другая угроза видна рядом, весть на месте', await ev(() => { const n = document.querySelector('#musternote'), o = [...document.querySelectorAll('#toasts .toast')].find((x) => /Осаждён/.test(x.textContent)); if (!n || !o) return false; const a = n.getBoundingClientRect(), b = o.getBoundingClientRect(); return b.height > 0 && (b.bottom <= a.top + 1 || b.top >= a.bottom - 1); }));
    await wait(Math.max(0, 31000 - (Date.now() - t0)));
    q = await look('#musternote'); check('весть видна через 30 секунд и после трёх новых вестей', !q.miss && q.main.whole, Math.round((Date.now() - t0) / 1000) + ' с');
    check('прочие вести не пропали: они в «Последних вестях»', await ev(() => ['Мельница', 'помирились', 'Осаждён'].every((w) => window.__calm.feed().some((r) => r.text.includes(w)) || window.__calm.state().groups.length > 0 && w === 'Мельница')));
    await ev((e) => window.__mus.show([e]), E.occupied_again); await page.waitForFunction(() => /занят|занял/.test((document.querySelector('#musternote') || {}).textContent || ''), null, { timeout: 15000 }).catch(() => null);
    check('новая весть с кнопкой сменила старую; на экране одна', await ev(() => document.querySelectorAll('.mcry').length === 1 && /Созвать подмогу/.test(document.querySelector('.mcry').textContent)));
    // над столом боя — значок
    await ev(() => MK.ACT['line-trial']()); await page.waitForSelector('#window .ln .ln-main', { timeout: 20000 }); await wait(1200);
    const ic = await ev(() => { const n = document.querySelector('#musternote'), r = n.getBoundingClientRect(); const at = document.elementFromPoint(r.left + 10, r.top + 10); return { w: Math.round(r.width), h: Math.round(r.height), btn: !!n.querySelector('.mcry__go').getClientRects().length, through: !!at && !n.contains(at) }; });
    check('над столом боя — значок, касаний не перехватывает', ic.w <= 24 && ic.h <= 24 && ic.w > 0 && !ic.btn && ic.through, JSON.stringify(ic)); await shot('vest-nad-stolom', false);
    // Итог проигранного боя: настоящий проигранный бой песочницы, к которому ведущий приложил musterAgain
    const lost = await ev(async () => {
      for (let seed = 1; seed < 60; seed++) {
        let b = await MK.host.query('sandbox_battle', { tale: 'trial', seed });
        b = await MK.host.query('sandbox_order', { state: b.state, auto: true });
        for (let i = 0; i < 12 && !b.decided; i++) b = await MK.host.query('sandbox_order', { state: b.state, round: b.round, order: 'retreat' }).then((x) => (x.decided ? x : MK.host.query('sandbox_order', { state: b.state, round: b.round, order: 'auto' })));
        if (b.decided && b.report && !b.report.won) { window.__mus.battle = { ...b, id: 9001 }; return seed; }
      }
      return 0;
    });
    await shut();
    await wait(300); check('стол закрыт — весть раскрылась', await ev(() => { const g = document.querySelector('#musternote .mcry__go'); return !!g && g.getBoundingClientRect().height >= 44; }));
    if (check('итог боя: есть проигранный бой для проверки', lost, 'сид ' + lost)) {
      await ev((e) => window.__mus.show([{ ...e, battle: 9001, logFrom: 9001, title: 'Битва' }]), E.battle_report);
      await page.waitForSelector('#window .mrep', { timeout: 15000 }).catch(() => null); await wait(700);
      await judge('итог боя', '#window .ln', null); await shot('itog', false);
      check('итог: главная кнопка — «Созвать подмогу», «Дальше» рядом', await ev(() => { const p = [...document.querySelectorAll('#window .ln .mk-btn--primary')]; return p.length === 1 && /Созвать подмогу/.test(p[0].textContent) && !!document.querySelector('#window .ln [data-ln=leave].mk-btn'); }));
      await ev(() => { window.__mus.cmds.length = 0; }); await tap('#window .mrep button'); await wait(500);
      c = await last('raise_army'); check('итог: «Созвать подмогу» — команда 21', c && c.who === 'all' && !(await ev(() => MK.winOpen)), JSON.stringify(c));
      await shut();
    }
    // касание кнопки, крестик, смерть предложения
    await ev((e) => { const n = document.querySelector('#musternote'); if (n) n.remove(); window.__mus.cmds.length = 0; window.__calm.flush(); window.__mus.show([e]); }, E.occupied); await page.waitForSelector('#musternote', { timeout: 15000 }); await wait(400);
    await tap('#musternote .mcry__go'); c = await last('raise_army');
    check('весть: одно касание — зов, весть ушла', c && c.who === 'all' && !(await ev(() => !!document.querySelector('#musternote'))), JSON.stringify(c));
    await ev((e) => { window.__calm.flush(); window.__mus.show([e]); }, E.occupied_again); await page.waitForSelector('#musternote', { timeout: 15000 });
    await ev(() => { window.__mus.sign = { show: false }; window.__mus.show(); }); await wait(200);
    check('предложение умерло — ушли и весть, и знак', await ev(() => !document.querySelector('#musternote, .wmust')));
    await ev((s) => { window.__mus.sign = s; window.__mus.show(); }, SIGN);
    await ev((e) => { window.__calm.flush(); window.__mus.show([e]); }, E.occupied); await page.waitForSelector('#musternote', { timeout: 15000 }); await wait(300);
    await tap('.mcry__x'); check('крестик закрывает весть, знак остаётся', await ev(() => !document.querySelector('#musternote') && !!document.querySelector('.wmust')));

    await i2({ page, V, ev, wait, shot, look, judge, tap, win, shut, last, signAt, signOk });
  } catch (e) { check('проверка прошла до конца', false, e.message.split('\n')[0]); console.error(e); await shot('sboi', false).catch(() => null); }
  await ctx.close();
}

/** И2 (23 §9): «Ближних · N», место сбора, знак на угрозу без войны, фирд края на слух, окно набега по best, подписи войск. */
async function i2({ page, V, ev, wait, shot, look, judge, tap, win, shut, last, signAt, signOk }) {
  const E = FIX.events, set = (o) => ev((x) => { Object.assign(window.__mus, x); window.__mus.cmds.length = 0; }, o);
  const btnText = (sel) => ev((q) => { const b = document.querySelector(q); return b ? b.textContent.replace(/[\u00a0\u202f]/g, ' ') : ''; }, sel);
  const wins = () => ev(() => [...document.querySelectorAll('#window .win, .mk-confirm, .rp-layer')].filter((x) => x.getClientRects().length).length);
  await shut(); await set({ war: true, calm: false, only: false }); await ev(() => { window.__calm.flush(); document.querySelectorAll('#musternote, #toasts .toast').forEach((x) => x.remove()); });
  // «Ближних» и место сбора в окне «Война!»
  await win(E.war_declared);
  let q = await judge('И2 «Война!» с выбором', '#window .win', 'muster_window'), c;
  check('И2: вторая кнопка «Ближних · 1 430 · 14 дней»', /Ближних · 1 430.*14 дней/.test(await btnText('#window .mnear')), await btnText('#window .mnear'));
  check('И2: «Ближних» целиком на экране', await ev((h) => { const r = document.querySelector('#window .mnear').getBoundingClientRect(), t = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return r.top >= 0 && r.bottom <= h && !!t && !!t.closest('.mnear'); }, V.h));
  // место сбора в окне «Война!» лежит под «Подробнее»: окно держит норму слов (text-budget.json), место по умолчанию годное
  const placeIn = () => ev(() => { const p = document.querySelector('#window .mmore .mplace [data-more], #window .mmore .mplace1'); return p ? { text: p.textContent.replace(/\s+/g, ' '), seen: p.getClientRects().length > 0 } : null; });
  c = await placeIn();
  check('И2: место сбора — под «Подробнее», по умолчанию Винчестер; на виду его нет', c && /Место сбора: Винчестер/.test(c.text) && !c.seen && !/Место сбора|Уилтон/.test(q.text), JSON.stringify(c));
  check('И2: когда выступят — строкой ведущего', /Выступят не раньше 21 ноября/.test(q.text));
  await tap('#window .mnear'); c = await last('raise_army');
  check('И2: «Ближних» — команда 21 с who: near, место по умолчанию не названо', c && c.who === 'near' && c.point === undefined, JSON.stringify(c)); await shut();
  await set({}); await win(E.war_declared);
  await tap('#window .mmore [data-more]'); await wait(350);
  c = await placeIn(); q = await look('#window .win');
  check('И2: «Подробнее» раскрыто — место сбора одной строкой, список закрыт, кнопка созыва на экране', c && c.seen && /Место сбора: Винчестер/.test(q.text) && !/Уилтон/.test(q.text) && q.main && q.main.whole, q.main ? `${q.main.top}–${q.main.bottom}` : '');
  await tap('#window .mplace [data-more]'); await wait(400);
  const pts = await ev(() => [...document.querySelectorAll('#window .mpoint')].map((b) => ({ t: b.textContent, off: b.disabled, on: b.getAttribute('aria-pressed') === 'true', h: b.getBoundingClientRect().height })));
  check('И2: список мест раскрылся под строкой, окно одно', pts.length === 4 && pts.every((p) => p.h >= 44) && pts[0].on && (await wins()) === 1, pts.map((p) => p.t.slice(0, 12)).join('; '));
  check('И2: где враг — место закрыто, причина словами', pts.some((p) => p.off && /стоит враг/.test(p.t)));
  q = await look('#window .win'); check('И2: список открыт — кнопка созыва на экране, цели и текст в норме', q.main && q.main.whole && !q.low.length && !q.tiny.length && !q.out.length && !q.bad, [...q.low, ...q.tiny, ...q.out].join('; '));
  await shot('i2-mesto-spisok', false);
  await tap('#window .mpoint[data-county="cty.wilton"]'); await wait(300);
  q = await look('#window .win');
  check('И2: место выбрано — строка (она на виду: «Подробнее» осталось раскрытым), сроки и «Ближних» по ответу ведущего; окно то же', /Место сбора: Уилтон/.test(q.text) && /21 день/.test(q.text.replace(/[\u00a0\u202f]/g, ' ')) && /1 610/.test(await btnText('#window .mnear')) && (await wins()) === 1, await btnText('#window .mcall'));
  check('И2: запрос назвал место', await ev(() => window.__mus.asks.some((a) => a.point === 'cty.wilton')));
  await shot('i2-mesto-vybrano');
  await tap('#window .mcall'); c = await last('raise_army');
  check('И2: зов с местом — команда 21 с point', c && c.who === 'all' && c.point === 'cty.wilton', JSON.stringify(c)); await shut();
  // ведущий И1а: near и мест нет
  await set({ only: true }); await ev((e) => { window.__e = JSON.parse(JSON.stringify(e)); window.__e.muster.options = window.__e.muster.options.filter((x) => x.who === 'all'); }, E.war_declared);
  await win(await ev(() => window.__e)); check('И2: ведущий без новых ключей — окно как в И1а', await ev(() => !!document.querySelector('#window .mcall') && !document.querySelector('#window :is(.mnear, .mplace, .mplace1)'))); await shut();
  await set({ only: false });
  // Повод «Великое войско рядом»: войны нет, оно дальше четырёх переходов
  await ev(() => { window.__mus.war = false; window.__mus.peace = true; window.__mus.threat = true; window.__mus.notes = true; window.__mus.sign = { ...window.__mus.sign, show: true, causeRu: 'Великое войско рядом', pulse: false }; window.__mus.show(); }); await wait(400);
  const strip = await ev(() => ({ s: document.querySelector('#warstrip').dataset.state, host: MK.st.map.armies.some((a) => a.host) }));
  let s = await signAt(); check('И2: знак на угрозу вне войны и дальше четырёх переходов', strip.s === 'tag' && strip.host && signOk(s), JSON.stringify({ ...strip, ...s })); await shot('i2-znak-ugroza');
  await tap('.wmust'); await page.waitForSelector('#window .win--muster'); await wait(500);
  q = await judge('И2 «Созыв» по угрозе', '#window .win', 'muster_window'); check('И2: «Созыв» без войны называет Повод', /Великое войско рядом/.test(q.text) && !!(await btnText('#window .mnear'))); await shot('i2-sozyv-ugroza', false); await shut();
  // «Слух» с кнопкой фирда края
  const th = FIX.threats[0], rum = { ...th, stage: 'Rumor', stageRu: 'Слух' };
  await set({ peace: false, war: true, threat: false, quote: true, threats: [rum] }); await ev((e) => { window.__calm.flush(); window.__mus.show([e]); }, E.raid_rumor);
  await page.waitForSelector('#musternote', { timeout: 15000 }); await wait(400);
  q = await judge('И2 «Слух» с кнопкой', '#musternote', 'muster_note'); check('И2: «Слух» — «Поднять фирд края · успеет»', /Поднять фирд края · успеет/.test(q.text), q.text); await shot('i2-sluh');
  await tap('#musternote .mcry__go'); c = await last('raise_local_levy'); check('И2: «Слух», касание — фирд края того шира', c && c.county === 'cty.chichester' && !(await ev(() => !!document.querySelector('#musternote'))), JSON.stringify(c));
  await ev((e) => { window.__calm.flush(); window.__mus.show([e]); }, E.raid_rumor); await page.waitForSelector('#musternote', { timeout: 15000 });
  await ev((t) => { window.__mus.threats = [t]; window.__mus.show(); }, th); await wait(200); check('И2: слух сбылся — весть ушла', await ev(() => !document.querySelector('#musternote')));
  // окно набега: главная кнопка — по best
  const MAIN = { levy: /^Поднять фирд края · 310.*3 дня/, intercept: /^Перехватить войском/, pay: /^Откупиться: 120 зол/, let: /^Пусть грабят/ };
  for (const best of Object.keys(MAIN)) {
    await ev((t) => { window.__mus.threats = [t]; }, { ...th, best }); await win({ ...E.raid, best });
    const b = await ev(() => ({ all: document.querySelectorAll('#window .win__actions button').length, prim: [...document.querySelectorAll('#window .mk-btn--primary')].map((x) => x.textContent.trim().replace(/[\u00a0\u202f]/g, ' ')), first: document.querySelector('#window .win__actions button').classList.contains('mk-btn--primary'), r: document.querySelector('#window .mk-btn--primary').getBoundingClientRect().bottom }));
    check(`И2 набег, best ${best}: главная одна, первая и на экране; ответов не больше четырёх`, b.prim.length === 1 && b.first && b.all <= 4 && MAIN[best].test(b.prim[0]) && b.r <= V.h, `${b.prim.join(' | ')} · всего ${b.all}, низ ${Math.round(b.r)}`);
    if (best === 'levy') { q = await judge('И2 набег', '#window .win', 'window_choice', { call: false }); check('И2 набег: «Знамёна можно созвать и после»; спора о сроке нет', /Знамёна можно созвать и после/.test(q.text) && !/Не успеете|Успеете/.test(q.text)); }
    await shot('i2-nabeg-' + best, false); await shut();
  }
  await ev((t) => { window.__mus.threats = [t]; }, { ...th, best: undefined, levy: undefined, afterRu: undefined }); await win({ ...E.raid, best: undefined, levy: undefined });
  check('И2 набег, ведущий без best: прежнее окно', await ev(() => !!document.querySelector('#window .verdict') && !!document.querySelector('#window [data-act=levy]'))); await shut();
  // подписи: лента, лист врага, своя карточка
  await set({ threats: null, quote: false, notes: true }); await ev(() => window.__mus.show()); await wait(400);
  const hostId = await ev(() => (MK.st.map.armies.find((a) => a.host) || {}).id), mineId = await ev(() => MK.st.map.armies.find((a) => a.rel === 'mine').id);
  q = await ev(() => { const x = document.querySelector('.wchip__host'); if (!x) return null; const r = x.getBoundingClientRect(), p = x.closest('.wchip').getBoundingClientRect(); return { t: x.textContent, h: r.height, cut: r.height > 27, inside: r.bottom <= p.bottom + 1 && r.top >= p.top, px: parseFloat(getComputedStyle(x).fontSize) }; });
  check('И2: фишка Великого войска с подписью стана целиком', q && /выступит не раньше 21 ноября/.test(q.t) && !q.cut && q.inside && q.px >= 12, JSON.stringify(q));
  await ev(() => { const x = document.querySelector('.wchip--host'); if (x) x.scrollIntoView({ inline: 'center' }); }); await wait(200); await shot('i2-lenta');
  for (const [name, id, sel, re] of [['lager-vraga', hostId, '.whost', /90 дней[\s\S]*добычей[\s\S]*летописи/], ['svoyo-voisko', mineId, '#armycard .armycard__food', /Свой припас — ещё 5 дней/]]) {
    if (id === mineId) await ev((i) => MK.ACT['war-chip']({ army: i }), id); else { await ev((i) => MK.openSheet('army', i), id); await page.waitForSelector('#sheet:not([hidden])'); }
    await wait(900);
    const t = await ev((x) => [...document.querySelectorAll(x)].map((n) => n.innerText).join(' '), sel);
    check(`И2: строки ведущего на экране (${name})`, re.test(t), t.slice(0, 120));
    await ev((x) => { const n = document.querySelector(x); if (n) n.scrollIntoView({ block: 'center' }); }, sel); await wait(200); await shot('i2-' + name, false); await shut();
  }
}

// ── Живой ведущий: настоящая партия, ничего не подменено ────────────────────────────────────────────────────────────
/** В странице: запись событий, приказов и ответов о зове; быстрые дни ведущего; шаг дней самой страницей. */
function installLive() {
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  const h = MK.host, a0 = h.advance.bind(h), s0 = h.submit.bind(h), q0 = h.query.bind(h);
  const L = window.__live = { events: [], cmds: [], asks: [], closed: [] };
  h.advance = async (n) => { const st = await a0(n); for (const e of st.events || []) L.events.push({ ...e, rounds: undefined, sides: undefined, cols: undefined, at: st.date }); return st; };
  h.submit = async (c) => { const r = await s0(c); L.cmds.push({ ...c, status: r && r.status, reason: (r && r.reason) || null, at: MK.st && MK.st.date }); return r; };
  h.query = async (v, a) => { const r = await q0(v, a); if (v === 'muster_offer') L.asks.push({ args: a || {}, answer: r }); return r; };
  const answer = async (e) => { const c = (await q0('events', {})).find((x) => x.instance === e.instance); await s0({ kind: 'choose_event_option', instance: e.instance, option: (c && c.defaultOption) || 0 }); };
  // Быстрые дни: мир идёт шагом ведущего, Вести получают ответ по умолчанию. День, которого ждём, страница получает целиком и
  // показывает сама: объявили войну (war), Весть с вариантом вступления (join), слух о набеге, на который ведущий советует
  // фирд края (rumor), Повод без войны (threat). by — шаг в днях: слух и Повод живут считаные дни.
  L.ff = async (o) => {
    let st = MK.st, days = 0;
    const by = o.by || 10;
    while (days < (o.max || 3000) && !st.gameOver && !(o.until && st.date >= o.until)) {
      st = await h.advance(o.until ? Math.max(1, Math.min(by, Math.round((Date.parse(o.until) - Date.parse(st.date)) / 864e5))) : by); days += st.days;
      const evs = st.events || [], m = (st.map.me || {}).muster;
      if ((o.war && evs.some((e) => e.kind === 'war_declared')) || (o.join && evs.some((e) => e.kind === 'event' && (e.options || []).some((x) => x.musterOptionRu)))
        || (o.rumor && evs.some((e) => e.kind === 'raid_rumor' && e.best === 'levy')) || (o.threat && m && m.show && !st.hud.atWar)) { MK.applyState(st); return { hit: true, date: st.date, days }; }
      for (const e of evs) if (e.kind === 'event') await answer(e);
    }
    MK.applyState({ ...st, events: [], rpToasts: [] });
    return { hit: false, date: st.date, days };
  };
  const kind = () => (MK.rpEventPage ? 'event' : MK.winOpen ? document.querySelector('#window').dataset.kind || (MK.winCur && MK.winCur.kind) : MK.rpOpen ? 'rp' : null);
  L.kind = kind;
  /** Страница досчитала день и дорисовала окно. */
  L.idle = async () => {
    for (let i = 0, calm = 0; i < 160 && calm < 3; i++) {
      await wait(50);
      const busy = MK.pending || MK.submitting || (MK.windows.length && !MK.winOpen) || (MK.winOpen && !MK.rpEventPage && document.querySelector('#window').hidden);
      calm = busy ? 0 : calm + 1;
    }
  };
  /**
   * Дни идут шагом самой страницы (тот же путь, что у часов), пока не встанет нужное: окно вида из want, 'note' — весть с
   * кнопкой, 'sign' — знак на ленте. Чужие окна решаются первым ответом, как у автоигры; свиток мира — отказом.
   * maxDays: 0 — дни не идут: только разобрать окна, которые уже пришли (под Вестью не видно ни ленты, ни знака).
   */
  L.step = async (want, maxDays, until) => {
    const hit = () => { const k = kind(); return !k && until && until() ? 'until' : want.includes(k) ? k : want.includes('note') && !k && document.querySelector('#musternote .mcry__go') ? 'note' : want.includes('sign') && !k && document.querySelector('.wmust') ? 'sign' : null; };
    for (let d = 0; d <= maxDays; d++) {
      for (let i = 0; i < 12; i++) {
        await L.idle();
        const got = hit(); if (got) return { got, days: d, date: MK.st.date };
        const k = kind(); if (!k) break;
        L.closed.push(MK.st.date + ' ' + k);
        const no = k === 'offer' && document.querySelector('#window [data-act=respond][data-accept="0"]');
        if (k === 'rp') MK.rp.closeAll(); else if (no) no.click(); else await MK.resolveNow();
        await wait(300);
      }
      if (d === maxDays || MK.st.gameOver) break;
      if (MK.running) MK.setRunning(false);
      await MK.applyNowWar();
    }
    return { got: null, days: maxDays, date: MK.st.date };
  };
  L.mine = () => MK.st.map.armies.filter((a) => a.rel === 'mine').map((a) => ({ id: a.id, men: a.men, state: a.state, loc: a.loc, order: a.order, label: a.label, total: a.mustering ? a.mustering.total : null, readyIn: a.mustering ? a.mustering.readyIn : null, foodRu: a.foodRu || null }));
  L.sign = () => { const b = document.querySelector('.wmust'); if (!b) return null; const r = b.getBoundingClientRect(), t = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2), me = document.querySelector('.wme'); return { l: r.left, r: r.right, w: Math.round(r.width), h: Math.round(r.height), hit: !!t && b.contains(t), text: b.innerText.replace(/\s+/g, ' '), afterMe: !!me && b.previousElementSibling === me, pulse: b.classList.contains('is-pulse'), strip: document.querySelector('#warstrip').dataset.state, chips: document.querySelectorAll('.warstrip__row .wchip--mine').length }; };
}

/** Ключи образца и ответа ведущего: чего нет и что лишнее (вглубь; null с любой стороны дальше не сравнивается). */
function keysDiff(sample, real, at = '') {
  if (sample == null || real == null || typeof sample !== 'object' || typeof real !== 'object') return [];
  if (Array.isArray(sample) || Array.isArray(real)) return Array.isArray(sample) && Array.isArray(real) && sample.length && real.length ? keysDiff(sample[0], real[0], at + '[].') : [];
  const out = [];
  for (const k of Object.keys(sample)) if (!(k in real)) out.push('у ведущего нет ' + at + k);
  for (const k of Object.keys(real)) if (!(k in sample)) out.push('в образце нет ' + at + k);
  for (const k of Object.keys(sample)) if (k in real) out.push(...keysDiff(sample[k], real[k], at + k + '.'));
  return out;
}
const sameKeys = (name, sample, real) => { const d = real ? keysDiff(sample, real) : ['ведущий не прислал']; return check('ключи как в образце: ' + name, !d.length, d.slice(0, 6).join('; ')); };
/** Событие, войско и угроза несут и прежние ключи, которых образец зова не повторяет: здесь — каждый ключ образца есть у ведущего. */
const hasKeys = (name, sample, real) => { const d = real ? Object.keys(sample).filter((k) => !(k in real)) : ['ведущий не прислал']; return check('ключи образца есть у ведущего: ' + name, !d.length, d.join('; ')); };
const digits = (t) => String(t).replace(/[\s\u00a0\u202f]/g, '');
const sum = (list, f) => list.reduce((a, x) => a + (f(x) || 0), 0);
/** Текст экрана и строка ведущего: неразрывные пробелы и переносы — не различие. */
const flat = (t) => String(t == null ? '' : t).replace(/\s+/g, ' ').trim();
const ruOnly = (t) => !!t && /[а-яё]/i.test(t) && !/[a-z]{3,}/i.test(t);
const optOf = (o, who) => ((o && o.options) || []).find((x) => x.who === who) || null;

/**
 * Сцена живёт на настоящей партии, а мир меняется с каждой правкой правил: зерно, на котором война приходила зимой, завтра
 * приведёт её весной. Поэтому у сцены — список зёрен и условие (need): не сошлось — берём следующее зерно, и проверки
 * неудачного прогона не считаются ни за, ни против. Не подошло ни одно — сцена НЕ сыграна, и это провал с числом пропущенных
 * проверок. least — сколько проверок даёт сцена целиком, без необязательных: оборвалась раньше — тоже провал с числом.
 */
const SCENES = {
  declare: { seeds: [867], least: 13 }, join: { seeds: [867, 868, 869], least: 8 },
  later: { seeds: [869, 870, 874, 881, 884, 877], least: 29 }, call: { seeds: [869, 870, 874, 868, 881, 884, 871], least: 39 },
  one: { seeds: [879, 872, 876, 868], least: 20 }, near: { seeds: [869, 870, 874, 867], least: 25 }, point: { seeds: [869, 870, 874, 867], least: 23 },
  raid: { seeds: [869, 870, 868, 874, 872], least: 32 }, threat: { seeds: [867, 869, 870, 874], least: 12 },
};
class Miss extends Error {}
const need = (ok, why) => { if (!ok) throw new Miss(why); };
async function liveGame(browser, url, V, name, body) {
  const S = SCENES[name], only = Number(arg('seed', 0)), seeds = only ? [only] : S.seeds;
  TAG = `живой ${V.w}×${V.h} ${name}:`;
  for (const seed of seeds) {
    const mark = R.checks.length, got = await liveSeed(browser, url, V, name, body, seed);
    if (got !== true) { R.checks.length = mark; log(TAG, `зерно ${seed} не подходит (${got}) — берём следующее`); continue; }
    const n = R.checks.length - mark;
    if (n < S.least) check('сцена сыграна до конца', false, `зерно ${seed}: проверок ${n} из ${S.least}, не сыграно ${S.least - n}`);
    return;
  }
  check('сцена сыграна', false, `не подошло ни одно зерно (${seeds.join(', ')}): не сыграно проверок — ${S.least}`);
}
async function liveSeed(browser, url, V, name, body, seed) {
  const t0 = Date.now(), { ctx, page } = await open(browser, url, V, seed), K = kit(page, V, 'zhivoy-');
  let result = true;
  try {
    const left = await clear(page);
    if (left.pro || left.tut) log('на старте остались', JSON.stringify(left));
    await K.ev(installLive);
    await body({ ...K, page, V,
      live: (f, a) => K.ev(f, a),
      idle: () => K.ev(() => window.__live.idle()),
      // чужие окна этого дня (Весть, свиток) — ответом по умолчанию; дни не идут
      settle: async () => { await K.ev(() => window.__live.step([], 0)); await K.wait(250); },
      mine: () => K.ev(() => window.__live.mine()),
      sign: () => K.ev(() => window.__live.sign()),
      cmd: (kind) => K.ev((k) => window.__live.cmds.filter((c) => c.kind === k).pop() || null, kind),
      refused: () => K.ev(() => window.__live.events.filter((e) => e.kind === 'command').map((e) => e.text || e.title)),
    });
  } catch (e) { if (e instanceof Miss) result = e.message; else { check('прогон прошёл до конца', false, e.message.split('\n')[0]); console.error(e); await K.shot('sboi-' + name, false).catch(() => null); } }
  log(TAG, 'закрыто попутно:', (await K.ev(() => window.__live ? window.__live.closed.join(', ') : '').catch(() => '')) || 'ничего', `· зерно ${seed} · ${Math.round((Date.now() - t0) / 1000)} с`);
  await ctx.close();
  return result;
}
const signOk = (s, V, men) => !!s && s.hit && s.l >= 0 && s.r <= V.w && s.w >= 124 && s.h >= 44 && s.afterMe && digits(s.text).includes('Созвать' + men + 'дома');
/** Станы после зова — войска в сборе. Двор, что уже был в поле, встаёт в один из них со своими людьми. */
const camps = (armies) => armies.filter((a) => a.state === 'Mustering' && a.total);
const menOf = (armies) => sum(armies, (a) => (a.total != null ? a.total : a.men));
/** Собирается ровно столько, сколько обещала кнопка: все свои войска после зова = были в поле + обещанные. */
const gathers = (after, before, men) => camps(after).length >= 1 && menOf(after) === menOf(before) + men;
const campsRu = (after, before, men) => `станов ${camps(after).length}: ${camps(after).map((a) => `${a.label} ${a.total} (${a.loc}, через ${a.readyIn} дн.)`).join('; ')}; всего ${menOf(after)} = в поле было ${menOf(before)} + созвано ${men}`;
/** Одно место сбора (23 §2.5): все станы зова стоят в одном краю — в том, что назвал ведущий. */
const onePlace = (armies, county) => camps(armies).length >= 1 && camps(armies).every((a) => a.loc === county);
const armiesRu = (armies) => armies.map((a) => `${a.label} (${a.loc}${a.state === 'Mustering' ? ', в сборе' : ''})`).join('; ');

// ── declare: мы объявляем войну сами (23 §2.2, строка 2; §8.2) ──
async function flowDeclare(G) {
  const { ev, wait, shot, judge, tap, page, idle, mine, cmd } = G;
  const d = await ev(async () => { for (const c of MK.static.counties) { const q = await MK.host.query('county', { id: c.id }).catch(() => null); const ok = q && (q.declare || []).find((x) => x.ok); if (ok) return { county: c.id, cb: ok.cb, target: ok.target, who: ok.defender, name: q.name }; } return null; });
  if (!check('в первый день есть кому объявить войну', d, d ? `${d.name}: ${d.cb}, противник ${d.who}` : '')) return;
  await ev((id) => MK.openSheet('county', id, 'war'), d.county);
  await page.waitForSelector('#sheet-body [data-act=declare]', { timeout: 8000 }); await wait(400);
  await tap('#sheet-body [data-act=declare]');
  await page.waitForSelector('.mk-confirm .mforce', { timeout: 8000 }); await wait(450);
  const ask = await ev(() => window.__live.asks.filter((a) => a.args.cb).pop() || null), o = ask && ask.answer, x = o && (o.options || [])[0];
  if (!check('вопрос спросил ведущего о цели войны', ask && ask.args.target === d.target && x, JSON.stringify(ask && ask.args))) return;
  sameKeys('muster_offer {cb, target}', FIX.muster_offer_declare, o);
  const q = await judge('«Объявить войну?»', '.mk-confirm .win', 'muster_ask'); await shot('obyavit', false);
  const foe = o.enemy || {};
  check('вопрос: враг назван, его силы — числом или словами ведущего', q.text.includes('Враг — ' + foe.nameRu) && (foe.known !== false && foe.men != null ? digits(q.text).includes('Уних' + foe.men) : q.text.includes(foe.menTextRu)), q.text.slice(0, 120));
  check('вопрос: наши силы, срок и цена — числа и слова ведущего', [o.home.men, x.lastDays, x.monthsAffordable].filter((n) => n != null).every((n) => q.nums.map(digits).includes(String(n))) && (!x.purseRu || q.text.includes(x.purseRu)), q.nums.join('; '));
  if (foe.restRu) check('вопрос: ополчение врага ещё дома — сказано словами, без числа', q.text.includes(foe.restRu) && !/\d/.test(foe.restRu), foe.restRu);
  check('вопрос: три ответа, главный — «Объявить и созвать всех»', await ev(() => { const b = [...document.querySelectorAll('.mk-confirm button')]; return b.length === 3 && /Объявить и созвать всех/.test(b[0].textContent) && b[0].classList.contains('mk-btn--primary') && /Только объявить/.test(b[1].textContent) && /Отмена/.test(b[2].textContent); }));
  check('вопрос: зов один — «всех»; «Ближних» и мест сбора в нём нет', !optOf(o, 'near') && !o.points && await ev(() => !document.querySelector('.mk-confirm :is(.mnear, .mplace, .mplace1)')));
  const was = await mine();
  await tap('.mk-confirm [data-ok]'); await idle(); await wait(400);
  const c = await cmd('declare_war');
  check('«Объявить и созвать всех»: одна команда 20 с muster: all, принята', c && c.muster === 'all' && c.cb === d.cb && c.status === 'queued', JSON.stringify(c));
  const st = await ev(() => ({ war: MK.st.hud.atWar, sign: !!document.querySelector('.wmust'), date: MK.st.date, toast: [...document.querySelectorAll('#toasts .toast')].map((t) => t.textContent).join(' | ') })), A = await mine();
  check('война идёт, войско собирается: людей — как на кнопке', st.war && gathers(A, was, x.men), st.date + ': ' + campsRu(A, was, x.men));
  check('отказов нет; весть «Война объявлена, знамёна созваны»', !(await G.refused()).length && /знамёна созваны/.test(st.toast), st.toast);
  await shot('obyavit-posle', false);
}

// ── join: Весть двора зовёт в войну (строка 4) ──
async function flowJoin(G) {
  const { ev, wait, shot, look, tap, page, idle, mine } = G;
  const r = await ev(() => window.__live.ff({ join: true, max: 900 }));
  need(r.hit, 'Весть с вариантом вступления не пришла'); check('Весть с вариантом вступления пришла сама', true, `${r.date}, дней ${r.days}`);
  await page.waitForSelector('.mjoin__b', { timeout: 15000 }); await wait(700);
  const e = await ev(() => window.__live.events.filter((x) => x.kind === 'event' && x.options).pop()), opt = e.options.find((x) => x.musterOptionRu), x = opt.muster.options[0];
  sameKeys('вариант Вести', FIX.events.event.options[0], opt);
  await page.locator('.mjoin__b').scrollIntoViewIfNeeded(); await wait(300);
  const q = await look('.rp-event'), b = await ev(() => { const el = document.querySelector('.mjoin__b'), r0 = el.getBoundingClientRect(), was = el.closest('.mjoin').previousElementSibling; return { text: el.innerText.replace(/\s+/g, ' '), h: Math.round(r0.height), under: !!was && was.classList.contains('rp-opt'), option: was ? was.innerText.replace(/\s+/g, ' ').slice(0, 60) : '' }; });
  check(`Весть «${e.title}»: под вариантом вступления второй ответ с людьми и сроком`, b.under && b.text.includes(opt.musterOptionRu) && [x.men, x.lastDays].every((n) => digits(b.text).includes(String(n))), b.text + ' ← ' + b.option);
  check('Весть: цели от 44 px, текст от 12 px', !q.low.length && !q.tiny.length && !q.bad && b.h >= 44, [...q.low, ...q.tiny].join('; '));
  check('Весть: слов не больше предела', q.words <= BUDGET.event.max, q.words + ' ≤ ' + BUDGET.event.max);
  await shot('vest-vstupit', false);
  const was = await mine();
  await tap('.mjoin__b'); await wait(600);
  await page.waitForSelector('.rp-after:not([hidden]) .mk-btn--primary', { timeout: 8000 }).catch(() => null);
  if (await ev(() => !!document.querySelector('.rp-after:not([hidden]) .mk-btn--primary'))) await tap('.rp-after:not([hidden]) .mk-btn--primary');
  for (let i = 0; i < 30 && await ev(() => !!MK.rpEventPage); i++) await wait(150);
  await ev(() => window.__live.step([], 3)); await idle();
  const cmds = await ev(() => window.__live.cmds.map((c) => c.kind + ':' + c.status + (c.reason ? ' (' + c.reason + ')' : '')));
  const ch = cmds.findIndex((c) => c.startsWith('choose_event_option:queued')), calls = cmds.filter((c) => c.startsWith('raise_army'));
  check('«Вступить и созвать всех»: ответ принят, за ним зов; отвергнутый до войны зов повторён один раз', ch >= 0 && cmds.slice(ch + 1).some((c) => c.startsWith('raise_army')) && calls.length <= 2 && calls[calls.length - 1] === 'raise_army:queued', cmds.join(', '));
  const st = await ev(() => ({ war: MK.st.hud.atWar, date: MK.st.date })), A = await mine();
  check('мы в войне союзника, войско собирается: людей — как на кнопке', st.war && gathers(A, was, x.men), st.date + ': ' + campsRu(A, was, x.men));
  check('отказов приказа на экран не вышло', !(await G.refused()).length, (await G.refused()).join(' | '));
}

/** Окно «Война!» живого ведущего: силы, цена, срок, «Ближние» и место сбора — те самые числа и слова, что он прислал. */
async function warWindow(G) {
  const { ev, wait, judge, page } = G;
  const r = await ev(() => window.__live.ff({ war: true }));
  need(r.hit, 'войну нам не объявили'); check('войну объявили нам: Великое войско пришло само', true, `${r.date}, дней ${r.days}`);
  await page.waitForSelector('#window .win--muster .mcall', { timeout: 15000 }); await wait(800);
  const e = await ev(() => window.__live.events.filter((x) => x.kind === 'war_declared').pop()), m = e.muster, x = optOf(m, 'all'), near = optOf(m, 'near'), foe = m.enemy || {};
  const o = await ev(() => (window.__live.asks.filter((a) => a.args.war && !a.args.point).pop() || {}).answer || null), place = o && (o.points || []).find((p) => p.isDefault);
  const q = await judge('«Война!»', '#window .win', 'muster_window');
  // враг ещё в стане (И2): вместо дней пути — строка ведущего «Выступят не раньше …»
  const want = [foe.known !== false ? foe.men : null, foe.marchOnRu ? null : foe.daysToUs, m.field.men || null, x.men, x.lastDays, x.monthsAffordable].filter((n) => n != null);
  check('«Война!»: числа обеих сторон, срок и цена — те, что прислал ведущий', want.every((n) => q.nums.map(digits).includes(String(n))) && (x.monthsAffordable != null || (!!x.purseRu && q.text.includes(x.purseRu))), `ждём ${want.join('; ')}${x.purseRu ? ' и «' + x.purseRu + '»' : ''} — на экране ${q.nums.join('; ')}`);
  if (foe.marchOnRu) check('«Война!»: когда враг выступит — строкой ведущего, дней пути рядом нет', q.text.includes(foe.marchOnRu) && !/пути/.test(q.text), foe.marchOnRu);
  if (foe.restRu) check('«Война!»: названное число врага — не всё его войско, так и сказано', q.text.includes(foe.restRu), foe.restRu);
  check('«Война!»: кто объявил и чего хотят; слов «30–60» нет', q.text.includes(e.attackerName) && q.text.includes('Чего хотят: ' + m.stakeRu) && !/30–60/.test(q.text), q.text.slice(0, 90));
  check('«Война!»: одна главная кнопка — «' + x.nameRu + '»', await ev((n) => { const p = document.querySelectorAll('#window .mk-btn--primary'); return p.length === 1 && p[0].textContent.includes(n); }, x.nameRu));
  const nb = await ev(() => { const b = document.querySelector('#window .mnear'); if (!b) return null; const r0 = b.getBoundingClientRect(); return { text: b.innerText.replace(/\s+/g, ' '), h: Math.round(r0.height), second: b.previousElementSibling && b.previousElementSibling.classList.contains('mcall') }; });
  check('«Война!»: вторая кнопка — «Ближних» с людьми и сроком ведущего', near ? nb && nb.second && nb.h >= 44 && digits(nb.text).includes(digits(near.nameRu + '·' + near.men + '·' + near.lastDays)) : !nb, near ? `${JSON.stringify(nb)} — ведущий: ${near.men} за ${near.lastDays} дн.` : 'ближних ведущий не предложил');
  const pl = await ev(() => { const p = document.querySelector('#window .mmore .mplace [data-more], #window .mmore .mplace1'); return p ? { text: p.textContent.replace(/\s+/g, ' '), seen: p.getClientRects().length > 0 } : null; });
  check('«Война!»: место сбора — одной строкой под «Подробнее», место назвал ведущий', place && o.point === place.county && pl && pl.text.includes('Место сбора: ' + place.nameRu) && !pl.seen && !q.text.includes('Место сбора'), place ? place.nameRu + ' ' + JSON.stringify(pl) : 'мест нет');
  return { e, m, x, near, o, place, q, date: r.date };
}

// ── later: «Позже» → знак на ленте → «Созыв» → зов (строка 1; §2.11: два касания) ──
async function flowLater(G) {
  const { ev, wait, shot, look, judge, tap, page, V, idle, settle, mine, sign, cmd } = G;
  const W = await warWindow(G); if (!W) return;
  // первый день виден только без других окон этого дня: под Вестью нет ни ленты, ни знака
  need(!(await ev((d) => window.__live.events.some((e) => e.at === d && e.kind !== 'war_declared' && e.mode === 'pause'), W.date)), 'в день войны пришли и другие окна');
  await shot('voina');
  sameKeys('muster в событии war_declared', FIX.events.war_declared.muster, W.m);
  sameKeys('muster_offer {war}', FIX.muster_offer, W.o);
  sameKeys('map.me.muster', FIX.map.me.muster, await ev(() => MK.st.map.me.muster));
  await tap('#window .mmore [data-more]'); await wait(350);
  let q = await look('#window .win');
  check('«Война!», «Подробнее» раскрыто: плата в месяц и срок службы, кнопка созыва на экране', q.main.whole && /зол\. в месяц/.test(q.text) && /Срок фирда/.test(q.text), `${q.main.top}–${q.main.bottom}`);
  const supply = (optOf(W.o, 'all') || {}).supplyRu;
  if (supply) check('«Подробнее»: свой припас и сколько прокормит край — строкой ведущего', q.text.includes(supply), supply);
  await shot('voina-podrobnee', false);
  await tap('#window [data-act=win-close]'); await idle(); await wait(400);
  check('«Позже»: приказа о зове не было', !(await cmd('raise_army')));
  check('первый день: знак вспыхивает', ((await sign()) || {}).pulse);
  await settle(); // Весть того же дня стоит поверх ленты: отвечаем ей, дни не идут
  let s = await sign();
  check('«Позже»: знак на ленте сразу после «Я», целиком, 124×44 и больше', signOk(s, V, W.x.men) && s.strip === 'row', JSON.stringify(s));
  await shot('znak', false);
  await ev(() => window.__live.step([], 1)); await wait(300); s = await sign();
  check('на другой день знак стоит и замер', signOk(s, V, W.x.men) && !s.pulse, JSON.stringify(s));
  // «О войне»: лист войны открыт из окна — предложение созыва есть и в нём (та же кнопка, нового окна нет)
  await ev((id) => MK.openSheet('war', id), W.e.war);
  await page.waitForSelector('#sheet-body .msheet .mcall', { timeout: 8000 }).catch(() => null); await wait(500);
  const inSheet = await ev(([vw, vh]) => { const b = document.querySelector('#sheet-body .msheet .mcall'); if (!b) return null; const r = b.getBoundingClientRect(), t = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return { text: b.innerText.replace(/\s+/g, ' '), h: Math.round(r.height), whole: r.top >= 0 && r.bottom <= vh && r.left >= 0 && r.right <= vw, hit: !!t && b.contains(t), wins: document.querySelectorAll('#window:not([hidden]) .win').length, near: !!document.querySelector('#sheet-body .msheet .mnear'), place: (document.querySelector('#sheet-body .msheet :is(.mplace, .mplace1)') || {}).innerText || '' }; }, [V.w, V.h]);
  check('лист войны («О войне»): кнопка созыва есть, целиком на экране, от 44 px, окна поверх нет', inSheet && inSheet.whole && inSheet.hit && inSheet.h >= 44 && !inSheet.wins && digits(inSheet.text).includes(digits(W.x.nameRu) + '·' + W.x.men), JSON.stringify(inSheet));
  check('лист войны: «Ближних» и место сбора стоят и здесь', inSheet && inSheet.near === !!W.near && (!W.place || inSheet.place.includes('Место сбора: ' + W.place.nameRu)), inSheet ? inSheet.place.replace(/\s+/g, ' ').slice(0, 60) : '');
  await shot('list-voiny', false);
  await ev(() => { if (MK.sheet) MK.ACT['close-sheet'](); }); await wait(400);
  check('лист закрыт без зова: приказа не было, знак на месте', !(await cmd('raise_army')) && signOk(await sign(), V, W.x.men));
  // «Враг у границы» — если подойдёт за месяц: то же предложение в существующем окне, знак после него на месте
  const near = await ev(() => window.__live.step(['enemy_near'], 30));
  if (near.got) {
    await page.waitForSelector('#window .win--muster', { timeout: 8000 }).catch(() => null); await wait(600);
    await judge('«Враг у границы»', '#window .win', 'muster_window'); await shot('vrag-u-granicy', false);
    await tap('#window [data-act=win-close]'); await idle(); await settle();
  } else log(TAG, '«Враг у границы» окном за 30 дней не пришёл — окно здесь не проверено');
  s = await sign(); check('знак стоит, пока игрок молчит', signOk(s, V, W.x.men), JSON.stringify(s));
  await tap('.wmust'); await page.waitForSelector('#window .win--muster .mcall', { timeout: 8000 }); await wait(600);
  q = await judge('«Созыв»', '#window .win', 'muster_window'); await shot('sozyv', false);
  await tap('#window .mmore [data-more]'); await wait(350); q = await look('#window .win');
  const list = await ev(() => { const w = document.querySelector('#window .win'), rows = w.querySelectorAll('.mmore tr, .mmore li').length, act = w.querySelector('.win__actions').getBoundingClientRect(); return { rows, foot: Math.round(act.bottom) }; });
  check('«Созыв»: список широв раскрыт, подвал с кнопкой закреплён на экране', q.main.whole && list.rows >= 2 && list.foot <= V.h, `кнопка ${q.main.top}–${q.main.bottom} из ${V.h}, строк ${list.rows}`);
  await shot('sozyv-shiry', false);
  const was = await mine();
  await tap('#window .mcall'); await idle(); await wait(300);
  const c = await cmd('raise_army'), A = await mine();
  check('знак → «Созвать всех»: два касания, команда 21 с who: all принята', c && c.who === 'all' && c.status === 'queued', JSON.stringify(c));
  check('войско собирается: людей — как на кнопке', gathers(A, was, W.x.men), campsRu(A, was, W.x.men));
  check('все созваны — знак ушёл', !(await sign()));
  check('отказов приказа нет', !(await G.refused()).length, (await G.refused()).join(' | '));
}

// ── call: «Созвать всех» → стан распущен, зов подмоги → проигранный бой → итог и весть с кнопкой (строки 1, 11, 12; §2.4 п. 3–4) ──
async function flowCall(G) {
  const { ev, wait, shot, look, judge, tap, page, V, idle, settle, mine, sign, cmd } = G;
  // настройки игрока: бои ведёт воевода (итог приходит свитком); «Враг у границы» — «Только сообщить» (придёт вестью)
  await ev(async () => { await MK.ACT['card-battles']({ mode: 'never' }); await MK.ACT.auto({ k: 'enemy_near', m: 'toast' }); });
  const W = await warWindow(G); if (!W) return;
  const was = await mine();
  await tap('#window .mcall'); await idle(); await wait(300); await settle();
  let c = await cmd('raise_army'), A = await mine();
  const first = camps(A);
  check('«Созвать всех» из окна: одно касание, команда 21 с who: all принята', c && c.who === 'all' && c.status === 'queued', JSON.stringify(c));
  check('войско собирается: людей — как на кнопке', gathers(A, was, W.x.men), campsRu(A, was, W.x.men));
  check('все созваны — знака нет', !(await sign()));
  await shot('stany', false);
  // больший стан — по домам: дома снова есть люди. Остался другой стан знамён — следующий зов будет Подмогой
  const gone = [...first].sort((a, b) => b.total - a.total)[0];
  await ev((id) => { MK.ACT['war-disband']({ army: id }); }, gone.id);
  await page.waitForSelector('.mk-confirm [data-ok]', { timeout: 6000 }); await tap('.mk-confirm [data-ok]'); await idle(); await wait(300);
  const home = await ev(() => MK.st.map.me.muster), again = await ev(() => MK.host.query('muster_offer', {}));
  let s = await sign();
  check('стан распущен — знак вернулся: дома ' + (home && home.homeMen), home && home.show && home.homeMen === gone.total && signOk(s, V, home.homeMen), `распущен ${gone.label}; знак ${JSON.stringify(s)}`);
  check('ведущий зовёт ' + (first.length > 1 ? 'уже подмогу: «Созвать подмогу»' : 'снова всех: знамён в поле нет'), again.can && again.options[0].nameRu === (first.length > 1 ? 'Созвать подмогу' : 'Созвать всех') && again.options[0].men === home.homeMen, JSON.stringify(again.options[0]));
  // меньшее войско идёт на главное войско врага — и будет разбито
  const ids = await ev(() => { const st = MK.st, own = st.map.armies.filter((a) => a.rel === 'mine' && a.state !== 'Mustering' && a.men > 0).sort((x, y) => x.men - y.men)[0], foe = st.map.armies.filter((a) => a.rel === 'enemy').sort((x, y) => y.men - x.men)[0]; return { me: own && own.id, mine: own && own.men, label: own && own.label, foe: foe && foe.id, men: foe && foe.men }; });
  await ev((t) => MK.ACT.attack({ army: t.me, target: t.foe }), ids); await idle();
  c = await cmd('move_army');
  check(`меньшее войско (${ids.label}) послано на войско врага (${ids.men})`, c && c.status === 'queued' && ids.mine < ids.men, JSON.stringify(c));
  let got = null, rep = null;
  for (let i = 0; i < 4; i++) { // чужие победы по пути — «Дальше»; ждём свой проигранный бой
    got = await ev(() => window.__live.step(['battle_report'], 60));
    rep = await ev(() => window.__live.events.filter((e) => e.kind === 'battle_report').pop() || null);
    if (got.got !== 'battle_report' || (rep && rep.won === false)) break;
    await tap('#window [data-ln=leave], #window [data-act=win-close]'); await idle();
  }
  need(got.got === 'battle_report' && rep && rep.won === false, `боя, проигранного нами, не случилось: ${got.date}, ${rep ? rep.text : 'итога нет'}`);
  check('бой был и проигран; итог пришёл окном', true, `${got.date}: ${rep.text}`);
  sameKeys('battle_report.musterAgain', FIX.events.battle_report.musterAgain, rep.musterAgain);
  sameKeys('muster в итоге боя', FIX.events.battle_report.muster, rep.muster);
  await page.waitForSelector('#window .mrep', { timeout: 15000 }).catch(() => null); await wait(800);
  const root = await ev(() => (document.querySelector('#window .ln') ? '#window .ln' : '#window .win'));
  let q = await judge('итог проигранного боя', root, null); await shot('itog', false);
  check('итог: прежних вестей поверх шапки итога нет', await ev(() => ![...document.querySelectorAll('#toasts .toast')].some((t) => t.getBoundingClientRect().height > 0)), await ev(() => [...document.querySelectorAll('#toasts .toast')].map((t) => t.dataset.text).join(' | ')));
  check('итог: строка ведущего «' + (rep.musterAgain && rep.musterAgain.textRu) + '»', rep.musterAgain && rep.musterAgain.show && q.text.includes(rep.musterAgain.textRu), q.text.slice(-160));
  check('итог: главная кнопка одна — «Созвать подмогу», «Дальше» рядом', await ev(() => { const p = [...document.querySelectorAll('#window .mk-btn--primary')]; return p.length === 1 && /Созвать подмогу/.test(p[0].textContent) && !!document.querySelector('#window [data-ln=leave], #window [data-act=win-close]'); }));
  await tap('#window [data-ln=leave], #window [data-act=win-close]'); await idle();
  // весть с кнопкой: враг у границы — вестью (так настроил игрок); ведущий пометил её keep
  for (let i = 0; i < 24 && !(await ev(() => !!document.querySelector('#musternote .mcry__go'))) && !(await ev(() => window.__live.kind())); i++) await wait(500);
  got = await ev(() => window.__live.step(['note'], 40));
  const kept = await ev(() => window.__live.events.filter((e) => e.mode === 'toast' && e.muster).pop() || null);
  if (!check('после боя пришла весть с кнопкой созыва', got.got === 'note' && kept, `${got.date}: ${kept ? kept.kind + ' — ' + kept.text : 'вести с muster не было'}`)) return;
  check('ведущий пометил весть: keep, keepWhile: muster', kept.keep === true && kept.keepWhile === 'muster', JSON.stringify({ keep: kept.keep, keepWhile: kept.keepWhile }));
  sameKeys('muster в вести', FIX.events.occupied.muster, kept.muster);
  q = await judge('весть с кнопкой', '#musternote', 'muster_note');
  // дома к этому дню людей больше, чем в самой вести: разбитые вернулись — на кнопке число дня (его ведущий шлёт со знаком)
  const kx = kept.muster.options[0], homeNow = await ev(() => MK.st.map.me.muster.homeMen);
  check('весть зовёт подмогу, число — сколько дома сейчас: «' + kx.nameRu + ' · ' + homeNow + '»', kx.nameRu === 'Созвать подмогу' && digits(q.text).includes(digits(kx.nameRu + ' · ' + homeNow)), `${q.text} (в вести было ${kx.men})`);
  await shot('vest', false);
  const t0 = Date.now();
  for (const [i, x] of [['built', 'Стройка завершена', 'проверочная весть о стройке'], ['peace', 'Мир', 'проверочная весть о чужом мире'], ['occupied', 'Осада', 'проверочная весть об осаде']].entries()) { await ev((y) => MK.applyState({ ...MK.st, events: [y], rpToasts: [] }), { kind: x[0], mode: 'toast', title: x[1], text: x[2] + ' ' + i, county: 'cty.winchester' }); await wait(1500); }
  await wait(Math.max(0, 31000 - (Date.now() - t0)));
  q = await look('#musternote');
  check('весть видна через 30 секунд и после трёх новых вестей, кнопка целиком', !q.miss && q.main && q.main.whole && (await ev(() => document.querySelectorAll('.mcry').length)) === 1, Math.round((Date.now() - t0) / 1000) + ' с');
  check('три вести не пропали: они в «Последних вестях»', await ev(() => ['о стройке', 'о чужом мире', 'об осаде'].every((w) => window.__calm.feed().some((r) => r.text.includes(w)) || (w === 'о стройке' && window.__calm.state().groups.length > 0))));
  await shot('vest-30s', false);
  const fresh = optOf(await ev(() => MK.host.query('muster_offer', {})), 'all');
  const before = await mine();
  await tap('#musternote .mcry__go'); await idle(); await wait(300);
  c = await cmd('raise_army'); A = await mine();
  const relief = A.filter((a) => !before.some((b) => b.id === a.id));
  check('повторный зов при войске в поле принят: команда 21', c && c.who === 'all' && c.status === 'queued' && before.length >= 1, JSON.stringify(c) + `; войск в поле было ${before.length}`);
  // на кнопке — люди широв (homeMen); ведущий зовёт с ними и Двор, если он снова при правителе: сверяем с его предложением
  // за кем идёт подмога, решают правила: основное войско разбито — она собирается сама (23 §2.4 п. 4)
  check('подмога собирается: новые станы — в одном месте, людей — сколько зовёт ведущий', relief.length >= 1 && relief.every((a) => a.state === 'Mustering' && a.loc === relief[0].loc) && fresh && sum(relief, (a) => a.total) === fresh.men, `ведущий зовёт ${fresh && fresh.men}, на кнопке ${homeNow} `+ JSON.stringify(relief.map((a) => [a.label, a.total, a.loc, a.order])));
  check('зов ушёл — ни вести, ни знака', !(await ev(() => !!document.querySelector('#musternote'))) && !(await sign()));
  const no = await ev(() => MK.host.query('muster_offer', {}));
  check('звать больше некого: ведущий отвечает по-русски', no.can === false && no.show === false && ruOnly(no.whyNotRu), no.whyNotRu);
  check('отказов приказа за прогон нет', !(await G.refused()).length, (await G.refused()).join(' | '));
  await shot('podmoga', false);
}

// ── one: «Созвать всех» — одно место, одно войско, зимой без окна голода; подписи войск (И2: §2.5, §6.3) ──
async function flowOne(G) {
  const { ev, wait, shot, tap, page, V, idle, settle, mine, sign, cmd } = G;
  const W = await warWindow(G); if (!W || !W.place) return;
  need([12, 1, 2].includes(Number(W.date.slice(5, 7))), 'война пришла не зимой: ' + W.date);
  const was = await mine(), day = W.date;
  await tap('#window .mcall'); await idle(); await wait(300); await settle();
  const c = await cmd('raise_army'); let A = await mine();
  check('«Созвать всех»: команда 21 принята; место своё — point не назван', c && c.who === 'all' && c.point === undefined && c.status === 'queued', JSON.stringify(c));
  check('все станы зова — в одном месте, там, где сказал ведущий: ' + W.place.nameRu, onePlace(A, W.o.point) && gathers(A, was, W.x.men), campsRu(A, was, W.x.men));
  // подписи войск (строки ведущего): Великое войско на ленте и в листе, припас — на карточке своего
  const arm = await ev(() => ({ host: MK.st.map.armies.find((a) => a.host) || null, camp: MK.st.map.armies.filter((a) => a.rel === 'mine' && a.foodRu).sort((x, y) => (y.mustering ? y.mustering.total : y.men) - (x.mustering ? x.mustering.total : x.men))[0] || null }));
  hasKeys('map.armies[] — Великое войско', FIX.map.armies[1], arm.host); hasKeys('map.armies[] — своё войско с припасом', FIX.map.armies[0], arm.camp);
  if (arm.host && arm.host.hostRu) {
    await ev(() => { const x = document.querySelector('.wchip--host'); if (x) x.scrollIntoView({ inline: 'center', block: 'nearest' }); }); await wait(250);
    const chip = await ev((vw) => { const x = document.querySelector('.wchip__host'); if (!x) return null; const r = x.getBoundingClientRect(), p = x.closest('.wchip').getBoundingClientRect(); return { t: x.textContent, lines: Math.round(r.height / parseFloat(getComputedStyle(x).lineHeight)), inside: r.bottom <= p.bottom + 1 && r.top >= p.top && p.left >= 0 && p.right <= vw, px: parseFloat(getComputedStyle(x).fontSize), h: Math.round(p.height) }; }, V.w);
    check('фишка Великого войска: подпись стана — слова ведущего, целиком, не больше двух строк', chip && flat(chip.t) === flat(arm.host.hostRu) && chip.lines <= 2 && chip.inside && chip.px >= 12 && chip.h >= 44 && arm.host.hostRu.length <= 50, JSON.stringify(chip));
    await shot('i2-lenta', false);
  } else check('Великое войско в стане: ведущий прислал hostRu', false, JSON.stringify(arm.host && { hostRu: arm.host.hostRu }));
  if (arm.host) {
    await ev((i) => MK.openSheet('army', i), arm.host.id); await page.waitForSelector('#sheet:not([hidden]) .whost', { timeout: 8000 }).catch(() => null); await wait(600);
    const notes = await ev(() => [...document.querySelectorAll('#sheet .whost li')].map((n) => ({ t: n.innerText, px: parseFloat(getComputedStyle(n).fontSize) })));
    check('лист Великого войска: три строки «Чем это войско отличается» — слова ведущего', (arm.host.hostNotesRu || []).length === 3 && notes.length === 3 && notes.every((n, i) => flat(n.t) === flat(arm.host.hostNotesRu[i]) && n.px >= 12), notes.map((n) => n.t.slice(0, 28)).join(' | '));
    await ev(() => { const n = document.querySelector('#sheet .whost'); if (n) n.scrollIntoView({ block: 'center' }); }); await wait(200); await shot('i2-lager-vraga', false);
    await ev(() => { if (MK.sheet) MK.ACT['close-sheet'](); }); await wait(400);
  }
  const card = async (id) => { await ev((i) => MK.ACT['war-chip']({ army: i }), id); await wait(700); const t = await ev(() => { const n = document.querySelector('#armycard .armycard__food'); return n ? { t: n.innerText.replace(/\s+/g, ' ').trim(), px: parseFloat(getComputedStyle(n).fontSize), in: n.getBoundingClientRect().right <= window.innerWidth + 1 } : null; }); return t; };
  if (arm.camp) {
    const t = await card(arm.camp.id);
    check('карточка своего войска: «Свой припас…» — строка ведущего', t && t.t.includes(flat(arm.camp.foodRu)) && t.px >= 12 && t.in, JSON.stringify(t));
    await shot('i2-svoyo-voisko', false); await ev(() => MK.ACT['war-cancel'] && MK.ACT['war-cancel']()); await wait(300);
  }
  // все подошли: одно войско. Зима, а окна «Голод в войске» нет — у созванных свой припас
  const n0 = await ev(() => window.__live.events.length);
  const r = await ev((n) => window.__live.step([], n, () => !MK.st.map.armies.some((a) => a.rel === 'mine' && a.state === 'Mustering')), W.x.lastDays + 6);
  A = await mine();
  check(`все пришли одним войском за ${r.days} дн. (обещано ${W.x.lastDays}): людей — были в поле и созванные`, r.got === 'until' && A.length === 1 && A[0].men === menOf(was) + W.x.men && A[0].loc === W.o.point && r.days <= W.x.lastDays + 2, `${r.date}: ${A.map((a) => `${a.label} ${a.men} (${a.loc})`).join('; ')}; ждали ${menOf(was) + W.x.men}`);
  const seen = await ev((k) => ({ hunger: window.__live.events.slice(k).filter((e) => e.kind === 'supply_red').map((e) => e.at + ' ' + e.title), wins: window.__live.closed.filter((x) => /supply/.test(x)), kinds: [...new Set(window.__live.events.slice(k).filter((e) => e.mode === 'pause').map((e) => e.kind))] }), n0);
  check(`зимний созыв в одно место: окна «Голод в войске» нет, пока свой припас`, !seen.hunger.length && !seen.wins.length, `${day} … ${r.date}; окна с паузой за эти дни: ${seen.kinds.join(', ') || 'ни одного'}`);
  if (A[0] && A[0].foodRu) { const t = await card(A[0].id); check('припас на исходе — строкой на карточке войска, а не окном', t && t.t.includes(flat(A[0].foodRu)), A[0].foodRu); await shot('i2-pripas', false); }
  check('все созваны — знака нет; отказов приказа нет', !(await sign()) && !(await G.refused()).length, (await G.refused()).join(' | '));
}

// ── near: «Ближних» → пришли только ближние; знак зовёт остальных → «Созвать подмогу» → остаток (И2: §2.3, §2.4) ──
async function flowNear(G) {
  const { ev, wait, shot, judge, tap, page, V, idle, settle, mine, sign, cmd } = G;
  const W = await warWindow(G); if (!W) return;
  if (!check('ведущий предлагает «Ближних» — другой зов, чем «всех»', W.near && W.near.men > 0 && W.near.men < W.x.men && W.near.lastDays <= W.x.lastDays, JSON.stringify(W.near))) return;
  const was = await mine(), rest = W.x.men - W.near.men;
  await tap('#window .mnear'); await idle(); await wait(300); await settle();
  let c = await cmd('raise_army'), A = await mine();
  check('«Ближних»: одно касание, команда 21 с who: near принята; место своё — point не назван', c && c.who === 'near' && c.point === undefined && c.status === 'queued', JSON.stringify(c));
  check('собираются только ближние: людей — как на кнопке, место одно', gathers(A, was, W.near.men) && onePlace(A, W.o.point), campsRu(A, was, W.near.men));
  let s = await sign();
  check('остальные дома: знак зовёт их — «' + rest + ' дома»', signOk(s, V, rest), JSON.stringify(s));
  check('знак при трёх своих войсках целиком на экране', signOk(s, V, rest) && s.chips >= 3 && A.length >= 3, `своих войск ${A.length}: ${armiesRu(A)}; фишек ${s && s.chips}`);
  await shot('i2-blizhnie-znak', false);
  // ближние подошли: в поле — Двор и они, не больше
  const r = await ev((n) => window.__live.step([], n, () => !MK.st.map.armies.some((a) => a.rel === 'mine' && a.state === 'Mustering')), W.near.lastDays + 6);
  A = await mine();
  check(`пришли только ближние, за ${r.days} дн. (обещано ${W.near.lastDays}): одно войско, людей — были в поле и ближние`, r.got === 'until' && A.length === 1 && A[0].men === menOf(was) + W.near.men && A[0].loc === W.o.point && r.days <= W.near.lastDays + 2, `${r.date}: ${A.map((a) => `${a.label} ${a.men} (${a.loc})`).join('; ')}; ждали ${menOf(was) + W.near.men}`);
  s = await sign(); check('знак стоит: дома всё те же ' + rest, signOk(s, V, rest), JSON.stringify(s));
  // второй зов: остаток
  await tap('.wmust'); await page.waitForSelector('#window .win--muster .mcall', { timeout: 8000 }); await wait(600);
  const o2 = await ev(() => (window.__live.asks.filter((a) => !a.args.war && !a.args.cb && !a.args.point).pop() || {}).answer), x2 = optOf(o2, 'all');
  await judge('«Созыв» после ближних', '#window .win', 'muster_window'); await shot('i2-sozyv-ostatok', false);
  check('«Созыв»: ведущий зовёт остаток — «Созвать подмогу · ' + rest + '»; «Ближних» больше нет', x2 && x2.nameRu === 'Созвать подмогу' && x2.men === rest && !optOf(o2, 'near') && digits(await ev(() => document.querySelector('#window .mcall').innerText)).includes(digits('Созвать подмогу·' + rest)) && await ev(() => !document.querySelector('#window .mnear')), JSON.stringify(x2 && { nameRu: x2.nameRu, men: x2.men, near: optOf(o2, 'near') }));
  const before = await mine();
  await tap('#window .mcall'); await idle(); await wait(300); await settle();
  c = await cmd('raise_army'); A = await mine();
  const relief = A.filter((a) => !before.some((b) => b.id === a.id));
  check('остаток созван: команда 21 с who: all принята', c && c.who === 'all' && c.status === 'queued', JSON.stringify(c));
  check('пришёл остаток: новые станы — там же, идут за основным войском; всего в поле — как один полный зов', relief.length >= 1 && relief.every((a) => a.state === 'Mustering' && a.loc === W.o.point && a.order === 'Follow') && sum(relief, (a) => a.total) === rest && menOf(A) === menOf(was) + W.x.men, `${JSON.stringify(relief.map((a) => [a.label, a.total, a.loc, a.order]))}; всего ${menOf(A)} = ${menOf(was)} + ${W.x.men}`);
  check('все созваны — знак ушёл; отказов приказа нет', !(await sign()) && !(await G.refused()).length, (await G.refused()).join(' | '));
}

// ── point: место сбора меняют касанием — в окне «Война!» и в листе войны; зов уходит с point (И2: §2.5) ──
async function flowPoint(G) {
  const { ev, wait, shot, look, tap, page, V, idle, settle, mine, cmd } = G;
  const W = await warWindow(G); if (!W || !W.place) return;
  const other = W.o.points.filter((p) => !p.isDefault && p.ok !== false);
  if (!check('ведущий назвал и другие места сбора', other.length >= 1 && W.o.points.length <= 5, W.o.points.map((p) => p.nameRu + (p.ok === false ? ' (закрыто)' : '')).join(', '))) return;
  const wins = () => ev(() => [...document.querySelectorAll('#window .win, .mk-confirm, .rp-layer')].filter((x) => x.getClientRects().length).length);
  const btn = (sel) => ev((q) => { const b = document.querySelector(q); return b ? b.innerText.replace(/\s+/g, ' ') : ''; }, sel);
  await tap('#window .mmore [data-more]'); await wait(350);
  check('«Подробнее» раскрыто: место сбора одной строкой, список закрыт', (await btn('#window .mplace [data-more]')).includes('Место сбора: ' + W.place.nameRu) && await ev(() => !document.querySelector('#window .mpoint') || !document.querySelector('#window .mpoint').getClientRects().length));
  await tap('#window .mplace [data-more]'); await wait(400);
  const rows = await ev(() => [...document.querySelectorAll('#window .mpoint')].map((b) => ({ county: b.dataset.county, t: b.innerText.replace(/\s+/g, ' '), off: b.disabled, on: b.getAttribute('aria-pressed') === 'true', h: Math.round(b.getBoundingClientRect().height) })));
  check('список мест раскрылся в том же окне: места ведущего, цели от 44 px, отмечено место по умолчанию', rows.length === W.o.points.length && rows.every((x, i) => x.county === W.o.points[i].county && x.h >= 44 && x.t.includes(W.o.points[i].nameRu) && x.off === (W.o.points[i].ok === false)) && rows.filter((x) => x.on).length === 1 && rows.find((x) => x.on).county === W.place.county && (await wins()) === 1, rows.map((x) => x.t.slice(0, 14) + ' ' + x.h).join('; '));
  check('у места — слова ведущего: когда дойдёт враг и сколько к тому дню соберётся', W.o.points.every((p, i) => (p.ok === false ? rows[i].t.includes(flat(p.whyNotRu)) : !p.noteRu || rows[i].t.toLowerCase().includes(flat(p.noteRu).toLowerCase()))), rows[0].t);
  let q = await look('#window .win');
  check('список открыт: кнопка созыва на экране, цели и текст в норме', q.main && q.main.whole && !q.low.length && !q.tiny.length && !q.out.length && !q.bad, [...q.low, ...q.tiny, ...q.out].join('; '));
  await shot('i2-mesto-spisok', false);
  const P = other[0];
  await tap(`#window .mpoint[data-county="${P.county}"]`); await wait(500);
  const a2 = await ev((c) => (window.__live.asks.filter((a) => a.args.point === c).pop() || null), P.county), o2 = a2 && a2.answer, x2 = optOf(o2, 'all'), n2 = optOf(o2, 'near');
  if (!check('касание места: запрос назвал его и войну, ведущий повторил место в ответе', a2 && a2.args.war === W.e.war && o2 && o2.point === P.county && x2, JSON.stringify(a2 && { args: a2.args, point: o2 && o2.point }))) return;
  sameKeys('muster_offer {war, point}', FIX.muster_offer_point, o2);
  q = await look('#window .win');
  check('окно то же; строка, срок и «Ближние» — уже этого места: ' + P.nameRu, (await wins()) === 1 && q.text.includes('Место сбора: ' + P.nameRu) && digits(await btn('#window .mcall')).includes(digits(x2.nameRu + '·' + x2.men)) && q.nums.map(digits).includes(String(x2.lastDays)) && (n2 ? digits(await btn('#window .mnear')).includes(digits(n2.nameRu + '·' + n2.men + '·' + n2.lastDays)) : !(await btn('#window .mnear'))), `${await btn('#window .mcall')} | ${await btn('#window .mnear')}`);
  await shot('i2-mesto-vybrano', false);
  // «О войне»: в листе войны то же предложение; место выбирают и там — и зовут
  await tap('#window [data-act=win-open]'); await idle(); await settle();
  await page.waitForSelector('#sheet-body .msheet .mplace [data-more]', { timeout: 8000 }); await wait(400);
  check('лист войны: место — то, что по умолчанию; выбор в окне приказом не стал', (await btn('#sheet-body .msheet .mplace [data-more]')).includes('Место сбора: ' + W.place.nameRu) && !(await cmd('raise_army')));
  const S2 = other[other.length - 1];
  await tap('#sheet-body .msheet .mplace [data-more]'); await wait(350);
  await tap(`#sheet-body .msheet .mpoint[data-county="${S2.county}"]`); await idle(); await wait(600);
  const a3 = await ev((c) => (window.__live.asks.filter((a) => a.args.point === c).pop() || null), S2.county), x3 = optOf(a3 && a3.answer, 'all');
  const sheet = await ev(([vw, vh]) => { const b = document.querySelector('#sheet-body .msheet .mcall'), p = document.querySelector('#sheet-body .msheet .mplace [data-more]'); if (!b || !p) return null; const r = b.getBoundingClientRect(); return { call: b.innerText.replace(/\s+/g, ' '), place: p.innerText.replace(/\s+/g, ' '), point: b.dataset.point || '', whole: r.top >= 0 && r.bottom <= vh && r.right <= vw }; }, [V.w, V.h]);
  check('лист войны: место выбрано касанием — ' + S2.nameRu + '; срок на кнопке — этого места', sheet && x3 && sheet.place.includes('Место сбора: ' + S2.nameRu) && sheet.point === S2.county && digits(sheet.call).includes(String(x3.lastDays)) && sheet.whole, JSON.stringify(sheet));
  await shot('i2-mesto-list-voiny', false);
  const was = await mine();
  await tap('#sheet-body .msheet .mcall'); await idle(); await wait(400);
  const c = await cmd('raise_army'), A = await mine();
  check('зов с местом: команда 21 с point принята', c && c.who === 'all' && c.point === S2.county && c.status === 'queued', JSON.stringify(c));
  check('все станы — в выбранном месте: ' + S2.nameRu, x3 && onePlace(A, S2.county) && gathers(A, was, x3.men), campsRu(A, was, x3 ? x3.men : 0));
  check('отказов приказа нет', !(await G.refused()).length, (await G.refused()).join(' | '));
  await ev(() => { if (MK.sheet) MK.ACT['close-sheet'](); }); await wait(300); await shot('i2-mesto-stany', false);
}

// ── raid: слух → «Поднять фирд края · успеет»; окно набега — главная кнопка по best; фирд встаёт до вреда (И2: §2.8) ──
const RAID_MAIN = { intercept: /^Перехватить войском · \d/, levy: /^Поднять фирд края · \d/, pay: /^Откупиться: \d[\d ]* зол/, let: /^Пусть грабят/ };
async function raidWindow(G, name, th) {
  const { ev, judge } = G;
  const b = await ev((vh) => { const all = [...document.querySelectorAll('#window .win__actions button')], prim = all.filter((x) => x.classList.contains('mk-btn--primary')); return { all: all.length, prim: prim.map((x) => x.innerText.replace(/[\u00a0\u202f]/g, ' ').replace(/\s+/g, ' ').trim()), first: !!all[0] && all[0].classList.contains('mk-btn--primary'), off: !!prim[0] && prim[0].disabled, bottom: prim[0] ? Math.round(prim[0].getBoundingClientRect().bottom) : 0, text: document.querySelector('#window .win').innerText, vh }; }, G.V.h);
  check(`${name}: главная кнопка одна, первая и на экране — лучший ответ ведущего (${th.best}); ответов не больше четырёх`, b.prim.length === 1 && b.first && !b.off && b.all <= 4 && RAID_MAIN[th.best] && RAID_MAIN[th.best].test(b.prim[0]) && b.bottom <= G.V.h, `${b.prim.join(' | ')} · всего ${b.all}, низ ${b.bottom}`);
  if (th.best === 'levy') check(`${name}: на кнопке фирда — люди и срок ведущего`, digits(b.prim[0]).includes(String(th.levy.men)) && b.prim[0].includes(flat(th.levy.textRu)), b.prim[0]);
  check(`${name}: спора о сроке нет; «${th.afterRu || 'про знамёна ведущий молчит'}»`, !/Не успеете|Успеете/.test(b.text) && (th.afterRu ? flat(b.text).includes(flat(th.afterRu)) : !/Знамёна можно созвать/.test(b.text)));
  await judge(name, '#window .win', 'window_choice', { call: false });
  // и на малом экране окно целиком перед глазами: до последнего ответа («Пусть грабят» — он же выход из окна) прокрутка не нужна
  const fit = await ev((vh) => { const all = [...document.querySelectorAll('#window .win__actions button')], last = all[all.length - 1], r0 = last.getBoundingClientRect(), t = document.elementFromPoint(r0.left + r0.width / 2, r0.top + r0.height / 2); return { ok: all.every((x) => { const r1 = x.getBoundingClientRect(); return r1.top >= 0 && r1.bottom <= vh; }) && !!t && last.contains(t), last: last.innerText.replace(/\s+/g, ' ').slice(0, 24), bottom: Math.round(r0.bottom) }; }, G.V.h);
  check(`${name}: все ответы на экране без прокрутки, последний — «${fit.last}»`, fit.ok, `низ ${fit.bottom} из ${G.V.h}`);
  return b;
}
async function flowRaid(G) {
  const { ev, wait, shot, judge, tap, page, V, idle, settle, mine, cmd } = G;
  // Двор уходит на дальний край удела ещё в мирные дни: перехватить ватагу будет некому, и ответ на слух — фирд края
  await ev(() => MK.ACT['card-battles']({ mode: 'never' }));
  const sent = await ev(async () => {
    const own = []; for (const c of MK.static.counties) { const q = await MK.host.query('county', { id: c.id }).catch(() => null); if (q && q.mine) own.push(c.id); }
    const a = MK.st.map.armies.find((x) => x.rel === 'mine'), far = ['cty.exeter', 'cty.bodmin', 'cty.canterbury'].find((c) => own.includes(c) && c !== a.loc);
    const r = far ? await MK.host.submit({ kind: 'move_army', army: a.id, order: 'Move', county: far }) : null;
    return { far, status: r && r.status, own: own.length };
  });
  if (!check('Двор послан на дальний край удела', sent.status === 'queued', JSON.stringify(sent))) return;
  const r = await ev(() => window.__live.ff({ rumor: true, by: 1, max: 2200 }));
  need(r.hit, 'слуха с ответом «фирд края» нет'); check('слух о набеге пришёл; лучший ответ ведущего — фирд края', true, `${r.date}, дней ${r.days}`);
  await settle();
  const e = await ev(() => window.__live.events.filter((x) => x.kind === 'raid_rumor' && x.best === 'levy').pop()), th0 = await ev((a) => MK.st.threats.find((t) => t.army === a) || null, e.army);
  check('ведущий шлёт слух вестью без паузы и держит её: keep, keepWhile: levy', e.mode === 'toast' && e.keep === true && e.keepWhile === 'levy' && e.levy && e.levy.inTime === true, JSON.stringify({ mode: e.mode, keep: e.keep, keepWhile: e.keepWhile, levy: e.levy }));
  hasKeys('событие raid_rumor', FIX.events.raid_rumor, e); sameKeys('levy у слуха', FIX.events.raid_rumor.levy, e.levy);
  hasKeys('threats[]', FIX.threats[0], th0); if (th0) sameKeys('threats[].levy', FIX.threats[0].levy, th0.levy);
  const quote = await ev((c) => MK.host.forecast('levy_quote', { county: c }), e.county); sameKeys('levy_quote', FIX.levy_quote, quote);
  await page.waitForSelector('#musternote .mcry__go', { timeout: 20000 }).catch(() => null); await wait(400);
  let q = await judge('«Слух» с кнопкой', '#musternote', 'muster_note');
  check('«Слух»: весть с кнопкой «Поднять фирд края · успеет»; паузы нет', !q.miss && /Поднять фирд края · успеет/.test(q.text) && !(await ev(() => window.__live.kind())), q.text);
  await shot('i2-sluh');
  // лист графства: люди и срок фирда — из прогноза ведущего
  await ev((c) => MK.openSheet('county', c, 'war'), e.county); await page.waitForSelector('#sheet-body [data-act=levy]', { timeout: 8000 }); await wait(500);
  const lb = await ev(() => { const b = document.querySelector('#sheet-body [data-act=levy]'); return b ? b.innerText.replace(/[\u00a0\u202f]/g, ' ').replace(/\s+/g, ' ') : ''; });
  check('лист графства: на кнопке фирда — люди и срок из levy_quote, вшитых «3–7 дней» нет', quote.ok && digits(lb).includes('Поднятьфирдкрая·' + quote.men) && lb.includes(flat(quote.textRu)) && !/3–7/.test(lb), lb);
  await ev(() => { const b = document.querySelector('#sheet-body [data-act=levy]'); if (b) b.scrollIntoView({ block: 'center' }); }); await wait(200); await shot('i2-grafstvo-fird', false);
  // окно набега — с листа «Войско»: главная кнопка по best
  await ev(() => MK.openSheet('armies', '')); await page.waitForSelector('#sheet-body [data-act=raid]', { timeout: 8000 }); await wait(400);
  await tap('#sheet-body [data-act=raid]'); await page.waitForSelector('#window:not([hidden]) .win', { timeout: 8000 }); await wait(700);
  await raidWindow(G, 'окно набега на слух', th0); await shot('i2-nabeg-levy');
  await tap('#window [data-act=win-close]'); await idle(); await wait(300);
  await ev(() => { if (MK.sheet) MK.ACT['close-sheet'](); }); await wait(400);
  check('окно закрыто без ответа: приказа не было, весть с кнопкой на месте', !(await cmd('raise_local_levy')) && await ev(() => !!document.querySelector('#musternote .mcry__go')));
  const was = await mine();
  await tap('#musternote .mcry__go'); await idle(); await wait(400);
  const c = await cmd('raise_local_levy'); let A = await mine();
  const levy = A.filter((a) => !was.some((b) => b.id === a.id));
  check('касание кнопки вести: команда 37 для края набега принята, весть ушла', c && c.county === e.county && c.status === 'queued' && !(await ev(() => !!document.querySelector('#musternote'))), JSON.stringify(c));
  check('фирд края собирается в своём краю: людей — как обещал ведущий', levy.length >= 1 && levy.every((a) => a.loc === e.county) && sum(levy, (a) => a.total) === e.levy.men, JSON.stringify(levy.map((a) => [a.label, a.total, a.loc])));
  // встал до вреда: в краю стоит наше войско с людьми, а ватага ещё не грабит
  const up = await ev(([county, army, n]) => window.__live.step([], n, () => MK.st.map.armies.some((a) => a.rel === 'mine' && a.loc === county && a.state !== 'Mustering' && a.men > 0) || !(MK.st.threats || []).some((t) => t.army === army && t.stage !== 'Pillaging')), [e.county, e.army, e.levy.days + 3]);
  const now = await ev(([county, army]) => ({ th: (MK.st.threats || []).find((t) => t.army === army) || null, men: MK.st.map.armies.filter((a) => a.rel === 'mine' && a.loc === county && a.state !== 'Mustering').reduce((s, a) => s + a.men, 0) }), [e.county, e.army]);
  check(`фирд края успел: встал за ${up.days} дн. (обещано ${e.levy.days}), ватага ещё не грабит`, up.got === 'until' && now.men > 0 && now.th && now.th.stage !== 'Pillaging' && up.days <= e.levy.days + 1, `${up.date}: в краю наших ${now.men}, набег — ${now.th ? now.th.stageRu : 'ушёл'}`);
  await shot('i2-fird-vstal', false);
  // следующая ступень набега приходит окном: главная кнопка — по ответу ведущего на этот день
  const got = await ev(() => window.__live.step(['enemy_near', 'raid'], 12));
  const ev2 = await ev(() => window.__live.events.filter((x) => (x.kind === 'enemy_near' || x.kind === 'raid') && x.best).pop() || null), th2 = ev2 && await ev((a) => (MK.st.threats || []).find((t) => t.army === a) || null, ev2.army);
  if (check('набег замечен: окно с паузой, ведущий назвал лучший ответ', got.got && ev2 && th2 && th2.best, `${got.date}: ${got.got}, ${ev2 ? ev2.title + ', best ' + ev2.best : 'события нет'}`)) {
    await page.waitForSelector('#window:not([hidden]) .win__actions button', { timeout: 8000 }); await wait(700);
    hasKeys('событие набега с паузой', FIX.events.raid, ev2);
    await raidWindow(G, 'окно «' + th2.stageRu + '»', th2); await shot('i2-nabeg-zamecheny', false);
  }
  check('отказов приказа нет', !(await G.refused()).length, (await G.refused()).join(' | '));
}

// ── threat: Великое войско рядом, войны нет — знак на ленте, «Созыв» называет Повод, зов принят (И2: §2.1, §2.2 строка 6) ──
async function flowThreat(G) {
  const { ev, wait, shot, judge, tap, page, V, idle, settle, mine, sign, cmd } = G;
  const r = await ev(() => window.__live.ff({ threat: true, by: 1, max: 1400 }));
  need(r.hit, 'Повода без войны нет'); check('Повод без войны пришёл сам', true, `${r.date}, дней ${r.days}`);
  await settle();
  const st = await ev(() => ({ m: MK.st.map.me.muster, war: MK.st.hud.atWar, wars: MK.st.map.wars.filter((w) => w.mine).length, host: (MK.st.map.armies.find((a) => a.host) || {}).rel }));
  let s = await sign();
  check('войны нет, а знак есть: Повод — «Великое войско рядом»', !st.war && !st.wars && st.m.show && st.m.causeRu === 'Великое войско рядом' && signOk(s, V, st.m.homeMen), JSON.stringify({ ...st.m, strip: s && s.strip, text: s && s.text }));
  check('знак назван для чтения вслух вместе с Поводом', await ev(() => /Великое войско рядом/.test(document.querySelector('.wmust').getAttribute('aria-label'))));
  await shot('i2-znak-ugroza');
  log(TAG, `лента ${s && s.strip === 'tag' ? 'свёрнута' : 'раскрыта'}: угроза ближе четырёх переходов — свёрнутая лента со знаком проверена в --sample`);
  await tap('.wmust'); await page.waitForSelector('#window .win--muster .mcall', { timeout: 8000 }); await wait(600);
  const o = await ev(() => (window.__live.asks.filter((a) => !a.args.war && !a.args.cb && !a.args.point).pop() || {}).answer), x = optOf(o, 'all');
  sameKeys('muster_offer без войны', FIX.muster_offer_threat, o);
  const q = await judge('«Созыв» по угрозе', '#window .win', 'muster_window');
  check('«Созыв» без войны первой строкой называет Повод; «Чего хотят» нет', o.causeRu === 'Великое войско рядом' && await ev((t) => { const p = document.querySelector('#window .mbody > :first-child'); return !!p && p.innerText.trim().startsWith(t); }, o.causeRu) && !/Чего хотят/.test(q.text), q.text.slice(0, 80));
  await shot('i2-sozyv-ugroza', false);
  const was = await mine();
  await tap('#window .mcall'); await idle(); await wait(300); await settle();
  const c = await cmd('raise_army'), A = await mine();
  check('зов по угрозе принят без войны: команда 21', c && c.who === 'all' && c.status === 'queued' && !(await ev(() => MK.st.hud.atWar)), JSON.stringify(c));
  check('войско собирается в одном месте: людей — как на кнопке', gathers(A, was, x.men) && onePlace(A, o.point), campsRu(A, was, x.men));
  check('все созваны — знак ушёл; отказов приказа нет', !(await sign()) && !(await G.refused()).length, (await G.refused()).join(' | '));
}

const FLOWS = { declare: flowDeclare, join: flowJoin, later: flowLater, call: flowCall, one: flowOne, near: flowNear, point: flowPoint, raid: flowRaid, threat: flowThreat };
async function live(browser, url, V) {
  const only = arg('only', '');
  for (const [name, f] of Object.entries(FLOWS)) if (!only || only.split(',').includes(name)) await liveGame(browser, url, V, name, f);
}

if (require.main !== module) module.exports = { patchHost, FIX }; // образец ведущего берёт и check-contrast.js
else (async () => {
  if (!fs.existsSync(path.join(__dirname, '_framework'))) { log('нет сборки: bash tools/mk-web/build.sh'); process.exit(2); }
  if (!VIEWS.length) { log('неизвестный --view'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  const srv = await serve(), url = 'http://127.0.0.1:' + srv.address().port, browser = await chromium.launch();
  try { for (const V of VIEWS) await (SAMPLE ? sample : live)(browser, url, V); } finally { await browser.close(); srv.close(); }
  check('ошибок консоли нет', !R.errors.length, R.errors.slice(0, 3).join(' | '));
  const bad = R.checks.filter((c) => !c.ok);
  log(`итог: ${R.checks.length - bad.length} из ${R.checks.length}${bad.length ? '; не сошлось: ' + bad.map((c) => c.name).join(' | ') : ''}`);
  process.exit(bad.length ? 1 : R.checks.length > 1 ? 0 : 2);
})().catch((e) => { console.error(e); process.exit(1); });
