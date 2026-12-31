using MK.Sim.War;

namespace MK.Sim.Tests.Line;

/// <summary>Builders of sandbox battles of the line from the real balance files (22 §9.2: the armies of the model).</summary>
internal static class LineKit
{
    internal const int Left = 0;
    internal const int Mid = 1;
    internal const int Right = 2;
    internal const int Reserve = LineState.ReserveCol;

    internal static WarRules War => TestPaths.Balance.War!;

    internal static LineRules Rules => War.Line!;

    internal static LineCard Card(string kind, int men, int lead = 0, bool ruler = false, string? name = null, int drill = 0, int gear = 0)
    {
        UnitCatalog catalog = War.Catalog;
        LineCard card = LineBuild.Card(Rules, catalog.Kinds[catalog.IndexOf(kind)], 0, men, drill, gear, name);
        card.LeaderSkill = lead;
        card.LeaderNameRu = lead > 0 ? "вожак" : string.Empty;
        card.Ruler = ruler;
        return card;
    }

    internal static byte Tile(string id)
    {
        int i = Rules.Ground.TileIndex(id);
        Assert.True(i >= 0, "no tile " + id);
        return (byte)i;
    }

    internal static byte Work(string id)
    {
        if (id.Length == 0)
        {
            return LineField.NoWork;
        }

        int i = Rules.Ground.WorkIndex(id);
        Assert.True(i >= 0, "no work " + id);
        return (byte)i;
    }

    internal static int CardIndex(string id)
    {
        int i = Rules.CardIndex(id);
        Assert.True(i >= 0, "no card " + id);
        return i;
    }

    /// <summary>A battle on three columns: tiles and works left to right ("field,field+ditch,ford"), cards with their columns.</summary>
    internal static LineState Battle(string field, (LineCard Card, int Col)[] attacker, (LineCard Card, int Col)[] defender, int moraleAttacker, int moraleDefender, LineFieldFlags flags = LineFieldFlags.WorksHelp)
    {
        string[] cells = field.Split(',');
        var tiles = new byte[cells.Length];
        var works = new byte[cells.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            string[] parts = cells[i].Trim().Split('+');
            tiles[i] = Tile(parts[0]);
            works[i] = Work(parts.Length > 1 ? parts[1] : string.Empty);
        }

        return LineState.Create(cells.Length, tiles, works, flags, Side("нападающие", attacker), Side("оборона", defender), Cols(attacker), Cols(defender), moraleAttacker, moraleDefender);
    }

    /// <summary>A Стычка of two cards on one tile.</summary>
    internal static LineState Skirmish(LineCard attacker, LineCard defender, int morale = 8, string tile = "field")
        => Battle(tile, new[] { (attacker, 0) }, new[] { (defender, 0) }, morale, morale);

    /// <summary>The same men in every column on both sides: every «Надо» is 11.</summary>
    internal static LineState Mirror(int morale = 8, string field = "field,field,field")
    {
        (LineCard, int)[] Line() => new[] { (Card("u.fyrd", 300), Left), (Card("u.fyrd", 300), Mid), (Card("u.fyrd", 300), Right) };
        return Battle(field, Line(), Line(), morale, morale);
    }

    /// <summary>The Great Army of the model (22 §9.2) in the line of its commander; one ship crew in the Запас.</summary>
    internal static (LineCard, int)[] GreatArmy(bool withReserve = true) => new[]
    {
        (Card("u.crew", 300), Left), (Card("u.crew", 300), Left), (Card("u.n_bow", 300), Left), (Card("u.retinue", 120, 14), Left),
        (Card("u.crew", 300), Mid), (Card("u.crew", 300), Mid), (Card("u.retinue", 120, 8), Mid),
        (Card("u.crew", 300), Right), (Card("u.crew", 300), Right), (Card("u.crew", 300), Right),
        (Card("u.crew", 300), withReserve ? Reserve : Right),
    };

    /// <summary>Wessex of the model (22 §9.2); <paramref name="split"/> cuts every fyrd in two halves that stand together.</summary>
    internal static (LineCard, int)[] Wessex(bool split = false, bool withReserve = true)
    {
        var line = new List<(LineCard, int)>
        {
            (Card("u.hired", 400, 8, true), Left), (Card("u.town", 280), Left), (Card("u.church", 234), Left), (Card("u.thegns", 110), Left),
        };
        Fyrd(line, 480, Mid, split, 8);
        Fyrd(line, 400, Mid, split, 0);
        line.Add((Card("u.thegns", 130), Mid));
        Fyrd(line, 430, Right, split, 0);
        line.Add((Card("u.town", 220), Right));
        Fyrd(line, 371, withReserve ? Reserve : Right, split, 0);
        return line.ToArray();
    }

    internal static LineState GreatArmyAtWessex(string field = "field,field,field", bool split = false, bool withReserve = true)
        => Battle(field, GreatArmy(withReserve), Wessex(split, withReserve), 9, 10);

    internal static LineSide Side(string name, (LineCard Card, int Col)[] cards)
    {
        var list = new LineCard[cards.Length];
        for (int i = 0; i < cards.Length; i++)
        {
            list[i] = cards[i].Card;
            list[i].Id = i;
        }

        return new LineSide { NameRu = name, Cards = list, Martial = 10 };
    }

    private static byte[] Cols((LineCard Card, int Col)[] cards)
    {
        var cols = new byte[cards.Length];
        for (int i = 0; i < cards.Length; i++)
        {
            cols[i] = (byte)cards[i].Col;
        }

        return cols;
    }

    private static void Fyrd(List<(LineCard, int)> line, int men, int col, bool split, int lead)
    {
        if (!split)
        {
            line.Add((Card("u.fyrd", men, lead), col));
            return;
        }

        line.Add((Card("u.fyrd", men - (men / 2), lead), col));
        line.Add((Card("u.fyrd", men / 2), col));
    }
}
