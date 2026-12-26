using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Commands;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Events
{
    /// <summary>What a fired «Весть» is about: county, other party, army (17 §6.2 «триггер → варианты → эффекты»).</summary>
    public struct EventScope
    {
        /// <summary>County.</summary>
        public CountyId County;

        /// <summary>Other party.</summary>
        public CharacterId Other;

        /// <summary>Army.</summary>
        public ArmyId Army;
    }

    /// <summary>
    /// The light events engine of the prototype (17 §6.2, §8 «Вести: ≈ 12 штук + движок триггеров»). On the 1st of every month it
    /// tests the «Вести» of <see cref="World.EventCatalog"/> for the player's character in content order: window, once / cooldown,
    /// the budget of system «Вести» (<see cref="SystemGapMonths"/>), white-listed conditions, then a seeded chance roll
    /// (<see cref="StreamEvents"/>, keyed by the event and the day). A fired «Весть» waits as an <see cref="EventInstance"/> until the
    /// player answers with command 48 or the window closes, when its default option applies. Options apply white-listed effects;
    /// war, siege, levy and danegeld effects run the existing commands (validated, skipped when refused). The engine never runs
    /// for the AI: with no player character it does nothing, so economy-only and AI-only runs are unchanged.
    /// </summary>
    public static class EventEngine
    {
        /// <summary>RNG stream of the monthly chance rolls ("EVNTFIRE").</summary>
        public const ulong StreamEvents = 0x45564E54_46495245UL;

        /// <summary>RNG stream of scope picks ("EVNTPICK").</summary>
        public const ulong StreamPick = 0x45564E54_5049434BUL;

        /// <summary>
        /// [ИГРА] Months between two system «Вести» (05 §3: «1 Весть на 1,2–2 года» with the historical nodes between). Was 9
        /// before the pace review (docs/dev/event-pace.md: «играть не успеваешь»).
        /// </summary>
        public const int SystemGapMonths = 12;

        /// <summary>
        /// [ИГРА] Days between any two non-historical «Вести» of the player — a system one and a court one share this gap
        /// (docs/dev/event-pace.md). Before, the two streams did not see each other and could open windows in the same month.
        /// </summary>
        public const int NonHistoricalGapDays = 150;

        /// <summary>[ИГРА] Days after a historical «Весть» fired when no non-historical one opens (the turning point is heard alone).</summary>
        public const int QuietAfterHistoricalDays = 60;

        /// <summary>
        /// [ИГРА] Days a historical personal episode (<see cref="EventDef.Episode"/>) keeps after any other «Весть» of the player
        /// fired, while its own window allows (docs/dev/event-pace.md). The date stays inside the window the content gives
        /// (<c>from</c>…<c>until</c>): when fewer days than this are left, it opens at once. Historical nodes keep their dates.
        /// </summary>
        public const int HistoricalSpacingDays = 90;

        /// <summary>[ИГРА] An episode whose whole window is shorter than this never waits for <see cref="HistoricalSpacingDays"/>.</summary>
        public const int ShortWindowDays = 150;

        /// <summary>
        /// True when a historical «Весть» <paramref name="d"/> may open now: always for a historical node; for a personal
        /// episode when no «Весть» of the owner waits for an answer and the last one fired <see cref="HistoricalSpacingDays"/>
        /// days ago — or when its window closes sooner than that.
        /// </summary>
        public static bool HistoricalMayOpen(World world, EventDef d, CharacterId owner, GameDate date)
        {
            if (world is null || d is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(d));
            }

            // A short window (the winter of Athelney) has no room to wait in: the spacing would eat most of its chances.
            bool shortWindow = d.From != null && d.Until != null && d.Until.Value - d.From.Value < ShortWindowDays;
            if (!d.Episode || shortWindow || (d.Until != null && d.Until.Value - date < HistoricalSpacingDays))
            {
                return true;
            }

            EventState s = world.Events;
            for (int i = 0; i < s.Active.Count; i++)
            {
                if (s.Active[i].Owner == owner)
                {
                    return false;
                }
            }

            for (int i = s.History.Count - 1; i >= 0; i--)
            {
                EventRecordRow h = s.History[i];
                if (date - h.Fired >= HistoricalSpacingDays + 400)
                {
                    break; // the rows further back are older still (see QuietForNonHistorical)
                }

                if (h.Owner == owner && date - h.Fired < HistoricalSpacingDays)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// True when a non-historical «Весть» (system or court) may open for <paramref name="owner"/> now: none of the owner's
        /// «Вести» is waiting for an answer, no historical one fired in the last <see cref="QuietAfterHistoricalDays"/> days and
        /// the last system and court ones are <see cref="NonHistoricalGapDays"/> days behind. Historical «Вести» keep their dates.
        /// </summary>
        public static bool QuietForNonHistorical(World world, CharacterId owner, GameDate date)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            EventState s = world.Events;
            for (int i = 0; i < s.Active.Count; i++)
            {
                if (s.Active[i].Owner == owner)
                {
                    return false;
                }
            }

            if (s.LastSystemFired.Days > 0 && date - s.LastSystemFired < NonHistoricalGapDays)
            {
                return false;
            }

            if (world.RoleplayEnabled)
            {
                GameDate court = world.Roleplay.Director.LastCourtEvent;
                if (court.Days > 0 && date - court < NonHistoricalGapDays)
                {
                    return false;
                }
            }

            for (int i = s.History.Count - 1; i >= 0; i--)
            {
                EventRecordRow h = s.History[i];
                if (date - h.Fired >= QuietAfterHistoricalDays + 400)
                {
                    break; // history is in the order of answers and a window is days long, so the rows further back are older still
                }

                if (h.Owner == owner && date - h.Fired < QuietAfterHistoricalDays && (world.EventCatalog.Find(h.Def)?.Historical ?? false))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Monthly check: fires due «Вести» for the player's character and applies the timed county modifiers.</summary>
        public static void Monthly(World world, BalanceTables balance, GameDate date)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            ApplyCountyModifiers(world, date);
            CharacterId player = PlayerControl.Current(world);
            if (player.IsNone || world.EventCatalog.Defs.Count == 0)
            {
                return;
            }

            EventState s = world.Events;
            bool systemFired = false;
            IReadOnlyList<EventDef> defs = world.EventCatalog.Defs;
            for (int i = 0; i < defs.Count; i++)
            {
                EventDef d = defs[i];
                if (!d.Historical && (systemFired || (s.LastSystemFired.Days > 0 && LifeRules.AddMonths(s.LastSystemFired, SystemGapMonths) > date)))
                {
                    continue;
                }

                if (d.DefKind == EventDefKind.Court)
                {
                    // Court «Вести» come only from the director of the role-play layer (18 §8.5).
                    continue;
                }

                if (d.Historical ? !HistoricalMayOpen(world, d, player, date) : !QuietForNonHistorical(world, player, date))
                {
                    continue;
                }

                if (!IsDue(world, d, player, date))
                {
                    continue;
                }

                CharacterId[] actors = NoActors;
                if (world.RoleplayEnabled && d.Actors.Count > 0 && !MK.Sim.Roleplay.RpEvents.Bind(world, d, player, null, out actors))
                {
                    continue;
                }

                if (!Conditions(world, balance, d, player, date, actors, out EventScope scope))
                {
                    continue;
                }

                if (d.ChancePct < 100)
                {
                    Rng rng = Rng.For(world.Seed, StreamEvents, d.Key, (ulong)date.Days);
                    if (!rng.ChancePercent(d.ChancePct))
                    {
                        continue;
                    }
                }

                OpenHostCamps(world, balance, d);
                Fire(world, d, player, date, scope, actors);
                if (!d.Historical)
                {
                    s.LastSystemFired = date;
                    systemFired = true;
                }
            }
        }

        /// <summary>Daily step: closes the windows that ended yesterday (default option) and drops ended modifiers and edges.</summary>
        public static void Daily(World world, BalanceTables balance, GameDate date)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            EventState s = world.Events;
            for (int i = 0; i < s.Active.Count;)
            {
                EventInstance inst = s.Active[i];
                EventDef? d = world.EventCatalog.Find(inst.Def);
                if (d == null || !LifeRules.IsLiving(world, inst.Owner))
                {
                    // The owner died (the heir does not inherit a «Весть» of another ruler) or the content changed: close silently.
                    s.Active.RemoveAt(i);
                    s.History.Add(new EventRecordRow { Id = inst.Id, Def = inst.Def, Owner = inst.Owner, Fired = inst.Fired, Resolved = date, Option = 0, Expired = true, Skipped = 0xFF, County = inst.County });
                    if (world.RoleplayEnabled)
                    {
                        MK.Sim.Roleplay.RpEvents.Closed(world, inst.Id);
                    }

                    continue;
                }

                if (inst.Expires < date)
                {
                    Resolve(world, balance, i, DefaultOpen(world, d, inst.Owner), true);
                    continue;
                }

                i++;
            }

            if (s.CountyModifiers.Count > 0)
            {
                s.CountyModifiers.RemoveAll(m => m.Until < date);
            }

            if (s.Edges.Count > 0)
            {
                s.Edges.RemoveAll(e => e.Until < date);
            }
        }

        /// <summary>The default option, or the first option open to the owner when the default is closed (<c>only_trait</c>).</summary>
        public static int DefaultOpen(World world, EventDef d, CharacterId owner)
        {
            if (world is null || d is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(d));
            }

            if (MK.Sim.Roleplay.ActCost.IsOpen(world, owner, d.Options[d.DefaultOption]))
            {
                return d.DefaultOption;
            }

            for (int i = 0; i < d.Options.Count; i++)
            {
                if (MK.Sim.Roleplay.ActCost.IsOpen(world, owner, d.Options[i]))
                {
                    return i;
                }
            }

            return d.DefaultOption;
        }

        /// <summary>True when the window, once and cooldown rules let <paramref name="d"/> fire now (conditions not tested).</summary>
        public static bool IsDue(World world, EventDef d, CharacterId player, GameDate date)
        {
            if (world is null || d is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(d));
            }

            if ((d.From != null && date < d.From.Value) || (d.Until != null && date > d.Until.Value))
            {
                return false;
            }

            EventState s = world.Events;
            for (int i = 0; i < s.Active.Count; i++)
            {
                if (s.Active[i].Def == d.Key)
                {
                    return false;
                }
            }

            for (int i = s.History.Count - 1; i >= 0; i--)
            {
                EventRecordRow h = s.History[i];
                if (h.Def != d.Key)
                {
                    continue;
                }

                if (d.Once || d.CooldownYears <= 0 || h.Fired.AddYears(d.CooldownYears) > date)
                {
                    return false;
                }

                break;
            }

            return true;
        }

        /// <summary>Opens an instance of <paramref name="d"/> for <paramref name="owner"/> (also used by tests and the host's debug).</summary>
        public static int Fire(World world, EventDef d, CharacterId owner, GameDate date, EventScope scope) => Fire(world, d, owner, date, scope, NoActors);

        /// <summary>Opens an instance with bound actors a…e (18 §14.5; kept in the role-play state when it is on).</summary>
        public static int Fire(World world, EventDef d, CharacterId owner, GameDate date, EventScope scope, CharacterId[] actors)
        {
            if (world is null || d is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(d));
            }

            EventState s = world.Events;
            int id = s.NextId++;
            s.Active.Add(new EventInstance
            {
                Id = id,
                Def = d.Key,
                Owner = owner,
                Fired = date,
                Expires = date.AddDays(Math.Max(1, d.ExpiresDays)),
                County = scope.County,
                Other = scope.Other,
                Army = scope.Army,
            });
            if (world.RoleplayEnabled && (d.Actors.Count > 0 || d.Chain != 0))
            {
                MK.Sim.Roleplay.RpEvents.Bound(world, id, d, actors ?? NoActors);
            }

            return id;
        }

        /// <summary>
        /// Applies option <paramref name="option"/> of the open instance at <paramref name="index"/> and moves it to the history. Effects
        /// that cannot apply now (target dead, war refused) are skipped and marked in <see cref="EventRecordRow.Skipped"/>.
        /// </summary>
        public static void Resolve(World world, BalanceTables balance, int index, int option, bool expired)
        {
            if (world is null || balance is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(balance));
            }

            EventState s = world.Events;
            EventInstance inst = s.Active[index];
            s.Active.RemoveAt(index);
            EventDef d = world.EventCatalog.Find(inst.Def) ?? throw new InvalidOperationException("unknown event " + inst.Def.ToString(System.Globalization.CultureInfo.InvariantCulture));
            EventOptionDef o = d.Options[option];
            CharacterId[] actors = NoActors;
            if (world.RoleplayEnabled)
            {
                actors = MK.Sim.Roleplay.RpEvents.ActorsOf(world, inst.Id);
                if (LifeRules.IsLiving(world, inst.Owner))
                {
                    MK.Sim.Roleplay.RpEvents.BeforeEffects(world, d, option, inst.Owner);
                }
            }

            byte skipped = 0;
            for (int i = 0; i < o.Effects.Count; i++)
            {
                if (!ApplyEffect(world, balance, d, option, i, inst, actors, o.Effects[i]) && i < 8)
                {
                    skipped |= (byte)(1 << i);
                }
            }

            if (world.RoleplayEnabled)
            {
                MK.Sim.Roleplay.RpEvents.Closed(world, inst.Id);
            }

            s.History.Add(new EventRecordRow
            {
                Id = inst.Id,
                Def = inst.Def,
                Owner = inst.Owner,
                Fired = inst.Fired,
                Resolved = world.Date,
                Option = (byte)option,
                Expired = expired,
                Skipped = skipped,
                County = inst.County,
            });
        }

        // ------------------------------------------------------------------ conditions

        /// <summary>
        /// Tests all conditions of <paramref name="d"/> for <paramref name="player"/>; the scope is filled by the conditions that pick
        /// something (coast, siege, levy, raid, threat, thriving county).
        /// </summary>
        public static bool Conditions(World world, BalanceTables balance, EventDef d, CharacterId player, GameDate date, out EventScope scope)
            => Conditions(world, balance, d, player, date, NoActors, out scope);

        /// <summary>Tests all conditions with bound actors (role-play conditions read them).</summary>
        public static bool Conditions(World world, BalanceTables balance, EventDef d, CharacterId player, GameDate date, CharacterId[] actors, out EventScope scope)
        {
            if (world is null || d is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(d));
            }

            scope = default;
            foreach (EventTermDef c in d.Conditions)
            {
                if (!Condition(world, balance, d, c, player, date, actors, ref scope))
                {
                    return false;
                }
            }

            return true;
        }

        private static readonly CharacterId[] NoActors = new CharacterId[5];

        private static bool Condition(World world, BalanceTables balance, EventDef d, EventTermDef c, CharacterId player, GameDate date, CharacterId[] actors, ref EventScope scope)
        {
            ref CharacterRow p = ref world.Characters.Get(player);
            switch (c.Kind)
            {
                case "player_holds":
                    return world.Titles.Contains(c.Title) && world.Titles.Get(c.Title).Holder == player;
                case "alive":
                    return !ByKey(world, c.Character).IsNone;
                case "unmarried":
                {
                    CharacterId x = ByKey(world, c.Character);
                    return !x.IsNone && !LifeRules.IsLiving(world, world.Characters.Get(x).PrimarySpouse);
                }

                case "adult":
                {
                    CharacterId x = ByKey(world, c.Character);
                    return !x.IsNone && LifeRules.Age(world.Characters.Get(x), date) >= MarriageRules.AdultAge;
                }

                case "in_player_house":
                {
                    CharacterId x = ByKey(world, c.Character);
                    return !x.IsNone && !p.House.IsNone && world.Characters.Get(x).House == p.House;
                }

                case "at_war":
                {
                    CharacterId x = c.Character == 0 ? player : ByKey(world, c.Character);
                    if (x.IsNone || !world.Wars.IsAtWar(x))
                    {
                        return false;
                    }

                    if (x != player && scope.Other.IsNone)
                    {
                        scope.Other = x;
                    }

                    return true;
                }

                case "at_peace":
                    // Court «Вести» (rp layer) read peace as «no war at the gates»: the standing Great-host war of the merged
                    // map would otherwise close every peaceful court scene for decades (rp/integ). Other «Вести» keep any war.
                    return d.DefKind == EventDefKind.Court
                        ? !MK.Sim.Roleplay.CourtEventDirector.WarAtTheGates(world, player)
                        : !world.Wars.IsAtWar(player);
                case "host_camp":
                    // The Great Army stands in the named county, or can come there today (OpenHostCamps brings it when the «Весть» opens).
                    return balance.War != null && WarExt.Of(world, balance, balance.War).HostCamps(world, ByKey(world, c.Character), c.County);
                case "heathen_threat":
                    return HeathenThreat(world, player, ref scope);
                case "coastal_county":
                    return PickCounty(world, player, date, d.Key, cty => world.EventCatalog.IsCoastal(cty), ref scope);
                case "levy_in_field":
                    return LevyInField(world, player, date, c.A, ref scope);
                case "besieging":
                    return Besieging(world, player, c.A, ref scope);
                case "raid_on_realm":
                    return RaidOnRealm(world, player, ref scope);
                case "treasury_at_least":
                    return world.Rulers.Contains(player) && world.Rulers.Get(player).Gold >= Fx.FromInt(c.A);
                case "ruler_frail":
                    return p.Health <= Fx16.FromInt(c.A) || LifeRules.Age(p, date) >= c.B;
                case "building":
                    return IsBuilding(world, player);
                case "thriving_county":
                    return Thriving(world, player, c.A, ref scope);
                default:
                    // Role-play words (18 §18.4.2) when the layer is on; an unknown word never passes.
                    return world.RoleplayEnabled && (MK.Sim.Roleplay.RpEvents.Condition(world, c, player, actors) ?? false);
            }
        }

        /// <summary>Living character with content key <paramref name="key"/> (none when absent or dead).</summary>
        public static CharacterId ByKey(World world, ulong key)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (key == 0)
            {
                return CharacterId.None;
            }

            foreach (CharacterId id in world.Characters)
            {
                ref CharacterRow c = ref world.Characters.Get(id);
                if (c.ContentKey == key && c.IsAlive)
                {
                    return id;
                }
            }

            return CharacterId.None;
        }

        /// <summary>True when <paramref name="other"/> and <paramref name="player"/> are of different faith families (heathens to each other).</summary>
        public static bool IsHeathen(World world, CharacterId player, CharacterId other)
        {
            string? a = WarQueries.FaithFamily(world.Characters.Get(player).Faith);
            string? b = WarQueries.FaithFamily(world.Characters.Get(other).Faith);
            return a != null && b != null && a != b;
        }

        // A war of the player against a leader of another faith family, else a raid of one on the player's realm.
        private static bool HeathenThreat(World world, CharacterId player, ref EventScope scope)
        {
            foreach (WarId w in world.Wars.Wars)
            {
                WarSide side = world.Wars.DirectSide(w, player);
                if (side == WarSide.None)
                {
                    continue;
                }

                WarRow row = world.Wars.Wars.Get(w);
                CharacterId enemy = side == WarSide.Attacker ? row.Defender : row.Attacker;
                if (WarQueries.IsLiving(world, enemy) && IsHeathen(world, player, enemy))
                {
                    scope.Other = enemy;
                    return true;
                }
            }

            EventScope raid = scope;
            if (RaidOnRealm(world, player, ref raid) && IsHeathen(world, player, raid.Other))
            {
                scope = raid;
                return true;
            }

            return false;
        }

        private static bool RaidOnRealm(World world, CharacterId player, ref EventScope scope)
        {
            List<War.RaidRow> raids = world.Wars.Ext.Raids;
            for (int i = 0; i < raids.Count; i++)
            {
                War.RaidRow r = raids[i];
                if (!world.Counties.Contains(r.Target) || !WarQueries.IsLiving(world, r.Raider))
                {
                    continue;
                }

                CharacterId holder = WarQueries.CountyHolder(world, r.Target);
                if (!holder.IsNone && WarQueries.TopLiege(world, holder) == player)
                {
                    scope.Other = r.Raider;
                    scope.County = r.Target;
                    scope.Army = r.Army;
                    return true;
                }
            }

            return false;
        }

        private static bool LevyInField(World world, CharacterId player, GameDate date, int days, ref EventScope scope)
        {
            foreach (ArmyId a in world.Armies)
            {
                ref ArmyRow r = ref world.Armies.Get(a);
                if (r.Owner != player || r.LevyMen <= 0)
                {
                    continue;
                }

                GameDate since = r.ReadyOn.Days > 0 ? r.ReadyOn : r.ArrivedOn;
                if (since.Days > 0 && date - since >= days)
                {
                    scope.Army = a;
                    scope.County = r.Location;
                    return true;
                }
            }

            return false;
        }

        private static bool Besieging(World world, CharacterId player, int pct, ref EventScope scope)
        {
            Fx min = Fx.FromRatio(pct, 100);
            foreach (CountyId c in world.Counties)
            {
                CountyWarRow r = world.Wars.PeekCounty(c.Index);
                if (r.Besieger == player && r.SiegeProgress >= min && !r.ForkResolved)
                {
                    scope.County = c;
                    scope.Other = WarQueries.CountyHolder(world, c);
                    return true;
                }
            }

            return false;
        }

        private static bool Thriving(World world, CharacterId player, int min, ref EventScope scope)
        {
            CountyId best = CountyId.None;
            int bestDev = -1;
            foreach (CountyId c in world.Counties)
            {
                ref CountyRow r = ref world.Counties.Get(c);
                if (WarQueries.CountyHolder(world, c) == player && r.Development >= min && r.Development > bestDev)
                {
                    best = c;
                    bestDev = r.Development;
                }
            }

            scope.County = best;
            return !best.IsNone;
        }

        // A county of the player's realm passing the filter, picked by the seeded stream (keyed by the event and the day).
        private static bool PickCounty(World world, CharacterId player, GameDate date, ulong key, Func<CountyId, bool> filter, ref EventScope scope)
        {
            var list = new List<CountyId>();
            foreach (CountyId c in world.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(world, c);
                if (!h.IsNone && WarQueries.TopLiege(world, h) == player && filter(c))
                {
                    list.Add(c);
                }
            }

            if (list.Count == 0)
            {
                return false;
            }

            Rng rng = Rng.For(world.Seed, StreamPick, key, (ulong)date.Days);
            scope.County = list[rng.NextInt(list.Count)];
            return true;
        }

        /// <summary>
        /// True when the player has building under way: a construction project of the «Работы» (play/sim-build) paid by the
        /// player or a Great work in progress.
        /// </summary>
        public static bool IsBuilding(World world, CharacterId player)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Rulers.Contains(player))
            {
                if (MK.Sim.Works.Construction.ActiveProjects(world, player) > 0)
                {
                    return true;
                }
            }

            for (int i = 0; i < world.GreatWorks.Count; i++)
            {
                ref MK.Sim.Economy.GreatWorkRow g = ref world.GreatWorks[i];
                if (g.Active && world.Counties.Contains(g.County) && WarQueries.CountyHolder(world, g.County) == player)
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ effects

        /// <summary>The county a term names for an instance (none when it cannot be resolved).</summary>
        public static CountyId CountyOf(World world, EventTermDef t, in EventInstance inst)
        {
            if (world is null || t is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(t));
            }

            switch (t.CountyRef)
            {
                case CountyRefKind.Capital:
                    return WarQueries.Capital(world, inst.Owner);
                case CountyRefKind.Scope:
                    return inst.County;
                case CountyRefKind.Fixed:
                    return t.County;
                default:
                    return CountyId.None;
            }
        }

        private static bool ApplyEffect(World world, BalanceTables balance, EventDef d, int option, int term, in EventInstance inst, CharacterId[] actors, EventTermDef t)
        {
            CharacterId owner = inst.Owner;
            if (!LifeRules.IsLiving(world, owner))
            {
                return false;
            }

            switch (t.Kind)
            {
                case "gold":
                    world.EnsureRuler(owner).Gold += Fx.FromInt(t.A);
                    return true;
                case "prestige":
                    world.EnsureRuler(owner).Prestige += Fx.FromInt(t.A);
                    return true;
                case "piety":
                    world.EnsureRuler(owner).Piety += Fx.FromInt(t.A);
                    return true;
                case "opinion":
                {
                    CharacterId of = t.Character != 0 ? ByKey(world, t.Character) : inst.Other;
                    if (t.Character == 0 && world.RoleplayEnabled && t.Str("of") != null)
                    {
                        of = MK.Sim.Roleplay.RpEvents.Resolve(world, t.Ref("of"), owner, actors);
                    }

                    if (of.IsNone || of == owner || !LifeRules.IsLiving(world, of))
                    {
                        return false;
                    }

                    world.Wars.Ext.Opinions.Add(new OpinionMod(of, owner, t.A, world.Date.AddYears(Math.Max(1, t.B))));
                    return true;
                }

                case "county_modifier":
                {
                    CountyId c = CountyOf(world, t, inst);
                    if (!world.Counties.Contains(c))
                    {
                        return false;
                    }

                    world.Events.CountyModifiers.Add(new CountyModifier
                    {
                        County = c,
                        Kind = t.Choice == "control" ? CountyModifierKind.Control : CountyModifierKind.Development,
                        Amount = t.A,
                        Until = LifeRules.AddMonths(world.Date, Math.Max(1, t.B)),
                        Source = d.Key,
                    });
                    return true;
                }

                case "garrison":
                {
                    CountyId c = CountyOf(world, t, inst);
                    if (!world.Counties.Contains(c))
                    {
                        return false;
                    }

                    ref CountyRow r = ref world.Counties.Get(c);
                    r.Garrison = Math.Max(0, r.Garrison + t.A);
                    return true;
                }

                case "health":
                {
                    ref CharacterRow c = ref world.Characters.Get(owner);
                    Fx16 h = c.Health + Fx16.FromInt(t.A);
                    c.Health = h < Fx16.Zero ? Fx16.Zero : h > Fx16.FromInt(10) ? Fx16.FromInt(10) : h;
                    return true;
                }

                case "marry":
                {
                    CharacterId a = ByKey(world, t.Character);
                    CharacterId b = ByKey(world, t.Character2);
                    if (a.IsNone || b.IsNone || MarriageRules.CheckCouple(world, a, b) != null)
                    {
                        return false;
                    }

                    MarriageRules.Wed(world, balance, owner, a, b);
                    return true;
                }

                case "join_war":
                    return JoinWar(world, balance, owner, ByKey(world, t.Character));
                case "start_war":
                {
                    if (balance.War == null)
                    {
                        return false;
                    }

                    TitleId target = t.Title;
                    if (target.IsNone && LifeRules.IsLiving(world, inst.Other))
                    {
                        target = world.Characters.Get(inst.Other).PrimaryTitle;
                    }

                    if (target.IsNone)
                    {
                        return false;
                    }

                    return Run(world, balance, new DeclareWarCommand(owner, Cb(t.Choice), target));
                }

                case "peace":
                {
                    if (balance.War == null || !LifeRules.IsLiving(world, inst.Other))
                    {
                        return false;
                    }

                    WarId war = WarQueries.EnemyWar(world, owner, inst.Other);
                    return !war.IsNone && Run(world, balance, new OfferPeaceCommand(owner, war, t.Choice == "concede" ? PeaceKind.Concede : PeaceKind.White));
                }

                case "command":
                    return Command(world, balance, owner, inst, t.Choice);
                case "battle_edge":
                    world.Events.Edges.Add(new BattleEdgeRow { Owner = owner, Amount = t.A, Until = world.Date.AddDays(Math.Max(1, t.B)) });
                    return true;
                default:
                    return world.RoleplayEnabled && (MK.Sim.Roleplay.RpEvents.Effect(world, d, option, term, owner, actors, t) ?? false);
            }
        }

        private static bool Command(World world, BalanceTables balance, CharacterId owner, in EventInstance inst, string which)
        {
            if (balance.War == null)
            {
                return false;
            }

            switch (which)
            {
                case "raise_army":
                    return Run(world, balance, new RaiseArmyCommand(owner));
                case "disband_army":
                    return world.Armies.Contains(inst.Army) && Run(world, balance, new DisbandArmyCommand(owner, inst.Army));
                case "siege_assault":
                    return Run(world, balance, new SiegeDecisionCommand(owner, inst.County, SiegeChoice.Assault));
                case "siege_wait":
                    return Run(world, balance, new SiegeDecisionCommand(owner, inst.County, SiegeChoice.Wait));
                case "siege_bribe":
                    return Run(world, balance, new SiegeDecisionCommand(owner, inst.County, SiegeChoice.Bribe));
                case "pay_danegeld":
                    return LifeRules.IsLiving(world, inst.Other) && Run(world, balance, new PayDanegeldCommand(owner, inst.Other));
                default:
                    return false;
            }
        }

        // An existing command run inside the command phase of the «Весть» (validated first; not journaled separately: the
        // journal holds command 48, which replays it).
        private static bool Run(World world, BalanceTables balance, Command c)
        {
            if (c.Validate(world, balance) != null)
            {
                return false;
            }

            c.Apply(world, balance);
            return true;
        }

        private static CasusBelli Cb(string s)
        {
            switch (s)
            {
                case "de_jure": return CasusBelli.DeJure;
                case "subjugation": return CasusBelli.Subjugation;
                case "retaliation": return CasusBelli.Retaliation;
                default: return CasusBelli.HolyWar;
            }
        }

        /// <summary>
        /// The war a «Призыв» of <paramref name="ally"/> brings <paramref name="owner"/> into (17 §6.2 №3): a war the ally leads, when the
        /// owner is not in it already and has no truce with the other leader; the war with the Great Army first, else the first by war
        /// handle. None when there is nothing to join. Pure read: the badge of the option and the effect ask the same.
        /// </summary>
        public static WarId JoinableWar(World world, CharacterId owner, CharacterId ally)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            WarId first = WarId.None;
            if (ally.IsNone || ally == owner)
            {
                return first;
            }

            WarId host = WarExt.HostWarOn(world, ally);
            foreach (WarId w in world.Wars.Wars)
            {
                WarRow row = world.Wars.Wars.Get(w);
                WarSide side = row.Attacker == ally ? WarSide.Attacker : row.Defender == ally ? WarSide.Defender : WarSide.None;
                if (side == WarSide.None || world.Wars.DirectSide(w, owner) != WarSide.None)
                {
                    continue;
                }

                CharacterId enemy = side == WarSide.Attacker ? row.Defender : row.Attacker;
                if (enemy == owner || world.Wars.HasTruce(owner, enemy, world.Date))
                {
                    continue;
                }

                if (w == host)
                {
                    return w;
                }

                first = first.IsNone ? w : first;
            }

            return first;
        }

        // The owner joins the side of the ally in the war of JoinableWar.
        internal static bool JoinWar(World world, BalanceTables balance, CharacterId owner, CharacterId ally)
        {
            WarId w = balance.War == null ? WarId.None : JoinableWar(world, owner, ally);
            if (w.IsNone)
            {
                return false;
            }

            WarSide side = world.Wars.Wars.Get(w).Attacker == ally ? WarSide.Attacker : WarSide.Defender;
            world.Wars.Participants.Add(new WarParticipant(w, owner, side));
            int str = Mobilization.FullStrength(world, balance, balance.War!, owner);
            ref WarRow wr = ref world.Wars.Wars.Get(w);
            if (side == WarSide.Attacker)
            {
                wr.AttackerStrength += str;
            }
            else
            {
                wr.DefenderStrength += str;
            }

            return true;
        }

        // The day a «Весть» about a camp of the Great Army opens, the army is there (condition «host_camp»).
        private static void OpenHostCamps(World world, BalanceTables balance, EventDef d)
        {
            foreach (EventTermDef c in d.Conditions)
            {
                if (c.Kind == "host_camp" && balance.War != null)
                {
                    WarExt.Of(world, balance, balance.War).OpenHostCamp(world, ByKey(world, c.Character), c.County);
                }
            }
        }

        // Timed county modifiers act on the 1st of the month (Контроль in points, Обжитость in tenths of a point).
        private static void ApplyCountyModifiers(World world, GameDate date)
        {
            List<CountyModifier> mods = world.Events.CountyModifiers;
            for (int i = 0; i < mods.Count; i++)
            {
                CountyModifier m = mods[i];
                if (m.Until < date || !world.Counties.Contains(m.County))
                {
                    continue;
                }

                ref CountyRow c = ref world.Counties.Get(m.County);
                if (m.Kind == CountyModifierKind.Control)
                {
                    c.Control = (byte)Math.Max(0, Math.Min(100, c.Control + m.Amount));
                    continue;
                }

                Fx progress = c.DevelopmentProgress + Fx.FromRatio(m.Amount, 10);
                int whole = progress.FloorToInt();
                int dev = Math.Max(0, Math.Min(100, c.Development + whole));
                c.Development = (byte)dev;
                c.DevelopmentProgress = progress - Fx.FromInt(whole);
                if (dev >= 100 || dev <= 0)
                {
                    c.DevelopmentProgress = Fx.Zero;
                }
            }
        }
    }

    /// <summary>The engine in the tick: monthly checks (1st of the month) and the daily expiry step (late in the day).</summary>
    public sealed class EventsSystem : IMonthlySystem, IDailySystem
    {
        /// <inheritdoc/>
        public string Name => "events";

        /// <inheritdoc/>
        public void RunMonthly(World world, in TickContext ctx) => EventEngine.Monthly(world, ctx.Balance, ctx.Date);

        /// <inheritdoc/>
        public void RunDaily(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Events.Active.Count > 0 || world.Events.CountyModifiers.Count > 0 || world.Events.Edges.Count > 0)
            {
                EventEngine.Daily(world, ctx.Balance, ctx.Date);
            }
        }
    }
}
