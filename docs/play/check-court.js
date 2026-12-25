#!/usr/bin/env node
// Проверка листа «Двор» (20 §1.3, §5, §6; приёмка AC-D, AC-I, AC-G): headless Chromium 390×844, касания.
// Три прохода: образцы ответов (?menufix=1) со всеми разделами; те же образцы «пусто и война»; живой хост без образцов —
// если вид ещё не известен сборке, на экране одна честная строка, если известен — настоящие данные. Ноль ошибок консоли.
//
//   node docs/play/check-court.js --shots <папка> [--report out.json]
//
// Нужен собранный docs/play (tools/mk-web/build.sh) и пакет playwright. Корень сайта — docs/.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SHOTS = path.resolve(arg('shots', path.join(require('os').tmpdir(), 'mk-check-court')));
const FIXFILE = path.join(DOCS, 'play', 'js', 'menus', 'fixtures-court.json');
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

const log = (...a) => console.log('[court]', ...a);
const R = { checks: {}, notes: [], errors: [] };
const check = (k, ok, info = '') => { R.checks[k] = !!ok; log(ok ? 'да ' : 'НЕТ', k, info); };

async function boot(browser, url, query, patch) {
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, hasTouch: true, isMobile: true, locale: 'ru-RU' });
  const page = await ctx.newPage();
  await page.addInitScript(() => { window.__q = (s) => [...document.querySelectorAll(s)].find((e) => !e.closest('.is-closing')) || null; });
  page.on('console', (m) => { if (m.type() === 'error') { R.errors.push('console: ' + m.text()); log('ОШИБКА консоли:', m.text()); } });
  page.on('pageerror', (e) => { R.errors.push('pageerror: ' + (e.stack || e.message)); log('ОШИБКА страницы:', e.message); });
  if (patch) await page.route('**/fixtures-court.json', (r) => { const f = JSON.parse(fs.readFileSync(FIXFILE, 'utf8')); patch(f); return r.fulfill({ json: f }); });
  await page.goto(url + query);
  await page.waitForSelector('#btn-start:not([disabled])', { timeout: 120000 });
  await page.tap('#btn-start');
  await page.waitForSelector('#game:not([hidden])', { timeout: 60000 });
  await page.waitForFunction(() => window.MK && MK.rp && MK.rp.court, null, { timeout: 30000 });
  await page.waitForTimeout(1500);
  const clear = async () => { await page.evaluate(() => { for (let i = 0; i < 6 && MK.winOpen; i++) MK.ACT['win-close'](); MK.rp.closeAll(); MK.ACT['close-sheet'](); }); await page.waitForTimeout(400); };
  await clear();
  // касание настоящее: элемент должен быть виден и не закрыт другим
  const tap = async (sel) => { const l = page.locator(sel).filter({ visible: true }).first(); await l.scrollIntoViewIfNeeded(); await page.waitForTimeout(380); await l.tap({ timeout: 5000 }); await page.waitForTimeout(650); };
  const ev = (f, a) => page.evaluate(f, a);
  const shot = async (name) => { await page.waitForTimeout(350); await page.screenshot({ path: path.join(SHOTS, name + '.png'), scale: 'css' }); };
  const text = (sel) => ev((s) => { const e = __q(s); return e ? e.innerText : ''; }, sel);
  const has = (sel) => ev((s) => !!__q(s), sel);
  return { ctx, page, tap, ev, shot, text, has, clear };
}

/** AC-G1, G3, G4 и цели касания: у каждой погашенной кнопки причина, нет латиницы, полоса помещается, всё не ниже 44 px. */
async function lint(P, name, root) {
  const r = await P.ev((sel) => {
    const el = __q(sel); if (!el) return { miss: true };
    const vis = (b) => b.offsetParent !== null && b.getBoundingClientRect().height > 0;
    const btns = [...el.querySelectorAll('button, select, summary')].filter(vis);
    const strip = [...document.querySelectorAll('.court-tabs')].find(vis);
    return { mute: btns.filter((b) => b.disabled && !(b.querySelector('.mk-btn__reason') && b.querySelector('.mk-btn__reason').textContent.trim())).map((b) => b.textContent.trim().slice(0, 40)),
      latin: (el.innerText.match(/\b[A-Za-z]{2,}\b/g) || []).slice(0, 5), stub: /не моделируется|undefined|null|NaN|\[object/.test(el.innerText),
      low: btns.filter((b) => { const q = b.getBoundingClientRect(); return q.height < 43.5 || q.width < 43.5; }).map((b) => b.textContent.trim().slice(0, 30) + ' ' + Math.round(b.getBoundingClientRect().width) + '×' + Math.round(b.getBoundingClientRect().height)),
      wide: el.scrollWidth > el.clientWidth + 1, strip: strip ? strip.scrollWidth <= strip.clientWidth : true };
  }, root);
  check(`${name}: у погашенных кнопок есть причина`, !r.miss && !r.mute.length, r.miss ? 'нет ' + root : r.mute.join(' | '));
  check(`${name}: без латиницы и заглушек`, !r.miss && !r.latin.length && !r.stub, (r.latin || []).join(','));
  check(`${name}: цели касания от 44 px`, !r.miss && !r.low.length, (r.low || []).join(' | '));
  check(`${name}: ничего не шире экрана`, !r.miss && !r.wide && r.strip);
}

(async () => {
  if (!fs.existsSync(path.join(DOCS, 'play', '_framework', 'dotnet.js'))) { console.error('docs/play/_framework не собран: tools/mk-web/build.sh'); process.exit(2); }
  fs.mkdirSync(SHOTS, { recursive: true });
  const srv = await serve();
  const url = 'http://127.0.0.1:' + srv.address().port + '/play/index.html';
  const browser = await chromium.launch();
  const fix = JSON.parse(fs.readFileSync(FIXFILE, 'utf8'));
  try {
    // ── 1. Образцы: все разделы ──
    let P = await boot(browser, url, '?nosw&menufix=1');
    await P.page.waitForFunction(() => MK.cache && MK.cache['rp.intrigue'] && MK.cache.diplomacy, null, { timeout: 10000 }).catch(() => {});
    check('значок «Двор» = сумма дел', (await P.text('#badge-court')).trim() === String(fix.query['rp.intrigue'].badge.count + fix.query.diplomacy.badge.count + await P.ev(() => MK.st.pending || 0)));
    await P.tap('[data-act=belt][data-sheet=court]');
    check('«Двор» открывает «Я» по умолчанию', await P.has('[data-screen=S9R] .court-tabs .is-on[data-tab=me]'));
    await P.shot('menu-me');
    await lint(P, 'Я: полоса', '[data-screen=S9R] .court-tabs');
    await P.tap('[data-screen=S9R] .court-tab[data-tab=diplomacy]');
    check('D1: «Дипломатия» за два касания, все государи на месте', await P.ev(() => document.querySelectorAll('#sheet-body .crow[data-act=court-person]:not(.crow--free)').length) === fix.query.diplomacy.rulers.length);
    check('вольные вассалы — своим разделом', await P.ev(() => document.querySelectorAll('#sheet-body [data-sec=free] .crow--free').length) === fix.query.diplomacy.freeVassals.length && /вольный вассал/.test(await P.text('#sheet-body [data-sec=free]')));
    check('G5: подсказка при первом входе', await P.has('.mhint[data-hint=diplomacy]'));
    await P.shot('menu-diplomacy');
    await P.tap('[data-act=hint-ok]');
    await P.tap('[data-fold="diplomacy:far"] summary');
    await lint(P, 'Дипломатия', '#sheet');
    check('D6: чужих войн столько, сколько в ответе', await P.ev(() => document.querySelectorAll('.cother').length) === fix.query.diplomacy.otherWars.length);
    check('точка гаснет, когда вкладку открыли', !(await P.has('.court-tab[data-tab=diplomacy] .mbadge--dot')));
    const near = fix.query.diplomacy.rulers.find((r) => r.group === 'neighbour' && !r.alliance);
    await P.tap(`.crow[data-id="${near.id}"]`);
    check('D3: «Предложить союз» видна, отказ — с причиной', await P.ev(() => { const b = __q('[data-screen=S9R] [data-act=ally]'); return !!b && (!b.disabled || /[а-яё]/i.test(b.querySelector('.mk-btn__reason').textContent)); }));
    await P.shot('menu-ruler');
    await lint(P, 'Держава и договоры', '.ctreaty');
    await P.ev(() => MK.rp.closeTop()); await P.page.waitForTimeout(500);
    check('закрыли лист государя — снова «Дипломатия»', await P.has('#sheet:not([hidden]) .court-tab.is-on[data-tab=diplomacy]'));
    await P.tap(`.crow[data-id="${near.id}"]`);
    await P.tap('.cgrid [data-act=howattack]');
    check('D5: «Как напасть?» открывает его графство', await P.ev((c) => MK.sheet && MK.sheet.kind === 'county' && MK.sheet.tab === 'war' && MK.sheet.target === c, near.casusBelli.county));
    await P.clear();
    // союз с тем, кто согласен: окно → «Да» → приказ идёт живому хосту
    const yes = fix.query.diplomacy.rulers.find((r) => r.allianceCheck.ok);
    await P.ev((id) => MK.rp.openCharacter(id), yes.id); await P.page.waitForTimeout(700);
    await P.tap('[data-screen=S9R] [data-act=ally]');
    check('D4: окно союза: цена, что изменится, когда', /Без платы|без платы/.test(await P.text('[data-screen=court-ask]')) && /Когда/i.test(await P.text('[data-screen=court-ask]')));
    await P.shot('menu-diplomacy-ask');
    await lint(P, 'Окно союза', '[data-screen=court-ask]');
    await P.ev(() => { const h = MK.host.submit.bind(MK.host); MK.__sent = []; MK.host.submit = (c) => { MK.__sent.push(c); return h(c); }; });
    await P.tap('[data-screen=court-ask] .mk-btn--primary');
    const sent = await P.ev(() => MK.__sent);
    check('D4: ушёл приказ propose_alliance', sent.length === 1 && sent[0].kind === 'propose_alliance' && sent[0].partner === yes.id, JSON.stringify(sent));
    check('D4: итог приказа виден тостом поверх листа', await P.ev(() => { const t = document.querySelector('#toasts .toast'); if (!t || !/Союз заключён/.test(t.innerText)) return false; const b = t.getBoundingClientRect(), x = document.elementFromPoint(b.left + 20, b.top + 10); return !!x && !!x.closest('.toast'); }), await P.text('#toasts'));
    await P.shot('menu-diplomacy-done');
    await P.clear();

    // Замыслы
    await P.ev(() => MK.ACT['rp-schemes']()); await P.page.waitForTimeout(700);
    check('I1: действие «Замыслы» открывает вкладку', await P.has('#sheet:not([hidden]) .court-tab.is-on[data-tab=schemes]'));
    await P.shot('menu-schemes');
    await P.tap('[data-act=hint-ok]');
    await lint(P, 'Замыслы', '#sheet');
    check('I7: «над вами» нарисовано', /Над вами/.test(await P.text('#sheet-body')) && /Услуга над вами/.test(await P.text('#sheet-body')));
    check('I6: «Решить сейчас» первым разделом', await P.ev(() => { const s = [...document.querySelectorAll('#sheet-body .rp-sec')]; return s[0] && s[0].id === 'court-due' && /Решить сейчас \(2\)/i.test(s[0].innerText); }));
    await P.tap('.rp-hookrow .mk-btn:not([disabled])');
    await lint(P, 'Окно рычага', '[data-screen=court-hook]');
    await P.shot('menu-schemes-hook');
    const want = fix.query['rp.intrigue'].hooks.find((x) => !x.cooldownRu).purposes, drawn = await P.ev(() => [...__q('[data-screen=court-hook]').querySelectorAll('.cpurposes .mk-btn')].map((b) => [!b.disabled, (b.querySelector('.mk-btn__reason') || {}).textContent || '']));
    check('рычаг: что можно и почему нельзя — ответ хоста', drawn.length === want.length && want.every((p, i) => drawn[i][0] === p.ok && drawn[i][1].toLowerCase() === (p.reasonRu || '').toLowerCase()), JSON.stringify(drawn));
    await P.ev(() => MK.rp.closeAll()); await P.page.waitForTimeout(400);
    await P.tap('[data-act=scheme-pick]');
    check('занятый вид погашен с причиной', /место недоброго замысла занято/.test(await P.text('[data-kind=find_secret][disabled]')));
    await lint(P, 'Мастер: вид', '[data-screen=S30-pick]');
    await P.shot('menu-schemes-wizard');
    await P.tap('[data-kind=befriend]');
    const rows = await P.ev(() => [...document.querySelectorAll('.rp-pick__row')].map((x) => x.innerText));
    check('I2: цели с шансом', rows.length > 0 && rows.every((t) => /\d+ %/.test(t)), rows.length + ' чел.');
    await lint(P, 'Мастер: цель', '[data-screen=S30-pick]');
    await P.shot('menu-schemes-target');
    await P.tap('.rp-pick__row:not([disabled])');
    const chance = await P.text('.rp-pick__three b');
    await lint(P, 'Мастер: подтверждение', '[data-screen=S30-pick]');
    await P.shot('menu-schemes-confirm');
    await P.tap('.rp-pick [data-go]');
    const mine = await P.ev(() => MK.host.query('rp.schemes', {}));
    check('I2, I4: замысел начат, шанс тот же, что в окне', mine.mine.length === 1 && mine.mine[0].chancePct + ' %' === chance.trim(), chance + ' / ' + (mine.mine[0] || {}).chancePct);
    await P.clear();
    // тост на полпути
    await P.ev(() => { MK.applyState({ ...MK.st, events: [], rpEvents: [], rpToasts: [{ textRu: 'Замысел на половине пути: ускорить, выждать или затаиться?', kind: 'scheme', person: '4294967447' }] }); });
    await P.page.waitForTimeout(300);
    await P.ev(() => __q('.toast[data-act=court-due]').click()); await P.page.waitForTimeout(800);
    check('I6: тост на полпути ведёт к «Решить сейчас»', await P.ev(() => { const d = __q('#court-due'); if (!d) return false; const b = d.getBoundingClientRect(), s = document.querySelector('#sheet-body').getBoundingClientRect(); return b.top < s.bottom - 60 && b.top > s.top - 60; }));
    await P.tap('#court-due .rp-scheme__choices .mk-btn--gilded');
    await P.tap('#court-due .rp-secret__c');
    check('I6: после решений дел нет', !(await P.has('#court-due')) && !(await P.has('.court-tab[data-tab=schemes] .mbadge')));
    // память вкладки и Витан
    await P.clear();
    await P.tap('[data-act=belt][data-sheet=court]');
    check('«Двор» помнит последнюю вкладку', await P.has('.court-tab.is-on[data-tab=schemes]'));
    check('G5: подсказка не возвращается', !(await P.has('.mhint')));
    await P.tap('[data-act=court-witan][data-seat=Spymaster]');
    check('IA4: в Витане место «Соглядатай»', /Соглядатай/.test(await P.text('#court-seat-Spymaster')) && !/Дозорный/.test(await P.text('#sheet-body')));
    check('Законы внизу Витана', /Закон наследования/i.test(await P.text('#court-laws')));
    await lint(P, 'Витан', '#sheet');
    await P.shot('menu-witan');
    await P.ctx.close();

    // ── 2. Образцы: пусто, место Соглядатая пусто, идёт война; недобрый замысел свободен ──
    P = await boot(browser, url, '?nosw&menufix=1', (f) => {
      const d = f.query.diplomacy, q = f.query['rp.intrigue'];
      d.envoy = null; d.summary = { wars: 1, allies: 0, truces: 0 }; d.otherWars = []; d.ourWars = [{ id: 7, nameRu: 'Война с Йорком', enemyRu: 'Ивар', scorePct: -12 }];
      d.rulers.forEach((r) => { if (r.group === 'ally') { r.group = 'neighbour'; r.alliance = null; r.allianceCheck = { ok: true, reasonRu: null }; } if (r.group === 'foe') { r.atWarWithUs = true; r.warId = 7; r.truceUntil = null; } });
      q.spymaster = null; q.due = []; q.mine = []; q.against = []; q.court = []; q.secrets = []; q.hooks = []; q.hooksOverMe = []; q.slots.hostile.used = 0; q.badge = { count: 0, dot: false, fresh: [99] };
      q.kinds.forEach((k) => { k.ok = true; k.reasonRu = null; });
    });
    const wait = await P.ev(() => MK.st.pending || 0), own = fix.query.diplomacy.badge.count;
    await P.page.waitForFunction((n) => (Number(document.querySelector('#badge-court').textContent) || 0) === n, wait + own + 1, { timeout: 6000 }).catch(() => {});
    const fresh0 = await P.ev(() => Number(document.querySelector('#badge-court').textContent) || 0);
    await P.ev(() => MK.ACT.open({ sheet: 'court', tab: 'schemes' })); await P.page.waitForTimeout(700);
    const fresh1 = await P.ev(() => Number(document.querySelector('#badge-court').textContent) || 0);
    check('раскрытый замысел считается, пока его не увидели', fresh0 === wait + own + 1 && fresh1 === fresh0 - 1, fresh0 + ' → ' + fresh1);
    await P.ev(() => MK.ACT.open({ sheet: 'court', tab: 'diplomacy' })); await P.page.waitForTimeout(700);
    const dip = await P.text('#sheet-body');
    check('пусто: союзников нет, наша война сверху', /Союзников нет/.test(dip) && /Наши войны/i.test(dip) && !/Чужие войны/i.test(dip));
    await P.shot('menu-diplomacy-war');
    await lint(P, 'Дипломатия (война)', '#sheet');
    await P.tap('.crow--foe');
    check('с врагом — «Лист войны», а не «Как напасть?»', await P.has('.ctreaty [data-act=court-war]') && !(await P.has('.ctreaty [data-act=howattack]')));
    await lint(P, 'Держава и договоры (враг)', '.ctreaty');
    await P.ev(() => MK.rp.closeAll()); await P.page.waitForTimeout(400);
    await P.tap('.court-tab[data-tab=schemes]');
    const sch = await P.text('#sheet-body');
    check('I7: пустое место — «Некому слушать»', /Некому слушать/.test(sch) && /Замыслов нет/.test(sch) && /Рычагов нет/.test(sch) && !/При дворе и у вассалов/i.test(sch));
    await P.shot('menu-schemes-empty');
    await lint(P, 'Замыслы (пусто)', '#sheet');
    await P.tap('[data-act=scheme-pick]');
    await P.tap('[data-kind=undermine]');
    await P.tap('.rp-pick__row:not([disabled])');
    check('I3: «в чьих глазах» спрашивают', /В чьих глазах/i.test(await P.text('.rp-pick')));
    await P.shot('menu-schemes-third');
    await lint(P, 'Мастер: третий', '[data-screen=S30-pick]');
    await P.ev(() => { MK.__sent = []; MK.host.submit = async (c) => { MK.__sent.push(c); return { status: 'rejected', reason: 'Проверка: приказ не исполняем' }; }; const f = MK.host.forecast.bind(MK.host); MK.host.forecast = async (k, a) => { const r = await f(k, a); return r && !r.error ? r : { action: a.action, verdict: 'scheme', verdictRu: 'Замысел', chancePct: 40, riskPct: 20, months: 8, reasons: [], marks: [] }; }; });
    await P.tap('.rp-pick__list .crow');
    await P.tap('.rp-pick [data-go]');
    const und = await P.ev(() => MK.__sent[0]);
    check('I3: приказ уходит с третьим', und && und.kind === 'start_scheme' && /undermine/.test(und.scheme) && und.third && und.third !== und.target, JSON.stringify(und));
    check('отказ хоста виден у кнопки', /Проверка: приказ не исполняем/.test(await P.text('.rp-pick__no')));
    await P.tap('.rp-pick .rp-head__close[aria-label="Назад"]');
    check('«Назад» возвращает на шаг', /В чьих глазах/i.test(await P.text('.rp-pick')));
    await P.ev(() => MK.rp.closeAll()); await P.page.waitForTimeout(400);
    await P.tap('[data-act=scheme-pick]');
    await P.tap('[data-kind=sway]');
    await P.tap('.rp-pick__row:not([disabled])');
    check('I5: у «Склонить» нет «≈ 0 мес.»', /без срока/.test(await P.text('.rp-pick')) && !/≈ 0/.test(await P.text('.rp-pick')));
    await P.ctx.close();

    // ── 3. Живой хост ──
    P = await boot(browser, url, '?nosw');
    for (const [tab, view] of [['diplomacy', 'diplomacy'], ['schemes', 'rp.intrigue']]) {
      const known = await P.ev((v) => MK.host.query(v, {}).then((r) => !r.error, () => false), view);
      await P.ev((t) => MK.ACT.open({ sheet: 'court', tab: t }), tab); await P.page.waitForTimeout(700);
      const lines = await P.ev(() => document.querySelectorAll('#sheet-body .mnote[role=status]').length);
      check(`живой хост, ${tab}: ${known ? 'данные' : 'одна честная строка'}`, lines === (known ? 0 : 1), known ? '' : 'вид ' + view + ' сборке ещё не известен');
      if (!known) R.notes.push(view + ': хост этот вид ещё не знает');
      await P.shot('live-' + tab);
      await lint(P, 'Живой хост, ' + tab, '#sheet');
    }
    await P.ctx.close();
  } catch (e) { R.errors.push('check: ' + (e.stack || e.message)); log('СБОЙ', e.message); }
  check('G6: ноль ошибок консоли', !R.errors.length, R.errors.length);
  await browser.close(); srv.close();
  const bad = Object.entries(R.checks).filter(([, v]) => !v).map(([k]) => k);
  if (arg('report')) fs.writeFileSync(arg('report'), JSON.stringify(R, null, 1));
  log(`итог: ${Object.keys(R.checks).length - bad.length} из ${Object.keys(R.checks).length}` + (bad.length ? '; не прошли: ' + bad.join('; ') : ''));
  process.exit(bad.length ? 1 : 0);
})();
