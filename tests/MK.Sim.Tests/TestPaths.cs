using MK.Sim.Balance;
using MK.Sim.Life;

namespace MK.Sim.Tests;

/// <summary>Repository paths and the shared balance tables loaded from balance/.</summary>
internal static class TestPaths
{
    private static readonly Lazy<BalanceTables> LazyBalance = new(() => BalanceLoader.LoadDirectory(BalanceDir));
    private static readonly Lazy<StartRules> LazyStart867 = new(() => BalanceLoader.LoadStartRules(BalanceDir, "867"));
    private static readonly Lazy<DemographyTables> LazyDemography = new(() => DemographyLoader.LoadDirectory(BalanceDir));

    internal static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MedievalKingdoms.sln")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new InvalidOperationException("MedievalKingdoms.sln not found");
        }
    }

    internal static string BalanceDir => Path.Combine(RepoRoot, "balance");

    internal static string ContentDir => Path.Combine(RepoRoot, "content");

    internal static StartRules Start867 => LazyStart867.Value;

    internal static string GoldenDir => Path.Combine(RepoRoot, "tests", "MK.Sim.Tests", "Golden");

    internal static BalanceTables Balance => LazyBalance.Value;

    /// <summary>balance/demography.yaml (DYN-01).</summary>
    internal static DemographyTables Demography => LazyDemography.Value;
}
