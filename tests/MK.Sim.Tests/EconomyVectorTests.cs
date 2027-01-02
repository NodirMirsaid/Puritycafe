using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Tests;

/// <summary>
/// ECO-02 / ECO-03: the formulas of 11 §6.1–6.3, §6.6 reproduce the worked examples of 11 §6.8 (balance/tests/*.yaml)
/// within the tolerance of each vector (±2 %), and the building gains of 11 §5.3.
/// </summary>
public class EconomyVectorTests
{
    public static IEnumerable<object[]> IncomeVectors()
        => Directory.GetFiles(Path.Combine(TestPaths.BalanceDir, "tests"), "*.yaml")
            .Where(f => File.ReadAllText(f).Contains("schema: mk.balance.testvector/1"))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileName(f) });

    [Fact]
    public void ExamplesAAndBArePresent()
    {
        var names = IncomeVectors().Select(o => (string)o[0]).ToList();
        Assert.Contains("example_a_anjou_1066.yaml", names);
        Assert.Contains("example_b_normandy_1066.yaml", names);
    }

    [Theory]
    [MemberData(nameof(IncomeVectors))]
    public void IncomeVector_MatchesExpectedLines(string file)
    {
        var v = VectorScenario.Load(Path.Combine(TestPaths.BalanceDir, "tests", file));
        var economy = new EconomySystem(TestPaths.Balance);
        economy.Compute(v.World, v.World.Date);

        Assert.NotEmpty(v.Expectations);
        var failures = new List<string>();
        foreach (var e in v.Expectations)
        {
            Fx actual = e.Line switch
            {
                "county_income" => EconomyMath.CountyIncome(v.World, TestPaths.Balance, v.Counties[e.Subject]),
                _ => LedgerLine(economy, v.Rulers[e.Subject], e.Line),
            };
            Fx diff = Fx.Abs(actual - e.Value);
            Fx allowed = Fx.Abs(e.Value) * v.Tolerance;
            string msg = $"{e.Line}({e.Subject}): actual {actual.ToString(4)}, expected {e.Value} ±{v.Tolerance}";
            if (diff > allowed)
            {
                failures.Add(msg);
            }
        }

        Assert.True(failures.Count == 0, file + ":\n" + string.Join("\n", failures));
    }

    [Theory]
    [MemberData(nameof(IncomeVectors))]
    public void IncomeVector_SpecDeviationsAreDocumented(string file)
    {
        // Every corrected line keeps the spec number and an explanation (balance/README.md, "Расхождения").
        var v = VectorScenario.Load(Path.Combine(TestPaths.BalanceDir, "tests", file));
        foreach (var e in v.Expectations.Where(x => x.Spec.HasValue))
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Note), $"{e.Line}({e.Subject}) has 'spec' but no 'note'");
            Fx rel = Fx.Abs(e.Spec!.Value - e.Value) / Fx.Abs(e.Spec.Value);
            Assert.True(rel > v.Tolerance, $"{e.Line}({e.Subject}): spec value is within tolerance, drop the correction");
        }
    }

    [Fact]
    public void BuildingPayback_MatchesSpecTable()
    {
        string path = Path.Combine(TestPaths.BalanceDir, "tests", "buildings_payback_1066.yaml");
        var root = VectorScenario.LoadRoot(path);
        Assert.Equal("mk.balance.paybackvector/1", Scalar(root, "schema"));
        Fx tol = Fx.Parse(Scalar(root, "tolerance"));
        Fx tolAbs = Fx.Parse(Scalar(root, "tolerance_abs"));
        var refc = (YamlMappingNode)root.Children["reference_county"];
        BalanceTables b = TestPaths.Balance;

        Fx Income(string? building, int level)
        {
            var w = new World(1, GameDate.Parse(Scalar(root, "date")));
            CharacterId ruler = w.CreateCharacter(new CharacterRow { Stewardship = byte.Parse(Scalar(refc, "stewardship"), CultureInfo.InvariantCulture) });
            TitleId t = w.CreateTitle(new TitleRow { Tier = TitleTier.County, Holder = ruler });
            CountyId c = w.Counties.Create(new CountyRow
            {
                Title = t,
                Terrain = (byte)b.TerrainIndex(Scalar(refc, "terrain")),
                Development = byte.Parse(Scalar(refc, "development"), CultureInfo.InvariantCulture),
                Control = byte.Parse(Scalar(refc, "control"), CultureInfo.InvariantCulture),
            });
            var row = new HoldingRow { County = c, Kind = VectorScenario.Kind(Scalar(refc, "holding")) };
            if (building != null)
            {
                row.SetBuilding(0, HoldingRow.PackBuilding(b.BuildingIndex(building), level));
            }

            w.Counties.Get(c).SetHolding(0, w.Holdings.Create(row));
            var eco = new EconomySystem(b);
            eco.Compute(w, w.Date);
            Assert.True(eco.TryGetLedger(ruler, out RealmLedger l));
            return l.DomainIncome;
        }

        Fx baseline = Income(null, 0);
        var failures = new List<string>();
        var cases = (YamlSequenceNode)root.Children["cases"];
        Assert.NotEmpty(cases.Children);
        foreach (YamlMappingNode cs in cases.Children.Cast<YamlMappingNode>())
        {
            string id = Scalar(cs, "building");
            int level = int.Parse(Scalar(cs, "level"), CultureInfo.InvariantCulture);
            Fx expected = Fx.Parse(Scalar(cs, "gain_per_year"));
            Fx actual = (Income(id, level) - baseline) * 12;
            Fx allowed = Fx.Max(Fx.Abs(expected) * tol, tolAbs);
            if (Fx.Abs(actual - expected) > allowed)
            {
                failures.Add($"{id} {level}: actual {actual.ToString(3)}/year, expected {expected}");
            }

            Fx cost = EconomyMath.ConstructionCost(b, level, b.Economy.PriceIndexAt(1066), b.TerrainIndex("plains"), 0, 0);
            Assert.Equal(Fx.Parse(Scalar(cs, "cost")), Fx.FromInt(cost.RoundToInt()));
            Assert.InRange(cost / expected, Fx.Parse(Scalar(cs, "payback_years")) - Fx.FromRatio(1, 10), Fx.Parse(Scalar(cs, "payback_years")) + Fx.FromRatio(1, 10));
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static Fx LedgerLine(EconomySystem economy, CharacterId ruler, string line)
    {
        Assert.True(economy.TryGetLedger(ruler, out RealmLedger l), "no ledger for " + ruler);
        return line switch
        {
            "domain_raw" => l.DomainRaw,
            "domain_income" => l.DomainIncome,
            "vassal_income" => l.VassalIncome,
            "gross" => l.Gross,
            "paid_to_liege" => l.PaidToLiege,
            "retinue" => l.RetinueUpkeep,
            "levy" => l.LevyUpkeep,
            "court" => l.CourtUpkeep,
            "net_peace" => l.NetPeace,
            "net" => l.Net,
            _ => throw new InvalidOperationException("unknown line '" + line + "'"),
        };
    }

    private static string Scalar(YamlMappingNode m, string key) => ((YamlScalarNode)m.Children[key]).Value!;
}

/// <summary>Builds a world from a balance test vector (schema mk.balance.testvector/1, see balance/README.md).</summary>
internal sealed class VectorScenario
{
    private static readonly string[] Regiments = { "spearmen", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry", "siege_engines" };

    internal sealed record Expectation(string Line, string Subject, Fx Value, Fx? Spec, string? Note);

    public World World { get; private set; } = null!;

    public Fx Tolerance { get; private set; }

    public Dictionary<string, CharacterId> Rulers { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, CountyId> Counties { get; } = new(StringComparer.Ordinal);

    public List<Expectation> Expectations { get; } = new();

    internal static YamlMappingNode LoadRoot(string path)
    {
        var ys = new YamlStream();
        ys.Load(new StringReader(File.ReadAllText(path)));
        return (YamlMappingNode)ys.Documents[0].RootNode;
    }

    internal static HoldingKind Kind(string s) => s switch
    {
        "castle" => HoldingKind.Castle,
        "town" => HoldingKind.Town,
        "temple" => HoldingKind.Temple,
        "hillfort" => HoldingKind.Hillfort,
        "camp" => HoldingKind.Camp,
        _ => throw new InvalidOperationException("unknown holding kind " + s),
    };

    internal static VectorScenario Load(string path)
    {
        BalanceTables b = TestPaths.Balance;
        YamlMappingNode root = LoadRoot(path);
        Assert.Equal("mk.balance.testvector/1", S(root, "schema"));
        Assert.False(string.IsNullOrEmpty(S(root, "owner")));
        var v = new VectorScenario { Tolerance = Fx.Parse(S(root, "tolerance")) };
        var w = new World(1, GameDate.Parse(S(root, "date")));
        v.World = w;

        // Rulers first (lieges may be listed after vassals).
        var rulers = ((YamlSequenceNode)root.Children["rulers"]).Children.Cast<YamlMappingNode>().ToList();
        foreach (YamlMappingNode r in rulers)
        {
            CharacterId id = w.CreateCharacter(new CharacterRow
            {
                Stewardship = byte.Parse(S(r, "stewardship"), CultureInfo.InvariantCulture),
                Flags = CharacterFlags.Ruler,
            });
            v.Rulers.Add(S(r, "key"), id);
            ref RulerRow rr = ref w.EnsureRuler(id);
            if (r.Children.ContainsKey("court"))
            {
                rr.Court = Enum.Parse<CourtPomp>(S(r, "court"), ignoreCase: true);
            }

            if (r.Children.ContainsKey("tax_level"))
            {
                rr.TaxLevel = Enum.Parse<VassalContract>(S(r, "tax_level"), ignoreCase: true);
            }

            if (r.Children.ContainsKey("government"))
            {
                rr.Government = (byte)b.GovernmentIndex(S(r, "government"));
            }

            if (r.Children.ContainsKey("raised_levy"))
            {
                rr.RaisedLevy = int.Parse(S(r, "raised_levy"), CultureInfo.InvariantCulture);
            }

            if (r.Children.TryGetValue(new YamlScalarNode("retinue"), out YamlNode? ret))
            {
                foreach (var kv in ((YamlMappingNode)ret).Children)
                {
                    int k = Array.IndexOf(Regiments, ((YamlScalarNode)kv.Key).Value);
                    Assert.True(k >= 0, "unknown regiment " + kv.Key);
                    rr.SetRegiments((RegimentKind)k, byte.Parse(((YamlScalarNode)kv.Value).Value!, CultureInfo.InvariantCulture));
                }
            }

            if (r.Children.TryGetValue(new YamlScalarNode("titles"), out YamlNode? titles))
            {
                foreach (YamlScalarNode t in ((YamlSequenceNode)titles).Children.Cast<YamlScalarNode>())
                {
                    TitleTier tier = t.Value switch
                    {
                        "duchy" => TitleTier.Duchy,
                        "kingdom" => TitleTier.Kingdom,
                        "empire" => TitleTier.Empire,
                        _ => throw new InvalidOperationException("unknown tier " + t.Value),
                    };
                    TitleId tid = w.CreateTitle(new TitleRow { Tier = tier, Holder = id, Flags = TitleFlags.Titular });
                    w.Characters.Get(id).PrimaryTitle = tid;
                }
            }
        }

        foreach (YamlMappingNode r in rulers)
        {
            if (r.Children.ContainsKey("liege"))
            {
                w.SetLiege(v.Rulers[S(r, "key")], v.Rulers[S(r, "liege")]);
            }
        }

        foreach (YamlMappingNode c in ((YamlSequenceNode)root.Children["counties"]).Children.Cast<YamlMappingNode>())
        {
            CharacterId holder = v.Rulers[S(c, "holder")];
            TitleId t = w.CreateTitle(new TitleRow { Tier = TitleTier.County, Holder = holder });
            CountyId cid = w.Counties.Create(new CountyRow
            {
                Title = t,
                Terrain = (byte)b.TerrainIndex(S(c, "terrain")),
                Development = byte.Parse(S(c, "development"), CultureInfo.InvariantCulture),
                Control = byte.Parse(S(c, "control"), CultureInfo.InvariantCulture),
            });
            v.Counties.Add(S(c, "key"), cid);
            int slot = 0;
            foreach (YamlMappingNode h in ((YamlSequenceNode)c.Children["holdings"]).Children.Cast<YamlMappingNode>())
            {
                var row = new HoldingRow { County = cid, Kind = Kind(S(h, "kind")), Level = 1 };
                if (h.Children.TryGetValue(new YamlScalarNode("buildings"), out YamlNode? bs))
                {
                    int bslot = 0;
                    foreach (var kv in ((YamlMappingNode)bs).Children)
                    {
                        int line = b.BuildingIndex(((YamlScalarNode)kv.Key).Value!);
                        Assert.True(b.Buildings[line].CanBuildIn(row.Kind), kv.Key + " cannot be built in " + row.Kind);
                        row.SetBuilding(bslot++, HoldingRow.PackBuilding(line, int.Parse(((YamlScalarNode)kv.Value).Value!, CultureInfo.InvariantCulture)));
                    }
                }

                w.Counties.Get(cid).SetHolding(slot++, w.Holdings.Create(row));
            }
        }

        foreach (YamlMappingNode e in ((YamlSequenceNode)root.Children["expect"]).Children.Cast<YamlMappingNode>())
        {
            string line = S(e, "line");
            string subject = line == "county_income" ? S(e, "county") : S(e, "ruler");
            Fx? spec = e.Children.ContainsKey("spec") ? Fx.Parse(S(e, "spec")) : null;
            string? note = e.Children.ContainsKey("note") ? S(e, "note") : null;
            v.Expectations.Add(new Expectation(line, subject, Fx.Parse(S(e, "value")), spec, note));
        }

        Assert.Empty(WorldInvariants.Check(w));
        return v;
    }

    private static string S(YamlMappingNode m, string key)
        => m.Children.TryGetValue(new YamlScalarNode(key), out YamlNode? n) ? ((YamlScalarNode)n).Value! : throw new InvalidOperationException("missing key " + key);
}
