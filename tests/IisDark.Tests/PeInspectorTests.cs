using System;
using System.IO;
using IisDark.Launcher;

namespace IisDark.Tests
{
    internal static class PeInspectorTests
    {
        public static void IsAmd64_AcceptsSyntheticAmd64Image()
        {
            string directory = TestPaths.CreateTemporaryDirectory();
            try
            {
                string path = CreatePeImage(directory, 0x8664);
                ushort machine;
                string error;
                Assert.IsTrue(PeInspector.TryReadMachine(path, out machine, out error), error);
                Assert.AreEqual((ushort)0x8664, machine);
                Assert.IsTrue(PeInspector.IsAmd64(path, out error), error);
                Assert.IsNull(error);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(directory);
            }
        }

        public static void IsAmd64_RejectsI386AndInvalidHeaders()
        {
            string directory = TestPaths.CreateTemporaryDirectory();
            try
            {
                string i386 = CreatePeImage(directory, 0x014C);
                string error;
                Assert.IsFalse(PeInspector.IsAmd64(i386, out error));
                Assert.IsTrue(error.Contains("0x014C"), error);

                string invalid = Path.Combine(directory, "invalid.exe");
                File.WriteAllBytes(invalid, new byte[] { 1, 2, 3, 4 });
                Assert.IsFalse(PeInspector.IsAmd64(invalid, out error));
                Assert.IsTrue(error.Length > 0);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(directory);
            }
        }

        public static void InstalledInetMgr_IsAmd64()
        {
            string path = Path.Combine(Environment.SystemDirectory, "inetsrv", "InetMgr.exe");
            if (!File.Exists(path))
            {
                return;
            }

            string error;
            Assert.IsTrue(PeInspector.IsAmd64(path, out error), error);
        }

        private static string CreatePeImage(string directory, ushort machine)
        {
            string path = Path.Combine(directory, "synthetic-" + machine.ToString("X4") + ".exe");
            int peOffset = 0x80;
            byte[] bytes = new byte[peOffset + 128];
            bytes[0] = (byte)'M';
            bytes[1] = (byte)'Z';
            BitConverter.GetBytes(peOffset).CopyTo(bytes, 0x3C);
            bytes[peOffset] = (byte)'P';
            bytes[peOffset + 1] = (byte)'E';
            BitConverter.GetBytes(machine).CopyTo(bytes, peOffset + 4);
            File.WriteAllBytes(path, bytes);
            return path;
        }
    }
}
