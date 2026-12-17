using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.Map
{
    /// <summary>Kind of a link between two counties.</summary>
    public enum LinkKind : byte
    {
        /// <summary>Common land border: one march step.</summary>
        Land = 1,

        /// <summary>Abstract sea crossing between coasts (05 §14.5: no sea battles).</summary>
        Sea = 2,
    }

    /// <summary>Terrain class of a land step (05 §14.5, from 11 §4.3 terrain).</summary>
    public enum LandCost : byte
    {
        /// <summary>Not a land link.</summary>
        None = 0,

        /// <summary>Farmland or plains.</summary>
        Open = 1,

        /// <summary>Hills or forest.</summary>
        Broken = 2,

        /// <summary>Mountains or marsh.</summary>
        Rough = 3,
    }

    /// <summary>Type of a sea crossing, by the width of the sea between the nearest shores.</summary>
    public enum SeaCrossing : byte
    {
        /// <summary>Not a sea link.</summary>
        None = 0,

        /// <summary>Strait or firth (under about 40 km).</summary>
        Strait = 1,

        /// <summary>Short sea (about 40–120 km).</summary>
        ShortSea = 2,

        /// <summary>Open sea (over about 120 km).</summary>
        OpenSea = 3,
    }

    /// <summary>Major river crossed by a land step (05 §14.6 «переправа»: −5 to the attacker's advantage).</summary>
    public enum MajorRiver : byte
    {
        /// <summary>No river crossing.</summary>
        None = 0,

        /// <summary>A river not in this list (content named a river the simulation does not know).</summary>
        Other = 1,

        /// <summary>Thames.</summary>
        Thames = 2,

        /// <summary>Severn.</summary>
        Severn = 3,

        /// <summary>Humber.</summary>
        Humber = 4,

        /// <summary>Trent.</summary>
        Trent = 5,

        /// <summary>Shannon.</summary>
        Shannon = 6,

        /// <summary>Forth.</summary>
        Forth = 7,

        /// <summary>Clyde.</summary>
        Clyde = 8,
    }

    /// <summary>One directed half of a county link (each link is stored from both ends with equal attributes).</summary>
    public readonly struct CountyLink
    {
        /// <summary>Creates a link.</summary>
        public CountyLink(CountyId to, LinkKind kind, LandCost cost, SeaCrossing crossing, bool road, MajorRiver river, Fx travelDays)
        {
            To = to;
            Kind = kind;
            Cost = cost;
            Crossing = crossing;
            Road = road;
            River = river;
            TravelDays = travelDays;
        }

        /// <summary>Neighbouring county.</summary>
        public CountyId To { get; }

        /// <summary>Land or sea.</summary>
        public LinkKind Kind { get; }

        /// <summary>Terrain class of a land step (<see cref="LandCost.None"/> for sea).</summary>
        public LandCost Cost { get; }

        /// <summary>Crossing type of a sea link (<see cref="SeaCrossing.None"/> for land).</summary>
        public SeaCrossing Crossing { get; }

        /// <summary>A road joins both counties (land only).</summary>
        public bool Road { get; }

        /// <summary>Major river crossed by the step (land only).</summary>
        public MajorRiver River { get; }

        /// <summary>True when a battle across this link gets the crossing modifier.</summary>
        public bool IsRiverCrossing => River != MajorRiver.None;

        /// <summary>Base travel time of the link in days (<see cref="TravelTimes"/>).</summary>
        public Fx TravelDays { get; }
    }

    /// <summary>
    /// Base travel times of county links (05 §14.5: a land step takes 6–10 days by terrain, roads −10 %; a sea crossing
    /// 15–40 days). Defaults are the spec values; the war layer may pass its own balance table.
    /// </summary>
    public sealed class TravelTimes
    {
        /// <summary>Spec defaults: open 6, broken 8, rough 10 days; road ×0.9; strait 15, short sea 25, open sea 40 days.</summary>
        public static readonly TravelTimes Default = new TravelTimes();

        /// <summary>Days of a land step over open country.</summary>
        public Fx LandOpen { get; set; } = Fx.FromInt(6);

        /// <summary>Days of a land step over broken country.</summary>
        public Fx LandBroken { get; set; } = Fx.FromInt(8);

        /// <summary>Days of a land step over rough country.</summary>
        public Fx LandRough { get; set; } = Fx.FromInt(10);

        /// <summary>Multiplier of a land step along a road (−10 %).</summary>
        public Fx RoadFactor { get; set; } = Fx.FromRatio(9, 10);

        /// <summary>Days of a strait crossing.</summary>
        public Fx SeaStrait { get; set; } = Fx.FromInt(15);

        /// <summary>Days of a short-sea crossing.</summary>
        public Fx SeaShort { get; set; } = Fx.FromInt(25);

        /// <summary>Days of an open-sea crossing.</summary>
        public Fx SeaOpen { get; set; } = Fx.FromInt(40);

        /// <summary>Base days of a land step of class <paramref name="cost"/>, with or without a road.</summary>
        public Fx Land(LandCost cost, bool road)
        {
            Fx days = cost == LandCost.Rough ? LandRough : cost == LandCost.Broken ? LandBroken : LandOpen;
            return road ? days * RoadFactor : days;
        }

        /// <summary>Base days of a sea crossing of type <paramref name="crossing"/>.</summary>
        public Fx Sea(SeaCrossing crossing) => crossing == SeaCrossing.OpenSea ? SeaOpen : crossing == SeaCrossing.ShortSea ? SeaShort : SeaStrait;
    }

    /// <summary>
    /// Immutable county adjacency graph for movement and war, loaded from <c>adjacency.yaml</c>. Static content: it is not
    /// part of <see cref="World.ComputeHash"/>; <see cref="Checksum"/> identifies it instead (content checksum).
    /// Neighbour arrays are sorted by <see cref="CountyId.Index"/>, then generation (07 §4.4: total order); storage is
    /// compressed rows indexed by county slot.
    /// </summary>
    public sealed class CountyGraph
    {
        /// <summary>Seed of the <see cref="Checksum"/> hash ("MKADJGR1" in ASCII).</summary>
        public const ulong ChecksumSeed = 0x4D4B41444A475231UL;

        private readonly int[] _start;
        private readonly CountyLink[] _links;

        private CountyGraph(int[] start, CountyLink[] links)
        {
            _start = start;
            _links = links;
            Checksum = ComputeChecksum();
        }

        /// <summary>A graph without counties (worlds built without adjacency content).</summary>
        public static CountyGraph Empty { get; } = new CountyGraph(new int[1], new CountyLink[0]);

        /// <summary>Number of county slots covered (slot count of the county table at build time).</summary>
        public int SlotCount => _start.Length - 1;

        /// <summary>Number of undirected links (each is stored twice).</summary>
        public int LinkCount => _links.Length / 2;

        /// <summary>Content checksum: xxHash64 of the canonical encoding of all links.</summary>
        public ulong Checksum { get; }

        /// <summary>
        /// Builds a graph from directed link halves. Every half must have a reverse half with the same kind and
        /// attributes; counties must be live slots below <paramref name="slotCount"/>; no self-loops or duplicate pairs.
        /// </summary>
        /// <exception cref="ArgumentException">The halves do not form a symmetric simple graph.</exception>
        public static CountyGraph Create(int slotCount, IReadOnlyList<(CountyId From, CountyLink Link)> halves)
        {
            if (halves is null)
            {
                throw new ArgumentNullException(nameof(halves));
            }

            if (slotCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(slotCount));
            }

            var start = new int[slotCount + 1];
            var froms = new CountyId[slotCount];
            for (int i = 0; i < halves.Count; i++)
            {
                CountyId from = halves[i].From;
                CountyId to = halves[i].Link.To;
                if (from.IsNone || to.IsNone || from.Index >= slotCount || to.Index >= slotCount)
                {
                    throw new ArgumentException("link " + from + " → " + to + " refers to a county outside the table");
                }

                if (from.Index == to.Index)
                {
                    throw new ArgumentException("self-loop at county " + from);
                }

                if (!froms[from.Index].IsNone && !froms[from.Index].Equals(from))
                {
                    throw new ArgumentException("county slot " + from.Index + " appears with two generations");
                }

                froms[from.Index] = from;
                start[from.Index + 1]++;
            }

            for (int i = 0; i < slotCount; i++)
            {
                start[i + 1] += start[i];
            }

            var links = new CountyLink[halves.Count];
            var fill = new int[slotCount];
            for (int i = 0; i < halves.Count; i++)
            {
                int slot = halves[i].From.Index;
                links[start[slot] + fill[slot]] = halves[i].Link;
                fill[slot]++;
            }

            var byNeighbour = new NeighbourOrder();
            for (int s = 0; s < slotCount; s++)
            {
                int count = start[s + 1] - start[s];
                if (count > 1)
                {
                    Array.Sort(links, start[s], count, byNeighbour);
                }

                for (int k = start[s] + 1; k < start[s + 1]; k++)
                {
                    if (links[k].To.Index == links[k - 1].To.Index)
                    {
                        throw new ArgumentException("county slot " + s + " links to " + links[k].To + " twice");
                    }
                }
            }

            var graph = new CountyGraph(start, links);
            for (int s = 0; s < slotCount; s++)
            {
                for (int k = start[s]; k < start[s + 1]; k++)
                {
                    CountyLink l = links[k];
                    if (!graph.TryGetLink(l.To, froms[s], out CountyLink back) || !SameAttributes(l, back))
                    {
                        throw new ArgumentException("link " + froms[s] + " → " + l.To + " has no matching reverse link");
                    }
                }
            }

            return graph;
        }

        /// <summary>Neighbours of <paramref name="county"/>, sorted by county index (empty for an unknown slot).</summary>
        public ReadOnlySpan<CountyLink> Neighbours(CountyId county)
        {
            if (county.IsNone || county.Index >= SlotCount)
            {
                return ReadOnlySpan<CountyLink>.Empty;
            }

            int s = _start[county.Index];
            return new ReadOnlySpan<CountyLink>(_links, s, _start[county.Index + 1] - s);
        }

        /// <summary>Finds the link <paramref name="from"/> → <paramref name="to"/> (binary search).</summary>
        public bool TryGetLink(CountyId from, CountyId to, out CountyLink link)
        {
            ReadOnlySpan<CountyLink> row = Neighbours(from);
            int lo = 0;
            int hi = row.Length - 1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                CountyId at = row[mid].To;
                int c = at.Index != to.Index ? at.Index.CompareTo(to.Index) : at.Generation.CompareTo(to.Generation);
                if (c == 0)
                {
                    link = row[mid];
                    return true;
                }

                if (c < 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            link = default;
            return false;
        }

        /// <summary>True when the two counties share a land border.</summary>
        public bool AreLandNeighbours(CountyId a, CountyId b) => TryGetLink(a, b, out CountyLink l) && l.Kind == LinkKind.Land;

        /// <summary>True when the two counties are linked by land or sea.</summary>
        public bool AreLinked(CountyId a, CountyId b) => TryGetLink(a, b, out _);

        private static bool SameAttributes(in CountyLink a, in CountyLink b)
            => a.Kind == b.Kind && a.Cost == b.Cost && a.Crossing == b.Crossing && a.Road == b.Road && a.River == b.River && a.TravelDays == b.TravelDays;

        private ulong ComputeChecksum()
        {
            var hash = new XxHash64(ChecksumSeed);
            hash.Append(SlotCount);
            hash.Append(_links.Length);
            for (int s = 0; s < SlotCount; s++)
            {
                hash.Append(_start[s + 1] - _start[s]);
                for (int k = _start[s]; k < _start[s + 1]; k++)
                {
                    CountyLink l = _links[k];
                    hash.Append(l.To.Packed);
                    hash.Append((byte)l.Kind);
                    hash.Append((byte)l.Cost);
                    hash.Append((byte)l.Crossing);
                    hash.Append(l.Road);
                    hash.Append((byte)l.River);
                    hash.Append(l.TravelDays);
                }
            }

            return hash.Finish();
        }

        private sealed class NeighbourOrder : IComparer<CountyLink>
        {
            public int Compare(CountyLink x, CountyLink y)
            {
                int c = x.To.Index.CompareTo(y.To.Index);
                return c != 0 ? c : x.To.Generation.CompareTo(y.To.Generation);
            }
        }
    }
}
