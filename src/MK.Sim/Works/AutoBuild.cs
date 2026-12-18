using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>
    /// «Доверить стройки» (16 §1.9): the choice the automation makes for a realm or a county, by the AI's own rule — the income
    /// building with the best payback (price / yearly gain of the level, at most <see cref="AiBudgetRules.MaxPaybackYears"/>), among
    /// the lines the AI builds (<see cref="AiBudgetRules.BuildLines"/>). Ties keep the earlier candidate (county title order, holding
    /// slot, line order). Allocation-free.
    /// </summary>
    public static class AutoBuild
    {
        /// <summary>Best project for <paramref name="ruler"/>; with <paramref name="onlyMarkedCounties"/> only in counties with <see cref="CountyRow.AutoBuild"/>.</summary>
        public static bool PickBest(World world, BalanceTables b, CharacterId ruler, bool onlyMarkedCounties, out HoldingId holding, out int line, out BuildQuote quote)
        {
            holding = HoldingId.None;
            line = -1;
            quote = default;
            if (!world.Rulers.Contains(ruler) || Construction.ActiveProjects(world, ruler) >= Construction.QueueSize(b))
            {
                return false;
            }

            AiBudgetRules ai = b.Economy.AiBudget;
            int stewardship = world.Characters.Get(ruler).Stewardship;
            Fx bestCost = Fx.Zero, bestGain = Fx.Zero;
            foreach (TitleId t in world.Indexes.TitlesOf(world, ruler))
            {
                if (!world.Titles.Contains(t) || world.Titles.Get(t).Tier != TitleTier.County)
                {
                    continue;
                }

                CountyId cid = world.Titles.Get(t).Capital;
                if (!world.Counties.Contains(cid))
                {
                    continue;
                }

                ref CountyRow c = ref world.Counties.Get(cid);
                if (onlyMarkedCounties && !c.AutoBuild)
                {
                    continue;
                }

                Fx yearFactor = EconomyMath.ControlFactor(c) * (Fx.One + (b.Economy.StewardshipIncomePerPoint * stewardship)) * 12;
                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId hid = c.GetHolding(s);
                    if (!world.Holdings.Contains(hid))
                    {
                        continue;
                    }

                    for (int i = 0; i < ai.BuildLines.Length; i++)
                    {
                        int l = ai.BuildLines[i];
                        if (Construction.CheckTarget(world, b, ruler, hid, l) != BuildRefusal.None)
                        {
                            continue;
                        }

                        Fx gain = Gain(b, world.Holdings.Get(hid), c, l) * yearFactor;
                        if (gain <= Fx.Zero)
                        {
                            continue;
                        }

                        BuildQuote q = Construction.QuoteBuild(world, b, ruler, hid, l);
                        if (q.Price > ai.MaxPaybackYears * gain)
                        {
                            continue;
                        }

                        if (holding.IsNone || q.Price * bestGain < bestCost * gain)
                        {
                            holding = hid;
                            line = l;
                            quote = q;
                            bestCost = q.Price;
                            bestGain = gain;
                        }
                    }
                }
            }

            return !holding.IsNone;
        }

        /// <summary>Monthly tax gain of raising <paramref name="line"/> by one level in the holding (11 §5.3: vs. no building of the line).</summary>
        public static Fx Gain(BalanceTables b, in HoldingRow h, in CountyRow c, int line)
        {
            int at = Construction.SlotOf(h, line);
            int level = at < 0 ? 0 : h.GetBuilding(at) & 0xFF;
            HoldingRow without = h;
            HoldingRow with = h;
            ushort target = HoldingRow.PackBuilding(line, level + 1);
            if (at < 0)
            {
                int free = FreeSlot(h);
                if (free < 0)
                {
                    return Fx.Zero;
                }

                with.SetBuilding(free, target);
            }
            else
            {
                without.SetBuilding(at, 0);
                with.SetBuilding(at, target);
            }

            return EconomyMath.HoldingTax(b, with, c) - EconomyMath.HoldingTax(b, without, c);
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
    }
}
