using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Time;

namespace MK.Sim
{
    /// <summary>Thrown by <see cref="Simulation"/> when invariant checking is on and a tick breaks an invariant.</summary>
    public sealed class InvariantException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public InvariantException(GameDate date, IReadOnlyList<InvariantViolation> violations)
            : base("Invariants violated on " + date + ": " + (violations.Count > 0 ? violations[0].ToString() : string.Empty) + (violations.Count > 1 ? " (+" + (violations.Count - 1) + " more)" : string.Empty))
        {
            Date = date;
            Violations = violations;
        }

        /// <summary>Day of the failing tick.</summary>
        public GameDate Date { get; }

        /// <summary>All violations.</summary>
        public IReadOnlyList<InvariantViolation> Violations { get; }
    }

    /// <summary>
    /// The daily tick (07 §4.3) around a <see cref="World"/>: command phase, daily systems, monthly
    /// character and county buckets, yearly county buckets, the realm pulse on the 1st of the month, the year
    /// pulse on 1 January and optional invariant checks. A tick advances <see cref="World.Date"/> by one day
    /// and then simulates that day. The result depends only on the initial world, the balance tables and the
    /// commands, never on how many days a host simulates per call (<see cref="Tick"/> vs
    /// <see cref="AdvanceDays"/>), so speeds 1..5 give the same hash (SIM-05).
    /// </summary>
    public sealed class Simulation
    {
        /// <summary>Bucket salt for characters (monthly).</summary>
        public const ulong CharacterBucketSalt = 0x43484152_4D4F4E31UL; // "CHARMON1"

        /// <summary>Bucket salt for counties (monthly).</summary>
        public const ulong CountyMonthlyBucketSalt = 0x434E5459_4D4F4E31UL; // "CNTYMON1"

        /// <summary>Bucket salt for counties (yearly).</summary>
        public const ulong CountyYearlyBucketSalt = 0x434E5459_59524C31UL; // "CNTYYRL1"

        private readonly List<Command> _pending = new List<Command>();
        private readonly List<Command> _today = new List<Command>();
        private readonly BucketSchedule _characterBuckets = new BucketSchedule(Buckets.MonthlyBuckets, CharacterBucketSalt);
        private readonly BucketSchedule _countyMonthBuckets = new BucketSchedule(Buckets.MonthlyBuckets, CountyMonthlyBucketSalt);
        private readonly BucketSchedule _countyYearBuckets = new BucketSchedule(Buckets.YearlyBuckets, CountyYearlyBucketSalt);
        private readonly List<KeyValuePair<int, ulong>> _yearHashes = new List<KeyValuePair<int, ulong>>();
        private long _nextSeq;

        /// <summary>
        /// Creates a simulation with the default pipeline: character lifecycle hook, county control
        /// growth, county development growth, realm economy, AI budget policy, and the war system when the balance has
        /// war.yaml. Rebuilds the world indexes once.
        /// </summary>
        public Simulation(World world, BalanceTables balance)
            : this(world, balance, null)
        {
        }

        /// <summary>
        /// Creates a simulation with the life cycle (DYN-01) when <paramref name="life"/> is given: the
        /// <see cref="LifeSystem"/> runs as the monthly character system (death, conception), as the first daily
        /// system (births, historical calendar) and as the first yearly system (interim marriages). Without it
        /// the character hook stays the empty <see cref="CharacterLifecycleSystem"/> (economy-only runs, tests).
        /// </summary>
        public Simulation(World world, BalanceTables balance, LifeSettings? life)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Balance = balance ?? throw new ArgumentNullException(nameof(balance));
            World.RebuildIndexes();
            World.Tables = balance;
            Economy = new EconomySystem(balance);
            BudgetAi = new BudgetAiSystem(balance, Economy);
            if (life != null)
            {
                Life = new LifeSystem(world, life, balance);
                World.LifeLog = Life.Log;
                CharacterMonthly.Add(Life);
                Daily.Add(Life);
                Yearly.Add(Life);
            }
            else
            {
                CharacterMonthly.Add(new CharacterLifecycleSystem());
            }

            CountyMonthly.Add(new ControlGrowthSystem());
            CountyYearly.Add(new DevelopmentGrowthSystem());
            Monthly.Add(Economy);
            Monthly.Add(BudgetAi);
            Works = new MK.Sim.Works.WorksSystem(balance);
            Monthly.Add(Works);
            MK.Sim.Works.WorksSystem.Setup(world, balance);
            if (balance.War != null)
            {
                Warfare = new MK.Sim.War.WarSystem(balance, Life?.Log);

                // Burh U of play/sim-build for the sieges and raids of play/sim-attacks (fractional U, at least the integer
                // fort level of the war core); a delegate, not state, so it is not hashed.
                MK.Sim.War.WarRules warRules = balance.War;
                World.Wars.FortU = (w, c) => Fx.Max(MK.Sim.Works.Fortifications.CountyU(w, balance, c), Fx.FromInt(MK.Sim.War.WarQueries.FortLevel(w, warRules, c)));
                World.Wars.ChronicleMode = life != null && life.Options.Mode == MK.Sim.Life.HistoryMode.Chronicle;
                Daily.Add(Warfare);
                if (warRules.Line != null)
                {
                    // 22 §3.2: an enemy who holds a county for long razes its малые работы.
                    Daily.Add(new MK.Sim.Works.FieldWorks.DailySystem(warRules.Line.Ground));
                }

                LateDaily.Add(Warfare.Cleanup);
                if (life != null)
                {
                    // 19 §4.6: a new game starts with the kings' households and the Great Army on the map.
                    Warfare.SetupDay0(World);
                }
            }

            // «Вести» of the player (17 §6.2, play/sim-life): monthly checks after the economy, expiry late in the day.
            Monthly.Add(Events);
            LateDaily.Add(Events);

            // Role-play layer (doc 18 §14.3): personal life after the «Вести» of the month; silent when the world has it off.
            Daily.Add(Roleplay);
            Monthly.Add(Roleplay);
            Yearly.Add(Roleplay);

            // «Главы» and «Дела» (21 «Завязка»): last in the day, so a deed sees everything the day did; silent until the host
            // switches the deeds on.
            LateDaily.Add(Deeds);
        }

        /// <summary>«Главы» and «Дела» of the player's line (in <see cref="LateDaily"/>); idle until <see cref="MK.Sim.Deeds.DeedSystem.Enable"/>.</summary>
        public MK.Sim.Deeds.DeedSystem Deeds { get; } = new MK.Sim.Deeds.DeedSystem();

        /// <summary>The role-play layer (doc 18, <c>MK.Sim.Roleplay</c>); a no-op when <see cref="World.RoleplayEnabled"/> is false.</summary>
        public MK.Sim.Roleplay.RoleplaySystem Roleplay { get; } = new MK.Sim.Roleplay.RoleplaySystem();

        /// <summary>The «Вести» engine (in <see cref="Monthly"/> and <see cref="LateDaily"/>); idle without a player character.</summary>
        public MK.Sim.Events.EventsSystem Events { get; } = new MK.Sim.Events.EventsSystem();

        /// <summary>The war system (05 §14; null when the balance has no war.yaml), in <see cref="Daily"/> with its cleanup in <see cref="LateDaily"/>.</summary>
        public MK.Sim.War.WarSystem? Warfare { get; }

        /// <summary>Daily systems run at the end of the day, after the monthly and yearly systems (consistency steps).</summary>
        public List<IDailySystem> LateDaily { get; } = new List<IDailySystem>();

        /// <summary>The life cycle (null for an economy-only simulation).</summary>
        public LifeSystem? Life { get; }

        /// <summary>The simulated world.</summary>
        public World World { get; }

        /// <summary>Balance tables.</summary>
        public BalanceTables Balance { get; }

        /// <summary>Construction, innovations and councils (play/sim-build), in <see cref="Monthly"/> after <see cref="BudgetAi"/>.</summary>
        public MK.Sim.Works.WorksSystem Works { get; }

        /// <summary>The realm economy (also in <see cref="Monthly"/>); its last ledgers are readable.</summary>
        public EconomySystem Economy { get; }

        /// <summary>AI budget policy (11 §12.2), in <see cref="Monthly"/> right after <see cref="Economy"/>; skips player rulers.</summary>
        public BudgetAiSystem BudgetAi { get; }

        /// <summary>Journal of executed commands.</summary>
        public CommandJournal Journal { get; } = new CommandJournal();

        /// <summary>Daily systems, in run order.</summary>
        public List<IDailySystem> Daily { get; } = new List<IDailySystem>();

        /// <summary>Monthly per-character systems (bucketed), in run order.</summary>
        public List<ICharacterMonthlySystem> CharacterMonthly { get; } = new List<ICharacterMonthlySystem>();

        /// <summary>Monthly per-county systems (bucketed), in run order.</summary>
        public List<ICountyMonthlySystem> CountyMonthly { get; } = new List<ICountyMonthlySystem>();

        /// <summary>Yearly per-county systems (bucketed), in run order.</summary>
        public List<ICountyYearlySystem> CountyYearly { get; } = new List<ICountyYearlySystem>();

        /// <summary>Realm-level systems run on the 1st of the month, in run order.</summary>
        public List<IMonthlySystem> Monthly { get; } = new List<IMonthlySystem>();

        /// <summary>Systems run on 1 January, in run order.</summary>
        public List<IYearlySystem> Yearly { get; } = new List<IYearlySystem>();

        /// <summary>Check <see cref="WorldInvariants"/> after every tick (dev builds, tests, soak).</summary>
        public bool CheckInvariantsEveryTick { get; set; }

        /// <summary>World hash taken on every 1 January after the tick (07 §4.4 "хеш по годам").</summary>
        public IReadOnlyList<KeyValuePair<int, ulong>> YearHashes => _yearHashes;

        /// <summary>Commands waiting for their execution day.</summary>
        public int PendingCommands => _pending.Count;

        /// <summary>
        /// Submits a command for execution on the next day (07 §4.5) and assigns its sequence number.
        /// </summary>
        public void Submit(Command command)
        {
            if (command is null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            command.ExecuteOn = World.Date.AddDays(1);
            command.Seq = _nextSeq++;
            _pending.Add(command);
        }

        /// <summary>
        /// Schedules a command that already has its execution date and sequence number (journal replay).
        /// The date must be after the current day.
        /// </summary>
        public void Schedule(Command command)
        {
            if (command is null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (command.ExecuteOn <= World.Date)
            {
                throw new ArgumentException("Command execution date " + command.ExecuteOn + " is not after " + World.Date, nameof(command));
            }

            // (date, author, seq) is the sort key of the command phase; a duplicate key would leave the order of the
            // two commands to the (unstable, runtime-specific) sort and break cross-platform determinism.
            for (int i = 0; i < _pending.Count; i++)
            {
                if (Command.CompareOrder(_pending[i], command) == 0)
                {
                    throw new ArgumentException("A pending command already has date " + command.ExecuteOn + ", author " + command.Author + " and seq " + command.Seq.ToString(System.Globalization.CultureInfo.InvariantCulture), nameof(command));
                }
            }

            _pending.Add(command);
            _nextSeq = Math.Max(_nextSeq, command.Seq + 1);
        }

        /// <summary>Simulates one day.</summary>
        public void Tick()
        {
            World w = World;
            w.Date = w.Date.AddDays(1);
            var ctx = new TickContext(w.Date, w.Seed, Balance);

            RunCommands(w);

            for (int i = 0; i < Daily.Count; i++)
            {
                Daily[i].RunDaily(w, ctx);
            }

            if (Buckets.MonthlyDue(w.Date, out int first, out int last))
            {
                RunCharacterBuckets(w, ctx, first, last);
                RunCountyMonthlyBuckets(w, ctx, first, last);
            }

            if (Buckets.YearlyDue(w.Date, out int yearBucket))
            {
                RunCountyYearlyBucket(w, ctx, yearBucket);
            }

            if (w.Date.Day == 1)
            {
                for (int i = 0; i < Monthly.Count; i++)
                {
                    Monthly[i].RunMonthly(w, ctx);
                }

                if (w.Date.Month == 1)
                {
                    for (int i = 0; i < Yearly.Count; i++)
                    {
                        Yearly[i].RunYearly(w, ctx);
                    }
                }
            }

            for (int i = 0; i < LateDaily.Count; i++)
            {
                LateDaily[i].RunDaily(w, ctx);
            }

            if (CheckInvariantsEveryTick)
            {
                List<InvariantViolation> v = WorldInvariants.Check(w);
                if (v.Count > 0)
                {
                    throw new InvariantException(w.Date, v);
                }
            }

            if (w.Date.Day == 1 && w.Date.Month == 1)
            {
                _yearHashes.Add(new KeyValuePair<int, ulong>(w.Date.Year, w.ComputeHash()));
            }
        }

        /// <summary>Simulates <paramref name="days"/> days ("batch" mode of a fast speed).</summary>
        public void AdvanceDays(int days)
        {
            if (days < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(days));
            }

            for (int i = 0; i < days; i++)
            {
                Tick();
            }
        }

        /// <summary>Simulates until <see cref="World.Date"/> equals <paramref name="date"/>.</summary>
        public void AdvanceTo(GameDate date)
        {
            if (date < World.Date)
            {
                throw new ArgumentOutOfRangeException(nameof(date), "date is in the past");
            }

            AdvanceDays(date - World.Date);
        }

        private void RunCommands(World w)
        {
            _today.Clear();
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                Command c = _pending[i];
                if (c.ExecuteOn <= w.Date)
                {
                    _today.Add(c);
                    _pending.RemoveAt(i);
                }
            }

            if (_today.Count == 0)
            {
                return;
            }

            _today.Sort(Command.CompareOrder);
            for (int i = 0; i < _today.Count; i++)
            {
                Command c = _today[i];
                string? reason = c.Validate(w, Balance);
                if (reason == null)
                {
                    // Deed tags (doc 18 §3.6) are read before the command changes the world, priced after it applied.
                    ulong tags = w.RoleplayEnabled ? MK.Sim.Roleplay.ActTags.Of(c, w) : 0UL;
                    c.Apply(w, Balance);
                    MK.Sim.Roleplay.RoleplaySystem.AfterCommand(w, c, tags);
                    Journal.Add(new JournalEntry(c, CommandStatus.Applied, null));
                }
                else
                {
                    Journal.Add(new JournalEntry(c, CommandStatus.Rejected, reason));
                }
            }
        }

        private void RunCharacterBuckets(World w, in TickContext ctx, int first, int last)
        {
            if (CharacterMonthly.Count == 0)
            {
                return;
            }

            _characterBuckets.Cover(w.Characters.SlotCount);
            for (int b = first; b <= last; b++)
            {
                List<int> slots = _characterBuckets.Slots(b);
                for (int i = 0; i < slots.Count; i++)
                {
                    int slot = slots[i];
                    if (!w.Characters.IsSlotAlive(slot) || !w.Characters.RowAt(slot).IsAlive)
                    {
                        continue;
                    }

                    CharacterId id = w.Characters.IdAt(slot);
                    for (int s = 0; s < CharacterMonthly.Count && w.Characters.Contains(id); s++)
                    {
                        CharacterMonthly[s].Run(w, id, ctx);
                    }
                }
            }
        }

        private void RunCountyMonthlyBuckets(World w, in TickContext ctx, int first, int last)
        {
            if (CountyMonthly.Count == 0)
            {
                return;
            }

            _countyMonthBuckets.Cover(w.Counties.SlotCount);
            for (int b = first; b <= last; b++)
            {
                List<int> slots = _countyMonthBuckets.Slots(b);
                for (int i = 0; i < slots.Count; i++)
                {
                    if (!w.Counties.IsSlotAlive(slots[i]))
                    {
                        continue;
                    }

                    CountyId id = w.Counties.IdAt(slots[i]);
                    for (int s = 0; s < CountyMonthly.Count; s++)
                    {
                        CountyMonthly[s].Run(w, id, ctx);
                    }
                }
            }
        }

        private void RunCountyYearlyBucket(World w, in TickContext ctx, int bucket)
        {
            if (CountyYearly.Count == 0)
            {
                return;
            }

            _countyYearBuckets.Cover(w.Counties.SlotCount);
            List<int> slots = _countyYearBuckets.Slots(bucket);
            for (int i = 0; i < slots.Count; i++)
            {
                if (!w.Counties.IsSlotAlive(slots[i]))
                {
                    continue;
                }

                CountyId id = w.Counties.IdAt(slots[i]);
                for (int s = 0; s < CountyYearly.Count; s++)
                {
                    CountyYearly[s].Run(w, id, ctx);
                }
            }
        }
    }
}
