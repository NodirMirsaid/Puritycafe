using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Commands;
using MK.Sim.Events;
using MK.Sim.Roleplay;
using MK.Sim.State;

namespace MK.Play
{
    /// <summary>
    /// Role-play sheets (18 §18.6–§18.8): <c>rp.*</c> views, the <c>interaction</c> and <c>act_cost</c> forecasts and the
    /// <c>rpEvents</c>/<c>rpToasts</c> parts of <c>Advance</c>. Pure reads outside the world hash. Discord numbers appear only
    /// in <c>debug</c> (host setting <c>debug</c>).
    /// </summary>
    public sealed partial class Session
    {
        private static readonly string[] GroupIds = { "friendship", "family", "power", "peace", "secret", "trait", "self" };
        private static readonly string[] GroupRu = { "Дружба", "Семья", "Власть", "Мир", "Тайное", "По нраву", "Душа" };
        private static readonly string[] Seasons = { "зимой", "зимой", "весной", "весной", "весной", "летом", "летом", "летом", "осенью", "осенью", "осенью", "зимой" };
        private readonly Dictionary<ulong, string> _charKeys = new Dictionary<ulong, string>();
        private bool _rpDebug;
        private int _rpToastCursor;
        private int _rpEventCursor;

        private bool RpOff(JsonOut o)
        {
            if (World.RoleplayEnabled)
            {
                return false;
            }

            o.Obj().Prop("error", "roleplay off").End();
            return true;
        }

        private static CharacterId Pid(string? s) => CharacterId.FromPacked(ParseH(s));

        private void RpQuery(JsonOut o, string view, JsonValue args)
        {
            if (RpOff(o))
            {
                return;
            }

            CharacterId ruler = Player;
            switch (view)
            {
                case "rp.character": RpCharacter(o, string.IsNullOrEmpty(args.Str("id")) ? ruler : Pid(args.Str("id"))); break;
                case "rp.opinion": RpOpinion(o, Pid(args.Str("a")), string.IsNullOrEmpty(args.Str("b")) ? ruler : Pid(args.Str("b"))); break;
                case "rp.act_cost": RpActCost(o, args); break;
                case "rp.interactions": RpInteractions(o, Pid(args.Str("target"))); break;
                case "rp.bonds": RpBonds(o, string.IsNullOrEmpty(args.Str("id")) ? ruler : Pid(args.Str("id"))); break;
                case "rp.schemes": RpSchemes(o); break;
                case "rp.secrets": RpSecrets(o); break;
                case "rp.intrigue": RpIntrigue(o); break;
                case "rp.scheme_targets": RpSchemeTargets(o, args.Str("scheme"), Pid(args.Str("third"))); break;
                case "rp.event": RpEvent(o, args.Int("instance", -1)); break;
                case "rp.vow_offer": RpVowOffer(o); break;
                case "rp.who_now": RpWhoNow(o); break;
                case "rp.annals": RpAnnals(o, args.Int("from", 0), args.Int("to", 9999)); break;
                case "rp.ruler_page": RpRulerPage(o, string.IsNullOrEmpty(args.Str("ruler")) ? ruler : Pid(args.Str("ruler"))); break;
                case "rp.memorable_deeds": o.Obj(); Deeds(o, string.IsNullOrEmpty(args.Str("character")) ? ruler : Pid(args.Str("character")), 3); o.End(); break;
                case "rp.occasion": RpOccasion(o, Pid(args.Str("target"))); break;
                case "rp.court_circle": RpCourtCircle(o); break;
                case "rp.director_debug": RpDirectorDebug(o); break;
                default: o.Obj().Prop("error", "unknown view " + view).End(); break;
            }
        }

        private bool Known(JsonOut o, CharacterId c)
        {
            if (!c.IsNone && World.Characters.Contains(c))
            {
                return true;
            }

            o.Obj().Prop("error", "no such person").End();
            return false;
        }

        // ------------------------------------------------------------------ common parts (§18.6)

        private void Person(JsonOut o, CharacterId c) => PersonEx(o, c);

        private void PersonProp(JsonOut o, string name, CharacterId c)
        {
            o.Key(name);
            Person(o, c);
        }

        private void Trait(JsonOut o, CharacterId c, PersonalityRow p, int slot)
        {
            World w = World;
            TraitCatalog cat = w.RpContent.Traits;
            int t = p.Trait[slot];
            int depth = p.Depth(slot);
            CharacterId ruler = Player;
            ushort faith = w.Characters.Contains(ruler) ? w.Characters.Get(ruler).Faith : (ushort)0;
            ushort culture = w.Characters.Contains(ruler) ? w.Characters.Get(ruler).Culture : (ushort)0;
            int measure = cat.FaithMeasure(t, faith) + cat.CultureMeasure(t, culture);
            string basis = p.Basis[slot] == (byte)RpBasis.Source ? "source" : p.Basis[slot] == (byte)RpBasis.Inference ? "inference" : p.Basis[slot] == (byte)RpBasis.Role ? "role" : "play";
            int faithM = cat.FaithMeasure(t, faith);
            int cultureM = cat.CultureMeasure(t, culture);
            string id = cat.IdOf(t);
            string aura = faithM > 0 ? "halo" : faithM < 0 ? "shadow" : "none";
            string? desc = null;
            foreach (MK.Content.Model.TraitRecord tr in cat.All)
            {
                if (tr.Id == id)
                {
                    desc = tr.DescRu;
                }
            }

            string? note = null;
            PersonalityDef? pdef = w.RpContent.Find(KeyOf(c));
            if (pdef != null)
            {
                foreach ((int Trait, int Depth, RpBasis Basis, string? NoteRu) x in pdef.Traits)
                {
                    if (x.Trait == t && !string.IsNullOrEmpty(x.NoteRu) && !EventAhead(pdef))
                    {
                        note = x.NoteRu;
                    }
                }
            }

            o.Obj().Prop("id", id).Prop("name", cat.NameOf(t)).Prop("depth", depth)
                .Prop("depthRu", cat.DepthLabel(t, depth)).Prop("depthWordRu", DepthWordRu[Math.Max(1, Math.Min(3, depth)) - 1])
                .Prop("valued", cultureM > 0 || (cultureM == 0 && measure > 0)).Prop("scorned", cultureM < 0).Prop("aura", aura)
                .Prop("auraRu", aura == "halo" ? "В глазах церкви — добродетель" : aura == "shadow" ? "В глазах церкви — порок" : "Церковь не судит этот нрав")
                .Prop("descRu", desc).Prop("noteRu", note)
                .Prop("basis", basis).Prop("basisRu", BasisRu(c, id, basis)).Prop("grownInPlay", basis == "play");
            if (TraitVoice.TryGetValue(id, out (string In, string Against) v))
            {
                o.Prop("innerInRu", v.In).Prop("innerAgainstRu", v.Against);
            }

            o.End();
        }

        private string BasisRu(CharacterId c, string trait, string basis)
        {
            PersonalityDef? def = World.RpContent.Find(c.IsNone ? 0UL : KeyOf(c));
            if (def != null && def.TraitSources.TryGetValue(trait, out string? src))
            {
                return (basis == "inference" ? "Интерпретация составителей по делам: " : basis == "role" ? "[ИГРА] По роли и обычаю; " : "Интерпретация составителей по источнику: ") + SrcRu(src);
            }

            switch (basis)
            {
                case "source": return "Интерпретация составителей по источнику";
                case "inference": return "Интерпретация составителей по делам";
                case "role": return "[ИГРА] По роли и обычаю";
                default: return "Сложилось в игре";
            }
        }

        private ulong KeyOf(CharacterId c) => World.Characters.Contains(c) ? World.Characters.Get(c).ContentKey : 0UL;

        private void Candle(JsonOut o, string name, int stress)
        {
            int level = Rp.StressLevel(stress);
            int lo = level * 100;
            int burn = level >= 3 ? 1000 : RpMath.Clamp((stress - lo) * 10, 0, 1000);
            o.Key(name).Obj().Prop("level", level).Prop("labelRu", Rp.StressLabelRu[level]).Prop("burnPermille", burn).Prop("cracks", level).End();
        }

        /// <summary>The ruler's inner voice of a trait ([ИГРА]) when the option has no line of its own (play-stream Вести).</summary>
        private string? VoiceOf(string? trait, bool against)
        {
            if (trait == null || !TraitVoice.TryGetValue(trait, out (string In, string Against) v))
            {
                return null;
            }

            return against ? v.Against : v.In;
        }

        private void Mark(JsonOut o, CostMark m)
        {
            o.Obj().Prop("trait", World.RpContent.Traits.IdOf(m.Trait)).Prop("traitRu", World.RpContent.Traits.NameOf(m.Trait)).Prop("mode", m.Against ? "against" : "in").Prop("cracks", m.Cracks)
                .Prop("relief", m.Relief).Prop("innerRu", m.InnerRu ?? VoiceOf(World.RpContent.Traits.IdOf(m.Trait), m.Against)).End();
        }

        private void Debug(JsonOut o, CharacterId c, int stressDelta, int integrityDelta)
        {
            if (!_rpDebug)
            {
                return;
            }

            InnerRow? inner = World.Roleplay.InnerOf(c);
            o.Key("debug").Obj().Prop("stress", inner?.Stress ?? 0).Prop("stressDelta", stressDelta).Prop("integrityDelta", integrityDelta).End();
        }

        private static string BondWarmthRu(int tension) => tension >= 60 ? "Горячо" : tension >= 20 ? "Тепло" : tension > -20 ? "Ровно" : tension > -60 ? "Холодно" : "Лёд";

        private static string ArcWord(int arc)
        {
            IReadOnlyList<string> all = MK.Content.Model.ThreadArcs.All;
            return arc >= 0 && arc < all.Count ? all[arc] : string.Empty;
        }

        private string DateRu(GameDate d) => Ru.Date(d);

        // ------------------------------------------------------------------ rp.character (S9R)

        private void RpCharacter(JsonOut o, CharacterId c)
        {
            if (!Known(o, c))
            {
                return;
            }

            World w = World;
            ref CharacterRow r = ref w.Characters.Get(c);
            PersonalityRow? p = w.Roleplay.PersonalityOf(c);
            InnerRow? inner = w.Roleplay.InnerOf(c);
            TraitCatalog cat = w.RpContent.Traits;
            o.Obj();
            PersonProp(o, "person", c);
            o.Prop("self", c == Player);
            o.Prop("healthRu", !r.IsAlive ? "умер" : r.Health.Raw >= 5 * MK.Core.Fx16.OneRaw ? "крепок" : r.Health.Raw >= 3 * MK.Core.Fx16.OneRaw ? "здоров" : r.Health.Raw >= 2 * MK.Core.Fx16.OneRaw ? "хворает" : "тяжко болен");
            o.Key("traits").Arr();
            if (p != null)
            {
                for (int s = 0; s < 3; s++)
                {
                    if (p.Trait[s] != PersonalityRow.NoTrait)
                    {
                        Trait(o, c, p, s);
                    }
                }
            }

            o.End();
            if (p != null && p.Edu != 0xFF)
            {
                int focus = p.Edu & 0xF;
                int level = (p.Edu >> 4) & 0x3;
                if (focus < Education.Focuses.Length)
                {
                    o.Key("education").Obj().Prop("id", "tr.edu_" + Education.Focuses[focus]).Prop("level", level + 1)
                        .Prop("nameRu", Education.FocusRu[focus]).Prop("levelRu", Education.LevelRu[Math.Min(level, 3)]).End();
                }
            }

            o.Key("extra").Arr();
            IReadOnlyList<MK.Content.Model.TraitRecord> all = cat.All;
            var coping = new List<string>();
            for (int bit = 0; bit < all.Count && bit < 128; bit++)
            {
                if (!Rp.HasBit(w, c, bit))
                {
                    continue;
                }

                if (cat.CopingBit(bit) >= 0)
                {
                    coping.Add(all[bit].Id);
                    continue;
                }

                if (cat.IndexOf(all[bit].Id) >= 0 || all[bit].Id.StartsWith("tr.edu_", StringComparison.Ordinal))
                {
                    continue;
                }

                o.Obj().Prop("id", all[bit].Id).Prop("nameRu", all[bit].NameRu).Prop("noteRu", all[bit].DescRu).End();
            }

            o.End();
            o.Key("coping").Arr();
            foreach (string s in coping)
            {
                o.Str(s);
            }

            o.End();
            o.Prop("ailment", inner?.Ailment ?? false);
            Candle(o, "candle", inner?.Stress ?? 0);
            int integ = inner?.Integrity ?? 50;
            o.Key("integrity").Obj().Prop("value", integ).Prop("level", Rp.IntegrityLevel(integ)).Prop("labelRu", Rp.IntegrityLabelRu(integ)).End();
            o.Prop("bynameRu", Discord.BynameRu(w, c));
            VowRow? vr = w.Roleplay.VowOf(c);
            VowDef? vd = vr != null ? VowCatalog.Find(vr.Vow) : null;
            if (vr != null && vd != null)
            {
                o.Key("vow").Obj().Prop("id", "vow." + vd.Id).Prop("nameRu", vd.NameRu).Prop("chronicle", IsHistoricalVow(c, vd))
                    .Prop("state", vr.State.ToString().ToLowerInvariant());
                o.Key("milestones").Arr();
                for (int i = 0; i < vd.MilestonesRu.Length; i++)
                {
                    o.Obj().Prop("step", i + 1).Prop("textRu", vd.MilestonesRu[i]).Prop("done", (vr.Milestones & (1 << i)) != 0).End();
                }

                o.End().End();
            }
            else
            {
                o.Key("vow").Null();
            }

            o.Key("skills").Obj().Prop("diplomacy", r.Diplomacy).Prop("martial", r.Martial).Prop("stewardship", r.Stewardship)
                .Prop("intrigue", r.Intrigue).Prop("learning", r.Learning).End();
            o.Key("bonds").Arr();
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if (b.A == c || b.B == c)
                {
                    o.Obj();
                    PersonProp(o, "with", b.Other(c));
                    o.Prop("bond", Rp.BondWords[b.Kind]).Prop("arc", ArcWord(b.Arc)).Prop("labelRu", Rp.BondNameRu[b.Kind]).Prop("warmth", WarmthKey(b.Tension)).Prop("warmthRu", BondWarmthRu(b.Tension))
                        .Prop("opinion", RoleplayOpinion.Total(w, b.Other(c), c)).End();
                }
            }

            o.End();
            FamilyJson(o, c);
            CharacterId heir = c == Player ? HeirOf(c) : CharacterId.None;
            if (!heir.IsNone)
            {
                PersonProp(o, "heir", heir);
            }

            if (c == Player && p != null)
            {
                o.Key("actionsSelf").Arr();
                foreach (InteractionDef d in Interactions.All)
                {
                    if (d.Trait != null && d.Self && Rp.Depth(w, c, d.Trait) > 0)
                    {
                        o.Obj().Prop("action", d.Id).Prop("labelRu", d.LabelRu).Prop("trait", d.Trait).End();
                    }
                }

                o.End();
            }

            WantsAndOccasion(o, c);
            if (c != Player && Rp.Living(w, Player))
            {
                var reasons = new List<OpinionReason>();
                int total = RoleplayOpinion.Explain(w, c, Player, reasons);
                reasons.Sort((a, b) => Math.Abs(b.Amount).CompareTo(Math.Abs(a.Amount)) != 0 ? Math.Abs(b.Amount).CompareTo(Math.Abs(a.Amount)) : string.CompareOrdinal(a.TextRu, b.TextRu));
                o.Key("opinionOfPlayer").Obj().Prop("total", total).Prop("zone", ZoneUi(total)).Prop("zoneRu", ZoneUiRu(total));
                o.Key("top").Arr();
                for (int i = 0; i < reasons.Count && i < 3; i++)
                {
                    o.Obj().Prop("textRu", reasons[i].TextRu).Prop("v", reasons[i].Amount);
                    MemoryJson(o, reasons[i].Memory);
                    o.End();
                }

                o.End().End();
            }

            PersonalityDef? def = w.RpContent.Find(r.ContentKey);
            bool ahead = EventAhead(def);
            o.Prop("interpretationRu", ahead ? "Нравы — интерпретация составителей" : def != null && def.InterpretationRu.Length > 0 ? def.InterpretationRu : def == null ? (Loaded.ContentId(c).Length == 0 ? "Человек этой партии: нрав выпал при рождении, в источниках его нет" : "Нрав в источниках не описан: в этой партии он выпал случайно") : "Нравы — интерпретация составителей");
            o.Prop("traitBasisRu", !ahead && def != null && def.BasisRu.Length > 0 ? def.BasisRu : null);
            o.Prop("generated", def == null && Loaded.ContentId(c).Length == 0);
            if (def == null && Loaded.ContentId(c).Length == 0)
            {
                o.Prop("noteRu", "Человек этой партии: имя — из пула имён пакета, в источниках его нет");
            }

            Debug(o, c, 0, 0);
            o.End();
        }

        // People whose note tells of one deed of a known year: before it the note would foretell what this game may never see.
        private static readonly Dictionary<string, int> DeedYear = new Dictionary<string, int>(StringComparer.Ordinal) { ["ch.wulfhere_wil"] = 878 };

        private bool EventAhead(PersonalityDef? def) => def != null && DeedYear.TryGetValue(def.CharacterId, out int year) && World.Date.Year < year;

        private bool IsHistoricalVow(CharacterId c, VowDef v)
        {
            PersonalityDef? def = World.RpContent.Find(KeyOf(c));
            return def?.HistoricalVow != null && (def.HistoricalVow == v.Id || def.HistoricalVow == "vow." + v.Id);
        }

        private void WantsAndOccasion(JsonOut o, CharacterId c)
        {
            World w = World;
            string? want = null;
            string? action = null;
            foreach (PetitionRow pr in w.Roleplay.Petitions)
            {
                if (pr.Who == c && pr.Until >= w.Date)
                {
                    want = "Ждёт ответа на просьбу";
                    action = "ask_help";
                }
            }

            if (want == null && Rp.Living(w, c) && Rp.Adult(w, c))
            {
                int[] axes = Rp.Axes(w, c);
                if (axes[MK.Sim.Roleplay.TraitCatalog.Greed] >= 40)
                {
                    want = "Хочет больше власти и земли";
                    action = "task";
                }
                else if (axes[MK.Sim.Roleplay.TraitCatalog.Zeal] >= 40)
                {
                    want = "Хочет щедрот для церкви";
                    action = "gift";
                }
                else if (axes[MK.Sim.Roleplay.TraitCatalog.Sociability] >= 40)
                {
                    want = "Ищет внимания и застолья";
                    action = "praise";
                }
            }

            if (want == null)
            {
                o.Key("wants").Null();
            }
            else
            {
                o.Key("wants").Obj().Prop("textRu", want).Prop("action", action).End();
            }

            o.Key("occasion");
            if (!OccasionAny(c))
            {
                o.Null();
            }
            else
            {
                Occasion(o, c);
            }
        }

        // ------------------------------------------------------------------ rp.opinion (S25)

        private void RpOpinion(JsonOut o, CharacterId a, CharacterId b)
        {
            if (!Known(o, a) || !Known(o, b))
            {
                return;
            }

            World w = World;
            var reasons = new List<OpinionReason>();
            int total = RoleplayOpinion.Explain(w, a, b, reasons);
            reasons.Sort((x, y) => Math.Abs(y.Amount).CompareTo(Math.Abs(x.Amount)) != 0 ? Math.Abs(y.Amount).CompareTo(Math.Abs(x.Amount)) : string.CompareOrdinal(x.TextRu, y.TextRu));
            o.Obj().Prop("total", total).Prop("zone", ZoneUi(total)).Prop("zoneRu", ZoneUiRu(total));
            PersonProp(o, "a", a);
            PersonProp(o, "b", b);
            o.Key("reasons").Arr();
            int shownMem = 0, moreMem = 0, other = 0;
            foreach (OpinionReason r in reasons)
            {
                if (r.Memory != null)
                {
                    if (shownMem >= 3)
                    {
                        moreMem++;
                        other += r.Amount;
                        continue;
                    }

                    shownMem++;
                }

                o.Obj().Prop("textRu", r.TextRu).Prop("v", r.Amount);
                if (r.Memory != null)
                {
                    MemoryRow m = r.Memory;
                    string kind = m.Kind < MemoryKinds.All.Length ? MemoryKinds.All[m.Kind].Id : "free";
                    o.Key("memory").Obj().Prop("kind", kind).Prop("date", m.Date.ToString())
                        .Prop("classRu", m.Class == MemoryClass.Eternal ? "навсегда" : m.Class == MemoryClass.Long ? "надолго" : "ненадолго").End();
                }

                o.End();
            }

            o.End();
            o.Key("memories").Obj().Prop("shown", shownMem).Prop("more", moreMem).Prop("moreV", other).End();
            o.Prop("otherV", 0);
            o.End();
        }

        // ------------------------------------------------------------------ rp.act_cost and forecasts

        private void RpActCost(JsonOut o, JsonValue args)
        {
            World w = World;
            CharacterId me = Player;
            CostResult cost;
            JsonValue cmd = args["command"];
            if (!cmd.IsNull)
            {
                Command? c = CommandMapper.Map(this, cmd, out string? error);
                if (c == null)
                {
                    o.Obj().Prop("error", error ?? "bad command").End();
                    return;
                }

                if (c is InteractCommand ic)
                {
                    InteractionForecast f = Interactions.Forecast(w, me, Interactions.Find(ic.Action), ic.Target, ic.Arg, ic.Hook);
                    cost = f.Cost;
                }
                else
                {
                    cost = ActCost.ForTags(w, me, ActTags.Of(c, w), false, ActCost.DeedKind.Command);
                }
            }
            else
            {
                int inst = args.Int("instance", -1);
                int i = w.Events.IndexOf(inst);
                EventDef? d = i >= 0 ? w.EventCatalog.Find(w.Events.Active[i].Def) : null;
                int opt = args.Int("option", -1);
                if (d == null || opt < 0 || opt >= d.Options.Count)
                {
                    o.Obj().Prop("error", "no such option").End();
                    return;
                }

                cost = ActCost.ForOption(w, me, d, opt);
            }

            CostJson(o, me, cost);
        }

        private void CostJson(JsonOut o, CharacterId me, CostResult cost)
        {
            InnerRow? inner = World.Roleplay.InnerOf(me);
            int stress = inner?.Stress ?? 0;
            o.Obj();
            o.Key("marks").Arr();
            foreach (CostMark m in cost.Marks)
            {
                Mark(o, m);
            }

            o.End();
            o.Prop("summaryRu", cost.Summary == "against" ? "против нрава" : cost.Summary == "in" ? "в нраве" : cost.Summary == "mixed" ? "и в нраве, и против" : "нрав молчит");
            int to = Math.Max(0, stress + cost.Stress);
            o.Key("candle").Obj().Prop("from", Rp.StressLevel(stress)).Prop("to", Rp.StressLevel(to))
                .Prop("burnPermille", Rp.StressLevel(to) >= 3 ? 1000 : RpMath.Clamp((to - Rp.StressLevel(to) * 100) * 10, 0, 1000)).End();
            o.Prop("integrityRu", cost.Integrity < 0 ? "камень потускнеет" : cost.Integrity > 0 ? "камень посветлеет" : "камень не изменится");
            Debug(o, me, cost.Stress, cost.Integrity);
            o.End();
        }

        private void FInteraction(JsonOut o, JsonValue args)
        {
            if (RpOff(o))
            {
                return;
            }

            World w = World;
            if ((args.Str("action") ?? string.Empty).StartsWith("sch.", StringComparison.Ordinal))
            {
                FScheme(o, args.Str("action")!, Pid(args.Str("target")), Pid(args.Str("third")));
                return;
            }

            InteractionDef? d = Interactions.Find(args.Str("action") ?? string.Empty);
            InteractionForecast f = Interactions.Forecast(w, Player, d, Pid(args.Str("target")), args.Int("arg", 0), Pid(args.Str("hook")));
            string? blockedRu = f.Blocked == null ? null : InteractionWhyRu(f.Blocked, d, Pid(args.Str("target")), args.Int("arg", 0));
            o.Obj().Prop("action", args.Str("action")).Prop("verdict", VerdictUi(f.Verdict)).Prop("verdictRu", blockedRu ?? VerdictRu(VerdictUi(f.Verdict)))
                .Prop("score", f.Score).Prop("chancePct", f.ChancePermille / 10)
                .Prop("gold", f.Gold).Prop("prestige", f.Prestige).Prop("blocked", f.Blocked).Prop("blockedRu", blockedRu);
            o.Key("cost").Obj();
            if (f.Gold > 0)
            {
                o.Prop("gold", f.Gold);
            }

            if (f.Prestige > 0)
            {
                o.Prop("prestige", f.Prestige);
            }

            o.End();
            CandlePreview(o, Player, f.Cost);
            CharacterId hookTarget = Pid(args.Str("target"));
            bool hasHook = false;
            foreach (HookRow hk in w.Roleplay.Hooks)
            {
                hasHook |= hk.Holder == Player && hk.Over == hookTarget;
            }

            if (hasHook)
            {
                o.Key("hook").Obj().Prop("available", true).Prop("textRu", "Услуга над ним").End();
            }
            o.Key("reasons").Arr();
            foreach (KeyValuePair<string, int> r in f.Reasons)
            {
                o.Obj().Prop("textRu", r.Key).Prop("v", r.Value).End();
            }

            o.End();
            o.Key("marks").Arr();
            foreach (CostMark m in f.Cost.Marks)
            {
                Mark(o, m);
            }

            o.End();
            o.Prop("onSuccessRu", f.OnSuccessRu).Prop("onFailRu", f.OnFailRu);
            if (d != null && d.Id == "gift")
            {
                GiftSums(o, d, Pid(args.Str("target")));
            }

            Debug(o, Player, f.Cost.Stress, f.Cost.Integrity);
            o.End();
        }

        private static readonly int[] Gifts = { 10, 25, 50, 100 };

        /// <summary>
        /// The sums of a gift with what each one brings: <c>opinion</c> {now, allianceNeed} and <c>sums</c> [{gold, ok, reasonRu, after}].
        /// <c>allianceNeed</c> is null for a man no alliance is offered to (not a sovereign, or an ally already).
        /// </summary>
        private void GiftSums(JsonOut o, InteractionDef d, CharacterId target)
        {
            World w = World;
            bool known = Rp.Living(w, target);
            o.Key("opinion").Obj().Prop("now", known ? RoleplayOpinion.Total(w, target, Player) : 0);
            bool sovereign = known && Rules != null && w.Indexes.TitlesOf(w, target).Length > 0 && MK.Sim.War.WarQueries.TopLiege(w, target) == target && !AllianceWith(target, out _, out _);
            if (sovereign)
            {
                o.Prop("allianceNeed", Rules!.Ext.AiAllianceAccept);
            }
            else
            {
                o.Key("allianceNeed").Null();
            }

            o.End().Key("sums").Arr();
            for (int i = 0; i < Gifts.Length; i++)
            {
                string? why = Interactions.Check(w, Player, d, target, Gifts[i]);
                o.Obj().Prop("gold", Gifts[i]).Prop("ok", why == null).Prop("reasonRu", why == null ? null : InteractionWhyRu(why, d, target, Gifts[i]))
                    .Prop("after", known ? Interactions.OpinionAfterGift(w, Player, target, Gifts[i]) : 0).End();
            }

            o.End();
        }

        /// <summary>The refusal with its numbers: until when it is too early, how much gold is short.</summary>
        private string InteractionWhyRu(string why, InteractionDef? d, CharacterId target, int arg)
        {
            World w = World;
            if (d != null && why.StartsWith("rp.cooldown", StringComparison.Ordinal))
            {
                return "Недавно уже было: снова можно с " + Ru.Date(Interactions.FreeOn(w, Player, d, target, arg));
            }

            return d != null && why.StartsWith("rp.no_gold", StringComparison.Ordinal) && w.Rulers.Contains(Player)
                ? "Не хватает золота: нужно " + Ru.Int(Interactions.GoldOf(w, d, target, arg)) + ", в казне " + Ru.Int(w.Rulers.Get(Player).Gold.FloorToInt())
                : RpReasonRu(why);
        }

        // ------------------------------------------------------------------ rp.interactions (S19)

        private void RpInteractions(JsonOut o, CharacterId target)
        {
            World w = World;
            CharacterId me = Player;
            o.Obj().Key("groups").Arr();
            for (int g = 0; g < GroupIds.Length; g++)
            {
                bool any = false;
                foreach (InteractionDef d in Interactions.All)
                {
                    if (d.Group != GroupIds[g])
                    {
                        continue;
                    }

                    if (d.Trait != null && Rp.Depth(w, me, d.Trait) == 0)
                    {
                        continue;
                    }

                    if (!any)
                    {
                        o.Obj().Prop("id", GroupIds[g]).Prop("labelRu", GroupRu[g]).Key("actions").Arr();
                        any = true;
                    }

                    int arg = d.Id == "gift" ? Gifts[0] : d.Id == "coping" ? FirstCoping(me) : 0;
                    string? why = Interactions.Check(w, me, d, target, arg);
                    int gold = Interactions.GoldOf(w, d, target, arg);
                    o.Obj().Prop("action", d.Id).Prop("labelRu", d.LabelRu).Prop("available", why == null)
                        .Prop("costRu", d.Id == "gift" ? "10–100 золота" : gold > 0 ? gold + " золота" : d.Prestige > 0 ? d.Prestige + " престижа" : null)
                        .Prop("self", d.Self || d.Id == "feast" || d.Id == "coping");
                    if (why != null)
                    {
                        o.Prop("whyRu", InteractionWhyRu(why, d, target, arg));
                    }

                    if (d.Id == "gift")
                    {
                        o.Prop("needsArg", "gift_amount");
                    }
                    else if (d.Id == "task")
                    {
                        o.Prop("needsArg", "task_kind");
                    }
                    else if (d.Id == "ask_help")
                    {
                        o.Prop("needsArg", "help_kind");
                    }

                    o.End();
                }

                if (GroupIds[g] == "secret")
                {
                    // Замыслы (команда 52): начинаются из «Действий» персонажа, вкладка «Тайное».
                    foreach (int kind in PlayerSchemes)
                    {
                        if (!any)
                        {
                            o.Obj().Prop("id", GroupIds[g]).Prop("labelRu", "Замыслы").Key("actions").Arr();
                            any = true;
                        }

                        List<CharacterId>? thirds = kind == SchemeKinds.Undermine ? ThirdOptions(target) : null;
                        string? why = SchemeWhy(kind, target, CharacterId.None, thirds);
                        o.Obj().Prop("action", "sch." + SchemeKinds.All[kind]).Prop("labelRu", SchemeKinds.NameRu[kind]).Prop("available", why == null)
                            .Prop("costRu", SchemeSystem.Months[kind] > 0 ? SchemeSystem.Months[kind] + " мес." : "без срока").Prop("verdict", "scheme").Prop("scheme", true);
                        if (why != null)
                        {
                            o.Prop("whyRu", why);
                        }

                        if (thirds != null)
                        {
                            // «в чьих глазах»: the order needs a third person (command 52, field «third»).
                            o.Prop("needsArg", "third").Prop("needsThird", true).Key("thirdOptions").Arr();
                            foreach (CharacterId t in thirds)
                            {
                                o.Obj().Prop("id", H(t.Packed)).Prop("nameRu", Name(t)).Prop("rankRu", RankRu(t)).End();
                            }

                            o.End();
                        }

                        o.End();
                    }
                }

                if (any)
                {
                    o.End().End();
                }
            }

            o.End().End();
        }

        private static readonly int[] PlayerSchemes = { SchemeKinds.Befriend, SchemeKinds.Sway, SchemeKinds.FindSecret, SchemeKinds.Undermine };

        /// <summary>Forecast of starting a scheme (S4 for a «Замысел»): chance, risk, months, the seal of the deed.</summary>
        private void FScheme(JsonOut o, string action, CharacterId target, CharacterId third)
        {
            World w = World;
            CharacterId me = Player;
            int kind = SchemeKinds.IndexOf(action);
            string? why = SchemeSystem.CanStart(w, me, target, third, kind);
            o.Obj().Prop("action", action);
            if (why != null || kind < 0)
            {
                string whyRu = kind == SchemeKinds.Undermine && third.IsNone ? SchemeWhy(kind, target, third, ThirdOptions(target)) ?? "Выберите, в чьих глазах подорвать доверие" : SchemeReasonRu(why ?? "rp.unknown_kind", kind);
                o.Prop("verdict", "no").Prop("verdictRu", whyRu).Prop("blocked", why).Prop("blockedRu", whyRu).Key("reasons").Arr().End().Key("marks").Arr().End().End();
                return;
            }

            bool hostile = SchemeKinds.IsHostile(kind);
            ref CharacterRow mr = ref w.Characters.Get(me);
            ref CharacterRow tr = ref w.Characters.Get(target);
            // The same draft the sim would start (20 §6.2): the suspicious and the guarded, a friend at the target's court count.
            SchemeRow draft = SchemeSystem.Draft(w, me, target, third, kind);
            int chance = SchemeChance(draft);
            int risk = draft.Risk;
            bool open = draft.Months == 0;
            string tName = Name(target);
            o.Prop("verdict", "scheme").Prop("verdictRu", open ? "Замысел · " + OpenEndedRu : "Замысел · шанс ≈ " + chance + " %").Prop("chancePct", chance).Prop("riskPct", risk);
            if (open)
            {
                o.Key("months").Null();
            }
            else
            {
                o.Prop("months", (int)draft.Months);
            }

            o.Prop("monthsRu", SchemeTermRu(draft.Months));
            o.Key("reasons").Arr();
            o.Obj().Prop("textRu", hostile ? "Ваша Тень " + mr.Intrigue + " против его Тени " + tr.Intrigue : "Ваше Слово " + mr.Diplomacy).Prop("v", 0).End();
            o.Obj().Prop("textRu", open ? SchemeWhatRu(kind) : "Срок ≈ " + draft.Months + " мес.; на полпути — решение").Prop("v", 0).End();
            if (hostile)
            {
                SchemeDefence def = SchemeSystem.DefenceOf(w, target);
                if (def.Total > def.Skill)
                {
                    o.Obj().Prop("textRu", "Цель бережётся" + (def.Crown > 0 ? " · государь +" + def.Crown : string.Empty) + (def.Suspicion > 0 ? " · мнительность +" + def.Suspicion : string.Empty)
                        + (def.Guard > 0 ? " · покои укреплены +" + def.Guard : string.Empty)).Prop("v", 0).End();
                }

                if (draft.Power > mr.Intrigue)
                {
                    o.Obj().Prop("textRu", "Ваш друг при том дворе: к вашей Тени +" + (draft.Power - mr.Intrigue)).Prop("v", 0).End();
                }

                o.Obj().Prop("textRu", "Риск раскрытия ≈ " + risk + " %").Prop("v", -risk / 10).End();
            }

            o.End();
            string? tag = hostile ? "deceive" : kind == SchemeKinds.Befriend ? "social" : null;
            CostResult cost = ActCost.ForTags(w, me, tag != null ? ActTags.Of(tag) : 0UL, false, ActCost.DeedKind.Action);
            o.Key("marks").Arr();
            if (tag != null)
            {
                foreach (CostMark m in cost.Marks)
                {
                    Mark(o, m);
                }
            }

            o.End();
            if (tag != null)
            {
                CandlePreview(o, me, cost);
            }

            o.Prop("onSuccessRu", SchemeSuccessRu(kind, tName, Name(third))).Prop("onFailRu", hostile ? SchemeFailRu(kind, tName, Name(third)) : open ? null : "Не выйдет — время потрачено");
            o.Key("cost").Obj().End().End();
        }

        private int FirstCoping(CharacterId c)
        {
            InnerRow? inner = World.Roleplay.InnerOf(c);
            for (int i = 0; inner != null && i < 8; i++)
            {
                if ((inner.Coping & (1 << i)) != 0)
                {
                    return i;
                }
            }

            return 0;
        }

        /// <summary>Russian reason of an <c>rp.*</c> code.</summary>
        internal static string RpReasonRu(string code)
        {
            string c = code;
            int colon = c.IndexOf(':');
            if (colon >= 0)
            {
                c = c.Substring(0, colon);
            }

            switch (c)
            {
                case "rp.off": return "Ролевой отыгрыш выключен";
                case "rp.unknown_kind": return "Нет такого действия";
                case "rp.target_invalid": return "Не к тому человеку";
                case "rp.cooldown": return "Ещё рано: недавно уже было";
                case "rp.no_gold": return "Не хватает золота";
                case "rp.no_prestige": return "Не хватает престижа";
                case "rp.locked": return "Не в вашем нраве или делается иначе";
                case "rp.vow_not_offered": return "Этот Зарок вам не предложен";
                case "rp.vow_active": return "Зарок уже принят";
                case "rp.vow_cooldown": return "После отречения новый Зарок — не скоро";
                case "rp.no_vow": return "Зарока нет";
                case "rp.scheme_slot_busy": return "Такой замысел уже идёт";
                case "rp.not_owner": return "Это не ваш замысел";
                case "rp.no_decision_pending": return "Решать пока нечего";
                case "rp.not_known": return "Эта тайна вам неизвестна";
                case "rp.already_decided": return "Решение уже принято";
                case "rp.not_child_of_house": return "Это не дитя вашего дома";
                case "rp.age": return "Уже взрослый";
                case "rp.no_hook": return "Нет ни Узды, ни Услуги";
                case "rp.hook_cooldown": return "Узду недавно уже натягивали";
                case "rp.purpose_forbidden": return "Так её не употребить";
                default: return "Сейчас нельзя";
            }
        }

        // ------------------------------------------------------------------ rp.bonds (S20)

        private void RpBonds(JsonOut o, CharacterId c)
        {
            if (!Known(o, c))
            {
                return;
            }

            World w = World;
            o.Obj().Key("bonds").Arr();
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if (b.A != c && b.B != c)
                {
                    continue;
                }

                o.Obj();
                PersonProp(o, "with", b.Other(c));
                o.Prop("bond", Rp.BondWords[b.Kind]).Prop("arc", ArcWord(b.Arc)).Prop("step", b.Step).Prop("steps", Math.Max(4, b.Step))
                    .Prop("labelRu", Rp.BondNameRu[b.Kind]).Prop("warmth", WarmthKey(b.Tension)).Prop("warmthRu", BondWarmthRu(b.Tension)).Prop("tension", b.Tension)
                    .Prop("opinion", RoleplayOpinion.Total(w, b.Other(c), c))
                    .Prop("nextRu", b.NextNodeFrom.Days > w.Date.Days ? "не раньше " + b.NextNodeFrom.Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " г." : null)
                    .Prop("sinceRu", "с " + b.Since.Year).End();
            }

            o.End().End();
        }

        // ------------------------------------------------------------------ rp.schemes, rp.secrets (S21)

        private void RpSchemes(JsonOut o)
        {
            o.Obj();
            WriteMySchemes(o);
            WriteSchemesAgainst(o);
            o.Prop("againstEmptyRu", NothingHeardRu()).End();
        }

        private void WriteMySchemes(JsonOut o)
        {
            World w = World;
            CharacterId me = Player;
            o.Key("mine").Arr();
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Owner != me)
                {
                    continue;
                }

                bool hostile = SchemeKinds.IsHostile(s.Kind);
                int chance = SchemeChance(s);
                string tName = Name(s.Target);
                o.Obj().Prop("id", s.Id).Prop("scheme", "sch." + SchemeKinds.All[s.Kind]).Prop("nameRu", SchemeKinds.NameRu[s.Kind]).Prop("labelRu", SchemeKinds.NameRu[s.Kind])
                    .Prop("kind", hostile ? "hostile" : "personal");
                o.Key("target");
                PersonEx(o, s.Target);
                PersonProp(o, "third", s.Third);
                ref CharacterRow mr = ref w.Characters.Get(me);
                ref CharacterRow tr = ref w.Characters.Get(s.Target);
                string skill = s.Kind == SchemeKinds.Befriend ? "Слово " + mr.Diplomacy + " · расположение " + RoleplayOpinion.Total(w, s.Target, me)
                    : hostile ? "Тень " + mr.Intrigue + " против Тени " + tr.Intrigue : "Слово " + mr.Diplomacy;
                o.Prop("skillRu", skill).Prop("chancePct", chance);
                if (hostile)
                {
                    o.Prop("riskPct", (int)s.Risk);
                }
                else
                {
                    o.Key("riskPct").Null();
                }

                o.Prop("months", Math.Max((int)s.Months, (int)s.Elapsed)).Prop("monthsLeft", Math.Max(0, s.Months - s.Elapsed))
                    .Prop("monthsLeftRu", s.Months == 0 ? OpenEndedRu : "≈ " + Math.Max(1, s.Months - s.Elapsed) + " мес.").Prop("decision", s.Midpoint == 1);
                string? tag = hostile ? "deceive" : s.Kind == SchemeKinds.Befriend ? "social" : null;
                o.Key("mark");
                if (tag != null)
                {
                    FirstMark(o, ActCost.ForTags(w, me, ActTags.Of(tag), false, ActCost.DeedKind.Action));
                }
                else
                {
                    o.Null();
                }

                o.Prop("onSuccessRu", SchemeSuccessRu(s.Kind, tName, Name(s.Third))).Prop("onFailRu", hostile ? SchemeFailRu(s.Kind, tName, Name(s.Third)) : null);
                o.Key("choices").Arr();
                (int hm, int hr) = After(s, SchemeSystem.Hasten);
                (int lm, int lr) = After(s, SchemeSystem.LieLow);
                o.Obj().Prop("choice", "hasten").Prop("labelRu", "Ускорить").Prop("effRu", DecisionRu(hm, hr, hostile)).End();
                o.Obj().Prop("choice", "wait").Prop("labelRu", "Выждать").Prop("effRu", "всё как есть").End();
                o.Obj().Prop("choice", "lie_low").Prop("labelRu", "Затаиться").Prop("effRu", DecisionRu(lm, lr, hostile)).End();
                o.Obj().Prop("choice", "abandon").Prop("labelRu", "Бросить").Prop("effRu", "без последствий").End();
                o.End().End();
            }

            o.End();
        }

        /// <summary>What the sim itself makes of the choice at the midpoint: months and risk against the present ones.</summary>
        private (int Months, int Risk) After(SchemeRow s, byte choice)
        {
            var copy = new SchemeRow { Id = s.Id, Owner = s.Owner, Target = s.Target, Third = s.Third, Kind = s.Kind, Months = s.Months, Elapsed = s.Elapsed, Risk = s.Risk, Midpoint = s.Midpoint };
            SchemeSystem.Decide(World, copy, choice);
            return (copy.Months - s.Months, copy.Risk - s.Risk);
        }

        // A friendly scheme is never discovered (SchemeSystem rolls for hostile ones only): it has no risk to speak of.
        private static string DecisionRu(int months, int risk, bool hostile)
            => (months == 0 ? "срок тот же" : Signed(months) + " мес.") + (!hostile ? string.Empty : risk == 0 ? ", риск тот же" : ", риск " + Signed(risk));

        private void WriteSchemesAgainst(JsonOut o)
        {
            World w = World;
            CharacterId me = Player;
            o.Key("against").Arr();
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Target != me || !SchemeKinds.IsHostile(s.Kind))
                {
                    continue;
                }

                bool known = KnowsOfScheme(s, me);
                if (!known && s.Elapsed * 2 < s.Months)
                {
                    continue;
                }

                int pct = s.Months > 0 ? Math.Min(100, s.Elapsed * 100 / s.Months) : 30;
                o.Obj().Prop("id", s.Id).Prop("scheme", "sch." + SchemeKinds.All[s.Kind]).Prop("labelRu", SchemeKinds.NameRu[s.Kind]).Prop("ownerKnown", known);
                PersonProp(o, "owner", known ? s.Owner : CharacterId.None);
                o.Key("suspect");
                if (known)
                {
                    PersonEx(o, s.Owner);
                }
                else
                {
                    o.Null();
                }

                o.Prop("whyRu", known ? "Тайна сговора в ваших руках" : HasSpymaster() ? "Соглядатаи слышат шёпот при дворе" : "При дворе шепчутся, а вслушаться некому: место Соглядатая пусто")
                    .Prop("targetRu", "Цель — вы")
                    .Prop("progressPct", pct)
                    .Prop("strengthRu", s.Elapsed * 3 >= s.Months * 2 ? "близок к цели" : s.Elapsed * 3 >= s.Months ? "набирает силу" : "едва начат").End();
            }

            o.End();
        }

        private static string SchemeFailRu(int kind, string target, string third)
            => "Раскроется — " + target + " запомнит это надолго" + (kind == SchemeKinds.Undermine ? ", а " + third + " запомнит вашу ложь" : string.Empty);

        private static string SchemeSuccessRu(int kind, string target, string third) => kind switch
        {
            SchemeKinds.Sway => target + " с каждым месяцем теплее к вам: " + Signed(SchemeSystem.SwayStep) + ", до " + Signed(SchemeSystem.SwayMax),
            SchemeKinds.Befriend => target + " станет вам другом: расположение " + Signed(FriendOpinion) + ", и ему можно открыться, когда на душе тяжело",
            SchemeKinds.Match => "Сватовство состоится",
            SchemeKinds.Undermine => "Худым слухам поверят. О ком: " + target + ". Кто поверит: " + third,
            SchemeKinds.FindSecret => "Узнаете одну из тайн, если они есть. Чью: " + target,
            SchemeKinds.Conspiracy => "Сговор созреет",
            _ => target + " не переживёт замысла",
        };

        private void FirstMark(JsonOut o, CostResult cost)
        {
            CostMark? pick = null;
            foreach (CostMark m in cost.Marks)
            {
                if (pick == null || (m.Against && !pick.Value.Against))
                {
                    pick = m;
                }
            }

            if (pick == null)
            {
                o.Null();
            }
            else
            {
                Mark(o, pick.Value);
            }
        }

        private bool KnowsOfScheme(SchemeRow s, CharacterId me)
        {
            foreach (SecretRow sec in World.Roleplay.Secrets)
            {
                if (sec.About == s.Owner && sec.Kind == SecretKinds.Plot && sec.IsKnownBy(me))
                {
                    return true;
                }
            }

            return false;
        }

        private void RpSecrets(JsonOut o)
        {
            o.Obj();
            WriteSecretsAndHooks(o);
            o.End();
        }

        /// <summary>«Против вас» or the name of the man a found plot aims at, while it goes on; null for other secrets.</summary>
        private string? PlotAimRu(SecretRow s)
        {
            if (s.Kind != SecretKinds.Plot)
            {
                return null;
            }

            CharacterId aim = CharacterId.None;
            foreach (SchemeRow x in World.Roleplay.Schemes)
            {
                aim = x.Owner == s.About && SchemeKinds.IsHostile(x.Kind) ? x.Target : aim;
            }

            // A found plot is over: the man it aimed at is the one who remembers finding it on that day.
            foreach (CharacterId k in s.KnownBy)
            {
                aim = aim.IsNone && FoundPlotOf(k, s.About, s.Created) ? k : aim;
            }

            return aim.IsNone ? null : aim == Player ? "Против вас" : "Против кого: " + Name(aim);
        }

        /// <summary>True when <paramref name="who"/> remembers finding a scheme of <paramref name="owner"/> against himself; <paramref name="on"/> asks for that very day.</summary>
        private bool FoundPlotOf(CharacterId who, CharacterId owner, GameDate? on = null)
        {
            World w = World;
            if (who.IsNone || owner.IsNone)
            {
                return false;
            }

            List<MemoryRow> all = w.Roleplay.Memories;
            int kind = MemoryKinds.K("scheme_discovered");
            for (int i = w.Roleplay.FirstMemoryOf(who, owner); i < all.Count && all[i].Holder == who && all[i].Subject == owner; i++)
            {
                if (all[i].Kind == kind && (on == null || all[i].Date == on.Value))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the player knows that <paramref name="member"/> has plotted against him: he found the scheme or holds its secret.</summary>
        internal bool PlottedAgainstMe(CharacterId member)
        {
            if (!World.RoleplayEnabled || member.IsNone || member == Player)
            {
                return false;
            }

            bool known = FoundPlotOf(Player, member);
            foreach (SecretRow s in World.Roleplay.Secrets)
            {
                known |= s.About == member && s.IsKnownBy(Player) && PlotAimRu(s) == "Против вас";
            }

            return known;
        }

        private void WriteSecretsAndHooks(JsonOut o)
        {
            World w = World;
            CharacterId me = Player;
            o.Key("secrets").Arr();
            foreach (SecretRow s in w.Roleplay.Secrets)
            {
                if (!s.IsKnownBy(me) || s.Revealed)
                {
                    continue;
                }

                string who = Name(s.About);
                o.Obj().Prop("id", s.Id);
                o.Key("about");
                PersonEx(o, s.About);
                o.Prop("secret", SecretKinds.All[s.Kind]).Prop("labelRu", SecretKinds.NameRu[s.Kind])
                    .Prop("severity", s.Severity >= 2 ? "heavy" : "medium").Prop("severityRu", s.Severity >= 2 ? "тяжкая" : "средняя").Prop("decided", s.Decision != 0)
                    .Prop("decisionRu", s.Decision == Secrets.Hold ? "Держите в руке. Рычаг: " + (s.Severity >= 2 ? "Узда" : "Услуга") + ", на ком: " + who : s.Decision == Secrets.Keep ? "Сохранили тайну: " + who + " благодарен" : s.Decision != 0 ? "Разглашено" : null)
                    .Prop("againstRu", PlotAimRu(s)).Prop("inYourAnnalsRu", "в летописи этой партии").Prop("howRu", "Узнали в " + s.Created.Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " году");
                o.Key("choices").Arr();
                string[] choice = { "hold", "reveal", "keep" };
                string[] label = { "Держать в руке", "Разгласить", "Сохранить" };
                string[] tag = { "deceive", "truth", "mercy" };
                string[] eff = { "Рычаг: " + (s.Severity >= 2 ? "Узда" : "Услуга") + ", на ком: " + who, "Тайна станет известна всем", who + " будет благодарен" };
                for (int i = 0; i < 3; i++)
                {
                    o.Obj().Prop("choice", choice[i]).Prop("labelRu", label[i]).Prop("effRu", eff[i]).Key("mark");
                    FirstMark(o, ActCost.ForTags(w, me, ActTags.Of(tag[i]), false, ActCost.DeedKind.Action));
                    o.End();
                }

                o.End().End();
            }

            o.End();
            o.Key("hooks").Arr();
            foreach (HookRow h in w.Roleplay.Hooks)
            {
                if (h.Holder == me)
                {
                    o.Obj();
                    PersonProp(o, "over", h.Over);
                    o.Prop("strong", h.Strong).Prop("labelRu", h.Strong ? "Узда" : "Услуга").Prop("cooldownRu", h.CooldownUntil > w.Date ? "до " + h.CooldownUntil.Year : null);
                    HookPurposes(o, h);
                    o.End();
                }
            }

            o.End();
            o.Key("hooksOverMe").Arr();
            foreach (HookRow h in w.Roleplay.Hooks)
            {
                if (h.Over == me)
                {
                    o.Obj();
                    PersonProp(o, "holder", h.Holder);
                    o.Prop("strong", h.Strong).Prop("labelRu", h.Strong ? "Узда" : "Услуга").End();
                }
            }

            o.End();
        }

        // ------------------------------------------------------------------ rp.event (S13R)

        private void RpEvent(JsonOut o, int instance)
        {
            World w = World;
            int i = w.Events.IndexOf(instance);
            if (i < 0)
            {
                o.Obj().Prop("error", "no open event").End();
                return;
            }

            EventInstance inst = w.Events.Active[i];
            EventDef? d = w.EventCatalog.Find(inst.Def);
            if (d == null)
            {
                o.Obj().Prop("error", "no such event").End();
                return;
            }

            CharacterId me = inst.Owner;
            List<(CharacterId Who, string Slot, string? Role)> actors = EventActors(inst, d);
            int mainOpinion = actors.Count > 0 ? RoleplayOpinion.Total(w, actors[0].Who, me) : 0;
            bool mainFemale = actors.Count > 0 && (w.Characters.Get(actors[0].Who).Flags & CharacterFlags.Female) != 0;
            string where = inst.County.IsNone || !w.Counties.Contains(inst.County) ? "Уэссекс" : CountyName(inst.County);
            string kicker = (d.DefKind == EventDefKind.Court ? "Весть двора" : d.Historical ? "Весть" : "Весть края") + " · " + where + " · " + Seasons[w.Date.Month - 1] + " " + w.Date.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + (inst.Expires.Days > w.Date.Days ? " · ответ\u00a0за\u00a0" + (inst.Expires.Days - w.Date.Days) + "\u00a0дн." : string.Empty);
            o.Obj().Prop("instance", instance).Prop("eventId", d.Id).Prop("historical", d.Historical).Prop("titleRu", Fill(d.TitleRu, actors, Name)).Prop("textRu", Fill(d.TextRu, actors, Name))
                .Prop("kickerRu", kicker).Prop("daysLeft", Math.Max(0, inst.Expires.Days - w.Date.Days)).Prop("defaultOption", d.DefaultOption).Prop("situation", d.Situation);
            if (actors.Count > 0 && !string.IsNullOrEmpty(d.Situation))
            {
                o.Prop("replyRu", ReplyRu(d.Situation, mainOpinion, mainFemale, actors[0].Who, d.Key)).Prop("replyKindRu", "игровая реплика");
            }

            o.Key("actors").Arr();
            foreach ((CharacterId c, string slot, string? role) in actors)
            {
                bool female = (w.Characters.Get(c).Flags & CharacterFlags.Female) != 0;
                int op = RoleplayOpinion.Total(w, c, me);
                o.Obj().Prop("key", slot);
                PersonProp(o, "person", c);
                var reasons = new List<OpinionReason>();
                RoleplayOpinion.Explain(w, c, me, reasons);
                reasons.Sort((x, y) => Math.Abs(y.Amount).CompareTo(Math.Abs(x.Amount)) != 0 ? Math.Abs(y.Amount).CompareTo(Math.Abs(x.Amount)) : string.CompareOrdinal(x.TextRu, y.TextRu));
                o.Prop("labelRu", role == null || role == "ealdorman" || role == "vassal" || role == "guest" ? RankRu(c) : RoleRu(role, female) ?? RankRu(c)).Prop("opinion", op).Prop("zone", ZoneUi(op)).Prop("zoneRu", ZoneUiRu(op))
                    .Prop("topRu", reasons.Count > 0 ? reasons[0].TextRu : null).End();
            }

            o.End();
            o.Key("options").Arr();
            int hidden = 0;
            for (int k = 0; k < d.Options.Count; k++)
            {
                EventOptionDef opt = d.Options[k];
                if (!ActCost.IsOpen(w, me, opt))
                {
                    hidden++;
                    continue;
                }

                CostResult cost = ActCost.ForOption(w, me, d, k);
                o.Obj().Prop("index", k).Prop("labelRu", Fill(opt.LabelRu, actors, Name)).Prop("hintRu", Fill(opt.HintRu, actors, Name));
                if (opt.OnlyTrait != null)
                {
                    o.Prop("onlyTraitRu", "Только по нраву: " + w.RpContent.Traits.NameOf(w.RpContent.Traits.IndexOf(opt.OnlyTrait)));
                }

                o.Key("marks").Arr();
                foreach (CostMark m in cost.Marks)
                {
                    Mark(o, m);
                }

                o.End();
                CandlePreview(o, me, cost);
                OptionBadges(o, inst, opt);
                OptionRemembers(o, inst, d, opt, actors);
                o.End();
            }

            o.End();
            o.Key("hidden").Arr();
            if (hidden > 0)
            {
                o.Obj().Prop("countRu", "Есть ещё " + hidden + " " + (hidden == 1 ? "вариант" : "варианта") + " для другого нрава").End();
            }

            o.End();
            o.Key("sources").Arr();
            foreach (string s in d.Sources)
            {
                o.Str(SrcRu(s));
            }

            o.End();
            if (_rpChosen.TryGetValue(instance, out int chosen) && chosen >= 0 && chosen < d.Options.Count)
            {
                EventOutcome(o, d, chosen, mainOpinion, actors.Count > 0);
            }

            Debug(o, me, 0, 0);
            o.End();
        }

        // ------------------------------------------------------------------ rp.vow_offer (S23), rp.who_now (S22)

        private void RpVowOffer(JsonOut o)
        {
            World w = World;
            CharacterId me = Player;
            o.Obj().Key("offers").Arr();
            foreach ((VowDef v, bool chronicle) in VowSystem.Offer(w, me))
            {
                o.Obj().Prop("id", "vow." + v.Id).Prop("nameRu", v.NameRu).Prop("chronicle", chronicle);
                PersonalityDef? def = w.RpContent.Find(KeyOf(me));
                o.Prop("whyRu", chronicle ? "Так было: " + (def?.HistoricalVowRu ?? v.NameRu) : "По вашему нраву");
                o.Key("milestones").Arr();
                foreach (string m in v.MilestonesRu)
                {
                    o.Str(m);
                }

                o.End();
                o.Prop("rewardRu", v.RewardRu).Prop("failRu", v.FailRu).End();
            }

            o.End();
            VowRow? row = w.Roleplay.VowOf(me);
            o.Prop("cooldownRu", row != null && row.CooldownUntil > w.Date ? "не раньше " + row.CooldownUntil.Year : null);
            o.Prop("active", row != null && row.State == VowState.Active);
            o.End();
        }

        private void RpWhoNow(JsonOut o)
        {
            World w = World;
            CharacterId me = Player;
            RpReign reign = w.Roleplay.Reign;

            // The card opens on the day of death; the role-play hand-over (Reigns.Check, daily) may not have run yet.
            bool pending = !reign.Ruler.IsNone && reign.Ruler != me;
            CharacterId pre = pending ? reign.Ruler : reign.Predecessor;
            int reignNo = pending ? reign.Number + 1 : reign.Number;
            ref CharacterRow r = ref w.Characters.Get(me);
            InnerRow? inner = w.Roleplay.InnerOf(me);
            o.Obj();
            o.Key("person");
            PersonEx(o, me);
            o.Key("traits").Arr();
            PersonalityRow? p = w.Roleplay.PersonalityOf(me);
            for (int s = 0; p != null && s < 3; s++)
            {
                if (p.Trait[s] != PersonalityRow.NoTrait)
                {
                    Trait(o, me, p, s);
                }
            }

            o.End();
            PersonalityDef? def = w.RpContent.Find(KeyOf(me));
            o.Prop("interpretationRu", EventAhead(def) ? "Нравы — интерпретация составителей" : def?.InterpretationRu ?? "Нравы человека этой партии — их сложила игра, а не летопись");
            o.Key("predecessor");
            if (!pre.IsNone && w.Characters.Contains(pre))
            {
                PersonEx(o, pre);
                GameDate died = w.Characters.Get(pre).Death;
                o.Prop("dateRu", died.Days > 0 ? Seasons[died.Month - 1] + " " + died.Year.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
            }
            else
            {
                o.Null();
            }

            o.Prop("predecessorKinRu", pre.IsNone || !w.Characters.Contains(pre) ? "предшественнику" : KinDativeRu(pre, me));
            o.Prop("ailment", inner?.Ailment ?? false);
            Candle(o, "candle", inner?.Stress ?? 0);
            int integ = inner?.Integrity ?? 50;
            o.Key("integrity").Obj().Prop("value", integ).Prop("level", Rp.IntegrityLevel(integ)).Prop("labelRu", Rp.IntegrityLabelRu(integ)).End();
            o.Key("skills").Obj().Prop("diplomacy", r.Diplomacy).Prop("martial", r.Martial).Prop("stewardship", r.Stewardship)
                .Prop("intrigue", r.Intrigue).Prop("learning", r.Learning).End();

            // «Что вы помните»: Зарубки нового правителя о предшественнике (и обратные — что предшественник помнил о нём).
            var mine = new List<MemoryRow>();
            foreach (MemoryRow m in w.Roleplay.Memories)
            {
                if (!pre.IsNone && ((m.Holder == me && m.Subject == pre) || (m.Holder == pre && m.Subject == me)))
                {
                    mine.Add(m);
                }
            }

            mine.Sort((x, y) => x.Date.Days != y.Date.Days ? y.Date.Days.CompareTo(x.Date.Days) : x.Kind.CompareTo(y.Kind));
            o.Key("remember").Arr();
            for (int i = 0; i < mine.Count && i < 4; i++)
            {
                MemoryRow m = mine[i];
                string text;
                if (m.Holder == pre)
                {
                    text = Name(pre) + " помнил: " + StripYear(Rp.MemoryText(w, m));
                }
                else
                {
                    // Своя Зарубка из Вести — словами самого правителя («Брат назвал меня вторым при троне»).
                    string? own = Rp.FreeReason(w, m);
                    text = own != null ? "«" + own + "»" : MemoryToYouRu(m, Name(pre));
                }

                o.Obj().Prop("dateRu", m.Date.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)).Prop("textRu", text).Prop("valence", (int)m.Valence).End();
            }

            o.End();
            if (!pre.IsNone)
            {
                o.Prop("lastWordsRu", LastWordsRu(pre, me));
            }

            // «Кто рядом»: семья и Нити нового правителя.
            RpCircle circle = RpCircle.Of(w, me);
            var near = new List<CharacterId>();
            foreach (CharacterId c in circle.House)
            {
                if (near.Count < 5 && c != me && c != pre && Rp.Living(w, c))
                {
                    near.Add(c);
                }
            }

            foreach (BondRow bd in w.Roleplay.Bonds)
            {
                CharacterId other = bd.A == me ? bd.B : bd.B == me ? bd.A : CharacterId.None;
                if (near.Count < 6 && !other.IsNone && !near.Contains(other) && Rp.Living(w, other))
                {
                    near.Add(other);
                }
            }

            o.Key("near").Arr();
            foreach (CharacterId c in near)
            {
                int op = RoleplayOpinion.Total(w, c, me);
                o.Obj().Key("person");
                PersonEx(o, c);
                o.Prop("labelRu", RankRu(c)).Prop("warmthRu", ZoneUiRu(op)).End();
            }

            o.End();

            // «Что о вас думают»: двор по зонам и самая частая Зарубка.
            int devoted = 0, neutral = 0, hostile = 0, inheritedMem = 0;
            var counts = new Dictionary<int, int>();
            foreach (CharacterId c in circle.All())
            {
                int op = RoleplayOpinion.Total(w, c, me);
                if (op > 10)
                {
                    devoted++;
                }
                else if (op < -10)
                {
                    hostile++;
                }
                else
                {
                    neutral++;
                }
            }

            foreach (MemoryRow m in w.Roleplay.Memories)
            {
                if ((m.Subject == me && m.Inherited) || (pending && m.Subject == pre && m.Inherit > 0 && m.Holder != me && Rp.Living(w, m.Holder)))
                {
                    inheritedMem++;
                    int k = m.Kind;
                    counts[k] = counts.TryGetValue(k, out int v) ? v + 1 : 1;
                }
            }

            int bestKind = -1, bestN = 0, worstKind = -1, worstN = 0;
            var kinds = new List<int>(counts.Keys);
            kinds.Sort();
            foreach (int k in kinds)
            {
                int val = k < MemoryKinds.All.Length ? MemoryKinds.All[k].Valence : 0;
                if (val > 0 && counts[k] > bestN)
                {
                    bestKind = k;
                    bestN = counts[k];
                }
                else if (val < 0 && counts[k] > worstN)
                {
                    worstKind = k;
                    worstN = counts[k];
                }
            }

            string yr = (pre.IsNone ? w.Date.Year : w.Characters.Get(pre).Death.Year).ToString(System.Globalization.CultureInfo.InvariantCulture);
            o.Key("court").Obj().Prop("devoted", devoted).Prop("neutral", neutral).Prop("hostile", hostile)
                .Prop("memoryRu", bestKind >= 0 ? MemoryKinds.All[bestKind].TextRu.Replace("{год}", yr) : null).Prop("memoryCount", bestN)
                .Prop("shadowRu", worstKind >= 0 ? MemoryKinds.All[worstKind].TextRu.Replace("{год}", yr) : null).Prop("shadowCount", worstN).End();
            int bonds = 0;
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if (b.A == me || b.B == me)
                {
                    bonds++;
                }
            }

            o.Key("inherited").Obj().Prop("memories", inheritedMem).Prop("bonds", bonds).End();
            VowRow? vr = w.Roleplay.VowOf(me);
            o.Prop("vowOffer", (pending || !reign.VowChosen) && (vr == null || vr.State != VowState.Active) && VowSystem.Offer(w, me).Count > 0).Prop("reign", reignNo)
                .Prop("dateRu", (pre.IsNone || w.Characters.Get(pre).Death.Days <= 0 ? w.Date : w.Characters.Get(pre).Death).Year.ToString(System.Globalization.CultureInfo.InvariantCulture));
            o.End();
        }

        /// <summary>Who <paramref name="pre"/> was to <paramref name="me"/>, in the dative: «брату», «отцу», «дяде», «деду», «супруге»…</summary>
        private string KinDativeRu(CharacterId pre, CharacterId me)
        {
            World w = World;
            ref CharacterRow p = ref w.Characters.Get(pre);
            ref CharacterRow m = ref w.Characters.Get(me);
            bool f = p.IsFemale;
            bool Known(CharacterId c) => !c.IsNone && w.Characters.Contains(c);
            bool Siblings(CharacterId a, CharacterId b)
            {
                if (!Known(a) || !Known(b) || a == b)
                {
                    return false;
                }

                ref CharacterRow x = ref w.Characters.Get(a);
                ref CharacterRow y = ref w.Characters.Get(b);
                return (!x.Father.IsNone && x.Father == y.Father) || (!x.Mother.IsNone && x.Mother == y.Mother);
            }

            if (m.Father == pre || m.Mother == pre)
            {
                return f ? "матери" : "отцу";
            }

            if (p.Father == me || p.Mother == me)
            {
                return f ? "дочери" : "сыну";
            }

            if (m.PrimarySpouse == pre || p.PrimarySpouse == me)
            {
                return f ? "супруге" : "супругу";
            }

            if (Siblings(pre, me))
            {
                return f ? "сестре" : "брату";
            }

            if (Siblings(pre, m.Father) || Siblings(pre, m.Mother))
            {
                return f ? "тётке" : "дяде";
            }

            foreach (CharacterId parent in new[] { m.Father, m.Mother })
            {
                if (Known(parent))
                {
                    ref CharacterRow pr = ref w.Characters.Get(parent);
                    if (pr.Father == pre || pr.Mother == pre)
                    {
                        return f ? "бабке" : "деду";
                    }
                }
            }

            return f ? "предшественнице" : "предшественнику";
        }

        /// <summary>Drops the leading «в 871 » of a memory text: the year stands in its own column.</summary>
        private static string StripYear(string t)
        {
            if (!t.StartsWith("в ", StringComparison.Ordinal))
            {
                return t;
            }

            int sp = t.IndexOf(' ', 2);
            return sp > 2 && int.TryParse(t.AsSpan(2, sp - 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)
                ? (t.Substring(sp + 1).StartsWith("— ", StringComparison.Ordinal) ? t.Substring(sp + 3) : t.Substring(sp + 1))
                : t;
        }

        /// <summary>
        /// A memory the new ruler holds about the predecessor, told from the new ruler's side (view text only): the catalogue
        /// templates speak to the doer («вы помогли ему»), here the doer is the predecessor and «он» is you.
        /// </summary>
        private static string MemoryToYouRu(MemoryRow m, string who)
        {
            string id = m.Kind < MemoryKinds.All.Length ? MemoryKinds.All[m.Kind].Id : string.Empty;
            string t = id switch
            {
                "helped" => "{к} помог вам в нужде",
                "refused_help" => "{к} отказал вам в помощи",
                "gift" => "{к} одарил вас",
                "rich_gift" => "{к} щедро одарил вас",
                "gift_scorned" => "{к} отверг ваш дар",
                "loan_given" => "{к} дал вам в долг",
                "granted_land" => "{к} пожаловал вам землю",
                "denied_share" => "{к} не дал вам доли",
                "title_revoked" => "{к} отнял у вас землю",
                "council_seat" => "{к} призвал вас в витан",
                "passed_over" => "{к} обошёл вас, выбрав другого",
                "dismissed_council" => "{к} удалил вас из витана",
                "praised" => "{к} похвалил вас при всех",
                "rebuked" => "{к} упрекнул вас при всех",
                "banished" => "{к} удалил вас от двора",
                "honoured_in_hall" => "{к} почтил вас кольцом в зале",
                "fought_beside" => "вы с ним бились бок о бок",
                "saved_life" => "{к} спас вам жизнь",
                "abandoned_in_war" => "{к} бросил вас в беде",
                "paid_enemy" => "{к} откупился от врага серебром",
                "defended_land" => "{к} отстоял землю",
                "kin_fell_in_your_war" => "в войне, которую вёл {к}, пал ваш родич",
                "spared_me" => "{к} пощадил вас",
                "executed_kin" => "{к} казнил вашего родича",
                "hostage_kept_well" => "вы жили у него заложником, и {к} был к вам добр",
                "endowed_church" => "{к} дал землю обители",
                "refused_church" => "{к} отказал обители",
                "penance" => "{к} покаялся по вашему слову",
                "defied_bishop" => "{к} отверг ваш упрёк",
                "godparent" => "{к} принял вас из купели",
                "broke_sanctuary" => "{к} нарушил право убежища",
                "judged_for" => "{к} рассудил в вашу пользу",
                "judged_against" => "{к} рассудил против вас",
                "fined" => "{к} взял с вас пеню",
                "pardoned" => "{к} помиловал вас",
                "oath_sworn" => "вы клялись ему в верности",
                "oath_broken_to_me" => "{к} нарушил данное вам слово",
                "lied_to_me" => "{к} солгал вам",
                "secret_kept" => "{к} сохранил вашу тайну",
                "blackmailed" => "{к} держал вас тайной",
                "scheme_discovered" => "вы раскрыли его замысел против вас",
                "married_well" => "{к} устроил брак вашего дома",
                "match_refused" => "{к} отверг ваше сватовство",
                "mentored" => "{к} был вашим воспитателем",
                "mourned_with" => "{к} горевал вместе с вами",
                "blessed" => "перед смертью {к} благословил вас при всех",
                "reconciled" => "вы с ним примирились",
                "insulted_kin" => "{к} дал в обиду вашего родича",
                "feasted" => "{к} пировал с вами",
                "trusted_child" => "{к} доверил вам воспитание ребёнка",
                "entrusted" => "{к} дал вам поручение",
                "rumour" => "о нём ходили худые слухи",
                _ => m.Valence >= 0 ? "{к} сделал вам добро" : "{к} вас обидел",
            };
            return t.Replace("{к}", who);
        }

        private static string YearsWordRu(int n)
        {
            int a = Math.Abs(n) % 100, b = a % 10;
            return a > 10 && a < 20 ? "лет" : b == 1 ? "год" : b >= 2 && b <= 4 ? "года" : "лет";
        }

        /// <summary>Last words of the predecessor to the heir — [ИГРА] lines by their opinion, never a quotation.</summary>
        private string LastWordsRu(CharacterId pre, CharacterId heir)
        {
            int op = RoleplayOpinion.Total(World, pre, heir);
            VowRow? vr = World.Roleplay.VowOf(pre);
            if (vr != null && vr.State == VowState.Active)
            {
                return "Я не довёл начатого. Доведи ты — или откажись честно.";
            }

            return op > 30 ? "Держи их вместе. Ты справишься лучше меня."
                : op < -10 ? "Не мне тебя учить. Но помни: корона тяжелее, чем кажется."
                : "Береги землю и людей. Остальное приложится.";
        }

        // ------------------------------------------------------------------ rp.annals, rp.ruler_page, deeds (S24)

        private void RpAnnals(JsonOut o, int from, int to)
        {
            List<AnnalLine> lines = World.RpLog.Annals;
            var shown = new List<AnnalLine>();
            for (int i = 0; i < lines.Count; i++)
            {
                AnnalLine l = lines[i];
                if (l.Date.Year < from || l.Date.Year > to)
                {
                    continue;
                }

                // Мелкие дела двора (вес 1: «X и Y стали друзьями») — только если в них есть сам правитель; иначе Летопись тонет в шуме.
                if (l.Weight <= 1 && l.Person != l.Ruler && !l.Ruler.IsNone && World.Characters.Contains(l.Ruler)
                    && l.TextRu.IndexOf(Name(l.Ruler), StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                // Начало правления открывает свой день: «открыл летопись рода» и «принял власть» идут раньше Зарока того же дня.
                bool opens = l.Event == 0 && l.Person == l.Ruler && (l.TextRu.EndsWith(" летопись рода", StringComparison.Ordinal) || l.TextRu.EndsWith(" власть над родом", StringComparison.Ordinal));
                int at = shown.Count;
                while (opens && at > 0 && shown[at - 1].Date == l.Date)
                {
                    at--;
                }

                shown.Insert(at, l);
            }

            // Имена людей: строка, что начинается с имени, остаётся с заглавной после «В этот год …», прочие — со строчной.
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (CharacterId c in World.Characters)
            {
                string n = Name(c);
                int sp = n.IndexOf(' ');
                names.Add(sp > 0 ? n.Substring(0, sp) : n);
            }

            // Годы — от последнего к первому; внутри года — по порядку дней, как пишет летописец.
            o.Obj().Key("years").Arr();
            int end = shown.Count;
            while (end > 0)
            {
                int year = shown[end - 1].Date.Year;
                int begin = end - 1;
                while (begin > 0 && shown[begin - 1].Date.Year == year)
                {
                    begin--;
                }

                o.Obj().Prop("year", year).Key("lines").Arr();
                for (int i = begin; i < end; i++)
                {
                    AnnalLine l = shown[i];
                    string first = FirstWord(l.TextRu);
                    o.Obj().Prop("textRu", l.TextRu).Prop("asHistory", l.AsHistory).Prop("marginRu", l.AsHistory ? "как было" : l.Differs ? "иначе, чем было" : null)
                        .Prop("weight", l.Weight).Prop("ruler", H(l.Ruler.Packed)).Prop("date", l.Date.ToString())
                        .Prop("lowerFirst", first.Length > 0 && !names.Contains(first)).End();
                }

                o.End().End();
                end = begin;
            }

            o.End().End();
        }

        private static string FirstWord(string t)
        {
            int n = 0;
            while (n < t.Length && (char.IsLetter(t[n]) || t[n] == '-'))
            {
                n++;
            }

            return t.Substring(0, n);
        }

        private void RpRulerPage(JsonOut o, CharacterId ruler)
        {
            if (!Known(o, ruler))
            {
                return;
            }

            World w = World;
            int first = int.MaxValue, last = int.MinValue, asHist = 0, forks = 0;
            foreach (AnnalLine l in w.RpLog.Annals)
            {
                if (l.Ruler != ruler)
                {
                    continue;
                }

                first = Math.Min(first, l.Date.Year);
                last = Math.Max(last, l.Date.Year);
                if (l.Event != 0)
                {
                    forks++;
                    if (l.AsHistory)
                    {
                        asHist++;
                    }
                }
            }

            o.Obj();
            o.Key("person");
            PersonEx(o, ruler);
            ref CharacterRow rr = ref w.Characters.Get(ruler);
            bool alive = Rp.Living(w, ruler);
            int age = ((alive ? w.Date : rr.Death).Days - rr.Birth.Days) / 365;
            InnerRow? inner = w.Roleplay.InnerOf(ruler);
            int integ = inner?.Integrity ?? 50;
            o.Key("integrity").Obj().Prop("value", integ).Prop("level", Rp.IntegrityLevel(integ)).Prop("labelRu", Rp.IntegrityLabelRu(integ)).End();
            o.Prop("nameLineRu", Name(ruler) + (rr.PrimaryTitle.IsNone ? string.Empty : ", " + RankRu(ruler)))
                .Prop("yearsRu", alive ? "правит, " + age + " " + YearsWordRu(age) : "прожил " + age + " " + YearsWordRu(age));
            if (!alive && w.Roleplay.Reign.Predecessor == ruler && w.Characters.Contains(Player))
            {
                o.Prop("lastWordsRu", LastWordsRu(ruler, Player)).Prop("lastWordsKind", "игровая реплика");
            }

            o.Key("rulers").Arr();
            var seen = new List<CharacterId>();
            foreach (AnnalLine l in w.RpLog.Annals)
            {
                if (!l.Ruler.IsNone && !seen.Contains(l.Ruler) && w.Characters.Contains(l.Ruler))
                {
                    seen.Add(l.Ruler);
                    PersonEx(o, l.Ruler);
                }
            }

            o.End();
            o.Prop("reignRu", first == int.MaxValue ? null : first + "–" + (Rp.Living(w, ruler) && ruler == Player ? "…" : last.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .Prop("bynameRu", Discord.BynameRu(w, ruler));
            o.Key("traits").Arr();
            PersonalityRow? p = w.Roleplay.PersonalityOf(ruler);
            for (int s = 0; p != null && s < 3; s++)
            {
                if (p.Trait[s] != PersonalityRow.NoTrait)
                {
                    Trait(o, ruler, p, s);
                }
            }

            o.End();
            VowRow? vr = w.Roleplay.VowOf(ruler);
            VowDef? vd = vr != null ? VowCatalog.Find(vr.Vow) : null;
            if (vd != null)
            {
                int done = 0;
                for (int i = 0; i < vd.MilestonesRu.Length; i++)
                {
                    done += (vr!.Milestones & (1 << i)) != 0 ? 1 : 0;
                }

                string st = vr!.State.ToString().ToLowerInvariant();
                o.Key("vow").Obj().Prop("id", "vow." + vd.Id).Prop("nameRu", vd.NameRu).Prop("state", st)
                    .Prop("stateRu", st == "done" || st == "fulfilled" ? "исполнен" : st == "abandoned" ? "оставлен" : st == "fate" ? "прерван судьбой" : "в пути")
                    .Prop("done", done).Prop("of", vd.MilestonesRu.Length).End();
            }
            else
            {
                o.Key("vow").Null();
            }

            Deeds(o, ruler, 3);
            o.Prop("diffRu", forks > 0 ? "Правил, как было, в " + asHist + " из " + forks + " развилок" : null);
            o.End();
        }

        private void Deeds(JsonOut o, CharacterId c, int max)
        {
            List<AnnalLine> lines = World.RpLog.Annals;
            var best = new List<AnnalLine>();
            foreach (AnnalLine l in lines)
            {
                if (l.Person == c || l.Ruler == c && l.Person.IsNone)
                {
                    best.Add(l);
                }
            }

            best.Sort((a, b) => a.Weight != b.Weight ? b.Weight.CompareTo(a.Weight) : a.Date.Days.CompareTo(b.Date.Days));
            o.Key("deeds").Arr();
            for (int i = 0; i < best.Count && i < max; i++)
            {
                o.Obj().Prop("textRu", best[i].TextRu).Prop("dateRu", best[i].Date.Year.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (best[i].AsHistory || best[i].Differs)
                {
                    o.Prop("asHistory", best[i].AsHistory);
                }
                else
                {
                    o.Key("asHistory").Null();
                }

                o.End();
            }

            o.End();
        }

        // ------------------------------------------------------------------ rp.occasion, rp.court_circle

        private void RpOccasion(JsonOut o, CharacterId target)
        {
            if (!Known(o, target))
            {
                return;
            }

            Occasion(o, target);
        }

        private void Occasion(JsonOut o, CharacterId c)
        {
            World w = World;
            CharacterId me = Player;
            if (c == me || !Rp.Living(w, c) || !Rp.Living(w, me))
            {
                o.Obj().End();
                return;
            }

            string? action = null;
            string? text = null;
            if (Interactions.Check(w, me, Interactions.Find("reconcile"), c, 0) == null)
            {
                action = "reconcile";
                text = "Он помнит обиду. Примириться?";
            }
            else if (Interactions.Check(w, me, Interactions.Find("wergild"), c, 0) == null)
            {
                action = "wergild";
                text = "Между вами кровь. Заплатить виру?";
            }
            else if (Interactions.Check(w, me, Interactions.Find("confide"), c, 0) == null && (w.Roleplay.InnerOf(me)?.Stress ?? 0) >= 100)
            {
                action = "confide";
                text = "На душе тяжело. Открыться другу?";
            }

            if (action == null)
            {
                o.Obj().End();
                return;
            }

            o.Obj().Prop("action", action).Prop("textRu", text).Prop("target", H(c.Packed)).End();
        }

        private void RpCourtCircle(JsonOut o)
        {
            World w = World;
            CharacterId me = Player;
            var circle = new List<KeyValuePair<int, CharacterId>>();
            foreach (CharacterId c in RpCircle.Of(w, me).All())
            {
                if (!Rp.Adult(w, c))
                {
                    continue;
                }

                int score = Math.Abs(RoleplayOpinion.Total(w, c, me));
                BondRow? b = Rp.AnyBond(w, me, c);
                if (b != null)
                {
                    score += 100;
                }

                circle.Add(new KeyValuePair<int, CharacterId>(score, c));
            }

            circle.Sort((a, b) => a.Key != b.Key ? b.Key.CompareTo(a.Key) : a.Value.CompareTo(b.Value));
            o.Obj().Key("circle").Arr();
            for (int i = 0; i < circle.Count && i < 7; i++)
            {
                CharacterId c = circle[i].Value;
                BondRow? b = Rp.AnyBond(w, me, c);
                string tag = b != null ? Rp.BondNameRu[b.Kind] : RoleplayOpinion.Zone(RoleplayOpinion.Total(w, c, me)) switch
                {
                    "hostile" => "Недруг",
                    "cold" => "Холоден",
                    "close" => "Предан",
                    "warm" => "Расположен",
                    _ => "При дворе",
                };
                GameDate seen = default;
                foreach (KeyValuePair<CharacterId, GameDate> kv in w.Roleplay.Director.LastMainActors)
                {
                    if (kv.Key == c && kv.Value > seen)
                    {
                        seen = kv.Value;
                    }
                }

                o.Obj();
                PersonProp(o, "person", c);
                int op = RoleplayOpinion.Total(w, c, me);
                o.Prop("tagRu", tag).Prop("opinion", op).Prop("zone", ZoneUi(op)).Prop("plots", PlotsAgainst(c, me)).Prop("lastSeenRu", seen.Days > 0 ? Seasons[seen.Month - 1] + " " + seen.Year : null)
                    .Prop("newFace", w.Characters.Get(c).Birth.AddYears(16).Days >= w.Date.Days - 365).End();
            }

            o.End().Prop("limit", 7).End();
        }

        private void RpDirectorDebug(JsonOut o)
        {
            if (!_rpDebug)
            {
                o.Obj().Prop("error", "debug off").End();
                return;
            }

            World w = World;
            List<DirectorCandidate> list = CourtEventDirector.Eligible(w, Balance, Player, CourtEventDirector.WarAtTheGates(w, Player));
            o.Obj().Key("eligible").Arr();
            foreach (DirectorCandidate c in list)
            {
                o.Obj().Prop("eventId", c.Def.Id).Prop("weight", (c.Weight / 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + (c.Weight % 100).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
                o.Key("why").Arr();
                foreach (string s in c.Why)
                {
                    o.Str(s);
                }

                o.End().End();
            }

            o.End().Prop("silentMonths", w.Roleplay.Director.Silent).End();
        }

        // ------------------------------------------------------------------ Advance: rpEvents, rpToasts (§18.8)

        private void WriteRp(JsonOut o)
        {
            World w = World;
            o.Key("rpEvents").Arr();
            List<int> evs = w.RpLog.RpEvents;
            for (; _rpEventCursor < evs.Count; _rpEventCursor++)
            {
                int id = evs[_rpEventCursor];
                int i = w.Events.IndexOf(id);
                if (i < 0 || _replaying)
                {
                    continue;
                }

                EventDef? d = w.EventCatalog.Find(w.Events.Active[i].Def);
                if (d == null || w.Events.Active[i].Owner != Player)
                {
                    continue;
                }

                o.Obj().Prop("instance", id).Prop("eventId", d.Id).Prop("titleRu", d.TitleRu).Prop("autopause", d.Breaking ? "AP15" : "AP14").End();
            }

            o.End();
            o.Key("rpToasts").Arr();
            List<RpToast> toasts = w.RpLog.Toasts;
            for (; _rpToastCursor < toasts.Count; _rpToastCursor++)
            {
                RpToast t = toasts[_rpToastCursor];
                if (_replaying || (t.Plot != null && _settings.Mode(PlotKey(t.Plot.Value)) != "toast"))
                {
                    continue;
                }

                o.Obj().Prop("kind", t.Kind).Prop("textRu", t.TextRu).Prop("person", t.Person.IsNone ? null : H(t.Person.Packed)).Prop("occasion", t.Occasion).End();
            }

            o.End();
        }
    }
}
