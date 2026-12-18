using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Sim.Views
{
    /// <summary>
    /// The alert ribbon (17 §5.1): a pure function of the world for the player's realm, ≤ 5 icons ordered by severity (red, orange,
    /// yellow, violet, green), then code, then target. Outside the hash.
    /// </summary>
    public static class Alerts
    {
        private static readonly string[] Severities = { "red", "orange", "yellow", "violet", "green" };

        /// <summary>Most icons on the ribbon.</summary>
        public const int MaxIcons = 5;

        /// <summary>Alerts of the realm of <paramref name="player"/>; <paramref name="state"/> adds the host's pending decisions (Scrolls, Events).</summary>
        public static List<AlertView> For(World world, BalanceTables b, CharacterId player, ViewState? state)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            var list = new List<AlertView>();
            if (!world.Rulers.Contains(player))
            {
                return list;
            }

            // Enemy armies inside the realm, sieges of its counties.
            int armies = 0, sieges = 0;
            ulong armyTarget = 0, siegeTarget = 0;
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow army = ref world.Armies.Get(a);
                if (world.Counties.Contains(army.Location) && InRealm(world, player, army.Location) && AreEnemies(world, army.Owner, player))
                {
                    armies++;
                    armyTarget = armyTarget == 0 ? army.Location.Packed : armyTarget;
                }
            }

            foreach (CountyId c in world.Counties)
            {
                CountyWarRow w = world.Wars.PeekCounty(c.Index);
                if (!w.Besieger.IsNone && InRealm(world, player, c) && !WarQueries.InRealmOf(world, w.Besieger, player))
                {
                    sieges++;
                    siegeTarget = siegeTarget == 0 ? c.Packed : siegeTarget;
                }
            }

            Add(list, "enemy_army", 0, armies, "county", armyTarget, "Враг в наших землях: " + armies);
            Add(list, "siege", 0, sieges, "county", siegeTarget, "Осада: " + sieges);

            // Raids on the realm: spotted early by the Spymaster's «Дозор» (16 §2.2.2), otherwise once the raiders stand in the county.
            bool watch = Council.TaskActiveOn(world, b, player, CouncilSeatKind.Spymaster, CouncilTask.Watch, CountyId.None)
                && Council.SeatSkill(world, b, player, CouncilSeatKind.Spymaster) >= b.Works.Council.SpymasterSpotIntrigue;
            int raids = 0;
            ulong raidTarget = 0;
            foreach (RaidRow r in world.Wars.Ext.Raids)
            {
                if (r.Phase != RaidPhase.Out || !world.Counties.Contains(r.Target) || !InRealm(world, player, r.Target))
                {
                    continue;
                }

                bool there = world.Armies.Contains(r.Army) && world.Armies.Get(r.Army).Location == r.Target;
                if (watch || there)
                {
                    raids++;
                    raidTarget = raidTarget == 0 ? r.Target.Packed : raidTarget;
                }
            }

            Add(list, "raid", 1, raids, "county", raidTarget, "Набег: " + raids);

            ref RulerRow row = ref world.Rulers.Get(player);
            if (row.DebtStage >= DebtStage.Debt)
            {
                Add(list, "debt", 1, 1, "realm", 0, "Казна в долгу: " + row.Gold.RoundToInt());
            }
            else if (row.DebtStage == DebtStage.Empty)
            {
                Add(list, "debt", 2, 1, "realm", 0, "Казна пуста");
            }

            // Stalled projects.
            int stalled = 0;
            ulong stallTarget = 0;
            foreach (BuildProject p in world.Works.Projects)
            {
                if (p.Stall != StallReason.None && p.Stall != StallReason.Waiting && Construction.PayerOf(world, p) == player)
                {
                    stalled++;
                    stallTarget = stallTarget == 0 ? p.County.Packed : stallTarget;
                }
            }

            Add(list, "stalled", 2, stalled, "county", stallTarget, "Стройки стоят: " + stalled);

            int vacant = 0;
            for (int s = 1; s < RulerRow.CouncilSeats; s++)
            {
                vacant += Council.SeatValid(world, b, player, row.GetSeat((CouncilSeatKind)s)) ? 0 : 1;
            }

            Add(list, "council_empty", 2, vacant, "council", 0, "Пустые места в витане: " + vacant);
            if (state != null)
            {
                Add(list, "decision", 3, state.PendingDecisions, "realm", 0, "Ждёт решения: " + state.PendingDecisions);
            }

            // Opportunities: a free queue place with gold for the best investment; an innovation discovered this month.
            if (Construction.ActiveProjects(world, player) < Construction.QueueSize(b)
                && Sheets.BestInvestment(world, b, player, out HoldingId best, out int line)
                && Construction.CheckBuild(world, b, player, best, line, out _) == BuildRefusal.None)
            {
                Add(list, "queue_free", 4, 1, "holding", best.Packed, "Есть деньги на стройку");
            }

            int fresh = FreshInnovations(world, player);
            Add(list, "innovation", 4, fresh, "realm", 0, "Освоено новшество");

            list.Sort(Compare);
            if (list.Count > MaxIcons)
            {
                list.RemoveRange(MaxIcons, list.Count - MaxIcons);
            }

            return list;
        }

        /// <summary>True when <paramref name="a"/> and <paramref name="b"/> fight on opposite sides of a war.</summary>
        public static bool AreEnemies(World world, CharacterId a, CharacterId b)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var ps = world.Wars.Participants;
            for (int i = 0; i < ps.Count; i++)
            {
                if (ps[i].Character != a)
                {
                    continue;
                }

                for (int j = 0; j < ps.Count; j++)
                {
                    if (ps[j].War == ps[i].War && ps[j].Character == b && ps[j].Side != ps[i].Side)
                    {
                        return true;
                    }
                }
            }

            // A raider fights nobody by declaration: its raid army is an enemy to the realm it raids.
            foreach (RaidRow r in world.Wars.Ext.Raids)
            {
                if (r.Raider == a && world.Counties.Contains(r.Target) && WarQueries.InRealmOf(world, Construction.CountyHolder(world, r.Target), b))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the county's holder is <paramref name="player"/> or below it.</summary>
        public static bool InRealm(World world, CharacterId player, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId holder = Construction.CountyHolder(world, county);
            return !holder.IsNone && WarQueries.InRealmOf(world, holder, player);
        }

        /// <summary>Innovations the player's culture discovered in the last 31 days.</summary>
        public static int FreshInnovations(World world, CharacterId player)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int culture = world.Characters.Contains(player) ? world.Characters.Get(player).Culture : 0;
            int t = world.Works.InnovationsReady ? world.Works.TrackedIndex(culture) : -1;
            int n = 0;
            for (int i = 0; t >= 0 && i < world.Works.InnovationCount; i++)
            {
                GameDate d = world.Works.DiscoveredOn(t, i);
                n += d.Days > 0 && world.Date - d >= 0 && world.Date - d <= 31 ? 1 : 0;
            }

            return n;
        }

        private static void Add(List<AlertView> list, string code, int severity, int number, string kind, ulong target, string text)
        {
            if (number > 0)
            {
                list.Add(new AlertView { Code = code, Severity = Severities[severity], Number = number, TargetKind = kind, TargetId = target, TextRu = text });
            }
        }

        private static int Compare(AlertView x, AlertView y)
        {
            int c = Array.IndexOf(Severities, x.Severity).CompareTo(Array.IndexOf(Severities, y.Severity));
            if (c != 0)
            {
                return c;
            }

            c = string.CompareOrdinal(x.Code, y.Code);
            return c != 0 ? c : x.TargetId.CompareTo(y.TargetId);
        }
    }
}
