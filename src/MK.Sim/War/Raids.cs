using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Raids as interceptable armies (16 §2.2): march → «Грабит» (loot accrues daily in the county) → «Собирает обоз»
    /// (<see cref="AttackRules.PackDays"/> days) → the next county or home. Loot of a county is planned once at the start of
    /// its pillage, taken day by day into <see cref="RaidRow.LootHere"/> and moved into the baggage (<see cref="RaidRow.Loot"/>)
    /// only when the county is left — never counted twice. Leaving in a hurry costs <see cref="AttackRules.FleeLoss"/> of it.
    /// </summary>
    public sealed partial class WarExt
    {
        private const ulong StreamCaptives = 0x7761722D63700007UL;
        private readonly List<CountyId> _hops = new List<CountyId>();
        private int[] _hopDepth = Array.Empty<int>();

        private AttackRules Atk => _rules.Attacks;

        /// <summary>Daily step of raids (phases, alert ladder, ships), local levies and offers.</summary>
        public void RaidDaily(World world)
        {
            WarExtState e = world.Wars.Ext;
            CleanBlocks(world);
            for (int i = e.Raids.Count - 1; i >= 0; i--)
            {
                RaidRow r = e.Raids[i];
                if (!world.Armies.Contains(r.Army) || !WarQueries.IsLiving(world, r.Raider))
                {
                    e.Raids.RemoveAt(i);
                    continue;
                }

                TrackShips(world, ref r);
                bool remove = StepRaid(world, ref r);
                if (remove)
                {
                    e.Raids.RemoveAt(i);
                    continue;
                }

                UpdateStage(world, ref r);
                e.Raids[i] = r;
            }

            if (e.Attack.LocalLevies.Count > 0)
            {
                LocalLevyDaily(world);
            }

            if (HostCampaigning(world))
            {
                Forage(world);
            }
        }

        // One raid, one day; true when the raid is over (delivered home).
        private bool StepRaid(World world, ref RaidRow r)
        {
            ref ArmyRow a = ref world.Armies.Get(r.Army);
            if (a.State == ArmyState.Mustering)
            {
                return false;
            }

            switch (r.Phase)
            {
                case RaidPhase.Out:
                    if (a.Location == r.Target && a.NextCounty.IsNone && world.Date >= a.BusyUntil)
                    {
                        if (r.Loot >= _x.RaidCapacityPerMan * a.Men)
                        {
                            // The baggage is full (11 §7.4 «Ёмкость»): home without stopping.
                            NextOrHome(world, ref r);
                        }
                        else
                        {
                            BeginPillage(world, ref r, ref a);
                        }
                    }
                    else if (a.Order == ArmyOrder.None && a.NextCounty.IsNone && world.Date >= a.BusyUntil)
                    {
                        ArmyAi.Order(ref a, ArmyOrder.Move, r.Target, ArmyId.None);
                    }

                    return false;

                case RaidPhase.Pillaging:
                    if (a.Location != r.Target || !a.NextCounty.IsNone)
                    {
                        FinishCounty(world, ref r, true);
                        NextOrHome(world, ref r);
                        return false;
                    }

                    if (world.Date < a.BusyUntil)
                    {
                        return false;
                    }

                    r.PillageDone++;
                    r.LootHere = r.PillageDays <= 0 ? r.CountyLoot : r.CountyLoot * Fx.FromRatio(Math.Min(r.PillageDone, r.PillageDays), r.PillageDays);
                    if (r.PillageDone >= r.PillageDays || (!IsPlayer(world, r.Raider) && Threatened(world, r)))
                    {
                        r.Phase = RaidPhase.Packing;
                        r.Until = world.Date.AddDays(Atk.PackDays);
                        world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.RaidPacking, WarId.None, r.Target, r.Raider, AttackQueries.Victim(world, r), r.LootHere));
                    }

                    return false;

                case RaidPhase.Packing:
                    if (a.Location != r.Target || !a.NextCounty.IsNone)
                    {
                        FinishCounty(world, ref r, true);
                        NextOrHome(world, ref r);
                    }
                    else if (world.Date >= r.Until && world.Date >= a.BusyUntil)
                    {
                        FinishCounty(world, ref r, false);
                        NextOrHome(world, ref r);
                    }

                    return false;

                default:
                    if (a.Location == r.Home && a.NextCounty.IsNone && world.Date >= a.BusyUntil)
                    {
                        Deliver(world, r);
                        world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.RaidHome, WarId.None, r.Home, r.Raider, CharacterId.None, r.Loot));
                        if (r.Forage && ReturnToHost(world, r))
                        {
                            return true;
                        }

                        Mobilization.Disband(world, r.Army);
                        return true;
                    }

                    if (a.Order == ArmyOrder.None && a.NextCounty.IsNone && world.Date >= a.BusyUntil)
                    {
                        ArmyAi.Order(ref a, ArmyOrder.Move, r.Home, ArmyId.None);
                    }

                    return false;
            }
        }

        private static bool IsPlayer(World world, CharacterId id) => world.Characters.Contains(id) && (world.Characters.Get(id).Flags & CharacterFlags.Player) != 0;

        private void BeginPillage(World world, ref RaidRow r, ref ArmyRow a)
        {
            RaidIntentRules ir = Atk.Intent(r.Intent);
            r.Phase = RaidPhase.Pillaging;
            r.CountyLoot = LootFor(world, r, a.Men, r.Target);
            r.LootHere = Fx.Zero;
            r.PillageDays = Math.Max(1, ir.Days);
            r.PillageDone = 0;
            ArmyAi.Order(ref a, ArmyOrder.None, CountyId.None, ArmyId.None);
            a.State = ArmyState.Idle;
            if (r.Stage != AlertStage.Pillaging)
            {
                r.Stage = AlertStage.Pillaging;
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.RaidPillageBegan, WarId.None, r.Target, r.Raider, AttackQueries.Victim(world, r), r.CountyLoot));
            AiRaiderAsksSilver(world, r);
        }

        /// <summary>
        /// Loot of a county (16 §2.2.1, 11 §7.4): <c>min(3 × доход × (1 − 0,2·U) × М_монастыря × М_повтора × М_намерения ×
        /// М_защиты; ёмкость − добыча)</c>. М_монастыря = 1,25 + 0,05 × уровень монастыря (when the county has one);
        /// М_защиты = 0,85 when a neighbouring county of the same realm has a burh of U ≥ 2.
        /// </summary>
        public Fx LootFor(World world, in RaidRow r, int men, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarExtState e = world.Wars.Ext;
            Fx income = EconomyMath.CountyIncome(world, Bal, county);
            Fx u = AttackQueries.FortU(world, _rules, county);
            Fx loot = income * _x.RaidLootMonths * Fx.Max(Fx.Zero, Fx.One - (_x.RaidFortFactor * u));
            loot *= MonasteryFactor(world, county);
            for (int i = 0; i < e.RaidedLately.Count; i++)
            {
                if (e.RaidedLately[i].Value == county.Index)
                {
                    loot *= _x.RaidRepeatMultiplier;
                    break;
                }
            }

            loot *= Atk.Intent(r.Intent).Loot;
            if (BurhNearby(world, county))
            {
                loot *= Atk.BurhProtection;
            }

            return Fx.Max(Fx.Zero, Fx.Min(loot, (_x.RaidCapacityPerMan * men) - r.Loot));
        }

        private Fx MonasteryFactor(World world, CountyId county)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            int best = -1;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId h = c.GetHolding(s);
                if (world.Holdings.Contains(h) && world.Holdings.Get(h).Kind == HoldingKind.Temple)
                {
                    best = Math.Max(best, world.Holdings.Get(h).Level);
                }
            }

            return best < 0 ? Fx.One : _x.RaidMonasteryMultiplier + (Atk.MonasteryPerLevel * best);
        }

        // A burh of U ≥ 2 next door in the same realm sends help (16 §2.2.1 «М_защиты»).
        private bool BurhNearby(World world, CountyId county)
        {
            if (world.Adjacency == null)
            {
                return false;
            }

            CharacterId h = WarQueries.CountyHolder(world, county);
            if (h.IsNone)
            {
                return false;
            }

            CharacterId top = WarQueries.TopLiege(world, h);
            ReadOnlySpan<MK.Sim.Map.CountyLink> links = world.Adjacency.Neighbours(county);
            for (int i = 0; i < links.Length; i++)
            {
                CountyId n = links[i].To;
                if (links[i].Kind != MK.Sim.Map.LinkKind.Land || !world.Counties.Contains(n))
                {
                    continue;
                }

                CharacterId nh = WarQueries.CountyHolder(world, n);
                if (!nh.IsNone && WarQueries.TopLiege(world, nh) == top && AttackQueries.FortU(world, _rules, n) >= Atk.BurhProtectionU)
                {
                    return true;
                }
            }

            return false;
        }

        // The county is left: the loot taken there goes into the baggage (less the flight loss), the damage is done in
        // proportion to the days of pillage.
        private void FinishCounty(World world, ref RaidRow r, bool fled)
        {
            WarExtState e = world.Wars.Ext;
            CountyId c = r.Target;
            Fx taken = fled ? r.LootHere * (Fx.One - Atk.FleeLoss) : r.LootHere;
            r.Loot += taken;
            Fx f = r.PillageDays <= 0 ? Fx.One : Fx.FromRatio(Math.Min(r.PillageDone, r.PillageDays), r.PillageDays);
            r.Done++;
            r.LootHere = Fx.Zero;
            r.CountyLoot = Fx.Zero;
            CharacterId victim = AttackQueries.Victim(world, r);
            if (f > Fx.Zero && world.Counties.Contains(c))
            {
                RaidIntentRules ir = Atk.Intent(r.Intent);
                bool burh = AttackQueries.FortU(world, _rules, c) >= Atk.BurhProtectionU;
                Fx devLoss = Fx.FromInt(ir.Development) * f * (burh ? Fx.Half : Fx.One);
                int dev = devLoss.FloorToInt();
                int ctl = (Fx.FromInt(_x.RaidControlLoss + ir.Control) * f).FloorToInt();
                ref CountyRow row = ref world.Counties.Get(c);
                int before = row.Development;
                row.Development = (byte)Math.Max(0, row.Development - dev);
                row.Control = (byte)Math.Max(0, row.Control - ctl);
                e.RaidedLately.Add(new OpinionMod(r.Raider, CharacterId.None, c.Index, world.Date.AddYears(_x.RaidRepeatYears)));
                if (!victim.IsNone && WarQueries.IsLiving(world, victim))
                {
                    e.Opinions.Add(new OpinionMod(victim, r.Raider, _x.RaidVictimOpinion, world.Date.AddYears(_x.RaidVictimOpinionYears)));
                    e.Grievances.Add(new Grievance(victim, r.Raider, world.Date.AddYears(_x.RetaliationYears)));
                }

                AddAlarm(world, r.Raider, _x.AlarmPerRaid);
                Burn(world, c, r.Raider, ir, before - row.Development);
                if (r.Intent == RaidIntent.Captives)
                {
                    TakeCaptives(world, r, c, ir.Captives * f);
                }
                else if (r.Intent == RaidIntent.SeekLand)
                {
                    e.Attack.Eyed.Add(new OpinionMod(r.Raider, CharacterId.None, c.Index, world.Date.AddYears(ir.EyedYears)));
                }
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.RaidPillaged, WarId.None, c, r.Raider, victim, taken));
        }

        // «Гарь» (16 §2.2.1): the county shows burnt, then ashes, its works stall.
        private void Burn(World world, CountyId c, CharacterId raider, RaidIntentRules ir, int devLost)
        {
            List<BurntRow> burnt = world.Wars.Ext.Attack.Burnt;
            for (int i = burnt.Count - 1; i >= 0; i--)
            {
                if (burnt[i].County == c)
                {
                    burnt.RemoveAt(i);
                }
            }

            burnt.Add(new BurntRow(c, raider, world.Date, world.Date.AddYears(Atk.BurntYears + Atk.AshesYears), world.Date.AddDays(ir.StallDays), devLost));
        }

        // «Полон»: the holder of the county may be carried off (when not the realm's ruler).
        private void TakeCaptives(World world, in RaidRow r, CountyId c, Fx chance)
        {
            CharacterId h = WarQueries.CountyHolder(world, c);
            if (h.IsNone || !WarQueries.IsLiving(world, h) || WarQueries.TopLiege(world, h) == h || world.Wars.PrisonerIndex(h) >= 0
                || (world.Characters.Get(h).Flags & CharacterFlags.Player) != 0)
            {
                return;
            }

            Rng rng = Rng.For(world.Seed, StreamCaptives, world.Date.Days.ToUlong(), r.Army.Packed, c.Packed);
            if (rng.Chance(chance))
            {
                Battles.Capture(world, _rules, WarId.None, h, r.Raider);
            }
        }

        // The next county to pillage, or home: by capacity, the targets limit, cut-off ships and the forage reach.
        private void NextOrHome(World world, ref RaidRow r)
        {
            ref ArmyRow a = ref world.Armies.Get(r.Army);
            CountyId next = CountyId.None;
            if (r.Done < _x.RaidMaxTargets && r.Loot < _x.RaidCapacityPerMan * a.Men && !r.Cut)
            {
                next = NextTarget(world, r, a.Location);
            }

            if (next.IsNone)
            {
                r.Phase = RaidPhase.Home;
                ArmyAi.Order(ref a, ArmyOrder.Move, r.Home, ArmyId.None);
            }
            else
            {
                r.Phase = RaidPhase.Out;
                r.Target = next;
                ArmyAi.Order(ref a, ArmyOrder.Move, next, ArmyId.None);
            }

            if (a.State != ArmyState.Retreating)
            {
                a.State = ArmyState.Idle;
            }
        }

        private CountyId NextTarget(World world, in RaidRow r, CountyId from)
        {
            if (world.Adjacency == null)
            {
                return CountyId.None;
            }

            _pf.Run(world.Adjacency, _rules.Travel, from);
            CountyId best = CountyId.None;
            Fx bestD = Fx.MaxValue;
            Fx reach = r.Forage ? Atk.ForageReachDays : _x.RaidMaxTravelDays / 2;
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (h.IsNone || c == from || WarQueries.InRealmOf(world, h, r.Raider) || !_pf.Reachable(c) || _pf.Distance(c) > reach
                    || WarQueries.FortLevel(world, _rules, c) >= _x.RaidImmuneFort || world.Wars.HasTruce(r.Raider, WarQueries.TopLiege(world, h), world.Date)
                    || RecentlyRaided(world, c) || HostSpares(world, r.Raider, h))
                {
                    continue;
                }

                if (_pf.Distance(c) < bestD)
                {
                    bestD = _pf.Distance(c);
                    best = c;
                }
            }

            return best;
        }

        private static bool RecentlyRaided(World world, CountyId c)
        {
            List<BurntRow> burnt = world.Wars.Ext.Attack.Burnt;
            for (int i = 0; i < burnt.Count; i++)
            {
                if (burnt[i].County == c && world.Date < burnt[i].Since.AddYears(1))
                {
                    return true;
                }
            }

            return false;
        }

        private void Deliver(World world, in RaidRow r)
        {
            if (r.Loot <= Fx.Zero)
            {
                return;
            }

            Treasury.Earn(world, r.Raider, GoldFlow.RaidLoot, r.Loot);
            ref RulerRow rr = ref world.EnsureRuler(r.Raider);
            Fx md = Fx.Max(Fx.One, rr.Md12);
            int tens = (r.Loot / md * 10).FloorToInt();
            Fx prestige = Fx.Min(_x.RaidPrestigeCap, _x.RaidPrestigePer10 * tens * TierOf(world, r.Raider));
            rr.Prestige += prestige;
        }

        // AI raiders leave early when a hostile army they would likely lose to stands next door (16 §2.2.1).
        private bool Threatened(World world, in RaidRow r)
        {
            ref ArmyRow a = ref world.Armies.Get(r.Army);
            if (world.Adjacency == null)
            {
                return false;
            }

            Span<int> own = stackalloc int[UnitClass.Count];
            Span<int> enemy = stackalloc int[UnitClass.Count];
            Span<int> tmp = stackalloc int[UnitClass.Count];
            Battles.UnitsOf(a, own);
            ReadOnlySpan<MK.Sim.Map.CountyLink> links = world.Adjacency.Neighbours(a.Location);
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow b = ref world.Armies.Get(id);
                if (b.Men <= 0 || !AttackQueries.RaidHostile(world, r, b))
                {
                    continue;
                }

                bool near = b.Location == a.Location;
                for (int i = 0; i < links.Length && !near; i++)
                {
                    near = links[i].To == b.Location;
                }

                if (!near)
                {
                    continue;
                }

                Battles.UnitsOf(b, tmp);
                for (int u = 0; u < UnitClass.Count; u++)
                {
                    enemy[u] += tmp[u];
                }
            }

            int men = 0;
            for (int u = 0; u < UnitClass.Count; u++)
            {
                men += enemy[u];
            }

            if (men == 0)
            {
                return false;
            }

            Fx pa = WarMath.Power(_rules, own, enemy, 0);
            Fx pd = WarMath.Power(_rules, enemy, own, 0);
            Fx chance = WarMath.WinChance(WarMath.Ratio(_rules, pa, -Atk.ScatterPenalty, pd, 0));
            return chance <= Atk.ThreatMaxChance;
        }

        /// <summary>The alert ladder (16 §2.6.1, АП13): Слух at ≤ 3 steps from the victim's realm, Замечены at ≤ 1, Грабят in a pillage.</summary>
        private void UpdateStage(World world, ref RaidRow r)
        {
            AlertStage s;
            if (r.Phase == RaidPhase.Pillaging || r.Phase == RaidPhase.Packing)
            {
                s = AlertStage.Pillaging;
            }
            else if (r.Phase == RaidPhase.Home)
            {
                s = AlertStage.None;
            }
            else
            {
                CharacterId victim = AttackQueries.Victim(world, r);
                int d = victim.IsNone ? int.MaxValue : HopsToRealm(world, world.Armies.Get(r.Army).Location, victim, Atk.RumorSteps);
                s = d <= Atk.SpottedSteps ? AlertStage.Spotted : d <= Atk.RumorSteps ? AlertStage.Rumor : AlertStage.None;
                if (s == AlertStage.Spotted && world.Date - r.Began < Atk.RumorDays)
                {
                    s = AlertStage.Rumor;
                }
            }

            if (s > r.Stage && s != AlertStage.Pillaging)
            {
                WarEventKind k = s == AlertStage.Spotted ? WarEventKind.RaidSpotted : WarEventKind.RaidRumor;
                world.Wars.Log.Add(new WarEvent(world.Date, k, WarId.None, world.Armies.Get(r.Army).Location, r.Raider, AttackQueries.Victim(world, r), Fx.FromInt(world.Armies.Get(r.Army).Men)));
                if (s == AlertStage.Spotted)
                {
                    AiAnswerRaid(world, r);
                }
            }

            r.Stage = s;
        }

        /// <summary>Steps (links) from <paramref name="from"/> to the nearest county of <paramref name="ruler"/>'s realm, up to <paramref name="max"/>; int.MaxValue beyond.</summary>
        public int HopsToRealm(World world, CountyId from, CharacterId ruler, int max)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Adjacency == null || !world.Counties.Contains(from))
            {
                return int.MaxValue;
            }

            if (_hopDepth.Length < world.Counties.SlotCount)
            {
                _hopDepth = new int[world.Counties.SlotCount];
            }

            _hops.Clear();
            _hops.Add(from);
            _hopDepth[from.Index] = 0;
            int result = int.MaxValue;
            for (int k = 0; k < _hops.Count; k++)
            {
                CountyId c = _hops[k];
                int d = _hopDepth[c.Index];
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (!h.IsNone && WarQueries.TopLiege(world, h) == ruler)
                {
                    result = d;
                    break;
                }

                if (d >= max)
                {
                    continue;
                }

                ReadOnlySpan<MK.Sim.Map.CountyLink> links = world.Adjacency.Neighbours(c);
                for (int i = 0; i < links.Length; i++)
                {
                    CountyId n = links[i].To;
                    if (world.Counties.Contains(n) && !_hops.Contains(n))
                    {
                        _hopDepth[n.Index] = d + 1;
                        _hops.Add(n);
                    }
                }
            }

            return result;
        }

        // Ships (16 §2.2.3): cut off when no unblocked reach leads from where they lie to a mouth; lost after AbandonDays.
        private void TrackShips(World world, ref RaidRow r)
        {
            if (!r.Ships || r.Walking)
            {
                return;
            }

            bool free = ShipsFree(world, r.ShipCounty, r.Raider);
            if (free)
            {
                r.CutSince = default;
                return;
            }

            if (!r.Cut)
            {
                r.CutSince = world.Date;
                return;
            }

            if (world.Date.Days - r.CutSince.Days < Atk.AbandonDays)
            {
                return;
            }

            CharacterId blocker = BlockerNear(world, r.ShipCounty);
            r.Ships = false;
            r.Walking = true;
            r.CutSince = default;
            if (!blocker.IsNone && WarQueries.IsLiving(world, blocker))
            {
                world.EnsureRuler(blocker).Prestige += Atk.AbandonPrestige;
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.ShipsLost, WarId.None, r.ShipCounty, r.Raider, blocker, Atk.AbandonPrestige));
        }

        private CharacterId BlockerNear(World world, CountyId c)
        {
            List<RiverBlockRow> blocks = world.Wars.Ext.Attack.Blocks;
            CharacterId best = CharacterId.None;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (world.Armies.Contains(blocks[i].Army))
                {
                    CharacterId o = world.Armies.Get(blocks[i].Army).Owner;
                    if (blocks[i].County == c || best.IsNone)
                    {
                        best = o;
                    }
                }
            }

            if (best.IsNone)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                best = h.IsNone ? CharacterId.None : WarQueries.TopLiege(world, h);
            }

            return best;
        }

        /// <summary>
        /// Travel days of a raid's step (16 §2.2.2–2.2.3): × the intent's speed; along a reach with its ships ×1,5 (the ships
        /// follow); without ships ×0,7. Other armies keep <paramref name="days"/>.
        /// </summary>
        public Fx StepDays(World world, ArmyId army, CountyId from, CountyId to, Fx days, bool sea)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarExtState e = world.Wars.Ext;
            int i = e.RaidIndex(army);
            if (i < 0)
            {
                return days;
            }

            RaidRow r = e.Raids[i];
            Fx speed = Atk.Intent(r.Intent).Speed;
            if (r.Ships && !r.Walking && !r.Cut && r.ShipCounty == from && (sea || IsReach(world, from, to)))
            {
                speed *= sea ? Fx.One : Atk.RiverSpeed;
                r.ShipCounty = to;
            }
            else if (r.Walking)
            {
                speed *= Atk.WalkSpeed;
            }

            e.Raids[i] = r;
            return speed <= Fx.Zero ? days : days / speed;
        }

        /// <summary>
        /// A beaten side (16 §2.2.1): every beaten raid loses the loot of the county it was in and
        /// <see cref="AttackRules.WinnerLootShare"/> of its baggage to the winner, and turns home.
        /// </summary>
        public void OnBattleLost(World world, BattleSide loser, CharacterId winnerLead, WarId war)
        {
            if (world is null || loser is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(loser));
            }

            WarExtState e = world.Wars.Ext;
            if (e.Raids.Count == 0)
            {
                return;
            }

            for (int k = 0; k < loser.Armies.Count; k++)
            {
                int i = e.RaidIndex(loser.Armies[k]);
                if (i < 0)
                {
                    continue;
                }

                RaidRow r = e.Raids[i];
                Fx recovered = (r.Loot + r.LootHere) * Atk.WinnerLootShare;
                if ((r.Phase == RaidPhase.Pillaging || r.Phase == RaidPhase.Packing) && r.PillageDone > 0)
                {
                    // The damage done so far stays done; the county's loot is scattered.
                    r.LootHere = Fx.Zero;
                    FinishCounty(world, ref r, true);
                }

                r.Loot = r.Loot * (Fx.One - Atk.WinnerLootShare);
                r.LootHere = Fx.Zero;
                r.CountyLoot = Fx.Zero;
                r.Phase = RaidPhase.Home;
                e.Raids[i] = r;
                if (recovered > Fx.Zero && WarQueries.IsLiving(world, winnerLead))
                {
                    Treasury.Earn(world, winnerLead, GoldFlow.RaidLoot, recovered);
                }

                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.RaidIntercepted, war, r.Target, r.Raider, winnerLead, recovered));
            }
        }

        /// <summary>Where a beaten raid retreats: home.</summary>
        public CountyId RaidRefuge(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarExtState e = world.Wars.Ext;
            int i = e.RaidIndex(army);
            if (i < 0)
            {
                return CountyId.None;
            }

            RaidRow r = e.Raids[i];
            r.Phase = RaidPhase.Home;
            e.Raids[i] = r;
            return world.Counties.Contains(r.Home) ? r.Home : CountyId.None;
        }

        /// <summary>
        /// The intent an AI raider picks (16 §2.2.2): «Полон» when the target is held by a lord of tier ≥
        /// <see cref="AttackRules.CaptivesMinTier"/> under a king, «Разорение» against a realm it holds a grievance against,
        /// «Ищут землю» for the Great Army's house from <see cref="AttackRules.SeekLandFromYear"/>, else «Добыча».
        /// </summary>
        public RaidIntent ChooseIntent(World world, CharacterId raider, CountyId target)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId h = WarQueries.CountyHolder(world, target);
            CharacterId victim = h.IsNone ? CharacterId.None : WarQueries.TopLiege(world, h);
            if (Atk.HostEnabled && world.Date.Year >= Atk.SeekLandFromYear && IsHostHouse(world, raider))
            {
                return RaidIntent.SeekLand;
            }

            List<Grievance> g = world.Wars.Ext.Grievances;
            for (int i = 0; i < g.Count; i++)
            {
                if (g[i].Victim == raider && g[i].Raider == victim && g[i].Until > world.Date)
                {
                    return RaidIntent.Ravage;
                }
            }

            if (!h.IsNone && h != victim && TierOf(world, h) >= Atk.CaptivesMinTier)
            {
                return RaidIntent.Captives;
            }

            return RaidIntent.Plunder;
        }

        // Burnt rows, eyed counties and offers expire.
        private void AttackMonthly(World world)
        {
            AttackState s = world.Wars.Ext.Attack;
            for (int i = s.Burnt.Count - 1; i >= 0; i--)
            {
                if (s.Burnt[i].Until <= world.Date)
                {
                    s.Burnt.RemoveAt(i);
                }
            }

            for (int i = s.Eyed.Count - 1; i >= 0; i--)
            {
                if (s.Eyed[i].Until <= world.Date)
                {
                    s.Eyed.RemoveAt(i);
                }
            }

            for (int i = s.OfferCooldowns.Count - 1; i >= 0; i--)
            {
                if (s.OfferCooldowns[i].Until <= world.Date)
                {
                    s.OfferCooldowns.RemoveAt(i);
                }
            }

            BreakDanegeld(world);
            HostMonthly(world);
            AiBuyPeace(world);
        }
    }
}
