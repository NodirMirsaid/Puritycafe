using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// «В поле из шира» (23 §2.4 п. 1, §7.1): the men of all the levy cards of one source of a ruler in all his armies —
    /// come and on the road, banners, local levy and guard together. Rows with no men are not kept.
    /// </summary>
    public struct ShireOutRow : IHashableRow
    {
        /// <summary>The ruler whose armies hold the men.</summary>
        public CharacterId Owner;

        /// <summary>The source: a county of the domain, the capital county of a vassal, or none — «Дальние держания».</summary>
        public CountyId County;

        /// <summary>Men in the field.</summary>
        public int Men;

        /// <inheritdoc/>
        public readonly void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(Owner.Packed);
            hash.Append(County.Packed);
            hash.Append(Men);
        }
    }

    /// <summary>One source of men of a ruler (23 §2.4 п. 1) with what it can give today.</summary>
    public readonly struct ShireSource
    {
        /// <summary>Creates a source whose men at home are its scaled levy less the men in the field.</summary>
        public ShireSource(CountyId shire, CharacterId vassal, Fx levy, Fx scaled, int fieldMen)
            : this(shire, vassal, levy, scaled, fieldMen, Math.Max(0, scaled.FloorToInt() - fieldMen), 0)
        {
        }

        /// <summary>Creates a source with the men at home named (never more than the scaled levy less the men in the field).</summary>
        public ShireSource(CountyId shire, CharacterId vassal, Fx levy, Fx scaled, int fieldMen, int home, int minCall)
        {
            Shire = shire;
            Vassal = vassal;
            Levy = levy;
            Scaled = scaled;
            Field = fieldMen;
            Home = Math.Max(0, Math.Min(home, scaled.FloorToInt() - fieldMen));
            Call = Home < minCall && Home < scaled.FloorToInt() ? 0 : Home;
        }

        /// <summary>The shire: a county of the domain, the capital county of a vassal; none — «Дальние держания».</summary>
        public CountyId Shire { get; }

        /// <summary>The vassal who sends the men; none for the ruler's own shires and the far holdings of the crown.</summary>
        public CharacterId Vassal { get; }

        /// <summary>The levy of the source at full strength.</summary>
        public Fx Levy { get; }

        /// <summary>The levy less the source's share of the lost and the scattered men of the realm.</summary>
        public Fx Scaled { get; }

        /// <summary>Men of the source in the field.</summary>
        public int Field { get; }

        /// <summary>
        /// «Остаток шира»: men of the source at home today — the scaled levy less the men in the field, and, all the
        /// shires together, no more than the realm has alive and at home.
        /// </summary>
        public int Home { get; }

        /// <summary>
        /// Men who answer «Созвать знамёна» today: <see cref="Home"/>, but a remainder of a shire smaller than one card
        /// (<c>muster.min_card_men</c>) stays at home until it grows into a card.
        /// </summary>
        public int Call { get; }

        /// <summary>The contingent of a muster: the whole scaled levy while the shire is whole and at home, else the men who answer.</summary>
        internal Fx Part => Field == 0 && Call == Scaled.FloorToInt() ? Scaled : Fx.FromInt(Call);
    }

    /// <summary>
    /// The account of men by shires (23 §2.4): the sources of a ruler, the men of each in the field
    /// (<see cref="WarState.ShireOut"/>) and at home, the main army and the «войско знамён».
    /// </summary>
    public static class Shires
    {
        [ThreadStatic]
        private static List<ShireOutRow>? _acc;

        [ThreadStatic]
        private static List<ArmyId>? _own;

        /// <summary>
        /// The source a levy card of <paramref name="ruler"/> with the origin <paramref name="origin"/> is counted to: a
        /// county of his own domain — itself; a county under one of his vassals — the capital county of that vassal;
        /// anything else (no origin, a far holding, a county out of the realm) — none, «Дальние держания».
        /// </summary>
        public static CountyId SourceOf(World world, CharacterId ruler, CountyId origin)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (origin.IsNone || !world.Counties.Contains(origin))
            {
                return CountyId.None;
            }

            CharacterId holder = WarQueries.CountyHolder(world, origin);
            if (holder == ruler)
            {
                return world.Counties.Get(origin).Tenure == CountyTenure.Direct ? origin : CountyId.None;
            }

            CharacterId cur = holder;
            for (int steps = 0; steps <= world.Characters.Count && world.Characters.Contains(cur); steps++)
            {
                CharacterId up = world.Characters.Get(cur).Liege;
                if (up == ruler)
                {
                    CountyId cap = WarQueries.Capital(world, cur);
                    return world.Counties.Contains(cap) ? cap : CountyId.None;
                }

                if (up.IsNone)
                {
                    break;
                }

                cur = up;
            }

            return CountyId.None;
        }

        /// <summary>Men of the source <paramref name="shire"/> of <paramref name="ruler"/> in the field (0 when none).</summary>
        public static int Out(World world, CharacterId ruler, CountyId shire)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            List<ShireOutRow> rows = world.Wars.ShireOut;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Owner == ruler && rows[i].County == shire)
                {
                    return rows[i].Men;
                }
            }

            return 0;
        }

        /// <summary>
        /// The sources of <paramref name="ruler"/> in the order of a muster (23 §2.4 п. 1): the counties of the domain by
        /// slot, then «Дальние держания» (when the crown has any), then the vassals who send men. Each carries its levy, its
        /// men in the field and its men at home: <c>⌊levy × (full − lost − scattered) / full⌋ − in the field</c>, never
        /// below 0. Men in the field with no source of their own (a raid band, a shire lost) are first counted to the far
        /// holdings; what is left over lowers every shire by its share, as the losses do. All the shires together have at
        /// home no more than the realm does — <c>full − lost − scattered − in the field</c>: the losses are laid on the
        /// cards of an army evenly, so a shire that is all in the field does not pay its share at home, and without the
        /// cap the fallen would answer the next call. When the cap bites, every shire is cut by the same share. Without
        /// unit cards the account is the old common one: every source × <c>(full − lost − scattered − raised) / full</c>.
        /// </summary>
        public static void Sources(World world, BalanceTables balance, WarRules rules, CharacterId ruler, List<ShireSource> into)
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

            world.Wars.MusterRules = rules;
            RulerRow ru = world.Rulers.Get(ruler);
            bool cards = rules.Catalog.Enabled;
            int fullMen = Mobilization.RealmLevy(world, balance, rules, ruler).FloorToInt();
            int atHand = Math.Max(0, fullMen - ru.LevyLost - ru.LevyScattered - (cards ? 0 : ru.RaisedLevy));
            Fx share0 = fullMen > 0 ? Fx.FromRatio(atHand, fullMen) : Fx.Zero;
            Fx rate = rules.VassalLevyShare[(int)ru.TaxLevel];

            var domain = new List<CountyId>();
            Mobilization.DomainCounties(world, ruler, domain);
            Fx farLevy = Fx.Zero;
            Fx farScaled = Fx.Zero;
            foreach (CountyId c in domain)
            {
                if (world.Counties.Get(c).Tenure == CountyTenure.Abstract)
                {
                    Fx levy = WarMath.CountyLevy(world, balance, rules, c);
                    farLevy += levy * rate;
                    farScaled += levy * rate * share0;
                }
            }

            // The vassals who send men: levy × the share of the contract (a vassal at war with the liege sends none).
            ReadOnlySpan<CharacterId> vassals = world.Indexes.VassalsOf(world, ruler);
            var vLevy = new Fx[vassals.Length];
            var vHis = new Fx[vassals.Length];
            var vCap = new CountyId[vassals.Length];
            int noneCap = farScaled.FloorToInt();
            for (int i = 0; i < vassals.Length; i++)
            {
                Fx his = VassalContracts.LevyShare(world, balance, rules, vassals[i], ruler, ru.TaxLevel);
                if (his <= Fx.Zero)
                {
                    continue;
                }

                Fx v = Mobilization.RealmLevy(world, balance, rules, vassals[i], 1);
                if (v <= Fx.Zero)
                {
                    continue;
                }

                CountyId vc = WarQueries.Capital(world, vassals[i]);
                vLevy[i] = v;
                vHis[i] = his;
                vCap[i] = world.Counties.Contains(vc) ? vc : CountyId.None;
                if (vCap[i].IsNone)
                {
                    noneCap += (v * his * share0).FloorToInt();
                }
            }

            int outNone = cards ? Out(world, ruler, CountyId.None) : 0;
            int excess = Math.Max(0, outNone - noneCap);
            Fx share = excess > 0 && fullMen > 0 ? Fx.FromRatio(Math.Max(0, atHand - excess), fullMen) : share0;

            foreach (CountyId c in domain)
            {
                if (world.Counties.Get(c).Tenure == CountyTenure.Direct)
                {
                    Fx levy = WarMath.CountyLevy(world, balance, rules, c);
                    into.Add(new ShireSource(c, CharacterId.None, levy, levy * share, cards ? Out(world, ruler, c) : 0));
                }
            }

            int leftNone = outNone;
            if (farScaled > Fx.Zero)
            {
                int took = Math.Min(leftNone, farScaled.FloorToInt());
                leftNone -= took;
                into.Add(new ShireSource(CountyId.None, CharacterId.None, farLevy, farScaled, took));
            }

            for (int i = 0; i < vassals.Length; i++)
            {
                if (vLevy[i] <= Fx.Zero)
                {
                    continue;
                }

                if (vCap[i].IsNone)
                {
                    Fx scaled = vLevy[i] * vHis[i] * share0;
                    int took = Math.Min(leftNone, scaled.FloorToInt());
                    leftNone -= took;
                    into.Add(new ShireSource(CountyId.None, vassals[i], vLevy[i] * vHis[i], scaled, took));
                }
                else
                {
                    into.Add(new ShireSource(vCap[i], vassals[i], vLevy[i] * vHis[i], vLevy[i] * vHis[i] * share, cards ? Out(world, ruler, vCap[i]) : 0));
                }
            }

            if (!cards)
            {
                return;
            }

            // The realm has at home no more than is alive and not in the field; the shires share the cut evenly.
            long homes = 0;
            for (int i = 0; i < into.Count; i++)
            {
                homes += into[i].Home;
            }

            long cap = Math.Max(0, atHand - ru.RaisedLevy);
            int minCall = Math.Max(1, rules.Catalog.MinCardMen);
            for (int i = 0; i < into.Count; i++)
            {
                ShireSource s = into[i];
                int home = homes > cap ? (int)(s.Home * cap / homes) : s.Home;
                into[i] = new ShireSource(s.Shire, s.Vassal, s.Levy, s.Scaled, s.Field, home, minCall);
            }
        }

        /// <summary>Men of the source <paramref name="shire"/> of <paramref name="ruler"/> at home today (all the sources of that shire).</summary>
        public static int Home(World world, BalanceTables balance, WarRules rules, CharacterId ruler, CountyId shire)
        {
            var list = new List<ShireSource>();
            Sources(world, balance, rules, ruler, list);
            int men = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Shire == shire)
                {
                    men += list[i].Home;
                }
            }

            return men;
        }

        /// <summary>
        /// Rewrites the rows of <paramref name="ruler"/> in <see cref="WarState.ShireOut"/> from his levy cards and sets
        /// <see cref="RulerRow.RaisedLevy"/> to their sum (23 §2.4 п. 1). A levy counter that stands below its arrived
        /// cards (hunger, a storm: the loss was taken from the counter) is laid on the cards at once, as the morning step
        /// would; levy men with no card yet (a band just sent out) are counted to «Дальние держания».
        /// </summary>
        internal static void Sync(World world, WarRules? rules, CharacterId ruler)
        {
            if (!world.Rulers.Contains(ruler))
            {
                return;
            }

            bool cards = rules != null && rules.Catalog.Enabled;
            List<ArmyUnitRow> u = world.Wars.Units;
            List<ShireOutRow> acc = _acc ??= new List<ShireOutRow>();
            List<ArmyId> own = _own ??= new List<ArmyId>();
            acc.Clear();
            own.Clear();
            foreach (ArmyId id in world.Armies)
            {
                if (world.Armies.Get(id).Owner == ruler)
                {
                    own.Add(id);
                }
            }

            int deficit = 0;
            for (int k = 0; k < own.Count; k++)
            {
                ArmyId id = own[k];
                int want = world.Armies.Get(id).LevyMen;
                int arrived = ArrivedLevy(u, id);
                if (arrived > want && cards)
                {
                    ArmyUnits.ApplyLosses(world, rules!, id, UnitClass.Levy, arrived - want);
                    arrived = ArrivedLevy(u, id);
                }

                for (int i = 0; i < u.Count; i++)
                {
                    if (u[i].Army == id && u[i].Pool == UnitClass.Levy && u[i].Men > 0)
                    {
                        AddTo(acc, ruler, SourceOf(world, ruler, u[i].Origin), u[i].Men);
                    }
                }

                if (want > arrived)
                {
                    AddTo(acc, ruler, CountyId.None, want - arrived);
                }
                else
                {
                    deficit += arrived - want;
                }
            }

            // Without the rules at hand the counters still rule: the largest rows give the difference up.
            for (int guard = 0; deficit > 0 && acc.Count > 0 && guard < 4096; guard++)
            {
                int big = 0;
                for (int i = 1; i < acc.Count; i++)
                {
                    if (acc[i].Men > acc[big].Men)
                    {
                        big = i;
                    }
                }

                ShireOutRow r = acc[big];
                int take = Math.Min(deficit, r.Men);
                r.Men -= take;
                deficit -= take;
                if (r.Men <= 0)
                {
                    acc.RemoveAt(big);
                }
                else
                {
                    acc[big] = r;
                }
            }

            int raised = 0;
            for (int i = 0; i < acc.Count; i++)
            {
                raised += acc[i].Men;
            }

            Write(world.Wars.ShireOut, ruler, acc);
            world.Rulers.Get(ruler).RaisedLevy = raised;
        }

        /// <summary>Removes the rows of rulers who are gone (their armies are disbanded the same day).</summary>
        internal static void Purge(World world)
        {
            List<ShireOutRow> rows = world.Wars.ShireOut;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                if (!world.Rulers.Contains(rows[i].Owner))
                {
                    rows.RemoveAt(i);
                }
            }
        }

        private static int ArrivedLevy(List<ArmyUnitRow> u, ArmyId army)
        {
            int n = 0;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Army == army && u[i].Pool == UnitClass.Levy && u[i].Arrived)
                {
                    n += u[i].Men;
                }
            }

            return n;
        }

        private static void AddTo(List<ShireOutRow> acc, CharacterId owner, CountyId shire, int men)
        {
            if (men <= 0)
            {
                return;
            }

            for (int i = 0; i < acc.Count; i++)
            {
                if (acc[i].County == shire)
                {
                    ShireOutRow r = acc[i];
                    r.Men += men;
                    acc[i] = r;
                    return;
                }
            }

            acc.Add(new ShireOutRow { Owner = owner, County = shire, Men = men });
        }

        private static int Key(CountyId c) => c.IsNone ? -1 : c.Index;

        // The rows of the list stand by owner slot, then by shire slot («Дальние держания» first): the state does not depend
        // on the order the rulers were counted in.
        private static void Write(List<ShireOutRow> rows, CharacterId ruler, List<ShireOutRow> fresh)
        {
            fresh.Sort((a, b) => Key(a.County).CompareTo(Key(b.County)));
            int start = 0;
            while (start < rows.Count && rows[start].Owner.Index < ruler.Index)
            {
                start++;
            }

            int end = start;
            while (end < rows.Count && rows[end].Owner == ruler)
            {
                end++;
            }

            bool same = end - start == fresh.Count;
            for (int i = 0; same && i < fresh.Count; i++)
            {
                same = rows[start + i].County == fresh[i].County && rows[start + i].Men == fresh[i].Men;
            }

            if (same)
            {
                return;
            }

            rows.RemoveRange(start, end - start);
            rows.InsertRange(start, fresh);
        }

        /// <summary>
        /// «Войско знамён» (23 §2.4 п. 4): an army of the ruler's own with levy raised by «Созвать знамёна», come or on the
        /// road — not the local levy, not the guard of a shire, not a hired company, a raid band or the Great Army.
        /// </summary>
        public static bool IsBannerArmy(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Armies.Contains(army))
            {
                return false;
            }

            ArmyRow a = world.Armies.Get(army);
            if ((a.Flags & ArmyFlags.Guard) != 0 || world.Wars.Ext.IsAutonomous(army) || world.Wars.Ext.IsSpecialArmy(army))
            {
                return false;
            }

            return a.LevyMen > 0 || ArmyUnits.PendingMen(world, army, UnitClass.Levy) > 0;
        }

        /// <summary>True when <paramref name="ruler"/> has a «войско знамён»: the next call is a repeat one.</summary>
        public static bool HasBannerArmy(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (ArmyId id in world.Armies)
            {
                if (world.Armies.Get(id).Owner == ruler && IsBannerArmy(world, id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// «Основное войско» of <paramref name="ruler"/> (23 §2.4 п. 4): the largest by men (with the cards on the road) of
        /// his own armies, but for a «Подмога», the local levy, the guard of a shire, a hired company, a raid band and the
        /// Great Army; ties by the lower number. None when he has no such army.
        /// </summary>
        public static ArmyId MainArmy(World world, CharacterId ruler) => MainArmy(world, ruler, ArmyId.None);

        /// <summary>Like <see cref="MainArmy(World, CharacterId)"/>, leaving <paramref name="except"/> out.</summary>
        public static ArmyId MainArmy(World world, CharacterId ruler, ArmyId except)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ArmyId best = ArmyId.None;
            int bestMen = -1;
            foreach (ArmyId id in world.Armies)
            {
                ArmyRow a = world.Armies.Get(id);
                if (a.Owner != ruler || id == except || (a.Flags & (ArmyFlags.Relief | ArmyFlags.Guard)) != 0
                    || world.Wars.Ext.IsAutonomous(id) || world.Wars.Ext.IsSpecialArmy(id))
                {
                    continue;
                }

                int men = a.Men + ArmyUnits.PendingMen(world, id, -1);
                if (men > bestMen || (men == bestMen && id.Index < best.Index))
                {
                    best = id;
                    bestMen = men;
                }
            }

            return best;
        }
    }
}
