using System.Collections.Generic;
using System.Globalization;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Commands;
using MK.Sim.Events;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.Views;

namespace MK.Tools.Sim;

/// <summary>
/// A deterministic bot for the player's choices in long runs (--autoplay): it acts only through the command bus, so its
/// runs replay from the journal like a human session. It answers every «Весть» of the player with the first open option
/// (or by the role-play mode of --rp-bot, 18 §14.9), takes the first «Зарок» on offer, makes one personal action every three
/// months and,
/// each 1 January, asks the «Сваха» for a bride or groom for the player and the first heirs who are adult and unmarried
/// (the first recommended candidate who would agree). That is enough to keep a line alive for centuries; it does not
/// play wars or the economy (the AI of the realm does not run for the player either).
/// </summary>
internal sealed class AutoPlayer
{
    private const int HeirsToMarry = 3;

    private readonly Simulation _sim;
    private readonly HashSet<int> _answered = new HashSet<int>();
    private readonly RpBotMode _mode;
    private int _events;
    private int _marriages;
    private int _vows;
    private int _actions;

    public AutoPlayer(Simulation sim, RpBotMode mode = RpBotMode.First)
    {
        _sim = sim;
        _mode = mode;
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
