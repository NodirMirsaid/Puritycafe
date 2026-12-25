using MK.Core.Entities;
using MK.Core.Hashing;

namespace MK.Sim.State
{
    /// <summary>Council seat (05 §12: Посланник, Воевода, Казначей, Соглядатай, Духовник). Stable: written to journals.</summary>
    public enum CouncilSeatKind : byte
    {
        /// <summary>Посланник (diplomacy).</summary>
        Envoy = 0,

        /// <summary>Воевода (martial).</summary>
        Marshal = 1,

        /// <summary>Казначей (stewardship).</summary>
        Treasurer = 2,

        /// <summary>Соглядатай (intrigue).</summary>
        Spymaster = 3,

        /// <summary>Духовник (learning).</summary>
        Chaplain = 4,
    }

    /// <summary>Council task (17 §8 light council). Stable: written to journals.</summary>
    public enum CouncilTask : byte
    {
        /// <summary>No task.</summary>
        None = 0,

        /// <summary>Казначей «Обустраивать графство»: development growth К = 0,24 × stewardship per year in the target county.</summary>
        Develop = 1,

        /// <summary>Казначей «Собирать подати»: domain income +0,5 % per stewardship point.</summary>
        Taxes = 2,

        /// <summary>Воевода «Укрепить рубеж»: target county garrison +25 %, sieges against it 20 % slower.</summary>
        Defend = 3,

        /// <summary>Воевода «Сбор ополчения»: target county levy +20 %.</summary>
        Levy = 4,

        /// <summary>Соглядатай «Дозор»: raids on the realm are spotted with their intent (16 §2.2.2) at intrigue ≥ 10.</summary>
        Watch = 5,

        /// <summary>Духовник «Ладить с церковью»: piety +0,1/month per 5 learning.</summary>
        Church = 6,

        /// <summary>Соглядатай «Беречь двор» (20 §6.4): the court is better guarded, a hostile scheme may be found before its midpoint.</summary>
        GuardCourt = 7,

        /// <summary>Соглядатай «Искать тайны» (20 §6.4): each month a chance to learn a secret of the court or of a direct vassal.</summary>
        FindSecrets = 8,
    }

    /// <summary>One council seat on <see cref="RulerRow"/>: the member, the task and the target county of a county task.</summary>
    public struct CouncilSeat
    {
        /// <summary>Member; none when the seat is empty.</summary>
        public CharacterId Member;

        /// <summary>Task.</summary>
        public CouncilTask Task;

        /// <summary>Target county of <see cref="CouncilTask.Develop"/> / <see cref="CouncilTask.Defend"/> / <see cref="CouncilTask.Levy"/>.</summary>
        public CountyId Target;

        /// <summary>Appends the seat to a hash.</summary>
        public readonly void AppendTo(XxHash64 hash)
        {
            hash.Append(Member.Packed);
            hash.Append((byte)Task);
            hash.Append(Target.Packed);
        }
    }
}
