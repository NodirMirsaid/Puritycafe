using System.Text.Json;
using System.Text.RegularExpressions;
using MK.Core;
using MK.Core.Entities;
using MK.Play;
using MK.Sim;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play.Tests;

/// <summary>
/// The court menus (20 §5, §6, §8.5): the shape of the answers (null, never a missing key), the refusals in Russian and from
/// the command's own check, the chance of the wizard equal to the chance of the started scheme, no trace in the world hash.
/// </summary>
public class CourtMenusTests
{
    private const string Personal = "befriend";

    private static JsonElement Ask(Session s, string view, string args = "{}") => JsonDocument.Parse(s.Query(view, args)).RootElement;

    private static JsonElement Quote(Session s, string kind, string args) => JsonDocument.Parse(s.Forecast(kind, args)).RootElement;

    private static string Id(CharacterId c) => c.Packed.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static CharacterId Pid(JsonElement e) => CharacterId.FromPacked(ulong.Parse(e.GetString()!, System.Globalization.CultureInfo.InvariantCulture));

    private static CharacterId Holder(Session s, string county) => WarQueries.CountyHolder(s.World, s.County(county));

    private static void HasKeys(JsonElement e, string keys)
    {
        foreach (string k in keys.Split(' '))
        {
            Assert.True(e.TryGetProperty(k, out _), "no key «" + k + "» in " + e.GetRawText()[..Math.Min(200, e.GetRawText().Length)]);
        }
    }

    private static IEnumerable<string> RussianTexts(JsonElement e, string? name = null)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty p in e.EnumerateObject())
                {
                    foreach (string t in RussianTexts(p.Value, p.Name))
                    {
                        yield return t;
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (JsonElement x in e.EnumerateArray())
                {
                    foreach (string t in RussianTexts(x, name))
                    {
                        yield return t;
                    }
                }

                break;
            case JsonValueKind.String:
                if (name != null && (name.EndsWith("Ru", StringComparison.Ordinal) || name == "ru"))
                {
                    yield return e.GetString()!;
                }

                break;
        }
    }

    private static void NoLatin(JsonElement e)
    {
        foreach (string t in RussianTexts(e))
        {
            Assert.False(Regex.IsMatch(t, "[A-Za-z]"), "Latin letters on screen: " + t);
            Assert.NotEqual(string.Empty, t);
        }
    }

    private static void RefusalsSpeak(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            if (e.TryGetProperty("ok", out JsonElement ok) && e.TryGetProperty("reasonRu", out JsonElement why))
            {
                Assert.True(ok.GetBoolean() ? why.ValueKind == JsonValueKind.Null : why.GetString()!.Length > 0, e.GetRawText());
                Assert.NotEqual("Сейчас нельзя", why.GetString());
            }

            foreach (JsonProperty p in e.EnumerateObject())
            {
                RefusalsSpeak(p.Value);
            }
        }
        else if (e.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement x in e.EnumerateArray())
            {
                RefusalsSpeak(x);
            }
        }
    }

    private static void CheckDiplomacy(JsonElement d)
    {
        HasKeys(d, "envoy summary ourWars rulers otherWars badge");
        HasKeys(d.GetProperty("summary"), "wars allies truces");
        HasKeys(d.GetProperty("badge"), "count dot");
        if (d.GetProperty("envoy").ValueKind != JsonValueKind.Null)
        {
            HasKeys(d.GetProperty("envoy"), "id nameRu skill");
        }

        string[] order = { "ally", "foe", "neighbour", "far" };
        int last = 0;
        foreach (JsonElement r in d.GetProperty("rulers").EnumerateArray())
        {
            HasKeys(r, "id nameRu titleRu realmRu counties borders faithRu cultureRu group opToUs opToUsZoneRu opWhyRu opFromUs alliance truceUntil atWarWithUs warId danegeld grievance ourClaims allianceCheck casusBelli");
            HasKeys(r.GetProperty("casusBelli"), "any bestRu prepRu county");
            HasKeys(r.GetProperty("allianceCheck"), "ok reasonRu");
            Assert.NotEqual(JsonValueKind.Null, r.GetProperty("faithRu").ValueKind);
            Assert.NotEqual(JsonValueKind.Null, r.GetProperty("cultureRu").ValueKind);
            int g = Array.IndexOf(order, r.GetProperty("group").GetString());
            Assert.True(g >= last, "the groups go in the order of 20 §5.2");
            last = g;
        }

        foreach (JsonElement w in d.GetProperty("ourWars").EnumerateArray())
        {
            HasKeys(w, "id nameRu enemyRu scorePct");
        }

        foreach (JsonElement w in d.GetProperty("otherWars").EnumerateArray())
        {
            HasKeys(w, "id attackerRu defenderRu since ours");
            Assert.False(w.GetProperty("ours").GetBoolean());
            Assert.Matches("^\\d{4}-\\d{2}-\\d{2}$", w.GetProperty("since").GetString());
        }

        NoLatin(d);
        RefusalsSpeak(d);
    }

    private static void CheckIntrigue(JsonElement i)
    {
        HasKeys(i, "spymaster defence slots kinds due court mine against secrets hooks hooksOverMe badge");
        if (i.GetProperty("spymaster").ValueKind != JsonValueKind.Null)
        {
            HasKeys(i.GetProperty("spymaster"), "id nameRu skill task taskRu");
        }

        JsonElement d = i.GetProperty("defence");
        Assert.Equal(d.GetProperty("value").GetInt32(), d.GetProperty("parts").EnumerateArray().Sum((p) => p.GetProperty("v").GetInt32()));
        foreach (string slot in new[] { "personal", "hostile" })
        {
            HasKeys(i.GetProperty("slots").GetProperty(slot), "used max");
        }

        Assert.Equal(new[] { "befriend", "sway", "find_secret", "undermine" }, i.GetProperty("kinds").EnumerateArray().Select((k) => k.GetProperty("scheme").GetString()));
        foreach (JsonElement k in i.GetProperty("kinds").EnumerateArray())
        {
            HasKeys(k, "scheme ru hostile needsThird ok reasonRu");
        }

        HasKeys(i.GetProperty("badge"), "count dot");
        NoLatin(i);
        RefusalsSpeak(i);
    }

    private static JsonElement Targets(Session s, string scheme) => Ask(s, "rp.scheme_targets", "{\"scheme\":\"" + scheme + "\",\"third\":null}");

    private static List<JsonElement> Rows(JsonElement targets) => targets.GetProperty("groups").EnumerateArray().SelectMany((g) => g.GetProperty("rows").EnumerateArray()).ToList();

    private static string Start(Session s, string scheme, CharacterId target, CharacterId? third = null) =>
        s.Submit("{\"kind\":\"start_scheme\",\"scheme\":\"" + scheme + "\",\"target\":\"" + Id(target) + "\",\"third\":" + (third == null ? "null" : "\"" + Id(third.Value) + "\"") + "}");

    [Fact]
    public void Shapes_AtTheStartAndAfterThreeYears_WithoutTouchingTheHash()
    {
        Session s = SessionTests.NewGame();
        Session silent = SessionTests.NewGame();
        for (int year = 0; year < 4; year++)
        {
            ulong before = s.World.ComputeHash();
            CheckDiplomacy(Ask(s, "diplomacy"));
            CheckIntrigue(Ask(s, "rp.intrigue"));
            foreach (string scheme in new[] { "befriend", "sway", "find_secret", "undermine", "sch.undermine" })
            {
                JsonElement t = Targets(s, scheme);
                HasKeys(t, "scheme needsThird groups");
                Assert.Equal(new[] { "court", "vassal", "ruler" }, t.GetProperty("groups").EnumerateArray().Select((g) => g.GetProperty("key").GetString()));
                Assert.NotEmpty(Rows(t));
                foreach (JsonElement r in Rows(t))
                {
                    HasKeys(r, "id nameRu age chancePct riskPct months monthsRu ok reasonRu thirdOptions");
                    Assert.InRange(r.GetProperty("chancePct").GetInt32(), 5, 100);
                    Assert.DoesNotContain("≈ 0", r.GetProperty("monthsRu").GetString());
                    Assert.Equal(scheme.EndsWith("undermine", StringComparison.Ordinal), r.GetProperty("thirdOptions").ValueKind == JsonValueKind.Array);
                    Assert.NotEqual(s.Player, Pid(r.GetProperty("id")));
                }

                NoLatin(t);
                RefusalsSpeak(t);
            }

            foreach (JsonElement r in Ask(s, "diplomacy").GetProperty("rulers").EnumerateArray())
            {
                JsonElement q = Quote(s, "alliance_quote", "{\"partner\":\"" + r.GetProperty("id").GetString() + "\"}");
                HasKeys(q, "ok reasonRu need have textRu");
                Assert.Equal(r.GetProperty("allianceCheck").GetRawText(), "{\"ok\":" + q.GetProperty("ok").GetRawText() + ",\"reasonRu\":" + q.GetProperty("reasonRu").GetRawText() + "}");
                Assert.Equal(r.GetProperty("opToUs").GetInt32(), q.GetProperty("have").GetInt32());
                NoLatin(q);
            }

            Assert.Equal(before, s.World.ComputeHash());
            SessionTests.AdvanceThrough(s, 365);
            SessionTests.AdvanceThrough(silent, 365);
            Assert.Equal(silent.World.ComputeHash(), s.World.ComputeHash());
        }
    }

    [Fact]
    public void UnknownPartnerAndUnknownScheme_AnswerWithoutAnException()
    {
        Session s = SessionTests.NewGame();
        JsonElement q = Quote(s, "alliance_quote", "{}");
        HasKeys(q, "ok reasonRu need have textRu");
        Assert.False(q.GetProperty("ok").GetBoolean());
        Assert.Equal("Такого правителя нет", q.GetProperty("reasonRu").GetString());
        Assert.Equal(JsonValueKind.Null, q.GetProperty("have").ValueKind);
        Assert.True(Targets(s, "eliminate").TryGetProperty("error", out _));
        Assert.True(Targets(s, "fly").TryGetProperty("error", out _));
    }

    [Fact]
    public void Diplomacy867_EveryIndependentRulerOnce_TheGreatArmyIsAThreat()
    {
        Session s = SessionTests.NewGame();
        List<JsonElement> rulers = Ask(s, "diplomacy").GetProperty("rulers").EnumerateArray().ToList();
        HashSet<ulong> expected = WarExt.IndependentRulers(s.World).Where((c) => c != s.Player).Select((c) => c.Packed).ToHashSet();
        Assert.Equal(rulers.Count, rulers.Select((r) => r.GetProperty("id").GetString()).Distinct().Count());
        Assert.Superset(expected, rulers.Select((r) => Pid(r.GetProperty("id")).Packed).ToHashSet());

        JsonElement mercia = rulers.First((r) => Pid(r.GetProperty("id")) == Holder(s, "cty.tamworth"));
        Assert.True(mercia.GetProperty("borders").GetBoolean());
        Assert.Equal("Мерсия", mercia.GetProperty("realmRu").GetString());
        Assert.Contains("король", mercia.GetProperty("titleRu").GetString());
        Assert.NotEmpty(mercia.GetProperty("opWhyRu").EnumerateArray());

        JsonElement host = rulers.Single((r) => r.GetProperty("host").GetBoolean());
        Assert.Equal("foe", host.GetProperty("group").GetString());
        Assert.Equal("Великое войско", host.GetProperty("realmRu").GetString());
        Assert.False(host.GetProperty("atWarWithUs").GetBoolean());
    }

    [Fact]
    public void Alliance_RefusalHasNumbers_AgreementMakesAPactAndAnAllyOnTheMap()
    {
        Session s = SessionTests.NewGame();
        WarExtRules x = s.Rules!.Ext;
        List<JsonElement> rulers = Ask(s, "diplomacy").GetProperty("rulers").EnumerateArray().ToList();
        JsonElement no = rulers.First((r) => r.GetProperty("opToUs").GetInt32() < x.AiAllianceAccept);
        string why = no.GetProperty("allianceCheck").GetProperty("reasonRu").GetString()!;
        Assert.Matches("не хочет: расположение [+−]?\\d+, нужно \\+25$", why);
        string rejected = s.Submit("{\"kind\":\"propose_alliance\",\"partner\":\"" + no.GetProperty("id").GetString() + "\"}");
        Assert.Contains("rejected", rejected);
        Assert.Contains("не хочет союза", rejected);

        // A ruler well disposed to us agrees, by the same check.
        CharacterId burgred = Holder(s, "cty.tamworth");
        s.World.Roleplay.SetRegard(burgred, s.Player, RegardKind.Sway, 40, s.World.Date.AddYears(1));
        JsonElement q = Quote(s, "alliance_quote", "{\"partner\":\"" + Id(burgred) + "\"}");
        Assert.True(q.GetProperty("ok").GetBoolean(), q.GetRawText());
        Assert.True(Ask(s, "diplomacy").GetProperty("badge").GetProperty("dot").GetBoolean());
        Assert.Contains("queued", s.Submit("{\"kind\":\"propose_alliance\",\"partner\":\"" + Id(burgred) + "\"}"));
        s.Advance(1);
        JsonElement d = Ask(s, "diplomacy");
        JsonElement ally = d.GetProperty("rulers").EnumerateArray().First();
        Assert.Equal(burgred, Pid(ally.GetProperty("id")));
        Assert.Equal("ally", ally.GetProperty("group").GetString());
        Assert.Equal("pact", ally.GetProperty("alliance").GetProperty("kind").GetString());
        Assert.Equal("Вы уже в союзе", ally.GetProperty("allianceCheck").GetProperty("reasonRu").GetString());
        Assert.Equal(1, d.GetProperty("summary").GetProperty("allies").GetInt32());
        JsonElement map = JsonDocument.Parse(s.State()).RootElement.GetProperty("map");
        Assert.Equal("ally", map.GetProperty("counties").EnumerateArray().First((c) => c.GetProperty("id").GetString() == "cty.tamworth").GetProperty("rel").GetString());

        // «У вас уже 4 союза»: the other rulers are refused by the count, not by the opinion.
        CharacterId cold = Pid(no.GetProperty("id"));
        List<CharacterId> rest = rulers.Select((r) => Pid(r.GetProperty("id"))).Where((c) => c != burgred && c != cold).ToList();
        for (int i = 1; i < x.AllianceMax; i++)
        {
            s.World.Wars.Ext.Alliances.Add(new AllianceRecord(s.Player, rest[i], i == 1, s.World.Date));
        }

        Assert.Equal("У вас уже 4 союза", Quote(s, "alliance_quote", "{\"partner\":\"" + Id(cold) + "\"}").GetProperty("reasonRu").GetString());
        Assert.Contains(Ask(s, "diplomacy").GetProperty("rulers").EnumerateArray(), (r) => r.GetProperty("alliance").ValueKind == JsonValueKind.Object && r.GetProperty("alliance").GetProperty("kind").GetString() == "marriage");
    }

    [Fact]
    public void Truce_War_Grievance_AndPaidPeace_AreShown()
    {
        Session s = SessionTests.NewGame();
        CharacterId gwent = WarQueries.TopLiege(s.World, Holder(s, "cty.gwent"));
        CharacterId mercia = Holder(s, "cty.tamworth");
        GameDate now = s.World.Date;
        s.World.Wars.Truces.Add(new Truce(s.Player, mercia, now.AddDays(100)));
        s.World.Wars.Ext.Grievances.Add(new Grievance(s.Player, mercia, now.AddYears(2)));
        s.World.Wars.Ext.Danegeld.Add(new DanegeldRecord(s.Player, mercia, now.AddYears(Math.Max(s.Rules!.Ext.DanegeldTruceYears, s.Rules.Ext.DanegeldMemoryYears))));
        JsonElement d = Ask(s, "diplomacy");
        CheckDiplomacy(d);
        JsonElement m = d.GetProperty("rulers").EnumerateArray().First((r) => Pid(r.GetProperty("id")) == mercia);
        Assert.Equal(now.AddDays(100).ToString(), m.GetProperty("truceUntil").GetString());
        Assert.True(m.GetProperty("grievance").GetBoolean());
        Assert.Equal("foe", m.GetProperty("group").GetString());
        Assert.Equal(1, m.GetProperty("danegeld").GetProperty("paidTimes").GetInt32());
        Assert.Equal(now.ToString(), m.GetProperty("danegeld").GetProperty("lastOn").GetString());
        Assert.Equal(1.5, m.GetProperty("danegeld").GetProperty("nextMult").GetDouble());
        Assert.Equal(1, d.GetProperty("summary").GetProperty("truces").GetInt32());
        Assert.True(d.GetProperty("badge").GetProperty("dot").GetBoolean());

        // «Как напасть?»: the named war is the one the county sheet lets us declare.
        JsonElement cb = d.GetProperty("rulers").EnumerateArray().First((r) => Pid(r.GetProperty("id")) == gwent).GetProperty("casusBelli");
        Assert.True(cb.GetProperty("any").GetBoolean());
        JsonElement open = Ask(s, "county", "{\"id\":\"" + cb.GetProperty("county").GetString() + "\"}").GetProperty("declare").EnumerateArray().First((x) => x.GetProperty("ok").GetBoolean());
        Assert.Contains("queued", s.Submit("{\"kind\":\"declare_war\",\"cb\":\"" + open.GetProperty("cb").GetString() + "\",\"target\":\"" + open.GetProperty("target").GetString() + "\"}"));
        s.Advance(1);
        d = Ask(s, "diplomacy");
        CheckDiplomacy(d);
        Assert.Equal(1, d.GetProperty("summary").GetProperty("wars").GetInt32());
        Assert.Equal(1, d.GetProperty("ourWars").GetArrayLength());
        JsonElement g = d.GetProperty("rulers").EnumerateArray().First((r) => Pid(r.GetProperty("id")) == gwent);
        Assert.True(g.GetProperty("atWarWithUs").GetBoolean());
        Assert.Equal("foe", g.GetProperty("group").GetString());
        Assert.Equal("Вы воюете друг с другом", g.GetProperty("allianceCheck").GetProperty("reasonRu").GetString());
        JsonElement map = JsonDocument.Parse(s.State()).RootElement.GetProperty("map");
        string id = d.GetProperty("ourWars")[0].GetProperty("id").GetString()!;
        Assert.True(map.GetProperty("wars").EnumerateArray().First((w) => w.GetProperty("id").GetString() == id).GetProperty("ours").GetBoolean());
    }

    [Fact]
    public void OtherWars_MatchTheMap_AndAreNotOurs()
    {
        Session s = SessionTests.NewGame();
        SessionTests.AdvanceThrough(s, GameDate.FromYmd(867, 5, 1).Days - s.World.Date.Days);
        JsonElement d = Ask(s, "diplomacy");
        CheckDiplomacy(d);
        List<JsonElement> map = JsonDocument.Parse(s.State()).RootElement.GetProperty("map").GetProperty("wars").EnumerateArray().ToList();
        Assert.NotEmpty(map);
        Assert.All(map, (w) => Assert.Equal(w.GetProperty("mine").GetBoolean(), w.GetProperty("ours").GetBoolean()));
        Assert.Equal(
            map.Where((w) => !w.GetProperty("ours").GetBoolean()).Select((w) => w.GetProperty("id").GetString()),
            d.GetProperty("otherWars").EnumerateArray().Select((w) => w.GetProperty("id").GetString()));
        Assert.Contains(d.GetProperty("otherWars").EnumerateArray(), (w) => w.GetProperty("attackerRu").GetString() == "Великое войско" || w.GetProperty("defenderRu").GetString() == "Великое войско");
    }

    [Theory]
    [InlineData("befriend")]
    [InlineData("sway")]
    [InlineData("find_secret")]
    [InlineData("undermine")]
    public void ChanceOfTheWizard_IsTheChanceAfterTheStart_AlsoForASuspiciousAndGuardedTarget(string scheme)
    {
        // Three kinds of target: an independent ruler, a suspicious one with a doubled guard, a person of the court.
        for (int n = 0; n < 3; n++)
        {
            Session s = SessionTests.NewGame();
            JsonElement groups = Targets(s, scheme).GetProperty("groups");
            JsonElement row = groups[n == 2 ? 0 : 2].GetProperty("rows")[0];
            CharacterId target = Pid(row.GetProperty("id"));
            if (n == 1)
            {
                int plain = row.GetProperty("riskPct").GetInt32();
                int bit = s.World.RpContent.Traits.All.ToList().FindIndex((t) => t.Id == "tr.cope_suspicious");
                Rp.SetBit(s.World, target, bit, true);
                Assert.True(Rp.HasTrait(s.World, target, "tr.cope_suspicious"));
                s.World.Roleplay.EnsureInner(target).GuardUntil = s.World.Date.AddYears(2);
                row = Rows(Targets(s, scheme)).First((r) => Pid(r.GetProperty("id")) == target);
                Assert.True(!SchemeKinds.IsHostile(SchemeKinds.IndexOf(scheme)) || row.GetProperty("riskPct").GetInt32() > plain || plain == 80);
            }

            CharacterId? third = scheme == "undermine" ? Pid(row.GetProperty("thirdOptions")[0].GetProperty("id")) : null;
            JsonElement f = Quote(s, "interaction", "{\"action\":\"sch." + scheme + "\",\"target\":\"" + Id(target) + "\",\"third\":" + (third == null ? "null" : "\"" + Id(third.Value) + "\"") + "}");
            Assert.Equal("scheme", f.GetProperty("verdict").GetString());
            Assert.Equal(row.GetProperty("chancePct").GetInt32(), f.GetProperty("chancePct").GetInt32());
            Assert.Equal(row.GetProperty("riskPct").GetInt32(), f.GetProperty("riskPct").GetInt32());
            Assert.DoesNotContain("≈ 0", f.GetRawText());
            NoLatin(f);

            Assert.Contains("queued", Start(s, scheme, target, third));
            s.Advance(1);
            JsonElement mine = Assert.Single(Ask(s, "rp.schemes").GetProperty("mine").EnumerateArray());
            Assert.Equal(row.GetProperty("chancePct").GetInt32(), mine.GetProperty("chancePct").GetInt32());
            SchemeRow started = Assert.Single(s.World.Roleplay.Schemes, (x) => x.Owner == s.Player);
            Assert.Equal(row.GetProperty("riskPct").GetInt32(), started.Risk);
            Assert.Equal(third ?? CharacterId.None, started.Third);
            Assert.DoesNotContain("≈ 0", mine.GetProperty("monthsLeftRu").GetString());
        }
    }

    [Fact]
    public void Sway_IsWithoutATerm_AndItsPromiseIsTrue()
    {
        Session s = SessionTests.NewGame();
        JsonElement row = Rows(Targets(s, "sway"))[0];
        Assert.Equal(JsonValueKind.Null, row.GetProperty("months").ValueKind);
        Assert.Equal("без срока — пока не бросите", row.GetProperty("monthsRu").GetString());
        CharacterId target = Pid(row.GetProperty("id"));
        JsonElement menu = Ask(s, "rp.interactions", "{\"target\":\"" + Id(target) + "\"}");
        Assert.DoesNotContain("\"0 мес.\"", menu.GetRawText());
        Assert.Contains("queued", Start(s, "sway", target));
        SessionTests.AdvanceThrough(s, 62);
        RegardRow sway = Assert.Single(s.World.Roleplay.Regards, (r) => r.From == target && r.To == s.Player && r.Kind == (byte)RegardKind.Sway);
        Assert.Equal(2 * SchemeSystem.SwayStep, sway.Value);
        JsonElement mine = Assert.Single(Ask(s, "rp.schemes").GetProperty("mine").EnumerateArray());
        Assert.Contains("queued", s.Submit("{\"kind\":\"scheme_decision\",\"scheme\":" + mine.GetProperty("id").GetInt32() + ",\"choice\":\"abandon\"}"));
        s.Advance(1);
        Assert.Empty(Ask(s, "rp.schemes").GetProperty("mine").EnumerateArray());
    }

    [Fact]
    public void Undermine_AsksForAThird_AndTheSlotIsNamedWhenBusy()
    {
        Session s = SessionTests.NewGame();
        JsonElement row = Targets(s, "undermine").GetProperty("groups")[1].GetProperty("rows")[0];
        CharacterId target = Pid(row.GetProperty("id"));
        Assert.True(row.GetProperty("ok").GetBoolean());
        JsonElement f = Quote(s, "interaction", "{\"action\":\"sch.undermine\",\"target\":\"" + Id(target) + "\"}");
        Assert.Equal("no", f.GetProperty("verdict").GetString());
        Assert.Contains("в чьих глазах", f.GetProperty("verdictRu").GetString());
        Assert.Contains("rejected", Start(s, "undermine", target));

        List<CharacterId> thirds = row.GetProperty("thirdOptions").EnumerateArray().Select((t) => Pid(t.GetProperty("id"))).ToList();
        Assert.DoesNotContain(target, thirds);
        Assert.DoesNotContain(s.Player, thirds);
        Assert.Contains("queued", Start(s, "sch.undermine", target, thirds[0]));
        s.Advance(1);
        JsonElement i = Ask(s, "rp.intrigue");
        CheckIntrigue(i);
        Assert.Equal(1, i.GetProperty("slots").GetProperty("hostile").GetProperty("used").GetInt32());
        Assert.Equal(0, i.GetProperty("slots").GetProperty("personal").GetProperty("used").GetInt32());
        foreach (JsonElement k in i.GetProperty("kinds").EnumerateArray())
        {
            Assert.Equal(!k.GetProperty("hostile").GetBoolean(), k.GetProperty("ok").GetBoolean());
        }

        f = Quote(s, "interaction", "{\"action\":\"sch.undermine\",\"target\":\"" + Id(target) + "\"}");
        Assert.Equal("Место недоброго замысла занято", f.GetProperty("verdictRu").GetString());
        Assert.All(Rows(Targets(s, "find_secret")), (r) => Assert.Equal("Место недоброго замысла занято", r.GetProperty("reasonRu").GetString()));
        Assert.All(Rows(Targets(s, Personal)), (r) => Assert.True(r.GetProperty("ok").GetBoolean()));
    }

    [Fact]
    public void Intrigue_DueDecisionsHooksOverUsAndKnownPlots_AreCountedInTheBadge()
    {
        Session s = SessionTests.NewGame();
        World w = s.World;
        CharacterId a = Pid(Targets(s, Personal).GetProperty("groups")[1].GetProperty("rows")[0].GetProperty("id"));
        CharacterId b = Pid(Targets(s, Personal).GetProperty("groups")[1].GetProperty("rows")[1].GetProperty("id"));
        Assert.Equal(0, Ask(s, "rp.intrigue").GetProperty("badge").GetProperty("count").GetInt32());

        // a plot nobody knows of stays hidden, a plot in our hands is shown
        w.Roleplay.Schemes.Add(new SchemeRow { Id = 901, Owner = a, Target = b, Kind = SchemeKinds.Conspiracy, Months = 10, Elapsed = 6 });
        Assert.Empty(Ask(s, "rp.intrigue").GetProperty("court").EnumerateArray());
        SecretRow plot = Secrets.Create(w, a, SecretKinds.Plot);
        plot.AddKnower(s.Player);
        w.Roleplay.Schemes.Add(new SchemeRow { Id = 902, Owner = s.Player, Target = b, Kind = SchemeKinds.Befriend, Months = 6, Elapsed = 3, Midpoint = 1 });
        w.Roleplay.Hooks.Add(new HookRow { Holder = b, Over = s.Player });
        JsonElement i = Ask(s, "rp.intrigue");
        CheckIntrigue(i);
        JsonElement court = Assert.Single(i.GetProperty("court").EnumerateArray());
        HasKeys(court, "owner ownerRu target targetRu kindRu progressPct");
        Assert.Equal(60, court.GetProperty("progressPct").GetInt32());
        Assert.Equal(b, Pid(Assert.Single(i.GetProperty("hooksOverMe").EnumerateArray()).GetProperty("holder").GetProperty("id")));
        Assert.Equal(new[] { "scheme_mid", "secret" }, i.GetProperty("due").EnumerateArray().Select((x) => x.GetProperty("type").GetString()));
        Assert.Equal(902, i.GetProperty("due")[0].GetProperty("schemeId").GetInt32());
        Assert.Equal(plot.Id, i.GetProperty("due")[1].GetProperty("secretId").GetInt32());
        Assert.Equal(2, i.GetProperty("badge").GetProperty("count").GetInt32());
        Assert.Contains("queued", s.Submit("{\"kind\":\"scheme_decision\",\"scheme\":902,\"choice\":\"wait\"}"));
        Assert.Contains("queued", s.Submit("{\"kind\":\"secret_decision\",\"secret\":" + plot.Id + ",\"choice\":\"keep\"}"));
        s.Advance(1);
        Assert.Equal(0, Ask(s, "rp.intrigue").GetProperty("badge").GetProperty("count").GetInt32());
    }

    [Fact]
    public void WithoutASpymaster_ThereIsNobodyToListen()
    {
        Session s = SessionTests.NewGame();
        ref RulerRow r = ref s.World.Rulers.Get(s.Player);
        r.SetSeat(CouncilSeatKind.Spymaster, default);
        JsonElement i = Ask(s, "rp.intrigue");
        CheckIntrigue(i);
        Assert.Equal(JsonValueKind.Null, i.GetProperty("spymaster").ValueKind);
        Assert.StartsWith("Некому слушать", i.GetProperty("againstEmptyRu").GetString());
        Assert.StartsWith("Некому слушать", Ask(s, "rp.schemes").GetProperty("againstEmptyRu").GetString());
        Assert.False(i.GetProperty("badge").GetProperty("dot").GetBoolean());
        s.World.Roleplay.Schemes.Add(new SchemeRow { Id = 903, Owner = Holder(s, "cty.tamworth"), Target = s.Player, Kind = SchemeKinds.Undermine, Months = 9, Elapsed = 6 });
        JsonElement x = Assert.Single(Ask(s, "rp.intrigue").GetProperty("against").EnumerateArray());
        Assert.Contains("место Соглядатая пусто", x.GetProperty("whyRu").GetString());
        Assert.False(x.GetProperty("ownerKnown").GetBoolean());
        Assert.Equal(0, Ask(s, "rp.intrigue").GetProperty("badge").GetProperty("count").GetInt32());
    }

    [Fact]
    public void Defence_IsTheSimsOwnSum()
    {
        Session s = SessionTests.NewGame();
        int before = Ask(s, "rp.intrigue").GetProperty("defence").GetProperty("value").GetInt32();
        CharacterRow me = s.World.Characters.Get(s.Player);
        Assert.Equal(me.Intrigue + 10, before);
        s.World.Roleplay.EnsureInner(s.Player).GuardUntil = s.World.Date.AddYears(2);
        JsonElement d = Ask(s, "rp.intrigue").GetProperty("defence");
        Assert.Equal(before + 15, d.GetProperty("value").GetInt32());
        Assert.Equal(SchemeSystem.DefenceOf(s.World, s.Player).Total, d.GetProperty("value").GetInt32());
        SchemeRow draft = SchemeSystem.Draft(s.World, Holder(s, "cty.tamworth"), s.Player, CharacterId.None, SchemeKinds.FindSecret);
        Assert.Equal(before + 15, draft.Defence);
    }
}
