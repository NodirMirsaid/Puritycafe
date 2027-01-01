using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Views
{
    /// <summary>Kind of a chronicle entry (S17 «Летопись»).</summary>
    public enum ChronicleKind : byte
    {
        /// <summary>A child born in the player's house.</summary>
        Birth = 1,

        /// <summary>A death in the player's house.</summary>
        Death = 2,

        /// <summary>A marriage in the player's house.</summary>
        Marriage = 3,

        /// <summary>The player's flag passed to the heir (S16).</summary>
        Accession = 4,

        /// <summary>«Конец рода».</summary>
        LineEnded = 5,

        /// <summary>A «Весть» answered or closed.</summary>
        Event = 6,

        /// <summary>A war of the player declared.</summary>
        WarDeclared = 7,

        /// <summary>A war of the player ended.</summary>
        Peace = 8,

        /// <summary>A county of the player's realm taken, or one taken by the player.</summary>
        Occupied = 9,

        /// <summary>A battle of the player.</summary>
        Battle = 10,
    }

    /// <summary>One line of the chronicle.</summary>
    public sealed class ChronicleEntry
    {
        /// <summary>Day.</summary>
        public GameDate Date { get; internal set; }

        /// <summary>Kind.</summary>
        public ChronicleKind Kind { get; internal set; }

        /// <summary>Weight for the «3 события года» of the year card (higher first).</summary>
        public int Weight { get; internal set; }

        /// <summary>Text (Russian).</summary>
        public string TextRu { get; internal set; } = string.Empty;
    }

    /// <summary>S17 «Итог года» (17 §4.1): treasury, Обжитость, army, prestige and the 3 main events of the year.</summary>
    public sealed class YearSummary
    {
        /// <summary>The year summed up.</summary>
        public int Year { get; internal set; }

        /// <summary>The player character on 1 January.</summary>
        public CharacterId Ruler { get; internal set; }

        /// <summary>Treasury now (whole gold).</summary>
        public int Gold { get; internal set; }

        /// <summary>Treasury change over the year.</summary>
        public int GoldDelta { get; internal set; }

        /// <summary>Sum of Обжитость of the domain counties now.</summary>
        public int Development { get; internal set; }

        /// <summary>Change of <see cref="Development"/> over the year.</summary>
        public int DevelopmentDelta { get; internal set; }

        /// <summary>Counties of the realm now.</summary>
        public int Counties { get; internal set; }

        /// <summary>Change of <see cref="Counties"/> over the year.</summary>
        public int CountiesDelta { get; internal set; }

        /// <summary>Men in the player's armies in the field now.</summary>
        public int ArmyInField { get; internal set; }

        /// <summary>Levy the realm could raise now (the «всего» of the HUD).</summary>
        public int ArmyTotal { get; internal set; }

        /// <summary>Prestige now (the «Признание» of 11 §3.5 is not modelled yet; prestige stands in).</summary>
        public int Prestige { get; internal set; }

        /// <summary>Change of prestige over the year.</summary>
        public int PrestigeDelta { get; internal set; }

        /// <summary>The 3 main events of the year (Russian lines).</summary>
        public List<string> Events { get; } = new List<string>();
    }

    /// <summary>
    /// The chronicle of the player's line and the year cards (S17), recorded by observing the world after every tick: the
    /// life journal, the war journal and the resolved «Вести». Read-only: it never changes the world and is not hashed (a
    /// replayed journal rebuilds it). Attach it to a simulation with <see cref="Attach"/>.
    /// </summary>
    public sealed class Chronicle : IDailySystem
    {
        private readonly ViewNamer _names;
        private readonly List<ChronicleEntry> _entries = new List<ChronicleEntry>();
        private readonly List<YearSummary> _years = new List<YearSummary>();
        private int _lifeCursor;
        private int _warCursor;
        private int _eventCursor;
        private int _yearStartEntry;
        private Snapshot _start;
        private bool _hasStart;

        private struct Snapshot
        {
            public int Gold;
            public int Development;
            public int Counties;
            public int Prestige;
        }

        /// <summary>Creates a chronicle.</summary>
        public Chronicle(ViewNamer names)
        {
            _names = names ?? throw new ArgumentNullException(nameof(names));
        }

        /// <inheritdoc/>
        public string Name => "views.chronicle";

        /// <summary>Entries in the order they happened.</summary>
        public IReadOnlyList<ChronicleEntry> Entries => _entries;

        /// <summary>Year cards, oldest first.</summary>
        public IReadOnlyList<YearSummary> Years => _years;

        /// <summary>The last year card (null before the first 1 January).</summary>
        public YearSummary? LastYear => _years.Count > 0 ? _years[_years.Count - 1] : null;

        /// <summary>Adds a chronicle to the end of the late daily systems of <paramref name="sim"/> (it only reads).</summary>
        public static Chronicle Attach(Simulation sim, ViewNamer? names = null)
        {
            if (sim is null)
            {
                throw new ArgumentNullException(nameof(sim));
            }

            var c = new Chronicle(names ?? new ViewNamer(sim.World));
            c.Begin(sim.World);
            sim.LateDaily.Add(c);
            return c;
        }

        /// <summary>Takes the start snapshot of the current year (called by <see cref="Attach"/>).</summary>
        public void Begin(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            _lifeCursor = world.LifeLog?.Events.Count ?? 0;
            _warCursor = world.Wars.Log.Events.Count;
            _eventCursor = world.Events.History.Count;
            CharacterId p = PlayerControl.Current(world);
            _hasStart = !p.IsNone;
            _start = _hasStart ? Take(world, p) : default;
            _yearStartEntry = _entries.Count;
        }

        /// <inheritdoc/>
        public void RunDaily(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId p = PlayerControl.Current(world);
            CharacterId anyPlayer = p.IsNone ? LastPlayer(world) : p;
            HouseId house = anyPlayer.IsNone ? HouseId.None : world.Characters.Get(anyPlayer).House;
            ReadLife(world, house);
            ReadWars(world, p);
            ReadEvents(world);

            if (ctx.Date.Day == 1 && ctx.Date.Month == 1)
            {
                CloseYear(world, p, ctx.Date.Year - 1);
            }
        }

        private void ReadLife(World world, HouseId house)
        {
            LifeLog? log = world.LifeLog;
            if (log == null)
            {
                return;
            }

            for (; _lifeCursor < log.Events.Count; _lifeCursor++)
            {
                LifeEvent e = log.Events[_lifeCursor];
                bool ours = !house.IsNone && world.Characters.Contains(e.Subject) && world.Characters.Get(e.Subject).House == house;
                switch (e.Kind)
                {
                    case LifeEventKind.Birth:
                    case LifeEventKind.HistoricalBirth:
                        if (ours)
                        {
                            Add(e.Date, ChronicleKind.Birth, 3, "Родился " + _names.Of(e.Subject) + " — новый член дома");
                        }

                        break;
                    case LifeEventKind.Death:
                    case LifeEventKind.HistoricalDeath:
                        if (ours && (world.Characters.Get(e.Subject).Flags & CharacterFlags.Player) == 0)
                        {
                            Add(e.Date, ChronicleKind.Death, 4, "Умер " + _names.Of(e.Subject));
                        }

                        break;
                    case LifeEventKind.Marriage:
                    case LifeEventKind.HistoricalMarriage:
                    case LifeEventKind.ArrangedMarriage:
                    {
                        bool otherOurs = !house.IsNone && world.Characters.Contains(e.Other) && world.Characters.Get(e.Other).House == house;
                        if (ours || otherOurs)
                        {
                            Add(e.Date, ChronicleKind.Marriage, 5, "Свадьба: " + _names.Of(e.Subject) + " и " + _names.Of(e.Other));
                        }

                        break;
                    }

                    case LifeEventKind.PlayerHandover:
                        Add(e.Date, ChronicleKind.Accession, 10, "Умер " + _names.Of(e.Subject) + ". Правит " + _names.Of(e.Other));
                        break;
                    case LifeEventKind.LineEnded:
                        Add(e.Date, ChronicleKind.LineEnded, 10, "Умер " + _names.Of(e.Subject) + ". Род пресёкся");
                        break;
                }
            }
        }

        private void ReadWars(World world, CharacterId p)
        {
            IReadOnlyList<WarEvent> events = world.Wars.Log.Events;
            for (; _warCursor < events.Count; _warCursor++)
            {
                WarEvent e = events[_warCursor];
                if (p.IsNone)
                {
                    continue;
                }

                switch (e.Kind)
                {
                    case WarEventKind.Declared:
                        if (e.A == p)
                        {
                            Add(e.Date, ChronicleKind.WarDeclared, 7, "Мы объявили войну: " + _names.Of(e.B));
                        }
                        else if (e.B == p)
                        {
                            Add(e.Date, ChronicleKind.WarDeclared, 8, "Нам объявили войну: " + _names.Of(e.A));
                        }

                        break;
                    case WarEventKind.Peace:
                        if (e.A == p || e.B == p)
                        {
                            Add(e.Date, ChronicleKind.Peace, 7, "Мир с " + _names.Of(e.A == p ? e.B : e.A));
                        }

                        break;
                    case WarEventKind.Occupied:
                    {
                        if (!world.Counties.Contains(e.County))
                        {
                            break;
                        }

                        string county = _names.Of(world.Counties.Get(e.County).Title);
                        CharacterId holder = WarQueries.CountyHolder(world, e.County);
                        if (e.A == p)
                        {
                            Add(e.Date, ChronicleKind.Occupied, 6, "Мы заняли " + county);
                        }
                        else if (!holder.IsNone && WarQueries.TopLiege(world, holder) == p)
                        {
                            Add(e.Date, ChronicleKind.Occupied, 6, "Враг занял " + county);
                        }

                        break;
                    }

                    case WarEventKind.Battle:
                        if (e.A == p || e.B == p)
                        {
                            Add(e.Date, ChronicleKind.Battle, 6, "Битва" + (world.Counties.Contains(e.County) ? " в " + _names.Of(world.Counties.Get(e.County).Title) : string.Empty));
                        }

                        break;
                    case WarEventKind.MusterRefused:
                        if (e.A == p)
                        {
                            Add(e.Date, ChronicleKind.WarDeclared, 3, "Знамёна не созваны: звать некого — все уже в поле или не вернулись");
                        }

                        break;
                }
            }
        }

        private void ReadEvents(World world)
        {
            List<EventRecordRow> h = world.Events.History;
            for (; _eventCursor < h.Count; _eventCursor++)
            {
                EventRecordRow r = h[_eventCursor];
                EventDef? d = world.EventCatalog.Find(r.Def);
                if (d == null || r.Skipped == 0xFF)
                {
                    continue;
                }

                string option = r.Option < d.Options.Count ? d.Options[r.Option].LabelRu : string.Empty;
                Add(r.Resolved, ChronicleKind.Event, d.Historical ? 6 : 2, "«" + d.TitleRu + "»: " + option + (r.Expired ? " (без ответа)" : string.Empty));
            }
        }

        private void CloseYear(World world, CharacterId p, int year)
        {
            if (p.IsNone)
            {
                _hasStart = false;
                _yearStartEntry = _entries.Count;
                return;
            }

            Snapshot now = Take(world, p);
            Snapshot was = _hasStart ? _start : now;
            var y = new YearSummary
            {
                Year = year,
                Ruler = p,
                Gold = now.Gold,
                GoldDelta = now.Gold - was.Gold,
                Development = now.Development,
                DevelopmentDelta = now.Development - was.Development,
                Counties = now.Counties,
                CountiesDelta = now.Counties - was.Counties,
                Prestige = now.Prestige,
                PrestigeDelta = now.Prestige - was.Prestige,
            };
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow r = ref world.Armies.Get(a);
                if (r.Owner == p)
                {
                    y.ArmyInField += r.Men;
                }
            }

            BalanceTablesOrNull(world, p, y);

            // The 3 heaviest entries of the year, ties by date (earlier first) — a total order on the list position.
            var idx = new List<int>();
            for (int i = _yearStartEntry; i < _entries.Count; i++)
            {
                idx.Add(i);
            }

            idx.Sort((a, b) =>
            {
                int c = _entries[b].Weight.CompareTo(_entries[a].Weight);
                return c != 0 ? c : a.CompareTo(b);
            });
            for (int i = 0; i < idx.Count && i < 3; i++)
            {
                y.Events.Add(_entries[idx[i]].TextRu);
            }

            if (y.Events.Count == 0)
            {
                y.Events.Add("Тихий год");
            }

            _years.Add(y);
            _start = now;
            _hasStart = true;
            _yearStartEntry = _entries.Count;
        }

        private static void BalanceTablesOrNull(World world, CharacterId p, YearSummary y)
        {
            // Levy total: the raised levy plus the men at arms of the ruler row (the HUD «всего» without the balance tables).
            if (world.Rulers.Contains(p))
            {
                ref RulerRow r = ref world.Rulers.Get(p);
                y.ArmyTotal = Math.Max(y.ArmyInField, r.RaisedLevy + y.ArmyInField);
            }
        }

        private static Snapshot Take(World world, CharacterId p)
        {
            var s = new Snapshot { Counties = PlayerControl.RealmCounties(world, p) };
            if (world.Rulers.Contains(p))
            {
                ref RulerRow r = ref world.Rulers.Get(p);
                s.Gold = r.Gold.FloorToInt();
                s.Prestige = r.Prestige.FloorToInt();
            }

            foreach (CountyId c in world.Counties)
            {
                if (WarQueries.CountyHolder(world, c) == p)
                {
                    s.Development += world.Counties.Get(c).Development;
                }
            }

            return s;
        }

        // The player character who ended the line (keeps the flag while dead), for the house of the last entries.
        private static CharacterId LastPlayer(World world)
        {
            foreach (CharacterId c in world.Characters)
            {
                if ((world.Characters.Get(c).Flags & CharacterFlags.Player) != 0)
                {
                    return c;
                }
            }

            return CharacterId.None;
        }

        private void Add(GameDate date, ChronicleKind kind, int weight, string text)
            => _entries.Add(new ChronicleEntry { Date = date, Kind = kind, Weight = weight, TextRu = text });

        /// <summary>The chronicle as text lines «YYYY-MM-DD текст» (reports, tests).</summary>
        public List<string> Lines()
        {
            var l = new List<string>();
            foreach (ChronicleEntry e in _entries)
            {
                l.Add(e.Date.ToString() + " " + e.TextRu);
            }

            return l;
        }

        /// <summary>A year card as one line (reports).</summary>
        public static string Format(YearSummary y)
        {
            if (y is null)
            {
                throw new ArgumentNullException(nameof(y));
            }

            string S(int v) => (v >= 0 ? "+" : string.Empty) + v.ToString(CultureInfo.InvariantCulture);
            return y.Year.ToString(CultureInfo.InvariantCulture) + ": казна " + y.Gold.ToString(CultureInfo.InvariantCulture) + " (" + S(y.GoldDelta) + "), Обжитость " + y.Development.ToString(CultureInfo.InvariantCulture)
                + " (" + S(y.DevelopmentDelta) + "), графств " + y.Counties.ToString(CultureInfo.InvariantCulture) + " (" + S(y.CountiesDelta) + "), войско в поле " + y.ArmyInField.ToString(CultureInfo.InvariantCulture)
                + ", престиж " + y.Prestige.ToString(CultureInfo.InvariantCulture) + " (" + S(y.PrestigeDelta) + "); " + string.Join("; ", y.Events);
        }
    }
}
