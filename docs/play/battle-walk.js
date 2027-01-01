// Общее для проверок (check-line.js, check.js): довести новую партию до настоящего боя игрока и оставить стол открытым.
// Мир ведут приказы ведущему, как в WarReplayTests: созвать знамёна, объявить войну соседу, идти на врага. Дни проживаются
// мимо страницы (быстро), а последний день — тот, в который начался бой, — отдаётся странице: она сама открывает стол.
'use strict';

/** В странице. opt: { mode — «какие бои ведёте вы», columns — сколько Колонн ждать (0 — любой бой), days — предел }. */
async function reach(opt) {
  const h = MK.host, q = (v, a) => h.query(v, a || {}), cmd = (c) => h.submit(c).catch(() => null);
  for (let i = 0; i < 200 && (MK.pending || MK.submitting); i++) await new Promise((r) => setTimeout(r, 20));
  MK.setRunning(false);
  if (opt.mode) await cmd({ kind: 'set_card_battles', mode: opt.mode });
  await cmd({ kind: 'raise_army' });
  const t0 = performance.now();
  let days = 0, skipped = 0;
  while (days < opt.days) {
    const st = await h.advance(1);
    days += 1;
    if (st.gameOver) return { ok: false, why: 'партия кончилась', days };
    const started = (st.events || []).find((e) => e.kind === 'battle_start');
    if (started) {
      const b = (await q('battles')).find((x) => x.id === started.battle);
      if (b && b.phase === 'deploy' && (!opt.columns || b.columns === opt.columns)) {
        st.events = [started]; // прочие вести этого дня столу не нужны
        MK.applyState(st);
        return { ok: true, battle: b.id, columns: b.columns, date: st.date, days, skipped, ms: Math.round(performance.now() - t0) };
      }
      skipped++;
    }
    const mine = (st.map.armies || []).filter((a) => a.rel === 'mine' && a.state !== 'Fighting');
    if (!mine.length && days % 5 === 0) await cmd({ kind: 'raise_army' });
    if (days % 3) continue;
    for (const a of mine) {
      const x = await q('army', { id: a.id });
      if (!x || x.error || x.dest || x.inBattle) continue;
      const en = (x.enemies || []).filter((e) => e.chance >= (opt.minChance || 0))[0], sg = (x.siegeTargets || [])[0];
      if (en) await cmd({ kind: 'move_army', army: a.id, order: 'Attack', target: en.id });
      else if (sg) await cmd({ kind: 'move_army', army: a.id, order: 'Siege', county: sg.id });
    }
    for (const e of await q('events')) await cmd({ kind: 'choose_event_option', instance: e.instance, option: e.defaultOption || 0 });
    if (!(st.map.wars || []).some((w) => w.mine) && days % 15 === 0) {
      const c = await q('county', { id: 'cty.gwent' });
      const m = /\{"cb":"(\w+)","cbName":"[^"]*","target":"([^"]+)","targetName":"[^"]*","ok":true/.exec(JSON.stringify(c));
      if (m) await cmd({ kind: 'declare_war', cb: m[1], target: m[2] });
    }
  }
  return { ok: false, why: 'за ' + days + ' дн. боя не случилось', days, skipped };
}

/** Довести страницу до боя; opt — см. reach. */
const reachBattle = (page, opt = {}) => page.evaluate(reach, { mode: 'all', columns: 0, days: 2200, ...opt });

module.exports = { reachBattle };
