using System;

namespace IisDark
{
    internal static class ClrCompatibility
    {
        internal static bool IsSupported(string frameworkDescription, int majorVersion)
        {
            return majorVersion == 4
                && frameworkDescription != null
                && frameworkDescription.StartsWith(".NET Framework 4.8", StringComparison.Ordinal);
        }
    }
}
