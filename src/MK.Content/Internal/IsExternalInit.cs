// Polyfill: netstandard2.1 lacks IsExternalInit, which C# 9 needs for records and init accessors.
// Unity 6 needs the same polyfill, so it lives in the source tree rather than a package.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}
