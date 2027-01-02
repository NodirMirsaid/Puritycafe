using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;

namespace MK.Sim.Commands
{
    /// <summary>Command type tag (stable: it is written to journals).</summary>
    public enum CommandType : byte
    {
        /// <summary>Change the realm's vassal contract (Ряд, 05 §11.2).</summary>
        SetTaxLevel = 1,

        /// <summary>Grant a title to a vassal or courtier (05 §11.3).</summary>
        GrantTitle = 2,

        /// <summary><see cref="DeclareWarCommand"/> (05 §15.5). War commands start at 20.</summary>
        DeclareWar = 20,

        /// <summary><see cref="RaiseArmyCommand"/> (05 §14.1).</summary>
        RaiseArmy = 21,

        /// <summary><see cref="MoveArmyCommand"/> (05 §14.5).</summary>
        MoveArmy = 22,

        /// <summary><see cref="SiegeDecisionCommand"/> (05 §14.7).</summary>
        SiegeDecision = 23,

        /// <summary><see cref="OfferPeaceCommand"/> (05 §14.8).</summary>
        OfferPeace = 24,

        /// <summary><see cref="DisbandArmyCommand"/> (05 §14.1).</summary>
        DisbandArmy = 25,

        /// <summary><see cref="PrepareClaimCommand"/> (05 §15.4).</summary>
        PrepareClaim = 26,

        /// <summary><see cref="ProposeAllianceCommand"/> (05 §15.3).</summary>
        ProposeAlliance = 27,

        /// <summary><see cref="HireMercenaryCommand"/> (05 §14.9).</summary>
        HireMercenary = 28,

        /// <summary><see cref="StartRaidCommand"/> (05 §14.9).</summary>
        StartRaid = 29,

        /// <summary><see cref="PayDanegeldCommand"/> (11 §7.4).</summary>
        PayDanegeld = 30,

        /// <summary><see cref="StartConstructionCommand"/> (16 §1.6).</summary>
        StartConstruction = 31,

        /// <summary><see cref="CancelConstructionCommand"/> (16 §1.6.2).</summary>
        CancelConstruction = 32,

        /// <summary><see cref="FoundHoldingCommand"/> (16 §1.3.3).</summary>
        FoundHolding = 33,

        /// <summary><see cref="SetBurhHidesCommand"/> (16 §1.4.1.1).</summary>
        SetBurhHides = 34,

        /// <summary><see cref="PlanConstructionCommand"/> (16 §1.7).</summary>
        PlanConstruction = 35,

        /// <summary><see cref="SetBuildAutomationCommand"/> (16 §1.9).</summary>
        SetBuildAutomation = 36,

        /// <summary><see cref="AppointCouncilCommand"/> (17 §8).</summary>
        AppointCouncil = 46,

        /// <summary><see cref="SetCouncilTaskCommand"/> (17 §8).</summary>
        SetCouncilTask = 47,
        /// <summary><see cref="RaiseLocalLevyCommand"/> (16 §2.3).</summary>
        RaiseLocalLevy = 37,

        /// <summary><see cref="RespondPeaceCommand"/> (16 §2.4).</summary>
        RespondPeace = 38,

        /// <summary><see cref="BlockRiverCommand"/> (16 §2.2.3).</summary>
        BlockRiver = 39,

        /// <summary><see cref="BattleCardCommand"/> (16 §2.5).</summary>
        BattleCard = 40,

        /// <summary><see cref="SetAutoBattleCommand"/> (16 §2.5).</summary>
        SetAutoBattle = 41,

        /// <summary><see cref="PrisonerDecisionCommand"/> (16 §2.5.3).</summary>
        PrisonerDecision = 42,

        /// <summary><see cref="SetRaidIntentCommand"/> (16 §2.2.2).</summary>
        SetRaidIntent = 44,
        /// <summary><see cref="MarryCommand"/> «Женить» (17 §6.1).</summary>
        Marry = 45,

        /// <summary><see cref="ChooseEventOptionCommand"/> «Выбрать вариант Вести» (17 §6.1).</summary>
        ChooseEventOption = 48,

        /// <summary>Choose a «Зарок» (doc 18 §14.6).</summary>
        ChooseVow = 49,

        /// <summary>Abandon the «Зарок».</summary>
        AbandonVow = 50,

        /// <summary>A personal action (§6).</summary>
        Interact = 51,

        /// <summary>Start a scheme (§7).</summary>
        StartScheme = 52,

        /// <summary>Midpoint decision of a scheme.</summary>
        SchemeDecision = 53,

        /// <summary>Decision about a known secret.</summary>
        SecretDecision = 54,

        /// <summary>Set a child's guardian (§9.2).</summary>
        SetGuardian = 55,

        /// <summary>Set a child's education focus.</summary>
        SetEducationFocus = 56,

        /// <summary>Use a «Узда» or «Услуга» (§7.4).</summary>
        UseHook = 57,

        /// <summary><see cref="AssignCommanderCommand"/> (19 §10.6).</summary>
        AssignCommander = 43,

        /// <summary><see cref="AssignNobleCommand"/> (19 §10.6).</summary>
        AssignNoble = 58,

        /// <summary><see cref="MergeArmiesCommand"/> (19 §10.6).</summary>
        MergeArmies = 59,

        /// <summary><see cref="SplitArmyCommand"/> (19 §10.6).</summary>
        SplitArmy = 60,

        /// <summary><see cref="MusterHouseholdCommand"/> (19 §10.6).</summary>
        MusterHousehold = 61,

        /// <summary><see cref="SetCardBattlesCommand"/> (19 §5.1): «Карты в бою» big | all | never.</summary>
        SetCardBattles = 62,

        /// <summary><see cref="SetCountyTenureCommand"/> (20 §3.4): «Взять в удел» / «Поставить элдормена».</summary>
        SetCountyTenure = 63,

        /// <summary><see cref="ClaimDeedCommand"/> (21 «Завязка» §4): «Забрать награду» of a done deed.</summary>
        ClaimDeed = 64,

        /// <summary><see cref="BattleDeployCommand"/> (22 §11.2): the line of the player before a battle on the table.</summary>
        BattleDeploy = 65,

        /// <summary><see cref="BattleOrderCommand"/> (22 §11.2): the Наказ of a round.</summary>
        BattleOrder = 66,

        /// <summary><see cref="SetBattleStepCommand"/> (22 §11.2): the battle step 0…4.</summary>
        SetBattleStep = 71,

        /// <summary>«Малая работа» (22 §11.2, 24 §4.3): orders a ditch, stakes or an abatis in a county, or cancels the one under way.</summary>
        FieldWork = 67,

        /// <summary><see cref="SetArrayCommand"/> (23 §7.2): the строй of an army outside a battle.</summary>
        SetArray = 72,
    }

    /// <summary>Outcome of a command.</summary>
    public enum CommandStatus : byte
    {
        /// <summary>Validated and applied.</summary>
        Applied = 0,

        /// <summary>Rejected by validation; the world is unchanged.</summary>
        Rejected = 1,
    }

    /// <summary>
    /// Immutable record of intent (07 §4.2, §4.5): type, arguments, author, execution date and sequence
    /// number. Every state change requested by a player, the AI or a bot goes through a command: it is
    /// validated against the world on its execution day (the target may have died) and then applied.
    /// Commands are ordered by (execution date, author, sequence) and journaled, so a journal replays to the
    /// same world hash.
    /// </summary>
    public abstract class Command
    {
        /// <summary>Creates a command.</summary>
        protected Command(CharacterId author)
        {
            Author = author;
        }

        /// <summary>Who issued the command.</summary>
        public CharacterId Author { get; }

        /// <summary>Execution day (assigned by <see cref="Simulation.Submit"/>: the next day).</summary>
        public GameDate ExecuteOn { get; internal set; }

        /// <summary>Global submission sequence number (assigned by <see cref="Simulation.Submit"/>).</summary>
        public long Seq { get; internal set; }

        /// <summary>Type tag.</summary>
        public abstract CommandType Type { get; }

        /// <summary>Returns null when the command can be applied, otherwise the rejection reason (English, for logs).</summary>
        public abstract string? Validate(World world, BalanceTables balance);

        /// <summary>Applies a validated command.</summary>
        public abstract void Apply(World world, BalanceTables balance);

        /// <summary>Arguments as <c>key=value</c> pairs in a fixed order (journal encoding).</summary>
        protected abstract void WriteArgs(List<KeyValuePair<string, string>> args);

        /// <summary>
        /// One-line journal encoding:
        /// <c>&lt;date&gt; &lt;seq&gt; &lt;author&gt; &lt;Type&gt; key=value ...</c> (handles as packed decimal).
        /// </summary>
        public string Encode()
        {
            var args = new List<KeyValuePair<string, string>>();
            WriteArgs(args);
            var sb = new StringBuilder();
            sb.Append(ExecuteOn.ToString()).Append(' ')
              .Append(Seq.ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(Author.Packed.ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(Type.ToString());
            foreach (KeyValuePair<string, string> a in args)
            {
                sb.Append(' ').Append(a.Key).Append('=').Append(a.Value);
            }

            return sb.ToString();
        }

        /// <summary>Parses a line produced by <see cref="Encode"/>.</summary>
        public static Command Decode(string line)
        {
            if (line is null)
            {
                throw new ArgumentNullException(nameof(line));
            }

            string[] parts = line.Trim().Split(' ');
            if (parts.Length < 4)
            {
                throw new FormatException("Command line too short: " + line);
            }

            GameDate date = GameDate.Parse(parts[0]);
            long seq = long.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture);
            var author = CharacterId.FromPacked(ulong.Parse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture));
            var args = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 4; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0)
                {
                    throw new FormatException("Bad argument '" + parts[i] + "' in: " + line);
                }

                args[parts[i].Substring(0, eq)] = parts[i].Substring(eq + 1);
            }

            Command cmd;
            switch (parts[3])
            {
                case nameof(CommandType.SetTaxLevel):
                    cmd = new SetTaxLevelCommand(author, ParseEnum<State.VassalContract>(Arg(args, "level", line)));
                    break;
                case nameof(CommandType.GrantTitle):
                    cmd = new GrantTitleCommand(
                        author,
                        TitleId.FromPacked(ParseULong(Arg(args, "title", line))),
                        CharacterId.FromPacked(ParseULong(Arg(args, "recipient", line))));
                    break;
                case nameof(CommandType.SetCountyTenure):
                    cmd = new SetCountyTenureCommand(
                        author,
                        CountyId.FromPacked(ParseULong(Arg(args, "county", line))),
                        ParseEnum<State.CountyTenure>(Arg(args, "tenure", line)));
                    break;
                case nameof(CommandType.ClaimDeed):
                    cmd = new ClaimDeedCommand(author, Arg(args, "deed", line));
                    break;
                default:
                    cmd = WarCommandCodec.Decode(author, parts[3], args, line)
                        ?? WorksCommandCodec.Decode(author, parts[3], args, line)
                        ?? LifeCommandCodec.Decode(author, parts[3], args, line)
                        ?? MK.Sim.Roleplay.RoleplayCommandCodec.Decode(author, parts[3], args, line)
                        ?? throw new FormatException("Unknown command type '" + parts[3] + "'");
                    break;
            }

            cmd.ExecuteOn = date;
            cmd.Seq = seq;
            return cmd;
        }

        /// <summary>Total order used by the command phase: execution date, author, sequence.</summary>
        public static int CompareOrder(Command a, Command b)
        {
            if (a is null || b is null)
            {
                throw new ArgumentNullException(a is null ? nameof(a) : nameof(b));
            }

            int c = a.ExecuteOn.CompareTo(b.ExecuteOn);
            if (c != 0)
            {
                return c;
            }

            c = a.Author.CompareTo(b.Author);
            return c != 0 ? c : a.Seq.CompareTo(b.Seq);
        }

        /// <summary>Formats a handle for <see cref="WriteArgs"/>.</summary>
        protected static string H(ulong packed) => packed.ToString(CultureInfo.InvariantCulture);

        private static string Arg(Dictionary<string, string> args, string key, string line)
            => args.TryGetValue(key, out string? v) ? v : throw new FormatException("Missing argument '" + key + "' in: " + line);

        private static ulong ParseULong(string s) => ulong.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture);

        private static T ParseEnum<T>(string s)
            where T : struct
            => Enum.TryParse(s, false, out T v) && Enum.IsDefined(typeof(T), v) ? v : throw new FormatException("Bad value '" + s + "' for " + typeof(T).Name);
    }

    /// <summary>One journal record: the command and how it ended.</summary>
    public sealed class JournalEntry
    {
        /// <summary>Creates a record.</summary>
        public JournalEntry(Command command, CommandStatus status, string? reason)
        {
            Command = command;
            Status = status;
            Reason = reason;
        }

        /// <summary>The command.</summary>
        public Command Command { get; }

        /// <summary>Outcome.</summary>
        public CommandStatus Status { get; }

        /// <summary>Rejection reason, null when applied.</summary>
        public string? Reason { get; }
    }

    /// <summary>
    /// Journal of executed commands in execution order (07 §4.5, SIM-06). The text form is one
    /// <see cref="Command.Encode"/> line per command; outcomes are not stored because replay recomputes them.
    /// </summary>
    public sealed class CommandJournal
    {
        private readonly List<JournalEntry> _entries = new List<JournalEntry>();

        /// <summary>Entries in execution order.</summary>
        public IReadOnlyList<JournalEntry> Entries => _entries;

        /// <summary>Appends an entry.</summary>
        public void Add(JournalEntry entry) => _entries.Add(entry ?? throw new ArgumentNullException(nameof(entry)));

        /// <summary>Text form: one encoded command per line.</summary>
        public string ToText()
        {
            var sb = new StringBuilder();
            foreach (JournalEntry e in _entries)
            {
                sb.Append(e.Command.Encode()).Append('\n');
            }

            return sb.ToString();
        }

        /// <summary>Parses the text form back into commands (with their execution dates and sequence numbers).</summary>
        public static List<Command> Parse(string text)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            var list = new List<Command>();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length > 0 && line[0] != '#')
                {
                    list.Add(Command.Decode(line));
                }
            }

            return list;
        }
    }
}
