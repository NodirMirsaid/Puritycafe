using MK.Core;
using MK.Core.Entities;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// Battles on «Ратный стол» without a world (19 §5.12: the core is pure functions over <see cref="BattleSetup"/>): sides of
/// unit cards of <c>balance/units.yaml</c>, named people with their cards of §8, chips and Дух set by hand.
/// </summary>
internal sealed class DiceTable
{
    private int _nextUnit = 1;
    private int _nextPerson = 1;
    private bool _handMorale;
    private bool _defenderAtHome;

    public DiceTable(ulong seed = 42)
    {
        S = new BattleSetup { Rules = WarWorld.Rules, Seed = seed, Year = 871, Key = DiceKey.Sandbox(seed, 0) };
        S.A.MoraleStart = 8;
        S.D.MoraleStart = 8;
        S.D.Defender = true;
    }

    public BattleSetup S { get; }

    public static AttackRules Atk => WarWorld.Rules.Attacks;

    public DiceTable Unit(bool attacker, string kind, int men)
    {
        UnitCatalog cat = WarWorld.Rules.Catalog;
        int k = cat.IndexOf(kind);
        UnitKindDef d = cat.Kind(k)!;
        DiceSide side = S.Side(attacker);
        side.Units.Add(new DiceUnit { Id = _nextUnit++, Kind = k, Def = d, Class = d.Class, Men = men });
        side.Men += men;
        return this;
    }

    public DiceTable Person(bool attacker, string key, int martial, int prowess, bool commander = false, bool ruler = false, bool clergy = false)
    {
        DiceSide side = S.Side(attacker);
        LeaderCardDef? card = Atk.Leader(key);
        var p = new DicePerson
        {
            Id = new CharacterId(_nextPerson++, 1),
            Key = key,
            Martial = martial,
            Prowess = prowess,
            Commander = commander,
            Noble = !commander,
            Ruler = ruler,
            Clergy = clergy,
            Card = card,
        };
        if (commander)
        {
            side.People.Insert(0, p);
            side.Martial = martial;
        }
        else
        {
            side.People.Add(p);
        }

        side.Ruler |= ruler;
        return this;
    }

    public DiceTable Chip(bool attacker, string id, int v)
    {
        S.Side(attacker).Mods.Add(new DiceChip(id, id, v));
        return this;
    }

    /// <summary>Дух by hand instead of 19 §5.3.</summary>
    public DiceTable Morale(int a, int d)
    {
        _handMorale = true;
        S.A.MoraleStart = a;
        S.D.MoraleStart = d;
        return this;
    }

    /// <summary>The defender stands in its own land (19 §5.3 «дом»).</summary>
    public DiceTable Home()
    {
        _defenderAtHome = true;
        return this;
    }

    public DiceTable Great(string id)
    {
        S.Great = Atk.Great.Find(g => g.Id == id);
        return this;
    }

    public BattleSetup Done()
    {
        DiceBuild.Power(S.Rules, S.A, S.D);
        DiceBuild.Power(S.Rules, S.D, S.A);
        DiceBuild.BaseChips(S);
        if (!_handMorale)
        {
            DiceBuild.MoraleOf(Atk, S, false, false, false, false, Fx16.FromInt(1));
            DiceBuild.MoraleOf(Atk, S, true, _defenderAtHome, false, false, Fx16.FromInt(1));
        }

        S.Skirmish = S.A.Men < Atk.SkirmishMen && S.D.Men < Atk.SkirmishMen;
        DiceBattle.BuildDeck(S, true);
        DiceBattle.BuildDeck(S, false);
        return S;
    }

    /// <summary>The same setup with another dice key.</summary>
    public static void Rekey(BattleSetup s, ulong seed, ulong n)
    {
        s.Seed = seed;
        s.Key = DiceKey.Sandbox(seed, n);
    }

    /// <summary>The attacker's share of wins over <paramref name="n"/> instant battles on keys 0…n−1.</summary>
    public static double WinRate(BattleSetup s, int n)
    {
        int won = 0;
        for (int i = 0; i < n; i++)
        {
            Rekey(s, 7, (ulong)i);
            won += DiceBattle.ResolveInstant(s, new DiceRecord()).AttackerWon ? 1 : 0;
        }

        return (double)won / n;
    }
}
