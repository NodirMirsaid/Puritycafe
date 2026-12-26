using MK.Core;

namespace MK.Content.Validation
{
    /// <summary>
    /// Interval arithmetic on uncertain dates. "Definite" answers use EDTF bounds and are safe for
    /// blocking errors; "game" answers use the game dates and feed plausibility warnings.
    /// </summary>
    public static class DateMath
    {
        /// <summary>Largest possible age (whole years) of a person born in <paramref name="birth"/> at <paramref name="at"/>; null when unbounded.</summary>
        public static int? MaxAge(DateSpan birth, DateSpan at)
            => birth.Earliest != null && at.Latest != null ? at.Latest.Value.YearsSince(birth.Earliest.Value) : (int?)null;

        /// <summary>Smallest possible age (whole years); null when unbounded.</summary>
        public static int? MinAge(DateSpan birth, DateSpan at)
            => birth.Latest != null && at.Earliest != null ? at.Earliest.Value.YearsSince(birth.Latest.Value) : (int?)null;

        /// <summary>Age computed from game dates; null when either game date is unknown.</summary>
        public static int? GameAge(DateSpan birth, DateSpan at)
            => birth.Game != null && at.Game != null ? at.Game.Value.YearsSince(birth.Game.Value) : (int?)null;

        /// <summary>True when <paramref name="a"/> certainly ends before <paramref name="b"/> starts, with a margin in days.</summary>
        public static bool DefinitelyBefore(DateSpan a, DateSpan b, int marginDays = 0)
            => a.Latest != null && b.Earliest != null && a.Latest.Value.Days + marginDays < b.Earliest.Value.Days;

        /// <summary>True when the game dates say <paramref name="a"/> is before <paramref name="b"/>, with a margin in days.</summary>
        public static bool GameBefore(DateSpan a, DateSpan b, int marginDays = 0)
            => a.Game != null && b.Game != null && a.Game.Value.Days + marginDays < b.Game.Value.Days;

        /// <summary>Latest bound or game date (whichever is known first), for open-ended comparisons.</summary>
        public static GameDate? LatestOrGame(DateSpan d) => d.Latest ?? d.Game;

        /// <summary>Earliest bound or game date (whichever is known first).</summary>
        public static GameDate? EarliestOrGame(DateSpan d) => d.Earliest ?? d.Game;
    }
}
