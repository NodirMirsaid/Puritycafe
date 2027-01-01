using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// 19 §10.6, §14 «WarCommandTests» (part 1): commands 43 and 58–61 — successes and refusals — and <c>move_army</c> while the
/// army musters; command 62 «Бои на столе» and the old journal lines of 40/41 (part 2).
/// </summary>
public class WarCommandTests
{
    private static WarRules R => WarWorld.Rules;

    private static BalanceTables B => TestPaths.Balance;

    private static Simulation Sim(out World w)
    {
        LoadedWorld lw = WorldLoaderTests.LoadBi867(867);
        var sim = new Simulation(lw.World, TestPaths.Balance, new LifeSettings(TestPaths.Demography, new LifeOptions(), lw.Life));
        w = sim.World;
        return sim;
    }

    private static CharacterId Ch(World w, string id) => HostLeaderTests.Ch(w, id);

    private static CharacterId Wessex(World w) => WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.winchester")));

    private static ArmyId Court(World w, CharacterId king)
    {
        foreach (ArmyId id in w.Armies)
        {
            if (w.Armies.Get(id).Owner == king && (w.Armies.Get(id).Flags & ArmyFlags.Household) != 0)
            {
                return id;
            }
        }

        return ArmyId.None;
    }

    // A man of the king's court, fit for war, on no army.
    private static CharacterId Courtier(World w, CharacterId king, CharacterId besides)
    {
        foreach (CharacterId id in w.Characters)
        {
            ref CharacterRow c = ref w.Characters.Get(id);
            if (id != king && id != besides && c.IsAlive && !c.IsFemale && (c.Court == king || c.Liege == king)
                && (c.Flags & (CharacterFlags.Prisoner | CharacterFlags.Clergy)) == 0 && WarQueries.IsFitForWar(w, id, R.CommanderMinAge)
                && !Mobilization.IsNoble(w, id) && !MK.Sim.Economy.VassalContracts.IsFree(w, id))
            {
                return id;
            }
        }

        return CharacterId.None;
    }

    private static string? Check(World w, Command c) => c.Validate(w, B);

    private static void Run(World w, Command c)
    {
        Assert.Null(c.Validate(w, B));
        c.Apply(w, B);
    }

    [Fact]
    public void DeckCommands_EncodeDecode_RoundTrip()
    {
        var author = CharacterId.FromPacked((1UL << 32) | 7);
        var army = ArmyId.FromPacked((1UL << 32) | 3);
        var other = ArmyId.FromPacked((1UL << 32) | 4);
        var who = CharacterId.FromPacked((1UL << 32) | 9);
        var date = GameDate.FromYmd(867, 3, 1);
        var commands = new Command[]
        {
            new AssignCommanderCommand(author, army, who) { ExecuteOn = date, Seq = 1 },
            new AssignNobleCommand(author, army, 2, who, 17) { ExecuteOn = date, Seq = 2 },
            new AssignNobleCommand(author, army, 0, CharacterId.None, 0) { ExecuteOn = date, Seq = 3 },
            new MergeArmiesCommand(author, army, other) { ExecuteOn = date, Seq = 4 },
            new SplitArmyCommand(author, army, new[] { 3, 5, 8 }) { ExecuteOn = date, Seq = 5 },
            new MusterHouseholdCommand(author) { ExecuteOn = date, Seq = 6 },
        };
        CommandType[] types = { CommandType.AssignCommander, CommandType.AssignNoble, CommandType.AssignNoble, CommandType.MergeArmies, CommandType.SplitArmy, CommandType.MusterHousehold };
        int[] numbers = { 43, 58, 58, 59, 60, 61 };
        for (int i = 0; i < commands.Length; i++)
        {
            string line = commands[i].Encode();
            Command back = Command.Decode(line);
            Assert.Equal(commands[i].GetType(), back.GetType());
            Assert.Equal(line, back.Encode());
            Assert.Equal(types[i], back.Type);
            Assert.Equal(numbers[i], (int)back.Type);
        }

        var split = (SplitArmyCommand)Command.Decode(commands[4].Encode());
        Assert.Equal(new[] { 3, 5, 8 }, split.Units);
        var noble = (AssignNobleCommand)Command.Decode(commands[1].Encode());
        Assert.Equal(2, noble.Slot);
        Assert.Equal(17, noble.Unit);
        Assert.Equal(who, noble.Character);
    }

    [Fact]
    public void AssignCommander_43_SucceedsAndRefuses()
    {
        Sim(out World w);
        CharacterId king = Wessex(w);
        CharacterId alfred = Ch(w, "ch.alfred");
        ArmyId court = Court(w, king);
        Assert.False(court.IsNone);

        Assert.Equal("the character already commands this army", Check(w, new AssignCommanderCommand(king, court, king)));
        Assert.Equal("character does not exist", Check(w, new AssignCommanderCommand(king, court, CharacterId.None)));
        CharacterId burgred = Ch(w, "ch.burgred");
        Assert.Equal("not of your court or vassals", Check(w, new AssignCommanderCommand(king, court, burgred)));
        Assert.NotNull(Check(w, new AssignCommanderCommand(burgred, court, burgred))); // not his army

        // Alfred leaves the nobles and leads; the king stands with the army no more as commander.
        Run(w, new AssignCommanderCommand(king, court, alfred));
        ArmyRow a = w.Armies.Get(court);
        Assert.Equal(alfred, a.Commander);
        Assert.NotEqual(alfred, a.Noble0);
        Assert.NotEqual(alfred, a.Noble1);
        Assert.NotEqual(alfred, a.Noble2);

        // The army in battle or in retreat is not rearranged.
        ref ArmyRow row = ref w.Armies.Get(court);
        row.State = ArmyState.Retreating;
        Assert.Equal("the army is retreating", Check(w, new AssignCommanderCommand(king, court, king)));
        row.State = ArmyState.Fighting;
        Assert.Equal("the army is in battle", Check(w, new AssignCommanderCommand(king, court, king)));
        row.State = ArmyState.Idle;

        // A man leading another army is refused.
        var other = new ArmyRow { Owner = king, Commander = king, Location = a.Location, Supply = Fx16.One, LevyMen = 50, ArrivedOn = w.Date, ReadyOn = w.Date, BusyUntil = w.Date };
        other.RecountMen();
        ArmyId second = w.Armies.Create(other);
        Assert.Equal("the character commands another army", Check(w, new AssignCommanderCommand(king, court, king)));
        Assert.Equal("the character commands another army", Check(w, new AssignCommanderCommand(king, second, alfred)));

        // A noble of another army is refused too: one man is never in two armies (19 §10.6).
        ref ArmyRow sec = ref w.Armies.Get(second);
        sec.Commander = CharacterId.None;
        CharacterId ethelwulf = Ch(w, "ch.aethelwulf_brk");
        ref ArmyRow crt = ref w.Armies.Get(court);
        crt.Noble2 = ethelwulf;
        Assert.Equal("the character is in another army", Check(w, new AssignCommanderCommand(king, second, ethelwulf)));
    }

    [Fact]
    public void SplitIds_RoundTripEvenWhenRefused()
    {
        // A refused split_army with a negative id is still written to the engine journal and read back (R14).
        Assert.Equal(new[] { -5, 3 }, ArmyDeckCommands.ParseIds(ArmyDeckCommands.Ids(new[] { -5, 3 })));
    }

    [Fact]
    public void AssignNoble_58_SucceedsAndRefuses()
    {
        Sim(out World w);
        CharacterId king = Wessex(w);
        CharacterId alfred = Ch(w, "ch.alfred");
        ArmyId court = Court(w, king);
        int slots = Mobilization.NobleSlots(w, king, court);
        Assert.Equal(R.Catalog.NobleSlotsKing, slots);

        Assert.Equal("no such noble slot", Check(w, new AssignNobleCommand(king, court, slots, alfred, 0)));
        Assert.Equal("no such noble slot", Check(w, new AssignNobleCommand(king, court, -1, alfred, 0)));
        Assert.Equal("the commander is not a noble", Check(w, new AssignNobleCommand(king, court, 1, king, 0)));
        Assert.Equal("no noble to lead the card", Check(w, new AssignNobleCommand(king, court, 1, CharacterId.None, 5)));
        Assert.Equal("not of your court or vassals", Check(w, new AssignNobleCommand(king, court, 1, Ch(w, "ch.burgred"), 0)));
        Assert.Equal("the card is not of this army", Check(w, new AssignNobleCommand(king, court, 1, alfred, 99999)));

        // 20 §9.5: the free vassal serves by consent only.
        CharacterId dungarth = Ch(w, "ch.dungarth");
        Assert.True(MK.Sim.Economy.VassalContracts.IsFree(w, dungarth));
        Assert.Equal("a free vassal does not agree to serve", Check(w, new AssignNobleCommand(king, court, 1, dungarth, 0)));

        CharacterId man = Courtier(w, king, alfred);
        Assert.False(man.IsNone, "no courtier fit for war");
        var idx = new List<int>();
        ArmyUnits.Of(w, court, idx);
        int unit = w.Wars.Units[idx[0]].Id;
        Run(w, new AssignNobleCommand(king, court, 1, man, unit));
        Assert.Equal(man, w.Armies.Get(court).Noble1);
        Assert.Equal(man, w.Wars.Units[idx[0]].Leader);

        // Freeing a slot.
        Run(w, new AssignNobleCommand(king, court, 1, CharacterId.None, 0));
        Assert.True(w.Armies.Get(court).Noble1.IsNone);

        // A noble of another army is refused.
        var other = new ArmyRow { Owner = king, Location = w.Armies.Get(court).Location, Supply = Fx16.One, LevyMen = 50, ArrivedOn = w.Date, ReadyOn = w.Date, BusyUntil = w.Date };
        other.RecountMen();
        other.Noble0 = man;
        ArmyId second = w.Armies.Create(other);
        Assert.Equal("the character is in another army", Check(w, new AssignNobleCommand(king, court, 1, man, 0)));
        Assert.Equal("the character is in another army", Check(w, new AssignNobleCommand(king, second, 1, alfred, 0)));
    }

    [Fact]
    public void SplitAndMerge_59_60_KeepTheMen()
    {
        Sim(out World w);
        CharacterId king = Wessex(w);
        CharacterId mercia = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.tamworth")));
        WarDiplomacy.Declare(w, B, R, king, CasusBelli.Claim, w.Counties.Get(Rivers.Resolve(w, "cty.tamworth")).Title, mercia);
        Mobilization.Raise(w, B, R, king);
        ArmyId main = ArmyId.None;
        foreach (ArmyId id in w.Armies)
        {
            // 23 §10.1: the court stands free beside it; the army of the call is the one in muster with the most cards.
            if (w.Armies.Get(id).Owner == king && w.Armies.Get(id).Location == Rivers.Resolve(w, "cty.winchester") && w.Armies.Get(id).State == ArmyState.Mustering
                && (main.IsNone || ArmyUnits.Count(w, id) > ArmyUnits.Count(w, main)))
            {
                main = id;
            }
        }

        Assert.False(main.IsNone);
        var idx = new List<int>();
        ArmyUnits.Of(w, main, idx);
        Assert.True(idx.Count >= 2, "cards: " + idx.Count);
        int men = w.Armies.Get(main).Men + ArmyUnits.PendingMen(w, main, -1);
        int a = w.Wars.Units[idx[0]].Id;
        int b = w.Wars.Units[idx[1]].Id;

        Assert.Equal("no cards chosen", Check(w, new SplitArmyCommand(king, main, Array.Empty<int>())));
        Assert.Equal("the card is not of this army", Check(w, new SplitArmyCommand(king, main, new[] { 99999 })));
        Assert.Equal("a card is chosen twice", Check(w, new SplitArmyCommand(king, main, new[] { a, a })));
        var all = new int[idx.Count];
        for (int i = 0; i < idx.Count; i++)
        {
            all[i] = w.Wars.Units[idx[i]].Id;
        }

        Assert.Equal("at least one card stays", Check(w, new SplitArmyCommand(king, main, all)));

        int armies = w.Armies.Count;
        Run(w, new SplitArmyCommand(king, main, new[] { b }));
        Assert.Equal(armies + 1, w.Armies.Count);
        ArmyId part = w.Wars.Units[ArmyUnits.IndexOfId(w, b)].Army;
        Assert.NotEqual(main, part);
        int after = w.Armies.Get(main).Men + ArmyUnits.PendingMen(w, main, -1) + w.Armies.Get(part).Men + ArmyUnits.PendingMen(w, part, -1);
        Assert.Equal(men, after);

        Assert.Equal("the same army", Check(w, new MergeArmiesCommand(king, main, main)));
        ref ArmyRow p = ref w.Armies.Get(part);
        CountyId home = p.Location;
        p.Location = Rivers.Resolve(w, "cty.reading");
        Assert.Equal("the armies are not in one county", Check(w, new MergeArmiesCommand(king, main, part)));
        p.Location = home;
        Assert.NotNull(Check(w, new MergeArmiesCommand(mercia, main, part)));

        Run(w, new MergeArmiesCommand(king, main, part));
        Assert.False(w.Armies.Contains(part));
        Assert.Equal(men, w.Armies.Get(main).Men + ArmyUnits.PendingMen(w, main, -1));
        Assert.Equal(main, w.Wars.Units[ArmyUnits.IndexOfId(w, b)].Army);
    }

    [Fact]
    public void MusterHousehold_61_SucceedsAndRefuses()
    {
        Sim(out World w);
        CharacterId king = Wessex(w);
        ArmyId court = Court(w, king);
        Assert.Equal("the household is already in the field", Check(w, new MusterHouseholdCommand(king)));
        Mobilization.Disband(w, court);
        Assert.True(Court(w, king).IsNone);

        Run(w, new MusterHouseholdCommand(king));
        ArmyId again = Court(w, king);
        Assert.False(again.IsNone);
        Assert.Equal(king, w.Armies.Get(again).Commander);
        Assert.Equal(Rivers.Resolve(w, "cty.winchester"), w.Armies.Get(again).Location);
        Assert.Equal("the household is already in the field", Check(w, new MusterHouseholdCommand(king)));
        Assert.NotNull(Check(w, new MusterHouseholdCommand(CharacterId.None)));
    }

    [Fact]
    public void MoveArmy_WhileMustering_IsAccepted_AndTheCourtStaysHomeInPeace()
    {
        Sim(out World w);
        CharacterId king = Wessex(w);
        ArmyId court = Court(w, king);

        // In peace the household moves on its own land only.
        Assert.Null(Check(w, new MoveArmyCommand(king, court, ArmyOrder.Move, Rivers.Resolve(w, "cty.reading"), ArmyId.None)));
        Assert.Equal("in peace the household stays on its own land", Check(w, new MoveArmyCommand(king, court, ArmyOrder.Move, Rivers.Resolve(w, "cty.tamworth"), ArmyId.None)));

        CharacterId mercia = WarQueries.TopLiege(w, WarQueries.CountyHolder(w, Rivers.Resolve(w, "cty.tamworth")));
        WarDiplomacy.Declare(w, B, R, king, CasusBelli.Claim, w.Counties.Get(Rivers.Resolve(w, "cty.tamworth")).Title, mercia);
        Mobilization.Raise(w, B, R, king);
        foreach (ArmyId id in w.Armies)
        {
            ArmyRow a = w.Armies.Get(id);
            if (a.Owner != king || a.State != ArmyState.Mustering)
            {
                continue;
            }

            var move = new MoveArmyCommand(king, id, ArmyOrder.Move, Rivers.Resolve(w, "cty.reading"), ArmyId.None);
            Assert.Null(Check(w, move));
            move.Apply(w, B);
            Assert.Equal(ArmyState.Mustering, w.Armies.Get(id).State); // the order waits for 30 % of the men
            Assert.Equal(ArmyOrder.Move, w.Armies.Get(id).Order);
            return;
        }

        Assert.Fail("no mustering army after the raise");
    }

    [Fact]
    public void CardBattles62_AndOld40_41_EncodeDecode_AndApply()
    {
        var author = CharacterId.FromPacked((1UL << 32) | 7);
        var date = GameDate.FromYmd(870, 1, 1);
        foreach (string mode in new[] { "big", "all", "never" })
        {
            var c = new SetCardBattlesCommand(author, mode) { ExecuteOn = date, Seq = 1 };
            Command back = Command.Decode(c.Encode());
            Assert.Equal(CommandType.SetCardBattles, back.Type);
            Assert.Equal(62, (int)back.Type);
            Assert.Equal(mode, ((SetCardBattlesCommand)back).Mode);
            Assert.Equal(c.Encode(), back.Encode());
        }

        foreach (bool on in new[] { true, false })
        {
            var old = new SetAutoBattleCommand(author, on) { ExecuteOn = date, Seq = 2 };
            var back = (SetAutoBattleCommand)Command.Decode(old.Encode());
            Assert.Equal(41, (int)back.Type);
            Assert.Equal(on, back.On);
        }

        var card = new BattleCardCommand(author, 17, 1, "shield_wall") { ExecuteOn = date, Seq = 3 };
        Command cardBack = Command.Decode(card.Encode());
        Assert.Equal(40, (int)cardBack.Type);
        Assert.Equal(card.Encode(), cardBack.Encode());

        // Apply: 62 sets the mode, the old 41 maps on → «Никогда», off → «Все мои»; an unknown mode is refused.
        Simulation sim = Sim(out World w);
        CharacterId me = FindPlayerCandidate(w);
        Assert.False(me.IsNone);
        Assert.Equal("big", w.Wars.Ext.Attack.CardMode(me));
        Assert.NotNull(new SetCardBattlesCommand(me, "sometimes").Validate(w, B));
        var all = new SetCardBattlesCommand(me, "all");
        Assert.Null(all.Validate(w, B));
        all.Apply(w, B);
        Assert.Equal("all", w.Wars.Ext.Attack.CardMode(me));
        new SetAutoBattleCommand(me, true).Apply(w, B);
        Assert.Equal("never", w.Wars.Ext.Attack.CardMode(me));
        new SetAutoBattleCommand(me, false).Apply(w, B);
        Assert.Equal("all", w.Wars.Ext.Attack.CardMode(me));
        new SetCardBattlesCommand(me, "big").Apply(w, B);
        Assert.Equal("big", w.Wars.Ext.Attack.CardMode(me));
        Assert.NotNull(sim);
    }

    private static CharacterId FindPlayerCandidate(World w)
    {
        foreach (CharacterId c in w.Characters)
        {
            if ((w.Characters.Get(c).Flags & CharacterFlags.Ruler) != 0)
            {
                return c;
            }
        }

        return CharacterId.None;
    }
}
