using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// The table of three Колонны for the page (22 §12.1–12.4, package 1 — the sandbox): the queries <c>sandbox_battle</c> and
    /// <c>sandbox_order</c> and the forecast <c>deploy_preview</c>. The answers carry ready numbers and Russian lines; the page
    /// counts nothing. The sandbox keeps nothing between the calls: the answer holds a <c>state</c> (tale, seed and the
    /// player's choices) that the page sends back as it is, and the host replays the battle from it. It is not in the journal
    /// and never touches the world.
    /// </summary>
    public sealed partial class Session
    {
        // The id of a card on the table: side × 1000 + its place in the deck; of the enemy's — see EnemyPlace.
        private const int UnitsPerSide = 1000;

        private static readonly string[] WhereRu = { "слева", "в Середине", "справа" };
        private static readonly string[] IntoRu = { "в Левое крыло", "в Середину", "в Правое крыло" };
        private static readonly string[] OrderIds = { "none", "unit", "press", "brace", "card", "retreat" };

        private string _packDirectory = string.Empty;
        private List<LineTale>? _tales;

        private LineRules? LineTable => Rules?.Line;

        /// <summary>The tales of the pack, read on the first use.</summary>
        private List<LineTale> Tales => _tales ??= LineTable == null ? new List<LineTale>() : BalanceLoader.LoadTales(_packDirectory, LineTable, Rules!.Catalog);

        // ------------------------------------------------------------------ queries

        /// <summary><c>sandbox_battle</c> {tale, seed?, state?}: a new battle of a tale, or the battle of <c>state</c> as it stands.</summary>
        private void QSandboxBattle(JsonOut o, JsonValue args)
        {
            LineTableGame? g = OpenTable(args, out string? why);
            if (g == null)
            {
                Refuse(o, why);
                return;
            }

            WriteTable(o, g, null);
        }

        /// <summary>
        /// <c>sandbox_order</c> {state, …}: the bodies of <c>battle_deploy</c> ({cols, reserve} or {auto:true}) and of
        /// <c>battle_order</c> ({round, order, col, unit, card}). A refused one leaves the battle as it was and adds
        /// <c>refusalRu</c>.
        /// </summary>
        private void QSandboxOrder(JsonOut o, JsonValue args)
        {
            LineTableGame? g = args["state"].Kind == JsonKind.Object ? OpenTable(args, out string? why) : NoTable(out why);
            if (g == null)
            {
                Refuse(o, why);
                return;
            }

            if (args.Str("order") != null)
            {
                int round = args.Int("round", g.Battle.State.Round);
                why = g.Battle.Phase == LineSandboxPhase.Order && round != g.Battle.State.Round ? "Этот Круг уже сыгран" : TakeOrder(g, args);
            }
            else
            {
                why = TakeDeploy(g, args);
            }

            WriteTable(o, g, why);
        }

        /// <summary><c>deploy_preview</c> {state, cols, reserve}: «Надо» and the chance of a line before it is confirmed (22 §12.3).</summary>
        private void FDeployPreview(JsonOut o, JsonValue args)
        {
            LineTableGame? g = args["state"].Kind == JsonKind.Object ? OpenTable(args, out string? why) : NoTable(out why);
            if (g == null)
            {
                Refuse(o, why);
                return;
            }

            LineSandbox b = g.Battle;
            LineState s = b.State;
            why = b.Phase != LineSandboxPhase.Deploy ? "Строй уже стоит" : null;
            if (why == null)
            {
                byte[]? line = ReadLine(b, args, out why);
                if (line != null)
                {
                    s = b.Placed(line, out LineDeployRefusal refusal);
                    why = DeployWhy(b.Rules, refusal);
                }
            }

            o.Obj().Prop("ok", why == null).Prop("whyNotRu", why);
            WriteChance(o, b, s);
            o.Key("cols").Arr();
            for (int c = 0; c < s.Columns; c++)
            {
                LineNeedView v = LineBuild.Explain(b.Rules, s, c, LineOrder.None, LineOrder.None);
                o.Obj().Prop("col", c);
                WriteNeed(o, b, s, v);
                o.End();
            }

            o.EndArr().End();
        }

        // ------------------------------------------------------------------ the battle behind the answer

        private sealed class LineTableGame
        {
            public LineTableGame(LineSandbox battle) => Battle = battle;

            public LineSandbox Battle { get; }

            /// <summary>The player's line as the page sent it, a column per card; null — not placed yet.</summary>
            public byte[]? Line { get; set; }

            /// <summary>The player's Наказы, as given.</summary>
            public List<LineOrder> Orders { get; } = new List<LineOrder>();
        }

        private static LineTableGame? NoTable(out string? why)
        {
            why = "Нет боя: пришлите state из прошлого ответа";
            return null;
        }

        private static void Refuse(JsonOut o, string? why) => o.Obj().Prop("error", why ?? "нет боя").End();

        private LineTableGame? OpenTable(JsonValue args, out string? why)
        {
            why = null;
            LineRules? rules = LineTable;
            if (rules == null)
            {
                why = "Нет правил боя (battle.yaml)";
                return null;
            }

            JsonValue state = args["state"];
            bool old = state.Kind == JsonKind.Object;
            string id = (old ? state.Str("tale") : args.Str("tale")) ?? string.Empty;
            LineTale? tale = Tales.Find(t => t.Id == id);
            if (tale == null)
            {
                why = "Нет такого сказания: " + id;
                return null;
            }

            JsonValue from = old ? state : args;
            ulong seed = Options.Seed;
            string? text = from["seed"].Kind == JsonKind.Number ? from["seed"].NumberText : from.Str("seed");
            if (!string.IsNullOrEmpty(text) && !ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out seed))
            {
                why = "Неверный seed";
                return null;
            }

            var g = new LineTableGame(new LineSandbox(rules, tale, seed));
            if (!old)
            {
                return g;
            }

            JsonValue line = state["deploy"];
            if (line.Kind == JsonKind.Object)
            {
                why = TakeDeploy(g, line);
            }

            List<JsonValue> orders = state["orders"].Items;
            for (int i = 0; i < orders.Count && why == null; i++)
            {
                why = TakeOrder(g, orders[i]);
            }

            why = why == null ? null : "Запись боя не сходится с правилами: " + why;
            return why == null ? g : null;
        }

        private static string? TakeDeploy(LineTableGame g, JsonValue body)
        {
            LineSandbox b = g.Battle;
            if (b.Phase != LineSandboxPhase.Deploy)
            {
                return "Строй уже стоит";
            }

            byte[]? line = ReadLine(b, body, out string? why);
            if (line == null)
            {
                return why;
            }

            if (!b.Deploy(line, out LineDeployRefusal refusal))
            {
                return DeployWhy(b.Rules, refusal);
            }

            g.Line = line;
            return null;
        }

        private static string? TakeOrder(LineTableGame g, JsonValue body)
        {
            LineSandbox b = g.Battle;
            if (b.Phase == LineSandboxPhase.Deploy)
            {
                return "Сначала поставьте войско";
            }

            string kind = body.Str("order") ?? string.Empty;
            int col = body.Int("col", -1);
            if (kind == "auto" && body.Bool("all"))
            {
                // The whole rest of the battle is left to the commander.
                while (b.Phase == LineSandboxPhase.Order)
                {
                    LineOrder best = b.Advice();
                    b.Give(best);
                    g.Orders.Add(best);
                }

                return null;
            }

            LineOrder order;
            switch (kind)
            {
                case "none": order = LineOrder.None; break;
                case "retreat": order = LineOrder.Retreat; break;
                case "press": order = LineOrder.Press(col); break;
                case "brace": order = LineOrder.Brace(col); break;
                case "unit":
                    int unit = body.Int("unit", -1);
                    order = LineOrder.Enter(unit / UnitsPerSide == b.Player ? unit % UnitsPerSide : -1, col);
                    break;
                case "card":
                    // A Приём without a column has none, whatever the page sent along.
                    int card = b.Rules.CardIndex(body.Str("card") ?? string.Empty);
                    order = LineOrder.Play(card, card >= 0 && (b.Rules.Cards[card].Where == LineWhere.None || b.Rules.Cards[card].Has(LineCardFlags.AllColumns)) ? -1 : col);
                    break;
                case "auto":
                    if (b.Phase == LineSandboxPhase.Done)
                    {
                        return RefusalRu(b.Rules, LineRefusal.BattleOver, LineOrder.None);
                    }

                    order = b.Advice();
                    break;
                default: return "Неизвестный Наказ: " + kind;
            }

            LineRefusal refusal = b.Give(order);
            if (refusal != LineRefusal.None)
            {
                return RefusalRu(b.Rules, refusal, order);
            }

            g.Orders.Add(order);
            return null;
        }

        // The body of battle_deploy → a column per card of the player.
        private static byte[]? ReadLine(LineSandbox b, JsonValue body, out string? why)
        {
            why = null;
            int count = b.State.Sides[b.Player].Cards.Length;
            var line = new byte[count];
            if (body.Bool("auto"))
            {
                for (int i = 0; i < count; i++)
                {
                    line[i] = b.CommanderLine[i];
                }

                return line;
            }

            var seen = new bool[count];
            List<JsonValue> cols = body["cols"].Items;
            for (int c = 0; c <= cols.Count; c++)
            {
                bool reserve = c == cols.Count;
                List<JsonValue> ids = reserve ? body["reserve"].Items : cols[c].Items;
                for (int i = 0; i < ids.Count; i++)
                {
                    long id = ids[i].Number - (b.Player * UnitsPerSide);
                    if (id < 0 || id >= count || seen[id])
                    {
                        why = "Карта названа дважды или не ваша";
                        return null;
                    }

                    seen[id] = true;
                    line[id] = reserve ? LineState.ReserveCol : (byte)Math.Min(c, byte.MaxValue);
                }
            }

            if (Array.IndexOf(seen, false) >= 0)
            {
                why = "Не все карты поставлены";
                return null;
            }

            return line;
        }

        private static string? DeployWhy(LineRules rules, LineDeployRefusal refusal)
        {
            switch (refusal)
            {
                case LineDeployRefusal.None: return null;
                case LineDeployRefusal.EmptyColumn: return "В каждой Колонне должна стоять хотя бы одна карта";
                case LineDeployRefusal.ReserveCards: return ReserveCardsRu(rules);
                case LineDeployRefusal.ReservePower: return ReservePowerRu(rules);
                default: return "Нет такой Колонны";
            }
        }

        private static string ReserveCardsRu(LineRules rules) => "В Запасе не больше " + N(rules.ReserveMaxCards) + " карт";

        private static string ReservePowerRu(LineRules rules) => "В Запасе не больше " + N(rules.ReserveMaxPowerPct) + " % Мощи войска";

        private static string RefusalRu(LineRules rules, LineRefusal refusal, in LineOrder order)
        {
            LineCardDef? card = order.Kind == LineOrderKind.Card && order.Card >= 0 && order.Card < rules.Cards.Count ? rules.Cards[order.Card] : null;
            switch (refusal)
            {
                case LineRefusal.BattleOver: return "Бой окончен";
                case LineRefusal.NoColumn: return "Выберите Колонну";
                case LineRefusal.NotInReserve: return "Этой карты нет в Запасе";
                case LineRefusal.NoPressInSkirmish: return "В Стычке одна Колонна: навалиться не на кого";
                case LineRefusal.NotInHand: return "Этого Приёма нет на руке";
                case LineRefusal.WrongRound: return card == null ? "Не в этом Круге" : "Играется в Круге: " + RoundsRu(rules, card);
                case LineRefusal.WrongColumn: return card == null ? "Не в этой Колонне" : "Нужно: " + card.CondRu;
                case LineRefusal.NotInRelease: return "Этот Наказ откроется в следующих боях";
                case LineRefusal.TooEarly: return "Отступить можно со второго Круга";
                default: return "Этот Наказ дать нельзя";
            }
        }

        private static string RoundsRu(LineRules rules, LineCardDef card)
        {
            var names = new List<string>();
            for (int r = 0; r < LineRules.RoundCount; r++)
            {
                if (card.InRound(r))
                {
                    names.Add(rules.RoundNamesRu[r]);
                }
            }

            return string.Join(", ", names);
        }

        // ------------------------------------------------------------------ the answer

        private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static int Cell(LineState s, int col) => LineRound.SlotColumn(s, col);

        private static int UnitId(int side, int card) => (side * UnitsPerSide) + card;

        // The same for a card of either side. The enemy's are numbered without gaps — first those that stood in the line from the
        // start, then those of the Запас: a missing number does not tell who waits there (22 §4.2 п. 4).
        private static int UnitId(LineSandbox b, LineState s, int side, int card) => UnitId(side, side == b.Player || card < 0 ? card : EnemyPlace(s, side, card));

        private static int EnemyPlace(LineState s, int side, int card)
        {
            bool waited = Waited(s, side, card);
            int place = 0;
            for (int i = 0; i < s.Col[side].Length; i++)
            {
                bool other = Waited(s, side, i);
                place += (i < card && other == waited) || (waited && !other) ? 1 : 0;
            }

            return place;
        }

        // True for a card that waits in the Запас or has come from it.
        private static bool Waited(LineState s, int side, int card) => s.Col[side][card] == LineState.ReserveCol || s.Entered[side][card] != LineState.NotEntered;

        private static bool Attacks(LineSandbox b) => b.Player == LineState.Attacker;

        private static LineOrder Mine(LineSandbox b, in LineOrder order, bool attacker) => attacker == Attacks(b) ? order : LineOrder.None;

        private void WriteTable(JsonOut o, LineTableGame g, string? refusal)
        {
            LineSandbox b = g.Battle;
            LineRules rules = b.Rules;
            LineState s = b.State;
            LineTale tale = b.Tale;
            bool done = b.Phase == LineSandboxPhase.Done;
            int round = Math.Min(s.Round, LineRules.RoundCount - 1);
            o.Obj().Prop("id", tale.DiceId).Prop("v", 2).Prop("county", tale.County).Prop("placeRu", tale.PlaceRu).Prop("titleRu", tale.TitleRu);
            o.Prop("date", (string?)null).Prop("dateRu", tale.DateRu).Prop("great", (string?)null).Prop("skirmish", s.Columns == 1).Prop("columns", s.Columns);
            o.Prop("me", b.Player).Prop("attacker", LineState.Attacker).Prop("step", tale.Step);
            o.Prop("phase", b.Phase == LineSandboxPhase.Deploy ? "deploy" : done ? "done" : "order");
            o.Prop("round", round).Prop("roundNameRu", rules.RoundNamesRu[round]).Prop("roundEnds", (string?)null);
            WriteChance(o, b, s);
            WriteTiles(o, b, s);
            o.Key("sides").Arr();
            for (int side = 0; side < 2; side++)
            {
                WriteSide(o, b, s, side);
            }

            o.EndArr();
            o.Key("cols").Arr();
            for (int c = 0; c < s.Columns; c++)
            {
                WriteColumn(o, b, s, c);
            }

            o.EndArr();
            o.Key("reserve").Arr();
            for (int i = 0; i < s.Sides[b.Player].Cards.Length; i++)
            {
                if (s.Col[b.Player][i] == LineState.ReserveCol)
                {
                    WriteUnit(o, b, s, b.Player, i, true, b.Phase == LineSandboxPhase.Order);
                }
            }

            o.EndArr();
            WriteOrders(o, b, s);
            WriteHand(o, b, s);
            WriteDeploy(o, b);
            WriteRounds(o, b, s);
            o.Prop("canRetreat", b.Phase == LineSandboxPhase.Order && b.Check(LineOrder.Retreat) == LineRefusal.None);
            o.Prop("decided", done).Key("winner");
            if (done)
            {
                o.Num(s.Winner);
            }
            else
            {
                o.Null();
            }

            WriteReport(o, b, s);
            o.Key("tale").Obj().Prop("id", tale.Id).Prop("plate", tale.Plate.Length > 0 ? tale.Plate : null).Prop("textRu", tale.TextRu);
            bool hint = b.Phase == LineSandboxPhase.Order && tale.HintsRu[round].Length > 0 && (!tale.HintNeedsReserve[round] || s.ReserveCount(b.Player) > 0);
            o.Prop("hintRu", hint ? tale.HintsRu[round] : null);
            o.Prop("historyRu", done && tale.HistoryRu.Length > 0 ? tale.HistoryRu : null).Prop("review", tale.ReviewState).End();
            o.Prop("refusalRu", refusal);
            WriteState(o, g);
            o.End();
        }

        private static void WriteChance(JsonOut o, LineSandbox b, LineState s)
        {
            int chance;
            if (s.Decided)
            {
                chance = s.Winner == b.Player ? 100 : 0;
            }
            else
            {
                int attacker = LineOdds.Chance(b.Rules, s).Percent;
                chance = Attacks(b) ? attacker : 100 - attacker;
            }

            string cases = chance % 10 == 1 && chance % 100 != 11 ? " случае из 100" : " случаях из 100";
            o.Prop("chance", chance);
            o.Prop("chanceTextRu", s.Decided ? (chance > 0 ? "Поле за нами" : "Поле за врагом") : (Attacks(b) ? "Возьмём поле в " : "Удержим поле в ") + N(chance) + cases);
        }

        private static void WriteTiles(JsonOut o, LineSandbox b, LineState s)
        {
            LineRules rules = b.Rules;
            LineGround ground = rules.Ground;
            o.Key("tiles").Arr();
            for (int c = 0; c < s.Columns; c++)
            {
                LineTileDef tile = ground.Tiles[s.Tiles[c]];
                LineWorkDef? work = s.Works[c] == LineField.NoWork ? null : ground.Works[s.Works[c]];
                LineWorkDef? rule = work == null ? null : LineField.Rule(ground, work);
                o.Obj().Prop("col", c).Prop("id", tile.Id).Prop("nameRu", tile.NameRu).Prop("art", tile.Art).Key("work");
                if (work == null)
                {
                    o.Null();
                }
                else
                {
                    o.Obj().Prop("id", work.Id).Prop("nameRu", work.NameRu).Prop("art", work.Art).End();
                }

                o.Prop("place", Math.Min(ground.PlaceCap, tile.Place + (rule?.Place ?? 0))).Key("notesRu").Arr();
                if (tile.Place != 0)
                {
                    o.Str(tile.NameRu + ": обороне " + Signed(tile.Place));
                }

                if (tile.ExtraSuits != 0)
                {
                    o.Str("Против нападающего с главной картой " + SuitsRu(rules, tile.ExtraSuits, " или ") + " обороне ещё " + Signed(tile.ExtraPlace));
                }

                if (tile.AttackerBadSignRounds != 0)
                {
                    o.Str("Нападающий бросает с Дурным знаком: " + RoundMaskRu(rules, tile.AttackerBadSignRounds));
                }

                if (tile.Volley != 0)
                {
                    o.Str("Обстрел здесь " + Signed(tile.Volley));
                }

                if (tile.NoArrowSuits != 0)
                {
                    o.Str(NoArrowRu(rules, tile.NoArrowSuits, tile.NoArrowBoth));
                }

                if (work != null && rule != null)
                {
                    if (rule.Place != 0)
                    {
                        o.Str(work.NameRu + ": обороне " + Signed(rule.Place));
                    }

                    if (rule.TightCap != 0)
                    {
                        o.Str("Тесно: Числом у нападающего не больше " + Signed(rule.TightCap));
                    }

                    if (rule.DefenderGoodSignRounds != 0)
                    {
                        o.Str("Оборона бросает с Благим знаком: " + RoundMaskRu(rules, rule.DefenderGoodSignRounds));
                    }

                    if (rule.NoArrowSuits != 0 && rule.NoArrowSuits != tile.NoArrowSuits)
                    {
                        o.Str(NoArrowRu(rules, rule.NoArrowSuits, rule.NoArrowBoth));
                    }
                }

                o.EndArr().End();
            }

            o.EndArr();
        }

        private static string NoArrowRu(LineRules rules, uint suits, bool both)
            => SuitsRu(rules, suits, " и ") + (both ? ": здесь без Стрелки рода" : " нападающего: здесь без Стрелки рода");

        private static string SuitsRu(LineRules rules, uint mask, string glue)
        {
            var names = new List<string>();
            for (int i = 0; i < rules.Suits.Count; i++)
            {
                if ((mask & (1u << i)) != 0)
                {
                    names.Add(rules.Suits[i].NameRu);
                }
            }

            return string.Join(glue, names);
        }

        private static string RoundMaskRu(LineRules rules, int mask)
        {
            var names = new List<string>();
            for (int r = 0; r < LineRules.RoundCount; r++)
            {
                if ((mask & (1 << r)) != 0)
                {
                    names.Add(rules.RoundNamesRu[r]);
                }
            }

            return string.Join(", ", names);
        }

        private static void WriteSide(JsonOut o, LineSandbox b, LineState s, int side)
        {
            LineTaleSide t = b.Tale.Sides[side];
            LineSide me = s.Sides[side];
            bool ours = side == b.Player;
            bool open = ours || b.SeesReserve;
            int men = 0;
            int hand = 0;
            for (int i = 0; i < me.Cards.Length; i++)
            {
                // The men of a closed Запас would tell its card by subtraction: only those in the columns are counted.
                men += open || s.Col[side][i] != LineState.ReserveCol ? me.Cards[i].Men : 0;
            }

            for (int i = 0; i < LineState.HandSlots; i++)
            {
                hand += s.Hand[side][i] >= 0 && s.HandSlot(side, s.Hand[side][i]) >= 0 ? 1 : 0;
            }

            o.Obj().Prop("side", side).Prop("rel", ours ? "me" : "enemy").Prop("nameRu", me.NameRu).Prop("shortRu", t.ShortRu).Prop("men", men).Key("lead");
            if (t.LeadCard < 0)
            {
                o.Null();
            }
            else
            {
                // A commander who waits in the Запас is not told to the enemy.
                int col = s.Col[side][t.LeadCard];
                string id = t.LeaderIds[t.LeadCard];
                o.Obj().Prop("id", id.Length > 0 ? id : null).Prop("nameRu", me.Cards[t.LeadCard].LeaderNameRu).Prop("portrait", id.Length > 0 ? id : null).Prop("martial", me.Martial).Key("col");
                if (col < s.Columns)
                {
                    o.Num(col);
                }
                else
                {
                    o.Null();
                }

                o.End();
            }

            o.Prop("morale", s.Morale[side]).Prop("moraleStart", s.MoraleStart[side]).Key("moraleParts").Arr();
            o.Obj().Prop("ru", "Основание").Prop("v", b.Rules.MoraleBase).End();
            int sum = b.Rules.MoraleBase;
            for (int i = 0; i < t.MoraleParts.Count; i++)
            {
                sum += t.MoraleParts[i].Value;
                o.Obj().Prop("ru", t.MoraleParts[i].Ru).Prop("v", t.MoraleParts[i].Value).End();
            }

            if (sum != t.Morale)
            {
                o.Obj().Prop("ru", "Сверх предела не считается").Prop("v", t.Morale - sum).End();
            }

            o.EndArr().Prop("reserveCount", s.ReserveCount(side)).Key("reserve");
            if (!open)
            {
                o.Null();
            }
            else
            {
                o.Arr();
                for (int i = 0; i < me.Cards.Length; i++)
                {
                    if (s.Col[side][i] == LineState.ReserveCol)
                    {
                        WriteUnit(o, b, s, side, i, false, false);
                    }
                }

                o.EndArr();
            }

            o.Prop("handCount", hand).Prop("order", (string?)null).End();
        }

        private static void WriteColumn(JsonOut o, LineSandbox b, LineState s, int c)
        {
            LineRules rules = b.Rules;
            LineNeedView v = LineBuild.Explain(rules, s, c, LineOrder.None, LineOrder.None);
            o.Obj().Prop("col", c).Prop("nameRu", v.ColumnNameRu);
            WriteNeed(o, b, s, v);
            o.Key("status").Arr();
            for (int side = 0; side < 2; side++)
            {
                int main = side == 0 ? v.MainAttacker : v.MainDefender;
                if (s.IsShaken(side, c))
                {
                    WriteStatus(o, rules, "shaken", side);
                }

                if (main >= 0 && s.Sides[side].Cards[main].Has(LineTrait.Steady) && !s.IsSteadyUsed(side, c))
                {
                    WriteStatus(o, rules, "steady", side);
                }
            }

            LineWorkDef? work = s.Works[c] == LineField.NoWork ? null : LineField.Rule(rules.Ground, rules.Ground.Works[s.Works[c]]);
            if (work != null && work.TightCap != 0)
            {
                WriteStatus(o, rules, "tight", LineState.Attacker);
            }

            o.EndArr().Key("main").Arr();
            for (int side = 0; side < 2; side++)
            {
                o.Obj().Prop("unit", UnitId(b, s, side, side == 0 ? v.MainAttacker : v.MainDefender)).Prop("side", side).End();
            }

            o.EndArr().Key("power").Arr().Num(v.PowerAttacker).Num(v.PowerDefender).EndArr();
            o.Key("units").Arr();
            for (int side = 0; side < 2; side++)
            {
                for (int i = 0; i < s.Col[side].Length; i++)
                {
                    if (s.Col[side][i] == c)
                    {
                        WriteUnit(o, b, s, side, i, false, false);
                    }
                }
            }

            o.EndArr().End();
        }

        private static void WriteStatus(JsonOut o, LineRules rules, string id, int side)
        {
            LineTextDef? t = rules.Status(id);
            o.Obj().Prop("id", id).Prop("side", side).Prop("ru", t?.NameRu).Prop("textRu", t?.TextRu).Prop("art", t?.Art).End();
        }

        // need, needFor, sign, signRu, parts, arrows — the number of the player and what it is made of.
        private static void WriteNeed(JsonOut o, LineSandbox b, LineState s, LineNeedView v)
        {
            LineRules rules = b.Rules;
            int sign = Attacks(b) ? v.Sign : -v.Sign;
            o.Prop("need", Attacks(b) ? v.NeedAttacker : v.NeedDefender).Prop("needFor", "me").Prop("sign", sign);
            o.Prop("signRu", sign == 0 ? null : rules.Status(sign > 0 ? "good_sign" : "bad_sign")?.NameRu).Key("parts").Arr();
            for (int i = 0; i < v.Parts.Count; i++)
            {
                LinePart p = v.Parts[i];
                o.Obj().Prop("id", p.Id).Prop("ru", p.NameRu).Prop("side", p.Side).Prop("v", p.Value).Prop("hintRu", HintRu(b, p)).Prop("art", p.Art).End();
            }

            if (!v.Parts.Exists(p => p.Kind == LinePartKind.Numbers))
            {
                WriteEvenNumbers(o, b, s, v);
            }

            o.EndArr().Key("arrows").Arr();
            for (int i = 0; i < v.Parts.Count; i++)
            {
                LinePart p = v.Parts[i];
                if (p.Kind == LinePartKind.Arrow)
                {
                    int from = p.Side == 0 ? v.MainAttacker : v.MainDefender;
                    int to = p.Side == 0 ? v.MainDefender : v.MainAttacker;
                    o.Obj().Prop("from", UnitId(b, s, p.Side, from)).Prop("to", UnitId(b, s, 1 - p.Side, to)).Prop("v", p.Value).Prop("textRu", p.Note).End();
                }
            }

            o.EndArr();
        }

        // «Числом» of 0: nobody is stronger by a rung, but the player sees how much Мощь he lacks for the first one (22 §2.4).
        private static void WriteEvenNumbers(JsonOut o, LineSandbox b, LineState s, LineNeedView v)
        {
            int more = LineBuild.PowerToFirstRung(b.Rules, s, b.Player, v.Col);
            if (more <= 0)
            {
                return;
            }

            LineTextDef t = b.Rules.Parts[(int)LinePartKind.Numbers];
            string text = N(Attacks(b) ? v.PowerAttacker : v.PowerDefender) + " против " + N(Attacks(b) ? v.PowerDefender : v.PowerAttacker);
            o.Obj().Prop("id", t.Id).Prop("ru", t.NameRu).Prop("side", b.Player).Prop("v", 0);
            o.Prop("hintRu", text + ". Ещё " + N(more) + " Мощи нам — и станет " + Signed(1)).Prop("art", t.Art).End();
        }

        private static string? HintRu(LineSandbox b, in LinePart p)
        {
            if (p.Kind != LinePartKind.Numbers)
            {
                return string.IsNullOrEmpty(p.Note) ? null : p.Note;
            }

            string text = N(p.PowerOurs) + " против " + N(p.PowerTheirs);
            if (!string.IsNullOrEmpty(p.Note))
            {
                text += ". " + p.Note;
            }

            if (p.Side != b.Player)
            {
                return p.ToDrop > 0 ? text + ". Ещё " + N(p.ToDrop) + " Мощи нам — и станет " + (p.Value > 1 ? Signed(p.Value - 1) : "поровну") : text;
            }

            return p.ToRaise > 0 ? text + ". Ещё " + N(p.ToRaise) + " Мощи нам — и станет " + Signed(p.Value + 1) : text;
        }

        private static void WriteUnit(JsonOut o, LineSandbox b, LineState s, int side, int index, bool enter, bool open)
        {
            LineRules rules = b.Rules;
            LineCard card = s.Sides[side].Cards[index];
            int col = s.Col[side][index];
            o.Obj().Prop("id", UnitId(b, s, side, index)).Prop("side", side).Prop("kind", card.KindId).Prop("nameRu", card.NameRu);
            o.Prop("suit", rules.Suits[card.Suit].Id).Prop("suitRu", rules.Suits[card.Suit].NameRu).Prop("men", card.Men).Prop("power", LineBuild.Shown(card.Power));
            o.Prop("drill", card.Drill).Prop("gear", card.Gear).Key("traits").Arr();
            for (int i = 0; i < rules.TableTraits.Count; i++)
            {
                if (card.Has(rules.TableTraits[i].Flag))
                {
                    o.Obj().Prop("id", rules.TableTraits[i].Id).Prop("ru", rules.TableTraits[i].NameRu).Prop("textRu", rules.TableTraits[i].TextRu).End();
                }
            }

            o.EndArr().Key("leader");
            if (card.LeaderNameRu.Length == 0)
            {
                o.Null();
            }
            else
            {
                string id = b.Tale.Sides[side].LeaderIds[index];
                o.Obj().Prop("id", id.Length > 0 ? id : null).Prop("nameRu", card.LeaderNameRu).Prop("portrait", id.Length > 0 ? id : null).Key("prowess");
                if (card.LeaderSkill > 0)
                {
                    o.Num(card.LeaderSkill);
                }
                else
                {
                    o.Null();
                }

                o.End();
            }

            o.Prop("art", card.Art).Prop("main", col < s.Columns && LineBuild.MainCard(s, side, col) == index);
            if (enter)
            {
                o.Key("ifEnter").Arr();
                for (int c = 0; open && c < s.Columns; c++)
                {
                    LineOrder order = LineOrder.Enter(index, c);
                    LineState then = LineBuild.After(rules, s, side, order);
                    LineNeedView v = LineBuild.Explain(rules, then, c, Mine(b, order, true), Mine(b, order, false));
                    o.Obj().Prop("col", c).Prop("need", Attacks(b) ? v.NeedAttacker : v.NeedDefender).Prop("fresh", rules.FreshByRound[s.Round]);
                    o.Prop("freshOk", v.Parts.Exists(p => p.Kind == LinePartKind.Fresh)).End();
                }

                o.EndArr();
            }

            o.End();
        }

        private static void WriteOrders(JsonOut o, LineSandbox b, LineState s)
        {
            LineRules rules = b.Rules;
            o.Key("orders").Arr();
            if (b.Phase == LineSandboxPhase.Order)
            {
                if (s.Columns > 1 && rules.Opens(b.Tale.Step, LineOrderKind.Press))
                {
                    OrderHead(o, rules, "press").Key("ifCol").Arr();
                    for (int c = 0; c < s.Columns; c++)
                    {
                        o.Obj().Prop("col", c);
                        WriteNeeds(o, b, s, LineOrder.Press(c));
                        o.End();
                    }

                    o.EndArr().End();
                }

                if (rules.Opens(b.Tale.Step, LineOrderKind.Brace))
                {
                    OrderHead(o, rules, "brace").Key("ifCol").Null().End();
                }

                OrderHead(o, rules, "none").Key("ifCol").Null().End();
                OrderHead(o, rules, "auto").Key("ifCol").Null().End();
            }

            o.EndArr();
        }

        private static JsonOut OrderHead(JsonOut o, LineRules rules, string id)
        {
            LineTextDef? t = rules.OrderText(id);
            return o.Obj().Prop("kind", id).Prop("nameRu", t?.NameRu).Prop("textRu", t?.TextRu).Prop("art", t?.Art);
        }

        // needs[]: «Надо» of the player in every column under his Наказ.
        private static void WriteNeeds(JsonOut o, LineSandbox b, LineState s, in LineOrder order)
        {
            var needs = new int[s.Columns];
            LineBuild.NeedsIf(b.Rules, s, b.Player, order, needs);
            o.Key("needs").Arr();
            for (int c = 0; c < needs.Length; c++)
            {
                o.Num(Attacks(b) ? needs[c] : LineBuild.NeedOfDefender(needs[c]));
            }

            o.EndArr();
        }

        private static void WriteHand(JsonOut o, LineSandbox b, LineState s)
        {
            LineRules rules = b.Rules;
            o.Key("hand").Arr();
            for (int slot = 0; b.Phase == LineSandboxPhase.Order && slot < LineState.HandSlots; slot++)
            {
                int index = s.Hand[b.Player][slot];
                if (index < 0 || s.HandSlot(b.Player, index) < 0)
                {
                    continue;
                }

                LineCardDef card = rules.Cards[index];
                var can = new List<int>();
                LineRefusal why = LineRefusal.WrongColumn;
                bool wide = card.Where == LineWhere.None;
                for (int c = wide ? -1 : 0; c < (wide ? 0 : s.Columns); c++)
                {
                    LineRefusal r = b.Check(LineOrder.Play(index, c));
                    if (r == LineRefusal.None)
                    {
                        can.Add(c);
                    }
                    else
                    {
                        why = r;
                    }
                }

                o.Obj().Prop("id", card.Id).Prop("nameRu", card.NameRu).Prop("templateRu", rules.TemplateNamesRu[(int)card.Template]).Prop("textRu", card.TextRu).Prop("condRu", card.CondRu);
                o.Prop("ok", can.Count > 0).Prop("whyNotRu", can.Count > 0 ? null : RefusalRu(rules, why, LineOrder.Play(index)));
                o.Key("cols").Arr();
                for (int i = 0; i < can.Count; i++)
                {
                    if (can[i] >= 0)
                    {
                        o.Num(can[i]);
                    }
                }

                o.EndArr().Key("rounds").Arr();
                for (int r = 0; r < LineRules.RoundCount; r++)
                {
                    if (card.InRound(r))
                    {
                        o.Num(r);
                    }
                }

                o.EndArr().Prop("src", CardSourceRu(card)).Prop("rel", card.Rel).Prop("art", card.Art).Key("ifCol").Arr();
                for (int i = 0; i < can.Count; i++)
                {
                    LineOrder order = LineOrder.Play(index, can[i]);
                    o.Obj().Key("col");
                    if (can[i] >= 0)
                    {
                        o.Num(can[i]);
                    }
                    else
                    {
                        o.Null();
                    }

                    WriteNeeds(o, b, s, order);
                    o.Prop("noteRu", CardNoteRu(b, s, card, order)).End();
                }

                o.EndArr().End();
            }

            o.EndArr();
        }

        // The key of the source is for the makers; the player reads the name of the work and the place in it.
        private static string CardSourceRu(LineCardDef card)
        {
            bool real = card.Source.StartsWith("src.", StringComparison.Ordinal);
            string work = real ? SrcRu(card.Source) : "Допущение игры";
            return card.Locus.Length > 0 ? work + ", " + card.Locus : work;
        }

        private static string? CardNoteRu(LineSandbox b, LineState s, LineCardDef card, in LineOrder order)
        {
            var notes = new List<string>();
            LineState then = LineBuild.After(b.Rules, s, b.Player, order);
            if (then.Morale[b.Player] != s.Morale[b.Player])
            {
                notes.Add("Дух станет " + N(then.Morale[b.Player]));
            }

            string where = order.Col < 0 ? string.Empty : s.Columns == 1 ? " в Колонне" : " " + WhereRu[order.Col];
            if (card.Template == LineTemplate.Guard)
            {
                notes.Add("Проигрыш" + where + " мягче на ступени: " + N(card.Value));
            }
            else if (card.Template == LineTemplate.Sign)
            {
                notes.Add("Две кости" + where + ", берётся лучшая");
            }
            else if (card.Template == LineTemplate.Chase)
            {
                notes.Add("Погоня " + Signed(card.Value) + ", если поле за нами");
            }

            return notes.Count == 0 ? null : string.Join("; ", notes);
        }

        private static void WriteDeploy(JsonOut o, LineSandbox b)
        {
            LineState s = b.State;
            o.Key("deploy").Obj().Prop("canEdit", b.Phase == LineSandboxPhase.Deploy).Key("auto").Obj().Key("cols").Arr();
            for (int c = 0; c <= s.Columns; c++)
            {
                if (c == s.Columns)
                {
                    o.EndArr().Key("reserve");
                }

                o.Arr();
                for (int i = 0; i < b.CommanderLine.Count; i++)
                {
                    if (b.CommanderLine[i] == (c == s.Columns ? LineState.ReserveCol : c))
                    {
                        o.Num(UnitId(b.Player, i));
                    }
                }

                o.EndArr();
            }

            o.End().Key("limitsRu").Arr().Str("В каждой Колонне хотя бы одна карта").Str(ReserveCardsRu(b.Rules)).Str(ReservePowerRu(b.Rules)).EndArr().End();
        }

        // ------------------------------------------------------------------ the rounds played and the report

        private static void WriteRounds(JsonOut o, LineSandbox b, LineState s)
        {
            LineRules rules = b.Rules;
            o.Key("rounds").Arr();
            for (int i = 0; i < b.Records.Count; i++)
            {
                LineRoundRecord r = b.Records[i];
                o.Obj().Prop("n", r.Round).Prop("nameRu", rules.RoundNamesRu[r.Round]).Key("orders").Arr();
                for (int side = 0; side < 2; side++)
                {
                    LineOrder order = r.Orders[side];
                    o.Obj().Prop("side", side).Prop("kind", OrderIds[(int)order.Kind]).Prop("card", order.Kind == LineOrderKind.Card ? rules.Cards[order.Card].Id : null).Key("unit");
                    NumOrNull(o, order.Kind == LineOrderKind.Unit ? UnitId(b, s, side, order.Unit) : -1);
                    NumOrNull(o.Key("col"), order.Col);
                    o.Prop("textRu", b.Tale.Sides[side].ShortRu + ": " + OrderRu(b, s, side, order)).End();
                }

                o.EndArr().Key("rolls").Arr();
                for (int k = 0; k < r.Rolls.Count; k++)
                {
                    WriteRoll(o, b, s, r.Rolls[k]);
                }

                o.EndArr().Key("moraleBefore").Arr().Num(r.MoraleBefore[0]).Num(r.MoraleBefore[1]).EndArr();
                o.Key("moraleAfter").Arr().Num(r.MoraleAfter[0]).Num(r.MoraleAfter[1]).EndArr().End();
            }

            o.EndArr();
        }

        private static void NumOrNull(JsonOut o, int value)
        {
            if (value >= 0)
            {
                o.Num(value);
            }
            else
            {
                o.Null();
            }
        }

        private static string OrderRu(LineSandbox b, LineState s, int side, in LineOrder order)
        {
            LineRules rules = b.Rules;
            string name = rules.OrderText(OrderIds[(int)order.Kind])?.NameRu ?? string.Empty;
            string where = order.Col < 0 || s.Columns == 1 ? string.Empty : " " + WhereRu[order.Col];
            switch (order.Kind)
            {
                case LineOrderKind.Unit:
                    return s.Sides[side].Cards[order.Unit].NameRu + " " + (s.Columns == 1 ? "в бой" : IntoRu[order.Col]);
                case LineOrderKind.Card:
                    return rules.Cards[order.Card].NameRu + where;
                default:
                    return name + where;
            }
        }

        private static void WriteRoll(JsonOut o, LineSandbox b, LineState s, LineRoll r)
        {
            LineRules rules = b.Rules;
            bool att = Attacks(b);
            int loser = 1 - r.Winner;
            o.Obj().Prop("col", r.Col).Prop("need", att ? r.Need : LineBuild.NeedOfDefender(r.Need)).Prop("sign", att ? r.Sign : -r.Sign).Key("dice").Arr().Num(Die(att, r.First));
            if (r.Second != 0)
            {
                o.Num(Die(att, r.Second));
            }

            int nat = r.Natural == 0 ? 0 : Die(att, r.Natural);
            o.EndArr().Prop("kept", Die(att, r.Kept)).Prop("winner", r.Winner).Prop("over", r.Over).Prop("rung", rules.Rungs[r.Rung].Id).Prop("rungRu", rules.Rungs[r.Rung].NameRu);
            o.Key("moraleLoss").Arr().Num(loser == 0 ? r.Loss : 0).Num(loser == 1 ? r.Loss : 0).EndArr().Key("nat");
            NumOrNull(o, nat == 0 ? -1 : nat);
            NumOrNull(o.Key("shakenSet"), r.ShakenSet ? loser : -1);
            NumOrNull(o.Key("shakenCleared"), r.ShakenCleared ? r.Winner : -1);

            string text = (s.Columns == 1 ? string.Empty : rules.ColumnNamesRu[r.Col] + ": ") + rules.Rungs[r.Rung].NameRu.ToLowerInvariant() + " " + b.Tale.Sides[loser].WhomRu;
            text += nat == 0 ? string.Empty : nat == 1 ? "; Смятение" : "; Слава";
            text += r.ShakenSet ? "; Колонна дрогнула" : r.SteadySpent ? "; Стойкие не дрогнули" : string.Empty;
            text += r.Gain > 0 ? "; Дух победителя " + Signed(r.Gain) : string.Empty;
            o.Prop("textRu", char.ToUpperInvariant(text[0]) + text.Substring(1)).End();
        }

        private static int Die(bool attacker, int die) => attacker ? die : LineBuild.DieOfDefender(die);

        // 22 §12.2: what decided the battle. The losses, the pursuit and the fates come with the battles of the world.
        private static void WriteReport(JsonOut o, LineSandbox b, LineState s)
        {
            o.Key("report");
            if (b.Phase != LineSandboxPhase.Done)
            {
                o.Null();
                return;
            }

            bool won = s.Winner == b.Player;
            o.Obj().Prop("won", won).Prop("textRu", won ? b.Tale.WonRu : b.Tale.LostRu);
            WriteDeciders(o.Key("helped"), b, s, b.Player);
            WriteDeciders(o.Key("hurt"), b, s, 1 - b.Player);
            o.Key("cols").Arr();
            for (int c = 0; c < s.Columns; c++)
            {
                int wins = 0;
                int losses = 0;
                for (int i = 0; i < b.Records.Count; i++)
                {
                    for (int k = 0; k < b.Records[i].Rolls.Count; k++)
                    {
                        LineRoll r = b.Records[i].Rolls[k];
                        wins += r.Col == c && r.Winner == b.Player ? 1 : 0;
                        losses += r.Col == c && r.Winner != b.Player ? 1 : 0;
                    }
                }

                o.Obj().Prop("nameRu", b.Rules.ColumnNamesRu[Cell(s, c)]).Prop("wonRolls", wins).Prop("lostRolls", losses).Prop("shakenAtEnd", s.IsShaken(b.Player, c)).End();
            }

            o.EndArr().Prop("tipRu", (string?)null).Key("losses").Null().Key("pursuit").Null().Key("fates").Null().End();
        }

        // Up to three lines of a side without which a roll it won would have gone to the other side or been a lower rung.
        private static void WriteDeciders(JsonOut o, LineSandbox b, LineState s, int side)
        {
            const int Most = 3;
            LineRules rules = b.Rules;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            o.Arr();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < b.Records.Count; i++)
                {
                    LineRoundRecord rec = b.Records[i];
                    for (int k = 0; k < rec.Rolls.Count; k++)
                    {
                        LineRoll r = rec.Rolls[k];
                        for (int p = 0; r.Winner == side && p < r.Parts.Count && seen.Count < Most; p++)
                        {
                            LinePart part = r.Parts[p];
                            bool helps = (part.Side == side) == (part.Value > 0);
                            if (!helps)
                            {
                                continue;
                            }

                            int margin = r.Margin - (part.Side == LineState.Attacker ? part.Value : -part.Value);
                            bool attackerWins = LineRound.Wins(LineBuild.Need(rules, margin), r.Kept, out int over);
                            bool turned = attackerWins != (side == LineState.Attacker);
                            if (pass == 0 ? !turned : turned || rules.RungOf(over) >= r.RungRolled)
                            {
                                continue;
                            }

                            string name = part.Kind == LinePartKind.Place || part.Kind == LinePartKind.Card ? part.Note
                                : part.Kind == LinePartKind.Shaken ? part.NameRu + " (" + b.Tale.Sides[part.Side].ShortRu + ")" : part.NameRu;
                            string where = s.Columns == 1 ? string.Empty : " " + WhereRu[r.Col];
                            string text = name + " — " + rules.RoundNamesRu[rec.Round] + where + ": без этого "
                                + (turned ? "бросок остался бы за " + (side == b.Player ? "врагом" : "нами") : "исход был бы мягче");
                            if (seen.Add(name))
                            {
                                o.Obj().Prop("ru", text).Prop("art", part.Art).End();
                            }
                        }
                    }
                }
            }

            o.EndArr();
        }

        private static void WriteState(JsonOut o, LineTableGame g)
        {
            LineSandbox b = g.Battle;
            o.Key("state").Obj().Prop("tale", b.Tale.Id).Prop("seed", b.Seed.ToString(CultureInfo.InvariantCulture)).Key("deploy");
            if (g.Line == null)
            {
                o.Null();
            }
            else
            {
                o.Obj().Key("cols").Arr();
                for (int c = 0; c < b.State.Columns; c++)
                {
                    WriteLine(o, b, g.Line, (byte)c);
                }

                o.EndArr().Key("reserve");
                WriteLine(o, b, g.Line, LineState.ReserveCol);
                o.End();
            }

            o.Key("orders").Arr();
            for (int i = 0; i < g.Orders.Count; i++)
            {
                LineOrder order = g.Orders[i];
                o.Obj().Prop("order", OrderIds[(int)order.Kind]);
                if (order.Col >= 0)
                {
                    o.Prop("col", order.Col);
                }

                if (order.Kind == LineOrderKind.Unit)
                {
                    o.Prop("unit", UnitId(b.Player, order.Unit));
                }

                if (order.Kind == LineOrderKind.Card)
                {
                    o.Prop("card", b.Rules.Cards[order.Card].Id);
                }

                o.End();
            }

            o.EndArr().End();
        }

        private static void WriteLine(JsonOut o, LineSandbox b, byte[] line, byte col)
        {
            o.Arr();
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == col)
                {
                    o.Num(UnitId(b.Player, i));
                }
            }

            o.EndArr();
        }
    }
}
