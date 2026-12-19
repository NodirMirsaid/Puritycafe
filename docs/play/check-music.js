#!/usr/bin/env node
// Проверка музыки прототипа (10 «Музыка, звук…», js/music/*):
//   1) теория — без браузера: лады диатоничны, ноты пьес в ладу традиции, нет мелодических тритонов и скачков шире
//      октавы, органум только в допустимых созвучиях, псалмовый тон по каркасу, темпы по 10 §3.6, голоса — только
//      разрешённые эпохе I (10 §3.1–3.5) и ничего из запретов 10 §1.3, «шотландский щипок» редок, длительности сцен;
//   2) --render DIR — оффлайн-рендер в headless Chromium (OfflineAudioContext) по WAV на традицию и состояние,
//      пик < −1 dBFS и не тишина.
//
//   node docs/play/check-music.js [--seeds 12] [--render /tmp/music]
'use strict';
const path = require('path');
const fs = require('fs');
const http = require('http');
const { pathToFileURL } = require('url');

const DOCS = path.resolve(__dirname, '..');
const arg = (name, def) => { const i = process.argv.indexOf('--' + name); return i > 0 ? process.argv[i + 1] : def; };
const SEEDS = Number(arg('seeds', '12'));
const RENDER = arg('render', '');
const fails = [];
let checks = 0;
const ok = (cond, msg) => { checks++; if (!cond) fails.push(msg); };

(async () => {
  const th = await import(pathToFileURL(path.join(__dirname, 'js/music/theory.js')));
  const tr = await import(pathToFileURL(path.join(__dirname, 'js/music/traditions.js')));
  const { SPACES } = await import(pathToFileURL(path.join(__dirname, 'js/music/voices.js')));
  const { MODES, inMode, psalmVerse, organum, checkOrganum, rng, hz, midi } = th;
  const { TRADITIONS, TRAD_IDS, ALLOWED_ERA1, FORBIDDEN, compose, vowels, traditionOf } = tr;

  // ── лады: диатоника без увеличенных секунд и хроматики (эпоха I, 10 §1.3) ──
  for (const [name, iv] of Object.entries(MODES)) {
    if (name.startsWith('penta') || name.startsWith('hexa')) continue;
    ok(iv.length === 7, name + ': 7 ступеней');
    const steps = iv.map((x, i) => (i === iv.length - 1 ? 12 : iv[i + 1]) - x);
    ok(steps.every((s) => s === 1 || s === 2), name + ': только тоны и полутоны (нет увеличенной секунды): ' + steps);
    ok(steps.filter((s) => s === 1).length === 2, name + ': два полутона');
  }
  for (const id of TRAD_IDS) {
    const T = TRADITIONS[id];
    for (const c of T.centres) ok(!!MODES[c.mode], id + ': лад ' + c.mode);
    ok(T.motif.every((x) => inMode(T.centres[0].final + x, T.centres[0].final, T.centres[0].mode)), id + ': лейтмотив в ладу');
  }
  // «Порфира» (10 §3.5): вершина — кварта над финалом
  ok(Math.max(...TRADITIONS.byzantine.motif) === 5, 'Порфира: восхождение на кварту');
  // пространства эпохи I (10 §2.2): деревянный зал и малая церковь — RT60 1,2–2,0 с; «Святая София» — отдельно
  for (const k of ['hall', 'church']) ok(SPACES[k].rt >= 1.2 && SPACES[k].rt <= 2.0, 'пространство ' + k + ': RT60 ' + SPACES[k].rt + ' вне 1,2–2,0');
  // тональные центры 10 §3.6
  const pc = (m) => ['C', 'C#', 'D', 'Eb', 'E', 'F', 'F#', 'G', 'Ab', 'A', 'Bb', 'B'][m % 12];
  const CENTRES = { english: ['D', 'G'], scottish: ['A', 'E'], irish: ['D', 'G'], italian: ['F', 'D'], byzantine: ['D', 'C'] };
  for (const id of TRAD_IDS) ok(TRADITIONS[id].centres.map((c) => pc(c.final)).join() === CENTRES[id].join(), id + ': ровно два центра ' + CENTRES[id] + ' (10 AU-06)');
  // матрица подписей (10 AC-04): стингер в центре звучащей пьесы — тот же финал и лад, все ноты в нём
  for (const id of TRAD_IDS) for (const c of TRADITIONS[id].centres) for (const st of ['event', 'decision', 'built', 'war_declared', 'alarm', 'peace_made', 'victory', 'defeat']) {
    const p = compose(id, st, 77, { centre: c });
    ok(p.final === c.final && p.mode === c.mode, id + '/' + st + ': подпись не в центре ' + pc(c.final) + ' ' + c.mode);
    for (const e of p.events) if (e.v !== 'bell' && e.v !== 'drum') for (const m of e.notes ? e.notes.map((n) => n.m) : e.ms || [e.m]) ok(inMode(m, c.final, c.mode), id + '/' + st + ': нота подписи ' + m + ' вне ' + c.mode);
  }
  // строй: A4 = 440, чистая квинта 3:2 от финала
  ok(Math.abs(hz(69) - 440) < 1e-9, 'A4 = 440 Гц');
  ok(Math.abs(hz(57, 50) / hz(50, 50) - 1.5) < 1e-9, 'пифагорейская квинта 3:2');
  ok(midi('D4') === 62 && midi('Bb3') === 58, 'имена нот');
  // псалмовый тон 1: интонация F–G–A, тенор A, конец на D
  const v1 = psalmVerse(rng(1), 1, 50).map((x) => x.m);
  ok(v1.slice(0, 3).join() === '53,55,57' && v1[v1.length - 1] === 50 && v1.includes(57), 'псалмовый тон 1: каркас');
  const v8 = psalmVerse(rng(2), 8, 55).map((x) => x.m);
  ok(v8[0] === 55 && v8[v8.length - 1] === 55 && v8.filter((m) => m === 60).length >= 6, 'псалмовый тон 8: тенор C, финал G');
  // органум: только унисон, секунда, терции, кварта; ни одного тритона
  for (let s = 0; s < 40; s++) {
    const line = th.genLine(rng(s), th.scale(50, 'dorian', 48, 64), { len: 10, start: 50, end: 50, peak: 57 });
    ok(checkOrganum(line, organum(line, 50)).length === 0, 'органум: ' + checkOrganum(line, organum(line, 50)).join('; '));
  }
  // культуры среза → традиции (10 §4.2)
  ok(traditionOf('anglo_saxon') === 'english' && traditionOf('irish') === 'irish' && traditionOf('pictish_gaelic') === 'scottish' && traditionOf('welsh') === 'irish' && traditionOf('greek') === 'byzantine' && traditionOf('lombard') === 'italian' && traditionOf('???') === 'english', 'культуры → традиции');
  ok(vowels('Gloria Patri').every((v) => 'aeiou'.includes(v)), 'тексты — только гласные');

  // ── пьесы ──
  const what = ['peace', 'tension', 'war', 'battle', 'death', 'event', 'decision', 'built', 'war_declared', 'alarm', 'peace_made', 'victory', 'defeat'];
  const forms = ['air', 'chant', 'flute', 'bowed'];
  let pieces = 0, snaps = 0, pairs = 0;
  // варианты: каждая традиция и её акценты (юг Италии — свой список голосов эпохи I, 10 §3.4)
  const variants = [];
  for (const id of TRAD_IDS) {
    variants.push({ id, accent: '', allowed: ALLOWED_ERA1[id] });
    for (const a of Object.keys(TRADITIONS[id].accents || {})) variants.push({ id, accent: a, allowed: ALLOWED_ERA1[id + '_' + a] });
  }
  ok(!ALLOWED_ERA1.italian.includes('horn') && !ALLOWED_ERA1.italian.includes('frame') && !ALLOWED_ERA1.italian.includes('oud'), 'Италия вне юга: ни рога, ни барабана, ни уда в эпохе I (10 §3.4)');
  ok(!ALLOWED_ERA1.italian_south.includes('horn'), 'юг Италии: рога в эпохе I нет');
  ok(tr.accentOf('sicilian') === 'south' && tr.accentOf('lombard') === 'south' && tr.accentOf('tuscan') === '' && tr.accentOf('italian') === '', 'акцент «юг»: сицилийцы и лангобарды');
  for (const { id, accent, allowed } of variants) {
    const T = tr.traditionWith(id, accent);
    for (let seed = 1; seed <= SEEDS; seed++) {
      for (const w of what) {
        const list = w === 'peace' ? forms.filter((f) => (f !== 'flute' || T.flute) && (f !== 'bowed' || id === 'byzantine')).map((f) => compose(id, w, seed * 1009 + 7, { form: f, accent })) : [compose(id, w, seed * 1009 + 7, { accent })];
        for (const p of list) {
          pieces++;
          const tag = id + (accent ? '(' + accent + ')' : '') + '/' + w + '/' + p.meta.title + '/#' + seed;
          // голоса: только разрешённые эпохе I, ничего из запретов
          for (const v of p.voices) {
            ok(allowed.includes(v), tag + ': голос не из эпохи I — ' + v);
            ok(!FORBIDDEN.includes(v), tag + ': запрещённый инструмент ' + v);
          }
          // церковь Византии — без инструментов (только хор, исон, симандр — 10 §3.5); орган — нигде
          if (id === 'byzantine' && /Свет тихий/.test(p.meta.title)) ok(p.voices.every((v) => ['choir', 'cantor', 'ison', 'simantron'].includes(v)), tag + ': инструмент в церкви');
          // темп 10 §3.6
          const rangeKey = w === 'death' ? 'mourn' : T.bpm[w] ? w : null;
          if (rangeKey) ok(p.bpm >= T.bpm[rangeKey][0] && p.bpm <= T.bpm[rangeKey][1], tag + ': темп ' + p.bpm + ' вне ' + T.bpm[rangeKey]);
          // длительности
          if (w === 'peace') ok(p.dur >= 25 && p.dur <= 120, tag + ': длительность мирной пьесы ' + p.dur.toFixed(0));
          // сцена смерти вместе со вступлением дирижёра (1,3 с, music.js greatMoment) — не длиннее 30 с (10 §6.1)
          if (w === 'death') ok(p.dur + 1.3 <= 30, tag + ': сцена смерти со вступлением > 30 с: ' + (p.dur + 1.3).toFixed(1));
          // ирландская смерть — арфа и плач, без латинского мужского хора (10 §6.3)
          if (w === 'death' && id === 'irish') ok(!p.voices.includes('choir') && p.voices.includes('keen') && p.voices.includes('harp'), tag + ': ирландская смерть — арфа и плач без хора');
          if (p.stinger) ok(p.dur <= 6.5, tag + ': стингер ≤ 6 с: ' + p.dur.toFixed(1));
          ok(p.events.length > 0, tag + ': пустая пьеса');
          // высоты: всё звучит в ладу традиции (колокола неармоничны — вне проверки)
          for (const e of p.events) {
            if (e.v === 'bell' || e.v === 'drum') continue;
            const ms = e.notes ? e.notes.map((n) => n.m) : e.ms ? e.ms : [e.m];
            for (const m of ms) ok(inMode(m, p.final, p.mode), tag + ': нота ' + m + ' вне лада ' + p.mode);
            if (e.notes) for (const n of e.notes) if (n.vow) ok('aeiou'.includes(n.vow), tag + ': гласная ' + n.vow);
            if (e.f) ok(e.f > 50 && e.f < 4000, tag + ': частота ' + e.f);
          }
          // мелодия: нет тритонов и скачков шире октавы — в линиях и в ведущем щипке
          const lines = p.events.filter((e) => e.v === 'line' && !e.organal);
          const lead = p.events.filter((e) => e.v === 'pluck' && !e.acc).sort((a, b) => a.t - b.t);
          const seqs = lines.map((l) => l.notes);
          if (lead.length) seqs.push(lead.map((e) => ({ m: e.m, t: e.t, d: 0.5 })));
          for (const sq of seqs) {
            for (let i = 1; i < sq.length; i++) {
              const gap = sq[i].t - sq[i - 1].t;
              if (gap > 1.6) continue; // через паузу фразы — новая мысль
              const leap = Math.abs(sq[i].m - sq[i - 1].m);
              ok(leap !== 6, tag + ': мелодический тритон ' + sq[i - 1].m + '→' + sq[i].m);
              ok(leap <= 12, tag + ': скачок шире октавы');
            }
          }
          // органум: голос органалис против главного — только 0, 2, 3, 4, 5 (и октава)
          for (const o of p.events.filter((e) => e.organal)) {
            const pr = p.events.find((e) => e.v === 'line' && !e.organal && e.t === o.t && e.notes.length === o.notes.length);
            if (pr) ok(checkOrganum(pr.notes.map((n) => n.m), o.notes.map((n) => n.m)).length === 0, tag + ': органум');
          }
          // «шотландский щипок» (коротко-долго) — редкое украшение (10 §1.3)
          if (id === 'scottish' && w === 'peace' && lead.length > 4) {
            for (let i = 2; i < lead.length; i++) {
              const a = lead[i - 1].t - lead[i - 2].t, b = lead[i].t - lead[i - 1].t;
              pairs++;
              if (a < 0.3 && b > a * 2.5 && a > 0.05) snaps++;
            }
          }
        }
      }
    }
  }
  ok(pairs === 0 || snaps / pairs < 0.05, 'шотландский щипок редок: ' + snaps + '/' + pairs);
  console.log('[music] теория: пьес ' + pieces + ', проверок ' + checks + ', провалов ' + fails.length);

  // ── рендер ──
  if (RENDER) {
    const { chromium } = require('playwright');
    fs.mkdirSync(RENDER, { recursive: true });
    const srv = http.createServer((req, res) => {
      const p = decodeURIComponent(new URL(req.url, 'http://x').pathname);
      const file = path.join(DOCS, p);
      if (!file.startsWith(DOCS) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end(); return; }
      res.writeHead(200, { 'Content-Type': file.endsWith('.js') ? 'text/javascript' : file.endsWith('.html') ? 'text/html' : 'application/octet-stream' });
      fs.createReadStream(file).pipe(res);
    });
    await new Promise((r) => srv.listen(0, '127.0.0.1', r));
    const browser = await chromium.launch();
    const page = await browser.newPage();
    page.on('pageerror', (e) => fails.push('pageerror: ' + e.message));
    await page.goto('http://127.0.0.1:' + srv.address().port + '/play/sw.js');
    const jobs = [
      ...TRAD_IDS.map((t) => ({ name: 'trad-' + t, items: [{ trad: t, what: 'peace', seed: 101, form: t === 'italian' || t === 'byzantine' ? 'chant' : 'air' }], sec: 30 })),
      ...TRAD_IDS.map((t) => ({ name: 'trad-' + t + '-2', items: [{ trad: t, what: 'peace', seed: 202, form: { english: 'chant', scottish: 'flute', irish: 'flute', italian: 'air', byzantine: 'bowed' }[t], accent: t === 'italian' ? 'south' : '' }], sec: 30 })),
      ...['peace', 'tension', 'war', 'battle', 'death'].map((s) => ({ name: 'state-english-' + s, items: [{ trad: 'english', what: s, seed: 505 }], sec: 30 })),
      ...['scottish', 'irish', 'italian', 'byzantine'].map((t) => ({ name: 'state-' + t + '-war', items: [{ trad: t, what: 'war', seed: 606 }], sec: 30 })),
      { name: 'state-italian-south-war', items: [{ trad: 'italian', what: 'war', seed: 606, accent: 'south' }], sec: 30 },
      { name: 'state-italian-battle', items: [{ trad: 'italian', what: 'battle', seed: 707 }], sec: 30 },
      ...['irish', 'italian'].map((t) => ({ name: 'state-' + t + '-death', items: [{ trad: t, what: 'death', seed: 505 }], sec: 30 })),
      { name: 'stingers-italian', items: ['event', 'decision', 'built', 'war_declared', 'alarm', 'peace_made', 'victory', 'defeat'].map((w, k) => ({ trad: 'italian', what: w, seed: 9, at: 0.2 + k * 3.6, bus: 'sfx' })), sec: 30 },
      { name: 'stingers-english', items: ['event', 'decision', 'built', 'war_declared', 'alarm', 'peace_made', 'victory', 'defeat'].map((w, k) => ({ trad: 'english', what: w, seed: 9, at: 0.2 + k * 3.6, bus: 'sfx' })), sec: 30 },
    ];
    const rows = [];
    for (const job of jobs) {
      const r = await page.evaluate(async (job) => {
        const T = await import('/play/js/music/traditions.js');
        const E = await import('/play/js/music/engine.js');
        const items = job.items.map((it) => ({ piece: T.compose(it.trad, it.what, it.seed, { form: it.form, accent: it.accent }), at: it.at || 0.05, bus: it.bus }));
        const t0 = performance.now();
        const { buf, stats } = await E.renderOffline(OfflineAudioContext, items, job.sec, 44100);
        const lv = E.levels(buf);
        const enc = (d) => { const a = new Int16Array(d.length); for (let i = 0; i < d.length; i++) a[i] = Math.max(-32768, Math.min(32767, Math.round(d[i] * 32767))); let s = ''; const u = new Uint8Array(a.buffer); for (let i = 0; i < u.length; i += 0x8000) s += String.fromCharCode.apply(null, u.subarray(i, i + 0x8000)); return btoa(s); };
        return { lv, errors: stats.errors, lastError: stats.lastError, ms: Math.round(performance.now() - t0), titles: items.map((i) => i.piece.meta.title).join(' | '), L: enc(buf.getChannelData(0)), R: enc(buf.getChannelData(1)) };
      }, job);
      const dec = (s) => { const b = Buffer.from(s, 'base64'); return new Int16Array(b.buffer, b.byteOffset, b.length / 2); };
      const L = dec(r.L), R = dec(r.R);
      const b = Buffer.alloc(44 + L.length * 4);
      b.write('RIFF', 0); b.writeUInt32LE(36 + L.length * 4, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(2, 22);
      b.writeUInt32LE(44100, 24); b.writeUInt32LE(44100 * 4, 28); b.writeUInt16LE(4, 32); b.writeUInt16LE(16, 34); b.write('data', 36); b.writeUInt32LE(L.length * 4, 40);
      for (let i = 0; i < L.length; i++) { b.writeInt16LE(L[i], 44 + i * 4); b.writeInt16LE(R[i], 46 + i * 4); }
      fs.writeFileSync(path.join(RENDER, job.name + '.wav'), b);
      const row = { name: job.name, peakDb: +r.lv.peakDb.toFixed(2), rmsDb: +r.lv.rmsDb.toFixed(1), renderMs: r.ms, titles: r.titles };
      rows.push(row);
      console.log('[music] ' + row.name.padEnd(26) + ' пик ' + row.peakDb + ' dBFS, RMS ' + row.rmsDb + ' dBFS — ' + row.titles);
      ok(r.errors === 0, job.name + ': ошибки синтеза ' + r.lastError);
      ok(r.lv.peakDb < -1, job.name + ': пик ' + r.lv.peakDb.toFixed(2) + ' dBFS ≥ −1');
      ok(r.lv.rmsDb > -40, job.name + ': почти тишина (' + r.lv.rmsDb.toFixed(1) + ' dBFS)');
    }
    fs.writeFileSync(path.join(RENDER, 'levels.json'), JSON.stringify(rows, null, 2));
    await browser.close();
    srv.close();
  }

  for (const f of fails.slice(0, 40)) console.log('  ✗ ' + f);
  if (fails.length > 40) console.log('  … ещё ' + (fails.length - 40));
  console.log(fails.length ? '[music] ПРОВАЛ: ' + fails.length : '[music] OK');
  process.exit(fails.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
