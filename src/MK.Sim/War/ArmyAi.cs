using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Army AI of 05 §14.10 (armies only: the AI does not declare wars yet). For an AI war participant: raise the banners
    /// when at least half the levy is at hand (also to reinforce armies already in the field); keep 1–2 groups (smaller armies join the
    /// largest, armies of one owner standing together merge); each group attacks an enemy army when the forecast is
    /// «Победа» or better, retreats home when it is «Поражение» or worse, otherwise besieges the nearest hostile war-goal
    /// county (then any hostile county), otherwise guards the capital. Recomputed every 10 days and after events
    /// (battle, siege, muster). Deterministic: armies by slot, candidates by travel days then slot.
    /// </summary>
    public sealed class ArmyAi
    {
        private readonly BalanceTables _balance;
        private readonly WarRules _rules;
        private readonly Pathfinder _pf = new Pathfinder();
        private readonly List<ArmyId> _own = new List<ArmyId>();
        private readonly BattleSide _mine = new BattleSide();
        private readonly BattleSide _theirs = new BattleSide();

        /// <summary>Creates the AI for the given tables.</summary>
        public ArmyAi(BalanceTables balance, WarRules rules)
        {
            _balance = balance ?? throw new ArgumentNullException(nameof(balance));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        /// <summary>Plans the armies of <paramref name="owner"/> for its first war (slot order).</summary>
        public void Plan(World world, CharacterId owner)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarId war = WarId.None;
            WarSide side = WarSide.None;
            foreach (WarId w in world.Wars.Wars)
            {
                side = world.Wars.DirectSide(w, owner);
                if (side != WarSide.None)
                {
                    war = w;
                    break;
                }
            }

            if (war.IsNone)
            {
                return;
            }

            _own.Clear();
            foreach (ArmyId id in world.Armies)
            {
                if (world.Armies.Get(id).Owner == owner && (!world.Wars.Ext.IsAutonomous(id) || HostDefends(world, id)))
                {
                    _own.Add(id);
                }
            }

            // Raise the banners when at least half the levy is at home and ready (the habit of the computer,
            // war.yaml → ai.raise_min_share) — also with armies in the field, so that a beaten remnant does not keep the
            // recovered levy at home for the rest of the war.
            int full = Mobilization.RealmLevyMen(world, _balance, _rules, owner);
            int available = Mobilization.AvailableLevy(world, _balance, _rules, owner);
            if (available > 0 && Fx.FromInt(available) >= _rules.AiRaiseMinShare * full)
            {
                // 23 §6.2: the computer calls by the player's own command 21 — everybody, to the point of the rule. What
                // the command refuses to the player it refuses to the computer; its commands are not written to the journal.
                var call = new MK.Sim.Commands.RaiseArmyCommand(owner, Mobilization.WhoAll);
                if (call.Validate(world, _balance) == null)
                {
                    call.Apply(world, _balance);
                }
            }

            if (_own.Count == 0)
            {
                return;
            }

            Merge(world);
            ArmyId largest = Largest(world);
            int groups = 0;
            for (int i = 0; i < _own.Count; i++)
            {
                ArmyId id = _own[i];
                ref ArmyRow a = ref world.Armies.Get(id);
                a.ReplanDue = false;
                if (!Free(world, a) || Awaited(world, id))
                {
                    continue;
                }

                bool isGroup = id == largest || groups < _rules.AiGroups - 1;
                if (id != largest && !isGroup)
                {
                    Order(ref a, ArmyOrder.Follow, CountyId.None, largest);
                    continue;
                }

                if (id != largest)
                {
                    groups++;
                }

                PlanGroup(world, war, side, id);
            }
        }

        // One group: attack, retreat, siege or defend.
        private void PlanGroup(World world, WarId war, WarSide side, ArmyId id)
        {
            ArmyRow a = world.Armies.Get(id);
            _pf.Run(world.Adjacency, _rules.Travel, a.Location);
            WarSide enemy = WarQueries.Opposite(side);

            // 1. The nearest enemy army that the forecast lets us beat; note a threat that we cannot.
            ArmyId target = ArmyId.None;
            Fx targetDist = Fx.MaxValue;
            bool threatened = false;
            foreach (ArmyId eid in world.Armies)
            {
                ref ArmyRow e = ref world.Armies.Get(eid);
                if (world.Wars.DirectSide(war, e.Owner) != enemy || e.Men <= 0 || !_pf.Reachable(e.Location))
                {
                    continue;
                }

                Fx d = _pf.Distance(e.Location);
                Fx chance = Forecast(world, war, side, a.Location, e.Location);
                if (chance >= _rules.AiAttackMinChance && d < targetDist)
                {
                    target = eid;
                    targetDist = d;
                }
                else if (chance < _rules.AiRetreatMaxChance && d <= _rules.Travel.LandRough)
                {
                    threatened = true;
                }
            }

            ref ArmyRow row = ref world.Armies.Get(id);
            if (!target.IsNone)
            {
                Order(ref row, ArmyOrder.Attack, CountyId.None, target);
                return;
            }

            if (threatened)
            {
                CountyId home = WarQueries.Capital(world, row.Owner);
                if (!home.IsNone && home != row.Location)
                {
                    Order(ref row, ArmyOrder.Move, home, ArmyId.None);
                    return;
                }
            }

            // 2. Siege: the nearest hostile war-goal county, else the nearest hostile county of the enemy realm.
            CountyId siege = NearestHostile(world, war, side, row, true);
            if (siege.IsNone)
            {
                siege = NearestHostile(world, war, side, row, false);
            }

            if (!siege.IsNone)
            {
                if (row.Order != ArmyOrder.Siege || row.OrderCounty != siege)
                {
                    Order(ref row, ArmyOrder.Siege, siege, ArmyId.None);
                }

                return;
            }

            // 3. Guard the capital.
            CountyId capital = WarQueries.Capital(world, row.Owner);
            if (!capital.IsNone)
            {
                Order(ref row, ArmyOrder.Defend, capital, ArmyId.None);
            }
        }

        /// <summary>
        /// Forecast for the side's armies at <paramref name="from"/> attacking the enemy armies at <paramref name="at"/>
        /// (the enemy defends with the terrain and walls of its county): the one forecast of the line (22 §16 п. 3).
        /// </summary>
        public Fx Forecast(World world, WarId war, WarSide side, CountyId from, CountyId at)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Battles.Gather(world, _rules, war, side, from, true, _mine);
            Battles.Gather(world, _rules, war, WarQueries.Opposite(side), at, true, _theirs);
            if (_theirs.Men <= 0)
            {
                return Fx.One;
            }

            if (_mine.Men <= 0)
            {
                return Fx.Zero;
            }

            // 22 §16 п. 3: the one forecast — with the lines of both commanders: the строй of the player is not read here (23 §4.4).
            return MK.Sim.Views.WarViews.WarForecasts.Line(world, _rules, war, at, _mine, _theirs, WarQueries.Opposite(side)).Chance;
        }

        // Nearest county (travel days, ties by slot) controlled by the enemy of the war (goal counties only when goalOnly)
        // whose garrison the army can besiege.
        private CountyId NearestHostile(World world, WarId war, WarSide side, in ArmyRow a, bool goalOnly)
        {
            WarSide enemy = WarQueries.Opposite(side);
            CountyId best = CountyId.None;
            Fx bestDist = Fx.MaxValue;
            foreach (CountyId c in world.Counties)
            {
                if (!_pf.Reachable(c) || WarQueries.ControllerSide(world, war, c) != enemy)
                {
                    continue;
                }

                bool goal = WarDiplomacy.IsTarget(world, war, c) || WarQueries.OwnerSide(world, war, c) == side;
                if (goalOnly && !goal)
                {
                    continue;
                }

                if (Fx.FromInt(a.Men) < _rules.SiegeMinRatio * WarQueries.Garrison(world, _rules, c))
                {
                    continue;
                }

                Fx d = _pf.Distance(c);
                if (d < bestDist)
                {
                    best = c;
                    bestDist = d;
                }
            }

            return best;
        }

        // Armies of one owner standing at the same county, free, merge into the lower slot.
        private void Merge(World world)
        {
            for (int i = 0; i < _own.Count; i++)
            {
                ArmyId keep = _own[i];
                if (!world.Armies.Contains(keep) || !Free(world, world.Armies.Get(keep)))
                {
                    continue;
                }

                for (int j = i + 1; j < _own.Count; j++)
                {
                    ArmyId other = _own[j];
                    if (!world.Armies.Contains(other))
                    {
                        continue;
                    }

                    ArmyRow o = world.Armies.Get(other);
                    ref ArmyRow k = ref world.Armies.Get(keep);
                    if (o.Location != k.Location || !Free(world, o) || world.Wars.Ext.IsCompanyArmy(other) || world.Wars.Ext.IsCompanyArmy(keep))
                    {
                        continue;
                    }

                    if (_rules.Catalog.Enabled)
                    {
                        Mobilization.MergeInto(world, _rules, keep, other);
                        continue;
                    }

                    k.LevyMen += o.LevyMen;
                    for (int t = 0; t < UnitClass.Count - 1; t++)
                    {
                        k.SetRegimentMen((RegimentKind)t, k.GetRegimentMen((RegimentKind)t) + o.GetRegimentMen((RegimentKind)t));
                    }

                    k.RecountMen();
                    if (!WarQueries.IsFitForWar(world, k.Commander, 0)
                        || (WarQueries.IsFitForWar(world, o.Commander, 0) && world.Characters.Get(o.Commander).Martial > world.Characters.Get(k.Commander).Martial))
                    {
                        k.Commander = o.Commander;
                    }

                    world.Armies.Delete(other);
                }
            }

            for (int i = _own.Count - 1; i >= 0; i--)
            {
                if (!world.Armies.Contains(_own[i]))
                {
                    _own.RemoveAt(i);
                }
            }
        }

        private ArmyId Largest(World world)
        {
            ArmyId best = ArmyId.None;
            int men = -1;
            for (int i = 0; i < _own.Count; i++)
            {
                ref ArmyRow a = ref world.Armies.Get(_own[i]);
                if (a.State != ArmyState.Mustering && a.Men > men)
                {
                    best = _own[i];
                    men = a.Men;
                }
            }

            return best;
        }

        // The habit of the computer (23 §6.2, §10.1): it does not lead its army away from the muster point while a «Подмога»
        // that follows it is still gathering there — it waits for its men, as it did when the court gathered with them.
        private static bool Awaited(World world, ArmyId id)
        {
            ArmyRow a = world.Armies.Get(id);
            if (!a.NextCounty.IsNone)
            {
                return false;
            }

            foreach (ArmyId other in world.Armies)
            {
                ArmyRow r = world.Armies.Get(other);
                if (r.Owner == a.Owner && (r.Flags & ArmyFlags.Relief) != 0 && r.State == ArmyState.Mustering && r.Order == ArmyOrder.Follow
                    && r.OrderArmy == id && r.Location == a.Location)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Free(World world, in ArmyRow a) => a.State != ArmyState.Mustering && a.State != ArmyState.Retreating && world.Date >= a.BusyUntil;

        // The Great Army's main army fights its leader's other wars under the war AI while it has no war of its own (16 §2.8).
        private static bool HostDefends(World world, ArmyId id)
        {
            HostRow h = world.Wars.Ext.Attack.Host;
            return h.Formed && h.Army == id && (h.War.IsNone || !world.Wars.Wars.Contains(h.War));
        }

        /// <summary>Gives an order (clears the waypoints; the march starts from the current step's end).</summary>
        public static void Order(ref ArmyRow a, ArmyOrder order, CountyId county, ArmyId army)
        {
            a.Order = order;
            a.OrderCounty = county;
            a.OrderArmy = army;
            for (int k = 0; k < 4; k++)
            {
                a.SetWaypoint(k, CountyId.None);
            }

            a.WaypointIndex = 4;
        }
    }
}
