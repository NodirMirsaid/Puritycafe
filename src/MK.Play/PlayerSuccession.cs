using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Play
{
    /// <summary>
    /// Follows the player's flag for the host (17 §7.1). The hand-over itself is done by the simulation
    /// (<see cref="PlayerControl"/>, play/sim-life: the flag passes to the main heir of the house or dynasty inside the tick,
    /// so a journal replay repeats it); this tracker only reads the world after each day and remembers the previous player
    /// character and the day of the last hand-over for the S16 screen. It changes nothing and is not a simulation system.
    /// </summary>
    internal sealed class PlayerSuccession
    {
        public PlayerSuccession(CharacterId player)
        {
            Player = player;
        }

        /// <summary>The player's current character.</summary>
        public CharacterId Player { get; private set; }

        /// <summary>The previous player character after a handover (none before the first).</summary>
        public CharacterId Previous { get; private set; }

        /// <summary>Day of the last handover (0 when none).</summary>
        public int HandoverDay { get; private set; }

        /// <summary>No living successor («Конец рода»).</summary>
        public bool GameOver { get; private set; }

        /// <summary>Reads the world after a day.</summary>
        public void Update(World world)
        {
            if (GameOver)
            {
                return;
            }

            if (world.Characters.Contains(Player) && world.Characters.Get(Player).IsAlive && (world.Characters.Get(Player).Flags & CharacterFlags.Player) != 0)
            {
                return;
            }

            CharacterId now = PlayerControl.Current(world);
            if (now.IsNone)
            {
                GameOver = PlayerControl.IsLineEnded(world) || !world.Characters.Contains(Player) || !world.Characters.Get(Player).IsAlive;
                return;
            }

            if (now != Player)
            {
                Previous = Player;
                Player = now;
                HandoverDay = world.Date.Days;
            }
        }
    }
}
