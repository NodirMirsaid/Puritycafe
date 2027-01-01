using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>War score of one side split by source (05 §14.8).</summary>
    public struct ScoreParts
    {
        /// <summary>Battles (each ≤ 25).</summary>
        public Fx Battles;

        /// <summary>Occupied war-goal counties (10–40 each).</summary>
        public Fx Targets;

        /// <summary>Other occupied enemy counties (2–5 each).</summary>
        public Fx Others;

        /// <summary>Holding the war goal (+1/month, ≤ 30).</summary>
        public Fx Hold;

        /// <summary>Captured enemy ruler / heir (+50 / +25).</summary>
        public Fx Prisoners;

        /// <summary>Sum of all parts.</summary>
        public readonly Fx Total => Battles + Targets + Others + Hold + Prisoners;
    }

    /// <summary>
    /// Declaring wars (05 §15.5 Право меча), the war score (05 §14.8 Перевес) and peace (05 §14.8, 11 §7.6–§7.7): war
    /// goal, defeat penalties, ransoms, truces.
    /// </summary>
    public static class WarDiplomacy
    {
        /// <summary>
        /// Checks a declaration and finds the defender. Null when valid, else the rejection reason. Rules (05 §15.5, decidable
        /// with the current systems): <see cref="CasusBelli.DeJure"/> — the attacker holds a duchy or higher title that is a de
        /// jure ancestor of the target county held outside its realm; <see cref="CasusBelli.HolyWar"/> — the target duchy has
        /// counties held by a ruler of another faith family whose realm borders the attacker's; <see cref="CasusBelli.Independence"/>
        /// — against the direct liege; <see cref="CasusBelli.Subjugation"/> — a tribal or nomadic independent ruler of the
        /// same faith family at least 2× smaller. Claim, Conquest and Overthrow need claims and customs: not available yet.
        /// The attacker must be independent (except for independence), without a truce or a war with the defender.
        /// </summary>
        public static string? CheckDeclare(World world, WarRules rules, CharacterId attacker, CasusBelli cb, TitleId target, out CharacterId defender)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            defender = CharacterId.None;
            if (!WarQueries.IsLiving(world, attacker))
            {
                return "attacker is dead or unknown";
            }

            if (world.Indexes.TitlesOf(world, attacker).Length == 0)
            {
                return "attacker holds no title";
            }

            if ((world.Characters.Get(attacker).Flags & CharacterFlags.Prisoner) != 0)
            {
                return "attacker is a prisoner";
            }

            if (!world.Titles.Contains(target) && cb != CasusBelli.Independence && cb != CasusBelli.Retaliation)
            {
                return "target title does not exist";
            }

            bool independent = VassalContracts.ActsFreely(world, attacker); // no liege, or a free vassal (20 §9.5)
            if ((cb == CasusBelli.Conquest || cb == CasusBelli.Subjugation) && VassalContracts.IsFree(world, attacker))
            {
                return "a free vassal starts no conquest";
            }

            switch (cb)
            {
                case CasusBelli.DeJure:
                    {
                        if (!independent)
                        {
                            return "a vassal cannot declare this war";
                        }

                        if (world.Titles.Get(target).Tier != TitleTier.County)
                        {
                            return "target must be a county title";
                        }

                        CharacterId holder = world.Titles.Get(target).Holder;
                        if (!WarQueries.IsLiving(world, holder) || WarQueries.InRealmOf(world, holder, attacker))
                        {
                            return "target county is not held by another realm";
                        }

                        if (!HoldsDejureAbove(world, attacker, target))
                        {
                            return "attacker holds no duchy or higher de jure title above the county";
                        }

                        defender = WarQueries.TopLiege(world, holder);
                        break;
                    }

                case CasusBelli.HolyWar:
                    {
                        if (!independent)
                        {
                            return "a vassal cannot declare this war";
                        }

                        if (world.Titles.Get(target).Tier != TitleTier.Duchy)
                        {
                            return "target must be a duchy title";
                        }

                        defender = HolyWarDefender(world, attacker, target);
                        if (defender.IsNone)
                        {
                            return "no county of the duchy is held by a ruler of another faith family";
                        }

                        if (!BordersRealms(world, attacker, defender))
                        {
                            return "the realms do not border";
                        }

                        break;
                    }

                case CasusBelli.Independence:
                    {
                        CharacterId liege = world.Characters.Get(attacker).Liege;
                        if (!WarQueries.IsLiving(world, liege))
                        {
                            return "attacker has no liege";
                        }

                        defender = liege;
                        break;
                    }

                case CasusBelli.Subjugation:
                    {
                        if (!independent)
                        {
                            return "a vassal cannot declare this war";
                        }

                        CharacterId holder = world.Titles.Get(target).Holder;
                        if (!WarQueries.IsLiving(world, holder) || !world.Characters.Get(holder).Liege.IsNone || holder == attacker)
                        {
                            return "target must be held by an independent ruler";
                        }

                        int gov = world.Rulers.Contains(holder) ? world.Rulers.Get(holder).Government : 0;
                        if ((rules.CbSubjugationGovernmentMask & (1 << gov)) == 0)
                        {
                            return "target government cannot be subjugated";
                        }

                        string? fa = WarQueries.FaithFamily(world.Characters.Get(attacker).Faith);
                        if (fa == null || fa != WarQueries.FaithFamily(world.Characters.Get(holder).Faith))
                        {
                            return "subjugation needs the same faith family";
                        }

                        if (RealmCounties(world, attacker) < rules.CbSubjugationSizeRatio * RealmCounties(world, holder))
                        {
                            return "target realm is not small enough";
                        }

                        defender = holder;
                        break;
                    }

                case CasusBelli.Claim:
                case CasusBelli.Conquest:
                case CasusBelli.Overthrow:
                case CasusBelli.Retaliation:
                    {
                        string? why = WarExt.Of(world, null, rules).CheckExtCb(world, attacker, cb, target, out defender);
                        if (why != null)
                        {
                            return why;
                        }

                        break;
                    }

                default:
                    return "unknown casus belli";
            }

            if (defender == attacker || !WarQueries.IsLiving(world, defender))
            {
                return "invalid defender";
            }

            if (world.Wars.HasTruce(attacker, defender, world.Date))
            {
                return "truce with the defender";
            }

            if (cb != CasusBelli.Independence && cb != CasusBelli.Overthrow)
            {
                string? bond = VassalContracts.CheckOwnWar(world, attacker, WarQueries.TopLiege(world, defender));
                if (bond != null)
                {
                    return bond;
                }
            }

            if (!WarQueries.EnemyWar(world, attacker, defender).IsNone)
            {
                return "already at war with the defender";
            }

            return null;
        }

        /// <summary>Prestige cost of a declaration (05 §15.5).</summary>
        public static Fx PrestigeCost(World world, WarRules rules, CasusBelli cb, TitleId target)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            switch (cb)
            {
                case CasusBelli.Claim: return rules.CbClaimPrestigePerRank * (world.Titles.Contains(target) ? (int)world.Titles.Get(target).Tier : 1);
                case CasusBelli.DeJure: return rules.CbDeJurePrestige;
                case CasusBelli.Conquest: return rules.CbConquestPrestige;
                case CasusBelli.Retaliation: return rules.Ext.RetaliationPrestige;
                case CasusBelli.Subjugation: return rules.CbSubjugationPrestige;
                default: return Fx.Zero;
            }
        }

        /// <summary>Piety cost of a declaration (05 §15.5: holy war 200).</summary>
        public static Fx PietyCost(WarRules rules, CasusBelli cb)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            return cb == CasusBelli.HolyWar ? rules.CbHolyWarPiety : Fx.Zero;
        }

        /// <summary>
        /// Declares a war that passed <see cref="CheckDeclare"/>: pays the cost (prestige or piety may go below zero, see
        /// docs/dev/w-war-core.md), records leaders, strengths at the declaration and the war-goal counties.
        /// </summary>
        public static WarId Declare(World world, BalanceTables balance, WarRules rules, CharacterId attacker, CasusBelli cb, TitleId target, CharacterId defender)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            WarExt logic = WarExt.Of(world, balance, rules);
            if (cb == CasusBelli.Independence || cb == CasusBelli.Subjugation)
            {
                target = world.Characters.Get(defender).PrimaryTitle;
            }
            else if (cb == CasusBelli.Retaliation)
            {
                target = world.Characters.Get(defender).PrimaryTitle;
                world.Wars.Ext.Grievances.RemoveAll(g => g.Victim == attacker && WarQueries.InRealmOf(world, g.Raider, defender));
            }

            var row = new WarRow
            {
                Attacker = attacker,
                Defender = defender,
                CasusBelli = cb,
                Target = target,
                Started = world.Date,
                PrestigeCost = PrestigeCost(world, rules, cb, target),
                PietyCost = PietyCost(rules, cb),
            };

            ref RulerRow ar = ref world.EnsureRuler(attacker);
            ar.Prestige -= row.PrestigeCost;
            ar.Piety -= row.PietyCost;
            world.EnsureRuler(defender);
            WarId war = world.Wars.Wars.Create(row);
            world.Wars.Participants.Add(new WarParticipant(war, attacker, WarSide.Attacker));
            world.Wars.Participants.Add(new WarParticipant(war, defender, WarSide.Defender));

            // Strengths once the sides exist: a rebel vassal's levy no longer counts for its liege (independence).
            ref WarRow created = ref world.Wars.Wars.Get(war);
            created.AttackerStrength = Mobilization.FullStrength(world, balance, rules, attacker);
            created.DefenderStrength = Mobilization.FullStrength(world, balance, rules, defender);
            var targets = new List<CountyId>();
            if (cb == CasusBelli.Retaliation)
            {
                logic.RetaliationTargets(world, attacker, defender, targets);
            }
            else
            {
                TargetCounties(world, cb, target, attacker, defender, targets);
            }

            foreach (CountyId c in targets)
            {
                world.Wars.Targets.Add(new WarTarget(war, c));
            }

            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Declared, war, CountyId.None, attacker, defender, (int)cb));
            logic.OnDeclared(world, war);
            return war;
        }

        /// <summary>
        /// War-goal counties (05 §15.5 «Цель войны»), in slot order: the de jure county; the counties de jure inside the target
        /// title held within the defender's realm (holy war, claim, conquest); the defender's own domain (independence,
        /// subjugation: the counties the attacker must take to force the outcome).
        /// </summary>
        public static void TargetCounties(World world, CasusBelli cb, TitleId target, CharacterId attacker, CharacterId defender, List<CountyId> into)
        {
            if (world is null || into is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(into));
            }

            into.Clear();
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                TitleId ct = world.Counties.Get(c).Title;
                bool take;
                switch (cb)
                {
                    case CasusBelli.DeJure:
                        take = ct == target;
                        break;
                    case CasusBelli.Independence:
                    case CasusBelli.Subjugation:
                    case CasusBelli.Overthrow:
                        take = h == defender;
                        break;
                    default:
                        take = (ct == target || IsDejureInside(world, ct, target)) && !h.IsNone && WarQueries.InRealmOf(world, h, defender);
                        break;
                }

                if (take)
                {
                    into.Add(c);
                }
            }
        }

        /// <summary>Number of war-goal counties of <paramref name="war"/>.</summary>
        public static int TargetCount(World world, WarId war)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int n = 0;
            for (int i = 0; i < world.Wars.Targets.Count; i++)
            {
                n += world.Wars.Targets[i].War == war ? 1 : 0;
            }

            return n;
        }

        /// <summary>True when <paramref name="county"/> is a war-goal county of <paramref name="war"/>.</summary>
        public static bool IsTarget(World world, WarId war, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            for (int i = 0; i < world.Wars.Targets.Count; i++)
            {
                if (world.Wars.Targets[i].War == war && world.Wars.Targets[i].County == county)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Score parts of one side (05 §14.8).</summary>
        public static ScoreParts Parts(World world, WarRules rules, WarId war, WarSide side)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            ref WarRow w = ref world.Wars.Wars.Get(war);
            var p = new ScoreParts
            {
                Battles = side == WarSide.Attacker ? w.AttackerBattleScore : w.DefenderBattleScore,
                Hold = side == WarSide.Attacker ? w.AttackerHold : w.DefenderHold,
            };

            int targets = TargetCount(world, war);
            Fx perTarget = WarMath.TargetCountyScore(rules, targets);
            foreach (CountyId c in world.Counties)
            {
                CountyWarRow row = world.Wars.PeekCounty(c.Index);
                if (row.OccupiedIn != war || row.Occupier.IsNone || world.Wars.DirectSide(war, row.Occupier) != side)
                {
                    continue;
                }

                if (side == WarSide.Attacker && IsTarget(world, war, c))
                {
                    p.Targets += perTarget;
                }
                else
                {
                    p.Others += WarMath.OtherCountyScore(rules, world.Counties.Get(c).Development);
                }
            }

            for (int i = 0; i < world.Wars.Prisoners.Count; i++)
            {
                PrisonerRecord pr = world.Wars.Prisoners[i];
                if (pr.War == war && WarQueries.SideOf(world, war, pr.Captor) == side)
                {
                    p.Prisoners += pr.Score;
                }
            }

            return p;
        }

        /// <summary>War score in percent from the attacker's side (05 §14.8), −100..100.</summary>
        public static Fx Score(World world, WarRules rules, WarId war)
        {
            Fx s = Parts(world, rules, war, WarSide.Attacker).Total - Parts(world, rules, war, WarSide.Defender).Total;
            return Fx.Clamp(s, -Fx.Hundred, Fx.Hundred);
        }

        /// <summary>Score from the point of view of <paramref name="side"/>.</summary>
        public static Fx ScoreFor(World world, WarRules rules, WarId war, WarSide side)
        {
            Fx s = Score(world, rules, war);
            return side == WarSide.Defender ? -s : s;
        }

        /// <summary>War exhaustion term of the AI evaluation: months of war × rate, capped.</summary>
        public static Fx Exhaustion(World world, WarRules rules, WarId war)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            int months = (world.Date - world.Wars.Wars.Get(war).Started) / 30;
            return Fx.Min(rules.AiExhaustionCap, rules.AiExhaustionPerMonth * months);
        }

        /// <summary>Outcome of a peace offer by a leader of <paramref name="side"/>.</summary>
        public static WarOutcome OutcomeOf(WarSide side, PeaceKind kind)
        {
            switch (kind)
            {
                case PeaceKind.Demand: return side == WarSide.Attacker ? WarOutcome.AttackerWon : WarOutcome.DefenderWon;
                case PeaceKind.Concede: return side == WarSide.Attacker ? WarOutcome.DefenderWon : WarOutcome.AttackerWon;
                default: return WarOutcome.White;
            }
        }

        /// <summary>
        /// Checks a peace offer of <paramref name="author"/> (a war leader). Null when the other side accepts, else the
        /// reason. Demand: score ≥ 50 % for the author's side; at ≥ 100 % the enemy must accept, below it an AI enemy accepts
        /// when <c>score + exhaustion ≥ threshold</c> (05 §11.4 with the score bonus). White peace: an AI enemy accepts when
        /// <c>−its score + exhaustion ≥ threshold</c>. Concede: always accepted. A player enemy decides itself (not modelled:
        /// only forced demands and concessions pass).
        /// </summary>
        public static string? CheckOffer(World world, WarRules rules, CharacterId author, WarId war, PeaceKind kind)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            if (!world.Wars.Wars.Contains(war))
            {
                return "war does not exist";
            }

            ref WarRow w = ref world.Wars.Wars.Get(war);
            WarSide side = author == w.Attacker ? WarSide.Attacker : author == w.Defender ? WarSide.Defender : WarSide.None;
            if (side == WarSide.None)
            {
                return "author does not lead a side";
            }

            if (kind == PeaceKind.Concede)
            {
                return null;
            }

            CharacterId recipient = side == WarSide.Attacker ? w.Defender : w.Attacker;
            bool recipientIsPlayer = (world.Characters.Get(recipient).Flags & CharacterFlags.Player) != 0;
            Fx own = ScoreFor(world, rules, war, side);
            Fx exhaustion = Exhaustion(world, rules, war);
            if (kind == PeaceKind.Demand)
            {
                if (own < rules.ScoreOffer)
                {
                    return "war score below " + rules.ScoreOffer.ToString(0) + " %";
                }

                if (own >= rules.ScoreEnforce)
                {
                    return null;
                }

                if (recipientIsPlayer)
                {
                    return "the enemy player decides (not modelled)";
                }

                return own + exhaustion >= rules.AiEnforceThreshold ? null : "the enemy refuses";
            }

            if (kind == PeaceKind.White)
            {
                if (recipientIsPlayer)
                {
                    return "the enemy player decides (not modelled)";
                }

                return own + exhaustion >= rules.AiWhiteThreshold ? null : "the enemy refuses";
            }

            return "unknown peace kind";
        }

        /// <summary>
        /// Ends a war (05 §14.8): the war goal on an attacker victory, the defeat penalty on an attacker defeat (prestige and
        /// piety equal to the declaration cost), ransoms (11 §7.6) paid by the losing side for its prisoners, release of all
        /// prisoners of the war, end of its occupations and sieges, a 5-year truce between the leaders, the war row deleted.
        /// Armies of rulers no longer at war are disbanded.
        /// </summary>
        public static void MakePeace(World world, BalanceTables balance, WarRules rules, WarId war, WarOutcome outcome)
        {
            if (world is null || balance is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : balance is null ? nameof(balance) : nameof(rules));
            }

            WarRow w = world.Wars.Wars.Get(war);
            WarExt.Of(world, balance, rules).OnPeace(world, war, w, outcome);
            if (outcome == WarOutcome.AttackerWon)
            {
                ApplyGoal(world, rules, war, w);
            }
            else if (outcome == WarOutcome.DefenderWon && world.Rulers.Contains(w.Attacker))
            {
                ref RulerRow ar = ref world.Rulers.Get(w.Attacker);
                ar.Prestige -= w.PrestigeCost;
                ar.Piety -= w.PietyCost;
            }

            ReleasePrisoners(world, rules, war, outcome);

            for (int i = 0; i < world.Wars.CountySlots; i++)
            {
                ref CountyWarRow c = ref world.Wars.County(i);
                if (c.OccupiedIn == war)
                {
                    c.Occupier = CharacterId.None;
                    c.OccupiedIn = WarId.None;
                }

                if (c.SiegeWar == war)
                {
                    c.ClearSiege();
                }
            }

            if (outcome != WarOutcome.Invalidated && WarQueries.IsLiving(world, w.Attacker) && WarQueries.IsLiving(world, w.Defender))
            {
                // The Great Army's peace holds shorter (16 §2.4.2: «Мир с войском» buys years, not peace).
                int years = w.CasusBelli == CasusBelli.GreatHost ? rules.Attacks.BuyPeaceTruceYears : rules.TruceYears;
                world.Wars.Truces.Add(new Truce(w.Attacker, w.Defender, world.Date.AddYears(years)));
            }

            world.Wars.Participants.RemoveAll(p => p.War == war);
            world.Wars.Targets.RemoveAll(t => t.War == war);
            world.Wars.Wars.Delete(war);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Peace, war, CountyId.None, w.Attacker, w.Defender, (int)outcome));
            DisbandIdleArmies(world);
        }

        /// <summary>
        /// Disbands every army of the computer whose owner takes part in no war (05 §14.1: no levy without war). The army
        /// of a player stays (23 §2.1 «Повод пропал»): its term of service and its pay go on until he sends it home.
        /// </summary>
        public static void DisbandIdleArmies(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var drop = new List<ArmyId>();
            foreach (ArmyId a in world.Armies)
            {
                // 19 §4.6: a king's household and a «Стража края» stand in peace too; any peace in the world used to send them home
                ArmyFlags standing = world.Armies.Get(a).Flags & (ArmyFlags.Household | ArmyFlags.Guard);
                CharacterId owner = world.Armies.Get(a).Owner;
                bool player = world.Characters.Contains(owner) && (world.Characters.Get(owner).Flags & CharacterFlags.Player) != 0;
                if (!world.Wars.IsAtWar(owner) && !world.Wars.Ext.IsAutonomous(a) && standing == 0 && !player)
                {
                    drop.Add(a);
                }
            }

            foreach (ArmyId a in drop)
            {
                Mobilization.Disband(world, a);
            }
        }

        /// <summary>
        /// Transfers a title to a new holder after a war (05 §15.5 war goal): the holder changes, a county leaves abstract
        /// tenure and its Control drops to the conquest level (11 §7.7), both holders' primary titles and ruler flags are updated.
        /// </summary>
        public static void TransferTitle(World world, WarRules rules, TitleId title, CharacterId newHolder)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            CharacterId old = world.Titles.Get(title).Holder;
            world.SetTitleHolder(title, newHolder);
            if (world.Titles.Get(title).Tier == TitleTier.County)
            {
                CountyId c = RealmSetup.CountyOfTitle(world, title);
                if (world.Counties.Contains(c))
                {
                    ref CountyRow cr = ref world.Counties.Get(c);
                    cr.Tenure = CountyTenure.Direct;
                    cr.TenureChangedOn = default; // the cooldown of 20 §3.4 is on the orders of one holder
                    cr.Control = (byte)Math.Min(cr.Control, rules.ConquestControl);
                }
            }

            world.EnsureRuler(newHolder);
            UpdatePrimary(world, newHolder);
            if (world.Characters.Contains(old))
            {
                UpdatePrimary(world, old);
            }
        }

        /// <summary>Number of counties in the realm of <paramref name="ruler"/> (held by it or its vassals, any depth).</summary>
        public static int RealmCounties(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int n = 0;
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (!h.IsNone && WarQueries.InRealmOf(world, h, ruler))
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>True when <paramref name="inner"/> lies de jure inside <paramref name="outer"/> (strictly).</summary>
        public static bool IsDejureInside(World world, TitleId inner, TitleId outer)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Titles.Contains(inner))
            {
                return false;
            }

            TitleId cur = world.Titles.Get(inner).DejureParent;
            for (int steps = 0; world.Titles.Contains(cur) && steps <= world.Titles.Count; steps++)
            {
                if (cur == outer)
                {
                    return true;
                }

                cur = world.Titles.Get(cur).DejureParent;
            }

            return false;
        }

        private static bool HoldsDejureAbove(World world, CharacterId attacker, TitleId county)
        {
            ReadOnlySpan<TitleId> titles = world.Indexes.TitlesOf(world, attacker);
            for (int i = 0; i < titles.Length; i++)
            {
                if (world.Titles.Get(titles[i]).Tier >= TitleTier.Duchy && IsDejureInside(world, county, titles[i]))
                {
                    return true;
                }
            }

            return false;
        }

        // The independent ruler of another faith family holding the most counties of the duchy (ties: lower slot).
        private static CharacterId HolyWarDefender(World world, CharacterId attacker, TitleId duchy)
        {
            string? fa = WarQueries.FaithFamily(world.Characters.Get(attacker).Faith);
            var tops = new List<CharacterId>();
            var counts = new List<int>();
            foreach (CountyId c in world.Counties)
            {
                TitleId ct = world.Counties.Get(c).Title;
                if (!IsDejureInside(world, ct, duchy))
                {
                    continue;
                }

                CharacterId h = WarQueries.CountyHolder(world, c);
                if (!WarQueries.IsLiving(world, h) || WarQueries.InRealmOf(world, h, attacker))
                {
                    continue;
                }

                CharacterId top = WarQueries.TopLiege(world, h);
                string? fd = WarQueries.FaithFamily(world.Characters.Get(top).Faith);
                if (fa == null || fd == null || fd == fa)
                {
                    continue;
                }

                int k = tops.IndexOf(top);
                if (k < 0)
                {
                    tops.Add(top);
                    counts.Add(1);
                }
                else
                {
                    counts[k]++;
                }
            }

            CharacterId best = CharacterId.None;
            int bestCount = 0;
            for (int i = 0; i < tops.Count; i++)
            {
                if (counts[i] > bestCount || (counts[i] == bestCount && tops[i].Index < best.Index))
                {
                    best = tops[i];
                    bestCount = counts[i];
                }
            }

            return best;
        }

        /// <summary>Some county of the realm of <paramref name="a"/> is linked (land or sea) to a county of the realm of <paramref name="b"/>.</summary>
        public static bool BordersRealms(World world, CharacterId a, CharacterId b) => BordersRealms(world, a, b, false);

        /// <summary>The same; with <paramref name="landOnly"/> a sea crossing does not count.</summary>
        public static bool BordersRealms(World world, CharacterId a, CharacterId b, bool landOnly)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (h.IsNone || !WarQueries.InRealmOf(world, h, a))
                {
                    continue;
                }

                ReadOnlySpan<Map.CountyLink> links = world.Adjacency.Neighbours(c);
                for (int i = 0; i < links.Length; i++)
                {
                    CountyId n = links[i].To;
                    if (!world.Counties.Contains(n) || (landOnly && links[i].Kind != Map.LinkKind.Land))
                    {
                        continue;
                    }

                    CharacterId nh = WarQueries.CountyHolder(world, n);
                    if (!nh.IsNone && WarQueries.InRealmOf(world, nh, b))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void ApplyGoal(World world, WarRules rules, WarId war, in WarRow w)
        {
            switch (w.CasusBelli)
            {
                case CasusBelli.GreatHost:
                    // The Great Army takes tribute, not land (16 §2.8).
                    world.Wars.Logic?.HostTribute(world, w);
                    return;
                case CasusBelli.Independence:
                    world.SetLiege(w.Attacker, CharacterId.None);
                    return;
                case CasusBelli.Subjugation:
                    if (WarQueries.IsLiving(world, w.Defender) && !LifeRules.WouldCycle(world, w.Defender, w.Attacker))
                    {
                        world.SetLiege(w.Defender, w.Attacker);
                    }

                    return;
                case CasusBelli.Overthrow:
                    // The throne passes to the claimant; the old liege's liege becomes his, the deposed ruler stays a vassal.
                    if (world.Titles.Contains(w.Target) && WarQueries.IsLiving(world, w.Attacker) && WarQueries.IsLiving(world, w.Defender)
                        && world.Titles.Get(w.Target).Holder == w.Defender)
                    {
                        CharacterId up = world.Characters.Get(w.Defender).Liege;
                        TransferTitle(world, rules, w.Target, w.Attacker);
                        world.SetLiege(w.Attacker, CharacterId.None);
                        if (!up.IsNone && !LifeRules.WouldCycle(world, w.Attacker, up))
                        {
                            world.SetLiege(w.Attacker, up);
                        }

                        if (!LifeRules.WouldCycle(world, w.Defender, w.Attacker))
                        {
                            world.SetLiege(w.Defender, w.Attacker);
                        }
                    }

                    return;
            }

            if (!WarQueries.IsLiving(world, w.Attacker))
            {
                return;
            }

            var counties = new List<CountyId>();
            for (int i = 0; i < world.Wars.Targets.Count; i++)
            {
                if (world.Wars.Targets[i].War == war)
                {
                    counties.Add(world.Wars.Targets[i].County);
                }
            }

            foreach (CountyId c in counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (!h.IsNone && h != w.Attacker && WarQueries.InRealmOf(world, h, w.Defender))
                {
                    TransferTitle(world, rules, world.Counties.Get(c).Title, w.Attacker);
                }
            }

            if (world.Titles.Contains(w.Target) && world.Titles.Get(w.Target).Tier > TitleTier.County)
            {
                CharacterId th = world.Titles.Get(w.Target).Holder;
                if (!th.IsNone && th != w.Attacker && WarQueries.InRealmOf(world, th, w.Defender))
                {
                    TransferTitle(world, rules, w.Target, w.Attacker);
                }
            }
        }

        private static void ReleasePrisoners(World world, WarRules rules, WarId war, WarOutcome outcome)
        {
            ref WarRow w = ref world.Wars.Wars.Get(war);
            CharacterId attacker = w.Attacker;
            CharacterId defender = w.Defender;
            for (int i = world.Wars.Prisoners.Count - 1; i >= 0; i--)
            {
                PrisonerRecord pr = world.Wars.Prisoners[i];
                if (pr.War != war)
                {
                    continue;
                }

                WarSide captorSide = WarQueries.SideOf(world, war, pr.Captor);
                WarSide prisonerSide = WarQueries.Opposite(captorSide);
                bool pays = (outcome == WarOutcome.AttackerWon && prisonerSide == WarSide.Defender) || (outcome == WarOutcome.DefenderWon && prisonerSide == WarSide.Attacker);
                Fx ransom = Fx.Zero;
                CharacterId payer = prisonerSide == WarSide.Attacker ? attacker : defender;
                if (pays && world.Rulers.Contains(payer) && world.Rulers.Contains(pr.Captor))
                {
                    Fx kin = pr.Prisoner == payer ? rules.RansomRuler : IsHeir(world, payer, pr.Prisoner) ? rules.RansomHeir : rules.RansomOther;
                    ransom = WarMath.Ransom(rules, world.Rulers.Get(payer).Md12, world.TopTier(payer), kin);
                    Treasury.Transfer(world, payer, pr.Captor, GoldFlow.Ransom, ransom);
                }

                if (world.Characters.Contains(pr.Prisoner))
                {
                    world.Characters.Get(pr.Prisoner).Flags &= ~CharacterFlags.Prisoner;
                }

                world.Wars.Prisoners.RemoveAt(i);
                world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Released, war, CountyId.None, pr.Prisoner, pr.Captor, ransom));
            }
        }

        /// <summary>True when <paramref name="who"/> is the main heir of <paramref name="ruler"/> by the succession law of its primary title (DYN-02, <see cref="Succession.Heirs"/>).</summary>
        public static bool IsHeir(World world, CharacterId ruler, CharacterId who)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!WarQueries.IsLiving(world, ruler) || world.Indexes.TitlesOf(world, ruler).Length == 0)
            {
                return false;
            }

            List<CharacterId> heirs = Succession.Heirs(world, ruler);
            return heirs.Count > 0 && heirs[0] == who;
        }

        private static void UpdatePrimary(World world, CharacterId id)
        {
            ReadOnlySpan<TitleId> titles = world.Indexes.TitlesOf(world, id);
            ref CharacterRow c = ref world.Characters.Get(id);
            if (titles.Length == 0)
            {
                if (c.IsAlive)
                {
                    c.PrimaryTitle = TitleId.None;
                }

                c.Flags &= ~CharacterFlags.Ruler;
                return;
            }

            TitleTier top = world.TopTier(id);
            c.Flags |= CharacterFlags.Ruler;
            if (world.Titles.Contains(c.PrimaryTitle) && world.Titles.Get(c.PrimaryTitle).Holder == id && world.Titles.Get(c.PrimaryTitle).Tier == top)
            {
                return;
            }

            TitleId best = TitleId.None;
            for (int i = 0; i < titles.Length; i++)
            {
                if (world.Titles.Get(titles[i]).Tier == top && (best.IsNone || titles[i].Index < best.Index))
                {
                    best = titles[i];
                }
            }

            c.PrimaryTitle = best;
        }
    }
}
