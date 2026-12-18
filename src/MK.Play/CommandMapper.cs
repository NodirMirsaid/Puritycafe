using System;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// JSON → engine command (17 §9.2 Submit), an explicit switch over the command kinds (no reflection). The author is
    /// always the player's current character. Construction, council, marriage and event choices (16 §1, 17 §6.1) are
    /// added here by name when their commands exist in the core.
    /// </summary>
    internal static class CommandMapper
    {
        /// <summary>Kinds the shell can send today.</summary>
        public static readonly string[] Kinds =
        {
            "set_tax_level", "grant_title", "declare_war", "raise_army", "move_army", "siege_decision", "offer_peace", "disband_army",
            "prepare_claim", "propose_alliance", "hire_mercenary", "start_raid", "pay_danegeld",
        };

        public static Command? Map(Session s, JsonValue v, out string? error)
        {
            error = null;
            CharacterId me = s.Player;
            string kind = v.Str("kind") ?? string.Empty;
            switch (kind)
            {
                case "set_tax_level":
                    return Enum(v.Str("level"), out VassalContract level, ref error) ? new SetTaxLevelCommand(me, level) : null;
                case "grant_title":
                    {
                        TitleId t = s.Title(v.Str("title"));
                        CharacterId to = Ch(v.Str("recipient"));
                        return t.IsNone || to.IsNone ? Fail(ref error, "title or recipient") : new GrantTitleCommand(me, t, to);
                    }

                case "declare_war":
                    {
                        if (!Enum(v.Str("cb"), out CasusBelli cb, ref error))
                        {
                            return null;
                        }

                        TitleId t = s.Title(v.Str("target"));
                        return t.IsNone && cb != CasusBelli.Retaliation ? Fail(ref error, "target") : new DeclareWarCommand(me, cb, t);
                    }

                case "raise_army":
                    return new RaiseArmyCommand(me);
                case "move_army":
                    {
                        ArmyId army = ArmyId.FromPacked(Session.ParseH(v.Str("army")));
                        if (!Enum(v.Str("order") ?? "Move", out ArmyOrder order, ref error))
                        {
                            return null;
                        }

                        CountyId county = s.County(v.Str("county"));
                        ArmyId target = ArmyId.FromPacked(Session.ParseH(v.Str("target")));
                        return new MoveArmyCommand(me, army, order, county, target);
                    }

                case "siege_decision":
                    {
                        CountyId county = s.County(v.Str("county"));
                        return Enum(v.Str("choice"), out SiegeChoice choice, ref error) && !county.IsNone ? new SiegeDecisionCommand(me, county, choice) : Fail(ref error, "county or choice");
                    }

                case "offer_peace":
                    {
                        WarId war = WarId.FromPacked(Session.ParseH(v.Str("war")));
                        return Enum(v.Str("peace"), out PeaceKind peace, ref error) ? new OfferPeaceCommand(me, war, peace) : null;
                    }

                case "disband_army":
                    return new DisbandArmyCommand(me, ArmyId.FromPacked(Session.ParseH(v.Str("army"))));
                case "prepare_claim":
                    {
                        TitleId t = s.Title(v.Str("title"));
                        return t.IsNone ? Fail(ref error, "title") : new PrepareClaimCommand(me, t);
                    }

                case "propose_alliance":
                    return new ProposeAllianceCommand(me, Ch(v.Str("partner")));
                case "hire_mercenary":
                    return new HireMercenaryCommand(me, v.Int("company"));
                case "start_raid":
                    {
                        CountyId c = s.County(v.Str("county"));
                        return c.IsNone ? Fail(ref error, "county") : new StartRaidCommand(me, c);
                    }

                case "pay_danegeld":
                    return new PayDanegeldCommand(me, Ch(v.Str("raider")));
                default:
                    error = "unknown command kind '" + kind + "'";
                    return null;
            }
        }

        private static CharacterId Ch(string? s) => CharacterId.FromPacked(Session.ParseH(s));

        private static Command? Fail(ref string? error, string what)
        {
            error = "bad " + what;
            return null;
        }

        private static bool Enum<T>(string? s, out T value, ref string? error)
            where T : struct
        {
            if (s != null && System.Enum.TryParse(s, false, out value) && System.Enum.IsDefined(typeof(T), value))
            {
                return true;
            }

            value = default;
            error = "bad " + typeof(T).Name + " '" + (s ?? string.Empty) + "'";
            return false;
        }
    }
}
