/* Medieval Kingdoms — прототип v2 (s4/proto2). Ванильный JS без сборки.
   Данные: data/bi-867.json и data/bi-1066.json (tools/mk-export: content/<пакет> + симуляция N лет с жизненным циклом: рождения, смерти, наследование), data/h01.json (узлы цепочки H-01,
   09 §C.2), data/cards.json (карты Руки, 09 §B.12). Береговая линия: ../design-system/_build/bi_map.txt.
   Состояние прототипа (валюты игрока, Печати, Летопись) живёт только в памяти страницы. */
'use strict';

(function () {
  // ───────────────────────────────────────────── утилиты
  const $ = (sel, root) => (root || document).querySelector(sel);
  const $$ = (sel, root) => Array.from((root || document).querySelectorAll(sel));
  const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const icon = (name, cls) => `<i class="mk-i mk-i--${name}${cls ? ' ' + cls : ''}" aria-hidden="true"></i>`;
  const NNBSP = '\u202F';
  const MINUS = '\u2212';

  /** Число по-русски: тысячи через узкий неразрывный пробел, дробь через запятую, минус — U+2212. */
  function fmt(x, decimals) {
    const d = decimals == null ? 0 : decimals;
    const neg = x < 0;
    const v = Math.abs(x);
    let s = v.toFixed(d);
    let [int, frac] = s.split('.');
    int = int.replace(/\B(?=(\d{3})+(?!\d))/g, NNBSP);
    if (frac && /^0+$/.test(frac)) frac = null;
    s = frac ? int + ',' + frac : int;
    return (neg && v >= Math.pow(10, -d) / 2 ? MINUS : '') + s;
  }
  const fmtSigned = (x, d) => (x > 0 ? '+' : '') + fmt(x, d);
  const signCls = (x) => (x > 0 ? 'mk-good' : x < 0 ? 'mk-bad' : '');

  /** FNV-1a 32 для стабильных «случайных» оттенков державных цветов. */
  function fnv(s) {
    let h = 0x811c9dc5;
    for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; }
    return h >>> 0;
  }

  // ───────────────────────────────────────────── юлианский календарь
  function jdn(y, m, d) {
    const a = Math.floor((14 - m) / 12);
    const yy = y + 4800 - a;
    const mm = m + 12 * a - 3;
    return d + Math.floor((153 * mm + 2) / 5) + 365 * yy + Math.floor(yy / 4) - 32083;
  }
  function ymd(j) {
    const c = j + 32082;
    const d = Math.floor((4 * c + 3) / 1461);
    const e = c - Math.floor((1461 * d) / 4);
    const m = Math.floor((5 * e + 2) / 153);
    return { y: d - 4800 + Math.floor(m / 10), m: m + 3 - 12 * Math.floor(m / 10), d: e - Math.floor((153 * m + 2) / 5) + 1 };
  }
  const parseDate = (s) => { const [y, m, d] = s.split('-').map(Number); return jdn(y, m, d); };
  const MONTHS_GEN = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];
  const MONTHS_NOM = ['январь', 'февраль', 'март', 'апрель', 'май', 'июнь', 'июль', 'август', 'сентябрь', 'октябрь', 'ноябрь', 'декабрь'];
  const SEASONS = ['зима', 'весна', 'лето', 'осень'];
  function fmtDate(j, precision) {
    const t = ymd(j);
    if (precision === 'year') return `${t.y} г.`;
    if (precision === 'month') return `${MONTHS_NOM[t.m - 1]} ${t.y}`;
    return `${t.d} ${MONTHS_GEN[t.m - 1]} ${t.y}`;
  }
  /** EDTF → по-русски, без выдумывания точности: «ок. 847», «не ранее 874», «870 или 871». */
  function fmtEdtf(e) {
    if (!e || e === 'XXXX') return 'неизв.';
    const y = (s) => String(Number(s));
    let m;
    if ((m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(e))) return `${Number(m[3])} ${MONTHS_GEN[Number(m[2]) - 1]} ${y(m[1])}`;
    if ((m = /^(\d{4})-(\d{2})$/.exec(e))) return `${MONTHS_NOM[Number(m[2]) - 1]} ${y(m[1])}`;
    if ((m = /^(\d{4})~$/.exec(e))) return `ок. ${y(m[1])}`;
    if ((m = /^(\d{4})\?$/.exec(e))) return `${y(m[1])}?`;
    if ((m = /^(\d{4})%$/.exec(e))) return `ок. ${y(m[1])}?`;
    if ((m = /^(\d{4})$/.exec(e))) return y(m[1]);
    if ((m = /^\[\.\.(\d{4})\]$/.exec(e))) return `не позднее ${y(m[1])}`;
    if ((m = /^\[(\d{4})\.\.\]$/.exec(e))) return `не ранее ${y(m[1])}`;
    if ((m = /^\[(\d{4})\.\.(\d{4})\]$/.exec(e))) return `${y(m[1])}–${y(m[2])}`;
    if ((m = /^\[(\d{4}),(\d{4})\]$/.exec(e))) return `${y(m[1])} или ${y(m[2])}`;
    return e;
  }
  const precisionOfRule = (rule) => (rule === 'exact' || rule === 'tradition_day' ? 'day' : rule === 'month_mid' ? 'month' : 'year');

  // ───────────────────────────────────────────── словари интерфейса
  const SKILLS = [['diplomacy', 'Слово'], ['martial', 'Меч'], ['stewardship', 'Хозяйство'], ['intrigue', 'Тень'], ['learning', 'Книга'], ['prowess', 'Удаль']];
  const CULTURES = { anglo_saxon: 'англосаксонская', norse_danish: 'датская', norse_gaelic: 'норвежско-гэльская', pictish_gaelic: 'пиктско-гэльская', cumbric: 'кумбрийская', welsh: 'валлийская', cornish: 'корнская', irish: 'ирландская', norman: 'нормандская', norwegian: 'норвежская', scottish_gaelic: 'шотландско-гэльская', anglo_danish: 'англо-датская', frankish: 'франкская', danish: 'датская' };
  const CULTURE_TOKEN = { anglo_saxon: '--realm-wessex', norse_danish: '--her-sable', norse_gaelic: '--her-azure', pictish_gaelic: '--realm-alba', cumbric: '--realm-mercia', welsh: '--her-gules', cornish: '--realm-east-anglia', irish: '--her-vert', norman: '--her-gules', norwegian: '--her-azure', scottish_gaelic: '--realm-alba', anglo_danish: '--her-sable', frankish: '--her-purpure', danish: '--her-sable' };
  const FAITHS = { chr_united: 'христианство', norse: 'северное язычество', chr_latin: 'латинское христианство', chr_greek: 'греческое христианство' };
  const LANGS = { ang: 'др.-англ.', sga: 'др.-ирл.', owl: 'др.-валл.', wlm: 'ср.-валл.', la: 'лат.', non: 'др.-сканд.', pgl: 'пикт.', on: 'др.-сканд.' };
  const TIER_RU = { empire: 'император', kingdom: 'король' };
  const TIER_RANK = { empire: 4, kingdom: 3, duchy: 2, county: 1, none: 0 };
  const RANK_RU = { empire: 'империя', kingdom: 'королевство', duchy: 'область', county: 'графство', barony: 'барония' };
  const HOLDING_RU = { castle: 'замок', town: 'город', temple: 'обитель', hillfort: 'городище', camp: 'стан' };
  const DENSITY_RU = { high: 'высокая', medium: 'средняя', low: 'низкая' };
  const TERRAIN_RU = { farmland: 'пашня', plains: 'равнина', hills: 'холмы', forest: 'лес', mountains: 'горы', marsh: 'болото' };
  const FIELD_RU = { names: 'Имя', birth: 'Рождение', death: 'Смерть', father: 'Отец', mother: 'Мать', spouses: 'Брак', start_states: 'Положение на старте', existence: 'Существование', holder: 'Держатель', held_by_liege: 'Домен сеньора', center: 'Центр', dejure_parent: 'Де-юре', holder_history: 'Держатели', house: 'Дом', dynasty: 'Род', significance: 'Значимость', unorganized: 'Нет правителя' };
  const REL_RU = { A: 'надёжно', B: 'вероятно', C: 'предположение' };

  // ───────────────────────────────────────────── состояние
  const S = {
    data: null, h01: null, cards: null, mapPath: '',
    pack: 'bi-867', packs: {}, h01on: true,
    ch: {}, cty: {}, ttl: {}, src: {}, dyn: {}, series: {}, realms: [], realmBy: {}, born: [],
    cc: {}, rs: {}, holds: {}, died: {}, extraSp: {}, lifeCur: 0, ctlCur: 0, rcCur: 0, succ: null, prevPlayer: null, tally: null, toasts: [],
    player: null, selectedRuler: null,
    j: 0, startJ: 0, endJ: 0, monthIdx: 0, monthJ: [],
    speed: 0, autoReason: '', acc: 0, last: 0,
    adj: { gold: 0, prestige: 0, piety: 0 },
    seals: 0, sealsMax: 2, season: -1,
    hand: [], played: [],
    chronicle: [], unread: 0, eventCursor: 0,
    pending: [], decided: {}, fired: {},
    view: null, selectedCounty: null, filter: 'all', realmTab: 'treasury', dynasty: null, codexFilter: 'all',
  };

  // ───────────────────────────────────────────── загрузка
  const getUrl = async (url, kind) => {
    const r = await fetch(url);
    if (!r.ok) throw new Error(url + ': ' + r.status);
    return kind === 'text' ? r.text() : r.json();
  };
  async function load() {
    const [h01, cards, mapPath] = await Promise.all([get('data/h01.json'), get('data/cards.json'), get('../design-system/_build/bi_map.txt', 'text')]);
    S.h01 = h01; S.cards = cards; S.mapPath = mapPath.trim();
    await loadPack('bi-867');
  }
  const get = getUrl;
  /** Загружает снимок пакета (один раз) и строит индексы; игрок и время сбрасываются. */
  async function loadPack(pack) {
    if (!S.packs[pack]) S.packs[pack] = await get(`data/${pack}.json`);
    const data = S.packs[pack];
    S.pack = pack; S.data = data; S.h01on = pack === 'bi-867';
    S.ch = {}; S.cty = {}; S.ttl = {}; S.src = {}; S.dyn = {}; S.series = {}; S.realmBy = {};
    data.characters.forEach((c) => { S.ch[c.id] = c; });
    S.born = data.born_characters.map(adaptBorn);
    S.born.forEach((b) => { S.ch[b.id] = b; });
    data.counties.forEach((c) => { S.cty[c.id] = c; });
    data.titles.forEach((t) => { S.ttl[t.id] = t; });
    data.sources.forEach((s) => { S.src[s.id] = s; });
    data.dynasties.forEach((d) => { S.dyn[d.id] = d; });
    data.timeline.rulers.forEach((r) => { S.series[r.ruler] = r; });
    S.realms = data.realms.slice();
    S.realms.forEach((r) => { S.realmBy[r.ruler] = r; });
    S.monthJ = data.timeline.dates.map(parseDate);
    S.startJ = S.monthJ[0];
    S.endJ = S.monthJ[S.monthJ.length - 1];
    S.j = S.startJ;
    S.player = null; S.selectedRuler = null; S.view = null; S.selectedCounty = null; S.dynasty = null;
    resetDyn();
    mapBuilt = false;
  }
  /** Рождённый в игре персонаж приводится к форме записи пакета: без утверждений и источников, помечен [ИГРА]. */
  function adaptBorn(b) {
    const parent = (b.father && S.ch[b.father]) || (b.mother && S.ch[b.mother]) || null;
    return {
      id: b.id, born: true, sex: b.sex, names: { ru: b.name_ru || 'Безымянный', regnal_ru: null, en: null, epithet: null, period: null }, codex_epithets: [],
      birth: { edtf: b.birth, game: b.birth, rule: 'exact' }, death: b.death ? { edtf: b.death, game: b.death, rule: 'exact' } : null,
      alive_start: false, dynasty: b.dynasty, house: b.house, culture: parent ? parent.culture : null, faith: parent ? parent.faith : null,
      father: b.father, mother: b.mother, spouses: [], children: [], significance: null, reliability: null, is_assumption: false, category: 'game',
      review_state: 'игра', authored_by: 'симуляция', traits: [], claims: [], sim_start: null,
      sim: { alive: b.alive, skills: b.skills, skills_source: 'balance/demography.yaml, newborn (заглушка до RP-01)' }, note_ru: b.note_ru, unnamed: !b.name_ru,
    };
  }
  /** Динамическое состояние мира: держатели графств, сюзерены, титулы, умершие. Сбрасывается в начале партии и при смене пакета. */
  function resetDyn() {
    S.entered = (c) => !!S.enteredSet[c.id];
    S.cc = {}; S.rs = {}; S.holds = {}; S.died = {}; S.extraSp = {};
    S.data.counties.forEach((c) => { S.cc[c.id] = { holder: c.holder_start, top_ruler: c.top_ruler_start, top_title: c.top_title_start }; });
    S.data.characters.forEach((c) => {
      const st = c.sim_start;
      if (st) { S.rs[c.id] = { liege: st.liege, primary_title: st.primary_title, top_tier: st.top_tier }; S.holds[c.id] = new Set(st.titles); }
    });
    S.enteredSet = {}; S.lifeCur = 0; S.ctlCur = 0; S.rcCur = 0; S.succ = null; S.prevPlayer = null; S.tally = null; S.eventCursor = 0;
  }

  // ───────────────────────────────────────────── выборки
  const chName = (id) => { const c = S.ch[id]; return c ? (c.names.regnal_ru || c.names.ru) : id; };
  const titleName = (id) => { if (!id) return ''; const t = S.ttl[id]; if (t) return t.name_ru; const c = S.cty[id]; return c ? countyName(c) : id; };
  const countyName = (c) => c.name_ru_period || c.name_period || c.id;
  const modernName = (c) => (c.name_ru_modern || '').replace(/\s*\(.*\)$/, '');
  /** Высший титул персонажа и его ярус: по титулам, которые он держит сейчас (старт + переходы из журнала жизни). */
  function primaryOf(id) {
    const h = S.holds[id]; const rs = S.rs[id];
    if (!h || !h.size) return null;
    if (rs && rs.primary_title && h.has(rs.primary_title)) return rs.primary_title;
    let best = null; let br = -1;
    Array.from(h).sort().forEach((t) => { const r = TIER_RANK[titleRank(t)]; if (r > br) { br = r; best = t; } });
    return best;
  }
  const titleRank = (t) => (S.ttl[t] ? S.ttl[t].rank : 'county');
  const tierOf = (id) => { const p = primaryOf(id); return p ? titleRank(p) : 'none'; };
  function rankOf(c) {
    const t = c ? tierOf(c.id) : 'none';
    return t === 'kingdom' || t === 'empire' ? 'king' : t === 'duchy' ? 'duke' : 'count';
  }
  function styleOf(c) {
    const p = c ? primaryOf(c.id) : null;
    if (!p) return '';
    const t = S.ttl[p];
    // Стиль — только из данных титула (style_ru). У графств стиля в пакете нет, и игровой ярус («владетель графства»)
    // не подставляем: иначе мелкие короли (Осберхт, Амлаиб, Кербалл, валлийские короли) получили бы выдуманный статус.
    const tier = tierOf(c.id);
    const fallback = tier === 'kingdom' || tier === 'empire' ? TIER_RU[tier] : '';
    const style = t && t.style_ru && t.style_ru !== '—' ? t.style_ru : fallback;
    const name = titleName(p);
    return style ? `${style} · ${name}` : name;
  }
  function topOf(id) {
    let x = id; let guard = 64;
    while (S.rs[x] && S.rs[x].liege && guard--) x = S.rs[x].liege;
    return x;
  }
  /** Цвет державы по её титулу: токен дизайн-системы или оттенок из хеша ID титула. */
  function realmColor(titleId) {
    const t = S.ttl[titleId];
    if (t && t.color_token) return `var(--${t.color_token})`;
    const h = fnv(titleId || 'none');
    return `hsl(${h % 360}, ${35 + ((h >>> 9) % 26)}%, ${46 + ((h >>> 17) % 10)}%)`;
  }
  function cultureVar(c) {
    const top = c && S.rs[c.id] ? topOf(c.id) : null;
    const tt = top && primaryOf(top);
    if (tt && S.ttl[tt] && S.ttl[tt].color_token) return `var(--${S.ttl[tt].color_token})`;
    return `var(${CULTURE_TOKEN[c && c.culture] || '--realm-wessex'})`;
  }
  const holderOf = (c) => (S.cc[c.id] ? S.cc[c.id].holder : null);
  const topRulerOf = (c) => (S.cc[c.id] ? S.cc[c.id].top_ruler : null);
  const topTitleOf = (c) => (S.cc[c.id] ? S.cc[c.id].top_title : null);
  /** Графство в державе игрока: его верховный сюзерен — игрок или держава носит тот же главный титул. */
  function inPlayerRealm(c) {
    if (!S.player) return false;
    const cc = S.cc[c.id];
    const pt = primaryOf(S.player);
    return !!cc && (cc.top_ruler === S.player || (!!pt && cc.top_title === pt));
  }
  function realmInfo(id) {
    const pt = primaryOf(id);
    let realm = 0; let domain = 0;
    S.data.counties.forEach((c) => { const cc = S.cc[c.id]; if (cc.holder === id) domain++; if (cc.top_ruler === id || (pt && cc.top_title === pt)) realm++; });
    return { title: pt, name: pt ? titleName(pt) : '', realm, domain };
  }
  const monogram = (c) => { const t = (c.names.period && c.names.period.text) || c.names.ru || '?'; return Array.from(t)[0]; };
  function isDeadNow(c) { return !!S.died[c.id] || !!(c.death && c.death.game && parseDate(c.death.game) <= S.j && ['exact', 'tradition_day', 'month_mid', 'year_mid', 'approx_year', 'uncertain_year'].includes(c.death.rule)); }
  /** Родился ли персонаж к текущей дате (записи без даты рождения показываются всегда). */
  const bornYet = (c) => !c.birth || !c.birth.game || parseDate(c.birth.game) <= S.j;
  function ageNow(c) {
    if (!c.birth || !c.birth.game) return null;
    const b = ymd(parseDate(c.birth.game));
    const n = ymd(S.j);
    let a = n.y - b.y;
    if (n.m < b.m || (n.m === b.m && n.d < b.d)) a--;
    return a;
  }
  /** Правила дат рождения, при которых возраст опирается на источник (12 §1.4.1); остальные — условная игровая дата [ДОП]. */
  const AGE_RULES = ['exact', 'tradition_day', 'month_mid', 'year_mid', 'approx_year', 'uncertain_year'];
  const ageKnown = (c) => !!(c && c.birth && c.birth.game && c.birth.edtf && c.birth.edtf !== 'XXXX' && AGE_RULES.includes(c.birth.rule));
  /** Возраст для показа: «19 лет», «ок. 19 лет» или «возраст неизв.»; long — с условным игровым возрастом и пометкой [ДОП]. */
  function ageText(c, long) {
    const a = ageNow(c);
    if (a == null) return 'возраст неизв.';
    if (ageKnown(c)) return `${c.birth.rule === 'approx_year' || c.birth.rule === 'uncertain_year' ? 'ок. ' : ''}${a} ${ageWord(a)}`;
    return long ? `возраст неизв. (в игре условно ${a} ${ageWord(a)} [ДОП])` : 'возраст неизв.';
  }
  const ageWord = (a) => { const n = a % 100; const m = a % 10; return (n >= 11 && n <= 14) ? 'лет' : m === 1 ? 'год' : (m >= 2 && m <= 4) ? 'года' : 'лет'; };
  function portrait(c, size, opts) {
    const o = opts || {};
    const rank = o.rank || rankOf(c);
    const cls = `mk-portrait mk-portrait--${rank}${size ? ' mk-portrait--' + size : ''}${o.dead ? ' is-dead' : ''}`;
    const candle = o.candle != null ? `<span class="mk-portrait__candle" data-level="${o.candle}" title="Разлад">${icon('candle-discord', 'mk-i--20')}</span>` : '';
    const arms = o.arms ? `<span class="mk-portrait__arms">${o.arms}</span>` : '';
    return `<div class="${cls}" aria-hidden="true"><div class="mk-portrait__frame" style="--_culture: ${cultureVar(c)}"><span class="mk-portrait__mono">${esc(monogram(c))}</span></div>${candle}${arms}</div>`;
  }
  /** Стяг рода (gonfanon дизайн-системы). Тинктуры условные: «металл на эмали», выбор по ID рода [ИГРА]. */
  function gonfanon(key, size) {
    const enamels = ['gules', 'azure', 'vert', 'sable', 'purpure'];
    const metals = ['or', 'argent'];
    const h = fnv(key || 'none');
    const t1 = enamels[h % enamels.length];
    const t2 = metals[(h >>> 8) % 2];
    const s = size || 32;
    const d = 'M9 6h50v34l-6 14-6-12-7 14-6-14-7 14-6-14-6 12-6-14Z';
    return `<svg class="mk-arms" viewBox="0 0 64 76" style="width:${s}px;height:${Math.round((s * 76) / 64)}px" role="img" aria-label="Условный стяг рода"><rect class="sable" x="6" y="2" width="3" height="72"/><path class="${t1}" d="${d}"/><path class="${t2}" d="M9 18h50v8H9Z"/><path class="rim" d="${d}"/></svg>`;
  }
  const relBadge = (r) => (r ? `<span class="proto-rel proto-rel--${esc(r)}" title="Класс достоверности ${esc(r)}: ${REL_RU[r] || ''}">${esc(r)}</span>` : '');
  const srcLine = (sources) => (sources || []).map((s) => `${esc((S.src[s.src] && S.src[s.src].title_ru) || s.src)}, ${esc(s.locus)}`).join('; ');

  // ───────────────────────────────────────────── экономика прототипа
  function seriesOf(id) { return S.series[id]; }
  function valueAt(series, key, idx) {
    if (!series) return 0;
    const k = idx - series.first;
    const arr = series[key];
    if (!arr || k < 0) return 0;
    const v = arr[Math.min(k, arr.length - 1)];
    return v == null ? 0 : v;
  }
  function ledgerIdx() { return Math.max(1, S.monthIdx); }
  /** Ряд правителя; в месяц наследования у наследника ряда ещё нет — берётся ряд предшественника. */
  function playerSeries() {
    const s = seriesOf(S.player);
    if ((!s || S.monthIdx < s.first) && S.prevPlayer && seriesOf(S.prevPlayer)) return seriesOf(S.prevPlayer);
    return s;
  }
  const cur = (key) => valueAt(playerSeries(), key, S.monthIdx) + (S.adj[key] || 0);
  const annualIncome = (id) => valueAt(seriesOf(id), 'gross', ledgerIdx()) * 12;
  function sealsFor(id) { const king = tierOf(id) === 'kingdom' || tierOf(id) === 'empire'; return Math.max(1, Math.min(5, 2 + (king ? 1 : 0))); }

  // ───────────────────────────────────────────── маршрутизация
  const SCREENS = ['loading', 'start', 'map', 'char', 'realm', 'cards', 'chron', 'dynasty', 'codex'];
  function show(name) { SCREENS.forEach((s) => { const el = $('#screen-' + s); if (el) el.hidden = s !== name; }); }
  function route() {
    const h = location.hash.replace(/^#\/?/, '');
    const [name, arg] = h.split('/');
    if (!S.player && name !== 'start') { if (name) { location.hash = '#/start'; return; } renderStart(); show('start'); return; }
    closeOverlay();
    switch (name) {
      case 'map': renderMap(); show('map'); break;
      case 'char': renderChar(decodeURIComponent(arg || S.player)); show('char'); break;
      case 'realm': renderRealm(); show('realm'); break;
      case 'cards': renderCards(); show('cards'); break;
      case 'chronicle': S.unread = 0; renderChron(); show('chron'); break;
      case 'dynasty': renderDynasty(decodeURIComponent(arg || '')); show('dynasty'); break;
      case 'codex': renderCodex(decodeURIComponent(arg || S.player)); show('codex'); break;
      default: renderStart(); show('start');
    }
  }
  const go = (h) => { if (location.hash === h) route(); else location.hash = h; };

  // ───────────────────────────────────────────── экран «Новая партия»
  function rulerSort(a, b) {
    const tr = { empire: 0, kingdom: 1, duchy: 2, county: 3 };
    const ca = S.ch[a.ruler]; const cb = S.ch[b.ruler];
    return (tr[a.tier] - tr[b.tier]) || ((ca.significance || 'S9').localeCompare(cb.significance || 'S9')) || (b.realm_counties - a.realm_counties) || a.ruler.localeCompare(b.ruler);
  }
  const ERAS = {
    'bi-867': { id: 'bi-867', title: 'Эпоха северных ветров', date: '1 января 867', text: 'Великое войско в Эофорвике; Уэссекс, Мерсия, Восточная Англия.', ruler: 'ch.aethelred_i' },
    'bi-1066': { id: 'bi-1066', title: 'Год трёх корон', date: '1 сентября 1066', text: 'Вертикальный срез пакета: короли и графы Британских островов на начало сентября 1066.', ruler: 'ch.harold_ii' },
  };
  function eraCard(e) {
    const on = S.pack === e.id;
    return `<button class="proto-era mk-sheet${on ? ' is-selected' : ''}" aria-pressed="${on}" data-era="${e.id}" id="era-${e.id.slice(3)}">
          <span class="mk-caption">${on ? icon('check', 'mk-i--16') + ' выбрано' : 'выбрать'}</span>
          <span class="card-title">${esc(e.title)}</span>
          <span class="proto-era__date">${esc(e.date)}</span>
          <span class="body" style="font-size:13px;line-height:18px">${esc(e.text)}</span>
        </button>`;
  }
  function renderStart() {
    if (!S.selectedRuler || !S.ch[S.selectedRuler]) S.selectedRuler = S.realmBy[ERAS[S.pack].ruler] ? ERAS[S.pack].ruler : S.realms[0].ruler;
    const rulers = S.realms.slice().sort(rulerSort);
    const rows = rulers.map((r) => {
      const c = S.ch[r.ruler];
      const sub = `${styleOf(c)} · ${ageText(c)} · ${r.realm_counties} ${r.realm_counties === 1 ? 'графство' : r.realm_counties < 5 ? 'графства' : 'графств'}`;
      return `<button class="mk-charrow${S.selectedRuler === r.ruler ? ' is-selected' : ''}" data-ruler="${esc(r.ruler)}" aria-pressed="${S.selectedRuler === r.ruler}">
        ${portrait(c, 's')}
        <span class="mk-charrow__main"><span class="mk-charrow__name" style="display:block">${esc(chName(r.ruler))}</span><span class="mk-charrow__sub" style="display:block">${esc(sub)}</span></span>
        ${c.significance === 'S0' ? `<span class="mk-caption" style="color:var(--metal-gold)">главная роль</span>` : ''}
      </button>`;
    }).join('');
    const sel = S.ch[S.selectedRuler];
    $('#start-body').innerHTML = `
      <div class="proto-cover">
        <div class="proto-cover__seals" aria-hidden="true">${icon('seal', 'mk-i--32')}${icon('seal', 'mk-i--32')}${icon('seal', 'mk-i--32')}</div>
        <h1 class="proto-cover__name">Medieval<br>Kingdoms</h1>
        <p class="proto-cover__tag">Живая летопись: рукопись твоего рода пишется и раскрашивается у тебя на глазах.</p>
      </div>
      <div class="mk-ornament" style="margin:0 16px 12px"><i></i></div>
      <h2 class="heading" style="margin:0 16px 8px">Выбор эпохи</h2>
      <div class="proto-eras">${eraCard(ERAS['bi-867'])}${eraCard(ERAS['bi-1066'])}</div>
      <h2 class="heading" style="margin:20px 16px 4px">Выбор правителя</h2>
      <p class="mk-caption" style="margin:0 16px 8px">Только реальные лица из пакета ${esc(S.data.meta.pack)} (класс достоверности и источники — в Кодексе персонажа). Все записи — черновик ИИ, ждут проверки историком.</p>
      <div class="proto-rulers" role="group" aria-label="Правители">${rows}</div>
      <div class="proto-pick">
        <div class="mk-row" style="justify-content:space-between;margin-bottom:8px;flex-wrap:nowrap">
          <span class="mk-col" style="gap:0;min-width:0"><span class="mk-caption">Ты будешь править как</span><b class="heading proto-wrap" id="pick-name">${esc(chName(sel.id))}</b></span>
          <button class="mk-btn mk-btn--tertiary" id="pick-card">Подробнее</button>
        </div>
        <button class="mk-btn mk-btn--primary mk-btn--block" id="btn-rule">${icon('seal', 'mk-btn__seal')}Править</button>
      </div>`;
    $$('[data-era]', $('#start-body')).forEach((b) => b.addEventListener('click', async () => {
      if (b.dataset.era === S.pack) return;
      await loadPack(b.dataset.era);
      renderStart();
    }));
    $$('[data-ruler]', $('#start-body')).forEach((b) => b.addEventListener('click', () => { S.selectedRuler = b.dataset.ruler; renderStartKeepScroll(); }));
    $('#btn-rule').addEventListener('click', () => startGame(S.selectedRuler));
    $('#pick-card').addEventListener('click', () => { startGame(S.selectedRuler, true); go('#/char/' + encodeURIComponent(S.selectedRuler)); });
  }
  function renderStartKeepScroll() { const sc = $('#start-body').scrollTop; renderStart(); $('#start-body').scrollTop = sc; }

  // ───────────────────────────────────────────── начало партии
  function startGame(rulerId, silent) {
    if (S.player === rulerId && silent) return;
    S.player = rulerId;
    S.j = S.startJ; S.monthIdx = 0; S.speed = 0; S.autoReason = '';
    S.adj = { gold: 0, prestige: 0, piety: 0 };
    S.hudKey = '';
    S.sealsMax = sealsFor(rulerId); S.seals = S.sealsMax; S.season = seasonOf(S.j);
    S.hand = S.cards.hand.map((c) => c.id); S.played = [];
    S.chronicle = []; S.unread = 0; S.eventCursor = 0; S.pending = []; S.decided = {}; S.fired = {};
    S.view = null; S.selectedCounty = null; S.dynasty = null;
    resetDyn(); recolorAll();
    if (S.h01on) S.h01.prehistory.forEach((p) => addChron({ j: parseDate(p.date), precision: p.precision, kind: 'history', icon: 'war', text: p.text_ru, reliability: p.reliability, sources: p.sources, note: 'Предыстория цепочки H-01' }, true));
    const r = S.realmBy[rulerId];
    addChron({ j: S.startJ, precision: 'day', kind: 'player', icon: 'seal', text: `Летопись начата: ${chName(rulerId)}, ${styleOf(S.ch[rulerId])}.`, note: `Держава: ${r ? r.realm_counties : 0} графств, сид ${S.data.meta.seed}; жизненный цикл: ${S.data.meta.life.enabled ? 'включён (рождения, смерти, наследование)' : 'выключен'}.` }, true);
    S.unread = 0;
    if (!silent) go('#/map');
  }

  // ───────────────────────────────────────────── летопись
  function addChron(e, quiet) {
    e.seq = S.chronicle.length;
    S.chronicle.push(e);
    if (!quiet) { S.unread++; }
  }

  // ───────────────────────────────────────────── время
  const seasonOf = (j) => { const t = ymd(j); return t.y * 4 + Math.floor((t.m - 1) / 3); };
  function advanceDay() {
    if (S.j >= S.endJ) { setSpeed(0, 'Конец снимка: ' + S.data.meta.years + ' лет'); return false; }
    S.j++;
    while (S.monthIdx + 1 < S.monthJ.length && S.monthJ[S.monthIdx + 1] <= S.j) S.monthIdx++;
    const s = seasonOf(S.j);
    if (s !== S.season) {
      S.season = s;
      S.seals = Math.min(S.sealsMax + 1, S.sealsMax + Math.min(1, S.seals));
      if (S.hand.length < 5) { S.cards.hand.forEach((c) => { if (S.hand.length < 5 && !S.hand.includes(c.id)) S.hand.push(c.id); }); }
    }
    applyLifeAndControl();
    // Исторические события из данных (смерти, браки, начала правлений).
    const evs = S.data.events;
    while (S.eventCursor < evs.length && parseDate(evs[S.eventCursor].date) <= S.j) {
      const e = evs[S.eventCursor++];
      const cl = e.claim || {};
      addChron({ j: parseDate(e.date), precision: precisionOfRule(e.rule), kind: 'history', icon: e.kind === 'death' ? 'candle-discord' : e.kind === 'marriage' ? 'emblem-people' : 'prestige',
        text: e.text_ru + (e.rule === 'tradition_day' ? ' (день — по традиции)' : ''), note: cl.note, reliability: cl.reliability || e.reliability, sources: cl.sources, who: e.who });
      pushScroll();
    }
    // Узлы цепочки H-01.
    if (S.h01on) S.h01.nodes.forEach((n) => {
      if (S.fired[n.id]) return;
      if (n.only_for && !n.only_for.includes(playerTitle())) return;
      const trig = parseDate(variant() === 'northumbria' && n.trigger.date_northumbria ? n.trigger.date_northumbria : n.trigger.date);
      if (S.j >= trig) { S.fired[n.id] = true; S.pending.push(n.id); setSpeed(0, 'Весть: ' + n.title_ru); if (!$('#screen-map').hidden) openEvent(n.id); }
    });
    return true;
  }
  const playerTitle = () => (S.player ? primaryOf(S.player) : null);
  function variant() {
    const t = playerTitle();
    if (t === 'kgd.wessex') return 'wessex';
    if (t === 'kgd.northumbria' || S.player === 'ch.osberht') return 'northumbria';
    return 'other';
  }
  function setSpeed(sp, reason) {
    S.speed = sp;
    S.autoReason = sp === 0 ? (reason || '') : '';
    renderHud();
  }
  function tick(ts) {
    if (!S.last) S.last = ts;
    const dt = Math.min(250, ts - S.last);
    S.last = ts;
    if (S.speed > 0 && S.player && !$('#screen-map').hidden && $('#overlay').hidden) {
      S.acc += dt;
      const dayMs = S.speed === 1 ? 110 : S.speed === 3 ? 35 : 14;
      let changed = false;
      while (S.acc >= dayMs && S.speed > 0) { S.acc -= dayMs; if (!advanceDay()) break; changed = true; }
      if (changed) renderHud();
    } else {
      S.acc = 0;
    }
    requestAnimationFrame(tick);
  }
  /** Перемотка до даты (для «Перейти к Вести»): обрабатывает все события по пути. */
  function fastForward(toJ) {
    while (S.j < toJ && S.j < S.endJ) { advanceDay(); if (S.pending.length) break; }
    renderHud();
  }

  // ───────────────────────────────────────────── HUD
  function currency(kind, value, delta) {
    const d = delta == null ? '' : `<span class="mk-currency__delta ${signCls(delta)}">${fmtSigned(delta, 1)}</span>`;
    return `<span class="mk-currency mk-currency--${kind}" title="${kind === 'gold' ? 'Золото' : kind === 'prestige' ? 'Престиж' : 'Благочестие'}"><span class="mk-currency__ico">${icon(kind)}</span><span class="mk-currency__val">${fmt(Math.floor(value))}</span>${d}</span>`;
  }
  S.hudKey = '';
  /** HUD перестраивается целиком только при смене «структуры» (скорость, причина паузы, Печати, непрочитанное);
      каждый игровой день обновляются лишь текст валют и даты — иначе кнопки часов пересоздавались бы под пальцем. */
  
  function renderHud() {
    if (!S.player) return;
    const s = playerSeries();
    const li = ledgerIdx();
    const top = $('#hud-top');
    if (!$('#btn-menu', top)) {
      top.innerHTML = `<button class="mk-btn mk-btn--icon" id="btn-menu" aria-label="Меню: новая партия">${icon('menu', 'mk-i--20')}</button><span class="proto-cur" id="hud-cur"></span>`;
      $('#btn-menu').addEventListener('click', () => { setSpeed(0); S.player = null; S.hudKey = ''; S.selectedRuler = null; go('#/start'); });
    }
    $('#hud-cur').innerHTML = `${currency('gold', cur('gold'), valueAt(s, 'net', li))}${currency('prestige', cur('prestige'), valueAt(s, 'prestige_gain', li) || null)}${currency('piety', cur('piety'), valueAt(s, 'piety_gain', li) || null)}`;
    const c = S.ch[S.player];
    const t = ymd(S.j);
    const total = S.monthJ.length - 1;
    const dateHtml = `<b>${fmtDate(S.j)}</b><span class="mk-caption">${SEASONS[Math.floor((t.m - 1) / 3)]} · месяц ${Math.min(S.monthIdx, total)} из ${total} · юлианский</span>`;
    const key = [S.player, S.speed, S.autoReason, S.seals, S.unread > 0, isDeadNow(c), S.pending.length, S.chronicle.length, S.j >= S.endJ].join('|');
    if (key === S.hudKey && $('#hud-date')) { $('#hud-date').innerHTML = dateHtml; return; }
    S.hudKey = key;
    const bottom = $('#hud-bottom');
    bottom.innerHTML = `
      <div class="proto-timebar">
        <button class="proto-portrait-btn" id="btn-ruler" aria-label="Правитель: ${esc(chName(S.player))}">${portrait(c, 's', { candle: 0, dead: isDeadNow(c) })}</button>
        <div class="mk-date proto-datepill" id="hud-date">${dateHtml}</div>
        <div>
          <div class="mk-clock" role="group" aria-label="Часы">
            <button class="mk-clock__btn mk-clock__btn--pause${S.speed === 0 ? (S.autoReason ? ' is-auto' : ' is-active') : ''}" data-speed="0" aria-label="Пауза" aria-pressed="${S.speed === 0}">${icon('pause', 'mk-i--20')}</button>
            <button class="mk-clock__btn${S.speed === 1 ? ' is-active' : ''}" data-speed="1" aria-label="Скорость 1" aria-pressed="${S.speed === 1}"><span class="mk-clock__speed">${icon('play')}</span></button>
            <button class="mk-clock__btn${S.speed === 3 ? ' is-active' : ''}" data-speed="3" aria-label="Скорость 3" aria-pressed="${S.speed === 3}"><span class="mk-clock__speed">${icon('play')}${icon('play')}${icon('play')}</span></button>
            <button class="mk-clock__btn proto-clock-txt${S.speed === 10 ? ' is-active' : ''}" data-speed="10" aria-label="Скорость 10: год за пять секунд" aria-pressed="${S.speed === 10}">10×</button>
            <button class="mk-clock__btn proto-clock-txt" id="btn-year" aria-label="Пропустить год">+1г</button>
          </div>
        </div>
      </div>
      ${S.autoReason ? `<span class="mk-clock__reason" style="text-align:right">${esc(S.autoReason)}</span>` : ''}
      <nav class="mk-belt proto-belt" aria-label="Разделы">
        <button class="mk-belt__btn" data-go="#/char/${esc(S.player)}">${icon('target-character')}Правитель</button>
        <button class="mk-belt__btn" data-go="#/dynasty">${icon('emblem-people')}Род</button>
        <button class="mk-belt__btn" data-go="#/realm">${icon('prestige')}Держава</button>
        <button class="mk-belt__btn" data-go="#/cards">${icon('emblem-deed')}Карты${S.seals ? `<span class="mk-badge">${S.seals}</span>` : ''}</button>
        <button class="mk-belt__btn" data-go="#/chronicle">${icon('quill')}Летопись${S.unread ? '<span class="mk-badge mk-badge--dot"></span>' : ''}</button>
        <button class="mk-belt__btn" id="btn-home">${icon('map')}Удел</button>
      </nav>`;
    $$('[data-speed]', bottom).forEach((b) => b.addEventListener('click', () => setSpeed(Number(b.dataset.speed))));
    $('#btn-year', bottom).addEventListener('click', () => jumpYear());
    $$('[data-go]', bottom).forEach((b) => b.addEventListener('click', () => go(b.dataset.go)));
    $('#btn-ruler').addEventListener('click', () => go('#/char/' + encodeURIComponent(S.player)));
    $('#btn-home').addEventListener('click', () => { S.view = null; fitView(); drawLabels(); });
    $('#vignette').classList.toggle('is-on', S.speed === 0);
    renderScrolls();
  }
  function pushScroll() { renderScrolls(); }
  function renderScrolls() {
    const box = $('#scrolls');
    if (!box) return;
    const tiles = [];
    S.pending.forEach((id) => { const n = S.h01.nodes.find((x) => x.id === id); tiles.push(`<button class="mk-scroll mk-scroll--urgent" data-event="${esc(id)}" aria-label="Требует решения: ${esc(n.title_ru)}">${icon('seal', 'mk-i--32')}<span class="mk-scroll__tag">решить</span></button>`); });
    const hist = S.chronicle.filter((e) => (e.kind === 'history' || e.kind === 'sim') && e.j >= S.j - 365 && e.j <= S.j && e.j >= S.startJ);
    if (hist.length) tiles.push(`<button class="mk-scroll mk-scroll--important" data-go="#/chronicle" aria-label="Важно: ${esc(hist[hist.length - 1].text)}">${icon('quill', 'mk-i--32')}<span class="mk-scroll__tag">весть</span></button>`);
    const mine = S.chronicle.filter((e) => e.kind === 'player' && e.j >= S.j - 90 && e.seq > 1);
    if (mine.length) tiles.push(`<button class="mk-scroll mk-scroll--info" data-go="#/chronicle" aria-label="Сведения: ${esc(mine[mine.length - 1].text)}">${icon('check', 'mk-i--32')}</button>`);
    const extra = tiles.length > 3 ? tiles.length - 2 : 0;
    const shown = extra ? tiles.slice(0, 2).concat([`<button class="mk-scroll mk-scroll--more" data-go="#/chronicle">+${extra}</button>`]) : tiles;
    box.innerHTML = shown.join('');
    $$('[data-event]', box).forEach((b) => b.addEventListener('click', () => openEvent(b.dataset.event)));
    $$('[data-go]', box).forEach((b) => b.addEventListener('click', () => go(b.dataset.go)));
  }

  // ───────────────────────────────────────────── карта
  let mapBuilt = false;
  let mapBound = false;
  const subpaths = () => S.mapPath.split(/(?=M)/).filter((p) => p.trim());
  function polyOf(sub) { const pts = []; sub.replace(/(-?\d+\.?\d*)[ ,](-?\d+\.?\d*)/g, (_, x, y) => { pts.push([Number(x), Number(y)]); return ''; }); return pts; }
  function inPoly(pt, poly) {
    let inside = false;
    for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
      const [xi, yi] = poly[i]; const [xj, yj] = poly[j];
      if (((yi > pt[1]) !== (yj > pt[1])) && (pt[0] < ((xj - xi) * (pt[1] - yi)) / (yj - yi) + xi)) inside = !inside;
    }
    return inside;
  }
  /** Ячейка Вороного: прямоугольник, обрезанный полуплоскостями «ближе к своему центру» (Сазерленд — Ходжмен). */
  function voronoiCell(i, sites, box) {
    let poly = [[box[0], box[1]], [box[2], box[1]], [box[2], box[3]], [box[0], box[3]]];
    const [px, py] = sites[i];
    for (let k = 0; k < sites.length && poly.length; k++) {
      if (k === i) continue;
      const [qx, qy] = sites[k];
      const nx = qx - px; const ny = qy - py;
      const c = (nx * (px + qx)) / 2 + (ny * (py + qy)) / 2;
      const out = [];
      for (let a = 0; a < poly.length; a++) {
        const A = poly[a]; const B = poly[(a + 1) % poly.length];
        const da = nx * A[0] + ny * A[1] - c; const db = nx * B[0] + ny * B[1] - c;
        if (da <= 0) out.push(A);
        if ((da <= 0) !== (db <= 0)) { const t = da / (da - db); out.push([A[0] + t * (B[0] - A[0]), A[1] + t * (B[1] - A[1])]); }
      }
      poly = out;
    }
    return poly;
  }
  const cellFill = (c) => (topTitleOf(c) ? `fill:${realmColor(topTitleOf(c))};fill-opacity:.62` : 'fill:url(#hatch)');
  /** Перекрашивает ячейки по текущему верховному сюзерену (смена держав во времени). */
  function recolorAll() {
    if (!mapBuilt) return;
    $$('.proto-cell').forEach((p) => { const c = S.cty[p.dataset.county]; if (c) p.setAttribute('style', cellFill(c)); });
    refreshCellClasses();
  }
  function refreshCellClasses() { $$('.proto-cell').forEach((p) => { const c = S.cty[p.dataset.county]; p.classList.toggle('is-player', !!c && inPlayerRealm(c)); p.classList.toggle('is-selected', p.dataset.county === S.selectedCounty); }); }
  function buildMap() {
    const svg = $('#map-svg');
    const subs = subpaths();
    const polys = subs.map(polyOf);
    const bbox = polys.map((p) => p.reduce((b, [x, y]) => [Math.min(b[0], x), Math.min(b[1], y), Math.max(b[2], x), Math.max(b[3], y)], [1e9, 1e9, -1e9, -1e9]));
    const dublin = (S.cty['cty.dublin'] || S.data.counties[0]).xy;
    const ie = polys.findIndex((p) => inPoly(dublin, p));
    const continent = bbox.findIndex((b) => b[2] >= 760);
    const gbD = subs.filter((_, k) => k !== ie && k !== continent).join('');
    const ieD = ie >= 0 ? subs[ie] : '';
    const counties = S.data.counties;
    const isIrish = (c) => c.dejure_kingdom === 'kgd.eriu';
    const groups = [{ clip: 'clip-gb', list: counties.filter((c) => !isIrish(c)) }, { clip: 'clip-ie', list: counties.filter(isIrish) }];
    const box = [-20, -20, 780, 905];
    let cells = '';
    groups.forEach((g) => {
      const sites = g.list.map((c) => c.xy);
      cells += `<g clip-path="url(#${g.clip})">`;
      g.list.forEach((c, i) => {
        const poly = voronoiCell(i, sites, box);
        const d = 'M' + poly.map(([x, y]) => x.toFixed(1) + ' ' + y.toFixed(1)).join('L') + 'Z';
        const fill = cellFill(c);
        cells += `<path class="proto-cell" data-county="${esc(c.id)}" d="${d}" style="${fill}"><title>${esc(countyName(c))}</title></path>`;
      });
      cells += '</g>';
    });
    svg.innerHTML = `<defs>
        <pattern id="wv" width="14" height="7" patternUnits="userSpaceOnUse"><path d="M0 4c2.3-2 4.7-2 7 0s4.7 2 7 0" fill="none" style="stroke:var(--ink-muted)" stroke-width=".5" opacity=".35"/></pattern>
        <pattern id="hatch" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><rect width="6" height="6" style="fill:var(--map-land)"/><path d="M0 0v6" style="stroke:var(--ink-muted)" stroke-width="1" opacity=".35"/></pattern>
        <clipPath id="clip-frame"><rect x="0" y="0" width="760" height="885"/></clipPath><clipPath id="clip-gb"><path d="${gbD}"/></clipPath><clipPath id="clip-ie"><path d="${ieD}"/></clipPath>
      </defs>
      <rect x="-400" y="-400" width="1560" height="1700" style="fill:var(--map-sea)"/><rect x="-400" y="-400" width="1560" height="1700" fill="url(#wv)"/>
      <path d="${S.mapPath}" clip-path="url(#clip-frame)" style="fill:none;stroke:var(--map-land);stroke-width:7;opacity:.55"/>
      <path d="${S.mapPath}" style="fill:var(--map-land)"/>
      ${cells}
      <path d="${S.mapPath}" clip-path="url(#clip-frame)" style="fill:none;stroke:var(--ink);stroke-width:1.2;stroke-linejoin:round;pointer-events:none"/>`;
    mapBuilt = true;
    if (!mapBound) { mapBound = true; bindMap(); }
  }
  function rect() { return $('#map').getBoundingClientRect(); }
  function fitView() {
    const r = rect();
    if (!r.width || !r.height) return;
    const mine = S.data.counties.filter((c) => inPlayerRealm(c) || holderOf(c) === S.player);
    const pts = mine.length ? mine.map((c) => c.xy) : [[540, 600]];
    let [x0, y0, x1, y1] = pts.reduce((b, [x, y]) => [Math.min(b[0], x), Math.min(b[1], y), Math.max(b[2], x), Math.max(b[3], y)], [1e9, 1e9, -1e9, -1e9]);
    const cx = (x0 + x1) / 2; const cy = (y0 + y1) / 2;
    const aspect = r.height / r.width;
    let w = Math.max(x1 - x0 + 160, ((y1 - y0 + 260) / aspect), 300);
    w = Math.min(w, 900);
    S.view = { x: cx - w / 2, y: cy - (w * aspect) / 2, w, h: w * aspect };
    applyView();
  }
  /** Не уводить вид за пределы данных береговой линии (0..760 × 0..885). */
  function clampView() {
    const v = S.view;
    const padB = v.h * (S.selectedCounty ? 0.7 : 0.22); // нижняя панель (~22 %) или лист графства (~70 %) закрывают низ
    v.x = v.w <= 820 ? Math.max(-30, Math.min(790 - v.w, v.x)) : (760 - v.w) / 2;
    v.y = v.h <= 885 + padB ? Math.max(-40, Math.min(885 + padB - v.h, v.y)) : (885 + padB - v.h) / 2;
  }
  function applyView() {
    clampView();
    const v = S.view;
    $('#map-svg').setAttribute('viewBox', `${v.x.toFixed(2)} ${v.y.toFixed(2)} ${v.w.toFixed(2)} ${v.h.toFixed(2)}`);
  }
  function zoomAt(px, py, factor) {
    const r = rect(); const v = S.view;
    const nw = Math.max(110, Math.min(1100, v.w / factor));
    const k = nw / v.w;
    const mx = v.x + (px / r.width) * v.w; const my = v.y + (py / r.height) * v.h;
    S.view = { x: mx - (mx - v.x) * k, y: my - (my - v.y) * k, w: nw, h: v.h * k };
    applyView(); drawLabels();
  }
  function bindMap() {
    const el = $('#map');
    const ptrs = new Map();
    let moved = 0; let pinch = null;
    el.addEventListener('pointerdown', (e) => { el.setPointerCapture(e.pointerId); ptrs.set(e.pointerId, { x: e.clientX, y: e.clientY }); moved = 0; if (ptrs.size === 2) { const [a, b] = [...ptrs.values()]; pinch = Math.hypot(a.x - b.x, a.y - b.y); } el.classList.add('is-dragging'); });
    el.addEventListener('pointermove', (e) => {
      if (!ptrs.has(e.pointerId)) return;
      const p = ptrs.get(e.pointerId); const r = rect();
      const dx = e.clientX - p.x; const dy = e.clientY - p.y;
      if (ptrs.size === 1) {
        moved += Math.abs(dx) + Math.abs(dy);
        S.view.x -= (dx / r.width) * S.view.w; S.view.y -= (dy / r.height) * S.view.h;
        applyView(); drawLabels();
      }
      ptrs.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (ptrs.size === 2 && pinch) {
        const [a, b] = [...ptrs.values()]; const d = Math.hypot(a.x - b.x, a.y - b.y);
        moved += 10;
        zoomAt((a.x + b.x) / 2 - r.left, (a.y + b.y) / 2 - r.top, d / pinch); pinch = d;
      }
    });
    const up = (e) => {
      if (!ptrs.has(e.pointerId)) return;
      ptrs.delete(e.pointerId); if (ptrs.size < 2) pinch = null;
      el.classList.remove('is-dragging');
      if (moved < 8 && ptrs.size === 0) {
        const hit = document.elementsFromPoint(e.clientX, e.clientY).find((n) => n.dataset && n.dataset.county);
        if (hit) openCounty(hit.dataset.county); else closeCounty();
      }
    };
    el.addEventListener('pointerup', up);
    el.addEventListener('pointercancel', up);
    el.addEventListener('wheel', (e) => { e.preventDefault(); const r = rect(); zoomAt(e.clientX - r.left, e.clientY - r.top, e.deltaY < 0 ? 1.15 : 1 / 1.15); }, { passive: false });
    $('#zoom-in').addEventListener('click', () => { const r = rect(); zoomAt(r.width / 2, r.height / 2, 1.3); });
    $('#zoom-out').addEventListener('click', () => { const r = rect(); zoomAt(r.width / 2, r.height / 2, 1 / 1.3); });
    window.addEventListener('resize', () => { if (S.view && !$('#screen-map').hidden && rect().width) { const r = rect(); S.view.h = S.view.w * (r.height / r.width); applyView(); drawLabels(); } });
  }
  /** Подписи: державы — капитель по центру их графств, графства — с ореолом; простое снятие наложений. */
  function drawLabels() {
    const box = $('#map-labels'); const r = rect(); const v = S.view;
    if (!v || !r.width) return;
    const scale = r.width / v.w;
    const toScreen = ([x, y]) => [((x - v.x) / v.w) * r.width, ((y - v.y) / v.h) * r.height];
    const placed = [];
    // Подписи не прячем под кнопками масштаба и лентой Свитков: их прямоугольники считаются занятыми.
    $$('#screen-map .proto-zoom > *, #scrolls > *').forEach((el) => {
      const b = el.getBoundingClientRect();
      if (b.width) placed.push([b.left - r.left + b.width / 2, b.top - r.top + b.height / 2, b.width + 8, b.height + 8]);
    });
    const free = (x, y, w, h) => { if (x - w / 2 < 2 || x + w / 2 > r.width - 2 || y < 52 || y > r.height - 150) return false; for (const b of placed) if (Math.abs(b[0] - x) < (b[2] + w) / 2 && Math.abs(b[1] - y) < (b[3] + h) / 2) return false; return true; };
    let html = '';
    // Державы
    const groups = {};
    S.data.counties.forEach((c) => { if (!topTitleOf(c)) return; (groups[topTitleOf(c)] = groups[topTitleOf(c)] || { pts: [], ruler: topRulerOf(c) }).pts.push(c.xy); });
    Object.keys(groups).sort().forEach((tt) => {
      const pts = groups[tt].pts; const rid = groups[tt].ruler;
      if (pts.length < 2 && scale > 0.9) return;
      const cx = pts.reduce((s, p) => s + p[0], 0) / pts.length; const cy = pts.reduce((s, p) => s + p[1], 0) / pts.length;
      const [sx, sy] = toScreen([cx, cy]);
      const name = S.ttl[tt] ? S.ttl[tt].name_ru : chName(rid);
      const fs = Math.max(11, Math.min(20, 13 * scale));
      const w = name.length * fs * 0.95; const hgt = fs + 4;
      if (!free(sx, sy, w, hgt)) return;
      placed.push([sx, sy, w, hgt]);
      html += `<span class="mk-map-realm" style="left:${sx.toFixed(0)}px;top:${sy.toFixed(0)}px;font-size:${fs.toFixed(0)}px">${esc(name)}</span>`;
    });
    // Графства
    if (scale >= 0.7) {
      const order = S.data.counties.slice().sort((a, b) => (Number(inPlayerRealm(b)) - Number(inPlayerRealm(a))) || (b.development - a.development) || a.id.localeCompare(b.id));
      order.forEach((c) => {
        const [sx, sy] = toScreen(c.xy); const name = countyName(c);
        const w = name.length * 6.6 + 14; const hgt = 16;
        if (!free(sx, sy, w, hgt)) return;
        placed.push([sx, sy, w, hgt]);
        html += `<span class="mk-map-county${S.ttl[topTitleOf(c)] && S.ttl[topTitleOf(c)].capital === c.id ? ' is-capital' : ''}" style="left:${sx.toFixed(0)}px;top:${sy.toFixed(0)}px">${esc(name)}</span>`;
      });
    }
    box.innerHTML = html;
  }
  function renderMap() {
    if (!mapBuilt) buildMap();
    requestAnimationFrame(() => {
      if (!S.view) fitView(); else { const r = rect(); if (!r.width) return; S.view.h = S.view.w * (r.height / r.width); applyView(); }
      recolorAll();
      drawLabels();
    });
    renderHud();
    if (S.selectedCounty) openCounty(S.selectedCounty); else closeCounty();
  }

  // ───────────────────────────────────────────── лист графства (L-01)
  function closeCounty() {
    const wasOpen = !!S.selectedCounty;
    S.selectedCounty = null; $('#county-sheet').hidden = true; $$('.proto-cell.is-selected').forEach((p) => p.classList.remove('is-selected'));
    // Пока лист открыт, вид можно увести вниз (padB = 70 %); после закрытия возвращаем его в обычные пределы.
    if (wasOpen && S.view && !$('#screen-map').hidden) { applyView(); drawLabels(); }
  }
  function crumbs(c) {
    const chain = [];
    if (c.dejure_kingdom) chain.push([c.dejure_kingdom, titleName(c.dejure_kingdom)]);
    if (c.dejure_duchy) chain.push([c.dejure_duchy, titleName(c.dejure_duchy)]);
    chain.push([c.id, countyName(c)]);
    return `<nav class="mk-crumbs" aria-label="Де-юре">${chain.map(([id, n], i) => `${i ? '<span class="sep">›</span>' : ''}<a${i === chain.length - 1 ? ' aria-current="page"' : ''} href="javascript:void 0" data-title="${esc(id)}">${esc(n)}</a>`).join('')}</nav>`;
  }
  function charRow(id, sub, vals) {
    const c = S.ch[id];
    if (!c) return '';
    return `<button class="mk-charrow" data-char="${esc(id)}">${portrait(c, 's', { dead: isDeadNow(c) })}<span class="mk-charrow__main"><span class="mk-charrow__name" style="display:block">${esc(chName(id))}</span><span class="mk-charrow__sub" style="display:block">${esc(sub != null ? sub : styleOf(c))}</span></span>${vals ? `<span class="mk-charrow__vals">${vals}</span>` : ''}</button>`;
  }
  function openCounty(id) {
    const c = S.cty[id];
    if (!c) return;
    S.selectedCounty = id;
    if (S.view) {
      const v = S.view; const ry = (c.xy[1] - v.y) / v.h; const rx = (c.xy[0] - v.x) / v.w;
      if (ry > 0.32 || ry < 0.1 || rx < 0.1 || rx > 0.9) { v.x = c.xy[0] - v.w / 2; v.y = c.xy[1] - v.h * 0.22; applyView(); drawLabels(); }
    }
    $$('.proto-cell').forEach((p) => p.classList.toggle('is-selected', p.dataset.county === id));
    const holder = holderOf(c) ? S.ch[holderOf(c)] : null;
    const a = c.assignment || {};
    const hClaim = (a.claims || [])[0];
    const holdings = (c.holdings || []).map((h) => `<span class="mk-chip"><span>${esc(HOLDING_RU[h.kind] || h.kind)} ${h.level}</span></span>`).join('');
    const center = c.lonlat.source === 'placeholder_anchor' ? 'условная точка области (центра-места нет)' : c.lonlat.source === 'placeholder_place' ? 'временная точка: современное положение места' : 'из данных';
    const devPct = Math.max(0, Math.min(100, c.development * 5));
    $('#county-sheet').innerHTML = `
      <div class="mk-bottomsheet mk-sheet" role="dialog" aria-label="Графство ${esc(countyName(c))}">
        <span class="mk-bottomsheet__handle" aria-hidden="true"></span>
        <div class="mk-bottomsheet__head">
          <div style="min-width:0"><h3 class="heading proto-wrap" style="margin:0">${esc(countyName(c))}</h3>
            <span class="mk-caption">${esc(c.name_period || '')}${c.name_period_lang ? ' (' + esc(LANGS[c.name_period_lang] || c.name_period_lang) + ')' : ''} · ${esc(modernName(c))}</span></div>
          <button class="mk-btn mk-btn--icon" id="sheet-close" aria-label="Закрыть">${icon('close', 'mk-i--20')}</button>
        </div>
        ${crumbs(c)}
        ${holder ? charRow(holder.id, `${styleOf(holder)} · ${ageText(holder)}`) : `<p class="body" style="margin:8px 0">Нет держателя: ${a.unorganized ? 'правители не засвидетельствованы' : 'держатель не известен'}.</p>`}
        ${holder && S.rs[holder.id] && S.rs[holder.id].liege ? `<p class="mk-caption" style="margin:4px 0 0">Сеньор: ${esc(chName(S.rs[holder.id].liege))}</p>` : ''}
        <div class="mk-ornament" style="margin:10px 0 4px"><i></i></div>
        <dl class="proto-kv">
          <dt>Доход в месяц</dt><dd><span class="mk-num mk-good">${fmtSigned(c.income_month || 0, 2)}</span> ${icon('gold', 'mk-i--16')}</dd>
          <dt>Контроль</dt><dd class="mk-num">${c.control != null ? c.control + ' %' : '—'}</dd>
          <dt>Рельеф · плотность</dt><dd>${esc(TERRAIN_RU[c.terrain] || c.terrain || '—')} · ${esc(DENSITY_RU[c.density] || c.density || '—')}</dd>
          <dt>Историческая единица</dt><dd class="proto-wrap">${esc(c.unit_ru || '—')}</dd>
        </dl>
        <div class="mk-meter" aria-label="Обжитость ${c.development}">
          <div class="mk-meter__bar"><div class="mk-meter__fill" style="--v:${devPct}%"></div></div>
          <div class="mk-meter__legend"><span>Обжитость ${c.development} (на старте — ${c.development_start}; значение — конец снимка)</span><span>[ИГРА]</span></div>
        </div>
        <div class="proto-chips" style="margin-top:8px">${holdings}</div>
        ${hClaim ? `<div class="proto-claim" style="margin-top:8px"><div class="proto-claim__head"><span class="proto-claim__field">Держатель на ${esc(fmtDate(S.startJ))}</span>${relBadge(hClaim.reliability)}</div><div class="proto-claim__src">${srcLine(hClaim.sources)}</div>${hClaim.note ? `<p class="proto-claim__note">${esc(hClaim.note)}</p>` : ''}</div>` : ''}
        <p class="mk-caption" style="margin:6px 0 0">Центр на карте: ${esc(center)}. Ячейки — схема Вороного вокруг центров, не исторические границы.</p>
        <div class="proto-actions">
          ${holder ? `<button class="mk-btn mk-btn--secondary" data-char="${esc(holder.id)}">${icon('target-character', 'mk-i--20')}Владелец</button>` : ''}
          <button class="mk-btn mk-btn--secondary" id="sheet-realm">${icon('prestige', 'mk-i--20')}Держава</button>
        </div>
      </div>`;
    const sheet = $('#county-sheet');
    sheet.hidden = false;
    $('#sheet-close').addEventListener('click', closeCounty);
    $$('[data-char]', sheet).forEach((b) => b.addEventListener('click', () => go('#/char/' + encodeURIComponent(b.dataset.char))));
    $$('[data-title]', sheet).forEach((b) => b.addEventListener('click', () => toast(`${RANK_RU[(S.ttl[b.dataset.title] || {}).rank] || 'графство'}: ${titleName(b.dataset.title)}`)));
    $('#sheet-realm').addEventListener('click', () => go('#/realm'));
  }

  // ───────────────────────────────────────────── карточка персонажа (S-07)
  function header(title, back) {
    return `<header class="mk-header mk-binding">
      <button class="mk-btn mk-btn--secondary" data-back="${esc(back || '#/map')}" style="min-width:0;padding:0 12px">${icon('back', 'mk-i--20')}${back && back !== '#/map' ? 'Назад' : 'К карте'}</button>
      <h2 class="mk-header__title proto-header-title" style="margin:0">${esc(title)}</h2>
      <button class="mk-btn mk-btn--icon" data-back="#/map" aria-label="Закрыть">${icon('close', 'mk-i--20')}</button>
    </header>`;
  }
  function bindCommon(root) {
    $$('[data-back]', root).forEach((b) => b.addEventListener('click', () => go(b.dataset.back)));
    $$('[data-char]', root).forEach((b) => b.addEventListener('click', () => go('#/char/' + encodeURIComponent(b.dataset.char))));
  }
  function claimsHtml(claims) {
    return (claims || []).map((cl) => {
      let value = cl.value || '';
      if (/^ch\./.test(value)) value = chName(value);
      else if (/^(kgd|dch|cty)\./.test(value)) value = value.split(';').map((v) => titleName(v.trim().split(' ')[0])).join('; ');
      else if (/^\[?\d{4}|^X{4}/.test(value)) value = fmtEdtf(value);
      return `<div class="proto-claim">
        <div class="proto-claim__head"><span class="proto-claim__field">${esc(FIELD_RU[cl.field] || cl.field)}${value ? ': ' + esc(value) : ''}</span>${relBadge(cl.reliability)}</div>
        <div class="proto-claim__src">${srcLine(cl.sources)}</div>
        ${cl.note ? `<p class="proto-claim__note">${esc(cl.note)}</p>` : ''}
      </div>`;
    }).join('');
  }
  function renderChar(id) {
    const c = S.ch[id];
    const root = $('#screen-char');
    if (!c) { root.innerHTML = header('Персонаж') + `<div class="proto-pad"><p class="body">Нет такого персонажа: ${esc(id)}</p></div>`; bindCommon(root); return; }
    const dead = isDeadNow(c) || (!c.born && !c.sim && !c.alive_start);
    const dyn = c.dynasty ? S.dyn[c.dynasty] : null;
    const titles = Array.from(S.holds[c.id] || []).sort((a, b) => (TIER_RANK[titleRank(b)] - TIER_RANK[titleRank(a)]) || a.localeCompare(b));
    const fam = [];
    if (c.father) fam.push([c.father, 'отец']);
    if (c.mother) fam.push([c.mother, 'мать']);
    spousesOf(c).forEach((s) => fam.push([s.id, (S.ch[s.id] && S.ch[s.id].sex === 'f' ? 'супруга' : 'супруг') + (s.reliability ? ` [${s.reliability}]` : '')]));
    const kids = kidsOf(c);
    const sibs = allChars().filter((o) => o.id !== c.id && ((c.father && o.father === c.father) || (c.mother && o.mother === c.mother)));
    sibs.forEach((o) => fam.push([o.id, o.sex === 'f' ? 'сестра' : 'брат']));
    kids.forEach((k) => fam.push([k, S.ch[k] && S.ch[k].sex === 'f' ? 'дочь' : 'сын']));
    const famHtml = fam.length ? fam.map(([fid, rel]) => { const f = S.ch[fid]; return charRow(fid, `${rel}${f && primaryOf(f.id) ? ' · ' + styleOf(f) : ''}${f && !isDeadNow(f) && (f.alive_start || f.born || S.entered(f)) ? ' · ' + ageText(f) : f && (!f.alive_start || isDeadNow(f)) ? ' · † ' + fmtEdtf(f.death && f.death.edtf) : ''}`); }).join('') : '<p class="body">Родственные связи в данных не указаны.</p>';
    const deathNote = c.death && c.death.game && parseDate(c.death.game) <= S.j && c.sim && c.sim.alive && !S.died[c.id]
      ? `<p class="mk-caption" style="margin:6px 0 0">По летописи: умер ${esc(fmtEdtf(c.death.edtf))}. В симуляции пока жив: исторические смерти не от естественных причин не моделируются, а естественная смерть бросается по таблице [ИГРА].</p>` : '';
    const skills = c.sim ? `<div class="proto-skills">${SKILLS.map(([k, n]) => `<div class="proto-skill"><span class="mk-caption">${n}</span><b>${c.sim.skills[k]}</b></div>`).join('')}</div><p class="mk-caption" style="margin:6px 0 0">[ИГРА] Навыки — заглушка ${esc(c.sim.skills_source)}.</p>` : '<p class="body">Персонажа нет в мире на старте (запись для генеалогии).</p>';
    const traits = c.traits.length ? `<div class="proto-chips">${c.traits.map((t) => `<span class="mk-chip"><span>${esc(t.trait)}</span></span>`).join('')}</div>` : '<p class="body" style="margin:0">Нравы не заданы: основания черт (trait_basis) по источникам ещё не внесены историком. Выдумывать их нельзя.</p>';
    const gold = c.sim && c.sim.gold != null && id === S.player ? `<div class="mk-row" style="margin-top:8px">${currency('gold', cur('gold'))}${currency('prestige', cur('prestige'))}${currency('piety', cur('piety'))}</div>` : '';
    root.innerHTML = header('Персонаж', '#/map') + `
      <div class="proto-scroll"><div class="proto-pad proto-stack">
        ${c.born ? `<div class="mk-banner mk-banner--info">${icon('warning')}<div><b>Рождён в игре [ИГРА]</b>${esc(c.note_ru)}</div></div>` : `<div class="mk-banner mk-banner--warning">${icon('warning')}<div><b>Черновик ИИ · ${esc(c.review_state)}</b>Запись ${esc(c.authored_by || '')} ждёт проверки историком; локусы с пометкой [проверить] не сверены.</div></div>`}
        <div class="proto-hero">
          ${portrait(c, 'l', { dead, candle: id === S.player ? 0 : null, arms: dyn ? gonfanon(dyn.id, 26) : '' })}
          <div class="proto-hero__text">
            <h1 class="proto-name">${esc(chName(id))}</h1>
            ${c.names.period ? `<p class="proto-period">${esc(c.names.period.text)} <span class="mk-caption">(${esc(LANGS[c.names.period.lang] || c.names.period.lang)})</span></p>` : ''}
            <p class="body" style="margin:6px 0 0">${esc(styleOf(c) || (c.sex === 'f' ? 'без титула' : 'без титула'))}</p>
            <p class="body" style="margin:2px 0 0">${!dead ? `${esc(ageText(c, true))} · ` : ''}${esc(fmtEdtf(c.birth.edtf))} — ${esc(c.born ? (S.died[c.id] ? fmtEdtf(c.death && c.death.edtf) : 'жив') : (c.death ? fmtEdtf(c.death.edtf) : 'неизв.'))}</p>
            <p class="mk-caption" style="margin:2px 0 0">${esc(CULTURES[c.culture] || c.culture || '')} · ${esc(FAITHS[c.faith] || c.faith || '')}${c.born ? ' · [ИГРА]' : ` · значимость ${esc(c.significance || '—')} · ${relBadge(c.reliability)}`}</p>
            ${deathNote}
          </div>
        </div>
        ${gold}
        ${dyn ? `<div class="mk-row" style="flex-wrap:nowrap">${gonfanon(dyn.id, 32)}<span class="mk-col" style="gap:0;min-width:0"><span class="body">${esc(dyn.name_ru)}${dyn.name_hist_ru ? ' («' + esc(dyn.name_hist_ru) + '»)' : ''}</span><span class="mk-caption">${esc((dyn.coa && dyn.coa.note) || '')}</span></span></div>` : ''}
        <div class="mk-ornament"><i></i></div>
        <h3 class="heading" style="margin:0">Титулы</h3>
        <div class="proto-chips">${titles.length ? titles.map((t) => `<span class="mk-chip"><span>${esc(titleName(t))}</span></span>`).join('') : '<span class="body">Без земель</span>'}</div>
        <h3 class="heading" style="margin:8px 0 0">Семья</h3>
        <div class="mk-sheet proto-sheetcard" style="padding:4px 0">${famHtml}</div>
        <h3 class="heading" style="margin:8px 0 0">Нравы</h3>
        ${traits}
        <h3 class="heading" style="margin:8px 0 0">Навыки</h3>
        ${skills}
        <div class="proto-actions">
          <button class="mk-btn mk-btn--secondary" data-go-codex="${esc(c.id)}">${icon('quill', 'mk-i--20')}Кодекс · ${c.claims.length}</button>
          <button class="mk-btn mk-btn--secondary" data-go-dynasty="${esc(c.dynasty || '')}" ${c.dynasty ? '' : 'disabled'}>${icon('emblem-people', 'mk-i--20')}Род</button>
        </div>
        <h3 class="heading" style="margin:8px 0 0">Источники</h3>
        <div class="mk-sheet proto-sheetcard" style="padding:4px 16px">${c.claims.length ? claimsHtml(c.claims) : '<p class="body" style="margin:8px 0">Утверждений нет: персонаж рождён в игре [ИГРА], не историческое лицо.</p>'}</div>
        <p class="mk-caption">Классы: ${relBadge('A')} надёжно · ${relBadge('B')} вероятно · ${relBadge('C')} предположение. Реестр источников — content/sources.yaml.</p>
      </div></div>`;
    bindCommon(root);
    $$('[data-go-codex]', root).forEach((b) => b.addEventListener('click', () => go('#/codex/' + encodeURIComponent(b.dataset.goCodex))));
    $$('[data-go-dynasty]', root).forEach((b) => b.addEventListener('click', () => go('#/dynasty/' + encodeURIComponent(b.dataset.goDynasty))));
    $('.proto-scroll', root).scrollTop = 0;
  }

  // ───────────────────────────────────────────── держава и казна (S-09 / S-18)
  function chart(series, key) {
    const vals = []; const n = S.monthJ.length;
    for (let i = 0; i < n; i++) vals.push(valueAt(series, key, i) + (key === 'gold' && i <= S.monthIdx ? 0 : 0));
    const max = Math.max(1, ...vals); const min = Math.min(0, ...vals);
    const W = 340; const H = 110; const px = (i) => 8 + (i / (n - 1)) * (W - 16); const py = (v) => H - 16 - ((v - min) / (max - min)) * (H - 30);
    const pts = vals.map((v, i) => `${px(i).toFixed(1)},${py(v).toFixed(1)}`).join(' ');
    const nowX = px(S.monthIdx);
    const y0 = ymd(S.monthJ[0]).y; const y1 = ymd(S.monthJ[n - 1]).y;
    return `<svg class="proto-chart" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" role="img" aria-label="Казна по месяцам">
      <polygon class="area" points="${px(0)},${H - 16} ${pts} ${px(n - 1)},${H - 16}"/><polyline class="line" points="${pts}"/>
      <line class="now" x1="${nowX}" x2="${nowX}" y1="6" y2="${H - 16}"/><circle class="dot" cx="${nowX}" cy="${py(vals[S.monthIdx])}" r="3.5"/>
      <text x="8" y="${H - 2}">${y0}</text><text x="${W - 8}" y="${H - 2}" text-anchor="end">${y1}</text><text x="${W - 8}" y="14" text-anchor="end">${fmt(max)}</text></svg>`;
  }
  function renderRealm() {
    const root = $('#screen-realm');
    const c = S.ch[S.player]; const s = playerSeries(); const realm = realmInfo(S.player); const li = ledgerIdx();
    const v = (k) => valueAt(s, k, li);
    const last = s && s.last ? s.last : {};
    const row = (label, x) => `<li><span>${label}</span><span class="mk-num ${signCls(x)}">${fmtSigned(x, 2)}</span></li>`;
    const over = last.domain_counties > last.domain_limit;
    // 11 §6.2: доход удела = Σ доходов × (1 + k × Хозяйство) × Штраф_Предела; до штрафа = доход / множитель.
    const domainRaw = over && last.domain_limit_multiplier > 0 ? v('domain_income') / last.domain_limit_multiplier : v('domain_income');
    const domainNote = over ? `<li><span><span class="mk-term">Предел удела</span>: ${last.domain_counties} графств при пределе ${last.domain_limit}: весь доход удела × ${fmt(last.domain_limit_multiplier, 2)}</span><span class="mk-num mk-bad">${fmtSigned(-(domainRaw - v('domain_income')), 2)}</span></li>` : '';
    const vassals = allChars().filter((o) => S.rs[o.id] && S.rs[o.id].liege === S.player && !isDeadNow(o));
    const domain = S.data.counties.filter((o) => holderOf(o) === S.player).sort((a, b) => b.income_month - a.income_month || a.id.localeCompare(b.id));
    const tab = S.realmTab;
    let body = '';
    if (tab === 'treasury') {
      body = `
        <div class="mk-row">${currency('gold', cur('gold'), v('net'))}${currency('prestige', cur('prestige'), v('prestige_gain'))}${currency('piety', cur('piety'), v('piety_gain'))}</div>
        <div class="mk-breakdown mk-sheet proto-breakdown" role="group" aria-label="Разбор: доход в месяц">
          <h4 class="heading" style="margin:0">Доход в месяц · ${esc(fmtDate(S.monthJ[li], 'month'))}</h4>
          <p class="mk-breakdown__def">Золото, поступающее в казну державы ежемесячно (симуляция, 11 §6) [ИГРА].</p>
          <ul class="mk-breakdown__rows">
            ${row(`Подати удела (${last.domain_counties || 0} графств)${over ? ', до штрафа' : ''}`, domainRaw)}
            ${row('Доля вассалов', v('vassal_income'))}
            ${v('paid_to_liege') ? row('Дань сеньору', -v('paid_to_liege')) : ''}
            ${row('Содержание дружины', -v('retinue_upkeep'))}
            ${v('levy_upkeep') ? row('Ополчение', -v('levy_upkeep')) : ''}
            ${row('Двор', -v('court_upkeep'))}
            ${domainNote}
          </ul>
          <div class="mk-breakdown__total"><span>Итого</span><span class="mk-num">${fmtSigned(v('net'), 2)}</span></div>
        </div>
        ${S.adj.gold || S.adj.prestige || S.adj.piety ? `<p class="mk-caption">Решения игрока в прототипе: золото ${fmtSigned(S.adj.gold, 0)}, престиж ${fmtSigned(S.adj.prestige, 0)}, благочестие ${fmtSigned(S.adj.piety, 0)} (поверх снимка симуляции).</p>` : ''}
        <h3 class="heading" style="margin:8px 0 0">Казна за ${S.data.meta.years} лет</h3>
        <div class="mk-sheet proto-sheetcard" style="padding:8px">${chart(s, 'gold')}</div>
        <p class="mk-caption">Снимок mk-export: сид ${S.data.meta.seed}, хеш мира ${esc(S.data.meta.hash_final)}. Вертикальная черта — текущий месяц.</p>`;
    } else if (tab === 'vassals') {
      body = vassals.length ? `<div class="mk-sheet proto-sheetcard" style="padding:4px 0">${vassals.map((o) => { const os = seriesOf(o.id); const g = valueAt(os, 'gross', li); return charRow(o.id, styleOf(o), `<span class="mk-num mk-good">${fmtSigned(g, 1)}</span>`); }).join('')}</div><p class="mk-caption">Справа — валовой доход вассала в месяц; его доля идёт сеньору.</p>` : '<p class="body">Вассалов нет: все земли — домен правителя или сеньор их не держит.</p>';
    } else {
      body = `<div class="mk-sheet proto-sheetcard" style="padding:4px 16px">${domain.map((o) => `<div class="proto-claim"><div class="proto-claim__head"><span class="proto-claim__field">${esc(countyName(o))} <span class="mk-caption">${esc(modernName(o))}</span></span><span class="mk-num mk-good">${fmtSigned(o.income_month, 2)}</span></div><div class="proto-claim__src">Обжитость ${o.development} · Контроль ${o.control} % · ${(o.holdings || []).map((h) => HOLDING_RU[h.kind]).join(', ')}</div></div>`).join('')}</div>`;
    }
    root.innerHTML = header('Держава') + `
      <div class="proto-scroll"><div class="proto-pad proto-stack">
        <div class="proto-realm-head">${gonfanon(c.dynasty || c.id, 44)}<div style="min-width:0"><h1 class="proto-name">${esc(realm.name)}</h1><p class="mk-caption" style="margin:0">${esc(styleOf(c))} · ${realm.realm} графств в державе, ${realm.domain} в уделе</p></div></div>
        <div class="mk-tabs" role="tablist">
          <button class="mk-tab${tab === 'treasury' ? ' is-active' : ''}" role="tab" aria-selected="${tab === 'treasury'}" data-tab="treasury">Казна</button>
          <button class="mk-tab${tab === 'vassals' ? ' is-active' : ''}" role="tab" aria-selected="${tab === 'vassals'}" data-tab="vassals">Вассалы${vassals.length ? ` · ${vassals.length}` : ''}</button>
          <button class="mk-tab${tab === 'domain' ? ' is-active' : ''}" role="tab" aria-selected="${tab === 'domain'}" data-tab="domain">Удел · ${domain.length}</button>
        </div>
        ${body}
      </div></div>`;
    bindCommon(root);
    $$('[data-tab]', root).forEach((b) => b.addEventListener('click', () => { S.realmTab = b.dataset.tab; renderRealm(); }));
  }

  // ───────────────────────────────────────────── карты (09 B.2) и Весть
  const TYPE_LETTER = { tiding: 'В', deed: 'Д', plot: 'К', council: 'С', martial: 'Р', people: 'Л', legacy: 'Н', omen: 'З' };
  const TYPE_RU = { tiding: 'Весть', deed: 'Деяние', plot: 'Козни', council: 'Совет', martial: 'Ратный приём', people: 'Люди', legacy: 'Наследие', omen: 'Знамение' };
  function cardCost(cd) { const f = cd.gold_formula || {}; if (f.fixed != null) return f.fixed; return Math.max(f.min || 0, Math.round(annualIncome(S.player) * (f.share_of_annual_income || 0))); }
  function cardBlock(cd) {
    const c = S.ch[S.player];
    if (cd.seals > S.seals) return `Нужна ${cd.seals} Печать (есть ${S.seals}). Новые — в начале сезона.`;
    if (cardCost(cd) > cur('gold')) return `Нужно ${fmt(cardCost(cd))} золота (есть ${fmt(Math.floor(cur('gold')))}).`;
    if (cd.requires_faith && (cd.requires_faith === 'chr_united' ? !/^chr_/.test(c.faith || '') : c.faith !== cd.requires_faith)) return `Нужна христианская вера (у правителя — ${FAITHS[c.faith] || c.faith}).`;
    if (cd.target === 'county' && !S.data.counties.some((o) => holderOf(o) === S.player)) return 'Нет графств в уделе.';
    return '';
  }
  function cardHtml(cd, opts) {
    const o = opts || {};
    const cost = cardCost(cd);
    const short = cost > cur('gold');
    const seals = Array.from({ length: cd.seals || 0 }, () => icon('seal')).join('');
    const price = cost ? `<span class="mk-card__price${short ? ' is-short' : ''}">${icon('gold')}${fmt(cost)}</span>` : '';
    const blocked = cardBlock(cd);
    return `<article class="mk-card mk-card--${cd.type} mk-card--${cd.rarity}${o.lg ? ' mk-card--lg' : ''}${blocked ? ' is-unplayable' : ''}${o.selected ? ' is-selected' : ''}" ${o.i != null ? `style="--i:${o.i}" data-card="${esc(cd.id)}" tabindex="0" role="button"` : ''} aria-label="Карта. ${esc(TYPE_RU[cd.type])}. ${esc(cd.title_ru)}. Стоимость: ${cd.seals} печать${cost ? ', ' + cost + ' золота' : ''}. Цель: ${esc(cd.target_ru)}. Срок: ${cd.term} сезона">
      <header class="mk-card__head"><span class="mk-card__emblem">${icon('emblem-' + cd.type)}<b>${TYPE_LETTER[cd.type]}</b></span><span class="mk-card__cost"><span class="mk-card__seals">${seals}</span>${price}</span></header>
      <h3 class="mk-card__title">${esc(cd.title_ru)}</h3>
      <div class="mk-card__art">${icon('emblem-' + cd.type)}<span class="mk-card__target">${icon('target-' + cd.target)}</span><span class="mk-card__term-badge">${icon('hourglass')}${cd.term}</span></div>
      <p class="mk-card__rules">${esc(cd.rules_ru)}</p>
      <footer class="mk-card__foot"><span>${esc(cd.source_ru)}</span><span class="mk-card__term">${icon('hourglass')}${cd.term}</span></footer>
    </article>`;
  }
  function nextNode() {
    if (!S.h01on) return null;
    return S.h01.nodes.find((n) => !S.decided[n.id] && (!n.only_for || n.only_for.includes(playerTitle())));
  }
  function renderCards() {
    const root = $('#screen-cards');
    const t = ymd(S.j);
    const hand = S.hand.map((id) => S.cards.hand.find((c) => c.id === id)).filter(Boolean);
    const mid = (hand.length - 1) / 2;
    const fan = hand.map((cd, k) => cardHtml(cd, { i: k - mid })).join('');
    const sealIcons = Array.from({ length: Math.max(S.sealsMax, S.seals) }, (_, k) => `<i class="mk-i mk-i--seal${k >= S.seals ? ' is-spent' : ''}" aria-hidden="true"></i>`).join('');
    const node = S.pending.length ? S.h01.nodes.find((n) => n.id === S.pending[0]) : nextNode();
    const nodeTrig = node ? parseDate(variant() === 'northumbria' && node.trigger.date_northumbria ? node.trigger.date_northumbria : node.trigger.date) : 0;
    const tiding = node ? `
      <button class="proto-tiding mk-sheet" id="tiding" ${S.pending.includes(node.id) ? '' : ''}>
        <span class="mk-chronicle-seal" aria-hidden="true">${icon('seal')}<b>Л</b></span>
        <span style="min-width:0;flex:1"><span class="mk-caption" style="display:block">Весть · цепочка ${esc(S.h01.chain.id)} «${esc(S.h01.chain.title_ru)}», узел ${node.node} из ${S.h01.chain.nodes_total}</span>
          <span class="card-title" style="display:block">${esc(node.title_ru)}</span>
          <span class="mk-caption" style="display:block">${S.pending.includes(node.id) ? 'Требует решения — открыть' : `Придёт ${esc(fmtDate(nodeTrig))} — перейти к дате`}</span></span>
        ${icon('seal', 'mk-i--32')}
      </button>` : `<button class="proto-tiding mk-sheet" disabled><span class="body">${S.h01on ? 'Вести цепочки H-01 в этом снимке решены.' : 'Для этого пакета цепочек Вестей пока нет (в 1066 их не написано).'}</span></button>`;
    root.innerHTML = header('Карты') + `
      <div class="proto-scroll"><div class="proto-pad proto-stack">
        <div class="mk-row" style="justify-content:space-between">
          <div class="mk-col" style="gap:4px"><span class="mk-caption">ПЕЧАТИ СЕЗОНА · ${SEASONS[Math.floor((t.m - 1) / 3)]} ${t.y}</span><div class="mk-seals" aria-label="Печати: ${S.seals} из ${S.sealsMax}">${sealIcons}</div></div>
          <div class="mk-col" style="gap:4px;align-items:flex-end"><span class="mk-caption">ЗОЛОТО</span>${currency('gold', cur('gold'))}</div>
        </div>
        <p class="mk-caption" style="margin:0">${esc(S.cards.seals_rule_ru)}</p>
        <h3 class="heading" style="margin:4px 0 0">Весть</h3>
        ${tiding}
        <h3 class="heading" style="margin:4px 0 0">Рука · ${hand.length} из 5</h3>
        <p class="mk-caption" style="margin:0">Тап по карте — увеличить и разыграть. Карты из таблицы примеров 09 §B.12; это системные карты, не исторические утверждения.</p>
      </div>
      <div class="proto-handzone"><div class="mk-hand" aria-label="Рука">${fan || '<p class="body" style="align-self:center">Рука пуста до нового сезона.</p>'}</div></div>
      </div>`;
    bindCommon(root);
    $$('[data-card]', root).forEach((el) => { const open = () => openCard(el.dataset.card); el.addEventListener('click', open); el.addEventListener('keydown', (e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); open(); } }); });
    const td = $('#tiding', root);
    if (td && node) td.addEventListener('click', () => { if (!S.pending.includes(node.id)) fastForward(nodeTrig); if (S.pending.includes(node.id)) openEvent(node.id); });
  }
  function targetsFor(cd) {
    if (cd.target === 'county') return S.data.counties.filter((o) => holderOf(o) === S.player).sort((a, b) => b.income_month - a.income_month || a.id.localeCompare(b.id)).slice(0, 4).map((o) => [o.id, countyName(o)]);
    if (cd.id === 'card.embassy') return S.realms.filter((r) => r.ruler !== S.player && r.tier !== 'county' && !S.died[r.ruler]).sort(rulerSort).slice(0, 4).map((r) => [r.ruler, chName(r.ruler)]);
    return [];
  }
  function openCard(id) {
    const cd = S.cards.hand.find((c) => c.id === id);
    if (!cd) return;
    const targets = targetsFor(cd);
    let target = targets.length ? targets[0][0] : null;
    const blocked = cardBlock(cd);
    const ov = $('#overlay');
    const draw = () => {
      const gain = cd.id === 'card.taxes' && target ? 1.5 * S.cty[target].income_month * (((S.ch[S.player].sim && S.ch[S.player].sim.skills.stewardship) || 5) / 10) : 0;
      ov.innerHTML = `<div class="proto-overlay__scroll"><div class="proto-cardview">
        ${cardHtml(cd, { lg: true })}
        <div class="mk-sheet proto-sheetcard" style="width:100%">
          <p class="body" style="margin:0 0 6px">${esc(TYPE_RU[cd.type])} · Молва: обыденная · цель: ${esc(cd.target_ru)}</p>
          ${targets.length ? `<div class="proto-chips" role="radiogroup" aria-label="Цель">${targets.map(([tid, n]) => `<button class="mk-chip${tid === target ? ' is-selected' : ''}" data-target="${esc(tid)}" role="radio" aria-checked="${tid === target}"><span>${esc(n)}</span></button>`).join('')}</div>` : ''}
          <div class="mk-consequences" style="margin-top:8px">
            ${cd.seals ? `<span class="mk-bad">${icon('seal')}${MINUS}${cd.seals}</span>` : ''}
            ${cardCost(cd) ? `<span class="mk-bad">${icon('gold')}${MINUS}${fmt(cardCost(cd))}</span>` : ''}
            ${gain ? `<span class="mk-good">${icon('gold')}+${fmt(gain, 1)}</span>` : ''}
            ${cd.effects.piety ? `<span class="mk-good">${icon('piety')}+${cd.effects.piety}</span>` : ''}
            ${cd.shown_only_ru.map((s) => `<span class="mk-chance">${esc(s)}</span>`).join('')}
          </div>
          <p class="mk-caption" style="margin:6px 0 0">Подчёркнутые серым эффекты (Разлад, расположение) в прототипе только записываются в Летопись: этих систем в симуляции ещё нет.</p>
          <div class="proto-actions">
            <button class="mk-btn mk-btn--secondary" id="card-cancel">Вернуть в руку</button>
            <button class="mk-btn mk-btn--primary" id="card-play" ${blocked ? 'disabled' : ''}>${icon('seal', 'mk-btn__seal')}Разыграть</button>
          </div>
          ${blocked ? `<span class="mk-btn__reason">${icon('lock', 'mk-i--16')} ${esc(blocked)}</span>` : ''}
        </div></div></div>`;
      ov.hidden = false;
      $$('[data-target]', ov).forEach((b) => b.addEventListener('click', () => { target = b.dataset.target; draw(); }));
      $('#card-cancel').addEventListener('click', closeOverlay);
      $('#card-play').addEventListener('click', () => {
        const cost = cardCost(cd);
        S.seals -= cd.seals; S.adj.gold += gain - cost;
        if (cd.effects.piety) S.adj.piety += cd.effects.piety;
        S.hand = S.hand.filter((x) => x !== cd.id); S.played.push(cd.id);
        const tname = target ? (S.cty[target] ? countyName(S.cty[target]) : chName(target)) : null;
        const parts = [cost ? `золото ${MINUS}${fmt(cost)}` : '', gain ? `золото +${fmt(gain, 1)}` : '', cd.effects.piety ? `благочестие +${cd.effects.piety}` : ''].concat(cd.shown_only_ru).filter(Boolean);
        addChron({ j: S.j, precision: 'day', kind: 'player', icon: 'emblem-' + cd.type, text: `${chName(S.player)}: «${cd.title_ru}»${tname ? ' — ' + tname : ''}.`, note: parts.join('; ') });
        closeOverlay(); renderCards(); toast(`Сыграно: ${cd.title_ru}`);
      });
    };
    draw();
  }
  function closeOverlay() { const ov = $('#overlay'); if (ov) { ov.hidden = true; ov.innerHTML = ''; } }

  function openEvent(id) {
    const n = S.h01.nodes.find((x) => x.id === id);
    if (!n) return;
    const vr = n.options[variant()] ? variant() : Object.keys(n.options)[0];
    const opts = n.options[vr];
    const text = vr === 'northumbria' && n.text_ru_northumbria ? n.text_ru_northumbria : n.text_ru;
    const decidedNow = S.decided[id];
    // 09 §C.0.2: исход («как было») не раскрывается до выбора. Для правителя Нортумбрии Весть приходит до штурма,
    // поэтому до решения в сноске только уже случившийся факт (Йорк у данов), остальное — после выбора.
    const spoils = vr === 'northumbria' && !decidedNow;
    const facts = spoils ? n.hist_ref.facts_used.slice(0, 1) : n.hist_ref.facts_used;
    const footnote = spoils ? `Исторический факт: ${facts[0].claim}` : n.footnote_ru;
    const worst = facts.map((f) => f.reliability).sort().pop();
    const figs = n.figures.map((fid) => S.ch[fid] ? portrait(S.ch[fid], '', { dead: vr !== 'northumbria' && id === 'H-01.n1' }) : '').join('');
    const optGold = (o) => (o.gold_from ? Math.round(annualIncome(o.gold_from.ruler) * o.gold_from.share_of_annual_income) : (o.gold || 0));
    const optBlocked = (o) => (o.seals && o.seals > S.seals ? `Нужна ${o.seals} Печать (есть ${S.seals})` : optGold(o) < 0 && -optGold(o) > cur('gold') ? `Нужно ${fmt(-optGold(o))} золота (есть ${fmt(Math.floor(cur('gold')))})` : '');
    const ov = $('#overlay');
    const decided = decidedNow;
    const optionsHtml = decided ? `
        <div class="proto-result" role="status">
          <b class="body" style="display:block">Решение: ${esc(decided.text)}</b>
          <span class="mk-caption">Записано в Летопись как решение игрока («иначе, чем было», если вариант не исторический).</span>
          <p class="proto-claim__note" style="margin-top:6px">${esc(n.as_it_was_ru)}</p>
        </div>
        <button class="mk-btn mk-btn--secondary mk-btn--block" id="ev-done">${icon('map', 'mk-i--20')}Вернуться к карте</button>`
      : opts.map((o, k) => {
        const g = optGold(o); const b = optBlocked(o);
        return `<button class="mk-option" data-opt="${k}" ${b ? 'disabled' : ''}>
          <span>${b ? icon('lock', 'mk-i--16') + ' ' : ''}${esc(o.text_ru)}</span>
          <span class="mk-consequences">
            ${o.seals ? `<span class="mk-bad">${icon('seal')}${MINUS}${o.seals}</span>` : ''}
            ${g ? `<span class="${signCls(g)}">${icon('gold')}${fmtSigned(g)}</span>` : ''}
            ${o.prestige ? `<span class="${signCls(o.prestige)}">${icon('prestige')}${fmtSigned(o.prestige)}</span>` : ''}
            ${(o.other_ru || []).map((s) => `<span class="mk-chance">${/^[А-ЯЁ][а-яё]+ [+−-]/.test(s) ? icon('target-character') : ''}${esc(s)}</span>`).join('')}
            ${b ? `<span class="mk-chance">${esc(b)}</span>` : ''}
          </span>
        </button>`;
      }).join('');
    ov.innerHTML = `<div class="proto-overlay__scroll">
      <article class="mk-event is-urgent" aria-label="Весть: ${esc(n.title_ru)}">
        <div class="mk-event__art">
          <span class="mk-event__mark">${icon('emblem-tiding')}</span>
          <div class="mk-event__figures">${figs}</div>
          <div class="mk-event__plate"><span class="mk-event__chain">Цепочка «${esc(S.h01.chain.title_ru)}» · узел ${n.node} из ${S.h01.chain.nodes_total}</span><h3 class="event-title" style="margin:2px 0 0">${esc(n.title_ru)}</h3></div>
          <button class="mk-btn mk-btn--icon mk-event__collapse" id="ev-collapse" aria-label="Свернуть в ленту Свитков" style="color:var(--on-primary)">${icon('collapse', 'mk-i--20')}</button>
        </div>
        <div class="mk-event__body mk-sheet" style="position:relative">
          <p class="mk-event__text"><span class="mk-dropcap">${esc(text[0])}</span>${esc(text.slice(1))}</p>
          <p class="proto-flavour">Текст Летописца — художественный пересказ (09 §C.0.1: «текст — наш»); факты — только в сноске «Летопись».</p>
          <button class="mk-event__note" id="ev-note" style="background:none;border:0;padding:0;text-align:left;cursor:pointer;color:inherit" aria-expanded="false">
            <span class="mk-chronicle-seal" aria-label="Печать Летописи">${icon('seal')}<b>Л</b></span>
            <span>${esc(footnote)} · класс ${esc(worst)} — тап: источники</span>
          </button>
          <div id="ev-sources" hidden>${facts.map((f) => `<div class="proto-claim"><div class="proto-claim__head"><span class="proto-claim__field">${esc(f.claim)}</span>${relBadge(f.reliability)}</div><div class="proto-claim__src">${srcLine(f.sources)}</div>${f.note_ru ? `<p class="proto-claim__note">${esc(f.note_ru)}</p>` : ''}</div>`).join('')}<p class="mk-caption">Узел ${esc(n.id)} · ${esc(S.h01.review.state)} · ${esc(S.h01.review.authored_by)}. Запреты цепочки: ${esc((n.forbidden_claims || []).join(', ') || '—')}.</p></div>
          ${optionsHtml}
        </div>
      </article></div>`;
    ov.hidden = false;
    $('#ev-note').addEventListener('click', () => { const s = $('#ev-sources'); s.hidden = !s.hidden; $('#ev-note').setAttribute('aria-expanded', String(!s.hidden)); });
    $('#ev-collapse').addEventListener('click', () => { closeOverlay(); renderHud(); });
    const done = $('#ev-done'); if (done) done.addEventListener('click', () => { closeOverlay(); go('#/map'); });
    $$('[data-opt]', ov).forEach((b) => b.addEventListener('click', () => {
      const o = opts[Number(b.dataset.opt)]; const g = optGold(o);
      S.seals -= o.seals || 0; S.adj.gold += g; S.adj.prestige += o.prestige || 0;
      S.decided[id] = { opt: o.id, text: o.text_ru };
      S.pending = S.pending.filter((x) => x !== id);
      const parts = [o.seals ? `Печать ${MINUS}${o.seals}` : '', g ? `золото ${fmtSigned(g)}` : '', o.prestige ? `престиж ${fmtSigned(o.prestige)}` : ''].concat(o.other_ru || []).filter(Boolean);
      addChron({ j: S.j, precision: 'day', kind: 'player', icon: 'seal', text: `«${n.title_ru}»: ${o.text_ru}.`, note: (parts.join('; ') || 'без последствий') + (o.as_it_was ? ' · как было' : ' · иначе, чем было') });
      S.autoReason = '';
      openEvent(id); renderHud();
    }));
  }

  // ───────────────────────────────────────────── летопись (S-17)
  function renderChron() {
    const root = $('#screen-chron');
    const f = S.filter;
    const list = S.chronicle.filter((e) => e.j <= S.j && (f === 'all' || (f === 'history' ? e.kind === 'history' : f === 'sim' ? e.kind === 'sim' : e.kind === 'player'))).slice().sort((a, b) => b.j - a.j || b.seq - a.seq);
    let year = null; let html = '';
    list.forEach((e) => {
      const y = ymd(e.j).y;
      if (y !== year) { year = y; html += `<div class="proto-year mk-ornament"><span class="heading">${y}</span></div>`; }
      const hist = e.kind === 'history';
      const simE = e.kind === 'sim';
      html += `<div class="proto-entry ${hist || simE ? 'mk-sheet' : 'proto-entry--player'}${simE ? ' proto-entry--sim' : ''}">
        <span class="proto-entry__icon">${icon(e.icon || 'quill', 'mk-i--20')}</span>
        <div class="proto-entry__body">
          <div class="proto-entry__date">${esc(fmtDate(e.j, e.precision))}${hist ? ' · история' : simE ? ' · игра [ИГРА]' : ' · ваша летопись'}</div>
          <p class="proto-entry__text">${e.who && S.ch[e.who] ? `<a class="mk-term" href="#/char/${encodeURIComponent(e.who)}">${esc(e.text)}</a>` : esc(e.text)}</p>
          ${e.note ? `<p class="mk-caption" style="margin:0">${esc(e.note)}</p>` : ''}
          ${hist && e.sources ? `<div class="mk-event__note" style="margin-top:4px"><span class="mk-chronicle-seal proto-seal-sm" aria-label="Печать Летописи">${icon('seal')}<b>Л</b></span><span class="proto-claim__src" style="flex:1">${srcLine(e.sources)}</span>${relBadge(e.reliability)}</div>` : ''}
        </div></div>`;
    });
    root.innerHTML = header('Летопись') + `
      <div class="proto-scroll"><div class="proto-pad">
        <div class="proto-chips" role="radiogroup" aria-label="Фильтр">
          ${[['all', 'Все'], ['history', 'История'], ['sim', 'Игра'], ['player', 'Мои решения']].map(([k, n]) => `<button class="mk-chip${f === k ? ' is-selected' : ''}" data-filter="${k}" role="radio" aria-checked="${f === k}"><span>${n}</span></button>`).join('')}
        </div>
        <p class="mk-caption" style="margin:8px 0 0">История — даты и факты из записей content/${S.data.meta.pack} и цепочки H-01 с источниками и классом A/B/C; появляются по мере хода времени. Игра — события симуляции (рождения, смерти, наследование, смена держав): не история, у них нет источников [ИГРА]. Решения игрока — тоже не история (09 §C.0.1).</p>
        ${html || '<p class="body">Пока пусто: запустите время на карте.</p>'}
      </div></div>`;
    bindCommon(root);
    $$('[data-filter]', root).forEach((b) => b.addEventListener('click', () => { S.filter = b.dataset.filter; renderChron(); }));
  }

  // ───────────────────────────────────────────── жизненный цикл во времени
  const allChars = () => S.data.characters.concat(S.born);
  /** Дети: из записей пакета и рождённые в игре, которые уже родились. */
  function kidsOf(c) {
    const out = (c.children || []).filter((k) => S.ch[k] && bornYet(S.ch[k]));
    S.born.forEach((b) => { if ((b.father === c.id || b.mother === c.id) && bornYet(b) && !out.includes(b.id)) out.push(b.id); });
    return out;
  }
  /** Супруги: из записей и браки, случившиеся в игре. */
  function spousesOf(c) {
    const out = c.spouses.map((x) => x);
    (S.extraSp[c.id] || []).forEach((id) => { if (!out.some((x) => x.id === id)) out.push({ id, type: 'marriage', reliability: null }); });
    return out;
  }
  const isPlayerKin = (id) => { const c = S.ch[id]; const p = S.ch[S.player]; return !!(c && p && c.dynasty && c.dynasty === p.dynasty); };
  const TIER_WORD = { empire: 'империя', kingdom: 'королевство', duchy: 'область', county: 'графство' };
  function lifeChron(e, extra) {
    const cl = e.claim || {};
    addChron(Object.assign({ j: parseDate(e.date), precision: 'day', kind: e.origin === 'history' ? 'history' : 'sim',
      icon: e.kind === 'death' ? 'candle-discord' : e.kind === 'marriage' ? 'emblem-people' : e.kind === 'succession' ? 'prestige' : 'quill',
      text: e.text_ru, note: e.origin === 'history' ? cl.note : 'Симуляция [ИГРА]: не историческое событие.', reliability: cl.reliability, sources: cl.sources, who: e.who }, extra || {}));
  }
  /** Применяет к состоянию мира события жизненного цикла и смены держав, наступившие к текущему дню. */
  function applyLifeAndControl() {
    const d = S.data;
    const tally = S.tally;
    const lv = d.life_events;
    while (S.lifeCur < lv.length && parseDate(lv[S.lifeCur].date) <= S.j) {
      const e = lv[S.lifeCur++];
      if (e.kind === 'death') {
        S.died[e.who] = parseDate(e.date);
        const ruler = tierOf(e.who) !== 'none';
        if (ruler || isPlayerKin(e.who) || e.who === S.player) { lifeChron(e); toast(e.text_ru + (ruler ? ' — правитель' : '')); }
        else lifeChron(e);
        if (tally) tally.deaths++;
        if (e.who === S.player) S.succ = { id: e.who, j: S.j, best: -1 };
      } else if (e.kind === 'birth' || e.kind === 'arrival') {
        S.enteredSet[e.who] = true;
        lifeChron(e);
        if (tally) tally.births++;
        if (isPlayerKin(e.who) || e.kind === 'arrival') toast(e.text_ru);
      } else if (e.kind === 'marriage') {
        (S.extraSp[e.who] = S.extraSp[e.who] || []).push(e.other);
        (S.extraSp[e.other] = S.extraSp[e.other] || []).push(e.who);
        lifeChron(e);
        if (tally) tally.marriages++;
        if (isPlayerKin(e.who) || isPlayerKin(e.other)) toast(e.text_ru);
      } else if (e.kind === 'succession') {
        if (S.holds[e.who]) S.holds[e.who].delete(e.title);
        if (e.other) (S.holds[e.other] = S.holds[e.other] || new Set()).add(e.title);
        const big = TIER_RANK[e.title_tier] >= 2;
        if (big) { lifeChron(e); toast(e.text_ru); }
        if (tally && big) tally.successions++;
        if (S.succ && S.succ.id === e.who && S.succ.j === S.j && e.other && TIER_RANK[e.title_tier] > S.succ.best) {
          S.succ.best = TIER_RANK[e.title_tier];
          S.prevPlayer = S.succ.id;
          S.player = e.other;
          S.selectedRuler = e.other;
          S.hudKey = '';
          addChron({ j: S.j, precision: 'day', kind: 'player', icon: 'seal', text: `Правление переходит к ${chName(e.other)}.`, note: `Вы играете за наследника: ${styleOf(S.ch[e.other])}.` });
          setSpeed(0, `Смерть правителя: теперь ${chName(e.other)}`);
        }
      }
    }
    // Правитель умер, а наследника по журналу нет: пауза и пометка.
    if (S.succ && S.succ.j === S.j && S.succ.best < 0 && !S.succ.warned && S.succ.id === S.player) {
      const heirLess = !lv.some((e) => e.kind === 'succession' && e.who === S.succ.id && parseDate(e.date) === S.j && e.other);
      if (heirLess && S.lifeCur >= lv.length || heirLess && lv[S.lifeCur] && parseDate(lv[S.lifeCur].date) > S.j) { S.succ.warned = true; setSpeed(0, 'Правитель умер, наследника нет'); }
    }
    const cl = d.county_changes;
    let recolor = false;
    while (S.ctlCur < cl.length && parseDate(cl[S.ctlCur].date) <= S.j) {
      const c = cl[S.ctlCur++];
      const old = S.cc[c.county];
      const topChanged = old.top_title !== c.top_title;
      S.cc[c.county] = { holder: c.holder, top_ruler: c.top_ruler, top_title: c.top_title };
      if (topChanged) {
        recolor = true;
        const cty = S.cty[c.county];
        const text = c.top_title ? `${countyName(cty)}: теперь в державе «${S.ttl[c.top_title] ? S.ttl[c.top_title].name_ru : chName(c.top_ruler)}»` : `${countyName(cty)}: без верховного сюзерена`;
        addChron({ j: parseDate(c.date), precision: 'month', kind: 'sim', icon: 'map', text, note: 'Смена державы на карте (помесячный срез симуляции) [ИГРА].' });
        if (S.tally) S.tally.recolor++;
        const mine = (c.top_title && c.top_title === primaryOf(S.player)) || (old.top_title && old.top_title === primaryOf(S.player));
        if (mine) toast(text);
      }
    }
    const rc = d.ruler_changes;
    while (S.rcCur < rc.length && parseDate(rc[S.rcCur].date) <= S.j) {
      const r = rc[S.rcCur++];
      S.rs[r.who] = { liege: r.liege, primary_title: r.primary_title, top_tier: r.top_tier };
    }
    if (recolor) { recolorAll(); if (!$('#screen-map').hidden) drawLabels(); }
  }
  /** «+1 год»: быстрая прокрутка на 365 дней; остановка — на Вести, смерти правителя или конце снимка. */
  function jumpYear() {
    if (!S.player) return;
    setSpeed(0);
    S.tally = { deaths: 0, births: 0, marriages: 0, successions: 0, recolor: 0 };
    for (let i = 0; i < 365 && S.j < S.endJ; i++) { advanceDay(); if (S.autoReason) break; }
    const t = S.tally; S.tally = null;
    toast(`За год: смертей ${t.deaths}, рождений ${t.births}, браков ${t.marriages}, наследований ${t.successions}, смен державы ${t.recolor}.`);
    renderHud();
    if (!$('#screen-map').hidden) drawLabels();
  }

  // ───────────────────────────────────────────── «Род» — древо рода (06 §S: Род)
  function dynastyMembers(dyn) {
    const ids = dyn.members.slice();
    S.born.forEach((b) => { if (b.dynasty === dyn.id) ids.push(b.id); });
    return ids.filter((id) => S.ch[id] && bornYet(S.ch[id]));
  }
  function birthKey(c) { return c.birth && c.birth.game ? parseDate(c.birth.game) : 1e9; }
  function treeNode(id, M, seen, depth) {
    seen.add(id);
    const c = S.ch[id];
    const dead = isDeadNow(c);
    const sp = spousesOf(c).filter((x) => S.ch[x.id]);
    const kids = kidsOf(c).filter((k) => M.has(k) && !seen.has(k)).sort((a, b) => (birthKey(S.ch[a]) - birthKey(S.ch[b])) || a.localeCompare(b));
    const own = primaryOf(id) ? styleOf(c) : '';
    const dates = `${fmtEdtf(c.birth && c.birth.edtf)} — ${dead ? fmtEdtf(c.death && c.death.edtf) : 'жив'}`;
    const spHtml = sp.map((x) => `<button class="proto-tsp" data-char="${esc(x.id)}" aria-label="Супруг: ${esc(chName(x.id))}">${icon('emblem-people', 'mk-i--16')}<span>${esc(chName(x.id))}</span>${x.reliability ? relBadge(x.reliability) : ''}</button>`).join('');
    const kidsHtml = kids.map((k) => treeNode(k, M, seen, depth + 1)).join('');
    return `<li class="proto-tnode${dead ? ' is-dead' : ''}">
      <button class="mk-sheet proto-tcard" data-char="${esc(id)}" aria-label="${esc(chName(id))}${dead ? ', умер' : ''}">
        ${portrait(c, 's', { dead })}
        <span class="proto-tcard__main"><b class="proto-tcard__name">${esc(chName(id))}${c.id === S.player ? ' ★' : ''}</b>
          <span class="proto-tcard__sub">${esc(dates)}${own ? ' · ' + esc(own) : ''}</span>
          <span class="proto-tcard__tags">${c.born ? '<span class="proto-tag">[ИГРА] рождён в игре</span>' : relBadge(c.reliability)}${dead ? '<span class="proto-tag">†</span>' : ''}</span></span>
      </button>
      ${spHtml ? `<div class="proto-tsps">${spHtml}</div>` : ''}
      ${kidsHtml ? `<ul class="proto-tree">${kidsHtml}</ul>` : ''}</li>`;
  }
  function renderDynasty(arg) {
    const root = $('#screen-dynasty');
    const me = S.ch[S.player];
    const list = S.data.dynasties.filter((d) => dynastyMembers(d).length > 0);
    const want = arg || S.dynasty || (me && me.dynasty) || (list[0] && list[0].id);
    const dyn = S.dyn[want] || list[0];
    S.dynasty = dyn ? dyn.id : null;
    list.sort((a, b) => (Number(b.id === (me && me.dynasty)) - Number(a.id === (me && me.dynasty))) || (dynastyMembers(b).length - dynastyMembers(a).length) || a.id.localeCompare(b.id));
    const chips = list.map((d) => `<button class="mk-chip${dyn && d.id === dyn.id ? ' is-selected' : ''}" data-dyn="${esc(d.id)}" role="radio" aria-checked="${!!dyn && d.id === dyn.id}"><span>${esc(d.name_ru)} · ${dynastyMembers(d).length}</span></button>`).join('');
    let body = '<p class="body">В этом пакете нет родов с известными членами.</p>';
    if (dyn) {
      const ids = dynastyMembers(dyn); const M = new Set(ids);
      const parentIn = (c) => (c.father && M.has(c.father) ? c.father : c.mother && M.has(c.mother) ? c.mother : null);
      const roots = ids.filter((id) => !parentIn(S.ch[id])).sort((a, b) => (birthKey(S.ch[a]) - birthKey(S.ch[b])) || a.localeCompare(b));
      const seen = new Set();
      let tree = roots.map((id) => (seen.has(id) ? '' : treeNode(id, M, seen, 0))).join('');
      ids.forEach((id) => { if (!seen.has(id)) tree += treeNode(id, M, seen, 0); });
      const alive = ids.filter((id) => !isDeadNow(S.ch[id])).length;
      const founder = dyn.founder && S.ch[dyn.founder] ? chName(dyn.founder) : null;
      body = `
        <div class="mk-row" style="flex-wrap:nowrap">${gonfanon(dyn.id, 40)}<span class="mk-col" style="gap:0;min-width:0"><b class="heading proto-wrap">${esc(dyn.name_ru)}${dyn.name_hist_ru ? ' («' + esc(dyn.name_hist_ru) + '»)' : ''}</b><span class="mk-caption">${ids.length} в древе, живых ${alive}${founder ? ' · основатель: ' + esc(founder) : ''}${dyn.founder_legendary ? ' (предание)' : ''}</span></span></div>
        <p class="mk-caption" style="margin:0">${esc(((dyn.coa && dyn.coa.note) || '').replace(/\s*$/, '').replace(/([^.!?])$/, '$1.'))} Древо строится по полям father/mother записей пакета и по рождениям в игре; браки в игре дописываются у супругов. Тап — карточка персонажа.</p>
        <ul class="proto-tree proto-tree--root">${tree}</ul>`;
    }
    root.innerHTML = header('Род') + `<div class="proto-scroll"><div class="proto-pad proto-stack">
      <div class="proto-hscroll" role="radiogroup" aria-label="Роды">${chips}</div>
      ${body}
      <p class="mk-caption">† — умер к ${esc(fmtDate(S.j))}; ★ — ваш правитель; ${relBadge('A')}${relBadge('B')}${relBadge('C')} — достоверность записи персонажа; [ИГРА] — рождён в симуляции, без источников.</p>
    </div></div>`;
    bindCommon(root);
    $$('[data-dyn]', root).forEach((b) => b.addEventListener('click', () => { S.dynasty = b.dataset.dyn; renderDynasty(b.dataset.dyn); }));
  }

  // ───────────────────────────────────────────── «Кодекс» — утверждения и источники персонажа
  const CLASS_RU = { primary: 'первичный', narrative: 'повествовательный', secondary: 'научная литература', charter: 'грамота', chronicle: 'хроника', annals: 'анналы' };
  const className = (c) => (c || '').split('/').map((x) => CLASS_RU[x] || x).join(' / ');
  function eventClaimsFor(id) {
    const out = [];
    const take = (e) => { if ((e.who === id || e.with === id || e.other === id) && e.claim && e.claim.sources) out.push(e); };
    S.data.events.forEach(take);
    S.data.life_events.forEach((e) => { if (e.origin === 'history') take(e); });
    return out.sort((a, b) => parseDate(a.date) - parseDate(b.date));
  }
  function claimCard(cl) {
    let value = cl.value || '';
    if (/^ch\./.test(value)) value = chName(value);
    else if (/^(kgd|dch|cty)\./.test(value)) value = value.split(';').map((v) => titleName(v.trim().split(' ')[0])).join('; ');
    else if (/^\[?\d{4}|^X{4}/.test(value)) value = fmtEdtf(value);
    const srcs = (cl.sources || []).map((r) => {
      const so = S.src[r.src];
      const unchecked = /проверить/.test(r.locus || '');
      return `<li class="proto-csrc"><b>${esc(so ? so.title_ru : r.src)}</b>${so && so.composed ? ` <span class="mk-caption">· ${esc(so.composed)}</span>` : ''}
        <span class="proto-csrc__loc${unchecked ? ' is-unchecked' : ''}">${esc(r.locus || '—')}${unchecked ? ' — локус не сверен' : ''}</span>
        ${so ? `<span class="mk-caption">тип: ${esc(className(so.class) || '—')}${so.bias_ru ? ' · ' + esc(so.bias_ru) : ''}</span>` : ''}</li>`;
    }).join('');
    return `<article class="mk-sheet proto-ccard">
      <header class="proto-claim__head"><span class="proto-claim__field">${esc(FIELD_RU[cl.field] || cl.field)}${value ? ': ' + esc(value) : ''}</span>${relBadge(cl.reliability)}</header>
      <ul class="proto-csrcs">${srcs || '<li class="mk-caption">источников нет</li>'}</ul>
      ${cl.note ? `<p class="proto-claim__note">${esc(cl.note)}</p>` : ''}</article>`;
  }
  function renderCodex(id) {
    const c = S.ch[id];
    const root = $('#screen-codex');
    if (!c) { root.innerHTML = header('Кодекс') + `<div class="proto-pad"><p class="body">Нет такого персонажа: ${esc(id)}</p></div>`; bindCommon(root); return; }
    if (S.codexFor !== id) { S.codexFor = id; S.codexFilter = 'all'; }
    const f = S.codexFilter;
    const cnt = { A: 0, B: 0, C: 0 };
    c.claims.forEach((cl) => { if (cnt[cl.reliability] != null) cnt[cl.reliability]++; });
    const evs = eventClaimsFor(id);
    evs.forEach((e) => { if (cnt[e.claim.reliability] != null) cnt[e.claim.reliability]++; });
    const claims = c.claims.filter((cl) => f === 'all' || cl.reliability === f);
    const evShown = evs.filter((e) => f === 'all' || e.claim.reliability === f);
    const srcSet = new Set();
    c.claims.concat(evs.map((e) => e.claim)).forEach((cl) => (cl.sources || []).forEach((r) => srcSet.add(r.src)));
    const chips = [['all', `Все · ${c.claims.length + evs.length}`], ['A', `A · ${cnt.A}`], ['B', `B · ${cnt.B}`], ['C', `C · ${cnt.C}`]]
      .map(([k, n]) => `<button class="mk-chip${f === k ? ' is-selected' : ''}" data-cf="${k}" role="radio" aria-checked="${f === k}"><span>${n}</span></button>`).join('');
    root.innerHTML = header('Кодекс', '#/char/' + encodeURIComponent(id)) + `<div class="proto-scroll"><div class="proto-pad proto-stack">
      <div class="proto-hero">${portrait(c, 'm', { dead: isDeadNow(c) })}
        <div class="proto-hero__text"><h1 class="proto-name">${esc(chName(id))}</h1>
          <p class="body" style="margin:4px 0 0">${esc(fmtEdtf(c.birth && c.birth.edtf))} — ${esc(isDeadNow(c) ? fmtEdtf(c.death && c.death.edtf) : c.born ? 'жив' : (c.death ? fmtEdtf(c.death.edtf) : 'неизв.'))}</p>
          <p class="mk-caption" style="margin:2px 0 0">${c.born ? '[ИГРА] рождён в игре' : `запись ${esc(c.review_state)} · ${esc(c.authored_by || '')} · ${relBadge(c.reliability)}`}</p></div></div>
      ${c.born ? `<div class="mk-banner mk-banner--info">${icon('warning')}<div><b>Утверждений нет</b>${esc(c.note_ru)}</div></div>` : `<div class="mk-banner mk-banner--warning">${icon('warning')}<div><b>Черновик ИИ</b>Утверждения ждут проверки историком. Локус «[проверить]» — точное место в источнике не сверено, это не подтверждение.</div></div>`}
      <div class="mk-row" style="gap:8px">
        <span class="mk-caption">Достоверность:</span>${relBadge('A')}<span class="mk-caption">надёжно</span>${relBadge('B')}<span class="mk-caption">вероятно</span>${relBadge('C')}<span class="mk-caption">предположение</span></div>
      <div class="proto-hscroll" role="radiogroup" aria-label="Фильтр по классу">${chips}</div>
      <p class="mk-caption" style="margin:0">Утверждений: ${c.claims.length}; событий с утверждением: ${evs.length}; источников: ${srcSet.size}.</p>
      <h3 class="heading" style="margin:4px 0 0">Утверждения о персонаже</h3>
      ${claims.length ? claims.map(claimCard).join('') : '<p class="body">Нет утверждений этого класса.</p>'}
      ${evShown.length ? `<h3 class="heading" style="margin:8px 0 0">События с датой</h3>${evShown.map((e) => `<div class="proto-cevent"><span class="mk-caption">${esc(fmtDate(parseDate(e.date)))}</span><span class="body">${esc(e.text_ru)}</span></div>${claimCard(e.claim)}`).join('')}` : ''}
      <div class="proto-actions">
        <button class="mk-btn mk-btn--secondary" data-back="#/char/${esc(id)}">${icon('target-character', 'mk-i--20')}Карточка</button>
        <button class="mk-btn mk-btn--secondary" data-go-dynasty="${esc(c.dynasty || '')}" ${c.dynasty ? '' : 'disabled'}>${icon('emblem-people', 'mk-i--20')}Род</button>
      </div>
    </div></div>`;
    bindCommon(root);
    $$('[data-go-dynasty]', root).forEach((b) => b.addEventListener('click', () => go('#/dynasty/' + encodeURIComponent(b.dataset.goDynasty))));
    $$('[data-cf]', root).forEach((b) => b.addEventListener('click', () => { S.codexFilter = b.dataset.cf; renderCodex(id); }));
    $('.proto-scroll', root).scrollTop = 0;
  }

  // ───────────────────────────────────────────── тост
  let toastTimer = 0;
  /** Тост: до двух последних сообщений одновременно (при быстром ходе событий несколько в день). */
  function toast(text) {
    const t = $('#toast');
    const now = Date.now();
    S.toasts = S.toasts.filter((x) => now - x.t < 3500).concat([{ t: now, text }]).slice(-2);
    t.textContent = S.toasts.map((x) => x.text).join('\n'); t.hidden = false;
    clearTimeout(toastTimer); toastTimer = setTimeout(() => { t.hidden = true; S.toasts = []; }, 3500);
  }

  // ───────────────────────────────────────────── запуск
  window.addEventListener('hashchange', route);
  load().then(() => {
    window.MK_PROTO = { state: S, startGame, fastForward, openEvent, openCounty, setSpeed, jumpYear, loadPack };
    route();
    requestAnimationFrame(tick);
    document.documentElement.dataset.ready = '1';
  }).catch((err) => {
    $('#screen-loading').innerHTML = `<div class="proto-pad"><div class="mk-banner mk-banner--danger">${icon('warning')}<div><b>Не удалось загрузить данные</b>${esc(err.message)}. Откройте прототип через локальный сервер: <code>python3 -m http.server -d docs</code> и адрес /prototype/ (см. README).</div></div></div>`;
    console.error(err);
  });
})();
