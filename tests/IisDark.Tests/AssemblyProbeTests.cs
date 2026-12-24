using System;
using System.IO;
using IisDark.Launcher;

namespace IisDark.Tests
{
    public sealed class AssemblyProbeTestMarker
    {
    }

    public sealed class ProbeGoodDomainManager : AppDomainManager
    {
    }

    public sealed class ProbeNoDefaultConstructorDomainManager : AppDomainManager
    {
        public ProbeNoDefaultConstructorDomainManager(int value)
        {
        }
    }

    internal static class AssemblyProbeTests
    {
        public static void Probe_LoadsAssemblyAndClassifiesManagerType()
        {
            string testAssembly = typeof(AssemblyProbeTestMarker).Assembly.FullName;
            AssemblyProbeResult result;
            string error;

            Assert.IsTrue(
                AssemblyProbeRuntime.TryProbe(
                    testAssembly,
                    typeof(AssemblyProbeTestMarker).FullName,
                    AppDomain.CurrentDomain.BaseDirectory,
                    out result,
                    out error),
                error);
            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.IsTrue(result.TypeFound);
            Assert.IsFalse(result.DerivesFromAppDomainManager);
            Assert.IsNull(result.ErrorType);

            Assert.IsTrue(
                AssemblyProbeRuntime.TryProbe(
                    testAssembly,
                    typeof(ProbeGoodDomainManager).FullName,
                    AppDomain.CurrentDomain.BaseDirectory,
                    out result,
                    out error),
                error);
            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.IsTrue(result.TypeFound);
            Assert.IsTrue(result.DerivesFromAppDomainManager);
            Assert.IsTrue(result.HasPublicParameterlessConstructor);

            Assert.IsTrue(
                AssemblyProbeRuntime.TryProbe(
                    testAssembly,
                    typeof(ProbeNoDefaultConstructorDomainManager).FullName,
                    AppDomain.CurrentDomain.BaseDirectory,
                    out result,
                    out error),
                error);
            Assert.IsTrue(result.TypeFound);
            Assert.IsTrue(result.DerivesFromAppDomainManager);
            Assert.IsFalse(result.HasPublicParameterlessConstructor);

            Assert.IsTrue(
                AssemblyProbeRuntime.TryProbe(
                    testAssembly,
                    "IisDark.Tests.DoesNotExist",
                    AppDomain.CurrentDomain.BaseDirectory,
                    out result,
                    out error),
                error);
            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.TypeFound);
        }

        public static void Probe_UsesOnlyTargetApplicationBase()
        {
            string helperDirectory = TestPaths.CreateTemporaryDirectory();
            try
            {
                File.Copy(TestPaths.LauncherExecutable, Path.Combine(helperDirectory, "IisDark.Launcher.exe"));
                AssemblyProbeResult result;
                string error;
                Assert.IsTrue(
                    AssemblyProbeRuntime.TryProbe(
                        typeof(AssemblyProbeTestMarker).Assembly.FullName,
                        typeof(AssemblyProbeTestMarker).FullName,
                        helperDirectory,
                        out result,
                        out error),
                    error);
                Assert.IsFalse(result.Success);
                Assert.IsNotNull(result.ErrorType);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(helperDirectory);
            }
        }
    }
}
