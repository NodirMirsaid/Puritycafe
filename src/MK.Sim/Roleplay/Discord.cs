using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Events;
using MK.Sim.Life;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// «Разлад», «Надрыв», «Отдушины», «Цельность» and the change of heart (18 §3.3, §4.1–§4.3): R2 monthly, the yearly part of R3.
    /// </summary>
    public static class Discord
    {
        /// <summary>Bynames by the deepest trait (index = catalogue index of the trait, sorted by id) — chosen by id at runtime.</summary>
        private static readonly Dictionary<string, string> Bynames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tr.bold"] = "Храбрый", ["tr.timid"] = "Осторожный", ["tr.openhanded"] = "Щедрый", ["tr.miserly"] = "Бережливый",
            ["tr.meek"] = "Кроткий", ["tr.irascible"] = "Грозный", ["tr.straight"] = "Правдивый", ["tr.sly"] = "Хитроумный",
            ["tr.industrious"] = "Деятельный", ["tr.idle"] = "Беспечный", ["tr.clement"] = "Милостивый", ["tr.pitiless"] = "Суровый",
            ["tr.modest"] = "Смиренный", ["tr.haughty"] = "Гордый", ["tr.devout"] = "Благочестивый", ["tr.doubter"] = "Книжник",
            ["tr.sociable"] = "Приветливый", ["tr.solitary"] = "Молчаливый",
        };

        /// <summary>R2: natural relief, confidant, thresholds and breakdowns, the ailment seizure.</summary>
        public static void Monthly(World w)
        {
            CharacterId ruler = Rp.Ruler(w);
            List<InnerRow> inner = w.Roleplay.Inner;
            for (int i = 0; i < inner.Count; i++)
            {
                InnerRow r = inner[i];
                if (!Rp.Living(w, r.Char))
                {
                    continue;
                }

                if (r.Stress > 0)
                {
                    int relief = 1 + (HasConfidant(w, r.Char) ? 1 : 0);
                    Rp.AddStress(w, r.Char, -relief, true);
                }

                Thresholds(w, r, r.Char == ruler);
                if (r.Ailment && r.Char == ruler && w.Date.Month == 1 + (int)(r.Char.Index % 12) && r.LastSeizure.AddYears(2) <= w.Date)
                {
                    Rng rng = Rng.For(w.Seed, Rp.StreamSeize, r.Char.Packed, (ulong)w.Date.Days);
                    if (rng.ChancePercent(50))
                    {
                        r.LastSeizure = w.Date;
                        Rp.AddStress(w, r.Char, 15);
                        w.RpLog.Toast(w.Date, "seizure", "Приступ недуга: свеча прогорела сильнее", r.Char);
                    }
                }
            }

            if (!ruler.IsNone)
            {
                int st = w.Roleplay.InnerOf(ruler)?.Stress ?? 0;
                w.RpLog.Metrics.StressLevels[Rp.StressLevel(st)]++;
                w.RpLog.Metrics.RulerStressMax = Math.Max(w.RpLog.Metrics.RulerStressMax, st);
            }
        }

        private static bool HasConfidant(World w, CharacterId c)
        {
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if ((b.A == c || b.B == c) && b.Kind == Rp.Confidant && Rp.Living(w, b.Other(c)))
                {
                    return true;
                }
            }

            return false;
        }

        // First crossing of 100/200/300 (again after 4 years): the player gets the «Надрыв» «Весть» of the level; the AI an Отдушина.
        private static void Thresholds(World w, InnerRow r, bool player)
        {
            int lvl = Rp.StressLevel(r.Stress);
            if (lvl == 0)
            {
                return;
            }

            int bit = 1 << (lvl - 1);
            bool seen = (r.BreakLevelSeen & bit) != 0;
            GameDate last = r.LastBreak[lvl - 1];
            if (seen && last.AddYears(4) > w.Date)
            {
                return;
            }

            r.BreakLevelSeen |= (byte)bit;
            r.LastBreak[lvl - 1] = w.Date;
            Rng rng = Rng.For(w.Seed, Rp.StreamBreak, r.Char.Packed, (ulong)w.Date.Days);
            if (player)
            {
                w.RpLog.Metrics.Breakdowns++;
                if (w.RpLog.Metrics.FirstBreak.Days == 0)
                {
                    w.RpLog.Metrics.FirstBreak = w.Date;
                }
            }

            if (lvl == 3 && rng.NextInt(100) < 25)
            {
                // Недуг: the candle burns into the body (18 §4.2).
                r.Ailment = true;
                r.Stress = 150;
                int hb = w.RpContent.Traits.BitOf("tr.hidden_ailment");
                if (hb >= 0)
                {
                    Rp.SetBit(w, r.Char, hb, true);
                }

                w.RpLog.Annal(w.Date, Rp.Ruler(w), r.Char, Rp.NameOf(w, r.Char) + " слёг: Надрыв обернулся недугом", false, false, 2, 0, Rp.ReignNo(w));
                if (player)
                {
                    w.RpLog.Toast(w.Date, "breakdown", "Надрыв обернулся недугом", r.Char);
                }

                return;
            }

            if (player)
            {
                EventDef? d = w.EventCatalog.Find(Rp.Key("ev.c_breaking_" + (lvl * 100).ToString(System.Globalization.CultureInfo.InvariantCulture)));
                if (d != null && EventEngine.IsDue(w, d, r.Char, w.Date) && RpEvents.Bind(w, d, r.Char, null, out CharacterId[] actors))
                {
                    int id = EventEngine.Fire(w, d, r.Char, w.Date, default, actors);
                    w.RpLog.RpEvents.Add(id);
                    return;
                }
            }

            // Without a «Весть»: an Отдушина by nature takes half the candle away.
            int cope = rng.NextInt(8);
            int cb = w.RpContent.Traits.BitOfCoping(cope);
            if (cb >= 0)
            {
                Rp.SetBit(w, r.Char, cb, true);
            }

            Rp.AddStress(w, r.Char, -50, true);
            if (player)
            {
                w.RpLog.Toast(w.Date, "breakdown", "Надрыв: душа нашла отдушину", r.Char);
            }
        }

        /// <summary>Yearly: integrity drifts to 50, relief budget resets, a byname for a legend, the change of heart every 5 years.</summary>
        public static void Yearly(World w)
        {
            foreach (InnerRow r in w.Roleplay.Inner)
            {
                r.ReliefYear = 0;
                if (r.Integrity > 50)
                {
                    r.Integrity--;
                }
                else if (r.Integrity < 50)
                {
                    r.Integrity++;
                }

                if (r.Integrity >= 85 && r.Byname == 0 && Rp.Living(w, r.Char))
                {
                    if (r.LegendSince.Days == 0)
                    {
                        r.LegendSince = w.Date;
                    }
                    else if (r.LegendSince.AddYears(2) <= w.Date)
                    {
                        GiveByname(w, r.Char);
                    }
                }
                else if (r.Integrity < 85)
                {
                    r.LegendSince = default;
                }
            }

            if (w.Date.Year % 5 != 0)
            {
                return;
            }

            TraitCatalog cat = w.RpContent.Traits;
            foreach (PersonalityRow p in w.Roleplay.Personality)
            {
                for (int s = 0; s < 3; s++)
                {
                    if (p.Trait[s] != PersonalityRow.NoTrait && p.Detail == RpDetail.Full && p.Exp[s] == 0 && p.AgainstCur[s] + p.AgainstPrev[s] >= 12 && Rp.Living(w, p.Char))
                    {
                        int old = p.Trait[s];
                        int pair = cat.PairOf(old);
                        if (pair >= 0 && p.SlotOf(pair) < 0)
                        {
                            p.Trait[s] = (ushort)pair;
                            p.Exp[s] = 5;
                            p.Basis[s] = (byte)RpBasis.Grown;
                            string text = Rp.NameOf(w, p.Char) + ": перелом характера — был " + cat.NameOf(old) + ", стал " + cat.NameOf(pair);
                            w.RpLog.Annal(w.Date, Rp.Ruler(w), p.Char, text, false, false, 2, 0, Rp.ReignNo(w));
                            if (p.Char == Rp.Ruler(w))
                            {
                                w.RpLog.Toast(w.Date, "trait", text, p.Char);
                            }
                        }
                    }

                    p.AgainstPrev[s] = p.AgainstCur[s];
                    p.AgainstCur[s] = 0;
                }
            }
        }

        /// <summary>Gives the byname of the deepest trait (once).</summary>
        public static void GiveByname(World w, CharacterId c)
        {
            PersonalityRow? p = w.Roleplay.PersonalityOf(c);
            InnerRow inner = w.Roleplay.EnsureInner(c);
            if (p == null || inner.Byname != 0)
            {
                return;
            }

            int best = -1;
            for (int s = 0; s < 3; s++)
            {
                if (p.Trait[s] != PersonalityRow.NoTrait && (best < 0 || p.Exp[s] > p.Exp[best]))
                {
                    best = s;
                }
            }

            if (best < 0)
            {
                return;
            }

            inner.Byname = (ushort)(p.Trait[best] + 1);
            w.RpLog.Annal(w.Date, Rp.Ruler(w), c, "Люди прозвали " + Rp.NameOf(w, c) + " " + BynameRu(w, c), false, false, 3, 0, Rp.ReignNo(w));
        }

        /// <summary>The byname text (null when none).</summary>
        public static string? BynameRu(World w, CharacterId c)
        {
            InnerRow? inner = w.Roleplay.InnerOf(c);
            if (inner == null || inner.Byname == 0)
            {
                return null;
            }

            string id = w.RpContent.Traits.IdOf(inner.Byname - 1);
            return Bynames.TryGetValue(id, out string? s) ? s : null;
        }
    }
}
