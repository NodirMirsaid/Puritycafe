using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.War;

namespace MK.Sim.Commands
{
    /// <summary>«Подготовить притязание» (05 §15.4): starts pressing a weak claim on a title.</summary>
    public sealed class PrepareClaimCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public PrepareClaimCommand(CharacterId author, TitleId title)
            : base(author)
        {
            Title = title;
        }

        /// <summary>The title.</summary>
        public TitleId Title { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.PrepareClaim;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckPrepareClaim(world, Author, Title);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).PrepareClaim(world, Author, Title);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("title", WarCommandChecks.H(Title.Packed)));
        }
    }

    /// <summary>«Заключить союз» (05 §15.3): a treaty alliance with an independent ruler.</summary>
    public sealed class ProposeAllianceCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public ProposeAllianceCommand(CharacterId author, CharacterId partner)
            : base(author)
        {
            Partner = partner;
        }

        /// <summary>The partner.</summary>
        public CharacterId Partner { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.ProposeAlliance;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckAlliance(world, Author, Partner);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).Ally(world, Author, Partner);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("partner", WarCommandChecks.H(Partner.Packed)));
        }
    }

    /// <summary>«Нанять дружину» (05 §14.9): hires a free company of the market for the war.</summary>
    public sealed class HireMercenaryCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public HireMercenaryCommand(CharacterId author, int company)
            : base(author)
        {
            Company = company;
        }

        /// <summary>Company index on the market.</summary>
        public int Company { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.HireMercenary;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckHire(world, Author, Company);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).Hire(world, Author, Company);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("company", Company.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>«В поход за добычей» (05 §14.9): sends a raid army to a foreign county.</summary>
    public sealed class StartRaidCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public StartRaidCommand(CharacterId author, CountyId target)
            : base(author)
        {
            Target = target;
        }

        /// <summary>The target county.</summary>
        public CountyId Target { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.StartRaid;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckRaid(world, Author, Target);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).StartRaid(world, Author, Target);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("county", WarCommandChecks.H(Target.Packed)));
        }
    }

    /// <summary>«Откупиться» (11 §7.4): pays the danegeld to a raider whose raid is aimed at the realm.</summary>
    public sealed class PayDanegeldCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public PayDanegeldCommand(CharacterId author, CharacterId raider)
            : base(author)
        {
            Raider = raider;
        }

        /// <summary>The raider.</summary>
        public CharacterId Raider { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.PayDanegeld;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarExt.Of(world, balance, rules).CheckDanegeld(world, Author, Raider);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => WarExt.Of(world, balance, balance.War!).PayDanegeld(world, Author, Raider);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("raider", WarCommandChecks.H(Raider.Packed)));
        }
    }

    /// <summary>Decoding of the war-ext commands.</summary>
    internal static class WarExtCommandCodec
    {
        public static Command? Decode(CharacterId author, string type, Dictionary<string, string> args, string line)
        {
            switch (type)
            {
                case nameof(CommandType.PrepareClaim):
                    return new PrepareClaimCommand(author, TitleId.FromPacked(WarCommandChecks.U(args, "title", line)));
                case nameof(CommandType.ProposeAlliance):
                    return new ProposeAllianceCommand(author, CharacterId.FromPacked(WarCommandChecks.U(args, "partner", line)));
                case nameof(CommandType.HireMercenary):
                    return new HireMercenaryCommand(author, (int)WarCommandChecks.U(args, "company", line));
                case nameof(CommandType.StartRaid):
                    return new StartRaidCommand(author, CountyId.FromPacked(WarCommandChecks.U(args, "county", line)));
                case nameof(CommandType.PayDanegeld):
                    return new PayDanegeldCommand(author, CharacterId.FromPacked(WarCommandChecks.U(args, "raider", line)));
                default:
                    return AttackCommandCodec.Decode(author, type, args, line);
            }
        }
    }
}
