using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Balance;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>
/// Historical births, arrivals, marriages and deaths (12 §1.5.3, §1.5.4, §1.6). bi-867 has no births and
/// arrivals of its own yet, so the records of the _sample pack are put on top of it.
/// </summary>
public class HistoryTests
{
    private static readonly Lazy<LoadResult> Bi867 = new(() => ContentLoader.Load(TestPaths.ContentDir, "bi-867"));
    private static readonly Lazy<LoadResult> Sample = new(() => ContentLoader.Load(TestPaths.ContentDir, "_sample"));

    // The balance bundle without war.yaml (the war system off): a test of the life cycle alone, where a battle
    // death of a parent is not what is checked.
    private static readonly Lazy<BalanceTables> Peaceful = new(() =>
    {
        string Read(string name) => File.ReadAllText(Path.Combine(TestPaths.BalanceDir, name));
        BalanceTables b = BalanceLoader.Load(Read(BalanceLoader.EconomyFile), Read(BalanceLoader.HoldingsFile), Read(BalanceLoader.TerrainFile), Read(BalanceLoader.BuildingsFile), Read(BalanceLoader.GovernmentsFile));
        b.Succession = SuccessionLoader.LoadDirectory(TestPaths.BalanceDir);
        return b;
    });

    private static LoadedWorld LoadWithSampleHistory(bool peaceful = false)
    {
        ContentPack pack = Bi867.Value.Pack! with { BirthsArrivals = Sample.Value.Pack!.BirthsArrivals, NamePools = Sample.Value.Pack!.NamePools };
        return WorldLoader.Build(pack, Bi867.Value.Sources, peaceful ? Peaceful.Value : TestPaths.Balance, TestPaths.Start867, new WorldLoadOptions { Seed = 42 });
    }

    private static CharacterId ByKey(World w, string id)
    {
        ulong key = Fnv1a64.Hash(id);
        foreach (CharacterId c in w.Characters)
        {
            if (w.Characters.Get(c).ContentKey == key)
            {
                return c;
            }
        }

        return CharacterId.None;
    }

    private static Simulation Sim(LoadedWorld lw, LifeOptions options, bool peaceful = false)
        => new(lw.World, peaceful ? Peaceful.Value : TestPaths.Balance, new LifeSettings(LifeWorld.Tables(LifeWorld.Immortal), options, lw.Life)) { CheckInvariantsEveryTick = true };

    [Fact]
    public void Loader_ReadsBirthsArrivalsAndPools()
    {
        LoadedWorld lw = LoadWithSampleHistory();
        Assert.Equal(new[] { "ch.aethelflaed", "ch.edward_elder" }, lw.Life.Births.Select(b => b.Id).ToArray());
        Assert.Equal(new[] { "ch.guthrum", "ch.asser" }, lw.Life.Arrivals.Select(b => b.Id).ToArray());
        Assert.Equal("Этельфлед", lw.Life.Births[0].GivenName);
        Assert.True(lw.Life.Births[0].Female);
        Assert.Equal(870, lw.Life.Births[0].Target.Year);
        Assert.Equal(GameDate.FromYmd(851, 7, 1), lw.Life.Arrivals[0].Birth);
        Assert.Equal(871, lw.Life.Arrivals[0].Appears.Year);
        Assert.Equal(885, lw.Life.Arrivals[1].Appears.Year);
        Assert.NotEqual(0, lw.Life.Arrivals[0].Culture);
    }

    /// <summary>
    /// A marriage dated after the start that only the wife's record carries is still scheduled (once), and the
    /// historical births of the couple then follow (12 §1.5.3): Alfred and Ealhswith marry in 868, Æthelflæd follows.
    /// </summary>
    [Fact]
    public void MarriageLink_OnTheWifesRecordOnly_IsScheduled()
    {
        ContentPack basePack = Bi867.Value.Pack! with { BirthsArrivals = Sample.Value.Pack!.BirthsArrivals, NamePools = Sample.Value.Pack!.NamePools };
        var link = new SpouseLink { Id = "ch.alfred", Type = "marriage", From = EdtfParser.Parse("0868-05-01"), Reliability = Reliability.A };
        // bi-867 carries the marriage on both records since the Sprint 3 integration: keep it on the wife's side only.
        CharacterRecord[] chars = basePack.Characters.Select(c => c.Id == "ch.ealhswith" ? WithMarriage(c, link) : c.Id == "ch.alfred" ? WithoutMarriage(c) : c).ToArray();
        LoadedWorld lw = WorldLoader.Build(basePack with { Characters = chars }, Bi867.Value.Sources, TestPaths.Balance, TestPaths.Start867, new WorldLoadOptions { Seed = 42 });

        HistoricalMarriageEntry m = Assert.Single(lw.Life.Marriages);
        Assert.Equal(Fnv1a64.Hash("ch.alfred"), m.Husband);
        Assert.Equal(Fnv1a64.Hash("ch.ealhswith"), m.Wife);
        Assert.Equal(GameDate.FromYmd(868, 5, 1), m.On);

        Simulation sim = Sim(lw, new LifeOptions());
        sim.AdvanceTo(GameDate.FromYmd(871, 1, 1));
        Assert.Equal(ByKey(lw.World, "ch.ealhswith"), lw.World.Characters.Get(ByKey(lw.World, "ch.alfred")).PrimarySpouse);
        Assert.False(ByKey(lw.World, "ch.aethelflaed").IsNone);
    }

    private static CharacterRecord WithoutMarriage(CharacterRecord c)
        => c with { Spouses = new SpouseLink[0], Claims = c.Claims.Where(x => x.Field != "spouses").ToArray() };

    // The marriage link plus its claim (Asser ch. 29 tells of the marriage of 868 — the same locus as her parents' claims).
    private static CharacterRecord WithMarriage(CharacterRecord c, SpouseLink link)
    {
        Claim parent = c.Claims.First(x => x.Field == "father");
        return c with { Spouses = new[] { link }, Claims = c.Claims.Append(parent with { Field = "spouses", Value = link.Id, Note = null }).ToArray() };
    }

    /// <summary>A historical birth kept in characters.yaml (category historical_birth) is deferred at load and still enters play.</summary>
    [Fact]
    public void HistoricalBirth_FromCharactersYaml_IsScheduled()
    {
        BirthArrivalRecord b = Sample.Value.Pack!.BirthsArrivals.First(r => r.Id == "ch.aethelflaed");
        var rec = new CharacterRecord
        {
            Id = b.Id,
            Names = b.Names,
            Sex = b.Sex,
            Birth = b.BirthWindow!,
            Death = b.Death,
            Father = b.Father,
            Mother = b.Mother,
            House = b.House,
            Dynasty = b.Dynasty,
            Culture = b.Culture,
            Faith = b.Faith,
            Significance = null,
            Reliability = b.Reliability,
            Category = CharacterCategory.HistoricalBirth,
            Claims = b.Claims,
            Review = b.Review,
        };
        // bi-867 has its own births_arrivals.yaml (s3/names) with the same id: drop it so the record comes only from characters.yaml.
        ContentPack pack = Bi867.Value.Pack! with { Characters = Bi867.Value.Pack!.Characters.Append(rec).ToArray(), BirthsArrivals = new BirthArrivalRecord[0] };
        LoadedWorld lw = WorldLoader.Build(pack, Bi867.Value.Sources, TestPaths.Balance, TestPaths.Start867, new WorldLoadOptions { Seed = 42 });

        HistoricalBirthEntry e = Assert.Single(lw.Life.Births);
        Assert.Equal("ch.aethelflaed", e.Id);
        Assert.Equal("Этельфлед", e.GivenName);
        Assert.True(e.Female);
        Assert.Equal(870, e.Target.Year);
        Assert.True(ByKey(lw.World, "ch.aethelflaed").IsNone, "not on day 0");
    }

    [Fact]
    public void HistoricalBirth_RequiresTheMarriage()
    {
        // Without the marriage of 868 (removed from both records) the couple's historical births never happen.
        ContentPack basePack = Bi867.Value.Pack! with { BirthsArrivals = Sample.Value.Pack!.BirthsArrivals, NamePools = Sample.Value.Pack!.NamePools };
        CharacterRecord[] chars = basePack.Characters.Select(c => c.Id == "ch.alfred" || c.Id == "ch.ealhswith" ? WithoutMarriage(c) : c).ToArray();
        LoadedWorld lw = WorldLoader.Build(basePack with { Characters = chars }, Bi867.Value.Sources, TestPaths.Balance, TestPaths.Start867, new WorldLoadOptions { Seed = 42 });
        Simulation sim = Sim(lw, new LifeOptions());
        sim.AdvanceTo(GameDate.FromYmd(873, 1, 1));
        Assert.True(ByKey(lw.World, "ch.aethelflaed").IsNone, "Alfred and Ealhswith are not married: no birth");
        Assert.Equal(0, sim.Life!.Log.Count(LifeEventKind.HistoricalBirth));
    }

    [Fact]
    public void HistoricalBirths_HappenInTheirWindow_WhenParentsAreMarried()
    {
        // Without the war: the king leads his own host (Mobilization.MergeInto), and Alfred may fall at his
        // brother's side before 874; the births of a couple where both live are what this test pins.
        LoadedWorld lw = LoadWithSampleHistory(peaceful: true);
        World w = lw.World;
        CharacterId alfred = ByKey(w, "ch.alfred");
        CharacterId ealhswith = ByKey(w, "ch.ealhswith");
        Assert.True(w.Characters.Get(alfred).PrimarySpouse.IsNone);
        LifeRules.Marry(w, alfred, ealhswith);

        Simulation sim = Sim(lw, new LifeOptions(), peaceful: true);
        sim.AdvanceTo(GameDate.FromYmd(877, 1, 1));

        CharacterId aethelflaed = ByKey(w, "ch.aethelflaed");
        CharacterId edward = ByKey(w, "ch.edward_elder");
        Assert.False(aethelflaed.IsNone);
        Assert.False(edward.IsNone);
        ref CharacterRow a = ref w.Characters.Get(aethelflaed);
        Assert.Equal(870, a.Birth.Year);
        Assert.True(a.IsFemale);
        Assert.Equal(alfred, a.Father);
        Assert.Equal(ealhswith, a.Mother);
        Assert.Equal(w.Characters.Get(alfred).House, a.House);
        Assert.Equal("Этельфлед", w.Names[a.Name]);
        Assert.Equal("Этельфлед", lw.Name(aethelflaed));
        Assert.NotEqual(CharacterFlags.None, a.Flags & CharacterFlags.Historical);
        Assert.InRange(w.Characters.Get(edward).Birth.Year, 874, 875);
        Assert.Equal(2, sim.Life!.Log.Count(LifeEventKind.HistoricalBirth));

        // The game children of the couple never take the reserved names of pending historical children.
        ReadOnlySpan<CharacterId> kids = w.Indexes.ChildrenOf(w, alfred);
        for (int i = 0; i < kids.Length; i++)
        {
            ref CharacterRow k = ref w.Characters.Get(kids[i]);
            if ((k.Flags & CharacterFlags.Historical) == 0 && k.Name != 0)
            {
                Assert.NotEqual("Эдуард", w.Names[k.Name]);
            }
        }
    }

    [Fact]
    public void Arrivals_AppearLandless_InTheirYear()
    {
        LoadedWorld lw = LoadWithSampleHistory();
        Simulation sim = Sim(lw, new LifeOptions());
        sim.AdvanceTo(GameDate.FromYmd(871, 12, 31));
        CharacterId guthrum = ByKey(lw.World, "ch.guthrum");
        Assert.False(guthrum.IsNone);
        Assert.True(ByKey(lw.World, "ch.asser").IsNone);
        ref CharacterRow g = ref lw.World.Characters.Get(guthrum);
        Assert.Equal(GameDate.FromYmd(851, 7, 1), g.Birth);
        Assert.Equal(0, lw.World.Indexes.TitlesOf(lw.World, guthrum).Length);
        Assert.True(g.Liege.IsNone);
        Assert.Equal("Гутрум", lw.Name(guthrum));

        sim.AdvanceTo(GameDate.FromYmd(886, 1, 1));
        CharacterId asser = ByKey(lw.World, "ch.asser");
        Assert.False(asser.IsNone);
        Assert.Equal(885, sim.Life!.Log.Events.First(e => e.Subject == asser).Date.Year);
    }

    [Fact]
    public void OffMode_And_Switches_DisableHistory()
    {
        LoadedWorld off = LoadWithSampleHistory();
        Simulation simOff = Sim(off, new LifeOptions { Mode = HistoryMode.Off });
        simOff.AdvanceTo(GameDate.FromYmd(872, 1, 1));
        Assert.True(ByKey(off.World, "ch.guthrum").IsNone);

        LoadedWorld noArrivals = LoadWithSampleHistory();
        Simulation simNo = Sim(noArrivals, new LifeOptions { Mode = HistoryMode.Free, Arrivals = false });
        simNo.AdvanceTo(GameDate.FromYmd(872, 1, 1));
        Assert.True(ByKey(noArrivals.World, "ch.guthrum").IsNone);
    }

    [Fact]
    public void HistoricalDeaths_OnlyInChronicleWithOption_NeverThePlayer()
    {
        static (LifeWorld, LifeContent) Make(bool player)
        {
            LifeWorld lw = LifeWorld.Build();
            lw.W.Characters.Get(lw.Queen).ContentKey = Fnv1a64.Hash("test.queen");
            lw.W.Characters.Get(lw.King).ContentKey = Fnv1a64.Hash("test.king");
            if (player)
            {
                lw.W.Characters.Get(lw.King).Flags |= CharacterFlags.Player;
            }

            var content = new LifeContent { StartDate = lw.W.Date };
            content.NaturalDeaths.Add(new HistoricalDeathEntry { Key = Fnv1a64.Hash("test.queen"), On = GameDate.FromYmd(867, 3, 1) });
            content.NaturalDeaths.Add(new HistoricalDeathEntry { Key = Fnv1a64.Hash("test.king"), On = GameDate.FromYmd(867, 3, 1) });
            return (lw, content);
        }

        (LifeWorld a, LifeContent ca) = Make(false);
        a.Sim(LifeWorld.Tables(LifeWorld.Immortal), new LifeOptions { HistoricalDeaths = true }, ca).AdvanceTo(GameDate.FromYmd(867, 4, 1));
        Assert.False(a.W.Characters.Get(a.Queen).IsAlive);
        Assert.Equal(GameDate.FromYmd(867, 3, 1), a.W.Characters.Get(a.Queen).Death);

        (LifeWorld b, LifeContent cb) = Make(false);
        b.Sim(LifeWorld.Tables(LifeWorld.Immortal), new LifeOptions { Mode = HistoryMode.Free, HistoricalDeaths = true }, cb).AdvanceTo(GameDate.FromYmd(867, 4, 1));
        Assert.True(b.W.Characters.Get(b.Queen).IsAlive);

        (LifeWorld c, LifeContent cc) = Make(true);
        c.Sim(LifeWorld.Tables(LifeWorld.Immortal), new LifeOptions { HistoricalDeaths = true }, cc).AdvanceTo(GameDate.FromYmd(867, 4, 1));
        Assert.True(c.W.Characters.Get(c.King).IsAlive);
        Assert.False(c.W.Characters.Get(c.Queen).IsAlive);

        // play/fix (17 §7): with PlayerHistoricalDeath the player's own ruler dies on the historical day too
        // (Этельред I, April 871 — the realm passes to Альфред).
        (LifeWorld d, LifeContent cd) = Make(true);
        d.Sim(LifeWorld.Tables(LifeWorld.Immortal), new LifeOptions { HistoricalDeaths = true, PlayerHistoricalDeath = true }, cd).AdvanceTo(GameDate.FromYmd(867, 4, 1));
        Assert.False(d.W.Characters.Get(d.King).IsAlive);
        Assert.Equal(GameDate.FromYmd(867, 3, 1), d.W.Characters.Get(d.King).Death);
    }

    [Fact]
    public void HistoricalMarriage_HappensOnItsDay()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        lw.W.Characters.Get(lw.Queen).ContentKey = Fnv1a64.Hash("test.queen");
        lw.W.Characters.Get(lw.King).ContentKey = Fnv1a64.Hash("test.king");
        var content = new LifeContent { StartDate = lw.W.Date };
        content.Marriages.Add(new HistoricalMarriageEntry { Husband = Fnv1a64.Hash("test.king"), Wife = Fnv1a64.Hash("test.queen"), On = GameDate.FromYmd(868, 5, 1) });
        Simulation sim = lw.Sim(LifeWorld.Tables(t => { LifeWorld.Immortal(t); t.MatchmakingEnabled = false; }), null, content);
        sim.AdvanceTo(GameDate.FromYmd(868, 4, 30));
        Assert.True(lw.W.Characters.Get(lw.King).PrimarySpouse.IsNone);
        sim.AdvanceTo(GameDate.FromYmd(868, 5, 2));
        Assert.Equal(lw.Queen, lw.W.Characters.Get(lw.King).PrimarySpouse);
        Assert.Equal(lw.King, lw.W.Characters.Get(lw.Queen).PrimarySpouse);
    }

    [Theory]
    [InlineData("Хивел ап Рис", "Хивел")]
    [InlineData("Фланн мак Конайнг", "Фланн")]
    [InlineData("Маэл Сехнайлл мак Маэл Руанайд", "Маэл Сехнайлл")]
    [InlineData("Альфред", "Альфред")]
    [InlineData("Аэд Финдлиах", null)]
    public void ExtractGivenName_TakesOnlyAttestedParts(string ru, string? expected)
        => Assert.Equal(expected, LifeContent.ExtractGivenName(ru, Array.Empty<string>()));

    [Fact]
    public void ExtractGivenName_PrefersKnownNames()
        => Assert.Equal("Аэд", LifeContent.ExtractGivenName("Аэд Финдлиах", new[] { "Аэд", "Аэд Финд" }));
}
