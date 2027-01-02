using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.Views.WarViews;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Play
{
    /// <summary>
    /// Views of the merged streams for the web shell (play/integ): the sheets, forecasts, «Совет» and alerts of
    /// <c>MK.Sim.Views</c> (play/sim-build), the threats and battle hands of <c>MK.Sim.Views.WarViews</c> (play/sim-attacks),
    /// and the Вести, «Сваха», «Если я умру» and accession views (play/sim-life). All read-only and outside the hash; the
    /// «Совет» memory (dismissed advice, first actions done) lives here in the host and travels with the save.
    /// </summary>
    public sealed partial class Session
    {
        private readonly ViewState _view = new ViewState();
        private AdviceCatalog _advice = new AdviceCatalog();
        private ViewNamer? _namer;

        internal ViewNamer Namer => _namer ??= new ViewNamer(World, c => Loaded.Name(c), t => Loaded.Name(t));

        internal void AttachViews(string balanceRoot)
        {
            ViewNames.Attach(Loaded);
            try
            {
                _advice = AdviceCatalog.Load(balanceRoot);
            }
            catch (System.IO.IOException)
            {
                _advice = new AdviceCatalog();
            }
        }

        /// <summary>Views by name; null when <paramref name="view"/> is not one of them.</summary>
        private string? QueryViews(string view, JsonValue args)
        {
            World w = World;
            switch (view)
            {
                case "advice":
                    _view.Paused = args.Bool("paused");
                    _view.PendingDecisions = PendingDecisions();
                    return Dto(Advice.For(w, Balance, Player, _view, _advice));
                case "advice_dismiss":
                    {
                        string id = args.Str("id") ?? string.Empty;
                        _view.DismissUntil(id, w.Date.AddDays(_advice.DismissDays(id)));
                    }

                    return "{\"ok\":true}";
                case "advice_done":
                    _view.MarkDone(args.Str("id") ?? string.Empty);
                    return "{\"ok\":true}";
                case "county_sheet":
                    {
                        CountyId c = County(args.Str("id"));
                        return w.Counties.Contains(c) ? CountySheet(c) : Err("no county");
                    }

                case "holding":
                    {
                        HoldingId h = HoldingId.FromPacked(ParseH(args.Str("id")));
                        return w.Holdings.Contains(h) ? Dto(Sheets.Holding(w, Balance, Player, h)) : Err("no holding");
                    }

                case "treasury_sheet":
                    return Dto(Sheets.Treasury(w, Balance, Sim, Player));
                case "council":
                    return CouncilJson();
                case "events":
                    return EventsJson();
                case "matchmaker":
                    {
                        CharacterId subject = string.IsNullOrEmpty(args.Str("id")) ? DefaultMarrySubject() : CharacterId.FromPacked(ParseH(args.Str("id")));
                        return Dto(MatchmakerView.Build(w, Balance, Player, subject, Namer));
                    }

                case "ifidie":
                    return Dto(SuccessionViews.IfIDie(w, Balance, Player, Namer));
                case "accession":
                    return Dto(SuccessionViews.LastAccession(w, Namer));
                case "battles":
                    return BattlesJson();
                case "battle_log":
                    return BattleLogJson(args.Int("from"));
                case "offers":
                    return OffersJson();
                case "threats":
                    return ThreatsJson();
                case "burnt":
                    return Dto(WarThreats.Burnt(w));
                default:
                    return null;
            }
        }

        /// <summary>Forecasts by name; null when unknown.</summary>
        private string? ForecastViews(string kind, JsonValue args)
        {
            World w = World;
            switch (kind)
            {
                case "build_quote":
                    {
                        HoldingId h = HoldingId.FromPacked(ParseH(args.Str("holding")));
                        return w.Holdings.Contains(h) ? BuildQuoteJson(h, args.Int("line")) : Err("no holding");
                    }

                case "field_work_quote":
                    return FieldWorkQuote(County(args.Str("county")), args.Str("work"), args.Int("col", -1));

                case "found_quote":
                    return Dto(WithIncome(Forecasts.FoundQuote(w, Balance, Player, args.Int("site"))));
                case "burh":
                    {
                        HoldingId h = HoldingId.FromPacked(ParseH(args.Str("holding")));
                        return w.Holdings.Contains(h) ? Dto(Forecasts.Burh(w, Balance, h, args.Int("hides"), args.Bool("assumeWalls"))) : Err("no holding");
                    }

                case "battle2":
                    return Dto(WarForecasts.Battle(w, Balance, ArmyId.FromPacked(ParseH(args.Str("army"))), ArmyId.FromPacked(ParseH(args.Str("target")))));
                case "siege2":
                    return Dto(WarForecasts.Siege(w, Balance, County(args.Str("county"))));
                case "raid_eta":
                    return Dto(WarForecasts.RaidEta(w, Balance, Player, ArmyId.FromPacked(ParseH(args.Str("army")))));
                case "levy_quote":
                    return LevyQuoteJson(County(args.Str("county")));
                case "buy_peace":
                    return Dto(WarForecasts.BuyPeace(w, Balance, Player, WarId.FromPacked(ParseH(args.Str("war")))));
                case "danegeld2":
                    return Dto(WarForecasts.Danegeld(w, Balance, Player, CharacterId.FromPacked(ParseH(args.Str("raider")))));
                case "marriage":
                    {
                        CharacterId a = CharacterId.FromPacked(ParseH(args.Str("a")));
                        CharacterId b = CharacterId.FromPacked(ParseH(args.Str("b")));
                        MarriageForecast f = MarriageRules.Forecast(w, Balance, Player, a, b);
                        var o = new JsonOut();
                        o.Obj().Prop("accepts", f.Accepts).Prop("score", f.Score).Prop("threshold", f.Threshold).Prop("blocker", f.BlockerRu ?? f.Blocker);
                        o.Key("terms");
                        WriteDto(o, f.Terms);
                        o.End();
                        return o.ToString();
                    }

                default:
                    return null;
            }
        }

        private static string Err(string what) => "{\"error\":\"" + what + "\"}";

        /// <summary>Вести, offers and unplayed battle phases waiting for the player (the «Совет» class «decision»).</summary>
        internal int PendingDecisions()
        {
            int n = 0;
            List<MK.Sim.Events.EventInstance> open = World.Events.Active;
            for (int i = 0; i < open.Count; i++)
            {
                // Уже отвеченная Весть (приказ ждёт следующего дня) не числится «ждущей решения»: иначе знак Двора,
                // плашка «Ждут решения» и совет «Вас ждёт ответ» висят до хода часов и снова открывают решённое.
                if (open[i].Owner == Player && !_rpChosen.ContainsKey(open[i].Id))
                {
                    n++;
                }
            }

            n += WarThreats.Offers(World, Player).Count;
            foreach (PendingBattleView b in WarThreats.Battles(World, Player))
            {
                // A battle whose Наказ is given waits for its day, not for the player.
                int i = World.Wars.Ext.Attack.BattleIndex(b.Id);
                if (!b.Played && i >= 0 && !World.Wars.Ext.Attack.Battles[i].Given)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>The first unmarried adult man of the player's house (the heir first): the default subject of «Женить».</summary>
        internal CharacterId DefaultMarrySubject()
        {
            World w = World;
            SuccessionPlan plan = MK.Sim.Life.Succession.Preview(w, Player);
            if (Marriable(plan.Main))
            {
                return plan.Main;
            }

            HouseId house = w.Characters.Contains(Player) ? w.Characters.Get(Player).House : HouseId.None;
            foreach (CharacterId c in w.Characters)
            {
                if (c != Player && !house.IsNone && w.Characters.Get(c).House == house && Marriable(c))
                {
                    return c;
                }
            }

            return plan.Main.IsNone ? Player : plan.Main;
        }

        private bool Marriable(CharacterId c)
        {
            World w = World;
            if (!LifeRules.IsLiving(w, c))
            {
                return false;
            }

            ref CharacterRow r = ref w.Characters.Get(c);
            return r.PrimarySpouse.IsNone && LifeRules.Age(r, w.Date) >= 16 && (r.Flags & CharacterFlags.Female) == 0;
        }

        private string CouncilJson()
        {
            World w = World;
            CouncilView cv = Sheets.Council(w, Balance, Player);
            var cands = new List<CharacterId>();
            foreach (CharacterId c in w.Characters)
            {
                if (Council.CheckMember(w, Balance, Player, c) == null)
                {
                    cands.Add(c);
                }
            }

            var o = new JsonOut();
            o.Obj().Key("seats");
            WriteDto(o, cv.Seats);
            o.Key("candidates").Arr();
            foreach (CharacterId c in cands)
            {
                ref CharacterRow r = ref w.Characters.Get(c);
                o.Obj().Prop("id", H(c.Packed)).Prop("name", Name(c)).Prop("age", LifeRules.Age(r, w.Date))
                    .Prop("stewardship", r.Stewardship).Prop("martial", r.Martial).Prop("intrigue", r.Intrigue).Prop("diplomacy", r.Diplomacy).Prop("learning", r.Learning)
                    .Prop("female", (r.Flags & CharacterFlags.Female) != 0).Prop("seat", SeatOf(c));
                OpinionProps(o, c);
                o.End();
            }

            o.End();

            // Расположение членов Думы с причиной (18 §13): по id члена.
            o.Key("opinions").Obj();
            foreach (SeatView sv in cv.Seats)
            {
                CharacterId m = sv.Member == 0 ? CharacterId.None : CharacterId.FromPacked(sv.Member);
                if (!m.IsNone && w.Characters.Contains(m))
                {
                    o.Key(H(m.Packed)).Obj().Prop("plottedRu", PlottedAgainstMe(m) ? PlottedRu : null);
                    OpinionProps(o, m);
                    o.End();
                }
            }

            o.End();

            // What each task would give with the present member of its seat, before «Поручить»: the line the seat shows after the order.
            o.Key("taskEffects").Arr();
            foreach (CouncilTask task in new[] { CouncilTask.Develop, CouncilTask.Taxes, CouncilTask.Defend, CouncilTask.Levy, CouncilTask.Watch, CouncilTask.GuardCourt, CouncilTask.FindSecrets, CouncilTask.Church })
            {
                CouncilSeatKind kind = Council.SeatOf(task);
                CouncilSeat seat = w.Rulers.Contains(Player) ? w.Rulers.Get(Player).GetSeat(kind) : default;
                if (!Council.SeatValid(w, Balance, Player, seat))
                {
                    continue;
                }

                foreach (CountyId c in Council.NeedsCounty(task) ? OwnDomain() : new List<CountyId> { CountyId.None })
                {
                    o.Obj().Prop("seat", kind.ToString()).Prop("task", task.ToString()).Prop("county", c.IsNone ? null : CountyKey(c))
                        .Prop("effectRu", Sheets.TaskEffectRu(w, Balance, Player, seat.Member, task, c)).End();
                }
            }

            o.End();
            o.Key("domain").Arr();
            foreach (CountyId c in OwnDomain())
            {
                o.Obj().Prop("id", CountyKey(c)).Prop("packed", H(c.Packed)).Prop("name", CountyName(c)).Prop("dev", w.Counties.Get(c).Development).End();
            }

            o.End().End();
            return o.ToString();
        }

        private string? SeatOf(CharacterId c)
        {
            if (!World.Rulers.Contains(Player))
            {
                return null;
            }

            RulerRow r = World.Rulers.Get(Player);
            for (int k = 0; k < 5; k++)
            {
                if (r.GetSeat((CouncilSeatKind)k).Member == c)
                {
                    return ((CouncilSeatKind)k).ToString();
                }
            }

            return null;
        }

        internal static string PhaseRu(BattlePhase p) => p switch
        {
            BattlePhase.Clash => "Сшибка",
            BattlePhase.Melee => "Сеча",
            BattlePhase.Pursuit => "Перелом",
            _ => p.ToString(),
        };

        private string OffersJson()
        {
            World w = World;
            var o = new JsonOut();
            o.Arr();
            foreach (PeaceOfferRow r in WarThreats.Offers(w, Player))
            {
                o.Obj().Prop("kind", r.Kind.ToString()).Prop("war", H(r.War.Packed)).Prop("from", H(r.From.Packed)).Prop("fromName", Name(r.From))
                    .Prop("peace", r.Peace.ToString()).Prop("price", r.Price, 0).Prop("expires", Ru.Date(r.Expires)).End();
            }

            o.End();
            return o.ToString();
        }

        private string ThreatsJson()
        {
            var o = new JsonOut();
            WriteThreats(o);
            return o.ToString();
        }

        internal void WriteThreats(JsonOut o)
        {
            World w = World;
            o.Arr();
            foreach (MK.Sim.Views.WarViews.AlertView a in WarThreats.Alerts(w, Player))
            {
                o.Obj().Prop("army", H(a.Army.Packed)).Prop("raider", H(a.Raider.Packed)).Prop("raiderName", Name(a.Raider))
                    .Prop("loc", a.Location.IsNone ? null : CountyKey(a.Location)).Prop("target", CountyKey(a.Target)).Prop("targetName", CountyName(a.Target))
                    .Prop("stage", a.Stage.ToString()).Prop("stageRu", a.LabelRu).Prop("men", w.Armies.Contains(a.Army) ? System.Math.Max(0, a.Men - HiddenReserve(a.Army)) : a.Men).Prop("intent", a.Intent.ToString());
                RaidEtaView? eta = WarForecasts.RaidEta(w, Balance, Player, a.Army);
                if (eta != null)
                {
                    o.Key("eta");
                    WriteDto(o, eta);
                }

                WriteRaidAnswer(o, a.Army);
                // A raid alone is no Повод for the banners: the line is there only when they may be called.
                o.Prop("afterRu", Rules != null && Muster.CanMuster ? "Знамёна можно созвать и после" : null);
                o.End();
            }

            o.End();
        }
    }
}
