// Играбельный прототип (17): главный поток — карта, касания, листы и окна; симуляция живёт в Web Worker.
// Всё здесь — только отображение: мир меняют лишь приказы через Submit (исполняются на следующий день; если время стоит,
// этот день проживается сразу — см. applyNow, иначе игрок не видит, что приказ отдан).
import { Host } from './host.js';
import { MapView } from './mapview.js';
import * as mk from '../../design-system/components/mk.js';
import { portrait, medallion, plateFor, BADGE_ICON, remember } from './art.js';
import { SHEETS, SHEET_ALIAS, WINDOWS, AUTO_KINDS, firstWorkDay, finishRu } from './screens.js';
import { initFeedback } from './feedback.js';
import { initMusic } from './music.js';
import { initWar, warState, afterState, onMapTap, dragHooks, WAR_ACT, selectArmy, clearSel, W as WAR } from './war/index.js';
import { startHints } from './war/onboard.js';
import { maybeTutorial, startTour } from './tutorial.js';
import { MENU_ACT, menuBadges, resetBadges } from './menus/common.js';
import { REALM_ACT, landBlock, countyToGive, newcomer } from './menus/realm.js';
import { FIELD_ACT } from './menus/field.js';
import { SAVES_ACT, anySaves, migrateSaves, openSaves, closeSaves } from './saves.js';
import { COURT_ACT, courtHooks, openCourt } from './menus/court.js';
import { CHAPTER_ACT, chaptersState, chapterEvent, resetChapters, initChapters } from './chapters.js';
import { PROLOGUE_ACT, openPrologue, wantPrologue } from './prologue.js';
import { SFX_ACT, sfx, initSfx } from './sfx.js';
import { calmToast, calmTick, calmReset, calmPassed } from './calm.js';
import { MUSTER_ACT, musterTick, musterReset, showNote, eventPart, reportPart, afterChoice, forgetJoin, askDeclare, offerOf, canCall } from './war/muster.js';

const PACK = 'bi-867';
// сек на день (17 §3.2). play/fix (AC-P-21, плейтест 1): скорость 3 — 0,6 с на день (≈ 3,7 мин на год), чтобы 30 минут
// давали 4–5 лет по 17 §10; скорость 5 — по-прежнему 20 дней в секунду.
export const SPEEDS = [0, 2.0, 1.0, 0.6, 0.25, 0.05];
// Стройка «стоит» только по настоящей причине (нет денег, набег, осада, долги); Waiting — штатное ожидание 1-го числа.
export const isStalled = (stall) => { const s = String(stall || '').toLowerCase(); return !!s && s !== 'none' && s !== 'waiting'; };
const MAX_BATCH = 30;
const SAVE_KEY = 'mk.play.save.v2';
// ручные сохранения — три слота «Сохранения» (js/saves.js); прежнее одно «Сохранить сейчас» переезжает в слот 1
const SET_KEY = 'mk.play.settings.v3';
const SET_KEY_OLD = 'mk.play.settings.v2';
export const UI_KEY = 'mk.play.ui.v1';
const SEASON = { winter: 'зима', spring: 'весна', summer: 'лето', autumn: 'осень' };
const ALERT_ICON = { red: 'warning', orange: 'war', yellow: 'hourglass', purple: 'seal', green: 'check' };

export const $ = (s, r = document) => r.querySelector(s);
export const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
export const num = (n) => (n == null || n === '' ? '—' : Math.round(Number(n)).toLocaleString('ru-RU').replace('-', '−'));
export const dec = (n, d = 1) => (n == null || n === '' ? '—' : Number(n).toLocaleString('ru-RU', { maximumFractionDigits: d }).replace('-', '−'));
export const signed = (n) => (n == null || !Number.isFinite(Number(n)) ? '—' : (n > 0 ? '+' : n < 0 ? '−' : '±') + Math.abs(Number(n)).toLocaleString('ru-RU', { maximumFractionDigits: 1 }));

export const S = {
  host: null, static: null, st: null, map: null,
  running: false, speed: 3, pending: false, acc: 0, fork: null,
  sheet: null, sheetAt: 0, windows: [], winOpen: false, order: null,
  years: [], lastSave: 0, opts: null, errors: [], lastFrame: 0,
  advice: [], adviceAt: 0, adviceTop: null, ruler: null, rulerId: null, rulerYear: 0,
  packed: {}, names: {}, ui: {}, turbo: false, autoplay: false,
  stats: { advances: 0, days: 0, ms: 0, maxMs: 0 },
  rp: null, rpOpen: false,
};
window.MK = S;

// ── Запуск ─────────────────────────────────────────────────────────────────
// play/fix (AC-P-26): Service Worker кеширует рантайм, данные и карту по номеру сборки
async function registerCache() {
  if (window.top !== window || !('serviceWorker' in navigator) || new URLSearchParams(location.search).has('nosw')) return;
  try {
    const r = await fetch('data/version.json', { cache: 'no-store' });
    const v = r.ok ? (await r.json()).v : 'dev';
    await navigator.serviceWorker.register('sw.js?v=' + encodeURIComponent(v));
  } catch (e) { /* без кеша игра идёт как прежде */ }
}

async function main() {
  initFeedback().catch(() => {});
  registerCache();
  bindUi();
  try { S.ui = JSON.parse(localStorage.getItem(UI_KEY) || '{}'); } catch (e) { S.ui = {}; }
  $('#frontis').append(mk.plate('frontispiece-867', { format: 'frontis', alt: 'Фронтиспис: Уэссекс, 867 год', settle: true }));
  mk.illuminate($('#start'));
  S.host = new Host();
  // Ответ летописи дольше 300 мс — показываем «Летописец пишет…»; убираем сразу, как пришёл
  { let t = null; const el = $('#busy');
    S.host.onBusy = (n) => { if (!el) return; if (n > 0) { if (!t && el.hidden) t = setTimeout(() => { t = null; if (S.host.busy > 0) el.hidden = false; }, 300); } else { clearTimeout(t); t = null; el.hidden = true; } }; }
  initMusic({ S, ACT, refreshSheet }); // музыка (10): звук после касания, без Web Audio игра идёт как прежде
  initSfx(); initChapters(); // звуки кнопок (js/sfx.js); указатель дела и «Совет» рядом с ним (js/chapters.js)
  const status = $('#start-status');
  try {
    const boot = await S.host.boot();
    status.textContent = 'Летопись готова.';
    S.bootMs = boot.bootMs;
    $('#btn-start').disabled = false;
    migrateSaves();
    $('#btn-continue').hidden = !localStorage.getItem(SAVE_KEY);
    $('#btn-load').hidden = !anySaves();
    if (!localStorage.getItem(SAVE_KEY) && !anySaves()) newcomer();
  } catch (e) {
    status.textContent = 'Не удалось загрузить: ' + e.message;
    throw e;
  }
}

async function startNew() {
  const mode = $('input[name=mode]:checked').value;
  const difficulty = $('input[name=diff]:checked').value;
  // Сид прототипа — 867 (17 §10); плейтест на сидах 868 и 869 (AC-P-32) задаёт его адресом: index.html?seed=868.
  const seedArg = Number(new URLSearchParams(location.search).get('seed'));
  S.opts = { pack: PACK, seed: Number.isInteger(seedArg) && seedArg > 0 ? seedArg : 867, mode, difficulty };
  $('#start-status').textContent = 'Открываем 867 год…';
  // пролог встаёт сразу по касанию (заставка), пока хост открывает 867 год; сцены — когда партия готова (js/prologue.js)
  const pro = wantPrologue() ? openPrologue() : null;
  try {
    const r = await S.host.init(S.opts);
    await setup(r, true, pro);
  } catch (e) { if (pro) pro.abort(); throw e; }
}

async function continueSaved(fromSlot) {
  const save = fromSlot || localStorage.getItem(SAVE_KEY);
  if (!save) return;
  $('#start-status').textContent = 'Переписываем летопись по журналу приказов…';
  const meta = JSON.parse(save);
  // пока летопись переписывается, партия на экране заперта: приказ или ▶ ушли бы уже в загруженную игру
  setLoading(true);
  let r;
  try {
    if (S.st) { setRunning(false); for (let i = 0; i < 150 && (S.pending || S.submitting); i++) await sleep(20); }
    r = await S.host.load(PACK, save);
  } catch (e) { setLoading(false); throw e; }
  S.opts = { pack: meta.pack, seed: meta.seed, mode: meta.mode, difficulty: meta.difficulty };
  // сохранение прежних правил боя (CONTRACT.md §10.6): хеш не может совпасть — одна строка вместо красной вести, без окна
  try { await setup(r, false); } finally { setLoading(false); }
  if (r.oldRules) toast(String(r.warning || 'Летопись пересчитана по новым правилам боя'), 'info', null, { ms: 9000, keep: true });
  else toast(r.hashMatches ? 'Летопись восстановлена: ' + r.state.dateText : 'Внимание: хеш сохранения не совпал', r.hashMatches ? 'good' : 'bad');
  S.loadHashOk = !!r.hashMatches;
  S.loadOldRules = !!r.oldRules;
}

function setLoading(on) {
  S.loading = on;
  let el = $('#loading');
  if (on && !el && !$('#game').hidden) {
    el = document.createElement('div'); el.id = 'loading'; el.className = 'loading'; el.setAttribute('role', 'status');
    el.innerHTML = '<p class="loading__t mk-vellum">Переписываем летопись…<small>это займёт несколько секунд</small></p>';
    document.body.append(el);
  } else if (!on && el) el.remove();
}

// Настройки прежней версии: там «пауза» у этих трёх видов была умолчанием, а не выбором игрока, — такие строки не переносим
// (24 §2.4: голод и замысел — весть, «враг у границы» — по обстановке). Паузу, которую игрок включил сам, помнил calmOwn.
function savedSettings() {
  const cur = localStorage.getItem(SET_KEY); if (cur) return cur;
  const old = localStorage.getItem(SET_KEY_OLD); if (!old) return null;
  let s; try { s = JSON.parse(old); } catch (e) { s = null; }
  if (!s || typeof s !== 'object') { localStorage.removeItem(SET_KEY_OLD); return null; }
  const own = (S.ui && S.ui.calmOwn) || {};
  for (const k of ['supply_red', 'enemy_near', 'plot_found']) if (s[k] === 'pause' && own[k] !== 'pause') delete s[k];
  const out = JSON.stringify(s);
  try { localStorage.setItem(SET_KEY, out); localStorage.removeItem(SET_KEY_OLD); if (S.ui.calmOwn) { delete S.ui.calmOwn; localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); } } catch (e) { /* приватный режим */ }
  return out;
}

async function setup(r, fresh, pro) {
  S.static = r.static;
  resetChapters(); // указатель и данные дел прежней партии в новую не переходят
  calmReset(); musterReset();
  S.packed = {};
  S.names = {};
  for (const c of r.static.counties || []) { S.names[c.id] = c.name.replace(/\s*\(.*\)\s*$/, ''); if (c.packed) S.packed[c.packed] = c.id; }
  S.years = [];
  // окна, приказ на карте и «ждёт хода» прежней партии в новую не переходят
  S.windows = []; S.winCur = null; S.winStack = false; S.winClosedAt = 0; S.answered = new Set();
  S.winOpen = false; { const w = $('#window'); w.hidden = true; w.innerHTML = ''; $('#scrim').hidden = true; }
  if (S.order) exitOrder();
  if (S.sheet) closeSheet();
  S.wasRunning = false; S.resumeAfter = false; S.fork = null; S.callPlay = false; S.timeHint = '';
  S.ruler = null; S.rulerId = null;
  resetBadges(); // «уже видел» прежней партии новой не касается
  closeSaves({ resume: false });
  $('#start').hidden = true;
  $('#game').hidden = false;
  if (!S.map) S.map = await MapView.create($('#map'), { onTap, onDrag: dragHooks });
  await initWar(); // Ратная лента, карточка войска; стенд ?warfix=1 — фикстуры (19 §12)
  const saved = savedSettings();
  if (saved) { try { await S.host.configure(JSON.parse(saved)); } catch (e) { /* старые настройки — пропускаем */ } }
  applyState(r.state);
  // Какие бои игрок ведёт сам — правило партии в журнале приказов (st.cardBattles, лист «Войско»). Старая копия в
  // localStorage больше не отсылается при загрузке: она меняла бы правила чужого сохранения
  if (S.ui && S.ui.cardBattles && !WAR.fx) { delete S.ui.cardBattles; try { localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); } catch (e) { /* */ } }
  const mine = r.state.map.counties.filter((c) => c.domain).map((c) => c.id);
  // П1: на старте видно и своё, и Великое войско (если о нём знают не только по слухам) — оба ниже HUD и ленты
  const host = S.st && S.st.war ? S.st.war.armies.find((a) => a.host && a.vis !== 'rumor' && a.rel === 'threat') : null;
  S.map.fit([...(mine.length ? mine : r.state.map.counties.filter((c) => c.mine).map((c) => c.id)), ...(host && host.loc ? [host.loc] : [])]);
  if (WAR.fx) { const sc = WAR.fx.scenes[WAR.scene]; if (sc && sc.focus) setTimeout(() => S.map.focusId(sc.focus, { ppk: 3.2, ms: 0 }), 50); }
  setRunning(false);
  await bootRp();
  if (fresh) {
    // новая партия: пролог и титульный лист первой главы, затем показ экрана; без пролога (проверки, стенд, пакет без
    // сцен) — прежнее окно «Уэссекс, 867 год»
    const intro = () => { if (!WAR.fx) pushWindow({ kind: 'intro', mode: 'pause', date: r.state.dateText, title: 'Уэссекс, 867 год' }); };
    if (pro) pro.begin(() => { refreshRpHud(true); setTimeout(maybeTutorial, 500); }).then((shown) => { if (!shown) intro(); }, () => intro());
    else intro();
  } else await resumePending();
  startHints();
  await refreshAdvice(true);
  autosave(true);
}

// После «Продолжить»: открытые Вести, несыгранные битвы и свитки снова на столе (их «увиденность» хранит хост).
async function resumePending() {
  const [ev, bt, of] = await Promise.all([S.host.query('events', {}), S.host.query('battles', {}), S.host.query('offers', {})]);
  S.answered = S.answered || new Set();
  const queued = new Set(S.windows.filter((w) => w.kind === 'event').map((w) => w.instance));
  for (const e of ev || []) if (!S.answered.has(e.instance) && !queued.has(e.instance) && !(S.winOpen && S.winCur && S.winCur.instance === e.instance)) pushWindow({ kind: 'event', mode: 'pause', instance: e.instance, title: e.titleRu });
  // бой, которому Наказ уже отдан, ждёт только хода дней: звать к столу незачем
  for (const b of (bt || []).filter((x) => !(x.world && x.world.orderGiven))) pushWindow({ kind: 'battle_start', mode: 'pause', battle: b.id, title: 'Битва — ' + (b.placeRu || b.titleRu || '') });
  for (const o of of || []) pushWindow({ kind: 'offer', mode: 'pause', war: o.war, from: o.from, title: 'Свиток: ' + o.fromName, text: o.fromName + ' предлагает мир. Ответ до ' + o.expires + '.' });
}

// ── Ролевой слой (18 §15, js/rp): лист персонажа, Весть-разговор, Зарок, паутина, замыслы, Летопись рода ──
// В игре данные всегда живые (виды rp.* симуляции); фикстуры — только для стенда rp.html и проверки check-rp.js.
// Если сборка симуляции ролевого модуля не знает (rp.character отвечает ошибкой), остаются прежние листы.
async function bootRp() {
  if (S.rp) { S.rp.closeAll(); menuBadges(S.st, true); await refreshRpHud(true); return; }
  try {
    const { createRp } = await import('./rp/index.js');
    // Зарок, поступки и замыслы — тоже приказы: при стоящих часах их день проживается сразу (см. applyNow),
    // иначе лист правителя после «Поклясться» пишет «Цель жизни не названа». Решение Вести — своим чередом.
    const host = {
      query: (v, a) => S.host.query(v, a), forecast: (k, a) => S.host.forecast(k, a),
      async submit(cmd) { const r = await S.host.submit(cmd); if (r && r.status === 'queued') { S.orders = (S.orders || 0) + 1; if (!NO_STEP.has(cmd.kind)) await applyNow(); else if (cmd.kind === 'choose_event_option') { (S.answered = S.answered || new Set()).add(Number(cmd.instance)); await afterChoice(cmd.instance); await refreshPending(); } if (!S.running) autosave(false); } else if (cmd.kind === 'choose_event_option') forgetJoin(); return r; },
    };
    const rp = await createRp({ host, mode: 'live', plateFor, toastSink: (t, tone) => toast(t, tone) });
    if (!rp.available) return;
    S.rp = rp;
    rp.landBlock = landBlock; // «Земля и подати» на листе своего вассала (20 §4.1)
    rp.court = courtHooks();
    document.body.classList.add('has-rp');
    document.addEventListener('rp:open-sheet', (e) => { S.rp.closeAll(); openSheet(e.detail.sheet, e.detail.target || ''); });
    document.addEventListener('rp:layers', (e) => {
      const open = e.detail.open > 0;
      if (open && !S.rpOpen && S.running) S.rpWasRunning = true;
      S.rpOpen = open;
      syncOverlay();
      if (open) setRunning(false);
      else { refreshRpHud(); if (S.sheet) refreshSheet(); }
    });
    menuBadges(S.st, true);
    await refreshRpHud(true);
  } catch (e) {
    console.warn('rp layer off:', e && e.message);
    S.rp = null; // ролевой слой — надстройка: без него игра идёт с прежними листами
  }
}

async function refreshRpHud(force) {
  if (!S.rp) return;
  const now = performance.now();
  if (!force && now - (S.rpHudAt || 0) < 1500) return;
  S.rpHudAt = now;
  const me = $('#hud-me'), circle = $('#hud-circle');
  try {
    if (me) { me.hidden = false; await S.rp.hudPortrait(me); }
    if (circle) await S.rp.courtStrip(circle);
  } catch (e) { /* украшение HUD — не мешаем игре */ }
}

/** Лист персонажа: ролевой (S9R), если человек есть в ролевом модуле, иначе прежний S9. */
export async function openCharacterSheet(id) {
  if (!S.rp) return false;
  const c = await S.rp.api.query('rp.character', id ? { id } : {});
  if (!c || c.error) return false;
  if (S.sheet) closeSheet();
  await S.rp.openCharacter(id || '');
  return true;
}

export function countyName(id) { return S.names[id] || id || ''; }
export function countyKey(packedOrKey) { return S.packed[packedOrKey] || packedOrKey; }

// ── Цикл кадра: дни не пропускаются, при нехватке времени игра замедляется (17 §9.3) ──
function frame(now) {
  const dt = S.lastFrame ? Math.min(0.25, (now - S.lastFrame) / 1000) : 0;
  S.lastFrame = now;
  if (S.st && !S.winOpen && !S.rpOpen && !S.loading) {
    if (S.fork) {
      if (!S.pending) stepDays(MAX_BATCH);
    } else if (S.running) {
      if (S.turbo && S.speed === 5) {
        if (!S.pending) stepDays(S.turboBatch || 60);
      } else {
        const spd = SPEEDS[S.speed];
        S.acc += dt;
        if (!S.pending) {
          let due = Math.floor(S.acc / spd);
          if (due > 0) { due = Math.min(due, MAX_BATCH); S.acc -= due * spd; stepDays(due); }
        } else S.acc = Math.min(S.acc, spd * 2); // не копим долг — лучше медленнее, чем рывком
      }
    }
  }
  requestAnimationFrame(frame);
}

async function stepDays(days) {
  S.pending = true;
  let st = null;
  try {
    st = await S.host.advance(days);
    S.stats.advances++; S.stats.days += st.days; S.stats.ms += st.ms || 0; S.stats.maxMs = Math.max(S.stats.maxMs, st.ms || 0);
    applyState(st);
    if (S.fork) {
      S.fork.days += st.days;
      if (st.paused || st.gameOver || S.fork.days >= S.fork.limit) {
        const reached = st.paused;
        S.fork = null;
        setRunning(false);
        if (!reached) toast('Развилки не случилось за два года — пауза', 'info');
      }
    }
  } catch (e) {
    fatal(e);
  } finally {
    S.pending = false;
  }
  return st;
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// Приказ симуляция исполняет на следующий день (Simulation.Submit). Пока время стоит, игрок иначе видит «ничего не
// случилось»: деньги на месте, слот пуст, кнопка снова зовёт строить. Поэтому при стоящих часах этот один день
// проживается сразу (тот же Advance, что и у часов: детерминизм и журнал приказов не меняются).
// Возвращает состояние после дня или null, если часы и так идут (тогда приказ исполнится на ближайшем тике).
async function applyNow() {
  for (let i = 0; i < 150 && S.pending; i++) await sleep(20);
  if (S.running || S.fork || !S.st || S.st.gameOver) return null;
  return stepDays(1);
}
// Ответ на Весть исполняется завтра, но «ждут решения», знак Двора и совет «Вас ждёт ответ» должны сойти сразу:
// хост уже не считает отвеченную Весть (Views.PendingDecisions), берём свежий снимок без хода дня.
async function refreshPending() {
  if (S.running || S.pending || !S.host || !S.st || S.st.gameOver) return;
  try { const st = await S.host.query('state', {}); if (st && !st.error && !S.running && !S.pending) applyState(st); } catch (e) { return; }
  S.adviceAt = 0;
  refreshAdvice(true);
}
// Событие боя, за чьим столом игрок сидит сейчас (js/war/line/table.js, водитель live.js)
const atTable = (e) => (e.kind === 'battle_round' || e.kind === 'battle_report' || e.kind === 'battle_off') && S.winOpen && !!S.winCur && S.winCur.kind === 'battle_start' && String(S.winCur.battle) === String(e.battle);
const refusalOf = (st) => ((st && st.events) || []).find((e) => e.kind === 'command');

function applyState(st) {
  S.st = st;
  warState(st); // вид войны по контракту 19 §10.1: st.war
  if (S.map) S.map.setState(st);
  renderHud();
  renderAlerts();
  chaptersState(st); // указатель дела — до разметки пояса: от его высоты зависит низ карты
  afterState(st);
  let tableWon = false; // бой за столом выигран: торжество зазвучит, когда стол покажет итог
  let held = false; // встало ли окно: если все «паузы» хода ушли вестью сверху, часы не останавливаются
  for (const e of st.events || []) {
    // бой за открытым столом: новый Круг и итог показывает сам стол, и не раньше, чем лягут кости
    if (atTable(e)) { if (e.kind === 'battle_report' && e.won) tableWon = true; held = true; continue; }
    if (e.kind === 'battle_report' || e.kind === 'battle_off') S.windows = S.windows.filter((w) => !(w.kind === 'battle_start' && String(w.battle) === String(e.battle))); // звать к решённому или распавшемуся бою поздно
    // открылся несыгранный Круг, а стол закрыт — стол на этом Круге (19 §10.7)
    // (Круг Стычки, которую ведёт воевода, ведущий шлёт вестью — mode 'toast': часы идут, «К бою» — на самой вести)
    if (e.kind === 'battle_round' && e.mode === 'pause') { if (S.windows.some((w) => w.kind === 'battle_start' && w.battle === e.battle)) held = true; else held = pushWindow({ ...e, kind: 'battle_start', mode: 'pause' }) || held; continue; }
    if (chapterEvent(e)) continue; // «дело сделано» — весть с «Забрать»; смена главы — одно торжественное окно
    if (e.kind === 'year') { S.years.unshift(e); if (S.years.length > 30) S.years.pop(); }
    if (e.kind === 'death' && e.handover) { S.rulerId = null; }
    if (e.kind === 'war_declared') sfx('horn');
    if (e.mode === 'pause') held = pushWindow(e) || held;
    else if (e.mode === 'toast') toast(e.title + (e.text ? ': ' + e.text : ''), e.kind === 'command' || e.razed ? 'bad' : e.kind === 'built' ? 'good' : 'info', e);
  }
  // Ролевые тосты: «X запомнит это», вехи Зарока, Поводы. Вести двора приходят обычным окном «event» (АП1) и
  // открываются как окно разговора S13R, поэтому rpEvents здесь не дублируются.
  if (S.rp) {
    for (const t of st.rpToasts || []) {
      // замысел на полпути ждёт решения: тост ведёт к «Решить сейчас», а не на лист цели (20 §1.5); раскрытый замысел — в «Замыслы»
      const scheme = t.kind === 'scheme', due = scheme && /половине пути/.test(t.textRu), found = scheme && /^Раскрыт замысел/.test(t.textRu), none = scheme && /^Ничего не нашли/.test(t.textRu);
      const tone = t.kind === 'refused' || found || /^(Замысел не удался|Сговор против вас)/.test(t.textRu) ? 'bad' : none || t.kind === 'memory' || t.kind === 'occasion' ? 'info' : 'good';
      toast(t.textRu, tone, due ? { due: true } : found ? { plots: true } : t.person ? { person: t.person } : null, due ? { keep: true } : none || found ? { ms: 7000 } : {}); // ждёт решения — итоги приказов её не вытесняют
    }
    if ((st.rpToasts || []).length || (st.events || []).length) refreshRpHud(false);
  }
  musterTick(st);
  calmTick();
  if (st.paused && (held || S.winOpen || S.windows.length || !(st.events || []).some((e) => e.mode === 'pause'))) setRunning(false);
  if ((st.events || []).some((e) => e.kind === 'year')) autosave(true);
  else if (S.running) autosave(false); // пока часы идут — не чаще раза в 30 с
  const now = performance.now();
  if (now - S.adviceAt > (S.running ? 1500 : 600)) refreshAdvice(false);
  if (S.sheet && now - S.sheetAt > 1200 && !S.sheet.noRefresh) refreshSheet();
  renderBadges();
  if (S.music) S.music.onState(tableWon ? { ...st, events: st.events.filter((e) => !atTable(e)) } : st); // музыка: настроение (мир, война, скорбь, торжество) и традиция
}

export function setRunning(on) {
  if (on && ((S.st && S.st.gameOver) || S.loading)) on = false;
  // под открытым окном часы не идут: «идут» с окном поверх оставили бы приказ окна (круг битвы) в очереди навсегда — время пойдёт, когда окно закроют
  if (on && S.winOpen) { S.resumeAfter = true; on = false; }
  if (on && !S.running && S.adviceTop === 'A-03' && S.host) S.host.query('advice_done', { id: 'A-03' }).catch(() => {});
  S.running = on;
  if (!on) { S.acc = 0; S.fork = null; autosave(false); }
  renderClock();
  refreshAdvice(false);
}

function setSpeed(n) { S.speed = Math.max(1, Math.min(5, n)); renderClock(); }

// ── HUD (подписанные числа, K-07), тревоги, часы ─────────────────────────────
async function renderHud() {
  const st = S.st; if (!st) return;
  const h = st.hud;
  $('#hud-date').textContent = st.dateText;
  $('#hud-season').textContent = (SEASON[st.season] || '') + (h.age != null ? ' · ' + h.age + ' ' + years(h.age) : '');
  $('#hud-name').textContent = h.name || '—';
  $('#hud-title').textContent = h.title ? 'правитель: ' + h.title : 'без удела';
  const gd = Math.abs(h.goldDelta) >= 10 ? Math.round(h.goldDelta) : h.goldDelta;
  $('#hud-gold').innerHTML = (Math.abs(h.gold) >= 100000 ? short(h.gold) : num(h.gold)) + ' <small class="' + (h.goldDelta < 0 ? 'bad' : 'good') + '">' + (Math.abs(gd) >= 1000 ? (gd < 0 ? '−' : '+') + short(Math.abs(gd)) : signed(gd)) + '<span class="hstat__per">/мес</span></small>';
  // в поле — те, кто подошёл (бьются только они); идущие по дорогам — отдельно: «Войско · ещё 1,6 тыс. в пути»
  $('#hud-army').textContent = short(h.armyRaised);
  // «Живой мир»: в узкой полосе видно первое слово подписи, остальное («созыв до …», «ещё … в пути») остаётся в подписи
  // для чтения с экрана и в разборе числа по долгому нажатию
  { const full = h.armyComing ? 'Войско · ещё ' + short(h.armyComing) + ' в пути' : (h.armyRaised ? 'В поле · созыв до ' : 'Войско не созвано · до ') + short(h.armyTotal);
    const cut = full.startsWith('Войско') ? 6 : full.indexOf(' · ');
    $('#hud-army-l').innerHTML = esc(full.slice(0, cut)) + '<span class="hstat__more">' + esc(full.slice(cut)) + '</span>'; }
  $('#hud-prestige').innerHTML = num(h.prestige) + ' <small class="muted">· ' + num(h.piety) + '</small>';
  $('#hud').classList.toggle('is-war', !!h.atWar);
  const year = Number((st.date || '').slice(0, 4)) || 0;
  if (S.rulerId !== st.player || year !== S.rulerYear) {
    S.rulerId = st.player; S.rulerYear = year;
    try {
      const ch = await S.host.query('character', {});
      S.ruler = ch;
      $('#hud-face').innerHTML = portrait(ch, 56);
      if (S.st && S.st.war) { warState(S.st); afterState(S.st); } // «Я» в ленте и булавка двора — с портретом правителя
    } catch (e) { /* портрет — украшение */ }
  }
}

function short(n) { n = Math.round(Number(n) || 0); return n >= 10000 ? Math.round(n / 1000) + ' тыс.' : n >= 1000 ? (n / 1000).toLocaleString('ru-RU', { maximumFractionDigits: 1 }) + ' тыс.' : String(n); }
function years(n) { const a = n % 10, b = n % 100; return a === 1 && b !== 11 ? 'год' : a >= 2 && a <= 4 && (b < 12 || b > 14) ? 'года' : 'лет'; }

function renderAlerts() {
  const st = S.st;
  const list = (st && st.alerts) || [];
  const threats = (st && st.threats) || [];
  const box = $('#alerts');
  let html = threats.map((t) => `<button class="alert alert--${t.stage === 'Rumor' ? 'yellow' : 'red'}" data-act="raid" data-army="${esc(t.army)}"><i class="mk-i mk-i--warning"></i><div><b>${esc(t.stageRu || 'Набег')}: ${esc(t.raiderName)}</b><span>${num(t.men)} воинов → ${esc(t.targetName)}${t.eta ? ' · ' + esc(t.eta.labelRu || '') : ''}</span></div></button>`).join('');
  html += list.map((a) => `<button class="alert alert--${esc(a.level)}" data-act="alert" data-sheet="${esc(a.sheet)}" data-target="${esc(a.target)}"><i class="mk-i mk-i--${ALERT_ICON[a.level] || 'info'}"></i><div><b>${esc(a.title)}</b><span>${esc(a.text)}</span></div></button>`).join('');
  if (st && st.pending) html = `<button class="alert alert--purple" data-act="pending"><i class="mk-i mk-i--seal"></i><div><b>Ждут решения: ${st.pending}</b><span>Вести, битвы, свитки</span></div></button>` + html;
  box.innerHTML = html;
  box.hidden = !html;
}

function renderBadges() {
  const st = S.st; if (!st) return;
  const b = (id, n) => { const el = $(id); el.hidden = !n; el.textContent = n || ''; };
  b('#badge-army', (st.threats || []).length + st.map.armies.filter((a) => a.rel === 'mine' && a.state === 'Mustering').length);
  menuBadges(st); // «Держава»: Стройки + Владения + Вассалы; «Двор»: Я + Дипломатия + Замыслы (20 §1.6)
}

function renderClock() {
  const play = $('#btn-play');
  play.innerHTML = S.running || S.fork ? '<i class="mk-i mk-i--pause"></i>' : '<i class="mk-i mk-i--play"></i>';
  play.setAttribute('aria-label', S.running ? 'Пауза' : 'Пуск');
  play.classList.toggle('is-active', S.running && !S.fork);
  // лист закрывает часы внизу: в шапке листа — та же кнопка пуска/паузы
  const sp = $('#sheet-play');
  if (sp) { sp.innerHTML = play.innerHTML; sp.setAttribute('aria-label', play.getAttribute('aria-label')); sp.classList.toggle('is-active', S.running && !S.fork); }
  // приказ отдан, а время стоит — кнопка пуска мягко пульсирует, пока её не нажмут
  play.classList.toggle('is-calling', !S.running && !S.fork && !!S.callPlay);
  if (S.running) S.callPlay = false;
  $('#btn-speed').innerHTML = '<span class="mk-clock__speed">' + '<i class="mk-i mk-i--play"></i>'.repeat(Math.min(3, Math.ceil(S.speed * 3 / 5))) + '</span><small style="font:600 10px/10px var(--font-ui)">×' + S.speed + '</small>';
  $('#btn-speed').setAttribute('aria-label', 'Скорость ' + S.speed);
  $('#btn-fork').classList.toggle('is-active', !!S.fork);
}

// ── «Совет» (MK.Sim.Views.Advice): «Сделать» открывает заполненный лист, «Почему?» — разбор ──
async function refreshAdvice(force) {
  if (!S.host || !S.st) return;
  S.adviceAt = performance.now();
  const seq = (S.adviceSeq = (S.adviceSeq || 0) + 1);
  let list;
  try { list = await S.host.query('advice', { paused: !S.running }); } catch (e) { return; }
  if (seq !== S.adviceSeq) return; // ответ на устаревший запрос (часы успели встать или пойти) — не мигаем советами
  S.advice = Array.isArray(list) ? list : [];
  const top = S.advice[0];
  const box = $('#advice');
  if (!top || S.order) { box.hidden = true; S.adviceTop = top ? top.id : null; return; }
  if (top.id !== S.adviceTop) {
    if (S.adviceTop && S.running && !force && performance.now() > (S.adviceQuiet || 0) && S.ui.ap14 === 'toast') toast('Совет: ' + top.textRu, 'info', { advice: top.id });
    S.adviceTop = top.id;
    $('#advice-whytext').hidden = true;
  }
  $('#advice-text').textContent = top.textRu;
  $('#advice-do').textContent = top.screen === 'S1' ? 'Пустить время ▶' : 'Сделать';
  $('#advice-whytext').textContent = (top.whyRu || []).join('\n') || 'Совет следует из положения дел: ' + (top.textRu || '');
  $('#advice-why').hidden = !(top.whyRu && top.whyRu.length);
  $('#advice-x').hidden = !!top.sticky;
  box.hidden = false;
}

const SEAT_BY_ID = ['Envoy', 'Marshal', 'Treasurer', 'Spymaster', 'Chaplain'];
const SEAT_TASK = { Treasurer: 'Develop', Marshal: 'Defend', Spymaster: 'Watch', Chaplain: 'Church', Envoy: '' };
async function doAdvice(a) {
  if (!a) return;
  // play/fix: совет пересчитывается перед «Сделать» — мир мог уйти вперёд (тупики «уже строят», «не ваш удел»)
  try {
    const fresh = await S.host.query('advice', { paused: !S.running });
    const same = (fresh || []).find((x) => x.id === a.id);
    if (!same) { toast('Совет устарел — вот следующий', 'info'); S.adviceTop = null; await refreshAdvice(true); return; }
    a = same;
  } catch (e) { /* остаёмся со старым советом */ }
  const k = a.targetKind, id = a.targetId;
  switch (a.screen) {
    case 'S1': setRunning(true); return;
    case 'S2': return openSheet('county', countyKey(id), 'hold');
    case 'S4':
      // «Лучшее вложение» — поверх «Строек»: после «Начать стройку» она видна в списке «Идут»
      if (k === 'holding' && a.line >= 0) await openSheet('realm', '', 'works');
      if (k === 'holding' && a.line >= 0) return openWindow({ kind: 'confirm_build', holding: id, line: a.line });
      if (k === 'holding') return openSheet('holding', id);
      if (k === 'county') return openSheet('county', countyKey(id), 'hold');
      return openSheet('armies', '');
    case 'S6':
      if (k === 'seat') { const seat = SEAT_BY_ID[Number(id)] || 'Treasurer'; return openSheet('court', '', 'witan', { seat, task: SEAT_TASK[seat] }); }
      if (a.id === 'A-09') return openSheet('realm', '', 'domain', { focus: await countyToGive() });
      return openSheet('realm', 'treasury');
    case 'S7': return k === 'army' ? openSheet('army', id) : openSheet('armies', '');
    case 'S8': {
      const w = k === 'war' ? String(id) : ((S.st.map.wars || []).find((x) => x.mine) || {}).id;
      return w ? openSheet('war', w) : openSheet('armies', '');
    }
    case 'S9': return openSheet('ifidie', '');
    case 'S11': return openSheet('siege', countyKey(id));
    case 'S12': {
      const t = (S.st.threats || []).find((x) => x.target === countyKey(id)) || (S.st.threats || [])[0];
      return t ? openWindow({ kind: 'raid', army: t.army, title: 'Набег' }) : openSheet('armies', '');
    }
    case 'S14': return ACT.pending();
    case 'S15': return openSheet('matchmaker', k === 'character' ? id : '');
    case 'S2': return openSheet('county', countyKey(id), 'hold');
    default: return openSheet('county', countyKey(id) || S.st.map.counties.find((c) => c.domain).id);
  }
}

// ── Тосты ──────────────────────────────────────────────────────────────────
// Пока открыт стол боя мира, вести ждут: дни идут под столом, и весть («Эльфстан пал») выдала бы Бросок раньше костей.
let news = null;
function freeNews() { const q = news || []; news = null; for (const a of q) toast(...a); }
// opt: { action: { act, label } } — кнопка в тосте; ms — сколько держать; keep — не вытеснять соседний тост.
export function toast(text, tone = 'info', ev = null, opt = {}) {
  if (news) { news.push([text, tone, ev, opt]); return; }
  if (!opt.now && calmToast(text, tone, ev, opt)) return; // тихие вести: очередь, слияние, лента (js/calm.js)
  if (showNote(text, tone, ev)) return; // весть с кнопкой созыва висит, пока действует её условие (js/war/muster.js)
  const box = $('#toasts');
  const el = document.createElement('div');
  el.className = 'toast toast--' + tone;
  el.dataset.text = text;
  // одинаковые вести не теряются: вместо трёх одинаковых — одна с «×3»
  let n = 1;
  for (const old of [...box.children]) if (old.dataset.text === text) { n += Number(old.dataset.n || 1); old.remove(); }
  el.dataset.n = String(n);
  el.innerHTML = `<span class="toast__t">${esc(text)}${n > 1 ? ` <b class="toast__n">×${n}</b>` : ''}</span>`
    + (opt.action ? `<button class="mk-btn mk-btn--primary toast__btn" data-act="${esc(opt.action.act)}"${Object.entries(opt.action.data || {}).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('')}>${esc(opt.action.label)}</button>` : '');
  if (ev && ev.kind === 'year') { el.dataset.act = 'open'; el.dataset.sheet = 'chronicle'; }
  else if (ev && ['battle_phase', 'battle_start', 'battle_round'].includes(ev.kind) && ev.battle != null) { el.dataset.act = 'battle-open'; el.dataset.battle = ev.battle; el.dataset.title = ev.title || 'Битва'; }
  else if (ev && ev.deed) { el.dataset.act = 'goal-open'; el.dataset.deed = ev.deed; el.classList.add('toast--deed'); } // «Дело сделано» → лист главы на этом деле
  else if (ev && ev.due) el.dataset.act = 'court-due';
  else if (ev && ev.chapterEnd) el.dataset.act = 'chapter-end'; // «Глава окончена» → лист смены главы (js/chapters.js)
  else if (ev && ev.plots) el.dataset.act = 'court-plots';
  else if (ev && ev.person) { el.dataset.act = 'open'; el.dataset.sheet = 'character'; el.dataset.target = ev.person; }
  else if (ev && ev.kind === 'raid_rumor' && ev.army) { el.dataset.act = 'raid'; el.dataset.army = ev.army; }
  else if (ev && ev.kind === 'built' && !ev.razed && (ev.holding || !ev.county || ev.count > 1)) { el.dataset.act = 'menu-go'; el.dataset.tab = 'works'; } // «Стройка завершена» → все стройки; малая работа — на поле своего края
  else if (ev && ev.county) { el.dataset.act = 'open'; el.dataset.sheet = 'county'; el.dataset.target = ev.county; }
  else if (ev && ev.army) { el.dataset.act = 'open'; el.dataset.sheet = 'army'; el.dataset.target = ev.army; }
  if (!el.dataset.act) el.addEventListener('click', (e) => { if (!e.target.closest('[data-act]')) el.remove(); });
  if (opt.keep) el.dataset.keep = '1';
  // над картой видна одна весть — верхняя: «пора решить» не прячется под пришедшей следом (награда за дело и так ждёт в указателе)
  const due = box.querySelector('.toast[data-act="court-due"]');
  if (due && el.dataset.act !== 'court-due') due.after(el); else box.prepend(el);
  // не больше двух; итог приказа и подсказку «Пустить время» вытесняют последними
  while (box.children.length > 2) ([...box.children].reverse().find((t) => !t.dataset.keep) || box.lastChild).remove();
  setTimeout(() => el.remove(), opt.ms || (ev && ev.due ? 8000 : 4200)); // «пора решить» держим дольше: её надо прочесть и успеть коснуться
  placeToasts();
}

// Весть не закрывает ни числа казны, ни заголовок листа: между верхней полосой и листом есть место — она там, нет — у нижнего края
function placeToasts() {
  const top = $('#window').hidden ? $('#sheet') : $('#window').firstElementChild, hud = $('#hud').getBoundingClientRect().bottom;
  // лист и окно въезжают движением: меряем место, где они встанут, а не где их застал кадр, — иначе весть, пришедшая
  // вместе с листом, ложилась на его шапку
  const tf = top ? getComputedStyle(top).transform : 'none', rest = top ? top.getBoundingClientRect().top - (tf && tf !== 'none' ? new DOMMatrixReadOnly(tf).m42 : 0) : 0;
  const box = $('#toasts').firstElementChild, need = Math.max(44, box ? box.offsetHeight : 54) + 8;
  const fits = !!top && !top.hidden && !S.rpOpen && rest - hud >= need;
  document.body.classList.toggle('toasts-top', fits);
  if (fits) document.body.style.setProperty('--toast-top', Math.round(hud + 5) + 'px');
}

function fatal(e) {
  S.errors.push(String(e && e.message || e));
  console.error(e);
  setRunning(false);
  toast('Ошибка симуляции: ' + (e && e.message ? e.message.split('\n')[0] : e), 'bad');
}

// ── Окна (автопаузы, Вести, битва, набег, смерть) ─────────────────────────────
const MERGE_KINDS = new Set(['enemy_near', 'raid_rumor', 'mustered', 'built', 'occupied']);
// Темп (docs/dev/event-pace.md): окна, которые только сообщают (решения не ждут), встают окном не чаще раза в
// CALM_GAP_MS и не поверх другого окна — иначе это весть сверху (тап открывает то же место), а часы идут дальше.
// Весть с выбором, враг в наших землях, битва, смерть, война, свиток мира и развилка осады — всегда окном.
const CALM_KINDS = new Set(['peace', 'ruler_ill', 'supply_red', 'built', 'occupied', 'mustered', 'siege_ended', 'birth', 'year', 'raid_rumor']);
const CALM_GAP_MS = 20000;
// true — окно встало в очередь (часы стоят), false — показано вестью
export function pushWindow(e) {
  // одна и та же тревога (враг у границы — по каждому отряду) не должна останавливать время окном за окном:
  // первое окно, остальные — вестью сверху (тап по ней открывает то же место)
  const busy = S.winOpen || S.windows.length > 0;
  const calm = CALM_KINDS.has(e.kind) && !e.user && (busy || performance.now() - (S.winClosedAt || -1e9) < CALM_GAP_MS);
  if (calm || (MERGE_KINDS.has(e.kind) && ((S.winOpen && S.winCur && S.winCur.kind === e.kind) || S.windows.some((w) => w.kind === e.kind)))) {
    toast(e.title + (e.text ? ': ' + e.text : ''), 'info', e);
    return false;
  }
  calmPassed(e);
  S.windows.push(e);
  if (!S.winOpen) showWindow();
  return true;
}
export function openWindow(e) { e.user = true; S.windows.unshift(e); if (!S.winOpen) showWindow(); else { S.winStack = true; showWindow(); } }

async function showWindow() {
  const e = S.windows.shift();
  const box = $('#window');
  freeNews();
  if (!e) {
    if (S.winOpen) S.winClosedAt = performance.now();
    S.winOpen = false; box.hidden = true; box.innerHTML = ''; $('#scrim').hidden = !S.sheet;
    if (S.music) S.music.onWindow(null);
    syncOverlay();
    S.tapGuard = performance.now(); // палец ещё над тем местом, где была кнопка окна: не жмём то, что под ним
    // окно, открытое самим игроком (подтверждение стройки, бург), не останавливает время насовсем;
    // автопауза тоже: если часы шли, когда пришла весть, после последнего окна они идут дальше (настройка «После окна»),
    // кроме случаев, когда игрок сам взялся за дело — «Показать» на карте или открытый лист
    const resume = S.resumeAfter || (S.wasRunning && S.ui.resume !== 'stop' && !S.holdAfterWin && !S.sheet && !S.rpOpen);
    S.resumeAfter = false; S.wasRunning = false; S.holdAfterWin = false;
    if (resume) setRunning(true); else refreshAdvice(false);
    return;
  }
  S.winOpen = true;
  S.winCur = e;
  if (S.music) S.music.onWindow(e.kind === 'battle_tale' || e.kind === 'battle_log' ? { ...e, kind: 'battle_start' } : e); // Весть — приглушение, битва (и Ратный стол) — музыка битвы
  if (S.running) { S.wasRunning = true; }
  S.resumeAfter = e.user ? (S.running || !!S.resumeAfter) : false;
  setRunning(false);
  syncOverlay();
  if (e.kind === 'event' && S.rp) {
    // S13R: Весть как окно разговора — портреты, реплика, печати нрава на каждом варианте (18 §11.3, §15.2)
    box.hidden = true; box.innerHTML = '';
    box.dataset.kind = 'event';
    $('#scrim').hidden = !S.sheet;
    const page = await S.rp.openEvent(e.instance, { onDone: () => { S.rpEventPage = null; closeWindow(); } }).catch((err) => { console.error(err); return null; });
    if (!page) { showWindow(); return; }
    S.rpEventPage = page;
    eventPart(page, e).catch((err) => console.warn('muster:', err && err.message));
    countWindow(e);
    if (S.autoplay) {
      if (S.shotHold && S.winKinds[e.kind] === 1) S.waitShot = e.kind;
      else setTimeout(() => autoResolve(e), 0);
    }
    return;
  }
  let node;
  try {
    const f = WINDOWS[e.kind] || WINDOWS.generic;
    node = await f(e);
  } catch (err) {
    console.error(err);
    node = await WINDOWS.generic({ ...e, text: (e.text || '') });
  }
  if (!node) { showWindow(); return; }
  box.innerHTML = '';
  box.append(node);
  box.dataset.kind = e.kind;
  reportPart(node, e); // «Созвать подмогу» на итоге проигранного боя
  // итог боя: с кнопкой «Созвать подмогу» вести встают сверху (war.css) — прежние шапку итога не закрывают, новые ждут закрытия
  if (e.kind === 'battle_report' || e.kind === 'battle_log') { news = []; for (const t of document.querySelectorAll('#toasts .toast')) t.remove(); }
  if (e.kind === 'battle_start') { news = []; for (const t of document.querySelectorAll('#toasts .toast')) if (!t.dataset.keep || t.querySelector('[data-act=battle-open]')) t.remove(); } // вести не закрывают стол, а «К бою» своё дело сделала
  box.hidden = false;
  box.scrollTop = 0;
  if (e.user) S.tapGuard = performance.now(); // второй тап двойного касания не должен попасть в только что открытое им окно
  $('#scrim').hidden = false;
  mk.illuminate(box).catch(() => {});
  countWindow(e);
  if (S.autoplay) {
    // проверка снимает первый лист каждого вида, затем окно решается само
    if (S.shotHold && S.winKinds[e.kind] === 1) S.waitShot = e.kind;
    else setTimeout(() => autoResolve(e), 0);
  }
}

function countWindow(e) {
  S.winCount = (S.winCount || 0) + 1;
  S.winKinds = S.winKinds || {};
  S.winKinds[e.kind] = (S.winKinds[e.kind] || 0) + 1;
}

export function closeWindow() { showWindow(); }

// Весть о созыве — по тому же плану, что окно «Созыв» и кнопка (запрос muster_plan): «первые через 7 дн., все — через 29»
async function raisedRu() {
  const p = S.musterPlan || await S.host.query('muster_plan', {}).catch(() => null);
  S.musterPlan = null;
  if (!p || !p.ok) return 'Знамёна созваны: ширы сходятся своим ходом';
  return 'Знамёна созваны: ' + (p.daysMin === p.daysMax ? 'все подойдут через ' + p.daysMin + ' дн.' : 'первые подойдут через ' + p.daysMin + ' дн., все — через ' + p.daysMax);
}

// Автоигра для долгой проверки: решение по умолчанию (Весть), бой — полководцу, остальное — «Дальше».
S.resolveNow = () => { S.waitShot = null; return autoResolve(S.winCur); };
async function autoResolve(e) {
  if (!S.winOpen || S.winCur !== e || (S.st && S.st.gameOver)) return;
  if (e.kind === 'event' && S.rpEventPage) {
    // автоигра отвечает по нраву: первый вариант «в нраве», иначе без печати, иначе первый
    const page = S.rpEventPage;
    const opt = page.querySelector('.rp-opt.is-in:not([disabled])') || page.querySelector('.rp-opt.is-plain:not([disabled])') || page.querySelector('.rp-opt:not([disabled])');
    if (opt) opt.click();
    for (let i = 0; i < 40 && !page.querySelector('.rp-after:not([hidden]) .mk-btn--primary'); i++) await new Promise((r) => setTimeout(r, 50));
    const next = page.querySelector('.rp-after:not([hidden]) .mk-btn--primary');
    if (next) next.click(); else { S.rp.closeAll(); S.rpEventPage = null; closeWindow(); }
    return;
  }
  const box = $('#window'), ln = box.querySelector('.ln');
  if (ln && ln._ln) { ln._ln.auto(); return; } // стол боя играет себя сам до конца (js/war/line/table.js)
  const pick = box.querySelector('[data-auto]:not([disabled])') || box.querySelector('.mk-option:not([disabled])') || box.querySelector('.mk-btn--primary:not([disabled])') || box.querySelector('[data-act="win-close"]');
  if (pick) pick.click(); else closeWindow();
}

// ── Листы ─────────────────────────────────────────────────────────────────
export async function openSheet(kind, target, tab, prefill) {
  const to = SHEET_ALIAS[kind + '/' + (tab || target || '')];
  if (to) { [kind, tab] = to; target = ''; prefill = prefill || to[2]; }
  const from = S.sheet;
  S.sheet = { kind, target: target || '', tab: tab || null, prefill: prefill || null };
  if (!from || from.kind !== kind) sfx('page');
  // лист графства или поселения, открытый из другого листа, помнит дорогу назад
  if (from && ['county', 'holding'].includes(kind) && from.kind !== kind && ['realm', 'court', 'county'].includes(from.kind)) {
    const on = document.querySelector('#sheet-tabs .tab.is-on');
    S.sheet.back = { cur: from, top: $('#sheet-body').scrollTop, ru: from.kind === 'county' || !on ? $('#sheet-title').textContent : (on.firstChild && on.firstChild.nodeType === 3 ? on.firstChild.textContent : on.innerText.replace(/\s*\d+$/, '')) };
  }
  await showSheet(0);
  // «Сначала осмотритесь: откройте графство» (A-01) исполнен, как только своё графство открыто: дальше Совет зовёт строить
  if (kind === 'county' && S.adviceTop === 'A-01' && S.st && (S.st.map.counties.find((c) => c.id === target) || {}).mine) {
    try { await S.host.query('advice_done', { id: 'A-01' }); } catch (e) { /* совет — подсказка */ }
    await refreshAdvice(true);
  }
}

async function showSheet(top) {
  const { kind, target } = S.sheet;
  if (S.map) {
    S.map.select(kind === 'county' || kind === 'siege' ? target : null);
    S.map.selArmy = kind === 'army' ? target : null;
  }
  document.querySelectorAll('.belt .mk-belt__btn').forEach((b) => b.classList.toggle('is-on', b.dataset.sheet === kind));
  await refreshSheet(true, top);
}

export function closeSheet() {
  S.sheet = null;
  $('#sheet').hidden = true;
  $('#scrim').hidden = !S.winOpen;
  document.querySelectorAll('.belt .mk-belt__btn').forEach((b) => b.classList.remove('is-on'));
  if (S.map) { S.map.select(null); if (!S.order) S.map.selArmy = null; }
  syncOverlay();
}

export async function refreshSheet(reset, at = 0) {
  if (!S.sheet) return;
  S.sheetAt = performance.now();
  const cur = S.sheet;
  const { kind, target, tab } = cur;
  let r;
  try {
    r = await SHEETS[kind](target, tab, cur);
  } catch (e) {
    console.error(e);
    r = { title: 'Ошибка', body: '<p>' + esc(e.message) + '</p>' };
  }
  if (S.sheet !== cur) return;
  if (r.tab) cur.tab = r.tab;
  const body = $('#sheet-body');
  const top = reset ? at : body.scrollTop;
  // выпадающий список или поле (ползунок громкости) в руках у игрока — не пересоздаём лист под пальцем
  const focused = document.activeElement && body.contains(document.activeElement) && (document.activeElement.tagName === 'SELECT' || document.activeElement.tagName === 'INPUT');
  if (focused && !reset) return;
  $('#sheet-title').textContent = r.title;
  if (r.subHtml) $('#sheet-sub').innerHTML = r.subHtml; else $('#sheet-sub').textContent = r.sub || '';
  $('#sheet-face').innerHTML = r.face || '';
  const banner = $('#sheet-banner');
  const back = cur.back ? `<button type="button" class="msback" data-act="sheet-back"><i aria-hidden="true">‹</i><span>${esc(cur.back.ru)}</span></button>` : '';
  banner.innerHTML = back + (r.banner || ''); banner.hidden = !banner.innerHTML;
  const tabs = $('#sheet-tabs');
  tabs.hidden = !r.tabs && !r.tabsHtml;
  tabs.classList.toggle('court-tabs', !!r.tabsHtml);
  tabs.innerHTML = r.tabsHtml || (r.tabs || []).map(([id, label, badge]) => `<button class="tab${id === cur.tab ? ' is-on' : ''}" data-act="tab" data-tab="${esc(id)}">${esc(label)}${badge || ''}</button>`).join('');
  if (typeof r.body === 'string') body.innerHTML = r.body; else { body.innerHTML = ''; body.append(r.body); }
  $('#sheet').dataset.kind = kind;
  $('#sheet').hidden = false;
  body.scrollTop = top; // после показа: у скрытого листа прокрутка не меняется, и он открывался бы там, где закрыли прежний
  $('#scrim').hidden = false;
  cur.noRefresh = !!r.noRefresh;
  if (r.after) r.after(body);
  syncOverlay();
  if (reset) mk.illuminate(body).catch(() => {});
}

// ── Приказы ────────────────────────────────────────────────────────────────
// Решения в открытых окнах (Весть, карта битвы) идут своим чередом: для них день сразу не проживается.
const NO_STEP = new Set(['choose_event_option']);
/**
 * Приказ: проверка хостом, затем (если время стоит) исполнение сразу — см. applyNow. okText — строка или
 * функция (st) → строка: тост пишется по уже исполненному приказу. opt.needsTime — подсказка с кнопкой «Пустить время»,
 * если дальше без хода часов ничего не будет (стройка, поход, сбор). Возвращает true, если приказ принят и не отвергнут.
 */
export async function submit(cmd, okText, opt = {}) {
  if (S.submitting || S.loading) return false; // двойное касание: второй такой же приказ не уходит
  S.submitting = true;
  try {
    const r = await S.host.submit(cmd);
    if (r.status === 'rejected') { if (cmd.kind === 'choose_event_option') forgetJoin(); toast(r.reason || 'Сейчас нельзя', 'bad'); return false; }
    S.orders = (S.orders || 0) + 1;
    const st = NO_STEP.has(cmd.kind) ? null : await applyNow();
    if (cmd.kind === 'choose_event_option') { await afterChoice(cmd.instance); await refreshPending(); }
    if (!S.running) autosave(false); // приказ при стоящих часах сохраняется сразу (V-01)
    if (refusalOf(st)) return false; // красный тост «Приказ не исполнен: …» уже показан
    if (!st) S.sheetAt = 0; // часы идут: лист обновится на ближайшем тике
    const willRun = S.running || S.resumeAfter;
    if (opt.needsTime && !willRun && !(S.st && S.st.gameOver)) {
      S.callPlay = true; renderClock();
      S.timeHint = opt.needsTime;
    }
    const text = typeof okText === 'function' ? okText(st) : okText;
    if (text) toast(text, 'good', null, { ms: document.body.classList.contains('has-overlay') || S.rpOpen ? 2500 : 7000, keep: true }); // поверх листа итог не задерживается
    S.adviceQuiet = performance.now() + 4000; // смена «Совета» сразу после приказа — без всплывающего тоста поверх итога
    S.adviceAt = 0;
    refreshAdvice(true);
    return true;
  } finally {
    S.submitting = false;
  }
}

// Тост о заказанной стройке: что, сколько уже уплачено, когда первый месяц работ и когда готово.
function buildText(d, st) {
  const p = st && ((st.works && st.works.projects) || []).find((x) => x.mine && String(x.holding) === String(d.holding) && Number(x.line) === Number(d.line));
  const name = d.name || 'стройка';
  if (!st) return `Стройка заказана: ${name}. Задаток ${d.deposit || '—'} зол. — завтра, работы — с 1-го числа.`;
  if (!p) return `Стройка заказана: ${name}.`;
  return `Стройка заказана: ${name}. Задаток ${d.deposit || '—'} зол. уплачен. Работы — с ${firstWorkDay(st.date)}, готово ${finishRu(st.date, p.total - p.done)}.`;
}

export function enterOrder(army, kind) {
  clearSel();
  S.order = { army, kind, county: null };
  closeSheet();
  S.map.selArmy = army;
  S.map.preview = null;
  showHint(kind === 'Siege' ? 'Какую крепость осадить? Тапните графство' : 'Куда идти? Тапните графство');
  $('#orderbar').hidden = false;
  $('#advice').hidden = true;
  $('#order-text').textContent = kind === 'Siege' ? 'Осада: выберите вражеское графство на карте.' : 'Поход: выберите графство на карте.';
  $('#order-confirm').disabled = true;
}

function exitOrder() {
  S.order = null;
  if (S.map) { S.map.preview = null; S.map.selArmy = null; }
  showHint(null);
  $('#orderbar').hidden = true;
  refreshAdvice(true);
}

// «Метка» тестировщика и прочее, что живёт поверх карты, знают, открыт ли лист, окно или ролевая страница
function syncOverlay() { document.body.classList.toggle('has-overlay', !!(S.sheet || S.winOpen || S.rpOpen)); requestAnimationFrame(placeToasts); timeHint(); }
/** «Время стоит… Пустить время ▶» — на карте, когда лист и окно закрыты: поверх листа она ложилась на «Закрыть» и «Строить». */
function timeHint() {
  // открыли лист или окно — плашка уходит с него: часы внизу и так зовут кнопкой
  if (S.sheet || S.winOpen || S.rpOpen) { for (const t of document.querySelectorAll('#toasts .toast')) if (/^Время стоит/.test(t.dataset.text || '')) t.remove(); return; }
  if (!S.timeHint) return;
  const text = S.timeHint; S.timeHint = '';
  if (S.running || S.resumeAfter || (S.st && S.st.gameOver)) return;
  toast(text, 'info', null, { action: { act: 'play-on', label: 'Пустить время ▶' }, ms: 9000, keep: true });
}

function showHint(text) { const h = $('#hint'); h.textContent = text || ''; h.hidden = !text; }

async function previewOrder(county) {
  const o = S.order;
  const q = await S.host.query('path', { army: o.army, county });
  if (!S.order) return;
  if (!q.ok) { toast(q.reason || 'Туда не пройти', 'bad'); return; }
  o.county = county;
  const worst = q.path.some((p) => p.supply === 'red') ? 'red' : q.path.some((p) => p.supply === 'yellow') ? 'yellow' : 'green';
  const n = q.path.length;
  S.map.preview = { army: o.army, path: q.path.map((p, i) => ({ ...p, day: Math.round(q.days * (i + 1) / n) })), label: countyName(county) + ' · ' + q.days + ' дн.' };
  showHint(null);
  const supplyRu = { green: 'сытно', yellow: 'впроголодь', red: 'голод' }[worst];
  const enemies = (q.enemies || []).map((e) => `${e.owner} ${num(e.men)} (${e.chance} из 100 за нас)`).join(', ');
  $('#order-text').innerHTML = `<b>${o.kind === 'Siege' ? 'Осадить' : 'Идти в'} ${esc(q.toName)}</b>: ${q.days} дн. · снабжение <span class="dot dot--${worst}"></span>${supplyRu}${q.hostile ? ' · <span class="bad">вражеская земля</span>' : ''}${enemies ? '<br><small>На пути: ' + esc(enemies) + '</small>' : ''}`;
  $('#order-confirm').disabled = false;
}

async function confirmOrder() {
  const o = S.order; if (!o || !o.county) return;
  const ok = await submit({ kind: 'move_army', army: o.army, order: o.kind, county: o.county }, o.kind === 'Siege' ? 'Войско выступило на осаду' : 'Войско выступило');
  if (ok) exitOrder();
}

// ── Ввод ───────────────────────────────────────────────────────────────────
function onTap(t) {
  const { army, county } = t;
  if (S.winOpen) return;
  if (onMapTap(t)) return; // стяги, печати битв, булавки, поход в три касания (19 §3.1)
  if (S.order) { if (county) previewOrder(county); return; }
  if (army) { openSheet('army', army); return; }
  if (county) openSheet('county', county);
}

export const ACT = {
  async open(d) {
    if (d.sheet === 'court') { await openCourt(d.tab || d.target || ''); return; }
    if (d.sheet === 'character' && await openCharacterSheet(d.target || '')) return;
    await openSheet(d.sheet, d.target || '', d.tab || null);
  },
  async alert(d) {
    if (d.sheet === 'raid') { await openWindow({ kind: 'raid', army: d.target, title: 'Набег' }); return; }
    if (d.sheet === 'treasury' || d.sheet === 'levy') { await openSheet(d.sheet === 'levy' ? 'armies' : 'realm', d.sheet === 'levy' ? '' : 'treasury'); return; }
    await openSheet(d.sheet, d.target || '');
  },
  async belt(d) {
    if (S.sheet && S.sheet.kind === d.sheet) { closeSheet(); return; }
    if (d.sheet === 'court') { await openCourt(); return; }
    await openSheet(d.sheet, '');
  },
  async 'rp-me'() { if (!(await openCharacterSheet(''))) await openSheet('character', ''); },
  async 'rp-intro'() { closeWindow(); if (S.rp) await S.rp.openIntro({ onDone: async () => { await refreshRpHud(true); setTimeout(maybeTutorial, 600); } }); else setTimeout(maybeTutorial, 600); },
  tutorial() { closeSheet(); setTimeout(startTour, 300); },
  async 'rp-succeed'(d) {
    closeWindow();
    if (S.rp && await S.rp.openWhoNow({ onDone: () => refreshRpHud(true) })) return;
    await openSheet('character', d.target || '');
  },
  async 'rp-annals'() { closeSheet(); if (S.rp) await S.rp.openAnnals(); },
  async 'rp-web'() { closeSheet(); if (S.rp) await S.rp.openWeb(''); },
  async 'rp-schemes'() { await openCourt('schemes'); },
  async tab(d) { if (!S.sheet) return; S.sheet.tab = d.tab; await refreshSheet(true); },
  'close-sheet'() { closeSheet(); },
  'win-close'() { closeWindow(); },
  'battle-open'(d) {
    const e = { kind: 'battle_start', mode: 'pause', battle: Number(d.battle), title: d.title || 'Битва' }, cur = S.winOpen && S.winCur;
    if (cur && cur.kind === 'battle_start' && cur.battle === e.battle) return;
    // «К бою» поверх другого окна: сперва бой, а окно подождёт за ним (Весть живёт своей страницей — она решается первой)
    if (cur && cur.kind !== 'event' && !S.rpEventPage) { S.windows.unshift(e, cur); showWindow(); } else pushWindow(e);
  },
  async 'win-open'(d) { closeWindow(); await openSheet(d.sheet, d.target || '', d.tab || null); },
  'win-show'(d) { S.holdAfterWin = true; closeWindow(); if (d.county) { S.map.centerOn(d.county); S.map.select(d.county); } },
  async raid(d) { await openWindow({ kind: 'raid', army: d.army, title: 'Набег' }); },
  async pending() {
    await resumePending();
    if (!S.windows.length && !S.winOpen) toast('Решений не ждут', 'info');
  },
  async 'advice-do'() { const a = S.advice[0]; if (a) await doAdvice(a); },
  'advice-why'() { const w = $('#advice-whytext'); w.hidden = !w.hidden; if (!w.hidden) $('#advice').classList.add('is-open'); },
  // «Совет» — малая плашка: касание текста раскрывает её целиком («Почему?», «Не сейчас») и сворачивает обратно
  'advice-toggle'() { $('#advice').classList.toggle('is-open'); },
  async 'advice-dismiss'() { const a = S.advice[0]; if (!a) return; await S.host.query('advice_dismiss', { id: a.id }); S.adviceTop = null; await refreshAdvice(true); },
  async 'raise-close'(d) { closeWindow(); await submit(d.who ? { kind: 'raise_army', who: d.who } : { kind: 'raise_army' }, await raisedRu()); },
  async raise(d) { await submit(d && d.who ? { kind: 'raise_army', who: d.who } : { kind: 'raise_army' }, await raisedRu()); refreshSheet(); },
  async levy(d) { if (d.close) closeWindow(); if (await submit({ kind: 'raise_local_levy', county: d.county }, 'Фирд края поднят')) refreshSheet(); },
  async claim(d) { if (await submit({ kind: 'prepare_claim', title: d.title }, 'Писцы готовят притязание')) refreshSheet(); },
  async declare(d) {
    // ведущий прислал силы сторон — вопрос с тремя ответами (23 §8.2); не прислал — прежний «Да / Отмена»
    const o = await offerOf(null, { cb: d.cb, target: d.target });
    if (canCall(o)) {
      const how = await askDeclare(o); if (!how) return;
      const cmd = { kind: 'declare_war', cb: d.cb, target: d.target };
      if (how === 'all') cmd.muster = 'all';
      if (await submit(cmd, how === 'all' ? 'Война объявлена, знамёна созваны' : 'Война объявлена')) { sfx('horn'); closeSheet(); }
      return;
    }
    if (!(await confirm2('Объявить войну? Отступить без потерь будет нельзя.'))) return;
    if (await submit({ kind: 'declare_war', cb: d.cb, target: d.target }, 'Война объявлена — созовите знамёна')) { sfx('horn'); closeSheet(); }
  },
  // «Идти» из листа — тот же поход в три касания по карте (19 §3.1); осада — прежней полосой приказа
  order(d) { if (d.kind === 'Move') { closeSheet(); selectArmy(d.army); return; } enterOrder(d.army, d.kind); },
  async 'siege-at'(d) { if (await submit({ kind: 'move_army', army: d.army, order: 'Siege', county: d.county }, 'Войско выступило на осаду')) closeSheet(); },
  async attack(d) { if (d.close) closeWindow(); if (await submit({ kind: 'move_army', army: d.army, order: 'Attack', target: d.target }, 'Войско идёт в атаку')) closeSheet(); },
  async disband(d) { if (!(await confirm2('Распустить войско по домам?'))) return; if (await submit({ kind: 'disband_army', army: d.army }, 'Войско распущено')) closeSheet(); },
  async river(d) { await submit({ kind: 'block_river', army: d.army, on: d.on === '1' }, d.on === '1' ? 'Войско перекрывает реку' : 'Река открыта'); refreshSheet(); },
  async 'siege-choice'(d) { if (d.close) closeWindow(); await submit({ kind: 'siege_decision', county: d.county, choice: d.choice }, 'Решение принято'); refreshSheet(); },
  async peace(d) { if (d.close) closeWindow(); await submit({ kind: 'offer_peace', war: d.war, peace: d.kind }, 'Послы отправлены'); refreshSheet(); },
  async respond(d) { closeWindow(); await submit({ kind: 'respond_peace', from: d.from, war: d.war, accept: d.accept === '1' }, d.accept === '1' ? 'Мир принят' : 'Отказ отправлен'); },
  async danegeld(d) { if (d.close) closeWindow(); await submit({ kind: 'pay_danegeld', raider: d.raider }, 'Откуп уплачен: войско уходит'); refreshSheet(); },
  async tax(d) { await submit({ kind: 'set_tax_level', level: d.level }, 'Уговор изменён'); refreshSheet(); },
  async grant(d) { await openWindow({ kind: 'confirm_grant', title: d.title, to: d.to }); }, // приказ отдаёт grant-go (menus/realm.js) — после прогноза
  /** «+ строить» в листе поселения: ведёт к списку ниже. */
  'hold-build'() { const el = $('#hold-build'); if (!el) return; el.scrollIntoView({ block: 'start', behavior: 'smooth' }); el.classList.remove('is-focus'); void el.offsetWidth; el.classList.add('is-focus'); },
  /** «‹ Стройки»: назад к листу, из которого открыли этот, — та же вкладка, раскрытое и место прокрутки. */
  async 'sheet-back'() { const b = S.sheet && S.sheet.back; if (!b) return; S.sheet = b.cur; await showSheet(b.top); },
  async build(d) { await openWindow({ kind: 'confirm_build', holding: d.holding, line: Number(d.line) }); },
  async found(d) { await openWindow({ kind: 'confirm_found', site: Number(d.site), county: d.county, place: d.place, type: d.type, name: d.name }); },
  async 'build-go'(d) {
    const built = await submit({ kind: 'start_construction', holding: d.holding, line: Number(d.line) }, (st) => buildText(d, st),
      { needsTime: 'Время стоит: стройка пойдёт вместе с часами.' });
    if (built) sfx('coin'); // задаток уплачен
    closeWindow();
    await refreshSheet();
  },
  async 'found-go'(d) {
    await submit({ kind: 'found_holding', county: d.county, place: d.place, type: d.type }, 'Закладка нового поселения: ' + (d.name || '') + '. Деньги уплачены, работы — с 1-го числа.',
      { needsTime: 'Время стоит: работы пойдут вместе с часами.' });
    closeWindow();
    await refreshSheet();
  },
  async 'cancel-build'(d) {
    if (!(await confirm2(`Остановить «${d.name || 'стройку'}»? Вернётся ${d.refund || 0} зол. из ${d.paid || 0} уплаченных. Сделанное пропадёт.`, 'Остановить'))) return;
    await submit({ kind: 'cancel_construction', holding: d.holding, line: Number(d.line) }, `Стройка остановлена: ${d.name || ''}. В казну вернулось ${d.refund || 0} зол.`);
    refreshSheet();
  },
  async autobuild(d) { await submit({ kind: 'set_build_automation', county: d.county, on: d.on === '1' }, d.on === '1' ? 'Управляющий строит сам' : 'Стройки — по вашему слову'); refreshSheet(); },
  async burh(d) { await openWindow({ kind: 'burh', holding: d.holding, name: d.name, burh: d.burh }); },
  async 'burh-go'(d) { const v = Number($('#burh-hides').value); if (await submit({ kind: 'set_burh_hides', holding: d.holding, hides: v }, 'Роспись бурга утверждена: ' + num(v) + ' гайд')) { closeWindow(); refreshSheet(); } },
  async appoint(d) {
    const sel = $('#seat-' + d.seat); if (!sel || !sel.value) return;
    if (await submit({ kind: 'appoint_council', seat: d.seat, character: sel.value }, `${d.ru || 'Место'} теперь — ${d.name || 'назначен'}`)) refreshSheet();
  },
  // что поручить и где — на самой кнопке (строки задач в menus/court.js); что это даст, сказано в строке
  async task(d) {
    if (await submit({ kind: 'set_council_task', seat: d.seat, task: d.task, county: d.county || '' }, 'Поручено: ' + (d.name || 'задача'))) { if (S.sheet) S.sheet.prefill = null; if (S.fold) S.fold['schemes:spy'] = false; await refreshSheet(); }
  },
  async marry(d) {
    const f = await S.host.forecast('marriage', { a: d.a, b: d.b });
    const verdict = f && f.blocker ? (f.blockerRu || f.blocker) : f && f.accepts ? 'согласятся' : 'откажут';
    if (!(await confirm2('Предложить брак? Ответ: ' + verdict + '.'))) return;
    if (await submit({ kind: 'marry', a: d.a, b: d.b }, 'Сваты отправлены')) refreshSheet();
  },
  async 'card-battles'(d) { if (await submit({ kind: 'set_card_battles', mode: d.mode }, { big: 'Крупные бои ведёте вы', all: 'Все бои ведёте вы', never: 'Бои ведёт воевода' }[d.mode])) refreshSheet(true); },
  async choose(d) { const ok = await submit({ kind: 'choose_event_option', instance: Number(d.instance), option: Number(d.option) }, 'Решение записано'); if (ok) { (S.answered = S.answered || new Set()).add(Number(d.instance)); closeWindow(); } },
  async auto(d) {
    if (d.k === 'resume') { S.ui.resume = d.m; localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); refreshSheet(); return; }
    if (d.k === 'ap14') { S.ui.ap14 = d.m; localStorage.setItem(UI_KEY, JSON.stringify(S.ui)); refreshSheet(); return; }
    const s = await S.host.configure({ [d.k]: d.m });
    localStorage.setItem(SET_KEY, JSON.stringify(s));
    refreshSheet();
  },
  // прежние «Сохранить сейчас» и «Вернуться к…» — теперь лист «Сохранения» (три слота и автосохранение)
  save() { openSaves(); },
  load() { openSaves(); },
  async 'new-game'() { if (S.st && !S.st.gameOver && !(await confirm2('Начать заново? Текущая партия останется в сохранении до первого автосохранения.'))) return; location.reload(); },
  'order-cancel'() { exitOrder(); },
  async 'order-confirm'() { await confirmOrder(); },
  'play-on'(d, el) { const t = el && el.closest('.toast'); if (t) t.remove(); if (S.fork) return; setRunning(true); },
  play() { S.wasRunning = false; S.holdAfterWin = false; if (S.fork) { S.fork = null; setRunning(false); return; } setRunning(!S.running); },
  speed() { if (S.speedLong) { S.speedLong = false; return; } setSpeed(S.speed >= 5 ? 1 : S.speed + 1); if (!S.running) setRunning(true); },
  'speed-pick'(d) { closePicker(); setSpeed(Number(d.n)); if (!S.running) setRunning(true); },
  fork() { if (S.fork) { S.fork = null; setRunning(false); return; } S.fork = { days: 0, limit: 730 }; S.running = false; renderClock(); },
  fit() { const mine = S.st.map.counties.filter((c) => c.mine).map((c) => c.id); S.map.fit(mine); },
  start() { if (!S.loading) startNew().catch(startError); },
  continue() { if (!S.loading) continueSaved().catch(startError); },
  'go-on'() { closeWindow(); },
};

// play/fix: подтверждение — окно-рукопись в стиле игры, а не системный confirm() (обещание true/false)
export function confirm2(text, yes = 'Да', no = 'Отмена') {
  if (window.__mkAutoConfirm) return Promise.resolve(true);
  return new Promise((resolve) => {
    const box = document.createElement('div');
    box.className = 'mk-confirm';
    box.innerHTML = `<article class="win mk-vellum" role="dialog" aria-modal="true"><div class="win__kicker">Подтвердите</div><p class="win__text">${esc(text)}</p><div class="win__actions"><button class="mk-btn mk-btn--secondary mk-btn--block" data-no>${esc(no)}</button><button class="mk-btn mk-btn--primary mk-btn--block" data-ok>${esc(yes)}</button></div></article>`;
    const done = (v) => { box.remove(); resolve(v); };
    box.querySelector('[data-ok]').addEventListener('click', (e) => { e.stopPropagation(); done(true); });
    box.querySelector('[data-no]').addEventListener('click', (e) => { e.stopPropagation(); done(false); });
    box.addEventListener('click', (e) => { if (e.target === box) done(false); });
    document.body.append(box);
  });
}
function startError(e) { $('#start-status').textContent = 'Ошибка: ' + e.message; console.error(e); }

// Автосохранение (UAT V-01): «Игра сама сохраняется на каждой паузе» — так и есть. Пока часы идут, пишем не чаще
// раза в 30 с; как только часы встали (пауза игрока, Весть, приказ при стоящих часах) — пишем всегда, если день или
// журнал приказов сменились с прошлой записи. Записи идут по очереди, чтобы старая не легла поверх новой.
let saveChain = Promise.resolve();
let savedMark = '';
function autosave(force) {
  if (!S.st || !S.host) return saveChain;
  const now = performance.now();
  // Пока часы идут: не реже раза в 30 с и не реже раза в 15 игровых дней (на скорости 5 это ~1 с, но не чаще раза в 3 с),
  // чтобы закрытие окна не теряло месяцы — сохранение при уходе со страницы может не успеть (NEW-04).
  const days = (S.stats && S.stats.days) || 0;
  if (!force && S.running && now - S.lastSave < 30000 && (days - (S.lastSaveDays || 0) < 15 || now - S.lastSave < 3000)) return saveChain;
  const mark = S.st.date + '|' + (S.orders || 0);
  if (!force && mark === savedMark) return saveChain;
  S.lastSave = now;
  S.lastSaveDays = days;
  saveChain = saveChain.then(async () => {
    try { localStorage.setItem(SAVE_KEY, await S.host.save()); savedMark = mark; } catch (e) { /* квота/приватный режим — не мешаем игре */ }
  });
  return saveChain;
}
Object.assign(ACT, WAR_ACT, MUSTER_ACT, SAVES_ACT, MENU_ACT, REALM_ACT, FIELD_ACT, COURT_ACT, CHAPTER_ACT, PROLOGUE_ACT, SFX_ACT);
S.continueSaved = continueSaved;
S.ACT = ACT;
S.applyNowWar = applyNow;
S.refreshWar = () => { if (!S.st) return; warState(S.st); if (S.map) S.map.setState(S.st); afterState(S.st); };
S.autosave = autosave;
S.applyState = applyState;
S.setRunning = setRunning;
S.setSpeed = setSpeed;
S.openSheet = openSheet;
S.refreshSheet = refreshSheet;
S.openWindow = openWindow;

// play/fix: долгое нажатие на часы — выбор скорости из пяти (17 §3.2)
const SPEED_RU = ['', '2 с/день', '1 мес./30 с', '1 мес./18 с', '1 мес./8 с', '20 дн./с'];
function openPicker() {
  closePicker();
  const box = document.createElement('div');
  box.id = 'speedpick'; box.className = 'speedpick mk-vellum'; box.setAttribute('role', 'menu');
  box.innerHTML = [1, 2, 3, 4, 5].map((n) => `<button data-act="speed-pick" data-n="${n}" class="${n === S.speed ? 'is-on' : ''}" aria-label="Скорость ${n}">×${n}<small>${SPEED_RU[n]}</small></button>`).join('');
  $('#game').append(box);
  setTimeout(() => document.addEventListener('pointerdown', outside, { once: true }), 0);
  function outside(e) { if (!e.target.closest('#speedpick')) closePicker(); else document.addEventListener('pointerdown', outside, { once: true }); }
}
function closePicker() { const b = $('#speedpick'); if (b) b.remove(); }

// play/fix (AC-P-17): долгое нажатие на число HUD — разложение ≤ 5 слагаемых; тап по-прежнему открывает лист
async function showBreakdown(kind) {
  closeBreakdown();
  let title = '', rows = [];
  if (kind === 'gold') {
    const t = await S.host.query('treasury', {});
    title = 'Казна: ' + num(t.gold) + ' зол., ' + signed((t.monthly != null ? t.monthly : t.net) || 0) + ' в месяц';
    const lines = [...(t.income || []).map((l) => [l.name, l.value]), ...(t.expenses || []).filter((l) => l.value).map((l) => [l.name, -l.value])];
    lines.sort((a, b) => Math.abs(b[1]) - Math.abs(a[1]));
    rows = lines.slice(0, 5).map(([n, v]) => `<tr><td>${esc(n)}</td><td class="${v < 0 ? 'bad' : 'good'}">${signed(v)}</td></tr>`);
  } else if (kind === 'army') {
    const h = S.st.hud;
    title = 'Войско: под знамёнами ' + num(h.armyRaised) + ' из ' + num(h.armyTotal);
    rows = [['Готово к бою', h.armyReady], ['Сходится (сбор)', h.armyMustering], ['Можно созвать ещё', Math.max(0, h.armyTotal - h.armyRaised)]].map(([n, v]) => `<tr><td>${n}</td><td>${num(v)}</td></tr>`);
  } else {
    const h = S.st.hud;
    title = 'Престиж ' + num(h.prestige) + ' · благочестие ' + num(h.piety);
    rows = ['<tr><td>Престиж растёт от побед, свадеб и стройки</td><td></td></tr>', '<tr><td>Благочестие — от обителей и духовника</td><td></td></tr>'];
  }
  const box = document.createElement('div');
  box.id = 'breakdown'; box.className = 'breakdown mk-vellum';
  box.innerHTML = `<h4>${esc(title)}</h4><table class="tbl">${rows.join('')}</table>`;
  $('#game').append(box);
  setTimeout(() => document.addEventListener('pointerdown', closeBreakdown, { once: true }), 0);
}
function closeBreakdown() { const b = $('#breakdown'); if (b) b.remove(); }
function longPress(el, fn) {
  let t = 0;
  el.addEventListener('pointerdown', () => { t = setTimeout(() => { t = 0; el.dataset.long = '1'; fn(); }, 550); });
  for (const ev of ['pointerup', 'pointerleave', 'pointercancel']) el.addEventListener(ev, () => { if (t) clearTimeout(t); t = 0; });
  el.addEventListener('click', (e) => { if (el.dataset.long) { delete el.dataset.long; e.stopImmediatePropagation(); e.preventDefault(); } }, true);
  el.addEventListener('contextmenu', (e) => e.preventDefault());
}

function bindUi() {
  longPress($('#btn-speed'), () => { S.speedLong = true; openPicker(); });
  document.querySelectorAll('.hstat').forEach((el, i) => longPress(el, () => showBreakdown(['gold', 'army', 'prestige'][i])));
  document.addEventListener('click', async (e) => {
    const el = e.target.closest('[data-act]');
    if (!el || el.disabled || el.dataset.busy) return;
    const f = ACT[el.dataset.act];
    if (!f) return;
    e.preventDefault();
    // двойное касание: второй тап в течение 350 мс после открытия/закрытия окна — не по новой кнопке под пальцем
    // (только настоящие касания: программный click() автоигры и проверок не задерживается)
    if (e.isTrusted && S.tapGuard && performance.now() - S.tapGuard < 350 && (el.closest('#window') || el.closest('#sheet'))) return;
    // нажатая кнопка — уже не ползунок: снимаем фокус с поля, иначе лист не перерисуется после действия
    const ae = document.activeElement;
    if (ae && ae !== el && (ae.tagName === 'INPUT' || ae.tagName === 'SELECT') && $('#sheet-body').contains(ae)) ae.blur();
    el.dataset.busy = '1';
    try { await f({ ...el.dataset }, el); } catch (err) { fatal(err); } finally { delete el.dataset.busy; }
  });
  $('#scrim').addEventListener('click', () => { if (!S.winOpen) closeSheet(); });
  // долгое нажатие на «Совет» — «Почему?»
  let lp = 0;
  $('#advice').addEventListener('pointerdown', () => { lp = setTimeout(() => { $('#advice-whytext').hidden = false; lp = 0; }, 550); });
  for (const ev of ['pointerup', 'pointerleave', 'pointercancel']) $('#advice').addEventListener(ev, () => { if (lp) clearTimeout(lp); lp = 0; });
  document.addEventListener('keydown', (e) => {
    if (!S.st || e.target.closest('input, textarea, select')) return;
    if (e.code === 'Space') { e.preventDefault(); if (!S.winOpen) ACT.play(); }
    else if (/^Digit[1-5]$/.test(e.code)) { setSpeed(Number(e.code.slice(5))); }
    else if (e.code === 'Escape') { if (document.querySelector('#saves')) closeSaves(); else if (S.order) exitOrder(); else if (S.sheet) closeSheet(); }
  });
  document.addEventListener('visibilitychange', () => { if (document.hidden) autosave(true); });
  window.addEventListener('pagehide', () => { autosave(true); });
  requestAnimationFrame(frame);
}

export { mk, portrait, medallion, plateFor, BADGE_ICON, remember, AUTO_KINDS };
main().catch((e) => console.error(e));
