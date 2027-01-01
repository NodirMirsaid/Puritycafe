using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Map;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// The war system (05 §14): one daily step — musters, army AI, marches, battles, sieges; on the first of the month
    /// attrition, holding the war goal, recovery of levy and men-at-arms, truce expiry and AI peace. The end-of-day
    /// <see cref="Cleanup"/> (after the monthly and yearly systems, so after deaths) keeps wars, armies, prisoners and
    /// occupations consistent. Without wars, armies and prisoners the step only touches the monthly recovery and does not
    /// allocate.
    /// </summary>
    public sealed class WarSystem : IDailySystem
    {
        private readonly BalanceTables _balance;
        private readonly WarRules _rules;
        private readonly LifeLog? _lifeLog;
        private readonly Pathfinder _pf = new Pathfinder();
        private readonly List<ArmyId> _armies = new List<ArmyId>();
        private readonly List<CharacterId> _owners = new List<CharacterId>();
        private readonly List<CharacterId> _deaths = new List<CharacterId>();
        private readonly List<WarId> _wars = new List<WarId>();
        private bool[] _fought = Array.Empty<bool>();
        private bool[] _sieged = Array.Empty<bool>();
        private int[] _load = Array.Empty<int>();

        /// <summary>Creates the system.</summary>
        /// <param name="balance">Balance tables (with <see cref="BalanceTables.War"/>).</param>
        /// <param name="lifeLog">Life journal for deaths in battle, if any.</param>
        public WarSystem(BalanceTables balance, LifeLog? lifeLog = null)
        {
            _balance = balance ?? throw new ArgumentNullException(nameof(balance));
            _rules = balance.War ?? throw new ArgumentException("balance has no war.yaml", nameof(balance));
            _lifeLog = lifeLog;
            Ai = new ArmyAi(balance, _rules);
            Cleanup = new WarCleanup(this);
        }

        /// <inheritdoc />
        public string Name => "war";

        /// <summary>The war rules.</summary>
        public WarRules Rules => _rules;

        /// <summary>The army AI.</summary>
        public ArmyAi Ai { get; }

        /// <summary>The war extension of a world (claims, alliances, AI declarations, mercenaries, raids).</summary>
        public WarExt Ext(World world) => WarExt.Of(world, _balance, _rules);

        /// <summary>End-of-day consistency step; register after the monthly and yearly systems.</summary>
        public IDailySystem Cleanup { get; }

        /// <inheritdoc />
        public void RunDaily(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            bool active = world.Wars.Wars.Count > 0 || world.Armies.Count > 0;
            if (world.Wars.Units.Count > 0)
            {
                // 19 §4.1: cards follow the counters changed yesterday; the cards whose day has come join.
                ArmyUnits.Daily(world, _rules);
            }

            if (WarExt.HasDailyWork(world))
            {
                Ext(world).Daily(world);
            }

            if (_rules.Attacks.HostLeaders.Count > 0)
            {
                Ext(world).HostSchedule(world);
            }

            // 23 §6.3: the day the host leaves its camp and the day a routed host is back are checked every day.
            HostRow host = world.Wars.Ext.Attack.Host;
            if (host.MarchOn.Days > 0 || host.ReturnsOn.Days > 0)
            {
                Ext(world).HostDaily(world);
            }

            if (active)
            {
                Musters(world, _rules);
                RunAi(world);
                March(world);
                FightBattles(world);
                if (world.Wars.Ext.Attack.Battles.Count > 0)
                {
                    Ext(world).PhasedDaily(world, _deaths);
                }

                RunSieges(world);
                ApplyDeaths(world);
            }

            if (world.Date.Day == 1)
            {
                Monthly(world);
            }
        }

        /// <summary>
        /// Day 0 of a new game (19 §4.6): the household (двор) of every independent king with men-at-arms stands at his
        /// capital — one card per kind of men-at-arms, the king leads, his heir is the first noble; the Great Army stands at
        /// its start county. Runs once, on a world with no armies and no cards; no-op without <c>units.yaml</c>.
        /// </summary>
        public void SetupDay0(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!_rules.Catalog.Enabled || world.Wars.NextUnitId != 1 || world.Armies.Count > 0 || world.Wars.Units.Count > 0)
            {
                return;
            }

            WarExt ext = Ext(world);
            ext.SetupHostDay0(world);
            var rulers = new List<CharacterId>();
            foreach (CharacterId id in world.Rulers)
            {
                rulers.Add(id);
            }

            rulers.Sort((a, b) => a.Index.CompareTo(b.Index));
            foreach (CharacterId id in rulers)
            {
                if (!WarQueries.IsLiving(world, id) || !world.Characters.Get(id).Liege.IsNone || (int)world.TopTier(id) < _rules.Catalog.HouseholdMinTier
                    || world.Rulers.Get(id).TotalRegiments <= 0 || ext.IsHostLeader(world, id))
                {
                    continue;
                }

                MusterHousehold(world, id);
            }
        }

        /// <summary>Forms the household of <paramref name="ruler"/> (see <see cref="Mobilization.MusterHousehold"/>).</summary>
        public ArmyId MusterHousehold(World world, CharacterId ruler) => Mobilization.MusterHousehold(world, _rules, ruler);

        /// <summary>The end-of-day consistency step (see <see cref="Clean"/>).</summary>
        public void RunCleanup(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Wars.Ext.Companies.Count > 0 || world.Wars.Ext.Raids.Count > 0 || !world.Wars.Ext.Attack.IsEmpty)
            {
                Ext(world).Clean(world);
            }

            if (world.Wars.Wars.Count == 0 && world.Armies.Count == 0 && world.Wars.Prisoners.Count == 0)
            {
                return;
            }

            Clean(world);
            Ext(world).Clean(world);
            if (_rules.Catalog.Enabled)
            {
                // 19 §4.4: at the end of the day (after marches, battles, retreats and the monthly step) the commander, the
                // nobles and the leaders of the cards that came stand where their army stands.
                foreach (ArmyId id in world.Armies)
                {
                    Mobilization.PlacePeople(world, id);
                }
            }
        }

        // Mustered armies become free. 19 §4.5: an army with an order marches once 30 % of the men of its cards have come;
        // the cards still on the road become «Подмога», which follows it and joins it in the same county.
        internal static void Musters(World world, WarRules rules)
        {
            List<ArmyId> ids = MusterScratch;
            ids.Clear();
            bool cards = rules.Catalog.Enabled && world.Wars.Units.Count > 0;
            if (cards)
            {
                foreach (ArmyId id in world.Armies)
                {
                    ids.Add(id);
                }
            }

            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.State == ArmyState.Mustering && world.Date >= a.ReadyOn)
                {
                    a.State = ArmyState.Idle;
                    a.ReplanDue = true;
                }
            }

            if (!cards)
            {
                return;
            }

            for (int i = 0; i < ids.Count; i++)
            {
                ArmyId id = ids[i];
                if (!world.Armies.Contains(id))
                {
                    continue;
                }

                if ((world.Armies.Get(id).Flags & ArmyFlags.Relief) != 0)
                {
                    Retarget(world, id);
                }

                ArmyRow a = world.Armies.Get(id);
                if (a.State == ArmyState.Mustering && a.Order != ArmyOrder.None)
                {
                    int pending = ArmyUnits.PendingMen(world, id, -1);
                    int all = a.Men + pending;
                    if (pending > 0 && a.Men > 0 && Fx.FromRatio(a.Men, all) >= rules.Catalog.MarchShare)
                    {
                        Depart(world, rules, id);
                    }
                }
                else if ((a.Flags & ArmyFlags.Relief) != 0 && a.State != ArmyState.Mustering && a.State != ArmyState.Fighting
                    && !a.OrderArmy.IsNone && world.Armies.Contains(a.OrderArmy))
                {
                    // An army held by a battle on the table stands «Idle» all its days: neither it nor the army it follows
                    // is folded into another before the battle ends — the battle would lose its side (22 §4.13).
                    ArmyRow main = world.Armies.Get(a.OrderArmy);
                    AttackState held = world.Wars.Ext.Attack;
                    if (main.Location == a.Location && main.Owner == a.Owner && main.State != ArmyState.Fighting && a.NextCounty.IsNone
                        && held.BattleOf(id) == 0 && held.BattleOf(a.OrderArmy) == 0)
                    {
                        Mobilization.MergeInto(world, rules, a.OrderArmy, id);
                    }
                }
            }
        }

        // 23 §2.4 п. 4: a «Подмога» follows the main army. When the army it followed is gone (joined, disbanded, beaten) it
        // follows the new main one; with no army of its owner left to follow, or under any other order (the player's, the
        // computer's plan), it is an ordinary army from now on.
        private static void Retarget(World world, ArmyId id)
        {
            ref ArmyRow a = ref world.Armies.Get(id);
            if (a.State == ArmyState.Fighting || a.State == ArmyState.Retreating)
            {
                return;
            }

            if (a.Order != ArmyOrder.Follow && a.Order != ArmyOrder.None)
            {
                a.Flags &= ~ArmyFlags.Relief;
                return;
            }

            if (a.Order == ArmyOrder.Follow && world.Armies.Contains(a.OrderArmy) && world.Armies.Get(a.OrderArmy).Owner == a.Owner)
            {
                return;
            }

            ArmyId main = Shires.MainArmy(world, a.Owner, id);
            if (main.IsNone)
            {
                a.Flags &= ~ArmyFlags.Relief;
                a.ReplanDue = true;
                return;
            }

            ArmyAi.Order(ref a, ArmyOrder.Follow, CountyId.None, main);
            a.ReplanDue = true;
        }

        [ThreadStatic]
        private static List<ArmyId>? _musterScratch;

        private static List<ArmyId> MusterScratch => _musterScratch ??= new List<ArmyId>();

        // The main army marches; its cards still on the road stay as «Подмога» under the best of their leaders.
        private static void Depart(World world, WarRules rules, ArmyId id)
        {
            var units = new List<int>();
            var unitIds = new List<int>();
            ArmyUnits.Of(world, id, units);
            CharacterId lead = CharacterId.None;
            int bestMartial = int.MinValue;
            foreach (int u in units)
            {
                ArmyUnitRow r = world.Wars.Units[u];
                if (r.Arrived)
                {
                    continue;
                }

                unitIds.Add(r.Id);
                CharacterId l = r.Leader;
                if (!l.IsNone && WarQueries.IsFitForWar(world, l, 0) && !Mobilization.IsCommanding(world, l) && world.Characters.Get(l).Martial > bestMartial)
                {
                    lead = l;
                    bestMartial = world.Characters.Get(l).Martial;
                }
            }

            // 23 §2.4 п. 4: the cards of a «Подмога» still on the road are the next «Подмога» of the same main army.
            ArmyRow gone = world.Armies.Get(id);
            ArmyId follow = (gone.Flags & ArmyFlags.Relief) != 0 && gone.Order == ArmyOrder.Follow && world.Armies.Contains(gone.OrderArmy) ? gone.OrderArmy : id;
            ArmyId relief = ArmyUnits.Split(world, rules, id, unitIds, lead, ArmyFlags.Relief);
            ref ArmyRow r2 = ref world.Armies.Get(relief);
            r2.State = ArmyState.Mustering;
            ArmyAi.Order(ref r2, ArmyOrder.Follow, CountyId.None, follow);
            ref ArmyRow a = ref world.Armies.Get(id);
            a.State = ArmyState.Idle;
            a.ReadyOn = world.Date;
            a.ReplanDue = true;
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Raised, WarId.None, a.Location, a.Owner, lead, ArmyUnits.PendingMen(world, relief, -1)));
        }

        // AI participants plan every AiReplanDays days and after events of their armies.
        private void RunAi(World world)
        {
            _owners.Clear();
            for (int i = 0; i < world.Wars.Participants.Count; i++)
            {
                CharacterId p = world.Wars.Participants[i].Character;
                if (!_owners.Contains(p))
                {
                    _owners.Add(p);
                }
            }

            _owners.Sort((x, y) => x.Index.CompareTo(y.Index));
            bool periodic = _rules.AiReplanDays > 0 && world.Date.Days % _rules.AiReplanDays == 0;
            for (int i = 0; i < _owners.Count; i++)
            {
                CharacterId p = _owners[i];
                if (!WarQueries.IsLiving(world, p) || (world.Characters.Get(p).Flags & CharacterFlags.Player) != 0)
                {
                    continue;
                }

                bool due = periodic || !HasArmy(world, p);
                if (!due)
                {
                    foreach (ArmyId id in world.Armies)
                    {
                        ref ArmyRow a = ref world.Armies.Get(id);
                        if (a.Owner == p && a.ReplanDue && a.State != ArmyState.Mustering)
                        {
                            due = true;
                            break;
                        }
                    }
                }

                if (due)
                {
                    Ai.Plan(world, p);
                }
            }
        }

        private static bool HasArmy(World world, CharacterId owner)
        {
            foreach (ArmyId id in world.Armies)
            {
                if (world.Armies.Get(id).Owner == owner)
                {
                    return true;
                }
            }

            return false;
        }

        // One day of marching for every army.
        private void March(World world)
        {
            _armies.Clear();
            foreach (ArmyId id in world.Armies)
            {
                _armies.Add(id);
            }

            for (int i = 0; i < _armies.Count; i++)
            {
                if (world.Armies.Contains(_armies[i]))
                {
                    MarchOne(world, _armies[i]);
                }
            }
        }

        /// <summary>
        /// One day of an army's march (05 §14.5): starts a step towards the destination of its order (shortest path by
        /// travel days; a sea step costs 0,5 gold per 100 men at embarkation), advances it by a day, arrives after the
        /// link's travel days; on arrival follows waypoints and completes the order.
        /// </summary>
        public void MarchOne(World world, ArmyId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref ArmyRow a = ref world.Armies.Get(id);
            if (a.State == ArmyState.Mustering || world.Date < a.BusyUntil)
            {
                if (a.NextCounty.IsNone)
                {
                    a.StepProgress = Fx.Zero;
                }

                return;
            }

            if (a.NextCounty.IsNone)
            {
                CountyId dest = Destination(world, ref a);
                if (dest.IsNone || dest == a.Location)
                {
                    Arrive(world, ref a);
                    return;
                }

                _pf.Run(world.Adjacency, _rules.Travel, a.Location);
                int step = _pf.FirstStep(dest);
                if (step < 0 || !world.Counties.IsSlotAlive(step))
                {
                    ArmyAi.Order(ref a, ArmyOrder.None, CountyId.None, ArmyId.None);
                    a.State = ArmyState.Idle;
                    a.StepProgress = Fx.Zero;
                    a.ReplanDue = true;
                    return;
                }

                CountyId next = world.Counties.IdAt(step);

                // An enemy army already marching the same link towards us: hold and meet it here instead of passing it
                // on the road (an army counts at its origin until it arrives, so two opposite steps would never meet).
                if (a.State != ArmyState.Retreating && EnemyIncoming(world, a.Owner, a.Location, next))
                {
                    a = ref world.Armies.Get(id);
                    a.StepProgress = Fx.Zero;
                    return;
                }

                a = ref world.Armies.Get(id);
                world.Adjacency.TryGetLink(a.Location, next, out CountyLink link);
                if (link.Kind == LinkKind.Sea && world.Characters.Contains(a.Owner))
                {
                    Treasury.Spend(world, a.Owner, GoldFlow.SeaTransport, _rules.SeaCostPer100Men * Fx.FromRatio(a.Men, 100));
                }

                // StepProgress keeps the fraction of a day left over from the previous step of a continuous march, so that
                // fractional link times (roads −10 %, 05 §14.5) add up instead of rounding every step up to whole days.
                a.NextCounty = next;
                a.StepDays = Pathfinder.LinkDays(_rules.Travel, link);
                if (world.Wars.Ext.Raids.Count > 0)
                {
                    Fx days = Ext(world).StepDays(world, id, a.Location, next, a.StepDays, link.Kind == LinkKind.Sea);
                    a = ref world.Armies.Get(id);
                    a.StepDays = days;
                }

                a.StepRiver = link.IsRiverCrossing;
                if (a.State != ArmyState.Retreating)
                {
                    a.State = ArmyState.Marching;
                }
            }

            a.StepProgress += Fx.One;
            if (a.StepProgress < a.StepDays)
            {
                return;
            }

            a.Location = a.NextCounty;
            a.NextCounty = CountyId.None;
            a.StepProgress -= a.StepDays;
            a.StepDays = Fx.Zero;
            a.ArrivedOn = world.Date;
            a.MusteredOn = default; // 23 §2.5: «свой припас» feeds the army only where it was called to
            CountyId d2 = Destination(world, ref a);
            if (d2.IsNone || d2 == a.Location)
            {
                Arrive(world, ref a);
            }
        }

        // True when an army of an enemy of owner (in any war), able to fight, is on a step from `to` to `from`.
        private static bool EnemyIncoming(World world, CharacterId owner, CountyId from, CountyId to)
        {
            if (world.Wars.Wars.Count == 0)
            {
                return false;
            }

            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow e = ref world.Armies.Get(id);
                if (e.Location == to && e.NextCounty == from && e.Men > 0 && e.State != ArmyState.Retreating
                    && !WarQueries.EnemyWar(world, owner, e.Owner).IsNone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Sally of an army guarding a county (05 §14.5 «Оборонять край Z»): the neighbouring county (by link days, ties by
        /// slot) where an enemy army stands that the forecast lets the guards at <paramref name="at"/> meet at
        /// «Равно» or better (<see cref="WarRules.AiDefendMinChance"/>); none when there is no such county.
        /// </summary>
        public CountyId Sally(World world, CharacterId owner, CountyId at)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Wars.Wars.Count == 0 || !world.Counties.Contains(at))
            {
                return CountyId.None;
            }

            CountyId best = CountyId.None;
            Fx bestDays = Fx.MaxValue;
            ReadOnlySpan<CountyLink> links = world.Adjacency.Neighbours(at);
            for (int i = 0; i < links.Length; i++)
            {
                CountyId n = links[i].To;
                Fx days = Pathfinder.LinkDays(_rules.Travel, links[i]);
                if (!world.Counties.Contains(n) || days > bestDays || (days == bestDays && n.Index > best.Index))
                {
                    continue;
                }

                foreach (ArmyId eid in world.Armies)
                {
                    ArmyRow e = world.Armies.Get(eid);
                    if (e.Location != n || !Battles.CanFight(world, e))
                    {
                        continue;
                    }

                    WarId war = WarQueries.EnemyWar(world, owner, e.Owner);
                    if (war.IsNone)
                    {
                        continue;
                    }

                    if (Ai.Forecast(world, war, world.Wars.DirectSide(war, owner), at, n) >= _rules.AiDefendMinChance)
                    {
                        best = n;
                        bestDays = days;
                        break;
                    }
                }
            }

            return best;
        }

        // Where the order leads now (advancing past reached waypoints); the location when the order is done. A guard
        // (Defend) standing at its county sallies against a beatable enemy next door and comes back afterwards.
        private CountyId Destination(World world, ref ArmyRow a)
        {
            switch (a.Order)
            {
                case ArmyOrder.None:
                    return a.Location;
                case ArmyOrder.Attack:
                case ArmyOrder.Follow:
                    if (!world.Armies.Contains(a.OrderArmy))
                    {
                        a.Order = ArmyOrder.None;
                        a.OrderArmy = ArmyId.None;
                        a.ReplanDue = true;
                        return a.Location;
                    }

                    return world.Armies.Get(a.OrderArmy).Location;
                default:
                    while (a.WaypointIndex < 4 && (a.GetWaypoint(a.WaypointIndex).IsNone || a.GetWaypoint(a.WaypointIndex) == a.Location))
                    {
                        a.WaypointIndex++;
                    }

                    if (a.WaypointIndex < 4)
                    {
                        return a.GetWaypoint(a.WaypointIndex);
                    }

                    if (a.Order == ArmyOrder.Defend && a.Location == a.OrderCounty && a.State != ArmyState.Retreating)
                    {
                        CountyId sally = Sally(world, a.Owner, a.Location);
                        if (!sally.IsNone)
                        {
                            return sally;
                        }
                    }

                    return a.OrderCounty.IsNone ? a.Location : a.OrderCounty;
            }
        }

        // The army stands at the destination of its order.
        private static void Arrive(World world, ref ArmyRow a)
        {
            a.StepProgress = Fx.Zero;
            switch (a.Order)
            {
                case ArmyOrder.Move:
                case ArmyOrder.Path:
                    if (a.State == ArmyState.Retreating || a.State == ArmyState.Marching)
                    {
                        a.ReplanDue = true;
                    }

                    ArmyAi.Order(ref a, ArmyOrder.None, CountyId.None, ArmyId.None);
                    a.State = ArmyState.Idle;
                    break;
                case ArmyOrder.Siege:
                    a.State = ArmyState.Sieging;
                    break;
                default:
                    if (a.State == ArmyState.Marching || a.State == ArmyState.Retreating)
                    {
                        a.State = ArmyState.Idle;
                    }

                    break;
            }
        }

        // Battles: every county where armies of two sides of a war stand, at most one battle per county a day.
        private void FightBattles(World world)
        {
            EnsureFlags(ref _fought, world.Counties.SlotCount);
            _armies.Clear();
            foreach (ArmyId id in world.Armies)
            {
                _armies.Add(id);
            }

            for (int i = 0; i < _armies.Count; i++)
            {
                if (!world.Armies.Contains(_armies[i]))
                {
                    continue;
                }

                ArmyRow a = world.Armies.Get(_armies[i]);
                if (!Battles.CanFight(world, a) || a.Location.Index >= _fought.Length || _fought[a.Location.Index])
                {
                    continue;
                }

                for (int j = i + 1; j < _armies.Count; j++)
                {
                    if (!world.Armies.Contains(_armies[j]))
                    {
                        continue;
                    }

                    ArmyRow b = world.Armies.Get(_armies[j]);
                    if (b.Location != a.Location || !Battles.CanFight(world, b))
                    {
                        continue;
                    }

                    WarId war = WarQueries.EnemyWar(world, a.Owner, b.Owner);
                    if (war.IsNone)
                    {
                        // A raid meets an army of the realm it plunders (16 §2.2.1: raids are interceptable).
                        if (world.Wars.Ext.Raids.Count > 0 && AttackQueries.RaidPair(world, _armies[i], _armies[j], out int raid, out _))
                        {
                            _fought[a.Location.Index] = true;
                            Ext(world).FightRaid(world, raid, a.Location, _deaths);
                            break;
                        }

                        continue;
                    }

                    _fought[a.Location.Index] = true;
                    Ext(world).FightWar(world, war, a.Location, _deaths);
                    break;
                }
            }

            Array.Clear(_fought, 0, _fought.Length);
        }

        // Sieges: each county besieged by armies of a side of a war advances a day; sieges without besiegers end.
        private void RunSieges(World world)
        {
            EnsureFlags(ref _sieged, world.Counties.SlotCount);
            _armies.Clear();
            foreach (ArmyId id in world.Armies)
            {
                _armies.Add(id);
            }

            for (int i = 0; i < _armies.Count; i++)
            {
                if (!world.Armies.Contains(_armies[i]))
                {
                    continue;
                }

                ArmyRow a = world.Armies.Get(_armies[i]);
                if (!Sieges.IsBesieging(world, a) || a.Location.Index >= _sieged.Length || _sieged[a.Location.Index])
                {
                    continue;
                }

                WarId war = WarQueries.HostileWar(world, a.Owner, a.Location, out WarSide side);
                if (war.IsNone)
                {
                    ref ArmyRow r = ref world.Armies.Get(_armies[i]);
                    ArmyAi.Order(ref r, ArmyOrder.None, CountyId.None, ArmyId.None);
                    r.State = ArmyState.Idle;
                    r.ReplanDue = true;
                    continue;
                }

                _sieged[a.Location.Index] = true;
                Sieges.Advance(world, _balance, _rules, war, side, a.Location);
            }

            for (int c = 0; c < world.Wars.CountySlots; c++)
            {
                ref CountyWarRow cw = ref world.Wars.County(c);
                if (!cw.SiegeWar.IsNone && (c >= _sieged.Length || !_sieged[c]))
                {
                    cw.ClearSiege();
                }
            }

            Array.Clear(_sieged, 0, _sieged.Length);
        }

        private static void EnsureFlags(ref bool[] flags, int n)
        {
            if (flags.Length < n)
            {
                flags = new bool[n];
            }
        }

        // Deaths of the day's battles (succession runs inside Kill).
        private void ApplyDeaths(World world)
        {
            for (int i = 0; i < _deaths.Count; i++)
            {
                if (WarQueries.IsLiving(world, _deaths[i]))
                {
                    LifeRules.Kill(world, _deaths[i], world.Date, LifeEventKind.Death, _lifeLog, _balance);
                }
            }

            _deaths.Clear();
        }

        // First of the month.
        private void Monthly(World world)
        {
            if (world.Armies.Count > 0)
            {
                Attrition(world);
                if (world.Wars.Units.Count > 0)
                {
                    ArmyUnits.Daily(world, _rules);
                    ArmyUnits.Monthly(world, _rules);
                }
            }

            Recover(world);
            for (int i = world.Wars.Truces.Count - 1; i >= 0; i--)
            {
                if (world.Wars.Truces[i].Until <= world.Date)
                {
                    world.Wars.Truces.RemoveAt(i);
                }
            }

            Ext(world).Monthly(world);

            if (world.Wars.Wars.Count == 0)
            {
                return;
            }

            _wars.Clear();
            foreach (WarId w in world.Wars.Wars)
            {
                _wars.Add(w);
            }

            for (int i = 0; i < _wars.Count; i++)
            {
                Hold(world, _wars[i]);
            }

            for (int i = 0; i < _wars.Count; i++)
            {
                if (world.Wars.Wars.Contains(_wars[i]))
                {
                    AiPeace(world, _wars[i]);
                }
            }
        }

        /// <summary>
        /// Monthly attrition (05 §14.5, 11 §2.3): armies whose men together exceed the supply limit of their county (winter
        /// ×0,5 in the northern zone) each lose 2 % per started 50 % of excess. <see cref="ArmyRow.Supply"/> keeps limit / men
        /// of the county's armies (≤ 1) before the month's losses.
        /// </summary>
        public void Attrition(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            // The supply limit feeds every army standing in the county together: the load is the men of all of them, taken
            // before the month's losses (splitting a host into several armies in one county does not escape attrition).
            if (_load.Length < world.Counties.SlotCount)
            {
                _load = new int[world.Counties.SlotCount];
            }

            // 23 §2.5 «свой припас»: an army called by the banners eats its own food for muster.own_food_days days at its
            // muster point — the limit of the county is not applied to it, and its men do not weigh on the others there.
            Array.Clear(_load, 0, _load.Length);
            _armies.Clear();
            foreach (ArmyId id in world.Armies)
            {
                _armies.Add(id);
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Men > 0 && world.Counties.Contains(a.Location) && Mobilization.OwnFoodDaysLeft(world, _rules, id) <= 0)
                {
                    _load[a.Location.Index] += a.Men;
                }
            }

            for (int i = 0; i < _armies.Count; i++)
            {
                ArmyId id = _armies[i];
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Men <= 0 || !world.Counties.Contains(a.Location))
                {
                    continue;
                }

                if (Mobilization.OwnFoodDaysLeft(world, _rules, id) > 0)
                {
                    a.Supply = Fx16.One;
                    continue;
                }

                int load = _load[a.Location.Index];
                Fx limit = WarMath.SupplyLimit(_balance, _rules, world.Counties.Get(a.Location), world.Date.Month);
                a.Supply = Fx16.FromFx(Fx.Min(Fx.One, limit / load));
                Fx rate = WarMath.AttritionRate(_rules, load, limit);
                if (rate <= Fx.Zero)
                {
                    continue;
                }

                int lost = Battles.TakeLosses(world, _rules, id, rate, false);
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Attrition, WarId.None, a.Location, a.Owner, CharacterId.None, lost));
                CharacterId owner = world.Armies.Get(id).Owner;
                if (world.Armies.Get(id).Men <= 0)
                {
                    Mobilization.Disband(world, id);
                }
                else
                {
                    Mobilization.SyncRaisedLevy(world, owner);
                }
            }
        }

        /// <summary>
        /// Monthly recovery (05 §14.1): lost levy +10 % of the full levy, scattered levy back after 6 months, lost
        /// men-at-arms +10 % of the regiments' full strength.
        /// </summary>
        public void Recover(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (CharacterId id in world.Rulers)
            {
                ref RulerRow r = ref world.Rulers.Get(id);
                if (r.LevyScattered > 0 && world.Date >= r.LevyScatteredReturn)
                {
                    r.LevyScattered = 0;
                }

                if (r.LevyLost > 0 && world.Characters.Contains(id))
                {
                    int full = Mobilization.RealmLevyMen(world, _balance, _rules, id);
                    int back = Math.Max(1, (_rules.LevyReplenishPerMonth * full).RoundToInt());
                    r = ref world.Rulers.Get(id);
                    r.LevyLost = Math.Max(0, r.LevyLost - back);
                }

                for (int k = 0; k < UnitClass.Count - 1; k++)
                {
                    var kind = (RegimentKind)k;
                    int lost = r.GetLost(kind);
                    if (lost <= 0)
                    {
                        continue;
                    }

                    int size = r.GetRegiments(kind) * _rules.RegimentSize;
                    int back = Math.Max(1, (_rules.MenAtArmsReinforcePerMonth * size).RoundToInt());
                    r.SetLost(kind, Math.Max(0, Math.Min(size, lost) - back));
                }
            }
        }

        /// <summary>
        /// Holding the war goal (05 §14.8, +1/month up to 30): the attacker when it controls every goal county, the
        /// defender when it controls all of them ([ИГРА]: the defender's hold is the mirror of the attacker's).
        /// </summary>
        public void Hold(World world, WarId war)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            bool any = false;
            bool attackerAll = true;
            bool defenderAll = true;
            for (int i = 0; i < world.Wars.Targets.Count; i++)
            {
                WarTarget t = world.Wars.Targets[i];
                if (t.War != war || !world.Counties.Contains(t.County))
                {
                    continue;
                }

                any = true;
                WarSide c = WarQueries.ControllerSide(world, war, t.County);
                attackerAll &= c == WarSide.Attacker;
                defenderAll &= c == WarSide.Defender;
            }

            if (!any)
            {
                return;
            }

            ref WarRow w = ref world.Wars.Wars.Get(war);
            if (attackerAll)
            {
                w.AttackerHold = Fx.Min(_rules.ScoreHoldCap, w.AttackerHold + _rules.ScoreHoldPerMonth);
            }
            else if (defenderAll)
            {
                w.DefenderHold = Fx.Min(_rules.ScoreHoldCap, w.DefenderHold + _rules.ScoreHoldPerMonth);
            }
        }

        /// <summary>
        /// AI peace (05 §14.8): an AI leader at ≥ 100 % enforces its goal; an AI leader at −100 % concedes; an AI leader
        /// whose demand the enemy accepts makes peace; after 36 months a close war (|score| ≤ 20, the bound growing by the
        /// exhaustion rate per further month) between AI leaders ends in a white peace offered by the side ahead.
        /// </summary>
        public void AiPeace(World world, WarId war)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarRow w = world.Wars.Wars.Get(war);
            bool attackerAi = IsAi(world, w.Attacker);
            bool defenderAi = IsAi(world, w.Defender);
            Fx score = WarDiplomacy.Score(world, _rules, war);
            if (attackerAi && WarDiplomacy.CheckOffer(world, _rules, w.Attacker, war, PeaceKind.Demand) == null)
            {
                WarDiplomacy.MakePeace(world, _balance, _rules, war, WarOutcome.AttackerWon);
                return;
            }

            if (defenderAi && WarDiplomacy.CheckOffer(world, _rules, w.Defender, war, PeaceKind.Demand) == null)
            {
                WarDiplomacy.MakePeace(world, _balance, _rules, war, WarOutcome.DefenderWon);
                return;
            }

            if (attackerAi && score <= -_rules.ScoreEnforce)
            {
                WarDiplomacy.MakePeace(world, _balance, _rules, war, WarOutcome.DefenderWon);
                return;
            }

            if (defenderAi && score >= _rules.ScoreEnforce)
            {
                WarDiplomacy.MakePeace(world, _balance, _rules, war, WarOutcome.AttackerWon);
                return;
            }

            // A stalemate between AI leaders ends in a white peace: after AiWhiteAfterMonths at |score| ≤ AiWhiteMaxScore, the
            // window then widening by the exhaustion rate each month, so a war stuck below the offer threshold (no demand is
            // possible there) cannot last for decades (review war-ext: AI wars of 20–39 years at |score| 20…50). The side ahead
            // offers: the side behind would refuse its own offer by the acceptance rule.
            int months = (world.Date - w.Started) / 30;
            if (attackerAi && defenderAi && months >= _rules.AiWhiteAfterMonths)
            {
                Fx window = _rules.AiWhiteMaxScore + (_rules.AiExhaustionPerMonth * (months - _rules.AiWhiteAfterMonths));
                CharacterId ahead = score >= Fx.Zero ? w.Attacker : w.Defender;
                if (Fx.Abs(score) <= window && WarDiplomacy.CheckOffer(world, _rules, ahead, war, PeaceKind.White) == null)
                {
                    WarDiplomacy.MakePeace(world, _balance, _rules, war, WarOutcome.White);
                }
            }
        }

        private static bool IsAi(World world, CharacterId id) => WarQueries.IsLiving(world, id) && (world.Characters.Get(id).Flags & CharacterFlags.Player) == 0;

        /// <summary>
        /// End-of-day consistency (05 §14, invariants of docs/dev/w-war-core.md): a dead war leader is replaced by the
        /// holder of its primary title, else the war ends invalidated (also when the leaders end in one realm); dead
        /// participants leave; prisoner records of the dead or of ended wars go; armies of the dead, the landless and rulers
        /// at peace disband; commanders that died, were captured or left are dismissed; occupations and sieges of ended wars
        /// or by non-participants end; the raised levy is synced.
        /// </summary>
        public void Clean(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            // Leaders.
            _wars.Clear();
            foreach (WarId w in world.Wars.Wars)
            {
                _wars.Add(w);
            }

            for (int i = 0; i < _wars.Count; i++)
            {
                WarId war = _wars[i];
                ref WarRow w = ref world.Wars.Wars.Get(war);
                bool ok = ReplaceLeader(world, war, ref w.Attacker, WarSide.Attacker);
                w = ref world.Wars.Wars.Get(war);
                ok &= ReplaceLeader(world, war, ref w.Defender, WarSide.Defender);
                w = ref world.Wars.Wars.Get(war);
                if (!ok || !LeadersValid(world, w))
                {
                    WarDiplomacy.MakePeace(world, _balance, _rules, war, WarOutcome.Invalidated);
                }
            }

            // Participants that are no longer alive.
            for (int i = world.Wars.Participants.Count - 1; i >= 0; i--)
            {
                WarParticipant p = world.Wars.Participants[i];
                if (!world.Wars.Wars.Contains(p.War) || !WarQueries.IsLiving(world, p.Character))
                {
                    world.Wars.Participants.RemoveAt(i);
                }
            }

            // Prisoners.
            for (int i = world.Wars.Prisoners.Count - 1; i >= 0; i--)
            {
                PrisonerRecord pr = world.Wars.Prisoners[i];
                bool keep = (pr.War.IsNone || world.Wars.Wars.Contains(pr.War)) && WarQueries.IsLiving(world, pr.Prisoner) && WarQueries.IsLiving(world, pr.Captor);
                if (!keep)
                {
                    if (world.Characters.Contains(pr.Prisoner))
                    {
                        world.Characters.Get(pr.Prisoner).Flags &= ~CharacterFlags.Prisoner;
                    }

                    world.Wars.Prisoners.RemoveAt(i);
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Released, pr.War, CountyId.None, pr.Prisoner, pr.Captor, Fx.Zero));
                }
            }

            // Armies.
            _armies.Clear();
            foreach (ArmyId id in world.Armies)
            {
                _armies.Add(id);
            }

            for (int i = 0; i < _armies.Count; i++)
            {
                ArmyId id = _armies[i];
                ref ArmyRow a = ref world.Armies.Get(id);
                bool standing = (a.Flags & (ArmyFlags.Household | ArmyFlags.Guard)) != 0 || ((a.Flags & ArmyFlags.Relief) != 0 && world.Armies.Contains(a.OrderArmy));
                // 23 §2.1 «Повод пропал»: nobody disbands the army of a player for him — it stays in the field, its term of
                // service and its pay go on; the computer sends its own men home the day it has no war.
                bool keeps = WarQueries.IsLiving(world, a.Owner) && (world.Characters.Get(a.Owner).Flags & CharacterFlags.Player) != 0;
                bool valid = WarQueries.IsLiving(world, a.Owner) && (world.Indexes.TitlesOf(world, a.Owner).Length > 0 || world.Wars.Ext.IsAutonomous(id))
                    && (world.Wars.IsAtWar(a.Owner) || world.Wars.Ext.IsAutonomous(id) || standing || keeps) && world.Counties.Contains(a.Location)
                    && (a.Men > 0 || ArmyUnits.PendingMen(world, id, -1) > 0);
                if (!valid)
                {
                    Mobilization.Disband(world, id);
                    continue;
                }

                if (!a.Commander.IsNone && !WarQueries.IsFitForWar(world, a.Commander, 0))
                {
                    a.Commander = CharacterId.None;
                }

                if (!a.OrderArmy.IsNone && !world.Armies.Contains(a.OrderArmy))
                {
                    a.OrderArmy = ArmyId.None;
                    if (a.Order == ArmyOrder.Attack || a.Order == ArmyOrder.Follow)
                    {
                        a.Order = ArmyOrder.None;
                    }

                    a.ReplanDue = true;
                }
            }

            // Occupations and sieges.
            for (int c = 0; c < world.Wars.CountySlots; c++)
            {
                ref CountyWarRow cw = ref world.Wars.County(c);
                if (cw.IsEmpty)
                {
                    continue;
                }

                bool occupationOk = cw.OccupiedIn.IsNone
                    || (world.Wars.Wars.Contains(cw.OccupiedIn) && world.Wars.DirectSide(cw.OccupiedIn, cw.Occupier) != WarSide.None
                        && world.Counties.IsSlotAlive(c)
                        && WarQueries.OwnerSide(world, cw.OccupiedIn, world.Counties.IdAt(c)) == WarQueries.Opposite(world.Wars.DirectSide(cw.OccupiedIn, cw.Occupier)));
                if (!occupationOk)
                {
                    cw.Occupier = CharacterId.None;
                    cw.OccupiedIn = WarId.None;
                }

                bool siegeOk = cw.SiegeWar.IsNone || (world.Wars.Wars.Contains(cw.SiegeWar) && world.Wars.DirectSide(cw.SiegeWar, cw.Besieger) != WarSide.None);
                if (!siegeOk)
                {
                    cw.ClearSiege();
                }
            }

            // Raised levy of every ruler with armies or a stale count; the rows of rulers who are gone go with them.
            Shires.Purge(world);
            foreach (CharacterId id in world.Rulers)
            {
                if (world.Rulers.Get(id).RaisedLevy != 0 || HasArmy(world, id))
                {
                    Mobilization.SyncRaisedLevy(world, id);
                }
            }
        }

        /// <summary>
        /// True when the leaders of a war can still fight it: two different characters in separate realms; for a war of
        /// independence (05 §15.5) the attacker must still be inside the defender's realm (it is the defender's vassal by
        /// definition) and the defender not inside the attacker's.
        /// </summary>
        public static bool LeadersValid(World world, in WarRow w)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (w.Attacker == w.Defender || WarQueries.InRealmOf(world, w.Defender, w.Attacker))
            {
                return false;
            }

            bool attackerInside = WarQueries.InRealmOf(world, w.Attacker, w.Defender);
            return w.CasusBelli == CasusBelli.Independence ? attackerInside : !attackerInside;
        }

        // A dead leader is replaced by the holder of its primary title (its successor); false when there is none.
        private static bool ReplaceLeader(World world, WarId war, ref CharacterId leader, WarSide side)
        {
            if (WarQueries.IsLiving(world, leader))
            {
                return true;
            }

            CharacterId dead = leader;
            CharacterId successor = CharacterId.None;
            if (world.Characters.Contains(dead))
            {
                TitleId primary = world.Characters.Get(dead).PrimaryTitle;
                if (world.Titles.Contains(primary))
                {
                    successor = world.Titles.Get(primary).Holder;
                }
            }

            if (!WarQueries.IsLiving(world, successor) || world.Wars.DirectSide(war, successor) == WarQueries.Opposite(side))
            {
                return false;
            }

            leader = successor;
            for (int i = world.Wars.Participants.Count - 1; i >= 0; i--)
            {
                WarParticipant p = world.Wars.Participants[i];
                if (p.War == war && p.Character == dead)
                {
                    world.Wars.Participants.RemoveAt(i);
                }
            }

            if (world.Wars.DirectSide(war, successor) == WarSide.None)
            {
                world.Wars.Participants.Add(new WarParticipant(war, successor, side));
            }

            for (int c = 0; c < world.Wars.CountySlots; c++)
            {
                ref CountyWarRow cw = ref world.Wars.County(c);
                if (cw.Occupier == dead)
                {
                    cw.Occupier = successor;
                }

                if (cw.Besieger == dead)
                {
                    cw.Besieger = successor;
                }
            }

            world.EnsureRuler(successor);
            return true;
        }

        private sealed class WarCleanup : IDailySystem
        {
            private readonly WarSystem _owner;

            public WarCleanup(WarSystem owner) => _owner = owner;

            public string Name => "war.cleanup";

            public void RunDaily(World world, in TickContext ctx) => _owner.RunCleanup(world);
        }
    }
}
