using System;
using MK.Core;
using MK.Core.Entities;

namespace MK.Sim.Roleplay
{
    /// <summary>Secrets, «Узда» and «Услуга» (18 §7.3–§7.4).</summary>
    public static class Secrets
    {
        /// <summary>Decision codes of command 54.</summary>
        public const byte Hold = 1, Reveal = 2, Keep = 3;

        /// <summary>Creates (or returns the open) secret of a kind about a person.</summary>
        public static SecretRow Create(World w, CharacterId about, int kind)
        {
            foreach (SecretRow s in w.Roleplay.Secrets)
            {
                if (s.About == about && s.Kind == kind && !s.Revealed)
                {
                    return s;
                }
            }

            var row = new SecretRow
            {
                Id = w.Roleplay.NextSecretId++,
                About = about,
                Kind = (byte)kind,
                Severity = SecretKinds.Severity[kind],
                Created = w.Date,
            };
            w.Roleplay.Secrets.Add(row);
            return row;
        }

        /// <summary>The secret with id <paramref name="id"/> (null when none).</summary>
        public static SecretRow? Find(World w, int id)
        {
            foreach (SecretRow s in w.Roleplay.Secrets)
            {
                if (s.Id == id)
                {
                    return s;
                }
            }

            return null;
        }

        /// <summary>
        /// Applies a decision of <paramref name="who"/> about a known secret: hold (a hook, tag <c>deceive</c>), reveal (effects of
        /// §7.3, tag <c>truth</c>) or keep (<c>mem.secret_kept</c>, tag <c>mercy</c>). The deed's price is applied to the decider.
        /// </summary>
        public static void Decide(World w, SecretRow s, CharacterId who, byte choice)
        {
            s.Decision = choice;
            string tag = choice == Hold ? "deceive" : choice == Reveal ? "truth" : "mercy";
            ActCost.Apply(w, who, ActCost.ForTags(w, who, ActTags.Of(tag), false, ActCost.DeedKind.Action));
            switch (choice)
            {
                case Hold:
                    w.Roleplay.AddHook(who, s.About, s.Severity >= 2, w.Date, s.Id);
                    Rp.AddMemory(w, s.About, who, MemoryKinds.K("blackmailed"));
                    break;
                case Reveal:
                    RevealAll(w, s, who);
                    break;
                default:
                    Rp.AddMemory(w, s.About, who, MemoryKinds.K("secret_kept"));
                    break;
            }
        }

        /// <summary>Makes the secret public (18 §7.3): consequences by kind, a chronicle line marked «в вашей летописи».</summary>
        public static void RevealAll(World w, SecretRow s, CharacterId by)
        {
            if (s.Revealed)
            {
                return;
            }

            s.Revealed = true;
            CharacterId about = s.About;
            if (!Rp.Living(w, about))
            {
                return;
            }

            CharacterId liege = w.Characters.Get(about).Liege;
            switch (s.Kind)
            {
                case SecretKinds.Plot:
                    if (Rp.Living(w, liege))
                    {
                        Rp.AddMemory(w, liege, about, MemoryKinds.K("scheme_discovered"));
                    }

                    break;
                case SecretKinds.Oathbreak:
                    if (Rp.Living(w, liege))
                    {
                        Rp.AddMemory(w, liege, about, MemoryKinds.K("oath_broken_to_me"), -2);
                    }

                    break;
                case SecretKinds.Violence:
                    foreach (CharacterId c in RpCircle.Of(w, liege.IsNone ? about : liege).All())
                    {
                        if (c != about && w.Roleplay.PersonalityOf(c)?.Detail == RpDetail.Full)
                        {
                            Rp.AddMemory(w, c, about, MemoryKinds.K("rumour"), -3);
                        }
                    }

                    break;
                default:
                    if (Rp.Living(w, liege))
                    {
                        Rp.AddMemory(w, liege, about, MemoryKinds.K("rumour"));
                    }

                    break;
            }

            if (w.Rulers.Contains(about))
            {
                w.Rulers.Get(about).Prestige -= Fx.FromInt(s.Severity >= 2 ? 100 : 50);
            }

            w.RpLog.Annal(w.Date, Rp.Ruler(w), about, "Открылась тайна: " + SecretKinds.NameRu[s.Kind] + " — " + Rp.NameOf(w, about) + " (в вашей летописи)", false, false, 1, 0, Rp.ReignNo(w));
            if (by == Rp.Ruler(w) || about == Rp.Ruler(w))
            {
                w.RpLog.Toast(w.Date, "secret", "Тайна раскрыта: " + SecretKinds.NameRu[s.Kind], about);
            }
        }

        /// <summary>Burns a «Услуга» or puts a «Узда» on cooldown after use (§7.4).</summary>
        public static void Use(World w, HookRow h)
        {
            if (!h.Strong)
            {
                w.Roleplay.Hooks.Remove(h);
                return;
            }

            h.CooldownUntil = w.Date.AddYears(10);
        }

        /// <summary>Whether <paramref name="holder"/> has a usable hook over <paramref name="over"/>.</summary>
        public static HookRow? Usable(World w, CharacterId holder, CharacterId over)
        {
            HookRow? h = w.Roleplay.HookOf(holder, over);
            return h != null && h.CooldownUntil <= w.Date ? h : null;
        }

        /// <summary>Drops hooks and secret knowledge rows of the dead (yearly).</summary>
        public static void Cleanup(World w)
        {
            w.Roleplay.Hooks.RemoveAll(h => !Rp.Living(w, h.Holder) || !Rp.Living(w, h.Over));
            w.Roleplay.Secrets.RemoveAll(s => !Rp.Living(w, s.About) && s.Created.AddYears(30) < w.Date);
        }

        /// <summary>Whether <paramref name="c"/> is under a strong hook of <paramref name="holder"/>.</summary>
        public static bool Bridled(World w, CharacterId holder, CharacterId c)
        {
            HookRow? h = w.Roleplay.HookOf(holder, c);
            return h != null && h.Strong;
        }

        internal static int Clamp(int v) => Math.Max(0, v);
    }
}
