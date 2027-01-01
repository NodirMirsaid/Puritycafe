using System.Linq;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>19 §4.3–4.6, §14 «MobilizationCardsTests»: Wessex 867 musters by shires; the court stands on day 0.</summary>
public class MobilizationCardsTests
{
    private static WarRules R => WarWorld.Rules;

    private static Simulation Sim(out World w)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        w = sim.World;
        return sim;
    }

    private static CharacterId Ch(World w, string id)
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

    private static CharacterId Wessex(World w) => WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.winchester")));

    private static ArmyId HouseholdOf(World w, CharacterId ruler)
    {
        foreach (ArmyId id in w.Armies)
        {
            if (w.Armies.Get(id).Owner == ruler && (w.Armies.Get(id).Flags & ArmyFlags.Household) != 0)
            {
                return id;
            }
        }

        return ArmyId.None;
    }

    [Fact]
    public void Day0_TheCourtOfWessex_StandsAtWinchester()
    {
        Sim(out World w);
        CharacterId king = Wessex(w);
        Assert.Equal(Ch(w, "ch.aethelred_i"), king);
        ArmyId court = HouseholdOf(w, king);
        Assert.False(court.IsNone);
        ArmyRow a = w.Armies.Get(court);
        Assert.Equal(Rivers.Resolve(w, "cty.winchester"), a.Location);
        Assert.Equal(king, a.Commander);
        Assert.Equal(Ch(w, "ch.alfred"), a.Noble0);
        Assert.Equal(ArmyState.Idle, a.State);
        Assert.Equal(400, a.Men);
        var idx = new List<int>();
        ArmyUnits.Of(w, court, idx);
        Assert.Single(idx);
        Assert.Equal("u.hired", R.Catalog.Kinds[w.Wars.Units[idx[0]].Kind].Id);

        // The court is not «войско в поле» for raise_army, and it stays in peace.
        Assert.False(w.Wars.IsAtWar(king));
    }

    [Fact]
    public void Raise_GivesCardsByShire_WithTheirLeaders_AndTheCourtJoins()
    {
        Simulation sim = Sim(out World w);
        CharacterId king = Wessex(w);
        int formed = Mobilization.Raise(w, TestPaths.Balance, R, king);
        Assert.True(formed >= 1);
        var shires = new HashSet<ulong>();
        CharacterId berkshire = Ch(w, "ch.aethelwulf_brk");
        bool ledByAethelwulf = false;
        foreach (ArmyUnitRow u in w.Wars.Units)
        {
            if (!w.Armies.Contains(u.Army) || w.Armies.Get(u.Army).Owner != king)
            {
                continue;
            }

            if (!u.Origin.IsNone)
            {
                shires.Add(u.Origin.Packed);
            }

            ledByAethelwulf |= u.Leader == berkshire && u.Origin == Rivers.Resolve(w, "cty.reading");
            Assert.True(u.Arrived || (u.ReadyOn.Days - w.Date.Days >= R.Catalog.ReadyDaysMin && u.ReadyOn.Days - w.Date.Days <= R.Catalog.ReadyDaysMax));
        }

        Assert.True(shires.Count >= 5, "shires: " + shires.Count);
        Assert.True(ledByAethelwulf, "the ealdorman of Berkshire leads its card");

        // 23 §10.1: the court is free at once and the called levy follows it as a «Подмога»; when the levy has come the
        // two are one army, and no household is left standing apart.
        ArmyId court = HouseholdOf(w, king);
        Assert.False(court.IsNone);
        ArmyId called = default;
        foreach (ArmyId id in w.Armies)
        {
            ArmyRow c = w.Armies.Get(id);
            if (c.Owner == king && (c.Flags & ArmyFlags.Relief) != 0 && c.OrderArmy == court && (called.IsNone || c.ReadyOn < w.Armies.Get(called).ReadyOn))
            {
                called = id;
            }
        }

        Assert.False(called.IsNone);
        Assert.Equal(ArmyState.Idle, w.Armies.Get(court).State);
        w.Date = w.Armies.Get(called).ReadyOn;
        ArmyUnits.Daily(w, R);
        Mobilization.MergeInto(w, R, court, called);
        Assert.False(w.Armies.Contains(called));
        Assert.True(HouseholdOf(w, king).IsNone);

        // ... and the king who led the court leads the joined army; a vassal does not push him into the nobles.
        bool kingLeads = false;
        foreach (ArmyId id in w.Armies)
        {
            ArmyRow ar = w.Armies.Get(id);
            if (ar.Owner == king && ar.Carries(king))
            {
                kingLeads = ar.Commander == king;
            }
        }

        Assert.True(kingLeads, "the king rides as a noble under another commander");
        int raised = w.Rulers.Get(king).RaisedLevy;
        Assert.True(raised > 0);
        GC.KeepAlive(sim);
    }

    [Fact]
    public void Raise_LeviesDiffer_ThegnsAndFyrdByShire_CornwallByItsOwnCulture_NoTinyCards()
    {
        // 19 §13 П5 «Ополчения разные»: kinds by holdings and culture, no card of a handful of men.
        Simulation sim = Sim(out World w);
        CharacterId king = Wessex(w);
        CountyId cornwall = Rivers.Resolve(w, "cty.cornwall");
        CharacterId dungarth = WarQueries.CountyHolder(w, cornwall);

        // 20 §9.5: a free vassal gives his men by consent only — here he is well disposed.
        w.Roleplay.SetRegard(dungarth, king, MK.Sim.Roleplay.RegardKind.Sway, 40, w.Date.AddYears(1));
        Assert.True(MK.Sim.Economy.VassalContracts.Consents(w, TestPaths.Balance, R, dungarth, king));
        Mobilization.Raise(w, TestPaths.Balance, R, king);
        var kinds = new HashSet<string>();
        bool cornish = false;
        foreach (ArmyUnitRow u in w.Wars.Units)
        {
            if (!w.Armies.Contains(u.Army) || w.Armies.Get(u.Army).Owner != king)
            {
                continue;
            }

            string kind = R.Catalog.Kind(u.Kind)!.Id;
            kinds.Add(kind);
            if (kind != "u.hired")
            {
                Assert.True(u.Men >= R.Catalog.MinCardMen, kind + " of " + u.Men + " men");
            }

            if (u.Origin == cornwall)
            {
                Assert.Equal("u.celt_levy", kind); // the British kingdom of Cerniu has no West Saxon fyrd
                cornish |= u.Leader == dungarth;
            }
        }

        Assert.Contains("u.thegns", kinds);
        Assert.Contains("u.fyrd", kinds);
        Assert.Contains("u.celt_levy", kinds);
        Assert.True(cornish, "Dungarth leads the Cornish levy");
        GC.KeepAlive(sim);
    }

    [Fact]
    public void Plan_BeforeTheOrder_GivesTheDaysAndMenOfTheRaise()
    {
        // 19 §3.3 «Созыв»: one muster plan for the button, the preview and the cards (no estimate made up by the screen).
        Simulation sim = Sim(out World w);
        CharacterId king = Wessex(w);
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(w, TestPaths.Balance, R, king, plan);
        Assert.NotEmpty(plan);
        Assert.All(plan, r => Assert.InRange(r.Days, R.Catalog.ReadyDaysMin, R.Catalog.ReadyDaysMax));
        int planned = plan.Sum(r => r.Men);
        int before = w.Wars.Units.Count;
        Mobilization.Raise(w, TestPaths.Balance, R, king);
        int raised = 0;
        foreach (ArmyUnitRow u in w.Wars.Units)
        {
            if (w.Armies.Contains(u.Army) && w.Armies.Get(u.Army).Owner == king && R.Catalog.Kind(u.Kind)!.Id != "u.hired" && !u.Arrived)
            {
                raised += u.Men;
                int days = u.ReadyOn.Days - w.Date.Days;
                Assert.Contains(plan, r => r.Days == days);
            }
        }

        Assert.Equal(planned, raised);
        Assert.True(w.Wars.Units.Count > before);
        GC.KeepAlive(sim);
    }

    [Fact]
    public void AnArmyWithAnOrder_MarchesAtThirtyPercent_AndLeavesTheRelief()
    {
        Simulation sim = Sim(out World w);
        CharacterId king = Wessex(w);
        CharacterId mercia = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.tamworth")));
        TitleId target = w.Counties.Get(Rivers.Resolve(w, "cty.tamworth")).Title;
        WarDiplomacy.Declare(w, TestPaths.Balance, R, king, CasusBelli.Claim, target, mercia);
        Mobilization.Raise(w, TestPaths.Balance, R, king);
        w.Characters.Get(king).Flags |= CharacterFlags.Player;
        ArmyId main = ArmyId.None;
        foreach (ArmyId id in w.Armies)
        {
            // 23 §10.1: the court stands free beside it; the army of the call is the one in muster with the most cards.
            if (w.Armies.Get(id).Owner == king && w.Armies.Get(id).Location == Rivers.Resolve(w, "cty.winchester") && w.Armies.Get(id).State == ArmyState.Mustering
                && (main.IsNone || ArmyUnits.Count(w, id) > ArmyUnits.Count(w, main)))
            {
                main = id;
            }
        }

        Assert.False(main.IsNone);
        ref ArmyRow a = ref w.Armies.Get(main);
        Assert.Equal(ArmyState.Mustering, a.State);

        // In battle only the arrived cards count: the counters hold the court, not the levy on the road.
        Assert.True(ArmyUnits.PendingMen(w, main, -1) > 0);
        int arrived = a.Men;
        ArmyAi.Order(ref a, ArmyOrder.Move, Rivers.Resolve(w, "cty.reading"), ArmyId.None);
        int total = arrived + ArmyUnits.PendingMen(w, main, -1);
        bool marched = false;
        for (int day = 0; day < R.Catalog.ReadyDaysMax && !marched; day++)
        {
            sim.AdvanceDays(1);
            if (!w.Armies.Contains(main))
            {
                break;
            }

            marched = w.Armies.Get(main).State != ArmyState.Mustering;
        }

        Assert.True(marched);
        ArmyRow m = w.Armies.Get(main);
        Assert.True(Fx.FromRatio(m.Men, total) >= R.Catalog.MarchShare || ArmyUnits.PendingMen(w, main, -1) == 0);
        ArmyId relief = ArmyId.None;
        foreach (ArmyId id in w.Armies)
        {
            if ((w.Armies.Get(id).Flags & ArmyFlags.Relief) != 0 && w.Armies.Get(id).OrderArmy == main)
            {
                relief = id;
            }
        }

        // The cards still on the road left as «Подмога», following the main army.
        Assert.Equal(0, ArmyUnits.PendingMen(w, main, -1));
        Assert.True(m.Men < total);
        Assert.False(relief.IsNone);
        Assert.Equal(ArmyOrder.Follow, w.Armies.Get(relief).Order);
        Assert.True(ArmyUnits.PendingMen(w, relief, -1) + w.Armies.Get(relief).Men > 0);

        // The commander stands where his army stands (19 §4.4).
        if (!m.Commander.IsNone)
        {
            Assert.Equal(m.Location, w.Characters.Get(m.Commander).Location);
        }
    }
}
