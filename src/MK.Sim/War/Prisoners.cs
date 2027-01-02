using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>Decision about a prisoner (16 §2.5.3, command 42).</summary>
    public enum PrisonerAction : byte
    {
        /// <summary>Keep in custody.</summary>
        Keep = 0,

        /// <summary>Ask the prisoner's lord for ransom (paid at once, 11 §7.6).</summary>
        Ransom = 1,

        /// <summary>Release without ransom: the prisoner remembers the kindness.</summary>
        Release = 2,

        /// <summary>Exchange for one of the captor's people held by the prisoner's lord.</summary>
        Exchange = 3,
    }

    public sealed partial class WarExt
    {
        /// <summary>The lord who pays for a prisoner: the top liege of the prisoner (itself when independent).</summary>
        public static CharacterId RansomPayer(World world, CharacterId prisoner)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return WarQueries.TopLiege(world, prisoner);
        }

        /// <summary>The ransom of a prisoner (11 §7.6: <c>12 × МД12 × k_ранга × k_родства</c> of the payer).</summary>
        public Fx RansomOf(World world, CharacterId prisoner)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            CharacterId payer = RansomPayer(world, prisoner);
            if (payer.IsNone || !world.Rulers.Contains(payer))
            {
                return Fx.Zero;
            }

            Fx kin = prisoner == payer ? _rules.RansomRuler : WarDiplomacy.IsHeir(world, payer, prisoner) ? _rules.RansomHeir : _rules.RansomOther;
            return WarMath.Ransom(_rules, world.Rulers.Get(payer).Md12, world.TopTier(payer), kin);
        }

        // A prisoner of the payer's realm held by the captor of `prisoner`'s side, for an exchange.
        private static int ExchangeFor(World world, CharacterId captor, CharacterId prisoner)
        {
            CharacterId lord = WarQueries.TopLiege(world, prisoner);
            CharacterId mine = WarQueries.TopLiege(world, captor);
            for (int i = 0; i < world.Wars.Prisoners.Count; i++)
            {
                PrisonerRecord p = world.Wars.Prisoners[i];
                if (WarQueries.TopLiege(world, p.Captor) == lord && WarQueries.InRealmOf(world, p.Prisoner, mine))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Checks command 42. Null when valid.</summary>
        public string? CheckPrisoner(World world, CharacterId author, CharacterId prisoner, PrisonerAction action)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int i = world.Wars.PrisonerIndex(prisoner);
            if (i < 0 || world.Wars.Prisoners[i].Captor != author)
            {
                return "not the author's prisoner";
            }

            switch (action)
            {
                case PrisonerAction.Keep:
                case PrisonerAction.Release:
                    return null;
                case PrisonerAction.Ransom:
                    CharacterId payer = RansomPayer(world, prisoner);
                    if (payer == author || payer.IsNone || !world.Rulers.Contains(payer))
                    {
                        return "nobody pays for this prisoner";
                    }

                    return world.Rulers.Get(payer).Gold >= RansomOf(world, prisoner) ? null : "the lord cannot pay";
                case PrisonerAction.Exchange:
                    return ExchangeFor(world, author, prisoner) >= 0 ? null : "nobody to exchange";
                default:
                    return "unknown decision";
            }
        }

        /// <summary>Applies command 42 that passed <see cref="CheckPrisoner"/>.</summary>
        public void DecidePrisoner(World world, CharacterId author, CharacterId prisoner, PrisonerAction action)
        {
            if (action == PrisonerAction.Keep)
            {
                return;
            }

            Fx ransom = Fx.Zero;
            if (action == PrisonerAction.Ransom)
            {
                ransom = RansomOf(world, prisoner);
                Treasury.Transfer(world, RansomPayer(world, prisoner), author, GoldFlow.Ransom, ransom);
            }
            else if (action == PrisonerAction.Release)
            {
                world.Wars.Ext.Opinions.Add(new OpinionMod(prisoner, author, Atk.ReleaseOpinion, world.Date.AddYears(Atk.ReleaseOpinionYears)));
            }
            else
            {
                int k = ExchangeFor(world, author, prisoner);
                Free(world, world.Wars.Prisoners[k].Prisoner, Fx.Zero);
            }

            Free(world, prisoner, ransom);
        }

        private static void Free(World world, CharacterId prisoner, Fx ransom)
        {
            int i = world.Wars.PrisonerIndex(prisoner);
            if (i < 0)
            {
                return;
            }

            PrisonerRecord pr = world.Wars.Prisoners[i];
            world.Wars.Prisoners.RemoveAt(i);
            if (world.Characters.Contains(prisoner))
            {
                world.Characters.Get(prisoner).Flags &= ~CharacterFlags.Prisoner;
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.PrisonerDecided, pr.War, CountyId.None, prisoner, pr.Captor, ransom));
        }

        // AI captors of raid captives (no war ends their custody) ask ransom at once when the lord can pay, else release
        // after a year (16 §2.5.3).
        private void AiPrisoners(World world)
        {
            for (int i = world.Wars.Prisoners.Count - 1; i >= 0; i--)
            {
                if (i >= world.Wars.Prisoners.Count)
                {
                    continue;
                }

                PrisonerRecord pr = world.Wars.Prisoners[i];
                if (!pr.War.IsNone || IsPlayer(world, pr.Captor))
                {
                    continue;
                }

                if (CheckPrisoner(world, pr.Captor, pr.Prisoner, PrisonerAction.Ransom) == null)
                {
                    DecidePrisoner(world, pr.Captor, pr.Prisoner, PrisonerAction.Ransom);
                }
                else if (world.Date.Month == 1)
                {
                    DecidePrisoner(world, pr.Captor, pr.Prisoner, PrisonerAction.Release);
                }
            }
        }
    }
}
