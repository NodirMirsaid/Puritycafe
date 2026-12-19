using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// The army as a deck in the <c>army</c> query (19 §10.2): the commander and the nobles (знать), the unit cards, the
    /// action cards they give, the static breakdown of «Дух» (§5.3) and what the player can do with the army.
    /// </summary>
    public sealed partial class Session
    {
        // Names of the action cards of part 2 not yet in attacks.yaml (19 §7); the rest come from the battle cards.
        private static readonly Dictionary<string, string> DeckNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["royal_banner"] = "Королевский стяг",
            ["lid_charge"] = "Натиск дружины",
            ["crews_landing"] = "С кораблей на берег",
            ["to_ships"] = "К кораблям",
        };

        // Shires of 867 that the county name carries in brackets: the fyrd fought by shire (ASC 860: «Осрик с Хэмпширом,
        // Этельвульф с Беркширом», A), so the card names the shire, «Фирд (Хэмпшир)», until the content has `shire_ru_gen`.
        private static readonly HashSet<string> Shires = new HashSet<string>(StringComparer.Ordinal)
        {
            "Хэмпшир", "Уилтшир", "Дорсет", "Сомерсет", "Девон", "Беркшир", "Сассекс и Суррей", "Кент", "Норфолк", "Суффолк",
        };

        // Sees of 867 by county (HBC 1986, A/B; Keynes 1994): the church card is «Люди епископа» only where there was a bishop.
        // Wessex had two sees, Winchester and Sherborne; Wells, Crediton and Ramsbury come c. 909. Elsewhere the temple holdings
        // are minsters: «Люди обители (Малмсбери)».
        private static readonly Dictionary<string, string> Sees = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["cty.winchester"] = "Люди епископа (Винчестер)",
            ["cty.dorchester"] = "Люди епископа (Шерборн)",
            ["cty.chichester"] = "Люди епископа (Селси)",
            ["cty.canterbury"] = "Люди архиепископа (Кентербери)",
            ["cty.london"] = "Люди епископа (Лондон)",
            ["cty.essex"] = "Люди епископа (Лондон)",
            ["cty.tamworth"] = "Люди епископа (Личфилд)",
            ["cty.worcester"] = "Люди епископа (Вустер)",
            ["cty.hereford"] = "Люди епископа (Херефорд)",
            ["cty.leicester"] = "Люди епископа (Лестер)",
            ["cty.lincoln"] = "Люди епископа (Линдси)",
            ["cty.york"] = "Люди архиепископа (Йорк)",
            ["cty.bamburgh"] = "Люди епископа (Линдисфарн)",
            ["cty.thetford"] = "Люди епископа (Элмхем)",
            ["cty.dunwich"] = "Люди епископа (Данвич)",
        };

        // The minster that gives the church levy of a county without a see (content/bi-867/holdings.yaml).
        private static readonly Dictionary<string, string> Minsters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["cty.wilton"] = "Малмсбери",
            ["cty.somerton"] = "Гластонбери",
            ["cty.exeter"] = "Кредитон",
        };

        /// <summary>
        /// Russian name of a card (19 §4.3): the kind's template with its shire («Фирд (Хэмпшир)» while the content has no
        /// genitive of the shire), the leader («Ближняя дружина Ивара» → name without declension), the court and the realm.
        /// A card merged from several shires is «Сводный фирд».
        /// </summary>
        internal string UnitName(in ArmyUnitRow u, UnitKindDef d, CharacterId owner)
        {
            string name = d.NameRu;
            if (name.IndexOf('{') < 0)
            {
                return name;
            }

            if (u.Origin.IsNone && (name.Contains("{shire}", StringComparison.Ordinal) || name.Contains("{see}", StringComparison.Ordinal) || name.Contains("{town}", StringComparison.Ordinal)))
            {
                return d.Id == "u.fyrd" ? "Сводный фирд" : d.Id == "u.church" ? "Люди церкви (сводные)"
                    : name.Replace("{shire}", d.Id == "u.celt_levy" ? "(сводное)" : d.Id == "u.landfyrd" ? "(сводный)" : "(сводные)")
                        .Replace("{town}", "(сводные)").Trim();
            }

            if (name.Contains("{see}", StringComparison.Ordinal))
            {
                string key = CountyKey(u.Origin);
                if (Sees.TryGetValue(key, out string? see))
                {
                    return see;
                }

                return "Люди обители (" + (Minsters.TryGetValue(key, out string? m) ? m : ShortCounty(CountyName(u.Origin))) + ")";
            }

            string shire = "(" + ShireOf(CountyName(u.Origin)) + ")";
            name = name.Replace("{shire}", shire).Replace("{town}", "(" + ShortCounty(CountyName(u.Origin)) + ")");
            name = name.Replace("{leader}", u.Leader.IsNone ? string.Empty : NameGen(u.Leader));
            name = name.Replace("{realm}", World.Characters.Contains(owner) ? "(" + ShortCounty(RealmName(owner)) + ")" : string.Empty);
            if (name.Contains("{court}", StringComparison.Ordinal))
            {
                bool king = World.Characters.Contains(owner) && World.TopTier(owner) >= TitleTier.Kingdom;
                name = name.Replace("{court}", king ? "Королевский двор" : "Двор " + Name(owner));
            }

            return name.Trim();
        }

        // «Винчестер (Хэмпшир)» → «Винчестер»: the card already puts the place in brackets, «Горожане (Винчестер)».
        private static string ShortCounty(string name)
        {
            int k = name.IndexOf(" (", StringComparison.Ordinal);
            return k > 0 ? name.Substring(0, k) : name;
        }

        // «Винчестер (Хэмпшир)» → «Хэмпшир» (a shire of 867); «Гвент (Монмутшир)» → «Гвент» (a modern county is no shire).
        private static string ShireOf(string name)
        {
            int k = name.IndexOf(" (", StringComparison.Ordinal);
            if (k > 0 && name.EndsWith(")", StringComparison.Ordinal))
            {
                string inner = name.Substring(k + 2, name.Length - k - 3);
                if (Shires.Contains(inner))
                {
                    return inner;
                }
            }

            return ShortCounty(name);
        }

        private string DeckCardName(string id)
        {
            if (Rules != null)
            {
                foreach (BattleCardDef c in Rules.Attacks.Cards)
                {
                    if (c.Id == id)
                    {
                        return c.NameRu;
                    }
                }
            }

            return DeckNames.TryGetValue(id, out string? n) ? n : id;
        }

        // 19 §5.3 «Дух», the static part (no dice): base, commander, nobles, units, home, ruler, hunger, overdue; 2…12.
        private void WriteMorale(JsonOut o, ArmyId id, in ArmyRow a)
        {
            World w = World;
            UnitCatalog cat = Rules!.Catalog;
            var parts = new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>("Основа", 6) };
            int martial = w.Characters.Contains(a.Commander) ? w.Characters.Get(a.Commander).Martial : 0;
            parts.Add(new KeyValuePair<string, int>("Полководец", martial >= 14 ? 2 : martial >= 8 ? 1 : 0));
            int nobles = 0;
            for (int i = 0; i < 3; i++)
            {
                CharacterId n = a.GetNoble(i);
                if (w.Characters.Contains(n) && w.Characters.Get(n).Prowess >= 8)
                {
                    nobles++;
                }
            }

            parts.Add(new KeyValuePair<string, int>("Знать", Math.Min(2, nobles)));
            long men = 0;
            long sum = 0;
            long overdue = 0;
            foreach (ArmyUnitRow u in w.Wars.Units)
            {
                UnitKindDef? d = cat.Kind(u.Kind);
                if (u.Army != id || !u.Arrived || d == null)
                {
                    continue;
                }

                men += u.Men;
                sum += (long)u.Men * d.Morale;
                overdue += (u.Flags & UnitFlags.Overdue) != 0 ? u.Men : 0;
            }

            // round(Σ men × morale / Σ men), half away from zero, in integers.
            int units = men <= 0 ? 0 : sum >= 0 ? (int)(((sum * 2) + men) / (men * 2)) : -(int)(((-sum * 2) + men) / (men * 2));
            parts.Add(new KeyValuePair<string, int>("Отряды", units));
            CharacterId holder = MK.Sim.War.WarQueries.CountyHolder(w, a.Location);
            bool home = !holder.IsNone && MK.Sim.War.WarQueries.TopLiege(w, holder) == a.Owner;
            parts.Add(new KeyValuePair<string, int>("Дом", home ? (MK.Sim.War.WarQueries.Capital(w, a.Owner) == a.Location ? 2 : 1) : 0));
            if (a.Carries(a.Owner))
            {
                parts.Add(new KeyValuePair<string, int>("Правитель на поле", 1));
            }

            if (a.Supply < Fx16.FromRatio(1, 4))
            {
                parts.Add(new KeyValuePair<string, int>("Истощение", -2));
            }
            else if (a.Supply < Fx16.FromRatio(1, 2))
            {
                parts.Add(new KeyValuePair<string, int>("Голод", -1));
            }

            if (men > 0 && overdue * 4 > men)
            {
                parts.Add(new KeyValuePair<string, int>("Срок вышел", -1));
            }

            int total = 0;
            foreach (KeyValuePair<string, int> p in parts)
            {
                total += p.Value;
            }

            o.Key("morale").Obj().Prop("total", Math.Max(2, Math.Min(12, total))).Key("parts").Arr();
            foreach (KeyValuePair<string, int> p in parts)
            {
                o.Obj().Prop("ru", p.Key).Prop("v", p.Value).End();
            }

            o.End().End();
        }

        private void WritePersonCard(JsonOut o, CharacterId who)
        {
            World w = World;
            ref CharacterRow c = ref w.Characters.Get(who);

            // 19 §8, §10.2: the card of a real person — its own name (ASC 878 calls Ubba only «brother of Ingware and
            // Healfdene»; the name is later, C), the ability, the cards he gives, the source and the reliability.
            LeaderCardDef? lc = Rules != null ? DiceBuild.LeaderCard(w, Rules.Attacks, who) : null;
            o.Prop("id", H(who.Packed)).Prop("name", lc != null && lc.NameRu.Length > 0 ? lc.NameRu : Name(who)).Prop("short", Name(who))
                .Prop("nameNote", lc != null && lc.NameNoteRu.Length > 0 ? lc.NameNoteRu : null).Prop("portrait", Portrait(who))
                .Prop("martial", c.Martial).Prop("prowess", c.Prowess);
            o.Key("ability");
            if (lc != null && lc.Ability != "none" && lc.AbilityRu.Length > 0)
            {
                o.Obj().Prop("id", lc.Ability).Prop("ru", lc.AbilityRu).End();
            }
            else
            {
                o.Null();
            }

            o.Key("grants").Arr();
            if (lc != null)
            {
                foreach (string g in lc.Grants)
                {
                    o.Str(g);
                }
            }

            o.End().Prop("src", lc?.Src).Prop("rel", lc?.Rel).Prop("how", lc?.HowRu).Prop("hidden", lc != null && lc.Hidden);
        }

        /// <summary>Writes the deck fields of an army (19 §10.2) into the open object of the <c>army</c> query.</summary>
        internal void WriteArmyDeck(JsonOut o, ArmyId id, in ArmyRow a)
        {
            World w = World;
            ComputeFog();
            string rel = ArmyRelation(id, a);
            string vis = ArmyVis(id, a, rel, new HashSet<ulong>()) ?? "rumor";
            bool exact = vis == "exact";
            int pending = ArmyUnits.PendingMen(w, id, -1);
            CharacterId lead = ArmyLead(a);
            o.Prop("vis", vis).Prop("label", vis == "rumor" ? "? · по вестям" : Name(lead) + " · " + MusterText(a.Men, pending, vis))
                .Prop("household", (a.Flags & ArmyFlags.Household) != 0).Prop("relief", (a.Flags & ArmyFlags.Relief) != 0).Prop("guard", (a.Flags & ArmyFlags.Guard) != 0)
                .Prop("pending", exact ? pending : 0).Prop("total", exact ? a.Men + pending : 0);

            // The commander.
            if (w.Characters.Contains(a.Commander) && vis != "rumor")
            {
                o.Key("lead").Obj();
                WritePersonCard(o, a.Commander);
                o.Prop("title", w.Characters.Get(a.Commander).PrimaryTitle.IsNone ? string.Empty : TitleName(w.Characters.Get(a.Commander).PrimaryTitle)).End();
            }
            else
            {
                o.Key("lead").Null();
            }

            // The nobles, by slot (1-based as in the contract).
            int slots = Rules != null ? Mobilization.NobleSlots(w, Rules.Catalog, a.Owner, id) : 0;
            o.Prop("nobleSlots", slots).Key("nobles").Arr();
            for (int i = 0; i < slots; i++)
            {
                CharacterId n = a.GetNoble(i);
                o.Obj().Prop("slot", i + 1);
                if (n.IsNone || !w.Characters.Contains(n) || vis == "rumor")
                {
                    o.Key("id").Null().End();
                    continue;
                }

                if (exact)
                {
                    WritePersonCard(o, n);
                    int led = 0;
                    foreach (ArmyUnitRow u in w.Wars.Units)
                    {
                        if (u.Army == id && u.Leader == n)
                        {
                            led = u.Id;
                            break;
                        }
                    }

                    if (led != 0)
                    {
                        o.Prop("unit", led);
                    }
                    else
                    {
                        o.Key("unit").Null();
                    }
                }
                else
                {
                    o.Prop("id", H(n.Packed)).Prop("name", Name(n));
                }

                o.End();
            }

            o.End();

            // The unit cards.
            var deck = new List<KeyValuePair<string, List<string>>>();
            o.Key("units").Arr();
            if (Rules != null && vis != "rumor")
            {
                UnitCatalog cat = Rules.Catalog;
                foreach (ArmyUnitRow u in w.Wars.Units)
                {
                    UnitKindDef? d = cat.Kind(u.Kind);
                    if (u.Army != id || d == null)
                    {
                        continue;
                    }

                    string name = UnitName(u, d, a.Owner);
                    o.Obj().Prop("id", u.Id).Prop("kind", d.Id).Prop("nameRu", name);
                    if (!exact)
                    {
                        o.Key("men").Null().End();
                        continue;
                    }

                    o.Prop("class", d.ClassId).Prop("origin", u.Origin.IsNone ? null : CountyKey(u.Origin)).Prop("originName", u.Origin.IsNone ? null : CountyName(u.Origin))
                        .Prop("men", u.Men).Prop("menMax", u.MenMax).Prop("atk", d.Attack).Prop("def", d.Defense).Prop("morale", d.Morale);
                    o.Key("traits").Arr();
                    foreach (string t in d.Traits)
                    {
                        o.Obj().Prop("id", t).Prop("ru", cat.TraitRu(t)).End();
                    }

                    o.End();
                    UnitTraitDef? region = RegionTrait(cat, u.Origin);
                    if (region != null)
                    {
                        o.Key("region").Obj().Prop("id", region.Id).Prop("ru", region.NameRu).End();
                    }
                    else
                    {
                        o.Key("region").Null();
                    }

                    o.Key("grants").Arr();
                    foreach (string g in d.Grants)
                    {
                        o.Str(g);
                        int k = deck.FindIndex(p => p.Key == g);
                        if (k < 0)
                        {
                            deck.Add(new KeyValuePair<string, List<string>>(g, new List<string> { name }));
                        }
                        else if (!deck[k].Value.Contains(name))
                        {
                            deck[k].Value.Add(name);
                        }
                    }

                    o.End();
                    if (w.Characters.Contains(u.Leader))
                    {
                        o.Key("leader").Obj().Prop("id", H(u.Leader.Packed)).Prop("name", Name(u.Leader)).End();
                    }
                    else
                    {
                        o.Key("leader").Null();
                    }

                    int serveLeft = u.ServeUntil == ArmyUnits.Forever ? -1 : Math.Max(0, u.ServeUntil.Days - w.Date.Days);
                    o.Prop("ready", u.Arrived).Prop("readyIn", u.Arrived ? 0 : Math.Max(0, u.ReadyOn.Days - w.Date.Days))
                        .Prop("serveLeft", serveLeft).Prop("overdue", (u.Flags & UnitFlags.Overdue) != 0).Prop("fromVassal", (u.Flags & UnitFlags.FromVassal) != 0)
                        .Prop("src", d.Source).Prop("rel", d.Rel).End();
                }
            }

            o.End();
            o.Key("deck").Arr();
            foreach (KeyValuePair<string, List<string>> p in deck)
            {
                o.Obj().Prop("id", p.Key).Prop("nameRu", DeckCardName(p.Key)).Key("from").Arr();
                foreach (string f in p.Value)
                {
                    o.Str(f);
                }

                o.End().End();
            }

            o.End();
            if (exact && Rules != null)
            {
                WriteMorale(o, id, a);
            }

            // What the player can do (19 §10.6).
            bool own = a.Owner == Player;
            bool free = own && a.State != ArmyState.Fighting && a.State != ArmyState.Retreating && w.Date >= a.BusyUntil && !InPhasedBattle(id);
            bool autonomous = w.Wars.Ext.IsAutonomous(id);
            o.Key("can").Obj().Prop("move", own && a.State != ArmyState.Retreating)
                .Prop("split", free && !autonomous && ArmyUnits.Count(w, id) > 1).Prop("disband", own && w.Date >= a.BusyUntil)
                .Prop("assignCommander", free).Prop("assignNoble", free && slots > 0).Key("merge").Arr();
            if (free && !autonomous)
            {
                foreach (ArmyId other in w.Armies)
                {
                    ArmyRow b = w.Armies.Get(other);
                    if (other != id && b.Owner == Player && b.Location == a.Location && b.NextCounty.IsNone && a.NextCounty.IsNone
                        && b.State != ArmyState.Fighting && b.State != ArmyState.Sieging && a.State != ArmyState.Sieging && !w.Wars.Ext.IsAutonomous(other))
                    {
                        o.Str(H(other.Packed));
                    }
                }
            }

            o.End().End();
        }

        private UnitTraitDef? RegionTrait(UnitCatalog cat, CountyId origin)
        {
            if (origin.IsNone || !World.Counties.Contains(origin))
            {
                return null;
            }

            ref CountyRow c = ref World.Counties.Get(origin);
            string terrain = c.Terrain < Balance.Terrains.Count ? Balance.Terrain(c.Terrain).Id : string.Empty;
            if (cat.RegionTraits.TryGetValue(terrain, out UnitTraitDef? t))
            {
                return t;
            }

            return World.Sites.IsCoast(origin) && cat.RegionTraits.TryGetValue("coast", out UnitTraitDef? coast) ? coast : null;
        }
    }
}
