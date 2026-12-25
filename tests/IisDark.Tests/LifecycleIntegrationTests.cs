using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class LifecycleIntegrationTests
    {
        public static void Lifecycle_VisualSubclassCoexistsWithThirdPartyHooksAndSubclasses()
        {
            AssertLifecycle("visual");
        }

        public static void Lifecycle_LateSubclassChainForwardsNcDestroyToThirdPartySubclass()
        {
            AssertLifecycle("late");
        }

        private static void AssertLifecycle(string mode)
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
                    "--lifecycle-test",
                    out standardError,
                    mode);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["lifecycleTest"]);
                Assert.AreEqual("True", report["lifecycleTestReady"]);
                Assert.AreEqual("True", report["lifecycleTestShutdown"]);
                Assert.AreEqual("True", report["lifecycleTestSecondShutdown"]);
                Assert.AreEqual(string.Empty, report["lifecycleTestError"]);
                Assert.AreEqual("True", report["lifecycleTestExternalHookInstalled"]);
                Assert.AreEqual("True", report["lifecycleTestExternalHookRemoved"]);
                Assert.AreEqual("0", report["lifecycleTestExternalHookError"]);
                Assert.AreEqual("True", report["lifecycleTestExternalSubclass1Installed"]);
                Assert.AreEqual("True", report["lifecycleTestExternalSubclass2Installed"]);
                Assert.AreEqual("2", report["lifecycleTestCustomMessagesHandled"]);
                Assert.AreEqual("2", report["lifecycleTestExternalSubclass1Custom"]);
                Assert.AreEqual("2", report["lifecycleTestExternalSubclass2Custom"]);
                Assert.AreEqual("1", report["lifecycleTestWndProcNcDestroyCount"]);
                Assert.AreEqual("1", report["lifecycleTestExternalSubclass1NcDestroy"]);
                Assert.AreEqual("1", report["lifecycleTestExternalSubclass2NcDestroy"]);
                Assert.AreEqual("True", report["lifecycleTestNestedCreated"]);
                Assert.IsTrue(int.Parse(report["lifecycleTestExternalSubclass1Messages"]) > 0);
                Assert.IsTrue(int.Parse(report["lifecycleTestExternalSubclass2Messages"]) > 0);
                Assert.IsTrue(
                    int.Parse(report["lifecycleTestExternalCreateAfterPostShutdown"])
                        > int.Parse(report["lifecycleTestExternalCreateBeforePostShutdown"]),
                    "O hook CBT de terceiros deveria continuar ativo depois do shutdown do IisDark.");
                Assert.IsTrue(
                    int.Parse(report["lifecycleTestExternalDestroyAfterPostShutdown"])
                        > int.Parse(report["lifecycleTestExternalDestroyBeforePostShutdown"]),
                    "O hook CBT de terceiros deveria continuar vendo destruições depois do shutdown.");

                string mainTitle = report["lifecycleTestMainTitle"];
                string nestedTitle = report["lifecycleTestNestedTitle"];
                string postShutdownTitle = report["lifecycleTestPostShutdownTitle"];
                List<Dictionary<string, string>> records = LogRecords.ForRun(runId);
                Assert.AreEqual(0, WithEvent(records, "window-monitor-error").Count);
                Assert.AreEqual(0, WithEvent(records, "hook-error").Count);
                Assert.AreEqual(0, WithEvent(records, "control-bridge-error").Count);
                Assert.IsTrue(
                    WithEvent(records, "window-created").Any(
                        record => record["source"] == "cbt"
                            && record["title"] == mainTitle
                            && record["metadataAvailable"] == "True"),
                    "A janela principal não foi registrada pelo CBT.");
                Assert.IsTrue(
                    WithEvent(records, "window-created").Any(
                        record => record["source"] == "cbt"
                            && record["title"] == nestedTitle
                            && record["metadataAvailable"] == "True"),
                    "A janela criada durante o callback não foi registrada pelo CBT.");
                Assert.IsTrue(
                    WithEvent(records, "window-destroyed").Any(
                        record => record["source"] == "cbt"
                            && record["title"] == nestedTitle),
                    "A janela criada durante o callback não teve destroy registrado.");
                Assert.IsFalse(
                    records.Any(record => record.Values.Any(value => value == postShutdownTitle)),
                    "Uma janela criada após o shutdown foi capturada pelo IisDark.");

                Dictionary<string, string> stopped = Single(
                    records,
                    record => Event(record) == "window-monitor-stopped");
                Assert.AreEqual("0", stopped["callbackErrors"]);
                Assert.AreEqual("0", stopped["callbacksInFlight"]);
                Assert.AreEqual("0", stopped["remainingQueue"]);
                Assert.AreEqual("0", stopped["cbtHooksRemaining"]);
                Assert.AreEqual("False", stopped["winEventHookRemaining"]);
                AssertNoUnremovedHooks(records, "thread-hook-installed", "thread-hook-removed");
                AssertNoUnremovedHooks(records, "control-message-hook-installed", "control-message-hook-removed");
                AssertNoUnremovedHooks(records, "control-callwnd-hook-installed", "control-callwnd-hook-removed");

                Dictionary<string, string> bridgeStopped = Single(
                    records,
                    record => Event(record) == "control-bridge-stopped");
                Assert.AreEqual("0", bridgeStopped["callbackErrors"]);
                Assert.AreEqual("0", bridgeStopped["callbacksInFlight"]);
                Assert.AreEqual("0", bridgeStopped["messageHooksRemaining"]);
                Assert.AreEqual("0", bridgeStopped["callWndHooksRemaining"]);

                if (mode == "visual")
                {
                    Dictionary<string, string> mainSummary = Single(
                        records,
                        record => Event(record) == "visual-summary" && record["title"] == mainTitle);
                    Dictionary<string, string> nestedSummary = Single(
                        records,
                        record => Event(record) == "visual-summary" && record["title"] == nestedTitle);
                    Assert.AreEqual("True", mainSummary["themeApplied"]);
                    Assert.AreEqual("True", mainSummary["removedInNcDestroy"]);
                    Assert.AreEqual("True", nestedSummary["themeApplied"]);
                    Assert.AreEqual("True", nestedSummary["removedInNcDestroy"]);
                    Assert.AreEqual("False", nestedSummary["firstPaintBeforeTheme"]);
                    Assert.AreEqual("0", mainSummary["callbackErrors"]);
                    Assert.AreEqual("0", nestedSummary["callbackErrors"]);
                }
                else
                {
                    Dictionary<string, string> mainSummary = Single(
                        records,
                        record => Event(record) == "control-probe-summary" && record["title"] == mainTitle);
                    Dictionary<string, string> nestedSummary = Single(
                        records,
                        record => Event(record) == "control-probe-summary" && record["title"] == nestedTitle);
                    Assert.AreEqual("True", mainSummary["installSuccess"]);
                    Assert.AreEqual("True", mainSummary["removedInNcDestroy"]);
                    Assert.AreEqual("True", nestedSummary["installSuccess"]);
                    Assert.AreEqual("True", nestedSummary["removedInNcDestroy"]);
                    Assert.AreEqual("control", mainSummary["discoveryResult"]);
                    Assert.AreEqual("control", nestedSummary["discoveryResult"]);
                }
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        private static void AssertNoUnremovedHooks(
            List<Dictionary<string, string>> records,
            string installedEvent,
            string removedEvent)
        {
            List<Dictionary<string, string>> installed = WithEvent(records, installedEvent)
                .Where(record => record["success"] == "True")
                .ToList();
            List<Dictionary<string, string>> removed = WithEvent(records, removedEvent)
                .Where(record => record["success"] == "True")
                .ToList();
            if (installed.Count == 0 && removed.Count == 0)
            {
                return;
            }
            Assert.IsTrue(installed.Count > 0, "Nenhum registro de instalação de " + installedEvent);
            foreach (Dictionary<string, string> registration in installed)
            {
                Assert.IsTrue(
                    removed.Any(candidate => candidate["threadId"] == registration["threadId"]),
                    "Hook sem remoção correspondente: " + installedEvent + " thread " + registration["threadId"]);
            }
        }

        private static List<Dictionary<string, string>> WithEvent(
            List<Dictionary<string, string>> records,
            string eventName)
        {
            return records.Where(record => Event(record) == eventName).ToList();
        }

        private static Dictionary<string, string> Single(
            List<Dictionary<string, string>> records,
            Func<Dictionary<string, string>, bool> predicate)
        {
            List<Dictionary<string, string>> matches = records.Where(predicate).ToList();
            Assert.AreEqual(1, matches.Count, "Esperava exatamente um registro correspondente.");
            return matches[0];
        }

        private static string Event(Dictionary<string, string> record)
        {
            string value;
            return record.TryGetValue("event", out value) ? value : string.Empty;
        }
    }
}
