using System;
using System.Collections.Generic;
using MK.Content.Loading;
using MK.Content.Model;

namespace MK.Content.Validation.Rules
{
    /// <summary>VAL-M01 (MK): IDs are well formed, carry the type prefix and are unique in the pack.</summary>
    public sealed class UniqueIdRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public UniqueIdRule()
            : base("VAL-M01", RuleLevel.Blocking, "IDs are well formed and unique")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            var seen = new Dictionary<string, IHistoricalRecord>(StringComparer.Ordinal);
            foreach (IHistoricalRecord r in ctx.Pack.AllRecords())
            {
                if (r is AssignmentRecord || r is AdjacencyRecord || r.Id.Length == 0)
                {
                    continue;
                }

                string prefix = Prefix(r);
                if (!r.Id.StartsWith(prefix, StringComparison.Ordinal) || !IsSnake(r.Id.Substring(prefix.Length)))
                {
                    ctx.Error(r, "id", "id '" + r.Id + "' must be '" + prefix + "<lower_snake_case>'");
                }

                if (seen.TryGetValue(r.Id, out IHistoricalRecord? first))
                {
                    ctx.Error(r, "id", "duplicate id '" + r.Id + "' (first at " + first.Origin + ")");
                }
                else
                {
                    seen.Add(r.Id, r);
                }
            }
        }

        private static string Prefix(IHistoricalRecord r)
        {
            switch (r)
            {
                case CharacterRecord _: return "ch.";
                case BirthArrivalRecord _: return "ch.";
                case DynastyRecord _: return "dyn.";
                case HouseRecord _: return "house.";
                case CountyRecord _: return "cty.";
                case PlaceRecord _: return "plc.";
                case TitleRecord t:
                    switch (t.Rank)
                    {
                        case TitleRank.Barony: return "bar.";
                        case TitleRank.Duchy: return "dch.";
                        case TitleRank.Kingdom: return "kgd.";
                        case TitleRank.Empire: return "emp.";
                        default: return "cty.";
                    }

                default: return string.Empty;
            }
        }

        private static bool IsSnake(string s)
        {
            if (s.Length == 0 || !(s[0] >= 'a' && s[0] <= 'z'))
            {
                return false;
            }

            foreach (char c in s)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>VAL-M02 (MK): every reference (kin, house, dynasty, liege, court, location, titles, centres) resolves.</summary>
    public sealed class ReferencesResolveRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ReferencesResolveRule()
            : base("VAL-M02", RuleLevel.Blocking, "references resolve (characters, dynasties, houses, titles, counties, places)")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                Char(ctx, c, "father", c.Father);
                Char(ctx, c, "mother", c.Mother);
                foreach (SpouseLink s in c.Spouses)
                {
                    Char(ctx, c, "spouses", s.Id);
                }

                if (c.House != null && ctx.House(c.House) == null)
                {
                    ctx.Error(c, "house", "unknown house '" + c.House + "'");
                }

                if (c.Dynasty != null && ctx.Dynasty(c.Dynasty) == null)
                {
                    ctx.Error(c, "dynasty", "unknown dynasty '" + c.Dynasty + "'");
                }

                foreach (CharacterStartState s in c.StartStates)
                {
                    Char(ctx, c, "start_states." + s.Era + ".liege", s.Liege);
                    Char(ctx, c, "start_states." + s.Era + ".court", s.Court);
                    if (s.Location != null && ctx.County(s.Location) == null)
                    {
                        ctx.Error(c, "start_states." + s.Era + ".location", "unknown county '" + s.Location + "'");
                    }

                    foreach (TitleHolding h in s.Titles)
                    {
                        if (ctx.RankOf(h.Title) == null)
                        {
                            ctx.Error(c, "start_states." + s.Era + ".titles", "unknown title '" + h.Title + "'");
                        }
                    }
                }
            }

            foreach (DynastyRecord d in ctx.Pack.Dynasties)
            {
                if (!d.FounderLegendary)
                {
                    Char(ctx, d, "founder", d.Founder);
                }
            }

            foreach (HouseRecord h in ctx.Pack.Houses)
            {
                if (ctx.Dynasty(h.Dynasty) == null)
                {
                    ctx.Error(h, "dynasty", "unknown dynasty '" + h.Dynasty + "'");
                }

                Char(ctx, h, "founder", h.Founder);
                if (h.ParentHouse != null && ctx.House(h.ParentHouse) == null)
                {
                    ctx.Error(h, "parent_house", "unknown house '" + h.ParentHouse + "'");
                }
            }

            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                if (t.Capital != null && ctx.County(t.Capital) == null)
                {
                    ctx.Error(t, "capital", "unknown county '" + t.Capital + "'");
                }

                foreach (TitleTenure h in t.HolderHistory)
                {
                    Char(ctx, t, "holder_history", h.Holder);
                }
            }

            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                if (c.Center?.Place != null && ctx.Place(c.Center.Place) == null)
                {
                    ctx.Error(c, "center.place", "unknown place '" + c.Center.Place + "'");
                }
            }

            foreach (PlaceRecord p in ctx.Pack.Places)
            {
                if (p.County != null && ctx.County(p.County) == null)
                {
                    ctx.Error(p, "county", "unknown county '" + p.County + "'");
                }
            }

            foreach (AssignmentRecord a in ctx.Pack.Assignments)
            {
                if (ctx.County(a.County) == null)
                {
                    ctx.Error(a, "county", "unknown county '" + a.County + "'");
                }

                Char(ctx, a, "holder", a.Holder);
                Char(ctx, a, "liege", a.Liege);
                if (a.DejureDuchy != null && ctx.Title(a.DejureDuchy) == null)
                {
                    ctx.Error(a, "dejure_duchy", "unknown title '" + a.DejureDuchy + "'");
                }
            }

            foreach (BirthArrivalRecord b in ctx.Pack.BirthsArrivals)
            {
                Person(ctx, b, "father", b.Father);
                Person(ctx, b, "mother", b.Mother);
                if (b.House != null && ctx.House(b.House) == null)
                {
                    ctx.Error(b, "house", "unknown house '" + b.House + "'");
                }

                if (b.Dynasty != null && ctx.Dynasty(b.Dynasty) == null)
                {
                    ctx.Error(b, "dynasty", "unknown dynasty '" + b.Dynasty + "'");
                }

                if (b.Location != null && ctx.County(b.Location) == null)
                {
                    ctx.Error(b, "location", "unknown county '" + b.Location + "'");
                }

                foreach (string companion in b.ArrivesWith?.Companions ?? new string[0])
                {
                    if (ctx.BirthArrival(companion)?.Kind != BirthArrivalKind.Arrival)
                    {
                        ctx.Error(b, "arrives_with.companions", "'" + companion + "' is not an arrival in births_arrivals.yaml");
                    }
                }
            }
        }

        private static void Person(ValidationContext ctx, IHistoricalRecord r, string field, string? id)
        {
            if (id != null && id.Length != 0 && ctx.Person(id) == null)
            {
                ctx.Error(r, field, "unknown character '" + id + "' (characters.yaml or births_arrivals.yaml)");
            }
        }

        private static void Char(ValidationContext ctx, IHistoricalRecord r, string field, string? id)
        {
            if (id != null && id.Length != 0 && ctx.Character(id) == null)
            {
                ctx.Error(r, field, "unknown character '" + id + "'");
            }
        }
    }

    /// <summary>
    /// VAL-M03 (MK): review status is consistent: AI drafts name their author agent, signed/locked records
    /// name the historian and date; disputed records are reported.
    /// </summary>
    public sealed class ReviewStatusRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public ReviewStatusRule()
            : base("VAL-M03", RuleLevel.Blocking, "review status is valid")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (IHistoricalRecord r in ctx.Pack.AllRecords())
            {
                ReviewInfo rv = r.Review;
                switch (rv.State)
                {
                    case ReviewState.AiDraft:
                        if (rv.AuthoredBy == null || !rv.AuthoredBy.StartsWith("agent:", StringComparison.Ordinal))
                        {
                            ctx.Error(r, "review.authored_by", "ai_draft records must name the authoring agent (authored_by: \"agent:<name>\")");
                        }

                        break;
                    case ReviewState.Signed:
                    case ReviewState.Locked:
                        if (string.IsNullOrEmpty(rv.Historian) || string.IsNullOrEmpty(rv.SignedAt))
                        {
                            ctx.Error(r, "review.historian", rv.State + " records need historian and signed_at");
                        }

                        break;
                    case ReviewState.Disputed:
                        ctx.Warning(r, "review.state", "disputed record: it is not used until the dispute is resolved");
                        break;
                }
            }

            foreach (NameRecord n in ctx.Pack.NamePools)
            {
                ReviewInfo rv = n.Review;
                if (rv.State == ReviewState.AiDraft && (rv.AuthoredBy == null || !rv.AuthoredBy.StartsWith("agent:", StringComparison.Ordinal)))
                {
                    ctx.Report(DiagnosticSeverity.Error, n, "review.authored_by", "ai_draft records must name the authoring agent (authored_by: \"agent:<name>\")");
                }
                else if ((rv.State == ReviewState.Signed || rv.State == ReviewState.Locked) && (string.IsNullOrEmpty(rv.Historian) || string.IsNullOrEmpty(rv.SignedAt)))
                {
                    ctx.Report(DiagnosticSeverity.Error, n, "review.historian", rv.State + " records need historian and signed_at");
                }
            }
        }
    }

    /// <summary>VAL-M04 (MK): certainty class (A/B/C) is present on tenures, marriages and period names.</summary>
    public sealed class CertaintyClassRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public CertaintyClassRule()
            : base("VAL-M04", RuleLevel.Blocking, "certainty class present on tenures, marriages and period names")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (TitleRecord t in ctx.Pack.Titles)
            {
                foreach (TitleTenure h in t.HolderHistory)
                {
                    if (h.Reliability == null)
                    {
                        ctx.Error(t, "holder_history", "tenure of '" + h.Holder + "' has no reliability (A/B/C)");
                    }
                }
            }

            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                foreach (SpouseLink s in c.Spouses)
                {
                    if (s.Reliability == null)
                    {
                        ctx.Error(c, "spouses", "link to '" + s.Id + "' has no reliability (A/B/C)");
                    }
                }
            }

            foreach (CountyRecord c in ctx.Pack.Counties)
            {
                Names(ctx, c, c.Names);
            }

            foreach (PlaceRecord p in ctx.Pack.Places)
            {
                Names(ctx, p, p.Names);
            }
        }

        private static void Names(ValidationContext ctx, IHistoricalRecord r, IReadOnlyList<PlaceName> names)
        {
            foreach (PlaceName n in names)
            {
                if (!n.Modern && n.Reliability == null)
                {
                    ctx.Error(r, "names", "period name '" + n.Text + "' has no reliability (A/B/C)");
                }
            }
        }
    }

    /// <summary>
    /// VAL-M05 (MK, HIST-002): every character alive at the start has a source on the name and on the
    /// role (start state); every assignment has a source on its holder mode.
    /// </summary>
    public sealed class RosterSourcedRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public RosterSourcedRule()
            : base("VAL-M05", RuleLevel.Blocking, "start roster: name and role/title are sourced")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                CharacterStartState? s = ctx.StartState(c);
                if (s == null || !s.Alive)
                {
                    continue;
                }

                if (!ValidationContext.HasClaim(c, "names") && !ValidationContext.HasClaim(c, "existence"))
                {
                    ctx.Error(c, "names", "character alive at the start needs a source claim on the name");
                }

                bool hasRole = s.Titles.Count != 0 || s.Liege != null || ctx.HeldTitles(c.Id).Count != 0;
                if (hasRole && !ValidationContext.HasClaim(c, "start_states"))
                {
                    ctx.Error(c, "start_states", "character holds a title or role at the start but has no claim on start_states");
                }
            }

            foreach (AssignmentRecord a in ctx.Pack.Assignments)
            {
                string field = a.Unorganized ? "unorganized" : (a.HeldByLiege ? "held_by_liege" : "holder");
                if (!ValidationContext.HasClaim(a, field) && !(a.HeldByLiege && ValidationContext.HasClaim(a, "liege")))
                {
                    ctx.Error(a, field, "assignment needs a source claim on '" + field + "'");
                }

                if (a.Autonomy != null && !ValidationContext.HasClaim(a, "autonomy"))
                {
                    ctx.Error(a, "autonomy", "autonomy of a vassal needs a source claim on 'autonomy' (20 §9.5)");
                }
            }
        }
    }

    /// <summary>VAL-M06 (MK): a character's house belongs to the character's dynasty; houses form no parent cycle.</summary>
    public sealed class DynastyHouseRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public DynastyHouseRule()
            : base("VAL-M06", RuleLevel.Blocking, "house and dynasty are consistent")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                HouseRecord? h = ctx.House(c.House);
                if (h != null && c.Dynasty != h.Dynasty)
                {
                    ctx.Error(c, "dynasty", "house '" + h.Id + "' belongs to '" + h.Dynasty + "', not to '" + (c.Dynasty ?? "null") + "'");
                }
            }

            foreach (HouseRecord h in ctx.Pack.Houses)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal) { h.Id };
                HouseRecord? cur = ctx.House(h.ParentHouse);
                while (cur != null)
                {
                    if (!seen.Add(cur.Id))
                    {
                        if (cur.Id == h.Id)
                        {
                            ctx.Error(h, "parent_house", "parent_house chain returns to '" + h.Id + "' (cycle)");
                        }

                        break;
                    }

                    cur = ctx.House(cur.ParentHouse);
                }

                HouseRecord? parent = ctx.House(h.ParentHouse);
                if (parent != null && parent.Dynasty != h.Dynasty)
                {
                    ctx.Error(h, "parent_house", "parent house '" + parent.Id + "' belongs to another dynasty");
                }
            }
        }
    }

    /// <summary>VAL-M07 (MK): no cycles in liege → vassal relations at the start (07 §16.2).</summary>
    public sealed class LiegeCycleRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public LiegeCycleRule()
            : base("VAL-M07", RuleLevel.Blocking, "no liege cycles at the start")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal) { c.Id };
                string? cur = LiegeOf(ctx, c);
                while (cur != null)
                {
                    if (cur == c.Id)
                    {
                        ctx.Error(c, "start_states." + ctx.Era + ".liege", "liege chain returns to '" + c.Id + "' (cycle)");
                        break;
                    }

                    if (!seen.Add(cur))
                    {
                        break;
                    }

                    CharacterRecord? next = ctx.Character(cur);
                    cur = next == null ? null : LiegeOf(ctx, next);
                }
            }
        }

        private static string? LiegeOf(ValidationContext ctx, CharacterRecord c) => ctx.StartState(c)?.Liege;
    }

    /// <summary>
    /// VAL-M08 (MK): a character alive at the start has a game birth date (12 §1.4.3: infer it explicitly).
    /// Blocking since review A-REV: the day-0 world loader refuses such a character, so a warning let packs
    /// pass the content gate and then fail to load.
    /// </summary>
    public sealed class GameBirthPresentRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public GameBirthPresentRule()
            : base("VAL-M08", RuleLevel.Blocking, "alive characters have a game birth date")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                if (ctx.IsAliveAtStart(c) && c.Birth.Game == null)
                {
                    ctx.Error(c, "birth", "no game birth date: infer one by 12 §1.4.3 (rule: inferred, is_assumption: true)");
                }
            }
        }
    }

    /// <summary>VAL-M09 (MK): spouse links are reciprocal.</summary>
    public sealed class SpouseReciprocalRule : ValidationRule
    {
        /// <summary>Creates the rule.</summary>
        public SpouseReciprocalRule()
            : base("VAL-M09", RuleLevel.Warning, "spouse links are reciprocal")
        {
        }

        /// <inheritdoc/>
        public override void Check(ValidationContext ctx)
        {
            foreach (CharacterRecord c in ctx.Pack.Characters)
            {
                foreach (SpouseLink s in c.Spouses)
                {
                    CharacterRecord? other = ctx.Character(s.Id);
                    if (other == null)
                    {
                        continue;
                    }

                    bool back = false;
                    foreach (SpouseLink o in other.Spouses)
                    {
                        back |= o.Id == c.Id;
                    }

                    if (!back)
                    {
                        ctx.Warning(c, "spouses", "'" + other.Id + "' does not list '" + c.Id + "' as a spouse");
                    }
                }
            }
        }
    }
}
