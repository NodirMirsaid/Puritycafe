// Связь главного потока с Web Worker симуляции. Один запрос за раз на «Advance» — кадр не шлёт новый, пока ждёт старый (17 §9.3).
export class Host {
  constructor() {
    this.worker = new Worker(new URL('./worker.js', import.meta.url), { type: 'module' });
    this.seq = 0;
    this.pending = new Map();
    this.worker.onmessage = (e) => {
      const { id, ok, result, error } = e.data;
      const p = this.pending.get(id);
      if (!p) return;
      this.pending.delete(id);
      if (!ok) { p.reject(new Error(error)); return; }
      let v;
      try { v = JSON.parse(result); } catch (err) { p.reject(err); return; }
      if (v && v.ok === false && v.error) { p.reject(new Error(v.error)); return; }
      p.resolve(v);
    };
    this.worker.onerror = (e) => { for (const p of this.pending.values()) p.reject(new Error(e.message || 'worker error')); this.pending.clear(); };
  }

  // onBusy(n) — сколько запросов к летописи сейчас в пути: интерфейс показывает «Летописец пишет…», если ответ задерживается
  call(op, args) {
    const p = new Promise((resolve, reject) => {
      const id = ++this.seq;
      this.pending.set(id, { resolve, reject, op });
      this.worker.postMessage({ id, op, args });
    });
    if (op !== 'advance' && this.onBusy) {
      this.busy = (this.busy || 0) + 1; this.onBusy(this.busy);
      const done = () => { this.busy--; this.onBusy(this.busy); };
      p.then(done, done);
    }
    return p;
  }

  boot() { return this.call('boot'); }
  init(o) { return this.call('init', o); }
  load(pack, save) { return this.call('load', { pack, save }); }
  advance(days) { return this.call('advance', { days }); }
  submit(cmd) { return this.call('submit', { cmd }); }
  query(view, args) { return this.call('query', { view, args }); }
  forecast(kind, args) { return this.call('forecast', { kind, args }); }
  async save() { const r = await this.call('save'); return JSON.stringify(r); }
  configure(settings) { return this.call('configure', { settings }); }
}
