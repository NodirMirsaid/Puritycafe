using System.Collections.Generic;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;
using MK.Sim.War;

namespace MK.Sim.Roleplay
{
    /// <summary>
    /// The people around a ruler (18 §8.5, §9.1): court, vassals, house, clergy of the realm — the pool of actors and of the
    /// full-detail set. Lists are in <see cref="CharacterId"/> order.
    /// </summary>
    public sealed class RpCircle
    {
        /// <summary>The ruler.</summary>
        public CharacterId Owner { get; private set; }

        /// <summary>Living members of the ruler's house (spouse, children, siblings, their children, parents), adults and children.</summary>
        public List<CharacterId> House { get; } = new List<CharacterId>();

        /// <summary>Adults living at the ruler's court (not the house).</summary>
        public List<CharacterId> Court { get; } = new List<CharacterId>();

        /// <summary>Landed direct vassals.</summary>
        public List<CharacterId> Vassals { get; } = new List<CharacterId>();

        /// <summary>Clergy of the realm (court or vassals' courts).</summary>
        public List<CharacterId> Clergy { get; } = new List<CharacterId>();

        /// <summary>Foreign rulers (top lieges other than the owner) — guests.</summary>
        public List<CharacterId> Guests { get; } = new List<CharacterId>();

        /// <summary>Builds the circle of <paramref name="owner"/>.</summary>
        public static RpCircle Of(World w, CharacterId owner)
        {
            var c = new RpCircle { Owner = owner };
            if (owner.IsNone || !w.Characters.Contains(owner))
            {
                return c;
            }

            ref CharacterRow o = ref w.Characters.Get(owner);
            foreach (CharacterId id in w.Characters)
            {
                if (id == owner || !Rp.Living(w, id))
                {
                    continue;
                }

                ref CharacterRow r = ref w.Characters.Get(id);
                bool house = IsHouse(w, owner, id, ref o, ref r);
                if (house)
                {
                    c.House.Add(id);
                }

                bool clergy = (r.Flags & CharacterFlags.Clergy) != 0;
                bool adult = Rp.Adult(w, id);
                if (r.Liege == owner && !r.PrimaryTitle.IsNone && adult)
                {
                    if (clergy)
                    {
                        c.Clergy.Add(id);
                    }
                    else
                    {
                        c.Vassals.Add(id);
                    }

                    continue;
                }

                if (LifeRules.CourtOf(w, id) == owner && adult && !house)
                {
                    if (clergy)
                    {
                        c.Clergy.Add(id);
                    }
                    else
                    {
                        c.Court.Add(id);
                    }

                    continue;
                }

                // Clergy of the realm: by the liege chain, by the county they sit in, or — a churchman with neither lord nor seat
                // in the data — at the court of an independent ruler of his own faith and culture.
                if (clergy && adult && !house && c.Clergy.Count < 12 && (WarQueries.InRealmOf(w, id, owner)
                    || (w.Counties.Contains(r.Location) && WarQueries.InRealmOf(w, WarQueries.CountyHolder(w, r.Location), owner))
                    || (!w.Counties.Contains(r.Location) && r.Liege.IsNone && r.Court.IsNone && o.Liege.IsNone && r.Faith == o.Faith && r.Culture == o.Culture)))
                {
                    c.Clergy.Add(id);
                    continue;
                }

                if (adult && (r.Flags & CharacterFlags.Ruler) != 0 && r.Liege.IsNone && !house && !clergy)
                {
                    c.Guests.Add(id);
                }
            }

            return c;
        }

        /// <summary>Whether <paramref name="id"/> is in the ruler's house (§9.1).</summary>
        public static bool IsHouse(World w, CharacterId owner, CharacterId id, ref CharacterRow o, ref CharacterRow r)
        {
            if (o.PrimarySpouse == id || r.Father == owner || r.Mother == owner || o.Father == id || o.Mother == id)
            {
                return true;
            }

            bool sibling = (!o.Father.IsNone && r.Father == o.Father) || (!o.Mother.IsNone && r.Mother == o.Mother);
            if (sibling)
            {
                return true;
            }

            // Grandchildren and the children of siblings.
            CharacterId[] parents = { r.Father, r.Mother };
            foreach (CharacterId p in parents)
            {
                if (p.IsNone || !w.Characters.Contains(p))
                {
                    continue;
                }

                ref CharacterRow pr = ref w.Characters.Get(p);
                if (pr.Father == owner || pr.Mother == owner || (!o.Father.IsNone && pr.Father == o.Father) || (!o.Mother.IsNone && pr.Mother == o.Mother))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Everyone (house, court, vassals, clergy) without duplicates, sorted.</summary>
        public List<CharacterId> All()
        {
            var all = new List<CharacterId>(House.Count + Court.Count + Vassals.Count + Clergy.Count);
            all.AddRange(House);
            all.AddRange(Court);
            all.AddRange(Vassals);
            all.AddRange(Clergy);
            all.Sort((a, b) => a.CompareTo(b));
            for (int i = all.Count - 1; i > 0; i--)
            {
                if (all[i] == all[i - 1])
                {
                    all.RemoveAt(i);
                }
            }

            return all;
        }

        /// <summary>Whether a person is in the circle.</summary>
        public bool Contains(CharacterId id) => House.Contains(id) || Court.Contains(id) || Vassals.Contains(id) || Clergy.Contains(id);
    }
}
