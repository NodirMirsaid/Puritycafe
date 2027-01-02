using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Tests;

public class WorldHashTests
{
    [Fact]
    public void SameConstruction_SameHash()
    {
        Assert.Equal(WorldFixture.Build().World.ComputeHash(), WorldFixture.Build().World.ComputeHash());
    }

    [Fact]
    public void HashIsPure()
    {
        var (w, _) = WorldFixture.Build();
        Assert.Equal(w.ComputeHash(), w.ComputeHash());
    }

    [Fact]
    public void EmptyWorld_GoldenHash()
    {
        // Pinned: a change here means the hash layout changed; bump World.HashLayoutVersion and update.
        var w = new World(0, GameDate.FromYmd(867, 1, 1));
        Assert.Equal(EmptyGolden, w.ComputeHash());
    }

    [Fact]
    public void FixtureWorld_GoldenHash()
    {
        Assert.Equal(FixtureGolden, WorldFixture.Build().World.ComputeHash());
    }

    // Layout v2 (Sprint 2): ruler side table, CountyRow.DevelopmentProgress, HoldingRow buildings.
    // Layout v3 (Sprint 3, economy v1): CountyRow.Tenure/Region; RulerRow Md12, debt stage, defaults, construction queue.
    // Layout v4 (Sprint 3 integration): v3 economy + DYN-01 name table (tag 9) and pregnancies (tag 10).
    // Layout v5 (Sprint 4 WIP / war-core branch): branch-local, never on the main line together.
    // Layout v6 (Sprint 4, econ-sinks): Great works table (tag 11), RulerRow.LastFeastOn.
    //   (The war-ext branch also called its layout v6: ArmyRow march/composition, RulerRow war losses, WarState + WarExtState.)
    // Layout v7 (integ/war): v6 Sprint 4 + war state: ArmyRow march/composition fields, RulerRow war losses,
    //   WarState with WarExtState (tag 12, after the Great works).
    //   Golden change (integ/war): EmptyWorld 13755000799064106142 (Sprint 4 v6) / 3056881276736394307 (war-ext v6)
    //   -> 12357851602046464988; FixtureWorld 6397484398412946576 / 5962562235998783119 -> 10154216457016725826.
    // Layout v8 (play/sim-life): the «Вести» state, reigns and county modifiers (tag 15) after the wars (tag 12):
    //   EmptyWorld -> 11738359812756283939; FixtureWorld -> 11395812186118878989.
    //   Scenario goldens: synthetic final 0x184270538992EA6B -> 0x310C56E762E5AB0B; bi-867 seed 42 day 0
    //   0x4A3BA846BCCA4332 -> 0x8A2590B503A16D14, final 0x4255FB53947AD1E3 -> 0x57EF046A37A198F0 (docs/dev/integ-war.md).
    // Layout v8 (play/sim-build): Works state (tag 13, after the war state): construction projects with deposit and
    //   stall, plans, innovations by culture, the site catalogue link (HoldingRow.Site, BurhHides), county and realm
    //   automation flags, the light council seats on RulerRow; the old RulerRow construction queue is gone.
    //   Golden change: EmptyWorld 12357851602046464988 -> 2721952334586905962; FixtureWorld 10154216457016725826
    //   -> 84582011308840462. Scenario goldens: synthetic final 0x310C56E762E5AB0B -> 0x8B113E699F2F6288; bi-867 seed 42
    //   day 0 0x8A2590B503A16D14 -> 0x5B4FF8C86DD55DD3, final 0x57EF046A37A198F0 -> 0x9B11C4F2632B0217 (docs/dev/play-sim-build.md).
    // Layout v9 (play/sim-attacks; v8 is play/sim-build): WarExtState.Attack (burnt counties, local levies, offers, battles by
    //   phases and their armies, autobattle, river blocks, bought peace, eyed counties, the Great Army), RaidRow attack
    //   fields, CountyWarRow siege stores and breaches. EmptyWorld 12357851602046464988 -> 11115018069816804589; FixtureWorld
    //   10154216457016725826 -> 13318534284343275889 (docs/dev/play-sim-attacks.md).
    // Layout v10 (play/integ): the three v8/v9 branches together — Works (tag 13), the attack state inside the war
    //   state (tag 12) and the «Вести»/reigns state (tag 15) in one layout, plus the burh U on CountyWarRow sieges and the
    //   battle edge from «Вести». Golden change: EmptyWorld 2721952334586905962 (sim-build v8) / 11115018069816804589
    //   (sim-attacks v9) / 11738359812756283939 (sim-life v8) -> 7438998098854193035; FixtureWorld 84582011308840462 /
    //   13318534284343275889 / 11395812186118878989 -> 5357398237056292489. Scenario goldens: synthetic final
    //   0x8B113E699F2F6288 / 0xA964F95F6BDCD7DA / 0xE9B08D5AAC1A8499 -> 0x6143DD2D490FD4DE; bi-867 seed 42 day 0
    //   0x5B4FF8C86DD55DD3 / 0x7BE9838D1094DE02 / 0x10BA30171296DE16 -> 0x1912AAEF25C5B2CB, final 0x9B11C4F2632B0217 /
    //   0x3E0ACC0E644CAFD1 / 0xF4228466A7FC5873 -> 0x3C2DB5F0DA6D8B6A (docs/dev/play-integ.md).
    // Layout v9 (rp/sim branch, on top of play/sim-life v8; doc 18): the role-play state (tag 16) after the «Вести» when the layer is on; the version itself
    //   enters the hash, so worlds without the layer change too:
    //   EmptyWorld 11738359812756283939 -> 12055657282150035361; FixtureWorld 11395812186118878989 -> 3772098360370710394.
    //   Scenario goldens: synthetic final 0xE9B08D5AAC1A8499 -> 0x18F215D2AE3C309F; bi-867 seed 42 day 0
    //   0x10BA30171296DE16 -> 0x8182CFD4D7031711, final 0xF4228466A7FC5873 -> 0xD54D87BA4A2914C3 (docs/dev/rp-sim.md).
    // Layout v11 (rp/integ): play/integ v10 + the role-play state of rp/sim (tag 16 after the «Вести», only when the layer
    //   is on). Golden change: EmptyWorld 7438998098854193035 (play/integ v10) / 12055657282150035361 (rp/sim v9)
    //   -> 5013357391711368708; FixtureWorld 5357398237056292489 / 3772098360370710394 -> 12881393142868476589.
    //   Scenario goldens: synthetic final 0x6143DD2D490FD4DE / 0x18F215D2AE3C309F -> 0x489FC836534CE8C4; bi-867 seed 42
    //   day 0 0x1912AAEF25C5B2CB / 0x8182CFD4D7031711 -> 0xE8EF265226C97154, final 0x3C2DB5F0DA6D8B6A / 0xD54D87BA4A2914C3
    //   -> 0x872D00E6623606EB (docs/dev/rp-integ.md).
    // Layout v12 (19 «Ратный стол»: карты и кости): the unit cards of armies (WarState.Units, after the war-ext state),
    //   three nobles and the kind flags on ArmyRow, the step of the Great Army's schedule of leaders, the resting shires
    //   of «Стража края». Golden change: EmptyWorld 5013357391711368708 -> 16308820678676823417; FixtureWorld
    //   12881393142868476589 -> 14252297085559061562 (docs/dev/war-ratny-stol-sim.md).
    //   Part 2 (the dice, still v12): the table state of phased battles (DiceState, end day) and the «Все мои» list of
    //   command 62 in AttackState. EmptyWorld 16308820678676823417 -> 8045340592208416793; FixtureWorld
    //   14252297085559061562 -> 4972090959550232288.
    // Layout v13 (20 «Меню державы», wave M2): RulerRow.Autonomy (§9.5) and CountyRow.TenureChangedOn (§3.4). Golden change:
    //   EmptyWorld 8045340592208416793 -> 8513427410448264299; FixtureWorld 4972090959550232288 -> 13535103255913210443.
    //   Scenario goldens: synthetic final 0xFBF5338E76ED4DC0 -> 0x6E7081C6C1263DD5 (layout, vassal tax by opinion); bi-867
    //   seed 42 day 0 0xEBA8B23AC9E0E7EE -> 0xFFA515E8064B31DC (layout, Cornwall free, the marriage alliance of 853), the
    //   years also by the vassal tax, the court's defence and the spies' tasks (balance/CHANGELOG.md, layout 13).
    // Layout v14 (21 «Завязка»: «Главы» и «Дела»): the state of the deeds of the player's line (tag 17, written only when the
    //   host switched the deeds on). Nothing else moved: with the number left at 13 every golden of v13 still matches, so
    //   the change below is the layout number alone. Golden change: EmptyWorld 8513427410448264299 -> 2069192555495109861;
    //   FixtureWorld 13535103255913210443 -> 3742386828934541179; the scenario goldens (synthetic, bi-867 seed 42) — every
    //   hash, for the same reason (docs/game-spec/21-zavyazka.md §9).
    // Layout v15 (22 «Строй», пакет 2: бой мира идёт боем Строя): a battle of the table holds the state of the line, its step
    //   and the Наказ of the player in place of the old dice state; every unit card has its column and round of entry (at the
    //   end of the row); the battle step of the game closes the attack state. Golden change: EmptyWorld 2069192555495109861
    //   -> 8453972767338968214; FixtureWorld 3742386828934541179 -> 16273035735537140743. The scenario goldens: synthetic
    //   and bi-867 seed 42 — every hash; day 0 of bi-867 by the layout alone, the years by the new battle as well
    //   (balance/CHANGELOG.md, «Бой мира — Строй»).
    // Layout v16 (23 «Игрок ведёт войну», пакет И1а: движок зова): the account of men in the field by shires
    //   (WarState.ShireOut, a block of its own at the end of the war state). Golden change: EmptyWorld 8453972767338968214
    //   -> 4940503777244917491; FixtureWorld 16273035735537140743 -> 13996202129958922681. The scenario goldens: every
    //   hash by the layout; the years also by the rules of the call (balance/CHANGELOG.md, «Зов по ширам»): bi-867 seed 42
    //   from 19 July 867 (the levy of the land takes the men of a vassal's shire only up to what that shire sends),
    //   synthetic from 2 September 870 (a repeat call counts whole men by shires and comes as one «Подмога»).
    // Layout v17 (23 «Игрок ведёт войну», пакет И2: одно место сбора и честное войско): the day an army was called
    //   (ArmyRow.MusteredOn, at the end of the row) and three fields of the Great Army at the end of its row
    //   (HostRow.MarchOn, ReturnsOn, CardStep). Golden change: EmptyWorld 4940503777244917491 -> 16144435918385928863;
    //   FixtureWorld 13996202129958922681 -> 351615143425632180. The scenario goldens: every hash by the layout; the
    //   years also by the rules (balance/CHANGELOG.md, «Одно место сбора и честное войско»): both from the first year —
    //   the computer calls to one point instead of three, the men-at-arms stand free beside the called levy, the Great
    //   Army waits in its camp before it marches (bi-867 only).
    // Layout v18 (23, пакет И1б «Строй и Круг»): ArmyRow.Formation and ArmyUnitRow.March at the end of their rows. Only the
    //   layout: with both fields left out of the hash and the version 17 written, every golden of v17 holds. Empty world
    //   3414853093746144370 -> 16144435918385928863, fixture 7726413067384348699 -> 351615143425632180. Scenario goldens: synthetic
    //   final 0xDF9724258E101268 -> 0x235100F4562B72F0; bi-867 seed 42 day 0 0xE1648EF41270AFA2 -> 0x04EE3838F05F81F9, final
    //   0xAB12D05FBDDC0C4E -> 0x2E61DA0D0D40A7D5.
    // Layout v19 (24, пакет Т2 «Стройка каждый месяц»): CountyRow.FieldWork0, FieldWork1 and EnemyHoldsSince at the end of the
    //   row. Empty world 16144435918385928863 -> 16743437874513797275, fixture 351615143425632180 -> 6122563846637274741. Scenario
    //   goldens: the layout and the rules (balance/CHANGELOG.md, «Т2»): with the version 18, the three fields left out of the
    //   hash, the first level at 80 gold and 12 months and no works on the fields every golden of v18 holds.
    private const ulong EmptyGolden = 16743437874513797275UL;
    private const ulong FixtureGolden = 6122563846637274741UL;

    [Fact]
    public void SeedAndDate_AffectHash()
    {
        ulong h = WorldFixture.Build(42).World.ComputeHash();
        Assert.NotEqual(h, WorldFixture.Build(43).World.ComputeHash());
        var (w, _) = WorldFixture.Build(42);
        w.Date = w.Date.AddDays(1);
        Assert.NotEqual(h, w.ComputeHash());
    }

    [Fact]
    public void EveryFieldChangeChangesHash()
    {
        var mutations = new List<Action<World, WorldFixture.Handles>>
        {
            (w, h) => w.Characters.Get(h.Brother).Stress = 1,
            (w, h) => w.Names.Intern("Альфред"),
            (w, h) => w.Pregnancies.Add(new PregnancyRow { Mother = h.Brother, Father = h.King, Conceived = w.Date, Due = w.Date.AddDays(280) }),
            (w, h) => w.Characters.Get(h.Brother).Health = w.Characters.Get(h.Brother).Health + Fx16.Epsilon,
            (w, h) => w.Characters.Get(h.Brother).TraitsHi = 1UL << 63,
            (w, h) => w.Characters.Get(h.Brother).Dna = 7,
            (w, h) => w.Characters.Get(h.Brother).Flags |= CharacterFlags.Prisoner,
            (w, h) => w.Characters.Get(h.Brother).Mother = h.Vassal,
            (w, h) => w.Dynasties.Get(h.Dynasty).Renown = Fx.FromRaw(w.Dynasties.Get(h.Dynasty).Renown.Raw + 1),
            (w, h) => w.Houses.Get(h.House).Founder = h.King,
            (w, h) => w.Titles.Get(h.Kingdom).CrownAuthority = 2,
            (w, h) => w.Counties.Get(h.B).Garrison = 5,
            (w, h) => w.Holdings.Get(h.CastleA).Level = 2,
            (w, h) => w.Armies.Get(h.Army).Men = 801,
            (w, h) => w.Armies.Get(h.Army).State = ArmyState.Marching,
            (w, h) => w.Armies.Get(h.Army).Formation = ArmyRow.ManualFormation,
            (w, h) => w.Counties.Get(h.A).DevelopmentProgress = Fx.FromRatio(1, 3),
            (w, h) => w.Holdings.Get(h.CastleA).Building2 = HoldingRow.PackBuilding(2, 1),
            (w, h) => w.EnsureRuler(h.King),
            (w, h) => w.EnsureRuler(h.King).Gold = Fx.FromInt(5),
            (w, h) => w.EnsureRuler(h.King).TaxLevel = VassalContract.Treasury,
            (w, h) => w.EnsureRuler(h.King).HeavyCavalry = 1,
            (w, h) => w.EnsureRuler(h.Vassal),
            (w, h) => w.Counties.Get(h.B).Tenure = CountyTenure.Abstract,
            (w, h) => w.Counties.Get(h.B).TenureChangedOn = w.Date,
            (w, h) => w.EnsureRuler(h.King).Autonomy = VassalAutonomy.Free,
            (w, h) => w.EnsureRuler(h.King).AutonomyTitle = w.Counties.Get(h.B).Title,
            (w, h) => w.Wars.Ext.Broken.Add(new BrokenAlliance(h.King, h.Vassal, GameDate.FromYmd(853, 1, 1), GameDate.FromYmd(877, 1, 1))),
            (w, h) => w.Counties.Get(h.B).Region = EconomicRegion.MiddleEast,
            (w, h) => w.EnsureRuler(h.King).Md12 = Fx.FromInt(3),
            (w, h) => w.EnsureRuler(h.King).DebtStage = DebtStage.Debt,
            (w, h) => w.EnsureRuler(h.King).Defaults = 1,
            (w, h) => w.EnsureRuler(h.King).LastDefaultOn = GameDate.FromYmd(870, 1, 1),
            (w, h) => w.EnsureRuler(h.King).LastFeastOn = GameDate.FromYmd(870, 1, 1),
            (w, h) => w.GreatWorks.Reset(2),
            (w, h) => { w.GreatWorks.Reset(2); w.GreatWorks[1].PhasesDone = 1; },
            (w, h) => { w.GreatWorks.Reset(2); w.GreatWorks[0].Active = true; },
            (w, h) => { w.GreatWorks.Reset(2); w.GreatWorks[0].MonthsPaid = 3; },
            (w, h) => { w.GreatWorks.Reset(2); w.GreatWorks[0].County = h.A; },
            (w, h) => TestProjects.Add(w, h.CastleA, HoldingRow.PackBuilding(1, 1), 12, Fx.One),
            (w, h) => w.EnsureRuler(h.King).AutoBuild = true,
            (w, h) => w.EnsureRuler(h.King).Treasurer = new CouncilSeat { Member = h.King, Task = CouncilTask.Develop, Target = h.A },
            (w, h) => w.Counties.Get(h.A).AutoBuild = true,
            (w, h) => w.Holdings.Get(h.CastleA).BurhHides = 100,
            (w, h) => w.Holdings.Get(h.CastleA).Site = 1,
            (w, h) => w.Works.Plans.Add(new MK.Sim.Works.PlanEntry { Ruler = h.King, Holding = h.CastleA, Line = 2 }),
            (w, h) => w.Works.NextProjectId = 7,
        };

        ulong baseline = WorldFixture.Build().World.ComputeHash();
        var seen = new HashSet<ulong> { baseline };
        foreach (var m in mutations)
        {
            var (w, h) = WorldFixture.Build();
            m(w, h);
            ulong x = w.ComputeHash();
            Assert.NotEqual(baseline, x);
            Assert.True(seen.Add(x), "two mutations collided");
        }
    }

    [Fact]
    public void DeleteThenRecreate_ChangesHashThroughGeneration()
    {
        var (w1, _) = WorldFixture.Build();
        var (w2, _) = WorldFixture.Build();
        CharacterId x = w2.Characters.Create(new CharacterRow { Birth = GameDate.FromYmd(860, 1, 1) });
        w2.Characters.Delete(x);
        CharacterId y = w1.Characters.Create(new CharacterRow { Birth = GameDate.FromYmd(860, 1, 1) });
        w1.Characters.Delete(y);
        Assert.Equal(w1.ComputeHash(), w2.ComputeHash());

        // Same visible rows, different allocator history => different hash (generation differs).
        w1.Characters.Create(new CharacterRow { Birth = GameDate.FromYmd(860, 1, 1) });
        var (w3, _) = WorldFixture.Build();
        w3.Characters.Create(new CharacterRow { Birth = GameDate.FromYmd(860, 1, 1) });
        Assert.NotEqual(w1.ComputeHash(), w3.ComputeHash());
    }

    [Fact]
    public void FreeListOrder_IsPartOfHash()
    {
        var (w1, h1) = WorldFixture.Build();
        var (w2, h2) = WorldFixture.Build();
        w1.Armies.Delete(h1.Army);
        w2.Armies.Delete(h2.Army);
        CountyId c1a = w1.Counties.Create(new CountyRow()), c1b = w1.Counties.Create(new CountyRow());
        CountyId c2a = w2.Counties.Create(new CountyRow()), c2b = w2.Counties.Create(new CountyRow());
        w1.Counties.Delete(c1a);
        w1.Counties.Delete(c1b);
        w2.Counties.Delete(c2b);
        w2.Counties.Delete(c2a);
        Assert.NotEqual(w1.ComputeHash(), w2.ComputeHash());
    }
}
