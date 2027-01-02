using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Play
{
    /// <summary>
    /// The field of a county and its малые работы for the page (22 §3, §12.4; 24 §4.3, §4.6): the block <c>field</c> of
    /// <c>county_sheet</c> and of <c>build_quote</c>, the forecast <c>field_work_quote</c>, the second queue and the advice
    /// «Что построить дальше» of <c>realm_works</c>, the news of finished works. Every number comes from the engine: the price and
    /// the refusals from <see cref="FieldWorks"/>, the chance from the one forecast of every battle.
    /// </summary>
    public sealed partial class Session
    {
        private static readonly string[] ColNamesRu = { "Левое крыло", "Середина", "Правое крыло" };

        private LineFields? _fieldNotes;
        private int _fieldCursor;

        // The records of fields.yaml with their notes and sources: the world keeps only the cells.
        private LineFieldRecord? FieldNote(CountyId c)
        {
            if (LineTable == null || _packDirectory.Length == 0)
            {
                return null;
            }

            _fieldNotes ??= BalanceLoader.LoadFields(_packDirectory, LineTable.Ground);
            return _fieldNotes.OfCounty(CountyKey(c));
        }

        /// <summary>The refusal of a малая работа in Russian, by the code of command 67.</summary>
        private static string FieldReasonRu(string why)
        {
            for (FieldWorkRefusal r = FieldWorkRefusal.BadWork; r <= FieldWorkRefusal.NoWorkUnderWay; r++)
            {
                if (string.Equals(FieldWorks.Code(r), why, StringComparison.Ordinal))
                {
                    return FieldWorks.RefusalRu(r);
                }
            }

            return Ru.Reason(why);
        }

        // ------------------------------------------------------------------ county_sheet.field

        // {..} + name → {.., name: value}: a view model written by reflection gets a part written by hand.
        private static string WithPart(string json, string name, string value)
            => json.Substring(0, json.Length - 1) + ",\"" + name + "\":" + value + "}";

        private string CountySheet(CountyId c)
        {
            string sheet = Dto(Sheets.County(World, Balance, Player, c));
            if (LineTable == null)
            {
                return WithPart(sheet, "field", "null");
            }

            var o = new JsonOut();
            WriteCountyField(o, c, LineTable);
            return WithPart(sheet, "field", o.ToString());
        }

        private void WriteCountyField(JsonOut o, CountyId c, LineRules rules)
        {
            World w = World;
            LineGround g = rules.Ground;
            var tiles = new byte[LineRules.MaxColumns];
            var works = new byte[LineRules.MaxColumns];
            FieldWorks.Field(w, rules, c, default, tiles, works);
            int under = FieldWorks.UnderWayIn(w, c);
            FieldWorkRow run = under < 0 ? default : w.Counties.Get(c).GetFieldWork(under);

            // What the buildings under way will put on the field: cell → the project, the first of them that gets the cell.
            var coming = new byte[] { LineField.NoWork, LineField.NoWork, LineField.NoWork };
            var by = new int[LineRules.MaxColumns];
            List<BuildProject> projects = w.Works.Projects;
            bool seen = InMyRealm(Construction.CountyHolder(w, c));
            under = seen ? under : -1;
            for (int i = 0; seen && i < projects.Count; i++)
            {
                if (projects[i].Kind == ProjectKind.Found || projects[i].County != c)
                {
                    continue;
                }

                var then = new byte[LineRules.MaxColumns];
                FieldWorks.Field(w, rules, c, FieldPlan.OfBuilding(projects[i].Holding, projects[i].Line, projects[i].Level), tiles, then);
                for (int k = 0; k < then.Length; k++)
                {
                    if (then[k] != LineField.NoWork && then[k] != works[k] && coming[k] == LineField.NoWork)
                    {
                        coming[k] = then[k];
                        by[k] = i;
                    }
                }
            }

            o.Obj().Key("tiles").Arr();
            int standing = 0;
            for (int k = 0; k < tiles.Length; k++)
            {
                bool counted = works[k] != LineField.NoWork && (k == 0 || works[k] != works[k - 1] || g.Works[works[k]].TileCount < 2);
                standing += counted ? 1 : 0;
                o.Obj().Prop("col", k).Prop("colRu", ColNamesRu[k]);
                WriteTile(o, rules, tiles[k], works[k]);
                o.Prop("fromRu", works[k] == LineField.NoWork ? null : WorkFromRu(c, g, works[k])).Key("building");
                if (under >= 0 && run.Col == k)
                {
                    LineWorkDef d = g.Works[run.Work - 1];
                    o.Obj().Prop("id", d.Id).Prop("nameRu", d.NameRu).Prop("art", d.Art).Prop("fromRu", "Малая работа").Prop("monthsLeft", (int)run.MonthsLeft);
                    PropOrNull(o, "readyOn", FieldReady(run)).End();
                }
                else if (coming[k] != LineField.NoWork)
                {
                    BuildProject p = projects[by[k]];
                    LineWorkDef d = g.Works[coming[k]];
                    o.Obj().Prop("id", d.Id).Prop("nameRu", d.NameRu).Prop("art", d.Art).Prop("fromRu", ProjectNameRu(p) + " — " + ProjectHoldingRu(p)).Prop("monthsLeft", (int)p.MonthsLeft);
                    PropOrNull(o, "readyOn", IsHindered(p.Stall) ? (GameDate?)null : Construction.FirstOfMonthAfter(w.Date, Math.Max(1, (int)p.MonthsLeft))).End();
                }
                else
                {
                    o.Null();
                }

                o.End();
            }

            o.EndArr();
            LineFieldRecord? note = FieldNote(c);
            o.Prop("noteRu", string.IsNullOrEmpty(note?.NoteRu) ? null : note!.NoteRu).Prop("rel", note?.Rel).Prop("relRu", RelRu(note?.Rel))
                .Prop("sourceRu", note == null ? null : _sourceTitles.TryGetValue(note.Source, out string? title) ? title : note.Source)
                .Prop("locus", string.IsNullOrEmpty(note?.Locus) ? null : note!.Locus).Prop("reviewed", note != null && note.ReviewState != "ai_draft");

            bool mine = Sheets.TenureOf(w, Player, c) == "direct";
            o.Prop("mine", mine).Prop("worksMax", g.WorksPerField).Prop("worksStanding", standing);
            WriteSmallQueue(o);
            o.Key("underWay");
            if (under < 0 || Construction.CountyHolder(w, c) != Player)
            {
                o.Null();
            }
            else
            {
                WriteFieldWork(o, c, run);
            }

            o.Key("options").Arr();
            if (mine)
            {
                foreach (FieldWorkOption x in FieldWorks.Options(w, Balance, Player, c))
                {
                    LineWorkDef d = g.Works[x.Work];
                    o.Obj().Prop("work", d.Id).Prop("nameRu", d.NameRu).Prop("art", d.Art).Prop("col", x.Col).Prop("colRu", ColNamesRu[x.Col])
                        .Prop("cost", x.Cost).Prop("months", x.Months).Prop("effectRu", EffectRu(rules, c, x.Work, x.Col))
                        .Prop("ok", x.Refusal == FieldWorkRefusal.None).Prop("whyNotRu", x.Refusal == FieldWorkRefusal.None ? null : FieldWorks.RefusalRu(x.Refusal)).End();
                }
            }

            o.EndArr().End();
        }

        private static string? RelRu(string? rel) => rel switch
        {
            "A" => "источник описывает это самое поле",
            "B" => "надёжная география, боя здесь источник не знает",
            "C" => "частично вывод по рельефу",
            _ => null,
        };

        /// <summary>Who put the work on the field: «Малая работа», «Бург — Уилтон» (the level and its holding), «Старая римская стена»; «Примета места» else.</summary>
        private string WorkFromRu(CountyId c, LineGround g, int work)
        {
            World w = World;
            LineWorkDef d = g.Works[work];
            if (d.FieldWork)
            {
                return "Малая работа";
            }

            CountyRow row = w.Counties.Get(c);
            for (int k = 0; k < CountyRow.HoldingSlots; k++)
            {
                HoldingId h = row.GetHolding(k);
                if (!w.Holdings.Contains(h) || w.Holdings.Get(h).Kind == HoldingKind.Empty)
                {
                    continue;
                }

                HoldingRow hr = w.Holdings.Get(h);
                foreach ((int line, int level) in new[] { (d.FromLine, d.FromBuildingLevel), (d.AlsoLine, d.AlsoBuildingLevel) })
                {
                    int has = line < 0 ? 0 : Construction.LevelOf(hr, line);
                    if (line >= 0 && level > 0 && has >= level)
                    {
                        return Forecasts.LevelName(Balance, line, has) + " — " + HoldingRu(h);
                    }
                }
            }

            return "Примета места";
        }

        // The day the work under way is ready; null while it stands (an enemy in the county, a raid).
        private GameDate? FieldReady(in FieldWorkRow r)
            => r.IsEmpty || r.IsDone || IsHindered(r.Stall) ? (GameDate?)null : Construction.FirstOfMonthAfter(World.Date, Math.Max(1, (int)r.MonthsLeft));

        private string? EffectRu(LineRules rules, CountyId c, int work, int col)
        {
            var tiles = new byte[LineRules.MaxColumns];
            var before = new byte[LineRules.MaxColumns];
            var after = new byte[LineRules.MaxColumns];
            FieldWorks.Field(World, rules, c, default, tiles, before);
            Array.Copy(before, after, before.Length);
            after[col] = (byte)work;
            string effect = Forecasts.FieldChangeRu(rules.Ground, tiles, before, after);
            return effect.Length == 0 ? null : effect;
        }

        private void WriteSmallQueue(JsonOut o)
            => o.Key("smallQueue").Obj().Prop("active", FieldWorks.UnderWay(World, Player)).Prop("max", Balance.Works.SmallWorksQueue).End();

        // A малая работа under way: «Ров через дорогу · Винчестер · Середина», the months, what the cancel returns.
        private void WriteFieldWork(JsonOut o, CountyId c, in FieldWorkRow r)
        {
            LineWorkDef d = LineTable!.Ground.Works[r.Work - 1];
            string? stall = r.Stall switch
            {
                StallReason.Raid => "край разорён набегом",
                StallReason.Siege => "в графстве враг",
                StallReason.Waiting => "работы начнутся " + Ru.Date(Construction.FirstOfMonthAfter(World.Date, 1)),
                _ => null,
            };
            o.Obj().Prop("county", CountyKey(c)).Prop("countyRu", ShortName(CountyName(c))).Prop("work", d.Id).Prop("nameRu", d.NameRu).Prop("art", d.Art)
                .Prop("col", (int)r.Col).Prop("colRu", ColNamesRu[r.Col]).Prop("done", r.MonthsTotal - r.MonthsLeft).Prop("total", (int)r.MonthsTotal)
                .Prop("stall", Sheets.Stall(r.Stall)).Prop("stallRu", stall);
            PropOrNull(o, "readyOn", FieldReady(r)).Prop("paid", (int)r.Paid).Prop("refund", FieldWorks.RefundOf(World, Balance, c)).End();
        }

        // ------------------------------------------------------------------ field_work_quote and the field of a building

        /// <summary><c>field_work_quote</c> {county, work, col}: the price, the days, the cell and «шанс дома» before and after; reads only.</summary>
        private string FieldWorkQuote(CountyId c, string? work, int col)
        {
            int index = LineTable?.Ground.WorkIndex(work ?? string.Empty) ?? -1;
            if (LineTable == null || !World.Counties.Contains(c) || index < 0 || !LineTable.Ground.Works[index].FieldWork || col < 0 || col >= LineRules.MaxColumns)
            {
                return Err("no such work");
            }

            var o = new JsonOut();
            WriteFieldQuote(o, FieldWorks.Quote(World, Balance, Player, c, index, col), index, col);
            return o.ToString();
        }

        private void WriteFieldQuote(JsonOut o, FieldQuote q, int work, int col)
        {
            LineWorkDef d = LineTable!.Ground.Works[work];
            Fx gold = World.Rulers.Contains(Player) ? World.Rulers.Get(Player).Gold : Fx.Zero;
            o.Obj().Prop("county", CountyKey(q.County)).Prop("countyRu", ShortName(CountyName(q.County))).Prop("work", d.Id).Prop("nameRu", d.NameRu).Prop("art", d.Art)
                .Prop("col", col).Prop("colRu", ColNamesRu[col]).Prop("ok", q.Refusal == FieldWorkRefusal.None)
                .Prop("whyNotRu", q.Refusal == FieldWorkRefusal.None ? null : FieldWorks.RefusalRu(q.Refusal)).Prop("cost", q.Cost).Prop("months", q.Months);
            PropOrNull(o, "readyOn", q.ReadyOn).Prop("gold", gold, 1).Prop("goldAfter", gold - Fx.FromInt(q.Cost), 1);
            WriteFieldChange(o, q);
            o.End();
        }

        // effectRu, tiles (the cells that change: before → after) and chance; the same part in both quotes.
        private void WriteFieldChange(JsonOut o, FieldQuote q)
        {
            LineRules rules = LineTable!;
            string effect = Forecasts.FieldChangeRu(rules.Ground, q.Tiles, q.Before, q.After);
            o.Prop("effectRu", effect.Length == 0 ? null : effect).Key("tiles").Arr();
            for (int k = 0; k < q.Tiles.Length; k++)
            {
                if (q.Before[k] == q.After[k])
                {
                    continue;
                }

                o.Obj().Prop("col", k).Prop("colRu", ColNamesRu[k]).Key("before").Obj();
                WriteTile(o, rules, q.Tiles[k], q.Before[k]);
                o.End().Key("after").Obj();
                WriteTile(o, rules, q.Tiles[k], q.After[k]);
                o.End().End();
            }

            o.EndArr().Key("chance");
            if (q.Now.Why == HomeEnemyWhy.None || q.Then.Why == HomeEnemyWhy.None)
            {
                o.Null();
                return;
            }

            // The strength of the enemy is in the forecast and not in the answer: the fog of the map may hide it (23 §7.2).
            int now = q.Now.Of100;
            int then = q.Then.Of100;
            string foe = q.Now.Why == HomeEnemyWhy.Neighbour ? "Против соседа: " + SideName(q.Now.Enemy)
                : q.Now.Why == HomeEnemyWhy.GreatHost ? "Против Великого войска" : "Против врага: " + SideName(q.Now.Enemy);
            o.Obj().Prop("before", now).Prop("after", then).Prop("why", q.Now.Why == HomeEnemyWhy.War ? "war" : q.Now.Why == HomeEnemyWhy.GreatHost ? "great_host" : "neighbour")
                .Prop("vsRu", foe).Prop("homeMen", q.Now.HomeMen)
                .Prop("chanceRu", then == now ? "Удержим дома: " + Ru.Int(now) + " из 100, как и сейчас" : "Удержим дома: " + Ru.Int(now) + " → " + Ru.Int(then) + " из 100")
                .Prop("armyRu", HomeGainRu(q)).End();
        }

        // «Дома у Винчестера: шанс +6»; null when the chance does not grow.
        private string? HomeGainRu(FieldQuote q)
        {
            int gain = q.Then.Of100 - q.Now.Of100;
            string name = ShortName(CountyName(q.County));
            string? of = Genitive(name);
            return gain <= 0 || q.Now.Why == HomeEnemyWhy.None ? null : "Дома" + (of == null ? " (" + name + ")" : " у " + of) + ": шанс " + Signed(gain);
        }

        // «Засека справа пропадёт»: малые работы the building leaves no room for (22 §3.2 rule 1); null — none.
        private string? LostRu(FieldQuote q)
        {
            var names = new List<string>();
            for (int k = 0; k < q.Lost.Length; k++)
            {
                if (q.Lost[k] != LineField.NoWork)
                {
                    names.Add(LineTable!.Ground.Works[q.Lost[k]].NameRu + " " + Forecasts.FieldWhere(k));
                }
            }

            return names.Count == 0 ? null : string.Join(" и ", names) + (names.Count == 1 ? " пропадёт" : " пропадут");
        }

        // build_quote with its «field»: null when the building leaves the field as it is.
        private string BuildQuoteJson(HoldingId h, int line)
        {
            string quote = Dto(WithIncome(Forecasts.BuildQuote(World, Balance, Player, h, line)));
            FieldQuote? f = FieldWorks.QuoteBuilding(World, Balance, h, line);
            if (f == null)
            {
                return WithPart(quote, "field", "null");
            }

            var o = new JsonOut();
            o.Obj().Prop("county", CountyKey(f.County)).Prop("countyRu", ShortName(CountyName(f.County))).Prop("lostRu", LostRu(f));
            WriteFieldChange(o, f);
            o.End();
            return WithPart(quote, "field", o.ToString());
        }

        // ------------------------------------------------------------------ realm_works: «Что построить дальше»

        // How many малые работы may be ordered in the county now (a cell of its kind, a place, gold).
        private int FieldWorksAllowed(CountyId c)
        {
            int n = 0;
            foreach (FieldWorkOption x in FieldWorks.Options(World, Balance, Player, c))
            {
                n += x.Refusal == FieldWorkRefusal.None ? 1 : 0;
            }

            return n;
        }

        private void WriteFieldWorks(JsonOut o)
        {
            o.Key("fieldWorks").Arr();
            foreach (CountyId c in World.Counties)
            {
                int k = FieldWorks.UnderWayIn(World, c);
                if (k >= 0 && Construction.CountyHolder(World, c) == Player)
                {
                    WriteFieldWork(o, c, World.Counties.Get(c).GetFieldWork(k));
                }
            }

            o.EndArr();
        }

        // The advice: a building of the domain or a малая работа, and whether it may be ordered now.
        private sealed class NextWork
        {
            public HoldingId Holding = HoldingId.None;
            public BuildQuoteView? Quote;
            public FieldQuote? Small;
            public int Work;
            public int Col;
            public bool Army;

            /// <summary>Another building is being paid for and the month would not cover both: the day that one is ready.</summary>
            public GameDate? Wait;

            public bool Startable => Quote != null ? Quote.Allowed && Quote.BrokeOn == null : Small != null && Small.Refusal == FieldWorkRefusal.None;
        }

        /// <summary>
        /// «Что построить дальше» (24 §4.6): income first; after <c>army_after_income</c> income orders in a row — a work of use to the
        /// army. When the one whose turn it is has no place, would empty the treasury or would take the month below zero while another
        /// building is being paid for, and the other may start now, the other is advised; with none of them the first waits for its day.
        /// A pure function of the world and of the executed orders, so a replayed save advises the same.
        /// </summary>
        private NextWork? NextWorkOf()
        {
            bool wantArmy = IncomeOrdersInARow() >= _advice.ArmyAfterIncome;
            NextWork? first = Patient(wantArmy ? ArmyWork() : IncomeWork());
            if (first != null && first.Startable && first.Wait == null)
            {
                return first;
            }

            NextWork? second = Patient(wantArmy ? IncomeWork() : ArmyWork());
            return first == null || (second != null && second.Startable && second.Wait == null) ? second : first;
        }

        // Two buildings paid for at once leave the month below zero and the player with empty hands for half a year: the second waits.
        private NextWork? Patient(NextWork? n)
        {
            if (n?.Quote?.NetAfter == null || !Fx.TryParse(n.Quote.NetAfter, out Fx after) || after >= Fx.Zero)
            {
                return n;
            }

            List<BuildProject> projects = World.Works.Projects;
            for (int i = 0; i < projects.Count; i++)
            {
                BuildProject p = projects[i];
                if (p.Kind != ProjectKind.Found && !IsHindered(p.Stall) && Construction.CountyHolder(World, p.County) == Player)
                {
                    GameDate ready = Construction.FirstOfMonthAfter(World.Date, Math.Max(1, (int)p.MonthsLeft));
                    n.Wait = n.Wait == null || ready < n.Wait.Value ? ready : n.Wait;
                }
            }

            return n;
        }

        private int IncomeOrdersInARow()
        {
            int n = 0;
            IReadOnlyList<JournalEntry> list = Sim.Journal.Entries;
            for (int i = list.Count - 1; i >= 0 && n < _advice.ArmyAfterIncome; i--)
            {
                if (list[i].Status != CommandStatus.Applied || list[i].Command.Author != Player)
                {
                    continue;
                }

                switch (list[i].Command)
                {
                    case FieldWorkCommand f when !f.Cancel: return n;
                    case StartConstructionCommand s when !IsIncomeLine(s.Line): return n;
                    case StartConstructionCommand _:
                    case FoundHoldingCommand _:
                        n++;
                        break;
                }
            }

            return n;
        }

        private bool IsIncomeLine(int line)
        {
            int[] lines = Balance.Economy.AiBudget.BuildLines;
            return Array.IndexOf(lines, line) >= 0 && (Balance.Buildings[line].TaxFlat[0] > Fx.Zero || Balance.Buildings[line].TaxPercent[0] > Fx.Zero);
        }

        private NextWork? IncomeWork()
            => Sheets.BestInvestment(World, Balance, Player, out HoldingId h, out int line)
                ? new NextWork { Holding = h, Quote = WithIncome(Forecasts.BuildQuote(World, Balance, Player, h, line)) } : null;

        /// <summary>
        /// A work of use to the army: the малая работа that adds most to «шанс дома» in the county of the domain where the chance is
        /// the lowest (of equal ones the capital, then the border — the order of 22 §6.7); without one — the cheapest building of the
        /// domain with a line «Для войска». What adds less than <c>min_home_gain</c> or puts a малая работа off the field is not advised.
        /// </summary>
        private NextWork? ArmyWork()
        {
            World w = World;
            NextWork? small = null;
            CountyId capital = RealmSetup.CapitalOf(w, Player);
            List<CountyId> own = OwnDomain();
            FieldWorks.HomeMeasure measure = FieldWorks.Measure(w, Balance, Player);
            bool smallFull = FieldWorks.UnderWay(w, Player) >= Balance.Works.SmallWorksQueue;
            var order = new List<(int Rank, int Index)>();
            for (int i = 0; LineTable != null && !smallFull && i < own.Count; i++)
            {
                int now = FieldWorks.HomeChance(w, Balance, own[i], default, measure).Of100;
                order.Add(((now * 3) + (own[i] == capital ? 0 : FieldWorks.OnBorder(w, own[i]) ? 1 : 2), i));
            }

            order.Sort();
            for (int i = 0; small == null && i < order.Count; i++)
            {
                small = SmallWorkIn(own[order[i].Index], measure); // the quotes are dear: only until the first county where a work helps
            }

            if (small != null && small.Startable)
            {
                return small;
            }

            NextWork? building = null;
            int price = int.MaxValue;
            foreach (CountyId c in own)
            {
                CountyRow row = w.Counties.Get(c);
                for (int s = 0; s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId h = row.GetHolding(s);
                    for (int line = 0; w.Holdings.Contains(h) && line < Balance.Buildings.Count; line++)
                    {
                        if (IsIncomeLine(line) || Construction.CheckTarget(w, Balance, Player, h, line) != BuildRefusal.None
                            || Forecasts.ArmyRu(w, Balance, h, line, Construction.LevelOf(w.Holdings.Get(h), line) + 1) == null)
                        {
                            continue;
                        }

                        BuildQuoteView q = Forecasts.BuildQuote(w, Balance, Player, h, line);
                        if (q.Price < price && HelpsHome(h, line, measure))
                        {
                            price = q.Price;
                            building = new NextWork { Holding = h, Quote = q, Army = true };
                        }
                    }
                }
            }

            if (building != null)
            {
                building.Quote = WithIncome(building.Quote!);
            }

            return small == null || (building != null && building.Startable) ? building : small;
        }

        // A building that changes the field is advised only when it adds enough and leaves the малые работы where they stand.
        private bool HelpsHome(HoldingId h, int line, FieldWorks.HomeMeasure measure)
        {
            FieldQuote? q = FieldWorks.QuoteBuilding(World, Balance, h, line, measure);
            return q == null || (Array.TrueForAll(q.Lost, x => x == LineField.NoWork) && GainOf(q) >= _advice.MinHomeGain);
        }

        // The points of «шанс дома» an order adds; with no enemy to measure by — enough.
        private int GainOf(FieldQuote q) => q.Now.Why == HomeEnemyWhy.None ? _advice.MinHomeGain : q.Then.Of100 - q.Now.Of100;

        // The малая работа of the county that adds most to the chance, the first of the equals; null when none can be placed, none has
        // its place once the buildings under way are finished, or none adds enough.
        private NextWork? SmallWorkIn(CountyId c, FieldWorks.HomeMeasure measure)
        {
            NextWork? best = null;
            int gain = _advice.MinHomeGain - 1;
            foreach (FieldWorkOption x in FieldWorks.Options(World, Balance, Player, c))
            {
                if ((x.Refusal != FieldWorkRefusal.None && x.Refusal != FieldWorkRefusal.NoGold) || !FieldWorks.HasRoom(World, Balance, c, x.Work, x.Col))
                {
                    continue;
                }

                FieldQuote q = FieldWorks.Quote(World, Balance, Player, c, x.Work, x.Col, measure);
                int plus = GainOf(q);
                if (plus > gain)
                {
                    gain = plus;
                    best = new NextWork { Small = q, Work = x.Work, Col = x.Col, Army = true };
                }
            }

            return best;
        }

        // best: {kind: build | field_work, forArmy, armyRu, …}; the fields of a building stay as they were before the малые работы.
        private void WriteNextWork(JsonOut o, NextWork? n)
        {
            o.Key("best");
            if (n == null)
            {
                o.Null();
                return;
            }

            CountyId c = n.Small != null ? n.Small.County : World.Holdings.Get(n.Holding).County;
            o.Obj().Prop("kind", n.Small != null ? "field_work" : "build").Prop("forArmy", n.Army);
            PropOrNull(o, "waitOn", n.Wait);
            if (n.Small != null)
            {
                string effect = Forecasts.FieldChangeRu(LineTable!.Ground, n.Small.Tiles, n.Small.Before, n.Small.After);
                o.Prop("armyRu", HomeGainRu(n.Small) ?? (effect.Length > 0 ? effect : null)).Key("holding").Null().Key("holdingRu").Null();
            }
            else
            {
                o.Prop("armyRu", n.Quote!.ArmyRu).Prop("holding", H(n.Holding.Packed)).Prop("holdingRu", HoldingRu(n.Holding));
            }

            o.Prop("county", CountyKey(c)).Prop("countyRu", ShortName(CountyName(c))).Key("quote");
            if (n.Quote != null)
            {
                WriteDto(o, n.Quote);
            }
            else
            {
                o.Null();
            }

            o.Key("fieldWork");
            if (n.Small != null)
            {
                WriteFieldQuote(o, n.Small, n.Work, n.Col);
            }
            else
            {
                o.Null();
            }

            o.End();
        }

        // The малые работы of the realm for the map: under way (scaffolding) and finished (the sign of the field).
        private void WriteFieldLayer(JsonOut o)
        {
            o.Key("fieldWorks").Arr();
            foreach (CountyId c in World.Counties)
            {
                for (int k = 0; LineTable != null && k < CountyRow.FieldWorkSlots; k++)
                {
                    FieldWorkRow r = World.Counties.Get(c).GetFieldWork(k);
                    if (r.IsEmpty || !InMyRealm(Construction.CountyHolder(World, c)))
                    {
                        continue;
                    }

                    LineWorkDef d = LineTable.Ground.Works[r.Work - 1];
                    o.Obj().Prop("county", CountyKey(c)).Prop("work", d.Id).Prop("nameRu", d.NameRu).Prop("art", d.Art).Prop("col", (int)r.Col)
                        .Prop("done", r.MonthsTotal - r.MonthsLeft).Prop("total", (int)r.MonthsTotal).Prop("ready", r.IsDone).End();
                }
            }

            o.EndArr();
        }

        // ------------------------------------------------------------------ news

        /// <summary>
        /// The малые работы of the player since the last day (24 §2.5): a finished one is a line from above with the buildings of the
        /// day (kind <c>built</c>), a razed one is told too; an order and a cancel are the player's own doing and go to the annals only.
        /// No window and no pause comes of them.
        /// </summary>
        private void CollectFieldWorks(StepEvents step, List<BuiltNews> built)
        {
            List<FieldWorkEvent> log = World.Works.FieldLog;
            for (; _fieldCursor < log.Count; _fieldCursor++)
            {
                FieldWorkEvent e = log[_fieldCursor];
                if (LineTable == null || e.Work < 0 || e.Work >= LineTable.Ground.Works.Count)
                {
                    continue;
                }

                string name = LineTable.Ground.Works[e.Work].NameRu;
                string place = CountyName(e.County);
                if (e.Kind == FieldWorkEventKind.Done && e.Who == Player)
                {
                    AddChronicle(e.Date, "built", "Достроено: " + name + " — " + place + ".", e.County);
                    built.Add(new BuiltNews(name, e.County, HoldingId.None, true));
                }
                else if (e.Kind == FieldWorkEventKind.Razed && Construction.CountyHolder(World, e.County) == Player)
                {
                    AddChronicle(e.Date, "razed", "Враг срыл: " + name + " — " + place + ".", e.County);
                    string key = CountyKey(e.County);
                    Emit(step, "built", o => o.Prop("title", "Враг срыл работу").Prop("text", name + " — " + place + ".").Prop("county", key).Prop("razed", true));
                }
            }
        }

        private readonly struct BuiltNews
        {
            public BuiltNews(string name, CountyId county, HoldingId holding, bool small)
            {
                Small = small;
                Name = name;
                County = county;
                Holding = holding;
            }

            public bool Small { get; }

            public string Name { get; }

            public CountyId County { get; }

            public HoldingId Holding { get; }
        }

        // Everything finished on one day is one line from above (24 §2.5: «стройка готова» — один тост).
        private void TellBuilt(StepEvents step, List<BuiltNews> built)
        {
            if (built.Count == 0)
            {
                return;
            }

            var lines = new List<string>();
            foreach (BuiltNews b in built)
            {
                lines.Add(b.Name + " — " + (built.Count == 1 ? CountyName(b.County) : ShortName(CountyName(b.County))));
            }

            BuiltNews first = built[0];
            string title = built.Count > 1 ? "Готовы стройки: " + Ru.Int(built.Count) : first.Small ? "Малая работа готова" : "Стройка завершена";
            Emit(step, "built", o => o.Prop("title", title).Prop("text", string.Join("; ", lines) + ".").Prop("county", CountyKey(first.County))
                .Prop("holding", first.Holding.IsNone ? null : H(first.Holding.Packed)).Prop("count", built.Count));
        }
    }
}
