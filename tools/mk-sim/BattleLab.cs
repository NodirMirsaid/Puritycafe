using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Tools.Sim;

/// <summary>
/// «battle-lab» (22 §9.4): repeats rows 1–18 of the table 22 §9.3 with the real rules and commanders and prints
/// «модель / код / разница». Deterministic: the output depends on the balance, the number of battles and the seed only.
/// </summary>
internal static class BattleLab
{
    /// <summary>A gap above this (in tenths of a point) is marked: the table and the code disagree (22 §17).</summary>
    private const int Allowed = 20;

    public static int Execute(string balanceDir, string outDir, int battles, ulong seed)
    {
        List<LineLabScene> scenes;
        LineRules rules;
        try
        {
            WarRules war = BalanceLoader.LoadDirectory(balanceDir).War ?? throw new BalanceLoadException("no war rules");
            rules = war.Line ?? throw new BalanceLoadException("no battle.yaml");
            scenes = BalanceLoader.LoadBattleLab(balanceDir, rules, war.Catalog);
        }
        catch (Exception ex) when (ex is BalanceLoadException || ex is IOException)
        {
            Console.Error.WriteLine("mk-sim: balance: " + ex.Message);
            return 1;
        }

        // The hands of a scene, in the order of the columns of the report; the third — only while something is proposed.
        bool proposed = scenes.Exists(s => s.Proposal.Count > 0);
        LineLabHand[] hands = proposed ? new[] { LineLabHand.Dealt, LineLabHand.Model, LineLabHand.Proposed } : new[] { LineLabHand.Dealt, LineLabHand.Model };
        var chance = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var over = new int[hands.Length];
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"battle-lab: строки 1–18 таблицы 22 §9.3; битв на сцену — {battles}, сид {seed}; шанс нападающего, %\n");
        text.Append("«код» — рука от колоды; «рука модели» — те же правила, но у обеих сторон три Приёма модели");
        text.Append(proposed ? "; «предложение» — рука от колоды\nс предложенными числами Приёмов (battle_lab.yaml → proposal)" : string.Empty);
        text.Append(". После каждого числа — разница с моделью\n");
        text.Append("№   модель      код              рука модели      ").Append(proposed ? "предложение      " : string.Empty).Append("сцена\n");
        var clock = Stopwatch.StartNew();
        long played = 0;
        foreach (LineLabScene s in scenes)
        {
            bool delta = s.Base.Length > 0;
            var values = new int[hands.Length];
            chance[s.Id] = values;
            text.Append(s.Row.ToString(CultureInfo.InvariantCulture).PadLeft(2)).Append("  ").Append((s.HasModel ? Show(s.ModelPerMille, delta) : "—").PadLeft(6));
            for (int h = 0; h < hands.Length; h++)
            {
                values[h] = s.Exact && h > 0 ? values[0] : LineLab.PerMille(rules, s, battles, seed, hands[h]);
                played += s.Exact ? 0 : battles;
                int shown = delta ? values[h] - chance[s.Base][h] : values[h];
                text.Append("  ").Append(Show(shown, delta).PadLeft(6)).Append(' ').Append(Gap(s, shown, ref over[h]));
            }

            text.Append("  ").Append(s.NameRu).Append(delta ? " (п.п.)" : string.Empty).Append(s.Exact ? " [точно]" : string.Empty).Append('\n');
        }

        clock.Stop();
        text.Append(CultureInfo.InvariantCulture, $"* — разница больше {Allowed / 10} п.п.: {over[0]} сцен; с рукой модели: {over[1]}");
        text.Append(proposed ? string.Create(CultureInfo.InvariantCulture, $"; с предложением: {over[2]}\n") : "\n");
        Console.Write(text.ToString());
        if (played > 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"время: {clock.Elapsed.TotalMilliseconds * 1000 / played:0} мкс на битву"));
        }

        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "battle_lab.txt"), text.ToString());
        return 0;
    }

    /// <summary>
    /// «battle-lab --formations» (23 §6.6, row 11): every Готовый строй on either side of the scenes marked for it, against the
    /// line of the commander on the same side; the difference in points. The corridor is <c>battle_lab.yaml</c> →
    /// <c>formations_corridor</c>.
    /// </summary>
    public static int ExecuteFormations(string balanceDir, string outDir, int battles, ulong seed, string? only)
    {
        List<LineLabScene> scenes;
        LineRules rules;
        try
        {
            WarRules war = BalanceLoader.LoadDirectory(balanceDir).War ?? throw new BalanceLoadException("no war rules");
            rules = war.Line ?? throw new BalanceLoadException("no battle.yaml");
            scenes = BalanceLoader.LoadBattleLab(balanceDir, rules, war.Catalog).FindAll(s => s.Formations && (only == null || s.Id == only));
        }
        catch (Exception ex) when (ex is BalanceLoadException || ex is IOException)
        {
            Console.Error.WriteLine("mk-sim: balance: " + ex.Message);
            return 1;
        }

        if (scenes.Count == 0)
        {
            Console.Error.WriteLine("mk-sim: no scene '" + only + "' among those marked formations: 1");
            return 2;
        }

        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"battle-lab --formations: строка 11 таблицы 23 §6.6; битв на пару — {battles}, сид {seed}\n");
        text.Append("шанс стороны удержать поле, %; строй ставит одна сторона, другая стоит, как поставил воевода; Наказы даёт воевода;\n");
        text.Append("разница — с боем «воевода против воеводы», п.п.; «пара» — среднее двух сторон, по ней коридор строки 11;\n");
        text.Append("«совет» — «Как советует воевода»: он видит, как встал враг, и оставляет стоящий строй, если тот не хуже (23 §4.1 п. 4)\n");
        text.Append("сцена                 сторона    строй         Мощь Колонн, %   шанс  разница  коридор   к совету\n");
        int over = 0;
        foreach (LineLabScene s in scenes)
        {
            LineState placed = LineLab.Place(rules, s);
            var pair = new double[rules.Formations.Count];
            var sides = new int[rules.Formations.Count];
            for (int side = 0; side < 2; side++)
            {
                double even = 100.0 * LineLab.WonBy(rules, s, null, side, battles, seed) / battles;
                Row(text, s, Side(side), "воевода", Spread(placed, side), even, null, string.Empty);
                LineState advised = LineLab.Advised(rules, s, side);
                double advice = 100.0 * LineLab.WonFrom(rules, s, advised, side, battles, seed) / battles;
                Row(text, s, Side(side), "совет", Spread(advised, side), advice, advice - even, string.Empty);
                foreach (LineFormationDef f in rules.Formations)
                {
                    if (LineFormations.Fits(rules, f, placed, side) != LineFormationRefusal.None)
                    {
                        continue;
                    }

                    LineState own = placed.Clone();
                    LineFormations.Lay(rules, f, own, side);
                    double with = 100.0 * LineLab.WonBy(rules, s, f, side, battles, seed) / battles;
                    pair[f.Index] += with - even;
                    sides[f.Index]++;
                    string verdict = Verdict(with - even, s.Corridor.Floor(rules, f), s.Corridor.SideBetter, ref over);
                    Row(text, s, Side(side), f.Id, Spread(own, side), with, with - even, verdict.PadRight(10) + (with - advice).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture).PadLeft(6));
                }
            }

            foreach (LineFormationDef f in rules.Formations)
            {
                if (sides[f.Index] > 0)
                {
                    double mean = pair[f.Index] / sides[f.Index];
                    Row(text, s, "пара", f.Id, string.Empty, null, mean, Verdict(mean, s.Corridor.Floor(rules, f), s.Corridor.Better, ref over));
                }
            }
        }

        text.Append(CultureInfo.InvariantCulture, $"вне коридора: {over}\n");
        Console.Write(text.ToString());
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, only == null ? "formations.txt" : "formations_" + only + ".txt"), text.ToString());
        return 0;
    }

    private static string Side(int side) => side == LineState.Attacker ? "нападает" : "оборона";

    private static string Verdict(double gap, int floor, int ceiling, ref int over)
    {
        bool ok = gap <= ceiling / 10.0 && gap >= floor / 10.0;
        over += ok ? 0 : 1;
        return string.Create(CultureInfo.InvariantCulture, $"{floor / 10.0:0.#}…+{ceiling / 10.0:0.#}{(ok ? string.Empty : " ВНЕ")}");
    }

    private static void Row(StringBuilder text, LineLabScene s, string side, string name, string spread, double? chance, double? gap, string corridor)
        => text.Append(s.Id.PadRight(22)).Append(side.PadRight(11)).Append(name.PadRight(14)).Append(spread.PadRight(16))
            .Append((chance?.ToString("0.0", CultureInfo.InvariantCulture) ?? string.Empty).PadLeft(5)).Append("  ")
            .Append((gap?.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) ?? "—").PadLeft(6)).Append("   ").Append(corridor).Append('\n');

    // «34 / 33 / 33 · 9»: the real shares of the columns and of the Запас.
    private static string Spread(LineState s, int side)
    {
        double all = LineBuild.ArmyPower(s.Sides[side]);
        double reserve = all;
        var parts = new List<string>();
        for (int c = 0; c < s.Columns; c++)
        {
            long p = LineBuild.ColumnPower(s, side, c);
            reserve -= p;
            parts.Add((100 * p / all).ToString("0", CultureInfo.InvariantCulture));
        }

        return string.Join("/", parts) + "·" + (100 * reserve / all).ToString("0", CultureInfo.InvariantCulture);
    }

    private static string Gap(LineLabScene s, int shown, ref int over)
    {
        if (!s.HasModel)
        {
            return "—".PadLeft(6) + " ";
        }

        bool mark = Math.Abs(shown - s.ModelPerMille) > Allowed;
        over += mark ? 1 : 0;
        return Show(shown - s.ModelPerMille, true).PadLeft(6) + (mark ? "*" : " ");
    }

    private static string Show(int perMille, bool sign)
        => (perMille / 10.0).ToString(sign ? "+0.0;-0.0;0.0" : "0.0", CultureInfo.InvariantCulture);
}
