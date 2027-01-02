using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Sim.Commands
{
    /// <summary>«Поднять фирд края» (16 §2.3, command 37): the levy of a county and its neighbours against raiders, without a war.</summary>
    public sealed class RaiseLocalLevyCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public RaiseLocalLevyCommand(CharacterId author, CountyId county)
            : base(author)
        {
            County = county;
        }

        /// <summary>The county.</summary>
        public CountyId County { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.RaiseLocalLevy;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckLocalLevy(world, Author, County);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).RaiseLocalLevy(world, Author, County);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("county", WarCommandChecks.H(County.Packed)));
        }
    }

    /// <summary>
    /// Answer to an offer made to the author (16 §2.4, command 38): the silver asked by raiders («Войско просит серебра») or
    /// the peace offered by the Great Army; <c>from</c> is the author of the offer, <c>war</c> its war (none for raiders).
    /// </summary>
    public sealed class RespondPeaceCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public RespondPeaceCommand(CharacterId author, CharacterId from, WarId war, bool accept)
            : base(author)
        {
            From = from;
            War = war;
            Accept = accept;
        }

        /// <summary>The author of the offer.</summary>
        public CharacterId From { get; }

        /// <summary>The war of the offer (none for a raid).</summary>
        public WarId War { get; }

        /// <summary>Accept or refuse.</summary>
        public bool Accept { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.RespondPeace;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            if (r != null)
            {
                return r;
            }

            int i = WarExt.OfferIndex(world, From, Author);
            if (i >= 0 && world.Wars.Ext.Attack.Offers[i].War != War)
            {
                return "the offer is about another war";
            }

            return WarExt.Of(world, balance, rules).CheckRespond(world, Author, From, Accept);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).Respond(world, Author, From, Accept);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("from", WarCommandChecks.H(From.Packed)));
            args.Add(new KeyValuePair<string, string>("war", WarCommandChecks.H(War.Packed)));
            args.Add(new KeyValuePair<string, string>("accept", Accept ? "1" : "0"));
        }
    }

    /// <summary>«Перекрыть реку» (16 §2.2.3, command 39): an army bars a reach at a bridge or a burh, or lifts the block.</summary>
    public sealed class BlockRiverCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public BlockRiverCommand(CharacterId author, ArmyId army, bool on)
            : base(author)
        {
            Army = army;
            On = on;
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>Set (true) or lift (false) the block.</summary>
        public bool On { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.BlockRiver;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckBlock(world, Author, Army, On);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).SetBlock(world, Author, Army, On);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            args.Add(new KeyValuePair<string, string>("on", On ? "1" : "0"));
        }
    }

    /// <summary>
    /// The old card of a battle phase (16 §2.5, command 40). It is still parsed for the journals of old saves; in a battle of
    /// the line (22 §11.2) any form of it equals <c>battle_order {order: auto}</c> and <c>retreat</c> is «Отступить».
    /// </summary>
    public sealed class BattleCardCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public BattleCardCommand(CharacterId author, int battle, int phase, string card)
            : base(author)
        {
            Battle = battle;
            Phase = phase;
            Card = card ?? throw new ArgumentNullException(nameof(card));
        }

        /// <summary>The battle id.</summary>
        public int Battle { get; }

        /// <summary>The phase (0 «Сшибка», 1 «Сеча», 2 «Погоня»).</summary>
        public int Phase { get; }

        /// <summary>Card id, <c>retreat</c> or <c>auto</c>.</summary>
        public string Card { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.BattleCard;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckCard(world, Author, Battle, Phase, Card);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).PlayCard(world, Author, Battle, Phase, Card);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("battle", Battle.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("phase", Phase.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("card", Card));
        }
    }

    /// <summary>
    /// The line of the author's side before a battle on the table (22 §4.2, §11.2, command 65): every card of the side in a
    /// column or in the Запас, or <c>auto</c> — as the commander set it. Journal: <c>battle=412 auto=0 cols=7003,7004|7001|7000
    /// reserve=7005</c> (an empty list is <c>-</c>).
    /// </summary>
    public sealed class BattleDeployCommand : Command
    {
        private static readonly int[] NoIds = Array.Empty<int>();

        /// <summary>Creates the command: <paramref name="cols"/> are the unit ids of each column, left to right.</summary>
        public BattleDeployCommand(CharacterId author, int battle, IReadOnlyList<IReadOnlyList<int>> cols, IReadOnlyList<int> reserve, bool remember = false)
            : base(author)
        {
            Remember = remember;
            Battle = battle;
            Cols = cols ?? throw new ArgumentNullException(nameof(cols));
            Reserve = reserve ?? throw new ArgumentNullException(nameof(reserve));
        }

        /// <summary>Creates «Как поставил воевода».</summary>
        public BattleDeployCommand(CharacterId author, int battle, bool remember = false)
            : base(author)
        {
            Remember = remember;
            Battle = battle;
            Auto = true;
            Cols = Array.Empty<IReadOnlyList<int>>();
            Reserve = NoIds;
        }

        /// <summary>Creates the line of a Готовый строй (23 §7.2): <paramref name="formation"/> is its id.</summary>
        public BattleDeployCommand(CharacterId author, int battle, string formation, bool remember = false)
            : base(author)
        {
            Remember = remember;
            Battle = battle;
            Formation = formation ?? throw new ArgumentNullException(nameof(formation));
            Cols = Array.Empty<IReadOnlyList<int>>();
            Reserve = NoIds;
        }

        /// <summary>The battle id.</summary>
        public int Battle { get; }

        /// <summary>Id of a Готовый строй; empty — the line is given by the cards (or by the commander).</summary>
        public string Formation { get; } = string.Empty;

        /// <summary>«Запомнить строй»: the line taken becomes the строй of the author's armies on this side (23 §4.1 п. 5).</summary>
        public bool Remember { get; }

        /// <summary>The line of the commander is taken: «Поставить так» of his advice.</summary>
        public bool Auto { get; }

        /// <summary>Unit ids of the columns.</summary>
        public IReadOnlyList<IReadOnlyList<int>> Cols { get; }

        /// <summary>Unit ids of the Запас.</summary>
        public IReadOnlyList<int> Reserve { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.BattleDeploy;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckDeploy(world, this);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).ApplyDeploy(world, this);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("battle", Battle.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("auto", Auto ? "1" : "0"));
            if (Formation.Length > 0)
            {
                args.Add(new KeyValuePair<string, string>("formation", Formation));
            }
            else if (!Auto)
            {
                WriteLine(args, Cols, Reserve);
            }

            // An old journal has no such argument: a line that is not remembered is written as before.
            if (Remember)
            {
                args.Add(new KeyValuePair<string, string>("remember", "1"));
            }
        }

        /// <summary>A line of cards in the journal: <c>cols=7003,7004|7001|7000 reserve=7005</c>.</summary>
        internal static void WriteLine(List<KeyValuePair<string, string>> args, IReadOnlyList<IReadOnlyList<int>> cols, IReadOnlyList<int> reserve)
        {
            var sb = new System.Text.StringBuilder();
            for (int c = 0; c < cols.Count; c++)
            {
                sb.Append(c > 0 ? "|" : string.Empty).Append(Ids(cols[c]));
            }

            args.Add(new KeyValuePair<string, string>("cols", sb.Length == 0 ? "-" : sb.ToString()));
            args.Add(new KeyValuePair<string, string>("reserve", Ids(reserve)));
        }

        /// <summary>Parses the columns written by <see cref="WriteLine"/>.</summary>
        internal static List<IReadOnlyList<int>> ParseCols(string text, string line)
        {
            var cols = new List<IReadOnlyList<int>>();
            foreach (string part in text.Split('|'))
            {
                cols.Add(ParseIds(part, line));
            }

            return cols;
        }

        private static string Ids(IReadOnlyList<int> ids)
        {
            if (ids.Count == 0)
            {
                return "-";
            }

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                sb.Append(i > 0 ? "," : string.Empty).Append(ids[i].ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>Parses a list of unit ids of the journal (<c>7003,7004</c>; <c>-</c> — empty).</summary>
        internal static int[] ParseIds(string text, string line)
        {
            if (text == "-" || text.Length == 0)
            {
                return NoIds;
            }

            string[] parts = text.Split(',');
            var ids = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out ids[i]))
                {
                    throw new FormatException("Bad unit id '" + parts[i] + "' in: " + line);
                }
            }

            return ids;
        }
    }

    /// <summary>
    /// The Наказ of a round of a battle on the table (22 §4.7, §11.2, command 66): <c>none</c>, <c>press</c>, <c>brace</c>,
    /// <c>unit</c> (a card of the Запас into a column), <c>card</c> (a Приём of the hand), <c>auto</c> (the commander
    /// chooses) or <c>retreat</c>. The round is played on its day; «Отступить» ends the battle at once.
    /// </summary>
    public sealed class BattleOrderCommand : Command
    {
        /// <summary>Creates the command; <paramref name="col"/> −1, <paramref name="unit"/> 0 and an empty <paramref name="card"/> when the order has none.</summary>
        public BattleOrderCommand(CharacterId author, int battle, int round, string order, int col = -1, int unit = 0, string? card = null)
            : base(author)
        {
            Battle = battle;
            Round = round;
            Order = order ?? throw new ArgumentNullException(nameof(order));
            Col = col;
            Unit = unit;
            Card = card ?? string.Empty;
        }

        /// <summary>The battle id.</summary>
        public int Battle { get; }

        /// <summary>The round: 0 Сшибка, 1 Сеча, 2 Перелом.</summary>
        public int Round { get; }

        /// <summary>The kind of the order.</summary>
        public string Order { get; }

        /// <summary>The column (−1 — none).</summary>
        public int Col { get; }

        /// <summary>Id of the unit card that comes from the Запас (0 — none).</summary>
        public int Unit { get; }

        /// <summary>Id of the Приём (empty — none).</summary>
        public string Card { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.BattleOrder;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckOrder(world, Author, Battle, Round, Order, Col, Unit, Card, out _);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).ApplyOrder(world, Author, Battle, Round, Order, Col, Unit, Card);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("battle", Battle.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("round", Round.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("order", Order));
            args.Add(new KeyValuePair<string, string>("col", Col < 0 ? "-" : Col.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("unit", Unit <= 0 ? "-" : Unit.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("card", Card.Length == 0 ? "-" : Card));
        }
    }

    /// <summary>
    /// The battle step of the player (22 §8.2, §11.2, command 71; a setting, hashed): which rules of the table are open,
    /// 0…4. A battle keeps the step it began with.
    /// </summary>
    public sealed class SetBattleStepCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetBattleStepCommand(CharacterId author, int step)
            : base(author)
        {
            Step = step;
        }

        /// <summary>The step.</summary>
        public int Step { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetBattleStep;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            if (r != null)
            {
                return r;
            }

            return Step >= 0 && Step <= LineWorld.RulesOf(rules).FullStep ? null : "unknown battle step";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            world.Wars.Ext.Attack.BattleStep = (byte)Step;
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("step", Step.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>«Автобой» (16 §2.5, command 41): the author's battles are fought at once, without the cards (a setting, hashed).</summary>
    public sealed class SetAutoBattleCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetAutoBattleCommand(CharacterId author, bool on)
            : base(author)
        {
            On = on;
        }

        /// <summary>Autobattle on.</summary>
        public bool On { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetAutoBattle;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance) => WarCommandChecks.Ruler(world, balance, Author, out _);

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            // 19 §5.1: the old setting of the old journals — on → «Никогда», off → «Все мои».
            world.Wars.Ext.Attack.SetCardMode(Author, On ? "never" : "all");
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("on", On ? "1" : "0"));
        }
    }

    /// <summary>«Карты в бою» (19 §5.1, command 62): which of the author's battles are played on the table (a setting, hashed).</summary>
    public sealed class SetCardBattlesCommand : Command
    {
        /// <summary>Creates the command; <paramref name="mode"/> is <c>big</c>, <c>all</c> or <c>never</c>.</summary>
        public SetCardBattlesCommand(CharacterId author, string mode)
            : base(author)
        {
            Mode = mode ?? string.Empty;
        }

        /// <summary>The mode.</summary>
        public string Mode { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetCardBattles;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (Mode != "big" && Mode != "all" && Mode != "never")
            {
                return "unknown mode";
            }

            return WarCommandChecks.Ruler(world, balance, Author, out _);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            world.Wars.Ext.Attack.SetCardMode(Author, Mode);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("mode", Mode));
        }
    }

    /// <summary>The fate of a prisoner (16 §2.5.3, command 42): ransom, keep, release or exchange.</summary>
    public sealed class PrisonerDecisionCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public PrisonerDecisionCommand(CharacterId author, CharacterId prisoner, PrisonerAction action)
            : base(author)
        {
            Prisoner = prisoner;
            Action = action;
        }

        /// <summary>The prisoner.</summary>
        public CharacterId Prisoner { get; }

        /// <summary>The decision.</summary>
        public PrisonerAction Action { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.PrisonerDecision;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckPrisoner(world, Author, Prisoner, Action);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).DecidePrisoner(world, Author, Prisoner, Action);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("character", WarCommandChecks.H(Prisoner.Packed)));
            args.Add(new KeyValuePair<string, string>("action", Action.ToString()));
        }
    }

    /// <summary>The intent of an own raid (16 §2.2.2, command 44), before its pillage begins.</summary>
    public sealed class SetRaidIntentCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetRaidIntentCommand(CharacterId author, ArmyId army, RaidIntent intent)
            : base(author)
        {
            Army = army;
            Intent = intent;
        }

        /// <summary>The raid army.</summary>
        public ArmyId Army { get; }

        /// <summary>The intent.</summary>
        public RaidIntent Intent { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetRaidIntent;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out _) ?? WarCommandChecks.OwnArmy(world, Author, Army);
            if (r != null)
            {
                return r;
            }

            int i = world.Wars.Ext.RaidIndex(Army);
            if (i < 0)
            {
                return "not a raid army";
            }

            return world.Wars.Ext.Raids[i].Phase == RaidPhase.Out ? null : "the raid is already pillaging or going home";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.RaidIndex(Army);
            RaidRow r = world.Wars.Ext.Raids[i];
            r.Intent = Intent;
            world.Wars.Ext.Raids[i] = r;
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            args.Add(new KeyValuePair<string, string>("intent", Intent.ToString()));
        }
    }

    /// <summary>Decoding of the attack commands (16 §2.9).</summary>
    internal static class AttackCommandCodec
    {
        private static bool B(Dictionary<string, string> args, string key, string line)
        {
            ulong v = WarCommandChecks.U(args, key, line);
            return v <= 1 ? v == 1 : throw new FormatException("Bad flag '" + key + "' in: " + line);
        }

        private static string S(Dictionary<string, string> args, string key, string line)
            => args.TryGetValue(key, out string? v) && v.Length > 0 ? v : throw new FormatException("Missing argument '" + key + "' in: " + line);

        private static bool Dash(Dictionary<string, string> args, string key) => !args.TryGetValue(key, out string? v) || v == "-" || v.Length == 0;

        public static Command? Decode(CharacterId author, string type, Dictionary<string, string> args, string line)
        {
            switch (type)
            {
                case nameof(CommandType.RaiseLocalLevy):
                    return new RaiseLocalLevyCommand(author, CountyId.FromPacked(WarCommandChecks.U(args, "county", line)));
                case nameof(CommandType.RespondPeace):
                    return new RespondPeaceCommand(author, CharacterId.FromPacked(WarCommandChecks.U(args, "from", line)), WarId.FromPacked(WarCommandChecks.U(args, "war", line)), B(args, "accept", line));
                case nameof(CommandType.BlockRiver):
                    return new BlockRiverCommand(author, ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)), B(args, "on", line));
                case nameof(CommandType.BattleCard):
                    return new BattleCardCommand(author, (int)WarCommandChecks.U(args, "battle", line), (int)WarCommandChecks.U(args, "phase", line), S(args, "card", line));
                case nameof(CommandType.BattleDeploy):
                {
                    int battle = (int)WarCommandChecks.U(args, "battle", line);
                    bool remember = args.ContainsKey("remember") && B(args, "remember", line);
                    return B(args, "auto", line) ? new BattleDeployCommand(author, battle, remember)
                        : args.TryGetValue("formation", out string? formation) ? new BattleDeployCommand(author, battle, formation, remember)
                        : new BattleDeployCommand(author, battle, BattleDeployCommand.ParseCols(S(args, "cols", line), line), BattleDeployCommand.ParseIds(S(args, "reserve", line), line), remember);
                }

                case nameof(CommandType.SetArray):
                {
                    ArmyId army = ArmyId.FromPacked(WarCommandChecks.U(args, "army", line));
                    return args.TryGetValue("formation", out string? formation) ? new SetArrayCommand(author, army, formation)
                        : new SetArrayCommand(author, army, BattleDeployCommand.ParseCols(S(args, "cols", line), line), BattleDeployCommand.ParseIds(S(args, "reserve", line), line));
                }

                case nameof(CommandType.BattleOrder):
                    return new BattleOrderCommand(
                        author,
                        (int)WarCommandChecks.U(args, "battle", line),
                        (int)WarCommandChecks.U(args, "round", line),
                        S(args, "order", line),
                        Dash(args, "col") ? -1 : (int)WarCommandChecks.U(args, "col", line),
                        Dash(args, "unit") ? 0 : (int)WarCommandChecks.U(args, "unit", line),
                        Dash(args, "card") ? string.Empty : S(args, "card", line));
                case nameof(CommandType.SetBattleStep):
                    return new SetBattleStepCommand(author, (int)WarCommandChecks.U(args, "step", line));
                case nameof(CommandType.SetAutoBattle):
                    return new SetAutoBattleCommand(author, B(args, "on", line));
                case nameof(CommandType.SetCardBattles):
                    return new SetCardBattlesCommand(author, S(args, "mode", line));
                case nameof(CommandType.PrisonerDecision):
                    return new PrisonerDecisionCommand(author, CharacterId.FromPacked(WarCommandChecks.U(args, "character", line)), WarCommandChecks.E<PrisonerAction>(args, "action", line));
                case nameof(CommandType.SetRaidIntent):
                    return new SetRaidIntentCommand(author, ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)), WarCommandChecks.E<RaidIntent>(args, "intent", line));
                default:
                    return null;
            }
        }
    }
}
