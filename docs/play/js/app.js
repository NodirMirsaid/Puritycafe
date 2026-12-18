// Играбельный прототип (17): главный поток — карта, касания, листы и окна; симуляция живёт в Web Worker.
// Всё, что здесь, — только отображение: состояние мира меняют лишь приказы через Submit.
import { Host } from './host.js';
import { MapView } from './map.js';

const PACK = 'bi-867';
const SPEEDS = [0, 1.0, 0.5, 0.2, 0.1, 0.05]; // сек на день (17 §3.2)
const MAX_BATCH = 30;
const SAVE_KEY = 'mk.play.save.v1';
const SET_KEY = 'mk.play.settings.v1';
const SEASON = { winter: 'зима', spring: 'весна', summer: 'лето', autumn: 'осень' };
const SUPPLY_RU = { green: 'сытно', yellow: 'впроголодь', red: 'голод' };
const LEVEL_RU = { red: 'Срочно', orange: 'Важно', yellow: 'Идёт', purple: 'Выбор', green: 'Можно' };
const AUTO_KINDS = [
  ['war_declared', 'Нам объявили войну'], ['battle', 'Битва'], ['death', 'Смерть в семье'], ['peace', 'Мир'], ['siege_fork', 'Развилка осады'],
  ['raid', 'Набег'], ['enemy_near', 'Враг у границы'], ['supply_red', 'Голод в войске'], ['occupied', 'Осада и потеря графства'],
  ['mustered', 'Войско собрано'], ['siege_ended', 'Осада окончена'], ['birth', 'Рождение'], ['year', 'Итог года'], ['command', 'Приказ не исполнен'],
];

const $ = (s, r = document) => r.querySelector(s);
const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const num = (n) => (n == null ? '—' : Math.round(Number(n)).toLocaleString('ru-RU'));
const signed = (n) => (n > 0 ? '+' : n < 0 ? '−' : '±') + Math.abs(Number(n)).toLocaleString('ru-RU', { maximumFractionDigits: 1 });
const pct = (n) => Math.round(Number(n)) + ' %';

const S = {
  host: null, static: null, mapData: null, st: null, map: null,
  running: false, speed: 3, pending: false, acc: 0, fork: null,
  sheet: null, sheetAt: 0, windows: [], winOpen: false, order: null,
  years: [], lastSave: 0, opts: null, realms: {}, errors: [], booted: false, lastFrame: 0,
  stats: { advances: 0, days: 0, ms: 0 },
  rp: null, rpOpen: false,
};
window.MK = S;

// ── Запуск ─────────────────────────────────────────────────────────────────
async function main() {
  bindUi();
  S.host = new Host();
  const status = $('#start-status');
  status.textContent = 'Готовим перья и чернила…';
  try {
    const [boot, mapData] = await Promise.all([S.host.boot(), fetch('data/map-' + PACK + '.json').then((r) => r.json())]);
    S.mapData = mapData;
    S.booted = true;
    status.textContent = 'Летопись готова (' + boot.bootMs + ' мс).';
    $('#btn-start').disabled = false;
    $('#btn-continue').hidden = !localStorage.getItem(SAVE_KEY);
  } catch (e) {
    status.textContent = 'Не удалось загрузить: ' + e.message;
    throw e;
  }
}

async function startNew() {
  const mode = $('input[name=mode]:checked').value;
  const difficulty = $('input[name=diff]:checked').value;
  S.opts = { pack: PACK, seed: 867, mode, difficulty };
  $('#start-status').textContent = 'Открываем 867 год…';
  const r = await S.host.init(S.opts);
  await setup(r, true);
}

async function continueSaved() {
  const save = localStorage.getItem(SAVE_KEY);
  if (!save) return;
  $('#start-status').textContent = 'Переписываем летопись по журналу приказов…';
  const r = await S.host.load(PACK, save);
  const meta = JSON.parse(save);
  S.opts = { pack: meta.pack, seed: meta.seed, mode: meta.mode, difficulty: meta.difficulty };
  await setup(r, false);
  toast(r.hashMatches ? 'Летопись восстановлена: ' + r.state.dateText : 'Внимание: хеш сохранения не совпал', r.hashMatches ? 'good' : 'bad');
}

async function setup(r, fresh) {
  S.static = r.static;
  S.realms = r.static.realms || {};
  S.years = [];
  S.windows = [];
  if (!S.map) {
    S.map = new MapView($('#map'), S.mapData, S.static, { onTap, realmName: (k) => realmName(k) });
  }
  const saved = localStorage.getItem(SET_KEY);
  if (saved) { try { await S.host.configure(JSON.parse(saved)); } catch (e) { /* старые настройки — пропускаем */ } }
  $('#start').hidden = true;
  $('#game').hidden = false;
  S.map.resize();
  applyState(r.state);
  const mine = r.state.map.counties.filter((c) => c.mine).map((c) => c.id);
  S.map.fit(mine);
  setRunning(false);
  await bootRp();
  if (fresh) {
    pushWindow({
      kind: 'intro', mode: 'pause', date: r.state.dateText,
      title: 'Уэссекс, 867 год',
      text: 'Великое войско данов осенью 866 года взяло Йорк, и Нортумбрия в смятении. Этельред I второй год правит Уэссексом; его брат Альфред — наследник. Время идёт само: пауза — пробел или кнопка на часах. Тап по графству — сведения, тап по знамени — приказы войску. Законного повода к войне у Уэссекса пока нет: его готовят писцы — чужое графство → «Как напасть?» → «Готовить притязание».',
    });
  }
  autosave(true);
}

// ── Ролевой слой (18 §15, docs/play/js/rp): лист персонажа, Вести-разговоры, паутина, замыслы, Летопись рода ──
// Подключается, если симуляция отвечает на rp.character; иначе остаются прежние листы. ?rp=fixture — данные из фикстур.
async function bootRp() {
  if (S.rp) { await refreshRpHud(); return; }
  const mode = new URLSearchParams(location.search).get('rp') === 'fixture' ? 'fixture' : 'live';
  try {
    const { createRp } = await import('./rp/index.js');
    const rp = await createRp({ host: S.host, mode, fixturesUrl: 'js/rp/fixtures.json', toastSink: (t, tone) => toast(t, tone) });
    if (!rp.available) return;
    S.rp = rp;
    document.body.classList.add('has-rp');
    document.addEventListener('rp:layers', (e) => {
      S.rpOpen = e.detail.open > 0;
      if (S.rpOpen) setRunning(false); else refreshRpHud();
    });
    await refreshRpHud();
  } catch (e) {
    S.rp = null; // ролевой слой — надстройка: без него игра идёт с прежними листами
  }
}

async function refreshRpHud() {
  if (!S.rp) return;
  const me = $('#hud-me'), circle = $('#hud-circle');
  if (me) { me.hidden = false; await S.rp.hudPortrait(me); }
  if (circle) await S.rp.courtStrip(circle);
}

/** Лист персонажа: ролевой, если человек есть в ролевом модуле, иначе прежний S9. */
async function openCharacterSheet(id) {
  if (S.rp) {
    const c = await S.rp.api.query('rp.character', id ? { id } : {});
    if (c && !c.error) { if (S.sheet) closeSheet(); await S.rp.openCharacter(id); return true; }
  }
  return false;
}

function realmName(key) {
  if (!key) return '';
  if (S.realms[key]) return S.realms[key];
  return '';
}

// ── Цикл кадра: дни не пропускаются, при нехватке времени игра замедляется (17 §9.3) ──
function frame(now) {
  const dt = S.lastFrame ? Math.min(0.25, (now - S.lastFrame) / 1000) : 0;
  S.lastFrame = now;
  if (S.st && !S.winOpen && !S.rpOpen) {
    if (S.fork) {
      if (!S.pending) stepDays(MAX_BATCH);
    } else if (S.running) {
      const spd = SPEEDS[S.speed];
      S.acc += dt;
      if (!S.pending) {
        let due = Math.floor(S.acc / spd);
        if (due > 0) { due = Math.min(due, MAX_BATCH); S.acc -= due * spd; stepDays(due); }
      } else {
        S.acc = Math.min(S.acc, spd * 2); // не копим долг — лучше медленнее, чем рывком
      }
    }
  }
  if (S.map) S.map.frame(dt);
  requestAnimationFrame(frame);
}

async function stepDays(days) {
  S.pending = true;
  try {
    const st = await S.host.advance(days);
    S.stats.advances++; S.stats.days += st.days; S.stats.ms += st.ms || 0;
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
}

function applyState(st) {
  S.st = st;
  if (S.map) S.map.setState(st);
  renderHud();
  renderAlerts();
  renderAdvice();
  for (const raw of st.events || []) {
    const e = raw;
    if (e.kind === 'year') S.years.unshift(e);
    if (e.mode === 'pause') pushWindow(e);
    else toast(e.title + (e.text ? ': ' + e.text : ''), e.kind === 'command' ? 'bad' : 'info', e);
  }
  if (S.rp && ((st.rpEvents || []).length || (st.rpToasts || []).length)) S.rp.onAdvance(st, { pause: () => setRunning(false) });
  if (st.paused) setRunning(false);
  if ((st.events || []).some((e) => e.kind === 'year')) autosave(true);
  if (S.sheet && performance.now() - S.sheetAt > 900) refreshSheet();
  if (S.order && S.order.preview) { /* предпросмотр живёт до подтверждения */ }
}

function setRunning(on) {
  if (on && S.st && S.st.gameOver) on = false;
  S.running = on;
  if (!on) { S.acc = 0; S.fork = null; autosave(false); }
  renderClock();
}

function setSpeed(n) {
  S.speed = Math.max(1, Math.min(5, n));
  renderClock();
}

// ── HUD, ленты, часы ───────────────────────────────────────────────────────
function renderHud() {
  const st = S.st; if (!st) return;
  const h = st.hud;
  $('#hud-date').textContent = st.dateText;
  $('#hud-season').textContent = SEASON[st.season] || '';
  $('#hud-season').dataset.season = st.season;
  $('#hud-who').textContent = h.name + ', ' + h.age + ' · ' + h.title;
  $('#hud-gold').innerHTML = '<b>' + num(h.gold) + '</b><small class="' + (h.goldDelta < 0 ? 'bad' : 'good') + '">' + signed(h.goldDelta) + ' в мес.</small>';
  $('#hud-army').innerHTML = '<b>' + num(h.armyReady) + '</b><small>' + (h.armyMustering ? 'сбор ' + num(h.armyMustering) : 'из ' + num(h.armyTotal)) + '</small>';
  $('#hud-prestige').innerHTML = '<b>' + num(h.prestige) + '</b><small>престиж</small>';
  $('#hud-recog').innerHTML = '<b>' + (h.recognition == null ? '—' : num(h.recognition)) + '</b><small>Признание</small>';
  $('#hud').classList.toggle('is-war', !!h.atWar);
}

function renderAlerts() {
  const list = (S.st && S.st.alerts) || [];
  const box = $('#alerts');
  box.innerHTML = list.map((a) => `<button class="alert alert--${esc(a.level)}" data-act="alert" data-sheet="${esc(a.sheet)}" data-target="${esc(a.target)}" title="${esc(LEVEL_RU[a.level] || '')}"><b>${esc(a.title)}</b><span>${esc(a.text)}</span></button>`).join('');
  box.hidden = !list.length;
}

function renderAdvice() {
  const st = S.st; if (!st) return;
  const a = (st.alerts || [])[0];
  let text;
  if (S.order) text = S.order.kind === 'Siege' ? 'Тапните вражеское графство, которое осадить.' : 'Тапните графство, куда вести войско.';
  else if (a) text = a.title + ': ' + a.text;
  else if (!st.hud.atWar) text = 'Мир. Хотите войны — тап по чужому графству → «Как напасть?»';
  else text = 'Война идёт. Тап по знамени — приказы войску.';
  $('#advice-text').textContent = text;
}

function renderClock() {
  const play = $('#btn-play');
  play.innerHTML = S.running || S.fork ? '<span class="mk-i mk-i--pause"></span>' : '<span class="mk-i mk-i--play"></span>';
  play.setAttribute('aria-label', S.running ? 'Пауза' : 'Пуск');
  play.classList.toggle('is-active', S.running && !S.fork);
  $('#btn-speed').innerHTML = '<span class="mk-clock__speed">' + '<span class="mk-i mk-i--play"></span>'.repeat(S.speed) + '</span>';
  $('#btn-speed').setAttribute('aria-label', 'Скорость ' + S.speed);
  $('#btn-fork').classList.toggle('is-active', !!S.fork);
  $('#clock-reason').textContent = S.fork ? 'до развилки…' : S.running ? 'скорость ' + S.speed : 'пауза';
}

// ── Тосты ──────────────────────────────────────────────────────────────────
function toast(text, tone = 'info', ev = null) {
  const box = $('#toasts');
  const el = document.createElement('div');
  el.className = 'mk-toast toast toast--' + tone;
  el.textContent = text;
  if (ev && ev.kind === 'year') { el.dataset.act = 'open'; el.dataset.sheet = 'chronicle'; }
  else if (ev && ev.county) { el.dataset.act = 'open'; el.dataset.sheet = 'county'; el.dataset.target = ev.county; }
  else if (ev && ev.army) { el.dataset.act = 'open'; el.dataset.sheet = 'army'; el.dataset.target = ev.army; }
  box.prepend(el);
  while (box.children.length > 2) box.lastChild.remove();
  setTimeout(() => el.remove(), 3800);
}

function fatal(e) {
  S.errors.push(String(e && e.message || e));
  setRunning(false);
  toast('Ошибка симуляции: ' + (e && e.message ? e.message.split('\n')[0] : e), 'bad');
}

// ── Окна событий (автопаузы) ───────────────────────────────────────────────
function pushWindow(e) {
  S.windows.push(e);
  if (!S.winOpen) showWindow();
}

async function showWindow() {
  const e = S.windows.shift();
  const box = $('#window');
  if (!e) { S.winOpen = false; box.hidden = true; $('#scrim').hidden = !S.sheet; return; }
  S.winOpen = true;
  setRunning(false);
  let extra = '';
  let actions = '';
  let tone = '';
  switch (e.kind) {
    case 'battle':
      tone = e.won ? 'good' : 'bad';
      extra = `<table class="tbl"><tr><th></th><th>мы</th><th>враг</th></tr>
        <tr><td>Воинов</td><td>${num(e.ourMen)}</td><td>${num(e.theirMen)}</td></tr>
        <tr><td>Потери</td><td class="bad">${num(e.ourLoss)}</td><td class="bad">${num(e.theirLoss)}</td></tr></table>
        <p class="note">Шанс был ${esc(e.chance)} % — «${esc(e.forecast)}». Перевес в войне ${signed(e.score || 0)}, престиж ${signed(e.prestige || 0)}.</p>
        <ul class="factors">${(e.factors || []).map((f) => '<li>' + esc(f) + '</li>').join('')}</ul>`;
      actions = btn('Дальше', 'win-close', {}, 'primary');
      break;
    case 'war_declared': {
      const h = S.st.hud;
      extra = `<p class="note">Под знамёнами: ${num(h.armyReady)} из ${num(h.armyTotal)}. Сбор ополчения займёт 30–60 дней.</p>`;
      actions = btn('Созвать знамёна', 'raise-close', {}, 'primary') + btn('Открыть войну', 'win-open', { sheet: 'war', target: e.war }) + btn('Позже', 'win-close', {});
      break;
    }
    case 'peace':
      tone = e.won ? 'good' : '';
      actions = btn('Дальше', 'win-close', {}, 'primary');
      break;
    case 'death':
      tone = 'bad';
      if (e.gameOver) {
        actions = btn('Новая игра', 'new-game', {}, 'primary');
      } else if (e.handover) {
        extra = `<dl class="kv"><dt>Наследник</dt><dd>${esc(e.heirName)}</dd><dt>Графств в уделе</dt><dd>${num(e.counties)}</dd><dt>Казна</dt><dd>${num(e.gold)}</dd><dt>Войн</dt><dd>${num(e.wars)}</dd></dl>`;
        actions = S.rp ? btn('Принять правление', 'rp-succeed', { target: e.heir }, 'primary') : btn('Принять правление', 'win-open', { sheet: 'character', target: e.heir }, 'primary');
      } else {
        actions = btn('Дальше', 'win-close', {}, 'primary');
      }
      break;
    case 'siege_fork': {
      const q = await S.host.query('siege', { id: e.county });
      extra = `<p class="note">Осталось ≈ ${num(q.daysLeft)} дн., падёт ≈ ${esc(q.fallsOn || '')}. Гарнизон ${num(q.garrison)}, наших ${num(q.men)}.</p>`;
      actions = (q.choices || []).map((c) => btn(c.name, 'siege-choice', { county: e.county, choice: c.choice, close: 1 }, c.choice === 'Wait' ? '' : 'primary', c.ok ? c.text : c.reason, !c.ok)).join('');
      break;
    }
    case 'raid': {
      const q = await S.host.query('raid', { id: e.army });
      if (!q.error) {
        extra = `<p class="note">Цель — ${esc(q.targetName)}, ≈ ${num(q.eta)} дн.</p>`;
        actions = (q.answers || []).map((a) => a.kind === 'intercept'
          ? btn(a.text + (a.days >= 0 ? ' · ' + a.days + ' дн.' : ''), 'attack', { army: a.army, target: q.army, close: 1 }, a.inTime ? 'primary' : '', (a.inTime ? 'успеем' : 'не успеем') + ' · ' + a.chance + ' % — ' + a.forecast)
          : btn(a.text, 'raise-close', {}, '', a.reason, !a.ok)).join('');
        if (q.danegeld) actions += btn('Откупиться: ' + num(q.danegeld.cost) + ' зол.', 'danegeld', { raider: q.danegeld.raider, close: 1 }, '', q.danegeld.ok ? 'перемирие на ' + q.danegeld.truceYears + ' г.' : q.danegeld.reason, !q.danegeld.ok);
      }
      actions += btn('Дальше', 'win-close', {});
      break;
    }
    case 'enemy_near':
      actions = btn('Показать', 'win-show', { county: e.county, army: e.army }, 'primary') + btn('Дальше', 'win-close', {});
      break;
    case 'supply_red':
      actions = btn('К войску', 'win-open', { sheet: 'army', target: e.army }, 'primary') + btn('Дальше', 'win-close', {});
      break;
    case 'intro':
      actions = btn('Начать правление', S.rp ? 'rp-intro' : 'win-close', {}, 'primary');
      break;
    default:
      actions = btn('Дальше', 'win-close', {}, 'primary');
  }
  box.className = 'window mk-sheet' + (tone ? ' window--' + tone : '');
  box.innerHTML = `<div class="window__kicker">${esc(e.date || (S.st && S.st.dateText) || '')}</div>
    <h2 class="window__title">${esc(e.title)}</h2>
    <p class="mk-illum window__text" data-style="insular" data-lines="3">${esc(e.text || '')}</p>
    ${extra}<div class="window__actions">${actions}</div>`;
  box.dataset.kind = e.kind;
  box.hidden = false;
  $('#scrim').hidden = false;
  if (window.MKInitials && window.MKInitials.render) { try { window.MKInitials.render(box); } catch (err) { /* буквица — украшение */ } }
}

function closeWindow() { showWindow(); }

function btn(label, act, data, kind = '', reason = '', disabled = false) {
  const attrs = Object.entries(data || {}).map(([k, v]) => ` data-${k}="${esc(v)}"`).join('');
  const cls = 'mk-btn mk-btn--block ' + (kind === 'primary' ? 'mk-btn--primary' : kind === 'danger' ? 'mk-btn--danger' : 'mk-btn--secondary');
  return `<button class="${cls}" data-act="${act}"${attrs}${disabled ? ' disabled' : ''}><span class="btn__label">${esc(label)}${reason ? `<span class="mk-btn__reason">${esc(reason)}</span>` : ''}</span></button>`;
}

// ── Листы ─────────────────────────────────────────────────────────────────
async function openSheet(kind, target) {
  S.sheet = { kind, target };
  if (S.map) {
    S.map.selCounty = kind === 'county' ? target : S.map.selCounty;
    S.map.selArmy = kind === 'army' ? target : null;
    S.map.dirty = true;
  }
  await refreshSheet(true);
}

function closeSheet() {
  S.sheet = null;
  $('#sheet').hidden = true;
  $('#scrim').hidden = !S.winOpen;
  if (S.map) { S.map.selCounty = null; if (!S.order) S.map.selArmy = null; S.map.dirty = true; }
}

async function refreshSheet(reset) {
  if (!S.sheet) return;
  S.sheetAt = performance.now();
  const { kind, target } = S.sheet;
  const el = $('#sheet');
  let html;
  try {
    html = await SHEETS[kind](target);
  } catch (e) {
    html = { title: 'Ошибка', body: '<p>' + esc(e.message) + '</p>' };
  }
  if (!S.sheet || S.sheet.kind !== kind || S.sheet.target !== target) return;
  const body = $('#sheet-body');
  const top = reset ? 0 : body.scrollTop;
  $('#sheet-title').textContent = html.title;
  $('#sheet-sub').textContent = html.sub || '';
  body.innerHTML = html.body;
  body.scrollTop = top;
  el.dataset.kind = kind;
  el.hidden = false;
  $('#scrim').hidden = false;
}

const row = (k, v) => `<dt>${esc(k)}</dt><dd>${v}</dd>`;
const section = (t, inner) => `<section class="sec"><h3 class="sec__title">${esc(t)}</h3>${inner}</section>`;
const link = (text, sheet, target) => `<button class="lnk" data-act="open" data-sheet="${esc(sheet)}" data-target="${esc(target)}">${esc(text)}</button>`;

const SHEETS = {
  // S2 Графство
  async county(id) {
    const q = await S.host.query('county', { id });
    const st = S.st;
    const cs = st.map.counties.find((c) => c.id === id) || {};
    let body = `<dl class="kv">${row('Держатель', link(q.holderName || '—', 'character', q.holder))}${row('Держава', esc(q.realmName))}${row('Местность', esc(q.terrain))}
      ${row('Обжитость', num(q.development) + (q.devProgress != null ? ' <small>(' + pct(q.devProgress * 100) + ' к следующей)</small>' : ''))}${row('Контроль', pct(q.control))}
      ${row('Доход', (q.income != null ? Number(q.income).toLocaleString('ru-RU') : '—') + ' зол./мес')}${row('Укрепления', num(q.fort) + ' · гарнизон ' + num(q.garrison))}
      ${row('Ополчение', num(q.levy))}${row('Прокорм', num(q.supply) + ' воинов')}</dl>`;
    if (q.holdings && q.holdings.length) body += section('Держания', '<ul class="list">' + q.holdings.map((h) => `<li>${esc(h.kind)} <small>ур. ${h.level} · налог ${Number(h.tax).toLocaleString('ru-RU')}</small></li>`).join('') + '</ul>');
    if (cs.siege) {
      const sq = await S.host.query('siege', { id });
      let inner = `<div class="mk-meter"><div class="mk-meter__bar"><div class="mk-meter__fill" style="--v:${Math.round(sq.progress * 100)}%"></div></div><div class="mk-meter__legend"><span>${esc(sq.besieger)}</span><span>${pct(sq.progress * 100)}</span></div></div>`;
      if (sq.daysLeft != null) inner += `<p class="note">Падёт ≈ ${esc(sq.fallsOn)} (через ${num(sq.daysLeft)} дн.). Осаждающих: ${num(sq.men)}.</p>`;
      if (sq.mine && sq.choices) inner += sq.choices.map((c) => btn(c.name, 'siege-choice', { county: id, choice: c.choice }, c.choice === 'Assault' ? 'primary' : '', c.ok ? c.text : c.reason, !c.ok)).join('');
      body += section(sq.fork ? 'Развилка осады' : 'Осада', inner);
    }
    if (q.armies && q.armies.length) body += section('Войска здесь', '<ul class="list">' + q.armies.map((a) => `<li>${link((a.owner || a.ownerName || 'Войско') + ' — ' + num(a.men), 'army', a.id)}</li>`).join('') + '</ul>');
    if (!q.mine && q.declare) {
      let inner = '';
      const ok = q.declare.filter((d) => d.ok);
      for (const d of ok) inner += btn('Объявить войну: ' + d.cbName, 'declare', { cb: d.cb, target: d.target }, 'primary', `цель — ${d.targetName}; противник — ${d.defender || ''}; престиж −${num(d.prestigeCost)}${d.pietyCost ? ', благочестие −' + num(d.pietyCost) : ''}`);
      if (q.claim) {
        const c = q.claim;
        if (c.has) inner += `<p class="note good">Притязание на ${esc(q.name)} готово.</p>`;
        else if (c.daysLeft != null) inner += `<p class="note">Притязание готовится: будет ${esc(c.readyOn)} (через ${num(c.daysLeft)} дн.).</p>`;
        else inner += btn(`Готовить притязание — ${c.months} мес., ${num(c.cost)} зол. за ранг`, 'claim', { title: c.title }, ok.length ? '' : 'primary', c.ok ? 'законный повод к войне за это графство' : c.reason, !c.ok);
      }
      inner += '<details class="why"><summary>Почему нельзя иначе</summary><ul class="list">' + q.declare.filter((d) => !d.ok).map((d) => `<li><b>${esc(d.cbName)}</b>: ${esc(d.reason)}</li>`).join('') + '</ul></details>';
      body += section('Как напасть?', inner);
    }
    return { title: q.name, sub: q.mine ? (cs.domain ? 'наш удел' : 'наша держава') : esc(q.realmName), body };
  },

  // S7 Войско
  async army(id) {
    const q = await S.host.query('army', { id });
    if (q.error) return { title: 'Войско', body: '<p>Войска больше нет.</p>' };
    const mine = q.rel === 'mine';
    let body = `<dl class="kv">${row('Владелец', link(q.ownerName, 'character', q.owner))}${row('Где', link(q.locName, 'county', q.loc))}${row('Состояние', esc(q.state) + (q.dest ? ' → ' + esc(q.destName || q.dest) + (q.eta != null ? ', ≈ ' + q.eta + ' дн.' : '') : ''))}
      ${row('Воинов', num(q.men))}${row('Полководец', esc(q.commander || '—') + (q.martial != null ? ' <small>(военное дело ' + q.martial + ')</small>' : ''))}
      ${row('Снабжение', `<span class="dot dot--${esc(q.supplyColor)}"></span>${esc(SUPPLY_RU[q.supplyColor] || q.supplyColor)} <small>(прокорм ${num(q.supplyLimit)})</small>`)}</dl>`;
    const comp = [['Ополчение', q.levy], ['Копейщики', q.spearmen], ['Тяжёлая пехота', q.heavyInfantry], ['Лучники', q.archers], ['Лёгкая конница', q.lightCavalry], ['Тяжёлая конница', q.heavyCavalry], ['Осадные машины', q.siegeEngines]].filter(([, v]) => v);
    body += section('Состав', '<ul class="list">' + comp.map(([k, v]) => `<li>${esc(k)} <small>${num(v)}</small></li>`).join('') + '</ul>');
    if (mine) {
      const mustering = (S.st.map.armies.find((a) => a.id === id) || {}).state === 'Mustering';
      let orders = '<div class="grid2">' + btn('Идти', 'order', { army: id, kind: 'Move' }, 'primary', mustering ? 'войско ещё собирается' : 'тап по графству на карте', mustering) + btn('Осадить', 'order', { army: id, kind: 'Siege' }, '', 'выбрать крепость на карте', mustering) + '</div>';
      if (q.siegeTargets && q.siegeTargets.length) orders += '<h4 class="sub">Осадить</h4>' + q.siegeTargets.slice(0, 4).map((t) => btn(t.name, 'siege-at', { army: id, county: t.id }, '', `${t.days} дн. пути · укрепления ${t.fort} · гарнизон ${num(t.garrison)}`, mustering)).join('');
      if (q.enemies && q.enemies.length) orders += '<h4 class="sub">Атаковать</h4>' + q.enemies.slice(0, 4).map((en) => btn(`${en.owner}: ${num(en.men)} в ${en.locName}`, 'attack', { army: id, target: en.id }, en.chance >= 60 ? 'primary' : '', `шанс ${en.chance} % — ${en.forecast} · ${en.days} дн.`, mustering)).join('');
      orders += btn('Распустить', 'disband', { army: id }, 'danger', 'воины вернутся по домам');
      body += section('Приказы', orders);
    } else {
      const myArmies = S.st.map.armies.filter((a) => a.rel === 'mine' && a.state !== 'Mustering');
      if (q.rel === 'enemy' && myArmies.length) {
        let inner = '';
        for (const m of myArmies.slice(0, 3)) {
          const f = await S.host.forecast('battle', { army: m.id, target: id });
          inner += btn(`Наше войско из ${countyName(m.loc)} (${num(m.men)})`, 'attack', { army: m.id, target: id }, f.chance >= 60 ? 'primary' : '', f.error ? '' : `шанс ${f.chance} % — ${f.forecast}`);
        }
        body += section('Атаковать', inner);
      }
    }
    return { title: mine ? 'Наше войско' : 'Войско: ' + q.ownerName, sub: num(q.men) + ' воинов', body };
  },

  // Войско (пояс): все наши войска и сбор знамён
  async armies() {
    const t = await S.host.query('treasury', {});
    const mine = S.st.map.armies.filter((a) => a.rel === 'mine');
    let body = mine.length ? '<ul class="list">' + mine.map((a) => `<li>${link(countyName(a.loc) + ' — ' + num(a.men), 'army', a.id)} <small>${esc(a.stateText)}${a.readyIn ? ', готово через ' + a.readyIn + ' дн.' : ''}</small></li>`).join('') + '</ul>' : '<p class="note">Войско распущено по домам.</p>';
    body += `<dl class="kv">${row('Полная сила', num(t.fullStrength))}${row('Дружина', num(t.menAtArms))}${row('Уделов', t.domainCounties + ' из ' + t.domainLimit)}</dl>`;
    body += btn('Созвать знамёна', 'raise', {}, 'primary', t.canRaise ? 'сбор 30–60 дней, содержание войска в поле дорого' : t.raiseReason, !t.canRaise);
    const wars = S.st.map.wars.filter((w) => w.mine);
    if (wars.length) body += section('Войны', '<ul class="list">' + wars.map((w) => `<li>${link(w.attacker + ' против ' + w.defender, 'war', w.id)} <small>${esc(w.cb)}${w.score != null ? ', перевес ' + signed(w.score) + ' %' : ''}</small></li>`).join('') + '</ul>');
    return { title: 'Войско', sub: num(S.st.hud.armyReady) + ' под знамёнами', body };
  },

  // S8 Война
  async war(id) {
    const q = await S.host.query('war', { id });
    if (q.error) return { title: 'Война', body: '<p>Эта война окончена.</p>' };
    const score = Number(q.score || 0);
    const pos = (v) => 50 + Math.max(-100, Math.min(100, v)) / 2;
    let body = `<p class="lead">${esc(q.attacker)} против ${esc(q.defender)} — <i>${esc(q.cb)}</i>. Цель: ${esc(q.target)}. Началась ${esc(q.started)}, идёт ${num(q.months)} мес.</p>
      <div class="mk-meter war-meter"><div class="mk-meter__bar"><div class="mk-meter__fill" style="--v:${pos(score)}%;background:${score >= 0 ? 'var(--accent-positive)' : 'var(--accent-primary)'}"></div>
      <div class="mk-meter__mark" style="left:${pos(q.scoreOffer)}%"></div><div class="mk-meter__mark" style="left:50%"></div></div>
      <div class="mk-meter__legend"><span>−100</span><span>перевес ${signed(score)} %</span><span>+100</span></div></div>
      <p class="note">Требовать цель войны можно с перевесом ${num(q.scoreOffer)} %, навязать силой — с ${num(q.scoreEnforce)} %.</p>`;
    body += section('Из чего перевес', '<table class="tbl"><tr><th></th><th>мы</th><th>враг</th></tr>' + q.parts.map((p) => `<tr><td>${esc(p.name)}</td><td class="good">${Number(p.ours).toLocaleString('ru-RU')}</td><td class="bad">${Number(p.theirs).toLocaleString('ru-RU')}</td></tr>`).join('') + '</table>');
    if (q.occupied && q.occupied.length) body += section('Занятые графства', '<ul class="list">' + q.occupied.map((o) => `<li>${esc(o.name || o)}${o.by ? ' <small>' + esc(o.by) + '</small>' : ''}</li>`).join('') + '</ul>');
    if (q.armies && q.armies.length) body += section('Войска', '<ul class="list">' + q.armies.map((a) => `<li class="${a.ours ? 'good' : 'bad'}">${link(a.owner + ' — ' + num(a.men), 'army', a.id)} <small>${esc(a.loc)}</small></li>`).join('') + '</ul>');
    if (q.peace && q.peace.length) body += section('Мир', q.peace.map((p) => btn(p.text, 'peace', { war: id, kind: p.kind }, p.kind === 'Demand' ? 'primary' : p.kind === 'Concede' ? 'danger' : '', p.ok ? '' : p.reason, !p.ok)).join(''));
    if (q.danegeld && q.danegeld.ok) body += btn('Откупиться: ' + num(q.danegeld.cost) + ' зол.', 'danegeld', { raider: q.danegeld.raider }, '', 'перемирие на ' + q.danegeld.truceYears + ' г.');
    return { title: 'Война', sub: q.cb, body };
  },

  // S9 Персонаж
  async character(id) {
    const q = await S.host.query('character', id ? { id } : {});
    if (q.error) return { title: 'Персонаж', body: '<p>Нет сведений.</p>' };
    let body = `<dl class="kv">${row('Возраст', q.alive ? num(q.age) : '†')}${row('Родился', num(q.born))}${row('Титул', esc(q.title || '—'))}${row('Здоровье', esc(q.health))}
      ${q.liegeName ? row('Сюзерен', link(q.liegeName, 'character', q.liege)) : ''}${q.prisoner ? row('Плен', 'в плену') : ''}</dl>`;
    body += section('Умения', '<div class="skills">' + q.skills.map((s) => `<div class="skill"><b>${num(s.value)}</b><small>${esc(s.name)}</small></div>`).join('') + '</div>');
    if (q.heir) body += section('Наследник', `<p>${link(q.heir.name, 'character', q.heir.id)} <small>получит титулов: ${q.heir.titles}</small></p>`);
    if (q.family && q.family.length) body += section('Семья', '<ul class="list">' + q.family.map((f) => `<li>${esc(f.role)}: ${link(f.name, 'character', f.id)} <small>${f.alive ? num(f.age) + ' лет' : '† ' + num(f.age)}</small></li>`).join('') + '</ul>');
    if (q.titles && q.titles.length) body += section('Титулы', '<ul class="list">' + q.titles.map((t) => `<li>${t.tier === 1 ? link(t.name, 'county', t.id) : esc(t.name)}</li>`).join('') + '</ul>');
    return { title: q.name + (q.player ? ' (вы)' : ''), sub: q.title || '', body };
  },

  // Держава (пояс)
  async realm() {
    const [q, t] = await Promise.all([S.host.query('realm', {}), S.host.query('treasury', {})]);
    let body = `<dl class="kv">${row('Правитель', link(q.ruler, 'character', S.st.player))}${row('Графств', num(q.counties) + ' <small>(в уделе ' + num(q.domain) + ')</small>')}
      ${row('Казна', num(t.gold) + ' зол. <small>' + signed(t.net) + '/мес</small>')}${row('Престиж', num(t.prestige))}${row('Благочестие', num(t.piety))}</dl>`;
    body += section('Казна за месяц', '<table class="tbl">' + t.income.map((l) => `<tr><td>${esc(l.name)}</td><td class="good">+${Number(l.value).toLocaleString('ru-RU')}</td></tr>`).join('') + t.expenses.filter((l) => l.value).map((l) => `<tr><td>${esc(l.name)}</td><td class="bad">−${Number(l.value).toLocaleString('ru-RU')}</td></tr>`).join('') + `<tr><th>Итого</th><th>${signed(t.net)}</th></tr></table>`);
    body += section('Уговор с вассалами', '<div class="chips">' + [['Balance', 'Равновесие'], ['Treasury', 'Казна'], ['Banners', 'Знамёна']].map(([k, n]) => `<button class="mk-chip${t.contract === k ? ' is-selected' : ''}" data-act="tax" data-level="${k}"><span>${n}</span></button>`).join('') + '</div><p class="note">Казна — больше налога, меньше ополчения; Знамёна — наоборот.</p>');
    if (q.vassals && q.vassals.length) body += section('Вассалы', '<ul class="list">' + q.vassals.map((v) => `<li>${link(v.name, 'character', v.id)} <small>${esc(v.title)} · графств ${v.counties}</small></li>`).join('') + '</ul>');
    if (q.grants && q.grants.length) {
      body += section('Пожаловать графство', q.grants.slice(0, 4).map((g) => `<details class="why"><summary>${esc(g.titleName)}</summary>${g.to.slice(0, 4).map((r) => btn(r.name + ', ' + r.age, 'grant', { title: g.title, to: r.id }, '', (r.landed ? 'уже с землёй' : 'безземельный') + ' · хозяйство ' + r.stewardship)).join('')}</details>`).join(''));
    }
    return { title: 'Держава', sub: q.realm, body };
  },

  async treasury() { return SHEETS.realm(); },
  async levy() { return SHEETS.armies(); },
  async siege(id) { return SHEETS.county(id); },
  async raid(id) {
    const q = await S.host.query('raid', { id });
    if (q.error) return { title: 'Набег', body: '<p>Ватага ушла.</p>' };
    let body = `<p class="lead">Ватага ${esc(q.raiderName)} — ${num(q.men)} воинов — идёт на ${esc(q.targetName)}, будет ≈ через ${num(q.eta)} дн.</p>`;
    body += (q.answers || []).map((a) => a.kind === 'intercept'
      ? btn(a.text, 'attack', { army: a.army, target: q.army }, a.inTime ? 'primary' : '', (a.inTime ? 'успеем' : 'не успеем') + ' · ' + a.chance + ' %')
      : btn(a.text, 'raise', {}, '', a.reason, !a.ok)).join('');
    if (q.danegeld) body += btn('Откупиться: ' + num(q.danegeld.cost) + ' зол.', 'danegeld', { raider: q.danegeld.raider }, '', q.danegeld.ok ? '' : q.danegeld.reason, !q.danegeld.ok);
    return { title: 'Набег', sub: q.raiderName, body };
  },

  // Двор (пояс): правитель и семья
  async court() { return SHEETS.character(''); },

  // S17 Летопись и итоги года
  async chronicle(all) {
    const q = await S.host.query('chronicle', { all: all === 'all' });
    let body = '';
    const y = S.years[0];
    if (y) {
      body += `<section class="year mk-sheet"><h3 class="sec__title">${esc(y.title)}</h3><dl class="kv">${row('Казна', num(y.gold) + ' <small>' + signed(y.goldDelta) + ' за год</small>')}${row('Графств в уделе', num(y.counties))}${row('В державе', num(y.realm))}${row('Обжитость', num(y.development))}${row('Войско', num(y.army))}</dl>${(y.events || []).length ? '<ul class="list">' + y.events.map((t) => '<li>' + esc(t) + '</li>').join('') + '</ul>' : ''}</section>`;
    }
    if (S.rp) body += '<button class="mk-btn mk-btn--gilded mk-btn--block" data-act="rp-annals"><span class="mk-i mk-i--quill mk-i--16"></span>Книга рода: анналы, правители, памятные дела</button>';
    body += `<div class="chips"><button class="mk-chip${all === 'all' ? '' : ' is-selected'}" data-act="open" data-sheet="chronicle" data-target=""><span>Наш род</span></button><button class="mk-chip${all === 'all' ? ' is-selected' : ''}" data-act="open" data-sheet="chronicle" data-target="all"><span>Все земли</span></button></div>`;
    let lastYear = null;
    body += '<div class="chron">';
    for (const e of q.entries || []) {
      if (e.year !== lastYear) { body += `<h4 class="chron__year">${e.year}</h4>`; lastYear = e.year; }
      body += `<p class="chron__e chron__e--${esc(e.kind)}"><small>${esc(e.date)}</small> ${esc(e.text)}</p>`;
    }
    body += '</div>';
    if (!(q.entries || []).length) body += '<p class="note">Летопись пока пуста.</p>';
    return { title: 'Летопись', sub: S.st.dateText, body };
  },

  // S18 Настройки
  async settings() {
    const q = await S.host.query('settings', {});
    let body = section('Автопауза', '<table class="tbl tbl--set">' + AUTO_KINDS.map(([k, n]) => `<tr><td>${esc(n)}</td><td><div class="seg">${[['pause', 'Пауза'], ['toast', 'Весть'], ['off', 'Нет']].map(([m, mn]) => `<button class="seg__b${q[k] === m ? ' is-on' : ''}" data-act="auto" data-k="${k}" data-m="${m}">${mn}</button>`).join('')}</div></td></tr>`).join('') + '</table>');
    body += section('Партия', `<p class="note">Сценарий Уэссекс 867 · зерно ${esc(S.opts && S.opts.seed)} · ${S.opts && S.opts.mode === 'free' ? 'вольная история' : 'летопись'} · ${S.opts && S.opts.difficulty === 'warlord' ? 'военачальник' : 'летописец'}. Хеш мира ${esc(S.st.hash)}.</p>`
      + btn('Сохранить сейчас', 'save', {}, 'primary') + btn('Вернуться к сохранению', 'load', {}) + btn('Новая игра', 'new-game', {}, 'danger'));
    body += section('Скорость', '<p class="note">1 — секунда на день, 5 — двадцать дней в секунду. Клавиши: пробел — пауза, 1–5 — скорость. Дни не пропускаются: если устройство не успевает, время просто идёт медленнее.</p>');
    return { title: 'Настройки', sub: '', body };
  },
};

function countyName(id) {
  const c = S.static && S.static.counties.find((x) => x.id === id);
  return c ? c.name.replace(/\s*\(.*\)\s*$/, '') : id;
}

// ── Приказы ────────────────────────────────────────────────────────────────
async function submit(cmd, okText) {
  const r = await S.host.submit(cmd);
  if (r.status === 'rejected') { toast(r.reason || 'Сейчас нельзя', 'bad'); return false; }
  toast(okText || 'Приказ отдан', 'good');
  return true;
}

function enterOrder(army, kind) {
  S.order = { army, kind, county: null };
  closeSheet();
  S.map.selArmy = army;
  S.map.preview = null;
  S.map.hint = kind === 'Siege' ? 'Какую крепость осадить?' : 'Куда идти? Тапните графство';
  $('#orderbar').hidden = false;
  $('#order-text').textContent = kind === 'Siege' ? 'Осада: выберите вражеское графство.' : 'Поход: выберите графство на карте.';
  $('#order-confirm').disabled = true;
  renderAdvice();
}

function exitOrder() {
  S.order = null;
  if (S.map) { S.map.preview = null; S.map.hint = null; S.map.selArmy = null; S.map.dirty = true; }
  $('#orderbar').hidden = true;
  renderAdvice();
}

async function previewOrder(county) {
  const o = S.order;
  const q = await S.host.query('path', { army: o.army, county });
  if (!S.order) return;
  if (!q.ok) { toast(q.reason || 'Туда не пройти', 'bad'); return; }
  o.county = county;
  const worst = q.path.some((p) => p.supply === 'red') ? 'red' : q.path.some((p) => p.supply === 'yellow') ? 'yellow' : 'green';
  S.map.preview = { army: o.army, path: q.path, label: q.days + ' дн.' };
  S.map.hint = null;
  S.map.dirty = true;
  const enemies = (q.enemies || []).map((e) => `${e.owner} ${num(e.men)} (${e.chance} %)`).join(', ');
  $('#order-text').innerHTML = `<b>${o.kind === 'Siege' ? 'Осадить' : 'Идти в'} ${esc(q.toName)}</b>: ${q.days} дн. · снабжение <span class="dot dot--${worst}"></span>${SUPPLY_RU[worst]}${enemies ? '<br><small>На пути: ' + esc(enemies) + '</small>' : ''}`;
  $('#order-confirm').disabled = false;
}

async function confirmOrder() {
  const o = S.order; if (!o || !o.county) return;
  const ok = await submit({ kind: 'move_army', army: o.army, order: o.kind, county: o.county }, o.kind === 'Siege' ? 'Войско выступило на осаду' : 'Войско выступило');
  if (ok) exitOrder();
}

// ── Ввод ───────────────────────────────────────────────────────────────────
function onTap({ army, county }) {
  if (S.winOpen) return;
  if (S.order) { if (county) previewOrder(county); return; }
  if (army) { openSheet('army', army); return; }
  if (county) openSheet('county', county);
}

const ACT = {
  async open(d) { if (d.sheet === 'character' && await openCharacterSheet(d.target || '')) return; await openSheet(d.sheet, d.target || ''); },
  async alert(d) { await openSheet(d.sheet, d.target || ''); },
  async belt(d) {
    if (S.sheet && S.sheet.kind === d.sheet) { closeSheet(); return; }
    if (d.sheet === 'court' && await openCharacterSheet('')) return;
    await openSheet(d.sheet, '');
  },
  async 'rp-me'() { if (!(await openCharacterSheet(''))) await openSheet('court', ''); },
  async 'rp-intro'() { closeWindow(); if (S.rp) await S.rp.openIntro({ onDone: refreshRpHud }); },
  async 'rp-succeed'(d) {
    closeWindow();
    if (S.rp && await S.rp.openWhoNow({ onDone: refreshRpHud })) return;
    await openSheet('character', d.target || '');
  },
  async 'rp-annals'() { closeSheet(); if (S.rp) await S.rp.openAnnals(); },
  'close-sheet'() { closeSheet(); },
  'win-close'() { closeWindow(); },
  async 'win-open'(d) { closeWindow(); await openSheet(d.sheet, d.target || ''); },
  'win-show'(d) { closeWindow(); if (d.county) { S.map.centerOn(d.county); S.map.selCounty = d.county; } },
  async 'raise-close'() { closeWindow(); await submit({ kind: 'raise_army' }, 'Знамёна созваны: сбор 30–60 дней'); },
  async raise() { await submit({ kind: 'raise_army' }, 'Знамёна созваны: сбор 30–60 дней'); refreshSheet(); },
  async claim(d) { if (await submit({ kind: 'prepare_claim', title: d.title }, 'Писцы готовят притязание')) refreshSheet(); },
  async declare(d) {
    if (!confirm2('Объявить войну? Отступить без потерь будет нельзя.')) return;
    if (await submit({ kind: 'declare_war', cb: d.cb, target: d.target }, 'Война объявлена — созовите знамёна')) closeSheet();
  },
  order(d) { enterOrder(d.army, d.kind); },
  async 'siege-at'(d) { if (await submit({ kind: 'move_army', army: d.army, order: 'Siege', county: d.county }, 'Войско выступило на осаду')) closeSheet(); },
  async attack(d) { if (d.close) closeWindow(); if (await submit({ kind: 'move_army', army: d.army, order: 'Attack', target: d.target }, 'Войско идёт в атаку')) closeSheet(); },
  async disband(d) { if (!confirm2('Распустить войско по домам?')) return; if (await submit({ kind: 'disband_army', army: d.army }, 'Войско распущено')) closeSheet(); },
  async 'siege-choice'(d) { if (d.close) closeWindow(); await submit({ kind: 'siege_decision', county: d.county, choice: d.choice }, 'Решение принято'); refreshSheet(); },
  async peace(d) { await submit({ kind: 'offer_peace', war: d.war, peace: d.kind }, 'Послы отправлены'); refreshSheet(); },
  async danegeld(d) { if (d.close) closeWindow(); await submit({ kind: 'pay_danegeld', raider: d.raider }, 'Откуп уплачен'); refreshSheet(); },
  async tax(d) { await submit({ kind: 'set_tax_level', level: d.level }, 'Уговор изменён'); refreshSheet(); },
  async grant(d) { if (await submit({ kind: 'grant_title', title: d.title, recipient: d.to }, 'Графство пожаловано')) refreshSheet(); },
  async auto(d) {
    const s = await S.host.configure({ [d.k]: d.m });
    localStorage.setItem(SET_KEY, JSON.stringify(s));
    refreshSheet();
  },
  async save() { await autosave(true); toast('Сохранено: ' + S.st.dateText, 'good'); },
  async load() { closeSheet(); await continueSaved(); },
  'new-game'() { if (S.st && !S.st.gameOver && !confirm2('Начать заново? Текущая партия останется в сохранении до первого автосохранения.')) return; location.reload(); },
  'order-cancel'() { exitOrder(); },
  async 'order-confirm'() { await confirmOrder(); },
  play() { if (S.fork) { S.fork = null; setRunning(false); return; } setRunning(!S.running); },
  speed() { setSpeed(S.speed >= 5 ? 1 : S.speed + 1); if (!S.running) setRunning(true); },
  fork() { if (S.fork) { S.fork = null; setRunning(false); return; } S.fork = { days: 0, limit: 730 }; S.running = false; renderClock(); },
  fit() { const mine = S.st.map.counties.filter((c) => c.mine).map((c) => c.id); S.map.fit(mine); },
  start() { startNew().catch(startError); },
  continue() { continueSaved().catch(startError); },
};

function confirm2(text) { return window.__mkAutoConfirm ? true : window.confirm(text); }
function startError(e) { $('#start-status').textContent = 'Ошибка: ' + e.message; console.error(e); }

async function autosave(force) {
  if (!S.st || !S.host) return;
  const now = performance.now();
  if (!force && now - S.lastSave < 20000) return;
  S.lastSave = now;
  try { localStorage.setItem(SAVE_KEY, await S.host.save()); } catch (e) { /* квота/приватный режим — не мешаем игре */ }
}

function bindUi() {
  document.addEventListener('click', async (e) => {
    const el = e.target.closest('[data-act]');
    if (!el || el.disabled) return;
    const f = ACT[el.dataset.act];
    if (!f) return;
    e.preventDefault();
    try { await f({ ...el.dataset }); } catch (err) { fatal(err); }
  });
  $('#scrim').addEventListener('click', () => { if (!S.winOpen) closeSheet(); });
  document.addEventListener('keydown', (e) => {
    if (!S.st || e.target.closest('input, textarea')) return;
    if (e.code === 'Space') { e.preventDefault(); if (!S.winOpen) ACT.play(); }
    else if (/^Digit[1-5]$/.test(e.code)) { setSpeed(Number(e.code.slice(5))); }
    else if (e.code === 'Escape') { if (S.order) exitOrder(); else if (S.sheet) closeSheet(); }
  });
  document.addEventListener('visibilitychange', () => { if (document.hidden) autosave(true); });
  requestAnimationFrame(frame);
}

main().catch((e) => console.error(e));
