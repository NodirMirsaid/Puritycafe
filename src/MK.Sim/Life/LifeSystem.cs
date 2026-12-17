using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Life
{
    /// <summary>Everything the life cycle needs besides the world: tables, game options and prepared content.</summary>
    public sealed class LifeSettings
    {
        /// <summary>Creates the settings.</summary>
        public LifeSettings(DemographyTables tables, LifeOptions? options = null, LifeContent? content = null)
        {
            Tables = tables ?? throw new ArgumentNullException(nameof(tables));
            Options = options ?? new LifeOptions();
            Content = content ?? new LifeContent();
        }

        /// <summary>Demographic tables (<c>balance/demography.yaml</c>).</summary>
        public DemographyTables Tables { get; }

        /// <summary>Game options (history mode and switches, 12 §1.6.2).</summary>
        public LifeOptions Options { get; }

        /// <summary>Historical births, arrivals, marriages and name pools of the pack.</summary>
        public LifeContent Content { get; }
    }

    /// <summary>
    /// The life cycle of characters (DYN-01, HIS-12 draft, 08 Sp3). Three hooks of the tick (07 §4.3):
    /// <list type="bullet">
    /// <item>monthly per character (bucket): natural death by age and health (05 §5.6), then conception for a
    /// married woman (05 §5.6);</item>
    /// <item>daily: births due today; historical marriages, births (12 §1.5.3), arrivals (12 §1.5.4) and
    /// natural historical deaths (12 §1.6.3, «Летопись» option) whose day it is;</item>
    /// <item>yearly (1 January): the interim marriage rule for characters born in play.</item>
    /// </list>
    /// Every random draw uses its own stream keyed by (seed, character handle, day), so a result never
    /// depends on how many draws happened before. Age is not ticked: it is derived from the birth date.
    /// </summary>
    public sealed class LifeSystem : ICharacterMonthlySystem, IDailySystem, IYearlySystem
    {
        /// <summary>RNG stream of natural death ("LIFEDEAT").</summary>
        public const ulong StreamDeath = 0x4C494645_44454154UL;

        /// <summary>RNG stream of conception ("LIFECONC").</summary>
        public const ulong StreamConception = 0x4C494645_434F4E43UL;

        /// <summary>RNG stream of the sex and name of a newborn ("LIFEBIRT").</summary>
        public const ulong StreamBirth = 0x4C494645_42495254UL;

        /// <summary>RNG stream of the interim marriage rule ("LIFEMARR").</summary>
        public const ulong StreamMarriage = 0x4C494645_4D415252UL;

        private readonly DemographyTables _t;
        private readonly LifeOptions _o;
        private readonly LifeContent _c;
        private readonly BalanceTables? _economy;

        // Lookup only (never enumerated): content key → handle of characters that came from the content.
        private readonly Dictionary<ulong, CharacterId> _byKey = new Dictionary<ulong, CharacterId>();
        private readonly List<CharacterId> _due = new List<CharacterId>();
        private readonly List<CharacterId> _women = new List<CharacterId>();
        private readonly List<CharacterId> _men = new List<CharacterId>();
        private readonly List<bool> _taken = new List<bool>();
        private GameDate _today;

        /// <summary>Creates the system for <paramref name="world"/> (indexes the historical characters by content key).</summary>
        public LifeSystem(World world, LifeSettings settings)
            : this(world, settings, null)
        {
        }

        /// <summary>
        /// Creates the system for <paramref name="world"/>; with <paramref name="economy"/> the succession also runs the
        /// economy hooks of 11 §6.6.6 and §8.3 (the main heir pays the funeral; the treasury or debt is split among the
        /// heirs, <see cref="Economy.Ceremonies"/>).
        /// </summary>
        public LifeSystem(World world, LifeSettings settings, BalanceTables? economy)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _t = settings.Tables;
            _o = settings.Options;
            _c = settings.Content;
            _economy = economy;
            _today = world.Date;
            Naming = new Naming(_t, _c) { IsReserved = IsReservedName };
            foreach (CharacterId id in world.Characters)
            {
                ulong key = world.Characters.Get(id).ContentKey;
                if (key != 0)
                {
                    _byKey[key] = id;
                }
            }
        }

        /// <inheritdoc/>
        public string Name => "life";

        /// <summary>Journal of life events.</summary>
        public LifeLog Log { get; } = new LifeLog();

        /// <summary>Naming rule of 12 §1.5.2.</summary>
        public Naming Naming { get; }

        /// <summary>Handle of the character with content key <paramref name="key"/> (none when it is not in the world).</summary>
        public CharacterId ByContentKey(ulong key) => _byKey.TryGetValue(key, out CharacterId id) ? id : CharacterId.None;

        /// <summary>Monthly processing of one living character: natural death, then conception.</summary>
        public void Run(World world, CharacterId character, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            _today = ctx.Date;
            ref CharacterRow c = ref world.Characters.Get(character);
            if (!c.IsAlive)
            {
                return;
            }

            int age = LifeRules.Age(c, ctx.Date);
            var rng = Rng.For(ctx.Seed, StreamDeath, character.Packed, (ulong)ctx.Date.Days);
            if (rng.Chance(_t.MonthlyDeathChance(age, c.Health)))
            {
                LifeRules.Kill(world, character, ctx.Date, LifeEventKind.Death, Log, _economy);
                return;
            }

            if (c.IsFemale)
            {
                TryConceive(world, character, ctx);
            }
        }

        /// <summary>Daily processing: due births, then the historical calendar of the day.</summary>
        public void RunDaily(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            _today = ctx.Date;
            _due.Clear();
            for (int i = 0; i < world.Pregnancies.Count; i++)
            {
                if (world.Pregnancies[i].Due <= ctx.Date)
                {
                    _due.Add(world.Pregnancies[i].Mother);
                }
            }

            foreach (CharacterId mother in _due)
            {
                Deliver(world, mother, ctx);
            }

            if (_o.HistoricalMarriagesEnabled)
            {
                HistoricalMarriages(world, ctx.Date);
            }

            if (_o.HistoricalBirthsEnabled)
            {
                HistoricalBirths(world, ctx.Date);
            }

            if (_o.ArrivalsEnabled)
            {
                Arrivals(world, ctx.Date);
            }

            if (_o.HistoricalDeathsEnabled)
            {
                HistoricalDeaths(world, ctx.Date);
            }
        }

        /// <summary>Yearly processing (1 January): the interim marriage rule.</summary>
        public void RunYearly(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            _today = ctx.Date;
            if (_t.InterimMarriage)
            {
                InterimMarriages(world, ctx);
            }
        }

        private void TryConceive(World world, CharacterId woman, in TickContext ctx)
        {
            ref CharacterRow c = ref world.Characters.Get(woman);
            CharacterId husband = c.PrimarySpouse;
            if (!LifeRules.IsLiving(world, husband) || world.Pregnancies.Contains(woman))
            {
                return;
            }

            ref CharacterRow h = ref world.Characters.Get(husband);
            int age = LifeRules.Age(c, ctx.Date);
            if (h.IsFemale || age < _t.MarriageMinAge || LifeRules.Age(h, ctx.Date) < _t.MarriageMinAge)
            {
                return;
            }

            Fx p = _t.MonthlyConceptionChance(age, c.Fertility, h.Fertility);
            if (p <= Fx.Zero || !LifeRules.SameCourt(world, woman, husband))
            {
                return;
            }

            GameDate? last = LifeRules.LastChildBirth(world, woman);
            if (last != null && LifeRules.AddMonths(last.Value, _t.CooldownMonths) > ctx.Date)
            {
                return;
            }

            if (_o.HistoricalBirthsEnabled && HasUpcomingHistoricalBirth(c.ContentKey, ctx.Date))
            {
                return;
            }

            var rng = Rng.For(ctx.Seed, StreamConception, woman.Packed, (ulong)ctx.Date.Days);
            if (rng.Chance(p))
            {
                world.Pregnancies.Add(new PregnancyRow { Mother = woman, Father = husband, Conceived = ctx.Date, Due = ctx.Date.AddDays(_t.PregnancyDays) });
            }
        }

        // A historical child of this mother is due soon: keep the mother free for it (SIM-H01, 12 §1.5.3 «у матери нет беременности»).
        private bool HasUpcomingHistoricalBirth(ulong motherKey, GameDate date)
        {
            if (motherKey == 0)
            {
                return false;
            }

            GameDate horizon = LifeRules.AddMonths(date.AddDays(_t.PregnancyDays), _t.CooldownMonths);
            foreach (HistoricalBirthEntry e in _c.Births)
            {
                if (e.MotherKey == motherKey && LastDay(e) >= date && FirstDay(e) <= horizon && !_byKey.ContainsKey(e.Key))
                {
                    return true;
                }
            }

            return false;
        }

        private void Deliver(World world, CharacterId mother, in TickContext ctx)
        {
            int at = world.Pregnancies.Find(mother);
            if (at < 0)
            {
                return;
            }

            PregnancyRow p = world.Pregnancies[at];
            world.Pregnancies.Remove(mother);
            if (!LifeRules.IsLiving(world, mother))
            {
                return;
            }

            CharacterId father = world.Characters.Contains(p.Father) ? p.Father : CharacterId.None;
            ref CharacterRow m = ref world.Characters.Get(mother);
            var rng = Rng.For(ctx.Seed, StreamBirth, mother.Packed, (ulong)ctx.Date.Days);
            bool female = !rng.Chance(Fx.FromRatio(_t.MalePer100Female, _t.MalePer100Female + 100));

            // Children belong to the father's house (05 §15.1 "обычный" marriage); a ruling mother married to a
            // landless father keeps the children in her house (approximation of the matrilineal marriage).
            HouseId house = HouseId.None;
            ushort culture = m.Culture;
            ushort faith = m.Faith;
            if (!father.IsNone)
            {
                ref CharacterRow f = ref world.Characters.Get(father);
                bool matrilineal = world.Indexes.TitlesOf(world, mother).Length > 0 && world.Indexes.TitlesOf(world, father).Length == 0 && !m.House.IsNone;
                house = matrilineal ? m.House : f.House;
                culture = f.Culture != 0 ? f.Culture : culture;
                faith = f.Faith != 0 ? f.Faith : faith;
            }

            if (house.IsNone)
            {
                house = m.House;
            }

            DynastyId dynasty = world.Houses.Contains(house) ? world.Houses.Get(house).Dynasty : DynastyId.None;
            ushort name = Naming.Choose(world, father, mother, female, ctx.Date, culture, dynasty, ref rng);
            m = ref world.Characters.Get(mother);
            var row = new CharacterRow
            {
                Birth = ctx.Date,
                Flags = female ? CharacterFlags.Female : CharacterFlags.None,
                House = house,
                Father = father,
                Mother = mother,
                RealFather = father,
                Court = LifeRules.CourtOf(world, mother),
                Location = m.Location,
                Faith = faith,
                Culture = culture,
                Name = name,
            };
            SetNewborn(ref row);
            CharacterId child = LifeRules.CreateCharacter(world, row);
            Log.Add(new LifeEvent(ctx.Date, LifeEventKind.Birth, child, mother, TitleId.None));
        }

        private void SetNewborn(ref CharacterRow row)
        {
            byte skill = (byte)_t.NewbornSkill;
            row.Diplomacy = skill;
            row.Martial = skill;
            row.Stewardship = skill;
            row.Intrigue = skill;
            row.Learning = skill;
            row.Prowess = skill;
            row.Health = Fx16.FromInt(_t.NewbornHealth);
            row.Fertility = (byte)_t.NewbornFertility;
        }

        /// <summary>First day of a historical birth: its game date, not earlier than start + 1 month (12 §1.4.2 п. 2).</summary>
        public GameDate FirstDay(HistoricalBirthEntry e)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            GameDate earliest = LifeRules.AddMonths(_c.StartDate, _t.HistEarliestAfterStartMonths);
            return e.Target > earliest ? e.Target : earliest;
        }

        /// <summary>Last day of a historical birth: end of the EDTF window + slack (12 §1.5.3 «± 1 год»).</summary>
        public GameDate LastDay(HistoricalBirthEntry e)
            => (e ?? throw new ArgumentNullException(nameof(e))).WindowEnd.AddYears(_t.HistWindowSlackYears);

        /// <summary>Birth of an arrival: from the record, else inferred from the appearance (12 §1.4.3).</summary>
        public GameDate ArrivalBirth(ArrivalEntry e)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            if (e.Birth != null)
            {
                return e.Birth.Value;
            }

            int years = e.Role == MK.Content.Model.ArrivalRole.Bishop ? _t.InferredAgeBishop : (e.Female ? _t.InferredAgeFemale : _t.InferredAgeMale);
            return e.Appears.AddYears(-years);
        }

        /// <summary>Day of an arrival: the appearance, not before majority (12 §1.5.4) and not before the day after the start.</summary>
        public GameDate ArrivalDay(ArrivalEntry e, GameDate birth)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            GameDate day = e.Appears;
            GameDate adult = birth.AddYears(_t.ArrivalMinAge);
            GameDate first = _c.StartDate.AddDays(1);
            day = adult > day ? adult : day;
            return first > day ? first : day;
        }

        private CharacterId Living(World world, ulong key)
            => _byKey.TryGetValue(key, out CharacterId id) && LifeRules.IsLiving(world, id) ? id : CharacterId.None;

        private void HistoricalMarriages(World world, GameDate date)
        {
            foreach (HistoricalMarriageEntry e in _c.Marriages)
            {
                if (e.On != date)
                {
                    continue;
                }

                CharacterId h = Living(world, e.Husband);
                CharacterId w = Living(world, e.Wife);
                if (h.IsNone || w.IsNone || !world.Characters.Get(h).PrimarySpouse.IsNone || !world.Characters.Get(w).PrimarySpouse.IsNone)
                {
                    continue; // the history went otherwise: one of them is dead or married to someone else
                }

                LifeRules.Marry(world, h, w);
                Log.Add(new LifeEvent(date, LifeEventKind.HistoricalMarriage, h, w, TitleId.None));
            }
        }

        private void HistoricalBirths(World world, GameDate date)
        {
            foreach (HistoricalBirthEntry e in _c.Births)
            {
                if (date < FirstDay(e) || date > LastDay(e) || _byKey.ContainsKey(e.Key))
                {
                    continue;
                }

                CharacterId f = Living(world, e.FatherKey);
                CharacterId m = Living(world, e.MotherKey);
                if (f.IsNone || m.IsNone || world.Pregnancies.Contains(m))
                {
                    continue;
                }

                ref CharacterRow fr = ref world.Characters.Get(f);
                ref CharacterRow mr = ref world.Characters.Get(m);
                bool married = fr.PrimarySpouse == m && mr.PrimarySpouse == f;
                int motherAge = LifeRules.Age(mr, date);
                if ((!married && !e.AttestedUnion) || motherAge < _t.HistMotherMinAge || motherAge > _t.HistMotherMaxAge || LifeRules.Age(fr, date) < _t.HistFatherMinAge)
                {
                    continue;
                }

                var row = new CharacterRow
                {
                    ContentKey = e.Key,
                    Birth = date,
                    Flags = CharacterFlags.Historical | (e.Female ? CharacterFlags.Female : CharacterFlags.None) | (e.Clergy ? CharacterFlags.Clergy : CharacterFlags.None),
                    House = e.House.IsNone ? fr.House : e.House,
                    Father = f,
                    Mother = m,
                    RealFather = f,
                    Court = LifeRules.CourtOf(world, m),
                    Location = mr.Location,
                    Faith = e.Faith != 0 ? e.Faith : fr.Faith,
                    Culture = e.Culture != 0 ? e.Culture : fr.Culture,
                    Name = e.GivenName == null ? (ushort)0 : world.Names.Intern(e.GivenName),
                };
                SetNewborn(ref row);
                CharacterId id = LifeRules.CreateCharacter(world, row);
                _byKey[e.Key] = id;
                Log.Add(new LifeEvent(date, LifeEventKind.HistoricalBirth, id, m, TitleId.None));
            }
        }

        private void Arrivals(World world, GameDate date)
        {
            foreach (ArrivalEntry e in _c.Arrivals)
            {
                GameDate birth = ArrivalBirth(e);
                if (date < ArrivalDay(e, birth) || e.Culture == 0 || e.Faith == 0 || _byKey.ContainsKey(e.Key))
                {
                    continue;
                }

                var row = new CharacterRow
                {
                    ContentKey = e.Key,
                    Birth = birth,
                    Flags = CharacterFlags.Historical | (e.Female ? CharacterFlags.Female : CharacterFlags.None) | (e.Clergy ? CharacterFlags.Clergy : CharacterFlags.None),
                    House = e.House,
                    Location = e.Location,
                    Faith = e.Faith,
                    Culture = e.Culture,
                    Name = e.GivenName == null ? (ushort)0 : world.Names.Intern(e.GivenName),
                };
                SetNewborn(ref row);
                CharacterId id = LifeRules.CreateCharacter(world, row);
                _byKey[e.Key] = id;
                Log.Add(new LifeEvent(date, LifeEventKind.Arrival, id, CharacterId.None, TitleId.None));
            }
        }

        // 12 §1.6.3: natural causes only; never the player's character or the first heir of the player.
        private void HistoricalDeaths(World world, GameDate date)
        {
            foreach (HistoricalDeathEntry e in _c.NaturalDeaths)
            {
                if (e.On != date)
                {
                    continue;
                }

                CharacterId id = Living(world, e.Key);
                if (id.IsNone || (world.Characters.Get(id).Flags & CharacterFlags.Player) != 0 || IsPlayerFirstHeir(world, id))
                {
                    continue;
                }

                LifeRules.Kill(world, id, date, LifeEventKind.HistoricalDeath, Log, _economy);
            }
        }

        private static bool IsPlayerFirstHeir(World world, CharacterId id)
        {
            foreach (CharacterId p in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(p);
                if (c.IsAlive && (c.Flags & CharacterFlags.Player) != 0)
                {
                    List<CharacterId> heirs = Succession.Heirs(world, p);
                    if (heirs.Count > 0 && heirs[0] == id)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Filter (г) of 12 §1.5.2: a pending historical birth of the dynasty reserves its name.
        private bool IsReservedName(string name, DynastyId dynasty)
        {
            if (!_o.HistoricalBirthsEnabled || dynasty.IsNone)
            {
                return false;
            }

            foreach (HistoricalBirthEntry e in _c.Births)
            {
                if (e.GivenName == null || LastDay(e) < _today || _byKey.ContainsKey(e.Key) || !string.Equals(e.GivenName, name, StringComparison.Ordinal))
                {
                    continue;
                }

                if (e.Dynasty == dynasty)
                {
                    return true;
                }
            }

            return false;
        }

        // A historical character the content still expects: a pending historical marriage, or a parent of a pending
        // historical birth (12 §1.5.3). The interim rule never marries such a character to someone else.
        private bool IsHistoryBound(ulong key)
        {
            if (key == 0)
            {
                return false;
            }

            if (_o.HistoricalMarriagesEnabled)
            {
                foreach (HistoricalMarriageEntry e in _c.Marriages)
                {
                    if (e.On > _today && (e.Husband == key || e.Wife == key))
                    {
                        return true;
                    }
                }
            }

            if (_o.HistoricalBirthsEnabled)
            {
                foreach (HistoricalBirthEntry e in _c.Births)
                {
                    if ((e.FatherKey == key || e.MotherKey == key) && LastDay(e) >= _today && !_byKey.ContainsKey(e.Key))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void InterimMarriages(World world, in TickContext ctx)
        {
            _women.Clear();
            _men.Clear();
            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (!c.IsAlive || (c.Flags & CharacterFlags.Clergy) != 0 || !c.PrimarySpouse.IsNone)
                {
                    continue;
                }

                if ((c.Flags & CharacterFlags.Historical) != 0 && (!_t.InterimIncludeHistorical || IsHistoryBound(c.ContentKey)))
                {
                    continue;
                }

                int age = LifeRules.Age(c, ctx.Date);
                if (age < _t.MarriageMinAge)
                {
                    continue;
                }

                if (c.IsFemale && age <= _t.InterimFemaleMaxAge)
                {
                    _women.Add(id);
                }
                else if (!c.IsFemale && age <= _t.InterimMaleMaxAge)
                {
                    _men.Add(id);
                }
            }

            LifeRules.SortByAge(world, _women);
            _taken.Clear();
            for (int i = 0; i < _men.Count; i++)
            {
                _taken.Add(false);
            }

            int maxGapDays = (_t.InterimMaxAgeGap * 365) + (_t.InterimMaxAgeGap / 4);
            foreach (CharacterId woman in _women)
            {
                var rng = Rng.For(ctx.Seed, StreamMarriage, woman.Packed, (ulong)ctx.Date.Days);
                if (!rng.Chance(_t.InterimMarriageChance))
                {
                    continue;
                }

                ref CharacterRow wr = ref world.Characters.Get(woman);
                int best = -1;
                int bestGap = int.MaxValue;
                for (int i = 0; i < _men.Count; i++)
                {
                    if (_taken[i])
                    {
                        continue;
                    }

                    ref CharacterRow mr = ref world.Characters.Get(_men[i]);
                    int gap = Math.Abs(mr.Birth - wr.Birth);
                    if (mr.Faith != wr.Faith || gap > maxGapDays || gap >= bestGap || LifeRules.AreCloseKin(world, woman, _men[i]))
                    {
                        continue;
                    }

                    best = i;
                    bestGap = gap;
                }

                if (best < 0)
                {
                    continue;
                }

                _taken[best] = true;
                LifeRules.Marry(world, _men[best], woman);
                Log.Add(new LifeEvent(ctx.Date, LifeEventKind.Marriage, _men[best], woman, TitleId.None));
            }
        }
    }
}
