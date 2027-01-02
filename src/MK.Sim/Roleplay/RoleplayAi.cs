using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// Personal moves of AI characters by nature (18 §10.2–§10.5, R7): each full-detail adult acts on the day
    /// <c>1 + Index % 28</c> of a month, at most once a month; ambitious kin plot, the pious clergy ask, rivals undermine, the
    /// sociable befriend, the generous give. Requests to the player ≤ 1 per 2 years per person and ≤ 3 a year; hostile schemes
    /// ≤ 1 per 3 years per person and of one kind against one person ≤ 1 per 10 years, ≤ 2 at a time against the player; «Устранить» ≤ 1 per 25 years.
    /// </summary>
    public static class RoleplayAi
    {
        /// <summary>Cooldown ids (18 §18.2 style: 900+).</summary>
        public const ushort CdMove = 900, CdAsk = 901, CdHostile = 902, CdPlotted = 903;

        /// <summary>Score of a plot whose ambition is just at the threshold (18 §10.5: 50 − 10).</summary>
        private const int PlotScore = 40;

        /// <summary>R7 daily.</summary>
        public static void Daily(World w)
        {
            int day = w.Date.Day;
            if (day > 28)
            {
                return;
            }

            CharacterId ruler = Rp.Ruler(w);
            List<PersonalityRow> rows = w.Roleplay.Personality;
            RpCircle? circle = null;
            for (int i = 0; i < rows.Count; i++)
            {
                PersonalityRow p = rows[i];
                if (p.Detail != RpDetail.Full || 1 + (int)(p.Char.Index % 28) != day || p.Char == ruler || !Rp.Living(w, p.Char) || !Rp.Adult(w, p.Char) || p.Count == 0)
                {
                    continue;
                }

                if (w.Roleplay.CooldownUntil(p.Char, CharacterId.None, CdMove) > w.Date)
                {
                    continue;
                }

                circle ??= ruler.IsNone ? new RpCircle() : RpCircle.Of(w, ruler);
                Act(w, p.Char, ruler, circle);
            }
        }

        private static void Act(World w, CharacterId me, CharacterId ruler, RpCircle circle)
        {
            int[] ax = Rp.Axes(w, me);
            Rng rng = Rng.For(w.Seed, Rp.StreamAi, me.Packed, (ulong)w.Date.Days);
            AiMove best = AiMove.None;
            RoleplayRules rules = Spies.Rules(w);
            int bestScore = rules.MoveThreshold;
            CharacterId bestTarget = CharacterId.None;
            CharacterId third = CharacterId.None;
            ref CharacterRow r = ref w.Characters.Get(me);
            CharacterId liege = r.Liege;

            void Consider(AiMove m, int score, CharacterId target, CharacterId th)
            {
                score += rng.NextInt(21) - 10;
                if (!target.IsNone && score > bestScore)
                {
                    best = m;
                    bestScore = score;
                    bestTarget = target;
                    third = th;
                }
            }

            // Enemies: the strongest grudge among rivals and nemeses.
            CharacterId enemy = CharacterId.None;
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if ((b.A == me || b.B == me) && (b.Kind == Rp.Rival || b.Kind == Rp.Nemesis) && Rp.Living(w, b.Other(me)))
                {
                    enemy = b.Other(me);
                    if (b.Kind == Rp.Nemesis)
                    {
                        break;
                    }
                }
            }

            bool hostileFree = w.Roleplay.CooldownUntil(me, CharacterId.None, CdHostile) <= w.Date && !HasScheme(w, me, true);
            if (!enemy.IsNone && hostileFree && Rp.Adult(w, enemy))
            {
                int s = ax[TraitCatalog.Vengefulness] + ax[TraitCatalog.Cruelty] / 2 - ax[TraitCatalog.Honour] / 2 + 20;
                CharacterId c3 = w.Characters.Get(enemy).Liege;
                if (Rp.Living(w, c3) && c3 != me && (enemy != ruler || PlayerOpen(w, ruler, rules)) && Fresh(w, me, enemy, SchemeKinds.Undermine))
                {
                    Consider(AiMove.Undermine, s, enemy, c3);
                }

                if (!Rp.Clergy(w, enemy) && enemy != ruler && Rp.Depth(w, me, "tr.pitiless") > 0 && (Rp.Depth(w, me, "tr.sly") > 0 || Rp.Depth(w, me, "tr.irascible") > 0)
                    && Rp.Depth(w, me, "tr.straight") == 0 && Rp.Depth(w, me, "tr.devout") < 2 && (w.Roleplay.LastEliminate.Days == 0 || w.Roleplay.LastEliminate.AddYears(25) <= w.Date) && Fresh(w, me, enemy, SchemeKinds.Eliminate))
                {
                    Consider(AiMove.Eliminate, ax[TraitCatalog.Cruelty] + ax[TraitCatalog.Vengefulness] - 20, enemy, CharacterId.None);
                }

                // The player's ruler has the same rest from searches as from the other plots (20 §6.4 п. 5).
                if (Rp.Depth(w, me, "tr.sly") > 0 && (enemy != ruler || PlayerOpen(w, ruler, rules)) && Fresh(w, me, enemy, SchemeKinds.FindSecret))
                {
                    Consider(AiMove.FindSecret, 25 + ax[TraitCatalog.Rationality] / 2, enemy, CharacterId.None);
                }

                if (Rp.Depth(w, me, "tr.meek") > 0 || Rp.Depth(w, me, "tr.clement") > 0)
                {
                    Consider(AiMove.Reconcile, 20 + ax[TraitCatalog.Honour] / 2, enemy, CharacterId.None);
                }
            }

            // Ambition (§9.4): kin and vassals of the player's ruler reaching for the crown.
            if (Rp.Living(w, liege) && hostileFree && (liege != ruler || PlayerOpen(w, ruler, rules)) && !Secrets.Bridled(w, liege, me) && Fresh(w, me, liege, SchemeKinds.Conspiracy))
            {
                int amb = (ax[TraitCatalog.Greed] + ax[TraitCatalog.Boldness] - ax[TraitCatalog.Honour]) / 4;
                ref CharacterRow lr = ref w.Characters.Get(liege);
                if (!r.House.IsNone && r.House == lr.House)
                {
                    amb += 30;
                }

                if (r.PrimaryTitle.IsNone && Rp.Age(w, me) >= 20)
                {
                    amb += 20;
                }

                BondRow? kin = w.Roleplay.BondOf(me, liege, Rp.Kin);
                if (kin != null)
                {
                    amb -= kin.Tension / 2;
                }

                amb += -RoleplayOpinion.Total(w, me, liege) / 2;
                // The score counts from the threshold, so a lower one also makes the plot as likely as it was at the old one.
                int plot = liege == ruler ? rules.PlotAmbitionPlayer : rules.PlotAmbition;
                if (amb >= plot)
                {
                    Consider(AiMove.Conspiracy, amb - plot + PlotScore, liege, CharacterId.None);
                }
            }

            // Piety and requests to the player.
            if (!ruler.IsNone && circle.Contains(me) && w.Roleplay.CooldownUntil(me, CharacterId.None, CdAsk) <= w.Date && RequestsThisYear(w) < 2)
            {
                int ask = Rp.Clergy(w, me) ? ax[TraitCatalog.Zeal] + 15 : ax[TraitCatalog.Greed] / 2 + 10 + (r.PrimaryTitle.IsNone ? 10 : 0);
                Consider(AiMove.Ask, ask, ruler, CharacterId.None);
            }

            if (ax[TraitCatalog.Zeal] >= 30)
            {
                Consider(AiMove.Piety, ax[TraitCatalog.Zeal] - 10, me, CharacterId.None);
            }

            // Friendship and gifts.
            if (!HasScheme(w, me, false))
            {
                CharacterId friend = Kindred(w, me);
                if (!friend.IsNone)
                {
                    Consider(AiMove.Befriend, ax[TraitCatalog.Sociability] + 15, friend, CharacterId.None);
                }
            }

            if (Rp.Living(w, liege) && w.Rulers.Contains(me) && w.Rulers.Get(me).Gold > Fx.FromInt(100))
            {
                Consider(AiMove.Gift, -ax[TraitCatalog.Greed] / 2 + 10, liege, CharacterId.None);
            }

            if (best == AiMove.None)
            {
                return;
            }

            Do(w, me, best, bestTarget, third, ruler);
        }

        private static void Do(World w, CharacterId me, AiMove move, CharacterId target, CharacterId third, CharacterId ruler)
        {
            bool done = false;
            switch (move)
            {
                case AiMove.Undermine:
                    done = SchemeSystem.Start(w, me, target, third, SchemeKinds.Undermine) == null;
                    break;
                case AiMove.FindSecret:
                    done = SchemeSystem.Start(w, me, target, CharacterId.None, SchemeKinds.FindSecret) == null;
                    break;
                case AiMove.Eliminate:
                    done = SchemeSystem.Start(w, me, target, CharacterId.None, SchemeKinds.Eliminate) == null;
                    break;
                case AiMove.Conspiracy:
                    done = SchemeSystem.Start(w, me, target, CharacterId.None, SchemeKinds.Conspiracy) == null;
                    break;
                case AiMove.Befriend:
                    done = SchemeSystem.Start(w, me, target, CharacterId.None, SchemeKinds.Befriend) == null;
                    break;
                case AiMove.Reconcile:
                {
                    BondRow? b = w.Roleplay.BondOf(me, target, Rp.Rival);
                    if (b != null && RoleplayOpinion.Total(w, target, me) > -40)
                    {
                        w.Roleplay.Bonds.Remove(b);
                        Rp.AddMemory(w, target, me, MemoryKinds.K("reconciled"));
                        done = true;
                    }

                    break;
                }

                case AiMove.Gift:
                    w.Rulers.Get(me).Gold -= Fx.FromInt(25);
                    if (w.Rulers.Contains(target))
                    {
                        w.Rulers.Get(target).Gold += Fx.FromInt(25);
                    }

                    Rp.AddMemory(w, target, me, MemoryKinds.K("gift"));
                    if (target == ruler)
                    {
                        w.RpLog.Toast(w.Date, "gift", Rp.NameOf(w, me) + " прислал вам дар", me);
                    }

                    done = true;
                    break;
                case AiMove.Piety:
                    if (w.Rulers.Contains(me))
                    {
                        w.Rulers.Get(me).Piety += Fx.FromInt(10);
                    }

                    Rp.Relieve(w, me, 10);
                    done = true;
                    break;
                case AiMove.Ask:
                    w.Roleplay.Petitions.RemoveAll(x => x.Who == me);
                    w.Roleplay.Petitions.Add(new PetitionRow { Who = me, Move = (byte)AiMove.Ask, Until = w.Date.AddDays(180) });
                    w.Roleplay.Petitions.Sort((a, b) => a.Who.CompareTo(b.Who));
                    w.Roleplay.SetCooldown(me, CharacterId.None, CdAsk, w.Date.AddYears(2));
                    w.RpLog.Metrics.AiRequests++;
                    bool cleric = Rp.Clergy(w, me);
                    w.RpLog.Toast(w.Date, "occasion", Rp.NameOf(w, me) + (cleric ? " просит дара для обители" : " просит милости: земли или серебра"), me, cleric ? "gift" : "task");
                    done = true;
                    break;
            }

            if (!done)
            {
                return;
            }

            w.RpLog.Metrics.AiMoves++;
            w.Roleplay.SetCooldown(me, CharacterId.None, CdMove, w.Date.AddDays(30));
            if (move == AiMove.Undermine || move == AiMove.Conspiracy || move == AiMove.FindSecret || move == AiMove.Eliminate)
            {
                w.Roleplay.SetCooldown(me, CharacterId.None, CdHostile, w.Date.AddYears(Spies.Rules(w).HostileCooldownYears));
                w.Roleplay.SetCooldown(me, target, (ushort)(300 + KindOf(move)), w.Date.AddYears(Spies.Rules(w).SameTargetYears));
                if (target == ruler)
                {
                    w.Roleplay.SetCooldown(ruler, CharacterId.None, CdPlotted, w.Date.AddMonths(Spies.Rules(w).AgainstPlayerGapMonths));
                }
            }
        }

        // The kind of the scheme a hostile move starts.
        private static int KindOf(AiMove move)
            => move == AiMove.Undermine ? SchemeKinds.Undermine : move == AiMove.FindSecret ? SchemeKinds.FindSecret : move == AiMove.Eliminate ? SchemeKinds.Eliminate : SchemeKinds.Conspiracy;

        // The same man does not try the same thing against the same person year after year (roleplay.yaml same_target_years).
        private static bool Fresh(World w, CharacterId me, CharacterId target, int kind)
            => w.Roleplay.CooldownUntil(me, target, (ushort)(300 + kind)) <= w.Date;

        private static bool HasScheme(World w, CharacterId me, bool hostile)
        {
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Owner == me && SchemeKinds.IsHostile(s.Kind) == hostile)
                {
                    return true;
                }
            }

            return false;
        }

        // Whether one more hostile scheme may start against the player's ruler (20 §6.4 п. 5): not too many at once, not one after another.
        private static bool PlayerOpen(World w, CharacterId ruler, RoleplayRules rules)
            => AgainstPlayer(w) < rules.AgainstPlayerMax && w.Roleplay.CooldownUntil(ruler, CharacterId.None, CdPlotted) <= w.Date;

        private static int AgainstPlayer(World w)
        {
            CharacterId ruler = Rp.Ruler(w);
            int n = 0;
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Target == ruler && SchemeKinds.IsHostile(s.Kind))
                {
                    n++;
                }
            }

            return n;
        }

        private static int RequestsThisYear(World w)
        {
            int n = 0;
            foreach (CooldownRow c in w.Roleplay.Cooldowns)
            {
                if (c.What == CdAsk && c.Until.AddYears(-2).Year == w.Date.Year)
                {
                    n++;
                }
            }

            return n;
        }

        // Someone at the same court with a shared trait and no bond yet (sorted by id; the first).
        private static CharacterId Kindred(World w, CharacterId me)
        {
            CharacterId court = LifeRules.CourtOf(w, me);
            PersonalityRow? mp = w.Roleplay.PersonalityOf(me);
            if (mp == null)
            {
                return CharacterId.None;
            }

            foreach (PersonalityRow p in w.Roleplay.Personality)
            {
                if (p.Char == me || p.Detail != RpDetail.Full || !Rp.Living(w, p.Char) || !Rp.Adult(w, p.Char) || LifeRules.CourtOf(w, p.Char) != court)
                {
                    continue;
                }

                for (int s = 0; s < 3; s++)
                {
                    if (mp.Trait[s] != PersonalityRow.NoTrait && p.SlotOf(mp.Trait[s]) >= 0 && Rp.AnyBond(w, me, p.Char) == null
                        && w.Roleplay.CooldownUntil(me, p.Char, (ushort)(300 + SchemeKinds.Befriend)) <= w.Date)
                    {
                        return p.Char;
                    }
                }
            }

            return CharacterId.None;
        }
    }
}
