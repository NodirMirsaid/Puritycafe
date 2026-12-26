using MK.Content.Loading;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Sim.Tests;

/// <summary>Day-0 loader on the 1066 start (content/bi-1066 + balance/start_1066.yaml).</summary>
public class Bi1066LoaderTests
{
    private static readonly Lazy<LoadResult> Bi1066 = new(() => ContentLoader.Load(TestPaths.ContentDir, "bi-1066"));

    private static readonly Lazy<StartRules> Start1066 = new(() => BalanceLoader.LoadStartRules(TestPaths.BalanceDir, "1066"));

    private static LoadedWorld Load(ulong seed = 42)
        => WorldLoader.Build(Bi1066.Value, TestPaths.Balance, Start1066.Value, new WorldLoadOptions { Seed = seed });

    [Fact]
    public void Bi1066_Loads_OnTheStartDate_WithoutInvariantViolations()
    {
        LoadedWorld lw = Load();
        Assert.False(lw.Report.HasBlocking);
        Assert.Equal(GameDate.FromYmd(1066, 9, 1), lw.World.Date);
        Assert.Empty(WorldInvariants.Check(lw.World));
        Assert.Equal(54, lw.World.Counties.Count);
    }

    [Fact]
    public void Bi1066_KeyRulersHoldTheirTitles()
    {
        LoadedWorld lw = Load();
        World w = lw.World;
        (string Ruler, string Title)[] expected =
        {
            ("ch.harold_ii", "kgd.england"), ("ch.malcolm_iii", "kgd.picts"), ("ch.harald_hardrada", "kgd.norway"),
            ("ch.william_nmd", "dch.normandy"), ("ch.morcar", "dch.northumbria"), ("ch.edwin", "dch.mercia"),
            ("ch.diarmait_mmb", "dch.laigin"), ("ch.toirdelbach", "dch.mumu"),
        };

        foreach (var (ruler, title) in expected)
        {
            CharacterId c = lw.Character(ruler);
            Assert.False(c.IsNone, ruler);
            Assert.Equal(c, w.Titles.Get(lw.Title(title)).Holder);
        }

        // held_by_liege: Wessex shires are in the king's domain; Bamburgh keeps its own holder under Morcar.
        Assert.Equal(lw.Character("ch.harold_ii"), w.Titles.Get(lw.Title("cty.wilton")).Holder);
        Assert.Equal(lw.Character("ch.oswulf_bam"), w.Titles.Get(lw.Title("cty.bamburgh")).Holder);
        Assert.Equal(lw.Character("ch.morcar"), w.Characters.Get(lw.Character("ch.oswulf_bam")).Liege);

        // Genealogy records are dead; Edward the Confessor died before the start.
        Assert.False(w.Characters.Get(lw.Character("ch.edward_confessor")).IsAlive);
        Assert.Equal(lw.Character("ch.godwine_earl"), w.Characters.Get(lw.Character("ch.harold_ii")).Father);
    }

    [Fact]
    public void Bi1066_SameSeed_SameDay0Hash()
    {
        Assert.Equal(Load(42).World.ComputeHash(), Load(42).World.ComputeHash());
        Assert.NotEqual(Load(42).World.ComputeHash(), Load(43).World.ComputeHash());
    }
}
