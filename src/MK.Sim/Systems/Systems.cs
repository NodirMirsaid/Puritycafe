using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;

namespace MK.Sim
{
    /// <summary>Read-only context of the day being simulated (07 §4.2 <c>TickContext</c>).</summary>
    public readonly struct TickContext
    {
        /// <summary>Creates a context.</summary>
        public TickContext(GameDate date, ulong seed, BalanceTables balance)
        {
            Date = date;
            Seed = seed;
            Balance = balance;
        }

        /// <summary>The day being simulated (already set as <see cref="World.Date"/>).</summary>
        public GameDate Date { get; }

        /// <summary>World seed (first argument of every <see cref="Rng"/>).</summary>
        public ulong Seed { get; }

        /// <summary>Balance tables.</summary>
        public BalanceTables Balance { get; }
    }

    /// <summary>System run every day (07 §4.3 step 2: armies, battles, sieges, construction).</summary>
    public interface IDailySystem
    {
        /// <summary>Stable name (logs, profiling).</summary>
        string Name { get; }

        /// <summary>Runs for the day.</summary>
        void RunDaily(World world, in TickContext ctx);
    }

    /// <summary>Per-character monthly processing, spread over the month by buckets (07 §4.3 step 3).</summary>
    public interface ICharacterMonthlySystem
    {
        /// <summary>Stable name.</summary>
        string Name { get; }

        /// <summary>Processes one live character; called exactly once per month for it.</summary>
        void Run(World world, CharacterId character, in TickContext ctx);
    }

    /// <summary>Per-county monthly processing, spread over the month by buckets.</summary>
    public interface ICountyMonthlySystem
    {
        /// <summary>Stable name.</summary>
        string Name { get; }

        /// <summary>Processes one county; called exactly once per month for it.</summary>
        void Run(World world, CountyId county, in TickContext ctx);
    }

    /// <summary>Per-county yearly processing, spread over the year by buckets (07 §4.3 "Год (по корзинам)").</summary>
    public interface ICountyYearlySystem
    {
        /// <summary>Stable name.</summary>
        string Name { get; }

        /// <summary>Processes one county; called exactly once per year for it.</summary>
        void Run(World world, CountyId county, in TickContext ctx);
    }

    /// <summary>Realm-level system run on the 1st of every month (07 §4.3 step 5).</summary>
    public interface IMonthlySystem
    {
        /// <summary>Stable name.</summary>
        string Name { get; }

        /// <summary>Runs the monthly pulse.</summary>
        void RunMonthly(World world, in TickContext ctx);
    }

    /// <summary>System run on 1 January (07 §4.3: year summary; autosave lives in the host).</summary>
    public interface IYearlySystem
    {
        /// <summary>Stable name.</summary>
        string Name { get; }

        /// <summary>Runs the yearly pulse.</summary>
        void RunYearly(World world, in TickContext ctx);
    }

    /// <summary>
    /// Hook for character aging, health and natural death (DYN-01, 05 §5.6). Not part of Sprint 2: the
    /// hook is registered in the pipeline so that the bucket schedule is exercised and the system can be
    /// filled in without touching the tick. Age is never ticked (07 §4.3): it is derived from the birth date.
    /// </summary>
    public sealed class CharacterLifecycleSystem : ICharacterMonthlySystem
    {
        /// <inheritdoc/>
        public string Name => "character_lifecycle";

        /// <inheritdoc/>
        public void Run(World world, CharacterId character, in TickContext ctx)
        {
            // v0: intentionally empty (aging & natural death come with DYN-01).
        }
    }
}
