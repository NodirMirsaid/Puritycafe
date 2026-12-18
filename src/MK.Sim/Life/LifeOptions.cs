namespace MK.Sim.Life
{
    /// <summary>History mode of a game (12 §1.6.2).</summary>
    public enum HistoryMode : byte
    {
        /// <summary>«Летопись» (default): historical births and arrivals on; historical deaths optional (off by default).</summary>
        Chronicle = 0,

        /// <summary>«Свободная история»: historical births and arrivals on but switchable; historical deaths off.</summary>
        Free = 1,

        /// <summary>«Отключено»: no historical births, arrivals or deaths.</summary>
        Off = 2,
    }

    /// <summary>
    /// Game settings of the life cycle (12 §1.6.2, §1.5.3–1.5.4, §1.6.3). Part of the game setup, so of the
    /// replay key, but not of the world state (the hash does not include them).
    /// </summary>
    public sealed class LifeOptions
    {
        /// <summary>History mode (default «Летопись»).</summary>
        public HistoryMode Mode { get; set; } = HistoryMode.Chronicle;

        /// <summary>Switch «Исторические рождения»; null means the default of the mode (on in Летопись and Свободная история).</summary>
        public bool? HistoricalBirths { get; set; }

        /// <summary>Switch «Пришельцы»; null means the default of the mode (on in Летопись and Свободная история).</summary>
        public bool? Arrivals { get; set; }

        /// <summary>Option «исторические смерти от болезней и старости» (12 §1.6.3); honoured in «Летопись» only; off by default.</summary>
        public bool HistoricalDeaths { get; set; }

        /// <summary>
        /// play/fix (17 §3.4, §7): with historical deaths on, the player's own character also dies on the historical day
        /// (Этельред I in April 871 — the realm passes to Альфред); off by default, so AI-only runs are unchanged.
        /// </summary>
        public bool PlayerHistoricalDeath { get; set; }

        /// <summary>Effective switch of historical births (forced off in <see cref="HistoryMode.Off"/>).</summary>
        public bool HistoricalBirthsEnabled => Mode != HistoryMode.Off && (HistoricalBirths ?? true);

        /// <summary>Effective switch of arrivals (forced off in <see cref="HistoryMode.Off"/>).</summary>
        public bool ArrivalsEnabled => Mode != HistoryMode.Off && (Arrivals ?? true);

        /// <summary>Effective switch of historical deaths (only «Летопись», 12 §1.6.2).</summary>
        public bool HistoricalDeathsEnabled => Mode == HistoryMode.Chronicle && HistoricalDeaths;

        /// <summary>
        /// Historical marriages from the content (spouse links dated after the start) are applied together with
        /// historical births: they are the precondition of those births (interim decision, docs/dev/s3-life.md).
        /// </summary>
        public bool HistoricalMarriagesEnabled => HistoricalBirthsEnabled;
    }
}
