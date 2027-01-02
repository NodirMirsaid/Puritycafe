#!/usr/bin/env node
// Проверка стола «Колонны» на живом ведущем (спецификация 22, §12–13; договор — js/war/line/CONTRACT.md).
// Headless Chromium, касания, два экрана: 390×844 и 360×640. На каждом:
//   1. вход через лист «Войско»; сказание «Винчестер, 860» до итога с вводом Запаса; время от входа до итога;
//      «Ещё раз» — бой с другим сидом и другими костями;
//   2. проба боя: стоящий строй и «Доиграть воеводой» (меню «⋯») до итога; разбор «Надо» сходится с числом ведущего;
//   3. проба боя: своя расстановка (касанием и перетаскиванием), негодный строй — отказ строкой; в бою — Приём,
//      Запас и «Навалиться»; отказ ведущего на негодный ход — строкой на месте;
//   4. проба боя: стол закрыли посреди боя — следующий вход продолжает его; отступление — поражение; на 390×844 итог
//      помещается без прокрутки; Знак от Приёма назван после Броска;
//   5. ведущий не ответил — строка об ошибке и «Назад», запасного боя нет.
// Затем бой мира (CONTRACT.md §10), тоже на обоих экранах: новая партия за Уэссекс → первый настоящий бой (Стычка) → бой на
// трёх Колоннах: своя расстановка, Круги с разными Наказами, двойные касания, дни до Круга, уход из-за стола и возврат,
// отданный Наказ, отказ, отступление, итог. Числа стола и итога сверяются с отдельным запросом ведущему; пока летят кости,
// исход не виден нигде, в том числе в вестях; за бой не встаёт ни одного лишнего окна.
// На каждом экране стола: нет ошибок консоли, цели касания от 44 px, текст от 12 px, ничего не выходит за экран и не
// наезжает друг на друга, «Надо» на кнопках — число ведущего (сейчас, после выбора, на момент Броска).
// После каждого хода: ведущему ушёл один вызов, в rounds[] — тот Наказ, который выбрали; пока кости летят, шанс, метки,
// Дух и Мощь — прежние, исхода Круга не видно.
// Подсказки войны (js/war/onboard.js): дата ведущего с ведущим нулём считается началом партии, подсказка — до 15 слов.
// Строй и Круг (23 §9, И1б) — на образце js/war/line/sample-array.json, ведущий подменён: лист «Колода» (имя строя — до трёх
// касаний, карта — до четырёх, негодное объясняется словами ведущего), расстановка строем игрока, в том числе на ступени 0,
// «Запомнить строй», совет воеводы на Круг. На каждом экране Круга: главная кнопка — не воевода, Наказы Колонне видны без
// листа; чисел на экране не больше предела 23 §8 (NUM_MAX); сокращённых имён нет.
// Живая игра И1б (--live; входит и в обычный проход): новая партия за Уэссекс, зов, лист «Колода» — имя строя и карта
// касаниями; перед боем на трёх Колоннах игрок рукой ставит строй войску, накануне читается число кнопки похода. Сверяется:
// стол открылся этим строем, число кнопки равно шапке стола, строй сменён на столе, «Запомнить строй» записал его войску,
// совет — по касанию, бой сыгран до итога.
//
// --words — бюджет слов (docs/play/text-budget.json, 24 §3.2): на образцах ответов ведущего (js/war/line/sample-*.json) и
// на живых боях этого прохода считаются слова экрана Круга (расстановка, Круг до Наказа, выбор, ожидание, Круг после
// Броска) и итога боя; выше предела (battle_round.max, battle_report.max) — проверка падает. Счёт — тот же, что в
// check-pace.js: слова видимого текста окна (innerText) вместе с подписями кнопок, ничего не вычитается. Учебный стол —
// первый бой игрока и сказания (проба боя) — объясняет знаки словами, каждый один раз за бой: строка-указатель ведущего
// (tale.hintRu или help[order]), слово «Мощь» у чисел на картах, слово «Дух» у потери, имена карт на расстановке. Его
// экраны сверяются со своим пределом — FIRST_MAX слов вместе со строкой-указателем; экраны всех следующих боёв — с
// пределом бюджета (battle_round.max). Итог боя — один предел для всех. Экран перестановки карт («Переставить карты»)
// открывает сам игрок — он назван, но в предел не входит.
//
//   node docs/play/check-line.js [--shots <папка>] [--scale 2] [--view 390|360] [--world | --sandbox | --array | --live] [--words]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Код выхода: 0 — всё сошлось, 1 — нет, 2 — проверять нечего (нет сборки, неизвестный --view).
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');
const { reachBattle } = require('./battle-walk.js');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = path.resolve(arg('shots', path.join(DOCS, 'dev', 'screens', 'play-integ')));
const SCALE = Number(arg('scale', 1)) || 1;
const ONLY = arg('view', '');
const WORLD = !process.argv.includes('--sandbox'), SANDBOX = !process.argv.includes('--world');
const ARRAY = process.argv.includes('--array'); // только строй и Круг на образце И1б
const LIVE = process.argv.includes('--live'); // только живая игра: зов, строй, поход, стол, итог
const WORDS = process.argv.includes('--words');
const BUDGET = JSON.parse(fs.readFileSync(path.join(DOCS, 'play', 'text-budget.json'), 'utf8')).screens;
const LIMIT = { battle_round: BUDGET.battle_round.max, battle_report: BUDGET.battle_report.max };
const FIRST_MAX = 80; // экран Круга первого боя и сказания: знаки подписаны словами, объяснение — один раз (решение по пакету Т0)
const NUM_MAX = { deploy: 20, order: 20, deck: 14 }; // чисел на первом экране (23 §8): расстановка, Круг, лист «Колода»
const NUMS = { deploy: [], order: [], deck: [] }, TAPS = { max: 0 }; // наибольшее за проход
const TALLY = { battle_round: [], first: [], battle_report: [], once: [], edit: [] }; // слова экранов этого прохода
const VIEWS = [{ w: 390, h: 844 }, { w: 360, h: 640 }].filter((v) => !ONLY || String(v.w) === ONLY);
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

const R = { checks: [], errors: [], notes: [] };
let TAG = '';
const log = (...a) => console.log('[line]', ...a);
const check = (name, ok, info = '') => { R.checks.push({ name: TAG + ' ' + name, ok: !!ok, info: String(info || '') }); log(ok ? 'да ' : 'НЕТ', TAG, name, info ? '— ' + info : ''); return !!ok; };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** Осмотр стола в браузере: цели касания, размер текста, края экрана, наезды. Возвращает списки нарушений. */
function inspect([vw, vh]) {
  const root = document.querySelector('#window .ln');
  if (!root) return { miss: true };
  const seen = (el) => { const r = el.getBoundingClientRect(); return r.width > 0.5 && r.height > 0.5 && (!el.checkVisibility || el.checkVisibility({ opacityProperty: true, visibilityProperty: true })); };
  const label = (el) => (el.getAttribute('aria-label') || el.textContent || el.className || el.tagName).trim().replace(/\s+/g, ' ').slice(0, 36);
  // свой прокручиваемый предок: то, что в нём, может лежать за краем, если он сам на экране
  const scroller = (el) => { for (let p = el.parentElement; p && p !== root.parentElement; p = p.parentElement) { const cs = getComputedStyle(p); if (/(auto|scroll)/.test(cs.overflowX + ' ' + cs.overflowY) && (p.scrollWidth > p.clientWidth + 1 || p.scrollHeight > p.clientHeight + 1)) return p; } return null; };
  const sheet = root.querySelector('.ln-sheet:not([hidden])');
  const scope = sheet || root;
  const low = [], tiny = [], out = [], over = [];
  for (const b of scope.querySelectorAll('button, a, summary, select, input')) {
    if (!seen(b) || b.classList.contains('ln-sheet__scrim')) continue;
    const r = b.getBoundingClientRect();
    if (r.width < 43.5 || r.height < 43.5) low.push(`${label(b)} ${Math.round(r.width)}×${Math.round(r.height)}`);
    if (b.scrollWidth > b.clientWidth + 1.5 && getComputedStyle(b).overflowX === 'visible') over.push(`надпись шире кнопки: ${label(b)} ${b.scrollWidth} > ${b.clientWidth}`);
  }
  const tw = document.createTreeWalker(scope, NodeFilter.SHOW_TEXT);
  for (let n = tw.nextNode(); n; n = tw.nextNode()) {
    if (!n.nodeValue.trim()) continue;
    const el = n.parentElement;
    if (!el || !seen(el) || el.closest('svg')) continue;
    const fs = parseFloat(getComputedStyle(el).fontSize);
    if (fs < 11.9) tiny.push(`«${n.nodeValue.trim().slice(0, 24)}» ${fs}px`);
  }
  for (const el of scope.querySelectorAll('*')) {
    if (!seen(el) || el.closest('svg') || el.classList.contains('dk-fly') || el.closest('.dk-fly')) continue;
    if (scroller(el)) continue;
    const r = el.getBoundingClientRect();
    if (r.left < -1 || r.right > vw + 1 || r.top < -1 || r.bottom > vh + 1) out.push(`${label(el)} [${Math.round(r.left)},${Math.round(r.top)}–${Math.round(r.right)},${Math.round(r.bottom)}]`);
  }
  // части стола идут сверху вниз и не наезжают друг на друга; в Колонне — тоже
  const stackOf = (box, name) => {
    const kids = [...box.children].filter((k) => seen(k) && getComputedStyle(k).position !== 'absolute');
    for (let i = 1; i < kids.length; i++) { const a = kids[i - 1].getBoundingClientRect(), c = kids[i].getBoundingClientRect(); if (c.top < a.bottom - 1.5) over.push(`${name}: ${label(kids[i - 1])} ↔ ${label(kids[i])} на ${Math.round(a.bottom - c.top)} px`); }
  };
  if (!sheet) {
    const main = root.querySelector('.ln-main');
    stackOf(main, 'стол');
    // ни одна часть стола не шире и не выше своего места; прокручиваться вправе только итог боя
    for (const k of main.children) if (seen(k) && !k.classList.contains('ln-report') && (k.scrollHeight > k.clientHeight + 1.5 || k.scrollWidth > k.clientWidth + 1.5) && !k.classList.contains('ln-hand') && !k.classList.contains('ln-hint')) over.push(`${label(k).slice(0, 18)} не помещается: ${k.scrollWidth}×${k.scrollHeight} в ${k.clientWidth}×${k.clientHeight}`);
    // на карте Колонны: значок рода, лицо вожака, имя, число Мощи и стопка остальных карт не закрывают друг друга
    for (const st of root.querySelectorAll('.ln-stack')) {
      const bits = [...st.querySelectorAll('.ln-suit, .ln-art__lead, .ln-stack__name, .ln-stack__pw, .ln-stack__more, .ln-stack__pile')].filter(seen);
      for (let i = 0; i < bits.length; i++) for (let j = i + 1; j < bits.length; j++) {
        const a = bits[i].getBoundingClientRect(), c = bits[j].getBoundingClientRect();
        const x = Math.min(a.right, c.right) - Math.max(a.left, c.left), y = Math.min(a.bottom, c.bottom) - Math.max(a.top, c.top);
        if (x > 1 && y > 1) over.push(`карта «${label(st).slice(0, 22)}»: ${bits[i].className} ↔ ${bits[j].className} на ${Math.round(x)}×${Math.round(y)} px`);
      }
    }
    // отметка карты руки (галочка, песочные часы) не закрывает её слов: сверяются прямоугольники самих строк текста
    for (const card of root.querySelectorAll('.ln-hand .ln-card')) {
      const mark = [...card.querySelectorAll('.ln-card__mark')].find(seen); if (!mark) continue;
      const a = mark.getBoundingClientRect(), tw2 = document.createTreeWalker(card, NodeFilter.SHOW_TEXT);
      for (let n = tw2.nextNode(); n; n = tw2.nextNode()) {
        if (!n.nodeValue.trim() || !seen(n.parentElement) || n.parentElement.closest('svg')) continue;
        const rg = document.createRange(); rg.selectNodeContents(n);
        for (const c of rg.getClientRects()) { const x = Math.min(a.right, c.right) - Math.max(a.left, c.left), y = Math.min(a.bottom, c.bottom) - Math.max(a.top, c.top); if (x > 1 && y > 1) { over.push(`карта руки «${label(card).slice(0, 22)}»: отметка закрывает «${n.nodeValue.trim().slice(0, 14)}» на ${Math.round(x)}×${Math.round(y)} px`); break; } }
      }
    }
    // имя Колонны видно целиком и не закрыто картой
    for (const nm of root.querySelectorAll('.ln-lane__name')) { if (!seen(nm)) continue; if (nm.scrollWidth > nm.clientWidth + 1.5) over.push(`имя Колонны обрезано: ${nm.textContent}`); const a = nm.getBoundingClientRect(), st = nm.parentElement.querySelector('.ln-stack'); if (st) { const c = st.getBoundingClientRect(); if (c.top < a.bottom - 1.5) over.push(`имя Колонны «${nm.textContent}» под картой на ${Math.round(a.bottom - c.top)} px`); } }
    for (const lane of root.querySelectorAll('.ln-lane, .ln-dlane')) { stackOf(lane, 'Колонна'); if (lane.scrollHeight > lane.clientHeight + 1.5 && lane.classList.contains('ln-lane')) over.push(`Колонна не вмещает карты: ${lane.scrollHeight} > ${lane.clientHeight}`); }
    const hand = root.querySelector('.ln-hand'); if (hand && hand.scrollWidth > hand.clientWidth + 1) over.push(`рука шире экрана: ${hand.scrollWidth} > ${hand.clientWidth}`);
  }
  const bad = /undefined|NaN|\[object|\bnull\b/.test(scope.innerText);
  // «Надо» на кнопках сверяется с полями ведущего: сейчас, после выбранного Наказа, для нового строя, на момент Броска
  const need = [], T = root._ln, b = T.drv && T.drv.battle, btns = sheet ? [] : [...root.querySelectorAll('.ln-need')];
  const s = T.stage === 'order' ? T.sel : null, at = T.target;
  const src = !s ? null : s.type === 'unit' ? b.reserve.find((u) => u.id === s.id) : s.type === 'card' ? b.hand.find((c) => c.id === s.id) : b.orders.find((o) => o.kind === s.id);
  const after = (col) => { // чего ждать в Колонне col; null — число не меняется
    if (!src) return null;
    if (s.type === 'unit') { const x = src.ifEnter.find((y) => y.col === col); return x && (at == null || at === col) ? x.need : null; }
    if (s.type === 'card' && !src.cols.length) return null;
    const x = (src.ifCol || []).find((y) => y.col === (at == null ? col : at)); return x && x.needs ? x.needs[col] : null;
  };
  for (const el of btns) {
    const col = Number(el.dataset.col), c = b.cols.find((x) => x.col === col), roll = T.rev && T.rev.round.rolls.find((x) => x.col === col);
    const pv = T.stage === 'deploy' && T.pv && T.pv.ok ? T.pv.cols.find((x) => x.col === col) : null, n = after(col);
    const want = roll ? roll.need : pv ? pv.need : n != null ? n : c.need, was = el.querySelector('.ln-need__num s');
    const got = el.querySelector('.ln-need__num b').textContent.trim();
    if (got !== want + '+') need.push(`${c.nameRu}: на кнопке ${got}, у ведущего ${want}+`);
    if (was && was.textContent.trim() !== c.need + '+') need.push(`${c.nameRu}: «было» ${was.textContent.trim()}, у ведущего ${c.need}+`);
  }
  // низ Круга: чем главная кнопка ходит и сколько Наказов Колонне видно без листа
  const foot = root.querySelector('.ln-foot'), prime = foot && [...foot.querySelectorAll('.mk-btn--primary')].filter(seen).map((e) => e.dataset.ln);
  const low3 = T.stage === 'order' && !sheet ? { prime, auto: [...root.querySelectorAll('[data-ln=auto]')].filter(seen).length, want: b.orders.filter((o) => !['none', 'auto'].includes(o.kind)).length, seen: [...root.querySelectorAll('.ln-foot [data-type=order]')].filter(seen).length, idle: !T.sel && !T.ask && !(b.world && b.world.orderGiven) } : null;
  return { foot: low3, needs: btns.length, need, low: [...new Set(low)], tiny: [...new Set(tiny)], out: [...new Set(out)].slice(0, 6), over, bad };
}

/** Что сейчас на столе — читается из состояния стола (это проверка, ей можно смотреть и в state). */
function peek() {
  const r = document.querySelector('#window .ln');
  if (!r || !r._ln) return null;
  const T = r._ln, b = T.drv && T.drv.battle;
  const txt = (s) => { const e = r.querySelector(s); return e ? e.textContent.trim() : ''; };
  const ch = r.querySelector('.ln-chance'), nums = (t) => (String(t).match(/\d+/g) || []).join();
  return {
    stage: T.stage, busy: T.busy, edit: !!T.edit, flying: !!(T.rev && !T.rev.done), tale: T.tale,
    phase: b && b.phase, round: b && b.round, rounds: b ? (b.rounds || []).length : 0, decided: b && b.decided,
    seed: b && b.state ? String(b.state.seed) : null, won: b && b.report ? b.report.won : null,
    dice: b ? (b.rounds || []).flatMap((x) => (x.rolls || []).flatMap((y) => y.dice)) : [],
    myOrders: b ? (b.rounds || []).map((x) => ((x.orders || []).find((o) => o.side === b.me) || {}).kind) : [],
    needs: b ? b.cols.map((c) => c.need) : [], hint: txt('.ln-hint'), hintBad: !!r.querySelector('.ln-hint.is-bad'),
    hand: b ? (b.hand || []).map((c) => ({ id: c.id, ok: c.ok, cols: c.cols })) : [], reserve: b ? (b.reserve || []).map((u) => u.id) : [],
    orders: b ? (b.orders || []).map((o) => o.kind) : [], canRetreat: b && b.canRetreat,
    lay: T.lay ? { cols: T.lay.cols, reserve: T.lay.reserve } : null, pv: T.pv ? { ok: T.pv.ok, why: T.pv.whyNotRu } : null,
    auto: b && b.deploy ? b.deploy.auto : null, calls: window.__orders || 0,
    last: b && b.rounds && b.rounds.length ? b.rounds[b.rounds.length - 1].orders.find((o) => o.side === b.me) : null,
    // то, что выдаёт исход: шанс, метки, Дух, Мощь, цвет Колонн и список Бросков
    face: { chance: ch ? ch.getAttribute('aria-label') : '', marks: [...r.querySelectorAll('.ln-lane')].map((l) => [...l.querySelectorAll('.ln-mark:not(.ln-mark--arrow)')].map((m) => m.textContent.trim())), morale: [...r.querySelectorAll('.ln-side__mor > b')].map((e) => e.textContent), power: [...r.querySelectorAll('.ln-lane .ln-stack__pw b')].map((e) => e.textContent) },
    tells: r.querySelectorAll('.ln-lane.is-won, .ln-lane.is-lost, [data-res].is-shown').length, chanceNow: b ? b.chanceTextRu : '',
    // шанс на виду: короткая форма слов ведущего — числа те же, первое слово то же (или вся строка ведущего как есть)
    chanceSeen: ch ? ch.textContent.trim().replace(/\s+/g, ' ') : '', chanceFair: !!ch && !!b && (ch.textContent.trim() === b.chanceTextRu || (nums(ch.textContent) === nums(b.chanceTextRu) && b.chanceTextRu.startsWith(ch.textContent.trim().split(/\s+/)[0]))),
  };
}

/**
 * Слова экрана стола — тем же счётом, что check-pace.js (видимый текст окна с подписями кнопок). kind — к какому пределу
 * экран относится: battle_round (расстановка, Круг, выбор, ожидание, Бросок), battle_report (итог) или '' (вступление,
 * отказ ведущего, открытый лист, экран перестановки). once — слова строки-указателя первого боя (слова ведущего).
 */
function wordsNow() {
  const W = (t) => (String(t).match(/[\p{L}\p{N}][\p{L}\p{N}’'\-]*/gu) || []).length;
  const w = document.querySelector('#window'), r = w && w.querySelector('.ln');
  if (!r || !r._ln || !r._ln.drv) return null;
  const T = r._ln, b = T.drv.battle, sheet = r.querySelector('.ln-sheet:not([hidden])');
  const hintEl = [...r.querySelectorAll('.ln-hint')].find((e) => e.getClientRects().length), hint = hintEl ? hintEl.innerText : '';
  const lines = [b.tale && b.tale.hintRu, ((b.help || []).find((h) => h.id === 'order') || {}).textRu].filter(Boolean);
  const once = lines.find((t) => hint.includes(t)) || '';
  const all = W(w.innerText), more = !!r.querySelector('.mk-more.is-open');
  const kind = sheet || more || T.stage === 'intro' || T.stage === 'fail' || T.stage === 'load' || hintEl && hintEl.classList.contains('is-bad') ? '' : T.stage === 'done' ? 'battle_report' : T.stage === 'deploy' && T.edit ? 'edit' : 'battle_round';
  return { kind, all, once: W(once), teach: r.dataset.teach === '1', stage: T.stage, text: w.innerText.replace(/\s*\n\s*/g, ' / ') };
}
/**
 * Числа видимой части экрана (23 §8): «N из 100» — одно число; дата и «из 100» подписи не в счёт; число совета, которое уже
 * есть на столе, не повторяется. И сокращённые имена — слово с точкой внутри имени карты, строя или Приёма.
 */
function numbersNow(sel) {
  const root = document.querySelector(sel); if (!root) return null;
  const vh = innerHeight, vw = innerWidth, sheet = root.querySelector('.ln-sheet:not([hidden])');
  const tw = document.createTreeWalker(sheet || root, NodeFilter.SHOW_TEXT), bits = [], advice = [];
  for (let n = tw.nextNode(); n; n = tw.nextNode()) {
    const el = n.parentElement; if (!n.nodeValue.trim() || !el || (el.checkVisibility && !el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) || el.closest('svg, .dk-fly')) continue;
    const g = document.createRange(); g.selectNodeContents(n); const r = g.getBoundingClientRect();
    if (r.width < 0.5 || r.bottom <= 1 || r.top >= vh - 1 || r.right <= 1 || r.left >= vw - 1) continue;
    (el.closest('.ln-hint') ? advice : bits).push(n.nodeValue);
  }
  const MON = 'январ|феврал|март|апрел|ма[яй]|июн|июл|август|сентябр|октябр|ноябр|декабр';
  const pull = (t) => (t.replace(/\u202f/g, '').replace(new RegExp('\\d+\\s+(' + MON + ')[а-я]*(\\s+\\d{3,4})?', 'g'), ' ').replace(/(\d+)([^\d]{1,12})из 100/g, '$1$2').replace(/из 100/g, ' ').match(/\d+/g) || []);
  const on = pull(bits.join(' ')), more = pull(advice.join(' ')).filter((x) => !on.includes(x));
  const names = [...root.querySelectorAll('.ln-stack__name, .ln-drow__name, .ln-card__name, .ln-form span, .warr__card, .warr__form, .warr__name, .ln-lane__name')].map((e) => e.textContent.trim());
  return { n: on.length + more.length, list: on.concat(more).join(' '), short: names.filter((t) => /\p{L}\./u.test(t)) };
}
function countNums(name, kind, m) {
  if (!m) return;
  NUMS[kind].push(m.n);
  check(`${name}: чисел на экране не больше ${NUM_MAX[kind]}`, m.n <= NUM_MAX[kind], `${m.n}: ${m.list}`);
  check(`${name}: сокращённых имён нет`, !m.short.length, m.short.join(' | '));
}
/** Записать слова экрана; с --words — сверить с пределом: у учебного стола (первый бой, сказание) он свой. */
function tally(name, m) {
  if (!m || !m.kind) return;
  if (m.kind === 'edit') { TALLY.edit.push(m.all); return; }
  const first = m.kind === 'battle_round' && m.teach, lim = first ? FIRST_MAX : LIMIT[m.kind];
  TALLY[first ? 'first' : m.kind].push(m.all);
  if (m.once) TALLY.once.push(m.once);
  if (WORDS) check(`${name}: слов не больше ${lim} (${first ? 'Круг первого боя и сказания' : BUDGET[m.kind].ru})`, m.all <= lim, `${m.all}${m.once ? `, из них строка-указатель ${m.once}` : ''}${m.all > lim ? ' — ' + m.text.slice(0, 700) : ''}`);
}

/** Общие руки обеих проверок: снимок, взгляд на стол, ожидание, касание, осмотр. name0 — начало имени снимка. */
function kit(page, view, name0) {
  let n = 0;
  const shot = async (name) => { await page.waitForTimeout(260); await page.screenshot({ path: path.join(SHOTS, `${name0}-${view.w}-${String(++n).padStart(2, '0')}-${name}.png`), scale: SCALE > 1 ? 'device' : 'css' }); };
  const st = () => page.evaluate(peek);
  const until = async (fn, ms = 8000, what = '') => { const t0 = Date.now(); for (;;) { const s = await st(); if (s && fn(s)) return s; if (Date.now() - t0 > ms) throw new Error(`не дождались: ${what || fn} (стадия ${s && s.stage})`); await sleep(40); } };
  // стол нарочно не слушает касаний первые 300 мс после смены шага (второй тап двойного касания) — человек так быстро и не тапает
  const ready = () => page.waitForFunction(() => { const r = document.querySelector('#window .ln'); return !r || !r._ln || performance.now() - (r._ln.tapAt || -1e9) > 310; }, null, { timeout: 3000 });
  const tap = async (sel, opt = {}) => { await ready(); const l = page.locator('#window .ln ' + sel).filter({ visible: true }).first(); await l.tap({ timeout: 6000, ...opt }); };
  const lint = async (name) => {
    await page.waitForTimeout(300);
    const r = await page.evaluate(inspect, [view.w, view.h]);
    if (r.miss) { check(`${name}: стол на экране`, false); return; }
    const w = await page.evaluate(wordsNow); tally(name, w);
    if (w && w.kind === 'battle_round' && ['deploy', 'order'].includes(w.stage)) countNums(name, w.stage, await page.evaluate(numbersNow, '#window .ln'));
    if (r.foot) {
      check(`${name}: главная кнопка — ход игрока, а не воевода`, !r.foot.auto && r.foot.prime.every((x) => ['play', 'roll', 'wait'].includes(x)), r.foot.prime.join(',') || 'главной нет: Наказ не выбран');
      if (r.foot.idle) check(`${name}: Наказы Колонне видны без листа`, r.foot.seen === r.foot.want, `${r.foot.seen} из ${r.foot.want}`);
    }
    check(`${name}: цели касания от 44 px`, !r.low.length, r.low.join(' | '));
    check(`${name}: текст от 12 px`, !r.tiny.length, r.tiny.join(' | '));
    check(`${name}: ничего не выходит за экран`, !r.out.length, r.out.join(' | '));
    check(`${name}: части стола не наезжают`, !r.over.length, r.over.join(' | '));
    check(`${name}: без заглушек в тексте`, !r.bad);
    if (r.needs) check(`${name}: «Надо» на кнопках — от ведущего`, !r.need.length, r.need.join(' | ') || `кнопок ${r.needs}`);
  };
  /** Расстановка открывается строем воеводы; карты двигают после «Переставить». */
  const edit = async () => { const s = await st(); if (s && s.stage === 'deploy' && !s.edit) { await tap('[data-ln=d-edit]'); await until((x) => x.edit, 3000, 'экран перестановки'); await page.waitForTimeout(320); } };
  return { shot, st, until, tap, lint, edit };
}

/**
 * Образцы ответов ведущего (js/war/line/sample-battle.json, sample-world-battle.json): каждый объект боя из них стол
 * показывает как есть — расстановку, Круг или итог, — и слова экрана сверяются с пределом. Вызовов ведущему нет.
 */
async function runSamples(page, view) {
  const got = await page.evaluate(async (wordsSrc) => {
    const wordsNow = new Function('return (' + wordsSrc + ')')();
    const out = [], wait = (ms) => new Promise((r) => setTimeout(r, ms));
    const isBattle = (x) => !!x && typeof x === 'object' && Array.isArray(x.cols) && Array.isArray(x.sides);
    for (const file of ['sample-battle.json', 'sample-world-battle.json', 'sample-array.json']) {
      const j = await (await fetch('./js/war/line/' + file)).json();
      let n = 0;
      for (const st of j.steps) {
        const list = (Array.isArray(st.response) ? st.response : [st.response]).filter(isBattle);
        for (const b of list) {
          if (b.refusalRu) continue; // отказ ведущего — строка об ошибке, не экран Круга
          MK.openWindow({ kind: 'line_battle', drv: { battle: b, report: b.report || null, live: !!b.world, resumed: false } });
          await wait(60);
          const r = document.querySelector('#window .ln');
          for (let i = 0; i < 6 && r && r._ln.stage === 'intro'; i++) { r._ln.tapAt = -1e9; r.querySelector('[data-ln=intro-next]').click(); await wait(30); }
          await wait(120);
          const m = wordsNow();
          out.push({ name: `${file.replace('.json', '')} · шаг ${++n} «${st.noteRu || st.name}»`, m });
          MK.ACT['win-close'](); await wait(40);
        }
      }
    }
    return out;
  }, wordsNow.toString());
  for (const g of got) tally(`образец ${g.name}`, g.m);
  check('образцы: стол показал расстановку, Круги и итог', got.filter((g) => g.m && g.m.kind === 'battle_round').length >= 6 && got.filter((g) => g.m && g.m.kind === 'battle_report').length >= 3, `экранов ${got.length}: ${got.map((g) => (g.m ? g.m.stage + ' ' + g.m.all : 'нет')).join(', ')}`);
}

/**
 * Строй и Круг на образце И1б (js/war/line/sample-array.json): ключи array{}, deploy.mine, formations, adviser, advice.
 * Ведущий подменён ответами образца; страница настоящая. Считаются касания каждого пути.
 */
async function runArray(page, view) {
  const { shot, st, until, tap, lint } = kit(page, view, 'line-array');
  const ids = await page.evaluate(async () => {
    const j = await (await fetch('./js/war/line/sample-array.json')).json(), S = j.steps, by = (n) => S.filter((x) => x.name === n).map((x) => x.response);
    const h = MK.host, was = { query: h.query, forecast: h.forecast, submit: h.submit };
    const me = MK.st.war.armies.find((a) => a.rel === 'mine'), X = window.__arr = { j: by, sent: [], was, id: me.id, army: by('army')[0], previews: 0 };
    // на зерне образца у войска годны все строи, а предупреждения нет: оба случая подставлены словами ведущего (LineArrayView.cs)
    Object.assign(X.army.array.formations.find((f) => f.id === 'two_hosts'), { ok: false, whyNotRu: 'Для строя «Два полка» нужно не меньше четырёх карт', cols: null, reserve: [] });
    for (const [b] of by('battles').filter((x) => x[0].phase === 'deploy')) { const w = b.deploy.formations.find((f) => f.ok && f.id !== b.deploy.mine.formation); w.chance = b.deploy.adviser.chance - 8; w.warnRu = 'на 8 хуже, чем у воеводы'; }
    const extra = (advice) => S.push({ name: 'battles', response: [{ ...structuredClone(by('battles')[3][0]), advice: { ...by('battles')[3][0].advice, ...advice } }] });
    extra({ kind: 'none', col: null, unit: null, card: null, textRu: 'Без Наказа: другой Наказ сейчас не лучше', whyRu: null }); extra({ open: true }); // шаги 6 и 7 боёв
    Object.assign(by('battles')[7][0], { step: 2, hand: [] }); // на ступенях раскрытого совета Приёмов ещё нет
    h.query = async function (k, a) { const r = await was.query.call(h, k, a); return k === 'army' && a && a.id === X.id ? (X.army ? { ...r, units: X.army.units, array: X.army.array } : { ...r, array: undefined }) : r; };
    h.forecast = async function (k, a) {
      if (k !== 'array_preview') return was.forecast.call(h, k, a);
      X.previews++;
      const [ok, no] = by('array_preview'), f = a.formation && X.army.array.formations.find((y) => y.id === a.formation), c = f ? f.cols : a.cols;
      if (c.some((l) => !l.length)) return no;
      return { ...ok, cols: c, reserve: f ? f.reserve : a.reserve, colsPower: X.pw || ok.colsPower };
    };
    h.submit = async function (c) { if (c.kind !== 'set_array') return was.submit.call(h, c); X.sent.push(c); return { status: 'queued' }; };
    return { army: me.id, n: me.men };
  });
  // ── Лист «Колода»: от войска на карте до строя ──
  let taps = 0;
  const press = async (loc) => { taps++; await loc.scrollIntoViewIfNeeded().catch(() => {}); await loc.tap({ timeout: 6000 }); await page.waitForTimeout(200); };
  const openCard = async () => { await page.evaluate(() => MK.ACT['close-sheet']()); await page.waitForTimeout(300); taps = 1; await page.evaluate((id) => { const e = document.querySelector(`[data-act=war-chip][data-army="${id}"], [data-army="${id}"][data-act]`); if (!e) throw new Error('фишки войска на ленте нет'); e.click(); }, ids.army); await page.locator('.armycard__acts').waitFor({ state: 'visible', timeout: 6000 }); await page.locator('.armycard__acts [data-arr=open]').waitFor({ state: 'visible', timeout: 6000 }); await page.waitForTimeout(300); };
  const block = () => page.evaluate(() => { const r = document.querySelector('#sheet-body .warr'), box = document.querySelector('#sheet-body').getBoundingClientRect(), v = (e) => e.getClientRects().length; if (!r) return null; const b = r.getBoundingClientRect(); return { say: r.querySelector('.warr__say').innerText.trim(), bad: r.querySelector('.warr__say').classList.contains('is-bad'), on: [...r.querySelectorAll('.warr__form.is-on')].map((e) => e.dataset.id).join(), cols: [...r.querySelectorAll('.warr__col')].map((c) => [...c.querySelectorAll('.warr__card')].map((e) => Number(e.dataset.id))), pw: [...r.querySelectorAll('.warr__pw b')].map((e) => e.textContent), put: r.querySelectorAll('.warr__put').length, top: Math.round(b.top - box.top), wide: r.scrollWidth - r.clientWidth, low: [...r.querySelectorAll('button')].filter((e) => v(e) && (e.getBoundingClientRect().height < 43.5 || e.getBoundingClientRect().width < 43.5)).map((e) => e.textContent), cut: [...r.querySelectorAll('button')].filter((e) => e.scrollWidth > e.clientWidth + 1).map((e) => e.textContent), tiny: [...r.querySelectorAll('*')].filter((e) => v(e) && e.textContent.trim() && parseFloat(getComputedStyle(e).fontSize) < 12).length }; });
  const X = (k) => page.evaluate((q) => window.__arr[q], k);
  await openCard(); await shot('kartochka');
  const row = await page.evaluate(() => [...document.querySelectorAll('.armycard__acts .mk-btn')].map((e) => ({ t: e.textContent, over: e.scrollWidth - e.clientWidth, h: e.getBoundingClientRect().height })));
  check('карточка войска: кнопка «Строй» рядом с «Составом», надписи целиком', row.some((x) => x.t === 'Строй') && row.every((x) => x.over <= 1 && x.h >= 44), JSON.stringify(row));
  await press(page.locator('.armycard__acts [data-arr=open]'));
  await page.locator('#sheet-body .warr').waitFor({ state: 'visible', timeout: 6000 }); await page.waitForTimeout(700);
  let b = await block();
  const army = await X('army');
  check('лист «Колода»: блок «Строй» на виду, три Колонны, Мощь — от ведущего', b && b.top > -8 && b.top < 200 && b.cols.length === 3 && JSON.stringify(b.cols) === JSON.stringify(army.array.cols) && b.pw.join() === army.array.colsPower.join(), JSON.stringify(b));
  check('лист «Колода»: цели от 44 px, текст от 12 px, ничего не обрезано', !b.low.length && !b.cut.length && !b.tiny && b.wide <= 1, JSON.stringify({ low: b.low, cut: b.cut, tiny: b.tiny, wide: b.wide }));
  countNums('лист «Колода»', 'deck', await page.evaluate(numbersNow, '#sheet')); await shot('koloda');
  const first = army.array.formations.find((f) => f.ok && f.id !== army.array.formation), off = army.array.formations.find((f) => !f.ok);
  await press(page.locator(`.warr__form[data-id=${first.id}]`)); await page.waitForTimeout(200);
  b = await block(); let sent = await X('sent');
  check('строй вне боя — не больше трёх касаний от карты, один приказ set_array', taps <= 3 && sent.length === 1 && sent[0].formation === first.id && b.on === first.id && !b.bad, `касаний ${taps}; ${JSON.stringify(sent)}; ${b.say}`);
  R.notes.push(`${TAG}: касаний до строя вне боя — ${taps} (войско, «Строй», имя строя)`);
  await shot('koloda-stroy');
  await press(page.locator(`.warr__form[data-id=${off.id}]`)); b = await block();
  check('негодный строй в листе: касание отвечает причиной ведущего, приказа нет', b.bad && b.say.includes(off.whyNotRu) && (await X('sent')).length === 1, b.say); await shot('koloda-negoden');
  // два строя с одной раскладкой: выбор игрока виден по имени и тогда, когда карты не сдвинулись, а ведущий ещё не записал его
  const twin = await page.evaluate((id) => { const A = window.__arr.army.array, f = A.formations.find((y) => y.id === id); f.was = { cols: f.cols, reserve: f.reserve }; f.cols = structuredClone(A.cols); f.reserve = structuredClone(A.reserve); window.__arr.sent.length = 0; return { id, now: A.formation }; }, first.id);
  await openCard(); await press(page.locator('.armycard__acts [data-arr=open]')); await page.locator('#sheet-body .warr').waitFor({ state: 'visible' }); await page.waitForTimeout(600);
  await press(page.locator(`.warr__form[data-id=${twin.now}]`)); await press(page.locator(`.warr__form[data-id=${twin.id}]`)); b = await block(); const twice = [b.on];
  await page.evaluate((id) => MK.openSheet('army', id), ids.army); await page.waitForTimeout(600); b = await block(); twice.push(b.on);
  await page.evaluate((id) => { window.__arr.army.array.formation = id; MK.openSheet('army', window.__arr.id); }, twin.id); await page.waitForTimeout(600); b = await block(); twice.push(b.on);
  check('два строя с одной раскладкой: отметка — у выбранного, до записи и после', twice.every((x) => x === twin.id) && (await X('sent')).pop().formation === twin.id, `${twin.now} → ${twin.id}: ${twice.join(', ')}`);
  await page.evaluate((t) => { const A = window.__arr.army.array; A.formation = t.now; Object.assign(A.formations.find((y) => y.id === t.id), A.formations.find((y) => y.id === t.id).was); }, twin);
  // карта: войско → «Строй» → карта → место
  await page.evaluate(() => { window.__arr.sent.length = 0; }); await openCard(); await press(page.locator('.armycard__acts [data-arr=open]')); await page.locator('#sheet-body .warr').waitFor({ state: 'visible' }); await page.waitForTimeout(600);
  b = await block(); const from = b.cols.findIndex((c) => c.length > 1), id = b.cols[from][b.cols[from].length - 1], to = (from + 1) % 3;
  await press(page.locator(`.warr__card[data-id="${id}"]`)); b = await block();
  check('карта выбрана: места названы кнопками «сюда»', b.put === 3, `кнопок ${b.put}; ${b.say}`); await shot('koloda-karta');
  await press(page.locator(`.warr__put[data-to="${to}"]`)); b = await block(); sent = await X('sent');
  check('карта вне боя — не больше четырёх касаний от карты, один приказ set_array', taps <= 4 && sent.length === 1 && sent[0].cols[to].includes(id) && b.cols[to].includes(id) && b.pw.join() === (await page.evaluate(() => window.__arr.j('array_preview')[0].colsPower.join())), `касаний ${taps}; ${JSON.stringify(sent)}; Мощь ${b.pw.join()}`);
  R.notes.push(`${TAG}: касаний до перекладки карты вне боя — ${taps} (войско, «Строй», карта, место)`); await shot('koloda-perelozhena');
  // пустая Колонна: причина ведущего, приказа нет, карты стоят как поставлены
  const one = b.cols.findIndex((c) => c.length === 1);
  if (check('есть Колонна с одной картой — есть чем её опустошить', one >= 0)) {
    await press(page.locator(`.warr__card[data-id="${b.cols[one][0]}"]`)); await press(page.locator(`.warr__put[data-to="${(one + 1) % 3}"]`)); b = await block();
    check('негодная перекладка: причина — словами ведущего, приказа нет', b.bad && b.say.includes('В каждой Колонне') && (await X('sent')).length === 1, b.say); await shot('koloda-otkaz');
    await press(page.locator('.warr__undo')); b = await block(); check('«Вернуть как было»: строй ведущего на месте', !b.bad && b.cols.every((c) => c.length > 0));
  }
  await page.locator('.warr__about').scrollIntoViewIfNeeded(); await page.locator('.warr__about').tap(); await page.waitForTimeout(150);
  check('«О строях»: у каждого строя — откуда слова', await page.evaluate(() => { const A = window.__arr.army.array.formations, t = document.querySelector('.warr__src').innerText; return A.every((f) => t.includes(f.sourceRu)); })); await shot('koloda-o-stroyah');
  // войско в бою: строй не сменить, сказано почему; нет ключа array — нет и блока
  await page.evaluate(() => { const X = window.__arr; X.army = X.j('army')[2]; MK.ACT['close-sheet'](); }); await page.waitForTimeout(200);
  await page.evaluate((id) => MK.openSheet('army', id), ids.army); await page.locator('#sheet-body .warr').waitFor({ state: 'visible' }); await page.waitForTimeout(300);
  // черновик негодного строя принадлежит тому же войску: сбрасывается вместе с отказом ведущего
  await page.locator('.warr__card').first().tap(); await page.waitForTimeout(150); b = await block();
  check('войско в бою: касание карты отвечает причиной ведущего', b.bad && b.say.includes('Войско в бою'), b.say);
  await page.evaluate(() => { window.__arr.army = null; MK.ACT['close-sheet'](); }); await page.evaluate((id) => MK.openSheet('army', id), ids.army); await page.waitForTimeout(500);
  check('нет ключа array (прежний ведущий): лист прежний, блока нет', await page.evaluate(() => !document.querySelector('#sheet-body .warr') && !!document.querySelector('#sheet-body .ugrid')));
  await page.evaluate(() => { const h = MK.host; Object.assign(h, window.__arr.was); MK.ACT['close-sheet'](); });

  // ── Стол: расстановка строем игрока ──
  const open = async (note) => { await page.evaluate((note) => {
    const bs = window.__arr.j('battles').map((x) => x[0]), b = bs.find((x, i) => i === note), pv0 = window.__arr.j('deploy_preview')[0];
    const D = window.__drv = { battle: b, report: null, live: !!b.world, resumed: false, sent: [],
      preview: async (lay) => { const no = lay.cols.some((c) => !c.length); const f = b.deploy.formations.concat(b.deploy.adviser).find((y) => y.cols && JSON.stringify(y.cols) === JSON.stringify(lay.cols)); return no ? { ok: false, whyNotRu: 'В каждой Колонне нужна хотя бы одна карта' } : { ...pv0, ok: true, chanceTextRu: b.chanceTextRu.replace(/\d+/, f ? f.chance : 8), cols: pv0.cols.map((c, i) => ({ ...c, col: i })) }; },
      deploy: async (x) => { D.sent.push(x); return { ok: false, error: 'образец: дальше боя нет' }; }, order: async (x) => { D.sent.push(x); return { ok: false, error: 'образец: дальше боя нет' }; }, wait: async () => ({ ok: false, error: '' }) };
    MK.openWindow({ kind: 'line_battle', drv: D });
  }, note); await page.waitForSelector('#window .ln'); await page.waitForTimeout(450); for (let i = 0; i < 4 && (await st()).stage === 'intro'; i++) { await tap('[data-ln=intro-next]'); await sleep(80); } };
  const close = async () => { await page.evaluate(() => MK.ACT['win-close']()); await page.waitForTimeout(250); };
  const same = (x, y) => JSON.stringify(x.cols.map((c) => c.slice().sort())) === JSON.stringify(y.cols.map((c) => c.slice().sort()));
  for (const [i, what] of [[0, 'расстановка строем игрока'], [1, 'ступень 0: расстановка']]) {
    await open(i); await lint(what); await shot(i ? 'stupen-0' : 'rasstanovka');
    const D = await page.evaluate(() => { const b = window.__drv.battle, r = document.querySelector('#window .ln'), v = (q) => [...r.querySelectorAll(q)].filter((e) => e.getClientRects().length); return { step: b.step, d: b.deploy, forms: v('.ln-form[data-ln=d-form]').map((e) => e.innerText.replace(/\s+/g, ' ').trim()), go: v('.mk-btn--primary').map((e) => e.dataset.ln).join(), edit: v('[data-ln=d-edit]').length, adv: v('[data-ln=d-auto]').length, keep: v('[data-ln=d-keep]').length }; });
    let s = await st();
    check(`${what}: стоит строй игрока, ряд строёв с шансом ведущего, «В бой» — главная`, same(s.lay, D.d.mine) && D.forms.length === D.d.formations.length && D.d.formations.every((f, k) => D.forms[k].includes(f.nameRu) && (f.ok === false || D.forms[k].includes('выбран') || D.forms[k].includes(String(f.chance)))) && D.go === 'd-go' && D.edit === 1 && D.adv === 1 && D.keep === 1, JSON.stringify({ forms: D.forms, go: D.go }));
    if (i) check('расстановка открыта на ступени 0', D.step === 0 && D.edit === 1 && D.forms.length > 0, `ступень ${D.step}`);
    await tap('[data-ln=d-about]'); await lint('лист «О строях»'); await shot('o-stroyah');
    check('лист «О строях»: источники слов и слабое место — строки ведущего', await page.evaluate(() => { const t = document.querySelector('#window .ln-sheet').innerText, d = window.__drv.battle.deploy; return d.formations.every((f) => t.includes(f.sourceRu)) && t.includes(d.worstRu); }));
    await tap('.ln-x'); await sleep(320);
    const f = D.d.formations.find((x) => x.ok && x.id !== D.d.mine.formation && x.warnRu), no = D.d.formations.find((x) => !x.ok);
    await tap(`.ln-form[data-id=${no.id}]`); await sleep(120); s = await st();
    check(`${what}: негодный строй объясняет причину словами ведущего`, s.hintBad && s.hint.includes(no.whyNotRu) && same(s.lay, D.d.mine), s.hint);
    await sleep(320); await tap(`.ln-form[data-id=${f.id}]`); s = await until((x) => !x.busy && x.pv, 3000, 'прогноз строя');
    check(`${what}: строй сменён одним касанием, предупреждение — слова ведущего`, same(s.lay, f) && s.hint.includes(f.warnRu), s.hint);
    await lint(`${what}: строй сменён`); await shot(i ? 'stupen-0-stroy' : 'stroy-smenyon');
    const turn = await page.evaluate(() => { const r = document.querySelector('#window .ln'), c = r.querySelector('.ln-chance'), box = r.getBoundingClientRect(); return { old: window.__drv.battle.chance, text: c.innerText.replace(/\s+/g, ' ').trim(), cls: c.className, plates: r.querySelectorAll('.ln-field .ln-stack--me .ln-stack__pw').length, lanes: r.querySelectorAll('.ln-lane').length, out: [...r.querySelectorAll('.ln-form')].filter((e) => { const x = e.getBoundingClientRect(); return x.left < box.left || x.right > box.right || e.scrollWidth > e.clientWidth + 1; }).map((e) => e.textContent) }; });
    check(`${what}: строй сменён — видно, стало ли лучше: прежнее число рядом с новым`, turn.text.includes(`было ${turn.old}`) && turn.text.includes(String(f.chance)) && turn.cls.includes(f.chance > turn.old ? 'is-up' : f.chance < turn.old ? 'is-down' : 'ln-chance--new'), JSON.stringify(turn));
    check(`${what}: у своих Колонн нового строя та же плашка Мощи; ряд строёв на виду целиком`, turn.plates === turn.lanes && !turn.out.length, JSON.stringify(turn));
    await tap('[data-ln=d-keep]'); await sleep(320); await tap('[data-ln=d-go]'); await sleep(200);
    const sent = await page.evaluate(() => window.__drv.sent);
    check(`${what}: «В бой» уносит имя строя и «Запомнить строй»`, sent.length === 1 && sent[0].formation === f.id && sent[0].remember === true, JSON.stringify(sent));
    await sleep(320); await tap('[data-ln=d-auto]'); await sleep(150); s = await st();
    check(`${what}: «Как советует воевода» ставит его строй`, same(s.lay, D.d.adviser));
    await sleep(320); await tap('[data-ln=d-about]'); await sleep(200);
    // строй воеводы бывает тем же, что стоял у ведущего: тогда строки о нём на месте, иначе их быть не должно
    check('строй сменён: строки листа — о строе, который на столе', await page.evaluate((stays) => { const t = document.querySelector('#window .ln-sheet').innerText, d = window.__drv.battle.deploy; return [d.worstRu, d.mine.fixedRu].filter(Boolean).every((x) => t.includes(x) === stays); }, same(D.d.adviser, D.d.mine)));
    await tap('.ln-x'); await sleep(320); await tap('[data-ln=d-edit]'); await sleep(320); await lint(`${what}: перестановка`); await shot(i ? 'stupen-0-perestanovka' : 'perestanovka');
    if (!i) check('союзная карта помечена значком и словом', await page.evaluate(() => [...document.querySelectorAll('#window .ln-drow__name em')].some((e) => /союзник/.test(e.textContent) && !!e.querySelector('svg'))));
    await close();
  }

  // два строя с одной раскладкой на столе: отметка и приказ — по имени, которого коснулся игрок
  await open(1);
  const pair = await page.evaluate(() => { const b = structuredClone(window.__drv.battle), d = b.deploy, now = d.formations.find((f) => f.id === d.mine.formation) || d.formations.find((f) => f.ok), f = d.formations.find((x) => x.ok && x.id !== now.id); d.mine.formation = now.id; Object.assign(f, { cols: structuredClone(d.mine.cols), reserve: structuredClone(d.mine.reserve), chance: b.chance, warnRu: null }); MK.ACT['win-close'](); window.__drv.battle = b; window.__drv.sent.length = 0; MK.openWindow({ kind: 'line_battle', drv: window.__drv }); return { now: now.id, id: f.id }; });
  await sleep(450); const marks = () => page.evaluate(() => [...document.querySelectorAll('#window .ln-form.is-on')].map((e) => e.dataset.id).join());
  const m0 = await marks(); await tap(`.ln-form[data-id=${pair.id}]`); await sleep(200); const m1 = await marks();
  await sleep(320); await tap('[data-ln=d-keep]'); await sleep(320); await tap('[data-ln=d-go]'); await sleep(200);
  check('стол, два строя с одной раскладкой: отмечен и уходит ведущему выбранный', m0 === pair.now && m1 === pair.id && await page.evaluate((id) => { const x = window.__drv.sent.pop(); return x && x.formation === id && x.remember === true; }, pair.id), `${m0} → ${m1}, выбран ${pair.id}`);
  await close();

  // ── Круг: совет воеводы и касания ──
  // Самый первый бой игрока, первый Круг: строку занимает «как ходить» ведущего, совет — по касанию и на ранней ступени; дальше раскрыт.
  const seen = (v) => page.evaluate((v) => { const k = 'mk.play.line.seen.v1', was = localStorage.getItem(k); if (v) localStorage.setItem(k, v); else localStorage.removeItem(k); return was; }, v);
  const was = await seen(null);
  await open(7);
  check('самый первый бой: до касания — как ходить, а не совет', await page.evaluate(() => { const T = document.querySelector('#window .ln')._ln, b = window.__drv.battle; return T.first && !b.rounds.length && !document.querySelector('#window .ln-hint').textContent.includes(b.advice.textRu); }), (await st()).hint);
  await close(); await seen('1');
  for (const [i, what] of [[2, 'совет Наказа Колонне'], [3, 'совет карты Запаса'], [5, 'совет Приёма'], [6, 'совет без Наказа'], [7, 'совет раскрыт (первые бои)']]) {
    await open(i); await lint(`Круг, ${what}`); if (i < 4) await shot('krug-' + i);
    const a = await page.evaluate(() => window.__drv.battle.advice);
    check(`${what}: до касания совет ${a.open ? 'раскрыт словами ведущего' : 'свёрнут в кнопку'}`, (await st()).hint.includes(a.textRu) === a.open && !(await page.evaluate(() => document.querySelector('#window .ln')._ln.sel)), (await st()).hint);
    let n = 0; const t1 = async (q) => { n++; await tap(q); await sleep(330); };
    await t1('[data-ln=advice]'); let s = await st();
    const sel = await page.evaluate(() => { const T = document.querySelector('#window .ln')._ln; return { sel: T.sel, at: T.target, sent: window.__drv.sent.length }; });
    check(`${what}: касание показывает слова ведущего и только выделяет`, s.hint.includes(a.textRu.replace(/[.\s]+$/, '')) && sel.sent === 0 && (a.kind === 'none' ? !sel.sel : !!sel.sel && sel.at === a.col), `${s.hint} ${JSON.stringify(sel)}`);
    await lint(`Круг, ${what}: показан`); await shot('sovet-' + i);
    if (a.kind !== 'none') { await t1('[data-ln=play]'); const sent = await page.evaluate(() => window.__drv.sent); check(`${what}: сыграть по совету — 2 касания`, n === 2 && sent.length === 1 && sent[0].order === a.kind && (sent[0].col ?? null) === a.col, `касаний ${n}; ${JSON.stringify(sent)}`); TAPS.max = Math.max(TAPS.max, n); }
    await close();
  }
  await open(2); await tap('[data-ln=menu]'); await sleep(200); await lint('меню «⋯»: почему так советует');
  check('меню «⋯»: совет и его «почему» — словами ведущего, на телефоне читается', await page.evaluate(() => { const t = document.querySelector('#window .ln-sheet').innerText, a = window.__drv.battle.advice; return t.includes(a.textRu.replace(/[.\s]+$/, '')) && !!a.whyRu && t.includes(a.whyRu); }));
  await close();
  await open(4); await lint('Круг, выбирать не из чего'); await shot('vybirat-ne-iz-chego');
  check('выбирать не из чего: главная «Бросить кости», совета нет', await page.evaluate(() => { const f = document.querySelector('#window .ln-foot'), p = f.querySelector('.mk-btn--primary'); return !!p && p.dataset.ln === 'roll' && p.textContent.trim() === 'Бросить кости' && !f.querySelector('[data-ln=advice]'); }));
  await close();
  for (const [i, pick] of [[2, '.ln-foot [data-type=order]'], [3, '.ln-card--unit'], [3, '.ln-card--trick:not(.is-off)']]) {
    await open(i); let n = 0; const t1 = async (q) => { n++; await tap(q); await sleep(330); };
    await t1(pick); if (await page.locator('#window .ln .ln-pick:not(.is-off)').filter({ visible: true }).count() && (await page.evaluate(() => document.querySelector('#window .ln')._ln.target == null))) await t1('.ln-pick:not(.is-off)');
    await lint(`Круг, свой Наказ (${pick.replace(/^\.ln-/, '')})`); if (i === 2) await shot('svoy-nakaz');
    await t1('[data-ln=play]');
    const sent = await page.evaluate(() => window.__drv.sent); TAPS.max = Math.max(TAPS.max, n);
    check(`Круг своим Наказом — не больше трёх касаний (${pick})`, n <= 3 && sent.length === 1, `касаний ${n}; ${JSON.stringify(sent)}`);
    await close();
  }
  R.notes.push(`${TAG}: касаний на Круг — до ${TAPS.max} (своё решение), 2 (по совету), 1 (без Наказа)`);
  // третий Наказ Колонне («Перестроиться», И4): место в ряду есть и на 360
  await open(2);
  await page.evaluate(() => { const T = document.querySelector('#window .ln')._ln, b = structuredClone(T.drv.battle); b.orders.splice(2, 0, { ...structuredClone(b.orders.find((o) => o.kind === 'press')), kind: 'shift', nameRu: 'Перестроиться' }); MK.ACT['win-close'](); window.__drv.battle = b; MK.openWindow({ kind: 'line_battle', drv: window.__drv }); });
  await page.waitForTimeout(450); await lint('три Наказа в ряд'); await shot('tri-nakaza');
  check('три Наказа в ряд: все видны без листа, надписи целиком', await page.evaluate(() => { const l = [...document.querySelectorAll('#window .ln-foot [data-type=order]')]; return l.length === 3 && l.every((e) => { const r = e.getBoundingClientRect(); return r.width >= 44 && r.height >= 43.5 && r.right <= innerWidth && e.scrollWidth <= e.clientWidth + 1; }) && new Set(l.map((e) => Math.round(e.getBoundingClientRect().top))).size === 1; }));
  await close(); await seen(was);
}

async function runView(browser, url, view) {
  TAG = `${view.w}×${view.h}`;
  const ctx = await browser.newContext({ viewport: { width: view.w, height: view.h }, deviceScaleFactor: SCALE, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const errs = [];
  page.on('console', (m) => { if (m.type() === 'error') { errs.push('console: ' + m.text()); log('ОШИБКА консоли:', m.text()); } });
  page.on('pageerror', (e) => { errs.push('pageerror: ' + (e.stack || e.message)); log('ОШИБКА страницы:', e.message); });
  await page.goto(url + '?nosw');
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
  await page.tap('#btn-start');
  await page.waitForSelector('#game:not([hidden])', { timeout: 60000 });
  await page.waitForFunction(() => window.MK && MK.host && MK.ACT, null, { timeout: 30000 });
  await page.waitForTimeout(1500);
  // счёт ходов, ушедших ведущему
  await page.evaluate(() => { window.__orders = 0; const h = MK.host, q = h.query; h.query = function (v, a) { if (v === 'sandbox_order' && a && a.order) window.__orders++; return q.call(h, v, a); }; });
  await page.evaluate(() => { for (let i = 0; i < 6 && MK.winOpen; i++) MK.ACT['win-close'](); if (MK.rp && MK.rp.closeAll) MK.rp.closeAll(); MK.ACT['close-sheet'](); });
  await page.waitForTimeout(400);

  const { shot, st, until, tap, lint, edit } = kit(page, view, 'line');
  const leave = async () => { await page.evaluate(() => { for (let i = 0; i < 4 && MK.winOpen; i++) MK.ACT['win-close'](); }); await page.waitForTimeout(350); };

  // ── 0. Подсказки войны: начало партии узнаётся по дате ведущего, тексты коротки, первая ждёт свободного экрана ──
  try {
    const ob = await page.evaluate(async () => {
      const m = await import('./js/war/onboard.js');
      const W = (t) => (String(t).match(/[\p{L}\p{N}][\p{L}\p{N}’'\-]*/gu) || []).length;
      const w = MK.st.war, foe = { label: 'Ивар Бескостный', host: true };
      const texts = ['start', 'foe', 'select', 'roster', 'tale'].map((k) => m.hintText(k, w, k === 'foe' ? foe : null)).concat(m.hintText('foe', w, { label: 'Родри Великий' }));
      return { date: MK.st.date, early: m.isEarly(MK.st.date), cases: ['0867-01-01', '867-03-31', '0867-04-01', '0868-01-01', '1867-02-01'].map((d) => m.isEarly(d)).join(), texts: texts.map((t) => ({ n: W(t), t })), busy: m.busyScreen() };
    });
    check('onboard: дата с ведущим нулём', ob.early && /^0867-0[1-3]/.test(ob.date) && ob.cases === 'true,true,false,false,false', `дата ведущего ${ob.date}; ${ob.cases}`);
    check('onboard: подсказки не длиннее 15 слов', ob.texts.every((x) => x.n > 0 && x.n <= 15), ob.texts.map((x) => x.n).join(', ') + ' — ' + (ob.texts.find((x) => x.n > 15) || { t: '' }).t);
    // первая подсказка встаёт после трёх секунд свободного экрана и не раньше 30 секунд после окна или вести (24 §2.2); пока открыто окно или лист — молчит
    await page.evaluate(() => MK.openSheet('armies', '')); await page.waitForTimeout(3900);
    const held = await page.evaluate(() => { const h = document.querySelector('#warhint'); return !h || h.hidden; });
    await page.evaluate(() => MK.ACT['close-sheet']());
    const shown = await page.waitForFunction(() => { const h = document.querySelector('#warhint'); return !!h && !h.hidden && h.querySelector('p').textContent; }, null, { timeout: 40000 }).then((h) => h.jsonValue(), () => '');
    check('onboard: первая подсказка ждёт свободного экрана и встаёт после него', held && /^Вы — /.test(shown), shown || 'подсказки нет');
    const hb = await page.evaluate(() => [...document.querySelectorAll('#warhint button')].map((b) => { const r = b.getBoundingClientRect(); return `${b.textContent.trim()} ${Math.round(r.width)}×${Math.round(r.height)}`; }));
    check('onboard: кнопки подсказки — от 44 px', hb.length === 2 && hb.every((x) => { const m = /(\d+)×(\d+)$/.exec(x); return +m[1] >= 44 && +m[2] >= 44; }), hb.join(' | '));
    await page.evaluate(() => { const b = document.querySelector('#warhint [data-wh=ok]'); if (b) b.click(); });
    if (WORDS) await runSamples(page, view);
    await runArray(page, view);
  } catch (e) { check('onboard и образцы: проход дошёл до конца', false, e.message.split('\n')[0]); }

  if (ARRAY) { check('нет ошибок консоли', !errs.length, errs.slice(0, 3).join(' | ')); R.errors.push(...errs); await ctx.close(); return; }

  /** Вход: пояс «Войско» → кнопка листа. Возвращает время касания кнопки. */
  const enter = async (act, shotName) => {
    await page.locator('.mk-belt__btn[data-sheet=armies]').tap();
    const btn = page.locator(`#sheet [data-act=${act}]`).first();
    await btn.waitFor({ state: 'visible', timeout: 8000 });
    await btn.scrollIntoViewIfNeeded();
    await page.waitForTimeout(450);
    if (shotName) await shot(shotName);
    const t0 = Date.now();
    await btn.tap();
    await page.waitForSelector('#window .ln', { timeout: 8000 });
    await until((s) => s.stage !== 'load', 25000, 'ответ ведущего на sandbox_battle');
    await page.waitForTimeout(320); // стол не слушает касаний первые 300 мс: второй тап двойного касания
    return t0;
  };
  /** Досмотреть бросок: «Пропустить», затем «Дальше» или «Итог боя». */
  const pastReveal = async (onLanded) => {
    await until((s) => s.stage === 'reveal' || s.stage === 'done', 8000, 'бросок');
    for (let i = 0; i < 6; i++) {
      const s = await st();
      if (s.stage !== 'reveal') return;
      if (!s.flying && onLanded) { await onLanded(); onLanded = null; }
      await tap('[data-ln=next]');
      await sleep(70);
    }
  };
  /**
   * Ход: касание кнопки sel. want — чем он должен стать в rounds[] (kind, col, unit, card; null — решает воевода).
   * Сверяет: один вызов, один новый Круг, тот самый Наказ; на полёте шанс, метки, Дух и Мощь — прежние, исхода не видно.
   */
  const moves = { n: 0, flights: 0, bad: [], spoil: [] };
  const move = async (sel, want, { twice = false } = {}) => {
    const was = await st();
    if (twice) await page.evaluate((q) => { const e = [...document.querySelectorAll('#window .ln ' + q)].find((x) => x.checkVisibility()); e.click(); e.click(); }, sel); else await tap(sel);
    const now = await until((s) => s.rounds > was.rounds || s.stage === 'done', 8000, 'ход ведущего');
    const o = now.last || {}, where = `${now.tale}, Круг ${now.rounds}`;
    moves.n++;
    if (now.calls !== was.calls + 1 || now.rounds !== was.rounds + 1) moves.bad.push(`${where}: вызовов ${now.calls - was.calls}, Кругов ${now.rounds - was.rounds}`);
    for (const k of Object.keys(want || {})) if (o[k] !== want[k]) moves.bad.push(`${where}: выбрано ${k}=${want[k]}, сыграно ${o[k]}`);
    if (now.flying) {
      moves.flights++;
      for (const k of Object.keys(was.face)) if (JSON.stringify(now.face[k]) !== JSON.stringify(was.face[k])) moves.spoil.push(`${where}: ${k} ${JSON.stringify(was.face[k])} → ${JSON.stringify(now.face[k])}`);
      if (now.tells) moves.spoil.push(`${where}: исход виден до броска (${now.tells})`);
    }
    return now;
  };
  /** Наказ Колонне — кнопкой в ряду; отступление — из меню «⋯». */
  const pickOrder = async (sel) => {
    if (/retreat/.test(sel)) { await tap('[data-ln=menu]'); await sleep(150); await lint('меню «⋯»'); await shot('menyu'); await tap('.ln-sheet ' + sel); } else await tap('.ln-foot ' + sel);
    await sleep(80);
  };
  const playAuto = async () => { for (let i = 0; i < 8; i++) { const s = await st(); if (s.stage === 'done') return; if (s.stage === 'order') await rest(); await pastReveal(); } };
  /** «Доиграть воеводой»: меню «⋯» → пункт → «Да». Один вызов ведущему на весь остаток боя. */
  const rest = async (look) => {
    const was = await st();
    await tap('[data-ln=menu]'); await sleep(120); if (look) { await lint('меню «⋯»'); await shot('menyu'); }
    await tap('.ln-sheet [data-ln=rest]'); await sleep(120); if (look) { await lint('доиграть воеводой: вопрос'); await shot('doigrat-vopros'); }
    await tap('[data-ln=rest-yes]');
    const s = await until((x) => x.rounds > was.rounds || x.stage === 'done', 8000, 'воевода доигрывает');
    moves.n++; if (s.calls !== was.calls + 1 || !s.decided && s.phase !== 'done') moves.bad.push(`доиграть воеводой: вызовов ${s.calls - was.calls}, бой ${s.phase}`);
    return s;
  };

  try {
    // ── 1. Сказание ──
    await enter('line-tale', 'vhod');
    let s = await st();
    check('сказание: начинается с картин ведущего', s.stage === 'intro', 'стадия ' + s.stage);
    await lint('сцена 1'); await shot('scena-1');
    await tap('[data-ln=intro-next]'); await sleep(120);
    await lint('сцена 2'); await shot('scena-2');
    await tap('[data-ln=intro-next]');
    s = await until((x) => x.stage === 'order', 4000, 'первый Круг сказания');
    check('сказание: подсказка Круга — от ведущего', s.hint.length > 10 && !s.hintBad, s.hint);
    await lint('Круг сказания'); await shot('krug-skazaniya');
    if (await page.locator('#window .ln [data-ln=menu]').filter({ visible: true }).count()) { await tap('[data-ln=menu]'); await sleep(120); await tap('.ln-sheet [data-ln=help]'); } else await tap('[data-ln=help]');
    await sleep(120); await lint('лист «Как играть»'); await shot('kak-igrat');
    check('«Как играть»: строки ведущего', await page.evaluate(() => { const b = document.querySelector('#window .ln')._ln.drv.battle; const li = document.querySelectorAll('#window .ln-help li'); return li.length > 0 && li.length === b.help.length; }));
    await tap('.ln-x');
    await move('[data-ln=roll]', { kind: 'none' });
    await pastReveal();
    s = await st();
    let usedReserve = false;
    for (let i = 0; i < 4 && s.stage === 'order'; i++) {
      if (s.reserve.length && !usedReserve) {
        await tap('.ln-card--unit'); await sleep(60);
        if (i === 0) { await lint('сказание: Запас выбран'); await shot('zapas-vybran'); }
        await move('[data-ln=play]', { kind: 'unit', unit: s.reserve[0], col: 0 }, { twice: true }); usedReserve = true;
      } else await move('[data-ln=roll]', { kind: 'none' });
      await pastReveal();
      s = await st();
    }
    s = await until((x) => x.stage === 'done', 4000, 'итог сказания');
    check('сказание: Запас введён', usedReserve && s.myOrders.includes('unit'), s.myOrders.join(','));
    check('сказание: итог показан', await page.locator('#window .ln-report__badge').isVisible(), s.won ? 'победа' : 'поражение');
    await lint('итог сказания'); await shot(s.won ? 'itog-skazaniya-pobeda' : 'itog-skazaniya');
    await tap('[data-ln=log]'); await lint('лист «Ход боя»'); await tap('.ln-x');
    // «Ещё раз»: другой сид и другие кости
    const first = s;
    let differ = false, seeds = [first.seed];
    for (let k = 0; k < 2 && !differ; k++) {
      await tap('[data-ln=again]');
      s = await until((x) => x.stage === 'order' && x.rounds === 0, 8000, 'новый бой после «Ещё раз»');
      seeds.push(s.seed);
      await playAuto();
      s = await until((x) => x.stage === 'done', 4000, 'итог второго боя');
      differ = JSON.stringify(s.dice) !== JSON.stringify(first.dice);
    }
    check('«Ещё раз»: новый бой с другим сидом', new Set(seeds).size === seeds.length, seeds.join(' → '));
    check('«Ещё раз»: кости другие', differ, `${first.dice.join(',')} → ${s.dice.join(',')}`);
    await leave();

    // время сказания: тот же путь быстрыми касаниями, без осмотров и снимков — от кнопки в листе до итога
    const t0 = await enter('line-tale');
    await tap('[data-ln=intro-next]'); await sleep(60); await tap('[data-ln=intro-next]');
    await until((x) => x.stage === 'order', 4000, 'первый Круг сказания');
    await tap('[data-ln=roll]'); await pastReveal();
    s = await st();
    for (let i = 0, used = false; i < 4 && s.stage === 'order'; i++) {
      if (s.reserve.length && !used) { await tap('.ln-card--unit'); await sleep(40); await tap('[data-ln=play]'); used = true; } else await tap('[data-ln=roll]');
      await pastReveal(); s = await st();
    }
    s = await until((x) => x.stage === 'done', 4000, 'итог сказания');
    await page.locator('#window .ln-report__badge').waitFor({ state: 'visible', timeout: 3000 });
    const secs = (Date.now() - t0) / 1000;
    R.notes.push(`${TAG}: сказание от кнопки в листе до итога — ${secs.toFixed(1)} с при быстрых касаниях, Бросков ${s.dice.length}`);
    check('сказание: от входа до итога меньше минуты', secs < 60, secs.toFixed(1) + ' с, Бросков ' + s.dice.length);
    await leave();

    // ── 2. Проба: строй воеводы, Круг без Наказа, остаток — «Доиграть воеводой» ──
    await enter('line-trial');
    s = await until((x) => x.stage === 'deploy', 4000, 'расстановка');
    await lint('расстановка'); await shot('rasstanovka');
    // учебный стол (первый бой и сказания): число на карте подписано словом «Мощь», над Колонной — её имя от ведущего
    const faceOf = () => page.evaluate(() => { const r = document.querySelector('#window .ln'), b = r._ln.drv.battle, pw = [...r.querySelectorAll('.ln-lane .ln-stack__pw')].filter((e) => e.getClientRects().length); return { teach: r.dataset.teach, pw: pw.length, word: pw.filter((e) => /Мощь/.test(e.innerText)).length, names: [...r.querySelectorAll('.ln-lane__name')].filter((e) => e.getClientRects().length).map((e) => e.textContent.trim()), want: b.cols.map((c) => c.nameRu), units: [...r.querySelectorAll('.ln-lane .ln-stack__name')].filter((e) => e.getClientRects().length && e.textContent.trim()).length, res: [...r.querySelectorAll('.ln-card--unit .ln-card__nums')].filter((e) => e.getClientRects().length).map((e) => e.innerText.replace(/\s+/g, ' ').trim()) }; });
    let face = await faceOf();
    const strip = await page.locator('#window .ln-form').count() > 0; // ряд Готовых строёв занял место имён карт: имена — в подписи карты и по касанию (предел 80 слов)
    const told = await page.evaluate(() => { const r = document.querySelector('#window .ln'), b = r._ln.drv.battle; return b.cols.every((c) => [0, 1].every((side) => { const e = r.querySelector(`.ln-lane [data-ln=stack][data-col="${c.col}"][data-side="${side}"]`), us = c.units.filter((u) => u.side === side); return !us.length || !!e && us.some((u) => (e.getAttribute('aria-label') || '').includes(u.nameRu)); })); });
    check('расстановка пробы: имена Колонн и карт, у числа — слово «Мощь»', face.teach === '1' && face.pw >= 2 && face.word === face.pw && JSON.stringify(face.names) === JSON.stringify(face.want) && (strip ? told : face.units === face.pw), JSON.stringify({ ...face, strip, told }));
    await tap('[data-ln=d-go]');
    s = await until((x) => x.stage === 'order', 6000, 'первый Круг пробы');
    await lint('Круг до броска'); await shot('krug-do-broska');
    face = await faceOf();
    check('Круг пробы: имена Колонн на месте, у числа на карте и в Запасе — слово «Мощь»', face.pw >= 2 && face.word === face.pw && JSON.stringify(face.names) === JSON.stringify(face.want) && face.res.every((t) => /^Мощь \d/.test(t)), JSON.stringify(face));
    // Приём, который сейчас не сыграть: имя — на карте, а по касанию строка стола называет его и говорит, когда он играется
    { const offC = await page.evaluate(() => { const r = document.querySelector('#window .ln'), c = (r._ln.drv.battle.hand || []).find((x) => !x.ok); if (!c) return null; const e = r.querySelector(`.ln-card--trick[data-id="${c.id}"]`); return { id: c.id, name: c.nameRu, why: c.whyNotRu || '', onCard: e ? e.querySelector('.ln-card__name').innerText.replace(/[\u00AD\s]+/g, ' ').trim() : '' }; });
      check('проба: в руке есть Приём «не сейчас» — есть что проверять', !!offC);
      if (offC) {
        await tap(`.ln-card--trick[data-id="${offC.id}"]`); await sleep(120);
        const said = await page.evaluate(() => { const h = document.querySelector('#window .ln-hint'); return h ? h.innerText.replace(/\s+/g, ' ').trim() : ''; });
        check('Приём «не сейчас»: имя на карте, а по касанию — имя и причина строкой', offC.onCard.replace(/[-\s]/g, '') === offC.name.replace(/[-\s]/g, '') && said.includes(offC.name) && !!offC.why && said.includes(offC.why) && (await st()).stage === 'order', `на карте «${offC.onCard}», строка «${said}», у ведущего «${offC.name}» — «${offC.why}»`);
        await lint('Приём «не сейчас»: касание'); await shot('priem-ne-seychas');
      } }
    await tap('.ln-need');
    await lint('разбор «Надо»'); await shot('razbor-nado');
    const parts = await page.evaluate(() => { const T = document.querySelector('#window .ln')._ln, c = T.drv.battle.cols[0]; const rows = [...document.querySelectorAll('#window .ln-sheet .ln-part')]; return { n: rows.length, want: c.parts.length + 1, first: rows[0].classList.contains('ln-part--base'), sum: rows[rows.length - 1].textContent, need: c.need, dsum: c.parts.reduce((a, p) => a + p.dNeed, 0) }; });
    check('разбор: основа первой, строк сколько прислал ведущий, итог — его «Надо»', parts.first && parts.n === parts.want && parts.sum.includes(parts.need + '+') && parts.dsum === parts.need, JSON.stringify(parts));
    await tap('.ln-x');
    await tap('.ln-side--foe .ln-side__who'); await lint('лист «Дух»'); await tap('.ln-x');
    await tap('.ln-stack--me'); await lint('лист Колонны'); await shot('list-kolonny'); await tap('.ln-x');
    await tap('.ln-tile'); await lint('лист местности'); await tap('.ln-x');
    check('Круг пробы: Наказ не выбран — «Бросить без Наказа» есть и она не главная', await page.evaluate(() => { const f = document.querySelector('#window .ln-foot'), r = f.querySelector('[data-ln=roll]'); return !f.querySelector('.mk-btn--primary') && !!r && /без Наказа/.test(r.textContent); }));
    s = await move('[data-ln=roll]', { kind: 'none' });
    await page.waitForTimeout(300); await shot('brosok');
    // листы, открытые на полёте, исхода не выдают
    if ((await st()).flying) {
      const peeks = await page.evaluate(() => { const r = document.querySelector('#window .ln'), T = r._ln, out = []; if (!T.rev || T.rev.done) return null; const open = (q) => { r.querySelector(q).click(); const t = r.querySelector('.ln-sheet').innerText; r.querySelector('.ln-x').click(); return t; };
        if (/Выпало/.test(open('.ln-need'))) out.push('разбор'); const m = open('.ln-side--foe .ln-side__who'); if (!m.includes('Дух: ' + Math.max(0, T.rev.round.moraleBefore[1 - T.drv.battle.me]))) out.push('Дух'); return out; });
      check('листы на полёте: исхода не видно', !peeks || !peeks.length, peeks ? peeks.join(', ') : 'кости уже легли');
    }
    await pastReveal(async () => {
      const L = await st(); check('кости легли: шанс — новый, от ведущего', L.face.chance === L.chanceNow && L.chanceFair, `${L.chanceSeen} ← ${L.chanceNow}`);
      await lint('Круг после броска'); await shot('krug-posle');
      await tap('.ln-need'); await lint('разбор на момент Броска'); await shot('razbor-broska');
      check('разбор Броска: строки из rolls[].parts', await page.evaluate(() => { const T = document.querySelector('#window .ln')._ln, x = T.rev.round.rolls[0]; const rows = document.querySelectorAll('#window .ln-sheet .ln-part'); return rows.length === x.parts.length + 1 && rows[rows.length - 1].textContent.includes(x.need + '+') && !!document.querySelector('#window .ln-sheet__note--roll'); }));
      await tap('.ln-x');
    });
    if ((await st()).stage === 'order') { await rest(true); await pastReveal(); }
    s = await until((x) => x.stage === 'done', 4000, 'итог пробы');
    check('проба с воеводой: итог показан', await page.locator('#window .ln-report__sides').isVisible(), s.won ? 'победа' : 'поражение');
    // на виду — строка ведущего о конце боя целиком (она же — под «Подробнее»), потери сторон и причины
    const why = await page.evaluate(() => { const r = document.querySelector('#window .ln'), b = r._ln.drv.battle, R = b.report, e = r.querySelector('.ln-report__end'), vis = (q) => { const x = r.querySelector(q); return !!x && x.getClientRects().length > 0; }; const lost = [...r.querySelectorAll('.ln-report__lost > b')].map((x) => x.textContent.trim()), num = (n) => Math.round(n).toLocaleString('ru-RU'); return { end: R.end, ru: R.endRu, seen: e ? e.textContent.trim() : '', shown: !!e && e.getClientRects().length > 0 && e.textContent.trim() === R.endRu.trim(), full: r.querySelector('.ln-report__text').textContent.includes(R.endRu), hiddenFull: !vis('.ln-report__text'), lost: lost.join(' / '), lostOk: lost.join() === [b.me, 1 - b.me].map((s) => num(R.sides.find((x) => x.side === s).lost)).join(), won: !!R.won, nobles: (R.fates || []).some((f) => f.fate && f.fate !== 'ok'), causes: [...r.querySelectorAll('.ln-cause')].map((x) => ({ ok: x.classList.contains('ln-cause--ok'), lead: x.classList.contains('ln-cause--lead'), head: x.querySelector('b').textContent.trim(), text: x.querySelector('span:last-child').textContent.trim() })), want: { true: (R.helped[0] || {}).ru || '', false: (R.hurt[0] || {}).ru || '' } }; });
    check('итог: сказано, почему бой кончился так, — строкой ведущего целиком', !!why.ru && why.shown && why.full, `${why.end}: на виду «${why.seen}», у ведущего «${why.ru}»`);
    check('итог: потери сторон числами ведущего', why.lostOk, why.lost);
    // на виду — одна причина: главная из тех, что объясняют исход (при победе — «Помогло», нет её — «Помешало»), строкой
    // ведущего целиком; причин нет — нет и строки
    { const leadOk = why.want[why.won] ? why.won : !why.won, want = why.want[leadOk];
      check('итог: главная причина исхода — одна, строкой ведущего целиком', want ? why.causes.length === 1 && why.causes[0].ok === leadOk && why.causes[0].lead && why.causes[0].head === (leadOk ? 'Помогло' : 'Помешало') && why.causes[0].text === want : !why.causes.length, why.causes.map((c) => `${c.head}: ${c.text}`).join(' | ') + ` ← ${why.want.true} | ${why.want.false}`); }
    await tap('.ln-report [data-more]'); await sleep(150);
    check('итог: под «Подробнее» — вся строка ведущего, причины и счёт Колонн', await page.evaluate(() => { const r = document.querySelector('#window .ln'), R = r._ln.drv.report, t = r.querySelector('.mk-more__body'); return !t.hidden && t.innerText.includes(R.endRu) && r.querySelectorAll('.mk-more__body .ln-why').length === R.helped.length + R.hurt.length && r.querySelectorAll('.ln-report__cols > span').length === (R.cols || []).length; }));
    await lint('итог пробы: «Подробнее»'); await shot('itog-podrobnee');
    await tap('.ln-report [data-more]'); await sleep(150);
    check('проба с воеводой: бой доигран до конца', s.rounds > 0 && s.dice.length >= s.rounds, `Кругов ${s.rounds}, костей ${s.dice.length}`);
    await lint('итог пробы'); await shot(s.won ? 'itog-proby-pobeda' : 'itog-proby-porazhenie');
    await leave();

    // ── 3. Проба: своя расстановка, Приём, Запас, «Навалиться» ──
    await enter('line-trial');
    s = await until((x) => x.stage === 'deploy', 4000, 'расстановка');
    // негодный строй: опустошить самую малую Колонну — ведущий отказывает словами
    check('расстановка: сначала строй воеводы и два ответа — «Переставить» и «В бой»', await page.evaluate(() => { const r = document.querySelector('#window .ln'), v = (q) => [...r.querySelectorAll(q)].filter((e) => e.getClientRects().length); return v('[data-ln=d-edit]').length === 1 && v('[data-ln=d-go]').length === 1 && v('.ln-lane .ln-need').length === r._ln.drv.battle.cols.length && !v('.ln-drow').length; }));
    await edit();
    const thin = s.lay.cols.map((c, i) => [c.length, i]).sort((a, b) => a[0] - b[0])[0][1], other = (thin + 1) % s.lay.cols.length;
    for (const id of s.lay.cols[thin]) { await tap(`.ln-drow[data-id="${id}"]`); await tap(`[data-ln=d-put][data-to="${other}"]`); await until((x) => !x.busy && x.lay.cols[other].includes(id), 5000, 'карта переставлена'); }
    s = await st();
    check('негодный строй: ведущий отказал, причина строкой', !!s.pv && s.pv.ok === false && s.hintBad && s.hint.length > 5, s.hint);
    await lint('расстановка: отказ'); await shot('rasstanovka-otkaz');
    await tap('[data-ln=d-go]', { force: true }); await sleep(250);
    check('негодный строй: «В бой» не пускает', (await st()).stage === 'deploy');
    // с рядом строёв «Как советует воевода» живёт на первом экране: «Готовые строи» → воевода → снова «Переставить»
    if (!await page.locator('#window [data-ln=d-auto]').count()) await tap('[data-ln=d-back]');
    await tap('[data-ln=d-auto]');
    s = await until((x) => JSON.stringify(x.lay.cols) === JSON.stringify(x.auto.cols), 3000, 'строй воеводы');
    await edit();
    // своя расстановка: одну карту — касанием, другую — перетаскиванием
    const fat = s.lay.cols.map((c, i) => [c.length, i]).sort((a, b) => b[0] - a[0])[0][1];
    const to1 = (fat + 1) % s.lay.cols.length, card1 = s.lay.cols[fat][s.lay.cols[fat].length - 1];
    await tap(`.ln-drow[data-id="${card1}"]`);
    await lint('расстановка: карта выбрана'); await shot('rasstanovka-karta');
    await tap(`[data-ln=d-put][data-to="${to1}"]`);
    s = await until((x) => !x.busy && x.lay.cols[to1].includes(card1), 5000, 'карта переставлена касанием');
    check('расстановка касанием: прогноз ведущего пришёл', !!s.pv && s.pv.ok === true, s.hint);
    const card2 = s.lay.cols[to1][0], to2 = fat;
    const from = await page.locator(`#window .ln-drow[data-id="${card2}"]`).boundingBox(), dst = await page.locator(`#window .ln-dcol[data-drop="${to2}"]`).boundingBox();
    const cdp = await ctx.newCDPSession(page);
    const pt = (x, y) => [{ x: Math.round(x), y: Math.round(y), id: 1 }];
    const x0 = from.x + from.width / 2, y0 = from.y + from.height / 2, x1 = dst.x + dst.width / 2, y1 = dst.y + dst.height - 30;
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: pt(x0, y0) });
    for (let i = 1; i <= 8; i++) { await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: pt(x0 + (x1 - x0) * i / 8, y0 + (y1 - y0) * i / 8) }); await sleep(30); if (i === 5) await shot('rasstanovka-tashchim'); }
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    s = await until((x) => !x.busy && x.lay.cols[to2].includes(card2), 5000, 'карта перетащена').catch(() => null);
    check('расстановка перетаскиванием: карта встала в Колонну', !!s, s ? '' : 'карта осталась на месте');
    s = await st();
    const mine = JSON.stringify(s.lay);
    check('своя расстановка: не строй воеводы, ведущий её принял', JSON.stringify(s.lay.cols) !== JSON.stringify(s.auto.cols) && (!s.pv || s.pv.ok), s.hint);
    await lint('своя расстановка'); await shot('svoya-rasstanovka');
    await tap('[data-ln=d-go]');
    s = await until((x) => x.stage === 'order', 6000, 'первый Круг своей расстановки');
    check('своя расстановка: бой идёт в ней', await page.evaluate((m) => { const b = document.querySelector('#window .ln')._ln.drv.battle; const lay = { cols: b.cols.map((c) => c.units.filter((u) => u.side === b.me).map((u) => u.id).sort()), reserve: b.reserve.map((u) => u.id).sort() }; const w = JSON.parse(m); return JSON.stringify(lay) === JSON.stringify({ cols: w.cols.map((c) => c.slice().sort()), reserve: w.reserve.slice().sort() }); }, mine));
    // отказ ведущего на негодный ход: подменяем Круг в одном вызове — ведущий отвечает refusalRu, стол показывает строку
    await page.evaluate(() => { const h = MK.host, q = h.query; h.query = function (v, a) { if (v === 'sandbox_order') { h.query = q; return q.call(h, v, { ...a, round: 2 }); } return q.call(h, v, a); }; });
    await tap('[data-ln=roll]'); await sleep(400);
    s = await st();
    check('отказ ведущего: строкой на месте, бой прежний', s.stage === 'order' && s.rounds === 0 && s.hintBad && s.hint.length > 5, s.hint);
    await shot('otkaz-vedushchego');
    // три Наказа игрока: Приём, Запас, «Навалиться» — в том Круге, где ведущий их разрешает
    const done = { card: false, unit: false, press: false, brace: false };
    let shots = { card: false };
    for (let battle = 0; battle < 4; battle++) {
      for (let i = 0; i < 6; i++) {
        s = await st();
        if (s.stage !== 'order') break;
        const card = s.hand.find((c) => c.ok);
        if (card && !done.card) {
          await tap(`.ln-card--trick[data-id="${card.id}"]`); await sleep(80);
          if (card.cols.length > 1) await lint('Приём выбран, Колонна — ещё нет');
          if (card.cols.length) await tap(`.ln-pick[data-col="${card.cols[0]}"]`);
          await sleep(80);
          if (!shots.card) { await lint('выбор Приёма'); await shot('vybor-priyoma'); shots.card = true; }
          await move('[data-ln=play]', { kind: 'card', card: card.id, col: card.cols.length ? card.cols[0] : null }); done.card = true;
        } else if (s.reserve.length && !done.unit) {
          await tap('.ln-card--unit:not(.is-off)'); await sleep(80);
          const col = await page.evaluate(() => { const p = document.querySelector('#window .ln-pick:not(.is-off)'); return p ? p.dataset.col : null; });
          await tap(`.ln-pick[data-col="${col}"]`); await sleep(80);
          await lint('выбор Запаса'); await shot('vybor-zapasa');
          await move('[data-ln=play]', { kind: 'unit', col: Number(col), unit: s.reserve[0] }, { twice: true }); done.unit = true;
        } else if (s.orders.includes('press') && !done.press) {
          await pickOrder('[data-ln=pick][data-id=press]');
          await tap('.ln-pick[data-col="1"]'); await sleep(80);
          await lint('выбор «Навалиться»'); await shot('vybor-navalitsya');
          await move('[data-ln=play]', { kind: 'press', col: 1 }); done.press = true;
        } else if (s.orders.includes('brace')) {
          await pickOrder('[data-ln=pick][data-id=brace]');
          await tap('.ln-pick[data-col="2"]'); await sleep(80);
          await move('[data-ln=play]', { kind: 'brace', col: 2 }); done.brace = true;
        } else await move('[data-ln=roll]', { kind: 'none' });
        await pastReveal();
      }
      s = await until((x) => x.stage === 'done', 5000, 'итог своей пробы');
      if (battle === 0) { check('своя проба: итог показан', await page.locator('#window .ln-report__badge').isVisible(), `${s.won ? 'победа' : 'поражение'}; Наказы: ${s.myOrders.join(', ')}`); await lint('итог своей пробы'); await shot(s.won ? 'itog-svoey-pobeda' : 'itog-svoey-porazhenie'); }
      if (done.card && done.unit && done.press && done.brace) break;
      await tap('[data-ln=again]');
      await until((x) => x.stage === 'deploy', 8000, 'новая проба');
      await tap('[data-ln=d-go]');
      await until((x) => x.stage === 'order', 6000, 'первый Круг новой пробы');
    }
    check('сыграны Приём, Запас, «Навалиться» и «Упереться»', done.card && done.unit && done.press && done.brace, JSON.stringify(done));
    await leave();

    // ── 4а. Знак от Приёма: сид, на котором «Благословение епископа» на руке ──
    await page.evaluate(() => { const h = MK.host, q = h.query; h.query = function (v, a) { if (v === 'sandbox_battle') { h.query = q; return q.call(h, v, { ...a, seed: 867 }); } return q.call(h, v, a); }; });
    await enter('line-trial');
    await tap('[data-ln=d-go]');
    s = await until((x) => x.stage === 'order', 6000, 'первый Круг');
    await move('[data-ln=roll]', { kind: 'none' }); await pastReveal(); s = await st();
    const bless = s.hand.find((c) => c.id === 'blessing' && c.ok);
    if (check('Знак: Приём на руке', s.stage === 'order' && !!bless, s.hand.map((c) => c.id).join(','))) {
      await tap('.ln-card--trick[data-id=blessing]'); await sleep(60); await tap('.ln-pick[data-col="1"]'); await sleep(60);
      await move('[data-ln=play]', { kind: 'card', card: 'blessing', col: 1 });
      await pastReveal(async () => {
        const g = await page.evaluate(() => { const r = document.querySelector('#window .ln'), x = r._ln.rev.round.rolls.find((y) => y.col === 1); return { x: { dice: x.dice, signRu: x.signRu, why: x.signWhyRu }, chip: (r.querySelector('.ln-lane[data-col="1"] .ln-rolled') || {}).textContent, tip: (r.querySelector('.ln-lane[data-col="1"] .ln-rolled') || { getAttribute() { return ''; } }).getAttribute('title'), panel: r.querySelector('.ln-reveal').textContent, rolled: r.querySelectorAll('.ln-rolled').length, signs: r._ln.rev.round.rolls.filter((y) => y.sign && y.signRu).length }; });
        await lint('Бросок со Знаком'); await shot('znak');
        await tap('.ln-need[data-col="1"]'); await sleep(80);
        const sheet = await page.locator('#window .ln-sheet').innerText(); await shot('razbor-znaka'); await tap('.ln-x');
        // Знак назван в самой Колонне, под костями; его причина — в разборе «Надо» по касанию (и в подписи метки)
        check('Знак: назван под костями, причина — в листе разбора', g.x.dice.length === 2 && !!g.x.why && String(g.chip).includes(g.x.signRu) && String(g.tip).includes(g.x.why) && sheet.includes(g.x.signRu + ' — ' + g.x.why) && g.rolled === g.signs, JSON.stringify(g.x));
      });
    }
    await playAuto(); await until((x) => x.stage === 'done', 4000, 'итог');
    await leave();

    // ── 4. Проба: закрыть и вернуться; отступление ──
    await enter('line-trial');
    await until((x) => x.stage === 'deploy', 4000, 'расстановка');
    await tap('[data-ln=d-go]');
    s = await until((x) => x.stage === 'order', 6000, 'первый Круг');
    // отступить ведущий даёт не сразу: играем Круги без Наказа, пока кнопки нет
    for (let i = 0; i < 3 && s.stage === 'order' && !s.canRetreat; i++) { await move('[data-ln=roll]', { kind: 'none' }); await pastReveal(); s = await st(); }
    await tap('[data-ln=leave]'); await page.waitForTimeout(400);
    await enter('line-trial');
    const back = await st();
    check('стол закрыли посреди боя: следующий вход продолжает его', back.stage === 'order' && back.seed === s.seed && back.round === s.round && JSON.stringify(back.dice) === JSON.stringify(s.dice), `сид ${s.seed} → ${back.seed}, Кругов ${back.rounds}`);
    await shot('boy-prodolzhen');
    s = back;
    check('отступление: ведущий его разрешает', s.stage === 'order' && s.canRetreat === true, `Круг ${s.round}, стадия ${s.stage}`);
    await pickOrder('[data-ln=retreat]');
    await lint('отступление: вопрос'); await shot('otstuplenie-vopros');
    await tap('[data-ln=retreat-yes]');
    s = await until((x) => x.stage === 'done', 6000, 'итог после отступления');
    check('отступление: поражение, итог показан', s.won === false && await page.locator('#window .ln-report--lost .ln-report__badge').isVisible());
    await lint('поражение'); await shot('porazhenie');
    const fit = await page.evaluate(() => { const r = document.querySelector('#window .ln-report'), f = document.querySelector('#window .ln-foot').getBoundingClientRect(); return { scroll: r.scrollHeight, box: r.clientHeight, footBottom: Math.round(f.bottom), tight: r.classList.contains('is-tight') }; });
    if (view.h >= 844) check('поражение: помещается без прокрутки, кнопки на экране', fit.scroll <= fit.box + 1 && fit.footBottom <= view.h, JSON.stringify(fit));
    else check('поражение: кнопки на экране', fit.footBottom <= view.h, JSON.stringify(fit));
    await leave();

    check('ходы: один вызов на ход, сыгран выбранный Наказ', moves.n > 8 && !moves.bad.length, moves.bad.slice(0, 4).join(' | ') || `ходов ${moves.n}`);
    check('полёт костей: шанс, метки, Дух и Мощь прежние, исхода не видно', moves.flights > 5 && !moves.spoil.length, moves.spoil.slice(0, 4).join(' | ') || `полётов ${moves.flights}`);

    // ── 5. Ведущий не ответил ──
    await page.evaluate(() => { const h = MK.host, q = h.query; h.query = function (v, a) { if (v === 'sandbox_battle') { h.query = q; return Promise.reject(new Error('worker error')); } return q.call(h, v, a); }; });
    await page.locator('.mk-belt__btn[data-sheet=armies]').tap();
    const btn = page.locator('#sheet [data-act=line-trial]').first();
    await btn.waitFor({ state: 'visible', timeout: 8000 }); await btn.scrollIntoViewIfNeeded(); await page.waitForTimeout(450);
    await btn.tap();
    await page.waitForSelector('#window .ln[data-stage=fail]', { timeout: 8000 });
    await page.waitForTimeout(320);
    check('ведущий не ответил: строка об ошибке и «Назад», боя нет', await page.evaluate(() => { const r = document.querySelector('#window .ln'); return !!r.querySelector('.ln-fail__why') && r.querySelector('.ln-fail__why').textContent.trim().length > 3 && !r.querySelector('.ln-field') && /Назад/.test(r.querySelector('[data-ln=leave]').textContent); }));
    await lint('нет ответа ведущего'); await shot('net-otveta');
    await tap('[data-ln=leave]'); await page.waitForTimeout(400);
    check('«Назад» закрывает стол', await page.evaluate(() => !document.querySelector('#window .ln')));
  } catch (e) {
    check('проход дошёл до конца', false, e.message.split('\n')[0]);
    try { await shot('sboy'); } catch (x) { /* снимок не обязателен */ }
  }
  check('нет ошибок консоли', !errs.length, errs.slice(0, 3).join(' | '));
  R.errors.push(...errs);
  await ctx.close();
}

// ═════ Бой мира ═════════════════════════════════════════════════════════════════════════════════════════════════
/**
 * Строй и Круг на живом ведущем (23 §9, И1б-WEB), одна партия за Уэссекс от первого дня: зов кнопкой → лист «Колода»: Готовый
 * строй (до трёх касаний) и карта (до четырёх) → поход → стол открылся этим строем, число кнопки похода — в шапке стола →
 * строй сменён на столе и запомнен войску → Круги своими Наказами, один — по совету воеводы → итог; строй войска бой пережил.
 * Дни между шагами проживаются мимо страницы (быстро); всё, что делает игрок, — касаниями.
 */
async function runLive(browser, url, view) {
  TAG = `живая игра ${view.w}×${view.h}`;
  const ctx = await browser.newContext({ viewport: { width: view.w, height: view.h }, deviceScaleFactor: SCALE, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const errs = [];
  page.on('console', (m) => { if (m.type() === 'error') { errs.push('console: ' + m.text()); log('ОШИБКА консоли:', m.text()); } });
  page.on('pageerror', (e) => { errs.push('pageerror: ' + (e.stack || e.message)); log('ОШИБКА страницы:', e.message); });
  await page.goto(url + '?nosw&seed=870');
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
  await page.tap('#btn-start');
  await page.waitForFunction(() => window.MK && MK.st && MK.host && MK.ACT && MK.map, null, { timeout: 60000 });
  await page.waitForTimeout(1500);
  const { shot, st, until, tap, lint } = kit(page, view, 'live');
  const ev = (f, a) => page.evaluate(f, a), wait = (ms) => page.waitForTimeout(ms);
  const clear = async () => { await ev(() => { for (let i = 0; i < 12 && MK.winOpen; i++) { if (MK.rpEventPage) { MK.rp.closeAll(); MK.rpEventPage = null; } MK.ACT['win-close'](); } if (MK.rp && MK.rp.closeAll) MK.rp.closeAll(); }); await wait(350); };
  const nextDay = async () => { await ev(() => MK.applyNowWar()); await wait(250); await clear(); };
  const army = (id) => ev((id) => MK.host.query('army', { id }), id);
  const cmds = (kind) => ev((k) => window.__cmds.filter((c) => c.kind === k), kind);
  const placed = (x) => JSON.stringify([...x.cols, x.reserve || []].map((c) => c.slice().sort((a, b) => a - b)));
  let taps = 0;
  const press = async (loc) => { taps++; await loc.scrollIntoViewIfNeeded().catch(() => {}); await loc.tap({ timeout: 6000 }); await wait(250); };
  /** Касание 1 — войско: фишка на Ратной ленте; касание 2 — «Строй»: лист открыт на блоке строя. */
  const toArray = async (id, look) => {
    await ev(() => { MK.ACT['close-sheet'](); if (!document.querySelector('#armycard').hidden) MK.ACT['war-cancel'](); }); await wait(350); taps = 0;
    await press(page.locator(`#warstrip [data-act=war-chip][data-army="${id}"]`).first());
    await page.locator('.armycard__acts [data-arr=open]').waitFor({ state: 'visible', timeout: 6000 }); await wait(500);
    if (look) { await ev(() => { const h = document.querySelector('#warhint'); if (h) h.hidden = true; }); await shot('kartochka-voyska-stroy'); }
    await press(page.locator('.armycard__acts [data-arr=open]'));
    await page.locator('#sheet-body .warr').waitFor({ state: 'visible', timeout: 6000 }); await wait(600);
  };
  const block = () => ev(() => { const r = document.querySelector('#sheet-body .warr'); return { say: r.querySelector('.warr__say').innerText.trim(), bad: r.querySelector('.warr__say').classList.contains('is-bad'), on: [...r.querySelectorAll('.warr__form.is-on')].map((e) => e.dataset.id).join(), cols: [...r.querySelectorAll('.warr__col')].map((c) => [...c.querySelectorAll('.warr__card')].map((e) => Number(e.dataset.id))), reserve: [...r.querySelectorAll('.warr__res .warr__card')].map((e) => Number(e.dataset.id)), pw: [...r.querySelectorAll('.warr__pw b')].map((e) => e.textContent).join() }; });
  const said = async (q) => { for (let i = 0; i < 40; i++) { const b = await block(); if (b.bad || b.say === 'Строй принят') return b; await wait(50); } return block(); };
  const pickForm = async (id, form) => { await press(page.locator(`#sheet-body .warr__form[data-id=${form}]`)); return said(); };

  try {
    await ev(() => {
      MK.setRunning(false); window.__cmds = []; const h = MK.host, s = h.submit;
      h.submit = function (c) { window.__cmds.push(c); return s.call(h, c); };
    });
    await clear();
    // ── Война и зов ──
    await ev(async () => {
      await MK.host.submit({ kind: 'set_card_battles', mode: 'all' });
      const m = /\{"cb":"(\w+)","cbName":"[^"]*","target":"([^"]+)","targetName":"[^"]*","ok":true/.exec(JSON.stringify(await MK.host.query('county', { id: 'cty.gwent' })));
      await MK.host.submit({ kind: 'declare_war', cb: m[1], target: m[2] });
    });
    await nextDay();
    await page.locator('.wmust').tap(); await page.waitForSelector('#window .win--muster .mcall', { timeout: 8000 }); await wait(400);
    await page.locator('#window .win--muster .mcall').tap(); await wait(400);
    const raise = await cmds('raise_army');
    check('зов: знак на ленте → «Созвать всех» — один приказ', raise.length === 1 && raise[0].who === 'all', JSON.stringify(raise));
    await clear();
    await ev(async () => { let s = null; let id = null;
      for (let i = 0; i < 60; i++) { // карты сходятся к войску короля: ждём, пока в каждой Колонне кто-то стоит
        s = await MK.host.advance(1);
        for (const a of s.map.armies.filter((x) => x.rel === 'mine')) { const x = await MK.host.query('army', { id: a.id }); if (x && x.array && x.array.canEdit && x.array.cols.every((c) => c.length) && x.array.cols.flat().length >= 4) id = id || a.id; }
        if (id) break;
      }
      window.__id = id; s.events = []; MK.applyState(s);
    }); await wait(500); await clear();
    const id = await ev(() => window.__id);
    if (!check('созванные карты сошлись в войско', !!id)) throw new Error('войска с картами нет');

    // ── Лист «Колода»: Готовый строй, затем карта ──
    let q = await army(id);
    await toArray(id, true);
    let b = await block();
    check('лист «Колода»: строй и Мощь на экране — ответ ведущего', placed(b) === placed(q.array) && b.pw === q.array.colsPower.join() && b.on === (q.array.formation || ''), JSON.stringify(b));
    countNums('лист «Колода»', 'deck', await ev(numbersNow, '#sheet')); await shot('koloda-stroy');
    const want = q.array.formations.find((f) => f.ok && f.id !== q.array.formation && placed(f) !== placed(q.array)) || q.array.formations.find((f) => f.ok && f.id !== q.array.formation);
    b = await pickForm(id, want.id);
    check('Готовый строй: не больше трёх касаний, принят ведущим', taps <= 3 && !b.bad && b.on === want.id && placed(b) === placed(want), `касаний ${taps}; ${b.say}`);
    R.notes.push(`${TAG}: касаний до строя вне боя — ${taps}`); await shot('koloda-gotovyy-stroy');
    await nextDay(); q = await army(id);
    check('назавтра строй записан войску', q.array.formation === want.id, String(q.array.formation));
    await toArray(id); b = await block();
    const from = b.cols.map((c, i) => [c.length, i]).sort((x, y) => y[0] - x[0])[0][1], card = b.cols[from][b.cols[from].length - 1], to = (from + 1) % 3;
    await press(page.locator(`#sheet-body .warr__card[data-id="${card}"]`)); await shot('koloda-karta-i-mesto');
    await press(page.locator(`#sheet-body .warr__put[data-to="${to}"]`)); b = await said();
    check('карта переложена: не больше четырёх касаний, принята ведущим', taps <= 4 && !b.bad && b.cols[to].includes(card), `касаний ${taps}; ${b.say}`);
    R.notes.push(`${TAG}: касаний до перекладки карты вне боя — ${taps}`); await shot('koloda-karta-perelozhena');
    const hand = b; await nextDay(); q = await army(id);
    check('назавтра у войска строй игрока: ручной, карты на своих местах', q.array.formation === null && placed(q.array) === placed(hand), JSON.stringify({ host: q.array.cols, page: hand.cols }));
    await ev(() => MK.ACT['close-sheet']());

    // ── Поход до боя на трёх Колоннах, где нападаем мы ──
    /** Мир идёт сам (как reach в battle-walk.js), пока не настанет канун нашего нападения тремя Колоннами или сам бой. */
    const go = () => ev(async (main) => {
      const h = MK.host, q = (v, a) => h.query(v, a || {}), cmd = (c) => h.submit(c).catch(() => null), G = window.__go = window.__go || { day: 0, seen: 0, set: [] };
      for (let i = 0; i < 2500; i++) {
        if (!G.eve) {
          // враг в нескольких днях — игрок ставит этому войску свой строй; накануне боя (не Стычки) страница читает число кнопки похода
          for (const a of (G.st ? G.st.map.armies : MK.st.map.armies || []).filter((a) => a.rel === 'mine' && a.state !== 'Fighting')) {
            const x = await q('army', { id: a.id }); if (!x || x.inBattle || !x.array || x.array.cols.some((c) => !c.length)) continue;
            for (const en of (x.enemies || []).slice(0, 2)) { const f = await h.forecast('battle_odds', { army: a.id, target: en.id }); if (!f.ok || f.skirmish || f.meetIn > 9) continue; const near = !G.set.includes(a.id); if (near) G.set.push(a.id); if (near || f.meetIn <= 1) { G.eve = !near; if (G.st) { G.st.events = []; MK.applyState(G.st); } return { near, eve: !near, army: a.id, foe: en.id, formation: x.array.formation, date: MK.st.date, main: a.id === main }; } }
          }
        }
        G.eve = false;
        const st = G.st = await h.advance(1); G.day++;
        if (st.gameOver) return { over: true };
        for (const e of (st.events || []).filter((e) => e.kind === 'battle_start')) {
          const b = (await q('battles')).find((x) => x.id === e.battle); if (!b || b.phase !== 'deploy') continue;
          if (b.columns === 3) { st.events = [e]; MK.applyState(st); return { battle: b.id, me: b.me, date: st.date, columns: b.columns }; }
          G.seen++; await cmd({ kind: 'battle_deploy', battle: b.id, auto: true });
        }
        const mine = (st.map.armies || []).filter((a) => a.rel === 'mine' && a.state !== 'Fighting');
        if (G.day % 7 === 0 && st.map.me.muster && st.map.me.muster.show) await cmd({ kind: 'raise_army', who: 'all' });
        if (G.day % 3) continue;
        for (const a of mine) {
          const x = await q('army', { id: a.id }); if (!x || x.error || x.dest || x.inBattle) continue;
          const en = (x.enemies || [])[0], sg = (x.siegeTargets || [])[0];
          if (en) await cmd({ kind: 'move_army', army: a.id, order: 'Attack', target: en.id }); else if (sg) await cmd({ kind: 'move_army', army: a.id, order: 'Siege', county: sg.id });
        }
        for (const e of await q('events')) await cmd({ kind: 'choose_event_option', instance: e.instance, option: e.defaultOption || 0 });
        if (!(st.map.wars || []).some((w) => w.mine) && G.day % 15 === 0) { const m = /\{"cb":"(\w+)","cbName":"[^"]*","target":"([^"]+)","targetName":"[^"]*","ok":true/.exec(JSON.stringify(await q('county', { id: 'cty.gwent' }))); if (m) await cmd({ kind: 'declare_war', cb: m[1], target: m[2] }); }
      }
      return {};
    }, id);
    /** Число на кнопке похода: войско на ленте → стяг врага на карте → кнопка «Напасть · N %» карточки. */
    const button = async (r) => {
      await clear(); await ev(() => { MK.ACT['close-sheet'](); if (!document.querySelector('#armycard').hidden) MK.ACT['war-cancel'](); }); await wait(300);
      await page.locator(`#warstrip [data-act=war-chip][data-army="${r.army}"]`).first().tap(); await wait(900);
      for (let k = 0; k < 3; k++) {
        const p = await ev((foe) => { const h = MK.map.armyHits.find((x) => x.id === foe), o = document.querySelector('#map').getBoundingClientRect(); if (!h) { MK.map.focusArmy(foe, { ms: 0 }); return null; } const x = o.left + h.x + h.w / 2, y = o.top + h.y + 24, t = document.elementFromPoint(x, y); if (!t || !t.closest('#map')) { MK.map.focusArmy(foe, { ms: 0 }); return null; } return [x, y]; }, r.foe);
        if (p) { await page.touchscreen.tap(p[0], p[1]); break; } await wait(500);
      }
      await wait(900);
      return ev(() => { const e = document.querySelector('.armycard__acts .mk-btn--primary'); return e ? { text: e.innerText.replace(/\s+/g, ' ').trim(), n: Number((/(\d+)\s*%/.exec(e.innerText) || [])[1]) } : null; });
    };
    let eve = null, r = null, opened = false; const byHand = new Map();
    for (let k = 0; k < 40 && !opened; k++) {
      r = await go();
      if (r.over || (!r.near && !r.eve && !r.battle)) throw new Error('до боя на трёх Колоннах не дошли');
      if (r.near) { // свой строй рукой: карта из самой людной Колонны — к соседям; не годится — как есть
        await clear(); await toArray(r.army); const x = await block(), f = x.cols.map((c, i) => [c.length, i]).sort((a, c) => c[0] - a[0])[0];
        if (f[0] > 1) { await press(page.locator(`#sheet-body .warr__card[data-id="${x.cols[f[1]][f[0] - 1]}"]`)); await press(page.locator(`#sheet-body .warr__put[data-to="${(f[1] + 1) % 3}"]`)); const y = await said(); if (!y.bad) byHand.set(r.army, placed(y)); }
        await ev(() => MK.ACT['close-sheet']()); await wait(300); continue;
      }
      if (r.eve) { eve = { ...r, btn: await button(r), q: await army(r.army) }; if (eve.btn) await page.screenshot({ path: path.join(SHOTS, `live-${view.w}-05b-knopka-pohoda.png`), scale: SCALE > 1 ? 'device' : 'css' }); else R.notes.push(`${TAG}: ${r.date}: кнопка похода не прочитана — стяг врага закрыт`); await ev(() => { if (!document.querySelector('#armycard').hidden) MK.ACT['war-cancel'](); }); continue; }
      if (eve && r.me === 0 && eve.btn && Number.isFinite(eve.btn.n) && byHand.has(eve.army) && eve.formation === null) { opened = true; break; }
      await page.waitForSelector('#window .ln', { timeout: 8000 }); await wait(400); await clear(); await ev(async (id) => { await MK.host.submit({ kind: 'battle_deploy', battle: id, auto: true }); }, r.battle); eve = null; // обороняемся: накануне кнопки не было
    }
    if (!check('дошли до своего нападения на трёх Колоннах', opened, JSON.stringify(r))) throw new Error('боя нет');
    await page.waitForSelector('#window .ln', { timeout: 8000 });
    let s = await until((x) => x.stage === 'deploy', 8000, 'расстановка'); await wait(400);
    const T = () => ev(() => { const t = document.querySelector('#window .ln')._ln, x = t.drv.battle; return { id: x.id, chance: x.chance, text: x.chanceTextRu, mine: x.deploy && x.deploy.mine, forms: x.deploy && x.deploy.formations, adviser: x.deploy && x.deploy.adviser, advice: x.advice, sel: t.sel, target: t.target, units: x.cols.flatMap((c) => c.units.filter((u) => u.side === x.me)).concat(x.reserve || []).map((u) => ({ id: u.id, power: u.power })) }; });
    let t = await T();
    R.notes.push(`${TAG}: бой №${t.id}, ${r.date}; накануне на кнопке «${eve.btn.text}», в шапке стола «${t.text}»`);
    check('число на кнопке похода = шапка стола', eve.btn.n === t.chance && s.chanceSeen.includes(String(t.chance)), `кнопка ${eve.btn.n}, стол ${t.chance}, на виду «${s.chanceSeen}»`);
    const lead = eve.q.array, at = (x, c) => x.cols.findIndex((l) => l.includes(c));
    check('стол открылся строем, который игрок поставил войску рукой', placed(s.lay) === placed(t.mine) && (t.mine.formation || null) === lead.formation && lead.cols.every((l, i) => l.every((c) => at(t.mine, c) === i || at(t.mine, c) < 0 && !t.units.some((u) => u.id === c))), JSON.stringify({ army: lead.cols, table: t.mine.cols, formation: t.mine.formation }));
    await lint('расстановка строем игрока'); await shot('rasstanovka-na-stole');

    // ── На столе: другой Готовый строй, «Запомнить строй», «В бой» ──
    const others = t.forms.filter((f) => f.ok && f.id !== t.mine.formation && placed(f) !== placed(s.lay)), next = others.find((f) => f.chance !== t.chance) || others[0];
    await tap(`.ln-form[data-id=${next.id}]`); s = await until((x) => !x.busy && !!x.pv, 6000, 'прогноз строя');
    check('строй сменён на столе одним касанием: шанс — с его кнопки', placed(s.lay) === placed(next) && new RegExp(`(^|\\D)${next.chance}(\\D|$)`).test(s.chanceSeen), `${next.nameRu} ${next.chance}; на виду «${s.chanceSeen}»`);
    check('у нового строя — Мощь Колонн ведущего', await ev(() => { const l = document.querySelector('#window .ln')._ln; return !!l.pv.colsPower && [...document.querySelectorAll('#window .ln-field .ln-stack--me .ln-stack__pw b')].map((e) => e.textContent.trim().replace(/\s/g, '')).join() === l.pv.colsPower.join(); }));
    await lint('строй сменён на столе'); await shot('rasstanovka-gotovyy-stroy');
    await wait(330); await tap('[data-ln=d-keep]'); await wait(330); await tap('[data-ln=d-go]');
    s = await until((x) => x.stage === 'order', 8000, 'первый Круг'); await wait(400);
    const dep = (await cmds('battle_deploy')).pop();
    q = await army(eve.army);
    check('«Запомнить строй»: записан войску', dep.formation === next.id && dep.remember === true && q.array.formation === next.id, `${JSON.stringify(dep)}; у войска ${q.array.formation}`);

    // ── Круг: совет по касанию, затем свои Наказы до итога ──
    await lint('Круг до Наказа'); await shot('krug-do-nakaza');
    t = await T(); let own = 0, byAdvice = 0;
    const back = async (n) => { s = await until((x) => (x.stage === 'reveal' && x.rounds > n) || x.stage === 'done', 12000, 'Круг'); if (s.stage === 'reveal') { await until((x) => !x.flying, 6000, 'кости легли'); await wait(350); } };
    for (let i = 0; i < 6 && (s = await st()).stage === 'order'; i++) {
      const n = s.rounds; let k = 0; const t1 = async (x) => { k++; await tap(x); await wait(330); };
      t = await T();
      if (t.advice && t.advice.kind !== 'none' && !byAdvice && await page.locator('#window .ln [data-ln=advice]').filter({ visible: true }).count()) {
        await t1('[data-ln=advice]'); s = await st(); const x = await T();
        check('совет воеводы: касание показывает слова ведущего и выделяет ход, кости не летят', s.hint.includes(t.advice.textRu) && !!x.sel && (x.target ?? null) === t.advice.col && s.rounds === n && s.stage === 'order', `${s.hint} ${JSON.stringify(x.sel)}`);
        await lint('совет воеводы'); await shot('sovet-voevody');
        await t1('[data-ln=play]'); byAdvice = k; await back(n);
        const o = (await cmds('battle_order')).pop();
        check('ход по совету — тот самый Наказ, 2 касания', k === 2 && o.order === t.advice.kind && (o.col ?? null) === t.advice.col, `касаний ${k}; ${JSON.stringify(o)}`);
      } else if (s.orders.includes('press') || s.reserve.length || s.hand.some((c) => c.ok)) {
        const w = s.reserve.length && !own ? '.ln-card--unit:not(.is-off)' : s.orders.includes('press') ? '.ln-foot [data-id=press]' : s.hand.some((c) => c.ok) ? '.ln-card--trick:not(.is-off)' : '.ln-card--unit:not(.is-off)';
        await t1(w); if ((await T()).target == null && await page.locator('#window .ln .ln-pick:not(.is-off)').filter({ visible: true }).count()) await t1('.ln-pick:not(.is-off)');
        check('свой Наказ выбран: главная — «Сыграть и бросить кости»', (await page.locator('#window .ln-btn--go').filter({ visible: true }).innerText()).trim() === 'Сыграть и бросить кости');
        if (!own) { await lint('свой Наказ'); await shot('svoy-nakaz'); }
        await t1('[data-ln=play]'); own = Math.max(own, k); await back(n);
        check('Круг своим Наказом — не больше трёх касаний', k <= 3, `касаний ${k}`);
      } else { await t1('[data-ln=roll]'); await back(n); }
      if (!i) { await lint('Круг после Броска'); await shot('krug-posle-broska'); }
      if (s.stage === 'reveal') { await tap('[data-ln=next]'); await until((x) => x.stage !== 'reveal', 5000, 'дальше'); await wait(400); }
    }
    check('сыграны ход по совету и свой Наказ', byAdvice > 0 && own > 0, `касаний: по совету ${byAdvice}, своё ${own}`);
    s = await until((x) => x.stage === 'done', 6000, 'итог'); await lint('итог боя'); await shot('itog');
    if (await page.locator('#window .mrep').count()) check('итог с «Созвать подмогу»: причина целиком — под «Подробнее»', await ev(() => { const r = document.querySelector('#window .ln'), R = r._ln.drv.report, t = (R.hurt[0] || R.helped[0] || {}).ru; return !t || r.querySelector('.mk-more__body').textContent.includes(t); }));
    R.notes.push(`${TAG}: бой до итога — ${s.won ? 'победа' : 'поражение'}, Кругов ${s.rounds}`);
    await tap('[data-ln=leave]'); await wait(500); await clear();
    q = await army(eve.army);
    if (q && q.array) check('строй войска пережил бой', q.array.formation === next.id, String(q.array.formation)); else R.notes.push(`${TAG}: войско в бою погибло или разошлось — строй после боя не сверен`);
  } catch (e) {
    check('живая игра дошла до конца', false, e.message.split('\n')[0]);
    try { await shot('sboy'); } catch (x) { /* снимок не обязателен */ }
  }
  check('нет ошибок консоли', !errs.length, errs.slice(0, 3).join(' | '));
  R.errors.push(...errs);
  await ctx.close();
}

async function runWorld(browser, url, view) {
  TAG = `мир ${view.w}×${view.h}`;
  const ctx = await browser.newContext({ viewport: { width: view.w, height: view.h }, deviceScaleFactor: SCALE, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  const errs = [];
  page.on('console', (m) => { if (m.type() === 'error') { errs.push('console: ' + m.text()); log('ОШИБКА консоли:', m.text()); } });
  page.on('pageerror', (e) => { errs.push('pageerror: ' + (e.stack || e.message)); log('ОШИБКА страницы:', e.message); });
  await page.goto(url + '?nosw&seed=870');
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
  await page.tap('#btn-start');
  await page.waitForFunction(() => window.MK && MK.st && MK.host && MK.ACT, null, { timeout: 60000 });
  await page.waitForTimeout(1500);
  await page.evaluate(() => {
    for (let i = 0; i < 6 && MK.winOpen; i++) MK.ACT['win-close'](); if (MK.rp && MK.rp.closeAll) MK.rp.closeAll();
    // счёт приказов боя, ушедших ведущему; __bad — подменить Круг в одном приказе (проверка отказа); __gate — придержать день
    window.__cmds = []; window.__gate = null;
    const h = MK.host, s = h.submit, day = MK.applyNowWar;
    h.submit = function (c) { if (/^battle_/.test(c.kind)) { window.__cmds.push(c); if (window.__bad) { window.__bad = false; return s.call(h, { ...c, round: 2 }); } } return s.call(h, c); };
    MK.applyNowWar = async function () { if (window.__gate) await window.__gate; return day(); };
  });
  const { shot, st, until, tap, lint, edit } = kit(page, view, 'world');
  const world = () => page.evaluate(() => { const r = document.querySelector('#window .ln'), T = r && r._ln, b = T && T.drv && T.drv.battle; return { date: MK.st.date, cmds: window.__cmds.length, last: window.__cmds[window.__cmds.length - 1] || null, wins: MK.winCount || 0, kinds: { ...(MK.winKinds || {}) }, toasts: [...document.querySelectorAll('#toasts .toast')].map((t) => t.dataset.text), running: MK.running, w: b && b.world, ends: b && b.roundEnds, id: b && b.id }; });
  /** Числа на столе против отдельного запроса ведущему. */
  const honest = (what) => page.evaluate(async (what) => {
    const r = document.querySelector('#window .ln'), T = r._ln, out = [], txt = (q) => (r.querySelector(q) || {}).textContent || '';
    const b = what === 'past' ? await MK.host.query('battle_log', { from: T.drv.report.logFrom }) : (await MK.host.query('battles', {})).find((x) => x.id === T.drv.battle.id);
    if (!b) return ['боя у ведущего нет'];
    const eq = (n, a, c) => { if (String(a).trim() !== String(c).trim()) out.push(`${n}: на экране «${String(a).trim()}», у ведущего «${c}»`); };
    if (what === 'past') {
      const R = b.report, box = [...r.querySelectorAll('.ln-report__side')], num = (n) => Math.round(n).toLocaleString('ru-RU');
      // на виду — число потерь и Дух; доля и «из скольких» — полосой с подписью и строкой под «Подробнее»
      const loss = (r.querySelector('.mk-more__body .ln-report__loss') || {}).textContent || '';
      [b.me, 1 - b.me].forEach((s, i) => { const L = R.sides.find((x) => x.side === s); eq('Дух', box[i].querySelector('.ln-report__mor > b').textContent, Math.max(0, b.sides[s].morale)); eq('потери', box[i].querySelector('.ln-report__lost > b').textContent, num(L.lost)); eq('потери, доля', box[i].querySelector('.ln-report__bar').getAttribute('aria-label'), `${num(L.lossPct)} % из ${num(L.before)}`); if (!loss.includes(`потери ${num(L.lossPct)} %, ${num(L.lost)} из ${num(L.before)}`)) out.push('под «Подробнее» нет потерь стороны: ' + loss); });
      eq('исход', r.querySelector('.ln-report__badge').textContent, R.won ? 'Победа' : 'Поражение');
      if (R.endRu && R.endRu.trim() !== ((r.querySelector('.ln-report__end') || {}).textContent || '').trim()) out.push('причины конца боя нет на виду целиком');
      const hit = R.fates.filter((f) => f.fate !== 'ok'), line = (r.querySelector('.ln-report__fates') || {}).textContent || '';
      if (R.fates.length && (hit.length ? !hit.slice().sort((x, y) => (y.side === b.me) - (x.side === b.me)).slice(0, 2).every((f) => line.includes(f.name)) : !/Знать цела/.test(line))) out.push('строка судеб знати: ' + line);
      eq('судеб', r.querySelectorAll('.ln-fate').length, R.fates.length);
      if (R.pursuit && R.pursuit.textRu && !r.querySelector('.ln-report').textContent.includes(R.pursuit.textRu)) out.push('Погони нет в итоге');
      if (R.score && !r.querySelector('.ln-report').textContent.includes('+' + String(R.score).replace('.', ','))) out.push('перевеса войны нет в итоге');
      return out;
    }
    // шанс: слова ведущего — в подписи; на виду их короткая форма: то же первое слово и те же числа (или вся строка)
    const nums = (t) => (String(t).match(/\d+/g) || []).join();
    const chance = (want) => { const e = T.edit ? r.querySelector('.ln-dchance') : r.querySelector('.ln-chance'); if (!e || !e.getClientRects().length) { out.push('шанса нет на экране'); return; } const seen = e.textContent.trim(); eq('шанс', T.edit ? seen : e.getAttribute('aria-label'), want); if (seen !== want && !(nums(seen) === nums(want) && want.startsWith(seen.split(/\s+/)[0]))) out.push(`шанс на виду «${seen}» — не слова ведущего «${want}»`); };
    if (what === 'order') {
      chance(b.chanceTextRu);
      const mor = [...r.querySelectorAll('.ln-side__mor > b')].map((e) => e.textContent); eq('Дух врага', mor[0], b.sides[1 - b.me].morale); eq('наш Дух', mor[1], b.sides[b.me].morale);
      // когда Бросок: на виду — через сколько дней (число ведущего), день Круга — в подписи строки
      const h = r.querySelector('.ln-hint'), n = Number(b.world.daysToRound);
      if (!(n > 0 ? new RegExp('Бросок через ' + n + ' (день|дня|дней)') : /Бросок сегодня/).test(h.textContent)) out.push('в подсказке нет срока Броска: ' + h.textContent);
      if (!(h.getAttribute('title') || '').includes(b.world.roundEndsRu)) out.push('в подписи подсказки нет дня Круга: ' + h.getAttribute('title'));
    } else chance(T.pv ? T.pv.chanceTextRu : b.chanceTextRu);
    b.cols.forEach((c, i) => { eq('Надо', r.querySelectorAll('.ln-need__num b')[i].textContent, (T.pv ? T.pv.cols[i].need : c.need) + '+'); c.power.forEach((p, s) => { const el = r.querySelector(`.ln-lane[data-col="${i}"] .ln-stack--${s === b.me ? 'me' : 'foe'} .ln-stack__pw b`); if (el) eq('Мощь', el.textContent, Math.round(p).toLocaleString('ru-RU')); }); });
    return out;
  }, what);
  const same = async (name, what) => { const d = await honest(what); check(name, !d.length, d.slice(0, 4).join(' | ')); };
  const open = async (columns) => {
    const r = await reachBattle(page, { columns });
    if (!r.ok) throw new Error('до боя не дошли: ' + r.why);
    await page.waitForSelector('#window .ln', { timeout: 8000 });
    const s = await until((x) => x.stage === 'deploy', 8000, 'расстановка боя мира');
    await page.waitForTimeout(340);
    R.notes.push(`${TAG}: бой №${r.battle} (${r.date}, Колонн ${r.columns}) — через ${r.days} дн.`);
    return s;
  };
  const twice = (sel) => page.evaluate((q) => { const e = [...document.querySelectorAll('#window .ln ' + q)].find((x) => x.checkVisibility()); e.click(); e.click(); }, sel);
  const played = [], spoil = [], badMove = [];
  /** Наказ: выбрать, дважды коснуться «Сыграть», прожить дни, досмотреть бросок. first — осмотреть ожидание и бросок. */
  const round = async (want, first) => {
    let s = await st();
    const w0 = await world(), before = s;
    let sel = '[data-ln=play]', col = null;
    if (want === 'card') { const c = s.hand.find((x) => x.ok); await tap(`.ln-card--trick[data-id="${c.id}"]`); await sleep(80); if (c.cols.length && s.needs.length > 1) await tap(`.ln-pick[data-col="${c.cols[0]}"]`); }
    else if (want === 'unit') { await tap('.ln-card--unit:not(.is-off)'); await sleep(80); if (s.needs.length > 1) await tap('.ln-pick:not(.is-off)'); }
    else if (want === 'press' || want === 'brace') { await tap(`.ln-foot [data-id=${want}]`); await sleep(80); if (s.needs.length > 1) await tap('.ln-pick[data-col="1"]'); }
    else if (want === 'retreat') { await tap('[data-ln=menu]'); await sleep(120); await tap('.ln-sheet [data-ln=retreat]'); await sleep(80); sel = '[data-ln=retreat-yes]'; }
    else sel = `[data-ln=${want === 'none' ? 'roll' : want}]`;
    await sleep(80);
    if (first) { await lint(`Наказ выбран: ${want}`); await shot('nakaz-' + want); await page.evaluate(() => { window.__gate = new Promise((r) => { window.__open = r; }); }); }
    await twice(sel);
    if (first) {
      s = await until((x) => x.stage === 'wait', 4000, 'дни до Круга');
      // сколько ждать — кружками по дням (прожитый залит); словами — в подписи
      check('дни до Круга: видно, что приказано и сколько ждать', await page.evaluate(() => { const p = document.querySelector('#window .ln-wait'), w = document.querySelector('#window .ln')._ln.drv.battle.world; if (!p) return false; const d = p.querySelector('.ln-wait__days'), all = d ? d.querySelectorAll('i').length : 0, left = d ? d.querySelectorAll('i:not(.is-gone)').length : 0; return all > 0 && left === Math.max(0, Number(w.daysToRound) || 0) && /До Круга \d+ д|Сегодня Круг/.test(d.getAttribute('aria-label')) && !!p.querySelector('.ln-reveal__ord') && p.querySelector('.ln-reveal__ord').textContent.trim().length > 3; }), await page.evaluate(() => { const p = document.querySelector('#window .ln-wait'); return p.innerText.replace(/\s+/g, ' ') + ' · ' + p.getAttribute('aria-label'); }));
      await lint('дни до Круга'); await shot('dni-do-kruga');
      const t0 = Date.now();
      await page.evaluate(() => { window.__gate = null; window.__open(); });
      await until((x) => x.stage !== 'wait', 6000, 'день Круга');
      check('дни до Круга проходят быстро', Date.now() - t0 < 3000, `${Date.now() - t0} мс, ${w0.w.daysToRound} дн.`);
    }
    s = await until((x) => (x.stage === 'reveal' && x.rounds > before.rounds) || x.stage === 'done', 9000, 'Круг боя мира');
    const w1 = await world();
    if (w1.cmds !== w0.cmds + 1) badMove.push(`${want}: приказов ${w1.cmds - w0.cmds} за двойное касание`);
    if (w1.last.order !== want) badMove.push(`${want}: ушло ${w1.last.order}`);
    if (want !== 'retreat' && w1.date !== w0.ends) badMove.push(`${want}: Круг сыгран ${w1.date}, ждали ${w0.ends}`);
    if (want === 'press' || want === 'brace' || want === 'none' || want === 'card' || want === 'unit') { if (!s.last || s.last.kind !== want) badMove.push(`выбрано ${want}, сыграно ${s.last && s.last.kind}`); }
    if (s.flying) {
      for (const k of ['chance', 'marks', 'morale', 'power']) if (JSON.stringify(s.face[k]) !== JSON.stringify(before.face[k])) spoil.push(`${want}: ${k} ${JSON.stringify(before.face[k])} → ${JSON.stringify(s.face[k])}`);
      if (s.tells) spoil.push(`${want}: исход виден до броска`);
      const fresh = w1.toasts.filter((t) => !w0.toasts.includes(t)); // висевшая до Наказа весть исхода не знает
      if (fresh.length) spoil.push(`${want}: вести поверх стола: ${fresh.join(' | ')}`);
      if (first) await shot('brosok');
    }
    played.push(want);
    if (s.stage === 'reveal') {
      if (s.flying) { await until((x) => !x.flying, 6000, 'кости легли'); }
      if (first) { await lint('Круг сыгран'); await shot('krug-sygran'); }
      await sleep(320);
      await tap('[data-ln=next]');
    }
    s = await until((x) => x.stage === 'order' || x.stage === 'done', 4000, 'следующий шаг');
    await page.waitForTimeout(340); // второй тап двойного касания стол не слушает
    return s;
  };
  const finish = async (name, shots) => {
    let s = await st();
    if (s.stage === 'order') {
      const w0 = await world(), left = s.rounds; // «Доиграть воеводой»: приказ auto на каждый оставшийся Круг, вопрос — один
      await tap('[data-ln=menu]'); await sleep(120); await tap('.ln-sheet [data-ln=rest]'); await sleep(120); await twice('[data-ln=rest-yes]');
      s = await until((x) => (x.stage === 'reveal' && x.decided) || x.stage === 'done' || (x.stage === 'order' && !x.busy), 30000, 'воевода доигрывает');
      const w1 = await world();
      if (w1.cmds - w0.cmds !== s.rounds - left || w1.last.order !== 'auto') badMove.push(`доиграть воеводой: приказов ${w1.cmds - w0.cmds}, Кругов ${s.rounds - left}`);
      for (let i = 0; i < 6 && (s = await st()).stage === 'reveal'; i++) { await sleep(330); await tap('[data-ln=next]'); await sleep(80); }
      played.push('auto');
    }
    s = await until((x) => x.stage === 'done', 5000, 'итог');
    await same(`${name}: итог на экране — числа ведущего`, 'past');
    if (shots) { await lint(`${name}: итог`); await shot('itog-' + shots); await tap('[data-ln=log]'); await lint(`${name}: ход боя`); await shot('hod-' + shots); await tap('.ln-x'); }
    return s;
  };
  const leave = async () => { await tap('[data-ln=leave]'); await page.waitForTimeout(400); };
  /** Окна, что ждали своей очереди (враг у границы, Вести), к бою не относятся: закрыть. */
  const clear = async () => { await page.evaluate(() => { for (let i = 0; i < 12 && MK.winOpen; i++) { if (MK.rpEventPage) { MK.rp.closeAll(); MK.rpEventPage = null; } MK.ACT['win-close'](); } if (MK.rp && MK.rp.closeAll) MK.rp.closeAll(); }); await page.waitForTimeout(350); };

  try {
    // ── 1. Первый настоящий бой партии ──
    let s = await open(0), w0 = await world();
    await lint('первый бой: расстановка'); await shot('pervyy-rasstanovka');
    await same('первый бой: прогноз расстановки — от ведущего', 'deploy');
    await twice('[data-ln=d-go]');
    s = await until((x) => x.stage === 'order', 6000, 'первый Круг');
    let w1 = await world();
    check('первый бой: «В бой» двойным касанием — один приказ', w1.cmds === w0.cmds + 1 && w1.last.kind === 'battle_deploy', JSON.stringify(w1.last));
    await page.waitForTimeout(340);
    await lint('первый бой: Круг'); await shot('pervyy-krug');
    await same('первый бой: числа стола — от ведущего', 'order');
    await round('none', false);
    s = await finish('первый бой', 'pervyy');
    const kinds = (await world()).kinds;
    await leave();
    check('первый бой: одно окно на весь бой', kinds.battle_start === 1 && !kinds.battle_report, JSON.stringify(kinds));
    await clear();

    // ── 2. Три Колонны: своя расстановка, Наказы, отказ, уход и возврат ──
    s = await open(3);
    await lint('три Колонны: расстановка'); await shot('rasstanovka');
    const fat = s.lay.cols.map((c, i) => [c.length, i]).sort((a, b) => b[0] - a[0])[0][1], to = (fat + 1) % 3, card = s.lay.cols[fat][s.lay.cols[fat].length - 1];
    await same('три Колонны: прогноз расстановки — от ведущего', 'deploy');
    await edit();
    await lint('три Колонны: перестановка'); await shot('perestanovka');
    await tap(`.ln-drow[data-id="${card}"]`); await sleep(60); await tap(`[data-ln=d-put][data-to="${to}"]`);
    s = await until((x) => !x.busy && x.lay.cols[to].includes(card), 6000, 'карта переставлена');
    check('своя расстановка: прогноз нового строя пришёл', !!s.pv && s.pv.ok === true, s.hint);
    await same('своя расстановка: «Надо» и шанс — из прогноза', 'deploy');
    await lint('своя расстановка'); await shot('svoya-rasstanovka');
    await tap('[data-ln=d-go]');
    s = await until((x) => x.stage === 'order', 6000, 'первый Круг');
    check('своя расстановка: ведущий её принял', await page.evaluate(([c, to]) => { const b = document.querySelector('#window .ln')._ln.drv.battle; return b.cols[to].units.some((u) => u.id === c && u.side === b.me); }, [card, to]));
    await page.waitForTimeout(340);
    await lint('три Колонны: Круг'); await shot('krug');
    await same('три Колонны: числа стола — от ведущего', 'order');
    await tap('.ln-need'); await lint('разбор «Надо»'); await shot('razbor'); await tap('.ln-x');
    await page.evaluate(() => { window.__bad = true; }); w0 = await world();
    await tap('[data-ln=roll]'); await sleep(300); s = await st();
    check('отказ ведущего: строкой на месте, день не прошёл', s.stage === 'order' && s.hintBad && s.hint.length > 5 && (await world()).date === w0.date, s.hint);
    await lint('отказ ведущего'); await shot('otkaz');
    await round('press', true);

    // ушли из-за стола: часы стоят, бой ждёт, вернуться можно из вести
    s = await st();
    if (s.stage === 'order') {
      w0 = await world();
      await leave();
      w1 = await world();
      check('ушли из боя: стол закрыт, часы стоят, весть зовёт назад', !(await st()) && !w1.running && await page.locator('#toasts [data-act=battle-open]').isVisible());
      await shot('ushli');
      // окна, пришедшие в день этого Круга (Весть двора, свиток), игрок решает раньше, чем вернётся: стол встаёт за Вестью (app.js, «К бою»)
      // по одному, как игрок: следующее окно рисуется не сразу
      for (let i = 0; i < 6 && await page.evaluate(() => MK.winOpen || !!MK.rpEventPage); i++) {
        if (!i) R.notes.push(`${TAG}: в день Круга пришли другие окна — закрыты до возврата к бою`);
        await page.evaluate(() => { if (MK.rpEventPage) { MK.rp.closeAll(); MK.rpEventPage = null; } MK.ACT['win-close'](); }); await page.waitForTimeout(450);
      }
      // лист войска врага, пока его Запас закрыт: карт Запаса в нём нет, о них — строка ведущего, люди сочтены без них
      const foeArmy = await page.evaluate(async (id) => {
        const b = (await MK.host.query('battles', {})).find((x) => x.id === id), foe = b && b.sides[1 - b.me];
        if (!foe || !foe.reserveCount || foe.reserve) return null;
        for (const a of MK.st.war.armies.filter((y) => y.rel !== 'mine')) {
          const q = await MK.host.query('army', { id: a.id });
          if (q && q.reserveHidden > 0) return { id: a.id, hidden: q.reserveHidden, words: q.reserveHiddenRu, men: q.men, sum: (q.units || []).reduce((n, u) => n + u.men, 0), count: foe.reserveCount, mapMen: a.men };
        }
        return { id: null };
      }, w0.id);
      if (foeArmy && foeArmy.id) {
        await page.evaluate((id) => MK.openSheet('army', id), foeArmy.id); await page.waitForTimeout(900);
        const t = await page.locator('#sheet-body').innerText();
        check('лист войска врага: карт закрытого Запаса нет, о них — строка ведущего', t.includes(foeArmy.words) && foeArmy.hidden <= foeArmy.count && foeArmy.men === foeArmy.sum && (foeArmy.mapMen == null || foeArmy.mapMen === foeArmy.men), JSON.stringify(foeArmy));
        const note = await page.evaluate((w) => { const e = [...document.querySelectorAll('#sheet-body p')].find((x) => x.textContent.includes(w)); if (!e) return null; const r = e.getBoundingClientRect(); return { px: parseFloat(getComputedStyle(e).fontSize), left: r.left, right: r.right, vw: innerWidth }; }, foeArmy.words);
        check('лист войска врага: строка о Запасе не мельче 12 px и в пределах экрана', !!note && note.px >= 12 && note.left >= 0 && note.right <= note.vw + 0.5, JSON.stringify(note));
        await page.evaluate((w) => { const e = [...document.querySelectorAll('#sheet-body p')].find((x) => x.textContent.includes(w)); if (e) e.scrollIntoView({ block: 'center' }); }, foeArmy.words);
        // окно, ждущее своей очереди поверх листа (Весть, свиток), на снимок не идёт: игрок увидит лист, закрыв его
        await page.evaluate(() => { const w = document.querySelector('#window'); if (w) { w.dataset.was = w.style.visibility; w.style.visibility = 'hidden'; } });
        await shot('list-vraga');
        await page.evaluate(() => { const w = document.querySelector('#window'); if (w) { w.style.visibility = w.dataset.was || ''; delete w.dataset.was; } });
        await page.evaluate(() => MK.ACT['close-sheet']()); await page.waitForTimeout(300);
      } else if (foeArmy) check('лист войска врага: закрытый Запас есть, а войска с ним ведущий не назвал', false);
      else R.notes.push(`${TAG}: Запас врага в этом бою пуст или открыт — лист войска врага не сверен`);
      // Наказ отдан, а стол закрыт: вошедший видит Наказ и ждёт Круга кнопкой
      const early = await page.evaluate(async ([id, round, left]) => { if (left < 2) return false; const r = await MK.host.submit({ kind: 'battle_order', battle: id, round, order: 'brace', col: 0 }); if (r.status !== 'queued') return false; await MK.applyNowWar(); return true; }, [w0.id, s.round, w0.w.daysToRound]);
      // назад — из вести; если её закрыла пришедшая следом (в войне над картой видна одна весть) — касанием печати боя на карте
      const byNote = await page.evaluate(() => { const b = document.querySelector('#toasts [data-act=battle-open]'), r = b && b.getBoundingClientRect(), t = r && r.height ? document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2) : null; return !!t && b.contains(t); });
      if (byNote) await page.locator('#toasts [data-act=battle-open]').tap();
      else {
        const seal = async () => page.evaluate((id) => { const h = MK.map.sealHits.find((x) => x.b && x.b.id === id), o = MK.map.over.getBoundingClientRect(); if (!h) return null; const x = o.left + h.x + h.w / 2, y = o.top + h.y + h.h / 2, t = document.elementFromPoint(x, y); return { x, y, county: h.b.county, free: !!t && (t === MK.map.over || !!t.closest('#map')) }; }, w0.id);
        let at = await seal();
        if (at && !at.free) { await page.evaluate((c) => MK.map.centerOn(c), at.county); await page.waitForTimeout(700); at = await seal(); }
        check('весть «К бою» закрыта другой вестью — печать боя на карте видна и свободна', !!at && at.free, JSON.stringify(at));
        R.notes.push(`${TAG}: весть «К бою» закрыта пришедшей следом — возврат к бою касанием печати на карте`);
        await page.touchscreen.tap(at.x, at.y);
      }
      await page.waitForSelector('#window .ln', { timeout: 6000 });
      let back = await until((x) => x.stage === 'order', 6000, 'возврат в бой'); await page.waitForTimeout(340);
      check('вернулись: тот же бой, тот же Круг', back.round === s.round && back.rounds === s.rounds);
      if (early) {
        check('Наказ отдан раньше: сказано какой, главная кнопка — «К Броску»', /Наказ(:| отдан)/.test(back.hint) && await page.locator('#window .ln-btn--go[data-ln=wait]').isVisible(), back.hint);
        await lint('Наказ уже отдан'); await shot('nakaz-otdan');
        await tap('[data-ln=wait]');
        s = await until((x) => x.stage === 'reveal' && x.rounds > back.rounds, 9000, 'Круг по отданному Наказу');
        check('отданный Наказ сыгран', !!s.last && s.last.kind === 'brace', JSON.stringify(s.last)); played.push('brace');
        await until((x) => !x.flying, 6000, 'кости легли'); await sleep(320); await tap('[data-ln=next]'); await sleep(380);
      }
    }
    s = await st();
    if (s.stage === 'order') await round(s.reserve.length ? 'unit' : s.hand.some((c) => c.ok) ? 'card' : 'none', true);
    await finish('три Колонны', 'tri');
    const from = await page.evaluate(() => document.querySelector('#window .ln')._ln.drv.report.logFrom);
    await leave(); await clear();

    // ── 3. Ещё бои: недостающие Наказы, затем отступление ──
    for (let k = 0; k < 5 && new Set(played.filter((x) => ['press', 'brace', 'unit', 'card'].includes(x))).size < 3; k++) {
      await open(3); await tap('[data-ln=d-go]'); s = await until((x) => x.stage === 'order', 6000, 'Круг'); await page.waitForTimeout(340);
      for (let i = 0; i < 4 && s.stage === 'order'; i++) { const w = ['card', 'unit', 'brace', 'press'].find((x) => !played.includes(x) && (x === 'card' ? s.hand.some((c) => c.ok) : x === 'unit' ? s.reserve.length : s.orders.includes(x))) || 'none'; s = await round(w, w === 'card'); }
      await finish('ещё бой', ''); await leave(); await clear();
    }
    check('сыграны Круги с тремя разными Наказами', new Set(played.filter((x) => x !== 'auto' && x !== 'none')).size >= 3, played.join(', '));
    let gone = false;
    for (let k = 0; k < 5 && !gone; k++) {
      await open(3); await tap('[data-ln=d-go]'); s = await until((x) => x.stage === 'order', 6000, 'Круг'); await page.waitForTimeout(340);
      for (let i = 0; i < 3 && s.stage === 'order' && !s.canRetreat; i++) s = await round('none', false);
      if (s.stage === 'order' && s.canRetreat) { s = await round('retreat', false); gone = true; check('отступление: поражение, итог показан', s.stage === 'done' && s.won === false); await lint('итог отступления'); await shot('otstuplenie'); }
      else await finish('бой до отступления', '');
      await leave(); await clear();
    }
    check('отступление сыграно', gone);
    check('ходы: двойное касание — один приказ, Круг — в свой день, сыгран выбранный Наказ', !badMove.length, badMove.slice(0, 4).join(' | ') || `ходов ${played.length}`);
    check('полёт костей: исхода не видно ни на столе, ни в вестях', !spoil.length, spoil.slice(0, 4).join(' | '));

    // ── 4. Запись прошедшего боя и бой, которого уже нет ──
    await page.evaluate((f) => MK.openWindow({ kind: 'battle_log', from: f, title: 'Битва' }), from);
    await until((x) => x.stage === 'done', 6000, 'запись боя'); await page.waitForTimeout(340);
    await same('запись боя: числа ведущего', 'past'); await lint('запись боя'); await leave(); await clear();
    await page.evaluate(() => MK.openWindow({ kind: 'battle_start', battle: 99999, title: 'Битва' })); await page.waitForTimeout(600);
    check('боя уже нет: весть вместо пустого окна', await page.evaluate(() => !MK.winOpen && [...document.querySelectorAll('#toasts .toast')].some((t) => /уже решена/.test(t.textContent))));

    // ── 5. Лист «Войско» и лист войска: один прогноз, прежних слов нет ──
    await page.evaluate(() => MK.openSheet('armies', '')); await page.waitForTimeout(700);
    const sheet = await page.locator('#sheet-body').innerText();
    check('лист «Войско»: прежних слов правил нет', !/стойк|Надбавк|Колода действий/i.test(sheet));
    check('лист «Войско»: какие бои вести самому', await page.locator('#sheet-body [data-act=card-battles]').count() === 3);
    await page.locator('#sheet-body [data-act=card-battles][data-mode=all]').scrollIntoViewIfNeeded(); await shot('list-voysko');
    const a = await page.evaluate(async () => { for (const x of MK.st.war.armies.filter((y) => y.rel === 'mine')) { const q = await MK.host.query('army', { id: x.id }); if (q.enemies && q.enemies.length) return { id: x.id, foe: q.enemies[0].id, odds: await MK.host.forecast('battle_odds', { army: x.id, target: q.enemies[0].id }) }; } return null; });
    if (a && a.odds.ok) {
      await page.evaluate((id) => MK.openSheet('army', id), a.id); await page.waitForTimeout(900);
      const t = await page.locator('#sheet-body').innerText();
      check('лист войска: прогноз — слова ведущего, старых слов нет', t.includes(a.odds.chanceTextRu) && !/шанс \d+ %|Колода действий/i.test(t), a.odds.chanceTextRu);
      await shot('list-voyska');
      await page.evaluate(() => MK.ACT['close-sheet']());
    } else R.notes.push(`${TAG}: врага рядом с нашим войском нет — прогноз листа войска не сверен`);

    // ── 6. Вести боя без окна: Круг Стычки, которую ведёт воевода, и бой, распавшийся без исхода ──
    // События подставлены в ответ ведущего за один день: страница должна показать его слова строкой сверху, окна не
    // открывать, а ждавшее в очереди окно распавшегося боя — снять.
    await clear();
    const news = await page.evaluate(async () => {
      const h = MK.host, adv = h.advance;
      const fake = [
        { kind: 'battle_round', mode: 'toast', battle: 987654, title: 'Стычка — проверка', text: 'Сеча: прошлый Круг вёл воевода.' },
        { kind: 'battle_off', mode: 'toast', battle: 987655, title: 'Битва — проверка', text: 'Заключён мир: войска разошлись, бой остался без исхода.', peace: true },
      ];
      MK.windows.push({ kind: 'battle_start', mode: 'pause', battle: 987655, title: 'Битва — проверка' });
      h.advance = async function (...a) { const st = await adv.apply(h, a); h.advance = adv; return { ...st, events: [...(st.events || []).filter((e) => e.mode !== 'pause'), ...fake] }; };
      await MK.applyNowWar();
      h.advance = adv;
      const toasts = [...document.querySelectorAll('#toasts .toast')].map((t) => ({ text: t.textContent, act: t.dataset.act || '', battle: t.dataset.battle || '' }));
      return { win: MK.winOpen ? String(MK.winCur && MK.winCur.kind) : '', queued: MK.windows.filter((w) => w.kind === 'battle_start').map((w) => w.battle), toasts };
    });
    const quiet = news.toasts.find((t) => t.text.includes('Стычка — проверка'));
    check('Круг Стычки под воеводой: весть сверху, а не окно', !!quiet && !news.win && !news.queued.includes(987654), JSON.stringify({ win: news.win, queued: news.queued }));
    check('Круг Стычки под воеводой: весть зовёт к столу', !!quiet && quiet.act === 'battle-open' && quiet.battle === '987654', JSON.stringify(quiet || null));
    check('бой распался: причина словами ведущего, окна нет', news.toasts.some((t) => t.text.includes('бой остался без исхода')) && !news.win, news.toasts.map((t) => t.text).join(' | '));
    check('бой распался: окно этого боя из очереди снято', !news.queued.includes(987655), JSON.stringify(news.queued));
    await shot('vesti-boya');
  } catch (e) {
    check('проход дошёл до конца', false, e.message.split('\n')[0]);
    try { await shot('sboy'); } catch (x) { /* снимок не обязателен */ }
  }
  check('нет ошибок консоли', !errs.length, errs.slice(0, 3).join(' | '));
  R.errors.push(...errs);
  await ctx.close();
}

(async () => {
  if (!VIEWS.length) { console.error('--view ' + ONLY + ': такого экрана нет, есть 390 и 360'); process.exit(2); }
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  for (const f of fs.readdirSync(SHOTS)) if (/^(line|line-array|live|world)-\d+-.*\.png$/.test(f)) fs.unlinkSync(path.join(SHOTS, f));
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const browser = await chromium.launch();
  try { for (const v of VIEWS) { if (LIVE) { await runLive(browser, url, v); continue; } if (SANDBOX) await runView(browser, url, v); if (WORLD && !ARRAY) { await runLive(browser, url, v); await runWorld(browser, url, v); } } } finally { await browser.close(); srv.close(); }
  const bad = R.checks.filter((c) => !c.ok);
  console.log('');
  const med = (a) => { const s = a.slice().sort((x, y) => x - y); return s.length ? (s.length % 2 ? s[(s.length - 1) / 2] : Math.round((s[s.length / 2 - 1] + s[s.length / 2]) / 2)) : 0; };
  for (const k of ['battle_round', 'battle_report']) if (TALLY[k].length) log(`слова · ${BUDGET[k].ru}${k === 'battle_round' ? ' (бои после первого)' : ''}: экранов ${TALLY[k].length}, медиана ${med(TALLY[k])}, больше всего ${Math.max(...TALLY[k])} (норма ${BUDGET[k].norm}, предел ${BUDGET[k].max})${WORDS ? '' : ' — сверка с пределом: --words'}`);
  if (TALLY.first.length) log(`слова · Круг первого боя и сказания (знаки подписаны словами, вместе со строкой-указателем): экранов ${TALLY.first.length}, медиана ${med(TALLY.first)}, больше всего ${Math.max(...TALLY.first)} (предел ${FIRST_MAX})`);
  if (TALLY.once.length) log(`слова · строка-указатель первого боя и пробы (слова ведущего, в счёт входит): ${[...new Set(TALLY.once)].sort((x, y) => x - y).join(', ')}; бюджет строки Круга сказания — ${BUDGET.tale_round_line.max}`);
  if (TALLY.edit.length) log(`слова · экран перестановки карт (по кнопке «Переставить карты»): до ${Math.max(...TALLY.edit)}`);
  for (const k of ['deck', 'deploy', 'order']) if (NUMS[k].length) log(`чисел на экране · ${{ deck: 'лист «Колода»', deploy: 'расстановка', order: 'Круг' }[k]}: больше всего ${Math.max(...NUMS[k])} (предел ${NUM_MAX[k]})`);
  for (const n of R.notes) log(n);
  for (const c of bad) log('НЕ СОШЛОСЬ:', c.name, c.info ? '— ' + c.info : '');
  log(`итог: проверок ${R.checks.length}, сошлось ${R.checks.length - bad.length}, не сошлось ${bad.length}, ошибок консоли ${R.errors.length}; снимки — ${SHOTS}`);
  if (!R.checks.length) { console.error('ни одной проверки не прошло'); process.exit(2); }
  process.exit(bad.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
