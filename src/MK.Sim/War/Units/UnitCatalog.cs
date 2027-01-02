using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>A trait of a unit kind or of a shire («Стена щитов», «Знатоки болот»; 19 §4.2–4.3).</summary>
    public sealed class UnitTraitDef
    {
        /// <summary>Id (<c>shield_wall</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;
    }

    /// <summary>
    /// A kind of unit card of <c>balance/units.yaml</c> (19 §4.2): name template, battle class, stats per 100 men, morale,
    /// service term, traits and the action cards it grants. Numbers are [ИГРА]/[оценка] on the scale of <c>war.yaml</c>.
    /// </summary>
    public sealed class UnitKindDef
    {
        /// <summary>Index in <see cref="UnitCatalog.Kinds"/> (the value of <see cref="ArmyUnitRow.Kind"/>).</summary>
        public int Index { get; set; }

        /// <summary>Id (<c>u.thegns</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Short id for the map pips (<c>thegns</c>).</summary>
        public string Pip => Id.StartsWith("u.", StringComparison.Ordinal) ? Id.Substring(2) : Id;

        /// <summary>Russian name template: <c>{shire}</c>, <c>{leader}</c>, <c>{see}</c>, <c>{town}</c>, <c>{realm}</c>.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Battle class: index of <see cref="UnitClass"/> (0 levy, 1.. men-at-arms types).</summary>
        public int Class { get; set; }

        /// <summary>Class id (<c>heavy_infantry</c>).</summary>
        public string ClassId { get; set; } = string.Empty;

        /// <summary>Натиск per 100 men.</summary>
        public int Attack { get; set; }

        /// <summary>Стойкость per 100 men.</summary>
        public int Defense { get; set; }

        /// <summary>Преследование per 100 men.</summary>
        public int Pursuit { get; set; }

        /// <summary>Прикрытие per 100 men.</summary>
        public int Screen { get; set; }

        /// <summary>Contribution to the side's Дух (19 §5.3).</summary>
        public int Morale { get; set; }

        /// <summary>Loss multiplier (×0,8 armour).</summary>
        public Fx LossMult { get; set; } = Fx.One;

        /// <summary>March multiplier (×0,8 «Конный ход»).</summary>
        public Fx MarchMult { get; set; } = Fx.One;

        /// <summary>Service term in days; 0 — without end.</summary>
        public int ServeDays { get; set; }

        /// <summary>At most this many cards of the kind in one army; 0 — no limit.</summary>
        public int MaxPerArmy { get; set; }

        /// <summary>At most this many men in one card; 0 — no limit.</summary>
        public int MaxMen { get; set; }

        /// <summary>Trait ids.</summary>
        public List<string> Traits { get; } = new List<string>();

        /// <summary>Action cards the kind grants (19 §7).</summary>
        public List<string> Grants { get; } = new List<string>();

        /// <summary>First year the kind is given out (inclusive).</summary>
        public int From { get; set; }

        /// <summary>Last year the kind is given out (inclusive).</summary>
        public int To { get; set; } = 9999;

        /// <summary>Region of the availability window (<c>britain</c>: the packs of the British Isles); empty — everywhere.</summary>
        public string Region { get; set; } = string.Empty;

        /// <summary>Source line («Ине 51; Abels 1998»).</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Reliability letter(s) («A», «A/B»).</summary>
        public string Rel { get; set; } = string.Empty;

        /// <summary>Род войск on the table (22 §2.1, <c>suit</c>: <c>spears</c>, <c>household</c>…); empty when the file has no such field.</summary>
        public string Suit { get; set; } = string.Empty;

        /// <summary>Ids of the table traits (22 §2.2, <c>table_traits</c>: <c>shield_wall</c>, <c>steady</c>…).</summary>
        public List<string> TableTraits { get; } = new List<string>();

        /// <summary>Key of the drawing (22 §14, <c>art</c>: <c>u-fyrd</c>); empty — none.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>Building line that puts the kind into a shire's muster (22 §6.3, <c>from_building.line</c>); empty — the kind does not need one.</summary>
        public string FromBuildingLine { get; set; } = string.Empty;

        /// <summary>Level of <see cref="FromBuildingLine"/> that gives the card.</summary>
        public int FromBuildingLevel { get; set; }

        /// <summary>Men of the card the building gives.</summary>
        public int FromBuildingMen { get; set; }

        /// <summary>Men of the card at the second level of the building (0 — the same).</summary>
        public int FromBuildingMenLevel2 { get; set; }

        /// <summary>Index of <see cref="Suit"/> in <see cref="LineRules.Suits"/>, set by <see cref="LineRules.Bind"/>; −1 before that.</summary>
        public int LineSuit { get; set; } = -1;

        /// <summary><see cref="TableTraits"/> as flags, set by <see cref="LineRules.Bind"/>.</summary>
        public LineTrait LineTraits { get; set; }

        /// <summary>True when the kind has the trait.</summary>
        public bool Has(string trait) => Traits.Contains(trait);

        /// <summary>True when the kind is given out in <paramref name="year"/> (the packs are of the British Isles).</summary>
        public bool AvailableIn(int year) => year >= From && year <= To;
    }

    /// <summary>Which kind fills which role of a muster for a set of cultures (19 §4.2–4.3).</summary>
    public sealed class UnitSetDef
    {
        /// <summary>Id (<c>saxon</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Cultures (1-based indexes of <see cref="MK.Content.Validation.ReferenceData.Cultures"/>); empty — the default set.</summary>
        public List<int> Cultures { get; } = new List<int>();

        /// <summary>Roles → kind index: household, thegns, fyrd, landfyrd, church, town, archers, raid.</summary>
        public int[] Role { get; } = new int[UnitCatalog.RoleCount];
    }

    /// <summary>
    /// Catalogue of unit kinds (<c>balance/units.yaml</c>, schema <c>mk.balance.units/1</c>, 19 §4.2): kinds, the sets by
    /// culture, the trait names, the shire traits by terrain and the muster constants. Not hashed: balance.
    /// </summary>
    public sealed class UnitCatalog
    {
        /// <summary>Role: the ruler's household / retinue.</summary>
        public const int Household = 0;

        /// <summary>Role: thegns of a shire (15 % of a castle's levy).</summary>
        public const int Thegns = 1;

        /// <summary>Role: the fyrd of a shire.</summary>
        public const int Fyrd = 2;

        /// <summary>Role: «Весь край» of a shire (local levy under threat).</summary>
        public const int LandFyrd = 3;

        /// <summary>Role: the men of a bishop (temple holdings).</summary>
        public const int Church = 4;

        /// <summary>Role: townsmen (town holdings).</summary>
        public const int Town = 5;

        /// <summary>Role: archers (men-at-arms of the archers type).</summary>
        public const int Archers = 6;

        /// <summary>Role: a raiding band.</summary>
        public const int Raid = 7;

        /// <summary>Number of roles.</summary>
        public const int RoleCount = 8;

        /// <summary>Role keys in <c>units.yaml</c>.</summary>
        public static readonly string[] RoleKeys = { "household", "thegns", "fyrd", "landfyrd", "church", "town", "archers", "raid" };

        /// <summary>An empty catalogue: no cards are made (worlds without <c>units.yaml</c>).</summary>
        public static UnitCatalog Empty => new UnitCatalog();

        /// <summary>Kinds in file order.</summary>
        public List<UnitKindDef> Kinds { get; } = new List<UnitKindDef>();

        /// <summary>Sets by culture; the first set without cultures is the default.</summary>
        public List<UnitSetDef> Sets { get; } = new List<UnitSetDef>();

        /// <summary>Trait names.</summary>
        public List<UnitTraitDef> Traits { get; } = new List<UnitTraitDef>();

        /// <summary>Shire traits by terrain id (and <c>coast</c>).</summary>
        public Dictionary<string, UnitTraitDef> RegionTraits { get; } = new Dictionary<string, UnitTraitDef>(StringComparer.Ordinal);

        /// <summary>Region traits in file order (for lookups by trait id).</summary>
        public List<UnitTraitDef> RegionTraitList { get; } = new List<UnitTraitDef>();

        private bool TryRegionTraitName(string id, out string? name)
        {
            for (int i = 0; i < RegionTraitList.Count; i++)
            {
                if (RegionTraitList[i].Id == id)
                {
                    name = RegionTraitList[i].NameRu;
                    return true;
                }
            }

            name = null;
            return false;
        }

        /// <summary>Share of thegns in a castle's levy (0,15).</summary>
        public Fx ThegnShare { get; set; } = Fx.FromRatio(15, 100);

        /// <summary>At most this share of a county's levy comes as «Горожане» (the rest is the shire's thegns and fyrd).</summary>
        public Fx TownShareMax { get; set; } = Fx.FromRatio(25, 100);

        /// <summary>At most this share of a county's levy comes as the church card.</summary>
        public Fx TempleShareMax { get; set; } = Fx.FromRatio(15, 100);

        /// <summary>Fewest men of a card at the muster; a smaller piece joins the fyrd of its shire.</summary>
        public int MinCardMen { get; set; } = 20;

        /// <summary>Fewest days for a card to reach the muster point.</summary>
        public int ReadyDaysMin { get; set; } = 7;

        /// <summary>Most days for a card to reach the muster point.</summary>
        public int ReadyDaysMax { get; set; } = 40;

        /// <summary>Share of the men that must have come before a mustering army with an order marches (0,30).</summary>
        public Fx MarchShare { get; set; } = Fx.FromRatio(3, 10);

        /// <summary>At most this many cards in one army (12).</summary>
        public int MaxCards { get; set; } = 12;

        /// <summary>
        /// «Созвать знамёна» is offered (the sign of the war strip and the advice A-07, 23 §2.2) while at least this share of
        /// the full levy is at home — and never less than one card (<see cref="MinCardMen"/>). Zero without the data.
        /// </summary>
        public Fx OfferMinHomeShare { get; set; } = Fx.Zero;

        /// <summary>
        /// «Ближние» (23 §2.3, <c>muster.near_days</c>): the shires whose cards reach the muster point in at most this many
        /// days answer <c>who: near</c>. Zero without the data — nobody is near.
        /// </summary>
        public int NearDays { get; set; }

        /// <summary>
        /// Повод «Великое войско рядом» (23 §2.1, <c>muster.threat.reach_days</c>): the Great Army or its foragers within
        /// this many travel days of the domain let the ruler call the banners without a war. Zero without the data — no such cause.
        /// </summary>
        public int ThreatReachDays { get; set; }

        /// <summary>The fewest men of the Great Army or of its forage party that make the cause (<c>muster.threat.min_men</c>).</summary>
        public int ThreatMinMen { get; set; }

        /// <summary>
        /// «Свой припас» (23 §2.5, <c>muster.own_food_days</c>): for this many days from the call the supply limit of the
        /// muster point is not applied to the called army while it stands there. Zero without the data — no such rule.
        /// </summary>
        public int OwnFoodDays { get; set; }

        /// <summary>«Стража края»: days of service.</summary>
        public int GuardDays { get; set; } = 60;

        /// <summary>«Стража края»: days the shire rests after the guard goes home.</summary>
        public int GuardRestDays { get; set; } = 180;

        /// <summary>Noble slots of a king (and of the Great Army).</summary>
        public int NobleSlotsKing { get; set; } = 3;

        /// <summary>Noble slots of others.</summary>
        public int NobleSlotsOther { get; set; } = 2;

        /// <summary>The household stands on the map from day 0 for independent rulers of at least this tier (3 — king, 19 §4.6).</summary>
        public int HouseholdMinTier { get; set; } = 3;

        /// <summary>True when there are kinds (cards are made).</summary>
        public bool Enabled => Kinds.Count > 0;

        /// <summary>Index of a kind by id; −1 when unknown.</summary>
        public int IndexOf(string id)
        {
            for (int i = 0; i < Kinds.Count; i++)
            {
                if (string.Equals(Kinds[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The kind of a row (null for an index out of range).</summary>
        public UnitKindDef? Kind(int index) => index >= 0 && index < Kinds.Count ? Kinds[index] : null;

        /// <summary>The set of a culture (1-based); the default set when none lists it.</summary>
        public UnitSetDef? SetOf(int culture)
        {
            UnitSetDef? fallback = null;
            for (int i = 0; i < Sets.Count; i++)
            {
                if (Sets[i].Cultures.Contains(culture))
                {
                    return Sets[i];
                }

                if (fallback == null && Sets[i].Cultures.Count == 0)
                {
                    fallback = Sets[i];
                }
            }

            return fallback ?? (Sets.Count > 0 ? Sets[0] : null);
        }

        /// <summary>Russian name of a trait id.</summary>
        public string TraitRu(string id)
        {
            for (int i = 0; i < Traits.Count; i++)
            {
                if (Traits[i].Id == id)
                {
                    return Traits[i].NameRu;
                }
            }

            if (TryRegionTraitName(id, out string? name))
            {
                return name!;
            }

            return id;
        }
    }
}
