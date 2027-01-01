using System;
using System.Collections.Generic;
using System.Linq;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// «Строй и Круг» for the page (23 §7.3): the строй of an army on its sheet (<c>army → array</c>) and the forecast
    /// <c>array_preview</c>; at the table — the строй the player stands in, the Готовые строи with their chances, the advice of the
    /// commander on the line and on the Наказ. The rules are those of <see cref="LineFormations"/> and <see cref="LinePolicy"/>;
    /// here are only the words.
    /// </summary>
    public sealed partial class Session
    {
        private static readonly string[] CountGenRu = { "ни одной", "одной", "двух", "трёх", "четырёх", "пяти", "шести", "семи", "восьми", "девяти", "десяти" };

        /// <summary>The строй of the player behind a board that awaits the line.</summary>
        private sealed class LineBoardArray
        {
            /// <summary>Id of the Готовый строй that stands; null — by hand or as the commander put it.</summary>
            public string? Formation { get; set; }

            /// <summary>What was mended; null — nothing.</summary>
            public string? FixedRu { get; set; }

            /// <summary>By whose строй the side stands, when other armies have joined; null — one army.</summary>
            public string? LeadArmyRu { get; set; }
        }

        // ------------------------------------------------------------------ the sheet of an army

        // array{} — the строй of an own army outside a battle; null for any other army.
        private void WriteArray(JsonOut o, ArmyId id, in ArmyRow a)
        {
            o.Key("array");
            LineRules? line = LineTable;
            if (a.Owner != Player || line == null || !Rules!.Catalog.Enabled)
            {
                o.Null();
                return;
            }

            LineArrayPlan now = LineFormations.Of(World, Rules, id);
            string? why = new SetArrayCommand(Player, id, line.Formations[line.FormationDefault].Id).Validate(World, Balance);
            o.Obj().Prop("canEdit", why == null).Prop("whyNotRu", why == null ? null : LineReasonRu(why));
            WritePlan(o, now);
            o.Prop("formation", now.Formation == ArmyRow.ManualFormation ? null : LineFormations.ByNumber(line, now.Formation).Id);
            o.Key("formations").Arr();
            foreach (LineFormationDef f in line.Formations)
            {
                LineArrayPlan plan = LineFormations.Plan(World, Rules, id, f.Id);
                o.Obj().Prop("id", f.Id).Prop("nameRu", FormationName(f)).Prop("textRu", SharesRu(f)).Prop("sourceRu", f.SourceRu);
                o.Prop("ok", plan.Refusal == null).Prop("whyNotRu", plan.Refusal == null ? null : LineReasonRu(plan.Refusal));
                if (plan.Refusal == null)
                {
                    WritePlan(o, plan);
                }
                else
                {
                    o.Key("cols").Null().Key("reserve").Arr().EndArr();
                }

                o.End();
            }

            o.EndArr();
            WritePower(o, now);
            o.Prop("fixedRu", now.FixedRu.Length > 0 ? now.FixedRu : null).End();
        }

        /// <summary><c>array_preview</c> {army, cols, reserve | formation}: whether command 72 would take the строй, and the Мощь of its Колонны (23 §7.3).</summary>
        private void FArrayPreview(JsonOut o, JsonValue args)
        {
            SetArrayCommand? cmd = CommandMapper.ArrayOf(this, args);
            string? why = LineTable == null ? "army cards are not loaded" : cmd == null ? null : cmd.Validate(World, Balance);
            LineArrayPlan? plan = cmd == null || why != null ? null
                : cmd.Formation.Length > 0 ? LineFormations.Plan(World, Rules!, cmd.Army, cmd.Formation) : LineFormations.Plan(World, Rules!, cmd.Army, cmd.Cols, cmd.Reserve);
            o.Obj().Prop("ok", plan != null).Prop("whyNotRu", plan != null ? null : why == null ? "Не назван строй: нужны карты по Колоннам или имя строя" : LineReasonRu(why));
            WritePlan(o, plan);
            WritePower(o, plan);
            o.End();
        }

        // cols, reserve — the ids of the cards; null for a refused preview.
        private static void WritePlan(JsonOut o, LineArrayPlan? plan)
        {
            if (plan == null || plan.Refusal != null)
            {
                o.Key("cols").Null().Key("reserve").Null();
                return;
            }

            o.Key("cols").Arr();
            for (int c = 0; c <= plan.Cols.Length; c++)
            {
                if (c == plan.Cols.Length)
                {
                    o.EndArr().Key("reserve");
                }

                o.Arr();
                foreach (int card in c < plan.Cols.Length ? plan.Cols[c] : plan.Reserve)
                {
                    o.Num(card);
                }

                o.EndArr();
            }
        }

        private static void WritePower(JsonOut o, LineArrayPlan? plan)
        {
            o.Key("colsPower");
            if (plan == null)
            {
                o.Null();
                return;
            }

            o.Arr();
            foreach (int p in plan.ColsPower)
            {
                o.Num(p);
            }

            o.EndArr();
        }

        // ------------------------------------------------------------------ words

        private string FormationName(LineFormationDef f) => f.NameFor(World.Characters.Contains(Player) ? TraitCatalog.CultureGroup(World.Characters.Get(Player).Culture) : string.Empty);

        // The shares are data (battle.yaml → formations): the line only reads them out.
        private static string SharesRu(LineFormationDef f)
        {
            string text = f.ShareByPlace
                ? "Доля Мощи, из 100: " + N(f.Strong) + " — Колонне на высоте, остальное — двум другим поровну"
                : "Доля Мощи, из 100: слева " + N(f.Share[0]) + ", в Середине " + N(f.Share[1]) + ", справа " + N(f.Share[2]);
            return f.ReserveByCommander ? text : text + ". Запас пуст";
        }

        /// <summary>A refusal of the commands 65 and 72 in words; the limits it names are read from the rules.</summary>
        private string LineReasonRu(string why)
        {
            const string Few = "too few cards for the formation ";
            LineRules? line = LineTable;
            if (line != null)
            {
                int f = why.StartsWith(Few, StringComparison.Ordinal) ? line.FormationIndex(why.Substring(Few.Length)) : -1;
                if (f >= 0)
                {
                    int cards = line.Formations[f].MinCards;
                    return "Для строя «" + FormationName(line.Formations[f]) + "» нужно не меньше " + (cards < CountGenRu.Length ? CountGenRu[cards] : N(cards)) + (cards == 1 ? " карты" : " карт");
                }

                switch (why)
                {
                    case "too many cards in the reserve": return ReserveCardsRu(line);
                    case "the reserve is too strong": return ReservePowerRu(line);
                }
            }

            return Ru.Reason(why);
        }

        // ------------------------------------------------------------------ the table: the line

        // What stands when a battle of the world opens (23 §4.1 п. 2, 11).
        private LineBoardArray ArrayOf(in PhasedBattleRow row, int me)
        {
            var a = new LineBoardArray();
            LineArray now = LineFormations.Effective(World, row.Setup, true);
            if (row.Line.Columns == 1 || !((ReadOnlySpan<byte>)now.State.Col[me]).SequenceEqual(row.Line.Col[me]))
            {
                // A Стычка has no строй; a line that is not the one in force any more is named by nobody's.
                return a;
            }

            a.Formation = now.Formation?.Id;
            a.FixedRu = now.FixedRu.Length > 0 ? now.FixedRu : null;
            if (now.Others && World.Armies.Contains(now.Lead))
            {
                a.LeadArmyRu = LeadArmyRu(now.Lead, row.Setup.Of(me).Source.Armies);
            }

            return a;
        }

        // «Строй — по войску короля; Подмога и союзники расставлены по нему».
        private string LeadArmyRu(ArmyId lead, List<ArmyId> armies)
        {
            bool relief = false;
            bool own = false;
            bool allies = false;
            foreach (ArmyId id in armies)
            {
                if (id == lead || !World.Armies.Contains(id))
                {
                    continue;
                }

                ArmyRow r = World.Armies.Get(id);
                bool mine = r.Owner == Player;
                bool help = mine && (r.Flags & ArmyFlags.Relief) != 0;
                relief |= help;
                own |= mine && !help;
                allies |= !mine;
            }

            var who = new List<string>();
            if (relief)
            {
                who.Add("Подмога");
            }

            if (own)
            {
                who.Add(who.Count == 0 ? "другие наши войска" : "другие войска");
            }

            if (allies)
            {
                who.Add("союзники");
            }

            bool king = World.Armies.Get(lead).Commander == Player && World.TopTier(Player) >= TitleTier.Kingdom && !World.Characters.Get(Player).IsFemale;
            string text = "Строй — по " + (king ? "войску короля" : "крупнейшему нашему войску");
            string names = who.Count < 3 ? string.Join(" и ", who) : who[0] + ", " + who[1] + " и " + who[2];
            return who.Count == 0 ? text : text + "; " + names + (who.Count == 1 && relief ? " расставлена по нему" : " расставлены по нему");
        }

        private static LineState Laid(LineBoard b, IReadOnlyList<byte> line)
        {
            LineState s = b.State.Clone();
            for (int i = 0; i < line.Count; i++)
            {
                s.Col[b.Player][i] = line[i];
            }

            return s;
        }

        // cols, reserve — the ids of the player's cards by their places.
        private static void WriteLayout(JsonOut o, LineBoard b, IReadOnlyList<byte> line)
        {
            o.Key("cols").Arr();
            for (int c = 0; c <= b.State.Columns; c++)
            {
                bool reserve = c == b.State.Columns;
                if (reserve)
                {
                    o.EndArr().Key("reserve");
                }

                o.Arr();
                for (int i = 0; i < line.Count; i++)
                {
                    if (line[i] == (reserve ? LineState.ReserveCol : c))
                    {
                        o.Num(b.OwnId(i));
                    }
                }

                o.EndArr();
            }
        }

        // mine, formations, adviser, worstRu — while the battle awaits the line.
        private void WriteDeployChoice(JsonOut o, LineBoard b)
        {
            if (b.Phase != LineSandboxPhase.Deploy)
            {
                return;
            }

            LineState s = b.State;
            o.Key("mine").Obj();
            WriteLayout(o, b, s.Col[b.Player]);
            o.Prop("formation", b.Stand?.Formation).Prop("fixedRu", b.Stand?.FixedRu).Prop("leadArmyRu", b.Stand?.LeadArmyRu).End();

            int advised = b.CommanderLine == null ? -1 : ChanceOf(b, Laid(b, b.CommanderLine));
            o.Key("formations").Arr();
            for (int i = 0; s.Columns > 1 && i < b.Rules.Formations.Count; i++)
            {
                LineFormationDef f = b.Rules.Formations[i];
                string? why = LineFormations.Code(f, LineFormations.Fits(b.Rules, f, s, b.Player));
                o.Obj().Prop("id", f.Id).Prop("nameRu", FormationName(f)).Prop("ok", why == null).Prop("whyNotRu", why == null ? null : LineReasonRu(why));
                if (why != null)
                {
                    o.Key("cols").Null().Key("reserve").Arr().EndArr().Key("chance").Null().Key("warnRu").Null();
                }
                else
                {
                    LineState laid = s.Clone();
                    LineFormations.Lay(b.Rules, f, laid, b.Player);
                    WriteLayout(o, b, laid.Col[b.Player]);
                    int chance = ChanceOf(b, laid);
                    o.Prop("chance", chance).Prop("warnRu", advised - chance > b.Rules.FormationWarnPoints ? "на " + N(advised - chance) + " хуже, чем у воеводы" : null);
                }

                o.Prop("sourceRu", f.SourceRu).End();
            }

            o.EndArr().Key("adviser");
            if (b.CommanderLine == null)
            {
                o.Null();
            }
            else
            {
                o.Obj();
                WriteLayout(o, b, b.CommanderLine);
                // He sees the enemy stand; what stands already and is no worse he leaves (23 §4.1 п. 4).
                bool keep = Enumerable.SequenceEqual(s.Col[b.Player], b.CommanderLine);
                o.Prop("chance", advised).Prop("textRu", "Совет воеводы: " + (keep ? "оставить этот строй — " : "его строй — ") + N(advised) + " из 100").End();
            }

            o.Prop("worstRu", WorstRu(b));
        }

        // «Слабее всего слева: враг там сильнее вдвое»: the Колонна of the highest «Надо», of equal ones — where the enemy is stronger.
        private static string? WorstRu(LineBoard b)
        {
            LineState s = b.State;
            if (s.Columns == 1)
            {
                return null;
            }

            int worst = -1;
            bool equal = true;
            var need = new int[s.Columns];
            var ours = new long[s.Columns];
            var theirs = new long[s.Columns];
            for (int c = 0; c < s.Columns; c++)
            {
                LineNeedView v = LineBuild.Explain(b.Rules, s, c, LineOrder.None, LineOrder.None);
                need[c] = Attacks(b) ? v.NeedAttacker : v.NeedDefender;
                ours[c] = Math.Max(1, Attacks(b) ? v.PowerAttacker : v.PowerDefender);
                theirs[c] = Attacks(b) ? v.PowerDefender : v.PowerAttacker;
                long gap = worst < 0 ? 1 : need[c] != need[worst] ? need[c] - need[worst] : (theirs[c] * ours[worst]) - (theirs[worst] * ours[c]);
                equal &= worst < 0 || gap == 0;
                worst = gap > 0 ? c : worst;
            }

            if (equal)
            {
                return null;
            }

            // How many halves the enemy is stronger by, to the nearest: 3 — «в полтора раза».
            long halves = ((4 * theirs[worst]) + ours[worst]) / (2 * ours[worst]);
            string how = theirs[worst] <= ours[worst] ? "там Надо " + N(need[worst]) + "+"
                : "враг там " + (halves <= 2 ? "немного сильнее" : halves == 3 ? "сильнее в полтора раза" : halves < 6 ? "сильнее вдвое" : halves < 8 ? "сильнее втрое" : halves < 10 ? "сильнее вчетверо" : "сильнее многократно");
            return "Слабее всего " + WhereRu[worst] + ": " + how;
        }

        // ------------------------------------------------------------------ the table: the Наказ

        // advice{} — the Наказ the commander would give for this round (23 §5.2); null when no Наказ is awaited.
        private static void WriteAdvice(JsonOut o, LineBoard b)
        {
            o.Key("advice");
            if (b.Phase != LineSandboxPhase.Order || b.Advice == null)
            {
                o.Null();
                return;
            }

            LineRules rules = b.Rules;
            LineState s = b.State;
            LineOrder order = b.Advice.Value;
            o.Obj().Prop("kind", OrderIds[(int)order.Kind]);
            NumOrNull(o.Key("col"), order.Col);
            NumOrNull(o.Key("unit"), order.Kind == LineOrderKind.Unit ? UnitId(b, s, b.Player, order.Unit) : -1);
            o.Prop("card", order.Kind == LineOrderKind.Card ? rules.Cards[order.Card].Id : null);

            int[] was = NeedsOf(b, s, LineOrder.None);
            int[] now = NeedsOf(b, s, order);
            string text = OrderRu(b, s, b.Player, order);
            if (order.Kind == LineOrderKind.None)
            {
                var legal = new List<LineOrder>();
                LinePolicy.Orders(rules, s, b.Player, legal, b.Step);
                text += legal.Count > 1 ? ": другой Наказ сейчас не лучше" : ": выбирать не из чего";
            }
            else if (order.Col >= 0 && was[order.Col] != now[order.Col])
            {
                text += ": Надо " + N(was[order.Col]) + "+ станет " + N(now[order.Col]) + "+";
            }

            o.Prop("textRu", text).Prop("whyRu", AdviceWhyRu(b, s, order));
            WriteNeeds(o, b, s, order);
            o.Prop("open", b.Step <= rules.AdviceOpenUntilStep).End();
        }

        private static int[] NeedsOf(LineBoard b, LineState s, in LineOrder order)
        {
            var needs = new int[s.Columns];
            LineBuild.NeedsIf(b.Rules, s, b.Player, order, needs);
            for (int c = 0; c < needs.Length; c++)
            {
                needs[c] = Attacks(b) ? needs[c] : LineBuild.NeedOfDefender(needs[c]);
            }

            return needs;
        }

        // Why: what the Наказ does, in the words of the data.
        private static string? AdviceWhyRu(LineBoard b, LineState s, in LineOrder order)
        {
            LineRules rules = b.Rules;
            if (order.Kind == LineOrderKind.Card)
            {
                return CardNoteRu(b, s, rules.Cards[order.Card], order) ?? rules.Cards[order.Card].TextRu;
            }

            if (order.Kind != LineOrderKind.Unit)
            {
                return rules.OrderText(OrderIds[(int)order.Kind])?.TextRu;
            }

            var notes = new List<string>();
            if (s.IsShaken(b.Player, order.Col))
            {
                notes.Add("Колонна дрогнула — отряд её поддержит");
            }

            LineNeedView v = LineBuild.Explain(rules, LineBuild.After(rules, s, b.Player, order), order.Col, Mine(b, order, true), Mine(b, order, false));
            if (v.Parts.Exists(p => p.Kind == LinePartKind.Fresh && p.Side == b.Player))
            {
                notes.Add("Свежие силы — в этом Круге");
            }

            return notes.Count > 0 ? string.Join("; ", notes) : "Отряд останется в Колонне до конца боя";
        }
    }
}
