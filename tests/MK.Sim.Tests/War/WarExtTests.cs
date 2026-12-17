using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>war-ext: claims, the new casus belli, alliances and calls to arms, mercenaries, raids, danegeld, commands, hash.</summary>
public class WarExtTests
{
    private static WarRules R => WarWorld.Rules;

    private static WarExt Logic(WarWorld x) => WarExt.Of(x.W, TestPaths.Balance, R);

    [Fact]
    public void Claim_NeedsAClaim_ThenWinsTheTitle()
    {
        var x = WarWorld.Build();
        Assert.Contains("no claim", WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Claim, x.TB1, out _));
        x.W.Wars.Ext.Claims.Add(new ClaimRecord(x.A, x.TB1, true, x.W.Date));
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Claim, x.TB1, out CharacterId def));
        Assert.Equal(x.B, def);

        WarId war = WarDiplomacy.Declare(x.W, TestPaths.Balance, R, x.A, CasusBelli.Claim, x.TB1, def);
        Assert.Equal(1, WarDiplomacy.TargetCount(x.W, war));
        WarDiplomacy.MakePeace(x.W, TestPaths.Balance, R, war, WarOutcome.AttackerWon);
        Assert.Equal(x.A, x.W.Titles.Get(x.TB1).Holder);
    }

    [Fact]
    public void PrepareClaim_CostsGold_AndMaturesAfterMonths()
    {
        var x = WarWorld.Build();
        WarExt l = Logic(x);
        x.W.EnsureRuler(x.A).Gold = Fx.Zero;
        Assert.Contains("gold", l.CheckPrepareClaim(x.W, x.A, x.TB1));
        x.W.EnsureRuler(x.A).Gold = Fx.FromInt(1000);
        Assert.Null(l.CheckPrepareClaim(x.W, x.A, x.TB1));
        l.PrepareClaim(x.W, x.A, x.TB1);
        Assert.True(x.W.Rulers.Get(x.A).Gold < Fx.FromInt(1000));
        Assert.Single(x.W.Wars.Ext.Prep);
        Assert.Contains("pressed", l.CheckPrepareClaim(x.W, x.A, x.TB1));
    }

    [Fact]
    public void Conquest_NeedsTheCustom()
    {
        var x = WarWorld.Build();
        Assert.NotNull(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Conquest, x.TB1, out _));
    }

    [Fact]
    public void Retaliation_UsesTheGrievance_AndTakesTwoCountiesAtMost()
    {
        var x = WarWorld.Build();
        Assert.Contains("no grievance", WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Retaliation, x.KB, out _));
        x.W.Wars.Ext.Grievances.Add(new Grievance(x.A, x.B, x.W.Date.AddYears(5)));
        Assert.Null(WarDiplomacy.CheckDeclare(x.W, R, x.A, CasusBelli.Retaliation, x.KB, out CharacterId def));
        Assert.Equal(x.B, def);
        WarId war = WarDiplomacy.Declare(x.W, TestPaths.Balance, R, x.A, CasusBelli.Retaliation, x.KB, def);
        Assert.InRange(WarDiplomacy.TargetCount(x.W, war), 1, R.Ext.RetaliationTargets);
        Assert.Empty(x.W.Wars.Ext.Grievances);
    }

    [Fact]
    public void TreatyAlly_IsCalledToArms_AndAnAttackerCannotCallMarriageAllies()
    {
        var x = WarWorld.Build();
        CharacterId c = x.W.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("test.king_c"),
            Birth = GameDate.FromYmd(835, 1, 1),
            Faith = WarWorld.ChrUnited,
            Flags = CharacterFlags.Ruler,
            Health = Fx16.FromInt(7),
            Martial = 9,
        });
        TitleId tc = x.W.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.c"), Tier = TitleTier.County, Holder = c });
        x.W.Characters.Get(c).PrimaryTitle = tc;
        x.W.RebuildIndexes();
        x.W.Wars.Ext.Alliances.Add(new AllianceRecord(x.A, c, false, x.W.Date));
        WarId war = x.DeclareDeJure();
        Assert.Equal(WarSide.Attacker, x.W.Wars.DirectSide(war, c));

        var y = WarWorld.Build();
        CharacterId d = y.W.Characters.Create(new CharacterRow { ContentKey = Fnv1a64.Hash("test.king_d"), Birth = GameDate.FromYmd(835, 1, 1), Faith = WarWorld.ChrUnited, Flags = CharacterFlags.Ruler, Health = Fx16.FromInt(7) });
        TitleId td = y.W.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.d"), Tier = TitleTier.County, Holder = d });
        y.W.Characters.Get(d).PrimaryTitle = td;
        y.W.RebuildIndexes();
        y.W.Wars.Ext.Alliances.Add(new AllianceRecord(y.A, d, true, y.W.Date));
        WarId war2 = y.DeclareDeJure();
        Assert.Equal(WarSide.None, y.W.Wars.DirectSide(war2, d));
    }

    [Fact]
    public void Mercenaries_PriceAndUpkeep_FollowTheSpec()
    {
        var x = WarWorld.Build();
        WarExt.InitMarket(x.W, R, new List<WarbandDef>());
        Assert.Equal(4, x.W.Wars.Ext.Companies.Count);
        Assert.Contains("only at war", Logic(x).CheckHire(x.W, x.A, 0));
        WarbandDef def = x.W.Wars.Catalog.Defs[x.W.Wars.Ext.Companies[0].Def];
        Fx upkeep = Logic(x).CompanyUpkeep(x.W, x.A, def);
        Fx price = Logic(x).CompanyPrice(x.W, x.A, def);

        // 30 % of the annual upkeep at the retinue rate, then ×1,5: price = upkeep / 1,5 × 12 × 0,3.
        Fx expected = upkeep / R.Mercenaries.UpkeepMultiplier * 12 * R.Mercenaries.UpfrontShare;
        Assert.Equal(expected, price);
        Assert.Equal(Fx.FromRatio(3, 10), R.Mercenaries.UpfrontShare);
        Assert.Equal(3, R.Mercenaries.TermYears);
    }

    [Fact]
    public void Raids_AreForRaiderCustomsOnly()
    {
        var x = WarWorld.Build();
        Assert.True(Logic(x).CanRaid(x.W, x.B));
        Assert.False(Logic(x).CanRaid(x.W, x.A));
    }

    [Fact]
    public void Danegeld_PriceGrows_AndNeedsARaid()
    {
        var x = WarWorld.Build();
        WarExt l = Logic(x);
        Assert.Contains("no raid", l.CheckDanegeld(x.W, x.A, x.B));
        x.W.EnsureRuler(x.A).Md12 = Fx.FromInt(10);
        Fx first = l.DanegeldCost(x.W, x.A, x.B);
        x.W.Wars.Ext.Danegeld.Add(new DanegeldRecord(x.A, x.B, x.W.Date.AddYears(5)));
        Assert.Equal(first * R.Ext.DanegeldGrowth, l.DanegeldCost(x.W, x.A, x.B));
    }

    [Fact]
    public void NewCommands_EncodeDecode_RoundTrip()
    {
        var author = CharacterId.FromPacked((1UL << 32) | 7);
        var date = GameDate.FromYmd(867, 3, 1);
        var commands = new Command[]
        {
            new PrepareClaimCommand(author, TitleId.FromPacked((1UL << 32) | 5)) { ExecuteOn = date, Seq = 1 },
            new ProposeAllianceCommand(author, CharacterId.FromPacked((1UL << 32) | 9)) { ExecuteOn = date, Seq = 2 },
            new HireMercenaryCommand(author, 3) { ExecuteOn = date, Seq = 3 },
            new StartRaidCommand(author, CountyId.FromPacked((1UL << 32) | 11)) { ExecuteOn = date, Seq = 4 },
            new PayDanegeldCommand(author, CharacterId.FromPacked((1UL << 32) | 9)) { ExecuteOn = date, Seq = 5 },
            new DeclareWarCommand(author, CasusBelli.Retaliation, TitleId.FromPacked((1UL << 32) | 5)) { ExecuteOn = date, Seq = 6 },
        };

        foreach (Command c in commands)
        {
            string line = c.Encode();
            Command back = Command.Decode(line);
            Assert.Equal(c.GetType(), back.GetType());
            Assert.Equal(line, back.Encode());
        }
    }

    [Fact]
    public void ExtState_IsHashed()
    {
        var a = WarWorld.Build();
        var b = WarWorld.Build();
        Assert.Equal(a.W.ComputeHash(), b.W.ComputeHash());
        b.W.Wars.Ext.Claims.Add(new ClaimRecord(b.A, b.TB1, true, b.W.Date));
        Assert.NotEqual(a.W.ComputeHash(), b.W.ComputeHash());
    }

    [Fact]
    public void AiTemperament_IsStable_AndWithinBounds()
    {
        var x = WarWorld.Build();
        Fx t1 = Logic(x).Temperament(x.W, x.A);
        Fx t2 = Logic(x).Temperament(x.W, x.A);
        Assert.Equal(t1, t2);
        Assert.InRange(t1.Raw, R.Ext.TempMin.Raw, R.Ext.TempMax.Raw);
    }

    [Fact]
    public void DifficultyThresholds_AreOrdered()
    {
        Assert.True(R.Ext.AiThreshold[(int)AiDifficulty.Soft] > R.Ext.AiThreshold[(int)AiDifficulty.Normal]);
        Assert.True(R.Ext.AiThreshold[(int)AiDifficulty.Normal] > R.Ext.AiThreshold[(int)AiDifficulty.Cruel]);
    }
}
