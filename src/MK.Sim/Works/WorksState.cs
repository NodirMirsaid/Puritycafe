using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.State;

namespace MK.Sim.Works
{
    /// <summary>Kind of a construction project.</summary>
    public enum ProjectKind : byte
    {
        /// <summary>Next level of a building line in a holding (StartConstruction, 31).</summary>
        Build = 0,

        /// <summary>A new holding on a free site (FoundHolding, 33).</summary>
        Found = 1,
    }

    /// <summary>Why a project did not advance in the last realm pulse (16 §1.6.4; grey hammer on the map).</summary>
    public enum StallReason : byte
    {
        /// <summary>Advancing.</summary>
        None = 0,

        /// <summary>Treasury below the monthly payment (16 §1.6.1).</summary>
        Gold = 1,

        /// <summary>County raided in the last 90 days.</summary>
        Raid = 2,

        /// <summary>County besieged or occupied.</summary>
        Siege = 3,

        /// <summary>Debt stage «Долг» or worse (11 §8.1).</summary>
        Debt = 4,

        /// <summary>Not started yet (the first payment is due at the next realm pulse).</summary>
        Waiting = 5,
    }

    /// <summary>
    /// One construction project (16 §1.6, §1.7): the target, the price, the deposit paid at the command and equal monthly
    /// payments. The payer is resolved every month (the holder of the holding's domain: a project passes to a new holder).
    /// </summary>
    public struct BuildProject
    {
        /// <summary>Creation number (total order of projects; never reused).</summary>
        public int Id;

        /// <summary>Kind.</summary>
        public ProjectKind Kind;

        /// <summary>Target holding (<see cref="ProjectKind.Build"/>); none for a founding until it completes.</summary>
        public HoldingId Holding;

        /// <summary>County of the holding or of the site.</summary>
        public CountyId County;

        /// <summary>Site index + 1 in <see cref="World.Sites"/> (founding; 0 otherwise).</summary>
        public ushort Site;

        /// <summary>Building line (<c>buildings.csv</c> index; 0 for a founding).</summary>
        public byte Line;

        /// <summary>Target level (1..4; 0 for a founding).</summary>
        public byte Level;

        /// <summary>Holding kind of a founding.</summary>
        public HoldingKind FoundKind;

        /// <summary>Price (rounded to whole gold).</summary>
        public Fx Price;

        /// <summary>Gold paid so far (deposit + payments).</summary>
        public Fx Paid;

        /// <summary>Monthly payment.</summary>
        public Fx Monthly;

        /// <summary>Paid months still due.</summary>
        public byte MonthsLeft;

        /// <summary>Months of the build time.</summary>
        public byte MonthsTotal;

        /// <summary>State after the last pulse.</summary>
        public StallReason Stall;

        /// <summary>Who started it.</summary>
        public CharacterId StartedBy;

        /// <summary>Day of the command.</summary>
        public GameDate StartedOn;

        /// <summary>Packed target building <c>(line &lt;&lt; 8) | level</c>.</summary>
        public readonly ushort Building => HoldingRow.PackBuilding(Line, Level);

        /// <summary>Appends the project to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Id);
            hash.Append((byte)Kind);
            hash.Append(Holding.Packed);
            hash.Append(County.Packed);
            hash.Append(Site);
            hash.Append(Line);
            hash.Append(Level);
            hash.Append((byte)FoundKind);
            hash.Append(Price);
            hash.Append(Paid);
            hash.Append(Monthly);
            hash.Append(MonthsLeft);
            hash.Append(MonthsTotal);
            hash.Append((byte)Stall);
            hash.Append(StartedBy.Packed);
            hash.Append(StartedOn);
        }
    }

    /// <summary>A planned construction (16 §1.7 «План»): starts by itself when a queue place and the deposit are there.</summary>
    public struct PlanEntry
    {
        /// <summary>Realm.</summary>
        public CharacterId Ruler;

        /// <summary>Holding.</summary>
        public HoldingId Holding;

        /// <summary>Building line.</summary>
        public byte Line;

        /// <summary>Appends the entry to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Ruler.Packed);
            hash.Append(Holding.Packed);
            hash.Append(Line);
        }
    }

    /// <summary>
    /// Construction and innovation state (play/sim-build, hashed with tag 13): projects in creation order, plans, and the progress
    /// of the slice innovations of the tracked cultures (16 §1.5). Holding sites and burh hides live on <see cref="HoldingRow"/>,
    /// automation flags on <see cref="RulerRow"/> / <see cref="CountyRow"/>, the council on <see cref="RulerRow"/>.
    /// </summary>
    public sealed class WorksState
    {
        /// <summary>
        /// Journal of the малые работы (ordered, finished, cancelled, razed), oldest first. Not hashed: a record for the host and
        /// the reports, no rule reads it.
        /// </summary>
        public List<FieldWorkEvent> FieldLog { get; } = new List<FieldWorkEvent>();

        private Fx[] _progress = Array.Empty<Fx>();
        private GameDate[] _discovered = Array.Empty<GameDate>();
        private ushort[] _cultures = Array.Empty<ushort>();
        private int _innovations;

        /// <summary>Projects in creation order.</summary>
        public List<BuildProject> Projects { get; } = new List<BuildProject>(32);

        /// <summary>Plans in insertion order.</summary>
        public List<PlanEntry> Plans { get; } = new List<PlanEntry>(8);

        /// <summary>Next project id.</summary>
        public int NextProjectId { get; set; } = 1;

        /// <summary>True once the innovation table was laid out (<see cref="InitInnovations"/>).</summary>
        public bool InnovationsReady { get; private set; }

        /// <summary>True once the councils were filled for the first time (<see cref="WorksSystem.Setup"/>).</summary>
        public bool CouncilsReady { get; set; }

        /// <summary>Number of tracked cultures.</summary>
        public int TrackedCultures => _cultures.Length;

        /// <summary>Number of innovations.</summary>
        public int InnovationCount => _innovations;

        /// <summary>Culture index (as on <see cref="CountyRow.Culture"/>) of tracked culture <paramref name="i"/>.</summary>
        public ushort TrackedCulture(int i) => _cultures[i];

        /// <summary>Lays out the progress table: <paramref name="cultures"/> × <paramref name="table"/> with the start values.</summary>
        public void InitInnovations(ushort[] cultures, InnovationTable table)
        {
            if (cultures is null || table is null)
            {
                throw new ArgumentNullException(cultures is null ? nameof(cultures) : nameof(table));
            }

            _cultures = (ushort[])cultures.Clone();
            _innovations = table.Defs.Count;
            _progress = new Fx[_cultures.Length * _innovations];
            _discovered = new GameDate[_progress.Length];
            for (int c = 0; c < _cultures.Length; c++)
            {
                for (int i = 0; i < _innovations; i++)
                {
                    _progress[(c * _innovations) + i] = table.Defs[i].Start;
                }
            }

            InnovationsReady = true;
        }

        /// <summary>Tracked slot of culture <paramref name="culture"/>, or −1.</summary>
        public int TrackedIndex(int culture)
        {
            for (int i = 0; i < _cultures.Length; i++)
            {
                if (_cultures[i] == culture)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Progress (0..100) of innovation <paramref name="innovation"/> in tracked culture slot <paramref name="tracked"/>.</summary>
        public ref Fx Progress(int tracked, int innovation) => ref _progress[(tracked * _innovations) + innovation];

        /// <summary>Day the innovation was discovered in play (default when known from the start or not yet).</summary>
        public ref GameDate DiscoveredOn(int tracked, int innovation) => ref _discovered[(tracked * _innovations) + innovation];

        /// <summary>Number of active projects whose county is <paramref name="county"/> and kind is a founding.</summary>
        public int FoundingsIn(CountyId county)
        {
            int n = 0;
            for (int i = 0; i < Projects.Count; i++)
            {
                if (Projects[i].Kind == ProjectKind.Found && Projects[i].County == county)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Index of the project building in <paramref name="holding"/>, or −1.</summary>
        public int ProjectIn(HoldingId holding)
        {
            for (int i = 0; i < Projects.Count; i++)
            {
                if (Projects[i].Kind == ProjectKind.Build && Projects[i].Holding == holding)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Index of the project on line <paramref name="line"/> in <paramref name="holding"/>, or −1.</summary>
        public int ProjectOf(HoldingId holding, int line)
        {
            for (int i = 0; i < Projects.Count; i++)
            {
                if (Projects[i].Kind == ProjectKind.Build && Projects[i].Holding == holding && Projects[i].Line == line)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Appends the state to a hash: projects, next id, plans, innovation table.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(Projects.Count);
            for (int i = 0; i < Projects.Count; i++)
            {
                Projects[i].AppendTo(hash);
            }

            hash.Append(NextProjectId);
            hash.Append(Plans.Count);
            for (int i = 0; i < Plans.Count; i++)
            {
                Plans[i].AppendTo(hash);
            }

            hash.Append(InnovationsReady);
            hash.Append(CouncilsReady);
            hash.Append(_cultures.Length);
            for (int i = 0; i < _cultures.Length; i++)
            {
                hash.Append(_cultures[i]);
            }

            hash.Append(_innovations);
            for (int i = 0; i < _progress.Length; i++)
            {
                hash.Append(_progress[i]);
                hash.Append(_discovered[i]);
            }
        }
    }
}
