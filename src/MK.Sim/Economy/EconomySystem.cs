using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.Works;

namespace MK.Sim.Economy
{
    /// <summary>One ruler's monthly economy (11 §6.7 "Казна" lines).</summary>
    public struct RealmLedger
    {
        /// <summary>The ruler.</summary>
        public CharacterId Ruler;

        /// <summary>Highest title tier.</summary>
        public TitleTier Tier;

        /// <summary>Number of counties in the domain (county titles held).</summary>
        public int DomainCounties;

        /// <summary>Domain limit.</summary>
        public int DomainLimit;

        /// <summary>Σ county income (holdings owned × control) before stewardship.</summary>
        public Fx DomainRaw;

        /// <summary>Domain-limit multiplier.</summary>
        public Fx DomainLimitMultiplier;

        /// <summary>Domain income (11 §6.2).</summary>
        public Fx DomainIncome;

        /// <summary>Number of counties held in abstract tenure (ADR-S3-01): not in the domain, pay the vassal share.</summary>
        public int AbstractCounties;

        /// <summary>Σ county income of the abstract-tenure counties (before the vassal rate).</summary>
        public Fx AbstractRaw;

        /// <summary>Vassal share paid by the unnamed holders of abstract-tenure counties (part of <see cref="VassalIncome"/>).</summary>
        public Fx AbstractIncome;

        /// <summary>Income from direct vassals (11 §6.3), including <see cref="AbstractIncome"/>.</summary>
        public Fx VassalIncome;

        /// <summary>МД12 after the pulse (11 §8.1).</summary>
        public Fx Md12;

        /// <summary>Debt stage after the pulse (11 §8.1).</summary>
        public DebtStage DebtStage;

        /// <summary>Gross income: domain + vassals.</summary>
        public Fx Gross;

        /// <summary>Paid to the liege.</summary>
        public Fx PaidToLiege;

        /// <summary>
        /// Multiplier of <see cref="PaidToLiege"/> by the opinion of the liege (20 §4.3, <see cref="VassalContracts.TaxMultiplier"/>):
        /// below 1 are arrears («недоимки»). 0 for a ruler without a liege.
        /// </summary>
        public Fx TaxMultiplier;

        /// <summary>Retinue upkeep.</summary>
        public Fx RetinueUpkeep;

        /// <summary>Raised levy upkeep.</summary>
        public Fx LevyUpkeep;

        /// <summary>Court upkeep.</summary>
        public Fx CourtUpkeep;

        /// <summary>Upkeep of the burh garrisons of the domain (16 §1.4.1.1: 0,002 gold a man a month; reported with the levy).</summary>
        public Fx BurhUpkeep;

        /// <summary>Domain income bonus (fraction) of the mints (16 §1.4.3) and the Treasurer's «Собирать подати» (17 §8).</summary>
        public Fx DomainBonus;

        /// <summary>Mints counted for <see cref="DomainBonus"/> (at most <see cref="Works.WorksRules.MintMaxPerRealm"/>).</summary>
        public int Mints;

        /// <summary>Construction payments of this month (11 §6.7: price spread evenly over the build time).</summary>
        public Fx ConstructionSpend;

        /// <summary>Great work payments of this month (11 §5.4: a phase is paid evenly over its years).</summary>
        public Fx GreatWorkSpend;

        /// <summary>Prestige gained this month.</summary>
        public Fx PrestigeGain;

        /// <summary>Piety gained this month.</summary>
        public Fx PietyGain;

        /// <summary>
        /// Gold moved by the war systems since the previous pulse (mercenaries, danegeld, loot, ransom, bribes, transport,
        /// claims; integ/war). Already applied to the treasury by <see cref="Treasury"/>: not part of <see cref="Net"/>,
        /// <see cref="Expenses"/> or <see cref="RecurringNet"/> (МД12 stays the peace-time recurring net).
        /// </summary>
        public WarFlows War;

        /// <summary>Total expenses (retinue, raised levy, court, construction, Great works).</summary>
        public readonly Fx Expenses => RetinueUpkeep + LevyUpkeep + BurhUpkeep + CourtUpkeep + ConstructionSpend + GreatWorkSpend;

        /// <summary>Recurring net used for МД12: gross − liege − retinue − levy − court (construction and Great works are investment).</summary>
        public readonly Fx RecurringNet => Gross - PaidToLiege - RetinueUpkeep - LevyUpkeep - BurhUpkeep - CourtUpkeep;

        /// <summary>Net change of gold in peace: gross − liege − retinue − court (11 §6.8 "Сальдо мира").</summary>
        public readonly Fx NetPeace => Gross - PaidToLiege - RetinueUpkeep - BurhUpkeep - CourtUpkeep;

        /// <summary>Net change of gold applied by the pulse: gross − liege − all expenses.</summary>
        public readonly Fx Net => Gross - PaidToLiege - Expenses;

        /// <summary>Net change of gold over the month: the pulse <see cref="Net"/> plus the war flows booked since the previous pulse.</summary>
        public readonly Fx NetWithWar => Net + War.Net + War.Construction;
    }

    /// <summary>How a county pays its ruler (20 §3.1, §3.3).</summary>
    public enum CountyIncomeKind : byte
    {
        /// <summary>A county of the domain: the whole income with the ruler's multipliers.</summary>
        Direct = 0,

        /// <summary>A county in abstract tenure: the vassal share of the contract.</summary>
        Abstract = 1,

        /// <summary>A holding owned in a county of another holder: domain income, but the county is not in the domain.</summary>
        Holding = 2,
    }

    /// <summary>What one county gives to one ruler in a month (20 §3.3): its part of the <see cref="RealmLedger"/>.</summary>
    public struct CountyIncomeRow
    {
        /// <summary>County.</summary>
        public CountyId County;

        /// <summary>Who takes the income.</summary>
        public CharacterId Ruler;

        /// <summary>Kind.</summary>
        public CountyIncomeKind Kind;

        /// <summary>Tax × control before the ruler's multipliers.</summary>
        public Fx Raw;

        /// <summary>The part that reaches the ruler: Σ over Direct and Holding = <see cref="RealmLedger.DomainIncome"/>, Σ over Abstract = <see cref="RealmLedger.AbstractIncome"/>.</summary>
        public Fx Take;
    }

    /// <summary>
    /// Monthly realm economy, run on the 1st of every month (07 §4.3 step 5, 11 §2.1): county and domain
    /// income, abstract holdings (ADR-S3-01), vassal shares bottom-up through the liege tree, retinue / raised levy /
    /// court / construction expenses (11 §6.6, §6.7), treasury accumulation, МД12, debt stages (11 §8.1), prestige
    /// and piety. Results depend only on the state at the start of the pulse (everything is computed first, then
    /// applied), so the order of rulers does not matter. Scratch buffers are reused between months.
    /// </summary>
    public sealed class EconomySystem : IMonthlySystem
    {
        private readonly BalanceTables _balance;
        private RealmLedger[] _ledgers = new RealmLedger[64];
        private bool[] _has = new bool[64];
        private int[] _depth = new int[64];
        private Fx[] _available = new Fx[64];
        private bool[] _greatWorkPaid = Array.Empty<bool>();
        private StallReason[] _projectStall = new StallReason[32];
        private CharacterId[] _projectPayer = new CharacterId[32];
        private readonly List<int> _actors = new List<int>();
        private readonly List<int> _order = new List<int>();
        private readonly List<CountyIncomeRow> _counties = new List<CountyIncomeRow>(256);
        private GameDate _date;

        /// <summary>Creates the system.</summary>
        public EconomySystem(BalanceTables balance)
        {
            _balance = balance ?? throw new ArgumentNullException(nameof(balance));
        }

        /// <inheritdoc/>
        public string Name => "economy";

        /// <inheritdoc/>
        public void RunMonthly(World world, in TickContext ctx)
        {
            Compute(world, ctx.Date);
            Apply(world);
        }

        /// <summary>Price index of the last <see cref="Compute"/>.</summary>
        public Fx PriceIndex { get; private set; } = Fx.One;

        /// <summary>Ledger of <paramref name="ruler"/> from the last <see cref="Compute"/>; false when it has none.</summary>
        public bool TryGetLedger(CharacterId ruler, out RealmLedger ledger)
        {
            if (ruler.Index < _has.Length && _has[ruler.Index] && _ledgers[ruler.Index].Ruler == ruler)
            {
                ledger = _ledgers[ruler.Index];
                return true;
            }

            ledger = default;
            return false;
        }

        /// <summary>
        /// Income of <paramref name="ruler"/> by county from the last <see cref="Compute"/> or <see cref="Preview"/>, in county slot
        /// order (appended to a cleared <paramref name="into"/>).
        /// </summary>
        public void CountiesOf(CharacterId ruler, List<CountyIncomeRow> into)
        {
            if (into is null)
            {
                throw new ArgumentNullException(nameof(into));
            }

            into.Clear();
            for (int i = 0; i < _counties.Count; i++)
            {
                if (_counties[i].Ruler == ruler)
                {
                    into.Add(_counties[i]);
                }
            }
        }

        /// <summary>
        /// Income of <paramref name="ruler"/> by county if the pulse ran on today's world (20 §3.3): a pure function by the same
        /// code as the ledger, so the sums equal <see cref="RealmLedger.DomainIncome"/> and <see cref="RealmLedger.AbstractIncome"/>.
        /// </summary>
        public static List<CountyIncomeRow> CountyBreakdown(World world, BalanceTables balance, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var economy = new EconomySystem(balance);
            economy.Preview(world, world.Date);
            var rows = new List<CountyIncomeRow>();
            economy.CountiesOf(ruler, rows);
            return rows;
        }

        /// <summary>
        /// Makes sure every live title holder and every live liege above one has a ruler entry
        /// (<see cref="World.EnsureRuler"/>), in title slot order.
        /// </summary>
        public static void EnsureRulers(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int bound = world.Characters.Count;
            foreach (TitleId t in world.Titles)
            {
                CharacterId c = world.Titles.Get(t).Holder;
                int steps = 0;
                while (world.Characters.Contains(c) && world.Characters.Get(c).IsAlive && steps++ <= bound)
                {
                    if (world.Rulers.Contains(c))
                    {
                        // Lieges above an existing ruler were ensured when it was created or will be by its own titles.
                        c = world.Characters.Get(c).Liege;
                        continue;
                    }

                    world.EnsureRuler(c);
                    c = world.Characters.Get(c).Liege;
                }
            }
        }

        /// <summary>Computes all ledgers for the pulse on <paramref name="date"/> without changing the world (except creating missing ruler entries).</summary>
        public void Compute(World world, GameDate date)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            EnsureRulers(world);
            ComputeLedgers(world, date);
        }

        /// <summary>
        /// The ledgers of a pulse on <paramref name="date"/> for the screens: like <see cref="Compute"/>, but the world stays
        /// untouched — a title holder without a ruler entry simply has no ledger yet.
        /// </summary>
        public void Preview(World world, GameDate date)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ComputeLedgers(world, date);
        }

        private void ComputeLedgers(World world, GameDate date)
        {
            EconomyConstants e = _balance.Economy;
            Fx priceIndex = e.PriceIndexAt(date.Year);
            PriceIndex = priceIndex;
            _date = date;
            int n = Math.Max(world.Characters.SlotCount, world.Rulers.Capacity);
            Grow(n);
            Array.Clear(_ledgers, 0, _ledgers.Length);
            Array.Clear(_has, 0, _has.Length);
            Array.Clear(_depth, 0, _depth.Length);
            Array.Clear(_available, 0, _available.Length);
            _counties.Clear();

            // 1. Economic actors: live characters with a ruler entry.
            foreach (CharacterId r in world.Rulers)
            {
                if (world.Characters.Contains(r) && world.Characters.Get(r).IsAlive)
                {
                    _has[r.Index] = true;
                    _ledgers[r.Index].Ruler = r;
                    _ledgers[r.Index].War = world.GoldFlows.Month(r);
                }
            }

            // 2. Counties: holdings' tax × control goes to the holding owner (or the county holder).
            foreach (CountyId cid in world.Counties)
            {
                ref CountyRow c = ref world.Counties.Get(cid);
                if (!world.Titles.Contains(c.Title))
                {
                    continue;
                }

                CharacterId holder = world.Titles.Get(c.Title).Holder;
                bool isAbstract = c.Tenure == CountyTenure.Abstract;
                if (IsActor(holder))
                {
                    if (isAbstract)
                    {
                        _ledgers[holder.Index].AbstractCounties++;
                    }
                    else
                    {
                        _ledgers[holder.Index].DomainCounties++;
                    }

                    AddCountyIncome(cid, holder, isAbstract ? CountyIncomeKind.Abstract : CountyIncomeKind.Direct, Fx.Zero);
                }

                Fx control = EconomyMath.ControlFactor(c);
                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId hid = c.GetHolding(s);
                    if (!world.Holdings.Contains(hid))
                    {
                        continue;
                    }

                    ref HoldingRow h = ref world.Holdings.Get(hid);
                    if (h.Kind == HoldingKind.Empty)
                    {
                        continue;
                    }

                    CharacterId owner = h.Owner.IsNone ? holder : h.Owner;
                    if (!IsActor(owner))
                    {
                        continue;
                    }

                    Fx tax = EconomyMath.HoldingTax(_balance, h, c) * control;
                    if (isAbstract && owner == holder)
                    {
                        // The unnamed holder keeps the holding (and its piety) and pays the vassal share (05 §10.1, 11 §6.3).
                        _ledgers[owner.Index].AbstractRaw += tax;
                        AddCountyIncome(cid, owner, CountyIncomeKind.Abstract, tax);
                        continue;
                    }

                    ref RealmLedger lo = ref _ledgers[owner.Index];
                    lo.DomainRaw += tax;
                    AddCountyIncome(cid, owner, owner == holder ? CountyIncomeKind.Direct : CountyIncomeKind.Holding, tax);
                    lo.PietyGain += _balance.Holding(h.Kind).PietyToOwner + Fortifications.HoldingPiety(_balance, h);
                    lo.BurhUpkeep += Fortifications.BurhUpkeep(world, _balance, h);
                    int mint = _balance.Works.MintLine >= 0 ? Construction.LevelOf(h, _balance.Works.MintLine) : 0;
                    if (mint > 0 && lo.Mints < _balance.Works.MintMaxPerRealm)
                    {
                        // 16 §1.4.3: the first mint at full value, the second and third × 0,5 (holdings in county slot order).
                        LevelSlice? ms = _balance.Works.Level(_balance.Works.MintLine, mint);
                        Fx pct = ms != null ? ms.DomainIncomePct : Fx.Zero;
                        lo.DomainBonus += lo.Mints == 0 ? pct : pct * _balance.Works.MintExtraShare;
                        lo.Mints++;
                    }
                }
            }

            // 3. Domain income, depth in the liege tree.
            _actors.Clear();
            int maxDepth = 0;
            int bound = world.Characters.Count;
            foreach (CharacterId r in world.Rulers)
            {
                if (!IsActor(r))
                {
                    continue;
                }

                ref RealmLedger l = ref _ledgers[r.Index];
                ref CharacterRow ch = ref world.Characters.Get(r);
                l.Tier = world.TopTier(r);
                l.DomainLimit = EconomyMath.DomainLimit(e, ch.Stewardship, l.Tier);
                l.DomainLimitMultiplier = EconomyMath.DomainLimitMultiplier(e, l.DomainCounties, l.DomainLimit);
                l.DomainIncome = EconomyMath.DomainIncome(e, l.DomainRaw, ch.Stewardship, l.DomainLimitMultiplier);
                if (Council.TaskActiveOn(world, _balance, r, CouncilSeatKind.Treasurer, CouncilTask.Taxes, CountyId.None))
                {
                    l.DomainBonus += _balance.Works.Council.TreasurerTaxPerPoint * Council.SeatSkill(world, _balance, r, CouncilSeatKind.Treasurer);
                }

                if (Council.TaskActiveOn(world, _balance, r, CouncilSeatKind.Chaplain, CouncilTask.Church, CountyId.None))
                {
                    l.PietyGain += _balance.Works.Council.ChaplainPietyPer5 * (Council.SeatSkill(world, _balance, r, CouncilSeatKind.Chaplain) / 5);
                }

                l.DomainIncome += l.DomainIncome * l.DomainBonus;
                l.AbstractIncome = EconomyMath.VassalShare(_balance, l.AbstractRaw, world.Rulers.Get(r));
                l.VassalIncome += l.AbstractIncome;

                int depth = 0;
                CharacterId up = ch.Liege;
                while (IsActor(up) && depth <= bound)
                {
                    depth++;
                    up = world.Characters.Get(up).Liege;
                }

                _depth[r.Index] = depth;
                maxDepth = Math.Max(maxDepth, depth);
                _actors.Add(r.Index);
            }

            // 3b. The same multipliers county by county (20 §3.3).
            for (int i = 0; i < _counties.Count; i++)
            {
                CountyIncomeRow row = _counties[i];
                ref RealmLedger l = ref _ledgers[row.Ruler.Index];
                if (row.Kind == CountyIncomeKind.Abstract)
                {
                    row.Take = EconomyMath.VassalShare(_balance, row.Raw, world.Rulers.Get(row.Ruler));
                }
                else
                {
                    row.Take = EconomyMath.DomainIncome(e, row.Raw, world.Characters.Get(row.Ruler).Stewardship, l.DomainLimitMultiplier);
                    row.Take += row.Take * l.DomainBonus;
                }

                _counties[i] = row;
            }

            // 4. Bottom-up: vassals (deeper) first, so a liege's gross includes its vassals' shares. Order: depth
            //    descending, then slot ascending (a total order; bucket pass instead of a comparison sort, which
            //    would allocate a delegate every month).
            _order.Clear();
            for (int d = maxDepth; d >= 0; d--)
            {
                for (int i = 0; i < _actors.Count; i++)
                {
                    if (_depth[_actors[i]] == d)
                    {
                        _order.Add(_actors[i]);
                    }
                }
            }

            for (int i = 0; i < _order.Count; i++)
            {
                int idx = _order[i];
                ref RealmLedger l = ref _ledgers[idx];
                l.Gross = l.DomainIncome + l.VassalIncome;
                CharacterId liege = world.Characters.Get(l.Ruler).Liege;
                if (IsActor(liege) && liege != l.Ruler)
                {
                    Fx share = VassalContracts.TaxShare(world, _balance, l.Gross, l.Ruler, liege, out l.TaxMultiplier);
                    l.PaidToLiege = share;
                    _ledgers[liege.Index].VassalIncome += share;
                }
            }

            // 5. Expenses and prestige.
            for (int i = 0; i < _order.Count; i++)
            {
                ref RealmLedger l = ref _ledgers[_order[i]];
                ref RulerRow r = ref world.Rulers.Get(l.Ruler);
                l.RetinueUpkeep = EconomyMath.RetinueUpkeep(_balance, r, priceIndex);
                l.LevyUpkeep = EconomyMath.LevyUpkeep(e, r.RaisedLevy, priceIndex);
                l.CourtUpkeep = EconomyMath.CourtUpkeep(e, l.Gross, r.Court, l.Tier);
                l.PrestigeGain = EconomyMath.MonthlyPrestige(e, r.Court, l.Tier);

                // Construction is paid only while the treasury is above the debt stage «Долг» (11 §8.1: стройки на паузе).
                // An AI realm pays a project only while the treasury stays at or above its reserve after the payment
                // (11 §12.2 «целевой резерв»): the project waits otherwise (pay-as-you-go, s4/econ-sinks). The player pays
                // while the treasury and the month's income cover the payment (16 §1.6.1).
                bool ai = (world.Characters.Get(l.Ruler).Flags & CharacterFlags.Player) == 0;
                Fx available = r.Gold + l.RecurringNet - (ai ? e.AiBudget.ReserveMd12 * Fx.Max(Fx.Zero, r.Md12) : Fx.Zero);
                _available[_order[i]] = r.DebtStage < DebtStage.Debt ? available : Fx.MinValue;
            }

            // 5b. Construction projects (16 §1.6), in creation order: the domain holder of the holding pays the month.
            ComputeProjects(world, date);

            // 6. Great works (11 §5.4): the funder (GreatWorks.FunderOf) pays an active phase after the building projects, under the same
            //    rules (paused from «Долг»; an AI pays only above its reserve); +0,5 prestige a month while paid; a
            //    complete work gives its prestige and piety every month. Works are visited in table order.
            ComputeGreatWorks(world, priceIndex);
        }

        // Rows of one county are neighbours: the search looks back only inside the county.
        private void AddCountyIncome(CountyId county, CharacterId ruler, CountyIncomeKind kind, Fx raw)
        {
            for (int i = _counties.Count - 1; i >= 0 && _counties[i].County == county; i--)
            {
                CountyIncomeRow row = _counties[i];
                if (row.Ruler == ruler && row.Kind == kind)
                {
                    row.Raw += raw;
                    _counties[i] = row;
                    return;
                }
            }

            _counties.Add(new CountyIncomeRow { County = county, Ruler = ruler, Kind = kind, Raw = raw });
        }

        private void ComputeProjects(World world, GameDate date)
        {
            List<BuildProject> projects = world.Works.Projects;
            if (_projectStall.Length < projects.Count)
            {
                int size = _projectStall.Length;
                while (size < projects.Count)
                {
                    size *= 2;
                }

                _projectStall = new StallReason[size];
                _projectPayer = new CharacterId[size];
            }

            for (int i = 0; i < projects.Count; i++)
            {
                BuildProject p = projects[i];
                CharacterId payer = Construction.PayerOf(world, p);
                _projectPayer[i] = IsActor(payer) ? payer : CharacterId.None;
                if (_projectPayer[i].IsNone)
                {
                    _projectStall[i] = StallReason.None;
                    continue;
                }

                StallReason stall;
                if (p.StartedOn >= date)
                {
                    stall = StallReason.Waiting;
                }
                else if (world.Rulers.Get(payer).DebtStage >= DebtStage.Debt)
                {
                    stall = StallReason.Debt;
                }
                else if (_balance.Works.SiegeStalls && Construction.EnemyIn(world, payer, p.County))
                {
                    stall = StallReason.Siege;
                }
                else if (Construction.RaidedRecently(world, _balance, p.County))
                {
                    stall = StallReason.Raid;
                }
                else if (_available[payer.Index] >= p.Monthly)
                {
                    stall = StallReason.None;
                    _ledgers[payer.Index].ConstructionSpend += p.Monthly;
                    _available[payer.Index] -= p.Monthly;
                }
                else
                {
                    stall = StallReason.Gold;
                }

                _projectStall[i] = stall;
            }
        }

        private void ComputeGreatWorks(World world, Fx priceIndex)
        {
            IReadOnlyList<GreatWorkDef> defs = _balance.Economy.GreatWorks;
            int n = Math.Min(defs.Count, world.GreatWorks.Count);
            if (_greatWorkPaid.Length < n)
            {
                _greatWorkPaid = new bool[n];
            }

            Array.Clear(_greatWorkPaid, 0, _greatWorkPaid.Length);
            for (int i = 0; i < n; i++)
            {
                ref GreatWorkRow g = ref world.GreatWorks[i];
                CharacterId holder = GreatWorks.FunderOf(world, g, _balance.Economy.AiBudget.GreatWorkMinTier);
                if (!IsActor(holder))
                {
                    continue;
                }

                ref RealmLedger l = ref _ledgers[holder.Index];
                GreatWorkDef def = defs[i];
                if (GreatWorks.IsComplete(def, g))
                {
                    l.PrestigeGain += def.PrestigeMonthly;
                    l.PietyGain += def.PietyMonthly;
                    continue;
                }

                Fx pay = GreatWorks.MonthlyPayment(def, priceIndex);
                if (g.Active && _available[holder.Index] >= pay)
                {
                    l.GreatWorkSpend += pay;
                    l.PrestigeGain += _balance.Economy.GreatWorkBuildingPrestige;
                    _available[holder.Index] -= pay;
                    _greatWorkPaid[i] = true;
                }
            }
        }

        // A paid month advances the phase; the last month of a phase completes it and ends the foundation (the next
        // phase has to be founded again, 11 §5.4 rule 3).
        private void AdvanceGreatWorks(World world)
        {
            IReadOnlyList<GreatWorkDef> defs = _balance.Economy.GreatWorks;
            int n = Math.Min(Math.Min(defs.Count, world.GreatWorks.Count), _greatWorkPaid.Length);
            for (int i = 0; i < n; i++)
            {
                if (!_greatWorkPaid[i])
                {
                    continue;
                }

                ref GreatWorkRow g = ref world.GreatWorks[i];
                g.MonthsPaid++;
                if (g.MonthsPaid >= defs[i].PhaseMonths)
                {
                    g.PhasesDone++;
                    g.MonthsPaid = 0;
                    g.Active = false;
                }
            }
        }

        /// <summary>Applies the ledgers of the last <see cref="Compute"/> to the treasuries, in slot order.</summary>
        public void Apply(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (CharacterId id in world.Rulers)
            {
                if (!IsActor(id) || _ledgers[id.Index].Ruler != id)
                {
                    continue;
                }

                ref RealmLedger l = ref _ledgers[id.Index];
                ref RulerRow r = ref world.Rulers.Get(id);
                Fx net = l.Net;
                r.Gold += net;
                r.Prestige += l.PrestigeGain;
                r.Piety += l.PietyGain;
                r.LastDomainIncome = l.DomainIncome;
                r.LastVassalIncome = l.VassalIncome;
                r.LastPaidToLiege = l.PaidToLiege;
                r.LastExpenses = l.Expenses;
                r.LastBalance = net;

                // МД12 and the debt ladder (11 §8.1).
                EconomyConstants e = _balance.Economy;
                r.Md12 = EconomyMath.NextMd12(e, r.Md12, l.RecurringNet);
                DebtStage before = r.DebtStage;
                r.DebtStage = EconomyMath.DebtStageOf(e, r.Gold, EconomyMath.DebtScale(e, r.Md12, l.Gross));
                if (r.DebtStage == DebtStage.Limit)
                {
                    if (before != DebtStage.Limit)
                    {
                        // Minimal default (11 §8.3): no loans yet, so reaching the limit is the default; remembered for loan rates.
                        r.Defaults = (byte)Math.Min(byte.MaxValue, r.Defaults + 1);
                        r.LastDefaultOn = _date;
                    }

                    DisbandMostExpensive(ref r);
                }

                l.Md12 = r.Md12;
                l.DebtStage = r.DebtStage;
            }

            AdvanceGreatWorks(world);
            AdvanceProjects(world);

            // The war flows of the month are now in the ledgers (RealmLedger.War); the book starts the next month.
            world.GoldFlows.ClearMonth();
        }

        /// <summary>
        /// Disbands one regiment of the kind with the highest upkeep rate (ties: lower kind index), 11 §8.1 «Предел»:
        /// «автороспуск … дружины по полку в месяц». Returns false when there is no regiment.
        /// </summary>
        public bool DisbandMostExpensive(ref RulerRow r)
        {
            int best = -1;
            for (int k = 0; k < _balance.Economy.RetinueUpkeep.Length; k++)
            {
                if (r.GetRegiments((RegimentKind)k) > 0 && (best < 0 || _balance.Economy.RetinueUpkeep[k] > _balance.Economy.RetinueUpkeep[best]))
                {
                    best = k;
                }
            }

            if (best < 0)
            {
                return false;
            }

            r.SetRegiments((RegimentKind)best, (byte)(r.GetRegiments((RegimentKind)best) - 1));
            return true;
        }

        // Paid projects advance by one month; a project whose payer is gone (the holding or the county left the domain) is
        // abandoned without a refund; a finished project puts the building into the holding or founds the holding.
        private void AdvanceProjects(World world)
        {
            List<BuildProject> projects = world.Works.Projects;
            int n = Math.Min(projects.Count, _projectStall.Length);
            int write = 0;
            for (int i = 0; i < projects.Count; i++)
            {
                BuildProject p = projects[i];
                if (i < n)
                {
                    if (_projectPayer[i].IsNone)
                    {
                        continue;
                    }

                    p.Stall = _projectStall[i];
                    if (p.Stall == StallReason.None)
                    {
                        p.Paid += p.Monthly;
                        p.MonthsLeft--;
                        if (p.MonthsLeft == 0)
                        {
                            Construction.Finish(world, _balance, p);
                            continue;
                        }
                    }
                }

                projects[write++] = p;
            }

            if (write < projects.Count)
            {
                projects.RemoveRange(write, projects.Count - write);
            }
        }

        private bool IsActor(CharacterId id) => !id.IsNone && id.Index < _has.Length && _has[id.Index] && _ledgers[id.Index].Ruler == id;

        private void Grow(int n)
        {
            if (n <= _ledgers.Length)
            {
                return;
            }

            int size = _ledgers.Length;
            while (size < n)
            {
                size *= 2;
            }

            _ledgers = new RealmLedger[size];
            _has = new bool[size];
            _depth = new int[size];
            _available = new Fx[size];
        }
    }
}
