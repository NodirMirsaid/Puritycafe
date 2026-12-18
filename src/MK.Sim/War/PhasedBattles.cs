using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Battles by phases (16 §2.5): «Сшибка» (3 days), «Сеча» (3–9 days, longer when even), «Погоня» (2 days). A battle in
    /// which a player's army fights (and the player has not chosen the autobattle, command 41) runs over these days; every
    /// phase the player may play one card of a hand of three (command 40). The chance of each phase is the core formula
    /// with the card's advantage; the outcome is drawn once from <c>Σ вес_фазы × шанс_фазы</c> (three factors: forces,
    /// commanders and ground, the cards). Battles without a player are fought at once (05 §14.6).
    /// </summary>
    public sealed partial class WarExt
    {
        /// <summary>RNG stream of the hands of cards.</summary>
        public const ulong StreamHand = 0x7761722D68640009UL;

        /// <summary>Card code: no card played.</summary>
        public const sbyte NoCard = -1;

        /// <summary>Card code: «Отступить» (melee only: the battle ends now, lost, with <see cref="AttackRules.RetreatLosses"/>).</summary>
        public const sbyte RetreatCard = -2;

        /// <summary>Card code: «Доверить воеводе» — the rest of the battle is scored at the next daily step.</summary>
        public const sbyte AutoCard = -3;

        private readonly BattleSide _sa = new BattleSide();
        private readonly BattleSide _sd = new BattleSide();

        /// <summary>
        /// A war battle at <paramref name="county"/>: by phases when a player fights without the autobattle, else at once.
        /// </summary>
        public void FightWar(World world, WarId war, CountyId county, List<CharacterId> deaths)
        {
            if (world is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(deaths));
            }

            Battles.Gather(world, _rules, war, WarSide.Attacker, county, false, _sa);
            Battles.Gather(world, _rules, war, WarSide.Defender, county, false, _sd);
            if (_sa.Men > 0 && _sd.Men > 0 && ShouldPhase(world, _sa, _sd))
            {
                bool defAttacks = Battles.SecondAttacks(world, _sa, _sd);
                StartPhased(world, war, ArmyId.None, county, defAttacks ? _sd : _sa, defAttacks ? _sa : _sd, defAttacks ? WarSide.Defender : WarSide.Attacker);
                return;
            }

            Battles.Fight(world, Bal, _rules, war, county, deaths);
        }

        /// <summary>A raid met by an interceptor at <paramref name="county"/> (16 §2.2.1): by phases with a player, else at once.</summary>
        public void FightRaid(World world, int raid, CountyId county, List<CharacterId> deaths)
        {
            if (world is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(deaths));
            }

            RaidRow r = world.Wars.Ext.Raids[raid];
            var raiders = new BattleSide();
            var others = new BattleSide();
            foreach (ArmyId id in world.Armies)
            {
                ref ArmyRow a = ref world.Armies.Get(id);
                if (a.Location != county || !Battles.CanFight(world, a))
                {
                    continue;
                }

                int k = world.Wars.Ext.RaidIndex(id);
                if (k >= 0 && world.Wars.Ext.Raids[k].Raider == r.Raider)
                {
                    Battles.AddArmy(world, raiders, id);
                }
                else if (AttackQueries.RaidHostile(world, r, a))
                {
                    Battles.AddArmy(world, others, id);
                }
            }

            if (raiders.Men <= 0 || others.Men <= 0)
            {
                return;
            }

            if (ShouldPhase(world, raiders, others))
            {
                bool othersAttack = Battles.SecondAttacks(world, raiders, others);
                StartPhased(world, WarId.None, r.Army, county, othersAttack ? others : raiders, othersAttack ? raiders : others, othersAttack ? WarSide.Defender : WarSide.Attacker);
                return;
            }

            Battles.AddKnights(world, _rules, raiders);
            Battles.AddKnights(world, _rules, others);
            Battles.FightSides(world, Bal, _rules, WarId.None, county, raiders, others, deaths);
        }

        private static bool ShouldPhase(World world, BattleSide a, BattleSide b)
        {
            return HasManualPlayer(world, a) || HasManualPlayer(world, b);
        }

        private static bool HasManualPlayer(World world, BattleSide s)
        {
            for (int i = 0; i < s.Owners.Count; i++)
            {
                if (IsPlayer(world, s.Owners[i]) && !world.Wars.Ext.Attack.IsAuto(s.Owners[i]))
                {
                    return true;
                }
            }

            return false;
        }

        // The battle starts: the armies are held for its longest possible length; phases end on their days.
        private void StartPhased(World world, WarId war, ArmyId raidArmy, CountyId county, BattleSide attacker, BattleSide defender, WarSide attackerSide)
        {
            AttackState s = world.Wars.Ext.Attack;
            var row = new PhasedBattleRow
            {
                Id = s.NextBattleId++,
                War = war,
                RaidArmy = raidArmy,
                County = county,
                AttackerSide = attackerSide,
                Started = world.Date,
                Phase = BattlePhase.Clash,
                PhaseEnds = world.Date.AddDays(Atk.ClashDays),
            };
            for (int p = 0; p < 3; p++)
            {
                row.SetCard(true, p, NoCard);
                row.SetCard(false, p, NoCard);
            }

            GameDate hold = world.Date.AddDays(Atk.ClashDays + Atk.MeleeMinDays + Atk.MeleeSpreadDays + Atk.PursuitDays + 1);
            for (int k = 0; k < 2; k++)
            {
                BattleSide side = k == 0 ? attacker : defender;
                for (int i = 0; i < side.Armies.Count; i++)
                {
                    s.BattleArmies.Add(new BattleArmyRow(row.Id, side.Armies[i], k == 0 ? WarSide.Attacker : WarSide.Defender));
                    ref ArmyRow a = ref world.Armies.Get(side.Armies[i]);
                    a.BusyUntil = hold;
                    a.NextCounty = CountyId.None;
                    a.StepDays = Fx.Zero;
                    a.StepProgress = Fx.Zero;
                }
            }

            s.Battles.Add(row);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BattleStarted, war, county, attacker.Lead, defender.Lead, Fx.FromInt(row.Id)));
        }

        /// <summary>Daily step of battles by phases: a phase whose days are over is scored; the last one decides the battle.</summary>
        public void PhasedDaily(World world, List<CharacterId> deaths)
        {
            if (world is null || deaths is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(deaths));
            }

            AttackState s = world.Wars.Ext.Attack;
            for (int i = 0; i < s.Battles.Count; i++)
            {
                PhasedBattleRow b = s.Battles[i];
                if (world.Date < b.PhaseEnds)
                {
                    continue;
                }

                int ph = (int)b.Phase;
                bool rush = b.Card(true, ph) == AutoCard || b.Card(false, ph) == AutoCard;
                if (Advance(world, ref b, deaths, rush))
                {
                    i = RemoveBattle(world, b.Id, i);
                    continue;
                }

                s.Battles[i] = b;
            }
        }

        private int RemoveBattle(World world, int id, int index)
        {
            AttackState s = world.Wars.Ext.Attack;
            s.Battles.RemoveAt(index);
            for (int k = s.BattleArmies.Count - 1; k >= 0; k--)
            {
                if (s.BattleArmies[k].Battle == id)
                {
                    ArmyId a = s.BattleArmies[k].Army;
                    if (world.Armies.Contains(a))
                    {
                        ref ArmyRow r = ref world.Armies.Get(a);
                        if (r.BusyUntil > world.Date)
                        {
                            r.BusyUntil = world.Date;
                        }

                        r.ReplanDue = true;
                    }

                    s.BattleArmies.RemoveAt(k);
                }
            }

            return index - 1;
        }

        // Builds both sides from the armies held by the battle.
        private void Sides(World world, int id)
        {
            _sa.Clear();
            _sd.Clear();
            AttackState s = world.Wars.Ext.Attack;
            for (int k = 0; k < s.BattleArmies.Count; k++)
            {
                BattleArmyRow r = s.BattleArmies[k];
                if (r.Battle != id || !world.Armies.Contains(r.Army) || world.Armies.Get(r.Army).Men <= 0)
                {
                    continue;
                }

                Battles.AddArmy(world, r.Side == WarSide.Attacker ? _sa : _sd, r.Army);
            }

            Battles.AddKnights(world, _rules, _sa);
            Battles.AddKnights(world, _rules, _sd);
        }

        /// <summary>
        /// The attacker's chance in phased battle <paramref name="id"/> now, before this phase's cards (a read-only view for the
        /// battle window, play/fix: the same number the result will quote); a negative value when the battle is unknown.
        /// </summary>
        public Fx PhasedChance(World world, int id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(id);
            if (i < 0)
            {
                return -Fx.One;
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            Sides(world, id);
            if (_sa.Men <= 0 || _sd.Men <= 0)
            {
                return -Fx.One;
            }

            Battles.Advantages(world, _rules, b.War, b.County, _sa, _sd, WarQueries.Opposite(b.AttackerSide), false, out int aAdv, out int dAdv);
            Battles.AttackModifiers(world, _rules, b.War, b.County, _sa, _sd, false, ref aAdv, ref dAdv);
            Fx pa = WarMath.Power(_rules, _sa.Units, _sd.Units, _sa.KnightProwess);
            Fx pd = WarMath.Power(_rules, _sd.Units, _sa.Units, _sd.KnightProwess);
            return WarMath.WinChance(WarMath.Ratio(_rules, pa, aAdv, pd, dAdv));
        }

        // Scores the current phase; true when the battle is over. `rush`: score every remaining phase now (autobattle).
        private bool Advance(World world, ref PhasedBattleRow b, List<CharacterId> deaths, bool rush)
        {
            while (true)
            {
                Sides(world, b.Id);
                if (_sa.Men <= 0 || _sd.Men <= 0)
                {
                    return true;
                }

                WarSide defenderSide = WarQueries.Opposite(b.AttackerSide);
                Battles.Advantages(world, _rules, b.War, b.County, _sa, _sd, defenderSide, false, out int aAdv, out int dAdv);
                Battles.AttackModifiers(world, _rules, b.War, b.County, _sa, _sd, false, ref aAdv, ref dAdv);
                int phase = (int)b.Phase;

                // A side that did not choose a card by the end of the phase plays the best card of its hand (play/fix: the
                // commander acts for a player who let the phase pass; only the first phase pauses the game).
                sbyte c0 = b.Card(true, phase);
                if (c0 == AutoCard || c0 == NoCard)
                {
                    b.SetCard(true, phase, AiCard(world, b, true, phase));
                }

                sbyte c1 = b.Card(false, phase);
                if (c1 == AutoCard || c1 == NoCard)
                {
                    b.SetCard(false, phase, AiCard(world, b, false, phase));
                }

                sbyte ca = b.Card(true, phase);
                sbyte cd = b.Card(false, phase);
                Fx pa = WarMath.Power(_rules, _sa.Units, _sd.Units, _sa.KnightProwess);
                Fx pd = WarMath.Power(_rules, _sd.Units, _sa.Units, _sd.KnightProwess);
                if (b.Phase == BattlePhase.Melee && (ca == RetreatCard || cd == RetreatCard))
                {
                    // «Отступить»: the side that retreats loses now, without the pursuit.
                    bool attackerWon = ca != RetreatCard;
                    Fx chance0 = WarMath.WinChance(WarMath.Ratio(_rules, pa, aAdv, pd, dAdv));
                    Finish(world, b, aAdv, dAdv, pa, pd, chance0, attackerWon, deaths, Atk.RetreatLosses);
                    return true;
                }

                aAdv += CardValue(world, b, true, phase, ca);
                dAdv += CardValue(world, b, false, phase, cd);
                Fx p = WarMath.WinChance(WarMath.Ratio(_rules, pa, aAdv, pd, dAdv));
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BattlePhase, b.War, b.County, _sa.Lead, _sd.Lead, p));
                if (b.Phase == BattlePhase.Clash)
                {
                    b.P0 = p;
                    Fx even = Fx.One - (Fx.Abs(p - Fx.Half) * 2);
                    b.MeleeDays = Atk.MeleeMinDays + (Atk.MeleeSpreadDays * Fx.Max(Fx.Zero, even)).FloorToInt();
                    b.Phase = BattlePhase.Melee;
                    b.PhaseEnds = b.PhaseEnds.AddDays(b.MeleeDays);
                }
                else if (b.Phase == BattlePhase.Melee)
                {
                    b.P1 = p;
                    b.Phase = BattlePhase.Pursuit;
                    b.PhaseEnds = b.PhaseEnds.AddDays(Atk.PursuitDays);
                }
                else
                {
                    b.P2 = p;
                    Fx total = (Atk.PhaseWeights[0] * b.P0) + (Atk.PhaseWeights[1] * b.P1) + (Atk.PhaseWeights[2] * b.P2);
                    var rng = Rng.For(world.Seed, Battles.StreamBattle, (ulong)b.Id, b.County.Packed, (ulong)world.Date.Days);
                    bool attackerWon = rng.Chance(total);
                    Finish(world, b, aAdv, dAdv, pa, pd, total, attackerWon, deaths, Fx.Zero);
                    return true;
                }

                if (!rush)
                {
                    return false;
                }
            }
        }

        // The card of the hand with the highest value now (ties: the first in catalogue order); none when the hand is empty.
        private sbyte AiCard(World world, in PhasedBattleRow b, bool attacker, int phase)
        {
            Span<int> hand = stackalloc int[8];
            int n = Hand(world, b.Id, phase, attacker, hand);
            sbyte best = NoCard;
            int bestValue = int.MinValue;
            for (int k = 0; k < n; k++)
            {
                int v = CardValue(world, b, attacker, phase, (sbyte)hand[k]);
                if (v > bestValue)
                {
                    bestValue = v;
                    best = (sbyte)hand[k];
                }
            }

            return best;
        }

        private void Finish(World world, in PhasedBattleRow b, int aAdv, int dAdv, Fx pa, Fx pd, Fx chance, bool attackerWon, List<CharacterId> deaths, Fx extra)
        {
            var rng = Rng.For(world.Seed, Battles.StreamBattle, (ulong)b.Id, b.County.Packed, (ulong)world.Date.Days + 1);
            Battles.Resolve(world, Bal, _rules, b.War.IsNone || world.Wars.Wars.Contains(b.War) ? b.War : WarId.None, b.County, _sa, _sd, b.AttackerSide, aAdv, dAdv, pa, pd, chance, attackerWon, 0, false, ref rng, deaths, extra, true);
        }

        /// <summary>
        /// The advantage a card gives its side in a phase (16 §2.5.2): <see cref="BattleCardDef.Value"/> when its condition
        /// holds (unit shares, ground for the defender, the commander's martial, knights), else <see cref="BattleCardDef.Fail"/>.
        /// </summary>
        public int CardValue(World world, in PhasedBattleRow b, bool attacker, int phase, sbyte card)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (card < 0 || card >= Atk.Cards.Count)
            {
                return 0;
            }

            BattleCardDef c = Atk.Cards[card];
            if ((c.PhaseMask & (1 << phase)) == 0)
            {
                return 0;
            }

            BattleSide s = attacker ? _sa : _sd;
            return CardHolds(world, b, s, attacker, c) ? c.Value * (c.Condition == CardCondition.Knights ? Math.Max(1, Math.Min(3, s.Knights.Count)) : 1) : c.Fail;
        }

        /// <summary>
        /// Read-only preview for the hand view (16 §2.5.2): the advantage <paramref name="card"/> would give the side in
        /// <paramref name="phase"/> of the battle as it stands now; 0 when the battle is gone.
        /// </summary>
        public int CardPreview(World world, int battleId, bool attacker, int phase, sbyte card)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(battleId);
            if (i < 0)
            {
                return 0;
            }

            Sides(world, battleId);
            return CardValue(world, world.Wars.Ext.Attack.Battles[i], attacker, phase, card);
        }

        private bool CardHolds(World world, in PhasedBattleRow b, BattleSide s, bool attacker, BattleCardDef c)
        {
            int men = Math.Max(1, s.Men);
            switch (c.Condition)
            {
                case CardCondition.Infantry:
                    return Fx.FromRatio(s.Units[0] + s.Units[1 + (int)RegimentKind.Spearmen] + s.Units[1 + (int)RegimentKind.HeavyInfantry], men) >= c.Threshold;
                case CardCondition.Cavalry:
                    return Fx.FromRatio(s.Units[1 + (int)RegimentKind.LightCavalry] + s.Units[1 + (int)RegimentKind.HeavyCavalry], men) >= c.Threshold;
                case CardCondition.Archers:
                    return Fx.FromRatio(s.Units[1 + (int)RegimentKind.Archers], men) >= c.Threshold;
                case CardCondition.LightCavalry:
                    return Fx.FromRatio(s.Units[1 + (int)RegimentKind.LightCavalry], men) >= c.Threshold;
                case CardCondition.Terrain:
                    ref CountyRow cr = ref world.Counties.Get(b.County);
                    int t = cr.Terrain < _rules.TerrainDefense.Length ? _rules.TerrainDefense[cr.Terrain] : 0;
                    return !attacker && Fx.FromInt(t) > c.Threshold;
                case CardCondition.Martial:
                    return Fx.FromInt(s.Martial) >= c.Threshold;
                case CardCondition.Knights:
                    return Fx.FromInt(s.Knights.Count) > c.Threshold;
                default:
                    return true;
            }
        }

        /// <summary>
        /// The hand of a side in a phase (16 §2.5.2): <see cref="AttackRules.HandSize"/> distinct cards of that phase, drawn
        /// deterministically from the battle id, the phase and the side. Writes card indexes into <paramref name="into"/>;
        /// returns their number.
        /// </summary>
        public int Hand(World world, int battleId, int phase, bool attacker, Span<int> into)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Span<int> pool = stackalloc int[Math.Max(1, Atk.Cards.Count)];
            int n = 0;
            for (int i = 0; i < Atk.Cards.Count; i++)
            {
                if ((Atk.Cards[i].PhaseMask & (1 << phase)) != 0)
                {
                    pool[n++] = i;
                }
            }

            var rng = Rng.For(world.Seed, StreamHand, (ulong)battleId, (ulong)phase, attacker ? 1UL : 2UL);
            int take = Math.Min(Math.Min(Atk.HandSize, n), into.Length);
            for (int k = 0; k < take; k++)
            {
                int j = k + rng.NextInt(n - k);
                int tmp = pool[k];
                pool[k] = pool[j];
                pool[j] = tmp;
                into[k] = pool[k];
            }

            // Shown in catalogue order (a total order of the hand).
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

        /// <summary>The side of <paramref name="who"/> in a battle (an owner of a held army); none when not fighting there.</summary>
        public static WarSide BattleSideOf(World world, int battleId, CharacterId who)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            List<BattleArmyRow> rows = world.Wars.Ext.Attack.BattleArmies;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Battle == battleId && world.Armies.Contains(rows[i].Army) && world.Armies.Get(rows[i].Army).Owner == who)
                {
                    return rows[i].Side;
                }
            }

            return WarSide.None;
        }

        /// <summary>
        /// Checks command 40: the author fights in the battle, the phase is current, the card is in the hand (or
        /// «auto»/«retreat» — retreat in the melee only), no card was played yet in this phase. Null when valid.
        /// </summary>
        public string? CheckCard(World world, CharacterId author, int battleId, int phase, string card)
        {
            if (world is null || card is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(card));
            }

            int i = world.Wars.Ext.Attack.BattleIndex(battleId);
            if (i < 0)
            {
                return "no such battle";
            }

            PhasedBattleRow b = world.Wars.Ext.Attack.Battles[i];
            WarSide side = BattleSideOf(world, battleId, author);
            if (side == WarSide.None)
            {
                return "the author does not fight in this battle";
            }

            if ((int)b.Phase != phase)
            {
                return "not the current phase";
            }

            if (card == "auto")
            {
                return null;
            }

            if (b.Card(side == WarSide.Attacker, phase) != NoCard)
            {
                return "a card was already played in this phase";
            }

            if (card == "retreat")
            {
                return b.Phase == BattlePhase.Melee ? null : "retreat only in the melee";
            }

            int idx = Atk.Cards.FindIndex(c => c.Id == card);
            if (idx < 0)
            {
                return "unknown card";
            }

            Span<int> hand = stackalloc int[8];
            int n = Hand(world, battleId, phase, side == WarSide.Attacker, hand);
            for (int k = 0; k < n; k++)
            {
                if (hand[k] == idx)
                {
                    return null;
                }
            }

            return "the card is not in the hand";
        }

        /// <summary>Applies command 40 that passed <see cref="CheckCard"/>; «auto» scores the rest of the battle at once.</summary>
        public void PlayCard(World world, CharacterId author, int battleId, int phase, string card)
        {
            AttackState s = world.Wars.Ext.Attack;
            int i = s.BattleIndex(battleId);
            PhasedBattleRow b = s.Battles[i];
            bool attacker = BattleSideOf(world, battleId, author) == WarSide.Attacker;
            sbyte code = card == "auto" ? AutoCard : card == "retreat" ? RetreatCard : (sbyte)Atk.Cards.FindIndex(c => c.Id == card);
            if (code == AutoCard)
            {
                b.PhaseEnds = world.Date;
            }

            b.SetCard(attacker, phase, code);
            s.Battles[i] = b;
        }
    }
}
