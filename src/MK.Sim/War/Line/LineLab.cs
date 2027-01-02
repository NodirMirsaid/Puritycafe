using System;
using System.Collections.Generic;
using System.IO;
using MK.Core;
using MK.Sim.War;

namespace MK.Sim.War
{
    /// <summary>Who places the cards or gives the Наказы of a side in a lab scene.</summary>
    public enum LineLabMode
    {
        /// <summary>The commander (22 §5).</summary>
        Commander = 0,

        /// <summary>Even chances over what the rules allow.</summary>
        Random = 1,

        /// <summary>No Наказы at all.</summary>
        None = 2,

        /// <summary>The commander, but the defence places its cards after the attacker («последний взгляд»).</summary>
        Last = 3,
    }

    /// <summary>A scene of the calibration table (22 §9.3).</summary>
    public sealed class LineLabScene
    {
        /// <summary>Id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Row of the table 22 §9.3.</summary>
        public int Row { get; set; }

        /// <summary>Name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>The number of the model, in tenths of a percent (or of a point, with <see cref="Base"/>).</summary>
        public int ModelPerMille { get; set; }

        /// <summary>True when the table has a number for the scene.</summary>
        public bool HasModel { get; set; }

        /// <summary>Id of the scene the number is measured from; empty — the number is the chance itself.</summary>
        public string Base { get; set; } = string.Empty;

        /// <summary>True — the exact forecast; false — battles played out.</summary>
        public bool Exact { get; set; }

        /// <summary>The sides, not yet placed (<see cref="Exact"/>: one card in a column).</summary>
        public LineState Start { get; set; } = null!;

        /// <summary>Who places the cards, by side.</summary>
        public LineLabMode[] Line { get; } = new LineLabMode[2];

        /// <summary>Who gives the Наказы, by side.</summary>
        public LineLabMode[] Orders { get; } = new LineLabMode[2];

        /// <summary>A scene of the report of the Готовые строи (23 §6.6, row 11).</summary>
        public bool Formations { get; set; }

        /// <summary>The corridor of row 11 (one for the file).</summary>
        public LineLabFormationCorridor Corridor { get; set; } = new LineLabFormationCorridor();

        /// <summary>The place of every work on the field in this scene (a rejected value of the table); −1 — as in the rules.</summary>
        public int WorksPlace { get; set; } = -1;

        /// <summary>The Приёмы both sides hold instead of a dealt hand (the hand of the model, 22 §9.2); empty — the hand is dealt.</summary>
        public List<LineCardDef> ModelHand { get; set; } = new List<LineCardDef>();

        /// <summary>Numbers of the Приёмы that are proposed but not taken yet (<see cref="LineLabHand.Proposed"/>).</summary>
        public List<LineLabProposal> Proposal { get; set; } = new List<LineLabProposal>();
    }

    /// <summary>How far a Готовый строй may be from the line of the commander (23 §6.6, row 11), in tenths of a point.</summary>
    public sealed class LineLabFormationCorridor
    {
        /// <summary>A pair «scene, строй» (the mean of the sides that can take it) is better than the commander by this at most.</summary>
        public int Better { get; set; }

        /// <summary>A fence, not a goal: one side alone is better by this at most (23 §4.1 п. 3: the enemy never answers the строй of the player).</summary>
        public int SideBetter { get; set; }

        /// <summary>The строй by default is worse by this at most.</summary>
        public int DefaultWorse { get; set; }

        /// <summary>Any other — by this at most.</summary>
        public int OtherWorse { get; set; }

        /// <summary>The lowest difference allowed to a строй.</summary>
        public int Floor(LineRules rules, LineFormationDef formation)
            => -((formation ?? throw new ArgumentNullException(nameof(formation))).Index == (rules ?? throw new ArgumentNullException(nameof(rules))).FormationDefault ? DefaultWorse : OtherWorse);
    }

    /// <summary>Numbers of a Приём proposed by the calibration: the report plays the scenes with them too.</summary>
    public sealed class LineLabProposal
    {
        /// <summary>Index of the Приём in the rules.</summary>
        public int Card { get; set; }

        /// <summary>Дух at once.</summary>
        public int MoraleNow { get; set; }

        /// <summary>Дух for a won roll.</summary>
        public int MoraleOnWin { get; set; }
    }

    /// <summary>What Приёмы the sides of a lab battle hold.</summary>
    public enum LineLabHand
    {
        /// <summary>Dealt from the deck, as in the game.</summary>
        Dealt = 0,

        /// <summary>The three Приёмы of the model (22 §9.2).</summary>
        Model = 1,

        /// <summary>Dealt from the deck, with the proposed numbers of the Приёмы.</summary>
        Proposed = 2,
    }

    /// <summary>
    /// The calibration of the line (22 §9.4): scenes of the table 22 §9.3 played by the real rules and commanders. It is read by
    /// the report <c>mk-sim battle-lab</c> and by the tests, never by the game.
    /// </summary>
    public static class LineLab
    {
        /// <summary>Chance of the attacker in tenths of a percent. <paramref name="hand"/> says what Приёмы the sides hold.</summary>
        public static int PerMille(LineRules rules, LineLabScene scene, int battles, ulong seed, LineLabHand hand = LineLabHand.Dealt)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (scene is null)
            {
                throw new ArgumentNullException(nameof(scene));
            }

            // The rules are changed for the time of the count only; the lab always works on tables of its own.
            var was = new int[rules.Ground.Works.Count];
            for (int i = 0; i < was.Length; i++)
            {
                was[i] = rules.Ground.Works[i].Place;
            }

            int cards = rules.Cards.Count;
            int placeCap = rules.Ground.PlaceCap;
            bool modelHand = hand == LineLabHand.Model;
            var kept = new List<LineLabProposal>();
            try
            {
                for (int i = 0; hand == LineLabHand.Proposed && i < scene.Proposal.Count; i++)
                {
                    LineLabProposal p = scene.Proposal[i];
                    LineCardDef card = rules.Cards[p.Card];
                    kept.Add(new LineLabProposal { Card = p.Card, MoraleNow = card.MoraleNow, MoraleOnWin = card.MoraleOnWin });
                    card.MoraleNow = p.MoraleNow;
                    card.MoraleOnWin = p.MoraleOnWin;
                }

                // The cap of «Место» would cut a rejected value of the table back to the one of the rules.
                rules.Ground.PlaceCap = Math.Max(placeCap, scene.WorksPlace);
                for (int i = 0; modelHand && i < scene.ModelHand.Count; i++)
                {
                    scene.ModelHand[i].Index = cards + i;
                    rules.Cards.Add(scene.ModelHand[i]);
                }

                for (int c = 0; c < scene.Start.Columns && scene.WorksPlace >= 0; c++)
                {
                    if (scene.Start.Works[c] != LineField.NoWork)
                    {
                        rules.Ground.Works[scene.Start.Works[c]].Place = scene.WorksPlace;
                    }
                }

                return Count(rules, scene, battles, seed, modelHand ? cards : -1);
            }
            finally
            {
                for (int i = 0; i < was.Length; i++)
                {
                    rules.Ground.Works[i].Place = was[i];
                }

                rules.Ground.PlaceCap = placeCap;
                for (int i = 0; i < kept.Count; i++)
                {
                    rules.Cards[kept[i].Card].MoraleNow = kept[i].MoraleNow;
                    rules.Cards[kept[i].Card].MoraleOnWin = kept[i].MoraleOnWin;
                }

                rules.Cards.RemoveRange(cards, rules.Cards.Count - cards);
            }
        }

        /// <summary>
        /// Plays one battle of a scene; returns the final state. <paramref name="hand"/> — index in the rules of the first Приём both
        /// sides hold (to the last of the rules); −1 — the hands are dealt.
        /// </summary>
        public static LineState Play(LineRules rules, LineLabScene scene, LineState placed, ulong seed, int battle, int hand = -1)
        {
            if (scene is null)
            {
                throw new ArgumentNullException(nameof(scene));
            }

            DiceKey key = DiceKey.Sandbox(seed, (ulong)battle);

            // The dice of the players at random: a stream of their own, apart from the dice of the battle.
            Rng rng = DiceKey.Sandbox(seed ^ ulong.MaxValue, (ulong)battle).For(0, 0);
            LineState s = (placed ?? throw new ArgumentNullException(nameof(placed))).Clone();
            for (int side = 0; side < 2; side++)
            {
                if (scene.Line[side] == LineLabMode.Random)
                {
                    RandomLine(rules, s, side, ref rng);
                }
            }

            s = LineRound.Deal(rules, s, key);
            for (int slot = 0; hand >= 0 && slot < LineState.HandSlots; slot++)
            {
                s.Hand[0][slot] = s.Hand[1][slot] = hand + slot < rules.Cards.Count ? hand + slot : -1;
            }

            var dice = new LineDice(key);
            while (!s.Decided)
            {
                LineOrder a = Order(rules, s, LineState.Attacker, scene.Orders[LineState.Attacker], key, ref rng);
                LineOrder d = Order(rules, s, LineState.Defender, scene.Orders[LineState.Defender], key, ref rng);
                LineRound.Apply(rules, s, a, d, dice);
            }

            return s;
        }

        /// <summary>The lines of the scene before the random ones: both commanders, then the last look of the defence.</summary>
        public static LineState Place(LineRules rules, LineLabScene scene)
        {
            LineState s = LinePolicy.Deploy(rules, (scene ?? throw new ArgumentNullException(nameof(scene))).Start);
            if (scene.Line[LineState.Defender] == LineLabMode.Last)
            {
                LinePolicy.Arrange(rules, s, LineState.Defender);
            }

            return s;
        }

        /// <summary>
        /// Battles won by <paramref name="side"/> out of <paramref name="battles"/> (23 §6.6, «Как мерить строку 11»): both
        /// commanders set their lines, then <paramref name="side"/> stands by <paramref name="formation"/> (null — stays as the
        /// commander put it); the enemy does not answer again; the commanders give the Наказы. The same seed gives every строй
        /// the same dice.
        /// </summary>
        public static int WonBy(LineRules rules, LineLabScene scene, LineFormationDef? formation, int side, int battles, ulong seed)
        {
            LineState placed = Place(rules, scene);
            if (formation != null)
            {
                LineFormations.Lay(rules, formation, placed, side);
            }

            return WonFrom(rules, scene, placed, side, battles, seed);
        }

        /// <summary>
        /// «Совет воеводы» on the lines of a scene (23 §4.1 п. 4): <paramref name="side"/> stands by the строй by default, as the
        /// table opens, and the commander of the player looks at the enemy who stands already.
        /// </summary>
        public static LineState Advised(LineRules rules, LineLabScene scene, int side)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            LineState placed = Place(rules, scene);
            LineFormations.Lay(rules, rules.Formations[rules.FormationDefault], placed, side);
            return LinePolicy.Advise(rules, placed, side);
        }

        /// <summary>Battles won by <paramref name="side"/> out of <paramref name="battles"/> from the lines given; the same seed — the same dice.</summary>
        public static int WonFrom(LineRules rules, LineLabScene scene, LineState placed, int side, int battles, ulong seed)
        {
            int won = 0;
            for (int i = 0; i < battles; i++)
            {
                won += Play(rules, scene, placed, seed, i).Winner == side ? 1 : 0;
            }

            return won;
        }

        private static int Count(LineRules rules, LineLabScene scene, int battles, ulong seed, int hand)
        {
            if (scene.Exact)
            {
                return LineOdds.Chance(rules, scene.Start).PerMille;
            }

            LineState placed = Place(rules, scene);
            long won = 0;
            for (int i = 0; i < battles; i++)
            {
                won += Play(rules, scene, placed, seed, i, hand).Winner == LineState.Attacker ? 1 : 0;
            }

            return (int)(((won * 1000) + (battles / 2)) / battles);
        }

        private static LineOrder Order(LineRules rules, LineState s, int side, LineLabMode mode, in DiceKey key, ref Rng rng)
        {
            if (mode == LineLabMode.None)
            {
                return LineOrder.None;
            }

            if (mode != LineLabMode.Random)
            {
                return LinePolicy.Choose(rules, s, side, key);
            }

            var orders = new List<LineOrder>(32);
            LinePolicy.Orders(rules, s, side, orders);
            return orders[rng.NextInt(orders.Count)];
        }

        // A shuffled deck: one card to the Запас when there are many, one to every column, the others anywhere.
        private static void RandomLine(LineRules rules, LineState s, int side, ref Rng rng)
        {
            byte[] col = s.Col[side];
            var order = new int[col.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = rng.NextInt(i + 1);
                int t = order[i];
                order[i] = order[j];
                order[j] = t;
            }

            int first = order.Length >= rules.CommanderReserveMinCards ? 1 : 0;
            for (int i = 0; i < order.Length; i++)
            {
                int n = i - first;
                col[order[i]] = n < 0 ? LineState.ReserveCol : (byte)(n < s.Columns ? n : rng.NextInt(s.Columns));
            }
        }
    }
}

namespace MK.Sim.Balance
{
    /// <summary>Loader of the lab scenes <c>balance/tests/battle_lab.yaml</c>.</summary>
    public static partial class BalanceLoader
    {
        /// <summary>File name of the lab scenes in the directory <c>tests</c> of the balance.</summary>
        public const string BattleLabFile = "battle_lab.yaml";

        /// <summary>Loads the lab scenes of a balance directory.</summary>
        public static List<LineLabScene> LoadBattleLab(string balanceDirectory, LineRules rules, UnitCatalog catalog)
        {
            if (rules is null || catalog is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : nameof(catalog));
            }

            Map root = Root(File.ReadAllText(Path.Combine(balanceDirectory, "tests", BattleLabFile)), BattleLabFile);
            if (root.Str("schema") != "mk.balance.battle_lab/1")
            {
                throw root.Error("schema", "expected 'mk.balance.battle_lab/1'");
            }

            root.Str("status");
            var modelHand = new List<LineCardDef>();
            foreach (Map c in root.List("model_hand"))
            {
                modelHand.Add(ParseLineCard(c, rules));
            }

            var proposal = new List<LineLabProposal>();
            foreach (Map c in root.List("proposal"))
            {
                int card = rules.CardIndex(c.Str("card"));
                proposal.Add(card < 0 ? throw c.Error("card", "unknown card") : new LineLabProposal
                {
                    Card = card,
                    MoraleNow = c.Has("morale_now") ? c.Int("morale_now", 0, 10) : rules.Cards[card].MoraleNow,
                    MoraleOnWin = c.Has("morale_on_win") ? c.Int("morale_on_win", 0, 10) : rules.Cards[card].MoraleOnWin,
                });
                c.Done();
            }

            Map fc = root.Sub("formations_corridor");
            var corridor = new LineLabFormationCorridor { Better = fc.Int("better", 0, 1000), DefaultWorse = fc.Int("default_worse", 0, 1000), OtherWorse = fc.Int("other_worse", 0, 1000), SideBetter = fc.Int("side_better", 0, 1000) };
            fc.Done();
            Map decks = root.Sub("decks");
            var names = new List<string>();
            var cards = new List<LineCard[]>();
            foreach (string name in decks.Keys())
            {
                var deck = new List<LineCard>();
                foreach (Map c in decks.List(name))
                {
                    AddCards(c, rules, catalog, c.Has("count") ? c.Int("count", 1, 12) : 1, deck);
                }

                names.Add(name);
                cards.Add(deck.ToArray());
            }

            decks.Done();
            var scenes = new List<LineLabScene>();
            foreach (Map m in root.List("scenes"))
            {
                var s = new LineLabScene
                {
                    Id = m.Str("id"),
                    Row = m.Int("row", 1, 99),
                    NameRu = m.Str("name_ru"),
                    ModelHand = modelHand,
                    Proposal = proposal,
                    HasModel = m.Has("model_pm"),
                    Base = m.Has("base") ? m.Str("base") : string.Empty,
                    WorksPlace = m.Has("works_place") ? m.Int("works_place", 0, 10) : -1,
                    Corridor = corridor,
                    Formations = m.Has("formations") && m.Int("formations", 0, 1) == 1,
                };
                string how = m.Str("how");
                s.Exact = how == "exact" || (how == "play" ? false : throw m.Error("how", "expected exact or play"));
                if (s.HasModel)
                {
                    s.ModelPerMille = m.Int("model_pm", -1000, 1000);
                }

                if (s.Base.Length > 0 && !scenes.Exists(x => x.Id == s.Base))
                {
                    throw m.Error("base", "scene '" + s.Base + "' must stand above");
                }

                LabModes(m, "line", s.Line);
                LabModes(m, "orders", s.Orders);
                int[] morale = m.Ints("morale", 1, 20);
                LineCard[] a = Deck(m, "attacker", names, cards);
                LineCard[] d = Deck(m, "defender", names, cards);
                if (morale.Length != 2 || (s.Exact && (a.Length != LineRules.MaxColumns || d.Length != LineRules.MaxColumns)))
                {
                    throw m.Error("morale", "expected two numbers, and three cards on a side for how: exact");
                }

                string[] tileIds = m.Has("tiles") ? Exactly(m, "tiles", LineRules.MaxColumns) : new[] { "field", "field", "field" };
                string[] workIds = m.Has("works") ? Exactly(m, "works", LineRules.MaxColumns) : new[] { "none", "none", "none" };
                var tiles = new byte[LineRules.MaxColumns];
                var works = new byte[LineRules.MaxColumns];
                for (int c = 0; c < tiles.Length; c++)
                {
                    int tile = rules.Ground.TileIndex(tileIds[c]);
                    int work = workIds[c] == "none" ? LineField.NoWork : rules.Ground.WorkIndex(workIds[c]);
                    if (tile < 0 || work < 0)
                    {
                        throw m.Error("tiles", "unknown tile or work in column " + c);
                    }

                    tiles[c] = (byte)tile;
                    works[c] = (byte)work;
                }

                s.Start = LineState.Create(LineRules.MaxColumns, tiles, works, LineFieldFlags.WorksHelp, LabSide(a), LabSide(d), LabLine(a.Length), LabLine(d.Length), morale[0], morale[1]);
                scenes.Add(s);
                m.Done();
            }

            root.Done();
            return scenes;
        }

        private static LineSide LabSide(LineCard[] cards)
        {
            var side = new LineSide { NameRu = "лаборатория", Cards = cards, Martial = 10 };
            side.Bishop = Array.Exists(cards, c => c.KindId == "u.church");
            return side;
        }

        private static byte[] LabLine(int count)
        {
            var line = new byte[count];
            for (int i = 0; i < count; i++)
            {
                line[i] = (byte)(i % LineRules.MaxColumns);
            }

            return line;
        }

        private static LineCard[] Deck(Map m, string key, List<string> names, List<LineCard[]> cards)
        {
            string name = m.Str(key);
            int i = names.IndexOf(name);
            return i >= 0 ? cards[i] : throw m.Error(key, "unknown deck '" + name + "'");
        }

        private static void LabModes(Map m, string key, LineLabMode[] into)
        {
            if (!m.Has(key))
            {
                return;
            }

            string[] v = Exactly(m, key, 2);
            for (int i = 0; i < 2; i++)
            {
                into[i] = v[i] == "commander" ? LineLabMode.Commander : v[i] == "random" ? LineLabMode.Random : v[i] == "none" ? LineLabMode.None
                    : v[i] == "last" ? LineLabMode.Last : throw m.Error(key, "unknown mode '" + v[i] + "'");
            }
        }
    }
}
