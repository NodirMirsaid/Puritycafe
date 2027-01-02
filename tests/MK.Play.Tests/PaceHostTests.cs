using System.Text.Json.Nodes;
using MK.Core;
using MK.Core.Entities;
using MK.Play;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Events;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play.Tests;

/// <summary>
/// 24 §2.3–2.6, package Т1 «Тихий год» at the host: the first quarter has no window, one line stands for many of the same kind, and
/// hunger, the next armies at the border and a plot found come from above — unless the player chose to stop for them.
/// </summary>
public class PaceHostTests
{
    private static JsonNode P(string json) => JsonNode.Parse(json)!;

    private static string T(JsonNode? n) => n!.GetValue<string>();

    private static int I(JsonNode? n) => n!.GetValue<int>();

    private static IEnumerable<JsonNode> Events(JsonNode step) => step["events"]!.AsArray().Select(e => e!);

    private static bool Feed(JsonNode e) => e["feedOnly"]?.GetValue<bool>() == true;

    private static CharacterId Foe(Session s) => s.Loaded.Character("ch.burgred");

    private static CountyId Home(Session s)
    {
        foreach (CountyId c in s.World.Counties)
        {
            if (WarQueries.CountyHolder(s.World, c) == s.Player && s.World.Counties.Get(c).Tenure == CountyTenure.Direct)
            {
                return c;
            }
        }

        throw new InvalidOperationException("no county");
    }

    private static WarId MercianWar(Session s) => WarDiplomacy.Declare(
        s.World, s.Balance, s.Balance.War!, Foe(s), CasusBelli.Conquest, s.World.Counties.Get(Home(s)).Title, s.Player);

    private static void Put(Session s, ArmyId id, CountyId where)
    {
        ref ArmyRow a = ref s.World.Armies.Get(id);
        a.Location = where;
        a.NextCounty = CountyId.None;
        a.Order = ArmyOrder.None;
    }

    private static ArmyId[] ArmiesOf(Session s, CharacterId owner)
    {
        var list = new List<ArmyId>();
        foreach (ArmyId id in s.World.Armies)
        {
            if (s.World.Armies.Get(id).Owner == owner)
            {
                list.Add(id);
            }
        }

        return list.ToArray();
    }

    // A county across our border, by land.
    private static CountyId Border(Session s)
    {
        foreach (CountyId c in s.World.Counties)
        {
            if (!s.MyCounty(c) && !WarQueries.CountyHolder(s.World, c).IsNone)
            {
                foreach (MK.Sim.Map.CountyLink l in s.World.Adjacency.Neighbours(c))
                {
                    if (s.MyCounty(l.To))
                    {
                        return c;
                    }
                }
            }
        }

        throw new InvalidOperationException("no border");
    }

    // A county with none of our land beside it.
    private static CountyId Far(Session s)
    {
        foreach (CountyId c in s.World.Counties)
        {
            if (!s.MyCounty(c) && !s.World.Adjacency.Neighbours(c).ToArray().Any(l => s.MyCounty(l.To)))
            {
                return c;
            }
        }

        throw new InvalidOperationException("no far county");
    }

    private static List<JsonNode> Run(Session s, int days)
    {
        var all = new List<JsonNode>();
        for (int i = 0; i < days; i++)
        {
            all.AddRange(Events(P(s.Advance(1))));
        }

        return all;
    }

    /// <summary>24 §2.3: by 1 April 867 not one window; and the whole year has at most three.</summary>
    [Theory]
    [InlineData(42UL)]
    [InlineData(43UL)]
    [InlineData(44UL)]
    [InlineData(867UL)]
    [InlineData(868UL)]
    public void FirstQuarter_NoWindows(ulong seed)
    {
        Session s = SessionTests.NewGame(seed);
        int quarter = 0;
        int year = 0;
        var told = new List<string>();
        while (s.World.Date < GameDate.FromYmd(868, 1, 1))
        {
            foreach (JsonNode e in Events(P(s.Advance(1))).Where(e => T(e["mode"]) == "pause"))
            {
                told.Add(s.World.Date + " " + T(e["kind"]));
                year++;
                quarter += s.World.Date < GameDate.FromYmd(867, 4, 1) ? 1 : 0;
            }
        }

        Assert.True(quarter == 0, string.Join("; ", told));
        Assert.True(year is >= 1 and <= 3, string.Join("; ", told));
    }

    /// <summary>24 §2.5: a call of all the shires is one line with its count of shires, and the next call soon after is a line of the feed.</summary>
    [Fact]
    public void Toasts_AreMerged()
    {
        Session s = SessionTests.NewGame();
        PaceRules pace = s.Balance.Pace;
        Assert.DoesNotContain(Run(s, 5), e => T(e["kind"]) == "mustered"); // the standing дружина was never called
        MercianWar(s);
        s.Advance(1);
        Assert.Contains("queued", s.Submit("{\"kind\":\"raise_army\",\"who\":\"all\"}"));
        List<JsonNode> all = Run(s, 45);
        JsonNode one = Assert.Single(all, e => T(e["kind"]) == "mustered");
        Assert.Equal("toast", T(one["mode"]));
        Assert.False(Feed(one));
        Assert.True(I(one["counties"]) > 1);
        Assert.Matches("^Собралось [\\d\u00a0\u202f]+ человека? из \\d+ кра(я|ёв)$", T(one["title"]));
        Assert.InRange(T(one["text"]).Split(' ').Length, 1, 3);

        // The played war of two lords: whatever they do, a toast of a kind waits for its days; the rest is in the feed.
        int hunger = 0, hungerFed = 0, near = 0, nearFed = 0, windows = 0;
        for (ulong seed = 867; seed < 869; seed++)
        {
            Session g = SessionTests.NewGame(seed);
            var p = new WarReplayTests.Play(g, (int)seed);
            int lastHunger = int.MinValue / 2, lastMuster = int.MinValue / 2;
            var armies = new Dictionary<string, int>();
            var stopped = new HashSet<string>();
            p.OnStep = j =>
            {
                foreach (JsonNode e in Events(P(j)))
                {
                    int day = I(e["day"]);
                    string key = T(e["kind"]) == "enemy_near" ? T(e["army"]) : string.Empty;
                    switch (T(e["kind"]))
                    {
                        case "supply_red":
                            Assert.Equal("toast", T(e["mode"]));
                            hungerFed += Feed(e) ? 1 : 0;
                            if (!Feed(e))
                            {
                                Assert.True(day - lastHunger >= pace.ToastSupplyDays, "hunger again after " + (day - lastHunger) + " days");
                                lastHunger = day;
                                hunger++;
                            }

                            break;
                        case "mustered" when !Feed(e):
                            Assert.True(day - lastMuster >= pace.ToastMusteredDays, "mustered again after " + (day - lastMuster) + " days");
                            lastMuster = day;
                            break;
                        case "enemy_near" when Feed(e):
                            Assert.Equal("toast", T(e["mode"]));
                            Assert.Null(e["muster"]);
                            Assert.True(armies.TryGetValue(key, out int told) && day - told < pace.ToastEnemyNearDays);
                            nearFed++;
                            break;
                        case "enemy_near":
                            near++;
                            if (T(e["mode"]) == "pause")
                            {
                                windows++;
                                Assert.True(stopped.Add(key), "the second window of one army");
                            }

                            armies[key] = day;
                            break;
                    }
                }
            };
            p.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"all\"}");
            p.Advance(1);
            p.Submit("{\"kind\":\"raise_army\"}");
            while (!g.GameOver && g.World.Date < GameDate.FromYmd(873, 1, 1))
            {
                if (!p.PlayRounds())
                {
                    p.March();
                    p.Advance(1);
                }
            }
        }

        Assert.True(hunger > 0, "hunger: " + hunger + " toasts, " + hungerFed + " in the feed");
        Assert.True(windows > 0 && near > windows, "near: " + near + " told, " + windows + " windows, " + nearFed + " in the feed");
    }

    /// <summary>24 §2.4: the first army of a war stops the clock, the next one is told from above, and one that enters our land stops it again.</summary>
    [Fact]
    public void EnemyNear_FirstArmyAndOurLand_StopTheClock()
    {
        Session s = Foes(out ArmyId[] foes);
        CountyId border = Border(s);
        Put(s, foes[0], border);
        JsonNode first = Assert.Single(Events(P(s.Advance(1))), e => T(e["kind"]) == "enemy_near");
        Assert.Equal("pause", T(first["mode"]));
        Assert.Null(first["keep"]);

        Put(s, foes[1], border);
        JsonNode second = Assert.Single(Events(P(s.Advance(1))), e => T(e["kind"]) == "enemy_near");
        Assert.Equal("toast", T(second["mode"]));
        Assert.False(Feed(second));
        Assert.True(second["keep"]!.GetValue<bool>()); // the offer to call the banners is alive: the toast stays

        Put(s, foes[1], Home(s));
        JsonNode inside = Assert.Single(Events(P(s.Advance(1))), e => T(e["kind"]) == "enemy_near");
        Assert.Equal("pause", T(inside["mode"]));
        Assert.Equal(T(second["army"]), T(inside["army"]));

        // The same one went away and came back the same week: the feed.
        Put(s, foes[1], Far(s));
        Assert.DoesNotContain(Events(P(s.Advance(1))), e => T(e["kind"]) == "enemy_near");
        Put(s, foes[1], border);
        Assert.True(Feed(Assert.Single(Events(P(s.Advance(1))), e => T(e["kind"]) == "enemy_near")));
    }

    /// <summary>24 §2.4: the defaults stop the clock less, and the choice of the player in «Когда останавливать время» is stronger.</summary>
    [Fact]
    public void Autopause_PlayerChoiceWins()
    {
        Session d = SessionTests.NewGame();
        JsonNode modes = P(d.Query("settings", "{}"));
        Assert.Equal("toast", T(modes["supply_red"]));
        Assert.Equal("toast", T(modes["plot_found"]));
        Assert.Equal("auto", T(modes["enemy_near"]));
        d.Configure("{\"supply_red\":\"auto\",\"war_declared\":\"auto\"}"); // the word of the host about one kind alone
        modes = P(d.Query("settings", "{}"));
        Assert.Equal("toast", T(modes["supply_red"]));
        Assert.Equal("pause", T(modes["war_declared"]));

        foreach (string mode in new[] { "pause", "toast", "off" })
        {
            Session s = Foes(out ArmyId[] foes);
            s.Configure("{\"enemy_near\":\"" + mode + "\"}");
            CountyId border = Border(s);
            foreach (ArmyId foe in foes)
            {
                Put(s, foe, border);
                JsonNode[] told = Events(P(s.Advance(1))).Where(e => T(e["kind"]) == "enemy_near").ToArray();
                if (mode == "off")
                {
                    Assert.Empty(told);
                    continue;
                }

                Assert.Equal(mode, T(Assert.Single(told)["mode"]));
            }
        }

        // Hunger in three lands in two weeks: from above by default, one line, the rest in the feed; the one who asked for a stop
        // is stopped in each. The men who still starve when the days are over are told of again.
        List<JsonNode> quiet = Hunger(null, out List<JsonNode> later);
        Assert.Equal(3, quiet.Count);
        Assert.All(quiet, e => Assert.Equal("toast", T(e["mode"])));
        Assert.Equal(new[] { false, true, true }, quiet.Select(Feed));
        Assert.False(Feed(Assert.Single(later)));
        List<JsonNode> own = Hunger("pause", out later);
        Assert.Equal(3, own.Count);
        Assert.All(own, e => Assert.Equal("pause", T(e["mode"])));
        Assert.Empty(later);
        Assert.Empty(Hunger("off", out _));
    }

    /// <summary>The numbers by which the page merges are the host's (24 §2.6).</summary>
    [Fact]
    public void State_TellsThePaceOfThePage()
    {
        Session s = SessionTests.NewGame();
        JsonNode pace = P(s.State())["pace"]!;
        PaceRules r = s.Balance.Pace;
        Assert.Equal(r.ToastSupplyDays, I(pace["supplyDays"]));
        Assert.Equal(r.ToastEnemyNearDays, I(pace["enemyNearDays"]));
        Assert.Equal(r.ToastMusteredDays, I(pace["musteredDays"]));
        Assert.Equal(r.ToastMergeDays, I(pace["mergeDays"]));
    }

    /// <summary>
    /// 24 §2.3: a save of the old rules is played again from its first day, so its quiet start is the first year of its own game. Loaded
    /// later it neither falls silent for a year nor pours out what the new gaps held back; loaded inside the first year it waits for
    /// the same day as a new game.
    /// </summary>
    [Theory]
    [InlineData("save_v6_867_mid_battle.json")]
    [InlineData("save_v8_867_mid_battle.json")]
    [InlineData(null)]
    public void OldSave_GoesOnAtTheNewPace(string? file)
    {
        string save;
        if (file != null)
        {
            save = File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "tests", "MK.Play.Tests", "Fixtures", file));
        }
        else
        {
            // the third year of a game, saved by the version before
            Session old = SessionTests.NewGame();
            Run(old, 900);
            save = old.Save().Replace("\"version\":" + Session.SaveVersion, "\"version\":8", StringComparison.Ordinal);
            Assert.Contains("\"version\":8", save);
        }

        Session s = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), save, out _);
        GameDate from = s.World.Date;
        GameDate start = s.World.StartDate;
        int quiet = s.Balance.Pace.QuietStartDays;
        Assert.Equal(GameDate.FromYmd(867, 1, 1), start);
        Assert.Equal(file == null, from - start > quiet);
        var plain = new List<int>();
        var all = new List<int>();
        while (!s.GameOver && s.World.Date < from.AddDays(3 * 365))
        {
            foreach (JsonNode e in Events(P(s.Advance(1))).Where(e => T(e["kind"]) == "event"))
            {
                all.Add(I(e["day"]));
                int id = I(e["instance"]);
                EventDef d = s.World.EventCatalog.Find(s.World.Events.Active.Single(x => x.Id == id).Def)!;
                if (!d.Historical && !d.Breaking)
                {
                    plain.Add(I(e["day"]));
                }
            }
        }

        Assert.NotEmpty(plain);
        Assert.True(plain[0] - start.Days >= quiet);
        Assert.True(plain[0] - Math.Max(from.Days, start.Days + quiet) <= 2 * s.Balance.Pace.CourtGapWar.Target, "silent till day " + plain[0]);
        Assert.All(plain.Zip(plain.Skip(1)), x => Assert.True(x.Second - x.First >= s.Balance.Pace.NonHistoricalGapDays));
        Assert.All(all, d => Assert.True(all.Count(x => x >= d && x < d + 30) <= 2, "a burst of «Вести» from day " + d));
    }

    // A war with Mercia in which two of its armies stand far from us.
    private static Session Foes(out ArmyId[] foes)
    {
        Session s = SessionTests.NewGame();
        MercianWar(s);
        Mobilization.Raise(s.World, s.Balance, s.Balance.War!, Foe(s));
        ArmyId[] all = ArmiesOf(s, Foe(s));
        Assert.True(all.Length >= 2, all.Length + " armies of Mercia");
        foreach (ArmyId id in all)
        {
            Put(s, id, Far(s));
        }

        Assert.DoesNotContain(Events(P(s.Advance(1))), e => T(e["kind"]) == "enemy_near");
        foes = all.Take(2).ToArray();
        return s;
    }

    // All the shires in one army, their own food eaten: five days in each of three poor lands of ours, and then the days of one line.
    private static List<JsonNode> Hunger(string? mode, out List<JsonNode> later)
    {
        Session s = SessionTests.NewGame();
        if (mode != null)
        {
            s.Configure("{\"supply_red\":\"" + mode + "\"}");
        }

        MercianWar(s);
        s.Advance(1);
        s.Submit("{\"kind\":\"raise_army\",\"who\":\"all\"}");
        var own = new List<CountyId>();
        Mobilization.DomainCounties(s.World, s.Player, own);
        CountyId[] poor = own.OrderBy(c => WarMath.SupplyLimit(s.Balance, s.Balance.War!, s.World.Counties.Get(c), 2)).Take(3).ToArray();
        for (int day = 0; day < 60 && ArmiesOf(s, s.Player).Any(a => s.World.Armies.Get(a).State == ArmyState.Mustering); day++)
        {
            Assert.DoesNotContain(Events(P(s.Advance(1))), e => T(e["kind"]) == "supply_red");
        }

        ArmyId big = ArmiesOf(s, s.Player).OrderByDescending(a => s.World.Armies.Get(a).Men).First();
        ref ArmyRow row = ref s.World.Armies.Get(big);
        row.MusteredOn = default; // the own food is over
        row.LevyMen += 6000; // more than any land of ours feeds
        row.RecountMen();
        var told = new List<JsonNode>();
        foreach (CountyId c in poor)
        {
            Put(s, big, c);
            told.AddRange(Run(s, 5).Where(e => T(e["kind"]) == "supply_red"));
        }

        string name = big.Packed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        later = Run(s, s.Balance.Pace.ToastSupplyDays).Where(e => T(e["kind"]) == "supply_red" && T(e["army"]) == name).ToList();
        return told;
    }
}
