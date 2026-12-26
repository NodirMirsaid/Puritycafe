using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.War
{
    /// <summary>One line of the Надбавка or of the Дух (19 §5.2–5.3): an id, a Russian label, a value.</summary>
    public readonly struct DiceChip
    {
        /// <summary>Creates a chip.</summary>
        public DiceChip(string id, string ru, int v)
        {
            Id = id;
            Ru = ru;
            V = v;
        }

        /// <summary>Id (<c>power</c>, <c>cmd</c>, <c>terrain</c>, <c>fort</c>, <c>card</c>, <c>trait</c>, <c>edge</c>, <c>noble</c>…).</summary>
        public string Id { get; }

        /// <summary>Russian label.</summary>
        public string Ru { get; }

        /// <summary>Value.</summary>
        public int V { get; }
    }

    /// <summary>A unit card as the battle sees it (only cards that have come).</summary>
    public sealed class DiceUnit
    {
        /// <summary>Card id (<see cref="ArmyUnitRow.Id"/>; 0 for a card made from the class counters).</summary>
        public int Id { get; set; }

        /// <summary>Army.</summary>
        public ArmyId Army { get; set; }

        /// <summary>Kind index (−1 — a class counter without a catalogue).</summary>
        public int Kind { get; set; } = -1;

        /// <summary>Kind (null without a catalogue).</summary>
        public UnitKindDef? Def { get; set; }

        /// <summary>Battle class (<see cref="UnitClass"/>).</summary>
        public int Class { get; set; }

        /// <summary>Men.</summary>
        public int Men { get; set; }

        /// <summary>Shire of origin.</summary>
        public CountyId Origin { get; set; }

        /// <summary>Leader.</summary>
        public CharacterId Leader { get; set; }

        /// <summary>Past its term.</summary>
        public bool Overdue { get; set; }

        /// <summary>Region trait id of the shire (empty — none).</summary>
        public string Region { get; set; } = string.Empty;

        /// <summary>True when the kind has the trait.</summary>
        public bool Has(string trait) => Def != null && Def.Has(trait);

        /// <summary>Kind id (empty without a catalogue).</summary>
        public string KindId => Def?.Id ?? string.Empty;
    }

    /// <summary>A named man of a side (19 §5.8): commander, noble or card leader.</summary>
    public sealed class DicePerson
    {
        /// <summary>Character.</summary>
        public CharacterId Id { get; set; }

        /// <summary>Content id (<c>ch.*</c>; empty for generated people).</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Martial.</summary>
        public int Martial { get; set; }

        /// <summary>Prowess.</summary>
        public int Prowess { get; set; }

        /// <summary>Commander of the side.</summary>
        public bool Commander { get; set; }

        /// <summary>A noble of an army of the side (or the commander of another army).</summary>
        public bool Noble { get; set; }

        /// <summary>Leader of a card.</summary>
        public bool CardLeader { get; set; }

        /// <summary>A ruler (owner of an army of the side).</summary>
        public bool Ruler { get; set; }

        /// <summary>A man of the house of an owner on the field (the household guards him like its lord).</summary>
        public bool Kin { get; set; }

        /// <summary>A cleric.</summary>
        public bool Clergy { get; set; }

        /// <summary>His card of 19 §8 (null — none).</summary>
        public LeaderCardDef? Card { get; set; }
    }

    /// <summary>One side of a battle on the table (19 §5): the cards, the people, the Надбавка and the Дух.</summary>
    public sealed class DiceSide
    {
        /// <summary>True for the battle defender.</summary>
        public bool Defender { get; set; }

        /// <summary>The gathered side.</summary>
        public BattleSide Source { get; set; } = new BattleSide();

        /// <summary>Unit cards that fight.</summary>
        public List<DiceUnit> Units { get; } = new List<DiceUnit>();

        /// <summary>Named people (commander first).</summary>
        public List<DicePerson> People { get; } = new List<DicePerson>();

        /// <summary>Power by the cards (19 §4.1).</summary>
        public Fx Power { get; set; }

        /// <summary>Men.</summary>
        public int Men { get; set; }

        /// <summary>Commander's martial.</summary>
        public int Martial { get; set; }

        /// <summary>Static chips of the Надбавка (every round).</summary>
        public List<DiceChip> Mods { get; } = new List<DiceChip>();

        /// <summary>Σ <see cref="Mods"/>.</summary>
        public int ModStatic { get; set; }

        /// <summary>Lines of the starting Дух.</summary>
        public List<DiceChip> MoraleParts { get; } = new List<DiceChip>();

        /// <summary>Starting Дух (2…12).</summary>
        public int MoraleStart { get; set; }

        /// <summary>Deck (card indexes, catalogue order, without «Держать строй»).</summary>
        public List<int> Deck { get; } = new List<int>();

        /// <summary>Весть («Перевес в битве») to the first round.</summary>
        public int Edge { get; set; }

        /// <summary>Caught pillaging or packing (a raid or foragers).</summary>
        public bool Scattered { get; set; }

        /// <summary>Crossed a river into the county today (the attacker only).</summary>
        public bool River { get; set; }

        /// <summary>A raid or forage party.</summary>
        public bool Raid { get; set; }

        /// <summary>The Great Army.</summary>
        public bool Host { get; set; }

        /// <summary>Tendency of the commander (19 §5.5).</summary>
        public CardStance Tendency { get; set; }

        /// <summary>The side has a card with «Телохранители».</summary>
        public bool Guards { get; set; }

        /// <summary>The ruler is on the field.</summary>
        public bool Ruler { get; set; }

        /// <summary>Content keys of the people (for «with» abilities).</summary>
        public bool HasKey(string key)
        {
            for (int i = 0; i < People.Count; i++)
            {
                if (People[i].Key == key)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The person with a content key; null when none.</summary>
        public DicePerson? Person(string key)
        {
            for (int i = 0; i < People.Count; i++)
            {
                if (People[i].Key == key)
                {
                    return People[i];
                }
            }

            return null;
        }

        /// <summary>The commander (null when none).</summary>
        public DicePerson? Commander => People.Count > 0 && People[0].Commander ? People[0] : null;

        /// <summary>Share of the men in cards with <paramref name="trait"/>, skipping card <paramref name="lost"/> (19 §5.4 «Смятение»; «Стена щитов» never lost).</summary>
        public Fx Share(string trait, int lost)
        {
            long all = 0;
            long with = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                all += Units[i].Men;
                if (Units[i].Has(trait) && (Units[i].Id != lost || lost == 0 || trait == "shield_wall"))
                {
                    with += Units[i].Men;
                }
            }

            return all <= 0 ? Fx.Zero : Fx.FromRatio(with, all);
        }

        /// <summary>True when a card of the kind fights.</summary>
        public bool HasKind(string kind)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].KindId == kind && Units[i].Men > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Men of class <paramref name="cls"/>.</summary>
        public int ClassMen(int cls)
        {
            int m = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].Class == cls)
                {
                    m += Units[i].Men;
                }
            }

            return m;
        }

        /// <summary>The largest card (ties: lower id); null when none.</summary>
        public DiceUnit? Strongest()
        {
            DiceUnit? best = null;
            for (int i = 0; i < Units.Count; i++)
            {
                if (best == null || Units[i].Men > best.Men)
                {
                    best = Units[i];
                }
            }

            return best;
        }
    }

    /// <summary>A battle on the table (19 §5.12): both sides, the place, the key of the dice. Pure data for <see cref="DiceBattle"/>.</summary>
    public sealed class BattleSetup
    {
        /// <summary>Terrain index of hills in <c>terrain.csv</c> (the order is fixed).</summary>
        public const int Hills = 2;

        /// <summary>Forest.</summary>
        public const int Forest = 3;

        /// <summary>Mountains.</summary>
        public const int Mountains = 4;

        /// <summary>Marsh.</summary>
        public const int Marsh = 5;

        /// <summary>Rules.</summary>
        public WarRules Rules { get; set; } = new WarRules();

        /// <summary>The battle attacker (arrived last).</summary>
        public DiceSide A { get; set; } = new DiceSide();

        /// <summary>The battle defender.</summary>
        public DiceSide D { get; set; } = new DiceSide { Defender = true };

        /// <summary>Key of the dice.</summary>
        public DiceKey Key { get; set; }

        /// <summary>Battle id of a phased battle (0 — instant).</summary>
        public int BattleId { get; set; }

        /// <summary>World seed (hands of phased battles).</summary>
        public ulong Seed { get; set; }

        /// <summary>War (none for a raid).</summary>
        public WarId War { get; set; }

        /// <summary>County.</summary>
        public CountyId County { get; set; }

        /// <summary>County content id (<c>cty.*</c>).</summary>
        public string CountyKey { get; set; } = string.Empty;

        /// <summary>Terrain index.</summary>
        public int Terrain { get; set; }

        /// <summary>A river runs through the county.</summary>
        public bool RiverCounty { get; set; }

        /// <summary>The county is on the coast.</summary>
        public bool Coast { get; set; }

        /// <summary>A neighbour county is marsh.</summary>
        public bool MarshNear { get; set; }

        /// <summary>A neighbour county is forest.</summary>
        public bool ForestNear { get; set; }

        /// <summary>Walls level of the county (for the side that holds it).</summary>
        public int Fort { get; set; }

        /// <summary>The defender stands in a camp (the Great Army's camp).</summary>
        public bool Camp { get; set; }

        /// <summary>The attacker besieges the defender here.</summary>
        public bool Siege { get; set; }

        /// <summary>A skirmish (both sides below <see cref="AttackRules.SkirmishMen"/>): one round «Сеча».</summary>
        public bool Skirmish { get; set; }

        /// <summary>The great battle (null — none).</summary>
        public GreatBattleDef? Great { get; set; }

        /// <summary>Year.</summary>
        public int Year { get; set; }

        /// <summary>Side by sign: true — attacker.</summary>
        public DiceSide Side(bool attacker) => attacker ? A : D;

        /// <summary>Hills or mountains.</summary>
        public bool Hilly => Terrain == Hills || Terrain == Mountains;

        /// <summary>First round (a skirmish plays only «Сеча»).</summary>
        public int FirstRound => Skirmish ? 1 : 0;

        /// <summary>Last round.</summary>
        public int LastRound => Skirmish ? 1 : 2;
    }
}
