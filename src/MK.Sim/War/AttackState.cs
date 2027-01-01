using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.War
{
    /// <summary>Stage of the alert ladder (16 §2.6.1) of a threat to a realm.</summary>
    public enum AlertStage : byte
    {
        /// <summary>Not seen.</summary>
        None = 0,

        /// <summary>«Слух» (yellow): within the rumour steps and approaching.</summary>
        Rumor = 1,

        /// <summary>«Замечены» (orange): within one step or landed; АП13.</summary>
        Spotted = 2,

        /// <summary>«Грабят» / «Осада» (red).</summary>
        Pillaging = 3,
    }

    /// <summary>A county burnt by a raid (16 §2.2.4, map «гарь» and «пепелище»; works stall until <see cref="StallUntil"/>).</summary>
    public readonly struct BurntRow
    {
        /// <summary>Creates a record.</summary>
        public BurntRow(CountyId county, CharacterId raider, GameDate since, GameDate until, GameDate stallUntil, int development)
        {
            County = county;
            Raider = raider;
            Since = since;
            Until = until;
            StallUntil = stallUntil;
            Development = development;
        }

        /// <summary>The county.</summary>
        public CountyId County { get; }

        /// <summary>Who burnt it.</summary>
        public CharacterId Raider { get; }

        /// <summary>Day the pillage ended.</summary>
        public GameDate Since { get; }

        /// <summary>Last day of the «пепелище» (the record is dropped then).</summary>
        public GameDate Until { get; }

        /// <summary>Works of the county stall until this day (read by the construction stream, 16 §1.6.4).</summary>
        public GameDate StallUntil { get; }

        /// <summary>Development lost.</summary>
        public int Development { get; }
    }

    /// <summary>A local levy «фирд края» raised without a war (16 §2.2.5, command 37).</summary>
    public readonly struct LocalLevyRow
    {
        /// <summary>Creates a record.</summary>
        public LocalLevyRow(ArmyId army, CharacterId owner, CountyId county, GameDate until)
        {
            Army = army;
            Owner = owner;
            County = county;
            Until = until;
        }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>The ruler.</summary>
        public CharacterId Owner { get; }

        /// <summary>County it was raised for.</summary>
        public CountyId County { get; }

        /// <summary>End of the term.</summary>
        public GameDate Until { get; }
    }

    /// <summary>«Поднять фирд края» against a band in numbers (23 §2.8), for the window of a raid.</summary>
    public readonly struct LocalLevyQuote
    {
        /// <summary>Creates a quote.</summary>
        public LocalLevyQuote(CountyId county, int men, int firstDays, int harmDays, int menBeforeHarm, int raidMen, bool best)
        {
            County = county;
            Men = men;
            FirstDays = firstDays;
            HarmDays = harmDays;
            MenBeforeHarm = menBeforeHarm;
            RaidMen = raidMen;
            Best = best;
        }

        /// <summary>The county the band heads for (or pillages) — where the levy is raised.</summary>
        public CountyId County { get; }

        /// <summary>Men of the whole levy raised today: the county and its neighbours, from what the shires have at home.</summary>
        public int Men { get; }

        /// <summary>Days until the first card stands and the levy is free.</summary>
        public int FirstDays { get; }

        /// <summary>Days until the band is at the county: 0 — it is there already, −1 — it will do no harm here.</summary>
        public int HarmDays { get; }

        /// <summary>Men of the levy that stand before the band comes.</summary>
        public int MenBeforeHarm { get; }

        /// <summary>Men of the band.</summary>
        public int RaidMen { get; }

        /// <summary>
        /// The levy is the best answer (<c>local_levy.offer_min_ratio</c>): the command is allowed and at least that share of
        /// the men of the band stands before the harm.
        /// </summary>
        public bool Best { get; }
    }

    /// <summary>A shire resting after «Стража края» (19 §10.6): no new guard there until <see cref="Until"/>.</summary>
    public readonly struct GuardRestRow
    {
        /// <summary>Creates a record.</summary>
        public GuardRestRow(CountyId county, CharacterId owner, GameDate until)
        {
            County = county;
            Owner = owner;
            Until = until;
        }

        /// <summary>The county.</summary>
        public CountyId County { get; }

        /// <summary>The ruler.</summary>
        public CharacterId Owner { get; }

        /// <summary>End of the rest.</summary>
        public GameDate Until { get; }
    }

    /// <summary>Kind of an offer of the AI to a player (АП8).</summary>
    public enum OfferKind : byte
    {
        /// <summary>A peace offer in a war (<see cref="PeaceOfferRow.Peace"/>).</summary>
        Peace = 1,

        /// <summary>«Войско просит серебра»: a raider asks for the danegeld.</summary>
        Danegeld = 2,
    }

    /// <summary>A pending offer of an AI ruler to a player, answered by <c>RespondPeace</c> (38).</summary>
    public readonly struct PeaceOfferRow
    {
        /// <summary>Creates a record.</summary>
        public PeaceOfferRow(OfferKind kind, WarId war, CharacterId from, CharacterId to, PeaceKind peace, Fx price, GameDate expires)
        {
            Kind = kind;
            War = war;
            From = from;
            To = to;
            Peace = peace;
            Price = price;
            Expires = expires;
        }

        /// <summary>Kind.</summary>
        public OfferKind Kind { get; }

        /// <summary>War (peace offers).</summary>
        public WarId War { get; }

        /// <summary>The AI author.</summary>
        public CharacterId From { get; }

        /// <summary>The player.</summary>
        public CharacterId To { get; }

        /// <summary>Kind of peace offered (as seen from the author).</summary>
        public PeaceKind Peace { get; }

        /// <summary>Price for the player (danegeld or buy-peace), 0 otherwise.</summary>
        public Fx Price { get; }

        /// <summary>Last day to answer.</summary>
        public GameDate Expires { get; }
    }

    /// <summary>Phase of a phased battle (16 §2.7).</summary>
    public enum BattlePhase : byte
    {
        /// <summary>«Сшибка».</summary>
        Clash = 0,

        /// <summary>«Сеча».</summary>
        Melee = 1,

        /// <summary>«Преследование».</summary>
        Pursuit = 2,
    }

    /// <summary>
    /// A battle on the table (22 §4, §11.1): its place and days, the state of the line and the Наказ of the player for the
    /// round to be played. The state of the line is a class: whoever reads a row must not change <see cref="Line"/> (a view
    /// or a forecast works on <see cref="LineState.Clone"/>).
    /// </summary>
    public struct PhasedBattleRow
    {
        /// <summary>The value of <see cref="Master"/> when no player fights in the battle.</summary>
        public const byte NoMaster = 255;

        /// <summary>Battle id (sequence, journal value of the battle commands).</summary>
        public int Id;

        /// <summary>War of the battle; none for a raid interception.</summary>
        public WarId War;

        /// <summary>Raid army of an interception without war.</summary>
        public ArmyId RaidArmy;

        /// <summary>County.</summary>
        public CountyId County;

        /// <summary>Side that attacks in the battle (arrived last); for a raid battle the raiders are the attacker side.</summary>
        public WarSide AttackerSide;

        /// <summary>Day the battle began.</summary>
        public GameDate Started;

        /// <summary>The round to be played as a phase of the map (<c>min(2, Line.Round)</c>).</summary>
        public BattlePhase Phase;

        /// <summary>Day the current round is played.</summary>
        public GameDate PhaseEnds;

        /// <summary>Days of «Сеча» by the forecast at the start (0 for a Стычка).</summary>
        public int MeleeDays;

        /// <summary>Win chance of the attacker before the first round (the forecast at the start).</summary>
        public Fx P0;

        /// <summary>The state of the line (hashed whole).</summary>
        public LineState Line;

        /// <summary>
        /// The battle as it was built on its first day: the people, the kinds of the cards, the lines of the Дух. Not hashed:
        /// what decides anything is in <see cref="Line"/>; the rest is read from here when the battle ends.
        /// </summary>
        public LineSetup Setup;

        /// <summary>Day number of the last round.</summary>
        public int EndDay;

        /// <summary>The attacker crossed a river into the battle.</summary>
        public bool River;

        /// <summary>The lines are set and the hands dealt: the battle waits for Наказы, not for <c>battle_deploy</c>.</summary>
        public bool Deployed;

        /// <summary>The battle step of the player, frozen when the battle began (22 §8.2).</summary>
        public byte Step;

        /// <summary>The side of the player: 0 the attacker, 1 the defender, <see cref="NoMaster"/> nobody.</summary>
        public byte Master;

        /// <summary>The player gave a Наказ for the round to be played (otherwise his commander chooses on the day).</summary>
        public bool Given;

        /// <summary>That Наказ (meaningful only with <see cref="Given"/>).</summary>
        public LineOrder Order;

        /// <summary>True while the battle waits for the line of the player.</summary>
        public readonly bool AwaitsDeploy => !Deployed && !Line.Decided;

        /// <summary>Appends the row to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Id);
            hash.Append(War.Packed);
            hash.Append(RaidArmy.Packed);
            hash.Append(County.Packed);
            hash.Append((byte)AttackerSide);
            hash.Append(Started);
            hash.Append((byte)Phase);
            hash.Append(PhaseEnds);
            hash.Append(MeleeDays);
            hash.Append(P0);
            Line.AppendTo(hash);
            hash.Append(EndDay);
            hash.Append(River);
            hash.Append(Deployed);
            hash.Append(Step);
            hash.Append(Master);
            hash.Append(Given);
            hash.Append((byte)Order.Kind);
            hash.Append(Order.Col);
            hash.Append(Order.Unit);
            hash.Append(Order.Card);
        }
    }

    /// <summary>An army locked in a phased battle.</summary>
    public readonly struct BattleArmyRow
    {
        /// <summary>Creates a record.</summary>
        public BattleArmyRow(int battle, ArmyId army, WarSide side)
        {
            Battle = battle;
            Army = army;
            Side = side;
        }

        /// <summary>Battle id.</summary>
        public int Battle { get; }

        /// <summary>The army.</summary>
        public ArmyId Army { get; }

        /// <summary>Side in the battle (attacker = the side that attacks in it).</summary>
        public WarSide Side { get; }
    }

    /// <summary>A river blocked by an army (16 §2.2.3, command 39).</summary>
    public readonly struct RiverBlockRow
    {
        /// <summary>Creates a record.</summary>
        public RiverBlockRow(ArmyId army, CountyId county)
        {
            Army = army;
            County = county;
        }

        /// <summary>The blocking army.</summary>
        public ArmyId Army { get; }

        /// <summary>County where the river is closed.</summary>
        public CountyId County { get; }
    }

    /// <summary>The Great Army (16 §2.8): its leader, main army and campaign.</summary>
    public struct HostRow
    {
        /// <summary>Leader (none: the host is not formed or is gone).</summary>
        public CharacterId Leader;

        /// <summary>Main army.</summary>
        public ArmyId Army;

        /// <summary>Realm leader attacked (none between campaigns).</summary>
        public CharacterId Target;

        /// <summary>Camp county of the campaign or of the winter.</summary>
        public CountyId Camp;

        /// <summary>War of the campaign.</summary>
        public WarId War;

        /// <summary>Formed (the army was created once).</summary>
        public bool Formed;

        /// <summary>Forage parties sent in the current campaign.</summary>
        public int Forages;

        /// <summary>Steps of the schedule of leaders applied (19 §4.6, <c>great_host.leaders</c>).</summary>
        public int Step;

        /// <summary>
        /// The host does not march before this day (23 §6.3 п. 1): it stands in its camp from the declaration of its war, gives
        /// no order and sends no foragers; it may be attacked there. The default date — no wait.
        /// </summary>
        public GameDate MarchOn;

        /// <summary>
        /// The day a routed host is back (23 §6.3 п. 2), with <c>great_host.return_share</c> of the men of its cards; until
        /// then it is not on the map. The default date — it is not resting. Kept when the leader changes.
        /// </summary>
        public GameDate ReturnsOn;

        /// <summary>
        /// Steps of the schedule whose cards have already joined the host (23 §6.3 п. 3): a step below this number brings no
        /// cards again. Kept when the host is formed anew and when the leader changes.
        /// </summary>
        public int CardStep;

        /// <summary>Appends the row to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Leader.Packed);
            hash.Append(Army.Packed);
            hash.Append(Target.Packed);
            hash.Append(Camp.Packed);
            hash.Append(War.Packed);
            hash.Append(Formed);
            hash.Append(Forages);
            hash.Append(Step);
            hash.Append(MarchOn);
            hash.Append(ReturnsOn);
            hash.Append(CardStep);
        }
    }

    /// <summary>
    /// Hashed state of the attacks of 16 §2 (play/sim-attacks), part of <see cref="WarExtState"/> (tag 12, appended last):
    /// burnt counties, local levies, offers to players, phased battles, auto-battle settings, river blocks, the Great Army,
    /// bought peaces and «присмотренные» counties. Lists keep insertion order (deterministic).
    /// </summary>
    public sealed class AttackState
    {
        /// <summary>Burnt counties.</summary>
        public List<BurntRow> Burnt { get; } = new List<BurntRow>();

        /// <summary>Local levies in the field.</summary>
        public List<LocalLevyRow> LocalLevies { get; } = new List<LocalLevyRow>();

        /// <summary>Shires resting after «Стража края» (19 §10.6, command 37 in peace), in insertion order.</summary>
        public List<GuardRestRow> GuardRests { get; } = new List<GuardRestRow>();

        /// <summary>Pending offers to players.</summary>
        public List<PeaceOfferRow> Offers { get; } = new List<PeaceOfferRow>();

        /// <summary>Cooldowns of AI offers (From = AI, To = player, Until).</summary>
        public List<OpinionMod> OfferCooldowns { get; } = new List<OpinionMod>();

        /// <summary>Phased battles in progress.</summary>
        public List<PhasedBattleRow> Battles { get; } = new List<PhasedBattleRow>();

        /// <summary>Armies of the phased battles.</summary>
        public List<BattleArmyRow> BattleArmies { get; } = new List<BattleArmyRow>();

        /// <summary>Next battle id.</summary>
        public int NextBattleId { get; set; } = 1;

        /// <summary>Players with «Всегда автобой» (SetAutoBattle 41).</summary>
        public List<CharacterId> AutoBattle { get; } = new List<CharacterId>();

        /// <summary>Players with «Карты в бою: все мои» (SetCardBattles 62); others not in <see cref="AutoBattle"/> have «Крупные».</summary>
        public List<CharacterId> CardAll { get; } = new List<CharacterId>();

        /// <summary>River blocks.</summary>
        public List<RiverBlockRow> Blocks { get; } = new List<RiverBlockRow>();

        /// <summary>The Great Army.</summary>
        public HostRow Host;

        /// <summary>Peaces bought from a host or a raider («Мир с войском»): payer, host leader, memory end.</summary>
        public List<DanegeldRecord> BoughtPeace { get; } = new List<DanegeldRecord>();

        /// <summary>Counties «присмотрены» by settlers (From = raider, Value = county slot, Until).</summary>
        public List<OpinionMod> Eyed { get; } = new List<OpinionMod>();

        /// <summary>The value of <see cref="BattleStep"/> of a game that has not chosen a step (the rules give the start one).</summary>
        public const byte NoBattleStep = 255;

        /// <summary>
        /// The battle step of the player, 0…4 (22 §8.2, command 71; hashed): which rules of the table are open. It belongs to
        /// the game, not to a ruler, so it outlives a succession.
        /// </summary>
        public byte BattleStep { get; set; } = NoBattleStep;

        /// <summary>The step a battle that begins now is played at.</summary>
        public int StepOf(LineRules rules)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return BattleStep == NoBattleStep ? rules.StartStep : Math.Min(BattleStep, (byte)rules.FullStep);
        }

        /// <summary>True when nothing is recorded.</summary>
        public bool IsEmpty => BattleStep == NoBattleStep && Burnt.Count == 0 && LocalLevies.Count == 0 && Offers.Count == 0 && OfferCooldowns.Count == 0 && Battles.Count == 0
            && BattleArmies.Count == 0 && AutoBattle.Count == 0 && CardAll.Count == 0 && Blocks.Count == 0 && !Host.Formed && BoughtPeace.Count == 0 && Eyed.Count == 0 && GuardRests.Count == 0;

        /// <summary>True when the army is a local levy.</summary>
        public bool IsLocalLevy(ArmyId army)
        {
            for (int i = 0; i < LocalLevies.Count; i++)
            {
                if (LocalLevies[i].Army == army)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Battle id of an army locked in a phased battle; 0 when free.</summary>
        public int BattleOf(ArmyId army)
        {
            for (int i = 0; i < BattleArmies.Count; i++)
            {
                if (BattleArmies[i].Army == army)
                {
                    return BattleArmies[i].Battle;
                }
            }

            return 0;
        }

        /// <summary>Index of the phased battle with id <paramref name="id"/>; −1 when absent.</summary>
        public int BattleIndex(int id)
        {
            for (int i = 0; i < Battles.Count; i++)
            {
                if (Battles[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>True when the player fights with «Всегда автобой».</summary>
        public bool IsAuto(CharacterId player) => AutoBattle.Contains(player);

        /// <summary>«Карты в бою» of a player (19 §5.1): <c>never</c>, <c>all</c> or <c>big</c> (the default).</summary>
        public string CardMode(CharacterId player) => AutoBattle.Contains(player) ? "never" : CardAll.Contains(player) ? "all" : "big";

        /// <summary>Sets «Карты в бою» (command 62; 41 maps on → never, off → all).</summary>
        public void SetCardMode(CharacterId player, string mode)
        {
            AutoBattle.Remove(player);
            CardAll.Remove(player);
            if (mode == "never")
            {
                AutoBattle.Add(player);
            }
            else if (mode == "all")
            {
                CardAll.Add(player);
            }
        }

        /// <summary>Appends the state to a hash.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(Burnt.Count);
            for (int i = 0; i < Burnt.Count; i++)
            {
                hash.Append(Burnt[i].County.Packed);
                hash.Append(Burnt[i].Raider.Packed);
                hash.Append(Burnt[i].Since);
                hash.Append(Burnt[i].Until);
                hash.Append(Burnt[i].StallUntil);
                hash.Append(Burnt[i].Development);
            }

            hash.Append(LocalLevies.Count);
            for (int i = 0; i < LocalLevies.Count; i++)
            {
                hash.Append(LocalLevies[i].Army.Packed);
                hash.Append(LocalLevies[i].Owner.Packed);
                hash.Append(LocalLevies[i].County.Packed);
                hash.Append(LocalLevies[i].Until);
            }

            hash.Append(Offers.Count);
            for (int i = 0; i < Offers.Count; i++)
            {
                hash.Append((byte)Offers[i].Kind);
                hash.Append(Offers[i].War.Packed);
                hash.Append(Offers[i].From.Packed);
                hash.Append(Offers[i].To.Packed);
                hash.Append((byte)Offers[i].Peace);
                hash.Append(Offers[i].Price);
                hash.Append(Offers[i].Expires);
            }

            AppendMods(hash, OfferCooldowns);
            hash.Append(Battles.Count);
            for (int i = 0; i < Battles.Count; i++)
            {
                Battles[i].AppendTo(hash);
            }

            hash.Append(BattleArmies.Count);
            for (int i = 0; i < BattleArmies.Count; i++)
            {
                hash.Append(BattleArmies[i].Battle);
                hash.Append(BattleArmies[i].Army.Packed);
                hash.Append((byte)BattleArmies[i].Side);
            }

            hash.Append(NextBattleId);
            hash.Append(AutoBattle.Count);
            for (int i = 0; i < AutoBattle.Count; i++)
            {
                hash.Append(AutoBattle[i].Packed);
            }

            hash.Append(CardAll.Count);
            for (int i = 0; i < CardAll.Count; i++)
            {
                hash.Append(CardAll[i].Packed);
            }

            hash.Append(Blocks.Count);
            for (int i = 0; i < Blocks.Count; i++)
            {
                hash.Append(Blocks[i].Army.Packed);
                hash.Append(Blocks[i].County.Packed);
            }

            Host.AppendTo(hash);
            hash.Append(BoughtPeace.Count);
            for (int i = 0; i < BoughtPeace.Count; i++)
            {
                hash.Append(BoughtPeace[i].Payer.Packed);
                hash.Append(BoughtPeace[i].Raider.Packed);
                hash.Append(BoughtPeace[i].Until);
            }

            AppendMods(hash, Eyed);
            hash.Append(GuardRests.Count);
            for (int i = 0; i < GuardRests.Count; i++)
            {
                hash.Append(GuardRests[i].County.Packed);
                hash.Append(GuardRests[i].Owner.Packed);
                hash.Append(GuardRests[i].Until);
            }

            hash.Append(BattleStep);
        }

        private static void AppendMods(XxHash64 hash, List<OpinionMod> list)
        {
            hash.Append(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                hash.Append(list[i].From.Packed);
                hash.Append(list[i].To.Packed);
                hash.Append(list[i].Value);
                hash.Append(list[i].Until);
            }
        }
    }
}
