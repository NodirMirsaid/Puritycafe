using System.Collections.Generic;
using System;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;

/// <summary>
/// Yearly report of the war extension (stream war-ext): wars declared by decade and Право меча, territorial changes (counties
/// whose independent realm changed), realms alive, the largest realm's share (anti-snowball, 11 §11), treasury corridors of
/// the independent rulers, raids, mercenaries and alliances. Read-only: it never changes the world.
/// </summary>
internal sealed class WarReport
{
    private readonly ulong _seed;
    private readonly StringBuilder _csv = new("seed,year,realms,largest_realm_counties,largest_share_pct,wars_active,wars_declared_year,counties_changed,gold_min,gold_median,gold_max,hired_companies,raids_active,alliances,claims\n");
    private readonly SortedDictionary<int, int[]> _decades = new();
    private readonly int[] _owner;
    private int _logPos;
    private int _maxShare;
    private int _minRealms = int.MaxValue;
    private int _changedTotal;
    private int _raidsStarted;
    private readonly Dictionary<ulong, int> _openWars = new();
    private readonly Dictionary<ulong, int> _openCb = new();
    private string _longest = string.Empty;
    private int _endedWars;
    private int _longWars;
    private int _maxWarDays;
    private int _sumWarDays;
    private int _lastDay;
    private readonly int[] _attacks = new int[8];
    private readonly StringBuilder _wessex = new();
    private readonly StringBuilder _host = new();
    private readonly CountyId _winchester = CountyId.None;

    public WarReport(ulong seed, World w)
    {
        _seed = seed;
        _owner = new int[w.Counties.SlotCount];
        Owners(w, _owner);
        ulong key = MK.Core.Hashing.Fnv1a64.Hash("cty.winchester");
        foreach (CountyId c in w.Counties)
        {
            if (w.Counties.Get(c).ContentKey == key)
            {
                _winchester = c;
            }
        }
    }

    public string Csv => _csv.ToString();

    public int MaxSharePct => _maxShare;

    public int MinRealms => _minRealms == int.MaxValue ? 0 : _minRealms;

    private static int Realm(World w, CountyId c)
    {
        CharacterId h = WarQueries.CountyHolder(w, c);
        return h.IsNone ? -1 : WarQueries.TopLiege(w, h).Index;
    }

    private static void Owners(World w, int[] into)
    {
        foreach (CountyId c in w.Counties)
        {
            into[c.Index] = Realm(w, c);
        }
    }

    public void Year(World w)
    {
        int declared = 0;
        IReadOnlyList<WarEvent> ev = w.Wars.Log.Events;
        int decade = (w.Date.Year - 1) / 10 * 10;
        if (!_decades.TryGetValue(decade, out int[]? d))
        {
            _decades[decade] = d = new int[16];
        }

        for (; _logPos < ev.Count; _logPos++)
        {
            WarEvent e = ev[_logPos];
            if (e.Kind == WarEventKind.Declared)
            {
                _openWars[e.War.Packed] = e.Date.Days;
                _openCb[e.War.Packed] = e.Value.FloorToInt();
                declared++;
                d[0]++;
                int cb = e.Value.FloorToInt();
                if (cb >= 1 && cb <= 8)
                {
                    d[cb]++;
                }
            }
            else if (e.Kind == WarEventKind.Peace && _openWars.TryGetValue(e.War.Packed, out int began))
            {
                // War length (review war-ext): endless wars show up as a long maximum or as open wars at the end.
                _openWars.Remove(e.War.Packed);
                if (e.Date.Days - began > _maxWarDays)
                {
                    _longest = " [cb " + _openCb[e.War.Packed].ToString(CultureInfo.InvariantCulture) + ", " + (e.Date.Year - ((e.Date.Days - began) / 365)).ToString(CultureInfo.InvariantCulture)
                        + "–" + e.Date.Year.ToString(CultureInfo.InvariantCulture) + ", outcome " + e.Value.FloorToInt().ToString(CultureInfo.InvariantCulture) + "]";
                }

                WarEnded(e.Date.Days - began);
            }
            else if (e.Kind == WarEventKind.RaidPillaged)
            {
                // play/sim-attacks: a raid counts when it carried off the loot of a county (16 §2.2).
                _raidsStarted++;
                d[9]++;
            }

            Attack(w, e);
        }

        // Battles from the reports (the log has two Battle events per battle).
        IReadOnlyList<BattleReport> battles = w.Wars.Log.Battles;
        CharacterId wsx = Wessex(w);
        for (; _battlePos < battles.Count; _battlePos++)
        {
            BattleReport b = battles[_battlePos];
            if (!wsx.IsNone && (Touches(w, wsx, b.County) || Of(w, wsx, b.AttackerLead) || Of(w, wsx, b.DefenderLead)))
            {
                wx[1]++;
            }
        }

        if (wx[0] + wx[1] + wx[2] + wx[3] > 0)
        {
            _wessex.Append(' ').Append(w.Date.Year - 1).Append(": ").Append(wx[0]).Append('(').Append(wx[3]).Append(")/").Append(wx[1]).Append('/').Append(wx[2]);
        }

        wx[0] = wx[1] = wx[2] = wx[3] = 0;

        _lastDay = w.Date.Days;

        // Counties per independent realm and the changes since the last year.
        var count = new Dictionary<int, int>();
        int total = 0;
        int changed = 0;
        var now = new int[_owner.Length];
        Owners(w, now);
        for (int i = 0; i < now.Length && i < _owner.Length; i++)
        {
            if (now[i] >= 0)
            {
                total++;
                count[now[i]] = count.TryGetValue(now[i], out int n) ? n + 1 : 1;
            }

            if (now[i] != _owner[i] && now[i] >= 0 && _owner[i] >= 0)
            {
                changed++;
            }

            _owner[i] = now[i];
        }

        int largest = 0;
        foreach (KeyValuePair<int, int> kv in count)
        {
            largest = Math.Max(largest, kv.Value);
        }

        int share = total == 0 ? 0 : largest * 100 / total;
        _maxShare = Math.Max(_maxShare, share);
        _minRealms = Math.Min(_minRealms, count.Count);
        _changedTotal += changed;
        d[10] += changed;

        var gold = new List<Fx>();
        foreach (CharacterId id in w.Rulers)
        {
            if (WarQueries.IsLiving(w, id) && w.Characters.Get(id).Liege.IsNone)
            {
                gold.Add(w.Rulers.Get(id).Gold);
            }
        }

        gold.Sort();
        Fx gmin = gold.Count > 0 ? gold[0] : Fx.Zero;
        Fx gmed = gold.Count > 0 ? gold[gold.Count / 2] : Fx.Zero;
        Fx gmax = gold.Count > 0 ? gold[gold.Count - 1] : Fx.Zero;
        int hired = 0;
        foreach (CompanyRow c in w.Wars.Ext.Companies)
        {
            hired += c.State == CompanyState.Hired ? 1 : 0;
        }

        d[11] += hired;
        _csv.Append(_seed.ToString(CultureInfo.InvariantCulture)).Append(',').Append(w.Date.Year.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(count.Count.ToString(CultureInfo.InvariantCulture)).Append(',').Append(largest.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(share.ToString(CultureInfo.InvariantCulture)).Append(',').Append(w.Wars.Wars.Count.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(declared.ToString(CultureInfo.InvariantCulture)).Append(',').Append(changed.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(gmin.ToString(0)).Append(',').Append(gmed.ToString(0)).Append(',').Append(gmax.ToString(0)).Append(',')
            .Append(hired.ToString(CultureInfo.InvariantCulture)).Append(',').Append(w.Wars.Ext.Raids.Count.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(w.Wars.Ext.Alliances.Count.ToString(CultureInfo.InvariantCulture)).Append(',').Append(w.Wars.Ext.Claims.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
    }

    /// <summary>
    /// War gold of the whole run from <see cref="World.GoldFlows"/> (integ/war): every movement booked once by
    /// <see cref="Treasury"/> and shown in the monthly <see cref="RealmLedger.War"/>.
    /// </summary>
    public static string GoldSummary(World w)
    {
        TreasuryBook b = w.GoldFlows;
        var sb = new StringBuilder("  war gold (count, gold):");
        void Line(string name, GoldFlow f, bool received)
        {
            sb.Append(' ').Append(name).Append(' ').Append(b.Count(f).ToString(CultureInfo.InvariantCulture)).Append(" (")
                .Append((received ? b.Received(f) : b.Paid(f)).ToString(0)).Append(')');
        }

        Line("mercenary hires", GoldFlow.MercenaryHire, false);
        Line("| merc upkeep months", GoldFlow.MercenaryUpkeep, false);
        Line("| danegeld", GoldFlow.Danegeld, false);
        Line("| raid loot", GoldFlow.RaidLoot, true);
        Line("| siege loot", GoldFlow.SiegeLoot, true);
        Line("| bribes", GoldFlow.SiegeBribe, false);
        Line("| ransoms", GoldFlow.Ransom, false);
        Line("| sea transport", GoldFlow.SeaTransport, false);
        Line("| claims", GoldFlow.Claim, false);
        return sb.Append('\n').ToString();
    }

    private readonly int[] wx = new int[4];
    private int _battlePos;

    private CharacterId Wessex(World w)
    {
        if (_winchester.IsNone || !w.Counties.Contains(_winchester))
        {
            return CharacterId.None;
        }

        CharacterId h = WarQueries.CountyHolder(w, _winchester);
        return h.IsNone ? CharacterId.None : WarQueries.TopLiege(w, h);
    }

    private static bool Touches(World w, CharacterId realm, CountyId c)
        => w.Counties.Contains(c) && !WarQueries.CountyHolder(w, c).IsNone && WarQueries.TopLiege(w, WarQueries.CountyHolder(w, c)) == realm;

    private static bool Of(World w, CharacterId realm, CharacterId who) => w.Characters.Contains(who) && WarQueries.TopLiege(w, who) == realm;

    // Attack-stream counters (16 §2): raids started / pillaged counties / intercepted, battles by phases, breaches,
    // danegeld and bought peace, river blocks; per year the raids / battles / sieges touching Wessex (AC-P-32).
    private void Attack(World w, WarEvent e)
    {
        switch (e.Kind)
        {
            case WarEventKind.RaidStarted: _attacks[0]++; break;
            case WarEventKind.RaidIntercepted: _attacks[1]++; break;
            case WarEventKind.BattleStarted: _attacks[2]++; break;
            case WarEventKind.Breach: _attacks[3]++; break;
            case WarEventKind.Danegeld: _attacks[4]++; break;
            case WarEventKind.BuyPeace: _attacks[5]++; break;
            case WarEventKind.RiverBlocked: _attacks[6]++; break;
            case WarEventKind.LocalLevyRaised: _attacks[7]++; break;
            case WarEventKind.HostTarget:
                _host.Append(' ').Append(e.Date.Year.ToString(CultureInfo.InvariantCulture)).Append("→").Append(e.B.ToString());
                break;
        }

        CharacterId wessex = Wessex(w);
        if (wessex.IsNone || !(Touches(w, wessex, e.County) || Of(w, wessex, e.A) || Of(w, wessex, e.B)))
        {
            return;
        }

        wx[0] += e.Kind == WarEventKind.RaidStarted ? 1 : 0;
        wx[3] += e.Kind == WarEventKind.RaidPillageBegan ? 1 : 0;
        wx[2] += e.Kind == WarEventKind.SiegeStarted ? 1 : 0;
    }

    private void WarEnded(int days)
    {
        _endedWars++;
        _sumWarDays += days;
        _maxWarDays = Math.Max(_maxWarDays, days);
        _longWars += days > 5 * 365 ? 1 : 0;
    }

    public string Summary()
    {
        var sb = new StringBuilder();
        sb.Append("seed ").Append(_seed.ToString(CultureInfo.InvariantCulture)).Append(": wars declared per decade (all | claim dejure holy conquest indep overthrow subjug retal), raids pillaged, counties changed:\n");
        foreach (KeyValuePair<int, int[]> kv in _decades)
        {
            int[] d = kv.Value;
            sb.Append("  ").Append(kv.Key.ToString(CultureInfo.InvariantCulture)).Append("s: ").Append(d[0].ToString(CultureInfo.InvariantCulture)).Append(" | ");
            for (int i = 1; i <= 8; i++)
            {
                sb.Append(d[i].ToString(CultureInfo.InvariantCulture)).Append(i < 8 ? " " : string.Empty);
            }

            sb.Append(" | raids ").Append(d[9].ToString(CultureInfo.InvariantCulture)).Append(" | changed ").Append(d[10].ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        int openMax = 0;
        foreach (KeyValuePair<ulong, int> kv in _openWars)
        {
            openMax = Math.Max(openMax, _lastDay - kv.Value);
        }

        int avg = _endedWars == 0 ? 0 : _sumWarDays / _endedWars / 30;
        sb.Append("  wars ended ").Append(_endedWars.ToString(CultureInfo.InvariantCulture)).Append(", mean length ").Append(avg.ToString(CultureInfo.InvariantCulture))
            .Append(" mo, longest ").Append((_maxWarDays / 30).ToString(CultureInfo.InvariantCulture)).Append(" mo").Append(_longest).Append(", longer than 5 years ").Append(_longWars.ToString(CultureInfo.InvariantCulture))
            .Append("; still open at the end ").Append(_openWars.Count.ToString(CultureInfo.InvariantCulture)).Append(" (oldest ").Append((openMax / 30).ToString(CultureInfo.InvariantCulture)).Append(" mo)\n");
        sb.Append("  min independent realms ").Append(MinRealms.ToString(CultureInfo.InvariantCulture)).Append(", largest realm share max ").Append(_maxShare.ToString(CultureInfo.InvariantCulture)).Append(" %, counties changed hands ").Append(_changedTotal.ToString(CultureInfo.InvariantCulture)).Append(", raids ").Append(_raidsStarted.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("  attacks: raids started ").Append(_attacks[0]).Append(", intercepted ").Append(_attacks[1]).Append(", battles by phases ").Append(_attacks[2])
            .Append(", breaches ").Append(_attacks[3]).Append(", danegeld ").Append(_attacks[4]).Append(", bought peace ").Append(_attacks[5])
            .Append(", river blocks ").Append(_attacks[6]).Append(", local levies ").Append(_attacks[7]).Append('\n');
        sb.Append("  Wessex raids (pillaging)/battles/sieges by year:").Append(_wessex.Length == 0 ? " none" : _wessex.ToString()).Append('\n');
        sb.Append("  Great Army targets:").Append(_host.Length == 0 ? " none" : _host.ToString()).Append('\n');
        return sb.ToString();
    }
}
