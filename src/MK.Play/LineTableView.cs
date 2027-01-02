using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// The table of three Колонны for the page (22 §12.1–12.4, one writer for the sandbox and for the battles of the world, whose own part is
    /// in LineWorldView.cs): the queries <c>sandbox_battle</c> and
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

        private readonly HashSet<string> _people = new HashSet<string>(StringComparer.Ordinal);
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

        /// <summary><c>deploy_preview</c> {state | battle, cols, reserve | formation}: «Надо», the Мощь of the Колонны and the chance of a line before it is confirmed (22 §12.3, 23 §7.3).</summary>
        private void FDeployPreview(JsonOut o, JsonValue args)
        {
            if (!args["battle"].IsNull)
            {
                LineBoard? w = WorldBoard(args.Int("battle", -1));
                if (w == null)
                {
                    Refuse(o, NoWorldBattle);
                    return;
                }

                Preview(o, w, args);
                return;
            }

            LineTableGame? g = args["state"].Kind == JsonKind.Object ? OpenTable(args, out string? why) : NoTable(out why);
            if (g == null)
            {
                Refuse(o, why);
                return;
            }

            Preview(o, Board(g.Battle), args);
        }

        // The answer of deploy_preview: the board as it stands with the line of the page laid over it.
        private void Preview(JsonOut o, LineBoard b, JsonValue args)
        {
            LineState s = b.State;
            string? why = b.Phase != LineSandboxPhase.Deploy ? "Строй уже стоит" : null;
            if (why == null)
            {
                byte[]? line = ReadLine(b, args, out why);
                if (line != null)
                {
                    LineState placed = s.Clone();
                    Array.Copy(line, placed.Col[b.Player], line.Length);
                    LineDeployRefusal refusal = LineRound.CheckDeploy(b.Rules, placed, b.Player);
                    s = refusal == LineDeployRefusal.None ? placed : s;
                    why = DeployWhy(b.Rules, refusal);
                }
            }

            o.Obj().Prop("ok", why == null).Prop("whyNotRu", why);
            WriteChance(o, b, s);
            var power = new int[s.Columns];
            o.Key("cols").Arr();
            for (int c = 0; c < s.Columns; c++)
            {
                LineNeedView v = LineBuild.Explain(b.Rules, s, c, LineOrder.None, LineOrder.None);
                power[c] = Attacks(b) ? v.PowerAttacker : v.PowerDefender;
                o.Obj().Prop("col", c);
                WriteNeed(o, b, s, v);
                o.End();
            }

            o.EndArr().Key("colsPower").Arr();
            foreach (int p in power)
            {
                o.Num(p);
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

        private string? TakeDeploy(LineTableGame g, JsonValue body)
        {
            LineSandbox b = g.Battle;
            if (b.Phase != LineSandboxPhase.Deploy)
            {
                return "Строй уже стоит";
            }

            byte[]? line = ReadLine(Board(b), body, out string? why);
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
                    order = LineOrder.Play(b.Rules.CardIndex(body.Str("card") ?? string.Empty), CardColumn(b.Rules, body.Str("card"), col));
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

        // A Приём without a column has none, whatever the page sent along.
        private static int CardColumn(LineRules rules, string? id, int col)
        {
            int card = rules.CardIndex(id ?? string.Empty);
            return card >= 0 && (rules.Cards[card].Where == LineWhere.None || rules.Cards[card].Has(LineCardFlags.AllColumns)) ? -1 : col;
        }

        internal int CardColumn(string id, int col) => LineTable == null ? col : CardColumn(LineTable, id, col);

        // The body of battle_deploy → a column per card of the player: a Готовый строй, the commander's line or the cards themselves.
        private byte[]? ReadLine(LineBoard b, JsonValue body, out string? why)
        {
            why = null;
            int count = b.State.Sides[b.Player].Cards.Length;
            var line = new byte[count];
            if (body.Bool("auto") && b.CommanderLine != null)
            {
                for (int i = 0; i < count; i++)
                {
                    line[i] = b.CommanderLine[i];
                }

                return line;
            }

            if (body.Str("formation") is string id0 && !body.Bool("auto"))
            {
                int f = b.Rules.FormationIndex(id0);
                string? no = f < 0 ? "unknown formation" : LineFormations.Code(b.Rules.Formations[f], LineFormations.Fits(b.Rules, b.Rules.Formations[f], b.State, b.Player));
                if (no != null)
                {
                    why = LineReasonRu(no);
                    return null;
                }

                LineState laid = b.State.Clone();
                LineFormations.Lay(b.Rules, b.Rules.Formations[f], laid, b.Player);
                return laid.Col[b.Player];
            }

            var seen = new bool[count];
            List<JsonValue> cols = body["cols"].Items;
            for (int c = 0; c <= cols.Count; c++)
            {
                bool reserve = c == cols.Count;
                List<JsonValue> ids = reserve ? body["reserve"].Items : cols[c].Items;
                for (int i = 0; i < ids.Count; i++)
                {
                    int id = b.OwnIndex(ids[i].Number);
                    if (id < 0 || seen[id])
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
                case LineDeployRefusal.EmptyColumn: return "В каждой Колонне нужна хотя бы одна карта";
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
                case LineRefusal.TooEarly: return "Отступить можно не раньше Круга: " + rules.RoundNamesRu[rules.RetreatFromRound];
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

        // The same for a card of either side: one's own keeps the id it has in the army, for the commands name it. The enemy's are numbered without gaps — first those that stood in the line from the
        // start, then those of the Запас: a missing number does not tell who waits there (22 §4.2 п. 4).
        private static int UnitId(LineBoard b, LineState s, int side, int card) => side == b.Player ? b.OwnId(card) : b.FoeIds + (card < 0 ? card : EnemyPlace(s, side, card));

        private static int EnemyPlace(LineState s, int side, int card)
        {
            int mine = Turn(s, side, card);
            int place = 0;
            for (int i = 0; i < s.Col[side].Length; i++)
            {
                int turn = Turn(s, side, i);
                place += turn < mine || (turn == mine && i < card) ? 1 : 0;
            }

            return place;
        }

        // When the card came to the columns: 0 — it stood there from the start, then by the rounds; last those that still wait.
        private static int Turn(LineState s, int side, int card)
            => s.Col[side][card] == LineState.ReserveCol ? int.MaxValue : s.Entered[side][card] == LineState.NotEntered ? 0 : 1 + s.Entered[side][card];

        private static bool Attacks(LineBoard b) => b.Player == LineState.Attacker;

        private static LineOrder Mine(LineBoard b, in LineOrder order, bool attacker) => attacker == Attacks(b) ? order : LineOrder.None;

        private void WriteTable(JsonOut o, LineTableGame g, string? refusal)
        {
            WriteBoard(o, Board(g.Battle), refusal, g);
        }

        /// <summary>The battle object of 22 §12.1, of the sandbox (<paramref name="g"/>) and of the world alike.</summary>
        private void WriteBoard(JsonOut o, LineBoard b, string? refusal, LineTableGame? g)
        {
            LineRules rules = b.Rules;
            LineState s = b.State;
            LineTale? tale = b.Tale;
            bool done = b.Phase == LineSandboxPhase.Done;
            int round = Math.Min(s.Round, LineRules.RoundCount - 1);
            NumOrNull(o.Obj().Key("id"), b.Id);
            o.Prop("v", 2).Prop("county", b.County).Prop("placeRu", b.PlaceRu).Prop("titleRu", b.TitleRu).Prop("titleShortRu", b.TitleShortRu);
            o.Prop("date", b.Date).Prop("dateRu", b.DateRu).Prop("great", b.Great).Prop("skirmish", s.Columns == 1).Prop("columns", s.Columns);
            o.Prop("me", b.Player).Prop("attacker", LineState.Attacker).Prop("step", b.Step);
            o.Prop("phase", b.Phase == LineSandboxPhase.Deploy ? "deploy" : done ? "done" : "order");
            o.Prop("round", round).Prop("roundNameRu", rules.RoundNamesRu[round]).Prop("roundEnds", b.RoundEnds);
            WriteChance(o, b, s);
            WriteTiles(o.Key("tiles"), b.Rules, s, b);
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
            WriteAdvice(o, b);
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
            WriteTale(o.Key("tale"), b, tale, round);
            WriteHelp(o, b);
            o.Prop("refusalRu", refusal);
            if (g != null)
            {
                WriteState(o, g);
            }
            else
            {
                o.Key("state").Null();
                WriteWorldPart(o, b);
            }

            o.End();
        }

        private static void WriteTale(JsonOut o, LineBoard b, LineTale? tale, int round)
        {
            if (tale == null)
            {
                o.Null();
                return;
            }

            o.Obj().Prop("id", tale.Id).Prop("plate", tale.Plate.Length > 0 ? tale.Plate : null).Prop("textRu", tale.TextRu);
            bool spent = b.State.ReserveCount(b.Player) == 0 && tale.HintsSpentRu[round].Length > 0;
            string hint = b.Phase != LineSandboxPhase.Order ? string.Empty : spent ? tale.HintsSpentRu[round] : tale.HintsRu[round];
            o.Prop("hintRu", hint.Length > 0 ? hint : null).Key("scenes").Arr();
            for (int i = 0; i < tale.Scenes.Count; i++)
            {
                LineTaleScene p = tale.Scenes[i];
                o.Obj().Prop("art", p.Art).Prop("titleRu", p.TitleRu).Prop("textRu", p.TextRu).Prop("sourceRu", p.SourceRu.Length > 0 ? p.SourceRu : null).End();
            }

            o.EndArr();
            bool done = b.Phase == LineSandboxPhase.Done;
            o.Prop("historyRu", done && tale.HistoryRu.Length > 0 ? tale.HistoryRu : null).Prop("review", tale.ReviewState).End();
        }

        // «Как играть»: the lines that the battle step has opened (22 §8.2).
        private static void WriteHelp(JsonOut o, LineBoard b)
        {
            o.Key("help").Arr();
            for (int i = 0; i < b.Rules.Help.Count; i++)
            {
                LineHelpDef h = b.Rules.Help[i];
                if (h.Step <= b.Step)
                {
                    o.Obj().Prop("id", h.Id).Prop("titleRu", h.TitleRu).Prop("textRu", h.TextRu).Prop("art", h.Art).End();
                }
            }

            o.EndArr();
        }

        // The portrait is the id of the person, when the pack has a record of him.
        private string? Portrait(string leader) => _people.Contains(leader) ? leader : null;

        private static void WriteChance(JsonOut o, LineBoard b, LineState s)
        {
            int chance;
            if (s.Decided)
            {
                chance = s.Winner == b.Player ? 100 : 0;
            }
            else
            {
                chance = ChanceOf(b, s);
            }

            o.Prop("chance", chance);
            o.Prop("chanceTextRu", !b.Mine && s.Decided ? (s.Winner == LineState.Attacker ? "Поле за нападавшими" : "Поле за обороной") : ChanceRu(chance, Attacks(b), s.Decided));
        }

        // The chance of the player's side with these lines: the one forecast of the head of the table, of the button of the march and of every строй.
        private static int ChanceOf(LineBoard b, LineState s)
        {
            int attacker = LineOdds.Chance(b.Rules, s).Percent;
            return Attacks(b) ? attacker : 100 - attacker;
        }

        private static string ChanceRu(int chance, bool attacks, bool decided)
        {
            string cases = chance % 10 == 1 && chance % 100 != 11 ? " случае из 100" : " случаях из 100";
            return decided ? (chance > 0 ? "Поле за нами" : "Поле за врагом") : (attacks ? "Возьмём поле в " : "Удержим поле в ") + N(chance) + cases;
        }

        // With a board: what the chance would be without the work of the cell (24 §4.3), while the battle is not decided.
        private static void WriteTiles(JsonOut o, LineRules rules, LineState s, LineBoard? b = null)
        {
            o.Arr();
            for (int c = 0; c < s.Columns; c++)
            {
                o.Obj().Prop("col", c);
                WriteTile(o, rules, s.Tiles[c], s.Works[c]);
                if (b != null)
                {
                    o.Prop("withoutRu", WithoutRu(b, s, c));
                }

                o.End();
            }

            o.EndArr();
        }

        // «Без этой работы: 48 из 100, с ней 54»: the same lines on the same field less one work; null where there is nothing to tell.
        private static string? WithoutRu(LineBoard b, LineState s, int col)
        {
            if (!b.Mine || s.Decided || s.Works[col] == LineField.NoWork)
            {
                return null;
            }

            LineState bare = s.Clone();
            for (int c = 0; c < bare.Columns; c++)
            {
                bare.Works[c] = s.Works[c] == s.Works[col] ? LineField.NoWork : s.Works[c];
            }

            int without = ChanceOf(b, bare);
            int with = ChanceOf(b, s);
            return without == with ? null : "Без этой работы: " + N(without) + " из 100, с ней " + N(with);
        }

        // One cell of a field in words, for the table, the march and the sheet of a county: id, nameRu, art, work, place, notesRu.
        private static void WriteTile(JsonOut o, LineRules rules, byte tileIndex, byte workIndex)
        {
            LineGround ground = rules.Ground;
            LineTileDef tile = ground.Tiles[tileIndex];
            LineWorkDef? work = workIndex == LineField.NoWork ? null : ground.Works[workIndex];
            LineWorkDef? rule = work == null ? null : LineField.Rule(ground, work);
            o.Prop("id", tile.Id).Prop("nameRu", tile.NameRu).Prop("art", tile.Art).Key("work");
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
                o.Str("Если впереди у врага " + SuitsRu(rules, tile.ExtraSuits, " или ") + ", обороне ещё " + Signed(tile.ExtraPlace));
            }

            if (tile.AttackerBadSignRounds != 0)
            {
                o.Str("Врагу труднее: Дурной знак, " + RoundMaskRu(rules, tile.AttackerBadSignRounds));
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

                if (rule.OwnerIgnoresFord)
                {
                    o.Str(work.NameRu + ": хозяину края " + tile.NameRu.ToLowerInvariant() + " не помеха");
                }

                if (rule.DefenderGoodSignRounds != 0)
                {
                    o.Str("Обороне легче отбиться: Благой знак, " + RoundMaskRu(rules, rule.DefenderGoodSignRounds));
                }

                if (rule.NoArrowSuits != 0 && rule.NoArrowSuits != tile.NoArrowSuits)
                {
                    o.Str(NoArrowRu(rules, rule.NoArrowSuits, rule.NoArrowBoth));
                }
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

        private void WriteSide(JsonOut o, LineBoard b, LineState s, int side)
        {
            LineBoardSide t = b.Sides[side];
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

            o.Obj().Prop("side", side).Prop("rel", ours ? "me" : "enemy").Prop("nameRu", t.NameRu).Prop("shortRu", t.ShortRu).Prop("men", men).Key("lead");
            if (t.LeadCard < 0)
            {
                o.Null();
            }
            else
            {
                // Where the enemy commander stands is not said while his Запас is closed: col is absent then, in a column or not.
                // It is no secret from a careful player — the cards of the columns name their leaders, and lead names him.
                int col = s.Col[side][t.LeadCard];
                string id = t.LeaderIds[t.LeadCard] ?? string.Empty;
                o.Obj().Prop("id", id.Length > 0 ? id : null).Prop("nameRu", t.LeaderNamesRu[t.LeadCard]).Prop("portrait", Portrait(id)).Prop("martial", me.Martial);
                if (open)
                {
                    NumOrNull(o.Key("col"), col < s.Columns ? col : -1);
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

            o.Prop("handCount", hand).Key("order");
            if (ours && b.Given != null)
            {
                WriteOrder(o, b, s, side, b.Given.Value);
            }
            else
            {
                o.Null();
            }

            o.End();
        }

        private void WriteColumn(JsonOut o, LineBoard b, LineState s, int c)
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
        private static void WriteNeed(JsonOut o, LineBoard b, LineState s, LineNeedView v)
        {
            LineRules rules = b.Rules;
            int sign = Attacks(b) ? v.Sign : -v.Sign;
            o.Prop("need", Attacks(b) ? v.NeedAttacker : v.NeedDefender).Prop("needFor", "me").Prop("sign", sign);
            WriteSign(o, b, s, sign, v.Col, s.Round, LineOrder.None, LineOrder.None);
            WriteParts(o, b, v.Parts, Attacks(b) ? v.NeedAttacker : v.NeedDefender, v.PowerAttacker, v.PowerDefender, LineBuild.PowerToFirstRung(rules, s, b.Player, v.Col));
            o.Key("arrows").Arr();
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

        // signRu — the name of the sign of the player's die or null; signWhyRu — the tile, the work or the Приём that gave it.
        private static void WriteSign(JsonOut o, LineBoard b, LineState s, int sign, int col, int round, in LineOrder attacker, in LineOrder defender)
        {
            var names = new List<string>();
            if (sign != 0)
            {
                var why = new List<KeyValuePair<int, string>>();
                LineBuild.SignAt(b.Rules, s, col, round, attacker, defender, why);
                for (int i = 0; i < why.Count; i++)
                {
                    if ((Attacks(b) ? why[i].Key : -why[i].Key) == sign)
                    {
                        names.Add(why[i].Value);
                    }
                }
            }

            o.Prop("signRu", sign == 0 ? null : b.Rules.Status(sign > 0 ? "good_sign" : "bad_sign")?.NameRu);
            o.Prop("signWhyRu", names.Count == 0 ? null : string.Join(", ", names));
        }

        // parts[] — what «Надо» of the player is made of: the base, the lines of both sides, the bound if «Надо» has met it. Their
        // dNeed add up to need. toFirst — the Мощь the player lacks for his first «Числом» (22 §2.4); −1 — the roll is made and
        // there is nothing to advise.
        private static void WriteParts(JsonOut o, LineBoard b, List<LinePart> parts, int need, int powerAttacker, int powerDefender, int toFirst)
        {
            LineRules rules = b.Rules;
            int left = Attacks(b) ? rules.NeedBase : LineBuild.NeedOfDefender(rules.NeedBase);
            o.Key("parts").Arr().Obj().Prop("id", "base").Prop("ru", "Основа").Key("side").Null().Prop("v", left).Prop("dNeed", left);
            o.Prop("hintRu", "Столько надо, когда Надбавки сторон равны").Prop("art", (string?)null).End();
            left = need - left;
            for (int i = 0; i < parts.Count; i++)
            {
                LinePart p = parts[i];
                int shift = p.Side == b.Player ? -p.Value : p.Value;
                left -= shift;
                o.Obj().Prop("id", p.Id).Prop("ru", p.NameRu).Prop("side", p.Side).Prop("v", p.Value).Prop("dNeed", shift);
                o.Prop("hintRu", HintRu(b, p, toFirst >= 0)).Prop("art", p.Art).End();
            }

            // «Числом» of 0: nobody is stronger by a rung, but the player sees both Мощи and what he lacks.
            if (!parts.Exists(p => p.Kind == LinePartKind.Numbers) && toFirst != 0)
            {
                LineTextDef t = rules.Parts[(int)LinePartKind.Numbers];
                string text = N(Attacks(b) ? powerAttacker : powerDefender) + " против " + N(Attacks(b) ? powerDefender : powerAttacker);
                o.Obj().Prop("id", t.Id).Prop("ru", t.NameRu).Prop("side", b.Player).Prop("v", 0).Prop("dNeed", 0);
                o.Prop("hintRu", toFirst > 0 ? text + ". Ещё " + N(toFirst) + " Мощи нам — и станет " + Signed(1) : text).Prop("art", t.Art).End();
            }

            if (left != 0)
            {
                o.Obj().Prop("id", "clamp").Prop("ru", "Предел").Key("side").Null().Prop("v", left).Prop("dNeed", left);
                o.Prop("hintRu", "«Надо» не бывает меньше " + N(rules.NeedMin) + " и больше " + N(rules.NeedMax)).Prop("art", (string?)null).End();
            }

            o.EndArr();
        }

        private static string? HintRu(LineBoard b, in LinePart p, bool advise)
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

            if (!advise)
            {
                return text;
            }

            if (p.Side != b.Player)
            {
                return p.ToDrop > 0 ? text + ". Ещё " + N(p.ToDrop) + " Мощи нам — и станет " + (p.Value > 1 ? Signed(p.Value - 1) : "поровну") : text;
            }

            return p.ToRaise > 0 ? text + ". Ещё " + N(p.ToRaise) + " Мощи нам — и станет " + Signed(p.Value + 1) : text;
        }

        private void WriteUnit(JsonOut o, LineBoard b, LineState s, int side, int index, bool enter, bool open)
        {
            LineRules rules = b.Rules;
            LineCard card = s.Sides[side].Cards[index];
            int col = s.Col[side][index];
            o.Obj().Prop("id", UnitId(b, s, side, index)).Prop("side", side).Prop("kind", card.KindId).Prop("nameRu", b.Sides[side].NamesRu[index]);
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
            string leader = b.Sides[side].LeaderNamesRu[index];
            if (leader.Length == 0)
            {
                o.Null();
            }
            else
            {
                string id = b.Sides[side].LeaderIds[index];
                o.Obj().Prop("id", id.Length > 0 ? id : null).Prop("nameRu", leader).Prop("portrait", Portrait(id)).Key("prowess");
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

            o.Prop("art", card.Art.Length > 0 ? card.Art : null).Prop("main", col < s.Columns && LineBuild.MainCard(s, side, col) == index);
            o.Prop("ally", b.Sides[side].Ally[index]).Prop("canRemember", b.Phase == LineSandboxPhase.Deploy && s.Columns > 1 && b.Sides[side].Own[index]);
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

        private static void WriteOrders(JsonOut o, LineBoard b, LineState s)
        {
            LineRules rules = b.Rules;
            o.Key("orders").Arr();
            if (b.Phase == LineSandboxPhase.Order)
            {
                if (s.Columns > 1 && rules.Opens(b.Step, LineOrderKind.Press))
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

                if (rules.Opens(b.Step, LineOrderKind.Brace))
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
        private static void WriteNeeds(JsonOut o, LineBoard b, LineState s, in LineOrder order)
        {
            o.Key("needs").Arr();
            foreach (int need in NeedsOf(b, s, order))
            {
                o.Num(need);
            }

            o.EndArr();
        }

        private static void WriteHand(JsonOut o, LineBoard b, LineState s)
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

        private static string? CardNoteRu(LineBoard b, LineState s, LineCardDef card, in LineOrder order)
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

        private void WriteDeploy(JsonOut o, LineBoard b)
        {
            o.Key("deploy").Obj().Prop("canEdit", b.Phase == LineSandboxPhase.Deploy).Key("auto");
            if (b.CommanderLine == null)
            {
                o.Null();
            }
            else
            {
                o.Obj();
                WriteLayout(o, b, b.CommanderLine);
                o.End();
            }

            o.Key("limitsRu").Arr().Str("В каждой Колонне хотя бы одна карта").Str(ReserveCardsRu(b.Rules)).Str(ReservePowerRu(b.Rules)).EndArr();
            WriteDeployChoice(o, b);
            o.End();
        }

        // ------------------------------------------------------------------ the rounds played and the report

        private static void WriteRounds(JsonOut o, LineBoard b, LineState s)
        {
            LineRules rules = b.Rules;
            o.Key("rounds").Arr();
            for (int i = 0; i < b.Records.Count; i++)
            {
                LineRoundRecord r = b.Records[i];
                o.Obj().Prop("n", r.Round).Prop("nameRu", rules.RoundNamesRu[r.Round]).Key("orders").Arr();
                for (int side = 0; side < 2; side++)
                {
                    WriteOrder(o, b, s, side, r.Orders[side]);
                }

                o.EndArr().Key("rolls").Arr();
                for (int k = 0; k < r.Rolls.Count; k++)
                {
                    WriteRoll(o, b, s, r, r.Rolls[k]);
                }

                o.EndArr().Key("moraleBefore").Arr().Num(r.MoraleBefore[0]).Num(r.MoraleBefore[1]).EndArr();
                o.Key("moraleAfter").Arr().Num(r.MoraleAfter[0]).Num(r.MoraleAfter[1]).EndArr().End();
            }

            o.EndArr();
        }

        private static void WriteOrder(JsonOut o, LineBoard b, LineState s, int side, in LineOrder order)
        {
            o.Obj().Prop("side", side).Prop("kind", OrderIds[(int)order.Kind]).Prop("card", order.Kind == LineOrderKind.Card ? b.Rules.Cards[order.Card].Id : null).Key("unit");
            NumOrNull(o, order.Kind == LineOrderKind.Unit ? UnitId(b, s, side, order.Unit) : -1);
            NumOrNull(o.Key("col"), order.Col);
            o.Prop("textRu", b.Sides[side].ShortRu + ": " + OrderRu(b, s, side, order)).End();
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

        private static string OrderRu(LineBoard b, LineState s, int side, in LineOrder order)
        {
            LineRules rules = b.Rules;
            string name = rules.OrderText(OrderIds[(int)order.Kind])?.NameRu ?? string.Empty;
            string where = order.Col < 0 || s.Columns == 1 ? string.Empty : " " + WhereRu[order.Col];
            switch (order.Kind)
            {
                case LineOrderKind.Unit:
                    return b.Sides[side].NamesRu[order.Unit] + " " + (s.Columns == 1 ? "в бой" : IntoRu[order.Col]);
                case LineOrderKind.Card:
                    return rules.Cards[order.Card].NameRu + where;
                default:
                    return name + where;
            }
        }

        private static void WriteRoll(JsonOut o, LineBoard b, LineState s, LineRoundRecord round, LineRoll r)
        {
            LineRules rules = b.Rules;
            bool att = Attacks(b);
            int loser = 1 - r.Winner;
            o.Obj().Prop("col", r.Col).Prop("need", att ? r.Need : LineBuild.NeedOfDefender(r.Need)).Prop("sign", att ? r.Sign : -r.Sign);
            WriteSign(o, b, s, att ? r.Sign : -r.Sign, r.Col, round.Round, round.Orders[LineState.Attacker], round.Orders[LineState.Defender]);
            WriteParts(o, b, r.Parts, att ? r.Need : LineBuild.NeedOfDefender(r.Need), r.Power[LineState.Attacker], r.Power[LineState.Defender], -1);
            o.Key("dice").Arr().Num(Die(att, r.First));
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

            string text = (s.Columns == 1 ? string.Empty : rules.ColumnNamesRu[r.Col] + ": ") + rules.Rungs[r.Rung].NameRu.ToLowerInvariant() + " " + b.Sides[loser].WhomRu;
            text += nat == 0 ? string.Empty : nat == 1 ? "; Смятение" : "; Слава";
            text += r.ShakenSet ? "; Колонна дрогнула" : r.SteadySpent ? "; Стойкие не дрогнули" : string.Empty;
            text += r.Gain > 0 ? "; Дух победителя " + Signed(r.Gain) : string.Empty;
            o.Prop("textRu", char.ToUpperInvariant(text[0]) + text.Substring(1)).End();
        }

        private static int Die(bool attacker, int die) => attacker ? die : LineBuild.DieOfDefender(die);

        // 22 §12.2: what decided the battle and what it cost. The Погоня and the fates come with the battles of the world.
        private void WriteReport(JsonOut o, LineBoard b, LineState s)
        {
            o.Key("report");
            if (b.Phase != LineSandboxPhase.Done)
            {
                o.Null();
                return;
            }

            WriteReportBody(o.Obj(), b, s);
            o.End();
        }

        // The lines of the report, into an open object: of the battle object and of the event battle_report.
        private void WriteReportBody(JsonOut o, LineBoard b, LineState s)
        {
            bool won = s.Winner == b.Player;
            o.Prop("won", won).Prop("art", won ? "res-field-held" : "res-field-lost").Prop("textRu", b.ResultRu);
            WriteEnd(o, b, s);
            WriteLosses(o, b, s);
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

            o.EndArr().Prop("tipRu", (string?)null);
            WriteWorksDid(o, b, s);
            o.Key("pursuit");
            if (b.Past == null)
            {
                o.Null().Key("fates").Null();
            }
            else
            {
                WritePast(o, b, b.Past);
            }
        }

        // worksRu[]: what each work of the field did in this battle, by the same dice — «Ров через дорогу в Середине: решено Бросков — 2».
        private static void WriteWorksDid(JsonOut o, LineBoard b, LineState s)
        {
            LineRules rules = b.Rules;
            o.Key("worksRu").Arr();
            for (int c = 0; b.Mine && c < s.Columns; c++)
            {
                LineWorkDef? work = s.Works[c] == LineField.NoWork ? null : rules.Ground.Works[s.Works[c]];
                if (work == null)
                {
                    continue;
                }

                int sign = LineField.Rule(rules.Ground, work).DefenderGoodSignRounds;

                int turned = 0;
                int softened = 0;
                foreach (LineRoundRecord rec in b.Records)
                {
                    foreach (LineRoll r in rec.Rolls)
                    {
                        // Вешки: with one die instead of two the first would have stood.
                        if (r.Col == c && r.Sign != 0 && (sign & (1 << rec.Round)) != 0 && r.Winner == LineState.Defender && LineRound.Wins(r.Need, r.First, out _))
                        {
                            turned++;
                            continue;
                        }

                        int part = r.Col == c ? r.Parts.FindIndex(p => p.Kind == LinePartKind.Place && p.Note == work.NameRu) : -1;
                        if (part < 0)
                        {
                            continue;
                        }

                        bool took = LineRound.Wins(LineBuild.Need(rules, r.Margin + Math.Abs(r.Parts[part].Value)), r.Kept, out int over);
                        turned += took && r.Winner == LineState.Defender ? 1 : 0;
                        softened += took && r.Winner == LineState.Attacker && rules.RungOf(over) > r.RungRolled ? 1 : 0;
                    }
                }

                string where = s.Columns == 1 ? string.Empty : " " + WhereRu[c];
                o.Str(work.NameRu + where + ": " + (turned > 0 ? "решено Бросков — " + N(turned) : softened > 0 ? "смягчено ударов — " + N(softened) : "Бросков не решено"));
            }

            o.EndArr();
        }

        // Why the battle ended so: a broken line, the Дух after the last round, an equal Дух, a retreat (22 §4.9–4.10).
        private static void WriteEnd(JsonOut o, LineBoard b, LineState s)
        {
            bool won = s.Winner == b.Player;
            int ours = s.Morale[b.Player];
            int theirs = s.Morale[1 - b.Player];
            bool even = ours == theirs;
            string id;
            string text;
            if (!b.Mine)
            {
                bool left = (s.Flags & LineFlags.Retreated) != 0;
                bool broken = (s.Flags & LineFlags.Broken) != 0;
                string loser = s.Winner == LineState.Attacker ? "обороны" : "нападавших";
                id = left ? "retreat" : broken ? "broken" : even ? "tie" : "morale";
                text = left ? "Войско " + loser + " отступило." : broken ? "Строй " + loser + " сломлен." : even ? "Круги кончились, Духа поровну." : "Круги кончились: у победителя Духа больше.";
                o.Prop("end", id).Prop("endRu", text).Prop("lossRu", (string?)null);
                return;
            }

            if ((s.Flags & LineFlags.Retreated) != 0)
            {
                id = "retreat";
                text = won ? "Враг отступил, и поле за нами." : "Вы отступили, и поле за врагом.";
            }
            else if ((s.Flags & LineFlags.Broken) != 0)
            {
                id = "broken";
                text = ours > 0 ? "Строй врага сломлен: его Дух кончился." : theirs > 0 ? "Наш строй сломлен: наш Дух кончился."
                    : "Дух кончился у обеих сторон" + (even ? " поровну: поле за обороной." : won ? ", но враг потерял больше нашего." : ", но мы потеряли больше врага.");
            }
            else
            {
                id = even ? "tie" : "morale";
                text = "Круги кончились. " + (!even ? (won ? "Духа больше у нас: " + N(ours) + " против " + N(theirs) : "Духа больше у врага: " + N(theirs) + " против " + N(ours)) + "."
                    : "Духа поровну, " + N(ours) + " и " + N(theirs) + ": поле " + (s.Winner == LineState.Defender ? "за обороной." : "за нападающим."));
            }

            o.Prop("end", id).Prop("endRu", text);
            o.Prop("lossRu", won ? null : "Потери проигравшего тем тяжелее, чем больше Духа осталось у победителя" + (id == "retreat" ? "; отступление прибавляет к ним ещё." : "."));
        }

        // sides[] of the report: the share and the men lost by both sides and by every card.
        private void WriteLosses(JsonOut o, LineBoard b, LineState s)
        {
            LineLosses? losses = b.Past == null ? LineLosses.Count(b.Rules, Rules!.Attacks, s) : null;
            o.Key("sides").Arr();
            for (int side = 0; side < 2; side++)
            {
                LineCard[] cards = s.Sides[side].Cards;
                int[] gone = losses != null ? losses.Men[side] : b.Past!.Lost[side];
                int[]? stood = b.Past?.Men[side];
                int before = 0;
                int lost = 0;
                for (int i = 0; i < cards.Length; i++)
                {
                    before += stood?[i] ?? cards[i].Men;
                    lost += gone[i];
                }

                o.Obj().Prop("side", side).Prop("nameRu", b.Sides[side].NameRu);
                o.Prop("lossPct", losses != null ? (losses.Share[side] * 100).RoundToInt() : before <= 0 ? 0 : ((200 * lost) + before) / (2 * before));
                o.Prop("before", before).Prop("after", before - lost).Prop("lost", lost).Key("units").Arr();
                for (int i = 0; i < cards.Length; i++)
                {
                    int men = gone[i];
                    int had = stood?[i] ?? cards[i].Men;
                    o.Obj().Prop("id", UnitId(b, s, side, i)).Prop("nameRu", b.Sides[side].NamesRu[i]).Prop("before", had).Prop("after", had - men).Prop("lost", men).End();
                }

                o.EndArr().End();
            }

            o.EndArr();
        }

        // Up to three lines of a side without which a roll it won would have gone to the other side or been a lower rung.
        private static void WriteDeciders(JsonOut o, LineBoard b, LineState s, int side)
        {
            const int Most = 3;
            LineRules rules = b.Rules;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            o.Arr();
            bool IsWork(LinePart part, LineRoll r)
                => part.Kind == LinePartKind.Place && s.Works[r.Col] != LineField.NoWork && part.Note == rules.Ground.Works[s.Works[r.Col]].NameRu;

            // First a work of the field that turned a roll — the player paid for it (24 §4.3); then the other turned rolls; then the softened.
            for (int pass = 0; b.Mine && pass < 3; pass++)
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
                            if (!helps || (pass == 0 && !IsWork(part, r)))
                            {
                                continue;
                            }

                            int margin = r.Margin - (part.Side == LineState.Attacker ? part.Value : -part.Value);
                            bool attackerWins = LineRound.Wins(LineBuild.Need(rules, margin), r.Kept, out int over);
                            bool turned = attackerWins != (side == LineState.Attacker);
                            if (pass < 2 ? !turned : turned || rules.RungOf(over) - (r.RungRolled - r.Rung) >= r.Rung || r.Rung == 0)
                            {
                                continue;
                            }

                            string name = part.Kind == LinePartKind.Place || part.Kind == LinePartKind.Card ? part.Note
                                : part.Kind == LinePartKind.Shaken ? part.NameRu + " (" + b.Sides[part.Side].ShortRu + ")" : part.NameRu;
                            string where = s.Columns == 1 ? string.Empty : " " + WhereRu[r.Col];
                            string text = name + " — " + rules.RoundNamesRu[rec.Round] + where + ": без этого "
                                + (turned ? "бросок остался бы за " + (side == b.Player ? "врагом" : "нами") : (side == b.Player ? "враг потерял" : "мы потеряли") + " бы меньше Духа");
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
