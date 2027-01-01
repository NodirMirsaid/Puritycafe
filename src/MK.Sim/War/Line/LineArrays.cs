using System;
using System.Collections.Generic;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>By what the cards of a side stand.</summary>
    public enum LineArraySource
    {
        /// <summary>As the commander put them (22 §5.1).</summary>
        Commander = 0,

        /// <summary>By a Готовый строй.</summary>
        Ready = 1,

        /// <summary>By the строй the player laid by hand.</summary>
        Manual = 2,
    }

    /// <summary>The lines of a battle with the строй of the player in force (<see cref="LineFormations.Effective"/>).</summary>
    public sealed class LineArray
    {
        /// <summary>Both sides as they stand.</summary>
        public LineState State { get; set; } = null!;

        /// <summary>By what the player's side stands.</summary>
        public LineArraySource Source { get; set; }

        /// <summary>The Готовый строй with <see cref="LineArraySource.Ready"/>; null otherwise.</summary>
        public LineFormationDef? Formation { get; set; }

        /// <summary>The army whose строй is in force: the largest of the player's on the side; none — nobody's.</summary>
        public ArmyId Lead { get; set; }

        /// <summary>Cards of other armies (a «Подмога», allies) stand on the side: they are laid by the строй of <see cref="Lead"/>.</summary>
        public bool Others { get; set; }

        /// <summary>What was mended, for the screen («Строй поправлен: Левое крыло стояло пустым»); empty — nothing.</summary>
        public string FixedRu { get; set; } = string.Empty;
    }

    /// <summary>The строй of an army outside a battle: what is laid and, for a wish of the player, why it cannot be.</summary>
    public sealed class LineArrayPlan
    {
        /// <summary>The refusal (an English code of the commands); null — the строй is good.</summary>
        public string? Refusal { get; set; }

        /// <summary>The value of <see cref="ArmyRow.Formation"/>: 0 — not set (the cards lie by the строй by default).</summary>
        public byte Formation { get; set; }

        /// <summary>Ids of the cards of every column, left to right.</summary>
        public List<int>[] Cols { get; } = { new List<int>(), new List<int>(), new List<int>() };

        /// <summary>Ids of the cards of the Запас.</summary>
        public List<int> Reserve { get; } = new List<int>();

        /// <summary>Мощь of every column as the cards show it.</summary>
        public int[] ColsPower { get; } = new int[LineRules.MaxColumns];

        /// <summary>What was mended in a saved строй; empty — nothing.</summary>
        public string FixedRu { get; set; } = string.Empty;
    }

    public static partial class LineFormations
    {
        private const string Mended = "Строй поправлен: ";

        // New cards go where the ROW is thinnest: equal parts (23 §4.1 п. 7), whatever the строй by default is.
        private static readonly int[] EqualParts = { 1, 1, 1 };

        // ------------------------------------------------------------------ the строй in force (23 §4.1 п. 2, 8, 11, 12)

        /// <summary>
        /// The one answer to «how does the player stand» (23 §4.1 п. 12): both commanders set their lines, then the side of the
        /// player takes the строй of his largest army there; not set — «Щит к щиту» when the battle goes to the table
        /// (<paramref name="table"/>), else the line of his commander. The enemy has answered the commander of the player and
        /// does not answer again. The cards of his other armies and of allies are laid by the same строй.
        /// </summary>
        public static LineArray Effective(World world, LineSetup setup, bool table)
        {
            if (world is null || setup is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(setup));
            }

            LineRules rules = setup.Line;
            var a = new LineArray { State = LinePolicy.Deploy(rules, setup.State) };
            if (setup.Master < 0)
            {
                return a;
            }

            LineSetupSide me = setup.Of(setup.Master);
            int men = -1;
            for (int i = 0; i < me.Source.Armies.Count; i++)
            {
                ArmyId id = me.Source.Armies[i];
                if (world.Armies.Contains(id) && PlayerControl.IsPlayer(world, world.Armies.Get(id).Owner) && world.Armies.Get(id).Men > men)
                {
                    a.Lead = id;
                    men = world.Armies.Get(id).Men;
                }
            }

            byte own = a.Lead.IsNone ? (byte)0 : world.Armies.Get(a.Lead).Formation;
            if (own == 0 && !table)
            {
                return a;
            }

            a.Others = me.Source.Armies.Count > 1;
            if (own == ArmyRow.ManualFormation)
            {
                a.Source = LineArraySource.Manual;
                a.FixedRu = Mend(rules, a.State, setup.Master, Marches(world, me, a.Lead));
                return a;
            }

            a.Source = LineArraySource.Ready;
            a.Formation = ByNumber(rules, own);
            LineFormationRefusal no = setup.Skirmish ? LineFormationRefusal.None : Fits(rules, a.Formation, a.State, setup.Master);
            if (no != LineFormationRefusal.None)
            {
                LineFormationDef even = rules.Formations[rules.FormationDefault];
                a.FixedRu = Mended + WhyNotRu(a.Formation, no) + " — стоит «" + even.NameRu + "»";
                a.Formation = even;
            }

            Lay(rules, a.Formation, a.State, setup.Master);
            return a;
        }

        /// <summary>The Готовый строй of a value of <see cref="ArmyRow.Formation"/>; the one by default for 0 and for an unknown number.</summary>
        public static LineFormationDef ByNumber(LineRules rules, byte number)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return rules.Formations[number >= 1 && number <= rules.Formations.Count ? number - 1 : rules.FormationDefault];
        }

        /// <summary>Why a Готовый строй cannot be taken, in words; empty — it can.</summary>
        public static string WhyNotRu(LineFormationDef formation, LineFormationRefusal r)
        {
            if (formation is null)
            {
                throw new ArgumentNullException(nameof(formation));
            }

            return r switch
            {
                LineFormationRefusal.None => string.Empty,
                LineFormationRefusal.FewCards => "для строя «" + formation.NameRu + "» нужно карт: " + formation.MinCards,
                LineFormationRefusal.NotDefender => "«" + formation.NameRu + "» — строй обороны",
                LineFormationRefusal.NoPlaceTile => "на этом поле нет высоты",
                _ => "в Стычке строя нет",
            };
        }

        // The places the player gave to the cards of his leading army; NoPlace for every other card.
        private static byte[] Marches(World world, LineSetupSide side, ArmyId lead)
        {
            LineCard[] cards = side.Side.Cards;
            var march = new byte[cards.Length];
            for (int i = 0; i < march.Length; i++)
            {
                int k = side.CardArmy[i] == lead && cards[i].Id > 0 ? ArmyUnits.IndexOfId(world, cards[i].Id) : -1;
                march[i] = k < 0 ? ArmyUnitRow.NoPlace : world.Wars.Units[k].March;
            }

            return march;
        }

        // ------------------------------------------------------------------ a saved строй (23 §4.1 п. 7, 11)

        /// <summary>
        /// Lays <paramref name="side"/> as <paramref name="march"/> says (0–2 a column, 3 the Запас, 255 — no place yet) and mends
        /// what does not hold (23 §4.1 п. 7, 11): the new cards, by falling Мощь, go where the column lacks most of an equal part;
        /// the Запас is filled in the order of the card numbers while its limits for the SIDE hold, the rest of it goes to the
        /// weakest column; an empty column gets the weakest card of the most crowded one. The result always passes
        /// <see cref="LineRound.CheckDeploy"/> when there are as many cards as columns. Returns what was mended, for the screen.
        /// </summary>
        public static string Mend(LineRules rules, LineState state, int side, byte[] march)
        {
            if (rules is null || state is null || march is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : state is null ? nameof(state) : nameof(march));
            }

            LineCard[] cards = state.Sides[side].Cards;
            byte[] col = state.Col[side];
            int[] order = LinePolicy.ByPower(cards);
            var fresh = new List<int>();
            var waiting = new List<int>();
            bool any = false;
            for (int k = 0; k < order.Length; k++)
            {
                int i = order[k];
                col[i] = LineState.ReserveCol;
                if (march[i] < LineRules.MaxColumns)
                {
                    col[i] = state.Columns == 1 ? (byte)0 : march[i];
                    any = true;
                }
                else if (march[i] == LineState.ReserveCol)
                {
                    waiting.Add(i);
                    any = true;
                }
                else
                {
                    fresh.Add(i);
                }
            }

            var notes = new List<string>();
            for (int c = 0; any && c < state.Columns; c++)
            {
                if (LineBuild.MainCard(state, side, c) < 0)
                {
                    string name = rules.ColumnNamesRu[c];
                    notes.Add(name + (name.EndsWith("а", StringComparison.Ordinal) ? " стояла пустой" : " стояло пустым"));
                }
            }

            Fill(state, side, EqualParts, fresh);

            long total = LineBuild.ArmyPower(state.Sides[side]);
            long kept = 0;
            int count = 0;
            waiting.Sort((a, b) => cards[a].Id != cards[b].Id ? cards[a].Id.CompareTo(cards[b].Id) : a.CompareTo(b));
            var extra = new List<int>();
            for (int i = 0; i < waiting.Count; i++)
            {
                long p = cards[waiting[i]].Power;
                if (count < rules.ReserveMaxCards && (kept + p) * Hundred <= total * rules.ReserveMaxPowerPct)
                {
                    kept += p;
                    count++;
                    continue;
                }

                extra.Add(waiting[i]);
            }

            for (int i = 0; i < extra.Count; i++)
            {
                int weak = 0;
                for (int c = 1; c < state.Columns; c++)
                {
                    weak = LineBuild.ColumnPower(state, side, c) < LineBuild.ColumnPower(state, side, weak) ? c : weak;
                }

                col[extra[i]] = (byte)weak;
            }

            if (extra.Count > 0)
            {
                notes.Add("в Запасе было лишнее");
            }

            MendEmpty(state, side);
            return notes.Count == 0 ? string.Empty : Mended + string.Join("; ", notes);
        }

        // ------------------------------------------------------------------ outside a battle (23 §7.2 № 72, §7.3)

        /// <summary>
        /// The строй of an army as it stands now, with the cards on the road (<c>army_deck → array</c>); not set — as «Щит к щиту»
        /// would lay it. The field is not known outside a battle: «Держать высоту» is shown with a strong Середина.
        /// </summary>
        public static LineArrayPlan Of(World world, WarRules rules, ArmyId army)
        {
            LineSetupSide side = LineWorld.ArmySide(world, rules, army);
            LineState s = Alone(side);
            byte number = world.Armies.Get(army).Formation;
            string mended = string.Empty;
            if (number == ArmyRow.ManualFormation)
            {
                mended = Mend(rules.Line!, s, LineState.Attacker, Marches(world, side, army));
            }
            else
            {
                Lay(rules.Line!, ByNumber(rules.Line!, number), s, LineState.Attacker);
            }

            LineArrayPlan plan = Read(s);
            plan.Formation = number;
            plan.FixedRu = mended;
            return plan;
        }

        /// <summary>
        /// What a Готовый строй would make of an army (command 72, <c>array_preview</c>). Only the number of cards is checked:
        /// who defends and on what field is not known before the battle.
        /// </summary>
        public static LineArrayPlan Plan(World world, WarRules rules, ArmyId army, string formation)
        {
            LineRules line = LineWorld.RulesOf(rules);
            int f = line.FormationIndex(formation ?? string.Empty);
            if (f < 0)
            {
                return new LineArrayPlan { Refusal = UnknownFormation };
            }

            LineState s = Alone(LineWorld.ArmySide(world, rules, army));
            if (s.Sides[LineState.Attacker].Cards.Length < line.Formations[f].MinCards)
            {
                return new LineArrayPlan { Refusal = Code(line.Formations[f], LineFormationRefusal.FewCards) };
            }

            Lay(line, line.Formations[f], s, LineState.Attacker);
            LineArrayPlan plan = Read(s);
            plan.Formation = (byte)(f + 1);
            return plan;
        }

        /// <summary>
        /// The строй of the player's hand for an army (command 72, <c>array_preview</c>): every column has a card, the Запас keeps
        /// its limits for the army. A card he did not name (it came meanwhile) has no place yet and is laid by the rule of
        /// <see cref="Mend"/>.
        /// </summary>
        public static LineArrayPlan Plan(World world, WarRules rules, ArmyId army, IReadOnlyList<IReadOnlyList<int>> cols, IReadOnlyList<int> reserve)
        {
            if (cols is null || reserve is null)
            {
                throw new ArgumentNullException(cols is null ? nameof(cols) : nameof(reserve));
            }

            LineRules line = LineWorld.RulesOf(rules);
            LineState s = Alone(LineWorld.ArmySide(world, rules, army));
            LineCard[] cards = s.Sides[LineState.Attacker].Cards;
            var march = new byte[cards.Length];
            string? r = Places(cards, cols, reserve, LineRules.MaxColumns, march, "the card is not of this army");
            if (r != null)
            {
                return new LineArrayPlan { Refusal = r };
            }

            // The wish itself is judged, not the mended line: the page shows the player what he did wrong.
            LineState probe = s.Clone();
            for (int i = 0; i < march.Length; i++)
            {
                probe.Col[LineState.Attacker][i] = march[i];
            }

            for (int c = 0; c < s.Columns; c++)
            {
                if (LineBuild.MainCard(probe, LineState.Attacker, c) < 0)
                {
                    return new LineArrayPlan { Refusal = Code(LineDeployRefusal.EmptyColumn) };
                }
            }

            for (int i = 0; i < march.Length; i++)
            {
                probe.Col[LineState.Attacker][i] = march[i] == ArmyUnitRow.NoPlace ? (byte)0 : march[i];
            }

            r = Code(LineRound.CheckDeploy(line, probe, LineState.Attacker));
            if (r != null)
            {
                return new LineArrayPlan { Refusal = r };
            }

            Mend(line, s, LineState.Attacker, march);
            LineArrayPlan plan = Read(s);
            plan.Formation = ArmyRow.ManualFormation;
            return plan;
        }

        /// <summary>
        /// Writes the строй of an army: the only writer of <see cref="ArmyRow.Formation"/> and <see cref="ArmyUnitRow.March"/>
        /// (commands 72 and 65 «Запомнить строй»). <paramref name="places"/> — card id to place for a строй by hand; null — a Готовый
        /// строй: the rule lays the cards, they have no places of their own.
        /// </summary>
        internal static void Write(World world, ArmyId army, byte formation, IReadOnlyDictionary<int, byte>? places)
        {
            world.Armies.Get(army).Formation = formation;
            List<ArmyUnitRow> units = world.Wars.Units;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Army == army)
                {
                    ArmyUnitRow u = units[i];
                    u.March = places != null && places.TryGetValue(u.Id, out byte p) ? p : ArmyUnitRow.NoPlace;
                    units[i] = u;
                }
            }
        }

        // ------------------------------------------------------------------ places and refusals of the commands 65 and 72

        internal const string UnknownFormation = "unknown formation";
        internal const string NoneInSkirmish = "no formation in a skirmish";

        /// <summary>The places of a wish by card: 255 for a card not named; a refusal for a foreign card, a repeated one or a column that is not there.</summary>
        internal static string? Places(LineCard[] cards, IReadOnlyList<IReadOnlyList<int>> cols, IReadOnlyList<int> reserve, int columns, byte[] places, string foreign)
        {
            for (int i = 0; i < places.Length; i++)
            {
                places[i] = ArmyUnitRow.NoPlace;
            }

            if (cols.Count > LineRules.MaxColumns)
            {
                return "no such column";
            }

            for (int c = 0; c <= cols.Count; c++)
            {
                IReadOnlyList<int> ids = c < cols.Count ? cols[c] : reserve;
                if (c < cols.Count && c >= columns && ids.Count > 0)
                {
                    return "no such column";
                }

                for (int k = 0; k < ids.Count; k++)
                {
                    int at = -1;
                    for (int i = 0; i < cards.Length && at < 0; i++)
                    {
                        at = cards[i].Id == ids[k] && ids[k] > 0 ? i : -1;
                    }

                    if (at < 0)
                    {
                        return foreign;
                    }

                    if (places[at] != ArmyUnitRow.NoPlace)
                    {
                        return "a card is placed twice";
                    }

                    places[at] = c < cols.Count ? (byte)c : LineState.ReserveCol;
                }
            }

            return null;
        }

        /// <summary>The code of a refusal of a line; null — none.</summary>
        internal static string? Code(LineDeployRefusal r) => r switch
        {
            LineDeployRefusal.None => null,
            LineDeployRefusal.EmptyColumn => "a column is empty",
            LineDeployRefusal.ReserveCards => "too many cards in the reserve",
            LineDeployRefusal.ReservePower => "the reserve is too strong",
            _ => "no such column",
        };

        /// <summary>The code of a refusal of a Готовый строй; null — none.</summary>
        public static string? Code(LineFormationDef formation, LineFormationRefusal r) => r switch
        {
            LineFormationRefusal.None => null,
            LineFormationRefusal.FewCards => "too few cards for the formation " + (formation ?? throw new ArgumentNullException(nameof(formation))).Id,
            LineFormationRefusal.NotDefender => "the formation is for the defence",
            LineFormationRefusal.NoPlaceTile => "no high ground for the formation",
            _ => NoneInSkirmish,
        };

        // ------------------------------------------------------------------ internals

        // An army alone on three columns of open ground: the строй outside a battle.
        private static LineState Alone(LineSetupSide side)
        {
            var works = new[] { LineField.NoWork, LineField.NoWork, LineField.NoWork };
            return LineState.Create(LineRules.MaxColumns, new byte[LineRules.MaxColumns], works, LineFieldFlags.None, side.Side, new LineSide(),
                new byte[side.Side.Cards.Length], Array.Empty<byte>(), 1, 1);
        }

        private static LineArrayPlan Read(LineState s)
        {
            var plan = new LineArrayPlan();
            LineCard[] cards = s.Sides[LineState.Attacker].Cards;
            for (int i = 0; i < cards.Length; i++)
            {
                int c = s.Col[LineState.Attacker][i];
                (c < s.Columns ? plan.Cols[c] : plan.Reserve).Add(cards[i].Id);
            }

            for (int c = 0; c < s.Columns; c++)
            {
                plan.ColsPower[c] = LineBuild.Shown(LineBuild.ColumnPower(s, LineState.Attacker, c));
            }

            return plan;
        }
    }
}
