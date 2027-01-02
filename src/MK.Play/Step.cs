using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>How an autopause kind is shown (17 §3.3, 16 §2.6.5): pause, toast or off.</summary>
    internal sealed class AutopauseSettings
    {
        /// <summary>
        /// 24 §2.4: the host decides case by case whether the kind stops the clock (<c>enemy_near</c>: the first army of a war and an
        /// army in our own land do, the next ones come from above). It is the default alone: «pause», «toast» and «off» are the
        /// player's own choice, and it is stronger.
        /// </summary>
        public const string Auto = "auto";

        private readonly Dictionary<string, string> _modes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "event", "pause" },          // АП1 (нельзя выключить)
            { "war_declared", "pause" },   // АП2
            { "ally_war", "toast" },       // 20 §5.3: на союзника напали — весть сверху, вступаться он не обязан
            { "battle_start", "pause" },   // АП5
            { "battle_phase", "toast" },   // play/fix P1-13: вторая и третья фазы — без паузы, карту выбирает полководец
            { "plot_found", "toast" },     // АП7 «Раскрыт замысел против вас» (20 §6.4); 24 §2.4: весть и знак на «Дворе», решение ждёт в «Замыслах»
            { "scheme_mid", "toast" },     // АП7 «решение на полпути»: по умолчанию весть сверху — решение ждёт до конца срока; настройка ставит паузу
            { "offer", "pause" },          // АП8
            { "built", "toast" },          // АП10
            { "raid_rumor", "toast" },     // АП13 «Слух»
            { "ruler_ill", "toast" },     // темп (docs/dev/event-pace.md): болезнь — весть сверху и знак, решения не ждёт
            { "death", "pause" },          // АП4
            { "battle", "pause" },         // АП6
            { "battle_report", "pause" },  // 19 §10.7: итог боя на костях — свиток итога
            { "battle_round", "pause" },   // 19 §10.7: открылся несыгранный круг, стол закрыт (в Стычке, которую ведёт воевода, — весть)
            { "battle_off", "toast" },     // бой за столом распался без исхода: мир или войско ушло
            { "peace", "toast" },          // АП8 (мир заключён); темп: итог — весть и Летопись, решения не ждёт
            { "siege_fork", "pause" },     // АП9
            { "birth", "toast" },          // АП11
            { "supply_red", "toast" },     // АП12; 24 §2.4: весть с переходом к войску, одна на державу за срок
            { "enemy_near", Auto },        // АП13; 24 §2.4: окно — первое войско войны, войско в нашем крае и набег; прочие — весть
            { "raid", "pause" },           // АП13 (набег на наши земли)
            { "occupied", "toast" },
            { "mustered", "toast" },
            { "siege_ended", "toast" },
            { "year", "toast" },
            { "command", "toast" },
            { "deed_done", "toast" },      // 21 §6.4: дело сделано — весть сверху, время не встаёт
            { "chapter_ended", "toast" },
            { "chapter_opened", "toast" }, // страница вправе один раз показать окно главы сама
        };

        private static readonly string[] Locked = { "death_ruler", "event" };

        public string Mode(string kind) => _modes.TryGetValue(kind, out string? m) ? m : "toast";

        public void Set(string kind, string mode)
        {
            if (Array.IndexOf(Locked, kind) >= 0 || !_modes.ContainsKey(kind))
            {
                return;
            }

            if (mode == "pause" || mode == "toast" || mode == "off" || mode == "window" || (mode == Auto && kind == "enemy_near"))
            {
                _modes[kind] = mode;
            }
        }

        public string ToJson()
        {
            var o = new JsonOut();
            o.Obj();
            var keys = new List<string>(_modes.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                o.Prop(k, _modes[k]);
            }

            o.End();
            return o.ToString();
        }
    }

    /// <summary>One chronicle line (S17): day, kind, Russian text, county.</summary>
    internal sealed class ChronicleEntry
    {
        public ChronicleEntry(int day, string kind, string text, string county, bool mine)
        {
            Day = day;
            Kind = kind;
            Text = text;
            County = county;
            Mine = mine;
        }

        public int Day { get; }

        public string Kind { get; }

        public string Text { get; }

        public string County { get; }

        public bool Mine { get; }
    }

    /// <summary>Events of one <see cref="Session.Advance"/> call: autopauses, toasts, chronicle lines, command outcomes.</summary>
    internal sealed class StepEvents
    {
        public List<string> Events { get; } = new List<string>();

        public bool Pause { get; set; }

        public int ChronicleFrom { get; set; } = -1;

        public void Clear()
        {
            Events.Clear();
            Pause = false;
            ChronicleFrom = -1;
        }
    }

    public sealed partial class Session
    {
        private const int ChronicleCap = 600;
        private readonly Dictionary<ulong, NearMemo> _near = new Dictionary<ulong, NearMemo>();
        private readonly HashSet<ulong> _nearWars = new HashSet<ulong>();
        private readonly HashSet<ulong> _raidAlerted = new HashSet<ulong>();
        private readonly HashSet<ulong> _supplyAlerted = new HashSet<ulong>();
        private readonly HashSet<ulong> _supplyFed = new HashSet<ulong>();
        private GameDate _supplyTold;
        private readonly HashSet<ulong> _musterCalled = new HashSet<ulong>();
        private readonly HashSet<ulong> _musterAlerted = new HashSet<ulong>();
        private readonly List<ArmyId> _musterReady = new List<ArmyId>();
        private GameDate _musterFirst;
        private GameDate _musterTold;
        private readonly HashSet<int> _forkAlerted = new HashSet<int>();
        private int _handoverSeen;
        private readonly List<CharacterId> _allies = new List<CharacterId>();
        private int _spyToastCursor;
        private CharacterId _spyMember;
        private CouncilTask _spyTask;
        private GameDate _spySince;
        private GameDate _spyFoundOn;
        private string? _spyFoundRu;
        private Fx _yearGold;
        private int _yearStartChronicle;

        // The mode of this very event: «auto» stops the clock for an alarm and tells the rest from above (24 §2.4).
        private string ModeOf(string kind, bool alarm)
        {
            string mode = _settings.Mode(kind);
            return mode != AutopauseSettings.Auto ? mode : alarm ? "pause" : "toast";
        }

        private void Emit(StepEvents step, string kind, Action<JsonOut> body, bool forcePause = false, bool quiet = false, bool alarm = false, bool feedOnly = false)
        {
            // quiet: what would stop the clock comes as a line from above instead (an «off» stays off).
            // feedOnly (24 §2.5): the same news came a short while ago; the page writes it to «Последние вести» and shows no toast.
            string mode = forcePause ? "pause" : ModeOf(kind, alarm);
            mode = (quiet || feedOnly) && mode == "pause" ? "toast" : mode;
            if (mode == "off" || _replaying)
            {
                return;
            }

            var o = new JsonOut();
            o.Obj().Prop("kind", kind).Prop("mode", mode).Prop("date", Ru.Date(World.Date)).Prop("day", World.Date.Days);
            body(o);
            if (feedOnly)
            {
                o.Prop("feedOnly", true);
            }

            o.End();
            step.Events.Add(o.ToString());
            if (mode == "pause")
            {
                step.Pause = true;
            }
        }

        internal void AddChronicle(GameDate date, string kind, string text, CountyId county, bool mine = true)
        {
            Chronicle.Add(new ChronicleEntry(date.Days, kind, text, county.IsNone ? string.Empty : CountyKey(county), mine));
            if (Chronicle.Count > ChronicleCap)
            {
                Chronicle.RemoveRange(0, Chronicle.Count - ChronicleCap);
                _yearStartChronicle = Math.Max(0, _yearStartChronicle - 1);
            }
        }

        /// <summary>True when <paramref name="id"/> is the player or inside the player's realm.</summary>
        internal bool InMyRealm(CharacterId id) => !id.IsNone && WarQueries.InRealmOf(World, id, Player);

        internal bool MyCounty(CountyId c) => World.Counties.Contains(c) && InMyRealm(WarQueries.CountyHolder(World, c));

        private bool MyFamily(CharacterId id)
        {
            if (!World.Characters.Contains(id) || !World.Characters.Contains(Player))
            {
                return false;
            }

            HouseId h = World.Characters.Get(Player).House;
            return id == Player || (!h.IsNone && World.Characters.Get(id).House == h) || World.Characters.Get(Player).PrimarySpouse == id;
        }

        private void Collect(StepEvents step)
        {
            World w = World;
            CollectCommands(step);
            CollectBattles(step);
            CollectWarLog(step);
            CollectLife(step);
            CollectHandover(step);
            CollectState(step);
            CollectStreams(step);
            CollectSpy();
            CollectDeeds(step);
            RememberAllies();
            if (w.Date.Day == 1 && w.Date.Month == 1)
            {
                YearSummary(step);
            }
        }

        /// <summary>
        /// Since when the present spymaster has his present task, and his last find (20 §6.4): read from the world and the log every day, a
        /// replay of the journal reads the same. View only.
        /// </summary>
        private void CollectSpy()
        {
            World w = World;
            CouncilSeat seat = w.Rulers.Contains(Player) ? w.Rulers.Get(Player).GetSeat(CouncilSeatKind.Spymaster) : default;
            if (seat.Member != _spyMember || seat.Task != _spyTask)
            {
                _spyMember = seat.Member;
                _spyTask = seat.Task;
                _spySince = w.Date;
                _spyFoundRu = null;
            }

            List<MK.Sim.Roleplay.RpToast> toasts = w.RpLog.Toasts;
            for (; _spyToastCursor < toasts.Count; _spyToastCursor++)
            {
                MK.Sim.Roleplay.RpToast t = toasts[_spyToastCursor];
                if (t.Kind == MK.Sim.Roleplay.Spies.FoundToast)
                {
                    _spyFoundOn = w.Date;
                    _spyFoundRu = Name(t.Person);
                }
            }
        }

        // The allies of the player on this day: at the death of the ruler the next day tells which alliances ended with him.
        private void RememberAllies()
        {
            _allies.Clear();
            foreach (AllianceRecord a in World.Wars.Ext.Alliances)
            {
                CharacterId ally = a.A == Player ? a.B : a.B == Player ? a.A : CharacterId.None;
                if (!ally.IsNone && !_allies.Contains(ally))
                {
                    _allies.Add(ally);
                }
            }
        }

        private void CollectCommands(StepEvents step)
        {
            IReadOnlyList<JournalEntry> j = Sim.Journal.Entries;
            for (; _cmdCursor < j.Count; _cmdCursor++)
            {
                JournalEntry e = j[_cmdCursor];
                if (e.Command.Author != Player && !(e.Command.Author == _handover.Previous))
                {
                    continue;
                }

                if (e.Status == CommandStatus.Rejected)
                {
                    string why = e.Command is FieldWorkCommand ? FieldReasonRu(e.Reason ?? string.Empty) : Ru.Reason(e.Reason);
                    string type = e.Command.Type.ToString();
                    Emit(step, "command", o => o.Prop("title", "Приказ не исполнен").Prop("text", why).Prop("command", type).Prop("detail", e.Reason ?? string.Empty));
                }
            }
        }

        private void CollectBattles(StepEvents step)
        {
            IReadOnlyList<BattleReport> list = World.Wars.Log.Battles;
            for (; _battleCursor < list.Count; _battleCursor++)
            {
                BattleReport r = list[_battleCursor];
                bool mineA = InMyRealm(r.AttackerLead);
                bool mineD = InMyRealm(r.DefenderLead);
                CharacterId winner = r.AttackerWon ? r.AttackerLead : r.DefenderLead;
                CharacterId loser = r.AttackerWon ? r.DefenderLead : r.AttackerLead;
                string place = CountyName(r.County);

                // Ours is also a battle the player fought in under another's lead (an ally's, or his own ruler who fell in it):
                // the record keeps the side of the player of that day (LineBattleRecord.Master).
                bool mine = mineA || mineD || (r.Line != null && r.Line.Master >= 0);
                AddChronicle(r.Date, "battle", "Битва — " + place + ": " + Name(winner) + " разбил " + Name(loser) + ". Потери: " + Ru.Int(r.AttackerWon ? r.DefenderLosses : r.AttackerLosses) + " у побеждённых, " + Ru.Int(r.AttackerWon ? r.AttackerLosses : r.DefenderLosses) + " у победителей.", r.County, mine);
                if (!mine)
                {
                    continue;
                }

                bool weAttack = mineA;
                if (r.Line != null)
                {
                    // 22 §12.2: the report of a battle of the line, with every roll; the notes of the commander go to the chronicle.
                    foreach (string note in r.Line.Notes)
                    {
                        AddChronicle(r.Date, "battle", place + ". " + note, r.County);
                    }

                    LineBoard? board = _replaying ? null : PastBoard(r, _battleCursor);
                    if (board != null)
                    {
                        Emit(step, "battle_report", o => WriteReportEvent(o, board));
                    }

                    continue;
                }

                bool won = weAttack ? r.AttackerWon : !r.AttackerWon;
                Fx chance = weAttack ? r.Chance : Fx.One - r.Chance;
                int ourMen = weAttack ? r.AttackerMen : r.DefenderMen;
                int theirMen = weAttack ? r.DefenderMen : r.AttackerMen;
                int ourLoss = weAttack ? r.AttackerLosses : r.DefenderLosses;
                int theirLoss = weAttack ? r.DefenderLosses : r.AttackerLosses;
                int ourAdv = weAttack ? r.AttackerAdvantage : r.DefenderAdvantage;
                int theirAdv = weAttack ? r.DefenderAdvantage : r.AttackerAdvantage;
                CharacterId enemy = weAttack ? r.DefenderLead : r.AttackerLead;
                string county = CountyKey(r.County);
                Emit(step, "battle", o =>
                {
                    o.Prop("title", won ? "Победа — " + place : "Поражение — " + place)
                        .Prop("text", (won ? "Наше войско одолело " : "Наше войско разбито: ") + Name(enemy) + (r.Days > 1 ? ". Сражение длилось " + Ru.Days(r.Days) + "." : ". Всё решилось за один день."))
                        .Prop("won", won).Prop("county", county).Prop("enemy", Name(enemy))
                        .Prop("ourMen", ourMen).Prop("theirMen", theirMen).Prop("ourLoss", ourLoss).Prop("theirLoss", theirLoss)
                        .Prop("chance", (chance * 100).RoundToInt()).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(chance)))
                        .Prop("score", r.Score, 1).Prop("prestige", r.Prestige, 0);
                    o.Key("factors").Arr()
                        .Str("Числа: " + Ru.Int(ourMen) + " против " + Ru.Int(theirMen))
                        .Str("Полководцы: преимущество " + Ru.Int(ourAdv - theirAdv))
                        .Str(r.RiverCrossing ? "Переправа через реку — штраф нападающему" : "Рыцари: " + Ru.Int(weAttack ? r.AttackerKnights : r.DefenderKnights) + " против " + Ru.Int(weAttack ? r.DefenderKnights : r.AttackerKnights))
                        .End();
                    WriteMusterAgain(o, "battle", won);
                });
            }
        }

        // The day a routed host is back, as it was yesterday: a new one is the news of the rout. Lived day by day.
        private int _hostReturns;

        // 23 §6.3 п. 6: «Войско данов рассеяно» — a line, not a window.
        private void CollectHostRest()
        {
            GameDate back = World.Wars.Ext.Attack.Host.ReturnsOn;
            if (back.Days > World.Date.Days && back.Days != _hostReturns)
            {
                AddChronicle(World.Date, "army", "Войско данов рассеяно. По молве, соберётся не раньше " + Ru.SeasonGen(back) + ".", CountyId.None);
            }

            _hostReturns = back.Days;
        }

        private void CollectWarLog(StepEvents step)
        {
            CollectHostRest();
            IReadOnlyList<WarEvent> list = World.Wars.Log.Events;
            for (; _warCursor < list.Count; _warCursor++)
            {
                WarEvent e = list[_warCursor];
                bool mineA = InMyRealm(e.A);
                bool mineB = InMyRealm(e.B);
                string place = CountyName(e.County);
                switch (e.Kind)
                {
                    case WarEventKind.Declared:
                        {
                            var cb = (CasusBelli)e.Value.FloorToInt();
                            AddChronicle(e.Date, "war", Name(e.A) + " объявил войну " + Name(e.B) + " (" + Ru.Cb(cb) + ").", CountyId.None, mineA || mineB);

                            // 23 §2.2, row 9: a vassal who rises stays in our realm until the war ends; what counts is that he
                            // stands on the other side of this very war, and that the player did not declare it.
                            if (mineB && e.A != Player && (!mineA || Opposed(e.War, e.A)))
                            {
                                CharacterId attacker = e.A;
                                WarId war = e.War;
                                Emit(step, "war_declared", o =>
                                {
                                    o.Prop("title", "Война!").Prop("text", Name(attacker) + " объявил нам войну" + (Ru.Cb(cb) == "война" ? string.Empty : " (" + Ru.Cb(cb) + ")") + ".")
                                    .Prop("war", H(war.Packed)).Prop("attacker", H(attacker.Packed)).Prop("attackerName", Name(attacker)).Prop("cb", Ru.Cb(cb));
                                    WriteMusterProp(o, "war_declared", new MusterAsk { War = war, Stake = true });
                                });
                            }
                            else if (!mineA && AllianceWith(e.B, out _, out _))
                            {
                                CharacterId attacker = e.A;
                                CharacterId ally = e.B;
                                Emit(step, "ally_war", o => o.Prop("title", "На союзника напали").Prop("text", Name(ally) + " (" + SideName(ally) + "). Войну объявил " + Name(attacker) + ". Вступаться вы не обязаны.")
                                    .Prop("ally", H(ally.Packed)).Prop("attacker", H(attacker.Packed)));
                            }

                            break;
                        }

                    case WarEventKind.MusterRefused:
                        // 23 §7.2, command 20: the call that came with the declaration was refused, the war goes on
                        if (e.A == Player)
                        {
                            AddChronicle(e.Date, "war", "Знамёна не созваны: звать некого, все уже в поле или не вернулись.", CountyId.None);
                        }

                        break;
                    case WarEventKind.HostLeaderLeft:
                        {
                            // 19 §4.6: the news of the schedule step («Имар уходит на север», src.au)
                            int k = e.Value.FloorToInt();
                            var steps = Rules?.Attacks.HostLeaders;
                            string note = steps != null && k >= 0 && k < steps.Count ? steps[k].NoteRu : string.Empty;
                            AddChronicle(e.Date, "army", note.Length > 0 ? note : Name(e.A) + " покидает Великое войско.", e.County, true);
                            break;
                        }

                    case WarEventKind.Raised:
                        if (mineA)
                        {
                            AddChronicle(e.Date, "army", Name(e.A) + ": в " + place + " собирается войско — " + Ru.Men(e.Value.FloorToInt()) + ".", e.County);
                        }

                        break;
                    case WarEventKind.SiegeStarted:
                        {
                            AddChronicle(e.Date, "siege", Name(e.A) + " осадил " + place + ".", e.County, mineA || mineB || MyCounty(e.County));
                            if (!mineA && MyCounty(e.County))
                            {
                                string key = CountyKey(e.County);
                                CharacterId a = e.A;
                                WarId war = e.War;
                                Emit(step, "occupied", o =>
                                {
                                    o.Prop("title", "Осада").Prop("text", Name(a) + " осадил " + place + ".").Prop("county", key);
                                    if (!war.IsNone)
                                    {
                                        WriteMusterProp(o, "occupied", new MusterAsk { War = war });
                                    }
                                });
                            }

                            break;
                        }

                    case WarEventKind.Occupied:
                        {
                            bool raid = e.War.IsNone;
                            bool ours = MyCounty(e.County) || mineB;
                            AddChronicle(e.Date, raid ? "raid" : "occupied", raid
                                ? Name(e.A) + " разграбил " + place + ", добыча " + e.Value.ToString(0) + " зол."
                                : Name(e.A) + " занял " + place + ".", e.County, mineA || ours);
                            if (ours && !mineA)
                            {
                                string key = CountyKey(e.County);
                                CharacterId a = e.A;
                                WarId war = e.War;
                                Emit(step, "occupied", o =>
                                {
                                    o.Prop("title", raid ? "Разграблено" : "Графство занято").Prop("text", raid ? Name(a) + " разграбил " + place + ": Обжитость и Контроль упали." : Name(a) + " занял " + place + ".").Prop("county", key);
                                    if (!war.IsNone)
                                    {
                                        WriteMusterProp(o, "occupied", new MusterAsk { War = war });
                                    }
                                });
                            }

                            break;
                        }

                    case WarEventKind.Liberated:
                        AddChronicle(e.Date, "siege", place + " освобождено.", e.County, mineA || MyCounty(e.County));
                        break;
                    case WarEventKind.Assault:
                        AddChronicle(e.Date, "siege", "Штурм " + place + ": потери " + e.Value.ToString(0) + ".", e.County, mineA);
                        break;
                    case WarEventKind.Bribe:
                        AddChronicle(e.Date, "siege", e.Value > Fx.Zero ? "Комендант " + place + " взял серебро и открыл ворота." : "Комендант " + place + " взял серебро, но ворот не открыл.", e.County, mineA);
                        break;
                    case WarEventKind.Peace:
                        {
                            var outcome = (WarOutcome)e.Value.FloorToInt();
                            AddChronicle(e.Date, "peace", "Мир: " + Name(e.A) + " и " + Name(e.B) + " — " + Ru.Outcome(outcome) + ".", CountyId.None, mineA || mineB);
                            if (mineA || mineB)
                            {
                                bool weAttacked = mineA;
                                bool won = (weAttacked && outcome == WarOutcome.AttackerWon) || (!weAttacked && outcome == WarOutcome.DefenderWon);
                                CharacterId other = weAttacked ? e.B : e.A;
                                int truce = Rules?.TruceYears ?? 5;
                                Emit(step, "peace", o => o.Prop("title", "Мир").Prop("text", "Война окончена (противник — " + Name(other) + "): " + Ru.Outcome(outcome) + ". Перемирие на " + Ru.Years(truce) + ".")
                                    .Prop("won", won).Prop("outcome", outcome.ToString()));
                            }

                            break;
                        }

                    case WarEventKind.FellInBattle:
                        if (mineA || MyFamily(e.A))
                        {
                            AddChronicle(e.Date, "death", Name(e.A) + " пал в битве.", e.County);
                        }

                        break;
                    case WarEventKind.Captured:
                        AddChronicle(e.Date, "war", Name(e.A) + " взят в плен (" + Name(e.B) + ").", e.County, mineA || mineB);
                        break;
                    case WarEventKind.BattleOff:
                        {
                            // A battle the player was called to broke up with nothing decided: he is told why, at the
                            // table and away from it, and the chronicle keeps the line.
                            int id = e.Value.FloorToInt();
                            if (!_phasesSeen.Contains(((long)id << 4) | 15))
                            {
                                break;
                            }

                            bool peace = !e.War.IsNone && !World.Wars.Wars.Contains(e.War);
                            string why = peace ? "Заключён мир: войска разошлись, бой остался без исхода." : "Одно из войск ушло с поля: бой остался без исхода.";
                            string key = CountyKey(e.County);
                            AddChronicle(e.Date, "battle", "Битва — " + place + ". " + why, e.County);
                            Emit(step, "battle_off", o => o.Prop("title", "Битва — " + place).Prop("text", why).Prop("battle", id).Prop("county", key).Prop("peace", peace));
                            break;
                        }

                    case WarEventKind.Disbanded:
                        if (mineA)
                        {
                            AddChronicle(e.Date, "army", "Войско распущено по домам.", e.County);
                        }

                        break;
                }
            }
        }

        private void CollectLife(StepEvents step)
        {
            LifeLog? log = Sim.Life?.Log;
            if (log == null)
            {
                return;
            }

            for (; _lifeCursor < log.Events.Count; _lifeCursor++)
            {
                LifeEvent e = log.Events[_lifeCursor];
                switch (e.Kind)
                {
                    case LifeEventKind.Death:
                    case LifeEventKind.HistoricalDeath:
                        {
                            bool ruler = World.Characters.Contains(e.Subject) && (World.Characters.Get(e.Subject).Flags & CharacterFlags.Ruler) != 0;
                            bool fam = MyFamily(e.Subject) || e.Subject == Player || e.Subject == _handover.Previous;
                            if (ruler || fam)
                            {
                                bool female = World.Characters.Contains(e.Subject) && (World.Characters.Get(e.Subject).Flags & CharacterFlags.Female) != 0;
                                int age = World.Characters.Contains(e.Subject) ? LifeRules.Age(World.Characters.Get(e.Subject), e.Date) : 0;
                                AddChronicle(e.Date, "death", (female ? "Умерла " : "Умер ") + Name(e.Subject) + " (" + Ru.Years(age) + ").", CountyId.None, fam);
                            }

                            if (fam && e.Subject != Player && e.Subject != _handover.Previous)
                            {
                                CharacterId who = e.Subject;
                                string role = IsHeir(who) ? "наследник" : World.Characters.Get(Player).PrimarySpouse == who ? "супруга" : "родич";
                                if (role != "родич")
                                {
                                    Emit(step, "death", o => o.Prop("title", "Смерть в семье").Prop("text", "Умер(ла) " + Name(who) + " — " + role + ".").Prop("who", H(who.Packed)).Prop("role", role));
                                }
                            }

                            break;
                        }

                    case LifeEventKind.Birth:
                    case LifeEventKind.HistoricalBirth:
                        if (MyFamily(e.Other) || MyFamily(e.Subject))
                        {
                            bool female = (World.Characters.Get(e.Subject).Flags & CharacterFlags.Female) != 0;
                            CharacterId father = World.Characters.Get(e.Subject).Father;
                            string text = "Родил" + (female ? "ась дочь " : "ся сын ") + Name(e.Subject) + (father.IsNone ? "." : " — отец " + Name(father) + ".");
                            AddChronicle(e.Date, "birth", text, CountyId.None);
                            CharacterId child = e.Subject;
                            if (World.Characters.Get(child).Father == Player || World.Characters.Get(child).Mother == Player)
                            {
                                Emit(step, "birth", o => o.Prop("title", "Рождение").Prop("text", text).Prop("who", H(child.Packed)));
                            }
                        }

                        break;
                    case LifeEventKind.Marriage:
                    case LifeEventKind.HistoricalMarriage:
                        if (MyFamily(e.Subject) || MyFamily(e.Other))
                        {
                            AddChronicle(e.Date, "marriage", Name(e.Subject) + " и " + Name(e.Other) + " обвенчались.", CountyId.None);
                        }

                        break;
                    case LifeEventKind.Succession:
                        if (!e.Other.IsNone && World.Titles.Contains(e.Title) && (World.Titles.Get(e.Title).Tier >= TitleTier.Duchy || InMyRealm(e.Other)))
                        {
                            AddChronicle(e.Date, "succession", Name(e.Other) + " наследует " + TitleName(e.Title) + ".", CountyId.None, InMyRealm(e.Other));
                        }

                        break;
                }
            }
        }

        private void CollectHandover(StepEvents step)
        {
            if (_handover.GameOver && _handoverSeen >= 0)
            {
                _handoverSeen = -1;
                Emit(step, "death", o => o.Prop("title", "Конец рода").Prop("text", "Наследника не осталось. Летопись рода окончена.").Prop("gameOver", true).Prop("role", "правитель"), true);
                return;
            }

            if (_handover.HandoverDay == 0 || _handover.HandoverDay == _handoverSeen)
            {
                return;
            }

            _handoverSeen = _handover.HandoverDay;
            CharacterId dead = _handover.Previous;
            CharacterId heir = _handover.Player;
            ref CharacterRow d = ref World.Characters.Get(dead);
            int age = LifeRules.Age(d, World.Date);
            bool female = (d.Flags & CharacterFlags.Female) != 0;
            int counties = CountiesHeld(heir, CountyTenure.Direct);
            var ended = new List<CharacterId>();
            foreach (CharacterId ally in _allies)
            {
                if (ally != heir && WarQueries.IsLiving(World, ally) && !AllianceWith(ally, out _, out _))
                {
                    ended.Add(ally);
                }
            }

            AddChronicle(World.Date, "succession", "Правление наследует " + Name(heir) + ".", CountyId.None);
            Emit(step, "death", o =>
            {
                o.Prop("title", "Смерть правителя").Prop("role", "правитель").Prop("who", H(dead.Packed)).Prop("whoName", Name(dead))
                    .Prop("text", Name(dead) + (female ? " скончалась" : " скончался") + " в возрасте " + Ru.YearsGen(age) + ". Власть наследует " + Name(heir) + ".")
                    .Prop("heir", H(heir.Packed)).Prop("heirName", Name(heir)).Prop("age", age).Prop("counties", counties)
                    .Prop("gold", World.Rulers.Contains(heir) ? World.Rulers.Get(heir).Gold : Fx.Zero, 0)
                    .Prop("wars", CountWars(heir)).Prop("handover", true).Key("endedAlliances").Arr();
                foreach (CharacterId ally in ended)
                {
                    o.Obj().Prop("id", H(ally.Packed)).Prop("nameRu", Name(ally)).Prop("realmRu", SideName(ally)).End();
                }

                o.End().Prop("endedRu", ended.Count == 0 ? null : "Союзы были у покойного, не у державы: они кончились. Брачный союз вернётся сам, если и новый государь в родстве с тем домом; договорной нужно предложить снова.");
                WriteMusterProp(o, string.Empty, new MusterAsk { Inherited = true });
            }, true);
        }

        private int CountWars(CharacterId who)
        {
            int n = 0;
            foreach (WarId w in World.Wars.Wars)
            {
                if (World.Wars.DirectSide(w, who) != WarSide.None)
                {
                    n++;
                }
            }

            return n;
        }

        internal bool IsHeir(CharacterId who)
        {
            if (!World.Characters.Contains(Player))
            {
                return false;
            }

            SuccessionPlan plan = MK.Sim.Life.Succession.Preview(World, Player);
            return plan.Main == who;
        }

        internal int DomainCount(CharacterId who)
        {
            var list = new List<CountyId>();
            Mobilization.DomainCounties(World, who, list);
            return list.Count;
        }

        private void CollectState(StepEvents step)
        {
            World w = World;
            WarRules? rules = Rules;
            if (rules == null)
            {
                return;
            }

            // Siege forks of the player's sieges (АП9) and the end of sieges.
            foreach (CountyId c in w.Counties)
            {
                CountyWarRow cw = w.Wars.PeekCounty(c.Index);
                if (cw.Besieger == Player && cw.ForkReached && !cw.ForkResolved && !_forkAlerted.Contains(c.Index))
                {
                    _forkAlerted.Add(c.Index);
                    string key = CountyKey(c);
                    string place = CountyName(c);
                    Emit(step, "siege_fork", o => o.Prop("title", "Развилка осады: " + place).Prop("text", "Стены " + place + " дали трещину. Штурм, ожидание или серебро коменданту?").Prop("county", key));
                }

                if (cw.SiegeWar.IsNone)
                {
                    _forkAlerted.Remove(c.Index);
                }
            }

            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                if (a.Owner == Player)
                {
                    // Mustered (army ready) and the red supply zone (АП12).
                    NoteMustered(id, a);

                    // 23 §2.5 «свой припас»: no hunger, no window while the called men eat what they brought.
                    if (a.State != ArmyState.Mustering && Mobilization.OwnFoodDaysLeft(w, rules, id) <= 0)
                    {
                        Fx limit = WarMath.SupplyLimit(Balance, rules, w.Counties.Get(a.Location), w.Date.Month);
                        ulong key = id.Packed ^ ((ulong)(uint)a.Location.Index << 40);
                        if (Fx.FromInt(EatersIn(a.Location, Player)) > limit * Fx.FromRatio(3, 2))
                        {
                            // 24 §2.5: one line for the realm in supply_days. Another army or another land meanwhile goes to the
                            // feed, and if its men still starve when the days are over, the line comes. A stop the player asked
                            // for himself is not held back.
                            bool open = _settings.Mode("supply_red") == "pause" || _supplyTold.Days == 0 || w.Date - _supplyTold >= Balance.Pace.ToastSupplyDays;
                            HashSet<ulong> told = open ? _supplyAlerted : _supplyFed;
                            if (!_supplyAlerted.Contains(key) && !told.Contains(key))
                            {
                                _supplyTold = open ? w.Date : _supplyTold;
                                foreach (ArmyId other in w.Armies)
                                {
                                    // all the armies that starve in one land are one hunger
                                    ArmyRow x = w.Armies.Get(other);
                                    if (x.Owner == Player && x.Location == a.Location)
                                    {
                                        told.Add(other.Packed ^ ((ulong)(uint)a.Location.Index << 40));
                                    }
                                }

                                string place = CountyName(a.Location);
                                ulong pid = id.Packed;
                                Emit(step, "supply_red", o => o.Prop("title", "Голод в войске").Prop("text", place + " не прокормит столько людей: войско тает от болезней и голода. Уведите часть или идите дальше.").Prop("army", H(pid)), feedOnly: !open);
                            }
                        }
                    }

                    continue;
                }

                bool enemy = !WarQueries.EnemyWar(w, Player, a.Owner).IsNone;
                if (RaidIndex(id) >= 0)
                {
                    // Raids are announced by the alert ladder (CollectLadder, 16 §2.6.1).
                    continue;
                }

                if (enemy)
                {
                    NoteNear(step, id, a);
                }
            }

            FlushMustered(step);
        }

        // ------------------------------------------------------------------ 24 §2.4–2.5: one line instead of many

        /// <summary>What was told of an enemy army near our land.</summary>
        private sealed class NearMemo
        {
            public WarId War;
            public GameDate Told;
            public bool Stopped; // a window was due for it: one for an army in a war
            public bool Near;
            public bool Inside;
        }

        /// <summary>
        /// «Враг у границы» (24 §2.4): the first army of a war and any army that stands in our own land or a vassal's stop the clock, each
        /// army at most once; every other one is told from above. The same army that came back, or crossed the border after its
        /// window, is told again only when <c>enemy_near_days</c> are over — before that it is a line of the feed.
        /// </summary>
        private void NoteNear(StepEvents step, ArmyId id, in ArmyRow a)
        {
            _near.TryGetValue(id.Packed, out NearMemo? m);
            if (!NearMyLand(a))
            {
                if (m != null)
                {
                    m.Near = false;
                    m.Inside = false;
                }

                return;
            }

            bool inside = MyCounty(a.Location);
            WarId war = WarQueries.EnemyWar(World, Player, a.Owner);
            bool stop;
            bool feedOnly = false;
            if (m == null || m.War != war)
            {
                m = new NearMemo { War = war };
                _near[id.Packed] = m;
                stop = _nearWars.Add(war.Packed) || inside;
            }
            else if (!m.Near || (inside && !m.Inside))
            {
                stop = inside && !m.Stopped;
                feedOnly = !stop && World.Date - m.Told < Balance.Pace.ToastEnemyNearDays;
            }
            else
            {
                m.Inside = inside;
                return;
            }

            m.Near = true;
            m.Inside = inside;
            m.Stopped |= stop;
            if (!feedOnly)
            {
                m.Told = World.Date;
            }

            string place = CountyName(a.Location);
            int men = a.Men;
            CharacterId owner = a.Owner;
            string key = CountyKey(a.Location);
            bool window = ModeOf("enemy_near", stop) == "pause";
            Emit(step, "enemy_near", o =>
            {
                o.Prop("title", "Враг у границы").Prop("text", "Войско " + Name(owner) + " (" + Ru.Men(men) + ") в " + place + ".").Prop("army", H(id.Packed)).Prop("county", key);
                if (!feedOnly)
                {
                    WriteMusterProp(o, window ? string.Empty : "enemy_near", new MusterAsk { War = war, Army = id });
                }
            }, alarm: stop, feedOnly: feedOnly);
        }

        /// <summary>
        /// The player's army has come together: it waits for the others of the same days (<see cref="FlushMustered"/>). The standing
        /// household was never called, and a part split off an army on the march is no news.
        /// </summary>
        private void NoteMustered(ArmyId id, in ArmyRow a)
        {
            if (a.State == ArmyState.Mustering)
            {
                _musterCalled.Add(id.Packed);
                return;
            }

            if ((a.Flags & ArmyFlags.Household) != 0 || !_musterAlerted.Add(id.Packed) || (a.MusteredOn.Days <= 0 && !_musterCalled.Contains(id.Packed)))
            {
                return;
            }

            if (_musterReady.Count == 0)
            {
                _musterFirst = World.Date;
            }

            _musterReady.Add(id);
        }

        /// <summary>
        /// «Войско собрано» (24 §2.5): one line when the last army of the call is ready, or <c>merge_days</c> after the first one. A
        /// second one within <c>mustered_days</c> is a line of the feed.
        /// </summary>
        private void FlushMustered(StepEvents step)
        {
            if (_musterReady.Count == 0)
            {
                return;
            }

            World w = World;
            if (w.Date - _musterFirst < Balance.Pace.ToastMergeDays)
            {
                foreach (ArmyId id in w.Armies)
                {
                    ArmyRow a = w.Armies.Get(id);
                    if (a.Owner == Player && a.State == ArmyState.Mustering)
                    {
                        return;
                    }
                }
            }

            int men = 0;
            ArmyId big = ArmyId.None;
            var shires = new HashSet<CountyId>();
            foreach (ArmyId id in _musterReady)
            {
                if (!w.Armies.Contains(id) || w.Armies.Get(id).Owner != Player || w.Armies.Get(id).Men <= 0)
                {
                    continue; // sent home, or joined another army that is told of by itself
                }

                int n = w.Armies.Get(id).Men;
                men += n;
                big = big.IsNone || n > w.Armies.Get(big).Men ? id : big;
                foreach (ArmyUnitRow u in w.Wars.Units)
                {
                    if (u.Army == id && u.Arrived && !u.Origin.IsNone)
                    {
                        shires.Add(u.Origin);
                    }
                }
            }

            _musterReady.Clear();
            if (big.IsNone)
            {
                return;
            }

            bool feedOnly = _musterTold.Days > 0 && w.Date - _musterTold < Balance.Pace.ToastMusteredDays;
            if (!feedOnly)
            {
                _musterTold = w.Date;
            }

            string place = CountyName(w.Armies.Get(big).Location);
            bool many = shires.Count > 1;
            string people = Thousands(men) + Ru.Plural(men, "человек", "человека", "человек").Substring(Ru.Int(men).Length);
            Emit(step, "mustered", o => o.Prop("title", many ? "Собралось " + people + " из " + Ru.Plural(shires.Count, "края", "краёв", "краёв") : "Войско собрано")
                .Prop("text", many ? place + "." : place + ", " + Ru.Men(men) + ".").Prop("army", H(big.Packed)).Prop("men", men).Prop("counties", shires.Count), feedOnly: feedOnly);
        }

        /// <summary>The numbers the page merges and counts by (<c>balance/pace.yaml</c>, 24 §2.6): it has none of its own.</summary>
        private void WritePace(JsonOut o)
        {
            MK.Sim.Balance.PaceRules p = Balance.Pace;
            o.Obj().Prop("supplyDays", p.ToastSupplyDays).Prop("enemyNearDays", p.ToastEnemyNearDays).Prop("musteredDays", p.ToastMusteredDays).Prop("mergeDays", p.ToastMergeDays).End();
        }

        internal int TotalMenIn(CountyId county, CharacterId owner)
        {
            int n = 0;
            foreach (ArmyId id in World.Armies)
            {
                ArmyRow a = World.Armies.Get(id);
                if (a.Owner == owner && a.Location == county)
                {
                    n += a.Men;
                }
            }

            return n;
        }

        internal int RaidIndex(ArmyId army)
        {
            List<RaidRow> raids = World.Wars.Ext.Raids;
            for (int i = 0; i < raids.Count; i++)
            {
                if (raids[i].Army == army)
                {
                    return i;
                }
            }

            return -1;
        }

        private bool NearMyLand(in ArmyRow a)
        {
            if (MyCounty(a.Location))
            {
                return true;
            }

            ReadOnlySpan<MK.Sim.Map.CountyLink> links = World.Adjacency.Neighbours(a.Location);
            for (int i = 0; i < links.Length; i++)
            {
                if (MyCounty(links[i].To))
                {
                    return true;
                }
            }

            return false;
        }

        private void YearSummary(StepEvents step)
        {
            World w = World;
            Fx gold = w.Rulers.Contains(Player) ? w.Rulers.Get(Player).Gold : Fx.Zero;
            Fx delta = gold - _yearGold;
            int year = w.Date.Year - 1;
            var lines = new List<string>();
            for (int i = Chronicle.Count - 1; i >= _yearStartChronicle && i >= 0 && lines.Count < 3; i--)
            {
                if (Chronicle[i].Mine && Chronicle[i].Kind != "army")
                {
                    lines.Add(Chronicle[i].Text);
                }
            }

            List<CountyId> dom = OwnDomain();
            int counties = dom.Count;
            int realm = WarDiplomacy.RealmCounties(w, Player);
            int dev = 0;
            foreach (CountyId c in dom)
            {
                dev += w.Counties.Get(c).Development;
            }

            Emit(step, "year", o =>
            {
                o.Prop("title", "Итог " + Ru.Int(year) + " года").Prop("text", "Казна " + gold.ToString(0) + " (" + (delta >= Fx.Zero ? "+" : string.Empty) + delta.ToString(0) + " за год)")
                    .Prop("year", year).Prop("gold", gold, 0).Prop("goldDelta", delta, 0).Prop("counties", counties).Prop("realm", realm)
                    .Prop("development", dom.Count > 0 ? Fx.FromRatio(dev, dom.Count) : Fx.Zero, 1)
                    .Prop("army", Mobilization.FullStrength(w, Balance, Rules!, Player));
                o.Key("events").Arr();
                foreach (string l in lines)
                {
                    o.Str(l);
                }

                o.End();
            });
            _yearGold = gold;
            _yearStartChronicle = Chronicle.Count;
        }

        private string StepJson(StepEvents step, int done, bool drainRp = true)
        {
            var o = new JsonOut();
            o.Obj().Prop("ok", true).Prop("days", done).Prop("date", World.Date.ToString()).Prop("dateText", Ru.Date(World.Date))
                .Prop("season", Ru.SeasonKey(World.Date)).Prop("day", World.Date.Days).Prop("hash", Hex(World.ComputeHash()))
                .Prop("paused", step.Pause).Prop("gameOver", GameOver).Prop("player", H(Player.Packed))
                .Prop("cardBattles", World.Wars.Ext.Attack.CardMode(Player));
            o.Key("pace");
            WritePace(o);
            o.Key("events").Arr();
            foreach (string e in step.Events)
            {
                o.Raw(e);
            }

            o.End();
            o.Key("hud");
            WriteHud(o);
            o.Key("map");
            WriteMap(o);
            o.Key("alerts");
            WriteAlerts(o);
            o.Key("threats");
            WriteThreats(o);
            o.Key("works");
            WriteWorks(o);
            o.Prop("pending", PendingDecisions());
            o.Key("deeds");
            WriteDeedsBrief(o);
            if (World.RoleplayEnabled && drainRp)
            {
                WriteRp(o);
            }
            else
            {
                o.Key("rpEvents").Arr().End();
                o.Key("rpToasts").Arr().End();
            }

            o.End();
            return o.ToString();
        }

        /// <summary>The state JSON without advancing (after Init, Load and Submit).</summary>
        public string State() => StepJson(new StepEvents(), 0, false);
    }
}
