using System.Collections.Generic;
using MK.Core;

namespace MK.Content.Model
{
    /// <summary>Kind of a historical warband (<c>warbands.yaml</c>).</summary>
    public enum WarbandKind
    {
        /// <summary>A land army of a foreign host (<c>army</c>), e.g. the Danish «Великое летнее войско» of 871.</summary>
        Army,

        /// <summary>A fleet with its crews (<c>fleet</c>), e.g. the Hiberno-Norse ship fleets of Dublin.</summary>
        Fleet,

        /// <summary>A contingent of a neighbouring land hired or called up (<c>contingent</c>), e.g. Flemish or Breton troops.</summary>
        Contingent,
    }

    /// <summary>Who may hire a warband: a ruler matches when its culture OR its faith family is listed (empty lists: anyone).</summary>
    public sealed record WarbandHirers
    {
        /// <summary>Culture IDs of the hirers (<see cref="MK.Content.Validation.ReferenceData.Cultures"/>).</summary>
        public IReadOnlyList<string> Cultures { get; init; } = new string[0];

        /// <summary>Faith family prefixes or faith IDs of the hirers (<c>chr</c>, <c>isl</c>, <c>norse</c>…).</summary>
        public IReadOnlyList<string> Faiths { get; init; } = new string[0];
    }

    /// <summary>
    /// A historically attested warband, fleet or foreign contingent that the game offers as a mercenary company
    /// (<c>warbands.yaml</c>, 05 §14.9, 11 §7.3). Companies are groups, not people: <see cref="Leader"/> stays empty unless
    /// a real leader is attested with sources. Strengths and dates of availability are game values [ИГРА] anchored by the claims.
    /// </summary>
    public sealed record WarbandRecord : IHistoricalRecord
    {
        /// <summary>Stable ID <c>wb.&lt;name&gt;</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; init; } = string.Empty;

        /// <summary>Name in the language of the source, if attested.</summary>
        public string? NamePeriod { get; init; }

        /// <summary>Kind.</summary>
        public WarbandKind Kind { get; init; }

        /// <summary>Culture ID of the men.</summary>
        public string Culture { get; init; } = string.Empty;

        /// <summary>Faith ID of the men, if attested.</summary>
        public string? Faith { get; init; }

        /// <summary>First day the company can be hired (game date).</summary>
        public GameDate From { get; init; }

        /// <summary>Last day the company can be hired (game date).</summary>
        public GameDate Until { get; init; }

        /// <summary>County ID where the company stands; empty when it comes from outside the map to the hirer's capital.</summary>
        public string? BaseCounty { get; init; }

        /// <summary>Regiments by simulation unit type (<c>spearmen</c>, <c>heavy_infantry</c>, <c>archers</c>, <c>light_cavalry</c>, <c>heavy_cavalry</c>, <c>siege_engines</c>).</summary>
        public IReadOnlyList<KeyValuePair<string, int>> Composition { get; init; } = new KeyValuePair<string, int>[0];

        /// <summary>Who may hire it.</summary>
        public WarbandHirers Hirers { get; init; } = new WarbandHirers();

        /// <summary>Attested leader (character ID) or null: no invented commanders.</summary>
        public string? Leader { get; init; }

        /// <summary>Hiring region tag: companies of one region raise each other's price (11 §7.3 «Спрос»).</summary>
        public string Region { get; init; } = string.Empty;

        /// <inheritdoc/>
        public IReadOnlyList<Claim> Claims { get; init; } = new Claim[0];

        /// <inheritdoc/>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <inheritdoc/>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);
    }
}
