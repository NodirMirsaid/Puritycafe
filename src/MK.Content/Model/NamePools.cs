using System.Collections.Generic;

namespace MK.Content.Model
{
    /// <summary>Frequency of a name in the sources (12 §1.5.1): weights high 3 : mid 2 : low 1 (§1.5.2).</summary>
    public enum FrequencyBand
    {
        /// <summary>Frequent (<c>high</c>).</summary>
        High,

        /// <summary>Middling (<c>mid</c>).</summary>
        Mid,

        /// <summary>Rare (<c>low</c>).</summary>
        Low,
    }

    /// <summary>
    /// One attested name of a culture's name pool (12 §1.5.1, <c>name_pools.yaml</c> or
    /// <c>name_pools/*.yaml</c>). Pools only hold names attested in the sources; the window
    /// <see cref="FirstAttested"/>..<see cref="LastAttested"/> drives the naming filter of 12 §1.5.2 (б).
    /// Name entries have no ID: the key is (culture, sex, period form).
    /// </summary>
    public sealed record NameRecord
    {
        /// <summary>Period form, e.g. <c>Ēadweard</c> (<c>name_period</c>).</summary>
        public string NamePeriod { get; init; } = string.Empty;

        /// <summary>Accepted Russian form, e.g. «Эдуард» (<c>name_ru</c>).</summary>
        public string NameRu { get; init; } = string.Empty;

        /// <summary>Sex the name is given to.</summary>
        public Sex Sex { get; init; }

        /// <summary>Culture ID (VAL-P08 reference list).</summary>
        public string Culture { get; init; } = string.Empty;

        /// <summary>First year of attested use (<c>first_attested</c>).</summary>
        public int FirstAttested { get; init; }

        /// <summary>Last year of attested use (<c>last_attested</c>).</summary>
        public int LastAttested { get; init; }

        /// <summary>Frequency in the sources [оценка].</summary>
        public FrequencyBand FrequencyBand { get; init; }

        /// <summary>Used almost only in ruling houses: never given to "people of the time" (<c>royal_only</c>).</summary>
        public bool RoyalOnly { get; init; }

        /// <summary>Basis for including the name: registry sources with a locus (<c>src</c>, at least one).</summary>
        public IReadOnlyList<SourceRef> Src { get; init; } = new SourceRef[0];

        /// <summary>Free note (Russian).</summary>
        public string? Note { get; init; }

        /// <summary>Review metadata.</summary>
        public ReviewInfo Review { get; init; } = new ReviewInfo();

        /// <summary>File and line.</summary>
        public SourceLocation Origin { get; init; } = new SourceLocation(string.Empty, 0);

        /// <summary>Diagnostic label and uniqueness key: <c>name.&lt;culture&gt;.&lt;m|f&gt;.&lt;name_period&gt;</c>.</summary>
        public string Key => "name." + Culture + "." + (Sex == Sex.Male ? "m" : "f") + "." + NamePeriod;
    }
}
