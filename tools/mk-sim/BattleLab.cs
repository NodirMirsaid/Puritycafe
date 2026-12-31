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
