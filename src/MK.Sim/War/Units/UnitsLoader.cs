using System;
using System.IO;
using MK.Core;
using MK.Sim.War;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>balance/units.yaml</c> (19 §4.2, «Ратный стол»): same strict rules as <c>war.yaml</c>.</summary>
    public static partial class BalanceLoader
    {
        /// <summary>Unit kinds file (optional: without it no unit cards are made).</summary>
        public const string UnitsFile = "units.yaml";

        private static void LoadUnits(string directory, WarRules rules)
        {
            string path = Path.Combine(directory, UnitsFile);
            if (File.Exists(path))
            {
                rules.Catalog = ParseUnits(File.ReadAllText(path), UnitsFile);
            }
        }

        /// <summary>Parses <c>units.yaml</c> text.</summary>
        public static UnitCatalog ParseUnits(string yaml, string file)
        {
            var stream = new YamlStream();
            try
            {
                stream.Load(new StringReader(yaml));
            }
            catch (YamlException ex)
            {
                throw new BalanceLoadException(file + ":" + ex.Start.Line + ": YAML syntax error: " + ex.Message);
            }

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode rootMap))
            {
                throw new BalanceLoadException(file + ":1: expected one YAML mapping document");
            }

            var root = new Map(rootMap, file, string.Empty);
            if (root.Str("schema") != "mk.balance.units/1")
            {
                throw root.Error("schema", "expected 'mk.balance.units/1'");
            }

            root.Str("owner");
            root.Str("status");
            var u = new UnitCatalog();
            Map m = root.Sub("muster");
            u.ThegnShare = m.Fraction("thegn_share");
            u.TownShareMax = m.Fraction("town_share_max");
            u.TempleShareMax = m.Fraction("temple_share_max");
            u.MinCardMen = m.Int("min_card_men", 0, 10000);
            u.ReadyDaysMin = m.Int("ready_days_min", 0, 365);
            u.ReadyDaysMax = m.Int("ready_days_max", u.ReadyDaysMin, 365);
            u.MarchShare = m.Fraction("march_share");
            u.MaxCards = m.Int("max_cards", 1, 64);
            u.OfferMinHomeShare = m.Fraction("offer_min_home_share");
            u.NearDays = m.Int("near_days", 0, 365);
            Map th = m.Sub("threat");
            u.ThreatReachDays = th.Int("reach_days", 0, 365);
            u.ThreatMinMen = th.Int("min_men", 1, 1000000);
            th.Done();
            u.OwnFoodDays = m.Int("own_food_days", 0, 365);
            u.GuardDays = m.Int("guard_days", 1, 3650);
            u.GuardRestDays = m.Int("guard_rest_days", 0, 3650);
            u.HouseholdMinTier = m.Int("household_min_tier", 1, 4);
            m.Done();

            Map nb = root.Sub("nobles");
            u.NobleSlotsKing = nb.Int("slots_king", 0, 3);
            u.NobleSlotsOther = nb.Int("slots_other", 0, 3);
            nb.Done();

            foreach (Map t in root.List("traits"))
            {
                u.Traits.Add(new UnitTraitDef { Id = t.Str("id"), NameRu = t.Str("ru") });
                t.Done();
            }

            foreach (Map t in root.List("region_traits"))
            {
                string terrain = t.Str("terrain");
                if (u.RegionTraits.ContainsKey(terrain))
                {
                    throw t.Error("terrain", "duplicate terrain '" + terrain + "'");
                }

                var rt = new UnitTraitDef { Id = t.Str("id"), NameRu = t.Str("ru") };
                u.RegionTraits[terrain] = rt;
                u.RegionTraitList.Add(rt);
                t.Done();
            }

            foreach (Map k in root.List("kinds"))
            {
                var d = new UnitKindDef { Index = u.Kinds.Count, Id = k.Str("id"), NameRu = k.Str("name_ru"), ClassId = k.Str("class") };
                d.Class = Array.IndexOf(UnitKeys, d.ClassId);
                if (d.Class < 0)
                {
                    throw k.Error("class", "unknown class '" + d.ClassId + "'");
                }

                Map st = k.Sub("stats");
                d.Attack = st.Int("attack", 0, 1000);
                d.Defense = st.Int("defense", 0, 1000);
                d.Pursuit = st.Int("pursuit", 0, 1000);
                d.Screen = st.Int("screen", 0, 1000);
                st.Done();
                d.Morale = k.Int("morale", -5, 5);
                d.LossMult = k.Positive("loss_mult");
                d.MarchMult = k.Has("march_mult") ? k.Positive("march_mult") : d.MarchMult;
                d.ServeDays = k.Int("serve_days", 0, 3650);
                d.MaxPerArmy = k.Has("max_per_army") ? k.Int("max_per_army", 0, 64) : 0;
                d.MaxMen = k.Has("max_men") ? k.Int("max_men", 0, 1000000) : 0;
                d.Traits.AddRange(Ids(k.Str("traits")));
                d.Grants.AddRange(Ids(k.Str("grants")));
                if (k.Has("available"))
                {
                    Map av = k.Sub("available");
                    d.Region = av.Str("region");
                    d.From = av.Has("from") ? av.Int("from", 0, 9999) : 0;
                    d.To = av.Has("to") ? av.Int("to", d.From, 9999) : 9999;
                    av.Done();
                }

                d.Source = k.Str("source");
                d.Rel = k.Str("rel") == "-" ? string.Empty : k.Str("rel");

                // 22 §10.2: the table fields are optional here; LineRules.Bind requires and checks them when battle.yaml is loaded.
                d.Suit = k.Has("suit") ? k.Str("suit") : string.Empty;
                if (k.Has("table_traits"))
                {
                    d.TableTraits.AddRange(k.Strs("table_traits"));
                }

                d.Art = k.Has("art") ? k.Str("art") : string.Empty;
                if (k.Has("from_building"))
                {
                    Map fb = k.Sub("from_building");
                    d.FromBuildingLine = fb.Str("line");
                    d.FromBuildingLevel = fb.Int("level", 1, 4);
                    d.FromBuildingMen = fb.Int("men", 1, 1000000);
                    d.FromBuildingMenLevel2 = fb.Has("men_level_2") ? fb.Int("men_level_2", 1, 1000000) : 0;
                    fb.Done();
                }

                k.Done();
                if (u.IndexOf(d.Id) >= 0)
                {
                    throw root.Error("kinds", "duplicate kind '" + d.Id + "'");
                }

                foreach (string tr in d.Traits)
                {
                    if (u.Traits.FindIndex(x => x.Id == tr) < 0)
                    {
                        throw root.Error("kinds", "kind '" + d.Id + "' has an unknown trait '" + tr + "'");
                    }
                }

                u.Kinds.Add(d);
            }

            foreach (Map s in root.List("sets"))
            {
                var set = new UnitSetDef { Id = s.Str("id") };
                foreach (string c in Ids(s.Str("cultures")))
                {
                    int ci = -1;
                    for (int i = 0; i < MK.Content.Validation.ReferenceData.Cultures.Count; i++)
                    {
                        if (MK.Content.Validation.ReferenceData.Cultures[i] == c)
                        {
                            ci = i + 1;
                        }
                    }

                    if (ci < 0)
                    {
                        throw s.Error("cultures", "unknown culture '" + c + "'");
                    }

                    set.Cultures.Add(ci);
                }

                for (int r = 0; r < UnitCatalog.RoleCount; r++)
                {
                    string kind = s.Str(UnitCatalog.RoleKeys[r]);
                    int ki = u.IndexOf(kind);
                    if (ki < 0)
                    {
                        throw s.Error(UnitCatalog.RoleKeys[r], "unknown kind '" + kind + "'");
                    }

                    set.Role[r] = ki;
                }

                s.Done();
                u.Sets.Add(set);
            }

            root.Done();
            return u;
        }

        private static string[] Ids(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text == "-")
            {
                return Array.Empty<string>();
            }

            string[] parts = Bars(text);
            return Array.FindAll(parts, p => p.Length > 0);
        }
    }
}
