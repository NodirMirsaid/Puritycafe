using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Commands
{
    /// <summary>Shared checks of the war commands.</summary>
    internal static class WarCommandChecks
    {
        public static string? Ruler(World world, BalanceTables balance, CharacterId author, out WarRules rules)
        {
            rules = balance.War!;
            if (balance.War is null)
            {
                return "war rules are not loaded";
            }

            if (!WarQueries.IsLiving(world, author))
            {
                return "author is dead or unknown";
            }

            if (world.Indexes.TitlesOf(world, author).Length == 0)
            {
                return "author holds no title";
            }

            return null;
        }

        public static string? OwnArmy(World world, CharacterId author, ArmyId army)
        {
            if (!world.Armies.Contains(army))
            {
                return "army does not exist";
            }

            ArmyRow a = world.Armies.Get(army);
            if (a.Owner != author)
            {
                return "army belongs to another ruler";
            }

            return null;
        }

        public static string H(ulong packed) => packed.ToString(CultureInfo.InvariantCulture);

        public static ulong U(Dictionary<string, string> args, string key, string line)
            => args.TryGetValue(key, out string? v) ? ulong.Parse(v, NumberStyles.None, CultureInfo.InvariantCulture) : throw new FormatException("Missing argument '" + key + "' in: " + line);

        public static T E<T>(Dictionary<string, string> args, string key, string line)
            where T : struct
        {
            if (!args.TryGetValue(key, out string? s))
            {
                throw new FormatException("Missing argument '" + key + "' in: " + line);
            }

            return Enum.TryParse(s, false, out T v) && Enum.IsDefined(typeof(T), v) ? v : throw new FormatException("Bad value '" + s + "' for " + typeof(T).Name);
        }
    }

    /// <summary>
    /// «Объявить войну» (05 §15.5): the author declares a war by a Право меча on a target title. Checks of
    /// <see cref="WarDiplomacy.CheckDeclare"/>; the cost (prestige or piety) is paid on declaration. With
    /// <c>muster: all</c> or <c>near</c> (23 §7.2) the banners are called the same day by command 21; a refusal of the call
    /// does not undo the war — it goes to the chronicle (<see cref="WarEventKind.MusterRefused"/>).
    /// </summary>
    public sealed class DeclareWarCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public DeclareWarCommand(CharacterId author, CasusBelli casusBelli, TitleId target)
            : this(author, casusBelli, target, null)
        {
        }

        /// <summary>Creates the command; <paramref name="muster"/> is <c>all</c> or <c>near</c> to call the banners at once, or null.</summary>
        public DeclareWarCommand(CharacterId author, CasusBelli casusBelli, TitleId target, string? muster)
            : base(author)
        {
            CasusBelli = casusBelli;
            Target = target;
            Muster = muster ?? string.Empty;
        }

        /// <summary>The Право меча.</summary>
        public CasusBelli CasusBelli { get; }

        /// <summary>Target title (county, duchy; the defender's primary title for independence).</summary>
        public TitleId Target { get; }

        /// <summary>The call that follows the declaration: <c>all</c>, <c>near</c>, or empty — none.</summary>
        public string Muster { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.DeclareWar;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (Muster.Length > 0 && Muster != RaiseArmyCommand.All && Muster != RaiseArmyCommand.Near)
            {
                return "unknown muster";
            }

            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? WarDiplomacy.CheckDeclare(world, rules, Author, CasusBelli, Target, out _);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            WarRules rules = balance.War!;
            WarDiplomacy.CheckDeclare(world, rules, Author, CasusBelli, Target, out CharacterId defender);
            WarDiplomacy.Declare(world, balance, rules, Author, CasusBelli, Target, defender);
            if (Muster.Length == 0)
            {
                return;
            }

            var call = new RaiseArmyCommand(Author, Muster);
            if (call.Validate(world, balance) == null)
            {
                call.Apply(world, balance);
            }
            else
            {
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.MusterRefused, WarId.None, CountyId.None, Author, defender, Fx.Zero));
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("cb", CasusBelli.ToString()));
            args.Add(new KeyValuePair<string, string>("target", WarCommandChecks.H(Target.Packed)));
            if (Muster.Length > 0)
            {
                args.Add(new KeyValuePair<string, string>("muster", Muster));
            }
        }
    }

    /// <summary>
    /// «Созвать знамёна» (05 §14.1, 23 §2.3–2.5, command 21): raises the levy the shires have at home and the free
    /// men-at-arms. Only with a Повод (a war, or the Great Army near — <see cref="Mobilization.Cause(World, WarRules, CharacterId)"/>);
    /// an army in the field does not forbid it — a repeat call comes as a «Подмога» to the main army. <c>who</c> is
    /// <c>all</c> or <c>near</c> (the shires within <c>muster.near_days</c> of the muster point); <c>point</c> is the one
    /// muster point — a free county of the author's own domain; without it the point is the capital, or, with an enemy there,
    /// the nearest free county of the domain. A journal line with no argument means «всех» to the point of the rule. The
    /// player and the computer call by this one command (23 §6.2): what is refused to one is refused to the other.
    /// </summary>
    public sealed class RaiseArmyCommand : Command
    {
        /// <summary>«Всех»: every shire sends what it has at home.</summary>
        public const string All = Mobilization.WhoAll;

        /// <summary>«Ближних»: only the shires within <c>muster.near_days</c> of the muster point.</summary>
        public const string Near = Mobilization.WhoNear;

        private readonly bool _written;

        /// <summary>Creates the command as the old journals wrote it: everybody, no argument.</summary>
        public RaiseArmyCommand(CharacterId author)
            : base(author)
        {
            Who = All;
        }

        /// <summary>Creates the command with <c>who</c> named (<c>all</c>, <c>near</c>); the point is the point of the rule.</summary>
        public RaiseArmyCommand(CharacterId author, string who)
            : this(author, who, CountyId.None)
        {
        }

        /// <summary>Creates the command with <c>who</c> and the muster point named (none — the point of the rule).</summary>
        public RaiseArmyCommand(CharacterId author, string who, CountyId point)
            : base(author)
        {
            Who = who ?? throw new ArgumentNullException(nameof(who));
            Point = point;
            _written = true;
        }

        /// <summary>Whom to call: <c>all</c> or <c>near</c>.</summary>
        public string Who { get; }

        /// <summary>The muster point; none — the point of the rule (<see cref="Mobilization.MusterPoint"/>).</summary>
        public CountyId Point { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.RaiseArmy;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (Who != All && Who != Near)
            {
                return "unknown muster";
            }

            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? Mobilization.CheckRaise(world, balance, rules, Author, Who, Point);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            Mobilization.Raise(world, balance, balance.War!, Author, Who, Point);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            if (_written)
            {
                args.Add(new KeyValuePair<string, string>("who", Who));
            }

            if (!Point.IsNone)
            {
                args.Add(new KeyValuePair<string, string>("point", WarCommandChecks.H(Point.Packed)));
            }
        }
    }

    /// <summary>
    /// Army order (05 §14.5): move (to a county via up to 4 waypoints), siege a county, attack or follow an army, defend a
    /// county, or none (halt). A retreating or mustering army takes no orders.
    /// </summary>
    public sealed class MoveArmyCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public MoveArmyCommand(CharacterId author, ArmyId army, ArmyOrder order, CountyId county, ArmyId targetArmy, IReadOnlyList<CountyId>? waypoints = null)
            : base(author)
        {
            Army = army;
            Order = order;
            County = county;
            TargetArmy = targetArmy;
            var w = new CountyId[4];
            for (int i = 0; i < 4; i++)
            {
                w[i] = waypoints != null && i < waypoints.Count ? waypoints[i] : CountyId.None;
            }

            Waypoints = w;
            if (waypoints != null && waypoints.Count > 4)
            {
                throw new ArgumentException("at most 4 waypoints", nameof(waypoints));
            }
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>Order type.</summary>
        public ArmyOrder Order { get; }

        /// <summary>Target county (move, siege, defend, path).</summary>
        public CountyId County { get; }

        /// <summary>Target army (attack, follow).</summary>
        public ArmyId TargetArmy { get; }

        /// <summary>Waypoints (4 slots, none for unused).</summary>
        public IReadOnlyList<CountyId> Waypoints { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.MoveArmy;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules) ?? WarCommandChecks.OwnArmy(world, Author, Army);
            if (r != null)
            {
                return r;
            }

            ArmyRow a = world.Armies.Get(Army);
            if (a.State == ArmyState.Mustering && !rules.Catalog.Enabled)
            {
                return "the army is still mustering";
            }

            if (a.State == ArmyState.Retreating)
            {
                return "the army is retreating";
            }

            for (int i = 0; i < 4; i++)
            {
                if (!Waypoints[i].IsNone && !world.Counties.Contains(Waypoints[i]))
                {
                    return "waypoint does not exist";
                }
            }

            switch (Order)
            {
                case ArmyOrder.None:
                    return null;
                case ArmyOrder.Move:
                case ArmyOrder.Path:
                case ArmyOrder.Defend:
                case ArmyOrder.Siege:
                    {
                        if (!world.Counties.Contains(County))
                        {
                            return "county does not exist";
                        }

                        var pf = new Pathfinder();
                        pf.Run(world.Adjacency, rules.Travel, a.NextCounty.IsNone ? a.Location : a.NextCounty);
                        if (County != a.Location && County != a.NextCounty && !pf.Reachable(County))
                        {
                            return "county is unreachable";
                        }

                        if (Order == ArmyOrder.Siege && WarQueries.HostileWar(world, Author, County, out _).IsNone)
                        {
                            return "county is not hostile";
                        }

                        // 19 §10.6: in peace the household and the guard move only on their own land.
                        if ((a.Flags & (ArmyFlags.Household | ArmyFlags.Guard)) != 0 && !world.Wars.IsAtWar(Author))
                        {
                            CharacterId h = WarQueries.CountyHolder(world, County);
                            if (h.IsNone || WarQueries.TopLiege(world, h) != Author)
                            {
                                return "in peace the household stays on its own land";
                            }
                        }

                        return null;
                    }

                case ArmyOrder.Attack:
                case ArmyOrder.Follow:
                    {
                        if (!world.Armies.Contains(TargetArmy) || TargetArmy == Army)
                        {
                            return "target army does not exist";
                        }

                        CharacterId other = world.Armies.Get(TargetArmy).Owner;

                        // A raid on the realm is an enemy too (16 §2.2.1: raids are interceptable), war or no war.
                        bool enemy = !WarQueries.EnemyWar(world, Author, other).IsNone
                            || AttackQueries.RaidPair(world, Army, TargetArmy, out _, out _);
                        if (Order == ArmyOrder.Attack && !enemy)
                        {
                            return "target army is not an enemy";
                        }

                        if (Order == ArmyOrder.Follow && enemy)
                        {
                            return "cannot follow an enemy army";
                        }

                        return null;
                    }

                default:
                    return "unknown order";
            }
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            ref ArmyRow a = ref world.Armies.Get(Army);

            // 23 §2.4 п. 4: an order of its ruler takes «идти за войском» off a «Подмога» — it is an ordinary army from now on.
            a.Flags &= ~ArmyFlags.Relief;
            ArmyAi.Order(ref a, Order, Order == ArmyOrder.Attack || Order == ArmyOrder.Follow ? CountyId.None : County, TargetArmy);
            if (Order == ArmyOrder.Move || Order == ArmyOrder.Path || Order == ArmyOrder.Siege || Order == ArmyOrder.Defend)
            {
                for (int i = 0; i < 4; i++)
                {
                    a.SetWaypoint(i, Waypoints[i]);
                }

                a.WaypointIndex = 0;
            }

            if (Order == ArmyOrder.None && a.NextCounty.IsNone && a.State != ArmyState.Mustering)
            {
                a.State = ArmyState.Idle;
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            args.Add(new KeyValuePair<string, string>("order", Order.ToString()));
            args.Add(new KeyValuePair<string, string>("county", WarCommandChecks.H(County.Packed)));
            args.Add(new KeyValuePair<string, string>("target", WarCommandChecks.H(TargetArmy.Packed)));
            for (int i = 0; i < 4; i++)
            {
                args.Add(new KeyValuePair<string, string>("w" + i.ToString(CultureInfo.InvariantCulture), WarCommandChecks.H(Waypoints[i].Packed)));
            }
        }
    }

    /// <summary>Siege fork decision (05 §14.7): assault, wait or bribe the commandant; by the leader of the siege.</summary>
    public sealed class SiegeDecisionCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SiegeDecisionCommand(CharacterId author, CountyId county, SiegeChoice choice)
            : base(author)
        {
            County = county;
            Choice = choice;
        }

        /// <summary>Besieged county.</summary>
        public CountyId County { get; }

        /// <summary>The choice.</summary>
        public SiegeChoice Choice { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SiegeDecision;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            return r ?? Sieges.CheckDecision(world, rules, Author, County, Choice);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            Sieges.Decide(world, balance, balance.War!, County, Choice);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("county", WarCommandChecks.H(County.Packed)));
            args.Add(new KeyValuePair<string, string>("choice", Choice.ToString()));
        }
    }

    /// <summary>
    /// «Предложить мир» (05 §14.8): demand (≥ 50 %; forced at ≥ 100 %), white peace or concession, by a war leader. The
    /// AI enemy answers on application day by <see cref="WarDiplomacy.CheckOffer"/>; a refused offer is a rejected command.
    /// </summary>
    public sealed class OfferPeaceCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public OfferPeaceCommand(CharacterId author, WarId war, PeaceKind kind)
            : base(author)
        {
            War = war;
            Kind = kind;
        }

        /// <summary>The war.</summary>
        public WarId War { get; }

        /// <summary>Kind of peace.</summary>
        public PeaceKind Kind { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.OfferPeace;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            if (r == null && Kind == PeaceKind.BuyPeace)
            {
                return WarExt.Of(world, balance, rules).OfferBuyPeace(world, Author, War, false);
            }

            return r ?? WarDiplomacy.CheckOffer(world, rules, Author, War, Kind);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (Kind == PeaceKind.BuyPeace)
            {
                // «Мир с войском» (16 §2.4.2): paid at once to an AI host, or offered to a player host (command 38).
                WarExt.Of(world, balance, balance.War!).OfferBuyPeace(world, Author, War, true);
                return;
            }

            WarSide side = world.Wars.Wars.Get(War).Attacker == Author ? WarSide.Attacker : WarSide.Defender;
            WarDiplomacy.MakePeace(world, balance, balance.War!, War, WarDiplomacy.OutcomeOf(side, Kind));
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("war", WarCommandChecks.H(War.Packed)));
            args.Add(new KeyValuePair<string, string>("kind", Kind.ToString()));
        }
    }

    /// <summary>«Распустить войско» (05 §14.1): the levy goes home, men-at-arms return to the retinue.</summary>
    public sealed class DisbandArmyCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public DisbandArmyCommand(CharacterId author, ArmyId army)
            : base(author)
        {
            Army = army;
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.DisbandArmy;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = WarCommandChecks.Ruler(world, balance, Author, out _) ?? WarCommandChecks.OwnArmy(world, Author, Army);
            if (r != null)
            {
                return r;
            }

            return world.Date < world.Armies.Get(Army).BusyUntil ? "the army is in battle" : null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Mobilization.Disband(world, Army);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
        }
    }

    /// <summary>Decoding of the war commands for <see cref="Command.Decode"/>.</summary>
    internal static class WarCommandCodec
    {
        public static Command? Decode(CharacterId author, string type, Dictionary<string, string> args, string line)
        {
            switch (type)
            {
                case nameof(CommandType.DeclareWar):
                    return new DeclareWarCommand(author, WarCommandChecks.E<CasusBelli>(args, "cb", line), TitleId.FromPacked(WarCommandChecks.U(args, "target", line)),
                        args.TryGetValue("muster", out string? muster) ? muster : null);
                case nameof(CommandType.RaiseArmy):
                    {
                        // 23 §2.4 п. 2: a line of an old journal has no argument — it calls everybody to the point of the rule.
                        CountyId point = args.ContainsKey("point") ? CountyId.FromPacked(WarCommandChecks.U(args, "point", line)) : CountyId.None;
                        return args.TryGetValue("who", out string? who) ? new RaiseArmyCommand(author, who, point)
                            : point.IsNone ? new RaiseArmyCommand(author) : new RaiseArmyCommand(author, RaiseArmyCommand.All, point);
                    }

                case nameof(CommandType.MoveArmy):
                    {
                        var w = new List<CountyId>(4);
                        for (int i = 0; i < 4; i++)
                        {
                            w.Add(CountyId.FromPacked(WarCommandChecks.U(args, "w" + i.ToString(CultureInfo.InvariantCulture), line)));
                        }

                        return new MoveArmyCommand(
                            author,
                            ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)),
                            WarCommandChecks.E<ArmyOrder>(args, "order", line),
                            CountyId.FromPacked(WarCommandChecks.U(args, "county", line)),
                            ArmyId.FromPacked(WarCommandChecks.U(args, "target", line)),
                            w);
                    }

                case nameof(CommandType.SiegeDecision):
                    return new SiegeDecisionCommand(author, CountyId.FromPacked(WarCommandChecks.U(args, "county", line)), WarCommandChecks.E<SiegeChoice>(args, "choice", line));
                case nameof(CommandType.OfferPeace):
                    return new OfferPeaceCommand(author, WarId.FromPacked(WarCommandChecks.U(args, "war", line)), WarCommandChecks.E<PeaceKind>(args, "kind", line));
                case nameof(CommandType.DisbandArmy):
                    return new DisbandArmyCommand(author, ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)));
                case nameof(CommandType.AssignCommander):
                    return new AssignCommanderCommand(author, ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)), CharacterId.FromPacked(WarCommandChecks.U(args, "character", line)));
                case nameof(CommandType.AssignNoble):
                    return new AssignNobleCommand(
                        author,
                        ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)),
                        (int)WarCommandChecks.U(args, "slot", line),
                        CharacterId.FromPacked(WarCommandChecks.U(args, "character", line)),
                        (int)WarCommandChecks.U(args, "unit", line));
                case nameof(CommandType.MergeArmies):
                    return new MergeArmiesCommand(author, ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)), ArmyId.FromPacked(WarCommandChecks.U(args, "other", line)));
                case nameof(CommandType.SplitArmy):
                    return new SplitArmyCommand(author, ArmyId.FromPacked(WarCommandChecks.U(args, "army", line)), ArmyDeckCommands.ParseIds(args.TryGetValue("units", out string? u) ? u : string.Empty));
                case nameof(CommandType.MusterHousehold):
                    return new MusterHouseholdCommand(author);
                default:
                    return WarExtCommandCodec.Decode(author, type, args, line);
            }
        }
    }
}
