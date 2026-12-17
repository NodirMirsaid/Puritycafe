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
        /// the share of the liege's contract (05 §11.2), except a vassal at war with the liege (independence).
        /// </summary>
        public static Fx RealmLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler) => RealmLevy(world, balance, rules, ruler, 0);

        /// <summary>Full levy, men (floor of <see cref="RealmLevy(World, BalanceTables, WarRules, CharacterId)"/>).</summary>
        public static int RealmLevyMen(World world, BalanceTables balance, WarRules rules, CharacterId ruler) => RealmLevy(world, balance, rules, ruler).FloorToInt();

        /// <summary>Levy men available to raise: full levy − lost − scattered − already raised.</summary>
        public static int AvailableLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int full = RealmLevyMen(world, balance, rules, ruler);
            if (!world.Rulers.Contains(ruler))
            {
                return full;
            }

            ref RulerRow r = ref world.Rulers.Get(ruler);
            return Math.Max(0, full - r.LevyLost - r.LevyScattered - r.RaisedLevy);
        }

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
                    men += row.GetRegimentMen(kind);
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
        /// «Созвать знамёна» (05 §14.1): forms one army per muster point (capital + the largest domain counties by levy,
        /// at most <see cref="WarRules.MusterPoints"/>). Each domain county sends its levy to the nearest point; the share
        /// of vassals and abstract holdings and all men-at-arms gather at the capital. A point is ready after
        /// <c>clamp(30 + days of the farthest contingent, 30, 60)</c> days. Commanders are the best by martial. Returns the
        /// number of armies formed.
        /// </summary>
        public static int Raise(World world, BalanceTables balance, WarRules rules, CharacterId ruler)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            var domain = new List<CountyId>();
            DomainCounties(world, ruler, domain);
            var direct = new List<CountyId>();
            foreach (CountyId c in domain)
            {
                if (world.Counties.Get(c).Tenure == CountyTenure.Direct)
                {
                    direct.Add(c);
                }
            }

            if (direct.Count == 0)
            {
                return 0;
            }

            ref RulerRow ruRow = ref world.EnsureRuler(ruler);
            Fx full = RealmLevy(world, balance, rules, ruler);
            int fullMen = full.FloorToInt();
            int available = Math.Max(0, fullMen - ruRow.LevyLost - ruRow.LevyScattered - ruRow.RaisedLevy);
            Fx share = fullMen > 0 ? Fx.FromRatio(available, fullMen) : Fx.Zero;

            // Muster points: the capital, then the largest direct counties by levy (ties by slot).
            CountyId capital = WarQueries.Capital(world, ruler);
            if (!direct.Contains(capital))
            {
                capital = direct[0];
            }

            var levyOf = new Fx[direct.Count];
            for (int i = 0; i < direct.Count; i++)
            {
                levyOf[i] = WarMath.CountyLevy(world, balance, rules, direct[i]);
            }

            var points = new List<CountyId> { capital };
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
            for (int i = 0; i < others.Count && points.Count < rules.MusterPoints; i++)
            {
                points.Add(direct[others[i]]);
            }

            // Distances from each point.
            var pf = new Pathfinder();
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

            var men = new Fx[points.Count];
            var farthest = new Fx[points.Count];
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

                men[best] += levyOf[i] * share;
                Fx d = dist[best][i] == Fx.MaxValue ? Fx.Zero : dist[best][i];
                farthest[best] = Fx.Max(farthest[best], d);
            }

            // Vassals' share and abstract holdings gather at the capital.
            pf.Run(world.Adjacency, rules.Travel, capital);
            Fx rate = rules.VassalLevyShare[(int)ruRow.TaxLevel];
            foreach (CountyId c in domain)
            {
                if (world.Counties.Get(c).Tenure == CountyTenure.Abstract)
                {
                    men[0] += WarMath.CountyLevy(world, balance, rules, c) * rate * share;
                    farthest[0] = Fx.Max(farthest[0], pf.Reachable(c) ? pf.Distance(c) : Fx.Zero);
                }
            }

            ReadOnlySpan<CharacterId> vassals = world.Indexes.VassalsOf(world, ruler);
            for (int i = 0; i < vassals.Length; i++)
            {
                if (!SendsLevy(world, vassals[i], ruler))
                {
                    continue;
                }

                Fx v = RealmLevy(world, balance, rules, vassals[i], 1);
                if (v > Fx.Zero)
                {
                    men[0] += v * rate * share;
                    CountyId vc = WarQueries.Capital(world, vassals[i]);
                    if (world.Counties.Contains(vc) && pf.Reachable(vc))
                    {
                        farthest[0] = Fx.Max(farthest[0], pf.Distance(vc));
                    }
                }
            }

            var commanders = new List<CharacterId>();
            CommanderCandidates(world, rules, ruler, commanders);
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

        /// <summary>Disbands an army: levy goes home (05 §14.1), men-at-arms return to the retinue.</summary>
        public static void Disband(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ArmyRow a = world.Armies.Get(army);
            world.Armies.Delete(army);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Disbanded, WarId.None, a.Location, a.Owner, CharacterId.None, a.Men));
            if (world.Characters.Contains(a.Owner))
            {
                SyncRaisedLevy(world, a.Owner);
            }
        }

        /// <summary>Sets <see cref="RulerRow.RaisedLevy"/> of <paramref name="ruler"/> to the levy in its armies (11 §6.6.2 upkeep base).</summary>
        public static void SyncRaisedLevy(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Rulers.Contains(ruler))
            {
                return;
            }

            int levy = 0;
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Owner == ruler)
                {
                    levy += a.LevyMen;
                }
            }

            world.Rulers.Get(ruler).RaisedLevy = levy;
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
                bool ofRealm = id == ruler || c.Court == ruler || c.Liege == ruler;
                if (ofRealm && WarQueries.IsFitForWar(world, id, rules.CommanderMinAge) && !IsCommanding(world, id))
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
                bool ofRealm = id != ruler && (c.Court == ruler || c.Liege == ruler);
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

        private static Fx RealmLevy(World world, BalanceTables balance, WarRules rules, CharacterId ruler, int depth)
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
                if (SendsLevy(world, vassals[i], ruler))
                {
                    sum += RealmLevy(world, balance, rules, vassals[i], depth + 1) * rate;
                }
            }

            return sum;
        }

        // A living vassal sends its share to the liege, unless it is at war with it (a war of independence, 05 §15.5).
        private static bool SendsLevy(World world, CharacterId vassal, CharacterId liege)
            => WarQueries.IsLiving(world, vassal) && (world.Wars.Wars.Count == 0 || WarQueries.EnemyWar(world, vassal, liege).IsNone);
    }
}
