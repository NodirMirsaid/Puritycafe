using System;
using System.Collections.Generic;

namespace MK.Content.Validation
{
    /// <summary>
    /// Reference lists used by VAL-P08/VAL-P09 and the terrain check until <c>cultures/</c> and
    /// <c>faiths/</c> definition files exist (03 §6–7, 11 §4.3, 12 §5.5). IDs are lower snake_case.
    /// </summary>
    public static class ReferenceData
    {
        /// <summary>Cultures known to the content pipeline (12 §5.5 for the British Isles; 03 §7 elsewhere).</summary>
        public static readonly IReadOnlyList<string> Cultures = new[]
        {
            // British Isles 867 (12 §5.5)
            "anglo_saxon", "norse_danish", "norse_gaelic", "pictish_gaelic", "cumbric", "welsh", "cornish", "irish",

            // British Isles 1066 and neighbours (03 §7)
            "anglo_danish", "scottish_gaelic", "norman", "norwegian", "danish", "breton", "frankish",
        };

        /// <summary>Faiths known to the content pipeline (03 §6.1–6.2).</summary>
        public static readonly IReadOnlyList<string> Faiths = new[]
        {
            "chr_united", "chr_latin", "chr_greek", "chr_armenian", "chr_coptic", "chr_syriac", "chr_east", "chr_paulician",
            "isl_sunni", "isl_twelver", "isl_ismaili", "isl_zaydi", "isl_ibadi", "jud_rabbinic", "jud_karaite", "zor",
            "norse", "slavic", "baltic", "finnic", "tengri",
        };

        /// <summary>Terrain classes of 11 §4.3.</summary>
        public static readonly IReadOnlyList<string> Terrains = new[]
        {
            "farmland", "plains", "hills", "forest", "mountains", "marsh", "steppe", "desert", "oasis", "taiga",
        };

        /// <summary>Density classes of 12 §3.5 R2.</summary>
        public static readonly IReadOnlyList<string> DensityClasses = new[] { "high", "medium", "low" };

        /// <summary>Faiths that forbid concurrent marriages (VAL-C10): all Christian and Jewish faiths.</summary>
        public static bool IsMonogamous(string? faith)
            => faith != null && (faith.StartsWith("chr_", StringComparison.Ordinal) || faith.StartsWith("jud_", StringComparison.Ordinal));
    }
}
