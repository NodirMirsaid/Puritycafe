using System;
using System.Collections.Generic;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Deeds;

namespace MK.Sim.Commands
{
    /// <summary>
    /// «Забрать награду» (21 «Завязка» §4): the player takes the reward of a done deed. Valid only for the player's character,
    /// only for a deed that is done and not yet claimed; the AI never issues it. The deed is named by its content id, so a journal
    /// stays readable when the list of deeds grows.
    /// </summary>
    public sealed class ClaimDeedCommand : Command
    {
        /// <summary>Creates the command.</summary>
        public ClaimDeedCommand(CharacterId author, string deed)
            : base(author)
        {
            Deed = deed ?? string.Empty;
        }

        /// <summary>Content id of the deed (<c>deed.*</c>).</summary>
        public string Deed { get; }

        /// <inheritdoc/>
        public override CommandType Type => CommandType.ClaimDeed;

        /// <inheritdoc/>
        public override string? Validate(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return DeedSystem.CheckClaim(world, Author, Deed);
        }

        /// <inheritdoc/>
        public override void Apply(World world, BalanceTables balance)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            DeedSystem.Claim(world, Author, Deed);
        }

        /// <inheritdoc/>
        protected override void WriteArgs(List<KeyValuePair<string, string>> args)
        {
            if (args is null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            args.Add(new KeyValuePair<string, string>("deed", Deed));
        }
    }
}
