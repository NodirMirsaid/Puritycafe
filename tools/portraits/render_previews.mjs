#!/usr/bin/env node
// Снимки превью PortraitGen (секции галереи): 940 px (рабочий стол) и телефон 390 px (DPR 1).
//   python3 -m http.server -d docs 8765 &     # модули грузятся только по http
//   node tools/portraits/render_previews.mjs [порт]
// Нужен playwright (npm i -g playwright) и Chrome/Chromium; путь к браузеру — CHROME (по умолчанию системный chromium из playwright).
import path from 'path';
import { fileURLToPath } from 'url';
import { createRequire } from 'module';

const here = path.dirname(fileURLToPath(import.meta.url));
const out = path.join(here, '../../docs/design-system/components/PortraitGen/previews');
const port = process.argv[2] || '8765';
const require = createRequire(import.meta.url);
let pw;
try { pw = require('playwright'); } catch (e) { pw = await import(path.join(process.execPath, '../../lib/node_modules/playwright/index.mjs')); }
const browser = await pw.chromium.launch(process.env.CHROME ? { executablePath: process.env.CHROME } : {});
const url = (q) => `http://localhost:${port}/design-system/components/PortraitGen/preview.html?${q}`;

async function shot(page, q, file, sel) {
  await page.goto(url(q));
  await page.waitForSelector('html[data-ready="1"]');
  await page.evaluate(() => document.fonts.ready);
  await page.waitForTimeout(200);
  // секция (или несколько подряд: «родство» — две) — снимок по их общей рамке
  const box = await page.evaluate((sel) => {
    const r = [...document.querySelectorAll(sel)].map((e) => e.getBoundingClientRect());
    const x = Math.min(...r.map((b) => b.left)), y = Math.min(...r.map((b) => b.top));
    return { x, y: y + scrollY, width: Math.max(...r.map((b) => b.right)) - x, height: Math.max(...r.map((b) => b.bottom)) - y };
  }, sel);
  await page.screenshot({ path: path.join(out, file), clip: box, fullPage: true });
  console.log('записано', file);
}

const desk = await browser.newPage({ viewport: { width: 980, height: 900 }, deviceScaleFactor: 1 });
for (const s of ['cast', 'ageing', 'costume', 'sizes']) await shot(desk, 'only=' + s, s + '.png', '#' + s);
await shot(desk, 'only=family', 'family.png', '.pg-sec');
await shot(desk, 'only=emotions&size=l', 'emotions.png', '#emotions');
const phone = await browser.newPage({ viewport: { width: 390, height: 1500 }, deviceScaleFactor: 1 });
await phone.goto(url('only=cast&size=s')); // на телефоне списки — размер S (06 §14.7)
await phone.waitForSelector('html[data-ready="1"]');
await phone.evaluate(() => document.fonts.ready);
await phone.screenshot({ path: path.join(out, 'phone-cast.png') });
console.log('записано phone-cast.png');
await shot(phone, 'only=costume&size=s', 'phone-costume.png', '#costume');
await browser.close();
