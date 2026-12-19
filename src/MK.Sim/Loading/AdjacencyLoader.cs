using System;
using System.Collections.Generic;
using MK.Content.Model;
using MK.Core.Entities;
using MK.Sim.Map;

namespace MK.Sim.Loading
{
    /// <summary>
    /// Builds the immutable <see cref="CountyGraph"/> of a day-0 world from the pack's <c>adjacency.yaml</c>
    /// (validated by VAL-G05/G08/N01 before the world is built). Content classes map one to one onto the simulation
    /// enums; travel days come from <see cref="TravelTimes"/>.
    /// </summary>
    public static class AdjacencyLoader
    {
        /// <summary>Builds the graph; counties are resolved through <paramref name="world"/>'s content ID map.</summary>
        /// <exception cref="WorldLoadException">A link names a county that is not in the world, or the graph is not symmetric.</exception>
        public static CountyGraph Build(ContentPack pack, LoadedWorld world, TravelTimes? times = null)
        {
            if (pack is null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            times ??= TravelTimes.Default;
            if (pack.Adjacency.Count == 0)
            {
                return CountyGraph.Empty;
            }

            var halves = new List<(CountyId From, CountyLink Link)>();
            foreach (AdjacencyRecord r in pack.Adjacency)
            {
                CountyId from = Resolve(world, r, r.County);
                foreach (LandLink l in r.Land)
                {
                    LandCost cost = ToSim(l.Cost);
                    halves.Add((from, new CountyLink(Resolve(world, r, l.To), LinkKind.Land, cost, SeaCrossing.None, l.Road, ToRiver(l.River), times.Land(cost, l.Road))));
                }

                foreach (SeaLink s in r.Sea)
                {
                    SeaCrossing crossing = ToSim(s.Crossing);
                    halves.Add((from, new CountyLink(Resolve(world, r, s.To), LinkKind.Sea, LandCost.None, crossing, false, MajorRiver.None, times.Sea(crossing))));
                }
            }

            try
            {
                return CountyGraph.Create(world.World.Counties.SlotCount, halves);
            }
            catch (ArgumentException ex)
            {
                throw new WorldLoadException("Adjacency of pack '" + pack.Manifest.Id + "' is not a symmetric simple graph: " + ex.Message, world.Report);
            }
        }

        /// <summary>Simulation river of a content river name (<see cref="MajorRiver.Other"/> for an unlisted one).</summary>
        public static MajorRiver ToRiver(string? river)
        {
            switch (river)
            {
                case null: return MajorRiver.None;
                case "thames": return MajorRiver.Thames;
                case "severn": return MajorRiver.Severn;
                case "humber": return MajorRiver.Humber;
                case "trent": return MajorRiver.Trent;
                case "shannon": return MajorRiver.Shannon;
                case "forth": return MajorRiver.Forth;
                case "clyde": return MajorRiver.Clyde;
                default: return MajorRiver.Other;
            }
        }

        private static LandCost ToSim(LandCostClass c) => c == LandCostClass.Rough ? LandCost.Rough : c == LandCostClass.Broken ? LandCost.Broken : LandCost.Open;

        private static SeaCrossing ToSim(SeaCrossingType t) => t == SeaCrossingType.OpenSea ? SeaCrossing.OpenSea : t == SeaCrossingType.ShortSea ? SeaCrossing.ShortSea : SeaCrossing.Strait;

        private static CountyId Resolve(LoadedWorld world, AdjacencyRecord r, string county)
        {
            CountyId id = world.County(county);
            if (id.IsNone)
            {
                throw new WorldLoadException(r.Origin + ": adjacency refers to county '" + county + "' that is not in the world", world.Report);
            }

            return id;
        }
    }
}
