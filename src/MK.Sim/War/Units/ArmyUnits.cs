using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>Kind flags of an army (19 §4.5–4.6, hashed in <see cref="ArmyRow.Flags"/>).</summary>
    [Flags]
    public enum ArmyFlags : byte
    {
        /// <summary>A field army.</summary>
        None = 0,

        /// <summary>The ruler's household (двор): stands in peace, is not «войско в поле» for <c>raise_army</c>.</summary>
        Household = 1,

        /// <summary>«Подмога»: the cards that had not come when the main army marched; follows it.</summary>
        Relief = 2,

        /// <summary>«Стража края»: the thegns and fyrd of a shire raised in peace (19 §3.3).</summary>
        Guard = 4,
    }

    /// <summary>
    /// The army as a deck of unit cards (19 §4.1). Every change of men made through these functions keeps the cards and the
    /// class counters of <see cref="ArmyRow"/> equal: the counters hold the men of the cards that have <see cref="UnitFlags.Arrived"/>,
    /// by <see cref="ArmyUnitRow.Pool"/>. Code of the war core that still edits the counters directly (attrition, sieges, raids,
    /// the battle losses until the dice battle of part 2) is reconciled by <see cref="Reconcile"/>: a lower counter is a loss laid
    /// on the cards of its pool by <see cref="ApplyLosses"/>, a higher one is added to the largest card of the pool (a new combined
    /// card when there is none). Deterministic: cards in creation order, ties by the lower id.
    /// </summary>
    public static class ArmyUnits
    {
        [ThreadStatic]
        private static List<int>? _idx;

        [ThreadStatic]
        private static List<ArmyId>? _touched;

        [ThreadStatic]
        private static List<CharacterId>? _people;

        /// <summary>Scratch list of people for the daily passes (one per thread; not state).</summary>
        internal static List<CharacterId> PeopleScratch => _people ??= new List<CharacterId>();

        /// <summary>«Бессрочно»: the end of service of a card without a term.</summary>
        public static readonly GameDate Forever = new GameDate(GameDate.MaxDays);

        /// <summary>True when cards are made in this world (the balance has <c>units.yaml</c>).</summary>
        public static bool Enabled(WarRules? rules) => rules != null && rules.Catalog.Enabled;

        /// <summary>Indexes in <see cref="WarState.Units"/> of the cards of an army, in creation order.</summary>
        public static void Of(World world, ArmyId army, List<int> into)
        {
            if (world is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(into));
            }

            into.Clear();
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army)
                {
                    into.Add(i);
                }
            }
        }

        /// <summary>Number of cards of an army.</summary>
        public static int Count(World world, ArmyId army)
        {
            int n = 0;
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                n += u[i].Army == army ? 1 : 0;
            }

            return n;
        }

        /// <summary>Index of the card with id <paramref name="id"/>; −1.</summary>
        public static int IndexOfId(World world, int id)
        {
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Men of the cards of an army that have not come yet, of a pool (−1: all pools).</summary>
        public static int PendingMen(World world, ArmyId army, int pool)
        {
            int n = 0;
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && !u[i].Arrived && (pool < 0 || u[i].Pool == pool))
                {
                    n += u[i].Men;
                }
            }

            return n;
        }

        /// <summary>Men of the cards still on the road that will have come by <paramref name="by"/>.</summary>
        public static int PendingMenBy(World world, ArmyId army, GameDate by)
        {
            int n = 0;
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && !u[i].Arrived && u[i].ReadyOn <= by)
                {
                    n += u[i].Men;
                }
            }

            return n;
        }

        /// <summary>Last day a card of the army comes (today when all have come).</summary>
        public static GameDate LastReady(World world, ArmyId army)
        {
            GameDate last = world.Date;
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && !u[i].Arrived && u[i].ReadyOn > last)
                {
                    last = u[i].ReadyOn;
                }
            }

            return last;
        }

        /// <summary>
        /// Adds a card to an army. A card whose day has come is counted at once (<see cref="UnitFlags.Arrived"/>) and the army's
        /// counters grow; else it comes later (<see cref="Daily"/>). The service term runs from <paramref name="readyOn"/>.
        /// Returns the card id (0 when the men are 0 or cards are not made).
        /// </summary>
        public static int Add(World world, WarRules rules, ArmyId army, int kind, int pool, int men, CountyId origin, CharacterId leader, GameDate readyOn, UnitFlags flags)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            UnitKindDef? def = rules.Catalog.Kind(kind);
            if (def == null || men <= 0 || !world.Armies.Contains(army))
            {
                return 0;
            }

            bool arrived = readyOn <= world.Date;
            var row = new ArmyUnitRow
            {
                Id = world.Wars.NextUnitId++,
                Army = army,
                Kind = (ushort)kind,
                Men = men,
                MenMax = men,
                Origin = origin,
                Leader = leader,
                ReadyOn = readyOn,
                ServeUntil = def.ServeDays > 0 ? readyOn.AddDays(def.ServeDays) : Forever,
                Flags = flags | (arrived ? UnitFlags.Arrived : UnitFlags.None),
                Pool = (byte)pool,
                Col = ArmyUnitRow.NoPlace,
                EnteredRound = ArmyUnitRow.NoPlace,
                March = ArmyUnitRow.NoPlace,
            };
            world.Wars.Units.Add(row);
            if (arrived)
            {
                ref ArmyRow a = ref world.Armies.Get(army);
                AddToPool(ref a, pool, men);
                a.RecountMen();
            }

            Compact(world, rules, army);
            return row.Id;
        }

        private static void AddToPool(ref ArmyRow a, int pool, int men)
        {
            if (pool == UnitClass.Levy)
            {
                a.LevyMen += men;
            }
            else
            {
                RegimentKind k = UnitClass.Kind(pool);
                a.SetRegimentMen(k, a.GetRegimentMen(k) + men);
            }
        }

        private static int PoolMen(in ArmyRow a, int pool) => pool == UnitClass.Levy ? a.LevyMen : a.GetRegimentMen(UnitClass.Kind(pool));

        /// <summary>Sets the class counters of an army to the men of its arrived cards (no-op for an army without cards).</summary>
        public static void Recount(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Span<int> pools = stackalloc int[UnitClass.Count];
            bool any = false;
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army)
                {
                    any = true;
                    if (u[i].Arrived)
                    {
                        pools[u[i].Pool] += u[i].Men;
                    }
                }
            }

            if (!any || !world.Armies.Contains(army))
            {
                return;
            }

            ref ArmyRow a = ref world.Armies.Get(army);
            a.LevyMen = pools[UnitClass.Levy];
            for (int k = 0; k < UnitClass.Count - 1; k++)
            {
                a.SetRegimentMen((RegimentKind)k, pools[k + 1]);
            }

            a.RecountMen();
        }

        /// <summary>
        /// Lays a loss of <paramref name="lossMen"/> on the arrived cards of a pool of an army (−1: all pools), in proportion to
        /// men × the kind's loss multiplier; the remainder by the largest shares, ties by the lower id. The sum is exact, no card
        /// goes below zero; empty cards are removed. Counters are not touched (the caller's counters already show the loss).
        /// </summary>
        public static int ApplyLosses(World world, WarRules rules, ArmyId army, int pool, int lossMen)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            List<int> idx = _idx ??= new List<int>();
            idx.Clear();
            long total = 0;
            int men = 0;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && u[i].Arrived && (pool < 0 || u[i].Pool == pool) && u[i].Men > 0)
                {
                    idx.Add(i);
                    total += Weight(rules, u[i]);
                    men += u[i].Men;
                }
            }

            int loss = Math.Min(lossMen, men);
            if (loss <= 0 || total <= 0)
            {
                return 0;
            }

            Span<int> take = idx.Count <= 64 ? stackalloc int[idx.Count] : new int[idx.Count];
            Span<long> rem = idx.Count <= 64 ? stackalloc long[idx.Count] : new long[idx.Count];
            int given = 0;
            for (int k = 0; k < idx.Count; k++)
            {
                long w = Weight(rules, u[idx[k]]) * loss;
                take[k] = (int)Math.Min(u[idx[k]].Men, w / total);
                rem[k] = w % total;
                given += take[k];
            }

            while (given < loss)
            {
                int best = -1;
                for (int k = 0; k < idx.Count; k++)
                {
                    if (take[k] >= u[idx[k]].Men)
                    {
                        continue;
                    }

                    if (best < 0 || rem[k] > rem[best] || (rem[k] == rem[best] && u[idx[k]].Id < u[idx[best]].Id))
                    {
                        best = k;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                take[best]++;
                rem[best] = -1;
                given++;
            }

            for (int k = 0; k < idx.Count; k++)
            {
                ArmyUnitRow r = u[idx[k]];
                r.Men -= take[k];
                u[idx[k]] = r;
            }

            RemoveEmpty(world, army);
            return given;
        }

        // men × loss multiplier in hundredths (integer weights: exact and deterministic).
        private static long Weight(WarRules rules, in ArmyUnitRow r)
        {
            UnitKindDef? d = rules.Catalog.Kind(r.Kind);
            long m = d == null ? 100 : Math.Max(1, (d.LossMult * 100).RoundToInt());
            return r.Men * m;
        }

        /// <summary>
        /// A card loses <paramref name="men"/> in a battle (22 §4.10 п. 4: the losses go by card). Only the card changes: the
        /// caller takes the same men from the counter of <paramref name="pool"/> of the army and records them. Returns the
        /// men taken (0 when the card is gone, has left the army or has not come).
        /// </summary>
        public static int Lose(World world, ArmyId army, int unitId, int men, out int pool)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            pool = 0;
            int k = unitId > 0 ? IndexOfId(world, unitId) : -1;
            if (k < 0 || men <= 0)
            {
                return 0;
            }

            ArmyUnitRow r = world.Wars.Units[k];
            if (r.Army != army || !r.Arrived)
            {
                return 0;
            }

            int lost = Math.Min(r.Men, men);
            r.Men -= lost;
            world.Wars.Units[k] = r;
            pool = r.Pool;
            return lost;
        }

        /// <summary>Removes the cards of <paramref name="army"/> that have no men left.</summary>
        public static void DropEmpty(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            RemoveEmpty(world, army);
        }

        private static void RemoveEmpty(World world, ArmyId army)
        {
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = u.Count - 1; i >= 0; i--)
            {
                if (u[i].Army == army && u[i].Men <= 0)
                {
                    u.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Brings the cards of an army in line with its counters (the changes made by code outside this class): per pool a lower
        /// counter is a loss on the cards, a higher one is added to the largest arrived card of the pool, or to a new combined card
        /// of the pool's default kind. No-op when cards are not made.
        /// </summary>
        public static void Reconcile(World world, WarRules rules, ArmyId army)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!Enabled(rules) || !world.Armies.Contains(army))
            {
                return;
            }

            Span<int> have = stackalloc int[UnitClass.Count];
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && u[i].Arrived)
                {
                    have[u[i].Pool] += u[i].Men;
                }
            }

            ArmyRow a = world.Armies.Get(army);
            for (int p = 0; p < UnitClass.Count; p++)
            {
                int want = PoolMen(a, p);
                if (want < have[p])
                {
                    ApplyLosses(world, rules, army, p, have[p] - want);
                }
                else if (want > have[p])
                {
                    int best = -1;
                    for (int i = 0; i < u.Count; i++)
                    {
                        if (u[i].Army == army && u[i].Arrived && u[i].Pool == p && (best < 0 || u[i].Men > u[best].Men))
                        {
                            best = i;
                        }
                    }

                    if (best >= 0)
                    {
                        ArmyUnitRow r = u[best];
                        r.Men += want - have[p];
                        r.MenMax = Math.Max(r.MenMax, r.Men);
                        u[best] = r;
                    }
                    else
                    {
                        int kind = DefaultKind(world, rules, army, p);
                        if (kind >= 0)
                        {
                            UnitKindDef def = rules.Catalog.Kinds[kind];
                            u.Add(new ArmyUnitRow
                            {
                                Id = world.Wars.NextUnitId++,
                                Army = army,
                                Kind = (ushort)kind,
                                Men = want - have[p],
                                MenMax = want - have[p],
                                Origin = CountyId.None,
                                Leader = CharacterId.None,
                                ReadyOn = world.Date,
                                ServeUntil = def.ServeDays > 0 ? world.Date.AddDays(def.ServeDays) : Forever,
                                Flags = UnitFlags.Arrived,
                                Pool = (byte)p,
                                Col = ArmyUnitRow.NoPlace,
                                EnteredRound = ArmyUnitRow.NoPlace,
                                March = ArmyUnitRow.NoPlace,
                            });
                        }
                    }
                }
            }

            Compact(world, rules, army);
        }

        /// <summary>
        /// Kind of a combined card of a pool for an army (19 §4.2): a raid band for raids, the household for the heavy and
        /// spear men-at-arms (once per army), archers, the fyrd for the levy; a kind of the class for the others, when given out
        /// this year; else the household. −1 when the catalogue has none.
        /// </summary>
        public static int DefaultKind(World world, WarRules rules, ArmyId army, int pool)
        {
            UnitCatalog cat = rules.Catalog;
            CharacterId owner = world.Armies.Contains(army) ? world.Armies.Get(army).Owner : CharacterId.None;
            int culture = world.Characters.Contains(owner) ? world.Characters.Get(owner).Culture : 0;
            UnitSetDef? set = cat.SetOf(culture);
            if (set == null)
            {
                return -1;
            }

            if (world.Wars.Ext.IsRaidArmy(army))
            {
                return pool == UnitClass.Of(RegimentKind.Archers) ? set.Role[UnitCatalog.Archers] : set.Role[UnitCatalog.Raid];
            }

            if (pool == UnitClass.Levy)
            {
                return set.Role[UnitCatalog.Fyrd];
            }

            RegimentKind k = UnitClass.Kind(pool);
            switch (k)
            {
                case RegimentKind.Archers:
                    return set.Role[UnitCatalog.Archers];
                case RegimentKind.Spearmen:
                case RegimentKind.HeavyInfantry:
                    return HasKind(world, army, set.Role[UnitCatalog.Household]) ? set.Role[UnitCatalog.Fyrd] : set.Role[UnitCatalog.Household];
                default:
                    for (int i = 0; i < cat.Kinds.Count; i++)
                    {
                        if (cat.Kinds[i].Class == pool && cat.Kinds[i].AvailableIn(world.Date.Year))
                        {
                            return i;
                        }
                    }

                    return set.Role[UnitCatalog.Household];
            }
        }

        private static bool HasKind(World world, ArmyId army, int kind)
        {
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && u[i].Kind == kind)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// At most <see cref="UnitCatalog.MaxCards"/> cards (19 §4.1, 23 §2.4 п. 5): the smallest card goes into the biggest
        /// card of its own shire (same origin, same pool, both come or both on the road), which keeps its kind, shire and
        /// leader. Cards of different shires never fold; the cards with no shire («Дальние держания») fold among themselves.
        /// </summary>
        public static void Compact(World world, WarRules rules, ArmyId army) => Compact(world, rules, army, false);

        /// <summary>Like <see cref="Compact(World, WarRules, ArmyId)"/>; with <paramref name="foldEqual"/> equal cards fold first (merging armies).</summary>
        public static void Compact(World world, WarRules rules, ArmyId army, bool foldEqual)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count && foldEqual; i++)
            {
                if (u[i].Army != army)
                {
                    continue;
                }

                for (int j = u.Count - 1; j > i; j--)
                {
                    if (u[j].Army == army && Same(u[i], u[j]))
                    {
                        ArmyUnitRow r = u[i];
                        r.Men += u[j].Men;
                        r.MenMax += u[j].MenMax;
                        r.ServeUntil = r.ServeUntil < u[j].ServeUntil ? r.ServeUntil : u[j].ServeUntil;
                        u[i] = r;
                        u.RemoveAt(j);
                    }
                }
            }

            int max = Math.Max(1, rules.Catalog.MaxCards);
            for (int guard = 0; guard < 64 && Count(world, army) > max; guard++)
            {
                // The smallest card that has a card of its own shire to go to folds first; a card alone in its kind and the
                // thegns of a shire (the select men, 19 §4.2) only when nothing else is left.
                int small = -1;
                int into = -1;
                for (int i = 0; i < u.Count; i++)
                {
                    if (u[i].Army != army || (small >= 0 && FoldOrder(rules, u, i) >= FoldOrder(rules, u, small)))
                    {
                        continue;
                    }

                    int best = -1;
                    for (int k = 0; k < u.Count; k++)
                    {
                        if (k != i && u[k].Army == army && SameShire(u[k], u[i]) && (best < 0 || u[k].Men > u[best].Men))
                        {
                            best = k;
                        }
                    }

                    if (best >= 0)
                    {
                        small = i;
                        into = best;
                    }
                }

                if (small < 0 || into < 0)
                {
                    break;
                }

                ArmyUnitRow t = u[into];
                t.Men += u[small].Men;
                t.MenMax += u[small].MenMax;
                t.ReadyOn = t.ReadyOn > u[small].ReadyOn ? t.ReadyOn : u[small].ReadyOn;
                u[into] = t;
                u.RemoveAt(small);
            }
        }

        // Cards that may fold into one (23 §2.4 п. 5): one shire, one pool, both come or both on the road.
        private static bool SameShire(in ArmyUnitRow a, in ArmyUnitRow b) => a.Origin == b.Origin && a.Pool == b.Pool && a.Arrived == b.Arrived;

        /// <summary>
        /// True when the cards of <paramref name="other"/> can join <paramref name="keep"/> within
        /// <see cref="UnitCatalog.MaxCards"/> (23 §2.4 п. 5): after every shire has folded into one card of each pool, come
        /// and on the road apart. Always true when cards are not made.
        /// </summary>
        public static bool FitsMerged(World world, WarRules rules, ArmyId keep, ArmyId other)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!Enabled(rules))
            {
                return true;
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            int groups = 0;
            int mine = 0;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army != keep && u[i].Army != other)
                {
                    continue;
                }

                mine += u[i].Army == keep ? 1 : 0;
                bool first = true;
                for (int k = 0; k < i && first; k++)
                {
                    first = (u[k].Army != keep && u[k].Army != other) || !SameShire(u[k], u[i]);
                }

                groups += first ? 1 : 0;
            }

            // An army that already holds more cards than the rule allows (made before the rule) is not held back by it.
            return groups <= Math.Max(Math.Max(1, rules.Catalog.MaxCards), mine);
        }

        private static long FoldOrder(WarRules rules, List<ArmyUnitRow> units, int index)
        {
            ArmyUnitRow u = units[index];
            UnitSetDef saxon = rules.Catalog.Sets.Count > 0 ? rules.Catalog.Sets[0] : null!;
            bool select = saxon != null && u.Kind == saxon.Role[UnitCatalog.Thegns];

            // The only card of its kind (the Cornish among the fyrds of Wessex) keeps its name while others can fold together.
            bool alone = true;
            for (int i = 0; i < units.Count && alone; i++)
            {
                alone = i == index || units[i].Army != u.Army || units[i].Kind != u.Kind || units[i].Pool != u.Pool || units[i].Arrived != u.Arrived;
            }

            return (select ? 1L << 33 : 0L) + (alone ? 1L << 32 : 0L) + u.Men;
        }

        private static bool Same(in ArmyUnitRow a, in ArmyUnitRow b)
            => a.Kind == b.Kind && a.Origin == b.Origin && a.Leader == b.Leader && a.Pool == b.Pool && a.Arrived == b.Arrived
               && (a.Arrived || a.ReadyOn == b.ReadyOn);

        /// <summary>
        /// Moves every card of <paramref name="from"/> into <paramref name="into"/> (equal cards fold) and recounts both; the
        /// counters of <paramref name="into"/> grow by the arrived men. The army <paramref name="from"/> is not deleted.
        /// </summary>
        public static void Merge(World world, WarRules rules, ArmyId into, ArmyId from)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            Reconcile(world, rules, into);
            Reconcile(world, rules, from);
            List<ArmyUnitRow> u = world.Wars.Units;

            // 23 §4.1: the joined army keeps its строй, the cards that come have no place in it yet; an army without a строй takes
            // the one of those who join it.
            bool takes = false;
            if (world.Armies.Contains(into) && world.Armies.Contains(from) && world.Armies.Get(into).Formation == 0)
            {
                takes = true;
                world.Armies.Get(into).Formation = world.Armies.Get(from).Formation;
            }

            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == from)
                {
                    ArmyUnitRow r = u[i];
                    r.Army = into;
                    r.March = takes ? r.March : ArmyUnitRow.NoPlace;
                    u[i] = r;
                }
            }

            if (!Enabled(rules))
            {
                return;
            }

            Compact(world, rules, into, true);
            Recount(world, into);
            if (world.Armies.Contains(from))
            {
                ref ArmyRow f = ref world.Armies.Get(from);
                f.LevyMen = 0;
                for (int k = 0; k < UnitClass.Count - 1; k++)
                {
                    f.SetRegimentMen((RegimentKind)k, 0);
                }

                f.RecountMen();
            }
        }

        /// <summary>
        /// Splits the cards <paramref name="unitIds"/> off <paramref name="army"/> into a new army at the same place (19 §10.6,
        /// command 60): standing, no order, its commander given by the caller. Returns the new army.
        /// </summary>
        public static ArmyId Split(World world, WarRules rules, ArmyId army, IReadOnlyList<int> unitIds, CharacterId commander, ArmyFlags flags)
        {
            if (world is null || rules is null || unitIds is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(unitIds));
            }

            Reconcile(world, rules, army);
            ArmyRow a = world.Armies.Get(army);
            var row = new ArmyRow
            {
                Owner = a.Owner,
                Commander = commander,
                Location = a.Location,
                State = a.State == ArmyState.Mustering ? ArmyState.Mustering : ArmyState.Idle,
                Supply = a.Supply,
                ArrivedOn = a.ArrivedOn,
                ReadyOn = a.ReadyOn,
                BusyUntil = a.BusyUntil,
                WaypointIndex = 4,
                Flags = flags,
                MusteredOn = a.MusteredOn, // 23 §2.5: the part split off at the muster point eats the same own food
                Formation = a.Formation, // 23 §4.1: both parts stand as the army stood
            };
            ArmyId id = world.Armies.Create(row);
            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && Contains(unitIds, u[i].Id))
                {
                    ArmyUnitRow r = u[i];
                    r.Army = id;
                    u[i] = r;
                }
            }

            Recount(world, army);
            Recount(world, id);
            ZeroIfEmpty(world, army);
            ZeroIfEmpty(world, id);
            ref ArmyRow n = ref world.Armies.Get(id);
            n.ReadyOn = LastReady(world, id);
            return id;
        }

        private static void ZeroIfEmpty(World world, ArmyId army)
        {
            if (Count(world, army) > 0 || !world.Armies.Contains(army))
            {
                return;
            }

            ref ArmyRow a = ref world.Armies.Get(army);
            a.LevyMen = 0;
            for (int k = 0; k < UnitClass.Count - 1; k++)
            {
                a.SetRegimentMen((RegimentKind)k, 0);
            }

            a.RecountMen();
        }

        private static bool Contains(IReadOnlyList<int> ids, int id)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Removes the cards of an army (it is disbanded or destroyed).</summary>
        public static void Delete(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = u.Count - 1; i >= 0; i--)
            {
                if (u[i].Army == army)
                {
                    u.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// The daily step (19 §4.1, §4.4–4.5): cards of vanished armies go; each army is reconciled with its counters; cards whose
        /// day has come join (counters grow); cards past their term are marked «Срок вышел».
        /// </summary>
        public static void Daily(World world, WarRules rules)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = u.Count - 1; i >= 0; i--)
            {
                if (!world.Armies.Contains(u[i].Army))
                {
                    u.RemoveAt(i);
                }
            }

            if (!Enabled(rules))
            {
                return;
            }

            foreach (ArmyId id in world.Armies)
            {
                Reconcile(world, rules, id);
            }

            bool any = false;
            for (int i = 0; i < u.Count; i++)
            {
                ArmyUnitRow r = u[i];
                bool change = false;
                if (!r.Arrived && r.ReadyOn <= world.Date)
                {
                    r.Flags |= UnitFlags.Arrived;
                    ref ArmyRow a = ref world.Armies.Get(r.Army);
                    AddToPool(ref a, r.Pool, r.Men);
                    a.RecountMen();
                    change = true;
                    any = true;
                }

                if ((r.Flags & UnitFlags.Overdue) == 0 && r.Arrived && world.Date > r.ServeUntil)
                {
                    r.Flags |= UnitFlags.Overdue;
                    change = true;
                }

                if (change)
                {
                    u[i] = r;
                }
            }

            if (any)
            {
                foreach (ArmyId id in world.Armies)
                {
                    Compact(world, rules, id);
                }
            }
        }

        /// <summary>
        /// Monthly (19 §4.2, «Срок вышел»): of a card with the «term» trait past its term, a tenth of the men goes home each month
        /// (at least one). Counters follow. Returns the men gone.
        /// </summary>
        public static int Monthly(World world, WarRules rules)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!Enabled(rules))
            {
                return 0;
            }

            int gone = 0;
            List<ArmyUnitRow> u = world.Wars.Units;
            List<ArmyId> touched = _touched ??= new List<ArmyId>();
            touched.Clear();
            for (int i = 0; i < u.Count; i++)
            {
                ArmyUnitRow r = u[i];
                UnitKindDef? d = rules.Catalog.Kind(r.Kind);
                if (d == null || (r.Flags & UnitFlags.Overdue) == 0 || !d.Has("term") || r.Men <= 0)
                {
                    continue;
                }

                int leave = Math.Max(1, (r.Men + 9) / 10);
                r.Men -= Math.Min(leave, r.Men);
                gone += leave;
                u[i] = r;
                if (!touched.Contains(r.Army))
                {
                    touched.Add(r.Army);
                }
            }

            foreach (ArmyId a in touched)
            {
                RemoveEmpty(world, a);
                Recount(world, a);
                ZeroIfEmpty(world, a);
            }

            return gone;
        }

        /// <summary>The named men of an army whose place is the army's (19 §4.4): commander, nobles, leaders of arrived cards.</summary>
        public static void Carried(World world, ArmyId army, List<CharacterId> into)
        {
            into.Clear();
            ArmyRow a = world.Armies.Get(army);
            AddPerson(into, a.Commander);
            for (int i = 0; i < 3; i++)
            {
                AddPerson(into, a.GetNoble(i));
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && u[i].Arrived)
                {
                    AddPerson(into, u[i].Leader);
                }
            }
        }

        private static void AddPerson(List<CharacterId> into, CharacterId c)
        {
            if (!c.IsNone && !into.Contains(c))
            {
                into.Add(c);
            }
        }
    }
}
