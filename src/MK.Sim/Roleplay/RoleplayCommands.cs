using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Roleplay
{
    /// <summary>Base of the role-play commands 49–57: rejected with <c>rp.off</c> when the layer is off.</summary>
    public abstract class RoleplayCommand : Command
    {
        /// <summary>Creates the command.</summary>
        protected RoleplayCommand(CharacterId author)
            : base(author)
        {
        }

        /// <inheritdoc/>
        public sealed override string? Validate(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.RoleplayEnabled)
            {
                return "rp.off: role-play is off";
            }

            if (!Rp.Living(world, Author))
            {
                return "rp.target_invalid: the author is not alive";
            }

            return Check(world, balance);
        }

        /// <summary>Command-specific validation (a code <c>rp.*</c> with a reason, or null).</summary>
        protected abstract string? Check(World world, BalanceTables balance);

        /// <summary>Formats a packed id.</summary>
        protected static string Id(CharacterId c) => c.Packed.ToString(CultureInfo.InvariantCulture);

        /// <summary>Formats an int.</summary>
        protected static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Command 49 «Принять Зарок».</summary>
    public sealed class ChooseVowCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public ChooseVowCommand(CharacterId author, string vow)
            : base(author) => Vow = vow ?? string.Empty;

        /// <summary>Vow word.</summary>
        public string Vow { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.ChooseVow;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
        {
            VowDef? v = VowCatalog.Find(Vow);
            return v == null ? "rp.vow_not_offered: unknown vow" : VowSystem.CanTake(world, Author, v, false);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => VowSystem.Take(world, Author, VowCatalog.Find(Vow), false);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args) => args.Add(new KeyValuePair<string, string>("vow", Vow));
    }

    /// <summary>Command 50 «Отречься от Зарока».</summary>
    public sealed class AbandonVowCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public AbandonVowCommand(CharacterId author)
            : base(author)
        {
        }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.AbandonVow;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
        {
            VowRow? row = world.Roleplay.VowOf(Author);
            return row == null || row.State != VowState.Active ? "rp.no_vow: no active vow" : null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => VowSystem.Abandon(world, Author);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
        }
    }

    /// <summary>Command 51: a personal action of the catalogue (§6). A refusal of the target is an outcome, not a rejection.</summary>
    public sealed class InteractCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public InteractCommand(CharacterId author, string action, CharacterId target, int arg, CharacterId hook)
            : base(author)
        {
            Action = action ?? string.Empty;
            Target = target;
            Arg = arg;
            Hook = hook;
        }

        /// <summary>Action word.</summary>
        public string Action { get; }

        /// <summary>Target.</summary>
        public CharacterId Target { get; }

        /// <summary>Argument (gift size, task kind, teach slot, help kind, coping bit).</summary>
        public int Arg { get; }

        /// <summary>The person a hook over whom is used (none = no hook).</summary>
        public CharacterId Hook { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.Interact;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
        {
            InteractionDef? d = Interactions.Find(Action);
            string? code = Interactions.Check(world, Author, d, Target, Arg);
            if (code != null)
            {
                return code + ": " + Action;
            }

            if (!Hook.IsNone && (Hook != Target || Secrets.Usable(world, Author, Hook) == null))
            {
                return "rp.no_hook: no usable hook over the target";
            }

            return null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            InteractionDef? d = Interactions.Find(Action);
            if (d != null)
            {
                Interactions.Apply(world, Author, d, Target, Arg, Hook);
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("action", Action));
            args.Add(new KeyValuePair<string, string>("target", Id(Target)));
            args.Add(new KeyValuePair<string, string>("arg", N(Arg)));
            args.Add(new KeyValuePair<string, string>("hook", Id(Hook)));
        }
    }

    /// <summary>Command 52: starts a scheme (§7).</summary>
    public sealed class StartSchemeCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public StartSchemeCommand(CharacterId author, string scheme, CharacterId target, CharacterId third)
            : base(author)
        {
            Scheme = scheme ?? string.Empty;
            Target = target;
            Third = third;
        }

        /// <summary>Scheme word.</summary>
        public string Scheme { get; }

        /// <summary>Target.</summary>
        public CharacterId Target { get; }

        /// <summary>Third person (matchmaking, eliminate executor) or none.</summary>
        public CharacterId Third { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.StartScheme;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
            => SchemeSystem.CanStart(world, Author, Target, Third, SchemeKinds.IndexOf(Scheme));

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => SchemeSystem.Start(world, Author, Target, Third, SchemeKinds.IndexOf(Scheme));

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("scheme", Scheme));
            args.Add(new KeyValuePair<string, string>("target", Id(Target)));
            args.Add(new KeyValuePair<string, string>("third", Id(Third)));
        }
    }

    /// <summary>Command 53: the midpoint decision of an own scheme (hasten 1, wait 2, lie low 3, abandon 4).</summary>
    public sealed class SchemeDecisionCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public SchemeDecisionCommand(CharacterId author, int scheme, int choice)
            : base(author)
        {
            Scheme = scheme;
            Choice = choice;
        }

        /// <summary>Scheme id.</summary>
        public int Scheme { get; }

        /// <summary>Choice 1..4.</summary>
        public int Choice { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SchemeDecision;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
        {
            SchemeRow? s = SchemeSystem.Find(world, Scheme);
            if (s == null || s.Owner != Author)
            {
                return "rp.not_owner: no own scheme " + N(Scheme);
            }

            if (Choice < SchemeSystem.Hasten || Choice > SchemeSystem.Abandon)
            {
                return "rp.no_decision_pending: bad choice";
            }

            return s.Midpoint == 1 || Choice == SchemeSystem.Abandon ? null : "rp.no_decision_pending: no decision is due";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            SchemeRow? s = SchemeSystem.Find(world, Scheme);
            if (s != null)
            {
                SchemeSystem.Decide(world, s, (byte)Choice);
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("scheme", N(Scheme)));
            args.Add(new KeyValuePair<string, string>("choice", N(Choice)));
        }
    }

    /// <summary>Command 54: a decision about a known secret (hold 1, reveal 2, keep 3).</summary>
    public sealed class SecretDecisionCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public SecretDecisionCommand(CharacterId author, int secret, int choice)
            : base(author)
        {
            Secret = secret;
            Choice = choice;
        }

        /// <summary>Secret id.</summary>
        public int Secret { get; }

        /// <summary>Choice 1..3.</summary>
        public int Choice { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SecretDecision;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
        {
            SecretRow? s = Secrets.Find(world, Secret);
            if (s == null || !s.IsKnownBy(Author) || s.Revealed)
            {
                return "rp.not_known: the secret is not known to the author";
            }

            if (s.Decision != 0)
            {
                return "rp.already_decided: already decided";
            }

            return Choice < Secrets.Hold || Choice > Secrets.Keep ? "rp.not_known: bad choice" : null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            SecretRow? s = Secrets.Find(world, Secret);
            if (s != null)
            {
                Secrets.Decide(world, s, Author, (byte)Choice);
            }
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("secret", N(Secret)));
            args.Add(new KeyValuePair<string, string>("choice", N(Choice)));
        }
    }

    /// <summary>Command 55: sets the guardian of a child of the house (§9.2).</summary>
    public sealed class SetGuardianCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public SetGuardianCommand(CharacterId author, CharacterId child, CharacterId guardian)
            : base(author)
        {
            Child = child;
            Guardian = guardian;
        }

        /// <summary>Child.</summary>
        public CharacterId Child { get; }

        /// <summary>Guardian.</summary>
        public CharacterId Guardian { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetGuardian;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
        {
            string? c = RoleplayCommandRules.CheckChild(world, Author, Child);
            if (c != null)
            {
                return c;
            }

            if (!Rp.Living(world, Guardian) || !Rp.Adult(world, Guardian) || Guardian == Child)
            {
                return "rp.target_invalid: the guardian must be a living adult";
            }

            return RpCircle.Of(world, Author).Contains(Guardian) || Guardian == Author ? null : "rp.target_invalid: the guardian is not of the court";
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => Education.SetGuardian(world, Child, Guardian);

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("child", Id(Child)));
            args.Add(new KeyValuePair<string, string>("guardian", Id(Guardian)));
        }
    }

    /// <summary>Command 56: sets the education focus of a child (word, sword, stewardship, shadow, book).</summary>
    public sealed class SetEducationFocusCommand : RoleplayCommand
    {
        /// <summary>Creates the command.</summary>
        public SetEducationFocusCommand(CharacterId author, CharacterId child, string focus)
            : base(author)
        {
            Child = child;
            Focus = focus ?? string.Empty;
        }

        /// <summary>Child.</summary>
        public CharacterId Child { get; }

        /// <summary>Focus word.</summary>
        public string Focus { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetEducationFocus;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
            => RoleplayCommandRules.CheckChild(world, Author, Child) ?? (Array.IndexOf(Education.Focuses, Focus) < 0 ? "rp.unknown_kind: unknown focus" : null);

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance) => Education.SetFocus(world, Child, Array.IndexOf(Education.Focuses, Focus));

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("child", Id(Child)));
            args.Add(new KeyValuePair<string, string>("focus", Focus));
        }
    }

    /// <summary>
    /// Command 57: uses a hook («Узда» strong or «Услуга» weak) over a person: <c>marry</c> (arg = packed id of the spouse),
    /// <c>oath</c>, <c>join_war</c>, <c>leave_plot</c>, <c>yield_claim</c> (§7.4).
    /// </summary>
    public sealed class UseHookCommand : RoleplayCommand
    {
        /// <summary>Purposes.</summary>
        public static readonly string[] Purposes = { "marry", "oath", "join_war", "leave_plot", "yield_claim" };

        /// <summary>Creates the command.</summary>
        public UseHookCommand(CharacterId author, CharacterId over, string purpose, ulong arg)
            : base(author)
        {
            Over = over;
            Purpose = purpose ?? string.Empty;
            Arg = arg;
        }

        /// <summary>The person the hook is over.</summary>
        public CharacterId Over { get; }

        /// <summary>Purpose word.</summary>
        public string Purpose { get; }

        /// <summary>Argument (spouse packed id for <c>marry</c>).</summary>
        public ulong Arg { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.UseHook;

        /// <inheritdoc/>
        protected override string? Check(World world, BalanceTables balance)
        {
            if (Array.IndexOf(Purposes, Purpose) < 0)
            {
                return "rp.purpose_forbidden: unknown purpose";
            }

            HookRow? hook = Rp.Living(world, Over) ? world.Roleplay.HookOf(Author, Over) : null;
            if (hook == null)
            {
                return "rp.no_hook: no hook over " + Id(Over);
            }

            if (Secrets.Usable(world, Author, Over) == null)
            {
                return "rp.hook_cooldown: the hook was used recently";
            }

            if (!hook.Strong && (Purpose == "marry" || Purpose == "yield_claim"))
            {
                return "rp.purpose_forbidden: a favour is not enough for this";
            }

            switch (Purpose)
            {
                case "marry":
                {
                    CharacterId spouse = CharacterId.FromPacked(Arg);
                    if (!Rp.Living(world, spouse))
                    {
                        return "rp.purpose_forbidden: no such spouse";
                    }

                    string? why = MarriageRules.CheckCouple(world, Over, spouse);
                    return why == null ? null : "rp.purpose_forbidden: " + why;
                }

                case "join_war":
                    return HasWar(world) ? null : "rp.purpose_forbidden: no war to join";
                case "leave_plot":
                    return PlotOf(world) == null ? "rp.purpose_forbidden: no plot against the author" : null;
                case "yield_claim":
                    return ClaimIndex(world) < 0 ? "rp.purpose_forbidden: no claim on the author's titles" : null;
                default:
                    return null;
            }
        }

        private bool HasWar(World world)
        {
            foreach (WarId w in world.Wars.Wars)
            {
                WarRow row = world.Wars.Wars.Get(w);
                if ((row.Attacker == Author || row.Defender == Author) && world.Wars.DirectSide(w, Over) == WarSide.None)
                {
                    return true;
                }
            }

            return false;
        }

        private SchemeRow? PlotOf(World world)
        {
            foreach (SchemeRow s in world.Roleplay.Schemes)
            {
                if (s.Owner == Over && s.Target == Author && SchemeKinds.IsHostile(s.Kind))
                {
                    return s;
                }
            }

            return null;
        }

        private int ClaimIndex(World world)
        {
            List<ClaimRecord> claims = world.Wars.Ext.Claims;
            for (int i = 0; i < claims.Count; i++)
            {
                if (claims[i].Claimant == Over && world.Titles.Contains(claims[i].Title) && world.Titles.Get(claims[i].Title).Holder == Author)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            HookRow? h = Secrets.Usable(world, Author, Over);
            if (h == null)
            {
                return;
            }

            bool strong = h.Strong;
            Secrets.Use(world, h);
            switch (Purpose)
            {
                case "marry":
                    MarriageRules.Wed(world, balance, Author, Over, CharacterId.FromPacked(Arg));
                    break;
                case "oath":
                    world.Roleplay.SetRegard(Over, Author, RegardKind.Oath, 5, world.Date.AddYears(10));
                    Rp.AddMemory(world, Over, Author, MemoryKinds.K("oath_sworn"));
                    break;
                case "join_war":
                    EventEngine.JoinWar(world, balance, Over, Author);
                    break;
                case "leave_plot":
                {
                    SchemeRow? s = PlotOf(world);
                    if (s != null)
                    {
                        SchemeSystem.Close(world, s);
                    }

                    break;
                }

                case "yield_claim":
                {
                    int i = ClaimIndex(world);
                    if (i >= 0)
                    {
                        world.Wars.Ext.Claims.RemoveAt(i);
                    }

                    break;
                }
            }

            if (strong)
            {
                Rp.AddMemory(world, Over, Author, MemoryKinds.K("blackmailed"));
            }

            ActCost.Apply(world, Author, ActCost.ForTags(world, Author, ActTags.Of(strong ? "deceive" : "duty"), false, ActCost.DeedKind.Action));
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("over", Id(Over)));
            args.Add(new KeyValuePair<string, string>("purpose", Purpose));
            args.Add(new KeyValuePair<string, string>("arg", Arg.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>Shared validation of the role-play commands.</summary>
    internal static class RoleplayCommandRules
    {
        /// <summary>A child of the author's house under 16 (the author is the parent or the head ruling the house).</summary>
        public static string? CheckChild(World w, CharacterId author, CharacterId child)
        {
            if (!Rp.Living(w, child))
            {
                return "rp.not_child_of_house: no such child";
            }

            if (Rp.Age(w, child) >= 16)
            {
                return "rp.age: already of age";
            }

            ref CharacterRow c = ref w.Characters.Get(child);
            ref CharacterRow a = ref w.Characters.Get(author);
            bool own = c.Father == author || c.Mother == author || (!a.House.IsNone && c.House == a.House && (a.Flags & CharacterFlags.Ruler) != 0);
            return own ? null : "rp.not_child_of_house: the child is not of the author's house";
        }
    }

    /// <summary>Journal decoding of the role-play commands (49–57).</summary>
    public static class RoleplayCommandCodec
    {
        /// <summary>Decodes a command of type 49–57, or returns null for another type.</summary>
        public static Command? Decode(CharacterId author, string type, Dictionary<string, string> args, string line)
        {
            switch (type)
            {
                case nameof(CommandType.ChooseVow):
                    return new ChooseVowCommand(author, Arg(args, "vow", line));
                case nameof(CommandType.AbandonVow):
                    return new AbandonVowCommand(author);
                case nameof(CommandType.Interact):
                    return new InteractCommand(author, Arg(args, "action", line), Char(args, "target", line), Int(args, "arg", line), Char(args, "hook", line));
                case nameof(CommandType.StartScheme):
                    return new StartSchemeCommand(author, Arg(args, "scheme", line), Char(args, "target", line), Char(args, "third", line));
                case nameof(CommandType.SchemeDecision):
                    return new SchemeDecisionCommand(author, Int(args, "scheme", line), Int(args, "choice", line));
                case nameof(CommandType.SecretDecision):
                    return new SecretDecisionCommand(author, Int(args, "secret", line), Int(args, "choice", line));
                case nameof(CommandType.SetGuardian):
                    return new SetGuardianCommand(author, Char(args, "child", line), Char(args, "guardian", line));
                case nameof(CommandType.SetEducationFocus):
                    return new SetEducationFocusCommand(author, Char(args, "child", line), Arg(args, "focus", line));
                case nameof(CommandType.UseHook):
                    return new UseHookCommand(author, Char(args, "over", line), Arg(args, "purpose", line), ULong(args, "arg", line));
                default:
                    return null;
            }
        }

        private static string Arg(Dictionary<string, string> args, string key, string line)
            => args.TryGetValue(key, out string? v) ? v : throw new FormatException("Missing argument '" + key + "' in: " + line);

        private static ulong ULong(Dictionary<string, string> args, string key, string line)
            => ulong.Parse(Arg(args, key, line), NumberStyles.None, CultureInfo.InvariantCulture);

        private static CharacterId Char(Dictionary<string, string> args, string key, string line) => CharacterId.FromPacked(ULong(args, key, line));

        private static int Int(Dictionary<string, string> args, string key, string line)
            => int.Parse(Arg(args, key, line), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }
}
