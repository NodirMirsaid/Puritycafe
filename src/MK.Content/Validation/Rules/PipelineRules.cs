using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Core;

namespace MK.Content.Validation.Rules
{
    /// <summary>
    /// VAL-C17: a character's name is in the name pool of its culture or is marked
    /// <c>historical_name_override: true</c> (12 §1.5.1, §4.4.1). Matching is by period form
    /// (<c>names.period.text</c> = <c>name_period</c>) or Russian form (<c>names.ru</c> = <c>name_ru</c>) for
    /// the same culture and sex. The rule is active once the pack has at least one pool: a culture without a
    /// pool is reported once. A pooled name whose attestation window does not cover the bearer's birth year
    /// ± 100 (the naming filter 12 §1.5.2 б) is reported too: the window is too narrow. Characters with
    /// <c>category: historical_unnamed</c> carry a descriptive label ("Дочь Кинаэда"), not a personal name,
    /// and are not checked.
    /// </summary>
    public sealed class NamePoolRule : ValidationRule
    {
        /// <summary>Tolerance of the naming filter in years (12 §1.5.2 б, 09 §C.0.3).</summary>
        public const int WindowToleranceYears = 100;

        /// <summary>Creates the rule.</summary>
        public NamePoolRule()
            : base("VAL-C17", RuleLevel.Warning, "names are in the culture's name pool")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            if (ctx.Pack.NamePools.Count == 0)
            {
                return;
            }

            var cultures = new HashSet<string>(StringComparer.Ordinal);
            var byForm = new Dictionary<string, NameRecord>(StringComparer.Ordinal);
            foreach (NameRecord n in ctx.Pack.NamePools)
            {
                cultures.Add(n.Culture);
                Add(byForm, Key(n.Culture, n.Sex, "p", n.NamePeriod), n);
                Add(byForm, Key(n.Culture, n.Sex, "r", n.NameRu), n);
            }

            var reported = new HashSet<string>(StringComparer.Ordinal);
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (c.Category == CharacterCategory.HistoricalUnnamed)
                {
                    continue;
                }

                Check(ctx, c, c.Names, c.Sex, c.Culture, c.HistoricalNameOverride, c.Birth, cultures, byForm, reported);
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                Check(ctx, b, b.Names, b.Sex, b.Culture, b.HistoricalNameOverride, b.BirthDate, cultures, byForm, reported);
            }
        }

        private static void Check(
            ValidationContext ctx,
            IHistoricalRecord r,
            CharacterNames names,
            Sex sex,
            string? culture,
            bool overrideFlag,
            HistDate? birth,
            HashSet<string> cultures,
            Dictionary<string, NameRecord> byForm,
            HashSet<string> reported)
        {
            if (overrideFlag || culture == null)
            {
                return;
            }

            if (!cultures.Contains(culture))
            {
                if (reported.Add(culture))
                {
                    ctx.Warning(r, "culture", "culture '" + culture + "' has no name pool yet; names of this culture are not checked (12 §1.5.1)");
                }

                return;
            }

            NameRecord? hit = null;
            if (names.Period != null && byForm.TryGetValue(Key(culture, sex, "p", names.Period.Text), out NameRecord? byPeriod))
            {
                hit = byPeriod;
            }
            else if (byForm.TryGetValue(Key(culture, sex, "r", names.Ru), out NameRecord? byRu))
            {
                hit = byRu;
            }

            string shown = (names.Period?.Text ?? names.Ru) + " / «" + names.Ru + "»";
            if (hit == null)
            {
                ctx.Warning(r, "names", "name " + shown + " is not in the " + culture + " pool; add it with sources or set historical_name_override: true");
                return;
            }

            GameDate? born = birth?.Game;
            if (born != null && (born.Value.Year < hit.FirstAttested - WindowToleranceYears || born.Value.Year > hit.LastAttested + WindowToleranceYears))
            {
                ctx.Warning(r, "names", "pool window of " + shown + " (" + Inv(hit.FirstAttested) + "–" + Inv(hit.LastAttested) + ") does not cover the birth year " + Inv(born.Value.Year) + " ± " + Inv(WindowToleranceYears) + " (12 §1.5.2 б): widen the window");
            }
        }

        private static string Key(string culture, Sex sex, string form, string text) => culture + "|" + (sex == Sex.Male ? "m" : "f") + "|" + form + "|" + text;

        private static void Add(Dictionary<string, NameRecord> map, string key, NameRecord n)
        {
            if (!map.ContainsKey(key))
            {
                map.Add(key, n);
            }
        }

        private static string Inv(int v) => v.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// VAL-C21: a cleric of the Latin rite (<c>clergy.rite: latin</c>) with children born after ordination
    /// (more than 280 days after it, by EDTF bounds or by game dates) is reported; attested historical
    /// exceptions carry <c>clergy.children_exception: true</c> (12 §4.4.1).
    /// </summary>
    public sealed class ClergyChildrenRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ClergyChildrenRule()
            : base("VAL-C21", RuleLevel.Warning, "no children of Latin clergy born after ordination")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                Check(ctx, c, c.Clergy);
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                Check(ctx, b, b.Clergy);
            }
        }

        private static void Check(ValidationContext ctx, IHistoricalRecord cleric, ClergyInfo? clergy)
        {
            if (clergy == null || clergy.Rite != ClericalRite.Latin || clergy.ChildrenException || clergy.Ordained == null)
            {
                return;
            }

            foreach (CharacterRecord child in ctx.Pack.Characters)
            {
                if (child.Father == cleric.Id || child.Mother == cleric.Id)
                {
                    Report(ctx, cleric, clergy, child.Id, DateSpan.Of(child.Birth));
                }
            }

            foreach (BirthArrivalRecord child in ctx.Pack.BirthsArrivals)
            {
                if (child.Father == cleric.Id || child.Mother == cleric.Id)
                {
                    Report(ctx, cleric, clergy, child.Id, DateSpan.Of(child.BirthDate));
                }
            }
        }

        private static void Report(ValidationContext ctx, IHistoricalRecord cleric, ClergyInfo clergy, string childId, DateSpan childBirth)
        {
            DateSpan ordained = DateSpan.Of(clergy.Ordained);
            if (DateMath.DefinitelyBefore(ordained, childBirth, FatherAliveAtConceptionRule.GestationDays))
            {
                ctx.Warning(cleric, "clergy.ordained", "child '" + childId + "' was born after the ordination (" + clergy.Ordained + "); mark an attested exception with children_exception: true");
            }
            else if (DateMath.GameBefore(ordained, childBirth, FatherAliveAtConceptionRule.GestationDays))
            {
                ctx.Warning(cleric, "clergy.ordained", "by game dates child '" + childId + "' (" + childBirth.Game + ") is born after the ordination (" + ordained.Game + ")");
            }
        }
    }

    /// <summary>
    /// VAL-C23: a historical arrival appears (<c>appears</c>, else <c>first_mention</c>) at age 15 or more
    /// (12 §1.5.4: not before majority; §4.4.1), by EDTF bounds (definite) or by game dates, and not before
    /// the pack start (an earlier person belongs to the day-0 roster).
    /// </summary>
    public sealed class ArrivalAgeRule : ValidationRule
    {
        /// <summary>Minimum age at appearance.</summary>
        public const int MinAge = 15;

        /// <summary>Creates the rule.</summary>
        public ArrivalAgeRule()
            : base("VAL-C23", RuleLevel.Blocking, "arrivals appear at age 15 or more, after the start")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            foreach (BirthArrivalRecord r in ctx.Pack.BirthsArrivals)
            {
                EdtfDate? appearance = r.Appearance;
                if (r.Kind != BirthArrivalKind.Arrival || appearance == null)
                {
                    continue;
                }

                string field = r.Appears != null ? "appears" : "first_mention";
                DateSpan a = DateSpan.Of(appearance);
                if (DateMath.DefinitelyBefore(a, start))
                {
                    ctx.Error(r, field, "appearance " + appearance + " is before the start " + ctx.Start + ": a person active before the start belongs to characters.yaml");
                }

                if (r.Birth == null)
                {
                    continue;
                }

                DateSpan b = DateSpan.Of(r.Birth);
                int? maxAge = DateMath.MaxAge(b, a);
                int? gameAge = DateMath.GameAge(b, a);
                if (maxAge != null && maxAge.Value < MinAge)
                {
                    ctx.Error(r, field, "born " + r.Birth.Edtf + ", appears " + appearance + ": at most " + maxAge.Value.ToString(CultureInfo.InvariantCulture) + " years old (arrivals appear at 15 or more)");
                }
                else if (gameAge != null && gameAge.Value < MinAge)
                {
                    ctx.Error(r, field, "by game dates born " + b.Game + ", appears " + a.Game + ": " + gameAge.Value.ToString(CultureInfo.InvariantCulture) + " years old (arrivals appear at 15 or more)");
                }
            }
        }
    }

    /// <summary>
    /// VAL-P01: IDs are stable between versions (12 §4.4.3; saves reference IDs, §4.3.4). Every ID of the
    /// committed snapshot <c>&lt;pack&gt;/.ids-snapshot</c> must still exist or be declared in
    /// <c>id_migrations.yaml</c>. A removed county ID is an error (the rule of 12); other removed IDs are
    /// warnings (MK extension). Migrations must point from a removed ID to an existing ID of the same kind,
    /// or to null (retired); a county (<c>cty.*</c>, a map polygon) migrates only to a county, title ranks
    /// (<c>bar/dch/kgd/emp</c>) may migrate to one another. Without a snapshot the rule is silent; <c>mk-validate --update-id-snapshot</c>
    /// writes one.
    /// </summary>
    public sealed class IdStabilityRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public IdStabilityRule()
            : base("VAL-P01", RuleLevel.Mixed, "IDs are stable between versions (removal needs a migration)")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var current = new HashSet<string>(ctx.Pack.StableIds(), StringComparer.Ordinal);
            var migrations = new Dictionary<string, IdMigration>(StringComparer.Ordinal);
            foreach (IdMigration m in ctx.Pack.IdMigrations)
            {
                if (m.From.Length != 0 && !migrations.ContainsKey(m.From))
                {
                    migrations.Add(m.From, m);
                }

                if (current.Contains(m.From))
                {
                    ctx.Report(DiagnosticSeverity.Error, m, "from", "'" + m.From + "' still exists in the pack; a migration is only for removed or renamed IDs");
                }

                if (m.To != null && !current.Contains(m.To))
                {
                    ctx.Report(DiagnosticSeverity.Error, m, "to", "migration target '" + m.To + "' does not exist in the pack");
                }

                if (m.To != null && Kind(m.From) != Kind(m.To))
                {
                    ctx.Report(DiagnosticSeverity.Error, m, "to", "'" + m.From + "' and '" + m.To + "' are different kinds of entity");
                }

                if (m.NoteRu.Trim().Length == 0)
                {
                    ctx.Report(DiagnosticSeverity.Error, m, "note_ru", "a migration needs a reason (note_ru)");
                }
            }

            IdSnapshot? snapshot = ctx.Pack.IdSnapshot;
            if (snapshot == null)
            {
                return;
            }

            foreach (string id in snapshot.Ids)
            {
                if (current.Contains(id) || migrations.ContainsKey(id))
                {
                    continue;
                }

                DiagnosticSeverity severity = id.StartsWith("cty.", StringComparison.Ordinal) ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning;
                ctx.Report(severity, snapshot.File, id, "ID '" + id + "' of the previous version is gone without a migration: restore it or declare it in id_migrations.yaml (12 §4.3.4)");
            }
        }

        /// <summary>
        /// Kind of an ID for migrations: its prefix, with the title ranks above the county counted as one kind.
        /// Counties are their own kind: a save or map reference to a county must stay a county.
        /// </summary>
        private static string Kind(string id)
        {
            int dot = id.IndexOf('.');
            string prefix = dot < 0 ? id : id.Substring(0, dot);
            switch (prefix)
            {
                case "bar":
                case "dch":
                case "kgd":
                case "emp":
                    return "title";
                default:
                    return prefix;
            }
        }
    }
}
