using MK.Core.Hashing;

namespace MK.Sim.State
{
    /// <summary>
    /// A table row that can write its full state into a running state hash (07 §4.4 <c>World.ComputeHash</c>).
    /// Implementations append every field in declaration order with fixed-width little-endian encoding,
    /// so the hash is identical on every platform and runtime.
    /// </summary>
    public interface IHashableRow
    {
        /// <summary>Appends all fields of the row to <paramref name="hash"/>.</summary>
        void AppendTo(XxHash64 hash);
    }
}
