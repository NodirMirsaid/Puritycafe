// Водитель боя мира для стола «Колонны»: те же вызовы, что у песочницы (host.js), но бой живёт в игре. Договор — CONTRACT.md §10.
//
//   query    battles, battle_log                     → объект боя (тот же, что в песочнице, плюс world{})
//   forecast deploy_preview { battle, cols, reserve }
//   submit   battle_deploy, battle_order             → приказ исполняется на следующий день
//
// Время. Приказ — это ещё не бросок: Наказ ждёт дня Круга (world.daysToRound). Пока стол открыт, часы игры стоят, поэтому
// водитель сам проживает дни до Круга — по одному, тем же ходом, что и любой приказ при стоящих часах (S.applyNowWar), — и
// после каждого дня зовёт onDay(): стол показывает, сколько осталось. Правил и чисел здесь нет.
//
//   const drv = await openLive(S, battleId)          идущий бой; нет такого — null
//   const drv = await openPast(S, logFrom)           прошедший бой из журнала войны; нет записи — Error
//   drv.live = true; drv.past — бой прошёл; drv.battle, drv.report — как у песочницы; drv.prev — стол в день перед Кругом
//   await drv.deploy(body), drv.order(body, onDay), drv.wait(onDay)   → { ok } | { ok: false, error }
//   drv.stop()                                       стол закрыли: дни больше не идут, бой ждёт в мире
import { SILENT, words, inTime, isBattle } from './host.js';

const MAX_DAYS = 60;   // сторож от вечного ожидания, а не правило: Круг короче
const DAY_MS = 420, ALL_MS = 1500; // день на столе виден, но всё ожидание — не дольше полутора секунд
const ENDED = 'Бой кончился без нового Круга: войска разошлись.'; // запасные слова: причину присылает ведущий (battle_off)
const pause = (ms) => new Promise((r) => setTimeout(r, ms));
const calm = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;

class Live {
  constructor(S) { this.S = S; this.live = true; this.past = false; this.battle = null; this.prev = null; this.id = null; this.resumed = false; this.stopped = false; }
  get report() { return (this.battle && this.battle.report) || null; }

  async read() {
    const list = await inTime(this.S.host.query('battles', {}));
    if (!Array.isArray(list)) throw new Error(SILENT);
    const b = list.find((x) => String(x.id) === String(this.id));
    if (b && isBattle(b)) { this.battle = b; return true; }
    return false;
  }
  async readPast(from) {
    const b = await inTime(this.S.host.query('battle_log', { from }));
    if (!isBattle(b)) throw new Error(words(b));
    this.battle = b; this.past = true;
  }

  async send(cmd) {
    let r;
    try { r = await inTime(this.S.host.submit(cmd)); } catch (e) { return { ok: false, error: words(e) }; }
    if (!r || r.status !== 'queued') return { ok: false, error: (r && r.reason) || SILENT };
    this.S.orders = (this.S.orders || 0) + 1; // автосохранение видит новый приказ
    return { ok: true };
  }

  /** Один день мира. done — ждать больше нечего (Круг сыгран, бой кончился или отказ). */
  async day(was, first) {
    const st = await this.S.applyNowWar();
    if (!st) return { done: true, ok: false, error: SILENT };
    const ev = st.events || [];
    const no = first && ev.find((e) => e.kind === 'command');
    const rep = ev.find((e) => e.kind === 'battle_report' && String(e.battle) === String(this.id));
    if (rep && rep.logFrom != null) { this.prev = this.battle; await this.readPast(rep.logFrom); return { done: true, ok: true }; }
    const prev = this.battle;
    if (!(await this.read())) { // бой распался без исхода: почему — говорит ведущий (событие battle_off), страница причин не знает
      const off = ev.find((e) => e.kind === 'battle_off' && String(e.battle) === String(this.id));
      return { done: true, ok: false, gone: true, error: (off && off.text) || ENDED };
    }
    if (no) return { done: true, ok: false, error: no.text || words(no) };
    if ((this.battle.rounds || []).length > was) { this.prev = prev; return { done: true, ok: true }; }
    return { done: false };
  }

  /** Дни до Круга: по одному, пока Бросок не лёг, бой не кончился или стол не закрыли. */
  async wait(onDay, first = false) {
    const was = (this.battle.rounds || []).length;
    const left = (this.battle.world && this.battle.world.daysToRound) || 1;
    const ms = calm() || this.S.autoplay ? 0 : Math.min(DAY_MS, ALL_MS / Math.max(1, left));
    if (onDay && left > 1) onDay(this.battle); // Наказ принят: «дни идут» видно сразу, а не после первого дня
    try {
      for (let i = 0; i < MAX_DAYS && !this.stopped; i++) {
        const [d] = await Promise.all([this.day(was, first && i === 0), pause(ms)]);
        if (d.done) return d;
        if (onDay && !this.stopped) onDay(this.battle);
      }
    } catch (e) { return { ok: false, error: words(e) }; }
    return this.stopped ? { ok: false, stopped: true, error: '' } : { ok: false, error: SILENT };
  }

  async deploy(body) {
    const r = await this.send(body.auto ? { kind: 'battle_deploy', battle: this.id, auto: true } : { kind: 'battle_deploy', battle: this.id, ...(body.formation ? { formation: body.formation } : { cols: body.cols, reserve: body.reserve }), ...(body.remember ? { remember: true } : {}) });
    if (!r.ok) return r;
    try {
      const d = await this.day((this.battle.rounds || []).length, true);
      return d.done ? d : { ok: true };
    } catch (e) { return { ok: false, error: words(e) }; }
  }
  async order(body, onDay) {
    const r = await this.send({ kind: 'battle_order', battle: this.id, round: this.battle.round, ...body });
    return r.ok ? this.wait(onDay, true) : r;
  }
  async preview(layout) {
    try { const a = await inTime(this.S.host.forecast('deploy_preview', { battle: this.id, cols: layout.cols, reserve: layout.reserve })); return a && !a.error && Array.isArray(a.cols) ? a : null; } catch (e) { return null; }
  }
  stop() { this.stopped = true; }
}

export async function openLive(S, id) {
  const drv = new Live(S);
  drv.id = id;
  try { return (await drv.read()) ? drv : null; } catch (e) { throw new Error(words(e)); }
}
export async function openPast(S, from) {
  const drv = new Live(S);
  try { await drv.readPast(from); } catch (e) { throw new Error(words(e)); }
  drv.id = drv.battle.id;
  return drv;
}
