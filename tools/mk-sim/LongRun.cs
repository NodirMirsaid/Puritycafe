using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Tools.Sim;

/// <summary>
/// Long-run guard of mk-sim (17 §7.3 «стенд — 600 лет без падения инвариантов»): checks <see cref="WorldInvariants"/> every
/// 1 January, records the first violations of every code and a crash with its date, and follows the player's line (who
/// played when, «Конец рода»). Read-only: it never changes the world, so the hashes are those of a plain run.
/// </summary>
internal sealed class InvariantWatch
{
    private readonly LoadedWorld _lw;
    private readonly bool _check;
    private readonly SortedDictionary<string, string> _first = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _counts = new(StringComparer.Ordinal);
    private readonly List<string> _rulers = new();
    private CharacterId _player;
    private int _checks;

    public InvariantWatch(LoadedWorld lw, bool check)
    {
        _lw = lw;
        _check = check;
        _player = PlayerControl.Current(lw.World);
        if (!_player.IsNone)
        {
            _rulers.Add(lw.World.Date + " " + Name(_player));
        }
    }

    public bool Crashed { get; private set; }

    public bool Failed => Crashed || _first.Count > 0;

    private string CrashText { get; set; } = string.Empty;

    /// <summary>One tick; false (and a crash record) when it throws.</summary>
    public bool Tick(Simulation sim)
    {
        try
        {
            sim.Tick();
        }
        catch (Exception ex) when (_check && !(ex is OutOfMemoryException))
        {
            Crashed = true;
            CrashText = sim.World.Date + ": " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace;
            return false;
        }

        CharacterId now = PlayerControl.Current(sim.World);
        if (now != _player && !now.IsNone)
        {
            _rulers.Add(sim.World.Date + " " + Name(now));
        }

        _player = now.IsNone ? _player : now;
        return true;
    }

    public void Year(World w)
    {
        if (!_check)
        {
            return;
        }

        _checks++;
        foreach (InvariantViolation v in WorldInvariants.Check(w))
        {
            _counts[v.Code] = _counts.TryGetValue(v.Code, out int n) ? n + 1 : 1;
            if (!_first.ContainsKey(v.Code))
            {
                _first.Add(v.Code, w.Date + " " + v);
            }
        }
    }

    public string Report(World w, AutoPlayer? bot)
    {
        var sb = new StringBuilder();
        sb.Append("  seed ").Append(w.Seed.ToString(CultureInfo.InvariantCulture)).Append(": ");
        if (_check)
        {
            sb.Append(Inv(_checks)).Append(" yearly checks, ").Append(_first.Count == 0 && !Crashed ? "no violations" : Inv(_first.Count) + " violated code(s)").Append(Crashed ? ", CRASH" : string.Empty).Append('\n');
            foreach (var kv in _first)
            {
                sb.Append("    ").Append(kv.Key).Append(" ×").Append(Inv(_counts[kv.Key])).Append(" years; first: ").Append(kv.Value).Append('\n');
            }

            if (Crashed)
            {
                sb.Append("    crash: ").Append(CrashText.Replace("\n", "\n      ")).Append('\n');
            }
        }
        else
        {
            sb.Append('\n');
        }

        if (_rulers.Count > 0)
        {
            sb.Append("    player's line (").Append(Inv(_rulers.Count)).Append(" rulers): ");
            int from = Math.Max(0, _rulers.Count - 12);
            if (from > 0)
            {
                sb.Append(string.Join("; ", _rulers.GetRange(0, 6))).Append("; …; ");
                from = Math.Max(from, 6);
            }

            sb.Append(string.Join("; ", _rulers.GetRange(from, _rulers.Count - from))).Append('\n');
            sb.Append("    ").Append(PlayerControl.IsLineEnded(w) ? "line ENDED (Конец рода)" : "line continues: " + Name(PlayerControl.Current(w))).Append('\n');
        }

        if (bot != null)
        {
            sb.Append("    autoplay: ").Append(bot.Summary()).Append('\n');
        }

        return sb.ToString();
    }

    private string Name(CharacterId id)
    {
        string n = _lw.Name(id);
        string c = _lw.ContentId(id);
        return (n.Length > 0 ? n : "#" + Inv(id.Index)) + (c.Length > 0 ? " (" + c + ")" : string.Empty);
    }

    private static string Inv(long v) => v.ToString(CultureInfo.InvariantCulture);
}
