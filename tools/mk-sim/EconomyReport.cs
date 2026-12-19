using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Tools.Sim;

/// <summary>
/// Balance report of mk-sim (11 §13.2, §10.2–§10.4): yearly income/expense breakdown of every ruler
/// (<c>economy_&lt;seed&gt;.csv</c>) and a text check of the independent realms against the corridors
/// (<c>balance/corridors.yaml</c>). Output is a pure function of the run.
/// </summary>
internal sealed class EconomyReport
{
    private static readonly string[] Ranks = { "-", "Г", "Гц", "К", "И" };
    private static readonly string[] Stages = { "0", "1", "2", "3", "limit" };

    private readonly LoadedWorld _lw;
    private readonly BalanceCorridors? _corridors;
    private readonly ulong _seed;
    private readonly StringBuilder _csv = new(
        "seed,year,ruler,ruler_name,tier,bench_rank,independent,realm_counties,domain_counties,abstract_counties,regiments,court,"
        + "gross,domain,vassal,abstract,paid_to_liege,retinue,hire,levy,court_upkeep,construction,great_works,deeds,mercenaries,war_other,net,gold,md12,treasury_md12,debt_stage,"
        + "domain_pct,vassal_pct,army_pct,court_pct,construction_pct,deeds_pct,savings_pct,"
        + "check_gross,check_domain,check_vassal,check_army,check_court,check_construction,check_savings,check_treasury\n");

    private readonly Dictionary<int, RealmPeriodTotals> _year = new();
    private readonly List<int> _years = new();
    private readonly List<Dictionary<int, Row>> _history = new();
    private readonly List<Fx> _accumulation = new();

    public EconomyReport(LoadedWorld lw, BalanceCorridors? corridors, ulong seed)
    {
        _lw = lw;
        _corridors = corridors;
        _seed = seed;
    }

    public string Csv => _csv.ToString();

    public void Add(CharacterId ruler, in RealmLedger l, Fx hire, Fx deeds)
    {
        _year.TryGetValue(ruler.Index, out RealmPeriodTotals t);
        t.Add(l, hire, deeds);
        _year[ruler.Index] = t;
    }

    /// <summary>
    /// Closes the year that ended on the current date (1 January). <paramref name="realms"/> are the primary titles
    /// of the day-0 independent realms; the summary follows each title's current holder (the life cycle can
    /// change holders and reuse character slots, so the summary history is keyed by title, not by character).
    /// </summary>
    public void CloseYear(List<TitleId> realms)
    {
        World w = _lw.World;
        int year = w.Date.Year - 1;
        var realm = new int[w.Characters.SlotCount];
        var direct = new int[w.Characters.SlotCount];
        var abs = new int[w.Characters.SlotCount];
        foreach (CountyId c in w.Counties)
        {
            ref CountyRow cr = ref w.Counties.Get(c);
            CharacterId h = w.Titles.Get(cr.Title).Holder;
            if (h.IsNone)
            {
                continue;
            }

            if (cr.Tenure == CountyTenure.Abstract)
            {
                abs[h.Index]++;
            }
            else
            {
                direct[h.Index]++;
            }

            for (int steps = 0; !h.IsNone && steps <= w.Characters.Count; steps++)
            {
                realm[h.Index]++;
                h = w.Characters.Get(h).Liege;
            }
        }

        var rows = new Dictionary<int, Row>();
        Fx sumGold = Fx.Zero, sumMd = Fx.Zero;
        foreach (CharacterId id in w.Rulers)
        {
            if (!_year.TryGetValue(id.Index, out RealmPeriodTotals t))
            {
                continue;
            }

            ref RulerRow ru = ref w.Rulers.Get(id);
            ref CharacterRow ch = ref w.Characters.Get(id);
            TitleTier tier = w.TopTier(id);
            BalanceVerdict v = _corridors != null
                ? BalanceCheck.Evaluate(_corridors, year, tier, realm[id.Index], t, ru.Gold, ru.Md12)
                : new BalanceVerdict { BenchRank = tier };
            var row = new Row { Tier = tier, Totals = t, Verdict = v, Gold = ru.Gold, Md12 = ru.Md12, Stage = ru.DebtStage, RealmCounties = realm[id.Index], Abstract = abs[id.Index] };
            rows[id.Index] = row;
            if (ru.Md12 > Fx.Zero)
            {
                sumGold += ru.Gold;
                sumMd += ru.Md12;
            }

            _csv.Append(Inv(_seed)).Append(',').Append(Inv(year)).Append(',')
                .Append(_lw.ContentId(id)).Append(',').Append(Cell(_lw.Name(id))).Append(',')
                .Append(Ranks[(int)tier]).Append(',').Append(Ranks[(int)v.BenchRank]).Append(',')
                .Append(ch.Liege.IsNone ? "1" : "0").Append(',')
                .Append(Inv(realm[id.Index])).Append(',').Append(Inv(direct[id.Index])).Append(',').Append(Inv(abs[id.Index])).Append(',')
                .Append(Inv(ru.TotalRegiments)).Append(',').Append(ru.Court.ToString().ToLowerInvariant()).Append(',')
                .Append(M(t.Gross)).Append(',').Append(M(t.Domain)).Append(',').Append(M(t.Vassal)).Append(',').Append(M(t.Abstract)).Append(',')
                .Append(M(t.Liege)).Append(',').Append(M(t.Retinue)).Append(',').Append(M(t.Hire)).Append(',').Append(M(t.Levy)).Append(',')
                .Append(M(t.Court)).Append(',').Append(M(t.Construction)).Append(',').Append(M(t.GreatWorks)).Append(',').Append(M(t.Deeds)).Append(',')
                .Append(M(t.Mercenaries)).Append(',').Append(M(t.WarOther)).Append(',').Append(M(t.Net)).Append(',')
                .Append(M(ru.Gold)).Append(',').Append(M(ru.Md12)).Append(',').Append(M(v.TreasuryMd12)).Append(',').Append(Stages[(int)ru.DebtStage]).Append(',')
                .Append(P(v.DomainShare)).Append(',').Append(P(v.VassalShare)).Append(',').Append(P(v.ArmyShare)).Append(',')
                .Append(P(v.CourtShare)).Append(',').Append(P(v.ConstructionShare)).Append(',').Append(P(v.DeedsShare)).Append(',').Append(P(v.SavingsShare)).Append(',')
                .Append(F(v.GrossFlag)).Append(',').Append(F(v.DomainFlag)).Append(',').Append(F(v.VassalFlag)).Append(',')
                .Append(F(v.ArmyFlag)).Append(',').Append(F(v.CourtFlag)).Append(',').Append(F(v.ConstructionFlag)).Append(',')
                .Append(F(v.SavingsFlag)).Append(',').Append(F(v.TreasuryFlag)).Append('\n');
        }

        var byRealm = new Dictionary<int, Row>();
        foreach (TitleId t in realms)
        {
            CharacterId holder = w.Titles.Get(t).Holder;
            if (!holder.IsNone && rows.TryGetValue(holder.Index, out Row hr))
            {
                hr.Holder = holder;
                byRealm[t.Index] = hr;
            }
        }

        _years.Add(year);
        _history.Add(byRealm);
        _accumulation.Add(sumMd > Fx.Zero ? sumGold / sumMd : Fx.Zero);
        _year.Clear();
    }

    /// <summary>Years closed so far (the year that ended at each 1 January).</summary>
    public IReadOnlyList<int> Years => _years;

    /// <summary>World accumulation index (Σ gold / Σ МД12 of rulers with МД12 &gt; 0) at the end of each year of <see cref="Years"/>.</summary>
    public IReadOnlyList<Fx> Accumulation => _accumulation;

    /// <summary>
    /// Adds the realm-years of the day-0 independent realms (by primary title, all years) to <paramref name="sink"/>:
    /// one entry per realm-year with its bench rank (11 §2.2) and verdict, for cross-seed medians.
    /// </summary>
    public void CollectRealmYears(List<TitleId> realms, List<KeyValuePair<TitleTier, BalanceVerdict>> sink)
    {
        for (int k = 0; k < _years.Count; k++)
        {
            foreach (TitleId t in realms)
            {
                if (_history[k].TryGetValue(t.Index, out Row r))
                {
                    sink.Add(new KeyValuePair<TitleTier, BalanceVerdict>(r.Verdict.BenchRank, r.Verdict));
                }
            }
        }
    }

    /// <summary>Text section of summary.txt for the day-0 independent realms (by primary title).</summary>
    public string Summary(List<TitleId> realms)
    {
        var sb = new StringBuilder();
        if (_years.Count == 0)
        {
            return string.Empty;
        }

        sb.Append("\nBalance check, seed ").Append(Inv(_seed)).Append(" (11 §10.2–§10.4; bench rank = min(title rank, size class by counties 11 §2.2); ")
            .Append("money per month; shares of gross; flags: ok / low / high):\n");
        int[] checkpoints = _years.Count > 1 ? new[] { 0, _years.Count - 1 } : new[] { 0 };
        foreach (int k in checkpoints)
        {
            sb.Append("\nyear ").Append(Inv(_years[k])).Append('\n');
            sb.Append("realm".PadRight(36)).Append(" rk  bn   gross  dom%  vas%  army%  crt%  bld%  sav%  tr_MD12  stage  flags(g d v a c b s t)\n");
            foreach (TitleId t in realms)
            {
                if (!_history[k].TryGetValue(t.Index, out Row r))
                {
                    continue;
                }

                BalanceVerdict v = r.Verdict;
                sb.Append(Label(t, r.Holder).PadRight(36)).Append(' ')
                    .Append(Ranks[(int)r.Tier].PadRight(3)).Append(' ').Append(Ranks[(int)v.BenchRank].PadRight(3))
                    .Append(v.GrossMonthly.ToString(2).PadLeft(7))
                    .Append(P(v.DomainShare).PadLeft(6)).Append(P(v.VassalShare).PadLeft(6)).Append(P(v.ArmyShare).PadLeft(7))
                    .Append(P(v.CourtShare).PadLeft(6)).Append(P(v.ConstructionShare).PadLeft(6)).Append(P(v.SavingsShare).PadLeft(6))
                    .Append(v.TreasuryMd12.ToString(1).PadLeft(9)).Append(Stages[(int)r.Stage].PadLeft(7)).Append("  ")
                    .Append(S(v.GrossFlag)).Append(S(v.DomainFlag)).Append(S(v.VassalFlag)).Append(S(v.ArmyFlag))
                    .Append(S(v.CourtFlag)).Append(S(v.ConstructionFlag)).Append(S(v.SavingsFlag)).Append(S(v.TreasuryFlag)).Append('\n');
            }
        }

        sb.Append("\nflag letters: o = in corridor, - = below, + = above\n");

        // Treasury in МД12 of independent realms every 5 years.
        sb.Append("\nTreasury of independent realms in МД12 (end of year), seed ").Append(Inv(_seed)).Append(":\n");
        sb.Append("realm".PadRight(36));
        var cols = new List<int>();
        for (int k = 0; k < _years.Count; k++)
        {
            if (k == 0 || k == _years.Count - 1 || (_years[k] - _years[0]) % 5 == 4)
            {
                cols.Add(k);
                sb.Append(Inv(_years[k]).PadLeft(7));
            }
        }

        sb.Append('\n');
        foreach (TitleId t in realms)
        {
            sb.Append(Label(t, CharacterId.None).PadRight(36));
            foreach (int k in cols)
            {
                sb.Append((_history[k].TryGetValue(t.Index, out Row r) ? r.Verdict.TreasuryMd12.ToString(1) : "-").PadLeft(7));
            }

            sb.Append('\n');
        }

        // Medians over all realm-years of independent realms by bench rank; debt share.
        sb.Append("\nIndependent realm-years by bench rank (all years): n, median gross/mo, median treasury МД12, median army% / court% / build% / savings%, share of years in debt stage ≥ 1:\n");
        for (int rank = 1; rank <= 4; rank++)
        {
            var gross = new List<Fx>();
            var tr = new List<Fx>();
            var army = new List<Fx>();
            var court = new List<Fx>();
            var build = new List<Fx>();
            var save = new List<Fx>();
            int debt = 0;
            for (int k = 0; k < _years.Count; k++)
            {
                foreach (TitleId t in realms)
                {
                    if (_history[k].TryGetValue(t.Index, out Row r) && (int)r.Verdict.BenchRank == rank)
                    {
                        gross.Add(r.Verdict.GrossMonthly);
                        tr.Add(r.Verdict.TreasuryMd12);
                        army.Add(r.Verdict.ArmyShare);
                        court.Add(r.Verdict.CourtShare);
                        build.Add(r.Verdict.ConstructionShare);
                        save.Add(r.Verdict.SavingsShare);
                        debt += r.Stage != DebtStage.None ? 1 : 0;
                    }
                }
            }

            if (gross.Count == 0)
            {
                continue;
            }

            sb.Append("  ").Append(Ranks[rank].PadRight(3)).Append(" n=").Append(Inv(gross.Count).PadRight(5))
                .Append(" gross ").Append(Median(gross).ToString(2)).Append("  treasury ").Append(Median(tr).ToString(1))
                .Append("  army ").Append(P(Median(army))).Append("  court ").Append(P(Median(court)))
                .Append("  build ").Append(P(Median(build))).Append("  savings ").Append(P(Median(save)))
                .Append("  debt-years ").Append(P(Fx.FromRatio(debt, gross.Count))).Append('\n');
        }

        sb.Append("\nWorld accumulation index Σ gold / Σ МД12 (11 §10.4, BAL-052: 6–18):");
        for (int k = 0; k < _years.Count; k++)
        {
            if (k == 0 || k == _years.Count - 1 || (_years[k] - _years[0]) % 10 == 9)
            {
                sb.Append(' ').Append(Inv(_years[k])).Append(": ").Append(_accumulation[k].ToString(1)).Append(';');
            }
        }

        sb.Append('\n');
        return sb.ToString();
    }

    private string Label(TitleId realm, CharacterId holder)
    {
        if (holder.IsNone)
        {
            holder = _lw.World.Titles.Get(realm).Holder;
        }

        string label = _lw.Name(realm) + (holder.IsNone ? string.Empty : " — " + _lw.Name(holder));
        return label.Length > 35 ? label.Substring(0, 35) : label;
    }

    private static Fx Median(List<Fx> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private static string M(Fx v) => v.ToString(2);

    private static string P(Fx share) => (share * 100).ToString(1);

    private static string F(int flag) => BalanceCheck.FlagText(flag);

    private static string S(int flag) => flag < 0 ? "-" : (flag > 0 ? "+" : "o");

    private static string Inv(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Inv(ulong v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Cell(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";

    private struct Row
    {
        public CharacterId Holder;
        public TitleTier Tier;
        public RealmPeriodTotals Totals;
        public BalanceVerdict Verdict;
        public Fx Gold;
        public Fx Md12;
        public DebtStage Stage;
        public int RealmCounties;
        public int Abstract;
    }
}
