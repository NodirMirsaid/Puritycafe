using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Sim.Tests;

/// <summary>
/// Doc 20 «Меню державы», wave M2 (§8.4): alliances of kin, the refusal of an ally, the tenure order, the vassal tax by
/// opinion, the spymaster, the free vassal of §9.5, the automatic council.
/// </summary>
public class PowerMenusM2Tests
{
    private static BalanceTables B => TestPaths.Balance;

    private static WarRules R => B.War!;

    private static (LoadedWorld Lw, Simulation Sim, World W) New(ulong seed = 42, bool player = true)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, B, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        if (player)
        {
            PlayerControl.SetPlayer(lw.World, lw.Character("ch.aethelred_i"));
        }

        return (lw, sim, sim.World);
    }

    private static CharacterId Wessex(LoadedWorld lw) => lw.Character("ch.aethelred_i");

    private static CharacterId Dungarth(LoadedWorld lw) => lw.Character("ch.dungarth");

    // Moves the opinion of «who» about «about» to exactly «value» (the same total the dues and the consent read).
    private static void SetOpinion(World w, CharacterId who, CharacterId about, int value)
    {
        w.Roleplay.SetRegard(who, about, RegardKind.Sway, 0, w.Date.AddYears(5));
        w.Roleplay.SetRegard(who, about, RegardKind.Sway, value - RoleplayOpinion.Total(w, who, about), w.Date.AddYears(5));
        Assert.Equal(value, RoleplayOpinion.Total(w, who, about));
    }

    // ---------------------------------------------------------------- 5.4: alliances

    [Fact]
    public void KinRealm_SiblingMarriage_Wessex867()
    {
        var (lw, _, w) = New();
        CharacterId wessex = Wessex(lw);
        CharacterId mercia = lw.Character("ch.burgred");
        AllianceRecord a = Assert.Single(w.Wars.Ext.Alliances, x => (x.A == wessex && x.B == mercia) || (x.A == mercia && x.B == wessex));
        Assert.True(a.Marriage);
        Assert.Equal(853, a.Since.Year); // ASC 853: Æthelswith, the sister of Æthelred, weds Burgred
        Assert.True(WarExt.AreAllied(w, wessex, mercia));
        Assert.Equal(1, WarExt.AllianceCount(w.Wars.Ext, wessex));

        // A treaty with the same man on top of the marriage is still one ally.
        w.Wars.Ext.Alliances.Add(new AllianceRecord(a.B, a.A, false, w.Date));
        Assert.Equal(1, WarExt.AllianceCount(w.Wars.Ext, wessex));
    }

    [Fact]
    public void AllyRefusal_GivesNegativeOpinion()
    {
        var (lw, _, w) = New(player: false);
        CharacterId caller = lw.Character("ch.burgred");
        CharacterId partner = lw.Character("ch.rhodri_mawr");
        CharacterId enemy = lw.Character("ch.edmund_ea");
        w.Wars.Ext.Alliances.Clear();
        w.Wars.Ext.Alliances.Add(new AllianceRecord(caller, partner, false, w.Date));
        w.Roleplay.SetRegard(partner, caller, RegardKind.Sway, -90, w.Date.AddYears(1));
        WarExt x = WarExt.Of(w, B, R);
        Assert.True(x.Opinion(w, partner, caller) < R.Ext.CallMinOpinion);
        int before = x.Opinion(w, caller, partner);

        WarDiplomacy.Declare(w, B, R, caller, CasusBelli.Retaliation, w.Characters.Get(enemy).PrimaryTitle, enemy);

        OpinionMod m = Assert.Single(w.Wars.Ext.Opinions, o => o.From == caller && o.To == partner);
        Assert.Equal(-30, m.Value);
        Assert.Equal(w.Date.AddYears(R.Ext.RefuseOpinionYears), m.Until);
        Assert.Equal(before - 30, x.Opinion(w, caller, partner));
        Assert.False(WarExt.AreAllied(w, caller, partner));
    }

    [Fact]
    public void ChronicleAlliance_DoesNotDrawWessexIntoAHostWar_BeforeItsDay()
    {
        var (lw, _, w) = New(player: false);
        CharacterId wessex = Wessex(lw);
        CharacterId mercia = lw.Character("ch.burgred");
        SetOpinion(w, wessex, mercia, 60);
        w.Wars.ChronicleMode = true;
        CharacterId host = lw.Character("ch.imar");
        WarId war = WarDiplomacy.Declare(w, B, R, host, CasusBelli.Conquest, w.Characters.Get(mercia).PrimaryTitle, mercia);
        Assert.Equal(WarSide.None, w.Wars.DirectSide(war, wessex));
        Assert.True(WarExt.AreAllied(w, wessex, mercia)); // no refusal: the alliance stands
        Assert.DoesNotContain(w.Wars.Ext.Opinions, o => o.From == mercia && o.To == wessex);

        // The same call against anybody else is answered.
        WarId other = WarDiplomacy.Declare(w, B, R, lw.Character("ch.edmund_ea"), CasusBelli.Retaliation, w.Characters.Get(mercia).PrimaryTitle, mercia);
        Assert.Equal(WarSide.Defender, w.Wars.DirectSide(other, wessex));
    }

    // ---------------------------------------------------------------- 3.4: tenure

    private static CountyId Of(World w, CharacterId holder, CountyTenure t, bool capital = false)
    {
        foreach (CountyId c in w.Counties)
        {
            if (Construction.CountyHolder(w, c) == holder && w.Counties.Get(c).Tenure == t && RealmSetup.IsKeptCounty(w, holder, c) == capital)
            {
                return c;
            }
        }

        return CountyId.None;
    }

    [Fact]
    public void SetCountyTenure_RefusalsAndCooldown()
    {
        var (lw, sim, w) = New();
        CharacterId king = Wessex(lw);
        CountyId capital = Of(w, king, CountyTenure.Direct, true);
        CountyId c = Of(w, king, CountyTenure.Direct);
        Assert.False(capital.IsNone || c.IsNone);
        string? Why(CountyId at, CountyTenure t) => new SetCountyTenureCommand(king, at, t).Validate(w, B);

        Assert.Equal("the capital stays in the domain", Why(capital, CountyTenure.Abstract));
        Assert.Equal("the county is already held this way", Why(c, CountyTenure.Direct));
        Assert.Equal("author does not hold the county", Why(lw.County("cty.cornwall"), CountyTenure.Direct));
        Assert.Equal("author does not hold the county", new SetCountyTenureCommand(lw.Character("ch.burgred"), c, CountyTenure.Abstract).Validate(w, B));
        Assert.Null(Why(c, CountyTenure.Abstract));

        // A construction of the ruler in the county keeps it in the domain until it is done.
        HoldingId holding = HoldingId.None;
        foreach (HoldingId h in w.Holdings)
        {
            holding = w.Holdings.Get(h).County == c ? h : holding;
        }

        w.Works.Projects.Add(new BuildProject { Id = 900, Kind = ProjectKind.Build, Holding = holding, County = c });
        Assert.Equal("a construction of the author runs in the county", Why(c, CountyTenure.Abstract));
        w.Works.Projects.Clear();

        sim.Submit(new SetCountyTenureCommand(king, c, CountyTenure.Abstract));
        sim.Tick();
        Assert.Equal(CountyTenure.Abstract, w.Counties.Get(c).Tenure);
        GameDate done = w.Counties.Get(c).TenureChangedOn;
        Assert.Equal("the tenure was changed lately; " + done.AddMonths(12), Why(c, CountyTenure.Direct));
        w.Date = done.AddMonths(12).AddDays(-1);
        Assert.NotNull(Why(c, CountyTenure.Direct));
        w.Date = done.AddMonths(12);
        Assert.Null(Why(c, CountyTenure.Direct));

        // Over ten counties of the domain nothing more can be taken.
        foreach (TitleId t in w.Titles)
        {
            if (SetCountyTenureCommand.DomainCounties(w, king) >= B.Economy.DomainLimitAbsoluteMax)
            {
                break;
            }

            CountyId other = w.Titles.Get(t).Tier == TitleTier.County ? RealmSetup.CountyOfTitle(w, t) : CountyId.None;
            if (w.Counties.Contains(other) && other != c && Construction.CountyHolder(w, other) != king)
            {
                w.SetTitleHolder(t, king);
                w.Counties.Get(other).Tenure = CountyTenure.Direct;
            }
        }

        Assert.Equal("the domain is at its absolute cap; 10", Why(c, CountyTenure.Direct));
    }

    [Theory]
    [InlineData(CountyTenure.Abstract)]
    [InlineData(CountyTenure.Direct)]
    public void SetCountyTenure_ForecastIsTheNextLedger(CountyTenure to)
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CountyId c = Of(w, king, to == CountyTenure.Abstract ? CountyTenure.Direct : CountyTenure.Abstract);
        if (c.IsNone)
        {
            c = Of(w, king, CountyTenure.Direct);
            w.Counties.Get(c).Tenure = CountyTenure.Abstract;
        }

        var eco = new EconomySystem(B);
        eco.Preview(w, w.Date);
        Assert.True(eco.TryGetLedger(king, out RealmLedger was));
        ulong hash = w.ComputeHash();
        TenureQuote q = TenureQuote.Of(w, B, king, c, to);
        Assert.Equal(hash, w.ComputeHash()); // the forecast leaves no trace
        byte control = w.Counties.Get(c).Control;

        var cmd = new SetCountyTenureCommand(king, c, to);
        Assert.Null(cmd.Validate(w, B));
        cmd.Apply(w, B);
        Assert.Equal(control - q.ControlHit, w.Counties.Get(c).Control);
        Assert.Equal(to == CountyTenure.Direct ? 10 : 0, q.ControlHit);
        eco.Preview(w, w.Date);
        Assert.True(eco.TryGetLedger(king, out RealmLedger now));
        Assert.Equal(q.DeltaTotal, now.NetPeace - was.NetPeace);
        Assert.Equal(q.DomainAfter, now.DomainCounties);
        Assert.Equal(q.DomainBefore + (to == CountyTenure.Direct ? 1 : -1), q.DomainAfter);
        Assert.Equal(q.MultiplierAfter, now.DomainLimitMultiplier);
        Assert.Equal(q.LevyAfter, Mobilization.RealmLevyMen(w, B, R, king));
    }

    [Fact]
    public void SetCountyTenure_TwoRunsSameHash_AndTheJournalReplays()
    {
        ulong Run()
        {
            var (lw, sim, w) = New();
            CharacterId king = Wessex(lw);
            sim.Submit(new SetCountyTenureCommand(king, Of(w, king, CountyTenure.Direct), CountyTenure.Abstract));
            sim.AdvanceDays(400);
            return w.ComputeHash();
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void AddMonths_KeepsTheDay_OrTakesTheLastOne()
    {
        Assert.Equal(GameDate.FromYmd(868, 1, 15), GameDate.FromYmd(867, 1, 15).AddMonths(12));
        Assert.Equal(GameDate.FromYmd(867, 2, 28), GameDate.FromYmd(867, 1, 31).AddMonths(1));
        Assert.Equal(GameDate.FromYmd(868, 2, 29), GameDate.FromYmd(867, 11, 30).AddMonths(3));
    }

    // ---------------------------------------------------------------- 4.3: the vassal tax by opinion

    [Theory]
    [InlineData(-60, 60)]
    [InlineData(-50, 60)]
    [InlineData(-49, 85)]
    [InlineData(-1, 85)]
    [InlineData(0, 100)]
    [InlineData(49, 100)]
    [InlineData(50, 110)]
    [InlineData(55, 110)]
    public void VassalShare_OpinionMultiplier(int opinion, int percent)
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId vassal = lw.Character("ch.aethelwulf_brk");
        SetOpinion(w, vassal, king, opinion);
        Fx share = VassalContracts.TaxShare(w, B, Fx.FromInt(100), vassal, king, out Fx m);
        Assert.Equal(Fx.FromRatio(percent, 100), m);
        Fx rate = B.Government(w.Rulers.Get(king).Government).VassalTax[(int)w.Rulers.Get(king).TaxLevel];
        Assert.Equal(Fx.FromInt(100) * rate * m, share);

        // The pulse pays exactly that.
        var eco = new EconomySystem(B);
        eco.Preview(w, w.Date);
        Assert.True(eco.TryGetLedger(vassal, out RealmLedger l));
        Assert.Equal(VassalContracts.TaxShare(w, B, l.Gross, vassal, king, out _), l.PaidToLiege);
    }

    // ---------------------------------------------------------------- 6.4: the spymaster

    private static CharacterId SeatSpymaster(World w, CharacterId ruler, CharacterId man, int shadow, CouncilTask task)
    {
        w.Characters.Get(man).Intrigue = (byte)shadow;
        ref RulerRow r = ref w.Rulers.Get(ruler);
        for (int k = 0; k < RulerRow.CouncilSeats; k++)
        {
            CouncilSeat other = r.GetSeat((CouncilSeatKind)k);
            if (other.Member == man)
            {
                r.SetSeat((CouncilSeatKind)k, default);
            }
        }

        CouncilSeat seat = r.GetSeat(CouncilSeatKind.Spymaster);
        seat.Member = man;
        seat.Task = task;
        r.SetSeat(CouncilSeatKind.Spymaster, seat);
        return man;
    }

    [Fact]
    public void SchemeDefence_IncludesSpymaster()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId alfred = lw.Character("ch.alfred");
        w.Rulers.Get(king).SetSeat(CouncilSeatKind.Spymaster, default);
        int bare = SchemeSystem.DefenceOf(w, king).Total;
        SeatSpymaster(w, king, alfred, 13, CouncilTask.None);
        SchemeDefence d = SchemeSystem.DefenceOf(w, king);
        Assert.Equal(6, d.Spymaster);
        Assert.Equal(0, d.Watch);
        Assert.Equal(bare + 6, d.Total);
        SeatSpymaster(w, king, alfred, 13, CouncilTask.GuardCourt);
        d = SchemeSystem.DefenceOf(w, king);
        Assert.Equal(6, d.Watch);
        Assert.Equal(bare + 12, d.Total);

        // A scheme against him is drafted with the same number; more defence is less chance and more risk.
        SchemeRow s = SchemeSystem.Draft(w, lw.Character("ch.aethelwulf_brk"), king, CharacterId.None, SchemeKinds.Conspiracy);
        Assert.Equal(d.Total, s.Defence);
    }

    private static SchemeRow Plot(World w, CharacterId owner, CharacterId target, int id, byte months = 12)
    {
        SchemeRow s = SchemeSystem.Draft(w, owner, target, CharacterId.None, SchemeKinds.Conspiracy);
        s.Id = id;
        s.Months = months;
        w.Roleplay.Schemes.Add(s);
        return s;
    }

    private static void QuietAi(World w)
    {
        w.Roleplay.Schemes.Clear();
        w.Roleplay.Secrets.Clear();
    }

    [Fact]
    public void GuardCourt_DetectsBeforeMidpoint()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId plotter = lw.Character("ch.aethelwulf_brk");
        SeatSpymaster(w, king, lw.Character("ch.alfred"), 20, CouncilTask.GuardCourt);
        Assert.Equal(40, (Spies.GuardChance(Spies.Rules(w), 20) * 100).RoundToInt()); // Тень 20 × 0,02 = 40 %
        int guarded = 0;
        int idle = 0;
        for (int id = 1000; id < 1200; id++)
        {
            QuietAi(w);
            SchemeRow s = Plot(w, plotter, king, id);
            s.Risk = 0; // only the guard can find it
            w.RpLog.Plots.Clear();
            for (int m = 0; m < 5 && w.Roleplay.Schemes.Contains(s); m++)
            {
                SchemeSystem.Monthly(w);
            }

            if (!w.Roleplay.Schemes.Contains(s))
            {
                PlotNote n = Assert.Single(w.RpLog.Plots);
                Assert.Equal(PlotNoteKind.Found, n.Kind);
                Assert.True(n.ByGuard);
                guarded++;
            }
        }

        SeatSpymaster(w, king, lw.Character("ch.alfred"), 20, CouncilTask.None);
        for (int id = 1000; id < 1200; id++)
        {
            QuietAi(w);
            SchemeRow s = Plot(w, plotter, king, id);
            s.Risk = 0;
            for (int m = 0; m < 5; m++)
            {
                SchemeSystem.Monthly(w);
            }

            idle += w.Roleplay.Schemes.Contains(s) ? 0 : 1;
        }

        Assert.Equal(0, idle);
        Assert.InRange(guarded, 160, 200); // 1 − 0,6^5 = 92 % of 200
    }

    [Fact]
    public void DiscoveryRisk_IsForTheWholeTerm_NotForAMonth()
    {
        // 18 §7.1: Risk % over the whole term. Until layout 12 a scheme of risk 30 was found in its first month every time.
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        w.Rulers.Get(king).SetSeat(CouncilSeatKind.Spymaster, default);
        int found = 0;
        int first = 0;
        for (int id = 1000; id < 1400; id++)
        {
            QuietAi(w);
            SchemeRow s = Plot(w, lw.Character("ch.aethelwulf_brk"), king, id);
            s.Risk = 30;
            w.RpLog.Plots.Clear();
            for (int m = 0; m < 12 && w.Roleplay.Schemes.Contains(s); m++)
            {
                SchemeSystem.Monthly(w);
                first += m == 0 && !w.Roleplay.Schemes.Contains(s) ? 1 : 0;
            }

            found += w.RpLog.Plots.Exists(p => p.Kind == PlotNoteKind.Found) ? 1 : 0;
        }

        Assert.InRange(found, 70, 140); // 1 − (1 − 0,025)^12 = 26 % of 400
        Assert.InRange(first, 1, 30);
    }

    [Fact]
    public void FindSecret_NoSecret_NothingFound()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId target = lw.Character("ch.aethelwulf_brk");
        var texts = new List<string>();
        for (int id = 1; id <= 60; id++)
        {
            QuietAi(w);
            SchemeRow s = SchemeSystem.Draft(w, king, target, CharacterId.None, SchemeKinds.FindSecret);
            s.Id = 5000 + id;
            s.Power = 200;
            s.Risk = 0;
            w.Roleplay.Schemes.Add(s);
            for (int m = 0; m < 12 && w.Roleplay.Schemes.Contains(s); m++)
            {
                SchemeSystem.Monthly(w);
            }

            Assert.Empty(w.Roleplay.Secrets); // no secret is invented
        }

        foreach (RpToast t in w.RpLog.Toasts)
        {
            texts.Add(t.TextRu);
        }

        Assert.Contains(texts, t => t.StartsWith("Ничего не нашли: ", StringComparison.Ordinal));
        Assert.DoesNotContain(texts, t => t.StartsWith("Замысел удался: ", StringComparison.Ordinal));
    }

    [Fact]
    public void FindSecrets_LearnsARealOne_AndCreatesNothing()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId about = lw.Character("ch.aethelwulf_brk");
        CharacterId stranger = lw.Character("ch.burgred");
        SeatSpymaster(w, king, lw.Character("ch.alfred"), 20, CouncilTask.FindSecrets);
        QuietAi(w);
        void Months(int n)
        {
            for (int m = 0; m < n; m++)
            {
                Spies.Monthly(w);
                w.Date = w.Date.AddMonths(1);
            }
        }

        Months(24);
        Assert.Empty(w.Roleplay.Secrets);
        Assert.Equal(0, w.RpLog.Metrics.SecretsFound);

        var mine = new SecretRow { Id = 1, About = about, Kind = 1, Severity = 1, Created = w.Date };
        var far = new SecretRow { Id = 2, About = stranger, Kind = 1, Severity = 1, Created = w.Date };
        w.Roleplay.Secrets.Add(mine);
        w.Roleplay.Secrets.Add(far);
        Months(60); // 20 % a month
        Assert.True(mine.IsKnownBy(king));
        Assert.False(far.IsKnownBy(king)); // another realm is out of reach
        Assert.Equal(2, w.Roleplay.Secrets.Count);
        Assert.Equal(1, w.RpLog.Metrics.SecretsFound);
    }

    [Fact]
    public void Spies_WithoutTheTasks_ChangeNothingAndDrawNothing()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        SeatSpymaster(w, king, lw.Character("ch.alfred"), 20, CouncilTask.None);
        w.Roleplay.Secrets.Add(new SecretRow { Id = 1, About = lw.Character("ch.aethelwulf_brk"), Kind = 1, Severity = 1, Created = w.Date });
        ulong before = w.ComputeHash();
        for (int i = 0; i < 50; i++)
        {
            Spies.Monthly(w);
        }

        Assert.Equal(before, w.ComputeHash());
        SchemeRow s = Plot(w, lw.Character("ch.aethelwulf_brk"), king, 77);
        s.Elapsed = 5;
        Assert.False(Spies.GuardFinds(w, s));
        Assert.False(Spies.Noticed(w, king, s));
    }

    [Fact]
    public void RoleplayYaml_EqualsTheDefaults()
    {
        RoleplayRules file = B.Roleplay!;
        var code = new RoleplayRules();
        foreach (System.Reflection.PropertyInfo p in typeof(RoleplayRules).GetProperties())
        {
            Assert.Equal(p.GetValue(code), p.GetValue(file));
        }

        string yaml = File.ReadAllText(Path.Combine(TestPaths.BalanceDir, "roleplay.yaml"));
        Assert.ThrowsAny<Exception>(() => BalanceLoader.ParseRoleplay(yaml.Replace("seek_k:", "seek_kk:", StringComparison.Ordinal), "x"));
        Assert.ThrowsAny<Exception>(() => BalanceLoader.ParseRoleplay(yaml.Replace("guard_k: 0.02", "guard_k: 7", StringComparison.Ordinal), "x"));
    }

    [Fact]
    [Trait("Category", "slow")]
    public void RoleplayAiBalance_TheCourtPlotsAgainstThePlayer()
    {
        // 20 §6.4, §8.4: ten years of five seeds; the medians of schemes against the player and of the found ones are not 0.
        var against = new List<int>();
        var found = new List<int>();
        for (ulong seed = 42; seed < 47; seed++)
        {
            var (_, sim, w) = New(seed);
            sim.AdvanceDays(3653);
            against.Add(w.RpLog.Metrics.SchemesAgainstPlayer);
            found.Add(w.RpLog.Metrics.AgainstPlayerDiscovered);
            Assert.True(w.RpLog.Metrics.SchemesAgainstPlayer <= 10, "too many schemes: " + w.RpLog.Metrics.SchemesAgainstPlayer);
        }

        against.Sort();
        found.Sort();
        Assert.True(against[2] >= 2, "schemes against the player: " + string.Join(", ", against));
        Assert.True(found[2] >= 1, "discovered: " + string.Join(", ", found));
    }

    // ---------------------------------------------------------------- 9.5: the free vassal

    [Fact]
    public void Cornwall_IsFree_AndNobodyElse()
    {
        var (lw, _, w) = New();
        CharacterId d = Dungarth(lw);
        Assert.True(VassalContracts.IsFree(w, d));
        Assert.Equal(Wessex(lw), w.Characters.Get(d).Liege);
        foreach (CharacterId r in w.Rulers)
        {
            Assert.Equal(r == d ? VassalAutonomy.Free : VassalAutonomy.Ordinary, w.Rulers.Get(r).Autonomy);
        }

        ulong h = w.ComputeHash();
        w.Rulers.Get(d).Autonomy = VassalAutonomy.Ordinary;
        Assert.NotEqual(h, w.ComputeHash());
    }

    [Theory]
    [InlineData(VassalContract.Banners)]
    [InlineData(VassalContract.Balance)]
    [InlineData(VassalContract.Treasury)]
    public void FreeVassal_PaysTheSmallestDues_WhateverTheContract(VassalContract contract)
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        w.Rulers.Get(king).TaxLevel = contract;
        Fx[] rates = B.Government(w.Rulers.Get(king).Government).VassalTax;
        Fx least = Fx.Min(rates[0], Fx.Min(rates[1], rates[2]));
        foreach (int opinion in new[] { 60, 10 })
        {
            SetOpinion(w, d, king, opinion);
            Assert.Equal(Fx.FromInt(100) * least, VassalContracts.TaxShare(w, B, Fx.FromInt(100), d, king, out Fx m));
            Assert.Equal(Fx.One, m); // never above the nominal rate
        }

        SetOpinion(w, d, king, -60);
        VassalContracts.TaxShare(w, B, Fx.FromInt(100), d, king, out Fx cold);
        Assert.Equal(Fx.FromRatio(60, 100), cold);
    }

    [Fact]
    public void FreeVassal_SendsMen_OnlyByConsent()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        SetOpinion(w, d, king, R.FreeVassalConsentOpinion - 1);
        Assert.False(VassalContracts.Consents(w, B, R, d, king));
        Assert.Equal(Fx.Zero, VassalContracts.LevyShare(w, B, R, d, king, VassalContract.Banners));
        int without = Mobilization.RealmLevyMen(w, B, R, king);
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(w, B, R, king, plan);
        Assert.DoesNotContain(plan, p => p.Vassal == d);
        Assert.False(VassalContracts.Serves(w, R, d, king));

        SetOpinion(w, d, king, R.FreeVassalConsentOpinion);
        Assert.True(VassalContracts.Consents(w, B, R, d, king));
        Fx share = VassalContracts.LevyShare(w, B, R, d, king, VassalContract.Banners);
        Assert.Equal(VassalContracts.FreeLevyShare(R), share);
        Assert.True(share < R.VassalLevyShare[(int)VassalContract.Banners]);
        Assert.True(Mobilization.RealmLevyMen(w, B, R, king) > without);
        Mobilization.Plan(w, B, R, king, plan);
        Assert.Contains(plan, p => p.Vassal == d && p.Men > 0);
        Assert.True(VassalContracts.Serves(w, R, d, king));
    }

    [Fact]
    public void FreeVassal_HasHisOwnPolicy_WithinThePeaceOfHisLiege()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        CharacterId ordinary = lw.Character("ch.aethelwulf_brk");
        CharacterId far = lw.Character("ch.rhodri_mawr");
        Assert.True(VassalContracts.ActsFreely(w, d));
        Assert.False(VassalContracts.ActsFreely(w, ordinary));
        Assert.Null(VassalContracts.CheckOwnWar(w, d, far));
        Assert.Equal("a free vassal keeps peace with the realm of his liege", VassalContracts.CheckOwnWar(w, d, king));
        Assert.Equal("a free vassal keeps peace with the realm of his liege", VassalContracts.CheckOwnWar(w, d, ordinary));
        Assert.Equal("the target is an ally of the liege", VassalContracts.CheckOwnWar(w, d, lw.Character("ch.burgred")));
        w.Wars.Truces.Add(new Truce(king, far, w.Date.AddYears(1)));
        Assert.Equal("the liege has a truce with the target", VassalContracts.CheckOwnWar(w, d, far));
        w.Wars.Truces.Clear();

        WarExt x = WarExt.Of(w, B, R);
        Assert.Equal("a liege and his free vassal need no alliance", x.CheckAlliance(w, d, king));
        SetOpinion(w, far, d, 60);
        Assert.Null(x.CheckAlliance(w, d, far));
        Assert.NotNull(x.CheckAlliance(w, ordinary, far));

        // The own war is his alone: his liege is not in it, and he is not called into the wars of his liege.
        w.Wars.Ext.Claims.Add(new ClaimRecord(d, w.Characters.Get(far).PrimaryTitle, true, w.Date));
        TitleId target = w.Characters.Get(far).PrimaryTitle;
        Assert.Null(WarDiplomacy.CheckDeclare(w, R, d, CasusBelli.Claim, target, out CharacterId def));
        WarId war = WarDiplomacy.Declare(w, B, R, d, CasusBelli.Claim, target, def);
        Assert.Equal(d, w.Wars.Wars.Get(war).Attacker);
        Assert.Equal(WarSide.None, w.Wars.DirectSide(war, king));
        w.Wars.Ext.Claims.Add(new ClaimRecord(ordinary, target, true, w.Date));
        Assert.Equal("a vassal cannot declare this war", WarDiplomacy.CheckDeclare(w, R, ordinary, CasusBelli.Claim, target, out _));
    }

    [Fact]
    public void FreeVassal_SuccessionOfEitherSide_AndANewLiege()
    {
        // The liege dies: the terms stand with his heir.
        var (lw, sim, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        LifeRules.Kill(w, king, w.Date, LifeEventKind.Death, sim.Life!.Log, B);
        CharacterId alfred = w.Characters.Get(d).Liege;
        Assert.NotEqual(king, alfred);
        Assert.True(VassalContracts.IsFree(w, d));

        // The free vassal dies with an heir: the heir of his county stands under the same terms.
        var (lw2, sim2, w2) = New();
        CharacterId d2 = Dungarth(lw2);
        TitleId cornwall = w2.Characters.Get(d2).PrimaryTitle;
        CharacterId son = w2.CreateCharacter(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("test.son_of_cornwall"), Birth = GameDate.FromYmd(845, 1, 1), Father = d2, Culture = w2.Characters.Get(d2).Culture,
            Faith = w2.Characters.Get(d2).Faith, House = w2.Characters.Get(d2).House, Health = Fx16.FromInt(5), Court = d2, Liege = w2.Characters.Get(d2).Liege,
        });
        LifeRules.Kill(w2, d2, w2.Date, LifeEventKind.Death, sim2.Life!.Log, B);
        Assert.Equal(son, w2.Titles.Get(cornwall).Holder);
        Assert.True(VassalContracts.IsFree(w2, son));

        // A new liege: ordinary terms.
        w2.EnsureRuler(son);
        w2.SetLiege(son, lw2.Character("ch.burgred"));
        Assert.False(VassalContracts.IsFree(w2, son));
    }

    // ---------------------------------------------------------------- 9.5: the terms belong to Cornwall

    [Fact]
    public void FreeTerms_BelongToTheTitle_NotToTheMan()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        TitleId cornwall = w.Characters.Get(d).PrimaryTitle;
        Assert.Equal(cornwall, w.Rulers.Get(d).AutonomyTitle);

        // Land he takes himself stands with him under the same terms.
        TitleId gwent = w.Counties.Get(lw.County("cty.gwent")).Title;
        WarDiplomacy.TransferTitle(w, R, gwent, d);
        Assert.True(VassalContracts.IsFree(w, d));

        // Without Cornwall he is an ordinary vassal, whatever else he holds.
        WarDiplomacy.TransferTitle(w, R, cornwall, king);
        Assert.Equal(d, w.Titles.Get(gwent).Holder);
        Assert.False(VassalContracts.IsFree(w, d));
        Assert.Equal(VassalAutonomy.Ordinary, w.Rulers.Get(d).Autonomy);
        Assert.Equal(TitleId.None, w.Rulers.Get(d).AutonomyTitle);

        // Neither the new holder nor the old one with the title given back has the old terms.
        Assert.False(VassalContracts.IsFree(w, king));
        WarDiplomacy.TransferTitle(w, R, cornwall, d);
        Assert.False(VassalContracts.IsFree(w, d));
    }

    [Fact]
    public void FreeVassal_TakesNoLandFromHisLiege()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        CountyId land = Of(w, king, CountyTenure.Abstract);
        TitleId title = w.Counties.Get(land).Title;
        Assert.Equal("a free vassal takes no land from his liege", new GrantTitleCommand(king, title, d).Validate(w, B));
        Assert.Null(new GrantTitleCommand(king, title, lw.Character("ch.aethelwulf_brk")).Validate(w, B));
        w.SetAutonomy(d, VassalAutonomy.Ordinary, TitleId.None);
        Assert.Null(new GrantTitleCommand(king, title, d).Validate(w, B));
    }

    [Fact]
    public void FreeVassal_StartsNoConquest_ButPressesAClaim()
    {
        var (lw, _, w) = New();
        CharacterId d = Dungarth(lw);
        TitleId target = w.Characters.Get(lw.Character("ch.rhodri_mawr")).PrimaryTitle;
        TitleId county = w.Counties.Get(lw.County("cty.gwent")).Title;
        Assert.Equal("a free vassal starts no conquest", WarDiplomacy.CheckDeclare(w, R, d, CasusBelli.Conquest, county, out _));
        Assert.Equal("a free vassal starts no conquest", WarDiplomacy.CheckDeclare(w, R, d, CasusBelli.Subjugation, target, out _));
        w.Wars.Ext.Claims.Add(new ClaimRecord(d, target, true, w.Date));
        Assert.Null(WarDiplomacy.CheckDeclare(w, R, d, CasusBelli.Claim, target, out _));
    }

    [Fact]
    public void FreeVassal_DefendsHisOwnLand_WithHisWholeLevy()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        SetOpinion(w, d, king, -60); // no consent is asked when the war is about his own land
        int whole = Mobilization.FullStrength(w, B, R, d);
        TitleId cornwall = w.Characters.Get(d).PrimaryTitle;
        WarId war = WarDiplomacy.Declare(w, B, R, lw.Character("ch.imar"), CasusBelli.Conquest, cornwall, king);
        Assert.Equal(WarSide.Defender, w.Wars.DirectSide(war, d));
        Assert.True(w.Wars.Wars.Get(war).DefenderStrength >= Mobilization.FullStrength(w, B, R, king) + whole);

        // A war about another county is not his.
        var (lw2, _, w2) = New();
        TitleId reading = w2.Counties.Get(lw2.County("cty.reading")).Title;
        WarId other = WarDiplomacy.Declare(w2, B, R, lw2.Character("ch.imar"), CasusBelli.Conquest, reading, Wessex(lw2));
        Assert.Equal(WarSide.None, w2.Wars.DirectSide(other, Dungarth(lw2)));
    }

    [Fact]
    public void FreeVassal_AtWarHimself_SendsNobody_TheMenAreNotCountedTwice()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        SetOpinion(w, d, king, 60);
        Assert.True(VassalContracts.LevyShare(w, B, R, d, king, VassalContract.Balance) > Fx.Zero);
        Assert.False(VassalContracts.FightsHimself(w, d));
        int with = Mobilization.RealmLevyMen(w, B, R, king);

        CharacterId far = lw.Character("ch.rhodri_mawr");
        WarDiplomacy.Declare(w, B, R, d, CasusBelli.Claim, w.Characters.Get(far).PrimaryTitle, far);
        Assert.True(VassalContracts.FightsHimself(w, d));
        Assert.Equal(Fx.Zero, VassalContracts.LevyShare(w, B, R, d, king, VassalContract.Balance));
        Assert.True(Mobilization.RealmLevyMen(w, B, R, king) < with);
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(w, B, R, king, plan);
        Assert.DoesNotContain(plan, p => p.Vassal == d);
    }

    [Fact]
    public void NoAlliance_OverTheHeadOfAFreeVassalAtWar()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId d = Dungarth(lw);
        CharacterId far = lw.Character("ch.rhodri_mawr");
        SetOpinion(w, far, king, 80);
        SetOpinion(w, king, far, 80);
        WarExt x = WarExt.Of(w, B, R);
        Assert.Null(x.CheckAlliance(w, king, far));
        WarDiplomacy.Declare(w, B, R, d, CasusBelli.Claim, w.Characters.Get(far).PrimaryTitle, far);
        Assert.Equal("a free vassal of the author is at war with the partner", x.CheckAlliance(w, king, far));
        Assert.Equal("a free vassal of the partner is at war with the author", x.CheckAlliance(w, far, king));
    }

    [Fact]
    public void RefusedMarriageCall_KeepsTheKinsmenApartForTheYearsOfTheGrudge()
    {
        var (lw, _, w) = New(player: false);
        CharacterId wessex = Wessex(lw);
        CharacterId mercia = lw.Character("ch.burgred");
        SetOpinion(w, wessex, mercia, -90);
        WarExt x = WarExt.Of(w, B, R);
        WarId war = WarDiplomacy.Declare(w, B, R, lw.Character("ch.edmund_ea"), CasusBelli.Retaliation, w.Characters.Get(mercia).PrimaryTitle, mercia);
        Assert.Equal(WarSide.None, w.Wars.DirectSide(war, wessex));
        Assert.False(WarExt.AreAllied(w, wessex, mercia));
        BrokenAlliance b = Assert.Single(w.Wars.Ext.Broken);
        Assert.Equal(853, b.Since.Year);
        Assert.Equal(w.Date.AddYears(R.Ext.RefuseOpinionYears), b.Until);

        // The marriage goes on, the alliance does not come back next month…
        w.Date = GameDate.FromYmd(867, 2, 1);
        x.Monthly(w);
        Assert.False(WarExt.AreAllied(w, wessex, mercia));

        // …but when the grudge is over, with its old day.
        w.Date = b.Until.AddMonths(1);
        x.Monthly(w);
        AllianceRecord a = Assert.Single(w.Wars.Ext.Alliances, r => (r.A == wessex && r.B == mercia) || (r.A == mercia && r.B == wessex));
        Assert.Equal(853, a.Since.Year);
        Assert.Empty(w.Wars.Ext.Broken);
    }

    [Fact]
    public void TenureCooldown_IsOfTheHolder_AndEndsWithHim()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CountyId land = Of(w, king, CountyTenure.Direct);
        TitleId title = w.Counties.Get(land).Title;
        w.Counties.Get(land).TenureChangedOn = w.Date;
        WarDiplomacy.TransferTitle(w, R, title, lw.Character("ch.burgred"));
        Assert.Equal(0, w.Counties.Get(land).TenureChangedOn.Days);

        WarDiplomacy.TransferTitle(w, R, title, king);
        w.Counties.Get(land).TenureChangedOn = w.Date;
        var grant = new GrantTitleCommand(king, title, lw.Character("ch.aethelwulf_brk"));
        Assert.Null(grant.Validate(w, B));
        grant.Apply(w, B);
        Assert.Equal(0, w.Counties.Get(land).TenureChangedOn.Days);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(11UL)]
    [InlineData(42UL)]
    public void CallOfBurgred868_OpensOnlyWithAWarToJoin(ulong seed)
    {
        var (lw, sim, w) = New(seed);
        CharacterId king = Wessex(lw);
        CharacterId mercia = lw.Character("ch.burgred");
        int id = -1;
        for (int day = 0; day < 700 && id < 0; day++)
        {
            sim.AdvanceDays(1);
            foreach (MK.Sim.Events.EventInstance i in w.Events.Active)
            {
                id = w.EventCatalog.Find(i.Def)!.Id == "ev.h_burgred_call_868" ? i.Id : id;
            }
        }

        Assert.True(id >= 0, "the call does not come");
        WarId war = MK.Sim.Events.EventEngine.JoinableWar(w, king, mercia);
        Assert.False(war.IsNone);
        Assert.Equal(WarSide.Defender, w.Wars.DirectSide(war, mercia));
        Assert.Equal(war, WarExt.HostWarOn(w, mercia)); // the Great Army at Nottingham, not some other quarrel
        sim.Submit(new ChooseEventOptionCommand(king, id, 0));
        sim.AdvanceDays(1);
        Assert.Equal(WarSide.Defender, w.Wars.DirectSide(war, king));
    }

    // ---------------------------------------------------------------- the spymaster and the plots

    [Fact]
    public void Spymaster_DoesNotReportOnHimself()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId spy = lw.Character("ch.alfred");
        SeatSpymaster(w, king, spy, 50, CouncilTask.FindSecrets);
        QuietAi(w);
        var own = new SecretRow { Id = 1, About = spy, Kind = 1, Severity = 1, Created = w.Date };
        w.Roleplay.Secrets.Add(own);
        for (int m = 0; m < 60; m++)
        {
            Spies.Monthly(w);
            w.Date = w.Date.AddMonths(1);
        }

        Assert.False(own.IsKnownBy(king));

        SeatSpymaster(w, king, spy, 50, CouncilTask.GuardCourt); // 100 % a month against anybody else
        SchemeRow mine = Plot(w, spy, king, 77);
        SchemeRow other = Plot(w, lw.Character("ch.aethelwulf_brk"), king, 78);
        mine.Elapsed = other.Elapsed = 5;
        Assert.False(Spies.GuardFinds(w, mine));
        Assert.False(Spies.Noticed(w, king, mine));
        Assert.True(Spies.GuardFinds(w, other));
        Assert.True(Spies.Noticed(w, king, other));
    }

    [Fact]
    [Trait("Category", "slow")]
    public void Plots_TheSameManDoesNotTryTheSameAgainForTenYears()
    {
        var last = new Dictionary<(ulong, ulong, int), GameDate>();
        var (_, sim, w) = New(5003);
        var seen = new HashSet<int>();
        int years = B.Roleplay!.SameTargetYears;
        Assert.Equal(10, years);
        for (int day = 0; day < 15 * 365; day++)
        {
            sim.AdvanceDays(1);
            CharacterId ruler = PlayerControl.Current(w);
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Owner == ruler || !SchemeKinds.IsHostile(s.Kind) || !seen.Add(s.Id))
                {
                    continue;
                }

                var key = (s.Owner.Packed, s.Target.Packed, (int)s.Kind);
                Assert.True(!last.TryGetValue(key, out GameDate at) || at.AddYears(years) <= w.Date, $"{SchemeKinds.NameRu[s.Kind]} again after {at} on {w.Date}");
                last[key] = w.Date;
            }
        }

        Assert.NotEmpty(last);
    }

    // ---------------------------------------------------------------- the forecast of the Treasurer

    [Theory]
    [InlineData("cty.winchester", 8)]
    [InlineData("cty.chichester", 8)]
    [InlineData("cty.winchester", 15)]
    public void TreasurerDevelop_ForecastIsTheChangeOfTheYearlyGrowth(string county, int skill)
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId man = lw.Character("ch.alfred");
        CountyId land = lw.County(county);
        w.Characters.Get(man).Stewardship = (byte)skill;
        ref RulerRow r = ref w.Rulers.Get(king);
        r.SetSeat(CouncilSeatKind.Treasurer, new CouncilSeat { Member = man, Task = CouncilTask.None });
        Fx before = DevelopmentGrowthSystem.YearlyDelta(w, B, land, w.Date.Year);
        string told = MK.Sim.Views.Sheets.TaskEffectRu(w, B, king, man, CouncilTask.Develop, land);
        r.SetSeat(CouncilSeatKind.Treasurer, new CouncilSeat { Member = man, Task = CouncilTask.Develop, Target = land });
        Fx gain = DevelopmentGrowthSystem.YearlyDelta(w, B, land, w.Date.Year) - before;
        Assert.True(gain > Fx.Zero);
        Assert.Contains(" +" + MK.Sim.Views.Forecasts.Ru(gain, 2) + " к росту в год", told, StringComparison.Ordinal);
        Assert.NotEqual(B.Works.Council.TreasurerDevelopPerPoint * skill, gain); // not the bare number of the table
        Assert.Equal(told, MK.Sim.Views.Sheets.TaskEffectRu(w, B, king, man, CouncilTask.Develop, land)); // the same line after the order
    }

    [Fact]
    public void Loader_RefusesTheReservedLevel()
    {
        MK.Content.Loading.LoadResult pack = MK.Content.Loading.ContentLoader.Load(TestPaths.ContentDir, "bi-867");
        var pack2 = pack.Pack!;
        Assert.Contains(pack2.Assignments, a => a.Autonomy == MK.Content.Model.VassalAutonomyKind.Free);
        List<MK.Content.Model.AssignmentRecord> rows = pack2.Assignments.Select(a => a.Autonomy == null ? a : a with { Autonomy = MK.Content.Model.VassalAutonomyKind.Wide }).ToList();
        WorldLoadException e = Assert.Throws<WorldLoadException>(() => WorldLoader.Build(pack2 with { Assignments = rows }, pack.Sources, B, TestPaths.Start867, new WorldLoadOptions { Seed = 42 }));
        Assert.Contains("wide", e.Message, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- the automatic council and the deeds of the Ряд

    [Fact]
    public void AutoCouncil_PrefersAManForTheHost_AndAClericForTheSoul()
    {
        var (_, sim, w) = New(player: false);
        sim.AdvanceDays(400);
        int marshals = 0;
        foreach (CharacterId r in w.Rulers)
        {
            CouncilSeat m = w.Rulers.Get(r).GetSeat(CouncilSeatKind.Marshal);
            CouncilSeat c = w.Rulers.Get(r).GetSeat(CouncilSeatKind.Chaplain);
            foreach ((CouncilSeat seat, CouncilSeatKind kind) in new[] { (m, CouncilSeatKind.Marshal), (c, CouncilSeatKind.Chaplain) })
            {
                if (seat.Member.IsNone || !w.Characters.Get(seat.Member).IsFemale)
                {
                    marshals += seat.Member.IsNone ? 0 : 1;
                    continue;
                }

                // A woman sits there only when no man could: every free man of the realm is refused by the same check.
                foreach (CharacterId who in w.Characters)
                {
                    ref CharacterRow p = ref w.Characters.Get(who);
                    if (!p.IsFemale && p.Court == r && Council.CheckMember(w, B, r, who) == null && !Seated(w, r, who))
                    {
                        Assert.Fail("a woman is " + kind + " while a man of the court is free");
                    }
                }
            }
        }

        Assert.True(marshals > 10);
    }

    private static bool Seated(World w, CharacterId ruler, CharacterId who)
    {
        for (int k = 0; k < RulerRow.CouncilSeats; k++)
        {
            if (w.Rulers.Get(ruler).GetSeat((CouncilSeatKind)k).Member == who)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void ManualAppointment_OfAWoman_IsNotForbidden()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        CharacterId wife = CharacterId.None;
        foreach (CharacterId c in w.Characters)
        {
            if (w.Characters.Get(c).IsFemale && w.Characters.Get(c).Court == king && Council.CheckMember(w, B, king, c) == null)
            {
                wife = c;
                break;
            }
        }

        Assert.False(wife.IsNone);
        Assert.Null(new AppointCouncilCommand(king, CouncilSeatKind.Marshal, wife).Validate(w, B));
    }

    [Fact]
    public void ActTags_OfTheContract_CompareTheRealRates()
    {
        var (lw, _, w) = New();
        CharacterId king = Wessex(lw);
        Fx[] rates = B.Government(w.Rulers.Get(king).Government).VassalTax;
        foreach (VassalContract from in Enum.GetValues<VassalContract>())
        {
            foreach (VassalContract to in Enum.GetValues<VassalContract>())
            {
                w.Rulers.Get(king).TaxLevel = from;
                int sign = rates[(int)to].CompareTo(rates[(int)from]);
                ulong want = sign > 0 ? ActTags.Of("take.dues") : sign < 0 ? ActTags.Of("give.gift") : 0UL;
                Assert.Equal(want, ActTags.Of(new SetTaxLevelCommand(king, to), w));
            }
        }
    }
}
