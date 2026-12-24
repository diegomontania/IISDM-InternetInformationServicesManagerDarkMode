using System;

namespace IisDark.Tests
{
    internal static class ClrCompatibilityTests
    {
        public static void IsSupported_AcceptsOnlyNetFramework48WithMajorFour()
        {
            Assert.IsTrue(ClrCompatibility.IsSupported(".NET Framework 4.8.10011.0", 4));
            Assert.IsTrue(ClrCompatibility.IsSupported(".NET Framework 4.8.1", 4));
            Assert.IsFalse(ClrCompatibility.IsSupported(".NET Framework 4.7.2", 4));
            Assert.IsFalse(ClrCompatibility.IsSupported(".NET Framework 4.8.10011.0", 3));
            Assert.IsFalse(ClrCompatibility.IsSupported(".NET 8.0.0", 4));
            Assert.IsFalse(ClrCompatibility.IsSupported(null, 4));
        }
    }
}
