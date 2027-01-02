using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Map;

namespace MK.Sim.War
{
    /// <summary>
    /// Shortest marches over the county graph (05 §14.5): Dijkstra by travel days of <see cref="WarRules.Travel"/>.
    /// Deterministic: the next node is the unvisited one with the least distance, ties by the lower county index; a
    /// neighbour is relaxed only on a strictly shorter distance, so equal paths keep the one found first (neighbours are
    /// sorted by county index). Scratch arrays are reused: no allocation after the first runs.
    /// </summary>
    public sealed class Pathfinder
    {
        private Fx[] _dist = Array.Empty<Fx>();
        private int[] _prev = Array.Empty<int>();
        private bool[] _done = Array.Empty<bool>();
        private CountyGraph? _graph;
        private int _from = -1;

        /// <summary>Travel days of a link with the given travel times (05 §14.5).</summary>
        public static Fx LinkDays(TravelTimes travel, in CountyLink link)
        {
            if (travel is null)
            {
                throw new ArgumentNullException(nameof(travel));
            }

            return link.Kind == LinkKind.Sea ? travel.Sea(link.Crossing) : travel.Land(link.Cost, link.Road);
        }

        /// <summary>Computes distances from <paramref name="from"/> to every county.</summary>
        public void Run(CountyGraph graph, TravelTimes travel, CountyId from)
        {
            _graph = graph ?? throw new ArgumentNullException(nameof(graph));
            int n = graph.SlotCount;
            if (_dist.Length < n)
            {
                _dist = new Fx[n];
                _prev = new int[n];
                _done = new bool[n];
            }

            for (int i = 0; i < n; i++)
            {
                _dist[i] = Fx.MaxValue;
                _prev[i] = -1;
                _done[i] = false;
            }

            _from = from.Index;
            if (from.Index < 0 || from.Index >= n)
            {
                return;
            }

            _dist[from.Index] = Fx.Zero;
            while (true)
            {
                int u = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!_done[i] && _dist[i] != Fx.MaxValue && (u < 0 || _dist[i] < _dist[u]))
                    {
                        u = i;
                    }
                }

                if (u < 0)
                {
                    break;
                }

                _done[u] = true;
                ReadOnlySpan<CountyLink> links = NeighboursOf(graph, u);
                for (int k = 0; k < links.Length; k++)
                {
                    int v = links[k].To.Index;
                    if (v < 0 || v >= n || _done[v])
                    {
                        continue;
                    }

                    Fx d = _dist[u] + LinkDays(travel, links[k]);
                    if (d < _dist[v])
                    {
                        _dist[v] = d;
                        _prev[v] = u;
                    }
                }
            }
        }

        /// <summary>Distance in days to <paramref name="to"/> from the last <see cref="Run"/> origin; <see cref="Fx.MaxValue"/> when unreachable.</summary>
        public Fx Distance(CountyId to) => to.Index >= 0 && to.Index < _dist.Length && _graph != null && to.Index < _graph.SlotCount ? _dist[to.Index] : Fx.MaxValue;

        /// <summary>True when <paramref name="to"/> is reachable from the last origin.</summary>
        public bool Reachable(CountyId to) => Distance(to) != Fx.MaxValue;

        /// <summary>
        /// Slot index of the first step from the last origin towards <paramref name="to"/>; −1 when unreachable or when
        /// <paramref name="to"/> is the origin.
        /// </summary>
        public int FirstStep(CountyId to)
        {
            if (!Reachable(to) || to.Index == _from)
            {
                return -1;
            }

            int cur = to.Index;
            int guard = _dist.Length;
            while (_prev[cur] != _from && _prev[cur] >= 0 && guard-- > 0)
            {
                cur = _prev[cur];
            }

            return _prev[cur] == _from ? cur : -1;
        }

        // Neighbours by slot: the graph is keyed by CountyId but only the index matters for the CSR rows.
        private static ReadOnlySpan<CountyLink> NeighboursOf(CountyGraph graph, int slot) => graph.Neighbours(new CountyId(slot, 1));
    }
}
