using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Works
{
    /// <summary>Why a малая работа was refused (22 §6.2, 24 §4.3); the codes are in <see cref="FieldWorks.Code"/>.</summary>
    public enum FieldWorkRefusal : byte
    {
        /// <summary>Allowed.</summary>
        None = 0,

        /// <summary>No such county, column or малая работа.</summary>
        BadWork,

        /// <summary>The county is not in the author's own domain.</summary>
        NotOwner,

        /// <summary>An enemy besieges or holds the county.</summary>
        EnemyInCounty,

        /// <summary>A малая работа is already under way in the county.</summary>
        WorkInCounty,

        /// <summary>The tile is of another kind.</summary>
        WrongTile,

        /// <summary>A work of man already stands on the tile.</summary>
        TileTaken,

        /// <summary>The field already has two works of man.</summary>
        FieldFull,

        /// <summary>Both places of the realm for малые работы are taken.</summary>
        QueueFull,

        /// <summary>Not enough gold.</summary>
        NoGold,

        /// <summary>Nothing to cancel: no малая работа is under way in the county.</summary>
        NoWorkUnderWay,
    }

    /// <summary>A work or a building a forecast supposes finished (the default value — none).</summary>
    public struct FieldPlan
    {
        /// <summary>Index of the малая работа + 1; 0 — none.</summary>
        public int WorkPlusOne;

        /// <summary>Its column.</summary>
        public int Col;

        /// <summary>The holding of the building.</summary>
        public HoldingId Holding;

        /// <summary>The line of the building.</summary>
        public int Line;

        /// <summary>The level supposed built; 0 — none.</summary>
        public int Level;

        /// <summary>A малая работа.</summary>
        public static FieldPlan OfWork(int work, int col) => new FieldPlan { WorkPlusOne = work + 1, Col = col };

        /// <summary>A level of a building line.</summary>
        public static FieldPlan OfBuilding(HoldingId holding, int line, int level) => new FieldPlan { Holding = holding, Line = line, Level = level };
    }

    /// <summary>What happened to a малая работа.</summary>
    public enum FieldWorkEventKind : byte
    {
        /// <summary>Ordered and paid.</summary>
        Ordered = 1,

        /// <summary>Finished: the field of the county has changed.</summary>
        Done = 2,

        /// <summary>Cancelled; <see cref="FieldWorkEvent.Gold"/> came back.</summary>
        Cancelled = 3,

        /// <summary>Razed by the enemy who holds the county.</summary>
        Razed = 4,
    }

    /// <summary>An entry of the journal of the малые работы (<see cref="WorksState.FieldLog"/>; not hashed).</summary>
    public readonly struct FieldWorkEvent
    {
        /// <summary>Creates an entry.</summary>
        public FieldWorkEvent(GameDate date, FieldWorkEventKind kind, CountyId county, int work, int col, CharacterId who, int gold)
        {
            Date = date;
            Kind = kind;
            County = county;
            Work = work;
            Col = col;
            Who = who;
            Gold = gold;
        }

        /// <summary>The day.</summary>
        public GameDate Date { get; }

        /// <summary>Kind.</summary>
        public FieldWorkEventKind Kind { get; }

        /// <summary>The county.</summary>
        public CountyId County { get; }

        /// <summary>Index in <see cref="LineGround.Works"/>.</summary>
        public int Work { get; }

        /// <summary>Column.</summary>
        public int Col { get; }

        /// <summary>The holder of the county; for <see cref="FieldWorkEventKind.Razed"/> — the enemy who razed it.</summary>
        public CharacterId Who { get; }

        /// <summary>Gold paid (an order) or returned (a cancel).</summary>
        public int Gold { get; }
    }

    /// <summary>Against whom the chance at home is counted (22 §6.6: the enemy of the war, else the Great Army, else the strongest neighbour).</summary>
    public enum HomeEnemyWhy : byte
    {
        /// <summary>Nobody threatens the realm: there is no chance to show.</summary>
        None = 0,

        /// <summary>The strongest enemy of the wars of the realm.</summary>
        War = 1,

        /// <summary>The Great Army as it stands on the map.</summary>
        GreatHost = 2,

        /// <summary>The strongest neighbour who is not an ally.</summary>
        Neighbour = 3,
    }

    /// <summary>«Шанс дома»: the realm, called to the last man, meets the enemy on the field of one of its counties.</summary>
    public struct HomeForecast
    {
        /// <summary>Against whom; <see cref="HomeEnemyWhy.None"/> — the rest is empty.</summary>
        public HomeEnemyWhy Why;

        /// <summary>The enemy (the leader of the Great Army, a ruler).</summary>
        public CharacterId Enemy;

        /// <summary>Men of the enemy.</summary>
        public int EnemyMen;

        /// <summary>Men of the realm: its armies and all who would come to the call.</summary>
        public int HomeMen;

        /// <summary>The chance of the realm to keep the field, 0…1 (1 − the chance of the attacker by <see cref="LineOdds"/>).</summary>
        public Fx Chance;

        /// <summary>The chance as «N из 100».</summary>
        public readonly int Of100 => (Chance * 100).RoundToInt();
    }

    /// <summary>A малая работа or a building before the order: the price, the field and the chance at home, now and after.</summary>
    public sealed class FieldQuote
    {
        /// <summary>The refusal of the order (малая работа only).</summary>
        public FieldWorkRefusal Refusal { get; set; }

        /// <summary>Price in gold, paid at once (малая работа only).</summary>
        public int Cost { get; set; }

        /// <summary>Months (малая работа only).</summary>
        public int Months { get; set; }

        /// <summary>The day it is ready when nothing stops it (малая работа only).</summary>
        public GameDate ReadyOn { get; set; }

        /// <summary>The county whose field it is.</summary>
        public CountyId County { get; set; }

        /// <summary>Tiles of nature: left wing, centre, right wing (indexes in <see cref="LineGround.Tiles"/>).</summary>
        public byte[] Tiles { get; } = new byte[LineRules.MaxColumns];

        /// <summary>Works now (<see cref="LineField.NoWork"/> — none).</summary>
        public byte[] Before { get; } = { LineField.NoWork, LineField.NoWork, LineField.NoWork };

        /// <summary>Works after.</summary>
        public byte[] After { get; } = { LineField.NoWork, LineField.NoWork, LineField.NoWork };

        /// <summary>The field changes.</summary>
        public bool Changes { get; set; }

        /// <summary>
        /// Малые работы the building would put off the field, by column (index of the work; <see cref="LineField.NoWork"/> — none):
        /// a finished one, or the one under way, that finds no room beside the new wall (22 §3.2 rule 1).
        /// </summary>
        public byte[] Lost { get; } = { LineField.NoWork, LineField.NoWork, LineField.NoWork };

        /// <summary>The chance at home now.</summary>
        public HomeForecast Now { get; set; }

        /// <summary>The chance at home with the work finished, against the same enemy.</summary>
        public HomeForecast Then { get; set; }
    }

    /// <summary>A малая работа a county could have on a column (<see cref="FieldWorks.Options"/>).</summary>
    public readonly struct FieldWorkOption
    {
        /// <summary>Creates an option.</summary>
        public FieldWorkOption(int work, int col, int cost, int months, FieldWorkRefusal refusal)
        {
            Work = work;
            Col = col;
            Cost = cost;
            Months = months;
            Refusal = refusal;
        }

        /// <summary>Index in <see cref="LineGround.Works"/>.</summary>
        public int Work { get; }

        /// <summary>Column.</summary>
        public int Col { get; }

        /// <summary>Price.</summary>
        public int Cost { get; }

        /// <summary>Months.</summary>
        public int Months { get; }

        /// <summary>Refusal (<see cref="FieldWorkRefusal.None"/> — may be ordered now).</summary>
        public FieldWorkRefusal Refusal { get; }
    }

    /// <summary>
    /// The field of a county and its малые работы (22 §3, §6.2; 24 §4.3): what nature, the buildings and the finished works make
    /// of it, whom the works help, the orders of command 67, the monthly and daily steps, and the forecast «шанс дома». One set
    /// of rules for the player and the computer; the numbers are in <c>ground.yaml</c> and <c>construction.yaml → small_works</c>.
    /// </summary>
    public static class FieldWorks
    {
        private static readonly string[] Codes =
        {
            string.Empty, "BadFieldWork", "NotOwner", "EnemyInCounty", "FieldWorkInCounty", "WrongTile", "TileTaken", "FieldFull", "SmallWorksFull", "NoGold", "NoFieldWork",
        };

        private static readonly string[] Texts =
        {
            string.Empty,
            "Такой работы здесь нет",
            "Это не ваш удел",
            "В крае враг",
            "В этом крае уже идёт малая работа",
            "Здесь не то место для такой работы",
            "Это место уже занято работой",
            "На поле уже две работы",
            "Заняты оба места малых работ",
            "Не хватает золота",
            "Отменять нечего: малая работа не идёт",
        };

        /// <summary>Stable code of a refusal, the rejection reason of command 67 (null for <see cref="FieldWorkRefusal.None"/>).</summary>
        public static string? Code(FieldWorkRefusal r) => r == FieldWorkRefusal.None ? null : Codes[(int)r];

        /// <summary>The refusal in Russian (empty for <see cref="FieldWorkRefusal.None"/>).</summary>
        public static string RefusalRu(FieldWorkRefusal r) => Texts[(int)r];

        /// <summary>The ground of the balance; null when the balance has no battle of Колонны (then there are no малые работы).</summary>
        public static LineGround? Ground(BalanceTables b) => b?.War?.Line?.Ground;

        // ---- the field -------------------------------------------------------------------------------------------------

        /// <summary>
        /// The field of the county as its owner sees it: the tiles of nature and the works of man by
        /// <see cref="LineField.Compose"/>. Nothing is stored and nothing is rolled: the same county, buildings and works always
        /// give the same field. A work under way is not on it yet; <paramref name="plan"/> is supposed finished.
        /// </summary>
        public static void Field(World world, LineRules line, CountyId county, in FieldPlan plan, byte[] tiles, byte[] works)
        {
            if (line is null)
            {
                throw new ArgumentNullException(nameof(line));
            }

            LineWorld.FieldOf(world, line, county, null, tiles);
            LineField.Compose(line.Ground, tiles, Sources(world, line.Ground, county, plan), works);
        }

        /// <summary>What buildings, the place and the finished малые работы give to the field of the county.</summary>
        public static LineFieldSources Sources(World world, LineGround ground, CountyId county, in FieldPlan plan)
        {
            if (world is null || ground is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(ground));
            }

            LineFieldSources s = LineFieldSources.None;
            if (!world.Counties.Contains(county))
            {
                return s;
            }

            ref CountyRow c = ref world.Counties.Get(county);
            byte[]? record = world.Fields.WorksOfCounty(c.ContentKey);
            for (int i = 0; record != null && i < record.Length; i++)
            {
                if (record[i] != LineField.NoWork)
                {
                    s.Given |= 1u << record[i];
                    s.WallCol = i;
                }
            }

            for (int k = 0; k < CountyRow.HoldingSlots; k++)
            {
                HoldingId hid = c.GetHolding(k);
                if (!world.Holdings.Contains(hid) || world.Holdings.Get(hid).Kind == HoldingKind.Empty)
                {
                    continue;
                }

                ref HoldingRow h = ref world.Holdings.Get(hid);
                for (int i = 0; i < ground.Works.Count; i++)
                {
                    LineWorkDef d = ground.Works[i];
                    if ((d.FromLine >= 0 && Level(h, hid, d.FromLine, plan) >= d.FromBuildingLevel)
                        || (d.AlsoLine >= 0 && Level(h, hid, d.AlsoLine, plan) >= d.AlsoBuildingLevel)
                        || (record == null && d.FromPlaceTag.Length != 0 && Construction.IsRoman(world, h)))
                    {
                        s.Given |= 1u << i;
                    }
                }
            }

            for (int k = 0; k < CountyRow.FieldWorkSlots; k++)
            {
                FieldWorkRow w = c.GetFieldWork(k);
                if (w.IsDone && w.Work <= ground.Works.Count)
                {
                    Add(ref s, w.Work - 1, w.Col);
                }
            }

            if (plan.WorkPlusOne > 0)
            {
                Add(ref s, plan.WorkPlusOne - 1, plan.Col);
            }

            return s;
        }

        private static int Level(in HoldingRow h, HoldingId id, int line, in FieldPlan plan)
            => plan.Level > 0 && plan.Line == line && plan.Holding == id ? plan.Level : Construction.LevelOf(h, line);

        private static void Add(ref LineFieldSources s, int work, int col)
        {
            if (s.Work0 < 0)
            {
                s.Work0 = work;
                s.Col0 = col;
            }
            else if (s.Work1 < 0)
            {
                s.Work1 = work;
                s.Col1 = col;
            }
        }

        /// <summary>
        /// The works of a battle about to be fought and whom they help: the field of the great battle with its own works, or the
        /// field of the county; in its camp the Great Army stands behind its own wall. Called once, when the battle begins: what is
        /// finished later does not change it.
        /// </summary>
        internal static LineFieldFlags OnField(World world, LineGround ground, LineSetup s, byte[] tiles, in FieldPlan plan, byte[] works)
        {
            byte[]? great = s.Great != null ? world.Fields.WorksOfGreat(s.Great.Id) : null;
            bool camp = false;
            if (great != null)
            {
                Array.Copy(great, works, works.Length);
                for (int i = 0; i < works.Length; i++)
                {
                    camp |= works[i] != LineField.NoWork && ground.Works[works[i]].FromCampDays > 0;
                }
            }
            else
            {
                LineFieldSources from = Sources(world, ground, s.County, plan);
                for (int i = 0; s.Camp && i < ground.Works.Count; i++)
                {
                    if (ground.Works[i].FromCampDays > 0 && WarExt.CampWalled(world, s.County, ground.Works[i].FromCampDays))
                    {
                        from.Given |= 1u << i;
                        camp = true;
                    }
                }

                LineField.Compose(ground, tiles, from, works);
            }

            LineFieldFlags flags = LineFieldFlags.None;
            CharacterId owner = OwnerOf(world, ground, s.County);
            BattleSide att = s.A.Source;
            BattleSide def = s.D.Source;
            if (camp ? s.D.Host : Helps(world, owner, def, att))
            {
                flags |= LineFieldFlags.WorksHelp;
            }

            if (!owner.IsNone && (att.Owners.Contains(owner) || (!def.Owners.Contains(owner) && OfRealm(world, att, owner))))
            {
                flags |= LineFieldFlags.AttackerOwnsField;
            }

            return flags;
        }

        /// <summary>
        /// Whose the works of the county are (22 §3.2 rule 2): the holder of its title, or the enemy who has held it for
        /// <see cref="LineGround.OccupierDays"/> days and more.
        /// </summary>
        public static CharacterId OwnerOf(World world, LineGround ground, CountyId county)
        {
            if (world is null || ground is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(ground));
            }

            if (!world.Counties.Contains(county))
            {
                return CharacterId.None;
            }

            GameDate since = world.Counties.Get(county).EnemyHoldsSince;
            CharacterId occupier = world.Wars.PeekCounty(county.Index).Occupier;
            return since != default && !occupier.IsNone && world.Date - since >= ground.OccupierDays ? occupier : Construction.CountyHolder(world, county);
        }

        // The owner of the works, a man of his realm, his ally or his companion in a war defends; not against the owner himself.
        private static bool Helps(World world, CharacterId owner, BattleSide def, BattleSide att)
        {
            if (owner.IsNone)
            {
                return false;
            }

            if (def.Owners.Contains(owner))
            {
                return true;
            }

            if (att.Owners.Contains(owner))
            {
                return false;
            }

            if (OfRealm(world, def, owner))
            {
                return true;
            }

            CharacterId top = WarQueries.TopLiege(world, owner);
            for (int i = 0; i < def.Owners.Count; i++)
            {
                CharacterId d = WarQueries.TopLiege(world, def.Owners[i]);
                if (WarExt.AreAllied(world, d, top))
                {
                    return true;
                }

                foreach (WarId w in world.Wars.Wars)
                {
                    WarSide side = world.Wars.DirectSide(w, top);
                    if (side != WarSide.None && world.Wars.DirectSide(w, d) == side)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool OfRealm(World world, BattleSide side, CharacterId owner)
        {
            CharacterId top = WarQueries.TopLiege(world, owner);
            for (int i = 0; i < side.Owners.Count; i++)
            {
                if (WarQueries.TopLiege(world, side.Owners[i]) == top)
                {
                    return true;
                }
            }

            return false;
        }

        // ---- orders ---------------------------------------------------------------------------------------------------

        /// <summary>Price of a малая работа today: <c>ground.yaml</c> × Индекс цен, whole gold.</summary>
        public static int CostOf(World world, BalanceTables b, LineWorkDef work)
        {
            if (world is null || b is null || work is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : b is null ? nameof(b) : nameof(work));
            }

            return (Fx.FromInt(work.Cost) * b.Economy.PriceIndexAt(world.Date.Year)).RoundToInt();
        }

        /// <summary>Slot of the малая работа under way in the county (−1 — none).</summary>
        public static int UnderWayIn(World world, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            for (int k = 0; world.Counties.Contains(county) && k < CountyRow.FieldWorkSlots; k++)
            {
                FieldWorkRow w = world.Counties.Get(county).GetFieldWork(k);
                if (!w.IsEmpty && !w.IsDone)
                {
                    return k;
                }
            }

            return -1;
        }

        /// <summary>Малые работы under way in the counties <paramref name="ruler"/> holds: the taken places of his two.</summary>
        public static int UnderWay(World world, CharacterId ruler)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            int n = 0;
            foreach (CountyId c in world.Counties)
            {
                n += UnderWayIn(world, c) >= 0 && Construction.CountyHolder(world, c) == ruler ? 1 : 0;
            }

            return n;
        }

        /// <summary>Checks an order of a малая работа (command 67). <paramref name="cost"/> is set whenever the work exists.</summary>
        public static FieldWorkRefusal CheckOrder(World world, BalanceTables b, CharacterId ruler, CountyId county, int work, int col, out int cost)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            cost = 0;
            LineRules? line = b.War?.Line;
            if (line is null || !world.Counties.Contains(county) || work < 0 || work >= line.Ground.Works.Count || !line.Ground.Works[work].FieldWork
                || col < 0 || col >= LineRules.MaxColumns)
            {
                return FieldWorkRefusal.BadWork;
            }

            LineGround g = line.Ground;
            cost = CostOf(world, b, g.Works[work]);
            ref CountyRow c = ref world.Counties.Get(county);
            if (ruler.IsNone || !world.Rulers.Contains(ruler) || Construction.CountyHolder(world, county) != ruler || c.Tenure != CountyTenure.Direct)
            {
                return FieldWorkRefusal.NotOwner;
            }

            if (Construction.EnemyIn(world, ruler, county))
            {
                return FieldWorkRefusal.EnemyInCounty;
            }

            if (UnderWayIn(world, county) >= 0)
            {
                return FieldWorkRefusal.WorkInCounty;
            }

            var tiles = new byte[LineRules.MaxColumns];
            var works = new byte[LineRules.MaxColumns];
            Field(world, line, county, default, tiles, works);
            switch (LineField.CheckWork(g, tiles, works, work, col))
            {
                case LineWorkRefusal.None: break;
                case LineWorkRefusal.WrongTile: return FieldWorkRefusal.WrongTile;
                case LineWorkRefusal.Occupied: return FieldWorkRefusal.TileTaken;
                case LineWorkRefusal.FieldFull: return FieldWorkRefusal.FieldFull;
                default: return FieldWorkRefusal.BadWork;
            }

            if (!c.FieldWork0.IsEmpty && !c.FieldWork1.IsEmpty)
            {
                return FieldWorkRefusal.FieldFull;
            }

            if (UnderWay(world, ruler) >= b.Works.SmallWorksQueue)
            {
                return FieldWorkRefusal.QueueFull;
            }

            return world.Rulers.Get(ruler).Gold < Fx.FromInt(cost) ? FieldWorkRefusal.NoGold : FieldWorkRefusal.None;
        }

        /// <summary>Starts a checked малая работа: the whole price is paid at once.</summary>
        public static void Order(World world, BalanceTables b, CharacterId ruler, CountyId county, int work, int col)
        {
            FieldWorkRefusal r = CheckOrder(world, b, ruler, county, work, col, out int cost);
            if (r != FieldWorkRefusal.None)
            {
                throw new InvalidOperationException("the малая работа was not checked: " + Code(r));
            }

            int months = Ground(b)!.Works[work].Months;
            ref CountyRow c = ref world.Counties.Get(county);
            c.SetFieldWork(c.FieldWork0.IsEmpty ? 0 : 1, new FieldWorkRow
            {
                Work = (byte)(work + 1),
                Col = (byte)col,
                MonthsLeft = (byte)months,
                MonthsTotal = (byte)months,
                Stall = StallReason.Waiting,
                Paid = cost,
                StartedOn = world.Date,
            });
            Construction.PayUpfront(world, ruler, Fx.FromInt(cost));
            world.Works.FieldLog.Add(new FieldWorkEvent(world.Date, FieldWorkEventKind.Ordered, county, work, col, ruler, cost));
        }

        /// <summary>Checks cancelling the малая работа under way in the county.</summary>
        public static FieldWorkRefusal CheckCancel(World world, CharacterId ruler, CountyId county)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (!world.Counties.Contains(county) || Construction.CountyHolder(world, county) != ruler || ruler.IsNone)
            {
                return FieldWorkRefusal.NotOwner;
            }

            return UnderWayIn(world, county) < 0 ? FieldWorkRefusal.NoWorkUnderWay : FieldWorkRefusal.None;
        }

        /// <summary>Gold that comes back when the малая работа under way in the county is cancelled: half of what was paid.</summary>
        public static int RefundOf(World world, BalanceTables b, CountyId county)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            int k = UnderWayIn(world, county);
            return k < 0 ? 0 : (Fx.FromInt(world.Counties.Get(county).GetFieldWork(k).Paid) * b.Works.CancelRefundShare).FloorToInt();
        }

        /// <summary>Cancels a checked малая работа; returns the gold that came back.</summary>
        public static int Cancel(World world, BalanceTables b, CharacterId ruler, CountyId county)
        {
            int back = RefundOf(world, b, county);
            int k = UnderWayIn(world, county);
            if (k < 0)
            {
                return 0;
            }

            ref CountyRow c = ref world.Counties.Get(county);
            FieldWorkRow w = c.GetFieldWork(k);
            c.SetFieldWork(k, default);
            if (back > 0)
            {
                Construction.PayUpfront(world, ruler, Fx.FromInt(-back));
            }

            world.Works.FieldLog.Add(new FieldWorkEvent(world.Date, FieldWorkEventKind.Cancelled, county, w.Work - 1, w.Col, ruler, back));
            return back;
        }

        /// <summary>Every малая работа on every tile of its kind in the county, with the refusal it would get now: the centre first, then the wings.</summary>
        public static List<FieldWorkOption> Options(World world, BalanceTables b, CharacterId ruler, CountyId county)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            var list = new List<FieldWorkOption>();
            LineRules? line = b.War?.Line;
            if (line is null || !world.Counties.Contains(county))
            {
                return list;
            }

            var tiles = new byte[LineRules.MaxColumns];
            LineWorld.FieldOf(world, line, county, null, tiles);
            for (int n = 0; n < LineRules.MaxColumns; n++)
            {
                int col = ColumnAt(n);
                for (int w = 0; w < line.Ground.Works.Count; w++)
                {
                    LineWorkDef d = line.Ground.Works[w];
                    if (d.FieldWork && (d.OnTiles == 0 || (d.OnTiles & (1u << tiles[col])) != 0))
                    {
                        FieldWorkRefusal r = CheckOrder(world, b, ruler, county, w, col, out int cost);
                        list.Add(new FieldWorkOption(w, col, cost, d.Months, r));
                    }
                }
            }

            return list;
        }

        // The centre, the left wing, the right wing (22 §3.2 rule 4: the centre is the default).
        private static int ColumnAt(int n) => n == 0 ? LineRules.MaxColumns / 2 : n == 1 ? 0 : LineRules.MaxColumns - 1;

        // ---- time -----------------------------------------------------------------------------------------------------

        /// <summary>
        /// The 1st of the month: a малая работа under way goes on by a month, unless an enemy is in the county or a raid pillaged it
        /// in the last <see cref="LineGround.RaidStallDays"/> days. The county keeps the work when its holder changes.
        /// </summary>
        public static void RunMonthly(World world, BalanceTables b, GameDate date)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            LineGround? g = Ground(b);
            if (g is null)
            {
                return;
            }

            foreach (CountyId id in world.Counties)
            {
                int k = UnderWayIn(world, id);
                if (k < 0)
                {
                    continue;
                }

                ref CountyRow c = ref world.Counties.Get(id);
                FieldWorkRow w = c.GetFieldWork(k);
                CharacterId holder = Construction.CountyHolder(world, id);
                if (w.StartedOn == date || holder.IsNone)
                {
                    w.Stall = StallReason.Waiting; // ordered this morning: the first month is over at the next pulse
                }
                else if (Construction.EnemyIn(world, holder, id))
                {
                    w.Stall = StallReason.Siege;
                }
                else if (Construction.RaidedRecently(world, b, id, g.RaidStallDays))
                {
                    w.Stall = StallReason.Raid;
                }
                else
                {
                    w.Stall = StallReason.None;
                    w.MonthsLeft--;
                    if (w.MonthsLeft == 0)
                    {
                        world.Works.FieldLog.Add(new FieldWorkEvent(date, FieldWorkEventKind.Done, id, w.Work - 1, w.Col, holder, 0));
                    }
                }

                c.SetFieldWork(k, w);
            }
        }

        /// <summary>
        /// Every day after the war: since when an enemy holds each county, and after <see cref="LineGround.OccupierDays"/> days he
        /// razes its малые работы, finished or not (22 §3.2 rule 3). The walls stand.
        /// </summary>
        public static void RunDaily(World world, LineGround ground)
        {
            if (world is null || ground is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(ground));
            }

            foreach (CountyId id in world.Counties)
            {
                CharacterId occupier = world.Wars.PeekCounty(id.Index).Occupier;
                ref CountyRow c = ref world.Counties.Get(id);
                if (occupier.IsNone || occupier == Construction.CountyHolder(world, id))
                {
                    c.EnemyHoldsSince = default;
                    continue;
                }

                if (c.EnemyHoldsSince == default)
                {
                    c.EnemyHoldsSince = world.Date;
                }

                if (world.Date - c.EnemyHoldsSince < ground.OccupierDays)
                {
                    continue;
                }

                for (int k = 0; k < CountyRow.FieldWorkSlots; k++)
                {
                    FieldWorkRow w = c.GetFieldWork(k);
                    if (!w.IsEmpty)
                    {
                        world.Works.FieldLog.Add(new FieldWorkEvent(world.Date, FieldWorkEventKind.Razed, id, w.Work - 1, w.Col, occupier, 0));
                        c.SetFieldWork(k, default);
                    }
                }
            }
        }

        /// <summary>The daily step as a system of the simulation (after the war).</summary>
        internal sealed class DailySystem : IDailySystem
        {
            private readonly LineGround _ground;

            public DailySystem(LineGround ground)
            {
                _ground = ground;
            }

            public string Name => "field-works";

            public void RunDaily(World world, in TickContext ctx) => FieldWorks.RunDaily(world, _ground);
        }

        // ---- the forecast «шанс дома» -----------------------------------------------------------------------------------

        /// <summary>
        /// «Шанс дома» (24 §4.3): the realm of the county, called to the last man, stands on the field of the county against the
        /// enemy of <see cref="EnemyOf"/>. The one forecast of every battle (<see cref="LineWorld.Build"/>, the lines of the
        /// commanders, <see cref="LineOdds"/>), so a work promised here and finished later moves a real battle by the same rules.
        /// Both hosts stand as the commanders would place them on the bare field: the line is the same before and after a work, so
        /// a better cell never lowers the chance and the promise of an order is the chance shown when it is done. At the table the
        /// player places his line for the real field and has no less. Reads the world only, rolls nothing.
        /// </summary>
        public static HomeForecast HomeChance(World world, BalanceTables b, CountyId county, in FieldPlan plan, HomeMeasure? measure = null)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            CharacterId holder = Construction.CountyHolder(world, county);
            return holder.IsNone || b.War?.Line is null ? default : Chance(world, b, county, plan, Of(world, b, measure, WarQueries.TopLiege(world, holder)));
        }

        /// <summary>
        /// The two hosts of «шанс дома» of a realm, for many quotes of one and the same day: gathered once, and the lines of every
        /// county placed once. Of use only while the world stands still; a quote without one gathers its own.
        /// </summary>
        public static HomeMeasure Measure(World world, BalanceTables b, CharacterId ruler)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            return new HomeMeasure(world, b, WarQueries.TopLiege(world, ruler));
        }

        private static HomeMeasure Of(World world, BalanceTables b, HomeMeasure? given, CharacterId realm)
            => given != null && given.Realm == realm ? given : new HomeMeasure(world, b, realm);

        private static HomeForecast Chance(World world, BalanceTables b, CountyId county, in FieldPlan plan, HomeMeasure battle)
        {
            if (battle.Why == HomeEnemyWhy.None)
            {
                return default;
            }

            LineRules line = b.War!.Line!;
            LineSetup s = battle.On(world, b, county, out LineState? bare);
            if (bare is null)
            {
                return default;
            }

            var tiles = new byte[LineRules.MaxColumns];
            var works = new byte[LineRules.MaxColumns];
            LineWorld.FieldOf(world, line, county, null, tiles);
            OnField(world, line.Ground, s, tiles, plan, works);
            LineState lines = bare.Clone();
            if (s.Skirmish)
            {
                lines.Works[0] = works[1];
            }
            else
            {
                Array.Copy(works, lines.Works, works.Length);
            }

            return new HomeForecast
            {
                Why = battle.Why,
                Enemy = battle.Enemy,
                EnemyMen = s.A.CardMen,
                HomeMen = s.D.CardMen,
                Chance = Fx.One - LineOdds.Chance(s.Line, lines).Value,
            };
        }

        /// <summary>
        /// Against whom a realm measures its fields: the strongest enemy of its wars; in peace the Great Army, while it is on the
        /// map; else the strongest neighbour who is no ally.
        /// </summary>
        public static HomeEnemyWhy EnemyOf(World world, BalanceTables b, CharacterId realm, out CharacterId enemy)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            enemy = CharacterId.None;
            WarRules? rules = b.War;
            if (rules is null || !WarQueries.IsLiving(world, realm))
            {
                return HomeEnemyWhy.None;
            }

            HostRow host = world.Wars.Ext.Attack.Host;
            bool hostHere = host.Formed && world.Armies.Contains(host.Army) && world.Armies.Get(host.Army).Men > 0;
            int best = 0;
            foreach (WarId w in world.Wars.Wars)
            {
                WarSide side = world.Wars.DirectSide(w, realm);
                if (side == WarSide.None)
                {
                    continue;
                }

                WarRow war = world.Wars.Wars.Get(w);
                CharacterId foe = side == WarSide.Attacker ? war.Defender : war.Attacker;
                if (!WarQueries.IsLiving(world, foe))
                {
                    continue;
                }

                int men = hostHere && foe == host.Leader ? world.Armies.Get(host.Army).Men : Mobilization.FullStrength(world, b, rules, foe);
                if (men > best)
                {
                    best = men;
                    enemy = foe;
                }
            }

            if (!enemy.IsNone)
            {
                return HomeEnemyWhy.War;
            }

            if (hostHere && host.Leader != realm && WarQueries.IsLiving(world, host.Leader) && !WarExt.AreAllied(world, realm, host.Leader))
            {
                enemy = host.Leader;
                return HomeEnemyWhy.GreatHost;
            }

            foreach (CharacterId d in world.Characters)
            {
                if (d == realm || !IsFree(world, d) || WarExt.AreAllied(world, realm, d) || !WarDiplomacy.BordersRealms(world, realm, d))
                {
                    continue;
                }

                int men = Mobilization.FullStrength(world, b, rules, d);
                if (men > best)
                {
                    best = men;
                    enemy = d;
                }
            }

            return enemy.IsNone ? HomeEnemyWhy.None : HomeEnemyWhy.Neighbour;
        }

        private static bool IsFree(World world, CharacterId id)
            => WarQueries.IsLiving(world, id) && world.Characters.Get(id).Liege.IsNone && world.Indexes.TitlesOf(world, id).Length > 0;

        /// <summary>
        /// A малая работа before the order: the refusal it would get now, the price, the field and «шанс дома» now and after. The
        /// chances are counted also when the order is refused for gold, a place or an enemy in the county.
        /// </summary>
        public static FieldQuote Quote(World world, BalanceTables b, CharacterId ruler, CountyId county, int work, int col, HomeMeasure? measure = null)
        {
            FieldWorkRefusal r = CheckOrder(world, b, ruler, county, work, col, out int cost);
            var q = new FieldQuote { Refusal = r, Cost = cost, County = county };
            if (r == FieldWorkRefusal.BadWork)
            {
                return q;
            }

            q.Months = Ground(b)!.Works[work].Months;
            q.ReadyOn = Construction.FirstOfMonthAfter(world.Date, q.Months);
            bool fits = r != FieldWorkRefusal.WrongTile && r != FieldWorkRefusal.TileTaken && r != FieldWorkRefusal.FieldFull;
            Fill(world, b, q, fits ? FieldPlan.OfWork(work, col) : default, measure);
            return q;
        }

        /// <summary>
        /// The next level of a building line before the order, by what it does to the field of its county (стены — Вал and Бург,
        /// the wall of a town — Залатанная стена, дороги — Мост) and to «шанс дома». Null when the level is the last one or the
        /// field stays as it is. The price and the refusals of the building itself are those of <see cref="Construction"/>.
        /// </summary>
        public static FieldQuote? QuoteBuilding(World world, BalanceTables b, HoldingId holding, int line, HomeMeasure? measure = null)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            if (b.War?.Line is null || !world.Holdings.Contains(holding) || line < 0 || line >= b.Buildings.Count)
            {
                return null;
            }

            HoldingRow h = world.Holdings.Get(holding);
            int level = Construction.LevelOf(h, line) + 1;
            if (level > BuildingDef.MaxLevel || !world.Counties.Contains(h.County))
            {
                return null;
            }

            var q = new FieldQuote { County = h.County };
            FieldPlan plan = FieldPlan.OfBuilding(holding, line, level);
            Look(world, b, q, plan);
            if (!q.Changes)
            {
                return null;
            }

            Fill(world, b, q, plan, measure);
            LineGround g = Ground(b)!;
            for (int k = 0; k < CountyRow.FieldWorkSlots; k++)
            {
                FieldWorkRow w = world.Counties.Get(h.County).GetFieldWork(k);
                if (!w.IsEmpty && w.Work <= g.Works.Count && Stands(world, b, h.County, default, w.Work - 1, w.Col) && !Stands(world, b, h.County, plan, w.Work - 1, w.Col))
                {
                    q.Lost[w.Col] = (byte)(w.Work - 1);
                }
            }

            return q;
        }

        /// <summary>
        /// Whether малая работа <paramref name="work"/> on <paramref name="col"/>, once finished, has its place on the field beside the
        /// walls that stand and those under way (22 §3.2 rule 1: the walls come first).
        /// </summary>
        public static bool HasRoom(World world, BalanceTables b, CountyId county, int work, int col)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            if (Ground(b) is null || !world.Counties.Contains(county) || !Stands(world, b, county, default, work, col))
            {
                return false;
            }

            List<BuildProject> projects = world.Works.Projects;
            for (int i = 0; i < projects.Count; i++)
            {
                BuildProject p = projects[i];
                if (p.Kind != ProjectKind.Found && p.County == county && !Stands(world, b, county, FieldPlan.OfBuilding(p.Holding, p.Line, p.Level), work, col))
                {
                    return false;
                }
            }

            return true;
        }

        // The work on the field of the county when it and the building of the plan are finished.
        private static bool Stands(World world, BalanceTables b, CountyId county, in FieldPlan plan, int work, int col)
        {
            LineRules line = b.War!.Line!;
            var tiles = new byte[LineRules.MaxColumns];
            var works = new byte[LineRules.MaxColumns];
            LineWorld.FieldOf(world, line, county, null, tiles);
            LineFieldSources from = Sources(world, line.Ground, county, plan);
            if (!(from.Work0 == work && from.Col0 == col) && !(from.Work1 == work && from.Col1 == col))
            {
                Add(ref from, work, col);
            }

            LineField.Compose(line.Ground, tiles, from, works);
            return works[col] == work;
        }

        private static void Look(World world, BalanceTables b, FieldQuote q, in FieldPlan plan)
        {
            LineRules line = b.War!.Line!;
            Field(world, line, q.County, default, q.Tiles, q.Before);
            Field(world, line, q.County, plan, q.Tiles, q.After);
            q.Changes = false;
            for (int i = 0; i < q.Before.Length; i++)
            {
                q.Changes |= q.Before[i] != q.After[i];
            }
        }

        private static void Fill(World world, BalanceTables b, FieldQuote q, in FieldPlan plan, HomeMeasure? measure)
        {
            Look(world, b, q, plan);
            CharacterId holder = Construction.CountyHolder(world, q.County);
            if (holder.IsNone)
            {
                return;
            }

            HomeMeasure battle = Of(world, b, measure, WarQueries.TopLiege(world, holder));
            q.Now = Chance(world, b, q.County, default, battle);
            q.Then = q.Changes ? Chance(world, b, q.County, plan, battle) : q.Now;
        }

        /// <summary>The two hosts of «шанс дома» (<see cref="Measure"/>).</summary>
        public sealed class HomeMeasure
        {
            private readonly Dictionary<CountyId, (LineSetup Setup, LineState? Bare)> _on = new Dictionary<CountyId, (LineSetup Setup, LineState? Bare)>();

            internal HomeMeasure(World world, BalanceTables b, CharacterId realm)
            {
                Realm = realm;
                Why = EnemyOf(world, b, realm, out CharacterId enemy);
                Enemy = enemy;
                if (Why == HomeEnemyWhy.None)
                {
                    return;
                }

                HostRow host = world.Wars.Ext.Attack.Host;
                if (host.Formed && enemy == host.Leader && world.Armies.Contains(host.Army))
                {
                    Battles.AddArmy(world, Foe, host.Army);
                }
                else
                {
                    Muster(world, b, enemy, Foe, Suppose.Attacker);
                }

                Muster(world, b, realm, Home, Suppose.Defender);
            }

            internal CharacterId Realm { get; }

            internal HomeEnemyWhy Why { get; }

            internal CharacterId Enemy { get; }

            private BattleSide Home { get; } = new BattleSide();

            private BattleSide Foe { get; } = new BattleSide();

            private LineSupposition Suppose { get; } = new LineSupposition();

            // The battle on the field of the county and both lines as the commanders place them on it without works; no lines — no battle.
            internal LineSetup On(World world, BalanceTables b, CountyId county, out LineState? bare)
            {
                if (!_on.TryGetValue(county, out (LineSetup Setup, LineState? Bare) known))
                {
                    LineSetup s = LineWorld.Build(world, b.War!, WarId.None, county, Foe, Home, DiceKey.Phased(world.Seed, 0), -1, false, 0, Suppose);
                    LineState? lines = null;
                    if (s.A.Side.Cards.Length != 0 && s.D.Side.Cards.Length != 0)
                    {
                        lines = s.State.Clone();
                        for (int i = 0; i < lines.Works.Length; i++)
                        {
                            lines.Works[i] = LineField.NoWork;
                        }

                        lines = LinePolicy.Deploy(s.Line, lines);
                    }

                    known = (s, lines);
                    _on.Add(county, known);
                }

                bare = known.Bare;
                return known.Setup;
            }

            // The armies of the ruler and everybody who would come if he called all his banners today (the numbers of command 21).
            private static void Muster(World world, BalanceTables b, CharacterId ruler, BattleSide into, List<LineLevy> levy)
            {
                foreach (ArmyId id in world.Armies)
                {
                    ArmyRow a = world.Armies.Get(id);
                    if (a.Owner == ruler && a.Men > 0 && world.Wars.Ext.RaidIndex(id) < 0)
                    {
                        Battles.AddArmy(world, into, id);
                    }
                }

                var plan = new List<MusterPlanRow>();
                Mobilization.PlanCall(world, b, b.War!, ruler, Mobilization.WhoAll, CountyId.None, plan);
                for (int i = 0; i < plan.Count; i++)
                {
                    MusterPlanRow p = plan[i];
                    Card(levy, into, p.ThegnsKind, p.Thegns, p.Origin);
                    Card(levy, into, p.FyrdKind, p.Fyrd, p.Origin);
                    Card(levy, into, p.TownKind, p.Town, p.Origin);
                    Card(levy, into, p.ChurchKind, p.Church, p.Origin);
                }

                if (!into.Owners.Contains(ruler))
                {
                    into.Owners.Add(ruler);
                }

                into.Lead = ruler;
                if (into.Commander.IsNone && WarQueries.IsFitForWar(world, ruler, 0))
                {
                    into.Commander = ruler;
                    into.Martial = world.Characters.Get(ruler).Martial;
                }
            }

            private static void Card(List<LineLevy> levy, BattleSide into, int kind, int men, CountyId origin)
            {
                if (men > 0)
                {
                    levy.Add(new LineLevy(kind, men, origin));
                    into.Men += men;
                }
            }
        }

        // ---- the computer -----------------------------------------------------------------------------------------------

        /// <summary>
        /// A малая работа of the computer by the same rules (22 §6.7): in the capital first, then in the counties of the domain on
        /// the border of the realm, the centre before the wings. The treasury keeps its reserve. True when one was ordered; the
        /// caller decides whether the realm is in danger.
        /// </summary>
        public static bool AiOrder(World world, BalanceTables b, CharacterId ruler)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            if (Ground(b) is null || !world.Rulers.Contains(ruler) || UnderWay(world, ruler) >= b.Works.SmallWorksQueue)
            {
                return false;
            }

            RulerRow row = world.Rulers.Get(ruler);
            Fx free = row.Gold - (b.Works.SmallWorksAiReserveMd12 * Fx.Max(Fx.Zero, row.Md12));
            if (row.DebtStage != DebtStage.None || free <= Fx.Zero)
            {
                return false;
            }

            CountyId capital = WarQueries.Capital(world, ruler);
            if (AiOrderIn(world, b, ruler, capital, free))
            {
                return true;
            }

            var domain = new List<CountyId>();
            Mobilization.DomainCounties(world, ruler, domain);
            for (int i = 0; i < domain.Count; i++)
            {
                if (domain[i] != capital && OnBorder(world, domain[i]) && AiOrderIn(world, b, ruler, domain[i], free))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AiOrderIn(World world, BalanceTables b, CharacterId ruler, CountyId county, Fx free)
        {
            if (!world.Counties.Contains(county))
            {
                return false;
            }

            List<FieldWorkOption> options = Options(world, b, ruler, county);
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].Refusal == FieldWorkRefusal.None && Fx.FromInt(options[i].Cost) <= free)
                {
                    Order(world, b, ruler, county, options[i].Work, options[i].Col);
                    return true;
                }
            }

            return false;
        }

        /// <summary>The county borders a land of another realm (the order of the computer and of the advice: the capital, the border, the rest).</summary>
        public static bool OnBorder(World world, CountyId county)
        {
            if (world.Adjacency == null)
            {
                return false;
            }

            CharacterId top = WarQueries.TopLiege(world, Construction.CountyHolder(world, county));
            ReadOnlySpan<Map.CountyLink> links = world.Adjacency.Neighbours(county);
            for (int i = 0; i < links.Length; i++)
            {
                CharacterId h = Construction.CountyHolder(world, links[i].To);
                if (!h.IsNone && WarQueries.TopLiege(world, h) != top)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
