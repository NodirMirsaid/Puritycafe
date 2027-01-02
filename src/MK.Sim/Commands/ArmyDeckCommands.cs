using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Commands
{
    /// <summary>Shared checks of the commands of the army as a deck (19 §10.6).</summary>
    internal static class ArmyDeckCommands
    {
        // An army that can be rearranged: its own, not in battle, not retreating.
        public static string? Free(World world, BalanceTables balance, CharacterId author, ArmyId army, out WarRules rules)
        {
            string? r = WarCommandChecks.Ruler(world, balance, author, out rules) ?? WarCommandChecks.OwnArmy(world, author, army);
            if (r != null)
            {
                return r;
            }

            if (!rules.Catalog.Enabled)
            {
                return "army cards are not loaded";
            }

            ArmyRow a = world.Armies.Get(army);
            if (a.State == ArmyState.Fighting || world.Date < a.BusyUntil || world.Wars.Ext.Attack.BattleOf(army) != 0)
            {
                return "the army is in battle";
            }

            return a.State == ArmyState.Retreating ? "the army is retreating" : null;
        }

        // A man of the author's realm who can take the field: of the court or a vassal (or the ruler), adult, free.
        public static string? Person(World world, WarRules rules, CharacterId author, CharacterId who)
        {
            if (!world.Characters.Contains(who) || !WarQueries.IsLiving(world, who))
            {
                return "character does not exist";
            }

            ref CharacterRow c = ref world.Characters.Get(who);
            if (who != author && c.Court != author && c.Liege != author)
            {
                return "not of your court or vassals";
            }

            if (who != author && !VassalContracts.Serves(world, rules, who, author))
            {
                return "a free vassal does not agree to serve";
            }

            if ((c.Flags & CharacterFlags.Prisoner) != 0)
            {
                return "the character is a prisoner";
            }

            return WarQueries.IsFitForWar(world, who, rules.CommanderMinAge) ? null : "the character is too young";
        }

        public static string Ids(IReadOnlyList<int> ids)
        {
            var parts = new string[ids.Count];
            for (int i = 0; i < ids.Count; i++)
            {
                parts[i] = ids[i].ToString(CultureInfo.InvariantCulture);
            }

            return string.Join("|", parts);
        }

        public static List<int> ParseIds(string text)
        {
            var ids = new List<int>();
            foreach (string p in text.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                ids.Add(int.Parse(p, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
            }

            return ids;
        }
    }

    /// <summary>
    /// «Назначить полководца» (19 §10.6, command 43): a man of the court or a vassal, adult, free, not commanding another
    /// army, leads the army; he leaves the nobles if he was one; the army is not in battle.
    /// </summary>
    public sealed class AssignCommanderCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public AssignCommanderCommand(CharacterId author, ArmyId army, CharacterId character)
            : base(author)
        {
            Army = army;
            Character = character;
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>The new commander.</summary>
        public CharacterId Character { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.AssignCommander;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = ArmyDeckCommands.Free(world, balance, Author, Army, out WarRules rules) ?? ArmyDeckCommands.Person(world, rules, Author, Character);
            if (r != null)
            {
                return r;
            }

            foreach (ArmyId id in world.Armies)
            {
                if (id == Army)
                {
                    continue;
                }

                ArmyRow other = world.Armies.Get(id);
                if (other.Commander == Character)
                {
                    return "the character commands another army";
                }

                if (other.Carries(Character))
                {
                    return "the character is in another army";
                }
            }

            return world.Armies.Get(Army).Commander == Character ? "the character already commands this army" : null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref ArmyRow a = ref world.Armies.Get(Army);
            CharacterId old = a.Commander;
            for (int i = 0; i < 3; i++)
            {
                if (a.GetNoble(i) == Character)
                {
                    // The old commander takes the slot of the new one among the nobles.
                    a.SetNoble(i, old);
                    old = CharacterId.None;
                }
            }

            a.Commander = Character;
            if (!old.IsNone)
            {
                var home = new List<CharacterId> { old };
                Mobilization.SendHome(world, home);
            }

            Mobilization.PlacePeople(world, Army);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            args.Add(new KeyValuePair<string, string>("character", WarCommandChecks.H(Character.Packed)));
        }
    }

    /// <summary>
    /// «Знать» (19 §10.6, command 58): puts a man into a slot of the nobles of an army (none — frees the slot); the slot
    /// is within the rank's limit; he is not the commander and not in another army; with a card id he also leads that card.
    /// </summary>
    public sealed class AssignNobleCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public AssignNobleCommand(CharacterId author, ArmyId army, int slot, CharacterId character, int unit)
            : base(author)
        {
            Army = army;
            Slot = slot;
            Character = character;
            Unit = unit;
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>Slot 0..2.</summary>
        public int Slot { get; }

        /// <summary>The noble (none frees the slot).</summary>
        public CharacterId Character { get; }

        /// <summary>Card the noble leads (0 — none).</summary>
        public int Unit { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.AssignNoble;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = ArmyDeckCommands.Free(world, balance, Author, Army, out WarRules rules);
            if (r != null)
            {
                return r;
            }

            ArmyRow a = world.Armies.Get(Army);
            if (Slot < 0 || Slot >= Mobilization.NobleSlots(world, rules.Catalog, a.Owner, Army))
            {
                return "no such noble slot";
            }

            if (Character.IsNone)
            {
                return Unit != 0 ? "no noble to lead the card" : null;
            }

            r = ArmyDeckCommands.Person(world, rules, Author, Character);
            if (r != null)
            {
                return r;
            }

            if (a.Commander == Character)
            {
                return "the commander is not a noble";
            }

            foreach (ArmyId id in world.Armies)
            {
                if (id != Army && world.Armies.Get(id).Carries(Character))
                {
                    return "the character is in another army";
                }
            }

            if (Unit != 0)
            {
                int u = ArmyUnits.IndexOfId(world, Unit);
                if (u < 0 || world.Wars.Units[u].Army != Army)
                {
                    return "the card is not of this army";
                }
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

            ref ArmyRow a = ref world.Armies.Get(Army);
            CharacterId old = a.GetNoble(Slot);
            for (int i = 0; i < 3; i++)
            {
                if (!Character.IsNone && a.GetNoble(i) == Character)
                {
                    a.SetNoble(i, CharacterId.None);
                }
            }

            a.SetNoble(Slot, Character);
            if (Unit != 0)
            {
                int u = ArmyUnits.IndexOfId(world, Unit);
                ArmyUnitRow row = world.Wars.Units[u];
                row.Leader = Character;
                world.Wars.Units[u] = row;
            }

            if (!old.IsNone && old != Character && !a.Carries(old))
            {
                Mobilization.SendHome(world, new List<CharacterId> { old });
            }

            Mobilization.PlacePeople(world, Army);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            args.Add(new KeyValuePair<string, string>("slot", Slot.ToString(CultureInfo.InvariantCulture)));
            args.Add(new KeyValuePair<string, string>("character", WarCommandChecks.H(Character.Packed)));
            args.Add(new KeyValuePair<string, string>("unit", Unit.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>«Слить войска» (19 §10.6, command 59): one county, one owner, neither in battle nor besieging.</summary>
    public sealed class MergeArmiesCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public MergeArmiesCommand(CharacterId author, ArmyId army, ArmyId other)
            : base(author)
        {
            Army = army;
            Other = other;
        }

        /// <summary>The army that stays.</summary>
        public ArmyId Army { get; }

        /// <summary>The army that joins it.</summary>
        public ArmyId Other { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.MergeArmies;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = ArmyDeckCommands.Free(world, balance, Author, Army, out _) ?? ArmyDeckCommands.Free(world, balance, Author, Other, out _);
            if (r != null)
            {
                return r;
            }

            if (Army == Other)
            {
                return "the same army";
            }

            ArmyRow a = world.Armies.Get(Army);
            ArmyRow b = world.Armies.Get(Other);
            if (a.Location != b.Location || !a.NextCounty.IsNone || !b.NextCounty.IsNone)
            {
                return "the armies are not in one county";
            }

            if (a.State == ArmyState.Sieging || b.State == ArmyState.Sieging)
            {
                return "an army is besieging";
            }

            if (world.Wars.Ext.IsAutonomous(Army) || world.Wars.Ext.IsAutonomous(Other))
            {
                return "this army cannot be merged";
            }

            // 23 §2.4 п. 2: the cards of different shires do not fold into one, so two armies of many shires may not fit.
            return ArmyUnits.FitsMerged(world, balance.War!, Army, Other) ? null : "too many cards";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            Mobilization.MergeInto(world, balance.War!, Army, Other);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            args.Add(new KeyValuePair<string, string>("other", WarCommandChecks.H(Other.Packed)));
        }
    }

    /// <summary>
    /// «Разделить войско» (19 §10.6, command 60): the chosen cards form a new army at the same place; at least one card and
    /// the commander stay; the new part is led by the best leader of its cards or, failing that, by a noble.
    /// </summary>
    public sealed class SplitArmyCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SplitArmyCommand(CharacterId author, ArmyId army, IReadOnlyList<int> units)
            : base(author)
        {
            Army = army;
            Units = units ?? throw new ArgumentNullException(nameof(units));
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>Ids of the cards that leave.</summary>
        public IReadOnlyList<int> Units { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SplitArmy;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = ArmyDeckCommands.Free(world, balance, Author, Army, out _);
            if (r != null)
            {
                return r;
            }

            if (Units.Count == 0)
            {
                return "no cards chosen";
            }

            for (int i = 0; i < Units.Count; i++)
            {
                int u = ArmyUnits.IndexOfId(world, Units[i]);
                if (u < 0 || world.Wars.Units[u].Army != Army)
                {
                    return "the card is not of this army";
                }

                for (int j = 0; j < i; j++)
                {
                    if (Units[j] == Units[i])
                    {
                        return "a card is chosen twice";
                    }
                }
            }

            if (ArmyUnits.Count(world, Army) - Units.Count < 1)
            {
                return "at least one card stays";
            }

            return world.Wars.Ext.IsAutonomous(Army) ? "this army cannot be split" : null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            WarRules rules = balance.War!;
            ref ArmyRow a = ref world.Armies.Get(Army);
            CharacterId lead = CharacterId.None;
            int best = int.MinValue;
            for (int i = 0; i < Units.Count; i++)
            {
                CharacterId l = world.Wars.Units[ArmyUnits.IndexOfId(world, Units[i])].Leader;
                if (!l.IsNone && l != a.Commander && WarQueries.IsFitForWar(world, l, 0) && !Mobilization.IsCommanding(world, l) && world.Characters.Get(l).Martial > best)
                {
                    lead = l;
                    best = world.Characters.Get(l).Martial;
                }
            }

            int nobleSlot = -1;
            if (lead.IsNone)
            {
                for (int i = 0; i < 3; i++)
                {
                    CharacterId n = a.GetNoble(i);
                    if (!n.IsNone && WarQueries.IsFitForWar(world, n, 0) && world.Characters.Get(n).Martial > best)
                    {
                        lead = n;
                        best = world.Characters.Get(n).Martial;
                        nobleSlot = i;
                    }
                }
            }

            if (nobleSlot >= 0)
            {
                a.SetNoble(nobleSlot, CharacterId.None);
            }
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    if (a.GetNoble(i) == lead && !lead.IsNone)
                    {
                        a.SetNoble(i, CharacterId.None);
                    }
                }
            }

            ArmyFlags flags = world.Armies.Get(Army).Flags & ~ArmyFlags.Relief;
            ArmyId id = ArmyUnits.Split(world, rules, Army, Units, lead, flags & ~ArmyFlags.Household);
            Mobilization.PlacePeople(world, id);
            Mobilization.SyncRaisedLevy(world, Author);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            args.Add(new KeyValuePair<string, string>("units", ArmyDeckCommands.Ids(Units)));
        }
    }

    /// <summary>
    /// «Собрать двор» (19 §10.6, command 61): the ruler's household (his free men-at-arms) stands at his capital; refused
    /// when it is already in the field or there is nobody to muster.
    /// </summary>
    public sealed class MusterHouseholdCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public MusterHouseholdCommand(CharacterId author)
            : base(author)
        {
        }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.MusterHousehold;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules);
            if (r != null)
            {
                return r;
            }

            if (!rules.Catalog.Enabled)
            {
                return "army cards are not loaded";
            }

            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Owner == Author && (a.Flags & ArmyFlags.Household) != 0)
                {
                    return "the household is already in the field";
                }
            }

            if (!world.Counties.Contains(WarQueries.Capital(world, Author)) || !world.Rulers.Contains(Author))
            {
                return "no capital";
            }

            int free = 0;
            for (int k = 0; k < 6; k++)
            {
                free += Math.Max(0, Mobilization.MenAtArmsAvailable(rules, world.Rulers.Get(Author), (RegimentKind)k) - Mobilization.MenAtArmsInField(world, Author, (RegimentKind)k));
            }

            return free > 0 ? null : "no men-at-arms at home";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            Mobilization.MusterHousehold(world, balance.War!, Author);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
        }
    }

    /// <summary>
    /// «Строй войска» (23 §4.1, §7.2, command 72): the places of the cards by hand, or a Готовый строй that lays them anew before
    /// every battle. Open from the first war: the battle step is not asked. A battle does not change it.
    /// </summary>
    public sealed class SetArrayCommand : Command
    {
        /// <summary>The refusal while the army fights at the table: there the line is given by command 65.</summary>
        public const string InBattle = "the line is changed at the table";

        /// <summary>Creates a строй by hand: <paramref name="cols"/> are the ids of the cards of each column, left to right.</summary>
        public SetArrayCommand(CharacterId author, ArmyId army, IReadOnlyList<IReadOnlyList<int>> cols, IReadOnlyList<int> reserve)
            : base(author)
        {
            Army = army;
            Cols = cols ?? throw new ArgumentNullException(nameof(cols));
            Reserve = reserve ?? throw new ArgumentNullException(nameof(reserve));
        }

        /// <summary>Creates a Готовый строй by its id.</summary>
        public SetArrayCommand(CharacterId author, ArmyId army, string formation)
            : base(author)
        {
            Army = army;
            Formation = formation ?? throw new ArgumentNullException(nameof(formation));
            Cols = Array.Empty<IReadOnlyList<int>>();
            Reserve = Array.Empty<int>();
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>Id of the Готовый строй; empty — by hand.</summary>
        public string Formation { get; } = string.Empty;

        /// <summary>Ids of the cards of the columns.</summary>
        public IReadOnlyList<IReadOnlyList<int>> Cols { get; }

        /// <summary>Ids of the cards of the Запас.</summary>
        public IReadOnlyList<int> Reserve { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetArray;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            string? r = WarCommandChecks.Ruler(world, balance, Author, out WarRules rules) ?? WarCommandChecks.OwnArmy(world, Author, Army);
            if (r != null)
            {
                return r;
            }

            if (!rules.Catalog.Enabled)
            {
                return "army cards are not loaded";
            }

            return world.Wars.Ext.Attack.BattleOf(Army) != 0 ? InBattle : Plan(world, rules).Refusal;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            LineArrayPlan plan = Plan(world, balance.War!);
            Dictionary<int, byte>? places = null;
            if (Formation.Length == 0)
            {
                // Only what the player named: a card that came meanwhile has no place and is laid anew before the battle.
                places = new Dictionary<int, byte>();
                for (int c = 0; c <= Cols.Count; c++)
                {
                    foreach (int id in c < Cols.Count ? Cols[c] : Reserve)
                    {
                        places[id] = c < Cols.Count ? (byte)c : LineState.ReserveCol;
                    }
                }
            }

            LineFormations.Write(world, Army, plan.Formation, places);
        }

        private LineArrayPlan Plan(World world, WarRules rules)
            => Formation.Length > 0 ? LineFormations.Plan(world, rules, Army, Formation) : LineFormations.Plan(world, rules, Army, Cols, Reserve);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("army", WarCommandChecks.H(Army.Packed)));
            if (Formation.Length > 0)
            {
                args.Add(new KeyValuePair<string, string>("formation", Formation));
                return;
            }

            BattleDeployCommand.WriteLine(args, Cols, Reserve);
        }
    }
}
