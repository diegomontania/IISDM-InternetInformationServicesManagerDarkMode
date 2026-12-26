using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class StabilityStressIntegrationTests
    {
        public static void Stability_RepeatedFormsThreadsAndResources()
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
                    "--stability-stress-test",
                    out standardError,
                    "visual",
                    "combined");
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["stabilityStressTest"]);
                Assert.AreEqual("True", report["stabilityTestReady"]);
                Assert.AreEqual("True", report["stabilityTestShutdown"]);
                Assert.AreEqual(string.Empty, report["stabilityTestError"]);
                Assert.AreEqual("0", report["stabilityTestThreadErrorCount"]);
                Assert.AreEqual(report["stabilityTestFormsCreated"], report["stabilityTestFormsClosed"]);
                Assert.IsTrue(
                    int.Parse(report["stabilityTestFormsCreated"], CultureInfo.InvariantCulture) >= 29,
                    "O stress deveria ter criado pelo menos 29 Forms.");
                Assert.AreEqual("3", report["stabilityTestModalForms"]);
                Assert.AreEqual("4", report["stabilityTestThreadsCompleted"]);
                Assert.AreEqual("8", report["stabilityTestThreadFormsClosed"]);
                Assert.AreEqual("45", report["stabilityTestResizes"]);
                Assert.AreEqual("15", report["stabilityTestMaximizes"]);
                Assert.AreEqual("15", report["stabilityTestDynamicControls"]);

                int handlesBefore = int.Parse(report["stabilityTestHandlesBefore"], CultureInfo.InvariantCulture);
                int handlesAfter = int.Parse(report["stabilityTestHandlesAfter"], CultureInfo.InvariantCulture);
                int gdiBefore = int.Parse(report["stabilityTestGdiBefore"], CultureInfo.InvariantCulture);
                int gdiAfter = int.Parse(report["stabilityTestGdiAfter"], CultureInfo.InvariantCulture);
                int userBefore = int.Parse(report["stabilityTestUserBefore"], CultureInfo.InvariantCulture);
                int userAfter = int.Parse(report["stabilityTestUserAfter"], CultureInfo.InvariantCulture);
                Assert.IsTrue(
                    handlesAfter - handlesBefore <= 80,
                    "Possível vazamento de handles: " + handlesBefore + " -> " + handlesAfter);
                Assert.IsTrue(
                    gdiAfter - gdiBefore <= 10,
                    "Possível vazamento de objetos GDI: " + gdiBefore + " -> " + gdiAfter);
                Assert.IsTrue(
                    userAfter - userBefore <= 20,
                    "Possível vazamento de objetos USER: " + userBefore + " -> " + userAfter);

                List<Dictionary<string, string>> records = LogRecords.ForRun(runId);
                Assert.AreEqual(0, WithEvent(records, "control-bridge-error").Count);
                Assert.AreEqual(0, WithEvent(records, "window-monitor-error").Count);
                Dictionary<string, string> bridgeStopped = records.Last(
                    record => Event(record) == "control-bridge-stopped");
                Assert.AreEqual("0", bridgeStopped["callbackErrors"]);
                Assert.AreEqual("0", bridgeStopped["callbacksInFlight"]);
                Assert.AreEqual("0", bridgeStopped["messageHooksRemaining"]);
                Assert.AreEqual("0", bridgeStopped["callWndHooksRemaining"]);
                Assert.AreEqual("0", bridgeStopped["probesRemaining"]);
                Assert.AreEqual("0", bridgeStopped["visualStatesRemaining"]);
                Assert.AreEqual("0", bridgeStopped["visualFirstPaintBeforeTheme"]);

                Dictionary<string, string> monitorStopped = records.Last(
                    record => Event(record) == "window-monitor-stopped");
                Assert.AreEqual("0", monitorStopped["callbackErrors"]);
                Assert.AreEqual("0", monitorStopped["callbacksInFlight"]);
                Assert.AreEqual("0", monitorStopped["droppedQueueFull"]);
                Assert.AreEqual("0", monitorStopped["droppedAfterShutdown"]);
                Assert.AreEqual("0", monitorStopped["remainingQueue"]);
                Assert.AreEqual("0", monitorStopped["cbtHooksRemaining"]);
                Assert.AreEqual("False", monitorStopped["winEventHookRemaining"]);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        private static List<Dictionary<string, string>> WithEvent(
            List<Dictionary<string, string>> records,
            string eventName)
        {
            return records.Where(record => Event(record) == eventName).ToList();
        }

        private static string Event(Dictionary<string, string> record)
        {
            string value;
            return record.TryGetValue("event", out value) ? value : string.Empty;
        }
    }
}
