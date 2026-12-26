using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Events;
using MK.Sim.Life;

namespace MK.Sim.Commands
{
    /// <summary>
    /// «Женить» (command 45, 17 §6.1): the author marries <see cref="A"/> and <see cref="B"/>, one of whom is under the author's
    /// authority. Refusals: <c>NotAdult</c>, <c>AlreadyMarried</c>, <c>Kin</c>, <c>Refused</c> (the other side's consent by opinion,
    /// the forecast of the «Сваха» sheet), plus <c>NotOwner</c> and <c>Invalid</c>.
    /// </summary>
    public sealed class MarryCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public MarryCommand(CharacterId author, CharacterId a, CharacterId b)
            : base(author)
        {
            A = a;
            B = b;
        }

        /// <summary>First of the couple.</summary>
        public CharacterId A { get; }

        /// <summary>Second of the couple.</summary>
        public CharacterId B { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.Marry;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            MarriageForecast f = MarriageRules.Forecast(world, balance, Author, A, B);
            if (f.Blocker != null)
            {
                return f.Blocker + ": " + (f.BlockerRu ?? string.Empty);
            }

            return f.Accepts ? null : "Refused: consent " + f.Score.ToString(CultureInfo.InvariantCulture) + " < " + f.Threshold.ToString(CultureInfo.InvariantCulture);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => MarriageRules.Wed(world, balance, Author, A, B);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("a", H(A.Packed)));
            args.Add(new KeyValuePair<string, string>("b", H(B.Packed)));
        }
    }

    /// <summary>
    /// «Выбрать вариант Вести» (command 48, 17 §6.1): applies option <see cref="Option"/> of the open «Весть» <see cref="Instance"/>.
    /// Refusals: <c>Expired</c> (no such open «Весть»: answered or closed), <c>NotOwner</c>, <c>BadOption</c>.
    /// </summary>
    public sealed class ChooseEventOptionCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public ChooseEventOptionCommand(CharacterId author, int instance, int option)
            : base(author)
        {
            Instance = instance;
            Option = option;
        }

        /// <summary>Instance number (<see cref="EventInstance.Id"/>).</summary>
        public int Instance { get; }

        /// <summary>Option index (0-based).</summary>
        public int Option { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.ChooseEventOption;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Events.IndexOf(Instance);
            if (i < 0)
            {
                return "Expired: no open event " + Instance.ToString(CultureInfo.InvariantCulture);
            }

            EventInstance inst = world.Events.Active[i];
            if (inst.Owner != Author)
            {
                return "NotOwner: the event belongs to another character";
            }

            EventDef? d = world.EventCatalog.Find(inst.Def);
            if (d == null || Option < 0 || Option >= d.Options.Count)
            {
                return "BadOption: no option " + Option.ToString(CultureInfo.InvariantCulture);
            }

            if (!MK.Sim.Roleplay.ActCost.IsOpen(world, Author, d.Options[Option]))
            {
                return "rp.locked: the option belongs to another nature";
            }

            return null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            EventEngine.Resolve(world, balance, world.Events.IndexOf(Instance), Option, false);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("event", Instance.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("option", Option.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>Journal decoding of the life commands (45, 48).</summary>
    internal static class LifeCommandCodec
    {
        public static Command? Decode(CharacterId author, string type, Dictionary<string, string> args, string line)
        {
            switch (type)
            {
                case nameof(CommandType.Marry):
                    return new MarryCommand(author, CharacterId.FromPacked(ULong(args, "a", line)), CharacterId.FromPacked(ULong(args, "b", line)));
                case nameof(CommandType.ChooseEventOption):
                    return new ChooseEventOptionCommand(author, Int(args, "event", line), Int(args, "option", line));
                default:
                    return null;
            }
        }

        private static string Arg(Dictionary<string, string> args, string key, string line)
            => args.TryGetValue(key, out string? v) ? v : throw new FormatException("Missing argument '" + key + "' in: " + line);

        private static ulong ULong(Dictionary<string, string> args, string key, string line)
            => ulong.Parse(Arg(args, key, line), NumberStyles.None, CultureInfo.InvariantCulture);

        private static int Int(Dictionary<string, string> args, string key, string line)
            => int.Parse(Arg(args, key, line), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }
}
