using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Views.WarViews
{
    /// <summary>Battle forecast (05 §14.6, 16 §2.5): the battle formula without the random factor.</summary>
    public readonly struct BattleForecastView
    {
        /// <summary>Creates a forecast.</summary>
        public BattleForecastView(Fx chance, int ownMen, int enemyMen, int ownAdvantage, int enemyAdvantage, bool raid)
        {
            Chance = chance;
            Band = WarMath.ForecastOf(chance);
            OwnMen = ownMen;
            EnemyMen = enemyMen;
            OwnAdvantage = ownAdvantage;
            EnemyAdvantage = enemyAdvantage;
            Raid = raid;
            Line = null;
        }

        /// <summary>Creates a forecast from the one forecast of the line (22 §16 п. 3); the «advantages» are the Дух at the start.</summary>
        public BattleForecastView(LineForecast line, int ownMen, int enemyMen, bool raid)
            : this(line is null ? Fx.Zero : line.Chance, ownMen, enemyMen, line?.Setup.A.MoraleStart ?? 0, line?.Setup.D.MoraleStart ?? 0, raid)
        {
            Line = line;
        }

        /// <summary>Win chance of the attacking side.</summary>
        public Fx Chance { get; }

        /// <summary>Band of the chance.</summary>
        public Forecast Band { get; }

        /// <summary>Men of the attacking side.</summary>
        public int OwnMen { get; }

        /// <summary>Men of the defending side.</summary>
        public int EnemyMen { get; }

        /// <summary>Advantage of the attacking side.</summary>
        public int OwnAdvantage { get; }

        /// <summary>Advantage of the defending side.</summary>
        public int EnemyAdvantage { get; }

        /// <summary>True when the enemy is a raid (no war needed).</summary>
        public bool Raid { get; }

        /// <summary>The band in words.</summary>
        public string LabelRu => WarForecasts.BandRu(Band);

        /// <summary>The forecast of the line behind the chance: the setup, the lines as the commanders would set them, the days; null for an empty side.</summary>
        public LineForecast? Line { get; }
    }

    /// <summary>
    /// The one forecast of the game (22 §16 п. 3): the exact chance of <see cref="LineOdds"/> for a battle as it would start
    /// now — both commanders set their lines, nobody gives a Наказ — with the setup and the days.
    /// </summary>
    public sealed class LineForecast
    {
        /// <summary>The attacker's chance.</summary>
        public Fx Chance { get; set; }

        /// <summary>The days of the battle by 19 §5.7.</summary>
        public int Days { get; set; }

        /// <summary>The setup (the attacker is <see cref="LineSetup.A"/>).</summary>
        public LineSetup Setup { get; set; } = new LineSetup();

        /// <summary>The lines the chance is counted for: of both commanders, or with the строй of the player in force.</summary>
        public LineState Deployed { get; set; } = null!;

        /// <summary>The строй in force behind a forecast for the player; null in a forecast of the computer and for an empty side.</summary>
        public LineArray? Array { get; set; }
    }

    /// <summary>Siege forecast (16 §2.6): days left, stores, breach, and the three ways of the fork.</summary>
    public readonly struct SiegeForecastView
    {
        /// <summary>Creates a forecast.</summary>
        public SiegeForecastView(CountyId county, Fx fortU, Fx progress, int daysLeft, int supplies, bool breach, int garrison, int besiegers, Fx assaultChance, bool assaultAllowed, Fx bribeCost, bool atFork)
        {
            County = county;
            FortU = fortU;
            Progress = progress;
            DaysLeft = daysLeft;
            Supplies = supplies;
            Breach = breach;
            Garrison = garrison;
            Besiegers = besiegers;
            AssaultChance = assaultChance;
            AssaultAllowed = assaultAllowed;
            BribeCost = bribeCost;
            AtFork = atFork;
        }

        /// <summary>The county.</summary>
        public CountyId County { get; }

        /// <summary>Strength U of the walls (the burh of the construction stream when wired, else the fort level).</summary>
        public Fx FortU { get; }

        /// <summary>Progress 0…1.</summary>
        public Fx Progress { get; }

        /// <summary>«Ждать»: days until the walls fall at the current pace (stores counted).</summary>
        public int DaysLeft { get; }

        /// <summary>Days of stores left (0 — «голод», the siege goes twice as fast).</summary>
        public int Supplies { get; }

        /// <summary>A breach is open.</summary>
        public bool Breach { get; }

        /// <summary>The garrison left after breaches.</summary>
        public int Garrison { get; }

        /// <summary>Men of the besiegers.</summary>
        public int Besiegers { get; }

        /// <summary>«Штурм»: chance of the assault.</summary>
        public Fx AssaultChance { get; }

        /// <summary>The assault is allowed (garrison × ratio men).</summary>
        public bool AssaultAllowed { get; }

        /// <summary>«Переговоры»: the price of the gate.</summary>
        public Fx BribeCost { get; }

        /// <summary>The siege waits for the besieger's decision (command 23).</summary>
        public bool AtFork { get; }
    }

    /// <summary>«Успеете / не успеете» (16 §2.6.1): the local levy against a raid on the way to a county.</summary>
    public readonly struct RaidEtaView
    {
        /// <summary>Creates a forecast.</summary>
        public RaidEtaView(ArmyId raid, CountyId target, int raidArrives, int raidLeaves, int levyMen, int levyDays, int raidMen)
            : this(raid, target, raidArrives, raidLeaves, levyMen, levyDays, raidMen, null)
        {
        }

        /// <summary>
        /// Creates a forecast of a raid that will do no harm at the county (23 §2.8): it has gone home or cannot come. The
        /// days are 0 — there is no term to show — and <paramref name="noHarmRu"/> says why in words.
        /// </summary>
        public RaidEtaView(ArmyId raid, CountyId target, int raidArrives, int raidLeaves, int levyMen, int levyDays, int raidMen, string? noHarmRu)
        {
            Raid = raid;
            Target = target;
            RaidArrives = raidArrives;
            RaidLeaves = raidLeaves;
            LevyMen = levyMen;
            LevyDays = levyDays;
            RaidMen = raidMen;
            NoHarmRu = noHarmRu ?? string.Empty;
        }

        /// <summary>Why the raid will do no harm here, in words («ватага ушла»); empty while it threatens the county.</summary>
        public string NoHarmRu { get; }

        /// <summary>The raid will do no harm at the county: the days are not a term, show <see cref="NoHarmRu"/>.</summary>
        public bool NoHarm => !string.IsNullOrEmpty(NoHarmRu);

        /// <summary>The raid army.</summary>
        public ArmyId Raid { get; }

        /// <summary>The county it heads for (or pillages).</summary>
        public CountyId Target { get; }

        /// <summary>Days until the raid reaches the county (0 when there).</summary>
        public int RaidArrives { get; }

        /// <summary>Days until the raid leaves the county with its loot.</summary>
        public int RaidLeaves { get; }

        /// <summary>Men of a local levy raised there now (command 37).</summary>
        public int LevyMen { get; }

        /// <summary>Days for that levy to gather.</summary>
        public int LevyDays { get; }

        /// <summary>Men of the raid.</summary>
        public int RaidMen { get; }

        /// <summary>The levy gathers before the raid leaves.</summary>
        public bool InTime => LevyMen > 0 && LevyDays <= RaidLeaves;

        /// <summary>The levy gathers before the raid comes.</summary>
        public bool BeforeArrival => LevyMen > 0 && LevyDays <= RaidArrives;

        /// <summary>The verdict in words.</summary>
        public string LabelRu => NoHarm ? NoHarmRu : !InTime ? "не успеете" : BeforeArrival ? "успеете встретить" : "успеете застать за грабежом";
    }

    /// <summary>A peace price (16 §2.4): «Мир с войском» or the danegeld, with the will of the other side and the risk.</summary>
    public readonly struct PeaceQuoteView
    {
        /// <summary>Creates a quote.</summary>
        public PeaceQuoteView(OfferKind kind, Fx price, Fx will, bool affordable, int truceYears, Fx keepChance)
        {
            Kind = kind;
            Price = price;
            Will = will;
            Affordable = affordable;
            TruceYears = truceYears;
            KeepChance = keepChance;
        }

        /// <summary>Buy peace in a war, or a danegeld to raiders.</summary>
        public OfferKind Kind { get; }

        /// <summary>The price.</summary>
        public Fx Price { get; }

        /// <summary>Will of the other side (≥ 0 — accepts; the danegeld is always taken).</summary>
        public Fx Will { get; }

        /// <summary>The payer has the gold.</summary>
        public bool Affordable { get; }

        /// <summary>Years of the truce bought.</summary>
        public int TruceYears { get; }

        /// <summary>Chance the truce is kept to its end («Ненадёжный мир»).</summary>
        public Fx KeepChance { get; }

        /// <summary>The other side accepts.</summary>
        public bool Accepts => Will >= Fx.Zero;
    }

    /// <summary>
    /// Read-only forecasts of the attack stream (16 §2): pure functions of the world; they never change state that is
    /// hashed (the war logic's scratch buffers are not world state).
    /// </summary>
    public static class WarForecasts
    {
        /// <summary>The band in words (05 §14.6).</summary>
        public static string BandRu(Forecast band) => band switch
        {
            Forecast.SureVictory => "верная победа",
            Forecast.Victory => "скорее победа",
            Forecast.Even => "на равных",
            Forecast.Defeat => "скорее поражение",
            _ => "разгром",
        };

        /// <summary>
        /// Forecast of <paramref name="attacker"/> attacking <paramref name="target"/> where it stands: in a war, both sides'
        /// armies there; against a raid, the raider's armies there. Null when the two do not fight.
        /// </summary>
        public static BattleForecastView? Battle(World world, BalanceTables balance, ArmyId attacker, ArmyId target) => Battle(world, balance, attacker, target, 0);

        /// <summary>
        /// The forecast of a battle <paramref name="inDays"/> days from now (19 §5.10, a march): the cards on the road of both
        /// sides that will have come by then count, so the chance and the men are those of the meeting day. 0 — now.
        /// </summary>
        public static BattleForecastView? Battle(World world, BalanceTables balance, ArmyId attacker, ArmyId target, int inDays)
        {
            if (inDays <= 0 || world is null)
            {
                return BattleNow(world!, balance, attacker, target, default);
            }

            return BattleNow(world, balance, attacker, target, world.Date.AddDays(inDays));
        }

        private static BattleForecastView? BattleNow(World world, BalanceTables balance, ArmyId attacker, ArmyId target, GameDate by)
        {
            WarRules rules = Rules(world, balance);
            if (!world.Armies.Contains(attacker) || !world.Armies.Contains(target))
            {
                return null;
            }

            ArmyRow a = world.Armies.Get(attacker);
            ArmyRow t = world.Armies.Get(target);
            var mine = new BattleSide();
            var theirs = new BattleSide();
            CountyId at = t.Location;
            WarId war = WarId.None;
            WarSide defSide = WarSide.Defender;
            bool raid = AttackQueries.RaidPair(world, attacker, target, out int ri, out ArmyId _);
            if (raid)
            {
                RaidRow r = world.Wars.Ext.Raids[ri];
                foreach (ArmyId id in world.Armies)
                {
                    ArmyRow b = world.Armies.Get(id);
                    if (!Battles.CanFight(world, b))
                    {
                        continue;
                    }

                    int k = world.Wars.Ext.RaidIndex(id);
                    bool raider = k >= 0 && world.Wars.Ext.Raids[k].Raider == r.Raider;
                    bool attackerIsRaid = world.Wars.Ext.RaidIndex(attacker) >= 0;
                    if (id == attacker || (b.Location == a.Location && b.Owner == a.Owner && attackerIsRaid == raider))
                    {
                        Battles.AddArmy(world, mine, id);
                    }
                    else if (b.Location == at && (attackerIsRaid ? AttackQueries.RaidHostile(world, r, b) : raider))
                    {
                        Battles.AddArmy(world, theirs, id);
                    }
                }

                Battles.AddKnights(world, rules, mine);
                Battles.AddKnights(world, rules, theirs);
            }
            else
            {
                war = WarQueries.EnemyWar(world, a.Owner, t.Owner);
                if (war.IsNone)
                {
                    return null;
                }

                WarSide side = world.Wars.DirectSide(war, a.Owner);
                defSide = WarQueries.Opposite(side);
                Battles.Gather(world, rules, war, side, a.Location, true, mine);
                Battles.Gather(world, rules, war, defSide, at, true, theirs);
            }

            if (by.Days > 0)
            {
                AddComing(world, mine, by);
                AddComing(world, theirs, by);
            }

            if (mine.Men <= 0 || theirs.Men <= 0)
            {
                return new BattleForecastView(mine.Men > 0 ? Fx.One : Fx.Zero, mine.Men, theirs.Men, 0, 0, raid);
            }

            LineForecast f = Line(world, rules, war, at, mine, theirs, defSide, by.Days, true);
            return new BattleForecastView(f, mine.Men, theirs.Men, raid);
        }

        // The men on the road who will have come by the meeting day join the side's count.
        private static void AddComing(World world, BattleSide side, GameDate by)
        {
            for (int i = 0; i < side.Armies.Count; i++)
            {
                side.Men += ArmyUnits.PendingMenBy(world, side.Armies[i], by);
            }
        }

        /// <summary>
        /// The one forecast (22 §16 п. 3) of <paramref name="attacker"/> attacking <paramref name="defender"/> at
        /// <paramref name="at"/> (<paramref name="defenderSide"/> — the defender's war side): the same setup and the same lines
        /// as the battle itself would start with, one call of <see cref="LineOdds.Chance(LineRules, LineState)"/>. Used by
        /// the march button, the AI, the army sheet and the head of the table. <paramref name="asOfDay"/> &gt; 0 counts the
        /// cards on the road that come by that day. No dice are spent; the world is only read.
        /// <para><paramref name="forPlayer"/> (23 §4.1 п. 12) — the forecast shown to the player: his side stands by the строй in
        /// force (<see cref="LineFormations.Effective"/>). Without it both sides stand as their commanders put them: the computer
        /// never learns the строй of the player.</para>
        /// </summary>
        public static LineForecast Line(World world, WarRules rules, WarId war, CountyId at, BattleSide attacker, BattleSide defender, WarSide defenderSide, int asOfDay = 0, bool forPlayer = false)
        {
            if (world is null || rules is null || attacker is null || defender is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : nameof(attacker));
            }

            LineSetup s = LineWorld.Build(world, rules, war, at, attacker, defender, DiceKey.Phased(world.Seed, 0), -1, false, asOfDay);
            if (s.A.Side.Cards.Length == 0 || s.D.Side.Cards.Length == 0)
            {
                return new LineForecast { Chance = s.A.Side.Cards.Length > 0 ? Fx.One : Fx.Zero, Days = 1, Setup = s, Deployed = s.State };
            }

            LineArray? array = forPlayer ? LineFormations.Effective(world, s, WarExt.GoesToTable(world, rules, war, at, attacker, defender)) : null;
            LineState deployed = array?.State ?? LinePolicy.Deploy(s.Line, s.State);
            Fx p = LineOdds.Chance(s.Line, deployed).Value;
            return new LineForecast { Chance = p, Days = LineAftermath.Days(rules.Attacks, p, s.Skirmish), Setup = s, Deployed = deployed, Array = array };
        }

        /// <summary>Forecast of the siege of <paramref name="county"/>; null when nobody besieges it.</summary>
        public static SiegeForecastView? Siege(World world, BalanceTables balance, CountyId county)
        {
            WarRules rules = Rules(world, balance);
            if (!world.Counties.Contains(county))
            {
                return null;
            }

            CountyWarRow cw = world.Wars.PeekCounty(county.Index);
            if (cw.SiegeWar.IsNone || !world.Wars.Wars.Contains(cw.SiegeWar) || !world.Characters.Contains(cw.Besieger))
            {
                return null;
            }

            WarSide side = world.Wars.DirectSide(cw.SiegeWar, cw.Besieger);
            int men = Sieges.Besiegers(world, cw.SiegeWar, side, county, out bool engines, out CharacterId _, out int martial);
            Fx u = AttackQueries.FortU(world, rules, county);
            AttackRules ar = rules.Attacks;
            int left;
            if (u <= Fx.Zero)
            {
                left = Math.Max(0, (Fx.FromInt(Math.Max(1, ar.OccupyDays)) * (Fx.One - cw.SiegeProgress)).CeilToInt());
            }
            else
            {
                // Days at the full pace while the stores last, then at the starving pace (× StarveFactor).
                Fx days = Sieges.SiegeDaysU(rules, u, Math.Max(1, men), engines, martial);
                Fx rest = Fx.One - cw.SiegeProgress;
                Fx full = days * rest;
                if (full <= Fx.FromInt(cw.Supplies))
                {
                    left = full.CeilToInt();
                }
                else
                {
                    Fx done = cw.Supplies > 0 ? Fx.FromInt(cw.Supplies) / days : Fx.Zero;
                    left = cw.Supplies + ((rest - done) * days / ar.StarveFactor).CeilToInt();
                }
            }

            int garrison = Sieges.EffectiveGarrison(world, rules, county);
            Fx bribe = WarMath.BribeCost(rules, WarQueries.FortLevel(world, rules, county), world.Counties.Get(county).Development);
            return new SiegeForecastView(county, u, cw.SiegeProgress, Math.Max(0, left), cw.Supplies, cw.Breach, garrison, men,
                Sieges.AssaultChance(world, rules, county, men), Fx.FromInt(men) >= rules.AssaultRatio * garrison, bribe, cw.ForkReached && !cw.ForkResolved);
        }

        /// <summary>
        /// «Успеете / не успеете»: can <paramref name="ruler"/> gather a local levy at the raid's county before the raid
        /// leaves it? Null when <paramref name="raid"/> is not a raid.
        /// </summary>
        public static RaidEtaView? RaidEta(World world, BalanceTables balance, CharacterId ruler, ArmyId raid)
        {
            WarRules rules = Rules(world, balance);
            int i = world.Wars.Ext.RaidIndex(raid);
            if (i < 0 || !world.Armies.Contains(raid))
            {
                return null;
            }

            RaidRow r = world.Wars.Ext.Raids[i];
            ArmyRow a = world.Armies.Get(raid);
            AttackRules ar = rules.Attacks;
            int arrives;
            int leaves;
            switch (r.Phase)
            {
                case RaidPhase.Pillaging:
                    arrives = 0;
                    leaves = Math.Max(0, r.PillageDays - r.PillageDone) + ar.PackDays;
                    break;
                case RaidPhase.Packing:
                    arrives = 0;
                    leaves = Math.Max(0, r.Until.Days - world.Date.Days);
                    break;
                case RaidPhase.Out:
                    arrives = TravelDays(world, rules, a.Location, r.Target, a);
                    if (arrives < 0)
                    {
                        // No road to the county: no term to show (never int.MaxValue in a view, 23 §2.8).
                        return new RaidEtaView(raid, r.Target, 0, 0, 0, 0, a.Men, "ватаге сюда не дойти");
                    }

                    leaves = arrives + Math.Max(1, ar.Intent(r.Intent).Days) + ar.PackDays;
                    break;
                default:
                    return new RaidEtaView(raid, r.Target, 0, 0, 0, 0, a.Men, "ватага ушла");
            }

            WarExt ext = WarExt.Of(world, balance, rules);
            int men = 0;
            int levyDays = 0;
            CharacterId h = WarQueries.CountyHolder(world, r.Target);
            if (!h.IsNone && WarQueries.TopLiege(world, h) == ruler)
            {
                men = ext.LocalLevyMen(world, ruler, r.Target, out levyDays);
            }

            return new RaidEtaView(raid, r.Target, arrives, leaves, men, levyDays, a.Men);
        }

        /// <summary>«Мир с войском» (16 §2.4): the price for <paramref name="payer"/> in <paramref name="war"/> and the host's will.</summary>
        public static PeaceQuoteView? BuyPeace(World world, BalanceTables balance, CharacterId payer, WarId war)
        {
            WarRules rules = Rules(world, balance);
            if (!world.Wars.Wars.Contains(war) || !world.Characters.Contains(payer))
            {
                return null;
            }

            WarExt ext = WarExt.Of(world, balance, rules);
            Fx price = ext.BuyPeaceCost(world, payer, war);
            Fx will = ext.BuyPeaceWill(world, war, price);
            bool gold = world.Rulers.Contains(payer) && world.Rulers.Get(payer).Gold >= price;
            int years = rules.Attacks.BuyPeaceTruceYears;
            return new PeaceQuoteView(OfferKind.Peace, price, will, gold, years, KeepChance(rules.Attacks.BreakChancePerMonth, years));
        }

        /// <summary>The danegeld <paramref name="payer"/> would pay <paramref name="raider"/> (command 30), with the risk it is broken.</summary>
        public static PeaceQuoteView Danegeld(World world, BalanceTables balance, CharacterId payer, CharacterId raider)
        {
            WarRules rules = Rules(world, balance);
            WarExt ext = WarExt.Of(world, balance, rules);
            Fx price = ext.DanegeldCost(world, payer, raider);
            bool gold = world.Rulers.Contains(payer) && world.Rulers.Get(payer).Gold >= price;
            int years = rules.Ext.DanegeldTruceYears;
            return new PeaceQuoteView(OfferKind.Danegeld, price, Fx.One, gold, years, KeepChance(rules.Attacks.BreakChancePerMonth, years));
        }

        // (1 − p)^(12 × years).
        private static Fx KeepChance(Fx perMonth, int years)
        {
            Fx keep = Fx.One;
            Fx stay = Fx.One - perMonth;
            for (int m = 0; m < years * 12; m++)
            {
                keep *= stay;
            }

            return keep;
        }

        // Days of travel; −1 when there is no road.
        private static int TravelDays(World world, WarRules rules, CountyId from, CountyId to, in ArmyRow a)
        {
            if (from == to)
            {
                return 0;
            }

            if (world.Adjacency == null)
            {
                return -1;
            }

            var pf = new Pathfinder();
            pf.Run(world.Adjacency, rules.Travel, from);
            if (!pf.Reachable(to))
            {
                return -1;
            }

            Fx d = pf.Distance(to) - a.StepProgress;
            return Math.Max(0, d.CeilToInt());
        }

        internal static WarRules Rules(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            return balance.War ?? throw new InvalidOperationException("no war rules in the balance tables");
        }
    }
}
