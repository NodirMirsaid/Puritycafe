using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Map;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// Hand-built two-realm world for the war tests ([ИГРА] test data, no history):
/// king A (chr_united) holds the kingdom KA (de jure over the duchy DB) and counties A1 (capital), A2;
/// king B (norse) holds the kingdom KB and counties B1 (capital), B2, de jure in DB.
/// Every county: plains, one castle (levy 300, walls 1, garrison 200), development 0, control 100.
/// Links: A1–A2 open (6 days), A2–B1 open across a river (6 days), B1–B2 broken with a road (7,2 days).
/// A has 2 regiments of heavy cavalry and a knight (prowess 12, martial 5) at court.
/// </summary>
internal sealed class WarWorld
{
    internal const ushort ChrUnited = 1;
    internal const ushort Norse = 17;

    private WarWorld(World w)
    {
        W = w;
    }

    internal World W { get; }

    internal CharacterId A { get; private set; }

    internal CharacterId B { get; private set; }

    internal CharacterId Knight { get; private set; }

    internal TitleId KA { get; private set; }

    internal TitleId KB { get; private set; }

    internal TitleId DB { get; private set; }

    internal TitleId TA1 { get; private set; }

    internal TitleId TB1 { get; private set; }

    internal CountyId A1 { get; private set; }

    internal CountyId A2 { get; private set; }

    internal CountyId B1 { get; private set; }

    internal CountyId B2 { get; private set; }

    internal static WarRules Rules => TestPaths.Balance.War!;

    internal static WarWorld Build(ulong seed = 42)
    {
        var w = new World(seed, GameDate.FromYmd(867, 1, 1));
        var x = new WarWorld(w);
        x.A = w.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("test.king_a"),
            Birth = GameDate.FromYmd(837, 1, 1),
            Faith = ChrUnited,
            Flags = CharacterFlags.Ruler,
            Health = Fx16.FromInt(7),
            Martial = 10,
            Prowess = 8,
        });
        x.B = w.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("test.king_b"),
            Birth = GameDate.FromYmd(830, 1, 1),
            Faith = Norse,
            Flags = CharacterFlags.Ruler,
            Health = Fx16.FromInt(7),
            Martial = 6,
            Prowess = 6,
        });
        x.Knight = w.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("test.knight"),
            Birth = GameDate.FromYmd(840, 1, 1),
            Faith = ChrUnited,
            Health = Fx16.FromInt(7),
            Martial = 5,
            Prowess = 12,
            Liege = x.A,
            Court = x.A,
        });

        x.KA = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.kgd_a"), Tier = TitleTier.Kingdom, Holder = x.A });
        x.KB = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.kgd_b"), Tier = TitleTier.Kingdom, Holder = x.B });
        x.DB = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.dch_b"), Tier = TitleTier.Duchy, DejureParent = x.KA });
        x.TA1 = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.a1"), Tier = TitleTier.County, DejureParent = x.KA, Holder = x.A });
        TitleId ta2 = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.a2"), Tier = TitleTier.County, DejureParent = x.KA, Holder = x.A });
        x.TB1 = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.b1"), Tier = TitleTier.County, DejureParent = x.DB, Holder = x.B });
        TitleId tb2 = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("test.b2"), Tier = TitleTier.County, DejureParent = x.DB, Holder = x.B });

        x.A1 = County(w, x.TA1, "test.a1");
        x.A2 = County(w, ta2, "test.a2");
        x.B1 = County(w, x.TB1, "test.b1");
        x.B2 = County(w, tb2, "test.b2");
        w.Titles.Get(x.KA).Capital = x.A1;
        w.Titles.Get(x.KB).Capital = x.B1;
        w.Characters.Get(x.A).PrimaryTitle = x.KA;
        w.Characters.Get(x.B).PrimaryTitle = x.KB;
        w.Characters.Get(x.A).Location = x.A1;
        w.Characters.Get(x.B).Location = x.B1;

        w.Adjacency = CountyGraph.Create(w.Counties.SlotCount, new[]
        {
            Land(x.A1, x.A2, LandCost.Open, false, MajorRiver.None),
            Land(x.A2, x.A1, LandCost.Open, false, MajorRiver.None),
            Land(x.A2, x.B1, LandCost.Open, false, MajorRiver.Humber),
            Land(x.B1, x.A2, LandCost.Open, false, MajorRiver.Humber),
            Land(x.B1, x.B2, LandCost.Broken, true, MajorRiver.None),
            Land(x.B2, x.B1, LandCost.Broken, true, MajorRiver.None),
        });

        w.RebuildIndexes();
        ref RulerRow ra = ref w.EnsureRuler(x.A);
        ra.Gold = Fx.FromInt(500);
        ra.Prestige = Fx.FromInt(300);
        ra.Piety = Fx.FromInt(300);
        ra.SetRegiments(RegimentKind.HeavyCavalry, 2);
        ref RulerRow rb = ref w.EnsureRuler(x.B);
        rb.Gold = Fx.FromInt(100);
        rb.Prestige = Fx.FromInt(100);
        return x;
    }

    internal ArmyId Army(CharacterId owner, CountyId at, int levy, int heavyCavalry = 0, CharacterId commander = default)
    {
        var row = new ArmyRow
        {
            Owner = owner,
            Commander = commander,
            Location = at,
            Supply = Fx16.One,
            LevyMen = levy,
            ArrivedOn = W.Date,
            ReadyOn = W.Date,
            BusyUntil = W.Date,
            WaypointIndex = 4,
        };
        row.SetRegimentMen(RegimentKind.HeavyCavalry, heavyCavalry);
        row.RecountMen();
        ArmyId id = W.Armies.Create(row);
        Mobilization.SyncRaisedLevy(W, owner);
        return id;
    }

    /// <summary>Lays the men of a hand-made army onto unit cards; the levy comes as five cards of different men and shires (test data).</summary>
    internal void Cards(ArmyId army)
    {
        ArmyUnits.Reconcile(W, Rules, army);
        List<ArmyUnitRow> units = W.Wars.Units;
        int at = units.FindIndex(u => u.Army == army && u.Pool == UnitClass.Levy);
        ArmyUnitRow all = units[at];
        int[] share = { 9, 14, 19, 25 };
        CountyId[] from = { A1, A2, B1, B2 };
        int left = all.Men;
        for (int i = 0; i < share.Length; i++)
        {
            ArmyUnitRow part = all;
            part.Id = W.Wars.NextUnitId++;
            part.Men = part.MenMax = all.Men * share[i] / 100;
            part.Origin = from[i];
            left -= part.Men;
            units.Add(part);
        }

        all.Men = all.MenMax = left;
        units[at] = all;
    }

    internal WarId DeclareDeJure()
    {
        Assert.Null(WarDiplomacy.CheckDeclare(W, Rules, A, CasusBelli.DeJure, TB1, out CharacterId defender));
        return WarDiplomacy.Declare(W, TestPaths.Balance, Rules, A, CasusBelli.DeJure, TB1, defender);
    }

    private static CountyId County(World w, TitleId title, string key)
    {
        CountyId c = w.Counties.Create(new CountyRow { ContentKey = Fnv1a64.Hash(key), Title = title, Development = 0, Control = 100, Terrain = 0 });
        HoldingId h = w.Holdings.Create(new HoldingRow { County = c, Kind = HoldingKind.Castle, Level = 1 });
        w.Counties.Get(c).SetHolding(0, h);
        return c;
    }

    private static (CountyId From, CountyLink Link) Land(CountyId from, CountyId to, LandCost cost, bool road, MajorRiver river)
        => (from, new CountyLink(to, LinkKind.Land, cost, SeaCrossing.None, road, river, TravelTimes.Default.Land(cost, road)));
}
