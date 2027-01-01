using MK.Content.Loading;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Sim.Tests;

/// <summary>Day-0 loader (SIM-16): bi-867 → World, HIST-001, refusal on blocking validation errors.</summary>
public class WorldLoaderTests
{
    private static readonly Lazy<LoadResult> Bi867 = new(() => ContentLoader.Load(TestPaths.ContentDir, "bi-867"));

    internal static LoadedWorld LoadBi867(ulong seed = 42)
        => WorldLoader.Build(Bi867.Value, TestPaths.Balance, TestPaths.Start867, new WorldLoadOptions { Seed = seed });

    /// <summary>The same world loaded with other balance tables: the rules bound at load (the Great Army) read them.</summary>
    internal static LoadedWorld LoadBi867(ulong seed, MK.Sim.Balance.BalanceTables balance)
        => WorldLoader.Build(Bi867.Value, balance, TestPaths.Start867, new WorldLoadOptions { Seed = seed });

    [Fact]
    public void Bi867_Loads_WithoutInvariantViolations()
    {
        LoadedWorld lw = LoadBi867();
        Assert.False(lw.Report.HasBlocking);
        Assert.Equal(GameDate.FromYmd(867, 1, 1), lw.World.Date);
        Assert.Empty(WorldInvariants.Check(lw.World));
    }

    [Fact]
    public void Bi867_ObjectCounts_MatchRecords()
    {
        ContentPack pack = Bi867.Value.Pack!;
        LoadedWorld lw = LoadBi867();
        World w = lw.World;

        Assert.Equal(pack.Characters.Count, w.Characters.Count + lw.DeferredCharacters);
        Assert.Equal(pack.Dynasties.Count, w.Dynasties.Count);
        Assert.Equal(pack.Houses.Count, w.Houses.Count - lw.ImplicitHouses);
        Assert.Equal(pack.Titles.Count + pack.Counties.Count, w.Titles.Count);
        Assert.Equal(pack.Counties.Count, w.Counties.Count);

        // 16 §1.3: a county with attested start sites (holdings.yaml) takes them instead of the assignment's holding list.
        var siteCounties = new HashSet<string>(StringComparer.Ordinal);
        int holdings = 0;
        foreach (HoldingSiteRecord site in pack.HoldingSites)
        {
            if (site.Start)
            {
                siteCounties.Add(site.County);
                holdings++;
            }
        }

        foreach (AssignmentRecord a in pack.Assignments)
        {
            if (!siteCounties.Contains(a.County))
            {
                holdings += a.Holdings.Count;
            }
        }

        Assert.Equal(holdings, w.Holdings.Count);
        Assert.Equal(pack.HoldingSites.Count, w.Sites.Sites.Count);
    }

    [Fact]
    public void Bi867_Hist001_EveryCharacterIsHistorical()
    {
        World w = LoadBi867().World;
        int count = 0;
        foreach (CharacterId id in w.Characters)
        {
            Assert.True((w.Characters.Get(id).Flags & CharacterFlags.Historical) != 0, id.ToString());
            Assert.NotEqual(0UL, w.Characters.Get(id).ContentKey);
            count++;
        }

        Assert.True(count > 0);
    }

    [Fact]
    public void Bi867_KeyRulersHoldTheirTitles()
    {
        LoadedWorld lw = LoadBi867();
        World w = lw.World;
        (string Ruler, string Title)[] expected =
        {
            ("ch.aethelred_i", "kgd.wessex"), ("ch.burgred", "kgd.mercia"), ("ch.aelle", "kgd.northumbria"),
            ("ch.edmund_ea", "kgd.east_anglia"), ("ch.causantin_i", "kgd.picts"), ("ch.rhodri_mawr", "dch.gwynedd"),
            ("ch.aed_findliath", "kgd.eriu"), ("ch.imar", "cty.york"),
        };

        foreach (var (ruler, title) in expected)
        {
            CharacterId c = lw.Character(ruler);
            Assert.False(c.IsNone, ruler);
            Assert.Equal(c, w.Titles.Get(lw.Title(title)).Holder);
            Assert.Equal(lw.Title(title), w.Characters.Get(c).PrimaryTitle);
            Assert.True(w.Rulers.Contains(c), ruler + " has no treasury");
            Assert.True(w.Rulers.Get(c).Gold > Fx.Zero, ruler + " starts with an empty treasury");
        }

        // held_by_liege: the county is in the liege's domain; a vassal county keeps its own holder and liege.
        Assert.Equal(lw.Character("ch.aethelred_i"), w.Titles.Get(lw.Title("cty.dorchester")).Holder);
        Assert.Equal(lw.Character("ch.wulfhere_wil"), w.Titles.Get(lw.Title("cty.wilton")).Holder);
        Assert.Equal(lw.Character("ch.aethelred_i"), w.Characters.Get(lw.Character("ch.wulfhere_wil")).Liege);
        Assert.Equal(lw.Character("ch.dungarth"), w.Titles.Get(lw.Title("cty.cornwall")).Holder);
        Assert.Equal(lw.Character("ch.aethelred_i"), w.Characters.Get(lw.Character("ch.dungarth")).Liege);

        // unorganized counties have no holder.
        Assert.True(w.Titles.Get(lw.Title("cty.orkney")).Holder.IsNone);

        // Dead genealogy records are in the world as dead characters.
        CharacterId aethelwulf = lw.Character("ch.aethelwulf");
        Assert.False(w.Characters.Get(aethelwulf).IsAlive);
        Assert.Equal(aethelwulf, w.Characters.Get(lw.Character("ch.alfred")).Father);
    }

    [Fact]
    public void Bi867_SameSeed_SameDay0Hash_DifferentSeed_DifferentHash()
    {
        Assert.Equal(LoadBi867(42).World.ComputeHash(), LoadBi867(42).World.ComputeHash());
        Assert.NotEqual(LoadBi867(42).World.ComputeHash(), LoadBi867(43).World.ComputeHash());
    }

    [Fact]
    public void RefusesPackWithBlockingErrors()
    {
        // _sample passes the loader but not the full HistoryValidator (content/README.md).
        var ex = Assert.Throws<WorldLoadException>(() => WorldLoader.Load(TestPaths.ContentDir, "_sample", TestPaths.Balance, TestPaths.Start867));
        Assert.NotNull(ex.Report);
        Assert.True(ex.Report!.HasBlocking);
        Assert.Contains("blocking validation error", ex.Message);
    }

    [Fact]
    public void RefusesGeneratedCharacter_Hist001()
    {
        LoadResult load = Bi867.Value;
        ContentPack pack = load.Pack!;
        CharacterRecord template = pack.Characters.First(c => c.Id == "ch.alfred");
        var characters = pack.Characters.ToList();
        characters.Add(template with { Id = "ch.generated_test", Category = CharacterCategory.Generated });
        ContentPack bad = pack with { Characters = characters };

        var ex = Assert.Throws<WorldLoadException>(() => WorldLoader.Build(bad, load.Sources, TestPaths.Balance, TestPaths.Start867));
        Assert.True(ex.Report!.HasBlocking);
        Assert.NotEmpty(ex.Report.WithCode("VAL-C18"));
    }

    [Fact]
    public void RefusesStartRulesOfAnotherEra()
    {
        StartRules other = BalanceLoader.ParseStartRules(File.ReadAllText(Path.Combine(TestPaths.BalanceDir, "start_867.yaml")).Replace("era: \"867\"", "era: \"1066\""), "x.yaml");
        Assert.Throws<WorldLoadException>(() => WorldLoader.Build(Bi867.Value, TestPaths.Balance, other));
    }

    [Fact]
    public void StartRules_RejectUnknownKey()
    {
        string yaml = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, "start_867.yaml")) + "\nextra: 1\n";
        Assert.Throws<BalanceLoadException>(() => BalanceLoader.ParseStartRules(yaml, "start_867.yaml"));
    }
}
