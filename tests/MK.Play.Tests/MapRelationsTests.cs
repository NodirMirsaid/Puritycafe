using System.Text.Json;
using System.Text.RegularExpressions;
using MK.Core.Entities;
using MK.Play;
using MK.Sim.War;

namespace MK.Play.Tests;

/// <summary>
/// Who is who on the map (the owner's request): the relation of every county and realm to the player, the fog of war with
/// its memory, the war zones of our wars and of others' wars, the war of every army, whose battle a seal is.
/// </summary>
public class MapRelationsTests
{
    private static string Content => Path.Combine(SessionTests.RepoRoot, "content");

    private static string Balance => Path.Combine(SessionTests.RepoRoot, "balance");

    private static JsonElement Map(Session s) => JsonDocument.Parse(s.State()).RootElement.GetProperty("map");

    private static Dictionary<string, JsonElement> Counties(JsonElement map) =>
        map.GetProperty("counties").EnumerateArray().ToDictionary((c) => c.GetProperty("id").GetString()!);

    private static JsonElement Realm(JsonElement map, string key) =>
        map.GetProperty("realms").EnumerateArray().First((r) => r.GetProperty("key").GetString() == key);

    private static string? Opt(JsonElement e, string key) => e.TryGetProperty(key, out JsonElement v) ? v.GetString() : null;

    private static void AdvanceTo(Session s, int year, int month, int day) =>
        SessionTests.AdvanceThrough(s, MK.Core.GameDate.FromYmd(year, month, day).Days - s.World.Date.Days);

    private static CharacterId Holder(Session s, string county) => WarQueries.CountyHolder(s.World, s.County(county));

    [Fact]
    public void Start867_OurLandIsKnownAndMine_FarNorthIsUnknown_NoHashChange()
    {
        Session s = SessionTests.NewGame();
        ulong h0 = s.World.ComputeHash();
        JsonElement map = Map(s);
        Assert.Equal(h0, s.World.ComputeHash());
        Dictionary<string, JsonElement> c = Counties(map);
        foreach (string own in new[] { "cty.winchester", "cty.reading", "cty.exeter", "cty.canterbury" })
        {
            Assert.Equal("mine", c[own].GetProperty("rel").GetString());
            Assert.Equal("known", c[own].GetProperty("fog").GetString());
            Assert.Null(Opt(c[own], "war"));
        }

        // Mercia (Burgred, married to Æthelred's sister Æthelswith): an ally only if the sim binds the two realms.
        CharacterId burgred = Holder(s, "cty.tamworth");
        bool allied = s.World.Wars.Ext.Alliances.Any((a) => (a.A == s.Player && a.B == burgred) || (a.B == s.Player && a.A == burgred));
        Assert.Equal(allied ? "ally" : "neutral", c["cty.tamworth"].GetProperty("rel").GetString());
        Assert.Equal(allied ? "ally" : "neutral", Realm(map, "kgd.mercia").GetProperty("rel").GetString());

        // a land neighbour of Wessex is known, the far north and Ireland are unknown, the Great Army's York is heard of
        Assert.Equal("known", c["cty.london"].GetProperty("fog").GetString());
        foreach (string far in new[] { "cty.moray", "cty.orkney", "cty.fife", "cty.dublin", "cty.connacht" })
        {
            Assert.Equal("unknown", c[far].GetProperty("fog").GetString());
        }

        // «heard» without the eyes of the ally: Mercia, allied since 853 (20 §5.4), borders York and tells us of it
        Assert.Equal(allied ? "known" : "heard", c["cty.york"].GetProperty("fog").GetString());

        // realms: ours, and the Great Army's realm marked as a threat while not at war with us; nobody is at war yet
        JsonElement wessex = Realm(map, "kgd.wessex");
        Assert.Equal("mine", wessex.GetProperty("rel").GetString());
        Assert.False(wessex.GetProperty("atWar").GetBoolean());
        Assert.Equal("cty.winchester", wessex.GetProperty("capital").GetString());
        JsonElement york = Realm(map, c["cty.york"].GetProperty("realm").GetString()!);
        Assert.True(york.GetProperty("threat").GetBoolean());
        JsonElement host = map.GetProperty("armies").EnumerateArray().First((a) => a.GetProperty("host").GetBoolean());
        Assert.Equal("threat", host.GetProperty("rel").GetString());
        Assert.False(host.TryGetProperty("war", out _));
        Assert.Equal(0, map.GetProperty("wars").GetArrayLength());
    }

    [Fact]
    public void GreatArmyAtWarWithOthers_IsOthersWar_TheThreatStays()
    {
        Session s = SessionTests.NewGame();
        AdvanceTo(s, 867, 5, 1);
        JsonElement map = Map(s);
        string yorkRealm = Counties(map)["cty.york"].GetProperty("realm").GetString()!;
        List<JsonElement> wars = map.GetProperty("wars").EnumerateArray().ToList();
        List<JsonElement> hostWars = wars.Where((w) => w.GetProperty("attackers").EnumerateArray().Concat(w.GetProperty("defenders").EnumerateArray()).Any((r) => r.GetString() == yorkRealm)).ToList();
        Assert.NotEmpty(hostWars);
        foreach (JsonElement w in hostWars)
        {
            Assert.False(w.GetProperty("mine").GetBoolean());
            Assert.Contains("Великое войско", w.GetProperty("title").GetString());
            Assert.Matches("^0867-\\d\\d-\\d\\d$", w.GetProperty("started").GetString());
        }

        // the front: counties of others' wars, none of ours
        Dictionary<string, JsonElement> c = Counties(map);
        Assert.Contains(c.Values, (x) => Opt(x, "war") == "others");
        // a county of an ally under a raid is shown as ours to care for: that is the raid, not the war
        Dictionary<string, JsonElement> burning = c.Where((x) => Opt(x.Value, "war") == "mine").ToDictionary((x) => x.Key, (x) => x.Value);
        Assert.All(burning.Values, (x) => Assert.True(x.TryGetProperty("pillage", out JsonElement b) && b.GetBoolean()));
        foreach (JsonElement w in wars)
        {
            foreach (JsonElement f in w.GetProperty("front").EnumerateArray())
            {
                Assert.Equal(burning.ContainsKey(f.GetString()!) ? "mine" : "others", Opt(c[f.GetString()!], "war"));
            }
        }

        Assert.Contains(wars, (w) => w.GetProperty("front").GetArrayLength() > 0);
        JsonElement realm = Realm(map, yorkRealm);
        Assert.True(realm.GetProperty("atWar").GetBoolean());
        Assert.True(realm.GetProperty("threat").GetBoolean());
        Assert.Equal("neutral", realm.GetProperty("rel").GetString());

        // the host fights others: still a threat to us, its war is «others»; our own men are at peace
        JsonElement host = map.GetProperty("armies").EnumerateArray().First((a) => a.GetProperty("host").GetBoolean());
        Assert.Equal("threat", host.GetProperty("rel").GetString());
        Assert.Equal("others", Opt(host, "war"));
        foreach (JsonElement a in map.GetProperty("armies").EnumerateArray().Where((a) => a.GetProperty("rel").GetString() == "mine"))
        {
            Assert.False(a.TryGetProperty("war", out _));
        }

        // a battle of others: its seal says so and names the sides
        bool seal = false;
        for (int i = 0; i < 120 && !seal; i++)
        {
            foreach (JsonElement b in Map(s).GetProperty("battles").EnumerateArray())
            {
                Assert.StartsWith("Битва — ", b.GetProperty("title").GetString());
                if (!b.GetProperty("mine").GetBoolean())
                {
                    Assert.Equal("others", b.GetProperty("war").GetString());
                    Assert.Contains(" — ", b.GetProperty("title").GetString()!.Substring(8));
                    seal = true;
                }
            }

            s.Advance(1);
        }

        Assert.True(seal, "no battle of others was seen in 867");
    }

    [Fact]
    public void OurWarOnGwent_IsMine_TheEnemyIsEnemy_TheSiegeIsOurFront()
    {
        Session s = SessionTests.NewGame();
        Match gwent = Regex.Match(s.Query("county", "{\"id\":\"cty.gwent\"}"), "\\{\"cb\":\"(\\w+)\",\"cbName\":\"[^\"]*\",\"target\":\"([^\"]+)\",\"targetName\":\"[^\"]*\",\"ok\":true");
        Assert.True(gwent.Success, "no war on Gwent at the start");
        Assert.Contains("queued", s.Submit("{\"kind\":\"declare_war\",\"cb\":\"" + gwent.Groups[1].Value + "\",\"target\":\"" + gwent.Groups[2].Value + "\"}"));
        s.Advance(1);
        Assert.Contains("queued", s.Submit("{\"kind\":\"raise_army\"}"));
        SessionTests.AdvanceThrough(s, 70);
        JsonElement map = Map(s);
        string gwentRealm = Counties(map)["cty.gwent"].GetProperty("realm").GetString()!;
        JsonElement war = map.GetProperty("wars").EnumerateArray().First((w) => w.GetProperty("mine").GetBoolean());
        Assert.Equal("kgd.wessex", war.GetProperty("attackers")[0].GetString());
        Assert.Equal(gwentRealm, war.GetProperty("defenders")[0].GetString());
        Assert.StartsWith("Уэссекс — ", war.GetProperty("title").GetString());
        Assert.Equal("enemy", Realm(map, gwentRealm).GetProperty("rel").GetString());
        Assert.Equal("enemy", Counties(map)["cty.gwent"].GetProperty("rel").GetString());
        JsonElement wessex = Realm(map, "kgd.wessex");
        Assert.True(wessex.GetProperty("atWar").GetBoolean());
        Assert.Contains(wessex.GetProperty("wars").EnumerateArray(), (w) => w.GetString() == war.GetProperty("id").GetString());
        JsonElement mine = map.GetProperty("armies").EnumerateArray().First((a) => a.GetProperty("rel").GetString() == "mine");
        Assert.Equal("mine", Opt(mine, "war"));
        Assert.Contains("queued", s.Submit("{\"kind\":\"move_army\",\"army\":\"" + mine.GetProperty("id").GetString() + "\",\"order\":\"Siege\",\"county\":\"cty.gwent\"}"));

        // under our siege Gwent is on our front
        bool front = false;
        for (int i = 0; i < 120 && !front; i++)
        {
            s.Advance(1);
            JsonElement m = Map(s);
            if (Opt(Counties(m)["cty.gwent"], "war") == "mine")
            {
                front = m.GetProperty("wars").EnumerateArray().Any((w) => w.GetProperty("mine").GetBoolean() && w.GetProperty("front").EnumerateArray().Any((f) => f.GetString() == "cty.gwent"));
                Assert.True(front, "Gwent is a war zone of ours but not on the front of our war");
            }
        }

        Assert.True(front, "our siege of Gwent never showed as our war zone");
        Assert.Equal("known", Counties(Map(s))["cty.gwent"].GetProperty("fog").GetString());
    }

    [Fact]
    public void GreatArmyAtWarWithUs_IsTheEnemy_NotAThreat()
    {
        Session s = SessionTests.NewGame();
        s.Advance(1);
        CharacterId ivar = Holder(s, "cty.york");
        // test setup: the host declares on Wessex through the sim's own declaration (the 867 chronicle has it elsewhere)
        WarDiplomacy.Declare(s.World, s.Balance, s.Balance.War!, ivar, CasusBelli.Conquest, s.World.Characters.Get(s.Player).PrimaryTitle, s.Player);
        JsonElement map = Map(s);
        JsonElement war = map.GetProperty("wars").EnumerateArray().Single((w) => w.GetProperty("mine").GetBoolean());
        Assert.Equal("Великое войско — Уэссекс", war.GetProperty("title").GetString());
        JsonElement host = map.GetProperty("armies").EnumerateArray().First((a) => a.GetProperty("host").GetBoolean());
        Assert.Equal("enemy", host.GetProperty("rel").GetString());
        Assert.Equal("mine", Opt(host, "war"));
        string yorkRealm = Counties(map)["cty.york"].GetProperty("realm").GetString()!;
        JsonElement realm = Realm(map, yorkRealm);
        Assert.Equal("enemy", realm.GetProperty("rel").GetString());
        Assert.False(realm.TryGetProperty("threat", out _));
        Assert.Equal("enemy", Counties(map)["cty.york"].GetProperty("rel").GetString());

        // the enemy's capital is heard of even beyond our sight
        Assert.NotEqual("unknown", Counties(map)["cty.york"].GetProperty("fog").GetString());
    }

    [Fact]
    public void AnAllianceOfTheSim_MakesAnAlly_AndItsLandKnown()
    {
        Session s = SessionTests.NewGame();
        CharacterId burgred = Holder(s, "cty.tamworth");
        s.World.Wars.Ext.Alliances.Clear(); // without the marriage alliance of 853 (20 §5.4), which binds the realms from day 0
        Assert.Equal("heard", Counties(Map(s))["cty.tamworth"].GetProperty("fog").GetString());
        // test setup: a treaty alliance of the sim between Æthelred and Burgred
        s.World.Wars.Ext.Alliances.Add(new AllianceRecord(s.Player, burgred, false, s.World.Date));
        JsonElement map = Map(s);
        Dictionary<string, JsonElement> c = Counties(map);
        foreach (string m in new[] { "cty.tamworth", "cty.leicester", "cty.chester", "cty.lincoln" })
        {
            Assert.Equal("ally", c[m].GetProperty("rel").GetString());
            Assert.Equal("known", c[m].GetProperty("fog").GetString());
        }

        Assert.Equal("ally", Realm(map, "kgd.mercia").GetProperty("rel").GetString());
        JsonElement army = map.GetProperty("armies").EnumerateArray().First((a) => a.GetProperty("realm").GetString() == "kgd.mercia");
        Assert.Equal("ally", army.GetProperty("rel").GetString());
        Assert.Equal("exact", army.GetProperty("vis").GetString());
    }

    [Fact]
    public void FogMemory_IsRebuiltByLoad()
    {
        Session s = SessionTests.NewGame();
        Match gwent = Regex.Match(s.Query("county", "{\"id\":\"cty.gwent\"}"), "\\{\"cb\":\"(\\w+)\",\"cbName\":\"[^\"]*\",\"target\":\"([^\"]+)\",\"targetName\":\"[^\"]*\",\"ok\":true");
        Assert.True(gwent.Success);
        s.Submit("{\"kind\":\"declare_war\",\"cb\":\"" + gwent.Groups[1].Value + "\",\"target\":\"" + gwent.Groups[2].Value + "\"}");
        s.Advance(1);
        s.Submit("{\"kind\":\"raise_army\"}");
        SessionTests.AdvanceThrough(s, 70);
        JsonElement mine = Map(s).GetProperty("armies").EnumerateArray().First((a) => a.GetProperty("rel").GetString() == "mine");
        s.Submit("{\"kind\":\"move_army\",\"army\":\"" + mine.GetProperty("id").GetString() + "\",\"order\":\"Siege\",\"county\":\"cty.gwent\"}");
        SessionTests.AdvanceThrough(s, 200);
        bool[] before = s.FogMemory();
        int known = Counties(Map(s)).Values.Count((x) => x.GetProperty("fog").GetString() == "known");
        Assert.True(before.Count((b) => b) >= known, "the memory holds less than is known today");
        Session l = Session.Load(Content, Balance, s.Save(), out bool ok);
        Assert.True(ok);
        Assert.Equal(before, l.FogMemory());
        Dictionary<string, JsonElement> a = Counties(Map(s));
        Dictionary<string, JsonElement> b = Counties(Map(l));
        foreach (KeyValuePair<string, JsonElement> kv in a)
        {
            Assert.Equal(kv.Value.GetProperty("fog").GetString(), b[kv.Key].GetProperty("fog").GetString());
            Assert.Equal(kv.Value.GetProperty("rel").GetString(), b[kv.Key].GetProperty("rel").GetString());
            Assert.Equal(Opt(kv.Value, "war"), Opt(b[kv.Key], "war"));
        }

        // and the two games go on with the same memory
        SessionTests.AdvanceThrough(s, 30);
        SessionTests.AdvanceThrough(l, 30);
        Assert.Equal(s.FogMemory(), l.FogMemory());
        Assert.Equal(s.World.ComputeHash(), l.World.ComputeHash());
    }
}
