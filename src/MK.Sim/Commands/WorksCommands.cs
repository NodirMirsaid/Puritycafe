using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.Works;

namespace MK.Sim.Commands
{

    /// <summary>«Строить» (16 §1.6): raises a building line in a domain holding by one level; pays the deposit.</summary>
    public sealed class StartConstructionCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public StartConstructionCommand(CharacterId author, HoldingId holding, int line)
            : base(author)
        {
            Holding = holding;
            Line = line;
        }

        /// <summary>Holding.</summary>
        public HoldingId Holding { get; }

        /// <summary>Line.</summary>
        public int Line { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.StartConstruction;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            return Construction.Reason(world, balance, Construction.CheckBuild(world, balance, Author, Holding, Line, out _), Holding, Line);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            Construction.CheckBuild(world, balance, Author, Holding, Line, out BuildQuote q);
            Construction.Start(world, balance, Author, Holding, Line, q);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("holding", H(Holding.Packed)));
            args.Add(new KeyValuePair<string, string>("line", Line.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>«Отменить стройку» (16 §1.6.2): cancels a project; half of the paid gold comes back.</summary>
    public sealed class CancelConstructionCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public CancelConstructionCommand(CharacterId author, HoldingId holding, int line)
            : base(author)
        {
            Holding = holding;
            Line = line;
        }

        /// <summary>Holding.</summary>
        public HoldingId Holding { get; }

        /// <summary>Line.</summary>
        public int Line { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.CancelConstruction;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            return Construction.Code(Construction.CheckCancel(world, Author, Construction.ProjectIdOf(world, Holding, Line), out _));
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            Construction.CheckCancel(world, Author, Construction.ProjectIdOf(world, Holding, Line), out int index);
            Construction.Cancel(world, balance, Author, index);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("holding", H(Holding.Packed)));
            args.Add(new KeyValuePair<string, string>("line", Line.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>«Основать владение» (16 §1.3.3): founds a holding on a free attested site of a domain county.</summary>
    public sealed class FoundHoldingCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public FoundHoldingCommand(CharacterId author, CountyId county, string place, HoldingKind kind)
            : base(author)
        {
            County = county;
            Place = place;
            Kind = kind;
        }

        /// <summary>County.</summary>
        public CountyId County { get; }

        /// <summary>Place.</summary>
        public string Place { get; }

        /// <summary>Kind.</summary>
        public HoldingKind Kind { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.FoundHolding;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            return Construction.Code(Construction.CheckFound(world, balance, Author, world.Sites.Find(County, Place, Kind), out _));
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            int site = world.Sites.Find(County, Place, Kind);
            Construction.CheckFound(world, balance, Author, site, out BuildQuote q);
            Construction.Found(world, balance, Author, site, q);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("county", H(County.Packed)));
            args.Add(new KeyValuePair<string, string>("place", Place));
            args.Add(new KeyValuePair<string, string>("type", Kind.ToString().ToLowerInvariant()));
        }
    }

    /// <summary>«Гайды на вал» (16 §1.4.1.1): hides assigned to a burh (0 … the listed hides).</summary>
    public sealed class SetBurhHidesCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetBurhHidesCommand(CharacterId author, HoldingId holding, int hides)
            : base(author)
        {
            Holding = holding;
            Hides = hides;
        }

        /// <summary>Holding.</summary>
        public HoldingId Holding { get; }

        /// <summary>Hides.</summary>
        public int Hides { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetBurhHides;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            return Construction.Code(Construction.CheckBurhHides(world, balance, Author, Holding, Hides));
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            world.Holdings.Get(Holding).BurhHides = (ushort)Hides;
            Fortifications.SyncCounty(world, balance, world.Holdings.Get(Holding).County);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("holding", H(Holding.Packed)));
            args.Add(new KeyValuePair<string, string>("hides", Hides.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>«В план» (16 §1.7): queues a construction that starts by itself once the queue and the deposit allow.</summary>
    public sealed class PlanConstructionCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public PlanConstructionCommand(CharacterId author, HoldingId holding, int line, bool remove)
            : base(author)
        {
            Holding = holding;
            Line = line;
            Remove = remove;
        }

        /// <summary>Holding.</summary>
        public HoldingId Holding { get; }

        /// <summary>Line.</summary>
        public int Line { get; }

        /// <summary>Remove.</summary>
        public bool Remove { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.PlanConstruction;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            return Remove ? (Construction.HasPlan(world, Author, Holding, Line) ? null : "NoSuchConstruction") : Construction.Code(Construction.CheckPlan(world, balance, Author, Holding, Line));
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (Remove)
            {
                Construction.RemovePlan(world, Author, Holding, Line);
            }
            else
            {
                Construction.Plan(world, Author, Holding, Line);
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("holding", H(Holding.Packed)));
            args.Add(new KeyValuePair<string, string>("line", Line.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("remove", (Remove ? "1" : "0")));
        }
    }

    /// <summary>«Доверить стройки» (16 §1.9): automation for the whole realm (county none) or one domain county.</summary>
    public sealed class SetBuildAutomationCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetBuildAutomationCommand(CharacterId author, CountyId county, bool on)
            : base(author)
        {
            County = county;
            On = on;
        }

        /// <summary>County.</summary>
        public CountyId County { get; }

        /// <summary>On.</summary>
        public bool On { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetBuildAutomation;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            if (County.IsNone)
            {
                return null;
            }

            if (!world.Counties.Contains(County))
            {
                return "BadTarget";
            }

            return Construction.CountyHolder(world, County) == Author && world.Counties.Get(County).Tenure == CountyTenure.Direct ? null : "NotOwner";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (County.IsNone)
            {
                world.Rulers.Get(Author).AutoBuild = On;
            }
            else
            {
                world.Counties.Get(County).AutoBuild = On;
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("county", H(County.Packed)));
            args.Add(new KeyValuePair<string, string>("on", (On ? "1" : "0")));
        }
    }

    /// <summary>«Назначить в Думу» (17 §8): puts a vassal, courtier or close kin on a council seat (member none: vacates it).</summary>
    public sealed class AppointCouncilCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public AppointCouncilCommand(CharacterId author, CouncilSeatKind seat, CharacterId member)
            : base(author)
        {
            Seat = seat;
            Member = member;
        }

        /// <summary>Seat.</summary>
        public CouncilSeatKind Seat { get; }

        /// <summary>Member.</summary>
        public CharacterId Member { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.AppointCouncil;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            if (Member.IsNone)
            {
                return null;
            }

            return Council.CheckMember(world, balance, Author, Member) != null || Council.SitsElsewhere(world.Rulers.Get(Author), Member, Seat) ? "NotEligible" : null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            ref RulerRow row = ref world.Rulers.Get(Author);
            CouncilSeat s = row.GetSeat(Seat);
            s.Member = Member;
            if (Member.IsNone)
            {
                s.Task = CouncilTask.None;
                s.Target = CountyId.None;
            }
            else if (s.Task == CouncilTask.None)
            {
                s.Task = Council.DefaultTask(Seat);
                s.Target = Council.NeedsCounty(s.Task) ? Council.DefaultTarget(world, balance, Author, s.Task) : CountyId.None;
            }

            row.SetSeat(Seat, s);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("seat", Seat.ToString()));
            args.Add(new KeyValuePair<string, string>("character", H(Member.Packed)));
        }
    }

    /// <summary>«Задача советника» (17 §8): sets the task of a seat (a county task needs a domain county).</summary>
    public sealed class SetCouncilTaskCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetCouncilTaskCommand(CharacterId author, CouncilSeatKind seat, CouncilTask task, CountyId county)
            : base(author)
        {
            Seat = seat;
            Task = task;
            County = county;
        }

        /// <summary>Seat.</summary>
        public CouncilSeatKind Seat { get; }

        /// <summary>Task.</summary>
        public CouncilTask Task { get; }

        /// <summary>County.</summary>
        public CountyId County { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetCouncilTask;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            if ((Task != CouncilTask.None && Council.SeatOf(Task) != Seat) || !Council.SeatValid(world, balance, Author, world.Rulers.Get(Author).GetSeat(Seat)))
            {
                return "BadTarget";
            }

            if (!Council.NeedsCounty(Task))
            {
                return null;
            }

            return world.Counties.Contains(County) && Construction.CountyHolder(world, County) == Author ? null : "BadTarget";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            ref RulerRow row = ref world.Rulers.Get(Author);
            CouncilSeat s = row.GetSeat(Seat);
            s.Task = Task;
            s.Target = Council.NeedsCounty(Task) ? County : CountyId.None;
            row.SetSeat(Seat, s);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("seat", Seat.ToString()));
            args.Add(new KeyValuePair<string, string>("task", Task.ToString()));
            args.Add(new KeyValuePair<string, string>("target", H(County.Packed)));
        }
    }

    /// <summary>
    /// «Малая работа» (67; 22 §11.2, 24 §4.3): orders a ditch, stakes or an abatis on a column of the field of a county of the
    /// author's own domain and pays for it at once, or — with <see cref="Cancel"/> — stops the one under way there for half of the
    /// gold. Rejections are the codes of <see cref="FieldWorks.Code"/>.
    /// </summary>
    public sealed class FieldWorkCommand : Command
    {
        /// <summary>Orders <paramref name="work"/> (id of <c>ground.yaml</c>) on column <paramref name="col"/> (0 — left, 1 — centre, 2 — right).</summary>
        public FieldWorkCommand(CharacterId author, CountyId county, string work, int col)
            : base(author)
        {
            County = county;
            Work = string.IsNullOrEmpty(work) ? "-" : work;
            Col = col;
        }

        /// <summary>Cancels the малая работа under way in the county.</summary>
        public FieldWorkCommand(CharacterId author, CountyId county)
            : this(author, county, "-", 0)
        {
        }

        /// <summary>The county.</summary>
        public CountyId County { get; }

        /// <summary>Id of the work (<c>ditch</c>, <c>stakes</c>, <c>abatis</c>); «-» — cancel.</summary>
        public string Work { get; }

        /// <summary>The column.</summary>
        public int Col { get; }

        /// <summary>The command stops the work under way.</summary>
        public bool Cancel => Work == "-";

        /// <inheritdoc/>
        public override CommandType Type => CommandType.FieldWork;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!WorksCommandCodec.IsRuler(world, Author))
            {
                return "NotRuler";
            }

            return FieldWorks.Code(Cancel ? FieldWorks.CheckCancel(world, Author, County) : FieldWorks.CheckOrder(world, balance, Author, County, IndexIn(balance), Col, out _));
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (Cancel)
            {
                FieldWorks.Cancel(world, balance, Author, County);
            }
            else
            {
                FieldWorks.Order(world, balance, Author, County, IndexIn(balance), Col);
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("county", H(County.Packed)));
            args.Add(new KeyValuePair<string, string>("work", Work));
            args.Add(new KeyValuePair<string, string>("col", Col.ToString(CultureInfo.InvariantCulture)));
        }

        private int IndexIn(BalanceTables balance) => FieldWorks.Ground(balance)?.WorkIndex(Work) ?? -1;
    }

    /// <summary>Decoding of the construction and council commands (31–36, 46, 47, 67).</summary>
    internal static class WorksCommandCodec
    {
        public static Command? Decode(CharacterId author, string type, Dictionary<string, string> args, string line)
        {
            switch (type)
            {
                case nameof(CommandType.StartConstruction):
                    return new StartConstructionCommand(author, HoldingId.FromPacked(WarCommandChecks.U(args, "holding", line)), (int)WarCommandChecks.U(args, "line", line));
                case nameof(CommandType.CancelConstruction):
                    return new CancelConstructionCommand(author, HoldingId.FromPacked(WarCommandChecks.U(args, "holding", line)), (int)WarCommandChecks.U(args, "line", line));
                case nameof(CommandType.FoundHolding):
                    return new FoundHoldingCommand(author, CountyId.FromPacked(WarCommandChecks.U(args, "county", line)), WorksCommandCodec.Str(args, "place", line), WorksCommandCodec.Kind(args, "type", line));
                case nameof(CommandType.SetBurhHides):
                    return new SetBurhHidesCommand(author, HoldingId.FromPacked(WarCommandChecks.U(args, "holding", line)), (int)WarCommandChecks.U(args, "hides", line));
                case nameof(CommandType.PlanConstruction):
                    return new PlanConstructionCommand(author, HoldingId.FromPacked(WarCommandChecks.U(args, "holding", line)), (int)WarCommandChecks.U(args, "line", line), WarCommandChecks.U(args, "remove", line) != 0);
                case nameof(CommandType.SetBuildAutomation):
                    return new SetBuildAutomationCommand(author, CountyId.FromPacked(WarCommandChecks.U(args, "county", line)), WarCommandChecks.U(args, "on", line) != 0);
                case nameof(CommandType.AppointCouncil):
                    return new AppointCouncilCommand(author, Enum<CouncilSeatKind>(args, "seat", line), CharacterId.FromPacked(WarCommandChecks.U(args, "character", line)));
                case nameof(CommandType.SetCouncilTask):
                    return new SetCouncilTaskCommand(author, Enum<CouncilSeatKind>(args, "seat", line), Enum<CouncilTask>(args, "task", line), CountyId.FromPacked(WarCommandChecks.U(args, "target", line)));
                case nameof(CommandType.FieldWork):
                    return new FieldWorkCommand(author, CountyId.FromPacked(WarCommandChecks.U(args, "county", line)), Str(args, "work", line), (int)WarCommandChecks.U(args, "col", line));
                default:
                    return null;
            }
        }

        /// <summary>True when <paramref name="author"/> is a live ruler.</summary>
        public static bool IsRuler(World world, CharacterId author)
            => world.Rulers.Contains(author) && world.Characters.Contains(author) && world.Characters.Get(author).IsAlive;

        /// <summary>A string argument (no spaces: content ids).</summary>
        public static string Str(Dictionary<string, string> args, string key, string line)
            => args.TryGetValue(key, out string? v) ? v : throw new FormatException("Missing argument '" + key + "' in: " + line);

        /// <summary>A holding type argument (<c>castle</c>, <c>town</c>, <c>temple</c>).</summary>
        public static HoldingKind Kind(Dictionary<string, string> args, string key, string line)
        {
            switch (Str(args, key, line))
            {
                case "castle": return HoldingKind.Castle;
                case "town": return HoldingKind.Town;
                case "temple": return HoldingKind.Temple;
                default: throw new FormatException("Bad holding type in: " + line);
            }
        }

        private static T Enum<T>(Dictionary<string, string> args, string key, string line)
            where T : struct
        {
            string s = args.TryGetValue(key, out string? v) ? v : throw new FormatException("Missing argument '" + key + "' in: " + line);
            return System.Enum.TryParse(s, false, out T e) && System.Enum.IsDefined(typeof(T), e) ? e : throw new FormatException("Bad value '" + s + "' for " + typeof(T).Name);
        }
    }
}
