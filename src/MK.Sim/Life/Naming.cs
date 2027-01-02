using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.Life
{
    /// <summary>
    /// Naming of characters born in play (12 §1.5.2, 09 §C.0.3, HIS-12 draft). Only attested names are used:
    /// given names of ancestors, leading names of the dynasty (<c>leit_names</c>) and the culture pool
    /// (<c>name_pools</c>). Shares 60 / 30 / 10 % choose where to look first; when a source has no admissible
    /// name the next one is tried (ancestor → leading → pool). Filters: (а) the name is in the pool of the
    /// parents' culture, (б) its attestation window, (в) no living elder sibling of the same sex has it,
    /// (г) no pending historical birth of the same dynasty bears it.
    /// When the culture of the child has no pool loaded, filters (а)–(б) cannot be checked, so only the
    /// ancestor rule is used (ancestors 1–3 generations, then any known ancestor); a child for whom no name
    /// remains stays unnamed (<see cref="CharacterRow.Name"/> = 0) — a name is never invented.
    /// </summary>
    public sealed class Naming
    {
        private readonly DemographyTables _t;
        private readonly LifeContent _c;
        private readonly List<string> _candidates = new List<string>();
        private readonly List<int> _weights = new List<int>();
        private readonly List<string> _forbidden = new List<string>();
        private readonly List<CharacterId> _frontier = new List<CharacterId>();
        private readonly List<CharacterId> _next = new List<CharacterId>();

        // Lookup only (never enumerated): ancestors already visited by FromAncestors. Without it the frontier holds
        // every path (2^generations) and explodes under pedigree collapse in long runs.
        private readonly HashSet<CharacterId> _seen = new HashSet<CharacterId>();

        /// <summary>Creates the naming rule over the demography tables and the content.</summary>
        public Naming(DemographyTables tables, LifeContent content)
        {
            _t = tables ?? throw new ArgumentNullException(nameof(tables));
            _c = content ?? throw new ArgumentNullException(nameof(content));
        }

        /// <summary>
        /// Names pending historical births (filter г) by the dynasty they belong to; set by the life system.
        /// The callback returns true when <c>(name, dynasty)</c> is reserved.
        /// </summary>
        public Func<string, DynastyId, bool>? IsReserved { get; set; }

        /// <summary>
        /// Chooses a given name for a child and returns its index in <see cref="World.Names"/> (0 when no
        /// admissible attested name exists).
        /// </summary>
        public ushort Choose(World world, CharacterId father, CharacterId mother, bool female, GameDate birth, ushort culture, DynastyId dynasty, ref Rng rng)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CollectForbidden(world, father, mother, female);
            int year = birth.Year;
            bool hasPool = _c.HasPool(culture);
            ushort motherCulture = world.Characters.Contains(mother) ? world.Characters.Get(mother).Culture : (ushort)0;
            ushort second = motherCulture != culture && _c.HasPool(motherCulture) ? motherCulture : (ushort)0;
            bool royal = IsRoyal(world, father) || IsRoyal(world, mother) || (world.Dynasties.Contains(dynasty) && IsRoyal(world, world.Dynasties.Get(dynasty).Head));

            int roll = rng.NextInt(100);
            int start = roll < _t.NameAncestorPercent ? 0 : (roll < _t.NameAncestorPercent + _t.NameLeitPercent ? 1 : 2);
            bool useSecond = second != 0 && rng.NextInt(100) < _t.NameSecondCulturePercent;
            ushort poolCulture = useSecond ? second : culture;
            int pick = rng.NextInt(1 << 30);

            if (hasPool)
            {
                for (int k = 0; k < 3; k++)
                {
                    string? name = null;
                    switch ((start + k) % 3)
                    {
                        case 0: name = FromAncestors(world, father, mother, female, _t.NameMaxGenerations, year, culture, second, dynasty, pick, true); break;
                        case 1: name = FromLeit(female, year, culture, second, dynasty, pick); break;
                        default: name = FromPool(poolCulture, female, year, dynasty, royal, pick); break;
                    }

                    if (name != null)
                    {
                        return world.Names.Intern(name);
                    }
                }

                return 0;
            }

            // No pool for the culture: only the ancestor rule (never invent a name).
            string? fallback = FromAncestors(world, father, mother, female, _t.NameMaxGenerations, year, culture, second, dynasty, pick, false)
                ?? FromAncestors(world, father, mother, female, 32, year, culture, second, dynasty, pick, false);
            return fallback == null ? (ushort)0 : world.Names.Intern(fallback);
        }

        private static bool IsRoyal(World world, CharacterId id) => world.Characters.Contains(id) && world.TopTier(id) >= TitleTier.Kingdom;

        // Filter (в): names of living elder siblings of the same sex (all living children of either parent).
        private void CollectForbidden(World world, CharacterId father, CharacterId mother, bool female)
        {
            _forbidden.Clear();
            CharacterId[] parents = { father, mother };
            foreach (CharacterId p in parents)
            {
                ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, p);
                for (int i = 0; i < kids.Length; i++)
                {
                    ref CharacterRow k = ref world.Characters.Get(kids[i]);
                    if (k.IsAlive && k.IsFemale == female && k.Name != 0)
                    {
                        _forbidden.Add(world.Names[k.Name]);
                    }
                }
            }
        }

        private bool Admissible(string name, bool female, int year, ushort culture, ushort second, DynastyId dynasty, bool checkPool)
        {
            if (_forbidden.Contains(name) || (IsReserved != null && IsReserved(name, dynasty)))
            {
                return false;
            }

            return !checkPool || InPool(name, female, year, culture) || (second != 0 && InPool(name, female, year, second));
        }

        // Filters (а) and (б).
        private bool InPool(string name, bool female, int year, ushort culture)
        {
            IReadOnlyList<PoolName> pool = _c.Pool(culture);
            for (int i = 0; i < pool.Count; i++)
            {
                PoolName p = pool[i];
                if (p.Female == female && string.Equals(p.Ru, name, StringComparison.Ordinal) && WindowOk(p, year))
                {
                    return true;
                }
            }

            return false;
        }

        private bool WindowOk(PoolName p, int year)
            => p.FirstAttested <= year + _t.NameAttestedSlackYears && p.LastAttested >= year - _t.NameAttestedSlackYears;

        // Distinct given names of same-sex ancestors within `generations`, nearest generation first.
        private string? FromAncestors(World world, CharacterId father, CharacterId mother, bool female, int generations, int year, ushort culture, ushort second, DynastyId dynasty, int pick, bool checkPool)
        {
            _candidates.Clear();
            _frontier.Clear();
            _seen.Clear();
            _frontier.Add(father);
            _frontier.Add(mother);
            for (int g = 0; g < generations && _frontier.Count > 0; g++)
            {
                _next.Clear();
                foreach (CharacterId a in _frontier)
                {
                    // An ancestor reached again (pedigree collapse) adds nothing: its name and its parents were
                    // taken at its first, nearest visit, so the candidate order is unchanged.
                    if (!world.Characters.Contains(a) || !_seen.Add(a))
                    {
                        continue;
                    }

                    ref CharacterRow r = ref world.Characters.Get(a);
                    if (r.IsFemale == female && r.Name != 0)
                    {
                        string n = world.Names[r.Name];
                        if (!_candidates.Contains(n) && Admissible(n, female, year, culture, second, dynasty, checkPool))
                        {
                            _candidates.Add(n);
                        }
                    }

                    _next.Add(r.Father);
                    _next.Add(r.Mother);
                }

                _frontier.Clear();
                _frontier.AddRange(_next);
            }

            return _candidates.Count == 0 ? null : _candidates[pick % _candidates.Count];
        }

        private string? FromLeit(bool female, int year, ushort culture, ushort second, DynastyId dynasty, int pick)
        {
            _candidates.Clear();
            IReadOnlyList<string> leit = _c.LeitNames(dynasty);
            for (int i = 0; i < leit.Count; i++)
            {
                // Filter (а) also gives the sex of a leading name: it must be a pool name of the child's sex.
                if (!_candidates.Contains(leit[i]) && Admissible(leit[i], female, year, culture, second, dynasty, true))
                {
                    _candidates.Add(leit[i]);
                }
            }

            return _candidates.Count == 0 ? null : _candidates[pick % _candidates.Count];
        }

        private string? FromPool(ushort culture, bool female, int year, DynastyId dynasty, bool royal, int pick)
        {
            _candidates.Clear();
            _weights.Clear();
            int total = 0;
            IReadOnlyList<PoolName> pool = _c.Pool(culture);
            for (int i = 0; i < pool.Count; i++)
            {
                PoolName p = pool[i];
                int weight = p.Band >= 0 && p.Band < _t.NameBandWeights.Length ? _t.NameBandWeights[p.Band] : 0;
                if (p.Female != female || !WindowOk(p, year) || (p.RoyalOnly && !royal) || weight <= 0 || _candidates.Contains(p.Ru))
                {
                    continue;
                }

                if (!Admissible(p.Ru, female, year, culture, 0, dynasty, false))
                {
                    continue;
                }

                _candidates.Add(p.Ru);
                _weights.Add(weight);
                total += weight;
            }

            if (total == 0)
            {
                return null;
            }

            int r = pick % total;
            for (int i = 0; i < _candidates.Count; i++)
            {
                r -= _weights[i];
                if (r < 0)
                {
                    return _candidates[i];
                }
            }

            return _candidates[_candidates.Count - 1];
        }
    }
}
