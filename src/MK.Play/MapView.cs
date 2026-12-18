using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>Read-only views of the play shell (17 §9.2): HUD, map state, alerts. Outside the world hash.</summary>
    public sealed partial class Session
    {
        private EconomySystem? _previewEconomy;
        private int _previewDay = -1;
        private Fx _previewNet;

        /// <summary>
        /// play/fix (AC-P-02): before the first monthly pulse there is no ledger and the HUD showed «±0/мес». A private
        /// economy instance computes the coming month on the current state (read-only: the world already has every ruler
        /// entry after loading, so <see cref="EconomySystem.Compute"/> adds nothing); cached per day, outside the hash.
        /// </summary>
        private Fx PreviewNet(Fx fallback)
        {
            if (!World.Rulers.Contains(Player))
            {
                return fallback;
            }

            if (_previewDay != World.Date.Days)
            {
                _previewEconomy ??= new EconomySystem(Balance);
                _previewEconomy.Compute(World, World.Date);
                _previewNet = _previewEconomy.TryGetLedger(Player, out RealmLedger p) ? p.Net : fallback;
                _previewDay = World.Date.Days;
            }

            return _previewNet;
        }

        /// <summary>Realm key of a character: the content id of the primary title of its top liege.</summary>
        internal string RealmKey(CharacterId holder)
        {
            if (holder.IsNone || !World.Characters.Contains(holder))
            {
                return string.Empty;
            }

            CharacterId top = WarQueries.TopLiege(World, holder);
            TitleId t = World.Characters.Get(top).PrimaryTitle;
            string key = t.IsNone ? string.Empty : Loaded.ContentId(t);
            return key.Length > 0 ? key : "ch." + H(top.Packed);
        }

        internal string RealmName(CharacterId holder)
        {
            if (holder.IsNone || !World.Characters.Contains(holder))
            {
                return "—";
            }

            CharacterId top = WarQueries.TopLiege(World, holder);
            TitleId t = World.Characters.Get(top).PrimaryTitle;
            return t.IsNone ? Name(top) : TitleName(t);
        }

        /// <summary>Relation of an army owner to the player: mine, enemy, ally, neutral.</summary>
        internal string Relation(CharacterId owner)
        {
            if (owner == Player || InMyRealm(owner))
            {
                return "mine";
            }

            if (!WarQueries.EnemyWar(World, Player, owner).IsNone)
            {
                return "enemy";
            }

            foreach (WarId w in World.Wars.Wars)
            {
                WarSide mySide = World.Wars.DirectSide(w, Player);
                if (mySide != WarSide.None && WarQueries.SideOf(World, w, owner) == mySide)
                {
                    return "ally";
                }
            }

            return "neutral";
        }

        /// <summary>Shortest path (inclusive of both ends) by repeated first steps of the war pathfinder; days in <paramref name="days"/>.</summary>
        internal List<CountyId> PathTo(CountyId from, CountyId to, out Fx days)
        {
            var path = new List<CountyId> { from };
            days = Fx.Zero;
            if (Rules == null || from.IsNone || to.IsNone || from == to)
            {
                return path;
            }

            var pf = new Pathfinder();
            pf.Run(World.Adjacency, Rules.Travel, from);
            if (!pf.Reachable(to))
            {
                days = Fx.MaxValue;
                return path;
            }

            days = pf.Distance(to);
            CountyId cur = from;
            for (int guard = 0; guard < 64 && cur != to; guard++)
            {
                pf.Run(World.Adjacency, Rules.Travel, cur);
                int slot = pf.FirstStep(to);
                if (slot < 0)
                {
                    break;
                }

                cur = World.Counties.IdAt(slot);
                path.Add(cur);
            }

            return path;
        }

        /// <summary>Destination of an army's order (none when standing).</summary>
        internal CountyId Destination(in ArmyRow a)
        {
            switch (a.Order)
            {
                case ArmyOrder.Attack:
                case ArmyOrder.Follow:
                    return World.Armies.Contains(a.OrderArmy) ? World.Armies.Get(a.OrderArmy).Location : CountyId.None;
                case ArmyOrder.None:
                    return a.NextCounty;
                case ArmyOrder.Path:
                    {
                        CountyId last = a.OrderCounty;
                        for (int i = 3; i >= 0; i--)
                        {
                            if (!a.GetWaypoint(i).IsNone)
                            {
                                return last.IsNone ? a.GetWaypoint(i) : last;
                            }
                        }

                        return last;
                    }

                default:
                    return a.OrderCounty;
            }
        }

        internal int EtaDays(ArmyId id)
        {
            ArmyRow a = World.Armies.Get(id);
            CountyId dest = Destination(a);
            int raid = RaidIndex(id);
            if (raid >= 0)
            {
                dest = World.Wars.Ext.Raids[raid].Target;
            }

            CountyId from = a.NextCounty.IsNone ? a.Location : a.NextCounty;
            PathTo(from, dest, out Fx days);
            if (days == Fx.MaxValue)
            {
                return -1;
            }

            Fx left = a.NextCounty.IsNone ? Fx.Zero : Fx.Max(Fx.Zero, a.StepDays - a.StepProgress);
            return (days + left).RoundToInt();
        }

        private void WriteHud(JsonOut o)
        {
            World w = World;
            o.Obj();
            if (!w.Characters.Contains(Player))
            {
                o.End();
                return;
            }

            ref CharacterRow p = ref w.Characters.Get(Player);
            RulerRow r = w.Rulers.Contains(Player) ? w.Rulers.Get(Player) : default;
            // «/мес» в HUD — месячный итог без разовых задатков строек (иначе после заказа «−64/мес» при «В месяц 4,83»; UAT BUILD-07)
            Fx delta = Sim.Economy.TryGetLedger(Player, out RealmLedger l) ? l.NetWithWar - l.War.Construction : PreviewNet(r.LastBalance);
            int ready = 0;
            int raised = 0;
            int mustering = 0;
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                if (a.Owner != Player)
                {
                    continue;
                }

                raised += a.Men;
                if (a.State == ArmyState.Mustering)
                {
                    mustering += a.Men;
                }
                else
                {
                    ready += a.Men;
                }
            }

            int total = Rules != null ? Mobilization.FullStrength(w, Balance, Rules, Player) : 0;
            o.Prop("name", Name(Player)).Prop("title", TitleName(p.PrimaryTitle)).Prop("age", MK.Sim.Life.LifeRules.Age(p, w.Date))
                .Prop("gold", r.Gold, 0).Prop("goldDelta", delta, 1).Prop("prestige", r.Prestige, 0).Prop("piety", r.Piety, 0)
                .Prop("armyReady", ready).Prop("armyRaised", raised).Prop("armyMustering", mustering).Prop("armyTotal", total)
                .Key("recognition").Null()
                .Prop("debt", r.DebtStage.ToString()).Prop("atWar", w.Wars.IsAtWar(Player))
                .Prop("realm", RealmKey(Player)).Prop("realmName", RealmName(Player))
                .Prop("health", p.Health.ToString(2));
            o.End();
        }

        private void WriteMap(JsonOut o)
        {
            World w = World;
            o.Obj();
            o.Key("counties").Arr();
            // «Гарь» first year, «пепелище» after (16 §1.10, K-04): from the burnt rows of the raids; smoke where a raid pillages now.
            var burnt = new Dictionary<int, int>();
            foreach (MK.Sim.War.BurntRow b in w.Wars.Ext.Attack.Burnt)
            {
                if (b.Until >= w.Date)
                {
                    burnt[b.County.Index] = w.Date - b.Since < 365 ? 2 : 1;
                }
            }

            foreach (MK.Sim.War.RaidRow r in w.Wars.Ext.Raids)
            {
                if ((r.Phase == MK.Sim.War.RaidPhase.Pillaging || r.Phase == MK.Sim.War.RaidPhase.Packing) && !r.Target.IsNone)
                {
                    burnt[r.Target.Index] = 3;
                }
            }

            foreach (CountyId c in w.Counties)
            {
                CharacterId holder = WarQueries.CountyHolder(w, c);
                CountyWarRow cw = w.Wars.PeekCounty(c.Index);
                o.Obj().Prop("id", CountyKey(c)).Prop("realm", RealmKey(holder)).Prop("holder", H(holder.Packed))
                    .Prop("mine", InMyRealm(holder)).Prop("domain", holder == Player)
                    .Prop("vassal", !holder.IsNone && !w.Characters.Get(holder).Liege.IsNone)
                    .Prop("dev", w.Counties.Get(c).Development);
                if (!cw.Occupier.IsNone)
                {
                    o.Prop("occ", RealmKey(cw.Occupier));
                }

                if (!cw.SiegeWar.IsNone && !cw.Besieger.IsNone)
                {
                    o.Key("siege").Obj().Prop("p", cw.SiegeProgress, 2).Prop("fork", cw.ForkReached && !cw.ForkResolved).Prop("mine", cw.Besieger == Player).Prop("by", RealmKey(cw.Besieger)).End();
                }

                // V-06 (play/fix): the county the Treasurer develops shows a rising arrow of «Обжитость».
                if (w.Rulers.Contains(Player))
                {
                    CouncilSeat t = w.Rulers.Get(Player).Treasurer;
                    if (t.Task == CouncilTask.Develop && t.Target == c && !t.Member.IsNone)
                    {
                        o.Prop("devUp", true);
                    }
                }

                // V-11: a river blocked by an army standing here.
                List<MK.Sim.War.RiverBlockRow> blocks = w.Wars.Ext.Attack.Blocks;
                for (int bi = 0; bi < blocks.Count; bi++)
                {
                    if (blocks[bi].County == c)
                    {
                        o.Prop("blocked", true);
                        break;
                    }
                }

                if (burnt.TryGetValue(c.Index, out int stage))
                {
                    o.Prop("burnt", stage >= 2).Prop("ashes", stage == 1).Prop("pillage", stage == 3);
                }

                o.End();
            }

            o.End();
            o.Key("armies").Arr();
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                int raid = RaidIndex(id);
                CountyId dest = raid >= 0 ? w.Wars.Ext.Raids[raid].Target : Destination(a);
                if (raid >= 0 && w.Wars.Ext.Raids[raid].Phase == MK.Sim.War.RaidPhase.Home)
                {
                    dest = w.Wars.Ext.Raids[raid].Home;
                }

                o.Obj().Prop("id", H(id.Packed)).Prop("owner", H(a.Owner.Packed)).Prop("ownerName", Name(a.Owner)).Prop("realm", RealmKey(a.Owner))
                    .Prop("rel", Relation(a.Owner)).Prop("men", a.Men).Prop("state", a.State.ToString()).Prop("stateText", Ru.ArmyState(a.State))
                    .Prop("loc", CountyKey(a.Location)).Prop("next", a.NextCounty.IsNone ? null : CountyKey(a.NextCounty))
                    .Prop("t", a.NextCounty.IsNone || a.StepDays <= Fx.Zero ? Fx.Zero : Fx.Clamp(a.StepProgress / a.StepDays, Fx.Zero, Fx.One), 2)
                    .Prop("order", a.Order.ToString()).Prop("raid", raid >= 0);
                if (a.State == ArmyState.Mustering)
                {
                    o.Prop("readyIn", Math.Max(0, a.ReadyOn.Days - w.Date.Days));
                }

                if (!dest.IsNone && dest != a.Location)
                {
                    CountyId from = a.NextCounty.IsNone ? a.Location : a.NextCounty;
                    List<CountyId> path = PathTo(from, dest, out _);
                    o.Key("path").Arr();
                    foreach (CountyId c in path)
                    {
                        o.Str(CountyKey(c));
                    }

                    o.End();
                }

                o.End();
            }

            o.End();
            o.Key("wars").Arr();
            foreach (WarId id in w.Wars.Wars)
            {
                WarRow row = w.Wars.Wars.Get(id);
                WarSide side = WarQueries.SideOf(w, id, Player);
                o.Obj().Prop("id", H(id.Packed)).Prop("attacker", Name(row.Attacker)).Prop("defender", Name(row.Defender))
                    .Prop("attackerRealm", RealmKey(row.Attacker)).Prop("defenderRealm", RealmKey(row.Defender))
                    .Prop("mine", side != WarSide.None).Prop("lead", row.Attacker == Player || row.Defender == Player)
                    .Prop("cb", Ru.Cb(row.CasusBelli));
                if (side != WarSide.None && Rules != null)
                {
                    o.Prop("score", WarDiplomacy.ScoreFor(w, Rules, id, side), 0);
                }

                o.End();
            }

            o.End();
            o.End();
        }

        private void WriteAlerts(JsonOut o)
        {
            World w = World;
            var list = new List<Alert>();
            if (Rules != null && w.Characters.Contains(Player))
            {
                foreach (ArmyId id in w.Armies)
                {
                    ArmyRow a = w.Armies.Get(id);
                    int raid = RaidIndex(id);
                    if (raid >= 0)
                    {
                        RaidRow r = w.Wars.Ext.Raids[raid];
                        if (r.Phase == RaidPhase.Out && MyCounty(r.Target))
                        {
                            int eta = EtaDays(id);
                            list.Add(new Alert(0, "raid", "red", "Набег", "Ватага " + Ru.Men(a.Men) + " → " + CountyName(r.Target) + (eta >= 0 ? ", ≈ " + Ru.Days(eta) : string.Empty), "raid", H(id.Packed), eta >= 0 ? eta : 0));
                        }

                        continue;
                    }

                    if (a.Owner != Player && Relation(a.Owner) == "enemy" && MyCounty(a.Location))
                    {
                        list.Add(new Alert(1, "enemy", "red", "Враг на нашей земле", Name(a.Owner) + ": " + Ru.Men(a.Men) + " в " + CountyName(a.Location), "army", H(id.Packed), a.Men));
                    }
                }

                foreach (CountyId c in w.Counties)
                {
                    CountyWarRow cw = w.Wars.PeekCounty(c.Index);
                    if (cw.SiegeWar.IsNone || cw.Besieger.IsNone)
                    {
                        continue;
                    }

                    if (cw.Besieger == Player && cw.ForkReached && !cw.ForkResolved)
                    {
                        list.Add(new Alert(2, "fork", "purple", "Развилка осады", CountyName(c) + ": штурм, ожидание или подкуп", "siege", CountyKey(c), (cw.SiegeProgress * 100).RoundToInt()));
                    }
                    else if (MyCounty(c) && !InMyRealm(cw.Besieger))
                    {
                        list.Add(new Alert(1, "besieged", "red", "Осада", CountyName(c) + " в осаде: " + (cw.SiegeProgress * 100).RoundToInt().ToString(System.Globalization.CultureInfo.InvariantCulture) + " %", "county", CountyKey(c), (cw.SiegeProgress * 100).RoundToInt()));
                    }
                    else if (cw.Besieger == Player)
                    {
                        list.Add(new Alert(4, "siege", "yellow", "Наша осада", CountyName(c) + ": " + (cw.SiegeProgress * 100).RoundToInt().ToString(System.Globalization.CultureInfo.InvariantCulture) + " %", "siege", CountyKey(c), (cw.SiegeProgress * 100).RoundToInt()));
                    }
                }

                foreach (WarId id in w.Wars.Wars)
                {
                    WarSide side = WarQueries.SideOf(w, id, Player);
                    if (side == WarSide.None)
                    {
                        continue;
                    }

                    WarRow row = w.Wars.Wars.Get(id);
                    Fx score = WarDiplomacy.ScoreFor(w, Rules, id, side);
                    CharacterId enemy = side == WarSide.Attacker ? row.Defender : row.Attacker;
                    bool raised = false;
                    foreach (ArmyId a in w.Armies)
                    {
                        raised |= w.Armies.Get(a).Owner == Player;
                    }

                    if (!raised && (row.Attacker == Player || row.Defender == Player))
                    {
                        list.Add(new Alert(1, "raise", "orange", "Войско не собрано", "Война с " + Name(enemy) + ": созовите знамёна", "levy", H(id.Packed), 0));
                    }

                    list.Add(new Alert(score >= Rules.ScoreOffer ? 3 : 2, "war", score >= Rules.ScoreOffer ? "green" : "orange", "Война", "Враг — " + Name(enemy) + ", перевес " + score.ToString(0) + " %", "war", H(id.Packed), score.RoundToInt()));
                }

                foreach (ArmyId id in w.Armies)
                {
                    ArmyRow a = w.Armies.Get(id);
                    if (a.Owner == Player && a.State == ArmyState.Mustering)
                    {
                        list.Add(new Alert(4, "muster", "yellow", "Сбор войска", CountyName(a.Location) + ": ещё " + Ru.Days(Math.Max(0, a.ReadyOn.Days - w.Date.Days)), "army", H(id.Packed), Math.Max(0, a.ReadyOn.Days - w.Date.Days)));
                    }
                }

                if (w.Rulers.Contains(Player) && w.Rulers.Get(Player).DebtStage != DebtStage.None)
                {
                    list.Add(new Alert(2, "debt", "orange", "Долги", "Казна в долгах: " + w.Rulers.Get(Player).Gold.ToString(0), "treasury", string.Empty, 0));
                }
            }

            list.Sort((a, b) => a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : string.CompareOrdinal(a.Id + a.Target, b.Id + b.Target));
            o.Arr();
            for (int i = 0; i < list.Count && i < 6; i++)
            {
                Alert a = list[i];
                o.Obj().Prop("id", a.Id).Prop("level", a.Level).Prop("title", a.Title).Prop("text", a.Text).Prop("sheet", a.Sheet).Prop("target", a.Target).Prop("n", a.N).End();
            }

            o.End();
        }

        private readonly struct Alert
        {
            public Alert(int priority, string id, string level, string title, string text, string sheet, string target, int n)
            {
                Priority = priority;
                Id = id;
                Level = level;
                Title = title;
                Text = text;
                Sheet = sheet;
                Target = target;
                N = n;
            }

            public int Priority { get; }

            public string Id { get; }

            public string Level { get; }

            public string Title { get; }

            public string Text { get; }

            public string Sheet { get; }

            public string Target { get; }

            public int N { get; }
        }
    }
}
