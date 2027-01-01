using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Commands;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.War;

namespace MK.Tools.Sim;

/// <summary>
/// A deterministic bot for the player's choices in long runs (--autoplay): it acts only through the command bus, so its
/// runs replay from the journal like a human session. It answers every «Весть» of the player with the first open option
/// (or by the role-play mode of --rp-bot, 18 §14.9), takes the first «Зарок» on offer, makes one personal action every three
/// months and,
/// each 1 January, asks the «Сваха» for a bride or groom for the player and the first heirs who are adult and unmarried
/// (the first recommended candidate who would agree). That is enough to keep a line alive for centuries; it does not
/// play the economy (the AI of the realm does not run for the player either), and plays wars only when a behaviour of
/// <c>--player-war</c> is given (23 §6.6): <c>none</c> never calls the banners, <c>all</c> calls «всех» on the second day of a
/// war and again whenever the game offers it, and leaves the battles to the commander, <c>lazy</c> calls at once and plays
/// every battle on the table with the line of the commander and no Наказ at all, <c>late30</c> calls on the thirtieth day,
/// <c>near</c> is <c>all</c> that calls only «ближних» (the shires within <c>muster.near_days</c> of the muster point).
/// All of them lead the armies the same way (the priorities of the computer, by commands) and, but <c>none</c>, raise the
/// levy of the land against a band that is seen. The bot calls in a war only — the right to call when the Great Army is
/// near (Повод <c>threat</c>) it does not use — and sends its armies home the day it has no war (23 §2.1: nobody does it
/// for the player).
/// </summary>
internal enum PlayerWar
{
    /// <summary>The bot does not play wars (the old --autoplay).</summary>
    Off = 0,

    /// <summary>Never calls the banners.</summary>
    None = 1,

    /// <summary>«Созвать всех» on the second day of a war; the commander plays the battles.</summary>
    All = 2,

    /// <summary>Calls at once; every battle on the table, without a Наказ.</summary>
    Lazy = 3,

    /// <summary>Calls on the thirtieth day of a war.</summary>
    Late30 = 4,

    /// <summary>«Созвать ближних» on the second day of a war and whenever the game offers it; never «всех».</summary>
    Near = 5,
}

internal sealed class AutoPlayer
{
    private const int HeirsToMarry = 3;
    private const int OrdersEveryDays = 5;

    private readonly PlayerWar _war;
    private readonly Dictionary<ulong, GameDate> _warSeen = new Dictionary<ulong, GameDate>();
    private readonly HashSet<string> _levyAsked = new HashSet<string>();
    private readonly List<MusterPlanRow> _nearPlan = new List<MusterPlanRow>();
    private int _nearFull;
    private readonly Pathfinder _path = new Pathfinder();
    private CharacterId _settingsOf = CharacterId.None;

    private readonly Simulation _sim;
    private readonly HashSet<int> _answered = new HashSet<int>();
    private readonly RpBotMode _mode;
    private int _events;
    private int _marriages;
    private int _vows;
    private int _actions;

    public AutoPlayer(Simulation sim, RpBotMode mode = RpBotMode.First, PlayerWar war = PlayerWar.Off)
    {
        _sim = sim;
        _mode = mode;
        _war = war;
    }

    /// <summary>Calls of the banners sent.</summary>
    public int Musters { get; private set; }

    /// <summary>The day of the last call of the banners (the default date before the first).</summary>
    public GameDate LastMuster { get; private set; }

    /// <summary>Levies of the land raised against bands.</summary>
    public int LocalLevies { get; private set; }

    /// <summary>The behaviour by its name; false for an unknown one (<c>near</c> comes with И2).</summary>
    public static bool TryParseWar(string name, out PlayerWar war)
    {
        switch (name)
        {
            case "none": war = PlayerWar.None; return true;
            case "all": war = PlayerWar.All; return true;
            case "lazy": war = PlayerWar.Lazy; return true;
            case "late30": war = PlayerWar.Late30; return true;
            case "near": war = PlayerWar.Near; return true;
            default: war = PlayerWar.Off; return false;
        }
    }

    public void BeforeTick()
    {
    }

    public void AfterTick()
    {
        World w = _sim.World;
        CharacterId p = PlayerControl.Current(w);
        if (p.IsNone)
        {
            return;
        }

        List<EventInstance> active = w.Events.Active;
        for (int i = 0; i < active.Count; i++)
        {
            EventInstance e = active[i];
            if (e.Owner == p && _answered.Add(e.Id))
            {
                _sim.Submit(new ChooseEventOptionCommand(p, e.Id, RpBot.Choose(w, p, e, _mode)));
                _events++;
            }
        }

        RpBot.Daily(_sim, p, _mode, ref _vows, ref _actions);
        if (_war != PlayerWar.Off && _sim.Balance.War != null)
        {
            WarDaily(w, p, _sim.Balance.War);
        }

        if (w.Date.Day != 1 || w.Date.Month != 1)
        {
            return;
        }

        var subjects = new List<CharacterId> { p };
        SuccessionPlan plan = Succession.Preview(w, p);
        for (int i = 0; i < plan.Heirs.Count && i < HeirsToMarry; i++)
        {
            if (!subjects.Contains(plan.Heirs[i]))
            {
                subjects.Add(plan.Heirs[i]);
            }
        }

        var taken = new HashSet<CharacterId>();
        foreach (CharacterId s in subjects)
        {
            if (!LifeRules.IsLiving(w, s) || !MarriageRules.UnderAuthority(w, p, s))
            {
                continue;
            }

            MatchmakerSheet sheet = MatchmakerView.Build(w, _sim.Balance, p, s);
            if (sheet.SubjectBlockerRu != null)
            {
                continue;
            }

            MatchCandidate? pick = First(sheet.Recommended, taken) ?? First(sheet.More, taken);
            if (pick != null)
            {
                taken.Add(pick.Id);
                _sim.Submit(new MarryCommand(p, s, pick.Id));
                _marriages++;
            }
        }
    }

    // The war of the player, by commands only (23 §6.6).
    private void WarDaily(World w, CharacterId me, WarRules rules)
    {
        if (_settingsOf != me)
        {
            // The settings are the ruler's own: set again after a succession.
            _settingsOf = me;
            if (_war == PlayerWar.Lazy)
            {
                _sim.Submit(new SetBattleStepCommand(me, rules.Line?.FullStep ?? 0));
                _sim.Submit(new SetCardBattlesCommand(me, "all"));
            }
            else
            {
                _sim.Submit(new SetAutoBattleCommand(me, true));
            }
        }

        // The age of the oldest war of the ruler that still goes on.
        int age = -1;
        foreach (WarId id in w.Wars.Wars)
        {
            if (w.Wars.DirectSide(id, me) == WarSide.None)
            {
                continue;
            }

            if (!_warSeen.TryGetValue(id.Packed, out GameDate seen))
            {
                seen = w.Date;
                _warSeen[id.Packed] = seen;
            }

            age = System.Math.Max(age, w.Date - seen);
        }

        int wait = _war == PlayerWar.All || _war == PlayerWar.Near ? 1 : _war == PlayerWar.Late30 ? 29 : 0;
        if (_war != PlayerWar.None && age >= wait)
        {
            // The first call, and every next one the game offers (the advice A-07 shows while men are at home).
            MusterStatus status = Mobilization.Status(w, _sim.Balance, rules, me);
            var call = new RaiseArmyCommand(me, _war == PlayerWar.Near ? RaiseArmyCommand.Near : RaiseArmyCommand.All);
            bool show = status.Show;
            if (show && _war == PlayerWar.Near)
            {
                // The far shires of «ближних» are always at home, so the sign of the game always shows: the bot calls again
                // by the same share (muster.offer_min_home_share) counted over the near shires alone.
                _nearPlan.Clear();
                Mobilization.PlanCall(w, _sim.Balance, rules, me, Mobilization.WhoNear, CountyId.None, _nearPlan);
                int men = 0;
                foreach (MusterPlanRow r in _nearPlan)
                {
                    men += r.Men;
                }

                _nearFull = System.Math.Max(_nearFull, men);
                show = men > 0 && Fx.FromInt(men) >= rules.Catalog.OfferMinHomeShare * _nearFull;
            }

            if (show && call.Validate(w, _sim.Balance) == null)
            {
                _sim.Submit(call);
                Musters++;
                LastMuster = w.Date;
            }
        }

        if (age < 0)
        {
            // 23 §2.1 «Повод пропал»: the army of a player stays in the field until he sends it home. The bot does it the
            // day it has no war (command 25), as the rules did for everybody before.
            var home = new List<ArmyId>();
            foreach (ArmyId id in w.Armies)
            {
                ArmyRow a = w.Armies.Get(id);
                if (a.Owner == me && (a.Flags & (ArmyFlags.Household | ArmyFlags.Guard)) == 0 && !w.Wars.Ext.IsAutonomous(id) && !w.Wars.Ext.IsSpecialArmy(id))
                {
                    home.Add(id);
                }
            }

            foreach (ArmyId id in home)
            {
                var disband = new DisbandArmyCommand(me, id);
                if (disband.Validate(w, _sim.Balance) == null)
                {
                    _sim.Submit(disband);
                }
            }
        }

        if (_war != PlayerWar.None)
        {
            foreach (RaidRow r in w.Wars.Ext.Raids)
            {
                if (r.Stage == AlertStage.None || AttackQueries.Victim(w, r) != me)
                {
                    continue;
                }

                string key = r.Army.Packed.ToString(CultureInfo.InvariantCulture) + "@" + r.Target.Packed.ToString(CultureInfo.InvariantCulture);
                var levy = new RaiseLocalLevyCommand(me, r.Target);
                if (!_levyAsked.Contains(key) && levy.Validate(w, _sim.Balance) == null)
                {
                    _levyAsked.Add(key);
                    _sim.Submit(levy);
                    LocalLevies++;
                }
            }
        }

        if (_war == PlayerWar.Lazy)
        {
            // The table: the line of the commander, and no Наказ in any round.
            foreach (PhasedBattleRow b in w.Wars.Ext.Attack.Battles)
            {
                if (b.Master == PhasedBattleRow.NoMaster)
                {
                    continue;
                }

                Command step = b.AwaitsDeploy ? new BattleDeployCommand(me, b.Id) : new BattleOrderCommand(me, b.Id, b.Line.Round, "none");
                if ((b.AwaitsDeploy || (b.Deployed && !b.Given)) && step.Validate(w, _sim.Balance) == null)
                {
                    _sim.Submit(step);
                }
            }
        }

        if (w.Date.Days % OrdersEveryDays == 0)
        {
            Orders(w, me, rules);
        }
    }

    // The armies: the biggest one goes for the nearest enemy it may beat, then for a band, then home; the others come to it.
    private void Orders(World w, CharacterId me, WarRules rules)
    {
        var mine = new List<ArmyId>();
        ArmyId big = ArmyId.None;
        int most = -1;
        foreach (ArmyId id in w.Armies)
        {
            ArmyRow a = w.Armies.Get(id);
            if (a.Owner != me || (a.Flags & ArmyFlags.Guard) != 0 || w.Wars.Ext.IsAutonomous(id) || w.Wars.Ext.IsSpecialArmy(id)
                || a.State == ArmyState.Mustering || a.State == ArmyState.Retreating || a.State == ArmyState.Fighting || w.Date < a.BusyUntil)
            {
                continue;
            }

            mine.Add(id);
            if (a.Men > most)
            {
                most = a.Men;
                big = id;
            }
        }

        foreach (ArmyId id in mine)
        {
            ArmyRow a = w.Armies.Get(id);
            if (id != big)
            {
                Command join = a.Location == w.Armies.Get(big).Location && a.NextCounty.IsNone && w.Armies.Get(big).NextCounty.IsNone
                    ? new MergeArmiesCommand(me, big, id)
                    : new MoveArmyCommand(me, id, ArmyOrder.Follow, CountyId.None, big);
                bool follows = a.Order == ArmyOrder.Follow && a.OrderArmy == big;
                if ((join is MergeArmiesCommand || !follows) && join.Validate(w, _sim.Balance) == null)
                {
                    _sim.Submit(join);
                }

                continue;
            }

            _path.Run(w.Adjacency, rules.Travel, a.Location);
            ArmyId target = ArmyId.None;
            Fx best = Fx.MaxValue;
            foreach (WarId war in w.Wars.Wars)
            {
                WarSide side = w.Wars.DirectSide(war, me);
                if (side == WarSide.None)
                {
                    continue;
                }

                foreach (ArmyId other in w.Armies)
                {
                    ArmyRow e = w.Armies.Get(other);
                    if (e.Men <= 0 || w.Wars.DirectSide(war, e.Owner) != WarQueries.Opposite(side) || !_path.Reachable(e.Location))
                    {
                        continue;
                    }

                    Fx d = _path.Distance(e.Location);
                    if (d < best && _sim.Warfare != null && _sim.Warfare.Ai.Forecast(w, war, side, a.Location, e.Location) >= rules.AiAttackMinChance)
                    {
                        best = d;
                        target = other;
                    }
                }
            }

            foreach (RaidRow r in w.Wars.Ext.Raids)
            {
                if (r.Stage == AlertStage.None || AttackQueries.Victim(w, r) != me || !w.Armies.Contains(r.Army))
                {
                    continue;
                }

                ArmyRow e = w.Armies.Get(r.Army);
                if (a.Men >= e.Men && _path.Reachable(e.Location) && _path.Distance(e.Location) < best)
                {
                    best = _path.Distance(e.Location);
                    target = r.Army;
                }
            }

            Command? order = null;
            CountyId capital = WarQueries.Capital(w, me);
            if (!target.IsNone)
            {
                order = a.Order == ArmyOrder.Attack && a.OrderArmy == target ? null : new MoveArmyCommand(me, id, ArmyOrder.Attack, CountyId.None, target);
            }
            else if (!capital.IsNone && capital != a.Location && !(a.Order == ArmyOrder.Move && a.OrderCounty == capital))
            {
                order = new MoveArmyCommand(me, id, ArmyOrder.Move, capital, ArmyId.None);
            }

            if (order != null && order.Validate(w, _sim.Balance) == null)
            {
                _sim.Submit(order);
            }
        }
    }

    private static MatchCandidate? First(List<MatchCandidate> list, HashSet<CharacterId> taken)
    {
        foreach (MatchCandidate c in list)
        {
            if (c.Forecast.Accepts && !taken.Contains(c.Id))
            {
                return c;
            }
        }

        return null;
    }

    public string Summary() => "commands " + _sim.Journal.Entries.Count.ToString(CultureInfo.InvariantCulture)
        + " (answers " + _events.ToString(CultureInfo.InvariantCulture) + ", marriage proposals " + _marriages.ToString(CultureInfo.InvariantCulture)
        + ", vows " + _vows.ToString(CultureInfo.InvariantCulture) + ", personal actions " + _actions.ToString(CultureInfo.InvariantCulture) + ")";
}
