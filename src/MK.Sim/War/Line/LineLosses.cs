using System;
using MK.Core;

namespace MK.Sim.War
{
    /// <summary>
    /// The losses of a decided battle of the line (22 §4.10 п. 3–4) without a world: the shares of both sides by the formula of
    /// 19 §5.8 (its numbers — <c>attacks.yaml</c>) and the men lost by every card by the weights of <see cref="LineBuild.LossWeight"/>.
    /// The Погоня is a roll of the world, so its extra share is not here.
    /// </summary>
    public sealed class LineLosses
    {
        private LineLosses(Fx attacker, Fx defender)
        {
            Share = new[] { attacker, defender };
        }

        /// <summary>Share of the men lost: the attacker's, the defender's.</summary>
        public Fx[] Share { get; }

        /// <summary>Men lost by every card of the two sides, parallel to the cards.</summary>
        public int[][] Men { get; } = new int[2][];

        /// <summary>
        /// Counts the losses of <paramref name="state"/>, a decided battle: the lost rounds and the lost Дух are the counters of
        /// the state (they are hashed; the records of the rounds are not). <paramref name="pursuit"/> adds the share of a
        /// pursuit that caught the loser (19 §5.8; the roll is the business of the world).
        /// </summary>
        public static LineLosses Count(LineRules rules, AttackRules shares, LineState state, bool pursuit = false)
        {
            if (rules is null || shares is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : nameof(shares));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (!state.Decided)
            {
                throw new InvalidOperationException("the battle is not decided");
            }

            int winner = state.Winner;
            bool retreated = (state.Flags & LineFlags.Retreated) != 0;

            // The loser: the base, the Дух the winner has left, a line broken before the last round, or «Отступить».
            Fx loser = shares.LoserLossBase + (shares.LoserLossPerMorale * Math.Max(0, Math.Min(rules.LossMoraleCap, state.Morale[winner])));
            loser += (state.Flags & LineFlags.Broken) != 0 && state.Round < LineRules.RoundCount ? shares.LoserLossBroken : Fx.Zero;
            loser += pursuit ? shares.LoserLossPursuit : Fx.Zero;
            loser = Fx.Min(loser, shares.LoserLossMax);
            loser = Fx.Clamp(retreated ? loser + shares.RetreatLosses : loser, Fx.Zero, Fx.One);

            // The winner: the base, the rounds where he won fewer rolls than the enemy, the Дух the dice took from him.
            int lostRounds = state.LostRounds[winner];
            int lostMorale = state.LostMorale[winner];
            Fx won = Fx.Min(shares.WinnerLossBase + (shares.WinnerLossPerRound * lostRounds) + (shares.WinnerLossPerMorale * lostMorale), shares.WinnerLossMax);
            var losses = winner == LineState.Attacker ? new LineLosses(won, loser) : new LineLosses(loser, won);
            for (int side = 0; side < 2; side++)
            {
                losses.Men[side] = Spread(rules, state, side, losses.Share[side]);
            }

            return losses;
        }

        // The men of a side by the weights of its cards: whole parts first, then one by one to the greatest rest.
        private static int[] Spread(LineRules rules, LineState state, int side, Fx share)
        {
            LineCard[] cards = state.Sides[side].Cards;
            var weight = new Fx[cards.Length];
            Fx sum = Fx.Zero;
            int men = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                weight[i] = LineBuild.LossWeight(rules, state, side, i);
                sum += weight[i];
                men += cards[i].Men;
            }

            var lost = new int[cards.Length];
            if (sum <= Fx.Zero)
            {
                return lost;
            }

            var due = new Fx[cards.Length];
            int left = (share * men).RoundToInt();
            int total = left;
            for (int i = 0; i < cards.Length; i++)
            {
                due[i] = weight[i] / sum * total;
                lost[i] = Math.Min(cards[i].Men, due[i].FloorToInt());
                left -= lost[i];
            }

            for (; left > 0; left--)
            {
                int best = -1;
                for (int i = 0; i < cards.Length; i++)
                {
                    if (lost[i] < cards[i].Men && (best < 0 || due[i] - lost[i] > due[best] - lost[best]))
                    {
                        best = i;
                    }
                }

                lost[best]++;
            }

            return lost;
        }
    }
}
