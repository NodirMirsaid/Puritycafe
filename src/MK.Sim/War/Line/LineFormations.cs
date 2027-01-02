using System;
using System.Collections.Generic;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// A Готовый строй (23 §4.2): a rule that lays the cards out by shares of Мощь. It gives no Надбавка: whatever it is worth is
    /// seen in «Надо» and in the chance. Data of <c>battle.yaml → formations</c>.
    /// </summary>
    public sealed class LineFormationDef
    {
        /// <summary>Index in <see cref="LineRules.Formations"/>; <see cref="ArmyRow.Formation"/> is this + 1.</summary>
        public int Index { get; set; }

        /// <summary>Id (<c>even</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Name («Щит к щиту»).</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Another name for the people of a culture group (<c>norse</c> — «Короли и ярлы»).</summary>
        public Dictionary<string, string> NameRuBySet { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Share of the Мощь of each column, in hundredths: Левое, Середина, Правое (with <see cref="ShareByPlace"/> not used).</summary>
        public int[] Share { get; } = new int[LineRules.MaxColumns];

        /// <summary>The strong column is the one with the highest «Место» (<see cref="Strong"/>), the others share the rest.</summary>
        public bool ShareByPlace { get; set; }

        /// <summary>Share of the strong column with <see cref="ShareByPlace"/>, in hundredths.</summary>
        public int Strong { get; set; }

        /// <summary>The Запас is the card the commander would keep (22 §5.1 step 1); false — nobody waits.</summary>
        public bool ReserveByCommander { get; set; }

        /// <summary>Fewest cards (0 — any number).</summary>
        public int MinCards { get; set; }

        /// <summary>Only for the defence.</summary>
        public bool NeedDefender { get; set; }

        /// <summary>Only where a tile or a work gives the defence a «Место».</summary>
        public bool NeedPlaceTile { get; set; }

        /// <summary>Where the layout comes from: <c>game</c> — a convention of the game.</summary>
        public string Layout { get; set; } = string.Empty;

        /// <summary>Source of the WORDS of the name (<c>src.asser</c>).</summary>
        public string WordsSource { get; set; } = string.Empty;

        /// <summary>Place in the source, in words.</summary>
        public string WordsLocus { get; set; } = string.Empty;

        /// <summary>Letter of the source (A, B, C).</summary>
        public string WordsRel { get; set; } = string.Empty;

        /// <summary>The locus has not been checked against an edition («[проверить]»).</summary>
        public bool WordsVerify { get; set; }

        /// <summary>The source of the words as a reader knows it («Ассер»).</summary>
        public string WordsRu { get; set; } = string.Empty;

        /// <summary>The line under the name on the screen (23 §4.2): «Слова — Ассер [проверить]. Строй — условность игры».</summary>
        public string SourceRu => "Слова — " + WordsRu + (WordsVerify ? " [проверить]" : string.Empty) + ". Строй — условность игры";

        /// <summary>The name for the people of a culture group (<c>TraitCatalog.CultureGroup</c>).</summary>
        public string NameFor(string set) => NameRuBySet.TryGetValue(set ?? string.Empty, out string? v) ? v : NameRu;
    }

    /// <summary>Why a Готовый строй cannot be taken (<see cref="LineFormations.Fits"/>).</summary>
    public enum LineFormationRefusal
    {
        /// <summary>It can.</summary>
        None = 0,

        /// <summary>Too few cards.</summary>
        FewCards = 1,

        /// <summary>The side attacks.</summary>
        NotDefender = 2,

        /// <summary>No tile or work of the field has a «Место».</summary>
        NoPlaceTile = 3,

        /// <summary>A Стычка has one column and no строй (23 §4.1 п. 9).</summary>
        Skirmish = 4,
    }

    /// <summary>
    /// The строй of an army (23 §4.1–4.2): lays the Готовые строи, mends a saved строй, joins the armies of a side and says which
    /// строй of the player is in force. Whole numbers, no dice, no Надбавки.
    /// </summary>
    public static partial class LineFormations
    {
        private const int Hundred = 100;

        /// <summary>Lowest «Место» of a column that counts for «Держать высоту».</summary>
        private const int AnyPlace = 1;

        // ------------------------------------------------------------------ Готовый строй (23 §4.2)

        /// <summary>
        /// Lays the cards of <paramref name="side"/> by a Готовый строй (23 §4.2): the Запас by its rule; the others by falling
        /// Мощь (of equal ones the earlier card) one by one into the column that lacks most of its share, of equal ones the left;
        /// an empty column gets the weakest card of the most crowded one. In a Стычка all but the Запас stand in the one column.
        /// Only <c>Col</c> of the side is written. The conditions of the строй are not checked here: <see cref="Fits"/>.
        /// </summary>
        public static void Lay(LineRules rules, LineFormationDef formation, LineState state, int side)
        {
            if (rules is null || formation is null || state is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : formation is null ? nameof(formation) : nameof(state));
            }

            LineCard[] cards = state.Sides[side].Cards;
            byte[] col = state.Col[side];
            int reserve = formation.ReserveByCommander ? LinePolicy.ReserveOf(rules, cards) : -1;
            var rest = new List<int>(cards.Length);
            int[] order = LinePolicy.ByPower(cards);
            for (int i = 0; i < order.Length; i++)
            {
                col[order[i]] = LineState.ReserveCol;
                if (order[i] != reserve)
                {
                    rest.Add(order[i]);
                }
            }

            Fill(state, side, Shares(rules, formation, state), rest);
            MendEmpty(state, side);
        }

        /// <summary>The shares of the columns of a строй on this field, in hundredths.</summary>
        public static int[] Shares(LineRules rules, LineFormationDef formation, LineState state)
        {
            if (rules is null || formation is null || state is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : formation is null ? nameof(formation) : nameof(state));
            }

            if (state.Columns == 1)
            {
                return new[] { Hundred };
            }

            if (!formation.ShareByPlace)
            {
                return formation.Share;
            }

            // Of equal «Место» — Середина, then Левое (23 §4.2 п. 4).
            int strong = 1;
            foreach (int c in new[] { 0, 2 })
            {
                strong = PlaceOf(rules, state, c) > PlaceOf(rules, state, strong) ? c : strong;
            }

            var share = new int[LineRules.MaxColumns];
            for (int c = 0; c < share.Length; c++)
            {
                share[c] = c == strong ? formation.Strong : (Hundred - formation.Strong) / (share.Length - 1);
            }

            return share;
        }

        /// <summary>Whether a Готовый строй can be taken by <paramref name="side"/> in this battle.</summary>
        public static LineFormationRefusal Fits(LineRules rules, LineFormationDef formation, LineState state, int side)
        {
            if (rules is null || formation is null || state is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : formation is null ? nameof(formation) : nameof(state));
            }

            if (state.Columns == 1)
            {
                return LineFormationRefusal.Skirmish;
            }

            if (state.Sides[side].Cards.Length < formation.MinCards)
            {
                return LineFormationRefusal.FewCards;
            }

            if (formation.NeedDefender && side != LineState.Defender)
            {
                return LineFormationRefusal.NotDefender;
            }

            if (formation.NeedPlaceTile)
            {
                bool any = false;
                for (int c = 0; c < state.Columns; c++)
                {
                    any |= PlaceOf(rules, state, c) >= AnyPlace;
                }

                return any ? LineFormationRefusal.None : LineFormationRefusal.NoPlaceTile;
            }

            return LineFormationRefusal.None;
        }

        // «Место» of the defence in a column whoever comes against it: the tile, the held river, the work (22 §3). What depends on
        // the main card of the enemy is left out — the строй is chosen before he stands.
        private static int PlaceOf(LineRules rules, LineState state, int col)
        {
            LineTileDef tile = rules.Ground.Tiles[state.Tiles[col]];
            int place = tile.Place + ((state.Field & LineFieldFlags.RiverHeld) != 0 ? tile.HeldPlace : 0);
            if (state.Works[col] != LineField.NoWork && (state.Field & LineFieldFlags.WorksHelp) != 0)
            {
                place += rules.Ground.Works[state.Works[col]].Place;
            }

            return Math.Min(place, rules.Ground.PlaceCap);
        }

        // The cards of `rest` (by falling Мощь) one by one into the column that lacks most of its share of the Мощь of the line.
        private static void Fill(LineState state, int side, int[] share, List<int> rest)
        {
            LineCard[] cards = state.Sides[side].Cards;
            byte[] col = state.Col[side];
            var have = new long[state.Columns];
            long parts = 0;
            for (int c = 0; c < state.Columns; c++)
            {
                parts += share[c];
            }

            long total = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                if (col[i] < state.Columns)
                {
                    have[col[i]] += cards[i].Power;
                    total += cards[i].Power;
                }
            }

            for (int i = 0; i < rest.Count; i++)
            {
                total += cards[rest[i]].Power;
            }

            for (int i = 0; i < rest.Count; i++)
            {
                int best = 0;
                for (int c = 1; c < state.Columns; c++)
                {
                    if ((share[c] * total) - (have[c] * parts) > (share[best] * total) - (have[best] * parts))
                    {
                        best = c;
                    }
                }

                col[rest[i]] = (byte)best;
                have[best] += cards[rest[i]].Power;
            }
        }

        // An empty column gets the weakest card of the most crowded one (of equal ones the left); when every column holds one card
        // at most — the weakest card of the Запас.
        private static void MendEmpty(LineState state, int side)
        {
            LineCard[] cards = state.Sides[side].Cards;
            byte[] col = state.Col[side];
            int[] order = LinePolicy.ByPower(cards);
            for (int c = 0; c < state.Columns; c++)
            {
                var count = new int[LineState.ReserveCol + 1];
                for (int i = 0; i < col.Length; i++)
                {
                    count[col[i]]++;
                }

                if (count[c] > 0)
                {
                    continue;
                }

                int from = 0;
                for (int k = 1; k < state.Columns; k++)
                {
                    from = count[k] > count[from] ? k : from;
                }

                if (count[from] < 2)
                {
                    from = LineState.ReserveCol;
                }

                for (int i = order.Length - 1; i >= 0; i--)
                {
                    if (col[order[i]] == from)
                    {
                        col[order[i]] = (byte)c;
                        break;
                    }
                }
            }
        }
    }
}
