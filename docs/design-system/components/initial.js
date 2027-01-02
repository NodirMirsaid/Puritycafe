/* Буквицы «Живой летописи» — маленький помощник без зависимостей.
 *
 *   <p class="mk-illum" data-style="insular">Великая армия…</p>
 *   <p class="mk-illum" data-lines="4" data-culture="norman">…</p>   (2 — малая буквица записи Летописи)
 *   <p class="mk-illum mk-illum--incipit" data-style="romanesque">…</p>
 *   <script src="components/initial.js"></script>   — разметит все .mk-illum на странице
 *
 * Делает: буквицу на 3/4/5 строк (float по габариту README; у безрамочных стилей —
 * shape-outside по профилю буквы), капитель остатка первого слова (rubric),
 * разметку для диктора (слово целиком в .mk-vh, рисунок aria-hidden), запасную рубрику,
 * «перо выводит» и блик золота при первом показе (кроме «Уменьшить движение»).
 *
 * API: MKInitials.render(root?) · MKInitials.resolve(style, variant) · MKInitials.base · MKInitials.mode ('file' | 'sprite') · MKInitials.sprite(style, variant) ·
 *      MKInitials.styleFor(culture, year) · MKInitials.finish(el)
 */
(function () {
  'use strict';
  // Нарисованные варианты: стиль → { вариант эпохи → вариант на диске }. Вариант эпохи берётся по году
  // (до 950 — '867', с 950 — '1066'; README, «Выбор стиля»). Пока варианта нет — замена:
  //  · wessex/867 (Тревиддл) → insular/867: южноанглийские книги IX в. (мерсийская «тиберийская» группа)
  //    украшены островными буквицами со звериными головами — это исторически верная замена,
  //    а Винчестер (аканф, X–XI вв.) в 867-м — анахронизм в сто лет;
  //  · norse/867 (Борре) → norse/1066 (Урнес) — открытый долг, см. docs/dev/ui-manuscript-review.md;
  //  · romanesque/867 (каролингский) → romanesque/1066.
  var STYLES = { insular: '867', wessex: '1066', norse: '1066', romanesque: '1066' };
  var DRAWN = { 'insular/867': 1, 'wessex/1066': 1, 'norse/1066': 1, 'romanesque/1066': 1 };
  var STAND_IN = { 'wessex/867': ['insular', '867'], 'norse/867': ['norse', '1066'], 'romanesque/867': ['romanesque', '1066'],
    'insular/1066': ['insular', '867'] };
  function resolve(style, variant) {
    var k = style + '/' + variant;
    if (DRAWN[k]) return [style, variant];
    return STAND_IN[k] || null;
  }
  // Широкие буквы (рама 125 × 100). Строку пишет _build/initials.py — не править руками.
  var WIDE = 'ЖМШЩЫЮMQW';
  var LETTERS = 'АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯABCDEFGHIJKLMNOPQRSTUVWXYZ';
  // Культура → стиль (README, «Выбор стиля»). Пока нет византийского — рубрика.
  var CULTURE = {
    irish: 'insular', pictish: 'insular', alba: 'insular', welsh: 'insular', northumbrian: 'insular',
    wessex: 'wessex', mercian: 'wessex', anglian: 'wessex', kentish: 'wessex', english: 'wessex',
    danish: 'norse', norwegian: 'norse', swedish: 'norse', 'norse-gael': 'norse', norse: 'norse',
    frankish: 'romanesque', breton: 'romanesque', norman: 'romanesque', italian: 'romanesque', lombard: 'romanesque'
  };
  var cur = document.currentScript;
  var api = window.MKInitials = window.MKInitials || {};
  api.base = api.base || (cur ? new URL('../assets/Initials/', cur.src).href : 'assets/Initials/');
  api.mode = api.mode || 'file';
  var cache = {};

  api.styleFor = function (culture, year) {
    var s = CULTURE[culture];
    if (culture === 'northumbrian' && year >= 950) s = 'wessex';
    return s || (year >= 950 ? 'romanesque' : 'insular');
  };

  function code(ch) { return ch.codePointAt(0).toString(16).toUpperCase().padStart(4, '0'); }
  function reduced() { return window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches; }

  function load(url) {
    if (!cache[url]) {
      cache[url] = fetch(url).then(function (r) {
        if (!r.ok) throw new Error(r.status + ' ' + url);
        return r.text();
      });
    }
    return cache[url];
  }

  function spriteReady(style, variant) {
    var key = style + '/' + variant;
    if (document.querySelector('[data-mk-initials="' + key + '"]')) return Promise.resolve();
    return load(api.base + key + '/sprite.svg').then(function (t) {
      if (document.querySelector('[data-mk-initials="' + key + '"]')) return;
      var d = document.createElement('div');
      d.innerHTML = t;
      document.body.insertBefore(d.firstElementChild, document.body.firstChild);
    });
  }

  api.sprite = spriteReady;
  /** Какой нарисованный стиль и вариант покажет буквица: ['insular', '867'] или null (рубрика). */
  api.resolve = resolve;

  function art(style, variant, ch) {
    var uid = 'u' + code(ch).toLowerCase();
    if (api.mode === 'sprite') {
      return spriteReady(style, variant).then(function () {
        var sym = document.getElementById('mki-' + style + '-' + uid);
        if (!sym) throw new Error('no symbol ' + uid);
        var vb = sym.getAttribute('viewBox');
        var svg = '<svg viewBox="' + vb + '" preserveAspectRatio="xMinYMin meet" focusable="false"><use href="#mki-' + style + '-' + uid + '"/></svg>';
        return { svg: svg, w: +vb.split(' ')[2] / 100, shape: sym.getAttribute('data-shape') };
      });
    }
    return load(api.base + style + '/' + variant + '/U+' + code(ch) + '.svg').then(function (t) {
      var doc = new DOMParser().parseFromString(t, 'image/svg+xml');
      var s = doc.documentElement;
      var st = s.querySelector('style'); if (st) st.remove();
      s.removeAttribute('width'); s.removeAttribute('height');
      s.setAttribute('preserveAspectRatio', 'xMinYMin meet'); s.setAttribute('focusable', 'false');
      return { svg: new XMLSerializer().serializeToString(s), w: +s.getAttribute('viewBox').split(' ')[2] / 100, shape: s.getAttribute('data-shape') };
    });
  }

  function firstText(el) {
    var w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT, null), t;
    while ((t = w.nextNode())) if (/\S/.test(t.nodeValue)) return t;
    return null;
  }

  api.finish = function (el) {
    el.querySelectorAll('.mk-initial').forEach(function (i) { i.classList.remove('is-inking', 'is-gilding'); });
  };

  function one(p) {
    if (p.dataset.mkIllum) return;
    p.dataset.mkIllum = '1';
    var incipit = p.classList.contains('mk-illum--incipit');
    var year = +(p.dataset.year || 0);
    var style = p.dataset.style || (p.dataset.culture ? api.styleFor(p.dataset.culture, year) : 'insular');
    p.dataset.style = style;
    var variant = p.dataset.variant || (year ? (year < 950 ? '867' : '1066') : STYLES[style]);
    var drawn = STYLES[style] ? resolve(style, variant) : null;
    if (drawn) { style = drawn[0]; variant = drawn[1]; p.dataset.drawn = style + '/' + variant; }
    var lines = incipit ? 6 : Math.min(5, Math.max(2, +(p.dataset.lines || 3)));
    var t = firstText(p); if (!t) return;
    var m = /^(\s*)([«„"]?)(\S)([^\s,.;:!?»"]*)/.exec(t.nodeValue);
    if (!m || !/\p{L}/u.test(m[3])) { p.classList.add('mk-illum--plain'); return; }   // цифра, тире — без буквицы
    var rest = t.nodeValue.slice(m[0].length);
    var letter = m[3].toLocaleUpperCase('ru'), tail = m[4], word = m[3] + m[4];
    // короткое слово («В», «На») — капителью идёт и следующее
    var extra = '';
    if (word.length < 3) {
      var m2 = /^(\s+[^\s,.;:!?»"]+)/.exec(rest);
      if (m2) { extra = m2[1]; rest = rest.slice(m2[1].length); }
    }
    var frag = document.createDocumentFragment();
    var ini = document.createElement('span');
    ini.className = 'mk-initial mk-initial--' + lines;
    ini.setAttribute('aria-hidden', 'true');
    ini.dataset.letter = letter;
    if (WIDE.indexOf(letter) >= 0) ini.style.setProperty('--w', '1.25');
    ini.innerHTML = '<span class="mk-initial__alt">' + letter + '</span>';
    frag.appendChild(ini);
    if (m[2]) { var q = document.createElement('span'); q.className = 'mk-illum__quote'; q.setAttribute('aria-hidden', 'true'); q.textContent = m[2]; p.style.position = 'relative'; frag.appendChild(q); }
    var vh = document.createElement('span'); vh.className = 'mk-vh'; vh.textContent = m[2] + word + extra; frag.appendChild(vh);
    var lead = document.createElement('span'); lead.className = 'mk-illum__lead'; lead.setAttribute('aria-hidden', 'true');
    lead.textContent = tail + extra; frag.appendChild(lead);
    t.nodeValue = rest;
    t.parentNode.insertBefore(frag, t);
    if (LETTERS.indexOf(letter) < 0 || !drawn) { ini.classList.add('is-rubric'); return; }
    art(style, variant, letter).then(function (a) {
      ini.insertAdjacentHTML('afterbegin', a.svg);
      ini.style.setProperty('--w', a.w);
      if (a.shape && !(style === 'norse' && lines >= 4)) { ini.style.shapeOutside = 'polygon(' + a.shape + ') border-box'; ini.style.shapeMargin = '2px'; }
      if (p.dataset.animate !== 'off' && !reduced()) {
        ini.classList.add('is-inking');
        if (style === 'wessex' || style === 'romanesque') {
          setTimeout(function () { ini.classList.add('is-gilding'); }, 900);
        }
        p.addEventListener('click', function () { api.finish(p); }, { once: true });
      }
    }).catch(function () { ini.classList.add('is-rubric'); });
  }

  api.render = function (root) {
    (root || document).querySelectorAll('.mk-illum').forEach(one);
  };
  if (!api.manual) {
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', function () { api.render(); });
    else api.render();
  }
})();
