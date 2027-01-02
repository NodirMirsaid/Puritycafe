using System.Collections.Generic;
using MK.Content.Dates;

namespace MK.Content.Model
{
    /// <summary>Kind of a <c>births_arrivals.yaml</c> entry.</summary>
    public enum BirthArrivalKind
    {
        /// <summary>Historical birth (12 §1.5.3): a child of historical parents born during play.</summary>
        Birth,

        /// <summary>Historical arrival (12 §1.5.4): an attested person without tracked parents who appears during play.</summary>
        Arrival,
    }

    /// <summary>Role in which a historical arrival appears, as given by the source (12 §1.5.4).</summary>
    public enum ArrivalRole
    {
        /// <summary>Ruler (installed king, sub-king, lord).</summary>
        Ruler,

        /// <summary>Leader of a host / army.</summary>
        WarLeader,

        /// <summary>Lay magnate (ealdorman, earl, mormaer).</summary>
        Noble,

        /// <summary>Thegn / retainer.</summary>
        Thegn,

        /// <summary>Bishop or archbishop.</summary>
        Bishop,

        /// <summary>Abbot or abbess.</summary>
        Abbot,

        /// <summary>Other cleric (priest, monk, deacon).</summary>
        Cleric,

        /// <summary>Scholar at a court.</summary>
        Scholar,

        /// <summary>Spouse arriving by marriage.</summary>
        Consort,
    }

    /// <summary>Host an arrival historically came with (12 §1.5.4): appears together with it as a chain event.</summary>
    public sealed record ArrivalHost
    {
        /// <summary>Russian name of the host, e.g. «Великое летнее войско».</summary>
        public string HostRu { get; init; } = string.Empty;

        /// <summary>Historical chain that brings the host (e.g. <c>H-01</c>, 09 §C.0.5), if any.</summary>
        public string? Chain { get; init; }

        /// <summary>Other arrivals of the same host (IDs of <c>births_arrivals.yaml</c> entries).</summary>
        public IReadOnlyList<string> Companions { get; init; } = new string[0];
    }

    /// <summary>Clerical orders of a character (used by VAL-C21).</summary>
    public enum ClericalOrder
    {
        /// <summary>Deacon.</summary>
        Deacon,

        /// <summary>Priest.</summary>
        Priest,

        /// <summary>Bishop.</summary>
        Bishop,
    }

    /// <summary>Rite of a cleric (VAL-C21 applies to the Latin rite only).</summary>
    public enum ClericalRite
    {
        /// <summary>Latin rite: clerical celibacy expected after ordination.</summary>
        Latin,

        /// <summary>Greek (Byzantine) rite.</summary>
        Greek,
    }

    /// <summary>Clerical status of a person (<c>clergy</c> block, MK extension for VAL-C21).</summary>
    public sealed record ClergyInfo
    {
        /// <summary>Highest order.</summary>
        public ClericalOrder Order { get; init; }

        /// <summary>Rite.</summary>
        public ClericalRite Rite { get; init; }

        /// <summary>Ordination to the first major order (EDTF); null when unknown.</summary>
        public EdtfDate? Ordained { get; init; }

        /// <summary>Attested historical exception: children after ordination are known and accepted (VAL-C21 is silent).</summary>
        public bool ChildrenException { get; init; }

        /// <summary>Free note.</summary>
        public string? Note { get; init; }
    }

    /// <summary>
    /// Entry of <c>births_arrivals.yaml</c> (12 §4.1, §1.5.3–1.5.4, 09 §C.0.3): a real person who is not
    /// on the map on day 0 but enters play later — either born to historical parents (<see cref="BirthArrivalKind.Birth"/>)
    /// or arriving in the year of first mention (<see cref="BirthArrivalKind.Arrival"/>). IDs share the
    /// <c>ch.</c> namespace with <c>characters.yaml</c>.
    /// </summary>
    public sealed record BirthArrivalRecord : IHistoricalRecord
    {
        /// <inheritdoc/>
        public string Id { get; init; } = string.Empty;

        /// <summary>Birth or arrival.</summary>
        public BirthArrivalKind Kind { get; init; }

        /// <summary>Names (same block as characters).</summary>
        public CharacterNames Names { get; init; } = new CharacterNames();

        /// <summary>Later epithets shown only in the codex.</summary>
        public IReadOnlyList<string> CodexEpithets { get; init; } = new string[0];

        /// <summary>Name attested although absent from the culture pool (VAL-C17).</summary>
        public bool HistoricalNameOverride { get; init; }

        /// <summary>Sex (historical).</summary>
        public Sex Sex { get; init; }

        /// <summary>Birth: window of the historical birth (EDTF; the game date is the birth day in play). Births only.</summary>
        public HistDate? BirthWindow { get; init; }

        /// <summary>Arrival: date of birth if known (<c>XXXX</c> when unknown). Arrivals only.</summary>
        public HistDate? Birth { get; init; }

        /// <summary>Historical death (codex; "Летопись" historical deaths option, 12 §1.6.3).</summary>
        public HistDate? Death { get; init; }

        /// <summary>Father (character or birth entry). Mandatory for births.</summary>
        public string? Father { get; init; }

        /// <summary>Mother (character or birth entry). Mandatory for births.</summary>
        public string? Mother { get; init; }

        /// <summary>House ID.</summary>
        public string? House { get; init; }

        /// <summary>Dynasty ID.</summary>
        public string? Dynasty { get; init; }

        /// <summary>Culture ID.</summary>
        public string? Culture { get; init; }

        /// <summary>Faith ID.</summary>
        public string? Faith { get; init; }

        /// <summary>Arrival: year of the first mention in the sources (EDTF, <c>first_mention</c>).</summary>
        public EdtfDate? FirstMention { get; init; }

        /// <summary>
        /// Arrival: appearance in play when it differs from the first mention because the person came with a
        /// host earlier (e.g. 871 for Guthrum, first named s.a. 875). Must not be later than <see cref="FirstMention"/>.
        /// </summary>
        public EdtfDate? Appears { get; init; }

        /// <summary>Arrival: role from the source.</summary>
        public ArrivalRole? Role { get; init; }

        /// <summary>Arrival: role as worded in the source (Russian).</summary>
        public string? RoleRu { get; init; }

        /// <summary>Arrival: the host the person came with.</summary>
        public ArrivalHost? ArrivesWith { get; init; }

        /// <summary>County of the first mention / appearance (optional).</summary>
        public string? Location { get; init; }

        /// <summary>Condition of 12 §2.1.9 in words (designers; the game rule is in code).</summary>
        public string? ConditionRu { get; init; }

        /// <summary>Clerical status (VAL-C21).</summary>
        public ClergyInfo? Clergy { get; init; }

        /// <summary>Significance.</summary>
        public Significance? Significance { get; init; }

        /// <summary>Source-based trait bases (70 % each on birth, 12 §1.5.3).</summary>
        public IReadOnlyList<TraitBasis> TraitBasis { get; init; } = new TraitBasis[0];

        /// <summary>Certainty class of the record as a whole.</summary>
        public Reliability Reliability { get; init; }

        /// <summary>True when the entity is reconstructed (VAL-C15).</summary>
        public bool IsAssumption { get; init; }

        /// <inheritdoc/>
        public IReadOnlyList<Claim> Claims { get; init; } = new Claim[0];

        /// <inheritdoc/>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <inheritdoc/>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);

        /// <summary>Birth date of the person: the window for births, <see cref="Birth"/> for arrivals.</summary>
        public HistDate? BirthDate => Kind == BirthArrivalKind.Birth ? BirthWindow : Birth;

        /// <summary>Arrival: when the person enters play (<see cref="Appears"/>, else <see cref="FirstMention"/>).</summary>
        public EdtfDate? Appearance => Appears ?? FirstMention;
    }
}
