using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Roleplay
{
    /// <summary>One reason of an opinion (18 §5.1).</summary>
    public readonly struct OpinionReason
    {
        /// <summary>Creates a reason.</summary>
        public OpinionReason(int kind, int amount, string textRu, MemoryRow? memory = null)
        {
            Kind = kind;
            Amount = amount;
            TextRu = textRu;
            Memory = memory;
        }

        /// <summary>Reason number 1–9 of §5.1.</summary>
        public int Kind { get; }

        /// <summary>Points.</summary>
        public int Amount { get; }

        /// <summary>Text (Russian).</summary>
        public string TextRu { get; }

        /// <summary>The memory behind the reason (kind 7 only).</summary>
        public MemoryRow? Memory { get; }
    }

    /// <summary>
    /// The single source of opinion with role-play on (18 §5.1, §14.4): <see cref="Explain"/> is a pure function of the world;
    /// <see cref="WarExt.Opinion"/> returns its total, so war, alliance, marriage and role-play AI see one number.
    /// </summary>
    public static class RoleplayOpinion
    {
        /// <summary>Opinion of <paramref name="a"/> about <paramref name="b"/>, −100..100.</summary>
        public static int Total(World w, CharacterId a, CharacterId b) => Explain(w, a, b, null);

        /// <summary>Opinion of <paramref name="a"/> about <paramref name="b"/> with its reasons (appended to <paramref name="into"/> when given).</summary>
        public static int Explain(World w, CharacterId a, CharacterId b, List<OpinionReason>? into)
        {
            if (w is null)
            {
                throw new ArgumentNullException(nameof(w));
            }

            if (a == b || !w.Characters.Contains(a) || !w.Characters.Contains(b))
            {
                return 0;
            }

            int total = 0;
            ref CharacterRow ra = ref w.Characters.Get(a);
            ref CharacterRow rb = ref w.Characters.Get(b);
            TraitCatalog cat = w.RpContent.Traits;
            PersonalityRow? pa = w.Roleplay.PersonalityOf(a);
            PersonalityRow? pb = w.Roleplay.PersonalityOf(b);

            // 1. Traits: shared +8, opposite −8 (depth 3 of the viewer ×2), cap ±24.
            if (pa != null && pb != null)
            {
                int t = 0;
                string? named = null;
                for (int s = 0; s < 3; s++)
                {
                    int tr = pa.Trait[s];
                    if (tr == PersonalityRow.NoTrait)
                    {
                        continue;
                    }

                    int mul = pa.Detail == RpDetail.Full && pa.Depth(s) >= 3 ? 2 : 1;
                    if (pb.SlotOf(tr) >= 0)
                    {
                        t += 8 * mul;
                        named ??= "Общий нрав: " + cat.NameOf(tr);
                    }
                    else if (pb.SlotOf(cat.PairOf(tr)) >= 0)
                    {
                        t -= 8 * mul;
                        named ??= "Противный нрав: " + cat.NameOf(cat.PairOf(tr));
                    }
                }

                t = RpMath.Clamp(t, -24, 24);
                Add(ref total, into, 1, t, named ?? "Нравы");
            }

            // 2. Culture measure of the viewer on the other's traits: ±5 each, cap ±15.
            if (pb != null)
            {
                int c = 0;
                for (int s = 0; s < 3; s++)
                {
                    if (pb.Trait[s] != PersonalityRow.NoTrait)
                    {
                        c += 5 * cat.CultureMeasure(pb.Trait[s], ra.Culture);
                    }
                }

                Add(ref total, into, 2, RpMath.Clamp(c, -15, 15), c >= 0 ? "Ценят при дворе: нрав по обычаю" : "Нрав не по обычаю");
            }

            // 3. Faith: same +10, same family 0, other −20; clergy judge virtues and vices ±5.
            int f = ra.Faith == rb.Faith ? 10 : WarQueries.FaithFamily(ra.Faith) != null && WarQueries.FaithFamily(ra.Faith) == WarQueries.FaithFamily(rb.Faith) ? 0 : -20;
            if ((ra.Flags & CharacterFlags.Clergy) != 0 && pb != null)
            {
                for (int s = 0; s < 3; s++)
                {
                    if (pb.Trait[s] != PersonalityRow.NoTrait)
                    {
                        f += 5 * cat.FaithMeasure(pb.Trait[s], ra.Faith);
                    }
                }
            }

            Add(ref total, into, 3, f, f >= 10 ? "Одна вера" : f < 0 ? "Чужая вера" : "Вера");

            // 4. Kin: close +10, same house +5.
            if (LifeRules.AreCloseKin(w, a, b))
            {
                Add(ref total, into, 4, 10, "Близкая родня");
            }
            else if (!ra.House.IsNone && ra.House == rb.House)
            {
                Add(ref total, into, 4, 5, "Один дом");
            }

            // 5. Position and remembrance (regards: new ruler, memory of the predecessor, sway, largesse, oath, penance).
            List<RegardRow> regards = w.Roleplay.Regards;
            for (int i = 0; i < regards.Count; i++)
            {
                RegardRow r = regards[i];
                if (r.From != a || r.To != b || r.Until < w.Date)
                {
                    continue;
                }

                switch ((RegardKind)r.Kind)
                {
                    case RegardKind.FatherMemory:
                        Add(ref total, into, 5, r.Value, r.Value >= 0 ? "Помнит отца добром" : "Помнит отцу обиды");
                        break;
                    case RegardKind.FatherShadow:
                        Add(ref total, into, 5, r.Value, "Тень прежнего правителя");
                        break;
                    case RegardKind.NewRuler:
                        Add(ref total, into, 5, r.Value, "Новый правитель");
                        break;
                    case RegardKind.Sway:
                        Add(ref total, into, 5, r.Value, "Вы склоняете его: +" + r.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case RegardKind.Largesse:
                        Add(ref total, into, 9, r.Value, "Щедрость двора");
                        break;
                    case RegardKind.Oath:
                        Add(ref total, into, 8, r.Value, "Клятва");
                        break;
                    case RegardKind.Penance:
                        Add(ref total, into, 9, r.Value, "Покаяние");
                        break;
                }
            }

            // 6. Bonds.
            RoleplayState.Order(a, b, out CharacterId x, out CharacterId y);
            List<BondRow> bonds = w.Roleplay.Bonds;
            for (int i = w.Roleplay.FirstBond(x, y); i < bonds.Count && bonds[i].A == x && bonds[i].B == y; i++)
            {
                BondRow bond = bonds[i];
                int v;
                switch (bond.Kind)
                {
                    case Rp.Friend: v = 40; break;
                    case Rp.Confidant: v = 80; break;
                    case Rp.Rival: v = -40; break;
                    case Rp.Nemesis: v = -80; break;
                    case Rp.Mentor: v = 20; break;
                    case Rp.Patron: v = 20; break;
                    case Rp.Marriage: v = bond.Tension * 10 / 25; break;
                    case Rp.Kin: v = bond.Tension / 5; break;
                    default: v = 0; break;
                }

                Add(ref total, into, 6, v, Rp.BondNameRu[bond.Kind]);
            }

            // 7. Memories: Σ valence × 8 × decay, cap ±60.
            List<MemoryRow> mem = w.Roleplay.Memories;
            int ms = 0;
            int first = w.Roleplay.FirstMemoryOf(a, b);
            for (int i = first; i < mem.Count && mem[i].Holder == a && mem[i].Subject == b; i++)
            {
                ms += Rp.MemoryValue(w, mem[i], w.Date);
            }

            int capped = RpMath.Clamp(ms, -60, 60);
            if (into != null)
            {
                // Itemised: each memory as its own line, the last one absorbs the cap.
                int left = capped;
                for (int i = first; i < mem.Count && mem[i].Holder == a && mem[i].Subject == b; i++)
                {
                    int v = Rp.MemoryValue(w, mem[i], w.Date);
                    if (v == 0)
                    {
                        continue;
                    }

                    if ((left >= 0 && v > left) || (left <= 0 && v < left))
                    {
                        v = left;
                    }

                    left -= v;
                    into.Add(new OpinionReason(7, v, "Помнит: " + Rp.MemoryText(w, mem[i]), mem[i]));
                }
            }

            total += capped;

            // 9. War and alliances: marriage alliance +10, timed opinion of «Вести».
            WarExtState e = w.Wars.Ext;
            for (int i = 0; i < e.Alliances.Count; i++)
            {
                AllianceRecord al = e.Alliances[i];
                if (al.Marriage && ((al.A == a && al.B == b) || (al.A == b && al.B == a)))
                {
                    Add(ref total, into, 9, 10, "Брачный союз");
                }
            }

            for (int i = 0; i < e.Opinions.Count; i++)
            {
                if (e.Opinions[i].From == a && e.Opinions[i].To == b)
                {
                    Add(ref total, into, 9, e.Opinions[i].Value, "Недавнее: " + (e.Opinions[i].Value >= 0 ? "доброе дело" : "обида"));
                }
            }

            return RpMath.Clamp(total, -100, 100);
        }

        /// <summary>Zone word of an opinion: <c>hostile</c> ≤ −50, <c>cold</c> −49..−20, <c>cool</c> −19..−1, <c>neutral</c> 0..19, <c>warm</c> 20..49, <c>close</c> ≥ 50.</summary>
        public static string Zone(int v) => v <= -50 ? "hostile" : v <= -20 ? "cold" : v < 0 ? "cool" : v < 20 ? "neutral" : v < 50 ? "warm" : "close";

        private static void Add(ref int total, List<OpinionReason>? into, int kind, int v, string text)
        {
            if (v == 0)
            {
                return;
            }

            total += v;
            into?.Add(new OpinionReason(kind, v, text));
        }
    }
}
