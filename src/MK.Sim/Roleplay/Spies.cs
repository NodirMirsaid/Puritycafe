using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.Works;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// The spymaster of a council in the role-play layer (20 §6.4): his share of the defence against schemes, «Беречь двор» and
    /// «Искать тайны». Rolls come from their own stream <see cref="Rp.StreamSpy"/> (RPSPY), so a world where nobody has these tasks
    /// draws the same numbers as before. No allocation.
    /// </summary>
    public static class Spies
    {
        /// <summary>Kind of the note «Соглядатай узнал тайну».</summary>
        public const string FoundToast = "spy_secret";

        private static readonly RoleplayRules Defaults = new RoleplayRules();

        /// <summary>Numbers of the role-play layer of this world (<c>roleplay.yaml</c>, the defaults in a hand-built world).</summary>
        public static RoleplayRules Rules(World w) => w.Tables?.Roleplay ?? Defaults;

        /// <summary>Intrigue («Тень») of the spymaster of <paramref name="ruler"/>; 0 without one.</summary>
        public static int ShadowOf(World w, CharacterId ruler)
            => w.Tables == null ? 0 : Council.SeatSkill(w, w.Tables, ruler, CouncilSeatKind.Spymaster);

        /// <summary>True when the spymaster of <paramref name="ruler"/> works on <paramref name="task"/> (skill ≥ the council minimum).</summary>
        public static bool OnTask(World w, CharacterId ruler, CouncilTask task)
            => w.Tables != null && Council.TaskActiveOn(w, w.Tables, ruler, CouncilSeatKind.Spymaster, task, CountyId.None);

        /// <summary>Monthly chance of «Беречь двор» for a spymaster of intrigue <paramref name="shadow"/>.</summary>
        public static Fx GuardChance(RoleplayRules rules, int shadow) => Fx.Min(Fx.One, rules.GuardPerPoint * shadow);

        /// <summary>Monthly chance of «Искать тайны» for a spymaster of intrigue <paramref name="shadow"/>.</summary>
        public static Fx SeekChance(RoleplayRules rules, int shadow) => Fx.Min(Fx.One, rules.SeekPerPoint * shadow);

        /// <summary>True when <paramref name="who"/> is the spymaster of <paramref name="ruler"/>: he does not report on himself.</summary>
        public static bool IsSpymaster(World w, CharacterId ruler, CharacterId who)
            => !who.IsNone && w.Rulers.Contains(ruler) && w.Rulers.Get(ruler).GetSeat(CouncilSeatKind.Spymaster).Member == who;

        /// <summary>
        /// Whether the spymaster of the target, on «Беречь двор», finds the hostile scheme <paramref name="s"/> this month. His own scheme
        /// he does not find.
        /// </summary>
        public static bool GuardFinds(World w, SchemeRow s)
        {
            if (!OnTask(w, s.Target, CouncilTask.GuardCourt) || IsSpymaster(w, s.Target, s.Owner))
            {
                return false;
            }

            Rng rng = Rng.For(w.Seed, Rp.StreamSpy, 1UL, (ulong)s.Id, s.Elapsed);
            return rng.Chance(GuardChance(Rules(w), ShadowOf(w, s.Target)));
        }

        /// <summary>
        /// Whether the spymaster of <paramref name="ruler"/>, now on «Беречь двор», has noticed the scheme <paramref name="s"/> of other people in
        /// some month of its life: what the ruler may see, no more (20 §6.2). Pure read, the world does not change.
        /// </summary>
        public static bool Noticed(World w, CharacterId ruler, SchemeRow s)
        {
            if (!OnTask(w, ruler, CouncilTask.GuardCourt) || IsSpymaster(w, ruler, s.Owner))
            {
                return false;
            }

            Fx chance = GuardChance(Rules(w), ShadowOf(w, ruler));
            for (int month = 1; month <= s.Elapsed; month++)
            {
                Rng rng = Rng.For(w.Seed, Rp.StreamSpy, 3UL, (ulong)s.Id, (ulong)month);
                if (rng.Chance(chance))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// «Искать тайны»: every ruler whose spymaster seeks may learn one secret he does not know about a person of his court or a
        /// direct vassal. Without such a secret nothing happens and nothing is said; no secret is ever made up.
        /// </summary>
        public static void Monthly(World w)
        {
            if (w.Tables == null || w.Roleplay.Secrets.Count == 0)
            {
                return;
            }

            foreach (CharacterId ruler in w.Rulers)
            {
                if (w.Rulers.Get(ruler).GetSeat(CouncilSeatKind.Spymaster).Task != CouncilTask.FindSecrets || !Rp.Living(w, ruler) || !OnTask(w, ruler, CouncilTask.FindSecrets))
                {
                    continue;
                }

                Rng rng = Rng.For(w.Seed, Rp.StreamSpy, 2UL, ruler.Packed, (ulong)w.Date.Days);
                if (!rng.Chance(SeekChance(Rules(w), ShadowOf(w, ruler))))
                {
                    continue;
                }

                int open = 0;
                foreach (SecretRow s in w.Roleplay.Secrets)
                {
                    open += CanLearn(w, ruler, s) ? 1 : 0;
                }

                if (open == 0)
                {
                    continue;
                }

                int pick = rng.NextInt(open);
                foreach (SecretRow s in w.Roleplay.Secrets)
                {
                    if (CanLearn(w, ruler, s) && pick-- == 0)
                    {
                        s.AddKnower(ruler);
                        if (ruler == Rp.Ruler(w))
                        {
                            w.RpLog.Metrics.SecretsFound++;
                            w.RpLog.Toast(w.Date, FoundToast, "Соглядатай узнал тайну: " + Rp.NameOf(w, s.About), s.About);
                        }

                        break;
                    }
                }
            }
        }

        // A secret of a living person of the court or of a direct vassal, unknown to the ruler, that still has room for one who knows;
        // the spymaster keeps his own secrets.
        private static bool CanLearn(World w, CharacterId ruler, SecretRow s)
        {
            if (s.Revealed || s.About == ruler || IsSpymaster(w, ruler, s.About) || !Rp.Living(w, s.About) || s.IsKnownBy(ruler) || !s.KnownBy[3].IsNone)
            {
                return false;
            }

            ref CharacterRow c = ref w.Characters.Get(s.About);
            return c.Court == ruler || c.Liege == ruler;
        }
    }
}
