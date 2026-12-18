using System.Text.RegularExpressions;
using MK.Play;

namespace MK.Play.Tests;

/// <summary>The play host (17 §9.2) headless: start, advance, commands, save and load, long runs.</summary>
public class SessionTests
{
    internal static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MedievalKingdoms.sln")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new InvalidOperationException("MedievalKingdoms.sln not found");
        }
    }

    internal static Session NewGame(ulong seed = 867, string mode = "chronicle") =>
        Session.Create(Path.Combine(RepoRoot, "content"), Path.Combine(RepoRoot, "balance"), new GameOptions { Seed = seed, Mode = mode });

    private static string Field(string json, string key)
    {
        Match m = Regex.Match(json, "\"" + key + "\":(\"[^\"]*\"|[^,}\\]]+)");
        return m.Success ? m.Groups[1].Value.Trim('"') : string.Empty;
    }

    [Fact]
    public void StartsAsAethelredAndAdvances()
    {
        Session s = NewGame();
        string state = s.State();
        Assert.Contains("\"date\":\"0867-01-01\"", state);
        Assert.Contains("\"realm\":\"kgd.wessex\"", state);
        string step = s.Advance(31);
        Assert.Equal("0867-02-01", Field(step, "date"));
        Assert.Contains("\"counties\":[", step);
        string stat = s.Query("static", "{}");
        Assert.Contains("cty.winchester", stat);
    }

    [Fact]
    public void SameSeedSameHashAcrossBatchSizes()
    {
        Session a = NewGame();
        Session b = NewGame();
        for (int i = 0; i < 400; i++)
        {
            a.Advance(1);
        }

        int left = 400;
        while (left > 0)
        {
            string r = b.Advance(left);
            left -= int.Parse(Field(r, "days"));
        }

        Assert.Equal(Field(a.State(), "hash"), Field(b.State(), "hash"));
    }

    [Fact]
    public void FirstMonthHudShowsTheComingNet_WithoutTouchingTheHash()
    {
        // play/fix AC-P-02: before the first pulse the HUD previews the month instead of «±0/мес»; the preview is read-only.
        Session a = NewGame();
        ulong before = a.World.ComputeHash();
        string state = a.State();
        Assert.Equal(before, a.World.ComputeHash());
        double delta = double.Parse(Field(state, "goldDelta"), System.Globalization.CultureInfo.InvariantCulture);
        Assert.NotEqual(0.0, delta);
        Session b = NewGame();
        Assert.Equal(Field(state, "hash"), Field(b.State(), "hash"));
        a.Advance(60);
        b.Advance(60);
        Assert.Equal(Field(a.State(), "hash"), Field(b.State(), "hash"));
    }

    [Fact]
    public void Chronicle_AethelredDiesIn871_AndThePlayerGoesOn()
    {
        // play/fix (P1-25): in «Летопись» the player's first ruler dies on the historical day (23 April 871).
        Session s = NewGame();
        Assert.Equal("Этельред", Field(s.State(), "name"));
        int left = MK.Core.GameDate.FromYmd(871, 4, 25).Days - s.World.Date.Days;
        while (left > 0)
        {
            string r = s.Advance(left);
            int days = int.Parse(Field(r, "days"));
            Assert.True(days > 0);
            left -= days;
        }

        Assert.NotEqual("Этельред", Field(s.State(), "name"));
    }

    [Fact]
    public void UnknownCommandIsRejectedInRussian()
    {
        Session s = NewGame();
        string r = s.Submit("{\"kind\":\"fly\"}");
        Assert.Contains("\"status\":\"rejected\"", r);
        string raise = s.Submit("{\"kind\":\"raise_army\"}");
        Assert.Contains("Знамёна созывают только на войне", raise);
    }

    [Fact]
    public void DeclareRaiseMoveSaveLoadKeepsHash()
    {
        // 867 (play/fix, V-12): the Welsh kingdoms are tribal, so Wessex can «Покорить» Гвент at once — no 27-month claim.
        Session s = NewGame();
        Assert.NotEqual(string.Empty, FirstDeclarable(s, out _));
        Match gwent = Regex.Match(s.Query("county", "{\"id\":\"cty.gwent\"}"), "\\{\"cb\":\"(\\w+)\",\"cbName\":\"[^\"]*\",\"target\":\"([^\"]+)\",\"targetName\":\"[^\"]*\",\"ok\":true");
        Assert.True(gwent.Success, "no war on Gwent at the start");
        string cb = gwent.Groups[1].Value;
        string target = gwent.Groups[2].Value;
        string d = s.Submit("{\"kind\":\"declare_war\",\"cb\":\"" + cb + "\",\"target\":\"" + target + "\"}");
        Assert.Contains("queued", d);
        s.Advance(1);
        string raise = s.Submit("{\"kind\":\"raise_army\"}");
        Assert.Contains("queued", raise);
        AdvanceThrough(s, 70);
        string state = s.State();
        Match army = Regex.Match(state, "\\{\"id\":\"(\\d+)\",\"owner\":\"" + Field(state, "player") + "\"");
        Assert.True(army.Success, "no army of the player after the muster");
        string move = s.Submit("{\"kind\":\"move_army\",\"army\":\"" + army.Groups[1].Value + "\",\"order\":\"Siege\",\"county\":\"cty.gwent\"}");
        Assert.Contains("queued", move);
        AdvanceThrough(s, 40);
        string save = s.Save();
        string hash = Field(s.State(), "hash");
        Session loaded = Session.Load(Path.Combine(RepoRoot, "content"), Path.Combine(RepoRoot, "balance"), save, out bool ok);
        Assert.True(ok, "replayed hash differs");
        Assert.Equal(hash, Field(loaded.State(), "hash"));
    }

    internal static void AdvanceThrough(Session s, int days)
    {
        while (days > 0)
        {
            string r = s.Advance(days);
            days -= Math.Max(1, int.Parse(Field(r, "days")));
        }
    }

    internal static string FirstDeclarable(Session s, out string cb)
    {
        cb = string.Empty;
        foreach (Match m in Regex.Matches(s.Query("static", "{}"), "\\{\"id\":\"(cty\\.[a-z_0-9]+)\""))
        {
            string county = s.Query("county", "{\"id\":\"" + m.Groups[1].Value + "\"}");
            Match ok = Regex.Match(county, "\\{\"cb\":\"(\\w+)\",\"cbName\":\"[^\"]*\",\"target\":\"([^\"]+)\",\"targetName\":\"[^\"]*\",\"ok\":true");
            if (ok.Success)
            {
                cb = ok.Groups[1].Value;
                return ok.Groups[2].Value;
            }
        }

        return string.Empty;
    }

    [Fact]
    public void FiftyYearsRunAndQueriesStayValid()
    {
        Session s = NewGame(868);
        AdvanceThrough(s, 365 * 50 + 13);
        string state = s.State();
        Assert.StartsWith("0917", Field(state, "date"));
        Assert.Contains("\"hud\":{\"name\":", state);
        Assert.Contains("\"entries\":[", s.Query("chronicle", "{}"));
        Assert.Contains("\"skills\":[", s.Query("character", "{}"));
        Assert.Contains("\"gold\":", s.Query("treasury", "{}"));
    }
}
