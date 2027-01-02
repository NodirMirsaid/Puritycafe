using System.Text.RegularExpressions;
using MK.Play;

namespace MK.Play.Tests;

/// <summary>
/// 19 §10.7, §14 «SaveCompatTests»: a save of the old war rules (version 1, hash layout 11) loads without a crash and with
/// the honest notice; a save made after the load reloads with <c>hashMatches = true</c> and no notice.
/// </summary>
public class SaveCompatTests
{
    // A real save of the war before «Ратный стол» (b7d5366: war on Gwent, raise, siege order, 867-04-22).
    private static string V1Save => File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "tests", "MK.Play.Tests", "Fixtures", "save_v1_867.json"));

    private static string Field(string json, string key)
    {
        Match m = Regex.Match(json, "\"" + key + "\":(\"[^\"]*\"|[^,}\\]]+)");
        return m.Success ? m.Groups[1].Value.Trim('"') : string.Empty;
    }

    private static Session Load(string save, out bool ok) =>
        Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), save, out ok);

    [Fact]
    public void V1Save_Loads_WithTheNotice_AndAResaveMatches()
    {
        string v1 = V1Save;
        Assert.Contains("\"version\":1", v1);
        Assert.Contains("\"hashLayout\":11", v1);

        Session loaded = Load(v1, out bool ok);
        Assert.False(ok); // the chronicle is recomputed by the new rules: the old hash cannot match
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Field(v1, "date"), Field(loaded.State(), "date"));
        Assert.False(string.IsNullOrEmpty(Session.OldRulesWarning));

        // The game goes on, and its new save is of the new rules.
        SessionTests.AdvanceThrough(loaded, 30);
        string v2 = loaded.Save();
        Assert.Contains("\"version\":" + Session.SaveVersion, v2);
        Assert.Contains("\"hashLayout\":" + MK.Sim.World.HashLayoutVersion, v2);
        Session again = Load(v2, out bool ok2);
        Assert.True(ok2, "the save made after the load does not replay");
        Assert.False(again.LoadedOldRules);
        Assert.Equal(Field(loaded.State(), "hash"), Field(again.State(), "hash"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void SaveOfTheWarBeforeTheColumns_SaysSoHonestly(int version)
    {
        // Between version 1 and the battle of three Колонны every save is told of the last great change of the war (22 §11.4).
        Session s = SessionTests.NewGame();
        SessionTests.AdvanceThrough(s, 3);
        string old = Regex.Replace(s.Save(), ",\"warLayout\":\\d+", string.Empty).Replace("\"version\":" + Session.SaveVersion, "\"version\":" + version);
        Session loaded = Load(old, out _);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldBattleWarning, loaded.LoadedOldRulesWarning);
        Assert.Equal(Session.OldRulesWarning, Load(V1Save, out _).LoadedOldRulesWarning);
        Assert.Equal(string.Empty, Load(s.Save(), out _).LoadedOldRulesWarning);
    }

    /// <summary>
    /// 22 §11.4: real saves of version 5, their journals full of <c>battle_card</c>: one after a battle, one in the middle of it.
    /// They open with one line of notice, stand on their day, go on, and save as the version of today.
    /// </summary>
    [Theory]
    [InlineData("save_v5_867_after_battle.json", 3)]
    [InlineData("save_v5_867_mid_battle.json", 6)]
    public void V5Save_WithBattleCards_ReplaysWithTheCommander(string file, int cards)
    {
        string v5 = File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "tests", "MK.Play.Tests", "Fixtures", file));
        Assert.Contains("\"version\":5", v5);
        Assert.Contains("\"hashLayout\":14", v5);
        Assert.Equal(cards, Regex.Matches(v5, "\"kind\":\"battle_card\"").Count);

        Session loaded = Load(v5, out bool ok);
        Assert.False(ok);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldBattleWarning, loaded.LoadedOldRulesWarning);
        Assert.DoesNotContain('\n', loaded.LoadedOldRulesWarning);
        Assert.Equal(Field(v5, "date"), Field(loaded.State(), "date"));

        // the same journal gives the same world again
        Assert.Equal(Field(loaded.State(), "hash"), Field(Load(v5, out _).State(), "hash"));

        SessionTests.AdvanceThrough(loaded, 30);
        string now = loaded.Save();
        Assert.Contains("\"version\":10", now);
        Assert.Contains("\"warLayout\":17", now);
        Session again = Load(now, out bool okNow);
        Assert.True(okNow);
        Assert.False(again.LoadedOldRules);
    }

    /// <summary>
    /// 23 §7.5: real saves of version 6, the war with the three Колонны before the muster by shires: one in the middle of a battle,
    /// one after the banners were called (<c>raise_army</c> without a word). One line of notice, the same day, the same world twice.
    /// </summary>
    [Theory]
    [InlineData("save_v6_867_mid_battle.json")]
    [InlineData("save_v6_867_raised.json")]
    public void V6Save_BeforeTheMusterByShires_Replays(string file)
    {
        string v6 = File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "tests", "MK.Play.Tests", "Fixtures", file));
        Assert.Contains("\"version\":6", v6);
        Assert.Contains("\"warLayout\":13", v6);
        Assert.Contains("{\"kind\":\"raise_army\"}", v6);

        Session loaded = Load(v6, out bool ok);
        Assert.False(ok);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldMusterWarning, loaded.LoadedOldRulesWarning);
        Assert.DoesNotContain('\n', loaded.LoadedOldRulesWarning);
        Assert.Equal(Field(v6, "date"), Field(loaded.State(), "date"));
        Assert.Equal(Field(loaded.State(), "hash"), Field(Load(v6, out _).State(), "hash"));

        // the old word still calls everybody
        Assert.Contains(loaded.World.Wars.Log.Events, e => e.Kind == MK.Sim.War.WarEventKind.Raised && e.A == loaded.Player);

        SessionTests.AdvanceThrough(loaded, 30);
        string now = loaded.Save();
        Assert.Contains("\"version\":10", now);
        Assert.Contains("\"warLayout\":17", now);
        Session again = Load(now, out bool okNow);
        Assert.True(okNow);
        Assert.False(again.LoadedOldRules);
        Assert.Equal(string.Empty, again.LoadedOldRulesWarning);
    }

    /// <summary>
    /// 23 §7.5: a real save of version 7, the muster by shires to three points: the war declared with its call, the banners
    /// called again. The order without a point calls to the point of the rule, and the day, the notice and the world are as they should be.
    /// </summary>
    [Fact]
    public void V7Save_BeforeTheOnePoint_Replays()
    {
        string v7 = File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "tests", "MK.Play.Tests", "Fixtures", "save_v7_867_raised.json"));
        Assert.Contains("\"version\":7", v7);
        Assert.Contains("\"warLayout\":14", v7);
        Assert.Contains("\"muster\":\"all\"", v7);

        Session loaded = Load(v7, out bool ok);
        Assert.False(ok);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldPointWarning, loaded.LoadedOldRulesWarning);
        Assert.Contains("летопись пересчитана", Session.OldPointWarning);
        Assert.Equal(Field(v7, "date"), Field(loaded.State(), "date"));
        Assert.Equal(Field(loaded.State(), "hash"), Field(Load(v7, out _).State(), "hash"));
        Assert.Contains(loaded.World.Wars.Log.Events, e => e.Kind == MK.Sim.War.WarEventKind.Raised && e.A == loaded.Player);

        SessionTests.AdvanceThrough(loaded, 30);
        string now = loaded.Save();
        Assert.Contains("\"version\":10", now);
        Assert.Contains("\"warLayout\":17", now);
        Session again = Load(now, out bool okNow);
        Assert.True(okNow);
        Assert.False(again.LoadedOldRules);
    }

    /// <summary>
    /// 23 §7.5: a real save of version 8, in the middle of a battle on three Колонны: the lines of its journal (<c>auto</c> and by
    /// hand) have neither a formation nor «Запомнить строй». One line of notice, the same day, the same world twice, and it goes on.
    /// </summary>
    [Fact]
    public void V8Save_BeforeTheStroyOfAnArmy_Replays()
    {
        string v8 = File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "tests", "MK.Play.Tests", "Fixtures", "save_v8_867_mid_battle.json"));
        Assert.Contains("\"version\":8", v8);
        Assert.Contains("\"hashLayout\":17", v8);
        Assert.Contains("\"warLayout\":15", v8);
        Assert.Matches("\"kind\":\"battle_deploy\",\"battle\":\\d+,\"auto\":true", v8);
        Assert.Matches("\"kind\":\"battle_deploy\",\"battle\":\\d+,\"cols\"", v8);

        Session loaded = Load(v8, out bool ok);
        Assert.False(ok);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldArrayWarning, loaded.LoadedOldRulesWarning);
        Assert.Contains("летопись пересчитана", Session.OldArrayWarning);
        Assert.DoesNotContain('\n', loaded.LoadedOldRulesWarning);
        Assert.Equal(Field(v8, "date"), Field(loaded.State(), "date"));
        Assert.Equal(Field(loaded.State(), "hash"), Field(Load(v8, out _).State(), "hash"));
        Assert.NotEmpty(loaded.World.Wars.Log.Battles);

        SessionTests.AdvanceThrough(loaded, 30);
        string now = loaded.Save();
        Assert.Contains("\"version\":10", now);
        Assert.Contains("\"hashLayout\":19", now);
        Assert.Contains("\"warLayout\":17", now);
        Session again = Load(now, out bool okNow);
        Assert.True(okNow);
        Assert.False(again.LoadedOldRules);
        Assert.Equal(string.Empty, again.LoadedOldRulesWarning);
    }

    /// <summary>
    /// 24 §7: a real save of version 9 with two buildings begun at the old price and term (78 gold, 12 months). It opens with one
    /// line of notice: the same orders are replayed at the new price, the same world twice, and the buildings are finished.
    /// </summary>
    [Fact]
    public void V9Save_WithABuildingOfTheOldPrice_Replays()
    {
        string v9 = File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "tests", "MK.Play.Tests", "Fixtures", "save_v9_867_building.json"));
        Assert.Contains("\"version\":9", v9);
        Assert.Contains("\"warLayout\":16", v9);
        Assert.Equal(2, Regex.Matches(v9, "\"cmd\":\\{\"kind\":\"start_construction\"").Count);

        Session loaded = Load(v9, out bool ok);
        Assert.False(ok);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldWorksWarning, loaded.LoadedOldRulesWarning);
        Assert.Contains("летопись пересчитана", Session.OldWorksWarning);
        Assert.DoesNotContain('\n', loaded.LoadedOldRulesWarning);
        Assert.Equal(Field(v9, "date"), Field(loaded.State(), "date"));
        Assert.Equal(Field(loaded.State(), "hash"), Field(Load(v9, out _).State(), "hash"));

        // Both are under way by the rules of today: eight months, not twelve.
        string works = loaded.Query("realm_works", "{}");
        Assert.Equal(2, loaded.World.Works.Projects.Count(p => MK.Sim.Works.Construction.PayerOf(loaded.World, p) == loaded.Player && p.MonthsTotal == 8));
        Assert.Contains("\"total\":8", works);
        SessionTests.AdvanceThrough(loaded, 120);
        Assert.Contains("\"active\":0", loaded.Query("realm_works", "{}"));

        string now = loaded.Save();
        Assert.Contains("\"version\":10", now);
        Assert.Contains("\"warLayout\":17", now);
        Session again = Load(now, out bool okNow);
        Assert.True(okNow);
        Assert.False(again.LoadedOldRules);
        Assert.Equal(string.Empty, again.LoadedOldRulesWarning);
    }

    [Fact]
    public void SaveWithoutLayout_IsOld()
    {
        string v1 = Regex.Replace(V1Save, ",\"hashLayout\":\\d+", string.Empty);
        Session loaded = Load(v1, out _);
        Assert.True(loaded.LoadedOldRules);
    }

    [Fact]
    public void CardBattles_IsVisibleInTheState_AndTravelsWithTheSave()
    {
        // «Карты в бою» changes the rules of a game (it is hashed), so its value is the journal's, not the browser's.
        Session s = SessionTests.NewGame();
        Assert.Equal("big", Field(s.State(), "cardBattles"));
        s.Submit("{\"kind\":\"set_card_battles\",\"mode\":\"never\"}");
        SessionTests.AdvanceThrough(s, 2);
        Assert.Equal("never", Field(s.State(), "cardBattles"));
        Session again = Load(s.Save(), out bool ok);
        Assert.True(ok);
        Assert.Equal("never", Field(again.State(), "cardBattles"));
    }
}
