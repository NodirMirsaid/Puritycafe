using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Views
{
    /// <summary>
    /// Display names for the view models (the host passes <c>LoadedWorld.Name</c>); the defaults use the given names of
    /// <see cref="World.Names"/> and «титул №N».
    /// </summary>
    public sealed class ViewNamer
    {
        /// <summary>Creates a namer; null delegates fall back to the world's given names.</summary>
        public ViewNamer(World world, Func<CharacterId, string>? character = null, Func<TitleId, string>? title = null)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            CharacterName = character;
            TitleName = title;
        }

        /// <summary>The world.</summary>
        public World World { get; }

        /// <summary>Character names.</summary>
        public Func<CharacterId, string>? CharacterName { get; }

        /// <summary>Title names.</summary>
        public Func<TitleId, string>? TitleName { get; }

        /// <summary>Name of a character (empty for none).</summary>
        public string Of(CharacterId id)
        {
            if (id.IsNone || !World.Characters.Contains(id))
            {
                return string.Empty;
            }

            string s = CharacterName?.Invoke(id) ?? string.Empty;
            if (s.Length == 0)
            {
                s = World.Names[World.Characters.Get(id).Name];
            }

            // A character born without a name (the name pools of the content end before the long-run horizon).
            return s.Length > 0 ? s : "безымянный №" + id.Index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Name of a title.</summary>
        public string Of(TitleId id)
        {
            if (id.IsNone)
            {
                return string.Empty;
            }

            string s = TitleName?.Invoke(id) ?? string.Empty;
            return s.Length > 0 ? s : "титул №" + id.Index.ToString(CultureInfo.InvariantCulture);
        }
    }

    // ===================================================================== S15 «Сваха»

    /// <summary>One candidate of the «Сваха» sheet with its strengths and the consent forecast.</summary>
    public sealed class MatchCandidate
    {
        /// <summary>The candidate.</summary>
        public CharacterId Id { get; internal set; }

        /// <summary>Name.</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>Age.</summary>
        public int Age { get; internal set; }

        /// <summary>Sum of the five skills (diplomacy, martial, stewardship, intrigue, learning).</summary>
        public int Skills { get; internal set; }

        /// <summary>The realm whose ruler the marriage binds (the candidate's top liege; none when it is the author's own realm).</summary>
        public CharacterId AllianceRealm { get; internal set; }

        /// <summary>Counties of <see cref="AllianceRealm"/>.</summary>
        public int AllianceCounties { get; internal set; }

        /// <summary>A title the candidate stands to inherit (first heir of its holder), none otherwise.</summary>
        public TitleId Claim { get; internal set; }

        /// <summary>Tier of <see cref="Claim"/> (0 when none).</summary>
        public int ClaimTier { get; internal set; }

        /// <summary>Why recommended: «Союз», «Навыки», «Притязание» (empty for «Ещё»).</summary>
        public string TagRu { get; internal set; } = string.Empty;

        /// <summary>One-line reasons (≤ 3).</summary>
        public List<string> ReasonsRu { get; } = new List<string>();

        /// <summary>«Согласятся / Откажут» with the parts of the sum.</summary>
        public MarriageForecast Forecast { get; internal set; } = new MarriageForecast();

        /// <summary>«Согласятся» or «Откажут» or the blocker in Russian.</summary>
        public string VerdictRu => Forecast.Blocker != null ? (Forecast.BlockerRu ?? Forecast.Blocker) : Forecast.Accepts ? "Согласятся" : "Откажут";

        internal int Total;
    }

    /// <summary>S15 «Сваха» (17 §4.1): 3 recommended candidates (alliance, skills, claims) and «Ещё».</summary>
    public sealed class MatchmakerSheet
    {
        /// <summary>Whom we marry.</summary>
        public CharacterId Subject { get; internal set; }

        /// <summary>Name of the subject.</summary>
        public string SubjectName { get; internal set; } = string.Empty;

        /// <summary>Why the subject cannot marry now (age, married, clergy), null when free.</summary>
        public string? SubjectBlockerRu { get; internal set; }

        /// <summary>Recommended (≤ 3: best alliance, best skills, best claim; consenting first).</summary>
        public List<MatchCandidate> Recommended { get; } = new List<MatchCandidate>();

        /// <summary>The rest by overall value (≤ 12).</summary>
        public List<MatchCandidate> More { get; } = new List<MatchCandidate>();
    }

    /// <summary>Builds the «Сваха» sheet (read-only).</summary>
    public static class MatchmakerView
    {
        /// <summary>Maximum entries of «Ещё».</summary>
        public const int MoreMax = 12;

        /// <summary>Candidates for <paramref name="subject"/> on behalf of <paramref name="author"/>.</summary>
        public static MatchmakerSheet Build(World world, BalanceTables? balance, CharacterId author, CharacterId subject, ViewNamer? names = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            names ??= new ViewNamer(world);
            var sheet = new MatchmakerSheet { Subject = subject, SubjectName = names.Of(subject) };
            if (!LifeRules.IsLiving(world, subject))
            {
                sheet.SubjectBlockerRu = "Не жив";
                return sheet;
            }

            ref CharacterRow s = ref world.Characters.Get(subject);
            if ((s.Flags & CharacterFlags.Clergy) != 0)
            {
                sheet.SubjectBlockerRu = "Духовное лицо не вступает в брак";
                return sheet;
            }

            if (LifeRules.IsLiving(world, s.PrimarySpouse))
            {
                sheet.SubjectBlockerRu = "Уже в браке";
                return sheet;
            }

            if (LifeRules.Age(s, world.Date) < MarriageRules.AdultAge)
            {
                sheet.SubjectBlockerRu = "Нет 16 лет";
            }

            CharacterId authorTop = WarQueries.TopLiege(world, author);
            var all = new List<MatchCandidate>();
            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (!c.IsAlive || id == subject || c.IsFemale == s.IsFemale || (c.Flags & (CharacterFlags.Clergy | CharacterFlags.Player)) != 0
                    || LifeRules.IsLiving(world, c.PrimarySpouse))
                {
                    continue;
                }

                int age = LifeRules.Age(c, world.Date);
                if (age < MarriageRules.AdultAge || age > (c.IsFemale ? 40 : 60) || LifeRules.AreCloseKin(world, id, subject)
                    || (!s.House.IsNone && c.House == s.House))
                {
                    continue;
                }

                var m = new MatchCandidate
                {
                    Id = id,
                    Name = names.Of(id),
                    Age = age,
                    Skills = c.Diplomacy + c.Martial + c.Stewardship + c.Intrigue + c.Learning,
                };
                CharacterId realm = WarQueries.TopLiege(world, MarriageRules.Decider(world, id));
                if (realm != authorTop && world.Indexes.TitlesOf(world, realm).Length > 0)
                {
                    m.AllianceRealm = realm;
                    m.AllianceCounties = PlayerControl.RealmCounties(world, realm);
                }

                FindClaim(world, id, m);
                m.Forecast = MarriageRules.Forecast(world, balance, author, subject, id);
                m.Total = (m.AllianceCounties * 3) + m.Skills + (m.ClaimTier * 15) + (m.Forecast.Accepts ? 40 : 0);
                Reasons(world, names, m);
                all.Add(m);
            }

            // Recommended: the best of each kind, consenting candidates first, ties by total then the slot.
            Pick(all, sheet, "Союз", m => m.AllianceCounties);
            Pick(all, sheet, "Навыки", m => m.Skills);
            Pick(all, sheet, "Притязание", m => m.ClaimTier);
            all.Sort((a, b) =>
            {
                int c = b.Total.CompareTo(a.Total);
                return c != 0 ? c : a.Id.Index.CompareTo(b.Id.Index);
            });
            foreach (MatchCandidate m in all)
            {
                if (sheet.More.Count >= MoreMax)
                {
                    break;
                }

                if (!sheet.Recommended.Contains(m))
                {
                    sheet.More.Add(m);
                }
            }

            return sheet;
        }

        private static void Pick(List<MatchCandidate> all, MatchmakerSheet sheet, string tag, Func<MatchCandidate, int> key)
        {
            MatchCandidate? best = null;
            foreach (MatchCandidate m in all)
            {
                if (sheet.Recommended.Contains(m) || key(m) <= 0)
                {
                    continue;
                }

                if (best == null || Better(m, best, key))
                {
                    best = m;
                }
            }

            if (best != null)
            {
                best.TagRu = tag;
                sheet.Recommended.Add(best);
            }
        }

        private static bool Better(MatchCandidate a, MatchCandidate b, Func<MatchCandidate, int> key)
        {
            if (a.Forecast.Accepts != b.Forecast.Accepts)
            {
                return a.Forecast.Accepts;
            }

            int c = key(a).CompareTo(key(b));
            if (c != 0)
            {
                return c > 0;
            }

            c = a.Total.CompareTo(b.Total);
            return c != 0 ? c > 0 : a.Id.Index < b.Id.Index;
        }

        // A title the candidate stands to inherit: first heir of a parent or of its decider holding titles.
        private static void FindClaim(World world, CharacterId id, MatchCandidate m)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            CharacterId[] holders = { c.Father, c.Mother, MarriageRules.Decider(world, id) };
            foreach (CharacterId h in holders)
            {
                if (h == id || !LifeRules.IsLiving(world, h) || world.Indexes.TitlesOf(world, h).Length == 0)
                {
                    continue;
                }

                List<CharacterId> heirs = Succession.Heirs(world, h);
                if (heirs.Count > 0 && heirs[0] == id)
                {
                    TitleId t = world.Characters.Get(h).PrimaryTitle;
                    int tier = world.Titles.Contains(t) ? (int)world.Titles.Get(t).Tier : 0;
                    if (tier > m.ClaimTier)
                    {
                        m.Claim = t;
                        m.ClaimTier = tier;
                    }
                }
            }
        }

        private static void Reasons(World world, ViewNamer names, MatchCandidate m)
        {
            if (!m.AllianceRealm.IsNone)
            {
                m.ReasonsRu.Add("Союз с " + names.Of(m.AllianceRealm) + ": " + m.AllianceCounties.ToString(CultureInfo.InvariantCulture) + " графств");
            }

            if (!m.Claim.IsNone)
            {
                m.ReasonsRu.Add("Наследует: " + names.Of(m.Claim));
            }

            m.ReasonsRu.Add("Навыки: " + m.Skills.ToString(CultureInfo.InvariantCulture));
        }
    }

    // ===================================================================== «Если я умру» and S16

    /// <summary>«Если я умру» (05 §9.5, 17 §7.1): the heir by the law, what he gets, who is displeased, what to do.</summary>
    public sealed class IfIDieSheet
    {
        /// <summary>The ruler.</summary>
        public CharacterId Ruler { get; internal set; }

        /// <summary>Who carries the player's flag next (none: «Конец рода»).</summary>
        public CharacterId Heir { get; internal set; }

        /// <summary>Name of the heir.</summary>
        public string HeirName { get; internal set; } = string.Empty;

        /// <summary>Age of the heir.</summary>
        public int HeirAge { get; internal set; }

        /// <summary>The law of the primary title in Russian.</summary>
        public string LawRu { get; internal set; } = string.Empty;

        /// <summary>The way the titles go in Russian (by the law, to the liege, …).</summary>
        public string RouteRu { get; internal set; } = string.Empty;

        /// <summary>Titles the heir receives (names).</summary>
        public List<string> HeirTitles { get; } = new List<string>();

        /// <summary>Titles that go to others (name → recipient).</summary>
        public List<KeyValuePair<string, string>> OthersTitles { get; } = new List<KeyValuePair<string, string>>();

        /// <summary>Counties the heir's realm keeps.</summary>
        public int Counties { get; internal set; }

        /// <summary>Vassals whose opinion of the heir is below zero (names).</summary>
        public List<string> Displeased { get; } = new List<string>();

        /// <summary>«Хворь»: health ≤ 3 or age ≥ 60 (the warning a year ahead of a probable death).</summary>
        public bool Ailing { get; internal set; }

        /// <summary>«Конец рода» if the ruler died now.</summary>
        public bool LineEnds { get; internal set; }

        /// <summary>1–2 suggested actions in Russian.</summary>
        public List<string> ActionsRu { get; } = new List<string>();
    }

    /// <summary>S16 «Смерть и восшествие» (17 §7.1): reign summary in 3 numbers, the new ruler and what passed.</summary>
    public sealed class AccessionSheet
    {
        /// <summary>The dead ruler.</summary>
        public CharacterId Dead { get; internal set; }

        /// <summary>Name of the dead.</summary>
        public string DeadName { get; internal set; } = string.Empty;

        /// <summary>Years of reign.</summary>
        public int Years { get; internal set; }

        /// <summary>Counties of the realm at death.</summary>
        public int Counties { get; internal set; }

        /// <summary>Prestige at death (the «Признание» of 11 §3.5 is not modelled yet; prestige stands in).</summary>
        public int Prestige { get; internal set; }

        /// <summary>The new player character (none: «Конец рода»).</summary>
        public CharacterId NewRuler { get; internal set; }

        /// <summary>Name of the new ruler.</summary>
        public string NewRulerName { get; internal set; } = string.Empty;

        /// <summary>Age of the new ruler.</summary>
        public int NewRulerAge { get; internal set; }

        /// <summary>Titles of the new ruler (names, primary first).</summary>
        public List<string> Titles { get; } = new List<string>();

        /// <summary>Treasury of the new ruler (whole gold, negative = debt).</summary>
        public int Gold { get; internal set; }

        /// <summary>Debt stage in Russian (empty when none).</summary>
        public string DebtRu { get; internal set; } = string.Empty;

        /// <summary>Wars inherited (enemy names).</summary>
        public List<string> Wars { get; } = new List<string>();

        /// <summary>Truces still binding.</summary>
        public int Truces { get; internal set; }

        /// <summary>«Конец рода».</summary>
        public bool LineEnded { get; internal set; }

        /// <summary>One «Совет» for the new reign.</summary>
        public string AdviceRu { get; internal set; } = string.Empty;
    }

    /// <summary>Succession views of the player's line (read-only).</summary>
    public static class SuccessionViews
    {
        /// <summary>«Если я умру» for <paramref name="ruler"/> (the same plan the death applies: <see cref="Succession.Preview"/>).</summary>
        public static IfIDieSheet IfIDie(World world, BalanceTables? balance, CharacterId ruler, ViewNamer? names = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            names ??= new ViewNamer(world);
            var sheet = new IfIDieSheet { Ruler = ruler };
            if (!LifeRules.IsLiving(world, ruler))
            {
                sheet.LineEnds = true;
                return sheet;
            }

            SuccessionPlan plan = Succession.Preview(world, ruler, balance?.Succession);
            CharacterId heir = PlayerControl.Successor(world, ruler, plan);
            sheet.Heir = heir;
            sheet.HeirName = names.Of(heir);
            sheet.HeirAge = LifeRules.IsLiving(world, heir) ? LifeRules.Age(world.Characters.Get(heir), world.Date) : 0;
            sheet.LineEnds = heir.IsNone;
            sheet.LawRu = LawRu(plan.Law);
            sheet.RouteRu = RouteRu(plan.Route);
            for (int i = 0; i < plan.Titles.Count; i++)
            {
                if (plan.To[i] == heir && !heir.IsNone)
                {
                    sheet.HeirTitles.Add(names.Of(plan.Titles[i]));
                }
                else
                {
                    sheet.OthersTitles.Add(new KeyValuePair<string, string>(names.Of(plan.Titles[i]), plan.To[i].IsNone ? "никому" : names.Of(plan.To[i])));
                }
            }

            sheet.Counties = PlayerControl.RealmCounties(world, ruler);
            if (!heir.IsNone)
            {
                ReadOnlySpan<CharacterId> vs = world.Indexes.VassalsOf(world, ruler);
                for (int i = 0; i < vs.Length && sheet.Displeased.Count < 5; i++)
                {
                    if (vs[i] != heir && LifeRules.IsLiving(world, vs[i]) && MarriageRules.Opinion(world, balance, vs[i], heir) < 0)
                    {
                        sheet.Displeased.Add(names.Of(vs[i]));
                    }
                }
            }

            ref CharacterRow r = ref world.Characters.Get(ruler);
            sheet.Ailing = r.Health <= Fx16.FromInt(3) || LifeRules.Age(r, world.Date) >= 60;
            if (sheet.LineEnds)
            {
                sheet.ActionsRu.Add("Женитесь и дождитесь наследника: без него род кончится");
            }
            else if (!LifeRules.IsLiving(world, world.Characters.Get(heir).PrimarySpouse) && sheet.HeirAge >= MarriageRules.AdultAge)
            {
                sheet.ActionsRu.Add("Женить наследника: брак даст союз и продолжит род");
            }

            if (sheet.OthersTitles.Count > 0)
            {
                sheet.ActionsRu.Add("Пожаловать младшим заранее: часть титулов уйдёт другим");
            }
            else if (sheet.ActionsRu.Count < 2)
            {
                sheet.ActionsRu.Add("Сменить закон наследования — пока недоступно");
            }

            return sheet;
        }

        /// <summary>S16 for the last finished reign of the player's line (null when nobody died yet).</summary>
        public static AccessionSheet? LastAccession(World world, ViewNamer? names = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            List<ReignRow> reigns = world.Events.Reigns;
            return reigns.Count == 0 ? null : Accession(world, reigns[reigns.Count - 1], names);
        }

        /// <summary>S16 for one reign record.</summary>
        public static AccessionSheet Accession(World world, ReignRow reign, ViewNamer? names = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            names ??= new ViewNamer(world);
            var s = new AccessionSheet
            {
                Dead = reign.Ruler,
                DeadName = names.Of(reign.Ruler),
                Years = reign.From.Days > 0 || reign.From.Year > 0 ? reign.To.YearsSince(reign.From) : 0,
                Counties = reign.Counties,
                Prestige = reign.Prestige,
                NewRuler = reign.Successor,
                NewRulerName = names.Of(reign.Successor),
                LineEnded = reign.Successor.IsNone,
            };
            CharacterId n = reign.Successor;
            if (!LifeRules.IsLiving(world, n))
            {
                s.AdviceRu = s.LineEnded ? "Род пресёкся. Начните заново." : string.Empty;
                return s;
            }

            s.NewRulerAge = LifeRules.Age(world.Characters.Get(n), world.Date);
            TitleId primary = world.Characters.Get(n).PrimaryTitle;
            if (!primary.IsNone)
            {
                s.Titles.Add(names.Of(primary));
            }

            ReadOnlySpan<TitleId> ts = world.Indexes.TitlesOf(world, n);
            for (int i = 0; i < ts.Length; i++)
            {
                if (ts[i] != primary)
                {
                    s.Titles.Add(names.Of(ts[i]));
                }
            }

            if (world.Rulers.Contains(n))
            {
                ref RulerRow rr = ref world.Rulers.Get(n);
                s.Gold = rr.Gold.FloorToInt();
                s.DebtRu = DebtRu(rr.DebtStage);
            }

            foreach (WarId w in world.Wars.Wars)
            {
                WarSide side = world.Wars.DirectSide(w, n);
                if (side == WarSide.None)
                {
                    continue;
                }

                WarRow row = world.Wars.Wars.Get(w);
                s.Wars.Add(names.Of(side == WarSide.Attacker ? row.Defender : row.Attacker));
            }

            foreach (Truce t in world.Wars.Truces)
            {
                if ((t.A == n || t.B == n) && t.Until > world.Date)
                {
                    s.Truces++;
                }
            }

            ref CharacterRow nr = ref world.Characters.Get(n);
            if (s.Wars.Count > 0)
            {
                s.AdviceRu = "Война перешла к вам: проверьте войско и Перевес";
            }
            else if (!LifeRules.IsLiving(world, nr.PrimarySpouse) && s.NewRulerAge >= MarriageRules.AdultAge)
            {
                s.AdviceRu = "Новый правитель холост: Сваха найдёт союз";
            }
            else if (s.Gold < 0)
            {
                s.AdviceRu = "Казна в долгу: отложите стройки";
            }
            else
            {
                s.AdviceRu = "Поставьте цель правления: Сеть бургов, Вернуть Лондон или Мир на западе";
            }

            return s;
        }

        /// <summary>Russian name of a debt stage (empty when the treasury is in order).</summary>
        public static string DebtRu(DebtStage stage)
        {
            switch (stage)
            {
                case DebtStage.Empty: return "Пустая казна";
                case DebtStage.Debt: return "Долг";
                case DebtStage.Insolvency: return "Несостоятельность";
                case DebtStage.Limit: return "Предел долга";
                default: return string.Empty;
            }
        }

        /// <summary>Russian name of a succession law.</summary>
        public static string LawRu(SuccessionLaw law)
        {
            switch (law)
            {
                case SuccessionLaw.Primogeniture: return "Старший наследник";
                case SuccessionLaw.Seniority: return "Лествица";
                case SuccessionLaw.EldestAdultOfHouse: return "Старший этелинг";
                default: return "Раздел";
            }
        }

        /// <summary>Russian name of a succession route.</summary>
        public static string RouteRu(SuccessionRoute route)
        {
            switch (route)
            {
                case SuccessionRoute.Law: return "по закону";
                case SuccessionRoute.Dynasty: return "старшему в династии";
                case SuccessionRoute.Liege: return "сеньору (выморочное)";
                case SuccessionRoute.DejureAbove: return "держателю титула выше";
                case SuccessionRoute.Election: return "избраннику вассалов";
                case SuccessionRoute.FemaleLine: return "по женской линии";
                default: return "никому (титулы пустеют)";
            }
        }
    }

    // ===================================================================== S13 «Весть»

    /// <summary>One effect of an option as a badge (S13: «значки последствий»).</summary>
    public readonly struct EffectBadge
    {
        /// <summary>Creates a badge.</summary>
        public EffectBadge(string icon, string textRu)
        {
            Icon = icon;
            TextRu = textRu;
        }

        /// <summary>Icon key: gold, prestige, piety, opinion, county, garrison, health, marriage, war, peace, army, siege, edge.</summary>
        public string Icon { get; }

        /// <summary>Text, e.g. «−40 золота».</summary>
        public string TextRu { get; }
    }

    /// <summary>S13 «Весть»: an open instance with its text and the badges of every option.</summary>
    public sealed class EventCard
    {
        /// <summary>Instance number (argument of command 48).</summary>
        public int Instance { get; internal set; }

        /// <summary>Content ID.</summary>
        public string EventId { get; internal set; } = string.Empty;

        /// <summary>Historical node.</summary>
        public bool Historical { get; internal set; }

        /// <summary>Title.</summary>
        public string TitleRu { get; internal set; } = string.Empty;

        /// <summary>Text.</summary>
        public string TextRu { get; internal set; } = string.Empty;

        /// <summary>Days left to answer.</summary>
        public int DaysLeft { get; internal set; }

        /// <summary>Index of the option applied on expiry.</summary>
        public int DefaultOption { get; internal set; }

        /// <summary>Options: label, hint, badges.</summary>
        public List<EventCardOption> Options { get; } = new List<EventCardOption>();

        /// <summary>Sources of a historical node («src locus»).</summary>
        public List<string> Sources { get; } = new List<string>();
    }

    /// <summary>One option of an <see cref="EventCard"/>.</summary>
    public sealed class EventCardOption
    {
        /// <summary>Label.</summary>
        public string LabelRu { get; internal set; } = string.Empty;

        /// <summary>Hint.</summary>
        public string? HintRu { get; internal set; }

        /// <summary>Badges.</summary>
        public List<EffectBadge> Badges { get; } = new List<EffectBadge>();
    }

    /// <summary>S13 cards of the open «Вести» of a character.</summary>
    public static class EventViews
    {
        /// <summary>Open «Вести» of <paramref name="owner"/> in firing order.</summary>
        public static List<EventCard> Open(World world, CharacterId owner, ViewNamer? names = null)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            names ??= new ViewNamer(world);
            var list = new List<EventCard>();
            foreach (EventInstance inst in world.Events.Active)
            {
                if (inst.Owner != owner)
                {
                    continue;
                }

                EventDef? d = world.EventCatalog.Find(inst.Def);
                if (d == null)
                {
                    continue;
                }

                var card = new EventCard
                {
                    Instance = inst.Id,
                    EventId = d.Id,
                    Historical = d.Historical,
                    TitleRu = d.TitleRu,
                    TextRu = d.TextRu,
                    DaysLeft = Math.Max(0, inst.Expires - world.Date),
                    DefaultOption = d.DefaultOption,
                };
                card.Sources.AddRange(d.Sources);
                foreach (EventOptionDef o in d.Options)
                {
                    var co = new EventCardOption { LabelRu = o.LabelRu, HintRu = o.HintRu };
                    foreach (EventTermDef t in o.Effects)
                    {
                        co.Badges.Add(Badge(world, names, inst, t));
                    }

                    card.Options.Add(co);
                }

                list.Add(card);
            }

            return list;
        }

        /// <summary>The badge of one effect.</summary>
        public static EffectBadge Badge(World world, ViewNamer names, in EventInstance inst, EventTermDef t)
        {
            if (world is null || names is null || t is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            string n = Signed(t.A);
            switch (t.Kind)
            {
                case "gold": return new EffectBadge("gold", n + " золота");
                case "prestige": return new EffectBadge("prestige", n + " престижа");
                case "piety": return new EffectBadge("piety", n + " благочестия");
                case "opinion":
                {
                    CharacterId of = t.Character != 0 ? EventEngine.ByKey(world, t.Character) : inst.Other;
                    return new EffectBadge("opinion", n + " расположения: " + (of.IsNone ? "противник" : names.Of(of)) + " (" + YearsRu(t.B) + ")");
                }

                case "county_modifier":
                {
                    CountyId c = EventEngine.CountyOf(world, t, inst);
                    string where = world.Counties.Contains(c) ? names.Of(world.Counties.Get(c).Title) : "графство";
                    string what = t.Choice == "control" ? " Контроля/мес" : " Обжитости/мес (десятые)";
                    return new EffectBadge("county", n + what + ", " + where + ", " + t.B.ToString(CultureInfo.InvariantCulture) + " мес.");
                }

                case "garrison": return new EffectBadge("garrison", n + " гарнизона");
                case "health": return new EffectBadge("health", n + " здоровья");
                case "marry": return new EffectBadge("marriage", "Брак: " + names.Of(EventEngine.ByKey(world, t.Character)) + " и " + names.Of(EventEngine.ByKey(world, t.Character2)));
                case "join_war":
                {
                    // The badge promises a war only while there is one to join (the same check as the effect).
                    CharacterId ally = EventEngine.ByKey(world, t.Character);
                    return EventEngine.JoinableWar(world, inst.Owner, ally).IsNone
                        ? new EffectBadge("peace", "Война уже кончилась: вступать не во что")
                        : new EffectBadge("war", "Вы вступаете в войну. Союзник: " + names.Of(ally));
                }

                case "start_war": return new EffectBadge("war", "Объявить войну");
                case "peace": return new EffectBadge("peace", t.Choice == "concede" ? "Мир с уступкой" : "Белый мир");
                case "battle_edge": return new EffectBadge("edge", "Перевес в битве " + n + " (" + t.B.ToString(CultureInfo.InvariantCulture) + " дн.)");
                case "command":
                    switch (t.Choice)
                    {
                        case "raise_army": return new EffectBadge("army", "Созвать знамёна");
                        case "disband_army": return new EffectBadge("army", "Распустить войско");
                        case "siege_assault": return new EffectBadge("siege", "Штурм");
                        case "siege_wait": return new EffectBadge("siege", "Ждать сдачи");
                        case "siege_bribe": return new EffectBadge("siege", "Подкуп коменданта");
                        default: return new EffectBadge("gold", "Заплатить откуп");
                    }

                default: return new EffectBadge("other", t.Kind);
            }
        }

        private static string YearsRu(int n)
        {
            int a = Math.Abs(n) % 100, b = a % 10;
            return n.ToString(CultureInfo.InvariantCulture) + (a > 10 && a < 20 ? " лет" : b == 1 ? " год" : b >= 2 && b <= 4 ? " года" : " лет");
        }

        private static string Signed(int v) => (v > 0 ? "+" : v < 0 ? "−" : string.Empty) + Math.Abs(v).ToString(CultureInfo.InvariantCulture);
    }
}
