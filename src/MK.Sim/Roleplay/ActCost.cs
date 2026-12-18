using System;
using System.Collections.Generic;
using MK.Sim.Events;
using MK.Core.Entities;

namespace MK.Sim.Roleplay
{
    /// <summary>One trait mark of a deed (18 §18.6 <c>mark</c>).</summary>
    public readonly struct CostMark
    {
        /// <summary>Creates a mark.</summary>
        public CostMark(int trait, bool against, bool major, int stress, bool relief, string? innerRu)
        {
            Trait = trait;
            Against = against;
            Major = major;
            Stress = stress;
            Relief = relief;
            InnerRu = innerRu;
        }

        /// <summary>Trait (catalogue index).</summary>
        public int Trait { get; }

        /// <summary>Against the trait (else in it).</summary>
        public bool Against { get; }

        /// <summary>Major (two cracks).</summary>
        public bool Major { get; }

        /// <summary>Raw discord of this mark (positive against, negative in).</summary>
        public int Stress { get; }

        /// <summary>In the trait and the yearly relief budget is not spent.</summary>
        public bool Relief { get; }

        /// <summary>The ruler's inner voice, if any.</summary>
        public string? InnerRu { get; }

        /// <summary>Cracks 0/1/2.</summary>
        public int Cracks => !Against ? 0 : Major ? 2 : 1;
    }

    /// <summary>The price of a deed for one character on one day (18 §14.5): marks, net discord, integrity and experience.</summary>
    public sealed class CostResult
    {
        /// <summary>Marks in slot order.</summary>
        public List<CostMark> Marks { get; } = new List<CostMark>();

        /// <summary>Net discord change (growth multiplier and relief cap applied).</summary>
        public int Stress { get; internal set; }

        /// <summary>Relief applied (counted against the yearly cap).</summary>
        public int Relief { get; internal set; }

        /// <summary>Integrity change.</summary>
        public int Integrity { get; internal set; }

        /// <summary>Experience change per slot.</summary>
        public int[] Exp { get; } = new int[3];

        /// <summary>Number of marks in the trait.</summary>
        public int InCount { get; internal set; }

        /// <summary>Number of marks against.</summary>
        public int AgainstCount { get; internal set; }

        /// <summary>Summary word: <c>in</c>, <c>against</c>, <c>mixed</c>, <c>none</c>.</summary>
        public string Summary => InCount > 0 && AgainstCount > 0 ? "mixed" : AgainstCount > 0 ? "against" : InCount > 0 ? "in" : "none";
    }

    /// <summary>
    /// Price of deeds (18 §14.5, §3.6, §4.1, §4.3): «Вести» options, commands of the bus and personal actions share one formula;
    /// the views compute the same numbers before the choice (AC-RP-03).
    /// </summary>
    public static class ActCost
    {
        /// <summary>What kind of deed is priced.</summary>
        public enum DeedKind
        {
            /// <summary>A «Весть» option.</summary>
            Event,

            /// <summary>A command of the bus.</summary>
            Command,

            /// <summary>A personal action (command 51).</summary>
            Action,
        }

        /// <summary>Price of option <paramref name="option"/> of <paramref name="d"/> for <paramref name="who"/> today.</summary>
        public static CostResult ForOption(World w, CharacterId who, EventDef d, int option)
        {
            if (w is null || d is null)
            {
                throw new ArgumentNullException(w is null ? nameof(w) : nameof(d));
            }

            EventOptionDef o = d.Options[option];
            bool costlier = d.Options.Count > 1;
            for (int i = 0; i < d.Options.Count; i++)
            {
                if (i != option && IsOpen(w, who, d.Options[i]) && d.Options[i].Price >= o.Price)
                {
                    costlier = false;
                }
            }

            return Compute(w, who, o.Tags, o.Major, o.Seals, DeedKind.Event, costlier, o.InnerRu);
        }

        /// <summary>True when option <paramref name="o"/> is open to <paramref name="who"/> (<c>only_trait</c>).</summary>
        public static bool IsOpen(World w, CharacterId who, EventOptionDef o)
        {
            if (o is null)
            {
                throw new ArgumentNullException(nameof(o));
            }

            return !w.RoleplayEnabled || o.OnlyTrait == null || Rp.HasTrait(w, who, o.OnlyTrait);
        }

        /// <summary>Price of a deed with tag mask <paramref name="tags"/> (no seals).</summary>
        public static CostResult ForTags(World w, CharacterId who, ulong tags, bool major, DeedKind kind)
            => Compute(w, who, tags, major, null, kind, false, null);

        /// <summary>Applies a price computed today.</summary>
        public static void Apply(World w, CharacterId who, CostResult r)
        {
            if (w is null || r is null)
            {
                throw new ArgumentNullException(w is null ? nameof(w) : nameof(r));
            }

            PersonalityRow? p = w.Roleplay.PersonalityOf(who);
            if (p == null || p.Detail != RpDetail.Full)
            {
                return;
            }

            InnerRow inner = w.Roleplay.EnsureInner(who);
            inner.ReliefYear += (short)r.Relief;
            Rp.AddStress(w, who, r.Stress, true);
            Rp.AddIntegrity(w, who, r.Integrity);
            for (int s = 0; s < 3; s++)
            {
                if (r.Exp[s] != 0)
                {
                    Rp.AddExp(w, who, s, r.Exp[s]);
                }
            }
        }

        private static CostResult Compute(World w, CharacterId who, ulong tags, bool major, List<SealDef>? seals, DeedKind kind, bool costlier, string? inner)
        {
            var r = new CostResult();
            PersonalityRow? p = w.RoleplayEnabled ? w.Roleplay.PersonalityOf(who) : null;
            if (p == null || p.Detail != RpDetail.Full)
            {
                return r;
            }

            TraitCatalog cat = w.RpContent.Traits;
            InnerRow? innerRow = w.Roleplay.InnerOf(who);
            int reliefLeft = Math.Max(0, (innerRow != null && w.Date <= innerRow.DoubleReliefUntil ? 40 : 20) - (innerRow?.ReliefYear ?? 0));
            int against = 0;
            int relief = 0;
            ulong devout = ActTags.Of("faith.devout");
            for (int s = 0; s < 3; s++)
            {
                int t = p.Trait[s];
                if (t == PersonalityRow.NoTrait)
                {
                    continue;
                }

                int depth = p.Depth(s);
                string id = cat.IdOf(t);
                int mode = 0; // 1 in, 2 against
                bool big = major;
                if (seals != null)
                {
                    for (int i = 0; i < seals.Count; i++)
                    {
                        if (seals[i].Trait == id)
                        {
                            mode = seals[i].Against ? 2 : 1;
                            big = seals[i].Big || major;
                        }
                    }
                }

                if (mode == 0)
                {
                    if ((tags & cat.InTags(t)) != 0)
                    {
                        mode = 1;
                    }
                    else if ((tags & cat.AgainstTags(t)) != 0)
                    {
                        mode = 2;
                    }
                }

                if (mode == 1)
                {
                    int v = kind == DeedKind.Command ? 3 : depth >= 3 ? 10 : 5;
                    bool has = reliefLeft - relief > 0;
                    relief += v;
                    r.InCount++;
                    r.Integrity += kind == DeedKind.Command ? 1 : 3;
                    r.Exp[s] += kind == DeedKind.Command ? 1 : costlier ? 2 : 1;
                    r.Marks.Add(new CostMark(t, false, false, -v, has, inner));
                }
                else if (mode == 2)
                {
                    int bas = kind == DeedKind.Command ? 10 : kind == DeedKind.Action ? 15 : big ? 35 : 20;
                    int v = bas * RpMath.AgainstMul100(depth) / 100;
                    if (id == "tr.doubter" && (tags & devout) != 0)
                    {
                        v /= 2;
                    }

                    against += v;
                    r.AgainstCount++;
                    r.Integrity -= kind == DeedKind.Command ? 1 : 4;
                    r.Exp[s] -= kind == DeedKind.Command ? 1 : 2;
                    r.Marks.Add(new CostMark(t, true, big, v, false, inner));
                }
            }

            int grown = against * Rp.GrowthMul100(w, who) / 100;
            int stressNow = innerRow?.Stress ?? 0;
            int relieved = Math.Min(relief, reliefLeft);
            int net = grown - relieved;
            if (stressNow + net < 0)
            {
                // Relief cannot push below zero; the unspent part is not counted against the yearly cap.
                int over = -(stressNow + net);
                relieved = Math.Max(0, relieved - over);
                net = grown - relieved;
            }

            if (stressNow + net > 300)
            {
                net = 300 - stressNow;
            }

            r.Relief = relieved;
            r.Stress = net;
            return r;
        }
    }
}
