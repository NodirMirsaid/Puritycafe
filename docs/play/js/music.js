// Музыка: живые записи под открытыми лицензиями (docs/play/audio/music/tracks.json, откуда — docs/dev/music-open.md).
// Синтезатор прототипа убран: здесь только проигрыватель с двумя «деками» и плавной сменой (2,5 с).
//
// Что связано с игрой (только чтение состояния; игра без звука идёт как прежде):
//   • традиция — «по державе» (культура правителя: Уэссекс → английская) или выбранная вручную в «Ещё»;
//   • настроение: «Мир» (карта, мир), «Война» (моя держава воюет, враг в моих землях — с выдержкой 30 с после конца),
//     «Битва» (окно сражения, пока не закрыт отчёт), «Скорбь» (смерть правителя), «Торжество» (победа, мир с победой,
//     восшествие наследника после смерти);
//   • «Мир»: пьеса → тишина 8–25 с → следующая; «Война» и «Битва» — пьесы друг за другом с перекрёстным переходом;
//   • при открытой Вести музыка на −6 дБ.
// Звук включается только после касания (правила автозапуска), в фоне — пауза; после звонка на iOS — снова касанием.
// Аудио не кладётся в кеш Service Worker (sw.js пропускает audio/): файл берётся, когда нужен, и живёт в кеше браузера.
// Отладка: MK.music.stats(), MK.music.audition('peace' | 'war' | …, 'scottish').

const KEY = 'mk.play.audio.v2';
const OLD_KEY = 'mk.play.audio.v1'; // прошлая версия (синтезатор): берём из неё «музыка вкл/выкл» и громкость
const DEF = { music: true, vol: 0.7, trad: 'auto' };
const BASE = new URL('../audio/music/', import.meta.url);
export const TRAD_IDS = ['english', 'scottish', 'irish', 'italian', 'byzantine'];
export const TRAD_RU = { english: 'Английская', scottish: 'Шотландская', irish: 'Ирландская', italian: 'Итальянская', byzantine: 'Византийская', church: 'Латинский распев' };
export const MOODS = ['peace', 'war', 'battle', 'death', 'great'];
export const MOOD_RU = { peace: 'Мир', war: 'Война', battle: 'Битва', death: 'Скорбь', great: 'Торжество' };
// с кем традиция делит подборку и с каким весом (своя запись — вес 1): латинский распев звучал по всему Западу
// (в Англии IX века это и есть самая точная музыка), гэльские Шотландия и Ирландия близки друг другу.
// Византия ни с кем не смешивается: без своей записи её скорбь звучит её же распевом, а не латинским
const TRAD_MIX = {
  english: { church: 0.5, scottish: 0.25, irish: 0.25 },
  scottish: { irish: 0.45, church: 0.3, english: 0.15 },
  irish: { scottish: 0.45, church: 0.3, english: 0.15 },
  italian: { church: 0.5, english: 0.15 },
  byzantine: {},
};
const MOOD_FALLBACK = { peace: [], war: ['battle', 'peace'], battle: ['war', 'peace'], death: ['peace'], great: ['peace'] };
const XF = 2.5; // перекрёстный переход, с
const GAP = { peace: [8, 25], war: [1, 3], battle: [0, 0.5], death: [0, 0], great: [0, 0] };
const CONT = { war: true, battle: true }; // пьесы подряд, с перекрёстным переходом в конце
const HOLD_WAR = 30; // с после конца войны (или угрозы), прежде чем вернуться к «Миру»

export const CULTURE_TRADITION = {
  anglo_saxon: 'english', english: 'english', anglo_danish: 'english', norse_danish: 'english', norwegian: 'english', danish: 'english', swedish: 'english', frankish: 'english', norman: 'english', saxon: 'english',
  irish: 'irish', welsh: 'irish', cornish: 'irish', breton: 'irish', norse_gaelic: 'irish',
  pictish_gaelic: 'scottish', gaelic: 'scottish', scottish: 'scottish', pictish: 'scottish', cumbric: 'scottish',
  italian: 'italian', lombard: 'italian', tuscan: 'italian', sicilian: 'italian', venetian: 'italian', sardinian: 'italian',
  greek: 'byzantine', bulgarian: 'byzantine', serbian: 'byzantine', armenian: 'byzantine', georgian: 'byzantine',
};
export const traditionOf = (culture) => CULTURE_TRADITION[String(culture || '').toLowerCase()] || 'english';

const wall = () => performance.now() / 1000;
const rand = (a, b) => a + Math.random() * (b - a);

function loadPrefs() {
  try {
    const v2 = localStorage.getItem(KEY);
    if (v2) return { ...DEF, ...JSON.parse(v2) };
    const v1 = JSON.parse(localStorage.getItem(OLD_KEY) || 'null');
    if (v1) return { ...DEF, music: v1.music !== false, vol: typeof v1.vol === 'number' ? v1.vol : DEF.vol };
  } catch (e) { /* приватный режим */ }
  return { ...DEF };
}

// беззвучный WAV на 0,1 с — им «разблокируем» обе деки внутри первого касания (iOS разрешает потом менять src без касания)
function silentUrl() {
  const n = 4410, b = new ArrayBuffer(44 + n * 2), v = new DataView(b);
  const w = (o, s) => { for (let i = 0; i < s.length; i++) v.setUint8(o + i, s.charCodeAt(i)); };
  w(0, 'RIFF'); v.setUint32(4, 36 + n * 2, true); w(8, 'WAVEfmt '); v.setUint32(16, 16, true); v.setUint16(20, 1, true); v.setUint16(22, 1, true);
  v.setUint32(24, 44100, true); v.setUint32(28, 88200, true); v.setUint16(32, 2, true); v.setUint16(34, 16, true); w(36, 'data'); v.setUint32(40, n * 2, true);
  try { return URL.createObjectURL(new Blob([b], { type: 'audio/wav' })); } catch (e) { return ''; }
}

// равномощные кривые: сумма мощностей двух дек на переходе постоянна, без провала посередине
function curve(from, to, n = 64) {
  const c = new Float32Array(n);
  for (let i = 0; i < n; i++) { const x = i / (n - 1); c[i] = from + (to - from) * (to > from ? Math.sin(x * Math.PI / 2) : 1 - Math.cos(x * Math.PI / 2)); }
  return c;
}

class Deck {
  constructor(D, name) {
    this.D = D; this.name = name;
    this.el = new Audio();
    this.el.preload = 'none';
    this.el.setAttribute('playsinline', '');
    this.track = null; this.mood = null; this.level = 0; this.fadeEnd = 0; this.started = false; this.token = 0;
    this.blessed = false; // элемент хоть раз заиграл из касания — дальше iOS пускает его и без касания
    this.g = null;
    if (D.ctx) {
      try {
        const src = D.ctx.createMediaElementSource(this.el);
        this.g = D.ctx.createGain(); this.g.gain.value = 0;
        src.connect(this.g); this.g.connect(D.bus);
      } catch (e) { this.g = null; }
    }
    if (!this.g) this.el.volume = 0;
    this.el.addEventListener('error', () => { if (this.track) this.D.trackFailed(this, 'ошибка файла'); });
    this.el.addEventListener('ended', () => { if (this.track) this.D.trackEnded(this); });
  }
  // плавно к уровню to за sec секунд (WebAudio — кривая на усилении; без него — шаги громкости элемента)
  fade(to, sec) {
    const from = this.level;
    this.level = to; this.fadeEnd = wall() + sec;
    if (this.g) {
      const t = this.D.ctx.currentTime, p = this.g.gain;
      try {
        p.cancelScheduledValues(t);
        if (sec <= 0.02 || Math.abs(to - from) < 1e-3) p.setValueAtTime(to, t);
        else { p.setValueAtTime(from, t); p.setValueCurveAtTime(curve(from, to), t + 0.01, sec); }
      } catch (e) { p.value = to; }
      return;
    }
    clearInterval(this.vt);
    const t0 = wall();
    const step = () => { const x = Math.min(1, (wall() - t0) / Math.max(0.01, sec)); this.el.volume = Math.max(0, Math.min(1, (from + (to - from) * x) * this.D.masterLevel())); if (x >= 1) clearInterval(this.vt); };
    step(); this.vt = setInterval(step, 50);
  }
  left() { const d = this.el.duration; return isFinite(d) && d > 0 ? d - this.el.currentTime : Infinity; }
  stop(sec) {
    const tok = ++this.token;
    this.fade(0, sec);
    setTimeout(() => { if (tok === this.token) { try { this.el.pause(); } catch (e) { /* */ } this.track = null; this.mood = null; this.started = false; } }, sec * 1000 + 80);
  }
}

class Director {
  constructor(S) {
    this.S = S;
    this.prefs = loadPrefs();
    this.tracks = []; this.byId = {}; this.manifestErr = '';
    this.ctx = null; this.bus = null; this.duckG = null; this.decks = null; this.failed = false;
    this.cur = null; this.prev = null; this.upNext = null; this.next = 0; this.recent = []; this.bad = new Set(); this.blobs = new Map();
    this.cond = { war: false }; this.seenWar = -1e9; this.battleWin = false; this.deathWin = false;
    this.moment = null; this.aud = null; this.duckWant = false; this.duckOn = false;
    this.wantTradAuto = 'english';
    this.counts = { started: 0, crossfades: 0, errors: 0 };
    this.log = []; this.nowText = '';
    this.ready = fetch(new URL('tracks.json', BASE)).then((r) => (r.ok ? r.json() : Promise.reject(new Error('tracks.json: HTTP ' + r.status)))).then((m) => {
      this.manifest = m;
      this.tracks = (m.tracks || []).filter((t) => t && t.id && t.file && Array.isArray(t.moods));
      for (const t of this.tracks) this.byId[t.id] = t;
      this.note('записей: ' + this.tracks.length);
    }).catch((e) => { this.manifestErr = e.message || String(e); this.note('нет списка записей: ' + this.manifestErr); });
  }

  note(t) { this.log.push(wall().toFixed(1) + ' ' + t); if (this.log.length > 40) this.log.shift(); }
  save() { try { localStorage.setItem(KEY, JSON.stringify(this.prefs)); } catch (e) { /* приватный режим */ } }
  masterLevel() { return this.prefs.music || this.aud ? Math.pow(Math.max(0, Math.min(1, this.prefs.vol)), 1.6) * (this.duckOn ? 0.5 : 1) : 0; }
  applyLevels(sec = 0.3) {
    if (this.bus) {
      const t = this.ctx.currentTime, v = this.prefs.music || this.aud ? Math.pow(Math.max(0, Math.min(1, this.prefs.vol)), 1.6) : 0;
      try { this.bus.gain.cancelScheduledValues(t); this.bus.gain.setTargetAtTime(v, t, sec / 3); } catch (e) { this.bus.gain.value = v; }
      try { this.duckG.gain.cancelScheduledValues(t); this.duckG.gain.setTargetAtTime(this.duckOn ? 0.5 : 1, t, this.duckOn ? 0.05 : 0.12); } catch (e) { this.duckG.gain.value = this.duckOn ? 0.5 : 1; }
    } else if (this.decks) for (const d of this.decks) d.el.volume = Math.max(0, Math.min(1, d.level * this.masterLevel()));
  }

  // ── Запуск по касанию ──
  unlock() {
    if (this.failed) return false;
    if (this.decks) {
      // iOS после звонка или блокировки: контекст 'interrupted'/'suspended', элемент на паузе — вернуть можно только из касания
      if (document.hidden) return true;
      if (this.ctx && this.ctx.state !== 'running' && this.ctx.state !== 'closed') this.ctx.resume().catch(() => {});
      this.bless();
      if (this.needGesture) { this.needGesture = false; this.next = Math.min(this.next, wall() + 0.3); }
      if (this.cur && this.cur.el.paused && this.cur.track && (this.prefs.music || this.aud)) this.resume(this.cur);
      return true;
    }
    if (!this.prefs.music && !this.aud) return false;
    try {
      const AC = window.AudioContext || window.webkitAudioContext;
      if (AC) {
        try {
          this.ctx = new AC({ latencyHint: 'playback' });
          this.bus = this.ctx.createGain(); this.duckG = this.ctx.createGain();
          this.bus.connect(this.duckG); this.duckG.connect(this.ctx.destination);
          this.ctx.resume().catch(() => {});
          this.ctx.onstatechange = () => { this.note('контекст: ' + this.ctx.state); this.paintNow(); };
        } catch (e) { this.ctx = null; this.bus = null; }
      }
      this.decks = [new Deck(this, 'A'), new Deck(this, 'B')];
      this.bless();
      this.applyLevels(0);
      this.next = wall() + 1.5; // первая пьеса — после короткой тишины
      this.timer = setInterval(() => this.tick(), 400);
      this.note('звук включён' + (this.ctx ? ' (' + this.ctx.sampleRate + ' Гц)' : ' (без Web Audio)'));
      return true;
    } catch (e) {
      this.failed = true; this.decks = null;
      this.note('звук недоступен: ' + (e && e.message));
      return false;
    }
  }
  // беззвучный клип на деке, которую касание ещё не «разблокировало»; отказали — повторит следующее касание
  bless() {
    this.sil = this.sil || silentUrl();
    if (!this.sil) return;
    for (const d of this.decks) {
      if (d.blessed || d.track) continue;
      d.el.src = this.sil;
      const p = d.el.play();
      if (p && p.then) p.then(() => { d.blessed = true; if (!d.track) d.el.pause(); }).catch(() => {}); else d.blessed = true;
    }
  }
  needsTouch() { return !this.decks || this.needGesture || (this.ctx && this.ctx.state !== 'running') || this.decks.some((d) => !d.blessed && !d.track) || !!(this.cur && this.cur.el.paused && this.cur.track); }
  // продолжить деку после паузы; если её переход так и не начался — доделать его (нарастание, уход старой)
  resume(d) {
    const p = d.el.play();
    if (p && p.then) p.then(() => { if (d.onStart) d.onStart(); }).catch(() => {});
  }
  running() { return !!this.decks && (!this.ctx || this.ctx.state === 'running') && !document.hidden; }

  // ── Состояние игры ──
  tradition() { return this.prefs.trad && this.prefs.trad !== 'auto' && TRAD_RU[this.prefs.trad] ? this.prefs.trad : this.wantTradAuto; }
  mood() {
    if (this.aud) return this.aud.mood;
    if (this.moment) return this.moment.mood;
    if (this.battleWin) return 'battle';
    const t = wall();
    if (this.cond.war) this.seenWar = t; // на паузе onState не зовётся: условие держится, пока оно правда есть
    if (t - this.seenWar < HOLD_WAR) return 'war';
    return 'peace';
  }
  onState(st) {
    if (!st || !st.map) return;
    const S = this.S;
    if (S.ruler && S.ruler.culture) this.wantTradAuto = traditionOf(S.ruler.culture);
    const mine = new Set();
    for (const c of st.map.counties || []) if (c.mine) mine.add(c.id);
    const arm = st.map.armies || [];
    const hostileIn = arm.some((a) => a.rel !== 'mine' && a.rel !== 'ally' && (a.rel === 'enemy' || a.raid) && mine.has(a.loc));
    const fighting = arm.some((a) => a.rel === 'mine' && a.state === 'Fighting');
    const atWar = !!(st.hud && st.hud.atWar) || (st.map.wars || []).some((w) => w.mine) || fighting;
    this.cond = { war: atWar || hostileIn || (st.threats || []).length > 0 };
    if (this.cond.war) this.seenWar = wall();
    for (const e of st.events || []) {
      // мир и итог боя могут прийти вестью, без остановки времени (docs/dev/event-pace.md), — торжество звучит всё равно
      if (e.kind === 'death' && e.mode === 'pause' && (e.handover || e.gameOver)) this.startMoment('death', e.handover ? 'heir' : '');
      else if ((e.kind === 'battle' || e.kind === 'battle_report' || e.kind === 'peace') && e.won && !(this.moment && this.moment.mood === 'death')) this.startMoment('great');
    }
  }
  onWindow(e) {
    const deathWas = this.deathWin;
    this.deathWin = !!e && e.kind === 'death';
    // окно смерти закрыто: скорбь уходит, наследник восходит — «Торжество» (восшествие), иначе музыка состояния
    if (deathWas && !this.deathWin && this.moment && this.moment.mood === 'death') {
      const heir = this.moment.after === 'heir';
      this.moment = null;
      if (heir) this.startMoment('great');
    }
    this.battleWin = !!e && e.kind === 'battle_start';
    this.duck(!!e && e.kind === 'event');
  }
  startMoment(mood, after) {
    if (!this.prefs.music) return;
    this.moment = { mood, after: after || '', at: wall(), played: false };
    this.note('великий момент: ' + mood);
  }
  duck(on) {
    this.duckWant = !!on;
    const eff = this.duckWant && !this.moment;
    if (eff !== this.duckOn) { this.duckOn = eff; this.applyLevels(); }
  }

  // ── Выбор записи ──
  pick(mood, trad) {
    const mix = { [trad]: 1, ...(TRAD_MIX[trad] || {}) };
    // настроение — строго, пока на него есть хоть одна запись в подборке; потом соседнее (битва ↔ война, скорбь и
    // торжество → мир); внутри — по весам традиций и без повторов последних записей
    for (const m of [mood, ...(MOOD_FALLBACK[mood] || [])]) {
      const pool = this.tracks.filter((t) => mix[t.trad] && t.moods.includes(m) && !this.bad.has(t.id));
      if (!pool.length) continue;
      const fresh = pool.filter((t) => !this.recent.includes(t.id));
      const list = fresh.length ? fresh : pool;
      const sum = list.reduce((a, t) => a + mix[t.trad], 0);
      let r = Math.random() * sum;
      for (const t of list) { r -= mix[t.trad]; if (r <= 0) return t; }
      return list[list.length - 1];
    }
    return null;
  }
  remember(t) { this.recent.push(t.id); while (this.recent.length > Math.min(4, Math.max(1, this.tracks.length - 1))) this.recent.shift(); }

  // файл записи целиком (fetch → Blob): играет без запросов по кускам (Range), одинаково в Safari и Chrome, и смена
  // записи не обрывает загрузку на полпути; последние несколько держим в памяти (по 1–3 МБ)
  loadUrl(track) {
    const hit = this.blobs.get(track.id);
    if (hit) { this.blobs.delete(track.id); this.blobs.set(track.id, hit); return hit; }
    // нет сети — не «битый файл»: такую ошибку помечаем (net), запись останется в списке
    const net = (e) => { e.net = true; throw e; };
    const pr = fetch(new URL(track.file, BASE).href).then((r) => {
      if (!r.ok) { const e = new Error('HTTP ' + r.status); e.net = r.status !== 404 && r.status !== 410; throw e; }
      return r.blob().catch(net);
    }, net).then((b) => URL.createObjectURL(b));
    pr.catch(() => this.blobs.delete(track.id));
    this.blobs.set(track.id, pr);
    // старые — прочь, кроме тех, что сейчас стоят в деках
    const inUse = new Set((this.decks || []).map((d) => d.track && d.track.id));
    for (const [id, p] of this.blobs) {
      if (this.blobs.size <= 5) break;
      if (inUse.has(id) || id === track.id) continue;
      this.blobs.delete(id);
      p.then((u) => URL.revokeObjectURL(u)).catch(() => {});
    }
    return pr;
  }

  // запустить запись на свободной деке; звучащая (prev) уходит за fade секунд, когда новая правда пошла.
  // Пока новая грузится, звучащая играет дальше; новый выбор за это время заменяет грузящуюся, а не звучащую
  play(track, mood, fade) {
    if (!this.decks || !track) return;
    const audible = this.cur && this.cur.track && this.cur.started ? this.cur : this.prev && this.prev.track ? this.prev : null;
    const idle = this.decks.find((d) => d !== audible) || this.decks[0];
    const tok = ++idle.token;
    try { idle.el.pause(); } catch (e) { /* */ }
    idle.track = track; idle.mood = mood; idle.started = false; idle.onStart = null;
    idle.fade(0, 0);
    this.prev = audible;
    this.cur = idle;
    this.remember(track);
    this.counts.started++;
    if (audible) this.counts.crossfades++;
    this.note('запись: ' + track.id + ' (' + mood + ', ' + track.trad + ')');
    const go = () => {
      if (tok !== idle.token) return;
      idle.onStart = null;
      idle.started = true; idle.blessed = true;
      this.netWait = 0;
      idle.fade(1, fade);
      if (this.prev && this.prev !== idle && this.prev.track) this.prev.stop(fade);
      this.prev = null;
      this.paintNow();
    };
    const fail = (e) => {
      if (tok !== idle.token) return;
      // свернули вкладку, пока запись грузилась (pause() прервал play()): не ошибка — продолжится, когда вернутся
      if (e && e.name === 'AbortError') { idle.wasPlaying = true; this.note('запуск прерван паузой'); return; }
      if (e && e.name === 'NotAllowedError') { this.note('нужно касание'); this.needGesture = true; idle.blessed = false; idle.track = null; if (this.moment) this.moment.played = false; this.cur = this.prev; this.prev = null; return; }
      this.trackFailed(idle, e && e.message, !!(e && e.net));
    };
    this.loadUrl(track).then((url) => {
      if (tok !== idle.token) return;
      idle.el.src = url;
      idle.onStart = go; // если запуск прервут (фон, звонок), переход доделает возобновление (resume)
      if (document.hidden) { idle.wasPlaying = true; return; }
      const p = idle.el.play();
      if (p && p.then) p.then(go).catch(fail); else go();
    }).catch(fail);
  }
  trackFailed(deck, why, net) {
    const t = deck.track;
    if (!t) return;
    this.counts.errors++;
    if (net) { this.netWait = Math.min(60, (this.netWait || 7.5) * 2); this.netUntil = wall() + this.netWait; } // сеть пропала — ждём 15, 30, 60 с
    else this.bad.add(t.id);
    this.note('не играет ' + t.id + ': ' + (why || ''));
    deck.track = null; deck.started = false; deck.level = 0; deck.onStart = null;
    // новая не пошла — звучащая остаётся главной (её ещё не начали гасить), иначе — тишина и новый выбор
    if (deck === this.cur) { this.cur = this.prev && this.prev.track ? this.prev : null; this.prev = null; this.next = wall() + 1; }
  }
  trackEnded(deck) {
    if (deck === this.prev) { this.prev = null; deck.track = null; return; } // доиграла, пока грузилась следующая
    if (deck !== this.cur) { deck.track = null; return; }
    const mood = deck.mood;
    deck.track = null; deck.started = false;
    this.cur = null;
    if (this.aud) { this.aud = null; this.applyLevels(); this.onAuditionEnd && this.onAuditionEnd(); }
    if (this.moment && this.moment.played) {
      // скорбь отзвучала, а окно смерти ещё открыто — тишина до «Продолжить»; иначе момент окончен
      if (this.moment.mood === 'death' && this.deathWin) { this.next = Infinity; return; }
      this.moment = null; this.duck(this.duckWant);
      this.next = wall() + rand(2, 4);
      return;
    }
    const [a, b] = GAP[mood] || GAP.peace;
    this.next = wall() + rand(a, b);
  }

  // ── Дирижёр: раз в 0,4 с ──
  tick() {
    try { this.direct(); } catch (e) { this.note('ошибка: ' + e.message); }
    this.paintNow();
  }
  direct() {
    if (!this.running() || !this.tracks.length) return;
    if (!this.prefs.music && !this.aud) return;
    if (!this.S.st && !this.aud) return; // стартовый экран — тишина
    const now = wall();
    if (this.needGesture || now < (this.netUntil || 0)) return; // ждём касания или сети; звучащая играет дальше
    if (this.next === Infinity && !(this.moment && this.moment.mood === 'death' && this.deathWin)) this.next = now + 1;
    const m = this.mood();
    const trad = this.aud && this.aud.trad ? this.aud.trad : this.tradition();
    if (this.moment && !this.moment.played) {
      const t = this.pick(this.moment.mood, trad);
      this.moment.played = true;
      if (t) { this.play(t, this.moment.mood, this.moment.mood === 'death' ? 3 : XF); return; }
      this.moment = null;
    }
    const cur = this.cur;
    // дека без дела, но со звуком (сбой перехода) — гасим; звучащая, пока грузится новая (prev), не в счёт
    for (const d of this.decks) if (d !== cur && d !== this.prev && d.track && d.level > 0 && now > d.fadeEnd + 0.5) d.stop(XF);
    if (cur && cur.track) {
      // настроение сменилось — перекрёстный переход (вверх быстрее, к миру — мягче)
      // запись годится и для нового настроения (битва → война на том же риле) — не рвём её, только помечаем
      if (cur.mood !== m && !this.aud && !this.moment && cur.track.moods.includes(m)) { cur.mood = m; return; }
      if (cur.mood !== m && !this.aud && !(this.moment && this.moment.played && cur.mood === this.moment.mood)) {
        const t = this.pick(m, trad);
        if (t) this.play(t, m, m === 'peace' ? 4 : XF);
        else { this.silence(XF); this.next = now + 2; }
        return;
      }
      // пьесы войны и битвы — подряд: следующая заранее грузится (за 25 с) и входит за XF до конца звучащей
      if (CONT[cur.mood] && cur.mood === m && cur.started) {
        const left = cur.left();
        if (left < 25 && (!this.upNext || this.upNext.mood !== m)) {
          const t = this.pick(m, trad);
          this.upNext = t && t.id !== cur.track.id ? { t, mood: m } : null;
          if (this.upNext) this.loadUrl(t).catch(() => {});
        }
        if (left < XF + 0.2 && this.upNext) { const t = this.upNext.t; this.upNext = null; this.play(t, m, XF); }
      }
      return;
    }
    if (now >= this.next) {
      const t = this.pick(m, trad);
      if (t) this.play(t, m, m === 'peace' ? 3 : 1.5);
      else this.next = now + 5;
    }
  }

  // ── Прослушивание из «Ещё» ──
  audition(mood, trad, id) {
    const t = id ? this.byId[id] : this.pick(mood, trad || this.tradition());
    if (!t) return;
    this.aud = { mood: mood || t.moods[0], trad: t.trad, id: t.id };
    if (!this.unlock()) { this.aud = null; return; }
    this.applyLevels();
    if (!this.running()) return; // контекст ещё просыпается — дирижёр подхватит на следующем тике
    this.play(t, this.aud.mood, 1.2);
  }
  // всё гаснет: звучащая, грузящаяся и та, что ещё уходила
  silence(sec) {
    if (this.decks) for (const d of this.decks) if (d.track) d.stop(sec);
    this.cur = null; this.prev = null; this.upNext = null;
  }
  stopAudition() {
    if (!this.aud) return;
    this.aud = null;
    this.silence(1.5);
    this.next = wall() + 2;
    this.applyLevels();
  }

  // ── Строка «Звучит…» ──
  nowLine() {
    if (this.failed) return 'Звук недоступен в этом браузере — игра идёт без него.';
    if (this.manifestErr) return 'Записи не загрузились (' + this.manifestErr + ') — игра идёт без музыки.';
    if (!this.decks) return this.prefs.music ? 'Музыка включится после первого касания.' : 'Музыка выключена.';
    if (!this.prefs.music && !this.aud) return 'Музыка выключена.';
    if (this.ctx && this.ctx.state !== 'running') return 'Звук на паузе — коснитесь экрана, чтобы он продолжился.';
    const c = this.cur && this.cur.track;
    if (c) return (this.aud ? 'Слушаете: ' : 'Звучит: ') + '«' + c.title + '»' + (c.performer ? ' — ' + c.performer : '') + ' (' + (TRAD_RU[c.trad] || c.trad) + ', «' + (MOOD_RU[this.cur.mood] || this.cur.mood) + '»).';
    return 'Тишина между пьесами (' + TRAD_RU[this.tradition()] + ' традиция, «' + MOOD_RU[this.mood()] + '»).';
  }
  paintNow() {
    const el = typeof document !== 'undefined' && document.getElementById('mk-music-now');
    if (!el) return;
    const t = this.nowLine();
    if (t !== this.nowText) { this.nowText = t; el.textContent = t; }
  }

  stats() {
    const c = this.cur;
    return {
      available: !this.failed, context: this.ctx ? this.ctx.state : this.decks ? 'element' : 'none',
      prefs: { ...this.prefs }, tradition: this.tradition(), autoTradition: this.wantTradAuto,
      mood: c ? c.mood : null, wantMood: this.mood(), battleWindow: this.battleWin, deathWindow: this.deathWin, ducked: this.duckOn,
      tracks: this.tracks.length, manifestError: this.manifestErr,
      playing: c && c.track ? { id: c.track.id, title: c.track.title, trad: c.track.trad, mood: c.mood, deck: c.name, started: c.started, t: +c.el.currentTime.toFixed(2), dur: +(c.el.duration || 0).toFixed(1), paused: c.el.paused, level: c.level } : null,
      decks: this.decks ? this.decks.map((d) => ({ deck: d.name, id: d.track ? d.track.id : null, level: d.level, paused: d.el.paused, t: +d.el.currentTime.toFixed(2) })) : [],
      loading: this.prev && c && !c.started ? { id: c.track && c.track.id, sounding: this.prev.track && this.prev.track.id } : null,
      nextIn: c ? null : +(this.next - wall()).toFixed(1),
      moment: this.moment ? { ...this.moment } : null, audition: this.aud ? { ...this.aud } : null,
      bad: [...this.bad], counts: { ...this.counts }, log: this.log.slice(-15),
    };
  }
}

// ── Разделы листа «Ещё»: «Музыка», «Послушать», «Музыка — откуда» ──
function creditLine(t, esc) {
  const lic = t.licenceUrl ? `<a href="${esc(t.licenceUrl)}" target="_blank" rel="noopener">${esc(t.licence)}</a>` : esc(t.licence);
  return `<li data-track="${esc(t.id)}"><b>«${esc(t.title)}»</b>${t.titleRu ? ' (' + esc(t.titleRu) + ')' : ''} — ${esc(t.performer)}.`
    + `<br><small>${esc(t.origin)}${t.date ? ', ' + esc(t.date) : ''}. Запись: ${esc(t.recorded || '—')}. Лицензия ${lic}. `
    + `<a href="${esc(t.source)}" target="_blank" rel="noopener">Страница файла</a>.${t.changes ? ' Изменено: ' + esc(t.changes) + '.' : ''}</small></li>`;
}
function settingsSection(D, { btn, section, esc }) {
  const p = D.prefs;
  const on = p.music;
  let html = '<table class="tbl tbl--set">'
    + `<tr><td>Музыка</td><td><button class="seg__b is-on" data-act="music-toggle" data-k="music" aria-label="${on ? 'Включено' : 'Выключено'}: сменить">${on ? 'Играет' : 'Молчит'}<small>${on ? 'выключить' : 'включить'}</small></button></td></tr>`
    + `<tr><td>Громкость</td><td><input id="mk-music-vol" type="range" min="0" max="100" step="5" value="${Math.round(p.vol * 100)}" aria-label="Громкость музыки" style="width:100%"></td></tr>`
    + '</table>'
    + `<p id="mk-music-now" class="note" role="status">${esc(D.nowLine())}</p>`
    + '<p class="note">Живые записи под свободными лицензиями: распевы, эстампи, арфа, волынки. Звук начинается после касания; когда игра свёрнута, он на паузе.</p>';
  const auto = !p.trad || p.trad === 'auto';
  const tr = `<div class="grid2">${btn('По державе · ' + TRAD_RU[D.wantTradAuto], 'music-trad', { trad: 'auto' }, auto ? 'primary' : '', 'по культуре правителя')}`
    + TRAD_IDS.map((id) => btn(TRAD_RU[id], 'music-trad', { trad: id }, !auto && p.trad === id ? 'primary' : '', D.tracks.filter((t) => t.trad === id).length + ' зап.')).join('') + '</div>';
  html += `<p class="note">Традиция музыки:</p>${tr}`;
  let body = section('Музыка', html);
  const ms = `<div class="grid2">${MOODS.map((m) => btn(MOOD_RU[m], 'music-try', { mood: m }, D.aud && D.aud.mood === m && !D.aud.byId ? 'primary' : '')).join('')}${btn('Стоп', 'music-stop', {}, '', 'вернуться к музыке партии', !D.aud)}</div>`;
  body += section('Послушать', `<p class="note">Настроения традиции «${esc(TRAD_RU[D.tradition()])}» (если своей записи нет — звучит ближайшая):</p>` + ms);
  const groups = ['english', 'scottish', 'irish', 'italian', 'byzantine', 'church'].map((g) => {
    const list = D.tracks.filter((t) => t.trad === g);
    return list.length ? `<p class="note"><b>${esc(TRAD_RU[g])}</b></p><ol class="mk-credits">${list.map((t) => creditLine(t, esc)).join('')}</ol>` : '';
  }).join('');
  body += section('Музыка — откуда', `<details id="mk-music-credits" class="why"><summary>Все записи: исполнители, лицензии, ссылки (${D.tracks.length})</summary>`
    + '<p class="note">Пьесы средневековые или традиционные — сами мелодии в общественном достоянии. Записи взяты с Викисклада (Wikimedia Commons) под указанными лицензиями. Даты — даты пьес, не IX века: многое моложе 867 года, это честно сказано у каждой записи.</p>'
    + groups + '</details>');
  return body;
}

let D = null;
const NOOP = { onState() {}, onWindow() {}, won() {}, stats: () => ({ available: false }), audition() {}, settingsHtml: () => '' };

/** Подключить музыку к игре. S — состояние приложения (window.MK), ACT — таблица действий, refreshSheet — перерисовать лист. */
export function initMusic({ S, ACT, refreshSheet }) {
  try {
    D = new Director(S);
    const api = {
      onState: (st) => { try { D.onState(st); } catch (e) { D.note('onState: ' + e.message); } },
      onWindow: (e) => { try { D.onWindow(e); } catch (err) { D.note('onWindow: ' + err.message); } },
      // бой за столом выигран: торжество — когда итог показан, а не в день, когда ведущий его прислал (js/war/line/table.js)
      won: () => { try { D.startMoment('great'); } catch (e) { D.note('won: ' + e.message); } },
      stats: () => D.stats(),
      audition: (mood, trad, id) => D.audition(mood || 'peace', trad, id),
      stop: () => D.stopAudition(),
      settingsHtml: (h) => settingsSection(D, h),
      ready: D.ready,
      director: D,
    };
    S.music = api;
    // касание — разрешение на звук. Слушатель не снимается: iOS после звонка/блокировки возвращает звук только из касания
    // pointerdown пальцем для iOS — ещё не касание (звук откажут): ждём touchend/click; мышь — можно сразу
    const gesture = (e) => { if (e && e.type === 'pointerdown' && e.pointerType && e.pointerType !== 'mouse') return; if (D.needsTouch()) D.unlock(); };
    if (typeof window !== 'undefined') window.addEventListener('online', () => { D.netUntil = 0; D.netWait = 0; });
    for (const ev of ['pointerdown', 'touchend', 'keydown', 'click']) document.addEventListener(ev, gesture, { capture: true, passive: true });
    document.addEventListener('visibilitychange', () => {
      if (!D.decks) return;
      if (document.hidden) {
        for (const d of D.decks) if (!d.el.paused) { d.wasPlaying = true; d.el.pause(); }
        if (D.ctx) D.ctx.suspend().catch(() => {});
      } else {
        if (D.ctx) D.ctx.resume().catch(() => {});
        for (const d of D.decks) if (d.wasPlaying) { d.wasPlaying = false; if (d.track) D.resume(d); } // где без касания нельзя — вернёт первое касание
      }
      D.paintNow();
    });
    // свой вызов перерисовки: ползунок, оставшийся в фокусе после перетаскивания, не должен её отменять (app.js refreshSheet)
    const redraw = () => {
      try {
        if (!S.sheet || S.sheet.kind !== 'settings') return;
        const a = document.activeElement;
        if (a && a.id === 'mk-music-vol') a.blur();
        refreshSheet();
      } catch (e) { /* лист закрыт */ }
    };
    D.onAuditionEnd = redraw;
    D.ready.then(redraw);
    Object.assign(ACT, {
      'music-toggle'() {
        D.prefs.music = !D.prefs.music;
        D.save();
        if (D.prefs.music) { D.unlock(); D.next = wall() + 1; } else { D.aud = null; D.moment = null; D.silence(1.5); }
        D.applyLevels();
        redraw();
      },
      'music-trad'(d) {
        D.prefs.trad = TRAD_RU[d.trad] && d.trad !== 'church' ? d.trad : 'auto';
        D.save();
        // смена традиции слышна сразу: мягкий переход к записи новой традиции в том же настроении
        if (D.cur && D.cur.track && !D.aud && D.running()) { const t = D.pick(D.mood(), D.tradition()); if (t && t.id !== D.cur.track.id) D.play(t, D.mood(), XF); }
        redraw();
      },
      'music-try'(d) { D.audition(d.mood, D.tradition(), d.id); redraw(); },
      'music-stop'() { D.stopAudition(); redraw(); },
    });
    document.addEventListener('input', (e) => {
      if (!e.target || e.target.id !== 'mk-music-vol') return;
      D.prefs.vol = Number(e.target.value) / 100;
      D.save();
      D.unlock();
      D.applyLevels();
    });
    return api;
  } catch (e) {
    console.warn('music off:', e && e.message);
    S.music = NOOP;
    return NOOP;
  }
}
