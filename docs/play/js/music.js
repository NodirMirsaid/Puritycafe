// Музыка прототипа (10 «Музыка, звук…»): дирижёр состояний поверх движка Web Audio (js/music/*).
// Финальная музыка — живые записи композиторов (10 AU-14/AU-15); здесь — прототип партитуры, которая сочиняется и
// синтезируется в браузере: ни одного аудиофайла, ни одного внешнего адреса.
//
// Что связано с игрой (только чтение состояния, игра без звука идёт как прежде — 10 П5):
//   • традиция — по культуре правителя (S.ruler.culture → 10 §4.2), меняется только на границе пьес (10 §4.3);
//   • состояние (10 §5.3): «Мир» / «Напряжение» (набег, враг в моих землях) / «Война» (игрок воюет, войско в бою на
//     карте) / «Битва» (только экран сражения картами); вниз — с выдержкой (Напряжение + 20 с, Война + 30 с), как велит антидребезг 10 §5.6;
//   • «Мир»: пьеса → тишина 20–60 с → следующая (столп П4 «тишина — ресурс величия»);
//   • стингеры 10 §6.9: Весть открыта, решение принято, стройка окончена, война объявлена, набег, мир, исход битвы;
//   • Великий момент «смерть государя» (10 §6.3): тишина, звон ×3, распев, лейтмотив;
//   • печать при принятом приказе и глухой стук при отказе (10 §8.2, ui_);
//   • при открытой Вести музыка на −6 дБ (10 §11.2).
// Звук включается только после касания (правила автозапуска мобильных браузеров), в фоне — пауза.
// Отладка: MK.music.stats(), MK.music.audition('scottish', 'war').

import { Engine } from './music/engine.js';
import { compose, TRADITIONS, TRAD_IDS, traditionOf, accentOf, traditionWith } from './music/traditions.js';

const KEY = 'mk.play.audio.v1';
const DEF = { music: true, sfx: true, vol: 0.7 };
const PRI = { peace: 0, tension: 1, war: 2, battle: 3 };
const HOLD = { tension: 20, war: 30, battle: 4 }; // с реального времени после снятия условия
const GAP = { peace: [20, 60], tension: [2, 5], war: [1, 3], battle: [0.5, 1.5] };
const MIN = { tension: 45, war: 60, battle: 25 }; // мин. длительность состояния в музыке, с (10 §5.3) — вниз раньше не уходим
const MOOD_RU = { peace: 'Мир', tension: 'Напряжение', war: 'Война', battle: 'Битва', death: 'Смерть государя' };
const STING_RU = { event: 'Весть', decision: 'Решение', built: 'Стройка окончена', war_declared: 'Война объявлена', alarm: 'Набег', peace_made: 'Мир заключён', victory: 'Победа', defeat: 'Поражение' };

const wall = () => performance.now() / 1000;
const rand = (a, b) => a + Math.random() * (b - a);

function loadPrefs() {
  try { return { ...DEF, ...JSON.parse(localStorage.getItem(KEY) || '{}') }; } catch (e) { return { ...DEF }; }
}

class Director {
  constructor(S) {
    this.S = S;
    this.prefs = loadPrefs();
    this.ctx = null; this.eng = null; this.failed = false;
    this.seen = { tension: -1e9, war: -1e9, battle: -1e9 };
    this.battleWin = false;
    this.cond = { war: false, tension: false }; // условия из последнего onState (10 §5.3)
    this.trad = 'english'; this.wantTrad = 'english'; this.era = 1;
    this.accent = ''; this.wantAccent = ''; // акцент традиции (юг Италии, 10 §3.4) — меняется вместе с ней
    this.cur = null; this.next = 0; this.moment = null; this.aud = null;
    this.mm = 'peace'; this.mmSince = 0; // состояние, которое звучит (с антидребезгом)
    this.seed = (Date.now() % 100000) + 1;
    this.lastSting = -1e9; this.lastEventSting = -1e9; this.stings = {};
    this.log = [];
    this.timer = 0;
    this.nowText = '';
  }

  // ── Запуск звука по касанию ──
  wanted() { return !!(this.prefs.music || this.prefs.sfx || this.aud); }
  unlock() {
    if (this.failed) return false;
    if (this.ctx) {
      // 'suspended' — наша пауза или автозапуск; 'interrupted' (iOS: звонок, Siri, другое приложение) — то же самое:
      // возобновить можно только из касания, поэтому слушатель касаний живёт всю сессию (initMusic)
      const st = this.ctx.state;
      if (st !== 'running' && st !== 'closed' && !document.hidden && this.wanted()) { this.ctx.resume().catch(() => {}); this.blip(); }
      return true;
    }
    if (!this.wanted()) return false;
    try {
      const AC = window.AudioContext || window.webkitAudioContext;
      if (!AC) throw new Error('нет Web Audio');
      this.ctx = new AC({ latencyHint: 'playback' });
      this.eng = new Engine(this.ctx);
      this.applyLevels();
      this.ctx.resume().catch(() => {});
      this.blip();
      this.next = this.ctx.currentTime + 2.5; // первая пьеса — после короткой тишины
      this.timer = setInterval(() => this.tick(), 250);
      this.ctx.onstatechange = () => { this.note('контекст: ' + this.ctx.state); this.paintNow(); };
      this.note('звук включён (' + this.ctx.sampleRate + ' Гц)');
      return true;
    } catch (e) {
      this.failed = true; this.ctx = null; this.eng = null;
      this.note('звук недоступен: ' + (e && e.message));
      return false;
    }
  }
  // беззвучный буфер внутри касания — старым iOS этого нужно, чтобы «разблокировать» вывод
  blip() { try { const b = this.ctx.createBuffer(1, 1, this.ctx.sampleRate); const s = this.ctx.createBufferSource(); s.buffer = b; s.connect(this.ctx.destination); s.start(0); } catch (e) { /* не важно */ } }
  note(t) { this.log.push((this.ctx ? this.ctx.currentTime.toFixed(1) + ' ' : '') + t); if (this.log.length > 40) this.log.shift(); }
  applyLevels() {
    if (!this.eng) return;
    const v = Math.pow(Math.max(0, Math.min(1, this.prefs.vol)), 1.6);
    this.eng.setLevels(this.prefs.music || this.aud ? v : 0, this.prefs.sfx || this.aud ? v * 0.9 : 0);
  }
  // оба переключателя выключены и ничего не слушаем — контекст на паузу (батарея, 10 §10.5); включение — снова касанием
  syncSuspend() {
    clearTimeout(this.suspT);
    if (!this.ctx || this.wanted()) return;
    // после хвоста затухания (1 с у музыки, 0,8 с у прослушивания), если за это время звук не включили снова
    this.suspT = setTimeout(() => { if (this.ctx && !this.wanted() && this.ctx.state === 'running') this.ctx.suspend().catch(() => {}); this.paintNow(); }, 1200);
  }
  save() { try { localStorage.setItem(KEY, JSON.stringify(this.prefs)); } catch (e) { /* приватный режим */ } }

  // ── Состояние игры ──
  mood() {
    const t = wall();
    // условия последнего состояния игры держатся, пока они правда есть: на паузе onState не зовётся, и без этого
    // выдержки «Войны»/«Напряжения» истекали бы по часам стены — война → мир → набег → война на ровном месте
    for (const k of ['war', 'tension']) if (this.cond[k]) this.seen[k] = t;
    if (this.battleWin) this.seen.battle = t;
    if (this.battleWin || t - this.seen.battle < HOLD.battle) return 'battle';
    if (t - this.seen.war < HOLD.war) return 'war';
    if (t - this.seen.tension < HOLD.tension) return 'tension';
    return 'peace';
  }
  onState(st) {
    if (!st || !st.map) return;
    const t = wall();
    const S = this.S;
    if (S.ruler && S.ruler.culture) { this.wantTrad = traditionOf(S.ruler.culture); this.wantAccent = accentOf(S.ruler.culture); }
    const y = Number(String(st.date || '').slice(0, 4)) || 867;
    this.era = y < 1000 ? 1 : y < 1200 ? 2 : y < 1320 ? 3 : 4;
    const mine = new Set();
    for (const c of st.map.counties || []) if (c.mine) mine.add(c.id);
    const arm = st.map.armies || [];
    const hostileIn = arm.some((a) => a.rel !== 'mine' && a.rel !== 'ally' && (a.rel === 'enemy' || a.raid) && mine.has(a.loc));
    // «Битва» — только экран сражения картами (onWindow battle_start, 10 §5.3 п. 2); бой войска на карте — это «Война»
    const fighting = arm.some((a) => a.rel === 'mine' && a.state === 'Fighting');
    const atWar = !!(st.hud && st.hud.atWar) || (st.map.wars || []).some((w) => w.mine) || fighting;
    const tension = (st.threats || []).length > 0 || hostileIn;
    this.cond = { war: atWar, tension };
    if (atWar) this.seen.war = t;
    if (tension) this.seen.tension = t;
    for (const e of st.events || []) {
      if (e.kind === 'built') this.sting('built');
      else if (e.kind === 'war_declared') this.sting('war_declared');
      else if (e.kind === 'peace') this.sting('peace_made');
      else if (e.kind === 'battle' && e.mode === 'pause') this.sting(e.won ? 'victory' : 'defeat');
      else if ((e.kind === 'raid' || e.kind === 'raid_rumor') && e.mode === 'pause') this.sting('alarm');
      else if (e.kind === 'death' && e.mode === 'pause' && (e.handover || e.gameOver)) this.greatMoment('death');
    }
  }
  onWindow(e) {
    // окно смерти закрыто (тап «Продолжить») — сцена не обрывается, а уходит в хвост 1,5 с (10 §6.1)
    const deathWas = this.deathWin;
    this.deathWin = !!e && e.kind === 'death';
    if (deathWas && !this.deathWin) this.endMoment(1.5);
    if (!e) { this.battleWin = false; this.duck(false); return; }
    if (e.kind === 'battle_start') { this.battleWin = true; this.seen.battle = wall(); }
    else this.battleWin = false;
    if (e.kind === 'event') { this.sting('event'); this.duck(true); } else this.duck(false);
  }
  onCommand(cmd, ok) {
    if (!cmd) return;
    if (!ok) { this.sfx('knock'); return; }
    if (cmd.kind === 'choose_event_option') this.sting('decision', true);
    else this.sfx('seal');
  }
  // Весть приглушает музыку на −6 дБ (10 §11.2), но не Великий момент (10 §6.1): желание помним до конца сцены
  duck(on) {
    this.duckWant = !!on;
    const eff = this.duckWant && !this.moment;
    if (this.eng && eff !== !!this.duckOn) { this.duckOn = eff; this.eng.setDuck(eff ? -6 : 0, eff ? 0.1 : 0.35); }
  }

  // ── Стингеры и печати (шина SFX) ──
  sting(id, user) {
    this.stings[id] = (this.stings[id] || 0) + 1;
    if (!this.eng || (!this.prefs.sfx && !this.aud) || document.hidden) return;
    if (this.moment) return; // Великий момент не перебивается знаками (10 §6.1: сцена — четыре блока подряд)
    const now = this.ctx.currentTime;
    if (now - this.lastSting < 1.2) return; // не чаще 1 раза в 1,2 с (10 §5.7)
    if (!user && now - this.lastEventSting < 6) return; // событийные — не подряд без 6 с (10 §5.10)
    this.lastSting = now;
    if (!user) this.lastEventSting = now;
    try {
      const trad = this.aud ? this.aud.trad : this.trad;
      const p = compose(trad, id, this.seed++, { centre: this.centreFor(trad), accent: this.aud ? this.aud.accent : this.accent });
      if (!p) return;
      this.eng.play(p, now + 0.03, { bus: 'sfx', gain: 0.9 });
      // музыка уступает знаку (10 §11.2: подпись −2 дБ на 0,6 с; здесь знаки длиннее — −3 дБ)
      if (!this.duckOn) { this.eng.setDuck(-3, 0.05); setTimeout(() => { if (!this.duckOn && this.eng) this.eng.setDuck(0, 0.4); }, 1500); }
      this.note('знак: ' + id);
    } catch (e) { this.note('ошибка знака: ' + e.message); }
  }
  // тональный центр звучащей (или только что звучавшей) пьесы той же традиции — для подписей (10 AU-06, AC-04)
  centreFor(trad) { const c = this.lastCentre; return c && c.trad === trad ? { final: c.final, mode: c.mode } : undefined; }
  heard(trad, piece) { this.lastCentre = { trad, final: piece.final, mode: piece.mode }; }
  sfx(kind) {
    if (!this.eng || !this.prefs.sfx || document.hidden) return;
    const ev = kind === 'seal'
      ? [{ t: 0, v: 'drum', i: 'tap', g: 0.35 }, { t: 0.012, v: 'drum', i: 'frame', g: 0.22 }] // печать: воск и оттиск
      : [{ t: 0, v: 'drum', i: 'tap', g: 0.3 }, { t: 0.09, v: 'drum', i: 'tap', g: 0.22 }]; // отказ: глухой стук по дереву
    this.eng.play({ space: 'hall', dur: 1, events: ev, meta: { title: kind } }, this.ctx.currentTime + 0.01, { bus: 'sfx', gain: 0.8 });
  }

  // ── Великий момент: всё гаснет за 1,2 с, тишина, сцена (10 §5.6, §6.3) ──
  greatMoment(what) {
    this.stings[what] = (this.stings[what] || 0) + 1;
    if (!this.eng || !this.prefs.music) return;
    const now = this.ctx.currentTime;
    if (this.cur) { this.eng.stop(this.cur.h, 1.2); this.cur = null; }
    if (this.moment) return;
    const piece = compose(this.trad, what, this.seed++, { accent: this.accent });
    this.heard(this.trad, piece);
    const h = this.eng.play(piece, now + 1.3, { bus: 'music' });
    this.moment = { h, end: now + 1.3 + piece.dur, title: piece.meta.title };
    this.duck(this.duckWant); // открытая Весть сцену не приглушает
    this.note('Великий момент: ' + what);
  }
  // конец сцены раньше срока: хвост fade с, затем тишина 3–5 с и снова музыка состояния (10 §5.6 «Великий момент → любое»)
  endMoment(fade) {
    if (!this.moment || !this.eng) return;
    this.eng.stop(this.moment.h, fade);
    this.moment = null;
    this.next = this.ctx.currentTime + fade + rand(3, 5);
    this.duck(this.duckWant);
    this.note('Великий момент: хвост ' + fade + ' с');
  }

  // ── Прослушивание традиций из «Ещё» ──
  audition(trad, what) {
    if (!TRADITIONS[trad]) return;
    // традиция партии звучит со своим акцентом (юг Италии — уд и барабан), остальные — в основном варианте
    const accent = trad === this.wantTrad ? this.wantAccent : '';
    this.aud = { trad, accent, mood: what === 'chant' || what === 'peace' || what === 'stingers' ? 'peace' : what, what };
    if (!this.unlock()) { this.aud = null; return; }
    this.applyLevels();
    const now = this.ctx.currentTime;
    if (this.cur) { this.eng.stop(this.cur.h, 0.6); this.cur = null; }
    if (this.moment) { this.eng.stop(this.moment.h, 0.6); this.moment = null; }
    if (this.audH) for (const h of this.audH) this.eng.stop(h, 0.4);
    this.audH = [];
    let end = now;
    if (what === 'stingers') {
      ['event', 'decision', 'built', 'war_declared', 'alarm', 'peace_made', 'victory', 'defeat'].forEach((id, k) => {
        const p = compose(trad, id, this.seed++, { accent });
        this.audH.push(this.eng.play(p, now + 0.7 + k * 3.4, { bus: 'sfx' }));
        end = now + 0.7 + k * 3.4 + p.dur;
      });
    } else {
      const forms = { english: ['air', 'chant'], scottish: ['air', 'flute', 'chant'], irish: ['flute', 'air', 'chant'], italian: accent ? ['chant', 'air'] : ['chant'], byzantine: ['chant', 'bowed'] }[trad];
      this.audForm = this.audForm || {};
      let form;
      if (what === 'peace') { const k = this.audForm[trad] || 0; form = forms[k % forms.length]; this.audForm[trad] = k + 1; }
      if (what === 'chant') form = 'chant';
      const p = compose(trad, what === 'chant' ? 'peace' : what, this.seed++, { form, accent });
      this.heard(trad, p);
      this.audH.push(this.eng.play(p, now + 0.7, { bus: 'music' }));
      end = now + 0.7 + p.dur;
      this.aud.title = p.meta.title;
    }
    this.aud.end = end;
    this.next = end + 4;
    this.note('прослушивание: ' + trad + ' / ' + what);
  }
  stopAudition() {
    if (!this.aud) return;
    if (this.audH) for (const h of this.audH) this.eng.stop(h, 0.8);
    this.audH = [];
    this.aud = null;
    this.applyLevels();
    if (this.ctx) this.next = this.ctx.currentTime + 3;
    this.syncSuspend();
  }

  // ── Дирижёр: раз в 250 мс — расставить ноты и решить, что звучит ──
  tick() {
    if (!this.eng) return;
    if (this.ctx.state !== 'running') { this.paintNow(); return; } // строка «Звучит…» честна и на паузе
    try {
      if (!this.warmed) this.warmed = this.eng.warm(); // свёртки пространств — по одной за тик, до первой пьесы (2,5 с)
      this.eng.pump(); this.direct();
    } catch (e) { this.note('ошибка: ' + e.message); }
    this.paintNow();
  }
  direct() {
    const now = this.ctx.currentTime;
    if (this.aud) { if (now < this.aud.end + 1) return; this.stopAudition(); this.onAuditionEnd && this.onAuditionEnd(); }
    if (this.moment) { if (now < this.moment.end) return; this.moment = null; this.next = now + rand(3, 5); this.duck(this.duckWant); }
    if (!this.S.st) return; // стартовый экран — тишина
    // состояние музыки: желаемое (по игре) с антидребезгом — вниз не раньше мин. длительности (10 §5.3, §5.6)
    const want = this.mood();
    let m = want;
    if (PRI[want] < PRI[this.mm] && wall() - this.mmSince < (MIN[this.mm] || 0)) m = this.mm;
    if (m !== this.mm) {
      const prev = this.mm;
      this.mm = m; this.mmSince = wall();
      this.note('состояние: ' + prev + ' → ' + m);
      if (this.cur) {
        if (PRI[m] > PRI[prev]) {
          // вверх: быстрый уход и мост — рог традиции (10 §5.6)
          this.eng.stop(this.cur.h, m === 'tension' ? 3 : 1.5);
          this.next = now + (m === 'tension' ? 2 : 1.4);
          if (m === 'war' || m === 'battle') { this.sting('alarm', true); this.keepCentre = this.centreFor(this.trad); } // пьеса за мостом — в его центре
        } else if (prev === 'war' && m === 'peace') {
          // «Война → Мир»: хвост 5 с, затем тишина 8–15 с — запланированная пауза (10 §5.6)
          this.eng.stop(this.cur.h, 5);
          this.next = now + 5 + rand(8, 15);
        } else if (prev === 'battle') {
          // «Битва → предыдущее»: уход ≈ 2 с под знак исхода, предыдущее состояние через 3–6 с (10 §5.6)
          this.eng.stop(this.cur.h, 2);
          this.next = now + rand(3, 6);
        } else {
          // прочие спуски (Война → Напряжение, Напряжение → Мир): уход 4 с, тишина 2–4 с — без дыр > 8 с (10 AC-08)
          this.eng.stop(this.cur.h, 4);
          this.next = now + rand(6, 8);
        }
        this.cur = null;
      } else if (PRI[m] > PRI[prev]) this.next = Math.min(this.next, now + 1); // тревога не ждёт конца тишины
    }
    if (this.cur && now >= this.cur.h.end - 0.05) {
      this.cur = null;
      const [a, b] = GAP[m];
      this.next = now + rand(a, b);
    }
    if (!this.cur && now >= this.next && this.prefs.music) {
      const keep = this.trad === this.wantTrad ? this.keepCentre : undefined;
      this.keepCentre = undefined;
      this.trad = this.wantTrad; this.accent = this.wantAccent; // смена традиции — только на границе пьес (10 §4.3)
      const piece = compose(this.trad, m, this.seed++, { centre: keep, accent: this.accent });
      this.heard(this.trad, piece);
      const h = this.eng.play(piece, now + 0.15, { bus: 'music' });
      this.cur = { h, mood: m, trad: this.trad, title: piece.meta.title };
      this.note('пьеса: ' + this.trad + ' / ' + piece.meta.title + ' (' + piece.dur.toFixed(0) + ' с)');
    }
  }

  nowLine() {
    if (this.failed) return 'Звук недоступен в этом браузере — игра идёт без него.';
    if (!this.ctx) return this.prefs.music || this.prefs.sfx ? 'Звук включится после первого касания.' : 'Музыка и звуки выключены.';
    if (!this.wanted()) return 'Музыка и звуки выключены.';
    if (this.ctx.state !== 'running') return 'Звук на паузе — коснитесь экрана, чтобы он продолжился.';
    const T = TRADITIONS[this.aud ? this.aud.trad : this.trad];
    if (this.aud) return 'Слушаете: ' + T.ru + ' традиция — ' + (this.aud.title || 'знаки') + '. Потом — снова музыка партии.';
    if (this.moment) return 'Звучит: ' + this.moment.title + '.';
    if (!this.prefs.music) return 'Музыка выключена.';
    if (this.cur) return 'Звучит: ' + T.ru + ' традиция, «' + MOOD_RU[this.cur.mood] + '» — ' + this.cur.title.replace(/^[^:]+: /, '') + '.';
    return 'Тишина между пьесами (' + T.ru + ' традиция, «' + MOOD_RU[this.mm] + '»).';
  }
  paintNow() {
    const el = document.getElementById('mk-music-now');
    if (!el) return;
    const t = this.nowLine();
    if (t !== this.nowText) { this.nowText = t; el.textContent = t; }
  }

  stats() {
    const e = this.eng;
    const now = this.ctx ? this.ctx.currentTime : 0;
    return {
      available: !this.failed && !!(window.AudioContext || window.webkitAudioContext),
      context: this.ctx ? this.ctx.state : 'none', sampleRate: this.ctx ? this.ctx.sampleRate : 0, time: +now.toFixed(2),
      prefs: { ...this.prefs }, tradition: this.trad, wantTradition: this.wantTrad, era: this.era,
      mood: this.mm, wantMood: this.mood(), battleWindow: this.battleWin, ducked: !!this.duckOn,
      playing: this.cur ? { title: this.cur.title, mood: this.cur.mood, trad: this.cur.trad, left: +(this.cur.h.end - now).toFixed(1) } : null,
      nextIn: this.cur ? null : +(this.next - now).toFixed(1),
      moment: this.moment ? this.moment.title : null,
      audition: this.aud ? { ...this.aud } : null,
      scheduled: e ? e.stats.scheduled : 0, skipped: e ? e.stats.skipped : 0, errors: e ? e.stats.errors : 0, lastError: e ? e.stats.lastError : '',
      byVoice: e ? { ...e.stats.byVoice } : {}, pieces: e ? e.stats.pieces : 0,
      activeVoices: e ? e.voices.active : 0, peakVoices: e ? e.voices.peak : 0, handles: e ? e.handles.size : 0,
      stingers: { ...this.stings }, log: this.log.slice(-15),
    };
  }
}

// ── Раздел «Музыка и звук» листа «Ещё» (S18) ──
function settingsSection(D, { btn, section, esc }) {
  const p = D.prefs;
  const tog = (k, on, offRu) => `<button class="seg__b is-on" data-act="music-toggle" data-k="${k}" aria-label="${on ? 'Включено' : 'Выключено'}: сменить">${on ? 'Включена' : 'Выключена'}<small>${on ? offRu : 'включить'}</small></button>`;
  let html = '<table class="tbl tbl--set">'
    + `<tr><td>Музыка</td><td>${tog('music', p.music, 'выключить').replace('Включена', 'Играет').replace('Выключена', 'Молчит')}</td></tr>`
    + `<tr><td>Звуки: знаки событий, печати приказов</td><td>${tog('sfx', p.sfx, 'выключить').replace('Включена', 'Слышны').replace('Выключена', 'Молчат')}</td></tr>`
    + `<tr><td>Громкость</td><td><input id="mk-music-vol" type="range" min="0" max="100" step="5" value="${Math.round(p.vol * 100)}" aria-label="Громкость музыки и звуков" style="width:100%"></td></tr>`
    + '</table>'
    + `<p id="mk-music-now" class="note" role="status">${esc(D.nowLine())}</p>`
    + '<p class="note">Пробная партитура: сочиняется и звучит прямо в игре, по ладам и инструментам эпохи I (867–999) — лира, арфа, хор с органумом, рог, колокол. Живые записи придут позже. Звук начинается после касания; когда игра свёрнута, звук на паузе.</p>';
  let body = section('Музыка и звук', html);
  const cur = D.aud ? D.aud.trad : D.lastTried || D.trad;
  const tr = TRAD_IDS.map((id) => btn(TRADITIONS[id].ru + (id === D.wantTrad ? ' · в партии' : ''), 'music-try', { trad: id, what: 'peace' }, id === cur ? 'primary' : '', traditionWith(id, id === D.wantTrad ? D.wantAccent : '').era1)).join('');
  const moods = [['peace', 'Мир'], ['chant', 'Хор'], ['tension', 'Напряжение'], ['war', 'Война'], ['battle', 'Битва'], ['death', 'Смерть государя'], ['stingers', 'Знаки событий']];
  const ms = `<div class="grid2">${moods.map(([w, ru]) => btn(ru, 'music-try', { trad: cur, what: w })).join('')}${btn('Стоп', 'music-stop', {}, '', 'вернуться к музыке партии', !D.aud)}</div>`;
  body += section('Послушать традиции', tr + `<p class="note">Состояния традиции «${esc(TRADITIONS[cur].ru)}»:</p>` + ms);
  return body;
}

let D = null;
const NOOP = { onState() {}, onWindow() {}, stats: () => ({ available: false }), audition() {}, settingsHtml: () => '' };

/** Подключить музыку к игре. S — состояние приложения (window.MK), ACT — таблица действий, refreshSheet — перерисовать лист. */
export function initMusic({ S, ACT, refreshSheet }) {
  try {
    D = new Director(S);
    const api = {
      onState: (st) => { try { D.onState(st); } catch (e) { D.note('onState: ' + e.message); } },
      onWindow: (e) => { try { D.onWindow(e); } catch (err) { D.note('onWindow: ' + err.message); } },
      stats: () => D.stats(),
      audition: (t, w) => D.audition(t, w || 'peace'),
      stop: () => D.stopAudition(),
      settingsHtml: (h) => settingsSection(D, h),
      director: D,
    };
    S.music = api;
    // касание — разрешение на звук; первое же касание «Начать правление» / «Продолжить летопись» его даёт.
    // Слушатель не снимается: iOS переводит контекст в 'interrupted'/'suspended' (звонок, блокировка, другое приложение),
    // и вернуть звук можно только из касания (touchend/click/keydown). Когда звук идёт, обработчик — одна проверка.
    const gesture = () => { if (!D.ctx || D.ctx.state !== 'running') D.unlock(); };
    for (const ev of ['pointerdown', 'touchend', 'keydown', 'click']) document.addEventListener(ev, gesture, { capture: true, passive: true });
    document.addEventListener('visibilitychange', () => {
      if (!D.ctx) return;
      if (document.hidden) D.ctx.suspend().catch(() => {});
      else if (D.wanted()) D.ctx.resume().catch(() => {}); // где без касания нельзя — вернёт первое касание
      D.paintNow();
    });
    // приказы: печать при «принято», стук при отказе; решение Вести — каденция
    if (S.host && S.host.submit) {
      const orig = S.host.submit.bind(S.host);
      S.host.submit = async (cmd) => {
        const r = await orig(cmd);
        try { if (r && r.status === 'queued') D.onCommand(cmd, true); else if (r && r.status === 'rejected') D.onCommand(cmd, false); } catch (e) { /* звук не мешает приказу */ }
        return r;
      };
    }
    // свой вызов перерисовки: ползунок, оставшийся в фокусе после перетаскивания, не должен её отменять (app.js refreshSheet)
    const redraw = () => {
      try {
        if (!S.sheet || S.sheet.kind !== 'settings') return;
        const a = document.activeElement;
        if (a && a.id === 'mk-music-vol') a.blur();
        refreshSheet();
      } catch (e) { /* лист закрыт */ }
    };
    D.onAuditionEnd = redraw; // прослушивание кончилось само — «Стоп» гаснет
    Object.assign(ACT, {
      'music-toggle'(d) {
        D.prefs[d.k] = !D.prefs[d.k];
        D.save();
        if (D.prefs[d.k]) D.unlock();
        D.applyLevels();
        if (d.k === 'music' && !D.prefs.music && D.cur) { D.eng.stop(D.cur.h, 1); D.cur = null; }
        if (d.k === 'music' && D.prefs.music && D.ctx) D.next = D.ctx.currentTime + 1;
        D.syncSuspend();
        redraw();
      },
      'music-try'(d) { D.lastTried = d.trad; D.audition(d.trad, d.what); redraw(); },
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
