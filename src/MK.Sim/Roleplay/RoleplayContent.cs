using System;
using System.Collections.Generic;
using MK.Content.Model;
using MK.Core;
using MK.Core.Hashing;

namespace MK.Sim.Roleplay
{
    /// <summary>One kind of the «Зарубка» catalogue (18 §5.2): default valence, class, inheritance and the text template.</summary>
    public readonly struct MemoryKindDef
    {
        /// <summary>Creates a definition.</summary>
        public MemoryKindDef(string id, int valence, MemoryClass cls, int inherit, string textRu)
        {
            Id = id;
            Valence = valence;
            Class = cls;
            Inherit = inherit;
            TextRu = textRu;
        }

        /// <summary>Word (without <c>mem.</c>).</summary>
        public string Id { get; }

        /// <summary>Default valence.</summary>
        public int Valence { get; }

        /// <summary>Class.</summary>
        public MemoryClass Class { get; }

        /// <summary>Inheritance 0/50/100.</summary>
        public int Inherit { get; }

        /// <summary>Text template; <c>{год}</c> is the year.</summary>
        public string TextRu { get; }
    }

    /// <summary>The «Зарубки» catalogue of 18 §5.2, in the order of <see cref="EventVocabulary.MemoryKinds"/> (the index is the kind).</summary>
    public static class MemoryKinds
    {
        private const MemoryClass E = MemoryClass.Eternal;
        private const MemoryClass L = MemoryClass.Long;
        private const MemoryClass S = MemoryClass.Short;

        /// <summary>All kinds.</summary>
        public static readonly MemoryKindDef[] All =
        {
            new MemoryKindDef("helped", 2, L, 50, "в {год} вы помогли ему в нужде"),
            new MemoryKindDef("refused_help", -2, L, 50, "в {год} вы отказали ему в помощи"),
            new MemoryKindDef("gift", 1, S, 0, "в {год} вы одарили его"),
            new MemoryKindDef("rich_gift", 2, S, 0, "в {год} вы щедро одарили его"),
            new MemoryKindDef("gift_scorned", -1, S, 0, "в {год} вы отвергли его дар"),
            new MemoryKindDef("loan_given", 1, L, 0, "в {год} вы дали ему в долг"),
            new MemoryKindDef("granted_land", 3, E, 100, "в {год} вы пожаловали ему землю"),
            new MemoryKindDef("denied_share", -3, E, 50, "в {год} вы не дали ему доли"),
            new MemoryKindDef("title_revoked", -3, E, 100, "в {год} вы отняли у него землю"),
            new MemoryKindDef("council_seat", 2, L, 0, "в {год} вы призвали его в витан"),
            new MemoryKindDef("passed_over", -1, L, 0, "в {год} вы обошли его, выбрав другого"),
            new MemoryKindDef("dismissed_council", -2, L, 0, "в {год} вы удалили его из витана"),
            new MemoryKindDef("praised", 1, S, 0, "в {год} вы похвалили его при всех"),
            new MemoryKindDef("rebuked", -1, S, 0, "в {год} вы упрекнули его при всех"),
            new MemoryKindDef("banished", -3, E, 50, "в {год} вы удалили его от двора"),
            new MemoryKindDef("honoured_in_hall", 2, L, 0, "в {год} вы почтили его кольцом в зале"),
            new MemoryKindDef("fought_beside", 2, L, 0, "в {год} вы с ним бились бок о бок"),
            new MemoryKindDef("saved_life", 3, E, 50, "в {год} вы спасли ему жизнь"),
            new MemoryKindDef("abandoned_in_war", -3, E, 50, "в {год} вы бросили его в беде"),
            new MemoryKindDef("paid_enemy", -1, L, 0, "в {год} вы откупились от врага серебром"),
            new MemoryKindDef("defended_land", 2, E, 50, "в {год} вы отстояли землю"),
            new MemoryKindDef("kin_fell_in_your_war", -2, L, 50, "в {год} в вашей войне пал его родич"),
            new MemoryKindDef("spared_me", 3, E, 50, "в {год} вы пощадили его"),
            new MemoryKindDef("executed_kin", -3, E, 100, "в {год} вы казнили его родича"),
            new MemoryKindDef("hostage_kept_well", 2, L, 0, "в {год} он жил у вас заложником, и вы были к нему добры"),
            new MemoryKindDef("endowed_church", 2, L, 0, "в {год} вы дали землю обители"),
            new MemoryKindDef("refused_church", -2, L, 0, "в {год} вы отказали обители"),
            new MemoryKindDef("penance", 1, S, 0, "в {год} вы покаялись по его слову"),
            new MemoryKindDef("defied_bishop", -2, L, 0, "в {год} вы отвергли его упрёк"),
            new MemoryKindDef("godparent", 3, E, 50, "в {год} вы приняли его из купели"),
            new MemoryKindDef("broke_sanctuary", -3, E, 0, "в {год} вы нарушили право убежища"),
            new MemoryKindDef("judged_for", 2, L, 0, "в {год} вы рассудили в его пользу"),
            new MemoryKindDef("judged_against", -2, L, 0, "в {год} вы рассудили против него"),
            new MemoryKindDef("fined", -1, S, 0, "в {год} вы взяли с него пеню"),
            new MemoryKindDef("pardoned", 2, L, 0, "в {год} вы помиловали его"),
            new MemoryKindDef("oath_sworn", 1, L, 0, "в {год} он клялся вам в верности"),
            new MemoryKindDef("oath_broken_to_me", -3, E, 50, "в {год} вы нарушили данное ему слово"),
            new MemoryKindDef("lied_to_me", -2, L, 0, "в {год} вы солгали ему"),
            new MemoryKindDef("secret_kept", 2, L, 0, "в {год} вы сохранили его тайну"),
            new MemoryKindDef("blackmailed", -3, E, 0, "в {год} вы держали его тайной"),
            new MemoryKindDef("scheme_discovered", -3, E, 50, "в {год} он раскрыл ваш замысел против него"),
            new MemoryKindDef("married_well", 2, E, 50, "в {год} вы устроили брак его дома"),
            new MemoryKindDef("match_refused", -2, L, 0, "в {год} вы отвергли его сватовство"),
            new MemoryKindDef("mentored", 2, E, 0, "вы были его воспитателем"),
            new MemoryKindDef("mourned_with", 2, L, 0, "в {год} вы горевали вместе с ним"),
            new MemoryKindDef("blessed", 3, E, 50, "перед смертью отец благословил вас при всех"),
            new MemoryKindDef("reconciled", 1, L, 0, "в {год} вы с ним примирились"),
            new MemoryKindDef("insulted_kin", -2, L, 0, "в {год} вы дали в обиду его родича"),
            new MemoryKindDef("feasted", 1, S, 0, "в {год} вы пировали с ним"),
            new MemoryKindDef("trusted_child", 2, L, 0, "в {год} вы доверили ему воспитание ребёнка"),
            new MemoryKindDef("entrusted", 1, L, 0, "в {год} вы дали ему поручение"),
            new MemoryKindDef("rumour", -2, L, 0, "о нём ходят худые слухи"),
        };

        /// <summary>Index of a word (with or without <c>mem.</c>), −1 when unknown.</summary>
        public static int IndexOf(string? word)
        {
            if (word == null)
            {
                return -1;
            }

            string w = word.StartsWith("mem.", StringComparison.Ordinal) ? word.Substring(4) : word;
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Id == w)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Kind index by word (throws for an unknown word: a programming error).</summary>
        public static ushort K(string word)
        {
            int i = IndexOf(word);
            if (i < 0)
            {
                throw new ArgumentException("unknown memory kind " + word, nameof(word));
            }

            return (ushort)i;
        }
    }

    /// <summary>A «Зарок» of the catalogue (18 §4.4).</summary>
    public sealed class VowDef
    {
        /// <summary>Word (without <c>vow.</c>).</summary>
        public string Id { get; internal set; } = string.Empty;

        /// <summary>FNV-1a 64 of <c>vow.&lt;word&gt;</c>.</summary>
        public ulong Key { get; internal set; }

        /// <summary>Name.</summary>
        public string NameRu { get; internal set; } = string.Empty;

        /// <summary>Milestone texts.</summary>
        public string[] MilestonesRu { get; internal set; } = new string[0];

        /// <summary>Reward text.</summary>
        public string RewardRu { get; internal set; } = string.Empty;

        /// <summary>Penalty text on abandoning.</summary>
        public string FailRu { get; internal set; } = "Разлад тяжелеет, Цельность тускнеет";

        /// <summary>Prestige reward.</summary>
        public int Prestige { get; internal set; }

        /// <summary>Piety reward.</summary>
        public int Piety { get; internal set; }

        /// <summary>Trait linked to the vow (+3 experience per milestone), −1 none.</summary>
        public string? Trait { get; internal set; }
    }

    /// <summary>The vow catalogue of 18 §4.4 (milestone checks live in <c>VowSystem</c>).</summary>
    public static class VowCatalog
    {
        /// <summary>All vows.</summary>
        public static readonly VowDef[] All =
        {
            V("shield_of_land", "Щит земли", 300, 0, null, "Престиж +300; память вассалов «отстоял землю»", "3 года без потери столицы", "Победа в битве", "Два бурга с крепкой оградой", "5 лет мира без дани"),
            V("bookman", "Вернуть книжность", 0, 200, "tr.industrious", "Благочестие +200; черта «Книжник»", "Учёный при дворе", "Школа при дворе", "Книга для епископов", "Тэны учатся письму"),
            V("brothers_accord", "Согласие с братом", 250, 0, "tr.straight", "Престиж +250; брат не забудет", "Брат назван наследником или «вторым»", "Уговор о детях при витане", "Удел не роздан чужим, пока жив брат", "Кровная нить с братом тёплая до конца"),
            V("wessex_letters", "Отстоять Уэссекс и вернуть книжность", 360, 240, "tr.industrious", "Престиж и благочестие; черта «Книжник»", "3 года без потери столицы", "Победа в битве", "Учёный при дворе", "Книга для епископов", "Свод законов"),
            V("builder", "Строитель", 250, 0, "tr.industrious", "Престиж +250; черта «Строитель»", "Три постройки", "Обжитость столицы 30", "Церковь или обитель"),
            V("lawgiver", "Законник", 250, 0, "tr.straight", "Престиж +250", "Пять тяжб рассужены самим", "Пять лет без смуты", "Свод законов"),
            V("pilgrim", "Паломник", 0, 300, "tr.devout", "Благочестие +300; духовенство расположено", "Благочестие 500", "Милостыня в Рим", "Дар обители"),
            V("revenge", "Месть", 0, 0, "tr.irascible", "Разлад отступает", "Враг разбит или лишён земли", "Враг в плену или мёртв", "Нить вражды закрыта"),
            V("great_marriage", "Великий брак", 250, 0, null, "Престиж +250", "Брак наследника с королевским домом", "Внук", "Сват в вашей войне"),
            V("kin_unity", "Единство рода", 300, 0, "tr.meek", "Престиж +300; род помнит", "10 лет без сговора родичей", "Все взрослые родичи расположены", "Примирение с обиженным родичем"),
            V("sword_glory", "Слава меча", 400, 0, "tr.bold", "Престиж +400", "Три победы лично", "Великая битва", "Прозвище по Храброму"),
            V("crown_by_right", "Корона по праву", 500, 0, "tr.haughty", "Престиж +500", "Три сторонника в сговоре", "Войско не слабее войска держателя", "Коронация", "Удержать пять лет"),
            V("peace_of_soul", "Покой души", 0, 0, "tr.modest", "Отдушина снимается; Цельность +10", "Разлад ниже 50", "Исповедь", "Дар обители"),
        };

        /// <summary>The vow with key <paramref name="key"/> (null when unknown).</summary>
        public static VowDef? Find(ulong key)
        {
            foreach (VowDef v in All)
            {
                if (v.Key == key)
                {
                    return v;
                }
            }

            return null;
        }

        /// <summary>The vow with word <paramref name="word"/> (with or without <c>vow.</c>).</summary>
        public static VowDef? Find(string? word)
        {
            if (word == null)
            {
                return null;
            }

            string w = word.StartsWith("vow.", StringComparison.Ordinal) ? word : "vow." + word;
            return Find(Fnv1a64.Hash(w));
        }

        private static VowDef V(string id, string name, int prestige, int piety, string? trait, string reward, params string[] steps)
            => new VowDef { Id = id, Key = Fnv1a64.Hash("vow." + id), NameRu = name, Prestige = prestige, Piety = piety, Trait = trait, RewardRu = reward, MilestonesRu = steps };
    }

    /// <summary>A compiled personality of a historical person (<c>personality.yaml</c>).</summary>
    public sealed class PersonalityDef
    {
        /// <summary>Content key of the character.</summary>
        public ulong Character { get; internal set; }

        /// <summary>Character id.</summary>
        public string CharacterId { get; internal set; } = string.Empty;

        /// <summary>Trait indices (personality), depth and basis.</summary>
        public List<(int Trait, int Depth, RpBasis Basis, string? NoteRu)> Traits { get; } = new List<(int, int, RpBasis, string?)>();

        /// <summary>Extra trait bits with their from/until dates (null = open) and education level.</summary>
        public List<(int Bit, GameDate? From, GameDate? Until, int Level, string? NoteRu)> Extra { get; } = new List<(int, GameDate?, GameDate?, int, string?)>();

        /// <summary>Basis text.</summary>
        public string BasisRu { get; internal set; } = string.Empty;

        /// <summary>Interpretation line.</summary>
        public string InterpretationRu { get; internal set; } = string.Empty;

        /// <summary>Historical vow word (null none).</summary>
        public string? HistoricalVow { get; internal set; }

        /// <summary>Historical vow text.</summary>
        public string? HistoricalVowRu { get; internal set; }

        /// <summary>Starting threads: other person key, arc, tension, from.</summary>
        public List<(ulong With, string Arc, int Tension, GameDate? From, string BasisRu)> Relations { get; } = new List<(ulong, string, int, GameDate?, string)>();

        /// <summary>Source loci per trait id (claims «traits.tr.*»).</summary>
        public Dictionary<string, string> TraitSources { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// The static role-play content of a world (not hashed; <see cref="Checksum"/>): the trait catalogue and the compiled
    /// personalities of <c>personality.yaml</c> by character content key.
    /// </summary>
    public sealed class RoleplayContent
    {
        private readonly List<PersonalityDef> _people = new List<PersonalityDef>();

        /// <summary>Empty content (role-play off).</summary>
        public static RoleplayContent Empty { get; } = new RoleplayContent();

        /// <summary>Traits.</summary>
        public TraitCatalog Traits { get; private set; } = TraitCatalog.Empty;

        /// <summary>Personalities in content order.</summary>
        public IReadOnlyList<PersonalityDef> People => _people;

        /// <summary>Checksum.</summary>
        public ulong Checksum { get; private set; }

        /// <summary>The personality of character content key <paramref name="key"/> (null when none).</summary>
        public PersonalityDef? Find(ulong key)
        {
            if (key == 0)
            {
                return null;
            }

            for (int i = 0; i < _people.Count; i++)
            {
                if (_people[i].Character == key)
                {
                    return _people[i];
                }
            }

            return null;
        }

        /// <summary>Compiles the traits and personalities of a pack.</summary>
        public static RoleplayContent Compile(IReadOnlyList<TraitRecord> traits, IReadOnlyList<PersonalityRecord> people)
        {
            if (traits is null || people is null)
            {
                throw new ArgumentNullException(nameof(traits));
            }

            var c = new RoleplayContent { Traits = TraitCatalog.Compile(traits) };
            var h = new XxHash64(0x5250434F4E54454EUL);
            h.Append(c.Traits.Checksum);
            foreach (PersonalityRecord p in people)
            {
                var d = new PersonalityDef
                {
                    Character = Fnv1a64.Hash(p.Character),
                    CharacterId = p.Character,
                    BasisRu = p.TraitBasisRu,
                    InterpretationRu = p.InterpretationRu,
                    HistoricalVow = p.HistoricalVow,
                    HistoricalVowRu = p.HistoricalVowRu,
                };
                foreach (PersonalityTrait t in p.Traits)
                {
                    int i = c.Traits.IndexOf(t.Trait);
                    if (i >= 0)
                    {
                        RpBasis b = t.Basis == TraitBasisKind.Source ? RpBasis.Source : t.Basis == TraitBasisKind.Inference ? RpBasis.Inference : RpBasis.Role;
                        d.Traits.Add((i, t.Depth, b, t.NoteRu));
                    }
                }

                foreach (ExtraTrait x in p.Extra)
                {
                    int bit = c.Traits.BitOf(x.Trait);
                    if (bit >= 0)
                    {
                        d.Extra.Add((bit, Date(x.From, true), Date(x.Until, false), x.Level ?? 0, x.NoteRu));
                    }
                }

                foreach (PersonalityRelation r in p.Relations)
                {
                    d.Relations.Add((Fnv1a64.Hash(r.With), r.Arc, r.Tension, Date(r.From, true), r.BasisRu));
                }

                foreach (Claim cl in p.Claims)
                {
                    if (cl.Field.StartsWith("traits.", StringComparison.Ordinal) && cl.Sources.Count > 0)
                    {
                        SourceRef s = cl.Sources[0];
                        d.TraitSources[cl.Field.Substring(7)] = s.Src.Replace("src.", string.Empty) + (string.IsNullOrEmpty(s.Locus) ? string.Empty : ", " + s.Locus);
                    }
                }

                h.Append(d.Character);
                h.Append(d.Traits.Count);
                c._people.Add(d);
            }

            c.Checksum = h.Finish();
            return c;
        }

        private static GameDate? Date(MK.Content.Dates.EdtfDate? d, bool start)
        {
            if (d == null)
            {
                return null;
            }

            return start ? d.Earliest : d.Latest;
        }
    }
}
