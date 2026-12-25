using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Economy
{
    /// <summary>
    /// What a vassal owes its liege: the one place that joins the Ряд of the realm (05 §11.2), the opinion of the vassal
    /// (20 §4.3, М_расположения of 11 §6.3) and its autonomy (20 §9.5). The economy pulse, the levy, the wars, the council and
    /// the screens all ask here, so a forecast and the pulse cannot disagree. Pure reads, no allocation.
    /// <para>
    /// A free vassal (<see cref="VassalAutonomy.Free"/>, «вольный») keeps his liege nominally: he pays the lowest rate any Ряд
    /// of the liege's government has, whatever the liege chooses; he brings men only by consent (his opinion of the liege is at
    /// least <see cref="WarRules.FreeVassalConsentOpinion"/>), and then the smallest levy share; he declares wars and makes
    /// alliances himself, but no conquests and never against his liege, the liege's realm or its allies, nor against a truce of the
    /// liege; the liege neither puts him or his men to service without that consent nor builds in his land.
    /// </para>
    /// <para>
    /// The terms belong to a title (<see cref="RulerRow.AutonomyTitle"/>, Cornwall), not to the man: without it he is an ordinary
    /// vassal. While he holds it, land he won himself stands under the same terms; a county of the liege's he does not take
    /// (<see cref="GrantRefusal"/>), so the terms never spread over the liege's own land. When his land is the goal of a war, he
    /// fights beside his liege with his whole levy (<see cref="WarExt.OnDeclared"/>); a man at war on his own account sends his liege
    /// nobody, because the same men cannot march twice.
    /// </para>
    /// </summary>
    public static class VassalContracts
    {
        /// <summary>
        /// True when <paramref name="id"/> has a living liege and stands under it as a free vassal (20 §9.5): he still holds the title
        /// the terms belong to.
        /// </summary>
        public static bool IsFree(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Rulers.Contains(id) || world.Rulers.Get(id).Autonomy != VassalAutonomy.Free || !world.Characters.Contains(id))
            {
                return false;
            }

            TitleId terms = world.Rulers.Get(id).AutonomyTitle;
            return world.Titles.Contains(terms) && world.Titles.Get(terms).Holder == id && WarQueries.IsLiving(world, world.Characters.Get(id).Liege);
        }

        /// <summary>Why <paramref name="who"/> takes no county from his liege; null when he may. The terms of Cornwall do not spread to land of the liege.</summary>
        public static string? GrantRefusal(World world, CharacterId who)
            => IsFree(world, who) ? "a free vassal takes no land from his liege" : null;

        /// <summary>
        /// True when the free vassal <paramref name="vassal"/> fights a war of his own or his land is attacked: his men are in his own
        /// armies, so none go to the liege's muster (20 §9.5).
        /// </summary>
        public static bool FightsHimself(World world, CharacterId vassal)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return IsFree(world, vassal) && world.Wars.IsAtWar(vassal);
        }

        /// <summary>
        /// A free vassal of the realm of one ruler who is at war with the other (either way round), else none: the two rulers make no
        /// alliance over his head.
        /// </summary>
        public static CharacterId AtWarAcross(World world, CharacterId a, CharacterId b)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Wars.Wars.Count == 0)
            {
                return CharacterId.None;
            }

            foreach (CharacterId v in world.Rulers)
            {
                if (!IsFree(world, v))
                {
                    continue;
                }

                CharacterId top = WarQueries.TopLiege(world, v);
                if ((top == a && v != b && !WarQueries.EnemyWar(world, v, b).IsNone) || (top == b && v != a && !WarQueries.EnemyWar(world, v, a).IsNone))
                {
                    return v;
                }
            }

            return CharacterId.None;
        }

        /// <summary>True when <paramref name="id"/> decides on wars and alliances himself: he has no liege, or he is a free vassal.</summary>
        public static bool ActsFreely(World world, CharacterId id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return world.Characters.Contains(id) && (world.Characters.Get(id).Liege.IsNone || IsFree(world, id));
        }

        /// <summary>
        /// Opinion of <paramref name="vassal"/> about <paramref name="liege"/> that the dues follow: <see cref="RoleplayOpinion.Total"/>
        /// with the role-play layer, else <see cref="WarExt.Opinion"/>; 0 in a world with neither.
        /// </summary>
        public static int Opinion(World world, BalanceTables balance, CharacterId vassal, CharacterId liege)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (world.RoleplayEnabled)
            {
                return RoleplayOpinion.Total(world, vassal, liege);
            }

            return balance.War != null ? WarExt.Of(world, balance, balance.War).Opinion(world, vassal, liege) : 0;
        }

        /// <summary>Tax multiplier for an opinion (20 §4.3: ≥ +50 → 1,10; 0…49 → 1; −1…−49 → 0,85; ≤ −50 → 0,60).</summary>
        public static Fx OpinionMultiplier(EconomyConstants e, int opinion)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            return opinion >= e.VassalTaxWarmFrom ? e.VassalTaxWarm : opinion >= 0 ? Fx.One : opinion > e.VassalTaxColdTo ? e.VassalTaxCool : e.VassalTaxCold;
        }

        /// <summary>Tax rate before the opinion: the rate of the liege's Ряд, for a free vassal the lowest rate of the liege's government.</summary>
        public static Fx TaxRate(BalanceTables balance, in RulerRow liege, bool free) => TaxRate(balance, liege.Government, liege.TaxLevel, free);

        /// <summary>Tax rate before the opinion under government <paramref name="government"/> and Ряд <paramref name="contract"/>.</summary>
        public static Fx TaxRate(BalanceTables balance, int government, VassalContract contract, bool free)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            Fx[] rates = balance.Government(government).VassalTax;
            if (!free)
            {
                return rates[(int)contract];
            }

            return Fx.Min(rates[0], Fx.Min(rates[1], rates[2]));
        }

        /// <summary>
        /// Multiplier of the dues of <paramref name="vassal"/>: <see cref="OpinionMultiplier"/> of its opinion; a free vassal never pays
        /// above his nominal rate (the 1,10 of a warm opinion does not apply to him), but he withholds like the others.
        /// </summary>
        public static Fx TaxMultiplier(World world, BalanceTables balance, CharacterId vassal, CharacterId liege)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            Fx m = OpinionMultiplier(balance.Economy, Opinion(world, balance, vassal, liege));
            return IsFree(world, vassal) ? Fx.Min(Fx.One, m) : m;
        }

        /// <summary>Monthly share of <paramref name="gross"/> that <paramref name="vassal"/> pays to <paramref name="liege"/>, with the liege's Ряд set to <paramref name="contract"/>.</summary>
        public static Fx TaxShare(World world, BalanceTables balance, Fx gross, CharacterId vassal, CharacterId liege, VassalContract contract, out Fx multiplier)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            multiplier = TaxMultiplier(world, balance, vassal, liege);
            int government = world.Rulers.Contains(liege) ? world.Rulers.Get(liege).Government : 0;
            return gross * TaxRate(balance, government, contract, IsFree(world, vassal)) * multiplier;
        }

        /// <summary>Monthly share of <paramref name="gross"/> that <paramref name="vassal"/> pays to <paramref name="liege"/> under the present Ряд.</summary>
        public static Fx TaxShare(World world, BalanceTables balance, Fx gross, CharacterId vassal, CharacterId liege, out Fx multiplier)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            VassalContract contract = world.Rulers.Contains(liege) ? world.Rulers.Get(liege).TaxLevel : VassalContract.Balance;
            return TaxShare(world, balance, gross, vassal, liege, contract, out multiplier);
        }

        /// <summary>True when the free vassal <paramref name="vassal"/> agrees to serve <paramref name="liege"/> now (20 §9.5): his opinion reaches the threshold.</summary>
        public static bool Consents(World world, BalanceTables? balance, WarRules rules, CharacterId vassal, CharacterId liege)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int opinion = world.RoleplayEnabled ? RoleplayOpinion.Total(world, vassal, liege) : WarExt.Of(world, balance, rules).Opinion(world, vassal, liege);
            return opinion >= rules.FreeVassalConsentOpinion;
        }

        /// <summary>
        /// Share of its own levy that <paramref name="vassal"/> sends to <paramref name="liege"/> under Ряд <paramref name="contract"/>: 0 while
        /// it is at war with the liege; a free vassal sends the smallest share of the three Ряды when he consents and has no war
        /// himself, else nothing.
        /// </summary>
        public static Fx LevyShare(World world, BalanceTables? balance, WarRules rules, CharacterId vassal, CharacterId liege, VassalContract contract)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (!Mobilization.SendsLevy(world, vassal, liege))
            {
                return Fx.Zero;
            }

            if (!IsFree(world, vassal))
            {
                return rules.VassalLevyShare[(int)contract];
            }

            return !world.Wars.IsAtWar(vassal) && Consents(world, balance, rules, vassal, liege) ? FreeLevyShare(rules) : Fx.Zero;
        }

        /// <summary>Levy share of a consenting free vassal: the smallest of the three Ряды.</summary>
        public static Fx FreeLevyShare(WarRules rules)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return Fx.Min(rules.VassalLevyShare[0], Fx.Min(rules.VassalLevyShare[1], rules.VassalLevyShare[2]));
        }

        /// <summary>
        /// True when <paramref name="man"/> may be put to service in the armies of <paramref name="ruler"/>: a man of the court or a direct
        /// vassal; a free vassal only when he consents (20 §9.5: «сюзерен не назначает у него людей»).
        /// </summary>
        public static bool Serves(World world, WarRules rules, CharacterId man, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref CharacterRow c = ref world.Characters.Get(man);
            if (c.Court == ruler)
            {
                return true;
            }

            return c.Liege == ruler && (!IsFree(world, man) || Consents(world, null, rules, man, ruler));
        }

        /// <summary>
        /// Why a free vassal may not turn on <paramref name="other"/> (war) — the peace with his liege (20 §9.5); null when he may, and
        /// always for everybody else. <paramref name="other"/> is the top of the other side's realm.
        /// </summary>
        public static string? CheckOwnWar(World world, CharacterId vassal, CharacterId other)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!IsFree(world, vassal))
            {
                return null;
            }

            CharacterId top = WarQueries.TopLiege(world, vassal);
            if (WarQueries.TopLiege(world, other) == top)
            {
                return "a free vassal keeps peace with the realm of his liege";
            }

            if (WarExt.AreAllied(world, top, other))
            {
                return "the target is an ally of the liege";
            }

            return world.Wars.HasTruce(top, other, world.Date) ? "the liege has a truce with the target" : null;
        }
    }
}
