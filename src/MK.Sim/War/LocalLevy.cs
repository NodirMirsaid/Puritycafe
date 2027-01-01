using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// «Поднять фирд края» (16 §2.3, command 37): the levy of a county and of its neighbours in the same realm, raised
    /// without a war against raiders. Musters in <c>clamp(7 + the longest link, 7, 15)</c> days, serves
    /// <see cref="AttackRules.LevyTermDays"/> days, goes home when no raid threatens the realm.
    /// </summary>
    public sealed partial class WarExt
    {
        private readonly List<CountyId> _levyCounties = new List<CountyId>();

        // Men of each shire of _levyCounties, as LocalLevyMen counted them (23 §2.4: from what the shire has at home).
        private readonly List<int> _levyMen = new List<int>();

        private readonly List<ShireSource> _levySources = new List<ShireSource>();

        private readonly List<int> _levyLeft = new List<int>();

        /// <summary>Men and muster days of a local levy at <paramref name="county"/> for <paramref name="ruler"/> (the forecast too).</summary>
        public int LocalLevyMen(World world, CharacterId ruler, CountyId county, out int musterDays)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            musterDays = Atk.LocalLevyDaysMin;
            _levyCounties.Clear();
            if (!world.Counties.Contains(county))
            {
                return 0;
            }

            _levyCounties.Add(county);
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
                        _levyCounties.Add(n);
                        longest = Fx.Max(longest, Pathfinder.LinkDays(_rules.Travel, links[i]));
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

                int available = Mobilization.AvailableLevy(world, Bal, _rules, ruler);
                return Math.Max(0, Math.Min(men.FloorToInt(), available));
            }

            // 23 §2.4 п. 1: each county gives its levy, but no more than its shire still has at home — the banners and the
            // local levy draw on the same men. Counties of one vassal share the men of his shire.
            ShireHomes(world, ruler);
            int total = 0;
            for (int i = 0; i < _levyCounties.Count; i++)
            {
                int men = TakeHome(world, ruler, _levyCounties[i], WarMath.CountyLevy(world, Bal, _rules, _levyCounties[i]).FloorToInt());
                _levyMen.Add(men);
                total += men;
            }

            return total;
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
                    ArmyUnits.Add(world, _rules, id, set.Role[UnitCatalog.LandFyrd], UnitClass.Levy, _levyMen[i], _levyCounties[i], CharacterId.None, ready, UnitFlags.None);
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

            int raiders = world.Armies.Get(r.Army).Men;
            int men = LocalLevyMen(world, victim, r.Target, out _);
            if (Fx.FromInt(men) >= Atk.LocalLevyAiRatio * raiders && CheckLocalLevy(world, victim, r.Target) == null)
            {
                RaiseLocalLevy(world, victim, r.Target);
            }
        }

        // Local levies: AI levies chase the nearest raid against their realm; all go home when the term ends or the
        // threat is gone.
        private void LocalLevyDaily(World world)
        {
            List<LocalLevyRow> rows = world.Wars.Ext.Attack.LocalLevies;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                LocalLevyRow l = rows[i];
                if (!world.Armies.Contains(l.Army) || !WarQueries.IsLiving(world, l.Owner))
                {
                    rows.RemoveAt(i);
                    continue;
                }

                ref ArmyRow a = ref world.Armies.Get(l.Army);
                if (a.State == ArmyState.Mustering || !a.NextCounty.IsNone || world.Date < a.BusyUntil)
                {
                    continue;
                }

                bool threat = RaidThreatens(world, l.Owner) || (a.Flags & ArmyFlags.Guard) != 0;
                if (world.Date >= l.Until || !threat)
                {
                    Mobilization.Disband(world, l.Army);
                    Mobilization.SyncRaisedLevy(world, l.Owner);
                    rows.RemoveAt(i);
                    continue;
                }

                if (IsPlayer(world, l.Owner) || a.Order != ArmyOrder.None)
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
