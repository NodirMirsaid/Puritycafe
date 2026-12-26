using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Sim.State;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Balance
{
    /// <summary>A closed range <c>[Min, Max]</c> of a balance corridor.</summary>
    public readonly struct FxRange
    {
        /// <summary>Creates the range.</summary>
        public FxRange(Fx min, Fx max)
        {
            Min = min;
            Max = max;
        }

        /// <summary>Lower bound.</summary>
        public Fx Min { get; }

        /// <summary>Upper bound.</summary>
        public Fx Max { get; }

        /// <summary>−1 below, 0 inside, +1 above the range.</summary>
        public int Compare(Fx value) => value < Min ? -1 : (value > Max ? 1 : 0);

        /// <inheritdoc/>
        public override string ToString() => Min.ToString(2) + "–" + Max.ToString(2);
    }

    /// <summary>Gross income corridor of one rank in one era (11 §10.2).</summary>
    public sealed class IncomeCorridor
    {
        /// <summary>First year of the era row (867, 1066, 1250, 1453).</summary>
        public int Era { get; set; }

        /// <summary>Rank.</summary>
        public TitleTier Rank { get; set; }

        /// <summary>Gross income, gold per month.</summary>
        public FxRange Gross { get; set; }

        /// <summary>Domain share of gross income.</summary>
        public FxRange DomainShare { get; set; }

        /// <summary>Vassal share of gross income.</summary>
        public FxRange VassalShare { get; set; }
    }

    /// <summary>Peace-time expense structure of one rank (11 §10.3), shares of gross income.</summary>
    public sealed class ExpenseCorridor
    {
        /// <summary>Rank.</summary>
        public TitleTier Rank { get; set; }

        /// <summary>Army (retinue).</summary>
        public FxRange Army { get; set; }

        /// <summary>Court (pomp).</summary>
        public FxRange Court { get; set; }

        /// <summary>Buildings and great works.</summary>
        public FxRange Construction { get; set; }

        /// <summary>Savings (balance).</summary>
        public FxRange Savings { get; set; }
    }

    /// <summary>Reserve targets of one rank (11 §10.4).</summary>
    public sealed class ReserveCorridor
    {
        /// <summary>Rank.</summary>
        public TitleTier Rank { get; set; }

        /// <summary>Treasury in МД12.</summary>
        public FxRange TreasuryMd12 { get; set; }

        /// <summary>Largest share of years in debt stage ≥ 1.</summary>
        public Fx DebtYearsMax { get; set; }
    }

    /// <summary>
    /// Target corridors of the economy (<c>balance/corridors.yaml</c>, schema <c>mk.balance.corridors/1</c>): 11 §10.2
    /// gross income and its structure, §10.3 expense structure, §10.4 reserves, §2.2 size classes. Used by the balance
    /// check of <c>mk-sim</c> and by tests; the simulation itself does not read it.
    /// </summary>
    public sealed class BalanceCorridors
    {
        /// <summary>File name in the balance directory.</summary>
        public const string FileName = "corridors.yaml";

        /// <summary>Minimum realm size (counties with vassals) of each rank, index = <see cref="TitleTier"/> (11 §2.2).</summary>
        public int[] SizeClassMinCounties { get; set; } = new int[5];

        /// <summary>Gross income corridors (11 §10.2), ordered by era then rank.</summary>
        public IReadOnlyList<IncomeCorridor> Income { get; set; } = Array.Empty<IncomeCorridor>();

        /// <summary>Expense corridors by rank (index = <see cref="TitleTier"/>; 0 unused).</summary>
        public ExpenseCorridor[] Expenses { get; set; } = new ExpenseCorridor[5];

        /// <summary>Reserve corridors by rank (index = <see cref="TitleTier"/>; 0 unused).</summary>
        public ReserveCorridor[] Reserves { get; set; } = new ReserveCorridor[5];

        /// <summary>World accumulation index Σ gold / Σ МД12 (11 §10.4, BAL-052).</summary>
        public FxRange WorldAccumulation { get; set; }

        /// <summary>Largest growth of the accumulation index per century (0.50).</summary>
        public Fx AccumulationGrowthPerCenturyMax { get; set; }

        /// <summary>Size class (rank) of a realm with <paramref name="counties"/> counties (11 §2.2).</summary>
        public TitleTier SizeClass(int counties)
        {
            TitleTier r = TitleTier.None;
            for (int t = 1; t < SizeClassMinCounties.Length; t++)
            {
                if (counties >= SizeClassMinCounties[t])
                {
                    r = (TitleTier)t;
                }
            }

            return r;
        }

        /// <summary>
        /// Rank a realm is compared with: the lower of its title tier and its size class (a kingdom of 8 counties is
        /// benchmarked as a duchy, 11 §2.2); <see cref="TitleTier.None"/> for the landless.
        /// </summary>
        public TitleTier BenchRank(TitleTier titleTier, int realmCounties)
        {
            TitleTier size = SizeClass(realmCounties);
            return size < titleTier ? size : titleTier;
        }

        /// <summary>Income corridor of the latest era row at or before <paramref name="year"/> (the first era before 867).</summary>
        public IncomeCorridor? IncomeAt(int year, TitleTier rank)
        {
            IncomeCorridor? atOrBefore = null, earliest = null;
            for (int i = 0; i < Income.Count; i++)
            {
                IncomeCorridor c = Income[i];
                if (c.Rank != rank)
                {
                    continue;
                }

                if (c.Era <= year && (atOrBefore == null || c.Era > atOrBefore.Era))
                {
                    atOrBefore = c;
                }

                if (earliest == null || c.Era < earliest.Era)
                {
                    earliest = c;
                }
            }

            return atOrBefore ?? earliest;
        }

        /// <summary>Loads <c>corridors.yaml</c> from <paramref name="directory"/>.</summary>
        public static BalanceCorridors LoadDirectory(string directory)
            => Parse(File.ReadAllText(Path.Combine(directory, FileName)), FileName);

        /// <summary>Parses a corridors document (schema <c>mk.balance.corridors/1</c>).</summary>
        public static BalanceCorridors Parse(string yaml, string file)
        {
            var stream = new YamlStream();
            try
            {
                stream.Load(new StringReader(yaml));
            }
            catch (YamlException ex)
            {
                throw new BalanceLoadException(file + ":" + ex.Start.Line + ": YAML syntax error: " + ex.Message);
            }

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode root))
            {
                throw new BalanceLoadException(file + ":1: expected one YAML mapping document");
            }

            if (Scalar(root, "schema", file) != "mk.balance.corridors/1")
            {
                throw new BalanceLoadException(file + ":1: schema: expected 'mk.balance.corridors/1'");
            }

            var c = new BalanceCorridors();
            foreach (YamlMappingNode m in Seq(root, "size_classes", file))
            {
                c.SizeClassMinCounties[(int)Rank(m, file)] = Int(m, "min_counties", file);
            }

            var income = new List<IncomeCorridor>();
            foreach (YamlMappingNode m in Seq(root, "gross_income", file))
            {
                income.Add(new IncomeCorridor
                {
                    Era = Int(m, "era", file),
                    Rank = Rank(m, file),
                    Gross = Range(m, "min", "max", file),
                    DomainShare = Range(m, "domain_min", "domain_max", file),
                    VassalShare = Range(m, "vassal_min", "vassal_max", file),
                });
            }

            c.Income = income;
            foreach (YamlMappingNode m in Seq(root, "expenses", file))
            {
                TitleTier r = Rank(m, file);
                c.Expenses[(int)r] = new ExpenseCorridor
                {
                    Rank = r,
                    Army = Range(m, "army_min", "army_max", file),
                    Court = Range(m, "court_min", "court_max", file),
                    Construction = Range(m, "construction_min", "construction_max", file),
                    Savings = Range(m, "savings_min", "savings_max", file),
                };
            }

            foreach (YamlMappingNode m in Seq(root, "reserves", file))
            {
                TitleTier r = Rank(m, file);
                c.Reserves[(int)r] = new ReserveCorridor
                {
                    Rank = r,
                    TreasuryMd12 = Range(m, "treasury_min", "treasury_max", file),
                    DebtYearsMax = Num(m, "debt_years_max", file),
                };
            }

            for (int t = 1; t < 5; t++)
            {
                if (c.Expenses[t] == null || c.Reserves[t] == null)
                {
                    throw new BalanceLoadException(file + ":1: expenses and reserves need all four ranks");
                }
            }

            if (!(root.Children.TryGetValue(new YamlScalarNode("world"), out YamlNode? w) && w is YamlMappingNode world))
            {
                throw new BalanceLoadException(file + ":1: world: required mapping");
            }

            c.WorldAccumulation = Range(world, "accumulation_min", "accumulation_max", file);
            c.AccumulationGrowthPerCenturyMax = Num(world, "accumulation_growth_per_century_max", file);
            return c;
        }

        private static string Scalar(YamlMappingNode m, string key, string file)
        {
            if (m.Children.TryGetValue(new YamlScalarNode(key), out YamlNode? n) && n is YamlScalarNode s && s.Value != null)
            {
                return s.Value;
            }

            throw new BalanceLoadException(file + ":" + m.Start.Line + ": " + key + ": required scalar");
        }

        private static IEnumerable<YamlMappingNode> Seq(YamlMappingNode m, string key, string file)
        {
            if (!(m.Children.TryGetValue(new YamlScalarNode(key), out YamlNode? n) && n is YamlSequenceNode seq))
            {
                throw new BalanceLoadException(file + ":" + m.Start.Line + ": " + key + ": required list");
            }

            var r = new List<YamlMappingNode>();
            foreach (YamlNode child in seq.Children)
            {
                r.Add(child as YamlMappingNode ?? throw new BalanceLoadException(file + ":" + child.Start.Line + ": " + key + ": expected mappings"));
            }

            return r;
        }

        private static Fx Num(YamlMappingNode m, string key, string file)
        {
            string s = Scalar(m, key, file);
            if (!Fx.TryParse(s, out Fx v) || v < Fx.Zero)
            {
                throw new BalanceLoadException(file + ":" + m.Start.Line + ": " + key + ": '" + s + "' is not a non-negative decimal");
            }

            return v;
        }

        private static int Int(YamlMappingNode m, string key, string file)
        {
            string s = Scalar(m, key, file);
            if (!int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int v))
            {
                throw new BalanceLoadException(file + ":" + m.Start.Line + ": " + key + ": '" + s + "' is not an integer");
            }

            return v;
        }

        private static FxRange Range(YamlMappingNode m, string min, string max, string file)
        {
            Fx a = Num(m, min, file), b = Num(m, max, file);
            if (b < a)
            {
                throw new BalanceLoadException(file + ":" + m.Start.Line + ": " + max + " is below " + min);
            }

            return new FxRange(a, b);
        }

        private static TitleTier Rank(YamlMappingNode m, string file)
        {
            switch (Scalar(m, "rank", file))
            {
                case "count": return TitleTier.County;
                case "duke": return TitleTier.Duchy;
                case "king": return TitleTier.Kingdom;
                case "emperor": return TitleTier.Empire;
                default: throw new BalanceLoadException(file + ":" + m.Start.Line + ": rank: expected count, duke, king or emperor");
            }
        }
    }
}
