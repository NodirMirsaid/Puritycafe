using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.Works;

namespace MK.Sim.Economy
{
    /// <summary>
    /// AI budget policy (11 §12.2), run on the 1st of every month right after <see cref="EconomySystem"/> for every
    /// ruler that is not controlled by the player. The policy spends the treasury down to the reserve target
    /// (<see cref="AiBudgetRules.ReserveMd12"/>, s4/econ-sinks): deterministic rules, one action of each kind per month:
    /// <list type="number">
    /// <item>Domain limit (ADR-S3-01): a domain over the limit gives its poorest county (never the capital) to an unnamed
    /// holder (abstract tenure); a domain under the limit takes back its richest abstract county.</item>
    /// <item>Court (11 §6.6.4, §12.2): «Достойный» by default; «Скромный» while in debt; «Блистательный» while the treasury
    /// is above the «Скупость казны» threshold (11 §3.2); never below the government minimum.</item>
    /// <item>Retinue (11 §10.3): disband one regiment when its upkeep exceeds the top of the army corridor; hire one
    /// regiment when below the target share and the rank limit, and the hire leaves the reserve intact.</item>
    /// <item>Great works (11 §5.4, §6.6.6, §12.2): a ruler of rank К+ founds the next phase of a Great work in a county
    /// of its realm (<see cref="GreatWorks.FunderOf"/>) once the treasury is above <see cref="AiBudgetRules.GreatWorkReserveMd12"/> (the first phase) or the
    /// reserve (later phases); while a first phase is pending, no new building is started (the treasury saves up).</item>
    /// <item>Construction (11 §12.2, §5.1, §5.3): start the building with the best payback (price / yearly gain, at most
    /// <see cref="AiBudgetRules.MaxPaybackYears"/>), or, when no income building qualifies, the cheapest building of a
    /// spend-down line (<see cref="AiBudgetRules.SpendDownLines"/>), when a slot is free and either the treasury above the
    /// reserve covers one month of all payments or all payments stay within the construction share of МД12. Projects are
    /// paid month by month from income and the treasury above the reserve (<see cref="EconomySystem"/>), so the AI does
    /// not hoard the full price first.</item>
    /// <item>Great feast (11 §6.6.6, §10.3 «деяния» 5–10 %): when the treasury stays at or above the reserve after paying
    /// it, at most once per <see cref="AiBudgetRules.FeastCooldownYears"/>.</item>
    /// </list>
    /// Nothing is started in debt stages ≥ 1 except the court cut and disbanding. Gold spent here (hire, feast) is added to
    /// <see cref="RulerRow.LastExpenses"/> and <see cref="RulerRow.LastBalance"/> (E-R9). Allocation-free after warm-up.
    /// </summary>
    public sealed class BudgetAiSystem : IMonthlySystem
    {
        private readonly BalanceTables _balance;
        private readonly EconomySystem _economy;
        private Fx[] _bestCost = new Fx[64];
        private Fx[] _bestGain = new Fx[64];
        private HoldingId[] _bestHolding = new HoldingId[64];
        private ushort[] _bestBuilding = new ushort[64];
        private CountyId[] _worstDirect = new CountyId[64];
        private Fx[] _worstDirectIncome = new Fx[64];
        private CountyId[] _bestAbstract = new CountyId[64];
        private Fx[] _bestAbstractIncome = new Fx[64];
        private Fx[] _hireSpend = new Fx[64];
        private Fx[] _deedSpend = new Fx[64];
        private Fx[] _spendCost = new Fx[64];
        private HoldingId[] _spendHolding = new HoldingId[64];
        private ushort[] _spendBuilding = new ushort[64];
        private int[] _active = new int[64];
        private Fx[] _monthly = new Fx[64];
        private bool[] _busyHolding = new bool[64];
        private bool[] _busyCounty = new bool[64];

        /// <summary>Creates the system reading the ledgers of <paramref name="economy"/>.</summary>
        public BudgetAiSystem(BalanceTables balance, EconomySystem economy)
        {
            _balance = balance ?? throw new ArgumentNullException(nameof(balance));
            _economy = economy ?? throw new ArgumentNullException(nameof(economy));
        }

        /// <inheritdoc/>
        public string Name => "budget_ai";

        /// <summary>Gold the AI of <paramref name="ruler"/> spent on hiring regiments in the last pulse.</summary>
        public Fx HireSpend(CharacterId ruler) => ruler.Index < _hireSpend.Length && _economy.TryGetLedger(ruler, out _) ? _hireSpend[ruler.Index] : Fx.Zero;

        /// <summary>Gold the AI of <paramref name="ruler"/> spent on solemn deeds (great feasts) in the last pulse.</summary>
        public Fx DeedSpend(CharacterId ruler) => ruler.Index < _deedSpend.Length && _economy.TryGetLedger(ruler, out _) ? _deedSpend[ruler.Index] : Fx.Zero;

        /// <inheritdoc/>
        public void RunMonthly(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int n = Math.Max(world.Characters.SlotCount, world.Rulers.Capacity);
            Grow(n);
            for (int i = 0; i < n; i++)
            {
                _bestHolding[i] = HoldingId.None;
                _worstDirect[i] = CountyId.None;
                _bestAbstract[i] = CountyId.None;
                _hireSpend[i] = Fx.Zero;
                _deedSpend[i] = Fx.Zero;
                _spendHolding[i] = HoldingId.None;
            }

            Fx price = _economy.PriceIndex;
            CountProjects(world, n);
            Survey(world, price);

            foreach (CharacterId id in world.Rulers)
            {
                if (!IsAi(world, id, out RealmLedger l) || l.Tier == TitleTier.None)
                {
                    continue;
                }

                ref RulerRow r = ref world.Rulers.Get(id);
                BalanceTenure(world, id, l);
                ChooseCourt(ref r, l);
                ManageRetinue(ref r, l, price, id);
                bool saving = FoundGreatWork(world, ref r, l, id, ctx.Date);
                if (!saving)
                {
                    StartConstruction(world, ref r, id);
                }

                HoldFeast(world, ref r, l, id, ctx.Date, saving);
            }
        }

        private bool IsAi(World world, CharacterId id, out RealmLedger l)
        {
            if (!_economy.TryGetLedger(id, out l))
            {
                return false;
            }

            return (world.Characters.Get(id).Flags & CharacterFlags.Player) == 0;
        }

        // One pass over the counties: the poorest direct county and the richest abstract county of every AI ruler, and the
        // best building project in its domain.
        private void Survey(World world, Fx price)
        {
            AiBudgetRules ai = _balance.Economy.AiBudget;
            foreach (CountyId cid in world.Counties)
            {
                ref CountyRow c = ref world.Counties.Get(cid);
                if (!world.Titles.Contains(c.Title))
                {
                    continue;
                }

                CharacterId holder = world.Titles.Get(c.Title).Holder;
                if (!IsAi(world, holder, out RealmLedger l))
                {
                    continue;
                }

                int k = holder.Index;
                Fx income = EconomyMath.CountyIncome(world, _balance, cid);
                if (c.Tenure == CountyTenure.Abstract)
                {
                    if (_bestAbstract[k].IsNone || income > _bestAbstractIncome[k])
                    {
                        _bestAbstract[k] = cid;
                        _bestAbstractIncome[k] = income;
                    }

                    continue;
                }

                ref RulerRow r = ref world.Rulers.Get(holder);

                // Never the kept county, never a county with a project under way (giving it away would abandon the paid part).
                if (!RealmSetup.IsKeptCounty(world, holder, cid) && !(cid.Index < _busyCounty.Length && _busyCounty[cid.Index])
                    && (_worstDirect[k].IsNone || income < _worstDirectIncome[k]))
                {
                    _worstDirect[k] = cid;
                    _worstDirectIncome[k] = income;
                }

                ref CharacterRow ch = ref world.Characters.Get(holder);
                GovernmentDef gov = _balance.Government(r.Government);
                Fx yearFactor = EconomyMath.ControlFactor(c) * (Fx.One + (_balance.Economy.StewardshipIncomePerPoint * ch.Stewardship)) * l.DomainLimitMultiplier * 12;
                int craft = EconomyMath.CraftQuarterLevel(world, _balance, c);
                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId hid = c.GetHolding(s);
                    if (!world.Holdings.Contains(hid))
                    {
                        continue;
                    }

                    HoldingRow h = world.Holdings.Get(hid);
                    if (h.Kind == HoldingKind.Empty || !(h.Owner.IsNone || h.Owner == holder) || (hid.Index < _busyHolding.Length && _busyHolding[hid.Index]))
                    {
                        continue;
                    }

                    for (int i = 0; i < ai.SpendDownLines.Length; i++)
                    {
                        int line = ai.SpendDownLines[i];
                        if (!CanRaise(world, holder, hid, line, out int level))
                        {
                            continue;
                        }

                        // Cheapest next level first; ties keep the earlier candidate (county, holding slot, line order).
                        Fx cost = Construction.QuoteBuild(world, _balance, holder, hid, line).Price;
                        if (_spendHolding[k].IsNone || cost < _spendCost[k])
                        {
                            _spendHolding[k] = hid;
                            _spendBuilding[k] = HoldingRow.PackBuilding(line, level + 1);
                            _spendCost[k] = cost;
                        }
                    }

                    for (int i = 0; i < ai.BuildLines.Length; i++)
                    {
                        int line = ai.BuildLines[i];
                        if (!CanRaise(world, holder, hid, line, out int level))
                        {
                            continue;
                        }

                        int at = SlotOf(h, line);

                        // Payback as in 11 §5.3: price of the level / yearly gain of having that level (vs. no building of the line).
                        HoldingRow without = h;
                        HoldingRow with = h;
                        ushort target = HoldingRow.PackBuilding(line, level + 1);
                        if (at < 0)
                        {
                            with.SetBuilding(FreeSlot(h), target);
                        }
                        else
                        {
                            without.SetBuilding(at, 0);
                            with.SetBuilding(at, target);
                        }

                        Fx gain = (EconomyMath.HoldingTax(_balance, with, c) - EconomyMath.HoldingTax(_balance, without, c)) * yearFactor;
                        if (gain <= Fx.Zero)
                        {
                            continue;
                        }

                        Fx cost = Construction.QuoteBuild(world, _balance, holder, hid, line).Price;
                        if (cost > ai.MaxPaybackYears * gain)
                        {
                            continue;
                        }

                        // Better payback: cost / gain smaller (cross-multiplied); ties keep the earlier candidate.
                        if (_bestHolding[k].IsNone || cost * _bestGain[k] < _bestCost[k] * gain)
                        {
                            _bestHolding[k] = hid;
                            _bestBuilding[k] = target;
                            _bestCost[k] = cost;
                            _bestGain[k] = gain;
                        }
                    }
                }
            }
        }

        private void BalanceTenure(World world, CharacterId id, in RealmLedger l)
        {
            int k = id.Index;
            if (l.DomainCounties > l.DomainLimit && !_worstDirect[k].IsNone)
            {
                world.Counties.Get(_worstDirect[k]).Tenure = CountyTenure.Abstract;
            }
            else if (l.DomainCounties < l.DomainLimit && !_bestAbstract[k].IsNone)
            {
                world.Counties.Get(_bestAbstract[k]).Tenure = CountyTenure.Direct;
            }
        }

        private void ChooseCourt(ref RulerRow r, in RealmLedger l)
        {
            AiBudgetRules ai = _balance.Economy.AiBudget;
            Fx md = Fx.Max(Fx.Zero, r.Md12);
            Fx reserve = ai.ReserveMd12 * md;
            CourtPomp want;
            if (r.DebtStage >= DebtStage.Empty)
            {
                want = CourtPomp.Modest;
            }
            else if (md > Fx.Zero && r.Gold > ai.SplendidAboveMd12[(int)l.Tier] * md)
            {
                want = CourtPomp.Splendid;
            }
            else if (r.Court == CourtPomp.Splendid && r.Gold > reserve)
            {
                want = CourtPomp.Splendid;
            }
            else
            {
                want = CourtPomp.Proper;
            }

            CourtPomp min = _balance.Government(r.Government).CourtMinimum;
            r.Court = EconomyMath.PompRank(want) < EconomyMath.PompRank(min) ? min : want;
        }

        private void ManageRetinue(ref RulerRow r, in RealmLedger l, Fx price, CharacterId id)
        {
            AiBudgetRules ai = _balance.Economy.AiBudget;
            int tier = (int)l.Tier;

            // At the debt limit the economy already disbands one regiment a month (11 §8.1 «по полку в месяц»).
            if (r.DebtStage != DebtStage.Limit && l.Gross > Fx.Zero && l.RetinueUpkeep > l.Gross * ai.ArmyShareMax[tier])
            {
                _economy.DisbandMostExpensive(ref r);
                return;
            }

            if (r.DebtStage != DebtStage.None)
            {
                return;
            }

            Fx unit = EconomyMath.RegimentUpkeep(_balance, ai.HireRegiment, price, r.Government);
            int limit = _balance.Economy.RetinueLimit[tier];
            if (r.TotalRegiments >= limit || unit <= Fx.Zero || l.RetinueUpkeep + unit > l.Gross * ai.ArmyShareTarget[tier])
            {
                return;
            }

            Fx hire = EconomyMath.RegimentHireCost(_balance, ai.HireRegiment, price);
            Fx reserve = ai.ReserveMd12 * Fx.Max(Fx.Zero, r.Md12);
            if (r.Gold - hire < reserve || r.GetRegiments(ai.HireRegiment) >= byte.MaxValue)
            {
                return;
            }

            r.Gold -= hire;
            r.LastExpenses += hire;
            r.LastBalance -= hire;
            r.SetRegiments(ai.HireRegiment, (byte)(r.GetRegiments(ai.HireRegiment) + 1));
            _hireSpend[id.Index] += hire;
        }

        private void StartConstruction(World world, ref RulerRow r, CharacterId id)
        {
            int k = id.Index;
            if (r.DebtStage != DebtStage.None)
            {
                return;
            }

            // Income building first (11 §5.3 payback); a spend-down building only when no income building qualifies.
            HoldingId holding = _bestHolding[k];
            ushort building = _bestBuilding[k];
            Fx cost = _bestCost[k];
            if (holding.IsNone)
            {
                holding = _spendHolding[k];
                building = _spendBuilding[k];
                cost = _spendCost[k];
            }

            if (holding.IsNone || !EconomyMath.IsDomainHolding(world, id, holding))
            {
                return;
            }

            AiBudgetRules ai = _balance.Economy.AiBudget;
            if (_active[k] >= Construction.QueueSize(_balance))
            {
                return;
            }

            int line = building >> 8;
            BuildQuote q = Construction.QuoteBuild(world, _balance, id, holding, line);
            Fx monthly = _monthly[k];
            Fx md = Fx.Max(Fx.Zero, r.Md12);
            Fx reserve = ai.ReserveMd12 * md;
            Fx share = world.Characters.Get(id).Stewardship >= ai.HighStewardship ? ai.ConstructionShareHighStewardship : ai.ConstructionShare;

            // Spend down to the reserve (s4/econ-sinks): the treasury above the reserve covers one month of all payments, or
            // the payments fit the construction share of МД12 (11 §12.2); the treasury must cover the deposit (16 §1.6.1: never
            // below 0). The deposit may dip under the reserve once: the AI pace of sprint 4 is kept (corridors of 11 §10).
            bool aboveReserve = r.Gold - reserve >= monthly + q.Monthly;
            bool withinShare = monthly + q.Monthly <= share * md;
            if ((!aboveReserve && !withinShare) || r.Gold < q.Deposit
                || Construction.CheckBuild(world, _balance, id, holding, line, out q) != BuildRefusal.None)
            {
                return;
            }

            Construction.Start(world, _balance, id, holding, line, q);
            _active[k]++;
            _monthly[k] += q.Monthly;
        }

        // Founds the next phase of a Great work held by the ruler (11 §5.4, §6.6.6 «Закладка», §12.2). Returns true while
        // a first phase is pending for lack of the 24 МД12 reserve: the ruler then starts no new building and saves up.
        private bool FoundGreatWork(World world, ref RulerRow r, in RealmLedger l, CharacterId id, GameDate date)
        {
            AiBudgetRules ai = _balance.Economy.AiBudget;
            IReadOnlyList<GreatWorkDef> defs = _balance.Economy.GreatWorks;
            if (l.Tier < ai.GreatWorkMinTier || defs.Count == 0)
            {
                return false;
            }

            Fx md = Fx.Max(Fx.Zero, r.Md12);
            int faith = world.Characters.Get(id).Faith;
            bool saving = false;
            int n = Math.Min(defs.Count, world.GreatWorks.Count);
            for (int i = 0; i < n; i++)
            {
                ref GreatWorkRow g = ref world.GreatWorks[i];
                GreatWorkDef def = defs[i];
                if (g.Active || GreatWorks.IsComplete(def, g) || date.Year < def.AvailableFrom
                    || GreatWorks.FunderOf(world, g, ai.GreatWorkMinTier) != id || !GreatWorks.FaithAllows(def, faith))
                {
                    continue;
                }

                Fx need = (g.PhasesDone == 0 && g.MonthsPaid == 0 ? ai.GreatWorkReserveMd12 : ai.ReserveMd12) * md;
                if (r.DebtStage == DebtStage.None && md > Fx.Zero && r.Gold > need)
                {
                    g.Active = true;
                    return false;
                }

                saving |= g.PhasesDone == 0 && g.MonthsPaid == 0;
            }

            return saving;
        }

        private void HoldFeast(World world, ref RulerRow r, in RealmLedger l, CharacterId id, GameDate date, bool savingForGreatWork)
        {
            AiBudgetRules ai = _balance.Economy.AiBudget;
            Fx md = r.Md12;
            // While a first phase of a Great work waits for its reserve (24 МД12 > the surplus threshold) the surplus feasts pause:
            // otherwise they would hold the treasury under the reserve for good and the saving would block construction forever.
            int cooldownDays = !savingForGreatWork && md > Fx.Zero && r.Gold > ai.SurplusFeastAboveMd12 * md ? ai.SurplusFeastCooldownMonths * 30 : ai.FeastCooldownYears * 365;
            if (r.DebtStage != DebtStage.None || md <= Fx.Zero || (date - r.LastFeastOn) < cooldownDays
                || r.Gold - Ceremonies.GoldCost(_balance, CeremonyKind.GreatFeast, l.Tier, md) < ai.ReserveMd12 * md)
            {
                return;
            }

            if (Ceremonies.Perform(world, _balance, id, CeremonyKind.GreatFeast, l.Tier, out Fx paid))
            {
                ref RulerRow after = ref world.Rulers.Get(id);
                after.LastFeastOn = date;
                after.LastExpenses += paid;
                after.LastBalance -= paid;
                _deedSpend[id.Index] += paid;
            }
        }

        // The shared construction rules (16 §1): ownership, government and era limits, innovations, places, slots, enemies.
        private bool CanRaise(World world, CharacterId ruler, HoldingId hid, int line, out int level)
        {
            level = Construction.LevelOf(world.Holdings.Get(hid), line);
            return Construction.CheckTarget(world, _balance, ruler, hid, line, true) == BuildRefusal.None;
        }

        // Projects per payer (count and Σ monthly) and busy holdings / counties, one pass over the projects.
        private void CountProjects(World world, int n)
        {
            for (int i = 0; i < n; i++)
            {
                _active[i] = 0;
                _monthly[i] = Fx.Zero;
            }

            int holdings = world.Holdings.SlotCount;
            if (_busyHolding.Length < holdings)
            {
                _busyHolding = new bool[Math.Max(holdings, _busyHolding.Length * 2)];
            }

            int counties = world.Counties.SlotCount;
            if (_busyCounty.Length < counties)
            {
                _busyCounty = new bool[Math.Max(counties, _busyCounty.Length * 2)];
            }

            Array.Clear(_busyHolding, 0, _busyHolding.Length);
            Array.Clear(_busyCounty, 0, _busyCounty.Length);
            var projects = world.Works.Projects;
            for (int i = 0; i < projects.Count; i++)
            {
                BuildProject p = projects[i];
                CharacterId payer = Construction.PayerOf(world, p);
                if (!payer.IsNone && payer.Index < n)
                {
                    _active[payer.Index]++;
                    _monthly[payer.Index] += p.Monthly;
                }

                if (p.Kind == ProjectKind.Build && p.Holding.Index < _busyHolding.Length)
                {
                    _busyHolding[p.Holding.Index] = true;
                }

                if (p.County.Index < _busyCounty.Length)
                {
                    _busyCounty[p.County.Index] = true;
                }
            }
        }

        private static int SlotOf(in HoldingRow h, int line)
        {
            for (int s = 0; s < HoldingRow.BuildingSlots; s++)
            {
                ushort packed = h.GetBuilding(s);
                if ((packed & 0xFF) > 0 && (packed >> 8) == line)
                {
                    return s;
                }
            }

            return -1;
        }

        private static int FreeSlot(in HoldingRow h)
        {
            for (int s = 0; s < HoldingRow.BuildingSlots; s++)
            {
                if ((h.GetBuilding(s) & 0xFF) == 0)
                {
                    return s;
                }
            }

            return -1;
        }

        private void Grow(int n)
        {
            if (n <= _bestCost.Length)
            {
                return;
            }

            int size = _bestCost.Length;
            while (size < n)
            {
                size *= 2;
            }

            _bestCost = new Fx[size];
            _bestGain = new Fx[size];
            _bestHolding = new HoldingId[size];
            _bestBuilding = new ushort[size];
            _worstDirect = new CountyId[size];
            _worstDirectIncome = new Fx[size];
            _bestAbstract = new CountyId[size];
            _bestAbstractIncome = new Fx[size];
            _hireSpend = new Fx[size];
            _deedSpend = new Fx[size];
            _spendCost = new Fx[size];
            _spendHolding = new HoldingId[size];
            _spendBuilding = new ushort[size];
            _active = new int[size];
            _monthly = new Fx[size];
        }
    }
}
