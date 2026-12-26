using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Validation.Rules
{
    /// <summary>VAL-P02: every county lies in exactly one de jure duchy of the pack era; assignments agree.</summary>
    public sealed class CountyInOneDuchyRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public CountyInOneDuchyRule()
            : base("VAL-P02", RuleLevel.Blocking, "each county in exactly one de jure duchy per era")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                int entries = 0;
                foreach (EraValue<string?> e in c.DejureParent)
                {
                    if (e.Era == ctx.Era)
                    {
                        entries++;
                    }
                }

                string? parent = ctx.DejureParentOf(c.Id);
                TitleRecord? duchy = ctx.Title(parent);
                if (entries > 1)
                {
                    ctx.Error(c, "dejure_parent." + ctx.Era, "county lists " + entries.ToString(CultureInfo.InvariantCulture) + " de jure parents for one era");
                }
                else if (parent == null)
                {
                    ctx.Error(c, "dejure_parent." + ctx.Era, "county has no de jure duchy in era " + ctx.Era);
                }
                else if (duchy != null && duchy.Rank != TitleRank.Duchy)
                {
                    ctx.Error(c, "dejure_parent." + ctx.Era, "de jure parent '" + parent + "' is a " + duchy.Rank + ", not a duchy");
                }

                AssignmentRecord? a = ctx.AssignmentOf(c.Id);
                if (a?.DejureDuchy != null && parent != null && a.DejureDuchy != parent)
                {
                    ctx.Error(a, "dejure_duchy", "assignment says '" + a.DejureDuchy + "' but the county's de jure parent is '" + parent + "'");
                }
            }
        }
    }

    /// <summary>VAL-P03: every county has exactly one start assignment for the pack era.</summary>
    public sealed class CountyAssignedRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public CountyAssignedRule()
            : base("VAL-P03", RuleLevel.Blocking, "each county assigned at the start")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                if (ctx.AssignmentOf(c.Id) == null)
                {
                    ctx.Error(c, "assignment", "county has no start assignment for era " + ctx.Era + " (holder, held_by_liege or unorganized)");
                }
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (AssignmentRecord a in ctx.Pack.Assignments)
            {
                if (a.County.Length != 0 && !seen.Add(a.County))
                {
                    ctx.Error(a, "county", "county '" + a.County + "' is assigned twice");
                }

                int modes = (a.Holder != null ? 1 : 0) + (a.HeldByLiege ? 1 : 0) + (a.Unorganized ? 1 : 0);
                if (modes != 1)
                {
                    ctx.Error(a, "holder", "exactly one of holder, held_by_liege: true, unorganized: true must be given");
                }
                else if (a.HeldByLiege && a.Liege == null)
                {
                    ctx.Error(a, "liege", "held_by_liege: true requires a liege");
                }
            }
        }
    }

    /// <summary>VAL-P04: a county centre is backed by a claim (a missing centre is a warning).</summary>
    public sealed class CountyCenterClaimRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public CountyCenterClaimRule()
            : base("VAL-P04", RuleLevel.Blocking, "county centre has a claim")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                if (c.Center == null)
                {
                    ctx.Warning(c, "center", "county has no centre yet (12 §3.5 R1, R9): the historian chooses it");
                }
                else if (!ValidationContext.HasClaim(c, "center"))
                {
                    ctx.Error(c, "center", "county centre needs a source claim (field: center)");
                }
            }
        }
    }

    /// <summary>VAL-P06: counties have a period name and titles a name for the pack era (E for strict regions, W elsewhere).</summary>
    public sealed class PeriodNameRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public PeriodNameRule()
            : base("VAL-P06", RuleLevel.Mixed, "period name for every era")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            bool strict = false;
            foreach (string r in ctx.Options.StrictNameRegions)
            {
                strict |= r == ctx.Pack.Manifest.Region;
            }

            DiagnosticSeverity severity = strict ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning;
            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                if (!HasPeriodName(c.Names))
                {
                    ctx.Report(severity, c, "names", "county has no period (non-modern) name");
                }
            }

            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                EraName? n = NameForEra(t, ctx.Era);
                if (n == null || n.Ru.Length == 0)
                {
                    ctx.Report(severity, t, "names_by_era", "title has no name for era " + ctx.Era);
                }
            }
        }

        internal static bool HasPeriodName(IReadOnlyList<PlaceName> names)
        {
            foreach (PlaceName n in names)
            {
                if (!n.Modern && n.Lang != "ru" && n.Lang != "en")
                {
                    return true;
                }
            }

            return false;
        }

        internal static EraName? NameForEra(TitleRecord t, string era)
        {
            foreach (EraName n in t.NamesByEra)
            {
                if (n.Era == era)
                {
                    return n;
                }
            }

            return null;
        }
    }

    /// <summary>VAL-P07: period forms are complete (places have one; period names have a Russian rendering; real titles have a period form).</summary>
    public sealed class PeriodFormMissingRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public PeriodFormMissingRule()
            : base("VAL-P07", RuleLevel.Warning, "period form present (period_name_missing)")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (PlaceRecord p in ctx.Pack.Places)
            {
                if (!PeriodNameRule.HasPeriodName(p.Names))
                {
                    ctx.Warning(p, "names", "period_name_missing: place has only modern names");
                }
            }

            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                foreach (PlaceName n in c.Names)
                {
                    if (n.Modern || n.Lang == "ru" || n.Lang == "en" || HasRuPeriod(c, n.Lang))
                    {
                        continue;
                    }

                    ctx.Warning(c, "ru_period", "no Russian rendering for the period language '" + n.Lang + "' (12 §3.6.3)");
                    break;
                }
            }

            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                EraName? n = PeriodNameRule.NameForEra(t, ctx.Era);
                if (n != null && n.Period == null && !t.GameConstruct)
                {
                    ctx.Warning(t, "names_by_era." + ctx.Era + ".period", "period_name_missing: no period form of the title name");
                }
            }
        }

        private static bool HasRuPeriod(CountyRecord c, string lang)
        {
            foreach (LocalizedText t in c.RuPeriod)
            {
                if (t.Lang == lang)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>VAL-P08: cultures, faiths and terrains come from the reference lists.</summary>
    public sealed class ReferenceListsRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ReferenceListsRule()
            : base("VAL-P08", RuleLevel.Blocking, "culture, faith and terrain from reference lists")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CheckCultureFaith(ctx, c, c.Culture, c.Faith);
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                CheckCultureFaith(ctx, b, b.Culture, b.Faith);
                if (b.Culture == null || b.Faith == null)
                {
                    ctx.Error(b, b.Culture == null ? "culture" : "faith", "a historical birth or arrival needs culture and faith (12 §1.5.4: region, culture and faith gate the arrival)");
                }
            }

            foreach (NameRecord n in ctx.Pack.NamePools)
            {
                if (n.Culture.Length != 0 && !ctx.IsKnownCulture(n.Culture))
                {
                    ctx.Report(DiagnosticSeverity.Error, n, "culture", "unknown culture '" + n.Culture + "'");
                }
            }

            foreach (AssignmentRecord a in ctx.Pack.Assignments)
            {
                CheckCultureFaith(ctx, a, a.Culture, a.Faith);
                if (a.Culture == null)
                {
                    ctx.Error(a, "culture", "assignment needs the county culture");
                }

                if (a.Faith == null)
                {
                    ctx.Error(a, "faith", "assignment needs the county faith");
                }
            }

            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                if (c.Terrain != null && !ctx.IsKnownTerrain(c.Terrain))
                {
                    ctx.Error(c, "terrain", "unknown terrain '" + c.Terrain + "' (11 §4.3)");
                }

                if (c.DensityClass != null && !Contains(ReferenceData.DensityClasses, c.DensityClass))
                {
                    ctx.Error(c, "density_class", "unknown density class '" + c.DensityClass + "' (high, medium, low)");
                }
            }
        }

        private static void CheckCultureFaith(ValidationContext ctx, IHistoricalRecord r, string? culture, string? faith)
        {
            if (culture != null && !ctx.IsKnownCulture(culture))
            {
                ctx.Error(r, "culture", "unknown culture '" + culture + "'");
            }

            if (faith != null && !ctx.IsKnownFaith(faith))
            {
                ctx.Error(r, "faith", "unknown faith '" + faith + "'");
            }
        }

        private static bool Contains(IReadOnlyList<string> list, string value)
        {
            foreach (string s in list)
            {
                if (s == value)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>VAL-P09: holy sites name known faiths and holy-site places lie in existing counties.</summary>
    public sealed class HolySiteRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public HolySiteRule()
            : base("VAL-P09", RuleLevel.Blocking, "holy sites point to existing counties and faiths")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                foreach (string f in c.HolySiteOf)
                {
                    if (!ctx.IsKnownFaith(f))
                    {
                        ctx.Error(c, "holy_site_of", "unknown faith '" + f + "'");
                    }
                }
            }

            foreach (PlaceRecord p in ctx.Pack.Places)
            {
                if (p.Type == PlaceType.HolySite && ctx.County(p.County) == null)
                {
                    ctx.Error(p, "county", "holy site must lie in an existing county");
                }
            }
        }
    }

    /// <summary>VAL-P10: a county has 3–5 holding slots.</summary>
    public sealed class HoldingSlotsRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public HoldingSlotsRule()
            : base("VAL-P10", RuleLevel.Blocking, "3–5 holding slots")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (AssignmentRecord a in ctx.Pack.Assignments)
            {
                if (a.Holdings.Count < 3 || a.Holdings.Count > 5)
                {
                    ctx.Error(a, "holdings", "a county has 3–5 holding slots, got " + a.Holdings.Count.ToString(CultureInfo.InvariantCulture));
                }
            }
        }
    }
}
