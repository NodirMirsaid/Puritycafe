using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// AI budget policy (11 §12.2), run on the 1st of every month right after <see cref="EconomySystem"/> for every
    /// ruler that is not controlled by the player. Deterministic rules, one action of each kind per month:
    /// <list type="number">
    /// <item>Domain limit (ADR-S3-01): a domain over the limit gives its poorest county (never the capital) to an unnamed
    /// holder (abstract tenure); a domain under the limit takes back its richest abstract county.</item>
    /// <item>Court (11 §6.6.4): «Достойный» by default; «Скромный» while in debt; «Блистательный» while the treasury is above
    /// the top of the reserve corridor (11 §10.4, §3.2); never below the government minimum.</item>
    /// <item>Retinue (11 §10.3): disband one regiment when its upkeep exceeds the top of the army corridor; hire one
    /// regiment when below the target share and the rank limit, and the hire leaves the reserve intact.</item>
    /// <item>Construction (11 §12.2, §5.1, §5.3): start the building with the best payback (price / yearly gain, at most
    /// <see cref="AiBudgetRules.MaxPaybackYears"/>) when a slot is free and either the treasury above the reserve covers
    /// the price and all unpaid projects, or all monthly payments stay within the construction share of МД12.</item>
    /// </list>
    /// Nothing happens in debt stages ≥ 1 except the court cut and disbanding. Allocation-free after warm-up.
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
            }

            Fx price = _economy.PriceIndex;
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
                StartConstruction(world, ref r, id);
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
                if (!RealmSetup.IsKeptCounty(world, holder, cid) && !HasProjectIn(world, r, c)
                    && (_worstDirect[k].IsNone || income < _worstDirectIncome[k]))
                {
                    _worstDirect[k] = cid;
                    _worstDirectIncome[k] = income;
                }

                ref CharacterRow ch = ref world.Characters.Get(holder);
                int maxLevel = Math.Min(BuildingDef.MaxLevel, _balance.Government(r.Government).MaxBuildingLevel);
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
                    if (h.Kind == HoldingKind.Empty || !(h.Owner.IsNone || h.Owner == holder) || HasProject(r, hid))
                    {
                        continue;
                    }

                    int used = 0;
                    for (int b = 0; b < HoldingRow.BuildingSlots; b++)
                    {
                        used += (h.GetBuilding(b) & 0xFF) > 0 ? 1 : 0;
                    }

                    for (int i = 0; i < ai.BuildLines.Length; i++)
                    {
                        int line = ai.BuildLines[i];
                        BuildingDef bd = _balance.Buildings[line];
                        if (!bd.CanBuildIn(h.Kind))
                        {
                            continue;
                        }

                        int at = SlotOf(h, line);
                        int level = at < 0 ? 0 : h.GetBuilding(at) & 0xFF;
                        if (level >= maxLevel || (at < 0 && used >= _balance.Holding(h.Kind).BuildingSlots))
                        {
                            continue;
                        }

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

                        Fx cost = EconomyMath.ConstructionCost(_balance, level + 1, price, c.Terrain, ch.Stewardship, craft);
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
            r.SetRegiments(ai.HireRegiment, (byte)(r.GetRegiments(ai.HireRegiment) + 1));
            _hireSpend[id.Index] += hire;
        }

        private void StartConstruction(World world, ref RulerRow r, CharacterId id)
        {
            int k = id.Index;
            if (r.DebtStage != DebtStage.None || _bestHolding[k].IsNone || !EconomyMath.IsDomainHolding(world, id, _bestHolding[k]))
            {
                return;
            }

            AiBudgetRules ai = _balance.Economy.AiBudget;
            int free = -1, active = 0;
            Fx committed = Fx.Zero, monthly = Fx.Zero;
            for (int s = 0; s < RulerRow.ConstructionSlots; s++)
            {
                ConstructionSlot cs = r.GetConstruction(s);
                if (cs.IsActive)
                {
                    active++;
                    committed += cs.Remaining;
                    monthly += cs.Monthly;
                }
                else if (free < 0)
                {
                    free = s;
                }
            }

            if (free < 0 || active >= _balance.Economy.ConstructionQueue)
            {
                return;
            }

            Fx cost = _bestCost[k];
            int level = _bestBuilding[k] & 0xFF;
            int months = EconomyMath.ConstructionMonths(_balance.Economy, level);
            Fx pay = cost / months;
            Fx md = Fx.Max(Fx.Zero, r.Md12);
            Fx reserve = ai.ReserveMd12 * md;
            Fx share = world.Characters.Get(id).Stewardship >= ai.HighStewardship ? ai.ConstructionShareHighStewardship : ai.ConstructionShare;
            bool aboveReserve = r.Gold - committed - cost >= reserve;
            bool withinShare = monthly + pay <= share * md && r.Gold >= committed + cost;
            if (!aboveReserve && !withinShare)
            {
                return;
            }

            r.SetConstruction(free, new ConstructionSlot { Holding = _bestHolding[k], Building = _bestBuilding[k], MonthsLeft = (byte)months, Monthly = pay });
        }

        private static bool HasProject(in RulerRow r, HoldingId holding)
        {
            for (int s = 0; s < RulerRow.ConstructionSlots; s++)
            {
                ConstructionSlot cs = r.GetConstruction(s);
                if (cs.IsActive && cs.Holding == holding)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasProjectIn(World world, in RulerRow r, in CountyRow county)
        {
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = county.GetHolding(s);
                if (world.Holdings.Contains(hid) && HasProject(r, hid))
                {
                    return true;
                }
            }

            return false;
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
        }
    }
}
