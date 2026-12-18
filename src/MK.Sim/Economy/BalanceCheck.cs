using System;
using MK.Core;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// Income and expense totals of one realm over a period (normally the 12 monthly pulses of a year), accumulated from
    /// the <see cref="RealmLedger"/> of every pulse plus the AI's hire spending. Used by the balance report (11 §13.2).
    /// </summary>
    public struct RealmPeriodTotals
    {
        /// <summary>Number of monthly pulses accumulated.</summary>
        public int Months;

        /// <summary>Σ gross income.</summary>
        public Fx Gross;

        /// <summary>Σ domain income.</summary>
        public Fx Domain;

        /// <summary>Σ income from vassals, abstract holdings included.</summary>
        public Fx Vassal;

        /// <summary>Σ vassal share of abstract holdings (part of <see cref="Vassal"/>).</summary>
        public Fx Abstract;

        /// <summary>Σ paid to the liege.</summary>
        public Fx Liege;

        /// <summary>Σ retinue upkeep.</summary>
        public Fx Retinue;

        /// <summary>Σ regiment hiring (AI).</summary>
        public Fx Hire;

        /// <summary>Σ raised levy upkeep.</summary>
        public Fx Levy;

        /// <summary>Σ court upkeep.</summary>
        public Fx Court;

        /// <summary>Σ construction payments, Great works included (11 §10.3 «Постройки (включая Великие стройки)»).</summary>
        public Fx Construction;

        /// <summary>Σ Great work payments (part of <see cref="Construction"/>).</summary>
        public Fx GreatWorks;

        /// <summary>Σ solemn deeds paid by the AI (great feasts, 11 §6.6.6).</summary>
        public Fx Deeds;

        /// <summary>Σ mercenary hire and upkeep (<see cref="WarFlows.MercenarySpend"/>, integ/war): part of the army line of 11 §10.3.</summary>
        public Fx Mercenaries;

        /// <summary>Σ net of the other war flows (loot, danegeld, ransom, bribes, sea transport, claims; <see cref="WarFlows.OtherNet"/>).</summary>
        public Fx WarOther;

        /// <summary>Σ net change of gold from the ledger minus hiring and deeds, war flows included.</summary>
        public readonly Fx Net => Gross - Liege - Retinue - Hire - Levy - Court - Construction - Deeds - Mercenaries + WarOther;

        /// <summary>Adds one monthly ledger and the hire spending of that month.</summary>
        public void Add(in RealmLedger l, Fx hire) => Add(l, hire, Fx.Zero);

        /// <summary>Adds one monthly ledger, the hire spending and the deeds (great feasts) of that month.</summary>
        public void Add(in RealmLedger l, Fx hire, Fx deeds)
        {
            Deeds += deeds;
            GreatWorks += l.GreatWorkSpend;
            Construction += l.GreatWorkSpend;
            Months++;
            Gross += l.Gross;
            Domain += l.DomainIncome;
            Vassal += l.VassalIncome;
            Abstract += l.AbstractIncome;
            Liege += l.PaidToLiege;
            Retinue += l.RetinueUpkeep;
            Hire += hire;
            Levy += l.LevyUpkeep + l.BurhUpkeep;
            Court += l.CourtUpkeep;
            Construction += l.ConstructionSpend - l.War.Construction;
            Mercenaries += l.War.MercenarySpend;
            WarOther += l.War.OtherNet;
        }
    }

    /// <summary>Result of comparing one realm-period with the corridors of 11 §10.2–§10.4 (−1 below, 0 inside, +1 above).</summary>
    public struct BalanceVerdict
    {
        /// <summary>Rank of comparison (<see cref="BalanceCorridors.BenchRank"/>).</summary>
        public TitleTier BenchRank;

        /// <summary>Average monthly gross income.</summary>
        public Fx GrossMonthly;

        /// <summary>Domain share of gross.</summary>
        public Fx DomainShare;

        /// <summary>Vassal share of gross (abstract holdings included).</summary>
        public Fx VassalShare;

        /// <summary>Army share (retinue upkeep + hiring + mercenaries) of gross.</summary>
        public Fx ArmyShare;

        /// <summary>Court share of gross.</summary>
        public Fx CourtShare;

        /// <summary>Construction share of gross.</summary>
        public Fx ConstructionShare;

        /// <summary>Solemn deeds share of gross (11 §10.3 «Дипломатия, подарки, карты, деяния»).</summary>
        public Fx DeedsShare;

        /// <summary>Savings (net) share of gross.</summary>
        public Fx SavingsShare;

        /// <summary>Treasury in МД12 at the end of the period (0 when МД12 ≤ 0).</summary>
        public Fx TreasuryMd12;

        /// <summary>Gross income vs 11 §10.2.</summary>
        public int GrossFlag;

        /// <summary>Domain share vs 11 §10.2.</summary>
        public int DomainFlag;

        /// <summary>Vassal share vs 11 §10.2.</summary>
        public int VassalFlag;

        /// <summary>Army share vs 11 §10.3.</summary>
        public int ArmyFlag;

        /// <summary>Court share vs 11 §10.3.</summary>
        public int CourtFlag;

        /// <summary>Construction share vs 11 §10.3.</summary>
        public int ConstructionFlag;

        /// <summary>Savings share vs 11 §10.3.</summary>
        public int SavingsFlag;

        /// <summary>Treasury vs 11 §10.4.</summary>
        public int TreasuryFlag;
    }

    /// <summary>Balance check of the economy against the target corridors (11 §10.2–§10.4, §13.3 M07/M08).</summary>
    public static class BalanceCheck
    {
        /// <summary>
        /// Compares a realm-period with the corridors. <paramref name="year"/> selects the era row of 11 §10.2; the rank of
        /// comparison is <see cref="BalanceCorridors.BenchRank"/> of <paramref name="titleTier"/> and
        /// <paramref name="realmCounties"/>. Shares are of gross income; with no income all shares are 0.
        /// </summary>
        public static BalanceVerdict Evaluate(BalanceCorridors c, int year, TitleTier titleTier, int realmCounties, in RealmPeriodTotals t, Fx gold, Fx md12)
        {
            if (c is null)
            {
                throw new ArgumentNullException(nameof(c));
            }

            var v = new BalanceVerdict { BenchRank = c.BenchRank(titleTier, realmCounties) };
            if (t.Months > 0)
            {
                v.GrossMonthly = t.Gross / t.Months;
            }

            if (t.Gross > Fx.Zero)
            {
                v.DomainShare = t.Domain / t.Gross;
                v.VassalShare = t.Vassal / t.Gross;
                v.ArmyShare = (t.Retinue + t.Hire + t.Mercenaries) / t.Gross;
                v.CourtShare = t.Court / t.Gross;
                v.ConstructionShare = t.Construction / t.Gross;
                v.DeedsShare = t.Deeds / t.Gross;
                v.SavingsShare = t.Net / t.Gross;
            }

            v.TreasuryMd12 = md12 > Fx.Zero ? gold / md12 : Fx.Zero;
            if (v.BenchRank == TitleTier.None)
            {
                return v;
            }

            IncomeCorridor? inc = c.IncomeAt(year, v.BenchRank);
            if (inc != null)
            {
                v.GrossFlag = inc.Gross.Compare(v.GrossMonthly);
                v.DomainFlag = inc.DomainShare.Compare(v.DomainShare);
                v.VassalFlag = inc.VassalShare.Compare(v.VassalShare);
            }

            ExpenseCorridor ex = c.Expenses[(int)v.BenchRank];
            v.ArmyFlag = ex.Army.Compare(v.ArmyShare);
            v.CourtFlag = ex.Court.Compare(v.CourtShare);
            v.ConstructionFlag = ex.Construction.Compare(v.ConstructionShare);
            v.SavingsFlag = ex.Savings.Compare(v.SavingsShare);
            v.TreasuryFlag = md12 > Fx.Zero ? c.Reserves[(int)v.BenchRank].TreasuryMd12.Compare(v.TreasuryMd12) : 0;
            return v;
        }

        /// <summary>Flag as text: «ok», «low» or «high».</summary>
        public static string FlagText(int flag) => flag < 0 ? "low" : (flag > 0 ? "high" : "ok");
    }
}
