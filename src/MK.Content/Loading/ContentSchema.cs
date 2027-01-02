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
            "id", "wikidata_qid", "names", "codex_epithets", "historical_name_override", "sex", "birth", "death", "father", "mother",
            "spouses", "house", "dynasty", "culture", "faith", "start_states", "significance", "trait_basis", "clergy", "reliability",
            "is_assumption", "category", "claims", "review",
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
            "county", "holder", "held_by_liege", "unorganized", "liege", "autonomy", "dejure_duchy", "culture", "faith", "holdings",
            "border_decision", "claims", "review",
        };

        /// <summary><c>births_arrivals.yaml</c> entries (12 §1.5.3–1.5.4).</summary>
        public static readonly IReadOnlyList<string> BirthArrival = new[]
        {
            "id", "kind", "names", "codex_epithets", "historical_name_override", "sex", "birth_window", "birth", "death", "father",
            "mother", "house", "dynasty", "culture", "faith", "first_mention", "appears", "role", "role_ru", "arrives_with", "location",
            "condition_ru", "clergy", "significance", "trait_basis", "reliability", "is_assumption", "claims", "review",
        };

        /// <summary><c>name_pools.yaml</c> / <c>name_pools/*.yaml</c> entries (12 §1.5.1).</summary>
        public static readonly IReadOnlyList<string> Name = new[]
        {
            "name_period", "name_ru", "sex", "culture", "first_attested", "last_attested", "frequency_band", "royal_only", "src",
            "note", "review",
        };

        /// <summary><c>id_migrations.yaml</c> entries (VAL-P01).</summary>
        public static readonly IReadOnlyList<string> IdMigration = new[]
        {
            "from", "to", "since", "note_ru",
        };

        /// <summary><c>adjacency.yaml</c> entries (one per county).</summary>
        public static readonly IReadOnlyList<string> Adjacency = new[]
        {
            "county", "land", "sea", "claims", "review",
        };

        /// <summary>Embedded <c>land[]</c> item of an adjacency entry.</summary>
        public static readonly IReadOnlyList<string> AdjacencyLand = new[]
        {
            "to", "cost", "road", "river", "note",
        };

        /// <summary>Embedded <c>sea[]</c> item of an adjacency entry.</summary>
        public static readonly IReadOnlyList<string> AdjacencySea = new[]
        {
            "to", "crossing", "note",
        };

        /// <summary><c>warbands.yaml</c> entries (war-ext: historical mercenary companies, 05 §14.9).</summary>
        public static readonly IReadOnlyList<string> Warband = new[]
        {
            "id", "name_ru", "name_period", "kind", "culture", "faith", "from", "until", "base_county", "composition", "hirers",
            "leader", "region", "claims", "review",
        };

        /// <summary><c>holdings.yaml</c> entries (16 §1.3: holdings of zone A and free sites, play/sim-build).</summary>
        public static readonly IReadOnlyList<string> HoldingSite = new[]
        {
            "id", "county", "place", "type", "start", "name_ru", "tags", "burh_hides", "great_work", "start_buildings", "claims", "review",
        };

        /// <summary><c>events.yaml</c> entries («Вести» of the playable prototype, 17 §6.2).</summary>
        public static readonly IReadOnlyList<string> Event = new[]
        {
            "id", "kind", "title_ru", "text_ru", "trigger", "expires_days", "default_option", "options", "actors", "chain", "chain_step",
            "replaces", "legend", "category", "shape", "situation", "war_ok", "trait_affinity", "claims", "review",
        };

        /// <summary>Embedded <c>options[]</c> item of a «Весть».</summary>
        public static readonly IReadOnlyList<string> EventOption = new[]
        {
            "id", "label_ru", "hint_ru", "effects", "seals", "only_trait", "as_history", "tags", "size", "inner_ru",
        };

        /// <summary>Embedded <c>actors[]</c> item of an episode (rp/history).</summary>
        public static readonly IReadOnlyList<string> EventActor = new[]
        {
            "key", "character", "role", "trait", "not_trait", "sex", "min_age", "max_age", "thread", "min_opinion", "max_opinion",
        };

        /// <summary>Trait catalogue entries of <c>personality.yaml</c> (<c>tr.*</c>).</summary>
        public static readonly IReadOnlyList<string> Trait = new[]
        {
            "id", "kind", "name_ru", "pair", "levels_ru", "desc_ru", "stage", "ref_mapping", "review",
        };

        /// <summary>Personality entries of <c>personality.yaml</c> (<c>pers.*</c>).</summary>
        public static readonly IReadOnlyList<string> Personality = new[]
        {
            "id", "character", "traits", "extra", "trait_basis_ru", "interpretation_ru", "historical_vow_ru", "historical_vow", "relations", "claims", "review",
        };

        /// <summary><c>chapters.yaml</c> entries («Главы», «Дела короля» and the prologue, 21 «Завязка»).</summary>
        public static readonly IReadOnlyList<string> Chapter = new[]
        {
            "id", "kind", "order", "numeral", "title_ru", "years_ru", "from", "until", "intro_ru", "teaser_ru", "plate", "date_ru", "text_ru",
            "deeds", "claims", "review",
        };

        /// <summary>Embedded <c>deeds[]</c> item of a chapter.</summary>
        public static readonly IReadOnlyList<string> ChapterDeed = new[]
        {
            "id", "area", "capstone", "title_ru", "why_ru", "how_ru", "progress_ru", "condition", "need", "param", "relative", "nav", "reward",
        };

        /// <summary>Embedded <c>hirers</c> of a warband.</summary>
        public static readonly IReadOnlyList<string> WarbandHirers = new[]
        {
            "cultures", "faiths",
        };

        /// <summary>Embedded <c>claims[]</c> item.</summary>
        public static readonly IReadOnlyList<string> Claim = new[]
        {
            "field", "value", "reliability", "is_assumption", "sources", "note", "alternatives",
        };

        /// <summary>Embedded <c>review</c>.</summary>
        public static readonly IReadOnlyList<string> Review = new[]
        {
            "state", "authored_by", "researcher", "cross_checker", "consultant", "historian", "signed_at", "notes",
        };
    }
}
