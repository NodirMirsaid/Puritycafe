// Кости «Ратного стола» (19 §5) на стороне WEB — только для песочниц: стенд ?warfix=1 и «Сказание: Эшдаун, 871» (§9).
// В настоящей партии этих правил больше нет: бой мира идёт боем Строя (22 §4) у ведущего, стол — js/war/line/. Здесь — прежние:
// к20 (со знаком — 2к20, больший или меньший) + Надбавка; урон вес × (1 + ⌊разница/5⌋); веса кругов 1/2/1; ничья −1 обоим;
// «Слава» (20 у победителя круга) +2; «Смятение» (1) −1 себе; Дух ≤ 0 — строй сломлен. Кости честные: crypto.getRandomValues.

export const WEIGHTS = [1, 2, 1];

export function rng() {
  const c = globalThis.crypto;
  return () => {
    if (c && c.getRandomValues) { const a = new Uint32Array(1); c.getRandomValues(a); return a[0] / 4294967296; }
    return Math.random();
  };
}
export const d20 = (r) => 1 + Math.floor(r() * 20);
// Бросок со знаком: +1 — 2к20, взять больший (Благой знак); −1 — меньший (Дурной знак); 0 — одна кость.
export function roll(sign, r) {
  if (!sign) { const a = d20(r); return { dice: [a], kept: a }; }
  const a = d20(r), b = d20(r);
  return { dice: [a, b], kept: sign > 0 ? Math.max(a, b) : Math.min(a, b) };
}
// Распределение оставленной кости, P[k], k = 1…20.
export function dieDist(sign) {
  const p = new Array(21).fill(0);
  for (let k = 1; k <= 20; k++) p[k] = !sign ? 1 / 20 : sign > 0 ? (2 * k - 1) / 400 : (41 - 2 * k) / 400;
  return p;
}

/**
 * Исход круга по оставленным костям. o: { modA, modD, weight, holdA, holdD, bonusA, bonusD } (hold — «Держать строй»:
 * урон себе −1 при проигрыше круга, не меньше 1; bonus — добавочный урон карты победителя).
 */
export function roundResult(da, dd, o) {
  const ta = da + o.modA, td = dd + o.modD, diff = ta - td;
  let dmgA = 0, dmgD = 0, winner = null;
  if (diff > 0) {
    winner = 'att'; dmgD = o.weight * (1 + Math.floor(diff / 5)) + (da === 20 ? 2 : 0) + (o.bonusA || 0);
    if (o.holdD) dmgD = Math.max(1, dmgD - 1);
  } else if (diff < 0) {
    winner = 'def'; dmgA = o.weight * (1 + Math.floor(-diff / 5)) + (dd === 20 ? 2 : 0) + (o.bonusD || 0);
    if (o.holdA) dmgA = Math.max(1, dmgA - 1);
  } else { dmgA = 1; dmgD = 1; }
  if (da === 1) dmgA += 1;
  if (dd === 1) dmgD += 1;
  return { ta, td, diff, winner, dmgA, dmgD, natA: da === 20 ? 'glory' : da === 1 ? 'rout' : null, natD: dd === 20 ? 'glory' : dd === 1 ? 'rout' : null };
}

/**
 * Точная вероятность победы нападающего (§5.10) с данного круга: перебор пар костей и состояний Духа.
 * p: { mods: [[modA, modD] × 3], signs: [[sa, sd] × 3], mA, mD, from (номер круга, 0…2), holdField ('att'|'def'|null), skirmish }
 */
export function odds(p) {
  const from = p.from || 0;
  const last = p.skirmish ? from : 2;
  let states = new Map([[p.mA + ',' + p.mD, 1]]);
  let win = 0;
  for (let r = from; r <= last; r++) {
    const [modA, modD] = (p.mods && p.mods[r]) || [0, 0];
    const [sa, sd] = (p.signs && p.signs[r]) || [0, 0];
    const PA = dieDist(sa), PD = dieDist(sd);
    const weight = p.skirmish ? 2 : WEIGHTS[r];
    const next = new Map();
    // распределение урона за круг не зависит от Духа: считаем один раз
    const dmg = new Map();
    for (let a = 1; a <= 20; a++) for (let d = 1; d <= 20; d++) {
      const x = roundResult(a, d, { modA, modD, weight });
      const k = x.dmgA + ',' + x.dmgD;
      dmg.set(k, (dmg.get(k) || 0) + PA[a] * PD[d]);
    }
    for (const [s, ps] of states) {
      const [ma, md] = s.split(',').map(Number);
      for (const [k, pk] of dmg) {
        const [xa, xd] = k.split(',').map(Number);
        const na = ma - xa, nd = md - xd, pr = ps * pk;
        if (na <= 0 || nd <= 0) { // строй сломлен: меньший Дух проигрывает, равенство — оборона
          if (nd <= 0 && (na > 0 || na > nd)) win += pr;
          continue;
        }
        const key = na + ',' + nd;
        next.set(key, (next.get(key) || 0) + pr);
      }
    }
    states = next;
  }
  for (const [s, ps] of states) {
    const [ma, md] = s.split(',').map(Number);
    if (ma > md || (ma === md && p.holdField === 'att')) win += ps;
  }
  return win;
}

// ── Карты действий (§7): каталог для песочниц. В партии руку и тексты даёт симуляция. ─────────────────
// roll — к броску; sign — знак себе; foeSign — знак врагу; bonus — урон при выигранном круге; hold — урон себе −1;
// selfLoss — ещё урон себе при проигранном круге; now — Дух сразу; holdField — равенство в конце своё.
export const CARDS = {
  hold_line: { nameRu: 'Держать строй', stance: 'wall', rounds: [0, 1, 2], roll: 1, hold: true, textRu: '+1; при проигрыше круга урон −1', src: '[ИГРА]', rel: '' },
  shield_wall: { nameRu: 'Стена щитов', stance: 'wall', rounds: [0, 1], roll: 3, textRu: '+3 к броску', condRu: 'пеших в строю ≥ 60 %', src: 'Ассер гл. 39, 56', rel: 'A' },
  slope: { nameRu: 'Склон за нами', stance: 'wall', rounds: [0, 1], sign: 1, textRu: 'Благой знак', condRu: 'оборона на холме', src: 'Ассер гл. 38–39', rel: 'A' },
  arrow_rain: { nameRu: 'Ливень стрел', stance: 'flank', rounds: [0], roll: 2, bonus: 1, textRu: '+2; выиграв круг, ещё −1 Дух врагу', condRu: 'есть лучники', src: '[ИГРА]', rel: '' },
  feigned_flight: { nameRu: 'Ложное бегство', stance: 'flank', rounds: [1], roll: 4, selfLoss: 2, textRu: '+4; проиграв круг, себе ещё −2 Духа', condRu: 'Воинское ≥ 12', src: '[ИГРА]', rel: '' },
  run_down: { nameRu: 'Гнать до стана', stance: 'push', rounds: [2], roll: 1, pursuit: 4, textRu: '+1; победив, Погоня +4', condRu: 'конный ход или дружина', src: 'ASC 878', rel: 'A' },
  rally: { nameRu: 'Собраться у стяга', stance: 'wall', rounds: [2], now: 2, textRu: '+2 Духа сразу; проиграв бой, потери ×0,8', src: '[ИГРА]', rel: '' },
  base_push: { nameRu: 'Навалиться', stance: 'push', rounds: [0, 1, 2], roll: 1, textRu: '+1 к броску', src: '[ИГРА]', rel: '' },
  base_flank: { nameRu: 'Обойти краем', stance: 'flank', rounds: [0, 1], roll: 1, textRu: '+1 к броску', src: '[ИГРА]', rel: '' },
  uphill: { nameRu: 'Вверх по склону', stance: 'push', rounds: [0], roll: 2, cancelsTerrain: true, textRu: '+2; снимает у врага Местность и «Склон за нами»', condRu: 'нападение на холм, с вами Альфред', src: 'Ассер гл. 38', rel: 'A' },
  two_divisions: { nameRu: 'Двумя полками', stance: 'flank', rounds: [0, 1], roll: 1, bonus: 1, textRu: '+1; выиграв круг, урон +1', condRu: '≥ 1 500 людей и два вождя', src: 'ASC 871; Ассер гл. 37', rel: 'A' },
  sortie: { nameRu: 'Вылазка изо всех ворот', stance: 'push', rounds: [0], roll: 2, sign: 1, selfLoss: 1, textRu: '+2 и Благой знак; проиграв круг, себе −1', condRu: 'оборона в стане', src: 'Ассер гл. 36', rel: 'A' },
  hold_field: { nameRu: 'Удержать место сечи', stance: 'wall', rounds: [2], roll: 1, holdField: true, textRu: '+1; равенство Духа в конце — ваше', src: 'ASC 871', rel: 'A' },
  lid_charge: { nameRu: 'Натиск дружины', stance: 'push', rounds: [0, 1], roll: 2, textRu: '+2 к броску', condRu: 'двор или ближняя дружина', src: '[ИГРА]', rel: '' },
  royal_banner: { nameRu: 'Королевский стяг', stance: 'push', rounds: [0, 1], roll: 2, now: 1, textRu: '+2 и +1 Дух себе', condRu: 'правитель в войске', src: '[ИГРА]', rel: '' },
  await_mass: { nameRu: 'Дождаться конца мессы', stance: null, rounds: [0], roll: -2, now: 2, noFoeStance2: true, textRu: '−2 к броску; +2 Духа сразу, в Сече у врага нет благого знака от стойки', condRu: 'в войске Этельред I', src: 'Ассер гл. 37–38; ASC 871', rel: 'A' },
  forage_catch: { nameRu: 'Перехват фуражиров', stance: 'push', rounds: [0], roll: 3, foeSign: -1, textRu: '+3, врагу Дурной знак', condRu: 'враг грабит', src: 'ASC 871; Ассер гл. 35', rel: 'A' },
  blessing: { nameRu: 'Благословение епископа', stance: null, rounds: [0, 1, 2], roll: 1, now: 1, textRu: '+1 к броску, +1 Дух', condRu: 'епископ в знати', src: 'ASC 871', rel: 'A' },
  champion: { nameRu: 'Поединок витязей', stance: 'push', rounds: [0], textRu: 'поединок: к20 + ⌊Удаль/2⌋; победитель снимает врагу 2 Духа', src: '[ИГРА]', rel: '' },
  horse_charge: { nameRu: 'Удар конницы', stance: 'push', rounds: [0, 1], roll: 4, selfLoss: 2, textRu: '+4; если круг проигран, себе −2', src: '[ИГРА]', rel: '' },
  rampart: { nameRu: 'Вал между реками', stance: 'wall', rounds: [0, 1], roll: 2, textRu: '+2; стойка врага против вала не даёт благого знака', src: '[ИГРА]', rel: '' },
  crews_landing: { nameRu: 'С кораблей на берег', stance: 'push', rounds: [0], roll: 2, textRu: '+2 к броску', src: '[ИГРА]', rel: '' },
  fen_ambush: { nameRu: 'Засада из болот', stance: 'flank', rounds: [0], roll: 3, textRu: '+3 к броску', src: '[ИГРА]', rel: '' },
  ambush: { nameRu: 'Засека в лесу', stance: 'flank', rounds: [0], roll: 3, textRu: '+3 к броску', src: '[ИГРА]', rel: '' },
  dawn_sortie: { nameRu: 'Вылазка на рассвете', stance: 'push', rounds: [0], sign: 1, foeSign: -1, textRu: 'благой знак себе, дурной врагу', src: '[ИГРА]', rel: '' },
  fen_refuge: { nameRu: 'Укрытие в топях', stance: 'flank', rounds: [2], textRu: 'если бой проигран: Погони нет', src: '[ИГРА]', rel: '' },
  to_ships: { nameRu: 'К кораблям', stance: 'flank', rounds: [2], textRu: 'если бой проигран: потери ×0,7, Погони нет', src: '[ИГРА]', rel: '' },
  night_slip: { nameRu: 'Ночной уход', stance: 'flank', rounds: [2], textRu: 'проиграв бой: к20 + ⌊Воинское/3⌋ ≥ 12 — Погони нет', condRu: 'Воинское ≥ 10', src: 'ASC 876, 878', rel: 'A' },
};
export const cardOf = (id) => ({ id, ...(CARDS[id] || { nameRu: id, stance: null, textRu: '' }) });

// Знак круга по стойкам (§5.5): стойка, которая бьёт стойку врага, даёт Благой знак.
const BEATS = { push: 'flank', flank: 'wall', wall: 'push' };
export const beats = (a, b) => !!a && !!b && BEATS[a] === b;
