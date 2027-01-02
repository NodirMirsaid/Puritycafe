using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.Roleplay
{
    /// <summary>Detail level of a character's personality (18 §1.1).</summary>
    public enum RpDetail : byte
    {
        /// <summary>«Упрощённая» модель: three traits without depth, no memories, threads or discord.</summary>
        Simple = 0,

        /// <summary>«Полная» модель.</summary>
        Full = 1,
    }

    /// <summary>Basis of a trait slot (18 §18.2 <c>Personality.Basis</c>).</summary>
    public enum RpBasis : byte
    {
        /// <summary>A source describes the trait.</summary>
        Source = 0,

        /// <summary>Inferred from deeds.</summary>
        Inference = 1,

        /// <summary>By role and culture [ИГРА].</summary>
        Role = 2,

        /// <summary>«Сложился в игре».</summary>
        Grown = 3,
    }

    /// <summary>
    /// Personality of one character (18 §14.2 <c>Personality</c>): three trait slots (index into <see cref="TraitCatalog"/>, 0xFFFF
    /// empty), trait experience 0–40, the childhood trait, education (focus × 4 + level), basis, the 5-year «against» counters
    /// (§3.3) and the detail level.
    /// </summary>
    public sealed class PersonalityRow
    {
        /// <summary>Empty slot.</summary>
        public const ushort NoTrait = 0xFFFF;

        /// <summary>The character.</summary>
        public CharacterId Char;

        /// <summary>Trait slots.</summary>
        public readonly ushort[] Trait = { NoTrait, NoTrait, NoTrait };

        /// <summary>Trait experience per slot, 0–40 (depth 1: 0–9, 2: 10–24, 3: 25–40).</summary>
        public readonly byte[] Exp = new byte[3];

        /// <summary>Childhood trait: 0 none, 1 Любознательный, 2 Буйный, 3 Тихий, 4 Ласковый.</summary>
        public byte Child;

        /// <summary>Education: focus × 4 + (level − 1), 0xFF none. Focus 0 word, 1 sword, 2 stewardship, 3 shadow, 4 book.</summary>
        public byte Edu = 0xFF;

        /// <summary>Basis per slot (<see cref="RpBasis"/>).</summary>
        public readonly byte[] Basis = new byte[3];

        /// <summary>«Против» points in the current five years per slot.</summary>
        public readonly ushort[] AgainstCur = new ushort[3];

        /// <summary>«Против» points in the previous five years per slot.</summary>
        public readonly ushort[] AgainstPrev = new ushort[3];

        /// <summary>Detail level.</summary>
        public RpDetail Detail;

        /// <summary>Slot of trait <paramref name="trait"/>, −1 when absent.</summary>
        public int SlotOf(int trait)
        {
            for (int i = 0; i < 3; i++)
            {
                if (Trait[i] == trait)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Depth 1..3 of slot <paramref name="slot"/> (0 for an empty slot).</summary>
        public int Depth(int slot) => Trait[slot] == NoTrait ? 0 : RpMath.DepthOf(Exp[slot]);

        /// <summary>Number of filled slots.</summary>
        public int Count => (Trait[0] != NoTrait ? 1 : 0) + (Trait[1] != NoTrait ? 1 : 0) + (Trait[2] != NoTrait ? 1 : 0);

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Char.Packed);
            for (int i = 0; i < 3; i++)
            {
                h.Append(Trait[i]);
                h.Append(Exp[i]);
                h.Append(Basis[i]);
                h.Append(AgainstCur[i]);
                h.Append(AgainstPrev[i]);
            }

            h.Append(Child);
            h.Append(Edu);
            h.Append((byte)Detail);
        }
    }

    /// <summary>Inner life of a «Полный» character (18 §14.2 <c>Inner</c>): Разлад, Цельность, Надрыв marks, Отдушины, Недуг.</summary>
    public sealed class InnerRow
    {
        /// <summary>The character.</summary>
        public CharacterId Char;

        /// <summary>Разлад 0–300.</summary>
        public short Stress;

        /// <summary>Цельность 0–100.</summary>
        public byte Integrity = 50;

        /// <summary>Bits 1/2/3: the level was crossed and is not yet below it again.</summary>
        public byte BreakLevelSeen;

        /// <summary>Last Надрыв per level.</summary>
        public readonly GameDate[] LastBreak = new GameDate[3];

        /// <summary>Отдушины bit mask (18 §18.2).</summary>
        public ushort Coping;

        /// <summary>Недуг.</summary>
        public bool Ailment;

        /// <summary>Прозвище: 1 + trait index, 0 none.</summary>
        public ushort Byname;

        /// <summary>«В нраве» relief taken this calendar year (cap 20, §4.1).</summary>
        public short ReliefYear;

        /// <summary>Since when Разлад has stayed below 30 (for «Отпустило»); default: not calm.</summary>
        public GameDate CalmSince;

        /// <summary>Защита от замыслов until (Мнительный, «Укрепить покои»).</summary>
        public GameDate GuardUntil;

        /// <summary>No feast or reception until (Затворник, «Уйти в покои», «Всенощная»).</summary>
        public GameDate NoFeastUntil;

        /// <summary>Natural relief ×2 until (Меланхолик).</summary>
        public GameDate DoubleReliefUntil;

        /// <summary>Last month the Разлад «Приступ» of Недуг was rolled.</summary>
        public GameDate LastSeizure;

        /// <summary>First day at the «Притча во языцех» level (0: below).</summary>
        public GameDate LegendSince;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Char.Packed);
            h.Append(Stress);
            h.Append(Integrity);
            h.Append(BreakLevelSeen);
            for (int i = 0; i < 3; i++)
            {
                h.Append(LastBreak[i].Days);
            }

            h.Append(Coping);
            h.Append(Ailment);
            h.Append(Byname);
            h.Append(ReliefYear);
            h.Append(CalmSince.Days);
            h.Append(GuardUntil.Days);
            h.Append(NoFeastUntil.Days);
            h.Append(DoubleReliefUntil.Days);
            h.Append(LastSeizure.Days);
            h.Append(LegendSince.Days);
        }
    }

    /// <summary>State of a «Зарок».</summary>
    public enum VowState : byte
    {
        /// <summary>In progress.</summary>
        Active = 0,

        /// <summary>Fulfilled.</summary>
        Done = 1,

        /// <summary>Abandoned (command 50).</summary>
        Abandoned = 2,

        /// <summary>«Судьба решила иначе».</summary>
        Fate = 3,
    }

    /// <summary>The «Зарок» of a character (18 §14.2 <c>Vows</c>): one row per character, the latest vow.</summary>
    public sealed class VowRow
    {
        /// <summary>The character.</summary>
        public CharacterId Char;

        /// <summary>FNV-1a 64 of <c>vow.&lt;word&gt;</c>.</summary>
        public ulong Vow;

        /// <summary>Day taken.</summary>
        public GameDate Taken;

        /// <summary>Milestones done (bit i = step i + 1).</summary>
        public byte Milestones;

        /// <summary>State.</summary>
        public VowState State;

        /// <summary>No new vow before this day (after abandoning).</summary>
        public GameDate CooldownUntil;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Char.Packed);
            h.Append(Vow);
            h.Append(Taken.Days);
            h.Append(Milestones);
            h.Append((byte)State);
            h.Append(CooldownUntil.Days);
        }
    }

    /// <summary>Class of a «Зарубка» (18 §18.2).</summary>
    public enum MemoryClass : byte
    {
        /// <summary>Вечная.</summary>
        Eternal = 0,

        /// <summary>Долгая (30 лет).</summary>
        Long = 1,

        /// <summary>Короткая (5 лет).</summary>
        Short = 2,
    }

    /// <summary>A «Зарубка памяти» (18 §5.2): who remembers what about whom, when and where.</summary>
    public sealed class MemoryRow
    {
        /// <summary>Free memory (reason text from the source event).</summary>
        public const ushort FreeKind = 0xFFFF;

        /// <summary>Holder.</summary>
        public CharacterId Holder;

        /// <summary>Subject.</summary>
        public CharacterId Subject;

        /// <summary>Index in <c>EventVocabulary.MemoryKinds</c> or <see cref="FreeKind"/>.</summary>
        public ushort Kind;

        /// <summary>Valence −3..+3.</summary>
        public sbyte Valence;

        /// <summary>Date.</summary>
        public GameDate Date;

        /// <summary>Class.</summary>
        public MemoryClass Class;

        /// <summary>Inheritance 0 / 50 / 100 %.</summary>
        public byte Inherit;

        /// <summary>Where (may be none).</summary>
        public CountyId County;

        /// <summary>Inherited from a parent or about a predecessor.</summary>
        public bool Inherited;

        /// <summary>Source event (FNV-1a 64 of its id; 0 for actions and systems).</summary>
        public ulong SrcEvent;

        /// <summary>Source option index.</summary>
        public byte SrcOption;

        /// <summary>Source term index inside the option (the reason text of a free memory is read from it).</summary>
        public byte SrcTerm;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Holder.Packed);
            h.Append(Subject.Packed);
            h.Append(Kind);
            h.Append((byte)Valence);
            h.Append(Date.Days);
            h.Append((byte)Class);
            h.Append(Inherit);
            h.Append(County.Packed);
            h.Append(Inherited);
            h.Append(SrcEvent);
            h.Append(SrcOption);
            h.Append(SrcTerm);
        }
    }

    /// <summary>A «Нить» (18 §5.3) between A and B (A &lt; B by <see cref="CharacterId.CompareTo"/>).</summary>
    public sealed class BondRow
    {
        /// <summary>First character.</summary>
        public CharacterId A;

        /// <summary>Second character.</summary>
        public CharacterId B;

        /// <summary>Index in <c>EventVocabulary.BondKinds</c>.</summary>
        public byte Kind;

        /// <summary>Натяжение −100..100.</summary>
        public short Tension;

        /// <summary>Start value the tension drifts to.</summary>
        public short Start;

        /// <summary>Since.</summary>
        public GameDate Since;

        /// <summary>Arc (index in <c>ThreadArcs.All</c>) × 16 + step.</summary>
        public byte ArcStep;

        /// <summary>The next node of the arc not before.</summary>
        public GameDate NextNodeFrom;

        /// <summary>Window end of the next node.</summary>
        public GameDate NextNodeUntil;

        /// <summary>Arc index.</summary>
        public int Arc => ArcStep >> 4;

        /// <summary>Step in the arc.</summary>
        public int Step => ArcStep & 0xF;

        /// <summary>The other end of the bond.</summary>
        public CharacterId Other(CharacterId me) => me == A ? B : A;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(A.Packed);
            h.Append(B.Packed);
            h.Append(Kind);
            h.Append(Tension);
            h.Append(Start);
            h.Append(Since.Days);
            h.Append(ArcStep);
            h.Append(NextNodeFrom.Days);
            h.Append(NextNodeUntil.Days);
        }
    }

    /// <summary>A «Замысел» (18 §7).</summary>
    public sealed class SchemeRow
    {
        /// <summary>Id (unique in a game).</summary>
        public int Id;

        /// <summary>Who plots.</summary>
        public CharacterId Owner;

        /// <summary>Target.</summary>
        public CharacterId Target;

        /// <summary>Third party (undermine: whose trust; match: the candidate).</summary>
        public CharacterId Third;

        /// <summary>Index in the scheme list (<see cref="SchemeKinds"/>).</summary>
        public byte Kind;

        /// <summary>Start.</summary>
        public GameDate Started;

        /// <summary>Duration in months (0: open-ended).</summary>
        public byte Months;

        /// <summary>Months elapsed.</summary>
        public byte Elapsed;

        /// <summary>Сила.</summary>
        public short Power;

        /// <summary>Защита.</summary>
        public short Defence;

        /// <summary>Риск за замысел, percent.</summary>
        public short Risk;

        /// <summary>The midpoint decision is pending (player) or was taken.</summary>
        public byte Midpoint;

        /// <summary>Accomplices (up to 3, none = empty).</summary>
        public readonly CharacterId[] Members = new CharacterId[3];

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Id);
            h.Append(Owner.Packed);
            h.Append(Target.Packed);
            h.Append(Third.Packed);
            h.Append(Kind);
            h.Append(Started.Days);
            h.Append(Months);
            h.Append(Elapsed);
            h.Append(Power);
            h.Append(Defence);
            h.Append(Risk);
            h.Append(Midpoint);
            for (int i = 0; i < 3; i++)
            {
                h.Append(Members[i].Packed);
            }
        }
    }

    /// <summary>A «Тайна» (18 §7.3).</summary>
    public sealed class SecretRow
    {
        /// <summary>Id.</summary>
        public int Id;

        /// <summary>Whose secret.</summary>
        public CharacterId About;

        /// <summary>Index in the secret list (<see cref="SecretKinds"/>).</summary>
        public byte Kind;

        /// <summary>1 medium, 2 heavy.</summary>
        public byte Severity;

        /// <summary>Created.</summary>
        public GameDate Created;

        /// <summary>Who knows (up to 4, by Packed).</summary>
        public readonly CharacterId[] KnownBy = new CharacterId[4];

        /// <summary>Made public.</summary>
        public bool Revealed;

        /// <summary>The player decided about it (command 54): 0 not yet, 1 hold, 2 reveal, 3 keep.</summary>
        public byte Decision;

        /// <summary>True when <paramref name="who"/> knows it.</summary>
        public bool IsKnownBy(CharacterId who)
        {
            if (Revealed)
            {
                return true;
            }

            for (int i = 0; i < 4; i++)
            {
                if (KnownBy[i] == who && !who.IsNone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Adds a knower (no-op when known or full).</summary>
        public void AddKnower(CharacterId who)
        {
            if (who.IsNone || IsKnownBy(who))
            {
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                if (KnownBy[i].IsNone)
                {
                    KnownBy[i] = who;
                    Array.Sort(KnownBy, (x, y) => x.IsNone ? (y.IsNone ? 0 : 1) : y.IsNone ? -1 : x.Packed.CompareTo(y.Packed));
                    return;
                }
            }
        }

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Id);
            h.Append(About.Packed);
            h.Append(Kind);
            h.Append(Severity);
            h.Append(Created.Days);
            for (int i = 0; i < 4; i++)
            {
                h.Append(KnownBy[i].Packed);
            }

            h.Append(Revealed);
            h.Append(Decision);
        }
    }

    /// <summary>«Узда» (strong) or «Услуга» (weak) of <see cref="Holder"/> over <see cref="Over"/> (18 §7.4).</summary>
    public sealed class HookRow
    {
        /// <summary>Holder.</summary>
        public CharacterId Holder;

        /// <summary>Over whom.</summary>
        public CharacterId Over;

        /// <summary>Узда.</summary>
        public bool Strong;

        /// <summary>Since.</summary>
        public GameDate From;

        /// <summary>Not usable before.</summary>
        public GameDate CooldownUntil;

        /// <summary>Source secret id (0 none).</summary>
        public int SrcSecret;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Holder.Packed);
            h.Append(Over.Packed);
            h.Append(Strong);
            h.Append(From.Days);
            h.Append(CooldownUntil.Days);
            h.Append(SrcSecret);
        }
    }

    /// <summary>A cooldown (18 §18.2 <c>Cooldowns.What</c>).</summary>
    public sealed class CooldownRow
    {
        /// <summary>Actor.</summary>
        public CharacterId Actor;

        /// <summary>Target (may be none).</summary>
        public CharacterId Target;

        /// <summary>What (0–16 actions, 100+ trait action, 200+ tag, 1000+ request).</summary>
        public ushort What;

        /// <summary>Until.</summary>
        public GameDate Until;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Actor.Packed);
            h.Append(Target.Packed);
            h.Append(What);
            h.Append(Until.Days);
        }
    }

    /// <summary>A court «Весть» already shown (18 §8.5): template, reign number, last day.</summary>
    public sealed class CourtSeenRow
    {
        /// <summary>Template key.</summary>
        public ulong Template;

        /// <summary>Reign number when last shown.</summary>
        public ushort Reign;

        /// <summary>Last shown.</summary>
        public GameDate Last;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Template);
            h.Append(Reign);
            h.Append(Last.Days);
        }
    }

    /// <summary>A timed reason of opinion (reason № 5 «Положение» and others): «Память двора», «Новый правитель», «Склоняет».</summary>
    public sealed class RegardRow
    {
        /// <summary>Who holds the opinion.</summary>
        public CharacterId From;

        /// <summary>About whom.</summary>
        public CharacterId To;

        /// <summary>Reason kind (<see cref="RegardKind"/>).</summary>
        public byte Kind;

        /// <summary>Value.</summary>
        public short Value;

        /// <summary>Until (inclusive).</summary>
        public GameDate Until;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(From.Packed);
            h.Append(To.Packed);
            h.Append(Kind);
            h.Append(Value);
            h.Append(Until.Days);
        }
    }

    /// <summary>Kinds of <see cref="RegardRow"/>.</summary>
    public enum RegardKind : byte
    {
        /// <summary>«В память о …» (+10, 10 years).</summary>
        FatherMemory = 1,

        /// <summary>«Тень отца» (−10, 10 years).</summary>
        FatherShadow = 2,

        /// <summary>«Новый правитель» (−10, fades 1 per year).</summary>
        NewRuler = 3,

        /// <summary>«Вы склоняете его» (sway, +5 per month to +40).</summary>
        Sway = 4,

        /// <summary>«Открыл сундук» and similar gifts to all.</summary>
        Largesse = 5,

        /// <summary>«Клялся в верности» (+5, 10 years).</summary>
        Oath = 6,

        /// <summary>«Епитимья»: clergy +5.</summary>
        Penance = 7,
    }

    /// <summary>A pending AI request to the player (18 §10.1): the director prefers an «ask» Весть with this person as main actor.</summary>
    public sealed class PetitionRow
    {
        /// <summary>Who asks.</summary>
        public CharacterId Who;

        /// <summary>Move kind (<see cref="AiMove"/>).</summary>
        public byte Move;

        /// <summary>Until (lapses silently after).</summary>
        public GameDate Until;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Who.Packed);
            h.Append(Move);
            h.Append(Until.Days);
        }
    }

    /// <summary>Education state of a child of the player's house (18 §9.2).</summary>
    public sealed class ChildWeightsRow
    {
        /// <summary>The child.</summary>
        public CharacterId Char;

        /// <summary>Weights of the 18 personality traits.</summary>
        public readonly short[] Weight = new short[TraitCatalog.PersonalityCount];

        /// <summary>Education points from events and teaching (0–15).</summary>
        public byte EduPoints;

        /// <summary>Guardian (none: nobody).</summary>
        public CharacterId Guardian;

        /// <summary>Focus 0..4.</summary>
        public byte Focus;

        /// <summary>Last guardian change.</summary>
        public GameDate GuardianSince;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Char.Packed);
            for (int i = 0; i < Weight.Length; i++)
            {
                h.Append(Weight[i]);
            }

            h.Append(EduPoints);
            h.Append(Guardian.Packed);
            h.Append(Focus);
            h.Append(GuardianSince.Days);
        }
    }

    /// <summary>The «режиссёр Вестей» state (18 §14.2 <c>Director</c>).</summary>
    public sealed class DirectorState
    {
        /// <summary>Last court «Весть».</summary>
        public GameDate LastCourtEvent;

        /// <summary>Category index of the last court «Весть» (0xFF none).</summary>
        public byte LastCategory = 0xFF;

        /// <summary>Last three shapes (index, 0xFF none), newest first.</summary>
        public readonly byte[] LastShapes = { 0xFF, 0xFF, 0xFF };

        /// <summary>Main actors of recent court «Вести» with the day (up to 8, newest last).</summary>
        public List<KeyValuePair<CharacterId, GameDate>> LastMainActors { get; } = new List<KeyValuePair<CharacterId, GameDate>>();

        /// <summary>Silent months (E empty while the gap allowed a «Весть»).</summary>
        public int Silent;

        /// <summary>Months when the gap allowed a «Весть» (for the silence share).</summary>
        public int Open;

        /// <summary>Court «Вести» in a row with a new face as main actor.</summary>
        public byte NewFaces;

        /// <summary>«Вернётся» marks: holder and the last day the mark acts (up to 16).</summary>
        public List<KeyValuePair<CharacterId, GameDate>> Echoes { get; } = new List<KeyValuePair<CharacterId, GameDate>>();

        /// <summary>Last day a category was used (index = category).</summary>
        public readonly GameDate[] CategoryLast = new GameDate[6];

        internal void AppendTo(XxHash64 h)
        {
            h.Append(LastCourtEvent.Days);
            h.Append(LastCategory);
            for (int i = 0; i < LastShapes.Length; i++)
            {
                h.Append(LastShapes[i]);
            }

            h.Append(LastMainActors.Count);
            foreach (KeyValuePair<CharacterId, GameDate> kv in LastMainActors)
            {
                h.Append(kv.Key.Packed);
                h.Append(kv.Value.Days);
            }

            h.Append(Silent);
            h.Append(Open);
            h.Append(NewFaces);
            h.Append(Echoes.Count);
            foreach (KeyValuePair<CharacterId, GameDate> kv in Echoes)
            {
                h.Append(kv.Key.Packed);
                h.Append(kv.Value.Days);
            }

            for (int i = 0; i < CategoryLast.Length; i++)
            {
                h.Append(CategoryLast[i].Days);
            }
        }
    }

    /// <summary>The current reign of the player's line (18 §14.2 <c>Reign</c>).</summary>
    public sealed class RpReign
    {
        /// <summary>Reign number (1 = first ruler of the game).</summary>
        public ushort Number;

        /// <summary>Ruler.</summary>
        public CharacterId Ruler;

        /// <summary>Start.</summary>
        public GameDate Start;

        /// <summary>The «Память двора» was given for this reign.</summary>
        public bool MemoryOfPredecessor;

        /// <summary>The previous ruler (none in the first reign).</summary>
        public CharacterId Predecessor;

        /// <summary>The vow offer of this reign was answered (command 49) or not yet.</summary>
        public bool VowChosen;

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Number);
            h.Append(Ruler.Packed);
            h.Append(Start.Days);
            h.Append(MemoryOfPredecessor);
            h.Append(Predecessor.Packed);
            h.Append(VowChosen);
        }
    }

    /// <summary>
    /// Actor binding of a live «Весть» instance (18 §14.5: actors a…e); kept here, in tag 16, rather than in the tag-15
    /// <c>EventInstance</c>, so that a world without role-play hashes its «Вести» exactly as before.
    /// </summary>
    public sealed class BindingRow
    {
        /// <summary>Event instance id.</summary>
        public int Instance;

        /// <summary>Event key.</summary>
        public ulong Def;

        /// <summary>Actors a…e (None when empty).</summary>
        public readonly CharacterId[] Actors = new CharacterId[5];

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Instance);
            h.Append(Def);
            for (int i = 0; i < Actors.Length; i++)
            {
                h.Append(Actors[i].Packed);
            }
        }
    }

    /// <summary>Progress of a court chain (18 §8.4): the last step fired, when, and its actors (reused by the next node).</summary>
    public sealed class ChainRow
    {
        /// <summary>Chain key (FNV-1a 64 of <c>chn.*</c>).</summary>
        public ulong Chain;

        /// <summary>Last step fired.</summary>
        public byte Step;

        /// <summary>When.</summary>
        public GameDate Last;

        /// <summary>Reign number of the chain.</summary>
        public ushort Reign;

        /// <summary>Actors a…e.</summary>
        public readonly CharacterId[] Actors = new CharacterId[5];

        internal void AppendTo(XxHash64 h)
        {
            h.Append(Chain);
            h.Append(Step);
            h.Append(Last.Days);
            h.Append(Reign);
            for (int i = 0; i < Actors.Length; i++)
            {
                h.Append(Actors[i].Packed);
            }
        }
    }

    /// <summary>Kinds of a personal AI move (18 §10.2–§10.3).</summary>
    public enum AiMove : byte
    {
        /// <summary>Nothing.</summary>
        None = 0,

        /// <summary>Befriend someone at court (personal scheme).</summary>
        Befriend = 1,

        /// <summary>Gift to a friend or lord.</summary>
        Gift = 2,

        /// <summary>Ask the ruler for something (a petition «Весть»).</summary>
        Ask = 3,

        /// <summary>Undermine a rival (hostile scheme).</summary>
        Undermine = 4,

        /// <summary>Plot against the liege (conspiracy).</summary>
        Conspiracy = 5,

        /// <summary>Find a secret.</summary>
        FindSecret = 6,

        /// <summary>Eliminate (rare).</summary>
        Eliminate = 7,

        /// <summary>Reconcile with someone.</summary>
        Reconcile = 8,

        /// <summary>A pious deed (gift to the church, prayer).</summary>
        Piety = 9,
    }

    /// <summary>
    /// Root of the role-play state (18 §14.2; hashed, tag 16 when <see cref="World.RoleplayEnabled"/>): all tables kept sorted by
    /// their key (no unordered enumeration), appended to the hash in that order.
    /// </summary>
    public sealed class RoleplayState
    {
        /// <summary>Personalities, by character.</summary>
        public List<PersonalityRow> Personality { get; } = new List<PersonalityRow>();

        /// <summary>Inner life, by character.</summary>
        public List<InnerRow> Inner { get; } = new List<InnerRow>();

        /// <summary>Vows, by character.</summary>
        public List<VowRow> Vows { get; } = new List<VowRow>();

        /// <summary>Memories, by (holder, subject, date, kind, source).</summary>
        public List<MemoryRow> Memories { get; } = new List<MemoryRow>();

        /// <summary>Bonds, by (A, B, kind).</summary>
        public List<BondRow> Bonds { get; } = new List<BondRow>();

        /// <summary>Schemes, by id.</summary>
        public List<SchemeRow> Schemes { get; } = new List<SchemeRow>();

        /// <summary>Secrets, by id.</summary>
        public List<SecretRow> Secrets { get; } = new List<SecretRow>();

        /// <summary>Hooks, by (holder, over).</summary>
        public List<HookRow> Hooks { get; } = new List<HookRow>();

        /// <summary>Cooldowns, by (actor, target, what).</summary>
        public List<CooldownRow> Cooldowns { get; } = new List<CooldownRow>();

        /// <summary>Court «Вести» shown, by template.</summary>
        public List<CourtSeenRow> CourtSeen { get; } = new List<CourtSeenRow>();

        /// <summary>Timed opinion reasons, by (from, to, kind).</summary>
        public List<RegardRow> Regards { get; } = new List<RegardRow>();

        /// <summary>Pending AI requests, by who.</summary>
        public List<PetitionRow> Petitions { get; } = new List<PetitionRow>();

        /// <summary>Education of the house's children, by child.</summary>
        public List<ChildWeightsRow> ChildWeights { get; } = new List<ChildWeightsRow>();

        /// <summary>Actor bindings of live «Вести», by instance id.</summary>
        public List<BindingRow> Bindings { get; } = new List<BindingRow>();

        /// <summary>Chains in progress, by chain key.</summary>
        public List<ChainRow> Chains { get; } = new List<ChainRow>();

        /// <summary>Actors of instance <paramref name="instance"/> (null when unbound).</summary>
        public BindingRow? BindingOf(int instance)
        {
            for (int i = 0; i < Bindings.Count; i++)
            {
                if (Bindings[i].Instance == instance)
                {
                    return Bindings[i];
                }
            }

            return null;
        }

        /// <summary>Chain row of <paramref name="chain"/> (null when none).</summary>
        public ChainRow? ChainOf(ulong chain)
        {
            for (int i = 0; i < Chains.Count; i++)
            {
                if (Chains[i].Chain == chain)
                {
                    return Chains[i];
                }
            }

            return null;
        }

        /// <summary>Gets or adds the chain row (sorted by key).</summary>
        public ChainRow EnsureChain(ulong chain)
        {
            int i = 0;
            while (i < Chains.Count && Chains[i].Chain < chain)
            {
                i++;
            }

            if (i < Chains.Count && Chains[i].Chain == chain)
            {
                return Chains[i];
            }

            var row = new ChainRow { Chain = chain };
            Chains.Insert(i, row);
            return row;
        }

        /// <summary>The director.</summary>
        public DirectorState Director { get; } = new DirectorState();

        /// <summary>The reign.</summary>
        public RpReign Reign { get; } = new RpReign();

        /// <summary>Next scheme id.</summary>
        public int NextSchemeId { get; set; } = 1;

        /// <summary>Next secret id.</summary>
        public int NextSecretId { get; set; } = 1;

        /// <summary>Last «Устранить» started anywhere (18 §7.6: at most one per 25 years).</summary>
        public GameDate LastEliminate { get; set; }

        // ------------------------------------------------------------------ lookups (binary search on sorted lists)

        /// <summary>Personality of <paramref name="c"/> (null when none).</summary>
        public PersonalityRow? PersonalityOf(CharacterId c)
        {
            int i = FindChar(Personality, c, r => r.Char);
            return i >= 0 ? Personality[i] : null;
        }

        /// <summary>Inner row of <paramref name="c"/> (null when none).</summary>
        public InnerRow? InnerOf(CharacterId c)
        {
            int i = FindChar(Inner, c, r => r.Char);
            return i >= 0 ? Inner[i] : null;
        }

        /// <summary>Vow row of <paramref name="c"/> (null when none).</summary>
        public VowRow? VowOf(CharacterId c)
        {
            int i = FindChar(Vows, c, r => r.Char);
            return i >= 0 ? Vows[i] : null;
        }

        /// <summary>Education row of <paramref name="c"/> (null when none).</summary>
        public ChildWeightsRow? ChildOf(CharacterId c)
        {
            int i = FindChar(ChildWeights, c, r => r.Char);
            return i >= 0 ? ChildWeights[i] : null;
        }

        /// <summary>Gets or adds the personality row.</summary>
        public PersonalityRow EnsurePersonality(CharacterId c) => Ensure(Personality, c, r => r.Char, () => new PersonalityRow { Char = c });

        /// <summary>Gets or adds the inner row.</summary>
        public InnerRow EnsureInner(CharacterId c) => Ensure(Inner, c, r => r.Char, () => new InnerRow { Char = c });

        /// <summary>Gets or adds the vow row.</summary>
        public VowRow EnsureVow(CharacterId c) => Ensure(Vows, c, r => r.Char, () => new VowRow { Char = c, State = VowState.Fate });

        /// <summary>Gets or adds the education row.</summary>
        public ChildWeightsRow EnsureChild(CharacterId c) => Ensure(ChildWeights, c, r => r.Char, () => new ChildWeightsRow { Char = c });

        /// <summary>Index of the first memory of <paramref name="holder"/> (insertion point when none).</summary>
        public int FirstMemoryOf(CharacterId holder)
        {
            int lo = 0;
            int hi = Memories.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (Memories[mid].Holder.CompareTo(holder) < 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo;
        }

        /// <summary>Index of the first memory of (holder, subject).</summary>
        public int FirstMemoryOf(CharacterId holder, CharacterId subject)
        {
            int lo = 0;
            int hi = Memories.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                MemoryRow m = Memories[mid];
                int c = m.Holder.CompareTo(holder);
                if (c == 0)
                {
                    c = m.Subject.CompareTo(subject);
                }

                if (c < 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo;
        }

        /// <summary>Inserts a memory at its sorted place.</summary>
        public void InsertMemory(MemoryRow m)
        {
            int i = Memories.BinarySearch(m, MemoryOrder.Instance);
            Memories.Insert(i < 0 ? ~i : i, m);
        }

        /// <summary>The bond of kind <paramref name="kind"/> between the two (null when none).</summary>
        public BondRow? BondOf(CharacterId x, CharacterId y, int kind)
        {
            Order(x, y, out CharacterId a, out CharacterId b);
            int i = FirstBond(a, b);
            for (; i < Bonds.Count && Bonds[i].A == a && Bonds[i].B == b; i++)
            {
                if (Bonds[i].Kind == kind)
                {
                    return Bonds[i];
                }
            }

            return null;
        }

        /// <summary>Index of the first bond of the ordered pair (a, b).</summary>
        public int FirstBond(CharacterId a, CharacterId b)
        {
            int lo = 0;
            int hi = Bonds.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                BondRow r = Bonds[mid];
                int c = r.A.CompareTo(a);
                if (c == 0)
                {
                    c = r.B.CompareTo(b);
                }

                if (c < 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo;
        }

        /// <summary>Inserts a bond at its sorted place.</summary>
        public void InsertBond(BondRow r)
        {
            int i = Bonds.BinarySearch(r, BondOrder.Instance);
            Bonds.Insert(i < 0 ? ~i : i, r);
        }

        /// <summary>Orders a pair by <see cref="CharacterId.CompareTo"/>.</summary>
        public static void Order(CharacterId x, CharacterId y, out CharacterId a, out CharacterId b)
        {
            if (x.CompareTo(y) <= 0)
            {
                a = x;
                b = y;
            }
            else
            {
                a = y;
                b = x;
            }
        }

        /// <summary>Cooldown until of (actor, target, what) (default when none).</summary>
        public GameDate CooldownUntil(CharacterId actor, CharacterId target, ushort what)
        {
            int i = FindCooldown(actor, target, what);
            return i >= 0 ? Cooldowns[i].Until : default;
        }

        /// <summary>Sets a cooldown (replaces an existing one).</summary>
        public void SetCooldown(CharacterId actor, CharacterId target, ushort what, GameDate until)
        {
            int i = FindCooldown(actor, target, what);
            if (i >= 0)
            {
                Cooldowns[i].Until = until;
                return;
            }

            var row = new CooldownRow { Actor = actor, Target = target, What = what, Until = until };
            int at = Cooldowns.BinarySearch(row, CooldownOrder.Instance);
            Cooldowns.Insert(at < 0 ? ~at : at, row);
        }

        /// <summary>The hook of <paramref name="holder"/> over <paramref name="over"/> (null when none).</summary>
        public HookRow? HookOf(CharacterId holder, CharacterId over)
        {
            for (int i = 0; i < Hooks.Count; i++)
            {
                if (Hooks[i].Holder == holder && Hooks[i].Over == over)
                {
                    return Hooks[i];
                }
            }

            return null;
        }

        /// <summary>Adds or strengthens a hook.</summary>
        public void AddHook(CharacterId holder, CharacterId over, bool strong, GameDate date, int secret)
        {
            HookRow? h = HookOf(holder, over);
            if (h != null)
            {
                h.Strong |= strong;
                return;
            }

            var row = new HookRow { Holder = holder, Over = over, Strong = strong, From = date, SrcSecret = secret };
            int at = Hooks.BinarySearch(row, HookOrder.Instance);
            Hooks.Insert(at < 0 ? ~at : at, row);
        }

        /// <summary>Adds or replaces a regard row.</summary>
        public void SetRegard(CharacterId from, CharacterId to, RegardKind kind, int value, GameDate until)
        {
            for (int i = 0; i < Regards.Count; i++)
            {
                RegardRow r = Regards[i];
                if (r.From == from && r.To == to && r.Kind == (byte)kind)
                {
                    r.Value = (short)value;
                    r.Until = until;
                    return;
                }
            }

            var row = new RegardRow { From = from, To = to, Kind = (byte)kind, Value = (short)value, Until = until };
            int at = Regards.BinarySearch(row, RegardOrder.Instance);
            Regards.Insert(at < 0 ? ~at : at, row);
        }

        /// <summary>Appends the state in a fixed order (tag 16 of <see cref="World.ComputeHash"/>).</summary>
        public void AppendTo(XxHash64 h)
        {
            if (h is null)
            {
                throw new ArgumentNullException(nameof(h));
            }

            h.Append(Personality.Count);
            foreach (PersonalityRow r in Personality)
            {
                r.AppendTo(h);
            }

            h.Append(Inner.Count);
            foreach (InnerRow r in Inner)
            {
                r.AppendTo(h);
            }

            h.Append(Vows.Count);
            foreach (VowRow r in Vows)
            {
                r.AppendTo(h);
            }

            h.Append(Memories.Count);
            foreach (MemoryRow r in Memories)
            {
                r.AppendTo(h);
            }

            h.Append(Bonds.Count);
            foreach (BondRow r in Bonds)
            {
                r.AppendTo(h);
            }

            h.Append(Schemes.Count);
            foreach (SchemeRow r in Schemes)
            {
                r.AppendTo(h);
            }

            h.Append(Secrets.Count);
            foreach (SecretRow r in Secrets)
            {
                r.AppendTo(h);
            }

            h.Append(Hooks.Count);
            foreach (HookRow r in Hooks)
            {
                r.AppendTo(h);
            }

            h.Append(Cooldowns.Count);
            foreach (CooldownRow r in Cooldowns)
            {
                r.AppendTo(h);
            }

            h.Append(CourtSeen.Count);
            foreach (CourtSeenRow r in CourtSeen)
            {
                r.AppendTo(h);
            }

            h.Append(Regards.Count);
            foreach (RegardRow r in Regards)
            {
                r.AppendTo(h);
            }

            h.Append(Petitions.Count);
            foreach (PetitionRow r in Petitions)
            {
                r.AppendTo(h);
            }

            h.Append(ChildWeights.Count);
            foreach (ChildWeightsRow r in ChildWeights)
            {
                r.AppendTo(h);
            }

            h.Append(Bindings.Count);
            foreach (BindingRow r in Bindings)
            {
                r.AppendTo(h);
            }

            h.Append(Chains.Count);
            foreach (ChainRow r in Chains)
            {
                r.AppendTo(h);
            }

            Director.AppendTo(h);
            Reign.AppendTo(h);
            h.Append(NextSchemeId);
            h.Append(NextSecretId);
            h.Append(LastEliminate.Days);
        }

        private static int FindChar<T>(List<T> list, CharacterId c, Func<T, CharacterId> key)
        {
            int lo = 0;
            int hi = list.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int cmp = key(list[mid]).CompareTo(c);
                if (cmp == 0)
                {
                    return mid;
                }

                if (cmp < 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return ~lo;
        }

        private static T Ensure<T>(List<T> list, CharacterId c, Func<T, CharacterId> key, Func<T> make)
        {
            int i = FindChar(list, c, key);
            if (i >= 0)
            {
                return list[i];
            }

            T row = make();
            list.Insert(~i, row);
            return row;
        }

        private int FindCooldown(CharacterId actor, CharacterId target, ushort what)
        {
            var probe = new CooldownRow { Actor = actor, Target = target, What = what };
            int i = Cooldowns.BinarySearch(probe, CooldownOrder.Instance);
            return i;
        }

        /// <summary>Total order of memories.</summary>
        public sealed class MemoryOrder : IComparer<MemoryRow>
        {
            /// <summary>Instance.</summary>
            public static readonly MemoryOrder Instance = new MemoryOrder();

            /// <inheritdoc/>
            public int Compare(MemoryRow? x, MemoryRow? y)
            {
                int c = x!.Holder.CompareTo(y!.Holder);
                if (c == 0)
                {
                    c = x.Subject.CompareTo(y.Subject);
                }

                if (c == 0)
                {
                    c = x.Date.CompareTo(y.Date);
                }

                if (c == 0)
                {
                    c = x.Kind.CompareTo(y.Kind);
                }

                if (c == 0)
                {
                    c = x.SrcEvent.CompareTo(y.SrcEvent);
                }

                if (c == 0)
                {
                    c = x.SrcOption.CompareTo(y.SrcOption);
                }

                return c != 0 ? c : x.SrcTerm.CompareTo(y.SrcTerm);
            }
        }

        private sealed class BondOrder : IComparer<BondRow>
        {
            public static readonly BondOrder Instance = new BondOrder();

            public int Compare(BondRow? x, BondRow? y)
            {
                int c = x!.A.CompareTo(y!.A);
                if (c == 0)
                {
                    c = x.B.CompareTo(y.B);
                }

                return c != 0 ? c : x.Kind.CompareTo(y.Kind);
            }
        }

        private sealed class CooldownOrder : IComparer<CooldownRow>
        {
            public static readonly CooldownOrder Instance = new CooldownOrder();

            public int Compare(CooldownRow? x, CooldownRow? y)
            {
                int c = x!.Actor.CompareTo(y!.Actor);
                if (c == 0)
                {
                    c = x.Target.CompareTo(y.Target);
                }

                return c != 0 ? c : x.What.CompareTo(y.What);
            }
        }

        private sealed class HookOrder : IComparer<HookRow>
        {
            public static readonly HookOrder Instance = new HookOrder();

            public int Compare(HookRow? x, HookRow? y)
            {
                int c = x!.Holder.CompareTo(y!.Holder);
                return c != 0 ? c : x.Over.CompareTo(y.Over);
            }
        }

        private sealed class RegardOrder : IComparer<RegardRow>
        {
            public static readonly RegardOrder Instance = new RegardOrder();

            public int Compare(RegardRow? x, RegardRow? y)
            {
                int c = x!.From.CompareTo(y!.From);
                if (c == 0)
                {
                    c = x.To.CompareTo(y.To);
                }

                return c != 0 ? c : x.Kind.CompareTo(y.Kind);
            }
        }
    }
}
