using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// The Great Army as a deck of cards and the schedule of its leaders (19 §4.6, <c>attacks.yaml great_host.leaders</c>).
    /// </summary>
    public sealed partial class WarExt
    {
        /// <summary>The second leader of the host army (870–871: Halfdan and Bagsecg, ASC 871); none for other armies.</summary>
        public CharacterId HostCoLeader(World world, ArmyId army)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            AttackState s = world.Wars.Ext.Attack;
            if (!HostActive(world) || !s.Host.Formed || s.Host.Army != army || army.IsNone)
            {
                return CharacterId.None;
            }

            HostLeaderStep? step = CurrentStep(world);
            if (step == null || string.IsNullOrEmpty(step.CoLeader))
            {
                return CharacterId.None;
            }

            CharacterId co = ByKey(world, step.CoLeader);
            return WarQueries.IsLiving(world, co) ? co : CharacterId.None;
        }

        // The leader the schedule names now: the first of the current step's leader and co-leader who is living, free, fit,
        // not a player and not gone; none — the rule by dynasty.
        private CharacterId ScheduledLeader(World world)
        {
            HostLeaderStep? step = CurrentStep(world);
            if (step == null)
            {
                return CharacterId.None;
            }

            for (int i = 0; i < 2; i++)
            {
                CharacterId id = ByKey(world, i == 0 ? step.Leader : step.CoLeader);
                if (!id.IsNone && WarQueries.IsLiving(world, id) && !IsPlayer(world, id) && world.Wars.PrisonerIndex(id) < 0
                    && WarQueries.IsFitForWar(world, id, 16) && !IsGone(world, id))
                {
                    return id;
                }
            }

            return CharacterId.None;
        }

        // A man the schedule has taken off the map (Ívarr to the north in 870, Halfdan to the Tyne in 875).
        private bool IsGone(World world, CharacterId id) => IsGoneFromHost(world, Atk, id);

        /// <summary>
        /// True when the schedule of the Great Army (19 §4.6) has taken <paramref name="id"/> off the map by today (Ívarr in
        /// 870, Halfdan in 875): he commands no army and serves in none.
        /// </summary>
        public static bool IsGoneFromHost(World world, AttackRules atk, CharacterId id)
        {
            if (world is null || atk is null || atk.HostLeaders.Count == 0 || id.IsNone || !world.Characters.Contains(id))
            {
                return false;
            }

            ulong key = world.Characters.Get(id).ContentKey;
            for (int i = 0; i < atk.HostLeaders.Count; i++)
            {
                HostLeaderStep st = atk.HostLeaders[i];
                if (st.From > world.Date)
                {
                    break;
                }

                for (int g = 0; g < st.Gone.Count; g++)
                {
                    if (GoneHash(st.Gone[g]) == key)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static readonly Dictionary<string, ulong> GoneHashes = new Dictionary<string, ulong>(StringComparer.Ordinal);

        private static ulong GoneHash(string key)
        {
            lock (GoneHashes)
            {
                if (!GoneHashes.TryGetValue(key, out ulong h))
                {
                    h = Fnv1a64.Hash(key);
                    GoneHashes[key] = h;
                }

                return h;
            }
        }

        // The host passes to a new leader whole (19 §4.6): its army, the forage parties, and the war of its campaign.
        private void TransferHost(World world, CharacterId from, CharacterId to)
        {
            AttackState s = world.Wars.Ext.Attack;
            if (world.Armies.Contains(s.Host.Army))
            {
                ref ArmyRow a = ref world.Armies.Get(s.Host.Army);
                a.Owner = to;
                if (a.Commander == from || !WarQueries.IsFitForWar(world, a.Commander, 0))
                {
                    a.Commander = WarQueries.IsFitForWar(world, to, 0) ? to : CharacterId.None;
                }

                for (int i = 0; i < 3; i++)
                {
                    if (a.GetNoble(i) == to)
                    {
                        a.SetNoble(i, CharacterId.None);
                    }
                }
            }

            List<RaidRow> raids = world.Wars.Ext.Raids;
            for (int i = 0; i < raids.Count; i++)
            {
                if (raids[i].Raider == from && raids[i].Forage)
                {
                    RaidRow r = raids[i];
                    r.Raider = to;
                    raids[i] = r;
                    if (world.Armies.Contains(r.Army))
                    {
                        world.Armies.Get(r.Army).Owner = to;
                    }
                }
            }

            if (!s.Host.War.IsNone && world.Wars.Wars.Contains(s.Host.War))
            {
                ref WarRow w = ref world.Wars.Wars.Get(s.Host.War);
                if (w.Attacker == from)
                {
                    w.Attacker = to;
                }

                List<WarParticipant> parts = world.Wars.Participants;
                for (int i = 0; i < parts.Count; i++)
                {
                    if (parts[i].War == s.Host.War && parts[i].Character == from)
                    {
                        parts[i] = new WarParticipant(parts[i].War, to, parts[i].Side);
                    }
                }
            }

            s.Host.Leader = to;
        }

        private void AddHostCards(World world, ArmyId army, List<HostCardDef> cards) => AddHostCards(world, army, cards, Fx.One);

        // share: the part of the men of every card that comes (23 §6.3 п. 2: a host back from a rout).
        private void AddHostCards(World world, ArmyId army, List<HostCardDef> cards, Fx share)
        {
            UnitCatalog cat = _rules.Catalog;
            for (int i = 0; i < cards.Count; i++)
            {
                HostCardDef c = cards[i];
                int kind = cat.IndexOf(c.Kind);
                if (kind < 0)
                {
                    continue;
                }

                CharacterId lead = ByKey(world, c.Leader);
                for (int n = 0; n < c.Count; n++)
                {
                    ArmyUnits.Add(world, _rules, army, kind, cat.Kinds[kind].Class, share == Fx.One ? c.Men : (share * c.Men).FloorToInt(), CountyId.None, WarQueries.IsLiving(world, lead) ? lead : CharacterId.None, world.Date, UnitFlags.None);
                }
            }
        }

        /// <summary>
        /// Applies the steps of the schedule of leaders whose day has come (19 §4.6): the men who go leave the map, the host
        /// passes to the step's leader, its nobles are the step's jarls (by slot, living and fit), the step's cards join it.
        /// Runs daily; a step waits while the host is not formed.
        /// </summary>
        public void HostSchedule(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            AttackState s = world.Wars.Ext.Attack;
            if (!HostActive(world) || Atk.HostLeaders.Count == 0)
            {
                return;
            }

            while (s.Host.Step < Atk.HostLeaders.Count && Atk.HostLeaders[s.Host.Step].From <= world.Date)
            {
                HostLeaderStep step = Atk.HostLeaders[s.Host.Step];
                for (int g = 0; g < step.Gone.Count; g++)
                {
                    CharacterId id = ByKey(world, step.Gone[g]);
                    if (world.Characters.Contains(id))
                    {
                        CountyId was = world.Characters.Get(id).Location;
                        world.Characters.Get(id).Location = CountyId.None;
                        RemoveOwnRetinue(world, id);
                        RemoveFromArmies(world, id);
                        world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.HostLeaderLeft, s.Host.War, was, id, CharacterId.None, Fx.FromInt(s.Host.Step)));
                    }
                }

                if (!s.Host.Formed || !world.Armies.Contains(s.Host.Army))
                {
                    s.Host.Step++;
                    continue;
                }

                CharacterId leader = FindHostLeader(world);
                if (!leader.IsNone && leader != s.Host.Leader && !s.Host.Leader.IsNone)
                {
                    TransferHost(world, s.Host.Leader, leader);
                }

                ArmyId army = s.Host.Army;
                if (step.Nobles.Count > 0)
                {
                    ref ArmyRow a = ref world.Armies.Get(army);
                    int slots = Mobilization.NobleSlots(world, _rules.Catalog, a.Owner, army);
                    for (int i = 0; i < 3; i++)
                    {
                        a.SetNoble(i, CharacterId.None);
                    }

                    int n = 0;
                    for (int i = 0; i < step.Nobles.Count && n < slots; i++)
                    {
                        CharacterId id = ByKey(world, step.Nobles[i]);
                        if (WarQueries.IsLiving(world, id) && WarQueries.IsFitForWar(world, id, 16) && id != a.Commander && !IsGone(world, id) && !Mobilization.IsNoble(world, id))
                        {
                            a.SetNoble(n++, id);
                        }
                    }
                }

                // 23 §6.3 п. 3: the cards of a step (the summer army of 871) come once a game — not again when the host is
                // formed anew and the schedule is replayed, nor after a change of leader.
                if (step.Cards.Count > 0 && _rules.Catalog.Enabled && (!Atk.HostCardsOnce || s.Host.Step >= s.Host.CardStep))
                {
                    AddHostCards(world, army, step.Cards);
                    s.Host.CardStep = Math.Max(s.Host.CardStep, s.Host.Step + 1);
                }

                Mobilization.PlacePeople(world, army);
                s.Host.Step++;
            }
        }

        // 19 §4.6, §15.4: his own following leaves with him (Ivar 870: Annals of Ulster, Dumbarton — his men do not fight
        // at Reading or Ashdown in his stead). The «ближняя дружина» cards he led leave the armies; the counters follow.
        private void RemoveOwnRetinue(World world, CharacterId id)
        {
            if (!_rules.Catalog.Enabled)
            {
                return;
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            List<ArmyId>? touched = null;
            for (int i = u.Count - 1; i >= 0; i--)
            {
                UnitKindDef? d = _rules.Catalog.Kind(u[i].Kind);
                if (u[i].Leader == id && d != null && d.Id == "u.retinue")
                {
                    (touched ??= new List<ArmyId>()).Add(u[i].Army);
                    u.RemoveAt(i);
                }
            }

            if (touched == null)
            {
                return;
            }

            foreach (ArmyId a in touched)
            {
                if (world.Armies.Contains(a))
                {
                    ArmyUnits.Recount(world, a);
                }
            }
        }

        // A man who leaves the map leaves every army (as commander, noble or leader of a card).
        private static void RemoveFromArmies(World world, CharacterId id)
        {
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow r = ref world.Armies.Get(a);
                if (r.Commander == id)
                {
                    r.Commander = CharacterId.None;
                }

                for (int i = 0; i < 3; i++)
                {
                    if (r.GetNoble(i) == id)
                    {
                        r.SetNoble(i, CharacterId.None);
                    }
                }
            }

            List<ArmyUnitRow> u = world.Wars.Units;
            for (int i = 0; i < u.Count; i++)
            {
                if (u[i].Leader == id)
                {
                    ArmyUnitRow r = u[i];
                    r.Leader = CharacterId.None;
                    u[i] = r;
                }
            }
        }

        // 19 §4.6 «окно цели»: the realm of the spared title before its day, unless it made war on the host itself.
        private bool Spared(World world, CharacterId leader, CharacterId realm)
        {
            if (string.IsNullOrEmpty(Atk.HostSpareRealm) || world.Date >= Atk.HostSpareUntil)
            {
                return false;
            }

            if (!IsSpareRealm(world, realm))
            {
                return false;
            }

            foreach (WarId w in world.Wars.Wars)
            {
                ref WarRow r = ref world.Wars.Wars.Get(w);
                if (r.Attacker == realm && r.Defender == leader)
                {
                    return false;
                }
            }

            return true;
        }

        // 19 §4.6 «окно цели» for raids: in the Chronicle the men of the host's house do not raid the spared realm before its
        // day (ASC: the host first comes into Wessex at Reading, late in 870) — a county held under it is no raid target.
        private bool HostSpares(World world, CharacterId raider, CharacterId holder)
            => world.Wars.ChronicleMode && HostActive(world) && IsHostHouse(world, raider) && Spared(world, raider, WarQueries.TopLiege(world, holder));

        // The same window for the kin of the spared realm (19 §4.6, 20 §5.4): in the Chronicle an alliance does not draw Wessex into a
        // war with the host before its day. The one call the sources record — Burgred's, to Nottingham in 868 (ASC 868 [A]) — comes
        // as its own Весть (ev.h_burgred_call_868).
        private bool HostCallWaits(World world, CharacterId partner, CharacterId enemy)
            => world.Wars.ChronicleMode && HostActive(world) && IsHostHouse(world, enemy) && Spared(world, enemy, partner);

        // The realm of the spared title (Wessex: the holder of kgd.wessex, at the top of its realm).
        private bool IsSpareRealm(World world, CharacterId realm)
        {
            if (string.IsNullOrEmpty(Atk.HostSpareRealm))
            {
                return false;
            }

            ulong key = KeyHash(Atk.HostSpareRealm);
            foreach (TitleId t in world.Titles)
            {
                if (world.Titles.Get(t).ContentKey == key)
                {
                    return WarQueries.TopLiege(world, world.Titles.Get(t).Holder) == realm;
                }
            }

            return false;
        }

        // The winter after the spared realm's day (ASC 871 [A]: the host came to Reading at the end of 870): the host may
        // choose the spared realm out of season, and only it.
        private bool SpareWinter(World world)
            => world.Wars.ChronicleMode && !string.IsNullOrEmpty(Atk.HostSpareRealm) && world.Date >= Atk.HostSpareUntil && world.Date.Days - Atk.HostSpareUntil.Days < 183;

        /// <summary>
        /// Day 0 (19 §4.6): the Great Army stands at its start county (York after November 866, ASC 867) under the first leader
        /// of the schedule. No-op when the host is not active, already formed, or has no start county.
        /// </summary>
        public void SetupHostDay0(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            AttackState s = world.Wars.Ext.Attack;
            if (!HostActive(world) || s.Host.Formed || string.IsNullOrEmpty(Atk.HostStartCounty) || world.Adjacency == null)
            {
                return;
            }

            CharacterId leader = FindHostLeader(world);
            CountyId start = Rivers.Resolve(world, Atk.HostStartCounty);
            if (leader.IsNone || start.IsNone)
            {
                return;
            }

            s.Host.Leader = leader;
            s.Host.Camp = start;
            FormHostAt(world, leader, start);
        }

        private HostLeaderStep? CurrentStep(World world)
        {
            HostLeaderStep? best = null;
            for (int i = 0; i < Atk.HostLeaders.Count; i++)
            {
                if (Atk.HostLeaders[i].From <= world.Date && (best == null || Atk.HostLeaders[i].From >= best.From))
                {
                    best = Atk.HostLeaders[i];
                }
            }

            return best;
        }

        private readonly Dictionary<string, ulong> _keyHashes = new Dictionary<string, ulong>(StringComparer.Ordinal);

        // FNV-1a of a content id, cached (the hash of a string allocates its bytes).
        private ulong KeyHash(string key)
        {
            if (!_keyHashes.TryGetValue(key, out ulong h))
            {
                h = Fnv1a64.Hash(key);
                _keyHashes[key] = h;
            }

            return h;
        }

        private CharacterId ByKey(World world, string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return CharacterId.None;
            }

            ulong h = KeyHash(key);
            foreach (CharacterId id in world.Characters)
            {
                if (world.Characters.Get(id).ContentKey == h)
                {
                    return id;
                }
            }

            return CharacterId.None;
        }
    }
}
