using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// «Зарок» (18 §4.4): the offer of three vows, taking (command 49), abandoning (command 50), monthly milestone checks (R4) and
    /// the reward. Milestones are checked by simplified, observable conditions of the simulation (documented in docs/dev/rp-sim.md).
    /// </summary>
    public static class VowSystem
    {
        /// <summary>Cooldown after abandoning a vow (5 years).</summary>
        public const int AbandonCooldownYears = 5;

        /// <summary>The three vows offered to <paramref name="ruler"/>: the historical one first (chronicle seal), then by nature.</summary>
        public static List<(VowDef Vow, bool Chronicle)> Offer(World w, CharacterId ruler)
        {
            var list = new List<(VowDef, bool)>();
            PersonalityDef? pd = w.RpContent.Find(w.Characters.Get(ruler).ContentKey);
            VowDef? hist = pd?.HistoricalVow != null ? VowCatalog.Find(pd.HistoricalVow) : null;
            if (hist != null)
            {
                list.Add((hist, true));
            }

            // Vows of the ruler's natures in catalogue order, then the general ones.
            foreach (VowDef v in VowCatalog.All)
            {
                if (list.Count >= 3)
                {
                    break;
                }

                if (v != hist && v.Trait != null && Rp.Depth(w, ruler, v.Trait) > 0 && !Contains(list, v))
                {
                    list.Add((v, false));
                }
            }

            string[] general = { "shield_of_land", "pilgrim", "kin_unity", "builder", "lawgiver" };
            foreach (string g in general)
            {
                if (list.Count >= 3)
                {
                    break;
                }

                VowDef? v = VowCatalog.Find(g);
                if (v != null && !Contains(list, v))
                {
                    list.Add((v, false));
                }
            }

            return list;
        }

        private static bool Contains(List<(VowDef Vow, bool Chronicle)> list, VowDef v)
        {
            foreach ((VowDef x, bool _) in list)
            {
                if (x == v)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Why <paramref name="who"/> cannot take <paramref name="v"/> now (rejection code), or null.</summary>
        public static string? CanTake(World w, CharacterId who, VowDef? v, bool fromEvent)
        {
            if (v == null)
            {
                return "rp.vow_not_offered";
            }

            VowRow? row = w.Roleplay.VowOf(who);
            if (row != null && row.State == VowState.Active)
            {
                return "rp.vow_active";
            }

            if (row != null && row.CooldownUntil > w.Date)
            {
                return "rp.vow_cooldown";
            }

            if (!fromEvent && !Contains(Offer(w, who), v))
            {
                return "rp.vow_not_offered";
            }

            return null;
        }

        /// <summary>Takes a vow; false when it cannot be taken.</summary>
        public static bool Take(World w, CharacterId who, VowDef? v, bool fromEvent)
        {
            if (CanTake(w, who, v, fromEvent) != null)
            {
                return false;
            }

            VowRow row = w.Roleplay.EnsureVow(who);
            row.Vow = v!.Key;
            row.Taken = w.Date;
            row.Milestones = 0;
            row.State = VowState.Active;
            if (who == Rp.Ruler(w))
            {
                w.Roleplay.Reign.VowChosen = true;
            }

            w.RpLog.Annal(w.Date, Rp.Ruler(w), who, Rp.NameOf(w, who) + " принял Зарок: «" + v.NameRu + "»", false, false, 2, 0, Rp.ReignNo(w));
            return true;
        }

        /// <summary>Abandons the active vow (command 50): discord +40, integrity −15, five years before a new one.</summary>
        public static bool Abandon(World w, CharacterId who)
        {
            VowRow? row = w.Roleplay.VowOf(who);
            if (row == null || row.State != VowState.Active)
            {
                return false;
            }

            row.State = VowState.Abandoned;
            row.CooldownUntil = w.Date.AddYears(AbandonCooldownYears);
            Rp.AddStress(w, who, 40);
            Rp.AddIntegrity(w, who, -15);
            VowDef? v = VowCatalog.Find(row.Vow);
            w.RpLog.Annal(w.Date, Rp.Ruler(w), who, Rp.NameOf(w, who) + " отрёкся от Зарока «" + (v?.NameRu ?? "?") + "»", false, false, 2, 0, Rp.ReignNo(w));
            return true;
        }

        /// <summary>R4: checks the milestones of active vows (the player's ruler and full-detail people with a vow).</summary>
        public static void Monthly(World w)
        {
            foreach (VowRow row in w.Roleplay.Vows)
            {
                if (row.State != VowState.Active || !Rp.Living(w, row.Char))
                {
                    continue;
                }

                VowDef? v = VowCatalog.Find(row.Vow);
                if (v == null)
                {
                    continue;
                }

                for (int step = 0; step < v.MilestonesRu.Length; step++)
                {
                    if ((row.Milestones & (1 << step)) != 0 || !Check(w, row, v.Id, step))
                    {
                        continue;
                    }

                    row.Milestones |= (byte)(1 << step);
                    w.RpLog.Metrics.VowMilestones++;
                    Rp.Relieve(w, row.Char, 10);
                    Rp.AddIntegrity(w, row.Char, 3);
                    if (v.Trait != null)
                    {
                        PersonalityRow? p = w.Roleplay.PersonalityOf(row.Char);
                        int slot = p?.SlotOf(w.RpContent.Traits.IndexOf(v.Trait)) ?? -1;
                        if (slot >= 0)
                        {
                            Rp.AddExp(w, row.Char, slot, 3);
                        }
                    }

                    if (row.Char == Rp.Ruler(w))
                    {
                        w.RpLog.Toast(w.Date, "vow_milestone", "Веха Зарока: " + v.MilestonesRu[step].ToLowerInvariant(), row.Char);
                    }
                }

                int all = (1 << v.MilestonesRu.Length) - 1;
                if ((row.Milestones & all) == all)
                {
                    row.State = VowState.Done;
                    if (w.Rulers.Contains(row.Char))
                    {
                        w.Rulers.Get(row.Char).Prestige += Fx.FromInt(v.Prestige);
                        w.Rulers.Get(row.Char).Piety += Fx.FromInt(v.Piety);
                    }

                    if (v.Id == "peace_of_soul")
                    {
                        w.Roleplay.EnsureInner(row.Char).Coping = 0;
                        Rp.AddIntegrity(w, row.Char, 10);
                    }

                    w.RpLog.Annal(w.Date, Rp.Ruler(w), row.Char, Rp.NameOf(w, row.Char) + " исполнил Зарок «" + v.NameRu + "»", false, false, 3, 0, Rp.ReignNo(w));
                    if (row.Char == Rp.Ruler(w))
                    {
                        w.RpLog.Toast(w.Date, "vow_done", "Зарок исполнен: " + v.NameRu, row.Char);
                    }
                }
            }
        }

        // Simplified milestone conditions (doc 18 §4.4 names them; the sim checks what it can observe).
        private static bool Check(World w, VowRow row, string id, int step)
        {
            CharacterId c = row.Char;
            int years = w.Date.YearsSince(row.Taken);
            bool capital = !WarQueries.Capital(w, c).IsNone;
            bool peace = !w.Wars.IsAtWar(c);
            Fx prestige = w.Rulers.Contains(c) ? w.Rulers.Get(c).Prestige : Fx.Zero;
            Fx piety = w.Rulers.Contains(c) ? w.Rulers.Get(c).Piety : Fx.Zero;
            switch (id + ":" + step.ToString(System.Globalization.CultureInfo.InvariantCulture))
            {
                case "shield_of_land:0":
                case "wessex_letters:0":
                    return years >= 3 && capital;
                case "shield_of_land:1":
                case "wessex_letters:1":
                case "sword_glory:0":
                    return prestige >= Fx.FromInt(300);
                case "shield_of_land:2":
                    return years >= 5 && peace && capital;
                case "shield_of_land:3":
                    return years >= 8 && peace && capital;
                case "bookman:0":
                case "wessex_letters:2":
                    return Fired(w, "ev.p_asser_dean_885") || ClergyAtCourt(w, c) >= 2;
                case "bookman:1":
                    return Fired(w, "ev.c_school_proposal") || years >= 6;
                case "bookman:2":
                case "wessex_letters:3":
                    return Fired(w, "ev.p_pastoral_care") || (years >= 8 && w.Characters.Get(c).Learning >= 10);
                case "bookman:3":
                case "wessex_letters:4":
                case "lawgiver:2":
                    return Fired(w, "ev.p_domboc") || (years >= 10 && w.Characters.Get(c).Learning >= 12);
                case "brothers_accord:0":
                    return ChoseOr(w, "ev.p_secundarius_867", "a", years >= 1);
                case "brothers_accord:1":
                    return ChoseOr(w, "ev.p_swinbeorg_871", "a", years >= 3);
                case "brothers_accord:2":
                case "brothers_accord:3":
                    return years >= (step == 2 ? 2 : 4) && SiblingWarm(w, c, step == 2 ? 0 : 20);
                case "builder:0":
                    return years >= 3;
                case "builder:1":
                    return CapitalDevelopment(w, c) >= 30;
                case "builder:2":
                case "pilgrim:2":
                    return piety >= Fx.FromInt(300);
                case "lawgiver:0":
                    return years >= 5;
                case "lawgiver:1":
                    return years >= 5 && peace;
                case "pilgrim:0":
                    return piety >= Fx.FromInt(500);
                case "pilgrim:1":
                case "peace_of_soul:1":
                    return HasMemoryFromClergy(w, c, "penance");
                case "revenge:0":
                case "revenge:1":
                case "revenge:2":
                    return NoEnemy(w, c) && years >= step;
                case "great_marriage:0":
                    return HeirMarried(w, c);
                case "great_marriage:1":
                    return HasGrandchild(w, c);
                case "great_marriage:2":
                case "kin_unity:2":
                    return years >= 5;
                case "kin_unity:0":
                    return years >= 10;
                case "kin_unity:1":
                    return HouseWarm(w, c);
                case "sword_glory:1":
                    return prestige >= Fx.FromInt(600);
                case "sword_glory:2":
                    return w.Roleplay.InnerOf(c)?.Byname > 0;
                case "crown_by_right:0":
                case "crown_by_right:1":
                case "crown_by_right:2":
                    return w.Characters.Get(c).Liege.IsNone && (w.Characters.Get(c).Flags & CharacterFlags.Ruler) != 0 && years >= step;
                case "crown_by_right:3":
                    return w.Characters.Get(c).Liege.IsNone && years >= 5;
                case "peace_of_soul:0":
                    return (w.Roleplay.InnerOf(c)?.Stress ?? 0) < 50;
                case "peace_of_soul:2":
                    return piety >= Fx.FromInt(200);
                default:
                    return false;
            }
        }

        private static bool Fired(World w, string id) => RpEvents.Fired(w, Rp.Key(id), -1);

        // The choice when the episode is in the catalogue (and the vow was taken before it could pass), else the fallback.
        private static bool ChoseOr(World w, string id, string option, bool fallback)
        {
            Events.EventDef? d = w.EventCatalog.Find(Rp.Key(id));
            if (d == null || (d.Until != null && w.Roleplay.VowOf(Rp.Ruler(w))?.Taken > d.Until.Value))
            {
                return fallback;
            }

            int i = RpEvents.OptionIndex(d, option);
            return i >= 0 && RpEvents.Fired(w, d.Key, i);
        }

        private static int ClergyAtCourt(World w, CharacterId c) => RpCircle.Of(w, c).Clergy.Count;

        private static bool SiblingWarm(World w, CharacterId c, int min)
        {
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if ((b.A == c || b.B == c) && b.Kind == Rp.Kin && b.Tension >= min && Rp.Living(w, b.Other(c)))
                {
                    return true;
                }
            }

            return false;
        }

        private static int CapitalDevelopment(World w, CharacterId c)
        {
            CountyId cap = WarQueries.Capital(w, c);
            return w.Counties.Contains(cap) ? w.Counties.Get(cap).Development : 0;
        }

        private static bool HasMemoryFromClergy(World w, CharacterId c, string kind)
        {
            int k = MemoryKinds.IndexOf(kind);
            foreach (MemoryRow m in w.Roleplay.Memories)
            {
                if (m.Subject == c && m.Kind == k)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool NoEnemy(World w, CharacterId c)
        {
            foreach (BondRow b in w.Roleplay.Bonds)
            {
                if ((b.A == c || b.B == c) && (b.Kind == Rp.Nemesis || b.Kind == Rp.Rival) && Rp.Living(w, b.Other(c)))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HeirMarried(World w, CharacterId c)
        {
            foreach (CharacterId id in w.Characters)
            {
                ref CharacterRow r = ref w.Characters.Get(id);
                if ((r.Father == c || r.Mother == c) && r.IsAlive && Rp.Living(w, r.PrimarySpouse))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasGrandchild(World w, CharacterId c)
        {
            foreach (CharacterId id in w.Characters)
            {
                ref CharacterRow r = ref w.Characters.Get(id);
                if (!r.IsAlive)
                {
                    continue;
                }

                foreach (CharacterId p in new[] { r.Father, r.Mother })
                {
                    if (!p.IsNone && w.Characters.Contains(p) && (w.Characters.Get(p).Father == c || w.Characters.Get(p).Mother == c))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool HouseWarm(World w, CharacterId c)
        {
            foreach (CharacterId id in RpCircle.Of(w, c).House)
            {
                if (Rp.Adult(w, id) && RoleplayOpinion.Total(w, id, c) < 0)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
