// «Кто есть кто» поверх карты (жалоба владельца): строка войн под HUD — «⚔ Идёт война: …» (наша, алая) и «Чужая война: …»
// (бурая, тише), их разъяснения, и легенда цветов карты «Кто есть кто». Данные — st.rel (relations.js). Только отображение.
import { S, $, esc, openSheet } from '../app.js';
import { miniBanner } from './army.js';
import { REL_RU, sinceRu } from './relations.js';

const SWORDS = (c, px = 16) => `<svg class="wsw" width="${px}" height="${px}" viewBox="0 0 16 16" aria-hidden="true"><g stroke="${c}" stroke-linecap="round"><path d="M2.5 2.5 L12.5 12.5" stroke-width="2"/><path d="M13.5 2.5 L3.5 12.5" stroke-width="2"/><path d="M9.5 14 L14 9.5" stroke-width="1.6"/><path d="M6.5 14 L2 9.5" stroke-width="1.6"/></g></svg>`;

// Пилюли строки войн (пусто — нет войн). Для ленты: renderStrip кладёт их над своей строкой.
export function warPills(st) {
  const R = st && st.rel; if (!R) return '';
  const mine = R.myWars, others = R.otherWars;
  let h = '';
  if (mine.length === 1) h += `<button class="wpill wpill--mine" data-act="wars-mine" aria-label="Идёт война: ${esc(mine[0].title)}">${SWORDS('#FBF5E6')}<span>Идёт война: <b>${esc(mine[0].title)}</b></span></button>`;
  else if (mine.length > 1) h += `<button class="wpill wpill--mine" data-act="wars-mine" aria-label="Наши войны: ${mine.length}">${SWORDS('#FBF5E6')}<span>Войны: <b>${mine.length}</b></span></button>`;
  // рядом с нашей войной чужая — коротко (место на телефоне — нашей); подробности — по касанию
  if (others.length === 1) h += `<button class="wpill wpill--others" data-act="wars-others" aria-label="Чужая война: ${esc(others[0].title)}. Мы не воюем">${SWORDS('#6E5A44', 14)}<span>Чужая война${mine.length ? '' : ': <b>' + esc(others[0].title) + '</b>'}</span></button>`;
  else if (others.length > 1) h += `<button class="wpill wpill--others" data-act="wars-others" aria-label="Чужие войны: ${others.length}. Мы не воюем">${SWORDS('#6E5A44', 14)}<span>Чужие войны: <b>${others.length}</b></span></button>`;
  return h;
}

// ── Всплывающий лист поверх карты (под лентой): одно за раз ──────────────────────
function pop(id, html) {
  closePop();
  const box = document.createElement('section');
  box.id = 'mkpop'; box.className = 'mkpop mk-vellum'; box.dataset.kind = id; box.setAttribute('role', 'dialog'); box.setAttribute('aria-label', id === 'legend' ? 'Кто есть кто' : 'Войны');
  box.innerHTML = `<button class="mk-btn mk-btn--icon mkpop__x" data-act="pop-close" aria-label="Закрыть"><i class="mk-i mk-i--close mk-i--16"></i></button>` + html;
  $('#game').append(box);
  setTimeout(() => document.addEventListener('pointerdown', outside, true), 0);
  return box;
}
function outside(e) {
  if (e.target.closest('#mkpop') || e.target.closest('[data-act=legend]') || e.target.closest('.wpill')) { return; }
  closePop();
}
export function closePop() { const b = $('#mkpop'); if (b) b.remove(); document.removeEventListener('pointerdown', outside, true); }

const sideList = (R, keys) => keys.map((k) => esc(R.realmName(k))).join(', ') || '—';
function warRow(R, w, act) {
  const since = sinceRu(w.started);
  const us = w.mine
    ? (w.foes && w.foes.length ? `<small>Против нас: ${esc(w.foes.join(', '))}${w.friends && w.friends.length ? ' · с нами: ' + esc(w.friends.join(', ')) : ''}</small>` : '')
    : '<small class="wrow__not">Мы в этой войне не участвуем</small>';
  return `<li class="wrow wrow--${w.mine ? 'mine' : 'others'}">
    <div class="wrow__t">${SWORDS(w.mine ? '#A3201B' : '#6E5A44', 18)}<div><b>${esc(w.title)}</b>
      <small>Нападают: ${sideList(R, w.attackers)} · обороняются: ${sideList(R, w.defenders)}</small>
      ${us}${since || w.cb ? `<small>${esc([since, w.cb].filter(Boolean).join(' · '))}</small>` : ''}</div></div>
    <div class="wrow__acts">${w.front && w.front.length ? `<button class="mk-btn mk-btn--secondary" data-act="wars-show" data-war="${esc(w.id)}">На карте</button>` : ''}${act || ''}</div>
  </li>`;
}

export const WHOIS_ACT = {
  'pop-close'() { closePop(); },
  async 'wars-mine'() {
    const R = S.st && S.st.rel; if (!R || !R.myWars.length) return;
    if (R.myWars.length === 1) { closePop(); await openSheet('war', R.myWars[0].id); return; }
    pop('wars', `<h3 class="mkpop__h">Наши войны: ${R.myWars.length}</h3><ul class="wrows">${R.myWars.map((w) => warRow(R, w, `<button class="mk-btn mk-btn--primary" data-act="wars-open" data-war="${esc(w.id)}">Открыть</button>`)).join('')}</ul>`);
  },
  'wars-others'() {
    const R = S.st && S.st.rel; if (!R || !R.otherWars.length) return;
    pop('others', `<h3 class="mkpop__h">${R.otherWars.length === 1 ? 'Чужая война' : 'Чужие войны: ' + R.otherWars.length}</h3>
      <p class="mkpop__note">Воюют другие — не мы. На карте их битвы и земли войны бурые, наши — алые.</p>
      <ul class="wrows">${R.otherWars.map((w) => warRow(R, w, '')).join('')}</ul>`);
  },
  async 'wars-open'(d) { closePop(); await openSheet('war', d.war); },
  'wars-show'(d) {
    const R = S.st && S.st.rel; const w = R && R.wars.find((x) => String(x.id) === String(d.war));
    if (!w || !S.map) return;
    const pts = w.front.map((id) => S.map.anchor(id)).filter(Boolean);
    closePop();
    if (pts.length === 1) S.map.focus(pts[0], { ppk: 2.4 }); else S.map.fitPoints(pts);
  },
  legend() {
    if ($('#mkpop') && $('#mkpop').dataset.kind === 'legend') { closePop(); return; }
    const row = (rel, text) => `<li class="lg__row">${miniBanner(rel, 26)}<span class="lg__sw lg__sw--${rel}"></span><span><b>${esc(REL_RU[rel])}</b> <small>${esc(text)}</small></span></li>`;
    const fogOn = !!(S.st && S.st.rel && S.st.rel.fog);
    pop('legend', `<h3 class="mkpop__h">Кто есть кто</h3>
      <ul class="lg">
        ${row('mine', '— ваши войска и земли: синий круглый щит, золотая кайма; земля в синей кромке')}
        ${row('ally', '— в союзе с вами: зелёный стяг, кольцо вокруг лица; земля в зелёной кромке')}
        ${row('enemy', '— воюют с вами: алый стяг с вырезом, клинки на табличке; земля в алой кромке и дымке')}
        ${row('threat', '— Великое войско и набеги, пока не воюют с вами: рыжий стяг, «!»; рыжий пунктир')}
        ${row('neutral', '— соседи без войны и союза с вами: серый флажок, без кромки')}
      </ul>
      <ul class="lg lg--war">
        <li class="lg__row"><span class="lg__hatch lg__hatch--mine"></span>${SWORDS('#A3201B', 18)}<span><b>Наша война</b> <small>— алая штриховка земли, алая печать битвы, алые клинки на стяге</small></span></li>
        <li class="lg__row"><span class="lg__hatch lg__hatch--others"></span>${SWORDS('#6E5A44', 18)}<span><b>Чужая война</b> <small>— воюют не с нами: бурая штриховка, серая печать битвы с подписью «не наша», бурые клинки на стяге</small></span></li>
      </ul>
      <ul class="lg lg--fog">
        <li class="lg__row"><span class="lg__fog lg__fog--heard"></span><span><b>Слыхали</b> <small>— земля бледнее: знаем по вестям, чужие войска — лишь на глаз «≈»</small></span></li>
        <li class="lg__row"><span class="lg__fog lg__fog--unknown"></span><span><b>Неведомо</b> <small>— карандашная штриховка: туда не ходили, вестей нет</small></span></li>
      </ul>
      ${fogOn ? '' : '<p class="mkpop__note">Туман войны в этой сборке летописи не приходит — карта открыта целиком.</p>'}`);
  },
};
