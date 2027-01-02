using System;
using System.IO;

namespace MK.Sim.Balance
{
    /// <summary>Two numbers of the court gate: silent before <see cref="Min"/> days, open for sure at <see cref="Target"/>.</summary>
    public readonly struct CourtGap
    {
        /// <summary>Creates the gap.</summary>
        public CourtGap(int min, int target)
        {
            Min = min;
            Target = target;
        }

        /// <summary>Least days since the last court «Весть».</summary>
        public int Min { get; }

        /// <summary>Days by which the gate opens for sure.</summary>
        public int Target { get; }
    }

    /// <summary>
    /// The pace of the game (<c>balance/pace.yaml</c>, 24 §2.3–2.6). The numbers live in the file alone: tables built without it have
    /// no pace at all (every number is zero, nothing waits). Only the «Вести» of the player read them, so a world without a player
    /// does not depend on the file.
    /// </summary>
    public sealed class PaceRules
    {
        /// <summary>Days from the start of the game without a court or a system «Весть» (24 §2.3).</summary>
        public int QuietStartDays { get; set; }

        /// <summary>Months between two system «Вести».</summary>
        public int SystemGapMonths { get; set; }

        /// <summary>Days between any two non-historical «Вести» of the player: a system one and a court one share this gap.</summary>
        public int NonHistoricalGapDays { get; set; }

        /// <summary>Days after a historical «Весть» when no non-historical one opens (the turning point is heard alone).</summary>
        public int QuietAfterHistoricalDays { get; set; }

        /// <summary>
        /// Days a historical personal episode (<see cref="MK.Sim.Events.EventDef.Episode"/>) keeps after any other «Весть» of the player,
        /// while its own window allows. The date stays inside the window of the content. Historical nodes keep their dates.
        /// </summary>
        public int HistoricalSpacingDays { get; set; }

        /// <summary>An episode whose whole window is shorter than this never waits for <see cref="HistoricalSpacingDays"/>.</summary>
        public int ShortWindowDays { get; set; }

        /// <summary>Court gap in the first <see cref="CourtEarlyDays"/> of a reign (the new ruler meets his court).</summary>
        public CourtGap CourtGapEarly { get; set; }

        /// <summary>Court gap of a reign at peace after its beginning.</summary>
        public CourtGap CourtGapPeace { get; set; }

        /// <summary>Court gap while war is at the gates.</summary>
        public CourtGap CourtGapWar { get; set; }

        /// <summary>Length of the beginning of a reign, days.</summary>
        public int CourtEarlyDays { get; set; }

        /// <summary>Chance of the gate in the month its least days are over, percent.</summary>
        public int CourtGateMinPct { get; set; }

        /// <summary>Years before the same court «Весть» may come again (never twice in a reign).</summary>
        public int CourtRepeatYears { get; set; }

        /// <summary>Days before the same person is again the main actor of a court «Весть».</summary>
        public int CourtMainActorDays { get; set; }

        /// <summary>Host: one line «Голод в войске» for the realm in so many days.</summary>
        public int ToastSupplyDays { get; set; }

        /// <summary>Host: the same enemy army again within so many days goes to the feed alone.</summary>
        public int ToastEnemyNearDays { get; set; }

        /// <summary>Host: «Войско собрано» again within so many days goes to the feed alone.</summary>
        public int ToastMusteredDays { get; set; }

        /// <summary>Host and page: how long equal lines are waited for to be told as one.</summary>
        public int ToastMergeDays { get; set; }

        /// <summary>The court gap of today.</summary>
        public CourtGap CourtGapOf(bool war, bool early) => war ? CourtGapWar : early ? CourtGapEarly : CourtGapPeace;
    }

    /// <summary>Loader of <c>balance/pace.yaml</c> (24 §2.6).</summary>
    public static partial class BalanceLoader
    {
        /// <summary>The pace of «Вести» and of the lines from above.</summary>
        public const string PaceFile = "pace.yaml";

        /// <summary>Loads <c>pace.yaml</c> from <paramref name="directory"/> into <see cref="BalanceTables.Pace"/>; the file is required.</summary>
        public static void LoadPace(string directory, BalanceTables balance)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            string file = Path.Combine(directory, PaceFile);
            if (!File.Exists(file))
            {
                throw new BalanceLoadException(PaceFile + ":0: the file is missing (the pace has no numbers of its own in the code)");
            }

            balance.Pace = ParsePace(File.ReadAllText(file), PaceFile);
        }

        /// <summary>Parses <c>pace.yaml</c> strictly.</summary>
        public static PaceRules ParsePace(string yaml, string file)
        {
            Map root = Root(yaml, file);
            if (root.Str("schema") != "mk.balance.pace/1")
            {
                throw root.Error("schema", "expected 'mk.balance.pace/1'");
            }

            root.Str("owner");
            root.Str("status");
            var r = new PaceRules { QuietStartDays = root.Int("quiet_start_days", 0, 3650) };

            Map events = root.Sub("events");
            r.SystemGapMonths = events.Int("system_gap_months", 0, 240);
            r.NonHistoricalGapDays = events.Int("non_historical_gap_days", 0, 3650);
            r.QuietAfterHistoricalDays = events.Int("quiet_after_historical_days", 0, 3650);
            r.HistoricalSpacingDays = events.Int("historical_spacing_days", 0, 365);
            r.ShortWindowDays = events.Int("short_window_days", 0, 3650);
            events.Done();

            Map court = root.Sub("court");
            r.CourtGapEarly = Gap(court, "gap_early");
            r.CourtGapPeace = Gap(court, "gap");
            r.CourtGapWar = Gap(court, "gap_war");
            r.CourtEarlyDays = court.Int("early_days", 0, 36500);
            r.CourtGateMinPct = court.Int("gate_min_pct", 0, 100);
            r.CourtRepeatYears = court.Int("repeat_years", 0, 100);
            r.CourtMainActorDays = court.Int("main_actor_days", 0, 3650);
            court.Done();

            Map toasts = root.Sub("toasts");
            r.ToastSupplyDays = toasts.Int("supply_days", 0, 3650);
            r.ToastEnemyNearDays = toasts.Int("enemy_near_days", 0, 3650);
            r.ToastMusteredDays = toasts.Int("mustered_days", 0, 3650);
            r.ToastMergeDays = toasts.Int("merge_days", 0, 365);
            toasts.Done();
            root.Done();
            return r;
        }

        private static CourtGap Gap(Map court, string key)
        {
            Map m = court.Sub(key);
            var g = new CourtGap(m.Int("min", 0, 3650), m.Int("target", 0, 3650));
            if (g.Target < g.Min)
            {
                throw m.Error("target", "must not be below min");
            }

            m.Done();
            return g;
        }
    }
}
