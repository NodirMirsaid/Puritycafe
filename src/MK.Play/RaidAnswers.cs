using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// The best answer to a raid and the levy of the land against it (23 §2.8, §7.3): <c>best</c> and <c>levy</c> of
    /// <c>threats[]</c> and of the events of a raid, the forecast <c>levy_quote</c>. Read-only: the men and the days are of
    /// <see cref="WarExt.LevyQuote"/>, and «успеет» is the same rule by which the levy becomes the main button.
    /// </summary>
    public sealed partial class Session
    {
        // Writes «levy» and «best», returns best.
        private string WriteRaidAnswer(JsonOut o, ArmyId raid)
        {
            LocalLevyQuote? q = LevyAgainst(raid);
            RaidEtaView? eta = WarForecasts.RaidEta(World, Balance, Player, raid);
            string best = BestAnswer(raid, q, eta);
            o.Prop("best", best);
            if (q.HasValue)
            {
                o.Key("levy").Obj().Prop("men", q.Value.Men).Prop("days", q.Value.FirstDays).Prop("inTime", q.Value.MenBeforeHarm > 0)
                    .Prop("textRu", LevyTextRu(q.Value, eta)).End();
            }
            else
            {
                o.Key("levy").Null();
            }

            return best;
        }

        // The levy that may be raised against the band today; null — command 37 would be refused, or the band does no harm.
        private LocalLevyQuote? LevyAgainst(ArmyId raid)
        {
            if (Rules == null)
            {
                return null;
            }

            WarExt ext = WarExt.Of(World, Balance, Rules);
            LocalLevyQuote? q = ext.LevyQuote(World, Player, raid);
            return q.HasValue && q.Value.HarmDays >= 0 && q.Value.Men > 0 && ext.CheckLocalLevy(World, Player, q.Value.County) == null ? q : null;
        }

        // The sentence of the news of a raid: the same words as on the button, so the two never argue (23 §2.8).
        private string RaidLevyText(ArmyId raid)
        {
            RaidEtaView? eta = WarForecasts.RaidEta(World, Balance, Player, raid);
            LocalLevyQuote? q = LevyAgainst(raid);
            return eta.HasValue && eta.Value.NoHarm ? " Вреда не будет: " + eta.Value.NoHarmRu + "."
                : q.HasValue ? " Фирд края: " + LevyTextRu(q.Value, eta).Replace("Встанет", "встанет", StringComparison.Ordinal) + "." : string.Empty;
        }

        // 23 §2.8: an army of ours that makes it in time; else the levy of the land, if half the men of the band stand before
        // the harm; else the danegeld, when the purse has it; else nothing — said as it is.
        private string BestAnswer(ArmyId raid, LocalLevyQuote? q, RaidEtaView? eta)
        {
            int i = RaidIndex(raid);
            if (Rules == null || i < 0 || eta == null || eta.Value.NoHarm)
            {
                return "let";
            }

            RaidRow r = World.Wars.Ext.Raids[i];
            ArmyId mine = BiggestArmy();
            if (!mine.IsNone && World.Armies.Get(mine).State != ArmyState.Fighting && new MoveArmyCommand(Player, mine, ArmyOrder.Attack, CountyId.None, raid).Validate(World, Balance) == null)
            {
                // in time: before the band comes to the county, or, when it is there, before it leaves
                int road = RoadDays(mine, r.Target);
                Fx? chance = WarForecasts.Battle(World, Balance, mine, raid)?.Chance;
                if (road >= 0 && road <= (eta.Value.RaidArrives > 0 ? eta.Value.RaidArrives : eta.Value.RaidLeaves)
                    && chance.HasValue && WarMath.ForecastOf(chance.Value) >= MK.Sim.War.Forecast.Even)
                {
                    return "intercept";
                }
            }

            return q.HasValue && q.Value.Best ? "levy"
                : WarExt.Of(World, Balance, Rules).CheckDanegeld(World, Player, r.Raider) == null ? "pay" : "let";
        }

        // The army the page sends to intercept: the biggest of ours that does not gather.
        private ArmyId BiggestArmy()
        {
            ArmyId best = ArmyId.None;
            int most = 0;
            foreach (ArmyId id in World.Armies)
            {
                ArmyRow a = World.Armies.Get(id);
                if (a.Owner == Player && a.State != ArmyState.Mustering && a.Men > most)
                {
                    best = id;
                    most = a.Men;
                }
            }

            return best;
        }

        private static string LevyTextRu(in LocalLevyQuote q, RaidEtaView? eta)
        {
            string stands = "Встанет за " + Ru.Days(q.FirstDays);
            if (q.MenBeforeHarm > 0)
            {
                return q.MenBeforeHarm >= q.Men ? stands + " — успеет" : stands + "; к набегу успеют " + Thousands(q.MenBeforeHarm);
            }

            return q.HarmDays == 0 && eta.HasValue && !eta.Value.NoHarm && q.FirstDays <= eta.Value.RaidLeaves ? stands + " — застанет за грабежом" : stands + " — не успеет";
        }

        // levy_quote {county}: the levy of the land raised there today, against the band that comes there first, if any.
        private string LevyQuoteJson(CountyId county)
        {
            if (Rules == null || !World.Counties.Contains(county))
            {
                return Err("no county");
            }

            WarExt ext = WarExt.Of(World, Balance, Rules);
            string? why = ext.CheckLocalLevy(World, Player, county);
            LocalLevyQuote? q = null;
            RaidEtaView? eta = null;
            bool threat = false;
            foreach (AlertView a in WarThreats.Alerts(World, Player))
            {
                LocalLevyQuote? x = ext.LevyQuote(World, Player, a.Army);
                threat |= x.HasValue;
                if (x.HasValue && a.Target == county && x.Value.HarmDays >= 0 && (!q.HasValue || x.Value.HarmDays < q.Value.HarmDays))
                {
                    q = x;
                    eta = WarForecasts.RaidEta(World, Balance, Player, a.Army);
                }
            }

            int men = ext.LocalLevyMen(World, Player, county, out int days);
            var o = new JsonOut();
            o.Obj().Prop("ok", why == null).Prop("whyNotRu", why == null ? null : Ru.Reason(why));

            // With no band about the same order calls «Стража края», the men of this shire alone (19 §10.6): the numbers of a
            // levy of the neighbours too would not be its numbers.
            NumOrNull(o, "men", threat ? men : (int?)null);
            NumOrNull(o, "days", threat ? days : (int?)null);
            NumOrNull(o, "raidDays", q?.HarmDays);
            o.Prop("inTime", q.HasValue && q.Value.MenBeforeHarm > 0)
                .Prop("textRu", why != null ? null : q.HasValue ? LevyTextRu(q.Value, eta) : threat ? "Встанет за " + Ru.Days(days) : "Стража края: люди этого шира").End();
            return o.ToString();
        }
    }
}
