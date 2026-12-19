using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Views.WarViews
{
    /// <summary>A threat on the alert ladder (16 §2.6.1, АП13): «Слух» → «Замечены» → «Грабят».</summary>
    public readonly struct AlertView
    {
        /// <summary>Creates a row.</summary>
        public AlertView(ArmyId army, CharacterId raider, CountyId location, CountyId target, AlertStage stage, int men, RaidIntent intent)
        {
            Army = army;
            Raider = raider;
            Location = location;
            Target = target;
            Stage = stage;
            Men = men;
            Intent = intent;
        }

        /// <summary>The raid army.</summary>
        public ArmyId Army { get; }

        /// <summary>Its leader.</summary>
        public CharacterId Raider { get; }

        /// <summary>Where it stands (shown from «Замечены» on; a rumour gives the target only).</summary>
        public CountyId Location { get; }

        /// <summary>The county it heads for or pillages.</summary>
        public CountyId Target { get; }

        /// <summary>The stage.</summary>
        public AlertStage Stage { get; }

        /// <summary>Men («Слух» rounds them to hundreds).</summary>
        public int Men { get; }

        /// <summary>Intent (known from «Грабят» on; «Слух»/«Замечены» show the default).</summary>
        public RaidIntent Intent { get; }

        /// <summary>The stage in words.</summary>
        public string LabelRu => Stage switch
        {
            AlertStage.Rumor => "Слух",
            AlertStage.Spotted => "Замечены",
            AlertStage.Pillaging => "Грабят",
            _ => string.Empty,
        };
    }

    /// <summary>A burnt county for the map (16 §2.2.4): «гарь» while works stall, then «пепелище».</summary>
    public readonly struct BurntView
    {
        /// <summary>Creates a row.</summary>
        public BurntView(CountyId county, CharacterId raider, GameDate since, GameDate until, bool fresh, int development)
        {
            County = county;
            Raider = raider;
            Since = since;
            Until = until;
            Fresh = fresh;
            Development = development;
        }

        /// <summary>The county.</summary>
        public CountyId County { get; }

        /// <summary>Who burnt it.</summary>
        public CharacterId Raider { get; }

        /// <summary>Day the pillage ended.</summary>
        public GameDate Since { get; }

        /// <summary>Last day of the mark.</summary>
        public GameDate Until { get; }

        /// <summary>«Гарь» (works stall) rather than «пепелище».</summary>
        public bool Fresh { get; }

        /// <summary>Development lost.</summary>
        public int Development { get; }

        /// <summary>The mark in words.</summary>
        public string LabelRu => Fresh ? "гарь" : "пепелище";
    }

    /// <summary>A card of a hand (19 §10.3) with the chance of the battle if it is played now.</summary>
    public readonly struct CardView
    {
        /// <summary>Creates a row.</summary>
        public CardView(int index, string id, string nameRu, string hintRu, int value)
        {
            Index = index;
            Id = id;
            NameRu = nameRu;
            HintRu = hintRu;
            Value = value;
        }

        /// <summary>Index in the catalogue.</summary>
        public int Index { get; }

        /// <summary>Id (the argument of command 40).</summary>
        public string Id { get; }

        /// <summary>Name.</summary>
        public string NameRu { get; }

        /// <summary>Hint.</summary>
        public string HintRu { get; }

        /// <summary>The side's chance to win the battle with this card, in percent (−1 unknown).</summary>
        public int Value { get; }
    }

    /// <summary>A battle that waits for a card of <c>who</c> (16 §2.5).</summary>
    public readonly struct PendingBattleView
    {
        /// <summary>Creates a row.</summary>
        public PendingBattleView(int id, CountyId county, BattlePhase phase, GameDate phaseEnds, bool attacker, bool played)
        {
            Id = id;
            County = county;
            Phase = phase;
            PhaseEnds = phaseEnds;
            Attacker = attacker;
            Played = played;
        }

        /// <summary>Battle id.</summary>
        public int Id { get; }

        /// <summary>Where.</summary>
        public CountyId County { get; }

        /// <summary>Current phase.</summary>
        public BattlePhase Phase { get; }

        /// <summary>Last day of the phase (a player who has not chosen by then plays no card; «auto» lets the AI choose).</summary>
        public GameDate PhaseEnds { get; }

        /// <summary>The viewer attacks.</summary>
        public bool Attacker { get; }

        /// <summary>A card was already played in this phase.</summary>
        public bool Played { get; }
    }

    /// <summary>Read-only lists of the attack stream for the views: alerts, burnt counties, offers, battles, hands.</summary>
    public static class WarThreats
    {
        /// <summary>
        /// Raids threatening the realm of <paramref name="ruler"/>, worst stage first (ties: army id). A rumour hides the
        /// raid's place and rounds its men to hundreds.
        /// </summary>
        public static List<AlertView> Alerts(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var list = new List<AlertView>();
            List<RaidRow> raids = world.Wars.Ext.Raids;
            for (int i = 0; i < raids.Count; i++)
            {
                RaidRow r = raids[i];
                if (r.Stage == AlertStage.None || !world.Armies.Contains(r.Army) || AttackQueries.Victim(world, r) != ruler)
                {
                    continue;
                }

                ArmyRow a = world.Armies.Get(r.Army);
                bool rumor = r.Stage == AlertStage.Rumor;
                int men = rumor ? Math.Max(100, ((a.Men + 50) / 100) * 100) : a.Men;
                RaidIntent intent = r.Stage == AlertStage.Pillaging ? r.Intent : RaidIntent.Plunder;
                list.Add(new AlertView(r.Army, r.Raider, rumor ? CountyId.None : a.Location, r.Target, r.Stage, men, intent));
            }

            list.Sort((x, y) => x.Stage != y.Stage ? y.Stage.CompareTo(x.Stage) : x.Army.Packed.CompareTo(y.Army.Packed));
            return list;
        }

        /// <summary>Burnt counties for the map layer, by county id.</summary>
        public static List<BurntView> Burnt(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var list = new List<BurntView>();
            List<BurntRow> rows = world.Wars.Ext.Attack.Burnt;
            for (int i = 0; i < rows.Count; i++)
            {
                BurntRow b = rows[i];
                if (b.Until < world.Date)
                {
                    continue;
                }

                list.Add(new BurntView(b.County, b.Raider, b.Since, b.Until, world.Date < b.StallUntil, b.Development));
            }

            list.Sort((x, y) => x.County.Packed != y.County.Packed ? x.County.Packed.CompareTo(y.County.Packed) : x.Since.Days.CompareTo(y.Since.Days));
            return list;
        }

        /// <summary>Offers waiting for an answer of <paramref name="to"/> (command 38), oldest expiry first.</summary>
        public static List<PeaceOfferRow> Offers(World world, CharacterId to)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var list = new List<PeaceOfferRow>();
            List<PeaceOfferRow> rows = world.Wars.Ext.Attack.Offers;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].To == to && rows[i].Expires >= world.Date)
                {
                    list.Add(rows[i]);
                }
            }

            list.Sort((x, y) => x.Expires.Days != y.Expires.Days ? x.Expires.Days.CompareTo(y.Expires.Days) : x.From.Packed.CompareTo(y.From.Packed));
            return list;
        }

        /// <summary>Battles by phases in which <paramref name="who"/> fights, by id.</summary>
        public static List<PendingBattleView> Battles(World world, CharacterId who)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var list = new List<PendingBattleView>();
            List<PhasedBattleRow> rows = world.Wars.Ext.Attack.Battles;
            for (int i = 0; i < rows.Count; i++)
            {
                PhasedBattleRow b = rows[i];
                WarSide side = WarExt.BattleSideOf(world, b.Id, who);
                if (side == WarSide.None)
                {
                    continue;
                }

                bool attacker = side == WarSide.Attacker;
                list.Add(new PendingBattleView(b.Id, b.County, b.Phase, b.PhaseEnds, attacker, b.Dice.Decided));
            }

            list.Sort((x, y) => x.Id.CompareTo(y.Id));
            return list;
        }

        /// <summary>A chance in whole percent (rounded); −1 for a negative (unknown) chance.</summary>
        public static int Percent(Fx p) => p < Fx.Zero ? -1 : (p * 100).RoundToInt();

        /// <summary>The hand of <paramref name="who"/> in the current phase of a battle, in catalogue order; empty when not fighting.</summary>
        public static List<CardView> Hand(World world, BalanceTables balance, int battleId, CharacterId who)
        {
            WarRules rules = WarForecasts.Rules(world, balance);
            var list = new List<CardView>();
            int i = world.Wars.Ext.Attack.BattleIndex(battleId);
            WarSide side = WarExt.BattleSideOf(world, battleId, who);
            if (i < 0 || side == WarSide.None)
            {
                return list;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            bool attacker = side == WarSide.Attacker;
            int phase = b.Dice.Round;
            if (phase > 2)
            {
                return list;
            }

            WarExt ext = WarExt.Of(world, balance, rules);
            Span<int> hand = stackalloc int[8];
            int n = ext.Hand(world, battleId, phase, attacker, hand);
            for (int k = 0; k < n; k++)
            {
                BattleCardDef c = rules.Attacks.Cards[hand[k]];
                list.Add(new CardView(hand[k], c.Id, c.NameRu, c.HintRu, Percent(ext.CardPreview(world, battleId, attacker, (sbyte)hand[k]))));
            }

            return list;
        }
    }
}
