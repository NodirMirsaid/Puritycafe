using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>Why a construction command or check was refused (16 §1.6.3; stable codes for the UI and the journal).</summary>
    public enum BuildRefusal : byte
    {
        /// <summary>Allowed.</summary>
        None = 0,

        /// <summary>Not enough gold for the deposit.</summary>
        NoGold,

        /// <summary>The realm already runs the maximum of simultaneous projects.</summary>
        QueueFull,

        /// <summary>The level needs an innovation the realm's culture has not discovered.</summary>
        NeedInnovation,

        /// <summary>The level or the founding needs a place it does not have (coast, mint site, town walls…).</summary>
        NeedPlace,

        /// <summary>The level needs a river in the county.</summary>
        NeedRiver,

        /// <summary>The county is occupied or besieged by an enemy.</summary>
        EnemyInCounty,

        /// <summary>The holding is not in the author's domain (or the county is not the author's).</summary>
        NotOwner,

        /// <summary>The line is at its maximum level for the government.</summary>
        MaxLevel,

        /// <summary>No such project, or it is not the author's.</summary>
        NoSuchConstruction,

        /// <summary>No free holding slot in the county.</summary>
        NoFreeSlot,

        /// <summary>The site is not in the attested holding list.</summary>
        PlaceNotAttested,

        /// <summary>The holding has no burh (walls level 2+).</summary>
        NotBurh,

        /// <summary>A number out of range.</summary>
        OutOfRange,

        /// <summary>The plan is full.</summary>
        PlanFull,

        /// <summary>No such holding.</summary>
        NoSuchHolding,

        /// <summary>A project already runs in this holding.</summary>
        AlreadyBuilding,

        /// <summary>The level belongs to a later era.</summary>
        NeedEra,

        /// <summary>No free building slot in the holding for a new line.</summary>
        NoBuildingSlot,

        /// <summary>The county development is too low.</summary>
        NeedDevelopment,

        /// <summary>The site is a Great work place: it is not founded by a holding command.</summary>
        GreatWorkOnly,

        /// <summary>The line cannot be built in this kind of holding (or at all in the slice), or the realm limit is reached.</summary>
        NotEligible,

        /// <summary>The target is invalid (unknown site, already founded, author not a ruler).</summary>
        BadTarget,
    }

    /// <summary>Price, deposit and schedule of a construction (16 §1.6.1; <c>Forecasts.build_quote</c>).</summary>
    public struct BuildQuote
    {
        /// <summary>Target line (0 for a founding).</summary>
        public int Line;

        /// <summary>Target level (0 for a founding).</summary>
        public int Level;

        /// <summary>Price (whole gold).</summary>
        public Fx Price;

        /// <summary>Deposit = ⌈0,25 × price⌉.</summary>
        public Fx Deposit;

        /// <summary>Monthly payment = (price − deposit) / months.</summary>
        public Fx Monthly;

        /// <summary>Build time in months.</summary>
        public int Months;

        /// <summary>Earliest completion day (all months paid).</summary>
        public GameDate ReadyOn;
    }

    /// <summary>
    /// Construction rules of the slice (16 §1): who may build what and where, prices, the deposit and the queue, founding,
    /// burh hides, plans and automation. Shared by the commands (31–36), the AI (<see cref="BudgetAiSystem"/>,
    /// <see cref="WorksSystem"/>) and the views: one rule set for everybody. Checks never change the world and never allocate.
    /// </summary>
    public static class Construction
    {
        private static readonly string[] Codes =
        {
            string.Empty, "NoGold", "QueueFull", "NeedInnovation", "NeedPlace", "NeedRiver", "EnemyInCounty", "NotOwner", "MaxLevel",
            "NoSuchConstruction", "NoFreeSlot", "PlaceNotAttested", "NotBurh", "OutOfRange", "PlanFull", "NoSuchHolding", "AlreadyBuilding",
            "NeedEra", "NoBuildingSlot", "NeedDevelopment", "GreatWorkOnly", "NotEligible", "BadTarget",
        };

        /// <summary>Stable code of a refusal (null for <see cref="BuildRefusal.None"/>), used as the command rejection reason.</summary>
        public static string? Code(BuildRefusal r) => r == BuildRefusal.None ? null : Codes[(int)r];

        /// <summary>
        /// Rejection reason of a build check for the journal and the UI: the code, with the missing innovation's id for
        /// <see cref="BuildRefusal.NeedInnovation"/> (AC-16-B-03: <c>NeedInnovation:inn.thegn_service</c>).
        /// </summary>
        public static string? Reason(World world, BalanceTables b, BuildRefusal r, HoldingId holding, int line)
        {
            if (r != BuildRefusal.NeedInnovation || !world.Holdings.Contains(holding))
            {
                return Code(r);
            }

            LevelSlice? s = b.Works.Level(line, LevelOf(world.Holdings.Get(holding), line) + 1);
            return s != null && s.RequiresInnovation >= 0 ? Code(r) + ":" + b.Works.Innovations.Defs[s.RequiresInnovation].Id : Code(r);
        }

        /// <summary>Maximum of simultaneous projects of a realm (11 §5.1, 16 §1.7: 3).</summary>
        public static int QueueSize(BalanceTables b) => Math.Max(1, b.Economy.ConstructionQueue);

        /// <summary>Domain holder that pays for projects in <paramref name="holding"/>; none when the county is not in a domain.</summary>
        public static CharacterId DomainHolderOf(World world, HoldingId holding)
        {
            if (!world.Holdings.Contains(holding))
            {
                return CharacterId.None;
            }

            ref HoldingRow h = ref world.Holdings.Get(holding);
            CharacterId holder = CountyHolder(world, h.County);
            return EconomyMath.IsDomainHolding(world, holder, holding) ? holder : CharacterId.None;
        }

        /// <summary>Holder of the county title, or none.</summary>
        public static CharacterId CountyHolder(World world, CountyId county)
        {
            if (!world.Counties.Contains(county))
            {
                return CharacterId.None;
            }

            TitleId t = world.Counties.Get(county).Title;
            return world.Titles.Contains(t) ? world.Titles.Get(t).Holder : CharacterId.None;
        }

        /// <summary>Who pays project <paramref name="p"/> this month: the domain holder of the holding, or of the county for a founding.</summary>
        public static CharacterId PayerOf(World world, in BuildProject p)
        {
            if (p.Kind == ProjectKind.Build)
            {
                return DomainHolderOf(world, p.Holding);
            }

            CharacterId holder = CountyHolder(world, p.County);
            return world.Counties.Contains(p.County) && world.Counties.Get(p.County).Tenure == CountyTenure.Direct ? holder : CharacterId.None;
        }

        /// <summary>Number of projects <paramref name="ruler"/> pays for.</summary>
        public static int ActiveProjects(World world, CharacterId ruler)
        {
            int n = 0;
            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                if (PayerOf(world, list[i]) == ruler)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Σ monthly payments of the projects <paramref name="ruler"/> pays for.</summary>
        public static Fx MonthlyPayments(World world, CharacterId ruler)
        {
            Fx sum = Fx.Zero;
            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                if (PayerOf(world, list[i]) == ruler)
                {
                    sum += list[i].Monthly;
                }
            }

            return sum;
        }

        /// <summary>Level of <paramref name="line"/> in the holding (0 when none).</summary>
        public static int LevelOf(in HoldingRow h, int line)
        {
            int at = SlotOf(h, line);
            return at < 0 ? 0 : h.GetBuilding(at) & 0xFF;
        }

        /// <summary>Building slot of <paramref name="line"/>, or −1.</summary>
        public static int SlotOf(in HoldingRow h, int line)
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

        /// <summary>Building lines present in the holding.</summary>
        public static int UsedSlots(in HoldingRow h)
        {
            int used = 0;
            for (int b = 0; b < HoldingRow.BuildingSlots; b++)
            {
                used += (h.GetBuilding(b) & 0xFF) > 0 ? 1 : 0;
            }

            return used;
        }

        /// <summary>
        /// Whether the culture of <paramref name="ruler"/> knows innovation <paramref name="innovation"/> (16 §1.5): from era 2 every slice
        /// innovation; a tracked culture after its progress reached 100; another culture when the innovation is «known» there.
        /// </summary>
        public static bool Knows(World world, BalanceTables b, CharacterId ruler, int innovation)
        {
            WorksRules w = b.Works;
            if (innovation < 0 || innovation >= w.Innovations.Defs.Count || w.EraAt(world.Date.Year).Era >= 2)
            {
                return true;
            }

            int culture = world.Characters.Contains(ruler) ? world.Characters.Get(ruler).Culture : 0;
            int t = world.Works.InnovationsReady ? world.Works.TrackedIndex(culture) : -1;
            if (t >= 0 && innovation < world.Works.InnovationCount)
            {
                return world.Works.Progress(t, innovation) >= Fx.Hundred;
            }

            // Before the table is laid out (day 0 of a synthetic world) only the start values count.
            return world.Works.InnovationsReady ? w.Innovations.Defs[innovation].OthersKnown : w.Innovations.Defs[innovation].Start >= Fx.Hundred;
        }

        /// <summary>
        /// Highest level of <paramref name="line"/> open to <paramref name="ruler"/> now, ignoring innovations and places: the government
        /// limit (11 §5.2), the era limit (13 §6.1) and the slice levels (a line with slice data opens only its listed levels before era 2).
        /// </summary>
        public static int MaxLevel(World world, BalanceTables b, CharacterId ruler, int line, out bool eraBound)
        {
            BuildingDef bd = b.Buildings[line];
            int gov = world.Rulers.Contains(ruler) ? EconomyMath.MaxBuildingLevel(b.Government(world.Rulers.Get(ruler).Government), bd) : BuildingDef.MaxLevel;
            EraDef era = b.Works.EraAt(world.Date.Year);
            int max = Math.Min(gov, era.MaxLevel);
            LineSlice? slice = line < b.Works.Lines.Length ? b.Works.Lines[line] : null;
            if (slice != null && era.Era < 2)
            {
                max = Math.Min(max, slice.Levels.Length);
            }

            eraBound = max < gov;
            return max;
        }

        /// <summary>Price and schedule of the next level of <paramref name="line"/> in <paramref name="holding"/> (no checks).</summary>
        public static BuildQuote QuoteBuild(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line)
        {
            ref HoldingRow h = ref world.Holdings.Get(holding);
            ref CountyRow c = ref world.Counties.Get(h.County);
            int level = Math.Min(BuildingDef.MaxLevel, LevelOf(h, line) + 1);
            int stewardship = world.Characters.Contains(ruler) ? world.Characters.Get(ruler).Stewardship : 0;
            Fx cost = EconomyMath.ConstructionCost(b, level, b.Economy.PriceIndexAt(world.Date.Year), c.Terrain, stewardship, EconomyMath.CraftQuarterLevel(world, b, c));
            int months = EconomyMath.ConstructionMonths(b.Economy, level);
            if (line == b.Works.TownWallsLine && level == 1 && IsRoman(world, h))
            {
                // «Залатать стены» of a Roman town: price and time × 0,75 (16 §1.4.1).
                cost *= b.Works.RomanWallsDiscount;
                months = Math.Max(1, (Fx.FromInt(months) * b.Works.RomanWallsDiscount).RoundToInt());
            }

            return MakeQuote(world, b, line, level, cost, months);
        }

        /// <summary>Price and schedule of founding a holding on site <paramref name="site"/> (16 §1.3.3; no checks).</summary>
        public static BuildQuote QuoteFound(World world, BalanceTables b, int site)
        {
            SiteDef? def = world.Sites.Get(site);
            FoundingDef f = def is null ? default : b.Works.Founding[(int)def.Kind];
            return MakeQuote(world, b, 0, 0, f.Cost * b.Economy.PriceIndexAt(world.Date.Year), Math.Max(1, f.Months));
        }

        private static BuildQuote MakeQuote(World world, BalanceTables b, int line, int level, Fx cost, int months)
        {
            Fx price = Fx.FromInt(Math.Max(1, cost.RoundToInt()));
            Fx deposit = Fx.FromInt((price * b.Works.DepositShare).CeilToInt());
            return new BuildQuote
            {
                Line = line,
                Level = level,
                Price = price,
                Deposit = deposit,
                Monthly = (price - deposit) / months,
                Months = months,
                ReadyOn = FirstOfMonthAfter(world.Date, months),
            };
        }

        /// <summary>The 1st of the month <paramref name="months"/> months after the month of <paramref name="date"/> (the realm pulse that pays the last month).</summary>
        public static GameDate FirstOfMonthAfter(GameDate date, int months)
        {
            int m = (date.Month - 1) + months;
            return GameDate.FromYmd(date.Year + (m / 12), (m % 12) + 1, 1);
        }

        /// <summary>True when the holding stands on a Roman town site.</summary>
        public static bool IsRoman(World world, in HoldingRow h)
        {
            SiteDef? s = world.Sites.Get(h.Site);
            return s != null && s.Has(SiteTags.RomanTown);
        }

        /// <summary>Checks raising <paramref name="line"/> in <paramref name="holding"/> by one level for <paramref name="ruler"/> (StartConstruction, 31).</summary>
        public static BuildRefusal CheckBuild(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line, out BuildQuote quote)
        {
            quote = default;
            BuildRefusal r = CheckTarget(world, b, ruler, holding, line);
            if (r != BuildRefusal.None)
            {
                return r;
            }

            if (ActiveProjects(world, ruler) >= QueueSize(b))
            {
                return BuildRefusal.QueueFull;
            }

            quote = QuoteBuild(world, b, ruler, holding, line);
            return world.Rulers.Get(ruler).Gold < quote.Deposit ? BuildRefusal.NoGold : BuildRefusal.None;
        }

        /// <summary>The target checks of <see cref="CheckBuild"/> without the queue and the gold (used by plans and the AI survey).</summary>
        public static BuildRefusal CheckTarget(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line) => CheckTarget(world, b, ruler, holding, line, false);

        /// <summary><see cref="CheckTarget(World, BalanceTables, CharacterId, HoldingId, int)"/>; <paramref name="knownIdle"/> skips the project lookup (the caller knows the holding has none).</summary>
        public static BuildRefusal CheckTarget(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line, bool knownIdle)
        {
            if (!world.Holdings.Contains(holding) || world.Holdings.Get(holding).Kind == HoldingKind.Empty)
            {
                return BuildRefusal.NoSuchHolding;
            }

            if (!world.Rulers.Contains(ruler) || !EconomyMath.IsDomainHolding(world, ruler, holding))
            {
                return BuildRefusal.NotOwner;
            }

            if (line < 0 || line >= b.Buildings.Count)
            {
                return BuildRefusal.NotEligible;
            }

            ref HoldingRow h = ref world.Holdings.Get(holding);
            ref CountyRow c = ref world.Counties.Get(h.County);
            if (!b.Buildings[line].CanBuildIn(h.Kind))
            {
                return BuildRefusal.NotEligible;
            }

            if (!knownIdle && world.Works.ProjectIn(holding) >= 0)
            {
                return BuildRefusal.AlreadyBuilding;
            }

            int level = LevelOf(h, line) + 1;
            int max = MaxLevel(world, b, ruler, line, out bool eraBound);
            if (level > max)
            {
                return eraBound && level <= BuildingDef.MaxLevel ? (max == 0 && level == 1 ? BuildRefusal.NotEligible : BuildRefusal.NeedEra) : BuildRefusal.MaxLevel;
            }

            if (SlotOf(h, line) < 0 && UsedSlots(h) >= b.Holding(h.Kind).BuildingSlots)
            {
                return BuildRefusal.NoBuildingSlot;
            }

            LevelSlice? slice = b.Works.Level(line, level);
            if (slice != null)
            {
                if (slice.RequiresInnovation >= 0 && !Knows(world, b, ruler, slice.RequiresInnovation))
                {
                    return BuildRefusal.NeedInnovation;
                }

                BuildRefusal tag = CheckTag(world, b, slice.RequiresTag, h, c);
                if (tag != BuildRefusal.None)
                {
                    return tag;
                }
            }

            if (line == b.Works.MintLine && level == 1 && MintsOf(world, b, ruler) >= b.Works.MintMaxPerRealm)
            {
                return BuildRefusal.NotEligible;
            }

            return EnemyIn(world, ruler, h.County) ? BuildRefusal.EnemyInCounty : BuildRefusal.None;
        }

        private static BuildRefusal CheckTag(World world, BalanceTables b, RequireTag tag, in HoldingRow h, in CountyRow c)
        {
            SiteDef? site = world.Sites.Get(h.Site);
            switch (tag)
            {
                case RequireTag.River:
                    return world.Sites.HasRiver(h.County) || (site != null && site.Has(SiteTags.River)) ? BuildRefusal.None : BuildRefusal.NeedRiver;
                case RequireTag.Water:
                    return world.Sites.HasRiver(h.County) || world.Sites.IsCoast(h.County) || (site != null && (site.Tags & (SiteTags.River | SiteTags.Coast)) != 0)
                        ? BuildRefusal.None : BuildRefusal.NeedPlace;
                case RequireTag.PlainsHills:
                {
                    string id = c.Terrain < b.Terrains.Count ? b.Terrain(c.Terrain).Id : string.Empty;
                    return id == "plains" || id == "hills" || id == "floodplain" ? BuildRefusal.None : BuildRefusal.NeedPlace;
                }

                case RequireTag.BurhSite:
                    return BurhHidesOf(world, b, h) > 0 ? BuildRefusal.None : BuildRefusal.NeedPlace;
                case RequireTag.MintSite:
                    return site != null && site.Has(SiteTags.MintSite) ? BuildRefusal.None : BuildRefusal.NeedPlace;
                case RequireTag.TownWalls2:
                    return LevelOf(h, b.Works.TownWallsLine) >= 2 || LevelOf(h, b.Works.WallsLine) >= 2 ? BuildRefusal.None : BuildRefusal.NeedPlace;
                default:
                    return BuildRefusal.None;
            }
        }

        /// <summary>Burh hides listed for the holding's site (16 §1.4.1.1): the Burghal Hidage figure, or the county-centre default; 0 when no burh may stand there.</summary>
        public static int BurhHidesOf(World world, BalanceTables b, in HoldingRow h)
        {
            SiteDef? site = world.Sites.Get(h.Site);
            if (site is null)
            {
                return 0;
            }

            if (site.BurhHides > 0)
            {
                return site.BurhHides;
            }

            return site.IsCenter ? b.Works.BurhCenterHides : 0;
        }

        /// <summary>Mints (line level ≥ 1, or under construction) in the domain of <paramref name="ruler"/>.</summary>
        public static int MintsOf(World world, BalanceTables b, CharacterId ruler)
        {
            int line = b.Works.MintLine;
            if (line < 0)
            {
                return 0;
            }

            int n = 0;
            foreach (HoldingId hid in world.Holdings)
            {
                ref HoldingRow h = ref world.Holdings.Get(hid);
                if (h.Kind != HoldingKind.Empty && LevelOf(h, line) > 0 && EconomyMath.IsDomainHolding(world, ruler, hid))
                {
                    n++;
                }
            }

            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Kind == ProjectKind.Build && list[i].Line == line && list[i].Level == 1 && PayerOf(world, list[i]) == ruler)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>True when the county is occupied or besieged by someone other than <paramref name="ruler"/>.</summary>
        public static bool EnemyIn(World world, CharacterId ruler, CountyId county)
        {
            War.CountyWarRow w = world.Wars.PeekCounty(county.Index);
            return (!w.Occupier.IsNone && w.Occupier != ruler) || (!w.Besieger.IsNone && w.Besieger != ruler);
        }

        /// <summary>True when the county was raided in the last <see cref="WorksRules.RaidStallDays"/> days.</summary>
        public static bool RaidedRecently(World world, BalanceTables b, CountyId county) => RaidedRecently(world, b, county, b.Works.RaidStallDays);

        /// <summary>True when the county was raided in the last <paramref name="days"/> days.</summary>
        public static bool RaidedRecently(World world, BalanceTables b, CountyId county, int days)
        {
            int years = b.War?.Ext.RaidRepeatYears ?? 0;
            var mods = world.Wars.Ext.RaidedLately;
            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i].Value == county.Index)
                {
                    GameDate raided = mods[i].Until.AddYears(-years);
                    int ago = world.Date - raided;
                    if (ago >= 0 && ago < days)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Starts a checked project: pays the deposit and appends the project. Returns its id.</summary>
        public static int Start(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line, in BuildQuote q)
        {
            ref HoldingRow h = ref world.Holdings.Get(holding);
            var p = new BuildProject
            {
                Id = world.Works.NextProjectId++,
                Kind = ProjectKind.Build,
                Holding = holding,
                County = h.County,
                Line = (byte)line,
                Level = (byte)q.Level,
                Price = q.Price,
                Paid = q.Deposit,
                Monthly = q.Monthly,
                MonthsLeft = (byte)q.Months,
                MonthsTotal = (byte)q.Months,
                Stall = StallReason.Waiting,
                StartedBy = ruler,
                StartedOn = world.Date,
            };
            PayUpfront(world, ruler, q.Deposit);
            world.Works.Projects.Add(p);
            RemovePlan(world, ruler, holding, line);
            return p.Id;
        }

        /// <summary>Pays (positive) or refunds (negative) construction gold outside the economy pulse (booked as construction).</summary>
        public static void PayUpfront(World world, CharacterId ruler, Fx amount)
        {
            world.EnsureRuler(ruler).Gold -= amount;
            world.GoldFlows.RecordConstruction(ruler, -amount);
        }

        /// <summary>Checks cancelling project <paramref name="projectId"/> (CancelConstruction, 32).</summary>
        public static BuildRefusal CheckCancel(World world, CharacterId ruler, int projectId, out int index)
        {
            index = IndexOf(world, projectId);
            if (index < 0)
            {
                return BuildRefusal.NoSuchConstruction;
            }

            BuildProject p = world.Works.Projects[index];
            CharacterId payer = PayerOf(world, p);
            return payer == ruler || (payer.IsNone && p.StartedBy == ruler) ? BuildRefusal.None : BuildRefusal.NoSuchConstruction;
        }

        /// <summary>Whole gold that comes back when <paramref name="p"/> is cancelled: a share of what was paid (16 §1.6.2 [ИГРА]).</summary>
        public static int RefundOf(BalanceTables b, BuildProject p) => (p.Paid * b.Works.CancelRefundShare).FloorToInt();

        /// <summary>Cancels a checked project: 50 % of the paid gold comes back (16 §1.6.2 [ИГРА]).</summary>
        public static Fx Cancel(World world, BalanceTables b, CharacterId ruler, int index)
        {
            BuildProject p = world.Works.Projects[index];
            Fx refund = Fx.FromInt(RefundOf(b, p));
            world.Works.Projects.RemoveAt(index);
            if (refund > Fx.Zero && world.Rulers.Contains(ruler))
            {
                PayUpfront(world, ruler, -refund);
            }

            return refund;
        }

        /// <summary>
        /// Id of the project on <paramref name="line"/> in <paramref name="holding"/> (CancelConstruction 32: <c>holding</c>, <c>line</c>);
        /// a founding is named by holding none and its site number as the line. 0 when there is none.
        /// </summary>
        public static int ProjectIdOf(World world, HoldingId holding, int line)
        {
            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                BuildProject p = list[i];
                bool match = holding.IsNone ? p.Kind == ProjectKind.Found && p.Site == line : p.Kind == ProjectKind.Build && p.Holding == holding && p.Line == line;
                if (match)
                {
                    return p.Id;
                }
            }

            return 0;
        }

        /// <summary>True when <paramref name="ruler"/> has this plan entry.</summary>
        public static bool HasPlan(World world, CharacterId ruler, HoldingId holding, int line)
        {
            var plans = world.Works.Plans;
            for (int i = 0; i < plans.Count; i++)
            {
                if (plans[i].Ruler == ruler && plans[i].Holding == holding && plans[i].Line == line)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Index of project <paramref name="projectId"/>, or −1.</summary>
        public static int IndexOf(World world, int projectId)
        {
            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id == projectId)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Holding slots of the county (16 §1.3.1): max(start holdings, 3); at least 4 from development 40, 5 from 60; at most
        /// <see cref="CountyRow.HoldingSlots"/>.
        /// </summary>
        public static int HoldingSlotsOf(World world, BalanceTables b, CountyId county)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            int start = 0;
            var sites = world.Sites.Sites;
            for (int i = 0; i < sites.Count; i++)
            {
                if (sites[i].Start && sites[i].County == county)
                {
                    start++;
                }
            }

            int slots = Math.Max(start, b.Works.MinSlots);
            if (c.Development >= b.Works.Slot4Development)
            {
                slots = Math.Max(slots, 4);
            }

            if (c.Development >= b.Works.Slot5Development)
            {
                slots = Math.Max(slots, 5);
            }

            return Math.Min(CountyRow.HoldingSlots, slots);
        }

        /// <summary>Holdings standing in the county.</summary>
        public static int HoldingsIn(World world, CountyId county)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            int n = 0;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                n += world.Holdings.Contains(hid) && world.Holdings.Get(hid).Kind != HoldingKind.Empty ? 1 : 0;
            }

            return n;
        }

        /// <summary>True when a holding of the county stands on site <paramref name="site"/>.</summary>
        public static bool SiteTaken(World world, CountyId county, int site)
        {
            ref CountyRow c = ref world.Counties.Get(county);
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (world.Holdings.Contains(hid) && world.Holdings.Get(hid).Kind != HoldingKind.Empty && world.Holdings.Get(hid).Site == site)
                {
                    return true;
                }
            }

            var list = world.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Kind == ProjectKind.Found && list[i].Site == site)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Checks founding a holding on free site <paramref name="site"/> (FoundHolding, 33; 16 §1.3.3).</summary>
        public static BuildRefusal CheckFound(World world, BalanceTables b, CharacterId ruler, int site, out BuildQuote quote)
        {
            quote = default;
            SiteDef? def = world.Sites.Get(site);
            if (def is null || !world.Counties.Contains(def.County))
            {
                return BuildRefusal.PlaceNotAttested;
            }

            if (def.GreatWork)
            {
                return BuildRefusal.GreatWorkOnly;
            }

            if (SiteTaken(world, def.County, site))
            {
                return BuildRefusal.BadTarget;
            }

            ref CountyRow c = ref world.Counties.Get(def.County);
            if (!world.Rulers.Contains(ruler) || CountyHolder(world, def.County) != ruler || c.Tenure != CountyTenure.Direct)
            {
                return BuildRefusal.NotOwner;
            }

            FoundingDef f = b.Works.Founding[(int)def.Kind];
            if (c.Development < f.MinDevelopment)
            {
                return BuildRefusal.NeedDevelopment;
            }

            if (def.Kind == HoldingKind.Town && !HasMarket(world, b, c) && !world.Sites.IsCoast(def.County) && !world.Sites.HasRiver(def.County)
                && !def.Has(SiteTags.River) && !def.Has(SiteTags.Coast))
            {
                return BuildRefusal.NeedPlace;
            }

            if (HoldingsIn(world, def.County) + world.Works.FoundingsIn(def.County) >= HoldingSlotsOf(world, b, def.County))
            {
                return BuildRefusal.NoFreeSlot;
            }

            if (EnemyIn(world, ruler, def.County))
            {
                return BuildRefusal.EnemyInCounty;
            }

            if (ActiveProjects(world, ruler) >= QueueSize(b))
            {
                return BuildRefusal.QueueFull;
            }

            quote = QuoteFound(world, b, site);
            return world.Rulers.Get(ruler).Gold < quote.Deposit ? BuildRefusal.NoGold : BuildRefusal.None;
        }

        private static bool HasMarket(World world, BalanceTables b, in CountyRow c)
        {
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId hid = c.GetHolding(s);
                if (world.Holdings.Contains(hid) && LevelOf(world.Holdings.Get(hid), b.Works.MarketLine) > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Starts a checked founding. Returns the project id.</summary>
        public static int Found(World world, BalanceTables b, CharacterId ruler, int site, in BuildQuote q)
        {
            SiteDef def = world.Sites.Get(site)!;
            var p = new BuildProject
            {
                Id = world.Works.NextProjectId++,
                Kind = ProjectKind.Found,
                Holding = HoldingId.None,
                County = def.County,
                Site = (ushort)site,
                FoundKind = def.Kind,
                Price = q.Price,
                Paid = q.Deposit,
                Monthly = q.Monthly,
                MonthsLeft = (byte)q.Months,
                MonthsTotal = (byte)q.Months,
                Stall = StallReason.Waiting,
                StartedBy = ruler,
                StartedOn = world.Date,
            };
            PayUpfront(world, ruler, q.Deposit);
            world.Works.Projects.Add(p);
            return p.Id;
        }

        /// <summary>
        /// Completes project <paramref name="p"/>: the building level goes into the holding (the line's slot, else the first free slot),
        /// or the new holding is created in the first free county slot (16 §1.3.3). The county fortification is refreshed.
        /// </summary>
        public static void Finish(World world, BalanceTables b, in BuildProject p)
        {
            if (p.Kind == ProjectKind.Found)
            {
                ref CountyRow c = ref world.Counties.Get(p.County);
                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId old = c.GetHolding(s);
                    if (world.Holdings.Contains(old) && world.Holdings.Get(old).Kind != HoldingKind.Empty)
                    {
                        continue;
                    }

                    var row = new HoldingRow { County = p.County, Kind = p.FoundKind, Level = 1, Site = p.Site };
                    row.BurhHides = (ushort)Math.Min(ushort.MaxValue, BurhHidesOf(world, b, row));
                    HoldingId created = world.Holdings.Create(row);
                    world.Counties.Get(p.County).SetHolding(s, created);
                    break;
                }

                Fortifications.SyncCounty(world, b, p.County);
                return;
            }

            if (!world.Holdings.Contains(p.Holding))
            {
                return;
            }

            ref HoldingRow h = ref world.Holdings.Get(p.Holding);
            int free = -1;
            for (int s = 0; s < HoldingRow.BuildingSlots; s++)
            {
                ushort packed = h.GetBuilding(s);
                if ((packed & 0xFF) > 0 && (packed >> 8) == p.Line)
                {
                    h.SetBuilding(s, p.Building);
                    Fortifications.SyncCounty(world, b, h.County);
                    return;
                }

                if ((packed & 0xFF) == 0 && free < 0 && s < b.Holding(h.Kind).BuildingSlots)
                {
                    free = s;
                }
            }

            if (free >= 0)
            {
                h.SetBuilding(free, p.Building);
            }

            Fortifications.SyncCounty(world, b, h.County);
        }

        /// <summary>True when the holding has a burh level (a walls or town walls level marked <c>burh</c>).</summary>
        public static bool HasBurh(World world, BalanceTables b, in HoldingRow h)
        {
            return IsBurhLevel(b, b.Works.WallsLine, LevelOf(h, b.Works.WallsLine)) || IsBurhLevel(b, b.Works.TownWallsLine, LevelOf(h, b.Works.TownWallsLine));
        }

        private static bool IsBurhLevel(BalanceTables b, int line, int level)
        {
            LevelSlice? s = b.Works.Level(line, level);
            return s != null ? s.Burh : line >= 0 && level >= 2;
        }

        /// <summary>Checks setting the hides of a burh (SetBurhHides, 34; 16 §1.4.1.1: 0 … the listed hides).</summary>
        public static BuildRefusal CheckBurhHides(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int hides)
        {
            if (!world.Holdings.Contains(holding))
            {
                return BuildRefusal.NoSuchHolding;
            }

            if (!EconomyMath.IsDomainHolding(world, ruler, holding))
            {
                return BuildRefusal.NotOwner;
            }

            ref HoldingRow h = ref world.Holdings.Get(holding);
            if (!HasBurh(world, b, h))
            {
                return BuildRefusal.NotBurh;
            }

            return hides < 0 || hides > BurhHidesOf(world, b, h) ? BuildRefusal.OutOfRange : BuildRefusal.None;
        }

        /// <summary>Checks planning a construction (PlanConstruction, 35): the target must be valid now; the queue and the gold may wait.</summary>
        public static BuildRefusal CheckPlan(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line)
        {
            int n = 0;
            var plans = world.Works.Plans;
            for (int i = 0; i < plans.Count; i++)
            {
                if (plans[i].Ruler == ruler)
                {
                    n++;
                    if (plans[i].Holding == holding && plans[i].Line == line)
                    {
                        return BuildRefusal.AlreadyBuilding;
                    }
                }
            }

            if (n >= b.Works.PlanSize)
            {
                return BuildRefusal.PlanFull;
            }

            BuildRefusal r = CheckTarget(world, b, ruler, holding, line);
            return r == BuildRefusal.AlreadyBuilding ? BuildRefusal.None : r;
        }

        /// <summary>Adds a checked plan entry.</summary>
        public static void Plan(World world, CharacterId ruler, HoldingId holding, int line)
            => world.Works.Plans.Add(new PlanEntry { Ruler = ruler, Holding = holding, Line = (byte)line });

        /// <summary>Removes the plan entry of <paramref name="ruler"/> for this holding and line, if any.</summary>
        public static void RemovePlan(World world, CharacterId ruler, HoldingId holding, int line)
        {
            var plans = world.Works.Plans;
            for (int i = 0; i < plans.Count; i++)
            {
                if (plans[i].Ruler == ruler && plans[i].Holding == holding && plans[i].Line == line)
                {
                    plans.RemoveAt(i);
                    return;
                }
            }
        }
    }
}
