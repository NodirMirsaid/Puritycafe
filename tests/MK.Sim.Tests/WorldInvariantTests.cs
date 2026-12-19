using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;

namespace MK.Sim.Tests;

public class WorldInvariantTests
{
    // These tests edit rows directly to create broken states; rebuild the derived indexes first so that
    // only the targeted invariant fires (index consistency itself is covered by IndexTests).
    private static List<InvariantViolation> Check(World w)
    {
        w.RebuildIndexes();
        return WorldInvariants.Check(w);
    }

    private static void AssertSingle(World w, string code)
    {
        var v = Check(w);
        Assert.True(v.Count >= 1, "expected " + code + ", got none");
        Assert.All(v, x => Assert.Equal(code, x.Code));
    }

    [Fact]
    public void FixtureIsConsistent()
    {
        var (w, _) = WorldFixture.Build();
        Assert.Empty(Check(w));
        Assert.Equal(3, w.Characters.Count);
        Assert.Equal(6, w.Holdings.Count);
    }

    [Fact]
    public void DeletedFather_IsDangling()
    {
        var (w, h) = WorldFixture.Build();
        CharacterId child = w.Characters.Create(new CharacterRow { Birth = GameDate.FromYmd(866, 1, 1), Father = h.Vassal });
        w.Characters.Get(h.King).Liege = CharacterId.None; // keep other refs valid
        w.Titles.Get(h.CountyB).Holder = h.King;
        w.Characters.Delete(h.Vassal);
        var v = Check(w);
        var d = Assert.Single(v);
        Assert.Equal(InvariantCodes.Dangling, d.Code);
        Assert.Equal(child.ToString(), d.Entity);
        Assert.Contains("father", d.Message);
    }

    [Fact]
    public void ReusedSlot_IsStillDetectedAsDangling()
    {
        var (w, h) = WorldFixture.Build();
        CharacterId stale = h.Vassal;
        w.Titles.Get(h.CountyB).Holder = h.King;
        w.Characters.Delete(stale);
        CharacterId reused = w.Characters.Create(new CharacterRow { Birth = GameDate.FromYmd(860, 1, 1) });
        Assert.Equal(stale.Index, reused.Index);
        Assert.NotEqual(stale.Generation, reused.Generation);

        w.Characters.Get(h.Brother).PrimarySpouse = stale; // old handle stored somewhere
        var d = Assert.Single(Check(w));
        Assert.Equal(InvariantCodes.Dangling, d.Code);
        Assert.Contains("primary_spouse", d.Message);
    }

    [Fact]
    public void DeadHolder_IsReported()
    {
        var (w, h) = WorldFixture.Build();
        ref CharacterRow v = ref w.Characters.Get(h.Vassal);
        v.Flags |= CharacterFlags.Dead;
        v.Death = GameDate.FromYmd(866, 5, 1);
        AssertSingle(w, InvariantCodes.DeadHolder);
    }

    [Fact]
    public void DejureParentOfLowerTier_IsReported()
    {
        var (w, h) = WorldFixture.Build();
        w.Titles.Get(h.CountyB).DejureParent = h.CountyA;
        AssertSingle(w, InvariantCodes.Dejure);
    }

    [Fact]
    public void DejureCycle_IsReported()
    {
        var (w, _) = WorldFixture.Build();
        TitleId d1 = w.Titles.Create(new TitleRow { Tier = TitleTier.Duchy });
        TitleId d2 = w.Titles.Create(new TitleRow { Tier = TitleTier.Duchy, DejureParent = d1 });
        w.Titles.Get(d1).DejureParent = d2;
        var v = Check(w);
        Assert.Contains(v, x => x.Code == InvariantCodes.Dejure && x.Message == "de jure cycle");
    }

    [Fact]
    public void LiegeCycle_IsReportedForEachMember()
    {
        var (w, h) = WorldFixture.Build();
        w.Characters.Get(h.King).Liege = h.Vassal;
        var v = Check(w);
        Assert.Equal(2, v.Count(x => x.Code == InvariantCodes.LiegeCycle));
        Assert.All(v, x => Assert.Equal(InvariantCodes.LiegeCycle, x.Code));
    }

    [Fact]
    public void HoldingBackReferenceMismatch_IsReported()
    {
        var (w, h) = WorldFixture.Build();
        w.Holdings.Get(h.CastleA).County = h.B;
        var v = Check(w);
        Assert.NotEmpty(v);
        Assert.All(v, x => Assert.Equal(InvariantCodes.CountyLink, x.Code));
    }

    [Fact]
    public void CountyWithNonCountyTitle_IsReported()
    {
        var (w, h) = WorldFixture.Build();
        w.Counties.Get(h.A).Title = h.Kingdom;
        AssertSingle(w, InvariantCodes.CountyLink);
    }

    [Fact]
    public void ArmyWithoutOwner_IsMissingReference()
    {
        var (w, h) = WorldFixture.Build();
        w.Armies.Get(h.Army).Owner = CharacterId.None;
        AssertSingle(w, InvariantCodes.MissingReference);
    }

    [Fact]
    public void ArmyInDeletedCounty_IsDangling()
    {
        var (w, h) = WorldFixture.Build();
        CountyId c = w.Counties.Create(new CountyRow { Title = h.CountyB });
        w.Armies.Get(h.Army).Location = c;
        w.Counties.Delete(c);
        AssertSingle(w, InvariantCodes.Dangling);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(301)]
    public void StressOutOfRange_IsReported(short stress)
    {
        var (w, h) = WorldFixture.Build();
        w.Characters.Get(h.Brother).Stress = stress;
        AssertSingle(w, InvariantCodes.Range);
    }

    [Fact]
    public void HealthAndSkillRanges_AreReported()
    {
        var (w, h) = WorldFixture.Build();
        w.Characters.Get(h.Brother).Health = Fx16.FromInt(11);
        w.Characters.Get(h.Vassal).Learning = 31;
        var v = Check(w);
        Assert.Equal(2, v.Count);
        Assert.All(v, x => Assert.Equal(InvariantCodes.Range, x.Code));
    }

    [Fact]
    public void ReportIsDeterministic()
    {
        var (w1, h1) = WorldFixture.Build();
        var (w2, h2) = WorldFixture.Build();
        foreach (var (w, h) in new[] { (w1, h1), (w2, h2) })
        {
            w.Characters.Get(h.King).Liege = h.Vassal;
            w.Holdings.Get(h.CastleA).County = h.B;
            w.Characters.Get(h.Brother).Stress = 999;
        }

        Assert.Equal(Check(w1).Select(x => x.ToString()), Check(w2).Select(x => x.ToString()));
    }
}
