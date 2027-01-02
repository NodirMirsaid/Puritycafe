using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MK.Content.Loading;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>Start options of a game (S0): pack, seed, «Летопись / Свободно», difficulty, the player's character.</summary>
    public sealed class GameOptions
    {
        /// <summary>Content pack.</summary>
        public string Pack { get; set; } = "bi-867";

        /// <summary>World seed (17 §10: the prototype seed is 867).</summary>
        public ulong Seed { get; set; } = 867;

        /// <summary><c>chronicle</c> («Летопись»: historical births, arrivals and deaths) or <c>free</c> («Свободно»).</summary>
        public string Mode { get; set; } = "chronicle";

        /// <summary><c>chronicler</c> («Летописец», soft AI) or <c>warlord</c> («Воевода», normal AI).</summary>
        public string Difficulty { get; set; } = "chronicler";

        /// <summary>Content id of the player's character (17 §1.1: Æthelred I).</summary>
        public string Player { get; set; } = "ch.aethelred_i";
    }

    /// <summary>
    /// One game (17 §9.2): the day-0 world of a pack, the simulation with life and war, the player's character and the
    /// journal of the player's commands. Everything that changes the world goes through <see cref="Submit"/> (a command
    /// executed on the next day) or the simulation tick; views, alerts and forecasts only read. A save is the start
    /// options plus the journal; loading replays it day by day and checks the hash (17 §9.2 Save/Load).
    /// </summary>
    public sealed partial class Session
    {
        /// <summary>
        /// Save format version: 2 — the war of cards and dice (19), 3 — the quieter pace of «Вести» (docs/dev/event-pace.md;
        /// the journal is the same, the rules that replay it are not), 4 — the rules of the realm menus, волна M2 (20 §8.1: удел,
        /// недоимки вассалов, вольный Корнуолл, родственные союзы, Соглядатай), 5 — «Главы» и «Дела» (21 «Завязка»: состояние дел в хеше,
        /// команда «Забрать награду»; ход мира без этой команды прежний), 6 — бой трёх Колонн в мире
        /// (22 §4: battle_deploy, battle_order, set_battle_step; прежний battle_card читается как «доверить воеводе»), 7 — зов по ширам
        /// (23 §2.4, §7.5: остаток широв, повторный зов и Подмога, raise_army {who}, declare_war {muster}; raise_army без слова — «все»), 8 — одно место сбора, Повод,
        /// свой припас и сроки Великого войска (23 §2.5, §6.3, §7.5: raise_army {point}; без места — место правила), 9 — строй войска
        /// (23 §4, §7.5: set_array, battle_deploy {formation, remember}; бой открывается строем игрока, расстановка — с первой ступени), 10 — малые работы и
        /// новые цены стройки, тихий год (24 §2.3, §4.2–4.3: field_work; первая ступень 60 золотых и 8 месяцев, римская стена 45 и 6).
        /// </summary>
        public const int SaveVersion = 10;

        /// <summary>The honest notice shown when a save of older rules is replayed by the new ones (19 §11.2).</summary>
        public const string OldRulesWarning = "Сохранение сделано до переделки войны: летопись пересчитана по новым правилам, ход событий мог измениться";

        /// <summary>The notice for a save of the war of cards and dice, before the battle of three Колонны (22 §11.4).</summary>
        public const string OldBattleWarning = "Сохранение сделано до боя на трёх Колоннах: бои теперь идут по новым правилам, летопись пересчитана, ход войны мог измениться";

        /// <summary>The notice for a save of the three Колонны, before the muster by shires (23 §7.5).</summary>
        public const string OldMusterWarning = "Сохранение сделано до зова по ширам: знамёна теперь созывают по новым правилам, летопись пересчитана, ход войны мог измениться";

        /// <summary>The notice for a save of the muster by shires, before the one muster point (23 §7.5).</summary>
        public const string OldPointWarning = "Сохранение сделано до одного места сбора: знамёна и Великое войско теперь ходят по новым правилам, летопись пересчитана, ход войны мог измениться";

        /// <summary>The notice for a save of the one muster point, before the строй of an army (23 §7.5).</summary>
        public const string OldArrayWarning = "Сохранение сделано до строя войска: бои теперь открываются вашим строем, летопись пересчитана, ход войны мог измениться";

        /// <summary>The notice for a save of the строй, before the малые работы, the new prices of building and the quiet year (24).</summary>
        public const string OldWorksWarning = "Сохранение сделано до малых работ: стройка теперь дешевле и быстрее, вести приходят реже, летопись пересчитана, ход событий мог измениться";

        /// <summary>
        /// The layout of the war rules, written to a save as <c>warLayout</c>: 13 — the battle of three Колонны, 14 — the muster by shires, 15 — one muster point and the days of the Great Army, 16 — the строй of an army, 17 — the field of a county with the works of man. The saves of the
        /// earlier versions do not carry it. A package that leaves the war alone leaves this number alone, and its saves are
        /// told about by a notice of their own.
        /// </summary>
        private const int WarLayout = 17;

        /// <summary>True when the loaded save was made by older rules (save version or hash layout below the current).</summary>
        public bool LoadedOldRules { get; private set; }

        /// <summary>The notice for the loaded save of older rules: what changed since that save (empty when the rules are current).</summary>
        public string LoadedOldRulesWarning { get; private set; } = string.Empty;

        private readonly List<JournalLine> _journal = new List<JournalLine>();
        private readonly Dictionary<string, CountyId> _countyById = new Dictionary<string, CountyId>(StringComparer.Ordinal);
        private readonly Dictionary<string, TitleId> _titleById = new Dictionary<string, TitleId>(StringComparer.Ordinal);
        private readonly List<string> _countyIds = new List<string>();
        private readonly PlayerSuccession _handover;
        private readonly AutopauseSettings _settings = new AutopauseSettings();
        private int _warCursor;
        private int _battleCursor;
        private int _lifeCursor;
        private int _cmdCursor;
        private bool _replaying;

        private Session(GameOptions options, LoadedWorld lw, Simulation sim, BalanceTables balance, PlayerSuccession handover)
        {
            Options = options;
            Loaded = lw;
            Sim = sim;
            Balance = balance;
            _handover = handover;
            if (lw.Manifest != null)
            {
                Era = lw.Manifest.Era;
            }
        }

        /// <summary>Start options.</summary>
        public GameOptions Options { get; }

        /// <summary>The loaded world with its content id maps.</summary>
        public LoadedWorld Loaded { get; }

        /// <summary>The simulation.</summary>
        public Simulation Sim { get; }

        /// <summary>The world.</summary>
        public World World => Sim.World;

        /// <summary>Balance tables of this game (war difficulty set from the options).</summary>
        public BalanceTables Balance { get; }

        /// <summary>Pack era.</summary>
        public string Era { get; } = string.Empty;

        /// <summary>The player's current character (moves to the heir on death, 17 §7.1).</summary>
        public CharacterId Player => _handover.Player;

        /// <summary>True when the player's house has no heir left (17 §7.1 «Конец рода»).</summary>
        public bool GameOver => _handover.GameOver;

        internal WarRules? Rules => Balance.War;

        internal List<ChronicleEntry> Chronicle { get; } = new List<ChronicleEntry>();

        internal AutopauseSettings Settings => _settings;

        /// <summary>
        /// Builds a game from content and balance directories (the browser host writes them into its in-memory file system
        /// first): validates the pack, builds the day-0 world with the seed, marks the player's character and creates the
        /// simulation with the life cycle and the war system.
        /// </summary>
        public static Session Create(string contentRoot, string balanceRoot, GameOptions options)
        {
            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            LoadResult load = ContentLoader.Load(contentRoot, options.Pack, new LoadOptions());
            if (load.Pack == null || load.HasErrors)
            {
                throw new InvalidDataException("content pack " + options.Pack + " has errors");
            }

            BalanceTables balance = BalanceLoader.LoadDirectory(balanceRoot);
            StartRules start = BalanceLoader.LoadStartRules(balanceRoot, load.Pack.Manifest.Era);
            DemographyTables demography = DemographyLoader.LoadDirectory(balanceRoot);
            if (balance.War != null)
            {
                balance.War.Difficulty = options.Difficulty == "warlord" ? AiDifficulty.Normal : AiDifficulty.Soft;
            }

            LoadedWorld lw = WorldLoader.Build(load, balance, start, new WorldLoadOptions { Seed = options.Seed });
            CharacterId player = lw.Character(options.Player);
            if (player.IsNone)
            {
                throw new InvalidDataException("player character " + options.Player + " is not in the pack");
            }

            PlayerControl.SetPlayer(lw.World, player);
            var lifeOptions = new LifeOptions
            {
                Mode = options.Mode == "free" ? HistoryMode.Free : HistoryMode.Chronicle,
                HistoricalDeaths = options.Mode != "free",
                PlayerHistoricalDeath = options.Mode != "free",
            };
            var sim = new Simulation(lw.World, balance, new LifeSettings(demography, lifeOptions, lw.Life));

            // «Главы» and «Дела» (21 «Завязка»): on from day 0 for the player's line.
            MK.Sim.Deeds.DeedSystem.Enable(lw.World);
            var handover = new PlayerSuccession(player);
            var s = new Session(options, lw, sim, balance, handover);
            s._packDirectory = Path.Combine(contentRoot, options.Pack);
            s.IndexContent(load);
            s.IndexChapters(load);
            s._deedCursor = lw.World.Deeds.Log.Count; // the opening of the first chapter is the start of the game, not news
            s.AttachViews(balanceRoot);
            s.UpdateFogMemory();
            s._yearGold = lw.World.Rulers.Contains(player) ? lw.World.Rulers.Get(player).Gold : Fx.Zero;
            s.AddChronicle(lw.World.Date, "start", "Начало правления: " + s.Name(player) + ", " + s.TitleName(lw.World.Characters.Get(player).PrimaryTitle) + ".", CountyId.None);
            return s;
        }

        /// <summary>Content id of a county handle (empty when unknown).</summary>
        public string CountyKey(CountyId id) => id.Index >= 0 && id.Index < _countyIds.Count ? _countyIds[id.Index] : string.Empty;

        /// <summary>County handle of a content id.</summary>
        public CountyId County(string? id) => id != null && _countyById.TryGetValue(id, out CountyId c) ? c : CountyId.None;

        /// <summary>Title handle of a content id.</summary>
        public TitleId Title(string? id) => id != null && _titleById.TryGetValue(id, out TitleId t) ? t : TitleId.None;

        /// <summary>Display name of a character.</summary>
        public string Name(CharacterId id)
        {
            if (id.IsNone || !World.Characters.Contains(id))
            {
                return "—";
            }

            string n = Loaded.Name(id);
            return n.Length > 0 ? n : FallbackName(id);
        }

        // Пулы имён пакета кончаются около 1100 года, и у позже рождённых имени в мире нет. Хост показывает имя из этого
        // списка по номеру слота. Это только подпись: в мир и в хеш оно не попадает [ИГРА].
        private static readonly string[] FallbackMale =
        {
            "Эдгар", "Эдуард", "Эдмунд", "Альфред", "Освальд", "Годвин", "Гарольд", "Леофрик", "Вульфстан", "Эдвин",
            "Ательстан", "Сигеберт", "Эльфрик", "Бритнот", "Оффа", "Кенред", "Эдви", "Этельвард", "Вигхард", "Осрик",
        };

        private static readonly string[] FallbackFemale =
        {
            "Эдит", "Годгифу", "Эльфгифу", "Этельфледа", "Эадгифу", "Вульфрун", "Эльфлед", "Леофгифу", "Эльфрида", "Хильда",
        };

        private string FallbackName(CharacterId id)
        {
            bool female = (World.Characters.Get(id).Flags & CharacterFlags.Female) != 0;
            string[] pool = female ? FallbackFemale : FallbackMale;
            return pool[(int)((uint)id.Index % (uint)pool.Length)];
        }

        /// <summary>Display name of a title.</summary>
        public string TitleName(TitleId id)
        {
            string n = id.IsNone ? string.Empty : Loaded.Name(id);
            return n.Length > 0 ? n : "—";
        }

        /// <summary>Display name of a county (its county title).</summary>
        public string CountyName(CountyId id) => World.Counties.Contains(id) ? TitleName(World.Counties.Get(id).Title) : "—";

        /// <summary>Packed id as a JSON string (64-bit handles do not fit JS numbers).</summary>
        internal static string H(ulong packed) => packed.ToString(CultureInfo.InvariantCulture);

        internal static ulong ParseH(string? s) => s != null && ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out ulong v) ? v : 0UL;

        // ------------------------------------------------------------------ advance

        /// <summary>
        /// Simulates up to <paramref name="days"/> days, one tick at a time, and stops after the first day that raised an
        /// autopause in «Пауза» mode (17 §3.3, §9.2). Returns the step result JSON.
        /// </summary>
        public string Advance(int days)
        {
            days = Math.Max(0, Math.Min(days, 3660));
            var step = new StepEvents();
            int done = 0;
            for (int i = 0; i < days && !GameOver; i++)
            {
                TickOne(step);
                done++;
                if (step.Pause)
                {
                    break;
                }
            }

            return StepJson(step, done);
        }

        private int _ticked;

        private void TickOne(StepEvents step)
        {
            // «Сначала осмотритесь» (A-01) — совет первых минут: как только часы прожили хоть пару дней (не один день
            // приказа на паузе), он больше не всплывает на каждой паузе посреди войны
            if (++_ticked > 1)
            {
                _view.MarkDone("A-01");
            }

            Sim.Tick();
            _handover.Update(World);
            // the fog memory (MapRelations.cs) lives day by day, so a replayed save rebuilds it the same
            UpdateFogMemory();
            UpdateMusterSign();
            Collect(step);
        }

        /// <summary>
        /// Queues a player command (17 §9.2 Submit): parsed by <see cref="CommandMapper"/>, checked against today's world
        /// (a command that would be refused is not queued) and executed on the next day.
        /// </summary>
        public string Submit(string commandJson)
        {
            var o = new JsonOut();
            Command? cmd;
            string? error;
            try
            {
                cmd = CommandMapper.Map(this, JsonValue.Parse(commandJson), out error);
            }
            catch (FormatException ex)
            {
                cmd = null;
                error = ex.Message;
            }

            if (cmd == null)
            {
                return o.Obj().Prop("status", "rejected").Prop("reason", "Неверная команда").Prop("detail", error ?? string.Empty).End().ToString();
            }

            string? why = cmd.Validate(World, Balance);
            if (why != null)
            {
                return o.Obj().Prop("status", "rejected").Prop("reason", cmd is SetArrayCommand || cmd is BattleDeployCommand ? LineReasonRu(why) : cmd is FieldWorkCommand ? FieldReasonRu(why) : RefusalRu(why, (cmd as RaiseArmyCommand)?.Point ?? CountyId.None)).Prop("detail", why).End().ToString();
            }

            _journal.Add(new JournalLine(World.Date.Days, commandJson));
            Sim.Submit(cmd);
            if (cmd is ChooseEventOptionCommand ce)
            {
                NoteEventChoice(ce.Instance, ce.Option);
            }

            _view.NoteCommand(cmd.Type);
            NoteLesson(cmd);
            return o.Obj().Prop("status", "queued").Prop("executeOn", cmd.ExecuteOn.ToString()).Prop("kind", cmd.Type.ToString()).End().ToString();
        }

        // ------------------------------------------------------------------ save / load

        /// <summary>Save (17 §9.2): version, start options, current date and hash, the command journal (day, JSON).</summary>
        public string Save()
        {
            var o = new JsonOut();
            o.Obj().Prop("format", "mk.play.save").Prop("version", SaveVersion)
                .Prop("pack", Options.Pack).Prop("seed", H(Options.Seed)).Prop("mode", Options.Mode).Prop("difficulty", Options.Difficulty).Prop("player0", Options.Player)
                .Prop("date", World.Date.ToString()).Prop("day", World.Date.Days).Prop("hash", Hex(World.ComputeHash()))
                .Prop("hashLayout", World.HashLayoutVersion).Prop("warLayout", WarLayout);
            o.Key("journal").Arr();
            foreach (JournalLine j in _journal)
            {
                o.Obj().Prop("day", j.Day).Key("cmd").Raw(j.Json).End();
            }

            o.End();
            o.Key("dismissed").Arr();
            foreach (KeyValuePair<string, GameDate> d in _view.Dismissed())
            {
                o.Obj().Prop("id", d.Key).Prop("until", d.Value.Days).End();
            }

            o.End();
            o.Prop("engineJournal", Sim.Journal.ToText());
            o.End();
            return o.ToString();
        }

        /// <summary>
        /// Rebuilds a game from a save: same options, the journal commands re-submitted on their days, day-by-day ticks up to
        /// the saved date; the hash must match the saved one.
        /// </summary>
        public static Session Load(string contentRoot, string balanceRoot, string saveJson, out bool hashMatches)
        {
            JsonValue v = JsonValue.Parse(saveJson);
            if (v.Str("format") != "mk.play.save")
            {
                throw new FormatException("not a save");
            }

            var options = new GameOptions
            {
                Pack = v.Str("pack") ?? "bi-867",
                Seed = ParseH(v.Str("seed")),
                Mode = v.Str("mode") ?? "chronicle",
                Difficulty = v.Str("difficulty") ?? "chronicler",
                Player = v.Str("player0") ?? "ch.aethelred_i",
            };
            Session s = Create(contentRoot, balanceRoot, options);
            int target = v.Int("day");
            JsonValue journal = v["journal"];
            int next = 0;
            s._replaying = true;
            var step = new StepEvents();
            while (true)
            {
                while (next < journal.Items.Count && journal.Items[next].Int("day") == s.World.Date.Days)
                {
                    string cmd = ToJson(journal.Items[next]["cmd"]);
                    s.Submit(cmd);
                    next++;
                }

                if (s.World.Date.Days >= target)
                {
                    break;
                }

                s.TickOne(step);
                step.Clear();
            }

            s._replaying = false;
            JsonValue dismissed = v["dismissed"];
            if (dismissed.Kind == JsonKind.Array)
            {
                foreach (JsonValue d in dismissed.Items)
                {
                    s._view.Dismiss(d.Str("id") ?? string.Empty, new GameDate(d.Int("until")), 0);
                }
            }

            hashMatches = Hex(s.World.ComputeHash()) == v.Str("hash");
            int version = v.Int("version", 1);
            int layout = v.Int("hashLayout", 0);
            s.LoadedOldRules = version < SaveVersion || layout < World.HashLayoutVersion || v.Int("warLayout", 0) < WarLayout;
            s.LoadedOldRulesWarning = !s.LoadedOldRules ? string.Empty
                : version < 2 ? OldRulesWarning : version < 6 ? OldBattleWarning : version < 7 ? OldMusterWarning : version < 8 ? OldPointWarning : version < 9 ? OldArrayWarning : OldWorksWarning;
            return s;
        }

        internal static string Hex(ulong h) => "0x" + h.ToString("X16", CultureInfo.InvariantCulture);

        /// <summary>Re-serializes a parsed JSON value (journal replay).</summary>
        private static string ToJson(JsonValue v)
        {
            var o = new JsonOut();
            Write(o, v);
            return o.ToString();
        }

        private static void Write(JsonOut o, JsonValue v)
        {
            switch (v.Kind)
            {
                case JsonKind.Object:
                    o.Obj();
                    foreach (KeyValuePair<string, JsonValue> m in v.Members)
                    {
                        o.Key(m.Key);
                        Write(o, m.Value);
                    }

                    o.End();
                    break;
                case JsonKind.Array:
                    o.Arr();
                    foreach (JsonValue i in v.Items)
                    {
                        Write(o, i);
                    }

                    o.End();
                    break;
                case JsonKind.String: o.Str(v.Text); break;
                case JsonKind.Number: o.Raw(v.NumberText); break;
                case JsonKind.Bool: o.Bool(v.Flag); break;
                default: o.Null(); break;
            }
        }

        /// <summary>Autopause modes from the settings screen S18: <c>{"war_declared":"pause", ...}</c>.</summary>
        public string Configure(string settingsJson)
        {
            JsonValue v = JsonValue.Parse(settingsJson);
            foreach (KeyValuePair<string, JsonValue> m in v.Members)
            {
                if (m.Key == "debug" && m.Value.Kind == JsonKind.Bool)
                {
                    _rpDebug = m.Value.Flag;
                }
                else if (m.Value.Kind == JsonKind.String)
                {
                    _settings.Set(m.Key, m.Value.Text);
                }
            }

            return _settings.ToJson();
        }

        private void IndexContent(LoadResult load)
        {
            foreach (MK.Content.Model.CountyRecord c in load.Pack!.Counties)
            {
                CountyId id = Loaded.County(c.Id);
                if (id.IsNone)
                {
                    continue;
                }

                _countyById[c.Id] = id;
                while (_countyIds.Count <= id.Index)
                {
                    _countyIds.Add(string.Empty);
                }

                _countyIds[id.Index] = c.Id;
            }

            foreach (MK.Content.Model.CharacterRecord ch in load.Pack.Characters)
            {
                _people.Add(ch.Id);
                CharacterId id = Loaded.Character(ch.Id);
                if (!id.IsNone)
                {
                    _charKeys[id.Packed] = ch.Id;
                }
            }

            foreach (MK.Content.Model.TitleRecord t in load.Pack.Titles)
            {
                TitleId id = Loaded.Title(t.Id);
                if (!id.IsNone)
                {
                    _titleById[t.Id] = id;
                }
            }

            foreach (CountyId c in World.Counties)
            {
                TitleId t = World.Counties.Get(c).Title;
                string key = Loaded.ContentId(t);
                if (key.Length > 0)
                {
                    _titleById[key] = t;
                }
            }
        }

        private readonly struct JournalLine
        {
            public JournalLine(int day, string json)
            {
                Day = day;
                Json = json;
            }

            public int Day { get; }

            public string Json { get; }
        }
    }
}
