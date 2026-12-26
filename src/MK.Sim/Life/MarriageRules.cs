using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Life
{
    /// <summary>One part of the consent sum (PR-4: «любое число раскладывается на ≤ 5 слагаемых»).</summary>
    public readonly struct ConsentTerm
    {
        /// <summary>Creates a term.</summary>
        public ConsentTerm(string labelRu, int value)
        {
            LabelRu = labelRu;
            Value = value;
        }

        /// <summary>Russian label.</summary>
        public string LabelRu { get; }

        /// <summary>Value.</summary>
        public int Value { get; }
    }

    /// <summary>
    /// Forecast «Согласятся / Откажут» of command 45 (17 §6.1, S15): who decides for the other side, the sum and its parts, and the
    /// blocking reason when the marriage is impossible. The command applies exactly this forecast (preview = result).
    /// </summary>
    public sealed class MarriageForecast
    {
        /// <summary>Blocking code (<c>NotAdult</c>, <c>AlreadyMarried</c>, <c>Kin</c>, <c>NotOwner</c>, <c>Invalid</c>) or null.</summary>
        public string? Blocker { get; internal set; }

        /// <summary>Russian reason of the blocker.</summary>
        public string? BlockerRu { get; internal set; }

        /// <summary>Who answers for the other side (the author himself when both are his).</summary>
        public CharacterId Decider { get; internal set; }

        /// <summary>The consent sum.</summary>
        public int Score { get; internal set; }

        /// <summary>Parts of <see cref="Score"/>, largest first (≤ 5).</summary>
        public List<ConsentTerm> Terms { get; } = new List<ConsentTerm>();

        /// <summary>True when the command would apply: no blocker and consent.</summary>
        public bool Accepts => Blocker == null && Score >= Threshold;

        /// <summary>The threshold of consent.</summary>
        public int Threshold { get; internal set; }
    }

    /// <summary>
    /// Arranged marriages «Женить» (command 45, 17 §6.1, 05 §15.2): who may order them, the checks (age, marital state, kinship,
    /// faith of the clergy), the AI consent by opinion (<see cref="MarriageTerms"/>) and the wedding with its bond. Read-only parts
    /// (<see cref="Forecast"/>) never change the world.
    /// </summary>
    public static class MarriageRules
    {
        /// <summary>Age of majority for marriage and the «взрослый» of 05 §5 (16 years).</summary>
        public const int AdultAge = Succession.AdultAge;

        /// <summary>Who answers for <paramref name="id"/>: itself when landed or the head of its court, else the lord of its court.</summary>
        public static CharacterId Decider(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Indexes.TitlesOf(world, id).Length > 0)
            {
                return id;
            }

            CharacterId lord = LifeRules.CourtOf(world, id);
            return LifeRules.IsLiving(world, lord) ? lord : id;
        }

        /// <summary>
        /// True when <paramref name="author"/> may order the marriage of <paramref name="id"/>: itself, a member of its court, or a
        /// member of its house living in its realm.
        /// </summary>
        public static bool UnderAuthority(World world, CharacterId author, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (id == author)
            {
                return true;
            }

            if (Decider(world, id) == author)
            {
                return true;
            }

            ref CharacterRow c = ref world.Characters.Get(id);
            ref CharacterRow a = ref world.Characters.Get(author);
            return !a.House.IsNone && c.House == a.House && world.Indexes.TitlesOf(world, id).Length == 0
                && WarQueries.TopLiege(world, LifeRules.CourtOf(world, id)) == WarQueries.TopLiege(world, author);
        }

        /// <summary>Checks of the couple alone: both living, of age, unmarried, of different sexes, not clergy, not close kin. Null when fine, else the code.</summary>
        public static string? CheckCouple(World world, CharacterId a, CharacterId b) => CheckCouple(world, a, b, out _);

        /// <summary><see cref="CheckCouple(World, CharacterId, CharacterId)"/> with the Russian reason.</summary>
        public static string? CheckCouple(World world, CharacterId a, CharacterId b, out string? reasonRu)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            reasonRu = null;
            if (!LifeRules.IsLiving(world, a) || !LifeRules.IsLiving(world, b) || a == b)
            {
                reasonRu = "Один из двоих не жив";
                return "Invalid";
            }

            ref CharacterRow ra = ref world.Characters.Get(a);
            ref CharacterRow rb = ref world.Characters.Get(b);
            if (ra.IsFemale == rb.IsFemale || ((ra.Flags | rb.Flags) & CharacterFlags.Clergy) != 0)
            {
                reasonRu = ra.IsFemale == rb.IsFemale ? "Брак возможен только между мужчиной и женщиной" : "Духовное лицо не вступает в брак";
                return "Invalid";
            }

            GameDate date = world.Date;
            if (LifeRules.Age(ra, date) < AdultAge || LifeRules.Age(rb, date) < AdultAge)
            {
                reasonRu = "Нет 16 лет";
                return "NotAdult";
            }

            if (LifeRules.IsLiving(world, ra.PrimarySpouse) || LifeRules.IsLiving(world, rb.PrimarySpouse))
            {
                reasonRu = "Уже в браке";
                return "AlreadyMarried";
            }

            if (LifeRules.AreCloseKin(world, a, b))
            {
                reasonRu = "Близкое родство";
                return "Kin";
            }

            return null;
        }

        /// <summary>
        /// Forecast of command 45 by <paramref name="author"/> for the couple (S15 «Согласятся»): the checks, then the consent of the
        /// decider of the side not under the author's authority (none needed when both are his).
        /// </summary>
        public static MarriageForecast Forecast(World world, BalanceTables? balance, CharacterId author, CharacterId a, CharacterId b)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            MarriageTerms m = balance?.Succession?.Marriage ?? new MarriageTerms();
            var f = new MarriageForecast { Threshold = m.AcceptAt };
            if (!LifeRules.IsLiving(world, author))
            {
                f.Blocker = "NotOwner";
                f.BlockerRu = "Приказ некому отдать";
                return f;
            }

            f.Blocker = CheckCouple(world, a, b, out string? why);
            f.BlockerRu = why;
            if (f.Blocker != null)
            {
                return f;
            }

            bool ownA = UnderAuthority(world, author, a);
            bool ownB = UnderAuthority(world, author, b);
            if (!ownA && !ownB)
            {
                f.Blocker = "NotOwner";
                f.BlockerRu = "Ни один из двоих не при вашем дворе";
                return f;
            }

            if (ownA && ownB)
            {
                f.Decider = author;
                f.Score = m.AcceptAt;
                f.Terms.Add(new ConsentTerm("Оба при вашем дворе", 0));
                return f;
            }

            CharacterId other = ownA ? b : a;
            CharacterId decider = Decider(world, other);
            f.Decider = decider;
            if ((world.Characters.Get(decider).Flags & CharacterFlags.Player) != 0 && decider != author)
            {
                f.Blocker = "NotOwner";
                f.BlockerRu = "Другой игрок решает сам";
                return f;
            }

            Consent(world, balance, m, author, decider, other, f.Terms);
            int sum = 0;
            foreach (ConsentTerm t in f.Terms)
            {
                sum += t.Value;
            }

            f.Score = sum;
            return f;
        }

        // The parts of the consent sum of the decider (≤ 5 non-zero ones, largest by magnitude first).
        private static void Consent(World world, BalanceTables? balance, MarriageTerms m, CharacterId author, CharacterId decider, CharacterId other, List<ConsentTerm> into)
        {
            var parts = new List<ConsentTerm>
            {
                new ConsentTerm("Брачный обычай", m.Base),
                new ConsentTerm("Расположение к вам", Opinion(world, balance, decider, author)),
                new ConsentTerm("Ранг вашего дома", m.PerRank * ((int)world.TopTier(author) - (int)world.TopTier(decider))),
            };
            int prestige = world.Rulers.Contains(author) ? Math.Max(0, world.Rulers.Get(author).Prestige.FloorToInt()) : 0;
            parts.Add(new ConsentTerm("Слава", Math.Min(m.PrestigeCap, prestige / Math.Max(1, m.PrestigePer))));
            if (decider != other)
            {
                List<CharacterId> heirs = Succession.Heirs(world, decider);
                if (heirs.Count > 0 && heirs[0] == other)
                {
                    parts.Add(new ConsentTerm("Их главный наследник", m.HeirPenalty));
                }
            }
            else if (world.Indexes.TitlesOf(world, other).Length > 0)
            {
                parts.Add(new ConsentTerm("Сам правитель", m.HeirPenalty));
            }

            string? fa = WarQueries.FaithFamily(world.Characters.Get(author).Faith);
            string? fo = WarQueries.FaithFamily(world.Characters.Get(other).Faith);
            if (fa != null && fo != null && fa != fo)
            {
                parts.Add(new ConsentTerm("Иная вера", m.OtherFaith));
            }

            parts.RemoveAll(p => p.Value == 0 && p.LabelRu != "Расположение к вам");
            parts.Sort((x, y) =>
            {
                int c = Math.Abs(y.Value).CompareTo(Math.Abs(x.Value));
                return c != 0 ? c : string.CompareOrdinal(x.LabelRu, y.LabelRu);
            });
            for (int i = 0; i < parts.Count; i++)
            {
                if (i < 4 || parts.Count == 5)
                {
                    into.Add(parts[i]);
                }
                else
                {
                    // Fold the tail into one «Прочее» term so the sum still adds up with ≤ 5 parts.
                    int rest = 0;
                    for (int j = i; j < parts.Count; j++)
                    {
                        rest += parts[j].Value;
                    }

                    into.Add(new ConsentTerm("Прочее", rest));
                    break;
                }
            }
        }

        /// <summary>Opinion of <paramref name="from"/> about <paramref name="to"/> (the war-ext proxy of 05 §11.1, else stored modifiers only).</summary>
        public static int Opinion(World world, BalanceTables? balance, CharacterId from, CharacterId to)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Characters.Contains(from) || !world.Characters.Contains(to))
            {
                return 0;
            }

            if (world.RoleplayEnabled)
            {
                return MK.Sim.Roleplay.RoleplayOpinion.Total(world, from, to);
            }

            if (balance?.War != null)
            {
                return WarExt.Of(world, balance, balance.War).Opinion(world, from, to);
            }

            int o = 0;
            List<OpinionMod> mods = world.Wars.Ext.Opinions;
            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i].From == from && mods[i].To == to)
                {
                    o += mods[i].Value;
                }
            }

            return o;
        }

        /// <summary>
        /// The wedding of a checked couple ordered by <paramref name="author"/>: <see cref="LifeRules.Marry"/> (husband first), the
        /// journal entry <see cref="LifeEventKind.ArrangedMarriage"/> and the bond opinion of the other side's decider.
        /// </summary>
        public static void Wed(World world, BalanceTables? balance, CharacterId author, CharacterId a, CharacterId b)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            bool aMale = !world.Characters.Get(a).IsFemale;
            CharacterId husband = aMale ? a : b;
            CharacterId wife = aMale ? b : a;
            CharacterId other = UnderAuthority(world, author, a) ? b : a;
            CharacterId decider = Decider(world, other);
            LifeRules.Marry(world, husband, wife);
            world.LifeLog?.Add(new LifeEvent(world.Date, LifeEventKind.ArrangedMarriage, husband, wife, TitleId.None));
            MarriageTerms m = balance?.Succession?.Marriage ?? new MarriageTerms();
            if (decider != author && LifeRules.IsLiving(world, decider) && m.BondOpinion != 0)
            {
                world.Wars.Ext.Opinions.Add(new OpinionMod(decider, author, m.BondOpinion, world.Date.AddYears(Math.Max(1, m.BondYears))));
            }
        }
    }
}
