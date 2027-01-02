using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.Life
{
    /// <summary>
    /// The yearly AI matchmaker «Сваха» (DYN-04; 05 §15.1–§15.2, §15.6 «ИИ сватается раз в год для каждого холостого
    /// совершеннолетнего члена семьи правителя») with the population regulator of L-08.
    /// <list type="number">
    /// <item>Pool: living unmarried (or widowed) adults, not clerics, not the player nor the family of the player's ruler
    /// (children, siblings, heir apparent: the player marries them on the Сваха screen, 05 §15.2), within
    /// the age limits; historical characters only when the content does not expect them (a pending historical marriage
    /// or birth).</item>
    /// <item>Seekers: landed rulers and their heirs apparent (always), their children and siblings (yearly chance ×
    /// population pressure). Order: rulers and heirs first, then the family rank, the standing of the dynasty, the
    /// eldest, the slot.</item>
    /// <item>Partner: opposite sex, same faith, not close kin, not two landed rulers (they would keep two courts), within
    /// the age gap. Candidates are bucketed by faith and sex and sorted by birth; the search looks at a bounded window
    /// around the ideal age (O(n log n) per year) and takes the best score: rank closeness, same culture, the standing of
    /// the partner's dynasty, distance from the ideal age.</item>
    /// <item>A ruler or heir without a match may be married to a «человек времени» (09 §C.0.3) who arrives at the court:
    /// at most one per court and year, only while the court has fewer adults than the limit, aged 18–35, named from the
    /// pool of the culture; without a pool nobody arrives (names are never invented).</item>
    /// </list>
    /// Population pressure: with <c>N</c> living and the capacity <c>K = counties × capacity_per_county</c>, the family
    /// chance is full below <c>soft_share × K</c>, falls linearly to 0 at <c>K</c>; at the hard cap (below INV-POP of
    /// 07 §16.2) nobody is matched. Deterministic: sorts are total orders ending with the slot, each draw has its own
    /// stream keyed by (seed, character, day).
    /// </summary>
    public sealed class Matchmaker
    {
        /// <summary>RNG stream of the matchmaker ("LIFEMTCH").</summary>
        public const ulong StreamMatch = 0x4C494645_4D544348UL;

        /// <summary>RNG stream of the arrival of a «человек времени» ("LIFETIME").</summary>
        public const ulong StreamTimePerson = 0x4C494645_54494D45UL;

        private const byte NotEligible = 0;
        private const byte Eligible = 1;
        private const byte Family = 2;
        private const byte Priority = 3;
        private const byte Excluded = 4;

        private readonly DemographyTables _t;
        private readonly LifeContent _c;
        private readonly Naming _naming;
        private readonly Func<ulong, bool> _historyBound;
        private readonly List<CharacterId> _pool = new List<CharacterId>();
        private readonly List<CharacterId> _seekers = new List<CharacterId>();
        private readonly List<CharacterId> _rulers = new List<CharacterId>();
        private byte[] _state = new byte[0];
        private bool[] _taken = new bool[0];
        private int[] _courtAdults = new int[0];
        private bool[] _arrived = new bool[0];
        private int[] _rank = new int[0];

        /// <summary>Creates the matchmaker.</summary>
        /// <param name="tables">Demography tables (the <c>marriage</c> section).</param>
        /// <param name="content">Prepared content (name pools for the «человек времени»).</param>
        /// <param name="naming">The naming rule (names of the «человек времени» from the culture pool).</param>
        /// <param name="historyBound">True for the content key of a historical character the content still expects.</param>
        public Matchmaker(DemographyTables tables, LifeContent content, Naming naming, Func<ulong, bool> historyBound)
        {
            _t = tables ?? throw new ArgumentNullException(nameof(tables));
            _c = content ?? throw new ArgumentNullException(nameof(content));
            _naming = naming ?? throw new ArgumentNullException(nameof(naming));
            _historyBound = historyBound ?? throw new ArgumentNullException(nameof(historyBound));
        }

        /// <summary>
        /// Share of the family marriage chance left under the population pressure: 1 below <c>soft_share × K</c>, 0 from
        /// <c>K</c>, linear between (<c>K = counties × capacity_per_county</c>).
        /// </summary>
        public static Fx PressureFactor(DemographyTables t, int living, int counties)
        {
            if (t is null)
            {
                throw new ArgumentNullException(nameof(t));
            }

            int k = Math.Max(1, counties) * t.CapacityPerCounty;
            Fx soft = t.PressureSoftShare * k;
            Fx n = Fx.FromInt(living);
            if (n <= soft)
            {
                return Fx.One;
            }

            if (living >= k)
            {
                return Fx.Zero;
            }

            return (Fx.FromInt(k) - n) / (Fx.FromInt(k) - soft);
        }

        /// <summary>Runs one yearly round of matchmaking on <paramref name="date"/>.</summary>
        /// <param name="world">World.</param>
        /// <param name="seed">World seed.</param>
        /// <param name="date">Day of the round (1 January).</param>
        /// <param name="living">Living characters at the start of the day.</param>
        /// <param name="log">Life journal.</param>
        public void Run(World world, ulong seed, GameDate date, int living, LifeLog log)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (log is null)
            {
                throw new ArgumentNullException(nameof(log));
            }

            if (!_t.MatchmakingEnabled || living >= _t.PopulationHardCap)
            {
                return;
            }

            Fx family = _t.FamilyMarriageChance * PressureFactor(_t, living, world.Counties.Count);
            Prepare(world, date);
            for (int s = 0; s < _seekers.Count; s++)
            {
                CharacterId seeker = _seekers[s];
                if (_taken[seeker.Index])
                {
                    continue;
                }

                bool priority = _state[seeker.Index] == Priority;
                var rng = Rng.For(seed, StreamMatch, seeker.Packed, (ulong)date.Days);
                if (!priority && !rng.Chance(family))
                {
                    continue;
                }

                CharacterId partner = FindPartner(world, seeker, date);
                if (!partner.IsNone)
                {
                    Wed(world, seeker, partner, date, log);
                    continue;
                }

                if (priority && _t.TimePersonEnabled)
                {
                    TimePerson(world, seed, seeker, date, log);
                }
            }
        }

        private void Prepare(World world, GameDate date)
        {
            int slots = world.Characters.SlotCount;
            if (_state.Length < slots)
            {
                int size = Math.Max(slots, _state.Length * 2);
                _state = new byte[size];
                _taken = new bool[size];
                _courtAdults = new int[size];
                _arrived = new bool[size];
                _rank = new int[size];
            }

            Array.Clear(_state, 0, _state.Length);
            Array.Clear(_taken, 0, _taken.Length);
            Array.Clear(_courtAdults, 0, _courtAdults.Length);
            Array.Clear(_arrived, 0, _arrived.Length);
            _pool.Clear();
            _seekers.Clear();
            _rulers.Clear();

            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (!c.IsAlive)
                {
                    continue;
                }

                int age = LifeRules.Age(c, date);
                if (age >= _t.MarriageMinAge)
                {
                    _courtAdults[LifeRules.CourtOf(world, id).Index]++;
                }

                if (world.Indexes.TitlesOf(world, id).Length > 0)
                {
                    _rulers.Add(id);
                }

                if (IsEligible(world, c, age))
                {
                    _state[id.Index] = Eligible;
                    _rank[id.Index] = FamilyRank(world, id);
                    _pool.Add(id);
                }
            }

            // The ruler's family (05 §15.6): the ruler and the heir apparent always, children and siblings by chance.
            // The family of the player's ruler is the player's to marry (the «Сваха» screen, 05 §15.2): the AI neither
            // seeks for it nor picks it as a partner.
            bool player = false;
            foreach (CharacterId r in _rulers)
            {
                bool isPlayer = (world.Characters.Get(r).Flags & CharacterFlags.Player) != 0;
                player |= isPlayer;
                byte family = isPlayer ? Excluded : Family;
                Mark(r, isPlayer ? Excluded : Priority);
                List<CharacterId> heirs = Succession.Preview(world, r).Heirs;
                if (heirs.Count > 0)
                {
                    Mark(heirs[0], isPlayer ? Excluded : Priority);
                }

                MarkChildren(world, r, family);
                ref CharacterRow rr = ref world.Characters.Get(r);
                CharacterId parent = world.Characters.Contains(rr.Father) ? rr.Father : rr.Mother;
                if (world.Characters.Contains(parent))
                {
                    MarkChildren(world, parent, family);
                }
            }

            if (player)
            {
                _pool.RemoveAll(id => _state[id.Index] == Excluded);
            }

            foreach (CharacterId id in _pool)
            {
                if (_state[id.Index] == Family || _state[id.Index] == Priority)
                {
                    _seekers.Add(id);
                }
            }

            _seekers.Sort((a, b) => CompareSeekers(world, a, b));

            // Candidates: by faith, then sex, then birth, then slot (binary search on birth inside a bucket).
            _pool.Sort((a, b) => CompareCandidates(world, a, b));
        }

        // Raises the state of an eligible character; Excluded (the player's family) wins over everything.
        private void Mark(CharacterId id, byte state)
        {
            if (!id.IsNone && id.Index < _state.Length && _state[id.Index] != NotEligible && _state[id.Index] != Excluded
                && (_state[id.Index] < state || state == Excluded))
            {
                _state[id.Index] = state;
            }
        }

        private void MarkChildren(World world, CharacterId parent, byte state)
        {
            ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, parent);
            for (int i = 0; i < kids.Length; i++)
            {
                Mark(kids[i], state);
            }
        }

        private bool IsEligible(World world, in CharacterRow c, int age)
        {
            if ((c.Flags & (CharacterFlags.Clergy | CharacterFlags.Player)) != 0 || LifeRules.IsLiving(world, c.PrimarySpouse) || age < _t.MarriageMinAge)
            {
                return false;
            }

            if (age > (c.IsFemale ? _t.MatchFemaleMaxAge : _t.MatchMaleMaxAge))
            {
                return false;
            }

            return (c.Flags & CharacterFlags.Historical) == 0 || (_t.MatchIncludeHistorical && !_historyBound(c.ContentKey));
        }

        // Rank of the family: the highest title tier of the character, its parents or the head of its house.
        private static int FamilyRank(World world, CharacterId id)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            int rank = (int)world.TopTier(id);
            rank = Math.Max(rank, Tier(world, c.Father));
            rank = Math.Max(rank, Tier(world, c.Mother));
            if (world.Houses.Contains(c.House))
            {
                rank = Math.Max(rank, Tier(world, world.Houses.Get(c.House).Head));
            }

            return rank;
        }

        // Standing of the dynasty (05 §8.1 Слава рода, simplified): the tier of its head plus one per 500 renown, at most 5.
        private static int DynastyStanding(World world, CharacterId id)
        {
            DynastyId dyn = LifeRules.DynastyOf(world, id);
            if (!world.Dynasties.Contains(dyn))
            {
                return 0;
            }

            ref DynastyRow d = ref world.Dynasties.Get(dyn);
            int renown = d.Renown > Fx.Zero ? Math.Min(5, d.Renown.FloorToInt() / 500) : 0;
            return Tier(world, d.Head) + renown;
        }

        private static int Tier(World world, CharacterId id) => LifeRules.IsLiving(world, id) ? (int)world.TopTier(id) : 0;

        private int CompareSeekers(World world, CharacterId a, CharacterId b)
        {
            int pa = _state[a.Index];
            int pb = _state[b.Index];
            if (pa != pb)
            {
                return pb.CompareTo(pa);
            }

            if (_rank[a.Index] != _rank[b.Index])
            {
                return _rank[b.Index].CompareTo(_rank[a.Index]);
            }

            int da = DynastyStanding(world, a);
            int db = DynastyStanding(world, b);
            if (da != db)
            {
                return db.CompareTo(da);
            }

            int byBirth = world.Characters.Get(a).Birth.CompareTo(world.Characters.Get(b).Birth);
            return byBirth != 0 ? byBirth : a.Index.CompareTo(b.Index);
        }

        private static int CompareCandidates(World world, CharacterId a, CharacterId b)
        {
            ref CharacterRow ra = ref world.Characters.Get(a);
            ref CharacterRow rb = ref world.Characters.Get(b);
            if (ra.Faith != rb.Faith)
            {
                return ra.Faith.CompareTo(rb.Faith);
            }

            if (ra.IsFemale != rb.IsFemale)
            {
                return ra.IsFemale ? 1 : -1;
            }

            int byBirth = ra.Birth.CompareTo(rb.Birth);
            return byBirth != 0 ? byBirth : a.Index.CompareTo(b.Index);
        }

        // First index in _pool of the bucket (faith, female) with birth ≥ `birth` (lower bound).
        private int LowerBound(World world, ushort faith, bool female, GameDate birth)
        {
            int lo = 0;
            int hi = _pool.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) / 2);
                ref CharacterRow m = ref world.Characters.Get(_pool[mid]);
                int cmp = m.Faith != faith ? m.Faith.CompareTo(faith) : (m.IsFemale != female ? (m.IsFemale ? 1 : -1) : m.Birth.CompareTo(birth));
                if (cmp < 0)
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

        private CharacterId FindPartner(World world, CharacterId seeker, GameDate date)
        {
            ref CharacterRow s = ref world.Characters.Get(seeker);
            bool female = !s.IsFemale;
            ushort faith = s.Faith;
            int gap = (_t.MatchMaxAgeGap * 365) + (_t.MatchMaxAgeGap / 4);

            // The ideal partner is three years younger than a groom, three years older than a bride [ИГРА].
            GameDate ideal = s.IsFemale ? s.Birth.AddYears(-3) : s.Birth.AddYears(3);
            int start = LowerBound(world, faith, female, ideal);
            int left = start - 1;
            int right = start;
            bool seekerLanded = world.Indexes.TitlesOf(world, seeker).Length > 0;
            CharacterId best = CharacterId.None;
            int bestScore = int.MinValue;
            int looked = 0;
            int steps = 0;
            int maxSteps = _t.MatchSearchWindow * 4;
            while (looked < _t.MatchSearchWindow && steps++ < maxSteps)
            {
                bool leftOk = left >= 0 && InBucket(world, _pool[left], faith, female) && Math.Abs(world.Characters.Get(_pool[left]).Birth - s.Birth) <= gap;
                bool rightOk = right < _pool.Count && InBucket(world, _pool[right], faith, female) && Math.Abs(world.Characters.Get(_pool[right]).Birth - s.Birth) <= gap;
                if (!leftOk && !rightOk)
                {
                    break;
                }

                int at;
                if (leftOk && rightOk)
                {
                    int dl = ideal - world.Characters.Get(_pool[left]).Birth;
                    int dr = world.Characters.Get(_pool[right]).Birth - ideal;
                    at = dl <= dr ? left-- : right++;
                }
                else
                {
                    at = leftOk ? left-- : right++;
                }

                CharacterId c = _pool[at];
                if (_taken[c.Index] || c == seeker)
                {
                    continue;
                }

                if (seekerLanded && world.Indexes.TitlesOf(world, c).Length > 0)
                {
                    continue; // two landed rulers would keep two courts (no common household, 05 §5.6)
                }

                if (LifeRules.AreCloseKin(world, seeker, c))
                {
                    continue;
                }

                looked++;
                int score = Score(world, seeker, c, ideal);
                if (score > bestScore || (score == bestScore && c.Index < best.Index))
                {
                    best = c;
                    bestScore = score;
                }
            }

            return best;
        }

        private static bool InBucket(World world, CharacterId id, ushort faith, bool female)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            return c.Faith == faith && c.IsFemale == female;
        }

        private int Score(World world, CharacterId seeker, CharacterId c, GameDate ideal)
        {
            ref CharacterRow s = ref world.Characters.Get(seeker);
            ref CharacterRow p = ref world.Characters.Get(c);
            int score = -_t.MatchWeightRank * Math.Abs(_rank[seeker.Index] - _rank[c.Index]);
            score += s.Culture == p.Culture ? _t.MatchWeightCulture : 0;
            score += _t.MatchWeightDynasty * DynastyStanding(world, c);
            score -= _t.MatchWeightAgeYear * (Math.Abs(p.Birth - ideal) / 365);
            return score;
        }

        private void Wed(World world, CharacterId a, CharacterId b, GameDate date, LifeLog log)
        {
            CharacterId husband = world.Characters.Get(a).IsFemale ? b : a;
            CharacterId wife = husband == a ? b : a;
            bool widowed = ((world.Characters.Get(a).Flags | world.Characters.Get(b).Flags) & CharacterFlags.Widowed) != 0;
            _taken[a.Index] = true;
            _taken[b.Index] = true;
            LifeRules.Marry(world, husband, wife);
            log.Add(new LifeEvent(date, LifeEventKind.Marriage, husband, wife, TitleId.None, widowed ? (byte)1 : (byte)0));
        }

        // 09 §C.0.3 «Человек времени» as a spouse: one per court and year, while the court has fewer adults than the limit.
        private void TimePerson(World world, ulong seed, CharacterId seeker, GameDate date, LifeLog log)
        {
            ref CharacterRow s = ref world.Characters.Get(seeker);
            CharacterId lord = LifeRules.CourtOf(world, seeker);
            if (_arrived[lord.Index] || _courtAdults[lord.Index] >= _t.TimePersonCourtMaxAdults || !_c.HasPool(s.Culture))
            {
                return;
            }

            var rng = Rng.For(seed, StreamTimePerson, seeker.Packed, (ulong)date.Days);
            bool female = !s.IsFemale;
            int seekerAge = LifeRules.Age(s, date);
            int target = (female ? seekerAge - 3 : seekerAge + 3) + rng.NextInt(5) - 2;
            int age = Math.Max(_t.TimePersonMinAge, Math.Min(_t.TimePersonMaxAge, target));
            GameDate birth = date.AddYears(-age).AddDays(-rng.NextInt(365));
            ushort culture = s.Culture;
            ushort name = _naming.Choose(world, CharacterId.None, CharacterId.None, female, birth, culture, DynastyId.None, ref rng);
            if (name == 0)
            {
                return;
            }

            s = ref world.Characters.Get(seeker);
            byte skill = (byte)_t.NewbornSkill;
            var row = new CharacterRow
            {
                Birth = birth,
                Flags = female ? CharacterFlags.Female : CharacterFlags.None,
                Court = lord,
                Location = s.Location,
                Faith = s.Faith,
                Culture = culture,
                Name = name,
                Diplomacy = skill,
                Martial = skill,
                Stewardship = skill,
                Intrigue = skill,
                Learning = skill,
                Prowess = skill,
                Health = Fx16.FromInt(_t.NewbornHealth),
                Fertility = (byte)_t.NewbornFertility,
            };
            CharacterId newcomer = LifeRules.CreateCharacter(world, row);
            Grow(world);
            _arrived[lord.Index] = true;
            _courtAdults[lord.Index]++;
            log.Add(new LifeEvent(date, LifeEventKind.TimePerson, newcomer, seeker, TitleId.None));
            Wed(world, seeker, newcomer, date, log);
        }

        private void Grow(World world)
        {
            int slots = world.Characters.SlotCount;
            if (_taken.Length >= slots)
            {
                return;
            }

            int size = Math.Max(slots, _taken.Length * 2);
            Array.Resize(ref _state, size);
            Array.Resize(ref _taken, size);
            Array.Resize(ref _courtAdults, size);
            Array.Resize(ref _arrived, size);
            Array.Resize(ref _rank, size);
        }
    }
}
