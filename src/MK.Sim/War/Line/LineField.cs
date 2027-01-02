using System;
using System.Collections.Generic;
using System.IO;
using MK.Sim.War;

namespace MK.Sim.War
{
    /// <summary>A tile of nature under a column (22 §3.1). The tile helps the defender.</summary>
    public sealed class LineTileDef
    {
        /// <summary>Index in <see cref="LineGround.Tiles"/> (the value of <see cref="LineState.Tiles"/>).</summary>
        public int Index { get; set; }

        /// <summary>Id (<c>hill</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Key of the drawing.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>«Место» of the defence.</summary>
        public int Place { get; set; }

        /// <summary>The Приём the tile opens (empty — none).</summary>
        public string OpensCard { get; set; } = string.Empty;

        /// <summary>Mask of the suits that get no arrow here.</summary>
        public uint NoArrowSuits { get; set; }

        /// <summary>True — neither side's listed suits get the arrow; false — only the attacker's.</summary>
        public bool NoArrowBoth { get; set; }

        /// <summary>Change of the Обстрел of both sides (Лес −1).</summary>
        public int Volley { get; set; }

        /// <summary>Mask of the suits of the attacker's main card that give the defence <see cref="ExtraPlace"/>.</summary>
        public uint ExtraSuits { get; set; }

        /// <summary>Extra «Место» against those suits.</summary>
        public int ExtraPlace { get; set; }

        /// <summary>Extra «Место» when the defence holds the river (<see cref="LineFieldFlags.RiverHeld"/>, 22 §15.1).</summary>
        public int HeldPlace { get; set; }

        /// <summary>Bits of the rounds in which the attacker rolls with a Дурной знак.</summary>
        public int AttackerBadSignRounds { get; set; }

        /// <summary>The Дурной знак applies only when the attacker came from the water (Берег).</summary>
        public bool OnlyFromWater { get; set; }
    }

    /// <summary>A work of man on a tile (22 §3.2): the малые работы, the walls of the buildings, the old walls, the camp, the bridge.</summary>
    public sealed class LineWorkDef
    {
        /// <summary>Index in <see cref="LineGround.Works"/> (the value of <see cref="LineState.Works"/>).</summary>
        public int Index { get; set; }

        /// <summary>Id (<c>ditch</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>Key of the drawing.</summary>
        public string Art { get; set; } = string.Empty;

        /// <summary>Mask of the tiles the work may stand on (0 — any tile).</summary>
        public uint OnTiles { get; set; }

        /// <summary>«Место» of the defence (of <see cref="SameAs"/> when set).</summary>
        public int Place { get; set; }

        /// <summary>«Тесно»: the attacker's «Числом» is at most this (0 — no cap).</summary>
        public int TightCap { get; set; }

        /// <summary>Bits of the rounds in which the defence rolls with a Благой знак.</summary>
        public int DefenderGoodSignRounds { get; set; }

        /// <summary>Mask of the suits that get no arrow here.</summary>
        public uint NoArrowSuits { get; set; }

        /// <summary>True — neither side's listed suits get the arrow.</summary>
        public bool NoArrowBoth { get; set; }

        /// <summary>Price in gold (field works; 0 — not bought).</summary>
        public int Cost { get; set; }

        /// <summary>Months of the work.</summary>
        public int Months { get; set; }

        /// <summary>True for a field work (the command of package 4).</summary>
        public bool FieldWork { get; set; }

        /// <summary>Number of tiles the work covers (Бург — 2).</summary>
        public int TileCount { get; set; } = 1;

        /// <summary>The work whose rules this one repeats (empty — its own).</summary>
        public string SameAs { get; set; } = string.Empty;

        /// <summary>The work this one replaces on its tile (empty — none).</summary>
        public string Replaces { get; set; } = string.Empty;

        /// <summary>Building line that gives the work (empty — none).</summary>
        public string FromBuildingLine { get; set; } = string.Empty;

        /// <summary>Level of the line.</summary>
        public int FromBuildingLevel { get; set; }

        /// <summary>Index of <see cref="FromBuildingLine"/> in <c>buildings.csv</c> (−1 — none; set when the rules are attached to the balance).</summary>
        public int FromLine { get; set; } = -1;

        /// <summary>A second line that gives the work (Бург: the burh within the walls of a town; empty — none).</summary>
        public string AlsoBuildingLine { get; set; } = string.Empty;

        /// <summary>Level of <see cref="AlsoBuildingLine"/>.</summary>
        public int AlsoBuildingLevel { get; set; }

        /// <summary>Index of <see cref="AlsoBuildingLine"/> in <c>buildings.csv</c> (−1 — none).</summary>
        public int AlsoLine { get; set; } = -1;

        /// <summary>Tag of a place that gives the work (<c>roman_walls</c>; empty — none).</summary>
        public string FromPlaceTag { get; set; } = string.Empty;

        /// <summary>Days an army must stand in the county for the work to appear (Вал стана; 0 — not so).</summary>
        public int FromCampDays { get; set; }

        /// <summary>Мост: the ford does not hinder the owner of the county.</summary>
        public bool OwnerIgnoresFord { get; set; }

        /// <summary>Мост: a foreign attacker gets «Тесно» with this cap instead of the Дурной знак (0 — not so).</summary>
        public int StrangerTightCap { get; set; }

        /// <summary>The work counts as a wall for «На стенах» (set from <c>battle.yaml → on_walls.works</c>, through <see cref="SameAs"/>).</summary>
        public bool Wall { get; set; }
    }

    /// <summary>A rule «a wing of the kind becomes another tile» of the field by terrain (22 §3.3: river, coast).</summary>
    public sealed class LineDeriveStep
    {
        /// <summary>The tile that appears.</summary>
        public int Tile { get; set; }

        /// <summary>The tile it replaces.</summary>
        public int Replaces { get; set; }

        /// <summary>Columns tried in order (2 — the right wing, 0 — the left).</summary>
        public int[] Order { get; set; } = Array.Empty<int>();
    }

    /// <summary>Tiles and works of <c>balance/ground.yaml</c> (22 §3, §10.3).</summary>
    public sealed class LineGround
    {
        /// <summary>Tiles of nature.</summary>
        public List<LineTileDef> Tiles { get; } = new List<LineTileDef>();

        /// <summary>Works of man.</summary>
        public List<LineWorkDef> Works { get; } = new List<LineWorkDef>();

        /// <summary>Most works on one field.</summary>
        public int WorksPerField { get; set; }

        /// <summary>Ids of <c>terrain.csv</c> by <c>CountyRow.Terrain</c> (set when the rules are attached to the balance; empty in a bare parse).</summary>
        public string[] TerrainIds { get; set; } = Array.Empty<string>();

        /// <summary>Cap of the «Место» of a tile with its work.</summary>
        public int PlaceCap { get; set; }

        /// <summary>Days after which an occupier owns the works (and razes the field works).</summary>
        public int OccupierDays { get; set; }

        /// <summary>Days a raid stalls a field work.</summary>
        public int RaidStallDays { get; set; }

        /// <summary>Terrain ids of the derived fields.</summary>
        public List<string> DeriveTerrains { get; } = new List<string>();

        /// <summary>Tiles of the derived fields, parallel to <see cref="DeriveTerrains"/>: left, centre, right.</summary>
        public List<int[]> DeriveTiles { get; } = new List<int[]>();

        /// <summary>The river rule of the derived fields.</summary>
        public LineDeriveStep DeriveRiver { get; set; } = new LineDeriveStep();

        /// <summary>The coast rule of the derived fields.</summary>
        public LineDeriveStep DeriveCoast { get; set; } = new LineDeriveStep();

        /// <summary>Index of a tile by id; −1 when unknown.</summary>
        public int TileIndex(string id)
        {
            for (int i = 0; i < Tiles.Count; i++)
            {
                if (string.Equals(Tiles[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Index of a work by id; −1 when unknown.</summary>
        public int WorkIndex(string id)
        {
            for (int i = 0; i < Works.Count; i++)
            {
                if (string.Equals(Works[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Resolves the building lines of the works to the rows of <c>buildings.csv</c>; an unknown line is a clear error.</summary>
        public void AttachBuildings(MK.Sim.Balance.BalanceTables balance)
        {
            if (balance is null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            for (int i = 0; i < Works.Count; i++)
            {
                Works[i].FromLine = Line(balance, Works[i], Works[i].FromBuildingLine);
                Works[i].AlsoLine = Line(balance, Works[i], Works[i].AlsoBuildingLine);
            }
        }

        private static int Line(MK.Sim.Balance.BalanceTables balance, LineWorkDef work, string id)
        {
            if (id.Length == 0)
            {
                return -1;
            }

            for (int i = 0; i < balance.Buildings.Count; i++)
            {
                if (string.Equals(balance.Buildings[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            throw new MK.Sim.Balance.BalanceLoadException("ground.yaml:0: works: work '" + work.Id + "': unknown building line '" + id + "'");
        }
    }

    /// <summary>
    /// What man has put on the field of a county (22 §3.2), gathered from the world by <c>FieldWorks.Sources</c>: the input of
    /// <see cref="LineField.Compose"/>, which is a pure function of it.
    /// </summary>
    public struct LineFieldSources
    {
        /// <summary>Bits of <see cref="LineGround.Works"/> given by buildings, by the place or by the camp.</summary>
        public uint Given;

        /// <summary>Column of the wall of the town (Старая, Залатанная); −1 — the rule: the centre, or a free wing.</summary>
        public int WallCol;

        /// <summary>First finished малая работа (−1 — none).</summary>
        public int Work0;

        /// <summary>Column of <see cref="Work0"/>.</summary>
        public int Col0;

        /// <summary>Second finished малая работа (−1 — none).</summary>
        public int Work1;

        /// <summary>Column of <see cref="Work1"/>.</summary>
        public int Col1;

        /// <summary>Nothing but nature.</summary>
        public static LineFieldSources None => new LineFieldSources { WallCol = -1, Work0 = -1, Work1 = -1 };
    }

    /// <summary>A field written by hand in <c>content/&lt;pack&gt;/fields.yaml</c> (22 §3.3): of a county or of a great battle.</summary>
    public sealed class LineFieldRecord
    {
        /// <summary>County id (<c>cty.winchester</c>) or battle id (<c>gb.ashdown_871</c>).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Tiles: left wing, centre, right wing — from the side of the defence.</summary>
        public int[] Tiles { get; set; } = Array.Empty<int>();

        /// <summary>Works given by the place itself, parallel to <see cref="Tiles"/> (−1 — none; empty — the record names none).</summary>
        public int[] Works { get; set; } = Array.Empty<int>();

        /// <summary>The feature of the place (may be empty).</summary>
        public string NoteRu { get; set; } = string.Empty;

        /// <summary>Source key of <c>content/sources.yaml</c>.</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Locus in the source (may be empty).</summary>
        public string Locus { get; set; } = string.Empty;

        /// <summary>Reliability letter.</summary>
        public string Rel { get; set; } = string.Empty;

        /// <summary>Review state (<c>ai_draft</c>).</summary>
        public string ReviewState { get; set; } = string.Empty;

        /// <summary>Author of the record.</summary>
        public string AuthoredBy { get; set; } = string.Empty;
    }

    /// <summary>The fields of a pack (<c>fields.yaml</c>, 22 §10.3). Content, not state: the world does not store a field.</summary>
    public sealed class LineFields
    {
        /// <summary>Fields of counties, in file order.</summary>
        public List<LineFieldRecord> Counties { get; } = new List<LineFieldRecord>();

        /// <summary>Fields of great battles, in file order.</summary>
        public List<LineFieldRecord> Battles { get; } = new List<LineFieldRecord>();

        /// <summary>The hand-written field of a county (null — the field is derived).</summary>
        public LineFieldRecord? OfCounty(string countyId) => Find(Counties, countyId);

        /// <summary>The field of a great battle (null — the battle has none).</summary>
        public LineFieldRecord? OfBattle(string battleId) => Find(Battles, battleId);

        private static LineFieldRecord? Find(List<LineFieldRecord> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.Ordinal))
                {
                    return list[i];
                }
            }

            return null;
        }
    }

    /// <summary>Why a work cannot stand on a tile (22 §3.2).</summary>
    public enum LineWorkRefusal
    {
        /// <summary>It can.</summary>
        None = 0,

        /// <summary>The tile is of the wrong kind.</summary>
        WrongTile = 1,

        /// <summary>The tile already has a work.</summary>
        Occupied = 2,

        /// <summary>The field already has the most works.</summary>
        FieldFull = 3,

        /// <summary>No such column or work.</summary>
        Unknown = 4,
    }

    /// <summary>
    /// The field of a battle (22 §3): three tiles and their works, pure functions of data. The tiles come from
    /// <c>fields.yaml</c> or from the terrain rule of <c>ground.yaml</c>; the works — from <see cref="Compose"/> (the world) or
    /// from the caller (the sandbox).
    /// </summary>
    public static class LineField
    {
        /// <summary>The value of <see cref="LineState.Works"/> for a tile without a work.</summary>
        public const byte NoWork = 255;

        /// <summary>File name of the fields of a pack.</summary>
        public const string FieldsFile = "fields.yaml";

        /// <summary>
        /// The field of a county from its data alone (22 §3.3): the tiles of the terrain, then the river, then the coast, then
        /// the wings swapped for an odd county number. No state, no dice. Returns false for a terrain the rule does not list.
        /// </summary>
        public static bool TryDerive(LineGround ground, string terrain, bool river, bool coast, int countyNumber, int[] tiles)
        {
            if (ground is null)
            {
                throw new ArgumentNullException(nameof(ground));
            }

            int at = ground.DeriveTerrains.IndexOf(terrain);
            if (at < 0 || tiles is null || tiles.Length < LineRules.MaxColumns)
            {
                return false;
            }

            Array.Copy(ground.DeriveTiles[at], tiles, LineRules.MaxColumns);
            if (river)
            {
                Step(ground.DeriveRiver, tiles);
            }

            if (coast)
            {
                Step(ground.DeriveCoast, tiles);
            }

            if ((countyNumber & 1) != 0)
            {
                int t = tiles[0];
                tiles[0] = tiles[LineRules.MaxColumns - 1];
                tiles[LineRules.MaxColumns - 1] = t;
            }

            return true;
        }

        /// <summary>
        /// The works of man on the field of a county (22 §3.2, rules 1 and 4), a pure function of the tiles and of what was built.
        /// At most <see cref="LineGround.WorksPerField"/> columns, one work in a column; who comes first:
        /// <list type="number">
        /// <item>Бург — the centre and the wing weaker by nature;</item>
        /// <item>the wall of the town (Залатанная) in its column, Вал — in the centre, or, while there is room, in the weaker free
        /// wing when a малая работа already stands in the centre;</item>
        /// <item>the finished малые работы, the first slot first;</item>
        /// <item>Старая стена, then Мост on the first free ford.</item>
        /// </list>
        /// A work that found no room is not on the field; nothing is taken from the county. Вал стана puts all but the bridge aside:
        /// in its camp the host stands behind its own wall.
        /// </summary>
        public static void Compose(LineGround ground, byte[] tiles, in LineFieldSources from, byte[] works)
        {
            if (ground is null || tiles is null || works is null)
            {
                throw new ArgumentNullException(ground is null ? nameof(ground) : tiles is null ? nameof(tiles) : nameof(works));
            }

            for (int i = 0; i < works.Length; i++)
            {
                works[i] = NoWork;
            }

            const int Centre = LineRules.MaxColumns / 2;
            int camp = -1;
            int burh = -1;
            int rampart = -1;
            int patched = -1;
            int old = -1;
            int bridge = -1;
            for (int i = 0; i < ground.Works.Count && i < 32; i++)
            {
                if ((from.Given & (1u << i)) == 0)
                {
                    continue;
                }

                LineWorkDef d = ground.Works[i];
                if (d.FromCampDays > 0)
                {
                    camp = i;
                }
                else if (d.TileCount > 1)
                {
                    burh = i;
                }
                else if (d.Replaces.Length != 0)
                {
                    patched = i;
                }
                else if (d.FromPlaceTag.Length != 0)
                {
                    old = i;
                }
                else if (d.OwnerIgnoresFord || d.StrangerTightCap > 0)
                {
                    bridge = i;
                }
                else if (d.FromBuildingLine.Length != 0)
                {
                    rampart = i;
                }
            }

            int left = ground.WorksPerField;
            bool field0 = from.Work0 >= 0 && camp < 0;
            bool field1 = from.Work1 >= 0 && camp < 0;
            if (camp >= 0)
            {
                Put(ground, tiles, works, camp, Centre, true, ref left);
            }
            else if (burh >= 0)
            {
                Put(ground, tiles, works, burh, Centre, true, ref left);
                for (int n = 1; n < ground.Works[burh].TileCount; n++)
                {
                    Put(ground, tiles, works, burh, -1, true, ref left);
                }
            }
            else
            {
                if (patched >= 0)
                {
                    PutWall(ground, tiles, works, patched, from.WallCol, from, field0, field1, ref left);
                }

                if (rampart >= 0)
                {
                    PutWall(ground, tiles, works, rampart, -1, from, field0, field1, ref left);
                }
            }

            if (field0)
            {
                Put(ground, tiles, works, from.Work0, from.Col0, false, ref left);
            }

            if (field1)
            {
                Put(ground, tiles, works, from.Work1, from.Col1, false, ref left);
            }

            if (camp < 0 && burh < 0 && patched < 0 && old >= 0)
            {
                Put(ground, tiles, works, old, from.WallCol < 0 ? Centre : from.WallCol, false, ref left);
            }

            for (int c = 0; bridge >= 0 && c < works.Length; c++)
            {
                if (Put(ground, tiles, works, bridge, c, false, ref left))
                {
                    break;
                }
            }
        }

        // A wall of a building: its own column; without one — the centre, unless a малая работа stands there and a wing is still
        // free for the wall within the limit of the field.
        private static void PutWall(LineGround ground, byte[] tiles, byte[] works, int work, int col, in LineFieldSources from, bool field0, bool field1, ref int left)
        {
            const int Centre = LineRules.MaxColumns / 2;
            if (col < 0)
            {
                int mine = (field0 ? 1 : 0) + (field1 ? 1 : 0);
                bool taken = (field0 && from.Col0 == Centre) || (field1 && from.Col1 == Centre);
                if (taken && mine < left)
                {
                    int wing = WeakerWing(ground, tiles, works, work, field0 ? from.Col0 : -1, field1 ? from.Col1 : -1);
                    if (wing >= 0)
                    {
                        Put(ground, tiles, works, work, wing, false, ref left);
                        return;
                    }
                }

                col = Centre;
            }

            Put(ground, tiles, works, work, col, true, ref left);
        }

        // Puts the work on the column; −1, or a column it may not stand on with `orWing` — on the weaker free wing.
        private static bool Put(LineGround ground, byte[] tiles, byte[] works, int work, int col, bool orWing, ref int left)
        {
            if (left <= 0)
            {
                return false;
            }

            if (!Free(ground, tiles, works, work, col))
            {
                col = orWing ? WeakerWing(ground, tiles, works, work, -1, -1) : -1;
                if (col < 0)
                {
                    return false;
                }
            }

            works[col] = (byte)work;
            left--;
            return true;
        }

        private static bool Free(LineGround ground, byte[] tiles, byte[] works, int work, int col)
        {
            if (col < 0 || col >= works.Length || work < 0 || work >= ground.Works.Count || works[col] != NoWork || tiles[col] >= ground.Tiles.Count)
            {
                return false;
            }

            uint on = Rule(ground, ground.Works[work]).OnTiles;
            return on == 0 || (on & (1u << tiles[col])) != 0;
        }

        // «То крыло, что слабее по природе» (22 §3.2 rule 4): less «Место», then no other help of the tile, then the left one.
        private static int WeakerWing(LineGround ground, byte[] tiles, byte[] works, int work, int not0, int not1)
        {
            int best = -1;
            int bestWorth = int.MaxValue;
            for (int c = 0; c < works.Length; c += LineRules.MaxColumns - 1)
            {
                if (c == not0 || c == not1 || !Free(ground, tiles, works, work, c))
                {
                    continue;
                }

                LineTileDef t = ground.Tiles[tiles[c]];
                int worth = (2 * t.Place) + (t.ExtraPlace > 0 || (t.AttackerBadSignRounds != 0 && !t.OnlyFromWater) ? 1 : 0);
                if (worth < bestWorth)
                {
                    best = c;
                    bestWorth = worth;
                }
            }

            return best;
        }

        /// <summary>
        /// Checks that work <paramref name="work"/> may be put on column <paramref name="col"/> of a field (22 §3.2 rule 1):
        /// the kind of the tile, one work per tile, at most <see cref="LineGround.WorksPerField"/> on the field. A work that
        /// replaces the one standing there (Залатанная стена over Старая стена) is allowed.
        /// </summary>
        public static LineWorkRefusal CheckWork(LineGround ground, byte[] tiles, byte[] works, int work, int col)
        {
            if (ground is null)
            {
                throw new ArgumentNullException(nameof(ground));
            }

            if (tiles is null || works is null || col < 0 || col >= tiles.Length || col >= works.Length || work < 0 || work >= ground.Works.Count || tiles[col] >= ground.Tiles.Count)
            {
                return LineWorkRefusal.Unknown;
            }

            LineWorkDef def = ground.Works[work];
            LineWorkDef rule = Rule(ground, def);
            if (rule.OnTiles != 0 && (rule.OnTiles & (1u << tiles[col])) == 0)
            {
                return LineWorkRefusal.WrongTile;
            }

            bool replaces = works[col] != NoWork && def.Replaces.Length != 0 && ground.Works[works[col]].Id == def.Replaces;
            if (works[col] != NoWork && !replaces)
            {
                return LineWorkRefusal.Occupied;
            }

            int count = 0;
            for (int i = 0; i < works.Length; i++)
            {
                count += works[i] != NoWork ? 1 : 0;
            }

            return count >= ground.WorksPerField && !replaces ? LineWorkRefusal.FieldFull : LineWorkRefusal.None;
        }

        /// <summary>The work whose numbers <paramref name="work"/> uses: itself, or the one named by <see cref="LineWorkDef.SameAs"/>.</summary>
        public static LineWorkDef Rule(LineGround ground, LineWorkDef work)
        {
            if (ground is null)
            {
                throw new ArgumentNullException(nameof(ground));
            }

            if (work is null)
            {
                throw new ArgumentNullException(nameof(work));
            }

            if (work.SameAs.Length == 0)
            {
                return work;
            }

            int i = ground.WorkIndex(work.SameAs);
            return i < 0 ? work : ground.Works[i];
        }

        private static void Step(LineDeriveStep step, int[] tiles)
        {
            for (int i = 0; i < step.Order.Length; i++)
            {
                int col = step.Order[i];
                if (tiles[col] == step.Replaces)
                {
                    tiles[col] = step.Tile;
                    return;
                }
            }
        }
    }
}

namespace MK.Sim.Balance
{
    /// <summary>Loader of <c>balance/ground.yaml</c> and of <c>content/&lt;pack&gt;/fields.yaml</c> (22 §10.3).</summary>
    public static partial class BalanceLoader
    {
        private static readonly string[] WingKeys = { "left", "centre", "right" };

        /// <summary>
        /// Loads <c>fields.yaml</c> of a pack directory; an empty set when the pack has no such file. Tile ids are resolved
        /// against <paramref name="ground"/>; a malformed record is a <see cref="BalanceLoadException"/> with file and line.
        /// </summary>
        public static LineFields LoadFields(string packDirectory, LineGround ground)
        {
            string path = Path.Combine(packDirectory, LineField.FieldsFile);
            return File.Exists(path) ? ParseFields(File.ReadAllText(path), LineField.FieldsFile, ground) : new LineFields();
        }

        /// <summary>Parses the text of <c>fields.yaml</c>.</summary>
        public static LineFields ParseFields(string yaml, string file, LineGround ground)
        {
            if (ground is null)
            {
                throw new ArgumentNullException(nameof(ground));
            }

            Map root = Root(yaml, file);
            if (root.Str("schema") != "mk.content.fields/1")
            {
                throw root.Error("schema", "expected 'mk.content.fields/1'");
            }

            var fields = new LineFields();
            foreach (Map f in root.List("fields"))
            {
                LineFieldRecord rec = FieldRecord(f, "county", "cty.", ground);
                if (fields.OfCounty(rec.Id) != null)
                {
                    throw f.Error("county", "duplicate field of '" + rec.Id + "'");
                }

                fields.Counties.Add(rec);
            }

            if (root.Has("battles"))
            {
                foreach (Map b in root.List("battles"))
                {
                    LineFieldRecord rec = FieldRecord(b, "id", "gb.", ground);
                    if (fields.OfBattle(rec.Id) != null)
                    {
                        throw b.Error("id", "duplicate field of '" + rec.Id + "'");
                    }

                    fields.Battles.Add(rec);
                }
            }

            root.Done();
            return fields;
        }

        private static LineFieldRecord FieldRecord(Map m, string idKey, string prefix, LineGround ground)
        {
            var rec = new LineFieldRecord { Id = m.Str(idKey) };
            if (!rec.Id.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw m.Error(idKey, "expected an id that starts with '" + prefix + "'");
            }

            string[] tiles = m.Strs("tiles");
            if (tiles.Length != LineRules.MaxColumns)
            {
                throw m.Error("tiles", "expected " + LineRules.MaxColumns + " tiles (left wing, centre, right wing), got " + tiles.Length);
            }

            rec.Tiles = new int[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                rec.Tiles[i] = ground.TileIndex(tiles[i]);
                if (rec.Tiles[i] < 0)
                {
                    throw m.Error("tiles", "unknown tile '" + tiles[i] + "' (not in " + GroundFile + ")");
                }
            }

            if (m.Has("works"))
            {
                string[] works = m.Strs("works");
                if (works.Length != LineRules.MaxColumns)
                {
                    throw m.Error("works", "expected " + LineRules.MaxColumns + " works (left wing, centre, right wing), got " + works.Length);
                }

                rec.Works = new int[works.Length];
                for (int i = 0; i < works.Length; i++)
                {
                    rec.Works[i] = works[i] == "none" ? -1 : ground.WorkIndex(works[i]);
                    if (works[i] == "none")
                    {
                        continue;
                    }

                    // A county is given its old wall by the place; the rest of its works stand in the state of the world.
                    LineWorkDef? w = rec.Works[i] < 0 ? null : ground.Works[rec.Works[i]];
                    if (w == null || (w.FromPlaceTag.Length == 0 && (prefix != "gb." || w.FromCampDays == 0)))
                    {
                        throw m.Error("works", "'" + works[i] + "' is not a work a place can give here (" + GroundFile + ": from_place_tag" + (prefix == "gb." ? ", from_camp_days)" : ")"));
                    }
                }
            }

            rec.NoteRu = m.Has("note_ru") ? m.Str("note_ru") : string.Empty;
            rec.Source = m.Str("source");
            if (!rec.Source.StartsWith("src.", StringComparison.Ordinal))
            {
                throw m.Error("source", "expected a key of content/sources.yaml (src.…)");
            }

            rec.Locus = m.Has("locus") ? m.Str("locus") : string.Empty;
            rec.Rel = m.Str("rel");
            if (rec.Rel != "A" && rec.Rel != "B" && rec.Rel != "C")
            {
                throw m.Error("rel", "expected A, B or C");
            }

            Map review = m.Sub("review");
            rec.ReviewState = review.Str("state");
            rec.AuthoredBy = review.Str("authored_by");
            review.Done();
            m.Done();
            return rec;
        }

        private static LineGround ParseGround(string yaml, LineRules rules)
        {
            Map root = Root(yaml, GroundFile);
            if (root.Str("schema") != "mk.balance.ground/1")
            {
                throw root.Error("schema", "expected 'mk.balance.ground/1'");
            }

            root.Str("owner");
            root.Str("status");
            var g = new LineGround();
            foreach (Map t in root.List("tiles"))
            {
                var d = new LineTileDef { Index = g.Tiles.Count, Id = t.Str("id"), NameRu = t.Str("name_ru"), Place = t.Int("place", 0, 10), Art = t.Str("art") };
                if (g.TileIndex(d.Id) >= 0)
                {
                    throw t.Error("id", "duplicate tile '" + d.Id + "'");
                }

                d.OpensCard = t.Has("opens_card") ? t.Str("opens_card") : string.Empty;
                if (t.Has("no_arrow_for"))
                {
                    d.NoArrowSuits = SuitMask(t, rules, "no_arrow_for", t.Strs("no_arrow_for"));
                    d.NoArrowBoth = ArrowSide(t);
                }

                d.Volley = t.Has("volley") ? t.Int("volley", -10, 10) : 0;
                if (t.Has("extra_vs_main"))
                {
                    Map e = t.Sub("extra_vs_main");
                    d.ExtraSuits = SuitMask(e, rules, "suits", e.Strs("suits"));
                    d.ExtraPlace = e.Int("place", 0, 10);
                    e.Done();
                }

                d.HeldPlace = t.Has("held_place") ? t.Int("held_place", 0, 10) : 0;
                d.AttackerBadSignRounds = t.Has("attacker_bad_sign_rounds") ? RoundMask(t, rules, "attacker_bad_sign_rounds") : 0;
                if (t.Has("only_if"))
                {
                    if (t.Str("only_if") != "from_water")
                    {
                        throw t.Error("only_if", "expected 'from_water'");
                    }

                    d.OnlyFromWater = true;
                }

                t.Done();
                g.Tiles.Add(d);
            }

            if (g.Tiles.Count == 0 || g.Tiles.Count > 32)
            {
                throw root.Error("tiles", "expected 1…32 tiles");
            }

            foreach (Map w in root.List("works"))
            {
                var d = new LineWorkDef { Index = g.Works.Count, Id = w.Str("id"), NameRu = w.Str("name_ru"), Art = w.Str("art") };
                if (g.WorkIndex(d.Id) >= 0)
                {
                    throw w.Error("id", "duplicate work '" + d.Id + "'");
                }

                if (w.Has("on"))
                {
                    foreach (string id in w.Strs("on"))
                    {
                        int ti = g.TileIndex(id);
                        if (ti < 0)
                        {
                            throw w.Error("on", "unknown tile '" + id + "'");
                        }

                        d.OnTiles |= 1u << ti;
                    }
                }

                d.Place = w.Has("place") ? w.Int("place", 0, 10) : 0;
                d.TightCap = w.Has("tight_cap") ? w.Int("tight_cap", 1, 20) : 0;
                d.DefenderGoodSignRounds = w.Has("defender_good_sign_rounds") ? RoundMask(w, rules, "defender_good_sign_rounds") : 0;
                if (w.Has("no_arrow_for"))
                {
                    d.NoArrowSuits = SuitMask(w, rules, "no_arrow_for", w.Strs("no_arrow_for"));
                    d.NoArrowBoth = ArrowSide(w);
                }

                d.Cost = w.Has("cost") ? w.Int("cost", 0, 100000) : 0;
                d.Months = w.Has("months") ? w.Int("months", 0, 1200) : 0;
                if (w.Has("kind"))
                {
                    if (w.Str("kind") != "field_work")
                    {
                        throw w.Error("kind", "expected 'field_work'");
                    }

                    d.FieldWork = true;
                }

                d.TileCount = w.Has("tiles") ? w.Int("tiles", 1, LineRules.MaxColumns) : 1;
                d.SameAs = w.Has("same_as") ? w.Str("same_as") : string.Empty;
                d.Replaces = w.Has("replaces") ? w.Str("replaces") : string.Empty;
                if (w.Has("from_building"))
                {
                    Map fb = w.Sub("from_building");
                    d.FromBuildingLine = fb.Str("line");
                    d.FromBuildingLevel = fb.Int("level", 1, 4);
                    fb.Done();
                }

                if (w.Has("also_from"))
                {
                    Map fb = w.Sub("also_from");
                    d.AlsoBuildingLine = fb.Str("line");
                    d.AlsoBuildingLevel = fb.Int("level", 1, 4);
                    fb.Done();
                }

                d.FromPlaceTag = w.Has("from_place_tag") ? w.Str("from_place_tag") : string.Empty;
                if (d.FromPlaceTag.Length != 0 && d.FromPlaceTag != "roman_walls")
                {
                    throw w.Error("from_place_tag", "expected 'roman_walls'");
                }

                d.FromCampDays = w.Has("from_camp_days") ? w.Int("from_camp_days", 1, 3650) : 0;
                d.OwnerIgnoresFord = w.Has("owner_ignores_ford") && w.Bool("owner_ignores_ford");
                d.StrangerTightCap = w.Has("stranger_tight_cap") ? w.Int("stranger_tight_cap", 1, 20) : 0;
                if (d.FieldWork && (d.Months < 1 || d.Months > 120))
                {
                    throw w.Error("months", "a field work takes 1…120 months");
                }

                w.Done();
                g.Works.Add(d);
            }

            if (g.Works.Count > 32)
            {
                throw root.Error("works", "at most 32 works");
            }

            foreach (LineWorkDef d in g.Works)
            {
                string at = GroundFile + ":0: works: work '" + d.Id + "': ";
                if (d.SameAs.Length != 0)
                {
                    int same = g.WorkIndex(d.SameAs);
                    if (same < 0 || g.Works[same].SameAs.Length != 0 || same == d.Index)
                    {
                        throw new BalanceLoadException(at + "same_as: '" + d.SameAs + "' is not a work with its own rules");
                    }
                }

                if (d.Replaces.Length != 0 && g.WorkIndex(d.Replaces) < 0)
                {
                    throw new BalanceLoadException(at + "replaces: unknown work '" + d.Replaces + "'");
                }
            }

            foreach (string id in rules.OnWallsWorks)
            {
                foreach (LineWorkDef d in g.Works)
                {
                    d.Wall |= d.Id == id || d.SameAs == id;
                }
            }

            Map limits = root.Sub("limits");
            g.WorksPerField = limits.Int("works_per_field", 0, LineRules.MaxColumns);
            g.PlaceCap = limits.Int("place_cap", 0, 20);
            g.OccupierDays = limits.Int("occupier_days", 0, 3650);
            g.RaidStallDays = limits.Int("raid_stall_days", 0, 3650);
            limits.Done();

            Map derive = root.Sub("derive");
            foreach (string terrain in derive.Keys())
            {
                string[] ids = derive.Strs(terrain);
                if (ids.Length != LineRules.MaxColumns)
                {
                    throw derive.Error(terrain, "expected " + LineRules.MaxColumns + " tiles");
                }

                var tiles = new int[ids.Length];
                for (int i = 0; i < ids.Length; i++)
                {
                    tiles[i] = g.TileIndex(ids[i]);
                    if (tiles[i] < 0)
                    {
                        throw derive.Error(terrain, "unknown tile '" + ids[i] + "'");
                    }
                }

                g.DeriveTerrains.Add(terrain);
                g.DeriveTiles.Add(tiles);
            }

            derive.Done();
            g.DeriveRiver = DeriveStep(root.Sub("derive_river"), g);
            g.DeriveCoast = DeriveStep(root.Sub("derive_coast"), g);
            root.Done();
            return g;
        }

        private static LineDeriveStep DeriveStep(Map m, LineGround g)
        {
            var step = new LineDeriveStep { Tile = g.TileIndex(m.Str("tile")), Replaces = g.TileIndex(m.Str("replaces")) };
            if (step.Tile < 0 || step.Replaces < 0)
            {
                throw m.Error(step.Tile < 0 ? "tile" : "replaces", "unknown tile");
            }

            string[] order = m.Strs("order");
            step.Order = new int[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                step.Order[i] = Array.IndexOf(WingKeys, order[i]);
                if (step.Order[i] < 0)
                {
                    throw m.Error("order", "expected left, centre or right, got '" + order[i] + "'");
                }
            }

            m.Done();
            return step;
        }

        private static bool ArrowSide(Map m)
        {
            string side = m.Str("no_arrow_side");
            return side == "both" || (side == "attacker" ? false : throw m.Error("no_arrow_side", "expected attacker or both"));
        }

        private static int RoundMask(Map m, LineRules rules, string key)
        {
            int mask = 0;
            foreach (string id in m.Strs(key))
            {
                int ri = rules.RoundIndex(id);
                if (ri < 0)
                {
                    throw m.Error(key, "unknown round '" + id + "'");
                }

                mask |= 1 << ri;
            }

            return mask;
        }
    }
}
