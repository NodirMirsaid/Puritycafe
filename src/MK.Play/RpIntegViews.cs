using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Events;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.Views;

namespace MK.Play
{
    /// <summary>
    /// rp/integ: the parts of the role-play views that the screens of <c>docs/play/js/rp</c> read beyond 18 §18.6 (rp/ui
    /// «Расширения договора»): person fields for PortraitGen, trait texts and the ruler's voice, the actors and consequences of a
    /// «Весть», the candle preview and the outcome after a choice. Pure reads, outside the world hash.
    /// </summary>
    public sealed partial class Session
    {
        // The ruler's inner voice per trait (18 §11.1 situation «inner»): first person, [ИГРА] — game lines, no person is quoted.
        private static readonly Dictionary<string, (string In, string Against)> TraitVoice = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["tr.bold"] = ("Если не я — кто встанет первым?", "Отсидеться за валом, пока другие бьются?"),
            ["tr.timid"] = ("Живой король нужнее мёртвого героя.", "Лезть в сечу самому — безумие."),
            ["tr.openhanded"] = ("Кольцо из моих рук помнят дольше слова.", "Отказать своему — словно отрезать от себя."),
            ["tr.miserly"] = ("Серебро в сундуке — войско завтра.", "Раздать нажитое за один пир?"),
            ["tr.meek"] = ("Тихий ответ гасит гнев.", "Кричать на своих людей — не по мне."),
            ["tr.irascible"] = ("Обиду смывают сразу, а не завтра.", "Проглотить такое — и улыбаться?"),
            ["tr.straight"] = ("Слово, данное при людях, — не пустое.", "Сказать полуправду — и помнить её всю жизнь."),
            ["tr.sly"] = ("Пусть думают, что знают, чего я хочу.", "Выложить всё на стол — глупость."),
            ["tr.industrious"] = ("Дело не ждёт, и я не стану ждать.", "Бросить начатое на полдороге?"),
            ["tr.idle"] = ("Пусть ривы считают — на то они и ривы.", "Сидеть над счётом до ночи?"),
            ["tr.clement"] = ("Пощада — тоже сила.", "Казнить того, кто просит милости?"),
            ["tr.pitiless"] = ("Простишь одного — придут десять.", "Отпустить виноватого — показать слабость."),
            ["tr.modest"] = ("Не мне хвалиться — дело скажет само.", "Требовать почестей, как язычник-ярл?"),
            ["tr.haughty"] = ("Моя кровь — кровь Кердика.", "Склонить голову перед меньшим?"),
            ["tr.devout"] = ("Бог даст победу тому, кто не оставил Его.", "Уйти от алтаря до конца службы?.."),
            ["tr.doubter"] = ("Спросить «почему» — не грех.", "Верить на слово всякому знамению?"),
            ["tr.sociable"] = ("Зал полон — и мне легче.", "Сидеть одному, когда люди ждут?"),
            ["tr.solitary"] = ("В тишине думается яснее.", "Ещё один пир до рассвета?"),
        };

        // Short Russian names of the sources the personality content cites (trait_sources: «asser, гл. 37–38»).
        private static readonly Dictionary<string, string> SourceRu = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["asser"] = "Ассер", ["asc"] = "Англосаксонская хроника", ["sawyer1968"] = "грамоты (список Сойера)", ["keynes_lapidge1983"] = "Кейнс и Лапидж",
            ["abbo"] = "Аббон", ["au"] = "Анналы Ольстера", ["pratt2007"] = "Пратт", ["alfred_cp"] = "Альфред, предисловие к «Пастырскому правилу»",
            ["keynes1998"] = "Кейнс", ["downham2007"] = "Даунхем", ["yorke1995"] = "Йорк", ["odnb"] = "Оксфордский биографический словарь",
            ["aethelweard"] = "Этельвеард", ["blair2005"] = "Блэр", ["stenton1971"] = "Стентон", ["smyth1995"] = "Смит", ["abels1998"] = "Эйбелс",
            ["nelson1986"] = "Нельсон", ["wormald1999"] = "Уормолд", ["fulk"] = "письмо Фулька", ["dumville1992"] = "Дамвилл",
        };

        private static readonly string[] DepthWordRu = { "Склонность", "Нрав", "Страсть" };

        private readonly Dictionary<int, int> _rpChosen = new Dictionary<int, int>();

        /// <summary>«asser, гл. 37–38» / «src.asc s.a. 871» → «Ассер, гл. 37–38» / «Англосаксонская хроника, s.a. 871».</summary>
        internal static string SrcRu(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }

            string t = s.StartsWith("src.", StringComparison.Ordinal) ? s.Substring(4) : s;
            int cut = 0;
            while (cut < t.Length && (char.IsLetterOrDigit(t[cut]) || t[cut] == '_'))
            {
                cut++;
            }

            string id = t.Substring(0, cut);
            string rest = t.Substring(cut).TrimStart(',', ' ');
            string name = SourceRu.TryGetValue(id, out string? n) ? n : id;
            return rest.Length > 0 ? name + ", " + rest : name;
        }

        /// <summary>Zone words of the screens (core.js ZONE_RU): enemy, cold, neutral, warm, devoted.</summary>
        /// <summary>
        /// «Расположение с причиной» wherever a person appears in a list (18 §5.1, §13): <c>op</c>, <c>opZone</c> and the main reason
        /// <c>opWhy</c> of <paramref name="who"/> towards the player; nothing without the role-play layer.
        /// </summary>
        internal void OpinionProps(JsonOut o, CharacterId who)
        {
            World w = World;
            if (!w.RoleplayEnabled || who.IsNone || who == Player || !w.Characters.Contains(who) || !w.Characters.Contains(Player))
            {
                return;
            }

            var reasons = new List<OpinionReason>();
            int total = RoleplayOpinion.Explain(w, who, Player, reasons);
            string? why = null;
            int best = 0;
            foreach (OpinionReason r in reasons)
            {
                int a = Math.Abs(r.Amount);
                if (a > best || (a == best && a > 0 && why != null && string.CompareOrdinal(r.TextRu, why) < 0))
                {
                    best = a;
                    why = r.TextRu;
                }
            }

            if (why != null && why.StartsWith("Помнит: в ", StringComparison.Ordinal))
            {
                int sp = why.IndexOf(' ', 10);
                string rest = sp > 0 ? why.Substring(sp + 1) : why;
                why = "помнит: " + (rest.StartsWith("— ", StringComparison.Ordinal) ? rest.Substring(2) : rest);
            }

            o.Prop("op", total).Prop("opZone", ZoneUi(total)).Prop("opZoneRu", ZoneUiRu(total)).Prop("opWhy", why);
        }

        internal static string ZoneUi(int total) => total <= -51 ? "enemy" : total <= -11 ? "cold" : total <= 10 ? "neutral" : total <= 50 ? "warm" : "devoted";

        internal static string ZoneUiRu(int total) => total <= -51 ? "Враг" : total <= -11 ? "Неприязнь" : total <= 10 ? "Ровно" : total <= 50 ? "Расположен" : "Предан";

        private static string WarmthKey(int tension) => tension >= 20 ? "warm" : tension > -20 ? "even" : tension > -60 ? "cold" : "broken";

        private static string VerdictUi(string v) => v == "auto" ? "free" : v;

        private static string VerdictRu(string v) => v == "yes" ? "Согласится" : v == "unlikely" ? "Вряд ли" : v == "no" ? "Откажет" : "Согласия не нужно";

        /// <summary>The person of a view (18 §18.6) with the fields PortraitGen needs (the same as the play sheets: js/art.js).</summary>
        private void PersonEx(JsonOut o, CharacterId c)
        {
            World w = World;
            if (c.IsNone || !w.Characters.Contains(c))
            {
                o.Null();
                return;
            }

            ref CharacterRow r = ref w.Characters.Get(c);
            bool female = (r.Flags & CharacterFlags.Female) != 0;
            bool clergy = (r.Flags & CharacterFlags.Clergy) != 0;
            bool alive = r.IsAlive;
            int age = alive ? w.Date.YearsSince(r.Birth) : r.Death.YearsSince(r.Birth);
            o.Obj().Prop("id", H(c.Packed)).Prop("name", Name(c));
            WritePortraitKeys(o, c);
            string? key = Loaded.ContentId(c);
            o.Prop("portrait", key.Length > 0 ? key : null).Prop("age", age).Prop("rankRu", RankRu(c)).Prop("alive", alive)
                .Prop("female", female).Prop("sex", female ? "f" : "m").Prop("clergy", clergy).Prop("title", r.PrimaryTitle.IsNone ? null : TitleName(r.PrimaryTitle))
                .Prop("generated", key.Length == 0).End();
        }

        /// <summary>Who the person is to the player's eye: a title, kinship with the ruler, a cleric, or a member of the court.</summary>
        private string RankRu(CharacterId c)
        {
            World w = World;
            ref CharacterRow r = ref w.Characters.Get(c);
            bool female = (r.Flags & CharacterFlags.Female) != 0;
            if (r.IsAlive && c == HostTop())
            {
                // The army is led by the man, with land or without it (after 878 its leader may hold none).
                return "вождь Великого войска";
            }

            if (!r.PrimaryTitle.IsNone && w.Titles.Contains(r.PrimaryTitle))
            {
                // One style on every screen (20 §0.6): the same words as in «Вассалы» and «Владения».
                return (r.Flags & CharacterFlags.Clergy) != 0 ? (female ? "аббатиса" : "епископ") + " · " + TitleName(r.PrimaryTitle)
                    : TitleRu(c, r.PrimaryTitle);
            }

            CharacterId me = Player;
            string? kin = KinRu(c, me, female);
            if (kin != null)
            {
                return kin;
            }

            if ((r.Flags & CharacterFlags.Clergy) != 0)
            {
                return female ? "аббатиса" : "клирик";
            }

            return female ? "при дворе" : "тэн при дворе";
        }

        private static readonly string[] SeatWordRu = { "посланник", "воевода", "казначей", "соглядатай", "духовник" };

        /// <summary>
        /// Who the person is to the player in a list of names (the wizard of a scheme): kinship, «наследник», the seat in the witan and
        /// the land, joined; <paramref name="near"/> — the family and the witan, whom the lists show first.
        /// </summary>
        private string WhoRu(CharacterId c, CharacterId heir, out bool near)
        {
            World w = World;
            ref CharacterRow r = ref w.Characters.Get(c);
            bool female = (r.Flags & CharacterFlags.Female) != 0;
            var parts = new List<string>();
            string? kin = KinRu(c, Player, female);
            if (kin != null)
            {
                parts.Add(kin);
            }

            if (c == heir)
            {
                parts.Add(female ? "наследница" : "наследник");
            }

            bool seated = false;
            for (int k = 0; w.Rulers.Contains(Player) && k < RulerRow.CouncilSeats; k++)
            {
                if (MK.Sim.Works.Council.SeatValid(w, Balance, Player, w.Rulers.Get(Player).GetSeat((CouncilSeatKind)k)) && w.Rulers.Get(Player).GetSeat((CouncilSeatKind)k).Member == c)
                {
                    parts.Add(SeatWordRu[k]);
                    seated = true;
                }
            }

            near = kin != null || seated;
            if (parts.Count == 0 || !r.PrimaryTitle.IsNone || (r.Flags & CharacterFlags.Clergy) != 0)
            {
                parts.Add(RankRu(c));
            }

            return string.Join(" · ", parts);
        }

        private string? KinRu(CharacterId c, CharacterId me, bool female)
        {
            World w = World;
            if (c == me || !w.Characters.Contains(me))
            {
                return c == me ? "это вы" : null;
            }

            ref CharacterRow r = ref w.Characters.Get(c);
            ref CharacterRow m = ref w.Characters.Get(me);
            if (m.PrimarySpouse == c || r.PrimarySpouse == me)
            {
                return female ? "жена" : "муж";
            }

            if (r.Father == me || r.Mother == me)
            {
                return female ? "дочь" : "сын";
            }

            if (m.Father == c)
            {
                return "отец";
            }

            if (m.Mother == c)
            {
                return "мать";
            }

            bool sameFather = !r.Father.IsNone && r.Father == m.Father;
            bool sameMother = !r.Mother.IsNone && r.Mother == m.Mother;
            if (sameFather || sameMother)
            {
                return female ? "сестра" : "брат";
            }

            CharacterId sp = m.PrimarySpouse;
            if (!sp.IsNone && w.Characters.Contains(sp) && (r.Father == w.Characters.Get(sp).Father && !r.Father.IsNone))
            {
                return female ? "сестра жены" : "брат жены";
            }

            return null;
        }

        /// <summary>The family of a person (father, mother, spouse, children, siblings), for the sheet.</summary>
        private void FamilyJson(JsonOut o, CharacterId c)
        {
            World w = World;
            ref CharacterRow r = ref w.Characters.Get(c);
            bool female = (r.Flags & CharacterFlags.Female) != 0;
            o.Key("family").Arr();
            void One(CharacterId x, string role)
            {
                if (x.IsNone || !w.Characters.Contains(x))
                {
                    return;
                }

                o.Obj();
                o.Key("person");
                PersonEx(o, x);
                o.Prop("roleRu", role).End();
            }

            bool Fem(CharacterId x) => (w.Characters.Get(x).Flags & CharacterFlags.Female) != 0;
            One(r.Father, "отец");
            One(r.Mother, "мать");
            if (!r.PrimarySpouse.IsNone)
            {
                One(r.PrimarySpouse, female ? "муж" : "жена");
            }

            var kids = new List<CharacterId>();
            var sibs = new List<CharacterId>();
            foreach (CharacterId k in w.Characters)
            {
                if (k == c)
                {
                    continue;
                }

                CharacterRow kr = w.Characters.Get(k);
                if (kr.Father == c || kr.Mother == c)
                {
                    kids.Add(k);
                }
                else if ((!r.Father.IsNone && kr.Father == r.Father) || (!r.Mother.IsNone && kr.Mother == r.Mother))
                {
                    sibs.Add(k);
                }
            }

            MK.Sim.Life.LifeRules.SortByAge(w, kids);
            MK.Sim.Life.LifeRules.SortByAge(w, sibs);
            foreach (CharacterId k in kids)
            {
                One(k, Fem(k) ? "дочь" : "сын");
            }

            foreach (CharacterId k in sibs)
            {
                One(k, Fem(k) ? "сестра" : "брат");
            }

            o.End();
        }

        // ------------------------------------------------------------------ «Весть» (S13R)

        /// <summary>
        /// The actors of an open instance: those bound by the director, else the people its options name (memory holders,
        /// threads, opinions) — so a historical episode («Второй после короля») shows its counterpart (Альфред) in the window.
        /// </summary>
        private List<(CharacterId Who, string Slot, string? Role)> EventActors(EventInstance inst, EventDef d)
        {
            World w = World;
            var list = new List<(CharacterId, string, string?)>();
            CharacterId[] bound = RpEvents.ActorsOf(w, inst.Id);
            foreach (ActorSpec a in d.Actors)
            {
                CharacterId c = a.Slot >= 0 && a.Slot < bound.Length ? bound[a.Slot] : CharacterId.None;
                if (!c.IsNone && w.Characters.Contains(c))
                {
                    list.Add((c, ((char)('a' + a.Slot)).ToString(), a.Role));
                }
            }

            if (list.Count > 0)
            {
                return list;
            }

            CharacterId owner = inst.Owner;
            void Add(CharacterId c)
            {
                if (c.IsNone || c == owner || !w.Characters.Contains(c) || list.Count >= 3)
                {
                    return;
                }

                foreach ((CharacterId x, string _, string? _) in list)
                {
                    if (x == c)
                    {
                        return;
                    }
                }

                list.Add((c, "x" + list.Count.ToString(CultureInfo.InvariantCulture), null));
            }

            foreach (EventOptionDef opt in d.Options)
            {
                foreach (EventTermDef t in opt.Effects)
                {
                    switch (t.Kind)
                    {
                        case "memory":
                            Add(RpEvents.Resolve(w, t.Ref("holder"), owner, bound));
                            break;
                        case "thread":
                            Add(RpEvents.Resolve(w, t.Ref("with"), owner, bound));
                            break;
                        case "opinion":
                            Add(t.Character != 0 ? EventEngine.ByKey(w, t.Character) : t.Str("of") != null ? RpEvents.Resolve(w, t.Ref("of"), owner, bound) : inst.Other);
                            break;
                        case "join_war":
                            Add(EventEngine.ByKey(w, t.Character));
                            break;
                    }
                }
            }

            if (list.Count == 0 && !inst.Other.IsNone)
            {
                Add(inst.Other);
            }

            return list;
        }

        private static string Fill(string? text, List<(CharacterId Who, string Slot, string? Role)> actors, Func<CharacterId, string> name)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? string.Empty;
            }

            string s = text!;
            for (int i = 0; i < 5; i++)
            {
                string slot = ((char)('a' + i)).ToString();
                string tag = "{" + slot + "}";
                if (s.IndexOf(tag, StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                string who = "кто-то при дворе";
                foreach ((CharacterId c, string sl, string? _) in actors)
                {
                    if (sl == slot)
                    {
                        who = name(c);
                    }
                }

                s = s.Replace(tag, who);
            }

            return s;
        }

        private static string? RoleRu(string? role, bool female) => role switch
        {
            "bishop" => "епископ",
            "cleric" => female ? "аббатиса" : "клирик",
            "courtier" => female ? "при дворе" : "придворный",
            "ealdorman" => "элдормен",
            "thegn" => "тэн",
            "friend" => female ? "подруга" : "друг",
            "guest" => female ? "гостья" : "гость",
            "heir" => female ? "наследница" : "наследник",
            "sibling" => female ? "сестра" : "брат",
            "spouse" => female ? "жена" : "муж",
            "child" => female ? "дочь" : "сын",
            "ward" => female ? "воспитанница" : "воспитанник",
            "vassal" => "вассал",
            _ => null,
        };

        /// <summary>Remembers of an option: memory effects with a holder (who, valence, class, the reason).</summary>
        private void OptionRemembers(JsonOut o, EventInstance inst, EventDef d, EventOptionDef opt, List<(CharacterId Who, string Slot, string? Role)> actors)
        {
            World w = World;
            CharacterId[] bound = RpEvents.ActorsOf(w, inst.Id);
            o.Key("remembers").Arr();
            foreach (EventTermDef t in opt.Effects)
            {
                if (t.Kind != "memory")
                {
                    continue;
                }

                CharacterId holder = RpEvents.Resolve(w, t.Ref("holder"), inst.Owner, bound);
                if (holder.IsNone || holder == inst.Owner || !w.Characters.Contains(holder))
                {
                    continue;
                }

                int kind = MemoryKinds.IndexOf(t.Str("mem"));
                int valence = t.Str("valence") != null ? t.Int("valence") : kind >= 0 ? MemoryKinds.All[kind].Valence : 1;
                string cls = t.Str("class") ?? (kind >= 0 ? MemoryKinds.All[kind].Class.ToString().ToLowerInvariant() : "short");
                string text = t.Str("reason_ru") ?? (kind >= 0 ? MemoryKinds.All[kind].TextRu.Replace("{год}", w.Date.Year.ToString(CultureInfo.InvariantCulture)) : (valence >= 0 ? "сделал мне добро" : "обидел меня"));
                o.Obj();
                o.Key("person");
                PersonEx(o, holder);
                o.Prop("valence", valence).Prop("classRu", cls == "eternal" ? "навсегда" : cls == "long" ? "надолго" : "ненадолго").Prop("textRu", Fill(text, actors, Name)).End();
            }

            o.End();
        }

        private void OptionBadges(JsonOut o, EventInstance inst, EventOptionDef opt)
        {
            o.Key("badges").Arr();
            foreach (EventTermDef t in opt.Effects)
            {
                if (t.Kind == "memory" || t.Kind == "thread" || t.Kind == "chronicle" || t.Kind == "trait" || t.Kind == "stress" || t.Kind == "chain"
                    || t.Kind == "secret" || t.Kind == "hook" || t.Kind == "integrity" || t.Kind == "relief")
                {
                    continue;
                }

                EffectBadge b = EventViews.Badge(World, Namer, inst, t);
                if (b.Icon == "other")
                {
                    continue;
                }

                if (t.Kind == "opinion")
                {
                    // The badge of the play stream names «противник» when the person is an actor of the episode: resolve it.
                    CharacterId of = t.Character != 0 ? EventEngine.ByKey(World, t.Character)
                        : t.Str("of") != null ? RpEvents.Resolve(World, t.Ref("of"), inst.Owner, RpEvents.ActorsOf(World, inst.Id)) : inst.Other;
                    string who = of.IsNone || !World.Characters.Contains(of) ? "собеседник" : Name(of);
                    b = new EffectBadge("opinion", (t.A > 0 ? "+" : t.A < 0 ? "−" : string.Empty) + Math.Abs(t.A).ToString(CultureInfo.InvariantCulture)
                        + " расположения: " + who + " (" + YearsRu(t.B) + ")");
                }

                bool good = !b.TextRu.StartsWith("−", StringComparison.Ordinal) && !b.TextRu.StartsWith("-", StringComparison.Ordinal);
                o.Obj().Prop("icon", BadgeIconUi(b.Icon)).Prop("textRu", b.TextRu).Prop("good", good).End();
            }

            o.End();
        }

        private static string YearsRu(int n)
        {
            int a = Math.Abs(n) % 100, b = a % 10;
            string w = a > 10 && a < 20 ? "лет" : b == 1 ? "год" : b >= 2 && b <= 4 ? "года" : "лет";
            return n.ToString(CultureInfo.InvariantCulture) + " " + w;
        }

        private static string BadgeIconUi(string icon) => icon switch
        {
            "gold" => "gold",
            "prestige" => "prestige",
            "piety" => "piety",
            "opinion" => "emblem-people",
            "county" => "target-county",
            "garrison" => "emblem-martial",
            "health" => "emblem-omen",
            "marriage" => "emblem-legacy",
            "war" => "war",
            "peace" => "seal",
            "edge" => "emblem-martial",
            "army" => "war",
            "siege" => "emblem-martial",
            _ => "quill",
        };

        /// <summary>Candle preview of a cost: tier and burn before and after (the screens show no numbers).</summary>
        private void CandlePreview(JsonOut o, CharacterId me, CostResult cost)
        {
            InnerRow? inner = World.Roleplay.InnerOf(me);
            int from = inner?.Stress ?? 0;
            int to = Math.Max(0, from + cost.Stress - cost.Relief);
            o.Key("candle").Obj().Prop("from", Rp.StressLevel(from)).Prop("to", Rp.StressLevel(to)).Prop("burnFrom", Burn(from)).Prop("burnTo", Burn(to)).End();
        }

        private static int Burn(int stress)
        {
            int level = Rp.StressLevel(stress);
            return level >= 3 ? 1000 : RpMath.Clamp((stress - level * 100) * 10, 0, 1000);
        }

        // Opening lines of the main actor by his deepest trait (18 §11.1, situation «ask»): [ИГРА] game lines, no person is quoted.
        // Two per trait, warm and cold; the plain court line is the fallback.
        private static readonly Dictionary<string, (string Warm, string Cold)> TraitOpening = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["tr.bold"] = ("Государь, дело не терпит робости — выслушай.", "Скажу прямо, государь, я не из пугливых."),
            ["tr.timid"] = ("Прости, государь, что тревожу… но больше не к кому.", "Я бы не пришёл, государь, если бы мог промолчать."),
            ["tr.openhanded"] = ("Государь, я не за себя прошу — за людей.", "Я своё отдал, государь. Теперь твоё слово."),
            ["tr.miserly"] = ("Государь, тут счёт, и счёт немалый.", "Дело денежное, государь, а серебро любит тишину."),
            ["tr.meek"] = ("Если позволишь, государь, одно слово.", "Не гневайся, государь, я коротко."),
            ["tr.irascible"] = ("Государь, кровь кипит — выслушай, пока не поздно!", "Довольно ждать, государь. Решай."),
            ["tr.straight"] = ("Скажу как есть, государь, ты знаешь, я не лукавлю.", "Правду, государь, хоть она тебе и не по сердцу."),
            ["tr.sly"] = ("Государь, есть дело — с глазу на глаз.", "Ты ведь хочешь знать, что говорят за твоей спиной, государь?"),
            ["tr.industrious"] = ("Государь, я уже всё обдумал — нужен лишь твой ответ.", "Работа стоит, государь, пока ты молчишь."),
            ["tr.idle"] = ("Государь, дело пустяшное, но решать тебе.", "Меня послали, государь, — я и пришёл."),
            ["tr.clement"] = ("Государь, тут нужна милость — и твоя рука.", "Пожалей людей, государь, если не меня."),
            ["tr.pitiless"] = ("Государь, тут надо рубить, а не гладить.", "Мягкость здесь не поможет, государь."),
            ["tr.modest"] = ("Я человек малый, государь, но дело большое.", "Не обо мне речь, государь."),
            ["tr.haughty"] = ("Государь, моему роду есть что сказать.", "Я не привык просить, государь. Но выслушай."),
            ["tr.devout"] = ("Мир тебе, государь. Я пришёл по делу Божьему и людскому.", "Подумай о душе, государь, прежде чем ответить."),
            ["tr.doubter"] = ("Государь, я спрошу то, что другие боятся спросить.", "Не всё так, как говорят, государь."),
            ["tr.sociable"] = ("Государь! Весь зал уже знает — теперь узнай и ты.", "Все шепчутся, государь, а скажу один я."),
            ["tr.solitary"] = ("Государь, я пришёл один и скажу коротко.", "Мне бы не стоять здесь, государь, но дело зовёт."),
        };

        /// <summary>
        /// The reply of the main actor (18 §11.1): by the situation, the actor's deepest trait and his opinion — [ИГРА] lines.
        /// The plain «ask» line is coloured by the trait so two Вести in a row do not open with the same words.
        /// </summary>
        private string ReplyRu(string? situation, int opinion, bool female, CharacterId actor = default, ulong variant = 0)
        {
            bool warm = opinion > 10, cold = opinion < -10;
            // Совет через раз звучит голосом нрава советчика, чтобы двор не повторял одну фразу (вариант — по ключу Вести).
            if (situation == "counsel" && (variant & 1) == 1 && DeepestTraitId(actor) is string ct && TraitOpening.TryGetValue(ct, out (string Warm, string Cold) cl))
            {
                return cold ? cl.Cold : cl.Warm;
            }

            switch (situation)
            {
                case "refuse":
                    return cold ? "Я служу тебе, государь, но и мои люди должны есть." : "Скажи слово — и я исполню.";
                case "counsel":
                    return warm ? "Выслушай меня, государь, я скажу как есть." : "Решай сам, но я тебя предупредил.";
                case "greet":
                    return warm ? "Рад видеть тебя в добром здравии, государь!" : "Государь.";
                case "grief":
                    return "Тяжёлый день, государь. Будь рядом.";
                case "threat":
                    return cold ? "Подумай, прежде чем отвечать." : "Беда у порога, государь. Что прикажешь?";
                default:
                    string? trait = DeepestTraitId(actor);
                    if (trait != null && TraitOpening.TryGetValue(trait, out (string Warm, string Cold) line))
                    {
                        return cold ? line.Cold : line.Warm;
                    }

                    return warm ? "Государь, я пришёл к тебе с делом — выслушай." : cold ? "Ответь мне прямо, государь." : "Государь, дело ждёт твоего слова.";
            }
        }

        /// <summary>Catalogue id of the deepest trait of <paramref name="c"/> (first slot on a tie); null without personality.</summary>
        private string? DeepestTraitId(CharacterId c)
        {
            if (c.IsNone)
            {
                return null;
            }

            PersonalityRow? p = World.Roleplay.PersonalityOf(c);
            if (p == null)
            {
                return null;
            }

            int best = -1, depth = 0;
            for (int s = 0; s < 3; s++)
            {
                if (p.Trait[s] != PersonalityRow.NoTrait && p.Depth(s) > depth)
                {
                    best = s;
                    depth = p.Depth(s);
                }
            }

            return best < 0 ? null : World.RpContent.Traits.IdOf(p.Trait[best]);
        }

        private string OutcomeReplyRu(EventOptionDef opt, int opinion)
        {
            int v = 0;
            foreach (EventTermDef t in opt.Effects)
            {
                if (t.Kind == "memory")
                {
                    int kind = MemoryKinds.IndexOf(t.Str("mem"));
                    v += t.Str("valence") != null ? t.Int("valence") : kind >= 0 ? MemoryKinds.All[kind].Valence : 0;
                }
                else if (t.Kind == "opinion")
                {
                    v += Math.Sign(t.A);
                }
                else if (t.Kind == "thread")
                {
                    v += Math.Sign(t.Int("tension"));
                }
            }

            return v > 0 ? "Спасибо, государь. Я этого не забуду." : v < 0 ? "Как скажешь. Но запомню и это." : opinion > 10 ? "Твоё слово — моё дело." : "Будь по-твоему.";
        }

        /// <summary>Writes the after-choice part of an instance the player has already answered (the command waits for the next day).</summary>
        private void EventOutcome(JsonOut o, EventDef d, int index, int actorOpinion, bool hasActor)
        {
            EventOptionDef opt = d.Options[index];
            bool historicalFork = d.Historical && HasHistoricalOption(d);
            o.Prop("chosen", index);
            o.Key("outcome").Obj();
            o.Prop("replyRu", hasActor ? OutcomeReplyRu(opt, actorOpinion) : null);
            if (historicalFork)
            {
                o.Prop("asHistory", opt.AsHistory).Prop("historyRu", (opt.AsHistory ? "Как было: " : "Иначе, чем было: ") + HistoryNoteRu(d));
            }

            string annal = opt.ChronicleRu ?? (d.Historical && d.Episode ? Name(Player) + " решил: «" + opt.LabelRu.Replace("«", "„").Replace("»", "“") + "»" : null) ?? string.Empty;
            o.Prop("annalsRu", annal.Length > 0 ? annal : null);
            o.End();
        }

        private static bool HasHistoricalOption(EventDef d)
        {
            foreach (EventOptionDef x in d.Options)
            {
                if (x.AsHistory)
                {
                    return true;
                }
            }

            return false;
        }

        private static string HistoryNoteRu(EventDef d)
        {
            foreach (EventOptionDef x in d.Options)
            {
                if (x.AsHistory)
                {
                    return "в истории выбрали «" + x.LabelRu + "»" + (d.Sources.Count > 0 ? " (" + SrcRu(d.Sources[0]) + ")" : string.Empty);
                }
            }

            return string.Empty;
        }

        private CharacterId HeirOf(CharacterId c)
        {
            if (!World.Characters.Contains(c) || !World.Characters.Get(c).IsAlive)
            {
                return CharacterId.None;
            }

            List<CharacterId> heirs = MK.Sim.Life.Succession.Heirs(World, c);
            return heirs.Count > 0 ? heirs[0] : CharacterId.None;
        }

        private bool OccasionAny(CharacterId c)
        {
            var probe = new JsonOut();
            Occasion(probe, c);
            return probe.ToString() != "{}";
        }

        private bool PlotsAgainst(CharacterId c, CharacterId me)
        {
            foreach (SchemeRow s in World.Roleplay.Schemes)
            {
                if (s.Owner == c && s.Target == me && SchemeKinds.IsHostile(s.Kind) && KnowsOfScheme(s, me))
                {
                    return true;
                }
            }

            return false;
        }

        private static void MemoryJson(JsonOut o, MemoryRow? m)
        {
            if (m == null)
            {
                return;
            }

            string kind = m.Kind < MemoryKinds.All.Length ? MemoryKinds.All[m.Kind].Id : "free";
            o.Key("memory").Obj().Prop("kind", kind).Prop("date", m.Date.ToString())
                .Prop("classRu", m.Class == MemoryClass.Eternal ? "навсегда" : m.Class == MemoryClass.Long ? "надолго" : "ненадолго").End();
        }

        /// <summary>Remembers the player's answer to an instance for the outcome part of <c>rp.event</c> (view state only).</summary>
        internal void NoteEventChoice(int instance, int option)
        {
            _rpChosen[instance] = option;
        }
    }
}
