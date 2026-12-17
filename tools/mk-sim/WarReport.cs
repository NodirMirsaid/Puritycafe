using System.Collections.Generic;
using System;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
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

    public WarReport(ulong seed, World w)
    {
        _seed = seed;
        _owner = new int[w.Counties.SlotCount];
        Owners(w, _owner);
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
                declared++;
                d[0]++;
                int cb = e.Value.FloorToInt();
                if (cb >= 1 && cb <= 8)
                {
                    d[cb]++;
                }
            }
            else if (e.Kind == WarEventKind.Occupied && e.War.IsNone)
            {
                _raidsStarted++;
                d[9]++;
            }
        }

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

        sb.Append("  min independent realms ").Append(MinRealms.ToString(CultureInfo.InvariantCulture)).Append(", largest realm share max ").Append(_maxShare.ToString(CultureInfo.InvariantCulture)).Append(" %, counties changed hands ").Append(_changedTotal.ToString(CultureInfo.InvariantCulture)).Append(", raids ").Append(_raidsStarted.ToString(CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }
}
