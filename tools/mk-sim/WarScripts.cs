using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Commands;
using MK.Sim.Loading;
using MK.Sim.War;

namespace MK.Tools.Sim;

/// <summary>
/// Scripted test wars for mk-sim (--war-script). [ИГРА] These are test scenarios of the war system, not history: the
/// war is declared by a command on day 1 and then left to the army AI of both sides.
/// </summary>
public static class WarScripts
{
    /// <summary>
    /// bi-867: Burgred of Mercia (chr_united) declares a holy war for the duchy of Deira, whose county of York is held by
    /// Ívarr (norse) — the only declaration the current Право меча rules allow between two realms of the start
    /// (Wessex and Mercia share a faith family and no de jure title, see docs/dev/w-war-core.md). The march from Mercia
    /// crosses the Humber.
    /// </summary>
    public const string MerciaDeira = "mercia-deira";

    /// <summary>Submits the script's commands (declaration, then raising the banners) for day 1.</summary>
    public static void Submit(LoadedWorld lw, Simulation sim, string script)
    {
        if (lw is null || sim is null)
        {
            throw new ArgumentNullException(lw is null ? nameof(lw) : nameof(sim));
        }

        if (script != MerciaDeira)
        {
            throw new ArgumentException("unknown war script " + script, nameof(script));
        }

        CharacterId attacker = lw.Character("ch.burgred");
        TitleId target = lw.Title("dch.deira");
        if (attacker.IsNone || target.IsNone)
        {
            throw new ArgumentException("war script " + script + " needs ch.burgred and dch.deira (bi-867)");
        }

        sim.Submit(new DeclareWarCommand(attacker, CasusBelli.HolyWar, target));
        sim.Submit(new RaiseArmyCommand(attacker));
    }

    /// <summary>War events as CSV: seed, date, event, war, county, a, b, value.</summary>
    public static string EventsCsv(LoadedWorld lw, ulong seed)
    {
        if (lw is null)
        {
            throw new ArgumentNullException(nameof(lw));
        }

        World w = lw.World;
        var sb = new StringBuilder("seed,date,event,war,county,a,a_name,b,b_name,value\n");
        foreach (WarEvent e in w.Wars.Log.Events)
        {
            sb.Append(Inv(seed)).Append(',').Append(e.Date).Append(',').Append(e.Kind).Append(',')
                .Append(e.War.IsNone ? string.Empty : e.War.ToString()).Append(',')
                .Append(County(lw, e.County)).Append(',')
                .Append(Id(lw, e.A)).Append(',').Append(Cell(Name(lw, e.A))).Append(',')
                .Append(Id(lw, e.B)).Append(',').Append(Cell(Name(lw, e.B))).Append(',')
                .Append(EventValue(e)).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>Battle reports as CSV.</summary>
    public static string BattlesCsv(LoadedWorld lw, ulong seed)
    {
        if (lw is null)
        {
            throw new ArgumentNullException(nameof(lw));
        }

        var sb = new StringBuilder("seed,date,county,attacker,defender,attacker_men,defender_men,attacker_losses,defender_losses,attacker_power,defender_power,attacker_advantage,defender_advantage,chance,attacker_won,days,score,prestige,attacker_knights,defender_knights,river_crossing\n");
        foreach (BattleReport b in lw.World.Wars.Log.Battles)
        {
            sb.Append(Inv(seed)).Append(',').Append(b.Date).Append(',').Append(County(lw, b.County)).Append(',')
                .Append(Id(lw, b.AttackerLead)).Append(',').Append(Id(lw, b.DefenderLead)).Append(',')
                .Append(Inv(b.AttackerMen)).Append(',').Append(Inv(b.DefenderMen)).Append(',')
                .Append(Inv(b.AttackerLosses)).Append(',').Append(Inv(b.DefenderLosses)).Append(',')
                .Append(b.AttackerPower.ToString(2)).Append(',').Append(b.DefenderPower.ToString(2)).Append(',')
                .Append(Inv(b.AttackerAdvantage)).Append(',').Append(Inv(b.DefenderAdvantage)).Append(',')
                .Append(b.Chance.ToString(3)).Append(',').Append(b.AttackerWon ? "1" : "0").Append(',')
                .Append(Inv(b.Days)).Append(',').Append(b.Score.ToString(2)).Append(',').Append(b.Prestige.ToString(2)).Append(',')
                .Append(Inv(b.AttackerKnights)).Append(',').Append(Inv(b.DefenderKnights)).Append(',')
                .Append(b.RiverCrossing ? "1" : "0").Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>One summary line per seed: counts of battles, sieges, occupations, the peace (or the running war's score) and rejected commands.</summary>
    public static string Summary(LoadedWorld lw, Simulation sim, ulong seed)
    {
        if (lw is null || sim is null)
        {
            throw new ArgumentNullException(lw is null ? nameof(lw) : nameof(sim));
        }

        World w = lw.World;
        int battles = w.Wars.Log.Battles.Count;
        int sieges = 0;
        int occupied = 0;
        string peace = string.Empty;
        foreach (WarEvent e in w.Wars.Log.Events)
        {
            sieges += e.Kind == WarEventKind.SiegeStarted ? 1 : 0;
            occupied += e.Kind == WarEventKind.Occupied ? 1 : 0;
            if (e.Kind == WarEventKind.Peace)
            {
                peace = e.Date + " " + (WarOutcome)e.Value.RoundToInt();
            }
        }

        if (peace.Length == 0)
        {
            foreach (WarId war in w.Wars.Wars)
            {
                peace = "running, score " + WarDiplomacy.Score(w, sim.Balance.War!, war).ToString(1) + " %";
                break;
            }
        }

        var sb = new StringBuilder();
        sb.Append("  seed ").Append(Inv(seed)).Append(": battles ").Append(Inv(battles)).Append(", sieges ").Append(Inv(sieges))
            .Append(", occupations ").Append(Inv(occupied)).Append(", peace ").Append(peace.Length == 0 ? "-" : peace);
        foreach (JournalEntry j in sim.Journal.Entries)
        {
            if (j.Status == CommandStatus.Rejected)
            {
                sb.Append(", rejected ").Append(j.Command.Type).Append(" (").Append(j.Reason).Append(')');
            }
        }

        return sb.Append('\n').ToString();
    }

    private static string EventValue(WarEvent e)
    {
        switch (e.Kind)
        {
            case WarEventKind.Declared: return ((CasusBelli)e.Value.RoundToInt()).ToString();
            case WarEventKind.Peace: return ((WarOutcome)e.Value.RoundToInt()).ToString();
            default: return e.Value.ToString(2);
        }
    }

    private static string County(LoadedWorld lw, CountyId c) => lw.World.Counties.Contains(c) ? lw.ContentId(lw.World.Counties.Get(c).Title) : string.Empty;

    private static string Id(LoadedWorld lw, CharacterId c) => c.IsNone ? string.Empty : lw.ContentId(c);

    private static string Name(LoadedWorld lw, CharacterId c) => c.IsNone ? string.Empty : lw.Name(c);

    private static string Inv(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Inv(ulong v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Cell(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
