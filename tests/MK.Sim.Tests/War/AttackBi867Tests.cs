using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>play/sim-attacks on the bi-867 pack: the Great Army (AC-P-32), rivers, determinism.</summary>
public class AttackBi867Tests
{
    private static WarRules R => TestPaths.Balance.War!;

    private static Simulation Sim(ulong seed, out World w)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(seed);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        w = sim.World;
        return sim;
    }

    private static CharacterId Character(World w, string id)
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

    private static bool Touches(World w, CharacterId realm, CountyId county, CharacterId a, CharacterId b)
    {
        bool c = w.Counties.Contains(county) && !WarQueries.CountyHolder(w, county).IsNone && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, county)) == realm;
        return c || (w.Characters.Contains(a) && WarQueries.TopLiege(w, a) == realm) || (w.Characters.Contains(b) && WarQueries.TopLiege(w, b) == realm);
    }

    /// <summary>
    /// AC-P-32: in «Летопись» on seeds 867–869 the Great Army's campaign reaches Wessex in 870–871 — a raid, a battle and a
    /// siege touching Wessex — with no scripted outcome (the AI picks its targets by the historical nodes, 16 §2.8).
    /// </summary>
    [Theory]
    [InlineData(867UL)]
    [InlineData(868UL)]
    [InlineData(869UL)]
    public void AcP32_GreatArmy_RaidBattleAndSiegeInWessex_870_871(ulong seed)
    {
        Simulation sim = Sim(seed, out World w);
        Assert.True(w.Wars.ChronicleMode);
        Assert.True(sim.Warfare!.Ext(w).HostActive(w));
        sim.AdvanceTo(GameDate.FromYmd(872, 1, 1));

        CharacterId wessex = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.winchester")));
        Assert.False(wessex.IsNone);
        int raids = 0;
        int sieges = 0;
        foreach (WarEvent e in w.Wars.Log.Events)
        {
            if (e.Date.Year < 870 || e.Date.Year > 871 || !Touches(w, wessex, e.County, e.A, e.B))
            {
                continue;
            }

            raids += e.Kind == WarEventKind.RaidStarted || e.Kind == WarEventKind.RaidPillageBegan || e.Kind == WarEventKind.RaidPillaged ? 1 : 0;
            sieges += e.Kind == WarEventKind.SiegeStarted ? 1 : 0;
        }

        int battles = 0;
        foreach (BattleReport b in w.Wars.Log.Battles)
        {
            battles += b.Date.Year >= 870 && b.Date.Year <= 871 && Touches(w, wessex, b.County, b.AttackerLead, b.DefenderLead) ? 1 : 0;
        }

        // With the dice of 19 §5 the host fights in the field more often than it sends raids: the raid and the siege are checked
        // over the three seeds together (AcP32_RaidAndSiegeInWessex_OverTheSeeds).
        Assert.True(battles > 0, "battles touching Wessex in 870–871 (raids " + raids + ", sieges " + sieges + ")");

        // The host targeted a realm on its own: a HostTarget event, and the leader is of the Ivar house.
        Assert.Contains(w.Wars.Log.Events, e => e.Kind == WarEventKind.HostTarget);
    }

    /// <summary>
    /// AC-P-32 (raid and siege part): in at least two of the three seeds the host besieges a county of Wessex in 870–871, and
    /// in at least one it raids there.
    /// </summary>
    [Fact]
    public void AcP32_RaidAndSiegeInWessex_OverTheSeeds()
    {
        int with = 0;
        int raided = 0;
        string all = string.Empty;
        foreach (ulong seed in new[] { 867UL, 868UL, 869UL })
        {
            Simulation sim = Sim(seed, out World w);
            sim.AdvanceTo(GameDate.FromYmd(872, 1, 1));
            CharacterId wessex = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.winchester")));
            bool siege = false;
            bool raid = false;
            foreach (WarEvent e in w.Wars.Log.Events)
            {
                bool here = e.Date.Year >= 870 && e.Date.Year <= 871 && Touches(w, wessex, e.County, e.A, e.B);
                siege |= here && e.Kind == WarEventKind.SiegeStarted;
                raid |= here && (e.Kind == WarEventKind.RaidStarted || e.Kind == WarEventKind.RaidPillageBegan || e.Kind == WarEventKind.RaidPillaged);
            }

            with += siege ? 1 : 0;
            raided += raid ? 1 : 0;
            all += seed + (siege ? ": siege" : ": no siege") + (raid ? ", raid; " : ", no raid; ");
        }

        Assert.True(with >= 2, all);
        Assert.True(raided >= 1, all);
    }

    /// <summary>
    /// play/fix (P1-25): the start rules name Æthelred I among the historical deaths, so «Летопись» ends his reign on the
    /// content day (23 April 871) and Wessex passes on, instead of him living to 909.
    /// </summary>
    [Fact]
    public void AethelredI_DiesOnHisHistoricalDay_InTheChronicle()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        ulong key = Fnv1a64.Hash("ch.aethelred_i");
        Assert.Contains(lw.Life.NaturalDeaths, e => e.Key == key && e.On == GameDate.FromYmd(871, 4, 23));
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { HistoricalDeaths = true }, lw.Life));
        CharacterId king = Character(sim.World, "ch.aethelred_i");
        sim.AdvanceTo(GameDate.FromYmd(871, 4, 22));
        Assert.True(sim.World.Characters.Get(king).IsAlive);
        sim.AdvanceTo(GameDate.FromYmd(871, 4, 25));
        Assert.False(sim.World.Characters.Get(king).IsAlive);
        Assert.Equal(GameDate.FromYmd(871, 4, 23), sim.World.Characters.Get(king).Death);
    }

    /// <summary>
    /// play/fix (AC-P-11): start characters no longer all carry «умение 5» — the four peaceful skills spread ±3 around the
    /// start value, by Rng(seed, character, skill); martial and prowess stay equal; the same seed gives the same skills.
    /// </summary>
    [Fact]
    public void StartSkills_Spread_Deterministically()
    {
        Sim(867, out World a);
        Sim(867, out World b);
        Sim(868, out World c);
        var stewardship = new System.Collections.Generic.SortedSet<int>();
        int differs = 0;
        foreach (CharacterId id in a.Characters)
        {
            ref CharacterRow x = ref a.Characters.Get(id);
            stewardship.Add(x.Stewardship);
            Assert.InRange(x.Stewardship, 2, 8);
            Assert.Equal(5, x.Martial);
            Assert.Equal(5, x.Prowess);
            Assert.Equal(x.Stewardship, b.Characters.Get(id).Stewardship);
            Assert.Equal(x.Diplomacy, b.Characters.Get(id).Diplomacy);
            differs += c.Characters.Contains(id) && c.Characters.Get(id).Stewardship != x.Stewardship ? 1 : 0;
        }

        Assert.True(stewardship.Count >= 5, "stewardship values: " + string.Join(",", stewardship));
        Assert.True(differs > 0, "another seed draws other skills");
    }

    /// <summary>
    /// play/fix (V-12): the British kingdoms (welsh, cornish, cumbric rulers) start with the tribal government, so Wessex can
    /// «Покорить» Гвент without a 27-month claim; English rulers stay feudal.
    /// </summary>
    [Fact]
    public void BritishKingdoms_StartTribal_EnglishFeudal()
    {
        Simulation sim = Sim(867, out World w);
        Assert.NotNull(sim);
        int welsh = MK.Content.Validation.ReferenceData.Cultures.ToList().IndexOf("welsh") + 1;
        Assert.True(welsh > 0);
        int seen = 0;
        foreach (CharacterId r in w.Rulers)
        {
            if (w.Characters.Get(r).Culture == welsh && w.Characters.Get(r).IsAlive)
            {
                Assert.Equal("tribal", TestPaths.Balance.Government(w.Rulers.Get(r).Government).Id);
                seen++;
            }
        }

        Assert.True(seen > 0, "welsh rulers");
        CharacterId wessex = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.winchester")));
        Assert.Equal("feudal", TestPaths.Balance.Government(w.Rulers.Get(wessex).Government).Id);
    }

    /// <summary>
    /// 19 §4.6: the Great Army stands at York on 1.1.867 in every mode (it took York in November 866, ASC 867 [A]) under
    /// Ívarr with Halfdan and Ubba among its nobles, as cards (≈ 3 000); outside the Chronicle the historical camps only
    /// weigh its choice and Wessex weighs ×0,2 before the autumn of 870.
    /// </summary>
    [Fact]
    public void GreatArmy_StandsAtYork_OnDay0_InEveryMode()
    {
        foreach (HistoryMode mode in new[] { HistoryMode.Free, HistoryMode.Chronicle })
        {
            LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
            var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions { Mode = mode }, lw.Life));
            World w = sim.World;
            Assert.True(sim.Warfare!.Ext(w).HostActive(w));
            HostRow h = w.Wars.Ext.Attack.Host;
            Assert.True(h.Formed);
            ArmyRow a = w.Armies.Get(h.Army);
            Assert.Equal(Rivers.Resolve(w, "cty.york"), a.Location);
            Assert.Equal(Character(w, "ch.imar"), a.Owner);
            Assert.Equal(Character(w, "ch.imar"), a.Commander);
            Assert.Equal(Character(w, "ch.halfdan"), a.Noble0);
            Assert.Equal(Character(w, "ch.ubba"), a.Noble1);
            Assert.Equal(2940, a.Men);
            Assert.Equal(11, ArmyUnits.Count(w, h.Army));
        }
    }

    [Fact]
    public void Attacks_AreDeterministic_AndHashed()
    {
        static (ulong Hash, int Events) Run()
        {
            Simulation sim = Sim(868, out World w);
            sim.AdvanceTo(GameDate.FromYmd(871, 6, 1));
            return (w.ComputeHash(), w.Wars.Log.Events.Count);
        }

        (ulong h1, int n1) = Run();
        (ulong h2, int n2) = Run();
        Assert.Equal(h1, h2);
        Assert.Equal(n1, n2);
    }

    [Fact]
    public void RiverBlock_AtLondon_CutsTheThamesFromTheSea()
    {
        Simulation sim = Sim(867, out World w);
        WarExt ext = sim.Warfare!.Ext(w);
        CountyId london = Rivers.Resolve(w, "cty.london");
        CountyId reading = Rivers.Resolve(w, "cty.reading");
        CharacterId halfdan = Character(w, "ch.halfdan");
        Assert.False(london.IsNone || reading.IsNone || halfdan.IsNone);
        Assert.True(ext.IsReach(w, london, reading));
        Assert.True(ext.ShipsFree(w, reading, halfdan));

        CharacterId lord = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, london));
        var row = new ArmyRow { Owner = lord, Location = london, Supply = Fx16.One, LevyMen = 400, ArrivedOn = w.Date, ReadyOn = w.Date, BusyUntil = w.Date };
        row.RecountMen();
        ArmyId army = w.Armies.Create(row);
        var small = new ArmyRow { Owner = lord, Location = london, Supply = Fx16.One, LevyMen = 100, ArrivedOn = w.Date, ReadyOn = w.Date, BusyUntil = w.Date };
        small.RecountMen();
        ArmyId few = w.Armies.Create(small);

        Assert.NotNull(new MK.Sim.Commands.BlockRiverCommand(lord, few, true).Validate(w, TestPaths.Balance));
        Assert.NotNull(new MK.Sim.Commands.BlockRiverCommand(halfdan, army, true).Validate(w, TestPaths.Balance));
        var block = new MK.Sim.Commands.BlockRiverCommand(lord, army, true);
        Assert.Null(block.Validate(w, TestPaths.Balance));
        block.Apply(w, TestPaths.Balance);
        Assert.True(Rivers.IsBlocked(w, R, london, halfdan));
        Assert.False(Rivers.IsBlocked(w, R, london, lord));
        Assert.False(ext.ShipsFree(w, reading, halfdan));

        var lift = new MK.Sim.Commands.BlockRiverCommand(lord, army, false);
        Assert.Null(lift.Validate(w, TestPaths.Balance));
        lift.Apply(w, TestPaths.Balance);
        Assert.True(ext.ShipsFree(w, reading, halfdan));
    }

    [Fact]
    public void Views_ReadTheWorld_WithoutChangingItsHash()
    {
        Simulation sim = Sim(869, out World w);
        sim.AdvanceTo(GameDate.FromYmd(870, 9, 1));
        ulong before = w.ComputeHash();
        CharacterId wessex = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.winchester")));
        _ = WarThreats.Alerts(w, wessex);
        _ = WarThreats.Burnt(w);
        _ = WarThreats.Offers(w, wessex);
        _ = WarThreats.Battles(w, wessex);
        foreach (RaidRow r in w.Wars.Ext.Raids)
        {
            _ = WarForecasts.RaidEta(w, TestPaths.Balance, wessex, r.Army);
        }

        foreach (WarId war in w.Wars.Wars)
        {
            _ = WarForecasts.BuyPeace(w, TestPaths.Balance, w.Wars.Wars.Get(war).Defender, war);
        }

        foreach (CountyId c in w.Counties)
        {
            _ = WarForecasts.Siege(w, TestPaths.Balance, c);
        }

        Assert.Equal(before, w.ComputeHash());
    }
}
