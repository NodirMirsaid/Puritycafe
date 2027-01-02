using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.Commands
{
    /// <summary>
    /// "Назначить налог": the author changes the vassal contract (Ряд) of their realm (05 §11.2: one
    /// setting per realm, not more often than once in N years, costs prestige; numbers in
    /// <c>economy.yaml</c> <c>vassal_contract</c>).
    /// </summary>
    public sealed class SetTaxLevelCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public SetTaxLevelCommand(CharacterId author, VassalContract level)
            : base(author)
        {
            Level = level;
        }

        /// <summary>New contract level.</summary>
        public VassalContract Level { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.SetTaxLevel;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            if (!world.Characters.Contains(Author) || !world.Characters.Get(Author).IsAlive)
            {
                return "author is dead or unknown";
            }

            if (world.Indexes.TitlesOf(world, Author).Length == 0)
            {
                return "author holds no title";
            }

            if (!world.Rulers.Contains(Author))
            {
                return "author has no treasury";
            }

            ref RulerRow r = ref world.Rulers.Get(Author);
            if (r.TaxLevel == Level)
            {
                return "contract already at " + Level;
            }

            EconomyConstants e = balance.Economy;
            if (r.TaxLevelChanged && world.Date < r.TaxLevelChangedOn.AddYears(e.ContractChangeCooldownYears))
            {
                return "contract changed on " + r.TaxLevelChangedOn + "; cooldown " + e.ContractChangeCooldownYears + " years";
            }

            if (r.Prestige < e.ContractChangePrestigeCost)
            {
                return "not enough prestige";
            }

            return null;
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            ref RulerRow r = ref world.Rulers.Get(Author);
            r.Prestige -= balance.Economy.ContractChangePrestigeCost;
            r.TaxLevel = Level;
            r.TaxLevelChanged = true;
            r.TaxLevelChangedOn = world.Date;
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("level", Level.ToString()));
        }
    }

    /// <summary>
    /// "Пожаловать титул" (05 §11.3): the author gives one of their titles to a vassal or a courtier, who
    /// becomes (or stays) the author's vassal. Minimal v0 rules: the author holds the title, it is not the
    /// author's primary title, its tier is below the author's top tier; the recipient is alive, is not the
    /// author, and is the author's vassal, courtier or unattached. Opinion effects come with 05 §11.1.
    /// </summary>
    public sealed class GrantTitleCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public GrantTitleCommand(CharacterId author, TitleId title, CharacterId recipient)
            : base(author)
        {
            Title = title;
            Recipient = recipient;
        }

        /// <summary>Granted title.</summary>
        public TitleId Title { get; }

        /// <summary>New holder.</summary>
        public CharacterId Recipient { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.GrantTitle;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Characters.Contains(Author) || !world.Characters.Get(Author).IsAlive)
            {
                return "author is dead or unknown";
            }

            if (!world.Titles.Contains(Title))
            {
                return "title does not exist";
            }

            ref TitleRow t = ref world.Titles.Get(Title);
            if (t.Holder != Author)
            {
                return "author does not hold the title";
            }

            ref CharacterRow author = ref world.Characters.Get(Author);
            if (author.PrimaryTitle == Title)
            {
                return "cannot grant the primary title";
            }

            if (t.Tier >= world.TopTier(Author))
            {
                return "title tier must be below the author's top tier";
            }

            if (Recipient == Author || !world.Characters.Contains(Recipient) || !world.Characters.Get(Recipient).IsAlive)
            {
                return "recipient is invalid or dead";
            }

            ref CharacterRow rec = ref world.Characters.Get(Recipient);

            // An unattached character qualifies only while landless: a landed independent ruler would otherwise be
            // turned into a vassal (with all their titles) without consent (review A-REV).
            bool unattached = rec.Liege.IsNone && rec.Court.IsNone && world.Indexes.TitlesOf(world, Recipient).Length == 0;
            bool attached = rec.Liege == Author || rec.Court == Author || unattached;
            if (!attached)
            {
                return "recipient is neither a vassal nor a courtier of the author";
            }

            // The recipient becomes the author's vassal: it must not be above the author in the liege chain.
            CharacterId up = author.Liege;
            for (int steps = 0; !up.IsNone && world.Characters.Contains(up) && steps <= world.Characters.Count; steps++)
            {
                if (up == Recipient)
                {
                    return "recipient is a liege of the author (liege cycle)";
                }

                up = world.Characters.Get(up).Liege;
            }

            if (world.TopTier(Recipient) >= world.TopTier(Author))
            {
                return "recipient outranks or equals the author";
            }

            return VassalContracts.GrantRefusal(world, Recipient);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            world.SetTitleHolder(Title, Recipient);
            world.SetLiege(Recipient, Author);

            // A county granted to a real vassal leaves abstract tenure (ADR-S3-01): the named holder replaces the unnamed one.
            // The county is looked up by its title: county titles of synthetic worlds carry no capital.
            if (world.Titles.Get(Title).Tier == TitleTier.County)
            {
                CountyId county = RealmSetup.CountyOfTitle(world, Title);
                if (world.Counties.Contains(county))
                {
                    world.Counties.Get(county).Tenure = CountyTenure.Direct;
                    world.Counties.Get(county).TenureChangedOn = default; // a new holder, a new count (20 §3.4)
                }
            }

            ref CharacterRow rec = ref world.Characters.Get(Recipient);
            rec.Flags |= CharacterFlags.Ruler;
            TitleTier tier = world.Titles.Get(Title).Tier;
            if (!world.Titles.Contains(rec.PrimaryTitle) || world.Titles.Get(rec.PrimaryTitle).Tier < tier)
            {
                rec.PrimaryTitle = Title;
            }

            world.EnsureRuler(Recipient);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            args.Add(new KeyValuePair<string, string>("title", H(Title.Packed)));
            args.Add(new KeyValuePair<string, string>("recipient", H(Recipient.Packed)));
        }
    }
}
