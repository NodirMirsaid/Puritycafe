using System;
using System.Collections.Generic;
using MK.Content.Model;
using MK.Core.Hashing;

namespace MK.Sim.Roleplay
{
    /// <summary>Integer helpers of the role-play layer (depth multipliers, clamps).</summary>
    public static class RpMath
    {
        /// <summary>Depth 1..3 of an experience value (18 §3.3: 0–9, 10–24, 25–40).</summary>
        public static int DepthOf(int exp) => exp >= 25 ? 3 : exp >= 10 ? 2 : 1;

        /// <summary>Starting experience of a depth (18 §18.2: 5 / 15 / 30).</summary>
        public static byte ExpOf(int depth) => (byte)(depth >= 3 ? 30 : depth == 2 ? 15 : 5);

        /// <summary>Разлад multiplier «против» М as a fraction ×100 (×0.75 / ×1.0 / ×1.5).</summary>
        public static int AgainstMul100(int depth) => depth >= 3 ? 150 : depth == 2 ? 100 : 75;

        /// <summary>Clamp.</summary>
        public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    }

    /// <summary>Scheme kinds (18 §18.2 <c>Schemes.Kind</c>, list order is the byte).</summary>
    public static class SchemeKinds
    {
        /// <summary>Words.</summary>
        public static readonly string[] All = { "sway", "befriend", "match", "undermine", "find_secret", "conspiracy", "eliminate" };

        /// <summary>Склонить.</summary>
        public const int Sway = 0;

        /// <summary>Сблизиться.</summary>
        public const int Befriend = 1;

        /// <summary>Сватовство.</summary>
        public const int Match = 2;

        /// <summary>Подорвать доверие.</summary>
        public const int Undermine = 3;

        /// <summary>Сыскать тайну.</summary>
        public const int FindSecret = 4;

        /// <summary>Тайный сговор.</summary>
        public const int Conspiracy = 5;

        /// <summary>Устранить.</summary>
        public const int Eliminate = 6;

        /// <summary>Russian names.</summary>
        public static readonly string[] NameRu = { "Склонить", "Сблизиться", "Сватовство", "Подорвать доверие", "Сыскать тайну", "Тайный сговор", "Устранить" };

        /// <summary>Hostile kinds (≤ 1 at a time).</summary>
        public static bool IsHostile(int kind) => kind >= Undermine;

        /// <summary>Index of a word (with or without the <c>sch.</c> prefix), −1 when unknown.</summary>
        public static int IndexOf(string? word)
        {
            if (word == null)
            {
                return -1;
            }

            string w = word.StartsWith("sch.", StringComparison.Ordinal) ? word.Substring(4) : word;
            return Array.IndexOf(All, w);
        }
    }

    /// <summary>Secret kinds (18 §18.2 <c>Secrets.Kind</c>).</summary>
    public static class SecretKinds
    {
        /// <summary>Words.</summary>
        public static readonly string[] All = { "affair", "plot", "cowardice", "oathbreak", "theft", "heresy", "debt", "violence", "enemy_deal" };

        /// <summary>Russian labels.</summary>
        public static readonly string[] NameRu =
        {
            "Тайная связь", "Тайный сговор", "Трусость в бою", "Нарушенная клятва", "Казнокрадство", "Ересь", "Тайный долг", "Тайное убийство", "Тайная сделка с врагом",
        };

        /// <summary>Severity 1 medium, 2 heavy.</summary>
        public static readonly byte[] Severity = { 1, 2, 1, 2, 1, 1, 1, 2, 2 };

        /// <summary>Тайный сговор.</summary>
        public const int Plot = 1;

        /// <summary>Нарушенная клятва.</summary>
        public const int Oathbreak = 3;

        /// <summary>Казнокрадство.</summary>
        public const int Theft = 4;

        /// <summary>Тайное убийство.</summary>
        public const int Violence = 7;
    }

    /// <summary>
    /// The trait catalogue compiled for play (18 §14.1 <c>TraitCatalog</c>): the 18 personality traits sorted by id (ordinal; the
    /// index is the <c>Personality.Trait</c> value), all traits of <c>personality.yaml</c> sorted by id (the index is the bit in
    /// <c>CharacterRow.TraitsLo/Hi</c>), pairs, the «в нраве / против» deed tags of §3.2, the AI weights of §3.7 and the measures of
    /// faith and culture of §3.4. Static content, not hashed; <see cref="Checksum"/> identifies it.
    /// </summary>
    public sealed class TraitCatalog
    {
        /// <summary>Number of personality traits.</summary>
        public const int PersonalityCount = 18;

        /// <summary>The 8 AI weight axes (18 §3.7).</summary>
        public static readonly string[] AiAxes = { "Отвага", "Жадность", "Честь", "Жестокость", "Рассудочность", "Мстительность", "Рвение", "Общительность" };

        /// <summary>Axis indices.</summary>
        public const int Boldness = 0, Greed = 1, Honour = 2, Cruelty = 3, Rationality = 4, Vengefulness = 5, Zeal = 6, Sociability = 7;

        private static readonly Dictionary<string, (string[] In, string[] Against)> TagTable = new Dictionary<string, (string[], string[])>(StringComparer.Ordinal)
        {
            ["tr.bold"] = (new[] { "war.fight" }, new[] { "war.avoid", "war.tribute" }),
            ["tr.timid"] = (new[] { "war.avoid", "war.tribute" }, new[] { "war.fight" }),
            ["tr.openhanded"] = (new[] { "give.gift", "give.land" }, new[] { "take.dues", "refuse.ask" }),
            ["tr.miserly"] = (new[] { "take.dues", "refuse.ask" }, new[] { "give.gift", "give.land", "war.tribute" }),
            ["tr.meek"] = (new[] { "forgive" }, new[] { "punish" }),
            ["tr.irascible"] = (new[] { "punish" }, new[] { "forgive" }),
            ["tr.straight"] = (new[] { "truth", "oath.keep" }, new[] { "deceive", "oath.break" }),
            ["tr.sly"] = (new[] { "deceive" }, new[] { "truth" }),
            ["tr.industrious"] = (new[] { "duty" }, new[] { "ease" }),
            ["tr.idle"] = (new[] { "ease" }, new[] { "duty" }),
            ["tr.clement"] = (new[] { "mercy" }, new[] { "cruel", "war.raid" }),
            ["tr.pitiless"] = (new[] { "cruel", "war.raid" }, new[] { "mercy" }),
            ["tr.modest"] = (new[] { "humble" }, new[] { "pride" }),
            ["tr.haughty"] = (new[] { "pride" }, new[] { "humble", "war.tribute" }),
            ["tr.devout"] = (new[] { "faith.devout" }, new[] { "faith.lax" }),
            ["tr.doubter"] = (new[] { "faith.lax" }, new[] { "faith.devout" }),
            ["tr.sociable"] = (new[] { "social" }, new[] { "solitude" }),
            ["tr.solitary"] = (new[] { "solitude" }, new[] { "social" }),
        };

        // Отвага, Жадность, Честь, Жестокость, Рассудочность, Мстительность, Рвение, Общительность (18 §3.7).
        private static readonly Dictionary<string, int[]> AiTable = new Dictionary<string, int[]>(StringComparer.Ordinal)
        {
            ["tr.bold"] = new[] { 50, 0, 0, 0, -10, 0, 0, 0 },
            ["tr.timid"] = new[] { -50, 0, 0, 0, 20, 0, 0, 0 },
            ["tr.openhanded"] = new[] { 0, -40, 10, 0, 0, 0, 0, 10 },
            ["tr.miserly"] = new[] { 0, 50, 0, 0, 10, 0, 0, -10 },
            ["tr.meek"] = new[] { 0, 0, 10, -20, 20, -30, 0, 0 },
            ["tr.irascible"] = new[] { 20, 0, 0, 20, -30, 30, 0, 0 },
            ["tr.straight"] = new[] { 0, 0, 50, 0, 0, 0, 0, 10 },
            ["tr.sly"] = new[] { 0, 10, -40, 0, 20, 10, 0, 0 },
            ["tr.industrious"] = new[] { 10, 0, 10, 0, 20, 0, 0, 0 },
            ["tr.idle"] = new[] { -10, 0, 0, 0, -20, 0, 0, 10 },
            ["tr.clement"] = new[] { 0, 0, 20, -50, 0, -20, 0, 0 },
            ["tr.pitiless"] = new[] { 10, 10, -10, 40, 0, 20, 0, 0 },
            ["tr.modest"] = new[] { -10, -10, 20, 0, 0, -10, 20, 0 },
            ["tr.haughty"] = new[] { 10, 10, 0, 10, -10, 20, 0, -10 },
            ["tr.devout"] = new[] { 10, 0, 20, 0, 0, 0, 60, 0 },
            ["tr.doubter"] = new[] { 0, 10, 0, 0, 20, 0, -40, 0 },
            ["tr.sociable"] = new[] { 0, 0, 0, 0, 0, 0, 0, 50 },
            ["tr.solitary"] = new[] { 0, 0, 0, 0, 10, 0, 0, -50 },
        };

        // 18 §3.4: Christian virtues and vices; northern faith: virtues (почитаемо) and vices (презираемо).
        private static readonly string[] ChrVirtues = { "tr.modest", "tr.openhanded", "tr.meek", "tr.industrious", "tr.straight", "tr.clement", "tr.devout" };
        private static readonly string[] ChrVices = { "tr.haughty", "tr.miserly", "tr.irascible", "tr.idle", "tr.sly", "tr.doubter" };
        private static readonly string[] NorseVirtues = { "tr.haughty", "tr.openhanded", "tr.industrious", "tr.devout", "tr.bold" };
        private static readonly string[] NorseVices = { "tr.miserly", "tr.idle", "tr.timid" };

        // 18 §3.4 «мерило культуры»: valued / not tolerated, by culture group.
        private static readonly string[] AngloValued = { "tr.openhanded", "tr.bold", "tr.devout" };
        private static readonly string[] AngloDespised = { "tr.miserly" };
        private static readonly string[] NorseValued = { "tr.bold", "tr.openhanded" };
        private static readonly string[] NorseDespised = { "tr.timid" };
        private static readonly string[] BritValued = { "tr.openhanded", "tr.bold", "tr.sociable" };
        private static readonly string[] BritDespised = { "tr.miserly" };

        private readonly List<TraitRecord> _personality = new List<TraitRecord>();
        private readonly List<TraitRecord> _all = new List<TraitRecord>();
        private readonly Dictionary<string, int> _pIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _aIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        private int[] _pair = new int[0];
        private ulong[] _inTags = new ulong[0];
        private ulong[] _againstTags = new ulong[0];
        private int[][] _ai = new int[0][];
        private int[] _copingBits = new int[0];

        /// <summary>An empty catalogue (role-play off).</summary>
        public static TraitCatalog Empty { get; } = new TraitCatalog();

        /// <summary>Personality traits sorted by id.</summary>
        public IReadOnlyList<TraitRecord> Personality => _personality;

        /// <summary>All traits sorted by id.</summary>
        public IReadOnlyList<TraitRecord> All => _all;

        /// <summary>Checksum of ids and names.</summary>
        public ulong Checksum { get; private set; }

        /// <summary>Compiles the trait records of a pack.</summary>
        public static TraitCatalog Compile(IReadOnlyList<TraitRecord> traits)
        {
            if (traits is null)
            {
                throw new ArgumentNullException(nameof(traits));
            }

            var c = new TraitCatalog();
            foreach (TraitRecord t in traits)
            {
                c._all.Add(t);
                if (t.Kind == TraitKind.Personality)
                {
                    c._personality.Add(t);
                }
            }

            c._all.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));
            c._personality.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));
            for (int i = 0; i < c._personality.Count; i++)
            {
                c._pIndex[c._personality[i].Id] = i;
            }

            for (int i = 0; i < c._all.Count; i++)
            {
                c._aIndex[c._all[i].Id] = i;
            }

            int n = c._personality.Count;
            c._pair = new int[n];
            c._inTags = new ulong[n];
            c._againstTags = new ulong[n];
            c._ai = new int[n][];
            for (int i = 0; i < n; i++)
            {
                TraitRecord t = c._personality[i];
                c._pair[i] = t.Pair != null && c._pIndex.TryGetValue(t.Pair, out int p) ? p : -1;
                if (TagTable.TryGetValue(t.Id, out (string[] In, string[] Against) tags))
                {
                    c._inTags[i] = ActTags.Mask(tags.In);
                    c._againstTags[i] = ActTags.Mask(tags.Against);
                }

                c._ai[i] = AiTable.TryGetValue(t.Id, out int[]? w) ? w : new int[AiAxes.Length];
            }

            // Coping bits in file order of the 8 tr.cope_* (18 §18.2).
            string[] copeOrder = { "tr.cope_drinker", "tr.cope_recluse", "tr.cope_glutton", "tr.cope_flagellant", "tr.cope_reveller", "tr.cope_rage", "tr.cope_melancholy", "tr.cope_suspicious" };
            c._copingBits = new int[c._all.Count];
            for (int i = 0; i < c._all.Count; i++)
            {
                c._copingBits[i] = Array.IndexOf(copeOrder, c._all[i].Id);
            }

            var h = new XxHash64(0x5452414954434154UL);
            foreach (TraitRecord t in c._all)
            {
                h.Append(Fnv1a64.Hash(t.Id));
                h.Append(Fnv1a64.Hash(t.NameRu));
            }

            c.Checksum = h.Finish();
            return c;
        }

        /// <summary>Index of a personality trait id, −1 when unknown or not a personality trait.</summary>
        public int IndexOf(string? id) => id != null && _pIndex.TryGetValue(id, out int i) ? i : -1;

        /// <summary>Index of any trait id in <see cref="All"/> (the trait bit), −1 when unknown.</summary>
        public int BitOf(string? id) => id != null && _aIndex.TryGetValue(id, out int i) ? i : -1;

        /// <summary>Personality trait id of an index.</summary>
        public string IdOf(int index) => index >= 0 && index < _personality.Count ? _personality[index].Id : string.Empty;

        /// <summary>Russian name of a personality trait.</summary>
        public string NameOf(int index) => index >= 0 && index < _personality.Count ? _personality[index].NameRu : string.Empty;

        /// <summary>Depth label of a personality trait (levels_ru of the data).</summary>
        public string DepthLabel(int index, int depth)
        {
            if (index < 0 || index >= _personality.Count)
            {
                return string.Empty;
            }

            IReadOnlyList<string> l = _personality[index].LevelsRu;
            return depth >= 1 && depth <= l.Count ? l[depth - 1] : _personality[index].NameRu;
        }

        /// <summary>The opposite trait of the pair (−1 when none).</summary>
        public int PairOf(int index) => index >= 0 && index < _pair.Length ? _pair[index] : -1;

        /// <summary>«В нраве» tag mask of a trait.</summary>
        public ulong InTags(int index) => index >= 0 && index < _inTags.Length ? _inTags[index] : 0;

        /// <summary>«Против нрава» tag mask of a trait.</summary>
        public ulong AgainstTags(int index) => index >= 0 && index < _againstTags.Length ? _againstTags[index] : 0;

        /// <summary>AI weights row (8 axes) of a trait.</summary>
        public int[] AiWeights(int index) => index >= 0 && index < _ai.Length ? _ai[index] : new int[AiAxes.Length];

        /// <summary>Coping bit 0..7 of a trait bit, −1 when it is not an Отдушина.</summary>
        public int CopingBit(int bit) => bit >= 0 && bit < _copingBits.Length ? _copingBits[bit] : -1;

        /// <summary>Trait bit of coping bit <paramref name="coping"/>.</summary>
        public int BitOfCoping(int coping)
        {
            for (int i = 0; i < _copingBits.Length; i++)
            {
                if (_copingBits[i] == coping)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Measure of faith (18 §3.4): +1 virtue, −1 vice, 0 neutral for a trait under a faith (1-based faith index).</summary>
        public int FaithMeasure(int index, ushort faith)
        {
            string id = IdOf(index);
            string? fam = War.WarQueries.FaithFamily(faith);
            if (fam == "chr")
            {
                return Array.IndexOf(ChrVirtues, id) >= 0 ? 1 : Array.IndexOf(ChrVices, id) >= 0 ? -1 : 0;
            }

            if (faith > 0 && faith <= MK.Content.Validation.ReferenceData.Faiths.Count && MK.Content.Validation.ReferenceData.Faiths[faith - 1] == "norse")
            {
                return Array.IndexOf(NorseVirtues, id) >= 0 ? 1 : Array.IndexOf(NorseVices, id) >= 0 ? -1 : 0;
            }

            return 0;
        }

        /// <summary>Measure of culture (18 §3.4): +1 valued, −1 not tolerated, 0 neutral (1-based culture index).</summary>
        public int CultureMeasure(int index, ushort culture)
        {
            string id = IdOf(index);
            string grp = CultureGroup(culture);
            string[] valued = grp == "norse" ? NorseValued : grp == "brit" ? BritValued : grp == "anglo" ? AngloValued : new string[0];
            string[] despised = grp == "norse" ? NorseDespised : grp == "brit" ? BritDespised : grp == "anglo" ? AngloDespised : new string[0];
            return Array.IndexOf(valued, id) >= 0 ? 1 : Array.IndexOf(despised, id) >= 0 ? -1 : 0;
        }

        /// <summary>Culture group of a 1-based culture index: <c>anglo</c>, <c>norse</c>, <c>brit</c> or <c>other</c>.</summary>
        public static string CultureGroup(ushort culture)
        {
            if (culture == 0 || culture > MK.Content.Validation.ReferenceData.Cultures.Count)
            {
                return "other";
            }

            switch (MK.Content.Validation.ReferenceData.Cultures[culture - 1])
            {
                case "anglo_saxon":
                case "anglo_danish":
                    return "anglo";
                case "norse_danish":
                case "norse_gaelic":
                case "norwegian":
                case "danish":
                    return "norse";
                case "welsh":
                case "cornish":
                case "cumbric":
                case "breton":
                    return "brit";
                default:
                    return "other";
            }
        }
    }
}
