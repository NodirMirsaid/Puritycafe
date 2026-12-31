using System;
using System.Collections.Generic;
using System.IO;
using MK.Core.Entities;
using MK.Sim.War;

namespace MK.Sim.War
{
    /// <summary>A line of the breakdown of the Дух at the start (19 §5.3): a name and a number.</summary>
    public sealed class LineMoralePart
    {
        /// <summary>Name («Свой край»).</summary>
        public string Ru { get; set; } = string.Empty;

        /// <summary>The number.</summary>
        public int Value { get; set; }
    }

    /// <summary>A picture of the opening of a tale: what is shown before the battle.</summary>
    public sealed class LineTaleScene
    {
        /// <summary>Key of the picture.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>Title.</summary>
        public string TitleRu { get; set; } = string.Empty;

        /// <summary>Text.</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>The line of the source (may be empty).</summary>
        public string SourceRu { get; set; } = string.Empty;
    }

    /// <summary>A side of a tale: its cards and the words the table calls it by.</summary>
    public sealed class LineTaleSide
    {
        /// <summary>The side of the battle: name, cards, martial of the commander.</summary>
        public LineSide Side { get; set; } = new LineSide();

        /// <summary>Short name of the enemy at the start of a line («Даны»).</summary>
        public string ShortRu { get; set; } = string.Empty;

        /// <summary>The same as the one who is pushed («данов»).</summary>
        public string WhomRu { get; set; } = string.Empty;

        /// <summary>Index of the card the commander stands with; −1 — nobody is named.</summary>
        public int LeadCard { get; set; } = -1;

        /// <summary>Content ids of the leaders of the cards, parallel to the cards; empty — nobody or a man without a record.</summary>
        public string[] LeaderIds { get; set; } = Array.Empty<string>();

        /// <summary>Cards that start in the Запас by the tale (only a tale with a line of its own).</summary>
        public bool[] Reserve { get; set; } = Array.Empty<bool>();

        /// <summary>Pluses and minuses of the Дух.</summary>
        public List<LineMoralePart> MoraleParts { get; } = new List<LineMoralePart>();

        /// <summary>Дух at the start.</summary>
        public int Morale { get; set; }

        /// <summary>Why the tale starts this side with a Дух of its own (22 §4.9, the exception); empty — the common rule.</summary>
        public string MoraleOwnRu { get; set; } = string.Empty;

        /// <summary>The pluses or the minuses are more than count.</summary>
        public bool MoraleCapped { get; set; }
    }

    /// <summary>A sandbox battle written in <c>content/&lt;pack&gt;/tales.yaml</c> (22 §8.1): a tale of history or a trial battle.</summary>
    public sealed class LineTale
    {
        /// <summary>Id (<c>winchester_860</c>, <c>trial</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Id of the battle in the key of the dice and in the answer of the host.</summary>
        public int DiceId { get; set; }

        /// <summary>Title.</summary>
        public string TitleRu { get; set; } = string.Empty;

        /// <summary>The title for the narrow head of the table («Проба боя»); the full title when the tale has none.</summary>
        public string TitleShortRu { get; set; } = string.Empty;

        /// <summary>When («860 год»).</summary>
        public string DateRu { get; set; } = string.Empty;

        /// <summary>County.</summary>
        public string County { get; set; } = string.Empty;

        /// <summary>Name of the place.</summary>
        public string PlaceRu { get; set; } = string.Empty;

        /// <summary>Key of the picture (may be empty).</summary>
        public string Plate { get; set; } = string.Empty;

        /// <summary>What happens before the battle.</summary>
        public string TextRu { get; set; } = string.Empty;

        /// <summary>What really happened, shown after the battle (empty — the battle is invented).</summary>
        public string HistoryRu { get; set; } = string.Empty;

        /// <summary>The words of a won battle.</summary>
        public string WonRu { get; set; } = string.Empty;

        /// <summary>The words of a lost battle.</summary>
        public string LostRu { get; set; } = string.Empty;

        /// <summary>One line of advice per round (may be empty).</summary>
        public string[] HintsRu { get; } = { string.Empty, string.Empty, string.Empty };

        /// <summary>Per round: the advice when the player's Запас is empty; an empty line — the common one of the round.</summary>
        public string[] HintsSpentRu { get; } = { string.Empty, string.Empty, string.Empty };

        /// <summary>The pictures before the battle (may be none).</summary>
        public List<LineTaleScene> Scenes { get; } = new List<LineTaleScene>();

        /// <summary>Battle step (22 §8.2).</summary>
        public int Step { get; set; }

        /// <summary>Columns: 1 or 3.</summary>
        public int Columns { get; set; } = LineRules.MaxColumns;

        /// <summary>Tiles, left to right (one for a battle of one column).</summary>
        public byte[] Tiles { get; set; } = Array.Empty<byte>();

        /// <summary>Works on the tiles.</summary>
        public byte[] Works { get; set; } = Array.Empty<byte>();

        /// <summary>The player's side.</summary>
        public int Player { get; set; } = LineState.Defender;

        /// <summary>True when the cards stand as the tale writes them; false — both commanders place them.</summary>
        public bool OwnLine { get; set; }

        /// <summary>The attacker and the defender.</summary>
        public LineTaleSide[] Sides { get; } = { new LineTaleSide(), new LineTaleSide() };

        /// <summary>Source keys of <c>content/sources.yaml</c> of the claims, in file order.</summary>
        public List<string> Sources { get; } = new List<string>();

        /// <summary>Review state (<c>ai_draft</c>).</summary>
        public string ReviewState { get; set; } = string.Empty;
    }

    /// <summary>Where a sandbox battle stands.</summary>
    public enum LineSandboxPhase
    {
        /// <summary>The player may move his cards.</summary>
        Deploy = 0,

        /// <summary>The round waits for the player's Наказ.</summary>
        Order = 1,

        /// <summary>The battle is over.</summary>
        Done = 2,
    }

    /// <summary>
    /// A battle of the sandbox (22 §17 package 1): a tale, a seed and the player's choices — nothing else. It has no world, so
    /// it cannot touch one: no hash, no journal, no save. Its dice come from the stream <see cref="Dice.StreamSandbox"/>, so
    /// the same tale, seed and choices always give the same battle.
    /// </summary>
    public sealed class LineSandbox
    {
        private readonly DiceKey _key;
        private readonly byte[] _auto;

        /// <summary>Opens a battle: the lines of both commanders, and the first round when the player does not place his cards himself.</summary>
        public LineSandbox(LineRules rules, LineTale tale, ulong seed)
        {
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            Tale = tale ?? throw new ArgumentNullException(nameof(tale));
            Seed = seed;
            _key = DiceKey.Sandbox(seed, (ulong)tale.DiceId);
            State = Start(rules, tale);
            _auto = (byte[])State.Col[tale.Player].Clone();
            if (tale.Step >= rules.DeployStep && !tale.OwnLine)
            {
                Phase = LineSandboxPhase.Deploy;
            }
            else
            {
                Begin();
            }
        }

        /// <summary>Rules.</summary>
        public LineRules Rules { get; }

        /// <summary>The tale.</summary>
        public LineTale Tale { get; }

        /// <summary>Seed of the dice.</summary>
        public ulong Seed { get; }

        /// <summary>The player's side.</summary>
        public int Player => Tale.Player;

        /// <summary>The state now.</summary>
        public LineState State { get; private set; }

        /// <summary>Phase.</summary>
        public LineSandboxPhase Phase { get; private set; }

        /// <summary>The rounds played, with the lines of the Надбавки.</summary>
        public List<LineRoundRecord> Records { get; } = new List<LineRoundRecord>();

        /// <summary>The line of the player's commander: a column or <see cref="LineState.ReserveCol"/> per card.</summary>
        public IReadOnlyList<byte> CommanderLine => _auto;

        /// <summary>The state before the first round: the sides of the tale in their lines (22 §4.2 п. 2). No dice.</summary>
        public static LineState Start(LineRules rules, LineTale tale)
        {
            if (tale is null)
            {
                throw new ArgumentNullException(nameof(tale));
            }

            LineTaleSide a = tale.Sides[LineState.Attacker];
            LineTaleSide d = tale.Sides[LineState.Defender];
            LineState s = LineState.Create(tale.Columns, tale.Tiles, tale.Works, LineFieldFlags.WorksHelp, a.Side, d.Side,
                new byte[a.Side.Cards.Length], new byte[d.Side.Cards.Length], a.Morale, d.Morale);
            if (!tale.OwnLine)
            {
                return LinePolicy.Deploy(rules, s);
            }

            for (int side = 0; side < 2; side++)
            {
                int next = 0;
                for (int i = 0; i < s.Col[side].Length; i++)
                {
                    s.Col[side][i] = tale.Sides[side].Reserve[i] ? LineState.ReserveCol : (byte)(next++ % tale.Columns);
                }
            }

            return s;
        }

        /// <summary>
        /// The state with the player's cards placed as <paramref name="cols"/> says (a column or <see cref="LineState.ReserveCol"/>
        /// per card) against the enemy line that already stands: the preview of the placing. The battle is not changed.
        /// </summary>
        public LineState Placed(IReadOnlyList<byte> cols, out LineDeployRefusal refusal)
        {
            if (cols is null)
            {
                throw new ArgumentNullException(nameof(cols));
            }

            LineState s = State.Clone();
            byte[] mine = s.Col[Player];
            if (cols.Count != mine.Length)
            {
                refusal = LineDeployRefusal.NoColumn;
                return State;
            }

            for (int i = 0; i < mine.Length; i++)
            {
                mine[i] = cols[i];
            }

            refusal = LineRound.CheckDeploy(Rules, s, Player);
            return refusal == LineDeployRefusal.None ? s : State;
        }

        /// <summary>Takes the player's line and opens the Сшибка. False — the battle does not wait for a line, or the line cannot stand.</summary>
        public bool Deploy(IReadOnlyList<byte> cols, out LineDeployRefusal refusal)
        {
            refusal = LineDeployRefusal.None;
            if (Phase != LineSandboxPhase.Deploy)
            {
                return false;
            }

            LineState s = Placed(cols, out refusal);
            if (refusal != LineDeployRefusal.None)
            {
                return false;
            }

            State = s;
            Begin();
            return true;
        }

        /// <summary>Checks a Наказ of the player for this round: the rules of the round and the battle step.</summary>
        public LineRefusal Check(in LineOrder order)
        {
            if (Phase == LineSandboxPhase.Done)
            {
                return LineRefusal.BattleOver;
            }

            return !Rules.Opens(Tale.Step, order.Kind) ? LineRefusal.NotInRelease : LineRound.Check(Rules, State, Player, order);
        }

        /// <summary>
        /// Plays the round with the player's Наказ. The enemy's is chosen from the state before it, so it does not depend on the
        /// player's (22 §4.3 п. 1).
        /// </summary>
        public LineRefusal Give(in LineOrder order)
        {
            LineRefusal refusal = Check(order);
            if (refusal != LineRefusal.None || Phase != LineSandboxPhase.Order)
            {
                return refusal == LineRefusal.None ? LineRefusal.TooEarly : refusal;
            }

            int foe = 1 - Player;
            LineOrder theirs = LinePolicy.Choose(Rules, State, foe, _key, false, Tale.Step);
            var record = new LineRoundRecord { WithParts = true };
            State = LineRound.Play(Rules, State, Player == LineState.Attacker ? order : theirs, Player == LineState.Attacker ? theirs : order, new LineDice(_key), record);
            Records.Add(record);
            if (State.Decided)
            {
                Phase = LineSandboxPhase.Done;
            }

            return LineRefusal.None;
        }

        /// <summary>The Наказ the player's commander would give now (22 §5.2: his own commander always takes the best).</summary>
        public LineOrder Advice() => LinePolicy.Choose(Rules, State, Player, _key, true, Tale.Step);

        /// <summary>True when our commander sees the enemy's Запас: «Весть» (22 §4.2 п. 4).</summary>
        public bool SeesReserve => State.Sides[Player].Martial >= State.Sides[1 - Player].Martial + Rules.ScoutingMartialEdge;

        private void Begin()
        {
            State = LineBattle.DealAt(Rules, State, _key, Tale.Step);
            Phase = LineSandboxPhase.Order;
        }
    }
}

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>content/&lt;pack&gt;/tales.yaml</c> (22 §8.1, §17): strict, as the balance files.</summary>
    public static partial class BalanceLoader
    {
        /// <summary>File name of the tales of a pack.</summary>
        public const string TalesFile = "tales.yaml";

        /// <summary>Loads the tales of a pack directory; an empty list when the pack has no such file.</summary>
        public static List<LineTale> LoadTales(string packDirectory, LineRules rules, UnitCatalog catalog)
        {
            string path = Path.Combine(packDirectory, TalesFile);
            if (!File.Exists(path))
            {
                return new List<LineTale>();
            }

            return ParseTales(File.ReadAllText(path), TalesFile, rules, catalog, LoadFields(packDirectory, (rules ?? throw new ArgumentNullException(nameof(rules))).Ground));
        }

        /// <summary>Parses the text of <c>tales.yaml</c>; the kinds are resolved in <paramref name="catalog"/>, the fields in <paramref name="fields"/>.</summary>
        public static List<LineTale> ParseTales(string yaml, string file, LineRules rules, UnitCatalog catalog, LineFields fields)
        {
            if (rules is null || catalog is null || fields is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : catalog is null ? nameof(catalog) : nameof(fields));
            }

            Map root = Root(yaml, file);
            if (root.Str("schema") != "mk.content.tales/1")
            {
                throw root.Error("schema", "expected 'mk.content.tales/1'");
            }

            var tales = new List<LineTale>();
            foreach (Map m in root.List("tales"))
            {
                LineTale t = Tale(m, rules, catalog, fields);
                if (tales.Exists(x => x.Id == t.Id || x.DiceId == t.DiceId))
                {
                    throw m.Error("id", "duplicate id or dice_id of tale '" + t.Id + "'");
                }

                tales.Add(t);
            }

            root.Done();
            return tales;
        }

        private static LineTale Tale(Map m, LineRules rules, UnitCatalog catalog, LineFields fields)
        {
            var t = new LineTale
            {
                Id = m.Str("id"),
                DiceId = m.Int("dice_id", 1, 1000000),
                TitleRu = m.Str("title_ru"),
                TitleShortRu = m.Str(m.Has("title_short_ru") ? "title_short_ru" : "title_ru"),
                DateRu = m.Str("date_ru"),
                County = m.Str("county"),
                PlaceRu = m.Str("place_ru"),
                Plate = m.Has("plate") ? m.Str("plate") : string.Empty,
                TextRu = m.Str("text_ru"),
                HistoryRu = m.Has("history_ru") ? m.Str("history_ru") : string.Empty,
                WonRu = m.Str("won_ru"),
                LostRu = m.Str("lost_ru"),
                Step = m.Int("step", 0, rules.FullStep),
                Columns = m.Int("columns", 1, LineRules.MaxColumns),
                OwnLine = m.Has("own_line") && m.Bool("own_line"),
            };
            if (t.Columns != 1 && t.Columns != LineRules.MaxColumns)
            {
                throw m.Error("columns", "expected 1 or " + LineRules.MaxColumns);
            }

            string player = m.Str("player");
            t.Player = player == "attacker" ? LineState.Attacker : player == "defender" ? LineState.Defender : throw m.Error("player", "expected attacker or defender");
            if (m.Has("hints_ru"))
            {
                Exactly(m, "hints_ru", LineRules.RoundCount).CopyTo(t.HintsRu, 0);
            }

            foreach (Map h in m.Has("hints_spent_ru") ? m.List("hints_spent_ru") : new List<Map>())
            {
                t.HintsSpentRu[h.Int("round", 1, LineRules.RoundCount) - 1] = h.Str("text_ru");
                h.Done();
            }

            foreach (Map p in m.Has("scenes") ? m.List("scenes") : new List<Map>())
            {
                t.Scenes.Add(new LineTaleScene { Art = p.Str("art"), TitleRu = p.Str("title_ru"), TextRu = p.Str("text_ru"), SourceRu = p.Has("source_ru") ? p.Str("source_ru") : string.Empty });
                p.Done();
            }

            LineFieldRecord? field = fields.OfCounty(t.County);
            if (field == null)
            {
                throw m.Error("county", "no field of '" + t.County + "' in " + LineField.FieldsFile);
            }

            t.Tiles = new byte[t.Columns];
            t.Works = new byte[t.Columns];
            string[] works = m.Has("works") ? Exactly(m, "works", t.Columns) : Array.Empty<string>();
            for (int c = 0; c < t.Columns; c++)
            {
                t.Tiles[c] = (byte)field.Tiles[t.Columns == 1 ? 1 : c];
                t.Works[c] = LineField.NoWork;
            }

            for (int c = 0; c < works.Length; c++)
            {
                if (works[c] == "none")
                {
                    continue;
                }

                int w = rules.Ground.WorkIndex(works[c]);
                if (w < 0 || LineField.CheckWork(rules.Ground, t.Tiles, t.Works, w, c) != LineWorkRefusal.None)
                {
                    throw m.Error("works", "work '" + works[c] + "' cannot stand on column " + c);
                }

                t.Works[c] = (byte)w;
            }

            t.Sides[LineState.Attacker] = TaleSide(m.Sub("attacker"), rules, catalog, t);
            t.Sides[LineState.Defender] = TaleSide(m.Sub("defender"), rules, catalog, t);
            foreach (Map c in m.List("claims"))
            {
                c.Str("field");
                c.Str("value");
                string rel = c.Str("reliability");
                if (rel != "A" && rel != "B" && rel != "C")
                {
                    throw c.Error("reliability", "expected A, B or C");
                }

                foreach (Map src in c.List("sources"))
                {
                    string key = src.Str("src");
                    if (!key.StartsWith("src.", StringComparison.Ordinal))
                    {
                        throw src.Error("src", "expected a key of content/sources.yaml (src.…)");
                    }

                    src.Str("locus");
                    src.Done();
                    t.Sources.Add(key);
                }

                if (c.Has("note"))
                {
                    c.Str("note");
                }

                c.Done();
            }

            Map review = m.Sub("review");
            t.ReviewState = review.Str("state");
            review.Str("authored_by");
            review.Done();
            m.Done();
            return t;
        }

        private static LineTaleSide TaleSide(Map m, LineRules rules, UnitCatalog catalog, LineTale tale)
        {
            var s = new LineTaleSide { ShortRu = m.Str("short_ru"), WhomRu = m.Str("whom_ru") };
            var cards = new List<LineCard>();
            var leaders = new List<string>();
            var reserve = new List<bool>();
            foreach (Map c in m.List("cards"))
            {
                int n = c.Has("count") ? c.Int("count", 1, 12) : 1;
                bool held = c.Has("reserve") && c.Bool("reserve");
                if (held && !tale.OwnLine)
                {
                    throw c.Error("reserve", "only a tale with own_line: true places its cards itself");
                }

                string leader = c.Has("leader") ? c.Str("leader") : string.Empty;
                if (c.Has("commander") && c.Bool("commander"))
                {
                    s.LeadCard = cards.Count;
                }

                AddCards(c, rules, catalog, n, cards);
                while (leaders.Count < cards.Count)
                {
                    leaders.Add(leader);
                    reserve.Add(held);
                }
            }

            s.Side = new LineSide
            {
                NameRu = m.Str("name_ru"),
                Cards = cards.ToArray(),
                Martial = m.Int("martial", 0, 30),
                Bishop = m.Has("bishop") && m.Bool("bishop"),
            };
            s.LeaderIds = leaders.ToArray();
            s.Reserve = reserve.ToArray();
            if (reserve.FindAll(x => !x).Count < tale.Columns)
            {
                throw m.Error("cards", "every column needs a card");
            }

            int plus = 0;
            int minus = 0;
            foreach (Map p in m.List("morale"))
            {
                var part = new LineMoralePart { Ru = p.Str("ru"), Value = p.Int("v", -10, 10) };
                p.Done();
                plus += Math.Max(0, part.Value);
                minus += Math.Max(0, -part.Value);
                s.MoraleParts.Add(part);
            }

            s.Morale = LineBuild.MoraleStart(rules, plus, minus, out bool capped);
            s.MoraleCapped = capped;
            if (m.Has("morale_own"))
            {
                // A tale may start a side with a Дух of its own, beyond the bounds of 22 §4.9, and says why.
                Map own = m.Sub("morale_own");
                int value = own.Int("v", 1, LineOdds.MaxMorale);
                s.MoraleOwnRu = own.Str("ru");
                s.MoraleParts.Add(new LineMoralePart { Ru = s.MoraleOwnRu, Value = value - s.Morale });
                s.Morale = value;
                own.Done();
            }

            m.Done();
            return s;
        }

        // One row of a deck: a kind, its men, how many such cards, who leads them. «{n}» in the name is the number of the card.
        private static void AddCards(Map c, LineRules rules, UnitCatalog catalog, int count, List<LineCard> into)
        {
            string id = c.Str("kind");
            int kind = catalog.IndexOf(id);
            if (kind < 0)
            {
                throw c.Error("kind", "unknown kind '" + id + "'");
            }

            UnitKindDef def = catalog.Kinds[kind];
            int men = c.Int("men", 1, 100000);
            string name = c.Has("name_ru") ? c.Str("name_ru") : def.NameRu;
            int drill = c.Has("drill") ? c.Int("drill", 0, rules.DrillMax) : 0;
            int gear = c.Has("gear") ? c.Int("gear", 0, rules.GearMax) : 0;
            int skill = c.Has("skill") ? c.Int("skill", 0, 30) : 0;
            string leader = c.Has("leader_ru") ? c.Str("leader_ru") : string.Empty;
            bool ruler = c.Has("ruler") && c.Bool("ruler");
            c.Done();
            for (int n = 1; n <= count; n++)
            {
                LineCard card = LineBuild.Card(rules, def, into.Count, men, drill, gear, name.Replace("{n}", n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                card.LeaderSkill = skill;
                card.LeaderNameRu = leader;
                card.Ruler = ruler;
                into.Add(card);
            }
        }
    }
}
