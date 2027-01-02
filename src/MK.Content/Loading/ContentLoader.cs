using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MK.Content.Dates;
using MK.Content.Model;
using MK.Core;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Content.Loading
{
    /// <summary>Loader options.</summary>
    public sealed class LoadOptions
    {
        /// <summary>
        /// When false (release content builds), records in state <c>ai_draft</c> are errors instead of a
        /// summary warning.
        /// </summary>
        public bool AllowAiDraft { get; set; } = true;
    }

    /// <summary>The closed source registry (12 §1.9, HIS-02).</summary>
    public sealed class SourceRegistry
    {
        private readonly Dictionary<string, SourceRecord> _byId = new Dictionary<string, SourceRecord>(StringComparer.Ordinal);

        /// <summary>Creates a registry; duplicates keep the first entry.</summary>
        public SourceRegistry(IReadOnlyList<SourceRecord> sources)
        {
            Sources = sources;
            foreach (SourceRecord s in sources)
            {
                if (!_byId.ContainsKey(s.Id))
                {
                    _byId.Add(s.Id, s);
                }
            }
        }

        /// <summary>Entries in file order.</summary>
        public IReadOnlyList<SourceRecord> Sources { get; }

        /// <summary>True when <paramref name="id"/> is registered.</summary>
        public bool Contains(string id) => _byId.ContainsKey(id);

        /// <summary>Entry by ID or null.</summary>
        public SourceRecord? Find(string id) => _byId.TryGetValue(id, out SourceRecord? s) ? s : null;
    }

    /// <summary>Result of loading the registry and one pack.</summary>
    public sealed class LoadResult
    {
        internal LoadResult(SourceRegistry sources, ContentPack? pack, DiagnosticBag diagnostics)
        {
            Sources = sources;
            Pack = pack;
            Diagnostics = diagnostics;
        }

        /// <summary>Source registry.</summary>
        public SourceRegistry Sources { get; }

        /// <summary>The pack (null only when the pack directory is missing).</summary>
        public ContentPack? Pack { get; }

        /// <summary>All problems found.</summary>
        public DiagnosticBag Diagnostics { get; }

        /// <summary>True when the content build must fail.</summary>
        public bool HasErrors => Diagnostics.HasErrors;
    }

    /// <summary>
    /// Loads YAML content: the registry <c>&lt;root&gt;/sources.yaml</c> and a pack directory
    /// <c>&lt;root&gt;/&lt;pack&gt;/</c>. File format: <c>content/README.md</c>. All problems are
    /// collected as diagnostics; loading never throws on bad data.
    /// </summary>
    public static class ContentLoader
    {
        /// <summary>Registry file name at the content root.</summary>
        public const string SourcesFile = "sources.yaml";

        /// <summary>Pack manifest file name.</summary>
        public const string ManifestFile = "pack.yaml";

        /// <summary>ID snapshot of the previous accepted version inside a pack directory (VAL-P01).</summary>
        public const string IdSnapshotFile = ".ids-snapshot";

        /// <summary>Entity file stems: <c>&lt;stem&gt;.yaml</c> and/or <c>&lt;stem&gt;/*.yaml</c>.</summary>
        public static readonly IReadOnlyList<string> EntityFiles = new[]
        {
            "characters", "dynasties", "houses", "titles", "counties", "places", "assignments", "births_arrivals", "name_pools", "id_migrations", "adjacency", "warbands", "holdings", "events", "episodes", "personality", "chapters",

            // The fields of the counties (22 §3.3) are read by the rules of the line (MK.Sim, LineField), not by this loader.
            "fields",

            // The battles of the sandbox (22 §8.1), read by the same rules (MK.Sim, LineSandbox).
            "tales",
        };

        /// <summary>Loads <c>sources.yaml</c> from <paramref name="contentRoot"/> and the pack <paramref name="packName"/>.</summary>
        public static LoadResult Load(string contentRoot, string packName, LoadOptions? options = null)
        {
            var bag = new DiagnosticBag();
            SourceRegistry sources = LoadSources(Path.Combine(contentRoot, SourcesFile), bag, contentRoot);
            string packDir = Path.Combine(contentRoot, packName);
            ContentPack? pack = null;
            if (Directory.Exists(packDir))
            {
                pack = LoadPack(packDir, sources, bag, options, contentRoot);
            }
            else
            {
                bag.Error(LoadCodes.FileMissing, "pack directory not found", Display(packDir, contentRoot));
            }

            return new LoadResult(sources, pack, bag);
        }

        /// <summary>Loads the source registry from a file.</summary>
        public static SourceRegistry LoadSources(string path, DiagnosticBag bag, string? displayRoot = null)
        {
            string display = Display(path, displayRoot);
            if (!File.Exists(path))
            {
                bag.Error(LoadCodes.FileMissing, "source registry not found", display);
                return new SourceRegistry(new SourceRecord[0]);
            }

            var ctx = new YamlFileContext(display, bag);
            YNode? root = ReadDocument(path, ctx);
            var list = new List<SourceRecord>();
            if (root != null)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (YNode item in root.Value.Items())
                {
                    SourceRecord? s = ReadSource(item);
                    if (s == null)
                    {
                        continue;
                    }

                    if (!ids.Add(s.Id))
                    {
                        item.Error(LoadCodes.DuplicateId, "duplicate source id '" + s.Id + "'");
                    }

                    list.Add(s);
                }
            }

            return new SourceRegistry(list);
        }

        /// <summary>Loads and validates one pack directory against the registry.</summary>
        public static ContentPack LoadPack(string packDir, SourceRegistry sources, DiagnosticBag bag, LoadOptions? options = null, string? displayRoot = null)
        {
            options ??= new LoadOptions();
            string root = displayRoot ?? Path.GetDirectoryName(Path.GetFullPath(packDir).TrimEnd(Path.DirectorySeparatorChar)) ?? packDir;

            PackManifest manifest = new PackManifest { Id = Path.GetFileName(Path.GetFullPath(packDir).TrimEnd(Path.DirectorySeparatorChar)) };
            string manifestPath = Path.Combine(packDir, ManifestFile);
            if (File.Exists(manifestPath))
            {
                var ctx = new YamlFileContext(Display(manifestPath, root), bag);
                YNode? doc = ReadDocument(manifestPath, ctx);
                if (doc != null)
                {
                    manifest = ReadManifest(doc.Value, manifest.Id) ?? manifest;
                }
            }
            else
            {
                bag.Error(LoadCodes.FileMissing, "pack manifest not found", Display(manifestPath, root));
            }

            WarnUnknownFiles(packDir, root, bag);

            var reader = new RecordReader(manifest);
            IReadOnlyList<object> personality = ReadEntityFiles(packDir, "personality", root, bag, PersonalityReader.Read);
            var traits = new List<TraitRecord>();
            var personalities = new List<PersonalityRecord>();
            foreach (object o in personality)
            {
                if (o is TraitRecord tr)
                {
                    traits.Add(tr);
                }
                else if (o is PersonalityRecord pr)
                {
                    personalities.Add(pr);
                }
            }

            var pack = new ContentPack
            {
                Manifest = manifest,
                Directory = packDir,
                Characters = ReadEntityFiles(packDir, "characters", root, bag, reader.ReadCharacter),
                Dynasties = ReadEntityFiles(packDir, "dynasties", root, bag, reader.ReadDynasty),
                Houses = ReadEntityFiles(packDir, "houses", root, bag, reader.ReadHouse),
                Titles = ReadEntityFiles(packDir, "titles", root, bag, reader.ReadTitle),
                Counties = ReadEntityFiles(packDir, "counties", root, bag, reader.ReadCounty),
                Places = ReadEntityFiles(packDir, "places", root, bag, reader.ReadPlace),
                Assignments = ReadEntityFiles(packDir, "assignments", root, bag, reader.ReadAssignment),
                BirthsArrivals = ReadEntityFiles(packDir, "births_arrivals", root, bag, reader.ReadBirthArrival),
                NamePools = ReadEntityFiles(packDir, "name_pools", root, bag, RecordReader.ReadName),
                IdMigrations = ReadEntityFiles(packDir, "id_migrations", root, bag, RecordReader.ReadIdMigration),
                Adjacency = ReadEntityFiles(packDir, "adjacency", root, bag, RecordReader.ReadAdjacency),
                Warbands = ReadEntityFiles(packDir, "warbands", root, bag, WarbandReader.Read),
                HoldingSites = ReadEntityFiles(packDir, "holdings", root, bag, HoldingSiteReader.Read),
                Events = ReadEntityFiles(packDir, "events", root, bag, EventReader.Read),
                Episodes = ReadEntityFiles(packDir, "episodes", root, bag, EventReader.Read),
                Chapters = ReadEntityFiles(packDir, "chapters", root, bag, ChapterReader.Read),
                Traits = traits,
                Personalities = personalities,
                IdSnapshot = IdSnapshots.Read(Path.Combine(packDir, IdSnapshotFile), Display(Path.Combine(packDir, IdSnapshotFile), root), bag),
            };

            PackValidator.Validate(pack, sources, bag, options);
            WarbandReader.Validate(pack, sources, bag, options);
            HoldingSiteReader.Validate(pack, sources, bag, options);
            PersonalityReader.Validate(pack, sources, bag, options);
            EventReader.Validate(pack, sources, bag, options);
            ChapterReader.Validate(pack, sources, bag, options);
            return pack;
        }

        // ------------------------------------------------------------------ files

        private static IReadOnlyList<T> ReadEntityFiles<T>(string packDir, string stem, string root, DiagnosticBag bag, Func<YNode, T?> read)
            where T : class
        {
            var files = new List<string>();
            string single = Path.Combine(packDir, stem + ".yaml");
            if (File.Exists(single))
            {
                files.Add(single);
            }

            string dir = Path.Combine(packDir, stem);
            if (Directory.Exists(dir))
            {
                string[] parts = Directory.GetFiles(dir, "*.yaml");
                Array.Sort(parts, StringComparer.Ordinal); // deterministic order on every OS
                files.AddRange(parts);
            }

            var result = new List<T>();
            foreach (string file in files)
            {
                var ctx = new YamlFileContext(Display(file, root), bag);
                YNode? doc = ReadDocument(file, ctx);
                if (doc == null)
                {
                    continue;
                }

                foreach (YNode item in doc.Value.Items())
                {
                    T? record = read(item);
                    if (record != null)
                    {
                        result.Add(record);
                    }
                }
            }

            return result;
        }

        private static void WarnUnknownFiles(string packDir, string root, DiagnosticBag bag)
        {
            string[] files = Directory.GetFiles(packDir, "*.yaml");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                string stem = Path.GetFileNameWithoutExtension(file);
                if (stem + ".yaml" == ManifestFile)
                {
                    continue;
                }

                bool known = false;
                foreach (string e in EntityFiles)
                {
                    known |= e == stem;
                }

                if (!known)
                {
                    bag.Warning(LoadCodes.UnknownField, "unrecognised file is ignored (expected one of: " + string.Join(", ", EntityFiles) + ")", Display(file, root));
                }
            }
        }

        private static YNode? ReadDocument(string path, YamlFileContext ctx)
        {
            var stream = new YamlStream();
            try
            {
                using (var reader = new StreamReader(path))
                {
                    stream.Load(reader);
                }
            }
            catch (YamlException ex)
            {
                ctx.Bag.Error(LoadCodes.YamlSyntax, ex.Message, ctx.File, (int)ex.Start.Line);
                return null;
            }
            catch (IOException ex)
            {
                ctx.Bag.Error(LoadCodes.FileMissing, ex.Message, ctx.File);
                return null;
            }
            catch (InvalidOperationException ex)
            {
                // YamlDotNet occasionally throws this instead of YamlException on malformed flow collections.
                ctx.Bag.Error(LoadCodes.YamlSyntax, "malformed YAML: " + ex.Message, ctx.File);
                return null;
            }

            if (stream.Documents.Count == 0)
            {
                return new YNode(null, string.Empty, ctx);
            }

            if (stream.Documents.Count > 1)
            {
                ctx.Bag.Error(LoadCodes.YamlSyntax, "only one YAML document per file is allowed", ctx.File);
            }

            return new YNode(stream.Documents[0].RootNode, string.Empty, ctx);
        }

        internal static string Display(string path, string? root)
        {
            string full = Path.GetFullPath(path);
            if (root != null)
            {
                string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(r, StringComparison.Ordinal))
                {
                    full = full.Substring(r.Length);
                }
            }

            return full.Replace(Path.DirectorySeparatorChar, '/');
        }

        // ------------------------------------------------------------------ registry & manifest

        private static SourceRecord? ReadSource(YNode node)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = m.RequiredString("id");
            m.Label(id);
            var classes = new List<SourceClass>();
            YNode classNode = m["class"];
            string? classText = classNode.AsString();
            if (classText == null)
            {
                m.Ctx.Bag.Error(LoadCodes.Required, "required field 'class' is missing", m.Ctx.File, m.Line, m.Path + ".class");
            }
            else
            {
                foreach (string part in classText.Split('/'))
                {
                    switch (part.Trim())
                    {
                        case "P1": classes.Add(SourceClass.P1); break;
                        case "P2": classes.Add(SourceClass.P2); break;
                        case "P3": classes.Add(SourceClass.P3); break;
                        case "R": classes.Add(SourceClass.R); break;
                        case "S": classes.Add(SourceClass.S); break;
                        case "T":
                            classNode.Error("VAL-S02", "tertiary sources (class T: encyclopedias, Wikipedia, Wikidata) are not sources and cannot be registered");
                            break;
                        default:
                            classNode.Error(LoadCodes.BadValue, "unknown source class '" + part + "' (expected P1, P2, P3, R, S or a span like P1/P2)");
                            break;
                    }
                }
            }

            IReadOnlyList<string> regions = new string[0];
            string? years = null;
            MapReader? coverage = m["coverage"].AsMap();
            if (coverage != null)
            {
                YNode regionNode = coverage["region"];
                regions = regionNode.Raw is YamlSequenceNode ? regionNode.AsStringList() : (regionNode.AsString() is string one ? new[] { one } : new string[0]);
                years = coverage["years"].AsString();
                coverage.Finish();
            }

            string bias = m["bias_ru"].AsString() ?? string.Empty;
            if (bias.Trim().Length == 0)
            {
                m.Ctx.Bag.Error("VAL-S01", "source must have a bias note (bias_ru); write «—» only after checking", m.Ctx.File, m.Line, m.Path + ".bias_ru");
            }

            var record = new SourceRecord
            {
                Id = id,
                Classes = classes,
                TitleOrig = m["title_orig"].AsString(),
                TitleRu = m.RequiredString("title_ru"),
                Composed = m["composed"].AsString(),
                CoverageRegions = regions,
                CoverageYears = years,
                BiasRu = bias,
                EditionPolicy = m["edition_policy"].AsString(),
                LicenceNote = m["licence_note"].AsString(),
                Review = RecordReader.ReadReview(m),
                Origin = new SourceLocation(m.Ctx.File, m.Line),
            };
            m.Finish();
            return record;
        }

        private static PackManifest? ReadManifest(YNode node, string directoryName)
        {
            MapReader? m = node.AsMap();
            if (m == null)
            {
                return null;
            }

            string id = m.RequiredString("id");
            if (id.Length != 0 && id != directoryName)
            {
                m["id"].Error(LoadCodes.BadId, "pack id '" + id + "' must equal its directory name '" + directoryName + "'");
            }

            GameDate start = m.Required("start_date", n => n.AsGameDate(), default(GameDate));
            var manifest = new PackManifest
            {
                Id = id,
                NameRu = m.RequiredString("name_ru"),
                Region = m.RequiredString("region"),
                Era = m.RequiredString("era"),
                StartDate = start,
                Version = m["version"].AsString() ?? "0.0.0",
                Description = m["description"].AsString(),
                Review = RecordReader.ReadReview(m),
            };
            m.Finish();
            return manifest;
        }
    }
}
