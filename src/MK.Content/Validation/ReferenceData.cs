using System;
using System.Collections.Generic;
using MK.Content.Model;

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

        /// <summary>
        /// Major rivers (R1/R2) that may be named as a crossing on an adjacency land link (VAL-G11, 05 §14.6 «переправа»).
        /// </summary>
        public static readonly IReadOnlyList<string> MajorRivers = new[]
        {
            "thames", "severn", "humber", "trent", "shannon", "forth", "clyde",
        };

        /// <summary>
        /// Land step class of a terrain (11 §4.3 → 05 §14.5 [ИГРА]): farmland, plains, steppe and oasis are open;
        /// hills, forest and taiga are broken; mountains, marsh and desert are rough. Null for an unknown terrain.
        /// </summary>
        public static LandCostClass? TerrainCostClass(string? terrain)
        {
            switch (terrain)
            {
                case "farmland":
                case "plains":
                case "steppe":
                case "oasis":
                    return LandCostClass.Open;
                case "hills":
                case "forest":
                case "taiga":
                    return LandCostClass.Broken;
                case "mountains":
                case "marsh":
                case "desert":
                    return LandCostClass.Rough;
                default:
                    return null;
            }
        }

        /// <summary>Faiths that forbid concurrent marriages (VAL-C10): all Christian and Jewish faiths.</summary>
        public static bool IsMonogamous(string? faith)
            => faith != null && (faith.StartsWith("chr_", StringComparison.Ordinal) || faith.StartsWith("jud_", StringComparison.Ordinal));
    }
}
