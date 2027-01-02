// Доступ ролевого интерфейса к симуляции по договору `18` §18.5–§18.8: Query(«rp.*»), Forecast, Submit.
// Два режима: live — настоящий SimHost (Web Worker); fixture — ответы из fixtures.json (разработка и снимки без rp/sim).
// Оба режима отдают одну и ту же форму ответов, поэтому экраны о режиме не знают.

const clone = (o) => (o == null ? o : JSON.parse(JSON.stringify(o)));

/** Живой режим: тонкая обёртка над Host (js/host.js). */
export class LiveApi {
  constructor(host) { this.host = host; this.mode = 'live'; this.listeners = new Set(); }
  async query(view, args = {}) { return this.host.query(view, args); }
  async forecast(kind, args = {}) { return this.host.forecast(kind, args); }
  async submit(cmd) { return this.host.submit(cmd); }
  /** Работает ли ролевой модуль в этой сборке симуляции: вид rp.character правителя отвечает без ошибки. */
  async probe() {
    try { const r = await this.host.query('rp.character', {}); return !!(r && !r.error && r.person); } catch (e) { return false; }
  }
  on(fn) { this.listeners.add(fn); return () => this.listeners.delete(fn); }
  emit(ev) { for (const f of this.listeners) f(ev); }
}

/** Режим фикстур: состояние партии в памяти страницы; команды 49–57 и 48 меняют его так, как ответила бы симуляция. */
export class FixtureApi {
  constructor(data) {
    this.d = data; this.mode = 'fixture'; this.ruler = data.meta.player; this.listeners = new Set();
    this.state = { vow: {}, chosen: {}, schemes: clone(data.views['rp.schemes']), secrets: clone(data.views['rp.secrets']), succeeded: false };
  }
  static async load(url) {
    const r = await fetch(url);
    if (!r.ok) throw new Error('fixtures ' + r.status);
    return new FixtureApi(await r.json());
  }
  get meta() { return this.d.meta; }
  async probe() { return true; }
  on(fn) { this.listeners.add(fn); return () => this.listeners.delete(fn); }
  emit(ev) { for (const f of this.listeners) f(ev); }
  rulerKey() { return this.state.succeeded ? this.d.meta.heirAfter + '@871' : this.ruler; }

  async query(view, args = {}) {
    const V = this.d.views;
    switch (view) {
      case 'rp.character': {
        let id = args.id || this.rulerKey();
        if (this.state.succeeded && id === this.d.meta.heirAfter) id = this.rulerKey();
        const c = clone(V['rp.character'][id]);
        if (!c) return { error: 'unknown character ' + id };
        const vid = this.state.vow[id];
        if (vid) c.vow = this.vowState(vid, id);
        return c;
      }
      case 'rp.opinion': {
        const o = V['rp.opinion'][args.a + '>' + args.b];
        return o ? clone(o) : { error: 'no opinion ' + args.a + '>' + args.b };
      }
      case 'rp.interactions': return clone(V['rp.interactions'][args.target]) || { groups: [] };
      case 'rp.bonds': return clone(V['rp.bonds'][args.id || this.ruler]) || { bonds: [] };
      case 'rp.schemes': return clone(this.state.schemes);
      case 'rp.secrets': return clone(this.state.secrets);
      case 'rp.event': {
        const e = clone(V['rp.event'][String(args.instance)]);
        if (!e) return { error: 'unknown event instance ' + args.instance };
        const after = e.after; delete e.after;
        const ch = this.state.chosen[args.instance];
        if (ch != null) { e.chosen = ch; e.outcome = after && after[String(ch)] || null; }
        return e;
      }
      case 'rp.vow_offer': return clone(V['rp.vow_offer'][this.state.succeeded ? this.d.meta.heirAfter : this.ruler]);
      case 'rp.who_now': return clone(V['rp.who_now']);
      case 'rp.annals': {
        const a = clone(V['rp.annals']);
        if (args.from || args.to) a.years = a.years.filter((y) => (!args.from || y.year >= args.from) && (!args.to || y.year <= args.to));
        return a;
      }
      case 'rp.ruler_page': return clone(V['rp.ruler_page'][args.ruler || this.ruler]) || { error: 'no page' };
      case 'rp.memorable_deeds': return clone(V['rp.memorable_deeds'][args.character]) || { deeds: [] };
      case 'rp.occasion': return clone(V['rp.occasion'][args.target]) || {};
      case 'rp.court_circle': {
        const q = clone(V['rp.court_circle']);
        if (this.state.succeeded) q.circle = q.circle.filter((c) => c.person.id !== this.d.meta.heirAfter);
        return q;
      }
      default: return { error: 'unknown view ' + view };
    }
  }

  async forecast(kind, args = {}) {
    if (kind === 'interaction') {
      const f = this.d.forecast.interaction[args.action + '|' + args.target];
      return f ? clone(f) : { verdict: 'unknown', verdictRu: 'Прогноза нет', reasons: [], marks: [] };
    }
    if (kind === 'act_cost') {
      const e = this.d.views['rp.event'][String(args.instance)];
      const o = e && e.options[args.option];
      return o ? { marks: clone(o.marks), candle: clone(o.candle) } : { marks: [] };
    }
    return { error: 'unknown forecast ' + kind };
  }

  vowState(vid, who) {
    const v = this.d.vows[vid];
    const done = vid === 'vow.brothers_accord' && this.state.chosen[3] === 0 ? 1 : 0;
    return { id: vid, nameRu: v.nameRu, chronicle: v.chronicle, traitRu: v.traitRu,
      milestones: v.milestones.map((t, i) => ({ step: i + 1, textRu: t, done: i < done })) };
  }

  async submit(cmd) {
    const ok = (kind) => ({ status: 'queued', executeOn: this.d.meta.date, kind });
    switch (cmd.kind) {
      case 'choose_vow': {
        const who = this.state.succeeded ? this.d.meta.heirAfter + '@871' : this.ruler;
        if (this.state.vow[who]) return { status: 'rejected', reason: 'Зарок уже дан', detail: 'rp.vow_active' };
        this.state.vow[who] = cmd.vow;
        return ok('ChooseVow');
      }
      case 'abandon_vow': {
        const who = this.rulerKey();
        if (!this.state.vow[who]) return { status: 'rejected', reason: 'Зарока нет', detail: 'rp.no_vow' };
        delete this.state.vow[who];
        return ok('AbandonVow');
      }
      case 'choose_event_option': {
        if (this.state.chosen[cmd.instance] != null) return { status: 'rejected', reason: 'Решение уже принято', detail: 'event.decided' };
        this.state.chosen[cmd.instance] = cmd.option;
        const e = this.d.views['rp.event'][String(cmd.instance)];
        const o = e.options[cmd.option];
        const toasts = (o.remembers || []).map((r) => ({ kind: 'memory', textRu: r.person.name + ' запомнит это', person: r.person.id }));
        const aft = e.after && e.after[String(cmd.option)];
        if (aft && aft.vowRu && this.state.vow[this.ruler] === 'vow.brothers_accord') toasts.push({ kind: 'vow_milestone', textRu: aft.vowRu });
        this.emit({ rpToasts: toasts });
        return ok('ChooseEventOption');
      }
      case 'interact': {
        const f = this.d.forecast.interaction[cmd.action + '|' + cmd.target];
        if (f && f.verdict === 'no' && !cmd.hook) {
          this.emit({ rpToasts: [{ kind: 'refused', textRu: 'Отказ: ' + (f.onFailRu || 'не принял'), person: cmd.target }] });
        } else if (f) {
          this.emit({ rpToasts: [{ kind: 'accepted', textRu: f.onSuccessRu || 'Принято', person: cmd.target }] });
        }
        return ok('Interact');
      }
      case 'start_scheme': return ok('StartScheme');
      case 'scheme_decision': {
        const s = this.state.schemes.mine.find((x) => x.id === cmd.scheme);
        if (!s || !s.decision) return { status: 'rejected', reason: 'Решать пока нечего', detail: 'rp.no_decision_pending' };
        s.decision = false;
        if (cmd.choice === 'hasten') { s.monthsLeft = Math.max(1, s.monthsLeft - 3); s.riskPct += 15; }
        if (cmd.choice === 'lie_low') { s.monthsLeft += 3; s.riskPct = Math.max(5, s.riskPct - 15); }
        if (cmd.choice === 'abandon') this.state.schemes.mine = this.state.schemes.mine.filter((x) => x !== s);
        return ok('SchemeDecision');
      }
      case 'secret_decision': {
        const s = this.state.secrets.secrets.find((x) => x.id === cmd.secret);
        if (!s || s.decided) return { status: 'rejected', reason: 'Уже решено', detail: 'rp.already_decided' };
        s.decided = true; s.decisionRu = { hold: 'Держите в руке', reveal: 'Разглашена', keep: 'Сохранена' }[cmd.choice];
        if (cmd.choice === 'hold') this.state.secrets.hooks.push({ over: s.about, strong: false, labelRu: 'Услуга', cooldownRu: null });
        return ok('SecretDecision');
      }
      default: return { status: 'rejected', reason: 'Неизвестный приказ', detail: 'rp.unknown_kind' };
    }
  }

  /** Только фикстуры: перейти к смене роли (871, Этельред → Альфред), чтобы показать S22–S23. */
  succeed() { this.state.succeeded = true; }
}

export async function createApi({ host, mode = 'live', fixturesUrl } = {}) {
  if (mode === 'fixture') return FixtureApi.load(fixturesUrl || new URL('./fixtures.json', import.meta.url));
  return new LiveApi(host);
}
