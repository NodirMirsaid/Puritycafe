using System.Collections.Generic;
using MK.Content.Dates;
using MK.Content.Model;
using MK.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Content.Loading
{
    /// <summary>Maps YAML records of a pack to the content model (schema-level checks only).</summary>
    internal sealed class RecordReader
    {
        private readonly PackManifest _manifest;

        public RecordReader(PackManifest manifest)
        {
            _manifest = manifest;
        }

        // ------------------------------------------------------------------ shared pieces

        public static ReviewInfo ReadReview(MapReader parent)
        {
            YNode node = parent["review"];
            MapReader? m = node.AsMap();
            if (m == null)
            {
                if (node.IsNull)
                {
                    parent.Ctx.Bag.Error(LoadCodes.Required, "required field 'review' is missing (use review: { state: ai_draft, authored_by: ... } for agent-written data)", parent.Ctx.File, parent.Line, parent.Path + ".review");
                }

                return new ReviewInfo { State = ReviewState.Draft };
            }

            var review = new ReviewInfo
            {
                State = m.Required("state", n => n.AsEnum(
                    ("ai_draft", ReviewState.AiDraft),
                    ("draft", ReviewState.Draft),
                    ("researched", ReviewState.Researched),
                    ("cross_checked", ReviewState.CrossChecked),
                    ("consultant_reviewed", ReviewState.ConsultantReviewed),
                    ("signed", ReviewState.Signed),
                    ("locked", ReviewState.Locked),
                    ("disputed", ReviewState.Disputed)), ReviewState.Draft),
                AuthoredBy = m["authored_by"].AsString(),
                Researcher = m["researcher"].AsString(),
                CrossChecker = m["cross_checker"].AsString(),
                Consultant = m["consultant"].AsString(),
                Historian = m["historian"].AsString(),
                SignedAt = m["signed_at"].AsString(),
                Notes = m["notes"].AsString(),
            };
            m.Finish();
            return review;
        }

        public static Reliability? ReadReliability(YNode node) => node.AsEnum(("A", Reliability.A), ("B", Reliability.B), ("C", Reliability.C));

        public static IReadOnlyList<SourceRef> ReadSourceRefs(YNode node) => node.AsList(item =>
        {
            MapReader? m = item.AsMap();
            if (m == null)
            {
                return null;
            }

            var r = new SourceRef
            {
                Src = m.RequiredString("src"),
                Locus = ReadLocus(m),
                OriginalText = m["original_text"].AsString(),
            };
            if (r.OriginalText != null && r.OriginalText.Length > 300)
            {
                m["original_text"].Error(LoadCodes.BadValue, "original_text is limited to 300 characters (12 §4.2.1)");
            }

            m.Finish();
            return r;
        });

        public static IReadOnlyList<Claim> ReadClaims(MapReader parent) => parent["claims"].AsList(item =>
        {
            MapReader? m = item.AsMap();
            if (m == null)
            {
                return null;
            }

            var claim = new Claim
            {
                Field = m.RequiredString("field"),
                Value = m["value"].AsString(),
                Reliability = m.Required("reliability", ReadReliability, Reliability.C),
                IsAssumption = m["is_assumption"].AsBool(),
                Sources = ReadSourceRefs(m["sources"]),
                Note = m["note"].AsString(),
                Alternatives = m["alternatives"].AsList(alt =>
                {
                    MapReader? a = alt.AsMap();
                    if (a == null)
                    {
                        return null;
                    }

                    var result = new ClaimAlternative
                    {
                        Value = a["value"].AsString(),
                        Reliability = ReadReliability(a["reliability"]),
                        Sources = ReadSourceRefs(a["sources"]),
                        Note = a["note"].AsString(),
                    };
                    a.Finish();
                    return result;
                }),
            };
            if (claim.Sources.Count == 0)
            {
                m["sources"].Error(LoadCodes.Required, "a claim needs at least one source");
            }

            m.Finish();
            return claim;
        });

        public static HistDate? ReadHistDate(YNode node)
        {
            if (node.IsNull)
            {
                return null;
            }

            EdtfDate? edtf;
            GameDate? game = null;
            DateRule? rule = null;
            bool? assumption = null;
            if (node.Raw is YamlScalarNode)
            {
                edtf = node.AsEdtf();
            }
            else
            {
                MapReader? m = node.AsMap();
                if (m == null)
                {
                    return null;
                }

                YNode edtfNode = m["edtf"];
                if (edtfNode.IsNull)
                {
                    m.Ctx.Bag.Error(LoadCodes.Required, "required field 'edtf' is missing (use \"XXXX\" when unknown)", m.Ctx.File, m.Line, m.Path + ".edtf");
                }

                edtf = edtfNode.AsEdtf();
                game = m["game"].AsGameDate();
                string? ruleText = m["rule"].AsString();
                if (ruleText != null)
                {
                    if (HistDate.TryParseRule(ruleText, out DateRule r))
                    {
                        rule = r;
                    }
                    else
                    {
                        m["rule"].Error(LoadCodes.BadValue, "unknown rule '" + ruleText + "' (exact, month_mid, year_mid, approx_year, uncertain_year, interval_mid, inferred, tradition_day, manual)");
                    }
                }

                assumption = m["is_assumption"].AsBool();
                m.Finish();
            }

            if (edtf == null)
            {
                return null;
            }

            var problems = new List<KeyValuePair<string, string>>();
            HistDate date = HistDate.Resolve(edtf, game, rule, assumption, problems);
            foreach (var p in problems)
            {
                node.Error(p.Key, p.Value);
            }

            return date;
        }

        private static string ReadLocus(MapReader m)
        {
            YNode n = m["locus"];
            string? locus = n.AsString();
            if (locus == null || locus.Trim().Length == 0)
            {
                m.Ctx.Bag.Error("VAL-S03", "locus must not be empty (annal year s.a., chapter, section; use \"[проверить]\" only as a visible placeholder)", m.Ctx.File, m.Line, m.Path + ".locus");
                return string.Empty;
            }

            return locus;
        }

        private static string RequiredId(MapReader m)
        {
            string id = m.RequiredString("id");
            if (id.Length != 0)
            {
                m.Label(id);
            }

            return id;
        }

        private static LocalizedText? ReadLocalized(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var t = new LocalizedText(m.RequiredString("lang"), m.RequiredString("text"));
            m.Finish();
            return t;
        }

        private static GeoPoint? ReadLonLat(YNode node)
        {
            if (node.IsNull)
            {
                return null;
            }

            List<YNode> items = node.Items();
            if (items.Count != 2)
            {
                node.Error(LoadCodes.BadValue, "lonlat must be [longitude, latitude] in decimal degrees");
                return null;
            }

            Fx? lon = items[0].AsFx();
            Fx? lat = items[1].AsFx();
            if (lon == null || lat == null)
            {
                return null;
            }

            if (Fx.Abs(lon.Value) > Fx.FromInt(180) || Fx.Abs(lat.Value) > Fx.FromInt(90))
            {
                node.Error(LoadCodes.BadValue, "coordinates out of range");
            }

            return new GeoPoint(lon.Value, lat.Value);
        }

        private static IReadOnlyList<PlaceName> ReadPlaceNames(YNode node) => node.AsList(item =>
        {
            MapReader? m = item.AsMap();
            if (m == null)
            {
                return null;
            }

            var n = new PlaceName
            {
                Lang = m.RequiredString("lang"),
                Text = m.RequiredString("text"),
                From = m["from"].AsEdtf(),
                To = m["to"].AsEdtf(),
                Src = m["src"].AsString(),
                Reliability = ReadReliability(m["reliability"]),
                Modern = m["modern"].AsBool() ?? false,
            };
            m.Finish();
            return n;
        });

        private static IReadOnlyList<EraValue<bool>> ReadEraBools(MapReader m, string key)
        {
            var list = new List<EraValue<bool>>();
            foreach (var pair in m.EraMap(key))
            {
                bool? v = pair.Value.AsBool();
                if (v != null)
                {
                    list.Add(new EraValue<bool>(pair.Key, v.Value));
                }
            }

            return list;
        }

        private static IReadOnlyList<EraValue<string?>> ReadEraRefs(MapReader m, string key)
        {
            var list = new List<EraValue<string?>>();
            foreach (var pair in m.EraMap(key))
            {
                list.Add(new EraValue<string?>(pair.Key, pair.Value.AsString()));
            }

            return list;
        }

        // ------------------------------------------------------------------ entities

        public CharacterRecord? ReadCharacter(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = RequiredId(m);
            CharacterNames names = ReadCharacterNames(m);

            YNode birthNode = m["birth"];
            HistDate? birth = ReadHistDate(birthNode);
            if (birthNode.IsNull)
            {
                m.Ctx.Bag.Error(LoadCodes.Required, "required field 'birth' is missing (use \"XXXX\" when unknown)", m.Ctx.File, m.Line, m.Path + ".birth");
            }

            var record = new CharacterRecord
            {
                Id = id,
                WikidataQid = m["wikidata_qid"].AsString(),
                Names = names,
                CodexEpithets = m["codex_epithets"].AsStringList(),
                HistoricalNameOverride = m["historical_name_override"].AsBool() ?? false,
                Sex = ReadSex(m),
                Birth = birth ?? HistDate.FromEdtf(EdtfParser.Parse("XXXX")),
                Death = ReadHistDate(m["death"]),
                Father = m["father"].AsString(),
                Mother = m["mother"].AsString(),
                Spouses = m["spouses"].AsList(item =>
                {
                    MapReader? s = item.AsMap();
                    if (s == null)
                    {
                        return null;
                    }

                    var link = new SpouseLink
                    {
                        Id = s.RequiredString("id"),
                        Type = ReadSpouseType(s["type"]),
                        From = s["from"].AsEdtf(),
                        To = s["to"].AsEdtf(),
                        Reliability = ReadReliability(s["reliability"]),
                    };
                    s.Finish();
                    return link;
                }),
                House = m["house"].AsString(),
                Dynasty = m["dynasty"].AsString(),
                Culture = m["culture"].AsString(),
                Faith = m["faith"].AsString(),
                StartStates = ReadStartStates(m),
                Significance = ReadSignificance(m["significance"]),
                TraitBasis = ReadTraitBasis(m),
                Clergy = ReadClergy(m["clergy"]),
                Reliability = m.Required("reliability", ReadReliability, Reliability.C),
                IsAssumption = m["is_assumption"].AsBool() ?? false,
                Category = m.Required("category", n => n.AsEnum(
                    ("historical", CharacterCategory.Historical),
                    ("historical_unnamed", CharacterCategory.HistoricalUnnamed),
                    ("historical_birth", CharacterCategory.HistoricalBirth),
                    ("historical_arrival", CharacterCategory.HistoricalArrival),
                    ("generated", CharacterCategory.Generated)), CharacterCategory.Historical),
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        private static string ReadSpouseType(YNode node)
        {
            string? type = node.AsString();
            if (type == null)
            {
                return "marriage";
            }

            if (type is "marriage" or "more_danico" or "concubinage")
            {
                return type;
            }

            node.Error(LoadCodes.BadValue, "unexpected spouse type '" + type + "', expected one of: marriage, more_danico, concubinage");
            return "marriage";
        }

        private static IReadOnlyList<CharacterStartState> ReadStartStates(MapReader m)
        {
            var list = new List<CharacterStartState>();
            foreach (var pair in m.EraMap("start_states"))
            {
                MapReader? s = pair.Value.AsMap();
                if (s == null)
                {
                    continue;
                }

                list.Add(new CharacterStartState
                {
                    Era = pair.Key,
                    Alive = s.Required("alive", n => n.AsBool(), false),
                    Location = s["location"].AsString(),
                    Titles = s["titles"].AsList(item =>
                    {
                        MapReader? t = item.AsMap();
                        if (t == null)
                        {
                            return null;
                        }

                        var holding = new TitleHolding { Title = t.RequiredString("title"), From = t["from"].AsEdtf() };
                        t.Finish();
                        return holding;
                    }),
                    Liege = s["liege"].AsString(),
                    Court = s["court"].AsString(),
                });
                s.Finish();
            }

            return list;
        }

        private static Significance? ReadSignificance(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var s = new Significance
            {
                Tier = m.Required("tier", n => n.AsEnum(("S0", SignificanceTier.S0), ("S1", SignificanceTier.S1), ("S2", SignificanceTier.S2), ("S3", SignificanceTier.S3)), SignificanceTier.S3),
                Score = m["score"].AsInt(),
                ManualOverride = m["manual_override"].AsBool() ?? false,
            };
            m.Finish();
            return s;
        }

        public DynastyRecord? ReadDynasty(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = RequiredId(m);
            CoatOfArmsInfo? coa = null;
            MapReader? c = m["coa"].AsMap();
            if (c != null)
            {
                coa = new CoatOfArmsInfo { Attested = c["attested"].AsBool() ?? false, Note = c["note"].AsString() };
                c.Finish();
            }

            var record = new DynastyRecord
            {
                Id = id,
                NameRu = m.RequiredString("name_ru"),
                NameHistRu = m["name_hist_ru"].AsString(),
                NameType = m.Required("name_type", n => n.AsEnum(
                    ("self", DynastyNameType.Self),
                    ("contemporary", DynastyNameType.Contemporary),
                    ("historiographic", DynastyNameType.Historiographic),
                    ("conventional", DynastyNameType.Conventional)), DynastyNameType.Conventional),
                Founder = m["founder"].AsString(),
                FounderLegendary = m["founder_legendary"].AsBool() ?? false,
                LeitNames = m["leit_names"].AsStringList(),
                Coa = coa,
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        public HouseRecord? ReadHouse(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var record = new HouseRecord
            {
                Id = RequiredId(m),
                Dynasty = m.RequiredString("dynasty"),
                NameRu = m.RequiredString("name_ru"),
                Founder = m["founder"].AsString(),
                ParentHouse = m["parent_house"].AsString(),
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        public TitleRecord? ReadTitle(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = RequiredId(m);
            var names = new List<EraName>();
            foreach (var pair in m.EraMap("names_by_era"))
            {
                MapReader? n = pair.Value.AsMap();
                if (n == null)
                {
                    continue;
                }

                names.Add(new EraName { Era = pair.Key, Ru = n.RequiredString("ru"), Period = ReadLocalized(n["period"]) });
                n.Finish();
            }

            var record = new TitleRecord
            {
                Id = id,
                Rank = m.Required("rank", n => n.AsEnum(
                    ("barony", TitleRank.Barony),
                    ("county", TitleRank.County),
                    ("duchy", TitleRank.Duchy),
                    ("kingdom", TitleRank.Kingdom),
                    ("empire", TitleRank.Empire)), TitleRank.Duchy),
                NamesByEra = names,
                StyleRu = m["style_ru"].AsString(),
                Exists = ReadEraBools(m, "exists"),
                DejureParent = ReadEraRefs(m, "dejure_parent"),
                Capital = m["capital"].AsString(),
                HolderHistory = m["holder_history"].AsList(item =>
                {
                    MapReader? h = item.AsMap();
                    if (h == null)
                    {
                        return null;
                    }

                    var tenure = new TitleTenure
                    {
                        Holder = h.RequiredString("holder"),
                        From = h["from"].AsEdtf(),
                        To = h["to"].AsEdtf(),
                        Reliability = ReadReliability(h["reliability"]),
                        CoRuler = h["co_ruler"].AsBool() ?? false,
                    };
                    h.Finish();
                    return tenure;
                }),
                GameConstruct = m["game_construct"].AsBool() ?? false,
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        public CountyRecord? ReadCounty(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = RequiredId(m);
            CountyCenter? center = null;
            MapReader? c = m["center"].AsMap();
            if (c != null)
            {
                center = new CountyCenter
                {
                    Place = c["place"].AsString(),
                    LonLat = ReadLonLat(c["lonlat"]),
                    ToleranceKm = c["tolerance_km"].AsFx(),
                    Src = c["src"].AsString(),
                };
                c.Finish();
            }

            var ruPeriod = new List<LocalizedText>();
            foreach (var pair in m.EraMap("ru_period"))
            {
                string? text = pair.Value.AsString();
                if (text != null)
                {
                    ruPeriod.Add(new LocalizedText(pair.Key, text));
                }
            }

            var units = new List<EraValue<string>>();
            foreach (var pair in m.EraMap("unit"))
            {
                string? text = pair.Value.AsString();
                if (text != null)
                {
                    units.Add(new EraValue<string>(pair.Key, text));
                }
            }

            var record = new CountyRecord
            {
                Id = id,
                Names = ReadPlaceNames(m["names"]),
                RuPeriod = ruPeriod,
                Unit = units,
                Center = center,
                Terrain = m["terrain"].AsString(),
                DensityClass = m["density_class"].AsString(),
                AreaKm2Geodesic = m["area_km2_geodesic"].AsFx(),
                DejureParent = ReadEraRefs(m, "dejure_parent"),
                Coast = ReadEraBools(m, "coast"),
                Rivers = m["rivers"].AsList(item =>
                {
                    MapReader? r = item.AsMap();
                    if (r == null)
                    {
                        return null;
                    }

                    var link = new RiverLink { River = r.RequiredString("river"), Class = r.RequiredString("class") };
                    r.Finish();
                    return link;
                }),
                HolySiteOf = m["holy_site_of"].AsStringList(),
                WikidataQid = m["wikidata_qid"].AsString(),
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            if (record.Names.Count == 0)
            {
                m["names"].Error(LoadCodes.Required, "a county needs at least one name");
            }

            m.Finish();
            return record;
        }

        public PlaceRecord? ReadPlace(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var record = new PlaceRecord
            {
                Id = RequiredId(m),
                Type = m.Required("type", n => n.AsEnum(
                    ("settlement", PlaceType.Settlement),
                    ("monastery", PlaceType.Monastery),
                    ("burh", PlaceType.Burh),
                    ("longphort", PlaceType.Longphort),
                    ("battle_site", PlaceType.BattleSite),
                    ("council_site", PlaceType.CouncilSite),
                    ("holy_site", PlaceType.HolySite)), PlaceType.Settlement),
                Names = ReadPlaceNames(m["names"]),
                County = m["county"].AsString(),
                LocationReliability = ReadReliability(m["location_reliability"]),
                LonLat = ReadLonLat(m["lonlat"]),
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        public AssignmentRecord? ReadAssignment(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string county = m.RequiredString("county");
            if (county.Length != 0)
            {
                m.Label(county);
            }

            var record = new AssignmentRecord
            {
                Id = "asg." + _manifest.Era + "." + county,
                Era = _manifest.Era,
                County = county,
                Holder = m["holder"].AsString(),
                HeldByLiege = m["held_by_liege"].AsBool() ?? false,
                Unorganized = m["unorganized"].AsBool() ?? false,
                Liege = m["liege"].AsString(),
                Autonomy = m["autonomy"].AsEnum(("ordinary", VassalAutonomyKind.Ordinary), ("wide", VassalAutonomyKind.Wide), ("free", VassalAutonomyKind.Free)),
                DejureDuchy = m["dejure_duchy"].AsString(),
                Culture = m["culture"].AsString(),
                Faith = m["faith"].AsString(),
                Holdings = m["holdings"].AsValueList(n => n.AsEnum(("castle", HoldingType.Castle), ("town", HoldingType.Town), ("temple", HoldingType.Temple))),
                BorderDecision = m["border_decision"].AsString(),
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }
        // ------------------------------------------------------------------ shared person pieces

        private static CharacterNames ReadCharacterNames(MapReader m)
        {
            MapReader? nm = m["names"].AsMap();
            if (nm == null)
            {
                m.Ctx.Bag.Error(LoadCodes.Required, "required field 'names' is missing", m.Ctx.File, m.Line, m.Path + ".names");
                return new CharacterNames();
            }

            var names = new CharacterNames
            {
                Period = ReadLocalized(nm["period"]),
                Ru = nm.RequiredString("ru"),
                RegnalRu = nm["regnal_ru"].AsString(),
                En = nm["en"].AsString(),
                Epithet = nm["epithet"].AsString(),
            };
            nm.Finish();
            return names;
        }

        private static Sex ReadSex(MapReader m) => m.Required("sex", n => n.AsEnum(("m", Sex.Male), ("f", Sex.Female)), Sex.Male);

        private static IReadOnlyList<TraitBasis> ReadTraitBasis(MapReader m) => m["trait_basis"].AsList(item =>
        {
            MapReader? t = item.AsMap();
            if (t == null)
            {
                return null;
            }

            var basis = new TraitBasis
            {
                Trait = t.RequiredString("trait"),
                Depth = t["depth"].AsInt() ?? 1,
                Src = t.RequiredString("src"),
                Locus = ReadLocus(t),
                Note = t["note"].AsString(),
            };
            t.Finish();
            return basis;
        });

        private static ClergyInfo? ReadClergy(YNode node)
        {
            MapReader? c = node.AsMap();
            if (c == null)
            {
                return null;
            }

            var info = new ClergyInfo
            {
                Order = c.Required("order", n => n.AsEnum(("deacon", ClericalOrder.Deacon), ("priest", ClericalOrder.Priest), ("bishop", ClericalOrder.Bishop)), ClericalOrder.Priest),
                Rite = c.Required("rite", n => n.AsEnum(("latin", ClericalRite.Latin), ("greek", ClericalRite.Greek)), ClericalRite.Latin),
                Ordained = c["ordained"].AsEdtf(),
                ChildrenException = c["children_exception"].AsBool() ?? false,
                Note = c["note"].AsString(),
            };
            c.Finish();
            return info;
        }

        // ------------------------------------------------------------------ births & arrivals, name pools, migrations

        public BirthArrivalRecord? ReadBirthArrival(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = RequiredId(m);
            BirthArrivalKind kind = m.Required("kind", n => n.AsEnum(("birth", BirthArrivalKind.Birth), ("arrival", BirthArrivalKind.Arrival)), BirthArrivalKind.Birth);
            ArrivalHost? host = null;
            MapReader? h = m["arrives_with"].AsMap();
            if (h != null)
            {
                host = new ArrivalHost
                {
                    HostRu = h.RequiredString("host_ru"),
                    Chain = h["chain"].AsString(),
                    Companions = h["companions"].AsStringList(),
                };
                h.Finish();
            }

            var record = new BirthArrivalRecord
            {
                Id = id,
                Kind = kind,
                Names = ReadCharacterNames(m),
                CodexEpithets = m["codex_epithets"].AsStringList(),
                HistoricalNameOverride = m["historical_name_override"].AsBool() ?? false,
                Sex = ReadSex(m),
                BirthWindow = ReadHistDate(m["birth_window"]),
                Birth = ReadHistDate(m["birth"]),
                Death = ReadHistDate(m["death"]),
                Father = m["father"].AsString(),
                Mother = m["mother"].AsString(),
                House = m["house"].AsString(),
                Dynasty = m["dynasty"].AsString(),
                Culture = m["culture"].AsString(),
                Faith = m["faith"].AsString(),
                FirstMention = m["first_mention"].AsEdtf(),
                Appears = m["appears"].AsEdtf(),
                Role = m["role"].AsEnum(
                    ("ruler", ArrivalRole.Ruler),
                    ("war_leader", ArrivalRole.WarLeader),
                    ("noble", ArrivalRole.Noble),
                    ("thegn", ArrivalRole.Thegn),
                    ("bishop", ArrivalRole.Bishop),
                    ("abbot", ArrivalRole.Abbot),
                    ("cleric", ArrivalRole.Cleric),
                    ("scholar", ArrivalRole.Scholar),
                    ("consort", ArrivalRole.Consort)),
                RoleRu = m["role_ru"].AsString(),
                ArrivesWith = host,
                Location = m["location"].AsString(),
                ConditionRu = m["condition_ru"].AsString(),
                Clergy = ReadClergy(m["clergy"]),
                Significance = ReadSignificance(m["significance"]),
                TraitBasis = ReadTraitBasis(m),
                Reliability = m.Required("reliability", ReadReliability, Reliability.C),
                IsAssumption = m["is_assumption"].AsBool() ?? false,
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };

            // Kind-specific shape (12 §1.5.3 births: parents + window; §1.5.4 arrivals: first mention + role).
            if (kind == BirthArrivalKind.Birth)
            {
                RequireFor(m, "birth_window", "a historical birth needs birth_window (EDTF window of the birth)");
                RequireFor(m, "father", "a historical birth needs both historical parents (father)");
                RequireFor(m, "mother", "a historical birth needs both historical parents (mother)");
                ForbidFor(m, "birth", "a historical birth uses birth_window, not birth");
                ForbidFor(m, "first_mention", "first_mention belongs to arrivals");
                ForbidFor(m, "appears", "appears belongs to arrivals");
                ForbidFor(m, "role", "role belongs to arrivals");
                ForbidFor(m, "role_ru", "role_ru belongs to arrivals");
                ForbidFor(m, "arrives_with", "arrives_with belongs to arrivals");
            }
            else
            {
                RequireFor(m, "birth", "an arrival needs birth (use \"XXXX\" when unknown; VAL-C23 checks the age at appearance)");
                RequireFor(m, "first_mention", "an arrival needs first_mention (year of the first mention in the sources)");
                RequireFor(m, "role", "an arrival needs its role from the source (12 §1.5.4)");
                ForbidFor(m, "birth_window", "an arrival is not born in play: use birth (XXXX when unknown)");
                if (record.Appears != null && record.FirstMention != null && record.Appears.Earliest != null && record.FirstMention.Latest != null
                    && record.Appears.Earliest.Value > record.FirstMention.Latest.Value)
                {
                    m["appears"].Error(LoadCodes.BadValue, "appears (" + record.Appears + ") is later than first_mention (" + record.FirstMention + "); drop appears");
                }
            }

            m.Finish();
            return record;
        }

        private static void RequireFor(MapReader m, string key, string message)
        {
            if (!m.Has(key))
            {
                m.Ctx.Bag.Error(LoadCodes.Required, message, m.Ctx.File, m.Line, m.Path + "." + key);
            }
        }

        private static void ForbidFor(MapReader m, string key, string message)
        {
            YNode n = m[key];
            if (!n.IsNull)
            {
                n.Error(LoadCodes.BadValue, message);
            }
        }

        public static NameRecord? ReadName(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string period = m.RequiredString("name_period");
            if (period.Length != 0)
            {
                m.Label(period);
            }

            int first = m.Required("first_attested", n => n.AsInt(), 0);
            int last = m.Required("last_attested", n => n.AsInt(), 0);
            var record = new NameRecord
            {
                NamePeriod = period,
                NameRu = m.RequiredString("name_ru"),
                Sex = ReadSex(m),
                Culture = m.RequiredString("culture"),
                FirstAttested = first,
                LastAttested = last,
                FrequencyBand = m.Required("frequency_band", n => n.AsEnum(("high", FrequencyBand.High), ("mid", FrequencyBand.Mid), ("low", FrequencyBand.Low)), FrequencyBand.Low),
                RoyalOnly = m["royal_only"].AsBool() ?? false,
                Src = ReadSourceRefs(m["src"]),
                Note = m["note"].AsString(),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            if (record.Src.Count == 0)
            {
                m.Ctx.Bag.Error(LoadCodes.Required, "a pool name needs at least one source in src (12 §1.5.1)", m.Ctx.File, m.Line, m.Path + ".src");
            }

            if (first > last)
            {
                m["last_attested"].Error(LoadCodes.BadValue, "last_attested (" + last.ToString(System.Globalization.CultureInfo.InvariantCulture) + ") is before first_attested (" + first.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
            }

            if (first < 1 || last > 9999)
            {
                m["first_attested"].Error(LoadCodes.BadValue, "attestation years must lie in 1..9999");
            }

            m.Finish();
            return record;
        }

        public static IdMigration? ReadIdMigration(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string from = m.RequiredString("from");
            if (from.Length != 0)
            {
                m.Label(from);
            }

            var record = new IdMigration
            {
                From = from,
                To = m["to"].AsString(),
                Since = m["since"].AsString(),
                NoteRu = m.RequiredString("note_ru"),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        public static AdjacencyRecord? ReadAdjacency(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string county = m.RequiredString("county");
            if (county.Length != 0)
            {
                m.Label(county);
            }

            var record = new AdjacencyRecord
            {
                Id = "adj." + county,
                County = county,
                Land = m["land"].AsList(ReadLandLink),
                Sea = m["sea"].AsList(ReadSeaLink),
                Claims = ReadClaims(m),
                Review = ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        private static LandLink? ReadLandLink(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var link = new LandLink
            {
                To = m.RequiredString("to"),
                Cost = m.Required("cost", n => n.AsEnum(("open", LandCostClass.Open), ("broken", LandCostClass.Broken), ("rough", LandCostClass.Rough)), LandCostClass.Open),
                Road = m["road"].AsBool() ?? false,
                River = m["river"].AsString(),
                Note = m["note"].AsString(),
                Line = m.Line,
            };
            if (link.River != null && link.River.Trim().Length == 0)
            {
                m["river"].Error(LoadCodes.BadValue, "river must name a river or be omitted");
            }

            m.Finish();
            return link;
        }

        private static SeaLink? ReadSeaLink(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            var link = new SeaLink
            {
                To = m.RequiredString("to"),
                Crossing = m.Required("crossing", n => n.AsEnum(("strait", SeaCrossingType.Strait), ("short_sea", SeaCrossingType.ShortSea), ("open_sea", SeaCrossingType.OpenSea)), SeaCrossingType.ShortSea),
                Note = m["note"].AsString(),
                Line = m.Line,
            };
            m.Finish();
            return link;
        }
    }
}
