using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Loading;

namespace MK.Sim.Tests.War;

/// <summary>
/// integ/war review: on the real bi-867 run (AI wars, mercenaries, raids, ransoms, sprint-4 sinks) every change of a
/// treasury is explained exactly once — by the war flows booked through <see cref="Treasury"/>, and on the 1st of the
/// month by the economy pulse (<see cref="RealmLedger.Net"/>) plus the AI budget sinks (hire, deeds). A war payment
/// that bypassed <see cref="Treasury"/>, or one the pulse applied again, breaks the equality.
/// </summary>
public class WarGoldConservationTests
{
    [Fact]
    public void Bi867_TenYears_EveryTreasuryChangeIsBookedOnce()
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(42);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life)) { CheckInvariantsEveryTick = true };
        World w = sim.World;
        GameDate end = GameDate.FromYmd(877, 1, 1);
        var gold = new List<(CharacterId Id, Fx Gold, Fx Flows)>();
        var touched = new HashSet<CharacterId>();
        int checkedDays = 0, checkedPulses = 0;
        var mismatches = new List<string>();
        while (w.Date < end)
        {
            gold.Clear();
            foreach (CharacterId id in w.Rulers)
            {
                gold.Add((id, w.Rulers.Get(id).Gold, Booked(w.GoldFlows.Month(id))));
            }

            int lifeBefore = sim.Life!.Log.Events.Count;
            sim.Tick();

            // Deaths and successions move whole treasuries (inheritance, funerals): skip the characters they touch today.
            touched.Clear();
            for (int i = lifeBefore; i < sim.Life.Log.Events.Count; i++)
            {
                touched.Add(sim.Life.Log.Events[i].Subject);
                touched.Add(sim.Life.Log.Events[i].Other);
            }

            // A landless treasury (the Great Army's leader, play/sim-attacks) passes to the heirs without a succession event:
            // on a day a ruler row vanished the heirs are not known here, so the day is skipped.
            bool vanished = false;
            foreach ((CharacterId id, Fx _, Fx _) in gold)
            {
                vanished |= !w.Rulers.Contains(id);
            }

            if (vanished)
            {
                continue;
            }

            bool pulse = w.Date.Day == 1;
            foreach ((CharacterId id, Fx before, Fx flowsBefore) in gold)
            {
                if (!w.Rulers.Contains(id) || touched.Contains(id))
                {
                    continue;
                }

                Fx expected = Booked(w.GoldFlows.Month(id)) - flowsBefore;
                if (pulse)
                {
                    if (!sim.Economy.TryGetLedger(id, out RealmLedger l))
                    {
                        continue;
                    }

                    // War flows of the day before the pulse are in l.War; those after it (end-of-day peace) start the new month.
                    expected = (Booked(l.War) - flowsBefore) + l.Net - sim.BudgetAi.HireSpend(id) - sim.BudgetAi.DeedSpend(id) + Booked(w.GoldFlows.Month(id));
                    checkedPulses++;
                }
                else
                {
                    checkedDays++;
                }

                Fx actual = w.Rulers.Get(id).Gold - before;
                if (actual != expected && mismatches.Count < 10)
                {
                    mismatches.Add(w.Date + " " + id + ": treasury " + actual + ", booked " + expected);
                }
            }
        }

        Assert.Empty(mismatches);
        Assert.True(checkedDays > 10000 && checkedPulses > 1000, "days " + checkedDays + ", pulses " + checkedPulses);

        // The run must actually exercise the war flows the check is about.
        Assert.True(w.GoldFlows.Count(GoldFlow.MercenaryHire) > 0);
        Assert.True(w.GoldFlows.Count(GoldFlow.MercenaryUpkeep) > 0);
        Assert.True(w.GoldFlows.Count(GoldFlow.Ransom) > 0);
        Assert.True(w.GoldFlows.Count(GoldFlow.SeaTransport) > 0);
    }

    // War flows plus the construction gold moved at commands (deposits, refunds; play/sim-build).
    private static Fx Booked(WarFlows f) => f.Net + f.Construction;
}
