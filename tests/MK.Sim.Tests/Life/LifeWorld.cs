using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>
/// Small hand-built world for life-cycle tests: a kingdom with four counties held by a married king (house A),
/// the queen from house B, both at the king's court. Characters are test fixtures, not content.
/// </summary>
internal sealed class LifeWorld
{
    internal const ushort Culture = 1;
    internal const ushort Faith = 1;

    private LifeWorld(World w)
    {
        W = w;
    }

    internal World W { get; }

    internal DynastyId DynA { get; private set; }

    internal DynastyId DynB { get; private set; }

    internal HouseId HouseA { get; private set; }

    internal HouseId HouseB { get; private set; }

    internal CharacterId King { get; private set; }

    internal CharacterId Queen { get; private set; }

    internal TitleId Kingdom { get; private set; }

    internal List<TitleId> Counties { get; } = new();

    /// <summary>Demography tables from balance/ with optional changes (a fresh copy each call).</summary>
    internal static DemographyTables Tables(Action<DemographyTables>? change = null)
    {
        DemographyTables t = DemographyLoader.LoadDirectory(TestPaths.BalanceDir);
        change?.Invoke(t);
        return t;
    }

    /// <summary>Mortality switched off (all bands 0).</summary>
    internal static void Immortal(DemographyTables t)
        => t.Mortality = new[] { new MortalityBand(0, int.MaxValue, Fx.Zero) };

    internal static LifeWorld Build(ulong seed = 42, bool married = true)
    {
        var w = new World(seed, GameDate.FromYmd(867, 1, 1));
        var lw = new LifeWorld(w);
        lw.DynA = w.Dynasties.Create(new DynastyRow());
        lw.DynB = w.Dynasties.Create(new DynastyRow());
        lw.HouseA = w.Houses.Create(new HouseRow { Dynasty = lw.DynA });
        lw.HouseB = w.Houses.Create(new HouseRow { Dynasty = lw.DynB });
        lw.Kingdom = w.Titles.Create(new TitleRow { Tier = TitleTier.Kingdom });
        for (int i = 0; i < 4; i++)
        {
            TitleId t = w.Titles.Create(new TitleRow { Tier = TitleTier.County, DejureParent = lw.Kingdom });
            CountyId c = w.Counties.Create(new CountyRow { Title = t, Development = 5, Control = 100 });
            w.Titles.Get(t).Capital = c;
            lw.Counties.Add(t);
        }

        w.Titles.Get(lw.Kingdom).Capital = w.Titles.Get(lw.Counties[0]).Capital;
        lw.King = lw.Add("Этельред", false, GameDate.FromYmd(840, 3, 1), lw.HouseA);
        lw.Queen = lw.Add("Эалсвит", true, GameDate.FromYmd(848, 5, 1), lw.HouseB);
        if (married)
        {
            w.Characters.Get(lw.King).PrimarySpouse = lw.Queen;
            w.Characters.Get(lw.Queen).PrimarySpouse = lw.King;
        }

        w.Characters.Get(lw.Queen).Court = lw.King;
        lw.Grant(lw.Kingdom, lw.King);
        foreach (TitleId t in lw.Counties)
        {
            lw.Grant(t, lw.King);
        }

        w.Characters.Get(lw.King).PrimaryTitle = lw.Kingdom;
        w.Characters.Get(lw.King).Flags |= CharacterFlags.Ruler;
        w.EnsureRuler(lw.King).Gold = Fx.FromInt(100);
        w.RebuildIndexes();
        return lw;
    }

    /// <summary>Adds a living character of house <paramref name="house"/> (counts it in the dynasty).</summary>
    internal CharacterId Add(string name, bool female, GameDate birth, HouseId house, CharacterId father = default, CharacterId mother = default, bool historical = true)
    {
        var row = new CharacterRow
        {
            Birth = birth,
            Flags = (female ? CharacterFlags.Female : CharacterFlags.None) | (historical ? CharacterFlags.Historical : CharacterFlags.None),
            House = house,
            Father = father,
            Mother = mother,
            RealFather = father,
            Culture = Culture,
            Faith = Faith,
            Name = name.Length == 0 ? (ushort)0 : W.Names.Intern(name),
            Health = Fx16.FromInt(5),
            Fertility = 50,
            Diplomacy = 5,
            Martial = 5,
            Stewardship = 5,
            Intrigue = 5,
            Learning = 5,
            Prowess = 5,
        };
        if (!house.IsNone && W.Characters.Contains(King))
        {
            row.Court = King;
        }

        return LifeRules.CreateCharacter(W, row);
    }

    internal void Grant(TitleId t, CharacterId holder) => W.SetTitleHolder(t, holder);

    internal Simulation Sim(DemographyTables? tables = null, LifeOptions? options = null, LifeContent? content = null)
        => new(W, TestPaths.Balance, new LifeSettings(tables ?? Tables(), options, content)) { CheckInvariantsEveryTick = true };
}
