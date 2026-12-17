using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// Solemn deeds of 11 §6.6.6 (coronation, royal wedding, funeral, great feast): price in МД12 of the payer, piety
    /// cost and prestige by rank (<c>economy.yaml</c> → <c>ceremonies</c>). Hooks for other systems (the funeral is paid by
    /// the heir in the first year — the life/succession stream calls <see cref="PayFuneral"/>); the economy itself
    /// never triggers a ceremony. The opinion, Признание and card effects of the table are not modelled yet.
    /// </summary>
    public static class Ceremonies
    {
        /// <summary>Gold price of <paramref name="kind"/> at <paramref name="rank"/> for a payer with <paramref name="md12"/> (negative МД12 counts as 0).</summary>
        public static Fx GoldCost(BalanceTables b, CeremonyKind kind, TitleTier rank, Fx md12)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            return Def(b, kind).GoldMd12[(int)rank] * Fx.Max(Fx.Zero, md12);
        }

        /// <summary>Piety price of <paramref name="kind"/> at <paramref name="rank"/>.</summary>
        public static Fx PietyCost(BalanceTables b, CeremonyKind kind, TitleTier rank)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            return Def(b, kind).Piety[(int)rank];
        }

        /// <summary>Prestige gained: <c>per_rank × max(0, rank − offset)</c> (coronation: +200 × (rank − 2)).</summary>
        public static Fx PrestigeGain(BalanceTables b, CeremonyKind kind, TitleTier rank)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            CeremonyDef d = Def(b, kind);
            return d.PrestigePerRank * Math.Max(0, (int)rank - d.PrestigeRankOffset);
        }

        /// <summary>Funeral price for an heir (11 §6.6.6: 1 / 1,5 / 2 / 3 × МД12 of the payer by the deceased's rank).</summary>
        public static Fx FuneralCost(World world, BalanceTables b, CharacterId heir, TitleTier deceasedRank)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            Fx md12 = world.Rulers.Contains(heir) ? world.Rulers.Get(heir).Md12 : Fx.Zero;
            return GoldCost(b, CeremonyKind.Funeral, deceasedRank, md12);
        }

        /// <summary>
        /// Performs <paramref name="kind"/> for <paramref name="payer"/> (a ruler entry is created when missing): pays gold
        /// (the treasury may go into debt, 11 §8.1) and piety, gains prestige. Refused (false, nothing changes) at the debt
        /// limit, where gold spending other than upkeep is blocked (11 §8.1 «Предел»).
        /// </summary>
        /// <param name="world">World.</param>
        /// <param name="b">Balance tables.</param>
        /// <param name="payer">Paying ruler.</param>
        /// <param name="kind">Ceremony.</param>
        /// <param name="rank">Rank the ceremony is priced and rewarded at (for a funeral: the deceased's rank).</param>
        /// <param name="goldPaid">Gold paid.</param>
        public static bool Perform(World world, BalanceTables b, CharacterId payer, CeremonyKind kind, TitleTier rank, out Fx goldPaid)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref RulerRow r = ref world.EnsureRuler(payer);
            goldPaid = Fx.Zero;
            if (r.DebtStage == DebtStage.Limit)
            {
                return false;
            }

            goldPaid = GoldCost(b, kind, rank, r.Md12);
            r.Gold -= goldPaid;
            r.Piety -= PietyCost(b, kind, rank);
            r.Prestige += PrestigeGain(b, kind, rank);
            return true;
        }

        /// <summary>Funeral of a ruler of <paramref name="deceasedRank"/>, paid by <paramref name="heir"/> (hook for the succession code).</summary>
        public static bool PayFuneral(World world, BalanceTables b, CharacterId heir, TitleTier deceasedRank, out Fx goldPaid)
            => Perform(world, b, heir, CeremonyKind.Funeral, deceasedRank, out goldPaid);

        /// <summary>
        /// Hands the treasury of <paramref name="deceased"/> — gold or debt — to <paramref name="heirs"/> (11 §8.3: the debt
        /// is inherited in full; on a partition, in proportion to the heirs' income, BAL-051). Shares follow the heirs' last
        /// monthly gross income (<see cref="RulerRow.LastDomainIncome"/> + <see cref="RulerRow.LastVassalIncome"/>); equal
        /// shares when none has income; the rounding remainder goes to the first heir. The deceased's gold becomes 0.
        /// </summary>
        public static void InheritTreasury(World world, CharacterId deceased, IReadOnlyList<CharacterId> heirs)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (heirs is null || heirs.Count == 0 || !world.Rulers.Contains(deceased))
            {
                return;
            }

            Fx gold = world.Rulers.Get(deceased).Gold;
            world.Rulers.Get(deceased).Gold = Fx.Zero;
            Fx total = Fx.Zero;
            for (int i = 0; i < heirs.Count; i++)
            {
                total += Income(world, heirs[i]);
            }

            Fx given = Fx.Zero;
            for (int i = heirs.Count - 1; i >= 1; i--)
            {
                Fx part = total > Fx.Zero ? gold * Income(world, heirs[i]) / total : gold / heirs.Count;
                world.EnsureRuler(heirs[i]).Gold += part;
                given += part;
            }

            world.EnsureRuler(heirs[0]).Gold += gold - given;
        }

        private static Fx Income(World world, CharacterId c)
        {
            if (!world.Rulers.Contains(c))
            {
                return Fx.Zero;
            }

            ref RulerRow r = ref world.Rulers.Get(c);
            return Fx.Max(Fx.Zero, r.LastDomainIncome + r.LastVassalIncome);
        }

        private static CeremonyDef Def(BalanceTables b, CeremonyKind kind) => b.Economy.Ceremonies[(int)kind];
    }
}
