using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim;
using MK.Sim.State;

namespace MK.Sim.Tests;

/// <summary>Small consistent world built through the public table API.</summary>
internal static class WorldFixture
{
    internal sealed record Handles(
        CharacterId King,
        CharacterId Brother,
        CharacterId Vassal,
        DynastyId Dynasty,
        HouseId House,
        TitleId Kingdom,
        TitleId CountyA,
        TitleId CountyB,
        CountyId A,
        CountyId B,
        HoldingId CastleA,
        ArmyId Army);

    internal static (World World, Handles H) Build(ulong seed = 42)
    {
        var w = new World(seed, GameDate.FromYmd(867, 1, 1));
        DynastyId dyn = w.Dynasties.Create(new DynastyRow { ContentKey = Fnv1a64.Hash("dyn.wessex"), Renown = Fx.FromInt(100) });
        HouseId house = w.Houses.Create(new HouseRow { ContentKey = Fnv1a64.Hash("house.wessex"), Dynasty = dyn });

        CharacterId king = w.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("ch.aethelred_i"),
            Birth = GameDate.FromYmd(847, 7, 1),
            House = house,
            Flags = CharacterFlags.Historical | CharacterFlags.Ruler,
            Health = Fx16.FromInt(7),
            Martial = 12,
            Fertility = 50,
        });
        CharacterId brother = w.Characters.Create(new CharacterRow
        {
            ContentKey = Fnv1a64.Hash("ch.alfred"),
            Birth = GameDate.FromYmd(849, 7, 1),
            House = house,
            Flags = CharacterFlags.Historical,
            Health = Fx16.FromInt(5),
            Liege = king,
            Court = king,
        });
        CharacterId vassal = w.Characters.Create(new CharacterRow
        {
            Birth = GameDate.FromYmd(830, 3, 15),
            Liege = king,
            Health = Fx16.FromRatio(13, 2),
            Stress = 120,
        });

        ref DynastyRow d = ref w.Dynasties.Get(dyn);
        d.Head = king;
        d.MemberCountAlive = 2;
        w.Houses.Get(house).Head = king;

        TitleId kingdom = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("kgd.wessex"), Tier = TitleTier.Kingdom, Holder = king });
        TitleId ta = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("cty.winchester"), Tier = TitleTier.County, DejureParent = kingdom, Holder = king });
        TitleId tb = w.Titles.Create(new TitleRow { ContentKey = Fnv1a64.Hash("cty.wilton"), Tier = TitleTier.County, DejureParent = kingdom, Holder = vassal });

        CountyId a = w.Counties.Create(new CountyRow { ContentKey = Fnv1a64.Hash("cty.winchester"), Title = ta, Development = 20, Control = 100 });
        CountyId b = w.Counties.Create(new CountyRow { ContentKey = Fnv1a64.Hash("cty.wilton"), Title = tb, Development = 10, Control = 90 });
        w.Titles.Get(kingdom).Capital = a;
        w.Characters.Get(king).PrimaryTitle = kingdom;
        w.Characters.Get(king).Location = a;

        HoldingId castleA = AddHolding(w, a, 0, HoldingKind.Castle);
        AddHolding(w, a, 1, HoldingKind.Town);
        AddHolding(w, a, 2, HoldingKind.Temple);
        AddHolding(w, b, 0, HoldingKind.Castle);
        AddHolding(w, b, 1, HoldingKind.Temple);
        AddHolding(w, b, 2, HoldingKind.Town);

        ArmyId army = w.Armies.Create(new ArmyRow { Owner = king, Commander = brother, Location = a, Men = 800, Supply = Fx16.One });
        w.RebuildIndexes(); // rows above were edited directly, bypassing the World mutators
        return (w, new Handles(king, brother, vassal, dyn, house, kingdom, ta, tb, a, b, castleA, army));
    }

    internal static HoldingId AddHolding(World w, CountyId county, int slot, HoldingKind kind)
    {
        HoldingId h = w.Holdings.Create(new HoldingRow { County = county, Kind = kind, Level = 1 });
        w.Counties.Get(county).SetHolding(slot, h);
        return h;
    }
}
