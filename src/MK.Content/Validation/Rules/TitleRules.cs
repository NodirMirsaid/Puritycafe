using System;
using System.Collections.Generic;
using MK.Content.Model;

namespace MK.Content.Validation.Rules
{
    /// <summary>VAL-T01: a de jure parent exists and has a higher rank (titles and counties).</summary>
    public sealed class DejureParentRankRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public DejureParentRankRule()
            : base("VAL-T01", RuleLevel.Blocking, "de jure parent exists and is higher in rank")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                Check(ctx, t, t.Rank, t.DejureParent);
            }

            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                Check(ctx, c, TitleRank.County, c.DejureParent);
            }
        }

        private static void Check(ValidationContext ctx, IHistoricalRecord r, TitleRank rank, IReadOnlyList<EraValue<string?>> parents)
        {
            foreach (EraValue<string?> p in parents)
            {
                if (p.Value == null)
                {
                    continue;
                }

                TitleRecord? parent = ctx.Title(p.Value);
                if (parent == null)
                {
                    ctx.Error(r, "dejure_parent." + p.Era, "unknown de jure parent '" + p.Value + "'");
                }
                else if (parent.Rank <= rank)
                {
                    ctx.Error(r, "dejure_parent." + p.Era, "de jure parent '" + p.Value + "' (" + parent.Rank + ") must be higher than " + rank);
                }
            }
        }
    }

    /// <summary>VAL-T02: no cycles in the de jure hierarchy of any era.</summary>
    public sealed class DejureCycleRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public DejureCycleRule()
            : base("VAL-T02", RuleLevel.Blocking, "no cycles in the de jure hierarchy")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                foreach (EraValue<string?> start in t.DejureParent)
                {
                    var seen = new HashSet<string>(StringComparer.Ordinal) { t.Id };
                    string? cur = start.Value;
                    while (cur != null)
                    {
                        if (!seen.Add(cur))
                        {
                            if (cur == t.Id)
                            {
                                ctx.Error(t, "dejure_parent." + start.Era, "de jure chain returns to '" + t.Id + "' (cycle)");
                            }

                            break;
                        }

                        cur = ParentInEra(ctx.Title(cur), start.Era);
                    }
                }
            }
        }

        private static string? ParentInEra(TitleRecord? t, string era)
        {
            if (t == null)
            {
                return null;
            }

            foreach (EraValue<string?> p in t.DejureParent)
            {
                if (p.Era == era)
                {
                    return p.Value;
                }
            }

            return null;
        }
    }

    /// <summary>VAL-T03: holder history of one title has no overlapping tenures (except <c>co_ruler</c>).</summary>
    public sealed class TenureOverlapRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public TenureOverlapRule()
            : base("VAL-T03", RuleLevel.Blocking, "holder history without overlaps")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                IReadOnlyList<TitleTenure> h = t.HolderHistory;
                for (int i = 0; i < h.Count; i++)
                {
                    for (int j = i + 1; j < h.Count; j++)
                    {
                        if (h[i].CoRuler || h[j].CoRuler)
                        {
                            continue;
                        }

                        if (Overlap(h[i], h[j]))
                        {
                            ctx.Error(t, "holder_history", "tenures of '" + h[i].Holder + "' and '" + h[j].Holder + "' overlap (mark co_ruler: true for joint rule)");
                        }
                    }
                }
            }
        }

        private static bool Overlap(TitleTenure a, TitleTenure b)
            => StartsBeforeEnd(DateSpan.Of(a.From), b.To) && StartsBeforeEnd(DateSpan.Of(b.From), a.To);

        private static bool StartsBeforeEnd(DateSpan from, Dates.EdtfDate? to)
        {
            if (from.Latest == null)
            {
                return false; // unknown start: cannot prove an overlap
            }

            if (to == null || to.Kind == Dates.EdtfKind.Unknown)
            {
                return true; // open tenure
            }

            return to.Earliest != null && from.Latest.Value < to.Earliest.Value;
        }
    }

    /// <summary>VAL-T04: a holder is alive during the whole tenure.</summary>
    public sealed class TenureHolderAliveRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public TenureHolderAliveRule()
            : base("VAL-T04", RuleLevel.Blocking, "holder alive during the tenure")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                foreach (TitleTenure h in t.HolderHistory)
                {
                    CharacterRecord? c = ctx.Character(h.Holder);
                    if (c == null)
                    {
                        continue; // VAL-M02
                    }

                    DateSpan birth = DateSpan.Of(c.Birth);
                    DateSpan death = DateSpan.Of(c.Death);
                    DateSpan from = DateSpan.Of(h.From);
                    if (DateMath.DefinitelyBefore(from, birth))
                    {
                        ctx.Error(t, "holder_history", "'" + c.Id + "' is born " + c.Birth.Edtf + ", after the tenure start " + h.From);
                    }

                    if (DateMath.DefinitelyBefore(death, from))
                    {
                        ctx.Error(t, "holder_history", "'" + c.Id + "' died " + c.Death!.Edtf + ", before the tenure start " + h.From);
                    }

                    if (h.To != null && h.To.Kind != Dates.EdtfKind.Unknown && DateMath.DefinitelyBefore(death, DateSpan.Of(h.To)))
                    {
                        ctx.Error(t, "holder_history", "'" + c.Id + "' died " + c.Death!.Edtf + ", before the tenure end " + h.To);
                    }
                    else if (h.To == null && DateMath.DefinitelyBefore(death, start))
                    {
                        ctx.Error(t, "holder_history", "open tenure of '" + c.Id + "', who died " + c.Death!.Edtf + " before the start " + ctx.Start);
                    }
                }
            }
        }
    }

    /// <summary>VAL-T05: a liege ranks at least as high as the vassal (by titles held at the start).</summary>
    public sealed class LiegeRankRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public LiegeRankRule()
            : base("VAL-T05", RuleLevel.Warning, "liege rank ≥ vassal rank")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CharacterStartState? s = ctx.StartState(c);
                if (s?.Liege != null)
                {
                    Compare(ctx, c, "start_states." + ctx.Era + ".liege", c.Id, s.Liege);
                }
            }

            foreach (AssignmentRecord a in ctx.Pack.Assignments)
            {
                if (a.Holder != null && a.Liege != null)
                {
                    Compare(ctx, a, "liege", a.Holder, a.Liege);
                }
            }
        }

        private static void Compare(ValidationContext ctx, IHistoricalRecord r, string field, string vassal, string liege)
        {
            TitleRank? vr = ctx.HighestRank(vassal);
            TitleRank? lr = ctx.HighestRank(liege);
            if (vr != null && (lr == null || lr.Value < vr.Value))
            {
                ctx.Warning(r, field, "liege '" + liege + "' (" + (lr?.ToString() ?? "landless") + ") ranks below vassal '" + vassal + "' (" + vr + ")");
            }
        }
    }

    /// <summary>VAL-T06: the capital of a title lies inside its de jure territory.</summary>
    public sealed class CapitalInsideTerritoryRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public CapitalInsideTerritoryRule()
            : base("VAL-T06", RuleLevel.Blocking, "capital inside the de jure territory")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                if (t.Capital == null || ctx.County(t.Capital) == null)
                {
                    continue; // missing capital is allowed; unknown county is VAL-M02
                }

                bool inside = false;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                string? cur = ctx.DejureParentOf(t.Capital);
                while (cur != null && seen.Add(cur))
                {
                    if (cur == t.Id)
                    {
                        inside = true;
                        break;
                    }

                    cur = ctx.DejureParentOf(cur);
                }

                if (!inside)
                {
                    ctx.Error(t, "capital", "capital '" + t.Capital + "' is not inside the de jure territory of '" + t.Id + "' in era " + ctx.Era);
                }
            }
        }
    }

    /// <summary>VAL-T07: <c>exists</c> flags agree with start holdings (a non-existent title has no holder; every title declares the pack era).</summary>
    public sealed class ExistsFlagRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ExistsFlagRule()
            : base("VAL-T07", RuleLevel.Blocking, "exists flags agree with holdings")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                bool? exists = ctx.ExistsInEra(t);
                string? holder = ctx.HolderOf(t.Id);
                if (exists == null)
                {
                    ctx.Error(t, "exists", "no exists flag for era " + ctx.Era);
                }
                else if (!exists.Value && holder != null)
                {
                    ctx.Error(t, "exists." + ctx.Era, "title does not exist in " + ctx.Era + " but '" + holder + "' holds it at the start");
                }
            }

            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CharacterStartState? s = ctx.StartState(c);
                if (s == null)
                {
                    continue;
                }

                foreach (TitleHolding h in s.Titles)
                {
                    AssignmentRecord? a = ctx.AssignmentOf(h.Title);
                    if (ctx.County(h.Title) != null && a != null && a.Holder != c.Id)
                    {
                        ctx.Error(c, "start_states." + ctx.Era + ".titles", "holds county '" + h.Title + "' but its assignment names '" + (a.Holder ?? "no holder") + "'");
                    }
                }
            }
        }
    }

    /// <summary>VAL-T08: an existing (non-construct) title has a holder at the start.</summary>
    public sealed class ExistingTitleHeldRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ExistingTitleHeldRule()
            : base("VAL-T08", RuleLevel.Blocking, "existing titles have a holder")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                if (ctx.ExistsInEra(t) != true || t.GameConstruct)
                {
                    continue;
                }

                string? holder = ctx.HolderOf(t.Id);
                if (holder == null)
                {
                    ctx.Error(t, "exists." + ctx.Era, "title exists in " + ctx.Era + " but nobody holds it at the start (add start_states titles or set exists: false)");
                }
            }
        }
    }

    /// <summary>
    /// VAL-M10 (MK, review A-REV): the start holder of a title (start_states, used by the day-0 loader) agrees
    /// with the title's <c>holder_history</c>. A contradiction would load silently with whichever field the
    /// loader reads, so it blocks. A title without history is not checked here (VAL-M05 covers sourcing).
    /// </summary>
    public sealed class StartHolderMatchesHistoryRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public StartHolderMatchesHistoryRule()
            : base("VAL-M10", RuleLevel.Blocking, "start holders agree with holder_history")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var start = new DateSpan(ctx.Start, ctx.Start, ctx.Start);
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                if (t.HolderHistory.Count == 0)
                {
                    continue;
                }

                string? holder = ctx.HolderOf(t.Id);
                bool holderMayHold = false;
                string? certainHolder = null;
                foreach (TitleTenure h in t.HolderHistory)
                {
                    DateSpan from = DateSpan.Of(h.From);
                    DateSpan to = DateSpan.Of(h.To);
                    bool mayCover = !DateMath.DefinitelyBefore(start, from) && (h.To == null || !DateMath.DefinitelyBefore(to, start));
                    if (!mayCover)
                    {
                        continue;
                    }

                    if (holder != null && string.Equals(h.Holder, holder, StringComparison.Ordinal))
                    {
                        holderMayHold = true;
                    }

                    // The tenure certainly covers the start: it began on or before it and has not ended before it.
                    bool certain = h.From != null && from.Latest != null && from.Latest.Value <= ctx.Start
                        && (h.To == null || (to.Earliest != null && to.Earliest.Value >= ctx.Start));
                    if (certain && certainHolder == null)
                    {
                        certainHolder = h.Holder;
                    }
                }

                if (holder != null && !holderMayHold)
                {
                    ctx.Error(t, "holder_history", "start_states give the title to '" + holder + "', but no tenure of '" + holder + "' in holder_history covers the start " + ctx.Start);
                }
                else if (holder == null && certainHolder != null)
                {
                    ctx.Error(t, "holder_history", "holder_history has '" + certainHolder + "' holding the title on " + ctx.Start + ", but no start_states entry gives it to anybody");
                }
            }
        }
    }
}
