using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Play
{
    /// <summary>
    /// The menus of the realm (spec 20 §2–4, wave M1): <c>realm_works</c> «Стройки», <c>domain</c> «Владения», <c>vassals</c>
    /// «Вассалы» and the forecast <c>tax_level_quote</c>. Pure reads outside the world hash. Every amount of money comes from one
    /// book (<see cref="Books"/>) and is rounded once (<see cref="MoneyOf"/>), so the Treasury, the HUD and the three menus agree.
    /// </summary>
    public sealed partial class Session
    {
        private const string CornwallKey = "cty.cornwall";

        private static readonly VassalContract[] Contracts = { VassalContract.Balance, VassalContract.Treasury, VassalContract.Banners };

        private EconomySystem? _previewEconomy;
        private int _previewDay = -1;

        // ------------------------------------------------------------------ books: one source of the monthly money

        /// <summary>
        /// The book of the realm: the ledgers of the last pulse while they still describe the player's realm, else a preview of the
        /// coming month on today's world (before the first pulse, after a succession, a grant or a new contract). Cached per day.
        /// </summary>
        private EconomySystem Books(out bool preview)
        {
            preview = !LedgerIsCurrent();
            if (!preview)
            {
                return Sim.Economy;
            }

            if (_previewDay != World.Date.Days)
            {
                _previewEconomy ??= new EconomySystem(Balance);
                _previewEconomy.Preview(World, World.Date);
                _previewDay = World.Date.Days;
            }

            return _previewEconomy!;
        }

        private bool LedgerIsCurrent()
        {
            World w = World;
            if (!Sim.Economy.TryGetLedger(Player, out RealmLedger l) || !w.Characters.Contains(Player) || !w.Rulers.Contains(Player))
            {
                return false;
            }

            RulerRow r = w.Rulers.Get(Player);
            if (r.TaxLevelChanged && r.TaxLevelChangedOn.Year == w.Date.Year && r.TaxLevelChangedOn.Month == w.Date.Month)
            {
                return false;
            }

            if (l.DomainCounties != CountiesHeld(Player, CountyTenure.Direct) || l.AbstractCounties != CountiesHeld(Player, CountyTenure.Abstract) || l.Tier != w.TopTier(Player))
            {
                return false;
            }

            Fx paid = Fx.Zero;
            foreach (CharacterId v in w.Indexes.VassalsOf(w, Player))
            {
                if (Sim.Economy.TryGetLedger(v, out RealmLedger vl))
                {
                    // His opinion crossed a threshold of 20 §4.3 since the first of the month: the next payment is another one.
                    if (vl.Gross > Fx.Zero && vl.TaxMultiplier != VassalContracts.TaxMultiplier(w, Balance, v, Player))
                    {
                        return false;
                    }

                    paid += vl.PaidToLiege;
                }
            }

            return paid == l.VassalIncome - l.AbstractIncome;
        }

        /// <summary>Counties whose title <paramref name="who"/> holds in the given tenure (05 §10.1).</summary>
        internal int CountiesHeld(CharacterId who, CountyTenure tenure)
        {
            World w = World;
            int n = 0;
            foreach (CountyId c in w.Counties)
            {
                n += WarQueries.CountyHolder(w, c) == who && w.Counties.Get(c).Tenure == tenure ? 1 : 0;
            }

            return n;
        }

        /// <summary>Counties of the player's own domain, in slot order.</summary>
        internal List<CountyId> OwnDomain() => RealmCountiesBy("direct");

        private List<CountyId> RealmCountiesBy(string tenure)
        {
            var list = new List<CountyId>();
            foreach (CountyId c in World.Counties)
            {
                if (string.Equals(Sheets.TenureOf(World, Player, c), tenure, StringComparison.Ordinal))
                {
                    list.Add(c);
                }
            }

            return list;
        }

        /// <summary>
        /// The balance of the coming month without one-off gold: the number of the HUD, the Treasury and «Стройки». The book knows the
        /// works of its own day only, so the payments are counted from the works of today: an order shows at once, a finished or
        /// cancelled work costs nothing.
        /// </summary>
        private Fx MonthlyNet(EconomySystem books, Fx fallback)
        {
            if (!books.TryGetLedger(Player, out RealmLedger l))
            {
                return fallback;
            }

            Fx works = Fx.Zero;
            foreach (BuildProject p in World.Works.Projects)
            {
                works += Construction.PayerOf(World, p) == Player && !IsHindered(p.Stall) ? p.Monthly : Fx.Zero;
            }

            return l.NetWithWar - l.War.Construction + l.ConstructionSpend - works;
        }

        /// <summary>Adds to a quote what the monthly payment does to the balance and when the treasury would be empty.</summary>
        private BuildQuoteView WithIncome(BuildQuoteView q)
        {
            World w = World;
            if (q.Months <= 0 || !w.Rulers.Contains(Player) || !Fx.TryParse(q.Monthly, out Fx monthly))
            {
                return q;
            }

            RulerRow r = w.Rulers.Get(Player);
            Fx before = MonthlyNet(Books(out _), r.LastBalance);
            Fx after = before - monthly;
            q.NetBefore = before.ToString(2);
            q.NetAfter = after.ToString(2);
            Fx left = r.Gold - Fx.FromInt(q.Deposit);
            if (after < Fx.Zero && left + (after * q.Months) < Fx.Zero)
            {
                // Month n is paid while the purse and the income of the month cover it (16 §1.6.1).
                int paid = left > Fx.Zero ? (left / -after).FloorToInt() : 0;
                GameDate stop = Construction.FirstOfMonthAfter(w.Date, paid + 1);
                q.BrokeOn = stop.ToString();
                q.BrokeOnRu = Ru.Date(stop);
            }

            return q;
        }

        /// <summary>The three sources of income in hundredths of gold; their sum is the rounded gross.</summary>
        private struct RealmMoney
        {
            public long Domain;
            public long Vassals;
            public long Abstract;

            public readonly long Gross => Domain + Vassals + Abstract;
        }

        private static RealmMoney MoneyOf(in RealmLedger l)
        {
            long[] c = SplitCents(new[] { l.DomainIncome, l.VassalIncome - l.AbstractIncome, l.AbstractIncome }, Cents(l.Gross));
            return new RealmMoney { Domain = c[0], Vassals = c[1], Abstract = c[2] };
        }

        private static long Cents(Fx v) => (v * 100).RoundToInt();

        private static Fx OfCents(long c) => Fx.FromRatio(c, 100);

        /// <summary>
        /// Rounds <paramref name="parts"/> to hundredths so that they add up to exactly <paramref name="total"/>: every part is rounded
        /// down and the cents left over go to the largest remainders (ties to the earlier part).
        /// </summary>
        private static long[] SplitCents(IReadOnlyList<Fx> parts, long total)
        {
            var cents = new long[parts.Count];
            var frac = new Fx[parts.Count];
            long left = total;
            for (int i = 0; i < parts.Count; i++)
            {
                Fx x = parts[i] * 100;
                cents[i] = x.FloorToInt();
                frac[i] = x - Fx.FromInt(cents[i]);
                left -= cents[i];
            }

            for (int pass = 0; left > 0 && pass < parts.Count; pass++)
            {
                int best = -1;
                for (int i = 0; i < parts.Count; i++)
                {
                    if (parts[i] != Fx.Zero && frac[i] >= Fx.Zero && (best < 0 || frac[i] > frac[best]))
                    {
                        best = i;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                cents[best]++;
                frac[best] = Fx.MinusOne;
                left--;
            }

            return cents;
        }

        private static int Pct(Fx part, Fx whole) => whole > Fx.Zero ? (part * 100 / whole).RoundToInt() : 0;

        // ------------------------------------------------------------------ names

        /// <summary>«король Уэссекса», «элдормен Уилтшира», «правитель Корнуолла»: the rank with the land it goes with; null without a title.</summary>
        private string? TitleRu(CharacterId c)
        {
            World w = World;
            if (!w.Characters.Contains(c))
            {
                return null;
            }

            CharacterRow r = w.Characters.Get(c);
            return !r.PrimaryTitle.IsNone && w.Titles.Contains(r.PrimaryTitle) ? TitleRu(c, r.PrimaryTitle) : null;
        }

        private string TitleRu(CharacterId holder, TitleId title)
        {
            World w = World;
            CharacterRow r = w.Characters.Get(holder);
            bool female = (r.Flags & CharacterFlags.Female) != 0;
            TitleTier tier = w.Titles.Get(title).Tier;
            string culture = r.Culture >= 1 && r.Culture <= MK.Content.Validation.ReferenceData.Cultures.Count ? MK.Content.Validation.ReferenceData.Cultures[r.Culture - 1] : string.Empty;
            bool english = culture == "anglo_saxon" || culture == "anglo_danish";

            // The ealdorman of a shire (ASC s.a. 860) becomes an earl under Cnut (from 1016). He is a king's man:
            // whoever holds land with no king over him is «правитель».
            bool sworn = WarQueries.TopLiege(w, holder) != holder;
            string rank = tier >= TitleTier.Kingdom ? (female ? "королева" : "король")
                : female ? "госпожа"
                : english && sworn ? (w.Date.Year < 1016 ? "элдормен" : "эрл")
                : "правитель";
            // A Welsh king is named by his kingdom, «Гвент», and not by the later county in brackets.
            string name = TitleName(title);
            int cut = name.IndexOf(" (", StringComparison.Ordinal);
            string land = culture == "welsh" && cut > 0 ? name.Substring(0, cut) : LandName(name);
            string? of = Genitive(land);
            return of != null ? rank + " " + of : rank + " · " + land;
        }

        // «Уилтон (Уилтшир)» → «Уилтшир»: a county goes by its chief town, its ruler by the shire.
        private static string LandName(string name)
        {
            int a = name.IndexOf(" (", StringComparison.Ordinal);
            int b = name.IndexOf(')');
            string inner = a > 0 && b > a + 2 ? name.Substring(a + 2, b - a - 2) : string.Empty;
            return inner.Length > 0 && !inner.StartsWith("и ", StringComparison.Ordinal) ? inner : name;
        }

        // Only the forms that are safe to build; null for the rest, and the caller names the land in the nominative.
        private static string? Genitive(string land)
        {
            // Irish names do not decline («Муму» is Munster); the Picts give the king his people, not a land.
            switch (land)
            {
                case "Муму": return "Мунстера (Муму)";
                case "Миде": return "Миде";
                case "Эриу": return "Эриу";
                case "Алт-Клут": return "Алт-Клута";
                case "Королевство пиктов": return "пиктов";
            }

            // «Восточная Англия» → «Восточной Англии», «Восточный Мит» → «Восточного Мита».
            int gap = land.IndexOf(' ');
            if (gap > 2 && land.IndexOf(' ', gap + 1) < 0)
            {
                string adj = land.Substring(0, gap), stem = adj.Substring(0, adj.Length - 2);
                string? noun = Genitive(land.Substring(gap + 1));
                return noun == null ? null
                    : adj.EndsWith("ная", StringComparison.Ordinal) ? stem + "ой " + noun
                    : adj.EndsWith("ный", StringComparison.Ordinal) ? stem + "ого " + noun
                    : null;
            }

            if (land.Length < 3 || land.IndexOf(' ') >= 0 || land.IndexOf('-') >= 0 || land.IndexOf(',') >= 0)
            {
                return null;
            }

            char last = land[land.Length - 1];
            if (land.EndsWith("ия", StringComparison.Ordinal))
            {
                return land.Substring(0, land.Length - 1) + "и";
            }

            return "бвгджзклмнпрстфхцчшщ".IndexOf(last) >= 0 ? land + "а" : null;
        }

        private string HoldingRu(HoldingId h)
        {
            if (!World.Holdings.Contains(h))
            {
                return "—";
            }

            HoldingRow row = World.Holdings.Get(h);
            string? name = World.Sites.Get(row.Site)?.NameRu;
            return string.IsNullOrEmpty(name) ? HoldingName(row.Kind) : name!;
        }

        private static string Num1(Fx v, int decimals) => v.ToString(decimals).Replace('.', ',');

        // «0,60», «1,10»: a multiplier always shows its two decimals.
        private static string Times(Fx v)
        {
            int pct = (v * 100).RoundToInt();
            return (pct / 100) + "," + (pct % 100).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Signed(Fx v, int decimals)
        {
            string t = Num1(Fx.Abs(v), decimals);
            return (v < Fx.Zero ? "−" : v > Fx.Zero ? "+" : string.Empty) + t;
        }

        // Less than one gold keeps two decimals, or the sum would contradict its parts (20 §1.7).
        private static string SmallGold(Fx v) => Signed(v, Fx.Abs(v) < Fx.One ? 2 : 1);

        private static JsonOut PropOrNull(JsonOut o, string name, GameDate? d)
            => o.Prop(name, d?.ToString()).Prop(name + "Ru", d.HasValue ? Ru.Date(d.Value) : null);

        // Numbers of the view models are strings with a decimal point; an empty one is «no value».
        private static JsonOut PropNumber(JsonOut o, string name, string value) => value.Length > 0 ? o.Key(name).Raw(value) : o.Key(name).Null();

        private static void Badge(JsonOut o, int count, bool dot) => o.Key("badge").Obj().Prop("count", count).Prop("dot", dot).End();

        private bool NoRuler(JsonOut o)
        {
            if (World.Characters.Contains(Player) && World.Rulers.Contains(Player))
            {
                return false;
            }

            o.Obj().Prop("error", "no ruler").End();
            return true;
        }

        // ------------------------------------------------------------------ S26 «Стройки» (20 §2)

        private void QRealmWorks(JsonOut o)
        {
            if (NoRuler(o))
            {
                return;
            }

            World w = World;
            RulerRow r = w.Rulers.Get(Player);
            int active = Construction.ActiveProjects(w, Player);
            int max = Construction.QueueSize(Balance);
            CountyId capital = RealmSetup.CapitalOf(w, Player);
            List<CountyId> own = OwnDomain();
            o.Obj().Key("queue").Obj().Prop("active", active).Prop("max", max).End();
            o.Prop("gold", r.Gold, 1).Prop("monthlyNet", MonthlyNet(Books(out _), r.LastBalance), 2);
            o.Key("autoBuild").Obj().Prop("realm", r.AutoBuild).Key("counties").Arr();
            foreach (CountyId c in own)
            {
                o.Obj().Prop("county", CountyKey(c)).Prop("on", w.Counties.Get(c).AutoBuild).End();
            }

            o.End().End();

            int stalled = 0;
            o.Key("projects").Arr();
            foreach (BuildProject p in w.Works.Projects)
            {
                if (Construction.PayerOf(w, p) == Player)
                {
                    stalled += IsHindered(p.Stall) ? 1 : 0;
                    WriteProject(o, p);
                }
            }

            o.End();
            WritePlan(o);
            o.Prop("planSize", Balance.Works.PlanSize);

            bool canStart = false;
            o.Key("best");
            if (Sheets.BestInvestment(w, Balance, Player, out HoldingId best, out int line))
            {
                BuildQuoteView q = WithIncome(Forecasts.BuildQuote(w, Balance, Player, best, line));
                canStart = q.Allowed && active < max;
                o.Obj().Prop("holding", H(best.Packed)).Prop("holdingRu", HoldingRu(best)).Prop("county", CountyKey(w.Holdings.Get(best).County))
                    .Prop("countyRu", ShortName(CountyName(w.Holdings.Get(best).County))).Key("quote");
                WriteDto(o, q);
                o.End();
            }
            else
            {
                o.Null();
            }

            o.Key("counties").Arr();
            foreach (string tenure in new[] { "direct", "abstract", "vassal" })
            {
                foreach (CountyId c in RealmCountiesBy(tenure))
                {
                    WriteWorksCounty(o, c, tenure, c == capital);
                }
            }

            o.End();
            o.Key("vassalProjects").Arr();
            foreach (BuildProject p in w.Works.Projects)
            {
                CharacterId payer = Construction.PayerOf(w, p);
                if (!payer.IsNone && payer != Player && InMyRealm(payer))
                {
                    o.Obj().Prop("payer", H(payer.Packed)).Prop("payerRu", Name(payer)).Prop("county", CountyKey(p.County)).Prop("countyRu", ShortName(CountyName(p.County)))
                        .Prop("holdingRu", ProjectHoldingRu(p)).Prop("nameRu", ProjectNameRu(p)).Prop("done", p.MonthsTotal - p.MonthsLeft).Prop("total", (int)p.MonthsTotal).End();
                }
            }

            o.End();
            Badge(o, stalled, canStart);
            o.End();
        }

        // «waiting» is the ordinary state of a new project until the 1st of the month, not a trouble.
        private static bool IsHindered(StallReason s) => s != StallReason.None && s != StallReason.Waiting;

        private string ProjectNameRu(in BuildProject p) => p.Kind == ProjectKind.Found ? "Основание: " + SiteRu(p.Site, p.FoundKind) : Forecasts.LevelName(Balance, p.Line, p.Level);

        private string ProjectHoldingRu(in BuildProject p) => p.Kind == ProjectKind.Found ? SiteRu(p.Site, p.FoundKind) : HoldingRu(p.Holding);

        private string SiteRu(int site, HoldingKind kind)
        {
            string? name = World.Sites.Get(site)?.NameRu;
            return string.IsNullOrEmpty(name) ? HoldingName(kind) : name!;
        }

        private void WriteProject(JsonOut o, in BuildProject p)
        {
            World w = World;
            bool found = p.Kind == ProjectKind.Found;
            string? stallRu = null;
            switch (p.Stall)
            {
                case StallReason.Gold: stallRu = "в казне пусто"; break;
                case StallReason.Raid: stallRu = "край разорён набегом"; break;
                case StallReason.Siege: stallRu = "в графстве враг"; break;
                case StallReason.Debt: stallRu = "казна в долгах"; break;
                case StallReason.Waiting: stallRu = "работы начнутся " + Ru.Date(Construction.FirstOfMonthAfter(w.Date, 1)); break;
            }

            // The cancel order names a founding by its site number (Construction.ProjectIdOf).
            o.Obj().Prop("id", p.Id).Prop("kind", found ? "found" : "build").Prop("holding", found ? null : H(p.Holding.Packed)).Prop("holdingRu", ProjectHoldingRu(p))
                .Prop("county", CountyKey(p.County)).Prop("countyRu", ShortName(CountyName(p.County)))
                .Prop("line", found ? p.Site : p.Line).Prop("level", (int)p.Level).Prop("nameRu", ProjectNameRu(p))
                .Prop("done", p.MonthsTotal - p.MonthsLeft).Prop("total", (int)p.MonthsTotal).Prop("monthly", p.Monthly, 2)
                .Prop("stall", Sheets.Stall(p.Stall)).Prop("stallRu", stallRu);

            // A project that stands has no honest date.
            PropOrNull(o, "readyOn", IsHindered(p.Stall) ? (GameDate?)null : Construction.FirstOfMonthAfter(w.Date, Math.Max(1, (int)p.MonthsLeft)));
            o.Prop("paid", p.Paid, 2).Prop("refund", Construction.RefundOf(Balance, p)).End();
        }

        private void WritePlan(JsonOut o)
        {
            World w = World;
            o.Key("plan").Arr();
            int index = 0;
            bool started = false;
            foreach (PlanEntry e in w.Works.Plans)
            {
                if (e.Ruler != Player)
                {
                    continue;
                }

                BuildQuoteView q = Forecasts.BuildQuote(w, Balance, Player, e.Holding, e.Line);
                BuildRefusal why = Construction.CheckBuild(w, Balance, Player, e.Holding, e.Line, out _);
                string wait;
                switch (why)
                {
                    case BuildRefusal.None:
                        // WorksSystem starts one project of a ruler a month.
                        wait = started ? "начнётся следом: за месяц — одна новая стройка" : "начнётся " + Ru.Date(Construction.FirstOfMonthAfter(w.Date, 1));
                        started = true;
                        break;
                    case BuildRefusal.NoGold: wait = "ждёт денег"; break;
                    case BuildRefusal.QueueFull: wait = "ждёт свободного места"; break;
                    case BuildRefusal.AlreadyBuilding: wait = "ждёт конца стройки в этом поселении"; break;
                    case BuildRefusal.EnemyInCounty: wait = "ждёт, пока уйдёт враг"; break;
                    default: wait = "уйдёт из плана: " + LowerFirst(q.RefusalRu.Length > 0 ? q.RefusalRu : "здесь больше не строят"); break;
                }

                CountyId c = w.Holdings.Contains(e.Holding) ? w.Holdings.Get(e.Holding).County : CountyId.None;
                o.Obj().Prop("index", index++).Prop("holding", H(e.Holding.Packed)).Prop("holdingRu", HoldingRu(e.Holding)).Prop("county", c.IsNone ? null : CountyKey(c))
                    .Prop("countyRu", c.IsNone ? null : ShortName(CountyName(c))).Prop("line", (int)e.Line).Prop("nameRu", q.NameRu).Prop("price", q.Price).Prop("deposit", q.Deposit).Prop("waitRu", wait).End();
            }

            o.End();
        }

        private static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

        private void WriteWorksCounty(JsonOut o, CountyId c, string tenure, bool capital)
        {
            World w = World;
            CountyRow row = w.Counties.Get(c);
            o.Obj().Prop("county", CountyKey(c)).Prop("nameRu", ShortName(CountyName(c))).Prop("tenure", tenure).Prop("capital", capital);
            bool own = tenure == "direct";
            o.Key("holdings").Arr();
            for (int s = 0; own && s < CountyRow.HoldingSlots; s++)
            {
                HoldingId h = row.GetHolding(s);
                if (w.Holdings.Contains(h) && w.Holdings.Get(h).Kind != HoldingKind.Empty)
                {
                    WriteWorksHolding(o, h);
                }
            }

            o.End();
            o.Key("freeSites").Arr();
            IReadOnlyList<SiteDef> sites = w.Sites.Sites;
            for (int i = 0; own && i < sites.Count; i++)
            {
                SiteDef site = sites[i];
                if (site.County != c || site.GreatWork || Construction.SiteTaken(w, c, i + 1))
                {
                    continue;
                }

                BuildQuoteView q = Forecasts.FoundQuote(w, Balance, Player, i + 1);
                o.Obj().Prop("site", i + 1).Prop("place", site.Place).Prop("nameRu", SiteRu(i + 1, site.Kind)).Prop("type", site.Kind.ToString()).Prop("typeRu", HoldingName(site.Kind))
                    .Prop("price", q.Price).Prop("deposit", q.Deposit).Prop("months", q.Months).Prop("allowed", q.Allowed).Prop("reasonRu", q.Allowed ? null : q.RefusalRu).End();
            }

            o.End();
            CharacterId holder = WarQueries.CountyHolder(w, c);
            bool female = w.Characters.Contains(holder) && (w.Characters.Get(holder).Flags & CharacterFlags.Female) != 0;
            o.Prop("lockedRu", own ? null : tenure == "abstract" ? "под элдорменом — строить нельзя, пока не в уделе" : VassalContracts.IsFree(w, holder) ? "вольный вассал " + Name(holder) + " — на его земле вы не строите" : "у вассала " + Name(holder) + " — строит " + (female ? "она сама" : "он сам")).End();
        }

        private void WriteWorksHolding(JsonOut o, HoldingId h)
        {
            HoldingRow row = World.Holdings.Get(h);
            HoldingView v = Sheets.Holding(World, Balance, Player, h);
            o.Obj().Prop("id", H(h.Packed)).Prop("nameRu", HoldingRu(h)).Prop("kind", row.Kind.ToString()).Prop("kindRu", HoldingName(row.Kind));
            o.Key("slots").Arr();
            foreach (SlotView s in v.Slots)
            {
                if (s.Line < 0)
                {
                    o.Null();
                }
                else
                {
                    o.Obj().Prop("line", s.Line).Prop("level", s.Level).Prop("building", s.MonthsTotal > 0).End();
                }
            }

            o.End();
            int allowed = 0;
            BuildQuoteView? best = null;
            foreach (BuildQuoteView q in v.Options)
            {
                if (!q.Allowed)
                {
                    continue;
                }

                allowed++;
                if (best == null || PaybackKey(q) < PaybackKey(best))
                {
                    best = q;
                }
            }

            o.Prop("optionsAllowed", allowed).Key("best");
            if (best == null)
            {
                o.Null();
            }
            else
            {
                o.Obj().Prop("line", best.Line).Prop("nameRu", best.NameRu).Prop("price", best.Price);
                PropNumber(o, "paybackYears", best.PaybackYears).End();
            }

            o.End();
        }

        // Buildings without an income of their own go last.
        private static Fx PaybackKey(BuildQuoteView q) => q.PaybackYears.Length > 0 && Fx.TryParse(q.PaybackYears, out Fx y) ? y : Fx.MaxValue;

        // ------------------------------------------------------------------ S27 «Владения» (20 §3)

        private void QDomain(JsonOut o)
        {
            if (NoRuler(o))
            {
                return;
            }

            World w = World;
            EconomyConstants e = Balance.Economy;
            CharacterRow me = w.Characters.Get(Player);
            EconomySystem books = Books(out bool preview);
            books.TryGetLedger(Player, out RealmLedger l);
            RealmMoney money = MoneyOf(l);

            o.Obj().Key("titlesRu").Arr();
            WriteTitlesRu(o);
            o.End();
            o.Prop("counties", WarDiplomacy.RealmCounties(w, Player)).Prop("preview", preview);

            DomainLimitNow(out int used, out int max, out Fx mult);
            TitleTier tier = w.TopTier(Player);
            string formula = Ru.Int(e.DomainLimitBase) + " + " + Ru.Int(me.Stewardship / e.DomainLimitStewardshipDivisor) + " за ваше умение «Хозяйство» (" + Ru.Int(me.Stewardship)
                + ": по одному за каждые " + Ru.Int(e.DomainLimitStewardshipDivisor) + ")";
            int rank = e.DomainLimitRankBonus[(int)tier];
            if (rank != 0)
            {
                formula += (rank > 0 ? " + " : " − ") + Ru.Int(Math.Abs(rank)) + " за титул " + (tier == TitleTier.Empire ? "императора" : tier == TitleTier.Kingdom ? "короля" : tier == TitleTier.Duchy ? "владетеля края" : "владетеля шира");
            }

            formula += " = " + Ru.Int(max) + ". Больше " + Ru.Int(e.DomainLimitAbsoluteMax) + " не бывает";
            o.Key("limit").Obj().Prop("used", used).Prop("max", max).Prop("abs", e.DomainLimitAbsoluteMax).Prop("multiplier", mult, 2)
                .Prop("nextMultiplier", EconomyMath.DomainLimitMultiplier(e, used + 1, max), 2).Prop("overLimit", used > max).Prop("stewardship", (int)me.Stewardship)
                .Prop("formulaRu", formula)
                .Prop("penaltyRu", "сверх предела −" + Ru.Int((e.DomainPenaltyPerExcess * 100).RoundToInt()) + " % дохода удела за каждое графство, не ниже ×" + Num1(e.DomainPenaltyFloor, 2)).End();

            CountyId capital = RealmSetup.CapitalOf(w, Player);
            var rows = new List<CountyIncomeRow>();
            books.CountiesOf(Player, rows);
            int sharePct = ShareRatePct(w.Rulers.Get(Player));
            o.Key("direct").Obj().Prop("income", OfCents(money.Domain), 2).Key("counties").Arr();
            WriteCountyRows(o, rows, false, money.Domain, capital);
            o.End().End();
            o.Key("abstract").Obj().Prop("income", OfCents(money.Abstract), 2).Prop("sharePct", sharePct).Key("counties").Arr();
            WriteCountyRows(o, rows, true, money.Abstract, capital);
            o.End().End();

            o.Key("vassals").Arr();
            List<VassalBook> vassals = VassalBooks(books, money.Vassals);
            foreach (VassalBook v in vassals)
            {
                o.Obj().Prop("id", H(v.Id.Packed)).Prop("nameRu", Name(v.Id)).Prop("titleRu", TitleRu(v.Id)).Prop("paid", OfCents(v.Paid), 2).Prop("sharePct", v.SharePct);
                o.Key("counties").Arr();
                foreach (CountyId c in CountiesUnder(v.Id))
                {
                    books.CountiesOf(WarQueries.CountyHolder(w, c), rows);
                    Fx raw = Fx.Zero;
                    foreach (CountyIncomeRow row in rows)
                    {
                        raw += row.County == c ? row.Raw : Fx.Zero;
                    }

                    o.Obj().Prop("id", CountyKey(c)).Prop("nameRu", LandName(CountyName(c))).Prop("dev", (int)w.Counties.Get(c).Development).Prop("raw", raw, 2).End();
                }

                o.End().End();
            }

            o.End();
            WriteGrants(o, AdultsOfRealm());
            Badge(o, mult < Fx.One ? 1 : 0, false);
            o.End();
        }

        /// <summary>The domain against its limit on today's world (05 §10.3): the one source of «в уделе N из M».</summary>
        private void DomainLimitNow(out int used, out int max, out Fx multiplier)
        {
            World w = World;
            used = CountiesHeld(Player, CountyTenure.Direct);
            max = EconomyMath.DomainLimit(Balance.Economy, w.Characters.Get(Player).Stewardship, w.TopTier(Player));
            multiplier = EconomyMath.DomainLimitMultiplier(Balance.Economy, used, max);
        }

        // Titles above a county; a ruler of counties only shows the primary title.
        private void WriteTitlesRu(JsonOut o)
        {
            World w = World;
            bool any = false;
            foreach (TitleId t in w.Indexes.TitlesOf(w, Player))
            {
                if (w.Titles.Get(t).Tier > TitleTier.County)
                {
                    o.Str(TitleRu(Player, t));
                    any = true;
                }
            }

            if (!any && TitleRu(Player) is string own)
            {
                o.Str(own);
            }
        }

        private int ShareRatePct(in RulerRow r) => (Balance.Government(r.Government).VassalTax[(int)r.TaxLevel] * 100).RoundToInt();

        private void WriteCountyRows(JsonOut o, List<CountyIncomeRow> rows, bool isAbstract, long total, CountyId capital)
        {
            World w = World;
            var mine = new List<CountyIncomeRow>();
            var takes = new List<Fx>();
            foreach (CountyIncomeRow r in rows)
            {
                if ((r.Kind == CountyIncomeKind.Abstract) == isAbstract)
                {
                    mine.Add(r);
                    takes.Add(r.Take);
                }
            }

            long[] cents = SplitCents(takes, total);
            CouncilSeat treasurer = w.Rulers.Get(Player).Treasurer;
            for (int i = 0; i < mine.Count; i++)
            {
                CountyId c = mine[i].County;
                CountyRow row = w.Counties.Get(c);
                int free = 0;
                IReadOnlyList<SiteDef> sites = w.Sites.Sites;
                for (int s = 0; s < sites.Count; s++)
                {
                    free += sites[s].County == c && !sites[s].GreatWork && !Construction.SiteTaken(w, c, s + 1) ? 1 : 0;
                }

                int building = 0;
                foreach (BuildProject p in w.Works.Projects)
                {
                    building += p.County == c ? 1 : 0;
                }

                o.Obj().Prop("id", CountyKey(c)).Prop("nameRu", ShortName(CountyName(c))).Prop("tenure", isAbstract ? "abstract" : "direct").Prop("capital", c == capital)
                    .Prop("dev", (int)row.Development).Prop("devLimit", DevelopmentGrowthSystem.Limit(Balance, row, w.Date.Year)).Prop("devPerYear", DevelopmentGrowthSystem.YearlyDelta(w, Balance, c, w.Date.Year), 2)
                    .Prop("control", (int)row.Control).Prop("raw", mine[i].Raw, 2).Prop("take", OfCents(cents[i]), 2)
                    .Prop("holdings", Construction.HoldingsIn(w, c)).Prop("building", building).Prop("freeSites", free)
                    .Prop("treasurerHere", treasurer.Task == CouncilTask.Develop && treasurer.Target == c && !treasurer.Member.IsNone);
                WriteTenureAction(o, c, isAbstract ? CountyTenure.Direct : CountyTenure.Abstract);
                o.End();
            }
        }

        // ------------------------------------------------------------------ the tenure of a county (20 §3.4)

        /// <summary>The word of the wire for a tenure: «direct» — the domain, «abstract» — under an ealdorman.</summary>
        internal static bool TenureArg(string? word, out CountyTenure tenure)
        {
            tenure = word == "abstract" ? CountyTenure.Abstract : CountyTenure.Direct;
            return word == "direct" || word == "abstract";
        }

        private static string TenureKey(CountyTenure t) => t == CountyTenure.Abstract ? "abstract" : "direct";

        /// <summary>The refusal of <c>set_county_tenure</c> with its numbers, by the check of the command itself; null when it can be ordered.</summary>
        private string? TenureReasonRu(CountyId county, CountyTenure tenure)
        {
            string? why = new SetCountyTenureCommand(Player, county, tenure).Validate(World, Balance);
            if (why == null)
            {
                return null;
            }

            if (why.StartsWith("the tenure was changed lately", StringComparison.Ordinal) && SetCountyTenureCommand.AvailableOn(World, Balance, county) is GameDate free)
            {
                return "Меняли недавно: снова можно с " + Ru.Date(free);
            }

            return why.StartsWith("the domain is at its absolute cap", StringComparison.Ordinal)
                ? "Удел на пределе державы: " + Ru.Int(Balance.Economy.DomainLimitAbsoluteMax)
                : Ru.Reason(why);
        }

        /// <summary>
        /// «Удел станет 5 из 4: доход удела ×0,85 (−1,8). С графства +1,4 вместо +0,3. Итог: −0,7 зол./мес.»: the parts add up to the total.
        /// </summary>
        private string TenureTextRu(in TenureQuote q, CountyTenure to)
        {
            Fx rest = TenureRest(q);
            string t = "Удел станет " + Ru.Int(q.DomainAfter) + " из " + Ru.Int(q.Limit)
                + (q.MultiplierAfter != q.MultiplierBefore ? ": доход удела ×" + Times(q.MultiplierAfter) + " вместо ×" + Times(q.MultiplierBefore) : string.Empty)
                + (Cents(q.DeltaDomain) != 0 ? " (с остальных земель " + SmallGold(q.DeltaDomain) + ")" : string.Empty)
                + ". С графства " + SmallGold(q.CountyAfter) + " вместо " + SmallGold(q.CountyBefore) + ".";
            if (Cents(rest) != 0)
            {
                t += " Двор, бурги и сюзерен: " + SmallGold(rest) + ".";
            }

            t += " Итог: " + SmallGold(q.DeltaTotal) + " зол./мес.";
            if (q.LevyAfter != q.LevyBefore)
            {
                t += " Людей в сборе: " + Signed(q.LevyAfter - q.LevyBefore) + ".";
            }

            if (q.ControlHit > 0)
            {
                t += " Власть в графстве −" + Ru.Int(q.ControlHit) + ".";
            }

            return to == CountyTenure.Abstract ? t + " Строить там вы больше не сможете." : t;
        }

        private static Fx TenureRest(in TenureQuote q) => q.DeltaTotal - q.DeltaDomain - q.DeltaCounty;

        /// <summary><c>tenureAction</c> of a county the player holds: what the button orders, why it cannot, what it brings. Null for other counties.</summary>
        internal void WriteTenureAction(JsonOut o, CountyId county, CountyTenure to)
        {
            o.Key("tenureAction");
            if (Construction.CountyHolder(World, county) != Player)
            {
                o.Null();
                return;
            }

            string? why = TenureReasonRu(county, to);
            TenureQuote q = TenureQuote.Of(World, Balance, Player, county, to);
            o.Obj().Prop("to", TenureKey(to)).Prop("ok", why == null).Prop("reasonRu", why);
            PropOrNull(o, "availableOn", SetCountyTenureCommand.AvailableOn(World, Balance, county));
            o.Prop("deltaTotal", q.DeltaTotal, 2).Prop("forecastRu", TenureTextRu(q, to)).End();
        }

        /// <summary>The forecast before <c>set_county_tenure</c>: the difference of two ledgers, today's and the one with the order done.</summary>
        private void FTenureQuote(JsonOut o, string? countyKey, string? tenure)
        {
            if (NoRuler(o))
            {
                return;
            }

            CountyId county = County(countyKey);
            if (county.IsNone || !World.Counties.Contains(county) || !TenureArg(tenure, out CountyTenure to))
            {
                o.Obj().Prop("error", "county or tenure").End();
                return;
            }

            string? why = TenureReasonRu(county, to);
            o.Obj().Prop("ok", why == null).Prop("reasonRu", why).Prop("county", countyKey).Prop("nameRu", LandName(CountyName(county))).Prop("tenure", TenureKey(to));
            if (Construction.CountyHolder(World, county) != Player)
            {
                o.End();
                return;
            }

            TenureQuote q = TenureQuote.Of(World, Balance, Player, county, to);
            PropOrNull(o, "availableOn", SetCountyTenureCommand.AvailableOn(World, Balance, county));
            o.Prop("domainBefore", q.DomainBefore).Prop("domainAfter", q.DomainAfter).Prop("limit", q.Limit)
                .Prop("multiplierBefore", q.MultiplierBefore, 2).Prop("multiplierAfter", q.MultiplierAfter, 2)
                .Prop("countyBefore", q.CountyBefore, 2).Prop("countyAfter", q.CountyAfter, 2)
                .Prop("deltaDomain", q.DeltaDomain, 2).Prop("deltaCounty", q.DeltaCounty, 2).Prop("deltaOther", TenureRest(q), 2).Prop("deltaTotal", q.DeltaTotal, 2)
                .Prop("controlHit", q.ControlHit).Prop("deltaLevy", q.LevyAfter - q.LevyBefore).Prop("cooldownMonths", Balance.Economy.TenureCooldownMonths)
                .Prop("textRu", TenureTextRu(q, to)).End();
        }

        /// <summary>Counties held by <paramref name="who"/> or by anyone below in the liege chain.</summary>
        private List<CountyId> CountiesUnder(CharacterId who)
        {
            var list = new List<CountyId>();
            foreach (CountyId c in World.Counties)
            {
                CharacterId holder = WarQueries.CountyHolder(World, c);
                if (!holder.IsNone && WarQueries.InRealmOf(World, holder, who))
                {
                    list.Add(c);
                }
            }

            return list;
        }

        // ------------------------------------------------------------------ S28 «Вассалы» (20 §4)

        private struct VassalBook
        {
            public CharacterId Id;
            public RealmLedger Ledger;
            public long Paid;
            public int SharePct;
            public Fx Mult;
        }

        // The rate of a vassal without income yet, with his opinion.
        private int RatePctOf(CharacterId v)
            => (VassalContracts.TaxRate(Balance, World.Rulers.Get(Player), VassalContracts.IsFree(World, v)) * VassalContracts.TaxMultiplier(World, Balance, v, Player) * 100).RoundToInt();

        private Fx LevyShareOf(CharacterId v, VassalContract level) => Rules != null ? VassalContracts.LevyShare(World, Balance, Rules, v, Player, level) : Fx.Zero;

        /// <summary>Direct vassals with land (or with a payment), in slot order; the rounded payments add up to <paramref name="total"/>.</summary>
        private List<VassalBook> VassalBooks(EconomySystem books, long total)
        {
            World w = World;
            var list = new List<VassalBook>();
            var paid = new List<Fx>();
            foreach (CharacterId v in w.Indexes.VassalsOf(w, Player))
            {
                bool has = books.TryGetLedger(v, out RealmLedger l);
                if (!w.Characters.Get(v).IsAlive || (w.Characters.Get(v).PrimaryTitle.IsNone && (!has || l.PaidToLiege == Fx.Zero)))
                {
                    continue;
                }

                list.Add(new VassalBook { Id = v, Ledger = l, SharePct = l.Gross > Fx.Zero ? Pct(l.PaidToLiege, l.Gross) : RatePctOf(v), Mult = has && l.Gross > Fx.Zero ? l.TaxMultiplier : VassalContracts.TaxMultiplier(w, Balance, v, Player) });
                paid.Add(l.PaidToLiege);
            }

            long[] cents = SplitCents(paid, total);
            for (int i = 0; i < list.Count; i++)
            {
                VassalBook b = list[i];
                b.Paid = cents[i];
                list[i] = b;
            }

            return list;
        }

        private void QVassals(JsonOut o, string? sort)
        {
            if (NoRuler(o))
            {
                return;
            }

            World w = World;
            RulerRow r = w.Rulers.Get(Player);
            EconomySystem books = Books(out bool preview);
            books.TryGetLedger(Player, out RealmLedger l);
            RealmMoney money = MoneyOf(l);
            int ratePct = ShareRatePct(r);
            List<VassalBook> list = VassalBooks(books, money.Vassals);
            Fx mine = Rules != null ? Mobilization.RealmLevy(w, Balance, Rules, Player) : Fx.Zero;

            var levy = new Dictionary<ulong, Fx>();
            var op = new Dictionary<ulong, int>();
            Fx levySum = Fx.Zero;
            int levyMen = 0;
            foreach (VassalBook v in list)
            {
                Fx men = Rules != null ? Mobilization.RealmLevy(w, Balance, Rules, v.Id) : Fx.Zero;
                levy[v.Id.Packed] = men;
                op[v.Id.Packed] = w.RoleplayEnabled ? RoleplayOpinion.Total(w, v.Id, Player) : 0;
                Fx sent = men * LevyShareOf(v.Id, r.TaxLevel);
                levySum += sent;
                levyMen += sent.FloorToInt();
            }

            // Strongest, best payer or most offended first; ties by slot.
            string key = sort == "paid" || sort == "op" ? sort : "power";
            list.Sort((a, b) =>
            {
                int c = key == "paid" ? b.Paid.CompareTo(a.Paid)
                    : key == "op" ? op[a.Id.Packed].CompareTo(op[b.Id.Packed])
                    : levy[b.Id.Packed].CompareTo(levy[a.Id.Packed]);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });

            o.Obj().Prop("sort", key).Prop("preview", preview);
            o.Key("summary").Obj().Prop("paid", OfCents(money.Vassals), 2).Prop("pctOfGross", Pct(l.VassalIncome - l.AbstractIncome, l.Gross))
                .Prop("levyToUs", levyMen).Prop("pctOfLevy", Pct(levySum, mine))
                .Key("abstract").Obj().Prop("counties", CountiesHeld(Player, CountyTenure.Abstract)).Prop("income", OfCents(money.Abstract), 2).Prop("sharePct", ratePct).End().End();

            bool canChange = WriteContract(o, r, books);
            int angry = 0;
            o.Key("vassals").Arr();
            foreach (VassalBook v in list)
            {
                angry += w.RoleplayEnabled && op[v.Id.Packed] <= -50 ? 1 : 0;
                WriteVassal(o, v, levy[v.Id.Packed], mine, LevyShareOf(v.Id, r.TaxLevel));
            }

            o.End();
            Badge(o, angry, canChange);
            o.End();
        }

        private void WriteVassal(JsonOut o, in VassalBook v, Fx levy, Fx mine, Fx share)
        {
            World w = World;
            CharacterRow c = w.Characters.Get(v.Id);
            int age = LifeRules.Age(c, w.Date);
            o.Obj().Prop("id", H(v.Id.Packed)).Prop("nameRu", Name(v.Id)).Prop("titleRu", TitleRu(v.Id)).Prop("age", age).Prop("minor", age < 16);
            o.Key("counties").Arr();
            bool cornwall = false;
            foreach (CountyId k in w.Counties)
            {
                if (WarQueries.CountyHolder(w, k) == v.Id)
                {
                    cornwall |= CountyKey(k) == CornwallKey;
                    o.Obj().Prop("id", CountyKey(k)).Prop("nameRu", LandName(CountyName(k))).End();
                }
            }

            o.End();
            int sub = 0;
            foreach (CharacterId s in w.Indexes.VassalsOf(w, v.Id))
            {
                sub += w.Characters.Get(s).IsAlive && !w.Characters.Get(s).PrimaryTitle.IsNone ? 1 : 0;
            }

            bool free = VassalContracts.IsFree(w, v.Id);
            bool sends = share > Fx.Zero;
            bool strong = mine > Fx.Zero && levy >= mine * Balance.Economy.StrongHandShare;
            o.Prop("subVassals", sub).Prop("gross", v.Ledger.Gross, 2).Prop("paid", OfCents(v.Paid), 2).Prop("sharePct", v.SharePct).Prop("taxMult", v.Mult, 2).Prop("arrears", v.Mult < Fx.One)
                .Prop("taxMultRu", v.Mult < Fx.One ? "недоимки ×" + Times(v.Mult) : v.Mult > Fx.One ? "платит охотно ×" + Times(v.Mult) : null)
                .Prop("net", v.Ledger.NetWithWar - v.Ledger.War.Construction, 2).Prop("gold", w.Rulers.Contains(v.Id) ? w.Rulers.Get(v.Id).Gold : Fx.Zero, 1)
                .Prop("levyOwn", levy.FloorToInt()).Prop("levyToUs", sends ? (levy * share).FloorToInt() : 0).Prop("levyPct", sends ? (share * 100).RoundToInt() : 0)
                .Prop("sendsLevy", sends).Prop("sendsLevyRu", sends ? null : !Mobilization.SendsLevy(w, v.Id, Player) ? "не шлёт: воюет с вами" : VassalContracts.FightsHimself(w, v.Id) ? "не шлёт: воюет сам, люди при нём" : "людей не даёт: согласия нет").Prop("powerPct", Pct(levy, mine)).Prop("strongHand", strong)
                .Prop("strongHandRu", strong ? "его ополчение — не меньше " + Ru.Int((Balance.Economy.StrongHandShare * 100).RoundToInt()) + " % вашего" : null);
            if (w.RoleplayEnabled)
            {
                var reasons = new List<OpinionReason>();
                int total = RoleplayOpinion.Explain(w, v.Id, Player, reasons);
                o.Prop("op", total).Prop("opZone", ZoneUi(total)).Prop("opZoneRu", ZoneUiRu(total)).Key("opWhyRu").Arr();
                reasons.Sort((a, b) => Math.Abs(b.Amount) != Math.Abs(a.Amount) ? Math.Abs(b.Amount).CompareTo(Math.Abs(a.Amount)) : string.CompareOrdinal(a.TextRu, b.TextRu));
                for (int i = 0; i < reasons.Count && i < 3 && reasons[i].Amount != 0; i++)
                {
                    // «Вы склоняете его: +4» already ends with its number.
                    string n = Signed(reasons[i].Amount);
                    string t = reasons[i].TextRu;
                    o.Str(char.IsDigit(t[t.Length - 1]) && t.EndsWith(Ru.Int(Math.Abs(reasons[i].Amount)), StringComparison.Ordinal) ? t : t + " " + n);
                }

                o.End();
            }
            else
            {
                o.Key("op").Null().Key("opZone").Null().Key("opZoneRu").Null().Key("opWhyRu").Arr().End();
            }

            string? source = null;
            string? note = age < 16 ? "малолетний, правит опекун" : null;
            WriteAutonomy(o, v.Id, free);
            if (cornwall && c.Culture >= 1 && MK.Content.Validation.ReferenceData.Cultures[c.Culture - 1] == "cornish")
            {
                // 20 §4.6: Dungarth is «rex Cerniu» in the Annales Cambriae (s.a. 875); his submission to Wessex is an inference.
                note = (note != null ? note + "; " : string.Empty) + "подчинение номинальное: в 867 г. Корнуолл, вероятно, лишь признавал верховенство Уэссекса";
                source = "B";
            }

            o.Prop("noteRu", note).Prop("noteReliability", source).End();
        }

        /// <summary>
        /// The standing of a vassal under his liege (20 §9.5): <c>autonomy</c>, and for a free one <c>free</c> with the rule of consent and
        /// what the liege may not do. The middle level is not in play and is never written.
        /// </summary>
        internal void WriteAutonomy(JsonOut o, CharacterId vassal, bool free)
        {
            o.Prop("autonomy", free ? "free" : "ordinary").Prop("autonomyRu", free ? "вольный" : null).Key("free");
            if (!free)
            {
                o.Null();
                return;
            }

            CharacterId liege = World.Characters.Get(vassal).Liege;
            RulerRow lord = World.Rulers.Get(liege);
            int have = VassalContracts.Opinion(World, Balance, vassal, liege);
            int need = Rules != null ? Rules.FreeVassalConsentOpinion : 0;
            bool fights = VassalContracts.FightsHimself(World, vassal);
            bool agrees = !fights && Rules != null && VassalContracts.Consents(World, Balance, Rules, vassal, liege);
            int tax = (VassalContracts.TaxRate(Balance, lord, true) * 100).RoundToInt();
            int levy = Rules != null ? (VassalContracts.FreeLevyShare(Rules) * 100).RoundToInt() : 0;
            o.Obj().Prop("consents", agrees).Prop("fights", fights).Prop("have", have).Prop("need", need).Prop("taxPct", tax).Prop("levyPct", levy)
                .Prop("consentRu", fights ? "Людей не даст: воюет сам, люди при нём" : agrees
                    ? "Согласен дать людей: расположение " + Signed(have) + ", нужно " + Signed(need) + " — пришлёт " + Ru.Int(levy) + " % своего сбора"
                    : "Людей не даст: расположение " + Signed(have) + ", нужно " + Signed(need));
            o.Key("termsRu").Arr();
            o.Str("Подать наименьшая, " + Ru.Int(tax) + " %, при любом Ряде");
            o.Str("Люди — только по согласию: при расположении от " + Signed(need) + " и пока он не воюет сам");
            o.Str("Нападут на его землю — бьётся сам, всем своим ополчением, рядом с сюзереном");
            o.Str("Войны и союзы — свои, но он не завоёвывает чужих земель и не воюет ни с державой сюзерена, ни с его союзниками, ни с теми, с кем у сюзерена перемирие");
            o.Str("Сюзерен не ставит у него своих людей, не строит на его земле и не жалует ему своей");
            o.Str("Вольность держится на титуле: " + TitleName(World.Rulers.Get(vassal).AutonomyTitle) + ". Потеряет его — станет обычным вассалом");
            o.End().End();
        }

        // ------------------------------------------------------------------ the contract («Ряд», 05 §11.2)

        /// <summary>What another contract would change in a month: the payments of vassals and ealdormen, and the men of the levy.</summary>
        private void ContractDelta(EconomySystem books, in RulerRow r, VassalContract level, out Fx gold, out int men)
        {
            World w = World;
            RulerRow then = r;
            then.TaxLevel = level;
            gold = Fx.Zero;
            foreach (CharacterId v in w.Indexes.VassalsOf(w, Player))
            {
                if (books.TryGetLedger(v, out RealmLedger vl))
                {
                    gold += VassalContracts.TaxShare(w, Balance, vl.Gross, v, Player, level, out _) - VassalContracts.TaxShare(w, Balance, vl.Gross, v, Player, r.TaxLevel, out _);
                }
            }

            if (books.TryGetLedger(Player, out RealmLedger l))
            {
                gold += EconomyMath.VassalShare(Balance, l.AbstractRaw, then) - EconomyMath.VassalShare(Balance, l.AbstractRaw, r);
            }

            men = 0;
            if (Rules == null)
            {
                return;
            }

            // A free vassal gives men by consent and by his own share: the Ряд does not touch him.
            Fx shared = Fx.Zero;
            foreach (CountyId c in w.Counties)
            {
                if (WarQueries.CountyHolder(w, c) == Player && w.Counties.Get(c).Tenure == CountyTenure.Abstract)
                {
                    shared += WarMath.CountyLevy(w, Balance, Rules, c);
                }
            }

            foreach (CharacterId v in w.Indexes.VassalsOf(w, Player))
            {
                shared += Mobilization.SendsLevy(w, v, Player) && !VassalContracts.IsFree(w, v) ? Mobilization.RealmLevy(w, Balance, Rules, v) : Fx.Zero;
            }

            Fx now = Mobilization.RealmLevy(w, Balance, Rules, Player);
            men = (now + (shared * (Rules.VassalLevyShare[(int)level] - Rules.VassalLevyShare[(int)r.TaxLevel]))).FloorToInt() - now.FloorToInt();
        }

        // The refusal of SetTaxLevelCommand with its numbers.
        private string? ContractReasonRu(in RulerRow r, VassalContract level)
        {
            string? why = new SetTaxLevelCommand(Player, level).Validate(World, Balance);
            if (why == null)
            {
                return null;
            }

            if (why.StartsWith("contract changed", StringComparison.Ordinal))
            {
                return "Ряд меняли недавно: снова можно с " + Ru.Date(ContractFreeOn(r));
            }

            return why.StartsWith("not enough prestige", StringComparison.Ordinal)
                ? "Не хватает престижа: " + Ru.Int(r.Prestige.FloorToInt()) + " из " + Ru.Int(Balance.Economy.ContractChangePrestigeCost.CeilToInt())
                : Ru.Reason(why);
        }

        private GameDate ContractFreeOn(in RulerRow r) => r.TaxLevelChangedOn.AddYears(Balance.Economy.ContractChangeCooldownYears);

        private static string ContractRu(VassalContract c) => c == VassalContract.Treasury ? "Казна" : c == VassalContract.Banners ? "Знамёна" : "Равновесие";

        private int LevyRatePct(VassalContract c) => Rules != null ? (Rules.VassalLevyShare[(int)c] * 100).RoundToInt() : 0;

        private int TaxRatePct(in RulerRow r, VassalContract c) => (Balance.Government(r.Government).VassalTax[(int)c] * 100).RoundToInt();

        private bool WriteContract(JsonOut o, in RulerRow r, EconomySystem books)
        {
            bool can = false;
            string? reason = null;
            o.Key("contract").Obj().Prop("current", r.TaxLevel.ToString()).Prop("currentRu", ContractRu(r.TaxLevel)).Key("options").Arr();
            foreach (VassalContract k in Contracts)
            {
                ContractDelta(books, r, k, out Fx gold, out int men);
                string? why = ContractReasonRu(r, k);
                if (k != r.TaxLevel)
                {
                    can |= why == null;
                    reason ??= why;
                }

                o.Obj().Prop("key", k.ToString()).Prop("ru", ContractRu(k)).Prop("taxPct", TaxRatePct(r, k)).Prop("levyPct", LevyRatePct(k)).Prop("goldDelta", gold, 2).Prop("menDelta", men)
                    .Prop("ok", why == null).Prop("reasonRu", why).End();
            }

            o.End();
            o.Key("cost").Obj().Prop("prestige", Balance.Economy.ContractChangePrestigeCost, 0).Prop("have", Fx.FromInt(r.Prestige.FloorToInt()), 0).End();
            o.Prop("canChange", can).Prop("reasonRu", can ? null : reason).Prop("cooldownYears", Balance.Economy.ContractChangeCooldownYears);
            bool waiting = r.TaxLevelChanged && World.Date < ContractFreeOn(r);
            PropOrNull(o, "cooldownUntil", waiting ? ContractFreeOn(r) : (GameDate?)null);

            // 20 §4.3: why two vassals under one contract pay different shares — the steps of the rule itself, not numbers of the page.
            EconomyConstants e = Balance.Economy;
            o.Key("opinionSteps").Arr();
            OpinionStep(o, "от " + Signed(e.VassalTaxWarmFrom), e.VassalTaxWarm);
            OpinionStep(o, "от 0 до " + Signed(e.VassalTaxWarmFrom - 1), Fx.One);
            OpinionStep(o, "от " + Signed(e.VassalTaxColdTo + 1) + " до " + Signed(-1), e.VassalTaxCool);
            OpinionStep(o, Signed(e.VassalTaxColdTo) + " и ниже", e.VassalTaxCold);
            o.End().End();
            return can;
        }

        private static void OpinionStep(JsonOut o, string opinionRu, Fx mult) => o.Obj().Prop("opinionRu", opinionRu).Prop("mult", mult, 2).Prop("multRu", "×" + Times(mult)).End();

        // «Ряд не касается вольных: Дунгарт»; null without free vassals.
        private string? FreeExemptRu()
        {
            var names = new List<string>();
            foreach (CharacterId v in World.Indexes.VassalsOf(World, Player))
            {
                if (World.Characters.Get(v).IsAlive && VassalContracts.IsFree(World, v))
                {
                    names.Add(Name(v));
                }
            }

            return names.Count == 0 ? null : "Вольных Ряд не касается: " + string.Join(", ", names);
        }

        /// <summary>«Налог 20 → 30 %, люди 25 → 15 %: +0,9 зол./мес, −250 чел.» before the order <c>set_tax_level</c>.</summary>
        private void FTaxLevelQuote(JsonOut o, string? name)
        {
            if (NoRuler(o))
            {
                return;
            }

            foreach (VassalContract k in Contracts)
            {
                if (!string.Equals(k.ToString(), name, StringComparison.Ordinal))
                {
                    continue;
                }

                RulerRow r = World.Rulers.Get(Player);
                ContractDelta(Books(out _), r, k, out Fx gold, out int men);
                string? why = ContractReasonRu(r, k);
                string text = k == r.TaxLevel
                    ? "Сейчас так и есть: налог " + Ru.Int(TaxRatePct(r, k)) + " %, люди " + Ru.Int(LevyRatePct(k)) + " %"
                    : "Налог " + Ru.Int(TaxRatePct(r, r.TaxLevel)) + " → " + Ru.Int(TaxRatePct(r, k)) + " %, люди " + Ru.Int(LevyRatePct(r.TaxLevel)) + " → " + Ru.Int(LevyRatePct(k))
                        + " %: " + Signed(gold, 1) + " зол./мес, " + Signed(men) + " чел.";
                o.Obj().Prop("level", k.ToString()).Prop("levelRu", ContractRu(k)).Prop("ok", why == null).Prop("reasonRu", why).Prop("goldDelta", gold, 2).Prop("menDelta", men)
                    .Prop("prestigeCost", Balance.Economy.ContractChangePrestigeCost, 0).Prop("textRu", text).Prop("noteRu", FreeExemptRu()).End();
                return;
            }

            o.Obj().Prop("error", "level").End();
        }

        // ------------------------------------------------------------------ grant_quote

        /// <summary>
        /// What <c>grant_title</c> would change (20 §0 «прогноз до приказа»): the domain against its limit, the income of the domain, the
        /// share of the new vassal, the balance; <c>rows</c> [{nameRu, textRu}] are the lines of the confirmation, <c>warnRu</c> is
        /// set for the capital, which the command allows to give away.
        /// </summary>
        private void FGrantQuote(JsonOut o, string? titleKey, CharacterId to)
        {
            World w = World;
            if (NoRuler(o))
            {
                return;
            }

            TitleId title = Title(titleKey);
            if (title.IsNone || !w.Titles.Contains(title) || !w.Characters.Contains(to))
            {
                o.Obj().Prop("error", "title or recipient").End();
                return;
            }

            EconomyConstants e = Balance.Economy;
            string? why = new GrantTitleCommand(Player, title, to).Validate(w, Balance);
            CountyId county = w.Titles.Get(title).Tier == TitleTier.County ? RealmSetup.CountyOfTitle(w, title) : CountyId.None;
            bool land = w.Counties.Contains(county);
            bool own = land && w.Counties.Get(county).Tenure == CountyTenure.Direct;
            bool capital = land && county == RealmSetup.CapitalOf(w, Player);
            DomainLimitNow(out int used, out int max, out Fx mult);
            int usedAfter = used - (own ? 1 : 0);
            Fx multAfter = EconomyMath.DomainLimitMultiplier(e, usedAfter, max);
            Fx domain = Fx.Zero;
            Fx tax = Fx.Zero;
            Fx net = Fx.Zero;
            RulerRow me = w.Rulers.Get(Player);
            EconomySystem books = Books(out _);
            if (land && books.TryGetLedger(Player, out RealmLedger l))
            {
                var rows = new List<CountyIncomeRow>();
                books.CountiesOf(Player, rows);
                Fx raw = Fx.Zero;
                foreach (CountyIncomeRow row in rows)
                {
                    raw += row.County == county && row.Kind != CountyIncomeKind.Holding ? row.Raw : Fx.Zero;
                }

                Fx income = EconomyMath.DomainIncome(e, l.DomainRaw - (own ? raw : Fx.Zero), w.Characters.Get(Player).Stewardship, multAfter);
                domain = income + (income * l.DomainBonus) - l.DomainIncome;

                // The land joins what he holds already, under his own limit and stewardship.
                bool ruled = books.TryGetLedger(to, out RealmLedger v);
                CharacterRow man = w.Characters.Get(to);
                TitleTier tier = ruled && v.Tier > TitleTier.County ? v.Tier : TitleTier.County;
                Fx hisMult = EconomyMath.DomainLimitMultiplier(e, (ruled ? v.DomainCounties : 0) + 1, EconomyMath.DomainLimit(e, man.Stewardship, tier));
                Fx his = EconomyMath.DomainIncome(e, (ruled ? v.DomainRaw : Fx.Zero) + raw, man.Stewardship, hisMult);
                his += ruled ? (his * v.DomainBonus) + v.VassalIncome : Fx.Zero;
                tax = VassalContracts.TaxShare(w, Balance, his, to, Player, out _) - (ruled && man.Liege == Player ? v.PaidToLiege : Fx.Zero) - (own ? Fx.Zero : EconomyMath.VassalShare(Balance, raw, me));

                Fx gross = l.Gross + domain + tax;
                net = gross - l.Gross - EconomyMath.CourtUpkeep(e, gross, me.Court, l.Tier) + EconomyMath.CourtUpkeep(e, l.Gross, me.Court, l.Tier);
                for (int s = 0; own && s < CountyRow.HoldingSlots; s++)
                {
                    HoldingId h = w.Counties.Get(county).GetHolding(s);
                    net += w.Holdings.Contains(h) ? Fortifications.BurhUpkeep(w, Balance, w.Holdings.Get(h)) : Fx.Zero;
                }

                CharacterId liege = w.Characters.Get(Player).Liege;
                net -= l.PaidToLiege > Fx.Zero && w.Rulers.Contains(liege) ? VassalContracts.TaxShare(w, Balance, gross, Player, liege, out _) - l.PaidToLiege : Fx.Zero;
            }

            bool female = (w.Characters.Get(to).Flags & CharacterFlags.Female) != 0;
            o.Obj().Prop("ok", why == null).Prop("reasonRu", why == null ? null : Ru.Reason(why)).Prop("title", titleKey).Prop("titleRu", TitleName(title))
                .Prop("to", H(to.Packed)).Prop("toRu", Name(to)).Prop("capital", capital).Prop("used", used).Prop("usedAfter", usedAfter).Prop("max", max)
                .Prop("domainDelta", domain, 2).Prop("taxDelta", tax, 2).Prop("netDelta", net, 2)
                .Prop("warnRu", capital ? "Это ваша столица. Дохода с неё и строек в ней у вас больше не будет, а главным городом державы она останется — уже в чужих руках." : null);
            o.Key("rows").Arr();
            void Row(string name, string text) => o.Obj().Prop("nameRu", name).Prop("textRu", text).End();
            if (own)
            {
                Row("Удел", Ru.Int(used) + " из " + Ru.Int(max) + " → " + Ru.Int(usedAfter) + " из " + Ru.Int(max)
                    + (mult < Fx.One ? "; доход удела ×" + Num1(mult, 2) + " → ×" + Num1(multAfter, 2) : string.Empty));
            }

            if (land)
            {
                Row("Доход", (own ? "удел " + SmallGold(domain) + ", подать " : "подать ") + SmallGold(tax) + " → за месяц " + SmallGold(net) + " зол.");
            }

            if (own && Rules != null)
            {
                Row("Войско", "с графства придёт не всё ополчение, а доля по Ряду — " + Ru.Int((Rules.VassalLevyShare[(int)me.TaxLevel] * 100).RoundToInt()) + " %");
            }

            if (own)
            {
                int works = 0;
                foreach (BuildProject p in w.Works.Projects)
                {
                    works += p.County == county ? 1 : 0;
                }

                Row("Стройки", "строить там будет " + (female ? "она" : "он") + ", не вы" + (works > 0 ? "; начатое (" + Ru.Int(works) + ") перейдёт с землёй, уплаченное не вернётся" : string.Empty));
            }

            Row("Назад", "вернуть нельзя: приказа отнять землю у вассала нет");
            o.End().End();
        }

        // ------------------------------------------------------------------ shared with «realm»

        // Laymen of age at the court or among the vassals: whom a county may be granted to.
        private List<CharacterId> AdultsOfRealm()
        {
            World w = World;
            var people = new List<CharacterId>();
            foreach (CharacterId c in w.Characters)
            {
                CharacterRow cr = w.Characters.Get(c);
                if (c != Player && cr.IsAlive && (cr.Liege == Player || cr.Court == Player) && (cr.Flags & CharacterFlags.Clergy) == 0 && LifeRules.Age(cr, w.Date) >= 16)
                {
                    people.Add(c);
                }
            }

            return people;
        }

        /// <summary><c>grants</c> of «realm» and «domain»: the titles the player may give away and to whom.</summary>
        private void WriteGrants(JsonOut o, List<CharacterId> people)
        {
            World w = World;
            TitleId primary = w.Characters.Get(Player).PrimaryTitle;
            var grantable = new List<TitleId>();
            foreach (TitleId t in w.Indexes.TitlesOf(w, Player))
            {
                if (t != primary && w.Titles.Get(t).Tier < w.TopTier(Player))
                {
                    grantable.Add(t);
                }
            }

            // play/fix: the capital goes last and is marked — granting it away moves the court and its works out of reach.
            CountyId capital = RealmSetup.CapitalOf(w, Player);
            TitleId capitalTitle = w.Counties.Contains(capital) ? w.Counties.Get(capital).Title : TitleId.None;
            grantable.Sort((x, y) => (x == capitalTitle).CompareTo(y == capitalTitle) != 0 ? (x == capitalTitle).CompareTo(y == capitalTitle) : x.CompareTo(y));
            o.Key("grants").Arr();
            foreach (TitleId t in grantable)
            {
                o.Obj().Prop("title", Loaded.ContentId(t)).Prop("titleName", TitleName(t)).Prop("capital", t == capitalTitle);
                o.Key("to").Arr();
                int n = 0;
                foreach (CharacterId c in people)
                {
                    if (n >= 6)
                    {
                        break;
                    }

                    if (new GrantTitleCommand(Player, t, c).Validate(w, Balance) == null)
                    {
                        CharacterRow cr = w.Characters.Get(c);
                        o.Obj().Prop("id", H(c.Packed)).Prop("name", Name(c)).Prop("age", LifeRules.Age(cr, w.Date)).Prop("stewardship", cr.Stewardship).Prop("landed", !cr.PrimaryTitle.IsNone);
                        OpinionProps(o, c);
                        o.End();
                        n++;
                    }
                }

                o.End();
                o.End();
            }

            o.End();
        }
    }
}
