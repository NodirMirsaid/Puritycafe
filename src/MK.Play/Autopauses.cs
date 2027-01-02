using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.Views.WarViews;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Play
{
    /// <summary>
    /// Autopauses of the merged streams (17 §3.3): АП1 a Весть with a choice, АП5 a round of a battle waiting for the player's
    /// Наказ, АП7 a found plot and a scheme at its midpoint, АП8 an offer of the AI, АП10 a finished construction, АП13 the alert ladder of a raid («Слух» → «Замечены» →
    /// «Грабят»). They read the world after each day; the host remembers what it already announced (not hashed, rebuilt on
    /// load because the replay is silent).
    /// </summary>
    public sealed partial class Session
    {
        private readonly HashSet<int> _eventsSeen = new HashSet<int>();
        private readonly HashSet<long> _phasesSeen = new HashSet<long>();
        private int _plotCursor;
        private readonly HashSet<string> _offersSeen = new HashSet<string>(System.StringComparer.Ordinal);
        private readonly Dictionary<ulong, AlertStage> _ladder = new Dictionary<ulong, AlertStage>();
        private readonly Dictionary<int, BuildMemo> _projects = new Dictionary<int, BuildMemo>();

        /// <summary>
        /// Map layer of the «Работы» (V-01…V-05 of 16 §3): hammers of every project (scaffolding on the site), fortified places
        /// with their U (burh ring), and the level of each holding site for the vignettes.
        /// </summary>
        internal void WriteWorks(JsonOut o)
        {
            World w = World;
            o.Obj().Key("projects").Arr();
            List<BuildProject> list = w.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                BuildProject p = list[i];
                string place = string.Empty;
                if (p.Kind == ProjectKind.Found)
                {
                    place = w.Sites.Get(p.Site)?.Place ?? string.Empty;
                }
                else if (w.Holdings.Contains(p.Holding))
                {
                    place = w.Sites.Get(w.Holdings.Get(p.Holding).Site)?.Place ?? string.Empty;
                }

                CharacterId payer = Construction.PayerOf(w, p);
                o.Obj().Prop("id", p.Id).Prop("county", CountyKey(p.County)).Prop("place", place).Prop("mine", payer == Player || InMyRealm(payer))
                    .Prop("done", p.MonthsTotal - p.MonthsLeft).Prop("total", p.MonthsTotal).Prop("stall", p.Stall.ToString())
                    .Prop("holding", H(p.Holding.Packed)).Prop("line", p.Line).Prop("level", p.Level).End();
            }

            o.End();
            WriteFieldLayer(o);
            o.Key("sites").Arr();
            foreach (HoldingId h in w.Holdings)
            {
                HoldingRow r = w.Holdings.Get(h);
                SiteDef? site = w.Sites.Get(r.Site);
                if (site == null || site.Place.Length == 0)
                {
                    continue;
                }

                Fx u = Fortifications.HoldingU(w, Balance, r);
                int built = 0;
                for (int slot = 0; slot < HoldingRow.BuildingSlots; slot++)
                {
                    built += r.GetBuilding(slot) & 0xFF;
                }

                o.Obj().Prop("place", site.Place).Prop("county", CountyKey(r.County)).Prop("level", r.Level).Prop("built", built).Prop("u", u, 1)
                    .Prop("burh", r.BurhHides > 0 && u > Fx.Zero).Prop("hides", (int)r.BurhHides).Prop("holding", H(h.Packed)).End();
            }

            o.End().End();
        }

        private void CollectStreams(StepEvents step)
        {
            CollectEvents(step);
            CollectPhasedBattles(step);
            CollectPlots(step);
            CollectOffers(step);
            CollectLadder(step);
            CollectBuilt(step);
        }

        private void CollectEvents(StepEvents step)
        {
            World w = World;
            List<MK.Sim.Events.EventInstance> open = w.Events.Active;
            for (int i = 0; i < open.Count; i++)
            {
                if (open[i].Owner != Player || !_eventsSeen.Add(open[i].Id))
                {
                    continue;
                }

                int id = open[i].Id;
                string title = "Весть";
                foreach (EventCard c in EventViews.Open(w, Player, Namer))
                {
                    if (c.Instance == id)
                    {
                        title = c.TitleRu;
                    }
                }

                string key = open[i].County.IsNone ? string.Empty : CountyKey(open[i].County);
                Emit(step, "event", o =>
                {
                    o.Prop("title", title).Prop("instance", id).Prop("county", key);
                    WriteJoinOptions(o, id);
                }, true);
            }
        }

        private void CollectPhasedBattles(StepEvents step)
        {
            foreach (PendingBattleView b in WarThreats.Battles(World, Player))
            {
                int i = World.Wars.Ext.Attack.BattleIndex(b.Id);
                if (b.Played || i < 0)
                {
                    continue;
                }

                // 19 §10.7: «battle_start» once at the start, «battle_round» when another unplayed round opens (the table
                // may be closed; the WEB opens it on that round).
                int round = System.Math.Min(2, (int)World.Wars.Ext.Attack.Battles[i].Line.Round);
                bool first = _phasesSeen.Add(((long)b.Id << 4) | 15);
                if (!_phasesSeen.Add(((long)b.Id << 4) | (long)round) && !first)
                {
                    continue;
                }

                int id = b.Id;
                string place = CountyName(b.County);
                string key = CountyKey(b.County);
                bool line = World.Wars.Ext.Attack.Battles[i].AwaitsDeploy;
                string phase = RoundRu(round);
                if (first)
                {
                    Emit(step, "battle_start", o => o.Prop("title", "Битва — " + place).Prop("text", line ? "Враг перед нами: поставьте войско по Колоннам или доверьтесь воеводе." : phase + ": дайте Наказ или доверьтесь воеводе.").Prop("battle", id).Prop("awaitsDeploy", line).Prop("county", key).Prop("phase", phase).Prop("round", round));
                    continue;
                }

                // A Стычка has three Круги where it had one: when the commander played the last of them for the player (he
                // gave no Наказ or left it to him), the next comes as a line from above and the clock goes on — the number
                // of stops of a battle does not grow (22 §16 п. 8). A Наказ of his own, or a battle on three Колонны, stops it.
                PhasedBattleRow row = World.Wars.Ext.Attack.Battles[i];
                LineBattleRecord? rec = World.Wars.Log.LiveLine(id);
                List<bool>? auto = rec == null ? null : b.Attacker ? rec.AutoA : rec.AutoD;
                bool led = row.Line.Columns == 1 && auto != null && auto.Count > 0 && auto[auto.Count - 1];
                Emit(step, "battle_round", o => o.Prop("title", (led ? "Стычка — " : "Битва — ") + place).Prop("text", led ? phase + ": прошлый Круг вёл воевода. Ведёт и этот, пока вы не дадите Наказ." : phase + ": новый Круг — дайте Наказ.").Prop("battle", id).Prop("county", key).Prop("phase", phase).Prop("round", round), false, led);
            }
        }

        private static string PlotKey(MK.Sim.Roleplay.PlotNoteKind k) => k == MK.Sim.Roleplay.PlotNoteKind.Found ? "plot_found" : "scheme_mid";

        /// <summary>
        /// АП7 (20 §6.4 п. 6). In the mode «toast» the toast of the role-play layer speaks for the note (<see cref="WriteRp"/>), so that
        /// the same thing is not said twice; «pause» stops the clock with an event; «off» is silent.
        /// </summary>
        private void CollectPlots(StepEvents step)
        {
            List<MK.Sim.Roleplay.PlotNote> plots = World.RpLog.Plots;
            for (; _plotCursor < plots.Count; _plotCursor++)
            {
                MK.Sim.Roleplay.PlotNote n = plots[_plotCursor];
                string kind = PlotKey(n.Kind);
                bool found = n.Kind == MK.Sim.Roleplay.PlotNoteKind.Found;
                if (_settings.Mode(kind) == "toast" || (found ? n.Target : n.Owner) != Player)
                {
                    continue;
                }

                string scheme = MK.Sim.Roleplay.SchemeKinds.NameRu[n.SchemeKind];
                CharacterId who = found ? n.Owner : n.Target;
                string text = found
                    ? scheme + " — " + Name(n.Owner) + (n.ByGuard ? ". Соглядатай узнал о нём раньше, чем замысел дошёл до половины." : ". Замысел расстроен.")
                    : scheme + " — " + Name(n.Target) + ". Половина пути позади: ускорить, выждать, затаиться или бросить?";
                Emit(step, kind, o => o.Prop("title", found ? "Раскрыт замысел против вас" : "Замысел ждёт решения").Prop("text", text)
                    .Prop("who", H(who.Packed)).Prop("whoRu", Name(who)).Prop("scheme", n.Scheme).Prop("schemeRu", scheme).Prop("byGuard", n.ByGuard));
            }
        }

        private void CollectOffers(StepEvents step)
        {
            foreach (PeaceOfferRow r in WarThreats.Offers(World, Player))
            {
                string k = r.Kind + "|" + r.War.Packed + "|" + r.From.Packed + "|" + r.Expires.Days;
                if (!_offersSeen.Add(k))
                {
                    continue;
                }

                string from = Name(r.From);
                string price = r.Price.ToString(0);
                string war = H(r.War.Packed);
                string fromId = H(r.From.Packed);
                Emit(step, "offer", o => o.Prop("title", "Свиток: " + from).Prop("text", from + " предлагает мир" + (r.Price > Fx.Zero ? " за " + price + " зол" : string.Empty) + ". Ответ до " + Ru.Date(r.Expires) + ".")
                    .Prop("war", war).Prop("from", fromId).Prop("price", r.Price, 0));
            }
        }

        private void CollectLadder(StepEvents step)
        {
            var alive = new HashSet<ulong>();
            foreach (MK.Sim.Views.WarViews.AlertView a in WarThreats.Alerts(World, Player))
            {
                alive.Add(a.Army.Packed);
                _ladder.TryGetValue(a.Army.Packed, out AlertStage was);
                if (a.Stage <= was)
                {
                    continue;
                }

                _ladder[a.Army.Packed] = a.Stage;
                string target = CountyName(a.Target);
                string key = CountyKey(a.Target);
                string raider = Name(a.Raider);
                string army = H(a.Army.Packed);
                int men = a.Men;
                string etaText = RaidLevyText(a.Army);
                string kind = a.Stage == AlertStage.Spotted ? "enemy_near" : a.Stage == AlertStage.Rumor ? "raid_rumor" : "raid";
                string title = a.Stage == AlertStage.Rumor ? "Слух: даны у " + target : a.Stage == AlertStage.Spotted ? "Замечены: набег на " + target : "Грабят: " + target;
                Emit(step, kind, o =>
                {
                    o.Prop("title", title).Prop("text", "Ватага " + raider + " (≈ " + Ru.Men(men) + ") идёт на " + target + "." + etaText)
                        .Prop("army", army).Prop("county", key).Prop("raider", H(a.Raider.Packed)).Prop("stage", a.Stage.ToString());
                    string best = WriteRaidAnswer(o, a.Army);
                    if (kind == "raid_rumor" && best == "levy")
                    {
                        o.Prop("keep", true).Prop("keepWhile", "levy"); // 23 §2.2: it lives while the rumour does
                    }
                }, alarm: true); // a raid on our land is no «next army at the border»: its «Замечены» stops the clock (24 §2.4)
            }

            if (_ladder.Count > alive.Count)
            {
                var gone = new List<ulong>();
                foreach (KeyValuePair<ulong, AlertStage> kv in _ladder)
                {
                    if (!alive.Contains(kv.Key))
                    {
                        gone.Add(kv.Key);
                    }
                }

                foreach (ulong g in gone)
                {
                    _ladder.Remove(g);
                }
            }
        }

        private void CollectBuilt(StepEvents step)
        {
            var news = new List<BuiltNews>();
            CollectBuildings(news);
            CollectFieldWorks(step, news);
            TellBuilt(step, news);
        }

        private void CollectBuildings(List<BuiltNews> news)
        {
            World w = World;
            var now = new HashSet<int>();
            List<BuildProject> list = w.Works.Projects;
            for (int i = 0; i < list.Count; i++)
            {
                BuildProject p = list[i];
                if (Construction.PayerOf(w, p) != Player && p.StartedBy != Player)
                {
                    continue;
                }

                now.Add(p.Id);
                if (!_projects.ContainsKey(p.Id))
                {
                    string name = p.Kind == ProjectKind.Found ? "Новое поселение" : Forecasts.LevelName(Balance, p.Line, p.Level);
                    _projects[p.Id] = new BuildMemo(name, p.County, p.Holding, p.Line, p.Level, p.Kind);
                }
            }

            if (_projects.Count == now.Count)
            {
                return;
            }

            var done = new List<int>();
            foreach (KeyValuePair<int, BuildMemo> kv in _projects)
            {
                if (!now.Contains(kv.Key))
                {
                    done.Add(kv.Key);
                }
            }

            done.Sort();
            foreach (int id in done)
            {
                BuildMemo m = _projects[id];
                _projects.Remove(id);
                bool built = m.Kind == ProjectKind.Found || (w.Holdings.Contains(m.Holding) && Construction.LevelOf(w.Holdings.Get(m.Holding), m.Line) >= m.Level);
                if (!built)
                {
                    continue;
                }

                string place = CountyName(m.County);
                AddChronicle(w.Date, "built", "Достроено: " + m.Name + " — " + place + ".", m.County);
                news.Add(new BuiltNews(m.Name, m.County, m.Holding, false));
            }
        }

        /// <summary>Lessons of the ten first actions (17 §6) the engine's <see cref="ViewState.NoteCommand"/> does not cover.</summary>
        private void NoteLesson(Command cmd)
        {
            switch (cmd.Type)
            {
                case CommandType.Marry: _view.MarkDone("A-05"); break;
                case CommandType.RaiseLocalLevy:
                case CommandType.PayDanegeld:
                    _view.MarkDone("A-11");
                    break;
                case CommandType.SiegeDecision: _view.MarkDone("A-12"); break;
                case CommandType.OfferPeace:
                case CommandType.RespondPeace:
                    _view.MarkDone("A-13");
                    break;
                case CommandType.DisbandArmy: _view.MarkDone("A-14"); break;
            }

            if (cmd.Type == CommandType.StartConstruction || cmd.Type == CommandType.FoundHolding || (cmd is FieldWorkCommand work && !work.Cancel))
            {
                _view.MarkDone("A-01");
            }
        }

        private readonly struct BuildMemo
        {
            public BuildMemo(string name, CountyId county, HoldingId holding, int line, int level, ProjectKind kind)
            {
                Name = name;
                County = county;
                Holding = holding;
                Line = line;
                Level = level;
                Kind = kind;
            }

            public string Name { get; }

            public CountyId County { get; }

            public HoldingId Holding { get; }

            public int Line { get; }

            public int Level { get; }

            public ProjectKind Kind { get; }
        }
    }
}
