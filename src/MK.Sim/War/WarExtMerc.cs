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
        // ---------------------------------------------------------------- mercenaries (05 §14.9, 11 §7.3)

        /// <summary>Builds the market from the catalogue: one row per historical definition, <c>Instances</c> rows per generic type.</summary>
        public static void InitMarket(World world, WarRules rules, IReadOnlyList<WarbandDef> historical)
        {
            WarCatalog cat = world.Wars.Catalog;
            cat.Defs.Clear();
            WarExtState e = world.Wars.Ext;
            e.Companies.Clear();
            for (int i = 0; i < historical.Count; i++)
            {
                cat.Defs.Add(historical[i]);
                e.Companies.Add(new CompanyRow { Def = cat.Defs.Count - 1 });
            }

            foreach (GenericCompanyDef g in rules.Mercenaries.Generic)
            {
                var d = new WarbandDef
                {
                    Id = "gen." + g.Id,
                    NameRu = g.NameRu,
                    From = GameDate.StartOfYear(g.From),
                    Until = GameDate.EndOfYear(g.Until),
                };
                for (int k = 0; k < 6; k++)
                {
                    d.Composition[k] = g.Composition[k];
                }

                cat.Defs.Add(d);
                for (int n = 0; n < g.Instances; n++)
                {
                    e.Companies.Add(new CompanyRow { Def = cat.Defs.Count - 1 });
                }
            }
        }

        private Fx PriceIndex(World world) => Bal.Economy.PriceIndexAt(world.Date.Year);

        private int HiredCount(WarExtState e)
        {
            int n = 0;
            for (int i = 0; i < e.Companies.Count; i++)
            {
                n += e.Companies[i].State == CompanyState.Hired ? 1 : 0;
            }

            return n;
        }

        /// <summary>Monthly upkeep of a company for an employer: <c>×1,5</c> over the retinue rate, with the demand surcharge.</summary>
        public Fx CompanyUpkeep(World world, CharacterId employer, WarbandDef def)
        {
            int gov = world.Rulers.Contains(employer) ? world.Rulers.Get(employer).Government : 0;
            Fx sum = Fx.Zero;
            for (int k = 0; k < 6; k++)
            {
                if (def.Composition[k] > 0)
                {
                    sum += EconomyMath.RegimentUpkeep(Bal, (RegimentKind)k, PriceIndex(world), gov) * def.Composition[k];
                }
            }

            // 11 §7.3: Спрос = 1 + 0,1 × hired, and Спрос itself (not the surcharge) is capped at 1,5.
            Fx demand = Fx.Min(_rules.Mercenaries.DemandCap, Fx.One + (_rules.Mercenaries.DemandPerHired * HiredCount(world.Wars.Ext)));
            return sum * _rules.Mercenaries.UpkeepMultiplier * demand;
        }

        /// <summary>Upfront price: the share of the annual upkeep of the regiments at the retinue rate (05 §14.9: 30 %), with the demand surcharge.</summary>
        public Fx CompanyPrice(World world, CharacterId employer, WarbandDef def)
        {
            Fx monthly = CompanyUpkeep(world, employer, def) / _rules.Mercenaries.UpkeepMultiplier;
            return monthly * 12 * _rules.Mercenaries.UpfrontShare;
        }

        /// <summary>Checks hiring a company: null when valid.</summary>
        public string? CheckHire(World world, CharacterId employer, int company)
        {
            WarExtState e = world.Wars.Ext;
            if (company < 0 || company >= e.Companies.Count)
            {
                return "unknown company";
            }

            CompanyRow c = e.Companies[company];
            WarbandDef def = world.Wars.Catalog.Defs[c.Def];
            if (!WarQueries.IsLiving(world, employer) || world.Indexes.TitlesOf(world, employer).Length == 0)
            {
                return "employer is dead or holds no title";
            }

            if (!world.Wars.IsAtWar(employer))
            {
                return "mercenaries are hired only at war";
            }

            if (c.State != CompanyState.Free || world.Date < def.From || world.Date > def.Until)
            {
                return "company is not on the market";
            }

            RulerRow r = world.EnsureRuler(employer);
            if ((int)r.DebtStage >= _rules.Mercenaries.DebtBanStage)
            {
                return "the treasury is in debt";
            }

            // Hirers (content model WarbandHirers): the culture OR the faith family must be listed; empty lists admit anyone.
            ref CharacterRow ch = ref world.Characters.Get(employer);
            if (def.HirerCultures.Count > 0 || def.HirerFaiths.Count > 0)
            {
                bool ok = def.HirerCultures.Contains(ch.Culture);
                // A listed faith is a family prefix (chr, norse…) or a full faith ID (chr_latin), as the content model documents.
                string? fam = WarQueries.FaithFamily(ch.Faith);
                string? faith = ch.Faith > 0 && ch.Faith <= MK.Content.Validation.ReferenceData.Faiths.Count
                    ? MK.Content.Validation.ReferenceData.Faiths[ch.Faith - 1] : null;
                for (int i = 0; i < def.HirerFaiths.Count; i++)
                {
                    ok |= def.HirerFaiths[i] == fam || def.HirerFaiths[i] == faith;
                }

                if (!ok)
                {
                    return "the company does not serve this culture or faith";
                }
            }

            CountyId cap = WarQueries.Capital(world, employer);
            CountyId from = world.Counties.Contains(def.Base) ? def.Base : cap;
            if (!world.Counties.Contains(cap))
            {
                return "employer has no capital";
            }

            _pf.Run(world.Adjacency, _rules.Travel, from);
            if (!_pf.Reachable(cap) || _pf.Distance(cap) > _rules.Mercenaries.MaxDistanceDays)
            {
                return "the company is too far away";
            }

            if (r.Gold < CompanyPrice(world, employer, def))
            {
                return "not enough gold";
            }

            return null;
        }

        /// <summary>Hires a company that passed <see cref="CheckHire"/>: pays the upfront price, forms the army at the base.</summary>
        public void Hire(World world, CharacterId employer, int company)
        {
            WarExtState e = world.Wars.Ext;
            CompanyRow c = e.Companies[company];
            WarbandDef def = world.Wars.Catalog.Defs[c.Def];
            Fx price = CompanyPrice(world, employer, def);
            Fx upkeep = CompanyUpkeep(world, employer, def);
            Treasury.Spend(world, employer, GoldFlow.MercenaryHire, price);
            CountyId at = world.Counties.Contains(def.Base) ? def.Base : WarQueries.Capital(world, employer);
            var row = new ArmyRow
            {
                Owner = employer,
                Location = at,
                State = ArmyState.Mustering,
                Supply = Fx16.One,
                ArrivedOn = world.Date,
                ReadyOn = world.Date.AddDays(_rules.Mercenaries.MusterDays),
                BusyUntil = world.Date,
                WaypointIndex = 4,
            };
            for (int k = 0; k < 6; k++)
            {
                if (def.Composition[k] > 0)
                {
                    row.SetRegimentMen((RegimentKind)k, def.Composition[k] * _rules.RegimentSize);
                }
            }

            row.RecountMen();
            ArmyId id = world.Armies.Create(row);
            c.State = CompanyState.Hired;
            c.Employer = employer;
            c.Until = world.Date.AddYears(_rules.Mercenaries.TermYears);
            c.Army = id;
            c.Upkeep = upkeep;
            c.Unpaid = 0;
            e.Companies[company] = c;
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Raised, WarId.None, at, employer, CharacterId.None, row.Men));
        }

        private void Release(World world, int company, CompanyState next)
        {
            WarExtState e = world.Wars.Ext;
            CompanyRow c = e.Companies[company];
            if (!c.Army.IsNone && world.Armies.Contains(c.Army))
            {
                Mobilization.Disband(world, c.Army);
            }

            c.State = next;
            c.Employer = CharacterId.None;
            c.Army = ArmyId.None;
            c.Upkeep = Fx.Zero;
            c.Unpaid = 0;
            c.Until = world.Date.AddDays(30 * _rules.Mercenaries.RecoverMonths);
            e.Companies[company] = c;
        }

        private void MercMonthly(World world)
        {
            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Companies.Count; i++)
            {
                CompanyRow c = e.Companies[i];
                WarbandDef def = world.Wars.Catalog.Defs[c.Def];
                if (world.Date > def.Until && c.State != CompanyState.Gone)
                {
                    Release(world, i, CompanyState.Gone);
                    continue;
                }

                if (c.State == CompanyState.Resting && c.Until <= world.Date)
                {
                    c.State = CompanyState.Free;
                    e.Companies[i] = c;
                }
                else if (c.State == CompanyState.Hired)
                {
                    if (!WarQueries.IsLiving(world, c.Employer) || c.Until <= world.Date)
                    {
                        Release(world, i, CompanyState.Resting);
                        continue;
                    }

                    RulerRow rr = world.EnsureRuler(c.Employer);
                    if (rr.Gold >= c.Upkeep)
                    {
                        Treasury.Spend(world, c.Employer, GoldFlow.MercenaryUpkeep, c.Upkeep);
                        c.Unpaid = 0;
                    }
                    else
                    {
                        c.Unpaid++;
                        Rng rng = Rng.For(world.Seed, StreamMerc, world.Date.Days.ToUlong(), (ulong)i);
                        if (c.Unpaid >= _rules.Mercenaries.UnpaidDefectMonths || rng.Chance(_rules.Mercenaries.UnpaidLeaveChance))
                        {
                            Release(world, i, CompanyState.Resting);
                            continue;
                        }
                    }

                    e.Companies[i] = c;
                }
            }

            if (_x.AiHireMercenaries && world.Wars.Wars.Count > 0)
            {
                AiHire(world);
            }
        }

        private void AiHire(World world)
        {
            WarExtState e = world.Wars.Ext;
            _scratchA.Clear();
            for (int i = 0; i < world.Wars.Participants.Count; i++)
            {
                CharacterId p = world.Wars.Participants[i].Character;
                if (!_scratchA.Contains(p))
                {
                    _scratchA.Add(p);
                }
            }

            _scratchA.Sort((a, b) => a.Index.CompareTo(b.Index));
            for (int i = 0; i < _scratchA.Count; i++)
            {
                CharacterId p = _scratchA[i];
                if (!WarQueries.IsLiving(world, p) || (world.Characters.Get(p).Flags & CharacterFlags.Player) != 0 || HasCompany(e, p))
                {
                    continue;
                }

                // Own side against the other side by war scores (strengths at the declaration plus the leaders' fresh strength).
                Fx ratio = SideRatio(world, p);
                if (ratio > _x.AiHireForecastMax)
                {
                    continue;
                }

                for (int c = 0; c < e.Companies.Count; c++)
                {
                    if (e.Companies[c].State == CompanyState.Free && CheckHire(world, p, c) == null)
                    {
                        Hire(world, p, c);
                        break;
                    }
                }
            }
        }

        private static bool HasCompany(WarExtState e, CharacterId p)
        {
            for (int i = 0; i < e.Companies.Count; i++)
            {
                if (e.Companies[i].State == CompanyState.Hired && e.Companies[i].Employer == p)
                {
                    return true;
                }
            }

            return false;
        }

        private Fx SideRatio(World world, CharacterId p)
        {
            foreach (WarId w in world.Wars.Wars)
            {
                WarSide s = world.Wars.DirectSide(w, p);
                if (s == WarSide.None)
                {
                    continue;
                }

                WarRow row = world.Wars.Wars.Get(w);
                int mine = s == WarSide.Attacker ? row.AttackerStrength : row.DefenderStrength;
                int theirs = s == WarSide.Attacker ? row.DefenderStrength : row.AttackerStrength;
                return Fx.FromRatio(mine, Math.Max(1, theirs));
            }

            return Fx.One * 100;
        }

        private void MercClean(World world)
        {
            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Companies.Count; i++)
            {
                CompanyRow c = e.Companies[i];
                if (c.State == CompanyState.Hired && (!world.Armies.Contains(c.Army) || !WarQueries.IsLiving(world, c.Employer)))
                {
                    Release(world, i, CompanyState.Resting);
                }
            }
        }

        // ---------------------------------------------------------------- raids (05 §14.9, 11 §7.4)

        /// <summary>True when the ruler's custom lets it raid (05 §14.9): raider culture or pagan faith; Christian raider cultures only until the custom's end year.</summary>
        public bool CanRaid(World world, CharacterId raider)
        {
            if (!_x.RaidsEnabled || !WarQueries.IsLiving(world, raider) || world.Indexes.TitlesOf(world, raider).Length == 0)
            {
                return false;
            }

            ref CharacterRow c = ref world.Characters.Get(raider);
            bool pagan = c.Faith > 0 && c.Faith <= 62 && (_x.RaidFaithMask & (1L << c.Faith)) != 0;
            bool culture = c.Culture > 0 && c.Culture <= 62 && (_x.RaidCultureMask & (1L << c.Culture)) != 0;
            return pagan || (culture && world.Date.Year < _x.RaidCustomEndYear);
        }

        /// <summary>Checks a raid on <paramref name="target"/>: null when valid.</summary>
        public string? CheckRaid(World world, CharacterId raider, CountyId target)
        {
            if (!CanRaid(world, raider))
            {
                return "the ruler's customs do not allow raids";
            }

            if (!world.Counties.Contains(target))
            {
                return "unknown county";
            }

            CharacterId h = WarQueries.CountyHolder(world, target);
            if (h.IsNone || WarQueries.InRealmOf(world, h, raider))
            {
                return "target is not a foreign county";
            }

            CharacterId victim = WarQueries.TopLiege(world, h);
            if (world.Wars.HasTruce(raider, victim, world.Date))
            {
                return "truce or danegeld with the victim";
            }

            if (WarQueries.FortLevel(world, _rules, target) >= _x.RaidImmuneFort)
            {
                return "the county is too well fortified";
            }

            WarExtState e = world.Wars.Ext;
            for (int i = 0; i < e.Raids.Count; i++)
            {
                if (e.Raids[i].Raider == raider)
                {
                    return "a raid is already under way";
                }
            }

            if (world.Wars.IsAtWar(raider))
            {
                return "a ruler at war does not raid";
            }

            CountyId cap = WarQueries.Capital(world, raider);
            if (!world.Counties.Contains(cap))
            {
                return "no capital";
            }

            _pf.Run(world.Adjacency, _rules.Travel, cap);
            if (!_pf.Reachable(target) || _pf.Distance(target) > _x.RaidMaxTravelDays)
            {
                return "target is out of reach";
            }

            if (RaidMen(world, raider) < _x.RaidMinMen)
            {
                return "too few men";
            }

            return null;
        }

        private int RaidMen(World world, CharacterId raider)
            => (_x.RaidArmyShare * Mobilization.AvailableLevy(world, Bal, _rules, raider)).FloorToInt();

        /// <summary>Sends a raid army to <paramref name="target"/>.</summary>
        public void StartRaid(World world, CharacterId raider, CountyId target)
        {
            WarExtState e = world.Wars.Ext;
            CountyId cap = WarQueries.Capital(world, raider);
            var row = new ArmyRow
            {
                Owner = raider,
                Location = cap,
                State = ArmyState.Mustering,
                Supply = Fx16.One,
                LevyMen = RaidMen(world, raider),
                ArrivedOn = world.Date,
                ReadyOn = world.Date.AddDays(_x.RaidMusterDays),
                BusyUntil = world.Date,
                WaypointIndex = 4,
            };
            row.RecountMen();
            ArmyAi.Order(ref row, ArmyOrder.Move, target, ArmyId.None);
            ArmyId id = world.Armies.Create(row);
            Mobilization.SyncRaisedLevy(world, raider);
            e.Raids.Add(new RaidRow { Army = id, Raider = raider, Target = target, Home = cap, Phase = RaidPhase.Out, Began = world.Date });

            // An AI victim may buy the raiders off at the news of the raid (11 §7.4): half the time, when it is cheap enough.
            CharacterId h = WarQueries.CountyHolder(world, target);
            CharacterId victim = h.IsNone ? CharacterId.None : WarQueries.TopLiege(world, h);
            if (!victim.IsNone && WarQueries.IsLiving(world, victim) && (world.Characters.Get(victim).Flags & CharacterFlags.Player) == 0
                && world.Rulers.Contains(victim) && DanegeldCost(world, victim, raider) <= world.Rulers.Get(victim).Gold * _x.DanegeldAiMaxGoldShare
                && CheckDanegeld(world, victim, raider) == null)
            {
                Rng rng = Rng.For(world.Seed, StreamRaid, world.Date.Days.ToUlong(), victim.Packed, raider.Packed);
                if (rng.Chance(Fx.Half))
                {
                    PayDanegeld(world, victim, raider);
                }
            }
        }

        private void RaidMonthly(World world)
        {
            if (!_x.RaidsEnabled)
            {
                return;
            }

            WarExtState e = world.Wars.Ext;

            // AI raiders.
            if (world.Adjacency == null)
            {
                return;
            }

            Leaders(world);
            _scratchA.Clear();
            _scratchA.AddRange(_leaders);
            for (int i = 0; i < _scratchA.Count; i++)
            {
                CharacterId r = _scratchA[i];
                if ((world.Characters.Get(r).Flags & CharacterFlags.Player) != 0 || !CanRaid(world, r))
                {
                    continue;
                }

                Fx chance = _x.RaidAiChancePerMonth;
                RulerRow rr = world.EnsureRuler(r);
                if (_x.RaidGoldPressure > 0 && rr.Gold < rr.Md12 * 3)
                {
                    chance *= 2;
                }

                Rng rng = Rng.For(world.Seed, StreamRaid, world.Date.Days.ToUlong(), r.Packed);
                if (!rng.Chance(chance))
                {
                    continue;
                }

                CountyId t = PickRaidTarget(world, r);
                if (!t.IsNone && CheckRaid(world, r, t) == null)
                {
                    StartRaid(world, r, t);
                }
            }
        }

        private CountyId PickRaidTarget(World world, CharacterId raider)
        {
            CountyId cap = WarQueries.Capital(world, raider);
            if (!world.Counties.Contains(cap))
            {
                return CountyId.None;
            }

            _pf.Run(world.Adjacency, _rules.Travel, cap);
            CountyId best = CountyId.None;
            Fx bestScore = Fx.Zero;
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (h.IsNone || WarQueries.InRealmOf(world, h, raider) || !_pf.Reachable(c) || _pf.Distance(c) > _x.RaidMaxTravelDays
                    || WarQueries.FortLevel(world, _rules, c) >= _x.RaidImmuneFort || world.Wars.HasTruce(raider, WarQueries.TopLiege(world, h), world.Date))
                {
                    continue;
                }

                Fx score = EconomyMath.CountyIncome(world, Bal, c) / (Fx.One + _pf.Distance(c));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            return best;
        }

        /// <summary>Daily step of raids: pillage on arrival, go home with the loot, deliver it.</summary>
        public void RaidDaily(World world)
        {
            WarExtState e = world.Wars.Ext;
            for (int i = e.Raids.Count - 1; i >= 0; i--)
            {
                RaidRow r = e.Raids[i];
                if (!world.Armies.Contains(r.Army) || !WarQueries.IsLiving(world, r.Raider))
                {
                    e.Raids.RemoveAt(i);
                    continue;
                }

                ref ArmyRow a = ref world.Armies.Get(r.Army);
                if (a.State == ArmyState.Mustering || !a.NextCounty.IsNone || world.Date < a.BusyUntil)
                {
                    continue;
                }

                if (r.Phase == RaidPhase.Out && a.Location == r.Target)
                {
                    r.Loot += Pillage(world, r, a.Men);
                    r.Done++;
                    CountyId next = r.Done < _x.RaidMaxTargets && r.Loot < _x.RaidCapacityPerMan * a.Men ? NextTarget(world, r, a.Location) : CountyId.None;
                    a.BusyUntil = world.Date.AddDays(_x.RaidDaysPerCounty);
                    if (next.IsNone)
                    {
                        r.Phase = RaidPhase.Home;
                        ArmyAi.Order(ref a, ArmyOrder.Move, r.Home, ArmyId.None);
                    }
                    else
                    {
                        r.Target = next;
                        ArmyAi.Order(ref a, ArmyOrder.Move, next, ArmyId.None);
                    }

                    a.State = ArmyState.Idle;
                    e.Raids[i] = r;
                }
                else if (r.Phase == RaidPhase.Home && a.Location == r.Home)
                {
                    Deliver(world, r);
                    Mobilization.Disband(world, r.Army);
                    e.Raids.RemoveAt(i);
                }
                else if (a.Order == ArmyOrder.None)
                {
                    ArmyAi.Order(ref a, ArmyOrder.Move, r.Phase == RaidPhase.Out ? r.Target : r.Home, ArmyId.None);
                }
            }
        }

        private CountyId NextTarget(World world, in RaidRow r, CountyId from)
        {
            _pf.Run(world.Adjacency, _rules.Travel, from);
            CountyId best = CountyId.None;
            Fx bestD = Fx.MaxValue;
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (h.IsNone || c == from || WarQueries.InRealmOf(world, h, r.Raider) || !_pf.Reachable(c) || _pf.Distance(c) > _x.RaidMaxTravelDays / 2
                    || WarQueries.FortLevel(world, _rules, c) >= _x.RaidImmuneFort || world.Wars.HasTruce(r.Raider, WarQueries.TopLiege(world, h), world.Date))
                {
                    continue;
                }

                if (_pf.Distance(c) < bestD)
                {
                    bestD = _pf.Distance(c);
                    best = c;
                }
            }

            return best;
        }

        // Loot of one county (11 §7.4): income × months × (1 − 0,2 × fort), a repeat raid pays a quarter, capped by the army's capacity.
        private Fx Pillage(World world, in RaidRow r, int men)
        {
            WarExtState e = world.Wars.Ext;
            CountyId c = r.Target;
            Fx income = EconomyMath.CountyIncome(world, Bal, c);
            int fort = WarQueries.FortLevel(world, _rules, c);
            Fx loot = income * _x.RaidLootMonths * Fx.Max(Fx.Zero, Fx.One - (_x.RaidFortFactor * fort));
            bool repeat = false;
            for (int i = 0; i < e.RaidedLately.Count; i++)
            {
                repeat |= e.RaidedLately[i].Value == c.Index;
            }

            if (repeat)
            {
                loot *= _x.RaidRepeatMultiplier;
            }

            // Ёмкость bounds the whole baggage of the raid (11 §7.4), not each county: only the room left is filled.
            loot = Fx.Min(loot, Fx.Max(Fx.Zero, (_x.RaidCapacityPerMan * men) - r.Loot));
            ref CountyRow row = ref world.Counties.Get(c);
            row.Development = (byte)Math.Max(0, row.Development - _x.RaidDevelopmentLoss);
            row.Control = (byte)Math.Max(0, row.Control - _x.RaidControlLoss);
            e.RaidedLately.Add(new OpinionMod(r.Raider, CharacterId.None, c.Index, world.Date.AddYears(_x.RaidRepeatYears)));
            CharacterId victim = WarQueries.TopLiege(world, WarQueries.CountyHolder(world, c));
            if (!victim.IsNone && WarQueries.IsLiving(world, victim))
            {
                e.Opinions.Add(new OpinionMod(victim, r.Raider, _x.RaidVictimOpinion, world.Date.AddYears(_x.RaidVictimOpinionYears)));
                e.Grievances.Add(new Grievance(victim, r.Raider, world.Date.AddYears(_x.RetaliationYears)));
            }

            AddAlarm(world, r.Raider, _x.AlarmPerRaid);
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.Occupied, WarId.None, c, r.Raider, victim, loot));
            return loot;
        }

        private void Deliver(World world, in RaidRow r)
        {
            Treasury.Earn(world, r.Raider, GoldFlow.RaidLoot, r.Loot);
            ref RulerRow rr = ref world.EnsureRuler(r.Raider);
            Fx md = Fx.Max(Fx.One, rr.Md12);
            int tens = (r.Loot / md * 10).FloorToInt();
            Fx prestige = Fx.Min(_x.RaidPrestigeCap, _x.RaidPrestigePer10 * tens * TierOf(world, r.Raider));
            rr.Prestige += prestige;
        }

        // ---------------------------------------------------------------- danegeld (11 §7.4 «Откуп»)

        /// <summary>
        /// The price of buying off <paramref name="raider"/>: <c>4 × МД12 × 1,5^(n−1)</c>, n − 1 the danegelds the payer has paid
        /// to the raider's house (or to the raider, when houseless) within the remembered period (11 §7.4).
        /// </summary>
        public Fx DanegeldCost(World world, CharacterId payer, CharacterId raider)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarExtState e = world.Wars.Ext;
            HouseId house = world.Characters.Contains(raider) ? world.Characters.Get(raider).House : HouseId.None;
            int n = 0;
            for (int i = 0; i < e.Danegeld.Count; i++)
            {
                DanegeldRecord d = e.Danegeld[i];
                if (d.Payer != payer)
                {
                    continue;
                }

                bool same = d.Raider == raider
                    || (!house.IsNone && world.Characters.Contains(d.Raider) && world.Characters.Get(d.Raider).House == house);
                n += same ? 1 : 0;
            }

            Fx cost = _x.DanegeldBase * Fx.Max(Fx.One, world.EnsureRuler(payer).Md12);
            for (int i = 0; i < n; i++)
            {
                cost *= _x.DanegeldGrowth;
            }

            return cost;
        }

        /// <summary>Checks a danegeld: the payer's realm is the target of a raid of <paramref name="raider"/>. Null when valid.</summary>
        public string? CheckDanegeld(World world, CharacterId payer, CharacterId raider)
        {
            WarExtState e = world.Wars.Ext;
            bool hit = false;
            for (int i = 0; i < e.Raids.Count; i++)
            {
                if (e.Raids[i].Raider == raider)
                {
                    CharacterId h = WarQueries.CountyHolder(world, e.Raids[i].Target);
                    hit |= !h.IsNone && WarQueries.TopLiege(world, h) == payer;
                }
            }

            if (!hit)
            {
                return "no raid of this raider is aimed at the realm";
            }

            return world.EnsureRuler(payer).Gold >= DanegeldCost(world, payer, raider) ? null : "not enough gold";
        }

        /// <summary>Pays the danegeld: the raid turns back, a truce of <see cref="WarExtRules.DanegeldTruceYears"/> years begins.</summary>
        public void PayDanegeld(World world, CharacterId payer, CharacterId raider)
        {
            WarExtState e = world.Wars.Ext;
            Fx cost = DanegeldCost(world, payer, raider);
            Treasury.Transfer(world, payer, raider, GoldFlow.Danegeld, cost);
            GameDate until = world.Date.AddYears(_x.DanegeldTruceYears);

            // The payment is remembered longer than the truce, so the next danegeld to the same house costs ×1,5 (11 §7.4).
            e.Danegeld.Add(new DanegeldRecord(payer, raider, world.Date.AddYears(Math.Max(_x.DanegeldTruceYears, _x.DanegeldMemoryYears))));
            world.Wars.Truces.Add(new Truce(payer, raider, until));
            for (int i = e.Raids.Count - 1; i >= 0; i--)
            {
                RaidRow r = e.Raids[i];
                if (r.Raider != raider)
                {
                    continue;
                }

                CharacterId h = WarQueries.CountyHolder(world, r.Target);
                if (!h.IsNone && WarQueries.TopLiege(world, h) == payer && world.Armies.Contains(r.Army))
                {
                    r.Phase = RaidPhase.Home;
                    ref ArmyRow a = ref world.Armies.Get(r.Army);
                    ArmyAi.Order(ref a, ArmyOrder.Move, r.Home, ArmyId.None);
                    e.Raids[i] = r;
                }
            }
        }
    }
}
