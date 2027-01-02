using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.Life
{
    /// <summary>One row of the base mortality table (05 §5.6): ages [<see cref="FromAge"/>, <see cref="ToAge"/>].</summary>
    public readonly struct MortalityBand
    {
        /// <summary>Creates a band.</summary>
        public MortalityBand(int fromAge, int toAge, Fx annual)
        {
            FromAge = fromAge;
            ToAge = toAge;
            Annual = annual;
        }

        /// <summary>First full year of age of the band.</summary>
        public int FromAge { get; }

        /// <summary>Last full year of age of the band (<see cref="int.MaxValue"/> for the open last band).</summary>
        public int ToAge { get; }

        /// <summary>Base annual probability of natural death.</summary>
        public Fx Annual { get; }
    }

    /// <summary>
    /// Demographic parameters (DYN-01) from <c>balance/demography.yaml</c>: mortality by age and health
    /// (05 §5.6), conception (05 §5.6, 12 §1.5.5), historical births and arrivals (12 §1.5.3–1.5.4, §1.4.3),
    /// naming (12 §1.5.2), the matchmaker (DYN-04) and the population regulator (L-08). Pure data plus pure functions;
    /// every value is <see cref="Fx"/> or an integer.
    /// </summary>
    public sealed class DemographyTables
    {
        /// <summary>Age of majority (05 §5.1).</summary>
        public int AdulthoodAge { get; set; } = 16;

        /// <summary>Base annual mortality by age, ascending, contiguous from 0, last band open.</summary>
        public IReadOnlyList<MortalityBand> Mortality { get; set; } = new MortalityBand[0];

        /// <summary>Base of the health multiplier <c>M = base^(pivot − Здоровье)</c> (05 §5.6: 1,5).</summary>
        public Fx HealthBase { get; set; } = Fx.FromRatio(3, 2);

        /// <summary>Pivot health of the multiplier (05 §5.6: 5).</summary>
        public int HealthPivot { get; set; } = 5;

        /// <summary>Health of a newborn (05 §5.1 default 5).</summary>
        public int NewbornHealth { get; set; } = 5;

        /// <summary>Fertility of a newborn, % (05 §5.1 default 50 %).</summary>
        public int NewbornFertility { get; set; } = 50;

        /// <summary>The six skills of a character born in play until education exists (interim).</summary>
        public int NewbornSkill { get; set; } = 5;

        /// <summary>Monthly conception chance of a couple with average fertility (05 §5.6: 2,5 %).</summary>
        public Fx ConceptionMonthly { get; set; } = Fx.FromRatio(25, 1000);

        /// <summary>Fertility that gives a factor of 1 (05 §5.6: 50 %).</summary>
        public int FertilityPivot { get; set; } = 50;

        /// <summary>Minimum age of the mother for a birth in play (12 §1.5.5: 16).</summary>
        public int MotherMinAge { get; set; } = 16;

        /// <summary>Maximum age of the mother for a birth in play (12 §1.5.5: 45).</summary>
        public int MotherMaxAge { get; set; } = 45;

        /// <summary>Age of the mother from which <see cref="LateMultiplier"/> applies (05 §5.6: after 40).</summary>
        public int LateAge { get; set; } = 40;

        /// <summary>Conception multiplier for older mothers (05 §5.6: ×0,4).</summary>
        public Fx LateMultiplier { get; set; } = Fx.FromRatio(2, 5);

        /// <summary>Months without conception after a birth (05 §5.6: 12).</summary>
        public int CooldownMonths { get; set; } = 12;

        /// <summary>Days from conception to birth [оценка].</summary>
        public int PregnancyDays { get; set; } = 280;

        /// <summary>Boys per 100 girls at birth (12 §1.5.5: 105 : 100).</summary>
        public int MalePer100Female { get; set; } = 105;

        /// <summary>Minimum age of both spouses for married life in play (12 §1.5.5: 16).</summary>
        public int MarriageMinAge { get; set; } = 16;

        /// <summary>The yearly AI matchmaker «Сваха» (DYN-04, 05 §15.1–§15.2, §15.6) is on.</summary>
        public bool MatchmakingEnabled { get; set; } = true;

        /// <summary>
        /// Whether historical characters take part in matchmaking (those not bound to a pending historical marriage
        /// or birth of the content); otherwise only characters born in play do.
        /// </summary>
        public bool MatchIncludeHistorical { get; set; } = true;

        /// <summary>Yearly chance of a member of a ruler's family (child, sibling) to be matched [ИГРА], before the population pressure.</summary>
        public Fx FamilyMarriageChance { get; set; } = Fx.FromRatio(1, 2);

        /// <summary>Oldest bride (05 §15.2 warns about «возраст &gt; 40»).</summary>
        public int MatchFemaleMaxAge { get; set; } = 40;

        /// <summary>Oldest groom [ИГРА].</summary>
        public int MatchMaleMaxAge { get; set; } = 60;

        /// <summary>Largest age gap of a matched couple in years [ИГРА].</summary>
        public int MatchMaxAgeGap { get; set; } = 15;

        /// <summary>Candidates looked at around the ideal age of the partner (bounds the search: O(n log n) per year).</summary>
        public int MatchSearchWindow { get; set; } = 24;

        /// <summary>Score weight of the rank difference (per tier of the family).</summary>
        public int MatchWeightRank { get; set; } = 20;

        /// <summary>Score bonus of a partner of the same culture.</summary>
        public int MatchWeightCulture { get; set; } = 10;

        /// <summary>Score weight of the partner's dynasty standing (per tier of the dynasty head, plus renown level).</summary>
        public int MatchWeightDynasty { get; set; } = 5;

        /// <summary>Score penalty per year of distance from the ideal age of the partner.</summary>
        public int MatchWeightAgeYear { get; set; } = 1;

        /// <summary>Population regulator (L-08): characters the map carries per county before family marriages stop.</summary>
        public int CapacityPerCounty { get; set; } = 4;

        /// <summary>Share of the capacity from which the family marriage chance falls linearly to 0 at the full capacity.</summary>
        public Fx PressureSoftShare { get; set; } = Fx.FromRatio(3, 4);

        /// <summary>The same pressure also scales the conception chance of couples outside the ruling line.</summary>
        public bool PressureFertility { get; set; }

        /// <summary>Hard cap below INV-POP (07 §16.2, 15 000): at this many living characters nobody conceives or is matched.</summary>
        public int PopulationHardCap { get; set; } = 13500;

        /// <summary>«Человек времени» (09 §C.0.3) may arrive at a court as the spouse of a ruler or heir without a match.</summary>
        public bool TimePersonEnabled { get; set; } = true;

        /// <summary>Youngest «человек времени» (09 §C.0.3: 18).</summary>
        public int TimePersonMinAge { get; set; } = 18;

        /// <summary>Oldest «человек времени» (09 §C.0.3: 35).</summary>
        public int TimePersonMaxAge { get; set; } = 35;

        /// <summary>A «человек времени» arrives only while the court has fewer adults than this (09 §C.0.3: 6).</summary>
        public int TimePersonCourtMaxAdults { get; set; } = 6;

        /// <summary>Historical births: youngest mother (12 §1.5.3: 14).</summary>
        public int HistMotherMinAge { get; set; } = 14;

        /// <summary>Historical births: oldest mother (12 §1.5.3: 48).</summary>
        public int HistMotherMaxAge { get; set; } = 48;

        /// <summary>Historical births: youngest father (12 §1.5.3: 15).</summary>
        public int HistFatherMinAge { get; set; } = 15;

        /// <summary>Historical births: slack around the EDTF window in years (12 §1.5.3: ± 1 year).</summary>
        public int HistWindowSlackYears { get; set; } = 1;

        /// <summary>Historical births: not earlier than the start date + this many months (12 §1.4.2 п. 2: 1).</summary>
        public int HistEarliestAfterStartMonths { get; set; } = 1;

        /// <summary>Arrivals: not before this age (12 §1.5.4: «не раньше совершеннолетия»).</summary>
        public int ArrivalMinAge { get; set; } = 16;

        /// <summary>Arrivals with unknown birth: age at appearance of a man (12 §1.4.3: R − 20).</summary>
        public int InferredAgeMale { get; set; } = 20;

        /// <summary>Arrivals with unknown birth: age at appearance of a woman (12 §1.4.3: R − 18).</summary>
        public int InferredAgeFemale { get; set; } = 18;

        /// <summary>Arrivals with unknown birth: age at appearance of a bishop (12 §1.4.3: 35).</summary>
        public int InferredAgeBishop { get; set; } = 35;

        /// <summary>Naming: share of "ancestor name" (12 §1.5.2: 60 %).</summary>
        public int NameAncestorPercent { get; set; } = 60;

        /// <summary>Naming: share of "leading name of the dynasty" (12 §1.5.2: 30 %).</summary>
        public int NameLeitPercent { get; set; } = 30;

        /// <summary>Naming: share of the culture pool (12 §1.5.2: 10 %).</summary>
        public int NamePoolPercent { get; set; } = 10;

        /// <summary>Naming: ancestors up to this many generations (12 §1.5.2: 1–3).</summary>
        public int NameMaxGenerations { get; set; } = 3;

        /// <summary>Naming: tolerance of the attestation window in years (12 §1.5.2 б: 100).</summary>
        public int NameAttestedSlackYears { get; set; } = 100;

        /// <summary>Naming: share of the second culture in mixed marriages (12 §1.5.2 а: 25 %).</summary>
        public int NameSecondCulturePercent { get; set; } = 25;

        /// <summary>Naming: pool weights by frequency band high : mid : low (12 §1.5.2: 3 : 2 : 1).</summary>
        public int[] NameBandWeights { get; set; } = { 3, 2, 1 };

        /// <summary>Base annual mortality at <paramref name="age"/> full years.</summary>
        public Fx AnnualMortality(int age)
        {
            for (int i = 0; i < Mortality.Count; i++)
            {
                if (age >= Mortality[i].FromAge && age <= Mortality[i].ToAge)
                {
                    return Mortality[i].Annual;
                }
            }

            return Mortality.Count > 0 ? Mortality[Mortality.Count - 1].Annual : Fx.Zero;
        }

        /// <summary>
        /// Health multiplier <c>M = base^(pivot − health)</c> (05 §5.6). Exact for whole health values; between
        /// two whole values it is interpolated linearly (no <c>pow</c> on fixed point).
        /// </summary>
        public Fx HealthMultiplier(Fx16 health)
        {
            Fx e = Fx.FromInt(HealthPivot) - health.ToFx();
            int n = e.FloorToInt();
            Fx frac = e - Fx.FromInt(n);
            Fx m = Fx.One;
            for (int i = 0; i < n; i++)
            {
                m *= HealthBase;
            }

            for (int i = 0; i > n; i--)
            {
                m /= HealthBase;
            }

            // base^(n + f) ≈ base^n × (1 + (base − 1) × f)
            return m * (Fx.One + ((HealthBase - Fx.One) * frac));
        }

        /// <summary>Monthly probability of natural death: annual / 12 × health multiplier, at most 1 (05 §5.6).</summary>
        public Fx MonthlyDeathChance(int age, Fx16 health)
        {
            Fx p = AnnualMortality(age) / 12 * HealthMultiplier(health);
            return p > Fx.One ? Fx.One : p;
        }

        /// <summary>
        /// Monthly conception chance of a couple (05 §5.6): <c>2,5 % × (плодовитость_М / 50 %) × (плодовитость_Ж / 50 %)</c>,
        /// ×0,4 when the woman is <see cref="LateAge"/> or older; 0 outside the mother's age range.
        /// </summary>
        public Fx MonthlyConceptionChance(int motherAge, int motherFertility, int fatherFertility)
        {
            if (motherAge < MotherMinAge || motherAge > MotherMaxAge)
            {
                return Fx.Zero;
            }

            Fx p = ConceptionMonthly * Fx.FromRatio(fatherFertility, FertilityPivot) * Fx.FromRatio(motherFertility, FertilityPivot);
            if (motherAge >= LateAge)
            {
                p *= LateMultiplier;
            }

            return p > Fx.One ? Fx.One : p;
        }

        /// <summary>Checks internal consistency; throws <see cref="ArgumentException"/> with the first problem.</summary>
        public void Validate()
        {
            if (Mortality.Count == 0 || Mortality[0].FromAge != 0 || Mortality[Mortality.Count - 1].ToAge != int.MaxValue)
            {
                throw new ArgumentException("mortality bands must start at age 0 and end with an open band");
            }

            for (int i = 1; i < Mortality.Count; i++)
            {
                if (Mortality[i].FromAge != Mortality[i - 1].ToAge + 1)
                {
                    throw new ArgumentException("mortality bands must be contiguous (gap or overlap at age " + Mortality[i].FromAge + ")");
                }
            }

            if (NameAncestorPercent + NameLeitPercent + NamePoolPercent != 100)
            {
                throw new ArgumentException("naming shares must add up to 100");
            }

            if (NameBandWeights.Length != 3)
            {
                throw new ArgumentException("naming band weights need three values (high, mid, low)");
            }
        }
    }
}
