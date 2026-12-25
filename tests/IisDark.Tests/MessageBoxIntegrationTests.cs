using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace IisDark.Tests
{
    internal static class MessageBoxIntegrationTests
    {
        public static void MessageBox_IsDarkAndClickable()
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
                    "--messagebox-test",
                    out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["messageBoxTest"]);
                Assert.AreEqual("True", report["messageBoxTestReady"]);
                Assert.AreEqual("True", report["messageBoxTestFound"]);
                Assert.AreEqual("True", report["messageBoxTestCaptured"]);
                Assert.AreEqual("True", report["messageBoxTestButtonClicked"]);
                Assert.AreEqual("OK", report["messageBoxTestResult"]);
                Assert.AreEqual(string.Empty, report["messageBoxTestError"]);
                Assert.IsTrue(
                    double.Parse(report["messageBoxTestBrightFraction"], CultureInfo.InvariantCulture) < 0.05,
                    "A MessageBox ainda tem área clara demais.");
                Assert.IsTrue(
                    double.Parse(report["messageBoxTestMeanLuma"], CultureInfo.InvariantCulture) < 70,
                    "A luminância da MessageBox indica tema claro.");
                Assert.IsTrue(
                    int.Parse(report["messageBoxTestWidth"], CultureInfo.InvariantCulture) > 300,
                    "A largura da MessageBox é inesperada.");
                Assert.IsTrue(
                    int.Parse(report["messageBoxTestHeight"], CultureInfo.InvariantCulture) > 100,
                    "A altura da MessageBox é inesperada.");
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }
    }
}
