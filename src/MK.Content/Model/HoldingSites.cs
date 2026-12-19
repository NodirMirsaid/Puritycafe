using System.Collections.Generic;

namespace MK.Content.Model
{
    /// <summary>Holding type of a <see cref="HoldingSiteRecord"/> (16 §1.2: Тун, Город, Обитель).</summary>
    public enum HoldingSiteType
    {
        /// <summary>Тун: royal or ealdorman's estate (castle in 11 §4.1).</summary>
        Castle,

        /// <summary>Город: Roman town or wic.</summary>
        Town,

        /// <summary>Обитель: minster.</summary>
        Temple,
    }

    /// <summary>
    /// A holding of a zone-A county on 1.1.867 or a free site where a holding can be founded (<c>holdings.yaml</c>, 16 §1.3).
    /// The place is attested (<see cref="Place"/> in <c>places.yaml</c>); the holding type, the set of holdings and the tags are a
    /// game model [ИГРА] over it, anchored by the claims (AC-16-B-10: no row enters a build without claims).
    /// </summary>
    public sealed record HoldingSiteRecord : IHistoricalRecord
    {
        /// <summary>Stable ID <c>hld.&lt;name&gt;</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>County ID.</summary>
        public string County { get; init; } = string.Empty;

        /// <summary>Place ID (<c>places.yaml</c>).</summary>
        public string Place { get; init; } = string.Empty;

        /// <summary>Holding type.</summary>
        public HoldingSiteType Type { get; init; }

        /// <summary>True for a holding standing on 1.1.867, false for a free site.</summary>
        public bool Start { get; init; }

        /// <summary>Russian name of the holding (period form).</summary>
        public string NameRu { get; init; } = string.Empty;

        /// <summary>Tags: <c>roman_town</c>, <c>wic</c>, <c>royal_vill</c>, <c>minster</c>, <c>see</c>, <c>capital</c>, <c>burh_site</c>, <c>river</c>, <c>coast</c>, <c>mint_site</c>.</summary>
        public IReadOnlyList<string> Tags { get; init; } = new string[0];

        /// <summary>Hides of the Burghal Hidage at this place (null: not in the roll).</summary>
        public int? BurhHides { get; init; }

        /// <summary>The site can only be founded as a Great work (16 §1.3.3: Athelney, Shaftesbury).</summary>
        public bool GreatWork { get; init; }

        /// <summary>Buildings on 1.1.867 as <c>line:level</c> (line ids of <c>balance/buildings.csv</c>).</summary>
        public IReadOnlyList<string> StartBuildings { get; init; } = new string[0];

        /// <inheritdoc/>
        public IReadOnlyList<Claim> Claims { get; init; } = new Claim[0];

        /// <inheritdoc/>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <inheritdoc/>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }
}
