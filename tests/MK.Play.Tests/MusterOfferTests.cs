using System.Text.Json.Nodes;
using MK.Core;
using MK.Core.Entities;
using MK.Play;
using MK.Sim;
using MK.Sim.Economy;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play.Tests;

/// <summary>
/// 23 §2.2, §7.3, package И1а: the offer to call the banners at every start and turn of a war, in the windows and toasts that
/// were there before; the sign of the war strip; the fog over the men of the enemy; not one new autopause.
/// </summary>
public class MusterOfferTests : IClassFixture<WorldBattleTests.War>
{
    private readonly WorldBattleTests.War _war;

    public MusterOfferTests(WorldBattleTests.War war)
    {
        _war = war;
    }

    private static string H(ulong id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static JsonNode P(string json) => JsonNode.Parse(json)!;

    private static JsonNode Offer(Session s, string args = "{}") => P(s.Query("muster_offer", args));

    private static int I(JsonNode? n) => n!.GetValue<int>();

    private static bool B(JsonNode? n) => n!.GetValue<bool>();

    private static string T(JsonNode? n) => n!.GetValue<string>();

    private static IEnumerable<JsonNode> Events(JsonNode step) => step["events"]!.AsArray().Select(e => e!);

    private static JsonNode One(JsonNode step, string kind) => Assert.Single(Events(step), e => T(e["kind"]) == kind);

    private static JsonNode Sign(JsonNode state) => state["map"]!["me"]!["muster"]!;

    private static CharacterId Who(Session s, string id) => s.Loaded.Character(id);

    private static CountyId OwnCounty(Session s)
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

    /// <summary>Мерсия объявляет нам войну за наш край: the real declaration, told by the next day.</summary>
    private static WarId MercianWar(Session s) => WarDiplomacy.Declare(
        s.World, s.Balance, s.Balance.War!, Who(s, "ch.burgred"), CasusBelli.Conquest, s.World.Counties.Get(OwnCounty(s)).Title, s.Player);

    /// <summary>The option that calls, with its men, its days and its price.</summary>
    private static JsonNode Living(JsonNode offer)
    {
        Assert.True(B(offer["show"]), offer.ToJsonString());
        Assert.True(B(offer["can"]));
        Assert.Null(offer["whyNotRu"]);
        JsonNode all = Assert.Single(offer["options"]!.AsArray())!;
        Assert.Equal("all", T(all["who"]));
        Assert.True(I(all["men"]) > 0);
        Assert.InRange(I(all["firstDays"]), 1, I(all["lastDays"]));
        return all;
    }

    [Fact]
    public void MusterOffer_HasForcesCostAndDays()
    {
        Session s = SessionTests.NewGame();
        WarId war = MercianWar(s);
        s.Advance(1);
        JsonNode q = Offer(s, "{\"war\":\"" + H(war.Packed) + "\"}");
        JsonNode all = Living(q);
        MusterStatus st = Mobilization.Status(s.World, s.Balance, s.Balance.War!, s.Player);
        var plan = new List<MusterPlanRow>();
        Mobilization.Plan(s.World, s.Balance, s.Balance.War!, s.Player, plan);
        Assert.Equal(st.Home, I(q["home"]!["men"]));

        // «в поле» — the men of every army of ours, the household too: the levy alone (st.Field) is none of them yet
        int inField = 0;
        foreach (ArmyId id in s.World.Armies)
        {
            ArmyRow a = s.World.Armies.Get(id);
            inField += a.Owner == s.Player ? a.Men + ArmyUnits.PendingMen(s.World, id, -1) : 0;
        }

        Assert.Equal(0, st.Field);
        Assert.True(inField > 0);
        Assert.Equal(inField, I(q["field"]!["men"]));
        Assert.Equal(plan.Count, I(q["home"]!["shires"]));
        Assert.Equal(plan.Sum(r => r.Men), I(all["men"]));
        Assert.Equal(st.Home, I(all["men"]));
        Assert.Equal(plan.Min(r => r.Days), I(all["firstDays"]));
        Assert.Equal(plan.Max(r => r.Days), I(all["lastDays"]));
        Assert.Equal("Созвать всех", T(all["nameRu"]));
        decimal cost = all["goldPerMonth"]!.GetValue<decimal>();
        Assert.InRange(cost, 0.1m, 100m);

        // the purse: months while it melts (the pay less the income of today); an income that covers the pay is said in words
        decimal income = q["incomeMonth"]!.GetValue<decimal>();
        if (all["monthsAffordable"] == null)
        {
            Assert.True(income >= cost - 0.1m, "income " + income + ", pay " + cost);
            Assert.Equal("Доход покрывает плату", T(all["purseRu"]));
        }
        else
        {
            Assert.True(income <= cost + 0.1m, "income " + income + ", pay " + cost);
            Assert.Null(all["purseRu"]);
            Assert.InRange(I(all["monthsAffordable"]), 0, (int)(q["treasury"]!.GetValue<decimal>() / Math.Max(0.01m, cost - income - 0.11m)) + 1);
        }
        Assert.Equal("Идёт война", T(q["causeRu"]));
        Assert.Equal(s.TitleName(s.World.Wars.Wars.Get(war).Target), T(q["stakeRu"]));
        Assert.StartsWith("Срок фирда ", T(q["serveRu"]));
        Assert.StartsWith("Идёт война. В поле " + inField + ", дома ", T(q["textRu"]));

        // not before И3
        Assert.Null(all["chance"]);
        Assert.Null(q["noMusterRu"]);

        // called: the next offer is a «Подмога», and there is nobody to call
        Assert.Contains("queued", s.Submit("{\"kind\":\"raise_army\",\"who\":\"all\"}"));
        s.Advance(1);
        q = Offer(s);
        Assert.False(B(q["show"]));
        Assert.Null(q["options"]![0]!["monthsAffordable"]);
        Assert.Equal("Созвать подмогу", T(q["options"]![0]!["nameRu"]));
        Assert.True(I(q["field"]!["men"]) >= st.Home);
        Assert.False(B(Sign(P(s.State()))["show"]));
    }

    [Fact]
    public void Commands_RefuseInRussian()
    {
        Session s = SessionTests.NewGame();
        string R(string cmd)
        {
            JsonNode a = P(s.Submit(cmd));
            Assert.Equal("rejected", T(a["status"]));
            return T(a["reason"]);
        }

        Assert.StartsWith("Пока мир", R("{\"kind\":\"raise_army\",\"who\":\"all\"}"));
        MercianWar(s);
        Assert.Equal("Такого зова нет", R("{\"kind\":\"raise_army\",\"who\":\"near\"}"));
        Assert.Equal("Такого зова нет", R("{\"kind\":\"declare_war\",\"cb\":\"Subjugation\",\"target\":\"cty.gwent\",\"muster\":\"near\"}"));
        Assert.Contains("queued", s.Submit("{\"kind\":\"raise_army\"}"));
        s.Advance(1);
        Assert.Equal("Звать некого: все уже в поле или не вернулись", R("{\"kind\":\"raise_army\",\"who\":\"all\"}"));
        Assert.Equal("В одном войске столько карт не поместится", Ru.Reason("too many cards"));
        Assert.DoesNotMatch("\\d|двенадцат", Ru.Reason("too many cards")); // the number lives in units.yaml → muster.max_cards
        Assert.Equal("В Запасе слишком много карт", Ru.Reason("too many cards in the reserve"));
    }

    [Fact]
    public void MusterOffer_HidesNumbersOfRumouredEnemy()
    {
        Session s = SessionTests.NewGame();
        World w = s.World;
        CharacterId foe = Who(s, "ch.burgred");
        WarId war = MercianWar(s);
        Mobilization.Raise(w, s.Balance, s.Balance.War!, foe);
        List<ArmyId> his = Armies(w, foe);
        Assert.NotEmpty(his);
        string args = "{\"war\":\"" + H(war.Packed) + "\"}";

        // on our land: counted to a man, and he is here
        CountyId home = OwnCounty(s);
        Put(w, his, home);
        JsonNode e = Offer(s, args)["enemy"]!;
        Assert.True(B(e["known"]));
        Assert.Equal(s.Name(foe), T(e["nameRu"]));
        // all his armies the map shows, together — not the biggest of them given out for the whole
        Assert.Equal(his.Sum(a => w.Armies.Get(a).Men + ArmyUnits.PendingMen(w, a, -1)), I(e["men"]));
        Assert.True(his.Count < 2 || I(e["men"]) > his.Max(a => w.Armies.Get(a).Men + ArmyUnits.PendingMen(w, a, -1)));
        Assert.Equal(0, I(e["daysToUs"]));
        Assert.StartsWith("стоят в графстве ", T(e["whereRu"]));
        Assert.Null(e["menTextRu"]);

        // every county of the map: the offer tells no more than the map does
        int hidden = 0, rounded = 0;
        foreach (CountyId c in w.Counties)
        {
            Put(w, his, c);
            e = Offer(s, args)["enemy"]!;
            JsonNode[] seen = P(s.State())["map"]!["armies"]!.AsArray().Select(a => a!).Where(a => his.Any(h => H(h.Packed) == T(a["id"]))).ToArray();
            if (seen.Any(a => T(a["vis"]) == "exact"))
            {
                Assert.NotNull(e["men"]);
                continue;
            }

            Assert.Null(e["men"]);
            if (seen.Any(a => T(a["vis"]) == "seen"))
            {
                rounded++;
                Assert.Matches("^У врага около [\\d\\s\u00a0\u202f]*[05]00 воинов$", T(e["menTextRu"]));
                continue;
            }

            hidden++;
            Assert.False(B(e["known"]));
            Assert.Equal("Сколько у врага воинов, неизвестно", T(e["menTextRu"]));
            Assert.Null(e["whereRu"]);
            Assert.Null(e["daysToUs"]);
        }

        Assert.True(hidden > 0 && rounded > 0, hidden + " / " + rounded);
    }

    /// <summary>A neighbour king on the day of the war: his court on the map is not given out for all he has.</summary>
    [Fact]
    public void MusterOffer_NeighbourKing_PartIsNotTheWhole()
    {
        Session s = SessionTests.NewGame();
        World w = s.World;
        CharacterId foe = Who(s, "ch.burgred");
        WarId war = MercianWar(s);
        string args = "{\"war\":\"" + H(war.Packed) + "\"}";
        List<ArmyId> court = Armies(w, foe);
        Assert.NotEmpty(court);
        Put(w, court, OwnCounty(s));
        int onMap = court.Sum(a => w.Armies.Get(a).Men + ArmyUnits.PendingMen(w, a, -1));
        int levy = Mobilization.CallableLevy(w, s.Balance, s.Balance.War!, foe);
        Assert.True(levy > onMap, "his levy at home: " + levy + ", on the map: " + onMap);

        JsonNode e = Offer(s, args)["enemy"]!;
        Assert.Equal(onMap, I(e["men"]));
        Assert.Equal("Ополчение врага ещё дома", T(e["restRu"]));
        Assert.DoesNotMatch("\\d", T(e["restRu"])); // the fog gives no number of the men at home

        // The window «Война!» of the next day carries the same line.
        JsonNode declared = One(P(s.Advance(1)), "war_declared");
        Put(w, Armies(w, foe), OwnCounty(s));
        Assert.Equal("Ополчение врага ещё дома", T(P(s.Query("muster_offer", args))["enemy"]!["restRu"]));
        Assert.True(declared["muster"]!["enemy"]!.AsObject().ContainsKey("restRu"));

        // He calls his banners: the men on the road are counted with the rest, and nothing is left to add.
        if (Mobilization.CheckRaise(w, s.Balance, s.Balance.War!, foe) == null)
        {
            Mobilization.Raise(w, s.Balance, s.Balance.War!, foe);
        }

        List<ArmyId> his = Armies(w, foe);
        Put(w, his, OwnCounty(s));
        e = Offer(s, args)["enemy"]!;
        Assert.Equal(his.Sum(a => w.Armies.Get(a).Men + ArmyUnits.PendingMen(w, a, -1)), I(e["men"]));
        Assert.True(I(e["men"]) > onMap);
        Assert.Null(e["restRu"]);
        Assert.StartsWith("стоят в графстве ", T(e["whereRu"]));

        // His armies stand apart: the place is of the biggest of them, and it says so.
        if (his.Count > 1)
        {
            CountyId other = CountyId.None;
            foreach (CountyId c in w.Counties)
            {
                if (c != OwnCounty(s) && WarQueries.CountyHolder(w, c) == s.Player && w.Counties.Get(c).Tenure == CountyTenure.Direct)
                {
                    other = c;
                    break;
                }
            }

            Put(w, new List<ArmyId> { his[0] }, other);
            e = Offer(s, args)["enemy"]!;
            Assert.StartsWith("больше всего — в графстве ", T(e["whereRu"]));
        }
    }

    /// <summary>Nobody at home: the host does not offer a call that would bring no one.</summary>
    [Fact]
    public void MusterOffer_NobodyAtHome_CannotCall()
    {
        Session s = SessionTests.NewGame();
        World w = s.World;
        MercianWar(s);
        s.Advance(1);
        w.Rulers.Get(s.Player).LevyLost = Mobilization.RealmLevyMen(w, s.Balance, s.Balance.War!, s.Player);
        Assert.Contains(Armies(w, s.Player), a => (w.Armies.Get(a).Flags & ArmyFlags.Household) != 0);
        JsonNode q = Offer(s);
        Assert.False(B(q["can"]));
        Assert.False(B(q["show"]));
        Assert.Equal("Звать некого: все уже в поле или не вернулись", T(q["whyNotRu"]));
        Assert.Equal(0, I(q["options"]![0]!["men"]));
        Assert.Null(q["options"]![0]!["monthsAffordable"]);
        Assert.Null(q["options"]![0]!["purseRu"]);
        JsonNode r = P(s.Submit("{\"kind\":\"raise_army\",\"who\":\"all\"}"));
        Assert.Equal("rejected", T(r["status"]));
        Assert.Equal("Звать некого: все уже в поле или не вернулись", T(r["reason"]));
        Assert.False(B(Sign(P(s.State()))["show"]));
    }

    private static List<ArmyId> Armies(World w, CharacterId owner)
    {
        var list = new List<ArmyId>();
        foreach (ArmyId a in w.Armies)
        {
            if (w.Armies.Get(a).Owner == owner)
            {
                list.Add(a);
            }
        }

        return list;
    }

    private static void Put(World w, List<ArmyId> armies, CountyId at)
    {
        foreach (ArmyId id in armies)
        {
            ref ArmyRow a = ref w.Armies.Get(id);
            a.Location = at;
            a.NextCounty = CountyId.None;
            a.Order = ArmyOrder.None;
        }
    }

    /// <summary>The rows 1, 2, 4, 5, 9, 11, 12 and 14 of 23 §2.2, each by its own event of the host.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(14)]
    public void Offer_ForEveryWarStart(int row)
    {
        Session s = SessionTests.NewGame();
        World w = s.World;
        CharacterId foe = Who(s, "ch.burgred");
        switch (row)
        {
            case 1:
                {
                    WarId war = MercianWar(s);
                    JsonNode e = One(P(s.Advance(1)), "war_declared");
                    Assert.Equal("pause", T(e["mode"]));
                    Assert.Equal(H(war.Packed), T(e["war"]));
                    Living(e["muster"]!);
                    Assert.NotNull(e["muster"]!["stakeRu"]);
                    Assert.Equal(s.Name(foe), T(e["muster"]!["enemy"]!["nameRu"]));
                    Assert.DoesNotContain("сходится", T(e["text"])); // nobody is called yet
                    break;
                }

            case 2:
                {
                    JsonNode q = Offer(s, "{\"cb\":\"Subjugation\",\"target\":\"cty.gwent\"}");
                    int men = I(Living(q)["men"]);
                    Assert.NotNull(q["enemy"]!["nameRu"]);
                    Assert.Null(q["stakeRu"]);
                    Assert.Contains("queued", s.Submit("{\"kind\":\"declare_war\",\"cb\":\"Subjugation\",\"target\":\"cty.gwent\",\"muster\":\"all\"}"));
                    s.Advance(1);
                    Assert.True(w.Wars.IsAtWar(s.Player));
                    Assert.Equal(men, w.Rulers.Get(s.Player).RaisedLevy);

                    // a word without the call: the war, and the sign stands
                    Session b = SessionTests.NewGame();
                    b.Submit("{\"kind\":\"declare_war\",\"cb\":\"Subjugation\",\"target\":\"cty.gwent\"}");
                    JsonNode step = P(b.Advance(1));
                    Assert.Equal(0, b.World.Rulers.Get(b.Player).RaisedLevy);
                    Assert.True(B(Sign(step)["show"]));
                    break;
                }

            case 4:
                {
                    // Burgred is attacked and sends for us: the «Весть» of 868 with its option «join_war».
                    WarDiplomacy.Declare(w, s.Balance, s.Balance.War!, Who(s, "ch.rhodri_mawr"), CasusBelli.Conquest, w.Characters.Get(foe).PrimaryTitle, foe);
                    EventDef d = w.EventCatalog.Defs.Single(x => x.Id == "ev.h_burgred_call_868");
                    w.Events.Active.Add(new EventInstance { Id = 4001, Def = d.Key, Owner = s.Player, Fired = w.Date, Expires = w.Date.AddDays(40) });
                    int join = d.Options.FindIndex(o => o.Effects.Any(t => t.Kind == "join_war"));
                    JsonNode e = Events(P(s.Advance(1))).Single(x => T(x["kind"]) == "event" && I(x["instance"]) == 4001);
                    Assert.Equal("pause", T(e["mode"]));
                    JsonNode card = P(s.Query("events", "{}")).AsArray().Single(x => I(x!["instance"]) == 4001)!;
                    Assert.Equal(d.Options.Count, card["options"]!.AsArray().Count);
                    foreach (JsonArray options in new[] { e["options"]!.AsArray(), card["options"]!.AsArray() })
                    {
                        for (int i = 0; i < options.Count; i++)
                        {
                            Assert.Equal(d.Options[i].LabelRu, T(options[i]!["labelRu"]));
                            if (i != join)
                            {
                                Assert.Null(options[i]!["muster"]);
                                continue;
                            }

                            Assert.Equal("Вступить и созвать всех", T(options[i]!["musterOptionRu"]));
                            Living(options[i]!["muster"]!);
                            Assert.Equal("Идёт война союзника", T(options[i]!["muster"]!["causeRu"]));
                            Assert.Null(options[i]!["muster"]!["enemy"]);
                        }
                    }

                    // the two orders of the button, in a row
                    Assert.Contains("queued", s.Submit("{\"kind\":\"choose_event_option\",\"instance\":4001,\"option\":" + join + "}"));
                    s.Advance(1);
                    Assert.True(w.Wars.IsAtWar(s.Player));
                    Assert.Contains("queued", s.Submit("{\"kind\":\"raise_army\",\"who\":\"all\"}"));
                    break;
                }

            case 5:
                {
                    MercianWar(s);
                    s.Advance(1);
                    Mobilization.Raise(w, s.Balance, s.Balance.War!, foe);
                    Put(w, Armies(w, foe), OwnCounty(s));
                    JsonNode[] near = Events(P(s.Advance(1))).Where(e => T(e["kind"]) == "enemy_near").ToArray();
                    Assert.NotEmpty(near);
                    Assert.All(near, e =>
                    {
                        Living(e["muster"]!);
                        Assert.Equal("pause", T(e["mode"]));
                        Assert.Null(e["keep"]); // a window needs no leave to stay
                        int men = I(e["muster"]!["enemy"]!["men"]);
                        Assert.Contains("(" + Ru.Men(men) + ")", T(e["text"]));
                    });
                    break;
                }

            case 9:
                Rebellion(s, out _);
                Living(One(P(s.Advance(1)), "war_declared")["muster"]!);
                break;
            case 11:
                {
                    // the played war: every report of a lost battle with the war going on and men at home
                    JsonNode[] reports = _war.Steps.SelectMany(Events).Where(e => T(e["kind"]) == "battle_report").ToArray();
                    Assert.Contains(reports, e => e["musterAgain"] != null);
                    Assert.All(reports, e =>
                    {
                        if (B(e["won"]))
                        {
                            Assert.Null(e["musterAgain"]);
                        }

                        if (e["musterAgain"] is JsonNode again)
                        {
                            Assert.True(B(again["show"]));
                            Assert.Matches("^Дома ещё [\\d\u00a0\u202f]+ воин(а|ов)?$", T(again["textRu"]));
                            Assert.Equal(I(again["homeMen"]), int.Parse(string.Concat(T(again["textRu"]).Where(char.IsAsciiDigit))));
                            Assert.Equal(I(again["homeMen"]), I(e["muster"]!["home"]!["men"]));
                            Living(e["muster"]!);
                            Assert.Null(e["muster"]!["enemy"]);
                        }
                    });
                    break;
                }

            case 12:
                {
                    WarId war = MercianWar(s);
                    s.Advance(1);
                    foreach (WarEventKind k in new[] { WarEventKind.SiegeStarted, WarEventKind.Occupied })
                    {
                        w.Wars.Log.Add(new WarEvent(w.Date, k, war, OwnCounty(s), foe, s.Player, Fx.Zero));
                        JsonNode e = One(P(s.Advance(1)), "occupied");
                        Assert.Equal("toast", T(e["mode"]));
                        Living(e["muster"]!);
                    }

                    break;
                }

            default:
                MercianWar(s);
                s.Advance(1);
                Living(Die(s)["muster"]!);
                break;
        }

        // wherever the offer came from, the sign keeps it while the men are at home
        if (row != 2 && row != 11)
        {
            Assert.Equal(B(Offer(s)["show"]), B(Sign(P(s.State()))["show"]));
            Assert.True(B(Sign(P(s.State()))["show"]));
        }
    }

    private static WarId Rebellion(Session s, out CharacterId rebel)
    {
        World w = s.World;
        rebel = CharacterId.None;
        foreach (CharacterId v in w.Indexes.VassalsOf(w, s.Player))
        {
            rebel = rebel.IsNone && VassalContracts.LevyShare(w, s.Balance, s.Balance.War!, v, s.Player, w.Rulers.Get(s.Player).TaxLevel) > Fx.Zero && Mobilization.RealmLevyMen(w, s.Balance, s.Balance.War!, v) > 0 ? v : rebel;
        }

        Assert.False(rebel.IsNone, "no vassal to rise");
        return WarDiplomacy.Declare(w, s.Balance, s.Balance.War!, rebel, CasusBelli.Independence, w.Characters.Get(s.Player).PrimaryTitle, s.Player);
    }

    private static JsonNode Die(Session s)
    {
        LifeRules.Kill(s.World, s.Player, s.World.Date, LifeEventKind.Death, s.World.LifeLog, s.Balance);
        for (int day = 0; day < 3; day++)
        {
            JsonNode? e = Events(P(s.Advance(1))).FirstOrDefault(x => T(x["kind"]) == "death" && x["handover"] != null);
            if (e != null)
            {
                return e;
            }
        }

        throw new InvalidOperationException("no window of the death");
    }

    [Fact]
    public void Offer_VassalRebellion()
    {
        Session s = SessionTests.NewGame();
        int before = I(Offer(s)["home"]!["men"]);
        WarId war = Rebellion(s, out CharacterId rebel);
        Assert.True(WarQueries.InRealmOf(s.World, rebel, s.Player)); // he stays in the realm until the war ends
        JsonNode e = One(P(s.Advance(1)), "war_declared");
        Assert.Equal("Война!", T(e["title"]));
        Assert.Equal(s.Name(rebel) + " объявил нам войну (за независимость).", T(e["text"]));
        Assert.Equal(H(war.Packed), T(e["war"]));
        JsonNode m = e["muster"]!;
        Living(m);
        Assert.Equal("независимость", T(m["stakeRu"]));
        Assert.Equal(s.Name(rebel), T(m["enemy"]!["nameRu"]));
        Assert.Equal("не придут: люди мятежника", T(m["home"]!["absentRu"]));
        Assert.True(I(m["home"]!["men"]) < before);

        // told once; our own declaration is no window
        Assert.DoesNotContain(Events(P(s.Advance(1))), x => T(x["kind"]) == "war_declared");
        Session own = SessionTests.NewGame();
        own.Submit("{\"kind\":\"declare_war\",\"cb\":\"Subjugation\",\"target\":\"cty.gwent\"}");
        JsonNode step = P(own.Advance(1));
        Assert.True(own.World.Wars.IsAtWar(own.Player));
        Assert.DoesNotContain(Events(step), x => T(x["kind"]) == "war_declared");
    }

    [Fact]
    public void Offer_HeirInheritsWar()
    {
        Session s = SessionTests.NewGame();
        CharacterId father = s.Player;
        MercianWar(s);
        s.Advance(1);
        JsonNode e = Die(s);
        Assert.NotEqual(father, s.Player);
        Assert.True(s.World.Wars.IsAtWar(s.Player));
        JsonNode m = e["muster"]!;
        Living(m);
        Assert.Equal("Вам досталась война с Бургредом", T(m["causeRu"]));
        Assert.True(B(Sign(P(s.State()))["show"]));

        // in peace the window of the death is as it was
        Assert.Null(Die(SessionTests.NewGame())["muster"]);
    }

    [Fact]
    public void Offer_StaysAfterLater()
    {
        Session s = SessionTests.NewGame();
        MercianWar(s);
        JsonNode sign = Sign(P(s.Advance(1)));
        Assert.True(B(sign["show"]));
        Assert.True(B(sign["pulse"]));
        Assert.Equal("Идёт война", T(sign["causeRu"]));

        // «Позже» is no order: the sign stands day after day and does not blink again
        for (int day = 0; day < 20; day++)
        {
            sign = Sign(P(s.Advance(1)));
            Assert.True(B(sign["show"]));
            Assert.False(B(sign["pulse"]));
            Assert.Equal(Mobilization.Status(s.World, s.Balance, s.Balance.War!, s.Player).Home, I(sign["homeMen"]));
        }

        Session again = Session.Load(Path.Combine(SessionTests.RepoRoot, "content"), Path.Combine(SessionTests.RepoRoot, "balance"), SessionTests.NewGame().Save(), out bool ok);
        Assert.True(ok);
        Assert.False(B(Sign(P(again.State()))["show"]));

        s.Submit("{\"kind\":\"raise_army\",\"who\":\"all\"}");
        Assert.False(B(Sign(P(s.Advance(1)))["show"]));
    }

    [Fact]
    public void Offer_NotShownInPeace()
    {
        Session s = SessionTests.NewGame();
        for (int day = 0; day < 40; day++)
        {
            JsonNode step = P(s.Advance(1));
            Assert.False(s.World.Wars.IsAtWar(s.Player));
            Assert.False(B(Sign(step)["show"]));
            Assert.False(B(Sign(step)["pulse"]));
            Assert.All(Events(step), e => Assert.Null(e["muster"]));
        }

        JsonNode q = Offer(s);
        Assert.False(B(q["show"]));
        Assert.False(B(q["can"]));
        Assert.StartsWith("Пока мир", T(q["whyNotRu"]));
        Assert.Null(q["causeRu"]);
        Assert.Null(q["enemy"]);
        Assert.True(I(q["home"]!["men"]) > 0);
    }

    [Fact]
    public void Offer_ToastIsKept()
    {
        Session s = SessionTests.NewGame();
        WarId war = MercianWar(s);
        s.Advance(1);
        CharacterId foe = Who(s, "ch.burgred");
        JsonNode Occupied(WarId of)
        {
            s.World.Wars.Log.Add(new WarEvent(s.World.Date, WarEventKind.Occupied, of, OwnCounty(s), foe, s.Player, Fx.Zero));
            return One(P(s.Advance(1)), "occupied");
        }

        JsonNode e = Occupied(war);
        Assert.NotNull(e["muster"]);
        Assert.True(B(e["keep"]));
        Assert.Equal("muster", T(e["keepWhile"]));

        // a raid is not a war, and with nobody at home there is no offer: the toast goes by as before
        e = Occupied(WarId.None);
        Assert.Null(e["muster"]);
        Assert.Null(e["keep"]);
        s.Submit("{\"kind\":\"raise_army\"}");
        s.Advance(1);
        e = Occupied(war);
        Assert.Null(e["muster"]);
        Assert.Null(e["keep"]);

        // the window turned into a toast by the settings stays too; and no toast of a whole war carries the offer without it
        Session t = SessionTests.NewGame();
        t.Configure("{\"war_declared\":\"toast\"}");
        MercianWar(t);
        e = One(P(t.Advance(1)), "war_declared");
        Assert.Equal("toast", T(e["mode"]));
        Assert.True(B(e["keep"]));
        Assert.All(_war.Steps.SelectMany(Events).Where(x => x["muster"] != null), x => Assert.Equal(T(x["mode"]) == "toast", x["keep"] != null));
    }

    /// <summary>
    /// 23 §2.2: the offer lives in the windows that were. The kinds that stop the clock are those of before, and each stands for
    /// what it stood for: a war declared on our realm from outside. The risings of vassals are a line of their own.
    /// </summary>
    [Fact]
    public void NoNewAutopause()
    {
        string[] pauses = { "event", "war_declared", "battle_start", "plot_found", "offer", "death", "battle", "battle_report", "battle_round", "siege_fork", "supply_red", "enemy_near", "raid" };
        JsonObject modes = P(SessionTests.NewGame().Query("settings", "{}")).AsObject();
        Assert.Equal(pauses.OrderBy(k => k, StringComparer.Ordinal), modes.Where(m => T(m.Value) == "pause").Select(m => m.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(30, modes.Count);

        // The played war: the windows of war counted against the log of the sim.
        Assert.All(_war.Steps.SelectMany(Events).Where(e => T(e["mode"]) == "pause"), e => Assert.Contains(T(e["kind"]), pauses));
        int told = 0, outside = 0, risings = 0;
        for (ulong seed = 867; seed < 870; seed++)
        {
            Session s = SessionTests.NewGame(seed);
            int cursor = s.World.Wars.Log.Events.Count;
            for (int day = 0; day < 1500 && !s.GameOver; day++)
            {
                JsonNode step = P(s.Advance(1));
                told += Events(step).Count(e => T(e["kind"]) == "war_declared");
                for (; cursor < s.World.Wars.Log.Events.Count; cursor++)
                {
                    WarEvent e = s.World.Wars.Log.Events[cursor];
                    if (e.Kind != WarEventKind.Declared || !WarQueries.InRealmOf(s.World, e.B, s.Player) || e.A == s.Player)
                    {
                        continue;
                    }

                    outside += WarQueries.InRealmOf(s.World, e.A, s.Player) ? 0 : 1;
                    risings += WarQueries.InRealmOf(s.World, e.A, s.Player) && e.B == s.Player ? 1 : 0;
                }
            }
        }

        Assert.True(outside > 0);
        Assert.Equal(outside + risings, told);
    }

    /// <summary>The page is drawn by <c>muster-sample.json</c>: the host answers with the same keys of the same types.</summary>
    [Fact]
    public void Sample_IsTheAnswerOfTheHost()
    {
        JsonNode sample = P(File.ReadAllText(Path.Combine(SessionTests.RepoRoot, "docs", "play", "js", "war", "muster-sample.json")));
        JsonNode ev = sample["events"]!;
        Session s = SessionTests.NewGame();
        Same(sample["muster_offer_declare"]!, Offer(s, "{\"cb\":\"Subjugation\",\"target\":\"cty.gwent\"}"), "muster_offer_declare");
        WarId war = MercianWar(s);
        JsonNode step = P(s.Advance(1));
        Same(sample["map"]!["me"]!["muster"]!, Sign(step), "map.me.muster");
        JsonNode declared = One(step, "war_declared");
        foreach (string k in new[] { "war_declared", "war_declared_rumour" })
        {
            Keys(ev[k]!, declared, k);
            Same(ev[k]!["muster"]!, declared["muster"]!, k);
        }

        Same(sample["muster_offer"]!, Offer(s), "muster_offer");
        s.World.Wars.Log.Add(new WarEvent(s.World.Date, WarEventKind.Occupied, war, OwnCounty(s), Who(s, "ch.burgred"), s.Player, Fx.Zero));
        JsonNode occupied = One(P(s.Advance(1)), "occupied");
        foreach (string k in new[] { "occupied", "occupied_again" })
        {
            Keys(ev[k]!, occupied, k);
            Same(ev[k]!["muster"]!, occupied["muster"]!, k);
        }

        Mobilization.Raise(s.World, s.Balance, s.Balance.War!, Who(s, "ch.burgred"));
        Put(s.World, Armies(s.World, Who(s, "ch.burgred")), OwnCounty(s));
        JsonNode near = Events(P(s.Advance(1))).First(e => T(e["kind"]) == "enemy_near");
        Keys(ev["enemy_near"]!, near, "enemy_near");
        Same(ev["enemy_near"]!["muster"]!, near["muster"]!, "enemy_near");
        JsonNode death = Die(s);
        Keys(ev["death"]!, death, "death");
        Same(ev["death"]!["muster"]!, death["muster"]!, "death");
        Assert.StartsWith("Вам досталась война с ", T(ev["death"]!["muster"]!["causeRu"]));

        Session r = SessionTests.NewGame();
        Rebellion(r, out _);
        JsonNode rising = One(P(r.Advance(1)), "war_declared");
        Keys(ev["war_declared_vassal"]!, rising, "war_declared_vassal");
        Same(ev["war_declared_vassal"]!["muster"]!, rising["muster"]!, "war_declared_vassal");
        Assert.Equal(T(ev["war_declared_vassal"]!["muster"]!["home"]!["absentRu"]), T(rising["muster"]!["home"]!["absentRu"]));
        Assert.Equal(T(ev["war_declared_vassal"]!["muster"]!["stakeRu"]), T(rising["muster"]!["stakeRu"]));

        JsonNode report = _war.Steps.SelectMany(Events).First(e => e["musterAgain"] != null);
        Keys(ev["battle_report"]!, report, "battle_report");
        Same(ev["battle_report"]!["musterAgain"]!, report["musterAgain"]!, "musterAgain");
        Same(ev["battle_report"]!["muster"]!, report["muster"]!, "battle_report");

        Session c = SessionTests.NewGame();
        CharacterId ally = Who(c, "ch.burgred");
        WarDiplomacy.Declare(c.World, c.Balance, c.Balance.War!, Who(c, "ch.rhodri_mawr"), CasusBelli.Conquest, c.World.Characters.Get(ally).PrimaryTitle, ally);
        EventDef d = c.World.EventCatalog.Defs.Single(x => x.Id == "ev.h_burgred_call_868");
        c.World.Events.Active.Add(new EventInstance { Id = 4001, Def = d.Key, Owner = c.Player, Fired = c.World.Date, Expires = c.World.Date.AddDays(40) });
        JsonNode call = Events(P(c.Advance(1))).Single(x => T(x["kind"]) == "event" && I(x["instance"]) == 4001);
        Keys(ev["event"]!, call, "event");
        Same(ev["event"]!["options"]![0]!, call["options"]!.AsArray().Single(o => o!["muster"] != null)!, "event.options");
    }

    // Every key of the sample is in the answer.
    private static void Keys(JsonNode sample, JsonNode answer, string at)
    {
        foreach (KeyValuePair<string, JsonNode?> m in sample.AsObject())
        {
            Assert.True(answer.AsObject().ContainsKey(m.Key), at + ": no " + m.Key);
        }
    }

    // The same keys, no more and no less, and the same types where both have a value.
    private static void Same(JsonNode sample, JsonNode answer, string at)
    {
        Assert.Equal(sample.GetValueKind(), answer.GetValueKind());
        if (sample is JsonArray list)
        {
            Assert.NotEmpty(answer.AsArray());
            Same(list[0]!, answer[0]!, at + "[0]");
            return;
        }

        if (sample is not JsonObject o)
        {
            return;
        }

        Assert.True(o.Select(m => m.Key).OrderBy(k => k, StringComparer.Ordinal).SequenceEqual(answer.AsObject().Select(m => m.Key).OrderBy(k => k, StringComparer.Ordinal)), at + ": " + answer.ToJsonString());
        foreach (KeyValuePair<string, JsonNode?> m in o)
        {
            JsonNode? a = answer[m.Key];
            if (m.Value is System.Text.Json.Nodes.JsonValue v && a is System.Text.Json.Nodes.JsonValue av)
            {
                bool flag = v.GetValueKind() is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False;
                Assert.True(flag ? av.GetValueKind() is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False : v.GetValueKind() == av.GetValueKind(), at + "." + m.Key);
            }
            else if (m.Value != null && a != null)
            {
                Same(m.Value, a, at + "." + m.Key);
            }
        }
    }
}
