// Все обращения стола «Колонны» к ведущему (host) — здесь и только здесь (спецификация 22, §12.1–12.4).
//
// Стол спрашивает песочницу: query('sandbox_battle', { tale }) → объект боя §12.1; ходы — submit({ kind: 'sandbox_order', … })
// с телами battle_deploy / battle_order; прогноз расстановки — forecast('deploy_preview', …).
//
// Пока ведущий на 'sandbox_battle' не отвечает, проигрывается ЗАПИСЬ его ответов — record-web.json: те же объекты,
// что отдал бы ведущий, и список тел, которые запись принимает. Страница ничего не считает ни там, ни там: она берёт
// готовое «Надо», готовый разбор, готовые броски. Незаписанный ход запись отклоняет словами (как ведущий — { ok: false }).
//
//   const drv = await openLine(S, 'trial' | 'winchester_860', { sample })   // sample: true — не спрашивать ведущего
//   drv.mode      'host' | 'sample'
//   drv.battle    текущий объект боя (§12.1);  drv.report — итог (§12.2), когда бой решён
//   await drv.deploy({ cols, reserve } | { auto: true })   → { ok, error }
//   await drv.order({ order, col, unit, card })            → { ok, error }   (round и battle подставляются сами)
//   await drv.preview({ cols, reserve })                   → ответ deploy_preview или null
//   drv.takes(body)   — примет ли ведущий такой ход (у записи — записан ли он); у живого ведущего всегда true
//   await drv.restart()

const SAMPLE_URL = new URL('./record-web.json', import.meta.url);
let sampleDoc = null;
const loadSample = () => (sampleDoc || (sampleDoc = fetch(SAMPLE_URL).then((r) => { if (!r.ok) throw new Error('sample ' + r.status); return r.json(); })));

const isBattle = (x) => !!x && typeof x === 'object' && Array.isArray(x.cols) && Array.isArray(x.sides);
/** Ответ sandbox_battle: сам объект боя или обёртка { battle | state, report } — в спецификации не уточнено (см. CONTRACT-WEB.md, п. 6). */
function unwrap(ans) {
  if (isBattle(ans)) return { battle: ans, report: ans.report || null };
  for (const k of ['battle', 'state']) if (ans && isBattle(ans[k])) return { battle: ans[k], report: ans.report || ans[k].report || null };
  return null;
}
const withTimeout = (p, ms) => Promise.race([p, new Promise((_, no) => setTimeout(() => no(new Error('timeout')), ms))]);

// ── сравнение тел хода с записанными (порядок карт внутри Колонны не важен) ──
const sortNum = (a) => (a || []).map(Number).sort((x, y) => x - y);
function keyOf(body) {
  if (!body) return '';
  if (body.auto) return 'deploy:auto';
  if (body.cols) return 'deploy:' + JSON.stringify([body.cols.map(sortNum), sortNum(body.reserve)]);
  return 'order:' + JSON.stringify([body.round ?? null, body.order || 'none', body.col ?? null, body.unit ?? null, body.card ?? null]);
}

class SampleDriver {
  constructor(tale, rec) { this.mode = 'sample'; this.tale = tale; this.rec = rec; this.at = rec.start; }
  get node() { return this.rec.answers[this.at]; }
  get battle() { return this.node.battle; }
  get report() { return this.node.report || null; }
  find(body) { const k = keyOf(body); return (this.node.accepts || []).find((a) => keyOf(a.body) === k) || null; }
  takes(body) { return !!this.find(this.fill(body)); }
  fill(body) { return body.cols || body.auto ? body : { round: this.battle.round, ...body }; }
  async send(body) {
    const hit = this.find(this.fill(body));
    if (!hit) return { ok: false, error: body.cols ? 'В записи боя есть только строй воеводы. Нажмите «Как поставил воевода».' : 'Этого хода нет в записи боя. Доступные ходы подсвечены.' };
    this.at = hit.to;
    return { ok: true };
  }
  deploy(body) { return this.send(body); }
  order(body) { return this.send(body); }
  async preview(layout) {
    const k = keyOf(layout);
    const hit = (this.node.previews || []).find((p) => keyOf(p.body) === k);
    return hit ? hit.answer : null;
  }
  async restart() { this.at = this.rec.start; }
}

class HostDriver {
  constructor(S, tale, first) { this.mode = 'host'; this.S = S; this.tale = tale; this.battle = first.battle; this.report = first.report; }
  takes() { return true; }
  async pull() {
    const got = unwrap(await this.S.host.query('sandbox_battle', { tale: this.tale }));
    if (got) { this.battle = got.battle; this.report = got.report; }
    return !!got;
  }
  async send(body) {
    try {
      const ans = await this.S.host.submit({ kind: 'sandbox_order', tale: this.tale, battle: this.battle.id, ...body });
      const got = unwrap(ans);
      if (got) { this.battle = got.battle; this.report = got.report; } else await this.pull();
      return { ok: true };
    } catch (e) { return { ok: false, error: String((e && e.message) || e || 'Ведущий отклонил ход') }; }
  }
  deploy(body) { return this.send(body); }
  order(body) { return this.send({ round: this.battle.round, ...body }); }
  async preview(layout) {
    try { return await this.S.host.forecast('deploy_preview', { battle: this.battle.id, tale: this.tale, ...layout }); } catch (e) { return null; }
  }
  async restart() {
    try { const got = unwrap(await this.S.host.query('sandbox_battle', { tale: this.tale, state: 'start' })); if (got) { this.battle = got.battle; this.report = got.report; } } catch (e) { /* остаёмся на прежнем */ }
  }
}

// LIVE: стол ещё не переведён на настоящие вызовы ведущего (sandbox_order — запрос с полем state, см. CONTRACT.md); до тех пор играется запись.
const LIVE = false;
export async function openLine(S, tale, { sample = false } = {}) {
  if (LIVE && !sample && S && S.host && typeof S.host.query === 'function') {
    try {
      const first = unwrap(await withTimeout(S.host.query('sandbox_battle', { tale }), 4000));
      if (first && Number(first.battle.v) >= 2) return new HostDriver(S, tale, first);
    } catch (e) { /* ведущий такого запроса ещё не знает — играем запись */ }
  }
  const doc = await loadSample();
  const rec = doc.tales && doc.tales[tale];
  if (!rec) throw new Error('Нет записи боя: ' + tale);
  return new SampleDriver(tale, rec);
}
