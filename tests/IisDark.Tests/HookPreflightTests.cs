using System;
using System.IO;
using IisDark.Launcher;

namespace IisDark.Tests
{
    internal static class HookPreflightTests
    {
        public static void Check_UnavailableWhenHookFileIsMissing()
        {
            string directory = TestPaths.CreateTemporaryDirectory();
            try
            {
                Version version = typeof(CommandLineOptions).Assembly.GetName().Version;
                HookAvailability availability = HookPreflight.Check(
                    Path.Combine(directory, "IisDark.Hook.dll"),
                    version,
                    directory);
                Assert.IsFalse(availability.IsAvailable);
                Assert.IsNotNull(availability.Reason);
                Assert.IsTrue(availability.Reason.Contains("não encontrado"), availability.Reason);
                Assert.IsNull(availability.Hook);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(directory);
            }
        }

        public static void Check_AvailableWhenHookResolvesInTargetContext()
        {
            string launcherDirectory = TestPaths.CreateTemporaryDirectory();
            try
            {
                File.Copy(TestPaths.LauncherExecutable, Path.Combine(launcherDirectory, "IisDark.Launcher.exe"));
                string hookDirectory = Path.Combine(launcherDirectory, "hook");
                Directory.CreateDirectory(hookDirectory);
                string launcherHook = Path.Combine(hookDirectory, "IisDark.Hook.dll");
                string resolvedHook = Path.Combine(launcherDirectory, "IisDark.Hook.dll");
                File.Copy(TestPaths.HookAssembly, launcherHook);
                File.Copy(TestPaths.HookAssembly, resolvedHook);

                Version version = typeof(CommandLineOptions).Assembly.GetName().Version;
                HookAvailability availability = HookPreflight.Check(launcherHook, version, launcherDirectory);
                Assert.IsTrue(availability.IsAvailable, availability.Reason);
                Assert.IsTrue(
                    string.Equals(
                        Path.GetFullPath(resolvedHook),
                        Path.GetFullPath(availability.ResolvedLocation),
                        StringComparison.OrdinalIgnoreCase),
                    availability.ResolvedLocation);
                Assert.IsNotNull(availability.Hook);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(launcherDirectory);
            }
        }
    }
}
