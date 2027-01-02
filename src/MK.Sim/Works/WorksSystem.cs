using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>
    /// Monthly construction, innovation and council pulse (play/sim-build), run on the 1st after <see cref="BudgetAiSystem"/>:
    /// <list type="number">
    /// <item>Day-0 set-up of a world that has none yet: the innovation table of the tracked cultures (16 §1.5) and the councils (17 §8).</item>
    /// <item>Innovation progress (16 §1.5): <c>(100 − П₀) / (12 × (Y − 867)) × М</c>, М = (1 + 0,02 × (Обжитость_ср − 10)) × (1 + школа) × 0,9.</item>
    /// <item>Councils: AI rulers fill vacant seats every month; in January an AI Treasurer re-targets «Обустраивать».</item>
    /// <item>Plans (16 §1.7) and «Доверить стройки» (16 §1.9): a plan entry starts as soon as it passes the checks; automation starts the
    /// best payback building when the treasury after the deposit stays ≥ 3 МД12. At most one new project per ruler per month.</item>
    /// <item>Малые работы (<see cref="FieldWorks"/>, 24 §4.3) go on by a month.</item>
    /// <item>Fortification of counties with walls is refreshed (the Marshal's task may have moved).</item>
    /// </list>
    /// Allocation-free after warm-up.
    /// </summary>
    public sealed class WorksSystem : IMonthlySystem
    {
        private readonly BalanceTables _balance;
        private long[] _devSum = new long[4];
        private int[] _devCount = new int[4];
        private Fx[] _school = new Fx[4];
        private int[] _startedOn = new int[64];

        /// <summary>Creates the system.</summary>
        public WorksSystem(BalanceTables balance)
        {
            _balance = balance ?? throw new ArgumentNullException(nameof(balance));
        }

        /// <inheritdoc/>
        public string Name => "works";

        /// <inheritdoc/>
        public void RunMonthly(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Setup(world, _balance);
            AdvanceInnovations(world, ctx.Date);
            RunCouncils(world, ctx.Date);
            RunPlansAndAutomation(world, ctx.Date);
            FieldWorks.RunMonthly(world, _balance, ctx.Date);
            foreach (CountyId cid in world.Counties)
            {
                Fortifications.SyncCounty(world, _balance, cid);
            }
        }

        /// <summary>Lays out the innovation table and fills the councils once (world loading, or the first pulse of a synthetic world).</summary>
        public static void Setup(World world, BalanceTables b)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            if (!world.Works.InnovationsReady)
            {
                string[] names = b.Works.Innovations.TrackedCultures;
                var cultures = new ushort[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    cultures[i] = CultureIndex(names[i]);
                }

                world.Works.InitInnovations(cultures, b.Works.Innovations);
            }

            if (!world.Works.CouncilsReady)
            {
                foreach (CharacterId r in world.Rulers)
                {
                    if (world.Characters.Contains(r) && world.Characters.Get(r).IsAlive && world.TopTier(r) != TitleTier.None)
                    {
                        Council.AutoAppoint(world, b, r, (world.Characters.Get(r).Flags & CharacterFlags.Player) == 0);
                    }
                }

                world.Works.CouncilsReady = true;
            }
        }

        /// <summary>1-based culture index as on <see cref="CountyRow.Culture"/> (0 when unknown).</summary>
        public static ushort CultureIndex(string id)
        {
            var list = MK.Content.Validation.ReferenceData.Cultures;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], id, StringComparison.Ordinal))
                {
                    return (ushort)(i + 1);
                }
            }

            return 0;
        }

        private void AdvanceInnovations(World world, GameDate date)
        {
            WorksState s = world.Works;
            InnovationTable table = _balance.Works.Innovations;
            int tracked = s.TrackedCultures;
            if (tracked == 0 || s.InnovationCount == 0 || _balance.Works.EraAt(date.Year).Era >= 2)
            {
                return;
            }

            if (_devSum.Length < tracked)
            {
                _devSum = new long[tracked];
                _devCount = new int[tracked];
                _school = new Fx[tracked];
            }

            Array.Clear(_devSum, 0, _devSum.Length);
            Array.Clear(_devCount, 0, _devCount.Length);
            Array.Clear(_school, 0, _school.Length);
            int schoolLine = _balance.Works.SchoolLine;
            foreach (CountyId cid in world.Counties)
            {
                ref CountyRow c = ref world.Counties.Get(cid);
                int t = s.TrackedIndex(c.Culture);
                if (t < 0)
                {
                    continue;
                }

                _devSum[t] += c.Development;
                _devCount[t]++;
                if (schoolLine < 0)
                {
                    continue;
                }

                // The best school of the culture's lands stands for «Школа главы культуры» (no culture head in the slice).
                for (int k = 0; k < CountyRow.HoldingSlots; k++)
                {
                    HoldingId hid = c.GetHolding(k);
                    if (world.Holdings.Contains(hid))
                    {
                        LevelSlice? ls = _balance.Works.Level(schoolLine, Construction.LevelOf(world.Holdings.Get(hid), schoolLine));
                        if (ls != null && ls.InnovationPct > _school[t])
                        {
                            _school[t] = ls.InnovationPct;
                        }
                    }
                }
            }

            for (int t = 0; t < tracked; t++)
            {
                Fx avg = _devCount[t] > 0 ? Fx.FromRatio(_devSum[t], _devCount[t]) : Fx.FromInt(table.DevReference);
                Fx m = Fx.Max(Fx.Zero, Fx.One + (table.DevPerPoint * (avg - table.DevReference))) * (Fx.One + _school[t]) * table.InitiativeMult;
                for (int i = 0; i < s.InnovationCount; i++)
                {
                    ref Fx p = ref s.Progress(t, i);
                    if (p >= Fx.Hundred)
                    {
                        continue;
                    }

                    InnovationDef def = table.Defs[i];
                    int years = Math.Max(1, def.ExpectedYear - table.StartYear);
                    p += (Fx.Hundred - def.Start) / (12 * years) * m;
                    if (p >= Fx.Hundred)
                    {
                        p = Fx.Hundred;
                        s.DiscoveredOn(t, i) = date;
                    }
                }
            }
        }

        private void RunCouncils(World world, GameDate date)
        {
            foreach (CharacterId r in world.Rulers)
            {
                if (!world.Characters.Contains(r) || !world.Characters.Get(r).IsAlive || (world.Characters.Get(r).Flags & CharacterFlags.Player) != 0
                    || world.TopTier(r) == TitleTier.None)
                {
                    continue;
                }

                Council.AutoAppoint(world, _balance, r);
                if (date.Month == 1)
                {
                    ref RulerRow row = ref world.Rulers.Get(r);
                    CouncilSeat t = row.Treasurer;
                    if (t.Task == CouncilTask.Develop)
                    {
                        t.Target = Council.DefaultTarget(world, _balance, r, CouncilTask.Develop);
                        row.Treasurer = t;
                    }
                }
            }
        }

        private void RunPlansAndAutomation(World world, GameDate date)
        {
            int n = Math.Max(world.Characters.SlotCount, world.Rulers.Capacity);
            if (_startedOn.Length < n)
            {
                int size = _startedOn.Length;
                while (size < n)
                {
                    size *= 2;
                }

                _startedOn = new int[size];
            }

            var plans = world.Works.Plans;
            int i = 0;
            while (i < plans.Count)
            {
                PlanEntry e = plans[i];
                if (!world.Rulers.Contains(e.Ruler) || Construction.CheckTarget(world, _balance, e.Ruler, e.Holding, e.Line) is BuildRefusal t
                    && t != BuildRefusal.None && t != BuildRefusal.AlreadyBuilding && t != BuildRefusal.EnemyInCounty)
                {
                    // The target is gone for good (the holding left the domain, the line is complete): the entry is dropped.
                    plans.RemoveAt(i);
                    continue;
                }

                if (CanStartThisMonth(e.Ruler, date)
                    && Construction.CheckBuild(world, _balance, e.Ruler, e.Holding, e.Line, out BuildQuote q) == BuildRefusal.None)
                {
                    Construction.Start(world, _balance, e.Ruler, e.Holding, e.Line, q);
                    _startedOn[e.Ruler.Index] = date.Days;
                    continue;
                }

                i++;
            }

            foreach (CharacterId r in world.Rulers)
            {
                if (!world.Characters.Contains(r) || !world.Characters.Get(r).IsAlive || !CanStartThisMonth(r, date))
                {
                    continue;
                }

                ref RulerRow row = ref world.Rulers.Get(r);
                bool any = row.AutoBuild;
                if (!any && (world.Characters.Get(r).Flags & CharacterFlags.Player) == 0)
                {
                    // An AI realm builds through BudgetAiSystem.
                    continue;
                }

                if (AutoBuild.PickBest(world, _balance, r, !any, out HoldingId hid, out int line, out BuildQuote q)
                    && row.Gold - q.Deposit >= _balance.Works.AutomationReserveMd12 * Fx.Max(Fx.Zero, row.Md12))
                {
                    Construction.Start(world, _balance, r, hid, line, q);
                    _startedOn[r.Index] = date.Days;
                }
            }
        }

        private bool CanStartThisMonth(CharacterId ruler, GameDate date) => _startedOn[ruler.Index] != date.Days;
    }
}
