using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Roleplay
{
    /// <summary>Parts of the defence against schemes (18 §7.1).</summary>
    public readonly struct SchemeDefence
    {
        /// <summary>Creates the parts.</summary>
        public SchemeDefence(int skill, int crown, int suspicion, int guard, int spymaster, int watch)
        {
            Spymaster = spymaster;
            Watch = watch;
            Skill = skill;
            Crown = crown;
            Suspicion = suspicion;
            Guard = guard;
        }

        /// <summary>Intrigue («Тень») of the target.</summary>
        public int Skill { get; }

        /// <summary>An independent ruler is guarded: +10.</summary>
        public int Crown { get; }

        /// <summary>The coping «Мнительный»: +10.</summary>
        public int Suspicion { get; }

        /// <summary>The guard is doubled for a while (the deed of the timid): +15.</summary>
        public int Guard { get; }

        /// <summary>The spymaster of the ruler: half of his intrigue, whatever he is busy with (18 §7.1, 20 §6.4).</summary>
        public int Spymaster { get; }

        /// <summary>The spymaster on «Беречь двор»: half of his intrigue once more (20 §8.5, И8).</summary>
        public int Watch { get; }

        /// <summary>The sum.</summary>
        public int Total => Skill + Crown + Suspicion + Guard + Spymaster + Watch;
    }

    /// <summary>
    /// Schemes (18 §7.1–§7.2, §7.6): start (command 52, AI, effect <c>start_scheme</c>), monthly progress with discovery rolls
    /// (<c>RPSCHM</c>), one midpoint decision, the outcome. Power, defence, chance and risk by the integer formulas of §7.1.
    /// </summary>
    public static class SchemeSystem
    {
        /// <summary>Decision codes of command 53.</summary>
        public const byte Hasten = 1, Wait = 2, LieLow = 3, Abandon = 4;

        /// <summary>Power of a friend of the owner at the target's court.</summary>
        public const int FriendBonus = 5;

        /// <summary>Opinion an open-ended sway adds each month, and its ceiling.</summary>
        public const int SwayStep = 5, SwayMax = 40;

        /// <summary>Months of each kind (sway: open-ended, 0).</summary>
        public static readonly byte[] Months = { 0, 6, 6, 9, 6, 12, 12 };

        /// <summary>Chance of success at the end, %.</summary>
        public static int Chance(World w, SchemeRow s)
        {
            if (s.Kind == SchemeKinds.Befriend)
            {
                int shared = SharedTraits(w, s.Owner, s.Target);
                return RpMath.Clamp(40 + (w.Characters.Get(s.Owner).Diplomacy - 8) * 3 + 10 * shared + RoleplayOpinion.Total(w, s.Target, s.Owner) / 4, 10, 90);
            }

            int c = RpMath.Clamp(50 + (s.Power - s.Defence) * 3, 5, 95);
            return s.Kind == SchemeKinds.Eliminate ? Math.Min(40, c) : c;
        }

        private static int SharedTraits(World w, CharacterId a, CharacterId b)
        {
            PersonalityRow? pa = w.Roleplay.PersonalityOf(a);
            PersonalityRow? pb = w.Roleplay.PersonalityOf(b);
            int n = 0;
            if (pa != null && pb != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (pa.Trait[i] != PersonalityRow.NoTrait && pb.SlotOf(pa.Trait[i]) >= 0)
                    {
                        n++;
                    }
                }
            }

            return n;
        }

        /// <summary>
        /// The scheme as it would start today (id 0, not added to the world): power, defence, risk and months by 18 §7.1. The
        /// one source of these numbers for <see cref="Start"/> and for the forecast. Pure read; the kind and the people are valid.
        /// </summary>
        public static SchemeRow Draft(World w, CharacterId owner, CharacterId target, CharacterId third, int kind)
        {
            ref CharacterRow o = ref w.Characters.Get(owner);
            int skill = kind == SchemeKinds.Conspiracy ? (o.Intrigue + o.Diplomacy) / 2 : SchemeKinds.IsHostile(kind) ? o.Intrigue : o.Diplomacy;
            int power = skill + (FriendAtCourt(w, owner, target) ? FriendBonus : 0);
            int defence = DefenceOf(w, target).Total;
            int risk = SchemeKinds.IsHostile(kind) ? RpMath.Clamp(20 + defence - o.Intrigue, 5, 80) : 0;
            if (kind == SchemeKinds.Eliminate)
            {
                risk = Math.Max(30, risk);
            }

            return new SchemeRow
            {
                Owner = owner,
                Target = target,
                Third = third,
                Kind = (byte)kind,
                Started = w.Date,
                Months = Months[kind],
                Power = (short)power,
                Defence = (short)defence,
                Risk = (short)risk,
            };
        }

        /// <summary>Defence of <paramref name="target"/> against schemes, by its parts (18 §7.1). Pure read.</summary>
        public static SchemeDefence DefenceOf(World w, CharacterId target)
        {
            ref CharacterRow t = ref w.Characters.Get(target);
            int shadow = Spies.ShadowOf(w, target);
            RoleplayRules rules = Spies.Rules(w);
            return new SchemeDefence(
                t.Intrigue,
                (t.Flags & CharacterFlags.Ruler) != 0 && t.Liege.IsNone ? 10 : 0,
                Rp.HasTrait(w, target, "tr.cope_suspicious") ? 10 : 0,
                w.Roleplay.InnerOf(target)?.GuardUntil >= w.Date ? 15 : 0,
                shadow / rules.SpymasterDefenceDiv,
                Spies.OnTask(w, target, CouncilTask.GuardCourt) ? shadow / rules.GuardDefenceDiv : 0);
        }

        /// <summary>Starts a scheme; returns the rejection code, or null when started.</summary>
        public static string? Start(World w, CharacterId owner, CharacterId target, CharacterId third, int kind)
        {
            string? why = CanStart(w, owner, target, third, kind);
            if (why != null)
            {
                return why;
            }

            SchemeRow s = Draft(w, owner, target, third, kind);
            s.Id = w.Roleplay.NextSchemeId++;
            w.Roleplay.Schemes.Add(s);
            w.RpLog.Metrics.SchemesStarted++;
            if (kind == SchemeKinds.Eliminate)
            {
                w.Roleplay.LastEliminate = w.Date;
                w.RpLog.Metrics.Eliminations++;
            }

            if (target == Rp.Ruler(w) && SchemeKinds.IsHostile(kind))
            {
                w.RpLog.Metrics.SchemesAgainstPlayer++;
            }

            // Deeds of the owner: a hostile scheme deceives (18 §7.2 tags).
            if (owner == Rp.Ruler(w))
            {
                string? tag = SchemeKinds.IsHostile(kind) ? "deceive" : kind == SchemeKinds.Befriend ? "social" : null;
                if (tag != null)
                {
                    ActCost.Apply(w, owner, ActCost.ForTags(w, owner, ActTags.Of(tag), false, ActCost.DeedKind.Action));
                }
            }

            return null;
        }

        /// <summary>Why a scheme cannot start (code), or null.</summary>
        public static string? CanStart(World w, CharacterId owner, CharacterId target, CharacterId third, int kind)
        {
            if (kind < 0 || kind >= SchemeKinds.All.Length)
            {
                return "rp.unknown_kind";
            }

            if (!Rp.Living(w, owner) || !Rp.Living(w, target) || owner == target || !Rp.Adult(w, target))
            {
                return "rp.target_invalid";
            }

            if ((kind == SchemeKinds.Undermine || kind == SchemeKinds.Match) && (!Rp.Living(w, third) || third == target || third == owner))
            {
                return "rp.target_invalid";
            }

            bool hostile = SchemeKinds.IsHostile(kind);
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Owner == owner && SchemeKinds.IsHostile(s.Kind) == hostile)
                {
                    return "rp.scheme_slot_busy";
                }
            }

            if (kind == SchemeKinds.Eliminate && (owner == Rp.Ruler(w) || target == Rp.Ruler(w) || Rp.Clergy(w, target)))
            {
                return "rp.locked";
            }

            if (kind == SchemeKinds.Conspiracy && Secrets.Bridled(w, target, owner))
            {
                return "rp.target_invalid";
            }

            if (w.Roleplay.CooldownUntil(owner, target, (ushort)(300 + kind)) > w.Date)
            {
                return "rp.cooldown";
            }

            return null;
        }

        private static bool FriendAtCourt(World w, CharacterId owner, CharacterId target)
        {
            CharacterId court = LifeRules.CourtOf(w, target);
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if ((b.A == owner || b.B == owner) && (b.Kind == Rp.Friend || b.Kind == Rp.Confidant) && LifeRules.CourtOf(w, b.Other(owner)) == court)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The scheme with id <paramref name="id"/> (null when none).</summary>
        public static SchemeRow? Find(World w, int id)
        {
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Id == id)
                {
                    return s;
                }
            }

            return null;
        }

        /// <summary>Applies a midpoint decision (command 53 or the AI).</summary>
        public static void Decide(World w, SchemeRow s, byte choice)
        {
            s.Midpoint = 2;
            switch (choice)
            {
                case Hasten:
                    s.Months = (byte)Math.Max(s.Elapsed + 1, s.Months - 3);
                    s.Risk = (short)Math.Min(80, s.Risk + 15);
                    break;
                case LieLow:
                    s.Months = (byte)Math.Min(255, s.Months + 3);
                    s.Risk = (short)Math.Max(5, s.Risk - 15);
                    break;
                case Abandon:
                    Close(w, s);
                    break;
            }
        }

        /// <summary>R5: monthly progress, discovery, midpoint, outcome.</summary>
        public static void Monthly(World w)
        {
            List<SchemeRow> list = w.Roleplay.Schemes;
            for (int i = 0; i < list.Count;)
            {
                SchemeRow s = list[i];
                if (!Rp.Living(w, s.Owner) || !Rp.Living(w, s.Target))
                {
                    list.RemoveAt(i);
                    continue;
                }

                if (Step(w, s))
                {
                    list.Remove(s);
                    continue;
                }

                i++;
            }

            // Sway fades once the scheme is gone.
            List<RegardRow> regards = w.Roleplay.Regards;
            for (int i = 0; i < regards.Count; i++)
            {
                RegardRow r = regards[i];
                if (r.Kind == (byte)RegardKind.Sway && !HasSway(w, r.To, r.From))
                {
                    r.Value = (short)Math.Max(0, r.Value - 5);
                    if (r.Value == 0)
                    {
                        r.Until = w.Date.AddDays(-1);
                    }
                }
            }
        }

        private static bool HasSway(World w, CharacterId owner, CharacterId target)
        {
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Owner == owner && s.Target == target && s.Kind == SchemeKinds.Sway)
                {
                    return true;
                }
            }

            return false;
        }

        // One month of a scheme; true when it ended.
        private static bool Step(World w, SchemeRow s)
        {
            s.Elapsed++;
            CharacterId ruler = Rp.Ruler(w);
            if (s.Kind == SchemeKinds.Sway)
            {
                int cur = 0;
                foreach (RegardRow r in w.Roleplay.Regards)
                {
                    if (r.From == s.Target && r.To == s.Owner && r.Kind == (byte)RegardKind.Sway)
                    {
                        cur = r.Value;
                    }
                }

                w.Roleplay.SetRegard(s.Target, s.Owner, RegardKind.Sway, Math.Min(SwayMax, cur + SwayStep), w.Date.AddYears(1));
                return false;
            }

            if (SchemeKinds.IsHostile(s.Kind) && s.Months > 0)
            {
                // «Беречь двор» (20 §6.4): the spymaster of the target may find the scheme until its midpoint.
                if (s.Midpoint == 0 && Spies.GuardFinds(w, s))
                {
                    Discovered(w, s, true);
                    return true;
                }

                Rng rng = Rng.For(w.Seed, Rp.StreamScheme, (ulong)s.Id, s.Elapsed);
                // Risk is the chance in percent over the whole term, the roll is monthly (18 §7.1): Risk / Months % each month. (Up to
                // layout 12 the numerator was ten times 100 too big, and every hostile scheme was found in its first month.)
                if (rng.NextInt(100 * Math.Max(1, (int)s.Months)) < s.Risk)
                {
                    Discovered(w, s, false);
                    return true;
                }
            }

            if (s.Midpoint == 0 && s.Elapsed * 2 >= s.Months)
            {
                s.Midpoint = 1;
                if (s.Owner == ruler)
                {
                    w.RpLog.Toast(w.Date, "scheme", "Замысел на половине пути: ускорить, выждать или затаиться?", s.Target, null, PlotNoteKind.Midpoint);
                    w.RpLog.Plots.Add(new PlotNote(w.Date, PlotNoteKind.Midpoint, s.Id, s.Kind, s.Owner, s.Target, false));
                }
                else
                {
                    Decide(w, s, s.Risk >= 40 ? LieLow : Wait);
                    if (Find(w, s.Id) == null)
                    {
                        return true;
                    }
                }
            }

            if (s.Elapsed < s.Months)
            {
                return false;
            }

            int chance = Chance(w, s);
            Rng roll = Rng.For(w.Seed, Rp.StreamScheme, (ulong)s.Id, 0xFFUL);
            bool ok = roll.NextInt(100) < chance;
            Outcome(w, s, ok);
            w.RpLog.Metrics.SchemesFinished++;
            return true;
        }

        private static void Outcome(World w, SchemeRow s, bool ok)
        {
            CharacterId ruler = Rp.Ruler(w);
            bool mine = s.Owner == ruler;
            bool nothing = false; // «Сыскать тайну» done well where there is nothing to find (20 §6.4)
            switch (s.Kind)
            {
                case SchemeKinds.Befriend:
                    if (ok)
                    {
                        Rp.AddBond(w, s.Owner, s.Target, Rp.Friend, 30, Rp.ArcIndex("sworn"), 1);
                        w.RpLog.Annal(w.Date, ruler, s.Owner, Rp.NameOf(w, s.Owner) + " и " + Rp.NameOf(w, s.Target) + " стали друзьями", false, false, 1, 0, Rp.ReignNo(w));
                    }
                    else
                    {
                        w.Roleplay.SetCooldown(s.Owner, s.Target, (ushort)(300 + s.Kind), w.Date.AddYears(5));
                    }

                    break;
                case SchemeKinds.Match:
                    if (ok)
                    {
                        w.Roleplay.SetRegard(s.Third, s.Owner, RegardKind.Sway, 25, w.Date.AddYears(1));
                    }

                    break;
                case SchemeKinds.Undermine:
                    if (ok && Rp.Living(w, s.Third))
                    {
                        Rp.AddMemory(w, s.Third, s.Target, MemoryKinds.K("rumour"));
                    }

                    break;
                case SchemeKinds.FindSecret:
                    if (ok)
                    {
                        SecretRow? found = null;
                        foreach (SecretRow x in w.Roleplay.Secrets)
                        {
                            if (x.About == s.Target && !x.Revealed && !x.IsKnownBy(s.Owner))
                            {
                                found = x;
                                break;
                            }
                        }

                        if (found != null)
                        {
                            found.AddKnower(s.Owner);
                            if (!mine)
                            {
                                Secrets.Decide(w, found, s.Owner, found.Severity >= 2 ? Secrets.Hold : Secrets.Keep);
                            }
                        }

                        nothing = found == null;
                    }

                    break;
                case SchemeKinds.Conspiracy:
                    if (ok)
                    {
                        // The plot gathers strength: the target loses face, every member carries the secret.
                        Secrets.Create(w, s.Owner, SecretKinds.Plot).AddKnower(s.Owner);
                        if (w.Rulers.Contains(s.Target))
                        {
                            w.Rulers.Get(s.Target).Prestige -= Fx.FromInt(100);
                        }

                        if (w.Rulers.Contains(s.Owner))
                        {
                            w.Rulers.Get(s.Owner).Prestige += Fx.FromInt(50);
                        }

                        Rp.AddBond(w, s.Owner, s.Target, Rp.Rival, -40, Rp.ArcIndex("rivals"), 1);
                        w.RpLog.Annal(w.Date, ruler, s.Owner, "Сговор " + Rp.NameOf(w, s.Owner) + " против " + Rp.NameOf(w, s.Target) + " набрал силу", false, false, 2, 0, Rp.ReignNo(w));
                        if (s.Target == ruler)
                        {
                            w.RpLog.Toast(w.Date, "scheme", "Сговор против вас набрал силу: " + Rp.NameOf(w, s.Owner), s.Owner);
                        }
                    }

                    break;
                case SchemeKinds.Eliminate:
                    if (ok && s.Target != ruler)
                    {
                        Secrets.Create(w, s.Owner, SecretKinds.Violence).AddKnower(s.Owner);
                        LifeRules.Kill(w, s.Target, w.Date, MK.Sim.Life.LifeEventKind.Death, w.LifeLog);
                        w.RpLog.Annal(w.Date, ruler, s.Target, "В этот год внезапно умер " + Rp.NameOf(w, s.Target) + ". Говорили разное", false, false, 2, 0, Rp.ReignNo(w));
                    }

                    break;
            }

            if (mine)
            {
                w.RpLog.Toast(w.Date, "scheme", nothing ? NothingFoundRu + ": " + Rp.NameOf(w, s.Target) : (ok ? "Замысел удался: " : "Замысел не удался: ") + SchemeKinds.NameRu[s.Kind], s.Target);
            }
        }

        /// <summary>Outcome of «Сыскать тайну» against a person without secrets.</summary>
        public const string NothingFoundRu = "Ничего не нашли";

        private static void Discovered(World w, SchemeRow s, bool byGuard)
        {
            w.RpLog.Metrics.SchemesDiscovered++;
            CharacterId ruler = Rp.Ruler(w);
            bool against = s.Target == ruler;
            if (against)
            {
                w.RpLog.Metrics.AgainstPlayerDiscovered++;
                w.RpLog.Metrics.FoundByGuard += byGuard ? 1 : 0;
                w.RpLog.Plots.Add(new PlotNote(w.Date, PlotNoteKind.Found, s.Id, s.Kind, s.Owner, s.Target, byGuard));
            }

            Rp.AddMemory(w, s.Target, s.Owner, MemoryKinds.K("scheme_discovered"));
            if (s.Kind == SchemeKinds.Undermine && Rp.Living(w, s.Third))
            {
                Rp.AddMemory(w, s.Third, s.Owner, MemoryKinds.K("lied_to_me"));
            }

            if (s.Kind == SchemeKinds.Conspiracy)
            {
                SecretRow sec = Secrets.Create(w, s.Owner, SecretKinds.Plot);
                sec.AddKnower(s.Target);
                Rp.AddBond(w, s.Owner, s.Target, Rp.Rival, -40, Rp.ArcIndex("rivals"), 1);
            }

            if (s.Kind == SchemeKinds.Eliminate)
            {
                SecretRow sec = Secrets.Create(w, s.Owner, SecretKinds.Violence);
                sec.AddKnower(s.Target);
                Rp.AddBond(w, s.Owner, s.Target, Rp.Nemesis, -80, Rp.ArcIndex("revenge"), 1);
            }

            if (s.Target == ruler || s.Owner == ruler)
            {
                w.RpLog.Toast(w.Date, "scheme", "Раскрыт замысел: " + SchemeKinds.NameRu[s.Kind] + " — " + Rp.NameOf(w, s.Owner), s.Owner, null, against ? PlotNoteKind.Found : (PlotNoteKind?)null);
                w.RpLog.Annal(w.Date, ruler, s.Owner, "Раскрыт замысел " + Rp.NameOf(w, s.Owner) + " против " + Rp.NameOf(w, s.Target), false, false, 2, 0, Rp.ReignNo(w));
            }
        }

        /// <summary>Closes a scheme without outcome.</summary>
        public static void Close(World w, SchemeRow s) => w.Roleplay.Schemes.Remove(s);
    }
}
