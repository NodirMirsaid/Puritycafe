using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// The Great Army (16 §2.8, «Великое войско»): in «Летопись» mode the independent head of the house of Ívarr
    /// (<see cref="AttackRules.HostLeaderDynasty"/>) leads a standing host of men-at-arms. Each campaign season it picks
    /// a realm to prey on — by the loot within reach, its strength against the realm's, and the weight of the historical
    /// winter camps (<see cref="AttackRules.Nodes"/>, ASC 866–880) — declares a war «Великое войско» (no land at stake),
    /// marches to the camp county, besieges it, and sends forage parties (raids) around it. The war ends like any war,
    /// or by «Мир с войском»: the outcome is never scripted, the nodes only weigh the choice.
    /// </summary>
    public sealed partial class WarExt
    {
        private const ulong StreamHost = 0x7761722D68730010UL;
        private readonly List<CountyId> _nodeCounties = new List<CountyId>();
        private ulong _nodeGraph;

        /// <summary>True when the Great Army acts in this world (enabled, and in «Летопись» mode when so configured).</summary>
        public bool HostActive(World world) => world != null && Atk.HostEnabled && (!Atk.HostChronicleOnly || world.Wars.ChronicleMode);

        /// <summary>True when <paramref name="id"/> leads the Great Army now.</summary>
        public bool IsHostLeader(World world, CharacterId id) => HostActive(world) && !id.IsNone && world.Wars.Ext.Attack.Host.Leader == id;

        /// <summary>
        /// True when <paramref name="id"/> fights for the Great Army: its leader now or a man of its house (21 «Завязка»: a battle
        /// «against the Great Army» is a battle against any of them).
        /// </summary>
        public bool IsOfHost(World world, CharacterId id) => HostActive(world) && !id.IsNone && (world.Wars.Ext.Attack.Host.Leader == id || IsHostHouse(world, id));

        // A member of the host's dynasty (by the content key of the dynasty of its house).
        private bool IsHostHouse(World world, CharacterId id)
        {
            if (!world.Characters.Contains(id) || string.IsNullOrEmpty(Atk.HostLeaderDynasty))
            {
                return false;
            }

            HouseId house = world.Characters.Get(id).House;
            if (house.IsNone || !world.Houses.Contains(house))
            {
                return false;
            }

            DynastyId d = world.Houses.Get(house).Dynasty;
            return world.Dynasties.Contains(d) && world.Dynasties.Get(d).ContentKey == KeyHash(Atk.HostLeaderDynasty);
        }

        /// <summary>
        /// The leader of the host: a living, free member of the host's dynasty under no liege — the host is a landless army,
        /// so a leader who lost his lands still leads it (16 §2.8). Rulers first (by tier), then by martial; ties: lower id.
        /// </summary>
        public CharacterId FindHostLeader(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            // 19 §4.6: the schedule of the chronicle first (the first living and free leader of the current step).
            CharacterId scheduled = ScheduledLeader(world);
            if (!scheduled.IsNone)
            {
                return scheduled;
            }

            CharacterId best = CharacterId.None;
            int bestScore = -1;
            foreach (CharacterId id in world.Characters)
            {
                if (!WarQueries.IsLiving(world, id) || !world.Characters.Get(id).Liege.IsNone || !IsHostHouse(world, id) || IsPlayer(world, id)
                    || world.Wars.PrisonerIndex(id) >= 0 || !WarQueries.IsFitForWar(world, id, 16) || IsGone(world, id))
                {
                    continue;
                }

                int tier = world.Indexes.TitlesOf(world, id).Length > 0 ? TierOf(world, id) : 0;
                int score = (tier * 100) + world.Characters.Get(id).Martial;
                if (score > bestScore || (score == bestScore && id.Index < best.Index))
                {
                    best = id;
                    bestScore = score;
                }
            }

            return best;
        }

        private void HostMonthly(World world)
        {
            if (!HostActive(world) || world.Adjacency == null)
            {
                return;
            }

            AttackState s = world.Wars.Ext.Attack;
            CharacterId leader = FindHostLeader(world);
            if (leader != s.Host.Leader && !leader.IsNone && !s.Host.Leader.IsNone && s.Host.Formed && world.Armies.Contains(s.Host.Army) && Atk.HostLeaders.Count > 0)
            {
                // 19 §4.6: the host passes to the next leader of the schedule whole — army, foragers and war.
                TransferHost(world, s.Host.Leader, leader);
            }
            else if (leader != s.Host.Leader)
            {
                if (s.Host.Formed && world.Armies.Contains(s.Host.Army))
                {
                    // 23 §6.3 п. 2 и 4: a host left without its leader (captured, dead, gone — and nobody to take it whole)
                    // scatters. That is a loss like a rout: it rests great_host.rest_days and gathers with
                    // great_host.return_share of its men — the next leader never gets the whole host at once and for nothing.
                    Mobilization.Disband(world, s.Host.Army);
                    HostLost(world);
                }

                // 23 §6.3 п. 4: the days of the host pass to the new leader like its camp — the rest after a rout goes on,
                // and the cards of the schedule that came once do not come again.
                HostRow was = s.Host;
                s.Host = default;
                s.Host.Leader = leader;
                s.Host.Camp = was.Camp;
                s.Host.MarchOn = was.MarchOn;
                s.Host.ReturnsOn = was.ReturnsOn;
                s.Host.CardStep = was.CardStep;
            }

            if (leader.IsNone)
            {
                return;
            }

            bool atWar = !s.Host.War.IsNone && world.Wars.Wars.Contains(s.Host.War);
            HostLost(world);
            if (!s.Host.Formed)
            {
                if (atWar)
                {
                    // The host is broken: it gives up the war (the defender wins) and gathers anew (16 §2.8).
                    WarDiplomacy.MakePeace(world, Bal, _rules, s.Host.War, WarOutcome.DefenderWon);
                    s.Host.War = WarId.None;
                    atWar = false;
                }

                // 23 §6.3 п. 2: a routed host is not on the map until its day.
                if (world.Date >= s.Host.ReturnsOn)
                {
                    FormHost(world, leader);
                }
            }

            if (atWar)
            {
                DriveHost(world);
                return;
            }

            s.Host.War = WarId.None;
            s.Host.Target = CharacterId.None;
            Replenish(world);
            bool winter = !InSeason(world) && SpareWinter(world);
            if ((InSeason(world) || winter) && s.Host.Formed && world.Armies.Contains(s.Host.Army) && Fx.FromInt(world.Armies.Get(s.Host.Army).Men) >= Atk.HostMinStrength * HostFullMen())
            {
                ChooseHostTarget(world, winter);
            }
        }

        // The army of the host is no more (23 §6.3 п. 2): the host is routed — it rests great_host.rest_days days.
        private void HostLost(World world)
        {
            AttackState s = world.Wars.Ext.Attack;
            if (!s.Host.Formed || world.Armies.Contains(s.Host.Army))
            {
                return;
            }

            s.Host.Formed = false;
            s.Host.Army = ArmyId.None;
            s.Host.MarchOn = default;
            if (Atk.HostRestDays > 0)
            {
                s.Host.ReturnsOn = world.Date.AddDays(Atk.HostRestDays);
            }
        }

        /// <summary>
        /// The days of the host, checked every day (23 §6.3): on <see cref="HostRow.MarchOn"/> it leaves its camp — the order
        /// is given that very day, not at the next monthly step; on <see cref="HostRow.ReturnsOn"/> a routed host is back.
        /// </summary>
        public void HostDaily(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            AttackState s = world.Wars.Ext.Attack;
            if (s.Host.MarchOn.Days <= 0 && s.Host.ReturnsOn.Days <= 0)
            {
                return;
            }

            if (!HostActive(world) || world.Adjacency == null)
            {
                return;
            }

            if (s.Host.MarchOn == world.Date && HostCampaigning(world))
            {
                DriveHost(world);
            }

            if (!s.Host.Formed && s.Host.ReturnsOn == world.Date && WarQueries.IsLiving(world, s.Host.Leader) && s.Host.Leader == FindHostLeader(world)
                && (s.Host.War.IsNone || !world.Wars.Wars.Contains(s.Host.War)))
            {
                FormHost(world, s.Host.Leader);
            }
        }

        private int HostFullMen()
        {
            int n = 0;
            for (int k = 0; k < Atk.HostComposition.Length; k++)
            {
                n += Atk.HostComposition[k];
            }

            return n;
        }

        private bool InSeason(World world) => world.Date.Month >= Atk.SeasonFrom && world.Date.Month <= Atk.SeasonUntil;

        private void FormHost(World world, CharacterId leader)
        {
            CountyId cap = WarQueries.Capital(world, leader);
            if (!world.Counties.Contains(cap))
            {
                // A landless leader gathers the host at its last camp.
                cap = world.Wars.Ext.Attack.Host.Camp;
            }

            FormHostAt(world, leader, cap);
        }

        private void FormHostAt(World world, CharacterId leader, CountyId cap)
        {

            if (!world.Counties.Contains(cap))
            {
                return;
            }

            var row = new ArmyRow
            {
                Owner = leader,
                Commander = WarQueries.IsFitForWar(world, leader, 0) && !Mobilization.IsCommanding(world, leader) ? leader : CharacterId.None,
                Location = cap,
                State = ArmyState.Idle,
                Supply = Fx16.One,
                ArrivedOn = world.Date,
                ReadyOn = world.Date,
                BusyUntil = world.Date,
                WaypointIndex = 4,
            };
            // 23 §6.3 п. 2: a host back from a rout gathers with great_host.return_share of the men of its composition.
            AttackState s = world.Wars.Ext.Attack;
            Fx share = s.Host.ReturnsOn.Days > 0 ? Atk.HostReturnShare : Fx.One;
            for (int k = 0; k < 6 && k < Atk.HostComposition.Length; k++)
            {
                row.SetRegimentMen((RegimentKind)k, (share * Atk.HostComposition[k]).FloorToInt());
            }

            row.RecountMen();
            if (row.Men <= 0)
            {
                return;
            }

            bool cards = _rules.Catalog.Enabled && Atk.HostCards.Count > 0;
            if (cards)
            {
                row.LevyMen = 0;
                for (int k = 0; k < 6; k++)
                {
                    row.SetRegimentMen((RegimentKind)k, 0);
                }

                row.RecountMen();
            }

            s.Host.Army = world.Armies.Create(row);
            s.Host.Formed = true;
            s.Host.Camp = cap;
            s.Host.ReturnsOn = default;
            s.Host.MarchOn = default;
            if (cards)
            {
                AddHostCards(world, s.Host.Army, Atk.HostCards, share);
                s.Host.Step = 0;
                HostSchedule(world);
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Raised, WarId.None, cap, leader, CharacterId.None, Fx.FromInt(world.Armies.Get(s.Host.Army).Men)));
        }

        // Between wars the host refills towards its composition (new crews from the north).
        private void Replenish(World world)
        {
            AttackState s = world.Wars.Ext.Attack;
            if (!s.Host.Formed || !world.Armies.Contains(s.Host.Army))
            {
                return;
            }

            ref ArmyRow a = ref world.Armies.Get(s.Host.Army);
            for (int k = 0; k < 6 && k < Atk.HostComposition.Length; k++)
            {
                int full = Atk.HostComposition[k];
                int have = a.GetRegimentMen((RegimentKind)k);
                if (have < full)
                {
                    int add = Math.Max(1, (Atk.HostReplenish * full).FloorToInt());
                    a.SetRegimentMen((RegimentKind)k, Math.Min(full, have + add));
                }
            }

            a.RecountMen();
        }

        private void EnsureNodes(World world)
        {
            ulong check = (ulong)world.Counties.Count + 7;
            if (_nodeGraph == check && _nodeCounties.Count == Atk.Nodes.Count)
            {
                return;
            }

            _nodeGraph = check;
            _nodeCounties.Clear();
            for (int i = 0; i < Atk.Nodes.Count; i++)
            {
                _nodeCounties.Add(Rivers.Resolve(world, Atk.Nodes[i].County));
            }
        }

        /// <summary>
        /// Weight of the historical camps of a realm this year (16 §2.8.2): <see cref="AttackRules.NodeWeight"/> while a camp of
        /// the realm is in its years, fading to 1 over <see cref="AttackRules.NodeWindowYears"/> years after; 1 otherwise. The
        /// camp county itself is returned (none when no node of the realm weighs).
        /// </summary>
        public Fx NodeWeightOf(World world, CharacterId realm, out CountyId camp)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            EnsureNodes(world);
            camp = CountyId.None;
            Fx best = Fx.One;
            int year = world.Date.Year;
            for (int i = 0; i < Atk.Nodes.Count; i++)
            {
                HostNode n = Atk.Nodes[i];
                CountyId c = _nodeCounties[i];
                if (c.IsNone)
                {
                    continue;
                }

                CharacterId h = WarQueries.CountyHolder(world, c);
                if (h.IsNone || WarQueries.TopLiege(world, h) != realm)
                {
                    continue;
                }

                Fx w;
                if (year >= n.From && year <= n.Until)
                {
                    // play/fix [ИГРА]: in the last year of a camp of several years the host is already leaving it — half the
                    // extra weight, so the next camp of the chronicle (Тетфорд 869–870 → Рединг 870–871) draws it on.
                    w = year == n.Until && n.From < n.Until ? Fx.One + ((Atk.NodeWeight - Fx.One) * Fx.Half) : Atk.NodeWeight;
                }
                else if (year > n.Until && year <= n.Until + Atk.NodeWindowYears)
                {
                    Fx fade = Fx.One - Fx.FromRatio(year - n.Until, Atk.NodeWindowYears + 1);
                    w = Fx.One + ((Atk.NodeWeight - Fx.One) * fade);
                }
                else
                {
                    continue;
                }

                if (w > best)
                {
                    best = w;
                    camp = c;
                }
            }

            return best;
        }

        private bool DiscountedRealm(World world, CharacterId leader, CharacterId realm)
        {
            return PaidBefore(world, world.Wars.Ext.Attack.BoughtPeace, realm, leader) >= Atk.PeacesBeforeDiscount;
        }

        // play/fix [ИГРА] (ASC 876 [A]: the host swore peace and broke it): in the Chronicle a war truce does not hold against
        // the realm whose camp of the chronicle begins this year; peace bought with silver (Danegeld, «Мир с войском») still does.
        private bool CampBreaksTruce(World world, CharacterId leader, CharacterId realm)
        {
            if (!world.Wars.ChronicleMode)
            {
                return false;
            }

            List<DanegeldRecord> bought = world.Wars.Ext.Attack.BoughtPeace;
            for (int i = 0; i < bought.Count; i++)
            {
                if (bought[i].Payer == realm && bought[i].Raider == leader && bought[i].Until > world.Date)
                {
                    return false;
                }
            }

            List<DanegeldRecord> paid = world.Wars.Ext.Danegeld;
            for (int i = 0; i < paid.Count; i++)
            {
                if (paid[i].Payer == realm && paid[i].Raider == leader && paid[i].Until > world.Date)
                {
                    return false;
                }
            }

            EnsureNodes(world);
            int year = world.Date.Year;
            for (int i = 0; i < Atk.Nodes.Count; i++)
            {
                CountyId c = _nodeCounties[i];
                if (Atk.Nodes[i].From != year || c.IsNone)
                {
                    continue;
                }

                CharacterId h = WarQueries.CountyHolder(world, c);
                if (!h.IsNone && WarQueries.TopLiege(world, h) == realm)
                {
                    return true;
                }
            }

            return false;
        }

        // The prey of the season (16 §2.8.2 [ИГРА]): Σ loot within reach × S_h / (S_h + S_t) × the camps' weight × ±10 %.
        private void ChooseHostTarget(World world, bool onlySpared)
        {
            AttackState s = world.Wars.Ext.Attack;
            CharacterId leader = s.Host.Leader;
            ref ArmyRow a = ref world.Armies.Get(s.Host.Army);
            int hostMen = a.Men + Mobilization.FullStrength(world, Bal, _rules, leader);
            _pf.Run(world.Adjacency, _rules.Travel, a.Location);
            Leaders(world);
            CharacterId best = CharacterId.None;
            CountyId bestCamp = CountyId.None;
            Fx bestValue = Fx.Zero;
            for (int i = 0; i < _leaders.Count; i++)
            {
                CharacterId t = _leaders[i];
                if (t == leader || WarQueries.InRealmOf(world, t, leader) || (world.Wars.HasTruce(leader, t, world.Date) && !CampBreaksTruce(world, leader, t)))
                {
                    continue;
                }

                if (onlySpared && !IsSpareRealm(world, t))
                {
                    continue;
                }

                Fx loot = Fx.Zero;
                CountyId richest = CountyId.None;
                Fx richestLoot = Fx.Zero;
                foreach (CountyId c in world.Counties)
                {
                    CharacterId h = WarQueries.CountyHolder(world, c);
                    if (h.IsNone || WarQueries.TopLiege(world, h) != t || !_pf.Reachable(c) || _pf.Distance(c) > Atk.HostReachDays)
                    {
                        continue;
                    }

                    Fx l = Fx.Max(Fx.Zero, EconomyMath.CountyIncome(world, Bal, c)) * _x.RaidLootMonths;
                    loot += l / (Fx.One + (_pf.Distance(c) / Atk.HostDistanceDays));
                    if (l > richestLoot)
                    {
                        richestLoot = l;
                        richest = c;
                    }
                }

                if (loot <= Fx.Zero)
                {
                    continue;
                }

                int theirs = Mobilization.FullStrength(world, Bal, _rules, t);
                Fx odds = Fx.FromRatio(hostMen, Math.Max(1, hostMen + theirs));
                Fx weight = NodeWeightOf(world, t, out CountyId camp);
                if (Spared(world, leader, t))
                {
                    // 19 §4.6 «окно цели»: in the Chronicle the spared realm is no prey before its day; in free play it weighs less.
                    if (world.Wars.ChronicleMode)
                    {
                        continue;
                    }

                    weight *= Atk.HostSpareWeight;
                }

                Rng rng = Rng.For(world.Seed, StreamHost, world.Date.Days.ToUlong(), t.Packed);
                Fx jitter = Fx.FromRatio(9, 10) + (rng.NextFx01() * Fx.FromRatio(2, 10));
                Fx value = loot * odds * weight * jitter;
                if (DiscountedRealm(world, leader, t))
                {
                    // A realm that bought peace three times is worth half for the discount years ([ИГРА]).
                    value *= Fx.Half;
                }

                if (value > bestValue || (value == bestValue && !best.IsNone && t.Index < best.Index))
                {
                    bestValue = value;
                    best = t;
                    bestCamp = camp.IsNone || !_pf.Reachable(camp) ? richest : camp;
                }
            }

            if (best.IsNone || bestCamp.IsNone)
            {
                return;
            }

            StartCampaign(world, best, bestCamp, bestValue);
        }

        private void StartCampaign(World world, CharacterId prey, CountyId camp, Fx value)
        {
            AttackState s = world.Wars.Ext.Attack;
            CharacterId leader = s.Host.Leader;
            TitleId title = world.Counties.Get(camp).Title;
            WarId war = WarDiplomacy.Declare(world, Bal, _rules, leader, CasusBelli.GreatHost, title, prey);
            ref WarRow w = ref world.Wars.Wars.Get(war);
            w.AttackerStrength += world.Armies.Get(s.Host.Army).Men;
            s.Host.War = war;
            s.Host.Target = prey;
            s.Host.Camp = camp;
            s.Host.Forages = 0;
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.HostTarget, war, camp, leader, prey, value));

            // 23 §6.3 п. 1: the host stands in its camp for great_host.march_after_days days — with no order and no
            // foragers; it can be attacked there and defends itself as any army (no «busy» days).
            s.Host.MarchOn = Atk.HostMarchAfterDays > 0 ? world.Date.AddDays(Atk.HostMarchAfterDays) : default;
            if (world.Date < s.Host.MarchOn)
            {
                ref ArmyRow a = ref world.Armies.Get(s.Host.Army);
                if (a.State != ArmyState.Retreating && a.State != ArmyState.Fighting)
                {
                    ArmyAi.Order(ref a, ArmyOrder.None, CountyId.None, ArmyId.None);
                    if (a.NextCounty.IsNone)
                    {
                        a.State = ArmyState.Idle;
                    }
                }

                return;
            }

            DriveHost(world);
        }

        /// <summary>The war of the Great Army against <paramref name="realm"/>, none when it has none now.</summary>
        public static WarId HostWarOn(World world, CharacterId realm)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarId war = world.Wars.Ext.Attack.Host.War;
            return !war.IsNone && !realm.IsNone && world.Wars.Wars.Contains(war) && world.Wars.Wars.Get(war).Defender == realm ? war : WarId.None;
        }

        /// <summary>
        /// Whether the Great Army stands in <paramref name="county"/> of <paramref name="realm"/> or can come there now: a Весть that
        /// tells of its camp (ASC 868 [A]: Nottingham) needs the camp in the game too. It is at war with the realm already, or it is
        /// formed, free of other wars and able to walk there.
        /// </summary>
        public bool HostCamps(World world, CharacterId realm, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!HostActive(world) || !WarQueries.IsLiving(world, realm) || world.Adjacency == null)
            {
                return false;
            }

            if (!HostWarOn(world, realm).IsNone)
            {
                return true;
            }

            HostRow h = world.Wars.Ext.Attack.Host;
            bool free = h.War.IsNone || !world.Wars.Wars.Contains(h.War);
            if (!free || !h.Formed || !world.Armies.Contains(h.Army) || !WarQueries.IsLiving(world, h.Leader) || !world.Counties.Contains(county)
                || !WarQueries.InRealmOf(world, WarQueries.CountyHolder(world, county), realm) || !world.Characters.Get(realm).Liege.IsNone || h.Leader == realm)
            {
                return false;
            }

            _pf.Run(world.Adjacency, _rules.Travel, world.Armies.Get(h.Army).Location);
            return _pf.Reachable(county);
        }

        /// <summary>
        /// Brings the Great Army to the camp of <see cref="HostCamps"/> when it has no war with the realm: the campaign of the
        /// chronicle opens on its own day, also when the men of the game made peace the year before (the host broke its word often).
        /// The outcome stays open. False when there was nothing to do.
        /// </summary>
        public bool OpenHostCamp(World world, CharacterId realm, CountyId county)
        {
            if (!HostCamps(world, realm, county) || !HostWarOn(world, realm).IsNone)
            {
                return false;
            }

            StartCampaign(world, realm, county, Fx.Zero);
            return true;
        }

        /// <summary>
        /// Вал стана (22 §3.2): the Great Army has stood in its camp in <paramref name="county"/> for <paramref name="days"/> days and
        /// more, without leaving it. The ground of the camp is its own: nobody else fights behind this wall.
        /// </summary>
        public static bool CampWalled(World world, CountyId county, int days)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            HostRow h = world.Wars.Ext.Attack.Host;
            if (!h.Formed || h.Camp != county || !world.Armies.Contains(h.Army))
            {
                return false;
            }

            ArmyRow a = world.Armies.Get(h.Army);
            return a.Location == county && a.ArrivedOn.Days > 0 && world.Date - a.ArrivedOn >= days;
        }

        // The host marches on its camp county and besieges it; once taken it winters there.
        private void DriveHost(World world)
        {
            AttackState s = world.Wars.Ext.Attack;
            if (!s.Host.Formed || !world.Armies.Contains(s.Host.Army) || s.Host.Camp.IsNone || world.Date < s.Host.MarchOn)
            {
                return;
            }

            ref ArmyRow a = ref world.Armies.Get(s.Host.Army);
            if (a.State == ArmyState.Retreating || a.State == ArmyState.Mustering || world.Date < a.BusyUntil)
            {
                return;
            }

            CountyWarRow cw = world.Wars.PeekCounty(s.Host.Camp.Index);
            bool taken = cw.OccupiedIn == s.Host.War && !cw.OccupiedIn.IsNone;
            if (taken)
            {
                if (a.Location == s.Host.Camp && a.Order != ArmyOrder.None)
                {
                    ArmyAi.Order(ref a, ArmyOrder.None, CountyId.None, ArmyId.None);
                    a.State = ArmyState.Idle;
                }
                else if (a.Location != s.Host.Camp && a.Order == ArmyOrder.None)
                {
                    ArmyAi.Order(ref a, ArmyOrder.Move, s.Host.Camp, ArmyId.None);
                }

                if (a.Location == s.Host.Camp && a.ArrivedOn.Days > 0 && world.Date.Days - a.ArrivedOn.Days < 31)
                {
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.HostCamp, s.Host.War, s.Host.Camp, s.Host.Leader, s.Host.Target, Fx.FromInt(a.Men)));
                }

                return;
            }

            if (a.Order != ArmyOrder.Siege || a.OrderCounty != s.Host.Camp)
            {
                ArmyAi.Order(ref a, ArmyOrder.Siege, s.Host.Camp, ArmyId.None);
            }
        }

        /// <summary>True when the host is at war in the campaign season (its daily step sends forage parties).</summary>
        public static bool HostCampaigning(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            HostRow h = world.Wars.Ext.Attack.Host;
            return h.Formed && !h.War.IsNone && world.Wars.Wars.Contains(h.War);
        }

        // Forage parties (16 §2.8.3): a share of the host raids the target realm around the camp.
        private void Forage(World world)
        {
            if (!HostActive(world) || world.Adjacency == null)
            {
                return;
            }

            AttackState s = world.Wars.Ext.Attack;
            WarExtState e = world.Wars.Ext;

            // 19 §4.6: out of season only the first party of a campaign, from the camp (ASC 871 [A]: the jarls rode out from
            // Reading to Englefield in the winter, four days after the host came).
            if (!InSeason(world) && (s.Host.Forages != 0 || !s.Host.Formed || !world.Armies.Contains(s.Host.Army) || world.Armies.Get(s.Host.Army).Location != s.Host.Camp))
            {
                return;
            }

            if (!s.Host.Formed || !world.Armies.Contains(s.Host.Army) || world.Date < s.Host.MarchOn)
            {
                return; // 23 §6.3 п. 1: no foragers before the host leaves its camp
            }

            for (int i = 0; i < e.Raids.Count; i++)
            {
                if (e.Raids[i].Forage)
                {
                    return;
                }
            }

            ref ArmyRow host = ref world.Armies.Get(s.Host.Army);
            if (host.State == ArmyState.Retreating || !host.NextCounty.IsNone || world.Date < host.BusyUntil)
            {
                return;
            }

            // The first party leaves as soon as the host stands at its camp; then ForageChance a month, drawn daily.
            bool first = s.Host.Forages == 0 && host.Location == s.Host.Camp;
            Rng rng = Rng.For(world.Seed, StreamHost, world.Date.Days.ToUlong(), 0xF0UL);
            if (!first && !rng.Chance(Atk.ForageChance / 30))
            {
                return;
            }

            int men = Math.Max(Atk.ForageMinMen, Math.Min(Atk.ForageMaxMen, (Atk.ForageShare * host.Men).FloorToInt()));
            if (host.Men - men < Atk.ForageMinMen)
            {
                return;
            }

            CountyId from = host.Location;
            CountyId target = ForageTarget(world, s.Host.Target, from);
            if (target.IsNone)
            {
                return;
            }

            var row = new ArmyRow
            {
                Owner = s.Host.Leader,
                Location = from,
                State = ArmyState.Idle,
                Supply = Fx16.One,
                ArrivedOn = world.Date,
                ReadyOn = world.Date,
                BusyUntil = world.Date,
                WaypointIndex = 4,
            };
            int taken = 0;
            int hostMen = host.Men;
            for (int k = 0; k < 6; k++)
            {
                int have = host.GetRegimentMen((RegimentKind)k);
                int take = k == 5 ? 0 : (int)((long)have * men / Math.Max(1, hostMen));
                host.SetRegimentMen((RegimentKind)k, have - take);
                row.SetRegimentMen((RegimentKind)k, take);
                taken += take;
            }

            host.RecountMen();
            row.RecountMen();
            if (taken <= 0)
            {
                return;
            }

            ArmyAi.Order(ref row, ArmyOrder.Move, target, ArmyId.None);
            ArmyId id = world.Armies.Create(row);
            e.Raids.Add(new RaidRow
            {
                Army = id,
                Raider = s.Host.Leader,
                Target = target,
                Home = from,
                Phase = RaidPhase.Out,
                Began = world.Date,
                Intent = ChooseIntent(world, s.Host.Leader, target),
                Forage = true,
            });
            s.Host.Forages++;
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.RaidStarted, s.Host.War, target, s.Host.Leader, s.Host.Target, Fx.FromInt(taken)));
        }

        private CountyId ForageTarget(World world, CharacterId realm, CountyId from)
        {
            _pf.Run(world.Adjacency, _rules.Travel, from);
            CountyId best = CountyId.None;
            Fx bestScore = Fx.Zero;
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (c == from || h.IsNone || WarQueries.TopLiege(world, h) != realm || !_pf.Reachable(c) || _pf.Distance(c) > Atk.ForageReachDays
                    || RecentlyRaided(world, c))
                {
                    continue;
                }

                Fx score = Fx.Max(Fx.Zero, EconomyMath.CountyIncome(world, Bal, c)) / (Fx.One + _pf.Distance(c));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            return best;
        }

        // A forage party home at the camp rejoins the host.
        private bool ReturnToHost(World world, in RaidRow r)
        {
            AttackState s = world.Wars.Ext.Attack;
            if (!s.Host.Formed || !world.Armies.Contains(s.Host.Army) || !world.Armies.Contains(r.Army) || s.Host.Army == r.Army)
            {
                return false;
            }

            ref ArmyRow host = ref world.Armies.Get(s.Host.Army);
            if (host.Location != world.Armies.Get(r.Army).Location)
            {
                return false;
            }

            ArmyRow party = world.Armies.Get(r.Army);
            for (int k = 0; k < 6; k++)
            {
                host.SetRegimentMen((RegimentKind)k, host.GetRegimentMen((RegimentKind)k) + party.GetRegimentMen((RegimentKind)k));
            }

            host.LevyMen += party.LevyMen;
            host.RecountMen();
            Mobilization.Disband(world, r.Army);
            return true;
        }

        /// <summary>The Great Army's war won (16 §2.8): the defender pays tribute — <c>4 × МД12 × индекс цен</c>, at most its gold.</summary>
        public void HostTribute(World world, in WarRow w)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!WarQueries.IsLiving(world, w.Attacker) || !WarQueries.IsLiving(world, w.Defender) || !world.Rulers.Contains(w.Defender))
            {
                return;
            }

            Fx gold = Fx.Max(Fx.Zero, world.Rulers.Get(w.Defender).Gold);
            Fx tribute = Fx.Min(gold, Atk.BuyPeaceBase * Fx.Max(Fx.One, world.Rulers.Get(w.Defender).Md12) * PriceIndex(world));
            if (tribute > Fx.Zero)
            {
                Treasury.Transfer(world, w.Defender, w.Attacker, GoldFlow.Danegeld, tribute);
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BuyPeace, WarId.None, CountyId.None, w.Defender, w.Attacker, tribute));
        }

        // Consistency: local levies, battles and blocks lose their missing armies; the host loses a missing army.
        private void AttackClean(World world)
        {
            AttackState s = world.Wars.Ext.Attack;
            for (int i = s.GuardRests.Count - 1; i >= 0; i--)
            {
                if (s.GuardRests[i].Until <= world.Date)
                {
                    s.GuardRests.RemoveAt(i);
                }
            }

            for (int i = s.LocalLevies.Count - 1; i >= 0; i--)
            {
                if (!world.Armies.Contains(s.LocalLevies[i].Army) || !WarQueries.IsLiving(world, s.LocalLevies[i].Owner))
                {
                    s.LocalLevies.RemoveAt(i);
                }
            }

            for (int i = s.BattleArmies.Count - 1; i >= 0; i--)
            {
                if (!world.Armies.Contains(s.BattleArmies[i].Army) || s.BattleIndex(s.BattleArmies[i].Battle) < 0)
                {
                    s.BattleArmies.RemoveAt(i);
                }
            }

            for (int i = s.Battles.Count - 1; i >= 0; i--)
            {
                bool any = false;
                for (int k = 0; k < s.BattleArmies.Count; k++)
                {
                    any |= s.BattleArmies[k].Battle == s.Battles[i].Id;
                }

                if (!any)
                {
                    // No army holds it any more, so nobody is left busy by it; its live record goes too, and the log says
                    // that the battle broke up.
                    BreakUp(world, s.Battles[i]);
                    s.Battles.RemoveAt(i);
                }
            }

            CleanBlocks(world);
            HostLost(world);

            if (!s.Host.War.IsNone && !world.Wars.Wars.Contains(s.Host.War))
            {
                s.Host.War = WarId.None;
            }
        }
    }
}
