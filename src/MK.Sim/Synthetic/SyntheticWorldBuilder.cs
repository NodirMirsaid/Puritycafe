using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;

namespace MK.Sim.Synthetic
{
    /// <summary>Shape of a synthetic world.</summary>
    public sealed class SyntheticWorldOptions
    {
        /// <summary>Start date.</summary>
        public GameDate Start { get; set; } = GameDate.FromYmd(867, 1, 1);

        /// <summary>Number of independent kingdoms.</summary>
        public int Kingdoms { get; set; } = 2;

        /// <summary>Duchies per kingdom (duchy 0 is held by the king).</summary>
        public int DuchiesPerKingdom { get; set; } = 3;

        /// <summary>Counties per duchy.</summary>
        public int CountiesPerDuchy { get; set; } = 4;

        /// <summary>Children per landed ruler (courtiers at the parent's court).</summary>
        public int ChildrenPerRuler { get; set; } = 2;
    }

    /// <summary>Handles of the generated hierarchy (for scripted commands in tests and benchmarks).</summary>
    public sealed class SyntheticWorld
    {
        internal SyntheticWorld(World world)
        {
            World = world;
        }

        /// <summary>The world.</summary>
        public World World { get; }

        /// <summary>Kings, one per kingdom.</summary>
        public List<CharacterId> Kings { get; } = new List<CharacterId>();

        /// <summary>Dukes (vassals of the kings).</summary>
        public List<CharacterId> Dukes { get; } = new List<CharacterId>();

        /// <summary>Counts (vassals of kings or dukes).</summary>
        public List<CharacterId> Counts { get; } = new List<CharacterId>();

        /// <summary>Courtier children of landed rulers.</summary>
        public List<CharacterId> Courtiers { get; } = new List<CharacterId>();

        /// <summary>Kingdom titles.</summary>
        public List<TitleId> KingdomTitles { get; } = new List<TitleId>();

        /// <summary>County titles held directly by each duke, in <see cref="Dukes"/> order.</summary>
        public List<List<TitleId>> DukeCounties { get; } = new List<List<TitleId>>();
    }

    /// <summary>
    /// Builds a deterministic synthetic world for golden tests and benchmarks (08 SIM-07) without any content
    /// pack. All characters are anonymous placeholders (no content key, no name, not <see cref="CharacterFlags.Historical"/>):
    /// this is a test fixture, not historical data, and must never be shipped as content. Every random choice
    /// is drawn from one <see cref="Rng"/> stream of the seed in a fixed order.
    /// </summary>
    public static class SyntheticWorldBuilder
    {
        /// <summary>RNG stream of the builder ("SYNTHWLD").</summary>
        public const ulong Stream = 0x5359_4E54_4857_4C44UL;

        /// <summary>Builds the world.</summary>
        public static SyntheticWorld Build(ulong seed, BalanceTables balance, SyntheticWorldOptions? options = null)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            SyntheticWorldOptions o = options ?? new SyntheticWorldOptions();
            var rng = new Rng(seed, Stream);
            var world = new World(seed, o.Start);
            var result = new SyntheticWorld(world);

            for (int k = 0; k < o.Kingdoms; k++)
            {
                CharacterId king = NewRuler(world, balance, ref rng, CharacterId.None, o, result);
                result.Kings.Add(king);
                TitleId kingdom = world.CreateTitle(new TitleRow { Tier = TitleTier.Kingdom, Holder = king, Flags = TitleFlags.GameConstruct });
                result.KingdomTitles.Add(kingdom);
                world.Characters.Get(king).PrimaryTitle = kingdom;
                world.Rulers.Get(king).Prestige = Fx.FromInt(300);

                for (int d = 0; d < o.DuchiesPerKingdom; d++)
                {
                    CharacterId duke = d == 0 ? king : NewRuler(world, balance, ref rng, king, o, result);
                    TitleId duchy = world.CreateTitle(new TitleRow { Tier = TitleTier.Duchy, DejureParent = kingdom, Holder = duke, Flags = TitleFlags.GameConstruct });
                    var held = new List<TitleId>();
                    if (d > 0)
                    {
                        result.Dukes.Add(duke);
                        result.DukeCounties.Add(held);
                        world.Characters.Get(duke).PrimaryTitle = duchy;
                    }

                    for (int c = 0; c < o.CountiesPerDuchy; c++)
                    {
                        // The duchy holder keeps the first half of the counties, the rest go to counts.
                        bool keep = c < (o.CountiesPerDuchy + 1) / 2;
                        CharacterId holder = keep ? duke : NewRuler(world, balance, ref rng, duke, o, result);
                        TitleId ct = world.CreateTitle(new TitleRow { Tier = TitleTier.County, DejureParent = duchy, Holder = holder, Flags = TitleFlags.GameConstruct });
                        CountyId county = NewCounty(world, balance, ref rng, ct);
                        if (keep)
                        {
                            held.Add(ct);
                        }
                        else
                        {
                            result.Counts.Add(holder);
                            world.Characters.Get(holder).PrimaryTitle = ct;
                        }

                        if (c == 0)
                        {
                            world.Titles.Get(duchy).Capital = county;
                            if (d == 0)
                            {
                                world.Titles.Get(kingdom).Capital = county;
                            }
                        }
                    }
                }
            }

            world.RebuildIndexes();
            return result;
        }

        private static CharacterId NewRuler(World world, BalanceTables balance, ref Rng rng, CharacterId liege, SyntheticWorldOptions o, SyntheticWorld result)
        {
            int startYear = o.Start.Year;
            DynastyId dyn = world.Dynasties.Create(new DynastyRow { Renown = Fx.FromInt(rng.NextInt(0, 200)) });
            HouseId house = world.Houses.Create(new HouseRow { Dynasty = dyn });
            CharacterId ruler = world.CreateCharacter(new CharacterRow
            {
                Birth = GameDate.FromYmd(startYear - rng.NextInt(20, 55), rng.NextInt(1, 13), rng.NextInt(1, 29)),
                House = house,
                Flags = CharacterFlags.Ruler,
                Liege = liege,
                Health = Fx16.FromInt(rng.NextInt(3, 9)),
                Fertility = (byte)rng.NextInt(20, 80),
                Diplomacy = (byte)rng.NextInt(0, 21),
                Martial = (byte)rng.NextInt(0, 21),
                Stewardship = (byte)rng.NextInt(0, 21),
                Intrigue = (byte)rng.NextInt(0, 21),
                Learning = (byte)rng.NextInt(0, 21),
                Prowess = (byte)rng.NextInt(0, 21),
            });
            ref DynastyRow d = ref world.Dynasties.Get(dyn);
            d.Founder = ruler;
            d.Head = ruler;
            d.MemberCountAlive = 1 + o.ChildrenPerRuler;
            ref HouseRow h = ref world.Houses.Get(house);
            h.Founder = ruler;
            h.Head = ruler;

            ref RulerRow r = ref world.EnsureRuler(ruler);
            r.Gold = Fx.FromInt(rng.NextInt(20, 201));
            r.Prestige = Fx.FromInt(rng.NextInt(50, 251));
            r.Court = (CourtPomp)rng.NextInt(0, 3);
            r.Spearmen = (byte)rng.NextInt(0, 3);
            r.Archers = (byte)rng.NextInt(0, 2);
            r.HeavyCavalry = (byte)rng.NextInt(0, 2);
            r.Government = 0;

            for (int i = 0; i < o.ChildrenPerRuler; i++)
            {
                CharacterId child = world.CreateCharacter(new CharacterRow
                {
                    Birth = GameDate.FromYmd(startYear - rng.NextInt(1, 18), rng.NextInt(1, 13), rng.NextInt(1, 29)),
                    House = house,
                    Flags = rng.ChancePercent(50) ? CharacterFlags.Female : CharacterFlags.None,
                    Father = ruler,
                    Court = ruler,
                    Health = Fx16.FromInt(rng.NextInt(4, 9)),
                    Stewardship = (byte)rng.NextInt(0, 15),
                });
                result.Courtiers.Add(child);
            }

            return ruler;
        }

        private static CountyId NewCounty(World world, BalanceTables balance, ref Rng rng, TitleId title)
        {
            int terrain = rng.NextInt(0, Math.Min(6, balance.Terrains.Count));
            int limit = balance.Terrain(terrain).DevelopmentLimit;
            CountyId county = world.Counties.Create(new CountyRow
            {
                Title = title,
                Terrain = (byte)terrain,
                Development = (byte)Math.Min(limit, rng.NextInt(3, 41)),
                Control = (byte)rng.NextInt(60, 101),
            });

            int slot = 0;
            AddHolding(world, balance, ref rng, county, slot++, HoldingKind.Castle);
            if (rng.ChancePercent(70))
            {
                AddHolding(world, balance, ref rng, county, slot++, HoldingKind.Town);
            }

            if (rng.ChancePercent(60))
            {
                AddHolding(world, balance, ref rng, county, slot++, HoldingKind.Temple);
            }

            return county;
        }

        private static void AddHolding(World world, BalanceTables balance, ref Rng rng, CountyId county, int slot, HoldingKind kind)
        {
            var row = new HoldingRow { County = county, Kind = kind, Level = 1 };
            int buildings = rng.NextInt(0, 3);
            for (int i = 0; i < buildings && balance.Buildings.Count > 0; i++)
            {
                int line = rng.NextInt(0, balance.Buildings.Count);
                bool duplicate = false;
                for (int j = 0; j < i; j++)
                {
                    duplicate |= row.GetBuilding(j) != 0 && row.GetBuilding(j) >> 8 == line;
                }

                if (duplicate || !balance.Buildings[line].CanBuildIn(kind))
                {
                    continue;
                }

                row.SetBuilding(i, HoldingRow.PackBuilding(line, rng.NextInt(1, 3)));
            }

            HoldingId h = world.Holdings.Create(row);
            world.Counties.Get(county).SetHolding(slot, h);
        }
    }
}
