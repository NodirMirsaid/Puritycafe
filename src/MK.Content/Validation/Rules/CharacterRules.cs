using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Dates;
using MK.Content.Loading;
using MK.Content.Model;
using MK.Core;

namespace MK.Content.Validation.Rules
{
    /// <summary>VAL-C01: birth ≤ death (EDTF bounds and game dates).</summary>
    public sealed class BirthBeforeDeathRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public BirthBeforeDeathRule()
            : base("VAL-C01", RuleLevel.Blocking, "birth is not after death")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (c.Death == null)
                {
                    continue;
                }

                DateSpan b = DateSpan.Of(c.Birth);
                DateSpan d = DateSpan.Of(c.Death);
                if (DateMath.DefinitelyBefore(d, b))
                {
                    ctx.Error(c, "birth", "birth (" + c.Birth.Edtf + ") is after death (" + c.Death.Edtf + ")");
                }
                else if (DateMath.GameBefore(d, b))
                {
                    ctx.Error(c, "birth", "game birth date " + b.Game + " is after game death date " + d.Game);
                }
            }

            foreach (BirthArrivalRecord r in ctx.Pack.BirthsArrivals)
            {
                if (r.Death == null || r.BirthDate == null)
                {
                    continue;
                }

                string field = r.Kind == BirthArrivalKind.Birth ? "birth_window" : "birth";
                DateSpan b = DateSpan.Of(r.BirthDate);
                DateSpan d = DateSpan.Of(r.Death);
                if (DateMath.DefinitelyBefore(d, b))
                {
                    ctx.Error(r, field, "birth (" + r.BirthDate.Edtf + ") is after death (" + r.Death.Edtf + ")");
                }
                else if (DateMath.GameBefore(d, b))
                {
                    ctx.Error(r, field, "game birth date " + b.Game + " is after game death date " + d.Game);
                }
            }
        }
    }

    /// <summary>VAL-C02: a character alive at the start has not died before it.</summary>
    public sealed class AliveAtStartRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public AliveAtStartRule()
            : base("VAL-C02", RuleLevel.Blocking, "alive at the start date: death is on or after the start")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CharacterStartState? s = ctx.StartState(c);
                DateSpan d = DateSpan.Of(c.Death);
                if (s != null && s.Alive)
                {
                    if (DateMath.DefinitelyBefore(d, start))
                    {
                        ctx.Error(c, "start_states." + ctx.Era + ".alive", "marked alive at the start " + ctx.Start + " but died " + c.Death!.Edtf);
                    }
                    else if (DateMath.GameBefore(d, start))
                    {
                        ctx.Error(c, "death.game", "marked alive at the start " + ctx.Start + " but the game death date is " + d.Game);
                    }
                }
                else if (s != null && c.Death != null && c.Category == CharacterCategory.Historical
                    && DateMath.DefinitelyBefore(start, d) && DateMath.DefinitelyBefore(DateSpan.Of(c.Birth), start))
                {
                    ctx.Warning(c, "start_states." + ctx.Era + ".alive", "marked dead at the start, but born " + c.Birth.Edtf + " and died " + c.Death.Edtf);
                }
            }
        }
    }

    /// <summary>VAL-C03: holders and lieges of start assignments and start titles are alive at the start.</summary>
    public sealed class HolderAliveRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public HolderAliveRule()
            : base("VAL-C03", RuleLevel.Blocking, "title holders at the start are alive on that date")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (AssignmentRecord a in ctx.Pack.Assignments)
            {
                CheckPerson(ctx, a, "holder", a.Holder);
                CheckPerson(ctx, a, "liege", a.Liege);
            }

            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CharacterStartState? s = ctx.StartState(c);
                if (s != null && !s.Alive && s.Titles.Count != 0)
                {
                    ctx.Error(c, "start_states." + ctx.Era + ".titles", "holds titles at the start but is marked alive: false");
                }
            }
        }

        private static void CheckPerson(ValidationContext ctx, AssignmentRecord a, string field, string? id)
        {
            CharacterRecord? c = ctx.Character(id);
            if (c == null)
            {
                return; // unresolved references are VAL-M02
            }

            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            if (!ctx.IsAliveAtStart(c))
            {
                ctx.Error(a, field, field + " '" + c.Id + "' is not marked alive at the start (start_states." + ctx.Era + ".alive)");
            }
            else if (DateMath.DefinitelyBefore(DateSpan.Of(c.Death), start))
            {
                ctx.Error(a, field, field + " '" + c.Id + "' died " + c.Death!.Edtf + ", before the start " + ctx.Start);
            }
            else if (DateMath.DefinitelyBefore(start, DateSpan.Of(c.Birth)))
            {
                ctx.Error(a, field, field + " '" + c.Id + "' is born " + c.Birth.Edtf + ", after the start " + ctx.Start);
            }
        }
    }

    /// <summary>Base for the parent-age rules VAL-C04/VAL-C05.</summary>
    public abstract class ParentAgeRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        protected ParentAgeRule(string code, string title)
            : base(code, RuleLevel.Mixed, title)
        {
        }

        /// <summary>Parent field checked (father or mother).</summary>
        protected abstract string Field { get; }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord child in ctx.Pack.Characters)
            {
                CharacterRecord? parent = ctx.Character(Field == "father" ? child.Father : child.Mother);
                if (parent == null)
                {
                    continue;
                }

                DateSpan pb = DateSpan.Of(parent.Birth);
                DateSpan cb = DateSpan.Of(child.Birth);
                CheckAges(ctx, child, parent, DateMath.MinAge(pb, cb), DateMath.MaxAge(pb, cb), DateMath.GameAge(pb, cb));
            }
        }

        /// <summary>Reports problems for one parent/child pair.</summary>
        protected abstract void CheckAges(ValidationContext ctx, CharacterRecord child, CharacterRecord parent, int? minAge, int? maxAge, int? gameAge);

        /// <summary>Formats an age for messages.</summary>
        protected static string Years(int? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "?";
    }

    /// <summary>VAL-C04: mother's age at the child's birth (E: &lt; 12 or &gt; 55; W: 12–13 and 49–55).</summary>
    public sealed class MotherAgeRule : ParentAgeRule
    {
        /// <summary>Creates the rule.</summary>
        public MotherAgeRule()
            : base("VAL-C04", "mother's age at the child's birth is 12–55")
        {
        }

        /// <inheritdoc/>
        protected override string Field => "mother";

        /// <inheritdoc/>
        protected override void CheckAges(ValidationContext ctx, CharacterRecord child, CharacterRecord parent, int? minAge, int? maxAge, int? gameAge)
        {
            if ((maxAge != null && maxAge.Value < 12) || (minAge != null && minAge.Value > 55))
            {
                ctx.Error(child, "mother", "mother '" + parent.Id + "' is " + Years(minAge) + "–" + Years(maxAge) + " years old at the birth (allowed 12–55)");
            }
            else if (gameAge != null && (gameAge.Value < 14 || gameAge.Value >= 49))
            {
                ctx.Warning(child, "mother", "mother '" + parent.Id + "' is " + Years(gameAge) + " years old at the birth by game dates (plausible range 14–48)");
            }
        }
    }

    /// <summary>VAL-C05: father's age at the child's birth (E: &lt; 13; W: &gt; 75).</summary>
    public sealed class FatherAgeRule : ParentAgeRule
    {
        /// <summary>Creates the rule.</summary>
        public FatherAgeRule()
            : base("VAL-C05", "father's age at the child's birth is at least 13")
        {
        }

        /// <inheritdoc/>
        protected override string Field => "father";

        /// <inheritdoc/>
        protected override void CheckAges(ValidationContext ctx, CharacterRecord child, CharacterRecord parent, int? minAge, int? maxAge, int? gameAge)
        {
            if (maxAge != null && maxAge.Value < 13)
            {
                ctx.Error(child, "father", "father '" + parent.Id + "' is at most " + Years(maxAge) + " years old at the birth (minimum 13)");
            }
            else if (gameAge != null && (gameAge.Value < 13 || gameAge.Value > 75))
            {
                ctx.Warning(child, "father", "father '" + parent.Id + "' is " + Years(gameAge) + " years old at the birth by game dates (plausible range 13–75)");
            }
        }
    }

    /// <summary>VAL-C06: the father is alive at conception (father.death ≥ child.birth − 280 days).</summary>
    public sealed class FatherAliveAtConceptionRule : ValidationRule
    {
        /// <summary>Gestation margin in days (12 §4.4.1).</summary>
        public const int GestationDays = 280;

        /// <summary>Creates the rule.</summary>
        public FatherAliveAtConceptionRule()
            : base("VAL-C06", RuleLevel.Blocking, "father alive at conception")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord child in ctx.Pack.Characters)
            {
                CharacterRecord? father = ctx.Character(child.Father);
                if (father?.Death == null)
                {
                    continue;
                }

                DateSpan fd = DateSpan.Of(father.Death);
                DateSpan cb = DateSpan.Of(child.Birth);
                if (DateMath.DefinitelyBefore(fd, cb, GestationDays))
                {
                    ctx.Error(child, "father", "father '" + father.Id + "' died " + father.Death.Edtf + ", more than 280 days before the birth " + child.Birth.Edtf);
                }
                else if (DateMath.GameBefore(fd, cb, GestationDays))
                {
                    ctx.Error(child, "birth.game", "game birth " + cb.Game + " is more than 280 days after the father's game death " + fd.Game);
                }
            }
        }
    }

    /// <summary>VAL-C07: the mother is alive at the child's birth.</summary>
    public sealed class MotherAliveAtBirthRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public MotherAliveAtBirthRule()
            : base("VAL-C07", RuleLevel.Blocking, "mother alive at the birth")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord child in ctx.Pack.Characters)
            {
                CharacterRecord? mother = ctx.Character(child.Mother);
                if (mother?.Death == null)
                {
                    continue;
                }

                DateSpan md = DateSpan.Of(mother.Death);
                DateSpan cb = DateSpan.Of(child.Birth);
                if (DateMath.DefinitelyBefore(md, cb))
                {
                    ctx.Error(child, "mother", "mother '" + mother.Id + "' died " + mother.Death.Edtf + ", before the birth " + child.Birth.Edtf);
                }
                else if (DateMath.GameBefore(md, cb))
                {
                    ctx.Error(child, "birth.game", "game birth " + cb.Game + " is after the mother's game death " + md.Game);
                }
            }
        }
    }

    /// <summary>VAL-C08: no cycles in kinship (a person is not their own ancestor).</summary>
    public sealed class KinshipCycleRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public KinshipCycleRule()
            : base("VAL-C08", RuleLevel.Blocking, "no cycles in kinship")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                var visited = new HashSet<string>(StringComparer.Ordinal);
                var stack = new List<string>();
                Push(ctx, c, stack);
                bool cycle = false;
                while (stack.Count != 0 && !cycle)
                {
                    string id = stack[stack.Count - 1];
                    stack.RemoveAt(stack.Count - 1);
                    if (id == c.Id)
                    {
                        cycle = true;
                    }
                    else if (visited.Add(id))
                    {
                        CharacterRecord? next = ctx.Character(id);
                        if (next != null)
                        {
                            Push(ctx, next, stack);
                        }
                    }
                }

                if (cycle)
                {
                    ctx.Error(c, "father", "character is their own ancestor (cycle through father/mother links)");
                }
            }
        }

        private static void Push(ValidationContext ctx, CharacterRecord c, List<string> stack)
        {
            if (c.Father != null && ctx.Character(c.Father) != null)
            {
                stack.Add(c.Father);
            }

            if (c.Mother != null && ctx.Character(c.Mother) != null)
            {
                stack.Add(c.Mother);
            }
        }
    }

    /// <summary>VAL-C09: the father is male and the mother is female.</summary>
    public sealed class ParentSexRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ParentSexRule()
            : base("VAL-C09", RuleLevel.Blocking, "parents' sex matches their role")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CharacterRecord? father = ctx.Character(c.Father);
                if (father != null && father.Sex != Sex.Male)
                {
                    ctx.Error(c, "father", "father '" + father.Id + "' is not male");
                }

                CharacterRecord? mother = ctx.Character(c.Mother);
                if (mother != null && mother.Sex != Sex.Female)
                {
                    ctx.Error(c, "mother", "mother '" + mother.Id + "' is not female");
                }
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                PersonDates? father = ctx.Person(b.Father);
                if (father != null && father.Sex != Sex.Male)
                {
                    ctx.Error(b, "father", "father '" + b.Father + "' is not male");
                }

                PersonDates? mother = ctx.Person(b.Mother);
                if (mother != null && mother.Sex != Sex.Female)
                {
                    ctx.Error(b, "mother", "mother '" + b.Mother + "' is not female");
                }
            }
        }
    }

    /// <summary>
    /// VAL-C10: no overlapping marriages in a monogamous faith. Links of type <c>more_danico</c> and
    /// <c>concubinage</c> are exempt; a marriage ends at <c>to</c>, else at the death of either spouse.
    /// </summary>
    public sealed class OverlappingMarriageRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public OverlappingMarriageRule()
            : base("VAL-C10", RuleLevel.Blocking, "no overlapping marriages in a monogamous faith")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (!ReferenceData.IsMonogamous(c.Faith))
                {
                    continue;
                }

                var spans = new List<KeyValuePair<SpouseLink, DateSpan[]>>();
                foreach (SpouseLink s in c.Spouses)
                {
                    if (s.Type != "marriage" || s.From == null)
                    {
                        continue;
                    }

                    DateSpan end = s.To != null ? DateSpan.Of(s.To) : EarlierDeath(c, ctx.Character(s.Id));
                    spans.Add(new KeyValuePair<SpouseLink, DateSpan[]>(s, new[] { DateSpan.Of(s.From), end }));
                }

                for (int i = 0; i < spans.Count; i++)
                {
                    for (int j = i + 1; j < spans.Count; j++)
                    {
                        DateSpan[] a = spans[i].Value;
                        DateSpan[] b = spans[j].Value;
                        if (StartsBeforeEnd(a[0], b[1]) && StartsBeforeEnd(b[0], a[1]))
                        {
                            ctx.Error(c, "spouses", "marriages to '" + spans[i].Key.Id + "' and '" + spans[j].Key.Id + "' overlap (faith " + c.Faith + "; use type more_danico or an end date)");
                        }
                    }
                }
            }
        }

        private static bool StartsBeforeEnd(DateSpan start, DateSpan end)
            => start.Latest != null && (end.IsUnknown || (end.Earliest != null && start.Latest.Value < end.Earliest.Value));

        private static DateSpan EarlierDeath(CharacterRecord a, CharacterRecord? b)
        {
            DateSpan da = DateSpan.Of(a.Death);
            DateSpan db = b == null ? default : DateSpan.Of(b.Death);
            if (da.IsUnknown)
            {
                return db;
            }

            if (db.IsUnknown)
            {
                return da;
            }

            return da.Earliest != null && db.Earliest != null && db.Earliest.Value < da.Earliest.Value ? db : da;
        }
    }

    /// <summary>VAL-C11: age at marriage ≥ 12 (women) / 14 (men); a warning under 16.</summary>
    public sealed class MarriageAgeRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public MarriageAgeRule()
            : base("VAL-C11", RuleLevel.Mixed, "age at marriage is at least 12 (f) / 14 (m)")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                int min = c.Sex == Sex.Female ? 12 : 14;
                foreach (SpouseLink s in c.Spouses)
                {
                    if (s.From == null)
                    {
                        continue;
                    }

                    DateSpan b = DateSpan.Of(c.Birth);
                    DateSpan m = DateSpan.Of(s.From);
                    int? max = DateMath.MaxAge(b, m);
                    int? game = DateMath.GameAge(b, m);
                    if (max != null && max.Value < min)
                    {
                        ctx.Error(c, "spouses", "at most " + max.Value.ToString(CultureInfo.InvariantCulture) + " years old at the marriage to '" + s.Id + "' (minimum " + min.ToString(CultureInfo.InvariantCulture) + ")");
                    }
                    else if (game != null && game.Value < 16)
                    {
                        ctx.Warning(c, "spouses", game.Value.ToString(CultureInfo.InvariantCulture) + " years old at the marriage to '" + s.Id + "' by game dates (under 16)");
                    }
                }
            }
        }
    }

    /// <summary>VAL-C12: a child belongs to the father's house (12 §4.4.1; exemption flags are not in the schema yet).</summary>
    public sealed class ChildHouseRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ChildHouseRule()
            : base("VAL-C12", RuleLevel.Warning, "child belongs to the father's house")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CharacterRecord? father = ctx.Character(c.Father);
                if (father == null)
                {
                    continue;
                }

                if (father.House != null && c.House != father.House)
                {
                    ctx.Warning(c, "house", "house '" + (c.House ?? "null") + "' differs from the father's house '" + father.House + "'");
                }
                else if (father.House == null && father.Dynasty != null && c.Dynasty != father.Dynasty)
                {
                    ctx.Warning(c, "dynasty", "dynasty '" + (c.Dynasty ?? "null") + "' differs from the father's dynasty '" + father.Dynasty + "'");
                }
            }
        }
    }

    /// <summary>VAL-C13: S0–S1 characters have claims on every mandatory field (12 §4.2.2).</summary>
    public sealed class MandatoryClaimsRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public MandatoryClaimsRule()
            : base("VAL-C13", RuleLevel.Blocking, "S0–S1 have claims on all mandatory fields")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                SignificanceTier? tier = c.Significance?.Tier;
                if (tier != SignificanceTier.S0 && tier != SignificanceTier.S1)
                {
                    continue;
                }

                Require(ctx, c, "names", true);
                Require(ctx, c, "birth", true);
                Require(ctx, c, "death", c.Death != null && c.Death.Edtf.Kind != EdtfKind.Unknown);
                Require(ctx, c, "father", c.Father != null);
                Require(ctx, c, "mother", c.Mother != null);
                Require(ctx, c, "spouses", c.Spouses.Count != 0);
                CharacterStartState? s = ctx.StartState(c);
                Require(ctx, c, "start_states", s != null && s.Titles.Count != 0);
            }
        }

        private static void Require(ValidationContext ctx, CharacterRecord c, string field, bool needed)
        {
            if (needed && !ValidationContext.HasClaim(c, field))
            {
                ctx.Error(c, field, c.Significance!.Tier + " character needs a source claim on '" + field + "'");
            }
        }
    }

    /// <summary>VAL-C14: every source reference is in the closed registry.</summary>
    public sealed class SourceInRegistryRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public SourceInRegistryRule()
            : base("VAL-C14", RuleLevel.Blocking, "every source reference is in sources.yaml")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (IHistoricalRecord r in ctx.Pack.AllRecords())
            {
                foreach (Claim claim in r.Claims)
                {
                    foreach (SourceRef s in claim.Sources)
                    {
                        CheckId(ctx, r, "claims[" + claim.Field + "]", s.Src);
                    }

                    foreach (ClaimAlternative alt in claim.Alternatives)
                    {
                        foreach (SourceRef s in alt.Sources)
                        {
                            CheckId(ctx, r, "claims[" + claim.Field + "].alternatives", s.Src);
                        }
                    }
                }

                switch (r)
                {
                    case CharacterRecord c:
                        foreach (TraitBasis t in c.TraitBasis)
                        {
                            CheckId(ctx, r, "trait_basis", t.Src);
                        }

                        break;
                    case CountyRecord county:
                        CheckNames(ctx, r, county.Names);
                        CheckId(ctx, r, "center.src", county.Center?.Src);
                        break;
                    case PlaceRecord p:
                        CheckNames(ctx, r, p.Names);
                        break;
                    case BirthArrivalRecord b:
                        foreach (TraitBasis t in b.TraitBasis)
                        {
                            CheckId(ctx, r, "trait_basis", t.Src);
                        }

                        break;
                }
            }

            foreach (NameRecord n in ctx.Pack.NamePools)
            {
                foreach (SourceRef s in n.Src)
                {
                    if (s.Src.Length != 0 && !ctx.Sources.Contains(s.Src))
                    {
                        ctx.Report(DiagnosticSeverity.Error, n, "src", "source '" + s.Src + "' is not in the closed registry sources.yaml");
                    }
                }
            }
        }

        private static void CheckNames(ValidationContext ctx, IHistoricalRecord r, IReadOnlyList<PlaceName> names)
        {
            foreach (PlaceName n in names)
            {
                CheckId(ctx, r, "names", n.Src);
            }
        }

        private static void CheckId(ValidationContext ctx, IHistoricalRecord r, string field, string? src)
        {
            if (src != null && src.Length != 0 && !ctx.Sources.Contains(src))
            {
                ctx.Error(r, field, "source '" + src + "' is not in the closed registry sources.yaml");
            }
        }
    }

    /// <summary>
    /// VAL-C15: reliability C requires <c>is_assumption: true</c> (record and C-class birth/death claims).
    /// R-12 decision (12 §4.2.1): on a claim, class C is itself the assumption marker; an explicit claim
    /// <c>is_assumption</c> may mark a B-class reconstruction, but <c>false</c> on class C or <c>true</c> on
    /// class A contradicts the class and is an error.
    /// </summary>
    public sealed class ClassCAssumptionRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ClassCAssumptionRule()
            : base("VAL-C15", RuleLevel.Blocking, "reliability C implies is_assumption")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (c.Reliability == Reliability.C && !c.IsAssumption)
                {
                    ctx.Error(c, "is_assumption", "reliability C requires is_assumption: true");
                }

                foreach (Claim claim in c.Claims)
                {
                    if (claim.Reliability != Reliability.C)
                    {
                        continue;
                    }

                    HistDate? date = claim.Field == "birth" ? c.Birth : (claim.Field == "death" ? c.Death : null);
                    if (date != null && !date.IsAssumption)
                    {
                        ctx.Error(c, claim.Field + ".is_assumption", "claim on '" + claim.Field + "' has reliability C, so the date must have is_assumption: true");
                    }
                }
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                if (b.Reliability == Reliability.C && !b.IsAssumption)
                {
                    ctx.Error(b, "is_assumption", "reliability C requires is_assumption: true");
                }

                foreach (Claim claim in b.Claims)
                {
                    HistDate? date = claim.Field == "birth_window" ? b.BirthWindow : claim.Field == "birth" ? b.Birth : claim.Field == "death" ? b.Death : null;
                    if (claim.Reliability == Reliability.C && date != null && !date.IsAssumption)
                    {
                        ctx.Error(b, claim.Field + ".is_assumption", "claim on '" + claim.Field + "' has reliability C, so the date must have is_assumption: true");
                    }
                }
            }

            foreach (IHistoricalRecord r in ctx.Pack.AllRecords())
            {
                foreach (Claim claim in r.Claims)
                {
                    if (claim.IsAssumption == false && claim.Reliability == Reliability.C)
                    {
                        ctx.Error(r, "claims[" + claim.Field + "].is_assumption", "class C claim with is_assumption: false; class C is an assumption by definition (12 §4.2.1)");
                    }
                    else if (claim.IsAssumption == true && claim.Reliability == Reliability.A)
                    {
                        ctx.Error(r, "claims[" + claim.Field + "].is_assumption", "class A claim with is_assumption: true; a reconstruction is at most class B (12 §4.2.1)");
                    }
                }
            }
        }
    }

    /// <summary>VAL-C16: a date whose game value is derived (rule ≠ exact) is marked <c>is_assumption</c>.</summary>
    public sealed class DerivedDateAssumptionRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public DerivedDateAssumptionRule()
            : base("VAL-C16", RuleLevel.Blocking, "derived game dates are marked is_assumption")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                Check(ctx, c, "birth", c.Birth);
                Check(ctx, c, "death", c.Death);
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                Check(ctx, b, "birth_window", b.BirthWindow);
                Check(ctx, b, "birth", b.Birth);
                Check(ctx, b, "death", b.Death);
            }
        }

        private static void Check(ValidationContext ctx, IHistoricalRecord c, string field, HistDate? d)
        {
            if (d != null && d.Rule != DateRule.Exact && !d.IsAssumption)
            {
                ctx.Error(c, field + ".is_assumption", "rule '" + HistDate.Name(d.Rule) + "' derives the game date, so is_assumption must be true");
            }
        }
    }

    /// <summary>VAL-C18: no generated characters on day 0 (HIST-001).</summary>
    public sealed class NoGeneratedCharactersRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public NoGeneratedCharactersRule()
            : base("VAL-C18", RuleLevel.Blocking, "zero generated characters on day 0")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (c.Category == CharacterCategory.Generated)
                {
                    ctx.Error(c, "category", "generated characters are not allowed in historical data (D1, HIST-001)");
                }
            }
        }
    }

    /// <summary>VAL-C19: a character alive at the start is already born.</summary>
    public sealed class BornBeforeStartRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public BornBeforeStartRule()
            : base("VAL-C19", RuleLevel.Blocking, "age at the start date is not negative")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (!ctx.IsAliveAtStart(c))
                {
                    continue;
                }

                DateSpan b = DateSpan.Of(c.Birth);
                if (DateMath.DefinitelyBefore(start, b))
                {
                    ctx.Error(c, "birth", "marked alive at the start " + ctx.Start + " but born " + c.Birth.Edtf);
                }
                else if (DateMath.GameBefore(start, b))
                {
                    ctx.Error(c, "birth.game", "marked alive at the start " + ctx.Start + " but the game birth date is " + b.Game);
                }
            }
        }
    }

    /// <summary>VAL-C20: a minor title holder (under 16 at the start) needs a regent or guardian (no such field yet: always reported).</summary>
    public sealed class MinorHolderRule : ValidationRule
    {
        /// <summary>Age of majority used by the check.</summary>
        public const int Majority = 16;

        /// <summary>Creates the rule.</summary>
        public MinorHolderRule()
            : base("VAL-C20", RuleLevel.Warning, "minor title holders have a regent")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (!ctx.IsAliveAtStart(c) || ctx.HeldTitles(c.Id).Count == 0)
                {
                    continue;
                }

                int? age = DateMath.GameAge(DateSpan.Of(c.Birth), start);
                if (age != null && age.Value < Majority)
                {
                    ctx.Warning(c, "start_states", "title holder is " + age.Value.ToString(CultureInfo.InvariantCulture) + " at the start; record a regent or guardian");
                }
            }
        }
    }

    /// <summary>
    /// VAL-C22: a historical birth has existing parents and a birth window inside their fertile ages.
    /// For <c>births_arrivals.yaml</c> births the conditions of 12 §1.5.3 are used: within the window ± 1 year
    /// the mother can be 14–48 and the father at least 15 (game dates); the window ends after the start
    /// and its game date is at least one month after the start (12 §1.4.2); neither parent is dead before it.
    /// </summary>
    public sealed class HistoricalBirthRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public HistoricalBirthRule()
            : base("VAL-C22", RuleLevel.Blocking, "historical births have parents and a plausible window")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (c.Category != CharacterCategory.HistoricalBirth)
                {
                    continue;
                }

                DateSpan b = DateSpan.Of(c.Birth);
                if (ctx.IsAliveAtStart(c) || DateMath.DefinitelyBefore(b, start))
                {
                    ctx.Error(c, "category", "a historical birth must be born after the start date (12 §1.5.3)");
                }

                CharacterRecord? father = ctx.Character(c.Father);
                CharacterRecord? mother = ctx.Character(c.Mother);
                if (father == null || mother == null)
                {
                    ctx.Error(c, father == null ? "father" : "mother", "a historical birth needs both parents in the pack");
                    continue;
                }

                int? fatherMax = DateMath.MaxAge(DateSpan.Of(father.Birth), b);
                int? motherMax = DateMath.MaxAge(DateSpan.Of(mother.Birth), b);
                int? motherMin = DateMath.MinAge(DateSpan.Of(mother.Birth), b);
                if ((fatherMax != null && fatherMax.Value < 13) || (motherMax != null && motherMax.Value < 12) || (motherMin != null && motherMin.Value > 55))
                {
                    ctx.Error(c, "birth", "birth window " + c.Birth.Edtf + " is outside the parents' fertile ages");
                }

                if (DateMath.DefinitelyBefore(DateSpan.Of(mother.Death), b) || DateMath.DefinitelyBefore(DateSpan.Of(father.Death), b, FatherAliveAtConceptionRule.GestationDays))
                {
                    ctx.Error(c, "birth", "a parent is dead before the birth window " + c.Birth.Edtf);
                }
            }

            foreach (BirthArrivalRecord r in ctx.Pack.BirthsArrivals)
            {
                if (r.Kind == BirthArrivalKind.Birth && r.BirthWindow != null)
                {
                    CheckBirth(ctx, r, r.BirthWindow, start);
                }
            }
        }

        /// <summary>Mother's age range for a historical birth (12 §1.5.3).</summary>
        public const int MotherMinAge = 14;

        /// <summary>Mother's maximum age for a historical birth (12 §1.5.3).</summary>
        public const int MotherMaxAge = 48;

        /// <summary>Father's minimum age for a historical birth (12 §1.5.3).</summary>
        public const int FatherMinAge = 15;

        private static void CheckBirth(ValidationContext ctx, BirthArrivalRecord r, HistDate window, DateSpan start)
        {
            DateSpan w = DateSpan.Of(window);
            if (DateMath.DefinitelyBefore(w, start))
            {
                ctx.Error(r, "birth_window", "birth window " + window.Edtf + " ends before the start " + ctx.Start + ": a person born before the start is a day-0 character");
            }
            else if (w.Game != null && w.Game.Value < OneMonthAfter(ctx.Start))
            {
                ctx.Error(r, "birth_window.game", "game birth date " + w.Game + " is earlier than one month after the start (12 §1.4.2)");
            }

            PersonDates? father = ctx.Person(r.Father);
            PersonDates? mother = ctx.Person(r.Mother);
            if (father == null || mother == null)
            {
                ctx.Error(r, father == null ? "father" : "mother", "a historical birth needs both parents in the pack (characters.yaml or births_arrivals.yaml)");
                return;
            }

            GameDate? lo = DateMath.EarliestOrGame(w)?.AddYears(-1);
            GameDate? hi = DateMath.LatestOrGame(w)?.AddYears(1);
            GameDate? mb = mother.Birth?.Game;
            GameDate? fb = father.Birth?.Game;
            if (lo != null && hi != null && mb != null && (hi.Value < mb.Value.AddYears(MotherMinAge) || lo.Value >= mb.Value.AddYears(MotherMaxAge + 1)))
            {
                ctx.Error(r, "birth_window", "mother '" + r.Mother + "' (born " + mb + ") is outside 14–48 years for the whole window " + window.Edtf + " ± 1 year (12 §1.5.3)");
            }

            if (hi != null && fb != null && hi.Value < fb.Value.AddYears(FatherMinAge))
            {
                ctx.Error(r, "birth_window", "father '" + r.Father + "' (born " + fb + ") is under 15 for the whole window " + window.Edtf + " ± 1 year (12 §1.5.3)");
            }

            if (DateMath.DefinitelyBefore(DateSpan.Of(mother.Death), w) || DateMath.DefinitelyBefore(DateSpan.Of(father.Death), w, FatherAliveAtConceptionRule.GestationDays))
            {
                ctx.Error(r, "birth_window", "a parent is dead before the birth window " + window.Edtf);
            }
        }

        private static GameDate OneMonthAfter(GameDate d)
        {
            int y = d.Year;
            int m = d.Month + 1;
            if (m > 12)
            {
                m = 1;
                y++;
            }

            return GameDate.FromYmd(y, m, Math.Min(d.Day, GameDate.DaysInMonth(y, m)));
        }
    }

    /// <summary>VAL-C24: possible duplicate (same Russian name, same father, birth ± 2 years).</summary>
    public sealed class DuplicateCharacterRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public DuplicateCharacterRule()
            : base("VAL-C24", RuleLevel.Warning, "no likely duplicate characters")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            IReadOnlyList<CharacterRecord> all = ctx.Pack.Characters;
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                {
                    CharacterRecord a = all[i];
                    CharacterRecord b = all[j];
                    if (a.Names.Ru.Length == 0 || a.Names.Ru != b.Names.Ru || a.Father != b.Father)
                    {
                        continue;
                    }

                    GameDate? ga = a.Birth.Game;
                    GameDate? gb = b.Birth.Game;
                    bool close = ga == null || gb == null || Math.Abs(ga.Value.Year - gb.Value.Year) <= 2;
                    if (close)
                    {
                        ctx.Warning(b, "names", "possible duplicate of '" + a.Id + "' (same name, father and birth ± 2 years)");
                    }
                }
            }
        }
    }

    /// <summary>VAL-C25: date values in claims (birth/death and alternatives) are valid EDTF and agree with the record.</summary>
    public sealed class ClaimDateParsesRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ClaimDateParsesRule()
            : base("VAL-C25", RuleLevel.Blocking, "EDTF values parse")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CheckClaims(ctx, c, field => field == "birth" ? c.Birth : field == "death" ? c.Death : null, "birth", "death");
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                CheckClaims(ctx, b, field => field == "birth_window" ? b.BirthWindow : field == "birth" ? b.Birth : field == "death" ? b.Death : null, "birth_window", "birth", "death");
            }
        }

        private static void CheckClaims(ValidationContext ctx, IHistoricalRecord c, Func<string, HistDate?> dateOf, params string[] dateFields)
        {
            foreach (Claim claim in c.Claims)
            {
                if (Array.IndexOf(dateFields, claim.Field) < 0)
                {
                    continue;
                }

                HistDate? recordDate = dateOf(claim.Field);
                if (claim.Value != null)
                {
                    if (!EdtfParser.TryParse(claim.Value, out EdtfDate? parsed, out string? error))
                    {
                        ctx.Error(c, "claims[" + claim.Field + "].value", "EDTF does not parse: " + error);
                    }
                    else if (recordDate != null && parsed!.Normalized != recordDate.Edtf.Normalized)
                    {
                        ctx.Warning(c, "claims[" + claim.Field + "].value", "claim value '" + parsed.Normalized + "' differs from the record date '" + recordDate.Edtf.Normalized + "'");
                    }
                }

                foreach (ClaimAlternative alt in claim.Alternatives)
                {
                    if (alt.Value != null && !EdtfParser.TryParse(alt.Value, out _, out string? altError))
                    {
                        ctx.Error(c, "claims[" + claim.Field + "].alternatives", "EDTF does not parse: " + altError);
                    }
                }
            }
        }
    }

    /// <summary>VAL-C26: game dates lie inside their EDTF bounds.</summary>
    public sealed class GameDateInsideEdtfRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public GameDateInsideEdtfRule()
            : base("VAL-C26", RuleLevel.Blocking, "game date inside the EDTF interval")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                Check(ctx, c, "birth", c.Birth);
                Check(ctx, c, "death", c.Death);
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                Check(ctx, b, "birth_window", b.BirthWindow);
                Check(ctx, b, "birth", b.Birth);
                Check(ctx, b, "death", b.Death);
            }
        }

        private static void Check(ValidationContext ctx, IHistoricalRecord c, string field, HistDate? d)
        {
            if (d?.Game != null && !d.Edtf.Contains(d.Game.Value))
            {
                ctx.Error(c, field + ".game", "game date " + d.Game + " lies outside EDTF '" + d.Edtf.Normalized + "'");
            }
        }
    }
}
