// Web Worker с рантаймом .NET (17 §9.1): главный поток рисует карту и ловит касания, здесь живёт симуляция.
// Протокол: {id, op, args} → {id, ok, result | error}. Результаты хоста — строки JSON, их разбирает главный поток.
import { dotnet } from '../_framework/dotnet.js';

let exports = null;
let bundle = null;
const booting = (async () => {
  const t0 = performance.now();
  const { getAssemblyExports, getConfig, runMain } = await dotnet.create();
  const name = getConfig().mainAssemblyName;
  exports = (await getAssemblyExports(name)).MK.Web.SimHost;
  await runMain(name, []);
  return Math.round(performance.now() - t0);
})();

async function getBundle(pack) {
  if (!bundle) {
    // no-cache: рантайм .NET сверяется с сервером сам; правила — тоже, иначе после обновления новый движок читал бы старый баланс из кеша
    const r = await fetch(new URL('../data/bundle-' + pack + '.json', import.meta.url), { cache: 'no-cache' });
    if (!r.ok) throw new Error('bundle ' + r.status);
    bundle = await r.text();
  }
  return bundle;
}

const ops = {
  async boot() { return JSON.stringify({ ok: true, bootMs: await booting }); },
  async init({ pack, seed, mode, difficulty }) { await booting; return exports.Init(await getBundle(pack), pack, String(seed), mode, difficulty); },
  async load({ pack, save }) { await booting; return exports.Load(await getBundle(pack), save); },
  async advance({ days }) {
    const t0 = performance.now();
    const r = exports.Advance(days);
    const ms = performance.now() - t0;
    return r.slice(0, -1) + ',"ms":' + ms.toFixed(1) + '}';
  },
  async submit({ cmd }) { return exports.Submit(JSON.stringify(cmd)); },
  async query({ view, args }) { return exports.Query(view, JSON.stringify(args || {})); },
  async forecast({ kind, args }) { return exports.Forecast(kind, JSON.stringify(args || {})); },
  async save() { return exports.Save(); },
  async configure({ settings }) { return exports.Configure(JSON.stringify(settings)); },
};

self.onmessage = async (e) => {
  const { id, op, args } = e.data;
  try {
    if (!ops[op]) throw new Error('unknown op ' + op);
    const result = await ops[op](args || {});
    self.postMessage({ id, ok: true, result });
  } catch (err) {
    self.postMessage({ id, ok: false, error: String(err && err.stack || err) });
  }
};
