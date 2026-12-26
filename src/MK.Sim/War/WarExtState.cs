using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.War
{
    /// <summary>A claim on a title (05 §15.4): strong by birth or weak, pressed by a command.</summary>
    public readonly struct ClaimRecord
    {
        /// <summary>Creates a record.</summary>
        public ClaimRecord(CharacterId claimant, TitleId title, bool strong, GameDate since)
        {
            Claimant = claimant;
            Title = title;
            Strong = strong;
            Since = since;
        }

        /// <summary>The claimant.</summary>
        public CharacterId Claimant { get; }

        /// <summary>The title claimed.</summary>
        public TitleId Title { get; }

        /// <summary>Strong claim (by birth) or weak (pressed).</summary>
        public bool Strong { get; }

        /// <summary>Date the claim arose.</summary>
        public GameDate Since { get; }
    }

    /// <summary>A claim being pressed (weak claim, 05 §15.4): ready on <see cref="Ready"/>.</summary>
    public readonly struct ClaimPrep
    {
        /// <summary>Creates a record.</summary>
        public ClaimPrep(CharacterId claimant, TitleId title, GameDate ready)
        {
            Claimant = claimant;
            Title = title;
            Ready = ready;
        }

        /// <summary>The claimant.</summary>
        public CharacterId Claimant { get; }

        /// <summary>The title.</summary>
        public TitleId Title { get; }

        /// <summary>Date the claim becomes valid.</summary>
        public GameDate Ready { get; }
    }

    /// <summary>An alliance of two rulers (05 §15.3): by marriage (defensive) or by treaty (both ways).</summary>
    public readonly struct AllianceRecord
    {
        /// <summary>Creates a record.</summary>
        public AllianceRecord(CharacterId a, CharacterId b, bool marriage, GameDate since)
        {
            A = a;
            B = b;
            Marriage = marriage;
            Since = since;
        }

        /// <summary>First ruler.</summary>
        public CharacterId A { get; }

        /// <summary>Second ruler.</summary>
        public CharacterId B { get; }

        /// <summary>By marriage (defensive calls only) or treaty.</summary>
        public bool Marriage { get; }

        /// <summary>Date concluded.</summary>
        public GameDate Since { get; }
    }

    /// <summary>
    /// A marriage alliance broken by a refused call to arms (05 §15.3): the marriage still stands, but the two rulers are no allies
    /// again before <see cref="Until"/>; then the alliance is counted from the wedding as before.
    /// </summary>
    public readonly struct BrokenAlliance
    {
        /// <summary>Creates a record.</summary>
        public BrokenAlliance(CharacterId a, CharacterId b, GameDate since, GameDate until)
        {
            A = a;
            B = b;
            Since = since;
            Until = until;
        }

        /// <summary>First ruler (as in the <see cref="AllianceRecord"/>).</summary>
        public CharacterId A { get; }

        /// <summary>Second ruler.</summary>
        public CharacterId B { get; }

        /// <summary>The day the alliance was counted from.</summary>
        public GameDate Since { get; }

        /// <summary>The day it may stand again.</summary>
        public GameDate Until { get; }
    }

    /// <summary>A temporary opinion modifier of one ruler on another (refusal of a call to arms, a raid).</summary>
    public readonly struct OpinionMod
    {
        /// <summary>Creates a record.</summary>
        public OpinionMod(CharacterId from, CharacterId to, int value, GameDate until)
        {
            From = from;
            To = to;
            Value = value;
            Until = until;
        }

        /// <summary>Who holds the opinion.</summary>
        public CharacterId From { get; }

        /// <summary>About whom.</summary>
        public CharacterId To { get; }

        /// <summary>Value.</summary>
        public int Value { get; }

        /// <summary>Expiry.</summary>
        public GameDate Until { get; }
    }

    /// <summary>The right to a «Возмездие» war: <see cref="Victim"/> against <see cref="Raider"/> until <see cref="Until"/>.</summary>
    public readonly struct Grievance
    {
        /// <summary>Creates a record.</summary>
        public Grievance(CharacterId victim, CharacterId raider, GameDate until)
        {
            Victim = victim;
            Raider = raider;
            Until = until;
        }

        /// <summary>The raided ruler.</summary>
        public CharacterId Victim { get; }

        /// <summary>The raider.</summary>
        public CharacterId Raider { get; }

        /// <summary>Expiry.</summary>
        public GameDate Until { get; }
    }

    /// <summary>Alarm (Тревога) around a ruler: keyed by the primary title.</summary>
    public struct AlarmRow
    {
        /// <summary>Title key.</summary>
        public TitleId Title;

        /// <summary>Alarm points.</summary>
        public Fx Value;

        /// <summary>Last offensive action.</summary>
        public GameDate Last;
    }

    /// <summary>State of a mercenary company.</summary>
    public enum CompanyState : byte
    {
        /// <summary>On the market.</summary>
        Free = 0,

        /// <summary>Hired, with <see cref="CompanyRow.Employer"/>.</summary>
        Hired = 1,

        /// <summary>Recovering after a contract.</summary>
        Resting = 2,

        /// <summary>Beyond its dates.</summary>
        Gone = 3,
    }

    /// <summary>A mercenary company (05 §14.9): row of the market, index = stable company id.</summary>
    public struct CompanyRow
    {
        /// <summary>Index into <see cref="WarCatalog.Defs"/>.</summary>
        public int Def;

        /// <summary>State.</summary>
        public CompanyState State;

        /// <summary>Employer.</summary>
        public CharacterId Employer;

        /// <summary>End of the contract or of the rest.</summary>
        public GameDate Until;

        /// <summary>Army in the field.</summary>
        public ArmyId Army;

        /// <summary>Monthly upkeep fixed at hire.</summary>
        public Fx Upkeep;

        /// <summary>Consecutive unpaid months.</summary>
        public int Unpaid;
    }

    /// <summary>Phases of a raid (05 §14.9, 11 §7.4).</summary>
    public enum RaidPhase : byte
    {
        /// <summary>Marching to the target.</summary>
        Out = 0,

        /// <summary>Marching home with the loot.</summary>
        Home = 1,

        /// <summary>«Грабит» (16 §2.2.1): standing in the target, loot accrues daily.</summary>
        Pillaging = 2,

        /// <summary>«Собирает обоз»: 3 days before leaving the pillaged county.</summary>
        Packing = 3,
    }

    /// <summary>A raid in progress.</summary>
    public struct RaidRow
    {
        /// <summary>The raid army.</summary>
        public ArmyId Army;

        /// <summary>The raider.</summary>
        public CharacterId Raider;

        /// <summary>The target county.</summary>
        public CountyId Target;

        /// <summary>The home county.</summary>
        public CountyId Home;

        /// <summary>Phase.</summary>
        public RaidPhase Phase;

        /// <summary>Loot carried.</summary>
        public Fx Loot;

        /// <summary>Date the raid began.</summary>
        public GameDate Began;

        /// <summary>Counties pillaged so far.</summary>
        public int Done;

        /// <summary>Intent (16 §2.2.2).</summary>
        public RaidIntent Intent;

        /// <summary>Alert stage towards the target realm (16 §2.6.1).</summary>
        public AlertStage Stage;

        /// <summary>End of the pillage (<see cref="RaidPhase.Pillaging"/>) or of the packing (<see cref="RaidPhase.Packing"/>).</summary>
        public GameDate Until;

        /// <summary>Loot planned for the county being pillaged (fixed at the start of the pillage).</summary>
        public Fx CountyLoot;

        /// <summary>Loot taken so far in that county.</summary>
        public Fx LootHere;

        /// <summary>Days of pillage of that county.</summary>
        public int PillageDays;

        /// <summary>Days already pillaged there.</summary>
        public int PillageDone;

        /// <summary>The raiders came by ship (16 §2.2.3).</summary>
        public bool Ships;

        /// <summary>Where the ships lie («корабельный стан»).</summary>
        public CountyId ShipCounty;

        /// <summary>Day the ships were cut off by a block (default: not cut).</summary>
        public GameDate CutSince;

        /// <summary>The raiders walk without their ships (×0,7).</summary>
        public bool Walking;

        /// <summary>A forage party of the Great Army (home = the host's camp; men return to the host).</summary>
        public bool Forage;

        /// <summary>True when the ships are cut off.</summary>
        public readonly bool Cut => CutSince.Days > 0;

        /// <summary>Appends the fields of the attacks stream to a hash.</summary>
        public readonly void AppendAttackTo(XxHash64 hash)
        {
            hash.Append((byte)Intent);
            hash.Append((byte)Stage);
            hash.Append(Until);
            hash.Append(CountyLoot);
            hash.Append(LootHere);
            hash.Append(PillageDays);
            hash.Append(PillageDone);
            hash.Append(Ships);
            hash.Append(ShipCounty.Packed);
            hash.Append(CutSince);
            hash.Append(Walking);
            hash.Append(Forage);
        }
    }

    /// <summary>Tribute paid to a raider for a truce (Danegeld).</summary>
    public readonly struct DanegeldRecord
    {
        /// <summary>Creates a record.</summary>
        public DanegeldRecord(CharacterId payer, CharacterId raider, GameDate until)
        {
            Payer = payer;
            Raider = raider;
            Until = until;
        }

        /// <summary>Payer.</summary>
        public CharacterId Payer { get; }

        /// <summary>Raider.</summary>
        public CharacterId Raider { get; }

        /// <summary>Truce end.</summary>
        public GameDate Until { get; }
    }

    /// <summary>A historical or generic company definition (not hashed: built at load from content and balance).</summary>
    public sealed class WarbandDef
    {
        /// <summary>Id: <c>wb.*</c> from content or <c>gen.*</c> for a generic type.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Russian name.</summary>
        public string NameRu { get; set; } = string.Empty;

        /// <summary>First date on the market.</summary>
        public GameDate From { get; set; }

        /// <summary>Last date on the market.</summary>
        public GameDate Until { get; set; }

        /// <summary>Base county, or none (the nearest to the employer's capital is used).</summary>
        public CountyId Base { get; set; } = CountyId.None;

        /// <summary>Regiments by kind.</summary>
        public int[] Composition { get; set; } = new int[6];

        /// <summary>Hirer cultures (indexes); empty = any.</summary>
        public List<int> HirerCultures { get; } = new List<int>();

        /// <summary>Hirer faith families (prefix before '_') or faith ids; empty = any.</summary>
        public List<string> HirerFaiths { get; } = new List<string>();

        /// <summary>True for a historical group (hiring from the base only).</summary>
        public bool Historical { get; set; }
    }

    /// <summary>Catalogue of company definitions (not hashed).</summary>
    public sealed class WarCatalog
    {
        /// <summary>Definitions in a fixed order.</summary>
        public List<WarbandDef> Defs { get; } = new List<WarbandDef>();
    }

    /// <summary>
    /// Mutable state of the war extension (claims, alliances, grievances, alarm, companies, raids, danegeld). Appended to the
    /// state hash by <see cref="WarState"/> (tag 12, after the war core).
    /// </summary>
    public sealed class WarExtState
    {
        /// <summary>Claims in creation order.</summary>
        public List<ClaimRecord> Claims { get; } = new List<ClaimRecord>();

        /// <summary>Claims being pressed.</summary>
        public List<ClaimPrep> Prep { get; } = new List<ClaimPrep>();

        /// <summary>Alliances in creation order.</summary>
        public List<AllianceRecord> Alliances { get; } = new List<AllianceRecord>();

        /// <summary>Marriage alliances broken by a refusal, in order of the refusals.</summary>
        public List<BrokenAlliance> Broken { get; } = new List<BrokenAlliance>();

        /// <summary>Opinion modifiers.</summary>
        public List<OpinionMod> Opinions { get; } = new List<OpinionMod>();

        /// <summary>Retaliation rights.</summary>
        public List<Grievance> Grievances { get; } = new List<Grievance>();

        /// <summary>Alarm rows in creation order.</summary>
        public List<AlarmRow> Alarm { get; } = new List<AlarmRow>();

        /// <summary>AI declaration cooldowns (ruler, until).</summary>
        public List<OpinionMod> Cooldowns { get; } = new List<OpinionMod>();

        /// <summary>Mercenary market (index = company id).</summary>
        public List<CompanyRow> Companies { get; } = new List<CompanyRow>();

        /// <summary>Raids in progress.</summary>
        public List<RaidRow> Raids { get; } = new List<RaidRow>();

        /// <summary>Danegelds paid, remembered for the ×1,5 escalation (<see cref="WarExtRules.DanegeldMemoryYears"/>).</summary>
        public List<DanegeldRecord> Danegeld { get; } = new List<DanegeldRecord>();

        /// <summary>Counties raided lately (county slot, date) for the repeat penalty.</summary>
        public List<OpinionMod> RaidedLately { get; } = new List<OpinionMod>();

        /// <summary>Attacks of 16 §2 (play/sim-attacks); hashed after the rest of the extension.</summary>
        public AttackState Attack { get; } = new AttackState();

        /// <summary>
        /// True if the army acts outside the war AI (16 §2): a raid army, a local levy or the Great Army's main army. Such
        /// armies may stand in the field without a war and are not planned by <see cref="ArmyAi"/>.
        /// </summary>
        public bool IsAutonomous(ArmyId army) => IsRaidArmy(army) || Attack.IsLocalLevy(army) || (Attack.Host.Formed && Attack.Host.Army == army && !army.IsNone);

        /// <summary>Index of the raid of <paramref name="army"/>; −1 when it is not a raid army.</summary>
        public int RaidIndex(ArmyId army)
        {
            for (int i = 0; i < Raids.Count; i++)
            {
                if (Raids[i].Army == army)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>True if the army is a hired company, a raid army or the Great Army's main army (special armies of the extension).</summary>
        public bool IsSpecialArmy(ArmyId army)
        {
            for (int i = 0; i < Companies.Count; i++)
            {
                if (Companies[i].State == CompanyState.Hired && Companies[i].Army == army)
                {
                    return true;
                }
            }

            for (int i = 0; i < Raids.Count; i++)
            {
                if (Raids[i].Army == army)
                {
                    return true;
                }
            }

            return Attack.Host.Formed && Attack.Host.Army == army && !army.IsNone;
        }

        /// <summary>True if the army is a hired company.</summary>
        public bool IsCompanyArmy(ArmyId army)
        {
            for (int i = 0; i < Companies.Count; i++)
            {
                if (Companies[i].State == CompanyState.Hired && Companies[i].Army == army)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True if the army is a raid army.</summary>
        public bool IsRaidArmy(ArmyId army)
        {
            for (int i = 0; i < Raids.Count; i++)
            {
                if (Raids[i].Army == army)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when nothing is recorded.</summary>
        public bool IsEmpty => Claims.Count == 0 && Prep.Count == 0 && Alliances.Count == 0 && Opinions.Count == 0 && Grievances.Count == 0
            && Alarm.Count == 0 && Cooldowns.Count == 0 && Companies.Count == 0 && Raids.Count == 0 && Danegeld.Count == 0 && RaidedLately.Count == 0 && Broken.Count == 0
            && Attack.IsEmpty;

        /// <summary>True if <paramref name="who"/> has a claim (any) on <paramref name="title"/>.</summary>
        public bool HasClaim(CharacterId who, TitleId title)
        {
            for (int i = 0; i < Claims.Count; i++)
            {
                if (Claims[i].Claimant == who && Claims[i].Title == title)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when <paramref name="who"/> holds a strong claim on <paramref name="title"/> (05 §15.4).</summary>
        public bool HasStrongClaim(CharacterId who, TitleId title)
        {
            for (int i = 0; i < Claims.Count; i++)
            {
                if (Claims[i].Claimant == who && Claims[i].Title == title && Claims[i].Strong)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Appends the extension state to a hash.</summary>
        public void AppendTo(XxHash64 hash)
        {
            if (hash is null)
            {
                throw new ArgumentNullException(nameof(hash));
            }

            hash.Append(Claims.Count);
            for (int i = 0; i < Claims.Count; i++)
            {
                hash.Append(Claims[i].Claimant.Packed);
                hash.Append(Claims[i].Title.Packed);
                hash.Append(Claims[i].Strong ? (byte)1 : (byte)0);
                hash.Append(Claims[i].Since);
            }

            hash.Append(Prep.Count);
            for (int i = 0; i < Prep.Count; i++)
            {
                hash.Append(Prep[i].Claimant.Packed);
                hash.Append(Prep[i].Title.Packed);
                hash.Append(Prep[i].Ready);
            }

            hash.Append(Alliances.Count);
            for (int i = 0; i < Alliances.Count; i++)
            {
                hash.Append(Alliances[i].A.Packed);
                hash.Append(Alliances[i].B.Packed);
                hash.Append(Alliances[i].Marriage ? (byte)1 : (byte)0);
                hash.Append(Alliances[i].Since);
            }

            AppendMods(hash, Opinions);
            hash.Append(Grievances.Count);
            for (int i = 0; i < Grievances.Count; i++)
            {
                hash.Append(Grievances[i].Victim.Packed);
                hash.Append(Grievances[i].Raider.Packed);
                hash.Append(Grievances[i].Until);
            }

            hash.Append(Alarm.Count);
            for (int i = 0; i < Alarm.Count; i++)
            {
                hash.Append(Alarm[i].Title.Packed);
                hash.Append(Alarm[i].Value);
                hash.Append(Alarm[i].Last);
            }

            AppendMods(hash, Cooldowns);
            hash.Append(Companies.Count);
            for (int i = 0; i < Companies.Count; i++)
            {
                hash.Append(Companies[i].Def);
                hash.Append((byte)Companies[i].State);
                hash.Append(Companies[i].Employer.Packed);
                hash.Append(Companies[i].Until);
                hash.Append(Companies[i].Army.Packed);
                hash.Append(Companies[i].Upkeep);
                hash.Append(Companies[i].Unpaid);
            }

            hash.Append(Raids.Count);
            for (int i = 0; i < Raids.Count; i++)
            {
                hash.Append(Raids[i].Army.Packed);
                hash.Append(Raids[i].Raider.Packed);
                hash.Append(Raids[i].Target.Packed);
                hash.Append(Raids[i].Home.Packed);
                hash.Append((byte)Raids[i].Phase);
                hash.Append(Raids[i].Loot);
                hash.Append(Raids[i].Began);
                hash.Append(Raids[i].Done);
                Raids[i].AppendAttackTo(hash);
            }

            hash.Append(Danegeld.Count);
            for (int i = 0; i < Danegeld.Count; i++)
            {
                hash.Append(Danegeld[i].Payer.Packed);
                hash.Append(Danegeld[i].Raider.Packed);
                hash.Append(Danegeld[i].Until);
            }

            AppendMods(hash, RaidedLately);
            hash.Append(Broken.Count);
            for (int i = 0; i < Broken.Count; i++)
            {
                hash.Append(Broken[i].A.Packed);
                hash.Append(Broken[i].B.Packed);
                hash.Append(Broken[i].Since);
                hash.Append(Broken[i].Until);
            }

            Attack.AppendTo(hash);
        }

        private static void AppendMods(XxHash64 hash, List<OpinionMod> list)
        {
            hash.Append(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                hash.Append(list[i].From.Packed);
                hash.Append(list[i].To.Packed);
                hash.Append(list[i].Value);
                hash.Append(list[i].Until);
            }
        }
    }
}
