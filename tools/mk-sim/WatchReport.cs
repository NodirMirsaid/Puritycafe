using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

/// <summary>
/// «Наблюдатель» (20 §4.3, wave M2): the balance of a game nobody plays — the player's realm stands without a single command,
/// everything else is the AI. One line per seed (<c>watch.csv</c>): realms, the player's treasury, the treasuries of the AI
/// lieges and vassals, the wars and the revolts of vassals, the fate of the realm of Winchester and of its vassal of Cornwall.
/// Read-only: it never changes the world.
/// </summary>
internal sealed class WatchReport
{
    public const string Header = "seed,years,realms,realms_min,player_gold_10,player_gold_20,player_gold_30,player_gold_mean,ai_liege_gold_median,ai_vassal_gold_median,player_vassal_gold_median,wars,revolts,revolts_vs_player,wessex_alive,wessex_counties,wessex_counties_min,cornwall_with_wessex,alliances_mean,schemes_vs_player,schemes_discovered,player_schemes_discovered,found_by_guard\n";

    private readonly LoadedWorld _lw;
    private readonly ulong _seed;
    private readonly int _day0Year;
    private readonly CountyId _winchester;
    private readonly CountyId _cornwall;
    private readonly List<Fx> _playerGold = new();
    private readonly List<Fx> _lieges = new();
    private readonly List<Fx> _vassals = new();
    private readonly List<Fx> _mine = new();
    private readonly Fx[] _at = new Fx[3];
    private int _log;
    private int _wars;
    private int _revolts;
    private int _against;
    private int _realms;
    private int _realmsMin = int.MaxValue;
    private int _wessexMin = int.MaxValue;
    private int _allianceSum;
    private int _years;

    public WatchReport(LoadedWorld lw, ulong seed)
    {
        _lw = lw;
        _seed = seed;
        _day0Year = lw.World.Date.Year;
        _winchester = lw.County("cty.winchester");
        _cornwall = lw.County("cty.cornwall");
    }

    private static CharacterId TopOf(World w, CountyId c)
    {
        CharacterId h = w.Counties.Contains(c) ? WarQueries.CountyHolder(w, c) : CharacterId.None;
        return h.IsNone ? CharacterId.None : WarQueries.TopLiege(w, h);
    }

    private static int CountiesOf(World w, CharacterId top)
    {
        int n = 0;
        foreach (CountyId c in w.Counties)
        {
            n += !top.IsNone && TopOf(w, c) == top ? 1 : 0;
        }

        return n;
    }

    /// <summary>Every 1st of a month: the treasuries; the wars from the log.</summary>
    public void Month(World w)
    {
        CharacterId wessex = TopOf(w, _winchester);
        IReadOnlyList<WarEvent> ev = w.Wars.Log.Events;
        for (; _log < ev.Count; _log++)
        {
            WarEvent e = ev[_log];
            if (e.Kind != WarEventKind.Declared)
            {
                continue;
            }

            _wars++;
            if (e.Value.FloorToInt() == (int)CasusBelli.Independence)
            {
                _revolts++;
                _against += e.B == wessex ? 1 : 0;
            }
        }

        if (w.Date.Month != 1)
        {
            return;
        }

        _years = w.Date.Year - _day0Year;
        CharacterId player = MK.Sim.Life.PlayerControl.Current(w);
        Fx gold = w.Rulers.Contains(player) ? w.Rulers.Get(player).Gold : Fx.Zero;
        _playerGold.Add(gold);
        if (_years % 10 == 0 && _years >= 10 && _years <= 30)
        {
            _at[(_years / 10) - 1] = gold;
        }

        _realms = 0;
        foreach (CharacterId id in w.Rulers)
        {
            if (!WarQueries.IsLiving(w, id) || w.Indexes.TitlesOf(w, id).Length == 0)
            {
                continue;
            }

            bool free = w.Characters.Get(id).Liege.IsNone;
            _realms += free ? 1 : 0;
            if (id == player)
            {
                continue;
            }

            (free ? _lieges : _vassals).Add(w.Rulers.Get(id).Gold);
            if (!free && w.Characters.Get(id).Liege == player)
            {
                _mine.Add(w.Rulers.Get(id).Gold);
            }
        }

        _realmsMin = Math.Min(_realmsMin, _realms);
        _wessexMin = Math.Min(_wessexMin, CountiesOf(w, wessex));
        _allianceSum += w.Wars.Ext.Alliances.Count;
    }

    private static string Median(List<Fx> v)
    {
        v.Sort();
        return v.Count == 0 ? "0" : v[v.Count / 2].ToString(0);
    }

    public string Line(World w)
    {
        CharacterId wessex = TopOf(w, _winchester);
        CharacterId player = MK.Sim.Life.PlayerControl.Current(w);
        Fx mean = Fx.Zero;
        foreach (Fx g in _playerGold)
        {
            mean += g;
        }

        mean = _playerGold.Count == 0 ? Fx.Zero : mean / _playerGold.Count;
        var sb = new StringBuilder();
        string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        sb.Append(_seed.ToString(CultureInfo.InvariantCulture)).Append(',').Append(I(_years)).Append(',').Append(I(_realms)).Append(',').Append(I(_realmsMin)).Append(',')
            .Append(_at[0].ToString(0)).Append(',').Append(_at[1].ToString(0)).Append(',').Append(_at[2].ToString(0)).Append(',').Append(mean.ToString(0)).Append(',')
            .Append(Median(_lieges)).Append(',').Append(Median(_vassals)).Append(',').Append(Median(_mine)).Append(',')
            .Append(I(_wars)).Append(',').Append(I(_revolts)).Append(',').Append(I(_against)).Append(',')
            .Append(!wessex.IsNone && wessex == player ? "1" : "0").Append(',').Append(I(CountiesOf(w, wessex))).Append(',').Append(I(_wessexMin)).Append(',')
            .Append(!wessex.IsNone && TopOf(w, _cornwall) == wessex ? "1" : "0").Append(',')
            .Append((Fx.FromInt(_allianceSum) / Math.Max(1, _years)).ToString(1)).Append(',')
            .Append(I(w.RpLog.Metrics.SchemesAgainstPlayer)).Append(',').Append(I(w.RpLog.Metrics.SchemesDiscovered)).Append(',').Append(I(w.RpLog.Metrics.AgainstPlayerDiscovered)).Append(',').Append(I(w.RpLog.Metrics.FoundByGuard)).Append('\n');
        return sb.ToString();
    }
}
