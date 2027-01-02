using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    public sealed partial class WarExt
    {
        private static readonly CasusBelli[] AiOrder =
        {
            CasusBelli.Retaliation, CasusBelli.DeJure, CasusBelli.Claim, CasusBelli.HolyWar, CasusBelli.Conquest, CasusBelli.Subjugation,
        };

        /// <summary>Temperament of a ruler (05 §21.1 without traits [ИГРА]): martial, diplomacy, raider culture and a stable personal jitter.</summary>
        public Fx Temperament(World world, CharacterId id)
        {
            ref CharacterRow c = ref world.Characters.Get(id);
            Fx t = _x.TempBase + (_x.TempMartial * (c.Martial - 10)) + (_x.TempDiplomacy * (c.Diplomacy - 10));
            if (IsRaiderCulture(c))
            {
                t += _x.TempRaider;
            }

            Rng rng = Rng.For(world.Seed, StreamTemper, id.Packed);
            t += rng.NextFx(-_x.TempJitter, _x.TempJitter);
            return Clamp(t, _x.TempMin, _x.TempMax);
        }

        private bool IsRaiderCulture(in CharacterRow c)
            => (c.Culture > 0 && c.Culture <= 62 && (_x.RaidCultureMask & (1L << c.Culture)) != 0)
            || (c.Faith > 0 && c.Faith <= 62 && (_x.RaidFaithMask & (1L << c.Faith)) != 0);

        private int AttackerWars(World world, CharacterId id, out int total)
        {
            int atk = 0;
            total = 0;
            foreach (WarId w in world.Wars.Wars)
            {
                WarSide s = world.Wars.DirectSide(w, id);
                if (s != WarSide.None)
                {
                    total++;
                    atk += s == WarSide.Attacker && world.Wars.Wars.Get(w).Attacker == id ? 1 : 0;
                }
            }

            return atk;
        }

        private Fx AlliedStrength(World world, CharacterId id)
        {
            Fx s = Fx.Zero;
            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Alliances.Count; i++)
            {
                AllianceRecord al = e.Alliances[i];
                CharacterId p = al.A == id ? al.B : al.B == id ? al.A : CharacterId.None;
                if (!p.IsNone && WarQueries.IsLiving(world, p))
                {
                    s += Mobilization.FullStrength(world, Bal, _rules, p);
                }
            }

            return s * _x.AiAllyWeight;
        }

        private void AiMonthly(World world)
        {
            Leaders(world);
            int monthIdx = (world.Date.Year * 12) + world.Date.Month;
            _scratchA.Clear();
            _scratchA.AddRange(_leaders);
            AddFreeVassals(world, _scratchA);
            for (int i = 0; i < _scratchA.Count; i++)
            {
                CharacterId r = _scratchA[i];
                if (!WarQueries.IsLiving(world, r) || (world.Characters.Get(r).Flags & CharacterFlags.Player) != 0 || IsHostLeader(world, r))
                {
                    continue;
                }

                int tier = Math.Min(TierOf(world, r), _x.AiEvalMonths.Length - 1);
                int every = Math.Max(1, _x.AiEvalMonths[tier]);
                if ((monthIdx + r.Index) % every != 0)
                {
                    continue;
                }

                AiConsider(world, r, tier);
            }

            if (_x.RevoltEnabled)
            {
                AiRevolts(world);
            }

            AiFieldWorks(world);
        }

        // 22 §6.7, 24 §4.2: a ruler in danger — at war, with the Great Army near or a strong foreign neighbour at the border — digs
        // малые работы, the capital first, by the orders and the prices of the player.
        private void AiFieldWorks(World world)
        {
            MK.Sim.Works.WorksRules w = Bal.Works;
            if (_rules.Line == null || world.Adjacency == null || w.SmallWorksAiMaxPerMonth <= 0)
            {
                return;
            }

            Leaders(world);
            for (int i = 0; i < _leaders.Count; i++)
            {
                CharacterId r = _leaders[i];
                if ((world.Characters.Get(r).Flags & CharacterFlags.Player) != 0 || IsHostLeader(world, r) || !world.Rulers.Contains(r)
                    || world.Rulers.Get(r).Gold <= w.SmallWorksAiReserveMd12 * Fx.Max(Fx.Zero, world.Rulers.Get(r).Md12)
                    || MK.Sim.Works.FieldWorks.UnderWay(world, r) >= w.SmallWorksQueue || !InDanger(world, r, w.SmallWorksAiFear))
                {
                    continue;
                }

                for (int n = 0; n < w.SmallWorksAiMaxPerMonth && MK.Sim.Works.FieldWorks.AiOrder(world, Bal, r); n++)
                {
                }
            }
        }

        private bool InDanger(World world, CharacterId r, Fx fear)
        {
            if (Mobilization.Cause(world, _rules, r) != MusterCause.None)
            {
                return true;
            }

            Fx mine = Fx.FromInt(Mobilization.FullStrength(world, Bal, _rules, r)) * fear;
            for (int i = 0; i < _leaders.Count; i++)
            {
                CharacterId d = _leaders[i];
                if (d != r && !AreAllied(world, r, d) && WarDiplomacy.BordersRealms(world, r, d)
                    && Fx.FromInt(Mobilization.FullStrength(world, Bal, _rules, d)) >= mine)
                {
                    return true;
                }
            }

            return false;
        }

        // Free vassals choose their wars like the rulers without a liege (20 §9.5); the peace with the liege is kept by CheckDeclare.
        private static void AddFreeVassals(World world, List<CharacterId> into)
        {
            foreach (CharacterId id in world.Rulers)
            {
                if (VassalContracts.IsFree(world, id) && WarQueries.IsLiving(world, id) && world.Indexes.TitlesOf(world, id).Length > 0)
                {
                    into.Add(id);
                }
            }
        }

        private bool OnCooldown(World world, CharacterId r)
        {
            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Cooldowns.Count; i++)
            {
                if (e.Cooldowns[i].From == r && e.Cooldowns[i].Until > world.Date)
                {
                    return true;
                }
            }

            return false;
        }

        private void AiConsider(World world, CharacterId r, int tier)
        {
            int atk = AttackerWars(world, r, out int total);
            if (atk >= _x.AiMaxAttackerWars || total >= _x.AiMaxTotalWars || OnCooldown(world, r))
            {
                return;
            }

            // war.yaml ai_war.min_gold_months: the treasury must hold that many months of МД12 and be free of debt.
            RulerRow rr = world.EnsureRuler(r);
            if (rr.DebtStage != DebtStage.None || rr.Gold < _x.AiMinGoldMonths * Fx.Max(Fx.Zero, rr.Md12))
            {
                return;
            }

            int mine = Mobilization.FullStrength(world, Bal, _rules, r);
            if (mine < _x.AiMinLevy)
            {
                return;
            }

            int counties = WarDiplomacy.RealmCounties(world, r);
            int limit = _x.AiLimitByTier[Math.Min(tier, _x.AiLimitByTier.Length - 1)];
            if (Fx.FromInt(counties) > Fx.FromInt(limit) * (Fx.One + _x.AiLimitTolerance))
            {
                return;
            }

            Fx myPower = Fx.FromInt(mine) + AlliedStrength(world, r);
            Fx temper = Temperament(world, r);
            Fx threshold = _x.AiThreshold[(int)_rules.Difficulty];
            Fx alarm = AlarmOf(world, r);
            Fx leagueWeight = alarm >= _x.LeagueThreshold ? Fx.One + _x.LeagueAiWeight : Fx.One;

            // Neighbour realms in leader order. A free vassal looks only across his own land border (20 §9.5): the AI does not lead
            // his wars over the sea or through the land of a liege who has no part in them.
            bool landOnly = VassalContracts.IsFree(world, r);
            _cands.Clear();
            int evaluated = 0;
            for (int i = 0; i < _leaders.Count && evaluated < _x.AiMaxCandidates; i++)
            {
                CharacterId d = _leaders[i];
                if (d == r || !WarQueries.IsLiving(world, d) || world.Wars.HasTruce(r, d, world.Date) || !WarQueries.EnemyWar(world, r, d).IsNone
                    || !WarDiplomacy.BordersRealms(world, r, d, landOnly))
                {
                    continue;
                }

                evaluated++;
                Fx theirPower = (Fx.FromInt(Math.Max(1, Mobilization.FullStrength(world, Bal, _rules, d))) + AlliedStrength(world, d)) * leagueWeight;
                Fx score = myPower / theirPower * temper;
                if (score < threshold)
                {
                    continue;
                }

                if (FindCb(world, r, d, out CasusBelli cb, out TitleId target))
                {
                    Fx cost = WarDiplomacy.PrestigeCost(world, _rules, cb, target);
                    if (rr.Prestige - cost < _x.AiPrestigeReserve)
                    {
                        continue;
                    }

                    _cands.Add(new Candidate { Cb = cb, Target = target, Defender = d, Score = score });
                }
            }

            if (_cands.Count == 0)
            {
                return;
            }

            int best = 0;
            for (int i = 1; i < _cands.Count; i++)
            {
                if (_cands[i].Score > _cands[best].Score)
                {
                    best = i;
                }
            }

            Candidate c = _cands[best];
            if (WarDiplomacy.CheckDeclare(world, _rules, r, c.Cb, c.Target, out CharacterId defender) == null)
            {
                WarDiplomacy.Declare(world, Bal, _rules, r, c.Cb, c.Target, defender);
            }
        }

        private bool FindCb(World world, CharacterId r, CharacterId d, out CasusBelli cb, out TitleId target)
        {
            for (int k = 0; k < AiOrder.Length; k++)
            {
                cb = AiOrder[k];
                if (cb == CasusBelli.Retaliation)
                {
                    // The grievance must be against this neighbour: the declared defender is the raider's realm, and the score was
                    // computed against d.
                    target = world.Characters.Get(d).PrimaryTitle;
                    if (world.Titles.Contains(target) && WarDiplomacy.CheckDeclare(world, _rules, r, cb, target, out CharacterId against) == null
                        && against == d)
                    {
                        return true;
                    }

                    continue;
                }

                if (cb == CasusBelli.Subjugation)
                {
                    target = world.Characters.Get(d).PrimaryTitle;
                    if (world.Titles.Contains(target) && WarDiplomacy.CheckDeclare(world, _rules, r, cb, target, out _) == null)
                    {
                        return true;
                    }

                    continue;
                }

                foreach (CountyId c in world.Counties)
                {
                    CharacterId h = WarQueries.CountyHolder(world, c);
                    if (h.IsNone || !WarQueries.InRealmOf(world, h, d))
                    {
                        continue;
                    }

                    target = cb == CasusBelli.HolyWar ? DuchyOf(world, c) : world.Counties.Get(c).Title;
                    if (target.IsNone || !world.Titles.Contains(target))
                    {
                        continue;
                    }

                    if (WarDiplomacy.CheckDeclare(world, _rules, r, cb, target, out _) == null)
                    {
                        return true;
                    }
                }
            }

            cb = CasusBelli.Claim;
            target = TitleId.None;
            return false;
        }

        private static TitleId DuchyOf(World world, CountyId county)
        {
            TitleId t = world.Counties.Get(county).Title;
            for (int depth = 0; depth < 5 && world.Titles.Contains(t); depth++)
            {
                TitleRow row = world.Titles.Get(t);
                if (row.Tier == TitleTier.Duchy)
                {
                    return t;
                }

                t = row.DejureParent;
            }

            return TitleId.None;
        }

        private void AiRevolts(World world)
        {
            _scratchA.Clear();
            foreach (CharacterId v in world.Characters)
            {
                if (WarQueries.IsLiving(world, v) && !world.Characters.Get(v).Liege.IsNone && world.Indexes.TitlesOf(world, v).Length > 0
                    && (world.Characters.Get(v).Flags & CharacterFlags.Player) == 0)
                {
                    _scratchA.Add(v);
                }
            }

            for (int i = 0; i < _scratchA.Count; i++)
            {
                CharacterId v = _scratchA[i];
                if (TierOf(world, v) < _x.RevoltMinTier || VassalContracts.IsFree(world, v))
                {
                    // 20 §9.5: a free vassal already rules himself and does not rise for independence.
                    continue;
                }

                CharacterId liege = world.Characters.Get(v).Liege;
                AttackerWars(world, v, out int total);
                if (total > 0 || OnCooldown(world, v))
                {
                    continue;
                }

                CharacterId top = WarQueries.TopLiege(world, v);
                Fx mine = Fx.FromInt(Mobilization.FullStrength(world, Bal, _rules, v));
                Fx theirs = Fx.FromInt(Math.Max(1, Mobilization.FullStrength(world, Bal, _rules, liege) - Mobilization.FullStrength(world, Bal, _rules, v)));
                if (mine / theirs * Temperament(world, v) < _x.RevoltThreshold)
                {
                    continue;
                }

                Rng rng = Rng.For(world.Seed, StreamRevolt, world.Date.Days.ToUlong(), v.Packed);
                if (!rng.Chance(_x.RevoltChancePerYear / 12))
                {
                    continue;
                }

                TitleId target = world.Characters.Get(liege).PrimaryTitle;
                if (top != liege || WarDiplomacy.CheckDeclare(world, _rules, v, CasusBelli.Independence, target, out CharacterId def) != null)
                {
                    continue;
                }

                WarDiplomacy.Declare(world, Bal, _rules, v, CasusBelli.Independence, target, def);
            }
        }
    }
}
