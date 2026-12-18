using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Play
{
    /// <summary>
    /// The player's flag follows the main heir (17 §7.1, closes L-08/L-09 of sprint-3): a late daily system that, after
    /// the day's deaths and successions, moves <see cref="CharacterFlags.Player"/> from a dead player character to the
    /// main recipient of its succession (the <see cref="LifeEventKind.Succession"/> entry), else to the new holder of its
    /// primary title. It runs inside the tick, so a journal replay repeats it on the same day (deterministic, hashed
    /// through the character flags). With no living successor the game is over («Конец рода»).
    /// </summary>
    internal sealed class PlayerSuccession : IDailySystem
    {
        private readonly Simulation _sim;
        private TitleId _primary;
        private int _logCursor;

        public PlayerSuccession(Simulation sim, CharacterId player)
        {
            _sim = sim;
            Player = player;
            _primary = sim.World.Characters.Get(player).PrimaryTitle;
        }

        public string Name => "play.player_succession";

        /// <summary>The player's current character.</summary>
        public CharacterId Player { get; private set; }

        /// <summary>The previous player character after a handover (none before the first).</summary>
        public CharacterId Previous { get; private set; }

        /// <summary>Day of the last handover (0 when none).</summary>
        public int HandoverDay { get; private set; }

        /// <summary>No living successor.</summary>
        public bool GameOver { get; private set; }

        public void RunDaily(World world, in TickContext ctx)
        {
            LifeLog? log = _sim.Life?.Log;
            CharacterId heir = CharacterId.None;
            if (log != null)
            {
                for (; _logCursor < log.Events.Count; _logCursor++)
                {
                    LifeEvent e = log.Events[_logCursor];
                    if (e.Kind == LifeEventKind.Succession && e.Subject == Player)
                    {
                        heir = e.Other;
                    }
                }
            }

            if (GameOver || !world.Characters.Contains(Player))
            {
                return;
            }

            ref CharacterRow row = ref world.Characters.Get(Player);
            if (row.IsAlive)
            {
                if (!row.PrimaryTitle.IsNone)
                {
                    _primary = row.PrimaryTitle;
                }

                return;
            }

            if (!LifeRules.IsLiving(world, heir) && world.Titles.Contains(_primary))
            {
                heir = world.Titles.Get(_primary).Holder;
            }

            if (!LifeRules.IsLiving(world, heir))
            {
                GameOver = true;
                return;
            }

            row.Flags &= ~CharacterFlags.Player;
            world.Characters.Get(heir).Flags |= CharacterFlags.Player;
            Previous = Player;
            Player = heir;
            HandoverDay = world.Date.Days;
            _primary = world.Characters.Get(heir).PrimaryTitle;
        }
    }
}
