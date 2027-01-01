using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>
    /// The war map of 19 §2 and the contract §10.1 («Ратный стол», ступень С0): relation with «Угроза», reconnaissance
    /// (<c>vis</c>), banner labels, leaders, the player's pins, stacks and battle seals. Read-only and outside the hash: the
    /// fog is recomputed on every request from the hashed state (§2.4); only the counties once seen are remembered, day by
    /// day (MapRelations.cs).
    /// </summary>
    public sealed partial class Session
    {
        private int[] _fogHops = Array.Empty<int>();
        private readonly Queue<int> _fogQueue = new Queue<int>();

        /// <summary>
        /// Land steps (0..4) from the land of the player and of the allies, the player's armies and the armies of allies, −1
        /// beyond (19 §2.4). Also refreshes the relation of every county (<see cref="ComputeCountyRel"/>).
        /// </summary>
        private void ComputeFog()
        {
            World w = World;
            ComputeCountyRel();
            int n = w.Counties.SlotCount;
            if (_fogHops.Length != n)
            {
                _fogHops = new int[n];
            }

            for (int i = 0; i < n; i++)
            {
                _fogHops[i] = -1;
            }

            _fogQueue.Clear();
            foreach (CountyId c in w.Counties)
            {
                byte rel = CountyRel(c.Index);
                if (rel == RelMine || rel == RelAlly)
                {
                    Seed(c.Index);
                }
            }

            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                string rel = Relation(a.Owner);
                if (rel == "mine" || rel == "ally")
                {
                    Seed(a.Location.Index);
                    if (!a.NextCounty.IsNone)
                    {
                        Seed(a.NextCounty.Index);
                    }
                }
            }

            if (w.Adjacency == null)
            {
                return;
            }

            while (_fogQueue.Count > 0)
            {
                int s = _fogQueue.Dequeue();
                int d = _fogHops[s];
                if (d >= 4 || !w.Counties.IsSlotAlive(s))
                {
                    continue;
                }

                ReadOnlySpan<MK.Sim.Map.CountyLink> links = w.Adjacency.Neighbours(w.Counties.IdAt(s));
                for (int i = 0; i < links.Length; i++)
                {
                    int t = links[i].To.Index;
                    if (links[i].Kind == MK.Sim.Map.LinkKind.Land && t >= 0 && t < n && _fogHops[t] < 0)
                    {
                        _fogHops[t] = d + 1;
                        _fogQueue.Enqueue(t);
                    }
                }
            }
        }

        private void Seed(int slot)
        {
            if (slot >= 0 && slot < _fogHops.Length && _fogHops[slot] != 0)
            {
                _fogHops[slot] = 0;
                _fogQueue.Enqueue(slot);
            }
        }

        private int FogHops(CountyId c) => c.Index >= 0 && c.Index < _fogHops.Length ? _fogHops[c.Index] : -1;

        /// <summary>
        /// Relation of one army to the player (19 §2.2): <c>mine</c>, <c>enemy</c> (a war with the player or with an ally whose war
        /// the player fights), <c>ally</c>, <c>threat</c> (a raid on the player's realm or a neighbour of it, the Great Army, the
        /// other bands of its leader's realm and its foragers while not at war with the player), <c>neutral</c>.
        /// </summary>
        internal string ArmyRelation(ArmyId id, in ArmyRow a)
        {
            string rel = Relation(a.Owner);
            if (rel != "neutral")
            {
                return rel;
            }

            World w = World;
            MK.Sim.War.AttackState s = w.Wars.Ext.Attack;
            if (s.Host.Formed && s.Host.Army == id)
            {
                return "threat";
            }

            // the other bands of the Great Army's realm (its levy at York, a split-off host) are the same threat
            CharacterId host = HostTop();
            if (!host.IsNone && w.Characters.Contains(a.Owner) && WarQueries.TopLiege(w, a.Owner) == host)
            {
                return "threat";
            }

            int raid = RaidIndex(id);
            if (raid >= 0)
            {
                MK.Sim.War.RaidRow r = w.Wars.Ext.Raids[raid];
                if (r.Forage || NearMyLand(r.Target))
                {
                    return "threat";
                }
            }

            return "neutral";
        }

        // The county is mine or a land neighbour of a county of mine.
        private bool NearMyLand(CountyId c)
        {
            if (MyCounty(c))
            {
                return true;
            }

            if (World.Adjacency == null || !World.Counties.Contains(c))
            {
                return false;
            }

            ReadOnlySpan<MK.Sim.Map.CountyLink> links = World.Adjacency.Neighbours(c);
            for (int i = 0; i < links.Length; i++)
            {
                if (links[i].Kind == MK.Sim.Map.LinkKind.Land && MyCounty(links[i].To))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Reconnaissance of an army (19 §2.4): exact, seen, rumor; null when it is not shown.</summary>
        internal string? ArmyVis(ArmyId id, in ArmyRow a, string rel, HashSet<ulong> spotted)
        {
            if (rel == "mine" || rel == "ally")
            {
                return "exact";
            }

            int hops = FogHops(a.Location);
            int next = a.NextCounty.IsNone ? -1 : FogHops(a.NextCounty);
            if (next >= 0 && (hops < 0 || next < hops))
            {
                hops = next;
            }

            bool host = World.Wars.Ext.Attack.Host.Formed && World.Wars.Ext.Attack.Host.Army == id;
            if (hops >= 0 && hops <= 2)
            {
                return "exact";
            }

            if ((hops >= 0 && hops <= 4) || host)
            {
                return "seen";
            }

            return spotted.Contains(id.Packed) ? "rumor" : null;
        }

        // Rounded strength of a seen army: to 500, at least 500 («≈ 2 500»).
        internal static string MenText(int men, string vis)
        {
            if (vis == "rumor")
            {
                return "?";
            }

            if (vis == "seen")
            {
                int r = Math.Max(500, (men + 250) / 500 * 500);
                return "≈ " + Thousands(r);
            }

            return Thousands(men);
        }

        /// <summary>
        /// The men of an army with cards still on the road: «875 из 2 043» (come of called) when the count is exact — only the
        /// come men fight (19 §4.5); otherwise as <see cref="MenText"/> of all called.
        /// </summary>
        internal static string MusterText(int come, int pending, string vis)
        {
            if (pending <= 0 || vis != "exact")
            {
                return MenText(come + pending, vis);
            }

            return Thousands(come) + " из " + Thousands(come + pending);
        }

        /// <summary>«2 045», «12 400» (narrow groups with a no-break space).</summary>
        internal static string Thousands(int n)
        {
            string s = Math.Abs(n).ToString(CultureInfo.InvariantCulture);
            if (s.Length <= 3)
            {
                return n < 0 ? "−" + s : s;
            }

            var b = new System.Text.StringBuilder();
            int head = s.Length % 3;
            if (head > 0)
            {
                b.Append(s, 0, head);
            }

            for (int i = head; i < s.Length; i += 3)
            {
                if (b.Length > 0)
                {
                    b.Append('\u00A0');
                }

                b.Append(s, i, 3);
            }

            return (n < 0 ? "−" : string.Empty) + b.ToString();
        }

        /// <summary>The man on the banner: the commander, else the owner.</summary>
        internal CharacterId ArmyLead(in ArmyRow a) => !a.Commander.IsNone && World.Characters.Contains(a.Commander) ? a.Commander : a.Owner;

        /// <summary>Genitive of a name: content <c>name_gen</c> when the pack has it, else the name itself (19 §11.1).</summary>
        internal string NameGen(CharacterId id) => Name(id);

        private string Portrait(CharacterId id) => id.IsNone || !World.Characters.Contains(id) ? string.Empty : Loaded.ContentId(id);

        /// <summary>Second leader of the banner (the Great Army in the years of two kings, 19 §4.6); none otherwise.</summary>
        internal CharacterId CoLead(ArmyId id, in ArmyRow a)
        {
            if (Rules == null)
            {
                return CharacterId.None;
            }

            return Sim.Warfare != null ? Sim.Warfare.Ext(World).HostCoLeader(World, id) : CharacterId.None;
        }

        /// <summary>Kinds of the banner's units by men (at most 3): the unit card kinds when the army has cards, else its classes.</summary>
        internal List<string> ArmyPips(ArmyId id, in ArmyRow a)
        {
            var pips = new List<string>(3);
            var men = new List<KeyValuePair<string, int>>();
            List<ArmyUnitRow> units = World.Wars.Units;
            UnitCatalog? cat = Rules?.Catalog;
            var closed = new HashSet<int>();
            HiddenReserve(id, closed);
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Army != id || cat == null || units[i].Kind >= cat.Kinds.Count || closed.Contains(units[i].Id))
                {
                    continue;
                }

                string k = cat.Kinds[units[i].Kind].Pip;
                int at = men.FindIndex(p => p.Key == k);
                if (at < 0)
                {
                    men.Add(new KeyValuePair<string, int>(k, units[i].Men));
                }
                else
                {
                    men[at] = new KeyValuePair<string, int>(k, men[at].Value + units[i].Men);
                }
            }

            if (men.Count == 0)
            {
                men.Add(new KeyValuePair<string, int>("levy", a.LevyMen));
                for (int k = 0; k < 6; k++)
                {
                    men.Add(new KeyValuePair<string, int>(ClassKey(k), a.GetRegimentMen((RegimentKind)k)));
                }
            }

            men.Sort((x, y) => x.Value != y.Value ? y.Value.CompareTo(x.Value) : string.CompareOrdinal(x.Key, y.Key));
            for (int i = 0; i < men.Count && pips.Count < 3; i++)
            {
                if (men[i].Value > 0)
                {
                    pips.Add(men[i].Key);
                }
            }

            return pips;
        }

        private static string ClassKey(int k)
        {
            switch ((RegimentKind)k)
            {
                case RegimentKind.Spearmen: return "spearmen";
                case RegimentKind.HeavyInfantry: return "heavy_infantry";
                case RegimentKind.Archers: return "archers";
                case RegimentKind.LightCavalry: return "light_cavalry";
                case RegimentKind.HeavyCavalry: return "heavy_cavalry";
                default: return "siege_engines";
            }
        }

        /// <summary>Named men of an army: the nobles stored on it (19 §4.4).</summary>
        internal int NobleCount(in ArmyRow a)
        {
            int n = 0;
            for (int i = 0; i < 3; i++)
            {
                CharacterId c = a.GetNoble(i);
                n += !c.IsNone && World.Characters.Contains(c) ? 1 : 0;
            }

            return n;
        }

        /// <summary>Noble slots of an army: 3 under a king (or the Great Army), 2 otherwise (19 §4.1).</summary>
        internal int NobleSlots(ArmyId id, in ArmyRow a) => Mobilization.NobleSlots(World, a.Owner, id);

        private string StatusIcon(ArmyId id, in ArmyRow a, bool inBattle)
        {
            if (inBattle || a.State == ArmyState.Fighting)
            {
                return "battle";
            }

            switch (a.State)
            {
                case ArmyState.Mustering: return "muster";
                case ArmyState.Sieging: return "siege";
                case ArmyState.Retreating: return "broken";
            }

            if (!a.NextCounty.IsNone && World.Adjacency != null && World.Adjacency.TryGetLink(a.Location, a.NextCounty, out MK.Sim.Map.CountyLink l) && l.Kind == MK.Sim.Map.LinkKind.Sea)
            {
                return "boat";
            }

            if (!a.NextCounty.IsNone || a.State == ArmyState.Marching)
            {
                return "march";
            }

            MK.Sim.War.AttackState s = World.Wars.Ext.Attack;
            if (s.Host.Formed && s.Host.Army == id && s.Host.Camp == a.Location)
            {
                return "camp";
            }

            return "idle";
        }

        private int BattleOf(ArmyId id)
        {
            List<MK.Sim.War.BattleArmyRow> list = World.Wars.Ext.Attack.BattleArmies;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Army == id)
                {
                    return list[i].Battle;
                }
            }

            return -1;
        }

        private sealed class MapArmy
        {
            public ArmyId Id;
            public ArmyRow Row;
            public string Rel = "neutral";
            public string Vis = "exact";
        }

        private static int RelRank(string rel) => rel == "mine" ? 0 : rel == "ally" ? 1 : rel == "enemy" ? 2 : rel == "threat" ? 3 : 4;

        /// <summary>The <c>me</c>, <c>heir</c>, <c>pins</c>, <c>armies</c> and <c>battles</c> of the war map (19 §10.1).</summary>
        private void WriteWarMap(JsonOut o)
        {
            World w = World;
            var spotted = new HashSet<ulong>();
            if (w.Characters.Contains(Player))
            {
                foreach (MK.Sim.Views.WarViews.AlertView al in MK.Sim.Views.WarViews.WarThreats.Alerts(w, Player))
                {
                    if (al.Stage >= AlertStage.Spotted)
                    {
                        spotted.Add(al.Army.Packed);
                    }
                }
            }

            var shown = new List<MapArmy>();
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                string rel = ArmyRelation(id, a);
                string? vis = ArmyVis(id, a, rel, spotted);
                if (vis != null)
                {
                    shown.Add(new MapArmy { Id = id, Row = a, Rel = rel, Vis = vis });
                }
            }

            // me, heir, pins (19 §2.5)
            CharacterId heir = CharacterId.None;
            if (w.Characters.Contains(Player))
            {
                heir = MK.Sim.Life.Succession.Preview(w, Player).Main;
            }

            ArmyId myArmy = ArmyWith(Player);
            ArmyId heirArmy = ArmyWith(heir);
            WritePerson(o, "me", Player, myArmy);
            WritePerson(o, "heir", heir, heirArmy);
            o.Key("pins").Arr();
            if (w.Characters.Contains(Player) && myArmy.IsNone)
            {
                WritePin(o, Player, "ruler");
            }

            if (!heir.IsNone && w.Characters.Contains(heir) && heirArmy.IsNone)
            {
                WritePin(o, heir, "heir");
            }

            o.End();

            // stacks: per county, mine, allies, enemies, threats, others; then by men
            var byCounty = new Dictionary<int, List<MapArmy>>();
            foreach (MapArmy m in shown)
            {
                if (!byCounty.TryGetValue(m.Row.Location.Index, out List<MapArmy>? list))
                {
                    list = new List<MapArmy>();
                    byCounty[m.Row.Location.Index] = list;
                }

                list.Add(m);
            }

            foreach (List<MapArmy> list in byCounty.Values)
            {
                list.Sort((x, y) =>
                {
                    int c = RelRank(x.Rel).CompareTo(RelRank(y.Rel));
                    if (c != 0)
                    {
                        return c;
                    }

                    c = y.Row.Men.CompareTo(x.Row.Men);
                    return c != 0 ? c : x.Id.Index.CompareTo(y.Id.Index);
                });
            }

            o.Key("armies").Arr();
            foreach (MapArmy m in shown)
            {
                List<MapArmy> stack = byCounty[m.Row.Location.Index];
                WriteMapArmy(o, m, stack.IndexOf(m), stack.Count);
            }

            o.End();
            WriteBattleSeals(o, shown);
        }

        private ArmyId ArmyWith(CharacterId who)
        {
            if (who.IsNone)
            {
                return ArmyId.None;
            }

            foreach (ArmyId id in World.Armies)
            {
                ArmyRow a = World.Armies.Get(id);
                if (a.Commander == who || a.Noble0 == who || a.Noble1 == who || a.Noble2 == who)
                {
                    return id;
                }
            }

            return ArmyId.None;
        }

        private CountyId WhereIs(CharacterId who)
        {
            if (!World.Characters.Contains(who))
            {
                return CountyId.None;
            }

            CountyId c = World.Characters.Get(who).Location;
            return World.Counties.Contains(c) ? c : WarQueries.Capital(World, WarQueries.TopLiege(World, who));
        }

        private void WritePerson(JsonOut o, string key, CharacterId who, ArmyId army)
        {
            if (who.IsNone || !World.Characters.Contains(who))
            {
                o.Key(key).Null();
                return;
            }

            CountyId at = army.IsNone ? WhereIs(who) : World.Armies.Get(army).Location;
            o.Key(key).Obj().Prop("char", H(who.Packed)).Prop("name", Name(who)).Prop("county", at.IsNone ? null : CountyKey(at))
                .Prop("army", army.IsNone ? null : H(army.Packed));
            if (key == "me")
            {
                WriteMusterSign(o);
            }

            o.End();
        }

        private void WritePin(JsonOut o, CharacterId who, string kind)
        {
            CountyId at = WhereIs(who);
            o.Obj().Prop("char", H(who.Packed)).Prop("name", Name(who)).Prop("kind", kind).Prop("county", at.IsNone ? null : CountyKey(at))
                .Prop("portrait", Portrait(who)).Prop("text", "при дворе · " + (at.IsNone ? "—" : CountyName(at))).End();
        }

        // «Чем это войско отличается» (23 §6.2): three rules of the Great Army that are not ours, in words.
        private string[] HostNotes()
        {
            AttackRules r = Rules!.Attacks;
            return new[]
            {
                "Войско живёт походом: срока службы у него нет"
                    + (r.HostRestDays > 0 ? ". Зато после разгрома оно собирается " + Ru.Days(r.HostRestDays) + (r.HostReturnShare < Fx.One ? " и возвращается не в полном числе" : string.Empty) : string.Empty),
                "Платы ему не нужно: оно кормится добычей",
                "Вожди — по летописи; состав — оценка, а не зов",
            };
        }

        private void WriteMapArmy(JsonOut o, MapArmy m, int stackIndex, int stackCount)
        {
            World w = World;
            ArmyId id = m.Id;
            ArmyRow a = m.Row;
            int raid = RaidIndex(id);
            bool exact = m.Vis == "exact";
            bool rumor = m.Vis == "rumor";
            MK.Sim.War.AttackState s = w.Wars.Ext.Attack;
            bool host = s.Host.Formed && s.Host.Army == id;
            bool forage = raid >= 0 && w.Wars.Ext.Raids[raid].Forage;
            CharacterId lead = ArmyLead(a);
            CharacterId co = rumor ? CharacterId.None : CoLead(id, a);
            // With cards on the road the banner shows the come men of all called, «400 из 2 043»: «· 0» read as broken, and
            // «· 2 043» promised men who do not fight yet.
            int pending = ArmyUnits.PendingMen(w, id, -1);
            int seenMen = SeenMen(id, a); // 22 §4.2 п. 4: without the cards of a Запас closed to the player
            string menText = MusterText(seenMen, pending, m.Vis);
            string leadName = co.IsNone ? Name(lead) : Name(lead) + " и " + Name(co);
            string label = rumor ? "? · по вестям" : leadName + " · " + menText;
            int battle = BattleOf(id);
            bool inBattle = battle >= 0 || a.State == ArmyState.Fighting;
            CountyId dest = raid >= 0 ? w.Wars.Ext.Raids[raid].Target : Destination(a);
            if (raid >= 0 && w.Wars.Ext.Raids[raid].Phase == MK.Sim.War.RaidPhase.Home)
            {
                dest = w.Wars.Ext.Raids[raid].Home;
            }

            o.Obj().Prop("id", H(id.Packed)).Prop("owner", H(a.Owner.Packed)).Prop("ownerName", Name(a.Owner)).Prop("realm", RealmKey(a.Owner))
                .Prop("rel", m.Rel).Prop("vis", m.Vis);
            string? war = ArmyWar(a);
            if (war != null)
            {
                o.Prop("war", war);
            }

            if (exact)
            {
                o.Prop("men", seenMen);
            }
            else
            {
                o.Key("men").Null();
            }

            o.Prop("menText", menText).Prop("label", label);
            if (rumor)
            {
                o.Key("lead").Null();
            }
            else
            {
                o.Key("lead").Obj().Prop("id", H(lead.Packed)).Prop("name", Name(lead)).Prop("nameGen", NameGen(lead)).Prop("portrait", Portrait(lead))
                    .Prop("ruler", lead == a.Owner && w.Indexes.TitlesOf(w, a.Owner).Length > 0).Prop("heir", !lead.IsNone && IsHeir(lead));
                if (co.IsNone)
                {
                    o.Key("co").Null();
                }
                else
                {
                    o.Key("co").Obj().Prop("id", H(co.Packed)).Prop("name", Name(co)).Prop("nameGen", NameGen(co)).Prop("portrait", Portrait(co)).End();
                }

                o.End();
            }

            o.Prop("host", host).Prop("forage", forage).Prop("raid", raid >= 0);
            if (host && !rumor)
            {
                o.Prop("hostRu", HostWait(id) > 0 ? "Снимается со стана, выступит не раньше " + Ru.DayMonth(s.Host.MarchOn) : null);
                o.Key("hostNotesRu").Arr();
                foreach (string note in HostNotes())
                {
                    o.Str(note);
                }

                o.End();
            }

            string? food = a.Owner == Player ? FoodRu(id) : null;
            if (food != null)
            {
                o.Prop("foodRu", food);
            }

            o.Key("nobles").Obj().Prop("n", rumor ? 0 : NobleCount(a)).Prop("slots", NobleSlots(id, a)).End();
            o.Key("pips").Arr();
            if (!rumor)
            {
                foreach (string p in ArmyPips(id, a))
                {
                    o.Str(p);
                }
            }

            o.End();
            string icon = StatusIcon(id, a, inBattle);
            int days = icon == "march" || icon == "boat" ? EtaDays(id) : icon == "muster" ? Math.Max(0, a.ReadyOn.Days - w.Date.Days) : 0;
            o.Prop("state", a.State.ToString()).Prop("stateText", Ru.ArmyState(a.State));
            o.Key("status").Obj().Prop("icon", icon).Prop("days", Math.Max(0, days)).Prop("text", StatusText(icon, a, dest, days)).End();
            o.Prop("loc", CountyKey(a.Location)).Prop("next", a.NextCounty.IsNone ? null : CountyKey(a.NextCounty))
                .Prop("t", a.NextCounty.IsNone || a.StepDays <= Fx.Zero ? Fx.Zero : Fx.Clamp(a.StepProgress / a.StepDays, Fx.Zero, Fx.One), 2)
                .Prop("order", a.Order.ToString()).Prop("orderCounty", a.OrderCounty.IsNone ? null : CountyKey(a.OrderCounty))
                .Prop("orderTarget", a.OrderArmy.IsNone ? null : H(a.OrderArmy.Packed));
            o.Key("stack").Obj().Prop("i", stackIndex).Prop("n", stackCount).End();
            if (a.State == ArmyState.Mustering)
            {
                o.Prop("readyIn", Math.Max(0, a.ReadyOn.Days - w.Date.Days));
            }

            if ((m.Rel == "mine" || m.Rel == "ally") && exact && !dest.IsNone && dest != a.Location)
            {
                CountyId from = a.NextCounty.IsNone ? a.Location : a.NextCounty;
                List<CountyId> path = PathTo(from, dest, out _);
                o.Key("path").Arr();
                if (!a.NextCounty.IsNone)
                {
                    o.Str(CountyKey(a.Location));
                }

                foreach (CountyId c in path)
                {
                    o.Str(CountyKey(c));
                }

                o.End();
            }

            if (a.State == ArmyState.Mustering && exact)
            {
                MusterProgress(id, a, out int ready, out int total, out int readyIn);
                o.Key("mustering").Obj().Prop("ready", ready).Prop("total", total).Prop("readyIn", readyIn).Prop("marchAt", Rules?.Catalog.MarchShare ?? Fx.Zero, 2).End();
            }
            else
            {
                o.Key("mustering").Null();
            }

            if (battle >= 0)
            {
                o.Prop("battle", battle);
            }
            else
            {
                o.Key("battle").Null();
            }

            CountyWarRow cw = w.Wars.PeekCounty(a.Location.Index);
            if (a.State == ArmyState.Sieging && !cw.SiegeWar.IsNone)
            {
                o.Key("siege").Obj().Prop("county", CountyKey(a.Location)).Prop("pct", (cw.SiegeProgress * 100).RoundToInt()).End();
            }
            else
            {
                o.Key("siege").Null();
            }

            o.End();
        }

        /// <summary>Men of the army's cards already at the muster point, all its cards, days until the last one comes.</summary>
        internal void MusterProgress(ArmyId id, in ArmyRow a, out int ready, out int total, out int readyIn)
        {
            ready = 0;
            total = 0;
            int last = World.Date.Days;
            List<ArmyUnitRow> units = World.Wars.Units;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Army != id)
                {
                    continue;
                }

                total += units[i].Men;
                if (units[i].Arrived)
                {
                    ready += units[i].Men;
                }
                else
                {
                    last = Math.Max(last, units[i].ReadyOn.Days);
                }
            }

            if (total == 0)
            {
                total = a.Men;
                ready = World.Date >= a.ReadyOn ? a.Men : 0;
                last = Math.Max(last, a.ReadyOn.Days);
            }

            readyIn = Math.Max(0, last - World.Date.Days);
        }

        private string StatusText(string icon, in ArmyRow a, CountyId dest, int days)
        {
            switch (icon)
            {
                case "march":
                    return "➝ " + (dest.IsNone ? CountyName(a.NextCounty) : CountyName(dest)) + (days > 0 ? ", " + Ru.Int(days) + " дн." : string.Empty);
                case "boat":
                    return "⛵ на воде" + (days > 0 ? ", " + Ru.Int(days) + " дн." : string.Empty);
                case "muster":
                    return "⧗ сбор, " + Ru.Int(Math.Max(0, days)) + " дн.";
                case "siege":
                    {
                        CountyWarRow cw = World.Wars.PeekCounty(a.Location.Index);
                        return "♜ осада · " + Ru.Int((cw.SiegeProgress * 100).RoundToInt()) + " %";
                    }

                case "battle": return "⚔ бой · " + CountyName(a.Location);
                case "camp": return "☾ стан · " + CountyName(a.Location);
                case "broken": return "отходит · " + CountyName(a.Location);
                default: return "стоит · " + CountyName(a.Location);
            }
        }

        private void WriteBattleSeals(JsonOut o, List<MapArmy> shown)
        {
            World w = World;
            MK.Sim.War.AttackState s = w.Wars.Ext.Attack;
            o.Key("battles").Arr();
            for (int i = 0; i < s.Battles.Count; i++)
            {
                MK.Sim.War.PhasedBattleRow b = s.Battles[i];
                ArmyId att = ArmyId.None;
                ArmyId def = ArmyId.None;
                bool mine = false;
                for (int k = 0; k < s.BattleArmies.Count; k++)
                {
                    MK.Sim.War.BattleArmyRow r = s.BattleArmies[k];
                    if (r.Battle != b.Id || !w.Armies.Contains(r.Army))
                    {
                        continue;
                    }

                    mine |= w.Armies.Get(r.Army).Owner == Player || InMyRealm(w.Armies.Get(r.Army).Owner);
                    if (r.Side == b.AttackerSide && att.IsNone)
                    {
                        att = r.Army;
                    }
                    else if (r.Side != b.AttackerSide && def.IsNone)
                    {
                        def = r.Army;
                    }
                }

                if (!mine && FogHops(b.County) < 0)
                {
                    continue;
                }

                CharacterId attOwner = att.IsNone ? CharacterId.None : w.Armies.Get(att).Owner;
                CharacterId defOwner = def.IsNone ? CharacterId.None : w.Armies.Get(def).Owner;
                o.Obj().Prop("key", "p" + Ru.Int(b.Id)).Prop("id", b.Id).Prop("county", CountyKey(b.County)).Prop("phased", true).Prop("mine", mine)
                    .Prop("war", BattleWar(b.War, mine)).Prop("title", BattleTitle(b.County, attOwner, defOwner))
                    .Prop("round", (int)b.Phase).Prop("roundRu", RoundRu((int)b.Phase));
                SealSide(o, "att", att);
                SealSide(o, "def", def);
                o.End();
            }

            IReadOnlyList<BattleReport> log = w.Wars.Log.Battles;
            for (int i = log.Count - 1; i >= 0 && i >= log.Count - 64; i--)
            {
                BattleReport r = log[i];
                GameDate until = r.Date.AddDays(Math.Max(3, r.Days));
                if (r.Date > w.Date || until < w.Date)
                {
                    continue;
                }

                bool mine = InMyRealm(r.AttackerLead) || InMyRealm(r.DefenderLead);
                if (mine && IsPhasedReport(r))
                {
                    continue;
                }

                if (!mine && FogHops(r.County) < 0)
                {
                    continue;
                }

                o.Obj().Prop("key", "l" + Ru.Int(i)).Key("id").Null().Prop("county", CountyKey(r.County)).Prop("phased", false).Prop("mine", mine)
                    .Prop("war", BattleWar(r.War, mine)).Prop("title", BattleTitle(r.County, r.AttackerLead, r.DefenderLead))
                    .Prop("logFrom", i).Prop("until", Ru.Date(until));
                o.Key("att").Obj().Key("army").Null().Prop("label", Name(r.AttackerLead)).Prop("rel", Relation(r.AttackerLead)).End();
                o.Key("def").Obj().Key("army").Null().Prop("label", Name(r.DefenderLead)).Prop("rel", Relation(r.DefenderLead)).End();
                o.End();
            }

            o.End();
        }

        // Whose war a battle is of: «mine» when the player fights that war (or his men fight a raid), else «others».
        private string BattleWar(WarId war, bool mine)
        {
            if (mine)
            {
                return "mine";
            }

            return !war.IsNone && World.Wars.Wars.Contains(war) && WarQueries.SideOf(World, war, Player) != WarSide.None ? "mine" : "others";
        }

        /// <summary>«Битва — Эшдаун: Уэссекс — Великое войско» (the realms of the two leaders; the place in the nominative).</summary>
        internal string BattleTitle(CountyId county, CharacterId att, CharacterId def) =>
            "Битва — " + CountyName(county) + ": " + SideName(att) + " — " + SideName(def);

        // A report of a phased battle still listed as running (its seal is the phased one).
        private bool IsPhasedReport(BattleReport r)
        {
            List<MK.Sim.War.PhasedBattleRow> b = World.Wars.Ext.Attack.Battles;
            for (int i = 0; i < b.Count; i++)
            {
                if (b[i].County == r.County)
                {
                    return true;
                }
            }

            return false;
        }

        private void SealSide(JsonOut o, string key, ArmyId army)
        {
            if (army.IsNone || !World.Armies.Contains(army))
            {
                o.Key(key).Obj().Key("army").Null().Prop("label", "—").Prop("rel", "neutral").End();
                return;
            }

            ArmyRow a = World.Armies.Get(army);
            o.Key(key).Obj().Prop("army", H(army.Packed)).Prop("label", Name(ArmyLead(a))).Prop("rel", ArmyRelation(army, a)).End();
        }
    }
}
