#!/usr/bin/env node
// Проверки генератора портретов (без браузера):
//   node tools/portraits/test_portrait.mjs            — проверки
//   node tools/portraits/test_portrait.mjs --vectors  — плюс перезапись тест-векторов ДНК для порта на C#
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';
import * as MK from '../../docs/design-system/components/PortraitGen/portrait.js';
import { CAST } from '../../docs/design-system/components/PortraitGen/cast-bi867.js';

const here = path.dirname(fileURLToPath(import.meta.url));
let fails = 0;
function ok(cond, msg) { if (!cond) { fails++; console.log('FAIL', msg); } else console.log('ok  ', msg); }

// 1. Детерминизм и формат ДНК
const d1 = MK.dnaFromId('ch.alfred', { culture: 'anglo_saxon' });
ok(MK.encodeDNA(d1) === MK.encodeDNA(MK.dnaFromId('ch.alfred', { culture: 'anglo_saxon' })), 'dnaFromId детерминирован');
ok(MK.encodeDNA(MK.decodeDNA(MK.encodeDNA(d1))) === MK.encodeDNA(d1) && MK.encodeDNA(d1).length === 32, 'ДНК: 16 байт = 32 hex, кодирование обратимо');
const o = { id: 'ch.alfred', culture: 'anglo_saxon', sex: 'm', age: 30, rank: 'king', px: 256 };
ok(MK.render(d1, o) === MK.render(d1, Object.assign({}, o)), 'render детерминирован (байт в байт)');

// 2. Наследование: каждый ген ребёнка — от отца или матери, кроме редких мутаций
const D = MK.resolveCast(CAST);
let genes = 0, fromParents = 0;
for (const c of CAST) if (c.father && c.mother && D[c.father] && D[c.mother] && !c.dna) {
  for (let i = 0; i < 16; i++) { genes++; if (D[c.id][i] === D[c.father][i] || D[c.id][i] === D[c.mother][i]) fromParents++; }
}
ok(genes > 0 && fromParents / genes > 0.9, 'наследование: ' + fromParents + ' из ' + genes + ' генов совпадают с отцом или матерью');
const sib = ['ch.aethelred_i', 'ch.alfred', 'ch.aethelswith'].map((id) => D[id]);
let shared = 0; for (let i = 0; i < 16; i++) if (sib[0][i] === sib[1][i]) shared++;
ok(shared >= 4, 'братья Этельред I и Альфред делят ' + shared + ' генов из 16');

// 3. Бюджет размера и корректность SVG по всему составу
function wellFormed(s) {
  const st = []; const re = /<(\/?)([a-zA-Z]+)[^>]*?(\/?)>/g; let m;
  while ((m = re.exec(s))) { if (m[3]) continue; if (m[1]) { if (st.pop() !== m[2]) return false; } else st.push(m[2]); }
  return st.length === 0;
}
for (const px of [64, 128, 256]) {
  let sum = 0, max = 0, bad = 0, ids = 0;
  for (const c of CAST) {
    const age = c.born != null ? Math.max(0, 867 - c.born) : 30;
    const s = MK.render(D[c.id], { id: c.id, culture: c.culture, sex: c.sex, age, rank: c.rank, px, house: { color: '#b42e28' } });
    sum += s.length; max = Math.max(max, s.length);
    if (!wellFormed(s) || /NaN|undefined/.test(s)) bad++;
    const defsIds = (s.match(/ id="([^"]+)"/g) || []); ids += defsIds.length - new Set(defsIds).size;
  }
  const avg = Math.round(sum / CAST.length);
  ok(bad === 0, px + ' px: все ' + CAST.length + ' SVG корректны (без NaN/undefined, теги закрыты)');
  ok(ids === 0, px + ' px: id внутри SVG не повторяются');
  ok(avg <= 15500 && max <= 19000, px + ' px: средний ' + avg + ' Б, максимум ' + max + ' Б (бюджет ≈ 15 КБ)');
}

// 4. Историчность костюма
const bishop = MK.persona({ id: 'x', culture: 'anglo_saxon', sex: 'm', age: 50, rank: 'bishop' }, MK.genes(d1));
ok(bishop.hair === 'tonsure' && bishop.tonsure === 'roman' && bishop.headwear === 'none', 'епископ 867: римская тонзура, без митры');
const dane = MK.persona({ id: 'x', culture: 'norse_danish', sex: 'm', age: 30, rank: 'chieftain', helmet: true }, MK.genes(d1));
ok(dane.headwear === 'helmet', 'шлем по запросу (купол с наносником, без рогов)');
const wife = MK.persona({ id: 'x', culture: 'anglo_saxon', sex: 'f', age: 30, rank: 'noblewoman', married: true }, MK.genes(d1));
ok(wife.hair === 'veil', 'замужняя англосаксонка — в покрывале');
// ревью map/portraits-rev: латинское духовенство IX в. брилось (письмо Николая I, 867; Ратрамн, 868)
let bearded = 0, clergyN = 0;
for (const c of CAST) if (['archbishop', 'bishop', 'abbot', 'priest', 'monk'].includes(c.rank)) {
  clergyN++; if (MK.persona({ id: c.id, culture: c.culture, sex: c.sex, age: 50, rank: c.rank }, MK.genes(D[c.id])).beard !== 'none') bearded++;
}
ok(clergyN > 0 && bearded === 0, 'духовенство 867 бритое: ' + clergyN + ' клириков состава, с бородой — ' + bearded);
const nun = MK.describe(d1, { id: 'x', culture: 'anglo_saxon', sex: 'f', age: 40, rank: 'nun' });
ok(nun.hair === 'veil', 'монахиня — в покрывале');
ok(MK.render(d1, { id: 'x', culture: 'anglo_saxon', sex: 'f', age: 40, rank: 'nun', px: 256 }).length < 19000, 'монахиня: SVG в бюджете');

// 5. Тест-векторы для порта на C# (hash32, mulberry32, dnaFromId, inheritDNA)
const vec = {
  note: 'Эталон для порта генетики портрета на C#: см. README PortraitGen, раздел «ДНК». Пересчитать: node tools/portraits/test_portrait.mjs --vectors',
  hash32: ['', 'a', 'ch.alfred', 'dna:ch.alfred', 'Æþelræd'].map((s) => [s, MK.hash32(s)]),
  mulberry32: [0, 1, 0xdeadbeef].map((seed) => { const r = MK.rng(seed); return [seed, [0, 1, 2, 3, 4].map(() => Math.floor(r() * 4294967296))]; }),
  dnaFromId: [['ch.alfred', 'anglo_saxon', null], ['ch.imar', 'norse_danish', 'dyn.uimair'], ['ch.rhodri_mawr', 'welsh', 'dyn.merfyn'], ['x', 'irish', null]]
    .map(([id, culture, family]) => ({ id, culture, family, dna: MK.encodeDNA(MK.dnaFromId(id, { culture, family })) })),
  inheritDNA: [['ch.aethelflaed', 'ch.alfred', 'ch.ealhswith']].map(([id, f, m]) => ({ id, father: MK.encodeDNA(D[f]), mother: MK.encodeDNA(D[m]), child: MK.encodeDNA(MK.inheritDNA(id, D[f], D[m])) }))
};
const vf = path.join(here, 'portrait-dna-vectors.json');
if (process.argv.includes('--vectors')) { fs.writeFileSync(vf, JSON.stringify(vec, null, 1) + '\n'); console.log('записано', path.relative(process.cwd(), vf)); }
else if (fs.existsSync(vf)) ok(JSON.stringify(JSON.parse(fs.readFileSync(vf, 'utf8'))) === JSON.stringify(vec), 'тест-векторы ДНК совпадают с ' + path.basename(vf));

console.log(fails ? fails + ' проверок не прошли' : 'все проверки прошли');
process.exit(fails ? 1 : 0);
