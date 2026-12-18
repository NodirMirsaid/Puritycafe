using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Economy;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Buying peace (16 §2.4): the danegeld of raids («Откуп», command 30) and «Мир с войском» against the Great Army
    /// (<see cref="PeaceKind.BuyPeace"/>, command 26 kind 4); offers made to a player answered by command 38; the unreliable
    /// peace of a bought-off raider (<see cref="AttackRules.BreakChancePerMonth"/>).
    /// </summary>
    public sealed partial class WarExt
    {
        private const ulong StreamPeace = 0x7761722D70630008UL;

        /// <summary>
        /// The price of «Мир с войском» (16 §2.4.2): <c>4 × МД12 × (1 + max(0, счёт войска) / 50) × 1,5^n × индекс цен</c>,
        /// n the peaces the payer bought from the same house within <see cref="AttackRules.DiscountYears"/>.
        /// </summary>
        public Fx BuyPeaceCost(World world, CharacterId payer, WarId war)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Wars.Wars.Contains(war))
            {
                return Fx.Zero;
            }

            ref WarRow w = ref world.Wars.Wars.Get(war);
            WarSide payerSide = w.Defender == payer ? WarSide.Defender : WarSide.Attacker;
            CharacterId host = payerSide == WarSide.Defender ? w.Attacker : w.Defender;
            Fx enemy = WarDiplomacy.ScoreFor(world, _rules, war, WarQueries.Opposite(payerSide));
            Fx cost = Atk.BuyPeaceBase * Fx.Max(Fx.One, world.EnsureRuler(payer).Md12) * (Fx.One + (Fx.Max(Fx.Zero, enemy) / Atk.BuyPeaceScoreDivisor));
            int n = PaidBefore(world, world.Wars.Ext.Attack.BoughtPeace, payer, host);
            for (int i = 0; i < n; i++)
            {
                cost *= Atk.BuyPeaceGrowth;
            }

            return cost * PriceIndex(world);
        }

        private static int PaidBefore(World world, List<DanegeldRecord> list, CharacterId payer, CharacterId to)
        {
            HouseId house = world.Characters.Contains(to) ? world.Characters.Get(to).House : HouseId.None;
            int n = 0;
            for (int i = 0; i < list.Count; i++)
            {
                DanegeldRecord d = list[i];
                if (d.Payer == payer && d.Until > world.Date && (d.Raider == to
                    || (!house.IsNone && world.Characters.Contains(d.Raider) && world.Characters.Get(d.Raider).House == house)))
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Checks «Мир с войском» offered by <paramref name="author"/>: the defender leader of a war of the Great Army, after the minimum months or with the host ahead, with the gold. Null when valid.</summary>
        public string? CheckBuyPeace(World world, CharacterId author, WarId war)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Wars.Wars.Contains(war))
            {
                return "war does not exist";
            }

            ref WarRow w = ref world.Wars.Wars.Get(war);
            if (w.CasusBelli != CasusBelli.GreatHost || w.Defender != author)
            {
                return "peace is bought only from the Great Army by the defender";
            }

            // play/fix (INV-DEADLINK, mk-sim seed 46): a war whose leader died this month lives until the war pass
            // ends it; EnsureRuler below would give the dead leader a ruler entry again.
            if (!MK.Sim.Life.LifeRules.IsLiving(world, author) || !MK.Sim.Life.LifeRules.IsLiving(world, w.Attacker))
            {
                return "a war leader is dead";
            }

            int months = (world.Date - w.Started) / 30;
            if (months < Atk.BuyPeaceMinMonths && WarDiplomacy.ScoreFor(world, _rules, war, WarSide.Attacker) <= Fx.Zero)
            {
                return "too early to talk";
            }

            return world.EnsureRuler(author).Gold >= BuyPeaceCost(world, author, war) ? null : "not enough gold";
        }

        /// <summary>
        /// The host's will to take the silver (16 §2.4.2): <c>база + min(цена/МД12_войска; 5) × 15 − 0,5 × счёт войска + 15 если
        /// защитник сильнее + 20 если цели нет + 10 зимой + 10 после года войны</c>; accepts when ≥ 0. Deterministic: the forecast
        /// shows the same number.
        /// </summary>
        public Fx BuyPeaceWill(World world, WarId war, Fx price)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            ref WarRow w = ref world.Wars.Wars.Get(war);
            Fx md = Fx.Max(Fx.One, world.EnsureRuler(w.Attacker).Md12);
            Fx v = Atk.AcceptBase + (Fx.Min(Atk.AcceptMdCap, price / md) * Atk.AcceptPerMd);
            v -= Atk.AcceptScoreWeight * WarDiplomacy.ScoreFor(world, _rules, war, WarSide.Attacker);
            if (w.DefenderStrength > w.AttackerStrength)
            {
                v += Atk.AcceptStronger;
            }

            ref CountyWarRow cw = ref world.Wars.County(TargetCounty(world, war).Index);
            bool target = false;
            for (int i = 0; i < world.Wars.Targets.Count; i++)
            {
                if (world.Wars.Targets[i].War == war)
                {
                    CountyId c = world.Wars.Targets[i].County;
                    target |= world.Counties.Contains(c) && world.Wars.PeekCounty(c.Index).OccupiedIn != war;
                }
            }

            if (!target || cw.OccupiedIn == war)
            {
                v += Atk.AcceptNoTarget;
            }

            // play/fix [ИГРА]: a host that came late in the season winters in its camp (Рединг, зима 870/871, ASC 871 [A])
            // instead of taking peace in its first winter month; the winter bonus needs four months of war.
            if ((world.Date.Month < Atk.SeasonFrom || world.Date.Month > Atk.SeasonUntil) && world.Date - w.Started >= 120)
            {
                v += Atk.AcceptWinter;
            }

            if ((world.Date - w.Started) / 30 >= 12)
            {
                v += Atk.AcceptLongWar;
            }

            return v;
        }

        private static CountyId TargetCounty(World world, WarId war)
        {
            for (int i = 0; i < world.Wars.Targets.Count; i++)
            {
                if (world.Wars.Targets[i].War == war && world.Counties.Contains(world.Wars.Targets[i].County))
                {
                    return world.Wars.Targets[i].County;
                }
            }

            return world.Counties.IdAt(0);
        }

        /// <summary>Pays for «Мир с войском»: the gold goes to the host's leader, the war ends with no goal, a truce follows.</summary>
        public void BuyPeace(World world, CharacterId payer, WarId war)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarRow w = world.Wars.Wars.Get(war);
            CharacterId host = w.Defender == payer ? w.Attacker : w.Defender;
            Fx cost = BuyPeaceCost(world, payer, war);
            Treasury.Transfer(world, payer, host, GoldFlow.Danegeld, cost);
            world.Wars.Ext.Attack.BoughtPeace.Add(new DanegeldRecord(payer, host, world.Date.AddYears(Atk.DiscountYears)));
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.BuyPeace, war, CountyId.None, payer, host, cost));
            WarDiplomacy.MakePeace(world, Bal, _rules, war, WarOutcome.BoughtPeace);
        }

        /// <summary>
        /// A peace offer of kind <see cref="PeaceKind.BuyPeace"/> (command 26): valid when <see cref="CheckBuyPeace"/> passes
        /// and an AI host's will is ≥ 0; a player host gets an offer to answer (command 38). Null when accepted/sent.
        /// </summary>
        public string? OfferBuyPeace(World world, CharacterId author, WarId war, bool apply)
        {
            string? err = CheckBuyPeace(world, author, war);
            if (err != null)
            {
                return err;
            }

            WarRow w = world.Wars.Wars.Get(war);
            Fx price = BuyPeaceCost(world, author, war);
            if (IsPlayer(world, w.Attacker))
            {
                if (apply)
                {
                    AddOffer(world, new PeaceOfferRow(OfferKind.Peace, war, author, w.Attacker, PeaceKind.BuyPeace, price, world.Date.AddDays(Atk.OfferDays)));
                }

                return null;
            }

            if (BuyPeaceWill(world, war, price) < Fx.Zero)
            {
                return "the host refuses the silver";
            }

            if (apply)
            {
                BuyPeace(world, author, war);
            }

            return null;
        }

        private void AddOffer(World world, in PeaceOfferRow o)
        {
            List<PeaceOfferRow> offers = world.Wars.Ext.Attack.Offers;
            for (int i = offers.Count - 1; i >= 0; i--)
            {
                if (offers[i].From == o.From && offers[i].To == o.To && offers[i].Kind == o.Kind)
                {
                    offers.RemoveAt(i);
                }
            }

            offers.Add(o);
            world.Wars.Ext.Attack.OfferCooldowns.Add(new OpinionMod(o.From, o.To, (int)o.Kind, o.Expires.AddDays(30 * Atk.OfferCooldownMonths)));
            world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.PeaceOffered, o.War, CountyId.None, o.From, o.To, o.Price));
        }

        private static bool OnCooldown(World world, CharacterId from, CharacterId to, OfferKind kind)
        {
            List<OpinionMod> list = world.Wars.Ext.Attack.OfferCooldowns;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].From == from && list[i].To == to && list[i].Value == (int)kind && list[i].Until > world.Date)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Index of the live offer from <paramref name="from"/> to <paramref name="to"/>; −1 when none.</summary>
        public static int OfferIndex(World world, CharacterId from, CharacterId to)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            List<PeaceOfferRow> offers = world.Wars.Ext.Attack.Offers;
            for (int i = 0; i < offers.Count; i++)
            {
                if (offers[i].From == from && offers[i].To == to && offers[i].Expires >= world.Date)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Checks command 38 (answer to an offer from <paramref name="from"/>). Null when valid.</summary>
        public string? CheckRespond(World world, CharacterId author, CharacterId from, bool accept)
        {
            int i = OfferIndex(world, from, author);
            if (i < 0)
            {
                return "no such offer";
            }

            if (!accept)
            {
                return null;
            }

            PeaceOfferRow o = world.Wars.Ext.Attack.Offers[i];
            if (o.Kind == OfferKind.Danegeld)
            {
                return CheckDanegeld(world, author, from);
            }

            if (!world.Wars.Wars.Contains(o.War))
            {
                return "the war is over";
            }

            // The host's offer to sell peace: the author pays; a defender's offer to a player host: the defender pays.
            CharacterId payer = o.Peace == PeaceKind.BuyPeace && world.Wars.Wars.Get(o.War).Defender == author ? author : o.From;
            return world.EnsureRuler(payer).Gold >= BuyPeaceCost(world, payer, o.War) ? null : "not enough gold";
        }

        /// <summary>Applies command 38 that passed <see cref="CheckRespond"/>.</summary>
        public void Respond(World world, CharacterId author, CharacterId from, bool accept)
        {
            List<PeaceOfferRow> offers = world.Wars.Ext.Attack.Offers;
            int i = OfferIndex(world, from, author);
            PeaceOfferRow o = offers[i];
            offers.RemoveAt(i);
            if (!accept)
            {
                return;
            }

            if (o.Kind == OfferKind.Danegeld)
            {
                PayDanegeld(world, author, from);
                return;
            }

            CharacterId payer = world.Wars.Wars.Get(o.War).Defender == author ? author : o.From;
            BuyPeace(world, payer, o.War);
        }

        // An AI raider starting a pillage asks a player victim for silver (16 §2.4.1), unless it came to ravage.
        private void AiRaiderAsksSilver(World world, in RaidRow r)
        {
            CharacterId victim = AttackQueries.Victim(world, r);
            if (victim.IsNone || !IsPlayer(world, victim) || IsPlayer(world, r.Raider) || r.Intent == RaidIntent.Ravage
                || OnCooldown(world, r.Raider, victim, OfferKind.Danegeld) || OfferIndex(world, r.Raider, victim) >= 0)
            {
                return;
            }

            AddOffer(world, new PeaceOfferRow(OfferKind.Danegeld, WarId.None, r.Raider, victim, PeaceKind.White, DanegeldCost(world, victim, r.Raider), world.Date.AddDays(Atk.OfferDays)));
        }

        // The bought truce of a raider is unreliable (16 §2.4.1): an AI raider breaks it with a small monthly chance.
        private void BreakDanegeld(World world)
        {
            List<Truce> truces = world.Wars.Truces;
            List<DanegeldRecord> paid = world.Wars.Ext.Danegeld;
            if (paid.Count == 0)
            {
                return;
            }

            for (int i = truces.Count - 1; i >= 0; i--)
            {
                Truce t = truces[i];
                if (t.Until <= world.Date)
                {
                    continue;
                }

                for (int k = paid.Count - 1; k >= 0; k--)
                {
                    DanegeldRecord d = paid[k];
                    bool match = (t.A == d.Payer && t.B == d.Raider) || (t.B == d.Payer && t.A == d.Raider);
                    if (!match || IsPlayer(world, d.Raider) || !WarQueries.IsLiving(world, d.Raider) || !CanRaid(world, d.Raider))
                    {
                        continue;
                    }

                    Rng rng = Rng.For(world.Seed, StreamPeace, world.Date.Days.ToUlong(), d.Raider.Packed, d.Payer.Packed);
                    if (rng.Chance(Atk.BreakChancePerMonth))
                    {
                        truces.RemoveAt(i);
                        world.Wars.Ext.Grievances.Add(new Grievance(d.Payer, d.Raider, world.Date.AddYears(_x.RetaliationYears)));
                        world.Wars.Log.Add(new WarEvent(world.Date, WarEventKind.PeaceBroken, WarId.None, CountyId.None, d.Raider, d.Payer, Fx.Zero));
                    }

                    break;
                }
            }

            List<PeaceOfferRow> offers = world.Wars.Ext.Attack.Offers;
            for (int i = offers.Count - 1; i >= 0; i--)
            {
                if (offers[i].Expires < world.Date || (!offers[i].War.IsNone && !world.Wars.Wars.Contains(offers[i].War)))
                {
                    offers.RemoveAt(i);
                }
            }
        }

        // An AI defender against the Great Army buys peace when the host takes it and the price is affordable; the host
        // offers to sell peace to a player defender (answered by command 38).
        private void AiBuyPeace(World world)
        {
            _wars2.Clear();
            foreach (WarId id in world.Wars.Wars)
            {
                if (world.Wars.Wars.Get(id).CasusBelli == CasusBelli.GreatHost)
                {
                    _wars2.Add(id);
                }
            }

            for (int i = 0; i < _wars2.Count; i++)
            {
                WarId war = _wars2[i];
                if (!world.Wars.Wars.Contains(war))
                {
                    continue;
                }

                WarRow w = world.Wars.Wars.Get(war);
                if (CheckBuyPeace(world, w.Defender, war) != null)
                {
                    continue;
                }

                Fx price = BuyPeaceCost(world, w.Defender, war);
                if (IsPlayer(world, w.Defender))
                {
                    if (!IsPlayer(world, w.Attacker) && BuyPeaceWill(world, war, price) >= Fx.Zero && !OnCooldown(world, w.Attacker, w.Defender, OfferKind.Peace)
                        && OfferIndex(world, w.Attacker, w.Defender) < 0)
                    {
                        AddOffer(world, new PeaceOfferRow(OfferKind.Peace, war, w.Attacker, w.Defender, PeaceKind.BuyPeace, price, world.Date.AddDays(Atk.OfferDays)));
                    }

                    continue;
                }

                if (!IsPlayer(world, w.Attacker) && price <= world.EnsureRuler(w.Defender).Gold * _x.DanegeldAiMaxGoldShare && BuyPeaceWill(world, war, price) >= Fx.Zero)
                {
                    BuyPeace(world, w.Defender, war);
                }
            }
        }

        private readonly List<WarId> _wars2 = new List<WarId>();
    }
}
