using System;
using System.Collections.Generic;
using System.IO;
using MK.Content.Validation;
using MK.Core.Entities;
using MK.Sim.State;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Life
{
    /// <summary>
    /// Succession law of a title (05 §9.1), stored in <see cref="TitleRow.SuccessionLaw"/>. 0 is the default law «Раздел»,
    /// so a title nobody assigned behaves as before DYN-02.
    /// </summary>
    public enum SuccessionLaw : byte
    {
        /// <summary>«Раздел»: all children of the admissible sex share the titles (05 §9.1 steps 1–6).</summary>
        Partition = 0,

        /// <summary>«Старший наследник»: the first heir of the «Раздел» order takes everything.</summary>
        Primogeniture = 1,

        /// <summary>«Лествица» (старший в роду): the eldest member of the dynasty by the gender law takes everything.</summary>
        Seniority = 2,

        /// <summary>
        /// «Старший этелинг» [ИГРА — название и формула] (14 §1.6, 17 §7.1): the eldest adult member of the house of the dead
        /// admitted by the gender law takes everything; with no adult in the house, the family order of «Раздел» names one heir
        /// (a minor son). Wessex 867: after Æthelred I the crown goes to his brother Alfred while the king's sons are minors.
        /// </summary>
        EldestAdultOfHouse = 3,
    }

    /// <summary>Gender law of a title (05 §9.2), stored in <see cref="TitleRow.GenderLaw"/>; 0 is «Предпочтение мужчин».</summary>
    public enum GenderLaw : byte
    {
        /// <summary>«Предпочтение мужчин»: men first, women when there are no men in the group.</summary>
        MalePreference = 0,

        /// <summary>«Мужская линия»: only men inherit (women still transmit to their sons).</summary>
        MaleOnly = 1,

        /// <summary>«Равное»: the order of birth only.</summary>
        Equal = 2,
    }

    /// <summary>How the titles of a dead character found their new holder (journal and mk-sim report).</summary>
    public enum SuccessionRoute : byte
    {
        /// <summary>Heirs by the law of the primary title (the family order or the eldest of the dynasty).</summary>
        Law = 0,

        /// <summary>No heir in the family: the nearest member of the dynasty (05 §9.1 step 1, last clause).</summary>
        Dynasty = 1,

        /// <summary>No heir at all: the titles escheat to the living liege.</summary>
        Liege = 2,

        /// <summary>No heir, no liege: the holder of the closest de jure title above takes each title.</summary>
        DejureAbove = 3,

        /// <summary>
        /// No heir, no liege, nobody above: the great vassals of the dead (else the holders of the titles de jure inside
        /// his realm) elect one of them [ИГРА].
        /// </summary>
        Election = 4,

        /// <summary>
        /// Nobody else under «Мужская линия»: the female line takes the titles rather than let them lapse (05 §9.2 «женщины
        /// передают притязания детям»; [ИГРА] last resort before vacancy).
        /// </summary>
        FemaleLine = 5,

        /// <summary>Nobody at all: the titles become vacant.</summary>
        Vacant = 6,
    }

    /// <summary>
    /// Terms of the AI consent to an arranged marriage (command 45 «Женить», 17 §6.1: «ИИ по мнению; прогноз в Свахе»), all
    /// [ИГРА]: the decider of the other side accepts when <c>расположение + base + per_rank × (ранг автора − ранг решающего) +
    /// min(prestige_cap, престиж / prestige_per) + heir_penalty (если это его главный наследник) + other_faith ≥ accept_at</c>.
    /// </summary>
    public sealed class MarriageTerms
    {
        /// <summary>Base of the sum (a marriage into a royal house is welcome).</summary>
        public int Base { get; set; } = 10;

        /// <summary>Per tier the author's house stands above the decider's.</summary>
        public int PerRank { get; set; } = 10;

        /// <summary>Prestige per point of consent.</summary>
        public int PrestigePer { get; set; } = 100;

        /// <summary>Cap of the prestige part.</summary>
        public int PrestigeCap { get; set; } = 20;

        /// <summary>When the other is the decider's main heir.</summary>
        public int HeirPenalty { get; set; } = -30;

        /// <summary>When the two are of different faith families.</summary>
        public int OtherFaith { get; set; } = -50;

        /// <summary>Threshold of consent.</summary>
        public int AcceptAt { get; set; }

        /// <summary>Opinion of the decider about the author after the wedding.</summary>
        public int BondOpinion { get; set; } = 15;

        /// <summary>Years of the bond opinion.</summary>
        public int BondYears { get; set; } = 10;
    }

    /// <summary>The law and gender law of one culture (or the default) with the basis in the spec.</summary>
    public sealed class SuccessionRule
    {
        /// <summary>Creates a rule.</summary>
        public SuccessionRule(SuccessionLaw law, GenderLaw gender)
        {
            Law = law;
            Gender = gender;
        }

        /// <summary>Succession law.</summary>
        public SuccessionLaw Law { get; }

        /// <summary>Gender law.</summary>
        public GenderLaw Gender { get; }
    }

    /// <summary>Malformed <c>balance/succession.yaml</c>: the message starts with <c>file:line:</c>.</summary>
    public sealed class SuccessionLoadException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public SuccessionLoadException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Laws of succession assigned at day 0 (DYN-02, 05 §9.1–§9.2) from <c>balance/succession.yaml</c>: a default rule
    /// and rules by culture of the realm, plus the fallback switches. Lookup only; nothing here is enumerated in the
    /// simulation.
    /// </summary>
    public sealed class SuccessionTables
    {
        private readonly List<string> _cultures = new List<string>();
        private readonly List<SuccessionRule> _rules = new List<SuccessionRule>();
        private readonly List<string> _titles = new List<string>();
        private readonly List<SuccessionRule> _titleRules = new List<SuccessionRule>();

        /// <summary>Rule of the titles whose realm culture has no row (05 §9.1: «Раздел» for most cultures of 867).</summary>
        public SuccessionRule Default { get; set; } = new SuccessionRule(SuccessionLaw.Partition, GenderLaw.MalePreference);

        /// <summary>The great vassals elect a successor when nobody else can take the titles [ИГРА].</summary>
        public bool VassalElection { get; set; } = true;

        /// <summary>Terms of the AI consent to «Женить» (command 45, section <c>marriage</c>; defaults when absent).</summary>
        public MarriageTerms Marriage { get; set; } = new MarriageTerms();

        /// <summary>Built-in defaults: every title «Раздел» with male preference, election on.</summary>
        public static SuccessionTables Defaults { get; } = new SuccessionTables();

        /// <summary>Number of culture rows.</summary>
        public int CultureCount => _cultures.Count;

        /// <summary>Adds (or replaces) the rule of a culture ID (<see cref="ReferenceData.Cultures"/>).</summary>
        public void SetCulture(string culture, SuccessionRule rule)
        {
            int i = _cultures.IndexOf(culture);
            if (i >= 0)
            {
                _rules[i] = rule;
                return;
            }

            _cultures.Add(culture);
            _rules.Add(rule);
        }

        /// <summary>Number of per-title overrides (<c>by_title</c>).</summary>
        public int TitleOverrideCount => _titles.Count;

        /// <summary>Sets the rule of one title by its content ID (<c>by_title</c>: wins over the culture of the realm).</summary>
        public void SetTitle(string titleId, SuccessionRule rule)
        {
            int i = _titles.IndexOf(titleId);
            if (i >= 0)
            {
                _titleRules[i] = rule;
                return;
            }

            _titles.Add(titleId);
            _titleRules.Add(rule);
        }

        /// <summary>The override of a title by its content key (FNV-1a 64 of the ID); null when none.</summary>
        public SuccessionRule? ForTitleKey(ulong contentKey)
        {
            if (contentKey == 0)
            {
                return null;
            }

            for (int i = 0; i < _titles.Count; i++)
            {
                if (MK.Core.Hashing.Fnv1a64.Hash(_titles[i]) == contentKey)
                {
                    return _titleRules[i];
                }
            }

            return null;
        }

        /// <summary>Rule for the culture index of the world (1-based position in <see cref="ReferenceData.Cultures"/>; 0 = unknown).</summary>
        public SuccessionRule ForCulture(ushort culture)
        {
            if (culture == 0 || culture > ReferenceData.Cultures.Count)
            {
                return Default;
            }

            int i = _cultures.IndexOf(ReferenceData.Cultures[culture - 1]);
            return i >= 0 ? _rules[i] : Default;
        }
    }

    /// <summary>
    /// Loads <c>balance/succession.yaml</c> (schema <c>mk.balance.succession/1</c>) and assigns the laws of the day-0
    /// titles. Strict like <see cref="DemographyLoader"/>: unknown keys, unknown cultures and unknown law names are errors.
    /// </summary>
    public static class SuccessionLoader
    {
        /// <summary>File name inside the balance directory.</summary>
        public const string FileName = "succession.yaml";

        /// <summary>Loads <c>succession.yaml</c> from <paramref name="balanceDirectory"/>; built-in defaults when the file is absent.</summary>
        public static SuccessionTables LoadDirectory(string balanceDirectory)
        {
            string path = Path.Combine(balanceDirectory, FileName);
            return File.Exists(path) ? Parse(File.ReadAllText(path), FileName) : new SuccessionTables();
        }

        /// <summary>Parses the YAML text; <paramref name="file"/> is used in messages.</summary>
        public static SuccessionTables Parse(string yaml, string file)
        {
            var stream = new YamlStream();
            try
            {
                stream.Load(new StringReader(yaml));
            }
            catch (YamlException ex)
            {
                throw new SuccessionLoadException(file + ":" + ex.Start.Line + ": YAML syntax error: " + ex.Message);
            }

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode rootNode))
            {
                throw new SuccessionLoadException(file + ":1: expected one YAML mapping document");
            }

            var root = new StrictYamlNode(rootNode, file, string.Empty, m => new SuccessionLoadException(m));
            if (root.Str("schema") != "mk.balance.succession/1")
            {
                throw root.Error("schema", "expected 'mk.balance.succession/1'");
            }

            root.Str("owner");
            root.Str("status");
            var t = new SuccessionTables { Default = Rule(root.Sub("default")) };
            StrictYamlNode cultures = root.Sub("by_culture");
            foreach (string c in cultures.Keys())
            {
                if (!Contains(ReferenceData.Cultures, c))
                {
                    throw cultures.Error(c, "unknown culture (not in ReferenceData.Cultures)");
                }

                t.SetCulture(c, Rule(cultures.Sub(c)));
            }

            cultures.Done();
            if (root.Has("by_title"))
            {
                StrictYamlNode titles = root.Sub("by_title");
                foreach (string id in titles.Keys())
                {
                    t.SetTitle(id, Rule(titles.Sub(id)));
                }

                titles.Done();
            }

            StrictYamlNode fallback = root.Sub("fallback");
            t.VassalElection = fallback.Bool("vassal_election");
            fallback.Done();
            if (root.Has("marriage"))
            {
                StrictYamlNode m = root.Sub("marriage");
                t.Marriage = new MarriageTerms
                {
                    Base = m.Int("base", -200, 200),
                    PerRank = m.Int("per_rank", 0, 100),
                    PrestigePer = m.Int("prestige_per", 1, 100000),
                    PrestigeCap = m.Int("prestige_cap", 0, 200),
                    HeirPenalty = m.Int("heir_penalty", -200, 0),
                    OtherFaith = m.Int("other_faith", -200, 0),
                    AcceptAt = m.Int("accept_at", -200, 200),
                    BondOpinion = m.Int("bond_opinion", 0, 200),
                    BondYears = m.Int("bond_years", 0, 100),
                };
                m.Done();
            }
            root.Done();
            return t;
        }

        /// <summary>
        /// Day 0 (DYN-02): every title takes the rule of the culture of its realm — the culture of its holder, for a vacant
        /// title the culture of the holder of the closest held de jure title above it, else the default rule. The law then
        /// stays with the title (changing a law, 05 §9.3, is not modelled yet).
        /// </summary>
        public static void AssignDayZero(World world, SuccessionTables tables)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (tables is null)
            {
                throw new ArgumentNullException(nameof(tables));
            }

            foreach (TitleId id in world.Titles)
            {
                ref TitleRow t = ref world.Titles.Get(id);
                SuccessionRule rule = tables.ForTitleKey(t.ContentKey) ?? tables.ForCulture(RealmCulture(world, id));
                t.SuccessionLaw = (byte)rule.Law;
                t.GenderLaw = (byte)rule.Gender;
            }
        }

        private static ushort RealmCulture(World world, TitleId id)
        {
            TitleId cur = id;
            for (int steps = 0; world.Titles.Contains(cur) && steps <= world.Titles.Count; steps++)
            {
                CharacterId h = world.Titles.Get(cur).Holder;
                if (world.Characters.Contains(h))
                {
                    return world.Characters.Get(h).Culture;
                }

                cur = world.Titles.Get(cur).DejureParent;
            }

            return 0;
        }

        private static SuccessionRule Rule(StrictYamlNode n)
        {
            SuccessionLaw law;
            switch (n.Str("law"))
            {
                case "partition": law = SuccessionLaw.Partition; break;
                case "primogeniture": law = SuccessionLaw.Primogeniture; break;
                case "seniority": law = SuccessionLaw.Seniority; break;
                case "eldest_adult_of_house": law = SuccessionLaw.EldestAdultOfHouse; break;
                default: throw n.Error("law", "expected partition, primogeniture, seniority or eldest_adult_of_house");
            }

            GenderLaw gender;
            switch (n.Str("gender"))
            {
                case "male_preference": gender = GenderLaw.MalePreference; break;
                case "male_only": gender = GenderLaw.MaleOnly; break;
                case "equal": gender = GenderLaw.Equal; break;
                default: throw n.Error("gender", "expected male_preference, male_only or equal");
            }

            if (n.Has("basis_ru"))
            {
                n.Str("basis_ru");
            }

            n.Done();
            return new SuccessionRule(law, gender);
        }

        private static bool Contains(IReadOnlyList<string> list, string s)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], s, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
