using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;

namespace MK.Sim.Roleplay
{
    /// <summary>One line of the «Летопись рода» (18 §11.4).</summary>
    public sealed class AnnalLine
    {
        /// <summary>Date.</summary>
        public GameDate Date { get; internal set; }

        /// <summary>Ruler of the player's line on that day.</summary>
        public CharacterId Ruler { get; internal set; }

        /// <summary>The person the line is about (None: the ruler).</summary>
        public CharacterId Person { get; internal set; }

        /// <summary>Text (Russian).</summary>
        public string TextRu { get; internal set; } = string.Empty;

        /// <summary>«Как было» (the choice the sources record).</summary>
        public bool AsHistory { get; internal set; }

        /// <summary>«Иначе, чем было»: the choice of a historical episode differs from the record.</summary>
        public bool Differs { get; internal set; }

        /// <summary>Weight 1–3 (which lines a ruler page keeps).</summary>
        public int Weight { get; internal set; } = 1;

        /// <summary>Source «Весть» (0: none).</summary>
        public ulong Event { get; internal set; }

        /// <summary>Reign number.</summary>
        public int Reign { get; internal set; }
    }

    /// <summary>A toast of <c>Advance</c> (18 §18.8 <c>rpToasts</c>).</summary>
    public sealed class RpToast
    {
        /// <summary>Date.</summary>
        public GameDate Date { get; internal set; }

        /// <summary>Kind: <c>memory</c>, <c>vow_milestone</c>, <c>refused</c>, <c>accepted</c>, <c>scheme</c>, <c>secret</c>, <c>breakdown</c>, <c>trait</c>, <c>request</c>, <c>occasion</c>.</summary>
        public string Kind { get; internal set; } = string.Empty;

        /// <summary>Text (Russian).</summary>
        public string TextRu { get; internal set; } = string.Empty;

        /// <summary>Person (None when none).</summary>
        public CharacterId Person { get; internal set; }

        /// <summary>Occasion action word (null when none).</summary>
        public string? Occasion { get; internal set; }

        /// <summary>The kind of the <see cref="PlotNote"/> this toast repeats: the host shows one of the two (АП7). Null for other toasts.</summary>
        public PlotNoteKind? Plot { get; internal set; }
    }

    /// <summary>What the player must hear about a scheme (20 §6.4 п. 6, АП7).</summary>
    public enum PlotNoteKind
    {
        /// <summary>A hostile scheme against the player's ruler was found.</summary>
        Found,

        /// <summary>A scheme of the player's ruler reached its midpoint and waits for his decision.</summary>
        Midpoint,
    }

    /// <summary>One such note, in the order it happened (not hashed).</summary>
    public readonly struct PlotNote
    {
        /// <summary>Creates a note.</summary>
        public PlotNote(GameDate date, PlotNoteKind kind, int scheme, int schemeKind, CharacterId owner, CharacterId target, bool byGuard)
        {
            Date = date;
            Kind = kind;
            Scheme = scheme;
            SchemeKind = schemeKind;
            Owner = owner;
            Target = target;
            ByGuard = byGuard;
        }

        /// <summary>Date.</summary>
        public GameDate Date { get; }

        /// <summary>Kind.</summary>
        public PlotNoteKind Kind { get; }

        /// <summary>Scheme id.</summary>
        public int Scheme { get; }

        /// <summary>Scheme kind (<see cref="SchemeKinds"/>).</summary>
        public int SchemeKind { get; }

        /// <summary>Whose scheme.</summary>
        public CharacterId Owner { get; }

        /// <summary>Its target.</summary>
        public CharacterId Target { get; }

        /// <summary>Found by the spymaster on «Беречь двор».</summary>
        public bool ByGuard { get; }
    }

    /// <summary>Counters of the role-play layer for the AC-RP metrics (18 §16; mk-sim report).</summary>
    public sealed class RpMetrics
    {
        /// <summary>Hostile and personal schemes started (all characters).</summary>
        public int SchemesStarted;

        /// <summary>Schemes that ended in success or failure (not abandoned).</summary>
        public int SchemesFinished;

        /// <summary>Schemes discovered.</summary>
        public int SchemesDiscovered;

        /// <summary>Schemes against the player's ruler started.</summary>
        public int SchemesAgainstPlayer;

        /// <summary>Hostile schemes against the player's ruler that were found (20 §6.4).</summary>
        public int AgainstPlayerDiscovered;

        /// <summary>Of which by the spymaster on «Беречь двор».</summary>
        public int FoundByGuard;

        /// <summary>Secrets the player's spymaster learned on «Искать тайны».</summary>
        public int SecretsFound;

        /// <summary>«Устранить» started.</summary>
        public int Eliminations;

        /// <summary>Bonds formed in play (not starting ones).</summary>
        public int BondsFormed;

        /// <summary>Breakdowns (Надрыв) of the player's ruler.</summary>
        public int Breakdowns;

        /// <summary>AI requests to the player (petition «Вести» fired).</summary>
        public int AiRequests;

        /// <summary>AI personal moves of any kind.</summary>
        public int AiMoves;

        /// <summary>Personal actions of the player (command 51).</summary>
        public int Interactions;

        /// <summary>Of which refused (outcome).</summary>
        public int InteractionsRefused;

        /// <summary>Court «Вести» fired by the director.</summary>
        public int CourtFired;

        /// <summary>Court «Вести» repeated inside a reign (must stay 0).</summary>
        public int Repeats;

        /// <summary>Director months checked and months it stayed silent.</summary>
        public int DirectorMonths;

        /// <summary>Months the director stayed silent though the gap allowed a «Весть».</summary>
        public int DirectorSilent;

        /// <summary>Memories added.</summary>
        public int MemoriesAdded;

        /// <summary>Monthly samples of the ruler's discord level (0..3).</summary>
        public readonly int[] StressLevels = new int[4];

        /// <summary>Highest discord of the player's ruler seen at a monthly tick.</summary>
        public int RulerStressMax;

        /// <summary>The first day a ruler of the player crossed a «Надрыв» threshold (default when never).</summary>
        public GameDate FirstBreak;

        /// <summary>Vow milestones taken.</summary>
        public int VowMilestones;

        /// <summary>Children whose adult traits manifested.</summary>
        public int Manifested;

        /// <summary>Court «Вести» fired per reign: (reign, template) in firing order.</summary>
        public List<KeyValuePair<int, ulong>> CourtByReign { get; } = new List<KeyValuePair<int, ulong>>();
    }

    /// <summary>
    /// By-product of the role-play layer (not hashed): chronicle lines, toasts for the host and metrics. Like the life log it is
    /// rebuilt exactly by replaying the journal from the start.
    /// </summary>
    public sealed class RpLog
    {
        /// <summary>Chronicle lines in date order.</summary>
        public List<AnnalLine> Annals { get; } = new List<AnnalLine>();

        /// <summary>Toasts in date order.</summary>
        public List<RpToast> Toasts { get; } = new List<RpToast>();

        /// <summary>Instances of role-play «Вести» fired (court and breaking), in order.</summary>
        public List<int> RpEvents { get; } = new List<int>();

        /// <summary>Notes about schemes for the autopause АП7, in date order.</summary>
        public List<PlotNote> Plots { get; } = new List<PlotNote>();

        /// <summary>Metrics.</summary>
        public RpMetrics Metrics { get; } = new RpMetrics();

        /// <summary>Adds a chronicle line.</summary>
        public void Annal(GameDate date, CharacterId ruler, CharacterId person, string text, bool asHistory, bool differs, int weight, ulong ev, int reign)
        {
            Annals.Add(new AnnalLine { Date = date, Ruler = ruler, Person = person, TextRu = text, AsHistory = asHistory, Differs = differs, Weight = weight, Event = ev, Reign = reign });
        }

        /// <summary>Adds a toast.</summary>
        public void Toast(GameDate date, string kind, string text, CharacterId person, string? occasion = null, PlotNoteKind? plot = null)
        {
            Toasts.Add(new RpToast { Date = date, Kind = kind, TextRu = text, Person = person, Occasion = occasion, Plot = plot });
        }
    }
}
