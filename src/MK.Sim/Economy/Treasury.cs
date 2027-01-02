using System;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.State;

namespace MK.Sim.Economy
{
    /// <summary>
    /// Kinds of gold movements made outside the monthly economy pulse (the war systems, 05 §14, 11 §7). Each one is
    /// applied to the treasury once, at the moment it happens, through <see cref="Treasury"/>, and is then shown in the
    /// next <see cref="RealmLedger.War"/> (integ/war).
    /// </summary>
    public enum GoldFlow : byte
    {
        /// <summary>Upfront price of a mercenary company (05 §14.9).</summary>
        MercenaryHire = 0,

        /// <summary>Monthly upkeep of a hired mercenary company (05 §14.9, 11 §7.3).</summary>
        MercenaryUpkeep = 1,

        /// <summary>Danegeld: paid by the victim (−), received by the raider (+) (11 §7.4).</summary>
        Danegeld = 2,

        /// <summary>Raid loot delivered home by the raider (11 §7.4).</summary>
        RaidLoot = 3,

        /// <summary>Loot of a county taken by siege (05 §14.7).</summary>
        SiegeLoot = 4,

        /// <summary>Bribe at the siege fork (05 §14.7).</summary>
        SiegeBribe = 5,

        /// <summary>Ransom of prisoners at peace: paid (−) and received (+) (11 §7.6).</summary>
        Ransom = 6,

        /// <summary>Sea transport of an army (05 §14.5).</summary>
        SeaTransport = 7,

        /// <summary>Pressing a weak claim (05 §15.4).</summary>
        Claim = 8,
    }

    /// <summary>
    /// Gold moved by the war systems for one ruler since the previous economy pulse, by <see cref="GoldFlow"/>; signed
    /// (+ income, − spending). Already applied to the treasury: the pulse only reports it.
    /// </summary>
    public struct WarFlows
    {
        /// <summary>Number of flow kinds (<see cref="GoldFlow"/>).</summary>
        public const int Kinds = 9;

        /// <summary>Upfront prices of mercenary companies (≤ 0).</summary>
        public Fx MercenaryHire;

        /// <summary>Mercenary upkeep (≤ 0).</summary>
        public Fx MercenaryUpkeep;

        /// <summary>Danegeld paid (−) and received (+).</summary>
        public Fx Danegeld;

        /// <summary>Raid loot (≥ 0).</summary>
        public Fx RaidLoot;

        /// <summary>Siege loot (≥ 0).</summary>
        public Fx SiegeLoot;

        /// <summary>Siege bribes (≤ 0).</summary>
        public Fx SiegeBribe;

        /// <summary>Ransoms paid (−) and received (+).</summary>
        public Fx Ransom;

        /// <summary>Sea transport (≤ 0).</summary>
        public Fx SeaTransport;

        /// <summary>Weak claims pressed (≤ 0).</summary>
        public Fx Claim;

        /// <summary>
        /// Construction gold moved at a command, outside the pulse (16 §1.6.1: deposits −, cancellation refunds +; play/sim-build).
        /// Not part of <see cref="Net"/> (not a war flow): reported as construction spending (<see cref="BalanceCheck"/>).
        /// </summary>
        public Fx Construction;

        /// <summary>Mercenary spending as a positive amount (hire + upkeep): part of the army line of 11 §10.3.</summary>
        public readonly Fx MercenarySpend => -(MercenaryHire + MercenaryUpkeep);

        /// <summary>Net change of gold from all war flows.</summary>
        public readonly Fx Net => MercenaryHire + MercenaryUpkeep + Danegeld + RaidLoot + SiegeLoot + SiegeBribe + Ransom + SeaTransport + Claim;

        /// <summary>Net of the war flows other than mercenaries (loot, danegeld, ransom, bribes, transport, claims).</summary>
        public readonly Fx OtherNet => Net + MercenarySpend;

        /// <summary>The signed amount of one flow.</summary>
        public readonly Fx Get(GoldFlow flow)
        {
            switch (flow)
            {
                case GoldFlow.MercenaryHire: return MercenaryHire;
                case GoldFlow.MercenaryUpkeep: return MercenaryUpkeep;
                case GoldFlow.Danegeld: return Danegeld;
                case GoldFlow.RaidLoot: return RaidLoot;
                case GoldFlow.SiegeLoot: return SiegeLoot;
                case GoldFlow.SiegeBribe: return SiegeBribe;
                case GoldFlow.Ransom: return Ransom;
                case GoldFlow.SeaTransport: return SeaTransport;
                case GoldFlow.Claim: return Claim;
                default: throw new ArgumentOutOfRangeException(nameof(flow));
            }
        }

        /// <summary>Adds a signed amount to one flow.</summary>
        public void Add(GoldFlow flow, Fx amount)
        {
            switch (flow)
            {
                case GoldFlow.MercenaryHire: MercenaryHire += amount; break;
                case GoldFlow.MercenaryUpkeep: MercenaryUpkeep += amount; break;
                case GoldFlow.Danegeld: Danegeld += amount; break;
                case GoldFlow.RaidLoot: RaidLoot += amount; break;
                case GoldFlow.SiegeLoot: SiegeLoot += amount; break;
                case GoldFlow.SiegeBribe: SiegeBribe += amount; break;
                case GoldFlow.Ransom: Ransom += amount; break;
                case GoldFlow.SeaTransport: SeaTransport += amount; break;
                case GoldFlow.Claim: Claim += amount; break;
                default: throw new ArgumentOutOfRangeException(nameof(flow));
            }
        }
    }

    /// <summary>
    /// Book of the gold moved outside the economy pulse (<see cref="World.GoldFlows"/>): the flows of the current month by
    /// ruler, read into <see cref="RealmLedger.War"/> by <see cref="EconomySystem.Compute"/> and cleared by
    /// <see cref="EconomySystem.Apply"/>, plus world-wide counts and sums since the world was created. Not hashed and not
    /// saved: it only reports movements that <see cref="Treasury"/> has already applied to <see cref="RulerRow.Gold"/>,
    /// so no simulation result depends on it. Arrays grow on the first flow of a new ruler slot only (a peaceful tick does
    /// not allocate).
    /// </summary>
    public sealed class TreasuryBook
    {
        private WarFlows[] _month = Array.Empty<WarFlows>();
        private CharacterId[] _owner = Array.Empty<CharacterId>();
        private readonly int[] _count = new int[WarFlows.Kinds];
        private readonly Fx[] _paid = new Fx[WarFlows.Kinds];
        private readonly Fx[] _received = new Fx[WarFlows.Kinds];
        private int _dirty;

        /// <summary>Records a signed amount for <paramref name="ruler"/> (the treasury is changed by the caller).</summary>
        public void Record(CharacterId ruler, GoldFlow flow, Fx amount)
        {
            int i = ruler.Index;
            if (i >= _month.Length)
            {
                int size = Math.Max(64, _month.Length);
                while (size <= i)
                {
                    size *= 2;
                }

                Array.Resize(ref _month, size);
                Array.Resize(ref _owner, size);
            }

            if (_owner[i] != ruler)
            {
                // A reused slot (another generation) starts from zero.
                _owner[i] = ruler;
                _month[i] = default;
            }

            _month[i].Add(flow, amount);
            _dirty++;
            int k = (int)flow;
            if (amount < Fx.Zero)
            {
                _paid[k] -= amount;
            }
            else
            {
                _received[k] += amount;
            }

            // A transfer between two rulers (danegeld, ransom) counts once, on the paying side; one-sided flows count once.
            if (amount < Fx.Zero || (flow != GoldFlow.Danegeld && flow != GoldFlow.Ransom))
            {
                _count[k]++;
            }
        }

        /// <summary>Books construction gold paid (negative) or refunded (positive) at a command (<see cref="WarFlows.Construction"/>).</summary>
        public void RecordConstruction(CharacterId ruler, Fx amount)
        {
            int i = ruler.Index;
            if (i >= _month.Length)
            {
                int size = Math.Max(64, _month.Length);
                while (size <= i)
                {
                    size *= 2;
                }

                Array.Resize(ref _month, size);
                Array.Resize(ref _owner, size);
            }

            if (_owner[i] != ruler)
            {
                _owner[i] = ruler;
                _month[i] = default;
            }

            _month[i].Construction += amount;
            _dirty++;
        }

        /// <summary>Flows of <paramref name="ruler"/> since the last <see cref="ClearMonth"/>.</summary>
        public WarFlows Month(CharacterId ruler)
        {
            int i = ruler.Index;
            return i < _month.Length && _owner[i] == ruler ? _month[i] : default;
        }

        /// <summary>Starts a new month (after the economy pulse has reported the flows).</summary>
        public void ClearMonth()
        {
            if (_dirty == 0)
            {
                return;
            }

            Array.Clear(_month, 0, _month.Length);
            Array.Clear(_owner, 0, _owner.Length);
            _dirty = 0;
        }

        /// <summary>Number of movements of a kind since the world was created (transfers counted once).</summary>
        public int Count(GoldFlow flow) => _count[(int)flow];

        /// <summary>Σ gold paid (as a positive amount) in movements of a kind since the world was created.</summary>
        public Fx Paid(GoldFlow flow) => _paid[(int)flow];

        /// <summary>Σ gold received in movements of a kind since the world was created.</summary>
        public Fx Received(GoldFlow flow) => _received[(int)flow];
    }

    /// <summary>
    /// The one way the war systems change a treasury (integ/war): every movement changes <see cref="RulerRow.Gold"/>
    /// exactly once and is recorded in <see cref="World.GoldFlows"/> for the next <see cref="RealmLedger"/>. The economy
    /// pulse never applies these amounts again; levy and retinue upkeep stay in the pulse itself
    /// (<see cref="RealmLedger.LevyUpkeep"/>, <see cref="RealmLedger.RetinueUpkeep"/>).
    /// </summary>
    public static class Treasury
    {
        /// <summary>Takes <paramref name="amount"/> (≥ 0) from the treasury of <paramref name="ruler"/>.</summary>
        public static void Spend(World world, CharacterId ruler, GoldFlow flow, Fx amount)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            world.EnsureRuler(ruler).Gold -= amount;
            world.GoldFlows.Record(ruler, flow, -amount);
        }

        /// <summary>Adds <paramref name="amount"/> (≥ 0) to the treasury of <paramref name="ruler"/>.</summary>
        public static void Earn(World world, CharacterId ruler, GoldFlow flow, Fx amount)
        {
            if (world is null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            world.EnsureRuler(ruler).Gold += amount;
            world.GoldFlows.Record(ruler, flow, amount);
        }

        /// <summary>Moves <paramref name="amount"/> from <paramref name="payer"/> to <paramref name="payee"/> (danegeld, ransom).</summary>
        public static void Transfer(World world, CharacterId payer, CharacterId payee, GoldFlow flow, Fx amount)
        {
            Spend(world, payer, flow, amount);
            Earn(world, payee, flow, amount);
        }
    }
}
