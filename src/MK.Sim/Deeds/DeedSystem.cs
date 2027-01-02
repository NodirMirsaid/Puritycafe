using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Sim.Deeds
{
    /// <summary>
    /// Progress of a deed as shown to the player: <see cref="Have"/> of <see cref="Need"/>.
    /// </summary>
    public readonly struct DeedProgress
    {
        /// <summary>Creates a value.</summary>
        public DeedProgress(int have, int need)
        {
            Have = have;
            Need = need;
        }

        /// <summary>How much there is.</summary>
        public int Have { get; }

        /// <summary>How much is needed.</summary>
        public int Need { get; }

        /// <summary>True when there is enough.</summary>
        public bool Met => Have >= Need;
    }

    /// <summary>
    /// «Главы» and «Дела» (21 «Завязка»): goals of the player's line checked from the world. Pure reads plus the daily step that
    /// marks deeds done and switches chapters; rewards are given only by <see cref="MK.Sim.Commands.ClaimDeedCommand"/>, a command
    /// of the player. The AI has no deeds. Nothing here touches the world outside <see cref="World.Deeds"/>, so a game nobody
    /// claims in runs exactly as a game without deeds.
    /// </summary>
    public sealed class DeedSystem : IDailySystem
    {
        /// <inheritdoc/>
        public string Name => "deeds";

        /// <summary>
        /// Switches the deeds on for the game of the current player character: opens the first chapter and the evergreen pool on
        /// the present day. Does nothing without a catalogue, without a player or when already on.
        /// </summary>
        public static void Enable(World world)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            DeedCatalog cat = world.DeedCatalog;
            DeedState s = world.Deeds;
            CharacterId player = PlayerControl.Current(world);
            if (s.Enabled || cat.IsEmpty || player.IsNone)
            {
                return;
            }

            s.Enabled = true;
            s.Resize(cat.Deeds.Count);
            s.BattleCursor = world.Wars.Log.Battles.Count;
            s.EventCursor = world.Wars.Log.Events.Count;
            s.Chapter = -1;
            OpenNext(world, player);
            for (int i = cat.EvergreenFirst; i < cat.Deeds.Count; i++)
            {
                Arm(world, player, cat.Deeds[i]);
            }
        }

        /// <inheritdoc/>
        public void RunDaily(World world, in TickContext ctx)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            DeedState s = world.Deeds;
            if (!s.Enabled)
            {
                return;
            }

            CharacterId player = PlayerControl.Current(world);
            if (player.IsNone)
            {
                return; // «Конец рода»: nobody is left to do deeds
            }

            DeedCatalog cat = world.DeedCatalog;
            Count(world, player);
            if (s.Chapter < cat.Chapters.Count)
            {
                ChapterDef ch = cat.Chapters[s.Chapter];
                bool allClaimed = true;
                for (int i = ch.FirstDeed; i < ch.FirstDeed + ch.DeedCount; i++)
                {
                    Check(world, player, cat.Deeds[i], ch);
                    allClaimed &= s.Row(i).IsClaimed;
                }

                if (allClaimed || world.Date > ch.Until)
                {
                    for (int i = ch.FirstDeed; i < ch.FirstDeed + ch.DeedCount; i++)
                    {
                        if (!s.Row(i).IsDone)
                        {
                            s.Row(i).Flags |= DeedFlags.Missed;
                        }
                    }

                    s.Log.Add(new DeedNote(world.Date, DeedNoteKind.ChapterEnded, ch.Index, allClaimed ? 1 : 0));
                    OpenNext(world, player);
                }
            }

            for (int i = cat.EvergreenFirst; i < cat.Deeds.Count; i++)
            {
                Check(world, player, cat.Deeds[i], null);
            }
        }

        /// <summary>
        /// Progress of a deed for the current player character: what there is against what is needed. A deed already done shows
        /// its need as met; a relative deed counts from its opening value.
        /// </summary>
        public static DeedProgress Progress(World world, DeedDef deed)
        {
            if (world is null || deed is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(deed));
            }

            DeedState s = world.Deeds;
            CharacterId player = PlayerControl.Current(world);
            if (!s.Enabled || deed.Index >= s.Count || player.IsNone)
            {
                return new DeedProgress(0, Math.Max(1, deed.Need));
            }

            DeedRow row = s.Row(deed.Index);
            int raw = Raw(world, player, deed);
            if (deed.Condition == DeedCondition.KeepRealm)
            {
                return new DeedProgress(raw, Math.Max(1, row.Base));
            }

            int have = deed.Relative ? Math.Max(0, raw - row.Base) : Math.Max(0, raw);
            if (row.IsDone)
            {
                have = Math.Max(have, deed.Need);
            }

            return new DeedProgress(have, deed.Need);
        }

        /// <summary>Why the deed cannot be claimed now (English, for logs); null when it can.</summary>
        public static string? CheckClaim(World world, CharacterId author, string deedId)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Deeds.Enabled)
            {
                return "deeds are off";
            }

            if (!PlayerControl.IsPlayer(world, author))
            {
                return "only the player claims a deed";
            }

            DeedDef? d = world.DeedCatalog.Find(deedId);
            if (d == null || d.Index >= world.Deeds.Count)
            {
                return "unknown deed";
            }

            DeedRow row = world.Deeds.Row(d.Index);
            if (row.IsClaimed)
            {
                return "deed is already claimed";
            }

            return row.IsDone ? null : "deed is not done";
        }

        /// <summary>
        /// Gives the reward of a done deed to the player's ruler. A chapter deed is claimed once; a deed of the evergreen pool
        /// opens again, counted from the present value.
        /// </summary>
        public static void Claim(World world, CharacterId author, string deedId)
        {
            if (CheckClaim(world, author, deedId) != null)
            {
                return;
            }

            DeedDef d = world.DeedCatalog.Find(deedId)!;
            ref RulerRow r = ref world.EnsureRuler(author);
            r.Prestige += Fx.FromInt(d.Prestige);
            r.Piety += Fx.FromInt(d.Piety);
            r.Gold += Fx.FromInt(d.Gold);
            ref DeedRow row = ref world.Deeds.Row(d.Index);
            world.Deeds.Log.Add(new DeedNote(world.Date, DeedNoteKind.DeedClaimed, d.Index, row.Round));
            if (d.Evergreen)
            {
                row.Round++;
                row.Flags = DeedFlags.None;
                row.DoneOn = 0;
                row.Base = Raw(world, author, d);
            }
            else
            {
                row.Flags |= DeedFlags.Claimed;
            }
        }

        private static void OpenNext(World world, CharacterId player)
        {
            DeedState s = world.Deeds;
            DeedCatalog cat = world.DeedCatalog;
            s.Chapter++;
            s.ChapterOpened = world.Date;
            if (s.Chapter >= cat.Chapters.Count)
            {
                s.Chapter = cat.Chapters.Count;
                return;
            }

            ChapterDef ch = cat.Chapters[s.Chapter];
            for (int i = ch.FirstDeed; i < ch.FirstDeed + ch.DeedCount; i++)
            {
                Arm(world, player, cat.Deeds[i]);
            }

            s.Log.Add(new DeedNote(world.Date, DeedNoteKind.ChapterOpened, ch.Index, 0));
        }

        private static void Arm(World world, CharacterId player, DeedDef d)
        {
            ref DeedRow row = ref world.Deeds.Row(d.Index);
            row.Flags = DeedFlags.None;
            row.DoneOn = 0;
            row.Base = d.Relative || d.Condition == DeedCondition.KeepRealm ? Raw(world, player, d) : 0;
        }

        private static void Check(World world, CharacterId player, DeedDef d, ChapterDef? chapter)
        {
            ref DeedRow row = ref world.Deeds.Row(d.Index);
            if (row.IsDone || row.IsMissed)
            {
                return;
            }

            int raw = Raw(world, player, d);
            bool met;
            if (d.Condition == DeedCondition.KeepRealm)
            {
                // «Щит»: held to the last day of the chapter with no fewer counties than at its opening
                met = chapter != null && world.Date >= chapter.Until && raw >= row.Base;
            }
            else if (d.Relative)
            {
                if (raw < row.Base)
                {
                    row.Base = raw; // what was lost (a death, a spent treasury) is not owed twice: the count starts from the new low
                }

                met = raw - row.Base >= d.Need;
            }
            else
            {
                met = raw >= d.Need;
            }

            if (met)
            {
                row.Flags |= DeedFlags.Done;
                row.DoneOn = world.Date.Days;
                world.Deeds.Log.Add(new DeedNote(world.Date, DeedNoteKind.DeedDone, d.Index, 0));
            }
        }

        // The battles and the peaces of the war log since the last day, for the realm of the player's line.
        private static void Count(World world, CharacterId player)
        {
            DeedState s = world.Deeds;
            WarRules? rules = world.Tables?.War;
            WarExt? ext = rules != null ? WarExt.Of(world, world.Tables, rules) : null;
            IReadOnlyList<BattleReport> battles = world.Wars.Log.Battles;
            for (; s.BattleCursor < battles.Count; s.BattleCursor++)
            {
                BattleReport b = battles[s.BattleCursor];
                bool mineA = WarQueries.InRealmOf(world, b.AttackerLead, player);
                bool mineD = WarQueries.InRealmOf(world, b.DefenderLead, player);
                if (mineA == mineD || (mineA != b.AttackerWon))
                {
                    continue;
                }

                s.BattlesWon++;
                if (ext != null && ext.IsOfHost(world, mineA ? b.DefenderLead : b.AttackerLead))
                {
                    s.HostBattlesWon++;
                }
            }

            IReadOnlyList<WarEvent> events = world.Wars.Log.Events;
            for (; s.EventCursor < events.Count; s.EventCursor++)
            {
                WarEvent e = events[s.EventCursor];
                if (e.Kind != WarEventKind.Peace)
                {
                    continue;
                }

                bool mineA = WarQueries.InRealmOf(world, e.A, player);
                bool mineB = WarQueries.InRealmOf(world, e.B, player);
                if (mineA == mineB)
                {
                    continue;
                }

                var outcome = (WarOutcome)e.Value.FloorToInt();
                bool won = (mineA && outcome == WarOutcome.AttackerWon) || (mineB && outcome == WarOutcome.DefenderWon);
                bool lost = (mineA && outcome == WarOutcome.DefenderWon) || (mineB && outcome == WarOutcome.AttackerWon);
                s.WarsWon += won ? 1 : 0;
                if (!lost && ext != null && ext.IsOfHost(world, mineA ? e.B : e.A))
                {
                    s.HostPeaces++;
                }
            }
        }

        /// <summary>The present value of the condition of <paramref name="d"/> for the ruler <paramref name="player"/>.</summary>
        public static int Raw(World world, CharacterId player, DeedDef d)
        {
            if (world is null || d is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(d));
            }

            if (!world.Characters.Contains(player))
            {
                return 0;
            }

            DeedState s = world.Deeds;
            switch (d.Condition)
            {
                case DeedCondition.CouncilTasks: return CouncilTasks(world, player);
                case DeedCondition.WorksStarted: return Buildings(world, player, -1) + Construction.ActiveProjects(world, player) + SmallWorks(world, player);
                case DeedCondition.Buildings: return Buildings(world, player, -1);
                case DeedCondition.BuildingLine: return Buildings(world, player, d.Param);
                case DeedCondition.TreatyAlliances: return Treaties(world, player);
                case DeedCondition.Alliances: return WarExt.AllianceCount(world.Wars.Ext, player);
                case DeedCondition.FortCounties: return RealmCounties(world, player, true);
                case DeedCondition.KeepRealm:
                case DeedCondition.RealmCounties: return RealmCounties(world, player, false);
                case DeedCondition.HeirMarried:
                    {
                        List<CharacterId> heirs = Succession.Heirs(world, player);
                        return heirs.Count > 0 && world.Characters.Contains(heirs[0]) && LifeRules.IsLiving(world, world.Characters.Get(heirs[0]).PrimarySpouse) ? 1 : 0;
                    }

                case DeedCondition.RulerMarried: return LifeRules.IsLiving(world, world.Characters.Get(player).PrimarySpouse) ? 1 : 0;
                case DeedCondition.ArmyMen: return ArmyMen(world, player);
                case DeedCondition.HostBattlesWon: return s.HostBattlesWon;
                case DeedCondition.BattlesWon: return s.BattlesWon;
                case DeedCondition.WarsWon: return s.WarsWon;
                case DeedCondition.HostPeace: return s.HostPeaces;
                case DeedCondition.Gold: return world.Rulers.Contains(player) ? world.Rulers.Get(player).Gold.FloorToInt() : 0;
                case DeedCondition.Prestige: return world.Rulers.Contains(player) ? world.Rulers.Get(player).Prestige.FloorToInt() : 0;
                case DeedCondition.Piety: return world.Rulers.Contains(player) ? world.Rulers.Get(player).Piety.FloorToInt() : 0;
                case DeedCondition.CapitalDevelopment:
                    {
                        CountyId cap = WarQueries.Capital(world, player);
                        return world.Counties.Contains(cap) ? world.Counties.Get(cap).Development : 0;
                    }

                case DeedCondition.FreeVassalConsents: return Vassals(world, player, true, world.Tables?.War?.FreeVassalConsentOpinion ?? 25);
                case DeedCondition.LoyalVassals: return Vassals(world, player, false, d.Param);
                case DeedCondition.Children:
                    {
                        int n = 0;
                        ReadOnlySpan<CharacterId> kids = world.Indexes.ChildrenOf(world, player);
                        for (int i = 0; i < kids.Length; i++)
                        {
                            n += LifeRules.IsLiving(world, kids[i]) ? 1 : 0;
                        }

                        return n;
                    }

                case DeedCondition.FamilyMarried:
                    {
                        HouseId house = world.Characters.Get(player).House;
                        int n = 0;
                        if (!house.IsNone)
                        {
                            foreach (CharacterId c in world.Characters)
                            {
                                ref CharacterRow row = ref world.Characters.Get(c);
                                n += row.IsAlive && row.House == house && LifeRules.IsLiving(world, row.PrimarySpouse) ? 1 : 0;
                            }
                        }

                        return n;
                    }

                default: return 0;
            }
        }

        private static int CouncilTasks(World world, CharacterId player)
        {
            if (!world.Rulers.Contains(player))
            {
                return 0;
            }

            RulerRow r = world.Rulers.Get(player);
            int n = 0;
            for (int i = 0; i < RulerRow.CouncilSeats; i++)
            {
                CouncilSeat seat = r.GetSeat((CouncilSeatKind)i);
                n += seat.Task != CouncilTask.None && LifeRules.IsLiving(world, seat.Member) ? 1 : 0;
            }

            return n;
        }

        // Building levels in the holdings of the ruler's domain; with a line, the holdings that have that line.
        private static int Buildings(World world, CharacterId player, int line)
        {
            int n = 0;
            foreach (HoldingId h in world.Holdings)
            {
                if (Construction.DomainHolderOf(world, h) != player)
                {
                    continue;
                }

                HoldingRow row = world.Holdings.Get(h);
                for (int slot = 0; slot < HoldingRow.BuildingSlots; slot++)
                {
                    ushort packed = row.GetBuilding(slot);
                    int level = packed & 0xFF;
                    if (level == 0)
                    {
                        continue;
                    }

                    if (line < 0)
                    {
                        n += level;
                    }
                    else if ((packed >> 8) == line)
                    {
                        n++;
                    }
                }
            }

            return n;
        }

        // The малые работы of the domain, under way and finished (24 §4.3: «Первая стройка» may be a ditch).
        private static int SmallWorks(World world, CharacterId player)
        {
            int n = 0;
            foreach (CountyId c in world.Counties)
            {
                if (Construction.CountyHolder(world, c) != player)
                {
                    continue;
                }

                for (int k = 0; k < CountyRow.FieldWorkSlots; k++)
                {
                    n += world.Counties.Get(c).GetFieldWork(k).IsEmpty ? 0 : 1;
                }
            }

            return n;
        }

        private static int Treaties(World world, CharacterId player)
        {
            int n = 0;
            List<AllianceRecord> list = world.Wars.Ext.Alliances;
            for (int i = 0; i < list.Count; i++)
            {
                AllianceRecord a = list[i];
                n += !a.Marriage && (a.A == player || a.B == player) && WarQueries.IsLiving(world, a.A == player ? a.B : a.A) ? 1 : 0;
            }

            return n;
        }

        private static int RealmCounties(World world, CharacterId player, bool fortified)
        {
            BalanceTables? b = world.Tables;
            int n = 0;
            foreach (CountyId c in world.Counties)
            {
                CharacterId holder = WarQueries.CountyHolder(world, c);
                if (holder.IsNone || !WarQueries.InRealmOf(world, holder, player))
                {
                    continue;
                }

                if (!fortified || (b != null && Fortifications.CountyU(world, b, c) >= Fx.One))
                {
                    n++;
                }
            }

            return n;
        }

        private static int ArmyMen(World world, CharacterId player)
        {
            int n = 0;
            foreach (ArmyId a in world.Armies)
            {
                ArmyRow row = world.Armies.Get(a);
                if (row.State != ArmyState.Mustering && WarQueries.InRealmOf(world, row.Owner, player))
                {
                    n += row.Men;
                }
            }

            return n;
        }

        private static int Vassals(World world, CharacterId player, bool free, int opinion)
        {
            BalanceTables? b = world.Tables;
            if (b == null)
            {
                return 0;
            }

            int n = 0;
            ReadOnlySpan<CharacterId> vassals = world.Indexes.VassalsOf(world, player);
            for (int i = 0; i < vassals.Length; i++)
            {
                CharacterId v = vassals[i];
                if (!WarQueries.IsLiving(world, v) || !world.Rulers.Contains(v) || world.Indexes.TitlesOf(world, v).Length == 0)
                {
                    continue;
                }

                if (free && (!VassalContracts.IsFree(world, v) || VassalContracts.FightsHimself(world, v)))
                {
                    continue;
                }

                n += VassalContracts.Opinion(world, b, v, player) >= opinion ? 1 : 0;
            }

            return n;
        }
    }
}
