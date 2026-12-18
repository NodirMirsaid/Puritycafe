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
            Fx men = Fx.Zero;
            for (int i = 0; i < _levyCounties.Count; i++)
            {
                men += WarMath.CountyLevy(world, Bal, _rules, _levyCounties[i]);
            }

            int available = Mobilization.AvailableLevy(world, Bal, _rules, ruler);
            return Math.Max(0, Math.Min(men.FloorToInt(), available));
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
                return "no raiders threaten the realm";
            }

            return LocalLevyMen(world, author, county, out _) <= 0 ? "no men to raise" : null;
        }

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

        /// <summary>Raises a local levy that passed <see cref="CheckLocalLevy"/>.</summary>
        public ArmyId RaiseLocalLevy(World world, CharacterId author, CountyId county)
        {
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

                bool threat = RaidThreatens(world, l.Owner);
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
