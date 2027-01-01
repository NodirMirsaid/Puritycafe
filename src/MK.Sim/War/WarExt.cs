using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// War extension (stream war-ext): claims (05 §15.4), alliances and calls to arms (§15.3), alarm and leagues, AI war
    /// declaration (§14.10), mercenaries and raids (§14.9, see <c>WarExtMerc.cs</c>). One instance per <see cref="WarSystem"/>;
    /// all entry points are deterministic (Fx, <see cref="Rng"/> streams, total-order sorts with the id last) and allocation-free
    /// when nothing happens.
    /// </summary>
    public sealed partial class WarExt
    {
        private const ulong StreamAi = 0x7761722D61690001UL;
        private const ulong StreamLeague = 0x7761722D6C670002UL;
        private const ulong StreamTemper = 0x7761722D746D0003UL;
        private const ulong StreamRevolt = 0x7761722D726C0004UL;
        private const ulong StreamRaid = 0x7761722D72640005UL;
        private const ulong StreamMerc = 0x7761722D6D630006UL;

        private readonly BalanceTables? _balance;
        private readonly WarRules _rules;
        private readonly WarExtRules _x;
        private readonly Pathfinder _pf = new Pathfinder();
        private readonly List<CharacterId> _leaders = new List<CharacterId>();
        private readonly List<CharacterId> _scratchA = new List<CharacterId>();
        private readonly List<CountyId> _counties = new List<CountyId>();
        private readonly List<AllianceRecord> _wanted = new List<AllianceRecord>();
        private readonly List<Candidate> _cands = new List<Candidate>();
        private readonly List<CharacterId> _wantedA = new List<CharacterId>();

        /// <summary>Creates the extension.</summary>
        public WarExt(BalanceTables? balance, WarRules rules)
        {
            _balance = balance;
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _x = rules.Ext;
        }

        /// <summary>The logic bound to the world's war state, created on first use (one instance per world: the scratch lists are not shared between threads).</summary>
        public static WarExt Of(World world, BalanceTables? balance, WarRules rules)
        {
            if (world is null || rules is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(rules));
            }

            world.Wars.MusterRules = rules;
            WarExt? l = world.Wars.Logic;
            if (l == null || (l._balance == null && balance != null))
            {
                l = new WarExt(balance, rules);
                world.Wars.Logic = l;
            }

            return l;
        }

        private BalanceTables Bal => _balance ?? throw new InvalidOperationException("war-ext logic is not bound to balance tables");

        /// <summary>True when the daily step has work (raids under way).</summary>
        public static bool HasDailyWork(World world) => world.Wars.Ext.Raids.Count > 0 || world.Wars.Ext.Attack.LocalLevies.Count > 0 || world.Wars.Ext.Attack.Blocks.Count > 0
            || HostCampaigning(world);

        /// <summary>Daily step: raids, local levies, river blocks (16 §2.2–2.3).</summary>
        public void Daily(World world)
        {
            if (HasDailyWork(world))
            {
                RaidDaily(world);
            }
        }

        /// <summary>End-of-day consistency of mercenaries and raids.</summary>
        public void Clean(World world)
        {
            MercClean(world);
            WarExtState e = world.Wars.Ext;
            for (int i = e.Raids.Count - 1; i >= 0; i--)
            {
                if (!world.Armies.Contains(e.Raids[i].Army) || !WarQueries.IsLiving(world, e.Raids[i].Raider))
                {
                    e.Raids.RemoveAt(i);
                }
            }

            AttackClean(world);
        }

        private struct Candidate
        {
            public CasusBelli Cb;
            public TitleId Target;
            public CharacterId Defender;
            public Fx Score;
        }

        /// <summary>Monthly step: claims, alliances, expiry, alarm, mercenaries, raids, AI declarations.</summary>
        public void Monthly(World world)
        {
            WarExtState e = world.Wars.Ext;
            ScanClaims(world);
            Expire(world);
            if (world.Wars.Wars.Count > 0 || e.Alliances.Count > 0 || e.Claims.Count > 0 || _x.AiWarEnabled)
            {
                SyncAlliances(world);
            }

            DecayAlarm(world);
            MercMonthly(world);
            if (_x.AiWarEnabled && world.Adjacency != null)
            {
                AiMonthly(world);
            }

            RaidMonthly(world);
            AttackMonthly(world);
            if (world.Wars.Prisoners.Count > 0)
            {
                AiPrisoners(world);
            }
        }

        // ---------------------------------------------------------------- helpers

        private static Fx Clamp(Fx v, Fx lo, Fx hi) => v < lo ? lo : v > hi ? hi : v;

        private void Leaders(World world)
        {
            _leaders.Clear();
            AddLeaders(world, _leaders);
        }

        private static void AddLeaders(World world, List<CharacterId> into)
        {
            foreach (CharacterId id in world.Characters)
            {
                if (WarQueries.IsLiving(world, id) && world.Characters.Get(id).Liege.IsNone && world.Indexes.TitlesOf(world, id).Length > 0)
                {
                    into.Add(id);
                }
            }
        }

        /// <summary>Living rulers with a title and no liege, in slot order: the parties of wars and alliances (20 §5.4). Pure read.</summary>
        public static IEnumerable<CharacterId> IndependentRulers(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var list = new List<CharacterId>();
            AddLeaders(world, list);
            return list;
        }

        private static int TierOf(World world, CharacterId id)
        {
            TitleId p = world.Characters.Get(id).PrimaryTitle;
            if (world.Titles.Contains(p))
            {
                return (int)world.Titles.Get(p).Tier;
            }

            ReadOnlySpan<TitleId> t = world.Indexes.TitlesOf(world, id);
            int best = 1;
            for (int i = 0; i < t.Length; i++)
            {
                best = Math.Max(best, (int)world.Titles.Get(t[i]).Tier);
            }

            return best;
        }

        /// <summary>Opinion proxy of <paramref name="from"/> about <paramref name="to"/> (05 §21: opinions are not modelled; kin, faith, culture and stored modifiers).</summary>
        public int Opinion(World world, CharacterId from, CharacterId to)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.RoleplayEnabled)
            {
                // Doc 18 §14.4: one opinion for war, alliances, marriages and the role-play layer.
                return MK.Sim.Roleplay.RoleplayOpinion.Total(world, from, to);
            }

            ref CharacterRow a = ref world.Characters.Get(from);
            ref CharacterRow b = ref world.Characters.Get(to);
            int o = 0;
            if (!a.House.IsNone && a.House == b.House)
            {
                o += _x.OpinionSameDynasty;
            }

            string? fa = WarQueries.FaithFamily(a.Faith);
            string? fb = WarQueries.FaithFamily(b.Faith);
            if (fa != null && fb != null)
            {
                // An unknown faith is no other faith (hand-built worlds): since 20 §4.3 this opinion moves the dues too.
                o += fa == fb ? _x.OpinionSameFaithFamily : _x.OpinionOtherFaithFamily;
            }

            if (a.Culture == b.Culture)
            {
                o += _x.OpinionSameCulture;
            }

            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Alliances.Count; i++)
            {
                AllianceRecord al = e.Alliances[i];
                if (al.Marriage && ((al.A == from && al.B == to) || (al.A == to && al.B == from)))
                {
                    o += _x.OpinionAlliedMarriage;
                }
            }

            for (int i = 0; i < e.Opinions.Count; i++)
            {
                if (e.Opinions[i].From == from && e.Opinions[i].To == to)
                {
                    o += e.Opinions[i].Value;
                }
            }

            return o;
        }

        // ---------------------------------------------------------------- claims (05 §15.4)

        private void ScanClaims(World world)
        {
            WarExtState e = world.Wars.Ext;
            int gens = Math.Max(1, _x.ClaimStrongGenerations);
            foreach (CharacterId holder in world.Characters)
            {
                if (!WarQueries.IsLiving(world, holder))
                {
                    continue;
                }

                ReadOnlySpan<TitleId> titles = world.Indexes.TitlesOf(world, holder);
                if (titles.Length == 0)
                {
                    continue;
                }

                ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, holder);
                for (int k = 0; k < kids.Length; k++)
                {
                    CharacterId ch = kids[k];
                    if (!WarQueries.IsLiving(world, ch))
                    {
                        continue;
                    }

                    for (int t = 0; t < titles.Length; t++)
                    {
                        TitleRow tr = world.Titles.Get(titles[t]);
                        if (tr.Tier < TitleTier.Duchy && titles[t] != world.Characters.Get(holder).PrimaryTitle)
                        {
                            continue;
                        }

                        if (tr.Holder != ch && !e.HasClaim(ch, titles[t]))
                        {
                            e.Claims.Add(new ClaimRecord(ch, titles[t], true, world.Date));
                        }
                    }
                }
            }

            // Strong claims fade after the generations allowed (≈ 30 years each) [ИГРА]; dead claimants and held titles drop.
            for (int i = e.Claims.Count - 1; i >= 0; i--)
            {
                ClaimRecord c = e.Claims[i];
                bool drop = !WarQueries.IsLiving(world, c.Claimant) || !world.Titles.Contains(c.Title) || world.Titles.Get(c.Title).Holder == c.Claimant
                    || (c.Strong && world.Date.Days - c.Since.Days > gens * 30 * 365);
                if (drop)
                {
                    e.Claims.RemoveAt(i);
                }
            }

            for (int i = e.Prep.Count - 1; i >= 0; i--)
            {
                ClaimPrep p = e.Prep[i];
                if (!WarQueries.IsLiving(world, p.Claimant) || !world.Titles.Contains(p.Title))
                {
                    e.Prep.RemoveAt(i);
                }
                else if (world.Date >= p.Ready)
                {
                    if (!e.HasClaim(p.Claimant, p.Title))
                    {
                        e.Claims.Add(new ClaimRecord(p.Claimant, p.Title, false, world.Date));
                    }

                    e.Prep.RemoveAt(i);
                }
            }
        }

        /// <summary>Checks the start of pressing a weak claim (05 §15.4): null when valid.</summary>
        public string? CheckPrepareClaim(World world, CharacterId author, TitleId title)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!WarQueries.IsLiving(world, author) || !world.Titles.Contains(title))
            {
                return "unknown claimant or title";
            }

            TitleRow t = world.Titles.Get(title);
            if (t.Holder == author || t.Holder.IsNone)
            {
                return "no claim is needed on this title";
            }

            WarExtState e = world.Wars.Ext;
            if (e.HasClaim(author, title))
            {
                return "claim already exists";
            }

            int pending = 0;
            for (int i = 0; i < e.Prep.Count; i++)
            {
                if (e.Prep[i].Claimant == author)
                {
                    pending++;
                    if (e.Prep[i].Title == title)
                    {
                        return "claim is already being pressed";
                    }
                }
            }

            if (pending >= _x.ClaimMaxPending)
            {
                return "too many claims being pressed";
            }

            if (world.Indexes.TitlesOf(world, author).Length == 0)
            {
                return "claimant holds no title";
            }

            Fx cost = _x.ClaimPrepareGoldPerRank * (int)t.Tier;
            if (!world.Rulers.Contains(author) || world.Rulers.Get(author).Gold < cost)
            {
                return "not enough gold";
            }

            return null;
        }

        /// <summary>Starts pressing a weak claim; pays the gold per rank. Ready after <see cref="WarExtRules.ClaimPrepareMonths"/>.</summary>
        public void PrepareClaim(World world, CharacterId author, TitleId title)
        {
            Fx cost = _x.ClaimPrepareGoldPerRank * (int)world.Titles.Get(title).Tier;
            Treasury.Spend(world, author, GoldFlow.Claim, cost);
            world.Wars.Ext.Prep.Add(new ClaimPrep(author, title, world.Date.AddDays(30 * _x.ClaimPrepareMonths)));
        }

        // ---------------------------------------------------------------- casus belli additions

        /// <summary>
        /// Checks the war-ext casus belli of <see cref="WarDiplomacy.CheckDeclare"/>: <see cref="CasusBelli.Claim"/>,
        /// <see cref="CasusBelli.Conquest"/>, <see cref="CasusBelli.Overthrow"/>, <see cref="CasusBelli.Retaliation"/>.
        /// Returns null when valid (the defender is set), else the reason.
        /// </summary>
        public string? CheckExtCb(World world, CharacterId attacker, CasusBelli cb, TitleId target, out CharacterId defender)
        {
            defender = CharacterId.None;
            if (!world.Titles.Contains(target) && cb != CasusBelli.Retaliation)
            {
                return "target title does not exist";
            }

            bool independent = VassalContracts.ActsFreely(world, attacker);
            WarExtState e = world.Wars.Ext;
            switch (cb)
            {
                case CasusBelli.Claim:
                    {
                        if (!independent)
                        {
                            return "a vassal cannot declare this war";
                        }

                        if (!e.HasClaim(attacker, target))
                        {
                            return "attacker has no claim on the title";
                        }

                        CharacterId holder = world.Titles.Get(target).Holder;
                        if (!WarQueries.IsLiving(world, holder) || WarQueries.InRealmOf(world, holder, attacker))
                        {
                            return "target title is not held by another realm";
                        }

                        defender = WarQueries.TopLiege(world, holder);
                        return null;
                    }

                case CasusBelli.Conquest:
                    {
                        if (!independent)
                        {
                            return "a vassal cannot declare this war";
                        }

                        if (world.Titles.Get(target).Tier != TitleTier.County)
                        {
                            return "target must be a county title";
                        }

                        ref CharacterRow ac = ref world.Characters.Get(attacker);
                        int gov = world.Rulers.Contains(attacker) ? world.Rulers.Get(attacker).Government : 0;
                        bool custom = (_x.ConquestGovernmentMask & (1 << gov)) != 0
                            || (ac.Culture > 0 && ac.Culture <= 62 && (_x.ConquestCultureMask & (1L << ac.Culture)) != 0)
                            || (ac.Faith > 0 && ac.Faith <= 62 && (_x.ConquestFaithMask & (1L << ac.Faith)) != 0);
                        if (!custom)
                        {
                            return "the attacker's customs do not allow conquest without a claim";
                        }

                        CharacterId holder = world.Titles.Get(target).Holder;
                        if (!WarQueries.IsLiving(world, holder) || WarQueries.InRealmOf(world, holder, attacker))
                        {
                            return "target county is not held by another realm";
                        }

                        defender = WarQueries.TopLiege(world, holder);
                        if (!WarDiplomacy.BordersRealms(world, attacker, defender))
                        {
                            return "the realms do not border";
                        }

                        return null;
                    }

                case CasusBelli.Overthrow:
                    {
                        CharacterId liege = world.Characters.Get(attacker).Liege;
                        if (!WarQueries.IsLiving(world, liege))
                        {
                            return "attacker has no liege";
                        }

                        TitleRow t = world.Titles.Get(target);
                        if (t.Holder != liege || (int)t.Tier < _x.OverthrowMinTier)
                        {
                            return "target must be a title of the liege of sufficient rank";
                        }

                        // 05 §15.5 №6: only a strong claim overthrows the liege (a weak, pressed claim is for the claimant's own war).
                        if (!e.HasStrongClaim(attacker, target))
                        {
                            return "attacker has no strong claim on the liege's title";
                        }

                        defender = liege;
                        return null;
                    }

                case CasusBelli.Retaliation:
                    {
                        // A target title names the realm to punish (its holder's top liege); without one the first grievance is taken.
                        CharacterId want = CharacterId.None;
                        if (world.Titles.Contains(target))
                        {
                            CharacterId th = world.Titles.Get(target).Holder;
                            want = WarQueries.IsLiving(world, th) ? WarQueries.TopLiege(world, th) : CharacterId.None;
                            if (want.IsNone)
                            {
                                return "target title is not held";
                            }
                        }

                        for (int i = 0; i < e.Grievances.Count; i++)
                        {
                            Grievance g = e.Grievances[i];
                            if (g.Victim == attacker && g.Until > world.Date && WarQueries.IsLiving(world, g.Raider))
                            {
                                defender = WarQueries.TopLiege(world, g.Raider);
                                if (defender == attacker || WarQueries.InRealmOf(world, g.Raider, attacker) || (!want.IsNone && defender != want))
                                {
                                    defender = CharacterId.None;
                                    continue;
                                }

                                return null;
                            }
                        }

                        return want.IsNone ? "no grievance against a raider" : "no grievance against the target's realm";
                    }

                default:
                    return "unknown casus belli";
            }
        }

        /// <summary>«Возмездие» goal: up to <see cref="WarExtRules.RetaliationTargets"/> counties of the raider's realm nearest to the victim's capital.</summary>
        public void RetaliationTargets(World world, CharacterId attacker, CharacterId defender, List<CountyId> into)
        {
            into.Clear();
            CountyId cap = WarQueries.Capital(world, attacker);
            if (!world.Counties.Contains(cap))
            {
                return;
            }

            _pf.Run(world.Adjacency, _rules.Travel, cap);
            _counties.Clear();
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (!h.IsNone && WarQueries.InRealmOf(world, h, defender) && _pf.Reachable(c))
                {
                    _counties.Add(c);
                }
            }

            _counties.Sort((a, b) =>
            {
                int d = _pf.Distance(a).CompareTo(_pf.Distance(b));
                return d != 0 ? d : a.Index.CompareTo(b.Index);
            });
            for (int i = 0; i < _counties.Count && i < _x.RetaliationTargets; i++)
            {
                into.Add(_counties[i]);
            }
        }

        // ---------------------------------------------------------------- alliances and calls to arms (05 §15.3)

        private void SyncAlliances(World world, Func<CharacterId, CharacterId, MK.Core.GameDate?>? since = null)
        {
            WarExtState e = world.Wars.Ext;

            // Wanted marriage alliances: rulers of different realms joined by a marriage of their close kin or of themselves.
            _wanted.Clear();
            foreach (CharacterId x in world.Characters)
            {
                CharacterId y = world.Characters.Get(x).PrimarySpouse;
                if (y.IsNone || x.Index > y.Index || !WarQueries.IsLiving(world, x) || !WarQueries.IsLiving(world, y))
                {
                    continue;
                }

                CharacterId rx = KinRealm(world, x);
                CharacterId ry = KinRealm(world, y);
                if (rx.IsNone || ry.IsNone || rx == ry || WarQueries.TopLiege(world, rx) == WarQueries.TopLiege(world, ry))
                {
                    continue; // one realm: a free vassal needs no alliance with his own liege (20 §9.5)
                }

                CharacterId a = rx.Index < ry.Index ? rx : ry;
                CharacterId b = rx.Index < ry.Index ? ry : rx;
                bool dup = false;
                for (int i = 0; i < _wanted.Count; i++)
                {
                    dup |= _wanted[i].A == a && _wanted[i].B == b;
                }

                if (!dup)
                {
                    _wanted.Add(new AllianceRecord(a, b, true, since?.Invoke(x, y) ?? world.Date));
                }
            }

            // Keep valid treaty alliances and the marriage ones still wanted (their Since is kept); add the new ones.
            for (int i = e.Alliances.Count - 1; i >= 0; i--)
            {
                AllianceRecord al = e.Alliances[i];
                bool alive = WarQueries.IsLiving(world, al.A) && WarQueries.IsLiving(world, al.B);
                bool keep = alive;
                if (alive && al.Marriage)
                {
                    keep = false;
                    for (int w = 0; w < _wanted.Count; w++)
                    {
                        keep |= _wanted[w].A == al.A && _wanted[w].B == al.B;
                    }
                }
                else if (alive)
                {
                    keep = VassalContracts.ActsFreely(world, al.A) && VassalContracts.ActsFreely(world, al.B)
                        && WarQueries.TopLiege(world, al.A) != WarQueries.TopLiege(world, al.B);
                }

                if (!keep)
                {
                    e.Alliances.RemoveAt(i);
                }
            }

            for (int w = 0; w < _wanted.Count; w++)
            {
                bool have = false;
                for (int i = 0; i < e.Alliances.Count; i++)
                {
                    have |= e.Alliances[i].A == _wanted[w].A && e.Alliances[i].B == _wanted[w].B;
                }

                if (have || AllianceCount(e, _wanted[w].A) >= _x.AllianceMax || AllianceCount(e, _wanted[w].B) >= _x.AllianceMax)
                {
                    continue;
                }

                // A refused call keeps the kinsmen apart for the years of the grudge; then the alliance has its old day again.
                int broken = BrokenIndex(e, _wanted[w].A, _wanted[w].B);
                if (broken >= 0 && e.Broken[broken].Until > world.Date)
                {
                    continue;
                }

                // 20 §9.5: no alliance over the head of a free vassal who is at war with the other side.
                if (!VassalContracts.AtWarAcross(world, _wanted[w].A, _wanted[w].B).IsNone)
                {
                    continue;
                }

                e.Alliances.Add(broken < 0 ? _wanted[w] : new AllianceRecord(_wanted[w].A, _wanted[w].B, true, e.Broken[broken].Since));
                if (broken >= 0)
                {
                    e.Broken.RemoveAt(broken);
                }
            }

            for (int i = e.Broken.Count - 1; i >= 0; i--)
            {
                bool wanted = false;
                for (int w = 0; w < _wanted.Count; w++)
                {
                    wanted |= _wanted[w].A == e.Broken[i].A && _wanted[w].B == e.Broken[i].B;
                }

                if ((!wanted && e.Broken[i].Until <= world.Date) || !WarQueries.IsLiving(world, e.Broken[i].A) || !WarQueries.IsLiving(world, e.Broken[i].B))
                {
                    e.Broken.RemoveAt(i);
                }
            }
        }

        private static int BrokenIndex(WarExtState e, CharacterId a, CharacterId b)
        {
            for (int i = 0; i < e.Broken.Count; i++)
            {
                if (e.Broken[i].A == a && e.Broken[i].B == b)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>True when an alliance (by marriage or treaty) stands between the two rulers.</summary>
        public static bool AreAllied(World world, CharacterId a, CharacterId b)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return Allied(world.Wars.Ext, a, b);
        }

        private static bool Allied(WarExtState e, CharacterId a, CharacterId b)
        {
            for (int i = 0; i < e.Alliances.Count; i++)
            {
                AllianceRecord al = e.Alliances[i];
                if ((al.A == a && al.B == b) || (al.A == b && al.B == a))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Allies of <paramref name="who"/>: a kinsman bound by a treaty too (two records) is one ally.</summary>
        public static int AllianceCount(WarExtState e, CharacterId who)
        {
            if (e is null)
            {
                throw new ArgumentNullException(nameof(e));
            }

            int n = 0;
            for (int i = 0; i < e.Alliances.Count; i++)
            {
                AllianceRecord a = e.Alliances[i];
                if (a.A != who && a.B != who)
                {
                    continue;
                }

                bool twice = false;
                for (int k = 0; a.Marriage && k < e.Alliances.Count; k++)
                {
                    AllianceRecord t = e.Alliances[k];
                    twice |= !t.Marriage && ((t.A == a.A && t.B == a.B) || (t.A == a.B && t.B == a.A));
                }

                n += twice ? 0 : 1;
            }

            return n;
        }

        // The ruler a person's marriage binds (05 §15.3: brothers, sisters and children of the ruler, and the ruler himself; the
        // father's father as before): a titled person binds only himself, then the parents, the father's father, then the brothers
        // and sisters (children of the father or of the mother; the lowest slot of several). The ruler must decide on alliances
        // himself (no liege, or a free vassal, 20 §9.5): a vassal's family binds no alliance of its liege.
        private static CharacterId KinRealm(World world, CharacterId id)
        {
            if (Rules(world, id))
            {
                return VassalContracts.ActsFreely(world, id) ? id : CharacterId.None;
            }

            ref CharacterRow c = ref world.Characters.Get(id);
            CharacterId father = world.Characters.Contains(c.Father) ? c.Father : CharacterId.None;
            CharacterId mother = world.Characters.Contains(c.Mother) ? c.Mother : CharacterId.None;
            bool byFather = Rules(world, father);
            bool byMother = Rules(world, mother);
            if (byFather || byMother)
            {
                return byFather && VassalContracts.ActsFreely(world, father) ? father : byMother && VassalContracts.ActsFreely(world, mother) ? mother : CharacterId.None;
            }

            CharacterId elder = father.IsNone ? CharacterId.None : world.Characters.Get(father).Father;
            if (Rules(world, elder))
            {
                return VassalContracts.ActsFreely(world, elder) ? elder : CharacterId.None;
            }

            CharacterId best = CharacterId.None;
            for (int side = 0; side < 2; side++)
            {
                CharacterId parent = side == 0 ? father : mother;
                if (parent.IsNone)
                {
                    continue;
                }

                ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, parent);
                for (int i = 0; i < kids.Length; i++)
                {
                    if (kids[i] != id && Rules(world, kids[i]) && VassalContracts.ActsFreely(world, kids[i]) && (best.IsNone || kids[i].Index < best.Index))
                    {
                        best = kids[i];
                    }
                }
            }

            return best;
        }

        // A living holder of some title.
        private static bool Rules(World world, CharacterId id)
            => !id.IsNone && WarQueries.IsLiving(world, id) && world.Indexes.TitlesOf(world, id).Length > 0;

        /// <summary>
        /// The marriage alliances that stand on day 0 (05 §15.3, 20 §5.4), with the day of the wedding as their start when the
        /// content knows it: <paramref name="since"/> gives the wedding day of a couple, or null (then the start is today).
        /// </summary>
        public void SeedAlliances(World world, Func<CharacterId, CharacterId, MK.Core.GameDate?> since)
        {
            if (world is null || since is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(since));
            }

            SyncAlliances(world, since);
        }

        /// <summary>Checks a treaty alliance proposal: null when it can be concluded.</summary>
        public string? CheckAlliance(World world, CharacterId author, CharacterId partner)
        {
            if (!WarQueries.IsLiving(world, partner) || partner == author)
            {
                return "unknown partner";
            }

            if (!VassalContracts.ActsFreely(world, author) || !VassalContracts.ActsFreely(world, partner))
            {
                return "only independent rulers conclude alliances";
            }

            // 20 §9.5: a free vassal's own policy stays within the peace with his liege.
            CharacterId authorTop = WarQueries.TopLiege(world, author);
            CharacterId partnerTop = WarQueries.TopLiege(world, partner);
            if (authorTop == partnerTop)
            {
                return "a liege and his free vassal need no alliance";
            }

            if ((authorTop != author || partnerTop != partner) && !WarQueries.EnemyWar(world, authorTop, partnerTop).IsNone)
            {
                return "the liege is at war with the partner";
            }

            // The same peace from the other side: a ruler makes no ally of the man his free vassal is fighting.
            CharacterId fighting = VassalContracts.AtWarAcross(world, author, partner);
            if (!fighting.IsNone)
            {
                return WarQueries.TopLiege(world, fighting) == author ? "a free vassal of the author is at war with the partner" : "a free vassal of the partner is at war with the author";
            }

            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Alliances.Count; i++)
            {
                AllianceRecord al = e.Alliances[i];
                if (!al.Marriage && ((al.A == author && al.B == partner) || (al.A == partner && al.B == author)))
                {
                    return "already allied";
                }
            }

            if (AllianceCount(e, author) >= _x.AllianceMax || AllianceCount(e, partner) >= _x.AllianceMax)
            {
                return "too many alliances";
            }

            if (!WarQueries.EnemyWar(world, author, partner).IsNone)
            {
                return "at war";
            }

            if (Opinion(world, partner, author) < _x.AiAllianceAccept)
            {
                return "the partner refuses";
            }

            return null;
        }

        /// <summary>Concludes a treaty alliance (both ways); the lead (<paramref name="author"/>) is A.</summary>
        public void Ally(World world, CharacterId author, CharacterId partner)
        {
            world.Wars.Ext.Alliances.Add(new AllianceRecord(author, partner, false, world.Date));
        }

        /// <summary>
        /// Calls the allies of both leaders to a freshly declared war (05 §15.3). Marriage allies come only to the defence;
        /// treaty allies to both sides. A partner joins when its opinion of the caller allows it, it is independent and free of
        /// truces with the enemy; a refusal costs prestige and opinion and breaks the alliance. Leagues of neighbours join the
        /// defender when the attacker's alarm is high.
        /// </summary>
        public void OnDeclared(World world, WarId war)
        {
            WarExtState e = world.Wars.Ext;
            DefendOwnLand(world, war);
            WarRow w = world.Wars.Wars.Get(war);
            for (int side = 0; side < 2; side++)
            {
                CharacterId caller = side == 0 ? w.Attacker : w.Defender;
                CharacterId enemy = side == 0 ? w.Defender : w.Attacker;
                WarSide ws = side == 0 ? WarSide.Attacker : WarSide.Defender;
                for (int i = e.Alliances.Count - 1; i >= 0; i--)
                {
                    AllianceRecord al = e.Alliances[i];
                    CharacterId partner = al.A == caller ? al.B : al.B == caller ? al.A : CharacterId.None;
                    if (partner.IsNone || (al.Marriage && side == 0 && _x.MarriageDefensiveOnly))
                    {
                        continue;
                    }

                    if (!WarQueries.IsLiving(world, partner) || world.Wars.DirectSide(war, partner) != WarSide.None)
                    {
                        continue;
                    }

                    // 05 §15.3: a partner allied to both leaders stays out without penalty (no war against its other ally).
                    // 20 §9.5: a free vassal comes too, but never against his liege's realm, its allies or its truces.
                    bool bound = !VassalContracts.ActsFreely(world, partner) || VassalContracts.CheckOwnWar(world, partner, WarQueries.TopLiege(world, enemy)) != null || world.Wars.HasTruce(partner, enemy, world.Date)
                        || partner == enemy || (world.Characters.Get(partner).Flags & CharacterFlags.Player) != 0
                        || Allied(e, partner, enemy) || HostCallWaits(world, partner, enemy);
                    if (bound)
                    {
                        continue;
                    }

                    if (Opinion(world, partner, caller) >= _x.CallMinOpinion)
                    {
                        Join(world, war, partner, ws);
                    }
                    else
                    {
                        world.EnsureRuler(partner).Prestige -= _x.RefusePrestige;
                        e.Opinions.Add(new OpinionMod(caller, partner, _x.RefuseOpinion, world.Date.AddYears(_x.RefuseOpinionYears)));
                        e.Alliances.RemoveAt(i);
                        if (al.Marriage)
                        {
                            e.Broken.Add(new BrokenAlliance(al.A, al.B, al.Since, world.Date.AddYears(_x.RefuseOpinionYears)));
                        }
                    }
                }
            }

            // Alarm of an offensive war and the league of the worried.
            Fx alarm = AddAlarm(world, w.Attacker, _x.AlarmPerOffensiveWar);
            if (alarm >= _x.LeagueThreshold)
            {
                JoinLeague(world, war, w, alarm);
            }
        }

        // 20 §9.5: a free vassal whose land is the goal of the war fights beside his liege with his whole levy, whatever he thinks of
        // him. (The defender of the war is the top of the realm; the other vassals send their share to him.)
        private void DefendOwnLand(World world, WarId war)
        {
            for (int i = 0; i < world.Wars.Targets.Count; i++)
            {
                if (world.Wars.Targets[i].War != war)
                {
                    continue;
                }

                CharacterId holder = WarQueries.CountyHolder(world, world.Wars.Targets[i].County);
                CharacterId defender = world.Wars.Wars.Get(war).Defender;
                if (!VassalContracts.IsFree(world, holder) || world.Wars.DirectSide(war, holder) != WarSide.None || !WarQueries.InRealmOf(world, holder, defender))
                {
                    continue;
                }

                Join(world, war, holder, WarSide.Defender);
                ref WarRow w = ref world.Wars.Wars.Get(war);
                w.DefenderStrength = Mobilization.FullStrength(world, Bal, _rules, defender) + Mobilization.FullStrength(world, Bal, _rules, holder); // his men are his own now
            }
        }

        private void Join(World world, WarId war, CharacterId who, WarSide side)
        {
            world.Wars.Participants.Add(new WarParticipant(war, who, side));
            ref WarRow row = ref world.Wars.Wars.Get(war);
            int str = Mobilization.FullStrength(world, Bal, _rules, who);
            if (side == WarSide.Attacker)
            {
                row.AttackerStrength += str;
            }
            else
            {
                row.DefenderStrength += str;
            }
        }

        private void JoinLeague(World world, WarId war, in WarRow w, Fx alarm)
        {
            Fx chance = _x.LeagueJoinChance * _x.LeagueDifficultyScale[(int)_rules.Difficulty] * (alarm / _x.LeagueThreshold);
            Leaders(world);
            int joined = 0;
            for (int i = 0; i < _leaders.Count && joined < _x.LeagueMaxMembers; i++)
            {
                CharacterId n = _leaders[i];
                if (n == w.Attacker || n == w.Defender || world.Wars.DirectSide(war, n) != WarSide.None
                    || (world.Characters.Get(n).Flags & CharacterFlags.Player) != 0 || world.Wars.HasTruce(n, w.Attacker, world.Date)
                    || !WarDiplomacy.BordersRealms(world, n, w.Defender))
                {
                    continue;
                }

                Rng rng = Rng.For(world.Seed, StreamLeague, world.Date.Days.ToUlong(), war.Packed, n.Packed);
                if (rng.Chance(Clamp(chance, Fx.Zero, Fx.One)))
                {
                    Join(world, war, n, WarSide.Defender);
                    joined++;
                }
            }
        }

        // ---------------------------------------------------------------- alarm

        private Fx AddAlarm(World world, CharacterId who, Fx amount)
        {
            TitleId key = world.Characters.Get(who).PrimaryTitle;
            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Alarm.Count; i++)
            {
                if (e.Alarm[i].Title == key)
                {
                    AlarmRow r = e.Alarm[i];
                    r.Value += amount;
                    r.Last = world.Date;
                    e.Alarm[i] = r;
                    return r.Value;
                }
            }

            e.Alarm.Add(new AlarmRow { Title = key, Value = amount, Last = world.Date });
            return amount;
        }

        /// <summary>Alarm points around the realm of <paramref name="who"/>.</summary>
        public Fx AlarmOf(World world, CharacterId who)
        {
            TitleId key = world.Characters.Get(who).PrimaryTitle;
            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Alarm.Count; i++)
            {
                if (e.Alarm[i].Title == key)
                {
                    return e.Alarm[i].Value;
                }
            }

            return Fx.Zero;
        }

        private void DecayAlarm(World world)
        {
            WarExtState e = world.Wars.Ext;
            for (int i = e.Alarm.Count - 1; i >= 0; i--)
            {
                AlarmRow r = e.Alarm[i];
                bool peaceful = world.Date.Days - r.Last.Days > _x.AlarmPeacefulYears * 365;
                Fx dec = (peaceful ? _x.AlarmDecayPeaceful : _x.AlarmDecayPerYear) / 12;
                r.Value -= dec;
                if (r.Value <= Fx.Zero)
                {
                    e.Alarm.RemoveAt(i);
                }
                else
                {
                    e.Alarm[i] = r;
                }
            }
        }

        // ---------------------------------------------------------------- peace hook

        /// <summary>Called by <see cref="WarDiplomacy.MakePeace"/> before the war row is deleted.</summary>
        public void OnPeace(World world, WarId war, in WarRow w, WarOutcome outcome)
        {
            WarExtState e = world.Wars.Ext;
            if (outcome == WarOutcome.AttackerWon)
            {
                AddAlarm(world, w.Attacker, _x.AlarmPerCounty * Math.Max(1, WarDiplomacy.TargetCount(world, war)));
            }
            else if (outcome == WarOutcome.DefenderWon && w.CasusBelli == CasusBelli.Conquest && world.Rulers.Contains(w.Attacker))
            {
                world.Rulers.Get(w.Attacker).Prestige -= _x.ConquestFailurePrestige;
            }

            if (outcome != WarOutcome.Invalidated && w.CasusBelli != CasusBelli.Independence)
            {
                e.Cooldowns.Add(new OpinionMod(w.Attacker, w.Defender, 0, world.Date.AddDays(30 * _x.AiCooldownMonths)));
            }

            // Truces for the allies joined against each other's leaders (so a coalition cannot resume at once).
            for (int i = 0; i < world.Wars.Participants.Count; i++)
            {
                WarParticipant p = world.Wars.Participants[i];
                if (p.War != war || p.Character == w.Attacker || p.Character == w.Defender || outcome == WarOutcome.Invalidated)
                {
                    continue;
                }

                CharacterId foe = p.Side == WarSide.Attacker ? w.Defender : w.Attacker;
                if (WarQueries.IsLiving(world, p.Character) && WarQueries.IsLiving(world, foe))
                {
                    world.Wars.Truces.Add(new Truce(p.Character, foe, world.Date.AddYears(_rules.TruceYears)));
                }
            }
        }

        private void Expire(World world)
        {
            WarExtState e = world.Wars.Ext;
            Trim(e.Opinions, world.Date);
            Trim(e.Cooldowns, world.Date);
            Trim(e.RaidedLately, world.Date);
            for (int i = e.Grievances.Count - 1; i >= 0; i--)
            {
                if (e.Grievances[i].Until <= world.Date || !WarQueries.IsLiving(world, e.Grievances[i].Victim))
                {
                    e.Grievances.RemoveAt(i);
                }
            }

            for (int i = e.Danegeld.Count - 1; i >= 0; i--)
            {
                if (e.Danegeld[i].Until <= world.Date)
                {
                    e.Danegeld.RemoveAt(i);
                }
            }
        }

        private static void Trim(List<OpinionMod> list, MK.Core.GameDate now)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Until <= now)
                {
                    list.RemoveAt(i);
                }
            }
        }
    }

    internal static class WarExtU
    {
        public static ulong ToUlong(this int v) => unchecked((ulong)(long)v);
    }
}
