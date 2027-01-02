using System;
using System.Collections.Generic;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>Tags of a holding site (<c>holdings.yaml</c>, 16 §1.2–§1.4).</summary>
    [Flags]
    public enum SiteTags : ushort
    {
        /// <summary>No tag.</summary>
        None = 0,

        /// <summary>Roman town (old walls: U 0,5; town walls level 1 × 0,75).</summary>
        RomanTown = 1,

        /// <summary>Trading wic.</summary>
        Wic = 2,

        /// <summary>Royal or ealdorman's estate.</summary>
        RoyalVill = 4,

        /// <summary>Minster.</summary>
        Minster = 8,

        /// <summary>Bishop's see.</summary>
        See = 16,

        /// <summary>Capital.</summary>
        Capital = 32,

        /// <summary>Place of the Burghal Hidage.</summary>
        BurhSite = 64,

        /// <summary>On a river.</summary>
        River = 128,

        /// <summary>On the coast.</summary>
        Coast = 256,

        /// <summary>Historical mint (Canterbury, Rochester, London).</summary>
        MintSite = 512,
    }

    /// <summary>One site of <c>holdings.yaml</c>: a starting holding or a free site (static content, not hashed).</summary>
    public sealed class SiteDef
    {
        /// <summary>Content id (<c>hld.*</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>County.</summary>
        public CountyId County { get; set; }

        /// <summary>Place id (<c>plc.*</c>).</summary>
        public string Place { get; set; } = string.Empty;

        /// <summary>Holding kind.</summary>
        public HoldingKind Kind { get; set; }

        /// <summary>True for a holding on the start date.</summary>
        public bool Start { get; set; }

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Tags.</summary>
        public SiteTags Tags { get; set; }

        /// <summary>Hides of the Burghal Hidage (0: not in the roll).</summary>
        public int BurhHides { get; set; }

        /// <summary>Only a Great work can found it.</summary>
        public bool GreatWork { get; set; }

        /// <summary>The site is the county centre (place of <c>counties.yaml</c> <c>center</c>).</summary>
        public bool IsCenter { get; set; }

        /// <summary>True when the site has <paramref name="tag"/>.</summary>
        public bool Has(SiteTags tag) => (Tags & tag) != 0;
    }

    /// <summary>
    /// Static catalogue of holding sites and county traits (coast, river) built by the loader from <c>holdings.yaml</c>,
    /// <c>counties.yaml</c> and <c>adjacency.yaml</c>. Not hashed: it never changes during play (like <see cref="World.Adjacency"/>).
    /// </summary>
    public sealed class SiteCatalog
    {
        private readonly List<SiteDef> _sites = new List<SiteDef>();
        private bool[] _coast = Array.Empty<bool>();
        private bool[] _river = Array.Empty<bool>();

        /// <summary>Empty catalogue.</summary>
        public static SiteCatalog Empty => new SiteCatalog();

        /// <summary>Sites in file order (site number = index + 1).</summary>
        public IReadOnlyList<SiteDef> Sites => _sites;

        /// <summary>Adds a site and returns its number (index + 1).</summary>
        public ushort Add(SiteDef site)
        {
            _sites.Add(site ?? throw new ArgumentNullException(nameof(site)));
            return (ushort)_sites.Count;
        }

        /// <summary>Site of number <paramref name="number"/> (1-based), or null.</summary>
        public SiteDef? Get(int number) => number >= 1 && number <= _sites.Count ? _sites[number - 1] : null;

        /// <summary>Sets the coast and river flags of a county slot.</summary>
        public void SetTraits(CountyId county, bool coast, bool river)
        {
            int n = county.Index + 1;
            if (_coast.Length < n)
            {
                Array.Resize(ref _coast, Math.Max(n, _coast.Length * 2));
                Array.Resize(ref _river, _coast.Length);
            }

            _coast[county.Index] = coast;
            _river[county.Index] = river;
        }

        /// <summary>Number of the site of <paramref name="county"/> at <paramref name="place"/> with holding kind <paramref name="kind"/>; 0 when not attested.</summary>
        public int Find(CountyId county, string place, HoldingKind kind)
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                SiteDef s = _sites[i];
                if (s.County == county && s.Kind == kind && string.Equals(s.Place, place, StringComparison.Ordinal))
                {
                    return i + 1;
                }
            }

            return 0;
        }

        /// <summary>The county has a coast.</summary>
        public bool IsCoast(CountyId county) => county.Index < _coast.Length && _coast[county.Index];

        /// <summary>The county has a major river.</summary>
        public bool HasRiver(CountyId county) => county.Index < _river.Length && _river[county.Index];
    }
}
