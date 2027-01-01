// Водитель песочницы для стола «Колонны»: сказание и проба боя. Бой мира водит live.js с теми же вызовами. Договор — CONTRACT.md рядом.
//
// Вызовов три, все — запросы: журнал и мир игры их не видят.
//   query    sandbox_battle  { tale, seed? }            → объект боя
//   query    sandbox_order   { state, cols, reserve } | { state, auto: true }          — расстановка
//                            { state, round, order, col?, unit?, card? }               — Наказ на Круг
//   forecast deploy_preview  { state, cols, reserve }   → прогноз для строя, который игрок ещё двигает
//
// Вся память боя — поле state в ответе. Страница кладёт его в следующий вызов как есть и внутрь не заглядывает.
// Запасного боя нет: не ответил ведущий — стол показывает строку об ошибке.
//
//   const drv = await openLine(S, 'trial' | 'winchester_860')   // бросает Error со словами для экрана
//   drv.battle            текущий объект боя; drv.report — итог (battle.report), когда бой решён
//   await drv.deploy({ cols, reserve } | { auto: true })   → { ok } | { ok: false, error }
//   await drv.order({ order, col?, unit?, card? })         → { ok } | { ok: false, error }   (round подставляется сам)
//   await drv.preview({ cols, reserve })                   → ответ deploy_preview или null
//   drv.resumed           стол открыт на бое, который не доиграли: его state живёт до конца сеанса
//   await drv.restart()                                    → { ok } | { ok: false, error }: тот же бой, другие кости

export const SILENT = 'Ведущий не ответил. Попробуйте ещё раз.';
const WAIT_MS = 20000;
export const isBattle = (x) => !!x && typeof x === 'object' && Array.isArray(x.cols) && Array.isArray(x.sides);
// слова ведущего — по-русски; чужую (не русскую) ошибку рантайма игроку не показываем
export const words = (e) => { const t = e && (e.message || e.error || e); return typeof t === 'string' && /[а-яё]/i.test(t) ? t : SILENT; };
export const inTime = (p) => Promise.race([p, new Promise((_, no) => setTimeout(() => no(new Error(SILENT)), WAIT_MS))]);

// Без seed ведущий берёт сид игры: бой всегда один и тот же. Первый вход в сказание за сеанс — такой;
// каждый следующий бой («Ещё раз», повторный вход) страница просит с новым числом.
const seen = new Set();
// Недоигранный бой каждого сказания: стол закрыли — следующий вход продолжает его ({ state } в sandbox_battle).
const kept = new Map();
const newSeed = () => 1 + Math.floor(Math.random() * 2147483646);

class Line {
  constructor(S, tale) { this.S = S; this.tale = tale; this.battle = null; this.resumed = false; }
  get report() { return (this.battle && this.battle.report) || null; }

  /** Ответ ведущего: объект боя (может нести отказ refusalRu) или { error }. */
  take(ans) {
    if (!isBattle(ans)) return { ok: false, error: words(ans) };
    this.battle = ans;
    if (ans.decided) kept.delete(this.tale); else kept.set(this.tale, ans.state);
    return ans.refusalRu ? { ok: false, error: String(ans.refusalRu) } : { ok: true };
  }
  async ask(view, args) {
    try { return this.take(await inTime(this.S.host.query(view, args))); } catch (e) { return { ok: false, error: words(e) }; }
  }
  open(seed) { return this.ask('sandbox_battle', seed == null ? { tale: this.tale } : { tale: this.tale, seed }); }
  restart() { return this.open(newSeed()); }
  deploy(body) { return this.ask('sandbox_order', body.auto ? { state: this.battle.state, auto: true } : { state: this.battle.state, cols: body.cols, reserve: body.reserve }); }
  order(body) { return this.ask('sandbox_order', { state: this.battle.state, round: this.battle.round, ...body }); }
  async preview(layout) {
    try { const a = await inTime(this.S.host.forecast('deploy_preview', { state: this.battle.state, cols: layout.cols, reserve: layout.reserve })); return a && !a.error && Array.isArray(a.cols) ? a : null; } catch (e) { return null; }
  }
}

export async function openLine(S, tale) {
  if (!S || !S.host || typeof S.host.query !== 'function') throw new Error(SILENT);
  const drv = new Line(S, tale);
  if (kept.has(tale)) {
    const back = await drv.ask('sandbox_battle', { state: kept.get(tale) });
    if (back.ok) { drv.resumed = true; return drv; }
    if (back.error === SILENT) throw new Error(back.error);
    kept.delete(tale); // запись не подошла ведущему — новый бой
  }
  const res = await drv.open(seen.has(tale) ? newSeed() : null);
  seen.add(tale);
  if (!res.ok && !drv.battle) throw new Error(res.error);
  return drv;
}
