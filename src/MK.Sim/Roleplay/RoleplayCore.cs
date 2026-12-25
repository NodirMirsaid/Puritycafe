using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// Shared rules of the role-play layer (doc 18): RNG streams, trait access, memories with budget and decay (§5.2), discord,
    /// integrity and trait experience (§3.3, §4.1, §4.3), bonds (§5.3). All functions are deterministic and touch only the world.
    /// </summary>
    public static class Rp
    {
        /// <summary>RNG streams of 18 §14.8 (ASCII).</summary>
        public const ulong StreamTrait = 0x52505452_41495400UL, StreamStart = 0x52505354_41525400UL, StreamEdu = 0x52504544_55000000UL,
            StreamAdult = 0x52504144_554C5400UL, StreamAccept = 0x52504143_43000000UL, StreamScheme = 0x52505343_484D0000UL,
            StreamGate = 0x52504741_54450000UL, StreamPick = 0x52505049_434B0000UL, StreamBind = 0x52504249_4E440000UL,
            StreamBreak = 0x52504252_4B000000UL, StreamSeize = 0x52505345_495A4500UL, StreamAi = 0x52504149_00000000UL,
            StreamSpy = 0x52505350_59000000UL;

        /// <summary>Full-detail budget (18 §1.1).</summary>
        public const int FullBudget = 400;

        /// <summary>Memories per pair and per holder (18 §5.2).</summary>
        public const int PairBudget = 16, HolderBudget = 64;

        /// <summary>Days of a long and a short memory.</summary>
        public const int LongDays = 10950, ShortDays = 1825;

        /// <summary>Bond kind indices (<c>BondKinds</c>).</summary>
        public const int Friend = 0, Confidant = 1, Rival = 2, Nemesis = 3, Mentor = 4, Marriage = 5, Kin = 6, Patron = 7;

        /// <summary>Russian names of bond kinds.</summary>
        public static readonly string[] BondNameRu = { "Друг", "Наперсник", "Соперник", "Кровный враг", "Наставник", "Брачная нить", "Кровная нить", "Покровитель" };

        /// <summary>Bond words.</summary>
        public static readonly string[] BondWords = { "friend", "confidant", "rival", "nemesis", "mentor", "marriage", "kin", "patron" };

        /// <summary>Discord levels labels (18 §4.1).</summary>
        public static readonly string[] StressLabelRu = { "Спокоен", "Тяжело на душе", "На пределе", "Надрыв" };

        /// <summary>The player's ruler (None when none).</summary>
        public static CharacterId Ruler(World w) => PlayerControl.Current(w);

        /// <summary>Living and present (not hidden).</summary>
        public static bool Living(World w, CharacterId c) => !c.IsNone && w.Characters.Contains(c) && w.Characters.Get(c).IsAlive && (w.Characters.Get(c).Flags & CharacterFlags.Hidden) == 0;

        /// <summary>Age in whole years.</summary>
        public static int Age(World w, CharacterId c) => w.Date.YearsSince(w.Characters.Get(c).Birth);

        /// <summary>Adult (16+).</summary>
        public static bool Adult(World w, CharacterId c) => Age(w, c) >= 16;

        /// <summary>Clergy.</summary>
        public static bool Clergy(World w, CharacterId c) => (w.Characters.Get(c).Flags & CharacterFlags.Clergy) != 0;

        /// <summary>Has extra trait bit <paramref name="bit"/> (index in the all-traits catalogue).</summary>
        public static bool HasBit(World w, CharacterId c, int bit)
        {
            if (bit < 0)
            {
                return false;
            }

            ref CharacterRow r = ref w.Characters.Get(c);
            return bit < 64 ? (r.TraitsLo & (1UL << bit)) != 0 : (r.TraitsHi & (1UL << (bit - 64))) != 0;
        }

        /// <summary>Sets or clears an extra trait bit and keeps the coping mask of <see cref="InnerRow.Coping"/> in step.</summary>
        public static void SetBit(World w, CharacterId c, int bit, bool on)
        {
            if (bit < 0 || bit >= 128)
            {
                return;
            }

            ref CharacterRow r = ref w.Characters.Get(c);
            if (bit < 64)
            {
                r.TraitsLo = on ? r.TraitsLo | (1UL << bit) : r.TraitsLo & ~(1UL << bit);
            }
            else
            {
                r.TraitsHi = on ? r.TraitsHi | (1UL << (bit - 64)) : r.TraitsHi & ~(1UL << (bit - 64));
            }

            int cope = w.RpContent.Traits.CopingBit(bit);
            if (cope >= 0)
            {
                InnerRow inner = w.Roleplay.EnsureInner(c);
                inner.Coping = on ? (ushort)(inner.Coping | (1 << cope)) : (ushort)(inner.Coping & ~(1 << cope));
            }
        }

        /// <summary>Depth 1–3 of personality trait <paramref name="trait"/> (catalogue index) of <paramref name="c"/>, 0 when absent.</summary>
        public static int Depth(World w, CharacterId c, int trait)
        {
            PersonalityRow? p = w.Roleplay.PersonalityOf(c);
            if (p == null || trait < 0)
            {
                return 0;
            }

            int s = p.SlotOf(trait);
            return s < 0 ? 0 : p.Detail == RpDetail.Simple ? 1 : p.Depth(s);
        }

        /// <summary>Depth of trait <paramref name="id"/> (<c>tr.*</c>).</summary>
        public static int Depth(World w, CharacterId c, string id) => Depth(w, c, w.RpContent.Traits.IndexOf(id));

        /// <summary>Has trait <paramref name="id"/> (personality or extra).</summary>
        public static bool HasTrait(World w, CharacterId c, string id)
        {
            int i = w.RpContent.Traits.IndexOf(id);
            if (i >= 0)
            {
                return Depth(w, c, i) > 0;
            }

            return HasBit(w, c, w.RpContent.Traits.BitOf(id));
        }

        /// <summary>The 8 AI axes of a character (18 §3.7): Σ weight × depth multiplier (×0.75/1/1.5 as ×3/4/6 quarters).</summary>
        public static int[] Axes(World w, CharacterId c)
        {
            var axes = new int[TraitCatalog.AiAxes.Length];
            PersonalityRow? p = w.Roleplay.PersonalityOf(c);
            if (p == null)
            {
                return axes;
            }

            for (int s = 0; s < 3; s++)
            {
                if (p.Trait[s] == PersonalityRow.NoTrait)
                {
                    continue;
                }

                int d = p.Detail == RpDetail.Simple ? 2 : p.Depth(s) + 1;
                int[] row = w.RpContent.Traits.AiWeights(p.Trait[s]);
                for (int a = 0; a < axes.Length; a++)
                {
                    axes[a] += row[a] * (d == 2 ? 3 : d == 3 ? 4 : 6) / 4;
                }
            }

            return axes;
        }

        /// <summary>Reign number of the player's line.</summary>
        public static int ReignNo(World w) => w.Roleplay.Reign.Number;

        // ------------------------------------------------------------------ memories (18 §5.2)

        /// <summary>Current value of a memory in opinion points: valence × 8 × decay (§5.2), signed.</summary>
        public static int MemoryValue(World w, MemoryRow m, GameDate date)
        {
            int full = m.Valence * 8;
            if (m.Class == MemoryClass.Eternal)
            {
                return full;
            }

            int span = m.Class == MemoryClass.Long ? LongDays : ShortDays;
            int age = date - m.Date;
            if (age < 0)
            {
                age = 0;
            }

            // Forgiving natures forget offences twice as fast; the grudging twice as slow.
            if (m.Valence < 0)
            {
                if (Depth(w, m.Holder, "tr.meek") > 0 || Depth(w, m.Holder, "tr.clement") > 0)
                {
                    age *= 2;
                }
                else if (Depth(w, m.Holder, "tr.irascible") > 0 || Axes(w, m.Holder)[TraitCatalog.Vengefulness] >= 30)
                {
                    age /= 2;
                }
            }

            if (age >= span)
            {
                return 0;
            }

            return full * (span - age) / span;
        }

        /// <summary>
        /// Adds a memory of kind <paramref name="kind"/> (index of <see cref="MemoryKinds"/>, or <see cref="MemoryRow.FreeKind"/>) held by
        /// <paramref name="holder"/> about <paramref name="subject"/>; keeps the budgets by dropping the weakest. Only full-detail holders
        /// keep memories. Returns the row (null when not kept).
        /// </summary>
        public static MemoryRow? AddMemory(World w, CharacterId holder, CharacterId subject, int kind, int? valence = null, MemoryClass? cls = null, ulong srcEvent = 0, int srcOption = 0, int srcTerm = 0)
        {
            if (!w.RoleplayEnabled || holder == subject || !Living(w, holder) || subject.IsNone)
            {
                return null;
            }

            PersonalityRow? p = w.Roleplay.PersonalityOf(holder);
            if (p == null || p.Detail != RpDetail.Full)
            {
                return null;
            }

            MemoryKindDef def = kind >= 0 && kind < MemoryKinds.All.Length ? MemoryKinds.All[kind] : new MemoryKindDef("free", valence ?? -1, cls ?? MemoryClass.Long, 0, string.Empty);
            int v = valence ?? def.Valence;
            if (kind == MemoryKinds.K("gift") || kind == MemoryKinds.K("rich_gift"))
            {
                if (Depth(w, holder, "tr.miserly") > 0)
                {
                    v += 1;
                }
            }

            v = RpMath.Clamp(v, -3, 3);
            if (v == 0)
            {
                return null;
            }

            var m = new MemoryRow
            {
                Holder = holder,
                Subject = subject,
                Kind = kind >= 0 && kind < MemoryKinds.All.Length ? (ushort)kind : MemoryRow.FreeKind,
                Valence = (sbyte)v,
                Date = w.Date,
                Class = cls ?? def.Class,
                Inherit = (byte)def.Inherit,
                County = w.Characters.Get(holder).Location,
                SrcEvent = srcEvent,
                SrcOption = (byte)srcOption,
                SrcTerm = (byte)srcTerm,
            };

            List<MemoryRow> all = w.Roleplay.Memories;
            int pairStart = w.Roleplay.FirstMemoryOf(holder, subject);
            int pairCount = 0;
            while (pairStart + pairCount < all.Count && all[pairStart + pairCount].Holder == holder && all[pairStart + pairCount].Subject == subject)
            {
                pairCount++;
            }

            if (pairCount >= PairBudget)
            {
                DropWeakest(w, pairStart, pairStart + pairCount);
            }

            int hs = w.Roleplay.FirstMemoryOf(holder);
            int he = hs;
            while (he < all.Count && all[he].Holder == holder)
            {
                he++;
            }

            if (he - hs >= HolderBudget)
            {
                DropWeakest(w, hs, he);
            }

            w.Roleplay.InsertMemory(m);
            w.RpLog.Metrics.MemoriesAdded++;
            if (subject == Ruler(w) && Math.Abs(v) >= 2)
            {
                string name = NameOf(w, holder);
                w.RpLog.Toast(w.Date, "memory", name + (v > 0 ? " запомнит это добром" : " запомнит это"), holder);
            }

            return m;
        }

        private static void DropWeakest(World w, int from, int to)
        {
            List<MemoryRow> all = w.Roleplay.Memories;
            int best = -1;
            int bestAbs = int.MaxValue;
            for (int i = from; i < to; i++)
            {
                int a = Math.Abs(MemoryValue(w, all[i], w.Date));
                if (a < bestAbs || (a == bestAbs && best >= 0 && all[i].Date < all[best].Date))
                {
                    best = i;
                    bestAbs = a;
                }
            }

            if (best >= 0)
            {
                all.RemoveAt(best);
            }
        }

        /// <summary>Sum of memories of <paramref name="holder"/> about <paramref name="subject"/>, capped ±60 (opinion reason 7).</summary>
        public static int MemorySum(World w, CharacterId holder, CharacterId subject)
        {
            List<MemoryRow> all = w.Roleplay.Memories;
            int sum = 0;
            for (int i = w.Roleplay.FirstMemoryOf(holder, subject); i < all.Count && all[i].Holder == holder && all[i].Subject == subject; i++)
            {
                sum += MemoryValue(w, all[i], w.Date);
            }

            return RpMath.Clamp(sum, -60, 60);
        }

        /// <summary>Text of a memory (18 §5.2): the catalogue template with the year.</summary>
        public static string MemoryText(MemoryRow m)
        {
            string year = m.Date.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (m.Kind < MemoryKinds.All.Length)
            {
                return MemoryKinds.All[m.Kind].TextRu.Replace("{год}", year);
            }

            return m.Valence >= 0 ? "в " + year + " вы сделали ему добро" : "в " + year + " вы его обидели";
        }

        /// <summary>
        /// Text of a memory with the reason of a free memory read from its source «Весть» (<c>reason_ru</c>, the holder's own words):
        /// «в 867 — «Брат назвал меня вторым при троне»». View text only, never hashed.
        /// </summary>
        public static string MemoryText(World w, MemoryRow m)
        {
            string? reason = FreeReason(w, m);
            return reason == null ? MemoryText(m) : "в " + m.Date.Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " — «" + reason + "»";
        }

        /// <summary>The <c>reason_ru</c> of a free memory's source term (null for catalogue memories or when the source is gone).</summary>
        public static string? FreeReason(World w, MemoryRow m)
        {
            if (w is null || m is null || m.Kind != MemoryRow.FreeKind || m.SrcEvent == 0)
            {
                return null;
            }

            MK.Sim.Events.EventDef? d = w.EventCatalog.Find(m.SrcEvent);
            if (d == null || m.SrcOption >= d.Options.Count || m.SrcTerm >= d.Options[m.SrcOption].Effects.Count)
            {
                return null;
            }

            string? r = d.Options[m.SrcOption].Effects[m.SrcTerm].Str("reason_ru");
            return string.IsNullOrWhiteSpace(r) ? null : r.Trim().TrimEnd('.');
        }

        // ------------------------------------------------------------------ discord, integrity, experience (18 §3.3, §4)

        /// <summary>Discord level 0..3 of a stress value.</summary>
        public static int StressLevel(int stress) => stress >= 300 ? 3 : stress >= 200 ? 2 : stress >= 100 ? 1 : 0;

        /// <summary>Integrity level word: <c>shaky</c>, <c>usual</c>, <c>whole</c>, <c>legend</c>.</summary>
        public static string IntegrityLevel(int v) => v >= 85 ? "legend" : v >= 60 ? "whole" : v >= 25 ? "usual" : "shaky";

        /// <summary>Integrity label.</summary>
        public static string IntegrityLabelRu(int v) => v >= 85 ? "Притча" : v >= 60 ? "Цельный" : v >= 25 ? "Обычный" : "Шаткий";

        /// <summary>
        /// Growth multiplier ×100 of discord for a character (18 §4.1): meek ×0.85, idle ×0.8, industrious ×1.1, shaky integrity ×1.15.
        /// </summary>
        public static int GrowthMul100(World w, CharacterId c)
        {
            int m = 100;
            if (Depth(w, c, "tr.meek") > 0)
            {
                m = m * 85 / 100;
            }

            if (Depth(w, c, "tr.idle") > 0)
            {
                m = m * 80 / 100;
            }

            if (Depth(w, c, "tr.industrious") > 0)
            {
                m = m * 110 / 100;
            }

            InnerRow? inner = w.Roleplay.InnerOf(c);
            if (inner != null && inner.Integrity < 25)
            {
                m = m * 115 / 100;
            }

            return m;
        }

        /// <summary>
        /// Adds discord: a positive amount is scaled by <see cref="GrowthMul100"/> unless <paramref name="raw"/>; the result is clamped
        /// 0..300. Only full-detail characters carry discord.
        /// </summary>
        public static int AddStress(World w, CharacterId c, int amount, bool raw = false)
        {
            PersonalityRow? p = w.Roleplay.PersonalityOf(c);
            if (p == null || p.Detail != RpDetail.Full)
            {
                return 0;
            }

            InnerRow inner = w.Roleplay.EnsureInner(c);
            int delta = amount > 0 && !raw ? amount * GrowthMul100(w, c) / 100 : amount;
            int before = inner.Stress;
            inner.Stress = (short)RpMath.Clamp(inner.Stress + delta, 0, 300);
            if (inner.Stress < 100 && before >= 100)
            {
                inner.CalmSince = w.Date;
            }

            return inner.Stress - before;
        }

        /// <summary>Relief «в нраве» within the yearly cap 20 (18 §4.1); returns the relief applied (positive number).</summary>
        public static int Relieve(World w, CharacterId c, int amount)
        {
            InnerRow inner = w.Roleplay.EnsureInner(c);
            int cap = Math.Max(0, 20 - inner.ReliefYear);
            if (w.Date <= inner.DoubleReliefUntil)
            {
                cap = Math.Max(0, 40 - inner.ReliefYear);
            }

            int r = Math.Min(amount, cap);
            if (r <= 0)
            {
                return 0;
            }

            inner.ReliefYear += (short)r;
            return -AddStress(w, c, -r, true);
        }

        /// <summary>Changes integrity (0..100).</summary>
        public static void AddIntegrity(World w, CharacterId c, int delta)
        {
            InnerRow inner = w.Roleplay.EnsureInner(c);
            inner.Integrity = (byte)RpMath.Clamp(inner.Integrity + delta, 0, 100);
        }

        /// <summary>Changes the experience of slot <paramref name="slot"/> (0..40); counts «against» deeds for a change of heart.</summary>
        public static void AddExp(World w, CharacterId c, int slot, int delta)
        {
            PersonalityRow? p = w.Roleplay.PersonalityOf(c);
            if (p == null || slot < 0 || p.Trait[slot] == PersonalityRow.NoTrait)
            {
                return;
            }

            p.Exp[slot] = (byte)RpMath.Clamp(p.Exp[slot] + delta, 0, 40);
            if (delta < 0)
            {
                p.AgainstCur[slot]++;
            }
        }

        // ------------------------------------------------------------------ bonds (18 §5.3)

        /// <summary>Bond kind of an arc word (18 §18.4.4); −1 for none (liegeman).</summary>
        public static int KindOfArc(string arc, int tension)
        {
            switch (arc)
            {
                case "sworn": return tension >= 60 ? Confidant : Friend;
                case "rivals": return Rival;
                case "revenge": return Nemesis;
                case "mentor": return Mentor;
                case "marriage": return Marriage;
                case "brothers":
                case "kin":
                case "dispossessed":
                case "allies":
                    return Kin;
                case "patron":
                case "godparent":
                case "church":
                    return Patron;
                default:
                    return -1;
            }
        }

        /// <summary>Index of an arc word in <see cref="MK.Content.Model.ThreadArcs.All"/> (−1 when unknown).</summary>
        public static int ArcIndex(string arc)
        {
            IReadOnlyList<string> all = MK.Content.Model.ThreadArcs.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == arc)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Adds (or returns the existing) bond of a kind between two people; arc and step set on creation.</summary>
        public static BondRow? AddBond(World w, CharacterId x, CharacterId y, int kind, int tension, int arc, int step, bool counted = true)
        {
            if (kind < 0 || x == y || x.IsNone || y.IsNone)
            {
                return null;
            }

            BondRow? b = w.Roleplay.BondOf(x, y, kind);
            if (b != null)
            {
                return b;
            }

            // Rival and friend exclude each other; a nemesis replaces a rival; a confidant replaces a friend.
            RemoveBond(w, x, y, kind == Friend || kind == Confidant ? Rival : kind == Rival || kind == Nemesis ? Friend : -1);
            RemoveBond(w, x, y, kind == Nemesis ? Rival : kind == Confidant ? Friend : -1);
            RoleplayState.Order(x, y, out CharacterId a, out CharacterId bb);
            var row = new BondRow
            {
                A = a,
                B = bb,
                Kind = (byte)kind,
                Tension = (short)RpMath.Clamp(tension, -100, 100),
                Start = (short)RpMath.Clamp(tension, -100, 100),
                Since = w.Date,
                ArcStep = (byte)(((arc < 0 ? 15 : arc) << 4) | (step & 0xF)),
            };
            w.Roleplay.InsertBond(row);
            if (counted)
            {
                w.RpLog.Metrics.BondsFormed++;
            }

            return row;
        }

        /// <summary>Removes the bond of kind <paramref name="kind"/> (no-op for −1 or none).</summary>
        public static void RemoveBond(World w, CharacterId x, CharacterId y, int kind)
        {
            if (kind < 0)
            {
                return;
            }

            BondRow? b = w.Roleplay.BondOf(x, y, kind);
            if (b != null)
            {
                w.Roleplay.Bonds.Remove(b);
            }
        }

        /// <summary>Any bond between the two (the strongest-kind first by kind order), null when none.</summary>
        public static BondRow? AnyBond(World w, CharacterId x, CharacterId y)
        {
            RoleplayState.Order(x, y, out CharacterId a, out CharacterId b);
            int i = w.Roleplay.FirstBond(a, b);
            return i < w.Roleplay.Bonds.Count && w.Roleplay.Bonds[i].A == a && w.Roleplay.Bonds[i].B == b ? w.Roleplay.Bonds[i] : null;
        }

        // ------------------------------------------------------------------ names

        /// <summary>Personal name of a character (Russian) from the name table.</summary>
        public static string NameOf(World w, CharacterId c)
        {
            if (c.IsNone || !w.Characters.Contains(c))
            {
                return "—";
            }

            ushort n = w.Characters.Get(c).Name;
            string s = w.Names[n];
            return string.IsNullOrEmpty(s) ? "№" + c.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) : s;
        }

        /// <summary>Stable 64-bit key of a pair (for RNG).</summary>
        public static ulong PairKey(CharacterId a, CharacterId b) => unchecked(a.Packed * 0x9E3779B97F4A7C15UL ^ b.Packed);

        /// <summary>Hash of a word (FNV-1a 64).</summary>
        public static ulong Key(string s) => Fnv1a64.Hash(s);
    }
}
