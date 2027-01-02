using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>Review of war-ext ([ИГРА] test data): fixes to casus belli, calls to arms, mercenary demand, raid capacity, danegeld.</summary>
public class WarExtReviewTests
{
    private static WarRules R => WarWorld.Rules;

    private static WarExt Logic(WarWorld x) => WarExt.Of(x.W, TestPaths.Balance, R);

    private static CharacterId Ruler(WarWorld x, string key, CharacterId liege, out TitleId county)
    {
        CharacterId c = x.W.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash(key),
            Birth = GameDate.FromYmd(835, 1, 1),
            Faith = WarWorld.ChrUnited,
            Flags = CharacterFlags.Ruler,
            Health = Fx16.FromInt(7),
            Martial = 9,
            Liege = liege,
        });
        county = x.W.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash(key + ".title"), Tier = TitleTier.County, Holder = c });
        x.W.Characters.Get(c).PrimaryTitle = county;
        x.W.RebuildIndexes();
        return c;
    }

    [Fact]
    public void Overthrow_NeedsAStrongClaim()
    {
        // 05 §15.5 №6: «Вы вассал с сильным притязанием на титул сеньора».
        var x = WarWorld.Build();
        CharacterId v = Ruler(x, "test.vassal", x.A, out _);
        x.W.Wars.Ext.Claims.Add(new ClaimRecord(v, x.KA, false, x.W.Date));
        Assert.Contains("strong claim", WarDiplomacy.CheckDeclare(x.W, R, v, CasusBelli.Overthrow, x.KA, out _));
        x.W.Wars.Ext.Claims.Clear();
        x.W.Wars.Ext.Claims.Add(new ClaimRecord(v, x.KA, true, x.W.Date));
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, v, CasusBelli.Overthrow, x.KA, out CharacterId def));
        Assert.Equal(x.A, def);
    }

    [Fact]
    public void Retaliation_TargetsTheNamedRealm()
    {
        var x = WarWorld.Build();
        x.W.Wars.Ext.Grievances.Add(new Grievance(x.A, x.B, x.W.Date.AddYears(5)));
        CharacterId c = Ruler(x, "test.other", CharacterId.None, out TitleId tc);
        Assert.Contains("target's realm", WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Retaliation, tc, out _));
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Retaliation, x.TB1, out CharacterId def));
        Assert.Equal(x.B, def);
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Retaliation, TitleId.None, out def));
        Assert.Equal(x.B, def);
        Assert.NotEqual(c, def);
    }

    [Fact]
    public void AllyOfBothLeaders_StaysOut_WithoutPenalty()
    {
        // 05 §15.3: the call is accepted only without a war against another ally.
        var x = WarWorld.Build();
        CharacterId c = Ruler(x, "test.both", CharacterId.None, out _);
        x.W.Wars.Ext.Alliances.Add(new AllianceRecord(x.A, c, false, x.W.Date));
        x.W.Wars.Ext.Alliances.Add(new AllianceRecord(x.B, c, false, x.W.Date));
        Fx prestige = x.W.EnsureRuler(c).Prestige;
        WarId war = x.DeclareDeJure();
        Assert.Equal(WarSide.None, x.W.Wars.DirectSide(war, c));
        Assert.Equal(2, x.W.Wars.Ext.Alliances.Count);
        Assert.Equal(prestige, x.W.Rulers.Get(c).Prestige);
    }

    [Fact]
    public void MercenaryDemand_IsCappedAsAWhole()
    {
        // 11 §7.3: Спрос = 1 + 0,1 × hired, Спрос ≤ 1,5.
        var x = WarWorld.Build();
        WarExt.InitMarket(x.W, R, new List<WarbandDef>());
        WarbandDef def = x.W.Wars.Catalog.Defs[x.W.Wars.Ext.Companies[0].Def];
        Fx calm = Logic(x).CompanyUpkeep(x.W, x.A, def);
        for (int i = 0; i < 20; i++)
        {
            x.W.Wars.Ext.Companies.Add(new CompanyRow { Def = 0, State = CompanyState.Hired });
        }

        Fx busy = Logic(x).CompanyUpkeep(x.W, x.A, def);
        Assert.Equal(calm * R.Mercenaries.DemandCap, busy);
    }

    [Fact]
    public void RaidLoot_NeverExceedsTheArmyCapacity()
    {
        // 11 §7.4: Ёмкость = 0,04 × men bounds the whole baggage of the raid.
        var x = WarWorld.Build();
        Assert.True(EconomyMath.CountyIncome(x.W, TestPaths.Balance, x.A2) > Fx.Zero);
        ArmyId army = x.Army(x.B, x.A2, 200);
        Fx cap = R.Ext.RaidCapacityPerMan * x.W.Armies.Get(army).Men;
        x.W.Wars.Ext.Raids.Add(new RaidRow { Army = army, Raider = x.B, Target = x.A2, Home = x.B1, Phase = RaidPhase.Out, Loot = cap, Began = x.W.Date });
        Logic(x).RaidDaily(x.W);
        Assert.Equal(cap, x.W.Wars.Ext.Raids[0].Loot);
        Assert.Equal(RaidPhase.Home, x.W.Wars.Ext.Raids[0].Phase);
    }

    [Fact]
    public void Danegeld_EscalatesForTheSameHouseOnly()
    {
        // 11 §7.4: n — the number of the danegeld paid to the same house of raiders; remembered past the 5-year truce.
        var x = WarWorld.Build();
        WarExt l = Logic(x);
        x.W.EnsureRuler(x.A).Md12 = Fx.FromInt(10);
        Fx first = l.DanegeldCost(x.W, x.A, x.B);
        CharacterId other = Ruler(x, "test.raider2", CharacterId.None, out _);
        x.W.Wars.Ext.Danegeld.Add(new DanegeldRecord(x.A, other, x.W.Date.AddYears(30)));
        Assert.Equal(first, l.DanegeldCost(x.W, x.A, x.B));
        x.W.Wars.Ext.Danegeld.Add(new DanegeldRecord(x.A, x.B, x.W.Date.AddYears(30)));
        Assert.Equal(first * R.Ext.DanegeldGrowth, l.DanegeldCost(x.W, x.A, x.B));
        Assert.True(R.Ext.DanegeldMemoryYears > R.Ext.DanegeldTruceYears);
    }
}
