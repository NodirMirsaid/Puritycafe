using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// «Поднять фирд края» (16 §2.3, 23 §2.8, command 37): the levy of a county and of its neighbours in the same realm,
    /// raised without a war against raiders. The card of the county itself stands in <c>local_levy.home_days</c> days and the
    /// army is free that day; the cards of the neighbours come in <c>clamp(7 + the link, days_min, days_max)</c> days and
    /// follow as a «Подмога» with a row of its own. The levy serves <see cref="AttackRules.LevyTermDays"/> days and goes
    /// home when no raid threatens the realm.
    /// </summary>
    public sealed partial class WarExt
    {
        private readonly List<CountyId> _levyCounties = new List<CountyId>();

        // Men of each shire of _levyCounties, as LocalLevyMen counted them (23 §2.4: from what the shire has at home).
        private readonly List<int> _levyMen = new List<int>();

        private readonly List<ShireSource> _levySources = new List<ShireSource>();

        private readonly List<int> _levyLeft = new List<int>();

        // Days for the card of each shire of _levyCounties to stand (23 §2.8): the county itself — local_levy.home_days.
        private readonly List<int> _levyDays = new List<int>();

        private readonly List<int> _levyUnits = new List<int>();

        private readonly List<int> _levyUnitIds = new List<int>();

        /// <summary>
        /// Men of a local levy at <paramref name="county"/> for <paramref name="ruler"/> (the forecast too) and the days
        /// until its army is free — until the first of its cards stands: the card of the county itself in
        /// <c>local_levy.home_days</c> days when its shire has men at home, else the first card of a neighbour.
        /// </summary>
        public int LocalLevyMen(World world, CharacterId ruler, CountyId county, out int musterDays)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            musterDays = Atk.LocalLevyDaysMin;
            _levyCounties.Clear();
            _levyDays.Clear();
            if (!world.Counties.Contains(county))
            {
                return 0;
            }

            _levyCounties.Add(county);
            _levyDays.Add(Math.Min(Atk.LocalLevyHomeDays, Atk.LocalLevyDaysMax));
            Fx longest = Fx.Zero;
            if (world.Adjacency != null)
            {
                ReadOnlySpan<MK.Sim.Map.CountyLink> links = world.Adjacency.Neighbours(county);
                for (int i = 0; i < links.Length; i++)
                {
                    CountyId n = links[i].To;
                    if (links[i].Kind != MK.Sim.Map.LinkKind.Land || !world.Counties.Contains(n))
                    {
                        continue;
                    }

                    CharacterId h = WarQueries.CountyHolder(world, n);
                    if (!h.IsNone && WarQueries.TopLiege(world, h) == ruler && !_levyCounties.Contains(n))
                    {
                        Fx link = Pathfinder.LinkDays(_rules.Travel, links[i]);
                        _levyCounties.Add(n);
                        _levyDays.Add(Math.Max(Atk.LocalLevyDaysMin, Math.Min(Atk.LocalLevyDaysMax, 7 + link.CeilToInt())));
                        longest = Fx.Max(longest, link);
                    }
                }
            }

            musterDays = Math.Max(Atk.LocalLevyDaysMin, Math.Min(Atk.LocalLevyDaysMax, 7 + longest.CeilToInt()));
            _levyMen.Clear();
            if (!_rules.Catalog.Enabled || !world.Rulers.Contains(ruler))
            {
                Fx men = Fx.Zero;
                for (int i = 0; i < _levyCounties.Count; i++)
                {
                    men += WarMath.CountyLevy(world, Bal, _rules, _levyCounties[i]);
                }

                // Without cards the levy is one body: it stands when the farthest neighbour has come.
                int available = Mobilization.AvailableLevy(world, Bal, _rules, ruler);
                return Math.Max(0, Math.Min(men.FloorToInt(), available));
            }

            // 23 §2.4 п. 1: each county gives its levy, but no more than its shire still has at home — the banners and the
            // local levy draw on the same men. Counties of one vassal share the men of his shire.
            ShireHomes(world, ruler);
            int total = 0;
            int first = int.MaxValue;
            for (int i = 0; i < _levyCounties.Count; i++)
            {
                int men = TakeHome(world, ruler, _levyCounties[i], WarMath.CountyLevy(world, Bal, _rules, _levyCounties[i]).FloorToInt());
                _levyMen.Add(men);
                total += men;
                if (men > 0 && _levyDays[i] < first)
                {
                    first = _levyDays[i];
                }
            }

            // 23 §2.8: the army is free the day its first card stands.
            musterDays = first == int.MaxValue ? _levyDays[0] : first;
            return total;
        }

        /// <summary>
        /// «Поднять фирд края» in numbers for the window of a raid (23 §2.8): the men of a levy raised today at the county
        /// <paramref name="raid"/> heads for, the day its first card stands, and how many of its men stand before the first
        /// harm — the day the band comes to the county. <see cref="LocalLevyQuote.Best"/> is the rule of the main button:
        /// at least <c>local_levy.offer_min_ratio</c> × the men of the band stand before the harm. Null when
        /// <paramref name="raid"/> is not a band against the realm of <paramref name="ruler"/>.
        /// </summary>
        public LocalLevyQuote? LevyQuote(World world, CharacterId ruler, ArmyId raid)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.RaidIndex(raid);
            if (i < 0 || !world.Armies.Contains(raid))
            {
                return null;
            }

            RaidRow r = world.Wars.Ext.Raids[i];
            if (AttackQueries.Victim(world, r) != ruler || !world.Counties.Contains(r.Target))
            {
                return null;
            }

            ArmyRow band = world.Armies.Get(raid);
            int harm; // days until the band is at the county: 0 — it is there, −1 — it will not come
            if (r.Phase == RaidPhase.Out)
            {
                harm = 0;
                if (band.Location != r.Target)
                {
                    harm = -1;
                    if (world.Adjacency != null)
                    {
                        _pf.Run(world.Adjacency, _rules.Travel, band.Location);
                        if (_pf.Reachable(r.Target))
                        {
                            harm = Math.Max(0, (_pf.Distance(r.Target) - band.StepProgress).CeilToInt());
                        }
                    }
                }
            }
            else
            {
                harm = r.Phase == RaidPhase.Pillaging || r.Phase == RaidPhase.Packing ? 0 : -1;
            }

            int men = LocalLevyMen(world, ruler, r.Target, out int firstDays);
            int before = 0;
            for (int k = 0; k < _levyMen.Count && k < _levyDays.Count; k++)
            {
                // Cards are counted into the army by the daily step of the day they stand, before the armies march.
                if (harm > 0 && _levyDays[k] <= harm)
                {
                    before += _levyMen[k];
                }
            }

            if (!_rules.Catalog.Enabled)
            {
                before = harm > 0 && firstDays <= harm ? men : 0;
            }

            bool best = before > 0 && Fx.FromInt(before) >= Atk.LocalLevyOfferRatio * band.Men && CheckLocalLevy(world, ruler, r.Target) == null;
            return new LocalLevyQuote(r.Target, men, firstDays, harm, before, band.Men, best);
        }

        // The sources of the ruler and what each has at home, to be drawn on by TakeHome.
        private void ShireHomes(World world, CharacterId ruler)
        {
            Shires.Sources(world, Bal!, _rules, ruler, _levySources);
            _levyLeft.Clear();
            for (int i = 0; i < _levySources.Count; i++)
            {
                _levyLeft.Add(_levySources[i].Home);
            }
        }

        // Takes up to <paramref name="want"/> men of the shire of a county from what ShireHomes found at home.
        private int TakeHome(World world, CharacterId ruler, CountyId county, int want)
        {
            CountyId shire = Shires.SourceOf(world, ruler, county);
            int got = 0;
            for (int i = 0; i < _levySources.Count && got < want; i++)
            {
                if (_levySources[i].Shire != shire)
                {
                    continue;
                }

                int take = Math.Min(want - got, _levyLeft[i]);
                _levyLeft[i] -= take;
                got += take;
            }

            return Math.Max(0, got);
        }

        /// <summary>Checks command 37: the county is in the author's realm, a raid threatens the realm, no local levy stands there yet. Null when valid.</summary>
        public string? CheckLocalLevy(World world, CharacterId author, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!WarQueries.IsLiving(world, author) || !world.Counties.Contains(county))
            {
                return "unknown county or dead ruler";
            }

            CharacterId h = WarQueries.CountyHolder(world, county);
            if (h.IsNone || WarQueries.TopLiege(world, h) != author)
            {
                return "the county is not in the realm";
            }

            List<LocalLevyRow> rows = world.Wars.Ext.Attack.LocalLevies;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Owner == author && rows[i].County == county)
                {
                    return "the levy of this county is already raised";
                }
            }

            if (!RaidThreatens(world, author))
            {
                // 19 §10.6: in peace the command raises «Стража края» of the county — the thegns and fyrd of one shire.
                if (!_rules.Catalog.Enabled || world.Wars.IsAtWar(author))
                {
                    return "no raiders threaten the realm";
                }

                if (GuardResting(world, author, county))
                {
                    return "the shire is resting";
                }

                return GuardMen(world, author, county) < MinRaise ? "no men to raise" : null;
            }

            return LocalLevyMen(world, author, county, out _) < MinRaise ? "no men to raise" : null;
        }

        // 23 §2.4 п. 4: the levy of the land takes what the shires have left at home; fewer men than make a card of their
        // own (units.yaml → muster.min_card_men) are nobody to raise.
        private int MinRaise => _rules.Catalog.Enabled ? Math.Max(1, _rules.Catalog.MinCardMen) : 1;

        // A raid against the realm is under way and has reached at least «Слух».
        private static bool RaidThreatens(World world, CharacterId ruler)
        {
            List<RaidRow> raids = world.Wars.Ext.Raids;
            for (int i = 0; i < raids.Count; i++)
            {
                if (raids[i].Stage != AlertStage.None && AttackQueries.Victim(world, raids[i]) == ruler)
                {
                    return true;
                }
            }

            return false;
        }

        private bool GuardResting(World world, CharacterId author, CountyId county)
        {
            List<GuardRestRow> rest = world.Wars.Ext.Attack.GuardRests;
            for (int i = 0; i < rest.Count; i++)
            {
                if (rest[i].Owner == author && rest[i].County == county && rest[i].Until > world.Date)
                {
                    return true;
                }
            }

            return false;
        }

        // The guard of one shire: the levy of the county, within what its shire has at home (23 §2.4 п. 1).
        private int GuardMen(World world, CharacterId author, CountyId county)
        {
            int men = WarMath.CountyLevy(world, Bal, _rules, county).FloorToInt();
            if (!_rules.Catalog.Enabled || !world.Rulers.Contains(author))
            {
                return Math.Max(0, Math.Min(men, Mobilization.AvailableLevy(world, Bal, _rules, author)));
            }

            ShireHomes(world, author);
            return TakeHome(world, author, county, men);
        }

        /// <summary>Raises a local levy that passed <see cref="CheckLocalLevy"/>.</summary>
        public ArmyId RaiseLocalLevy(World world, CharacterId author, CountyId county)
        {
            if (_rules.Catalog.Enabled)
            {
                return RaiseLocalCards(world, author, county);
            }

            int men = LocalLevyMen(world, author, county, out int days);
            var row = new ArmyRow
            {
                Owner = author,
                Location = county,
                State = ArmyState.Mustering,
                Supply = Fx16.One,
                LevyMen = men,
                ArrivedOn = world.Date,
                ReadyOn = world.Date.AddDays(days),
                BusyUntil = world.Date,
                WaypointIndex = 4,
            };
            row.RecountMen();
            ArmyId id = world.Armies.Create(row);
            world.Wars.Ext.Attack.LocalLevies.Add(new LocalLevyRow(id, author, county, world.Date.AddDays(days + Atk.LevyTermDays)));
            Mobilization.SyncRaisedLevy(world, author);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.LocalLevyRaised, WarId.None, county, author, CharacterId.None, Fx.FromInt(men)));
            return id;
        }

        // 19 §4.2–4.3, §10.6: the local levy as cards — «Весь край» of each shire against raiders (30 days, own land only),
        // or «Стража края» in peace (thegns and fyrd of the county, 60 days, then the shire rests 180 days).
        private ArmyId RaiseLocalCards(World world, CharacterId author, CountyId county)
        {
            UnitCatalog cat = _rules.Catalog;
            bool guard = !RaidThreatens(world, author);
            int culture = world.Characters.Contains(author) ? world.Characters.Get(author).Culture : 0;
            UnitSetDef set = cat.SetOf(culture) ?? cat.Sets[0];
            int days;
            int men;
            if (guard)
            {
                days = cat.ReadyDaysMin;
                men = GuardMen(world, author, county);
            }
            else
            {
                men = LocalLevyMen(world, author, county, out days);
            }

            // 23 §2.8: against a band the army is free the day its first card stands (days); the cards of the neighbours
            // come each on its own day and are split off as a «Подмога» by the daily step.
            var row = new ArmyRow
            {
                Owner = author,
                Location = county,
                State = ArmyState.Mustering,
                Supply = Fx16.One,
                ArrivedOn = world.Date,
                ReadyOn = world.Date.AddDays(days),
                BusyUntil = world.Date,
                WaypointIndex = 4,
                Flags = guard ? ArmyFlags.Guard : ArmyFlags.None,
            };
            ArmyId id = world.Armies.Create(row);
            GameDate ready = world.Date.AddDays(days);
            if (guard)
            {
                int thegns = (Fx.FromInt(men) * cat.ThegnShare).FloorToInt();
                ArmyUnits.Add(world, _rules, id, set.Role[UnitCatalog.Thegns], UnitClass.Levy, thegns, county, CharacterId.None, ready, UnitFlags.None);
                ArmyUnits.Add(world, _rules, id, set.Role[UnitCatalog.Fyrd], UnitClass.Levy, men - thegns, county, CharacterId.None, ready, UnitFlags.None);
            }
            else
            {
                // _levyCounties holds the shires of LocalLevyMen and _levyMen what each has at home: each gives its own
                // «Весь край» card, and no shire sends more men than it has (23 §2.4 п. 1).
                for (int i = 0; i < _levyCounties.Count && i < _levyMen.Count; i++)
                {
                    ArmyUnits.Add(world, _rules, id, set.Role[UnitCatalog.LandFyrd], UnitClass.Levy, _levyMen[i], _levyCounties[i], CharacterId.None, world.Date.AddDays(_levyDays[i]), UnitFlags.None);
                }
            }

            int term = guard ? cat.GuardDays : Atk.LevyTermDays;
            world.Wars.Ext.Attack.LocalLevies.Add(new LocalLevyRow(id, author, county, world.Date.AddDays(days + term)));
            if (guard)
            {
                world.Wars.Ext.Attack.GuardRests.Add(new GuardRestRow(county, author, world.Date.AddDays(days + term + cat.GuardRestDays)));
            }

            Mobilization.SyncRaisedLevy(world, author);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.LocalLevyRaised, WarId.None, county, author, CharacterId.None, Fx.FromInt(men)));
            return id;
        }

        // An AI victim answers «Замечены» with the local levy when it outnumbers the raiders (16 §2.3).
        private void AiAnswerRaid(World world, in RaidRow r)
        {
            CharacterId victim = AttackQueries.Victim(world, r);
            if (victim.IsNone || IsPlayer(world, victim) || !WarQueries.IsLiving(world, victim))
            {
                return;
            }

            List<LocalLevyRow> rows = world.Wars.Ext.Attack.LocalLevies;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Owner == victim)
                {
                    return;
                }
            }

            // 23 §2.8: the computer raises the levy by the player's own command 37 (its commands are not written to the
            // journal): what the command refuses to the player it refuses to the computer.
            int raiders = world.Armies.Get(r.Army).Men;
            int men = LocalLevyMen(world, victim, r.Target, out _);
            if (Fx.FromInt(men) >= Atk.LocalLevyAiRatio * raiders)
            {
                var call = new MK.Sim.Commands.RaiseLocalLevyCommand(victim, r.Target);
                if (call.Validate(world, Bal) == null)
                {
                    call.Apply(world, Bal);
                }
            }
        }

        // Local levies: AI levies chase the nearest raid against their realm; all go home when the term ends or the
        // threat is gone.
        private void LocalLevyDaily(World world)
        {
            List<LocalLevyRow> rows = world.Wars.Ext.Attack.LocalLevies;
            AdoptLevyReliefs(world, rows);
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                LocalLevyRow l = rows[i];
                if (!world.Armies.Contains(l.Army) || !WarQueries.IsLiving(world, l.Owner))
                {
                    rows.RemoveAt(i);
                    continue;
                }

                // 23 §2.8: the day the first card stands the army is free; the cards still on the road are split off as a
                // «Подмога» — a levy of the land too, with a row of its own and the same day to go home.
                ref ArmyRow a = ref world.Armies.Get(l.Army);
                if ((a.Flags & (ArmyFlags.Guard | ArmyFlags.Relief)) == 0 && _rules.Catalog.Enabled && a.State != ArmyState.Fighting
                    && a.State != ArmyState.Retreating && a.Men > 0 && ArmyUnits.PendingMen(world, l.Army, -1) > 0)
                {
                    SplitLevyRelief(world, l);
                    a = ref world.Armies.Get(l.Army);
                }

                if (!a.NextCounty.IsNone || world.Date < a.BusyUntil || a.State == ArmyState.Fighting || world.Wars.Ext.Attack.BattleOf(l.Army) != 0)
                {
                    continue;
                }

                // A levy still gathering goes home too when the threat is gone or the term is out (the «Подмога» with it).
                bool threat = RaidThreatens(world, l.Owner) || (a.Flags & ArmyFlags.Guard) != 0;
                if (world.Date >= l.Until || !threat)
                {
                    Mobilization.Disband(world, l.Army);
                    Mobilization.SyncRaisedLevy(world, l.Owner);
                    rows.RemoveAt(i);
                    continue;
                }

                if (a.State == ArmyState.Mustering || IsPlayer(world, l.Owner) || a.Order != ArmyOrder.None)
                {
                    continue;
                }

                ArmyId target = NearestRaid(world, l.Owner, a.Location, a.Men);
                if (!target.IsNone)
                {
                    ArmyAi.Order(ref a, ArmyOrder.Attack, CountyId.None, target);
                    a.State = ArmyState.Marching;
                }
            }
        }

        // A «Подмога» that follows a levy of the land is a levy of the land too (23 §2.8): one split off by the 30 % rule of
        // the march gets a row of its own here, with the day to go home of the levy it follows.
        private static void AdoptLevyReliefs(World world, List<LocalLevyRow> rows)
        {
            AttackState s = world.Wars.Ext.Attack;
            foreach (ArmyId id in world.Armies)
            {
                ArmyRow a = world.Armies.Get(id);
                if ((a.Flags & ArmyFlags.Relief) == 0 || a.Order != ArmyOrder.Follow || a.OrderArmy.IsNone || s.IsLocalLevy(id))
                {
                    continue;
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i].Army == a.OrderArmy && rows[i].Owner == a.Owner)
                    {
                        rows.Add(new LocalLevyRow(id, a.Owner, rows[i].County, rows[i].Until));
                        break;
                    }
                }
            }
        }

        // The cards of a levy of the land still on the road leave it as a «Подмога» that follows it (23 §2.8, §2.4 п. 4);
        // the levy itself is free from this day.
        private void SplitLevyRelief(World world, in LocalLevyRow l)
        {
            _levyUnits.Clear();
            _levyUnitIds.Clear();
            ArmyUnits.Of(world, l.Army, _levyUnits);
            for (int i = 0; i < _levyUnits.Count; i++)
            {
                ArmyUnitRow r = world.Wars.Units[_levyUnits[i]];
                if (!r.Arrived)
                {
                    _levyUnitIds.Add(r.Id);
                }
            }

            if (_levyUnitIds.Count == 0)
            {
                return;
            }

            ArmyId relief = ArmyUnits.Split(world, _rules, l.Army, _levyUnitIds, CharacterId.None, ArmyFlags.Relief);
            ref ArmyRow r2 = ref world.Armies.Get(relief);
            r2.State = ArmyState.Mustering;
            ArmyAi.Order(ref r2, ArmyOrder.Follow, CountyId.None, l.Army);
            ref ArmyRow a = ref world.Armies.Get(l.Army);
            a.State = ArmyState.Idle;
            a.ReadyOn = world.Date;
            a.ReplanDue = true;
            world.Wars.Ext.Attack.LocalLevies.Add(new LocalLevyRow(relief, l.Owner, l.County, l.Until));
        }

        // The nearest raid army against the ruler's realm that the levy can beat (by men, ×ratio).
        private ArmyId NearestRaid(World world, CharacterId ruler, CountyId from, int men)
        {
            if (world.Adjacency == null)
            {
                return ArmyId.None;
            }

            _pf.Run(world.Adjacency, _rules.Travel, from);
            ArmyId best = ArmyId.None;
            Fx bestD = Fx.MaxValue;
            List<RaidRow> raids = world.Wars.Ext.Raids;
            for (int i = 0; i < raids.Count; i++)
            {
                RaidRow r = raids[i];
                if (AttackQueries.Victim(world, r) != ruler || r.Phase == RaidPhase.Home || !world.Armies.Contains(r.Army))
                {
                    continue;
                }

                ref ArmyRow ra = ref world.Armies.Get(r.Army);
                if (Fx.FromInt(men) < Atk.LocalLevyAiRatio * ra.Men || !_pf.Reachable(ra.Location))
                {
                    continue;
                }

                Fx d = _pf.Distance(ra.Location);
                if (d < bestD || (d == bestD && r.Army.Index < best.Index))
                {
                    bestD = d;
                    best = r.Army;
                }
            }

            return best;
        }
    }
}
