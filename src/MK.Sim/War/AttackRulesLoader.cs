using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Sim.War;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>balance/attacks.yaml</c> (16 §2, stream play/sim-attacks): same strict rules as <c>war.yaml</c>.</summary>
    public static partial class BalanceLoader
    {
        /// <summary>Attack rules file (optional: without it <see cref="WarRules.Attacks"/> keeps the defaults with the Great Army off).</summary>
        public const string AttacksFile = "attacks.yaml";

        private static readonly string[] IntentKeys = { "plunder", "captives", "ravage", "seek_land" };
        private static readonly string[] PhaseKeys = { "clash", "melee", "pursuit" };
        private static readonly string[] ConditionKeys =
        {
            "none", "base", "shield_wall", "slope", "archers", "martial", "champion", "run_down", "cavalry", "uphill", "two_divisions", "sortie",
            "rampart", "retinue", "crews", "ruler", "await_mass", "bishop", "forage", "fen", "forest_def", "dawn_sortie", "night_slip", "fen_refuge", "to_ships",
        };

        private static readonly string[] StanceKeys = { "none", "push", "wall", "flank" };
        private static readonly string[] LeaderTypes = { "none", "morale", "roll", "reroll", "allies", "raven", "doubt" };
        private static readonly string[] GreatWhen = { "any", "open", "camp", "forage" };
        private static readonly string[] HostUnitKeys = { "spearmen", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry", "siege_engines" };

        private static void LoadAttacks(string directory, WarRules rules)
        {
            string path = Path.Combine(directory, AttacksFile);
            if (File.Exists(path))
            {
                rules.Attacks = ParseAttacks(File.ReadAllText(path), AttacksFile);
            }
        }

        /// <summary>Parses <c>attacks.yaml</c> text.</summary>
        public static AttackRules ParseAttacks(string yaml, string file)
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

            if (stream.Documents.Count != 1 || !(stream.Documents[0].RootNode is YamlMappingNode rootMap))
            {
                throw new BalanceLoadException(file + ":1: expected one YAML mapping document");
            }

            var root = new Map(rootMap, file, string.Empty);
            if (root.Str("schema") != "mk.balance.attacks/1")
            {
                throw root.Error("schema", "expected 'mk.balance.attacks/1'");
            }

            root.Str("owner");
            root.Str("status");
            var a = new AttackRules();

            Map rd = root.Sub("raids");
            a.PackDays = rd.Int("pack_days", 0, 60);
            a.FleeLoss = rd.Fraction("flee_loss");
            a.ScatterPenalty = rd.Int("scatter_penalty", 0, 20);
            a.WinnerLootShare = rd.Fraction("winner_loot_share");
            a.BurhProtection = rd.Fraction("burh_protection");
            a.BurhProtectionU = rd.NonNegative("burh_protection_u");
            a.MonasteryPerLevel = rd.NonNegative("monastery_per_level");
            a.CaptivesMinTier = rd.Int("captives_min_tier", 1, 4);
            a.SeekLandFromYear = rd.Int("seek_land_from_year", 0, 3000);
            a.ThreatMaxChance = rd.Fraction("threat_max_chance");
            a.BurntYears = rd.Int("burnt_years", 0, 50);
            a.AshesYears = rd.Int("ashes_years", 0, 50);
            Map ints = rd.Sub("intents");
            for (int i = 0; i < IntentKeys.Length; i++)
            {
                Map m = ints.Sub(IntentKeys[i]);
                a.Intents[i] = new RaidIntentRules
                {
                    Loot = m.NonNegative("loot"),
                    Speed = m.Positive("speed"),
                    Captives = m.Fraction("captives"),
                    Development = m.Int("development", 0, 100),
                    Control = m.Int("control", 0, 100),
                    Days = m.Int("days", 1, 365),
                    StallDays = m.Int("stall_days", 0, 3650),
                    EyedYears = m.Int("eyed_years", 0, 50),
                };
                m.Done();
            }

            ints.Done();
            rd.Done();

            Map al = root.Sub("alert");
            a.RumorSteps = al.Int("rumor_transitions", 1, 20);
            a.SpottedSteps = al.Int("spotted_transitions", 0, a.RumorSteps);
            a.RumorDays = al.Has("rumor_days") ? al.Int("rumor_days", 0, 60) : 0;
            al.Done();

            Map ll = root.Sub("local_levy");
            a.LocalLevyDaysMin = ll.Int("days_min", 0, 365);
            a.LocalLevyDaysMax = ll.Int("days_max", a.LocalLevyDaysMin, 365);
            a.LevyTermDays = ll.Int("levy_term_days", 1, 3650);
            a.LocalLevyAiRatio = ll.NonNegative("ai_min_ratio");
            a.LocalLevyHomeDays = ll.Int("home_days", 0, a.LocalLevyDaysMax);
            a.LocalLevyOfferRatio = ll.NonNegative("offer_min_ratio");
            ll.Done();

            Map rv = root.Sub("river");
            a.RiverSpeed = rv.Positive("speed");
            a.WalkSpeed = rv.Positive("walk_speed");
            a.BlockMinMen = rv.Int("block_min_men", 0, 1000000);
            a.BlockAdvantage = rv.Int("block_adv", 0, 50);
            a.AbandonDays = rv.Int("abandon_days", 0, 3650);
            a.AbandonPrestige = rv.NonNegative("abandon_prestige");
            a.PermanentBlockU = rv.NonNegative("permanent_block_u");
            foreach (Map r in rv.List("reaches"))
            {
                a.Reaches.Add(new RiverReach { NameRu = r.Str("river"), A = r.Str("a"), B = r.Str("b") });
                r.Done();
            }

            a.Mouths.AddRange(Bars(rv.Str("mouths")));
            a.Bridges.AddRange(Bars(rv.Str("bridges")));
            rv.Done();

            Map bt = root.Sub("battle");
            Map pw = bt.Sub("phase_weights");
            for (int i = 0; i < PhaseKeys.Length; i++)
            {
                a.PhaseWeights[i] = pw.Fraction(PhaseKeys[i]);
            }

            pw.Done();
            a.ClashDays = bt.Int("clash_days", 1, 60);
            a.MeleeMinDays = bt.Int("melee_min_days", 1, 60);
            a.MeleeSpreadDays = bt.Int("melee_spread_days", 0, 60);
            a.PursuitDays = bt.Int("pursuit_days", 1, 60);
            a.RetreatLosses = bt.Fraction("retreat_losses");
            a.HandSize = bt.Int("hand_size", 1, 8);
            if (bt.Has("round_weights"))
            {
                Map rw = bt.Sub("round_weights");
                for (int i = 0; i < PhaseKeys.Length; i++)
                {
                    a.RoundWeights[i] = rw.Int(PhaseKeys[i], 1, 4);
                }

                rw.Done();
            }

            if (bt.Has("morale_base"))
            {
                a.MoraleBase = bt.Int("morale_base", 1, 20);
                a.MoraleMin = bt.Int("morale_min", 1, 20);
                a.MoraleMax = bt.Int("morale_max", a.MoraleMin, 20);
                a.SkirmishMen = bt.Int("skirmish_men", 0, 100000);
                a.BigMen = bt.Int("big_men", 0, 100000);
                a.PursuitThreshold = bt.Int("pursuit_threshold", 1, 40);
                a.LoserLossBase = bt.Fraction("loser_loss_base");
                a.LoserLossPerMorale = bt.Fraction("loser_loss_per_morale");
                a.LoserLossBroken = bt.Fraction("loser_loss_broken");
                a.LoserLossPursuit = bt.Fraction("loser_loss_pursuit");
                a.LoserLossMax = bt.Fraction("loser_loss_max");
                a.WinnerLossBase = bt.Fraction("winner_loss_base");
                a.WinnerLossPerRound = bt.Fraction("winner_loss_per_round");
                a.WinnerLossPerMorale = bt.Fraction("winner_loss_per_morale");
                a.WinnerLossMax = bt.Fraction("winner_loss_max");
            }

            foreach (Map c in bt.List("cards"))
            {
                var card = new BattleCardDef { Id = c.Str("id"), NameRu = c.Str("name_ru") };
                foreach (string ph in Bars(c.Str("phases")))
                {
                    int k = Array.IndexOf(PhaseKeys, ph);
                    if (k < 0)
                    {
                        throw c.Error("phases", "unknown phase '" + ph + "'");
                    }

                    card.PhaseMask |= 1 << k;
                }

                int stance = Array.IndexOf(StanceKeys, c.Has("stance") ? c.Str("stance") : "none");
                if (stance < 0)
                {
                    throw c.Error("stance", "unknown stance");
                }

                card.Stance = (CardStance)stance;
                card.Cond = c.Str("cond");
                if (Array.IndexOf(ConditionKeys, card.Cond) < 0)
                {
                    throw c.Error("cond", "unknown condition");
                }

                card.Threshold = c.Has("threshold") ? c.NonNegative("threshold") : Fx.Zero;
                card.Roll = c.Has("roll") ? c.Int("roll", -10, 10) : 0;
                card.Sign = c.Has("sign") ? c.Int("sign", -1, 1) : 0;
                card.SignEnemy = c.Has("sign_enemy") ? c.Int("sign_enemy", -1, 1) : 0;
                card.DmgBonus = c.Has("dmg_bonus") ? c.Int("dmg_bonus", 0, 10) : 0;
                card.SelfDmgOnLoss = c.Has("self_dmg_on_loss") ? c.Int("self_dmg_on_loss", 0, 10) : 0;
                card.LossReduce = c.Has("loss_reduce") ? c.Int("loss_reduce", 0, 10) : 0;
                card.MoraleNow = c.Has("morale_now") ? c.Int("morale_now", -10, 10) : 0;
                card.LossMult = c.Has("loss_mult") ? c.Positive("loss_mult") : Fx.One;
                card.Pursuit = c.Has("pursuit") ? c.Int("pursuit", -10, 10) : 0;
                card.NoPursuit = c.Has("no_pursuit") && c.Int("no_pursuit", 0, 1) == 1;
                card.Cancels = c.Has("cancels") ? c.Str("cancels") : string.Empty;
                card.TextRu = c.Str("text_ru");
                card.CondRu = c.Str("cond_ru");
                card.Src = c.Str("src");
                card.Rel = c.Str("rel");
                c.Done();
                if (a.Card(card.Id) != null)
                {
                    throw bt.Error("cards", "duplicate card '" + card.Id + "'");
                }

                a.Cards.Add(card);
                if (a.Cards.Count > 127)
                {
                    // A played card is stored as an sbyte index in the battle row (and hashed); more would be cut silently.
                    throw bt.Error("cards", "more than 127 cards");
                }
            }

            if (bt.Has("great"))
            {
                foreach (Map g in bt.List("great"))
                {
                    var d = new GreatBattleDef { Id = g.Str("id"), Place = g.Str("place"), County = g.Str("county"), From = g.Int("from", 0, 3000), To = g.Int("to", 0, 3000), NameRu = g.Str("name_ru"), Rel = g.Str("rel") };
                    d.When = g.Str("when");
                    if (Array.IndexOf(GreatWhen, d.When) < 0)
                    {
                        throw g.Error("when", "unknown kind");
                    }

                    d.People.AddRange(Bars(g.Str("people")));
                    d.Cards.AddRange(g.Has("cards") ? Bars(g.Str("cards")) : Array.Empty<string>());
                    d.DefCards.AddRange(g.Has("def_cards") ? Bars(g.Str("def_cards")) : Array.Empty<string>());
                    d.EngCards.AddRange(g.Has("eng_cards") ? Bars(g.Str("eng_cards")) : Array.Empty<string>());
                    d.Free.AddRange(g.Has("free") ? Bars(g.Str("free")) : Array.Empty<string>());
                    g.Done();
                    CheckCards(a, g, "cards", d.Cards);
                    CheckCards(a, g, "def_cards", d.DefCards);
                    CheckCards(a, g, "eng_cards", d.EngCards);
                    a.Great.Add(d);
                }
            }

            if (bt.Has("leaders"))
            {
                foreach (Map l in bt.List("leaders"))
                {
                    var d = new LeaderCardDef { Ch = l.Str("ch"), NameRu = l.Str("name_ru"), Ability = l.Str("ability"), AbilityRu = l.Has("ability_ru") ? l.Str("ability_ru") : string.Empty, Src = l.Str("src"), Rel = l.Str("rel"), HowRu = l.Str("how_ru"), NameNoteRu = l.Has("name_note_ru") ? l.Str("name_note_ru") : string.Empty };
                    d.Type = l.Str("type");
                    if (Array.IndexOf(LeaderTypes, d.Type) < 0)
                    {
                        throw l.Error("type", "unknown ability type");
                    }

                    d.V = l.Has("v") ? l.Int("v", -10, 20) : 0;
                    d.Round = l.Has("round") ? l.Int("round", 0, 2) : -1;
                    d.County = l.Has("county") ? l.Str("county") : string.Empty;
                    d.With = l.Has("with") ? l.Str("with") : string.Empty;
                    d.Group = l.Has("group") ? l.Str("group") : string.Empty;
                    d.Cap = l.Has("cap") ? l.Int("cap", 0, 10) : 0;
                    d.FromYear = l.Has("from_year") ? l.Int("from_year", 0, 3000) : 0;
                    d.Hidden = l.Has("hidden") && l.Int("hidden", 0, 1) == 1;
                    if (l.Has("grants"))
                    {
                        d.Grants.AddRange(Bars(l.Str("grants")));
                    }

                    l.Done();
                    CheckCards(a, l, "grants", d.Grants);
                    if (a.Leader(d.Ch) != null)
                    {
                        throw bt.Error("leaders", "duplicate leader '" + d.Ch + "'");
                    }

                    a.Leaders.Add(d);
                }
            }

            bt.Done();

            Map pc = root.Sub("peace");
            a.BreakChancePerMonth = pc.Fraction("danegeld_break_chance_month");
            Map bp = pc.Sub("buy_peace");
            a.BuyPeaceBase = bp.NonNegative("base");
            a.BuyPeaceScoreDivisor = bp.Positive("score_divisor");
            a.BuyPeaceGrowth = bp.Positive("growth");
            a.BuyPeaceMinMonths = bp.Int("min_months", 0, 120);
            a.BuyPeaceTruceYears = bp.Int("truce_years", 0, 100);
            Map ac = bp.Sub("accept");
            a.AcceptPerMd = ac.NonNegative("per_md12");
            a.AcceptMdCap = ac.NonNegative("md12_cap");
            a.AcceptScoreWeight = ac.NonNegative("score_weight");
            a.AcceptStronger = ac.NonNegative("stronger");
            a.AcceptNoTarget = ac.NonNegative("no_target");
            a.AcceptWinter = ac.NonNegative("winter");
            a.AcceptLongWar = ac.NonNegative("long_war");
            a.AcceptBase = SignedFx(ac, "base");
            ac.Done();
            bp.Done();
            a.OfferDays = pc.Int("offer_days", 1, 365);
            a.OfferCooldownMonths = pc.Int("offer_cooldown_months", 0, 120);
            pc.Done();

            Map sg = root.Sub("siege");
            a.SiegeMinU = sg.NonNegative("min_u");
            a.OccupyDays = sg.Int("occupy_days", 1, 365);
            a.SupplyBase = sg.Int("supply_base", 0, 3650);
            a.SupplyPerU = sg.Int("supply_per_u", 0, 3650);
            a.SupplyPerDevelopment = sg.NonNegative("supply_per_development");
            a.StarveFactor = sg.Positive("starve_factor");
            var checks = new System.Collections.Generic.List<Fx>();
            foreach (string s in Bars(sg.Str("breach_checks")))
            {
                checks.Add(ParseFx(s, msg => sg.Error("breach_checks", msg)));
            }

            a.BreachChecks = checks.ToArray();
            a.BreachChance = sg.Fraction("breach_chance");
            a.BreachEngines = sg.Fraction("breach_engines");
            a.BreachGarrisonLoss = sg.Fraction("breach_garrison_loss");
            a.AssaultAdvantagePerU = sg.Int("assault_adv_per_u", 0, 50);
            a.ForkMinU = sg.NonNegative("fork_min_u");
            a.CampU = sg.NonNegative("camp_u");
            sg.Done();

            Map pr = root.Sub("prisoners");
            a.ReleaseOpinion = pr.Int("release_opinion", 0, 200);
            a.ReleaseOpinionYears = pr.Int("release_opinion_years", 0, 100);
            pr.Done();

            Map gh = root.Sub("great_host");
            a.HostEnabled = gh.Int("enabled", 0, 1) == 1;
            a.HostChronicleOnly = gh.Int("chronicle_only", 0, 1) == 1;
            a.HostLeaderDynasty = gh.Str("leader_dynasty");
            Map comp = gh.Sub("composition");
            for (int i = 0; i < HostUnitKeys.Length; i++)
            {
                a.HostComposition[i] = comp.Int(HostUnitKeys[i], 0, 100000);
            }

            comp.Done();
            a.HostReplenish = gh.Fraction("replenish_per_month");
            a.NodeWeight = gh.Positive("node_weight");
            a.NodeWindowYears = gh.Int("node_window_years", 0, 50);
            a.HostReachDays = gh.Positive("reach_days");
            a.HostDistanceDays = gh.Positive("distance_days");
            a.HostMinStrength = gh.Fraction("min_strength");
            a.HostMarchAfterDays = gh.Int("march_after_days", 0, 3650);
            a.HostRestDays = gh.Int("rest_days", 0, 3650);
            a.HostReturnShare = gh.Fraction("return_share");
            a.HostCardsOnce = gh.Int("schedule_cards_once", 0, 1) == 1;
            a.ForageChance = gh.Fraction("forage_chance");
            a.ForageShare = gh.Fraction("forage_share");
            a.ForageMinMen = gh.Int("forage_min_men", 1, 100000);
            a.ForageMaxMen = gh.Int("forage_max_men", a.ForageMinMen, 100000);
            a.ForageReachDays = gh.Positive("forage_reach_days");
            a.SeasonFrom = gh.Int("season_from", 1, 12);
            a.SeasonUntil = gh.Int("season_until", a.SeasonFrom, 12);
            a.PeacesBeforeDiscount = gh.Int("peaces_before_discount", 1, 100);
            a.DiscountYears = gh.Int("discount_years", 0, 100);
            foreach (Map n in gh.List("nodes"))
            {
                var node = new HostNode { From = n.Int("from", 0, 3000), County = n.Str("county"), NameRu = n.Str("name_ru") };
                node.Until = n.Int("until", node.From, 3000);
                n.Done();
                a.Nodes.Add(node);
            }

            if (gh.Has("start_county"))
            {
                a.HostStartCounty = gh.Str("start_county");
            }

            if (gh.Has("spare"))
            {
                Map sp = gh.Sub("spare");
                a.HostSpareRealm = sp.Str("realm");
                a.HostSpareUntil = ParseDay(sp, "until");
                a.HostSpareWeight = sp.Fraction("free_weight");
                sp.Done();
            }

            if (gh.Has("composition_cards"))
            {
                foreach (Map c in gh.List("composition_cards"))
                {
                    a.HostCards.Add(ParseHostCard(c));
                }
            }

            if (gh.Has("leaders"))
            {
                foreach (Map l in gh.List("leaders"))
                {
                    var step = new HostLeaderStep { From = ParseDay(l, "from") };
                    step.Leader = l.Has("leader") ? NoneDash(l.Str("leader")) : string.Empty;
                    step.CoLeader = l.Has("co") ? NoneDash(l.Str("co")) : string.Empty;
                    if (l.Has("nobles"))
                    {
                        step.Nobles.AddRange(Ids(l.Str("nobles")));
                    }

                    if (l.Has("gone"))
                    {
                        step.Gone.AddRange(Ids(l.Str("gone")));
                    }

                    if (l.Has("note_ru"))
                    {
                        step.NoteRu = l.Str("note_ru");
                    }

                    if (l.Has("cards"))
                    {
                        foreach (Map c in l.List("cards"))
                        {
                            step.Cards.Add(ParseHostCard(c));
                        }
                    }

                    l.Done();
                    if (a.HostLeaders.Count > 0 && step.From < a.HostLeaders[a.HostLeaders.Count - 1].From)
                    {
                        throw gh.Error("leaders", "the steps must go by date");
                    }

                    a.HostLeaders.Add(step);
                }
            }

            gh.Done();
            root.Done();
            return a;
        }

        private static void CheckCards(AttackRules a, Map m, string key, List<string> ids)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (a.Card(ids[i]) == null)
                {
                    throw m.Error(key, "unknown card '" + ids[i] + "'");
                }
            }
        }

        private static HostCardDef ParseHostCard(Map c)
        {
            var d = new HostCardDef { Kind = c.Str("kind"), Men = c.Int("men", 1, 100000) };
            d.Count = c.Has("count") ? c.Int("count", 1, 100) : 1;
            d.Leader = c.Has("leader") ? NoneDash(c.Str("leader")) : string.Empty;
            c.Done();
            return d;
        }

        private static string NoneDash(string s) => s == "-" ? string.Empty : s;

        private static GameDate ParseDay(Map m, string key)
        {
            string text = m.Str(key);
            if (!GameDate.TryParse(text, out GameDate d))
            {
                throw m.Error(key, "expected a date YYYY-MM-DD");
            }

            return d;
        }
    }
}
