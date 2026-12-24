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
                    directory,
                    new string[0]);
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
                HookAvailability availability = HookPreflight.Check(
                    launcherHook,
                    version,
                    launcherDirectory,
                    new[] { launcherDirectory });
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

        public static void Check_RejectsHookResolvedOutsideAllowedRoots()
        {
            string launcherDirectory = TestPaths.CreateTemporaryDirectory();
            string otherDirectory = TestPaths.CreateTemporaryDirectory();
            try
            {
                File.Copy(TestPaths.LauncherExecutable, Path.Combine(launcherDirectory, "IisDark.Launcher.exe"));
                File.Copy(TestPaths.HookAssembly, Path.Combine(launcherDirectory, "IisDark.Hook.dll"));
                Directory.CreateDirectory(Path.Combine(launcherDirectory, "hook"));
                string hookPath = Path.Combine(launcherDirectory, "hook", "IisDark.Hook.dll");
                File.Copy(TestPaths.HookAssembly, hookPath);

                Version version = typeof(CommandLineOptions).Assembly.GetName().Version;
                HookAvailability availability = HookPreflight.Check(
                    hookPath,
                    version,
                    launcherDirectory,
                    new[] { otherDirectory });
                Assert.IsFalse(availability.IsAvailable);
                Assert.IsTrue(availability.Reason.Contains("fora dos locais permitidos"), availability.Reason);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(launcherDirectory);
                TestPaths.DeleteDirectoryQuietly(otherDirectory);
            }
        }

        public static void IsLocationAllowed_RequiresDirectoryBoundary()
        {
            string root = TestPaths.CreateTemporaryDirectory();
            string sibling = root + "-sibling";
            try
            {
                Directory.CreateDirectory(sibling);
                Assert.IsTrue(
                    HookPreflight.IsLocationAllowed(
                        Path.Combine(root, "hook", "IisDark.Hook.dll"),
                        new[] { root }));
                Assert.IsFalse(
                    HookPreflight.IsLocationAllowed(
                        Path.Combine(sibling, "IisDark.Hook.dll"),
                        new[] { root }));
                Assert.IsFalse(HookPreflight.IsLocationAllowed(string.Empty, new[] { root }));
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(sibling);
                TestPaths.DeleteDirectoryQuietly(root);
            }
        }
    }
}
