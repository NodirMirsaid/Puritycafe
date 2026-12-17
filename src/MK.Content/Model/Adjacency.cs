using System.Collections.Generic;

namespace MK.Content.Model
{
    /// <summary>
    /// Terrain class of a land step between two neighbouring counties (05 §14.5: 6–10 days per step, by terrain;
    /// 11 §4.3 terrain table). The game derives the class from the harder terrain of the two counties; content
    /// may override it with a note (VAL-N02).
    /// </summary>
    public enum LandCostClass
    {
        /// <summary>Open country: farmland or plains (<c>open</c>).</summary>
        Open,

        /// <summary>Broken country: hills or forest (<c>broken</c>).</summary>
        Broken,

        /// <summary>Rough country: mountains or marsh (<c>rough</c>).</summary>
        Rough,
    }

    /// <summary>
    /// Typical sea crossing between two coastal counties (05 §14.5: abstract crossing, 15–40 days), by the width
    /// of the sea between the nearest shores.
    /// </summary>
    public enum SeaCrossingType
    {
        /// <summary>Strait or firth, under about 40 km (<c>strait</c>).</summary>
        Strait,

        /// <summary>Short sea, about 40–120 km (<c>short_sea</c>).</summary>
        ShortSea,

        /// <summary>Open sea, over about 120 km (<c>open_sea</c>).</summary>
        OpenSea,
    }

    /// <summary>A land neighbour of a county (<c>adjacency.yaml</c>, <c>land[]</c>).</summary>
    public sealed record LandLink
    {
        /// <summary>Neighbouring county ID.</summary>
        public string To { get; init; } = string.Empty;

        /// <summary>Terrain class of the step.</summary>
        public LandCostClass Cost { get; init; }

        /// <summary>A Roman road joins the cores of both counties (05 §14.5: roads −10 % travel time).</summary>
        public bool Road { get; init; }

        /// <summary>
        /// Major river (R1/R2) crossed by the step between the county centres, e.g. <c>thames</c>; null when none.
        /// Drives the crossing modifier of a battle (05 §14.6 «переправа»).
        /// </summary>
        public string? River { get; init; }

        /// <summary>Why the link deviates from the defaults (e.g. a cost class other than the terrain one).</summary>
        public string? Note { get; init; }

        /// <summary>Line of the link in the file (0 when unknown).</summary>
        public int Line { get; init; }
    }

    /// <summary>A sea crossing from a county to another coastal county (<c>adjacency.yaml</c>, <c>sea[]</c>).</summary>
    public sealed record SeaLink
    {
        /// <summary>County on the other shore.</summary>
        public string To { get; init; } = string.Empty;

        /// <summary>Crossing type.</summary>
        public SeaCrossingType Crossing { get; init; }

        /// <summary>Free note.</summary>
        public string? Note { get; init; }

        /// <summary>Line of the link in the file (0 when unknown).</summary>
        public int Line { get; init; }
    }

    /// <summary>
    /// Neighbours of one county for movement and war (<c>adjacency.yaml</c>). The graph is a game construct [ИГРА]
    /// derived from the relative position of the historical units; until MapBaker builds adjacency from the map
    /// polygons (12 §3, VAL-G05) it is maintained by hand. Every link is listed from both ends with equal
    /// attributes (VAL-G05).
    /// </summary>
    public sealed record AdjacencyRecord : IHistoricalRecord
    {
        /// <summary>Synthetic ID <c>adj.&lt;county&gt;</c> (adjacency records have no own ID in YAML).</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>County ID.</summary>
        public string County { get; init; } = string.Empty;

        /// <summary>Land neighbours in file order.</summary>
        public IReadOnlyList<LandLink> Land { get; init; } = new LandLink[0];

        /// <summary>Sea crossings in file order.</summary>
        public IReadOnlyList<SeaLink> Sea { get; init; } = new SeaLink[0];

        /// <inheritdoc/>
        public IReadOnlyList<Claim> Claims { get; init; } = new Claim[0];

        /// <inheritdoc/>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <inheritdoc/>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }
}
