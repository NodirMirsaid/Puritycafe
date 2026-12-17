using System.Collections.Generic;

namespace MK.Content.Loading
{
    /// <summary>
    /// Top-level YAML keys of every record type (closed schemas). Mirrored by
    /// <c>content/schema/*.schema.json</c>; a unit test keeps both in sync.
    /// </summary>
    public static class ContentSchema
    {
        /// <summary>Pseudo-field for claims about the existence/identity of the entity itself.</summary>
        public const string ExistenceField = "existence";

        /// <summary><c>sources.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> Source = new[]
        {
            "id", "class", "title_orig", "title_ru", "composed", "coverage", "bias_ru", "edition_policy", "licence_note", "review",
        };

        /// <summary><c>pack.yaml</c>.</summary>
        public static readonly IReadOnlyList<string> Pack = new[]
        {
            "id", "name_ru", "region", "era", "start_date", "version", "description", "review",
        };

        /// <summary><c>characters.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> Character = new[]
        {
            "id", "wikidata_qid", "names", "codex_epithets", "sex", "birth", "death", "father", "mother", "spouses", "house",
            "dynasty", "culture", "faith", "start_states", "significance", "trait_basis", "reliability", "is_assumption",
            "category", "claims", "review",
        };

        /// <summary><c>dynasties.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> Dynasty = new[]
        {
            "id", "name_ru", "name_hist_ru", "name_type", "founder", "founder_legendary", "leit_names", "coa", "claims", "review",
        };

        /// <summary><c>houses.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> House = new[]
        {
            "id", "dynasty", "name_ru", "founder", "parent_house", "claims", "review",
        };

        /// <summary><c>titles.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> Title = new[]
        {
            "id", "rank", "names_by_era", "style_ru", "exists", "dejure_parent", "capital", "holder_history", "game_construct",
            "claims", "review",
        };

        /// <summary><c>counties.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> County = new[]
        {
            "id", "names", "ru_period", "unit", "center", "terrain", "density_class", "area_km2_geodesic", "dejure_parent", "coast",
            "rivers", "holy_site_of", "wikidata_qid", "claims", "review",
        };

        /// <summary><c>places.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> Place = new[]
        {
            "id", "type", "names", "county", "location_reliability", "lonlat", "claims", "review",
        };

        /// <summary><c>assignments.yaml</c> entries.</summary>
        public static readonly IReadOnlyList<string> Assignment = new[]
        {
            "county", "holder", "held_by_liege", "unorganized", "liege", "dejure_duchy", "culture", "faith", "holdings",
            "border_decision", "claims", "review",
        };

        /// <summary>Embedded <c>claims[]</c> item.</summary>
        public static readonly IReadOnlyList<string> Claim = new[]
        {
            "field", "value", "reliability", "sources", "note", "alternatives",
        };

        /// <summary>Embedded <c>review</c>.</summary>
        public static readonly IReadOnlyList<string> Review = new[]
        {
            "state", "authored_by", "researcher", "cross_checker", "consultant", "historian", "signed_at", "notes",
        };
    }
}
