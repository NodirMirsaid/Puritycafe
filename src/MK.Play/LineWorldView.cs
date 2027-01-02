using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// The battles of the world on the table of three Колонны (22 §12.1–12.3): the same battle object as the sandbox writes
    /// (LineTableView.cs), read from the state of the world — the <c>battles</c> view, the past battle of <c>battle_log</c>,
    /// the event <c>battle_report</c>, the forecasts <c>deploy_preview</c> with a <c>battle</c> and <c>battle_odds</c>. Nothing here
    /// changes the world.
    /// </summary>
    public sealed partial class Session
    {
        // Enemy cards of a world battle are numbered from here: far above any id of a card of an army.
        private const int FoeIdsOfWorld = 1000000000;
        private const string NoWorldBattle = "Этого боя уже нет";

        private static readonly string[] TerrainIds = { "plain", "floodplain", "hills", "forest", "mountains", "marsh" };
        private static readonly string[] TerrainNamesRu = { "равнина", "пойма", "холмы", "лес", "горы", "болото" };
        private static readonly string[] ClassNamesRu = { "Ополчение", "Копейщики", "Тяжёлая пехота", "Лучники", "Лёгкая конница", "Тяжёлая конница", "Осадные машины" };

        // ------------------------------------------------------------------ what stays closed outside the table

        /// <summary>
        /// 22 §4.2 п. 4, §16 п. 5: the cards of an enemy Запас are closed while the battle goes on, and no other answer may
        /// tell them — neither the sheet of that army (its cards by name) nor a count of its men (by subtraction from the
        /// men in the Колонны). The men of <paramref name="army"/> the player may not count now: those of its cards that
        /// wait in a Запас closed to him; 0 for any other army. <paramref name="units"/> gets the ids of those cards,
        /// <paramref name="byClass"/> their men by class.
        /// </summary>
        internal int HiddenReserve(ArmyId army, HashSet<int>? units = null, int[]? byClass = null)
        {
            AttackState s = World.Wars.Ext.Attack;
            int id = s.BattleOf(army);
            int at = id == 0 ? -1 : s.BattleIndex(id);
            WarSide side = at < 0 ? WarSide.None : WarExt.BattleSideOf(World, id, Player);
            WarExt? ext = Sim.Warfare?.Ext(World);
            if (side == WarSide.None || ext == null)
            {
                return 0;
            }

            PhasedBattleRow row = s.Battles[at];
            int me = side == WarSide.Attacker ? LineState.Attacker : LineState.Defender;
            int foe = 1 - me;
            LineSetupSide setup = foe == LineState.Attacker ? row.Setup.A : row.Setup.D;
            if (row.Line.Decided || ext.SeesReserve(row, me))
            {
                return 0;
            }

            int men = 0;
            LineCard[] cards = row.Line.Sides[foe].Cards;
            for (int i = 0; i < cards.Length && i < setup.CardArmy.Length; i++)
            {
                if (row.Line.Col[foe][i] != LineState.ReserveCol || setup.CardArmy[i] != army)
                {
                    continue;
                }

                // The card of an army is counted as it stands today (hunger thins it during the days of the battle).
                int k = cards[i].Id > 0 ? ArmyUnits.IndexOfId(World, cards[i].Id) : -1;
                int n = k >= 0 ? World.Wars.Units[k].Men : cards[i].Men;
                men += n;
                if (k >= 0)
                {
                    units?.Add(cards[i].Id);
                }

                if (byClass != null && i < setup.CardClass.Length && setup.CardClass[i] >= 0 && setup.CardClass[i] < byClass.Length)
                {
                    byClass[k >= 0 ? World.Wars.Units[k].Pool : setup.CardClass[i]] += n;
                }
            }

            return men;
        }

        /// <summary>The men of an army as the player may count them: without the cards of a Запас closed to him.</summary>
        internal int SeenMen(ArmyId id, in ArmyRow a) => Math.Max(0, a.Men - HiddenReserve(id));

        // ------------------------------------------------------------------ the board: what the writers read

        /// <summary>The words of a side of the table: its names, the names of its cards and of those who lead them, the lines of the Дух.</summary>
        private sealed class LineBoardSide
        {
            public LineBoardSide(int cards)
            {
                NamesRu = new string[cards];
                LeaderIds = new string[cards];
                LeaderNamesRu = new string[cards];
                Ally = new bool[cards];
                Own = new bool[cards];
            }

            public string NameRu { get; set; } = string.Empty;

            public string ShortRu { get; set; } = string.Empty;

            /// <summary>Whom the other side has pushed («данов», «врага»).</summary>
            public string WhomRu { get; set; } = string.Empty;

            /// <summary>The card of the commander; −1 — not named.</summary>
            public int LeadCard { get; set; } = -1;

            public string[] NamesRu { get; }

            /// <summary>Content ids of the leaders; empty without one.</summary>
            public string[] LeaderIds { get; }

            public string[] LeaderNamesRu { get; }

            /// <summary>Cards on the player's side that are not of his armies (a running battle of the world).</summary>
            public bool[] Ally { get; }

            /// <summary>Cards of the player's own armies: «Запомнить строй» writes their places (23 §4.1 п. 11).</summary>
            public bool[] Own { get; }

            /// <summary>The lines of the Дух without the base.</summary>
            public List<LineMoralePart> MoraleParts { get; } = new List<LineMoralePart>();

            public int Morale { get; set; }
        }

        /// <summary>What a finished battle of the world adds to the report: the men really lost, the pursuit, the fates, the war.</summary>
        private sealed class LinePast
        {
            public LinePast(BattleReport report, LineBattleRecord record, int index)
            {
                Report = report;
                Record = record;
                Index = index;
                Lost = new[] { Of(record.A, u => u.Lost), Of(record.D, u => u.Lost) };
                Men = new[] { Of(record.A, u => u.After + u.Lost), Of(record.D, u => u.After + u.Lost) };
            }

            public BattleReport Report { get; }

            public LineBattleRecord Record { get; }

            /// <summary>Index in the war log: <c>logFrom</c>.</summary>
            public int Index { get; }

            /// <summary>Men lost by card.</summary>
            public int[][] Lost { get; }

            /// <summary>Men of the cards when the battle was decided (hunger and sickness since the first day are not its losses).</summary>
            public int[][] Men { get; }

            private static int[] Of(LineSideRecord side, Func<LineUnitRecord, int> men)
            {
                var list = new int[side.Units.Count];
                for (int i = 0; i < list.Length; i++)
                {
                    list[i] = men(side.Units[i]);
                }

                return list;
            }
        }

        /// <summary>A battle as the page sees it, whether of the sandbox or of the world: one source for every writer.</summary>
        private sealed class LineBoard
        {
            public LineBoard(LineRules rules, LineState state, int player, LineSandboxPhase phase, int step, LineBoardSide attacker, LineBoardSide defender)
            {
                Rules = rules;
                State = state;
                Player = player;
                Phase = phase;
                Step = step;
                Sides = new[] { attacker, defender };
            }

            public LineRules Rules { get; }

            public LineState State { get; }

            public int Player { get; }

            public LineSandboxPhase Phase { get; }

            public int Step { get; }

            public LineBoardSide[] Sides { get; }

            public IReadOnlyList<LineRoundRecord> Records { get; set; } = Array.Empty<LineRoundRecord>();

            /// <summary>The line of the commander; null when it is no longer known (a past battle).</summary>
            public IReadOnlyList<byte>? CommanderLine { get; set; }

            public bool SeesReserve { get; set; }

            /// <summary>The Наказ of the player that waits for the day of the round.</summary>
            public LineOrder? Given { get; set; }

            /// <summary>The Наказ of the commander for the round to be played; null — none is awaited.</summary>
            public LineOrder? Advice { get; set; }

            /// <summary>By what the player stands, while the battle awaits the line; null for the sandbox: its line is the commander's.</summary>
            public LineBoardArray? Stand { get; set; }

            /// <summary>False for a battle of others looked at in the log: nobody is «we».</summary>
            public bool Mine { get; set; } = true;

            public int Id { get; set; } = -1;

            public string? County { get; set; }

            public string PlaceRu { get; set; } = string.Empty;

            public string TitleRu { get; set; } = string.Empty;

            public string TitleShortRu { get; set; } = string.Empty;

            public string? Date { get; set; }

            public string DateRu { get; set; } = string.Empty;

            public string? Great { get; set; }

            public string? RoundEnds { get; set; }

            public string ResultRu { get; set; } = string.Empty;

            /// <summary>The tale of a sandbox battle.</summary>
            public LineTale? Tale { get; set; }

            /// <summary>The number of enemy card 0.</summary>
            public int FoeIds { get; set; }

            /// <summary>The number of the player's card 0; −1 — his cards keep the ids they have in the army.</summary>
            public int OwnIds { get; set; } = -1;

            /// <summary>The running battle of the world.</summary>
            public PhasedBattleRow? Row { get; set; }

            public LineBattleRecord? Record { get; set; }

            public LinePast? Past { get; set; }

            public int OwnId(int card) => OwnIds >= 0 ? OwnIds + card : State.Sides[Player].Cards[card].Id;

            public int OwnIndex(long id)
            {
                for (int i = 0; i < State.Sides[Player].Cards.Length; i++)
                {
                    if (OwnId(i) == id)
                    {
                        return i;
                    }
                }

                return -1;
            }

            public LineRefusal Check(in LineOrder order)
                => Phase == LineSandboxPhase.Done ? LineRefusal.BattleOver : !Rules.Opens(Step, order.Kind) ? LineRefusal.NotInRelease : LineRound.Check(Rules, State, Player, order);
        }

        private static LineBoard Board(LineSandbox b)
        {
            LineTale t = b.Tale;
            var sides = new LineBoardSide[2];
            for (int k = 0; k < 2; k++)
            {
                LineTaleSide from = t.Sides[k];
                LineCard[] cards = from.Side.Cards;
                var side = new LineBoardSide(cards.Length) { NameRu = from.Side.NameRu, ShortRu = from.ShortRu, WhomRu = from.WhomRu, LeadCard = from.LeadCard, Morale = from.Morale };
                side.MoraleParts.AddRange(from.MoraleParts);
                for (int i = 0; i < cards.Length; i++)
                {
                    side.NamesRu[i] = cards[i].NameRu;
                    side.LeaderIds[i] = from.LeaderIds[i];
                    side.LeaderNamesRu[i] = cards[i].LeaderNameRu;
                }

                sides[k] = side;
            }

            return new LineBoard(b.Rules, b.State, b.Player, b.Phase, t.Step, sides[0], sides[1])
            {
                Records = b.Records,
                CommanderLine = b.CommanderLine,
                SeesReserve = b.SeesReserve,
                Id = t.DiceId,
                County = t.County,
                PlaceRu = t.PlaceRu,
                TitleRu = t.TitleRu,
                TitleShortRu = t.TitleShortRu,
                DateRu = t.DateRu,
                Tale = t,
                ResultRu = b.State.Winner == b.Player ? t.WonRu : t.LostRu,
                OwnIds = b.Player * UnitsPerSide,
                Advice = b.Phase == LineSandboxPhase.Order ? b.Advice() : (LineOrder?)null,
                FoeIds = (1 - b.Player) * UnitsPerSide,
            };
        }

        // ------------------------------------------------------------------ the battles of the world

        /// <summary>The running battle <paramref name="id"/> of the player; null when there is none.</summary>
        private LineBoard? WorldBoard(int id)
        {
            AttackState s = World.Wars.Ext.Attack;
            int i = s.BattleIndex(id);
            LineBattleRecord? rec = World.Wars.Log.LiveLine(id);
            WarExt? ext = Sim.Warfare?.Ext(World);
            WarSide side = i < 0 ? WarSide.None : WarExt.BattleSideOf(World, id, Player);
            if (side == WarSide.None || rec == null || ext == null || LineTable == null || s.Battles[i].Line.Decided)
            {
                return null;
            }

            PhasedBattleRow row = s.Battles[i];
            int me = side == WarSide.Attacker ? LineState.Attacker : LineState.Defender;
            LineBoard b = OfRecord(rec, row.Line, me, true, row.AwaitsDeploy ? LineSandboxPhase.Deploy : LineSandboxPhase.Order, row.Step);
            b.CommanderLine = ext.CommanderLine(World, id)?.Col[me];
            b.SeesReserve = ext.SeesReserve(row, me);
            b.Given = row.Given && row.Master == me ? row.Order : (LineOrder?)null;
            b.Advice = ext.Advice(World, id);
            b.Stand = row.AwaitsDeploy ? ArrayOf(row, me) : null;
            List<LineUnitRecord> units = (me == LineState.Attacker ? rec.A : rec.D).Units;
            for (int k = 0; k < units.Count; k++)
            {
                b.Sides[me].Own[k] = units[k].Owner == Player;
                b.Sides[me].Ally[k] = units[k].Owner != Player;
            }

            b.Date = row.Started.ToString();
            b.DateRu = Ru.Date(row.Started);
            b.RoundEnds = row.PhaseEnds.ToString();
            b.Row = row;
            return b;
        }

        /// <summary>The finished battle of a report, as its last state stands; null without a record.</summary>
        private LineBoard? PastBoard(BattleReport rep, int index)
        {
            LineBattleRecord? rec = rep.Line;
            if (rec?.Final == null || LineTable == null)
            {
                return null;
            }

            // The side of the player is that of the day of the battle; a battle of his vassals is «ours» while one side alone is
            // of his realm (the beaten may have become vassals since).
            bool attack = rec.Master >= 0 ? rec.Master == LineState.Attacker : InMyRealm(rep.AttackerLead);
            bool mine = rec.Master >= 0 || attack != InMyRealm(rep.DefenderLead);
            attack |= !mine;
            LineBoard b = OfRecord(rec, rec.Final, attack ? LineState.Attacker : LineState.Defender, mine, LineSandboxPhase.Done, World.Wars.Ext.Attack.StepOf(LineTable));
            b.SeesReserve = true;
            b.Date = rec.Start.ToString();
            b.DateRu = Ru.Date(rec.Start);
            b.Past = new LinePast(rep, rec, index);
            CharacterId winner = rep.AttackerWon ? rep.AttackerLead : rep.DefenderLead;
            CharacterId loser = rep.AttackerWon ? rep.DefenderLead : rep.AttackerLead;
            CharacterId enemy = attack ? rep.DefenderLead : rep.AttackerLead;
            string how = mine ? (rep.AttackerWon == attack ? "Наше войско одолело: разбит " + Name(enemy) : Name(enemy) + " разбил наше войско") : Name(winner) + " разбил " + Name(loser);
            b.ResultRu = how + " — " + b.PlaceRu + ". Битва шла " + Ru.Days(DaysOf(rep, rec)) + ".";
            return b;
        }

        private static int DaysOf(BattleReport rep, LineBattleRecord rec) => Math.Max(1, rep.Days > 1 ? rep.Days : rec.End.Days - rec.Start.Days);

        private LineBoard OfRecord(LineBattleRecord rec, LineState state, int me, bool mine, LineSandboxPhase phase, int step)
        {
            string place = CountyName(rec.County);
            return new LineBoard(LineTable!, state, me, phase, step, SideOf(rec.A, LineState.Attacker, me, mine), SideOf(rec.D, LineState.Defender, me, mine))
            {
                Records = rec.Rounds,
                Mine = mine,
                Id = rec.BattleId > 0 ? rec.BattleId : -1,
                County = CountyKey(rec.County),
                PlaceRu = place,
                TitleRu = rec.GreatRu.Length > 0 ? rec.GreatRu : "Битва — " + place,
                TitleShortRu = place,
                Great = rec.Great.Length > 0 ? rec.Great : null,
                Record = rec,
                FoeIds = FoeIdsOfWorld,
            };
        }

        private LineBoardSide SideOf(LineSideRecord r, int side, int me, bool mine)
        {
            var s = new LineBoardSide(r.Units.Count) { Morale = r.MoraleStart };
            if (mine && side == me)
            {
                s.NameRu = "Наше войско";
                s.ShortRu = "Вы";
                s.WhomRu = "нас";
            }
            else
            {
                s.NameRu = r.Host ? "Великое войско" : (r.Raid ? "Ватага: " : "Войско: ") + Name(r.Lead);
                s.ShortRu = r.Host ? "Даны" : mine ? "Враг" : side == LineState.Attacker ? "Нападавшие" : "Оборона";
                s.WhomRu = r.Host ? "данов" : mine ? "врага" : side == LineState.Attacker ? "нападавших" : "оборону";
            }

            for (int i = 0; i < r.Units.Count; i++)
            {
                LineUnitRecord u = r.Units[i];
                s.NamesRu[i] = UnitNameOf(u);
                bool led = !u.Leader.IsNone;
                s.LeaderIds[i] = led && _charKeys.TryGetValue(u.Leader.Packed, out string? key) ? key : string.Empty;
                s.LeaderNamesRu[i] = led ? Name(u.Leader) : string.Empty;
                s.LeadCard = led && u.Leader == r.Commander && s.LeadCard < 0 ? i : s.LeadCard;
            }

            for (int i = 0; i < r.MoraleParts.Count; i++)
            {
                if (r.MoraleParts[i].Id != "base")
                {
                    s.MoraleParts.Add(new LineMoralePart { Ru = r.MoraleParts[i].NameRu, Value = r.MoraleParts[i].V });
                }
            }

            return s;
        }

        private string UnitNameOf(LineUnitRecord u)
        {
            UnitKindDef? d = u.Kind >= 0 && Rules != null ? Rules.Catalog.Kind(u.Kind) : null;
            if (d == null)
            {
                return u.Class >= 0 && u.Class < ClassNamesRu.Length ? ClassNamesRu[u.Class] : "Войско";
            }

            return UnitName(new ArmyUnitRow { Id = u.Id, Kind = (ushort)u.Kind, Origin = u.Origin, Leader = u.Leader }, d, u.Owner, u.OwnerKing);
        }

        private string RoundRu(int round)
        {
            int r = Math.Max(0, Math.Min(LineRules.RoundCount - 1, round));
            return LineTable != null ? LineTable.RoundNamesRu[r] : "Круг " + (r + 1);
        }

        /// <summary>The <c>battles</c> view: the running battles of the player, by their ids.</summary>
        private string BattlesJson()
        {
            var o = new JsonOut();
            o.Arr();
            foreach (PendingBattleView v in WarThreats.Battles(World, Player))
            {
                LineBoard? b = WorldBoard(v.Id);
                if (b != null)
                {
                    WriteBoard(o, b, null, null);
                }
            }

            return o.End().ToString();
        }

        /// <summary>
        /// The <c>battle_log</c> query: a past battle by its index in the war log (<c>logFrom</c> of the report and of the map
        /// seals) — the battle object in the phase <c>done</c> with its rounds and its report.
        /// </summary>
        private string BattleLogJson(int index)
        {
            IReadOnlyList<BattleReport> list = World.Wars.Log.Battles;
            LineBoard? b = index < 0 || index >= list.Count ? null : PastBoard(list[index], index);
            var o = new JsonOut();
            if (b == null)
            {
                Refuse(o, "Запись боя не сохранилась");
            }
            else
            {
                WriteBoard(o, b, null, null);
            }

            return o.ToString();
        }

        // world{} — what a battle of the world has and a sandbox battle has not.
        private void WriteWorldPart(JsonOut o, LineBoard b)
        {
            LineBattleRecord rec = b.Record!;
            o.Key("world").Obj().Prop("mine", b.Mine).Prop("orderGiven", b.Given != null);
            if (b.Row != null)
            {
                PhasedBattleRow row = b.Row.Value;
                o.Prop("roundEndsRu", Ru.Date(row.PhaseEnds)).Prop("daysToRound", Math.Max(0, row.PhaseEnds.Days - World.Date.Days));
            }
            else
            {
                o.Key("roundEndsRu").Null().Key("daysToRound").Null();
            }

            o.Prop("endsOn", rec.End.ToString()).Prop("endsOnRu", Ru.Date(rec.End));
            int t = rec.Terrain;
            bool known = t >= 0 && t < TerrainIds.Length;
            o.Key("terrain").Obj().Prop("id", known ? TerrainIds[t] : null).Prop("ru", known ? TerrainNamesRu[t] : null).End().Prop("river", rec.River);
            NumOrNull(o.Key("logFrom"), b.Past?.Index ?? -1);
            WriteNotes(o, rec);
            o.End();
        }

        private static void WriteNotes(JsonOut o, LineBattleRecord rec)
        {
            o.Key("notesRu").Arr();
            foreach (string n in rec.Notes)
            {
                o.Str(n);
            }

            o.EndArr();
        }

        // The pursuit, the fates and the war: the end of the report of a world battle (the key «pursuit» is open).
        private void WritePast(JsonOut o, LineBoard b, LinePast past)
        {
            BattleReport rep = past.Report;
            LineBattleRecord rec = past.Record;
            LinePursuitRecord p = rec.Pursuit;
            o.Obj().Prop("rolled", p.Rolled).Prop("by", p.ByAttacker ? LineState.Attacker : LineState.Defender).Prop("roll", p.Roll).Prop("mod", p.Mod).Prop("threshold", p.Threshold).Prop("ok", p.Ok)
                .Prop("textRu", !p.Rolled ? (p.WhyNot.Length > 0 ? p.WhyNot : "Погони не было") : (p.Ok ? "Погоня удалась: " : "Погоня не удалась: ") + Ru.Int(p.Roll + p.Mod) + " против " + Ru.Int(p.Threshold)).End();
            o.Key("fates").Arr();
            foreach (LineFateRecord f in rec.Fates)
            {
                WriteFate(o, f);
            }

            o.EndArr();
            bool attack = b.Player == LineState.Attacker;
            Fx chance = attack ? rep.Chance : Fx.One - rep.Chance;
            NumOrNull(o.Key("battle"), b.Id);
            o.Prop("logFrom", past.Index).Prop("mine", b.Mine).Prop("me", b.Player).Prop("title", b.TitleRu).Prop("county", b.County).Prop("placeRu", b.PlaceRu).Prop("skirmish", rec.Skirmish).Prop("great", b.Great)
                .Prop("from", Ru.Date(rec.Start)).Prop("to", Ru.Date(rec.End)).Prop("days", DaysOf(rep, rec)).Prop("enemy", Name(attack ? rep.DefenderLead : rep.AttackerLead))
                .Prop("chance", (chance * 100).RoundToInt()).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(chance))).Prop("score", rep.Score, 1).Prop("prestige", rep.Prestige, 0)
                .Prop("banner", !rec.Banner ? null : rep.AttackerWon == attack ? "taken" : "lost");
            WriteNotes(o, rec);
        }

        private void WriteFate(JsonOut o, LineFateRecord f)
        {
            string name = Name(f.Who);
            string id = _charKeys.TryGetValue(f.Who.Packed, out string? key) ? key : string.Empty;
            string text = f.Fate switch
            {
                LineFate.Dead => name + " пал",
                LineFate.Captured => name + " попал в плен",
                LineFate.Wounded => name + " ранен",
                _ => name + " цел",
            };
            string fate = f.Fate switch
            {
                LineFate.Dead => "dead",
                LineFate.Captured => "captured",
                LineFate.Wounded => "wounded",
                _ => "ok",
            };
            o.Obj().Prop("id", H(f.Who.Packed)).Prop("name", name).Prop("portrait", Portrait(id)).Prop("side", f.Attacker ? LineState.Attacker : LineState.Defender).Prop("sign", f.Sign).Key("roll").Arr();
            foreach (int v in f.Rolls)
            {
                o.Num(v);
            }

            o.EndArr().Prop("fate", fate).Prop("why", f.Why.Length > 0 ? f.Why : null)
                .Prop("textRu", text + " (бросок " + string.Join(", ", f.Rolls) + ")" + (f.Why.Length > 0 ? " — " + f.Why : string.Empty)).End();
        }

        // The event battle_report: the report of the battle object with its rounds, and the line of the toast.
        private void WriteReportEvent(JsonOut o, LineBoard b)
        {
            o.Prop("text", b.ResultRu);
            WriteReportBody(o, b, b.State);
            WriteRounds(o, b, b.State);
            WriteMusterAgain(o, "battle_report", b.State.Winner == b.Player);
        }

        // ------------------------------------------------------------------ the button of the march

        /// <summary>
        /// <c>battle_odds</c> {army, target}: the one forecast (22 §9.1) of our army against the enemy at <c>target</c> — an army or
        /// a county — on the day of the meeting: the chance, the field and what the Дух is made of.
        /// </summary>
        private void FBattleOdds(JsonOut o, JsonValue args)
        {
            World w = World;
            ArmyId id = ArmyId.FromPacked(ParseH(args.Str("army")));
            string? why = null;
            LineForecast? f = null;
            int days = 0;
            if (LineTable == null || !w.Armies.Contains(id) || w.Armies.Get(id).Owner != Player)
            {
                why = "Нет такого войска";
            }
            else
            {
                ArmyRow a = w.Armies.Get(id);
                ArmyId target = ArmyId.FromPacked(ParseH(args.Str("target")));
                CountyId at = w.Armies.Contains(target) ? w.Armies.Get(target).Location : County(args.Str("target"));
                Fx way = Fx.MaxValue;
                if (w.Counties.Contains(at))
                {
                    PathTo(a.NextCounty.IsNone ? a.Location : a.NextCounty, at, out way);
                }

                if (way == Fx.MaxValue)
                {
                    why = "Туда нет пути";
                }
                else
                {
                    days = way.RoundToInt();
                    if (w.Armies.Contains(target))
                    {
                        f = WarForecasts.Battle(w, Balance, id, target, days)?.Line;
                    }
                    else
                    {
                        // Whichever enemy army of the county is named, all that stand there meet us.
                        foreach (ArmyId e in w.Armies)
                        {
                            if (f == null && e != id && w.Armies.Get(e).Location == at)
                            {
                                f = WarForecasts.Battle(w, Balance, id, e, days)?.Line;
                            }
                        }
                    }

                    why = f == null ? "Биться там не с кем" : null;
                }
            }

            if (f == null)
            {
                o.Obj().Prop("ok", false).Prop("whyNotRu", why).Key("chance").Null().Key("chanceTextRu").Null().Key("fieldTiles").Arr().EndArr().Key("partsRu").Arr().EndArr().End();
                return;
            }

            int chance = (f.Chance * 100).RoundToInt();
            LineSetup s = f.Setup;
            o.Obj().Prop("ok", true).Prop("whyNotRu", (string?)null).Prop("chance", chance).Prop("chanceTextRu", ChanceRu(chance, true, false)).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(f.Chance)))
                .Prop("meetIn", days).Prop("battleDays", f.Days).Prop("skirmish", s.Skirmish).Prop("great", s.Great?.Id).Prop("titleRu", s.Great?.NameRu);
            WriteTiles(o.Key("fieldTiles"), LineTable!, f.Deployed);
            o.Key("partsRu").Arr();
            if (s.Skirmish)
            {
                o.Str("Стычка: бьётся одна Колонна");
            }

            o.Str("Мощь: " + N(LineBuild.Shown(LineBuild.ArmyPower(s.A.Side))) + " против " + N(LineBuild.Shown(LineBuild.ArmyPower(s.D.Side))));
            MoraleRu(o, "Дух наших", s.A);
            MoraleRu(o, "Дух врага", s.D);
            o.EndArr().End();
        }

        // «Дух наших 10: Полководец +1, Знать +1».
        private static void MoraleRu(JsonOut o, string whose, LineSetupSide side)
        {
            var parts = new List<string>();
            foreach (LineMoraleLine p in side.MoraleParts)
            {
                if (p.Id != "base")
                {
                    parts.Add(p.NameRu + " " + Signed(p.V));
                }
            }

            o.Str(whose + " " + side.MoraleStart.ToString(CultureInfo.InvariantCulture) + (parts.Count > 0 ? ": " + string.Join(", ", parts) : string.Empty));
        }
    }
}
