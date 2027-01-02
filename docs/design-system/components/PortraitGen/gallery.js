/*
 * Галерея PortraitGen: реальный состав bi-867 (кампания «Уэссекс, 867»), родство, эмоции, старение,
 * наборы костюма, размеры. ES-модуль; его же импортирует preview.html и рендер превью-PNG.
 *   import { buildGallery } from './gallery.js'; buildGallery(document.querySelector('#root'), { only: 'cast' });
 */
import * as MK from './portrait.js';
import { CAST } from './cast-bi867.js';

// Условные знаки родов для медальона рамки [ИГРА]: не гербы (геральдика — XII в., DS-06), а цвет стяга рода.
// Цвета — эмали her-* из tokens.css; ни один знак не выдаётся за исторический.
export var HOUSE_SIGNS = {
  'house.wessex': { color: '#b42e28', charge: 'cross' }, 'dyn.wessex': { color: '#b42e28', charge: 'cross' },
  'dyn.mercia_burgred': { color: '#2b5a97', charge: 'saltire' }, 'dyn.east_anglia_edmund': { color: '#2b5a97', charge: 'cross' },
  'dyn.northumbria_osberht': { color: '#6b356d', charge: 'cross' }, 'dyn.northumbria_aelle': { color: '#6b356d', charge: 'bend' }, 'dyn.uimair': { color: '#1e1a16', charge: 'pale' },
  'dyn.merfyn': { color: '#2f7543', charge: 'chevron' }, 'dyn.cenel_eogain': { color: '#2f7543', charge: 'fess' },
  'dyn.alpin': { color: '#6b356d', charge: 'saltire' }, 'dyn.seisyllwg': { color: '#2f7543', charge: 'pale' }
};
var RANK_RU = {
  king: 'король', queen: 'королева', prince: 'этелинг', princess: 'дочь короля', ealdorman: 'элдормен', chieftain: 'вождь',
  noble: 'знатный', noblewoman: 'знатная', thegn: 'тэн', commoner: 'простолюдин', archbishop: 'архиепископ', bishop: 'епископ',
  abbot: 'аббат', abbess: 'аббатиса', priest: 'священник', monk: 'монах', nun: 'монахиня'
};
var byId = {};
CAST.forEach(function (c) { byId[c.id] = c; });
export var DNA = MK.resolveCast(CAST);

function plural(n) { var a = n % 10, b = n % 100; return a === 1 && b !== 11 ? 'год' : a >= 2 && a <= 4 && (b < 10 || b >= 20) ? 'года' : 'лет'; }

// Персонаж пакета на дату: возраст, брак (для женщин — покрывало после свадьбы), ранг на эту дату.
export function optsFor(c, year, extra) {
  var age = c.born != null ? year - c.born : 30;
  var o = { id: c.id, culture: c.culture, sex: c.sex, age: age, rank: c.rank, title: c.ru, house: HOUSE_SIGNS[c.house] };
  if (c.sex === 'f') o.married = c.marriedFrom != null && year >= c.marriedFrom;
  if (c.died != null && year > c.died) o.dead = true;
  for (var k in extra) o[k] = extra[k];
  return o;
}

export function card(c, year, size, extra, note) {
  var o = optsFor(c, year, extra || {});
  o.px = size === 'xs' ? 64 : size === 's' ? 96 : size === 'l' ? 256 : size === 'xl' ? 512 : 128;
  var svg = MK.render(DNA[c.id], o);
  var fig = document.createElement('figure');
  fig.className = 'mk-pgen mk-pgen--' + (size || 'm');
  fig.innerHTML = '<div class="mk-pgen__img">' + svg + '</div>' +
    '<figcaption><div class="mk-pgen__name">' + c.ru + '</div><div class="mk-pgen__role">' + (note || ((RANK_RU[o.rank] || o.rank) + ' · ' + o.age + '\u00a0' + plural(o.age) + (c.bornAssumed ? '*' : ''))) + '</div></figcaption>';
  fig.title = c.en + ' — ' + (c.rankWhy || '') + ' · ' + Math.round(svg.length / 102.4) / 10 + ' КБ';
  return fig;
}

function section(root, id, title, text) {
  var s = document.createElement('section');
  s.className = 'pg-sec'; s.id = id;
  s.innerHTML = '<h2>' + title + '</h2>' + (text ? '<p>' + text + '</p>' : '') + '<div class="pg-row"></div>';
  root.appendChild(s);
  return s.querySelector('.pg-row');
}

// Состав для «Уэссекс, 1 января 867»: двор Уэссекса, соседи, Великое войско, валлийцы и ирландцы.
// Только alive867 на 1 января: Хеахмунд (запись arrival) стал епископом Шерборна после смерти Эалхстана в 867 г. — в стартовый состав не входит.
export var WESSEX_867 = ['ch.aethelred_i', 'ch.alfred', 'ch.wulfthryth', 'ch.ealhswith', 'ch.aethelred_mucel', 'ch.eadburh_m', 'ch.ceolnoth', 'ch.ealhstan', 'ch.ealhferth', 'ch.aethelwulf_brk',
  'ch.burgred', 'ch.aethelswith', 'ch.edmund_ea', 'ch.osberht', 'ch.aelle', 'ch.wulfhere_york', 'ch.imar', 'ch.halfdan', 'ch.ubba', 'ch.amlaib', 'ch.rhodri_mawr', 'ch.angharad', 'ch.aed_findliath', 'ch.mael_muire', 'ch.causantin_i'];

export function buildGallery(root, opt) {
  opt = opt || {};
  var only = opt.only;
  function want(k) { return !only || only === k; }
  var row, S = opt.size || 'm';
  if (want('cast')) {
    row = section(root, 'cast', 'Уэссекс, 1 января 867', 'Реальные люди пакета bi-867. Облик процедурный (ДНК из id и родителей) — сходства с историческим лицом не утверждается. * — год рождения — допущение пакета (`is_assumption`).');
    WESSEX_867.forEach(function (id) { if (byId[id]) row.appendChild(card(byId[id], 867, S)); });
  }
  if (want('family')) {
    row = section(root, 'family', 'Родство: дети Этельвульфа и Осбурги (867)', 'Этельвульф (ум. 858) и Осбурга (ум. ≈ 856) — мёртвые записи для генеалогии; их дети наследуют гены 50/50 с мутацией 5 %.');
    // годы рождения родителей неизвестны — возраст на портрете условный [ИГРА]
    row.appendChild(card(byId['ch.aethelwulf'], 855, S, { age: 55 }, 'отец · король, ум. 858'));
    row.appendChild(card(byId['ch.osburh'], 855, S, { age: 38, married: true, dead: false }, 'мать · ум. до 856'));
    ['ch.aethelswith', 'ch.aethelred_i', 'ch.alfred'].forEach(function (id) { row.appendChild(card(byId[id], 867, S)); });
    row = section(root, 'family2', 'Родство: Альфред, Эалсвит и их дети (886)', 'Брак 868 г. (Ассер, гл. 29). Дети — исторические рождения пакета; годы рождения приблизительны.');
    row.appendChild(card(byId['ch.alfred'], 886, S, { rank: 'king' }, 'король · 37 лет'));
    row.appendChild(card(byId['ch.ealhswith'], 886, S, {}, 'жена короля · 34 года*')); // «королевой» её не звали (Ассер, гл. 13)
    ['ch.aethelflaed', 'ch.edward_elder', 'ch.aethelgifu', 'ch.aelfthryth', 'ch.aethelweard_a'].forEach(function (id) { if (byId[id]) row.appendChild(card(byId[id], 886, S)); });
  }
  if (want('emotions')) {
    row = section(root, 'emotions', 'Эмоции событий (Альфред, 878)', 'Брови, веки, рот и румянец; слёзы — только у скорби.');
    MK.EMOTIONS.forEach(function (e) { row.appendChild(card(byId['ch.alfred'], 878, S, { emotion: e, rank: 'king' }, MK.EMO_RU[e])); });
  }
  if (want('ageing')) {
    row = section(root, 'ageing', 'Старение: Альфред 867–899 и посмертно', 'Седина, залысины и морщины — по возрасту и гену; после смерти — сепия.');
    [[867, ''], [871, 'король с 871'], [878, 'Этандун'], [886, 'Лондон'], [899, 'последний год'], [900, 'посмертно']].forEach(function (y) {
      var c = byId['ch.alfred'], ex = y[0] >= 871 ? { rank: 'king' } : {};
      row.appendChild(card(c, y[0], S, ex, y[0] + (y[1] ? ' · ' + y[1] : '')));
    });
  }
  if (want('costume')) {
    row = section(root, 'costume', 'Наборы костюма 867 [ИГРА — образцы, не исторические лица]', 'Англосаксы, даны, ирландцы, валлийцы, франки; духовенство с римской тонзурой, без митр; женщины в покрывалах, девушки с открытыми волосами; дети.');
    [['anglo_saxon', S, 34, 'thegn', 'англосакс, тэн'], ['anglo_saxon', 'f', 30, 'noblewoman', 'англосаксонка, замужем'], ['norse_danish', S, 30, 'chieftain', 'дан, вождь', { emotion: 'cunning' }], ['norse_danish', 'f', 26, 'noblewoman', 'данка, фибулы-«черепахи»'],
      ['irish', S, 40, 'king', 'ирландский король'], ['irish', S, 45, 'monk', 'ирландский монах'], ['welsh', S, 36, 'noble', 'валлиец'], ['welsh', 'f', 16, 'princess', 'валлийка, не замужем'],
      ['frankish', S, 44, 'king', 'франкский король'], ['frankish', 'f', 38, 'queen', 'франкская королева'], ['anglo_saxon', S, 50, 'priest', 'англосаксонский священник'], ['anglo_saxon', 'f', 55, 'abbess', 'аббатиса'],
      ['anglo_saxon', S, 7, 'prince', 'мальчик'], ['anglo_saxon', 'f', 1, 'princess', 'младенец'], ['anglo_saxon', S, 28, 'ealdorman', 'в шлеме, со шрамом', { helmet: true, scar: true, emotion: 'anger' }], ['norse_gaelic', S, 40, 'chieftain', 'норвежско-гэльский вождь']
    ].forEach(function (s, k) {
      var c = { id: 'sample.' + s[0] + '.' + k, ru: s[4], en: 'sample', sex: s[1], born: 867 - s[2], culture: s[0], rank: s[3], marriedFrom: s[1] === 'f' && s[2] >= 18 ? 0 : null };
      DNA[c.id] = MK.dnaFromId(c.id, { culture: c.culture });
      row.appendChild(card(c, 867, S, s[5] || {}, RANK_RU[s[3]] + ' · ' + s[2] + '\u00a0' + plural(s[2])));
    });
  }
  if (want('sizes')) {
    row = section(root, 'sizes', 'Размеры и ракурс (06 §14.7)', 'XS 64 — карта и лента (крупнее перо, без штриховки); S 96; M 128; L 256 — карточка и событие; зеркально — «второй участник» события.');
    var a = byId['ch.aethelred_i'];
    [['xs', {}], ['s', {}], ['m', {}], ['l', {}], ['l', { facing: 'left', emotion: 'anger' }]].forEach(function (z) { row.appendChild(card(a, 867, z[0], z[1], z[0].toUpperCase() + (z[1].facing ? ' · зеркально' : ''))); });
  }
}
