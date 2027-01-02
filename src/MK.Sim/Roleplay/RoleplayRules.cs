using MK.Core;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// Numbers of the role-play layer that are tuned by balance (<c>balance/roleplay.yaml</c>, 20 §6.4). The defaults equal the file, so
    /// a world built without the file plays by the same rules.
    /// </summary>
    public sealed class RoleplayRules
    {
        /// <summary>The spymaster's intrigue / this is always in the defence of his ruler (18 §7.1).</summary>
        public int SpymasterDefenceDiv { get; set; } = 2;

        /// <summary>«Беречь двор» adds the spymaster's intrigue / this once more (20 §8.5, И8).</summary>
        public int GuardDefenceDiv { get; set; } = 2;

        /// <summary>«Беречь двор»: monthly chance per point of intrigue to find a hostile scheme against the ruler before its midpoint.</summary>
        public Fx GuardPerPoint { get; set; } = Fx.FromRatio(2, 100);

        /// <summary>«Искать тайны»: monthly chance per point of intrigue to learn one secret of the court or of a direct vassal.</summary>
        public Fx SeekPerPoint { get; set; } = Fx.FromRatio(1, 100);

        /// <summary>Score above which an AI character makes its best move.</summary>
        public int MoveThreshold { get; set; } = 30;

        /// <summary>Ambition from which a kinsman or a vassal plots against his liege.</summary>
        public int PlotAmbition { get; set; } = 50;

        /// <summary>The same against the player's ruler.</summary>
        public int PlotAmbitionPlayer { get; set; } = 20;

        /// <summary>Hostile schemes against the player's ruler at a time.</summary>
        public int AgainstPlayerMax { get; set; } = 2;

        /// <summary>Months between the starts of two AI schemes against the player's ruler.</summary>
        public int AgainstPlayerGapMonths { get; set; } = 24;

        /// <summary>Years between two hostile schemes of one person.</summary>
        public int HostileCooldownYears { get; set; } = 3;

        /// <summary>Years before one AI character starts a hostile scheme of the same kind against the same person again, whatever came of the last one.</summary>
        public int SameTargetYears { get; set; } = 10;
    }
}
