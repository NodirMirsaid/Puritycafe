using System;
using System.Collections.Generic;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Deeds;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// «Главы» and «Дела» for the page (21 «Завязка» §6): the view <c>chapters</c>, the view <c>prologue</c>, the short line in the
    /// state and the events of the day. Everything here reads; the only change is the command <c>claim_deed</c>, which goes through
    /// the journal like any other. Every key is always present, an empty value is <c>null</c>, every text is Russian and ready to show.
    /// </summary>
    public sealed partial class Session
    {
        private readonly List<ChapterRecord> _chapterRecords = new List<ChapterRecord>();
        private readonly List<ChapterRecord> _prologue = new List<ChapterRecord>();
        private readonly Dictionary<string, DeedRecord> _deedRecords = new Dictionary<string, DeedRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, ChapterRecord> _chapterById = new Dictionary<string, ChapterRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _sourceTitles = new Dictionary<string, string>(StringComparer.Ordinal);
        private ChapterRecord? _evergreen;
        private int _deedCursor;

        private void IndexChapters(LoadResult load)
        {
            foreach (SourceRecord s in load.Sources.Sources)
            {
                _sourceTitles[s.Id] = s.TitleRu;
            }

            var chapters = new List<ChapterRecord>();
            foreach (ChapterRecord r in load.Pack!.Chapters)
            {
                _chapterById[r.Id] = r;
                foreach (DeedRecord d in r.Deeds)
                {
                    _deedRecords[d.Id] = d;
                }

                if (r.Kind == ChapterKind.Prologue)
                {
                    _prologue.Add(r);
                }
                else if (r.Kind == ChapterKind.Evergreen)
                {
                    _evergreen ??= r;
                }
            }

            _prologue.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            foreach (ChapterDef c in World.DeedCatalog.Chapters)
            {
                _chapterRecords.Add(_chapterById[c.Id]);
            }
        }

        // ------------------------------------------------------------------ events of the day

        /// <summary>
        /// The deed log of the day as events for the page: <c>deed_done</c>, <c>chapter_ended</c>, <c>chapter_opened</c>. All three
        /// are toasts by default and never stop the clock on their own (21 §6.4): the page decides how loudly to show them.
        /// </summary>
        private void CollectDeeds(StepEvents step)
        {
            List<DeedNote> log = World.Deeds.Log;
            DeedCatalog cat = World.DeedCatalog;
            for (; _deedCursor < log.Count; _deedCursor++)
            {
                DeedNote n = log[_deedCursor];
                switch (n.Kind)
                {
                    case DeedNoteKind.DeedDone:
                        {
                            DeedDef def = cat.Deeds[n.Index];
                            if (!_deedRecords.TryGetValue(def.Id, out DeedRecord? rec))
                            {
                                break;
                            }

                            AddChronicle(n.Date, "deed", "Дело сделано: " + rec.TitleRu + ".", CountyId.None);
                            Emit(step, "deed_done", o =>
                            {
                                o.Prop("title", "Дело сделано").Prop("text", rec.TitleRu + ". Награда ждёт: " + RewardRu(rec) + ".")
                                    .Prop("deed", rec.Id).Prop("deedRu", rec.TitleRu).Prop("capstone", rec.Capstone).Prop("evergreen", def.Evergreen)
                                    .Prop("chapter", def.Evergreen ? null : cat.Chapters[def.Chapter].Id);
                                o.Key("reward");
                                WriteReward(o, rec);
                            });
                            break;
                        }

                    case DeedNoteKind.ChapterEnded:
                        {
                            ChapterRecord rec = _chapterRecords[n.Index];
                            int done = 0;
                            int missed = 0;
                            ChapterDef def = cat.Chapters[n.Index];
                            for (int i = def.FirstDeed; i < def.FirstDeed + def.DeedCount; i++)
                            {
                                done += World.Deeds.Row(i).IsDone ? 1 : 0;
                                missed += World.Deeds.Row(i).IsMissed ? 1 : 0;
                            }

                            bool complete = n.Arg == 1;
                            string text = "«" + rec.TitleRu + "»: сделано " + Ru.Int(done) + " из " + Ru.Int(def.DeedCount) + (missed > 0 ? ". Несделанное осталось в прошлом — за это ничего не отнимают" : string.Empty) + ".";
                            AddChronicle(n.Date, "deed", "Глава " + rec.Numeral + " окончена. " + text, CountyId.None);
                            Emit(step, "chapter_ended", o => o.Prop("title", "Глава " + rec.Numeral + " окончена").Prop("text", text)
                                .Prop("chapter", rec.Id).Prop("numeral", rec.Numeral).Prop("chapterRu", rec.TitleRu)
                                .Prop("complete", complete).Prop("done", done).Prop("missed", missed).Prop("total", def.DeedCount));
                            break;
                        }

                    case DeedNoteKind.ChapterOpened:
                        {
                            ChapterRecord rec = _chapterRecords[n.Index];
                            AddChronicle(n.Date, "deed", "Открыта глава " + rec.Numeral + " «" + rec.TitleRu + "».", CountyId.None);
                            Emit(step, "chapter_opened", o => o.Prop("title", "Глава " + rec.Numeral + ". " + rec.TitleRu).Prop("text", rec.IntroRu ?? string.Empty)
                                .Prop("chapter", rec.Id).Prop("numeral", rec.Numeral).Prop("chapterRu", rec.TitleRu).Prop("yearsRu", rec.YearsRu)
                                .Prop("plate", rec.Plate).Prop("deeds", rec.Deeds.Count));
                            break;
                        }
                }
            }
        }

        // ------------------------------------------------------------------ views

        /// <summary>The short line of the state (every step): the open chapter, how many rewards wait and the deed to point at.</summary>
        private void WriteDeedsBrief(JsonOut o)
        {
            DeedState s = World.Deeds;
            DeedCatalog cat = World.DeedCatalog;
            if (!s.Enabled)
            {
                o.Null();
                return;
            }

            ChapterRecord? ch = s.Chapter < _chapterRecords.Count ? _chapterRecords[s.Chapter] : null;
            int claimable = 0;
            int open = 0;
            for (int i = 0; i < cat.Deeds.Count; i++)
            {
                DeedRow row = s.Row(i);
                claimable += row.IsDone && !row.IsClaimed ? 1 : 0;
                bool live = cat.Deeds[i].Evergreen || cat.Deeds[i].Chapter == s.Chapter;
                open += live && !row.IsDone && !row.IsMissed ? 1 : 0;
            }

            DeedDef? next = NextDeed();
            o.Obj().Prop("chapter", ch?.Id).Prop("numeral", ch?.Numeral).Prop("chapterRu", ch != null ? ch.TitleRu : _evergreen?.TitleRu)
                .Prop("claimable", claimable).Prop("open", open);
            o.Key("next");
            if (next != null && _deedRecords.TryGetValue(next.Id, out DeedRecord? rec))
            {
                DeedProgress p = DeedSystem.Progress(World, next);
                o.Obj().Prop("id", rec.Id).Prop("titleRu", rec.TitleRu).Prop("have", p.Have).Prop("need", p.Need).Prop("progressRu", ProgressRu(rec, p)).End();
            }
            else
            {
                o.Null();
            }

            o.End();
        }

        /// <summary>
        /// The view <c>chapters</c> (21 §6.1): the open chapter with its texts, history note and deeds, the pool «Дела короля»,
        /// rewards carried over from earlier chapters, the single deed to point at, counts, the teaser of the next chapter and the
        /// chapters already past.
        /// </summary>
        private void QChapters(JsonOut o)
        {
            DeedState s = World.Deeds;
            DeedCatalog cat = World.DeedCatalog;
            o.Obj().Prop("enabled", s.Enabled);
            ChapterRecord? ch = s.Enabled && s.Chapter < _chapterRecords.Count ? _chapterRecords[s.Chapter] : null;
            int total = 0;
            int done = 0;
            int claimed = 0;
            int missed = 0;
            o.Key("chapter");
            if (ch == null)
            {
                o.Null();
            }
            else
            {
                ChapterDef def = cat.Chapters[s.Chapter];
                int left = Math.Max(0, def.Until - World.Date);
                o.Obj().Prop("id", ch.Id).Prop("index", s.Chapter + 1).Prop("of", _chapterRecords.Count).Prop("numeral", ch.Numeral).Prop("titleRu", ch.TitleRu)
                    .Prop("yearsRu", ch.YearsRu).Prop("introRu", ch.IntroRu).Prop("plate", ch.Plate)
                    .Prop("openedOn", s.ChapterOpened.ToString()).Prop("openedRu", Ru.Date(s.ChapterOpened))
                    .Prop("until", def.Until.ToString()).Prop("untilRu", Ru.Date(def.Until)).Prop("daysLeft", left).Prop("leftRu", LeftRu(left));
                o.Key("history");
                WriteClaims(o, ch, "history");
                o.Key("deeds").Arr();
                for (int i = def.FirstDeed; i < def.FirstDeed + def.DeedCount; i++)
                {
                    WriteDeed(o, cat.Deeds[i]);
                    DeedRow row = s.Row(i);
                    total++;
                    done += row.IsDone ? 1 : 0;
                    claimed += row.IsClaimed ? 1 : 0;
                    missed += row.IsMissed ? 1 : 0;
                }

                o.End();
                o.End();
            }

            o.Key("evergreen");
            if (!s.Enabled || _evergreen == null || cat.EvergreenFirst >= cat.Deeds.Count)
            {
                o.Null();
            }
            else
            {
                o.Obj().Prop("id", _evergreen.Id).Prop("titleRu", _evergreen.TitleRu).Prop("introRu", _evergreen.IntroRu);
                o.Key("deeds").Arr();
                for (int i = cat.EvergreenFirst; i < cat.Deeds.Count; i++)
                {
                    WriteDeed(o, cat.Deeds[i]);
                }

                o.End();
                o.End();
            }

            // Done in a chapter that is over, the reward not yet taken: it waits, nothing is lost.
            int claimable = 0;
            o.Key("carried").Arr();
            if (s.Enabled)
            {
                for (int i = 0; i < cat.EvergreenFirst; i++)
                {
                    DeedRow row = s.Row(i);
                    if (cat.Deeds[i].Chapter < s.Chapter && row.IsDone && !row.IsClaimed)
                    {
                        WriteDeed(o, cat.Deeds[i]);
                    }
                }

                for (int i = 0; i < cat.Deeds.Count; i++)
                {
                    claimable += s.Row(i).IsDone && !s.Row(i).IsClaimed ? 1 : 0;
                }
            }

            o.End();
            o.Key("next");
            DeedDef? next = s.Enabled ? NextDeed() : null;
            if (next == null)
            {
                o.Null();
            }
            else
            {
                WriteDeed(o, next);
            }

            o.Key("claimNext");
            DeedDef? claim = s.Enabled ? ClaimNext() : null;
            if (claim == null)
            {
                o.Null();
            }
            else
            {
                WriteDeed(o, claim);
            }

            o.Key("counts").Obj().Prop("total", total).Prop("done", done).Prop("claimed", claimed).Prop("missed", missed)
                .Prop("open", total - done - missed).Prop("claimable", claimable).End();
            o.Key("teaser");
            ChapterRecord? nextCh = s.Enabled && s.Chapter + 1 < _chapterRecords.Count ? _chapterRecords[s.Chapter + 1] : null;
            if (nextCh == null || ch == null)
            {
                o.Null();
            }
            else
            {
                GameDate opens = cat.Chapters[s.Chapter].Until.AddDays(1);
                o.Obj().Prop("id", nextCh.Id).Prop("numeral", nextCh.Numeral).Prop("titleRu", nextCh.TitleRu).Prop("yearsRu", nextCh.YearsRu)
                    .Prop("teaserRu", nextCh.TeaserRu).Prop("plate", nextCh.Plate).Prop("opensOn", opens.ToString())
                    .Prop("opensRu", "Откроется " + Ru.Date(opens) + " года — или раньше, когда вы заберёте награды за все дела этой главы").End();
            }

            o.Key("past").Arr();
            for (int c = 0; s.Enabled && c < s.Chapter && c < _chapterRecords.Count; c++)
            {
                ChapterDef def = cat.Chapters[c];
                int d = 0;
                int cl = 0;
                int ms = 0;
                for (int i = def.FirstDeed; i < def.FirstDeed + def.DeedCount; i++)
                {
                    d += s.Row(i).IsDone ? 1 : 0;
                    cl += s.Row(i).IsClaimed ? 1 : 0;
                    ms += s.Row(i).IsMissed ? 1 : 0;
                }

                ChapterRecord r = _chapterRecords[c];
                o.Obj().Prop("id", r.Id).Prop("numeral", r.Numeral).Prop("titleRu", r.TitleRu).Prop("yearsRu", r.YearsRu)
                    .Prop("total", def.DeedCount).Prop("done", d).Prop("claimed", cl).Prop("missed", ms);
                o.Key("history");
                WriteClaims(o, r, "history");
                o.End();
            }

            o.End();
            o.Key("legend").Arr();
            o.Obj().Prop("mark", "A").Prop("textRu", "летопись или грамота того времени").End();
            o.Obj().Prop("mark", "B").Prop("textRu", "поздний, но надёжный автор или вывод историков").End();
            o.Obj().Prop("mark", "C").Prop("textRu", "предание, житие или догадка").End();
            o.End();
            o.End();
        }

        /// <summary>
        /// The view <c>prologue</c> (21 §6.3): the opening scenes before the first day, in order. Static: it does not depend on the
        /// state of the game, and nothing after the start date is told as past.
        /// </summary>
        private void QPrologue(JsonOut o)
        {
            o.Obj();
            o.Key("scenes").Arr();
            foreach (ChapterRecord r in _prologue)
            {
                o.Obj().Prop("id", r.Id).Prop("order", r.Order).Prop("titleRu", r.TitleRu).Prop("dateRu", r.DateRu).Prop("textRu", r.TextRu)
                    .Prop("plate", r.Plate).Prop("plateAltRu", PlateAlt(r.Plate));
                string? worst = null;
                foreach (Claim c in r.Claims)
                {
                    string mark = c.Reliability.ToString();
                    worst = worst == null || string.CompareOrdinal(mark, worst) > 0 ? mark : worst;
                }

                o.Prop("reliability", worst).Prop("sourceRu", SourcesLine(r.Claims));
                o.Key("claims");
                WriteClaims(o, r, "text_ru");
                o.End();
            }

            o.End();
            ChapterRecord? first = _chapterRecords.Count > 0 ? _chapterRecords[0] : null;
            o.Key("then");
            if (first == null)
            {
                o.Null();
            }
            else
            {
                o.Obj().Prop("chapter", first.Id).Prop("numeral", first.Numeral).Prop("titleRu", first.TitleRu).Prop("yearsRu", first.YearsRu)
                    .Prop("introRu", first.IntroRu).Prop("plate", first.Plate).End();
            }

            o.End();
        }

        private void WriteDeed(JsonOut o, DeedDef def)
        {
            DeedRecord rec = _deedRecords[def.Id];
            DeedRow row = World.Deeds.Row(def.Index);
            DeedProgress p = DeedSystem.Progress(World, def);
            bool claimable = row.IsDone && !row.IsClaimed;
            string state = row.IsClaimed ? "claimed" : row.IsDone ? "done" : row.IsMissed ? "missed" : "open";
            int pct = p.Need <= 0 ? 0 : Math.Min(100, Math.Max(0, p.Have * 100 / p.Need));
            o.Obj().Prop("id", rec.Id).Prop("chapter", def.Evergreen ? null : World.DeedCatalog.Chapters[def.Chapter].Id).Prop("evergreen", def.Evergreen)
                .Prop("area", rec.Area).Prop("areaRu", AreaRu(rec.Area)).Prop("capstone", rec.Capstone)
                .Prop("titleRu", rec.TitleRu).Prop("whyRu", rec.WhyRu).Prop("howRu", rec.HowRu)
                .Prop("have", p.Have).Prop("need", p.Need).Prop("pct", row.IsDone ? 100 : pct).Prop("progressRu", ProgressRu(rec, p))
                .Prop("state", state).Prop("stateRu", StateRu(state)).Prop("done", row.IsDone).Prop("claimed", row.IsClaimed).Prop("missed", row.IsMissed)
                .Prop("claimable", claimable)
                .Prop("doneOn", row.IsDone ? new GameDate(row.DoneOn).ToString() : null).Prop("doneRu", row.IsDone ? Ru.Date(new GameDate(row.DoneOn)) : null)
                .Prop("round", row.Round);
            o.Key("reward");
            WriteReward(o, rec);
            o.Key("nav").Obj().Prop("sheet", rec.Nav.Sheet).Prop("tab", rec.Nav.Tab).Prop("target", NavTarget(rec.Nav.Target, out string? kind)).Prop("targetKind", kind).End();
            o.Key("claim");
            if (claimable)
            {
                o.Obj().Prop("kind", "claim_deed").Prop("deed", rec.Id).End();
            }
            else
            {
                o.Null();
            }

            o.End();
        }

        private static void WriteReward(JsonOut o, DeedRecord rec)
            => o.Obj().Prop("prestige", rec.Prestige).Prop("piety", rec.Piety).Prop("gold", rec.Gold).Prop("textRu", RewardRu(rec)).End();

        private static string RewardRu(DeedRecord rec)
        {
            var parts = new List<string>();
            if (rec.Prestige > 0)
            {
                parts.Add("Престиж +" + Ru.Int(rec.Prestige));
            }

            if (rec.Piety > 0)
            {
                parts.Add("Благочестие +" + Ru.Int(rec.Piety));
            }

            if (rec.Gold > 0)
            {
                parts.Add("Золото +" + Ru.Int(rec.Gold));
            }

            return string.Join(", ", parts);
        }

        private static string ProgressRu(DeedRecord rec, DeedProgress p)
            => rec.ProgressRu.Replace("{have}", Ru.Int(p.Have)).Replace("{need}", Ru.Int(p.Need));

        private static string AreaRu(string area)
        {
            switch (area)
            {
                case "land": return "Земля";
                case "people": return "Люди";
                case "war": return "Война";
                case "dynasty": return "Род";
                case "faith": return "Вера";
                default: return "Дело";
            }
        }

        private static string StateRu(string state)
        {
            switch (state)
            {
                case "claimed": return "Награда получена";
                case "done": return "Сделано — заберите награду";
                case "missed": return "Не успели";
                default: return "В работе";
            }
        }

        private static string LeftRu(int days)
        {
            if (days >= 730)
            {
                return "ещё " + Ru.Years(days / 365);
            }

            return days >= 60 ? "ещё " + Ru.Plural(days / 30, "месяц", "месяца", "месяцев") : "ещё " + Ru.Days(days);
        }

        private static string? PlateAlt(string? plate)
        {
            switch (plate)
            {
                case "pl-867-01-longships": return "Гравюра: ладьи у берега";
                case "pl-867-02-shieldwall": return "Гравюра: стена щитов";
                case "pl-867-03-breach": return "Гравюра: пролом в стене";
                case "pl-867-04-york": return "Гравюра: даны у стен Эофорвика";
                case "pl-867-05-witan": return "Гравюра: король и уитан";
                case "pl-867-06-scriptorium": return "Гравюра: скрипторий";
                case "pl-867-07-feast": return "Гравюра: пир в зале";
                case "pl-867-08-burial": return "Гравюра: погребение";
                case "pl-867-13-ruler-ill": return "Гравюра: больной правитель";
                case "pl-867-14-fyrd-home": return "Гравюра: фирд возвращается домой";
                default: return null;
            }
        }

        // «capital» and «heir» of a navigation hint become real ids of today's world.
        private string? NavTarget(string? target, out string? kind)
        {
            kind = null;
            if (string.IsNullOrEmpty(target))
            {
                return null;
            }

            if (target == "capital")
            {
                CountyId cap = WarQueries.Capital(World, Player);
                kind = "county";
                return World.Counties.Contains(cap) ? CountyKey(cap) : null;
            }

            if (target == "heir")
            {
                List<CharacterId> heirs = World.Characters.Contains(Player) ? Succession.Heirs(World, Player) : new List<CharacterId>();
                kind = "character";
                return heirs.Count > 0 ? H(heirs[0].Packed) : null;
            }

            kind = "county";
            return target;
        }

        private void WriteClaims(JsonOut o, ChapterRecord r, string field)
        {
            o.Arr();
            foreach (Claim c in r.Claims)
            {
                if (c.Field != field)
                {
                    continue;
                }

                o.Obj().Prop("textRu", c.Value).Prop("reliability", c.Reliability.ToString()).Prop("noteRu", c.Note);
                o.Key("sources").Arr();
                foreach (SourceRef s in c.Sources)
                {
                    o.Obj().Prop("id", s.Src).Prop("titleRu", _sourceTitles.TryGetValue(s.Src, out string? t) ? t : s.Src).Prop("locus", s.Locus.Length > 0 ? s.Locus : null).End();
                }

                o.End();
                o.Prop("sourceRu", SourcesLine(new[] { c }));
                o.End();
            }

            o.End();
        }

        private string SourcesLine(IReadOnlyList<Claim> claims)
        {
            var seen = new List<string>();
            foreach (Claim c in claims)
            {
                foreach (SourceRef s in c.Sources)
                {
                    string line = (_sourceTitles.TryGetValue(s.Src, out string? t) ? t : s.Src) + (s.Locus.Length > 0 ? ", " + s.Locus : string.Empty);
                    if (!seen.Contains(line))
                    {
                        seen.Add(line);
                    }
                }
            }

            return string.Join("; ", seen);
        }

        // ------------------------------------------------------------------ the deed to point at

        /// <summary>The first deed whose reward waits: of the open chapter, then carried over, then of the pool.</summary>
        private DeedDef? ClaimNext()
        {
            DeedState s = World.Deeds;
            DeedCatalog cat = World.DeedCatalog;
            DeedDef? carried = null;
            DeedDef? pool = null;
            for (int i = 0; i < cat.Deeds.Count; i++)
            {
                DeedRow row = s.Row(i);
                if (!row.IsDone || row.IsClaimed)
                {
                    continue;
                }

                DeedDef d = cat.Deeds[i];
                if (d.Chapter == s.Chapter)
                {
                    return d;
                }

                if (d.Evergreen)
                {
                    pool ??= d;
                }
                else
                {
                    carried ??= d;
                }
            }

            return carried ?? pool;
        }

        /// <summary>
        /// The single deed the page points at (21 §6.2): the first open deed of the chapter, in the order the chapter teaches, that
        /// the player can work on today; then such a deed of the pool; then any open deed. A deed that only waits for a date or for
        /// a war that is not on is passed over while there is something to do.
        /// </summary>
        private DeedDef? NextDeed()
        {
            DeedState s = World.Deeds;
            DeedCatalog cat = World.DeedCatalog;
            DeedDef? waiting = null;
            if (s.Chapter < cat.Chapters.Count)
            {
                ChapterDef ch = cat.Chapters[s.Chapter];
                for (int i = ch.FirstDeed; i < ch.FirstDeed + ch.DeedCount; i++)
                {
                    DeedRow row = s.Row(i);
                    if (row.IsDone || row.IsMissed)
                    {
                        continue;
                    }

                    if (Actionable(cat.Deeds[i]))
                    {
                        return cat.Deeds[i];
                    }

                    waiting ??= cat.Deeds[i];
                }
            }

            for (int i = cat.EvergreenFirst; i < cat.Deeds.Count; i++)
            {
                if (s.Row(i).IsDone)
                {
                    continue;
                }

                if (Actionable(cat.Deeds[i]))
                {
                    return cat.Deeds[i];
                }

                waiting ??= cat.Deeds[i];
            }

            return waiting;
        }

        private bool Actionable(DeedDef d)
        {
            switch (d.Condition)
            {
                case DeedCondition.KeepRealm:
                    return false;
                case DeedCondition.ArmyMen:
                case DeedCondition.HostBattlesWon:
                case DeedCondition.BattlesWon:
                case DeedCondition.WarsWon:
                case DeedCondition.HostPeace:
                    return World.Wars.IsAtWar(Player);
                default:
                    return true;
            }
        }
    }
}
