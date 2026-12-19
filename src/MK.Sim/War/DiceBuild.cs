using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>
    /// Builds a <see cref="BattleSetup"/> from the world (19 §5.2–5.3, §5.11): the arrived unit cards, the named people and their
    /// cards of 19 §8, the power by the cards, the chips of the Надбавка, the starting Дух, the decks. Read-only.
    /// </summary>
    public static class DiceBuild
    {
        // 2^((n − 0,5) / 5) for n = 1…10 in millionths: the ratio from which «Числом» is n (19 §5.2).
        private static readonly int[] PowerSteps = { 1071773, 1231144, 1414214, 1624505, 1866066, 2143547, 2462289, 2828427, 3249010, 3732132 };

        private static readonly object LeaderGate = new object();

        // A forecast «at the meeting» (19 §5.10): cards on the road that come by this day count as come. 0 — off (battles
        // and the AI always see only the come cards). Set only around a view call by WarForecasts.
        [ThreadStatic]
        private static int _asOfDay;

        /// <summary>The day by which cards on the road count as come in a forecast; 0 when off.</summary>
        internal static int AsOfDay
        {
            get => _asOfDay;
            set => _asOfDay = value;
        }

        // Keyed weakly: a rules object dropped with its balance (a new game in the same worker, a test world) takes its map
        // with it.
        private static readonly ConditionalWeakTable<AttackRules, Dictionary<ulong, LeaderCardDef>> LeaderMaps = new ConditionalWeakTable<AttackRules, Dictionary<ulong, LeaderCardDef>>();

        /// <summary>«Числом» (19 §5.2): <c>clamp(round(5 · log2(strong / weak)), 0, 10)</c> by fixed thresholds.</summary>
        public static int PowerChip(Fx strong, Fx weak)
        {
            if (weak <= Fx.Zero)
            {
                return strong > Fx.Zero ? 10 : 0;
            }

            // strong / weak ≥ step, compared on the ratio (the products would overflow Fx for large hosts).
            if (strong >= weak * 4)
            {
                return 10;
            }

            Fx ratio = strong / weak;
            int n = 0;
            for (int i = 0; i < PowerSteps.Length; i++)
            {
                if (ratio >= Fx.FromRatio(PowerSteps[i], 1000000))
                {
                    n = i + 1;
                }
            }

            return n;
        }

        /// <summary>«Полководец»: <c>clamp(round((own − enemy) / 4), 0, 4)</c>.</summary>
        public static int CommanderChip(int own, int enemy)
        {
            int diff = own - enemy;
            return diff <= 0 ? 0 : Math.Min(4, (diff + 2) / 4);
        }

        /// <summary>The leader card of a character by its content key; null when none.</summary>
        public static LeaderCardDef? LeaderCard(World world, AttackRules rules, CharacterId id)
        {
            if (world is null || rules is null || rules.Leaders.Count == 0 || !world.Characters.Contains(id))
            {
                return null;
            }

            Dictionary<ulong, LeaderCardDef> map;
            lock (LeaderGate)
            {
                if (!LeaderMaps.TryGetValue(rules, out map!))
                {
                    map = new Dictionary<ulong, LeaderCardDef>();
                    foreach (LeaderCardDef d in rules.Leaders)
                    {
                        map[Fnv1a64.Hash(d.Ch)] = d;
                    }

                    LeaderMaps.Add(rules, map);
                }
            }

            return map.TryGetValue(world.Characters.Get(id).ContentKey, out LeaderCardDef? c) ? c : null;
        }

        /// <summary>
        /// The setup of a battle at <paramref name="county"/> between the gathered sides (<paramref name="att"/> attacks;
        /// <paramref name="defenderSide"/> is its war side, or <see cref="WarSide.Defender"/> outside a war).
        /// </summary>
        public static BattleSetup Build(World world, WarRules rules, WarId war, CountyId county, BattleSide att, BattleSide def, WarSide defenderSide, DiceKey key, int battleId, bool river)
        {
            if (world is null || rules is null || att is null || def is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : rules is null ? nameof(rules) : att is null ? nameof(att) : nameof(def));
            }

            var s = new BattleSetup
            {
                Rules = rules,
                Key = key,
                BattleId = battleId,
                Seed = world.Seed,
                War = war,
                County = county,
                Year = world.Date.Year,
            };
            if (world.Counties.Contains(county))
            {
                s.Terrain = world.Counties.Get(county).Terrain;
                s.RiverCounty = world.Sites.HasRiver(county);
                s.Coast = world.Sites.IsCoast(county);
                ReadOnlySpan<MK.Sim.Map.CountyLink> links = world.Adjacency.Neighbours(county);
                for (int i = 0; i < links.Length; i++)
                {
                    if (!world.Counties.Contains(links[i].To))
                    {
                        continue;
                    }

                    int t = world.Counties.Get(links[i].To).Terrain;
                    s.MarshNear |= t == BattleSetup.Marsh;
                    s.ForestNear |= t == BattleSetup.Forest;
                }
            }

            s.A = Side(world, rules, att, false);
            s.D = Side(world, rules, def, true);
            s.A.River = river;
            s.Skirmish = s.A.Men < rules.Attacks.SkirmishMen && s.D.Men < rules.Attacks.SkirmishMen;

            // Walls and the camp: only for the side that holds the county.
            bool holds = war.IsNone
                ? HoldsWithoutWar(world, county, def)
                : WarQueries.ControllerSide(world, war, county) == defenderSide;
            int fort = holds && world.Counties.Contains(county) ? WarQueries.FortLevel(world, rules, county) : 0;
            HostRow host = world.Wars.Ext.Attack.Host;
            s.Camp = host.Formed && host.Camp == county && s.D.Host;
            s.Fort = Math.Min(3, Math.Max(fort, s.Camp ? 1 : 0));
            if (world.Counties.Contains(county))
            {
                ref CountyWarRow cw = ref world.Wars.County(county.Index);
                s.Siege = !cw.SiegeWar.IsNone && att.Owners.Contains(cw.Besieger);
            }

            s.Great = Great(world, rules, s);
            Power(rules, s.A, s.D);
            Power(rules, s.D, s.A);
            BaseChips(s);
            Mods(world, rules, s, river);
            Morale(world, rules, s, false);
            Morale(world, rules, s, true);
            DiceBattle.BuildDeck(s, true);
            DiceBattle.BuildDeck(s, false);
            return s;
        }

        // Outside a war (a raid met by an interceptor) the walls help the side whose realm holds the county.
        private static bool HoldsWithoutWar(World world, CountyId county, BattleSide def)
        {
            if (!world.Counties.Contains(county) || def.Lead.IsNone)
            {
                return false;
            }

            CharacterId h = WarQueries.CountyHolder(world, county);
            CharacterId top = h.IsNone ? CharacterId.None : WarQueries.TopLiege(world, h);
            return !top.IsNone && WarQueries.TopLiege(world, def.Lead) == top;
        }

        private static DiceSide Side(World world, WarRules rules, BattleSide src, bool defender)
        {
            var side = new DiceSide { Defender = defender, Source = src, Men = src.Men, Martial = src.Martial };
            UnitCatalog cat = rules.Catalog;
            List<ArmyUnitRow> rows = world.Wars.Units;
            HostRow host = world.Wars.Ext.Attack.Host;
            Span<int> units = stackalloc int[UnitClass.Count];
            for (int i = 0; i < src.Armies.Count; i++)
            {
                ArmyId id = src.Armies[i];
                if (!world.Armies.Contains(id))
                {
                    continue;
                }

                ArmyRow a = world.Armies.Get(id);
                int before = side.Units.Count;
                if (cat.Enabled)
                {
                    for (int k = 0; k < rows.Count; k++)
                    {
                        ArmyUnitRow u = rows[k];
                        if (u.Army != id || !(u.Arrived || (_asOfDay > 0 && u.ReadyOn.Days <= _asOfDay)) || u.Men <= 0)
                        {
                            continue;
                        }

                        UnitKindDef? d = cat.Kind(u.Kind);
                        side.Units.Add(new DiceUnit
                        {
                            Id = u.Id,
                            Army = id,
                            Kind = u.Kind,
                            Def = d,
                            Class = d?.Class ?? u.Pool,
                            Men = u.Men,
                            Origin = u.Origin,
                            Leader = u.Leader,
                            Overdue = (u.Flags & UnitFlags.Overdue) != 0,
                            Region = RegionTrait(world, cat, u.Origin),
                        });
                    }
                }

                if (side.Units.Count == before)
                {
                    // No cards: the class counters stand in for them.
                    units.Clear();
                    Battles.UnitsOf(a, units);
                    for (int c = 0; c < UnitClass.Count; c++)
                    {
                        if (units[c] > 0)
                        {
                            side.Units.Add(new DiceUnit { Id = 0, Army = id, Class = c, Men = units[c] });
                        }
                    }
                }

                int raid = world.Wars.Ext.RaidIndex(id);
                if (raid >= 0)
                {
                    side.Raid = true;
                    RaidPhase ph = world.Wars.Ext.Raids[raid].Phase;
                    side.Scattered |= ph == RaidPhase.Pillaging || ph == RaidPhase.Packing;
                }

                side.Host |= host.Formed && (host.Army == id || (a.Owner == host.Leader && !host.Leader.IsNone));
                side.Ruler |= a.Carries(a.Owner) && world.Characters.Contains(a.Owner) && (world.Characters.Get(a.Owner).Flags & CharacterFlags.Ruler) != 0;
            }

            side.Guards = side.Units.Exists(u => u.Has("bodyguard"));
            People(world, rules, src, side);
            side.Tendency = Tendency(world, src.Commander);
            side.Edge = Battles.EdgeOf(world, src);
            return side;
        }

        private static string RegionTrait(World world, UnitCatalog cat, CountyId origin)
        {
            if (origin.IsNone || !world.Counties.Contains(origin) || cat.RegionTraits.Count == 0)
            {
                return string.Empty;
            }

            int t = world.Counties.Get(origin).Terrain;
            string terrain = t == BattleSetup.Marsh ? "marsh" : t == BattleSetup.Forest ? "forest" : t == BattleSetup.Hills ? "hills" : t == BattleSetup.Mountains ? "mountains" : string.Empty;
            if (terrain.Length > 0 && cat.RegionTraits.TryGetValue(terrain, out UnitTraitDef? d))
            {
                return d.Id;
            }

            return world.Sites.IsCoast(origin) && cat.RegionTraits.TryGetValue("coast", out UnitTraitDef? c) ? c.Id : string.Empty;
        }

        // The commander first, then the nobles of the armies and the other commanders, then the card leaders; no repeats.
        private static void People(World world, WarRules rules, BattleSide src, DiceSide side)
        {
            var seen = new List<CharacterId>();
            void Add(CharacterId id, bool commander, bool noble, bool cardLeader)
            {
                if (id.IsNone || seen.Contains(id) || !WarQueries.IsLiving(world, id))
                {
                    return;
                }

                ref CharacterRow c = ref world.Characters.Get(id);
                if ((c.Flags & CharacterFlags.Prisoner) != 0)
                {
                    return;
                }

                seen.Add(id);
                LeaderCardDef? card = LeaderCard(world, rules.Attacks, id);
                side.People.Add(new DicePerson
                {
                    Id = id,
                    Key = card?.Ch ?? string.Empty,
                    Martial = c.Martial,
                    Prowess = c.Prowess,
                    Commander = commander,
                    Noble = noble,
                    CardLeader = cardLeader,
                    Ruler = src.Owners.Contains(id) && (c.Flags & CharacterFlags.Ruler) != 0,
                    Kin = OwnersHouse(world, src, c.House),
                    Clergy = (c.Flags & CharacterFlags.Clergy) != 0,
                    Card = card,
                });
            }

            Add(src.Commander, true, false, false);
            for (int i = 0; i < src.Armies.Count; i++)
            {
                if (!world.Armies.Contains(src.Armies[i]))
                {
                    continue;
                }

                ArmyRow a = world.Armies.Get(src.Armies[i]);
                if (rules.Catalog.Enabled)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        Add(a.GetNoble(k), false, true, false);
                    }
                }

                Add(a.Commander, false, true, false);
            }

            if (!rules.Catalog.Enabled)
            {
                for (int i = 0; i < src.Knights.Count; i++)
                {
                    Add(src.Knights[i], false, true, false);
                }
            }

            for (int i = 0; i < side.Units.Count; i++)
            {
                Add(side.Units[i].Leader, false, false, true);
            }
        }

        private static bool OwnersHouse(World world, BattleSide src, HouseId house)
        {
            if (house.IsNone)
            {
                return false;
            }

            for (int i = 0; i < src.Owners.Count; i++)
            {
                if (world.Characters.Contains(src.Owners[i]) && world.Characters.Get(src.Owners[i]).House == house)
                {
                    return true;
                }
            }

            return false;
        }

        private static CardStance Tendency(World world, CharacterId cmd)
        {
            if (cmd.IsNone || !world.Characters.Contains(cmd) || world.RpContent == null)
            {
                return CardStance.None;
            }

            if (MK.Sim.Roleplay.Rp.HasTrait(world, cmd, "tr.bold") || MK.Sim.Roleplay.Rp.HasTrait(world, cmd, "tr.irascible"))
            {
                return CardStance.Push;
            }

            if (MK.Sim.Roleplay.Rp.HasTrait(world, cmd, "tr.meek") || MK.Sim.Roleplay.Rp.HasTrait(world, cmd, "tr.timid"))
            {
                return CardStance.Wall;
            }

            return MK.Sim.Roleplay.Rp.HasTrait(world, cmd, "tr.sly") ? CardStance.Flank : CardStance.None;
        }

        // Power by the cards (19 §4.1): (Атк + Защ) / 2 per 100 men × the counter of the card's class against the enemy mix,
        // + the prowess of the nobles.
        /// <summary>
        /// The power of <paramref name="me"/> by its cards against the mix of <paramref name="foe"/> (19 §4.1); sets
        /// <see cref="DiceSide.Power"/>.
        /// </summary>
        public static void Power(WarRules rules, DiceSide me, DiceSide foe)
        {
            if (rules is null || me is null || foe is null)
            {
                throw new ArgumentNullException(rules is null ? nameof(rules) : me is null ? nameof(me) : nameof(foe));
            }

            Span<int> enemy = stackalloc int[UnitClass.Count];
            for (int i = 0; i < foe.Units.Count; i++)
            {
                int c = Math.Max(0, Math.Min(UnitClass.Count - 1, foe.Units[i].Class));
                enemy[c] += foe.Units[i].Men;
            }

            Fx p = Fx.Zero;
            for (int i = 0; i < me.Units.Count; i++)
            {
                DiceUnit u = me.Units[i];
                int c = Math.Max(0, Math.Min(UnitClass.Count - 1, u.Class));
                Fx stat = u.Def != null ? Fx.FromRatio(u.Def.Attack + u.Def.Defense, 2) : (rules.Units[c].Attack + rules.Units[c].Defense) / 2;
                p += Fx.FromRatio(u.Men, Math.Max(1, rules.RegimentSize)) * stat * WarMath.CounterFactor(rules, c, enemy);
            }

            int prowess = 0;
            for (int i = 0; i < me.People.Count; i++)
            {
                if (me.People[i].Noble)
                {
                    prowess += me.People[i].Prowess;
                }
            }

            me.Power = p + (rules.KnightProwessPower * prowess);
        }

        /// <summary>
        /// The chips of 19 §5.2 that need no world: «Числом» by the power ratio, «Полководец», the ground and the walls of the
        /// defender. Adds to <see cref="DiceSide.Mods"/> and sets <see cref="DiceSide.ModStatic"/>.
        /// </summary>
        public static void BaseChips(BattleSetup s)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            WarRules rules = s.Rules;
            DiceSide a = s.A;
            DiceSide d = s.D;
            if (a.Power >= d.Power)
            {
                int n = PowerChip(a.Power, d.Power);
                if (n > 0)
                {
                    a.Mods.Add(new DiceChip("power", "Числом", n));
                }
            }
            else
            {
                int n = PowerChip(d.Power, a.Power);
                if (n > 0)
                {
                    d.Mods.Add(new DiceChip("power", "Числом", n));
                }
            }

            int ca = CommanderChip(a.Martial, d.Martial);
            int cd = CommanderChip(d.Martial, a.Martial);
            if (ca > 0)
            {
                a.Mods.Add(new DiceChip("cmd", "Полководец", ca));
            }

            if (cd > 0)
            {
                d.Mods.Add(new DiceChip("cmd", "Полководец", cd));
            }

            int terrain = s.Terrain < rules.TerrainDefense.Length ? rules.TerrainDefense[s.Terrain] / 2 : 0;
            if (terrain > 0)
            {
                d.Mods.Add(new DiceChip("terrain", TerrainRu(s.Terrain), terrain));
            }

            if (s.Fort > 0)
            {
                d.Mods.Add(new DiceChip("fort", s.Camp && s.Fort == 1 ? "Стан" : "Укрепление", s.Fort));
            }

            a.ModStatic = Sum(a.Mods);
            d.ModStatic = Sum(d.Mods);
        }

        private static void Mods(World world, WarRules rules, BattleSetup s, bool river)
        {
            DiceSide a = s.A;
            DiceSide d = s.D;
            if (river && Rivers.IsBlockingSide(world, d.Source) && world.Wars.Ext.Raids.Count > 0)
            {
                d.Mods.Add(new DiceChip("block", "Заслон на реке", Math.Max(1, rules.Attacks.BlockAdvantage / 2)));
            }

            for (int k = 0; k < 2; k++)
            {
                DiceSide me = k == 0 ? a : d;
                for (int i = 0; i < me.People.Count; i++)
                {
                    LeaderCardDef? lc = me.People[i].Card;
                    if (lc == null || lc.Type != "roll" || string.IsNullOrEmpty(lc.County) || Rivers.Resolve(world, lc.County) != s.County)
                    {
                        continue;
                    }

                    // 19 §8: «способность действует раз за бой, если не сказано иное» — the shire's +v goes to the first round.
                    me.Mods.Add(new DiceChip(DiceBattle.OnceChip, lc.NameRu, lc.V));
                }
            }

            a.ModStatic = Sum(a.Mods);
            d.ModStatic = Sum(d.Mods);
        }

        private static int Sum(List<DiceChip> chips)
        {
            int v = 0;
            for (int i = 0; i < chips.Count; i++)
            {
                v += chips[i].Id == DiceBattle.OnceChip ? 0 : chips[i].V;
            }

            return v;
        }

        /// <summary>Russian label of the ground chip.</summary>
        public static string TerrainRu(int terrain) => terrain switch
        {
            BattleSetup.Hills => "Холмы",
            BattleSetup.Mountains => "Горы",
            BattleSetup.Marsh => "Болото",
            BattleSetup.Forest => "Лес",
            _ => "Местность",
        };

        // 19 §5.3: Дух_нач = 6 + commander + nobles + units + home + ruler + abilities − hunger − overdue, 2…12.
        // The world gives the land, the realms and the supply; the rest is the pure MoraleOf below.
        private static void Morale(World world, WarRules rules, BattleSetup s, bool defender)
        {
            DiceSide me = defender ? s.D : s.A;
            CharacterId lead = me.Source.Lead;
            CharacterId realm = lead.IsNone ? CharacterId.None : WarQueries.TopLiege(world, lead);
            CharacterId holder = world.Counties.Contains(s.County) ? WarQueries.CountyHolder(world, s.County) : CharacterId.None;
            bool ownLand = !realm.IsNone && !holder.IsNone && WarQueries.TopLiege(world, holder) == realm;
            bool capital = ownLand && WarQueries.Capital(world, realm) == s.County;
            Fx16 supply = Fx16.FromInt(1);
            for (int i = 0; i < me.Source.Armies.Count; i++)
            {
                if (world.Armies.Contains(me.Source.Armies[i]))
                {
                    Fx16 sp = world.Armies.Get(me.Source.Armies[i]).Supply;
                    if (sp < supply)
                    {
                        supply = sp;
                    }
                }
            }

            MoraleOf(rules.Attacks, s, defender, ownLand, capital, ManyRealms(world, me), supply);
        }

        /// <summary>
        /// The starting Дух of one side by 19 §5.3 from what the world told: whether the county is the side's own land (and its
        /// capital), whether its owners serve several realms, the worst supply of its armies. Fills
        /// <see cref="DiceSide.MoraleParts"/> and sets <see cref="DiceSide.MoraleStart"/> (2…12).
        /// </summary>
        public static void MoraleOf(AttackRules r, BattleSetup s, bool defender, bool ownLand, bool capital, bool manyRealms, Fx16 supply)
        {
            if (r is null || s is null)
            {
                throw new ArgumentNullException(r is null ? nameof(r) : nameof(s));
            }

            DiceSide me = defender ? s.D : s.A;
            List<DiceChip> parts = me.MoraleParts;
            parts.Add(new DiceChip("base", "Основа", r.MoraleBase));
            int m = me.Martial;
            int cmd = m >= 14 ? 2 : m >= 8 ? 1 : 0;
            if (cmd > 0)
            {
                parts.Add(new DiceChip("cmd", "Полководец", cmd));
            }

            int nobles = 0;
            for (int i = 0; i < me.People.Count; i++)
            {
                if (me.People[i].Noble && me.People[i].Prowess >= 8)
                {
                    nobles++;
                }
            }

            if (nobles > 0)
            {
                parts.Add(new DiceChip("nobles", "Знать", Math.Min(2, nobles)));
            }

            long men = 0;
            long sum = 0;
            long overdue = 0;
            bool homeGround = false;
            bool ploughmen = false;
            bool vowUnit = false;
            for (int i = 0; i < me.Units.Count; i++)
            {
                DiceUnit u = me.Units[i];
                men += u.Men;
                if (u.Def != null)
                {
                    sum += (long)u.Men * u.Def.Morale;
                    homeGround |= u.Def.Has("home_ground") && u.Origin == s.County;
                    ploughmen |= u.Def.Has("ploughmen");
                    vowUnit |= u.Def.Has("vow");
                }

                overdue += u.Overdue ? u.Men : 0;
            }

            int units = men <= 0 ? 0 : sum >= 0 ? (int)(((sum * 2) + men) / (men * 2)) : -(int)(((-sum * 2) + men) / (men * 2));
            if (units != 0)
            {
                parts.Add(new DiceChip("units", "Отряды", units));
            }

            if (defender && ownLand)
            {
                parts.Add(new DiceChip("home", "Дом", capital ? 2 : 1));
            }

            if (me.Ruler)
            {
                parts.Add(new DiceChip("ruler", "Правитель на поле", 1));
            }

            // Abilities of 19 §8 (groups do not add up beyond their cap).
            var groups = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < me.People.Count; i++)
            {
                LeaderCardDef? lc = me.People[i].Card;
                if (lc == null || (lc.Type != "morale" && lc.Type != "raven" && lc.Type != "allies"))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(lc.With) && !me.HasKey(lc.With))
                {
                    continue;
                }

                if (lc.Type == "allies" && !manyRealms)
                {
                    continue;
                }

                if (lc.Group == "jarls" && !me.People[i].Noble)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(lc.Group))
                {
                    groups.TryGetValue(lc.Group, out int have);
                    if (have >= lc.Cap)
                    {
                        continue;
                    }

                    // The group never gives more than its cap: 1 already and +2 more under cap 2 gives +1.
                    int v = Math.Min(lc.V, lc.Cap - have);
                    groups[lc.Group] = have + v;
                    parts.Add(new DiceChip("ability", lc.NameRu + ": " + AbilityShort(lc), v));
                    continue;
                }

                parts.Add(new DiceChip("ability", lc.NameRu + ": " + AbilityShort(lc), lc.V));
            }

            if (vowUnit && me.People.Exists(p => p.Noble && p.Clergy))
            {
                groups.TryGetValue("vow", out int have);
                if (have < 1)
                {
                    parts.Add(new DiceChip("vow", "Обет", 1));
                }
            }

            if (homeGround)
            {
                parts.Add(new DiceChip("home_ground", "Своя земля", 1));
            }

            if (ploughmen && ownLand)
            {
                parts.Add(new DiceChip("ploughmen", "Пахари", 1));
            }

            if (supply < Fx16.FromRatio(1, 4))
            {
                parts.Add(new DiceChip("hunger", "Истощение", -2));
            }
            else if (supply < Fx16.FromRatio(1, 2))
            {
                parts.Add(new DiceChip("hunger", "Голод", -1));
            }

            if (men > 0 && overdue * 4 > men)
            {
                parts.Add(new DiceChip("overdue", "Срок вышел", -1));
            }

            me.MoraleStart = Math.Max(r.MoraleMin, Math.Min(r.MoraleMax, Sum(parts)));
        }

        private static string AbilityShort(LeaderCardDef lc)
        {
            int k = lc.AbilityRu.IndexOf(':');
            return k > 0 ? lc.AbilityRu.Substring(0, k) : lc.AbilityRu;
        }

        private static bool ManyRealms(World world, DiceSide me)
        {
            CharacterId first = CharacterId.None;
            for (int i = 0; i < me.Source.Owners.Count; i++)
            {
                CharacterId top = WarQueries.TopLiege(world, me.Source.Owners[i]);
                if (first.IsNone)
                {
                    first = top;
                }
                else if (top != first)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Fills the header and the side snapshots of <paramref name="record"/> from the setup (for the log and the views).</summary>
        public static void Header(World world, BattleSetup s, DiceRecord record, GameDate start)
        {
            if (world is null || s is null || record is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : s is null ? nameof(s) : nameof(record));
            }

            record.BattleId = s.BattleId;
            record.War = s.War;
            record.County = s.County;
            record.Start = start;
            record.Skirmish = s.Skirmish;
            record.Great = s.Great?.Id ?? string.Empty;
            record.GreatRu = s.Great?.NameRu ?? string.Empty;
            record.Terrain = s.Terrain;
            record.River = s.A.River;
            record.Fort = s.Fort;
            Snapshot(world, s.A, record.A);
            Snapshot(world, s.D, record.D);
        }

        private static void Snapshot(World world, DiceSide me, DiceSideRecord r)
        {
            r.Lead = me.Source.Lead;
            r.Commander = me.Commander?.Id ?? CharacterId.None;
            r.Martial = me.Martial;
            r.Men = me.Men;
            r.Armies.Clear();
            r.Armies.AddRange(me.Source.Armies);
            r.Units.Clear();
            for (int i = 0; i < me.Units.Count; i++)
            {
                DiceUnit u = me.Units[i];
                r.Units.Add(new DiceUnitRecord
                {
                    Id = u.Id,
                    Kind = u.Def != null ? u.Kind : -1,
                    Class = u.Class,
                    Origin = u.Origin,
                    Leader = u.Leader,
                    Owner = world.Armies.Contains(u.Army) ? world.Armies.Get(u.Army).Owner : CharacterId.None,
                    Before = u.Men,
                });
            }

            r.Nobles.Clear();
            for (int i = 0; i < me.People.Count; i++)
            {
                if (!me.People[i].Commander)
                {
                    r.Nobles.Add(me.People[i].Id);
                }
            }

            r.MoraleStart = me.MoraleStart;
            r.MoraleParts.Clear();
            r.MoraleParts.AddRange(me.MoraleParts);
            r.Mods.Clear();
            r.Mods.AddRange(me.Mods);
            r.Raid = me.Raid;
            r.Host = me.Host;
        }

        // 19 §5.11: the place within its window and a historical participant on either side.
        private static GreatBattleDef? Great(World world, WarRules rules, BattleSetup s)
        {
            List<GreatBattleDef> list = rules.Attacks.Great;
            for (int i = 0; i < list.Count; i++)
            {
                GreatBattleDef g = list[i];
                if (s.Year < g.From || s.Year > g.To || Rivers.Resolve(world, g.County) != s.County)
                {
                    continue;
                }

                bool kind = g.When switch
                {
                    "camp" => s.Camp,
                    "forage" => (s.A.Raid && s.A.Scattered) || (s.D.Raid && s.D.Scattered),
                    "open" => !s.Camp && !((s.A.Raid && s.A.Scattered) || (s.D.Raid && s.D.Scattered)),
                    _ => true,
                };
                if (!kind)
                {
                    continue;
                }

                for (int p = 0; p < g.People.Count; p++)
                {
                    if (s.A.HasKey(g.People[p]) || s.D.HasKey(g.People[p]))
                    {
                        return g;
                    }
                }
            }

            return null;
        }
    }
}
