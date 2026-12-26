using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Commands;
using MK.Sim.State;
using MK.Sim.Time;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// The role-play layer in the tick (18 §14.3): R9 and R7 daily, R2 R4 R5 R6 R8 monthly (after the «Вести» engine), R1 R3
    /// yearly; the price of commands of the bus is applied by <see cref="AfterCommand"/> from the command phase. Silent when
    /// <see cref="World.RoleplayEnabled"/> is false.
    /// </summary>
    public sealed class RoleplaySystem : IDailySystem, IMonthlySystem, IYearlySystem
    {
        /// <summary>Cooldown id of the integrity frequency of a command tag (18 §18.2: 200 + tag index).</summary>
        public const int TagCooldownBase = 200;

        /// <inheritdoc/>
        public string Name => "roleplay";

        /// <inheritdoc/>
        public void RunDaily(World world, in TickContext ctx)
        {
            if (world is null || !world.RoleplayEnabled)
            {
                return;
            }

            Reigns.Check(world);
            RoleplayAi.Daily(world);
        }

        /// <inheritdoc/>
        public void RunMonthly(World world, in TickContext ctx)
        {
            if (world is null || !world.RoleplayEnabled)
            {
                return;
            }

            Education.Monthly(world);
            Discord.Monthly(world);
            VowSystem.Monthly(world);
            SchemeSystem.Monthly(world);
            Spies.Monthly(world);
            CourtEventDirector.Monthly(world, ctx.Balance);
        }

        /// <inheritdoc/>
        public void RunYearly(World world, in TickContext ctx)
        {
            if (world is null || !world.RoleplayEnabled)
            {
                return;
            }

            DetailLevels.Recompute(world);
            MemoryTable.Yearly(world);
            Discord.Yearly(world);
            Secrets.Cleanup(world);
        }

        /// <summary>
        /// Price of a command of the bus for its author (18 §3.6): tags of <see cref="ActTags.Of(Command, World)"/>, each tag counted
        /// for integrity and experience at most once per 90 days.
        /// </summary>
        public static void AfterCommand(World w, Command c, ulong tags)
        {
            if (w is null || c is null || tags == 0 || c.Author != Rp.Ruler(w))
            {
                return;
            }

            ulong allowed = 0;
            for (int bit = 0; bit < 64; bit++)
            {
                ulong m = 1UL << bit;
                if ((tags & m) == 0)
                {
                    continue;
                }

                if (w.Roleplay.CooldownUntil(c.Author, CharacterId.None, (ushort)(TagCooldownBase + bit)) > w.Date)
                {
                    continue;
                }

                allowed |= m;
                w.Roleplay.SetCooldown(c.Author, CharacterId.None, (ushort)(TagCooldownBase + bit), w.Date.AddDays(90));
            }

            if (allowed != 0)
            {
                ActCost.Apply(w, c.Author, ActCost.ForTags(w, c.Author, allowed, false, ActCost.DeedKind.Command));
            }
        }
    }

    /// <summary>R1: the full-detail set (18 §1.1): the player's house, court, vassals, clergy, then historical persons; budget 400.</summary>
    public static class DetailLevels
    {
        /// <summary>Recomputes the detail of every personality row.</summary>
        public static void Recompute(World w)
        {
            CharacterId ruler = Rp.Ruler(w);
            var chosen = new List<CharacterId>();
            if (!ruler.IsNone)
            {
                chosen.Add(ruler);
                RpCircle c = RpCircle.Of(w, ruler);
                AddAll(chosen, c.House);
                AddAll(chosen, c.Court);
                AddAll(chosen, c.Vassals);
                AddAll(chosen, c.Clergy);
                AddAll(chosen, c.Guests);
            }

            // Historical persons with data keep the full model while alive.
            foreach (PersonalityRow p in w.Roleplay.Personality)
            {
                if (chosen.Count >= Rp.FullBudget)
                {
                    break;
                }

                if (Rp.Living(w, p.Char) && w.RpContent.Find(w.Characters.Get(p.Char).ContentKey) != null && !chosen.Contains(p.Char))
                {
                    chosen.Add(p.Char);
                }
            }

            if (chosen.Count > Rp.FullBudget)
            {
                chosen.RemoveRange(Rp.FullBudget, chosen.Count - Rp.FullBudget);
            }

            chosen.Sort((a, b) => a.CompareTo(b));
            foreach (PersonalityRow p in w.Roleplay.Personality)
            {
                bool full = chosen.BinarySearch(p.Char, Comparer<CharacterId>.Create((a, b) => a.CompareTo(b))) >= 0;
                p.Detail = full ? RpDetail.Full : RpDetail.Simple;
                if (full)
                {
                    w.Roleplay.EnsureInner(p.Char);
                }
            }
        }

        private static void AddAll(List<CharacterId> into, List<CharacterId> from)
        {
            foreach (CharacterId c in from)
            {
                if (into.Count >= Rp.FullBudget)
                {
                    return;
                }

                if (!into.Contains(c))
                {
                    into.Add(c);
                }
            }
        }
    }

    /// <summary>R3 yearly: memories that faded away, drift of thread tension, expired regards and cooldowns, rows of the dead.</summary>
    public static class MemoryTable
    {
        /// <summary>Yearly cleanup.</summary>
        public static void Yearly(World w)
        {
            RoleplayState s = w.Roleplay;
            GameDate d = w.Date;
            s.Memories.RemoveAll(m => !Rp.Living(w, m.Holder) || (m.Class != MemoryClass.Eternal && Rp.MemoryValue(w, m, d) == 0));
            foreach (BondRow b in s.Bonds)
            {
                if (b.Tension > b.Start)
                {
                    b.Tension = (short)Math.Max(b.Start, b.Tension - 2);
                }
                else if (b.Tension < b.Start)
                {
                    b.Tension = (short)Math.Min(b.Start, b.Tension + 2);
                }
            }

            s.Bonds.RemoveAll(b => !Rp.Living(w, b.A) && !Rp.Living(w, b.B));
            s.Regards.RemoveAll(r => r.Until < d || !Rp.Living(w, r.From));
            s.Cooldowns.RemoveAll(c => c.Until < d);
            s.Inner.RemoveAll(r => !Rp.Living(w, r.Char) && r.Char != s.Reign.Ruler);
            s.ChildWeights.RemoveAll(r => !Rp.Living(w, r.Char));
            s.Petitions.RemoveAll(p => p.Until < d);

            // Simple rows of the dead are of no use (no annals, no memories); the full ones stay for the chronicle.
            s.Personality.RemoveAll(p => p.Detail == RpDetail.Simple && !Rp.Living(w, p.Char) && w.Characters.Contains(p.Char) && w.Characters.Get(p.Char).ContentKey == 0);

            // «Новый правитель» fades by one a year.
            foreach (RegardRow r in s.Regards)
            {
                if (r.Kind == (byte)RegardKind.NewRuler && r.Value < 0)
                {
                    r.Value++;
                }
            }

            Rivalries(w);
        }

        // Rivals and friends at the same court arise from opinion (18 §10.5 limits: one new bond a year per person).
        private static void Rivalries(World w)
        {
            CharacterId ruler = Rp.Ruler(w);
            if (ruler.IsNone)
            {
                return;
            }

            List<CharacterId> all = RpCircle.Of(w, ruler).All();
            var got = new List<CharacterId>();
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                {
                    CharacterId a = all[i];
                    CharacterId b = all[j];
                    if (got.Contains(a) || got.Contains(b) || !Rp.Adult(w, a) || !Rp.Adult(w, b) || Rp.AnyBond(w, a, b) != null)
                    {
                        continue;
                    }

                    int ab = RoleplayOpinion.Total(w, a, b);
                    int ba = RoleplayOpinion.Total(w, b, a);
                    if (ab <= -30 && ba <= -30)
                    {
                        Rp.AddBond(w, a, b, Rp.Rival, -30, Rp.ArcIndex("rivals"), 1);
                        got.Add(a);
                        got.Add(b);
                    }
                }
            }
        }
    }

    /// <summary>R9: a new ruler of the player's line (18 §9.5): memories pass, «Память двора», «Новый правитель», integrity 50, schemes close.</summary>
    public static class Reigns
    {
        /// <summary>Checks for a new ruler of the player's line (daily).</summary>
        public static void Check(World w)
        {
            CharacterId now = Rp.Ruler(w);
            RpReign reign = w.Roleplay.Reign;
            if (now.IsNone || now == reign.Ruler)
            {
                return;
            }

            CharacterId old = reign.Ruler;
            reign.Number++;
            reign.Ruler = now;
            reign.Start = w.Date;
            reign.Predecessor = old;
            reign.VowChosen = false;
            reign.MemoryOfPredecessor = false;
            w.Roleplay.Director.LastCourtEvent = w.Date;
            if (w.Roleplay.PersonalityOf(now) == null)
            {
                Education.Create(w, now, false);
            }

            DetailLevels.Recompute(w);
            InnerRow inner = w.Roleplay.EnsureInner(now);
            inner.Integrity = 50;
            if (old.IsNone)
            {
                w.RpLog.Annal(w.Date, now, now, Rp.NameOf(w, now) + (w.Characters.Get(now).IsFemale ? " открыла" : " открыл") + " летопись рода", false, false, 1, 0, reign.Number);
                return;
            }

            Inherit(w, old, now);
            w.RpLog.Annal(w.Date, now, now, Rp.NameOf(w, now) + (w.Characters.Get(now).IsFemale ? " приняла" : " принял") + " власть над родом", false, false, 3, 0, reign.Number);
            w.RpLog.Toast(w.Date, "who_now", "Кто вы теперь: " + Rp.NameOf(w, now), now);
        }

        private static void Inherit(World w, CharacterId old, CharacterId now)
        {
            RoleplayState s = w.Roleplay;
            GameDate d = w.Date;

            // Memories about the predecessor become memories about the heir by Inherit (in a list copy: insertion reorders).
            var add = new List<MemoryRow>();
            foreach (MemoryRow m in s.Memories)
            {
                if (m.Subject != old || m.Inherit == 0 || m.Holder == now || !Rp.Living(w, m.Holder))
                {
                    continue;
                }

                int v = m.Valence * m.Inherit / 100;
                if (v != 0)
                {
                    add.Add(new MemoryRow { Holder = m.Holder, Subject = now, Kind = m.Kind, Valence = (sbyte)v, Date = m.Date, Class = m.Class, Inherit = m.Inherit, County = m.County, Inherited = true, SrcEvent = m.SrcEvent, SrcOption = m.SrcOption, SrcTerm = m.SrcTerm });
                }
            }

            foreach (MemoryRow m in add)
            {
                s.InsertMemory(m);
            }

            // «Память двора» and «Новый правитель» (10 years).
            RpCircle c = RpCircle.Of(w, now);
            foreach (CharacterId x in c.All())
            {
                if (!Rp.Adult(w, x))
                {
                    continue;
                }

                int op = RoleplayOpinion.Total(w, x, old);
                if (op >= 50)
                {
                    s.SetRegard(x, now, RegardKind.FatherMemory, 10, d.AddYears(10));
                }
                else if (op <= -20)
                {
                    s.SetRegard(x, now, RegardKind.FatherShadow, -10, d.AddYears(10));
                }
            }

            foreach (CharacterId x in c.Vassals)
            {
                s.SetRegard(x, now, RegardKind.NewRuler, -10, d.AddYears(10));
            }

            s.Reign.MemoryOfPredecessor = true;

            // Schemes of the dead close; secrets he knew pass as knowledge; hooks do not.
            s.Schemes.RemoveAll(x => x.Owner == old || x.Target == old);
            foreach (SecretRow sec in s.Secrets)
            {
                if (sec.IsKnownBy(old))
                {
                    sec.AddKnower(now);
                }
            }

            s.Hooks.RemoveAll(h => h.Holder == old);
            VowRow? vow = s.VowOf(old);
            if (vow != null && vow.State == VowState.Active)
            {
                vow.State = VowState.Fate;
                VowDef? v = VowCatalog.Find(vow.Vow);
                w.RpLog.Annal(d, now, old, Rp.NameOf(w, old) + " не успел исполнить Зарок «" + (v?.NameRu ?? "?") + "»", false, false, 2, 0, s.Reign.Number);
            }
        }
    }

    /// <summary>Set-up of the role-play layer when a world is loaded (18 §18.3).</summary>
    public static class RoleplaySetup
    {
        /// <summary>Turns the layer on: content, personalities of everyone alive, data threads and extra traits, detail levels.</summary>
        public static void Enable(World w, RoleplayContent content)
        {
            if (w is null || content is null)
            {
                throw new ArgumentNullException(w is null ? nameof(w) : nameof(content));
            }

            w.RoleplayEnabled = true;
            w.RpContent = content;
            foreach (CharacterId c in w.Characters)
            {
                if (w.Characters.Get(c).IsAlive && w.Roleplay.PersonalityOf(c) == null)
                {
                    Education.Create(w, c, true);
                }
            }

            Education.StartingThreads(w, true);
            DetailLevels.Recompute(w);
        }
    }
}
