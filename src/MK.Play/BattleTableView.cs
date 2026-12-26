using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// «Ратный стол» for the host (19 §10.3–10.5): the <c>battles</c> view, the <c>battle_report</c> event and the
    /// <c>battle_log</c> query. The battles also carry the old fields (<c>phase</c>, <c>phaseIndex</c>, <c>played</c>, hand
    /// <c>value</c>) for the old screens.
    /// </summary>
    public sealed partial class Session
    {
        private static readonly string[] TerrainIds = { "plain", "floodplain", "hills", "forest", "mountains", "marsh" };
        private static readonly string[] TerrainNamesRu = { "равнина", "пойма", "холмы", "лес", "горы", "болото" };
        private static readonly string[] ClassNamesRu = { "Ополчение", "Копейщики", "Тяжёлая пехота", "Лучники", "Лёгкая конница", "Тяжёлая конница", "Осадные машины" };

        private string BattlesJson()
        {
            World w = World;
            var o = new JsonOut();
            o.Arr();
            WarExt? ext = Sim.Warfare?.Ext(w);
            Span<int> hand = stackalloc int[8];
            foreach (PendingBattleView b in WarThreats.Battles(w, Player))
            {
                int i = w.Wars.Ext.Attack.BattleIndex(b.Id);
                BattleSetup? s = ext?.SetupOf(w, b.Id);
                DiceRecord? rec = w.Wars.Log.LiveDice(b.Id);
                if (i < 0 || s == null || rec == null)
                {
                    continue;
                }

                PhasedBattleRow row = w.Wars.Ext.Attack.Battles[i];
                DiceState st = row.Dice;
                bool att = b.Attacker;
                int round = st.Decided ? Math.Min(2, (int)st.EndedRound) : st.Round;
                o.Obj().Prop("id", b.Id).Prop("county", CountyKey(b.County)).Prop("place", CountyName(b.County))
                    .Prop("title", TitleOf(rec)).Prop("great", s.Great?.Id)
                    .Prop("date", Ru.Date(row.Started)).Prop("endsOn", Ru.Date(new GameDate(row.EndDay))).Prop("days", Math.Max(1, row.EndDay - row.Started.Days))
                    .Prop("round", round).Prop("roundRu", RoundRu(round, s.Skirmish)).Prop("roundEnds", Ru.Date(row.PhaseEnds)).Prop("skirmish", s.Skirmish)
                    .Prop("me", att ? "att" : "def");
                WriteTerrain(o, s.Terrain);
                o.Prop("river", s.A.River).Prop("fort", s.Fort);
                o.Key("sides").Arr();
                WriteSide(o, rec, true, att ? "mine" : "enemy", att, st.MoraleA, s.A);
                WriteSide(o, rec, false, att ? "enemy" : "mine", !att, st.MoraleD, s.D);
                o.End();
                o.Key("rounds").Arr();
                foreach (DiceRoundRecord r in rec.Rounds)
                {
                    WriteRound(o, r, s.Skirmish);
                }

                o.End();

                // The hand, the base card and the bands — while the battle is open. The chance now is computed once per battle
                // on the setup already built (R10), not once per card.
                Fx nowAtt = DiceBattle.Odds(s, st, true, 0, DiceBattle.NoCard);
                o.Key("hand").Arr();
                if (!st.Decided)
                {
                    int n = ext!.Hand(w, b.Id, st.Round, att, hand);
                    for (int k = 0; k < n; k++)
                    {
                        WriteHandCard(o, s, st, nowAtt, att, hand[k]);
                    }
                }

                o.End();
                int hold = DiceBattle.HoldLine(s);
                o.Key("base");
                if (!st.Decided && hold >= 0)
                {
                    WriteHandCard(o, s, st, nowAtt, att, hold);
                }
                else
                {
                    o.Null();
                }

                // Scouting (19 §5.5): the enemy committed its card when the round opened, and this is the card it will play.
                int foeCard = WarExt.KnownEnemyCard(row, att);
                BattleCardDef? fc = foeCard >= 0 && foeCard < s.Rules.Attacks.Cards.Count ? s.Rules.Attacks.Cards[foeCard] : null;
                o.Key("enemyCard").Obj().Prop("known", fc != null).Prop("stance", fc != null && fc.Stance != CardStance.None ? DiceBattle.StanceId(fc.Stance) : null)
                    .Prop("id", fc?.Id).Prop("nameRu", fc?.NameRu).Prop("stanceRu", fc != null && fc.Stance != CardStance.None ? DiceBattle.StanceRu(fc.Stance) : null).End();
                o.Prop("canRetreat", !st.Decided && st.Round >= 1);
                Fx p = nowAtt;
                Fx lo = DiceBattle.Odds(s, st, att, -1, DiceBattle.NoCard);
                Fx hi = DiceBattle.Odds(s, st, att, 1, DiceBattle.NoCard);
                Fx ours = att ? p : Fx.One - p;
                Fx oursLo = att ? lo : Fx.One - lo;
                Fx oursHi = att ? hi : Fx.One - hi;
                o.Prop("chance", Pct(ours)).Prop("chanceLo", Pct(Fx.Min(oursLo, oursHi))).Prop("chanceHi", Pct(Fx.Max(oursLo, oursHi)))
                    .Prop("forecast", Ru.Forecast(WarMath.ForecastOf(ours)))
                    .Prop("decided", st.Decided).Prop("winner", st.Decided ? (st.Winner > 0 ? "att" : "def") : null);

                // The old fields (16 §2.5 screens).
                o.Prop("phase", b.Phase.ToString()).Prop("phaseIndex", (int)b.Phase).Prop("phaseRu", RoundRu(round, s.Skirmish))
                    .Prop("phaseEnds", Ru.Date(b.PhaseEnds)).Prop("attacker", att).Prop("played", b.Played)
                    .Prop("p0", row.P0, 2).Prop("p1", row.P1, 2);
                o.End();
            }

            o.End();
            return o.ToString();
        }

        private static int Pct(Fx p) => p < Fx.Zero ? -1 : (p * 100).RoundToInt();

        private static string RoundRu(int round, bool skirmish) => skirmish ? "Сеча" : DiceBattle.RoundName(Math.Min(2, round));

        private string TitleOf(DiceRecord rec) => rec.GreatRu.Length > 0 ? rec.GreatRu : "Битва — " + CountyName(rec.County);

        private static void WriteTerrain(JsonOut o, int t)
        {
            o.Key("terrain").Obj().Prop("id", t >= 0 && t < TerrainIds.Length ? TerrainIds[t] : "plain").Prop("ru", t >= 0 && t < TerrainNamesRu.Length ? TerrainNamesRu[t] : "равнина").End();
        }

        // The same numbers as WarExt.CardPreview and PhasedChance, on the setup the view already holds.
        private void WriteHandCard(JsonOut o, BattleSetup s, in DiceState st, Fx nowAtt, bool att, int index)
        {
            BattleCardDef c = s.Rules.Attacks.Cards[index];
            Fx pa = DiceBattle.Odds(s, st, att, 0, (sbyte)index);
            Fx pv = att ? pa : Fx.One - pa;
            int gain = Pct(pv) - Pct(att ? nowAtt : Fx.One - nowAtt);
            o.Obj().Prop("id", c.Id).Prop("index", index).Prop("nameRu", c.NameRu).Prop("stance", DiceBattle.StanceId(c.Stance)).Prop("stanceRu", c.Stance == CardStance.None ? null : DiceBattle.StanceRu(c.Stance))
                .Prop("textRu", c.TextRu).Prop("condRu", c.CondRu).Prop("hintRu", c.HintRu).Prop("ok", true).Prop("src", c.Src).Prop("rel", c.Rel)
                .Prop("from", GrantedBy(s.Side(att), c.Id)).Prop("value", gain);
            o.Key("preview").Obj().Prop("chance", Pct(pv)).End();
            o.End();
        }

        // The card that gives an action card to the deck (19 §5.6), by name; null for the base cards and the leaders' cards.
        private string? GrantedBy(DiceSide side, string card)
        {
            foreach (DiceUnit u in side.Units)
            {
                if (u.Def != null && u.Def.Grants.Contains(card))
                {
                    return UnitNameOf(u.Id, u.Kind, u.Origin, u.Leader, World.Armies.Contains(u.Army) ? World.Armies.Get(u.Army).Owner : CharacterId.None, u.Class);
                }
            }

            return null;
        }

        private string UnitNameOf(int id, int kind, CountyId origin, CharacterId leader, CharacterId owner, int cls)
        {
            UnitKindDef? d = kind >= 0 && Rules != null ? Rules.Catalog.Kind(kind) : null;
            if (d == null)
            {
                return cls >= 0 && cls < ClassNamesRu.Length ? ClassNamesRu[cls] : "Войско";
            }

            var row = new ArmyUnitRow { Id = id, Kind = (ushort)kind, Origin = origin, Leader = leader };
            return UnitName(row, d, owner);
        }

        // One side of 19 §10.3 from the record: lead, nobles with their fates, the cards (up to 4), Дух, chips, tendency.
        private void WriteSide(JsonOut o, DiceRecord rec, bool attacker, string rel, bool exact, int morale, DiceSide? live)
        {
            DiceSideRecord r = attacker ? rec.A : rec.D;
            o.Obj().Prop("side", attacker ? "att" : "def").Prop("rel", rel).Key("men");
            if (exact)
            {
                o.Num(r.Men);
            }
            else
            {
                o.Null();
            }

            o.Prop("menText", MenText(r.Men, exact ? "exact" : "seen"));
            CharacterId lead = r.Commander.IsNone ? r.Lead : r.Commander;
            o.Key("lead");
            if (World.Characters.Contains(lead))
            {
                o.Obj().Prop("id", H(lead.Packed)).Prop("name", Name(lead)).Prop("nameGen", NameGen(lead)).Prop("portrait", Portrait(lead)).Prop("martial", r.Martial).End();
            }
            else
            {
                o.Obj().Prop("name", attacker ? "Нападающие" : "Оборона").End();
            }

            o.Key("nobles").Arr();
            foreach (CharacterId n in r.Nobles)
            {
                if (!World.Characters.Contains(n))
                {
                    continue;
                }

                o.Obj().Prop("id", H(n.Packed)).Prop("name", Name(n)).Prop("prowess", World.Characters.Get(n).Prowess).Prop("state", FateState(rec, n)).End();
            }

            o.End();
            var units = new List<DiceUnitRecord>(r.Units);
            units.Sort((x, y) => y.Before != x.Before ? y.Before.CompareTo(x.Before) : x.Id.CompareTo(y.Id));
            o.Key("units").Arr();
            for (int i = 0; i < units.Count && i < 4; i++)
            {
                DiceUnitRecord u = units[i];
                o.Obj().Prop("kind", u.Kind >= 0 && Rules != null ? Rules.Catalog.Kind(u.Kind)?.Id : null).Prop("nameRu", UnitNameOf(u.Id, u.Kind, u.Origin, u.Leader, u.Owner, u.Class)).Key("men");
                if (exact)
                {
                    o.Num(u.Before);
                }
                else
                {
                    o.Null();
                }

                o.End();
            }

            o.End();
            o.Prop("more", Math.Max(0, units.Count - 4)).Prop("morale", morale).Prop("moraleStart", r.MoraleStart);
            o.Key("moraleParts").Arr();
            foreach (DiceChip c in r.MoraleParts)
            {
                if (exact)
                {
                    o.Obj().Prop("id", c.Id).Prop("ru", c.Ru).Prop("v", c.V).End();
                }
            }

            o.End();
            int total = 0;
            o.Key("mods").Arr();
            foreach (DiceChip c in r.Mods)
            {
                total += c.V;
                o.Obj().Prop("id", c.Id).Prop("ru", c.Ru).Prop("v", c.V).End();
            }

            o.End();
            o.Prop("modTotal", total).Key("tendency");
            if (live != null && rel != "mine" && live.Tendency != CardStance.None)
            {
                o.Obj().Prop("id", DiceBattle.StanceId(live.Tendency)).Prop("ru", TendencyRu(live.Tendency)).End();
            }
            else
            {
                o.Null();
            }

            o.Prop("raid", r.Raid).Prop("host", r.Host).End();
        }

        private static string TendencyRu(CardStance s) => s switch
        {
            CardStance.Push => "Враг рвётся вперёд",
            CardStance.Wall => "Враг стоит стеной",
            CardStance.Flank => "Враг ищет обход",
            _ => string.Empty,
        };

        private static string FateState(DiceRecord rec, CharacterId who)
        {
            foreach (DiceFateRecord f in rec.Fates)
            {
                if (f.Who == who)
                {
                    return FateId(f.Fate);
                }
            }

            return "ok";
        }

        private static string FateId(DiceFate f) => f switch
        {
            DiceFate.Dead => "dead",
            DiceFate.Captured => "captured",
            DiceFate.Wounded => "wounded",
            _ => "ok",
        };

        private string? CardId(int code)
        {
            if (code == DiceBattle.RetreatCard)
            {
                return "retreat";
            }

            return Rules != null && code >= 0 && code < Rules.Attacks.Cards.Count ? Rules.Attacks.Cards[code].Id : null;
        }

        private string? StanceOf(int code) => Rules != null && code >= 0 && code < Rules.Attacks.Cards.Count ? DiceBattle.StanceId(Rules.Attacks.Cards[code].Stance) : null;

        // One rolled round of 19 §10.3.
        private void WriteRound(JsonOut o, DiceRoundRecord r, bool skirmish)
        {
            o.Obj().Prop("n", r.N).Prop("ru", RoundRu(r.N, skirmish)).Prop("weight", r.Weight);
            o.Key("cards").Obj().Prop("att", CardId(r.CardA)).Prop("def", CardId(r.CardD)).End();
            o.Key("stances").Obj().Prop("att", StanceOf(r.CardA)).Prop("def", StanceOf(r.CardD)).End();
            o.Key("sign").Obj().Prop("att", r.SignA).Prop("def", r.SignD).Key("attWhy").Arr();
            foreach (string s in r.WhyA)
            {
                o.Str(s);
            }

            o.End().Key("defWhy").Arr();
            foreach (string s in r.WhyD)
            {
                o.Str(s);
            }

            o.End().End();
            o.Key("dice").Obj().Key("att").Arr();
            WriteDice(o, r.RollA);
            o.End().Key("def").Arr();
            WriteDice(o, r.RollD);
            o.End().End();
            o.Key("kept").Obj().Prop("att", r.RollA.Kept).Prop("def", r.RollD.Kept).End();
            o.Key("mod").Obj().Prop("att", r.ModA).Prop("def", r.ModD).End();
            int ta = r.RollA.Kept + r.ModA;
            int td = r.RollD.Kept + r.ModD;
            o.Key("total").Obj().Prop("att", ta).Prop("def", td).End();
            o.Prop("winner", r.Winner > 0 ? "att" : r.Winner < 0 ? "def" : null);
            o.Key("dmg").Obj().Prop("att", r.DmgA).Prop("def", r.DmgD).End();
            o.Key("nat").Obj().Prop("att", Nat(r.RollA.Kept, r.Weight)).Prop("def", Nat(r.RollD.Kept, r.Weight)).End();
            o.Key("chips").Obj().Key("att").Arr();
            foreach (DiceChip c in r.ChipsA)
            {
                o.Obj().Prop("id", c.Id).Prop("ru", c.Ru).Prop("v", c.V).End();
            }

            o.End().Key("def").Arr();
            foreach (DiceChip c in r.ChipsD)
            {
                o.Obj().Prop("id", c.Id).Prop("ru", c.Ru).Prop("v", c.V).End();
            }

            o.End().End();
            o.Key("events").Arr();
            foreach (string e in r.Events)
            {
                o.Str(e);
            }

            o.End();
            o.Key("moraleAfter").Obj().Prop("att", r.MoraleA).Prop("def", r.MoraleD).End();
            o.Key("auto").Obj().Prop("att", r.AutoA).Prop("def", r.AutoD).End();
            o.Prop("textRu", RoundText(r, ta, td)).End();
        }

        private static void WriteDice(JsonOut o, DiceRoll roll)
        {
            if (roll.First > 0)
            {
                o.Num(roll.First);
            }

            if (roll.Second > 0)
            {
                o.Num(roll.Second);
            }
        }

        private static string? Nat(int kept, int weight) => weight <= 0 ? null : kept == 20 ? "glory" : kept == 1 ? "rout" : null;

        private static string RoundText(DiceRoundRecord r, int ta, int td)
        {
            if (r.Weight <= 0)
            {
                return r.Events.Count > 0 ? r.Events[0] : "Отступление";
            }

            if (r.Winner == 0)
            {
                return ta + " против " + td + " — равно: обе стороны теряют Дух";
            }

            int dmg = r.Winner > 0 ? r.DmgD : r.DmgA;
            string who = r.Winner > 0 ? "оборона" : "нападающие";
            return ta + " против " + td + " — перевес " + Math.Abs(ta - td) + ": " + who + " теряет " + dmg + " " + MoraleWord(dmg);
        }

        private static string MoraleWord(int n) => n % 10 == 1 && n % 100 != 11 ? "Дух" : "Духа";

        // 19 §10.4 / §10.5: the pursuit and the fates.
        private void WritePursuit(JsonOut o, DiceRecord rec)
        {
            DicePursuitRecord p = rec.Pursuit;
            o.Key("pursuit").Obj().Prop("rolled", p.Rolled).Prop("by", p.ByAttacker ? "att" : "def").Prop("roll", p.Roll).Prop("mod", p.Mod).Prop("threshold", p.Threshold).Prop("ok", p.Ok)
                .Prop("textRu", !p.Rolled ? (p.WhyNot.Length > 0 ? p.WhyNot : "Погони не было") : (p.Ok ? "Погоня удалась: " : "Погоня не удалась: ") + (p.Roll + p.Mod) + " против " + p.Threshold).End();
        }

        private void WriteFate(JsonOut o, DiceFateRecord f)
        {
            string name = Name(f.Who);
            string text = f.Fate switch
            {
                DiceFate.Dead => name + " пал",
                DiceFate.Captured => name + " попал в плен",
                DiceFate.Wounded => name + " ранен",
                _ => name + " цел",
            };
            o.Obj().Prop("id", H(f.Who.Packed)).Prop("name", name).Prop("side", f.Attacker ? "att" : "def").Key("roll").Arr();
            foreach (int v in f.Rolls)
            {
                o.Num(v);
            }

            o.End().Prop("fate", FateId(f.Fate)).Prop("why", f.Why)
                .Prop("textRu", text + " (бросок " + string.Join(", ", f.Rolls) + ")" + (f.Why.Length > 0 ? " — " + f.Why : string.Empty)).End();
        }

        private static int LossPct(DiceSideRecord s, int losses) => s.Men <= 0 ? 0 : (int)(((200L * losses) + s.Men) / (2L * s.Men));

        /// <summary>Writes the fields of 19 §10.4 for a battle report with its record into an open object.</summary>
        private void WriteReportBody(JsonOut o, BattleReport rep, int index, bool weAttack)
        {
            DiceRecord rec = rep.Dice!;
            bool won = weAttack ? rep.AttackerWon : !rep.AttackerWon;
            o.Key("battle");
            if (rec.BattleId > 0)
            {
                o.Num(rec.BattleId);
            }
            else
            {
                o.Null();
            }

            o.Prop("logFrom", index).Prop("title", TitleOf(rec)).Prop("won", won).Prop("from", Ru.Date(rec.Start)).Prop("to", Ru.Date(rec.End))
                .Prop("days", Math.Max(1, rep.Days > 1 ? rep.Days : rec.End.Days - rec.Start.Days)).Prop("great", rec.Great.Length > 0 ? rec.Great : null)
                .Prop("me", weAttack ? "att" : "def").Prop("skirmish", rec.Skirmish);
            o.Key("rounds").Arr();
            foreach (DiceRoundRecord r in rec.Rounds)
            {
                WriteRound(o, r, rec.Skirmish);
            }

            o.End();
            WritePursuit(o, rec);
            o.Key("sides").Arr();
            for (int k = 0; k < 2; k++)
            {
                bool att = k == 0;
                DiceSideRecord s = att ? rec.A : rec.D;
                o.Obj().Prop("side", att ? "att" : "def").Key("units").Arr();
                foreach (DiceUnitRecord u in s.Units)
                {
                    o.Obj().Prop("nameRu", UnitNameOf(u.Id, u.Kind, u.Origin, u.Leader, u.Owner, u.Class)).Prop("before", u.Before).Key("after");
                    if (u.After >= 0)
                    {
                        o.Num(u.After);
                    }
                    else
                    {
                        o.Null();
                    }

                    o.Prop("scattered", 0).End();
                }

                o.End().Key("fates").Arr();
                foreach (DiceFateRecord f in rec.Fates)
                {
                    if (f.Attacker == att)
                    {
                        WriteFate(o, f);
                    }
                }

                o.End().Prop("lossPct", LossPct(s, att ? rep.AttackerLosses : rep.DefenderLosses)).End();
            }

            o.End();
            o.Prop("score", rep.Score, 1).Prop("prestige", rep.Prestige, 0).Prop("banner", rec.Banner ? (won ? "taken" : "lost") : null);
            CharacterId enemy = weAttack ? rep.DefenderLead : rep.AttackerLead;
            string place = CountyName(rep.County);
            int days = Math.Max(1, rep.Days > 1 ? rep.Days : rec.End.Days - rec.Start.Days);
            string text = (won ? "Наше войско одолело " : "Наше войско разбито: ") + Name(enemy) + " — " + place + ". Битва шла " + Ru.Days(days) + ".";
            o.Prop("textRu", text).Prop("text", text);

            // The old fields of the «battle» event (16 §2.5 screens).
            Fx chance = weAttack ? rep.Chance : Fx.One - rep.Chance;
            o.Prop("county", CountyKey(rep.County)).Prop("enemy", Name(enemy))
                .Prop("ourMen", weAttack ? rep.AttackerMen : rep.DefenderMen).Prop("theirMen", weAttack ? rep.DefenderMen : rep.AttackerMen)
                .Prop("ourLoss", weAttack ? rep.AttackerLosses : rep.DefenderLosses).Prop("theirLoss", weAttack ? rep.DefenderLosses : rep.AttackerLosses)
                .Prop("chance", Pct(chance)).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(chance)));
        }

        /// <summary>
        /// The <c>battle_log</c> query (19 §10.5): a past battle by its index in the war log (<c>logFrom</c> of the map
        /// seals and of the report) — sides, rounds, pursuit, fates; an error when the battle has no record.
        /// </summary>
        private string BattleLogJson(int index)
        {
            IReadOnlyList<BattleReport> list = World.Wars.Log.Battles;
            if (index < 0 || index >= list.Count || list[index].Dice == null)
            {
                return "{\"error\":\"no battle record\"}";
            }

            BattleReport rep = list[index];
            DiceRecord rec = rep.Dice!;
            bool mineA = InMyRealm(rep.AttackerLead);
            bool mineD = InMyRealm(rep.DefenderLead);
            bool weAttack = mineA || !mineD;
            var o = new JsonOut();
            o.Obj().Prop("logFrom", index).Prop("title", TitleOf(rec)).Prop("county", CountyKey(rec.County)).Prop("place", CountyName(rec.County))
                .Prop("date", Ru.Date(rec.Start)).Prop("to", Ru.Date(rec.End)).Prop("me", weAttack ? "att" : "def").Prop("skirmish", rec.Skirmish)
                .Prop("great", rec.Great.Length > 0 ? rec.Great : null);
            WriteTerrain(o, rec.Terrain);
            o.Prop("river", rec.River).Prop("fort", rec.Fort);
            int lastA = rec.Rounds.Count > 0 ? rec.Rounds[rec.Rounds.Count - 1].MoraleA : rec.A.MoraleStart;
            int lastD = rec.Rounds.Count > 0 ? rec.Rounds[rec.Rounds.Count - 1].MoraleD : rec.D.MoraleStart;
            o.Key("sides").Arr();
            WriteSide(o, rec, true, mineA ? "mine" : mineD ? "enemy" : "other", true, lastA, null);
            WriteSide(o, rec, false, mineD ? "mine" : mineA ? "enemy" : "other", true, lastD, null);
            o.End();
            o.Key("rounds").Arr();
            foreach (DiceRoundRecord r in rec.Rounds)
            {
                WriteRound(o, r, rec.Skirmish);
            }

            o.End();
            WritePursuit(o, rec);
            o.Key("fates").Arr();
            foreach (DiceFateRecord f in rec.Fates)
            {
                WriteFate(o, f);
            }

            o.End();
            CharacterId winner = rep.AttackerWon ? rep.AttackerLead : rep.DefenderLead;
            CharacterId loser = rep.AttackerWon ? rep.DefenderLead : rep.AttackerLead;
            o.Prop("winner", rep.AttackerWon ? "att" : "def").Prop("outcomeRu", Name(winner) + " разбил " + Name(loser) + ". Потери: " + Ru.Int(rep.AttackerWon ? rep.DefenderLosses : rep.AttackerLosses) + " у побеждённых, " + Ru.Int(rep.AttackerWon ? rep.AttackerLosses : rep.DefenderLosses) + " у победителей.")
                .Prop("src", rec.Great.Length > 0 ? GreatSrc(rec.Great) : null).End();
            return o.ToString();
        }

        private string? GreatSrc(string id)
        {
            if (Rules == null)
            {
                return null;
            }

            foreach (GreatBattleDef g in Rules.Attacks.Great)
            {
                if (g.Id == id)
                {
                    return g.Rel;
                }
            }

            return null;
        }
    }
}
