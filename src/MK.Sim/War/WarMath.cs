using System;
using MK.Core;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>Forecast band of a battle (05 §14.6 «Прогноз перед атакой»).</summary>
    public enum Forecast : byte
    {
        /// <summary>Разгром (&lt; 20 %).</summary>
        Rout = 0,

        /// <summary>Поражение (20–39 %).</summary>
        Defeat = 1,

        /// <summary>Равно (40–59 %).</summary>
        Even = 2,

        /// <summary>Победа (60–79 %).</summary>
        Victory = 3,

        /// <summary>Уверенная победа (≥ 80 %).</summary>
        SureVictory = 4,
    }

    /// <summary>
    /// Pure war formulas of 05 §14 with the 11 §2.3 changes (no state, no RNG): levy of a county, supply limit and
    /// attrition, battle power with counters, advantage, win chance, casualties, siege days, bribe, war-score parts,
    /// ransom. Every number comes from <see cref="WarRules"/> or the economy tables; all arithmetic is <see cref="Fx"/>.
    /// </summary>
    public static class WarMath
    {
        /// <summary>Square root of a non-negative <see cref="Fx"/> (Newton's method on Fx; exact to a few ulp, deterministic).</summary>
        public static Fx Sqrt(Fx x)
        {
            if (x < Fx.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(x), "negative");
            }

            if (x == Fx.Zero)
            {
                return Fx.Zero;
            }

            // Start above the root: max(x, 1) is ≥ √x for every x.
            Fx y = x > Fx.One ? x : Fx.One;
            for (int i = 0; i < 64; i++)
            {
                Fx next = (y + (x / y)) / 2;
                if (next >= y)
                {
                    break;
                }

                y = next;
            }

            return y;
        }

        /// <summary>
        /// Levy of one county (05 §14.1, bases 11 §2.3): <c>Σ база_владения × М_рельефа × (1 + обжитость × 0,01) × Контроль</c>,
        /// over all holdings of the county, × (1 + building levy bonuses + the Marshal's «Сбор ополчения») — before the burh garrison is held back.
        /// </summary>
        public static Fx CountyLevyRaw(World world, BalanceTables balance, WarRules rules, MK.Core.Entities.CountyId county)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            ref CountyRow c = ref world.Counties.Get(county);
            Fx baseMen = Fx.Zero;
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                MK.Core.Entities.HoldingId h = c.GetHolding(s);
                if (world.Holdings.Contains(h))
                {
                    HoldingKind kind = world.Holdings.Get(h).Kind;
                    if (kind != HoldingKind.Empty)
                    {
                        baseMen += balance.Holding(kind).Levy;
                    }
                }
            }

            Fx terrain = c.Terrain < balance.Terrains.Count ? balance.Terrain(c.Terrain).Levy : Fx.One;
            Fx dev = Fx.One + (rules.LevyDevelopmentPerPoint * c.Development);

            // 16 §1.4.2: building levy bonuses (barracks, craft quarter); 17 §8: the Marshal's «Сбор ополчения» +20 %;
            // 16 §1.4.1.1: the burh garrison stays on the walls (field levy − 0,5 × burh garrison, not below 0).
            Fx pct = Works.Fortifications.LevyPercent(world, balance, c);
            if (world.Titles.Contains(c.Title)
                && Works.Council.TaskActiveOn(world, balance, world.Titles.Get(c.Title).Holder, State.CouncilSeatKind.Marshal, State.CouncilTask.Levy, county))
            {
                pct += balance.Works.Council.MarshalLevyPct;
            }

            return baseMen * terrain * dev * Fx.FromRatio(c.Control, 100) * (Fx.One + pct);
        }

        /// <summary>
        /// Levy of a county in the field: <see cref="CountyLevyRaw"/> − 0,5 × the burh garrison (16 §1.4.1.1: the men on the walls stay
        /// home; not below 0).
        /// </summary>
        public static Fx CountyLevy(World world, BalanceTables balance, WarRules rules, MK.Core.Entities.CountyId county)
        {
            Fx men = CountyLevyRaw(world, balance, rules, county);
            int burh = Works.Fortifications.CountyBurhGarrison(world, balance, county);
            return burh > 0 ? Fx.Max(Fx.Zero, men - (balance.Works.BurhFieldLevyShare * burh)) : men;
        }

        /// <summary>
        /// Supply limit of a county (11 §2.3 replacing 05 §14.5): <c>(2000 + обжитость × 60 + постройки) × М_рельефа</c>,
        /// × 0.5 in winter (Dec–Feb) in the northern zone. Buildings add 0 until they carry supply effects.
        /// </summary>
        public static Fx SupplyLimit(BalanceTables balance, WarRules rules, in CountyRow county, int month)
        {
            if (balance is null || rules is null)
            {
                throw new ArgumentNullException(balance is null ? nameof(balance) : nameof(rules));
            }

            Fx terrain = county.Terrain < balance.Terrains.Count ? balance.Terrain(county.Terrain).Supply : Fx.One;
            Fx limit = (rules.SupplyBase + (rules.SupplyPerDevelopment * county.Development)) * terrain;
            if (rules.IsWinterMonth(month) && (rules.WinterRegionMask & (1 << (int)county.Region)) != 0)
            {
                limit *= rules.WinterMultiplier;
            }

            return limit;
        }

        /// <summary>
        /// Monthly attrition share (05 §14.5): 2 % for each started 50 % of excess over the supply limit; 0 within the limit.
        /// </summary>
        public static Fx AttritionRate(WarRules rules, int men, Fx limit)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx m = men;
            if (m <= limit)
            {
                return Fx.Zero;
            }

            if (limit <= Fx.Zero)
            {
                return Fx.One;
            }

            Fx excess = (m - limit) / limit;
            int steps = (excess / rules.AttritionExcessStep).CeilToInt();
            return Fx.Min(Fx.One, rules.AttritionPerStep * steps);
        }

        /// <summary>
        /// Counter factor of a unit class against an enemy composition (05 §14.6 «по составу противника, взвешенно»):
        /// <c>Σ_v доля_v × K[u, v]</c>, shares by enemy men; 1 against an empty enemy.
        /// </summary>
        public static Fx CounterFactor(WarRules rules, int unit, ReadOnlySpan<int> enemy)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            long total = 0;
            for (int v = 0; v < UnitClass.Count; v++)
            {
                total += enemy[v];
            }

            if (total == 0)
            {
                return Fx.One;
            }

            Fx k = Fx.Zero;
            for (int v = 0; v < UnitClass.Count; v++)
            {
                if (enemy[v] > 0)
                {
                    k += rules.Counters[unit, v] * Fx.FromRatio(enemy[v], total);
                }
            }

            return k;
        }

        /// <summary>
        /// Side power (05 §14.6): <c>Σ по полкам (численность/100 × (Натиск + Стойкость)/2 × K_контр) + Σ Удаль витязей × 10</c>.
        /// <paramref name="own"/> and <paramref name="enemy"/> are men by unit class (<see cref="UnitClass"/>).
        /// </summary>
        public static Fx Power(WarRules rules, ReadOnlySpan<int> own, ReadOnlySpan<int> enemy, int knightProwess)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx p = Fx.Zero;
            for (int u = 0; u < UnitClass.Count; u++)
            {
                if (own[u] <= 0)
                {
                    continue;
                }

                UnitStats s = rules.Units[u];
                Fx regiments = Fx.FromRatio(own[u], rules.RegimentSize);
                p += regiments * ((s.Attack + s.Defense) / 2) * CounterFactor(rules, u, enemy);
            }

            return p + (rules.KnightProwessPower * knightProwess);
        }

        /// <summary>Pursuit (or screen) points of a side: <c>Σ численность/100 × Преследование</c> (or Прикрытие).</summary>
        public static Fx PursuitPoints(WarRules rules, ReadOnlySpan<int> own, bool screen)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx p = Fx.Zero;
            for (int u = 0; u < UnitClass.Count; u++)
            {
                if (own[u] > 0)
                {
                    p += Fx.FromRatio(own[u], rules.RegimentSize) * (screen ? rules.Units[u].Screen : rules.Units[u].Pursuit);
                }
            }

            return p;
        }

        /// <summary>Commander part of the advantage (05 §14.4): <c>clamp(Меч_свой − Меч_врага, −15, 15)</c>.</summary>
        public static int CommanderAdvantage(WarRules rules, int ownMartial, int enemyMartial)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return Math.Max(-rules.CommanderAdvantageCap, Math.Min(rules.CommanderAdvantageCap, ownMartial - enemyMartial));
        }

        /// <summary>Advantage multiplier <c>1 + 0,04 × A</c>, not below <see cref="WarRules.MinAdvantageMultiplier"/>.</summary>
        public static Fx AdvantageMultiplier(WarRules rules, int advantage)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return Fx.Max(rules.MinAdvantageMultiplier, Fx.One + (rules.AdvantageFactor * advantage));
        }

        /// <summary>
        /// Battle ratio (05 §14.6): <c>R = P_ат × (1 + 0,04 × A_ат) / (P_об × (1 + 0,04 × A_об))</c>. A side without power
        /// loses: R is <see cref="Fx.MaxValue"/>-like large (1000) when the defender has no power, 0 when the attacker has none.
        /// </summary>
        public static Fx Ratio(WarRules rules, Fx attackerPower, int attackerAdvantage, Fx defenderPower, int defenderAdvantage)
        {
            Fx a = attackerPower * AdvantageMultiplier(rules, attackerAdvantage);
            Fx d = defenderPower * AdvantageMultiplier(rules, defenderAdvantage);
            if (d <= Fx.Zero)
            {
                return a > Fx.Zero ? Fx.FromInt(1000) : Fx.One;
            }

            return Fx.Min(Fx.FromInt(1000), a / d);
        }

        /// <summary>Attacker's win chance (05 §14.6): <c>R² / (1 + R²)</c>.</summary>
        public static Fx WinChance(Fx r)
        {
            if (r >= Fx.FromInt(1000))
            {
                return Fx.One;
            }

            Fx r2 = r * r;
            return r2 / (Fx.One + r2);
        }

        /// <summary>Forecast band of a win chance (05 §14.6): ≥ 80 / 60–79 / 40–59 / 20–39 / &lt; 20 %.</summary>
        public static Forecast ForecastOf(Fx chance)
        {
            if (chance >= Fx.FromRatio(80, 100))
            {
                return Forecast.SureVictory;
            }

            if (chance >= Fx.FromRatio(60, 100))
            {
                return Forecast.Victory;
            }

            if (chance >= Fx.FromRatio(40, 100))
            {
                return Forecast.Even;
            }

            return chance >= Fx.FromRatio(20, 100) ? Forecast.Defeat : Forecast.Rout;
        }

        /// <summary>
        /// Loser's casualty share (05 §14.6): base 25–40 % (<paramref name="baseShare"/>), + 0,5 % for every 10 points of
        /// the winner's pursuit above the loser's screen ([ИГРА]: screen offsets pursuit), capped.
        /// </summary>
        public static Fx LoserLossShare(WarRules rules, Fx baseShare, Fx winnerPursuit, Fx loserScreen)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx net = Fx.Max(Fx.Zero, winnerPursuit - loserScreen);
            return Fx.Min(rules.LoserLossesCap, baseShare + (rules.PursuitPer10 * (net / 10)));
        }

        /// <summary>Melee phase length (05 §14.6: up to 20 days): longer when the battle is close, <c>1 + (max − 1) × (1 − |2p − 1|)</c>.</summary>
        public static int MeleeDays(WarRules rules, Fx chance)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx closeness = Fx.One - Fx.Abs((chance * 2) - Fx.One);
            return 1 + ((rules.MeleeMaxDays - 1) * closeness).RoundToInt();
        }

        /// <summary>Victory prestige (05 §14.6: +10…+100): <c>clamp(10 + 0,02 × потери врага, 10, 100)</c>.</summary>
        public static Fx VictoryPrestige(WarRules rules, int enemyLosses)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return Fx.Clamp(rules.VictoryPrestigeMin + (rules.VictoryPrestigePerMan * enemyLosses), rules.VictoryPrestigeMin, rules.VictoryPrestigeMax);
        }

        /// <summary>Battle war score (05 §14.8): <c>min(25, потери врага / его общая численность в войне × 100)</c>.</summary>
        public static Fx BattleScore(WarRules rules, int enemyLosses, int enemyStrength)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (enemyStrength <= 0)
            {
                return enemyLosses > 0 ? rules.ScoreBattleCap : Fx.Zero;
            }

            return Fx.Min(rules.ScoreBattleCap, Fx.FromRatio(enemyLosses * 100L, enemyStrength));
        }

        /// <summary>Score of one occupied war-goal county (05 §14.8: 10–40 by the share of the goal): <c>clamp(100 / N, 10, 40)</c>.</summary>
        public static Fx TargetCountyScore(WarRules rules, int targetCount)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx v = targetCount > 0 ? Fx.FromRatio(100, targetCount) : rules.ScoreTargetMax;
            return Fx.Clamp(v, rules.ScoreTargetMin, rules.ScoreTargetMax);
        }

        /// <summary>Score of another occupied enemy county (05 §14.8: 2–5): <c>2 + 3 × обжитость / 100</c>.</summary>
        public static Fx OtherCountyScore(WarRules rules, int development)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx v = rules.ScoreOtherMin + ((rules.ScoreOtherMax - rules.ScoreOtherMin) * Fx.FromRatio(Math.Max(0, Math.Min(100, development)), 100));
            return Fx.Clamp(v, rules.ScoreOtherMin, rules.ScoreOtherMax);
        }

        /// <summary>
        /// Days to take a fort (05 §14.7): <c>45 × уровень × √(1000 / max(n, 500)) × (1 − 0,25 × [машины]) × (1 − Меч × 0,01)</c>.
        /// Level 2, 2000 men, no engines, martial 0 → 63,6 days («≈ 64»).
        /// </summary>
        public static Fx SiegeDays(WarRules rules, int fortLevel, int men, bool engines, int martial)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Fx size = Sqrt(Fx.FromRatio(rules.SiegeReferenceMen, Math.Max(men, rules.SiegeMinMen)));
            Fx d = rules.SiegeBaseDays * fortLevel * size;
            if (engines)
            {
                d *= Fx.One - rules.SiegeEnginesFactor;
            }

            return d * Fx.Max(Fx.Zero, Fx.One - (rules.SiegeMartialFactor * martial));
        }

        /// <summary>Bribe of the commandant (05 §14.7): <c>25 × уровень × обжитость / 10 + 50</c> gold.</summary>
        public static Fx BribeCost(WarRules rules, int fortLevel, int development)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return (rules.BribePerLevel * fortLevel * Fx.FromRatio(development, rules.BribeDevelopmentDivisor)) + rules.BribeBase;
        }

        /// <summary>
        /// Ransom of a prisoner (11 §7.6): <c>12 × МД12 × k_ранга × k_родства</c> (МД12 of the payer, not below 0;
        /// the «Признание» bonus waits for that system).
        /// </summary>
        public static Fx Ransom(WarRules rules, Fx payerMd12, TitleTier payerTier, Fx kinFactor)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return Fx.Max(Fx.Zero, payerMd12) * rules.RansomMonths * rules.RansomRank[(int)payerTier] * kinFactor;
        }

        /// <summary>
        /// Splits <paramref name="total"/> (at most Σ weights) over <paramref name="weights"/> in proportion: floors first,
        /// then one more to the largest remainders (ties by lower index — a total order). At most 64 weights.
        /// </summary>
        public static void Apportion(long total, ReadOnlySpan<int> weights, Span<int> result)
        {
            if (weights.Length > 64)
            {
                throw new ArgumentOutOfRangeException(nameof(weights), "at most 64 weights");
            }

            long sum = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                sum += Math.Max(0, weights[i]);
            }

            total = Math.Max(0, Math.Min(total, sum));
            long assigned = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                result[i] = sum == 0 ? 0 : (int)(total * Math.Max(0, weights[i]) / sum);
                assigned += result[i];
            }

            ulong bumped = 0;
            for (long left = total - assigned; left > 0; left--)
            {
                int best = -1;
                long bestRem = -1;
                for (int i = 0; i < weights.Length; i++)
                {
                    long w = Math.Max(0, weights[i]);
                    if (w == 0 || (bumped & (1UL << i)) != 0)
                    {
                        continue;
                    }

                    long rem = (total * w) % sum;
                    if (rem > bestRem)
                    {
                        bestRem = rem;
                        best = i;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                bumped |= 1UL << best;
                result[best]++;
            }
        }
    }
}
