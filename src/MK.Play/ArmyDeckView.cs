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
        internal string UnitName(in ArmyUnitRow u, UnitKindDef d, CharacterId owner, bool? ownerKing = null)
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
                // The record of a battle keeps whose court it was that day (ownerKing): a king who fell has no title now.
                bool king = ownerKing ?? (World.Characters.Contains(owner) && World.TopTier(owner) >= TitleTier.Kingdom);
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
            LineCardDef? line = LineTable?.Cards.Find(c => c.Id == id);
            if (line != null)
            {
                return line.NameRu;
            }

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

        // 22 §4.9 «Дух» on the sheet of an army: the lines and the total the battle itself would start with if the army
        // stood its ground here today — the same builder as the battle (LineWorld.Build), the numbers of battle.yaml → morale.
        // The sheet adds nothing of its own; the lines that come only with a foe (a raid caught scattered) are not in it.
        private void WriteMorale(JsonOut o, ArmyId id, in ArmyRow a)
        {
            var me = new BattleSide();
            Battles.AddArmy(World, me, id);
            var foe = new BattleSide();
            Battles.AddArmy(World, foe, id);
            LineSetup s = LineWorld.Build(World, Rules!, WarId.None, a.Location, foe, me, DiceKey.Phased(World.Seed, 0), -1, false);
            o.Key("morale").Obj().Prop("total", s.D.MoraleStart).Prop("capped", s.D.MoraleCapped).Key("parts").Arr();
            foreach (LineMoraleLine p in s.D.MoraleParts)
            {
                o.Obj().Prop("ru", p.NameRu).Prop("v", p.V).End();
            }

            o.End();
            if (s.D.MoraleCapped)
            {
                o.Prop("capRu", "В счёт идёт не больше +" + s.Line.MoralePlusCap + " от плюсов и не больше −" + s.Line.MoraleMinusCap + " от минусов.");
            }

            o.End();
        }

        private void WritePersonCard(JsonOut o, CharacterId who)
        {
            World w = World;
            ref CharacterRow c = ref w.Characters.Get(who);

            // 19 §8, §10.2: the card of a real person — its own name (ASC 878 calls Ubba only «brother of Ingware and
            // Healfdene»; the name is later, C), the ability, the cards he gives, the source and the reliability.
            LeaderCardDef? lc = Rules != null ? LineWorld.LeaderCard(w, Rules.Attacks, who) : null;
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

            // 22 §4.2 п. 4: the cards of a Запас closed to the player are not on this sheet either — only their number.
            var closed = new HashSet<int>();
            int seen = a.Men - HiddenReserve(id, closed);
            o.Prop("vis", vis).Prop("label", vis == "rumor" ? "? · по вестям" : Name(lead) + " · " + MusterText(seen, pending, vis))
                .Prop("household", (a.Flags & ArmyFlags.Household) != 0).Prop("relief", (a.Flags & ArmyFlags.Relief) != 0).Prop("guard", (a.Flags & ArmyFlags.Guard) != 0)
                .Prop("pending", exact ? pending : 0).Prop("total", exact ? seen + pending : 0).Prop("reserveHidden", closed.Count)
                .Prop("reserveHiddenRu", closed.Count == 0 ? null : "В Запасе ещё " + Ru.Plural(closed.Count, "карта", "карты", "карт") + (closed.Count == 1 ? ": какая — не видно, пока не войдёт в бой." : ": какие — не видно, пока не войдут в бой."));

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
                        if (u.Army == id && u.Leader == n && !closed.Contains(u.Id))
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
                    if (u.Army != id || d == null || closed.Contains(u.Id))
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
                        // Only the Приёмы of the table of three Колонны (22 §4.8): the other cards of units.yaml are not played there.
                        if (LineTable != null && !LineTable.Cards.Exists(c => c.Id == g))
                        {
                            continue;
                        }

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
            WriteArray(o, id, a);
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
