using System.Collections.Generic;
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
            "start_construction", "cancel_construction", "found_holding", "set_burh_hides", "plan_construction", "set_build_automation", "field_work",
            "raise_local_levy", "respond_peace", "block_river", "battle_card", "battle_deploy", "set_array", "battle_order", "set_battle_step", "set_auto_battle", "set_card_battles", "prisoner_decision", "set_raid_intent",
            "marry", "appoint_council", "set_council_task", "choose_event_option",
            "choose_vow", "abandon_vow", "interact", "start_scheme", "scheme_decision", "secret_decision", "set_guardian",
            "set_education_focus", "use_hook",
            "assign_commander", "assign_noble", "merge_armies", "split_army", "muster_household",
            "claim_deed",
        };

        private static readonly string[] SchemeChoices = { "hasten", "wait", "lie_low", "abandon" };
        private static readonly string[] SecretChoices = { "hold", "reveal", "keep" };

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
                        return t.IsNone && cb != CasusBelli.Retaliation ? Fail(ref error, "target") : new DeclareWarCommand(me, cb, t, v.Str("muster"));
                    }

                case "raise_army":
                    {
                        // 23 §7.2: no «who» is «all», as in the journals of the earlier saves
                        string? who = v.Str("who");
                        string? at = v.Str("point");
                        if (string.IsNullOrEmpty(at))
                        {
                            return string.IsNullOrEmpty(who) ? new RaiseArmyCommand(me) : new RaiseArmyCommand(me, who);
                        }

                        CountyId point = s.County(at);
                        return point.IsNone ? Fail(ref error, "point") : new RaiseArmyCommand(me, string.IsNullOrEmpty(who) ? RaiseArmyCommand.All : who, point);
                    }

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
                case "assign_commander":
                    return new AssignCommanderCommand(me, ArmyId.FromPacked(Session.ParseH(v.Str("army"))), Ch(v.Str("character")));
                case "assign_noble":
                    // 19 §10.2/§10.6: the slot in JSON counts from 1, as in the army view; the command counts from 0.
                    return new AssignNobleCommand(me, ArmyId.FromPacked(Session.ParseH(v.Str("army"))), v.Int("slot", 0) - 1, Ch(v.Str("character")), v.Int("unit", 0));
                case "merge_armies":
                    return new MergeArmiesCommand(me, ArmyId.FromPacked(Session.ParseH(v.Str("army"))), ArmyId.FromPacked(Session.ParseH(v.Str("other"))));
                case "split_army":
                    {
                        var units = new List<int>();
                        foreach (JsonValue u in v["units"].Items)
                        {
                            units.Add((int)u.Number);
                        }

                        return new SplitArmyCommand(me, ArmyId.FromPacked(Session.ParseH(v.Str("army"))), units);
                    }

                case "muster_household":
                    return new MusterHouseholdCommand(me);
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
                case "start_construction":
                    return new StartConstructionCommand(me, Hold(v.Str("holding")), v.Int("line"));
                case "cancel_construction":
                    // without the line the order would silently name line 0 (the market) and fail for every other building
                    return v["line"].IsNull ? Fail(ref error, "line") : new CancelConstructionCommand(me, Hold(v.Str("holding")), v.Int("line"));
                case "found_holding":
                    {
                        CountyId c = s.County(v.Str("county"));
                        return c.IsNone || !Enum(v.Str("type"), out HoldingKind hk, ref error) ? Fail(ref error, "county or type") : new FoundHoldingCommand(me, c, v.Str("place") ?? string.Empty, hk);
                    }

                case "set_burh_hides":
                    return new SetBurhHidesCommand(me, Hold(v.Str("holding")), v.Int("hides"));
                case "plan_construction":
                    return new PlanConstructionCommand(me, Hold(v.Str("holding")), v.Int("line"), v.Bool("remove"));
                case "field_work":
                    {
                        // 24 §4.3: {county, work, col} — a малая работа (col 0 left, 1 centre, 2 right); {county, cancel: true} — stop the one under way.
                        CountyId c = s.County(v.Str("county"));
                        if (c.IsNone)
                        {
                            return Fail(ref error, "county");
                        }

                        if (v.Bool("cancel"))
                        {
                            return new FieldWorkCommand(me, c);
                        }

                        string? work = v.Str("work");
                        return string.IsNullOrEmpty(work) || work == "-" ? Fail(ref error, "work") : v["col"].IsNull ? Fail(ref error, "col") : new FieldWorkCommand(me, c, work!, v.Int("col"));
                    }

                case "set_build_automation":
                    return new SetBuildAutomationCommand(me, s.County(v.Str("county")), v.Bool("on"));
                case "raise_local_levy":
                    {
                        CountyId c = s.County(v.Str("county"));
                        return c.IsNone ? Fail(ref error, "county") : new RaiseLocalLevyCommand(me, c);
                    }

                case "respond_peace":
                    return new RespondPeaceCommand(me, Ch(v.Str("from")), WarId.FromPacked(Session.ParseH(v.Str("war"))), v.Bool("accept"));
                case "block_river":
                    return new BlockRiverCommand(me, ArmyId.FromPacked(Session.ParseH(v.Str("army"))), v.Bool("on", true));
                case "battle_card":
                    return new BattleCardCommand(me, v.Int("battle"), v.Int("phase"), v.Str("card") ?? "auto");
                case "battle_deploy":
                    {
                        // 22 §11.2, 23 §7.2: the line of the commander, a Готовый строй by its name (the page may send its cards along),
                        // or the columns left to right with the ids of our cards; remember — «Запомнить строй».
                        int battle = v.Int("battle", -1);
                        bool remember = v.Bool("remember");
                        if (v.Bool("auto"))
                        {
                            return new BattleDeployCommand(me, battle, remember);
                        }

                        if (v.Str("formation") is string formation)
                        {
                            return new BattleDeployCommand(me, battle, formation, remember);
                        }

                        return v["cols"].Kind != JsonKind.Array ? Fail(ref error, "cols") : new BattleDeployCommand(me, battle, Cols(v["cols"]), Ids(v["reserve"]), remember);
                    }

                case "set_array":
                    return (Command?)ArrayOf(s, v) ?? Fail(ref error, "cols");

                case "battle_order":
                    {
                        string order = v.Str("order") ?? string.Empty;
                        bool placed = order == "press" || order == "brace" || order == "unit" || order == "card";
                        string? card = order == "card" ? v.Str("card") : null;
                        int col = placed ? v.Int("col", -1) : -1;
                        return new BattleOrderCommand(me, v.Int("battle", -1), v.Int("round", -1), order, card == null ? col : s.CardColumn(card, col), order == "unit" ? v.Int("unit", 0) : 0, card);
                    }

                case "set_battle_step":
                    return new SetBattleStepCommand(me, v.Int("step", -1));
                case "set_auto_battle":
                    return new SetAutoBattleCommand(me, v.Bool("on"));
                case "set_card_battles":
                    return new SetCardBattlesCommand(me, v.Str("mode") ?? string.Empty);
                case "prisoner_decision":
                    return Enum(v.Str("action"), out PrisonerAction pa, ref error) ? new PrisonerDecisionCommand(me, Ch(v.Str("prisoner")), pa) : null;
                case "set_raid_intent":
                    return Enum(v.Str("intent"), out RaidIntent ri, ref error) ? new SetRaidIntentCommand(me, ArmyId.FromPacked(Session.ParseH(v.Str("army"))), ri) : null;
                case "marry":
                    {
                        CharacterId a = Ch(v.Str("a"));
                        CharacterId b = Ch(v.Str("b"));
                        return a.IsNone || b.IsNone ? Fail(ref error, "couple") : new MarryCommand(me, a, b);
                    }

                case "appoint_council":
                    return Enum(v.Str("seat"), out CouncilSeatKind seat, ref error) ? new AppointCouncilCommand(me, seat, Ch(v.Str("character"))) : null;
                case "set_council_task":
                    {
                        if (!Enum(v.Str("seat"), out CouncilSeatKind seat2, ref error) || !Enum(v.Str("task"), out CouncilTask task, ref error))
                        {
                            return null;
                        }

                        return new SetCouncilTaskCommand(me, seat2, task, s.County(v.Str("county")));
                    }

                case "set_county_tenure":
                    {
                        CountyId c = s.County(v.Str("county"));
                        return c.IsNone ? Fail(ref error, "county")
                            : Session.TenureArg(v.Str("tenure"), out CountyTenure tenure) ? new SetCountyTenureCommand(me, c, tenure) : Fail(ref error, "tenure");
                    }

                case "claim_deed":
                    {
                        string? deed = v.Str("deed");
                        return string.IsNullOrEmpty(deed) ? Fail(ref error, "deed") : new ClaimDeedCommand(me, deed!);
                    }

                case "choose_event_option":
                    return new ChooseEventOptionCommand(me, v.Int("instance", -1), v.Int("option", -1));
                case "choose_vow":
                    return new MK.Sim.Roleplay.ChooseVowCommand(me, v.Str("vow") ?? string.Empty);
                case "abandon_vow":
                    return new MK.Sim.Roleplay.AbandonVowCommand(me);
                case "interact":
                    return new MK.Sim.Roleplay.InteractCommand(me, v.Str("action") ?? string.Empty, Ch(v.Str("target")), v.Int("arg", 0), Ch(v.Str("hook")));
                case "start_scheme":
                    return new MK.Sim.Roleplay.StartSchemeCommand(me, v.Str("scheme") ?? string.Empty, Ch(v.Str("target")), Ch(v.Str("third")));
                case "scheme_decision":
                    {
                        int c = Array.IndexOf(SchemeChoices, v.Str("choice") ?? string.Empty);
                        return c < 0 ? Fail(ref error, "choice") : new MK.Sim.Roleplay.SchemeDecisionCommand(me, v.Int("scheme", -1), c + 1);
                    }

                case "secret_decision":
                    {
                        int c = Array.IndexOf(SecretChoices, v.Str("choice") ?? string.Empty);
                        return c < 0 ? Fail(ref error, "choice") : new MK.Sim.Roleplay.SecretDecisionCommand(me, v.Int("secret", -1), c + 1);
                    }

                case "set_guardian":
                    return new MK.Sim.Roleplay.SetGuardianCommand(me, Ch(v.Str("child")), Ch(v.Str("guardian")));
                case "set_education_focus":
                    return new MK.Sim.Roleplay.SetEducationFocusCommand(me, Ch(v.Str("child")), v.Str("focus") ?? string.Empty);
                case "use_hook":
                    return new MK.Sim.Roleplay.UseHookCommand(me, Ch(v.Str("over")), v.Str("purpose") ?? string.Empty, Session.ParseH(v.Str("arg")));
                default:
                    error = "unknown command kind '" + kind + "'";
                    return null;
            }
        }

        /// <summary>23 §7.2, command 72: the строй of an army — a Готовый строй by its name or the cards by columns; null when neither is given.</summary>
        internal static SetArrayCommand? ArrayOf(Session s, JsonValue v)
        {
            ArmyId army = ArmyId.FromPacked(Session.ParseH(v.Str("army")));
            return v.Str("formation") is string formation ? new SetArrayCommand(s.Player, army, formation)
                : v["cols"].Kind == JsonKind.Array ? new SetArrayCommand(s.Player, army, Cols(v["cols"]), Ids(v["reserve"])) : null;
        }

        private static List<IReadOnlyList<int>> Cols(JsonValue list)
        {
            var cols = new List<IReadOnlyList<int>>();
            foreach (JsonValue c in list.Items)
            {
                cols.Add(Ids(c));
            }

            return cols;
        }

        private static List<int> Ids(JsonValue list)
        {
            var ids = new List<int>();
            foreach (JsonValue i in list.Items)
            {
                ids.Add(i.Kind == JsonKind.Number && i.Number > 0 && i.Number <= int.MaxValue ? (int)i.Number : 0);
            }

            return ids;
        }

        private static HoldingId Hold(string? s) => HoldingId.FromPacked(Session.ParseH(s));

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
