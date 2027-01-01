using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>
    /// One line of the Надбавка of a column (22 §4.5): a name, the side it belongs to and a number. The lines of a column
    /// add up to its «Надо»: <c>Надо = clamp(base − (Σ side 0 − Σ side 1), min, max)</c>, so the host gives the breakdown
    /// of «Надо N+» without any arithmetic on the page.
    /// </summary>
    public struct LinePart
    {
        /// <summary>Kind.</summary>
        public LinePartKind Kind;

        /// <summary>Id of the kind (<c>numbers</c>).</summary>
        public string Id;

        /// <summary>Name of the line («Числом»).</summary>
        public string NameRu;

        /// <summary>Key of the drawing.</summary>
        public string Art;

        /// <summary>The side the line belongs to: 0 the attacker, 1 the defender.</summary>
        public int Side;

        /// <summary>The number: positive helps <see cref="Side"/>, negative hinders it («Дрогнула» −2).</summary>
        public int Value;

        /// <summary>What exactly: the words of the arrow, the name of the tile, the work, the leader or the Приём (may be empty).</summary>
        public string Note;

        /// <summary>«Числом» only: the Мощь of the column of <see cref="Side"/>, as shown.</summary>
        public int PowerOurs;

        /// <summary>«Числом» only: the Мощь of the other column, as shown.</summary>
        public int PowerTheirs;

        /// <summary>«Числом» only: how much Мощь (as shown, rounded up) the other side must add for the number to drop by one; 0 — nothing to drop.</summary>
        public int ToDrop;

        /// <summary>«Числом» only: how much Мощь <see cref="Side"/> must add for the number to grow by one; 0 — at the cap.</summary>
        public int ToRaise;
    }

    /// <summary>
    /// «Надо N+» of a column with everything the page shows under it (22 §4.4–4.5, §13.2): ready numbers, no arithmetic
    /// is left to the page. Built by <see cref="LineBuild.Explain"/>.
    /// </summary>
    public sealed class LineNeedView
    {
        /// <summary>Column.</summary>
        public int Col { get; set; }

        /// <summary>Name of the column («Середина»; a Стычка stands in the centre).</summary>
        public string ColumnNameRu { get; set; } = string.Empty;

        /// <summary>Difference of the Надбавки, the attacker's minus the defender's.</summary>
        public int Margin { get; set; }

        /// <summary>«Надо» of the attacker on the shared die.</summary>
        public int NeedAttacker { get; set; }

        /// <summary>«Надо» of the defender on his side of the same die.</summary>
        public int NeedDefender { get; set; }

        /// <summary>Sign for the attacker: −1 the worse of two dice, 0 one die, +1 the better of two.</summary>
        public int Sign { get; set; }

        /// <summary>Мощь of the attacker's column, as shown.</summary>
        public int PowerAttacker { get; set; }

        /// <summary>Мощь of the defender's column, as shown.</summary>
        public int PowerDefender { get; set; }

        /// <summary>The attacker's main card: index in his cards, −1 for an empty column.</summary>
        public int MainAttacker { get; set; }

        /// <summary>The defender's main card.</summary>
        public int MainDefender { get; set; }

        /// <summary>The lines of the Надбавки of both sides.</summary>
        public List<LinePart> Parts { get; } = new List<LinePart>();
    }

    /// <summary>
    /// Pure arithmetic of the line (22 §2.3–2.4, §4.4–4.5): the Мощь of a card, the main card and the suit of a column, the
    /// arrows of the suits, the lines of the Надбавка, «Надо N+» and the sign. Reads <see cref="LineState"/> and never
    /// changes it. Every number comes from <see cref="LineRules"/>.
    /// </summary>
    public static class LineBuild
    {
        /// <summary>
        /// Units of <see cref="LineCard.Power"/> in one point of Мощь: per 100 men (100) × the mean of attack and defence (2) ×
        /// percent of Выучка and Снаряжение (100). With it the formula of 22 §2.4 is exact in integers.
        /// </summary>
        public const int PowerUnit = 20000;

        private const int WorthScale = 1000;

        /// <summary>
        /// Мощь of a card (22 §2.4): <c>люди / 100 × (атака + защита) / 2 × (1 + шаг × Выучка + шаг × Снаряжение)</c>, in units
        /// of 1/<see cref="PowerUnit"/>.
        /// </summary>
        public static long CardPower(LineRules rules, int men, int attack, int defense, int drill, int gear)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            int d = Math.Max(0, Math.Min(rules.DrillMax, drill));
            int g = Math.Max(0, Math.Min(rules.GearMax, gear));
            return (long)Math.Max(0, men) * (attack + defense) * (100 + (rules.DrillStepPct * d) + (rules.GearStepPct * g));
        }

        /// <summary>The whole number on a card or a column: «Мощь 91» (half up).</summary>
        public static int Shown(long power) => (int)((power + (PowerUnit / 2)) / PowerUnit);

        /// <summary>A card of the table from a kind of <c>units.yaml</c> (bound by <see cref="LineRules.Bind"/>).</summary>
        public static LineCard Card(LineRules rules, UnitKindDef kind, int id, int men, int drill = 0, int gear = 0, string? nameRu = null)
        {
            if (kind is null)
            {
                throw new ArgumentNullException(nameof(kind));
            }

            if (kind.LineSuit < 0)
            {
                throw new InvalidOperationException("kind '" + kind.Id + "' has no suit: units.yaml was loaded without battle.yaml");
            }

            return new LineCard
            {
                Id = id,
                KindId = kind.Id,
                NameRu = nameRu ?? kind.NameRu,
                Art = kind.Art,
                Suit = kind.LineSuit,
                Traits = kind.LineTraits,
                Men = men,
                Drill = drill,
                Gear = gear,
                Power = CardPower(rules, men, kind.Attack, kind.Defense, drill, gear),
                LossMult = kind.LossMult,
                Grants = kind.Grants.ToArray(),
            };
        }

        /// <summary>Мощь of a column: the sum of its cards, not rounded (22 §2.4).</summary>
        public static long ColumnPower(LineState state, int side, int col)
        {
            Facts(null, state, side, col, out SideFacts f);
            return f.Power;
        }

        /// <summary>Мощь of all cards of a side, the Запас included.</summary>
        public static long ArmyPower(LineSide side)
        {
            if (side is null)
            {
                throw new ArgumentNullException(nameof(side));
            }

            long p = 0;
            for (int i = 0; i < side.Cards.Length; i++)
            {
                p += side.Cards[i].Power;
            }

            return p;
        }

        /// <summary>
        /// The main card of a column (22 §2.4): the strongest by Мощь; of equal cards the earlier in the side's list. Returns
        /// its index in <see cref="LineSide.Cards"/>, −1 for an empty column.
        /// </summary>
        public static int MainCard(LineState state, int side, int col)
        {
            Facts(null, state, side, col, out SideFacts f);
            return f.Main;
        }

        /// <summary>The suit of a column: the suit of its main card (−1 for an empty column).</summary>
        public static int ColumnSuit(LineState state, int side, int col)
        {
            int main = MainCard(state, side, col);
            return main < 0 ? -1 : state.Sides[side].Cards[main].Suit;
        }

        /// <summary>
        /// «Числом» (22 §4.5): the rung of the ratio of Мощь of the stronger column to the weaker, by the table of thresholds
        /// in whole numbers (Мощь × 1000 against Мощь × threshold), without a logarithm. 0…cap.
        /// </summary>
        public static int Numbers(LineRules rules, long strong, long weak)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (strong <= 0)
            {
                return 0;
            }

            if (weak <= 0)
            {
                return rules.NumbersCap;
            }

            int n = 0;
            int[] t = rules.NumbersThresholds;
            while (n < t.Length && strong * 1000 >= weak * t[n])
            {
                n++;
            }

            return Math.Min(n, rules.NumbersCap);
        }

        /// <summary>
        /// The arrow of the suits (22 §2.3) of main card <paramref name="ours"/> against main card <paramref name="theirs"/>:
        /// the value of the table row, the lower one for «Верхом»; 0 without a row or when our card is weaker than the fair
        /// share of theirs. The tiles that deny the arrow are applied by <see cref="Margin"/>.
        /// </summary>
        public static int Arrow(LineRules rules, LineCard ours, LineCard theirs, out string textRu)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            textRu = string.Empty;
            if (ours is null || theirs is null || ours.Power * 100 < theirs.Power * rules.ArrowFairSharePct)
            {
                return 0;
            }

            for (int i = 0; i < rules.Arrows.Count; i++)
            {
                LineArrowDef a = rules.Arrows[i];
                if (a.Ours == ours.Suit && a.Theirs == theirs.Suit)
                {
                    textRu = a.TextRu;
                    return ours.Has(LineTrait.MountedScouts) ? a.ScoutsValue : a.Value;
                }
            }

            return 0;
        }

        /// <summary>«Надо» of the attacker for a difference of Надбавки <paramref name="margin"/> (22 §4.4): <c>clamp(base − m, min, max)</c>.</summary>
        public static int Need(LineRules rules, int margin)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return Math.Max(rules.NeedMin, Math.Min(rules.NeedMax, rules.NeedBase - margin));
        }

        /// <summary>What the defender must roll on his side of the same die (22 §4.4): <c>22 − Надо</c> for a к20 and base 11.</summary>
        public static int NeedOfDefender(int needOfAttacker) => DieFaces + 2 - needOfAttacker;

        /// <summary>The die as the defender sees it: <c>21 − d</c>.</summary>
        public static int DieOfDefender(int die) => DieFaces + 1 - die;

        /// <summary>Faces of the die of a column.</summary>
        public const int DieFaces = 20;

        /// <summary>
        /// The difference of the Надбавки of column <paramref name="col"/>, the attacker's minus the defender's (22 §4.4–4.5),
        /// with the Наказы of this round. Cards that enter from the Запас must already stand in their columns
        /// (<see cref="LineRound.Play"/> puts them first). When <paramref name="parts"/> is given, every line is added to it.
        /// </summary>
        public static int Margin(LineRules rules, LineState state, int col, in LineOrder attacker, in LineOrder defender, List<LinePart>? parts = null)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            Facts(rules, state, LineState.Attacker, col, out SideFacts fa);
            Facts(rules, state, LineState.Defender, col, out SideFacts fd);
            LineCard? mainA = fa.Main < 0 ? null : state.Sides[0].Cards[fa.Main];
            LineCard? mainD = fd.Main < 0 ? null : state.Sides[1].Cards[fd.Main];
            LineGround ground = rules.Ground;
            LineTileDef tile = ground.Tiles[state.Tiles[col]];
            bool help = (state.Field & LineFieldFlags.WorksHelp) != 0;
            LineWorkDef? work = state.Works[col] == LineField.NoWork ? null : ground.Works[state.Works[col]];
            LineWorkDef? rule = work == null ? null : LineField.Rule(ground, work);
            int m = 0;

            // «Числом»: to the stronger column; «Тесно» caps the attacker's.
            if (fa.Power != fd.Power)
            {
                bool att = fa.Power > fd.Power;
                long strong = att ? fa.Power : fd.Power;
                long weak = att ? fd.Power : fa.Power;
                int n = Numbers(rules, strong, weak);
                int tight = att ? TightCap(state, work, rule, help) : 0;
                bool capped = tight > 0 && n > tight;
                if (capped)
                {
                    n = tight;
                }

                if (n > 0)
                {
                    m += att ? n : -n;
                    if (parts != null)
                    {
                        LinePart p = Part(rules, LinePartKind.Numbers, att ? 0 : 1, n, capped ? rules.Status("tight")?.NameRu ?? string.Empty : string.Empty);
                        p.PowerOurs = Shown(strong);
                        p.PowerTheirs = Shown(weak);
                        NumbersHint(rules, strong, weak, n, capped, out p.ToDrop, out p.ToRaise);
                        parts.Add(p);
                    }
                }
            }

            // Arrows of the suits: main card against main card.
            if (mainA != null && mainD != null)
            {
                int a = ArrowAllowed(tile, rule, help, mainA.Suit, true) ? Arrow(rules, mainA, mainD, out string ta) : Zero(out ta);
                if (a != 0)
                {
                    m += a;
                    parts?.Add(Part(rules, LinePartKind.Arrow, 0, a, ta));
                }

                int d = ArrowAllowed(tile, rule, help, mainD.Suit, false) ? Arrow(rules, mainD, mainA, out string td) : Zero(out td);
                if (d != 0)
                {
                    m -= d;
                    parts?.Add(Part(rules, LinePartKind.Arrow, 1, d, td));
                }
            }

            // «Обстрел».
            int va = Volley(rules, fa, fd, mainD, tile, VolleyBonus(rules, attacker, col));
            if (va != 0)
            {
                m += va;
                parts?.Add(Part(rules, LinePartKind.Volley, 0, va, rules.VolleyTextRu));
            }

            int vd = Volley(rules, fd, fa, mainA, tile, VolleyBonus(rules, defender, col));
            if (vd != 0)
            {
                m -= vd;
                parts?.Add(Part(rules, LinePartKind.Volley, 1, vd, rules.VolleyTextRu));
            }

            // «Место»: the tile and its work, to the defence, capped together; a Приём may cancel it.
            if (!Cancels(rules, attacker, col))
            {
                int tilePlace = tile.Place + (mainA != null && (tile.ExtraSuits & (1u << mainA.Suit)) != 0 ? tile.ExtraPlace : 0)
                    + ((state.Field & LineFieldFlags.RiverHeld) != 0 ? tile.HeldPlace : 0);
                int workPlace = help && rule != null ? rule.Place : 0;
                int total = Math.Min(tilePlace + workPlace, ground.PlaceCap);
                tilePlace = Math.Min(tilePlace, total);
                workPlace = total - tilePlace;
                m -= total;
                if (parts != null && tilePlace > 0)
                {
                    parts.Add(Part(rules, LinePartKind.Place, 1, tilePlace, tile.NameRu));
                }

                if (parts != null && workPlace > 0)
                {
                    parts.Add(Part(rules, LinePartKind.Place, 1, workPlace, work!.NameRu));
                }
            }

            // «На стенах».
            if (help && work != null && work.Wall && mainD != null && mainD.Has(LineTrait.OnWalls) && rules.OnWallsValue != 0)
            {
                m -= rules.OnWallsValue;
                parts?.Add(Part(rules, LinePartKind.OnWalls, 1, rules.OnWallsValue, work.NameRu));
            }

            // «Вожак».
            int la = LeaderValue(rules, fa.LeaderSkill);
            if (la != 0)
            {
                m += la;
                parts?.Add(Part(rules, LinePartKind.Leader, 0, la, state.Sides[0].Cards[fa.LeaderCard].LeaderNameRu));
            }

            int ld = LeaderValue(rules, fd.LeaderSkill);
            if (ld != 0)
            {
                m -= ld;
                parts?.Add(Part(rules, LinePartKind.Leader, 1, ld, state.Sides[1].Cards[fd.LeaderCard].LeaderNameRu));
            }

            // «Дрогнула».
            if (state.IsShaken(0, col) && rules.Shaken != 0)
            {
                m += rules.Shaken;
                parts?.Add(Part(rules, LinePartKind.Shaken, 0, rules.Shaken, string.Empty));
            }

            if (state.IsShaken(1, col) && rules.Shaken != 0)
            {
                m -= rules.Shaken;
                parts?.Add(Part(rules, LinePartKind.Shaken, 1, rules.Shaken, string.Empty));
            }

            // The quarter of «Свежие силы» is measured against the enemy column as it stood before this round's entries: the
            // same for both sides, and what the player saw when he chose (22 §4.5).
            m += OrderParts(rules, state, col, 0, attacker, fd.Power - EnteredPower(state, col, 1, defender), parts);
            m -= OrderParts(rules, state, col, 1, defender, fa.Power - EnteredPower(state, col, 0, attacker), parts);
            return m;
        }

        /// <summary>
        /// «Надо N+» of column <paramref name="col"/> for the given Наказы with its whole breakdown (cards that enter from
        /// the Запас must already stand in their columns).
        /// </summary>
        public static LineNeedView Explain(LineRules rules, LineState state, int col, in LineOrder attacker, in LineOrder defender)
        {
            var view = new LineNeedView { Col = col };
            view.Margin = Margin(rules, state, col, attacker, defender, view.Parts);
            view.ColumnNameRu = rules.ColumnNamesRu[LineRound.SlotColumn(state, col)];
            view.NeedAttacker = Need(rules, view.Margin);
            view.NeedDefender = NeedOfDefender(view.NeedAttacker);
            view.Sign = Sign(rules, state, col, attacker, defender);
            view.PowerAttacker = Shown(ColumnPower(state, LineState.Attacker, col));
            view.PowerDefender = Shown(ColumnPower(state, LineState.Defender, col));
            view.MainAttacker = MainCard(state, LineState.Attacker, col);
            view.MainDefender = MainCard(state, LineState.Defender, col);
            return view;
        }

        /// <summary>
        /// The sign of the die of column <paramref name="col"/> for the attacker (22 §4.4): −1 the worse of two dice, 0 one die,
        /// +1 the better of two. The signs of the tile, the work and the Приёмы of both sides are added and clamped to −1…+1.
        /// </summary>
        public static int Sign(LineRules rules, LineState state, int col, in LineOrder attacker, in LineOrder defender)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            return SignAt(rules, state, col, state.Round, attacker, defender);
        }

        /// <summary>
        /// The same as <see cref="Sign"/> for a given round (the forecast looks at the rounds ahead). <paramref name="why"/>, when
        /// given, receives what has made it: the sign for the attacker and the name of the tile, the work or the Приём.
        /// </summary>
        public static int SignAt(LineRules rules, LineState state, int col, int round, in LineOrder attacker, in LineOrder defender, List<KeyValuePair<int, string>>? why = null)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            int bit = 1 << round;
            LineTileDef tile = rules.Ground.Tiles[state.Tiles[col]];
            LineWorkDef? work = state.Works[col] == LineField.NoWork ? null : rules.Ground.Works[state.Works[col]];
            bool help = (state.Field & LineFieldFlags.WorksHelp) != 0;
            int sign = 0;
            bool bridged = work != null && (work.OwnerIgnoresFord || work.StrangerTightCap > 0);
            if ((tile.AttackerBadSignRounds & bit) != 0 && !bridged && (!tile.OnlyFromWater || (state.Field & LineFieldFlags.FromWater) != 0))
            {
                sign--;
                why?.Add(new KeyValuePair<int, string>(-1, tile.NameRu));
            }

            if (help && work != null && (LineField.Rule(rules.Ground, work).DefenderGoodSignRounds & bit) != 0)
            {
                sign--;
                why?.Add(new KeyValuePair<int, string>(-1, work.NameRu));
            }

            int theirs = SignOfOrder(rules, attacker, col);
            int ours = SignOfOrder(rules, defender, col);
            sign += theirs - ours;
            if (why != null && theirs != 0)
            {
                why.Add(new KeyValuePair<int, string>(theirs, rules.Cards[attacker.Card].NameRu));
            }

            if (why != null && ours != 0)
            {
                why.Add(new KeyValuePair<int, string>(-ours, rules.Cards[defender.Card].NameRu));
            }

            return Math.Max(-1, Math.Min(1, sign));
        }

        /// <summary>«Надо» of the attacker in every column for the given Наказы (entering cards already in their columns).</summary>
        public static void Needs(LineRules rules, LineState state, in LineOrder attacker, in LineOrder defender, int[] needs)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (needs is null || needs.Length < state.Columns)
            {
                throw new ArgumentException("needs must hold a value per column", nameof(needs));
            }

            for (int c = 0; c < state.Columns; c++)
            {
                needs[c] = Need(rules, Margin(rules, state, c, attacker, defender));
            }
        }

        /// <summary>
        /// «Надо» of the attacker in every column if <paramref name="side"/> gave <paramref name="order"/> now and the enemy
        /// gave none: what the page shows on a touched card or Наказ before it is confirmed (22 §4.7). A card of the Запас is
        /// put into its column and a Сбор clears the marks on a copy (<see cref="After"/>); the state is not changed.
        /// </summary>
        public static void NeedsIf(LineRules rules, LineState state, int side, in LineOrder order, int[] needs)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            LineState s = After(rules, state, side, order);
            if (side == LineState.Attacker)
            {
                Needs(rules, s, order, LineOrder.None, needs);
            }
            else
            {
                Needs(rules, s, LineOrder.None, order, needs);
            }
        }

        /// <summary>
        /// The state in which the columns would roll if <paramref name="side"/> gave <paramref name="order"/>: the card of the
        /// Запас stands in its column, the Приём has left the hand and done what it does at once. A copy, or
        /// <paramref name="state"/> itself when the Наказ changes nothing before the dice.
        /// </summary>
        public static LineState After(LineRules rules, LineState state, int side, in LineOrder order)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            bool unit = order.Kind == LineOrderKind.Unit && order.Unit >= 0 && order.Unit < state.Col[side].Length && order.Col >= 0 && order.Col < state.Columns;
            bool card = order.Kind == LineOrderKind.Card && state.HandSlot(side, order.Card) >= 0;
            if (!unit && !card)
            {
                return state;
            }

            LineState s = state.Clone();
            if (unit)
            {
                LineRound.Enter(s, side, order);
            }
            else
            {
                LineRound.Instant(rules, s, side, order);
            }

            return s;
        }

        /// <summary>
        /// Дух at the start (22 §4.9): <c>base + min(plus, cap) − min(minus, cap)</c>. <paramref name="capped"/> tells the
        /// breakdown to show «больше +2 не считается».
        /// </summary>
        public static int MoraleStart(LineRules rules, int plus, int minus, out bool capped)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            int p = Math.Max(0, plus);
            int n = Math.Max(0, minus);
            capped = p > rules.MoralePlusCap || n > rules.MoraleMinusCap;
            return rules.MoraleBase + Math.Min(p, rules.MoralePlusCap) - Math.Min(n, rules.MoraleMinusCap);
        }

        /// <summary>
        /// A Стычка (22 §4.1): both sides have fewer men than the limit, or a side has fewer cards than the limit. One column.
        /// </summary>
        public static bool IsSkirmish(LineRules rules, int menAttacker, int cardsAttacker, int menDefender, int cardsDefender)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return (menAttacker < rules.SkirmishMenBelow && menDefender < rules.SkirmishMenBelow)
                || cardsAttacker < rules.SkirmishCardsBelow || cardsDefender < rules.SkirmishCardsBelow;
        }

        /// <summary>True when the tile or the work of column <paramref name="col"/> gives a sign in some round (22 §3.1–3.2).</summary>
        internal static bool HasGroundSign(LineRules rules, LineState state, int col)
            => rules.Ground.Tiles[state.Tiles[col]].AttackerBadSignRounds != 0
                || (state.Works[col] != LineField.NoWork && LineField.Rule(rules.Ground, rules.Ground.Works[state.Works[col]]).DefenderGoodSignRounds != 0);

        /// <summary>
        /// The price of a column G(m) for the attacker (22 §5.1): the expected lead in Дух of one roll at a difference of
        /// Надбавки <paramref name="margin"/>, counted over the 20 faces (over the 400 outcomes of two dice under a <paramref name="sign"/>), in units of 1/(20 × 1000) of a Дух. A rung with
        /// «Дрогнула» adds the commander's weight, a 1 or a 20 the extra loss. The commander and the settled reserve of the
        /// forecast (<see cref="LineOdds.Statutory"/>) both read it.
        /// </summary>
        public static long Worth(LineRules rules, int margin, int sign = 0)
        {
            int need = Need(rules, margin);
            long shaken = (rules.CommanderShakenWeightInLine * WorthScale).RoundToInt();
            long sum = 0;
            for (int d = 1; d <= DieFaces; d++)
            {
                bool win = LineRound.Wins(need, d, out int over);
                LineRungDef rung = rules.Rungs[rules.RungOf(over)];
                long v = ((long)rung.Morale * WorthScale) + (rung.Shaken ? shaken : 0)
                    + (d == DieFaces ? (long)rules.Nat20Extra * WorthScale : d == 1 ? (long)rules.Nat1Extra * WorthScale : 0);
                sum += Dice.Weight400(d, sign) * (win ? v : -v);
            }

            // One die of 20 faces weighs 20 of the 400.
            return sum / DieFaces;
        }

        /// <summary>
        /// The loss weight of a card (22 §4.10 п. 4): <c>люди × множитель вида × (вес, если её Колонна кончила бой «Дрогнула») ×
        /// (вес, если карта осталась в Запасе)</c>; the caller normalises the weights of a side to its share of losses.
        /// </summary>
        public static Fx LossWeight(LineRules rules, LineState state, int side, int card)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            LineCard c = state.Sides[side].Cards[card];
            Fx w = c.LossMult * c.Men;
            int col = state.Col[side][card];
            if (col == LineState.ReserveCol)
            {
                return w * rules.LossUnusedReserve;
            }

            return state.IsShaken(side, col) ? w * rules.LossShakenColumn : w;
        }

        // ------------------------------------------------------------------ internals

        private struct SideFacts
        {
            public long Power;
            public int Men;
            public int Main;
            public int ShooterMen;
            public int RiderMen;
            public int LeaderSkill;
            public int LeaderCard;
        }

        private static void Facts(LineRules? rules, LineState state, int side, int col, out SideFacts f)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            f = default;
            f.Main = -1;
            f.LeaderCard = -1;
            LineCard[] cards = state.Sides[side].Cards;
            byte[] cols = state.Col[side];
            long best = -1;
            int riders = rules?.SuitRiders ?? -1;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cols[i] != col)
                {
                    continue;
                }

                LineCard c = cards[i];
                f.Power += c.Power;
                f.Men += c.Men;
                if (c.Power > best)
                {
                    best = c.Power;
                    f.Main = i;
                }

                if (c.Has(LineTrait.Volley))
                {
                    f.ShooterMen += c.Men;
                }

                if (c.Suit == riders)
                {
                    f.RiderMen += c.Men;
                }

                if (c.LeaderSkill > f.LeaderSkill)
                {
                    f.LeaderSkill = c.LeaderSkill;
                    f.LeaderCard = i;
                }
            }
        }

        private static int Zero(out string text)
        {
            text = string.Empty;
            return 0;
        }

        private static LinePart Part(LineRules rules, LinePartKind kind, int side, int value, string note)
        {
            LineTextDef def = rules.Parts[(int)kind];
            return new LinePart { Kind = kind, Id = def.Id, NameRu = def.NameRu, Art = def.Art, Side = side, Value = value, Note = note ?? string.Empty };
        }

        private static int TightCap(LineState state, LineWorkDef? work, LineWorkDef? rule, bool help)
        {
            if (work == null || rule == null)
            {
                return 0;
            }

            if (work.StrangerTightCap > 0)
            {
                // Мост: «Тесно» for a foreign attacker instead of the Дурной знак of the ford.
                return (state.Field & LineFieldFlags.AttackerOwnsField) != 0 ? 0 : work.StrangerTightCap;
            }

            return help ? rule.TightCap : 0;
        }

        private static bool ArrowAllowed(LineTileDef tile, LineWorkDef? rule, bool help, int suit, bool attacker)
        {
            uint bit = 1u << suit;
            if ((tile.NoArrowSuits & bit) != 0 && (attacker || tile.NoArrowBoth))
            {
                return false;
            }

            return !(help && rule != null && (rule.NoArrowSuits & bit) != 0 && (attacker || rule.NoArrowBoth));
        }

        private static int Volley(LineRules rules, in SideFacts ours, in SideFacts theirs, LineCard? theirMain, LineTileDef tile, int bonus)
        {
            if (ours.ShooterMen <= 0)
            {
                return 0;
            }

            if (theirs.RiderMen > 0 && (long)theirs.RiderMen * 100 >= (long)ours.ShooterMen * rules.VolleyRidersCancelPct)
            {
                return 0;
            }

            bool shielded = theirMain != null && (theirMain.Traits & (LineTrait.ShieldWall | LineTrait.Armor)) != 0;
            int v = (shielded ? rules.VolleyBase : rules.VolleyUnshielded) + bonus + tile.Volley;
            if ((long)ours.ShooterMen * 100 < (long)theirs.Men * rules.VolleyThinPct)
            {
                v -= rules.VolleyThinPenalty;
            }

            return Math.Max(0, v);
        }

        private static int VolleyBonus(LineRules rules, in LineOrder order, int col)
        {
            if (order.Kind != LineOrderKind.Card || order.Card < 0 || order.Card >= rules.Cards.Count)
            {
                return 0;
            }

            LineCardDef def = rules.Cards[order.Card];
            return def.Template == LineTemplate.Volley && (order.Col == col || def.Has(LineCardFlags.AllColumns)) ? def.Value : 0;
        }

        private static bool Cancels(LineRules rules, in LineOrder attacker, int col)
        {
            if (attacker.Kind != LineOrderKind.Card || attacker.Card < 0 || attacker.Card >= rules.Cards.Count)
            {
                return false;
            }

            LineCardDef def = rules.Cards[attacker.Card];
            return def.Has(LineCardFlags.CancelPlace) && (attacker.Col == col || def.Has(LineCardFlags.AllColumns));
        }

        private static int SignOfOrder(LineRules rules, in LineOrder order, int col)
        {
            if (order.Kind != LineOrderKind.Card || order.Card < 0 || order.Card >= rules.Cards.Count)
            {
                return 0;
            }

            LineCardDef def = rules.Cards[order.Card];
            return def.Template == LineTemplate.Sign && (order.Col == col || def.Has(LineCardFlags.AllColumns)) ? 1 : 0;
        }

        private static int LeaderValue(LineRules rules, int skill)
        {
            int v = skill >= rules.LeaderHigh ? rules.LeaderHighValue : skill >= rules.LeaderMin ? rules.LeaderValue : 0;
            return Math.Min(v, rules.LeaderCap);
        }

        /// <summary>
        /// Мощь, in whole shown points, that <paramref name="side"/> lacks in column <paramref name="col"/> for its first
        /// «Числом» (22 §2.4); 0 — it has it already or nobody stands against it.
        /// </summary>
        public static int PowerToFirstRung(LineRules rules, LineState state, int side, int col)
        {
            long ours = ColumnPower(state, side, col);
            long theirs = ColumnPower(state, 1 - side, col);
            if (theirs <= 0 || (ours > theirs && Numbers(rules, ours, theirs) > 0))
            {
                return 0;
            }

            NumbersHint(rules, ours, theirs, 0, false, out _, out int toRaise);
            return toRaise;
        }

        // Мощь that the Наказ of a side has just brought into this column from the Запас.
        private static long EnteredPower(LineState state, int col, int side, in LineOrder order)
            => order.Kind == LineOrderKind.Unit && order.Col == col && order.Unit >= 0 && order.Unit < state.Col[side].Length && state.Col[side][order.Unit] == col
                ? state.Sides[side].Cards[order.Unit].Power
                : 0;

        // Lines of a side's Наказ in this column: «Свежие силы», «Навалиться», a Приём of the template press.
        private static int OrderParts(LineRules rules, LineState state, int col, int side, in LineOrder order, long enemyPower, List<LinePart>? parts)
        {
            int sum = 0;
            switch (order.Kind)
            {
                case LineOrderKind.Unit:
                    if (order.Col == col && order.Unit >= 0 && order.Unit < state.Col[side].Length && state.Col[side][order.Unit] == col)
                    {
                        LineCard c = state.Sides[side].Cards[order.Unit];
                        int fresh = rules.FreshByRound[Math.Min(state.Round, rules.FreshByRound.Length - 1)];
                        if (fresh != 0 && c.Power * 100 >= enemyPower * rules.FreshMinSharePct)
                        {
                            sum += fresh;
                            parts?.Add(Part(rules, LinePartKind.Fresh, side, fresh, c.NameRu));
                        }
                    }

                    break;
                case LineOrderKind.Press:
                    if (state.Columns > 1)
                    {
                        int v = order.Col == col ? rules.PressValue : rules.PressOthers;
                        if (v != 0)
                        {
                            sum += v;
                            parts?.Add(Part(rules, LinePartKind.Press, side, v, string.Empty));
                        }
                    }

                    break;
                case LineOrderKind.Card:
                    if (order.Card >= 0 && order.Card < rules.Cards.Count)
                    {
                        LineCardDef def = rules.Cards[order.Card];
                        if (def.Template == LineTemplate.Press && def.Value != 0 && (order.Col == col || def.Has(LineCardFlags.AllColumns)))
                        {
                            sum += def.Value;
                            parts?.Add(Part(rules, LinePartKind.Card, side, def.Value, def.NameRu));
                        }
                    }

                    break;
                default:
                    break;
            }

            return sum;
        }

        // How much Мощь changes «Числом» by one (22 §2.4: «ещё 40 Мощи — и будет Числом +1»), in whole shown points, rounded up.
        private static void NumbersHint(LineRules rules, long strong, long weak, int n, bool capped, out int toDrop, out int toRaise)
        {
            toDrop = 0;
            toRaise = 0;
            int[] t = rules.NumbersThresholds;
            int real = Numbers(rules, strong, weak);
            if (!capped && n >= 1 && n <= t.Length)
            {
                // The rung holds while strong × 1000 ≥ weak × t[n − 1]: the weaker side needs weak' > strong × 1000 / t[n − 1].
                long need = (strong * 1000 / t[n - 1]) + 1 - weak;
                toDrop = (int)((Math.Max(1, need) + PowerUnit - 1) / PowerUnit);
            }

            if (!capped && real < rules.NumbersCap && real < t.Length && weak > 0)
            {
                long need = (((weak * t[real]) + 999) / 1000) - strong;
                toRaise = (int)((Math.Max(1, need) + PowerUnit - 1) / PowerUnit);
            }
        }
    }
}
