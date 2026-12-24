using System.IO;
using IisDark.Launcher;

namespace IisDark.Tests
{
    internal static class InetMgrLocatorTests
    {
        public static void Resolve_FindsExeUnderInetsrv()
        {
            string directory = TestPaths.CreateTemporaryDirectory();
            try
            {
                string inetsrv = Path.Combine(directory, "inetsrv");
                Directory.CreateDirectory(inetsrv);
                string expected = Path.Combine(inetsrv, "InetMgr.exe");
                File.WriteAllBytes(expected, new byte[0]);

                string actual;
                string error;
                Assert.IsTrue(InetMgrLocator.TryResolve(directory, out actual, out error), error);
                Assert.IsTrue(string.Equals(expected, actual, System.StringComparison.OrdinalIgnoreCase));
                Assert.IsNull(error);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(directory);
            }
        }

        public static void Resolve_FailsForMissingOrRelativeDirectory()
        {
            string directory = TestPaths.CreateTemporaryDirectory();
            try
            {
                string path;
                string error;
                Assert.IsFalse(InetMgrLocator.TryResolve(directory, out path, out error));
                Assert.IsTrue(error.Contains("não encontrado"), error);
                Assert.IsFalse(InetMgrLocator.TryResolve("relative", out path, out error));
                Assert.IsTrue(error.Contains("absoluto"), error);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(directory);
            }
        }
    }
}
