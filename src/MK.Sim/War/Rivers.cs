using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Rivers of the raids (16 §2.2.3): navigable reaches (<see cref="AttackRules.Reaches"/>), mouths and bridges, and
    /// river blocks («перекрыть реку», command 39). Content ids are resolved through <see cref="CountyRow.ContentKey"/>.
    /// </summary>
    public static class Rivers
    {
        /// <summary>The county with the content id <paramref name="id"/> (<c>cty.*</c>); none when absent.</summary>
        public static CountyId Resolve(World world, string id)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ulong key = Fnv1a64.Hash(id);
            foreach (CountyId c in world.Counties)
            {
                if (world.Counties.Get(c).ContentKey == key)
                {
                    return c;
                }
            }

            return CountyId.None;
        }

        /// <summary>True when an army of the side holds a river block at its county.</summary>
        public static bool IsBlockingSide(World world, BattleSide side)
        {
            if (world is null || side is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(side));
            }

            List<RiverBlockRow> blocks = world.Wars.Ext.Attack.Blocks;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (side.Armies.Contains(blocks[i].Army))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the county is blocked by an army standing there (or permanently, by a bridge and a strong burh).</summary>
        public static bool IsBlocked(World world, WarRules rules, CountyId county, CharacterId against)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            List<RiverBlockRow> blocks = world.Wars.Ext.Attack.Blocks;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (blocks[i].County == county && world.Armies.Contains(blocks[i].Army))
                {
                    CharacterId owner = world.Armies.Get(blocks[i].Army).Owner;
                    if (against.IsNone || !WarQueries.InRealmOf(world, against, WarQueries.TopLiege(world, owner)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    public sealed partial class WarExt
    {
        private ulong _riverGraph;
        private readonly List<(CountyId A, CountyId B)> _reaches = new List<(CountyId A, CountyId B)>();
        private readonly List<CountyId> _mouths = new List<CountyId>();
        private readonly List<CountyId> _bridges = new List<CountyId>();
        private readonly List<CountyId> _bfs = new List<CountyId>();

        private void EnsureRivers(World world)
        {
            ulong check = world.Adjacency == null ? 1UL : world.Adjacency.Checksum + (ulong)world.Counties.Count;
            if (_riverGraph == check)
            {
                return;
            }

            _riverGraph = check;
            _reaches.Clear();
            _mouths.Clear();
            _bridges.Clear();
            AttackRules ar = _rules.Attacks;
            for (int i = 0; i < ar.Reaches.Count; i++)
            {
                CountyId a = Rivers.Resolve(world, ar.Reaches[i].A);
                CountyId b = Rivers.Resolve(world, ar.Reaches[i].B);
                if (!a.IsNone && !b.IsNone)
                {
                    _reaches.Add((a, b));
                }
            }

            for (int i = 0; i < ar.Mouths.Count; i++)
            {
                CountyId c = Rivers.Resolve(world, ar.Mouths[i]);
                if (!c.IsNone)
                {
                    _mouths.Add(c);
                }
            }

            for (int i = 0; i < ar.Bridges.Count; i++)
            {
                CountyId c = Rivers.Resolve(world, ar.Bridges[i]);
                if (!c.IsNone)
                {
                    _bridges.Add(c);
                }
            }
        }

        /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are joined by a navigable reach.</summary>
        public bool IsReach(World world, CountyId a, CountyId b)
        {
            EnsureRivers(world);
            for (int i = 0; i < _reaches.Count; i++)
            {
                if ((_reaches[i].A == a && _reaches[i].B == b) || (_reaches[i].A == b && _reaches[i].B == a))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the county lies on a navigable reach.</summary>
        public bool OnRiver(World world, CountyId c)
        {
            EnsureRivers(world);
            for (int i = 0; i < _reaches.Count; i++)
            {
                if (_reaches[i].A == c || _reaches[i].B == c)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the county is a river mouth (open water: ships can always leave from there).</summary>
        public bool IsMouth(World world, CountyId c)
        {
            EnsureRivers(world);
            return _mouths.Contains(c);
        }

        /// <summary>True when the county has a bridge across its river.</summary>
        public bool HasBridge(World world, CountyId c)
        {
            EnsureRivers(world);
            return _bridges.Contains(c);
        }

        /// <summary>
        /// True when ships lying at <paramref name="from"/> can still reach a mouth along unblocked reaches (a block at
        /// <paramref name="from"/> itself cuts them off).
        /// </summary>
        public bool ShipsFree(World world, CountyId from, CharacterId raider)
        {
            EnsureRivers(world);
            if (from.IsNone || Blocked(world, from, raider))
            {
                return from.IsNone;
            }

            _bfs.Clear();
            _bfs.Add(from);
            for (int k = 0; k < _bfs.Count; k++)
            {
                CountyId c = _bfs[k];
                if (_mouths.Contains(c) || !OnRiver(world, c))
                {
                    return true;
                }

                for (int i = 0; i < _reaches.Count; i++)
                {
                    CountyId n = _reaches[i].A == c ? _reaches[i].B : _reaches[i].B == c ? _reaches[i].A : CountyId.None;
                    if (!n.IsNone && !_bfs.Contains(n) && !Blocked(world, n, raider))
                    {
                        _bfs.Add(n);
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// True when the county bars the river to <paramref name="raider"/>: an army's block, or a permanent block — a bridge
        /// with a burh of U ≥ <see cref="AttackRules.PermanentBlockU"/> held by another realm (16 §2.2.3).
        /// </summary>
        public bool Blocked(World world, CountyId c, CharacterId raider)
        {
            if (Rivers.IsBlocked(world, _rules, c, raider))
            {
                return true;
            }

            if (!HasBridge(world, c) || AttackQueries.FortU(world, _rules, c) < _rules.Attacks.PermanentBlockU)
            {
                return false;
            }

            CharacterId h = WarQueries.CountyHolder(world, c);
            return !h.IsNone && !WarQueries.InRealmOf(world, raider, WarQueries.TopLiege(world, h));
        }

        /// <summary>
        /// Checks a river block (command 39) by <paramref name="author"/> with <paramref name="army"/>: own army of at least
        /// <see cref="AttackRules.BlockMinMen"/> men standing in an own-realm county on a reach that has a bridge or a burh
        /// (U ≥ 2). Null when valid.
        /// </summary>
        public string? CheckBlock(World world, CharacterId author, ArmyId army, bool on)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Armies.Contains(army) || world.Armies.Get(army).Owner != author)
            {
                return "not an own army";
            }

            List<RiverBlockRow> blocks = world.Wars.Ext.Attack.Blocks;
            bool blocking = false;
            for (int i = 0; i < blocks.Count; i++)
            {
                blocking |= blocks[i].Army == army;
            }

            if (!on)
            {
                return blocking ? null : "the army does not block a river";
            }

            if (blocking)
            {
                return "the army already blocks the river";
            }

            ref ArmyRow a = ref world.Armies.Get(army);
            if (a.Men < _rules.Attacks.BlockMinMen)
            {
                return "too few men to block a river";
            }

            if (!a.NextCounty.IsNone || a.State == ArmyState.Mustering || a.State == ArmyState.Retreating)
            {
                return "the army is on the march";
            }

            if (!OnRiver(world, a.Location))
            {
                return "no navigable river here";
            }

            if (!HasBridge(world, a.Location) && AttackQueries.FortU(world, _rules, a.Location) < Fx.FromInt(2))
            {
                return "a block needs a bridge or a burh";
            }

            CharacterId h = WarQueries.CountyHolder(world, a.Location);
            if (h.IsNone || WarQueries.TopLiege(world, h) != WarQueries.TopLiege(world, author))
            {
                return "the county is not in the realm";
            }

            return null;
        }

        /// <summary>Sets or lifts a block that passed <see cref="CheckBlock"/>.</summary>
        public void SetBlock(World world, CharacterId author, ArmyId army, bool on)
        {
            List<RiverBlockRow> blocks = world.Wars.Ext.Attack.Blocks;
            if (!on)
            {
                for (int i = blocks.Count - 1; i >= 0; i--)
                {
                    if (blocks[i].Army == army)
                    {
                        blocks.RemoveAt(i);
                    }
                }

                return;
            }

            ref ArmyRow a = ref world.Armies.Get(army);
            blocks.Add(new RiverBlockRow(army, a.Location));
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.RiverBlocked, WarId.None, a.Location, author, CharacterId.None, Fx.FromInt(a.Men)));
        }

        // A block holds while its army stands in the county.
        private static void CleanBlocks(World world)
        {
            List<RiverBlockRow> blocks = world.Wars.Ext.Attack.Blocks;
            for (int i = blocks.Count - 1; i >= 0; i--)
            {
                RiverBlockRow b = blocks[i];
                if (!world.Armies.Contains(b.Army) || world.Armies.Get(b.Army).Location != b.County || !world.Armies.Get(b.Army).NextCounty.IsNone)
                {
                    blocks.RemoveAt(i);
                }
            }
        }
    }
}
