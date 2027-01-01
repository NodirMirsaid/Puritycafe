using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.Views.WarViews;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>Sheets of the play shell (17 §9.2 Query and Forecast): pure reads of the world.</summary>
    public sealed partial class Session
    {
        /// <summary>
        /// Answers a sheet query: <c>static</c>, <c>county</c>, <c>army</c>, <c>path</c>, <c>war</c>, <c>character</c>,
        /// <c>treasury</c>, <c>realm</c>, <c>realm_works</c>, <c>domain</c>, <c>vassals</c> (20 §8.3), <c>chronicle</c>, <c>raid</c>, <c>siege</c>, <c>settings</c>, the sandbox battle <c>sandbox_battle</c> and <c>sandbox_order</c> (22 §12.4) and the role-play views
        /// <c>rp.*</c> (18 §18.7). Unknown views return
        /// <c>{"error":...}</c>.
        /// </summary>
        public string Query(string view, string argsJson)
        {
            JsonValue args = string.IsNullOrWhiteSpace(argsJson) ? JsonValue.Parse("{}") : JsonValue.Parse(argsJson);
            var o = new JsonOut();
            switch (view)
            {
                case "static": QStatic(o); break;
                case "state": return State();
                case "county": QCounty(o, County(args.Str("id"))); break;
                case "army": QArmy(o, ArmyId.FromPacked(ParseH(args.Str("id")))); break;
                case "path": QPath(o, ArmyId.FromPacked(ParseH(args.Str("army"))), County(args.Str("county"))); break;
                case "war": QWar(o, WarId.FromPacked(ParseH(args.Str("id")))); break;
                case "character": QCharacter(o, string.IsNullOrEmpty(args.Str("id")) ? Player : CharacterId.FromPacked(ParseH(args.Str("id")))); break;
                case "treasury": QTreasury(o); break;
                case "realm": QRealm(o); break;
                case "realm_works": QRealmWorks(o); break;
                case "domain": QDomain(o); break;
                case "vassals": QVassals(o, args.Str("sort")); break;
                case "chronicle": QChronicle(o, args.Bool("all")); break;
                case "raid": QRaid(o, ArmyId.FromPacked(ParseH(args.Str("id")))); break;
                case "siege": QSiege(o, County(args.Str("id"))); break;
                case "muster_plan": QMusterPlan(o); break;
                case "muster_offer": QMusterOffer(o, args); break;
                case "settings": return _settings.ToJson();
                case "diplomacy": QDiplomacy(o); break;
                case "chapters": QChapters(o); break;
                case "prologue": QPrologue(o); break;
                case "sandbox_battle": QSandboxBattle(o, args); break;
                case "sandbox_order": QSandboxOrder(o, args); break;
                default:
                    if (view.StartsWith("rp.", StringComparison.Ordinal))
                    {
                        RpQuery(o, view, args);
                        break;
                    }

                    return QueryViews(view, args) ?? "{\"error\":\"unknown view " + view + "\"}";
            }

            return o.ToString();
        }

        /// <summary>
        /// Forecasts (17 §9.2): <c>battle</c> {army, target} — chance of our army against an enemy army; <c>siege</c> {county}
        /// — days left, assault and bribe; <c>danegeld</c> {raider} — the price of buying off a raider; <c>deploy_preview</c> and <c>battle_odds</c> (22 §12.3); <c>array_preview</c> (23 §7.3); <c>interaction</c> and <c>act_cost</c> (18 §18.7).
        /// </summary>
        public string Forecast(string kind, string argsJson)
        {
            JsonValue args = string.IsNullOrWhiteSpace(argsJson) ? JsonValue.Parse("{}") : JsonValue.Parse(argsJson);
            var o = new JsonOut();
            switch (kind)
            {
                case "battle": FBattle(o, ArmyId.FromPacked(ParseH(args.Str("army"))), ArmyId.FromPacked(ParseH(args.Str("target")))); break;
                case "siege": QSiege(o, County(args.Str("county"))); break;
                case "danegeld": FDanegeld(o, CharacterId.FromPacked(ParseH(args.Str("raider")))); break;
                case "interaction": FInteraction(o, args); break;
                case "tax_level_quote": FTaxLevelQuote(o, args.Str("level")); break;
                case "tenure_quote": FTenureQuote(o, args.Str("county"), args.Str("tenure")); break;
                case "grant_quote": FGrantQuote(o, args.Str("title"), Pid(args.Str("to"))); break;
                case "alliance_quote": FAlliance(o, Pid(args.Str("partner"))); break;
                case "appoint_quote": FAppoint(o, args.Str("seat"), Pid(args.Str("character"))); break;
                case "deploy_preview": FDeployPreview(o, args); break;
                case "battle_odds": FBattleOdds(o, args); break;
                case "array_preview": FArrayPreview(o, args); break;
                case "act_cost":
                    if (!RpOff(o))
                    {
                        RpActCost(o, args);
                    }

                    break;
                default:
                    return ForecastViews(kind, args) ?? "{\"error\":\"unknown forecast " + kind + "\"}";
            }

            return o.ToString();
        }

        private void QStatic(JsonOut o)
        {
            World w = World;
            o.Obj().Prop("pack", Options.Pack).Prop("era", Era).Prop("seed", H(Options.Seed)).Prop("player", H(Player.Packed))
                .Prop("start", w.Date.ToString()).Prop("hashLayout", World.HashLayoutVersion);
            o.Key("counties").Arr();
            foreach (CountyId c in w.Counties)
            {
                o.Obj().Prop("id", CountyKey(c)).Prop("packed", H(c.Packed)).Prop("name", CountyName(c)).Prop("terrain", Ru.Terrain(Balance.Terrain(w.Counties.Get(c).Terrain).Id));
                o.Key("adj").Arr();
                ReadOnlySpan<MK.Sim.Map.CountyLink> links = w.Adjacency.Neighbours(c);
                for (int i = 0; i < links.Length; i++)
                {
                    o.Obj().Prop("to", CountyKey(links[i].To)).Prop("sea", links[i].Kind != MK.Sim.Map.LinkKind.Land).Prop("river", links[i].IsRiverCrossing).Prop("days", links[i].TravelDays, 0).End();
                }

                o.End();
                o.End();
            }

            o.End();
            o.Key("realms").Obj();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (CountyId c in w.Counties)
            {
                CharacterId holder = WarQueries.CountyHolder(w, c);
                string key = RealmKey(holder);
                if (key.Length > 0 && seen.Add(key))
                {
                    o.Prop(key, RealmName(holder));
                }
            }

            o.End();
            o.End();
        }

        private void QCounty(JsonOut o, CountyId c)
        {
            World w = World;
            if (!w.Counties.Contains(c))
            {
                o.Obj().Prop("error", "no county").End();
                return;
            }

            ref CountyRow row = ref w.Counties.Get(c);
            CharacterId holder = WarQueries.CountyHolder(w, c);
            CountyWarRow cw = w.Wars.PeekCounty(c.Index);
            o.Obj().Prop("id", CountyKey(c)).Prop("name", CountyName(c)).Prop("terrain", Ru.Terrain(Balance.Terrain(row.Terrain).Id))
                .Prop("holder", H(holder.Packed)).Prop("holderName", Name(holder)).Prop("realm", RealmKey(holder)).Prop("realmName", RealmName(holder))
                .Prop("mine", InMyRealm(holder)).Prop("domain", holder == Player && row.Tenure == CountyTenure.Direct).Prop("tenure", MK.Sim.Views.Sheets.TenureOf(w, Player, c))
                .Prop("development", row.Development).Prop("devProgress", row.DevelopmentProgress, 2).Prop("control", row.Control)
                .Prop("income", EconomyMath.CountyIncome(w, Balance, c), 2);
            WriteTenureAction(o, c, row.Tenure == CountyTenure.Abstract ? CountyTenure.Direct : CountyTenure.Abstract);
            if (Rules != null)
            {
                o.Prop("fort", WarQueries.FortLevel(w, Rules, c)).Prop("garrison", WarQueries.Garrison(w, Rules, c))
                    .Prop("levy", WarMath.CountyLevy(w, Balance, Rules, c), 0)
                    .Prop("supply", WarMath.SupplyLimit(Balance, Rules, row, w.Date.Month), 0);
            }

            o.Key("holdings").Arr();
            for (int s = 0; s < CountyRow.HoldingSlots; s++)
            {
                HoldingId h = row.GetHolding(s);
                if (!w.Holdings.Contains(h))
                {
                    continue;
                }

                HoldingRow hr = w.Holdings.Get(h);
                o.Obj().Prop("kind", HoldingName(hr.Kind)).Prop("level", hr.Level).Prop("tax", EconomyMath.HoldingTax(Balance, hr, row), 2).End();
            }

            o.End();
            if (!cw.Occupier.IsNone)
            {
                o.Prop("occupier", Name(cw.Occupier));
            }

            if (!cw.SiegeWar.IsNone && !cw.Besieger.IsNone)
            {
                o.Key("siege").Obj().Prop("by", Name(cw.Besieger)).Prop("progress", cw.SiegeProgress, 2).Prop("mine", cw.Besieger == Player).Prop("fork", cw.ForkReached && !cw.ForkResolved).End();
            }

            o.Key("armies").Arr();
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                if (a.Location == c)
                {
                    o.Obj().Prop("id", H(id.Packed)).Prop("owner", Name(a.Owner)).Prop("men", SeenMen(id, a)).Prop("rel", Relation(a.Owner)).End();
                }
            }

            o.End();

            // «Как напасть?»: the wars the player may declare for this county (05 §15.5 checks of the war core).
            o.Key("declare").Arr();
            if (Rules != null && !InMyRealm(holder) && !holder.IsNone && w.Characters.Contains(Player))
            {
                var tried = new HashSet<ulong>();
                TryDeclare(o, tried, CasusBelli.DeJure, row.Title);
                TitleId duchy = w.Titles.Get(row.Title).DejureParent;
                if (!duchy.IsNone)
                {
                    TryDeclare(o, tried, CasusBelli.HolyWar, duchy);
                }

                CharacterId top = WarQueries.TopLiege(w, holder);
                TitleId topTitle = w.Characters.Get(top).PrimaryTitle;
                if (!topTitle.IsNone)
                {
                    TryDeclare(o, tried, CasusBelli.Subjugation, topTitle);
                }

                TryDeclare(o, tried, CasusBelli.Claim, row.Title);
                TryDeclare(o, tried, CasusBelli.Conquest, row.Title);
                TryDeclare(o, tried, CasusBelli.Retaliation, row.Title);
            }

            o.End();

            // «Готовить притязание» (05 §15.4): the road to a war by claim.
            if (Rules != null && !InMyRealm(holder) && !holder.IsNone)
            {
                WarExt ext = WarExt.Of(w, Balance, Rules);
                string? why = ext.CheckPrepareClaim(w, Player, row.Title);
                o.Key("claim").Obj().Prop("title", Loaded.ContentId(row.Title)).Prop("ok", why == null).Prop("reason", why == null ? string.Empty : Ru.Reason(why))
                    .Prop("months", Rules.Ext.ClaimPrepareMonths).Prop("cost", Rules.Ext.ClaimPrepareGoldPerRank, 0);
                foreach (ClaimPrep p in w.Wars.Ext.Prep)
                {
                    if (p.Claimant == Player && p.Title == row.Title)
                    {
                        o.Prop("readyOn", Ru.Date(p.Ready)).Prop("daysLeft", Math.Max(0, p.Ready.Days - w.Date.Days));
                    }
                }

                o.Prop("has", w.Wars.Ext.HasClaim(Player, row.Title)).End();
            }
            o.End();
        }

        private void TryDeclare(JsonOut o, HashSet<ulong> tried, CasusBelli cb, TitleId target)
        {
            ulong key = ((ulong)cb << 56) ^ target.Packed;
            if (!tried.Add(key))
            {
                return;
            }

            string? why = WarDiplomacy.CheckDeclare(World, Rules!, Player, cb, target, out CharacterId defender);
            o.Obj().Prop("cb", cb.ToString()).Prop("cbName", Ru.Cb(cb)).Prop("target", Loaded.ContentId(target)).Prop("targetName", TitleName(target))
                .Prop("ok", why == null).Prop("reason", why == null ? string.Empty : Ru.Reason(why)).Prop("detail", why ?? string.Empty);
            if (why == null)
            {
                o.Prop("defender", Name(defender)).Prop("prestigeCost", WarDiplomacy.PrestigeCost(World, Rules!, cb, target), 0).Prop("pietyCost", WarDiplomacy.PietyCost(Rules!, cb), 0);
            }

            o.End();
        }

        private static string HoldingName(HoldingKind k)
        {
            switch (k)
            {
                case HoldingKind.Castle: return "Усадьба";
                case HoldingKind.Town: return "Торг";
                case HoldingKind.Temple: return "Обитель";
                case HoldingKind.Hillfort: return "Городище";
                case HoldingKind.Camp: return "Стан";
                default: return "Пустошь";
            }
        }

        private bool InPhasedBattle(ArmyId id)
        {
            var list = World.Wars.Ext.Attack.BattleArmies;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Army == id)
                {
                    return true;
                }
            }

            return false;
        }

        private void QArmy(JsonOut o, ArmyId id)
        {
            World w = World;
            if (!w.Armies.Contains(id))
            {
                o.Obj().Prop("error", "no army").End();
                return;
            }

            ArmyRow a = w.Armies.Get(id);

            // 22 §4.2 п. 4: the men of a Запас closed to the player are in no count of this sheet.
            var off = new int[UnitClass.Count];
            int seen = a.Men - HiddenReserve(id, null, off);
            o.Obj().Prop("id", H(id.Packed)).Prop("owner", H(a.Owner.Packed)).Prop("ownerName", Name(a.Owner)).Prop("rel", ArmyRelation(id, a))
                .Prop("men", seen).Prop("levy", a.LevyMen - off[UnitClass.Levy]).Prop("spearmen", a.Spearmen - off[UnitClass.Of(RegimentKind.Spearmen)])
                .Prop("heavyInfantry", a.HeavyInfantry - off[UnitClass.Of(RegimentKind.HeavyInfantry)]).Prop("archers", a.Archers - off[UnitClass.Of(RegimentKind.Archers)])
                .Prop("lightCavalry", a.LightCavalry - off[UnitClass.Of(RegimentKind.LightCavalry)]).Prop("heavyCavalry", a.HeavyCavalry - off[UnitClass.Of(RegimentKind.HeavyCavalry)])
                .Prop("siegeEngines", a.SiegeEngines - off[UnitClass.Of(RegimentKind.SiegeEngines)])
                .Prop("commander", Name(a.Commander)).Prop("martial", w.Characters.Contains(a.Commander) ? w.Characters.Get(a.Commander).Martial : 0)
                .Prop("loc", CountyKey(a.Location)).Prop("locName", CountyName(a.Location)).Prop("state", Ru.ArmyState(a.State)).Prop("order", a.Order.ToString())
                .Prop("supply", a.Supply.ToString(2)).Prop("raid", RaidIndex(id) >= 0);
            if (a.State == ArmyState.Mustering)
            {
                o.Prop("readyIn", Math.Max(0, a.ReadyOn.Days - w.Date.Days));
            }
            else if (a.LevyMen > 0 && a.Owner == Player)
            {
                // V-17 (play/fix): the levy's term in the field — 60 days, then the thanes grumble (A-14).
                o.Prop("levyDays", Math.Max(0, w.Date.Days - a.ReadyOn.Days)).Prop("levyTerm", 60);
            }

            for (int bi = 0; bi < w.Wars.Ext.Attack.Blocks.Count; bi++)
            {
                if (w.Wars.Ext.Attack.Blocks[bi].Army == id)
                {
                    o.Prop("blocking", true);
                }
            }

            o.Prop("inBattle", a.State == ArmyState.Fighting || InPhasedBattle(id));
            WriteArmyDeck(o, id, a);

            if (Rules != null)
            {
                Fx limit = WarMath.SupplyLimit(Balance, Rules, w.Counties.Get(a.Location), w.Date.Month);
                o.Prop("supplyLimit", limit, 0).Prop("supplyColor", SupplyColor(EatersIn(a.Location, a.Owner), limit));
            }

            CountyId dest = Destination(a);
            if (!dest.IsNone)
            {
                o.Prop("dest", CountyKey(dest)).Prop("destName", CountyName(dest)).Prop("eta", EtaDays(id));
            }

            // Targets for «Атаковать»: enemy armies, with the forecast.
            o.Key("enemies").Arr();
            if (a.Owner == Player && Rules != null)
            {
                foreach (ArmyId e in w.Armies)
                {
                    ArmyRow ea = w.Armies.Get(e);
                    if (WarQueries.EnemyWar(w, Player, ea.Owner).IsNone)
                    {
                        continue;
                    }

                    PathTo(a.Location, ea.Location, out Fx d);
                    int meet = d == Fx.MaxValue ? 0 : d.RoundToInt();
                    LineForecast? df = WarForecasts.Battle(w, Balance, id, e, meet)?.Line;
                    Fx chance = df?.Chance ?? BattleChance(a, ea);
                    int foeMen = SeenMen(e, ea);
                    int expected = foeMen + ArmyUnits.PendingMenBy(w, e, w.Date.AddDays(meet));
                    o.Obj().Prop("id", H(e.Packed)).Prop("owner", Name(ea.Owner)).Prop("men", expected).Prop("menNow", foeMen).Prop("menTotal", foeMen + ArmyUnits.PendingMen(w, e, -1))
                        .Prop("loc", CountyKey(ea.Location)).Prop("locName", CountyName(ea.Location))
                        .Prop("chance", (chance * 100).RoundToInt()).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(chance))).Prop("days", d == Fx.MaxValue ? -1 : d.RoundToInt());
                    WriteDiceBands(o, df);
                    o.End();
                }
            }

            o.End();

            // Targets for «Осадить»: hostile counties reachable.
            o.Key("siegeTargets").Arr();
            if (a.Owner == Player && Rules != null)
            {
                var pf = new Pathfinder();
                pf.Run(w.Adjacency, Rules.Travel, a.Location);
                foreach (CountyId c in w.Counties)
                {
                    if (WarQueries.HostileWar(w, Player, c, out _).IsNone || (!pf.Reachable(c) && c != a.Location))
                    {
                        continue;
                    }

                    o.Obj().Prop("id", CountyKey(c)).Prop("name", CountyName(c)).Prop("days", c == a.Location ? 0 : pf.Distance(c).RoundToInt())
                        .Prop("fort", WarQueries.FortLevel(w, Rules, c)).Prop("garrison", WarQueries.Garrison(w, Rules, c)).End();
                }
            }

            o.End();
            o.End();
        }

        private static string SupplyColor(int men, Fx limit)
        {
            Fx m = Fx.FromInt(men);
            return m <= limit ? "green" : m <= limit * Fx.FromRatio(3, 2) ? "yellow" : "red";
        }

        private void QPath(JsonOut o, ArmyId id, CountyId to)
        {
            World w = World;
            if (!w.Armies.Contains(id) || !w.Counties.Contains(to) || Rules == null)
            {
                o.Obj().Prop("ok", false).Prop("reason", "Нет пути").End();
                return;
            }

            ArmyRow a = w.Armies.Get(id);
            CountyId from = a.NextCounty.IsNone ? a.Location : a.NextCounty;
            List<CountyId> path = PathTo(from, to, out Fx days);
            bool ok = days != Fx.MaxValue;
            o.Obj().Prop("ok", ok).Prop("days", ok ? days.RoundToInt() : -1).Prop("to", CountyKey(to)).Prop("toName", CountyName(to))
                .Prop("hostile", !WarQueries.HostileWar(w, Player, to, out _).IsNone);
            if (!ok)
            {
                o.Prop("reason", "Туда нет пути");
            }

            o.Key("path").Arr();
            if (ok)
            {
                foreach (CountyId c in path)
                {
                    Fx limit = WarMath.SupplyLimit(Balance, Rules, w.Counties.Get(c), w.Date.Month);
                    o.Obj().Prop("id", CountyKey(c)).Prop("supply", SupplyColor(a.Men, limit)).Prop("limit", limit, 0).End();
                }
            }

            o.End();

            // Enemy armies at the destination: the forecast of the battle there.
            o.Key("enemies").Arr();
            foreach (ArmyId e in w.Armies)
            {
                ArmyRow ea = w.Armies.Get(e);
                if (ea.Location == to && !WarQueries.EnemyWar(w, Player, ea.Owner).IsNone)
                {
                    // 19 §5.10: the chance and the men of the meeting day — cards on the road that come by then count.
                    int meet = ok ? days.RoundToInt() : 0;
                    BattleForecastView? fv = WarForecasts.Battle(w, Balance, id, e, meet);
                    LineForecast? df = fv?.Line;
                    Fx chance = df?.Chance ?? BattleChance(a, ea);
                    GameDate by = w.Date.AddDays(meet);
                    int foeMen = SeenMen(e, ea);
                    o.Obj().Prop("id", H(e.Packed)).Prop("owner", Name(ea.Owner)).Prop("men", foeMen + ArmyUnits.PendingMenBy(w, e, by)).Prop("menNow", foeMen)
                        .Prop("menTotal", foeMen + ArmyUnits.PendingMen(w, e, -1)).Prop("ownMen", a.Men + ArmyUnits.PendingMenBy(w, id, by)).Prop("ownTotal", a.Men + ArmyUnits.PendingMen(w, id, -1))
                        .Prop("meetIn", meet).Prop("chance", (chance * 100).RoundToInt()).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(chance)));
                    WriteDiceBands(o, df);
                    o.End();
                }
            }

            o.End();
            o.End();
        }

        // 22 §16 п. 3: the one forecast — the days of the battle and the lines of the Дух at its start (ours +, the enemy's −).
        // The bands of the old dice (chanceLo, chanceHi) are gone: the chance is one number.
        private static void WriteDiceBands(JsonOut o, LineForecast? d)
        {
            if (d == null)
            {
                return;
            }

            o.Prop("battleDays", d.Days);
            o.Key("mods").Arr();
            foreach (LineMoraleLine c in d.Setup.A.MoraleParts)
            {
                o.Obj().Prop("id", c.Id).Prop("ru", c.NameRu).Prop("v", c.V).End();
            }

            foreach (LineMoraleLine c in d.Setup.D.MoraleParts)
            {
                o.Obj().Prop("id", c.Id).Prop("ru", c.NameRu + " у врага").Prop("v", -c.V).End();
            }

            o.End();
        }

        /// <summary>
        /// The old forecast of a battle between two armies (05 §14.6 without terrain and river), when the dice forecast has
        /// no pair (no war and no raid between them): power with counters, commander
        /// advantage, win chance of <paramref name="ours"/>.
        /// </summary>
        internal Fx BattleChance(in ArmyRow ours, in ArmyRow theirs)
        {
            WarRules rules = Rules!;
            Span<int> a = stackalloc int[UnitClass.Count];
            Span<int> b = stackalloc int[UnitClass.Count];
            Battles.UnitsOf(ours, a);
            Battles.UnitsOf(theirs, b);
            int ma = World.Characters.Contains(ours.Commander) ? World.Characters.Get(ours.Commander).Martial : 0;
            int mb = World.Characters.Contains(theirs.Commander) ? World.Characters.Get(theirs.Commander).Martial : 0;
            Fx pa = WarMath.Power(rules, a, b, 0);
            Fx pb = WarMath.Power(rules, b, a, 0);
            return WarMath.WinChance(WarMath.Ratio(rules, pa, WarMath.CommanderAdvantage(rules, ma, mb), pb, WarMath.CommanderAdvantage(rules, mb, ma)));
        }

        private void FBattle(JsonOut o, ArmyId ours, ArmyId theirs)
        {
            if (!World.Armies.Contains(ours) || !World.Armies.Contains(theirs) || Rules == null)
            {
                o.Obj().Prop("error", "no army").End();
                return;
            }

            ArmyRow a = World.Armies.Get(ours);
            ArmyRow b = World.Armies.Get(theirs);
            LineForecast? df = WarForecasts.Battle(World, Balance, ours, theirs)?.Line;
            Fx c = df?.Chance ?? BattleChance(a, b);
            o.Obj().Prop("chance", (c * 100).RoundToInt()).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(c)))
                .Prop("ourMen", a.Men).Prop("theirMen", SeenMen(theirs, b));
            WriteDiceBands(o, df);
            o.End();
        }

        private void QWar(JsonOut o, WarId id)
        {
            World w = World;
            if (!w.Wars.Wars.Contains(id) || Rules == null)
            {
                o.Obj().Prop("error", "no war").End();
                return;
            }

            WarRow row = w.Wars.Wars.Get(id);
            WarSide side = WarQueries.SideOf(w, id, Player);
            WarSide view = side == WarSide.None ? WarSide.Attacker : side;
            ScoreParts mine = WarDiplomacy.Parts(w, Rules, id, view);
            ScoreParts theirs = WarDiplomacy.Parts(w, Rules, id, WarQueries.Opposite(view));
            o.Obj().Prop("id", H(id.Packed)).Prop("attacker", Name(row.Attacker)).Prop("defender", Name(row.Defender))
                .Prop("cb", Ru.Cb(row.CasusBelli)).Prop("target", TitleName(row.Target)).Prop("started", Ru.Date(row.Started))
                .Prop("months", (w.Date - row.Started) / 30).Prop("side", side.ToString()).Prop("lead", row.Attacker == Player || row.Defender == Player)
                .Prop("score", WarDiplomacy.ScoreFor(w, Rules, id, view), 0)
                .Prop("scoreOffer", Rules.ScoreOffer, 0).Prop("scoreEnforce", Rules.ScoreEnforce, 0);
            o.Key("parts").Arr();
            Part(o, "Битвы", mine.Battles, theirs.Battles);
            Part(o, "Цели войны", mine.Targets, theirs.Targets);
            Part(o, "Прочие графства", mine.Others, theirs.Others);
            Part(o, "Удержание цели", mine.Hold, theirs.Hold);
            Part(o, "Пленники", mine.Prisoners, theirs.Prisoners);
            o.End();
            o.Key("occupied").Arr();
            foreach (CountyId c in w.Counties)
            {
                CountyWarRow cw = w.Wars.PeekCounty(c.Index);
                if (cw.OccupiedIn == id && !cw.Occupier.IsNone)
                {
                    o.Obj().Prop("id", CountyKey(c)).Prop("name", CountyName(c)).Prop("by", Name(cw.Occupier)).Prop("ours", WarQueries.SideOf(w, id, cw.Occupier) == view).End();
                }
            }

            o.End();
            o.Key("armies").Arr();
            foreach (ArmyId a in w.Armies)
            {
                ArmyRow ar = w.Armies.Get(a);
                WarSide s = w.Wars.DirectSide(id, ar.Owner);
                if (s != WarSide.None)
                {
                    o.Obj().Prop("id", H(a.Packed)).Prop("owner", Name(ar.Owner)).Prop("men", SeenMen(a, ar)).Prop("ours", s == view).Prop("loc", CountyName(ar.Location)).End();
                }
            }

            o.End();
            o.Key("peace").Arr();
            if (row.Attacker == Player || row.Defender == Player)
            {
                PeaceOption(o, id, PeaceKind.Demand, side == WarSide.Attacker ? "Победа: требовать цель войны" : "Победа: враг признаёт поражение");
                PeaceOption(o, id, PeaceKind.White, "Белый мир: разойтись без условий");
                PeaceOption(o, id, PeaceKind.Concede, "Повинная: уступить врагу");
            }

            o.End();

            // «Мир с войском» (откуп): danegeld to a raider we are at war with, when war-ext allows it.
            CharacterId enemy = side == WarSide.Attacker ? row.Defender : row.Attacker;
            if (side != WarSide.None)
            {
                FDanegeldProp(o, enemy);
            }

            o.End();
        }

        private void Part(JsonOut o, string name, Fx ours, Fx theirs)
        {
            o.Obj().Prop("name", name).Prop("ours", ours, 1).Prop("theirs", theirs, 1).End();
        }

        private void PeaceOption(JsonOut o, WarId war, PeaceKind kind, string text)
        {
            string? why = WarDiplomacy.CheckOffer(World, Rules!, Player, war, kind);
            o.Obj().Prop("kind", kind.ToString()).Prop("text", text).Prop("ok", why == null).Prop("reason", why == null ? string.Empty : Ru.Reason(why)).End();
        }

        private void FDanegeldProp(JsonOut o, CharacterId raider)
        {
            if (Rules == null || !World.Characters.Contains(raider))
            {
                return;
            }

            WarExt ext = WarExt.Of(World, Balance, Rules);
            string? why = ext.CheckDanegeld(World, Player, raider);
            o.Key("danegeld").Obj().Prop("raider", H(raider.Packed)).Prop("raiderName", Name(raider)).Prop("cost", ext.DanegeldCost(World, Player, raider), 0)
                .Prop("ok", why == null).Prop("reason", why == null ? string.Empty : Ru.Reason(why)).Prop("truceYears", Rules.Ext.DanegeldTruceYears).End();
        }

        private void FDanegeld(JsonOut o, CharacterId raider)
        {
            o.Obj();
            FDanegeldProp(o, raider);
            o.End();
        }

        private void QRaid(JsonOut o, ArmyId id)
        {
            World w = World;
            int i = RaidIndex(id);
            if (i < 0 || Rules == null)
            {
                o.Obj().Prop("error", "no raid").End();
                return;
            }

            RaidRow r = w.Wars.Ext.Raids[i];
            ArmyRow a = w.Armies.Get(id);
            int eta = EtaDays(id);
            o.Obj().Prop("army", H(id.Packed)).Prop("raider", H(r.Raider.Packed)).Prop("raiderName", Name(r.Raider)).Prop("men", SeenMen(id, a))
                .Prop("target", CountyKey(r.Target)).Prop("targetName", CountyName(r.Target)).Prop("loc", CountyKey(a.Location)).Prop("locName", CountyName(a.Location))
                .Prop("eta", eta).Prop("loot", r.Loot, 0).Prop("phase", r.Phase == RaidPhase.Out ? "out" : "home");

            // Answers (≤ 4, 16 §2.6): intercept with an army in the field (will we make it?), raise the banners, buy them off.
            o.Key("answers").Arr();
            foreach (ArmyId mine in w.Armies)
            {
                ArmyRow m = w.Armies.Get(mine);
                if (m.Owner != Player || m.State == ArmyState.Mustering)
                {
                    continue;
                }

                PathTo(m.NextCounty.IsNone ? m.Location : m.NextCounty, r.Target, out Fx d);
                int days = d == Fx.MaxValue ? -1 : d.RoundToInt();
                Fx chance = WarForecasts.Battle(w, Balance, mine, id)?.Chance ?? BattleChance(m, a);
                o.Obj().Prop("kind", "intercept").Prop("army", H(mine.Packed)).Prop("text", "Перехватить войском из " + CountyName(m.Location))
                    .Prop("days", days).Prop("inTime", days >= 0 && days <= eta).Prop("chance", (chance * 100).RoundToInt()).Prop("forecast", Ru.Forecast(WarMath.ForecastOf(chance))).End();
            }

            string? raiseWhy = new MK.Sim.Commands.RaiseArmyCommand(Player).Validate(w, Balance);
            o.Obj().Prop("kind", "raise").Prop("text", "Созвать знамёна").Prop("ok", raiseWhy == null).Prop("reason", raiseWhy == null ? "Ширы сходятся до " + Ru.Int(LastShire()) + " дн. — к этому набегу можно не успеть" : Ru.Reason(raiseWhy)).End();
            o.End();
            FDanegeldProp(o, r.Raider);
            o.End();
        }

        // The day the last shire of «всех» comes.
        private int LastShire()
        {
            var plan = new List<MusterPlanRow>();
            Mobilization.Plan(World, Balance, Rules!, Player, plan);
            int last = 0;
            foreach (MusterPlanRow r in plan)
            {
                last = Math.Max(last, r.Days);
            }

            return last;
        }

        // 19 §3.3 «Созыв» (Э4): the plan of the sim before the order — per shire its point, men, days and kinds of cards; the
        // button, the preview and the toast take their numbers from here.
        private void QMusterPlan(JsonOut o)
        {
            World w = World;
            o.Obj();
            if (Rules == null)
            {
                o.Prop("ok", false).End();
                return;
            }

            var plan = new List<MusterPlanRow>();
            Mobilization.Plan(w, Balance, Rules, Player, plan);
            UnitCatalog cat = Rules.Catalog;
            int min = int.MaxValue;
            int max = 0;
            int total = 0;
            o.Prop("ok", plan.Count > 0).Key("rows").Arr();
            foreach (MusterPlanRow r in plan)
            {
                min = Math.Min(min, r.Days);
                max = Math.Max(max, r.Days);
                total += r.Men;
                o.Obj().Prop("point", CountyKey(r.Point)).Prop("pointName", ShortName(CountyName(r.Point)))
                    .Prop("county", r.Origin.IsNone ? null : CountyKey(r.Origin)).Prop("name", r.Origin.IsNone ? "земли края" : CountyName(r.Origin))
                    .Prop("vassal", r.Vassal.IsNone ? null : Name(r.Vassal)).Prop("men", r.Men).Prop("days", r.Days);
                o.Key("cards").Arr();
                PlanCard(o, cat, r.FyrdKind, r.Fyrd);
                PlanCard(o, cat, r.ThegnsKind, r.Thegns);
                PlanCard(o, cat, r.TownKind, r.Town);
                PlanCard(o, cat, r.ChurchKind, r.Church);
                o.End().End();
            }

            o.End().Prop("total", total).Prop("daysMin", plan.Count > 0 ? min : 0).Prop("daysMax", max).End();
        }

        private static void PlanCard(JsonOut o, UnitCatalog cat, int kind, int men)
        {
            UnitKindDef? d = men > 0 ? cat.Kind(kind) : null;
            if (d == null)
            {
                return;
            }

            int k = d.NameRu.IndexOf(" {", StringComparison.Ordinal);
            o.Obj().Prop("kind", d.Id).Prop("ru", d.Id == "u.church" ? "Люди церкви" : k > 0 ? d.NameRu.Substring(0, k) : d.NameRu).Prop("men", men).End();
        }

        private static string ShortName(string name)
        {
            int k = name.IndexOf(" (", StringComparison.Ordinal);
            return k > 0 ? name.Substring(0, k) : name;
        }

        private void QSiege(JsonOut o, CountyId c)
        {
            World w = World;
            if (!w.Counties.Contains(c) || Rules == null)
            {
                o.Obj().Prop("error", "no county").End();
                return;
            }

            CountyWarRow cw = w.Wars.PeekCounty(c.Index);
            int fort = WarQueries.FortLevel(w, Rules, c);
            int garrison = WarQueries.Garrison(w, Rules, c);
            o.Obj().Prop("county", CountyKey(c)).Prop("name", CountyName(c)).Prop("fort", fort).Prop("garrison", garrison)
                .Prop("progress", cw.SiegeProgress, 2).Prop("fork", cw.ForkReached && !cw.ForkResolved).Prop("mine", cw.Besieger == Player)
                .Prop("besieger", Name(cw.Besieger));
            if (!cw.SiegeWar.IsNone)
            {
                WarSide side = w.Wars.DirectSide(cw.SiegeWar, cw.Besieger);
                int men = Sieges.Besiegers(w, cw.SiegeWar, side, c, out bool engines, out _, out int martial);
                Fx total = WarMath.SiegeDays(Rules, Math.Max(1, fort), Math.Max(1, men), engines, martial);
                int left = ((Fx.One - cw.SiegeProgress) * total).RoundToInt();
                o.Prop("men", men).Prop("daysLeft", left).Prop("fallsOn", Ru.Date(w.Date.AddDays(Math.Max(0, left))));
                Fx bribe = WarMath.BribeCost(Rules, fort, w.Counties.Get(c).Development);
                o.Key("choices").Arr();
                Choice(o, c, SiegeChoice.Assault, "Штурм", "Город падёт сразу; потери 20–35 % осаждающих");
                Choice(o, c, SiegeChoice.Wait, "Ждать", "Осада идёт своим ходом, падёт ≈ " + Ru.Date(w.Date.AddDays(Math.Max(0, left))));
                Choice(o, c, SiegeChoice.Bribe, "Подкупить коменданта", "Цена " + bribe.ToString(0) + " зол., удача ≈ " + (Rules.BribeChance * 100).RoundToInt().ToString(System.Globalization.CultureInfo.InvariantCulture) + " %");
                o.End();
            }

            o.End();
        }

        private void Choice(JsonOut o, CountyId c, SiegeChoice choice, string name, string text)
        {
            string? why = Sieges.CheckDecision(World, Rules!, Player, c, choice);
            o.Obj().Prop("choice", choice.ToString()).Prop("name", name).Prop("text", text).Prop("ok", why == null).Prop("reason", why == null ? string.Empty : Ru.Reason(why)).End();
        }

        /// <summary>
        /// Keys the client's portrait generator needs (PortraitGen): content id of a day-0 character (its CAST entry),
        /// culture id, house and parents (packed), married flag. Read-only display data.
        /// </summary>
        internal void WritePortraitKeys(JsonOut o, CharacterId id)
        {
            CharacterRow c = World.Characters.Get(id);
            string key = Loaded.ContentId(id);
            if (key.Length > 0 && c.ContentKey != MK.Core.Hashing.Fnv1a64.Hash(key))
            {
                key = string.Empty;
            }

            // Culture is 1-based in the world (0 = none): WorldLoader stores index + 1.
            string culture = c.Culture >= 1 && c.Culture <= MK.Content.Validation.ReferenceData.Cultures.Count ? MK.Content.Validation.ReferenceData.Cultures[c.Culture - 1] : string.Empty;
            o.Prop("key", key.Length > 0 ? key : null).Prop("culture", culture).Prop("house", c.House.IsNone ? null : H(c.House.Packed))
                .Prop("father", c.Father.IsNone ? null : H(c.Father.Packed)).Prop("mother", c.Mother.IsNone ? null : H(c.Mother.Packed))
                .Prop("married", !c.PrimarySpouse.IsNone).Prop("ruler", World.Rulers.Contains(id));
        }

        private void QCharacter(JsonOut o, CharacterId id)
        {
            World w = World;
            if (!w.Characters.Contains(id))
            {
                o.Obj().Prop("error", "no character").End();
                return;
            }

            CharacterRow c = w.Characters.Get(id);
            bool alive = c.IsAlive;
            int age = alive ? LifeRules.Age(c, w.Date) : c.Death.YearsSince(c.Birth);
            o.Obj().Prop("id", H(id.Packed)).Prop("name", Name(id)).Prop("female", (c.Flags & CharacterFlags.Female) != 0).Prop("alive", alive)
                .Prop("age", age).Prop("born", c.Birth.Year).Prop("title", TitleName(c.PrimaryTitle)).Prop("player", id == Player)
                .Prop("health", c.Health.ToString(2)).Prop("realm", RealmKey(id))
                .Prop("liege", c.Liege.IsNone ? null : H(c.Liege.Packed)).Prop("liegeName", c.Liege.IsNone ? null : Name(c.Liege))
                .Prop("prisoner", (c.Flags & CharacterFlags.Prisoner) != 0).Prop("clergy", (c.Flags & CharacterFlags.Clergy) != 0);
            WritePortraitKeys(o, id);
            if (!alive)
            {
                o.Prop("died", Ru.Date(c.Death));
            }

            o.Key("skills").Arr();
            Skill(o, "Дипломатия", c.Diplomacy);
            Skill(o, "Военное дело", c.Martial);
            Skill(o, "Хозяйство", c.Stewardship);
            Skill(o, "Интриги", c.Intrigue);
            Skill(o, "Учёность", c.Learning);
            o.End();
            o.Key("family").Arr();
            Rel(o, "Отец", c.Father);
            Rel(o, "Мать", c.Mother);
            Rel(o, (c.Flags & CharacterFlags.Female) != 0 ? "Муж" : "Жена", c.PrimarySpouse);
            var kids = new List<CharacterId>();
            foreach (CharacterId k in w.Characters)
            {
                CharacterRow kr = w.Characters.Get(k);
                if (kr.Father == id || kr.Mother == id)
                {
                    kids.Add(k);
                }
            }

            LifeRules.SortByAge(w, kids);
            foreach (CharacterId k in kids)
            {
                Rel(o, (w.Characters.Get(k).Flags & CharacterFlags.Female) != 0 ? "Дочь" : "Сын", k);
            }

            o.End();
            o.Key("titles").Arr();
            ReadOnlySpan<TitleId> titles = w.Indexes.TitlesOf(w, id);
            for (int i = 0; i < titles.Length; i++)
            {
                o.Obj().Prop("id", Loaded.ContentId(titles[i])).Prop("name", TitleName(titles[i])).Prop("tier", (int)w.Titles.Get(titles[i]).Tier).End();
            }

            o.End();
            if (alive && titles.Length > 0)
            {
                SuccessionPlan plan = MK.Sim.Life.Succession.Preview(w, id);
                o.Key("heir").Obj().Prop("id", plan.Main.IsNone ? null : H(plan.Main.Packed)).Prop("name", Name(plan.Main)).Prop("titles", plan.Titles.Count).End();
            }

            o.End();
        }

        private static void Skill(JsonOut o, string name, int value) => o.Obj().Prop("name", name).Prop("value", value).End();

        private void Rel(JsonOut o, string role, CharacterId id)
        {
            if (id.IsNone || !World.Characters.Contains(id))
            {
                return;
            }

            CharacterRow r = World.Characters.Get(id);
            o.Obj().Prop("role", role).Prop("id", H(id.Packed)).Prop("name", Name(id)).Prop("alive", r.IsAlive)
                .Prop("age", r.IsAlive ? LifeRules.Age(r, World.Date) : r.Death.YearsSince(r.Birth)).Prop("female", (r.Flags & CharacterFlags.Female) != 0);
            WritePortraitKeys(o, id);
            o.End();
        }

        private void QTreasury(JsonOut o)
        {
            World w = World;
            RulerRow r = w.Rulers.Contains(Player) ? w.Rulers.Get(Player) : default;
            o.Obj().Prop("gold", r.Gold, 0).Prop("prestige", r.Prestige, 0).Prop("piety", r.Piety, 0).Prop("md12", r.Md12, 1)
                .Prop("contract", r.TaxLevel.ToString()).Prop("debt", r.DebtStage.ToString());
            EconomySystem books = Books(out bool preview);
            if (books.TryGetLedger(Player, out RealmLedger l))
            {
                // 20 §4.4: VassalIncome of the ledger holds the abstract tenures too — each source has its own line, their sum is the gross.
                RealmMoney money = MoneyOf(l);
                o.Key("income").Arr();
                Line(o, "domain", "Свой удел", OfCents(money.Domain));
                Line(o, "vassals", "Вассалы", OfCents(money.Vassals));
                Line(o, "abstract", "Под элдорменами", OfCents(money.Abstract));
                // разовые деньги месяца (они в «Итого», но не в месячном прогнозе): возврат за стройки, война в плюс
                if (!preview && l.War.Construction > Fx.Zero)
                {
                    Line(o, "refund", "Возврат за стройки (разово)", l.War.Construction);
                }

                if (!preview && l.War.Net > Fx.Zero)
                {
                    Line(o, "war", "Война: добыча и выкупы (разово)", l.War.Net);
                }

                o.End();
                o.Key("expenses").Arr();
                Line(o, "retinue", "Дружина", l.RetinueUpkeep);
                Line(o, "levy", "Ополчение в поле", l.LevyUpkeep);
                Line(o, "burhs", "Бурги", l.BurhUpkeep);
                Line(o, "court", "Двор", l.CourtUpkeep);
                Line(o, "works", "Стройки", l.ConstructionSpend + l.GreatWorkSpend);
                Line(o, "liege", "Сюзерену", l.PaidToLiege);
                // задаток платится в день приказа: без этой строки «Итого» не сходилось со слагаемыми (UAT BUILD-07)
                if (!preview && l.War.Construction < Fx.Zero)
                {
                    Line(o, "deposit", "Задатки строек (разово)", -l.War.Construction);
                }

                if (!preview && l.War.Net < Fx.Zero)
                {
                    Line(o, "war", "Война: наёмники и откупы (разово)", -l.War.Net);
                }

                o.End();
                o.Prop("preview", preview).Prop("gross", OfCents(money.Gross), 2).Prop("monthly", MonthlyNet(books, r.LastBalance), 2);
                if (!preview)
                {
                    // The result of the last month exists only after a pulse; a preview is a forecast («прогноз» on the sheet).
                    o.Prop("net", l.NetWithWar, 2).Prop("war", l.War.Net, 2);
                }
            }

            if (w.Characters.Contains(Player))
            {
                DomainLimitNow(out int used, out int max, out Fx mult);
                o.Prop("domainCounties", used).Prop("domainLimit", max).Prop("domainMultiplier", mult, 2);
            }

            if (Rules != null)
            {
                int maa = 0;
                for (int k = 0; k < UnitClass.Count - 1; k++)
                {
                    maa += Mobilization.MenAtArmsAvailable(Rules, r, (RegimentKind)k);
                }

                o.Prop("levyAvailable", Mobilization.AvailableLevy(w, Balance, Rules, Player)).Prop("menAtArms", maa)
                    .Prop("fullStrength", Mobilization.FullStrength(w, Balance, Rules, Player));
                string? why = new MK.Sim.Commands.RaiseArmyCommand(Player).Validate(w, Balance);
                o.Prop("canRaise", why == null).Prop("raiseReason", why == null ? string.Empty : Ru.Reason(why));
            }

            o.End();
        }

        private static void Line(JsonOut o, string key, string name, Fx v) => o.Obj().Prop("key", key).Prop("name", name).Prop("value", v, 2).End();

        private void QRealm(JsonOut o)
        {
            World w = World;
            o.Obj().Prop("ruler", Name(Player)).Prop("realm", RealmName(Player)).Prop("counties", WarDiplomacy.RealmCounties(w, Player)).Prop("domain", CountiesHeld(Player, CountyTenure.Direct));
            o.Key("titles").Arr();
            ReadOnlySpan<TitleId> titles = w.Indexes.TitlesOf(w, Player);
            TitleId primary = w.Characters.Get(Player).PrimaryTitle;
            for (int i = 0; i < titles.Length; i++)
            {
                TitleRow t = w.Titles.Get(titles[i]);
                o.Obj().Prop("id", Loaded.ContentId(titles[i])).Prop("name", TitleName(titles[i])).Prop("tier", (int)t.Tier).Prop("primary", titles[i] == primary).End();
            }

            o.End();
            List<CharacterId> people = AdultsOfRealm();
            o.Key("vassals").Arr();
            foreach (CharacterId c in people)
            {
                CharacterRow cr = w.Characters.Get(c);
                if (cr.Liege == Player && !cr.PrimaryTitle.IsNone)
                {
                    o.Obj().Prop("id", H(c.Packed)).Prop("name", Name(c)).Prop("title", TitleName(cr.PrimaryTitle)).Prop("counties", DomainCount(c));
                    OpinionProps(o, c);
                    o.End();
                }
            }

            o.End();
            WriteGrants(o, people);
            o.End();
        }

        private void QChronicle(JsonOut o, bool all)
        {
            o.Obj().Key("entries").Arr();
            int shown = 0;
            for (int i = Chronicle.Count - 1; i >= 0 && shown < 200; i--)
            {
                ChronicleEntry e = Chronicle[i];
                if (!all && !e.Mine)
                {
                    continue;
                }

                o.Obj().Prop("date", Ru.Date(new GameDate(e.Day))).Prop("year", new GameDate(e.Day).Year).Prop("kind", e.Kind).Prop("text", e.Text).Prop("county", e.County).Prop("mine", e.Mine).End();
                shown++;
            }

            o.End().End();
        }
    }
}
