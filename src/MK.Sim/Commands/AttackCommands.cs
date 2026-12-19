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
    /// A card of a battle phase (16 §2.5, command 40): the id of a card of the author's hand, <c>retreat</c> (melee only) or
    /// <c>auto</c> (the rest of the battle is fought without cards).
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
