using System;
using System.Collections.Generic;
using MK.Content.Model;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// Deed tags (18 §3.6): a bit per word of <see cref="EventVocabulary.ActTags"/> (the list index is the bit) and the tags of the
    /// command bus (<see cref="Of(MK.Sim.Commands.Command, World)"/>, computed from the type and fields of a command before it applies; the JSON does not change).
    /// </summary>
    public static class ActTags
    {
        /// <summary>Bit of a tag word, −1 when unknown.</summary>
        public static int Bit(string word)
        {
            IReadOnlyList<string> all = EventVocabulary.ActTags;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == word)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Mask of a list of tag words (unknown words are ignored).</summary>
        public static ulong Mask(IEnumerable<string> words)
        {
            ulong m = 0;
            if (words == null)
            {
                return 0;
            }

            foreach (string w in words)
            {
                int b = Bit(w);
                if (b >= 0)
                {
                    m |= 1UL << b;
                }
            }

            return m;
        }

        /// <summary>Mask of one tag word.</summary>
        public static ulong Of(string word)
        {
            int b = Bit(word);
            return b < 0 ? 0 : 1UL << b;
        }

        /// <summary>Words of a mask, in list order.</summary>
        public static List<string> Words(ulong mask)
        {
            var list = new List<string>();
            IReadOnlyList<string> all = EventVocabulary.ActTags;
            for (int i = 0; i < all.Count; i++)
            {
                if ((mask & (1UL << i)) != 0)
                {
                    list.Add(all[i]);
                }
            }

            return list;
        }

        /// <summary>
        /// Tags of a bus command (18 §3.6 table «Команды шины с тегами»), read before it applies: tax up <c>take.dues</c> / down
        /// <c>give.gift</c>; grant <c>give.land</c>; war under a truce <c>oath.break</c>; an attack order <c>war.fight</c>; siege
        /// assault / wait / bribe <c>war.fight</c> / <c>war.avoid</c> / <c>war.tribute</c>; conceding peace <c>war.tribute</c>; a raid
        /// <c>war.raid</c>; danegeld and bought peace <c>war.tribute</c>; a church, school or minster work <c>faith.devout</c>; a prisoner
        /// released <c>mercy</c> / ransomed <c>take.dues</c>; a ravaging raid <c>cruel</c>; a landed vassal removed from the council <c>punish</c>. Marriage and event choices carry none (an event option has its own tags).
        /// </summary>
        public static ulong Of(Command command, World world)
        {
            if (command is null || world is null)
            {
                return 0;
            }

            switch (command)
            {
                case SetTaxLevelCommand tax:
                {
                    if (!world.Rulers.Contains(tax.Author))
                    {
                        return 0;
                    }

                    // The dues themselves, not the order of the enum: «Знамёна» take less than «Равновесие» (governments.csv).
                    if (world.Tables == null)
                    {
                        return 0;
                    }

                    ref RulerRow r = ref world.Rulers.Get(tax.Author);
                    Fx[] rates = world.Tables.Government(r.Government).VassalTax;
                    Fx now = rates[(int)r.TaxLevel];
                    Fx then = rates[(int)tax.Level];
                    return then > now ? Of("take.dues") : then < now ? Of("give.gift") : 0;
                }

                case GrantTitleCommand _:
                    return Of("give.land");
                case DeclareWarCommand dw:
                {
                    if (!world.Titles.Contains(dw.Target))
                    {
                        return 0;
                    }

                    CharacterId enemy = world.Titles.Get(dw.Target).Holder;
                    return !enemy.IsNone && world.Wars.HasTruce(dw.Author, WarQueries.TopLiege(world, enemy), world.Date) ? Of("oath.break") : 0;
                }

                case MoveArmyCommand mv:
                    return mv.Order == ArmyOrder.Attack ? Of("war.fight") : 0;
                case SiegeDecisionCommand sd:
                    return sd.Choice == SiegeChoice.Assault ? Of("war.fight") : sd.Choice == SiegeChoice.Wait ? Of("war.avoid") : Of("war.tribute");
                case OfferPeaceCommand op:
                    return op.Kind == PeaceKind.Concede || op.Kind == PeaceKind.BuyPeace ? Of("war.tribute") : 0;
                case StartRaidCommand _:
                    return Of("war.raid");
                case PayDanegeldCommand _:
                    return Of("war.tribute");
                case StartConstructionCommand sc:
                    // Building lines are stable (balance/buildings.csv: «новые строки — только в конец»): 3 church, 10 school.
                    // A church or a school, or any line in a temple holding (a minster), is a deed of faith.
                    return sc.Line == 3 || sc.Line == 10 || (world.Holdings.Contains(sc.Holding) && world.Holdings.Get(sc.Holding).Kind == HoldingKind.Temple) ? Of("faith.devout") : 0;
                case PrisonerDecisionCommand pd:
                    return pd.Action == PrisonerAction.Release ? Of("mercy") : pd.Action == PrisonerAction.Ransom ? Of("take.dues") : 0;
                case SetRaidIntentCommand ri:
                    return ri.Intent == RaidIntent.Ravage ? Of("cruel") : 0;
                case AppointCouncilCommand ac:
                {
                    // Removing a landed vassal from his seat (18 §3.6) is a slight.
                    if (!world.Rulers.Contains(ac.Author))
                    {
                        return 0;
                    }

                    CharacterId old = world.Rulers.Get(ac.Author).GetSeat(ac.Seat).Member;
                    return !old.IsNone && old != ac.Member && world.Rulers.Contains(old) ? Of("punish") : 0;
                }

                default:
                    return 0;
            }
        }
    }
}
