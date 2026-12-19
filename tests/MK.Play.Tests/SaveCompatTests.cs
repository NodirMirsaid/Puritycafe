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

    [Fact]
    public void V2Save_IsOfTheOldPace_AndSaysSoHonestly()
    {
        // A save of version 2 (the war of cards, the old pace of «Вести») replays by the quieter rules of version 3.
        Session s = SessionTests.NewGame();
        SessionTests.AdvanceThrough(s, 3);
        string v2 = s.Save().Replace("\"version\":" + Session.SaveVersion, "\"version\":2");
        Session loaded = Load(v2, out _);
        Assert.True(loaded.LoadedOldRules);
        Assert.Equal(Session.OldPaceWarning, loaded.LoadedOldRulesWarning);
        Assert.Equal(Session.OldRulesWarning, Load(V1Save, out _).LoadedOldRulesWarning);
        Assert.Equal(string.Empty, Load(s.Save(), out _).LoadedOldRulesWarning);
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
