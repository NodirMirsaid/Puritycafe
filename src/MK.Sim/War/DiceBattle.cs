using System;
using System.Collections.Generic;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>
    /// The core of the battle table (19 §5): pure functions over a <see cref="BattleSetup"/> and a <see cref="DiceState"/> —
    /// rounds, hands, the AI choice, the pursuit, the fates, the losses and an instant battle. The world is touched only by
    /// <see cref="DiceBuild"/> (setup) and <c>Battles.Resolve(…, DiceOutcome, …)</c> (outcome).
    /// </summary>
    public static class DiceBattle
    {
        /// <summary>Card code: no card yet.</summary>
        public const int NoCard = -1;

        /// <summary>Card code: «Отступить».</summary>
        public const int RetreatCard = -2;

        private static readonly string[] RoundRu = { "Сшибка", "Сеча", "Перелом" };

        /// <summary>Russian name of a round.</summary>
        public static string RoundName(int round) => round >= 0 && round < 3 ? RoundRu[round] : string.Empty;

        /// <summary>Russian name of a stance.</summary>
        public static string StanceRu(CardStance s) => s switch
        {
            CardStance.Push => "Натиск",
            CardStance.Wall => "Стена",
            CardStance.Flank => "Обход",
            _ => string.Empty,
        };

        /// <summary>Contract id of a stance (<c>push</c>, <c>wall</c>, <c>flank</c>; null — none).</summary>
        public static string? StanceId(CardStance s) => s switch
        {
            CardStance.Push => "push",
            CardStance.Wall => "wall",
            CardStance.Flank => "flank",
            _ => null,
        };

        /// <summary>True when stance <paramref name="a"/> beats <paramref name="b"/> (19 §5.5).</summary>
        public static bool Beats(CardStance a, CardStance b) => (a == CardStance.Push && b == CardStance.Flank) || (a == CardStance.Flank && b == CardStance.Wall) || (a == CardStance.Wall && b == CardStance.Push);

        /// <summary>A fresh state: morale at the start, the first round.</summary>
        public static DiceState Start(BattleSetup s)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            var st = new DiceState
            {
                MoraleA = (sbyte)s.A.MoraleStart,
                MoraleD = (sbyte)s.D.MoraleStart,
                MoraleA0 = (sbyte)s.A.MoraleStart,
                MoraleD0 = (sbyte)s.D.MoraleStart,
                Round = (byte)s.FirstRound,
            };
            if (s.A.River)
            {
                st.Flags |= DiceFlags.River;
            }

            if (s.A.Scattered)
            {
                st.Flags |= DiceFlags.ScatA;
            }

            if (s.D.Scattered)
            {
                st.Flags |= DiceFlags.ScatD;
            }

            st.Flags |= Math.Min(3, Math.Max(0, s.A.Edge)) << DiceFlags.EdgeAShift;
            st.Flags |= Math.Min(3, Math.Max(0, s.D.Edge)) << DiceFlags.EdgeDShift;
            return st;
        }

        // ------------------------------------------------------------------ cards

        /// <summary>The card, or null for a code that is not a card.</summary>
        public static BattleCardDef? Card(BattleSetup s, int code) => code >= 0 && code < s.Rules.Attacks.Cards.Count ? s.Rules.Attacks.Cards[code] : null;

        /// <summary>Index of «Держать строй» (−1 when the catalogue has none).</summary>
        public static int HoldLine(BattleSetup s) => s.Rules.Attacks.CardIndex("hold_line");

        /// <summary>
        /// True when the card's condition holds for the side (19 §7); a great battle may waive it. The card's round is not
        /// checked here.
        /// </summary>
        public static bool CardHolds(BattleSetup s, bool attacker, BattleCardDef c, int lostUnit)
        {
            if (s is null || c is null)
            {
                throw new ArgumentNullException(s is null ? nameof(s) : nameof(c));
            }

            if (s.Great != null && s.Great.Free.Contains(c.Id))
            {
                return true;
            }

            DiceSide me = s.Side(attacker);
            DiceSide foe = s.Side(!attacker);
            switch (c.Cond)
            {
                case "none":
                case "base":
                    return true;
                case "shield_wall":
                    return me.Units.Count > 0 && me.Share("shield_wall", lostUnit) >= c.Threshold;
                case "slope":
                    return s.Hilly && (!attacker || OwnSlopes(s, me));
                case "archers":
                    return me.ClassMen(3) > 0;
                case "martial":
                    return Fx.FromInt(me.Martial) >= c.Threshold;
                case "champion":
                    return BestProwess(me) >= c.Threshold.FloorToInt();
                case "run_down":
                    return me.Share("horse_march", lostUnit) >= c.Threshold || me.HasKind("u.hired") || me.HasKind("u.thegns") || me.HasKind("u.retinue");
                case "cavalry":
                    return me.Men > 0 && Fx.FromRatio(me.ClassMen(4) + me.ClassMen(5), me.Men) >= c.Threshold;
                case "uphill":
                    return attacker && s.Hilly && (me.HasKey("ch.alfred") || Brave(me));
                case "two_divisions":
                    return me.Men >= c.Threshold.FloorToInt() && me.People.FindAll(p => p.Commander || p.Noble).Count >= 2;
                case "sortie":
                    return !attacker && (s.Fort >= 1 || s.Camp);
                case "rampart":
                    return !attacker && (s.Fort >= 1 || s.Camp) && s.RiverCounty;
                case "retinue":
                    return me.HasKind("u.hired") || me.HasKind("u.retinue");
                case "crews":
                    return me.HasKind("u.crew") && (s.RiverCounty || s.Coast);
                case "ruler":
                    return me.Ruler;
                case "await_mass":
                    return me.HasKey("ch.aethelred_i") || Pious(me);
                case "bishop":
                    return me.People.Exists(p => p.Noble && p.Clergy);
                case "forage":
                    return foe.Raid && foe.Scattered;
                case "fen":
                    return s.Terrain == BattleSetup.Marsh && !attacker;
                case "forest_def":
                    return s.Terrain == BattleSetup.Forest && !attacker;
                case "dawn_sortie":
                    return !attacker && s.Siege;
                case "night_slip":
                    return Fx.FromInt(me.Martial) >= c.Threshold || me.HasKey("ch.guthrum");
                case "fen_refuge":
                    return s.Terrain == BattleSetup.Marsh || s.MarshNear;
                case "to_ships":
                    return me.Share("ships", lostUnit) > Fx.Zero && (s.RiverCounty || s.Coast);
                default:
                    return false;
            }
        }

        // «Свои склоны»: a card from this very shire with the region trait.
        private static bool OwnSlopes(BattleSetup s, DiceSide me)
        {
            for (int i = 0; i < me.Units.Count; i++)
            {
                if (me.Units[i].Region == "own_slopes" && me.Units[i].Origin == s.County)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Brave(DiceSide me) => me.Commander != null && me.Tendency == CardStance.Push;

        private static bool Pious(DiceSide me) => me.Commander != null && me.People[0].Clergy;

        /// <summary>Best prowess among the side's nobles (0 when none).</summary>
        public static int BestProwess(DiceSide me)
        {
            int best = 0;
            for (int i = 0; i < me.People.Count; i++)
            {
                if (me.People[i].Noble && me.People[i].Prowess > best)
                {
                    best = me.People[i].Prowess;
                }
            }

            return best;
        }

        /// <summary>The noble of the side with the best prowess (null when none; ties: the first).</summary>
        public static DicePerson? Champion(DiceSide me)
        {
            DicePerson? best = null;
            for (int i = 0; i < me.People.Count; i++)
            {
                if (me.People[i].Noble && (best == null || me.People[i].Prowess > best.Prowess))
                {
                    best = me.People[i];
                }
            }

            return best;
        }

        /// <summary>
        /// Builds the deck of a side (19 §7 «Откуда карта в колоде»): base cards, cards the kinds and the people grant, ground
        /// and situation cards, «Удержать место сечи» and «Собраться у стяга» for the last round, the great battle's cards; only
        /// those whose condition holds. «Держать строй» is outside the deck.
        /// </summary>
        public static void BuildDeck(BattleSetup s, bool attacker)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            DiceSide me = s.Side(attacker);
            AttackRules r = s.Rules.Attacks;
            var ids = new List<string> { "base_push", "base_flank", "hold_field", "rally", "slope", "uphill", "ambush", "fen_ambush", "fen_refuge", "sortie", "rampart", "dawn_sortie", "forage_catch", "run_down" };
            bool shield = false;
            for (int i = 0; i < me.Units.Count; i++)
            {
                DiceUnit u = me.Units[i];
                if (u.Def != null)
                {
                    shield |= u.Def.Has("shield_wall");
                    for (int g = 0; g < u.Def.Grants.Count; g++)
                    {
                        ids.Add(u.Def.Grants[g]);
                    }
                }
                else
                {
                    shield |= u.Class <= 2;
                }
            }

            if (shield)
            {
                ids.Add("shield_wall");
            }

            if (me.ClassMen(3) > 0)
            {
                ids.Add("arrow_rain");
            }

            if (me.ClassMen(4) + me.ClassMen(5) > 0)
            {
                ids.Add("horse_charge");
            }

            if (me.HasKind("u.crew"))
            {
                ids.Add("crews_landing");
                ids.Add("to_ships");
            }

            for (int i = 0; i < me.People.Count; i++)
            {
                LeaderCardDef? lc = me.People[i].Card;
                if (lc != null)
                {
                    ids.AddRange(lc.Grants);
                }
            }

            if (me.People.Exists(p => p.Noble && p.Clergy))
            {
                ids.Add("blessing");
            }

            if (me.Martial >= 12)
            {
                ids.Add("feigned_flight");
            }

            if (BestProwess(me) >= 10)
            {
                ids.Add("champion");
            }

            if (me.Men >= 1500)
            {
                ids.Add("two_divisions");
            }

            if (s.Great != null)
            {
                ids.AddRange(s.Great.Cards);
                if (!attacker)
                {
                    ids.AddRange(s.Great.DefCards);
                }

                if (!me.Host && !me.Raid)
                {
                    ids.AddRange(s.Great.EngCards);
                }
            }

            me.Deck.Clear();
            for (int k = 0; k < r.Cards.Count; k++)
            {
                BattleCardDef c = r.Cards[k];
                if (c.Id == "hold_line" || !ids.Contains(c.Id) || !CardHolds(s, attacker, c, 0))
                {
                    continue;
                }

                me.Deck.Add(k);
            }
        }

        /// <summary>
        /// The hand of a side in a round (19 §5.6): <see cref="AttackRules.HandSize"/> cards of the deck that fit the round,
        /// Fisher–Yates on the hand stream; if none of them is not a «Стена», the last is swapped for the first such card in
        /// the shuffle. Writes card indexes (catalogue order) into <paramref name="into"/>; returns their number.
        /// </summary>
        public static int Hand(BattleSetup s, int round, bool attacker, int lostUnit, Span<int> into)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            DiceSide me = s.Side(attacker);
            Span<int> pool = stackalloc int[Math.Max(1, me.Deck.Count)];
            int n = 0;
            for (int i = 0; i < me.Deck.Count; i++)
            {
                BattleCardDef c = s.Rules.Attacks.Cards[me.Deck[i]];
                if ((c.PhaseMask & (1 << round)) != 0 && (lostUnit == 0 || CardHolds(s, attacker, c, lostUnit)))
                {
                    pool[n++] = me.Deck[i];
                }
            }

            Rng rng = s.BattleId > 0
                ? Rng.For(s.Seed, WarExt.StreamHand, (ulong)s.BattleId, (ulong)round, attacker ? 1UL : 2UL)
                : s.Key.For(Dice.Slot(round, Dice.Hand), attacker ? 0 : 1);
            for (int k = 0; k < n - 1; k++)
            {
                int j = k + rng.NextInt(n - k);
                int t = pool[k];
                pool[k] = pool[j];
                pool[j] = t;
            }

            int take = Math.Min(Math.Min(s.Rules.Attacks.HandSize, n), into.Length);
            bool nonWall = false;
            for (int k = 0; k < take; k++)
            {
                into[k] = pool[k];
                nonWall |= s.Rules.Attacks.Cards[pool[k]].Stance != CardStance.Wall;
            }

            if (!nonWall && take > 0)
            {
                for (int k = take; k < n; k++)
                {
                    if (s.Rules.Attacks.Cards[pool[k]].Stance != CardStance.Wall)
                    {
                        into[take - 1] = pool[k];
                        break;
                    }
                }
            }

            // 19 §5.11: the historical card of a great battle is always at hand in its round (at Ashdown «Дождаться конца
            // мессы» stands for the choice of ev.h_ashdown_871 before the first round).
            if (s.Great != null)
            {
                for (int k = take; k < n && take < into.Length; k++)
                {
                    if (IsHistoric(s, attacker, s.Rules.Attacks.Cards[pool[k]].Id) && into.Slice(0, take).IndexOf(pool[k]) < 0)
                    {
                        into[take++] = pool[k];
                    }
                }
            }

            for (int x = 1; x < take; x++)
            {
                int v = into[x];
                int y = x - 1;
                while (y >= 0 && into[y] > v)
                {
                    into[y + 1] = into[y];
                    y--;
                }

                into[y + 1] = v;
            }

            return take;
        }

        /// <summary>Whether <paramref name="id"/> is a historical card of the great battle for this side (19 §5.11).</summary>
        public static bool IsHistoric(BattleSetup s, bool attacker, string id)
        {
            if (s is null || s.Great == null)
            {
                return false;
            }

            DiceSide me = s.Side(attacker);
            return s.Great.Cards.Contains(id) || (!attacker && s.Great.DefCards.Contains(id)) || (!me.Host && !me.Raid && s.Great.EngCards.Contains(id));
        }

        // ------------------------------------------------------------------ a round

        /// <summary>Id of a chip of <see cref="DiceSide.Mods"/> that counts in the first round only (a shire ability of 19 §8).</summary>
        public const string OnceChip = "noble_once";

        /// <summary>
        /// The Надбавка of a side in a round with its chips: the static chips, the Весть in the first round, the round abilities
        /// of the people, the card; «Вверх по склону» of the enemy takes the ground from the defender.
        /// </summary>
        public static int ModOf(BattleSetup s, in DiceState st, int round, bool attacker, BattleCardDef? card, BattleCardDef? foeCard, List<DiceChip>? chips)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            DiceSide me = s.Side(attacker);
            int mod = 0;
            bool noGround = !attacker && ((foeCard != null && foeCard.Id == "uphill") || st.Has(DiceFlags.Uphill));
            for (int i = 0; i < me.Mods.Count; i++)
            {
                DiceChip c = me.Mods[i];
                if ((noGround && c.Id == "terrain") || (c.Id == OnceChip && round != s.FirstRound))
                {
                    continue;
                }

                mod += c.V;
                chips?.Add(c);
            }

            mod += TraitChips(s, attacker, st.LostUnit(attacker), chips);

            if (round == s.FirstRound && st.Edge(attacker) > 0)
            {
                mod += st.Edge(attacker);
                chips?.Add(new DiceChip("edge", "Весть", st.Edge(attacker)));
            }

            for (int i = 0; i < me.People.Count; i++)
            {
                LeaderCardDef? lc = me.People[i].Card;
                if (lc == null || lc.Type != "roll" || lc.Round < 0 || lc.Round != round || !string.IsNullOrEmpty(lc.County))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(lc.With) && (me.Commander == null || me.Commander.Key != lc.With))
                {
                    continue;
                }

                mod += lc.V;
                chips?.Add(new DiceChip("noble", lc.NameRu, lc.V));
            }

            if (card != null && card.Roll != 0)
            {
                mod += card.Roll;
                chips?.Add(new DiceChip("card", card.NameRu, card.Roll));
            }

            return mod;
        }

        /// <summary>
        /// Chips of the unit and shire traits (19 §4.3): «На стенах» +1 (a town card defending its walled county), «Знатоки
        /// болот» +1 (a marsh county), «Береговая стража» +1 (on the coast against ship crews and bands). The card that lost its
        /// traits in «Смятение» does not count.
        /// </summary>
        public static int TraitChips(BattleSetup s, bool attacker, int lostUnit, List<DiceChip>? chips)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            DiceSide me = s.Side(attacker);
            DiceSide foe = s.Side(!attacker);
            bool walls = false;
            bool fen = false;
            bool coast = false;
            for (int i = 0; i < me.Units.Count; i++)
            {
                DiceUnit u = me.Units[i];
                if (u.Id != 0 && u.Id == lostUnit)
                {
                    continue;
                }

                walls |= !attacker && s.Fort >= 1 && u.Has("on_walls") && me.Mods.Exists(c => c.Id == "fort");
                fen |= s.Terrain == BattleSetup.Marsh && u.Region == "fen_wise";
                coast |= s.Coast && u.Region == "coast_watch" && (foe.HasKind("u.band") || foe.HasKind("u.crew"));
            }

            int v = 0;
            if (walls)
            {
                v++;
                chips?.Add(new DiceChip("trait", "На стенах", 1));
            }

            if (fen)
            {
                v++;
                chips?.Add(new DiceChip("trait", "Знатоки болот", 1));
            }

            if (coast)
            {
                v++;
                chips?.Add(new DiceChip("trait", "Береговая стража", 1));
            }

            return v;
        }

        /// <summary>The sign of a side in a round (19 §5.2): stance, river, pillage, cards; clamped to −1…+1.</summary>
        public static int SignOf(BattleSetup s, in DiceState st, int round, bool attacker, BattleCardDef? card, BattleCardDef? foeCard, List<string>? why)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            int good = 0;
            int bad = 0;
            if (card != null && foeCard != null && Beats(card.Stance, foeCard.Stance))
            {
                bool cancelled = foeCard.Cancels == "stance_sign" || (round == 1 && st.Has(DiceFlags.Of(DiceFlags.MassA, !attacker)));
                if (!cancelled)
                {
                    good++;
                    why?.Add("Стойка: " + StanceRu(card.Stance) + " бьёт " + StanceRu(foeCard.Stance) + (card.Stance == CardStance.Push ? "" : string.Empty));
                }
            }

            if (card != null && card.Sign != 0 && !(card.Id == "slope" && !attacker && ((foeCard != null && foeCard.Id == "uphill") || st.Has(DiceFlags.Uphill))))
            {
                if (card.Sign > 0)
                {
                    good++;
                }
                else
                {
                    bad++;
                }

                why?.Add(card.NameRu);
            }

            if (foeCard != null && foeCard.SignEnemy != 0)
            {
                if (foeCard.SignEnemy > 0)
                {
                    good++;
                }
                else
                {
                    bad++;
                }

                why?.Add("Враг: " + foeCard.NameRu);
            }

            if (round == s.FirstRound && attacker && st.Has(DiceFlags.River))
            {
                bad++;
                why?.Add("Переправа");
            }

            if (round == s.FirstRound && st.Has(DiceFlags.Of(DiceFlags.ScatA, attacker)))
            {
                bad++;
                why?.Add("Застигнут при грабеже");
            }

            return Math.Max(-1, Math.Min(1, good - bad));
        }

        /// <summary>The rules side of a round for the odds and the roll.</summary>
        public static RoundSide SideOf(BattleSetup s, in DiceState st, int round, bool attacker, BattleCardDef? card, BattleCardDef? foeCard)
        {
            return new RoundSide
            {
                Mod = ModOf(s, st, round, attacker, card, foeCard, null),
                Sign = SignOf(s, st, round, attacker, card, foeCard, null),
                DmgBonus = card?.DmgBonus ?? 0,
                SelfOnLoss = card?.SelfDmgOnLoss ?? 0,
                LossReduce = card?.LossReduce ?? 0,
            };
        }

        /// <summary>
        /// Rolls round <see cref="DiceState.Round"/> with cards <paramref name="cardA"/> and <paramref name="cardD"/> (indexes;
        /// <see cref="NoCard"/> — none): the commander's doubt, the cards' morale, the duel, the dice with their signs and
        /// rerolls, the damage, «Клятва», «Слава» and «Смятение», then the break or the end. Returns the record.
        /// </summary>
        public static DiceRoundRecord RollRound(BattleSetup s, ref DiceState st, int cardA, int cardD)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            int round = st.Round;
            var rec = new DiceRoundRecord { N = round, Weight = s.Rules.Attacks.RoundWeights[Math.Min(2, round)], CardA = cardA, CardD = cardD };
            if (s.Skirmish)
            {
                rec.Weight = 2;
            }

            BattleCardDef? ca = Card(s, cardA);
            BattleCardDef? cd = Card(s, cardD);
            Doubt(s, ref st, round, true, rec);
            Doubt(s, ref st, round, false, rec);
            CardMorale(s, ref st, true, ca, rec);
            CardMorale(s, ref st, false, cd, rec);
            if ((ca != null && ca.Id == "champion") || (cd != null && cd.Id == "champion"))
            {
                Duel(s, ref st, round, rec);
            }

            if (ca != null && ca.Id == "await_mass")
            {
                st.Flags |= DiceFlags.MassA;
            }

            if (cd != null && cd.Id == "await_mass")
            {
                st.Flags |= DiceFlags.MassD;
            }

            if (ca != null && ca.Id == "blessing")
            {
                st.Flags |= DiceFlags.BlessA;
            }

            if (cd != null && cd.Id == "blessing")
            {
                st.Flags |= DiceFlags.BlessD;
            }

            DiceState pre = st;
            var a = new RoundSide
            {
                Mod = ModOf(s, pre, round, true, ca, cd, rec.ChipsA),
                Sign = SignOf(s, pre, round, true, ca, cd, rec.WhyA),
                DmgBonus = ca?.DmgBonus ?? 0,
                SelfOnLoss = ca?.SelfDmgOnLoss ?? 0,
                LossReduce = ca?.LossReduce ?? 0,
            };
            var d = new RoundSide
            {
                Mod = ModOf(s, pre, round, false, cd, ca, rec.ChipsD),
                Sign = SignOf(s, pre, round, false, cd, ca, rec.WhyD),
                DmgBonus = cd?.DmgBonus ?? 0,
                SelfOnLoss = cd?.SelfDmgOnLoss ?? 0,
                LossReduce = cd?.LossReduce ?? 0,
            };
            DiceRoll ra = Dice.Roll(s.Key, round, 0, a.Sign);
            DiceRoll rd = Dice.Roll(s.Key, round, 1, d.Sign);
            ra = Reroll(s, ref st, round, true, ra, a.Sign, rec);
            rd = Reroll(s, ref st, round, false, rd, d.Sign, rec);
            rec.RollA = ra;
            rec.RollD = rd;
            rec.SignA = a.Sign;
            rec.SignD = d.Sign;
            rec.ModA = a.Mod;
            rec.ModD = d.Mod;
            int winner = RoundMath.Resolve(ra.Kept, rd.Kept, a, d, rec.Weight, out int la, out int ld);
            la = Oath(s, ref st, true, la, rec);
            ld = Oath(s, ref st, false, ld, rec);
            rec.Winner = winner;
            rec.DmgA = la;
            rec.DmgD = ld;
            st.SetMorale(true, st.MoraleA - la);
            st.SetMorale(false, st.MoraleD - ld);
            st.DmgA = (byte)Math.Min(255, st.DmgA + la);
            st.DmgD = (byte)Math.Min(255, st.DmgD + ld);
            if (winner < 0)
            {
                st.LostA++;
            }
            else if (winner > 0)
            {
                st.LostD++;
            }

            if (winner > 0 && ca != null && ca.Id == "uphill" && !st.Has(DiceFlags.Uphill))
            {
                st.Flags |= DiceFlags.Uphill;
                rec.Events.Add("Склон взят: у обороны нет Местности до конца боя");
            }

            if (winner > 0 && ra.Kept == 20)
            {
                st.GloryA++;
                rec.Events.Add("Слава: 20 на кости");
            }
            else if (winner < 0 && rd.Kept == 20)
            {
                st.GloryD++;
                rec.Events.Add("Слава врага: 20 на кости");
            }

            Rout(s, ref st, true, ra.Kept, ca, rec);
            Rout(s, ref st, false, rd.Kept, cd, rec);
            if (round == s.LastRound)
            {
                st.HoldFieldA = (byte)(ca != null && ca.Id == "hold_field" ? 1 : 0);
                st.HoldFieldD = (byte)(cd != null && cd.Id == "hold_field" ? 1 : 0);
            }

            st.RolledMask |= (byte)(1 << round);
            rec.MoraleA = st.MoraleA;
            rec.MoraleD = st.MoraleD;
            if (st.MoraleA <= 0 || st.MoraleD <= 0)
            {
                st.Winner = (sbyte)RoundMath.ByBreak(st.MoraleA, st.MoraleD);
                st.EndedRound = (byte)round;
                st.Round = 3;
                rec.Events.Add(st.Winner > 0 ? "Строй обороны сломлен" : "Строй нападающих сломлен");
            }
            else if (round >= s.LastRound)
            {
                st.Winner = (sbyte)RoundMath.ByMorale(st.MoraleA, st.MoraleD, st.HoldFieldA != 0, st.HoldFieldD != 0);
                st.EndedRound = (byte)round;
                st.Round = 3;
            }
            else
            {
                st.Round = (byte)(round + 1);
            }

            return rec;
        }

        /// <summary>«Отступить» (19 §5.4): the side loses at once, without the pursuit.</summary>
        public static DiceRoundRecord Retreat(BattleSetup s, ref DiceState st, bool attacker)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            var rec = new DiceRoundRecord { N = st.Round, Weight = 0, CardA = attacker ? RetreatCard : NoCard, CardD = attacker ? NoCard : RetreatCard, MoraleA = st.MoraleA, MoraleD = st.MoraleD, Winner = attacker ? -1 : 1 };
            rec.Events.Add(attacker ? "Нападающие отступили" : "Оборона отступила");
            st.Flags |= DiceFlags.Of(DiceFlags.RetreatA, attacker);
            st.Winner = (sbyte)(attacker ? -1 : 1);
            st.EndedRound = st.Round;
            st.Round = 3;
            return rec;
        }

        // «Клятва под сомнением» (19 §8, Вульфхер): after the year, at morale ≤ 3 the ally rolls к20 ≥ v or leaves (−1 Дух).
        private static void Doubt(BattleSetup s, ref DiceState st, int round, bool attacker, DiceRoundRecord rec)
        {
            DiceSide me = s.Side(attacker);
            if (st.Has(DiceFlags.Of(DiceFlags.GoneA, attacker)) || st.Morale(attacker) > 3)
            {
                return;
            }

            for (int i = 0; i < me.People.Count; i++)
            {
                LeaderCardDef? lc = me.People[i].Card;
                if (lc == null || lc.Type != "doubt" || s.Year < lc.FromYear)
                {
                    continue;
                }

                int die = Dice.D20(s.Key, Dice.Slot(round, 9), attacker ? 0 : 1);
                if (die < lc.V)
                {
                    st.Flags |= DiceFlags.Of(DiceFlags.GoneA, attacker);
                    st.SetMorale(attacker, st.Morale(attacker) - 1);
                    rec.Events.Add(lc.NameRu + " оставил поле (бросок " + die + ")");
                }

                return;
            }
        }

        private static void CardMorale(BattleSetup s, ref DiceState st, bool attacker, BattleCardDef? c, DiceRoundRecord rec)
        {
            if (c == null || c.MoraleNow == 0)
            {
                return;
            }

            int cap = c.Id == "rally" ? Math.Max(st.Morale(attacker), st.Morale0(attacker)) : s.Rules.Attacks.MoraleMax;
            int v = Math.Min(cap, st.Morale(attacker) + c.MoraleNow);
            if (c.Id == "rally")
            {
                v = Math.Max(st.Morale(attacker), Math.Min(st.Morale0(attacker), st.Morale(attacker) + c.MoraleNow));
            }

            if (v != st.Morale(attacker))
            {
                rec.Events.Add(c.NameRu + ": Дух +" + (v - st.Morale(attacker)));
            }

            st.SetMorale(attacker, v);
        }

        // «Поединок витязей»: к20 + ⌊Удаль/2⌋ of the best noble of each side (a side without nobles: к20).
        private static void Duel(BattleSetup s, ref DiceState st, int round, DiceRoundRecord rec)
        {
            DicePerson? pa = Champion(s.A);
            DicePerson? pd = Champion(s.D);
            int da = Dice.D20(s.Key, Dice.Slot(round, Dice.Duel), 0) + (pa != null ? pa.Prowess / 2 : 0);
            int dd = Dice.D20(s.Key, Dice.Slot(round, Dice.Duel2), 1) + (pd != null ? pd.Prowess / 2 : 0);
            rec.Events.Add("Поединок: " + da + " против " + dd);
            if (da == dd)
            {
                return;
            }

            bool attWon = da > dd;
            st.SetMorale(!attWon, st.Morale(!attWon) - 2);
            if ((attWon ? pd : pa) != null)
            {
                st.Flags |= DiceFlags.Of(DiceFlags.DuelLostA, !attWon);
            }
        }

        // Rerolls: a commander's ability (Ивар: once, a kept die ≤ 3) and «Благословение епископа» (once, a 1).
        private static DiceRoll Reroll(BattleSetup s, ref DiceState st, int round, bool attacker, DiceRoll roll, int sign, DiceRoundRecord rec)
        {
            DiceSide me = s.Side(attacker);
            int side = attacker ? 0 : 1;
            if (roll.Kept <= 3 && !st.Has(DiceFlags.Of(DiceFlags.RerollA, attacker)) && me.People.Exists(p => p.Card != null && p.Card.Type == "reroll"))
            {
                st.Flags |= DiceFlags.Of(DiceFlags.RerollA, attacker);
                DiceRoll again = Dice.RollAt(s.Key, Dice.Slot(round, 10), Dice.Slot(round, 11), side, sign);
                rec.Events.Add("Переброс вождя: " + roll.Kept + " → " + again.Kept);
                roll = again;
            }

            if (roll.Kept == 1 && st.Has(DiceFlags.Of(DiceFlags.BlessA, attacker)) && !st.Has(DiceFlags.Of(DiceFlags.BlessUsedA, attacker)))
            {
                st.Flags |= DiceFlags.Of(DiceFlags.BlessUsedA, attacker);
                DiceRoll again = Dice.RollAt(s.Key, Dice.Slot(round, 12), Dice.Slot(round, 13), side, sign);
                rec.Events.Add("Благословение: 1 → " + again.Kept);
                roll = again;
            }

            return roll;
        }

        // «Клятва» of the thegns: the first loss of morale of the side is lower by 1.
        private static int Oath(BattleSetup s, ref DiceState st, bool attacker, int loss, DiceRoundRecord rec)
        {
            if (loss <= 0 || st.Has(DiceFlags.Of(DiceFlags.OathA, attacker)))
            {
                return loss;
            }

            DiceSide me = s.Side(attacker);
            if (me.Share("oath", st.LostUnit(attacker)) <= Fx.Zero)
            {
                return loss;
            }

            st.Flags |= DiceFlags.Of(DiceFlags.OathA, attacker);
            rec.Events.Add(attacker ? "Клятва тэнов: урон −1" : "Клятва тэнов врага: урон −1");
            return loss - 1;
        }

        // «Смятение» (a natural 1): the strongest card loses its traits (not «Стена щитов»); the banner and the retinue charge
        // send their man to a fate roll.
        private static void Rout(BattleSetup s, ref DiceState st, bool attacker, int die, BattleCardDef? c, DiceRoundRecord rec)
        {
            if (die != 1)
            {
                return;
            }

            DiceSide me = s.Side(attacker);
            DiceUnit? u = me.Strongest();
            if (u != null && st.LostUnit(attacker) == 0 && u.Id != 0)
            {
                if (attacker)
                {
                    st.LostUnitA = u.Id;
                }
                else
                {
                    st.LostUnitD = u.Id;
                }
            }

            rec.Events.Add(attacker ? "Смятение: 1 на кости" : "Смятение врага: 1 на кости");
            if (c != null && c.Id == "royal_banner")
            {
                st.Flags |= DiceFlags.Of(DiceFlags.RoyalFateA, attacker);
            }

            if (c != null && c.Id == "lid_charge")
            {
                st.Flags |= DiceFlags.Of(DiceFlags.LidFateA, attacker);
            }
        }

        // ------------------------------------------------------------------ odds

        /// <summary>
        /// The attacker's chance from the state (19 §5.10): the remaining rounds without cards and stances (unknown stances →
        /// sign 0), the known signs and chips. <paramref name="ourAttacker"/> and <paramref name="variant"/> shape the bands:
        /// −1 our «Дурной знак» in the current round, +1 our +3 and «Благой знак», 0 none. <paramref name="ourCard"/> — a card we
        /// would play in the current round (the hand preview), −1 none.
        /// </summary>
        public static Fx Odds(BattleSetup s, in DiceState st, bool ourAttacker, int variant, int ourCard)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            if (st.Decided)
            {
                return st.Winner > 0 ? Fx.One : Fx.Zero;
            }

            var input = new OddsInput { MoraleA = st.MoraleA, MoraleD = st.MoraleD };
            BattleCardDef? oc = Card(s, ourCard);
            if (oc != null && oc.MoraleNow != 0)
            {
                int m = st.Morale(ourAttacker);
                int v = oc.Id == "rally" ? Math.Max(m, Math.Min(st.Morale0(ourAttacker), m + oc.MoraleNow)) : Math.Min(s.Rules.Attacks.MoraleMax, m + oc.MoraleNow);
                if (ourAttacker)
                {
                    input.MoraleA = v;
                }
                else
                {
                    input.MoraleD = v;
                }
            }

            int k = 0;
            for (int r = st.Round; r <= s.LastRound; r++)
            {
                bool now = r == st.Round;
                BattleCardDef? ca = now && ourAttacker ? oc : null;
                BattleCardDef? cd = now && !ourAttacker ? oc : null;
                RoundSide a = SideOf(s, st, r, true, ca, cd);
                RoundSide d = SideOf(s, st, r, false, cd, ca);
                if (now && variant != 0)
                {
                    ref RoundSide us = ref ourAttacker ? ref a : ref d;
                    if (variant < 0)
                    {
                        us.Sign = Math.Max(-1, us.Sign - 1);
                    }
                    else
                    {
                        us.Mod += 3;
                        us.Sign = Math.Min(1, us.Sign + 1);
                    }
                }

                int w = s.Skirmish ? 2 : s.Rules.Attacks.RoundWeights[r];
                input.Set(k++, a, d, w);
            }

            input.Rounds = k;
            input.HoldA = st.HoldFieldA != 0;
            input.HoldD = st.HoldFieldD != 0;
            if (oc != null && oc.Id == "hold_field" && st.Round == s.LastRound)
            {
                if (ourAttacker)
                {
                    input.HoldA = true;
                }
                else
                {
                    input.HoldD = true;
                }
            }

            return DiceOdds.P(input);
        }

        // ------------------------------------------------------------------ the AI (19 §6)

        private static readonly object SwingGate = new object();
        private static readonly Dictionary<(ulong, ulong, int), long> SwingCache = new Dictionary<(ulong, ulong, int), long>();

        private static long Swing(in RoundSide me, in RoundSide foe, int weight)
        {
            (ulong, ulong, int) key = (PackSide(me), PackSide(foe), weight);
            lock (SwingGate)
            {
                if (SwingCache.TryGetValue(key, out long v))
                {
                    return v;
                }
            }

            long sw = DiceOdds.ExpectedSwing(me, foe, weight);
            lock (SwingGate)
            {
                if (SwingCache.Count > 100000)
                {
                    SwingCache.Clear();
                }

                SwingCache[key] = sw;
            }

            return sw;
        }

        private static ulong PackSide(in RoundSide s) => (ulong)(byte)(sbyte)Math.Max(-127, Math.Min(127, s.Mod)) | ((ulong)(byte)(sbyte)s.Sign << 8)
            | ((ulong)(s.DmgBonus & 15) << 16) | ((ulong)(s.SelfOnLoss & 15) << 20) | ((ulong)(s.LossReduce & 15) << 24);

        /// <summary>The enemy's stance seen by <paramref name="attacker"/>: known by scouting (martial ≥ enemy + 3) or none.</summary>
        public static bool Scouts(BattleSetup s, bool attacker) => s.Side(attacker).Martial >= s.Side(!attacker).Martial + 3;

        /// <summary>
        /// Expected swing of morale (× 160 000; enemy loss − own loss) of card <paramref name="card"/> for a side in the round
        /// against the enemy stances (the known card, else the enemy's tendency 50/25/25, else uniform).
        /// </summary>
        public static long Value(BattleSetup s, in DiceState st, int round, bool attacker, int card, int foeCard)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            BattleCardDef? c = Card(s, card);
            int weight = s.Skirmish ? 2 : s.Rules.Attacks.RoundWeights[round];
            long ev = 0;
            BattleCardDef? known = Card(s, foeCard);
            if (known != null)
            {
                ev = Swing(SideOf(s, st, round, attacker, c, known), SideOf(s, st, round, !attacker, known, c), weight);
            }
            else
            {
                CardStance tend = s.Side(!attacker).Tendency;
                for (int k = 1; k <= 3; k++)
                {
                    var stance = (CardStance)k;
                    long p = tend == CardStance.None ? 4 : stance == tend ? 6 : 3; // out of 12
                    BattleCardDef foe = Proxy(stance);
                    ev += p * Swing(SideOf(s, st, round, attacker, c, foe), SideOf(s, st, round, !attacker, foe, c), weight);
                }

                ev /= 12;
            }

            if (c != null)
            {
                int m = st.Morale(attacker);
                if (c.MoraleNow != 0)
                {
                    int v = c.Id == "rally" ? Math.Max(m, Math.Min(st.Morale0(attacker), m + c.MoraleNow)) : Math.Min(s.Rules.Attacks.MoraleMax, m + c.MoraleNow);
                    ev += (v - m) * 160000L;
                }

                if (c.Id == "champion")
                {
                    ev += 2 * 160000L / 3;
                }

                if (c.Id == "hold_field" && round == s.LastRound && Math.Abs(st.MoraleA - st.MoraleD) <= 2)
                {
                    ev += 160000L / 2;
                }

                if ((c.NoPursuit || c.Pursuit != 0 || c.LossMult != Fx.One) && round == s.LastRound)
                {
                    ev += 160000L / 4;
                }
            }

            return ev;
        }

        private static readonly BattleCardDef ProxyPush = new BattleCardDef { Id = "_push", Stance = CardStance.Push, Roll = 1 };
        private static readonly BattleCardDef ProxyWall = new BattleCardDef { Id = "_wall", Stance = CardStance.Wall, Roll = 1 };
        private static readonly BattleCardDef ProxyFlank = new BattleCardDef { Id = "_flank", Stance = CardStance.Flank, Roll = 1 };

        private static BattleCardDef Proxy(CardStance s) => s == CardStance.Push ? ProxyPush : s == CardStance.Wall ? ProxyWall : ProxyFlank;

        /// <summary>
        /// The commander's card (19 §6, also «Довериться полководцу»): the value of every card of the hand and of «Держать строй»;
        /// of the two best, the best with 70 % (the die of slot k = 6: 1–14), else the second; ties — the lower index.
        /// <paramref name="foeCard"/> — the enemy's card when known by scouting, else −1.
        /// </summary>
        public static int Choose(BattleSetup s, in DiceState st, bool attacker, int foeCard)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            int round = st.Round;
            Span<int> hand = stackalloc int[8];
            int n = Hand(s, round, attacker, st.LostUnit(attacker), hand);
            int hold = HoldLine(s);
            if (hold >= 0 && n < hand.Length)
            {
                hand[n++] = hold;
            }

            if (n == 0)
            {
                return NoCard;
            }

            int best = -1;
            int second = -1;
            long bv = long.MinValue;
            long sv = long.MinValue;
            int known = Scouts(s, attacker) ? foeCard : NoCard;
            for (int k = 0; k < n; k++)
            {
                long v = Value(s, st, round, attacker, hand[k], known);
                if (v > bv || (v == bv && hand[k] < best))
                {
                    second = best;
                    sv = bv;
                    best = hand[k];
                    bv = v;
                }
                else if (v > sv || (v == sv && hand[k] < second))
                {
                    second = hand[k];
                    sv = v;
                }
            }

            if (second < 0)
            {
                return best;
            }

            int die = Dice.D20(s.Key, Dice.Slot(round, Dice.Choice), attacker ? 0 : 1);
            return die <= 14 ? best : second;
        }

        // ------------------------------------------------------------------ the end

        /// <summary>
        /// The pursuit of the winner (19 §5.8): к20 + mobility (+2 with ≥ 30 % «Конный ход») + ⌊Числом/2⌋ (≤ 4) + the card of the
        /// last round against 12 (+3 «Лесные тропы»). The loser's last card may stop it («Ночной уход», «Укрытие в топях»,
        /// «К кораблям»), and a retreat has no pursuit.
        /// </summary>
        public static DicePursuitRecord Pursuit(BattleSetup s, in DiceState st, int lastCardA, int lastCardD)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            var rec = new DicePursuitRecord();
            if (!st.Decided)
            {
                return rec;
            }

            bool attWon = st.Winner > 0;
            rec.ByAttacker = attWon;
            if (st.Has(DiceFlags.RetreatA) || st.Has(DiceFlags.RetreatD))
            {
                rec.WhyNot = "Отступили без погони";
                return rec;
            }

            BattleCardDef? win = Card(s, attWon ? lastCardA : lastCardD);
            BattleCardDef? lose = Card(s, attWon ? lastCardD : lastCardA);
            DiceSide w = s.Side(attWon);
            DiceSide l = s.Side(!attWon);
            if (lose != null && lose.NoPursuit)
            {
                rec.WhyNot = lose.NameRu + ": погони нет";
                return rec;
            }

            if (lose != null && lose.Id == "night_slip")
            {
                int die = Dice.D20(s.Key, Dice.Slot(3, Dice.NightSlip), attWon ? 1 : 0);
                if (die + (l.Martial / 3) >= 12)
                {
                    rec.WhyNot = "Ночной уход удался: " + (die + (l.Martial / 3)) + " против 12";
                    return rec;
                }
            }

            int mod = 0;
            if (w.Share("horse_march", st.LostUnit(attWon)) * 10 >= Fx.FromInt(3))
            {
                mod += 2;
            }

            int power = 0;
            for (int i = 0; i < w.Mods.Count; i++)
            {
                if (w.Mods[i].Id == "power")
                {
                    power = w.Mods[i].V;
                }
            }

            mod += Math.Max(0, Math.Min(4, power / 2));
            if (win != null)
            {
                mod += win.Pursuit;
            }

            int threshold = s.Rules.Attacks.PursuitThreshold;
            if (l.Share("forest_paths", 0) * 2 >= Fx.One && (s.Terrain == BattleSetup.Forest || s.ForestNear))
            {
                threshold += 3;
            }

            rec.Rolled = true;
            rec.Roll = Dice.D20(s.Key, Dice.Slot(3, Dice.Pursuit), attWon ? 0 : 1);
            rec.Mod = mod;
            rec.Threshold = threshold;
            rec.Ok = rec.Roll + mod >= threshold;
            return rec;
        }

        /// <summary>
        /// Loss shares (19 §5.8): the loser 0,20 + 0,02 × min(10, the winner's morale) (+0,05 broken before the last round,
        /// +0,10 after a pursuit) ≤ 0,60, × the cards («Собраться у стяга» ×0,8, «К кораблям» ×0,7), «Отступить» +0,10; the
        /// winner 0,06 + 0,02 × rounds lost + 0,01 × morale lost ≤ 0,20.
        /// </summary>
        public static void Losses(BattleSetup s, in DiceState st, bool pursuitOk, ReadOnlySpan<int> cardsA, ReadOnlySpan<int> cardsD, out Fx loser, out Fx winner)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            AttackRules r = s.Rules.Attacks;
            bool attWon = st.Winner > 0;
            int wm = Math.Max(0, Math.Min(10, attWon ? (int)st.MoraleA : st.MoraleD));
            loser = r.LoserLossBase + (r.LoserLossPerMorale * wm);
            if (st.EndedRound < s.LastRound && !(st.Has(DiceFlags.RetreatA) || st.Has(DiceFlags.RetreatD)))
            {
                loser += r.LoserLossBroken;
            }

            if (pursuitOk)
            {
                loser += r.LoserLossPursuit;
            }

            loser = Fx.Min(loser, r.LoserLossMax);
            ReadOnlySpan<int> lc = attWon ? cardsD : cardsA;
            for (int i = 0; i < lc.Length; i++)
            {
                BattleCardDef? c = Card(s, lc[i]);
                if (c != null && c.LossMult != Fx.One)
                {
                    loser *= c.LossMult;
                }
            }

            if (st.Has(DiceFlags.RetreatA) || st.Has(DiceFlags.RetreatD))
            {
                loser += s.Rules.Attacks.RetreatLosses;
            }

            loser = Fx.Clamp(loser, Fx.Zero, Fx.One);
            int lostRounds = attWon ? st.LostA : st.LostD;
            int lostMorale = attWon ? st.DmgA : st.DmgD;
            winner = r.WinnerLossBase + (r.WinnerLossPerRound * lostRounds) + (r.WinnerLossPerMorale * lostMorale);
            winner = Fx.Min(winner, r.WinnerLossMax);
        }

        /// <summary>
        /// Fate rolls (19 §5.8) of every named man of both sides: the losers 1–2 «пал» (1–3 in a great battle), 3 «в плену» (3–5
        /// after a pursuit), 4–5 «ранен»; the winners on a 1 roll again (1–10 «пал», 11–20 «ранен»). The ruler and his kin, and a
        /// commander guarded by «Телохранители», roll with «Благой знак»; the extra rolls of the round (the duel, the banner, the retinue charge) are added.
        /// </summary>
        public static void Fates(BattleSetup s, in DiceState st, bool pursuitOk, ReadOnlySpan<int> cardsA, ReadOnlySpan<int> cardsD, List<DiceFateRecord> into, out bool banner)
        {
            if (s is null || into is null)
            {
                throw new ArgumentNullException(s is null ? nameof(s) : nameof(into));
            }

            banner = false;
            bool attWon = st.Winner > 0;
            for (int k = 0; k < 2; k++)
            {
                bool attacker = k == 0;
                DiceSide me = s.Side(attacker);
                bool lost = attacker != attWon;
                int side = attacker ? 0 : 1;
                bool blessed = st.Has(DiceFlags.Of(DiceFlags.BlessA, attacker));
                DicePerson? champ = Champion(me);
                for (int i = 0; i < me.People.Count; i++)
                {
                    DicePerson p = me.People[i];
                    var rec = new DiceFateRecord { Who = p.Id, Attacker = attacker };
                    // The ruler and his kin (the ætheling) stand among their own household men whatever the cards: their
                    // fate rolls with «Благой знак» (R5: without it Alfred fell before 876 in one seed of six). A commander of
                    // another house is guarded only by «Телохранители» in the side.
                    int sign = p.Ruler || p.Kin || (p.Commander && me.Guards) ? 1 : 0;
                    if (lost && blessed && p.Noble && p.Clergy)
                    {
                        sign = -1;
                        rec.Why = "Благословение епископа";
                    }

                    DiceRoll roll = Dice.RollAt(s.Key, Dice.FateSlot(i, 0), Dice.FateSlot(i, 1), side, sign);
                    rec.Rolls.Add(roll.First);
                    if (roll.Second > 0)
                    {
                        rec.Rolls.Add(roll.Second);
                    }

                    int v = roll.Kept;
                    DiceFate fate = DiceFate.Ok;
                    if (lost)
                    {
                        int dead = s.Great != null ? 3 : 2;
                        if (v <= dead)
                        {
                            fate = DiceFate.Dead;
                        }
                        else if (v <= 3 || (pursuitOk && v <= 5))
                        {
                            fate = DiceFate.Captured;
                        }
                        else if (v <= 5)
                        {
                            fate = DiceFate.Wounded;
                        }
                    }
                    else if (v == 1)
                    {
                        int again = Dice.D20(s.Key, Dice.FateSlot(i, 2), side);
                        rec.Rolls.Add(again);
                        fate = again <= 10 ? DiceFate.Dead : DiceFate.Wounded;
                    }

                    // Extra rolls of the battle.
                    if (champ == p && st.Has(DiceFlags.Of(DiceFlags.DuelLostA, attacker)))
                    {
                        int dd = Dice.D20(s.Key, Dice.FateSlot(i, 3), side);
                        rec.Rolls.Add(dd);
                        fate = Worse(fate, dd <= 2 ? DiceFate.Dead : dd <= 5 ? DiceFate.Wounded : DiceFate.Ok);
                        rec.Why = "Поединок";
                    }

                    if (p.Ruler && st.Has(DiceFlags.Of(DiceFlags.RoyalFateA, attacker)))
                    {
                        int dd = Dice.D20(s.Key, Dice.FateSlot(i, 3), side);
                        rec.Rolls.Add(dd);
                        fate = Worse(fate, dd <= 4 ? DiceFate.Wounded : DiceFate.Ok);
                        rec.Why = "Королевский стяг";
                    }

                    if (p.CardLeader && st.Has(DiceFlags.Of(DiceFlags.LidFateA, attacker)) && LeadsRetinue(me, p))
                    {
                        int dd = Dice.D20(s.Key, Dice.FateSlot(i, 3), side);
                        rec.Rolls.Add(dd);
                        fate = Worse(fate, dd <= 4 ? DiceFate.Wounded : DiceFate.Ok);
                        rec.Why = "Натиск дружины";
                    }

                    if (lost && p.Card != null && p.Card.Type == "raven" && v <= 5)
                    {
                        banner = true;
                    }

                    rec.Fate = fate;
                    into.Add(rec);
                }
            }
        }

        private static bool LeadsRetinue(DiceSide me, DicePerson p)
        {
            for (int i = 0; i < me.Units.Count; i++)
            {
                if (me.Units[i].Leader == p.Id && (me.Units[i].KindId == "u.hired" || me.Units[i].KindId == "u.retinue"))
                {
                    return true;
                }
            }

            return false;
        }

        private static DiceFate Worse(DiceFate a, DiceFate b) => (byte)a >= (byte)b ? a : b;

        /// <summary>Days of the battle (19 §5.7): Сшибка 3 + Сеча <c>3 + ⌊6 × (1 − 2·|p − 0,5|)⌋</c> + Перелом 2.</summary>
        public static int MeleeDays(AttackRules r, Fx p)
        {
            if (r is null)
            {
                throw new ArgumentNullException(nameof(r));
            }

            Fx even = Fx.One - (Fx.Abs(p - Fx.Half) * 2);
            return r.MeleeMinDays + (r.MeleeSpreadDays * Fx.Max(Fx.Zero, even)).FloorToInt();
        }

        /// <summary>
        /// Finishes a decided battle into an outcome (pursuit, losses, fates, the record); <paramref name="cardsA"/> and
        /// <paramref name="cardsD"/> are the cards per round (−1 none).
        /// </summary>
        public static DiceOutcome Finish(BattleSetup s, in DiceState st, ReadOnlySpan<int> cardsA, ReadOnlySpan<int> cardsD, DiceRecord record)
        {
            if (s is null || record is null)
            {
                throw new ArgumentNullException(s is null ? nameof(s) : nameof(record));
            }

            int last = Math.Min(2, (int)st.EndedRound);
            DicePursuitRecord pr = Pursuit(s, st, cardsA[last], cardsD[last]);
            Losses(s, st, pr.Ok, cardsA, cardsD, out Fx loser, out Fx winner);
            record.Fates.Clear();
            Fates(s, st, pr.Ok, cardsA, cardsD, record.Fates, out bool banner);
            record.Pursuit.Rolled = pr.Rolled;
            record.Pursuit.ByAttacker = pr.ByAttacker;
            record.Pursuit.Roll = pr.Roll;
            record.Pursuit.Mod = pr.Mod;
            record.Pursuit.Threshold = pr.Threshold;
            record.Pursuit.Ok = pr.Ok;
            record.Pursuit.WhyNot = pr.WhyNot;
            record.Winner = st.Winner;
            record.LoserShare = loser;
            record.WinnerShare = winner;
            record.Banner = banner;
            record.Retreat = st.Has(DiceFlags.RetreatA) ? 1 : st.Has(DiceFlags.RetreatD) ? -1 : 0;
            return new DiceOutcome
            {
                AttackerWon = st.Winner > 0,
                LoserShare = loser,
                WinnerShare = winner,
                Chance = record.Chance,
                ModA = s.A.ModStatic,
                ModD = s.D.ModStatic,
                PowerA = s.A.Power,
                PowerD = s.D.Power,
                GloryA = st.GloryA,
                GloryD = st.GloryD,
                Record = record,
            };
        }

        /// <summary>
        /// An instant battle (19 §6): the same rules and the commanders' cards on both sides, every round at once; the days by
        /// the forecast. The record is filled for the log.
        /// </summary>
        public static DiceOutcome ResolveInstant(BattleSetup s, DiceRecord record)
        {
            if (s is null || record is null)
            {
                throw new ArgumentNullException(s is null ? nameof(s) : nameof(record));
            }

            DiceState st = Start(s);
            Fx p0 = Odds(s, st, true, 0, NoCard);
            record.Chance = p0;
            Span<int> ca = stackalloc int[3] { NoCard, NoCard, NoCard };
            Span<int> cd = stackalloc int[3] { NoCard, NoCard, NoCard };
            while (!st.Decided)
            {
                int r = st.Round;
                bool aFirst = !Scouts(s, true);
                int a;
                int d;
                if (aFirst)
                {
                    a = Choose(s, st, true, NoCard);
                    d = Choose(s, st, false, a);
                }
                else
                {
                    d = Choose(s, st, false, NoCard);
                    a = Choose(s, st, true, d);
                }

                ca[r] = a;
                cd[r] = d;
                DiceRoundRecord rec = RollRound(s, ref st, a, d);
                rec.AutoA = true;
                rec.AutoD = true;
                record.Rounds.Add(rec);
            }

            DiceOutcome o = Finish(s, st, ca, cd, record);
            o.Days = s.Rules.Attacks.ClashDays + MeleeDays(s.Rules.Attacks, p0) + s.Rules.Attacks.PursuitDays;
            if (s.Skirmish)
            {
                o.Days = Math.Max(1, MeleeDays(s.Rules.Attacks, p0) / 2);
            }

            return o;
        }
    }
}
