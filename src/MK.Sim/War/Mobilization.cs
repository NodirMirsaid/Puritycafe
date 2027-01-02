using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Levies and men-at-arms (05 §14.1–§14.2, 11 §2.3): realm levy, availability after losses, «Созвать знамёна» at
    /// 1–3 muster points with a 30–60 day delay, disbanding, commanders and knights.
    /// </summary>
    public static class Mobilization
    {
        /// <summary>Counties whose county title <paramref name="ruler"/> holds, in slot order.</summary>
        public static void DomainCounties(World world, CharacterId ruler, List<CountyId> into)
        {
            if (world is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(into));
            }

            into.Clear();
            ReadOnlySpan<TitleId> titles = world.Indexes.TitlesOf(world, ruler);
            for (int i = 0; i < titles.Length; i++)
            {
                if (world.Titles.Get(titles[i]).Tier == TitleTier.County)
                {
                    CountyId c = RealmSetup.CountyOfTitle(world, titles[i]);
                    if (world.Counties.Contains(c))
                    {
                        into.Add(c);
                    }
                }
            }

            into.Sort((a, b) => a.Index.CompareTo(b.Index));
        }

        /// <summary>
        /// Full levy of a realm (05 §14.1): <c>Σ ополчение графств удела + доля вассалов по Ряду</c>. Counties in abstract
        /// tenure (ADR-S3-01) give the vassal share of their levy, like their income; each vassal gives its own realm levy ×
        /// the share of the liege's contract (05 §11.2), except a vassal at war with the liege (independence) and a free vassal,
        /// who sends the smallest share and only by consent (20 §9.5, <see cref="VassalContracts.LevyShare"/>).
        /// </summary>
        public static Fx RealmLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler) => RealmLevy(world, balance, rules, ruler, 0);

        /// <summary>Full levy, men (floor of <see cref="RealmLevy(World, BalanceTables, WarRules, CharacterId)"/>).</summary>
        public static int RealmLevyMen(World world, BalanceTables balance, WarRules rules, CharacterId ruler) => RealmLevy(world, balance, rules, ruler).FloorToInt();

        /// <summary>
        /// Levy men at home (23 §2.4 п. 1): the sum of what every shire of the ruler has at home today —
        /// <c>⌊levy of the shire × (full − lost − scattered) / full⌋ − men of the shire in the field</c>, never below 0,
        /// and all together no more than <c>full − lost − scattered − in the field</c>.
        /// Without unit cards: full levy − lost − scattered − already raised.
        /// </summary>
        public static int AvailableLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!world.Rulers.Contains(ruler))
            {
                return RealmLevyMen(world, balance, rules, ruler);
            }

            if (!rules.Catalog.Enabled)
            {
                ref RulerRow r = ref world.Rulers.Get(ruler);
                return Math.Max(0, RealmLevyMen(world, balance, rules, ruler) - r.LevyLost - r.LevyScattered - r.RaisedLevy);
            }

            List<ShireSource> sources = SourceScratch;
            Shires.Sources(world, balance, rules, ruler, sources);
            int men = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                men += sources[i].Home;
            }

            return men;
        }

        /// <summary>
        /// Levy men who answer «Созвать знамёна» today (23 §2.4 п. 3): <see cref="AvailableLevy(World, BalanceTables, WarRules, CharacterId)"/>
        /// less the remainders of shires smaller than one card (<c>muster.min_card_men</c>) — those wait at home until they
        /// grow into a card. The number of the plan, of the button and of the sign on the war strip.
        /// </summary>
        public static int CallableLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!rules.Catalog.Enabled || !world.Rulers.Contains(ruler))
            {
                return AvailableLevy(world, balance, rules, ruler);
            }

            List<ShireSource> sources = SourceScratch;
            Shires.Sources(world, balance, rules, ruler, sources);
            int men = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                men += sources[i].Call;
            }

            return men;
        }

        /// <summary>Men-at-arms of <paramref name="ruler"/> at home: ready to take the field and in no army of his.</summary>
        public static int FreeMenAtArms(World world, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int free = 0;
            if (world.Rulers.Contains(ruler))
            {
                for (int k = 0; k < UnitClass.Count - 1; k++)
                {
                    free += Math.Max(0, MenAtArmsAvailable(rules, world.Rulers.Get(ruler), (RegimentKind)k) - MenAtArmsInField(world, ruler, (RegimentKind)k));
                }
            }

            return free;
        }

        /// <summary>
        /// What <see cref="AvailableLevy(World, BalanceTables, WarRules, CharacterId)"/> would be under the contract
        /// <paramref name="level"/> — for the forecast of a new «Ряд»: the men at home are counted whole by shires
        /// (23 §2.4), so the difference of two such numbers, not of two sums of the realm, is what the books show after.
        /// The world is left as it was.
        /// </summary>
        public static int AvailableLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler, VassalContract level)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!world.Rulers.Contains(ruler))
            {
                return AvailableLevy(world, balance, rules, ruler);
            }

            VassalContract was = world.Rulers.Get(ruler).TaxLevel;
            world.Rulers.Get(ruler).TaxLevel = level;
            try
            {
                return AvailableLevy(world, balance, rules, ruler);
            }
            finally
            {
                world.Rulers.Get(ruler).TaxLevel = was;
            }
        }

        [ThreadStatic]
        private static List<ShireSource>? _sources;

        private static List<ShireSource> SourceScratch => _sources ??= new List<ShireSource>();

        /// <summary>Men-at-arms of a type ready to take the field: regiments × 100 − men lost.</summary>
        public static int MenAtArmsAvailable(WarRules rules, in RulerRow row, RegimentKind kind)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return Math.Max(0, (row.GetRegiments(kind) * rules.RegimentSize) - row.GetLost(kind));
        }

        /// <summary>Men-at-arms of a type already in the armies of <paramref name="ruler"/>.</summary>
        public static int MenAtArmsInField(World world, CharacterId ruler, RegimentKind kind)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int men = 0;
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow row = ref world.Armies.Get(a);
                if (row.Owner == ruler && !world.Wars.Ext.IsSpecialArmy(a))
                {
                    men += row.GetRegimentMen(kind) + ArmyUnits.PendingMen(world, a, UnitClass.Of(kind));
                }
            }

            return men;
        }

        /// <summary>Full strength of a ruler for the war score (05 §14.8 «общая численность в войне»): full levy + men-at-arms at full strength.</summary>
        public static int FullStrength(World world, BalanceTables balance, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int men = RealmLevyMen(world, balance, rules, ruler);
            if (world.Rulers.Contains(ruler))
            {
                men += world.Rulers.Get(ruler).TotalRegiments * rules.RegimentSize;
            }

            return men;
        }

        /// <summary>
        /// «Созвать знамёна» (05 §14.1, 23 §2.4). The first call — the ruler has no «войско знамён» — forms one army per
        /// muster point (capital + the largest domain counties by levy, at most <see cref="WarRules.MusterPoints"/>): each
        /// domain county sends its men to the nearest point; the share of vassals and far holdings and all men-at-arms
        /// gather at the capital. A repeat call brings only what the shires still have at home, as one «Подмога» that
        /// musters at the point nearest to the main army and follows it; the armies in the field are not touched. Each card
        /// comes on its own day. Commanders are the best by martial. Returns the number of armies formed.
        /// </summary>
        public static int Raise(World world, BalanceTables balance, WarRules rules, CharacterId ruler) => Raise(world, balance, rules, ruler, WhoAll, CountyId.None);

        /// <summary>
        /// «Созвать знамёна» with the choice of command 21 (23 §2.3, §2.5): <paramref name="who"/> is <see cref="WhoAll"/> or
        /// <see cref="WhoNear"/> — only the shires whose cards reach the point in <c>muster.near_days</c>; <paramref name="point"/>
        /// is the one muster point (a county of the ruler's own domain), none — the point of the rule
        /// (<see cref="MusterPoint"/>). Every card of the call gathers at that one point. Returns the number of armies formed.
        /// </summary>
        public static int Raise(World world, BalanceTables balance, WarRules rules, CharacterId ruler, string who, CountyId point)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            var domain = new List<CountyId>();
            DomainCounties(world, ruler, domain);
            if (!domain.Exists(c => world.Counties.Get(c).Tenure == CountyTenure.Direct))
            {
                return 0;
            }

            world.EnsureRuler(ruler);
            world.Wars.MusterRules = rules;
            bool repeat = IsRepeat(world, rules, ruler, out ArmyId main);
            BuildParts(world, balance, rules, ruler, repeat, main, who == WhoNear, point, out List<CountyId> points, out List<MusterPart>[] parts, out Fx[] men, out Fx[] farthest);

            var commanders = new List<CharacterId>();
            CommanderCandidates(world, rules, ruler, commanders);
            if (rules.Catalog.Enabled)
            {
                return RaiseCards(world, balance, rules, ruler, points, parts, commanders, repeat, main);
            }

            int formed = 0;
            for (int p = 0; p < points.Count; p++)
            {
                var row = new ArmyRow
                {
                    Owner = ruler,
                    Location = points[p],
                    State = ArmyState.Mustering,
                    Supply = Fx16.One,
                    LevyMen = men[p].FloorToInt(),
                    ArrivedOn = world.Date,
                    ReadyOn = world.Date.AddDays(Math.Max(rules.MusterDaysMin, Math.Min(rules.MusterDaysMax, rules.MusterDaysMin + farthest[p].CeilToInt()))),
                    BusyUntil = world.Date,
                    WaypointIndex = 4,
                };

                if (p == 0)
                {
                    for (int k = 0; k < 6; k++)
                    {
                        int free = MenAtArmsAvailable(rules, world.Rulers.Get(ruler), (RegimentKind)k) - MenAtArmsInField(world, ruler, (RegimentKind)k);
                        row.SetRegimentMen((RegimentKind)k, Math.Max(0, free));
                    }
                }

                row.RecountMen();
                if (row.Men <= 0)
                {
                    continue;
                }

                if (formed < commanders.Count)
                {
                    row.Commander = commanders[formed];
                }

                world.Armies.Create(row);
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Raised, WarId.None, points[p], ruler, row.Commander, row.Men));
                formed++;
            }

            SyncRaisedLevy(world, ruler);
            return formed;
        }

        // 23 §2.4 п. 4: a call is a repeat one when the ruler already has a «войско знамён»; the cards then form a «Подмога»
        // for his main army (none when he has no army it could follow). The old account without cards knows no repeat call.
        private static bool IsRepeat(World world, WarRules rules, CharacterId ruler, out ArmyId main)
        {
            main = ArmyId.None;
            if (!rules.Catalog.Enabled || !Shires.HasBannerArmy(world, ruler))
            {
                return false;
            }

            main = Shires.MainArmy(world, ruler);
            return true;
        }

        // The muster points and their contingents (19 §4.5, 23 §2.4): the counties of the domain by the nearest point, the
        // vassals and the far holdings at the first point; each contingent is what its shire has at home. A repeat call has
        // one point — of the candidates, the nearest by days to the main army. Read-only; false when the ruler has no
        // direct county.
        private static bool BuildParts(World world, BalanceTables balance, WarRules rules, CharacterId ruler, bool repeat, ArmyId main, bool nearOnly, CountyId point, out List<CountyId> points, out List<MusterPart>[] parts, out Fx[] men, out Fx[] farthest)
        {
            var sources = new List<ShireSource>();
            Shires.Sources(world, balance, rules, ruler, sources);
            var direct = new List<CountyId>();
            var levyOf = new List<Fx>();
            var partOf = new List<Fx>();
            foreach (ShireSource src in sources)
            {
                if (src.Vassal.IsNone && !src.Shire.IsNone)
                {
                    direct.Add(src.Shire);
                    levyOf.Add(src.Levy);
                    partOf.Add(src.Part);
                }
            }

            if (direct.Count == 0)
            {
                points = null!;
                parts = null!;
                men = null!;
                farthest = null!;
                return false;
            }

            // 23 §2.5: one muster point — the named county of the domain, else the point of the rule (the capital; with an
            // enemy there, the nearest free county). Only rules that still ask for several points (levy.muster_points > 1)
            // add the largest direct counties by levy (ties by slot) to a call with no point named.
            bool named = !point.IsNone && direct.Contains(point);
            CountyId capital = named ? point : DefaultPoint(world, rules, ruler, direct);
            points = new List<CountyId> { capital };
            var others = new List<int>();
            for (int i = 0; i < direct.Count; i++)
            {
                if (direct[i] != capital)
                {
                    others.Add(i);
                }
            }

            others.Sort((a, b) =>
            {
                int c = levyOf[b].CompareTo(levyOf[a]);
                return c != 0 ? c : direct[a].Index.CompareTo(direct[b].Index);
            });
            for (int i = 0; !named && i < others.Count && points.Count < rules.MusterPoints; i++)
            {
                points.Add(direct[others[i]]);
            }

            var pf = new Pathfinder();
            if (repeat && !named)
            {
                CountyId at = points[0];
                if (world.Armies.Contains(main) && world.Counties.Contains(world.Armies.Get(main).Location))
                {
                    CountyId stand = world.Armies.Get(main).Location;
                    pf.Run(world.Adjacency, rules.Travel, stand);
                    Fx best = Fx.MaxValue;
                    for (int p = 0; p < points.Count; p++)
                    {
                        Fx d = points[p] == stand ? Fx.Zero : pf.Reachable(points[p]) ? pf.Distance(points[p]) : Fx.MaxValue;
                        if (d < best)
                        {
                            best = d;
                            at = points[p];
                        }
                    }
                }

                points.Clear();
                points.Add(at);
            }

            // Distances from each point.
            var dist = new Fx[points.Count][];
            for (int p = 0; p < points.Count; p++)
            {
                pf.Run(world.Adjacency, rules.Travel, points[p]);
                dist[p] = new Fx[direct.Count];
                for (int i = 0; i < direct.Count; i++)
                {
                    dist[p][i] = direct[i] == points[p] ? Fx.Zero : pf.Distance(direct[i]);
                }
            }

            men = new Fx[points.Count];
            farthest = new Fx[points.Count];
            parts = new List<MusterPart>[points.Count];
            for (int p = 0; p < points.Count; p++)
            {
                parts[p] = new List<MusterPart>();
            }

            for (int i = 0; i < direct.Count; i++)
            {
                int best = 0;
                for (int p = 1; p < points.Count; p++)
                {
                    if (dist[p][i] < dist[best][i])
                    {
                        best = p;
                    }
                }

                Fx d = dist[best][i] == Fx.MaxValue ? Fx.Zero : dist[best][i];
                var own = new MusterPart(direct[i], partOf[i], d, CharacterId.None);
                if (nearOnly && !IsNear(rules.Catalog, own))
                {
                    continue;
                }

                men[best] += partOf[i];
                farthest[best] = Fx.Max(farthest[best], d);
                parts[best].Add(own);
            }

            // Vassals' share and far holdings gather at the first point (the capital on the first call).
            pf.Run(world.Adjacency, rules.Travel, points[0]);
            foreach (ShireSource src in sources)
            {
                if (src.Vassal.IsNone && src.Shire.IsNone)
                {
                    Fx days = Fx.Zero;
                    var domain = new List<CountyId>();
                    DomainCounties(world, ruler, domain);
                    foreach (CountyId c in domain)
                    {
                        if (world.Counties.Get(c).Tenure == CountyTenure.Abstract)
                        {
                            days = Fx.Max(days, pf.Reachable(c) ? pf.Distance(c) : Fx.Zero);
                        }
                    }

                    var far = new MusterPart(CountyId.None, src.Part, days, CharacterId.None);
                    if (nearOnly && !IsNear(rules.Catalog, far))
                    {
                        continue;
                    }

                    men[0] += src.Part;
                    farthest[0] = Fx.Max(farthest[0], days);
                    if (src.Part > Fx.Zero)
                    {
                        parts[0].Add(far);
                    }
                }
                else if (!src.Vassal.IsNone)
                {
                    Fx vd = !src.Shire.IsNone && pf.Reachable(src.Shire) ? pf.Distance(src.Shire) : Fx.Zero;
                    var his = new MusterPart(src.Shire, src.Part, vd, src.Vassal);
                    if (nearOnly && !IsNear(rules.Catalog, his))
                    {
                        continue;
                    }

                    men[0] += src.Part;
                    farthest[0] = Fx.Max(farthest[0], vd);
                    parts[0].Add(his);
                }
            }

            return true;
        }

        // 23 §2.3: «ближний» — a contingent whose cards reach the muster point in at most muster.near_days days.
        private static bool IsNear(UnitCatalog cat, in MusterPart part) => !cat.Enabled || ReadyDays(cat, part) <= cat.NearDays;

        // The point of the rule (23 §2.5): the capital; with an enemy there — the nearest free county of the domain by
        // travel days from it (ties by the lower number); when no county of the domain is free — the capital all the same.
        private static CountyId DefaultPoint(World world, WarRules rules, CharacterId ruler, List<CountyId> direct)
        {
            CountyId capital = WarQueries.Capital(world, ruler);
            if (!direct.Contains(capital))
            {
                capital = direct[0];
            }

            if (!EnemyAt(world, ruler, capital))
            {
                return capital;
            }

            CountyId best = CountyId.None;
            Fx bestDays = Fx.MaxValue;
            Pathfinder? pf = null;
            for (int i = 0; i < direct.Count; i++)
            {
                if (direct[i] == capital || EnemyAt(world, ruler, direct[i]))
                {
                    continue;
                }

                if (pf == null && world.Adjacency != null)
                {
                    pf = new Pathfinder();
                    pf.Run(world.Adjacency, rules.Travel, capital);
                }

                Fx d = pf != null && pf.Reachable(direct[i]) ? pf.Distance(direct[i]) : Fx.MaxValue - Fx.One;
                if (d < bestDays || (d == bestDays && direct[i].Index < best.Index))
                {
                    best = direct[i];
                    bestDays = d;
                }
            }

            return best.IsNone ? capital : best;
        }

        /// <summary>
        /// «В краю стоит враг» (23 §2.5): the county is besieged or held by an enemy, or an army of an enemy of
        /// <paramref name="ruler"/> stands in it — of a ruler at war with him, or a band that raids his realm.
        /// </summary>
        public static bool EnemyAt(World world, CharacterId ruler, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Counties.Contains(county))
            {
                return false;
            }

            CountyWarRow cw = world.Wars.PeekCounty(county.Index);
            if (!cw.Besieger.IsNone || !cw.Occupier.IsNone)
            {
                return true;
            }

            foreach (ArmyId id in world.Armies)
            {
                ArmyRow a = world.Armies.Get(id);
                if (a.Location != county || a.Men <= 0 || a.Owner == ruler)
                {
                    continue;
                }

                if (world.Wars.Wars.Count > 0 && !WarQueries.EnemyWar(world, ruler, a.Owner).IsNone)
                {
                    return true;
                }

                int raid = world.Wars.Ext.RaidIndex(id);
                if (raid >= 0 && AttackQueries.Victim(world, world.Wars.Ext.Raids[raid]) == ruler)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>«Всех»: every shire sends what it has at home (command 21, <c>who</c>).</summary>
        public const string WhoAll = "all";

        /// <summary>«Ближних»: only the shires within <c>muster.near_days</c> of the muster point (command 21, <c>who</c>).</summary>
        public const string WhoNear = "near";

        /// <summary>
        /// The muster point of the rule for <paramref name="ruler"/> (23 §2.5): his capital; with an enemy in it — the
        /// nearest free county of his domain by travel days, ties by the lower number; none when he has no county of his own.
        /// </summary>
        public static CountyId MusterPoint(World world, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            var direct = new List<CountyId>();
            DomainCounties(world, ruler, direct);
            direct.RemoveAll(c => world.Counties.Get(c).Tenure != CountyTenure.Direct);
            return direct.Count == 0 ? CountyId.None : DefaultPoint(world, rules, ruler, direct);
        }

        /// <summary>
        /// Whether <paramref name="point"/> may be named as the muster point (23 §2.5, §7.2): null, or
        /// <c>the muster point is not your county</c> («Это не ваш край») — not a county of his own domain, or
        /// <c>enemy at the muster point</c> («В … стоит враг — там не собраться»).
        /// </summary>
        public static string? CheckPoint(World world, CharacterId ruler, CountyId point)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Counties.Contains(point) || WarQueries.CountyHolder(world, point) != ruler || world.Counties.Get(point).Tenure != CountyTenure.Direct)
            {
                return "the muster point is not your county";
            }

            return EnemyAt(world, ruler, point) ? "enemy at the muster point" : null;
        }

        /// <summary>
        /// The muster plan before the order (19 §3.3 «Созыв», §4.5, 23 §2.4): each contingent's point, men, days on the road
        /// and kinds of cards — the same numbers <see cref="Raise(World, BalanceTables, WarRules, CharacterId)"/> will use: what each shire has at home today, and on a
        /// repeat call the one point of the «Подмога». Read-only; empty when the ruler cannot raise.
        /// </summary>
        public static void Plan(World world, BalanceTables balance, WarRules rules, CharacterId ruler, List<MusterPlanRow> into)
            => PlanCall(world, balance, rules, ruler, WhoAll, CountyId.None, into);

        /// <summary>
        /// The muster plan of a call of <paramref name="who"/> (<see cref="WhoAll"/>, <see cref="WhoNear"/>) to
        /// <paramref name="point"/> (none — the point of the rule): the same numbers
        /// <see cref="Raise(World, BalanceTables, WarRules, CharacterId, string, CountyId)"/> will use. Read-only.
        /// </summary>
        public static void PlanCall(World world, BalanceTables balance, WarRules rules, CharacterId ruler, string who, CountyId point, List<MusterPlanRow> into)
        {
            if (world is null || balance is null || rules is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : rules is null ? nameof(rules) : nameof(into));
            }

            into.Clear();
            if (!world.Rulers.Contains(ruler))
            {
                return;
            }

            bool repeat = IsRepeat(world, rules, ruler, out ArmyId main);
            if (!BuildParts(world, balance, rules, ruler, repeat, main, who == WhoNear, point, out List<CountyId> points, out List<MusterPart>[] parts, out _, out _))
            {
                return;
            }

            UnitCatalog cat = rules.Catalog;
            int culture = world.Characters.Contains(ruler) ? world.Characters.Get(ruler).Culture : 0;
            UnitSetDef rulerSet = cat.SetOf(culture) ?? cat.Sets[0];
            for (int p = 0; p < points.Count; p++)
            {
                foreach (MusterPart part in parts[p])
                {
                    int menAll = part.Men.FloorToInt();
                    if (menAll <= 0)
                    {
                        continue;
                    }

                    UnitSetDef set = SetOfPart(world, cat, rulerSet, part);
                    int thegns = 0;
                    int fyrd = menAll;
                    int town = 0;
                    int temple = 0;
                    if (!part.Origin.IsNone)
                    {
                        SplitCounty(world, balance, cat, set, part.Origin, menAll, out thegns, out fyrd, out town, out temple);
                    }

                    into.Add(new MusterPlanRow(points[p], part.Origin, part.Vassal, menAll, ReadyDays(cat, part), set.Role[UnitCatalog.Thegns], thegns, set.Role[UnitCatalog.Fyrd], fyrd,
                        set.Role[UnitCatalog.Town], town, set.Role[UnitCatalog.Church], temple));
                }
            }
        }

        private static int ReadyDays(UnitCatalog cat, in MusterPart part) => Math.Max(cat.ReadyDaysMin, Math.Min(cat.ReadyDaysMax, cat.ReadyDaysMin + part.Days.CeilToInt()));

        private static UnitSetDef SetOfPart(World world, UnitCatalog cat, UnitSetDef rulerSet, in MusterPart part)
            => !part.Vassal.IsNone && world.Characters.Contains(part.Vassal) ? cat.SetOf(world.Characters.Get(part.Vassal).Culture) ?? rulerSet : rulerSet;

        // A county's levy by its holdings (19 §4.3): towns and minsters add their own cards, but never more than their caps,
        // so the thegns and the fyrd stay the body of every shire (ASC 860, 878: shires fight by their ealdormen). A piece
        // under the card minimum joins the fyrd; roles of one kind (the Celtic levy) make one card.
        private static void SplitCounty(World world, BalanceTables balance, UnitCatalog cat, UnitSetDef set, CountyId origin, int menAll, out int thegns, out int fyrd, out int townMen, out int templeMen)
        {
            HoldingShares(world, balance, origin, out _, out Fx town, out Fx temple);
            town = Fx.Min(town, cat.TownShareMax);
            temple = Fx.Min(temple, cat.TempleShareMax);
            townMen = (Fx.FromInt(menAll) * town).FloorToInt();
            templeMen = (Fx.FromInt(menAll) * temple).FloorToInt();
            int castleMen = menAll - townMen - templeMen;
            thegns = (Fx.FromInt(castleMen) * cat.ThegnShare).FloorToInt();
            fyrd = castleMen - thegns;
            if (thegns < cat.MinCardMen)
            {
                fyrd += thegns;
                thegns = 0;
            }

            if (townMen < cat.MinCardMen)
            {
                fyrd += townMen;
                townMen = 0;
            }

            if (templeMen < cat.MinCardMen)
            {
                fyrd += templeMen;
                templeMen = 0;
            }

            if (fyrd < cat.MinCardMen && thegns > 0)
            {
                thegns += fyrd;
                fyrd = 0;
            }

            int kFyrd = set.Role[UnitCatalog.Fyrd];
            if (set.Role[UnitCatalog.Thegns] == kFyrd)
            {
                fyrd += thegns;
                thegns = 0;
            }

            if (set.Role[UnitCatalog.Town] == kFyrd)
            {
                fyrd += townMen;
                townMen = 0;
            }

            if (set.Role[UnitCatalog.Church] == kFyrd)
            {
                fyrd += templeMen;
                templeMen = 0;
            }
        }

        /// <summary>Disbands an army: levy goes home (05 §14.1), men-at-arms return to the retinue.</summary>
        public static void Disband(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ArmyRow a = world.Armies.Get(army);
            List<CharacterId> carried = ArmyUnits.PeopleScratch;
            ArmyUnits.Carried(world, army, carried);
            int pending = ArmyUnits.PendingMen(world, army, -1);
            ArmyUnits.Delete(world, army);
            world.Armies.Delete(army);
            SendHome(world, carried);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Disbanded, WarId.None, a.Location, a.Owner, CharacterId.None, a.Men + pending));
            if (world.Characters.Contains(a.Owner))
            {
                SyncRaisedLevy(world, a.Owner);
            }
        }

        /// <summary>
        /// Counts the levy of <paramref name="ruler"/> in the field (23 §2.4 п. 1): rewrites his rows of
        /// <see cref="WarState.ShireOut"/> — the men of his levy cards by shire, come and on the road — and sets
        /// <see cref="RulerRow.RaisedLevy"/> (11 §6.6.2 upkeep base) to their sum.
        /// </summary>
        public static void SyncRaisedLevy(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Shires.Sync(world, world.Wars.MusterRules, ruler);
        }

        /// <summary>
        /// «Созвать знамёна» as the player and the computer may ask for it (23 §2.1–2.5, command 21): null, or the refusal —
        /// <c>not at war</c> («Пока мир — звать некого»: no Повод), <c>no men to raise</c> («Звать некого: все уже в поле или
        /// не вернулись»). An army in the field does not forbid the call; every call needs at least one card at home
        /// (<c>muster.min_card_men</c>): the levy that answers and the retinue that is not in the field yet.
        /// </summary>
        public static string? CheckRaise(World world, BalanceTables balance, WarRules rules, CharacterId ruler) => CheckRaise(world, balance, rules, ruler, WhoAll, CountyId.None);

        /// <summary>
        /// The refusal of a call of <paramref name="who"/> to <paramref name="point"/> (23 §7.2), null when it may be ordered:
        /// <c>unknown muster</c>; <c>not at war</c> — no Повод (<see cref="Cause(World, WarRules, CharacterId)"/>);
        /// <c>the muster point is not your county</c>; <c>enemy at the muster point</c>; <c>no men to raise</c>;
        /// <c>no near shires:N</c> — «Ближних нет: первые придут через N дней — зовите всех».
        /// </summary>
        public static string? CheckRaise(World world, BalanceTables balance, WarRules rules, CharacterId ruler, string who, CountyId point)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            if (who != WhoAll && who != WhoNear)
            {
                return "unknown muster";
            }

            if (Cause(world, rules, ruler) == MusterCause.None)
            {
                return "not at war";
            }

            if (!point.IsNone)
            {
                string? at = CheckPoint(world, ruler, point);
                if (at != null)
                {
                    return at;
                }
            }

            // The men who would come: the levy that answers and the retinue that is not in the field already. Fewer than
            // one card is nobody to call — on the first call as on a repeat one (the court on the map is not called twice).
            int least = rules.Catalog.Enabled ? Math.Max(1, rules.Catalog.MinCardMen) : 1;
            int retinue = FreeMenAtArms(world, rules, ruler);
            if (CallableLevy(world, balance, rules, ruler) + retinue < least)
            {
                return "no men to raise";
            }

            if (rules.Catalog.Enabled)
            {
                var domain = new List<CountyId>();
                DomainCounties(world, ruler, domain);
                if (!domain.Exists(c => world.Counties.Get(c).Tenure == CountyTenure.Direct))
                {
                    return "no men to raise"; // no shire of his own to gather in
                }
            }

            if (who == WhoNear && rules.Catalog.Enabled)
            {
                var plan = new List<MusterPlanRow>();
                PlanCall(world, balance, rules, ruler, WhoNear, point, plan);
                int near = retinue;
                for (int i = 0; i < plan.Count; i++)
                {
                    near += plan[i].Men;
                }

                if (near < least)
                {
                    PlanCall(world, balance, rules, ruler, WhoAll, point, plan);
                    int first = int.MaxValue;
                    for (int i = 0; i < plan.Count; i++)
                    {
                        first = Math.Min(first, plan[i].Days);
                    }

                    return first == int.MaxValue ? "no men to raise" : "no near shires:" + first.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }

            return null;
        }

        /// <summary>
        /// «Повод» (23 §2.1): why <paramref name="ruler"/> may call the banners today — the same answer for the check of
        /// command 21, for the computer and for the views. <see cref="MusterCause.War"/>: he is a side of a war.
        /// <see cref="MusterCause.Threat"/>: the Great Army, formed, or a forage party of it, of at least
        /// <c>muster.threat.min_men</c> men, stands within <c>muster.threat.reach_days</c> travel days of the nearest county of
        /// his domain, and he has no war with it. A raid alone is no cause: it is met by the levy of the land (command 37).
        /// </summary>
        public static MusterCause Cause(World world, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (world.Wars.IsAtWar(ruler))
            {
                return MusterCause.War;
            }

            return ThreatDays(world, rules, ruler) >= 0 ? MusterCause.Threat : MusterCause.None;
        }

        /// <summary>«Повод» with the rules the world was last stepped with (none before the first war step: only a war is a cause then).</summary>
        public static MusterCause Cause(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarRules? rules = world.Wars.MusterRules;
            return rules != null ? Cause(world, rules, ruler) : world.Wars.IsAtWar(ruler) ? MusterCause.War : MusterCause.None;
        }

        /// <summary>
        /// Повод «Великое войско рядом» (23 §2.1): travel days, rounded up, from the nearest army of the Great Army that makes
        /// the cause (its main army or a forage party, of <c>muster.threat.min_men</c> men or more) to the nearest county of
        /// the domain of <paramref name="ruler"/>; −1 when there is no such army within <c>muster.threat.reach_days</c>, when
        /// he is the host's own leader or of its realm, or when the rule is off.
        /// </summary>
        public static int ThreatDays(World world, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            UnitCatalog cat = rules.Catalog;
            HostRow host = world.Wars.Ext.Attack.Host;
            if (cat.ThreatReachDays <= 0 || !host.Formed || host.Leader.IsNone || world.Adjacency == null || !world.Rulers.Contains(ruler)
                || host.Leader == ruler || WarQueries.InRealmOf(world, ruler, host.Leader))
            {
                return -1;
            }

            List<CountyId> domain = ThreatDomain;
            DomainCounties(world, ruler, domain);
            if (domain.Count == 0)
            {
                return -1;
            }

            Fx best = Fx.MaxValue;
            Pathfinder pf = ThreatPath;
            foreach (ArmyId id in world.Armies)
            {
                ArmyRow a = world.Armies.Get(id);
                bool main = id == host.Army;
                if (a.Owner != host.Leader || a.Men < cat.ThreatMinMen || !world.Counties.Contains(a.Location))
                {
                    continue;
                }

                int raid = main ? -1 : world.Wars.Ext.RaidIndex(id);
                if (!main && (raid < 0 || !world.Wars.Ext.Raids[raid].Forage))
                {
                    continue;
                }

                pf.Run(world.Adjacency, rules.Travel, a.Location);
                for (int i = 0; i < domain.Count; i++)
                {
                    Fx d = domain[i] == a.Location ? Fx.Zero : pf.Reachable(domain[i]) ? pf.Distance(domain[i]) : Fx.MaxValue;
                    if (d < best)
                    {
                        best = d;
                    }
                }
            }

            return best <= Fx.FromInt(cat.ThreatReachDays) ? best.CeilToInt() : -1;
        }

        [ThreadStatic]
        private static List<CountyId>? _threatDomain;

        [ThreadStatic]
        private static Pathfinder? _threatPath;

        private static List<CountyId> ThreatDomain => _threatDomain ??= new List<CountyId>();

        private static Pathfinder ThreatPath => _threatPath ??= new Pathfinder();

        /// <summary>
        /// «Свой припас» (23 §2.5): days of its own food left to an army called by the banners — it stands where it was
        /// called to, on the land of its owner's realm, and fewer than <c>muster.own_food_days</c> days have passed since
        /// the call. While the number is above zero the supply limit of the county is not applied to the army: no hunger
        /// losses, and its men do not weigh on the other armies there. 0 — the ordinary rules of supply.
        /// </summary>
        public static int OwnFoodDaysLeft(World world, WarRules rules, ArmyId army)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!world.Armies.Contains(army))
            {
                return 0;
            }

            ArmyRow a = world.Armies.Get(army);
            if (a.MusteredOn.Days <= 0 || rules.Catalog.OwnFoodDays <= 0 || !a.NextCounty.IsNone || !world.Counties.Contains(a.Location))
            {
                return 0;
            }

            int left = rules.Catalog.OwnFoodDays - (world.Date - a.MusteredOn);
            if (left <= 0)
            {
                return 0;
            }

            CharacterId holder = WarQueries.CountyHolder(world, a.Location);
            return !holder.IsNone && WarQueries.TopLiege(world, holder) == WarQueries.TopLiege(world, a.Owner) ? left : 0;
        }

        /// <summary>
        /// What «Созвать знамёна» would bring today and whether it is worth offering (23 §2.2, §2.4): the numbers of the war
        /// strip, of the advice A-07 and of the sheet «Созыв». Read-only.
        /// </summary>
        public static MusterStatus Status(World world, BalanceTables balance, WarRules rules, CharacterId ruler)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            int full = RealmLevyMen(world, balance, rules, ruler);
            int home = CallableLevy(world, balance, rules, ruler);
            int field = world.Rulers.Contains(ruler) ? world.Rulers.Get(ruler).RaisedLevy : 0;
            MusterCause cause = Cause(world, rules, ruler);
            string? refusal = CheckRaise(world, balance, rules, ruler);
            bool repeat = IsRepeat(world, rules, ruler, out ArmyId main);
            int least = Math.Max(Math.Max(1, rules.Catalog.MinCardMen), (rules.Catalog.OfferMinHomeShare * full).CeilToInt());
            return new MusterStatus(cause, full, home, field, refusal, cause != MusterCause.None && refusal == null && home >= least, repeat, main);
        }

        /// <summary>
        /// «Выступить можно» without the data at hand: the share of an empty catalogue. The rule reads
        /// <see cref="UnitCatalog.MarchShare"/> of the loaded <c>units.yaml → muster.march_share</c> (23 §6.5); this member
        /// holds no number of its own and stays only until the host reads the catalogue too.
        /// </summary>
        public static Fx MarchShare => UnitCatalog.Empty.MarchShare;

        /// <summary>
        /// Slots of nobles (знать) of an army (19 §4.1): a king or the Great Army 3, an ealdorman, a jarl and the rest 2
        /// (<c>units.yaml nobles</c>).
        /// </summary>
        public static int NobleSlots(World world, CharacterId owner, ArmyId army) => NobleSlots(world, UnitCatalog.Empty, owner, army);

        /// <summary>Slots of nobles with the numbers of a catalogue.</summary>
        public static int NobleSlots(World world, UnitCatalog cat, CharacterId owner, ArmyId army)
        {
            if (world is null || cat is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(cat));
            }

            int king = Math.Min(3, Math.Max(0, cat.NobleSlotsKing));
            int other = Math.Min(3, Math.Max(0, cat.NobleSlotsOther));
            if (!army.IsNone && world.Wars.Ext.Attack.Host.Formed && world.Wars.Ext.Attack.Host.Army == army)
            {
                return king;
            }

            return world.Characters.Contains(owner) && world.TopTier(owner) >= TitleTier.Kingdom ? king : other;
        }

        /// <summary>Sends the named men of a disbanded or destroyed army back to their court (19 §4.4).</summary>
        public static void SendHome(World world, List<CharacterId> people)
        {
            if (world is null || people is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(people));
            }

            foreach (CharacterId id in people)
            {
                if (!world.Characters.Contains(id))
                {
                    continue;
                }

                ref CharacterRow c = ref world.Characters.Get(id);
                if (c.Location.IsNone)
                {
                    continue;
                }

                CharacterId lord = !c.Court.IsNone ? c.Court : id;
                CountyId home = WarQueries.Capital(world, lord);
                if (!world.Counties.Contains(home))
                {
                    home = WarQueries.Capital(world, id);
                }

                if (world.Counties.Contains(home))
                {
                    c.Location = home;
                }
            }
        }

        /// <summary>
        /// Commander candidates of <paramref name="ruler"/> (05 §14.4: any adult courtier, vassal or the ruler): fit for war,
        /// not commanding another army; best martial first, ties by slot.
        /// </summary>
        public static void CommanderCandidates(World world, WarRules rules, CharacterId ruler, List<CharacterId> into)
        {
            if (world is null || rules is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(into));
            }

            into.Clear();
            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                bool ofRealm = id == ruler || VassalContracts.Serves(world, rules, id, ruler);
                // A queen or a lady of the court does not lead the fyrd (ASC 867–899); a woman ruler leads her own (Æthelflæd).
                bool mayLead = !c.IsFemale || id == ruler;
                if (ofRealm && mayLead && WarQueries.IsFitForWar(world, id, rules.CommanderMinAge) && !IsCommanding(world, id) && !WarExt.IsGoneFromHost(world, rules.Attacks, id))
                {
                    into.Add(id);
                }
            }

            into.Sort((a, b) =>
            {
                int c = world.Characters.Get(b).Martial.CompareTo(world.Characters.Get(a).Martial);
                return c != 0 ? c : a.Index.CompareTo(b.Index);
            });
        }

        /// <summary>True when <paramref name="id"/> commands an army.</summary>
        public static bool IsCommanding(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (ArmyId a in world.Armies)
            {
                if (world.Armies.Get(a).Commander == id)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Knights of <paramref name="ruler"/> (05 §14.3 «придворные/вассалы-рыцари»): the best by prowess among courtiers and
        /// vassals — men, fit for war, not commanding an army, not clergy; at most the slots of the ruler's tier. The ruler
        /// himself is not a knight: he risks his life only at the head of an army (05 §14.4). Best first, ties by slot.
        /// </summary>
        public static void Knights(World world, WarRules rules, CharacterId ruler, List<CharacterId> into)
        {
            if (world is null || rules is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(into));
            }

            into.Clear();
            int slots = rules.KnightSlots[(int)world.TopTier(ruler)];
            if (slots <= 0)
            {
                return;
            }

            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                bool ofRealm = id != ruler && VassalContracts.Serves(world, rules, id, ruler);
                if (ofRealm && !c.IsFemale && (c.Flags & CharacterFlags.Clergy) == 0 && c.Prowess > 0
                    && WarQueries.IsFitForWar(world, id, rules.KnightMinAge) && !IsCommanding(world, id))
                {
                    into.Add(id);
                }
            }

            into.Sort((a, b) =>
            {
                int c = world.Characters.Get(b).Prowess.CompareTo(world.Characters.Get(a).Prowess);
                return c != 0 ? c : a.Index.CompareTo(b.Index);
            });
            if (into.Count > slots)
            {
                into.RemoveRange(slots, into.Count - slots);
            }
        }

        // A contingent of a muster (19 §4.5): the levy of a county (or of the abstract holdings, or of a vassal) and its road.
        private readonly struct MusterPart
        {
            public MusterPart(CountyId origin, Fx men, Fx days, CharacterId vassal)
            {
                Origin = origin;
                Men = men;
                Days = days;
                Vassal = vassal;
            }

            public CountyId Origin { get; }

            public Fx Men { get; }

            public Fx Days { get; }

            public CharacterId Vassal { get; }
        }

        // «Созвать знамёна» as cards (19 §4.3, §4.5): each county gives 1–3 cards by its holdings, each card comes on its own
        // day (today + 7…40 by the road); vassals give a card led by the vassal; the men-at-arms go to the first army.
        private static int RaiseCards(World world, BalanceTables balance, WarRules rules, CharacterId ruler, List<CountyId> points, List<MusterPart>[] parts, List<CharacterId> commanders, bool repeat, ArmyId main)
        {
            UnitCatalog cat = rules.Catalog;
            int culture = world.Characters.Contains(ruler) ? world.Characters.Get(ruler).Culture : 0;
            UnitSetDef set = cat.SetOf(culture) ?? cat.Sets[0];
            var nobles = new List<CharacterId>();
            Knights(world, rules, ruler, nobles);
            for (int i = nobles.Count - 1; i >= 0; i--)
            {
                if (IsNoble(world, nobles[i]))
                {
                    nobles.RemoveAt(i);
                }
            }

            // The commanders of the points are chosen first (best martial); the nobles are the best of the rest.
            for (int p = 0; p < points.Count && p < commanders.Count; p++)
            {
                nobles.Remove(commanders[p]);
            }

            int formed = 0;
            int nextCommander = 0;
            for (int p = 0; p < points.Count; p++)
            {
                int planned = 0;
                foreach (MusterPart part in parts[p])
                {
                    planned += part.Men.FloorToInt();
                }

                var free = new int[6];
                if (p == 0)
                {
                    for (int k = 0; k < 6; k++)
                    {
                        free[k] = Math.Max(0, MenAtArmsAvailable(rules, world.Rulers.Get(ruler), (RegimentKind)k) - MenAtArmsInField(world, ruler, (RegimentKind)k));
                        planned += free[k];
                    }
                }

                if (planned <= 0)
                {
                    continue;
                }

                var row = new ArmyRow
                {
                    Owner = ruler,
                    Location = points[p],
                    State = ArmyState.Mustering,
                    Supply = Fx16.One,
                    ArrivedOn = world.Date,
                    ReadyOn = world.Date,
                    BusyUntil = world.Date,
                    WaypointIndex = 4,
                    MusteredOn = world.Date, // 23 §2.5: the called men come with their own food
                };
                if (repeat && world.Armies.Contains(main))
                {
                    // 23 §2.4 п. 4: a repeat call is one «Подмога» that follows the main army; it marches by the same 30 %.
                    row.Flags = ArmyFlags.Relief;
                    ArmyAi.Order(ref row, ArmyOrder.Follow, CountyId.None, main);
                }

                while (nextCommander < commanders.Count && IsNoble(world, commanders[nextCommander]))
                {
                    nextCommander++;
                }

                if (nextCommander < commanders.Count)
                {
                    row.Commander = commanders[nextCommander++];
                }

                ArmyId army = world.Armies.Create(row);
                CharacterId bishop = CharacterId.None;
                foreach (MusterPart part in parts[p])
                {
                    CharacterId b = AddCountyCards(world, balance, rules, set, ruler, army, part);
                    if (bishop.IsNone)
                    {
                        bishop = b;
                    }
                }

                // 23 §10.1, риск 18 (строка 23 §6.6 — 12,7 дня при одном месте сбора): the court is not shut in the
                // muster. On a first call the men-at-arms — the household standing at the point, or the free men-at-arms
                // as an army of their own — are free at once, and the called levy is a «Подмога» that follows them by the
                // rule of §2.4 п. 4. A repeat call touches no standing army, as before.
                ArmyId court = ArmyId.None;
                bool levy = ArmyUnits.Count(world, army) > 0;
                if (p == 0 && !repeat && levy)
                {
                    court = HouseholdAt(world, ruler, points[0]);
                    int men = 0;
                    for (int k = 0; k < 6; k++)
                    {
                        men += free[k];
                    }

                    if (court.IsNone && men > 0)
                    {
                        ref ArmyRow called = ref world.Armies.Get(army);
                        var head = new ArmyRow
                        {
                            Owner = ruler,
                            Commander = called.Commander,
                            Location = points[p],
                            State = ArmyState.Idle,
                            Supply = Fx16.One,
                            ArrivedOn = world.Date,
                            ReadyOn = world.Date,
                            BusyUntil = world.Date,
                            WaypointIndex = 4,
                            MusteredOn = world.Date,
                        };
                        called.Commander = CharacterId.None;
                        while (nextCommander < commanders.Count && IsNoble(world, commanders[nextCommander]))
                        {
                            nextCommander++;
                        }

                        if (nextCommander < commanders.Count)
                        {
                            called.Commander = commanders[nextCommander++];
                        }

                        court = world.Armies.Create(head);
                    }
                }

                ArmyId arms = court.IsNone ? army : court;
                for (int k = 0; k < 6; k++)
                {
                    if (free[k] > 0)
                    {
                        int pool = UnitClass.Of((RegimentKind)k);
                        int kind = ArmyUnits.DefaultKind(world, rules, arms, pool);
                        ArmyUnits.Add(world, rules, arms, kind, pool, free[k], CountyId.None, CharacterId.None, world.Date, UnitFlags.None);
                    }
                }

                if (!court.IsNone)
                {
                    ref ArmyRow called = ref world.Armies.Get(army);
                    called.Flags |= ArmyFlags.Relief;
                    ArmyAi.Order(ref called, ArmyOrder.Follow, CountyId.None, court);
                    PlacePeople(world, court);
                }

                // 23 §2.4 п. 5: the shires never fold into each other; the latest of them come as a «Подмога» of their own.
                // The called army leaves room for the cards of the court it will join.
                ArmyId late = SplitOverflow(world, rules, army, repeat && world.Armies.Contains(main) ? main : court.IsNone ? army : court, court.IsNone ? 0 : ArmyUnits.Count(world, court));
                ref ArmyRow a = ref world.Armies.Get(army);
                a.ReadyOn = ArmyUnits.LastReady(world, army);
                int slots = NobleSlots(world, cat, ruler, army);
                int n = 0;
                while (n < slots && !a.GetNoble(n).IsNone)
                {
                    n++;
                }

                if (!bishop.IsNone && n < slots && !IsNoble(world, bishop))
                {
                    a.SetNoble(n++, bishop);
                    nobles.Remove(bishop);
                }

                while (n < slots && nobles.Count > 0)
                {
                    if (!a.Carries(nobles[0]) && !IsNoble(world, nobles[0]))
                    {
                        a.SetNoble(n++, nobles[0]);
                    }

                    nobles.RemoveAt(0);
                }

                int total = a.Men + ArmyUnits.PendingMen(world, army, -1);
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Raised, WarId.None, points[p], ruler, a.Commander, total));
                PlacePeople(world, army);
                formed++;
                if (!late.IsNone)
                {
                    ArmyRow l = world.Armies.Get(late);
                    world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Raised, WarId.None, points[p], ruler, l.Commander, ArmyUnits.PendingMen(world, late, -1)));
                    formed++;
                }
            }

            SyncRaisedLevy(world, ruler);
            return formed;
        }

        // 23 §2.4 п. 5: when every shire of a new army is down to one card and the cards are still more than the army may
        // hold, the levy cards that come last leave it as a «Подмога» in muster that follows <paramref name="follow"/>.
        // <paramref name="reserve"/> cards of room are left for the court the army will join. Returns that army (none when
        // the cards fit).
        private static ArmyId SplitOverflow(World world, WarRules rules, ArmyId army, ArmyId follow, int reserve)
        {
            int max = Math.Max(1, rules.Catalog.MaxCards - Math.Max(0, reserve));
            int over = ArmyUnits.Count(world, army) - max;
            if (over <= 0)
            {
                return ArmyId.None;
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            var ids = new List<int>();
            CharacterId lead = CharacterId.None;
            int bestMartial = int.MinValue;
            for (int n = 0; n < over; n++)
            {
                int pick = -1;
                for (int i = 0; i < u.Count; i++)
                {
                    if (u[i].Army != army || u[i].Pool != UnitClass.Levy || u[i].Arrived || ids.Contains(u[i].Id))
                    {
                        continue;
                    }

                    if (pick < 0 || u[i].ReadyOn > u[pick].ReadyOn || (u[i].ReadyOn == u[pick].ReadyOn && u[i].Id > u[pick].Id))
                    {
                        pick = i;
                    }
                }

                if (pick < 0)
                {
                    break;
                }

                ids.Add(u[pick].Id);
                CharacterId l = u[pick].Leader;
                if (!l.IsNone && WarQueries.IsFitForWar(world, l, 0) && !IsCommanding(world, l) && world.Characters.Get(l).Martial > bestMartial)
                {
                    lead = l;
                    bestMartial = world.Characters.Get(l).Martial;
                }
            }

            if (ids.Count == 0 || ids.Count >= ArmyUnits.Count(world, army))
            {
                return ArmyId.None;
            }

            ArmyId relief = ArmyUnits.Split(world, rules, army, ids, lead, ArmyFlags.Relief);
            ref ArmyRow r = ref world.Armies.Get(relief);
            r.State = ArmyState.Mustering;
            ArmyAi.Order(ref r, ArmyOrder.Follow, CountyId.None, follow);
            return relief;
        }

        // The cards of one contingent; returns the bishop who leads the church card (none). The set is the contingent's own
        // (19 §4.3): a vassal's part is raised by his culture (a Cornish king brings «Ополчение», not a West Saxon fyrd), the
        // ruler's domain by the ruler's. A vassal's county is split by its holdings as the ruler's is, and he leads it.
        private static CharacterId AddCountyCards(World world, BalanceTables balance, WarRules rules, UnitSetDef rulerSet, CharacterId ruler, ArmyId army, in MusterPart part)
        {
            UnitCatalog cat = rules.Catalog;
            int menAll = part.Men.FloorToInt();
            if (menAll <= 0)
            {
                return CharacterId.None;
            }

            UnitSetDef set = SetOfPart(world, cat, rulerSet, part);
            GameDate ready = world.Date.AddDays(ReadyDays(cat, part));
            UnitFlags flags = part.Vassal.IsNone ? UnitFlags.None : UnitFlags.FromVassal;
            if (part.Origin.IsNone)
            {
                ArmyUnits.Add(world, rules, army, set.Role[UnitCatalog.Fyrd], UnitClass.Levy, menAll, CountyId.None, part.Vassal, ready, flags);
                return CharacterId.None;
            }

            SplitCounty(world, balance, cat, set, part.Origin, menAll, out int thegns, out int fyrd, out int townMen, out int templeMen);
            CharacterId lead = part.Vassal.IsNone ? CardLeader(world, rules, ruler, part.Origin, false) : part.Vassal;
            CharacterId bishop = templeMen > 0 ? CardLeader(world, rules, ruler, part.Origin, true) : CharacterId.None;
            int kThegns = set.Role[UnitCatalog.Thegns];
            int kFyrd = set.Role[UnitCatalog.Fyrd];
            int kTown = set.Role[UnitCatalog.Town];
            int kChurch = set.Role[UnitCatalog.Church];

            // The fyrd first: when the army has too many cards, a small piece of the shire folds into its own fyrd.
            ArmyUnits.Add(world, rules, army, kFyrd, UnitClass.Levy, fyrd, part.Origin, lead, ready, flags);
            ArmyUnits.Add(world, rules, army, kThegns, UnitClass.Levy, thegns, part.Origin, lead, ready, flags);
            ArmyUnits.Add(world, rules, army, kTown, UnitClass.Levy, townMen, part.Origin, CharacterId.None, ready, flags);
            ArmyUnits.Add(world, rules, army, kChurch, UnitClass.Levy, templeMen, part.Origin, bishop, ready, flags);
            return templeMen > 0 ? bishop : CharacterId.None;
        }

        // Shares of the levy of a county by its holdings (castle — also hillforts and camps; town; temple), of the base levy.
        private static void HoldingShares(World world, BalanceTables balance, CountyId county, out Fx castle, out Fx town, out Fx temple)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            Fx all = Fx.Zero;
            Fx t = Fx.Zero;
            Fx m = Fx.Zero;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId h = c.GetHolding(s);
                if (!world.Holdings.Contains(h))
                {
                    continue;
                }

                HoldingKind kind = world.Holdings.Get(h).Kind;
                if (kind == HoldingKind.Empty)
                {
                    continue;
                }

                Fx levy = balance.Holding(kind).Levy;
                all += levy;
                if (kind == HoldingKind.Town)
                {
                    t += levy;
                }
                else if (kind == HoldingKind.Temple)
                {
                    m += levy;
                }
            }

            if (all <= Fx.Zero)
            {
                castle = Fx.One;
                town = Fx.Zero;
                temple = Fx.Zero;
                return;
            }

            town = t / all;
            temple = m / all;
            castle = Fx.One - town - temple;
        }

        // The leader of a card of a county (19 §4.3.4): the best by martial of the ruler's men whose place is the county —
        // an adult man of the court or a vassal, fit for war, not commanding; a clergyman for the church card.
        private static CharacterId CardLeader(World world, WarRules rules, CharacterId ruler, CountyId county, bool clergy)
        {
            CharacterId best = CharacterId.None;
            int bestMartial = int.MinValue;
            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (c.Location != county || id == ruler || c.IsFemale || !VassalContracts.Serves(world, rules, id, ruler))
                {
                    continue;
                }

                bool isClergy = (c.Flags & CharacterFlags.Clergy) != 0;
                if (isClergy != clergy || !WarQueries.IsFitForWar(world, id, rules.CommanderMinAge) || IsCommanding(world, id)
                    || IsNoble(world, id) || LeadsCard(world, id))
                {
                    continue; // 19 §4.4: one man stands with one army — a noble or the leader of a card elsewhere is taken
                }

                if (c.Martial > bestMartial || (c.Martial == bestMartial && id.Index < best.Index))
                {
                    best = id;
                    bestMartial = c.Martial;
                }
            }

            return best;
        }

        // True when a card of any army is led by the man.
        private static bool LeadsCard(World world, CharacterId id)
        {
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Leader == id)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Merges army <paramref name="other"/> into <paramref name="keep"/> (19 §4.1 <c>Merge</c>; AI, «Подмога», command 59):
        /// the cards fold, the better commander by martial leads, the nobles fill the free slots (the rest go home with the
        /// army's household flags kept by <paramref name="keep"/>), and <paramref name="other"/> is removed.
        /// </summary>
        public static void MergeInto(World world, WarRules rules, ArmyId keep, ArmyId other)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (keep == other || !world.Armies.Contains(keep) || !world.Armies.Contains(other))
            {
                return;
            }

            world.Wars.MusterRules = rules;
            if (!ArmyUnits.FitsMerged(world, rules, keep, other))
            {
                return; // 23 §2.4 п. 5: the shires do not fold into each other — the two stand side by side
            }

            ArmyRow o = world.Armies.Get(other);
            ArmyUnits.Merge(world, rules, keep, other);
            ref ArmyRow k = ref world.Armies.Get(keep);
            if (!rules.Catalog.Enabled)
            {
                k.LevyMen += o.LevyMen;
                for (int t = 0; t < UnitClass.Count - 1; t++)
                {
                    k.SetRegimentMen((RegimentKind)t, k.GetRegimentMen((RegimentKind)t) + o.GetRegimentMen((RegimentKind)t));
                }

                k.RecountMen();
            }

            List<CharacterId> home = HomeScratch;
            home.Clear();
            CharacterId spare = CharacterId.None;
            // The owner at the head of either army keeps the head of the joined one (19 §2.5, §4.6: the king's court joins
            // the first muster and the king leads it; a vassal of better martial does not push him into the nobles).
            bool keepOwner = k.Commander == k.Owner && WarQueries.IsFitForWar(world, k.Commander, 0);
            bool otherOwner = o.Commander == k.Owner && WarQueries.IsFitForWar(world, o.Commander, 0);
            if (otherOwner || (!keepOwner && (!WarQueries.IsFitForWar(world, k.Commander, 0)
                || (WarQueries.IsFitForWar(world, o.Commander, 0) && world.Characters.Get(o.Commander).Martial > world.Characters.Get(k.Commander).Martial))))
            {
                spare = k.Commander;
                k.Commander = o.Commander;
            }
            else
            {
                spare = o.Commander;
            }

            int slots = NobleSlots(world, rules.Catalog, k.Owner, keep);
            for (int ci = 0; ci < 4; ci++)
            {
                CharacterId c = ci < 3 ? o.GetNoble(ci) : spare;
                if (c.IsNone || k.Carries(c))
                {
                    continue;
                }

                bool placed = false;
                for (int i = 0; i < slots && i < 3; i++)
                {
                    if (k.GetNoble(i).IsNone)
                    {
                        k.SetNoble(i, c);
                        placed = true;
                        break;
                    }
                }

                if (!placed)
                {
                    home.Add(c);
                }
            }

            if (k.ReadyOn < o.ReadyOn && k.State == ArmyState.Mustering)
            {
                k.ReadyOn = o.ReadyOn;
            }

            // 23 §2.5: «свой припас» is thirty days from the call of the men themselves. The court joined by its first levy
            // eats what the levy brought; an army that has its day keeps it, and an army of the banners that has eaten its
            // own food gets none from a small Подмога — a card called later does not feed the whole army anew.
            if ((k.Flags & ArmyFlags.Household) != 0 && k.MusteredOn.Days <= 0 && o.MusteredOn.Days > 0)
            {
                k.MusteredOn = o.MusteredOn;
            }

            // The court joined by other men is the army of the banners from now on, not the standing household (19 §4.5).
            if ((o.Flags & ArmyFlags.Household) == 0)
            {
                k.Flags &= ~ArmyFlags.Household;
            }

            CharacterId owner = k.Owner;
            world.Armies.Delete(other);
            SendHome(world, home);
            PlacePeople(world, keep);
            SyncRaisedLevy(world, owner);
        }

        [ThreadStatic]
        private static List<CharacterId>? _home;

        private static List<CharacterId> HomeScratch => _home ??= new List<CharacterId>();

        /// <summary>The standing household (двор) of <paramref name="ruler"/> at <paramref name="county"/>, free to join a muster; none.</summary>
        public static ArmyId HouseholdAt(World world, CharacterId ruler, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Owner == ruler && (a.Flags & ArmyFlags.Household) != 0 && a.Location == county && a.NextCounty.IsNone
                    && a.State != ArmyState.Fighting && a.State != ArmyState.Retreating && world.Wars.Ext.Attack.BattleOf(id) == 0)
                {
                    return id;
                }
            }

            return ArmyId.None;
        }

        /// <summary>
        /// Forms the household of <paramref name="ruler"/> at his capital (19 §4.6, command 61): the free men-at-arms as cards
        /// (the first spear or heavy kind is the court, <c>u.hired</c>), standing, flagged <see cref="ArmyFlags.Household"/>.
        /// Returns the army (none when there is nobody to muster).
        /// </summary>
        public static ArmyId MusterHousehold(World world, WarRules rules, CharacterId ruler)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            CountyId cap = WarQueries.Capital(world, ruler);
            if (!world.Counties.Contains(cap) || !world.Rulers.Contains(ruler))
            {
                return ArmyId.None;
            }

            var free = new int[6];
            int total = 0;
            for (int k = 0; k < 6; k++)
            {
                free[k] = Math.Max(0, MenAtArmsAvailable(rules, world.Rulers.Get(ruler), (RegimentKind)k) - MenAtArmsInField(world, ruler, (RegimentKind)k));
                total += free[k];
            }

            if (total <= 0)
            {
                return ArmyId.None;
            }

            var row = new ArmyRow
            {
                Owner = ruler,
                Commander = WarQueries.IsFitForWar(world, ruler, rules.CommanderMinAge) && !IsCommanding(world, ruler) ? ruler : CharacterId.None,
                Location = cap,
                State = ArmyState.Idle,
                Supply = Fx16.One,
                ArrivedOn = world.Date,
                ReadyOn = world.Date,
                BusyUntil = world.Date,
                WaypointIndex = 4,
                Flags = ArmyFlags.Household,
            };
            ArmyId army = world.Armies.Create(row);
            for (int k = 0; k < 6; k++)
            {
                if (free[k] > 0)
                {
                    int pool = UnitClass.Of((RegimentKind)k);
                    ArmyUnits.Add(world, rules, army, ArmyUnits.DefaultKind(world, rules, army, pool), pool, free[k], cap, ruler, world.Date, UnitFlags.None);
                }
            }

            // The heir rides with the king («вторая персона», secundarius: Asser 29, 38).
            CharacterId heir = MK.Sim.Life.Succession.Preview(world, ruler).Main;
            ref ArmyRow a = ref world.Armies.Get(army);
            if (!heir.IsNone && heir != a.Commander && WarQueries.IsFitForWar(world, heir, rules.KnightMinAge) && !world.Characters.Get(heir).IsFemale && !IsNoble(world, heir))
            {
                a.SetNoble(0, heir);
            }

            PlacePeople(world, army);
            SyncRaisedLevy(world, ruler);
            return army;
        }

        /// <summary>True when <paramref name="id"/> is among the nobles (знать) of an army.</summary>
        public static bool IsNoble(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (id.IsNone)
            {
                return false;
            }

            foreach (ArmyId a in world.Armies)
            {
                if (world.Armies.Get(a).Carries(id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Puts the named men of an army where the army stands (19 §4.4): commander, nobles, leaders of the cards that came.
        /// The leader of a card still on the road stays at home.
        /// </summary>
        public static void PlacePeople(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Armies.Contains(army))
            {
                return;
            }

            CountyId at = world.Armies.Get(army).Location;
            List<CharacterId> people = ArmyUnits.PeopleScratch;
            ArmyUnits.Carried(world, army, people);
            foreach (CharacterId id in people)
            {
                if (world.Characters.Contains(id) && WarQueries.IsLiving(world, id))
                {
                    world.Characters.Get(id).Location = at;
                }
            }
        }

        internal static Fx RealmLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler, int depth)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            if (depth > 16 || !world.Characters.Contains(ruler))
            {
                return Fx.Zero;
            }

            VassalContract contract = world.Rulers.Contains(ruler) ? world.Rulers.Get(ruler).TaxLevel : VassalContract.Balance;
            Fx rate = rules.VassalLevyShare[(int)contract];
            Fx sum = Fx.Zero;
            ReadOnlySpan<TitleId> titles = world.Indexes.TitlesOf(world, ruler);
            for (int i = 0; i < titles.Length; i++)
            {
                if (world.Titles.Get(titles[i]).Tier != TitleTier.County)
                {
                    continue;
                }

                CountyId c = RealmSetup.CountyOfTitle(world, titles[i]);
                if (!world.Counties.Contains(c))
                {
                    continue;
                }

                Fx levy = WarMath.CountyLevy(world, balance, rules, c);
                sum += world.Counties.Get(c).Tenure == CountyTenure.Abstract ? levy * rate : levy;
            }

            ReadOnlySpan<CharacterId> vassals = world.Indexes.VassalsOf(world, ruler);
            for (int i = 0; i < vassals.Length; i++)
            {
                Fx his = VassalContracts.LevyShare(world, balance, rules, vassals[i], ruler, contract);
                if (his > Fx.Zero)
                {
                    sum += RealmLevy(world, balance, rules, vassals[i], depth + 1) * his;
                }
            }

            return sum;
        }

        /// <summary>A living vassal may send its share to the liege, unless it is at war with it (a war of independence, 05 §15.5); how much — <see cref="VassalContracts.LevyShare"/>.</summary>
        public static bool SendsLevy(World world, CharacterId vassal, CharacterId liege)
            => WarQueries.IsLiving(world, vassal) && (world.Wars.Wars.Count == 0 || WarQueries.EnemyWar(world, vassal, liege).IsNone);
    }
    /// <summary>«Повод» — why a ruler may call the banners (23 §2.1).</summary>
    public enum MusterCause : byte
    {
        /// <summary>No cause: «Пока мир — звать некого».</summary>
        None = 0,

        /// <summary><c>war</c>: the ruler is a side of a war.</summary>
        War = 1,

        /// <summary><c>threat</c>: the Great Army or its foragers are near the domain, and there is no war with it.</summary>
        Threat = 2,
    }

    /// <summary>«Созвать знамёна» today (23 §2.2, §2.4): whether it may be ordered, whether it is worth offering, and what stands where.</summary>
    public readonly struct MusterStatus
    {
        /// <summary>Creates the status.</summary>
        public MusterStatus(MusterCause cause, int full, int home, int field, string? refusal, bool show, bool repeat, ArmyId main)
        {
            CauseKind = cause;
            Full = full;
            Home = home;
            Field = field;
            Refusal = refusal;
            Show = show;
            Repeat = repeat;
            Main = main;
        }

        /// <summary>«Повод» (23 §2.1): the ruler is at war, or the Great Army is near.</summary>
        public bool Cause => CauseKind != MusterCause.None;

        /// <summary>Which «Повод» it is: none, a war, or the Great Army near with no war.</summary>
        public MusterCause CauseKind { get; }

        /// <summary>The full levy of the realm, men.</summary>
        public int Full { get; }

        /// <summary>Levy men at home, free to be called (the sum of the shires).</summary>
        public int Home { get; }

        /// <summary>Levy men in the field, come and on the road.</summary>
        public int Field { get; }

        /// <summary>The refusal of command 21 today; null when the call may be ordered.</summary>
        public string? Refusal { get; }

        /// <summary>The call may be ordered.</summary>
        public bool CanMuster => Refusal == null;

        /// <summary>
        /// The sign «Созвать знамёна» stands (23 §2.2): there is a cause, the call may be ordered and at home there is at
        /// least <c>muster.offer_min_home_share</c> of the full levy, and no less than one card.
        /// </summary>
        public bool Show { get; }

        /// <summary>A «войско знамён» is in the field: the call comes as a «Подмога».</summary>
        public bool Repeat { get; }

        /// <summary>The main army the «Подмога» would follow; none on the first call or when there is no such army.</summary>
        public ArmyId Main { get; }
    }

    /// <summary>A contingent of the muster plan (19 §3.3, §4.5): where it gathers, how many, in how many days, which cards.</summary>
    public readonly struct MusterPlanRow
    {
        /// <summary>Creates a row.</summary>
        public MusterPlanRow(CountyId point, CountyId origin, CharacterId vassal, int men, int days, int thegnsKind, int thegns, int fyrdKind, int fyrd, int townKind, int town, int churchKind, int church)
        {
            Point = point;
            Origin = origin;
            Vassal = vassal;
            Men = men;
            Days = days;
            ThegnsKind = thegnsKind;
            Thegns = thegns;
            FyrdKind = fyrdKind;
            Fyrd = fyrd;
            TownKind = townKind;
            Town = town;
            ChurchKind = churchKind;
            Church = church;
        }

        /// <summary>Muster point.</summary>
        public CountyId Point { get; }

        /// <summary>County of the levy; none for the abstract holdings.</summary>
        public CountyId Origin { get; }

        /// <summary>The vassal who sends it; none for the ruler's own.</summary>
        public CharacterId Vassal { get; }

        /// <summary>Men.</summary>
        public int Men { get; }

        /// <summary>Days until the cards reach the point.</summary>
        public int Days { get; }

        /// <summary>Kind of the thegns card.</summary>
        public int ThegnsKind { get; }

        /// <summary>Men of the thegns card.</summary>
        public int Thegns { get; }

        /// <summary>Kind of the fyrd card.</summary>
        public int FyrdKind { get; }

        /// <summary>Men of the fyrd card.</summary>
        public int Fyrd { get; }

        /// <summary>Kind of the town card.</summary>
        public int TownKind { get; }

        /// <summary>Men of the town card.</summary>
        public int Town { get; }

        /// <summary>Kind of the church card.</summary>
        public int ChurchKind { get; }

        /// <summary>Men of the church card.</summary>
        public int Church { get; }
    }
}
