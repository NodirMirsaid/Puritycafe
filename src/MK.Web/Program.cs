[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

namespace MK.Web
{
    /// <summary>Entry point of the WebAssembly module (runMain needs a Main; the work is done by <see cref="SimHost"/>).</summary>
    public static class Program
    {
        /// <summary>Does nothing: the worker calls the exports of <see cref="SimHost"/>.</summary>
        public static void Main()
        {
        }
    }
}
