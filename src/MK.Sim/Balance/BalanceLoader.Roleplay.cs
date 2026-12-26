using System;
using System.IO;
using MK.Sim.Roleplay;

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>balance/roleplay.yaml</c> (18 §7, 20 §6.4).</summary>
    public static partial class BalanceLoader
    {
        /// <summary>Numbers of the role-play layer.</summary>
        public const string RoleplayFile = "roleplay.yaml";

        /// <summary>Loads <c>roleplay.yaml</c> from <paramref name="directory"/> into <see cref="BalanceTables.Roleplay"/>; the defaults stay when it is absent.</summary>
        public static void LoadRoleplay(string directory, BalanceTables balance)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            string file = Path.Combine(directory, RoleplayFile);
            if (File.Exists(file))
            {
                balance.Roleplay = ParseRoleplay(File.ReadAllText(file), RoleplayFile);
            }
        }

        /// <summary>Parses <c>roleplay.yaml</c> strictly.</summary>
        public static RoleplayRules ParseRoleplay(string yaml, string file)
        {
            Map root = Root(yaml, file);
            if (root.Str("schema") != "mk.balance.roleplay/1")
            {
                throw root.Error("schema", "expected 'mk.balance.roleplay/1'");
            }

            root.Str("owner");
            root.Str("status");
            var r = new RoleplayRules();
            Map spy = root.Sub("spymaster");
            r.SpymasterDefenceDiv = spy.Int("spymaster_defence_div", 1, 100);
            r.GuardDefenceDiv = spy.Int("guard_defence_div", 1, 100);
            r.GuardPerPoint = spy.Fraction("guard_k");
            r.SeekPerPoint = spy.Fraction("seek_k");
            spy.Done();

            Map ai = root.Sub("ai");
            r.MoveThreshold = ai.Int("move_threshold", 0, 200);
            r.PlotAmbition = ai.Int("plot_ambition", 0, 200);
            r.PlotAmbitionPlayer = ai.Int("plot_ambition_player", 0, 200);
            r.AgainstPlayerMax = ai.Int("against_player_max", 0, 20);
            r.AgainstPlayerGapMonths = ai.Int("against_player_gap_months", 0, 240);
            r.HostileCooldownYears = ai.Int("hostile_cooldown_years", 0, 100);
            r.SameTargetYears = ai.Int("same_target_years", 0, 100);
            ai.Done();
            root.Done();
            return r;
        }
    }
}
