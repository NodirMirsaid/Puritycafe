using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// Who is who on the map (the owner's request of the map: allies, enemies, our men, whose war it is, the fog of war):
    /// the relation of every county's realm to the player, the fog of every county with the memory of what our side has
    /// seen, the war zones of every war (ours or others'), the realms list. Read-only and outside the hash; the fog memory is
    /// updated on every simulated day (<see cref="TickOne"/>), so a replayed save rebuilds the same memory.
    /// </summary>
    public sealed partial class Session
    {
        private const byte RelNeutral = 0;
        private const byte RelMine = 1;
        private const byte RelAlly = 2;
        private const byte RelEnemy = 3;

        private const byte ZoneOthers = 1;
        private const byte ZoneMine = 2;

        private static readonly string[] RelNames = { "neutral", "mine", "ally", "enemy" };

        // Relation of each county's top realm, by county slot (refreshed with the fog).
        private byte[] _countyRel = Array.Empty<byte>();

        // Relation by top liege (packed id), valid for one refresh.
        private readonly Dictionary<ulong, byte> _relByTop = new Dictionary<ulong, byte>();

        // Counties our side has seen this game (once «known»), by slot; the day-by-day memory of the fog.
        private bool[] _fogMemory = Array.Empty<bool>();

        // Capitals of the realms we have contact with (neighbours, enemies), by slot: heard of.
        private bool[] _contactCapital = Array.Empty<bool>();

        // War zone of each county slot: 0, ZoneOthers, ZoneMine.
        private byte[] _warZone = Array.Empty<byte>();

        // Front counties (slots) by war (packed id); lists are kept for reuse.
        private readonly Dictionary<ulong, List<int>> _front = new Dictionary<ulong, List<int>>();

        private readonly HashSet<ulong> _realmSeen = new HashSet<ulong>();

        /// <summary>Counties our side has seen this game (the fog memory), by county slot; a copy for tests.</summary>
        internal bool[] FogMemory() => (bool[])_fogMemory.Clone();

        private byte RelOfTop(CharacterId top)
        {
            if (top.IsNone || !World.Characters.Contains(top))
            {
                return RelNeutral;
            }

            if (_relByTop.TryGetValue(top.Packed, out byte r))
            {
                return r;
            }

            string rel = Relation(top);
            r = rel == "mine" ? RelMine : rel == "ally" ? RelAlly : rel == "enemy" ? RelEnemy : RelNeutral;
            _relByTop[top.Packed] = r;
            return r;
        }

        /// <summary>Relation of every county's top realm to the player (into <see cref="_countyRel"/>).</summary>
        private void ComputeCountyRel()
        {
            World w = World;
            int n = w.Counties.SlotCount;
            if (_countyRel.Length != n)
            {
                _countyRel = new byte[n];
            }

            Array.Clear(_countyRel, 0, n);
            _relByTop.Clear();
            foreach (CountyId c in w.Counties)
            {
                CharacterId holder = WarQueries.CountyHolder(w, c);
                if (!holder.IsNone && w.Characters.Contains(holder))
                {
                    _countyRel[c.Index] = RelOfTop(WarQueries.TopLiege(w, holder));
                }
            }
        }

        private byte CountyRel(int slot) => slot >= 0 && slot < _countyRel.Length ? _countyRel[slot] : RelNeutral;

        /// <summary>The day's fog into the memory: every county known today (≤ 1 land step from our side) is remembered.</summary>
        private void UpdateFogMemory()
        {
            if (!World.Characters.Contains(Player))
            {
                return;
            }

            ComputeFog();
            int n = _fogHops.Length;
            if (_fogMemory.Length < n)
            {
                Array.Resize(ref _fogMemory, n);
            }

            for (int i = 0; i < n; i++)
            {
                if (_fogHops[i] >= 0 && _fogHops[i] <= 1)
                {
                    _fogMemory[i] = true;
                }
            }
        }

        /// <summary>Capitals of the realms in contact with us: a county ≤ 1 land step from our side, or at war with us.</summary>
        private void ComputeContactCapitals()
        {
            World w = World;
            int n = w.Counties.SlotCount;
            if (_contactCapital.Length != n)
            {
                _contactCapital = new bool[n];
            }

            Array.Clear(_contactCapital, 0, n);
            _realmSeen.Clear();
            foreach (CountyId c in w.Counties)
            {
                int hops = FogHops(c);
                if ((hops < 0 || hops > 1) && CountyRel(c.Index) != RelEnemy)
                {
                    continue;
                }

                CharacterId holder = WarQueries.CountyHolder(w, c);
                if (holder.IsNone || !w.Characters.Contains(holder))
                {
                    continue;
                }

                CharacterId top = WarQueries.TopLiege(w, holder);
                if (_realmSeen.Add(top.Packed))
                {
                    CountyId cap = WarQueries.Capital(w, top);
                    if (w.Counties.Contains(cap) && cap.Index < n)
                    {
                        _contactCapital[cap.Index] = true;
                    }
                }
            }
        }

        /// <summary>
        /// Fog of a county: <c>known</c> (our or an ally's land, ≤ 1 land step from it or from our or allied men),
        /// <c>heard</c> (2–3 steps, a county seen before, the capital of a realm in contact with us), <c>unknown</c>.
        /// </summary>
        private string FogOf(CountyId c)
        {
            int hops = FogHops(c);
            if (hops >= 0 && hops <= 1)
            {
                return "known";
            }

            int s = c.Index;
            if ((hops >= 2 && hops <= 3) || (s >= 0 && s < _fogMemory.Length && _fogMemory[s]) || (s >= 0 && s < _contactCapital.Length && _contactCapital[s]))
            {
                return "heard";
            }

            return "unknown";
        }

        /// <summary>
        /// War zones (into <see cref="_warZone"/> and <see cref="_front"/>): a siege or an occupation of a war, a battle of
        /// it this month (running or within 30 days), an army of a side standing on ground its enemy holds; and the pillage
        /// of a raid (no war of its own: ours when it burns our or an ally's land).
        /// </summary>
        private void ComputeWarZones()
        {
            World w = World;
            int n = w.Counties.SlotCount;
            if (_warZone.Length != n)
            {
                _warZone = new byte[n];
            }

            Array.Clear(_warZone, 0, n);
            if (_front.Count > 64)
            {
                _front.Clear();
            }

            foreach (List<int> l in _front.Values)
            {
                l.Clear();
            }

            if (w.Wars.Wars.Count == 0 && w.Wars.Ext.Raids.Count == 0)
            {
                return;
            }

            foreach (CountyId c in w.Counties)
            {
                CountyWarRow cw = w.Wars.PeekCounty(c.Index);
                if (!cw.SiegeWar.IsNone && !cw.Besieger.IsNone)
                {
                    Zone(cw.SiegeWar, c);
                }

                if (!cw.OccupiedIn.IsNone && !cw.Occupier.IsNone && cw.OccupiedIn != cw.SiegeWar)
                {
                    Zone(cw.OccupiedIn, c);
                }
            }

            MK.Sim.War.AttackState s = w.Wars.Ext.Attack;
            for (int i = 0; i < s.Battles.Count; i++)
            {
                Zone(s.Battles[i].War, s.Battles[i].County);
            }

            IReadOnlyList<BattleReport> log = w.Wars.Log.Battles;
            for (int i = log.Count - 1; i >= 0 && i >= log.Count - 64; i--)
            {
                BattleReport r = log[i];
                if (r.Date <= w.Date && w.Date.Days - r.Date.Days <= 30)
                {
                    Zone(r.War, r.County);
                }
            }

            if (w.Wars.Wars.Count > 0)
            {
                foreach (ArmyId id in w.Armies)
                {
                    ArmyRow a = w.Armies.Get(id);
                    if (!w.Counties.Contains(a.Location) || !w.Characters.Contains(a.Owner))
                    {
                        continue;
                    }

                    foreach (WarId war in w.Wars.Wars)
                    {
                        WarSide side = WarQueries.SideOf(w, war, a.Owner);
                        if (side != WarSide.None && WarQueries.ControllerSide(w, war, a.Location) == WarQueries.Opposite(side))
                        {
                            Zone(war, a.Location);
                        }
                    }
                }
            }

            foreach (MK.Sim.War.RaidRow r in w.Wars.Ext.Raids)
            {
                if ((r.Phase == MK.Sim.War.RaidPhase.Pillaging || r.Phase == MK.Sim.War.RaidPhase.Packing) && w.Counties.Contains(r.Target))
                {
                    byte rel = CountyRel(r.Target.Index);
                    byte v = rel == RelMine || rel == RelAlly ? ZoneMine : ZoneOthers;
                    if (_warZone[r.Target.Index] < v)
                    {
                        _warZone[r.Target.Index] = v;
                    }
                }
            }
        }

        private void Zone(WarId war, CountyId c)
        {
            World w = World;
            if (war.IsNone || !w.Wars.Wars.Contains(war) || !w.Counties.Contains(c) || c.Index >= _warZone.Length)
            {
                return;
            }

            byte v = WarQueries.SideOf(w, war, Player) != WarSide.None ? ZoneMine : ZoneOthers;
            if (_warZone[c.Index] < v)
            {
                _warZone[c.Index] = v;
            }

            if (!_front.TryGetValue(war.Packed, out List<int>? list))
            {
                list = new List<int>(4);
                _front[war.Packed] = list;
            }

            if (!list.Contains(c.Index))
            {
                list.Add(c.Index);
            }
        }

        private static string? ZoneName(byte z) => z == ZoneMine ? "mine" : z == ZoneOthers ? "others" : null;

        /// <summary>The war an army fights in: <c>mine</c> (a war the player fights), <c>others</c>, null when at peace.</summary>
        internal string? ArmyWar(in ArmyRow a)
        {
            World w = World;
            if (w.Wars.Wars.Count == 0 || a.Owner.IsNone || !w.Characters.Contains(a.Owner))
            {
                return null;
            }

            string? r = null;
            foreach (WarId war in w.Wars.Wars)
            {
                if (WarQueries.SideOf(w, war, a.Owner) == WarSide.None)
                {
                    continue;
                }

                if (WarQueries.SideOf(w, war, Player) != WarSide.None)
                {
                    return "mine";
                }

                r = "others";
            }

            return r;
        }

        /// <summary>A war's short title: «Мерсия — Великое войско» (the sides of the two leaders; no case forms are made).</summary>
        internal string WarTitle(in WarRow row)
        {
            // a war inside one realm (a vassal against his liege) is told by the leaders' names, not «Уэссекс — Уэссекс»
            string a = SideName(row.Attacker);
            string d = SideName(row.Defender);
            return a == d ? Name(row.Attacker) + " — " + Name(row.Defender) : a + " — " + d;
        }

        /// <summary>Top of the realm whose ruler leads the Great Army (its host formed), none otherwise.</summary>
        internal CharacterId HostTop()
        {
            World w = World;
            MK.Sim.War.AttackState s = w.Wars.Ext.Attack;
            if (!s.Host.Formed || !w.Armies.Contains(s.Host.Army))
            {
                return CharacterId.None;
            }

            CharacterId owner = w.Armies.Get(s.Host.Army).Owner;
            return w.Characters.Contains(owner) ? WarQueries.TopLiege(w, owner) : CharacterId.None;
        }

        /// <summary>The name of a war side: «Великое войско» for the realm of its leader, else the realm's name.</summary>
        internal string SideName(CharacterId who)
        {
            if (!who.IsNone && World.Characters.Contains(who))
            {
                CharacterId host = HostTop();
                if (!host.IsNone && WarQueries.TopLiege(World, who) == host)
                {
                    return "Великое войско";
                }
            }

            return RealmName(who);
        }

        /// <summary>The realms of the war's side (distinct keys, in participant order).</summary>
        private void WriteSideRealms(JsonOut o, string key, WarId war, WarSide side)
        {
            World w = World;
            o.Key(key).Arr();
            _realmSeen.Clear();
            List<WarParticipant> parts = w.Wars.Participants;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].War != war || parts[i].Side != side || !w.Characters.Contains(parts[i].Character))
                {
                    continue;
                }

                CharacterId top = WarQueries.TopLiege(w, parts[i].Character);
                if (_realmSeen.Add(top.Packed))
                {
                    o.Str(RealmKey(top));
                }
            }

            o.End();
        }

        private void WriteFront(JsonOut o, WarId war)
        {
            o.Key("front").Arr();
            if (_front.TryGetValue(war.Packed, out List<int>? list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    o.Str(CountyKey(World.Counties.IdAt(list[i])));
                }
            }

            o.End();
        }

        /// <summary>
        /// <c>realms</c>: every realm holding a county on the map — key, name, relation to the player, its wars, its capital;
        /// <c>threat</c> marks the realm of the Great Army while it is not at war with us.
        /// </summary>
        private void WriteRealms(JsonOut o)
        {
            World w = World;
            CharacterId hostTop = HostTop();

            var tops = new List<CharacterId>();
            _realmSeen.Clear();
            foreach (CountyId c in w.Counties)
            {
                CharacterId holder = WarQueries.CountyHolder(w, c);
                if (holder.IsNone || !w.Characters.Contains(holder))
                {
                    continue;
                }

                CharacterId top = WarQueries.TopLiege(w, holder);
                if (_realmSeen.Add(top.Packed))
                {
                    tops.Add(top);
                }
            }

            o.Key("realms").Arr();
            foreach (CharacterId top in tops)
            {
                byte rel = RelOfTop(top);
                CountyId cap = WarQueries.Capital(w, top);
                o.Obj().Prop("key", RealmKey(top)).Prop("name", RealmName(top)).Prop("rel", RelNames[rel]);
                bool atWar = false;
                o.Key("wars").Arr();
                foreach (WarId war in w.Wars.Wars)
                {
                    if (WarQueries.SideOf(w, war, top) != WarSide.None)
                    {
                        atWar = true;
                        o.Str(H(war.Packed));
                    }
                }

                o.End();
                o.Prop("atWar", atWar).Prop("capital", w.Counties.Contains(cap) ? CountyKey(cap) : null);
                if (top == hostTop && rel != RelEnemy)
                {
                    o.Prop("threat", true);
                }

                o.End();
            }

            o.End();
        }
    }
}
