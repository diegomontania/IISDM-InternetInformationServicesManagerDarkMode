using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace IisDark.Tests
{
    internal static class CommonDialogIntegrationTests
    {
        private static bool IsAppsUseLightTheme()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                if (key == null)
                {
                    return true;
                }

                object value = key.GetValue("AppsUseLightTheme");
                if (value == null)
                {
                    return true;
                }

                try
                {
                    return Convert.ToInt32(value, CultureInfo.InvariantCulture) != 0;
                }
                catch
                {
                    return true;
                }
            }
        }

        public static void FileDialog_RespectsAppThemeAndCloses()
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
                    "--file-dialog-test",
                    out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["fileDialogTest"]);
                Assert.AreEqual("file", report["commonDialogTestKind"]);
                Assert.AreEqual("True", report["commonDialogTestFound"]);
                Assert.AreEqual("True", report["commonDialogTestCaptured"]);
                Assert.AreEqual("True", report["commonDialogTestShutdown"]);
                Assert.AreEqual("#32770", report["commonDialogTestClass"]);
                Assert.AreEqual("IisDark Open File", report["commonDialogTestTitle"]);
                Assert.AreEqual("Cancel", report["commonDialogTestResult"]);
                Assert.AreEqual(string.Empty, report["commonDialogTestError"]);
                double meanLuma = double.Parse(report["commonDialogTestMeanLuma"], CultureInfo.InvariantCulture);
                if (IsAppsUseLightTheme())
                {
                    // Limitação aceita: no tema de aplicativo claro, o conteúdo DirectUI
                    // do OpenFileDialog segue o Windows. A moldura ainda é tematizada.
                    Assert.IsTrue(
                        meanLuma > 70,
                        "No tema de aplicativo claro, o OpenFileDialog deveria ter conteudo claro (limitacao conhecida).");
                }
                else
                {
                    Assert.IsTrue(
                        meanLuma < 70,
                        "O OpenFileDialog nativo nao ficou escuro com AppsUseLightTheme=0.");
                }
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        public static void FontDialog_IsPartiallyDarkAndCloses()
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
                    "--font-dialog-test",
                    out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["fontDialogTest"]);
                Assert.AreEqual("font", report["commonDialogTestKind"]);
                Assert.AreEqual("True", report["commonDialogTestFound"]);
                Assert.AreEqual("True", report["commonDialogTestCaptured"]);
                Assert.AreEqual("True", report["commonDialogTestShutdown"]);
                Assert.AreEqual("#32770", report["commonDialogTestClass"]);
                Assert.AreEqual("Cancel", report["commonDialogTestResult"]);
                Assert.AreEqual(string.Empty, report["commonDialogTestError"]);
                Assert.IsTrue(
                    double.Parse(report["commonDialogTestMeanLuma"], CultureInfo.InvariantCulture) < 120,
                    "O FontDialog nao recebeu o tema escuro basico.");
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        public static void ColorDialog_IsDarkAndCloses()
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
                    "--common-dialog-test",
                    out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["commonDialogTest"]);
                Assert.AreEqual("True", report["commonDialogTestReady"]);
                Assert.AreEqual("True", report["commonDialogTestFound"]);
                Assert.AreEqual("True", report["commonDialogTestCaptured"]);
                Assert.AreEqual("True", report["commonDialogTestShutdown"]);
                Assert.AreEqual("#32770", report["commonDialogTestClass"]);
                Assert.AreEqual("Cancel", report["commonDialogTestResult"]);
                Assert.AreEqual(string.Empty, report["commonDialogTestError"]);
                Assert.IsTrue(
                    report["commonDialogTestTitle"].Length > 0,
                    "O ColorDialog nao tem titulo.");
                Assert.IsTrue(
                    int.Parse(report["commonDialogTestWidth"], CultureInfo.InvariantCulture) > 300,
                    "A largura do ColorDialog e inesperada.");
                Assert.IsTrue(
                    int.Parse(report["commonDialogTestHeight"], CultureInfo.InvariantCulture) > 200,
                    "A altura do ColorDialog e inesperada.");
                Assert.IsTrue(
                    double.Parse(report["commonDialogTestMeanLuma"], CultureInfo.InvariantCulture) < 120,
                    "A luminancia do ColorDialog indica tema claro.");
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }
    }
}
