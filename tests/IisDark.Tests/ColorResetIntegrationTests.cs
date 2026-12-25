using System;
using System.Collections.Generic;
using System.IO;

namespace IisDark.Tests
{
    internal static class ColorResetIntegrationTests
    {
        public static void ThemeColorTable_ReappliesAfterServiceReset()
        {
            string runId = Guid.NewGuid().ToString("N");
            string reportDirectory = TestPaths.CreateTemporaryDirectory();
            string reportPath = Path.Combine(reportDirectory, "report.txt");
            try
            {
                string standardError;
                int exitCode = WindowMonitorIntegrationTests.RunHost(
                    runId,
                    reportPath,
                    "--color-reset-test",
                    out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["colorResetTest"]);
                Assert.AreEqual("True", report["colorResetTestReady"]);
                Assert.AreEqual("True", report["colorResetTestShutdown"]);
                Assert.AreEqual(string.Empty, report["colorResetTestError"]);
                Assert.AreEqual("IisDark.VisualIisColorTable", report["colorResetTestAfterFirstPatch"]);
                Assert.AreEqual("(null)", report["colorResetTestAfterReset"]);
                Assert.AreEqual(
                    "IisDark.VisualIisColorTable",
                    report["colorResetTestAfterSystemEventRepatch"]);
                Assert.AreEqual(
                    "IisDark.VisualIisColorTable",
                    report["colorResetTestAfterTryPatchAgain"]);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }
    }
}
