using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Tools.Export;

/// <summary>A placeholder map point for a place or a county without a centre place (see data/place-lonlat.csv).</summary>
/// <param name="Lon">Longitude, degrees east.</param>
/// <param name="Lat">Latitude, degrees north.</param>
/// <param name="Kind"><c>place</c> (modern position of the same place) or <c>anchor</c> (middle of a region, not a settlement).</param>
/// <param name="Note">Short Russian note.</param>
public sealed record MapPoint(Fx Lon, Fx Lat, string Kind, string Note);

/// <summary>Options of one export run.</summary>
public sealed class ExportOptions
{
    /// <summary>World seed (as in mk-sim).</summary>
    public ulong Seed { get; set; } = 42;

    /// <summary>Simulated years, 1..50.</summary>
    public int Years { get; set; } = 10;

    /// <summary>
    /// Demography tables (<c>balance/demography.yaml</c>); null runs without the life cycle (births, deaths and
    /// succession off), as <c>mk-sim --life none</c>.
    /// </summary>
    public DemographyTables? Demography { get; set; }

    /// <summary>History mode of the life cycle: <c>chronicle</c> (default), <c>free</c> or <c>off</c> (12 §1.6.2).</summary>
    public string LifeMode { get; set; } = "chronicle";

    /// <summary>Option «исторические смерти» of the «Летопись» mode (12 §1.6.3); on by default in the export so the chronicle shows attested deaths.</summary>
    public bool HistoricalDeaths { get; set; } = true;

    /// <summary>Placeholder coordinates by place ID or county ID (data/place-lonlat.csv); content lonlat wins.</summary>
    public IReadOnlyDictionary<string, MapPoint> MapPoints { get; set; } = new Dictionary<string, MapPoint>(StringComparer.Ordinal);
}

/// <summary>
/// Builds the JSON snapshot of the web prototype (docs/prototype): the day-0 world of a content pack, simulated for
/// N years with the same code path as mk-sim (WorldLoader → Simulation.Tick), plus the historical records (names,
/// claims with sources) that the simulation does not carry. The output is a pure function of
/// (content, balance, seed, years, placeholder coordinates): lists are written in content or slot order, dictionaries
/// are used for lookups only, numbers are fixed-point decimal strings.
/// </summary>
public static class SnapshotExporter
{
    /// <summary>Snapshot format identifier.</summary>
    public const string Schema = "mk.export.snapshot/2";

    // Map projection of docs/design-system/_build/bi_map.txt (Natural Earth 1:50m, viewBox 0 0 760 885):
    // x = (lon − Lon0) · Kx, y = (Lat0 − lat) · Ky — an equirectangular projection with cos(≈54.7°) shrink of
    // longitude. Fitted to the extreme points of the coastline path and to the design-system MapLabels preview
    // (York 541/483, Tamworth 509/606, Thetford 640/626) within 4 px.
    private static readonly Fx Lon0 = Fx.Parse("-11.35");
    private static readonly Fx Lat0 = Fx.Parse("59.25");
    private static readonly Fx Kx = Fx.Parse("52.6");
    private static readonly Fx Ky = Fx.Parse("91.0");

    private static readonly string[] TierNames = { "none", "county", "duchy", "kingdom", "empire" };

    // Realm colour tokens of docs/design-system/tokens.css (realm-*). Only these five exist; other realms get a
    // generated colour in the prototype (design system: "державные цвета генерируются"). kgd.picts uses the token
    // named "alba" only as a colour; the name «Альба» is not used for 867.
    private static readonly string[][] RealmTokens =
    {
        new[] { "kgd.wessex", "realm-wessex" },
        new[] { "kgd.mercia", "realm-mercia" },
        new[] { "kgd.northumbria", "realm-northumbria" },
        new[] { "kgd.east_anglia", "realm-east-anglia" },
        new[] { "kgd.picts", "realm-alba" },
    };

    /// <summary>Parses data/place-lonlat.csv (<c>key,lon,lat,kind,note</c>; <c>#</c> comments).</summary>
    public static Dictionary<string, MapPoint> ParseMapPoints(string csv)
    {
        var result = new Dictionary<string, MapPoint>(StringComparer.Ordinal);
        foreach (string raw in csv.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] p = line.Split(',', 5);
            if (p.Length < 4)
            {
                throw new FormatException("place-lonlat: bad line '" + line + "'");
            }

            result[p[0]] = new MapPoint(Fx.Parse(p[1]), Fx.Parse(p[2]), p[3], p.Length > 4 ? p[4] : string.Empty);
        }

        return result;
    }

    /// <summary>Projects lon/lat to the 760 × 885 map view.</summary>
    public static (Fx X, Fx Y) Project(Fx lon, Fx lat) => ((lon - Lon0) * Kx, (Lat0 - lat) * Ky);

    /// <summary>Runs the pack for <see cref="ExportOptions.Years"/> years and returns the snapshot JSON.</summary>
    public static string Export(LoadResult load, BalanceTables balance, StartRules start, ExportOptions options)
    {
        if (load.Pack == null || load.HasErrors)
        {
            throw new InvalidOperationException("content pack has blocking errors");
        }

        if (options.Years < 1 || options.Years > 50)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "years must be 1..50");
        }

        ContentPack pack = load.Pack;
        LoadedWorld lw = WorldLoader.Build(load, balance, start, new WorldLoadOptions { Seed = options.Seed });
        World w = lw.World;
        ulong day0Hash = w.ComputeHash();
        GameDate startDate = w.Date;
        var ctx = new Ctx(pack, load.Sources, lw, balance);
        List<RealmRec> realms0 = CaptureRealms(ctx);
        Dictionary<string, StartState> start0 = CaptureStart(ctx);
        var day0Control = new (CharacterId Holder, CharacterId Top, TitleId TopTitle)[w.Counties.SlotCount];
        foreach (CountyId c in w.Counties)
        {
            day0Control[c.Index] = ControlOf(w, c);
        }


        // Day-0 county development (before growth) for the "development fields".
        var devStart = new int[w.Counties.SlotCount];
        foreach (CountyId c in w.Counties)
        {
            devStart[c.Index] = w.Counties.Get(c).Development;
        }

        // ---- simulation: monthly samples, as mk-sim (sample on every 1st after the monthly pulse) ----
        LifeSettings? life = options.Demography == null
            ? null
            : new LifeSettings(
                options.Demography,
                new LifeOptions
                {
                    Mode = options.LifeMode == "free" ? HistoryMode.Free : options.LifeMode == "off" ? HistoryMode.Off : HistoryMode.Chronicle,
                    HistoricalDeaths = options.HistoricalDeaths,
                },
                lw.Life);
        var sim = new Simulation(w, balance, life);
        GameDate end = GameDate.FromYmd(startDate.Year + options.Years, 1, 1);
        var dates = new List<GameDate>();
        var series = new List<Series>();
        var seriesBySlot = new Dictionary<int, Series>();
        var control = new List<ControlChange>();
        var rulerChanges = new List<RulerChange>();
        var lastRuler = new Dictionary<int, (CharacterId Liege, TitleId Title, string Tier)>();
        foreach (CharacterId r in w.Rulers)
        {
            lastRuler[r.Index] = (w.Characters.Get(r).Liege, w.Characters.Get(r).PrimaryTitle, TierNames[(int)w.TopTier(r)]);
        }

        var lastControl = new (CharacterId Holder, CharacterId Top, TitleId TopTitle)[w.Counties.SlotCount];
        foreach (CountyId c in w.Counties)
        {
            lastControl[c.Index] = ControlOf(w, c);
        }

        Sample(w, sim, dates, series, seriesBySlot, false);
        while (w.Date < end)
        {
            sim.Tick();
            if (w.Date.Day == 1)
            {
                Sample(w, sim, dates, series, seriesBySlot, true);
                foreach (CharacterId r in w.Rulers)
                {
                    var now = (w.Characters.Get(r).Liege, w.Characters.Get(r).PrimaryTitle, TierNames[(int)w.TopTier(r)]);
                    if (!lastRuler.TryGetValue(r.Index, out var before) || before != now)
                    {
                        rulerChanges.Add(new RulerChange(w.Date, r, now.Item1, now.Item2, now.Item3));
                        lastRuler[r.Index] = now;
                    }
                }

                foreach (CountyId c in w.Counties)
                {
                    var now = ControlOf(w, c);
                    if (now != lastControl[c.Index])
                    {
                        control.Add(new ControlChange(w.Date, c, now.Holder, now.Top, now.TopTitle));
                        lastControl[c.Index] = now;
                    }
                }
            }
        }

        ulong finalHash = w.ComputeHash();
        ctx.IndexHandles();

        using var j = new Json();
        j.Obj();
        WriteMeta(j, pack, options, startDate, w.Date, day0Hash, finalHash, life != null);
        WriteSources(j, ctx);
        WriteTitles(j, ctx);
        WriteRealms(j, realms0);
        WriteRulerChanges(j, ctx, rulerChanges);
        WriteCounties(j, ctx, options, devStart, day0Control);
        WriteCountyControl(j, ctx, control);
        WriteCharacters(j, ctx, startDate, w.Date, start0);
        WriteBorn(j, ctx);
        WriteDynasties(j, ctx);
        WriteTimeline(j, ctx, dates, series);
        HashSet<string> covered = WriteLifeEvents(j, ctx, sim.Life);
        WriteEvents(j, ctx, startDate, w.Date, covered);
        j.End();
        return j.Finish();
    }

    // ------------------------------------------------------------------------------------------ context

    private sealed class Ctx
    {
        public Ctx(ContentPack pack, SourceRegistry sources, LoadedWorld lw, BalanceTables balance)
        {
            Pack = pack;
            Sources = sources;
            Lw = lw;
            Balance = balance;
            World w = lw.World;
            CountyIds = new string[w.Counties.SlotCount];
            foreach (CountyRecord c in pack.Counties)
            {
                CountyId id = lw.County(c.Id);
                if (!id.IsNone)
                {
                    CountyIds[id.Index] = c.Id;
                }
            }

            foreach (CharacterRecord c in pack.Characters)
            {
                CharById[c.Id] = c;
                _idByKey[Fnv1a64.Hash(c.Id)] = c.Id;
            }

            // Historical births and arrivals (births_arrivals.yaml) enter play later under their content key.
            foreach (BirthArrivalRecord b in pack.BirthsArrivals)
            {
                BaById[b.Id] = b;
                _idByKey[Fnv1a64.Hash(b.Id)] = b.Id;
            }

            foreach (PlaceRecord p in pack.Places)
            {
                PlaceById[p.Id] = p;
            }

            foreach (TitleRecord t in pack.Titles)
            {
                TitleById[t.Id] = t;
            }

            foreach (CountyRecord c in pack.Counties)
            {
                CountyById[c.Id] = c;
            }
        }

        public ContentPack Pack { get; }

        public SourceRegistry Sources { get; }

        public LoadedWorld Lw { get; }

        public World W => Lw.World;

        public BalanceTables Balance { get; }

        public string[] CountyIds { get; }

        public Dictionary<string, CharacterRecord> CharById { get; } = new(StringComparer.Ordinal);

        /// <summary>Historical births and arrivals of the pack by content ID.</summary>
        public Dictionary<string, BirthArrivalRecord> BaById { get; } = new(StringComparer.Ordinal);

        /// <summary>Claims of a character or birth/arrival record by content ID (empty when none).</summary>
        public IReadOnlyList<Claim> ClaimsOf(string cid) =>
            CharById.TryGetValue(cid, out CharacterRecord? c) ? c.Claims
            : BaById.TryGetValue(cid, out BirthArrivalRecord? b) ? b.Claims : Array.Empty<Claim>();

        public Dictionary<string, PlaceRecord> PlaceById { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, TitleRecord> TitleById { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, CountyRecord> CountyById { get; } = new(StringComparer.Ordinal);

        /// <summary>Sources referenced by any written claim, in first-use order (sorted before writing).</summary>
        public List<string> UsedSources { get; } = new();

        public HashSet<string> UsedSourceSet { get; } = new(StringComparer.Ordinal);

        /// <summary>Content ID of a character; "gen.N" (N = slot) for a character born in play without a record.</summary>
        public string Cid(CharacterId id)
        {
            if (id.IsNone || !W.Characters.Contains(id))
            {
                return string.Empty;
            }

            ref CharacterRow row = ref W.Characters.Get(id);
            if (row.ContentKey != 0)
            {
                if (_idByKey.TryGetValue(row.ContentKey, out string? cid))
                {
                    return cid;
                }
            }

            return "gen." + id.Index.ToString(CultureInfo.InvariantCulture);
        }

        public string? CidOrNull(CharacterId id) => id.IsNone ? null : Cid(id);

        /// <summary>Handle of a character record: day-0 character or a historical birth / arrival that entered play.</summary>
        public CharacterId Handle(string contentId)
        {
            CharacterId h = Lw.Character(contentId);
            if (!h.IsNone)
            {
                return h;
            }

            return _handleByKey.TryGetValue(Fnv1a64.Hash(contentId), out CharacterId g) ? g : CharacterId.None;
        }

        /// <summary>Indexes characters by content key after the run (lookup only).</summary>
        public void IndexHandles()
        {
            foreach (CharacterId id in W.Characters)
            {
                ulong key = W.Characters.Get(id).ContentKey;
                if (key != 0)
                {
                    _handleByKey[key] = id;
                }
            }
        }

        /// <summary>Russian display name of a character (record name or given name from the name table).</summary>
        public string NameOf(CharacterId id)
        {
            string cid = Cid(id);
            if (CharById.TryGetValue(cid, out CharacterRecord? rec))
            {
                return rec.Names.Ru;
            }

            if (BaById.TryGetValue(cid, out BirthArrivalRecord? ba))
            {
                return ba.Names.Ru;
            }

            return Lw.Name(id);
        }

        private readonly Dictionary<ulong, string> _idByKey = new();
        private readonly Dictionary<ulong, CharacterId> _handleByKey = new();

        public string? TidOrNull(TitleId id) => id.IsNone ? null : Lw.ContentId(id);

        public string DynastyIdOf(DynastyId d)
        {
            foreach (DynastyRecord r in Pack.Dynasties)
            {
                if (Lw.Dynasty(r.Id) == d)
                {
                    return r.Id;
                }
            }

            return string.Empty;
        }

        public string HouseIdOf(HouseId h)
        {
            foreach (HouseRecord r in Pack.Houses)
            {
                if (Lw.House(r.Id) == h)
                {
                    return r.Id;
                }
            }

            return string.Empty;
        }

        public void UseSource(string src)
        {
            if (UsedSourceSet.Add(src))
            {
                UsedSources.Add(src);
            }
        }

        public CharacterId Top(CharacterId c)
        {
            int guard = W.Characters.Count + 1;
            while (!c.IsNone && guard-- > 0)
            {
                CharacterId up = W.Characters.Get(c).Liege;
                if (up.IsNone)
                {
                    return c;
                }

                c = up;
            }

            return c;
        }
    }

    private sealed class Series
    {
        public Series(CharacterId ruler, int firstSample)
        {
            Ruler = ruler;
            First = firstSample;
        }

        public CharacterId Ruler { get; }

        public int First { get; }

        public List<Fx> Gold { get; } = new();

        public List<Fx> Prestige { get; } = new();

        public List<Fx> Piety { get; } = new();

        public List<RealmLedger?> Ledger { get; } = new();
    }

    private static void Sample(World w, Simulation sim, List<GameDate> dates, List<Series> series, Dictionary<int, Series> bySlot, bool hasLedger)
    {
        int index = dates.Count;
        dates.Add(w.Date);
        foreach (CharacterId id in w.Rulers)
        {
            if (!bySlot.TryGetValue(id.Index, out Series? s) || s.Ruler != id)
            {
                s = new Series(id, index);
                bySlot[id.Index] = s;
                series.Add(s);
            }

            ref RulerRow r = ref w.Rulers.Get(id);
            s.Gold.Add(r.Gold);
            s.Prestige.Add(r.Prestige);
            s.Piety.Add(r.Piety);
            s.Ledger.Add(hasLedger && sim.Economy.TryGetLedger(id, out RealmLedger l) ? l : null);
        }
    }

    // ------------------------------------------------------------------------------------------ sections

    private static void WriteMeta(Json j, ContentPack pack, ExportOptions o, GameDate start, GameDate end, ulong day0, ulong final, bool life)
    {
        j.Obj("meta");
        j.Str("schema", Schema);
        j.Str("generator", "tools/mk-export");
        j.Str("pack", pack.Manifest.Id);
        j.Str("pack_name_ru", pack.Manifest.NameRu);
        j.Str("pack_version", pack.Manifest.Version);
        j.Str("era", pack.Manifest.Era);
        j.Str("start_date", start.ToString());
        j.Str("end_date", end.ToString());
        j.Int("seed", (long)o.Seed);
        j.Int("years", o.Years);
        j.Obj("life");
        j.Bool("enabled", life);
        j.Str("mode", life ? o.LifeMode : "none");
        j.Bool("historical_deaths", life && o.LifeMode == "chronicle" && o.HistoricalDeaths);
        j.End();
        j.Str("hash_day0", "0x" + day0.ToString("X16", CultureInfo.InvariantCulture));
        j.Str("hash_final", "0x" + final.ToString("X16", CultureInfo.InvariantCulture));
        j.Str("note_ru", "Снимок для веб-прототипа. Исторические поля — из content/ (ai_draft, требуют проверки историком); "
            + "навыки, казна, Обжитость — игровые значения balance/ и симуляции [ИГРА]; координаты центров — временные (tools/mk-export/data/place-lonlat.csv).");
        j.Obj("projection");
        j.Arr("view_box");
        j.Int(0);
        j.Int(0);
        j.Int(760);
        j.Int(885);
        j.EndArr();
        j.Num("lon0", Lon0);
        j.Num("lat0", Lat0);
        j.Num("kx", Kx);
        j.Num("ky", Ky);
        j.Str("formula", "x = (lon - lon0) * kx; y = (lat0 - lat) * ky");
        j.End();
        j.End();
    }

    private static void WriteSources(Json j, Ctx ctx)
    {
        // Every claim of the pack may be shown; register all sources referenced by the pack in a stable order.
        foreach (CharacterRecord c in ctx.Pack.Characters)
        {
            UseClaimSources(ctx, c.Claims);
            foreach (TraitBasis t in c.TraitBasis)
            {
                ctx.UseSource(t.Src);
            }
        }

        foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
        {
            UseClaimSources(ctx, b.Claims);
        }

        foreach (DynastyRecord d in ctx.Pack.Dynasties)
        {
            UseClaimSources(ctx, d.Claims);
        }

        foreach (TitleRecord t in ctx.Pack.Titles)
        {
            UseClaimSources(ctx, t.Claims);
        }

        foreach (CountyRecord c in ctx.Pack.Counties)
        {
            UseClaimSources(ctx, c.Claims);
        }

        foreach (AssignmentRecord a in ctx.Pack.Assignments)
        {
            UseClaimSources(ctx, a.Claims);
        }

        var ids = new List<string>(ctx.UsedSources);
        ids.Sort(StringComparer.Ordinal);
        j.Arr("sources");
        foreach (string id in ids)
        {
            SourceRecord? s = ctx.Sources.Find(id);
            j.Obj();
            j.Str("id", id);
            j.Str("title_ru", s?.TitleRu ?? id);
            j.Str("title_orig", s?.TitleOrig);
            j.Str("class", s == null ? null : string.Join("/", s.Classes));
            j.Str("composed", s?.Composed);
            j.Str("bias_ru", s?.BiasRu);
            j.End();
        }

        j.EndArr();
    }

    private static void UseClaimSources(Ctx ctx, IReadOnlyList<Claim> claims)
    {
        foreach (Claim cl in claims)
        {
            foreach (SourceRef s in cl.Sources)
            {
                ctx.UseSource(s.Src);
            }
        }
    }

    private static void WriteTitles(Json j, Ctx ctx)
    {
        string era = ctx.Pack.Manifest.Era;
        j.Arr("titles");
        foreach (TitleRecord t in ctx.Pack.Titles)
        {
            TitleId tid = ctx.Lw.Title(t.Id);
            j.Obj();
            j.Str("id", t.Id);
            j.Str("rank", t.Rank.ToString().ToLowerInvariant());
            EraName? n = EraNameOf(t, era);
            j.Str("name_ru", n?.Ru ?? t.Id);
            WritePeriod(j, "name_period", n?.Period);
            j.Str("style_ru", t.StyleRu);
            j.Bool("exists", EraBool(t.Exists, era));
            j.Bool("game_construct", t.GameConstruct);
            j.Str("dejure_parent", EraStr(t.DejureParent, era));
            j.Str("capital", t.Capital);
            j.Str("holder", tid.IsNone ? null : ctx.CidOrNull(ctx.W.Titles.Get(tid).Holder));
            j.Str("color_token", ColorToken(t.Id));
            j.Arr("holder_history");
            foreach (TitleTenure h in t.HolderHistory)
            {
                j.Obj();
                j.Str("holder", h.Holder);
                j.Str("from", h.From?.Normalized);
                j.Str("to", h.To?.Normalized);
                j.Str("reliability", h.Reliability?.ToString());
                j.End();
            }

            j.EndArr();
            WriteClaims(j, ctx, t.Claims);
            j.End();
        }

        j.EndArr();
    }

    private sealed record RealmRec(string Ruler, string Title, string TitleName, string Tier, string? Color, int Domain, int Realm, List<string> Vassals);

    private sealed record StartState(bool Alive, string? Liege, string? PrimaryTitle, string TopTier, List<string> Titles);

    /// <summary>Independent realms of the day-0 world (the start screen and the map legend of the prototype).</summary>
    private static List<RealmRec> CaptureRealms(Ctx ctx)
    {
        World w = ctx.W;
        var domain = new int[w.Characters.SlotCount];
        var realm = new int[w.Characters.SlotCount];
        foreach (CountyId c in w.Counties)
        {
            CharacterId h = w.Titles.Get(w.Counties.Get(c).Title).Holder;
            if (h.IsNone)
            {
                continue;
            }

            domain[h.Index]++;
            int guard = w.Characters.Count + 1;
            while (!h.IsNone && guard-- > 0)
            {
                realm[h.Index]++;
                h = w.Characters.Get(h).Liege;
            }
        }

        var list = new List<RealmRec>();
        foreach (CharacterId id in w.Rulers)
        {
            ref CharacterRow ch = ref w.Characters.Get(id);
            if (!ch.Liege.IsNone || ch.PrimaryTitle.IsNone)
            {
                continue;
            }

            string title = ctx.Lw.ContentId(ch.PrimaryTitle);
            var vassals = new List<string>();
            foreach (CharacterId v in w.Rulers)
            {
                if (w.Characters.Get(v).Liege == id)
                {
                    vassals.Add(ctx.Cid(v));
                }
            }

            list.Add(new RealmRec(ctx.Cid(id), title, ctx.Lw.Name(ch.PrimaryTitle), TierNames[(int)w.TopTier(id)], ColorToken(title), domain[id.Index], realm[id.Index], vassals));
        }

        return list;
    }

    /// <summary>Day-0 state of every record that is in the world at the start (the end state is in <c>sim</c>).</summary>
    private static Dictionary<string, StartState> CaptureStart(Ctx ctx)
    {
        World w = ctx.W;
        var map = new Dictionary<string, StartState>(StringComparer.Ordinal);
        foreach (CharacterRecord c in ctx.Pack.Characters)
        {
            CharacterId id = ctx.Handle(c.Id);
            if (id.IsNone || !w.Characters.Contains(id))
            {
                continue;
            }

            ref CharacterRow ch = ref w.Characters.Get(id);
            var titles = new List<string>();
            for (int tier = (int)TitleTier.Empire; tier >= (int)TitleTier.County; tier--)
            {
                foreach (TitleId t in w.Titles)
                {
                    ref TitleRow tr = ref w.Titles.Get(t);
                    if (tr.Holder == id && (int)tr.Tier == tier)
                    {
                        titles.Add(ctx.Lw.ContentId(t));
                    }
                }
            }

            map[c.Id] = new StartState(ch.IsAlive, ctx.CidOrNull(ch.Liege), ctx.TidOrNull(ch.PrimaryTitle), TierNames[(int)w.TopTier(id)], titles);
        }

        return map;
    }

    private static void WriteRealms(Json j, List<RealmRec> realms)
    {
        j.Arr("realms");
        foreach (RealmRec r in realms)
        {
            j.Obj();
            j.Str("ruler", r.Ruler);
            j.Str("title", r.Title);
            j.Str("title_name_ru", r.TitleName);
            j.Str("tier", r.Tier);
            j.Str("color_token", r.Color);
            j.Int("domain_counties", r.Domain);
            j.Int("realm_counties", r.Realm);
            j.Arr("vassals");
            foreach (string v in r.Vassals)
            {
                j.Str(v);
            }

            j.EndArr();
            j.End();
        }

        j.EndArr();
    }

    /// <summary>Changes of liege, primary title and top tier of landed characters over the run (month samples, from day-0 values).</summary>
    private static void WriteRulerChanges(Json j, Ctx ctx, List<RulerChange> changes)
    {
        j.Arr("ruler_changes");
        foreach (RulerChange c in changes)
        {
            j.Obj();
            j.Str("date", c.Date.ToString());
            j.Str("who", ctx.Cid(c.Who));
            j.Str("liege", ctx.CidOrNull(c.Liege));
            j.Str("primary_title", ctx.TidOrNull(c.Title));
            j.Str("top_tier", c.Tier);
            j.End();
        }

        j.EndArr();
    }

    private readonly record struct RulerChange(GameDate Date, CharacterId Who, CharacterId Liege, TitleId Title, string Tier);

    private static void WriteCounties(Json j, Ctx ctx, ExportOptions o, int[] devStart, (CharacterId Holder, CharacterId Top, TitleId TopTitle)[] day0)
    {
        World w = ctx.W;
        string era = ctx.Pack.Manifest.Era;
        var assignments = new Dictionary<string, AssignmentRecord>(StringComparer.Ordinal);
        foreach (AssignmentRecord a in ctx.Pack.Assignments)
        {
            assignments[a.County] = a;
        }

        j.Arr("counties");
        foreach (CountyRecord c in ctx.Pack.Counties)
        {
            CountyId cid = ctx.Lw.County(c.Id);
            j.Obj();
            j.Str("id", c.Id);
            PlaceName? period = null;
            string? ruModern = null;
            string? enModern = null;
            foreach (PlaceName n in c.Names)
            {
                if (n.Modern && n.Lang == "ru")
                {
                    ruModern ??= n.Text;
                }
                else if (n.Modern && n.Lang == "en")
                {
                    enModern ??= n.Text;
                }
                else if (!n.Modern)
                {
                    period ??= n;
                }
            }

            j.Str("name_period", period?.Text);
            j.Str("name_period_lang", period?.Lang);
            j.Str("name_ru_period", c.RuPeriod.Count > 0 ? c.RuPeriod[0].Text : null);
            j.Str("name_ru_modern", ruModern);
            j.Str("name_en_modern", enModern);
            j.Str("unit_ru", EraStr(c.Unit, era));
            j.Str("terrain", c.Terrain);
            j.Str("density", c.DensityClass);
            j.Bool("coast", EraBool(c.Coast, era));
            string? duchy = EraStr(c.DejureParent, era);
            j.Str("dejure_duchy", duchy);
            j.Str("dejure_kingdom", duchy != null && ctx.TitleById.TryGetValue(duchy, out TitleRecord? d) ? EraStr(d.DejureParent, era) : null);

            // Centre: content lonlat first (place, then county), else the placeholder table.
            string? placeId = c.Center?.Place;
            j.Str("center_place", placeId);
            string? placeName = null;
            GeoPoint? geo = c.Center?.LonLat;
            if (placeId != null && ctx.PlaceById.TryGetValue(placeId, out PlaceRecord? pl))
            {
                geo ??= pl.LonLat;
                foreach (PlaceName pn in pl.Names)
                {
                    if (!pn.Modern)
                    {
                        placeName ??= pn.Text;
                    }
                }
            }

            j.Str("center_name_period", placeName);
            Fx lon;
            Fx lat;
            string lonlatSource;
            if (geo != null)
            {
                lon = geo.Lon;
                lat = geo.Lat;
                lonlatSource = "content";
            }
            else if ((placeId != null && o.MapPoints.TryGetValue(placeId, out MapPoint? mp)) || o.MapPoints.TryGetValue(c.Id, out mp))
            {
                lon = mp.Lon;
                lat = mp.Lat;
                lonlatSource = mp.Kind == "anchor" ? "placeholder_anchor" : "placeholder_place";
            }
            else
            {
                throw new InvalidOperationException("no coordinates for " + c.Id + " (add it to place-lonlat.csv)");
            }

            j.Obj("lonlat");
            j.Num("lon", lon, 3);
            j.Num("lat", lat, 3);
            j.Str("source", lonlatSource);
            j.End();
            (Fx x, Fx y) = Project(lon, lat);
            j.Arr("xy");
            j.Num(x, 1);
            j.Num(y, 1);
            j.EndArr();

            if (!cid.IsNone)
            {
                ref CountyRow row = ref w.Counties.Get(cid);
                CharacterId holder = w.Titles.Get(row.Title).Holder;
                j.Str("holder_start", ctx.CidOrNull(day0[cid.Index].Holder));
                j.Str("top_ruler_start", ctx.CidOrNull(day0[cid.Index].Top));
                j.Str("top_title_start", ctx.TidOrNull(day0[cid.Index].TopTitle));
                j.Str("holder", ctx.CidOrNull(holder));
                j.Str("holder_liege", holder.IsNone ? null : ctx.CidOrNull(w.Characters.Get(holder).Liege));
                CharacterId top = ctx.Top(holder);
                j.Str("top_ruler", ctx.CidOrNull(top));
                j.Str("top_title", top.IsNone ? null : ctx.TidOrNull(w.Characters.Get(top).PrimaryTitle));
                j.Int("development_start", devStart[cid.Index]);
                j.Int("development", row.Development);
                j.Num("development_progress", row.DevelopmentProgress);
                j.Int("control", row.Control);
                j.Int("garrison", row.Garrison);
                j.Int("fort_level", row.FortLevel);
                j.Num("income_month", EconomyMath.CountyIncome(w, ctx.Balance, cid));
                j.Arr("holdings");
                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId hid = row.GetHolding(s);
                    if (!w.Holdings.Contains(hid) || w.Holdings.Get(hid).Kind == HoldingKind.Empty)
                    {
                        continue;
                    }

                    ref HoldingRow h = ref w.Holdings.Get(hid);
                    j.Obj();
                    j.Str("kind", h.Kind.ToString().ToLowerInvariant());
                    j.Int("level", h.Level);
                    j.End();
                }

                j.EndArr();
            }

            if (assignments.TryGetValue(c.Id, out AssignmentRecord? asg))
            {
                j.Obj("assignment");
                j.Str("holder", asg.Holder);
                j.Bool("held_by_liege", asg.HeldByLiege);
                j.Bool("unorganized", asg.Unorganized);
                j.Str("liege", asg.Liege);
                j.Str("culture", asg.Culture);
                j.Str("faith", asg.Faith);
                WriteClaims(j, ctx, asg.Claims);
                j.End();
            }

            WriteClaims(j, ctx, c.Claims);
            j.End();
        }

        j.EndArr();
    }

    private static void WriteCharacters(Json j, Ctx ctx, GameDate start, GameDate end, Dictionary<string, StartState> start0)
    {
        World w = ctx.W;
        string era = ctx.Pack.Manifest.Era;

        // Children from the parents' links (content order).
        var children = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (CharacterRecord c in ctx.Pack.Characters)
        {
            foreach (string? p in new[] { c.Father, c.Mother })
            {
                if (p == null)
                {
                    continue;
                }

                if (!children.TryGetValue(p, out List<string>? list))
                {
                    list = new List<string>();
                    children[p] = list;
                }

                list.Add(c.Id);
            }
        }

        // Spouse links are written by one side only in the data; make them symmetric.
        var spouses = new Dictionary<string, List<SpouseLink>>(StringComparer.Ordinal);
        foreach (CharacterRecord c in ctx.Pack.Characters)
        {
            foreach (SpouseLink s in c.Spouses)
            {
                AddSpouse(spouses, c.Id, s);
                AddSpouse(spouses, s.Id, s with { Id = c.Id });
            }
        }

        j.Arr("characters");
        foreach (CharacterRecord c in ctx.Pack.Characters)
        {
            CharacterId id = ctx.Handle(c.Id);
            j.Obj();
            j.Str("id", c.Id);
            j.Obj("names");
            j.Str("ru", c.Names.Ru);
            j.Str("regnal_ru", c.Names.RegnalRu);
            j.Str("en", c.Names.En);
            j.Str("epithet", c.Names.Epithet);
            WritePeriod(j, "period", c.Names.Period);
            j.End();
            j.Arr("codex_epithets");
            foreach (string e in c.CodexEpithets)
            {
                j.Str(e);
            }

            j.EndArr();
            j.Str("sex", c.Sex == Sex.Female ? "f" : "m");
            WriteHistDate(j, "birth", c.Birth);
            if (c.Death != null)
            {
                WriteHistDate(j, "death", c.Death);
            }
            else
            {
                j.Null("death");
            }

            GameDate? b = c.Birth.Game;
            GameDate? dth = c.Death?.Game;
            j.W.WritePropertyName("age_start");
            WriteAge(j, b, dth, start);
            j.W.WritePropertyName("age_end");
            WriteAge(j, b, dth, end);
            CharacterStartState? ss = null;
            foreach (CharacterStartState s in c.StartStates)
            {
                if (s.Era == era)
                {
                    ss = s;
                }
            }

            j.Bool("alive_start", ss?.Alive ?? false);
            j.Str("dynasty", c.Dynasty);
            j.Str("house", c.House);
            j.Str("culture", c.Culture);
            j.Str("faith", c.Faith);
            j.Str("father", c.Father);
            j.Str("mother", c.Mother);
            j.Arr("spouses");
            if (spouses.TryGetValue(c.Id, out List<SpouseLink>? sl))
            {
                foreach (SpouseLink s in sl)
                {
                    j.Obj();
                    j.Str("id", s.Id);
                    j.Str("type", s.Type);
                    j.Str("from", s.From?.Normalized);
                    j.Str("to", s.To?.Normalized);
                    j.Str("reliability", s.Reliability?.ToString());
                    j.End();
                }
            }

            j.EndArr();
            j.Arr("children");
            if (children.TryGetValue(c.Id, out List<string>? kids))
            {
                foreach (string k in kids)
                {
                    j.Str(k);
                }
            }

            j.EndArr();
            j.Str("significance", c.Significance?.Tier.ToString());
            j.Str("reliability", c.Reliability.ToString());
            j.Bool("is_assumption", c.IsAssumption);
            j.Str("category", c.Category.ToString().ToLowerInvariant());
            j.Str("review_state", ReviewName(c.Review.State));
            j.Str("authored_by", c.Review.AuthoredBy);

            // Traits: only trait_basis from the data (none yet in bi-867); the prototype shows an empty state.
            j.Arr("traits");
            foreach (TraitBasis t in c.TraitBasis)
            {
                j.Obj();
                j.Str("trait", t.Trait);
                j.Int("depth", t.Depth);
                j.Str("src", t.Src);
                j.Str("locus", t.Locus);
                j.Str("note", t.Note);
                j.End();
            }

            j.EndArr();

            if (start0.TryGetValue(c.Id, out StartState? st))
            {
                j.Obj("sim_start");
                j.Bool("alive", st.Alive);
                j.Str("liege", st.Liege);
                j.Str("primary_title", st.PrimaryTitle);
                j.Str("top_tier", st.TopTier);
                j.Arr("titles");
                foreach (string t in st.Titles)
                {
                    j.Str(t);
                }

                j.EndArr();
                j.End();
            }
            else
            {
                j.Null("sim_start");
            }

            if (!id.IsNone && w.Characters.Contains(id))
            {
                ref CharacterRow ch = ref w.Characters.Get(id);
                j.Obj("sim");
                j.Bool("alive", ch.IsAlive);
                j.Str("died", ch.IsAlive ? null : ch.Death.ToString());
                j.Str("born", ch.Birth.ToString());
                j.Str("liege", ctx.CidOrNull(ch.Liege));
                j.Str("court", ctx.CidOrNull(ch.Court));
                j.Str("primary_title", ctx.TidOrNull(ch.PrimaryTitle));
                j.Str("location", ch.Location.IsNone || ch.Location.Index >= ctx.CountyIds.Length ? null : ctx.CountyIds[ch.Location.Index]);
                j.Str("top_tier", TierNames[(int)w.TopTier(id)]);
                j.Arr("titles");
                for (int tier = (int)TitleTier.Empire; tier >= (int)TitleTier.County; tier--)
                {
                    foreach (TitleId t in w.Titles)
                    {
                        ref TitleRow tr = ref w.Titles.Get(t);
                        if (tr.Holder == id && (int)tr.Tier == tier)
                        {
                            j.Str(ctx.Lw.ContentId(t));
                        }
                    }
                }

                j.EndArr();
                j.Obj("skills");
                j.Int("diplomacy", ch.Diplomacy);
                j.Int("martial", ch.Martial);
                j.Int("stewardship", ch.Stewardship);
                j.Int("intrigue", ch.Intrigue);
                j.Int("learning", ch.Learning);
                j.Int("prowess", ch.Prowess);
                j.End();
                j.Str("skills_source", "balance/start_" + era + ".yaml character.skill (заглушка до RP-01)");
                if (w.Rulers.Contains(id))
                {
                    ref RulerRow r = ref w.Rulers.Get(id);
                    j.Num("gold", r.Gold);
                    j.Num("prestige", r.Prestige);
                    j.Num("piety", r.Piety);
                }

                j.End();
            }
            else
            {
                j.Null("sim");
            }

            WriteClaims(j, ctx, c.Claims);
            j.End();
        }

        j.EndArr();
    }

    private static void AddSpouse(Dictionary<string, List<SpouseLink>> map, string who, SpouseLink link)
    {
        if (!map.TryGetValue(who, out List<SpouseLink>? list))
        {
            list = new List<SpouseLink>();
            map[who] = list;
        }

        foreach (SpouseLink s in list)
        {
            if (s.Id == link.Id)
            {
                return;
            }
        }

        list.Add(link);
    }

    private static void WriteDynasties(Json j, Ctx ctx)
    {
        j.Arr("dynasties");
        foreach (DynastyRecord d in ctx.Pack.Dynasties)
        {
            j.Obj();
            j.Str("id", d.Id);
            j.Str("name_ru", d.NameRu);
            j.Str("name_hist_ru", d.NameHistRu);
            j.Str("name_type", d.NameType.ToString().ToLowerInvariant());
            j.Str("founder", d.Founder);
            j.Bool("founder_legendary", d.FounderLegendary);
            j.Arr("leit_names");
            foreach (string n in d.LeitNames)
            {
                j.Str(n);
            }

            j.EndArr();
            j.Obj("coa");
            j.Bool("attested", d.Coa?.Attested ?? false);
            j.Str("note", d.Coa?.Note);
            j.End();
            j.Arr("members");
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (c.Dynasty == d.Id)
                {
                    j.Str(c.Id);
                }
            }

            j.EndArr();
            WriteClaims(j, ctx, d.Claims);
            j.End();
        }

        j.EndArr();
        j.Arr("houses");
        foreach (HouseRecord h in ctx.Pack.Houses)
        {
            j.Obj();
            j.Str("id", h.Id);
            j.Str("dynasty", h.Dynasty);
            j.Str("name_ru", h.NameRu);
            j.Str("founder", h.Founder);
            j.Str("parent_house", h.ParentHouse);
            j.End();
        }

        j.EndArr();
    }

    private static void WriteTimeline(Json j, Ctx ctx, List<GameDate> dates, List<Series> series)
    {
        World w = ctx.W;
        j.Obj("timeline");
        j.Arr("dates");
        foreach (GameDate d in dates)
        {
            j.Str(d.ToString());
        }

        j.EndArr();
        j.Arr("rulers");
        foreach (Series s in series)
        {
            bool independent = w.Characters.Contains(s.Ruler) && w.Characters.Get(s.Ruler).Liege.IsNone;
            j.Obj();
            j.Str("ruler", ctx.Cid(s.Ruler));
            j.Int("first", s.First);
            WriteFxSeries(j, "gold", s.Gold);
            WriteFxSeries(j, "prestige", s.Prestige);
            WriteFxSeries(j, "piety", s.Piety);
            WriteLedgerSeries(j, "gross", s.Ledger, l => l.Gross);
            WriteLedgerSeries(j, "net", s.Ledger, l => l.Net);
            if (independent)
            {
                // Full monthly breakdown (S-18 «Свод») only for independent realms, to keep the file small.
                WriteLedgerSeries(j, "domain_income", s.Ledger, l => l.DomainIncome);
                WriteLedgerSeries(j, "vassal_income", s.Ledger, l => l.VassalIncome);
                WriteLedgerSeries(j, "paid_to_liege", s.Ledger, l => l.PaidToLiege);
                WriteLedgerSeries(j, "retinue_upkeep", s.Ledger, l => l.RetinueUpkeep);
                WriteLedgerSeries(j, "levy_upkeep", s.Ledger, l => l.LevyUpkeep);
                WriteLedgerSeries(j, "court_upkeep", s.Ledger, l => l.CourtUpkeep);
                WriteLedgerSeries(j, "prestige_gain", s.Ledger, l => l.PrestigeGain);
                WriteLedgerSeries(j, "piety_gain", s.Ledger, l => l.PietyGain);
            }

            // Last ledger (domain size and limit) for every ruler.
            RealmLedger? last = s.Ledger.Count > 0 ? s.Ledger[s.Ledger.Count - 1] : null;
            if (last.HasValue)
            {
                j.Obj("last");
                j.Int("domain_counties", last.Value.DomainCounties);
                j.Int("domain_limit", last.Value.DomainLimit);
                j.Num("domain_limit_multiplier", last.Value.DomainLimitMultiplier);
                j.Num("domain_raw", last.Value.DomainRaw);
                j.Num("domain_income", last.Value.DomainIncome);
                j.Num("vassal_income", last.Value.VassalIncome);
                j.Num("gross", last.Value.Gross);
                j.Num("paid_to_liege", last.Value.PaidToLiege);
                j.Num("retinue_upkeep", last.Value.RetinueUpkeep);
                j.Num("levy_upkeep", last.Value.LevyUpkeep);
                j.Num("court_upkeep", last.Value.CourtUpkeep);
                j.Num("net", last.Value.Net);
                j.Num("prestige_gain", last.Value.PrestigeGain);
                j.Num("piety_gain", last.Value.PietyGain);
                j.End();
            }

            j.End();
        }

        j.EndArr();
        j.End();
    }

    private static void WriteFxSeries(Json j, string name, List<Fx> values)
    {
        j.Arr(name);
        foreach (Fx v in values)
        {
            j.Num(v, 1);
        }

        j.EndArr();
    }

    private static void WriteLedgerSeries(Json j, string name, List<RealmLedger?> values, Func<RealmLedger, Fx> pick)
    {
        j.Arr(name);
        foreach (RealmLedger? v in values)
        {
            if (v.HasValue)
            {
                j.Num(pick(v.Value), 2);
            }
            else
            {
                j.Null();
            }
        }

        j.EndArr();
    }

    /// <summary>
    /// Dated historical events from the records themselves (deaths, marriages, start and end of reigns) inside the
    /// simulated window. Each carries the claim it rests on (sources, reliability). Nothing is invented here: an
    /// event exists only when a record has a dated field (see <see cref="IsDated"/>) and a claim about it.
    /// </summary>
    private static void WriteEvents(Json j, Ctx ctx, GameDate start, GameDate end, HashSet<string> covered)
    {
        var events = new List<(GameDate Date, int Kind, string Key, Action Write)>();
        foreach (CharacterRecord c in ctx.Pack.Characters)
        {
            if (c.Death?.Game is GameDate dd && dd >= start && dd < end && IsDated(c.Death.Rule) && !covered.Contains("death:" + c.Id))
            {
                Claim? cl = FindClaim(c.Claims, "death");
                CharacterRecord cc = c;
                events.Add((dd, 0, c.Id, () =>
                {
                    j.Str("kind", "death");
                    j.Str("who", cc.Id);
                    j.Str("edtf", cc.Death!.Edtf.Normalized);
                    j.Str("rule", HistDate.Name(cc.Death.Rule));
                    j.Bool("is_assumption", cc.Death.IsAssumption);
                    j.Str("text_ru", (cc.Sex == Sex.Female ? "Умерла " : "Умер ") + cc.Names.Ru);
                    WriteClaimObj(j, ctx, "claim", cl);
                }
                ));
            }

            foreach (SpouseLink s in c.Spouses)
            {
                if (s.From?.DefaultGameDate is GameDate sd && sd >= start && sd < end && IsDated(s.From.DefaultRule) && !covered.Contains("marriage:" + c.Id + "+" + s.Id) && !covered.Contains("marriage:" + s.Id + "+" + c.Id))
                {
                    Claim? cl = FindClaim(c.Claims, "spouses");
                    CharacterRecord cc = c;
                    SpouseLink ss = s;
                    events.Add((sd, 1, c.Id + "+" + s.Id, () =>
                    {
                        j.Str("kind", "marriage");
                        j.Str("who", cc.Id);
                        j.Str("with", ss.Id);
                        j.Str("edtf", ss.From!.Normalized);
                        j.Str("text_ru", "Брак: " + cc.Names.Ru + " и " + (ctx.CharById.TryGetValue(ss.Id, out CharacterRecord? o) ? o.Names.Ru : ss.Id));
                        WriteClaimObj(j, ctx, "claim", cl);
                    }
                    ));
                }
            }
        }

        foreach (TitleRecord t in ctx.Pack.Titles)
        {
            string tname = EraNameOf(t, ctx.Pack.Manifest.Era)?.Ru ?? t.Id;
            foreach (TitleTenure h in t.HolderHistory)
            {
                string who = ctx.CharById.TryGetValue(h.Holder, out CharacterRecord? hc) ? hc.Names.Ru : h.Holder;
                if (h.From?.DefaultGameDate is GameDate fd && fd >= start && fd < end && IsDated(h.From.DefaultRule))
                {
                    TitleTenure hh = h;
                    events.Add((fd, 2, t.Id + ":" + h.Holder + ":from", () =>
                    {
                        j.Str("kind", "reign_start");
                        j.Str("who", hh.Holder);
                        j.Str("title", t.Id);
                        j.Str("edtf", hh.From!.Normalized);
                        j.Str("text_ru", who + " — начало правления: " + tname);
                        j.Str("reliability", hh.Reliability?.ToString());
                        WriteClaimObj(j, ctx, "claim", FindClaim(t.Claims, "holder_history"));
                    }
                    ));
                }

                if (h.To?.DefaultGameDate is GameDate td && td >= start && td < end && IsDated(h.To.DefaultRule))
                {
                    TitleTenure hh = h;
                    events.Add((td, 3, t.Id + ":" + h.Holder + ":to", () =>
                    {
                        j.Str("kind", "reign_end");
                        j.Str("who", hh.Holder);
                        j.Str("title", t.Id);
                        j.Str("edtf", hh.To!.Normalized);
                        j.Str("text_ru", who + " — конец правления: " + tname);
                        j.Str("reliability", hh.Reliability?.ToString());
                        WriteClaimObj(j, ctx, "claim", FindClaim(t.Claims, "holder_history"));
                    }
                    ));
                }
            }
        }

        // Total order: date, kind, key.
        events.Sort((a, b) =>
        {
            int c = a.Date.CompareTo(b.Date);
            if (c != 0)
            {
                return c;
            }

            c = a.Kind.CompareTo(b.Kind);
            return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
        });
        j.Arr("events");
        foreach (var e in events)
        {
            j.Obj();
            j.Str("date", e.Date.ToString());
            e.Write();
            j.End();
        }

        j.EndArr();
    }

    private readonly record struct ControlChange(GameDate Date, CountyId County, CharacterId Holder, CharacterId Top, TitleId TopTitle);

    private static (CharacterId Holder, CharacterId Top, TitleId TopTitle) ControlOf(World w, CountyId c)
    {
        CharacterId holder = w.Titles.Get(w.Counties.Get(c).Title).Holder;
        CharacterId top = holder;
        int guard = w.Characters.Count + 1;
        while (!top.IsNone && guard-- > 0)
        {
            CharacterId up = w.Characters.Get(top).Liege;
            if (up.IsNone)
            {
                break;
            }

            top = up;
        }

        return (holder, top, top.IsNone ? TitleId.None : w.Characters.Get(top).PrimaryTitle);
    }

    /// <summary>
    /// Changes of the holder and the top liege of every county over the run (month samples). Together with the
    /// day-0 fields of <c>counties</c> they let the prototype recolour the map for any date.
    /// </summary>
    private static void WriteCountyControl(Json j, Ctx ctx, List<ControlChange> changes)
    {
        j.Arr("county_changes");
        foreach (ControlChange c in changes)
        {
            j.Obj();
            j.Str("date", c.Date.ToString());
            j.Str("county", ctx.CountyIds[c.County.Index]);
            j.Str("holder", ctx.CidOrNull(c.Holder));
            j.Str("top_ruler", ctx.CidOrNull(c.Top));
            j.Str("top_title", ctx.TidOrNull(c.TopTitle));
            j.End();
        }

        j.EndArr();
    }

    /// <summary>Characters born or arrived in play without a content record (named from attested pools only; may be unnamed).</summary>
    private static void WriteBorn(Json j, Ctx ctx)
    {
        World w = ctx.W;
        j.Arr("born_characters");
        foreach (CharacterId id in w.Characters)
        {
            ref CharacterRow ch = ref w.Characters.Get(id);
            if (ch.ContentKey != 0)
            {
                continue;
            }

            string name = ctx.Lw.Name(id);
            j.Obj();
            j.Str("id", ctx.Cid(id));
            j.Str("name_ru", name.Length == 0 ? null : name);
            j.Str("sex", ch.IsFemale ? "f" : "m");
            j.Str("birth", ch.Birth.ToString());
            j.Str("death", ch.IsAlive ? null : ch.Death.ToString());
            j.Bool("alive", ch.IsAlive);
            j.Str("father", ctx.CidOrNull(ch.Father));
            j.Str("mother", ctx.CidOrNull(ch.Mother));
            HouseId hid = ch.House;
            j.Str("house", hid.IsNone ? null : ctx.HouseIdOf(hid));
            j.Str("dynasty", hid.IsNone || !w.Houses.Contains(hid) ? null : ctx.DynastyIdOf(w.Houses.Get(hid).Dynasty));
            j.Str("liege", ctx.CidOrNull(ch.Liege));
            j.Str("primary_title", ctx.TidOrNull(ch.PrimaryTitle));
            j.Obj("skills");
            j.Int("diplomacy", ch.Diplomacy);
            j.Int("martial", ch.Martial);
            j.Int("stewardship", ch.Stewardship);
            j.Int("intrigue", ch.Intrigue);
            j.Int("learning", ch.Learning);
            j.Int("prowess", ch.Prowess);
            j.End();
            j.Str("origin", "sim");
            j.Str("note_ru", "Рождён в ходе игры [ИГРА]: не историческое лицо, у записи нет утверждений и источников. Имя взято из засвидетельствованных пулов культуры, родовых и предковых имён (12 §1.5.2).");
            j.End();
        }

        j.EndArr();
    }

    /// <summary>
    /// The life-cycle journal of the run (deaths, births, arrivals, marriages, title transfers) in the order they
    /// happened. Historical kinds carry the claim of the record they come from; the rest are simulation events
    /// ([ИГРА]). Returns the keys of historical events so <see cref="WriteEvents"/> does not repeat them.
    /// </summary>
    private static HashSet<string> WriteLifeEvents(Json j, Ctx ctx, LifeSystem? life)
    {
        var covered = new HashSet<string>(StringComparer.Ordinal);
        j.Arr("life_events");
        if (life != null)
        {
            World w = ctx.W;
            foreach (LifeEvent e in life.Log.Events)
            {
                string who = ctx.Cid(e.Subject);
                string whoName = ctx.NameOf(e.Subject);
                bool female = w.Characters.Contains(e.Subject) && w.Characters.Get(e.Subject).IsFemale;
                string kind;
                string text;
                Claim? claim = null;
                string origin = "sim";
                switch (e.Kind)
                {
                    case LifeEventKind.Death:
                        kind = "death";
                        text = (female ? "Умерла " : "Умер ") + OrUnnamed(whoName);
                        break;
                    case LifeEventKind.HistoricalDeath:
                        kind = "death";
                        origin = "history";
                        text = (female ? "Умерла " : "Умер ") + OrUnnamed(whoName);
                        covered.Add("death:" + who);
                        claim = FindClaim(ctx.ClaimsOf(who), "death");
                        break;
                    case LifeEventKind.Birth:
                        kind = "birth";
                        string father = ctx.NameOf(w.Characters.Get(e.Subject).Father);
                        text = (female ? "Родилась " : "Родился ") + OrUnnamed(whoName) + (father.Length == 0 ? string.Empty : "; отец — " + father);
                        break;
                    case LifeEventKind.HistoricalBirth:
                        kind = "birth";
                        origin = "history";
                        text = (female ? "Родилась " : "Родился ") + OrUnnamed(whoName);
                        claim = FindClaim(ctx.ClaimsOf(who), "birth") ?? FindClaim(ctx.ClaimsOf(who), "birth_window");
                        break;
                    case LifeEventKind.Arrival:
                        kind = "arrival";
                        origin = "history";
                        text = "Прибыл" + (female ? "а " : " ") + OrUnnamed(whoName);
                        claim = FindClaim(ctx.ClaimsOf(who), "birth");
                        break;
                    case LifeEventKind.Marriage:
                        kind = "marriage";
                        text = "Брак: " + OrUnnamed(whoName) + " и " + OrUnnamed(ctx.NameOf(e.Other));
                        break;
                    case LifeEventKind.HistoricalMarriage:
                        kind = "marriage";
                        origin = "history";
                        text = "Брак: " + OrUnnamed(whoName) + " и " + OrUnnamed(ctx.NameOf(e.Other));
                        covered.Add("marriage:" + who + "+" + ctx.Cid(e.Other));
                        claim = FindClaim(ctx.ClaimsOf(who), "spouses");
                        break;
                    default:
                        kind = "succession";
                        string title = ctx.Lw.Name(e.Title);
                        text = e.Other.IsNone
                            ? "Титул без держателя: " + title
                            : title + ": " + OrUnnamed(ctx.NameOf(e.Other)) + " наследует " + OrUnnamed(whoName);
                        break;
                }

                j.Obj();
                j.Str("date", e.Date.ToString());
                j.Str("kind", kind);
                j.Str("origin", origin);
                j.Str("who", who);
                j.Str("other", ctx.CidOrNull(e.Other));
                if (!e.Title.IsNone)
                {
                    j.Str("title", ctx.TidOrNull(e.Title));
                    j.Str("title_tier", TierNames[(int)w.Titles.Get(e.Title).Tier]);
                    j.Str("title_name_ru", ctx.Lw.Name(e.Title));
                }

                j.Str("text_ru", text);
                if (origin == "history")
                {
                    WriteClaimObj(j, ctx, "claim", claim);
                }

                j.End();
            }
        }

        j.EndArr();
        return covered;
    }

    private static string OrUnnamed(string name) => name.Length == 0 ? "безымянный ребёнок" : name;

    // ------------------------------------------------------------------------------------------ helpers

    /// <summary>
    /// True when the game date stands for a dated fact (a day, a month, a year, a tradition day). Intervals, open
    /// bounds and inferred dates are game conventions, not events, and stay out of the chronicle.
    /// </summary>
    private static bool IsDated(DateRule rule) => rule != DateRule.IntervalMid && rule != DateRule.Inferred && rule != DateRule.Manual;

    private static Claim? FindClaim(IReadOnlyList<Claim> claims, string field)
    {
        foreach (Claim c in claims)
        {
            if (c.Field == field)
            {
                return c;
            }
        }

        return null;
    }

    private static void WriteClaims(Json j, Ctx ctx, IReadOnlyList<Claim> claims)
    {
        j.Arr("claims");
        foreach (Claim c in claims)
        {
            WriteClaimBody(j, ctx, c);
        }

        j.EndArr();
    }

    private static void WriteClaimObj(Json j, Ctx ctx, string name, Claim? c)
    {
        if (c == null)
        {
            j.Null(name);
            return;
        }

        j.W.WritePropertyName(name);
        WriteClaimBody(j, ctx, c);
    }

    private static void WriteClaimBody(Json j, Ctx ctx, Claim c)
    {
        j.Obj();
        j.Str("field", c.Field);
        j.Str("value", c.Value);
        j.Str("reliability", c.Reliability.ToString());
        j.Str("note", c.Note);
        j.Arr("sources");
        foreach (SourceRef s in c.Sources)
        {
            ctx.UseSource(s.Src);
            j.Obj();
            j.Str("src", s.Src);
            j.Str("locus", s.Locus);
            j.End();
        }

        j.EndArr();
        j.End();
    }

    private static void WriteHistDate(Json j, string name, HistDate d)
    {
        j.Obj(name);
        j.Str("edtf", d.Edtf.Normalized);
        j.Str("game", d.Game?.ToString());
        j.Str("rule", HistDate.Name(d.Rule));
        j.Bool("is_assumption", d.IsAssumption);
        j.End();
    }

    private static void WriteAge(Json j, GameDate? birth, GameDate? death, GameDate at)
    {
        if (birth is not GameDate b || at < b)
        {
            j.Null();
            return;
        }

        GameDate until = death is GameDate d && d < at ? d : at;
        j.Int(until.YearsSince(b));
    }

    private static void WritePeriod(Json j, string name, LocalizedText? t)
    {
        if (t == null)
        {
            j.Null(name);
            return;
        }

        j.Obj(name);
        j.Str("lang", t.Lang);
        j.Str("text", t.Text);
        j.End();
    }

    private static EraName? EraNameOf(TitleRecord t, string era)
    {
        foreach (EraName n in t.NamesByEra)
        {
            if (n.Era == era)
            {
                return n;
            }
        }

        return t.NamesByEra.Count > 0 ? t.NamesByEra[0] : null;
    }

    private static bool EraBool(IReadOnlyList<EraValue<bool>> values, string era)
    {
        foreach (EraValue<bool> v in values)
        {
            if (v.Era == era)
            {
                return v.Value;
            }
        }

        return false;
    }

    private static string? EraStr<T>(IReadOnlyList<EraValue<T>> values, string era)
        where T : class?
    {
        foreach (EraValue<T> v in values)
        {
            if (v.Era == era)
            {
                return v.Value as string;
            }
        }

        return null;
    }

    private static string? ColorToken(string titleId)
    {
        foreach (string[] p in RealmTokens)
        {
            if (p[0] == titleId)
            {
                return p[1];
            }
        }

        return null;
    }

    private static string ReviewName(ReviewState s) => s switch
    {
        ReviewState.AiDraft => "ai_draft",
        ReviewState.CrossChecked => "cross_checked",
        ReviewState.ConsultantReviewed => "consultant_reviewed",
        _ => s.ToString().ToLowerInvariant(),
    };

    /// <summary>Reads the placeholder table from a file.</summary>
    public static Dictionary<string, MapPoint> LoadMapPoints(string path) => ParseMapPoints(File.ReadAllText(path));
}
